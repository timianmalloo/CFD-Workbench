using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal static class GeminiTransportAndSettingsV2Tests
{
    internal static void Run(string[] args)
    {
        if (args.Length != 0 && !(args is [var part] && part.StartsWith("--part=1/", StringComparison.Ordinal))) return;
        Check("GeminiTransport_WireAndFailures", () => Wire().GetAwaiter().GetResult());
        Check("GeminiTransport_SettingsAndCredentials", () => Persistence().GetAwaiter().GetResult());
        Check("GeminiTransport_ActiveProfileAndFrontierRecheck", () => Service().GetAwaiter().GetResult());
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

    private static async Task Persistence()
    {
        const AssistantProviderKind google = AssistantProviderKind.GoogleGemini;
        // Analysis references only Core. Bind its store interfaces to the matching solution build,
        // keeping file-writing checks out of the Core harness's umask-independent partition.
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        const string assemblyName = "CfdWorkbench.Persistence";
        string path = Path.GetFullPath(Path.Combine(output.FullName, "../../../../../src", assemblyName,
            "bin", output.Parent!.Name, output.Name, assemblyName + ".dll"));
        if (!File.Exists(path)) throw new InvalidOperationException("Build CFDWorkbench.slnx before the store integration test.");
        var assembly = System.Reflection.Assembly.LoadFrom(path);
        Type Adapter(string name) => assembly.GetType(assemblyName + ".Assistant." + name, throwOnError: true)!;
        var credentials = (ICredentialStore)Activator.CreateInstance(Adapter("OsCredentialStore"), "CfdWorkbench/BYOK")!;
        var target = credentials.GetType().GetMethod("TargetName")!
            .CreateDelegate<Func<AssistantProviderKind, string>>(credentials);
        Equal("CfdWorkbench/BYOK/google-gemini", target(google));
        Equal(3, Enum.GetValues<AssistantProviderKind>().Select(target).Distinct().Count());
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
            Equal(true, (await Open().LoadSettingsAsync()).NeverWrite);
            Equal(true, original.SequenceEqual(File.ReadAllBytes(settingsPath)));
            File.Delete(backup);
            var load = await store.LoadSettingsAsync();
            Equal(false, load.NeverWrite, string.Join(",", load.Codes));
            Equal(2, load.Settings.Version);
            Equal(true, original.SequenceEqual(File.ReadAllBytes(backup)));
            Equal("fast", load.Settings.OptionalFastModelId);
            Equal(receipt.ReceiptId, CouncilSeatSpec.Resolve(load.Settings, AssistantProviderKind.Anthropic, 0).ReceiptId);
            var profiles = load.Settings with
            {
                Providers = [.. load.Settings.Providers, new(google, true, AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon", DailyRequestCap: 1)],
                ActiveProvider = google, CouncilRoster = [google, AssistantProviderKind.Anthropic], CoordinatorProvider = google
            };
            Equal(true, (await store.SaveSettingsAsync(profiles)).Succeeded);
            var other = Open();
            var current = (await other.LoadSettingsAsync()).Settings;
            Equal("gemini-4-carbon", current.ModelId);
            Equal(receipt.ContentHash, current.EvalReceipts.Single().ContentHash);
            Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(current.EvalReceipts.Single()));
            Equal("gemini-4-carbon", FrontierModelId.Resolve(current).Value);
            Equal(2, current.CouncilRoster.Count);
            Equal(true, original.SequenceEqual(File.ReadAllBytes(backup)));
            Equal(false, (await store.SaveSettingsAsync(current with { CouncilRoster = [google, google] })).Succeeded);
            Equal(false, (await store.SaveSettingsAsync(current with { ModelId = "bad/path" })).Succeeded);
            Equal("ASSISTANT-ENDPOINT-QUERY", (await store.SaveSettingsAsync(current with { EndpointUrl = current.EndpointUrl + "?key=x" })).Code);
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
}
