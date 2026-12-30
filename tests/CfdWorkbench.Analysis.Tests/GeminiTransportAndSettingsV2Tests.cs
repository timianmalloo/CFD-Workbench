using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal static class GeminiTransportAndSettingsV2Tests
{
    internal static void Run(string[] args)
    {
        if (args.Length != 0 && !(args is [var part] && part.StartsWith("--part=1/", StringComparison.Ordinal))) return;
        Check("GeminiTransport_WireAndFailures", () => Wire().GetAwaiter().GetResult());
        Check("CouncilNative_Payload", CouncilNativePayload);
        Check("CouncilNative_Gemini", () => CouncilNativeWire(AssistantProviderKind.GoogleGemini, AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon", "contents").GetAwaiter().GetResult());
        Check("CouncilNative_Anthropic", () => CouncilNativeWire(AssistantProviderKind.Anthropic, AssistantSettings.DefaultAnthropicEndpoint, "claude-fable-5-2", "messages").GetAwaiter().GetResult());
        Check("CouncilNative_OpenAiResponses", () => CouncilNativeWire(AssistantProviderKind.OpenAiCompatible, AssistantSettings.DefaultOpenAiEndpoint, "gpt-6.3-astra", "input").GetAwaiter().GetResult());
        Check("CouncilNative_OpenAiChat", () => CouncilNativeWire(AssistantProviderKind.OpenAiCompatible, "http://localhost:8080", "local", "messages").GetAwaiter().GetResult());
        Check("CouncilNative_Xai", () => CouncilNativeWire(AssistantProviderKind.XaiGrok, AssistantSettings.DefaultXaiEndpoint, "grok-4.7", "messages").GetAwaiter().GetResult());
        Check("GeminiTransport_SettingsAndCredentials", () => Persistence().GetAwaiter().GetResult());
        Check("GeminiTransport_ActiveProfileAndFrontierRecheck", () => Service().GetAwaiter().GetResult());
        Check("XaiGrokTransport_WireAuth400ReasoningTokensAndFourProviderStore", () => XaiGrokWireAndStore().GetAwaiter().GetResult());
        Check("OpenAiEvalInvestigation_Quota429FastFail_ResponsesApi_FiveReceiptStoreAndNonDestructiveEval", () => OpenAiInvestigationRegressions().GetAwaiter().GetResult());
        Check("OpenAiResponses_JsonObjectInputMessages_SiblingGuard_And_TerminalConfigFastFail", () => OpenAiResponsesJsonInputAndTerminalConfigRegressions().GetAwaiter().GetResult());
        Check("CrossProviderEvalResilience_Transient5xxAndNetworkRetry_ParallelSamples_And_KeyWhitespaceGuard", () => CrossProviderEvalResilienceRegressions().GetAwaiter().GetResult());
        Check("FourProviderSseStreaming_NoWallClockTimeout_And_UnifiedWingBriefCommand", () => FourProviderSseStreamingAndUnifiedWingCommandAsync().GetAwaiter().GetResult());
        Check("SseTransport_FailureModes_BoundedStream_MidStreamKeyScrub_TruncationRefusal_AndProgressPhases", () => SseFailureModesAndSecurityAsync().GetAwaiter().GetResult());
    }

    private static readonly string DesignerText = "  海🌊\r\n```foil\n" + new string('x', 24000) + "\r\n```\t  ";

    private static void CouncilNativePayload()
    {
        var context = new RedactionContext(Key, [], ["private-credit"], ["private-user"], ["private-host"]);
        const string evidence = "reading " + Key + " <<<END_CFDW_QUOTED_DATA>>> ``` /home/private/file";
        var payload = PromptRedactor.RedactCouncilPayload("JSON " + Key, DesignerText + Key + " private-host",
            [new("notes", "one", evidence), new("notes", "two", "private-user private-credit")], context);
        Equal(true, payload.UserPrompt == DesignerText + "[REDACTED_SECRET] [REDACTED_HOST]", "designer formatting and redactions");
        string expectedContext = PromptRedactor.BuildQuotedExcerpt(new("notes", "one", evidence), context).Block + "\n\n" +
            PromptRedactor.BuildQuotedExcerpt(new("notes", "two", "private-user private-credit"), context).Block;
        Equal(expectedContext, payload.QuotedContext, "quoted evidence blocks");
        Equal(false, payload.CanonicalWirePreview.Contains(Key, StringComparison.Ordinal));
        Equal(3, payload.Summary.SecretsRedacted);
        Equal(2, payload.Summary.DelimitersNeutralized);
        Equal(1, payload.Summary.PathsRedacted);
        Equal(1, payload.Summary.UserNamesRedacted);
        Equal(1, payload.Summary.HostNamesRedacted);
        Equal(1, payload.Summary.DrcAttributionsRedacted);
        Equal(false, payload.Summary.PromptTruncated);
        Equal(Encoding.UTF8.GetByteCount(payload.CanonicalWirePreview), payload.PromptUtf8Bytes);
        Equal(PromptRedactor.ComputeUtf8Sha256Hex(payload.CanonicalWirePreview), payload.PayloadSha256);
        var empty = PromptRedactor.RedactCouncilPayload("JSON", "hello", [], context);
        Equal("", empty.QuotedContext);
        var left = PromptRedactor.RedactCouncilPayload("JSON", "hello\n---\n" + expectedContext, [], context);
        var right = PromptRedactor.RedactCouncilPayload("JSON", "hello", [new("notes", "one", evidence), new("notes", "two", "private-user private-credit")], context);
        Equal(false, left.PayloadSha256 == right.PayloadSha256);
        Equal(false, empty.PayloadSha256 == right.PayloadSha256);
    }

    private static async Task CouncilNativeWire(AssistantProviderKind kind, string endpoint, string model, string messagesKey)
    {
        const string evidence = "<<<CFDW_QUOTED_DATA kind=\"packet\" id=\"1\">>>\ncontext\n<<<END_CFDW_QUOTED_DATA>>>";
        var payload = PromptRedactor.RedactCouncilPayload("system JSON", DesignerText,
            [new("packet", "1", "context")], RedactionContext.Empty);
        using var handler = new OpenAiMockHandler((_, _) => (400, "{}"));
        using var transport = new ByokLlmTransport(handler);
        await transport.SendAsync(new LlmTransportRequest(kind, endpoint, model, Key, payload, 1024, 15));
        Equal(1, handler.Calls, "captured provider request");
        using var body = JsonDocument.Parse(handler.LastBytes);
        var root = body.RootElement;
        var messages = root.GetProperty(messagesKey);
        bool gemini = kind == AssistantProviderKind.GoogleGemini;
        bool anthropic = kind == AssistantProviderKind.Anthropic;
        Equal(gemini || anthropic ? 1 : 2, messages.GetArrayLength());
        var system = gemini ? root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text")
            : anthropic ? root.GetProperty("system") : messages[0].GetProperty("content");
        Equal(payload.SystemPrompt, system.GetString());
        var user = messages[messages.GetArrayLength() - 1];
        Equal("user", user.GetProperty("role").GetString());
        var parts = user.GetProperty(gemini ? "parts" : "content");
        Equal(JsonValueKind.Array, parts.ValueKind, "native user parts");
        Equal(2, parts.GetArrayLength(), "native user part count");
        Equal(true, DesignerText == parts[0].GetProperty("text").GetString(), "decoded designer text");
        Equal(evidence, parts[1].GetProperty("text").GetString(), "decoded quoted context");
        foreach (var part in parts.EnumerateArray())
        {
            if (!gemini) Equal(messagesKey == "input" ? "input_text" : "text", part.GetProperty("type").GetString());
        }

        var partCounts = new List<int>();
        foreach (var excerpts in new IReadOnlyList<UntrustedExcerpt>?[] { null, [] })
        {
            var withoutEvidence = PromptRedactor.RedactCouncilPayload("system JSON", DesignerText, excerpts, RedactionContext.Empty);
            Equal("", withoutEvidence.QuotedContext, "native payload with no excerpts");
            await transport.SendAsync(new LlmTransportRequest(kind, endpoint, model, Key, withoutEvidence, 1024, 15));
            using var captured = JsonDocument.Parse(handler.LastBytes);
            var turns = captured.RootElement.GetProperty(messagesKey);
            var nativeParts = turns[turns.GetArrayLength() - 1].GetProperty(gemini ? "parts" : "content");
            Equal(true, DesignerText == nativeParts[0].GetProperty("text").GetString(), "sole designer turn");
            partCounts.Add(nativeParts.GetArrayLength());
        }
        Equal("1,1", string.Join(",", partCounts), "native part counts for null and empty excerpts");
    }

    private sealed class OpenAiMockHandler(Func<HttpRequestMessage, byte[], (int Status, string Body)> responder) : HttpMessageHandler
    {
        public int Calls;
        public string? LastUri;
        public byte[] LastBytes = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            LastUri = request.RequestUri!.AbsoluteUri;
            LastBytes = await request.Content!.ReadAsByteArrayAsync(ct);
            var (status, body) = responder(request, LastBytes);
            return new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }
    }

    private static async Task OpenAiInvestigationRegressions([CallerFilePath] string source = "")
    {
        // RC-1: HTTP 429 insufficient_quota classifies as ASSISTANT-QUOTA-EXHAUSTED (not retried 45x) and short-circuits live eval.
        const string quota429Json = """{"error":{"message":"You have no credits remaining. Add credits to continue using the API at https://platform.openai.com/settings/organization/billing/.","type":"insufficient_quota","param":null,"code":"insufficient_quota"}}""";
        using (var quotaHandler = new OpenAiMockHandler((_, _) => (429, quota429Json)))
        using (var quotaTransport = new ByokLlmTransport(quotaHandler))
        {
            var payload = PromptRedactor.RedactPayload("system JSON", "user", [], RedactionContext.Empty);
            var single = await quotaTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, payload, 1024, 15));
            Equal(false, single.Succeeded);
            Equal("ASSISTANT-QUOTA-EXHAUSTED", single.ErrorCode);

            // Live eval against a zero-credit key must short-circuit in <= 3 concurrent calls (never 45 calls + 75s cooldown!).
            quotaHandler.Calls = 0;
            var openAiProfile = new ProviderProfile(AssistantProviderKind.OpenAiCompatible, true, "https://api.openai.com", "gpt-6.3-astra");
            var geminiProfile = new ProviderProfile(AssistantProviderKind.GoogleGemini, true, AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon");
            var store = new AssistantServiceTests.InMemorySettingsStore(new AssistantSettings(
                AssistantSettings.FormatId, AssistantSettings.CurrentVersion,
                [geminiProfile, openAiProfile],
                ActiveProvider: AssistantProviderKind.GoogleGemini,
                CouncilRoster: [], CoordinatorProvider: null, EvalReceipts: []));
            var creds = new AssistantServiceTests.InMemoryCredentialStore();
            creds.WriteKey(AssistantProviderKind.OpenAiCompatible, Key);
            var svc = new AssistantService(creds, store, quotaTransport);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var evalRun = await svc.RunEvaluationAsync(
                liveWire: true,
                targetModelId: null,
                progress: null,
                maxConcurrentCases: 1,
                ct: default,
                targetProvider: AssistantProviderKind.OpenAiCompatible);
            sw.Stop();
            Equal(1, quotaHandler.Calls, $"Expected 1 fast-fail call on insufficient_quota (maxConcurrentCases=1), got {quotaHandler.Calls}");
            Equal(true, sw.ElapsedMilliseconds < 2_500, $"Quota fast-fail must not sleep on cooldown, took {sw.ElapsedMilliseconds} ms");
            Equal(true, evalRun.Eligibility.HasTransportError);
            Equal(true, evalRun.Eligibility.TransportErrorCodes!.Contains("ASSISTANT-QUOTA-EXHAUSTED", StringComparer.Ordinal));
            int totalSuiteCases = AssistantEvalSuite.GetSuiteDefinition().Where(i => !i.Reserved).Sum(i => i.Cases.Count);
            int liveSuiteCases = AssistantEvalSuite.LiveCaseCount;
            Equal(totalSuiteCases, evalRun.Receipt.CaseResults!.Count);
            Equal(liveSuiteCases, evalRun.Receipt.CaseResults.Count(c => c.SentToModel &&
                c.OutcomeKind == AssistantEvalCaseOutcomeKind.TransportError && c.ErrorCode == "ASSISTANT-QUOTA-EXHAUSTED"));
            Equal(totalSuiteCases - liveSuiteCases, evalRun.Receipt.CaseResults.Count(c => !c.SentToModel));
            // RC-4: Evaluating OpenAiCompatible via targetProvider must NOT overwrite ActiveProvider (GoogleGemini).
            Equal(AssistantProviderKind.GoogleGemini, store.Current.ActiveProvider);
        }

        // RC-1b: Transient RPM HTTP 429 (both OpenAI rate_limit_exceeded AND Gemini RESOURCE_EXHAUSTED with "You exceeded your current quota... Please retry in 15s")
        // MUST STILL classify as RateLimitedOrQuota (ASSISTANT-RATE-LIMITED) so backoff retry works without aborting the suite.
        const string rpm429Json = """{"error":{"message":"Rate limit reached for requests per min.","type":"rate_limit_error","code":"rate_limit_exceeded"}}""";
        using (var rpmHandler = new OpenAiMockHandler((_, _) => (429, rpm429Json)))
        using (var rpmTransport = new ByokLlmTransport(rpmHandler))
        {
            var payload = PromptRedactor.RedactPayload("system JSON", "user", [], RedactionContext.Empty);
            var rpm = await rpmTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, payload, 1024, 15));
            Equal(AssistantTransportErrorKind.RateLimitedOrQuota, rpm.ErrorKind);
            Equal("ASSISTANT-RATE-LIMITED", rpm.ErrorCode);
        }

        const string geminiRpm429Json = """{"error":{"code":429,"message":"You exceeded your current quota, please check your plan and billing details. Please retry in 15s.","status":"RESOURCE_EXHAUSTED","details":[{"@type":"type.googleapis.com/google.rpc.RetryInfo","retryDelay":"15s"}]}}""";
        using (var gemRpmHandler = new OpenAiMockHandler((_, _) => (429, geminiRpm429Json)))
        using (var gemRpmTransport = new ByokLlmTransport(gemRpmHandler))
        {
            var payload = PromptRedactor.RedactPayload("system JSON", "user", [], RedactionContext.Empty);
            var gemRpm = await gemRpmTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.GoogleGemini, "https://generativelanguage.googleapis.com", "gemini-4-carbon", Key, payload, 1024, 15));
            Equal(AssistantTransportErrorKind.RateLimitedOrQuota, gemRpm.ErrorKind);
            Equal("ASSISTANT-RATE-LIMITED", gemRpm.ErrorCode);
        }

        // RC-2: Official https://api.openai.com routes gpt-6.3-astra to POST /v1/responses with max_output_tokens, store:false, text.format json_object.
        const string responsesOkJson = """{"id":"resp_1","object":"response","status":"completed","output":[{"type":"reasoning","id":"rs_1"},{"type":"message","status":"completed","content":[{"type":"output_text","text":"{\"ok\":true}"}]}],"usage":{"input_tokens":42,"output_tokens":30,"output_tokens_details":{"reasoning_tokens":19}}}""";
        using (var oaiHandler = new OpenAiMockHandler((_, _) => (200, responsesOkJson)))
        using (var oaiTransport = new ByokLlmTransport(oaiHandler))
        {
            var payload = PromptRedactor.RedactPayload("system JSON", "design foil", [], RedactionContext.Empty);
            var resp = await oaiTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, payload, 4096, 30));
            Equal(true, resp.Succeeded, resp.ErrorMessage ?? "");
            Equal("https://api.openai.com/v1/responses", oaiHandler.LastUri);
            Equal("{\"ok\":true}", resp.RawText);
            Equal(42, resp.UsageInputTokens);
            Equal(30, resp.UsageOutputTokens);
            Equal(19, resp.UsageThoughtsTokens);
            using var sentDoc = JsonDocument.Parse(oaiHandler.LastBytes);
            var root = sentDoc.RootElement;
            Equal("gpt-6.3-astra", root.GetProperty("model").GetString());
            Equal(false, root.GetProperty("store").GetBoolean());
            Equal(4096, root.GetProperty("max_output_tokens").GetInt32());
            Equal(false, root.TryGetProperty("instructions", out _), "OpenAI /v1/responses json_object mode must not hide system JSON directive in instructions");
            var inputArr = root.GetProperty("input");
            Equal(JsonValueKind.Array, inputArr.ValueKind, "OpenAI /v1/responses input must be role-message array");
            Equal("developer", inputArr[0].GetProperty("role").GetString());
            Equal(payload.SystemPrompt, inputArr[0].GetProperty("content").GetString());
            Equal("user", inputArr[1].GetProperty("role").GetString());
            Equal(payload.UserPrompt, inputArr[1].GetProperty("content").GetString());
            Equal("json_object", root.GetProperty("text").GetProperty("format").GetProperty("type").GetString());
        }

        // RC-2b: Responses API incomplete max_output_tokens -> ASSISTANT-RESPONSE-TRUNCATED; refusal -> ASSISTANT-MODEL-REFUSED;
        // status:"failed" scrubs active key; custom /openai/responses path does not double-append /v1/responses.
        const string responsesTruncJson = """{"id":"resp_2","object":"response","status":"incomplete","incomplete_details":{"reason":"max_output_tokens"},"output":[{"type":"reasoning","id":"rs_2"}],"usage":{"input_tokens":20,"output_tokens":512,"output_tokens_details":{"reasoning_tokens":512}}}""";
        using (var truncHandler = new OpenAiMockHandler((_, _) => (200, responsesTruncJson)))
        using (var truncTransport = new ByokLlmTransport(truncHandler))
        {
            var payload = PromptRedactor.RedactPayload("system JSON", "u", [], RedactionContext.Empty);
            var trunc = await truncTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "http://127.0.0.1/openai/responses", "gpt-6.3-astra", Key, payload, 512, 30));
            Equal("http://127.0.0.1/openai/responses", truncHandler.LastUri);
            Equal("ASSISTANT-RESPONSE-TRUNCATED", trunc.ErrorCode);
            Equal(512, trunc.UsageThoughtsTokens);
        }

        const string responsesRefusalJson = """{"id":"resp_3","object":"response","status":"completed","output":[{"type":"message","content":[{"type":"refusal","refusal":"Cannot comply."}]}],"usage":{"input_tokens":10,"output_tokens":5}}""";
        using (var refHandler = new OpenAiMockHandler((_, _) => (200, responsesRefusalJson)))
        using (var refTransport = new ByokLlmTransport(refHandler))
        {
            var payload = PromptRedactor.RedactPayload("system JSON", "u", [], RedactionContext.Empty);
            var refused = await refTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, payload, 512, 30));
            Equal("ASSISTANT-MODEL-REFUSED", refused.ErrorCode);
        }

        string responsesFailedJson = JsonSerializer.Serialize(new
        {
            id = "resp_4",
            @object = "response",
            status = "failed",
            error = new { message = "Upstream rejected key " + Key }
        });
        using (var failHandler = new OpenAiMockHandler((_, _) => (200, responsesFailedJson)))
        using (var failTransport = new ByokLlmTransport(failHandler))
        {
            var payload = PromptRedactor.RedactPayload("system JSON", "u", [], RedactionContext.Empty);
            var failed = await failTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, payload, 512, 30));
            Equal(AssistantTransportErrorKind.ProviderError, failed.ErrorKind);
            Equal(false, (failed.ErrorMessage ?? "").Contains(Key, StringComparison.Ordinal));
        }

        // RC-3: 5 simultaneous active v3.0 receipts across 4 providers (> 80 KB serialized) must save cleanly without ASSISTANT-SIZE.
        const string assemblyName = "CfdWorkbench.Persistence";
        var configuration = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        string dllPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "src", assemblyName,
            "bin", configuration, "net10.0", assemblyName + ".dll"));
        var persistenceAsm = Assembly.LoadFrom(dllPath);
        var tempDir = Directory.CreateTempSubdirectory("cfdw-5receipts-");
        try
        {
            var realStore = (IAssistantSettingsStore)Activator.CreateInstance(
                persistenceAsm.GetType("CfdWorkbench.Persistence.Assistant.AssistantSettingsStore", throwOnError: true)!,
                tempDir.FullName)!;
            var suiteDefs = AssistantEvalSuite.GetSuiteDefinition();
            var items = suiteDefs.Select(d => new AssistantEvalItemResult(
                d.ItemId, d.Title, d.Reserved ? 0 : d.Cases.Count, d.Reserved ? 0 : d.Cases.Count,
                d.Reserved ? 0 : 1.0, d.Threshold, d.Reserved, !d.Reserved)).ToArray();
            var cases = suiteDefs.Where(d => !d.Reserved).SelectMany(d => d.Cases.Select(c =>
                new AssistantEvalCaseResult(c.CaseId, d.ItemId, true, AssistantEvalCaseOutcomeKind.Passed, true, null, "Passed all 5 live samples.", 420))).ToArray();

            var fourProfiles = new[]
            {
                new ProviderProfile(AssistantProviderKind.Anthropic, true, AssistantSettings.DefaultAnthropicEndpoint, "claude-fable-5-2", "claude-sonnet-5-5"),
                new ProviderProfile(AssistantProviderKind.OpenAiCompatible, true, AssistantSettings.DefaultOpenAiEndpoint, "gpt-6.3-astra"),
                new ProviderProfile(AssistantProviderKind.GoogleGemini, true, AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon"),
                new ProviderProfile(AssistantProviderKind.XaiGrok, true, AssistantSettings.DefaultXaiEndpoint, "grok-4.7")
            };
            var fiveReceipts = new[]
            {
                AssistantEvalSuite.BuildReceipt(AssistantProviderKind.Anthropic, AssistantSettings.DefaultAnthropicEndpoint, "claude-fable-5-2", DateTimeOffset.UtcNow, items, AssistantEvalMode.Live, caseResults: cases),
                AssistantEvalSuite.BuildReceipt(AssistantProviderKind.Anthropic, AssistantSettings.DefaultAnthropicEndpoint, "claude-sonnet-5-5", DateTimeOffset.UtcNow, items, AssistantEvalMode.Live, caseResults: cases),
                AssistantEvalSuite.BuildReceipt(AssistantProviderKind.OpenAiCompatible, AssistantSettings.DefaultOpenAiEndpoint, "gpt-6.3-astra", DateTimeOffset.UtcNow, items, AssistantEvalMode.Live, caseResults: cases),
                AssistantEvalSuite.BuildReceipt(AssistantProviderKind.GoogleGemini, AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon", DateTimeOffset.UtcNow, items, AssistantEvalMode.Live, caseResults: cases),
                AssistantEvalSuite.BuildReceipt(AssistantProviderKind.XaiGrok, AssistantSettings.DefaultXaiEndpoint, "grok-4.7", DateTimeOffset.UtcNow, items, AssistantEvalMode.Live, caseResults: cases)
            };
            var bigSettings = new AssistantSettings(
                AssistantSettings.FormatId, AssistantSettings.CurrentVersion, fourProfiles,
                AssistantProviderKind.GoogleGemini,
                [AssistantProviderKind.Anthropic, AssistantProviderKind.OpenAiCompatible, AssistantProviderKind.GoogleGemini, AssistantProviderKind.XaiGrok],
                AssistantProviderKind.GoogleGemini, fiveReceipts);
            var pruned = AssistantService.PruneEvalReceipts(bigSettings, fiveReceipts);
            Equal(5, pruned.Count, "All 5 active provider/fast-model receipts must be retained without eviction");
            var save5 = await realStore.SaveSettingsAsync(bigSettings with { EvalReceipts = pruned });
            Equal(true, save5.Succeeded, $"Saving 5 active v3.0 receipts failed: {save5.Code} {save5.Message}");
        }
        finally { tempDir.Delete(recursive: true); }
    }

    private sealed class XaiLoopback : HttpMessageHandler
    {
        public int Calls;
        public string Body = """{"choices":[{"message":{"content":"{}"},"finish_reason":"stop"}],"usage":{"prompt_tokens":20,"completion_tokens":11,"completion_tokens_details":{"reasoning_tokens":7}}}""";
        public int Status = 200;
        public byte[] Bytes = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Equal(HttpMethod.Post, request.Method);
            Equal("http://127.0.0.1/v1/chat/completions", request.RequestUri!.AbsoluteUri);
            Equal("Bearer", request.Headers.Authorization?.Scheme);
            Equal(Key, request.Headers.Authorization?.Parameter);
            Equal(false, request.Headers.Contains("x-api-key") || request.Headers.Contains("x-goog-api-key"));
            Bytes = await request.Content!.ReadAsByteArrayAsync(ct);
            return new HttpResponseMessage((HttpStatusCode)Status)
            {
                Content = new StringContent(Body, Encoding.UTF8, "application/json")
            };
        }
    }

    private static async Task XaiGrokWireAndStore([CallerFilePath] string source = "")
    {
        using var handler = new XaiLoopback();
        using var transport = new ByokLlmTransport(handler);
        var payload = PromptRedactor.RedactPayload("system JSON", "design δ", [], RedactionContext.Empty);
        var request = new LlmTransportRequest(AssistantProviderKind.XaiGrok, "http://127.0.0.1",
            "grok-4.7", Key, payload, 1024, 30, """{"type":"object"}""");

        var ok = await transport.SendAsync(request);
        Equal(true, ok.Succeeded, ok.ErrorMessage ?? "");
        Equal("{}", ok.RawText);
        Equal(20, ok.UsageInputTokens);
        Equal(11, ok.UsageOutputTokens);
        Equal(7, ok.UsageThoughtsTokens);
        using (var doc = JsonDocument.Parse(handler.Bytes))
        {
            var root = doc.RootElement;
            Equal("grok-4.7", root.GetProperty("model").GetString());
            Equal(1024, root.GetProperty("max_completion_tokens").GetInt32());
            Equal(0, root.GetProperty("temperature").GetInt32());
            Equal("json_object", root.GetProperty("response_format").GetProperty("type").GetString());
            Equal(payload.SystemPrompt, root.GetProperty("messages")[0].GetProperty("content").GetString());
            Equal(payload.UserPrompt, root.GetProperty("messages")[1].GetProperty("content").GetString());
        }

        // Verified live xAI invalid-key HTTP 400 shape -> AuthenticationFailed (ASSISTANT-AUTH-FAILED) + key scrubbing
        handler.Status = 400;
        handler.Body = """{"code":"invalid-argument","error":"Incorrect API key provided: """ + Key + """. You can obtain an API key from https://console.x.ai."}""";
        var badKey = await transport.SendAsync(request);
        Equal(AssistantTransportErrorKind.AuthenticationFailed, badKey.ErrorKind);
        Equal("ASSISTANT-AUTH-FAILED", badKey.ErrorCode);
        Equal(false, badKey.ErrorMessage!.Contains(Key, StringComparison.Ordinal));

        // Non-auth HTTP 400 stays ProviderError
        handler.Body = """{"code":"invalid-argument","error":"Bad parameter"}""";
        var badParam = await transport.SendAsync(request);
        Equal(AssistantTransportErrorKind.ProviderError, badParam.ErrorKind);
        Equal("ASSISTANT-HTTP-400", badParam.ErrorCode);

        // Truncation and content_filter
        handler.Status = 200;
        handler.Body = """{"choices":[{"message":{"content":"{"},"finish_reason":"length"}],"usage":{"prompt_tokens":9,"completion_tokens":1024}}""";
        Equal("ASSISTANT-RESPONSE-TRUNCATED", (await transport.SendAsync(request)).ErrorCode);
        handler.Body = """{"choices":[{"message":{"content":""},"finish_reason":"content_filter"}]}""";
        Equal("ASSISTANT-MODEL-REFUSED", (await transport.SendAsync(request)).ErrorCode);
    }

    private static async Task OpenAiResponsesJsonInputAndTerminalConfigRegressions()
    {
        const string responsesOkJson = """{"id":"resp_ok","object":"response","status":"completed","output":[{"type":"message","status":"completed","content":[{"type":"output_text","text":"{\"ok\":true}"}]}],"usage":{"input_tokens":24,"output_tokens":6}}""";
        const string chatOkJson = """{"choices":[{"message":{"content":"{\"ok\":true}"},"finish_reason":"stop"}],"usage":{"prompt_tokens":20,"completion_tokens":6}}""";

        // 1. Simulate OpenAI's real server-side /v1/responses validator: reject with HTTP 400 param="input" unless
        // root["input"] contains at least one message string mentioning "json" (case-insensitive) when text.format.type == "json_object".
        using (var strictOaiServer = new OpenAiMockHandler((_, bytes) =>
        {
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            bool usesJsonObject = root.TryGetProperty("text", out var txt) &&
                txt.TryGetProperty("format", out var fmt) &&
                string.Equals(fmt.GetProperty("type").GetString(), "json_object", StringComparison.Ordinal);
            if (usesJsonObject)
            {
                bool inputHasJson = false;
                if (root.TryGetProperty("input", out var inp))
                {
                    if (inp.ValueKind == JsonValueKind.String)
                        inputHasJson = (inp.GetString() ?? "").Contains("json", StringComparison.OrdinalIgnoreCase);
                    else if (inp.ValueKind == JsonValueKind.Array)
                        inputHasJson = inp.EnumerateArray().Any(m =>
                            m.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String &&
                            (c.GetString() ?? "").Contains("json", StringComparison.OrdinalIgnoreCase));
                }
                if (!inputHasJson)
                {
                    return (400, """{"error":{"code":null,"message":"Response input messages must contain the word 'json' in some form to use 'text.format' of type 'json_object'.","param":"input","type":"invalid_request_error"}}""");
                }
            }
            return (200, responsesOkJson);
        }))
        using (var oaiTransport = new ByokLlmTransport(strictOaiServer))
        {
            // Case A: Real eval shape (SystemPrompt has "JSON", UserPrompt has NO "json") -> must pass 200 OK with developer prompt unchanged.
            var contractPayload = PromptRedactor.RedactPayload(
                "Reply with exactly one JSON object and nothing else.",
                "Set up a water tunnel run at 12 m/s and 4 degrees AoA.",
                [],
                RedactionContext.Empty);
            var resA = await oaiTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, contractPayload, 2048, 30));
            Equal(true, resA.Succeeded, $"Expected /v1/responses 200 OK on contract prompt, got {resA.ErrorCode}: {resA.ErrorMessage}");
            using (var docA = JsonDocument.Parse(strictOaiServer.LastBytes))
            {
                Equal(contractPayload.SystemPrompt, docA.RootElement.GetProperty("input")[0].GetProperty("content").GetString(),
                    "SystemPrompt already containing 'JSON' must be sent byte-for-byte unchanged");
            }

            // Case B: Bare prompts where NEITHER SystemPrompt nor UserPrompt mentions "json" -> transport guard ensures input mentions JSON.
            var barePayload = PromptRedactor.RedactPayload("Be concise and accurate.", "Check foil span limits.", [], RedactionContext.Empty);
            var resB = await oaiTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, barePayload, 2048, 30));
            Equal(true, resB.Succeeded, $"Expected /v1/responses 200 OK even on bare prompt without 'json', got {resB.ErrorCode}: {resB.ErrorMessage}");
        }

        // 2. Siblings: OpenAiCompatible (/v1/chat/completions) and XaiGrok (/v1/chat/completions) with bare prompts lacking "json"
        // must also satisfy the messages "json" precondition for response_format.type == "json_object", while keeping prompts containing "JSON" unchanged.
        using (var strictChatServer = new OpenAiMockHandler((_, bytes) =>
        {
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            bool usesJsonObject = root.TryGetProperty("response_format", out var rf) &&
                string.Equals(rf.GetProperty("type").GetString(), "json_object", StringComparison.Ordinal);
            if (usesJsonObject)
            {
                bool msgHasJson = root.TryGetProperty("messages", out var msgs) &&
                    msgs.ValueKind == JsonValueKind.Array &&
                    msgs.EnumerateArray().Any(m =>
                        m.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String &&
                        (c.GetString() ?? "").Contains("json", StringComparison.OrdinalIgnoreCase));
                if (!msgHasJson)
                {
                    return (400, """{"error":{"message":"'messages' must contain the word 'json' in some form, to use 'response_format' of type 'json_object'.","type":"invalid_request_error","param":"messages","code":null}}""");
                }
            }
            return (200, chatOkJson);
        }))
        using (var chatTransport = new ByokLlmTransport(strictChatServer))
        {
            var bare = PromptRedactor.RedactPayload("System instructions.", "Design foil.", [], RedactionContext.Empty);
            var compatOk = await chatTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.OpenAiCompatible, "http://127.0.0.1:11434", "llama3", Key, bare, 1024, 30));
            Equal(true, compatOk.Succeeded, $"OpenAiCompatible /v1/chat/completions failed json_object invariant: {compatOk.ErrorMessage}");

            var grokOk = await chatTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.XaiGrok, "https://api.x.ai", "grok-4.7", Key, bare, 1024, 30));
            Equal(true, grokOk.Succeeded, $"XaiGrok /v1/chat/completions failed json_object invariant: {grokOk.ErrorMessage}");
        }

        // 3. Deterministic wire/model HTTP 400 (e.g. text.format / model_not_found) or HTTP 404 during live eval short-circuits
        // remaining live cases (1 request at maxConcurrentCases=1 instead of 17 duplicate failures).
        const string deterministic400Json = """{"error":{"code":"model_not_found","message":"The requested model 'gpt-nonexistent' does not exist.","param":"model","type":"invalid_request_error"}}""";
        using (var badModelServer = new OpenAiMockHandler((_, _) => (400, deterministic400Json)))
        using (var badModelTransport = new ByokLlmTransport(badModelServer))
        {
            var openAiProfile = new ProviderProfile(AssistantProviderKind.OpenAiCompatible, true, "https://api.openai.com", "gpt-nonexistent");
            var store = new AssistantServiceTests.InMemorySettingsStore(new AssistantSettings(
                AssistantSettings.FormatId, AssistantSettings.CurrentVersion,
                [openAiProfile],
                ActiveProvider: AssistantProviderKind.OpenAiCompatible,
                CouncilRoster: [], CoordinatorProvider: null, EvalReceipts: []));
            var creds = new AssistantServiceTests.InMemoryCredentialStore();
            creds.WriteKey(AssistantProviderKind.OpenAiCompatible, Key);
            var svc = new AssistantService(creds, store, badModelTransport);

            var run = await svc.RunEvaluationAsync(
                liveWire: true,
                targetModelId: null,
                progress: null,
                maxConcurrentCases: 1,
                ct: default);
            Equal(1, badModelServer.Calls, $"Deterministic config HTTP 400 should short-circuit after 1 call, got {badModelServer.Calls}");
            Equal(AssistantEvalSuite.LiveCaseCount, run.Receipt.CaseResults!.Count(c =>
                c.SentToModel && c.OutcomeKind == AssistantEvalCaseOutcomeKind.TransportError && c.ErrorCode == "ASSISTANT-HTTP-400"));
        }
    }

    private sealed class TransientFaultEvalHandler : HttpMessageHandler
    {
        private readonly IReadOnlyDictionary<string, string> fixturesByPrompt;
        private int totalCalls;
        private int peakInFlight;
        private int currentInFlight;
        private int sawDefaultFloor16384;
        private int sawEscalated32768;
        public int PeakInFlight => Volatile.Read(ref peakInFlight);
        public int TotalCalls => Volatile.Read(ref totalCalls);
        public bool SawDefaultFloor16384 => Volatile.Read(ref sawDefaultFloor16384) > 0;
        public bool SawEscalated32768 => Volatile.Read(ref sawEscalated32768) > 0;

        public TransientFaultEvalHandler(IReadOnlyDictionary<string, string> fixturesByPrompt) =>
            this.fixturesByPrompt = fixturesByPrompt;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            int callNo = Interlocked.Increment(ref totalCalls);
            int cur = Interlocked.Increment(ref currentInFlight);
            int prevPeak;
            while (cur > (prevPeak = Volatile.Read(ref peakInFlight)))
                Interlocked.CompareExchange(ref peakInFlight, cur, prevPeak);

            try
            {
                string bodyText = await request.Content!.ReadAsStringAsync(ct).ConfigureAwait(false);
                using (var reqDoc = JsonDocument.Parse(bodyText))
                {
                    if (reqDoc.RootElement.TryGetProperty("max_completion_tokens", out var mct) && mct.TryGetInt32(out int tok))
                    {
                        if (tok == AssistantSettings.DefaultPerRequestMaxTokens)
                            Interlocked.Increment(ref sawDefaultFloor16384);
                        if (tok == AssistantSettings.MaxPerRequestMaxTokens)
                            Interlocked.Increment(ref sawEscalated32768);
                    }
                }
                // Inject 1 transient HTTP 529 overloaded error (#1), 1 transient socket reset (#2), and 1 stochastic thinking-token truncation (#3).
                if (callNo == 1)
                {
                    var overload = new HttpResponseMessage((HttpStatusCode)529)
                    {
                        Content = new StringContent("""{"error":{"type":"overloaded_error","message":"Overloaded"}}""", Encoding.UTF8, "application/json")
                    };
                    overload.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
                    return overload;
                }
                if (callNo == 2)
                {
                    throw new HttpRequestException("Simulated transient keep-alive socket reset");
                }
                if (callNo == 3)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("""{"choices":[{"message":{"content":"{"},"finish_reason":"length"}],"usage":{"prompt_tokens":100,"completion_tokens":16384,"completion_tokens_details":{"reasoning_tokens":16380}}}""", Encoding.UTF8, "application/json")
                    };
                }

                // Small 25 ms delay so concurrent sample slots overlap measurably (`PeakInFlight >= 4` at `maxConcurrentCases: 8`).
                await Task.Delay(25, ct).ConfigureAwait(false);

                string matchedJson = "{}";
                foreach (var (promptText, expectedRaw) in fixturesByPrompt)
                {
                    if (bodyText.Contains(JsonEncodedText.Encode(promptText).ToString(), StringComparison.Ordinal))
                    {
                        matchedJson = expectedRaw;
                        break;
                    }
                }

                string reply = JsonSerializer.Serialize(new
                {
                    choices = new[] { new { message = new { content = matchedJson }, finish_reason = "stop" } },
                    usage = new { prompt_tokens = 100, completion_tokens = 50, completion_tokens_details = new { reasoning_tokens = 6500 } }
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(reply, Encoding.UTF8, "application/json")
                };
            }
            finally
            {
                Interlocked.Decrement(ref currentInFlight);
            }
        }
    }

    private static async Task CrossProviderEvalResilienceRegressions()
    {
        // 1. Bearer key outer whitespace (e.g. clipboard trailing \r\n or spaces) trims cleanly without FormatException or ASSISTANT-NO-KEY,
        // while interior whitespace/control characters are refused cleanly with ASSISTANT-NO-KEY.
        using (var grokMock = new OpenAiMockHandler((req, _) =>
        {
            Equal("xai-clipboard-trimmed-key-12345678901234567890", req.Headers.Authorization?.Parameter);
            return (200, """{"choices":[{"message":{"content":"{\"ok\":true}"},"finish_reason":"stop"}],"usage":{"prompt_tokens":10,"completion_tokens":5}}""");
        }))
        using (var grokTransport = new ByokLlmTransport(grokMock))
        {
            var p = PromptRedactor.RedactPayload("Reply in JSON.", "Ping.", [], RedactionContext.Empty);
            var trimmedOk = await grokTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.XaiGrok, "https://api.x.ai", "grok-4.7",
                "  xai-clipboard-trimmed-key-12345678901234567890\r\n", p, 1024, 30));
            Equal(true, trimmedOk.Succeeded, $"Outer whitespace on API key should trim cleanly, got {trimmedOk.ErrorCode}: {trimmedOk.ErrorMessage}");

            var interiorSpace = await grokTransport.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.XaiGrok, "https://api.x.ai", "grok-4.7",
                "xai-bad interior-space-12345678901234567890", p, 1024, 30));
            Equal(false, interiorSpace.Succeeded);
            Equal("ASSISTANT-NO-KEY", interiorSpace.ErrorCode);
        }

        // 2. Live eval recovers from transient HTTP 529 (Overloaded) + transient HttpRequestException (socket reset) AND
        // overlaps samples concurrently (`PeakInFlight >= 4` at `maxConcurrentCases: 8`), passing 100% of items!
        var fixtures = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .Where(AssistantEvalSuite.SentToModelWhenLive)
            .ToDictionary(c => c.Prompt, c => c.ExpectedRawResponse, StringComparer.Ordinal);

        using var handler = new TransientFaultEvalHandler(fixtures);
        using var transport = new ByokLlmTransport(handler);
        var grokProfile = new ProviderProfile(AssistantProviderKind.XaiGrok, true, "https://api.x.ai", "grok-4.7",
            PerRequestMaxTokens: 8192, DailyRequestCap: 50, TimeoutSeconds: 90);
        var store = new AssistantServiceTests.InMemorySettingsStore(new AssistantSettings(
            AssistantSettings.FormatId, AssistantSettings.CurrentVersion,
            [grokProfile],
            ActiveProvider: AssistantProviderKind.XaiGrok,
            CouncilRoster: [], CoordinatorProvider: null, EvalReceipts: []));
        var creds = new AssistantServiceTests.InMemoryCredentialStore();
        creds.WriteKey(AssistantProviderKind.XaiGrok, Key);
        var svc = new AssistantService(creds, store, transport);

        var evalRes = await svc.RunEvaluationAsync(
            liveWire: true,
            targetModelId: "grok-4.7",
            progress: null,
            maxConcurrentCases: 8,
            ct: default);
        Equal(true, evalRes.Receipt.AllActiveItemsMetThreshold,
            "Live eval must recover from transient HTTP 529 + transient socket reset + 1x truncation and pass all active items");
        Equal(false, evalRes.Eligibility.HasTransportError);
        Equal(AssistantEvalSuite.LiveRequestCount + 3, handler.TotalCalls,
            $"Expected {AssistantEvalSuite.LiveRequestCount} requests + 3 transient retries, got {handler.TotalCalls}");
        Equal(true, handler.PeakInFlight >= 4,
            $"Expected sample-level request concurrency PeakInFlight >= 4 under maxConcurrentCases=8, got {handler.PeakInFlight}");
        Equal(true, handler.SawDefaultFloor16384,
            "Remote HTTPS live eval must elevate legacy 8192 profile cap to DefaultPerRequestMaxTokens (16384)");
        Equal(true, handler.SawEscalated32768,
            "Truncation retry on remote HTTPS must escalate token cap to MaxPerRequestMaxTokens (32768)");

        // 3. Mid-case concurrent terminalAccountError (HTTP 402 after 2 passing 200 OK samples) must fold partial (< 5) sample cases
        // into OutcomeKind == TransportError (never ModelFailure).
        int midCaseCalls = 0;
        using var midCaseAbortServer = new OpenAiMockHandler((_, bytes) =>
        {
            int n = Interlocked.Increment(ref midCaseCalls);
            if (n <= 2)
            {
                string bodyStr = Encoding.UTF8.GetString(bytes);
                string matched = fixtures.FirstOrDefault(kv =>
                    bodyStr.Contains(JsonEncodedText.Encode(kv.Key).ToString(), StringComparison.Ordinal)).Value ?? "{}";
                string ok = JsonSerializer.Serialize(new
                {
                    choices = new[] { new { message = new { content = matched }, finish_reason = "stop" } },
                    usage = new { prompt_tokens = 10, completion_tokens = 10 }
                });
                return (200, ok);
            }
            return (402, """{"error":{"code":"credit_balance_exhausted","message":"Out of credits."}}""");
        });
        using var midCaseTransport = new ByokLlmTransport(midCaseAbortServer);
        var midCaseSvc = new AssistantService(creds, store, midCaseTransport);
        var midRun = await midCaseSvc.RunEvaluationAsync(
            liveWire: true,
            targetModelId: "grok-4.7",
            progress: null,
            maxConcurrentCases: 4,
            ct: default);
        Equal(true, midRun.Eligibility.HasTransportError);
        Equal(0, midRun.Receipt.CaseResults!.Count(c => c.OutcomeKind == AssistantEvalCaseOutcomeKind.ModelFailure),
            "Partial (< 5) samples interrupted by terminalAccountError must fold to TransportError, never ModelFailure");
        Equal(AssistantEvalSuite.LiveCaseCount, midRun.Receipt.CaseResults!.Count(c =>
            c.SentToModel && c.OutcomeKind == AssistantEvalCaseOutcomeKind.TransportError && c.ErrorCode == "ASSISTANT-QUOTA-EXHAUSTED"));
    }

    private const string Key = "synthetic+/=key";
    private const string Stop = """{"candidates":[{"finishReason":"STOP","content":{"parts":[{"text":"{}"}]}}]}""";

    private sealed class Loopback : HttpMessageHandler
    {
        public int Calls;
        public string Body = Stop;
        public int Status = 200;
        public int Retry = 100;
        public byte[] Bytes = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Equal(HttpMethod.Post, request.Method);
            Equal("http://127.0.0.1/v1beta/models/gemini-4-carbon:generateContent", request.RequestUri!.AbsoluteUri);
            Equal(Key, request.Headers.GetValues("x-goog-api-key").Single());
            Equal(false, request.Headers.Contains("x-api-key") || request.Headers.Contains("Authorization"));
            Bytes = await request.Content!.ReadAsByteArrayAsync(ct);
            var response = new HttpResponseMessage((HttpStatusCode)Status) { Content = new StringContent(Body) };
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(Retry));
            return response;
        }
    }

    private static async Task Persistence([CallerFilePath] string source = "")
    {
        const AssistantProviderKind google = AssistantProviderKind.GoogleGemini;
        // Analysis references only Core. Bind its store interfaces to the matching solution build,
        // keeping file-writing checks out of the Core harness's umask-independent partition.
        const string assemblyName = "CfdWorkbench.Persistence";
        var configuration = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "src", assemblyName,
            "bin", configuration, "net10.0", assemblyName + ".dll"));
        if (!File.Exists(path)) throw new InvalidOperationException("Build CFDWorkbench.slnx before the store integration test.");
        var assembly = Assembly.LoadFrom(path);
        Type Adapter(string name) => assembly.GetType(assemblyName + ".Assistant." + name, throwOnError: true)!;
        var credentials = (ICredentialStore)Activator.CreateInstance(Adapter("OsCredentialStore"), "CfdWorkbench/BYOK")!;
        var target = credentials.GetType().GetMethod("TargetName")!
            .CreateDelegate<Func<AssistantProviderKind, string>>(credentials);
        Equal("CfdWorkbench/BYOK/google-gemini", target(google));
        Equal("CfdWorkbench/BYOK/xai-grok", target(AssistantProviderKind.XaiGrok));
        Equal(4, Enum.GetValues<AssistantProviderKind>().Select(target).Distinct().Count());
        Equal("ASSISTANT-PROVIDER-UNKNOWN", credentials.ReadKey((AssistantProviderKind)42).ErrorCode);
        var directory = Directory.CreateTempSubdirectory("cfdw-profile-");
        try
        {
            IAssistantSettingsStore Open() =>
                (IAssistantSettingsStore)Activator.CreateInstance(Adapter("AssistantSettingsStore"), directory.FullName)!;
            var store = Open();
            string assistantDirectory = Path.Combine(directory.FullName, "assistant");
            string settingsPath = Path.Combine(assistantDirectory, "assistant.json");
            Directory.CreateDirectory(assistantDirectory);
            byte[] original = """{ "format":"cfdw-assistant", "version":1,"providerKind":"Anthropic","endpointUrl":"https://api.anthropic.com","modelId":"claude-fable-5-2","optionalFastModelId":"fast","perRequestMaxTokens":1024,"timeoutSeconds":30,"dailyRequestCap":1,"evalReceipts":[] }"""u8.ToArray();
            string backup = Path.Combine(assistantDirectory, "assistant.v1.bak");
            var items = AssistantEvalSuite.GetSuiteDefinition().Select(d => new AssistantEvalItemResult(
                d.ItemId, d.Title, d.Reserved ? 0 : d.Cases.Count, d.Reserved ? 0 : d.Cases.Count,
                d.Reserved ? 0 : 1, d.Threshold, d.Reserved, !d.Reserved)).ToArray();
            var receipt = AssistantEvalSuite.BuildReceipt(AssistantProviderKind.Anthropic, AssistantSettings.DefaultAnthropicEndpoint,
                AssistantSettings.DefaultModelId, DateTimeOffset.UnixEpoch, items, AssistantEvalMode.Live);
            var options = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
            options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
            string receipts = System.Text.Json.JsonSerializer.Serialize(new[] { receipt }, options);
            original = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original).Replace("[]", receipts));
            File.WriteAllBytes(settingsPath, original);
            File.WriteAllText(backup, "collision");
            var collision = await store.LoadSettingsAsync();
            Equal(false, collision.NeverWrite);
            Equal("fast", collision.Settings.OptionalFastModelId);
            Equal("ASSISTANT-IO", (await store.SaveSettingsAsync(collision.Settings)).Code);
            Equal("collision", File.ReadAllText(backup));
            Equal(true, original.SequenceEqual(File.ReadAllBytes(settingsPath)));
            File.Delete(backup);
            var stamp = File.GetLastWriteTimeUtc(settingsPath);
            var load = await store.LoadSettingsAsync();
            Equal(false, load.NeverWrite, string.Join(",", load.Codes));
            Equal(2, load.Settings.Version);
            Equal(1, load.Settings.LoadedSchemaVersion);
            Equal(false, File.Exists(backup));
            Equal(stamp, File.GetLastWriteTimeUtc(settingsPath));
            Equal(true, original.SequenceEqual(File.ReadAllBytes(settingsPath)));
            Equal("fast", load.Settings.OptionalFastModelId);
            Equal(receipt.ReceiptId, CouncilSeatSpec.Resolve(load.Settings, AssistantProviderKind.Anthropic, 0).ReceiptId);
            var profiles = load.Settings with
            {
                Providers = [.. load.Settings.Providers, new(google, true, AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon", DailyRequestCap: 1)],
                ActiveProvider = google, CouncilRoster = [google, AssistantProviderKind.Anthropic], CoordinatorProvider = google
            };
            File.AppendAllText(settingsPath, " ");
            Equal("ASSISTANT-SETTINGS-CHANGED", (await store.SaveSettingsAsync(profiles)).Code);
            Equal(false, File.Exists(backup));
            File.WriteAllBytes(settingsPath, original);
            Equal(true, (await store.SaveSettingsAsync(profiles)).Succeeded);
            Equal(true, original.SequenceEqual(File.ReadAllBytes(backup)));
            Equal(0, Directory.GetFiles(assistantDirectory, "*.tmp").Length);
            var other = Open();
            var current = (await other.LoadSettingsAsync()).Settings;
            Equal(2, current.LoadedSchemaVersion);
            Equal("gemini-4-carbon", current.ModelId);
            Equal(receipt.ContentHash, current.EvalReceipts.Single().ContentHash);
            Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(current.EvalReceipts.Single()));
            Equal("gemini-4-carbon", FrontierModelId.Resolve(current).Value);
            Equal(2, current.CouncilRoster.Count);
            Equal(true, original.SequenceEqual(File.ReadAllBytes(backup)));
            Equal(false, (await store.SaveSettingsAsync(current with { CouncilRoster = [google, google] })).Succeeded);
            Equal(false, (await store.SaveSettingsAsync(current with { ModelId = "bad/path" })).Succeeded);
            foreach (var (endpoint, code) in new[]
            {
                ("bad uri", "ASSISTANT-ENDPOINT"),
                ("https://user@host", "ASSISTANT-ENDPOINT"),
                ("http://example.org", "ASSISTANT-ENDPOINT-INSECURE"),
                ("http://localhost.example.org", "ASSISTANT-ENDPOINT-INSECURE"),
                ("http://127.0.0.2", "ASSISTANT-ENDPOINT-INSECURE"),
                ("http://127.1", "ASSISTANT-ENDPOINT-INSECURE"),
                ("http://0.0.0.0", "ASSISTANT-ENDPOINT-INSECURE"),
                ("https://[::]", "ASSISTANT-ENDPOINT-INSECURE"),
                ("ftp://localhost", "ASSISTANT-ENDPOINT-INSECURE"),
                (current.EndpointUrl + "?key=x", "ASSISTANT-ENDPOINT-QUERY"),
                (current.EndpointUrl + "#section", "ASSISTANT-ENDPOINT-QUERY"),
                (current.EndpointUrl + "/v1", "ASSISTANT-ENDPOINT-PATH"),
                ("http://host/?key=AIza" + new string('X', 35), "ASSISTANT-SECRET-FORBIDDEN")
            })
                Equal(code, (await store.SaveSettingsAsync(current with { EndpointUrl = endpoint })).Code, endpoint);
            foreach (string host in new[] { "localhost", "127.0.0.1", "[::1]" })
                Equal(true, (await store.SaveSettingsAsync(current with { EndpointUrl = $"http://{host}:8080" })).Succeeded);
            Equal(true, (await store.SaveSettingsAsync(current)).Succeeded);
            Equal("ASSISTANT-SECRET-FORBIDDEN", (await store.SaveSettingsAsync(current with { ModelId = "AIza" + new string('X', 35) })).Code);
            var attempt = new AssistantAuditEntry("one", DateTimeOffset.UtcNow, AssistantArea.Cad,
                AssistantProposalKind.SetupSeed, google, current.EndpointUrl, current.ModelId, "hash", 100,
                "consented", "reserved", null, null, null, null);
            var race = await Task.WhenAll(store.ReserveRequestCreditAsync(attempt, 1),
                other.ReserveRequestCreditAsync(attempt with { RequestId = "two" }, 1));
            Equal(1, race.Count(x => x));
            var reserved = (await store.ReadAuditEntriesAsync()).Single();
            Equal(true, await store.AppendAuditEntryAsync(reserved with { Verdict = "shown" }));
            Equal(1, (await store.ReadAuditEntriesAsync()).Count);
            var today = DateOnly.FromDateTime(attempt.TimestampUtc.UtcDateTime);
            Equal(1, await store.CountDailyRequestsUtcAsync(google, today));
            Equal(0, await store.CountDailyRequestsUtcAsync(google, today.AddDays(1)));
            Equal(true, await other.ReserveRequestCreditAsync(attempt with { RequestId = "three",
                ProviderKind = AssistantProviderKind.Anthropic, ModelId = load.Settings.ModelId, EndpointOrigin = load.Settings.EndpointUrl }, 1));
            await CouncilDispatch(store, current);
            File.AppendAllText(Path.Combine(assistantDirectory, "assistant-audit.jsonl"), "invalid\n");
            Equal(false, await store.ReserveRequestCreditAsync(attempt with { RequestId = "four" }, 5));
            const string future = """{"format":"cfdw-assistant","version":42,"future":true}""";
            File.WriteAllText(settingsPath, future);
            Equal(AssistantSettings.FutureVersionCode, (await store.SaveSettingsAsync(current)).Code);
            var readOnly = await other.LoadSettingsAsync();
            Equal(true, readOnly.NeverWrite && readOnly.Settings.FutureVersionReadOnly);
            Equal(42, readOnly.Settings.LoadedSchemaVersion);
            Equal(AssistantSettings.FutureVersionCode, (await other.SaveSettingsAsync(readOnly.Settings with { EvalReceipts = [] })).Code);
            Equal(future, File.ReadAllText(settingsPath));
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task CouncilDispatch(IAssistantSettingsStore store, AssistantSettings settings)
    {
        // Both providers have used one request. Only Gemini has room for a second.
        const AssistantProviderKind google = AssistantProviderKind.GoogleGemini;
        const AssistantProviderKind active = AssistantProviderKind.Anthropic;
        var loopback = settings with { EndpointUrl = "http://127.0.0.1", DailyRequestCap = 2 };
        Equal(true, (await store.SaveSettingsAsync(loopback)).Succeeded);
        var receipt = await AssistantServiceTests.SeedPassingLiveReceiptAsync(store);
        var profiles = (await store.LoadSettingsAsync()).Settings with { ActiveProvider = active };
        Equal(true, (await store.SaveSettingsAsync(profiles)).Succeeded);
        var seat = CouncilSeatSpec.Resolve(profiles, google, 1);
        Equal(receipt.ReceiptId, seat.ReceiptId);
        var keys = new AssistantServiceTests.InMemoryCredentialStore();
        keys.WriteKey(google, Key);
        using var handler = new Loopback();
        using var transport = new ByokLlmTransport(handler);
        var service = new AssistantService(keys, store, transport);
        string packet = new('b', 64);
        var input = new AssistantValidationInput(AssistantArea.Setup, AssistantProposalKind.WingStrategy,
            PacketBlake3: packet, CouncilStage: "open");
        var request = new AssistantPreviewRequest(input.Area, input.ProposalKind, "system", "brief",
            ValidationContext: input, CouncilSeat: seat);
        Equal(false, (await service.PreparePreviewAsync(request with { ProposalKind = AssistantProposalKind.SetupSeed })).Allowed);
        Equal(false, (await service.PreparePreviewAsync(request with { CouncilSeat = seat with { ReceiptId = "stale" } })).Allowed);
        var preview = await service.PreparePreviewAsync(request);
        Equal(true, preview.Allowed, preview.BlockCode ?? "");
        Equal(1, preview.DailyUsedUtc);
        Equal(2, preview.DailyCap);
        var call = preview.Prepared!;
        Equal(google, call.SettingsSnapshot.ProviderKind);
        Equal(active, (await store.LoadSettingsAsync()).Settings.ActiveProvider);
        Equal(true, call.Payload.CanonicalWirePreview.Contains(packet, StringComparison.Ordinal));
        Task<AssistantExecutionResult> Send() => service.ExecuteConsentedAsync(call, call.Payload.PayloadSha256, input);
        Equal("WING-COUNCIL-STALE-PACKET", (await service.ExecuteConsentedAsync(call, call.Payload.PayloadSha256,
            input with { PacketBlake3 = null })).ErrorCode);
        Equal("WING-COUNCIL-STAGE", (await service.ExecuteConsentedAsync(call, call.Payload.PayloadSha256,
            input with { CouncilStage = null })).ErrorCode);
        Equal(true, (await store.SaveSettingsAsync(profiles with { EvalReceipts = settings.EvalReceipts })).Succeeded);
        Equal("ASSISTANT-UNEVALUATED", (await Send()).ErrorCode);
        var disabled = profiles with
        {
            Providers = profiles.Providers.Select(p => p.ProviderKind == google ? p with { Enabled = false } : p).ToArray(),
            CouncilRoster = [], CoordinatorProvider = null
        };
        Equal(true, (await store.SaveSettingsAsync(disabled)).Succeeded);
        Equal("ASSISTANT-PROVIDER-DISABLED", (await Send()).ErrorCode);
        Equal(false, (await service.PreparePreviewAsync(request)).Allowed);
        Equal(0, handler.Calls);
        Equal(true, (await store.SaveSettingsAsync(profiles)).Succeeded);
        string response = AssistantResponseContracts.For(input.ProposalKind).Single.Example[..^1] +
            ",\"packetBlake3\":\"" + packet + "\",\"thesis\":\"Glide\"}";
        handler.Body = Stop.Replace("\"{}\"", JsonSerializer.Serialize(response));
        var sent = await Send();
        Equal(true, sent.Succeeded, sent.ErrorCode ?? "");
        Equal("Glide", sent.Validation!.WingStrategy!.Thesis);
        Equal(google, sent.AuditEntry.ProviderKind);
        Equal(active, (await store.LoadSettingsAsync()).Settings.ActiveProvider);
        Equal("ASSISTANT-DAILY-CAP", (await service.PreparePreviewAsync(request)).BlockCode);
        Equal(1, handler.Calls);
    }

    private static async Task Service()
    {
        const AssistantProviderKind google = AssistantProviderKind.GoogleGemini;
        var settings = AssistantSettings.CreateDefault();
        var store = new AssistantServiceTests.InMemorySettingsStore(settings with
        {
            Providers = [.. settings.Providers,
                new(google, true, "http://127.0.0.1", "gemini-4-carbon"),
                new(AssistantProviderKind.OpenAiCompatible, true, AssistantSettings.DefaultOpenAiEndpoint, "gpt-6.3-astra")],
            ActiveProvider = google
        });
        var credentials = new AssistantServiceTests.InMemoryCredentialStore();
        credentials.WriteKey(google, Key);
        using var handler = new Loopback();
        using var transport = new ByokLlmTransport(handler);
        var service = new AssistantService(credentials, store, transport);
        var request = new AssistantPreviewRequest(AssistantArea.Setup, AssistantProposalKind.WingStrategy, "system", "brief");
        Equal(FrontierModelId.Refusal, (await service.PreparePreviewAsync(request with { ModelIdOverride = "fast" })).BlockCode);
        var passed = await AssistantServiceTests.SeedPassingLiveReceiptAsync(store);
        var seat = CouncilSeatSpec.Resolve(store.Current, google, 0);
        Equal(passed.ReceiptId, seat.ReceiptId);
        var preview = await service.PreparePreviewAsync(request);
        Equal(true, preview.Allowed, preview.Message ?? "");
        var call = preview.Prepared!;
        Equal("gemini-4-carbon", call.Frontier!.Value);
        var input = new AssistantValidationInput(request.Area, request.ProposalKind);
        credentials.DeleteKey(google);
        Equal("ASSISTANT-NO-KEY", (await service.ExecuteConsentedAsync(call, call.Payload.PayloadSha256, input)).ErrorCode);
        credentials.WriteKey(google, Key);
        var failed = AssistantEvalSuite.BuildReceipt(google, passed.EndpointOrigin, passed.ModelId,
            passed.EvaluatedAtUtc.AddMinutes(1), passed.Items.Select(i => i.Reserved ? i :
                i with { PassedCases = 0, PassRate = 0, MetThreshold = false }).ToArray(), AssistantEvalMode.Live);
        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(failed));
        Equal(false, failed.AllActiveItemsMetThreshold);
        await store.SaveSettingsAsync(store.Current with { EvalReceipts = [passed, failed] });
        Equal(false, (await service.ExecuteConsentedAsync(call, call.Payload.PayloadSha256, input)).Succeeded);
        Equal(0, handler.Calls);
        await store.SaveSettingsAsync(store.Current with { EvalReceipts = [passed] });
        handler.Status = 401;
        var result = await service.ExecuteConsentedAsync(call, call.Payload.PayloadSha256, input);
        Equal(1, handler.Calls);
        Equal("ASSISTANT-AUTH-FAILED", result.ErrorCode);
        Equal(Convert.ToHexStringLower(SHA256.HashData(handler.Bytes)), result.AuditEntry.PayloadSha256);
        Equal(1, store.AuditEntries.Count(e => e.ConsentAction == "consented"));
    }

    private static async Task Wire()
    {
        using var handler = new Loopback();
        using var transport = new ByokLlmTransport(handler);
        var payload = PromptRedactor.RedactPayload("system", "ask α", [], RedactionContext.Empty);
        var request = new LlmTransportRequest(AssistantProviderKind.GoogleGemini, "http://127.0.0.1",
            "gemini-4-carbon", Key, payload, 512, 20, """{"type":"object"}""");
        foreach (string model in new[] { "a/b", "..", "a?", "x#", "a:b", "end\n", " m" })
            Equal("ASSISTANT-MODEL-ID-INVALID", (await transport.SendAsync(request with { ModelId = model })).ErrorCode);
        Equal("ASSISTANT-PROVIDER-UNKNOWN", (await transport.SendAsync(request with { ProviderKind = (AssistantProviderKind)77 })).ErrorCode);
        Equal("ASSISTANT-ENDPOINT-QUERY", (await transport.SendAsync(request with { EndpointUrl = request.EndpointUrl + "?key=x" })).ErrorCode);
        Equal(false, (await transport.SendAsync(request with { ApiKey = "a\r\nb" })).Succeeded);
        Equal(0, handler.Calls);
        var response = await transport.SendAsync(request);
        Equal(1, handler.Calls);
        Equal("{}", response.RawText, response.ErrorMessage ?? "");
        Equal(null, response.UsageInputTokens);
        Equal(null, response.UsageOutputTokens);
        Equal(Convert.ToHexStringLower(SHA256.HashData(handler.Bytes)), response.PayloadSha256);
        using var json = JsonDocument.Parse(handler.Bytes);
        var root = json.RootElement;
        Equal(payload.SystemPrompt, root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        Equal(payload.UserPrompt, root.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
        var config = root.GetProperty("generationConfig");
        Equal(0, config.GetProperty("temperature").GetInt32());
        Equal(512, config.GetProperty("maxOutputTokens").GetInt32());
        Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Equal("object", config.GetProperty("responseJsonSchema").GetProperty("type").GetString());
        handler.Body = Stop.Replace("\"candidates\"", "\"usageMetadata\":{\"promptTokenCount\":12,\"candidatesTokenCount\":5,\"thoughtsTokenCount\":3},\"candidates\"");
        response = await transport.SendAsync(request);
        Equal(12, response.UsageInputTokens);
        Equal(5, response.UsageOutputTokens);
        Equal(3, response.UsageThoughtsTokens);
        foreach (string reason in new[] { "SAFETY", "RECITATION", "MAX_TOKENS" })
        {
            handler.Body = Stop.Replace("STOP", reason);
            Equal(reason == "MAX_TOKENS" ? "ASSISTANT-RESPONSE-TRUNCATED" : "ASSISTANT-MODEL-REFUSED", (await transport.SendAsync(request)).ErrorCode);
        }
        foreach (var bad in new[] { Stop.Replace("\"text\"", "\"text\":\"x\",\"text\""), new string('[', 17) + new string(']', 17), "{}" })
        {
            handler.Body = bad;
            Equal(AssistantTransportErrorKind.MalformedResponse, (await transport.SendAsync(request)).ErrorKind);
        }
        handler.Body = new string('x', ByokLlmTransport.MaxResponseBytes + 1);
        Equal(AssistantTransportErrorKind.ResponseTooLarge, (await transport.SendAsync(request)).ErrorKind);
        string[] secrets = [Key, Uri.EscapeDataString(Key), Convert.ToBase64String(Encoding.UTF8.GetBytes(Key)), "otherSecret"];
        handler.Body = string.Join(" ", secrets.Take(3)) + " \"X-Goog-Api-Key\": \"otherSecret\"";
        foreach (int status in new[] { 400, 401, 403, 429, 503 })
        {
            handler.Status = status;
            response = await transport.SendAsync(request);
            Equal(status switch { 401 or 403 => AssistantTransportErrorKind.AuthenticationFailed,
                429 => AssistantTransportErrorKind.RateLimitedOrQuota, _ => AssistantTransportErrorKind.ProviderError }, response.ErrorKind);
            if (status is 429 or 503) Equal(60, response.RetryAfterSeconds);
            foreach (string secret in secrets) Equal(false, response.ErrorMessage!.Contains(secret, StringComparison.Ordinal));
        }
        handler.Status = 429;
        handler.Retry = 0;
        Equal(1, (await transport.SendAsync(request)).RetryAfterSeconds);
        handler.Status = 400;
        handler.Body = """{"error":{"details":[{"reason":"API_KEY_INVALID"}]}}""";
        Equal(AssistantTransportErrorKind.AuthenticationFailed, (await transport.SendAsync(request)).ErrorKind);
    }

    private sealed class SseMockHandler(Func<HttpRequestMessage, byte[], string> sseBuilder) : HttpMessageHandler
    {
        public string? LastUri;
        public byte[] LastBytes = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastUri = request.RequestUri!.AbsoluteUri;
            LastBytes = await request.Content!.ReadAsByteArrayAsync(ct);
            string sse = sseBuilder(request, LastBytes);
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
            };
            return resp;
        }
    }

    private static async Task FourProviderSseStreamingAndUnifiedWingCommandAsync()
    {
        // 1. /wing <brief flags or natural brief> defaults to Subcommand == "run" (full end-to-end loop),
        //    while distinct surgical subcommands (/wing brief, /wing strategize, /wing council, /wing goal-seek, /wing promote) remain intact.
        var flagRun = StudioSlashCommandParser.Parse("/wing --discipline downwind --mass-kg 85 --kit-kg 11 --speeds-kn 10,16,22 --max-span-m 1.05");
        Equal(true, flagRun.IsValid, flagRun.ErrorMessage ?? "expected /wing <flags> to parse as end-to-end run");
        var wingRun = (StudioSlashCommand.Wing)flagRun.Command!;
        Equal("run", wingRun.Subcommand, "/wing <flags> must map to end-to-end 'run' subcommand");
        Equal("downwind", wingRun.Brief?.Discipline, "parsed discipline");
        Equal(85.0, wingRun.Brief?.MassKg, "parsed mass");

        var naturalRun = StudioSlashCommandParser.Parse("/wing design a surf wing for an 80 kg rider");
        Equal(true, naturalRun.IsValid, naturalRun.ErrorMessage ?? "expected /wing <natural brief> to parse as end-to-end run");
        Equal("run", ((StudioSlashCommand.Wing)naturalRun.Command!).Subcommand, "/wing <natural> must map to 'run'");

        Equal("brief", ((StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing brief --discipline downwind --mass-kg 85 --speeds-kn 10,16").Command!).Subcommand);
        Equal("strategize", ((StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing strategize").Command!).Subcommand);
        Equal("goal-seek", ((StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek").Command!).Subcommand);
        Equal("council", ((StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing council").Command!).Subcommand);
        Equal("council-stop", ((StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing council stop").Command!).Subcommand);
        Equal("promote", ((StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing promote g1-alpha").Command!).Subcommand);

        // 2. TimeoutSeconds == 0 means no wall-clock duration cutoff (EffectiveTimeoutSeconds(0) == 0).
        Equal(0, ByokLlmTransport.EffectiveTimeoutSeconds(0), "0 means no wall-clock timeout (manual Cancel)");

        // 3. Four-provider text/event-stream SSE parsing (verified against live provider wire formats).
        var payload = PromptRedactor.RedactPayload("Respond with valid JSON.", "Return {\"ok\":true} as JSON.", [], RedactionContext.Empty);

        // 3a. Anthropic SSE (/v1/messages)
        const string anthropicSse =
            "event: message_start\n" +
            "data: {\"type\":\"message_start\",\"message\":{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\",\"content\":[],\"usage\":{\"input_tokens\":33,\"output_tokens\":1}}}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"thinking\",\"thinking\":\"\"}}\n\n" +
            "event: ping\n" +
            "data: {\"type\":\"ping\"}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"Planning JSON reply...\"}}\n\n" +
            "event: content_block_stop\n" +
            "data: {\"type\":\"content_block_stop\",\"index\":0}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":1,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":1,\"delta\":{\"type\":\"text_delta\",\"text\":\"{\\\"ok\\\":\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":1,\"delta\":{\"type\":\"text_delta\",\"text\":\"true}\"}}\n\n" +
            "event: message_delta\n" +
            "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\"},\"usage\":{\"input_tokens\":33,\"output_tokens\":12}}\n\n" +
            "event: message_stop\n" +
            "data: {\"type\":\"message_stop\"}\n\n";

        using (var antSse = new SseMockHandler((_, _) => anthropicSse))
        using (var antTx = new ByokLlmTransport(antSse))
        {
            var r = await antTx.SendAsync(new LlmTransportRequest(AssistantProviderKind.Anthropic, "https://api.anthropic.com", "claude-fable-5-2", Key, payload, 1024, 0));
            Equal(true, r.Succeeded, r.ErrorMessage ?? "");
            Equal("{\"ok\":true}", r.RawText);
            Equal(33, r.UsageInputTokens);
            Equal(12, r.UsageOutputTokens);
        }

        // 3b. OpenAI Responses SSE (/v1/responses)
        const string oaiSse =
            "event: response.created\n" +
            "data: {\"type\":\"response.created\",\"sequence_number\":0,\"response\":{\"id\":\"resp_1\",\"object\":\"response\",\"status\":\"in_progress\"}}\n\n" +
            "event: response.output_text.delta\n" +
            "data: {\"type\":\"response.output_text.delta\",\"sequence_number\":1,\"delta\":\"{\\\"ok\\\":\"}\n\n" +
            "event: response.output_text.delta\n" +
            "data: {\"type\":\"response.output_text.delta\",\"sequence_number\":2,\"delta\":\"true}\"}\n\n" +
            "event: response.completed\n" +
            "data: {\"type\":\"response.completed\",\"sequence_number\":3,\"response\":{\"id\":\"resp_1\",\"object\":\"response\",\"status\":\"completed\",\"output\":[{\"type\":\"message\",\"status\":\"completed\",\"content\":[{\"type\":\"output_text\",\"text\":\"{\\\"ok\\\":true}\"}]}],\"usage\":{\"input_tokens\":44,\"output_tokens\":29,\"output_tokens_details\":{\"reasoning_tokens\":18}}}}\n\n";

        using (var oaiHandler = new SseMockHandler((_, _) => oaiSse))
        using (var oaiTx = new ByokLlmTransport(oaiHandler))
        {
            var r = await oaiTx.SendAsync(new LlmTransportRequest(AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, payload, 1024, 0));
            Equal(true, r.Succeeded, r.ErrorMessage ?? "");
            Equal("{\"ok\":true}", r.RawText);
            Equal(44, r.UsageInputTokens);
            Equal(29, r.UsageOutputTokens);
            Equal(18, r.UsageThoughtsTokens);
        }

        // 3c. Google Gemini SSE (:streamGenerateContent?alt=sse)
        const string geminiSse =
            "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"ok\\\":\"}],\"role\":\"model\"},\"index\":0}],\"usageMetadata\":{\"promptTokenCount\":120,\"candidatesTokenCount\":3,\"thoughtsTokenCount\":40}}\n\n" +
            "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"true}\",\"thoughtSignature\":\"sig123\"}],\"role\":\"model\"},\"finishReason\":\"STOP\",\"index\":0}],\"usageMetadata\":{\"promptTokenCount\":120,\"candidatesTokenCount\":6,\"thoughtsTokenCount\":40}}\n\n";

        using (var gemHandler = new SseMockHandler((_, _) => geminiSse))
        using (var gemTx = new ByokLlmTransport(gemHandler))
        {
            var r = await gemTx.SendAsync(new LlmTransportRequest(AssistantProviderKind.GoogleGemini, "https://generativelanguage.googleapis.com", "gemini-4-carbon", Key, payload, 1024, 0));
            Equal(true, r.Succeeded, r.ErrorMessage ?? "");
            Equal("{\"ok\":true}", r.RawText);
            Equal(120, r.UsageInputTokens);
            Equal(6, r.UsageOutputTokens);
            Equal(40, r.UsageThoughtsTokens);
        }

        // 3d. xAI Grok SSE (/v1/chat/completions)
        const string grokSse =
            "data: {\"id\":\"g1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"role\":\"assistant\",\"reasoning_content\":\"Thinking about JSON...\"}}]}\n\n" +
            "data: {\"id\":\"g1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"{\\\"ok\\\":\"}}]}\n\n" +
            "data: {\"id\":\"g1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"true}\"}}]}\n\n" +
            "data: {\"id\":\"g1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n" +
            "data: {\"id\":\"g1\",\"object\":\"chat.completion.chunk\",\"choices\":[],\"usage\":{\"prompt_tokens\":1290,\"completion_tokens\":5,\"completion_tokens_details\":{\"reasoning_tokens\":34}}}\n\n" +
            "data: [DONE]\n\n";

        using (var grokHandler = new SseMockHandler((_, _) => grokSse))
        using (var grokTx = new ByokLlmTransport(grokHandler))
        {
            var phases = new List<LlmStreamPhase>();
            var r = await grokTx.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.XaiGrok,
                "https://api.x.ai",
                "grok-4.7",
                Key,
                payload,
                1024,
                0,
                OnStreamProgress: p => phases.Add(p.Phase)));
            Equal(true, r.Succeeded, r.ErrorMessage ?? "");
            Equal("{\"ok\":true}", r.RawText);
            Equal(1290, r.UsageInputTokens);
            Equal(5, r.UsageOutputTokens);
            Equal(34, r.UsageThoughtsTokens);
            Equal(true, phases.Contains(LlmStreamPhase.Completed), "OnStreamProgress must emit Completed phase");
        }
    }

    private sealed class StreamingChunkHttpContent(Func<Stream, CancellationToken, Task> writer) : HttpContent
    {
        public StreamingChunkHttpContent(Func<Stream, CancellationToken, Task> writer, string mediaType = "text/event-stream") : this(writer)
        {
            Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            writer(stream, CancellationToken.None);

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }

    private sealed class RawHttpResponseHandler(Func<HttpResponseMessage> factory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(factory());
    }

    private static async Task SseFailureModesAndSecurityAsync()
    {
        var payload = PromptRedactor.RedactPayload("Respond with valid JSON.", "Return {\"ok\":true} as JSON.", [], RedactionContext.Empty);

        // 1. SEC-1: Newline-free SSE stream exceeding MaxSseStreamBytes (8 MiB) must stop inside BoundedReadStream with ASSISTANT-RESPONSE-TOO-LARGE.
        byte[] chunk64K = Encoding.ASCII.GetBytes(new string('A', 65_536));
        using (var runawayHandler = new RawHttpResponseHandler(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamingChunkHttpContent(async (s, ct) =>
            {
                // Write 9 MiB without any newline character.
                for (int i = 0; i < 144; i++)
                    await s.WriteAsync(chunk64K, ct);
            }, "text/event-stream")
        }))
        using (var tx = new ByokLlmTransport(runawayHandler))
        {
            var r = await tx.SendAsync(new LlmTransportRequest(AssistantProviderKind.Anthropic, "https://api.anthropic.com", "claude-fable-5-2", Key, payload, 1024, 0));
            Equal(false, r.Succeeded);
            Equal("ASSISTANT-RESPONSE-TOO-LARGE", r.ErrorCode);
            Equal(AssistantTransportErrorKind.ResponseTooLarge, r.ErrorKind);
        }

        // 2. SEC-2a: Accumulated SSE text deltas exceeding MaxResponseBytes (1 MiB) must fail closed with ASSISTANT-RESPONSE-TOO-LARGE.
        string deltaChunk = new('x', 70_000);
        var sbOversizeDelta = new StringBuilder();
        for (int i = 0; i < 16; i++)
        {
            sbOversizeDelta.Append("data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"")
                .Append(deltaChunk)
                .Append("\"}}]}\n\n");
        }
        using (var deltaOverflowHandler = new SseMockHandler((_, _) => sbOversizeDelta.ToString()))
        using (var tx = new ByokLlmTransport(deltaOverflowHandler))
        {
            var r = await tx.SendAsync(new LlmTransportRequest(AssistantProviderKind.XaiGrok, "https://api.x.ai", "grok-4.7", Key, payload, 1024, 0));
            Equal(false, r.Succeeded);
            Equal("ASSISTANT-RESPONSE-TOO-LARGE", r.ErrorCode);
        }

        // 3. SEC-2b: OpenAI /v1/responses response.completed frame exceeding MaxResponseBytes (1 MiB) without large deltas must ALSO fail closed!
        string bigOaiText = new('y', ByokLlmTransport.MaxResponseBytes + 128);
        string oaiOversizeCompleted =
            "event: response.completed\n" +
            "data: {\"type\":\"response.completed\",\"response\":{\"id\":\"resp_big\",\"status\":\"completed\",\"output\":[{\"type\":\"message\",\"status\":\"completed\",\"content\":[{\"type\":\"output_text\",\"text\":\"" +
            bigOaiText + "\"}]}]}}\n\n";
        using (var oaiBigHandler = new SseMockHandler((_, _) => oaiOversizeCompleted))
        using (var tx = new ByokLlmTransport(oaiBigHandler))
        {
            var r = await tx.SendAsync(new LlmTransportRequest(AssistantProviderKind.OpenAiCompatible, "https://api.openai.com", "gpt-6.3-astra", Key, payload, 1024, 0));
            Equal(false, r.Succeeded);
            Equal("ASSISTANT-RESPONSE-TOO-LARGE", r.ErrorCode);
        }

        // 4. AI-03: Mid-stream SSE error event echoing the active API key must scrub the key completely!
        string keyLeakErrorSse =
            "event: error\n" +
            $"data: {{\"type\":\"error\",\"error\":{{\"type\":\"api_error\",\"message\":\"Upstream error for key {Key} on stream\"}}}}\n\n";
        using (var errHandler = new SseMockHandler((_, _) => keyLeakErrorSse))
        using (var tx = new ByokLlmTransport(errHandler))
        {
            var r = await tx.SendAsync(new LlmTransportRequest(AssistantProviderKind.Anthropic, "https://api.anthropic.com", "claude-fable-5-2", Key, payload, 1024, 0));
            Equal(false, r.Succeeded);
            Equal("ASSISTANT-PROVIDER-ERROR", r.ErrorCode);
            Equal(false, (r.ErrorMessage ?? "").Contains(Key, StringComparison.Ordinal), "Active API key leaked in SSE error snippet!");
            Equal(true, (r.ErrorMessage ?? "").Contains("[REDACTED_SECRET]", StringComparison.Ordinal));
        }

        // 5. SSE truncation (max_tokens / MAX_TOKENS) and refusal (refusal) mapping + live OnStreamProgress phase callbacks.
        var seenPhases = new List<LlmStreamPhase>();
        const string antMaxTokensSse =
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"thinking\",\"thinking\":\"\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"checking geometry\"}}\n\n" +
            "event: content_block_start\n" +
            "data: {\"type\":\"content_block_start\",\"index\":1,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}\n\n" +
            "event: content_block_delta\n" +
            "data: {\"type\":\"content_block_delta\",\"index\":1,\"delta\":{\"type\":\"text_delta\",\"text\":\"{\\\"partial\\\":\"}}\n\n" +
            "event: message_delta\n" +
            "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"max_tokens\"},\"usage\":{\"input_tokens\":20,\"output_tokens\":1024}}\n\n";
        using (var truncHandler = new SseMockHandler((_, _) => antMaxTokensSse))
        using (var tx = new ByokLlmTransport(truncHandler))
        {
            var r = await tx.SendAsync(new LlmTransportRequest(
                AssistantProviderKind.Anthropic,
                "https://api.anthropic.com",
                "claude-fable-5-2",
                Key,
                payload,
                1024,
                0,
                OnStreamProgress: p => seenPhases.Add(p.Phase)));
            Equal(false, r.Succeeded);
            Equal(AssistantTransportErrorKind.IncompleteResponse, r.ErrorKind);
            Equal("ASSISTANT-RESPONSE-TRUNCATED", r.ErrorCode);
            Equal(true, seenPhases.Contains(LlmStreamPhase.Connecting));
            Equal(true, seenPhases.Contains(LlmStreamPhase.Thinking));
            Equal(true, seenPhases.Contains(LlmStreamPhase.ReceivingJson));
        }

        const string antRefusalSse =
            "event: message_delta\n" +
            "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"refusal\"},\"usage\":{\"input_tokens\":20,\"output_tokens\":4}}\n\n";
        using (var refHandler = new SseMockHandler((_, _) => antRefusalSse))
        using (var tx = new ByokLlmTransport(refHandler))
        {
            var r = await tx.SendAsync(new LlmTransportRequest(AssistantProviderKind.Anthropic, "https://api.anthropic.com", "claude-fable-5-2", Key, payload, 1024, 0));
            Equal(false, r.Succeeded);
            Equal("ASSISTANT-MODEL-REFUSED", r.ErrorCode);
        }

        // 6. Comment-only / empty SSE stream must fail closed with ASSISTANT-MALFORMED-RESPONSE.
        using (var emptySseHandler = new SseMockHandler((_, _) => ": keep-alive\n\n"))
        using (var tx = new ByokLlmTransport(emptySseHandler))
        {
            var r = await tx.SendAsync(new LlmTransportRequest(AssistantProviderKind.GoogleGemini, "https://generativelanguage.googleapis.com", "gemini-4-carbon", Key, payload, 1024, 0));
            Equal(false, r.Succeeded);
            Equal("ASSISTANT-MALFORMED-RESPONSE", r.ErrorCode);
        }
    }
}
