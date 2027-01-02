using System.Globalization;
using System.Text.Json.Serialization;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Core.Studio;

/// <summary>Closed set of the five CFD Studio proof gates (<c>P1..P5</c>, spec §A5).</summary>
public static class StudioProofGateIds
{
    public const string P1 = "P1";
    public const string P2 = "P2";
    public const string P3 = "P3";
    public const string P4 = "P4";
    public const string P5 = "P5";

    public static readonly IReadOnlyList<string> Ordered = [P1, P2, P3, P4, P5];
}

/// <summary>Derived or recorded state of one proof gate (<c>P1..P5</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StudioProofStatus
{
    Unstarted,
    Clarifying,
    Met,
    OutOfDate,
    Refused
}

/// <summary>3D Cartesian point in body axes (metres, +x aft, +y starboard, +z up).</summary>
public sealed record FlowPoint3D(double X, double Y, double Z);

/// <summary>
/// One-click ParaView-grade 3D flow visualization preset selectable in CFD Studio and Area 6 Results without manual filter setup.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FlowVisualizationPreset
{
    Custom = 0,
    VelocityVectorsAndForces = 1,
    SurfacePressureAndSeparation = 2,
    StreamlinesAndSpanwiseSlices = 3,
    WingtipVortices = 4,
    Cavitation = 5
}

/// <summary>One 3D off-body or boundary-layer-edge velocity vector glyph sample (<c>|U|/U_inf</c>) for the Velocity Vectors &amp; Forces preset.</summary>
public sealed record FlowVelocityVector3D(
    double X,
    double Y,
    double Z,
    double Ux,
    double Uy,
    double Uz,
    double SpeedRatio);

/// <summary>One spanwise strip hydrodynamic force vector sample (Lift &amp; Drag vectors anchored at quarter-chord) for the Velocity Vectors &amp; Forces preset.</summary>
public sealed record FlowSpanForceVector3D(
    double Eta,
    double X,
    double Y,
    double Z,
    double LiftFx,
    double LiftFy,
    double LiftFz,
    double DragFx,
    double DragFy,
    double DragFz,
    double LiftPerMeterN,
    double DragPerMeterN,
    double LocalCl,
    double LocalCd);

/// <summary>One 3D cavitation risk / inception envelope pocket highlighting surface regions where <c>-Cp &gt;= sigma / 1.15</c>.</summary>
public sealed record FlowCavitationPocket3D(
    string PocketId,
    bool IsUpper,
    double EtaStart,
    double EtaEnd,
    double XOverCStart,
    double XOverCEnd,
    double PeakNegCp,
    double SigmaRef,
    double MinMarginRatio,
    double? MinVCritKnots,
    IReadOnlyList<FlowPoint3D> Polygon3D);

/// <summary>One mapped wall-surface CFD sample on the wing surface for 3D flow rendering and 2D section slicing (ADR-0016).</summary>
public sealed record FlowSurfaceSample(
    double Eta,
    double XOverC,
    bool IsUpper,
    double X,
    double Y,
    double Z,
    double Cp,
    double CfX,
    double TauW,
    double? YPlus,
    double? VCritKnots);

/// <summary>Clickable 3D flow-to-FoilDSL causality pin highlighting an extremum or shear-reversal pocket (ADR-0016, STU-07).</summary>
public sealed record FlowHotspotPin(
    string PinId,
    string Kind,
    string Title,
    string Detail,
    double Eta,
    double XOverC,
    double X,
    double Y,
    double Z,
    double Value,
    string Unit,
    string GoverningProfileId,
    string SuggestedCommand)
{
    /// <summary>
    /// The FoilDSL station (η of the governing profile assignment, root 0 to tip 1) the pin and its suggested edit address. Null only in
    /// a bundle written before pins carried it; left out of the JSON then, so such a bundle keeps its content hash.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? StationEta { get; init; }
}

/// <summary>One spanwise airfoil section cut at normalized span <paramref name="Eta"/> for 2D <c>-Cp(x/c)</c> and Table parity.</summary>
public sealed record FlowSectionSlice(
    double Eta,
    double SpanMeters,
    double ChordMeters,
    string ProfileId,
    IReadOnlyList<FlowSurfaceSample> UpperSamples,
    IReadOnlyList<FlowSurfaceSample> LowerSamples,
    double? MinCp,
    double? MinVCritKnots,
    double? MinCfX,
    bool HasShearReversal);

/// <summary>One deterministic 3D RK4 steady streamline polyline with explicit termination code.</summary>
public sealed record FlowStreamline3D(
    string StreamlineId,
    double SeedEta,
    IReadOnlyList<FlowPoint3D> Points,
    string TerminationCode);

/// <summary>One 3D helical tip-vortex core trajectory filament for wake visualization.</summary>
/// <param name="CoreStrength">Circulation inside the core (Q &gt; 0), m²/s, signed by the sense of rotation: a measured quantity, never scaled
/// up to the vortex's total circulation and never presented as its total strength (Ruling 334 T4-3).</param>
public sealed record FlowVortexRibbon3D(
    string RibbonId,
    double CoreStrength,
    IReadOnlyList<FlowPoint3D> CenterlinePoints,
    double RadiusMeters);

/// <summary>Complete provenance header binding a <see cref="FlowArtifactBundle"/> to one accepted revision and OpenFOAM snapshot.</summary>
public sealed record FlowArtifactProvenance(
    string RunId,
    string AcceptedId,
    string SurfaceHash,
    string MeshHash,
    string TimeDirectory,
    string SolverVersion,
    string TurbulenceModel,
    double SpeedMps,
    double AlphaDeg,
    double WaterRhoKgPerM3,
    double WaterPvPa,
    double? DepthRefMeters,
    bool IsInSituCheckpoint);

/// <summary>
/// Immutable, content-addressed ParaView-free reduced 3D flow diagnostic package (<c>&lt;= 35 MB</c> on disk, never inlined in <c>.cfdw.json</c>; ADR-0016).
/// </summary>
public sealed record FlowArtifactBundle(
    string BundleId,
    string ContentHash,
    FlowArtifactProvenance Provenance,
    long EstimatedDiskBytes,
    IReadOnlyList<FlowSurfaceSample> SurfaceSamples,
    IReadOnlyList<FlowHotspotPin> HotspotPins,
    IReadOnlyList<FlowSectionSlice> SectionSlices,
    IReadOnlyList<FlowStreamline3D> Streamlines,
    IReadOnlyList<FlowVortexRibbon3D> VortexRibbons,
    double? Cl,
    double? Cd,
    double? YPlusP95,
    double? MinCp,
    double? MinVCritKnots,
    bool HasShearReversal)
{
    /// <summary>
    /// Where the streamlines and tip-vortex cores were traced: the solved velocity sample they come from (for example
    /// <c>postProcessing/flowField/936: near, tip</c>). Null when none were traced, and in a bundle written before they were read from
    /// the solved flow; either way nothing is drawn (Ruling 333 D5). Left out of the JSON when null, so an older bundle keeps its hash.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlowFieldSource { get; init; }

    /// <summary>The wall treatment <see cref="YPlusP95"/> belongs to; null when it was not recorded (omitted when null so older bundle hashes stay identical).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), JsonConverter(typeof(JsonStringEnumConverter))]
    public WallTreatmentKind? WallTreatment { get; init; }

    /// <summary>Why the streamlines or the tip-vortex core are not drawn, in plain words, or that a local preview is not trimmed to its load; null when
    /// there is nothing to say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FlowFieldNote { get; init; }

    /// <summary>Optional 3D velocity vector glyph samples for the 1-click Velocity Vectors &amp; Forces preset (omitted when null so older bundle hashes stay identical).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowVelocityVector3D>? VelocityVectors { get; init; }

    /// <summary>Optional spanwise Lift &amp; Drag force vector samples for the 1-click Velocity Vectors &amp; Forces preset (omitted when null).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowSpanForceVector3D>? SpanForceVectors { get; init; }

    /// <summary>Optional 3D cavitation risk iso-pockets for the 1-click Cavitation preset (omitted when null).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlowCavitationPocket3D>? CavitationPockets { get; init; }

    /// <summary>True when synthesized locally from 3D VLM + strip + 2D PanelMethod before a 3D OpenFOAM solve has completed (omitted when false).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsLocalSynthesis { get; init; }

    /// <summary>True when produced live by the transient GPU D3Q19 Lattice Boltzmann fluid explorer (omitted when false).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsLiveGpuSimulation { get; init; }
}

/// <summary>One GPU-advected 3D massless tracer particle comet trail shaded by local normalized speed <c>|U|/U_inf</c> and vorticity.</summary>
public sealed record LiveParticleTrail3D(
    IReadOnlyList<FlowPoint3D> Points,
    double SpeedRatio,
    double VorticityNorm);

/// <summary>One 3D volumetric iso-cloud splat extracted from the GPU LBM grid (<c>Q</c>-criterion vortex plume or low-pressure cavitation pocket).</summary>
public sealed record LiveIsoCloudSplat3D(
    double X,
    double Y,
    double Z,
    double RadiusMeters,
    double Intensity,
    bool IsCavitationPocket);

/// <summary>Per-frame hardware and hydrodynamic telemetry emitted by the live GPU D3Q19 LBM explorer (IO1–IO12).</summary>
public sealed record LiveGpuSimulationTelemetry(
    string AdapterName,
    bool IsHardwareGpu,
    int Nx,
    int Ny,
    int Nz,
    int TotalSteps,
    int GeometryUpdates,
    double Mlups,
    double FrameComputeMs,
    double SpeedKnots,
    double AlphaDeg,
    double DensityResidualRms,
    bool IsPaused)
{
    /// <summary>Board/fuselage pitch trim offset in degrees applied on top of angle of attack (omitted when 0).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double PitchDeg { get; init; }

    /// <summary>Hydrodynamic yaw / sideslip angle in degrees driving 3D spanwise crossflow (omitted when 0).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double YawDeg { get; init; }

    /// <summary>Total longitudinal incidence (AlphaDeg + PitchDeg) evaluated in the fluid domain.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EffectiveAlphaDeg { get; init; }

    /// <summary>FR-206: the steady low-order lift coefficient, the only coefficient of this tier; nothing of the lattice enters it. Null: not recorded.</summary>
    public double? ClSteady { get; init; }
}

/// <summary>2D fluid visualization mode selectable on a spanwise section slice in CFD Studio.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Slice2DVisualizationMode
{
    VelocityAndForces = 0,
    PressureAndSeparation = 1,
    StreamlinesAndComets = 2,
    VorticityAndWakeShear = 3,
    CavitationMargin = 4
}

/// <summary>One 2D fluid grid cell on an <c>(X, Z)</c> spanwise cutting plane at normalized span <c>η</c>.</summary>
public sealed record LiveSlice2DCell(
    double X,
    double Z,
    double UxRatio,
    double UzRatio,
    double UyCrossflowRatio,
    double SpeedRatio,
    double Cp,
    double VorticityNorm,
    double CavitationMargin,
    bool IsInsideFoil);

/// <summary>One 2D wall-normal pressure &amp; shear sample along the sliced hydrofoil perimeter.</summary>
public sealed record LiveSlice2DPressureGlyph(
    double X,
    double Z,
    double XOverC,
    double Nx,
    double Nz,
    double Cp,
    double CfX,
    bool IsUpper);

/// <summary>Sectional hydrodynamic force vectors and attitude breakdown at quarter-chord of a 2D spanwise slice.</summary>
public sealed record LiveSlice2DForceBreakdown(
    double AnchorX,
    double AnchorZ,
    double EffectiveAlphaDeg,
    double PitchDeg,
    double YawDeg,
    double LocalTwistDeg,
    double LocalDihedralDeg,
    double LiftPerMeterN,
    double DragPerMeterN,
    double ResultantPerMeterN,
    double CrossflowSidePerMeterN,
    double LiftDirX,
    double LiftDirZ,
    double DragDirX,
    double DragDirZ,
    double LocalCl,
    double LocalCd,
    double GlideLd);

/// <summary>Complete 2D fluid field, tracer trails, wall pressure curtain, and sectional force vectors for a spanwise slice.</summary>
public sealed record LiveSlice2DFluidSnapshot(
    double Eta,
    double SpanMeters,
    double ChordMeters,
    double ThicknessRatio,
    string ProfileId,
    string ProvenanceBadge,
    bool IsLiveGpu,
    double SpeedKnots,
    double AlphaDeg,
    double PitchDeg,
    double YawDeg,
    double SigmaRef,
    double MinCp,
    double? MinVCritKnots,
    bool HasSeparation,
    double? SeparationStartXOverC,
    IReadOnlyList<FlowPoint3D> UpperContour,
    IReadOnlyList<FlowPoint3D> LowerContour,
    int GridNx,
    int GridNz,
    double DomainMinX,
    double DomainMaxX,
    double DomainMinZ,
    double DomainMaxZ,
    IReadOnlyList<LiveSlice2DCell> GridCells,
    IReadOnlyList<LiveParticleTrail3D> Streamlines2D,
    IReadOnlyList<LiveParticleTrail3D> CometTrails2D,
    IReadOnlyList<LiveSlice2DPressureGlyph> WallPressureGlyphs,
    LiveSlice2DForceBreakdown Forces)
{
    /// <summary>The depth under the surface that the critical speed was taken at.</summary>
    public double? DepthRefMeters { get; init; }
}

/// <summary>Immutable visual and diagnostic frame emitted by the live GPU D3Q19 LBM fluid explorer.</summary>
public sealed record LiveGpuFlowFrame(
    FlowArtifactBundle Bundle,
    IReadOnlyList<LiveParticleTrail3D> ParticleTrails,
    IReadOnlyList<LiveIsoCloudSplat3D> IsoCloudSplats,
    LiveGpuSimulationTelemetry Telemetry);

/// <summary>Type-2 immutable <c>FoilReq 2.0</c> snapshot stored inside <c>Envelope.Studio</c> as <c>&lt;= 1,024 B</c> UTF-8 chunks (ADR-0015).</summary>
public sealed record FoilReq2VersionRecord(
    string ReqVersionId,
    string OrdinalLabel,
    string? ParentReqVersionId,
    DateTimeOffset CreatedUtc,
    IReadOnlyList<string> DslLines,
    string ContentHash);

/// <summary>Type-2 immutable <c>SimReq 1.0</c> CFD experiment specification snapshot stored inside <c>Envelope.Studio</c> (ADR-0015).</summary>
public sealed record SimReqVersionRecord(
    string SimReqId,
    string OrdinalLabel,
    string TargetRevision,
    string TargetSurfaceHash,
    DateTimeOffset CreatedUtc,
    IReadOnlyList<string> DslLines,
    string ContentHash,
    bool ConfirmedByUser = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ConfirmedUtc = null);

/// <summary>Append-only CFD Studio transcript/receipt turn stored as <c>&lt;= 1,024 B</c> UTF-8 chunked lines (ADR-0015).</summary>
public sealed record StudioTurnRecord(
    string TurnId,
    DateTimeOffset UtcTimestamp,
    string Kind,
    string? ReqVersionId,
    string? SimReqId,
    string? AcceptedId,
    string? SurfaceHash,
    string? RunId,
    IReadOnlyList<string> BodyLines,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReceiptSummary = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? WallTimeMs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ErrorCode = null);

/// <summary>Append-only evaluation fact for one proof gate (<c>P1..P5</c>), bound by identity to <c>SurfaceHash</c> / <c>RunId</c> (ADR-0015).</summary>
public sealed record StudioProofGateFact(
    string FactId,
    string GateId,
    StudioProofStatus Status,
    DateTimeOffset UtcTimestamp,
    string Summary,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReqVersionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SimReqId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AcceptedId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SurfaceHash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RunId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BundleHash = null);

/// <summary>Derived current status of one proof gate against the active <c>AuthoringSession</c> surface hash.</summary>
public sealed record StudioProofGateState(
    string GateId,
    string Label,
    StudioProofStatus Status,
    string Summary,
    bool IsStale,
    string? BoundSurfaceHash,
    string? BoundRunId);

/// <summary>Derived snapshot of all five proof gates (<c>P1..P5</c>) for the active surface revision (DM7 derive-don't-store).</summary>
public sealed record StudioProofState(
    string CurrentSurfaceHash,
    IReadOnlyList<StudioProofGateState> Gates,
    bool AllMet,
    bool AnyOutOfDate,
    string Headline);

/// <summary>
/// Immutable snapshot of one AI Council, wing goal-seek, parameter walkthrough, or design decision
/// persisted inside <see cref="StudioSessionRecord.Decisions"/> so follow-up conversational turns
/// (e.g. <c>/explain your last decision</c> or <c>/analyze ... and grill me</c>) and future council runs
/// retain full structured memory across restarts and mode switches.
/// </summary>
public sealed record StudioDecisionSnapshot(
    string DecisionId,
    DateTimeOffset UtcTimestamp,
    string DecisionKind,
    string Outcome,
    IReadOnlyList<string> PromptLines,
    IReadOnlyList<string> RationaleLines,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SelectedCandidateSlug = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SelectedArchetype = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AcceptedId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SurfaceHash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? FeasibleCount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EvaluatedCount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? ParticipatingProviders = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? StandingVetoes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? AppliedRepairs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<StudioExplainScalarFact>? KeyMetrics = null);

/// <summary>
/// Structured, zero-PII audit and workflow history entry persisted both inside <see cref="StudioSessionRecord.AuditEntries"/>
/// (<c>.cfdw</c>) and in the append-only <c>workbench-audit.jsonl</c> disk log so human auditors and AI coding agents
/// (during <c>/investigate</c>, UAT, and automated tests) can inspect exact decisions, vetoes, metrics, and failure codes.
/// </summary>
public sealed record WorkbenchAuditEntry(
    string EventId,
    DateTimeOffset TimestampUtc,
    long Sequence,
    string SessionId,
    string Area,
    string Action,
    string Outcome,
    IReadOnlyList<string> SummaryLines,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProjectId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RevisionLabel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AcceptedId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SurfaceHash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ErrorCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? DurationMs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? PromptOrCommandLines = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Findings = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<StudioExplainScalarFact>? Metrics = null);

/// <summary>Bounded prior-turn session memory passed into <c>CouncilContextPacketBuilder</c> for multi-turn council continuity.</summary>
public sealed record StudioCouncilPriorContext(
    string SessionId,
    int PriorTurnCount,
    string? LastOutcome,
    IReadOnlyList<string> PriorStandingVetoes,
    IReadOnlyList<string> PriorAppliedRepairs);

/// <summary>
/// Durable snapshot of one Studio <c>/wing council</c> run (drafts, answers, assessments, decisions, compute receipts, and costs)
/// stored inside <see cref="StudioSessionRecord.CouncilRuns"/> so council runs survive save and reopen with or without a wing.
/// </summary>
public sealed record StudioCouncilRunRecord(
    string RunId,
    DateTimeOffset RecordedUtc,
    IReadOnlyList<string> CommandLines,
    IReadOnlyList<string> ReportJsonLines,
    string ReportBlake3,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TurnId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OfflineBaselineSummary = null);

/// <summary>Aggregate root persisted optionally under <c>Envelope.Studio</c> (0..1 per <c>.cfdw</c> project; ADR-0015).</summary>
// simplify: 0..1 StudioSessionRecord per .cfdw project in v2; ceiling: <= 250 turns, <= 50 specs, <= 100 decisions, <= 250 audit entries, <= 25 council runs; upgrade trigger: multi-branch Studio sessions inside one project.
public sealed record StudioSessionRecord(
    string SessionId,
    string Title,
    DateTimeOffset CreatedUtc,
    IReadOnlyList<FoilReq2VersionRecord> FoilReqs,
    IReadOnlyList<SimReqVersionRecord> SimReqs,
    IReadOnlyList<StudioTurnRecord> Turns,
    IReadOnlyList<StudioProofGateFact> ProofFacts,
    string ContentHash,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<StudioDecisionSnapshot>? Decisions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WorkbenchAuditEntry>? AuditEntries = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<StudioCouncilRunRecord>? CouncilRuns = null);

/// <summary>One goal-by-goal evaluation row separating local and 3D OpenFOAM numbers with explicit discrepancy (never averaged).</summary>
public sealed record StudioGoalEvaluationRow(
    string GoalName,
    string TargetDisplay,
    string? LocalValueDisplay,
    string? CfdValueDisplay,
    string? DiscrepancyDisplay,
    string QualitativeAssessment,
    string Status)
{
    /// <summary>Lines under the value, in the order that they are read.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>The words of a local verdict, made by the Analysis project in the unit of the units setting. A null stands for a line that does not apply.</summary>
/// <param name="Point">Speed and why, angle, load and water. It stands once, above the rows.</param>
/// <param name="GlideNote">What the lift-to-drag ratio is, or why there is none.</param>
public sealed record StudioLocalWords(string Point, string GlideNote)
{
    public string? PassedOver { get; init; }
    public string? Glide { get; init; }
    /// <summary>The lowest speed inside the lift method, with the load that it is for.</summary>
    public string? LowestSpeed { get; init; }
    public string? Flagged { get; init; }
    public string? NotChecked { get; init; }
    public string? Pressure { get; init; }
    public string PressureNote { get; init; } = "";
    public string PressureStatus { get; init; } = "Pending";
    public string? PressureTarget { get; init; }
    /// <summary>The terms of the method, for the reader who asks.</summary>
    public IReadOnlyList<string> Details { get; init; } = [];
}

/// <summary>One ranked deterministic refinement option naming gain, trade-off, and executable slash command.</summary>
public sealed record StudioProposedAction(
    int Rank,
    string Title,
    string Command,
    string ExpectedGain,
    string TradeOff,
    string Basis);

/// <summary>
/// Structured 3-part assessment narrative (<c>Design Intent → Qualitative &amp; Quantitative Fit/Gap → Proposed Next Actions</c>),
/// 100% <c>LAB-01</c> and <c>FR-020</c> clean (STU-08).
/// </summary>
public sealed record StudioAssessmentNarrative(
    string DesignIntentRecap,
    IReadOnlyList<StudioGoalEvaluationRow> GoalEvaluations,
    string QualitativeAndQuantitativeSummary,
    IReadOnlyList<StudioProposedAction> ProposedNextActions,
    string? SizingOnlyDisclosure,
    string FullPlainText,
    StudioTargetCounts Counts)
{
    /// <summary>The words of the local verdict that stand above and below the rows; null for an estimate without a verdict point.</summary>
    public StudioLocalWords? Local { get; init; }
}

/// <summary>The counts of goal rows that the verdict quotes, and the words it quotes them in. A count supports only itself, in those words.</summary>
public sealed record StudioTargetCounts(int Met, int Gap, int Total)
{
    public static StudioTargetCounts Of(IReadOnlyList<StudioGoalEvaluationRow> rows) =>
        new(rows.Count(r => r.Status == "Met"), rows.Count(r => r.Status is "Gap" or "Tight margin"), rows.Count(r => r.Status != "Computed"));   // a value without a stated target is none

    public string MetWords => string.Create(CultureInfo.InvariantCulture, $"meets {Met} of {Total} tracked targets");

    public string GapWords => string.Create(CultureInfo.InvariantCulture, $"with {Gap} tight margin or gap item(s) highlighted below");

    /// <summary>The verdict without its own counts, once each: what is left must be supported by a result or by the table.</summary>
    public string Without(string verdict)
    {
        foreach (string words in new[] { MetWords, GapWords })
            if (verdict.IndexOf(words, StringComparison.Ordinal) is >= 0 and var at) verdict = verdict.Remove(at, words.Length);
        return verdict;
    }
}

/// <summary>Zero-PII structured telemetry payload for <c>studio.*</c> events recorded on <see cref="AuthoringSession"/> (IO1–IO12).</summary>
public sealed record StudioTelemetry(
    string Operation,
    string Outcome,
    double? DurationMs = null,
    string? CommandKind = null,
    string? GateId = null,
    string? SurfaceHash12 = null,
    int? CaseCount = null,
    string? Code = null);
