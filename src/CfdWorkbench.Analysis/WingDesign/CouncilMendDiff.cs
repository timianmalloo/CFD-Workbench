using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>One value that a mend changed. It holds numbers, words of the language and places, never free text of a model, so it
/// may stand in a block that only Workbench writes.</summary>
public sealed record CouncilMendChange(string Where, string Old, string New, bool AtTheFault)
{
    public string Text => $"{Where}: was {Old}, now {New}";
}

/// <summary>
/// Compares a draft with its mend, token by token. A model that is asked to mend one fault can also move the wing, and nobody
/// would see it: the answer beside the source was written for the first draft. Works on text, because the first draft does not parse.
/// </summary>
public static class CouncilMendDiff
{
    private const int ListedChanges = 40;
    // simplify: beyond this many token pairs the two sources are reported as different as a whole. Ceiling: about 2,800 changed
    // tokens on both sides; a draft of the first live run has 700 in all. Upgrade trigger: a real mend that reaches it.
    private const int MaxPairs = 8_000_000;

    private static readonly Regex Tokens = new("""#[^\r\n]*|"(?:[^"\\\r\n]|\\.)*"|[+-]?(?:[0-9]+(?:\.[0-9]+)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?|[A-Za-z_][A-Za-z_0-9]*|>=|<=|==|\S""",
        RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
    {
        "foildsl", "foil", "section", "units", "mm", "cm", "m", "mm2", "cm2", "m2", "half_span", "evaluator", "symmetry", "mirror_y", "planform", "leading",
        "trailing", "corners", "round", "cv", "degree", "knots", "points", "ids", "tangents", "smooth", "symmetric", "angle", "vertical", "horizontal", "dihedral",
        "twist", "thickness", "profiles", "profile", "upper", "lower", "closure", "open", "closed", "provenance", "asset", "sha256", "sections", "at", "root",
        "center", "tip", "rounded", "locks", "root_mirror", "freeze", "value", "bounds", "constrain", "tolerance"
    };

    private sealed record Token(string Text, string Shown, int Start, string Block, string Where);

    /// <summary>Every change from <paramref name="before"/> to <paramref name="after"/>, in the order of the source.</summary>
    public static IReadOnlyList<CouncilMendChange> Of(string before, string after, string status, CouncilSourceFault? fault)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var a = Read(before);
        var b = Read(after);
        int head = 0, tail = 0;
        while (head < a.Count && head < b.Count && a[head].Text == b[head].Text) head++;
        while (tail < a.Count - head && tail < b.Count - head && a[^(tail + 1)].Text == b[^(tail + 1)].Text) tail++;
        int n = a.Count - head - tail, m = b.Count - head - tail;
        if (n == 0 && m == 0) return [];
        if ((long)n * m > MaxPairs) return [new("the whole source", $"{a.Count} parts", $"{b.Count} parts", false)];

        // Longest common run of tokens in what is left between the equal ends.
        var common = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                common[i, j] = a[head + i].Text == b[head + j].Text ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
        var (from, to, block) = FaultRange(a, before, status, fault);
        var changes = new List<CouncilMendChange>();
        for (int i = 0, j = 0; i < n || j < m;)
        {
            if (i < n && j < m && a[head + i].Text == b[head + j].Text) { i++; j++; continue; }
            int oldFrom = i, newFrom = j;
            while ((i < n || j < m) && !(i < n && j < m && a[head + i].Text == b[head + j].Text))
                if (j >= m || i < n && common[i + 1, j] >= common[i, j + 1]) i++; else j++;
            var place = oldFrom < i ? a[head + oldFrom] : b[head + newFrom];
            int first = head + oldFrom, last = head + Math.Max(oldFrom, i - 1);
            changes.Add(new(place.Where, Shown(a, head + oldFrom, head + i), Shown(b, head + newFrom, head + j),
                from >= 0 && first <= to && last >= from || block != null && place.Block == block));
        }
        return changes;
    }

    /// <summary>What a person and the other models are told about one mend.</summary>
    public static IReadOnlyList<string> Outside(IReadOnlyList<CouncilMendChange> changes)
    {
        string[] others = [.. changes.Where(c => !c.AtTheFault).Select(c => c.Text)];
        return others.Length <= ListedChanges ? others
            : [.. others.Take(ListedChanges), string.Create(CultureInfo.InvariantCulture, $"and {others.Length - ListedChanges} more")];
    }

    // A fault of syntax is a few tokens wide: the parser stops at the first token that it cannot read, just after the cause. A
    // fault of one curve is the whole of that curve. A fault of the geometry has no place, so every change is named.
    private static (int From, int To, string? Block) FaultRange(List<Token> tokens, string source, string status, CouncilSourceFault? fault)
    {
        if (fault is not { Line: { } line, Column: { } column }) return (-1, -1, null);
        int start = 0;
        for (int i = 1; i < line && start >= 0; i++) start = source.IndexOf('\n', start) + 1;
        int at = tokens.FindIndex(t => t.Start >= start + column - 1);
        if (at < 0) return (-1, -1, null);
        return status is "DSL-SYNTAX" or "DSL-LEX" ? (Math.Max(0, at - 4), at + 1, null) : (-1, -1, tokens[at].Block);
    }

    private static string Shown(List<Token> tokens, int from, int to)
    {
        if (from == to) return "nothing";
        string text = string.Join(' ', tokens.Skip(from).Take(to - from).Select(t => t.Shown));
        return text.Length <= 80 ? text : text[..80] + "…";
    }

    private static List<Token> Read(string source)
    {
        var list = new List<Token>();
        var blocks = new Stack<string>();
        string word = "", key = "";
        int profiles = 0, point = 0;
        foreach (Match match in Tokens.Matches(source))
        {
            string text = match.Value;
            if (text[0] == '#') continue;
            bool isWord = char.IsAsciiLetter(text[0]) || text[0] == '_';
            bool isNumber = !isWord && (char.IsAsciiDigit(text[^1]) || char.IsAsciiDigit(text[0]));
            if (text == "{")
            {
                blocks.Push(word == "profile" ? $"section {++profiles}" : word is "foil" or "planform" or "profiles" ? "" : word);
                key = "";
            }
            if (isWord && Words.Contains(text))
            {
                if (text != "cv") word = text;
                key = text;
                point = 0;
            }
            if (text == "(") point++;
            string block = string.Join(", ", blocks.Reverse().Where(b => b.Length > 0));
            string detail = key == "points" ? point == 0 ? "points" : $"point {point}" : key == "cv" ? "" : key;
            string where = string.Join(", ", new[] { block, detail }.Where(s => s.Length > 0));
            // 0.30 and 0.3 are one value; only a change of value is a change.
            string compared = isNumber && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number)
                ? number.ToString("G29", CultureInfo.InvariantCulture) : text;
            list.Add(new(compared, isNumber || isWord && Words.Contains(text) || text.Length <= 2 && !isWord ? text : text[0] == '"' ? "(a name)" : "(a word)",
                match.Index, block, where.Length == 0 ? "the head of the source" : where));
            if (text == "}" && blocks.Count > 0) { blocks.Pop(); key = ""; }
        }
        return list;
    }
}
