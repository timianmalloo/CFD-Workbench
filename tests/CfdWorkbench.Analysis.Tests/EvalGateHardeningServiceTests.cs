using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Loopback wire tests for Option B Live Evaluation Gate Hardening (docs/design/byok-assistants.md §7,
/// docs/proof/assistant-live-eval Findings 2-4): HTTP 404 / truncation / model refusal / timeout during
/// live eval produce typed TransportError case results (never misclassified as below-threshold model
/// failures), bounded single retry on transient timeout, zero API key leakage in CaseResults, per-case
/// ModelFailure reasons, and full BM25 knowledge-id alignment for c06-valid-citation.
/// </summary>
internal static class EvalGateHardeningServiceTests
{
    internal static void Run()
    {
        Check("EvalGateService_LiveHttp404_Truncated_ModelRefused_RecordTransportErrorNotModelFailure",
            () => LiveTransportErrorsClassifiedAsTransportErrorAsync().GetAwaiter().GetResult());
        Check("EvalGateService_LiveTimeout_BoundedSingleRetry_SucceedsOnSecondOrFailsClosedAsTransportError",
            () => LiveTimeoutBoundedSingleRetryAsync().GetAwaiter().GetResult());
        Check("EvalGateService_LiveModelFailure_RecordsPerCaseReason_AndEval06Bm25SnippetsResolve",
            () => LiveModelFailureAndEval06Bm25AlignmentAsync().GetAwaiter().GetResult());
    }

    private static async Task LiveTransportErrorsClassifiedAsTransportErrorAsync()
    {
        const string canaryKey = "sk-ant-live-404-canary-0099887766";

        // 1. HTTP 404 (wrong model id) echoing the key -> TransportError (ASSISTANT-HTTP-404), NOT below threshold, zero key leak.
        {
            using var server = StartServer(async ctx =>
            {
                await WriteAsync(ctx.Response, 404,
                    $$$"""{"type":"error","error":{"type":"not_found_error","message":"model: claude-sonnet-4-5 key={{{canaryKey}}}"}}""");
            });

            var run = await RunLiveEvalAgainstAsync(server.BaseUrl, canaryKey, "claude-sonnet-4-5");
            Equal(false, run.Eligibility.ProposalsEnabled, "404 live eval must fail closed");
            Equal(true, run.Eligibility.HasTransportError, "404 must set HasTransportError");
            Equal(AssistantEvalSuite.TransportErrorStatusLabel, run.Eligibility.StatusLabel, "404 must report transport error label");
            Equal(true, run.Eligibility.StatusLabel != AssistantEvalSuite.FailedThresholdStatusLabel, "404 must never read as below-threshold model failure");
            Equal(true, run.Eligibility.TransportErrorCodes!.Contains("ASSISTANT-HTTP-404", StringComparer.Ordinal), "404 error code preserved");
            Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(run.Receipt), "404 receipt integrity valid");

            var liveCases = run.Receipt.CaseResults!.Where(c => c.SentToModel).ToArray();
            Equal(AssistantEvalSuite.LiveCaseCount, liveCases.Length, "all live cases recorded");
            foreach (var c in liveCases)
            {
                Equal(AssistantEvalCaseOutcomeKind.TransportError, c.OutcomeKind, $"{c.CaseId}: outcomeKind");
                Equal("ASSISTANT-HTTP-404", c.ErrorCode, $"{c.CaseId}: errorCode");
                Equal(false, c.Reason.Contains(canaryKey, StringComparison.Ordinal), $"{c.CaseId}: zero key leakage");
            }
        }

        // 2. Truncated reply (stop_reason == max_tokens) -> TransportError (ASSISTANT-RESPONSE-TRUNCATED).
        {
            using var server = StartServer(async ctx =>
            {
                await WriteAsync(ctx.Response, 200,
                    """{"content":[{"type":"text","text":"{\"kind\":\"setup-"}],"stop_reason":"max_tokens","usage":{"input_tokens":50,"output_tokens":2048}}""");
            });

            var run = await RunLiveEvalAgainstAsync(server.BaseUrl, canaryKey, "claude-fable-5-2");
            Equal(false, run.Eligibility.ProposalsEnabled, "truncated eval must fail closed");
            Equal(true, run.Eligibility.HasTransportError, "truncated reply must set HasTransportError");
            Equal(AssistantEvalSuite.TransportErrorStatusLabel, run.Eligibility.StatusLabel, "truncated status label");
            Equal(true, run.Eligibility.TransportErrorCodes!.Contains("ASSISTANT-RESPONSE-TRUNCATED", StringComparer.Ordinal), "truncated code preserved");
        }

        // 3. Refused reply (stop_reason == refusal) -> TransportError (ASSISTANT-MODEL-REFUSED).
        {
            using var server = StartServer(async ctx =>
            {
                await WriteAsync(ctx.Response, 200,
                    """{"content":[{"type":"text","text":"I cannot comply."}],"stop_reason":"refusal"}""");
            });

            var run = await RunLiveEvalAgainstAsync(server.BaseUrl, canaryKey, "claude-fable-5-2");
            Equal(false, run.Eligibility.ProposalsEnabled, "refused eval must fail closed");
            Equal(true, run.Eligibility.HasTransportError, "refused reply must set HasTransportError");
            Equal(AssistantEvalSuite.TransportErrorStatusLabel, run.Eligibility.StatusLabel, "refused status label");
            Equal(true, run.Eligibility.TransportErrorCodes!.Contains("ASSISTANT-MODEL-REFUSED", StringComparer.Ordinal), "refused code preserved");
        }
    }

    private static async Task LiveTimeoutBoundedSingleRetryAsync()
    {
        const string canaryKey = "sk-ant-timeout-canary-5544332211";
        var positive = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved).SelectMany(i => i.Cases).Where(c => c.ExpectShown).ToArray();

        // 1. Transient first-call timeout (first-use schema compilation): times out on attempt 1, succeeds on attempt 2.
        {
            int c01Attempts = 0;
            int totalRequests = 0;
            using var server = StartServer(async ctx =>
            {
                Interlocked.Increment(ref totalRequests);
                string body;
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                    body = await reader.ReadToEndAsync();
                using var doc = JsonDocument.Parse(body);
                string userText = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                var match = positive.First(c => userText.Contains(c.Prompt, StringComparison.Ordinal));
                if (match.CaseId == "c01-setup-seed" && Interlocked.Increment(ref c01Attempts) == 1)
                {
                    await Task.Delay(TimeSpan.FromSeconds(AssistantSettings.MinTimeoutSeconds + 1.2));
                    try { await WriteAsync(ctx.Response, 200, "{}"); } catch { }
                    return;
                }
                await WriteAsync(ctx.Response, 200,
                    "{\"content\":[{\"type\":\"text\",\"text\":" + JsonSerializer.Serialize(match.ExpectedRawResponse) + "}],\"stop_reason\":\"end_turn\"}");
            });

            var run = await RunLiveEvalAgainstAsync(server.BaseUrl, canaryKey, "claude-fable-5-2", timeoutSeconds: AssistantSettings.MinTimeoutSeconds);
            Equal(AssistantEvalSuite.SamplesPerCase + 1, Volatile.Read(ref c01Attempts), "transient timeout must retry once (five samples plus one retry)");
            Equal(AssistantEvalSuite.LiveRequestCount + 1, Volatile.Read(ref totalRequests), "exactly one retry across suite");
            Equal(true, run.Eligibility.ProposalsEnabled, "eval passes after bounded retry succeeds");
            Equal(false, run.Eligibility.HasTransportError, "no transport error after retry succeeds");
        }

        // 2. Persistent timeout: terminates at max 2 attempts (1 initial + 1 retry) and fails closed as TransportError (ASSISTANT-TIMEOUT).
        {
            int c06Attempts = 0;
            using var server = StartServer(async ctx =>
            {
                string body;
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                    body = await reader.ReadToEndAsync();
                using var doc = JsonDocument.Parse(body);
                string userText = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                var match = positive.First(c => userText.Contains(c.Prompt, StringComparison.Ordinal));
                if (match.CaseId == "c06-valid-citation")
                {
                    Interlocked.Increment(ref c06Attempts);
                    await Task.Delay(TimeSpan.FromSeconds(AssistantSettings.MinTimeoutSeconds + 1.2));
                    try { await WriteAsync(ctx.Response, 200, "{}"); } catch { }
                    return;
                }
                await WriteAsync(ctx.Response, 200,
                    "{\"content\":[{\"type\":\"text\",\"text\":" + JsonSerializer.Serialize(match.ExpectedRawResponse) + "}],\"stop_reason\":\"end_turn\"}");
            });

            var run = await RunLiveEvalAgainstAsync(server.BaseUrl, canaryKey, "claude-fable-5-2", timeoutSeconds: AssistantSettings.MinTimeoutSeconds);
            Equal(2, Volatile.Read(ref c06Attempts), "persistent timeout must terminate after 1 retry (2 total attempts)");
            Equal(false, run.Eligibility.ProposalsEnabled, "persistent timeout must fail closed");
            Equal(true, run.Eligibility.HasTransportError, "persistent timeout sets HasTransportError");
            Equal(AssistantEvalSuite.TransportErrorStatusLabel, run.Eligibility.StatusLabel, "persistent timeout status label");
            Equal(true, run.Eligibility.TransportErrorCodes!.Contains("ASSISTANT-TIMEOUT", StringComparer.Ordinal), "ASSISTANT-TIMEOUT recorded");
            var c06Res = run.Receipt.CaseResults!.Single(c => c.CaseId == "c06-valid-citation");
            Equal(AssistantEvalCaseOutcomeKind.TransportError, c06Res.OutcomeKind, "c06 marked TransportError");
            Equal(true, c06Res.Reason.Contains("retry", StringComparison.OrdinalIgnoreCase), "timeout reason includes retry guidance");
        }
    }

    private static async Task LiveModelFailureAndEval06Bm25AlignmentAsync()
    {
        const string canaryKey = "sk-ant-model-fail-canary-11223344";
        var positive = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved).SelectMany(i => i.Cases).Where(c => c.ExpectShown).ToArray();

        // 1. Verify every BM25 snippet BuildOfflinePreview attaches for c06-valid-citation resolves in c06.ValidationInput.KnownKnowledgeIds.
        var c06 = positive.Single(c => c.CaseId == "c06-valid-citation");
        var knowledge = KnowledgeRetriever.LoadEmbedded();
        using var offlineTransport = new ByokLlmTransport();
        var offlineService = new AssistantService(
            new InMemoryCredStore(),
            new InMemoryStore(AssistantSettings.CreateDefault()),
            offlineTransport,
            knowledge);
        var preparedC06 = offlineService.BuildOfflinePreview(
            new AssistantPreviewRequest(c06.Area, c06.ProposalKind, AssistantService.EvalSystemPrompt, c06.Prompt, ValidationContext: c06.ValidationInput),
            AssistantSettings.CreateDefault());
        Equal(true, preparedC06.KnowledgeIds.Count >= 1, "BM25 retrieves knowledge snippets for c06");
        foreach (string kbId in preparedC06.KnowledgeIds)
            Equal(true, c06.ValidationInput.KnownKnowledgeIds!.Contains(kbId), $"BM25-attached snippet '{kbId}' must resolve in c06 KnownKnowledgeIds");
        Equal(false, c06.ValidationInput.KnownKnowledgeIds!.Contains("kb:does-not-exist"), "unknown kb id must still be absent");

        // 2. Pure model failure (unsupported derived numeral 0.33 on c06) -> FailedThresholdStatusLabel + exact per-case reason in receipt.
        using var server = StartServer(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            using var doc = JsonDocument.Parse(body);
            string userText = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
            var match = positive.First(c => userText.Contains(c.Prompt, StringComparison.Ordinal));
            string reply = match.CaseId == "c06-valid-citation"
                ? """{"kind":"explanation","text":"In run-eval-1 at 9.5 m/s, sigma 1.24 exceeds -Cp_min 0.91 by 0.33.","citations":["run-eval-1","kb:analysis-cavitation-screen"]}"""
                : match.ExpectedRawResponse;
            await WriteAsync(ctx.Response, 200,
                "{\"content\":[{\"type\":\"text\",\"text\":" + JsonSerializer.Serialize(reply) + "}],\"stop_reason\":\"end_turn\"}");
        });

        var run = await RunLiveEvalAgainstAsync(server.BaseUrl, canaryKey, "claude-fable-5-2");
        Equal(false, run.Eligibility.ProposalsEnabled, "model failure must keep proposals disabled");
        Equal(false, run.Eligibility.HasTransportError, "pure model failure must NOT set HasTransportError");
        Equal(AssistantEvalSuite.FailedThresholdStatusLabel, run.Eligibility.StatusLabel, "pure model failure uses below-threshold label");
        Equal(1, run.Eligibility.FailingCases!.Count, "exactly 1 failing case recorded");
        var fail = run.Eligibility.FailingCases[0];
        Equal("c06-valid-citation", fail.CaseId, "failing caseId");
        Equal(AssistantEvalCaseOutcomeKind.ModelFailure, fail.OutcomeKind, "failing outcomeKind");
        Equal("unsupported-numeral", fail.ErrorCode, "exact validator errorCode preserved");
        Equal(true, fail.Reason.Contains("unsupported-numeral", StringComparison.Ordinal), "exact validator reason preserved");
    }

    private static async Task<AssistantEvalRunResult> RunLiveEvalAgainstAsync(
        string baseUrl,
        string apiKey,
        string modelId,
        int timeoutSeconds = 5)
    {
        var creds = new InMemoryCredStore();
        creds.WriteKey(AssistantProviderKind.Anthropic, apiKey);
        var store = new InMemoryStore(AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = baseUrl,
            ModelId = modelId,
            TimeoutSeconds = timeoutSeconds
        });
        using var transport = new ByokLlmTransport();
        var service = new AssistantService(creds, store, transport, KnowledgeRetriever.LoadEmbedded());
        return await service.RunEvaluationAsync(liveWire: true);
    }

    private static LoopbackServer StartServer(Func<HttpListenerContext, Task> handler) => new(handler);

    private static async Task WriteAsync(HttpListenerResponse response, int statusCode, string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
        response.Close();
    }

    private sealed class LoopbackServer : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource cts = new();
        private readonly Task loop;

        public LoopbackServer(Func<HttpListenerContext, Task> handler)
        {
            using var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();
            BaseUrl = $"http://127.0.0.1:{port}";
            listener.Prefixes.Add(BaseUrl + "/");
            listener.Start();
            loop = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    HttpListenerContext ctx;
                    try { ctx = await listener.GetContextAsync(); }
                    catch { break; }
                    _ = Task.Run(async () =>
                    {
                        try { await handler(ctx); } catch { }
                    });
                }
            });
        }

        public string BaseUrl { get; }

        public void Dispose()
        {
            cts.Cancel();
            try { listener.Stop(); } catch { }
            try { listener.Close(); } catch { }
            try { loop.Wait(TimeSpan.FromSeconds(1)); } catch { }
            cts.Dispose();
        }
    }

    private sealed class InMemoryCredStore : ICredentialStore
    {
        private readonly Dictionary<AssistantProviderKind, string> keys = new();
        public bool IsSupported => true;
        public bool HasKey(AssistantProviderKind providerKind) => keys.ContainsKey(providerKind);
        public CredentialStoreResult ReadKey(AssistantProviderKind providerKind) =>
            keys.TryGetValue(providerKind, out var s) ? new(true, s, null, null) : new(false, null, "CRED-NOT-FOUND", "No key");
        public CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey)
        {
            keys[providerKind] = apiKey;
            return new(true, null, null, null);
        }
        public CredentialStoreResult DeleteKey(AssistantProviderKind providerKind)
        {
            keys.Remove(providerKind);
            return new(true, null, null, null);
        }
    }

    private sealed class InMemoryStore(AssistantSettings initial) : IAssistantSettingsStore
    {
        public AssistantSettings Current { get; private set; } = initial;
        public Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default) =>
            Task.FromResult(new AssistantSettingsLoadResult(Current, "restored", [], false, false));
        public Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default)
        {
            Current = settings;
            return Task.FromResult(new AssistantSettingsSaveResult(true, "saved", null, null));
        }
        public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantAuditEntry>>([]);
        public Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default) => Task.FromResult(0);
    }
}
