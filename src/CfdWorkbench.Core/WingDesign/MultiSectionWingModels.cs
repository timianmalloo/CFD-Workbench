namespace CfdWorkbench.Core.WingDesign;

public enum ArchFamily
{
    Flat,
    Anhedral,
    Dihedral,
    /// <summary>Drooped tips: flat inboard, then down to the tip. Every shown text says that, and the stored name stays (Ruling 434 D2).</summary>
    Gull,
    Moustache,
    /// <summary>A gull: the middle rises to a crest, and the tips drop below the root (<see cref="WingArch.GullCrest"/>).</summary>
    CrestedGull
}

public enum PlanformOutline
{
    Tapered,
    Elliptical,
    Bell,
    ReflexHighAspect,
    LowSweepHighCamber,
    SweptInflectedSurf,
    StraightMedian,
    MoustacheSurf,
    ShearedEllipse
}

public sealed record SpanStationSpec(
    string StationLabel,
    double? EtaOverride,
    string ProfileId,
    double ThicknessRatio);

public sealed record MultiSectionWingSpec(
    string WingName,
    double SpanMeters,
    double RootChordMeters,
    double TipChordMeters,
    PlanformOutline PlanformOutline,
    ArchFamily ArchFamily,
    double ArchAngleDeg,
    double SweepQuarterChordDeg,
    double WashoutDeg,
    IReadOnlyList<SpanStationSpec> Stations,
    double TeThicknessMm = 0.50,
    bool AllowThinTeOverride = false,
    string? ThinTeOverrideReason = null,
    string TipStyle = "open",
    double? TipCapRatio = null,
    double? CornerLeMeters = null,
    double? CornerTeMeters = null)
{
    /// <summary>
    /// The outline turns into the tip (<see cref="TipTurn"/>). Every road that makes a new wing sets it. Without it the wing is the one of an earlier
    /// build, byte for byte: a stored council that is played again needs that.
    /// </summary>
    public bool TurnsTip { get; init; }

    /// <summary>The least tip chord before the corners are rounded, where a person states one and <see cref="TurnsTip"/> is set.</summary>
    public double? LeastTipChordMeters { get; init; }
}

public sealed record ManufacturingFloorCheck(
    double MinTeThicknessMm,
    double RequiredTeFloorMm,
    bool MeetsTeFloor,
    double RootXMaxThickness,
    bool RootSparZoneOk,
    string RootSparNote);

public sealed record MultiSectionSeedResult(
    byte[] FoilDslBytes,
    string SourceBlake3,
    string SurfaceHash,
    double AreaSquareMeters,
    double AspectRatio,
    ManufacturingFloorCheck ManufacturingCheck,
    string ManufacturingProvenance,
    IReadOnlyList<string> DeduplicatedProfileIds);
