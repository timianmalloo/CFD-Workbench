using System.Text.RegularExpressions;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Studio;

/// <summary>"/edit height 50% +2%, 75% -1%, tip 0": the open wing gets the height curve of these words in place of its own (FR-369).</summary>
internal static class StudioHeightEdit
{
    public const string Target = "height";
    private const string Usage = "State each place and its height, for example: /edit height 50% +2%, 75% -1%, tip 0."; // COPY-3020

    /// <summary>The heights of the words behind the command. They are read by the one reader, under a heading that says what they are.</summary>
    private static WingHeightRequest? Read(string words) => WingHeightRequest.In("heights: " + FreeRoot.Replace(words, ""));

    /// <summary>The word of the person that the lock of the root may go.</summary>
    private static readonly Regex FreeRoot = new(@"[,;]?\s*\bfree\s+(?:the\s+)?root\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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
            var (bytes, changed) = With(snap.Source, asked, FreeRoot.IsMatch(words));
            string accepted = session.CommitAssistantEdit(opId, snap.AcceptedId, bytes);
            return new(true, true, "edit", $"{asked.Reading} {WingHeightCheck.Of(asked, bytes).Words}{changed}", AcceptedId: accepted, SurfaceHash: session.Snapshot().SurfaceHash, RequestedLens: "Foil");
        }
        catch (ContractError error)
        {
            return new(false, false, "edit", error.Reason ?? "The heights were not set. Nothing changed.", RefusalCode: error.Code); // COPY-3021
        }
    }

    /// <summary>
    /// The same wing with these heights, and what else had to change for them. All else stays: the outline, the twist, the sections, the tip and
    /// the locks. The one lock that can forbid these heights is named, and it goes only on the word of the person. (An open wing has no other kind
    /// of lock: the geometry check admits none.)
    /// </summary>
    private static (byte[] Source, string Changed) With(byte[] source, WingHeightRequest asked, bool freeRoot)
    {
        if (FoilSource.Parse(source).Definition is not { Kind: "foil" } wing) throw new ContractError("DSL-PATCH");
        var (knots, x, heights) = asked.Channel(wing.HalfSpan);
        string changed = "";
        var locks = wing.Locks;
        if (heights[1] != 0 && locks.Any(l => l is { Kind: "root_mirror", Channel.Text: "dihedral" }))
        {
            if (!freeRoot) throw new ContractError("DSL-LOCK", "Straight panels leave the root at an angle, and the lock root_mirror dihedral keeps your wing level there. Nothing changed. To take this lock away, send the command again and add: free the root."); // COPY-3056
            locks = [.. locks.Where(l => l is not { Kind: "root_mirror", Channel.Text: "dihedral" })];
            changed = " The lock root_mirror dihedral is gone, as you asked. Every other lock stays."; // COPY-3057
        }
        var curves = new Dictionary<string, Curve>(wing.Curves, StringComparer.Ordinal)
        {
            ["dihedral"] = wing.Curves["dihedral"] with { Degree = 3, Knots = knots, Points = [.. x.Zip(heights, (a, b) => new[] { a, b })], Ids = [.. x.Select((_, i) => $"cv-{i}")], Tangents = [] }
        };
        byte[] printed = FoilSource.Print(wing with { Curves = curves, Locks = locks });
        if (wing.Version != "4.0" || x.Length is >= 6 and <= 10) return (printed, changed);
        return (FoilSource.EnsureHeader41(printed), changed + $" The file is now FoilDSL 4.1: a curve of 4.0 holds 6 to 10 points, and this one has {x.Length}."); // COPY-3058
    }
}
