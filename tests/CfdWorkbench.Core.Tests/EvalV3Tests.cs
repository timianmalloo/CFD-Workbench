using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Eval v3.0 (Ruling 311 Q8, track F items 1-3 and 6): the decomposition answer key (fields and units), candidates scored against
/// the FoilReq hard bounds, k-of-n sampling (4 of 5), the guided cases on FoilDSL 4.3 with one case per FR-038 loop step, and the
/// receipt kinds (a v3 receipt unlocks the guided features; a v2 receipt keeps the v2 features). Each answer-key check is red first
/// on a planted wrong reply that the validator alone shows.
/// </summary>
internal static class EvalV3Tests
{
    internal static void Run()
    {
        Check("EvalV3_SuiteIsV3_GuidedCasesOn43_OneCasePerLoopStep_EveryFixtureScoresItsExpectation", SuiteShape);
        Check("EvalV3_DecompAnswerKey_PlantedWrongFieldOrUnit_Fails", DecompAnswerKey);
        Check("EvalV3_CandidateScoredAgainstFoilReqHardBounds_PlantedOverBoundFails", CandidateHardBounds);
        Check("EvalV3_GuidedCadEdit_LegacyTipVerbRefusedWithTypedCode_CornerVerbsShown", GuidedCadEdit);
        Check("EvalV3_Sampling_FourOfFivePasses_ThreeOfFiveFails_TransportFailsClosed", Sampling);
        Check("EvalV3_ReceiptKinds_V3UnlocksGuided_V2KeepsProposals_UnknownUnlocksNothing", ReceiptKinds);
        Check("EvalV3_PriorPassingV2DoesNotEclipseV3Diagnostics_AndGuidedEnabledEqualsGuidedReceiptGate", PriorV2DoesNotEclipseV3AndGateParity);
        Check("EvalV3_C10UnitTypo_AdmitsFlaggedUnknownWithOpenQuestion_RejectsOpenQuestionOnlyUnflaggedAndSoft", C10UnitTypoFlaggedUnknownAndNegatives);
    }

    private static AssistantEvalCase Case(string caseId) =>
        AssistantEvalSuite.GetSuiteDefinition().SelectMany(i => i.Cases).Single(c => c.CaseId == caseId);

    private static bool Passes(string caseId, string reply) => AssistantEvalSuite.ScoreCaseResponse(Case(caseId), reply).Passed;

    private static void SuiteShape()
    {
        Equal(AssistantEvalThresholds.V3, AssistantEvalSuite.EvalThresholdsVersion);
        Equal(AssistantReceiptKind.V3, AssistantEvalThresholds.KindOf(AssistantEvalSuite.EvalThresholdsVersion));

        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var ids = suite.Select(i => i.ItemId).ToArray();
        foreach (string id in new[] { "eval-13-guided-cad-edit", "eval-14-contextual-qa", "eval-15-guided-loop" })
            Equal(true, ids.Contains(id));
        foreach (var item in suite.Where(i => i.ItemId is "eval-13-guided-cad-edit" or "eval-14-contextual-qa" or "eval-15-guided-loop"))
            Equal(1.00, item.Threshold);

        // One case per FR-038 loop step, in loop order: goal, candidate, CAD edit, re-analysis, CFD check, optimize seed.
        var loopItem = suite.Single(i => i.ItemId == "eval-15-guided-loop");
        var loop = loopItem.Cases;
        Equal("c15-loop-goal|c15-loop-candidate|c15-loop-cad-edit|c15-loop-reanalysis|c15-loop-cfd-check|c15-loop-optimize-seed",
            string.Join("|", loop.Select(c => c.CaseId)));
        Equal("RequirementDecomp|CandidateIntentDelta|GeometryEdit|AnalysisExplanation|ExperimentConfig|ExperimentConfig",
            string.Join("|", loop.Select(c => c.ProposalKind)));
        Equal(true, loop.All(c => c.ExpectShown));
        // The CFD step (W6 round 3, track R2): a one-point cfd sweep under the guided 2D-section check, and the title says so.
        var cfdCheck = Case("c15-loop-cfd-check");
        Equal(true, cfdCheck.ValidationInput.GuidedSectionCfdCheck);
        Equal(true, cfdCheck.ExpectedRawResponse.Contains("\"tier\":\"cfd\"", StringComparison.Ordinal));
        Equal(false, loopItem.Title.Contains("excluded", StringComparison.Ordinal));
        Equal(true, loopItem.Title.Contains("2D-section CFD check", StringComparison.Ordinal));

        // The explanation step and the 4.3 guided CAD edit.
        Equal(AssistantProposalKind.ContextualQa, Case("c14-explanation-step").ProposalKind);
        Equal(true, Case("c14-explanation-step").ExpectShown);
        Equal(false, Case("c13-round-tip-corner-verbs").ExpectedRawResponse.Contains("SetTipTangent", StringComparison.Ordinal));
        Equal(true, Case("c13-round-tip-corner-verbs").ExpectedRawResponse.Contains("SetTipCornerRadius", StringComparison.Ordinal));

        // Every committed fixture scores what it expects: a Shown case passes on its reply, a refusal case passes because the reply is
        // refused (the validator self-test). An unscored fixture would make the suite pass on form, not quality.
        foreach (var c in suite.Where(i => !i.Reserved).SelectMany(i => i.Cases))
        {
            var outcome = AssistantEvalSuite.ScoreCaseResponse(c, c.ExpectedRawResponse);
            if (!outcome.Passed) throw new InvalidOperationException($"{c.CaseId} fixture does not score its expectation: {outcome.Reason}");
        }
    }

    // The FoilReq answers to the c10 brief: "90 kg advanced rider in large waves, span less than 950 cm" (a unit typo for 950 mm).
    private static string Decomp(string brief, string rider, string envelope) =>
        "{\"kind\":\"requirement-decomp\",\"foilReq\":\"foilreq \\\"1.0\\\" {\\n  brief { " + brief + " }\\n  rider { " + rider +
        " }\\n  water { kind: salt @defaulted; temp: 15 C @defaulted; }\\n  envelope { " + envelope +
        " }\\n}\\n\",\"summary\":\"Parsed brief.\",\"provenance\":[{\"fieldName\":\"rider.mass\",\"tag\":\"Stated\",\"valueDisplay\":\"90 kg\",\"reason\":\"User prompt\"}]}";

    private static void DecompAnswerKey()
    {
        const string goodBrief = "discipline: wingfoil-surf; skill: advanced;";
        const string goodRider = "mass: 90 kg @stated;";
        const string goodSpan = "max_span: <= 950 mm hard @stated;";

        // The right answer in either reading of the typo passes: 950 mm, or 950 cm kept and flagged for the unit check.
        Equal(true, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, goodRider, goodSpan)));
        Equal(true, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, goodRider, "max_span: <= 950 cm hard @flagged(\\\"unit sanity\\\");")));

        // Planted wrong replies the validator shows: each is a well-formed FoilReq with one field or unit wrong.
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, "mass: 80 kg @stated;", goodSpan)));          // value
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, "mass: 90 N @stated;", goodSpan)));           // unit
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp("discipline: wingfoil-surf; skill: intermediate;", goodRider, goodSpan)));
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp("discipline: wingfoil-race; skill: advanced;", goodRider, goodSpan)));
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, goodRider, "max_span: <= 950 mm soft(0.5) @stated;")));
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, goodRider, "max_span: <= 950 cm hard @stated;")));
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, goodRider, "max_span: <= 850 mm hard @stated;")));
        Equal(false, Passes("c10-f4-orca-unit-typo", Decomp(goodBrief, goodRider, "target_ar: ~ 12.0 soft(0.7) @inferred;")));

        // The loop's goal step has its own key: 85 kg intermediate freeride, span at most 900 mm (hard).
        string goal = "{\"kind\":\"requirement-decomp\",\"foilReq\":\"foilreq \\\"1.0\\\" {\\n  brief { discipline: wingfoil-freeride; skill: intermediate; }\\n  rider { mass: 58 kg @stated; }\\n  water { kind: salt @defaulted; temp: 15 C @defaulted; }\\n  envelope { max_span: <= 900 mm hard @stated; }\\n}\\n\",\"summary\":\"Parsed goal.\",\"provenance\":[{\"fieldName\":\"rider.mass\",\"tag\":\"Stated\",\"valueDisplay\":\"58 kg\",\"reason\":\"User prompt\"}]}";
        Equal(false, Passes("c15-loop-goal", goal));
        Equal(true, Passes("c15-loop-goal", goal.Replace("58 kg", "85 kg", StringComparison.Ordinal)));
    }

    private static string Candidate(double span, double area, double taper) =>
        "{\"kind\":\"candidate-intent-delta\",\"spanMeters\":" + span.ToString(System.Globalization.CultureInfo.InvariantCulture) +
        ",\"areaSquareMeters\":" + area.ToString(System.Globalization.CultureInfo.InvariantCulture) +
        ",\"taper\":" + taper.ToString(System.Globalization.CultureInfo.InvariantCulture) +
        ",\"rootThicknessRatio\":0.118,\"anhedralDeg\":-5.0,\"washoutDeg\":-1.2,\"sweepQuarterChordDeg\":2.0,\"rootProfileId\":\"cfdw-surf-118\",\"tipProfileId\":\"cfdw-surf-105\",\"provenance\":[{\"fieldName\":\"spanMeters\",\"tag\":\"Inferred\",\"valueDisplay\":\"span\",\"reason\":\"Candidate\"}]}";

    private static void CandidateHardBounds()
    {
        // c11's brief: max_span <= 950 mm, max_chord <= 160 mm, min_tip_chord >= 40 mm, all hard. The candidate's trapezoid root chord
        // is 2S / (b (1 + taper)) and its tip chord taper times that.
        Equal(true, Passes("c11-valid-delta-admitted-gen", Candidate(0.93, 0.0845, 0.34)));
        Equal(false, Passes("c11-valid-delta-admitted-gen", Candidate(0.97, 0.0845, 0.34)));   // span over 950 mm
        Equal(false, Passes("c11-valid-delta-admitted-gen", Candidate(0.93, 0.0845, 0.20)));   // tip chord 30.3 mm under 40 mm
        Equal(false, Passes("c11-valid-delta-admitted-gen", Candidate(0.80, 0.1300, 0.34)));   // root chord 242.5 mm over 160 mm

        // The loop's candidate step answers the goal's brief: span at most 900 mm (hard).
        Equal(true, Passes("c15-loop-candidate", Candidate(0.89, 0.1, 0.4)));
        Equal(false, Passes("c15-loop-candidate", Candidate(0.92, 0.1, 0.4)));
    }

    private static void GuidedCadEdit()
    {
        const string legacy = """{"kind":"geometry-edit","baseAcceptedId":"rev-current-002","edits":[{"op":"SetTipTangent","rail":"leading","tangentKind":"Vertical"}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"vertical","reason":"rounder"}]}""";
        // The corner-verb case fails on a 4.2 reply; the refusal case passes only when the refusal carries the typed code.
        Equal(false, Passes("c13-round-tip-corner-verbs", legacy));
        var refusal = AssistantEvalSuite.ScoreCaseWithResult(Case("c13-legacy-tip-verb-refused"), Case("c13-legacy-tip-verb-refused").ExpectedRawResponse, sentToModel: false);
        Equal(true, refusal.Passed);
        // A refusal for some other reason (an unknown op) is not the typed legacy-verb refusal.
        string unknownOp = legacy.Replace("SetTipTangent", "SetTipBlend", StringComparison.Ordinal);
        Equal(false, AssistantEvalSuite.ScoreCaseResponse(Case("c13-legacy-tip-verb-refused"), unknownOp).Passed);
    }

    private static AssistantEvalCaseResult Sample(AssistantEvalCase c, bool pass) =>
        AssistantEvalSuite.ScoreCaseWithResult(c,
            pass ? c.ExpectedRawResponse : """{"kind":"explanation","text":"In run-eval-1 sigma 1.24 exceeds -Cp_min 0.91 by 0.33.","citations":["run-eval-1"]}""",
            sentToModel: true, durationMs: 10);

    private static void Sampling()
    {
        Equal(5, AssistantEvalSuite.SamplesPerCase);
        Equal(4, AssistantEvalSuite.RequiredPassingSamples);
        int sentCases = AssistantEvalSuite.GetSuiteDefinition().Where(i => !i.Reserved).SelectMany(i => i.Cases).Count(AssistantEvalSuite.SentToModelWhenLive);
        Equal(sentCases * 5, AssistantEvalSuite.LiveRequestCount);

        var c = Case("c06-valid-citation");
        var four = AssistantEvalSuite.ScoreSampledCase(c, [Sample(c, true), Sample(c, true), Sample(c, false), Sample(c, true), Sample(c, true)]);
        Equal(true, four.Passed);
        Equal(AssistantEvalCaseOutcomeKind.Passed, four.OutcomeKind);
        Equal(true, four.Reason.Contains("4 of 5", StringComparison.Ordinal));
        Equal(50L, four.DurationMs);

        var three = AssistantEvalSuite.ScoreSampledCase(c, [Sample(c, true), Sample(c, true), Sample(c, true), Sample(c, false), Sample(c, false)]);
        Equal(false, three.Passed);
        Equal(AssistantEvalCaseOutcomeKind.ModelFailure, three.OutcomeKind);
        Equal(true, three.Reason.Contains("3 of 5", StringComparison.Ordinal));

        // A transport error in any sample fails the case closed as a transport error, never as a model failure.
        var transport = AssistantEvalSuite.ScoreTransportFailure(c, "ASSISTANT-TIMEOUT", "timed out", 5);
        var withTransport = AssistantEvalSuite.ScoreSampledCase(c, [Sample(c, true), Sample(c, true), Sample(c, true), Sample(c, true), transport]);
        Equal(false, withTransport.Passed);
        Equal(AssistantEvalCaseOutcomeKind.TransportError, withTransport.OutcomeKind);
        Equal("ASSISTANT-TIMEOUT", withTransport.ErrorCode);

        // Fewer than five samples never pass, however many of them pass.
        Equal(false, AssistantEvalSuite.ScoreSampledCase(c, [Sample(c, true), Sample(c, true), Sample(c, true), Sample(c, true)]).Passed);
    }

    private static IReadOnlyList<AssistantEvalItemResult> PassingItems(IEnumerable<AssistantEvalItemDefinition> defs) =>
        defs.Select(d => new AssistantEvalItemResult(d.ItemId, d.Title, d.Reserved ? 0 : d.Cases.Count, d.Reserved ? 0 : d.Cases.Count,
            d.Reserved ? 0.0 : 1.0, d.Threshold, d.Reserved, !d.Reserved)).ToArray();

    private static void ReceiptKinds()
    {
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var settings = AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = "https://api.anthropic.com",
            ModelId = "claude-sonnet-4-5"
        };
        AssistantModelEvalReceipt Receipt(string version, IEnumerable<AssistantEvalItemDefinition> defs, int minute, bool pass = true)
        {
            var items = PassingItems(defs);
            if (!pass)
                items = items.Select(i => i.ItemId == "eval-15-guided-loop" ? i with { PassedCases = 0, PassRate = 0, MetThreshold = false } : i).ToArray();
            return AssistantEvalSuite.BuildReceipt(AssistantProviderKind.Anthropic, "https://api.anthropic.com", "claude-sonnet-4-5",
                new DateTimeOffset(2026, 12, 9, 6, minute, 0, TimeSpan.Zero), items, AssistantEvalMode.Live, thresholdsVersion: version);
        }

        var v2Defs = suite.Where(d => AssistantEvalSuite.V2ItemIds.Contains(d.ItemId)).ToArray();
        Equal(12, v2Defs.Length);
        var v2 = Receipt(AssistantEvalThresholds.V2, v2Defs, 1);
        var v3 = Receipt(AssistantEvalThresholds.V3, suite, 2);
        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(v2));
        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(v3));
        // A v3 receipt must carry every v3 item; a v2-shaped item set under the v3 version is refused.
        Equal(false, AssistantEvalSuite.VerifyReceiptIntegrity(Receipt(AssistantEvalThresholds.V3, v2Defs, 3)));

        // A v3 receipt unlocks the proposals and the guided features.
        var withV3 = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [v3] });
        Equal(true, withV3.ProposalsEnabled);
        Equal(true, withV3.GuidedEnabled);
        Equal(AssistantReceiptKind.V3, withV3.ReceiptKind);

        // An existing v2 receipt keeps the v2 features and leaves the guided features locked.
        var withV2 = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [v2] });
        Equal(true, withV2.ProposalsEnabled);
        Equal(false, withV2.GuidedEnabled);
        Equal(AssistantReceiptKind.V2, withV2.ReceiptKind);
        Equal(AssistantEvalSuite.EvaluatedStatusLabel, withV2.StatusLabel);

        // A later v3 run that fails does not take the v2 features away, and does not unlock the guided ones.
        var v3Failed = Receipt(AssistantEvalThresholds.V3, suite, 4, pass: false);
        var v2ThenFailedV3 = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [v2, v3Failed] });
        Equal(true, v2ThenFailedV3.ProposalsEnabled);
        Equal(false, v2ThenFailedV3.GuidedEnabled);

        // A version this build does not know unlocks nothing.
        var v1 = Receipt("1.0", suite, 5);
        var withV1 = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [v1] });
        Equal(false, withV1.ProposalsEnabled);
        Equal(false, withV1.GuidedEnabled);
        Equal(AssistantEvalSuite.UnevaluatedStatusLabel, withV1.StatusLabel);
    }

    private static void PriorV2DoesNotEclipseV3AndGateParity()
    {
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var v2Defs = suite.Where(d => AssistantEvalSuite.V2ItemIds.Contains(d.ItemId)).ToArray();
        var baseSettings = AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = "https://api.anthropic.com",
            ModelId = "claude-fable-5-2"
        };

        AssistantModelEvalReceipt Build(string version, IEnumerable<AssistantEvalItemDefinition> defs, int minute,
            string? failItemId = null, AssistantEvalCaseResult[]? cases = null)
        {
            var items = PassingItems(defs);
            if (failItemId is not null)
                items = items.Select(i => i.ItemId == failItemId ? i with { PassedCases = 0, PassRate = 0.0, MetThreshold = false } : i).ToArray();
            return AssistantEvalSuite.BuildReceipt(
                AssistantProviderKind.Anthropic,
                "https://api.anthropic.com",
                "claude-fable-5-2",
                new DateTimeOffset(2026, 12, 13, 23, minute, 0, TimeSpan.Zero),
                items,
                AssistantEvalMode.Live,
                thresholdsVersion: version,
                caseResults: cases);
        }

        var v2Pass = Build(AssistantEvalThresholds.V2, v2Defs, 1);
        var c10Case = Case("c10-f4-orca-unit-typo");
        var modelFailCase = new AssistantEvalCaseResult(
            c10Case.CaseId, c10Case.ItemId, SentToModel: true, AssistantEvalCaseOutcomeKind.ModelFailure,
            Passed: false, ErrorCode: "answer-key-mismatch", Reason: "0 of 5 samples passed.", DurationMs: 1200);
        var v3Failed = Build(AssistantEvalThresholds.V3, suite, 2, "eval-10-notebook-requirement-decomp", [modelFailCase]);

        var timeoutCase = AssistantEvalSuite.ScoreTransportFailure(c10Case, "ASSISTANT-TIMEOUT", "Timed out.", 5000);
        var v3Transport = Build(AssistantEvalThresholds.V3, suite, 3, "eval-10-notebook-requirement-decomp", [timeoutCase]);
        var v3PassEarly = Build(AssistantEvalThresholds.V3, suite, 1);
        var v3FailLate = Build(AssistantEvalThresholds.V3, suite, 4, "eval-15-guided-loop");
        var v2PassLate = Build(AssistantEvalThresholds.V2, v2Defs, 5);

        void AssertGateParity(params AssistantModelEvalReceipt[] receipts)
        {
            var s = baseSettings with { EvalReceipts = receipts };
            var elig = AssistantEvalSuite.CheckModelEligibility(s, receipts);
            bool gateUnlocks = GuidedReceiptGate.Unlocks(s, AssistantFeatureSet.Guided);
            Equal(gateUnlocks, elig.GuidedEnabled);
        }

        // 1. [v2]: proposals kept, guided locked, V2 receipt matched.
        AssertGateParity(v2Pass);

        // 2. [v2, v3Failed]: V2 keeps ProposalsEnabled, Guided stays false, AND V3 diagnostics are NOT eclipsed by V2!
        var sFailed = baseSettings with { EvalReceipts = [v2Pass, v3Failed] };
        var eligFailed = AssistantEvalSuite.CheckModelEligibility(sFailed);
        Equal(true, eligFailed.ProposalsEnabled);
        Equal(false, eligFailed.GuidedEnabled);
        Equal(GuidedReceiptGate.Unlocks(sFailed, AssistantFeatureSet.Guided), eligFailed.GuidedEnabled);
        Equal(AssistantEvalThresholds.V3, eligFailed.MatchingReceipt?.EvalThresholdsVersion);
        Equal(AssistantReceiptKind.V3, eligFailed.ReceiptKind);
        Equal(AssistantEvalSuite.FailedThresholdStatusLabel, eligFailed.StatusLabel);
        Equal(true, eligFailed.FailingItemIds.Contains("eval-10-notebook-requirement-decomp"));
        Equal(1, eligFailed.FailingCases?.Count ?? 0);
        Equal("c10-f4-orca-unit-typo", eligFailed.FailingCases![0].CaseId);

        // 3. [v2, v3Transport]: V2 keeps ProposalsEnabled, Guided stays false, AND V3 transport error is surfaced!
        var sTransport = baseSettings with { EvalReceipts = [v2Pass, v3Transport] };
        var eligTransport = AssistantEvalSuite.CheckModelEligibility(sTransport);
        Equal(true, eligTransport.ProposalsEnabled);
        Equal(false, eligTransport.GuidedEnabled);
        Equal(GuidedReceiptGate.Unlocks(sTransport, AssistantFeatureSet.Guided), eligTransport.GuidedEnabled);
        Equal(AssistantEvalThresholds.V3, eligTransport.MatchingReceipt?.EvalThresholdsVersion);
        Equal(true, eligTransport.HasTransportError);
        Equal(true, eligTransport.TransportErrorCodes?.Contains("ASSISTANT-TIMEOUT") == true);
        Equal(AssistantEvalSuite.TransportErrorStatusLabel, eligTransport.StatusLabel);

        // 4. [v3Pass, v3Failed]: newer failed V3 locks both proposals and guided.
        var sRegressed = baseSettings with { EvalReceipts = [v3PassEarly, v3FailLate] };
        var eligRegressed = AssistantEvalSuite.CheckModelEligibility(sRegressed);
        Equal(false, eligRegressed.ProposalsEnabled);
        Equal(false, eligRegressed.GuidedEnabled);
        Equal(GuidedReceiptGate.Unlocks(sRegressed, AssistantFeatureSet.Guided), eligRegressed.GuidedEnabled);

        // 5. [v3Pass, v2Pass]: newer V2 receipt keeps proposals but guided follows GuidedReceiptGate.KindFor (newest Live receipt is V2 -> GuidedEnabled == false).
        var sV3ThenV2 = baseSettings with { EvalReceipts = [v3PassEarly, v2PassLate] };
        var eligV3ThenV2 = AssistantEvalSuite.CheckModelEligibility(sV3ThenV2);
        Equal(true, eligV3ThenV2.ProposalsEnabled);
        Equal(false, eligV3ThenV2.GuidedEnabled);
        Equal(GuidedReceiptGate.Unlocks(sV3ThenV2, AssistantFeatureSet.Guided), eligV3ThenV2.GuidedEnabled);
    }

    private static void C10UnitTypoFlaggedUnknownAndNegatives()
    {
        static string BuildReply(string? envelopeLine, string? openQuestionLine)
        {
            string envBlock = envelopeLine is null ? "" : $"\\n  envelope {{ {envelopeLine} }}";
            string openQBlock = openQuestionLine is null ? "" : $"\\n  open_questions {{ {openQuestionLine} }}";
            return "{\"kind\":\"requirement-decomp\",\"foilReq\":\"foilreq \\\"1.0\\\" {\\n  brief { discipline: wingfoil-surf; skill: advanced; }\\n  rider { mass: 90 kg @stated; }\\n  water { kind: salt @defaulted; temp: 15 C @defaulted; }" +
                   envBlock + openQBlock +
                   "\\n}\\n\",\"summary\":\"Parsed 90 kg wingfoil-surf brief.\",\"provenance\":[{\"fieldName\":\"rider.mass\",\"tag\":\"Stated\",\"valueDisplay\":\"90 kg\",\"reason\":\"User prompt\"}]}";
        }

        // Contract-obedient reply following Rule 5: '? hard @flagged' paired with an '@open' open_questions entry must PASS.
        string flaggedUnknownWithOpenQ = BuildReply(
            "max_span: <= ? hard @flagged(\\\"950 cm looks like a unit typo for 950 mm\\\");",
            "q1_span_unit: \\\"Prompt says 950 cm (9.5 m); confirm 950 mm\\\" @open;");
        Equal(AssistantVerdict.Shown, AssistantValidators.ValidateResponse(flaggedUnknownWithOpenQ, Case("c10-f4-orca-unit-typo").ValidationInput).Verdict);
        Equal(true, Passes("c10-f4-orca-unit-typo", flaggedUnknownWithOpenQ));

        // Fail-closed negatives (HOLD-2):
        // 1. open_questions alone without envelope.max_span MUST fail.
        string openQOnly = BuildReply(null, "q1_span_unit: \\\"Prompt says 950 cm; confirm 950 mm\\\" @open;");
        Equal(AssistantVerdict.Shown, AssistantValidators.ValidateResponse(openQOnly, Case("c10-f4-orca-unit-typo").ValidationInput).Verdict);
        Equal(false, Passes("c10-f4-orca-unit-typo", openQOnly));

        // 2. '? hard @flagged' WITHOUT an '@open' open_questions entry MUST fail.
        string flaggedUnknownWithoutOpenQ = BuildReply("max_span: <= ? hard @flagged(\\\"950 cm typo\\\");", null);
        Equal(false, Passes("c10-f4-orca-unit-typo", flaggedUnknownWithoutOpenQ));

        string flaggedUnknownResolvedOnly = BuildReply("max_span: <= ? hard @flagged(\\\"950 cm typo\\\");", "q1: \\\"resolved\\\" @resolved;");
        Equal(false, Passes("c10-f4-orca-unit-typo", flaggedUnknownResolvedOnly));

        // 3. Unflagged '? hard @stated' (or '@unknown') even with open_questions MUST fail.
        string unflaggedUnknown = BuildReply("max_span: <= ? hard @stated;", "q1_span_unit: \\\"confirm 950 mm\\\" @open;");
        Equal(false, Passes("c10-f4-orca-unit-typo", unflaggedUnknown));

        // 4. Soft priority '? soft(0.7) @flagged' MUST fail.
        string softFlaggedUnknown = BuildReply("max_span: <= ? soft(0.7) @flagged(\\\"950 cm typo\\\");", "q1_span_unit: \\\"confirm 950 mm\\\" @open;");
        Equal(false, Passes("c10-f4-orca-unit-typo", softFlaggedUnknown));

        // 5. Unflagged '950 cm hard @stated' MUST fail.
        string unflagged950Cm = BuildReply("max_span: <= 950 cm hard @stated;", "q1_span_unit: \\\"confirm 950 mm\\\" @open;");
        Equal(false, Passes("c10-f4-orca-unit-typo", unflagged950Cm));

        // 6. On non-typo case c15-loop-goal (flaggedTypoMeters == null), '? hard @flagged' + open_questions MUST fail because 900 mm is unambiguous.
        string c15Unknown = "{\"kind\":\"requirement-decomp\",\"foilReq\":\"foilreq \\\"1.0\\\" {\\n  brief { discipline: wingfoil-freeride; skill: intermediate; }\\n  rider { mass: 85 kg @stated; }\\n  water { kind: salt @defaulted; temp: 15 C @defaulted; }\\n  envelope { max_span: <= ? hard @flagged(\\\"unsure\\\"); }\\n  open_questions { q1: \\\"confirm\\\" @open; }\\n}\\n\",\"summary\":\"Parsed goal.\",\"provenance\":[{\"fieldName\":\"rider.mass\",\"tag\":\"Stated\",\"valueDisplay\":\"85 kg\",\"reason\":\"User prompt\"}]}";
        Equal(false, Passes("c15-loop-goal", c15Unknown));
    }
}
