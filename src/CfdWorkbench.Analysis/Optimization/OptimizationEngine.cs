using System.Diagnostics;
using System.Globalization;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Optimization;

public sealed record OptimizationSearchResult(
    IReadOnlyList<OptimizationEvaluation> Evaluations,
    IReadOnlyList<OptimizationCandidate> Candidates,
    string TerminationReason,
    bool Cancelled,
    double WallMs);

/// <summary>
/// Seeded deterministic gradient-free multipoint optimizer (Latin-Hypercube + Hooke-Jeeves pattern search)
/// over VLM + strip or Estimator tiers.
/// Strictly uses Core FoilSource.PatchControlValues + Geometry.Assess + Placement.Sections (ADR-0010 single authority),
/// solves alpha per point to RequiredLoadN (ANA-05), computes Garg (2017) A_cav (k=10) alongside -Cp_min,
/// enforces structural proxy constraints, marks non-computable designs infeasible (never zero), and extracts
/// Pareto-non-dominated COMMIT-01 candidates.
/// </summary>
public sealed class OptimizationEngine
{
    /// <summary>A point where no strip envelope has section drag: the section data's Reynolds number or angle range is left (FR-088).</summary>
    public const string SectionDragMissingCode = "OPT-SECTION-DRAG-MISSING";
    /// <summary>The starting wing failed a point or a limit, so no design is compared with it (FR-088).</summary>
    public const string StartingWingFailsReason = "starting-wing-fails";
    /// <summary>Under the stiffness screen, a design whose tip deflects more than the starting wing's at 1g (FR-204).</summary>
    public const string StiffnessDeflectionCode = "OPT-STIFFNESS-DEFLECTION";
    // Both sizings use this laminate. Deflection scales as load over modulus, the same for the design and the starting wing, so the
    // comparison between them does not depend on either number.
    private const string SizingLaminateId = "ud-sm-carbon-135";
    // Floating-point rounding only: the starting wing patched with its own values must not read as softer than itself.
    private const double SizingRounding = 1e-9;
    // One angle limit for the optimizer and /solve (Ruling 333 change 5): a load that needs more is refused, since the lattice has no stall.
    private const double FindAlphaLowerDeg = StudioSolvePlan.MinHoldAlphaDeg;
    private const double FindAlphaUpperDeg = StudioSolvePlan.MaxHoldAlphaDeg;
    private const double StepFloor = 1e-4;
    private const int PanelCountForCavArea = 100;

    private readonly IWingMethod method;

    /// <summary>The stiffness sizing (ADR-0017); a test replaces it to make a design that the sizing refuses.</summary>
    internal Func<byte[], StiffnessSpecInput, StiffnessSizingResult> Size { get; init; } = StiffnessSizingEngine.Evaluate;

    public OptimizationEngine(IWingMethod method)
    {
        ArgumentNullException.ThrowIfNull(method);
        this.method = method;
    }

    public OptimizationSearchResult Run(
        byte[] baselineSource,
        OptimizationDefinition definition,
        Action<OptimizationEvaluation>? onEvaluation = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(baselineSource);
        ArgumentNullException.ThrowIfNull(definition);

        var totalSw = Stopwatch.StartNew();
        var evaluations = new List<OptimizationEvaluation>(definition.MaxEvaluations);
        var sourceByEval = new Dictionary<int, byte[]>();

        int dim = definition.Variables.Count;
        var freeIndices = new List<int>();
        for (int i = 0; i < dim; i++)
        {
            if (!definition.Variables[i].Frozen) freeIndices.Add(i);
        }

        double[] baselineVec = definition.Variables.Select(v => v.BaselineValue).ToArray();
        Dictionary<string, double>? baselineDragByPoint = null;
        double? baselineRootMoment = null;
        double? baselineIntMoment = null;
        var baselineSizing = BaselineSizing(baselineSource, definition);

        bool cancelled = false;
        string terminationReason = "budget-exhausted";

        OptimizationEvaluation EvaluateNext(double[] vec)
        {
            int idx = evaluations.Count;
            var (eval, bytes) = Evaluate(
                idx,
                baselineSource,
                definition,
                vec,
                baselineDragByPoint,
                baselineRootMoment,
                baselineIntMoment,
                baselineSizing,
                cancellation);
            evaluations.Add(eval);
            if (bytes is not null) sourceByEval[idx] = bytes;
            onEvaluation?.Invoke(eval);
            return eval;
        }

        bool BudgetExhausted() =>
            evaluations.Count >= definition.MaxEvaluations ||
            totalSw.Elapsed.TotalSeconds >= definition.WallBudgetSeconds;

        try
        {
            // Evaluation 0: baseline x0 establishes reference drag D_k(x0) and baseline structural proxies.
            var baseEval = EvaluateNext(baselineVec);
            // Its drag is each point's scale and its bending the structural limit: without them every design would score 1.0.
            bool searching = baseEval.Feasible;
            if (searching)
            {
                baselineDragByPoint = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var pm in baseEval.PointMetrics)
                {
                    if (pm.DragN is > 0) baselineDragByPoint[pm.PointId] = pm.DragN.Value;
                }
                baselineRootMoment = baseEval.RootBendingMomentNm;
                baselineIntMoment = baseEval.IntegratedBendingMomentNm;

                // Recompute baseline objective cleanly as exact 1.0 for drag-ratio terms.
                var normalizedBase = RecomputeObjectiveWithBaseline(baseEval, definition, baselineDragByPoint);
                evaluations[0] = normalizedBase;
            }

            double[] bestVec = baselineVec.ToArray();
            double bestScore = ScoreForSearch(evaluations[0]);

            // Phase 1: Deterministic seeded Latin-Hypercube exploration inside [LowerBound, UpperBound].
            var rng = new Random(definition.Seed);
            int lhsBudget = Math.Min(Math.Max(2, freeIndices.Count + 1), Math.Max(1, (definition.MaxEvaluations - 1) / 3));
            if (searching && freeIndices.Count > 0 && !BudgetExhausted())
            {
                // Stratified permutation per free dimension.
                var perms = new int[freeIndices.Count][];
                for (int d = 0; d < freeIndices.Count; d++)
                {
                    perms[d] = Enumerable.Range(0, lhsBudget).ToArray();
                    for (int k = lhsBudget - 1; k > 0; k--)
                    {
                        int swap = rng.Next(k + 1);
                        (perms[d][k], perms[d][swap]) = (perms[d][swap], perms[d][k]);
                    }
                }

                for (int s = 0; s < lhsBudget && !BudgetExhausted(); s++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    double[] probe = baselineVec.ToArray();
                    for (int d = 0; d < freeIndices.Count; d++)
                    {
                        int vi = freeIndices[d];
                        var vdef = definition.Variables[vi];
                        double u = (perms[d][s] + rng.NextDouble()) / lhsBudget;
                        probe[vi] = Clamp(vdef.LowerBound + u * (vdef.UpperBound - vdef.LowerBound), vdef.LowerBound, vdef.UpperBound);
                    }
                    var ev = EvaluateNext(probe);
                    double sc = ScoreForSearch(ev);
                    if (sc < bestScore)
                    {
                        bestScore = sc;
                        bestVec = probe;
                    }
                }
            }

            // Phase 2: Deterministic coordinate pattern search (Hooke-Jeeves) with strictly decreasing step floor.
            double stepFrac = 0.25;
            while (searching && !BudgetExhausted() && stepFrac >= StepFloor && freeIndices.Count > 0)
            {
                cancellation.ThrowIfCancellationRequested();
                bool improved = false;
                double[] candidateVec = bestVec.ToArray();

                foreach (int vi in freeIndices)
                {
                    if (BudgetExhausted()) break;
                    cancellation.ThrowIfCancellationRequested();
                    var vdef = definition.Variables[vi];
                    double span = vdef.UpperBound - vdef.LowerBound;
                    double delta = span * stepFrac;
                    if (!(delta > 0)) continue;

                    double orig = candidateVec[vi];
                    double bestAxisVal = orig;
                    foreach (double dir in new[] { 1.0, -1.0 })
                    {
                        if (BudgetExhausted()) break;
                        double trialVal = Clamp(orig + dir * delta, vdef.LowerBound, vdef.UpperBound);
                        if (Math.Abs(trialVal - orig) <= 1e-12) continue;

                        double[] probe = candidateVec.ToArray();
                        probe[vi] = trialVal;
                        var ev = EvaluateNext(probe);
                        double sc = ScoreForSearch(ev);
                        if (sc < bestScore - 1e-9)
                        {
                            bestScore = sc;
                            bestAxisVal = trialVal;
                            improved = true;
                        }
                    }
                    candidateVec[vi] = bestAxisVal;
                }

                if (improved)
                {
                    // Pattern extrapolation step along successful move direction.
                    double[] patternProbe = new double[dim];
                    bool moved = false;
                    for (int i = 0; i < dim; i++)
                    {
                        var vdef = definition.Variables[i];
                        double extrap = Clamp(2.0 * candidateVec[i] - bestVec[i], vdef.LowerBound, vdef.UpperBound);
                        patternProbe[i] = extrap;
                        if (Math.Abs(extrap - candidateVec[i]) > 1e-12) moved = true;
                    }
                    bestVec = candidateVec;
                    if (moved && !BudgetExhausted())
                    {
                        cancellation.ThrowIfCancellationRequested();
                        var ev = EvaluateNext(patternProbe);
                        double sc = ScoreForSearch(ev);
                        if (sc < bestScore - 1e-9)
                        {
                            bestScore = sc;
                            bestVec = patternProbe;
                        }
                    }
                }
                else
                {
                    stepFrac *= 0.5;
                }
            }

            if (!searching)
                terminationReason = StartingWingFailsReason;
            else if (stepFrac < StepFloor)
                terminationReason = "converged";
            else if (totalSw.Elapsed.TotalSeconds >= definition.WallBudgetSeconds)
                terminationReason = "wall-budget-exhausted";
            else
                terminationReason = "budget-exhausted";
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            terminationReason = "cancelled";
        }

        totalSw.Stop();
        var candidates = ExtractParetoCandidates(evaluations, sourceByEval, definition, terminationReason);
        return new OptimizationSearchResult(evaluations, candidates, terminationReason, cancelled, totalSw.Elapsed.TotalMilliseconds);
    }

    public (OptimizationEvaluation Evaluation, byte[]? PatchedSource) EvaluateVector(
        int evaluationIndex,
        byte[] baselineSource,
        OptimizationDefinition definition,
        IReadOnlyList<double> vector,
        IReadOnlyDictionary<string, double>? baselineDragByPoint,
        double? baselineRootMomentNm,
        double? baselineIntegratedMomentNm,
        CancellationToken cancellation = default) =>
        Evaluate(evaluationIndex, baselineSource, definition, vector, baselineDragByPoint, baselineRootMomentNm,
            baselineIntegratedMomentNm, BaselineSizing(baselineSource, definition), cancellation);

    /// <summary>The starting wing's sizing, made at the first design that needs it and then kept: a run sizes it once.</summary>
    private Lazy<(double? Percent, string? RefusalCode)> BaselineSizing(byte[] baselineSource, OptimizationDefinition definition) =>
        new(() => TipDeflection(baselineSource, definition));

    /// <summary>The 1g tip deflection of one design in percent of semispan (a stiffness sizing, nothing about strength), or the
    /// sizing engine's refusal code.</summary>
    private (double? Percent, string? RefusalCode) TipDeflection(byte[] source, OptimizationDefinition definition)
    {
        var spec = new StiffnessSpecInput(StiffnessConstructions.MonolithicSpar, SizingLaminateId, 0.0,
            definition.OperatingPoints.Max(p => p.RequiredLoadN));
        try { return (Size(source, spec).OneG.TipDeflectionPercentSemispan, null); }
        catch (ContractError ex) { return (null, ex.Code); }
    }

    private (OptimizationEvaluation Evaluation, byte[]? PatchedSource) Evaluate(
        int evaluationIndex,
        byte[] baselineSource,
        OptimizationDefinition definition,
        IReadOnlyList<double> vector,
        IReadOnlyDictionary<string, double>? baselineDragByPoint,
        double? baselineRootMomentNm,
        double? baselineIntegratedMomentNm,
        Lazy<(double? Percent, string? RefusalCode)> baselineSizing,
        CancellationToken cancellation)
    {
        var sw = Stopwatch.StartNew();
        cancellation.ThrowIfCancellationRequested();

        // The Estimator tier has no strips, so a stall margin cannot be judged there; a definition read from a file never went through the
        // preview (FR-088). The VLM + strip tier judges it on every strip against a sourced maximum lift (FR-092).
        var stallRow = definition.Constraints.FirstOrDefault(c => c.Kind == OptimizationRecords.ConstraintStallMargin);
        if (stallRow is not null && definition.Tier == SweepRecords.TierEstimator)
            return (Infeasible(evaluationIndex, vector, null, OptimizationValidator.StallUnmodelledCode, sw.Elapsed.TotalMilliseconds), null);
        if (stallRow is not null && !OptimizationValidator.StallMarginInRange(stallRow.Limit))
            return (Infeasible(evaluationIndex, vector, null, OptimizationValidator.StallMarginRangeCode, sw.Elapsed.TotalMilliseconds), null);
        // Ruling 334 T3-4: the same for a bending limit the designer stated; the default one is not judged here, and the result says so.
        if (definition.Tier == SweepRecords.TierEstimator && definition.Constraints.Any(OptimizationValidator.IsStatedBendingRow))
            return (Infeasible(evaluationIndex, vector, null, OptimizationValidator.StructuralUnmodelledCode, sw.Elapsed.TotalMilliseconds), null);

        // 1. Patch FoilDSL through Core's single geometry authority (ADR-0010).
        var edits = new List<(string Channel, string VertexId, double Value)>(definition.Variables.Count);
        for (int i = 0; i < definition.Variables.Count; i++)
        {
            var v = definition.Variables[i];
            if (!v.Frozen) edits.Add((v.Channel, v.VertexId, vector[i]));
        }

        byte[] patched;
        try
        {
            patched = edits.Count == 0 ? baselineSource : FoilSource.PatchControlValues(baselineSource, edits);
        }
        catch (ContractError ex)
        {
            sw.Stop();
            return (Infeasible(evaluationIndex, vector, null, ex.Code, sw.Elapsed.TotalMilliseconds), null);
        }

        var parsed = FoilSource.Parse(patched);
        if (!parsed.IsParsed || parsed.SurfaceHash is null)
        {
            sw.Stop();
            return (Infeasible(evaluationIndex, vector, parsed.SurfaceHash, parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-INVALID", sw.Elapsed.TotalMilliseconds), null);
        }

        // Enforce Ruling 93 tip-chord floor and GeometryStatus.Certified.
        var (rootChord, tipChord) = FoilSource.RootAndTipChords(patched);
        if (!TipChord.Meets(tipChord, rootChord))
        {
            sw.Stop();
            return (Infeasible(evaluationIndex, vector, parsed.SurfaceHash, TipChord.RefusalCode, sw.Elapsed.TotalMilliseconds), null);
        }

        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified)
        {
            sw.Stop();
            return (Infeasible(evaluationIndex, vector, parsed.SurfaceHash, assessment.Code ?? "DSL-NOT-ASSESSED", sw.Elapsed.TotalMilliseconds), null);
        }

        // FR-204: the bending proxies read strip loads, which do not see a section's size. With a control free that changes it, the
        // stiffness sizing holds it: no design may bend more at the tip than the starting wing. A wing that cannot be sized is refused,
        // never passed.
        if (OptimizationValidator.IsStiffnessScreened(definition.Variables))
        {
            var (limit, baselineRefusal) = baselineSizing.Value;
            var (deflection, refusal) = limit is null ? (null, baselineRefusal) : TipDeflection(patched, definition);
            if (deflection is not { } bent || !(bent <= limit!.Value * (1.0 + SizingRounding)))
            {
                sw.Stop();
                return (Infeasible(evaluationIndex, vector, parsed.SurfaceHash, refusal ?? StiffnessDeflectionCode, sw.Elapsed.TotalMilliseconds), null);
            }
        }

        double tipTwistDeg = FoilSource.TipTwistDeltaDegrees(patched);

        var reference = ReferenceQuantities.From(patched);
        bool isEstimator = definition.Tier == SweepRecords.TierEstimator;
        var pointMetrics = new List<OptimizationPointEvaluation>(definition.OperatingPoints.Count);
        bool allFeasible = true;
        string? firstRefusal = null;
        double? minVcrit = null;
        double? maxAcav = null;
        double? maxNegCp = null;
        double? worstRootMoment = null;
        double? worstIntMoment = null;

        // Pre-sample panel sections once for this candidate geometry (VLM + strip cavitation area & -Cp_min),
        // OR pre-evaluate linear WingEstimator slope once per candidate (exact WingEstimator.Derive at alpha=0 & 1).
        IReadOnlyList<SectionSample>? cavSections = null;
        StationFrame? rootDatum = null;
        (double Cl0, double SlopePerDeg, double Aspect)? estimatorLinear = null;
        if (!isEstimator)
        {
            double[] cavEtas = [0.0, 0.25, 0.5, 0.75, 0.92];
            cavSections = PanelMethod.SampleSections(patched, cavEtas, PanelCountForCavArea, cancellation);
            rootDatum = cavSections[0].Frame;
        }
        else
        {
            var estSettings = WingEstimator.Settings(method.Settings);
            string estSettingsHash = RunRecord.SettingsHash(estSettings);
            var inputs0 = Freshness.Inputs(new SessionView(definition.DesignRef.AcceptedId, parsed.SourceHash, parsed.SurfaceHash!, patched, null, null, false));
            var op0 = new OperatingPoint(10.0, 101325.0, null, "root LE", 0.0, null);
            var run0 = new AnalysisRun(Guid.NewGuid().ToString("D"), new string('0', 64), new string('0', 64),
                new RunOutcome.Completed(), WingEstimator.TierId, WingEstimator.Method, estSettings, estSettingsHash,
                inputs0, definition.Water, op0, reference, method.ReconciliationTolerance, [], 0, new RunPlatform("local", "in-process", "10.0"));
            var e0 = WingEstimator.Derive(run0, patched, cancellation);
            var e1 = WingEstimator.Derive(run0 with { Op = op0 with { AlphaDeg = 1.0 } }, patched, cancellation);
            double aspect = WingEstimates.From(patched, "accepted", 0).AspectRatio;
            estimatorLinear = (e0.Cl, e1.Cl - e0.Cl, aspect);
        }

        // Whether each strip's section is NACA 0012, the one section with a sourced maximum lift; filled once per candidate.
        var naca0012ByEta = new Dictionary<double, bool>();
        foreach (var opSpec in definition.OperatingPoints)
        {
            cancellation.ThrowIfCancellationRequested();
            var pm = EvaluateOperatingPoint(
                patched,
                parsed,
                reference,
                definition,
                opSpec,
                isEstimator,
                cavSections,
                rootDatum,
                estimatorLinear,
                baselineDragByPoint,
                stallRow?.Limit,
                naca0012ByEta,
                cancellation);
            pointMetrics.Add(pm);

            if (!pm.Feasible)
            {
                allFeasible = false;
                firstRefusal ??= pm.RefusalCode ?? "OPT-POINT-FAILED";
            }
            if (pm.CriticalSpeedMps is { } vc)
                minVcrit = minVcrit is null ? vc : Math.Min(minVcrit.Value, vc);
            if (pm.CavitationArea is { } ac)
                maxAcav = maxAcav is null ? ac : Math.Max(maxAcav.Value, ac);
            if (pm.CpMin is { } cp)
            {
                double negCp = -cp;
                maxNegCp = maxNegCp is null ? negCp : Math.Max(maxNegCp.Value, negCp);
            }
            if (pm.RootBendingMomentNm is { } mr)
                worstRootMoment = worstRootMoment is null ? mr : Math.Max(worstRootMoment.Value, mr);
            if (pm.IntegratedBendingMomentNm is { } im)
                worstIntMoment = worstIntMoment is null ? im : Math.Max(worstIntMoment.Value, im);
        }

        // Check constraint rows (A_cav, -Cp_min, structural proxies).
        if (allFeasible)
        {
            foreach (var row in definition.Constraints)
            {
                switch (row.Kind)
                {
                    case OptimizationRecords.ConstraintCavitationArea:
                        if (!isEstimator && maxAcav is { } ac && ac > row.Limit)
                        {
                            allFeasible = false;
                            firstRefusal ??= "OPT-CAVITATION-AREA";
                        }
                        break;
                    case OptimizationRecords.ConstraintSuctionCpMin:
                        if (!isEstimator)
                        {
                            foreach (var pm in pointMetrics)
                            {
                                var op = definition.OperatingPoints.First(o => o.Id == pm.PointId);
                                if (op.HRefMeters.HasValue && pm.CriticalSpeedMps is { } vc && vc < op.SpeedMetersPerSecond)
                                {
                                    allFeasible = false;
                                    firstRefusal ??= "OPT-CAVITATION-SCREEN";
                                    break;
                                }
                            }
                        }
                        break;
                    case OptimizationRecords.ConstraintRootBendingMoment:
                        if (baselineRootMomentNm is > 0 && worstRootMoment is { } mr && mr > baselineRootMomentNm.Value * row.Limit)
                        {
                            allFeasible = false;
                            firstRefusal ??= "OPT-STRUCTURAL-MROOT";
                        }
                        break;
                    case OptimizationRecords.ConstraintIntegratedBendingMoment:
                        if (baselineIntegratedMomentNm is > 0 && worstIntMoment is { } im && im > baselineIntegratedMomentNm.Value * row.Limit)
                        {
                            allFeasible = false;
                            firstRefusal ??= "OPT-STRUCTURAL-INTM";
                        }
                        break;
                    case OptimizationRecords.ConstraintTipTwist:
                        if (tipTwistDeg > row.Limit)
                        {
                            allFeasible = false;
                            firstRefusal ??= "OPT-STRUCTURAL-TWIST";
                        }
                        break;
                }
            }
        }

        // Compute aggregate dimensionless objective scalar (only when every point solved cleanly).
        double? objScalar = ComputeAggregateObjective(pointMetrics, definition, baselineDragByPoint);
        if (objScalar is null)
        {
            allFeasible = false;
            firstRefusal ??= "OPT-OBJECTIVE-UNAVAILABLE";
        }

        sw.Stop();
        var evaluation = new OptimizationEvaluation(
            EvaluationIndex: evaluationIndex,
            Vector: vector.ToArray(),
            SurfaceHash: parsed.SurfaceHash,
            Feasible: allFeasible,
            RefusalCode: allFeasible ? null : firstRefusal,
            ObjectiveScalar: allFeasible ? objScalar : null,
            MinCriticalSpeedMps: minVcrit,
            MaxCavitationArea: maxAcav,
            MaxSuctionNegCp: maxNegCp,
            RootBendingMomentNm: worstRootMoment,
            IntegratedBendingMomentNm: worstIntMoment,
            TipTwistDeg: tipTwistDeg,
            PointMetrics: pointMetrics,
            WallMs: sw.Elapsed.TotalMilliseconds);
        return (evaluation, patched);
    }

    private OptimizationPointEvaluation EvaluateOperatingPoint(
        byte[] source,
        SourceParse parsed,
        RunReference reference,
        OptimizationDefinition definition,
        OptimizationOperatingPoint opSpec,
        bool isEstimator,
        IReadOnlyList<SectionSample>? cavSections,
        StationFrame? rootDatum,
        (double Cl0, double SlopePerDeg, double Aspect)? estimatorLinear,
        IReadOnlyDictionary<string, double>? baselineDragByPoint,
        double? stallMargin,
        Dictionary<double, bool> naca0012ByEta,
        CancellationToken cancellation)
    {
        double q = 0.5 * definition.Water.Rho * opSpec.SpeedMetersPerSecond * opSpec.SpeedMetersPerSecond;
        if (!(q > 0) || !(reference.SRef > 0))
            return FailedPoint(opSpec.Id, "ANA-SPEED-NOT-POSITIVE");

        double targetCl = opSpec.RequiredLoadN / (q * reference.SRef);
        double? depthOverChord = opSpec.HRefMeters is double h && reference.CRef > 0 ? h / reference.CRef : null;
        if (depthOverChord is { } shallow && shallow < FindAlpha.DepthFloorHOverC)
            return FailedPoint(opSpec.Id, "ANA-FIND-DEPTH-BELOW-FLOOR");

        var baseOp = new OperatingPoint(opSpec.SpeedMetersPerSecond, opSpec.PAtm, opSpec.HRefMeters, opSpec.Datum, 0.0, opSpec.RequiredLoadN);
        var inputs = Freshness.Inputs(new SessionView(definition.DesignRef.AcceptedId, parsed.SourceHash, parsed.SurfaceHash!, source, null, null, false));

        string basis = depthOverChord is { } hc && hc < Labels.DeepWaterHc
            ? $"deep water, uncorrected; free surface not modelled (h/c = {Labels.Number(hc, "0.00")})"
            : "deep water, uncorrected";

        if (isEstimator)
        {
            var lin = estimatorLinear!.Value;
            Func<double, StripValue> clAt = alpha => new StripValue(lin.Cl0 + lin.SlopePerDeg * alpha, null);
            var found = OperatingSearch.FindAlpha(clAt, targetCl, FindAlphaLowerDeg, FindAlphaUpperDeg, basis, cancellation);
            if (found.Value is not double solvedAlpha)
                return FailedPoint(opSpec.Id, found.TerminationCode);

            double estCl = lin.Cl0 + lin.SlopePerDeg * solvedAlpha;
            double estCdi = estCl * estCl / (Math.PI * lin.Aspect);
            double estDragN = estCdi * q * reference.SRef;
            double? estLOverD = estCdi > 1e-9 ? estCl / estCdi : null;
            double? estObjVal = ComputePointObjective(opSpec.Id, definition, estDragN, estLOverD, baselineDragByPoint);
            return new OptimizationPointEvaluation(
                PointId: opSpec.Id,
                SolvedAlphaDeg: solvedAlpha,
                Cl: estCl,
                CdNcrit2: estCdi,
                CdNcrit4: estCdi,
                DragN: estDragN,
                LiftToDrag: estLOverD,
                CpMin: null,
                CriticalSpeedMps: null,
                CavitationArea: null,
                RootBendingMomentNm: null,
                IntegratedBendingMomentNm: null,
                ObjectiveValue: estObjVal,
                Feasible: estDragN > 0 && double.IsFinite(estDragN),
                RefusalCode: estDragN > 0 && double.IsFinite(estDragN) ? null : "OPT-ESTIMATOR-NONFINITE");
        }

        // VLM + strip tier (full real ProductWingMethod + PanelMethod + Garg A_cav).
        var vlmSections = Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, cancellation);
        IReadOnlyList<StripLoad>? lastStrips = null;
        double lastAlpha = double.NaN;
        Func<double, StripValue> vlmClAt = alpha =>
        {
            var at = baseOp with { AlphaDeg = alpha };
            var solution = method.Solve(vlmSections, at, definition.Water, cancellation);
            var coupled = method.Couple(source, vlmSections, solution, at, definition.Water, cancellation);
            lastStrips = coupled;
            lastAlpha = alpha;
            double rad = VortexLattice.ToRadians(alpha);
            double lift = coupled.Sum(s => -s.Fx * Math.Sin(rad) + s.Fz * Math.Cos(rad));
            return new StripValue(lift / (q * reference.SRef), null);
        };

        SearchResult vlmFound;
        try
        {
            vlmFound = OperatingSearch.FindAlpha(vlmClAt, targetCl, FindAlphaLowerDeg, FindAlphaUpperDeg, basis, cancellation);
        }
        catch (ContractError ex)
        {
            return FailedPoint(opSpec.Id, ex.Code);
        }

        if (vlmFound.Value is not double alphaSolved)
            return FailedPoint(opSpec.Id, vlmFound.TerminationCode);

        IReadOnlyList<StripLoad> strips;
        try
        {
            if (lastStrips is not null && Math.Abs(lastAlpha - alphaSolved) <= 1e-12)
            {
                strips = lastStrips;
            }
            else
            {
                var at = baseOp with { AlphaDeg = alphaSolved };
                var solution = method.Solve(vlmSections, at, definition.Water, cancellation);
                strips = method.Couple(source, vlmSections, solution, at, definition.Water, cancellation);
            }
        }
        catch (ContractError ex)
        {
            return FailedPoint(opSpec.Id, ex.Code);
        }

        var vlmRun = new AnalysisRun(
            Guid.NewGuid().ToString("D"),
            new string('0', 64),
            new string('0', 64),
            new RunOutcome.Completed(),
            SweepRecords.TierVlmStrip,
            definition.Method,
            method.Settings,
            definition.SettingsHash,
            inputs,
            definition.Water,
            baseOp with { AlphaDeg = alphaSolved },
            reference,
            method.ReconciliationTolerance,
            strips,
            0,
            new RunPlatform("local", "in-process", "10.0"));

        // A stall margin is judged on the strips' lift before drag: near stall a section's drag can be missing, and stall is the reason to name.
        if (stallMargin is { } margin && StallRefusal(source, strips, margin, naca0012ByEta, cancellation) is { } stallCode)
            return FailedPoint(opSpec.Id, stallCode);

        double alphaSolvedRad = VortexLattice.ToRadians(alphaSolved);
        double liftN = strips.Sum(s => -s.Fx * Math.Sin(alphaSolvedRad) + s.Fz * Math.Cos(alphaSolvedRad));
        double cl = liftN / (q * reference.SRef);
        var wd2 = Loads.WingDrag(vlmRun, 2);
        var wd4 = Loads.WingDrag(vlmRun, 4);
        var ind = Loads.InducedDrag(vlmRun);
        double? cd2 = wd2.Value is { } d2 ? d2 / (q * reference.SRef) : null;
        double? cd4 = wd4.Value is { } d4 ? d4 / (q * reference.SRef) : null;
        // Conservative envelope across Ncrit 2..4 (never silently averaged, Ruling 109). Without section drag the point is refused: the
        // induced drag alone is a fraction of the total, an eighth at 25 knots on the example wing, and ranks wings on it (FR-088).
        double? dragN = (wd2.Value, wd4.Value) switch
        {
            ({ } a, { } b) => Math.Max(a, b),
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null
        };
        if (dragN is null)
            return FailedPoint(opSpec.Id, ind.Value is null ? ind.UnavailableReason ?? "ANA-DRAG-UNAVAILABLE" : SectionDragMissingCode);
        if (!(dragN.Value > 0))
            return FailedPoint(opSpec.Id, "ANA-DRAG-UNAVAILABLE");

        double? lOverD = liftN / dragN.Value;

        // Structural proxy moments from starboard half strips (|y| >= 0): M_root = sum(|y| * Fz) and integral M(eta) d_eta.
        var starboard = strips.Where(s => s.Y >= 0).OrderBy(s => s.Y).ToArray();
        double halfSpan = reference.BRef / 2.0;
        double rootMoment = 0;
        double intMoment = 0;
        foreach (var s in starboard) rootMoment += Math.Abs(s.Y) * Math.Max(0.0, s.Fz);
        if (starboard.Length > 0 && halfSpan > 0)
        {
            double runningShearM = 0;
            for (int i = starboard.Length - 1; i >= 0; i--)
            {
                double yHere = starboard[i].Y;
                double dy = i + 1 < starboard.Length ? (starboard[i + 1].Y - yHere) : (halfSpan - yHere);
                // Bending moment at station yHere from outboard lifts:
                double mHere = 0;
                for (int k = i; k < starboard.Length; k++)
                    mHere += Math.Max(0.0, starboard[k].Y - yHere) * Math.Max(0.0, starboard[k].Fz);
                runningShearM += mHere * Math.Max(0.0, dy) / halfSpan;
            }
            intMoment = runningShearM;
        }

        // Cavitation screening (-Cp_min via Cavitation.Screen + SelectWing) AND Garg (2017) A_cav (k = 10) on the 2D strip-Cp basis.
        // Solves PanelMethod ONCE per station and reuses each PanelResult for both -Cp_min screening and A_cav integration.
        double? cpMin = null;
        double? vCrit = null;
        double? cavArea = null;
        if (cavSections is not null && rootDatum is not null && starboard.Length > 0)
        {
            var solvedOp = baseOp with { AlphaDeg = alphaSolved };
            var solvedPanels = new List<(CavitationStation Station, PanelResult Panel)>(cavSections.Count);
            var screens = new List<CavitationResult>(cavSections.Count);
            double opAlphaRad = VortexLattice.ToRadians(alphaSolved);
            foreach (var sec in cavSections)
            {
                cancellation.ThrowIfCancellationRequested();
                double nearestAlphaEff = NearestStripAlphaEff(starboard, sec.Frame.Eta, alphaSolved);
                var st = new CavitationStation(sec, nearestAlphaEff);
                var panel = PanelMethod.Solve(sec, nearestAlphaEff, cancellation);
                solvedPanels.Add((st, panel));
                double? depth = null;
                if (solvedOp.HRef is double hRefVal)
                {
                    double rise = (sec.Frame.ElevationMeters - rootDatum.ElevationMeters) * Math.Cos(opAlphaRad)
                        - (sec.Frame.LeadingMeters - rootDatum.LeadingMeters) * Math.Sin(opAlphaRad);
                    depth = hRefVal - rise;
                }
                string stName = "η " + sec.Frame.Eta.ToString("0.###", CultureInfo.InvariantCulture);
                screens.Add(Cavitation.Screen(panel.CpMin, panel.StationCount, depth, solvedOp.Speed,
                    definition.Water.Rho, solvedOp.PAtm, definition.Water.Pv, stName, Cavitation.DefaultMarginFraction));
            }
            var cavScreen = Cavitation.SelectWing(screens);
            cpMin = cavScreen.CpMin;
            vCrit = cavScreen.CriticalSpeed;
            if (opSpec.HRefMeters.HasValue)
            {
                cavArea = ComputeCavitationAreaFromPanels(solvedPanels, solvedOp, definition.Water, rootDatum);
            }
        }

        double? objVal = ComputePointObjective(opSpec.Id, definition, dragN.Value, lOverD, baselineDragByPoint);
        return new OptimizationPointEvaluation(
            PointId: opSpec.Id,
            SolvedAlphaDeg: alphaSolved,
            Cl: cl,
            CdNcrit2: cd2,
            CdNcrit4: cd4,
            DragN: dragN.Value,
            LiftToDrag: lOverD,
            CpMin: cpMin,
            CriticalSpeedMps: vCrit,
            CavitationArea: cavArea,
            RootBendingMomentNm: rootMoment,
            IntegratedBendingMomentNm: intMoment,
            ObjectiveValue: objVal,
            Feasible: true,
            RefusalCode: null);
    }

    /// <summary>
    /// Computes the Garg (2017) smooth cavitation area excess A_cav with k = 10 across pre-solved 2D strip Cp distributions.
    /// Provenance: "Inferred on the 2D strip-Cp basis; spike Q-A_cav" (Spec A5.9).
    /// </summary>
    internal static double ComputeCavitationAreaFromPanels(
        IReadOnlyList<(CavitationStation Station, PanelResult Panel)> solvedPanels,
        OperatingPoint op,
        WaterRecord water,
        StationFrame datum)
    {
        if (solvedPanels.Count == 0 || op.HRef is not double hRef) return 0.0;
        double alphaRad = VortexLattice.ToRadians(op.AlphaDeg);
        double q = 0.5 * water.Rho * op.Speed * op.Speed;
        if (!(q > 0)) return 0.0;

        double spanSum = 0.0;
        double weightSum = 0.0;
        const double k = OptimizationRecords.CavitationAreaSmoothnessK;

        for (int s = 0; s < solvedPanels.Count; s++)
        {
            var (st, panel) = solvedPanels[s];
            var frame = st.Section.Frame;
            double rise = (frame.ElevationMeters - datum.ElevationMeters) * Math.Cos(alphaRad)
                - (frame.LeadingMeters - datum.LeadingMeters) * Math.Sin(alphaRad);
            double depth = hRef - rise;
            if (depth <= 0) return 1.0; // Surface piercing violates cavitation area immediately.
            double num = op.PAtm + water.Rho * OperatingPoints.Gravity * depth - water.Pv;
            double sigmaLocal = num > 0 ? num / q : 0.0;

            double stationExcess = IntegrateSideExcess(panel.Upper, sigmaLocal, k) + IntegrateSideExcess(panel.Lower, sigmaLocal, k);
            double etaWeight = solvedPanels.Count == 1
                ? 1.0
                : s == 0
                    ? 0.5 * (solvedPanels[1].Station.Section.Frame.Eta - frame.Eta)
                    : s == solvedPanels.Count - 1
                        ? 0.5 * (frame.Eta - solvedPanels[s - 1].Station.Section.Frame.Eta)
                        : 0.5 * (solvedPanels[s + 1].Station.Section.Frame.Eta - solvedPanels[s - 1].Station.Section.Frame.Eta);
            etaWeight = Math.Max(1e-6, etaWeight);
            spanSum += etaWeight * (stationExcess * 0.5);
            weightSum += etaWeight;
        }

        return weightSum > 0 ? spanSum / weightSum : 0.0;
    }

    private static double IntegrateSideExcess(IReadOnlyList<PanelCp> panels, double sigmaLocal, double k)
    {
        if (panels.Count < 2) return 0.0;
        double acc = 0.0;
        for (int i = 0; i < panels.Count; i++)
        {
            double dx = i == 0
                ? Math.Abs(panels[1].X - panels[0].X)
                : i == panels.Count - 1
                    ? Math.Abs(panels[i].X - panels[i - 1].X)
                    : 0.5 * Math.Abs(panels[i + 1].X - panels[i - 1].X);
            double excess = -panels[i].Cp - sigmaLocal;
            if (excess > 0)
            {
                double z = Math.Clamp(k * excess, -40.0, 40.0);
                double sigmoid = 1.0 / (1.0 + Math.Exp(-z));
                acc += dx * excess * sigmoid;
            }
        }
        return acc;
    }

    /// <summary>
    /// FR-092: every starboard strip's lift coefficient must stay at or below (1 - margin) times the sourced maximum lift at its own
    /// Reynolds number. A strip with no source (another section, or Re outside the source) refuses the margin by name, never skips it.
    /// </summary>
    internal static string? StallRefusal(byte[] source, IReadOnlyList<StripLoad> strips, double margin,
        Dictionary<double, bool> naca0012ByEta, CancellationToken cancellation)
    {
        var starboard = strips.Where(s => s.Y >= 0).ToArray();
        double[] unknown = starboard.Select(s => Math.Abs(s.Eta)).Distinct().Where(eta => !naca0012ByEta.ContainsKey(eta)).ToArray();
        if (unknown.Length > 0)
        {
            var sections = RunPolarResolver.SectionsAt(source, unknown, cancellation);
            var byHash = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (double eta in unknown)
            {
                NeuralFoilSection section = sections[eta];
                if (!byHash.TryGetValue(section.ProfileHash, out bool naca))
                    byHash[section.ProfileHash] = naca = SectionMaxLift.IsNaca0012(section);
                naca0012ByEta[eta] = naca;
            }
        }
        string? refusal = null;
        foreach (var strip in starboard)
        {
            if (SectionMaxLift.LowerBound(naca0012ByEta[Math.Abs(strip.Eta)], strip.ReLocal) is not { } clMax)
                return SectionMaxLift.UnsourcedCode;
            if (Math.Abs(strip.ClLocal) > (1.0 - margin) * clMax) refusal ??= SectionMaxLift.MarginCode;
        }
        return refusal;
    }

    private static double NearestStripAlphaEff(IReadOnlyList<StripLoad> starboard, double eta, double fallbackAlpha)
    {
        double bestDist = double.PositiveInfinity;
        double bestAlpha = fallbackAlpha;
        foreach (var s in starboard)
        {
            double d = Math.Abs(s.Eta - eta);
            if (d < bestDist)
            {
                bestDist = d;
                bestAlpha = s.AlphaEff;
            }
        }
        return bestAlpha;
    }

    private static double? ComputePointObjective(
        string pointId,
        OptimizationDefinition definition,
        double dragN,
        double? lOverD,
        IReadOnlyDictionary<string, double>? baselineDragByPoint)
    {
        var term = definition.Objectives.FirstOrDefault(o => o.PointId == pointId);
        if (term is null) return null;
        if (term.Metric == OptimizationRecords.MetricLiftToDrag)
            return lOverD is { } ld && double.IsFinite(ld) ? -ld : null;
        // Dimensionless D_k / D_k(x0).
        if (baselineDragByPoint is not null && baselineDragByPoint.TryGetValue(pointId, out double baseDrag) && baseDrag > 0)
            return dragN / baseDrag;
        return 1.0;
    }

    private static double? ComputeAggregateObjective(
        IReadOnlyList<OptimizationPointEvaluation> metrics,
        OptimizationDefinition definition,
        IReadOnlyDictionary<string, double>? baselineDragByPoint)
    {
        double sum = 0.0;
        foreach (var term in definition.Objectives)
        {
            var pm = metrics.FirstOrDefault(m => m.PointId == term.PointId);
            if (pm is null || !pm.Feasible || pm.DragN is not > 0) return null;
            double? val = ComputePointObjective(term.PointId, definition, pm.DragN.Value, pm.LiftToDrag, baselineDragByPoint);
            if (val is null || !double.IsFinite(val.Value)) return null;
            sum += term.Weight * val.Value;
        }
        return double.IsFinite(sum) ? sum : null;
    }

    private static OptimizationEvaluation RecomputeObjectiveWithBaseline(
        OptimizationEvaluation baseEval,
        OptimizationDefinition definition,
        IReadOnlyDictionary<string, double> baselineDragByPoint)
    {
        var updatedPoints = baseEval.PointMetrics.Select(pm => pm with
        {
            ObjectiveValue = pm.DragN is > 0
                ? ComputePointObjective(pm.PointId, definition, pm.DragN.Value, pm.LiftToDrag, baselineDragByPoint)
                : pm.ObjectiveValue
        }).ToArray();
        double? agg = ComputeAggregateObjective(updatedPoints, definition, baselineDragByPoint);
        return baseEval with { PointMetrics = updatedPoints, ObjectiveScalar = agg ?? baseEval.ObjectiveScalar };
    }

    /// <summary>Extracts non-dominated feasible Pareto candidates minimizing (ObjectiveScalar ↓, -V_cav,min ↓).</summary>
    internal static IReadOnlyList<OptimizationCandidate> ExtractParetoCandidates(
        IReadOnlyList<OptimizationEvaluation> evaluations,
        IReadOnlyDictionary<int, byte[]> sourceByEval,
        OptimizationDefinition definition,
        string terminationReason)
    {
        var feasible = evaluations.Where(e => e.Feasible && e.ObjectiveScalar.HasValue && e.SurfaceHash is not null).ToList();
        if (feasible.Count == 0) return [];

        double? baseObj = evaluations.Count > 0 && evaluations[0].Feasible ? evaluations[0].ObjectiveScalar : null;
        string rung = definition.Tier == SweepRecords.TierEstimator
            ? OptimizationRecords.LadderRungSurrogateCandidate
            : OptimizationRecords.LadderRungVlmStripSearched;

        // Deduplicate by SurfaceHash keeping earliest evaluation index.
        var unique = new List<OptimizationEvaluation>();
        var seenHashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in feasible)
        {
            if (seenHashes.Add(e.SurfaceHash!)) unique.Add(e);
        }

        // Pareto non-dominated set over (ObjectiveScalar ↓, -MinCriticalSpeedMps ↓).
        var pareto = new List<OptimizationEvaluation>();
        foreach (var a in unique)
        {
            bool dominated = false;
            double objA = a.ObjectiveScalar!.Value;
            double negVcA = a.MinCriticalSpeedMps.HasValue ? -a.MinCriticalSpeedMps.Value : 0.0;

            foreach (var b in unique)
            {
                if (ReferenceEquals(a, b)) continue;
                double objB = b.ObjectiveScalar!.Value;
                double negVcB = b.MinCriticalSpeedMps.HasValue ? -b.MinCriticalSpeedMps.Value : 0.0;
                bool bothNoWorse = objB <= objA + 1e-12 && negVcB <= negVcA + 1e-12;
                bool strictlyBetter = objB < objA - 1e-12 || negVcB < negVcA - 1e-12;
                if (bothNoWorse && strictlyBetter)
                {
                    dominated = true;
                    break;
                }
            }
            if (!dominated) pareto.Add(a);
        }

        pareto.Sort((a, b) => a.ObjectiveScalar!.Value.CompareTo(b.ObjectiveScalar!.Value));
        var selected = pareto.Take(OptimizationRecords.MaxCandidates).ToList();

        var candidates = new List<OptimizationCandidate>(selected.Count);
        foreach (var eval in selected)
        {
            if (!sourceByEval.TryGetValue(eval.EvaluationIndex, out var bytes)) continue;
            double? deltaPct = baseObj is { } bo && Math.Abs(bo) > 1e-12
                ? (eval.ObjectiveScalar!.Value - bo) / Math.Abs(bo) * 100.0
                : null;
            string vcText = eval.MinCriticalSpeedMps.HasValue
                ? $"V_cav,min {eval.MinCriticalSpeedMps.Value.ToString("0.00", CultureInfo.InvariantCulture)} m/s"
                : "V_cav,min Unavailable";
            string acavText = eval.MaxCavitationArea.HasValue
                ? $"A_cav {eval.MaxCavitationArea.Value.ToString("0.00e+0", CultureInfo.InvariantCulture)}"
                : "A_cav Unavailable";
            string summary = $"Eval #{eval.EvaluationIndex} · {definition.Tier} · {definition.Algorithm} · " +
                             $"J={eval.ObjectiveScalar!.Value.ToString("0.0000", CultureInfo.InvariantCulture)} · {vcText} · {acavText} · {terminationReason}";
            if (OptimizationCopy.NotJudgedStatement(definition.Tier, definition.Constraints, definition.Variables) is { } notJudged)
                summary = $"{summary} · {notJudged}";

            candidates.Add(new OptimizationCandidate(
                CandidateId: Guid.NewGuid().ToString("D"),
                EvaluationIndex: eval.EvaluationIndex,
                LadderRung: rung,
                TerminationReason: terminationReason,
                EvaluationsUsed: evaluations.Count,
                SurfaceHash: eval.SurfaceHash!,
                FoilDslBase64Chunks: OptimizationRecords.ChunkBytes(bytes),
                ObjectiveScalar: eval.ObjectiveScalar!.Value,
                MinCriticalSpeedMps: eval.MinCriticalSpeedMps,
                MaxCavitationArea: eval.MaxCavitationArea,
                BaselineObjectiveDeltaPercent: deltaPct,
                ProvenanceSummary: summary));
        }

        return candidates;
    }

    private static double ScoreForSearch(OptimizationEvaluation eval) =>
        eval.Feasible && eval.ObjectiveScalar.HasValue ? eval.ObjectiveScalar.Value : 1e9;

    private static double Clamp(double value, double min, double max) =>
        value < min ? min : (value > max ? max : value);

    private static OptimizationEvaluation Infeasible(int idx, IReadOnlyList<double> vec, string? hash, string code, double wallMs) =>
        new(idx, vec.ToArray(), hash, false, code, null, null, null, null, null, null, null, [], wallMs);

    private static OptimizationPointEvaluation FailedPoint(string pointId, string code) =>
        new(pointId, null, null, null, null, null, null, null, null, null, null, null, null, false, code);
}
