using System.Globalization;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// W4 track D2 done-when 2: <see cref="GuidedAssistantService"/> on the shared loopback provider with pinned, authored replies (H6,
/// H9). Expected values are committed literals: the GAI-04a diff rows of the baseline, request counts, typed states. Every reply is
/// authored, and the receipts in the settings are the same before and after: the service reads receipts and never mints one.
/// </summary>
internal static class GuidedServiceTests
{
    private const string Model = "claude-sonnet-4-5";
    private const string RounderTip =
        """{"kind":"geometry-edit","baseAcceptedId":"r4","edits":[{"op":"SetTipCornerRadius","rail":"leading","radiusMm":24.0},{"op":"SetTipCornerRadius","rail":"trailing","radiusMm":10.0}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"24 mm leading tip corner","reason":"User asked for a rounder tip"}]}""";
    private const string LiveContext = "Wing S = 1079.1 cm2, W = 1050 N; at V = 22.0 kn sigma = 1.585, h_ref = 0.45 m.";
    private static readonly IReadOnlySet<string> Kb = new HashSet<string>(StringComparer.Ordinal) { "kb:analysis-cavitation-screen" };

    internal static void Run()
    {
        Check("GuidedService_ReceiptGate_V2LockedZeroRequests_V3OneRequest_CadEditPreviewDiffRowsAndPhysics",
            () => ReceiptGateAndCadEdit().GetAwaiter().GetResult());
        Check("GuidedService_AskWithLiveContext_ContextInPayload_GroundedShown_UngroundedWithheld",
            () => AskWithLiveContext().GetAwaiter().GetResult());
        Check("GuidedService_Fr038Loop_GoalCandidateCadEditReanalysisExplainOptimizeSeed_FiveRequestsInOrder",
            () => Fr038Loop().GetAwaiter().GetResult());
        Check("GuidedService_TimeoutAndRateLimit_TypedStates_RetryAfter_NoReceiptMinted",
            () => TimeoutAndRateLimit().GetAwaiter().GetResult());
    }

    private sealed record Rig(LoopbackServer Server, AssistantServiceTests.InMemorySettingsStore Store, AssistantService Assistant,
        GuidedAssistantService Guided, LoopbackReply[] Replies) : IDisposable
    {
        public void Dispose() => Server.Dispose();
    }

    private static Rig Start(string thresholdsVersion, GuidedPhysicsProbe? physics, params LoopbackReply[] replies)
    {
        var server = LoopbackServer.Pinned(replies);
        var credentials = new AssistantServiceTests.InMemoryCredentialStore();
        credentials.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-guided-loopback-000");
        var settings = AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic, EndpointUrl = server.BaseUrl, ModelId = Model, DailyRequestCap = 50,
            TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
        };
        // A receipt carries its own kind's items (track F): a v2 receipt holds the v2 items only, a v3 receipt the whole suite.
        bool v2 = AssistantEvalThresholds.KindOf(thresholdsVersion) == AssistantReceiptKind.V2;
        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Where(def => !v2 || AssistantEvalSuite.V2ItemIds.Contains(def.ItemId))
            .Select(def => def.Reserved
                ? new AssistantEvalItemResult(def.ItemId, def.Title, 0, 0, 0.0, def.Threshold, true, false)
                : new AssistantEvalItemResult(def.ItemId, def.Title, def.Cases.Count, def.Cases.Count, 1.0, def.Threshold, false, true))
            .ToArray();
        var receipt = AssistantEvalSuite.BuildReceipt(AssistantProviderKind.Anthropic, server.BaseUrl, Model,
            new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero), items, AssistantEvalMode.Live, "receipt-" + thresholdsVersion, thresholdsVersion);
        var store = new AssistantServiceTests.InMemorySettingsStore(settings with { EvalReceipts = [receipt] });
        var assistant = new AssistantService(credentials, store, new ByokLlmTransport(new LoopbackOnlyHandler(), disposeHandler: true),
            KnowledgeRetriever.LoadEmbedded(), () => new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));
        return new Rig(server, store, assistant, new GuidedAssistantService(assistant, physics), replies);
    }

    private static byte[] Baseline() => File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "foil", "guided-baseline-4.3.foil"));

    private static string Example(AssistantProposalKind kind, string? label = null) => label is null
        ? AssistantResponseContracts.All.Single(c => c.Kind == kind).Variants[0].Example
        : AssistantResponseContracts.Variant(kind, label).Example;

    // H6: every pinned reply here is hand-written, and the settings hold exactly the seeded receipt afterwards.
    private static async Task NoReceiptMinted(Rig rig)
    {
        Equal(true, rig.Replies.All(r => r.Origin == LoopbackReply.AuthoredOrigin), "every pinned reply is authored");
        var receipts = (await rig.Store.LoadSettingsAsync()).Settings.EvalReceipts;
        Equal(1, receipts.Count, "receipts after the run");
        Equal(true, receipts[0].ReceiptId.StartsWith("receipt-", StringComparison.Ordinal), "the seeded receipt only");
    }

    private static async Task<GuidedCallOutcome> Send(Rig rig, GuidedRequest request)
    {
        var prepared = await rig.Guided.PrepareAsync(request);
        Equal(null, prepared.Blocked?.Code, request.Step + " not blocked");
        return await rig.Guided.SendAsync(prepared, prepared.Call!.Payload.PayloadSha256);
    }

    private static string F(double? value, string format) => value?.ToString(format, CultureInfo.InvariantCulture) ?? "null";

    private static async Task ReceiptGateAndCadEdit()
    {
        byte[] baseline = Baseline();
        using (var v2 = Start("2.0", null, LoopbackReply.AnthropicText(RounderTip)))
        {
            Equal(AssistantReceiptKind.V2, await v2.Guided.ReceiptKindAsync(), "v2 receipt kind");
            var locked = await v2.Guided.PrepareAsync(GuidedAssistantService.CadEdit("Make the tip rounder", "r4"));
            Equal(GuidedCallState.Locked, locked.Blocked?.State, "v2 locks the guided edit");
            Equal(GuidedRefusalCodes.GuidedLocked, locked.Blocked?.Code, "locked code");
            Equal(null, locked.Call, "no prepared call");
            // A v2 receipt keeps the v2 proposal features (Ruling 311 Q8).
            var proposals = await v2.Assistant.PreparePreviewAsync(new AssistantPreviewRequest(AssistantArea.Cad, AssistantProposalKind.GeometryEdit,
                "System", "Make the tip rounder"));
            Equal(true, proposals.Allowed, "v2 keeps proposals");
            Equal(0, v2.Server.RequestCount, "v2: zero requests");
        }

        GuidedPhysicsProbe probe = bytes => bytes.AsSpan().SequenceEqual(baseline) ? new(11.5, 1.10) : new(11.6, 1.09);
        using var v3 = Start("3.0", probe, LoopbackReply.AnthropicText(RounderTip));
        Equal(AssistantReceiptKind.V3, await v3.Guided.ReceiptKindAsync(), "v3 receipt kind");
        var prepared = await v3.Guided.PrepareAsync(GuidedAssistantService.CadEdit("Make the tip rounder", "r4"));
        Equal(null, prepared.Blocked, "v3 unlocks the guided edit");
        Equal(0, v3.Server.RequestCount, "prepare sends nothing");
        var edit = await v3.Guided.SendCadEditAsync(prepared, prepared.Call!.Payload.PayloadSha256, baseline, "r4");
        Equal(1, v3.Server.RequestCount, "v3: exactly one request");
        Equal(GuidedCallState.Shown, edit.Outcome.State, "shown");
        var preview = edit.Preview!;
        Equal(true, preview.Succeeded, "preview admitted: " + preview.ErrorCode);
        Equal("FoilDSL 4.3->4.3 Preserved|Span 900.0->900.0 Preserved|Area 1079.1->1077.0 Derived|Aspect ratio 7.51->7.52 Derived|" +
              "Root chord 120.0->120.0 Preserved|Tip chord (flat edge) 98.8->83.9 Derived|Leading tip corner 12.0->24.0 Stated|" +
              "Trailing tip corner 8.0->10.0 Stated",
            string.Join("|", preview.DiffRows.Where(r => r.Field != "Quarter-chord sweep").Select(r => $"{r.Field} {r.BeforeValue}->{r.AfterValue} {r.Badge}")),
            "GAI-04a diff rows");
        var physics = preview.PhysicsPreview!;
        Equal("11.5|11.6|1.10|1.09|True", string.Join("|", F(physics.TakeoffSpeedKnBefore, "0.0"), F(physics.TakeoffSpeedKnAfter, "0.0"),
            F(physics.ClMaxBefore, "0.00"), F(physics.ClMaxAfter, "0.00"), physics.EvaluatedLocally), "physics preview before/after");
        Equal(GuidedAssistantService.PhysicsDisclosure, physics.Disclosures.Single(), "physics disclosure");
        Equal(true, v3.Server.Requests[0].Body.Contains("r4", StringComparison.Ordinal), "the accepted id reaches the model");
        await NoReceiptMinted(v3);
    }

    private static async Task AskWithLiveContext()
    {
        const string Grounded = """{"kind":"contextual-qa","text":"At 22.0 kn the cavitation number sigma is 1.585.","citations":["kb:analysis-cavitation-screen"]}""";
        const string Ungrounded = """{"kind":"contextual-qa","text":"The stall angle is 19.4 degrees.","citations":["kb:analysis-cavitation-screen"]}""";
        using var rig = Start("3.0", null, LoopbackReply.AnthropicText(Grounded), LoopbackReply.AnthropicText(Ungrounded));
        var shown = await Send(rig, GuidedAssistantService.Ask("What is my cavitation margin at 22 kn?", LiveContext, Kb));
        Equal(GuidedCallState.Shown, shown.State, "grounded answer: " + shown.Code);
        Equal("At 22.0 kn the cavitation number sigma is 1.585.", shown.Validation?.ContextualQa?.Text, "grounded text");
        Equal(true, rig.Server.Requests[0].Body.Contains("sigma = 1.585", StringComparison.Ordinal), "the live context reaches the model");
        var withheld = await Send(rig, GuidedAssistantService.Ask("What is my stall angle?", LiveContext, Kb));
        Equal(GuidedCallState.Withheld, withheld.State, "ungrounded numeral");
        Equal(2, rig.Server.RequestCount, "two requests");
        await NoReceiptMinted(rig);
    }

    private static async Task Fr038Loop()
    {
        byte[] baseline = Baseline();
        GuidedPhysicsProbe probe = bytes => bytes.AsSpan().SequenceEqual(baseline) ? new(11.5, 1.10) : new(11.6, 1.09);
        const string Explanation = """{"kind":"explanation","text":"In run-2 at 22.0 kn, sigma 1.585 is the cavitation number.","citations":["run-2","kb:analysis-cavitation-screen"]}""";
        using var rig = Start("3.0", probe,
            LoopbackReply.AnthropicText(Example(AssistantProposalKind.RequirementDecomp)),
            LoopbackReply.AnthropicText(Example(AssistantProposalKind.CandidateIntentDelta)),
            LoopbackReply.AnthropicText(RounderTip),
            LoopbackReply.AnthropicText(Explanation),
            LoopbackReply.AnthropicText(Example(AssistantProposalKind.ExperimentConfig, "optimize")));

        var goal = await Send(rig, GuidedAssistantService.Goal("A 90 kg advanced wingfoil-surf rider, span under 950 mm"));
        Equal(GuidedCallState.Shown, goal.State, "goal: " + goal.Code);
        Equal(true, goal.Validation?.RequirementDecomp is not null, "goal carries the FoilReq brief");
        var candidate = await Send(rig, GuidedAssistantService.Candidate("A first candidate for the brief"));
        Equal(GuidedCallState.Shown, candidate.State, "candidate: " + candidate.Code);
        Equal("0.93", F(candidate.Validation?.CandidateIntent?.SpanMeters, "0.00"), "candidate span");

        var prepared = await rig.Guided.PrepareAsync(GuidedAssistantService.CadEdit("Make the tip rounder", "r4"));
        var edit = await rig.Guided.SendCadEditAsync(prepared, prepared.Call!.Payload.PayloadSha256, baseline, "r4");
        Equal(true, edit.Preview?.Succeeded, "CAD edit preview");

        int before = rig.Server.RequestCount;
        var re = rig.Guided.Reanalyze(edit.Preview!.CandidateSourceBytes!, "r5", "run-2");
        Equal(before, rig.Server.RequestCount, "re-analysis is local: no request");
        Equal("7.52|1077.0|True|True|11.6", string.Join("|", F(re.Estimates.AspectRatio, "0.00"), F(re.Estimates.AreaSquareMeters * 1e4, "0.0"),
            re.Snapshot.HasFreshAnalysis, re.Snapshot.HasTakeoffEvaluation, F(re.Physics?.TakeoffSpeedKn, "0.0")), "re-analysis readings");
        Equal(false, re.Hints.Any(h => h.HintId == "stale-analysis-refresh"), "a fresh re-analysis leaves no stale hint");

        var explain = await Send(rig, GuidedAssistantService.Explain("Explain the new result", new HashSet<string>(StringComparer.Ordinal) { "run-2" },
            LiveContext, Kb));
        Equal(GuidedCallState.Shown, explain.State, "explanation: " + explain.Code);
        var seed = await Send(rig, GuidedAssistantService.OptimizeSeed("Optimize for takeoff and cruise"));
        Equal(GuidedCallState.Shown, seed.State, "optimize seed: " + seed.Code);
        var config = seed.Validation!.ExperimentConfig!;
        Equal("optimize|op-takeoff,op-cruise|60|7", $"{config.Mode}|{string.Join(",", config.OperatingPointIds!)}|{config.MaxEvaluations}|{config.Seed}",
            "the optimize fields that seed Area 4");

        Equal(5, rig.Server.RequestCount, "five requests: goal, candidate, CAD edit, explanation, optimize seed");
        string[] kinds = ["requirement-decomp", "candidate-intent-delta", "geometry-edit", "explanation", "experiment-config"];
        for (int i = 0; i < kinds.Length; i++)
            Equal(true, rig.Server.Requests[i].Body.Contains(kinds[i], StringComparison.Ordinal), $"request {i} carries the {kinds[i]} contract");
        await NoReceiptMinted(rig);
    }

    private static async Task TimeoutAndRateLimit()
    {
        using var rig = Start("3.0", null,
            new LoopbackReply(200, "{}", Delay: TimeSpan.FromSeconds(AssistantSettings.MinTimeoutSeconds + 3)),
            new LoopbackReply(429, """{"error":"rate"}""", Headers: new Dictionary<string, string> { ["retry-after"] = "7" }),
            new LoopbackReply(429, """{"error":"rate"}"""));
        var request = GuidedAssistantService.Ask("What is my cavitation margin at 22 kn?", LiveContext, Kb);
        var timeout = await Send(rig, request);
        Equal(GuidedCallState.Timeout, timeout.State, "timeout state");
        Equal("ASSISTANT-TIMEOUT", timeout.Code, "timeout code");
        Equal(GuidedAssistantService.TimeoutMessage, timeout.Message, "timeout copy");
        var limited = await Send(rig, request);
        Equal(GuidedCallState.RateLimited, limited.State, "rate-limit state");
        Equal(7, limited.RetryAfterSeconds, "retry-after seconds");
        Equal("The provider is limiting requests. Nothing changed. Retry in 7 s.", limited.Message, "rate-limit copy with retry-after");
        var bare = await Send(rig, request);
        Equal(null, bare.RetryAfterSeconds, "no retry-after header");
        Equal("The provider is limiting requests. Nothing changed. Retry in a minute.", bare.Message, "rate-limit copy without retry-after");
        Equal("error|error|error", string.Join("|", rig.Store.AuditEntries.Select(e => e.Verdict)), "each failure is audited");
        Equal(3, rig.Server.RequestCount, "three requests, no silent retry");
        await NoReceiptMinted(rig);
    }
}
