using System.Text.Json.Serialization;

namespace CfdWorkbench.Core.WingDesign;

public sealed record WingBriefRequest(
    string Discipline,
    double? LoadN,
    double? MassKg,
    double? KitKg,
    IReadOnlyList<double> SpeedsKn,
    double? DepthM = null,
    double? MaxSpanM = null,
    double? TargetAreaM2 = null,
    double? FuselageMm = null,
    double TeFloorMm = 0.50,
    bool AllowThinTeOverride = false,
    string? ThinTeOverrideReason = null,
    double? Taper = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RawUserPrompt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TargetWashoutDeg = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TargetRootThicknessPercent = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WaterRecord? Water = null)
{
    /// <summary>The flags that the person typed, which take the place of the values of the document (<see cref="Studio.TypedBrief"/>). Not written.</summary>
    [JsonIgnore] public Studio.StudioWingBriefArgs? Typed { get; init; }
    /// <inheritdoc cref="WingDesignBrief.StatedSpeedsKn"/>
    [JsonIgnore] public IReadOnlyList<double>? StatedSpeedsKn { get; init; }
    /// <inheritdoc cref="WingDesignBrief.StatedSpeedRangeKn"/>
    [JsonIgnore] public WingSpeedRange? StatedSpeedRangeKn { get; init; }
    /// <summary>The cruise speed or range that the person stated, a single one with equal ends, else null. Not written.</summary>
    [JsonIgnore] public WingSpeedRange? StatedCruiseRangeKn { get; init; }
    /// <summary>The limits on the size of the wing that the words state, without those that a flag replaced. Not written.</summary>
    [JsonIgnore] public IReadOnlyList<WingLimit>? StatedLimits { get; init; }
    /// <summary>The corners that the words ask to round. Not written.</summary>
    [JsonIgnore] public WingRoundingRequest? StatedRounding { get; init; }
    /// <summary>Speeds that the person states as a limit ("must fly at 8 kn"). A wing that cannot fly there is not offered (Ruling 426 D1). Not written.</summary>
    [JsonIgnore] public IReadOnlyList<double>? RequiredSpeedsKn { get; init; }
}

/// <summary>
/// The flags that were typed beside the words of a brief, by name and as typed. Flags and words together are the whole request, so a stored
/// brief that is read again gives the same request (FR-361).
/// </summary>
/// <param name="WordsLength">How much of the words a flag wins over. Words that were added later win over the flag.</param>
public sealed record WingTypedFlags(IReadOnlyDictionary<string, string> Values, int WordsLength);

public sealed record WingBriefWarning(
    string Code,
    string Message,
    double? SpeedKn,
    double? MeasuredValue,
    double? LimitValue);

public sealed record WingOperatingTarget(
    double SpeedKn,
    double SpeedMps,
    double DynamicPressurePa,
    double CavitationNumberSigma,
    double RequiredCl,
    double EstimatedReRoot,
    double EstimatedReTip,
    bool InsideAdmittedReBracket,
    IReadOnlyList<string> Warnings);

public sealed record WingDesignBrief(
    int SchemaVersion,
    string ArtifactKind,
    string BriefBlake3,
    string Discipline,
    double LoadN,
    double DepthM,
    double MaxSpanM,
    double TargetAreaM2,
    double AspectRatio,
    double EstimatedRootChordM,
    double EstimatedTipChordM,
    double EstimatedTaper,
    double? FuselageLengthMm,
    string FuselageTrimProvenance,
    double TeFloorMm,
    bool AllowThinTeOverride,
    string? ThinTeOverrideReason,
    WaterRecord Water,
    IReadOnlyList<WingOperatingTarget> OperatingTargets,
    bool InsideAdmittedReBracket,
    IReadOnlyList<WingBriefWarning> Warnings,
    double WallMs,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RawUserPrompt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TargetWashoutDeg = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TargetRootThicknessPercent = null)
{
    /// <summary>Null for a brief without words, and for one that was stored before the flags were kept.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public WingTypedFlags? TypedFlags { get; init; }
    // A missing flag in an earlier artifact gives no evidence of what the person stated.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? WaterKindDefaulted { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? WaterTemperatureDefaulted { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? WaterTemperatureConvertedFrom { get; init; }
    /// <summary>
    /// The speeds that the person stated. The others of <see cref="OperatingTargets"/> were added by Workbench. Null when the caller
    /// did not say. It is not written, so that a stored brief keeps its form.
    /// The words of the brief are stored, and <see cref="WingRequestReader"/> gives the same speeds from them again.
    /// </summary>
    [JsonIgnore] public IReadOnlyList<double>? StatedSpeedsKn { get; init; }
    /// <summary>The lowest speed that the person stated; null when none was. A caller that did not say who gave the speeds gave them itself.</summary>
    [JsonIgnore] public double? LowestStatedKn => StatedSpeedsKn is null ? OperatingTargets[0].SpeedKn : StatedSpeedsKn.Count > 0 ? StatedSpeedsKn.Min() : null;
    /// <summary>The ends of the speeds when the person stated a range, else null. Not written, for the same reason.</summary>
    [JsonIgnore] public WingSpeedRange? StatedSpeedRangeKn { get; init; }
    /// <summary>The cruise speed or range that the person stated, a single one with equal ends, else null. Not written.</summary>
    [JsonIgnore] public WingSpeedRange? StatedCruiseRangeKn { get; init; }
    /// <summary>The limits on the size of the wing that the words state, without those that a flag replaced. Not written.</summary>
    [JsonIgnore] public IReadOnlyList<WingLimit>? StatedLimits { get; init; }
    /// <summary>The corners that the words ask to round. Not written.</summary>
    [JsonIgnore] public WingRoundingRequest? StatedRounding { get; init; }
    /// <summary>Speeds that the person states as a limit ("must fly at 8 kn"). A wing that cannot fly there is not offered (Ruling 426 D1). Not written.</summary>
    [JsonIgnore] public IReadOnlyList<double>? RequiredSpeedsKn { get; init; }
}
