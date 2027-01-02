using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Desktop.Studio;

// The stated heights of a wing seen from the front (FR-369). The words are read and measured in Core; here they reach the cards and the receipts.
public partial class StudioWorkspaceView
{
    /// <summary>What was read of the heights in these words, before a wing is built. Empty when they state none.</summary>
    private static string[] HeightsRead(string? words) => WingHeightRequest.In(words) is { } heights ? [heights.Reading] : [];

    /// <summary>The stated heights against those of the open wing, behind a receipt. Empty when the words state none.</summary>
    private string HeightsOfTheOpenWing(string? words) => controller?.ActiveSession.Snapshot().Source is { } source && WingHeightCheck.Line(words, source) is { } line ? " " + line : "";

    /// <summary>The stated heights against those of an offered wing, whatever made it.</summary>
    private static IEnumerable<string> HeightLines(IReadOnlyList<string> chunks, string? words)
    {
        string? line = null;
        // Bytes that are no wing have no heights; the preview names their fault.
        try { line = WingHeightCheck.Line(words, Convert.FromBase64String(string.Concat(chunks))); }
        catch (Exception ex) when (ex is FormatException or Core.ContractError) { }
        return line is null ? [] : [line];
    }
}
