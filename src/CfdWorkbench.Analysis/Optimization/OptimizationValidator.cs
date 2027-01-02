using System.Globalization;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Optimization;

public sealed record OptimizationDraftRequest(
    string Name,
    string Tier,
    WaterRecord Water,
    IReadOnlyList<OptimizationOperatingPoint> OperatingPoints,
    IReadOnlyList<OptimizationObjectiveTerm> Objectives,
    IReadOnlyList<OptimizationConstraintRow> Constraints,
    IReadOnlyList<OptimizationVariable> Variables,
    string RobustnessRule,
    int MaxEvaluations,
    double WallBudgetSeconds,
    int Seed,
    SweepGoalStateRef? GoalStateRef = null,
    double? MaxTipDeflectionPercentSemispan = null);

public sealed record OptimizationPreview(
    OptimizationDefinition? Definition,
    bool CanQueue,
    string? RefusalCode,
    string? RefusalMessage,
    string? AdvisoryCode,
    string? AdvisoryMessage,
    int OperatingPointCount,
    int FreeVariableCount,
    double PointsPerFreeVariable,
    int MaxEvaluations,
    string TierEnvelopeNote,
    string CavitationNote,
    IReadOnlyList<string> ConstraintSummaryRows);

/// <summary>
/// Validates Area 4 multipoint optimization definitions against all Spec A5.9 / XS-02 rules
/// (multipoint >= 2 refusal, frozen thickness without structural proxy refusal, Drela undersampled advisory,
/// bounds, weights, and GeometryStatus.Certified gate).
/// </summary>
public static class OptimizationValidator
{
    public const string SinglePointCode = "OPT-SINGLE-POINT";
    public const string FrozenThicknessCode = "OPT-THICKNESS-FROZEN";
    public const string UndersampledCode = "optimize.undersampled";

    /// <summary>
    /// Builds default bounded design variables from the current FoilDSL master curves.
    /// Per Spec A5.9, every thickness channel control defaults to <c>Frozen = true</c>.
    /// </summary>
    public static IReadOnlyList<OptimizationVariable> BuildDefaultVariables(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var controls = FoilSource.MasterCurveControls(source);
        var vars = new List<OptimizationVariable>();

        void AddChannelVars(string channel, double delta, bool defaultFrozen, bool skipEnds, double? minFloor = null, double? maxCeil = null)
        {
            var pts = controls.Where(c => c.Channel == channel).ToArray();
            if (pts.Length == 0) return;
            int n = pts.Length;
            int start = skipEnds ? 1 : 0;
            int end = skipEnds ? n - 1 : n;
            // Pick representative unlocked interior/tip controls so the default vector respects root_mirror / freeze locks (P0-A2).
            for (int i = start; i < end; i++)
            {
                var pt = pts[i];
                if (pt.IsLocked) continue;
                if (n > 5 && i % 2 == 1 && i != n - 1) continue;
                double baseVal = pt.Value;
                double lo = minFloor.HasValue ? Math.Max(minFloor.Value, baseVal - delta) : baseVal - delta;
                double hi = maxCeil.HasValue ? Math.Min(maxCeil.Value, baseVal + delta) : baseVal + delta;
                if (lo > baseVal) lo = baseVal;
                if (hi < baseVal) hi = baseVal;
                bool frozen = defaultFrozen || !(lo < hi);
                vars.Add(new OptimizationVariable(
                    Id: $"{channel}:{pt.VertexId}",
                    Channel: channel,
                    VertexId: pt.VertexId,
                    BaselineValue: baseVal,
                    LowerBound: lo,
                    UpperBound: hi,
                    Frozen: frozen));
            }
        }

        // Twist (+/- 2.0 deg) and trailing edge (+/- 0.015 m) free by default; leading/dihedral/thickness frozen by default.
        AddChannelVars("twist", delta: 2.0, defaultFrozen: false, skipEnds: true, minFloor: -8.0, maxCeil: 8.0);
        AddChannelVars("trailing", delta: 0.015, defaultFrozen: false, skipEnds: true);
        AddChannelVars("leading", delta: 0.015, defaultFrozen: true, skipEnds: true);
        AddChannelVars("dihedral", delta: 0.015, defaultFrozen: true, skipEnds: true);
        // Spec A5.9: thickness controls are ALWAYS frozen by default.
        AddChannelVars("thickness", delta: 0.015, defaultFrozen: true, skipEnds: false, minFloor: 0.04, maxCeil: 0.24);

        return vars;
    }

    /// <summary>
    /// Builds default multipoint operating points from the session's current Area 1 Goal state when present (&gt;= 2 points),
    /// or a standard 2-point takeoff + cruise multipoint set (90 kg rider, 15 C seawater, 0.5 m depth).
    /// </summary>
    /// <summary>A stall margin was asked for in a tier with no strips to judge it on (FR-088, FR-092).</summary>
    public const string StallUnmodelledCode = "OPT-STALL-UNMODELLED";

    /// <summary>A stall margin outside 0 to under 1, as a fraction of the maximum lift.</summary>
    public const string StallMarginRangeCode = "OPT-STALL-MARGIN-RANGE";

    /// <summary>The structural limit (root bending no higher than the starting wing's) is on unless the user turns it off (proposal step 0).</summary>
    public const bool RootBendingLimitByDefault = true;

    /// <summary>A bending limit the designer stated, asked for in a tier with no strips to load (Ruling 334 T3-4).</summary>
    public const string StructuralUnmodelledCode = "OPT-STRUCTURAL-UNMODELLED";

    /// <summary>The id of the default bending row; a bending row with another id or limit is one the designer stated.</summary>
    public const string DefaultRootBendingRowId = "proxy-mroot";

    /// <summary>FR-204: the stiffness screen runs when a free control may change a section's size.</summary>
    public static bool IsStiffnessScreened(IEnumerable<OptimizationVariable> variables) => OptimizationRecords.FreesASectionSize(variables);

    internal static bool IsThicknessFree(IEnumerable<OptimizationVariable> variables) => variables.Any(v => !v.Frozen && v.Channel == "thickness");

    public static bool StallMarginInRange(double limit) => double.IsFinite(limit) && limit >= 0 && limit < 1;

    /// <summary>A limit on the root or integrated bending moment: both come from strip loads, which the Estimator does not have.</summary>
    public static bool IsBendingRow(OptimizationConstraintRow row) =>
        row.Kind is OptimizationRecords.ConstraintRootBendingMoment or OptimizationRecords.ConstraintIntegratedBendingMoment;

    /// <summary>Ruling 334 T3-4: any bending row but the default one, unchanged, is a limit the designer stated.</summary>
    public static bool IsStatedBendingRow(OptimizationConstraintRow row) =>
        IsBendingRow(row) && !(row.Id == DefaultRootBendingRowId && row.Kind == OptimizationRecords.ConstraintRootBendingMoment && row.Limit == 1.0);

    /// <summary>The root bending limit as the designer states it (in place of the default row).</summary>
    public static OptimizationConstraintRow StatedRootBendingLimit(double limit = 1.0) => new(
        Id: "mroot-stated",
        Kind: OptimizationRecords.ConstraintRootBendingMoment,
        Limit: limit,
        Unit: "M_root / M_root(x0) <= limit",
        Provenance: "Structural proxy, stated by the designer");

    public static (IReadOnlyList<OptimizationOperatingPoint> Points, SweepGoalStateRef? GoalRef, WaterRecord Water)
        BuildDefaultOperatingPoints(AuthoringSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var snap = session.CurrentGoalSweepSnapshot();
        var project = OperatingPoints.ProjectWater(session);
        var water = WaterTable.At(project.TemperatureC ?? OperatingPoints.DefaultTemperatureC,
            project.SalinityGPerKg ?? OperatingPoints.SaltSalinityGPerKg);

        if (snap is not null && snap.OperatingPoints.Count >= 2)
        {
            var pts = snap.OperatingPoints.Select(op => new OptimizationOperatingPoint(
                Id: op.Id,
                Label: op.Label,
                SpeedMetersPerSecond: op.SpeedMetersPerSecond,
                HRefMeters: op.HRefMeters,
                Datum: op.Datum,
                PAtm: op.PAtmPa,
                RequiredLoadN: op.RequiredLoadN)).ToArray();
            return (pts, new SweepGoalStateRef(snap.GoalStateId, snap.ContentHash), water);
        }

        var fallback = new[]
        {
            new OptimizationOperatingPoint("P1", "Take-off (12.6 kn)", 6.5, 0.5, "root LE", 101325.0, 882.9),
            // 18 kn (9.26 m/s, the user's choice of 2026-12-15) keeps the example wing (120 mm chord) under the section data's
            // Reynolds number of 1e6; at 10.5 m/s it had no section drag (FR-088).
            new OptimizationOperatingPoint("P2", "Cruise (18 kn)", 9.26, 0.5, "root LE", 101325.0, 882.9)
        };
        return (fallback, null, water);
    }

    public static IReadOnlyList<OptimizationObjectiveTerm> BuildDefaultObjectives(IReadOnlyList<OptimizationOperatingPoint> points)
    {
        if (points.Count == 0) return [];
        double w = 1.0 / points.Count;
        var list = new List<OptimizationObjectiveTerm>(points.Count);
        double assigned = 0;
        for (int i = 0; i < points.Count; i++)
        {
            double weight = i == points.Count - 1 ? Math.Max(1e-6, 1.0 - assigned) : Math.Round(w, 6);
            assigned += weight;
            list.Add(new OptimizationObjectiveTerm(
                PointId: points[i].Id,
                Metric: OptimizationRecords.MetricDragRatio,
                Weight: weight,
                Basis: "Dimensionless D_k / D_k(x0) solved at required load (ANA-05)"));
        }
        return list;
    }

    /// <summary>The default constraints. <paramref name="rootBendingStated"/> puts the designer's stated bending limit in place of the
    /// default row (Ruling 334 T3-4: the Estimator refuses a stated limit and states that the default one is not judged).</summary>
    public static IReadOnlyList<OptimizationConstraintRow> BuildDefaultConstraints(bool includeRootBendingProxy = RootBendingLimitByDefault, bool rootBendingStated = false)
    {
        var list = new List<OptimizationConstraintRow>
        {
            new(
                Id: "cav-area",
                Kind: OptimizationRecords.ConstraintCavitationArea,
                Limit: OptimizationRecords.DefaultCavitationAreaLimit,
                Unit: "dimensionless (k=10)",
                Provenance: OptimizationRecords.CavitationAreaProvenance),
            new(
                Id: "suction-cp-min",
                Kind: OptimizationRecords.ConstraintSuctionCpMin,
                Limit: 0.0,
                Unit: "margin (sigma - (-Cp_min) >= 0)",
                Provenance: "Cavitation screening (sheet, by -Cp_min)")
        };
        if (includeRootBendingProxy && rootBendingStated)
        {
            list.Add(StatedRootBendingLimit());
        }
        else if (includeRootBendingProxy)
        {
            list.Add(new OptimizationConstraintRow(
                Id: DefaultRootBendingRowId,
                Kind: OptimizationRecords.ConstraintRootBendingMoment,
                Limit: 1.0,
                Unit: "M_root / M_root(x0) <= 1.0",
                Provenance: "Structural proxy (Beam tier reserved)"));
        }
        return list;
    }

    public static OptimizationPreview BuildPreview(
        AuthoringSession session,
        IWingMethod method,
        OptimizationDraftRequest request) => BuildPreview(session, method, request, StiffnessSizingEngine.Evaluate);

    /// <summary>A test replaces <paramref name="size"/> to make a starting wing that the sizing refuses.</summary>
    internal static OptimizationPreview BuildPreview(
        AuthoringSession session,
        IWingMethod method,
        OptimizationDraftRequest request,
        Func<byte[], StiffnessSpecInput, StiffnessSizingResult> size)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(request);

        int opCount = request.OperatingPoints.Count;
        int freeCount = request.Variables.Count(v => !v.Frozen);
        double ratio = freeCount > 0 ? opCount / (double)freeCount : 0.0;

        string tierNote = request.Tier == SweepRecords.TierEstimator
            ? OptimizationCopy.EstimatorEnvelopeNote
            : OptimizationCopy.VlmEnvelopeNote;
        double? statedLimit = request.MaxTipDeflectionPercentSemispan;
        bool limitInRange = statedLimit is not { } typed || StiffnessScreen.LimitInRange(typed);
        var stiffnessRule = limitInRange ? StiffnessScreen.RuleFor(request.Variables, statedLimit) : null;
        if (limitInRange && OptimizationCopy.NotJudgedStatement(request.Tier, request.Constraints, request.Variables, stiffnessRule) is { } notJudged)
            tierNote = $"{tierNote} {notJudged}";

        bool anyDepthUnset = request.OperatingPoints.Any(p => p.HRefMeters is null);
        string cavNote = anyDepthUnset
            ? OptimizationCopy.DepthUnsetCavitationNote
            : $"A_cav <= {OptimizationRecords.DefaultCavitationAreaLimit.ToString("0.0e+0", CultureInfo.InvariantCulture)} (k=10, {OptimizationRecords.CavitationAreaProvenance}) + -Cp_min screening.";

        var constraintSummary = request.Constraints
            .Select(c => $"{c.Kind}: <= {c.Limit.ToString("G4", CultureInfo.InvariantCulture)} {c.Unit} ({c.Provenance})")
            .ToArray();

        OptimizationPreview Refused(string code, string message) => new(
            Definition: null,
            CanQueue: false,
            RefusalCode: code,
            RefusalMessage: message,
            AdvisoryCode: null,
            AdvisoryMessage: null,
            OperatingPointCount: opCount,
            FreeVariableCount: freeCount,
            PointsPerFreeVariable: ratio,
            MaxEvaluations: request.MaxEvaluations,
            TierEnvelopeNote: tierNote,
            CavitationNote: cavNote,
            ConstraintSummaryRows: constraintSummary);

        // 1. Multipoint refusal (Spec A5.9 fixed string).
        int distinctObjectivePoints = request.Objectives.Select(o => o.PointId).Distinct(StringComparer.Ordinal).Count();
        if (opCount < 2 || distinctObjectivePoints < 2)
            return Refused(SinglePointCode, OptimizationCopy.SinglePointRefusal);

        // 2. Frozen thickness without structural proxy refusal (Spec A5.9 fixed string).
        bool hasUnfrozenThickness = IsThicknessFree(request.Variables);
        bool hasStructuralProxy = request.Constraints.Any(c => OptimizationRecords.IsStructuralProxy(c.Kind));
        if (hasUnfrozenThickness && !hasStructuralProxy)
            return Refused(FrozenThicknessCode, OptimizationCopy.FrozenThicknessRefusal);

        // 2b. A stall margin is judged on strips against a sourced maximum lift (FR-092): the Estimator has no strips.
        var stallRow = request.Constraints.FirstOrDefault(c => c.Kind == OptimizationRecords.ConstraintStallMargin);
        if (stallRow is not null && request.Tier == SweepRecords.TierEstimator)
            return Refused(StallUnmodelledCode, OptimizationCopy.StallNeedsStripsRefusal);
        if (stallRow is not null && !StallMarginInRange(stallRow.Limit))
            return Refused(StallMarginRangeCode, OptimizationCopy.StallMarginRangeRefusal);

        // 2c. Ruling 334 T3-4: the Estimator has no strips, so it judges no bending limit. A limit the designer stated refuses the run
        // by name; the default one lets it go ahead, and the tier note above says the limit is not judged.
        if (request.Tier == SweepRecords.TierEstimator && request.Constraints.Any(IsStatedBendingRow))
            return Refused(StructuralUnmodelledCode, OptimizationCopy.BendingNeedsStripsRefusal);

        // 2d. A stated stiffness limit; no value is proposed in its place.
        if (!limitInRange)
            return Refused(StiffnessScreen.LimitRangeCode, OptimizationCopy.StiffnessLimitRangeRefusal);

        // 3. Free variable count & bounds.
        if (freeCount < 1)
            return Refused("OPT-NO-FREE-VARS", "Select at least one unfrozen design variable before queueing.");
        if (request.Variables.Count > OptimizationRecords.MaxVariables)
            return Refused("OPT-TOO-MANY-VARS", $"At most {OptimizationRecords.MaxVariables} design variables are supported.");

        // 4. Budget & seed validation.
        if (request.MaxEvaluations is < OptimizationRecords.MinEvaluations or > OptimizationRecords.MaxEvaluationsCap)
            return Refused("OPT-BUDGET", $"Evaluation budget must be between {OptimizationRecords.MinEvaluations} and {OptimizationRecords.MaxEvaluationsCap}.");
        if (!double.IsFinite(request.WallBudgetSeconds) || request.WallBudgetSeconds <= 0)
            return Refused("OPT-WALL-BUDGET", "Wall-time budget must be a positive number of seconds.");

        // 5. Operating points & water validation.
        if (opCount > OptimizationRecords.MaxOperatingPoints)
            return Refused("OPT-TOO-MANY-POINTS", $"At most {OptimizationRecords.MaxOperatingPoints} operating points are supported.");
        try
        {
            _ = WaterTable.At(request.Water.TemperatureC, request.Water.SalinityGPerKg);
        }
        catch (ContractError ex)
        {
            return Refused(ex.Code, ex.Reason ?? "Water temperature/salinity outside ITTC 0-50 C table.");
        }

        var opIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in request.OperatingPoints)
        {
            if (string.IsNullOrWhiteSpace(op.Id) || !opIds.Add(op.Id))
                return Refused("OPT-OP-DUPLICATE", $"Operating point '{op.Id}' is missing or duplicated.");
            if (!double.IsFinite(op.SpeedMetersPerSecond) || op.SpeedMetersPerSecond <= 0)
                return Refused("ANA-SPEED-NOT-POSITIVE", $"Operating point '{op.Label}' requires a positive speed.");
            if (!double.IsFinite(op.RequiredLoadN) || op.RequiredLoadN <= 0)
                return Refused("ANA-INPUT-LOAD", $"Operating point '{op.Label}' requires a positive load (N).");
            if (!double.IsFinite(op.PAtm) || op.PAtm <= 0)
                return Refused("OPT-OP-PATM", $"Operating point '{op.Label}' requires positive atmospheric pressure.");
            if (op.HRefMeters is { } h && (!double.IsFinite(h) || h <= 0))
                return Refused("OPT-OP-DEPTH", $"Operating point '{op.Label}' requires positive depth h_ref.");
        }

        // 6. Objective weights normalization & check.
        double weightSum = 0;
        var normalizedObjectives = new List<OptimizationObjectiveTerm>(request.Objectives.Count);
        foreach (var obj in request.Objectives)
        {
            if (!opIds.Contains(obj.PointId))
                return Refused("OPT-OBJ-POINT", $"Objective references unknown operating point '{obj.PointId}'.");
            if (obj.Metric is not (OptimizationRecords.MetricDragRatio or OptimizationRecords.MetricLiftToDrag))
                return Refused("OPT-OBJ-METRIC", $"Unsupported objective metric '{obj.Metric}'.");
            if (!double.IsFinite(obj.Weight) || obj.Weight <= 0)
                return Refused("OPT-OBJ-WEIGHT", $"Objective weight for '{obj.PointId}' must be positive.");
            weightSum += obj.Weight;
        }
        if (!(weightSum > 0))
            return Refused("OPT-OBJ-WEIGHT", "Objective weights must sum to a positive number.");
        double running = 0;
        for (int i = 0; i < request.Objectives.Count; i++)
        {
            var o = request.Objectives[i];
            double w = i == request.Objectives.Count - 1 ? 1.0 - running : o.Weight / weightSum;
            running += w;
            normalizedObjectives.Add(o with { Weight = w });
        }

        // 7. Variable bounds check against current FoilDSL.
        var snap = session.Snapshot();
        var inspected = session.InspectAccepted();
        if (inspected.Geometry.Status != GeometryStatus.Certified)
            return Refused("DSL-NOT-ASSESSED", "Accepted geometry must pass geometry checks before queueing optimization.");
        var controls = FoilSource.MasterCurveControls(snap.Source);
        var controlSet = new HashSet<(string Channel, string VertexId)>(controls.Select(c => (c.Channel, c.VertexId)));

        foreach (var v in request.Variables)
        {
            if (!controlSet.Contains((v.Channel, v.VertexId)))
                return Refused("OPT-VAR-TARGET", $"Design variable '{v.Id}' does not match any control point on '{v.Channel}'.");
            if (!double.IsFinite(v.LowerBound) || !double.IsFinite(v.UpperBound) || !double.IsFinite(v.BaselineValue))
                return Refused("OPT-VAR-BOUNDS", $"Design variable '{v.Id}' has non-finite bounds.");
            if (v.LowerBound > v.BaselineValue || v.BaselineValue > v.UpperBound)
                return Refused("OPT-VAR-BOUNDS", $"Design variable '{v.Id}' baseline must lie inside [lower, upper].");
            if (!v.Frozen && !(v.LowerBound < v.UpperBound))
                return Refused("OPT-VAR-BOUNDS", $"Free design variable '{v.Id}' must have lower < upper.");
        }

        // 7b. Every section of the wing needs a sourced maximum lift for a stall margin; the Reynolds number is judged per strip in the engine.
        if (stallRow is not null)
        {
            var sections = RunPolarResolver.SectionsAt(snap.Source, method.Settings.SectionEtas ?? [0.0, 1.0]);
            if (sections.Values.DistinctBy(s => s.ProfileHash).Any(s => !SectionMaxLift.IsNaca0012(s)))
                return Refused(SectionMaxLift.UnsourcedCode, OptimizationCopy.StallUnsourcedRefusal);
        }

        // 7c. FR-204: a starting wing that cannot be sized, or that is over the stated limit, is refused here and not queued.
        if (stiffnessRule is not null)
        {
            var (sized, sizingCode) = StiffnessScreen.TipDeflection(snap.Source, request.OperatingPoints, size);
            if (sizingCode is not null)
                return Refused(sizingCode, OptimizationCopy.StartingWingNotSizedRefusal(sizingCode, statedLimit is not null));
            if (statedLimit is { } limit && sized is { } start)
            {
                if (start > limit)
                    return Refused(StiffnessScreen.LimitStartCode, OptimizationCopy.StartingWingOverLimitRefusal(start, limit, StiffnessScreen.LoadN(request.OperatingPoints)));
                tierNote = $"{tierNote} {OptimizationCopy.LimitPreviewStatement(start, limit, hasUnfrozenThickness)}";
            }
        }

        // 8. Build canonical OptimizationDefinition.
        RunMethod runMethod = request.Tier == SweepRecords.TierEstimator ? WingEstimator.Method : method.Method;
        RunSettings runSettings = request.Tier == SweepRecords.TierEstimator ? WingEstimator.Settings(method.Settings) : method.Settings;
        string settingsHash = RunRecord.SettingsHash(runSettings);

        var definition = new OptimizationDefinition(
            Tier: request.Tier,
            Algorithm: OptimizationRecords.AlgorithmPatternNelderMead,
            DesignRef: new SweepDesignRef(snap.AcceptedId, snap.SurfaceHash),
            GoalStateRef: request.GoalStateRef,
            Water: request.Water,
            Method: runMethod,
            SettingsHash: settingsHash,
            OperatingPoints: request.OperatingPoints.ToArray(),
            Objectives: normalizedObjectives.ToArray(),
            Constraints: request.Constraints.ToArray(),
            Variables: request.Variables.ToArray(),
            RobustnessRule: string.IsNullOrWhiteSpace(request.RobustnessRule) ? "nominal" : request.RobustnessRule.Trim(),
            MaxEvaluations: request.MaxEvaluations,
            WallBudgetSeconds: request.WallBudgetSeconds,
            Seed: request.Seed,
            StiffnessRule: stiffnessRule);

        // 9. Drela undersampling advisory (non-blocking, Spec A5.9).
        bool undersampled = opCount * 8 < freeCount;

        return new OptimizationPreview(
            Definition: definition,
            CanQueue: true,
            RefusalCode: null,
            RefusalMessage: null,
            AdvisoryCode: undersampled ? UndersampledCode : null,
            AdvisoryMessage: undersampled ? OptimizationCopy.UndersampledAdvisory : null,
            OperatingPointCount: opCount,
            FreeVariableCount: freeCount,
            PointsPerFreeVariable: ratio,
            MaxEvaluations: request.MaxEvaluations,
            TierEnvelopeNote: tierNote,
            CavitationNote: cavNote,
            ConstraintSummaryRows: constraintSummary);
    }
}
