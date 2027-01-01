using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// The whole question that a verdict answers: the bytes of the wing, the brief as compiled (speeds, load with the kit, water, depth and
/// limits) and the solved point that is shown beside it. Each result carries the question that it was worked out for, and a surface
/// shows or stores a result only while its question is the one on the screen. A new input of a verdict belongs here and nowhere else.
/// </summary>
/// <param name="WingHash">The hash of the bytes of the wing, so a name or a comment counts too.</param>
/// <param name="DocumentHash">The document of the brief.</param>
/// <param name="CompiledHash">The compiled brief. It holds the flags, which the document does not.</param>
/// <param name="Limits">The limits on the size that the words state.</param>
internal sealed record StudioVerdictQuestion(string WingHash, string? SeedPresetId, string? DocumentHash, string? CompiledHash, string Limits, string Speeds,
    StudioLocalLoad? Load, WaterRecord Water, (double Meters, string? PresetOf)? Depth)
{
    /// <summary>The solved 3D flow beside the local figures, or null. The summary of a verdict compares both.</summary>
    public string? SolvedPoint { get; init; }

    /// <summary>The same question without the solved point: what the local calculation answers.</summary>
    public StudioVerdictQuestion Local => SolvedPoint is null ? this : this with { SolvedPoint = null };
}

/// <summary>How a run of the verdict ended: with its value, or with the reason why there is none.</summary>
internal sealed record StudioVerdictEnd(StudioLocalEvaluation? Value, string Reason = "")
{
    public static StudioVerdictEnd NoWing { get; } = new(null, StudioVerdictWords.NoWing);
    public static StudioVerdictEnd Replaced { get; } = new(null, StudioVerdictWords.Replaced);
}
