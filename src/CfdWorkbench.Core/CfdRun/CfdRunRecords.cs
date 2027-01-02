using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// Additive <c>cfdw-project-2</c> top-level <c>cfd</c> envelope (docs/design/cfd-run-pipeline.md §2).
/// Complete container (<c>runs</c>, <c>fieldEvidence</c>, <c>candidates</c>) landed in W10-RUN so W10-RESULTS
/// builds directly on it without reshaping <see cref="Envelope"/>.
/// Strictly pure zero-I/O (recursive STORE-SUBSET verified).
/// </summary>
public sealed record CfdRecords(
    IReadOnlyList<CfdRunRecord> Runs,
    IReadOnlyList<FieldEvidenceRecord> FieldEvidence,
    IReadOnlyList<CandidateRecord> Candidates);

public sealed record CfdBackendPin(
    string Backend,
    string Version,
    string Substrate,
    string BuildId,
    string PinDigest,
    bool VerifiedInstall);

public sealed record RegionLayerCoverage(
    string Region,
    int MinLayers,
    double FractionAtLeast20,
    double FractionAtLeast10,
    int Faces = 0);

/// <summary>
/// R5 (Ruling 315): the meshed wing patch against the staged STL. Area deviation is (patch - STL half wetted) / STL;
/// the box deviation is the largest per-axis gap between the patch and STL bounding boxes, in metres.
/// </summary>
public sealed record WingGeometryDeviation(
    double PatchAreaSquareMeters,
    double ExpectedAreaSquareMeters,
    double AreaDeviationFraction,
    double MaxAxisDeviationMeters);

/// <summary>
/// One reason of a refused mesh. <paramref name="State"/> says whether <paramref name="Observed"/> is a measured number (<see cref="MeshFailureState"/>);
/// a row saved before it has none, and is read by <see cref="MeshFailureState.WasMeasured"/>. <paramref name="Place"/> is where on the foil, and
/// <paramref name="PlaceUnavailable"/> why it is not known.
/// </summary>
public sealed record MeshGateFailure(
    string Measure,
    double Observed,
    double Threshold,
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? State = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdMeshPlace? Place = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PlaceUnavailable = null);

/// <summary>
/// A place of a mesh on the foil: x aft from the root's leading edge, y along the span, z up, in metres (<paramref name="Frame"/> "foil").
/// <paramref name="AwayMeters"/>: beyond the tip, behind the trailing edge or off the surface for a place in the water, else the way in from the tip.
/// <paramref name="ChordFraction"/>: along the section there, or along the tip for a place beyond it.
/// </summary>
public sealed record CfdMeshPlace(double X, double Y, double Z, string Frame, string Part, string Source, double AwayMeters, double ChordFraction);

/// <summary>Whether a number of a failure was measured. It is never read off the number in a new row.</summary>
public static class MeshFailureState
{
    public const string Measured = "measured", Missing = "missing";

    // The gate read these four as 0 where nothing was measured, so in a row without a state a 0 is not known, and nobody can tell it from a measured one.
    private static readonly HashSet<string> ZeroWasMissing = new(StringComparer.Ordinal) { "MinStructuredDeterminant", "MeanStructuredDeterminant", "YPlusMin", "WallFunctionLayerPoints" };

    public static bool WasMeasured(MeshGateFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (failure.State is { } state) return state == Measured;
        return failure.Observed != -1 && !(failure.Observed == 0 && ZeroWasMissing.Contains(failure.Measure))
            && !(failure.Measure is "RegionCoverage" or "WingGeometry" || failure.Measure.EndsWith(":Faces", StringComparison.Ordinal));
    }
}

public sealed record MeshGateResult(
    bool Passed,
    string Branch,
    // Null where checkMesh gave no number; the failure of that measure then says that it is missing.
    double? MaxNonOrthogonalityDeg,
    double? MaxInternalSkewness,
    double? MaxBoundarySkewness,
    double? MinCellVolume,
    double? MinCellDeterminantLayer,
    double? MinCellDeterminantCore,
    double? LayerCoverage20PlusFraction,
    double? LayerCoverage10PlusFraction,
    IReadOnlyList<RegionLayerCoverage> RegionCoverage,
    double? YPlusP95,
    double? YPlusMax,
    bool IsScreenOnly,
    IReadOnlyList<MeshGateFailure> Failures,
    double? MinFaceWeight = null,
    bool DeterminantSplitComputed = false,
    IReadOnlyList<string>? FailedCheckNames = null,
    WingGeometryDeviation? Geometry = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? YPlusP95Basis = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int EvaluatorVersion = 0);

/// <summary>How a run's y+ p95 was measured (FR-072), written beside <c>YPlusP95</c>. A record without a basis predates the field.</summary>
public static class YPlusP95Bases
{
    /// <summary>The smallest y+ with at least 95 % of the wing's wall area at or below it, from the sampled wall faces.</summary>
    public const string AreaWeighted = "area-weighted";

    /// <summary>The field's maximum, used when no wall-face sample was written: it can only fail the gate, never pass it falsely.</summary>
    public const string Max = "max";

    /// <summary>The p95 column of yPlus.dat.</summary>
    public const string Table = "yplus-dat";
}

public sealed record ResidualSummary(
    double MaxInitialResidualRatio,
    double ClWindowMean,
    double CdWindowMean,
    double CmWindowMean,
    double ClHalfBandUi,
    double CdHalfBandUi,
    double ClHalfBandCap,
    double CdHalfBandCap,
    int AveragingWindowIterations,
    // Null: the solver log was not read to the run's last iteration, so what was bounded is not known (Ruling 383, G-02).
    int? TurbulenceBoundingCountInWindow,
    bool RanToIterationLimit,
    bool CriterionMet,
    // How far Cl and Cd still are from the value they are settling to, with its margin (FR-075). Null: not settling, too short a
    // history, or a record saved before the check (one that met its criterion; its label says so).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ClDriftToCome = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? CdDriftToCome = null)
{
    // Manual harvest passes a detached summary to CriterionShortfall. Saved runs already carry BackendPin.
    [JsonIgnore] public bool Su2Unjudged { get; init; }
}

public sealed record CfdRunResources(
    long? Cells,
    int Ranks,
    double WallMs,
    double? CpuSeconds,
    long? PeakRssBytes);

public sealed record CfdCheckpointRecord(
    string TimeDirectory,
    string ManifestHash,
    bool HarvesterValidated,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PolyMeshHash = null);

public sealed record CfdRunStateEvent(
    int Sequence,
    CfdRunState State,
    DateTimeOffset AtUtc,
    string? Code = null,
    string? Reason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ElapsedMs = null);

/// <summary>
/// Where a run was solved, when that was not this computer (docs/specs/azure-cloud-burst.md, A12). It names the kind of place and never the place: no
/// account, no region, no name of a resource. A row without it says nothing of where it ran. The solver stands in the backend pin, the ranks in the resources.
/// </summary>
public sealed record CfdExecution(string Kind, string Provider, string ComputerType, string? Processor, string BundleSha256, string NodePlatform);

/// <summary>The largest distance in one region of the wing (m), its share of the drawn section's largest thickness there, and its place.</summary>
public sealed record CfdShapeRegion(string Region, double MaxMeters, double? ShareOfLocalThickness, double Eta, double ChordFraction);

/// <summary>
/// How far the meshed wall is from the drawn wing, by region (FR-200): a fact of the run, measured before it was meshed. The largest is read from
/// the regions, and what follows from it is <see cref="WingShapeRule"/>'s. <paramref name="MeasureVersion"/>: <see cref="WingShapeDeviation.MeasureVersion"/>.
/// <paramref name="EdgeRadiusMeters"/>: the radius with which the mesher rounds the sharp edges at the most, since it takes less where an edge is too low for it; null where it rounds none, and in every record before the field.
/// </summary>
public sealed record CfdShapeDeviation(string Mesher, int MesherRevision, bool TipAdapted, double? CapRatio, IReadOnlyList<CfdShapeRegion> Regions, int MeasureVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? EdgeRadiusMeters = null);

/// <summary>
/// Who chose the mesher of a run, at which first cell, and whether that mesher was shown on foils of its class (Ruling 457 D2). By default means that
/// nobody did: no mesher was shown on the class and the person named none, so the run took the app's own.
/// </summary>
public sealed record CfdMeshChoice(string Mesher, string ChosenBy, bool ProvenForClass, double FirstCellMeters)
{
    public const string ByClass = "class", ByPerson = "person", ByDefault = "default";
}

/// <summary>The largest lean of some chosen cells in degrees, and how many faces were looked at. No number where none was, or where it is none.</summary>
public sealed record CfdLeanReading(double? Degrees, int Faces);

/// <summary>How far the cells near the tip lean (<see cref="StructuredMeshQuality.OuterTipTilt"/>, <see cref="StructuredMeshQuality.CornerTilt"/>), read from the mesh before it is solved.</summary>
public sealed record CfdCellLean(CfdLeanReading Outer, CfdLeanReading Corner);

/// <summary>
/// What a run was given in place of the app's own settings, so that its case can be built again (Ruling 471): null is the app's own. A row of an older
/// program, or a setting that is not here, leaves the case's key another one, and then the case is refused and never guessed.
/// </summary>
public sealed record CfdRunSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MaxIterations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? FirstCellMeters = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StructuredGridStudy? Study = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? VerticalChords = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ClHalfBandCap = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? CdHalfBandCap = null);

public sealed record CfdRunRecord(
    string RunId,
    string? PriorRunId,
    string? ExperimentId,
    int CaseIndex,
    string RunKey,
    string ContentHash,
    string CaseModelHash,
    string? MeshHash,
    CfdBackendPin BackendPin,
    RunInputs Inputs,
    WaterRecord Water,
    OperatingPoint Op,
    RunReference Reference,
    MeshGateResult? MeshGate,
    ResidualSummary? ResidualSummary,
    CfdRunResources Resources,
    CfdCheckpointRecord? Checkpoint,
    IReadOnlyList<CfdRunStateEvent> Events,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdSectionSummary? Section = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdShapeDeviation? ShapeDeviation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mesher = null,
    // The foil's class and the mesher's choice are facts of this attempt, written before it is meshed; the lean is read from its mesh (FR-374).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdFoilClass? FoilClass = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdMeshChoice? MeshChoice = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdCellLean? CellLean = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdExecution? Execution = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CfdRunSettings? Settings = null)
{
    /// <summary>Derived current state (DM7): always the last event in the append-only transition log.</summary>
    [JsonIgnore]
    public CfdRunState CurrentState => Events[^1].State;

    // Old records can carry passing flags. The backend survives reopening even when the transient summary flag does not.
    [JsonIgnore]
    public bool IsSu2 => BackendPin.Backend == "su2";
}

public sealed record FieldRangeRecord(
    string Variable,
    string Unit,
    double Min,
    double Max,
    string Basis);

public sealed record FieldEvidenceRecord(
    string EvidenceId,
    string RunId,
    string ContentHash,
    string Kind,
    string RelativePath,
    string ArtifactHash,
    string MeshHash,
    IReadOnlyList<string> Fields,
    string Association,
    IReadOnlyList<FieldRangeRecord> Ranges,
    string ColormapPolicyVersion,
    string ReductionTool,
    string ReductionToolVersion,
    bool HasWallShearStress,
    string? SeparationCriterion,
    bool HasTurbulentKineticEnergy,
    bool IsTransient,
    IReadOnlyList<double> Timesteps);

public sealed record CandidateObjectiveRecord(string Name, string Unit, double Value);

public sealed record CandidateConstraintRecord(string Name, string Unit, double Value, double Bound, bool Satisfied);

public sealed record CandidateParameterDelta(string Channel, string VertexId, double DeltaValue, string Unit);

public sealed record CandidateRecord(
    string CandidateId,
    string? ParentCandidateId,
    string ContentHash,
    string ExperimentId,
    string EvaluationId,
    string BaseAcceptedId,
    string BaseSurfaceHash,
    string? CandidateAcceptedId,
    string Status,
    bool Feasible,
    string Tier,
    IReadOnlyList<CandidateObjectiveRecord> Objectives,
    IReadOnlyList<CandidateConstraintRecord> Constraints,
    IReadOnlyList<string> PromotionRunIds,
    IReadOnlyList<string> DiscrepancyKeys,
    IReadOnlyList<CandidateParameterDelta> ParameterDeltas);

public enum CfdRecordIntegrity { Intact, PayloadFailedCheck }

public sealed record StoredCfdRun(CfdRunRecord Run, CfdRecordIntegrity Integrity);

public sealed record StoredFieldEvidence(FieldEvidenceRecord Evidence, CfdRecordIntegrity Integrity);

public sealed record StoredCandidate(CandidateRecord Candidate, CfdRecordIntegrity Integrity);

public sealed record CfdLedger(
    IReadOnlyList<StoredCfdRun> Runs,
    IReadOnlyList<StoredFieldEvidence> FieldEvidence,
    IReadOnlyList<StoredCandidate> Candidates);

/// <summary>Normal-path Area 5 telemetry fields (docs/design/cfd-run-pipeline.md §8, IO1-IO12). Zero PII.</summary>
public sealed record CfdTelemetry
{
    public string? RunKey12 { get; init; }
    public string? Backend { get; init; }
    public long? Cells { get; init; }
    public int? Ranks { get; init; }
    public double? DurationMs { get; init; }
    public double? CpuSeconds { get; init; }
    public long? PeakRssBytes { get; init; }
    public string? GateOutcome { get; init; }
    public double? MaxNonOrthoDeg { get; init; }
    public double? LayerCoverage20Pct { get; init; }
    public double? YPlusP95 { get; init; }
    public string? OracleOutcome { get; init; }
    public bool? CriterionMet { get; init; }
    public int? FilesParsed { get; init; }
    public int? EvidenceRows { get; init; }
    public int? OrphansFound { get; init; }
    public bool? CheckpointValidated { get; init; }
    public string? TimeDirectory { get; init; }
    public string? Outcome { get; init; }
}

/// <summary>Canonical BLAKE3(JCS) hashing, read-time verification, and store invariants for <see cref="CfdRecords"/>.</summary>
public static class CfdRunRecords
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Regex ComputerType = new(@"\A[A-Za-z0-9_]{1,80}\z", RegexOptions.CultureInvariant), ProcessorName = new(@"\A[A-Za-z0-9 ()@.,+-]{1,100}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Hex64 = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> ValidEvidenceKinds = new(StringComparer.Ordinal)
        { "surface", "slice", "rake", "isosurface", "history" };
    private static readonly HashSet<string> ValidAssociations = new(StringComparer.Ordinal)
        { "face", "point", "cell", "strip" };
    private static readonly HashSet<string> ValidCandidateStatuses = new(StringComparer.Ordinal)
        { "surrogate-candidate", "vlm-checked", "cfd-checked", "experimentally-compared" };
    private static readonly HashSet<string> ValidBackends = new(StringComparer.Ordinal)
        { "openfoam-esi", "su2" };
    private static readonly HashSet<string> ValidMeshers = new(StringComparer.Ordinal)
        { "structured", "gmsh", "cfmesh", "snappy", "section-cgrid", WingShapeDeviation.ClosingTipMesher };

    /// <summary>Deterministic 64-hex BLAKE3(JCS) run key from inputs, water, operating point, backend pin, and case model hash.</summary>
    public static string ComputeRunKey(RunInputs inputs, WaterRecord water, OperatingPoint op, CfdBackendPin backendPin, string caseModelHash)
    {
        var manifest = new Dictionary<string, object?>
        {
            ["surface"] = new Dictionary<string, object?>
            {
                ["hash"] = inputs.SurfaceHash,
                ["evaluator"] = inputs.Evaluator,
                ["placementRule"] = inputs.PlacementRule
            },
            ["profiles"] = inputs.ProfileHashes.ToList(),
            ["water"] = new Dictionary<string, object?>
            {
                ["temperatureC"] = water.TemperatureC,
                ["salinityGPerKg"] = water.SalinityGPerKg,
                ["rho"] = water.Rho,
                ["nu"] = water.Nu,
                ["pv"] = water.Pv,
                ["source"] = water.Source,
                ["tableHash"] = water.TableHash
            },
            ["op"] = new Dictionary<string, object?>
            {
                ["speed"] = op.Speed,
                ["pAtm"] = op.PAtm,
                ["hRef"] = op.HRef,
                ["datum"] = op.Datum,
                ["alphaDeg"] = op.AlphaDeg,
                ["load"] = op.Load
            },
            ["backendPin"] = new Dictionary<string, object?>
            {
                ["backend"] = backendPin.Backend,
                ["version"] = backendPin.Version,
                ["substrate"] = backendPin.Substrate,
                ["buildId"] = backendPin.BuildId,
                ["pinDigest"] = backendPin.PinDigest,
                ["verifiedInstall"] = backendPin.VerifiedInstall
            },
            ["caseModelHash"] = caseModelHash
        };
        return Blake3Jcs(manifest);
    }

    public static string ContentHash(CfdRunRecord run) =>
        Blake3Jcs(Canonical(JsonSerializer.SerializeToElement(run, JsonOptions), drop: "contentHash"));

    public static string ContentHash(FieldEvidenceRecord evidence) =>
        Blake3Jcs(Canonical(JsonSerializer.SerializeToElement(evidence, JsonOptions), drop: "contentHash"));

    public static string ContentHash(CandidateRecord candidate) =>
        Blake3Jcs(Canonical(JsonSerializer.SerializeToElement(candidate, JsonOptions), drop: "contentHash"));

    public static CfdRunRecord Seal(CfdRunRecord run) => run with { ContentHash = ContentHash(run) };

    public static FieldEvidenceRecord Seal(FieldEvidenceRecord evidence) => evidence with { ContentHash = ContentHash(evidence) };

    public static CandidateRecord Seal(CandidateRecord candidate) => candidate with { ContentHash = ContentHash(candidate) };

    public static bool VerifyRun(CfdRunRecord run)
    {
        try
        {
            string expectedKey = ComputeRunKey(run.Inputs, run.Water, run.Op, run.BackendPin, run.CaseModelHash);
            return string.Equals(run.RunKey, expectedKey, StringComparison.Ordinal) &&
                   string.Equals(run.ContentHash, ContentHash(run), StringComparison.Ordinal);
        }
        catch (ContractError) { return false; }
    }

    public static bool VerifyEvidence(FieldEvidenceRecord evidence)
    {
        try { return string.Equals(evidence.ContentHash, ContentHash(evidence), StringComparison.Ordinal); }
        catch (ContractError) { return false; }
    }

    public static bool VerifyCandidate(CandidateRecord candidate)
    {
        try { return string.Equals(candidate.ContentHash, ContentHash(candidate), StringComparison.Ordinal); }
        catch (ContractError) { return false; }
    }

    /// <summary>
    /// Structural store invariants shared by <c>NativeProject.Check</c> and <see cref="AuthoringSession"/> writers.
    /// Does NOT throw on per-row <c>ContentHash</c> tamper so <see cref="AuthoringSession.ReadCfdLedger"/> surfaces
    /// tampered rows honestly as <see cref="CfdRecordIntegrity.PayloadFailedCheck"/> without deleting them.
    /// </summary>
    public static void CheckStore(CfdRecords records, Func<string, bool> acceptedExists)
    {
        Guard.Require(Present(records, records.Runs, records.FieldEvidence, records.Candidates), "DOC-SCHEMA");

        var runIds = new HashSet<string>(StringComparer.Ordinal);
        var completedRunIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var run in records.Runs)
        {
            CheckRunRow(run, acceptedExists);
            Guard.Require(runIds.Add(run.RunId), "DOC-CFD-ID");
            if (run.CurrentState == CfdRunState.Completed)
                completedRunIds.Add(run.RunId);
        }

        var evidenceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ev in records.FieldEvidence)
        {
            CheckEvidenceRow(ev, runIds);
            Guard.Require(evidenceIds.Add(ev.EvidenceId), "DOC-CFD-ID");
        }

        var candidateIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cand in records.Candidates)
        {
            CheckCandidateRow(cand, acceptedExists, completedRunIds);
            Guard.Require(candidateIds.Add(cand.CandidateId), "DOC-CFD-ID");
        }
    }

    private static void CheckRunRow(CfdRunRecord run, Func<string, bool> acceptedExists)
    {
        Guard.Require(Present(run, run.BackendPin, run.Inputs, run.Water, run.Op, run.Reference, run.Resources, run.Events), "DOC-SCHEMA");
        NativeProject.Uuid(run.RunId);
        if (run.PriorRunId is not null) NativeProject.Uuid(run.PriorRunId);
        if (run.ExperimentId is not null) NativeProject.Uuid(run.ExperimentId);
        Guard.Require(run.CaseIndex >= 0, "DOC-SCHEMA");
        RequireHash(run.RunKey);
        RequireHash(run.ContentHash);
        RequireHash(run.CaseModelHash);
        if (run.MeshHash is not null) RequireHash(run.MeshHash);

        Guard.Require(Present(run.BackendPin.Backend, run.BackendPin.Version, run.BackendPin.Substrate, run.BackendPin.BuildId), "DOC-SCHEMA");
        Guard.Require(ValidBackends.Contains(run.BackendPin.Backend), "DOC-SCHEMA");
        if (run.Mesher is not null)
            Guard.Require(ValidMeshers.Contains(run.Mesher), "DOC-SCHEMA");
        RequireHash(run.BackendPin.PinDigest);

        NativeProject.Uuid(run.Inputs.AcceptedId);
        Guard.Require(acceptedExists(run.Inputs.AcceptedId), "DOC-REFERENCE");
        RequireHash(run.Inputs.SurfaceHash);
        Guard.Require(Present(run.Inputs.ProfileHashes), "DOC-SCHEMA");
        foreach (string h in run.Inputs.ProfileHashes) RequireHash(h);

        RequireHash(run.Water.TableHash);
        RequireFinite(run.Water.TemperatureC, run.Water.SalinityGPerKg, run.Water.Rho, run.Water.Nu, run.Water.Pv,
            run.Op.Speed, run.Op.PAtm, run.Op.AlphaDeg, run.Reference.SRef, run.Reference.BRef, run.Reference.CRef,
            run.Resources.WallMs);
        RequireFinite(run.Resources.CpuSeconds);
        RequireFinite(run.Op.HRef, run.Op.Load);
        Guard.Require(run.Resources.Cells is null or >= 0 && run.Resources.CpuSeconds is null or >= 0 && run.Resources.Ranks >= 0 && run.Resources.PeakRssBytes is null or >= 0, "DOC-SCHEMA");

        if (run.MeshGate is { } mg)
        {
            Guard.Require(Present(mg.Branch, mg.RegionCoverage, mg.Failures), "DOC-SCHEMA");
            Guard.Require(mg.EvaluatorVersion >= 0, "DOC-SCHEMA");
            RequireFinite(mg.MaxNonOrthogonalityDeg, mg.MaxInternalSkewness, mg.MaxBoundarySkewness,
                mg.MinCellVolume, mg.MinCellDeterminantLayer, mg.MinCellDeterminantCore,
                mg.LayerCoverage20PlusFraction, mg.LayerCoverage10PlusFraction);
            RequireFinite(mg.YPlusP95, mg.YPlusMax);
            foreach (var r in mg.RegionCoverage)
                RequireFinite(r.FractionAtLeast20, r.FractionAtLeast10);
            foreach (var f in mg.Failures)
            {
                RequireFinite(f.Observed, f.Threshold);
                Guard.Require(f.State is null or MeshFailureState.Measured or MeshFailureState.Missing, "DOC-SCHEMA");
                if (f.Place is not { } place) continue;
                Guard.Require(Present(place.Frame, place.Part, place.Source), "DOC-SCHEMA");
                RequireFinite(place.X, place.Y, place.Z, place.AwayMeters, place.ChordFraction);
            }
        }

        if (run.FoilClass is { } foil)
        {
            Guard.Require(run.Section is null && Present(foil.Class, foil.Also, foil.Measures) && foil.RuleVersion > 0, "DOC-SCHEMA");
            // A rule set that this program does not know may have other classes.
            Guard.Require(foil.RuleVersion > FoilClassRule.RuleVersion || FoilClassRule.Classes.Contains(foil.Class) && foil.Also.All(FoilClassRule.Classes.Contains), "DOC-SCHEMA");
            Guard.Require(!foil.Also.Contains(foil.Class) && foil.Also.Distinct(StringComparer.Ordinal).Count() == foil.Also.Count, "DOC-SCHEMA");
            Guard.Require(foil.Edit is null || foil.RuleVersion > FoilClassRule.RuleVersion || FoilEdit.All.Contains(foil.Edit), "DOC-SCHEMA");
            foreach (var m in foil.Measures)
            {
                Guard.Require(Present(m, m?.Name, m?.Unit), "DOC-SCHEMA");
                RequireFinite(m!.Value, m.Limit);
            }
        }
        if (run.MeshChoice is { } choice)
        {
            RequireFinite(choice.FirstCellMeters);
            Guard.Require(Present(choice.Mesher) && choice.ChosenBy is CfdMeshChoice.ByClass or CfdMeshChoice.ByPerson or CfdMeshChoice.ByDefault && !(choice.ProvenForClass && run.FoilClass is null), "DOC-SCHEMA");
        }
        if (run.CellLean is { } lean)
        {
            Guard.Require(Present(lean.Outer, lean.Corner), "DOC-SCHEMA");
            foreach (var read in new[] { lean.Outer, lean.Corner })
                Guard.Require(read.Faces >= 0 && (read.Degrees is null || read.Faces > 0 && read.Degrees is >= 0 and <= 180), "DOC-SCHEMA");
        }

        if (run.ShapeDeviation is { } shape)
        {
            Guard.Require(Present(shape.Mesher, shape.Regions) && shape is { MesherRevision: > 0, MeasureVersion: > 0, Regions.Count: > 0 }, "DOC-SCHEMA");
            Guard.Require(shape.CapRatio is null or >= TipCapMath.MinCapRatio and <= TipCapMath.MaxCapRatio, "DOC-SCHEMA");
            // A wall with rounded edges says by how much, and the closing-tip mesher has no other.
            Guard.Require(shape.EdgeRadiusMeters is { } radius ? double.IsFinite(radius) && radius > 0 : shape.Mesher != WingShapeDeviation.ClosingTipMesher, "DOC-SCHEMA");
            // Every region once, the cap where the drawing has one: a missing region would hide what was largest there.
            var named = shape.Regions.Select(r => r?.Region).ToArray();
            Guard.Require(named.Length == named.Distinct().Count() && named.ToHashSet().SetEquals(WingShapeDeviation.Regions.Where(r => r != WingShapeDeviation.Cap || shape.CapRatio is not null)), "DOC-SCHEMA");
            foreach (var r in shape.Regions)
            {
                RequireFinite(r.MaxMeters);
                Guard.Require(r is { MaxMeters: >= 0, ShareOfLocalThickness: null or >= 0, Eta: >= 0 and <= 1, ChordFraction: >= 0 and <= 1 }, "DOC-SCHEMA");
                RequireFinite(r.ShareOfLocalThickness);
            }
        }

        if (run.Settings is { } set)
        {
            Guard.Require(set.MaxIterations is null or >= 1, "DOC-SCHEMA");
            foreach (var value in new[] { set.FirstCellMeters, set.VerticalChords, set.ClHalfBandCap, set.CdHalfBandCap, set.Study?.Refinement, set.Study?.TipStationSpacingMeters, set.Study?.BeyondTipLayerAspect, set.Study?.BeyondTipMaxSpacingMeters })
                Guard.Require(value is null || double.IsFinite(value.Value) && value > 0, "DOC-SCHEMA");
        }

        if (run.Execution is { } at)
        {
            Guard.Require(at is { Kind: "burst-setup", Provider: "azure", NodePlatform: "linux-x64", ComputerType: not null } && ComputerType.IsMatch(at.ComputerType)
                && (at.Processor is null || ProcessorName.IsMatch(at.Processor)), "DOC-SCHEMA");
            RequireHash(at.BundleSha256);
        }

        if (run.ResidualSummary is { } rs)
        {
            RequireFinite(rs.MaxInitialResidualRatio, rs.ClWindowMean, rs.CdWindowMean, rs.CmWindowMean,
                rs.ClHalfBandUi, rs.CdHalfBandUi, rs.ClHalfBandCap, rs.CdHalfBandCap, rs.ClDriftToCome, rs.CdDriftToCome);
            Guard.Require(rs.AveragingWindowIterations >= 0 && rs.TurbulenceBoundingCountInWindow is null or >= 0, "DOC-SCHEMA");
            // The criterion needs a count of zero, so a record that met it with no count contradicts itself (Ruling 403, RL r2).
            Guard.Require(!rs.CriterionMet || rs.TurbulenceBoundingCountInWindow is not null, "DOC-SCHEMA");
        }

        if (run.Checkpoint is { } cp)
        {
            Guard.Require(!string.IsNullOrWhiteSpace(cp.TimeDirectory), "DOC-SCHEMA");
            RequireHash(cp.ManifestHash);
            if (cp.PolyMeshHash is not null) RequireHash(cp.PolyMeshHash);
        }

        Guard.Require(run.Events.Count > 0 && run.Events[0].State == CfdRunState.Pending, "DOC-SCHEMA");
        for (int i = 0; i < run.Events.Count; i++)
        {
            var ev = run.Events[i];
            Guard.Require(ev.Sequence == i, "DOC-SCHEMA");
            RequireFinite(ev.ElapsedMs);
            if (i > 0)
            {
                var tr = CfdRunStateMachine.EvaluateTransition(run.Events[i - 1].State, ev.State, ev.Code, ev.Reason);
                Guard.Require(tr.Legal, "DOC-SCHEMA");
            }
        }
    }

    private static void CheckEvidenceRow(FieldEvidenceRecord ev, HashSet<string> runIds)
    {
        Guard.Require(Present(ev, ev.Kind, ev.RelativePath, ev.Fields, ev.Association, ev.Ranges,
            ev.ColormapPolicyVersion, ev.ReductionTool, ev.ReductionToolVersion, ev.Timesteps), "DOC-SCHEMA");
        NativeProject.Uuid(ev.EvidenceId);
        NativeProject.Uuid(ev.RunId);
        Guard.Require(runIds.Contains(ev.RunId), "DOC-REFERENCE");
        RequireHash(ev.ContentHash);
        RequireHash(ev.ArtifactHash);
        RequireHash(ev.MeshHash);
        Guard.Require(ValidEvidenceKinds.Contains(ev.Kind), "DOC-SCHEMA");
        Guard.Require(ValidAssociations.Contains(ev.Association), "DOC-SCHEMA");
        // VIZ separation persistence invariant: without wall shear stress, separationCriterion MUST be null!
        Guard.Require(ev.HasWallShearStress || ev.SeparationCriterion is null, "DOC-SCHEMA");
        foreach (var range in ev.Ranges)
        {
            Guard.Require(Present(range, range.Variable, range.Unit, range.Basis), "DOC-SCHEMA");
            RequireFinite(range.Min, range.Max);
        }
        foreach (double t in ev.Timesteps) RequireFinite(t);
    }

    private static void CheckCandidateRow(CandidateRecord cand, Func<string, bool> acceptedExists, HashSet<string> completedRunIds)
    {
        Guard.Require(Present(cand, cand.EvaluationId, cand.Status, cand.Tier, cand.Objectives,
            cand.Constraints, cand.PromotionRunIds, cand.DiscrepancyKeys, cand.ParameterDeltas), "DOC-SCHEMA");
        NativeProject.Uuid(cand.CandidateId);
        if (cand.ParentCandidateId is not null) NativeProject.Uuid(cand.ParentCandidateId);
        NativeProject.Uuid(cand.ExperimentId);
        NativeProject.Uuid(cand.BaseAcceptedId);
        Guard.Require(acceptedExists(cand.BaseAcceptedId), "DOC-REFERENCE");
        if (cand.CandidateAcceptedId is not null) NativeProject.Uuid(cand.CandidateAcceptedId);
        RequireHash(cand.ContentHash);
        RequireHash(cand.BaseSurfaceHash);
        Guard.Require(ValidCandidateStatuses.Contains(cand.Status), "DOC-SCHEMA");

        foreach (string runId in cand.PromotionRunIds) NativeProject.Uuid(runId);
        foreach (string dk in cand.DiscrepancyKeys) RequireHash(dk);
        foreach (var obj in cand.Objectives) RequireFinite(obj.Value);
        foreach (var c in cand.Constraints) RequireFinite(c.Value, c.Bound);
        foreach (var d in cand.ParameterDeltas) RequireFinite(d.DeltaValue);

        // CAND-01: cfd-checked requires non-empty PromotionRunIds referencing existing Completed CFD runs.
        if (cand.Status == "cfd-checked")
        {
            Guard.Require(cand.PromotionRunIds.Count > 0 && cand.PromotionRunIds.All(completedRunIds.Contains), "CAND-01");
        }
    }

    internal static string Blake3Jcs(object? canonical) => Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(canonical)));

    private static bool Present(params object?[] values) => values.All(v => v is not null);
    private static void RequireHash(string? hash) => Guard.Require(hash is not null && Hex64.IsMatch(hash), "DOC-INTEGRITY");
    private static void RequireFinite(params double[] values) => Guard.Require(values.All(double.IsFinite), "DOC-SCHEMA");
    private static void RequireFinite(params double?[] values) => Guard.Require(values.All(v => v is null || double.IsFinite(v.Value)), "DOC-SCHEMA");

    private static object? Canonical(JsonElement element, string? drop) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Where(m => m.Name != drop)
            .ToDictionary(m => m.Name, m => Canonical(m.Value, null), StringComparer.Ordinal) as IDictionary<string, object?>,
        JsonValueKind.Array => element.EnumerateArray().Select(item => Canonical(item, null)).ToList(),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };
}
