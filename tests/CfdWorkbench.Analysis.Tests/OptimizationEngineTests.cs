using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Area 4 Optimization Engine &amp; Service tests (T-OPT-02, T-OPT-03, T-OPT-05, T-OPT-06 in docs/design/local-optimization.md §5):
/// exact Spec A5.9 single-point &amp; frozen-thickness refusals, Drela optimize.undersampled advisory,
/// deterministic seeded VLM+strip &amp; Estimator runs, Garg (2017) A_cav alongside -Cp_min, infeasibility never scored 0,
/// and mid-run Cancel preserving completed evaluations &amp; Pareto candidates.
/// </summary>
internal static class OptimizationEngineTests
{
    internal static void Run()
    {
        Check("OptimizationValidator_SinglePointRefused_ExactSpecA59String", T_Opt02_SinglePointAndDrela);
        Check("OptimizationValidator_UnfrozenThicknessWithoutProxyRefused_ExactSpecA59String", T_Opt03_FrozenThickness);
        Check("OptimizationEngine_DeterministicSeededVlmAndAcav_ProducesParetoCandidates", T_Opt05_DeterministicVlmAndAcav);
        Check("OptimizationEngine_InfeasibleTipFloor_NeverScoredZero", T_Opt05_InfeasibleNeverZero);
        Check("OptimizationService_CancelMidRun_PreservesPartialEvaluationsAndCandidates", T_Opt06_CancelPreservesPartial);
        Check("OptimizationEngine_NoSectionDrag_PointRefusedNotRankedOnInducedDrag", T_Fr088_NoSectionDrag);
        Check("OptimizationEngine_StartingWingFailsALimit_SearchStopsAtIt", T_Fr088_StartingWingFails);
        Check("OptimizationValidator_StallMargin_RefusedNotIgnored", T_Fr088_StallMargin);
        Check("OptimizationEngine_AngleLimit_IsStudioSolvePlanMax", T_OneAngleLimit);
        Check("OptimizationValidator_BendingLimit_OnByDefault", T_BendingOnByDefault);
        Check("OptimizationService_Estimator_BendingNotJudged_StatedInSetupAndResult_StatedLimitRefused", T_EstimatorBendingNotJudged);
        Check("OptimizationEngine_DefaultNewWing_RanksAtDefaultPoints_SectionDragOnEveryStrip", T_DefaultNewWingRanks);
        Check("OptimizationValidator_Estimator_FreeThickness_UnjudgedBendingStated_StatedLimitRefused", T_EstimatorFreeThickness);
        Check("OptimizationEngine_StallMargin_BindsOnSourcedClMax", T_Fr092_StallMarginBinds);
        Check("OptimizationEngine_StallMargin_UnsourcedReynolds_RefusedByName", T_Fr092_UnsourcedReynolds);
        Check("OptimizationEngine_FreeThickness_SofterCandidateNotReturned", T_Fr204_SofterNotReturned);
        Check("OptimizationEngine_FreeThickness_SizingRefused_DesignOrRunNotReturned", T_Fr204_SizingRefused);
        Check("OptimizationEngine_TwistOnly_NothingSized_ResultsUnchanged", T_Fr204_TwistOnlyUnchanged);
        Check("OptimizationEngine_LeadingOrTrailingAlone_SofterDesignRefused", T_Fr204_PlanFormGated);
        Check("OptimizationEngine_TwistOrDihedralAlone_DeflectionBitEqual_NothingSized", T_Fr204_TwistDihedralNotGated);
        Check("OptimizationCopy_StiffnessScreen_WordsInBasisNoteAndEnvelopes", T_Fr204_Words);
        Check("OptimizationProjection_StiffnessScreen_StoredEvidence", T_Fr204_StoredEvidence);
        Check("OptimizationService_StiffnessRefusals_ExactCount", T_Fr204_ExactCount);
        Check("StiffnessScreen_Read_EveryRowInOrder_StoredApartFromInferred", T_Fr204_Reading);
        Check("OptimizationEngine_StatedLimit_SofterThanTheStart_ReturnsWhatTheFloorRefuses", T_Fr204_LimitSofter);
        Check("OptimizationEngine_StatedLimit_StifferThanTheStart_RefusesTheDesignAndTheRun", T_Fr204_LimitStiffer);
        Check("OptimizationValidator_StatedLimit_RangeAndNotSizedRefusedInWords", T_Fr204_LimitRefusals);
        Check("OptimizationEngine_StatedLimit_IsTheGoalSeekersValue", T_Fr204_OneValue);
        Check("StiffnessScreen_BasisOne_PinsEveryInputOfTheSizing", T_Fr204_BasisPinned);
        Check("OptimizationEngine_StoredRule_MissingOrOfAnotherLaminate_RunRefusedByName", T_Fr204_RuleRequired);
        Check("OptimizationCopy_StatedLimit_WordsWithTheStartRoundedUp", T_Fr204_LimitWords);
        Check("OptimizationCopy_StoredEstimatorRecord_NotJudgedFollowsTheEvidence", T_Fr204_StoredNotJudged);
        Check("OptimizationValidator_StartingWingNotSized_RefusedBeforeQueue", T_Fr204_StartNotSizedPreview);
        Check("OptimizationEngine_FreeThicknessBesideDefaults_SofterCandidateNotReturned", T_Fr204_BesideDefaults);
        Check("OptimizationEngine_FreeThickness_NoSofterDesignAdmitted", T_Fr204_NoSofterAdmitted);
        Check("OptimizationEngine_FreeThickness_SizedByTheLargestPointLoad", T_Fr204_LargestLoad);
        Check("OptimizationEngine_FreeThickness_StartingWingSizedOncePerRun", T_Fr204_SizedOnce);
        Check("OptimizationEngine_FreeThickness_DeflectionNotANumber_Refused", T_Fr204_NotANumber);
        Check("OptimizationProjection_ParetoBasis_BothTiers_SaysStructureNotAssessed", T_BasisSaysStructureNotAssessed);
        Check("OptimizationEngine_DefaultRun_FrozenThickness_SofterCandidateNotReturned", T_Fr204_DefaultRunSofterNotReturned);
    }

    /// <summary>FR-204, Ruling 405 D4. A default run frees twist and the trailing edge: a shorter chord is a smaller section, so the
    /// wing bends more although thickness is frozen. No returned design may be softer than the starting wing. The fixture is the one
    /// whose default Estimator run returned such a wing (docs/proof/optimizer-frozen-stiffness).</summary>
    private static void T_Fr204_DefaultRunSofterNotReturned()
    {
        using var session = new AuthoringSession();
        byte[] tapered = File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "proof", "fr077-speed-range", "tapered.foil"));
        session.Open(FoilSource.MaterializeIds(FoilSource.Parse(tapered)), Guid.NewGuid().ToString("D"), false);
        var method = new ProductWingMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var preview = OptimizationValidator.BuildPreview(session, method, new OptimizationDraftRequest("default", SweepRecords.TierEstimator,
            water, pts, OptimizationValidator.BuildDefaultObjectives(pts), OptimizationValidator.BuildDefaultConstraints(),
            OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source), "nominal", 12, 600.0, 42));
        Require(preview.CanQueue && preview.Definition is not null, $"preview refused: {preview.RefusalMessage}");
        var definition = preview.Definition!;
        byte[] baseline = session.Snapshot().Source;
        double limit = TipDeflectionPercent(baseline, definition);

        var result = new OptimizationEngine(method).Run(baseline, definition);
        double[] returned = result.Candidates.Select(c => TipDeflectionPercent(OptimizationRecords.DecodeChunks(c.FoilDslBase64Chunks), definition)).ToArray();
        Require(returned.Length > 0, $"the starting wing at least is returned: {result.TerminationReason}");
        Require(returned.All(d => d <= limit * (1 + 1e-9)),
            $"a default run returns a softer wing: tip deflection {string.Join(", ", returned.Select(d => d.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture)))} % of semispan against the starting wing's {limit.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture)} %");
    }

    /// <summary>Ruling 408 (T-14): the basis note that stands under the Pareto plot says, in both tiers, that structure is not assessed.</summary>
    private static void T_BasisSaysStructureNotAssessed()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        foreach (var tier in new[] { SweepRecords.TierVlmStrip, SweepRecords.TierEstimator })
        {
            var preview = OptimizationValidator.BuildPreview(session, method,
                Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with { Tier = tier });
            var queued = new OptimizationService(session, method).Queue(preview, "T-14 " + tier);
            string basis = OptimizationProjection.BuildPareto(queued).BasisNote;
            Require(basis.EndsWith(" Structure: not assessed.", StringComparison.Ordinal), $"the {tier} basis note says structure is not assessed: '{basis}'");
        }
    }

    /// <summary>Ruling 333 change 5: one angle limit. The optimizer finds the angle inside StudioSolvePlan's -4 to 10 degrees, as /solve
    /// does; it searched to 14. The Estimator is linear in load, so two points give the load that needs exactly 9 and 12 degrees.</summary>
    private static void T_OneAngleLimit()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        OptimizationPointEvaluation At(double loadN)
        {
            var heavy = pts[0] with { RequiredLoadN = loadN };
            OptimizationOperatingPoint[] points = [heavy, pts[1]];
            var request = new OptimizationDraftRequest("angle", SweepRecords.TierEstimator, water, points,
                OptimizationValidator.BuildDefaultObjectives(points), OptimizationValidator.BuildDefaultConstraints(),
                Request(water, points, [], session).Variables, "nominal", 6, 60.0, 3);
            var preview = OptimizationValidator.BuildPreview(session, method, request);
            Require(preview.CanQueue, $"preview refused: {preview.RefusalMessage}");
            var (eval, _) = new OptimizationEngine(method).EvaluateVector(0, session.Snapshot().Source, preview.Definition!,
                preview.Definition!.Variables.Select(v => v.BaselineValue).ToArray(), null, null, null);
            return eval.PointMetrics.Single(p => p.PointId == heavy.Id);
        }
        var light = At(400);
        var medium = At(800);
        Require(light.SolvedAlphaDeg is { } a1 && medium.SolvedAlphaDeg is { } a2 && a2 > a1, "two loads inside the limit are solved");
        double LoadFor(double alpha) => 400 + (800 - 400) * (alpha - light.SolvedAlphaDeg!.Value) / (medium.SolvedAlphaDeg!.Value - light.SolvedAlphaDeg!.Value);
        var inside = At(LoadFor(9));
        Require(inside.Feasible && Math.Abs(inside.SolvedAlphaDeg!.Value - 9) < 0.2, $"9 degrees is inside: {inside.SolvedAlphaDeg} {inside.RefusalCode}");
        var past = At(LoadFor(12));
        Require(!past.Feasible, $"a load that needs 12 degrees is refused, as /solve refuses it: solved at {past.SolvedAlphaDeg}");
        Require(past.RefusalCode == "ANA-FIND-NO-SIGN-CHANGE", $"by name: {past.RefusalCode}");
        Require(Studio.StudioSolvePlan.MaxHoldAlphaDeg == 10 && Studio.StudioSolvePlan.MinHoldAlphaDeg == -4, "the shared limit is -4 to 10 degrees");
    }

    /// <summary>Proposal step 0: the structural limit (root bending no higher than the starting wing's) is on unless turned off.</summary>
    private static void T_BendingOnByDefault()
    {
        var rows = OptimizationValidator.BuildDefaultConstraints();
        Require(rows.Any(r => r.Kind == OptimizationRecords.ConstraintRootBendingMoment && r.Limit == 1.0), "the bending limit is in the default constraints");
        Require(!OptimizationValidator.BuildDefaultConstraints(includeRootBendingProxy: false).Any(r => OptimizationRecords.IsStructuralProxy(r.Kind)), "and can be turned off");
    }

    /// <summary>Ruling 334 T3-4. The Estimator has no strips, so it judges no bending limit. With the default limit on, an Estimator run goes
    /// ahead and its setup and result say the limit was not judged; no result reads "feasible" without that. A limit the designer stated
    /// refuses the Estimator run by name, in the setup and in the engine (a definition read from a file), and still runs in VLM + strip.</summary>
    private static void T_EstimatorBendingNotJudged()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        OptimizationDraftRequest Estimator(IReadOnlyList<OptimizationConstraintRow> rows) =>
            Request(water, pts, rows, session) with { Tier = SweepRecords.TierEstimator, MaxEvaluations = 5 };
        string statement = OptimizationCopy.BendingNotJudgedStatement;

        var setup = OptimizationValidator.BuildPreview(session, method, Estimator(OptimizationValidator.BuildDefaultConstraints()));
        Require(setup.CanQueue, $"the default bending limit lets an Estimator run go ahead: {setup.RefusalCode}");
        Require(setup.TierEnvelopeNote.Contains(statement, StringComparison.Ordinal), $"and its setup says the limit is not judged: '{setup.TierEnvelopeNote}'");
        var off = OptimizationValidator.BuildPreview(session, method, Estimator(OptimizationValidator.BuildDefaultConstraints(includeRootBendingProxy: false)));
        Require(off.CanQueue && !off.TierEnvelopeNote.Contains(statement, StringComparison.Ordinal), "with the limit off there is nothing to state");
        var vlm = VlmPreview(session, method, water, pts, OptimizationValidator.BuildDefaultConstraints(rootBendingStated: true));
        Require(!vlm.TierEnvelopeNote.Contains(statement, StringComparison.Ordinal), "VLM + strip judges the limit, so it states nothing");

        var stated = OptimizationValidator.BuildPreview(session, method, Estimator(OptimizationValidator.BuildDefaultConstraints(rootBendingStated: true)));
        Require(!stated.CanQueue && stated.RefusalCode == OptimizationValidator.StructuralUnmodelledCode, $"a stated limit refuses the Estimator run by name: {stated.RefusalCode}");
        Require(stated.RefusalMessage == OptimizationCopy.BendingNeedsStripsRefusal, "in words");
        var changedDefault = OptimizationValidator.BuildDefaultConstraints().Select(r => OptimizationValidator.IsBendingRow(r) ? r with { Limit = 0.9 } : r).ToArray();
        Require(OptimizationValidator.BuildPreview(session, method, Estimator(changedDefault)).RefusalCode == OptimizationValidator.StructuralUnmodelledCode,
            "a default row whose limit the designer changed is a stated limit");
        var (engineEval, _) = new OptimizationEngine(method).EvaluateVector(0, session.Snapshot().Source,
            vlm.Definition! with { Tier = SweepRecords.TierEstimator }, vlm.Definition!.Variables.Select(v => v.BaselineValue).ToArray(), null, null, null);
        Require(!engineEval.Feasible && engineEval.RefusalCode == OptimizationValidator.StructuralUnmodelledCode, $"the engine refuses it too: {engineEval.RefusalCode}");

        var svc = new OptimizationService(session, method);
        var queued = svc.Queue(setup, "T3-4");
        var messages = new List<string>();
        var outcome = svc.RunAsync(queued.Id, CancellationToken.None, new SyncProgress<OptimizationProgress>(p => messages.Add(p.Message))).GetAwaiter().GetResult();
        Require(outcome.FeasibleCount > 0 && outcome.CandidateCount > 0, $"the Estimator run has feasible designs to state it on: {outcome.FeasibleCount} feasible, {outcome.CandidateCount} candidates");
        Require(outcome.NotJudgedStatement == statement, "the result says the limit was not judged");
        Require(messages.Count > 0 && messages.All(m => m.Contains(statement, StringComparison.Ordinal)), $"every progress line carries the statement: {messages.FirstOrDefault(m => !m.Contains(statement, StringComparison.Ordinal))}");
        Require(outcome.Experiment.Candidates.All(c => c.ProvenanceSummary.Contains(statement, StringComparison.Ordinal)), "every candidate's provenance carries it");
    }

    /// <summary>Ruling 338 (b), the FR-088 class: free thickness passes the frozen-thickness rule only through a bending limit. The Estimator
    /// does not judge one, so with the default limit the setup and the result say what holds thickness and what is not judged; with a stated limit the run is
    /// refused by name. VLM + strip judges the limit and states nothing.</summary>
    private static void T_EstimatorFreeThickness()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var freeThickness = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source)
            .Select(v => v.Channel == "thickness" ? v with { Frozen = false } : v).ToArray();
        Require(freeThickness.Any(v => v.Channel == "thickness" && !v.Frozen), "fixture: the example wing has thickness controls to free");
        OptimizationDraftRequest Draft(string tier, IReadOnlyList<OptimizationConstraintRow> rows) =>
            Request(water, pts, rows, session) with { Tier = tier, Variables = freeThickness };
        string held = OptimizationCopy.ThicknessNotHeldStatement;
        Require(held == "Thickness is free. A design that bends more at the tip than the starting wing under the same load is not returned (beam estimate, solid section). Thickness at one station may still fall to its floor. Root bending and strength are not judged here.",
            $"the statement says what is compared and what is not judged (COPY-1165): '{held}'");

        var estimator = OptimizationValidator.BuildPreview(session, method, Draft(SweepRecords.TierEstimator, OptimizationValidator.BuildDefaultConstraints()));
        Require(estimator.CanQueue, $"the default limit lets the run go ahead: {estimator.RefusalCode}");
        Require(estimator.TierEnvelopeNote.Contains(held, StringComparison.Ordinal), $"and its setup carries the thickness statement: '{estimator.TierEnvelopeNote}'");
        var def = estimator.Definition!;
        Require(OptimizationCopy.StoredNotJudgedStatement(def)?.Contains(held, StringComparison.Ordinal) == true,
            "the result statement (progress, outcome, candidates) carries it too");
        var frozen = OptimizationValidator.BuildPreview(session, method, Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with { Tier = SweepRecords.TierEstimator });
        Require(!frozen.TierEnvelopeNote.Contains(held, StringComparison.Ordinal), "with thickness frozen there is nothing to state about it");
        var vlm = OptimizationValidator.BuildPreview(session, method, Draft(SweepRecords.TierVlmStrip, OptimizationValidator.BuildDefaultConstraints()));
        Require(vlm.CanQueue && !vlm.TierEnvelopeNote.Contains(held, StringComparison.Ordinal), $"VLM + strip judges the limit: {vlm.RefusalCode}");
        var stated = OptimizationValidator.BuildPreview(session, method, Draft(SweepRecords.TierEstimator, OptimizationValidator.BuildDefaultConstraints(rootBendingStated: true)));
        Require(!stated.CanQueue && stated.RefusalCode == OptimizationValidator.StructuralUnmodelledCode, $"a stated limit is refused by name: {stated.RefusalCode}");
    }

    /// <summary>Ruling 334, open line: the default new wing's lowest strip is at Re 69,737 at 6.5 m/s (README section 2). With Re 5e4 admitted,
    /// every strip has section drag at both default points in the product's VLM + strip settings, so the starting wing is feasible and the
    /// fast optimizer can rank designs against it. With Re 2e5 as the limit it was refused by name (OPT-SECTION-DRAG-MISSING).</summary>
    private static void T_DefaultNewWingRanks()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var method = new ProductWingMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        Require(pts.Select(p => p.SpeedMetersPerSecond).SequenceEqual([6.5, 9.26]), "the default points are 6.5 and 9.26 m/s");
        var preview = VlmPreview(session, method, water, pts, OptimizationValidator.BuildDefaultConstraints());
        var (eval, _) = new OptimizationEngine(method).EvaluateVector(0, session.Snapshot().Source, preview.Definition!,
            preview.Definition!.Variables.Select(v => v.BaselineValue).ToArray(), null, null, null);
        Require(eval.Feasible && eval.ObjectiveScalar is not null,
            $"the default new wing is feasible at its default points: {eval.RefusalCode} ({string.Join(", ", eval.PointMetrics.Select(p => $"{p.PointId} {p.RefusalCode}"))})");
    }

    /// <summary>FR-092. On a NACA 0012 wing, whose sections have a sourced maximum lift (NACA Report 586), a stall margin is judged on every
    /// strip. The same margin passes the starting wing and refuses the wing with its outer chords cut by 15 %, which needs more lift
    /// from each strip for the same load.</summary>
    private static void T_Fr092_StallMarginBinds()
    {
        using var session = new AuthoringSession();
        byte[] wing = Naca0012Wing();
        session.Open(wing, Guid.NewGuid().ToString("D"), false);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        OptimizationOperatingPoint[] points = [pts[0] with { SpeedMetersPerSecond = 6.0 }, pts[1] with { SpeedMetersPerSecond = 7.5 }];
        var stall = new OptimizationConstraintRow("stall", OptimizationRecords.ConstraintStallMargin, 0.1, "fraction of Cl_max", SectionMaxLift.Provenance);
        var preview = OptimizationValidator.BuildPreview(session, method,
            Request(water, points, OptimizationValidator.BuildDefaultConstraints().Append(stall).ToArray(), session));
        Require(preview.CanQueue && preview.Definition is not null, $"a NACA 0012 wing admits a stall margin: {preview.RefusalCode} {preview.RefusalMessage}");
        var fixedWing = preview.Definition! with { Variables = preview.Definition!.Variables.Select(v => v with { Frozen = true }).ToArray() };
        var engine = new OptimizationEngine(method);
        OptimizationEvaluation Evaluate(byte[] source, double margin) => engine.EvaluateVector(0, source,
            fixedWing with { Constraints = fixedWing.Constraints.Select(c => c.Kind == OptimizationRecords.ConstraintStallMargin ? c with { Limit = margin } : c).ToArray() },
            fixedWing.Variables.Select(v => v.BaselineValue).ToArray(), null, null, null).Evaluation;
        // The smallest margin the stall limit refuses, found by halving: the point is refused for stall when margin > 1 - max(cl / cl_max).
        double Threshold(byte[] source)
        {
            double lo = 0, hi = 0.99;
            Require(Evaluate(source, lo).RefusalCode != SectionMaxLift.MarginCode, "no margin, no stall refusal");
            Require(Evaluate(source, hi).RefusalCode == SectionMaxLift.MarginCode, $"a 99 % margin is refused for stall: {Evaluate(source, hi).RefusalCode}");
            for (int i = 0; i < 12; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (Evaluate(source, mid).RefusalCode == SectionMaxLift.MarginCode) hi = mid; else lo = mid;
            }
            return hi;
        }
        byte[] shrunk = CutOuterChords(wing, 0.85);
        double start = Threshold(wing), cut = Threshold(shrunk);
        Require(cut < start - 0.01, $"the cut wing reaches the limit at a smaller margin: {cut:0.000} against {start:0.000}");
        double margin = 0.5 * (start + cut);
        var held = Evaluate(wing, margin);
        Require(held.Feasible, $"the starting wing holds a {margin:0.00} margin: {held.RefusalCode}");
        var refused = Evaluate(shrunk, margin);
        Require(!refused.Feasible && refused.RefusalCode == SectionMaxLift.MarginCode, $"the cut wing is refused by name: {refused.RefusalCode}");
    }

    /// <summary>FR-092. A strip outside the source's Reynolds numbers (1.13e5 to 8.45e6) or on another section has no maximum lift:
    /// the margin is refused by name for that design, never skipped.</summary>
    private static void T_Fr092_UnsourcedReynolds()
    {
        byte[] wing = Naca0012Wing();
        StripLoad Strip(double re, double cl) => new(0, 0.2, 0.4, 0.1, 0, 0, 3, re, cl, new StripValue(null, "n/a"), new StripValue(null, "n/a"), 0, 0, 1, 0, 0, 0, 0);
        Require(OptimizationEngine.StallRefusal(wing, [Strip(5e5, 0.3)], 0.1, [], CancellationToken.None) is null, "a sourced strip under the margin passes");
        Require(OptimizationEngine.StallRefusal(wing, [Strip(5e5, 0.85)], 0.1, [], CancellationToken.None) == SectionMaxLift.MarginCode, "and over it is refused");
        Require(OptimizationEngine.StallRefusal(wing, [Strip(1.0e5, 0.3)], 0.1, [], CancellationToken.None) == SectionMaxLift.UnsourcedCode, "below 1.13e5 there is no source");
        Require(OptimizationEngine.StallRefusal(wing, [Strip(9e6, 0.3)], 0.1, [], CancellationToken.None) == SectionMaxLift.UnsourcedCode, "above 8.45e6 there is no source");
        Require(Math.Abs(SectionMaxLift.LowerBound(true, 0.449e6)!.Value - 0.89) < 1e-12 && SectionMaxLift.LowerBound(false, 0.449e6) is null, "Report 586's NACA 0012 row, and nothing for another section");
    }

    /// <summary>A NACA 0012 wing from the setup seeder: span 0.9 m, area 0.10 m², taper 0.6.</summary>
    private static byte[] Naca0012Wing()
    {
        SoftTargetScalar T(double value) => new(value, 1, "Stated", "FR-092 test");
        var targets = new SoftTargetSet(T(0.9), null, T(0.10), null, new SoftTargetTaper(0.6, "Stated", "FR-092 test"), "custom");
        var recipe = RecipeSeeder.Solve(new RecipeSolveInput(targets, 0.9, 0.14, RootThicknessRatio: 0.12)).Recipe;
        byte[] dsl = RecipeSeeder.EmitFoilDsl(recipe, Catalog.Load().Single(c => c.Id == "naca-0012"), "FR-092 NACA 0012 wing");
        return FoilSource.MaterializeIds(FoilSource.Parse(dsl));
    }

    /// <summary>Moves each unlocked trailing-edge control towards the leading edge, so the outer chords become <paramref name="fraction"/> as long.</summary>
    private static byte[] CutOuterChords(byte[] source, double fraction)
    {
        var controls = FoilSource.MasterCurveControls(source);
        var lead = controls.Where(c => c.Channel == "leading").ToArray();
        var trail = controls.Where(c => c.Channel == "trailing").ToArray();
        var edits = trail.Select((t, i) => (t, i)).Where(p => !p.t.IsLocked && p.i > 0)
            .Select(p => ("trailing", p.t.VertexId, lead[p.i].Value + fraction * (p.t.Value - lead[p.i].Value))).ToList();
        Require(edits.Count > 0, "some trailing-edge controls are free to move");
        return FoilSource.PatchControlValues(source, edits);
    }

    /// <summary>The example wing with every thickness control free, under the default constraints (the root bending proxy, which does
    /// not see thickness). Every other control is frozen, or, <paramref name="besideDefaults"/>, as the default variables have it, which
    /// is what the Desktop's "unfreeze thickness" asks for.</summary>
    private static OptimizationDefinition FreeThickness(AuthoringSession session, IWingMethod method, bool besideDefaults = false)
    {
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var variables = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source)
            .Select(v => v with { Frozen = v.Channel != "thickness" && (!besideDefaults || v.Frozen) }).ToArray();
        var preview = OptimizationValidator.BuildPreview(session, method, Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session)
            with { Variables = variables, MaxEvaluations = 10, WallBudgetSeconds = 600.0 });
        Require(preview.CanQueue && preview.Definition is not null, $"preview refused: {preview.RefusalMessage}");
        return preview.Definition!;
    }

    private static byte[] Thinnest(byte[] source, OptimizationDefinition definition) => FoilSource.PatchControlValues(source,
        definition.Variables.Where(v => !v.Frozen).Select(v => (v.Channel, v.VertexId, v.LowerBound)).ToList());

    /// <summary>The starting vector with each free thickness control moved to <paramref name="value"/>; every other control unmoved.</summary>
    private static double[] ThicknessAt(OptimizationDefinition definition, Func<OptimizationVariable, double> value) =>
        definition.Variables.Select(v => !v.Frozen && v.Channel == "thickness" ? value(v) : v.BaselineValue).ToArray();

    private static byte[] Patched(byte[] source, OptimizationDefinition definition, double[] vector) => FoilSource.PatchControlValues(source,
        definition.Variables.Select((v, i) => (v, i)).Where(p => !p.v.Frozen).Select(p => (p.v.Channel, p.v.VertexId, vector[p.i])).ToList());

    /// <summary>FR-204 as the Desktop and the CLI run it: thickness free beside twist and the trailing edge. The gate does not depend on
    /// thickness being the only free control.</summary>
    private static void T_Fr204_BesideDefaults()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method, besideDefaults: true) with { MaxEvaluations = 16 };
        Require(definition.Variables.Any(v => !v.Frozen && v.Channel != "thickness"), "fixture: other controls are free too");
        byte[] baseline = session.Snapshot().Source;
        var engine = new OptimizationEngine(method);
        double limit = TipDeflectionPercent(baseline, definition);

        var result = engine.Run(baseline, definition);
        double[] returned = result.Candidates.Select(c => TipDeflectionPercent(OptimizationRecords.DecodeChunks(c.FoilDslBase64Chunks), definition)).ToArray();
        Require(returned.Length > 0 && returned.All(d => d <= limit * (1 + 1e-9)),
            $"no returned design is softer: {string.Join(", ", returned.Select(d => d.ToString("0.0000")))} % against {limit:0.0000} %");

        double[] thinned = ThicknessAt(definition, v => v.LowerBound);
        double softer = TipDeflectionPercent(Patched(baseline, definition, thinned), definition);
        Require(softer > limit, $"fixture: the thinned design bends more, {softer:0.0000} % against {limit:0.0000} %");
        var (eval, _) = engine.EvaluateVector(1, baseline, definition, thinned, null, null, null);
        Require(!eval.Feasible && eval.RefusalCode == "OPT-STIFFNESS-DEFLECTION", $"and is refused by name: feasible {eval.Feasible}, {eval.RefusalCode}");
    }

    /// <summary>FR-204. The gate refuses only the softer design: a thicker one, which bends less, is admitted and scored.</summary>
    private static void T_Fr204_NoSofterAdmitted()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method);
        byte[] baseline = session.Snapshot().Source;
        double limit = TipDeflectionPercent(baseline, definition);
        double[] thicker = ThicknessAt(definition, v => v.BaselineValue + 0.2 * (v.UpperBound - v.BaselineValue));
        double stiffer = TipDeflectionPercent(Patched(baseline, definition, thicker), definition);
        Require(stiffer < limit, $"fixture: the thicker design bends less, {stiffer:0.0000} % against {limit:0.0000} %");
        foreach (var tier in new[] { definition, definition with { Tier = SweepRecords.TierEstimator } })
        {
            var (eval, _) = new OptimizationEngine(method).EvaluateVector(1, baseline, tier, thicker, null, null, null);
            Require(eval.Feasible && eval.ObjectiveScalar is not null, $"the {tier.Tier} tier admits it: {eval.RefusalCode}");
        }
    }

    /// <summary>The 1g tip deflection by the same construction, laminate and load for every design it is asked for.</summary>
    private static double TipDeflectionPercent(byte[] source, OptimizationDefinition definition) => StiffnessSizingEngine.Evaluate(source,
        new StiffnessSpecInput(StiffnessConstructions.MonolithicSpar, "ud-sm-carbon-135", 0.0, definition.OperatingPoints.Max(p => p.RequiredLoadN)))
        .OneG.TipDeflectionPercentSemispan;

    /// <summary>FR-204. With thickness free, a design whose tip deflects more than the starting wing's is not returned: the search's
    /// bending proxy reads strip loads only, so without the sizing a thinner, softer wing wins.</summary>
    private static void T_Fr204_SofterNotReturned()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method);
        byte[] baseline = session.Snapshot().Source;
        var engine = new OptimizationEngine(method);
        double limit = TipDeflectionPercent(baseline, definition);

        var result = engine.Run(baseline, definition);
        double[] returned = result.Candidates.Select(c => TipDeflectionPercent(OptimizationRecords.DecodeChunks(c.FoilDslBase64Chunks), definition)).ToArray();
        Require(returned.Length > 0, $"the starting wing at least is returned: {result.TerminationReason}");
        Require(returned.All(d => d <= limit * (1 + 1e-9)),
            $"a softer design is returned: tip deflection {string.Join(", ", returned.Select(d => d.ToString("0.0000")))} % of semispan against the baseline's {limit:0.0000} %");

        var thinnest = definition.Variables.Select(v => v.Frozen ? v.BaselineValue : v.LowerBound).ToArray();
        double softer = TipDeflectionPercent(Thinnest(baseline, definition), definition);
        Require(softer > limit, $"fixture: the thinnest design bends more, {softer:0.0000} % against {limit:0.0000} %");
        foreach (var tier in new[] { definition, definition with { Tier = SweepRecords.TierEstimator } })
        {
            var (eval, _) = engine.EvaluateVector(1, baseline, tier, thinnest, null, null, null);
            Require(!eval.Feasible && eval.ObjectiveScalar is null && eval.RefusalCode == "OPT-STIFFNESS-DEFLECTION",
                $"the {tier.Tier} tier refuses it by name: feasible {eval.Feasible}, {eval.RefusalCode}");
        }
    }

    /// <summary>FR-204. Both sizings load the beam with the largest of the operating points' loads, whichever point it is.</summary>
    private static void T_Fr204_LargestLoad()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method);
        definition = definition with
        {
            OperatingPoints = [definition.OperatingPoints[0] with { RequiredLoadN = 500 }, definition.OperatingPoints[1] with { RequiredLoadN = 900 }]
        };
        var loads = new List<double>();
        var engine = new OptimizationEngine(method)
        {
            Size = (bytes, spec) => { loads.Add(spec.TotalLoadNewtons); return StiffnessSizingEngine.Evaluate(bytes, spec); }
        };
        engine.EvaluateVector(0, session.Snapshot().Source, definition, ThicknessAt(definition, v => v.BaselineValue), null, null, null);
        Require(loads.Count == 2 && loads.All(n => n == 900), $"the starting wing and the design are loaded with 900 N: {string.Join(", ", loads)}");
    }

    /// <summary>FR-204. A run sizes the starting wing once, not once for each design.</summary>
    private static void T_Fr204_SizedOnce()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method) with { MaxEvaluations = 6 };
        byte[] baseline = session.Snapshot().Source;
        int ofBaseline = 0, ofDesigns = 0;
        new OptimizationEngine(method)
        {
            Size = (bytes, spec) =>
            {
                if (ReferenceEquals(bytes, baseline)) ofBaseline++; else ofDesigns++;
                return StiffnessSizingEngine.Evaluate(bytes, spec);
            }
        }.Run(baseline, definition);
        Require(ofBaseline == 1 && ofDesigns > 1, $"starting wing sized {ofBaseline} times beside {ofDesigns} designs");
    }

    /// <summary>FR-204. A deflection that is not a number is no size: the design is refused as not sized and not as softer, whether it is the
    /// design's or the starting wing's.</summary>
    private static void T_Fr204_NotANumber()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method);
        byte[] baseline = session.Snapshot().Source;
        var values = ThicknessAt(definition, v => v.BaselineValue);
        foreach (var (ofBaseline, value) in new[] { (false, double.NaN), (true, double.NaN), (false, double.PositiveInfinity) })
        {
            var engine = new OptimizationEngine(method)
            {
                Size = (bytes, spec) =>
                {
                    var sized = StiffnessSizingEngine.Evaluate(bytes, spec);
                    return ReferenceEquals(bytes, baseline) == ofBaseline
                        ? sized with { OneG = sized.OneG with { TipDeflectionPercentSemispan = value } } : sized;
                }
            };
            var (eval, _) = engine.EvaluateVector(1, baseline, definition, values, null, null, null);
            Require(!eval.Feasible && eval.RefusalCode == "STIFFNESS-NONFINITE",
                $"{(ofBaseline ? "the starting wing's" : "the design's")} deflection is {value}: feasible {eval.Feasible}, {eval.RefusalCode}");
            var count = StiffnessScreen.Count(WithRule(StoredRun(SweepRecords.TierEstimator, null, eval.RefusalCode), Floor));
            Require(count == new StiffnessRefusals(0, 1), $"it is counted as not sized: {count}");
        }
    }

    /// <summary>FR-204. The gate is never skipped: a design the sizing refuses is not returned, and a starting wing it refuses ends the
    /// run with that reason and no candidate.</summary>
    private static void T_Fr204_SizingRefused()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method);
        byte[] baseline = session.Snapshot().Source;
        var values = definition.Variables.Select(v => v.BaselineValue).ToArray();
        static StiffnessSizingResult Refuse() => throw new ContractError("STIFFNESS-POLYGON", "test");

        var refusesDesigns = new OptimizationEngine(method)
        {
            Size = (bytes, spec) => ReferenceEquals(bytes, baseline) ? StiffnessSizingEngine.Evaluate(bytes, spec) : Refuse()
        };
        var (design, _) = refusesDesigns.EvaluateVector(1, baseline, definition, values, null, null, null);
        Require(!design.Feasible && design.RefusalCode == "STIFFNESS-POLYGON", $"a design that cannot be sized is refused: {design.Feasible}, {design.RefusalCode}");

        var refusesBaseline = new OptimizationEngine(method)
        {
            Size = (bytes, spec) => ReferenceEquals(bytes, baseline) ? Refuse() : StiffnessSizingEngine.Evaluate(bytes, spec)
        };
        var result = refusesBaseline.Run(baseline, definition);
        Require(result.Candidates.Count == 0 && result.Evaluations.Count == 1 && result.TerminationReason == OptimizationEngine.StartingWingFailsReason,
            $"no design is compared with a starting wing that cannot be sized: {result.Evaluations.Count} evaluations, {result.Candidates.Count} candidates, {result.TerminationReason}");
        Require(result.Evaluations[0].RefusalCode == "STIFFNESS-POLYGON", $"and the reason is recorded: {result.Evaluations[0].RefusalCode}");
    }

    /// <summary>FR-204. Twist changes no section's size: with twist alone free nothing is sized, so a run's results are those it had
    /// before the gate.</summary>
    private static void T_Fr204_TwistOnlyUnchanged()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var definition = VlmPreview(session, method, water, pts, OptimizationValidator.BuildDefaultConstraints()).Definition! with { WallBudgetSeconds = 600.0 };
        Require(definition.Variables.Any(v => !v.Frozen) && definition.Variables.All(v => v.Frozen || v.Channel == "twist"), "fixture: twist alone is free");
        byte[] baseline = session.Snapshot().Source;
        int sizings = 0;
        var watched = new OptimizationEngine(method)
        {
            Size = (_, _) => { sizings++; throw new ContractError("STIFFNESS-RANGE", "test"); }
        }.Run(baseline, definition);
        var plain = new OptimizationEngine(method).Run(baseline, definition);
        Require(sizings == 0, $"nothing is sized: {sizings} sizing calls");
        static string Facts(OptimizationSearchResult r) => string.Join(";", r.Evaluations.Select(e => $"{e.SurfaceHash} {e.Feasible} {e.RefusalCode} {e.ObjectiveScalar:R}"))
            + "|" + string.Join(";", r.Candidates.Select(c => c.SurfaceHash)) + "|" + r.TerminationReason;
        Require(plain.Candidates.Count > 0 && Facts(watched) == Facts(plain), $"the same evaluations and candidates: {Facts(watched)} against {Facts(plain)}");
    }

    /// <summary>The definition of a default run with the controls of one channel free and every other control frozen.</summary>
    private static OptimizationDefinition OnlyFree(AuthoringSession session, IWingMethod method, string channel)
    {
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var variables = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source)
            .Select(v => v with { Frozen = v.Channel != channel || !(v.LowerBound < v.UpperBound) }).ToArray();
        Require(variables.Any(v => !v.Frozen), $"fixture: the example wing has a {channel} control to free");
        var preview = OptimizationValidator.BuildPreview(session, method,
            Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with { Variables = variables });
        Require(preview.CanQueue && preview.Definition is not null, $"preview refused: {preview.RefusalMessage}");
        return preview.Definition!;
    }

    /// <summary>The starting vector with each free control moved a fifth of the way to its lower bound, or to its upper: a small enough
    /// step that the longer chord keeps its section drag.</summary>
    private static double[] TowardBound(OptimizationDefinition definition, bool upper) =>
        definition.Variables.Select(v => v.Frozen ? v.BaselineValue : v.BaselineValue + 0.2 * ((upper ? v.UpperBound : v.LowerBound) - v.BaselineValue)).ToArray();

    /// <summary>FR-204. A shorter chord is a smaller section: with the leading or the trailing edge alone free, the design that bends
    /// more is refused by name in both tiers, and the one that bends less is admitted.</summary>
    private static void T_Fr204_PlanFormGated()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        byte[] baseline = session.Snapshot().Source;
        foreach (string channel in new[] { "trailing", "leading" })
        {
            var definition = OnlyFree(session, method, channel);
            double limit = TipDeflectionPercent(baseline, definition);
            var bounds = new[] { TowardBound(definition, false), TowardBound(definition, true) }
                .Select(v => (Vector: v, Deflection: TipDeflectionPercent(Patched(baseline, definition, v), definition))).OrderBy(b => b.Deflection).ToArray();
            Require(bounds[0].Deflection < limit && bounds[1].Deflection > limit, $"fixture: one {channel} direction bends more and one less: {bounds[0].Deflection} and {bounds[1].Deflection} against {limit}");
            foreach (var tier in new[] { definition, definition with { Tier = SweepRecords.TierEstimator } })
            {
                var engine = new OptimizationEngine(method);
                var (softer, _) = engine.EvaluateVector(1, baseline, tier, bounds[1].Vector, null, null, null);
                Require(!softer.Feasible && softer.RefusalCode == "OPT-STIFFNESS-DEFLECTION", $"{channel}, {tier.Tier}: the softer design is refused by name: feasible {softer.Feasible}, {softer.RefusalCode}");
                var (stiffer, _) = engine.EvaluateVector(2, baseline, tier, bounds[0].Vector, null, null, null);
                Require(stiffer.Feasible, $"{channel}, {tier.Tier}: the stiffer design is admitted: {stiffer.RefusalCode}");
            }
        }
    }

    /// <summary>FR-204. Twist and dihedral move a section and do not size it: with either alone free the sizing's deflection is the
    /// starting wing's to the last bit, and the engine sizes nothing.</summary>
    private static void T_Fr204_TwistDihedralNotGated()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        byte[] baseline = session.Snapshot().Source;
        foreach (string channel in new[] { "twist", "dihedral" })
        {
            var definition = OnlyFree(session, method, channel);
            double limit = TipDeflectionPercent(baseline, definition);
            foreach (bool upper in new[] { false, true })
            {
                var vector = TowardBound(definition, upper);
                byte[] design = Patched(baseline, definition, vector);
                Require(!design.AsSpan().SequenceEqual(baseline), $"fixture: the {channel} design is not the starting wing");
                double deflection = TipDeflectionPercent(design, definition);
                Require(BitConverter.DoubleToInt64Bits(deflection) == BitConverter.DoubleToInt64Bits(limit), $"{channel}: the deflection is the starting wing's to the last bit: {deflection:R} against {limit:R}");
                int sizings = 0;
                new OptimizationEngine(method) { Size = (bytes, spec) => { sizings++; return StiffnessSizingEngine.Evaluate(bytes, spec); } }
                    .EvaluateVector(1, baseline, definition, vector, null, null, null);
                Require(sizings == 0, $"{channel} alone: nothing is sized: {sizings} sizing calls");
            }
        }
    }

    /// <summary>The words of the structures lens: the screen before the structure statement in the basis note, and only while the
    /// screen runs; both envelopes name the deflection under load as omitted.</summary>
    private static void T_Fr204_Words()
    {
        const string screen = "Stiffness screen: a design that bends more at the tip than the starting wing under the same fixed load is not returned (beam estimate, solid section). The starting wing itself is not judged.";
        const string omitted = "and the wing's deflection under load (the flow sees a rigid wing).";
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var defaults = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source);
        foreach (var tier in new[] { SweepRecords.TierVlmStrip, SweepRecords.TierEstimator })
        {
            string Basis(IReadOnlyList<OptimizationVariable> variables)
            {
                var preview = OptimizationValidator.BuildPreview(session, method,
                    Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with { Tier = tier, Variables = variables });
                Require(preview.TierEnvelopeNote.Contains(omitted, StringComparison.Ordinal), $"the {tier} envelope names the omitted deflection: '{preview.TierEnvelopeNote}'");
                return OptimizationProjection.BuildPareto(new OptimizationService(session, method).Queue(preview, "words " + tier)).BasisNote;
            }
            string screened = Basis(defaults);
            Require(screened.EndsWith($" {screen} Structure: not assessed.", StringComparison.Ordinal), $"the {tier} basis note of a default run states the screen: '{screened}'");
            string twistOnly = Basis(defaults.Select(v => v with { Frozen = v.Channel != "twist" }).ToArray());
            Require(!twistOnly.Contains(screen, StringComparison.Ordinal), $"with twist alone free no screen runs and none is stated: '{twistOnly}'");
        }
    }

    /// <summary>A stored run as a build before OP r2b wrote it: its definition holds no stiffness rule.</summary>
    private static OptimizationExperiment StoredRun(string tier, params string?[] codes)
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var request = Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with
        {
            Tier = tier, Variables = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source)
        };
        var queued = new OptimizationService(session, method).Queue(
            OptimizationValidator.BuildPreview(session, method, request), "stored " + tier);
        return OptimizationRecords.Seal(queued with { Definition = queued.Definition with { StiffnessRule = null } }) with
        {
            Evaluations = codes.Select((code, index) => new OptimizationEvaluation(index, [], null, code is null, code,
                code is null ? 1.0 : null, null, null, null, null, null, null, [], 0)).ToArray()
        };
    }

    private static void T_Fr204_StoredEvidence()
    {
        const string unknown = "Stiffness screen: not recorded for this run. This record does not show whether its designs were compared with the starting wing for bending at the tip.";
        foreach (var tier in new[] { SweepRecords.TierEstimator, SweepRecords.TierVlmStrip })
        {
            var run = StoredRun(tier, null, "OPT-SECTION-DRAG-MISSING");
            string basis = OptimizationProjection.BuildPareto(run).BasisNote;
            Require(basis.EndsWith($" {unknown} Structure: not assessed.", StringComparison.Ordinal) &&
                !basis.Contains(OptimizationCopy.StiffnessScreenStatement, StringComparison.Ordinal),
                $"an older {tier} record has no evidence of the screen: '{basis}'");
            foreach (var code in new[] { "OPT-STIFFNESS-DEFLECTION", "STIFFNESS-POLYGON" })
            {
                var screened = run with { Evaluations = [run.Evaluations[0], run.Evaluations[1] with { RefusalCode = code }] };
                string note = OptimizationProjection.BuildPareto(screened).BasisNote;
                Require(note.EndsWith($" {OptimizationCopy.StiffnessScreenStatement} Structure: not assessed.", StringComparison.Ordinal) &&
                    !note.Contains(unknown, StringComparison.Ordinal), $"{tier} reports the screen for {code}: '{note}'");
            }
            var twist = OptimizationRecords.Seal(run with { Definition = run.Definition with
                { Variables = run.Definition.Variables.Select(v => v with { Frozen = v.Channel != "twist" }).ToArray() } });
            Require(!OptimizationProjection.BuildPareto(twist).BasisNote.Contains("Stiffness screen:", StringComparison.Ordinal),
                $"the {tier} twist-only record needs no screen");
        }
    }

    /// <summary>OP r2b check 9. The run line of a stored Estimator record with free thickness: COPY-1165 says that softer designs are not
    /// returned, so it stands only where a comparison is shown; a record made before the gate reads COPY-2164.</summary>
    private static void T_Fr204_StoredNotJudged()
    {
        const string bending = "The bending limit is not judged in the Estimator tier, which has no strips: a design it keeps may bend the root more than the starting wing.";
        const string compared = "Thickness is free. A design that bends more at the tip than the starting wing under the same load is not returned (beam estimate, solid section). Thickness at one station may still fall to its floor. Root bending and strength are not judged here.";
        const string unknown = "Stiffness screen: not recorded for this run. This record does not show whether its designs were compared with the starting wing for bending at the tip.";
        var frozen = StoredRun(SweepRecords.TierEstimator, null, "OPT-SECTION-DRAG-MISSING");
        var free = OptimizationRecords.Seal(frozen with { Definition = frozen.Definition with
            { Variables = frozen.Definition.Variables.Select(v => v.Channel == "thickness" ? v with { Frozen = false } : v).ToArray() } });
        OptimizationExperiment Refused(string code) => free with { Evaluations = [free.Evaluations[0], free.Evaluations[1] with { RefusalCode = code }] };

        void Reads(string expected, OptimizationExperiment record, string which)
        {
            string? line = OptimizationCopy.NotJudgedStatement(record);
            Require(line == expected, $"{which}: '{line}'");
        }
        Reads($"{bending} {unknown}", free, "a record with no stiffness code shows no comparison");
        Reads($"{bending} {compared}", Refused("OPT-STIFFNESS-DEFLECTION"), "a design refused as softer shows the comparison");
        Reads($"{bending} {compared}", Refused("STIFFNESS-POLYGON"), "a design that could not be sized shows it too");
        Reads($"{bending} {unknown}", free with { Evaluations = [] }, "a record not run yet has no rule either, and this build does not run it");
        Reads($"{bending} {compared}", WithRule(free, Floor), "a stored relative floor needs no refusal to show the comparison");
        Reads($"{bending} Thickness is free. A design that bends more at the tip than the stated limit of 2.5 % of the semispan is not returned (beam estimate, solid section, standard unidirectional carbon). It may bend more than the starting wing. Thickness at one station may still fall to its floor. Root bending and strength are not judged here.",
            WithRule(free, Limit(2.5)), "a stated limit replaces the comparison (COPY-2166)");
        Reads(bending, frozen, "with thickness frozen only the bending limit is named");
    }

    /// <summary>OP r2b check 5. A starting wing that cannot be sized is refused before it is queued, with its sizing code and both ways on
    /// (COPY-2168). With twist and dihedral alone free nothing is sized, so that way on works.</summary>
    private static void T_Fr204_StartNotSizedPreview()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var defaults = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source);
        int sized = 0;
        OptimizationPreview Preview(IReadOnlyList<OptimizationVariable> variables) => OptimizationValidator.BuildPreview(session, method,
            Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with { Variables = variables },
            (_, _) => { sized++; throw new ContractError("STIFFNESS-POLYGON", "test"); });

        var refused = Preview(defaults);
        Require(!refused.CanQueue && refused.Definition is null && refused.RefusalCode == "STIFFNESS-POLYGON",
            $"a starting wing that cannot be sized is not queued: {refused.CanQueue}, {refused.RefusalCode}");
        Require(refused.RefusalMessage == "The starting wing cannot be sized for stiffness (STIFFNESS-POLYGON), so no design can be compared with it. Free only twist and dihedral, or start from a wing that can be sized.",
            $"its words name the code and both ways on: '{refused.RefusalMessage}'");
        sized = 0;
        var twist = Preview(defaults.Select(v => v with { Frozen = v.Channel is not ("twist" or "dihedral") }).ToArray());
        Require(twist.CanQueue && sized == 0, $"twist and dihedral alone need no sizing: {twist.RefusalCode}, sized {sized} times");
    }

    private static void T_Fr204_ExactCount()
    {
        // Two of one kind and one of the other: neither a sum nor one number for both can pass.
        var run = StoredRun(SweepRecords.TierEstimator, null, "OPT-STIFFNESS-DEFLECTION", "STIFFNESS-POLYGON", "OPT-SECTION-DRAG-MISSING", "OPT-STIFFNESS-DEFLECTION");
        foreach (var (record, than) in new[] { (run, "the starting wing"), (WithRule(run, Floor), "the starting wing"), (WithRule(run, Limit(2.5)), "the stated limit") })
        {
            Require(StiffnessScreen.Count(record) == new StiffnessRefusals(2, 1), $"two over the rule and one not sized: {StiffnessScreen.Count(record)}");
            string? words = OptimizationCopy.StiffnessRefusalStatement(record);
            Require(words == $"Refused for stiffness: 2 bent more at the tip than {than}; 1 could not be sized.", $"in words: '{words}'");
        }
        var silent = run with { Evaluations = [run.Evaluations[0]] };
        Require(StiffnessScreen.Count(silent) is null && OptimizationCopy.StiffnessRefusalStatement(silent) is null, "a record that shows no screen has no count, not a zero");
        Require(StiffnessScreen.Count(WithRule(silent, Floor)) == new StiffnessRefusals(0, 0), "a stored rule with no refusal counts zero");
    }

    private static readonly OptimizationStiffnessRule Floor = new("relative-floor", "one-g-max-point-load/1");

    private static OptimizationStiffnessRule Limit(double percent) => new("stated-limit", "one-g-max-point-load/1", percent, "monolithic_spar", "ud-sm-carbon-135");

    private static OptimizationExperiment WithRule(OptimizationExperiment record, OptimizationStiffnessRule? rule) =>
        OptimizationRecords.Seal(record with { Definition = record.Definition with { StiffnessRule = rule } });

    /// <summary>OP r2b check 1c. The rows of the design, section 4, in their order; the stored rule is never the inferred one.</summary>
    private static void T_Fr204_Reading()
    {
        var older = StoredRun(SweepRecords.TierEstimator, null, "OPT-SECTION-DRAG-MISSING");
        var softer = older with { Evaluations = [older.Evaluations[0], older.Evaluations[1] with { RefusalCode = "OPT-STIFFNESS-DEFLECTION" }] };
        OptimizationExperiment TwistOnly(OptimizationExperiment record) => OptimizationRecords.Seal(record with { Definition = record.Definition with
            { Variables = record.Definition.Variables.Select(v => v with { Frozen = v.Channel != "twist" }).ToArray() } });
        void Reads(OptimizationExperiment record, OptimizationStiffnessRule? stored, StiffnessScreenState state, string which)
        {
            var reading = StiffnessScreen.Read(record);
            Require(reading == new StiffnessReading(stored, state), $"{which}: {reading}");
        }
        var limited = WithRule(softer, Limit(2.5));
        Reads(limited with { Definition = limited.Definition with { StiffnessRule = Limit(9.5) } }, null, StiffnessScreenState.NotRecorded, "1, an edited rule is not stated");
        Reads(WithRule(older, Floor), Floor, StiffnessScreenState.RelativeFloor, "2, a stored floor");
        Reads(limited, Limit(2.5), StiffnessScreenState.StatedLimit, "3, a stored limit");
        Reads(TwistOnly(softer), null, StiffnessScreenState.NotNeeded, "4, twist alone, whatever its codes");
        Reads(softer, null, StiffnessScreenState.RelativeFloor, "5, inferred from a code, and not stored");
        Reads(older, null, StiffnessScreenState.NotRecorded, "6, nothing shows it");
    }

    /// <summary>The default Estimator run of the wing whose search meets softer designs, with a limit or without.</summary>
    private static OptimizationPreview TaperedPreview(AuthoringSession session, IWingMethod method, double? limit, bool freeThickness = false,
        Func<byte[], StiffnessSpecInput, StiffnessSizingResult>? size = null)
    {
        byte[] tapered = File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "proof", "fr077-speed-range", "tapered.foil"));
        session.Open(FoilSource.MaterializeIds(FoilSource.Parse(tapered)), Guid.NewGuid().ToString("D"), false);
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var variables = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source)
            .Select(v => freeThickness && v.Channel == "thickness" ? v with { Frozen = false } : v).ToArray();
        return OptimizationValidator.BuildPreview(session, method, new OptimizationDraftRequest("limit", SweepRecords.TierEstimator, water, pts,
            OptimizationValidator.BuildDefaultObjectives(pts), OptimizationValidator.BuildDefaultConstraints(), variables, "nominal", 12, 600.0, 42,
            MaxTipDeflectionPercentSemispan: limit), size ?? StiffnessSizingEngine.Evaluate);
    }

    /// <summary>OP r2b checks 1 and 2. A limit softer than the starting wing stands in place of the relative floor: the run returns a wing
    /// that the floor refuses, inside the limit. The record names the rule, and the stored text of a candidate does not hold its value.</summary>
    private static void T_Fr204_LimitSofter()
    {
        var method = new ProductWingMethod();
        using var session = new AuthoringSession();
        var preview = TaperedPreview(session, method, 0.0987);
        Require(preview.CanQueue && preview.Definition!.StiffnessRule == Limit(0.0987), $"the definition names the stated limit: {preview.RefusalCode} {preview.Definition?.StiffnessRule}");
        byte[] baseline = session.Snapshot().Source;
        double start = TipDeflectionPercent(baseline, preview.Definition!);
        var service = new OptimizationService(session, method);
        var outcome = service.RunAsync(service.Queue(preview, "limit").Id).GetAwaiter().GetResult();
        double[] returned = outcome.Experiment.Candidates.Select(c => TipDeflectionPercent(OptimizationRecords.DecodeChunks(c.FoilDslBase64Chunks), preview.Definition!)).ToArray();
        Require(returned.Any(d => d > start * (1 + 1e-6)) && returned.All(d => d <= 0.0987), $"a softer wing inside the limit is returned: {string.Join(", ", returned)} % against the start's {start} %");
        using var thick = new AuthoringSession();
        var free = new OptimizationService(thick, method);
        var stored = free.RunAsync(free.Queue(TaperedPreview(thick, method, 0.0987, freeThickness: true), "text").Id).GetAwaiter().GetResult().Experiment.Candidates;
        Require(stored.Count > 0 && stored.All(c => c.ProvenanceSummary.Contains("than the stated limit is not returned", StringComparison.Ordinal)
            && !c.ProvenanceSummary.Contains("0.0987", StringComparison.Ordinal)), $"the stored text names the rule and not its value: '{stored.FirstOrDefault()?.ProvenanceSummary}'");

        using var plain = new AuthoringSession();
        var floor = TaperedPreview(plain, method, null).Definition!;
        Require(floor.StiffnessRule == Floor, $"with no limit the definition names the relative floor: {floor.StiffnessRule}");
        var softest = outcome.Experiment.Candidates.MaxBy(c => TipDeflectionPercent(OptimizationRecords.DecodeChunks(c.FoilDslBase64Chunks), floor))!;
        var (refused, _) = new OptimizationEngine(method).EvaluateVector(1, plain.Snapshot().Source, floor, outcome.Experiment.Evaluations[softest.EvaluationIndex].Vector, null, null, null);
        Require(refused.RefusalCode == "OPT-STIFFNESS-DEFLECTION", $"the relative floor refuses that wing: {refused.RefusalCode}");
    }

    /// <summary>OP r2b checks 3 and 4. L &lt; d &lt; s: the relative floor admits the design d and the limit L refuses it. In a run such a
    /// limit is under the starting wing s, so nothing is queued, and the engine evaluates nothing either.</summary>
    private static void T_Fr204_LimitStiffer()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method) with { Tier = SweepRecords.TierEstimator };
        byte[] baseline = session.Snapshot().Source;
        double[] thicker = ThicknessAt(definition, v => v.BaselineValue + 0.2 * (v.UpperBound - v.BaselineValue));
        double s = TipDeflectionPercent(baseline, definition), d = TipDeflectionPercent(Patched(baseline, definition, thicker), definition), limit = d - (s - d) / 2;
        Require(0 < limit && limit < d && d < s, $"fixture: {limit} < {d} < {s}");
        var engine = new OptimizationEngine(method);
        Require(engine.EvaluateVector(1, baseline, definition, thicker, null, null, null).Evaluation.Feasible, "the relative floor admits the design");
        var limited = definition with { StiffnessRule = Limit(limit) };
        var (refused, _) = engine.EvaluateVector(1, baseline, limited, thicker, null, null, null);
        Require(!refused.Feasible && refused.RefusalCode == "OPT-STIFFNESS-DEFLECTION", $"the limit refuses it: {refused.Feasible}, {refused.RefusalCode}");
        // A design is held to the limit with no slack: its own value admits it, the next smaller number does not.
        string? At(double exact) => engine.EvaluateVector(1, baseline, definition with { StiffnessRule = Limit(exact) }, thicker, null, null, null).Evaluation.RefusalCode;
        Require(At(d) is null && At(Math.BitDecrement(d)) == "OPT-STIFFNESS-DEFLECTION", $"to the last bit: {At(d)}, {At(Math.BitDecrement(d))}");

        int evaluated = 0;
        try
        {
            engine.Run(baseline, limited, _ => evaluated++);
            throw new Exception("a starting wing over the limit was searched");
        }
        catch (ContractError ex) when (ex.Code == "OPT-STIFFNESS-LIMIT-START") { }
        Require(evaluated == 0, $"nothing is evaluated: {evaluated}");
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var preview = OptimizationValidator.BuildPreview(session, method, Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with
            { Variables = definition.Variables, MaxTipDeflectionPercentSemispan = 0.25 });
        Require(!preview.CanQueue && preview.Definition is null && preview.RefusalCode == "OPT-STIFFNESS-LIMIT-START", $"and nothing is queued: {preview.RefusalCode}");
        Require(preview.RefusalMessage == "The starting wing bends 0.48 % of the semispan at the tip, more than the limit you set, 0.25 % (beam estimate: solid section, standard unidirectional carbon, a fixed load of 882.9 N spread as an ellipse). The run did not start. Change or clear the limit, or start from a wing that bends less.",
            $"in words, with the start's 0.4744 rounded up: '{preview.RefusalMessage}'");
        var admitted = OptimizationValidator.BuildPreview(session, method, Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session) with
            { Variables = definition.Variables, MaxTipDeflectionPercentSemispan = 0.48 });
        Require(admitted.CanQueue, $"the shown value typed back is admitted: {admitted.RefusalCode}");
    }

    /// <summary>OP r2b checks 5 and 7.</summary>
    private static void T_Fr204_LimitRefusals()
    {
        var method = new ProductWingMethod();
        foreach (double bad in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity })
        {
            using var session = new AuthoringSession();
            var refused = TaperedPreview(session, method, bad, freeThickness: true);
            Require(!refused.CanQueue && refused.RefusalCode == "OPT-STIFFNESS-LIMIT-RANGE" &&
                refused.RefusalMessage == "The stiffness limit is a tip deflection in percent of the semispan. Enter a number above 0, or leave it empty.",
                $"{bad} is no limit: {refused.RefusalCode} '{refused.RefusalMessage}'");
            Require(!refused.TierEnvelopeNote.Contains("Thickness is free", StringComparison.Ordinal), $"and nothing is said of a rule: '{refused.TierEnvelopeNote}'");
        }
        using var unsized = new AuthoringSession();
        var preview = TaperedPreview(unsized, method, 2.0, size: (_, _) => throw new ContractError("STIFFNESS-POLYGON", "test"));
        Require(!preview.CanQueue && preview.RefusalCode == "STIFFNESS-POLYGON" &&
            preview.RefusalMessage == "The starting wing cannot be sized for stiffness (STIFFNESS-POLYGON), so your limit cannot be checked. Clear the limit and free only twist and dihedral, or start from a wing that can be sized.",
            $"a limit on a wing that cannot be sized: {preview.RefusalCode} '{preview.RefusalMessage}'");
    }

    /// <summary>OP r2b check 6. The goal seeker's stored value for a wing is the one that the optimizer compares with a limit, to the last
    /// bit, for one load and one laminate. Twist alone is free here, so this check also holds that a stated limit applies whatever is
    /// free.</summary>
    private static void T_Fr204_OneValue()
    {
        var brief = WingBriefCompiler.Compile(new WingBriefRequest("downwind", 1050.0, null, null, [9.5, 14.0, 19.5], 0.45, 1.10, 0.106));
        var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist().Strategize(brief, 2), 1, 300, 42, true, 1000.0));
        var candidate = report.Candidates.First(c => c.MaxDeflectionPercentSpan is not null);
        byte[] wing = OptimizationRecords.DecodeChunks([.. candidate.FoilDslBase64Chunks]);
        using var session = new AuthoringSession();
        session.Open(wing, Guid.NewGuid().ToString("D"), false);
        double seeker = candidate.MaxDeflectionPercentSpan!.Value;
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var points = pts.Select(p => p with { RequiredLoadN = brief.LoadN }).ToArray();
        OptimizationPreview At(double limit) => OptimizationValidator.BuildPreview(session, FastVlmMethod(),
            Request(water, points, OptimizationValidator.BuildDefaultConstraints(), session) with { MaxTipDeflectionPercentSemispan = limit });
        Require(At(seeker).CanQueue, $"a limit of the seeker's value {seeker:R} admits its wing: {At(seeker).RefusalMessage}");
        Require(At(Math.BitDecrement(seeker)).RefusalCode == "OPT-STIFFNESS-LIMIT-START", $"the next smaller number does not: {At(Math.BitDecrement(seeker)).RefusalCode}");
    }

    /// <summary>OP r2b, data lens C2. What the stored name one-g-max-point-load/1 stands for. If this fails, the basis needs a new value:
    /// stored limits were stated for these inputs.</summary>
    private static void T_Fr204_BasisPinned()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method);
        definition = definition with { OperatingPoints = [definition.OperatingPoints[0] with { RequiredLoadN = 500 }, definition.OperatingPoints[1] with { RequiredLoadN = 900 }] };
        foreach (var rule in new[] { Floor, Limit(5.0) })
        {
            var specs = new List<StiffnessSpecInput>();
            new OptimizationEngine(method) { Size = (bytes, spec) => { specs.Add(spec); return StiffnessSizingEngine.Evaluate(bytes, spec); } }
                .EvaluateVector(0, session.Snapshot().Source, definition with { StiffnessRule = rule }, ThicknessAt(definition, v => v.BaselineValue), null, null, null);
            Require(specs.Count > 0 && specs.All(s => s is { Construction: "monolithic_spar", LaminateId: "ud-sm-carbon-135", FiberBiasDeg: 0.0, TotalLoadNewtons: 900.0,
                AerodynamicCenterFraction: 0.25, ElasticAxisFraction: 0.25, LoadShape: "elliptic" }), $"{rule.Rule}: {string.Join("; ", specs)}");
        }
        var sized = StiffnessSizingEngine.Evaluate(session.Snapshot().Source, new StiffnessSpecInput("monolithic_spar", "ud-sm-carbon-135", 0.0, 900.0));
        Require(sized.OneG.LoadFactor == 1.0, $"load factor 1: {sized.OneG.LoadFactor}");
    }

    /// <summary>OP r2b check 10. The engine applies the stored rule and decides none: with a rule missing, or stated for another laminate or
    /// construction, it refuses the run by name and evaluates nothing.</summary>
    private static void T_Fr204_RuleRequired()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var definition = FreeThickness(session, method);
        var service = new OptimizationService(session, method);
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var queued = service.Queue(OptimizationValidator.BuildPreview(session, method, Request(water, pts, OptimizationValidator.BuildDefaultConstraints(), session)
            with { Variables = definition.Variables }), "rule");
        foreach (var (rule, code, words) in new (OptimizationStiffnessRule?, string, string)[]
        {
            (null, "OPT-STIFFNESS-RULE-MISSING", "This optimization was queued by an older version and does not record its stiffness rule. Queue it again as a new optimization to run it."),
            (Limit(5.0) with { LaminateId = "e-glass-40" }, "OPT-STIFFNESS-BASIS", "This optimization states its stiffness limit for monolithic_spar in e-glass-40. This version sizes only monolithic_spar in ud-sm-carbon-135, so it does not run it."),
            (Limit(5.0) with { Construction = "skin_over_core" }, "OPT-STIFFNESS-BASIS", "This optimization states its stiffness limit for skin_over_core in ud-sm-carbon-135. This version sizes only monolithic_spar in ud-sm-carbon-135, so it does not run it.")
        })
        {
            var record = WithRule(queued, rule) with { Id = Guid.NewGuid().ToString("D"), SeriesId = Guid.NewGuid().ToString("D") };
            session.RecordOptimization(record);
            try
            {
                service.RunAsync(record.Id).GetAwaiter().GetResult();
                throw new Exception($"{code}: the run went ahead");
            }
            catch (ContractError ex) when (ex.Code == code) { Require(ex.Reason == words, $"{code}: '{ex.Reason}'"); }
            Require(session.ReadOptimizations().Single(o => o.Experiment.Id == record.Id).Experiment.Evaluations.Count == 0, $"{code}: nothing is evaluated");
        }
    }

    /// <summary>OP r2b check 11 and the words of the structures lens: the setup, the basis note, and a record whose start cannot be derived.</summary>
    private static void T_Fr204_LimitWords()
    {
        using var session = new AuthoringSession();
        var method = new ProductWingMethod();
        var preview = TaperedPreview(session, method, 0.5, freeThickness: true);
        const string setup = " The starting wing bends 0.09 % in this estimate; your limit is 0.5 %. A design may bend up to the limit. Thickness is free. Under this limit it may fall to its floor. Individual sections may become thinner even when tip deflection stays unchanged.";
        Require(preview.CanQueue && preview.TierEnvelopeNote.EndsWith(setup, StringComparison.Ordinal), $"the setup shows the start beside the limit: '{preview.TierEnvelopeNote}'");
        Require(!preview.TierEnvelopeNote.Contains("than the starting wing under the same load is not returned", StringComparison.Ordinal), "COPY-1165 is not said under a stated limit");
        using var other = new AuthoringSession();
        Require(TaperedPreview(other, method, 0.5).TierEnvelopeNote.EndsWith("A design may bend up to the limit.", StringComparison.Ordinal), "with thickness frozen nothing is said of it");

        var queued = new OptimizationService(session, method).Queue(preview, "words");
        string Words(string start) => $" Stiffness limit: a design that bends more than 0.5 % of the semispan at the tip is not returned (beam estimate: solid section, standard unidirectional carbon, a fixed load of 882.9 N spread as an ellipse). {start} A person gave this limit for the run; the tool did not choose it and does not judge it. It replaces the comparison with the starting wing, so a design may bend more than the starting wing. A high limit may exclude no design. Individual sections may become thinner even when tip deflection stays unchanged. Structure: not assessed.";
        string basis = OptimizationProjection.BuildPareto(queued, null, session.AcceptedSourceOf).BasisNote;
        Require(basis.EndsWith(Words("The starting wing bends 0.09 % in the same estimate."), StringComparison.Ordinal), $"the basis note: '{basis}'");
        string without = OptimizationProjection.BuildPareto(queued, null, _ => null).BasisNote;
        Require(without.EndsWith(Words("The starting wing's value in this estimate is not recorded."), StringComparison.Ordinal), $"no source, no value: '{without}'");

        // A limit stated for another laminate has no meaning here, so none of its words stand: neither in the basis note nor in the run line.
        var glass = WithRule(queued, Limit(0.5) with { LaminateId = "e-glass-40" });
        const string other40 = "This optimization states its stiffness limit for monolithic_spar in e-glass-40. This version sizes only monolithic_spar in ud-sm-carbon-135, so it does not run it.";
        string foreign = OptimizationProjection.BuildPareto(glass, null, session.AcceptedSourceOf).BasisNote;
        Require(foreign.EndsWith($" {other40} Structure: not assessed.", StringComparison.Ordinal) && !foreign.Contains("standard unidirectional carbon", StringComparison.Ordinal), $"another laminate: '{foreign}'");
        string? line = OptimizationCopy.NotJudgedStatement(glass);
        Require(line == $"{OptimizationCopy.BendingNotJudgedStatement} {other40}", $"and in the run line: '{line}'");

        string Shown(double start, double limit) => OptimizationCopy.LimitPreviewStatement(start, limit, false).Split(' ')[4];
        foreach (var (start, limit, shown) in new[] { (1.4811290080069264, 2.0, "1.49"), (1.48, 2.0, "1.48"), (1.10, 1.10, "1.10"), (1.4811290080069264, 1.485, "1.482"), (0.0012, 2.0, "0.01") })
            Require(Shown(start, limit) == shown, $"{start} beside {limit} shows {shown}: {Shown(start, limit)}");
        Require(double.Parse(Shown(1.4811290080069264, 1.4811290080069264), System.Globalization.CultureInfo.InvariantCulture) >= 1.4811290080069264, "never less than the wing");
    }

    private static void T_Opt02_SinglePointAndDrela()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var method = FastVlmMethod();
        var (defaultPts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var vars = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source);

        // Single-point objective MUST refuse with exact Spec A5.9 fixed string (Mutant M2).
        var singlePt = new[] { defaultPts[0] };
        var singleReq = new OptimizationDraftRequest(
            "Single pt", SweepRecords.TierVlmStrip, water, singlePt,
            [new OptimizationObjectiveTerm(singlePt[0].Id, OptimizationRecords.MetricDragRatio, 1.0, "basis")],
            OptimizationValidator.BuildDefaultConstraints(), vars, "nominal", 10, 30.0, 7);
        var singlePreview = OptimizationValidator.BuildPreview(session, method, singleReq);
        Require(!singlePreview.CanQueue, "single-point must be refused");
        Require(singlePreview.RefusalCode == OptimizationValidator.SinglePointCode, "code OPT-SINGLE-POINT");
        Require(singlePreview.RefusalMessage == OptimizationCopy.SinglePointRefusal, "exact A5.9 single-point string");

        // Multipoint admitted; Drela undersampled advisory fires when 8 * points < freeVars.
        var allControls = FoilSource.MasterCurveControls(session.Snapshot().Source)
            .Where(c => c.Channel is "twist" or "leading" or "trailing" or "dihedral")
            .Take(17)
            .Select(c => new OptimizationVariable($"{c.Channel}:{c.VertexId}", c.Channel, c.VertexId,
                c.Value, c.Value - 0.01, c.Value + 0.01, Frozen: false))
            .ToArray();
        var undersampledReq = new OptimizationDraftRequest(
            "Undersampled", SweepRecords.TierEstimator, water, defaultPts,
            OptimizationValidator.BuildDefaultObjectives(defaultPts),
            OptimizationValidator.BuildDefaultConstraints(), allControls, "nominal", 10, 30.0, 7);
        var usPreview = OptimizationValidator.BuildPreview(session, method, undersampledReq);
        Require(usPreview.CanQueue, "undersampled is advisory, not a block");
        Require(usPreview.AdvisoryCode == OptimizationValidator.UndersampledCode, "optimize.undersampled advisory fires");
    }

    private static void T_Opt03_FrozenThickness()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var defaultVars = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source);

        // Default thickness controls MUST be frozen.
        var thickVars = defaultVars.Where(v => v.Channel == "thickness").ToArray();
        Require(thickVars.Length > 0 && thickVars.All(v => v.Frozen), "thickness controls default to Frozen=true");

        // Unfreezing thickness WITHOUT structural proxy MUST fail with exact Spec A5.9 fixed string (Mutant M3).
        var unfrozen = defaultVars.Select(v => v.Channel == "thickness" ? v with { Frozen = false } : v).ToArray();
        var noProxyReq = new OptimizationDraftRequest(
            "No proxy", SweepRecords.TierVlmStrip, water, pts,
            OptimizationValidator.BuildDefaultObjectives(pts),
            OptimizationValidator.BuildDefaultConstraints(includeRootBendingProxy: false),
            unfrozen, "nominal", 10, 30.0, 7);
        var refused = OptimizationValidator.BuildPreview(session, method, noProxyReq);
        Require(!refused.CanQueue && refused.RefusalCode == OptimizationValidator.FrozenThicknessCode, "unfrozen thickness refused");
        Require(refused.RefusalMessage == OptimizationCopy.FrozenThicknessRefusal, "exact A5.9 frozen-thickness string");

        // Adding structural proxy M_root admits unfrozen thickness cleanly.
        var withProxyReq = noProxyReq with { Constraints = OptimizationValidator.BuildDefaultConstraints(includeRootBendingProxy: true) };
        var admitted = OptimizationValidator.BuildPreview(session, method, withProxyReq);
        Require(admitted.CanQueue, "structural proxy admits unfrozen thickness");
    }

    private static void T_Opt05_DeterministicVlmAndAcav()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));

        static OptimizationRunOutcome RunOnce(IWingMethod m, int seed)
        {
            using var session = new AuthoringSession();
            OpenExample(session);
            var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
            var vars = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source)
                .Select((v, i) => i == 0 ? v with { Frozen = false } : v with { Frozen = true })
                .ToArray();
            var req = new OptimizationDraftRequest(
                "VLM opt", SweepRecords.TierVlmStrip, water, pts,
                OptimizationValidator.BuildDefaultObjectives(pts),
                OptimizationValidator.BuildDefaultConstraints(), vars, "nominal", 6, 60.0, seed);
            var preview = OptimizationValidator.BuildPreview(session, m, req);
            Require(preview.CanQueue, $"preview refused: {preview.RefusalMessage}");
            var svc = new OptimizationService(session, m);
            var queued = svc.Queue(preview, "VLM opt");
            return svc.RunAsync(queued.Id).GetAwaiter().GetResult();
        }

        var r1 = RunOnce(method, seed: 42);
        var r2 = RunOnce(method, seed: 42);

        var start = r1.Experiment.Evaluations[0];
        Require(r1.EvaluationsRun == 6 && r2.EvaluationsRun == 6, $"expected 6 evals, got {r1.EvaluationsRun} ({r1.TerminationReason}; starting wing {start.RefusalCode}: {string.Join(", ", start.PointMetrics.Select(p => $"{p.PointId} {p.RefusalCode ?? "ok"}"))})");
        // P0-A2 regression guard: unlocked default variables must produce >= 2 genuinely distinct feasible evaluations (never only baseline eval 0).
        Require(r1.FeasibleCount >= 2, $"expected >= 2 feasible evaluations on unlocked variables, got {r1.FeasibleCount}");
        string baseHash = r1.Experiment.Evaluations[0].SurfaceHash!;
        Require(r1.Experiment.Evaluations.Any(e => e.EvaluationIndex > 0 && e.Feasible && e.SurfaceHash != baseHash),
            "at least one perturbed evaluation (index > 0) must be feasible with a distinct SurfaceHash");
        Require(r1.CandidateCount >= 1, "at least 1 Pareto candidate designated");
        var rungCandidate = r1.Experiment.Candidates[0];
        Require(rungCandidate.LadderRung == "vlm-strip-searched", $"the rung names the check that ran: {rungCandidate.LadderRung}");
        Require(OptimizationCopy.LadderRungLabel(rungCandidate.LadderRung) == "vlm-strip-searched (by the search itself; not re-checked)"
            && OptimizationCopy.LadderRungLabel("vlm-checked") == OptimizationCopy.LadderRungLabel(rungCandidate.LadderRung), "and no rung number it did not earn, for old and new records");

        // P1-A3 regression guard: re-running an already executed optimization refuses with OPT-ALREADY-RUN.
        using (var rerunSession = new AuthoringSession())
        {
            rerunSession.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
            var (pts2, _, water2) = OptimizationValidator.BuildDefaultOperatingPoints(rerunSession);
            var vars2 = OptimizationValidator.BuildDefaultVariables(rerunSession.Snapshot().Source);
            var req2 = new OptimizationDraftRequest("Rerun check", SweepRecords.TierEstimator, water2, pts2,
                OptimizationValidator.BuildDefaultObjectives(pts2), OptimizationValidator.BuildDefaultConstraints(), vars2, "nominal", 3, 30.0, 5);
            var prev2 = OptimizationValidator.BuildPreview(rerunSession, method, req2);
            var svc2 = new OptimizationService(rerunSession, method);
            var q2 = svc2.Queue(prev2, "Rerun check");
            _ = svc2.RunAsync(q2.Id).GetAwaiter().GetResult();
            bool threwAlreadyRun = false;
            try { _ = svc2.RunAsync(q2.Id).GetAwaiter().GetResult(); }
            catch (ContractError ex) when (ex.Code == "OPT-ALREADY-RUN") { threwAlreadyRun = true; }
            Require(threwAlreadyRun, "re-running an executed optimization must fail with OPT-ALREADY-RUN");
        }

        // Bit-identical determinism across runs with same seed.
        for (int i = 0; i < r1.EvaluationsRun; i++)
        {
            var e1 = r1.Experiment.Evaluations[i];
            var e2 = r2.Experiment.Evaluations[i];
            Require(e1.SurfaceHash == e2.SurfaceHash && e1.Feasible == e2.Feasible, $"eval {i} deterministic");
            if (e1.ObjectiveScalar.HasValue)
                Require(Math.Abs(e1.ObjectiveScalar.Value - e2.ObjectiveScalar!.Value) <= 1e-12, $"eval {i} objective parity");
        }

        // Verify Garg (2017) A_cav is computed alongside -Cp_min and carries exact provenance.
        var baseEval = r1.Experiment.Evaluations[0];
        Require(baseEval.MaxCavitationArea.HasValue && baseEval.MaxSuctionNegCp.HasValue && baseEval.MinCriticalSpeedMps.HasValue,
            "VLM eval computes A_cav, -Cp_min, and V_cav,min");
        var pareto = OptimizationProjection.BuildPareto(r1.Experiment);
        Require(pareto.BasisNote.Contains(OptimizationCopy.CavitationAreaBasis, StringComparison.Ordinal),
            "Pareto basis discloses A_cav provenance");
        Require(pareto.Frontier.Count == r1.CandidateCount, "Pareto frontier matches candidate count");
        var parallel = OptimizationProjection.BuildParallelCoords(r1.Experiment);
        Require(parallel.Axes.Count >= 4 && parallel.Rows.Count == r1.FeasibleCount, "Parallel coords populated");
    }

    private static void T_Opt05_InfeasibleNeverZero()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var snap = session.Snapshot();
        var tipTe = FoilSource.MasterCurveControls(snap.Source).Last(c => c.Channel == "trailing");
        var vars = new[]
        {
            new OptimizationVariable($"trailing:{tipTe.VertexId}", "trailing", tipTe.VertexId,
                tipTe.Value, tipTe.Value - 0.5, tipTe.Value + 0.1, Frozen: false)
        };
        var req = new OptimizationDraftRequest(
            "Infeasible test", SweepRecords.TierEstimator, water, pts,
            OptimizationValidator.BuildDefaultObjectives(pts),
            OptimizationValidator.BuildDefaultConstraints(), vars, "nominal", 4, 30.0, 1);
        var preview = OptimizationValidator.BuildPreview(session, method, req);
        Require(preview.CanQueue && preview.Definition is not null, "preview valid");

        var engine = new OptimizationEngine(method);
        // Push trailing edge past leading edge (crossing rails / sub-floor tip chord) -> MUST be Feasible=false, ObjectiveScalar=null (Mutant M4).
        var (eval, _) = engine.EvaluateVector(1, snap.Source, preview.Definition!, [tipTe.Value - 0.4], null, null, null);
        Require(!eval.Feasible, "crossing/sub-floor tip perturbation must be infeasible");
        Require(eval.ObjectiveScalar is null, "infeasible design must NEVER be scored as 0");
        Require(!string.IsNullOrWhiteSpace(eval.RefusalCode), "infeasible design records refusal code");
    }

    private static void T_Opt06_CancelPreservesPartial()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var vars = OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source);
        var req = new OptimizationDraftRequest(
            "Cancel opt", SweepRecords.TierEstimator, water, pts,
            OptimizationValidator.BuildDefaultObjectives(pts),
            OptimizationValidator.BuildDefaultConstraints(), vars, "nominal", 40, 60.0, 9);
        var preview = OptimizationValidator.BuildPreview(session, method, req);
        var svc = new OptimizationService(session, method);
        var queued = svc.Queue(preview, "Cancel opt");

        using var cts = new CancellationTokenSource();
        var progress = new Progress<OptimizationProgress>(p =>
        {
            if (p.EvaluationsDone >= 3) cts.Cancel();
        });
        // Use synchronous callback through a wrapper IProgress so cancellation fires immediately on eval 3.
        var syncProgress = new SyncProgress<OptimizationProgress>(p =>
        {
            if (p.EvaluationsDone >= 3) cts.Cancel();
        });
        var outcome = svc.RunAsync(queued.Id, cts.Token, syncProgress).GetAwaiter().GetResult();
        Require(outcome.Cancelled, "run reports Cancelled=true");
        Require(outcome.TerminationReason == "cancelled", "termination reason is cancelled");
        Require(outcome.EvaluationsRun is >= 3 and < 40, $"stopped early at {outcome.EvaluationsRun}");
        Require(outcome.CandidateCount >= 1, "partial Pareto candidates preserved on cancel");
        Require(outcome.Experiment.Events.Any(e => e.Kind == OptimizationEventKind.CancelRequested), "CancelRequested recorded");
    }

    /// <summary>FR-088. At 25 knots the default wing is above the section data's Reynolds range on every strip: its drag is not known, so the
    /// point is refused by name. The engine once took the induced drag alone and called the design feasible.</summary>
    private static void T_Fr088_NoSectionDrag()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var fast = pts[1] with { Id = "P25", Label = "25 kn", SpeedMetersPerSecond = 25 * DisciplinePresets.KnotsToMps };
        var preview = VlmPreview(session, method, water, [pts[0], fast], OptimizationValidator.BuildDefaultConstraints());
        var engine = new OptimizationEngine(method);
        var (eval, _) = engine.EvaluateVector(0, session.Snapshot().Source, preview.Definition!, preview.Definition!.Variables.Select(v => v.BaselineValue).ToArray(), null, null, null);
        var point = eval.PointMetrics.Single(p => p.PointId == "P25");
        Require(!point.Feasible, $"a point without section drag is refused, not ranked on {point.DragN} N of induced drag");
        Require(point.RefusalCode == OptimizationEngine.SectionDragMissingCode, $"by name: {point.RefusalCode}");
        Require(!eval.Feasible && eval.ObjectiveScalar is null, "and the design with it");
    }

    /// <summary>FR-088. A starting wing that fails a point or a limit leaves nothing to compare with: its drag sets the scale and its bending the
    /// limit. The search stops there and says why, instead of scoring every design 1.0.</summary>
    private static void T_Fr088_StartingWingFails()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var fast = pts[1] with { Id = "P25", Label = "25 kn", SpeedMetersPerSecond = 25 * DisciplinePresets.KnotsToMps };
        var preview = VlmPreview(session, method, water, [pts[0], fast], OptimizationValidator.BuildDefaultConstraints());
        var result = new OptimizationEngine(method).Run(session.Snapshot().Source, preview.Definition!);
        Require(!result.Evaluations[0].Feasible, "the starting wing fails at 25 knots");
        Require(result.Evaluations.Count == 1, $"no design is tried against it: {result.Evaluations.Count} evaluations");
        Require(result.TerminationReason == OptimizationEngine.StartingWingFailsReason, $"and the search says why: {result.TerminationReason}");
        Require(result.Candidates.Count == 0, "with no candidate");
        Require(OptimizationCopy.TerminationLabel(result.TerminationReason) != result.TerminationReason, "in words");
    }

    /// <summary>FR-088, FR-092. The example wing's section is not NACA 0012, the one section with a sourced maximum lift, so a stall margin
    /// on it is refused by name, where it was once accepted and ignored. The Estimator has no strips to judge one on.</summary>
    private static void T_Fr088_StallMargin()
    {
        using var session = new AuthoringSession();
        OpenExample(session);
        var method = FastVlmMethod();
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        var stall = new OptimizationConstraintRow("stall", OptimizationRecords.ConstraintStallMargin, 0.15, "fraction of Cl_max", "test");
        var constraints = OptimizationValidator.BuildDefaultConstraints().Append(stall).ToArray();
        var preview = OptimizationValidator.BuildPreview(session, method, Request(water, pts, constraints, session));
        Require(!preview.CanQueue && preview.RefusalCode == SectionMaxLift.UnsourcedCode, $"the setup is refused: {preview.RefusalCode}");
        Require(preview.RefusalMessage == OptimizationCopy.StallUnsourcedRefusal, "in words");
        var estimator = OptimizationValidator.BuildPreview(session, method, Request(water, pts, constraints, session) with { Tier = SweepRecords.TierEstimator });
        Require(!estimator.CanQueue && estimator.RefusalCode == OptimizationValidator.StallUnmodelledCode, $"the Estimator setup is refused: {estimator.RefusalCode}");
        Require(estimator.RefusalMessage == OptimizationCopy.StallNeedsStripsRefusal, "in words");
        // A definition read from a file never went through the preview: the engine refuses it too.
        var admitted = VlmPreview(session, method, water, pts, OptimizationValidator.BuildDefaultConstraints()).Definition!;
        var (eval, _) = new OptimizationEngine(method).EvaluateVector(0, session.Snapshot().Source, admitted with { Constraints = constraints },
            admitted.Variables.Select(v => v.BaselineValue).ToArray(), null, null, null);
        Require(!eval.Feasible && eval.RefusalCode == SectionMaxLift.UnsourcedCode, $"the engine too: {eval.RefusalCode}");
        var (estEval, _) = new OptimizationEngine(method).EvaluateVector(0, session.Snapshot().Source,
            admitted with { Constraints = constraints, Tier = SweepRecords.TierEstimator }, admitted.Variables.Select(v => v.BaselineValue).ToArray(), null, null, null);
        Require(!estEval.Feasible && estEval.RefusalCode == OptimizationValidator.StallUnmodelledCode, $"and in the Estimator tier: {estEval.RefusalCode}");
    }

    /// <summary>The example wing: a constant 120 mm chord, inside the section data from 6.5 to 9.5 m/s. The default new wing's tip strips are
    /// below its Reynolds range at every speed, so it has no section drag in this tier.</summary>
    private static void OpenExample(AuthoringSession session) =>
        session.Open(FoilSource.MaterializeIds(FoilSource.Parse(File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "examples", "foildsl", "foil-basic.foil")))), Guid.NewGuid().ToString("D"), false);

    internal static AuthoringSession OpenedExample()
    {
        var session = new AuthoringSession();
        OpenExample(session);
        return session;
    }

    internal static OptimizationPreview ExamplePreview(AuthoringSession session, IWingMethod method)
    {
        var (pts, _, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
        return VlmPreview(session, method, water, pts, OptimizationValidator.BuildDefaultConstraints());
    }

    private static OptimizationDraftRequest Request(WaterRecord water, IReadOnlyList<OptimizationOperatingPoint> pts,
        IReadOnlyList<OptimizationConstraintRow> constraints, AuthoringSession session) =>
        new("FR-088", SweepRecords.TierVlmStrip, water, pts, OptimizationValidator.BuildDefaultObjectives(pts), constraints,
            OptimizationValidator.BuildDefaultVariables(session.Snapshot().Source).Select((v, i) => i == 0 ? v with { Frozen = false } : v with { Frozen = true }).ToArray(),
            "nominal", 6, 60.0, 3);

    private static OptimizationPreview VlmPreview(AuthoringSession session, IWingMethod method, WaterRecord water,
        IReadOnlyList<OptimizationOperatingPoint> pts, IReadOnlyList<OptimizationConstraintRow> constraints)
    {
        var preview = OptimizationValidator.BuildPreview(session, method, Request(water, pts, constraints, session));
        Require(preview.CanQueue && preview.Definition is not null, $"preview refused: {preview.RefusalMessage}");
        return preview;
    }

    private sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static IWingMethod FastVlmMethod() =>
        new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
}
