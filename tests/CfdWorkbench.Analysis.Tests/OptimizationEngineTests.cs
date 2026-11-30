using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;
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
            session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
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

        Require(r1.EvaluationsRun == 6 && r2.EvaluationsRun == 6, $"expected 6 evals, got {r1.EvaluationsRun}");
        // P0-A2 regression guard: unlocked default variables must produce >= 2 genuinely distinct feasible evaluations (never only baseline eval 0).
        Require(r1.FeasibleCount >= 2, $"expected >= 2 feasible evaluations on unlocked variables, got {r1.FeasibleCount}");
        string baseHash = r1.Experiment.Evaluations[0].SurfaceHash!;
        Require(r1.Experiment.Evaluations.Any(e => e.EvaluationIndex > 0 && e.Feasible && e.SurfaceHash != baseHash),
            "at least one perturbed evaluation (index > 0) must be feasible with a distinct SurfaceHash");
        Require(r1.CandidateCount >= 1, "at least 1 Pareto candidate designated");
        Require(r1.Experiment.Candidates[0].LadderRung == OptimizationRecords.LadderRungVlmChecked, "COMMIT-01 vlm-checked rung");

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
