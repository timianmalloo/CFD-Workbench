using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core;

// Area 4 Local VLM/Strip Multipoint Optimization Loop (docs/design/local-optimization.md §1, Spec A5.9, XS-02, RES-05, CAND-01, COMMIT-01).
// Pure zero-I/O STORE-SUBSET durable records, BLAKE3 hashes, structural store checks, and IO1-IO12 telemetry.

/// <summary>One multipoint operating condition solved at load (ANA-05) during an optimization experiment.</summary>
public sealed record OptimizationOperatingPoint(
    string Id,
    string Label,
    double SpeedMetersPerSecond,
    double? HRefMeters,
    string Datum,
    double PAtm,
    double RequiredLoadN);

/// <summary>One dimensionless objective term on one operating point (D_k/D_k(x0) or L/D) with positive weight.</summary>
public sealed record OptimizationObjectiveTerm(
    string PointId,
    string Metric,
    double Weight,
    string Basis);

/// <summary>One optimization constraint row (Goal-state rows, A_cav <= 5e-4, -Cp_min, or structural proxy).</summary>
public sealed record OptimizationConstraintRow(
    string Id,
    string Kind,
    double Limit,
    string Unit,
    string Provenance,
    string? PointId = null);

/// <summary>One master-curve control variable in the optimization design vector (thickness frozen by default per A5.9).</summary>
public sealed record OptimizationVariable(
    string Id,
    string Channel,
    string VertexId,
    double BaselineValue,
    double LowerBound,
    double UpperBound,
    bool Frozen);

/// <summary>
/// The stiffness rule of one optimization: the relative floor, or a limit that a person stated. <paramref name="Basis"/> names every input
/// of the sizing that is not stored beside it; a stated limit also stores its construction and laminate, without which its value has no
/// meaning. An optional part that is absent is not written.
/// </summary>
public sealed record OptimizationStiffnessRule(
    string Rule,
    string Basis,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? MaxTipDeflectionPercentSemispan = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Construction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LaminateId = null);

/// <summary>Authored inputs of an Area 4 multipoint optimization experiment; immutable once Queued (XS-02, XS-03).</summary>
public sealed record OptimizationDefinition(
    string Tier,
    string Algorithm,
    SweepDesignRef DesignRef,
    SweepGoalStateRef? GoalStateRef,
    WaterRecord Water,
    RunMethod Method,
    string SettingsHash,
    IReadOnlyList<OptimizationOperatingPoint> OperatingPoints,
    IReadOnlyList<OptimizationObjectiveTerm> Objectives,
    IReadOnlyList<OptimizationConstraintRow> Constraints,
    IReadOnlyList<OptimizationVariable> Variables,
    string RobustnessRule,
    int MaxEvaluations,
    double WallBudgetSeconds,
    int Seed,
    // Absent in a record of an older build. The attribute keeps that record's hash and bytes; the default lets it be read.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OptimizationStiffnessRule? StiffnessRule = null);

/// <summary>Per-operating-point evaluation metrics for one candidate vector (non-additive).</summary>
public sealed record OptimizationPointEvaluation(
    string PointId,
    double? SolvedAlphaDeg,
    double? Cl,
    double? CdNcrit2,
    double? CdNcrit4,
    double? DragN,
    double? LiftToDrag,
    double? CpMin,
    double? CriticalSpeedMps,
    double? CavitationArea,
    double? RootBendingMomentNm,
    double? IntegratedBendingMomentNm,
    double? ObjectiveValue,
    bool Feasible,
    string? RefusalCode);

/// <summary>
/// One deterministic evaluation inside an optimization loop (index 0 = baseline x0).
/// Non-computable or refused designs keep Feasible = false and ObjectiveScalar = null (never zero).
/// </summary>
public sealed record OptimizationEvaluation(
    int EvaluationIndex,
    IReadOnlyList<double> Vector,
    string? SurfaceHash,
    bool Feasible,
    string? RefusalCode,
    double? ObjectiveScalar,
    double? MinCriticalSpeedMps,
    double? MaxCavitationArea,
    double? MaxSuctionNegCp,
    double? RootBendingMomentNm,
    double? IntegratedBendingMomentNm,
    double? TipTwistDeg,
    IReadOnlyList<OptimizationPointEvaluation> PointMetrics,
    double WallMs);

/// <summary>
/// A Pareto-non-dominated feasible evaluation designated on the COMMIT-01 ladder (CAND-01).
/// Never accepted geometry until explicit user handoff via <see cref="AuthoringSession.HandoffOptimizationCandidate"/>.
/// </summary>
public sealed record OptimizationCandidate(
    string CandidateId,
    int EvaluationIndex,
    string LadderRung,
    string TerminationReason,
    int EvaluationsUsed,
    string SurfaceHash,
    string[] FoilDslBase64Chunks,
    double ObjectiveScalar,
    double? MinCriticalSpeedMps,
    double? MaxCavitationArea,
    double? BaselineObjectiveDeltaPercent,
    string ProvenanceSummary);

/// <summary>Lifecycle transition kind on an <see cref="OptimizationExperiment"/>.</summary>
[JsonConverter(typeof(OptimizationEventKindConverter))]
public enum OptimizationEventKind { Queued, CancelRequested, Archived, CandidateAccepted }

/// <summary>One append-only lifecycle transition on an optimization experiment.</summary>
public sealed record OptimizationEvent(
    int Sequence,
    OptimizationEventKind Kind,
    DateTimeOffset AtUtc,
    string? Reason = null,
    string? ReferenceId = null);

/// <summary>
/// Aggregate root of an Area 4 local optimization experiment stored under optional top-level
/// <c>optimizations</c> on <c>cfdw-project-2</c>.
/// </summary>
public sealed record OptimizationExperiment(
    string Id,
    string SeriesId,
    int Version,
    string? ParentExperimentId,
    string Name,
    string DefinitionHash,
    OptimizationDefinition Definition,
    BackendPin? BackendPin,
    IReadOnlyList<OptimizationEvent> Events,
    IReadOnlyList<OptimizationEvaluation> Evaluations,
    IReadOnlyList<OptimizationCandidate> Candidates)
{
    [JsonIgnore]
    public bool IsQueued => Events.Any(ev => ev.Kind == OptimizationEventKind.Queued);

    [JsonIgnore]
    public bool IsArchived => Events.Any(ev => ev.Kind == OptimizationEventKind.Archived);
}

/// <summary>Per-experiment integrity recomputed on every read (stored hashes are never trusted).</summary>
public enum OptimizationIntegrity { Intact, PayloadFailedCheck }

/// <summary>One stored optimization experiment and its recomputed integrity.</summary>
public sealed record StoredOptimizationExperiment(OptimizationExperiment Experiment, OptimizationIntegrity Integrity);

/// <summary>Normal-path optimization telemetry fields (docs/design/local-optimization.md §4, IO1-IO12; null = not recorded).</summary>
public sealed record OptimizationTelemetry
{
    public string? ExperimentId { get; init; }
    public int? Version { get; init; }
    public string? Tier { get; init; }
    public string? Algorithm { get; init; }
    public int? FreeVariables { get; init; }
    public int? OperatingPoints { get; init; }
    public int? EvaluationsBudget { get; init; }
    public int? EvaluationsRun { get; init; }
    public int? FeasibleCount { get; init; }
    public int? CandidateCount { get; init; }
    public string? TerminationReason { get; init; }
    public bool? Cancelled { get; init; }
    public double? WallMs { get; init; }
    public double? CancelLatencyMs { get; init; }
    public int? DocumentBytes { get; init; }
    public string? CandidateId { get; init; }
    public string? AcceptedId { get; init; }
}

/// <summary>Canonical constants, hashes, chunking, and structural store invariants for Area 4 Optimization (XS-02, RES-05, CAND-01).</summary>
public static class OptimizationRecords
{
    public const int MaxEvaluationsCap = 120;
    public const int MinEvaluations = 2;
    public const int MaxOperatingPoints = 16;
    public const int MaxVariables = 32;
    public const int MaxCandidates = 16;
    public const int MaxNameLength = 120;
    public const int MaxChunkRawBytes = 768; // 768 raw bytes -> 1,024 Base64 chars (strictly <= 4,096 B/line cap)
    public const double DefaultCavitationAreaLimit = 5e-4;
    public const double CavitationAreaSmoothnessK = 10.0;
    public const string CavitationAreaProvenance = "Inferred on the 2D strip-Cp basis; spike Q-A_cav";

    public const string MetricDragRatio = "drag-ratio";
    public const string MetricLiftToDrag = "lift-to-drag";

    public const string AlgorithmPatternNelderMead = "pattern-nelder-mead";

    public const string ConstraintCavitationArea = "cavitation-area";
    public const string ConstraintSuctionCpMin = "suction-cp-min";
    public const string ConstraintStallMargin = "stall-margin";
    public const string ConstraintRootBendingMoment = "root-bending-moment";
    public const string ConstraintIntegratedBendingMoment = "integrated-bending-moment";
    public const string ConstraintTipTwist = "tip-twist";

    /// <summary>A candidate of the VLM + strip search, stamped from that search's own evaluations: nothing re-checks it (FR-224).</summary>
    public const string LadderRungVlmStripSearched = "vlm-strip-searched";
    /// <summary>What runs before FR-224 stored for the same candidate. Read only: a stored record is never rewritten.</summary>
    public const string LadderRungVlmCheckedStored = "vlm-checked";
    public const string LadderRungSurrogateCandidate = "surrogate-candidate";

    public const string StiffnessRelativeFloor = "relative-floor";
    public const string StiffnessStatedLimit = "stated-limit";
    /// <summary>Load factor 1 on the largest required load of the operating points, elliptic over the span; fibre bias 0; aerodynamic centre
    /// and elastic axis at 0.25 of the chord; with the relative floor, a solid section of ud-sm-carbon-135.</summary>
    public const string StiffnessBasisMaxPointLoad = "one-g-max-point-load/1";

    public static readonly string[] EditableChannels = ["leading", "trailing", "dihedral", "twist", "thickness"];
    public static readonly string[] StructuralProxyKinds =
    [
        ConstraintRootBendingMoment,
        ConstraintIntegratedBendingMoment,
        ConstraintTipTwist
    ];

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Regex Hex64 = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    public static bool IsStructuralProxy(string kind) =>
        StructuralProxyKinds.Contains(kind, StringComparer.Ordinal);

    /// <summary>A free control of any channel but twist and dihedral may change a section's size (FR-204). The stored basis /1 rests on
    /// this set.</summary>
    public static bool FreesASectionSize(IEnumerable<OptimizationVariable> variables) =>
        variables.Any(v => !v.Frozen && v.Channel is not ("twist" or "dihedral"));

    /// <summary>BLAKE3 over JCS of the canonical <see cref="OptimizationDefinition"/>.</summary>
    public static string DefinitionHash(OptimizationDefinition definition) =>
        Blake3Jcs(Canonical(JsonSerializer.SerializeToElement(definition, Options)));

    public static OptimizationExperiment Seal(OptimizationExperiment experiment) =>
        experiment with { DefinitionHash = DefinitionHash(experiment.Definition) };

    /// <summary>Recomputes <see cref="OptimizationExperiment.DefinitionHash"/> on read; never trusts stored hashes.</summary>
    public static bool Verify(OptimizationExperiment experiment)
    {
        try
        {
            return experiment.DefinitionHash == DefinitionHash(experiment.Definition);
        }
        catch (ContractError) { return false; }
    }

    /// <summary>Encodes candidate FoilDSL bytes into canonical Base64 chunks (&lt;= 1,024 chars each, honoring 4,096 B/line cap).</summary>
    public static string[] ChunkBytes(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        Guard.Require(bytes.Length > 0 && bytes.Length <= 1_048_576, "DOC-SIZE");
        int count = (bytes.Length + MaxChunkRawBytes - 1) / MaxChunkRawBytes;
        var chunks = new string[count];
        for (int i = 0; i < count; i++)
        {
            int offset = i * MaxChunkRawBytes;
            int len = Math.Min(MaxChunkRawBytes, bytes.Length - offset);
            chunks[i] = Convert.ToBase64String(bytes, offset, len);
        }
        return chunks;
    }

    /// <summary>Decodes canonical Base64 chunks back into FoilDSL UTF-8 bytes with strict size &amp; padding validation.</summary>
    public static byte[] DecodeChunks(string[] chunks)
    {
        Guard.Require(chunks is not null && chunks.Length > 0, "DOC-SCHEMA");
        var result = new List<byte>();
        for (int i = 0; i < chunks!.Length; i++)
        {
            string chunk = chunks[i];
            Guard.Require(chunk is not null && chunk.Length is > 0 and <= 1024 && chunk.Length % 4 == 0, "DOC-SCHEMA");
            byte[] part;
            try { part = Convert.FromBase64String(chunk!); }
            catch (FormatException) { throw new ContractError("DOC-SCHEMA"); }
            Guard.Require(Convert.ToBase64String(part) == chunk, "DOC-SCHEMA");
            Guard.Require(result.Count + part.Length <= 1_048_576, "DOC-SIZE");
            if (i + 1 < chunks.Length) Guard.Require(!chunk!.Contains('='), "DOC-SCHEMA");
            result.AddRange(part);
        }
        return result.ToArray();
    }

    internal static void Check(
        IReadOnlyList<OptimizationExperiment> optimizations,
        Func<string, bool> acceptedExists,
        Func<string, string?> surfaceHashOf)
    {
        Guard.Require(optimizations is not null && optimizations.Count > 0, "DOC-SCHEMA");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var seriesVersions = new HashSet<(string SeriesId, int Version)>();
        var byId = new Dictionary<string, OptimizationExperiment>(StringComparer.Ordinal);
        var candidateIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var exp in optimizations!)
        {
            Guard.Require(Present(exp) && Present(exp.Id, exp.SeriesId, exp.Name, exp.DefinitionHash,
                exp.Definition, exp.Events, exp.Evaluations, exp.Candidates), "DOC-SCHEMA");
            NativeProject.Uuid(exp.Id);
            NativeProject.Uuid(exp.SeriesId);
            if (exp.ParentExperimentId is not null) NativeProject.Uuid(exp.ParentExperimentId);
            Guard.Require(ids.Add(exp.Id), "DOC-OPT-ID");
            Guard.Require(exp.Version >= 1 && seriesVersions.Add((exp.SeriesId, exp.Version)), "DOC-OPT-VERSION");
            Guard.Require(exp.Name.Length > 0 && exp.Name.Length <= MaxNameLength, "DOC-SCHEMA");
            RequireHash(exp.DefinitionHash);

            CheckDefinition(exp.Definition, acceptedExists, surfaceHashOf);
            CheckEventsAndPin(exp);
            CheckEvaluations(exp);
            CheckCandidates(exp, candidateIds);

            byId[exp.Id] = exp;
        }

        foreach (var exp in optimizations)
        {
            if (exp.ParentExperimentId is not null)
            {
                Guard.Require(byId.TryGetValue(exp.ParentExperimentId, out var parent) &&
                              parent!.SeriesId == exp.SeriesId && parent.Version < exp.Version, "DOC-REFERENCE");
            }
        }
    }

    private static void CheckDefinition(
        OptimizationDefinition def,
        Func<string, bool> acceptedExists,
        Func<string, string?> surfaceHashOf)
    {
        Guard.Require(Present(def.Tier, def.Algorithm, def.DesignRef, def.Water, def.Method, def.SettingsHash,
            def.OperatingPoints, def.Objectives, def.Constraints, def.Variables, def.RobustnessRule), "DOC-SCHEMA");
        Guard.Require(def.Tier is SweepRecords.TierVlmStrip or SweepRecords.TierEstimator, "DOC-SCHEMA");
        Guard.Require(def.Algorithm == AlgorithmPatternNelderMead, "DOC-SCHEMA");
        Guard.Require(Present(def.DesignRef.AcceptedId, def.DesignRef.SurfaceHash), "DOC-SCHEMA");
        NativeProject.Uuid(def.DesignRef.AcceptedId);
        RequireHash(def.DesignRef.SurfaceHash);
        Guard.Require(acceptedExists(def.DesignRef.AcceptedId), "DOC-REFERENCE");
        Guard.Require(surfaceHashOf(def.DesignRef.AcceptedId) == def.DesignRef.SurfaceHash, "DOC-INTEGRITY");

        if (def.GoalStateRef is not null)
        {
            Guard.Require(Present(def.GoalStateRef.GoalStateId, def.GoalStateRef.ContentHash), "DOC-SCHEMA");
            NativeProject.Uuid(def.GoalStateRef.GoalStateId);
            RequireHash(def.GoalStateRef.ContentHash);
        }

        RequireHash(def.Water.TableHash);
        RequireHash(def.SettingsHash);
        Guard.Require(Present(def.Water.Source, def.Method.Id, def.Method.Version), "DOC-SCHEMA");
        RequireFinite(def.Water.TemperatureC, def.Water.SalinityGPerKg, def.Water.Rho, def.Water.Nu, def.Water.Pv, def.WallBudgetSeconds);
        Guard.Require(def.MaxEvaluations is >= MinEvaluations and <= MaxEvaluationsCap, "DOC-SCHEMA");
        Guard.Require(def.WallBudgetSeconds > 0, "DOC-SCHEMA");

        // Multipoint invariant (Spec A5.9, XS-02): at least 2 operating points, every point solved at positive load.
        Guard.Require(def.OperatingPoints.Count is >= 2 and <= MaxOperatingPoints, "DOC-SCHEMA");
        var opIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in def.OperatingPoints)
        {
            Guard.Require(Present(op) && Present(op.Id, op.Label, op.Datum) && op.Id.Length > 0 && opIds.Add(op.Id), "DOC-SCHEMA");
            RequireFinite(op.SpeedMetersPerSecond, op.PAtm, op.RequiredLoadN);
            RequireFinite(op.HRefMeters);
            Guard.Require(op.SpeedMetersPerSecond > 0 && op.PAtm > 0 && op.RequiredLoadN > 0, "DOC-SCHEMA");
            Guard.Require(op.HRefMeters is null || op.HRefMeters.Value > 0, "DOC-SCHEMA");
        }

        // Dimensionless objectives covering at least 2 distinct operating points.
        Guard.Require(def.Objectives.Count >= 2, "DOC-SCHEMA");
        double weightSum = 0;
        var objPointIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var obj in def.Objectives)
        {
            Guard.Require(Present(obj) && Present(obj.PointId, obj.Metric, obj.Basis), "DOC-SCHEMA");
            Guard.Require(opIds.Contains(obj.PointId), "DOC-SCHEMA");
            Guard.Require(obj.Metric is MetricDragRatio or MetricLiftToDrag, "DOC-SCHEMA");
            RequireFinite(obj.Weight);
            Guard.Require(obj.Weight > 0, "DOC-SCHEMA");
            weightSum += obj.Weight;
            objPointIds.Add(obj.PointId);
        }
        Guard.Require(objPointIds.Count >= 2 && Math.Abs(weightSum - 1.0) <= 1e-6, "DOC-SCHEMA");

        // Constraints (including A_cav and optional structural proxies).
        bool hasStructuralProxy = false;
        var constraintIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in def.Constraints)
        {
            Guard.Require(Present(row) && Present(row.Id, row.Kind, row.Unit, row.Provenance) && constraintIds.Add(row.Id), "DOC-SCHEMA");
            RequireFinite(row.Limit);
            Guard.Require(row.Kind is ConstraintCavitationArea or ConstraintSuctionCpMin or ConstraintStallMargin
                or ConstraintRootBendingMoment or ConstraintIntegratedBendingMoment or ConstraintTipTwist, "DOC-SCHEMA");
            if (row.PointId is not null) Guard.Require(opIds.Contains(row.PointId), "DOC-SCHEMA");
            if (IsStructuralProxy(row.Kind)) hasStructuralProxy = true;
        }

        // Design vector: at least 1 free variable; thickness frozen unless structural proxy exists (Spec A5.9).
        Guard.Require(def.Variables.Count is >= 1 and <= MaxVariables, "DOC-SCHEMA");
        var varIds = new HashSet<string>(StringComparer.Ordinal);
        int freeCount = 0;
        foreach (var v in def.Variables)
        {
            Guard.Require(Present(v) && Present(v.Id, v.Channel, v.VertexId) && varIds.Add(v.Id), "DOC-SCHEMA");
            Guard.Require(EditableChannels.Contains(v.Channel, StringComparer.Ordinal), "DOC-SCHEMA");
            RequireFinite(v.BaselineValue, v.LowerBound, v.UpperBound);
            Guard.Require(v.LowerBound <= v.BaselineValue && v.BaselineValue <= v.UpperBound, "DOC-SCHEMA");
            if (!v.Frozen)
            {
                Guard.Require(v.LowerBound < v.UpperBound, "DOC-SCHEMA");
                if (v.Channel == "thickness") Guard.Require(hasStructuralProxy, "DOC-SCHEMA");
                freeCount++;
            }
        }
        Guard.Require(freeCount >= 1, "DOC-SCHEMA");
        if (def.StiffnessRule is { } rule) CheckStiffnessRule(rule, def.Variables);
    }

    private static void CheckStiffnessRule(OptimizationStiffnessRule rule, IReadOnlyList<OptimizationVariable> variables)
    {
        Guard.Require(rule.Basis == StiffnessBasisMaxPointLoad, "DOC-SCHEMA");
        switch (rule.Rule)
        {
            case StiffnessRelativeFloor:
                Guard.Require(rule is { MaxTipDeflectionPercentSemispan: null, Construction: null, LaminateId: null }, "DOC-SCHEMA");
                Guard.Require(FreesASectionSize(variables), "DOC-SCHEMA");
                break;
            case StiffnessStatedLimit:
                Guard.Require(rule.MaxTipDeflectionPercentSemispan is { } limit && double.IsFinite(limit) && limit > 0, "DOC-SCHEMA");
                Guard.Require(!string.IsNullOrEmpty(rule.Construction) && !string.IsNullOrEmpty(rule.LaminateId), "DOC-SCHEMA");
                break;
            default:
                throw new ContractError("DOC-SCHEMA");
        }
    }

    private static void CheckEventsAndPin(OptimizationExperiment exp)
    {
        bool seenQueued = false;
        bool seenArchived = false;
        for (int i = 0; i < exp.Events.Count; i++)
        {
            var ev = exp.Events[i];
            Guard.Require(Present(ev) && ev.Sequence == i, "DOC-SCHEMA");
            switch (ev.Kind)
            {
                case OptimizationEventKind.Queued:
                    Guard.Require(!seenQueued && i == 0, "DOC-SCHEMA");
                    seenQueued = true;
                    break;
                case OptimizationEventKind.CancelRequested:
                case OptimizationEventKind.CandidateAccepted:
                    Guard.Require(seenQueued, "DOC-SCHEMA");
                    break;
                case OptimizationEventKind.Archived:
                    Guard.Require(seenQueued && !seenArchived, "DOC-SCHEMA");
                    seenArchived = true;
                    break;
            }
        }

        if (seenQueued)
        {
            Guard.Require(exp.BackendPin is not null && Present(exp.BackendPin.Id, exp.BackendPin.Substrate,
                exp.BackendPin.Tier, exp.BackendPin.MethodId, exp.BackendPin.MethodVersion, exp.BackendPin.SettingsHash), "DOC-SCHEMA");
            Guard.Require(exp.BackendPin!.Tier == exp.Definition.Tier &&
                          exp.BackendPin.MethodId == exp.Definition.Method.Id &&
                          exp.BackendPin.MethodVersion == exp.Definition.Method.Version &&
                          exp.BackendPin.SettingsHash == exp.Definition.SettingsHash, "DOC-SCHEMA");
        }
        else
        {
            Guard.Require(exp.Evaluations.Count == 0 && exp.Candidates.Count == 0, "DOC-SCHEMA");
        }
    }

    private static void CheckEvaluations(OptimizationExperiment exp)
    {
        Guard.Require(exp.Evaluations.Count <= exp.Definition.MaxEvaluations + 1, "DOC-SCHEMA");
        for (int i = 0; i < exp.Evaluations.Count; i++)
        {
            var eval = exp.Evaluations[i];
            Guard.Require(Present(eval) && Present(eval.Vector, eval.PointMetrics), "DOC-SCHEMA");
            Guard.Require(eval.EvaluationIndex == i, "DOC-SCHEMA");
            Guard.Require(eval.Vector.Count == exp.Definition.Variables.Count, "DOC-SCHEMA");
            foreach (double val in eval.Vector) Guard.Require(double.IsFinite(val), "DOC-SCHEMA");
            if (eval.SurfaceHash is not null) RequireHash(eval.SurfaceHash);
            RequireFinite(eval.WallMs);
            RequireFinite(eval.ObjectiveScalar, eval.MinCriticalSpeedMps, eval.MaxCavitationArea,
                eval.MaxSuctionNegCp, eval.RootBendingMomentNm, eval.IntegratedBendingMomentNm, eval.TipTwistDeg);
            if (eval.Feasible)
            {
                Guard.Require(eval.ObjectiveScalar.HasValue && eval.SurfaceHash is not null, "DOC-SCHEMA");
            }
        }
    }

    private static void CheckCandidates(OptimizationExperiment exp, HashSet<string> candidateIds)
    {
        Guard.Require(exp.Candidates.Count <= MaxCandidates, "DOC-SCHEMA");
        foreach (var cand in exp.Candidates)
        {
            Guard.Require(Present(cand) && Present(cand.CandidateId, cand.LadderRung, cand.TerminationReason,
                cand.SurfaceHash, cand.FoilDslBase64Chunks, cand.ProvenanceSummary), "DOC-SCHEMA");
            NativeProject.Uuid(cand.CandidateId);
            Guard.Require(candidateIds.Add(cand.CandidateId), "DOC-OPT-CANDIDATE-ID");
            Guard.Require(cand.EvaluationIndex >= 0 && cand.EvaluationIndex < exp.Evaluations.Count, "DOC-REFERENCE");
            var eval = exp.Evaluations[cand.EvaluationIndex];
            Guard.Require(eval.Feasible && eval.SurfaceHash == cand.SurfaceHash, "DOC-REFERENCE");
            Guard.Require(cand.LadderRung is LadderRungVlmStripSearched or LadderRungVlmCheckedStored or LadderRungSurrogateCandidate, "DOC-SCHEMA");
            RequireHash(cand.SurfaceHash);
            RequireFinite(cand.ObjectiveScalar);
            RequireFinite(cand.MinCriticalSpeedMps, cand.MaxCavitationArea, cand.BaselineObjectiveDeltaPercent);
            _ = DecodeChunks(cand.FoilDslBase64Chunks);
        }
    }

    private static bool Present(params object?[] values) => values.All(v => v is not null);
    private static void RequireHash(string? hash) => Guard.Require(hash is not null && Hex64.IsMatch(hash), "DOC-INTEGRITY");
    private static void RequireFinite(params double[] values) => Guard.Require(values.All(double.IsFinite), "DOC-SCHEMA");
    private static void RequireFinite(params double?[] values) => Guard.Require(values.All(v => v is null || double.IsFinite(v.Value)), "DOC-SCHEMA");
    private static string Blake3Jcs(object? canonical) => Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(canonical)));

    private static object? Canonical(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject()
            .ToDictionary(m => m.Name, m => Canonical(m.Value), StringComparer.Ordinal) as IDictionary<string, object?>,
        JsonValueKind.Array => element.EnumerateArray().Select(Canonical).ToList(),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };
}

internal sealed class OptimizationEventKindConverter : JsonConverter<OptimizationEventKind>
{
    public override OptimizationEventKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("optimization event kind must be a string");
        return reader.GetString() switch
        {
            "queued" => OptimizationEventKind.Queued,
            "cancel-requested" => OptimizationEventKind.CancelRequested,
            "archived" => OptimizationEventKind.Archived,
            "candidate-accepted" => OptimizationEventKind.CandidateAccepted,
            _ => throw new JsonException("unknown optimization event kind")
        };
    }

    public override void Write(Utf8JsonWriter writer, OptimizationEventKind value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value switch
        {
            OptimizationEventKind.Queued => "queued",
            OptimizationEventKind.CancelRequested => "cancel-requested",
            OptimizationEventKind.Archived => "archived",
            OptimizationEventKind.CandidateAccepted => "candidate-accepted",
            _ => throw new JsonException("unknown optimization event kind")
        });
    }
}
