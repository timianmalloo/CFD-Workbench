using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>
/// Writes a foil again with its geometry alone (docs/specs/foildsl.md, sections 4 and 8). It is an allowlist: the words and the texts that make the
/// shape are written, what is known and makes no shape (comments, ids, tangent rows, locks, assertions, provenance) is left out, each name becomes a
/// number, and anything else is refused.
/// </summary>
internal static partial class CleanFoil
{
    private static readonly HashSet<string> Shape = new(StringComparer.Ordinal)
    {
        "foildsl", "foil", "units", "mm", "cm", "m", "half_span", "evaluator", "symmetry", "mirror_y", "planform", "leading", "trailing", "corners", "round",
        "dihedral", "twist", "thickness", "profiles", "profile", "upper", "lower", "closure", "open", "closed", "sections", "at", "root", "center", "tip", "point",
        "rounded", "cv", "degree", "knots", "points"
    };

    /// <summary>The cleaned source. Its surface hash is the one of <paramref name="source"/>, or this throws.</summary>
    public static byte[] Of(byte[] source)
    {
        var tokens = Token().Matches(Encoding.UTF8.GetString(source)).Select(m => m.Value).Where(t => !char.IsWhiteSpace(t[0]) && t[0] != '#').ToList();
        var written = new List<string>();
        var profiles = new Dictionary<string, string>(StringComparer.Ordinal);
        int at = 0;
        string Next() => at < tokens.Count ? tokens[at++] : throw Unknown();
        string Text() => Next() is ['"', ..] text ? text : throw Unknown();
        void Skip(string open, string close)
        {
            if (Next() != open) throw Unknown();
            for (int depth = 1; depth > 0;)
            {
                string token = Next();
                depth += token == open ? 1 : token == close ? -1 : 0;
            }
        }
        while (at < tokens.Count)
        {
            string token = Next();
            if (Plain().IsMatch(token)) { written.Add(token); continue; }
            switch (token)
            {
                case "ids": Skip("[", "]"); continue;
                case "tangents" or "locks" or "constrain": Skip("{", "}"); continue;
                case "provenance": Text(); continue;
            }
            if (!Shape.Contains(token)) throw Unknown();
            written.Add(token);
            switch (token)
            {
                case "foildsl": written.Add(Version().Match(Text()) is { Success: true } version ? version.Value : throw Unknown()); break;
                case "foil": Text(); written.Add("\"wing\""); break;
                case "evaluator": written.Add(Text() == "\"cfdw-cv\"" && Text() == "\"2\"" ? "\"cfdw-cv\" \"2\"" : throw Unknown()); break;
                case "profile":
                    string name = Text();
                    if (!profiles.TryGetValue(name, out string? number)) profiles[name] = number = "\"p" + profiles.Count + "\"";
                    written.Add(number);
                    break;
            }
        }
        byte[] clean = Encoding.UTF8.GetBytes(string.Join(' ', written) + "\n");
        var (before, after) = (FoilSource.Parse(source), FoilSource.Parse(clean));
        if (!before.IsParsed || !after.IsParsed || before.SurfaceHash is null || before.SurfaceHash != after.SurfaceHash)
            throw new ContractError(AzureCodes.RequestInvalid, "The wing could not be written without its names and notes, so nothing was sent.");
        return clean;
    }

    // The place is not named: what stands there may be a note of the person.
    private static ContractError Unknown() => new(AzureCodes.RequestInvalid, "The wing has a field that this version does not know, so nothing was sent.");

    // White space, a comment to the end of its line, a text with its escapes, a number, a word, or one sign.
    [GeneratedRegex("""\s+|\#[^\n]*|"(?:[^"\\]|\\.)*"|[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?|[A-Za-z_][A-Za-z0-9_]*|.""", RegexOptions.CultureInvariant)] private static partial Regex Token();
    [GeneratedRegex(@"\A(?:[+-]?[\d.][\d.eE+-]*|[{}\[\](),%])\z", RegexOptions.CultureInvariant)] private static partial Regex Plain();
    [GeneratedRegex("\\A\"4\\.[0-3]\"\\z", RegexOptions.CultureInvariant)] private static partial Regex Version();
}
