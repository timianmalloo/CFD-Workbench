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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WaterRecord? Water = null);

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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TargetRootThicknessPercent = null);
