using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Desktop.Studio;

// The stated heights of a wing seen from the front (FR-369). The words are read and measured in Core; here they reach the cards and the receipts.
public partial class StudioWorkspaceView
{
    /// <summary>What was read of the heights in these words, before a wing is built. Empty when they state none.</summary>
    private static string[] HeightsRead(string? words) => WingHeightRequest.ReadingOf(words) is { } heights ? [heights] : [];

    /// <summary>The stated heights against those of the open wing, behind a receipt. Empty when the words state none.</summary>
    private string HeightsOfTheOpenWing(string? words) => controller?.ActiveSession.Snapshot().Source is { } source && WingHeightCheck.Line(words, source) is { } line ? " " + line : "";

    /// <summary>Why the pick of a council is not applied for the person: it has another shape than the words ask for, or misses a stated height. Null when nothing holds it back.</summary>
    internal static string? PickHeldBack(WingDesignBrief brief, CouncilMode mode, WingGoalSeekCandidateResult pick) =>
        CouncilDesignReview.ShapeNotHeld(brief, mode) is { } shape ? StudioCopy.CouncilPickHasAnotherShape(shape)
        : WingHeightCheck.Misses(brief.RawUserPrompt, WingReportModels.DecodeChunks(pick.FoilDslBase64Chunks)) is { Count: > 0 } missed ? StudioCopy.CouncilPickMissesHeights(pick.CandidateSlug, missed) : null;

    /// <summary>The stated heights against those of an offered wing, whatever made it.</summary>
    private static IEnumerable<string> HeightLines(IReadOnlyList<string> chunks, string? words)
    {
        string? line = null;
        // Bytes that cannot be read have no heights; the preview names their fault.
        try { line = WingHeightCheck.Line(words, Convert.FromBase64String(string.Concat(chunks))); }
        catch (FormatException) { }
        return line is null ? [] : [line];
    }
}
