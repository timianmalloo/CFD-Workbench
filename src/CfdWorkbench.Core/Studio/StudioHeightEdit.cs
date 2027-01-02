using System.Text.RegularExpressions;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Studio;

/// <summary>"/edit height 50% +2%, 75% -1%, tip 0": the open wing gets the height curve of these words in place of its own (FR-369).</summary>
internal static class StudioHeightEdit
{
    public const string Target = "height";
    private const string Usage = "State each place and its height, for example: /edit height 50% +2%, 75% -1%, tip 0."; // COPY-3020

    /// <summary>The heights of the words behind the command. They are read by the one reader, under a heading that says what they are.</summary>
    private static WingHeightRequest? Read(string words) => WingHeightRequest.In("heights: " + words);

    public static StudioCommandParseResult Parse(string raw)
    {
        string words = Regex.Replace(raw, @"^\s*/edit\s+heights?\b:?", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Read(words) switch
        {
            null => new(false, null, StudioSlashCommandParser.SyntaxErrorCode, Usage),
            { Problem: { } problem } => new(false, null, StudioSlashCommandParser.RangeErrorCode, problem),
            _ => new(true, new StudioSlashCommand.Edit(raw, Target, 0, words, false), null, null)
        };
    }

    public static StudioCommandOutcome Execute(AuthoringSession session, string words, string opId)
    {
        var snap = session.Snapshot();
        try
        {
            var asked = Read(words) ?? throw new ContractError(StudioSlashCommandParser.SyntaxErrorCode, Usage);
            byte[] bytes = With(snap.Source, asked);
            string accepted = session.CommitAssistantEdit(opId, snap.AcceptedId, bytes);
            return new(true, true, "edit", $"{asked.Reading} {WingHeightCheck.Of(asked, bytes).Words}", AcceptedId: accepted, SurfaceHash: session.Snapshot().SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError error)
        {
            return new(false, false, "edit", error.Reason ?? "The heights were not set. Nothing changed.", RefusalCode: error.Code); // COPY-3021
        }
    }

    /// <summary>The same wing with these heights. All else stays: the outline, the twist, the sections and the tip.</summary>
    internal static byte[] With(byte[] source, WingHeightRequest asked)
    {
        if (FoilSource.Parse(source).Definition is not { Kind: "foil" } wing) throw new ContractError("DSL-PATCH");
        var (knots, x, heights) = asked.Channel(wing.HalfSpan);
        var curves = new Dictionary<string, Curve>(wing.Curves, StringComparer.Ordinal)
        {
            ["dihedral"] = wing.Curves["dihedral"] with { Degree = 3, Knots = knots, Points = [.. x.Zip(heights, (a, b) => new[] { a, b })], Ids = [.. x.Select((_, i) => $"cv-{i}")], Tangents = [] }
        };
        // A panel that leaves the root at an angle has a corner on the mirror plane, and the root lock of this curve forbids one.
        var locks = heights[1] == 0 ? wing.Locks : [.. wing.Locks.Where(l => l is not { Kind: "root_mirror", Channel.Text: "dihedral" })];
        return FoilSource.Print(wing with { Curves = curves, Locks = locks });
    }
}
