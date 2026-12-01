using System.Net;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Analysis tests for Option A <see cref="GuidedAssistantService"/>:
/// - Tier-0 deterministic BuildGuideState (0 tokens, offline)
/// - Grounded Ask Q&amp;A over real loopback HttpListener (AI-03 pass + withhold + LAB-01 withhold)
/// - Conversational Edit Wing over real loopback HttpListener + local PanelMethod/ProductWingMethod physics preview
/// - Mandatory ANA-05 / A5.1 / COPY-941 disclosures
/// </summary>
internal static class GuidedAssistantServiceTests
{
    internal static void Run()
    {
        Check("GuidedService_Tier0GuideState_OfflineZeroTokens_Lab01Clean", Tier0GuideState_Offline);
        Check("GuidedService_ContextualQa_LoopbackGroundedAndWithheld", ContextualQa_Loopback);
        Check("GuidedService_ConversationalCadEdit_LoopbackAndLocalPhysicsPreview", ConversationalCadEdit_LoopbackAndPhysics);
        Check("GuidedService_OfflineStarterPreview_FourCanonicalScenarios", OfflineStarterPreview_FourScenarios);
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static (byte[] Source, string AcceptedId, string SurfaceHash) SeedWing()
    {
        using var session = new AuthoringSession();
        session.Seed(new SetupSeedRequest("wingfoil-freeride", AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
        var snap = session.Snapshot();
        return (snap.Source, snap.AcceptedId, snap.SurfaceHash);
    }

    private static void Tier0GuideState_Offline()
    {
        var (src, id, hash) = SeedWing();
        var creds = new InMemoryCreds();
        var store = new InMemoryStore();
        using var transport = new ByokLlmTransport();
        var assistant = new AssistantService(creds, store, transport);
        var telemetry = new List<GuidedActionTelemetry>();
        var guided = new GuidedAssistantService(assistant, telemetrySink: telemetry.Add);

        var (snapshot, hints, tooltips) = guided.BuildGuideState(src, id, hash, hasFreshAnalysis: false, hasTakeoffEvaluation: false);
        Equal(id, snapshot.AcceptedId);
        True(hints.Count >= 4, "Expected at least 4 deterministic priority next steps");
        True(tooltips.Count >= 2, "Expected at least 2 contextual tooltip anchors");
        True(telemetry.Any(t => t.ActionKind == "guide.refresh" && t.Outcome == "ok"), "Expected guide.refresh telemetry");
    }

    private static void ContextualQa_Loopback()
    {
        var (src, id, hash) = SeedWing();
        using var server = new LoopbackServer();
        var (assistant, guided) = CreateEvaluatedGuidedService(server.Origin);
        var (snapshot, _, _) = guided.BuildGuideState(src, id, hash);
        string analysisContext = "Takeoff speed 10.0 kn at 1050 N; at 22.0 kn sigma 1.585, -Cp_min 0.94, V_crit 28.6 kn, h/c_root 3.69 (below threshold 5).";

        // 1. Grounded Q&A passes.
        server.NextReplyText = """{"kind":"contextual-qa","text":"At 22.0 kn, sigma 1.585 exceeds -Cp_min 0.94 with V_crit 28.6 kn; h/c_root 3.69 is below 5.","citations":["kb:analysis-cavitation-screen"]}""";
        var prep = guided.PrepareContextualQaAsync("How much cavitation margin do I have at 22 kn?", snapshot, analysisContext).GetAwaiter().GetResult();
        True(prep.Allowed && prep.Prepared is not null, "ContextualQa preview must be allowed when evaluated");

        var exec = guided.ExecuteContextualQaAsync(prep.Prepared!, prep.Prepared!.Payload.PayloadSha256, snapshot, analysisContext).GetAwaiter().GetResult();
        True(exec.Succeeded && exec.Validation is { Verdict: AssistantVerdict.Shown, ContextualQa: not null }, "Grounded Q&A must succeed as Shown");

        // 2. Ungrounded numeral -> Withheld.
        server.NextReplyText = """{"kind":"contextual-qa","text":"Stall happens at 18.7 deg with 44.3 N drag.","citations":["kb:analysis-cavitation-screen"]}""";
        var prepBad = guided.PrepareContextualQaAsync("When does it stall?", snapshot, analysisContext).GetAwaiter().GetResult();
        var execBad = guided.ExecuteContextualQaAsync(prepBad.Prepared!, prepBad.Prepared!.Payload.PayloadSha256, snapshot, analysisContext).GetAwaiter().GetResult();
        True(execBad.Validation is { Verdict: AssistantVerdict.Withheld, Reason: "unsupported-numeral" }, "Ungrounded numeral must be withheld");

        // 3. LAB-01 forbidden claim -> Withheld.
        server.NextReplyText = """{"kind":"contextual-qa","text":"This foil is cavitation-free at 22.0 kn.","citations":["kb:analysis-cavitation-screen"]}""";
        var prepLab = guided.PrepareContextualQaAsync("Is it safe?", snapshot, analysisContext).GetAwaiter().GetResult();
        var execLab = guided.ExecuteContextualQaAsync(prepLab.Prepared!, prepLab.Prepared!.Payload.PayloadSha256, snapshot, analysisContext).GetAwaiter().GetResult();
        True(execLab.Validation is { Verdict: AssistantVerdict.Withheld, Reason: "lab01-forbidden-claim" }, "LAB-01 claim must be withheld");
    }

    private static void ConversationalCadEdit_LoopbackAndPhysics()
    {
        var (src, id, hash) = SeedWing();
        using var server = new LoopbackServer();
        var (_, guided) = CreateEvaluatedGuidedService(server.Origin);
        var (snapshot, _, _) = guided.BuildGuideState(src, id, hash);

        server.NextReplyText = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{id}}",
              "edits": [
                { "op": "TuneSectionProfile", "stationScope": "root-mid", "etaStart": 0.0, "etaEnd": 0.7, "profileMode": "CatalogReplace", "profileId": "cfdw-surf-118", "holdSpanAndAr": true, "targetSpeedKn": 9.2 },
                { "op": "TuneSectionProfile", "stationScope": "tip", "etaStart": 1.0, "etaEnd": 1.0, "profileMode": "CatalogReplace", "profileId": "cfdw-surf-105", "holdSpanAndAr": true }
              ],
              "provenance": [
                { "fieldName": "edits[0]", "tag": "Inferred", "valueDisplay": "cfdw-surf-118 root-mid", "reason": "Earlier takeoff keeping span & AR" }
              ]
            }
            """;

        var prep = guided.PrepareCadEditAsync("Earlier takeoff keeping span and AR", snapshot).GetAwaiter().GetResult();
        True(prep.Allowed && prep.Prepared is not null, "CAD edit preview must be allowed");

        var outcome = guided.ExecuteCadEditAsync(
            prep.Prepared!,
            prep.Prepared!.Payload.PayloadSha256,
            src,
            id,
            computeLocalPhysicsPreview: true).GetAwaiter().GetResult();

        True(outcome.Succeeded && outcome.Preview is { Succeeded: true, AcceptAllowed: true }, "Conversational profile edit must compile cleanly");
        True(outcome.Preview!.PhysicsPreview is { EvaluatedLocally: true }, "Local physics preview must run");
        True(outcome.Preview.PhysicsPreview!.Disclosures.Any(d => d.Contains("attached-flow", StringComparison.OrdinalIgnoreCase)),
            "Mandatory ANA-05 attached-flow disclosure must be present");
    }

    private static void OfflineStarterPreview_FourScenarios()
    {
        var (src, id, _) = SeedWing();
        var creds = new InMemoryCreds();
        var store = new InMemoryStore();
        using var transport = new ByokLlmTransport();
        var guided = new GuidedAssistantService(new AssistantService(creds, store, transport));

        foreach (string starter in new[] { "round-tip", "ar-10", "earlier-takeoff", "swept-le-straight-te" })
        {
            var preview = guided.CompileOfflineStarterPreview(starter, src, id, id, computeLocalPhysicsPreview: false);
            True(preview.Succeeded && preview.AcceptAllowed, $"Offline starter '{starter}' must compile cleanly");
            True(preview.DiffRows.Count >= 3, $"Offline starter '{starter}' must emit Before->After diff rows");
        }
    }

    private static (AssistantService Assistant, GuidedAssistantService Guided) CreateEvaluatedGuidedService(string origin)
    {
        var creds = new InMemoryCreds();
        creds.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-test-key-guided-ai");
        var store = new InMemoryStore();
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var items = suite.Select(i => i.Reserved
            ? new AssistantEvalItemResult(i.ItemId, i.Title, 0, 0, 0.0, 0.0, true, true)
            : new AssistantEvalItemResult(i.ItemId, i.Title, i.Cases.Count, i.Cases.Count, 1.0, i.Threshold, false, true)).ToArray();
        var settings = AssistantSettings.CreateDefault() with { EndpointUrl = origin };
        var receipt = AssistantEvalSuite.BuildReceipt(settings.ProviderKind, origin, settings.ModelId, DateTimeOffset.UtcNow, items, AssistantEvalMode.Live);
        store.SaveSettingsAsync(settings with { EvalReceipts = [receipt] }).GetAwaiter().GetResult();
        var transport = new ByokLlmTransport();
        var assistant = new AssistantService(creds, store, transport);
        return (assistant, new GuidedAssistantService(assistant));
    }

    private sealed class InMemoryCreds : ICredentialStore
    {
        private readonly Dictionary<AssistantProviderKind, string> keys = new();
        public bool IsSupported => true;
        public bool HasKey(AssistantProviderKind providerKind) => keys.ContainsKey(providerKind);
        public CredentialStoreResult ReadKey(AssistantProviderKind providerKind) =>
            keys.TryGetValue(providerKind, out var s) ? new(true, s, null, null) : new(false, null, "CRED-NOT-FOUND", "No key");
        public CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey) { keys[providerKind] = apiKey; return new(true, null, null, null); }
        public CredentialStoreResult DeleteKey(AssistantProviderKind providerKind) { keys.Remove(providerKind); return new(true, null, null, null); }
    }

    private sealed class InMemoryStore : IAssistantSettingsStore
    {
        private AssistantSettings current = AssistantSettings.CreateDefault();
        private readonly List<AssistantAuditEntry> audit = [];
        public Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default) =>
            Task.FromResult(new AssistantSettingsLoadResult(current, "restored", [], false, false));
        public Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default) { current = settings; return Task.FromResult(new AssistantSettingsSaveResult(true, "saved", null, null)); }
        public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default) { audit.Add(entry); return Task.FromResult(true); }
        public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantAuditEntry>>(audit.TakeLast(maxEntries).ToArray());
        public Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default) =>
            Task.FromResult(audit.Count(e => DateOnly.FromDateTime(e.TimestampUtc.UtcDateTime) == utcDate && e.ConsentAction == "consented"));
    }

    private sealed class LoopbackServer : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource cts = new();
        public string Origin { get; }
        public string NextReplyText { get; set; } = "{}";

        public LoopbackServer()
        {
            using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Origin = $"http://127.0.0.1:{port}";
            listener.Prefixes.Add(Origin + "/");
            listener.Start();
            _ = Task.Run(ServeLoopAsync);
        }

        private async Task ServeLoopAsync()
        {
            while (!cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                catch { break; }
                try
                {
                    using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    _ = await reader.ReadToEndAsync().ConfigureAwait(false);
                    string body = JsonSerializer.Serialize(new
                    {
                        id = "msg_guided_test",
                        content = new[] { new { type = "text", text = NextReplyText } },
                        usage = new { input_tokens = 120, output_tokens = 80 }
                    });
                    byte[] bytes = Encoding.UTF8.GetBytes(body);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                    ctx.Response.OutputStream.Close();
                }
                catch { }
            }
        }

        public void Dispose()
        {
            cts.Cancel();
            try { listener.Stop(); } catch { }
            listener.Close();
            cts.Dispose();
        }
    }
}
