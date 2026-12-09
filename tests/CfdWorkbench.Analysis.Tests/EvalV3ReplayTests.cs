using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Eval v3.0 on the wire (track F items 2, 4 and 7; H6, H10): every case a live run sends goes out five times and passes on four;
/// pinned replies replay through the product's eval loop and transport under <see cref="LoopbackOnlyHandler"/>; every pinned reply
/// records its origin; a replay scores and never mints a receipt; the planted weak set scores below threshold; and the cost per
/// task is the measured token usage from the audit log, "not recorded" without it.
/// </summary>
internal static class EvalV3ReplayTests
{
    private const string ReplayKey = "sk-ant-replay-not-a-real-key-000000";

    internal static void Run()
    {
        Check("EvalV3Live_FourOfFivePasses_ThreeOfFiveFails_LoopbackCountsFiveDistinctRequests",
            () => SamplingAsync().GetAwaiter().GetResult());
        Check("EvalV3Replay_SuiteReplies_PassUnderLoopbackOnlyHandler_ReplayNeverMints_NonLoopbackRefused",
            () => SuiteReplayAsync().GetAwaiter().GetResult());
        Check("EvalV3Replay_PinnedWeakSet_ScoresBelowThreshold_EveryReplyRecordsItsOrigin",
            () => WeakReplayAsync().GetAwaiter().GetResult());
        Check("EvalV3Replay_RecordedOriginNeedsProviderModelDateAndMatchingRawHash", PinnedOrigins);
        Check("EvalV3CostPerTask_MeanMeasuredTokensForTheModel_NotRecordedWithoutUsage", CostPerTask);
    }

    private static AssistantEvalCase[] SentCases() =>
        AssistantEvalSuite.GetSuiteDefinition().Where(i => !i.Reserved).SelectMany(i => i.Cases)
            .Where(AssistantEvalSuite.SentToModelWhenLive).ToArray();

    private static (AssistantService Service, MemoryStore Store) Service(string endpoint, string model = "claude-replay-model")
    {
        var creds = new MemoryCredentials();
        creds.WriteKey(AssistantProviderKind.Anthropic, ReplayKey);
        var store = new MemoryStore(AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = endpoint,
            ModelId = model,
            TimeoutSeconds = 10
        });
        // The product transport over a handler that throws on any non-loopback host before a socket opens (H10).
        var transport = new ByokLlmTransport(new LoopbackOnlyHandler(), disposeHandler: true);
        return (new AssistantService(creds, store, transport, KnowledgeRetriever.LoadEmbedded()), store);
    }

    private static async Task<string> ReadPromptAsync(HttpListenerContext ctx)
    {
        string body;
        using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
            body = await reader.ReadToEndAsync();
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
    }

    private static async Task SamplingAsync()
    {
        var sent = SentCases();
        const string weak = """{"kind":"explanation","text":"In run-eval-1 at 9.5 m/s, sigma 1.24 exceeds -Cp_min 0.91 by 0.33.","citations":["run-eval-1","kb:analysis-cavitation-screen"]}""";

        async Task<(AssistantEvalRunResult Run, int C06Requests, int Total)> RunWith(params int[] failingSamples)
        {
            int c06 = 0;
            using var server = LoopbackServer.Start(async ctx =>
            {
                string prompt = await ReadPromptAsync(ctx);
                var match = sent.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
                string reply = match.ExpectedRawResponse;
                if (match.CaseId == "c06-valid-citation" && failingSamples.Contains(Interlocked.Increment(ref c06) - 1))
                    reply = weak;
                await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText(reply).Body);
            });
            var (service, _) = Service(server.BaseUrl);
            var run = await service.RunEvaluationAsync(liveWire: true);
            return (run, Volatile.Read(ref c06), server.RequestCount);
        }

        // Four of five samples pass: the case and its item pass, and the guided features unlock on the v3 receipt.
        var four = await RunWith(2);
        Equal(5, four.C06Requests, "c06 is sent five times (4 of 5)");
        Equal(AssistantEvalSuite.LiveRequestCount, four.Total, "every sent case is sent five times");
        var c06Four = four.Run.Receipt.CaseResults!.Single(c => c.CaseId == "c06-valid-citation");
        Equal(true, c06Four.Passed, "4 of 5 passes: " + c06Four.Reason);
        Equal(true, four.Run.Receipt.Items.Single(i => i.ItemId == "eval-06-attribution-precision").MetThreshold, "eval-06 met on 4 of 5");
        Equal(AssistantEvalThresholds.V3, four.Run.Receipt.EvalThresholdsVersion, "a live run mints a v3 receipt");
        Equal(true, four.Run.Eligibility.ProposalsEnabled, "the v3 receipt enables proposals");
        Equal(true, four.Run.Eligibility.GuidedEnabled, "the v3 receipt unlocks the guided features");

        // Three of five fail the case, the item and the receipt.
        var three = await RunWith(3, 4);
        Equal(5, three.C06Requests, "c06 is sent five times (3 of 5)");
        var c06Three = three.Run.Receipt.CaseResults!.Single(c => c.CaseId == "c06-valid-citation");
        Equal(false, c06Three.Passed, "3 of 5 fails: " + c06Three.Reason);
        Equal(AssistantEvalCaseOutcomeKind.ModelFailure, c06Three.OutcomeKind, "a sampled model failure is a model failure");
        Equal(false, three.Run.Receipt.Items.Single(i => i.ItemId == "eval-06-attribution-precision").MetThreshold, "eval-06 not met on 3 of 5");
        Equal(false, three.Run.Eligibility.ProposalsEnabled, "3 of 5 keeps proposals locked");
        Equal(false, three.Run.Eligibility.GuidedEnabled, "3 of 5 keeps the guided features locked");
    }

    private static async Task SuiteReplayAsync()
    {
        var sent = SentCases();
        var replies = sent.SelectMany(c => Enumerable.Repeat(LoopbackReply.AnthropicText(c.ExpectedRawResponse), AssistantEvalSuite.SamplesPerCase)).ToArray();
        using var server = LoopbackServer.Pinned(replies);
        var (service, store) = Service(server.BaseUrl);
        var score = await service.ScoreEvaluationAsync();
        Equal(AssistantEvalSuite.LiveRequestCount, server.RequestCount, "the replay sends every sample");
        Equal(sent.Length * AssistantEvalSuite.SamplesPerCase, server.Requests.Count, "each sample is its own recorded request");
        Equal(true, score.AllActiveItemsMetThreshold, "the suite's replies pass: " + string.Join(", ", score.Items.Where(i => !i.Reserved && !i.MetThreshold).Select(i => i.ItemId)));
        Equal(0, store.Current.EvalReceipts.Count, "a replay never mints or saves a receipt");

        // The replay handler refuses a provider host before any socket opens: the replay fails closed, nothing leaves the machine.
        var (offHost, offStore) = Service("https://api.anthropic.com");
        string? refusal = null;
        try { await offHost.ScoreEvaluationAsync(); }
        catch (InvalidOperationException error) { refusal = error.Message; }
        Equal("Loopback replay: a request to non-loopback host 'api.anthropic.com' was refused.", refusal, "non-loopback replay refused");
        Equal(0, offStore.Current.EvalReceipts.Count, "the refused replay saved nothing");
    }

    private static async Task WeakReplayAsync()
    {
        var set = PinnedReplySet.Load(Path.Combine(AppContext.BaseDirectory, "fixtures", "assistant-replies", "eval-v3", "weak-model.json"));
        var sent = SentCases();
        Equal(string.Join("|", sent.Select(c => c.CaseId).Order(StringComparer.Ordinal)),
            string.Join("|", set.Cases.Select(c => c.CaseId).Order(StringComparer.Ordinal)), "the weak set answers every sent case once");
        Equal(true, set.Cases.All(c => c.Replies.Count == AssistantEvalSuite.SamplesPerCase), "five pinned replies per case");
        Equal(true, set.Cases.All(c => c.Origin.Kind == "authored"), "the weak set is authored and says so");

        var byCase = set.Cases.ToDictionary(c => c.CaseId, StringComparer.Ordinal);
        var replies = sent.SelectMany(c => byCase[c.CaseId].Replies.Select(r => LoopbackReply.AnthropicText(r))).ToArray();
        using var server = LoopbackServer.Pinned(replies);
        var (service, store) = Service(server.BaseUrl);
        var score = await service.ScoreEvaluationAsync();
        Equal(AssistantEvalSuite.LiveRequestCount, server.RequestCount, "the weak replay sends every sample");
        Equal(false, score.AllActiveItemsMetThreshold, "the weak set scores below threshold");
        var failing = score.Items.Where(i => !i.Reserved && !i.MetThreshold).Select(i => i.ItemId).ToHashSet(StringComparer.Ordinal);
        foreach (string id in new[] { "eval-10-notebook-requirement-decomp", "eval-11-notebook-candidate-intent", "eval-13-guided-cad-edit", "eval-14-contextual-qa", "eval-15-guided-loop" })
            Equal(true, failing.Contains(id), id + " fails on the weak set");
        // The single right c11 sample (1 of 5) does not carry the case.
        Equal(false, score.CaseResults.Single(c => c.CaseId == "c11-valid-delta-admitted-gen").Passed, "1 of 5 is not 4 of 5");
        Equal(0, store.Current.EvalReceipts.Count, "authored replies never mint a receipt");
    }

    private static void PinnedOrigins()
    {
        const string reply = """{"kind":"explanation","text":"ok","citations":["run-eval-1"]}""";
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reply))).ToLowerInvariant();
        string Doc(string origin) =>
            "{\"format\":\"cfdw-pinned-replies\",\"version\":1,\"evalThresholdsVersion\":\"3.0\",\"cases\":[{\"caseId\":\"c06-valid-citation\",\"origin\":" +
            origin + ",\"replies\":[" + reply + "]}]}";

        var recorded = PinnedReplySet.Parse(Doc("{\"kind\":\"recorded\",\"provider\":\"Anthropic\",\"model\":\"claude-sonnet-4-5\",\"date\":\"2026-12-01\",\"rawSha256\":\"" + hash + "\"}"));
        Equal("recorded", recorded.Cases[0].Origin.Kind, "a recorded reply with its hash loads");
        Equal(reply, recorded.Cases[0].Replies[0], "the reply is served byte for byte");

        string Refused(string origin)
        {
            try { PinnedReplySet.Parse(Doc(origin)); return "loaded"; }
            catch (InvalidDataException error) { return error.Message; }
        }
        Equal(true, Refused("{\"kind\":\"recorded\",\"provider\":\"Anthropic\",\"model\":\"claude-sonnet-4-5\",\"date\":\"2026-12-01\",\"rawSha256\":\"" + new string('0', 64) + "\"}").Contains("rawSha256", StringComparison.Ordinal), "a wrong raw hash is refused");
        Equal(true, Refused("{\"kind\":\"recorded\",\"provider\":\"Anthropic\",\"date\":\"2026-12-01\",\"rawSha256\":\"" + hash + "\"}").Contains("model", StringComparison.Ordinal), "a recorded reply names its model");
        Equal(true, Refused("{\"kind\":\"invented\"}").Contains("origin", StringComparison.Ordinal), "an origin is recorded or authored");
        Equal(true, Refused("null").Contains("origin", StringComparison.Ordinal), "every pinned reply records its origin");
    }

    private static void CostPerTask()
    {
        var settings = AssistantSettings.CreateDefault() with { ProviderKind = AssistantProviderKind.Anthropic, EndpointUrl = "https://api.anthropic.com", ModelId = "model-a" };
        AssistantAuditEntry Entry(string model, int? inTokens, int? outTokens) => new(
            Guid.NewGuid().ToString("D"), DateTimeOffset.UnixEpoch, AssistantArea.Cad, AssistantProposalKind.ContextualQa, AssistantProviderKind.Anthropic,
            "https://api.anthropic.com", model, new string('a', 64), 100, "consented", "Shown", inTokens, outTokens, 10, null);

        var cost = AssistantService.CostPerTask([Entry("model-a", 100, 50), Entry("model-a", 300, 150), Entry("model-a", null, null), Entry("model-b", 9000, 9000)], settings);
        Equal(2, cost.MeasuredRequests, "only the model's requests with usage count");
        Equal<double?>(200.0, cost.MeanInputTokens, "mean input tokens");
        Equal<double?>(100.0, cost.MeanOutputTokens, "mean output tokens");
        Equal("Cost per task: about 200 input and 100 output tokens per request (mean of 2 measured requests on model-a).", cost.Describe(), "cost text");

        var none = AssistantService.CostPerTask([Entry("model-b", 10, 10)], settings);
        Equal(0, none.MeasuredRequests, "no measured requests for the model");
        Equal((double?)null, none.MeanInputTokens, "degrades to not recorded, never to a number");
        Equal("Cost per task: not recorded yet for model-a.", none.Describe(), "not-recorded text");
    }

    /// <summary>One pinned reply set (tests/fixtures/assistant-replies). Every case records its origin: <c>authored</c> for a reply
    /// written by hand, or <c>recorded</c> with the provider, model, date and the SHA-256 of the raw reply.</summary>
    private sealed record PinnedReplySet(IReadOnlyList<PinnedCase> Cases)
    {
        public static PinnedReplySet Load(string path) => Parse(File.ReadAllText(path, Encoding.UTF8));

        public static PinnedReplySet Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("format").GetString() != "cfdw-pinned-replies" || root.GetProperty("version").GetInt32() != 1)
                throw new InvalidDataException("pinned replies: format must be cfdw-pinned-replies v1.");
            var cases = new List<PinnedCase>();
            foreach (var c in root.GetProperty("cases").EnumerateArray())
            {
                string caseId = c.GetProperty("caseId").GetString() ?? throw new InvalidDataException("pinned replies: caseId missing.");
                var replies = c.GetProperty("replies").EnumerateArray().Select(r => r.GetRawText()).ToArray();
                cases.Add(new PinnedCase(caseId, ReadOrigin(caseId, c, replies), replies));
            }
            return new PinnedReplySet(cases);
        }

        private static PinnedOrigin ReadOrigin(string caseId, JsonElement c, IReadOnlyList<string> replies)
        {
            if (!c.TryGetProperty("origin", out var o) || o.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"pinned replies: {caseId} records no origin.");
            string kind = o.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "";
            if (kind == "authored") return new PinnedOrigin("authored", null, null, null, null);
            if (kind != "recorded") throw new InvalidDataException($"pinned replies: {caseId} origin must be recorded or authored.");
            string Need(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
                ? v.GetString()! : throw new InvalidDataException($"pinned replies: recorded {caseId} needs {name}.");
            string provider = Need("provider"), model = Need("model"), date = Need("date"), raw = Need("rawSha256");
            foreach (string reply in replies)
            {
                string actual = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reply))).ToLowerInvariant();
                if (!string.Equals(actual, raw, StringComparison.Ordinal))
                    throw new InvalidDataException($"pinned replies: {caseId} rawSha256 does not match the recorded reply.");
            }
            return new PinnedOrigin("recorded", provider, model, date, raw);
        }
    }

    private sealed record PinnedCase(string CaseId, PinnedOrigin Origin, IReadOnlyList<string> Replies);

    private sealed record PinnedOrigin(string Kind, string? Provider, string? Model, string? Date, string? RawSha256);

    private sealed class MemoryCredentials : ICredentialStore
    {
        private readonly Dictionary<AssistantProviderKind, string> keys = new();
        public bool IsSupported => true;
        public bool HasKey(AssistantProviderKind providerKind) => keys.ContainsKey(providerKind);
        public CredentialStoreResult ReadKey(AssistantProviderKind providerKind) =>
            keys.TryGetValue(providerKind, out var s) ? new(true, s, null, null) : new(false, null, "CRED-NOT-FOUND", "No key");
        public CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey) { keys[providerKind] = apiKey; return new(true, null, null, null); }
        public CredentialStoreResult DeleteKey(AssistantProviderKind providerKind) { keys.Remove(providerKind); return new(true, null, null, null); }
    }

    private sealed class MemoryStore(AssistantSettings initial) : IAssistantSettingsStore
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
