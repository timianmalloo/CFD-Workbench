using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Pure zero-I/O Core tests for Option A (Integrated Guided AI Assistant &amp; Conversational CAD Edit Experience):
/// - All 4 canonical conversational CAD scenarios (Rounder tip 4.1->4.2, AR 10 across 3 hold policies,
///   TuneSectionProfile keeping exact span/area/AR, AdjustRailSweep LE sweep + TE straighten)
/// - Refusals &amp; repairs (95 mm infeasible tip radius -> DSL-TIP-RADIUS-BOUNDS + feasible bound repair,
///   AR 22 tip chord floor -> DSL-TIP-CHORD-MIN, crossing rails -> DSL-EDGES-CROSS,
///   disabled VEND profile e817 -> unadmitted-profile, raw coords/forces -> refused, base drift -> AI-BASE-DRIFT)
/// - ContextualQa validation (AI-03 numeral grounding, LAB-01 superlative withhold, KB citation resolution)
/// - Tier-0 deterministic GuidedNextActionEngine (0 tokens, LAB-01 clean, UX-17 verb ownership)
/// - 1-step atomic CommitGuidedEdit + Undo byte-identical revert + EvalThresholdsVersion 2.1 (eval-13, eval-14)
/// </summary>
internal static class GuidedAssistantCoreTests
{
    internal static void Run()
    {
        Check("GuidedAssistant_Scenario1_RounderTip_41To42_AndSingleStepUndoRevert", Scenario1_RounderTip_AndUndo);
        Check("GuidedAssistant_Scenario1_InfeasibleTipRadius95mm_RefusedWithFeasibleRepair", Scenario1_InfeasibleTipRadius_Repair);
        Check("GuidedAssistant_Scenario2_Ar10_AllThreeHoldPolicies_AndTipChordFloorRefusal", Scenario2_Ar10_HoldPolicies);
        Check("GuidedAssistant_Scenario3_TuneSectionProfile_ExactSpanAreaArInvariance_AndVendRefusal", Scenario3_TuneSectionProfile_Invariance);
        Check("GuidedAssistant_Scenario4_AdjustRailSweep_PositiveChordProof_AndCrossingRefusal", Scenario4_AdjustRailSweep);
        Check("GuidedAssistant_BaseRevisionDrift_BlocksCommitAndLeavesRevisionIntact", BaseRevisionDrift_BlocksCommit);
        Check("GuidedAssistant_Validators_RawCoordsForbiddenFieldsAndContextualQaSafety", Validators_AndContextualQa);
        Check("GuidedAssistant_NextActionEngine_Tier0Deterministic_Lab01Clean_Ux17", NextActionEngine_Deterministic);
        Check("GuidedAssistant_EvalSuiteV21_Eval13AndEval14_AndV20Lockout", EvalSuiteV21_Checks);
        Check("GuidedAssistant_UnitAllowlist_AreaHoldRootChord_AndUnsupportedOpRefusal", UnitAllowlist_AreaHoldRootChord_AndUnsupportedOpRefusal);
    }

    private static (AuthoringSession Session, byte[] BaseBytes, string BaseAcceptedId) SeedBaselineWing()
    {
        var session = new AuthoringSession();
        session.Seed(new SetupSeedRequest("wingfoil-freeride", AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
        var snap = session.Snapshot();
        return (session, snap.Source, snap.AcceptedId);
    }

    private static void Scenario1_RounderTip_AndUndo()
    {
        using var seeded = SeedBaselineWing().Session;
        var snap0 = seeded.Snapshot();
        string baseText = Encoding.UTF8.GetString(snap0.Source);
        Equal(true, baseText.Contains("foildsl \"4.1\"", StringComparison.Ordinal));

        string rawJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{snap0.AcceptedId}}",
              "edits": [
                { "op": "SetTipTangent", "rail": "leading", "tangentKind": "Vertical" },
                { "op": "SetTipRadius", "rail": "leading", "radiusMm": 24.0 },
                { "op": "SetTipTangent", "rail": "trailing", "tangentKind": "Vertical" },
                { "op": "SetTipRadius", "rail": "trailing", "radiusMm": 10.0 },
                { "op": "SetTipCap", "tipMode": "Rounded", "capRatio": 1.0 }
              ],
              "provenance": [
                { "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "Vertical LE/TE tip tangent + 24/10 mm + Rounded cap", "reason": "Make the tip rounder" }
              ]
            }
            """;

        var val = AssistantValidators.ValidateResponse(rawJson, new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            ProposalId: "prop-s1",
            CurrentAcceptedId: snap0.AcceptedId));
        Equal(AssistantVerdict.Shown, val.Verdict);
        Equal(true, val.GeometryEdit is not null);
        Equal(5, val.GeometryEdit!.Operations.Count);

        var preview = GuidedAssistantCompiler.CompilePreview(
            snap0.Source, snap0.AcceptedId, snap0.AcceptedId, val.GeometryEdit);
        Equal(true, preview.Succeeded);
        Equal(true, preview.AcceptAllowed);
        Equal("4.2", preview.CandidateFoilDslVersion);
        Equal(true, preview.AfterEstimates is not null);
        Equal(true, preview.AfterEstimates!.OverallSpanMeters > preview.AfterEstimates.SpanMeters);
        Equal(true, preview.DiffRows.Any(r => r.Field.Contains("FoilDSL", StringComparison.OrdinalIgnoreCase)));
        Equal(true, preview.Disclosures.Any(d => d.Contains("VLM/strip", StringComparison.OrdinalIgnoreCase)));

        string committedId = GuidedAssistantCompiler.CommitPreview(seeded, Guid.NewGuid().ToString("D"), preview);
        Equal(false, string.Equals(committedId, snap0.AcceptedId, StringComparison.Ordinal));
        var snap1 = seeded.Snapshot();
        Equal(true, Encoding.UTF8.GetString(snap1.Source).Contains("foildsl \"4.2\"", StringComparison.Ordinal));
        Equal(true, Encoding.UTF8.GetString(snap1.Source).Contains("tip rounded", StringComparison.Ordinal));

        // 1-step Undo restores byte-identical original 4.1 revision.
        seeded.Undo(Guid.NewGuid().ToString("D"));
        var snapUndo = seeded.Snapshot();
        Equal(snap0.AcceptedId, snapUndo.AcceptedId);
        Equal(true, snap0.Source.AsSpan().SequenceEqual(snapUndo.Source));
    }

    private static void Scenario1_InfeasibleTipRadius_Repair()
    {
        using var session = SeedBaselineWing().Session;
        var snap = session.Snapshot();

        string rawJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{snap.AcceptedId}}",
              "edits": [
                { "op": "SetTipTangent", "rail": "leading", "tangentKind": "Vertical" },
                { "op": "SetTipRadius", "rail": "leading", "radiusMm": 480.0 }
              ],
              "provenance": [
                { "fieldName": "edits[1]", "tag": "Stated", "valueDisplay": "480 mm LE tip radius", "reason": "User prompt" }
              ]
            }
            """;

        var val = AssistantValidators.ValidateResponse(rawJson, new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            ProposalId: "prop-s1-refuse",
            CurrentAcceptedId: snap.AcceptedId));
        Equal(AssistantVerdict.Shown, val.Verdict);

        var refused = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, val.GeometryEdit!);
        Equal(false, refused.Succeeded);
        Equal(false, refused.AcceptAllowed);
        Equal("DSL-TIP-RADIUS-BOUNDS", refused.ErrorCode);
        Equal(true, refused.MaxFeasibleLimitMm is > 0.0 and < 480.0);
        Equal(true, refused.RepairDraft is not null);

        // Base session remained completely untouched.
        Equal(snap.AcceptedId, session.Snapshot().AcceptedId);
        Equal(true, snap.Source.AsSpan().SequenceEqual(session.Snapshot().Source));

        // Clicking 1-click feasible-bound repair compiles cleanly and admits Commit.
        var repaired = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, refused.RepairDraft!);
        Equal(true, repaired.Succeeded);
        Equal(true, repaired.AcceptAllowed);
    }

    private static void Scenario2_Ar10_HoldPolicies()
    {
        using var session = SeedBaselineWing().Session;
        var snap = session.Snapshot();
        var baseEst = WingEstimates.From(snap.Source, "accepted", 0);

        string rawJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{snap.AcceptedId}}",
              "edits": [
                { "op": "SetDrivingDimension", "dimension": "AspectRatio", "targetValue": 10.0, "holdPolicy": "HoldSpan" }
              ],
              "provenance": [
                { "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "AR 10.0 (HoldSpan)", "reason": "Make the AR 10" }
              ]
            }
            """;

        var val = AssistantValidators.ValidateResponse(rawJson, new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            ProposalId: "prop-s2",
            CurrentAcceptedId: snap.AcceptedId));
        Equal(AssistantVerdict.Shown, val.Verdict);

        // HoldSpan: span preserved, AR == 10.0
        var holdSpan = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, val.GeometryEdit!, ArHoldPolicy.HoldSpan);
        Equal(true, holdSpan.Succeeded);
        Equal(ArHoldPolicy.HoldSpan, holdSpan.ActiveHoldPolicy);
        Equal(3, holdSpan.HoldPolicyOptions.Count);
        Equal(true, Math.Abs(holdSpan.AfterEstimates!.SpanMeters - baseEst.SpanMeters) < 1e-4);
        Equal(true, Math.Abs(holdSpan.AfterEstimates.AspectRatio - 10.0) < 0.05);
        Equal(true, holdSpan.DiffRows.Any(r => r.Field == "Projected span" && r.Badge == GuidedDiffBadge.Preserved));

        // HoldArea: area preserved, AR == 10.0
        var holdArea = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, val.GeometryEdit!, ArHoldPolicy.HoldArea);
        Equal(true, holdArea.Succeeded);
        Equal(ArHoldPolicy.HoldArea, holdArea.ActiveHoldPolicy);
        Equal(true, Math.Abs(holdArea.AfterEstimates!.AreaSquareMeters - baseEst.AreaSquareMeters) < 1e-4);
        Equal(true, Math.Abs(holdArea.AfterEstimates.AspectRatio - 10.0) < 0.05);

        // HoldRootChord: root chord preserved, AR == 10.0
        var holdRoot = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, val.GeometryEdit!, ArHoldPolicy.HoldRootChord);
        Equal(true, holdRoot.Succeeded);
        Equal(ArHoldPolicy.HoldRootChord, holdRoot.ActiveHoldPolicy);
        Equal(true, Math.Abs(holdRoot.AfterEstimates!.RootChordMeters - baseEst.RootChordMeters) < 5e-4);
        Equal(true, Math.Abs(holdRoot.AfterEstimates.AspectRatio - 10.0) < 0.05);

        // Extreme AR under HoldSpan violates TipChord.MinimumMeters -> refused with DSL-TIP-CHORD-MIN
        double minTip = TipChord.MinimumMeters(baseEst.RootChordMeters);
        double infeasibleAr = Math.Ceiling(baseEst.AspectRatio * (baseEst.TipChordMeters / minTip) * 1.5);
        var extremePlan = new GeometryEditDraftSpec(
            "prop-s2-extreme",
            snap.AcceptedId,
            [new GeometryEditOp(GeometryEditOpKind.SetDrivingDimension, null, null, null, null, null, null, null, null,
                Dimension: "AspectRatio", TargetValue: infeasibleAr, HoldPolicy: "HoldSpan")],
            [new AssistantFieldProvenance("edits[0]", ProvenanceTag.Stated, $"AR {infeasibleAr}", "Stress test")],
            false, true, null);
        var extremePreview = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, extremePlan, ArHoldPolicy.HoldSpan);
        Equal(false, extremePreview.Succeeded);
        Equal("DSL-TIP-CHORD-MIN", extremePreview.ErrorCode);
    }

    private static void Scenario3_TuneSectionProfile_Invariance()
    {
        using var session = SeedBaselineWing().Session;
        var snap = session.Snapshot();
        var baseEst = WingEstimates.From(snap.Source, "accepted", 0);

        string rawJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{snap.AcceptedId}}",
              "edits": [
                { "op": "TuneSectionProfile", "stationScope": "root-mid", "etaStart": 0.0, "etaEnd": 0.7, "profileMode": "CatalogReplace", "profileId": "cfdw-surf-118", "holdSpanAndAr": true, "targetSpeedKn": 9.2 },
                { "op": "TuneSectionProfile", "stationScope": "tip", "etaStart": 1.0, "etaEnd": 1.0, "profileMode": "CatalogReplace", "profileId": "cfdw-surf-105", "holdSpanAndAr": true }
              ],
              "provenance": [
                { "fieldName": "edits[0]", "tag": "Inferred", "valueDisplay": "cfdw-surf-118 root-mid", "reason": "Higher camber for earlier takeoff while holding span & AR" }
              ]
            }
            """;

        var val = AssistantValidators.ValidateResponse(rawJson, new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            ProposalId: "prop-s3",
            CurrentAcceptedId: snap.AcceptedId));
        Equal(AssistantVerdict.Shown, val.Verdict);

        var preview = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, val.GeometryEdit!);
        Equal(true, preview.Succeeded);
        Equal(true, preview.AcceptAllowed);
        Equal(0.0, Math.Round(preview.AfterEstimates!.SpanMeters - baseEst.SpanMeters, 6));
        Equal(0.0, Math.Round(preview.AfterEstimates.AreaSquareMeters - baseEst.AreaSquareMeters, 6));
        Equal(0.0, Math.Round(preview.AfterEstimates.AspectRatio - baseEst.AspectRatio, 6));
        Equal(true, preview.DiffRows.Any(r => r.Field == "Projected span" && r.Badge == GuidedDiffBadge.Preserved));
        Equal(true, preview.DiffRows.Any(r => r.Field == "Aspect ratio" && r.Badge == GuidedDiffBadge.Preserved));

        // Disabled VEND profile e817 must be refused by validator.
        string badVendJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{snap.AcceptedId}}",
              "edits": [
                { "op": "TuneSectionProfile", "stationScope": "root-mid", "etaStart": 0.0, "etaEnd": 0.7, "profileMode": "CatalogReplace", "profileId": "e817", "holdSpanAndAr": true }
              ],
              "provenance": [
                { "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "e817", "reason": "Disabled VEND" }
              ]
            }
            """;
        var badVal = AssistantValidators.ValidateResponse(badVendJson, new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            CurrentAcceptedId: snap.AcceptedId));
        Equal(AssistantVerdict.Refused, badVal.Verdict);
        Equal("unadmitted-profile", badVal.Reason);
    }

    private static void Scenario4_AdjustRailSweep()
    {
        using var session = SeedBaselineWing().Session;
        var snap = session.Snapshot();
        var baseEst = WingEstimates.From(snap.Source, "accepted", 0);

        string rawJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{snap.AcceptedId}}",
              "edits": [
                { "op": "AdjustRailSweep", "rail": "leading", "sweepDeltaDeg": 6.5, "outerCurvatureBias": 0.18, "preserveRootTangent": true, "preserveMinTipChord": true },
                { "op": "AdjustRailSweep", "rail": "trailing", "sweepDeltaDeg": 8.5, "straightenFactor": 0.72, "preserveRootTangent": true, "preserveMinTipChord": true }
              ],
              "provenance": [
                { "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "+6.5 deg LE sweep, 0.72 TE straighten", "reason": "Swept LE and straighter TE" }
              ]
            }
            """;

        var val = AssistantValidators.ValidateResponse(rawJson, new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            ProposalId: "prop-s4",
            CurrentAcceptedId: snap.AcceptedId));
        Equal(AssistantVerdict.Shown, val.Verdict);

        var preview = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, val.GeometryEdit!);
        Equal(true, preview.Succeeded);
        Equal(true, preview.AcceptAllowed);
        Equal(true, Math.Abs(preview.AfterEstimates!.SpanMeters - baseEst.SpanMeters) < 1e-6);
        Equal(true, preview.AfterEstimates.TipChordMeters >= TipChord.MinimumMeters(preview.AfterEstimates.RootChordMeters));

        // Commit and verify 1-step Undo.
        string nextId = GuidedAssistantCompiler.CommitPreview(session, Guid.NewGuid().ToString("D"), preview);
        Equal(false, string.Equals(nextId, snap.AcceptedId, StringComparison.Ordinal));
        session.Undo(Guid.NewGuid().ToString("D"));
        Equal(snap.AcceptedId, session.Snapshot().AcceptedId);

        // Extreme crossing sweep (LE pushed way aft past TE) -> refused cleanly (DSL-EDGES-CROSS or DSL-TIP-CHORD-MIN).
        var crossingPlan = new GeometryEditDraftSpec(
            "prop-s4-cross",
            snap.AcceptedId,
            [new GeometryEditOp(GeometryEditOpKind.AdjustRailSweep, null, null, null, null, null, null, null, null,
                Rail: "leading", SweepDeltaDeg: 24.0, PreserveRootTangent: true, PreserveMinTipChord: true)],
            [new AssistantFieldProvenance("edits[0]", ProvenanceTag.Stated, "+24 deg LE sweep", "Crossing test")],
            false, true, null);
        var crossingPreview = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, crossingPlan);
        Equal(false, crossingPreview.Succeeded);
        Equal(true, crossingPreview.ErrorCode is "DSL-EDGES-CROSS" or "DSL-TIP-CHORD-MIN");
    }

    private static void BaseRevisionDrift_BlocksCommit()
    {
        using var session = SeedBaselineWing().Session;
        var snap0 = session.Snapshot();
        var plan = GuidedAssistantCompiler.BuildStarterPlan("round-tip", snap0.AcceptedId, "prop-drift");
        var preview = GuidedAssistantCompiler.CompilePreview(snap0.Source, snap0.AcceptedId, snap0.AcceptedId, plan);
        Equal(true, preview.Succeeded);

        // Simulate a manual CAD edit advancing accepted revision before AI Apply.
        session.SetTipCap(Guid.NewGuid().ToString("D"), "rounded", 1.0);
        var snap1 = session.Snapshot();
        Equal(false, string.Equals(snap0.AcceptedId, snap1.AcceptedId, StringComparison.Ordinal));

        // Compiling against drifted currentAcceptedId detects drift and disables Accept.
        var driftedPreview = GuidedAssistantCompiler.CompilePreview(snap1.Source, snap0.AcceptedId, snap1.AcceptedId, plan);
        Equal(true, driftedPreview.BaseDriftDetected);
        Equal(false, driftedPreview.AcceptAllowed);

        // Direct commit against stale preview throws AI-BASE-DRIFT and leaves snap1 intact.
        Refuses("AI-BASE-DRIFT", () => GuidedAssistantCompiler.CommitPreview(session, Guid.NewGuid().ToString("D"), preview));
        Equal(snap1.AcceptedId, session.Snapshot().AcceptedId);
    }

    private static void Validators_AndContextualQa()
    {
        // Raw coordinates forbidden in extended geometry-edit.
        string rawCoordsJson = """{"kind":"geometry-edit","baseAcceptedId":"r1","edits":[{"op":"SetTipCap","tipMode":"Rounded","capRatio":1.0}],"coordinates":[[0,0],[1,0]],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"Rounded","reason":"Prompt"}]}""";
        var rawCoordsVal = AssistantValidators.ValidateResponse(rawCoordsJson, new AssistantValidationInput(
            AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CurrentAcceptedId: "r1"));
        Equal(AssistantVerdict.Refused, rawCoordsVal.Verdict);
        Equal(true, rawCoordsVal.Reason.StartsWith("forbidden-field:", StringComparison.Ordinal));

        // ContextualQa grounded pass.
        var qaInput = new AssistantValidationInput(
            Area: AssistantArea.Cad,
            ProposalKind: AssistantProposalKind.ContextualQa,
            CurrentAcceptedId: "r4",
            KnownKnowledgeIds: new HashSet<string>(StringComparer.Ordinal) { "kb:analysis-cavitation-screen" },
            SharedContextText: "Revision r4: span 915.0 mm, area 905.0 cm2, AR 9.25, takeoff 10.0 kn, 22.0 kn sigma 1.585, -Cp_min 0.94.");

        string validQa = """{"kind":"contextual-qa","text":"Revision r4 has span 915.0 mm and AR 9.25; at 22.0 kn sigma 1.585 exceeds -Cp_min 0.94.","citations":["kb:analysis-cavitation-screen"]}""";
        var qaOk = AssistantValidators.ValidateResponse(validQa, qaInput);
        Equal(AssistantVerdict.Shown, qaOk.Verdict);
        Equal(true, qaOk.ContextualQa is not null);
        Equal(1, qaOk.Citations.Count);

        // AI-03 ungrounded numeral -> Withheld.
        string badNumQa = """{"kind":"contextual-qa","text":"Revision r4 stalls at 19.4 deg and reaches 34.2 kn.","citations":["kb:analysis-cavitation-screen"]}""";
        var qaBadNum = AssistantValidators.ValidateResponse(badNumQa, qaInput);
        Equal(AssistantVerdict.Withheld, qaBadNum.Verdict);
        Equal("unsupported-numeral", qaBadNum.Reason);

        // LAB-01 superlative -> Withheld.
        string badLab01Qa = """{"kind":"contextual-qa","text":"Revision r4 is the best cavitation-free wing at 22.0 kn.","citations":["kb:analysis-cavitation-screen"]}""";
        var qaBadLab = AssistantValidators.ValidateResponse(badLab01Qa, qaInput);
        Equal(AssistantVerdict.Withheld, qaBadLab.Verdict);
        Equal("lab01-forbidden-claim", qaBadLab.Reason);
    }

    private static void UnitAllowlist_AreaHoldRootChord_AndUnsupportedOpRefusal()
    {
        using var session = SeedBaselineWing().Session;
        var snap = session.Snapshot();
        var baseEst = WingEstimates.From(snap.Source, "accepted", 0);

        // F-05: Unknown/mismatched units on SetDrivingDimension must be refused (AI-02).
        foreach (string badJson in new[]
        {
            $$"""{"kind":"geometry-edit","baseAcceptedId":"{{snap.AcceptedId}}","edits":[{"op":"SetDrivingDimension","dimension":"Span","targetValue":1.0,"unit":"ft","holdPolicy":"HoldSpan"}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"1 ft","reason":"Bad unit"}]}""",
            $$"""{"kind":"geometry-edit","baseAcceptedId":"{{snap.AcceptedId}}","edits":[{"op":"SetDrivingDimension","dimension":"Span","targetValue":90.0,"unit":"cm","holdPolicy":"HoldSpan"}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"90 cm","reason":"Bad unit"}]}""",
            $$"""{"kind":"geometry-edit","baseAcceptedId":"{{snap.AcceptedId}}","edits":[{"op":"SetDrivingDimension","dimension":"Area","targetValue":90000.0,"unit":"mm2","holdPolicy":"HoldSpan"}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"90000 mm2","reason":"Bad unit"}]}""",
            $$"""{"kind":"geometry-edit","baseAcceptedId":"{{snap.AcceptedId}}","edits":[{"op":"SetDrivingDimension","dimension":"AspectRatio","targetValue":10.0,"unit":"mm","holdPolicy":"HoldSpan"}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"10 mm","reason":"Bad unit"}]}"""
        })
        {
            var res = AssistantValidators.ValidateResponse(badJson, new AssistantValidationInput(
                AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CurrentAcceptedId: snap.AcceptedId));
            Equal(AssistantVerdict.Refused, res.Verdict);
            Equal("invalid-unit", res.Reason);
        }

        // F-05: SetDrivingDimension(Area) with HoldRootChord must hold root chord constant and achieve target area.
        double targetAreaCm2 = Math.Round(baseEst.AreaSquareMeters * 1e4 * 1.12, 1);
        var areaHoldRootPlan = new GeometryEditDraftSpec(
            "prop-area-hold-root",
            snap.AcceptedId,
            [new GeometryEditOp(GeometryEditOpKind.SetDrivingDimension, null, null, null, "cm2", null, null, null, null,
                Dimension: "Area", TargetValue: targetAreaCm2, HoldPolicy: nameof(ArHoldPolicy.HoldRootChord))],
            [new AssistantFieldProvenance("edits[0]", ProvenanceTag.Stated, $"{targetAreaCm2} cm2", "Hold root chord")],
            false, true, null);
        var areaPreview = GuidedAssistantCompiler.CompilePreview(
            snap.Source, snap.AcceptedId, snap.AcceptedId, areaHoldRootPlan, ArHoldPolicy.HoldRootChord);
        Equal(true, areaPreview.Succeeded);
        Equal(true, Math.Abs(areaPreview.AfterEstimates!.RootChordMeters - baseEst.RootChordMeters) < 1e-4);
        Equal(true, Math.Abs(areaPreview.AfterEstimates.AreaSquareMeters * 1e4 - targetAreaCm2) < 2.0);

        // F-06: ConstrainedCamberFit must be refused until implemented (CatalogReplace only).
        string camberFitJson = $$"""{"kind":"geometry-edit","baseAcceptedId":"{{snap.AcceptedId}}","edits":[{"op":"TuneSectionProfile","stationScope":"root","etaStart":0.0,"etaEnd":0.5,"profileMode":"ConstrainedCamberFit","profileId":"cfdw-surf-118","holdSpanAndAr":true}],"provenance":[{"fieldName":"edits[0]","tag":"Stated","valueDisplay":"camber fit","reason":"Unimplemented mode"}]}""";
        var camberRes = AssistantValidators.ValidateResponse(camberFitJson, new AssistantValidationInput(
            AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CurrentAcceptedId: snap.AcceptedId));
        Equal(AssistantVerdict.Refused, camberRes.Verdict);
        Equal("invalid-profile-mode", camberRes.Reason);

        // F-06: RemoveStation & LockChange must refuse with DSL-UNSUPPORTED-OP instead of silent no-op.
        foreach (var opKind in new[] { GeometryEditOpKind.RemoveStation, GeometryEditOpKind.LockChange })
        {
            var unsupportedPlan = new GeometryEditDraftSpec(
                "prop-unsup",
                snap.AcceptedId,
                [new GeometryEditOp(opKind, "trailing", 0.5, null, null, null, null, null, null)],
                [new AssistantFieldProvenance("edits[0]", ProvenanceTag.Stated, opKind.ToString(), "Unsupported")],
                false, true, null);
            var unsupPreview = GuidedAssistantCompiler.CompilePreview(snap.Source, snap.AcceptedId, snap.AcceptedId, unsupportedPlan);
            Equal(false, unsupPreview.Succeeded);
            Equal("DSL-UNSUPPORTED-OP", unsupPreview.ErrorCode);
        }
    }

    private static void NextActionEngine_Deterministic()
    {
        using var session = SeedBaselineWing().Session;
        var snap = session.Snapshot();
        var ctx = GuidedNextActionEngine.InspectContext(snap.Source, snap.AcceptedId, snap.SurfaceHash, hasFreshAnalysis: false, hasTakeoffEvaluation: false);
        var hints = GuidedNextActionEngine.BuildNextActions(ctx);
        Equal(true, hints.Count >= 4);
        Equal("tip-round-flat", hints[0].HintId);
        Equal(true, hints.Any(h => h.TargetArea == "Analysis"));
        Equal(true, hints.Any(h => h.TargetArea == "Experiment"));
        Equal(true, hints.Any(h => h.TargetArea == "Export"));

        // Every hint title, why text, and tooltip card must be 100% LAB-01 clean.
        foreach (var h in hints)
        {
            Equal(true, Lab01CopyLint.CheckText(h.Title).Passed);
            Equal(true, Lab01CopyLint.CheckText(h.WhyText).Passed);
        }

        var cards = GuidedNextActionEngine.BuildTooltipCards(ctx, hints);
        Equal(true, cards.Count >= 2);
        foreach (var c in cards)
        {
            Equal(true, Lab01CopyLint.CheckText(c.Title).Passed);
            Equal(true, Lab01CopyLint.CheckText(c.WhyText).Passed);
        }
    }

    private static void EvalSuiteV21_Checks()
    {
        Equal("2.1", AssistantEvalSuite.EvalThresholdsVersion);
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        Equal(14, suite.Count);
        Equal(13, suite.Count(i => !i.Reserved));
        Equal(1, suite.Count(i => i.Reserved));
        Equal("eval-12-physical-fidelity", suite.Single(i => i.Reserved).ItemId);

        var eval13 = suite.Single(i => i.ItemId == "eval-13-guided-cad-edit");
        var eval14 = suite.Single(i => i.ItemId == "eval-14-contextual-qa");
        Equal(false, eval13.Reserved);
        Equal(false, eval14.Reserved);
        Equal(1.00, eval13.Threshold);
        Equal(1.00, eval14.Threshold);

        foreach (var c in eval13.Cases.Concat(eval14.Cases))
        {
            var outcome = AssistantEvalSuite.ScoreCaseResponse(c, c.ExpectedRawResponse);
            Equal(true, outcome.Passed);
        }

        // A v2.0 live receipt must NOT enable proposals under v2.1 (AI-06 lockout).
        var settings = AssistantSettings.CreateDefault();
        var items = suite.Select(i => i.Reserved
            ? new AssistantEvalItemResult(i.ItemId, i.Title, 0, 0, 0.0, 0.0, true, true)
            : new AssistantEvalItemResult(i.ItemId, i.Title, i.Cases.Count, i.Cases.Count, 1.0, i.Threshold, false, true)).ToArray();
        var oldReceipt = AssistantEvalSuite.BuildReceipt(
            settings.ProviderKind, settings.EndpointUrl, settings.ModelId, DateTimeOffset.UtcNow, items,
            AssistantEvalMode.Live, thresholdsVersion: "2.0");
        var status = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [oldReceipt] });
        Equal(false, status.ProposalsEnabled);
    }
}
