using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>A speed the draft is measured at. <paramref name="Stated"/> is false for one that Workbench added.</summary>
public sealed record WingRequestSpeed(double SpeedKn, bool Stated, string? Quote);

public enum WingLimitKind { Span, AspectRatio, Area, TipChordRatio, TipChord, RootChord }

/// <summary><see cref="About"/> is shown beside the measured value and never judged.</summary>
public enum WingLimitRelation { Below, AtMost, Above, AtLeast, About }

/// <summary>One stated limit in its display unit: mm, cm², %, or none for an aspect ratio.</summary>
public sealed record WingLimit(WingLimitKind Kind, WingLimitRelation Relation, double Value, string Quote);

/// <summary>Which outline corners the text asks to round. A stated radius is the least one that meets the request.</summary>
public sealed record WingRoundingRequest(bool Leading, bool Trailing, double? MinRadiusMm, string Quote);

/// <summary>What the approved text says that Workbench can measure, and the numbers in it that nothing checks.</summary>
public sealed record WingRequest(IReadOnlyList<WingRequestSpeed> Speeds, IReadOnlyList<WingLimit> Limits,
    WingRoundingRequest? Rounding, IReadOnlyList<string> NotChecked);

/// <summary>
/// Reads speeds, limits and rounding from the approved request text (design-council-native-design, round r4, parts 1 and 4).
/// Pure. It never derives a value: a range gives its two ends as typed and its middle as added.
/// </summary>
// simplify: a second reader beside StudioBriefExtractor, whose grammar has no strict sign and turns a range into one target.
// Ceiling: English, the quantities below. Upgrade trigger: FoilReq gets "<", ">" and ranges.
public static class WingRequestReader
{
    public const string Version = "wing-request/1";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Number = @"(\d+(?:\.\d+)?)";
    private const string SpeedUnit = @"(?:knots?|kts?|kn)\b";
    private const string Compare = @"no\s+more\s+than|not\s+more\s+than|no\s+less\s+than|not\s+less\s+than|(?:must\s+)?not\s+exceed(?:ing)?|" +
        @"less\s+than|smaller\s+than|more\s+than|greater\s+than|larger\s+than|at\s+most|at\s+least|up\s+to|under|below|above|over|" +
        @"max(?:imum)?|min(?:imum)?|around|about|approximately|roughly|<=|>=|≤|≥|<|>|~";

    private static readonly Regex Clause = new(@"[^\r\n;]+", Options);
    private static readonly Regex Quantity = new(@"\b(?:(?<span>span)|(?<ar>aspect\s+ratio|AR)|(?<area>area)|(?<tip>tip\s+chord)|(?<root>root\s+chord)|(?<radius>radius))\b", Options);
    private static readonly Regex SpeedToken = new($@"{Number}\s*(?:{SpeedUnit})?\s*(?:(?<range>to|-|–|\.\.|and(?=\s*[\d.]+\s*{SpeedUnit}))|(?<list>,|/))\s*{Number}(?:\s*(?:,|/|and|,\s*and)\s*{Number})?\s*{SpeedUnit}|{Number}\s*{SpeedUnit}", Options);
    private static readonly Regex SpeedWord = new(@"\b(?<wind>wind)\b|\b(?:foil(?:ing)?|speeds?|velocity|cruise|take-?off|top|stall|glide)\b", Options);
    private static readonly Regex Rounded = new(@"\btips?\b[^.\r\n;]{0,40}?\bround(?:ed|ing)?\b|\bround(?:ed)?\b[^.\r\n;]{0,16}?\btips?\b", Options);
    private static readonly Regex EdgeName = new(@"\b(?<edge>leading|trailing)\s+edge\b", Options);
    private static readonly Regex Condition = new($@"{Number}\s*(?:kg\b|°|degrees?\b|celsius\b)", Options);
    private static readonly Regex AnyNumber = new(@"(?<![\w.])\d+(?:\.\d+)?", Options);

    public static WingRequest Read(string approvedText)
    {
        ArgumentNullException.ThrowIfNull(approvedText);
        var used = new List<(int Start, int End)>();
        void Use(int start, int length) => used.Add((start, start + length));
        foreach (Match condition in Condition.Matches(approvedText)) Use(condition.Index, condition.Length);

        var speeds = ReadSpeeds(approvedText, Use);
        var limits = new List<WingLimit>();
        WingRoundingRequest? rounding = null;
        foreach (Match clause in Clause.Matches(approvedText))
        {
            ReadLimits(clause, limits, Use);
            if (Rounded.Match(clause.Value) is { Success: true } round && !Negated(clause.Value, round))
                rounding = ReadRounding(clause, rounding, Use);
        }

        var open = new List<string>();
        foreach (Match number in AnyNumber.Matches(approvedText))
            if (!used.Any(span => number.Index >= span.Start && number.Index < span.End))
            {
                string line = Clause.Matches(approvedText).First(c => number.Index >= c.Index && number.Index < c.Index + c.Length).Value.Trim(' ', '-', '\t');
                if (!open.Contains(line)) open.Add(line);
            }
        return new(speeds, limits, rounding, open);
    }

    private static List<WingRequestSpeed> ReadSpeeds(string text, Action<int, int> use)
    {
        var typed = new List<WingRequestSpeed>();
        foreach (Match token in SpeedToken.Matches(text))
        {
            int start = text.LastIndexOfAny(['\r', '\n', ';', '.'], Math.Max(0, token.Index - 1)) + 1;
            if (start > token.Index) start = token.Index;
            string before = text[start..token.Index], after = text[(token.Index + token.Length)..];
            var word = SpeedWord.Matches(before).LastOrDefault();
            // A wind is no foil speed. It stays in the list of what is not checked.
            if (Regex.IsMatch(after, @"^\s*(?:of\s+)?(?:true\s+)?wind\b", Options) || word is { } w && w.Groups["wind"].Success) continue;
            foreach (Group group in token.Groups.Cast<Group>().Skip(1).Where(g => g.Success && char.IsAsciiDigit(g.Value[0])))
                if (Parse(group.Value) is > 0 and <= 100 and var value && typed.All(s => s.SpeedKn != value))
                    typed.Add(new(value, true, token.Value.Trim()));
            use(token.Index, token.Length);
        }
        typed.Sort((a, b) => a.SpeedKn.CompareTo(b.SpeedKn));
        if (typed.Count == 2) typed.Insert(1, new((typed[0].SpeedKn + typed[1].SpeedKn) / 2, false, null));
        return typed;
    }

    private static void ReadLimits(Match clause, List<WingLimit> limits, Action<int, int> use)
    {
        var names = Quantity.Matches(clause.Value);
        for (int i = 0; i < names.Count; i++)
        {
            Match name = names[i];
            if (name.Groups["radius"].Success) continue;
            var kind = name.Groups["span"].Success ? WingLimitKind.Span : name.Groups["ar"].Success ? WingLimitKind.AspectRatio
                : name.Groups["area"].Success ? WingLimitKind.Area : name.Groups["tip"].Success ? WingLimitKind.TipChord : WingLimitKind.RootChord;
            int from = name.Index + name.Length;
            int to = i + 1 < names.Count ? names[i + 1].Index : clause.Length;
            // "less than 20% of root chord": the root named there is the base of the ratio, not another limit.
            bool ratio = kind == WingLimitKind.TipChord && Regex.IsMatch(clause.Value[from..], $@"^[^\d]{{0,40}}{Number}\s*%", Options);
            if (ratio) { kind = WingLimitKind.TipChordRatio; i++; }
            string unit = kind switch
            {
                WingLimitKind.AspectRatio => @"(?!\s*(?:mm|cm|m|kg|kn|kts?|%))",
                WingLimitKind.Area => @"\s*(?<unit>cm\s*(?:2|²|\^2)|m\s*(?:2|²|\^2))?",
                WingLimitKind.TipChordRatio => @"\s*%",
                _ => @"\s*(?<unit>mm|cm|m)\b"
            };
            string lead = Regex.Match(clause.Value[..name.Index], $@"(?:(?:{Compare})\s*(?:wing\s*|total\s*|surface\s*)*)$", Options).Value;
            var found = Bounds(clause.Value[from..to], unit, lead);
            int origin = clause.Index + from;
            if (found.Count == 0)
            {
                // "under 950 mm span": the value stands before the name.
                int back = i > 0 && !ratio ? names[i - 1].Index + names[i - 1].Length : 0;
                string head = clause.Value[back..name.Index];
                found = Bounds(head, unit, "").Where(b => Regex.IsMatch(head[(b.Start + b.Length)..], @"^\s*(?:max(?:imum)?\s+)?(?:wing\s*|total\s*|surface\s*)*$", Options)).ToList();
                origin = clause.Index + back;
            }
            foreach (var bound in found)
            {
                limits.Add(new(kind, bound.Relation, Display(kind, bound.Value, bound.Unit), clause.Value.Trim(' ', '-', '\t')));
                use(origin + bound.Start, bound.Length);
            }
        }
    }

    private static List<(WingLimitRelation Relation, double Value, string Unit, int Start, int Length)> Bounds(string text, string unit, string lead)
    {
        var result = new List<(WingLimitRelation, double, string, int, int)>();
        var range = Regex.Match(text, $@"^[^\d]{{0,40}}?(?:between\s+)?{Number}{Second(unit)}\s*(?:to|-|–|\.\.|and)\s*{Number}{unit}", Options);
        if (range.Success && !Regex.IsMatch(text[..range.Groups[1].Index], $@"(?:{Compare})\s*$", Options))
        {
            string u = range.Groups["unit"].Value;
            result.Add((WingLimitRelation.AtLeast, Parse(range.Groups[1].Value), u, range.Index, range.Length));
            result.Add((WingLimitRelation.AtMost, Parse(range.Groups[2].Value), u, range.Index, range.Length));
            return result;
        }
        foreach (Match m in Regex.Matches(text, $@"(?<cmp>{Compare})?\s*(?:of\s+|:\s*|=\s*|is\s+)?(?<![\w.]){Number}{unit}", Options))
        {
            string word = m.Groups["cmp"].Success ? m.Groups["cmp"].Value : result.Count == 0 ? lead : "";
            result.Add((RelationOf(word), Parse(m.Groups[1].Value), m.Groups["unit"].Value, m.Index, m.Length));
            if (result.Count == 2) break;
        }
        return result;
    }

    /// <summary>The unit of the first end of a range may be left out ("700 to 900 cm2").</summary>
    private static string Second(string unit) => "(?:" + unit.Replace("(?<unit>", "(?:", StringComparison.Ordinal) + ")?";

    private static WingLimitRelation RelationOf(string word)
    {
        string w = Regex.Replace(word.Trim().ToLowerInvariant(), @"\s+", " ");
        if (Regex.IsMatch(w, @"^(?:no more|not more|at most|up to|max|≤|<=|(?:must )?not exceed)")) return WingLimitRelation.AtMost;
        if (Regex.IsMatch(w, @"^(?:no less|not less|at least|min|≥|>=)")) return WingLimitRelation.AtLeast;
        if (Regex.IsMatch(w, @"^(?:less|smaller|under|below|<)")) return WingLimitRelation.Below;
        if (Regex.IsMatch(w, @"^(?:more|greater|larger|above|over|>)")) return WingLimitRelation.Above;
        return WingLimitRelation.About;
    }

    private static double Display(WingLimitKind kind, double value, string unit)
    {
        string u = unit.ToLowerInvariant();
        return kind switch
        {
            WingLimitKind.AspectRatio or WingLimitKind.TipChordRatio => value,
            WingLimitKind.Area => u.StartsWith('m') ? value * 10_000 : value,
            _ => u switch { "m" => value * 1000, "cm" => value * 10, _ => value }
        };
    }

    private static bool Negated(string clause, Match round) =>
        Regex.IsMatch(clause[..(round.Index + round.Length)], @"\b(?:not|no|never|without)\s+(?:be\s+|a\s+)?(?:rounded|round|rounding)\b\s*(?:tips?)?$", Options);

    private static WingRoundingRequest ReadRounding(Match clause, WingRoundingRequest? earlier, Action<int, int> use)
    {
        bool leading = false, trailing = false, named = false;
        int from = 0;
        foreach (Match edge in EdgeName.Matches(clause.Value))
        {
            named = true;
            bool optional = Regex.IsMatch(clause.Value[from..edge.Index], @"\b(?:can|may|could|optional(?:ly)?)\b", Options);
            from = edge.Index + edge.Length;
            if (optional) continue;
            if (edge.Groups["edge"].Value.StartsWith('l') || edge.Groups["edge"].Value.StartsWith('L')) leading = true; else trailing = true;
        }
        if (!named) leading = trailing = true;
        double? radius = null;
        if (Regex.Match(clause.Value, $@"\bradius\b[^\d]{{0,20}}{Number}\s*mm\b|{Number}\s*mm\s+(?:corner\s+)?radius\b", Options) is { Success: true } stated)
        {
            radius = Parse((stated.Groups[1].Success ? stated.Groups[1] : stated.Groups[2]).Value);
            use(clause.Index + stated.Index, stated.Length);
        }
        string quote = clause.Value.Trim(' ', '-', '\t');
        return earlier is null ? new(leading, trailing, radius, quote)
            // A later line that names no edge does not widen one that did.
            : earlier with { Leading = earlier.Leading || named && leading, Trailing = earlier.Trailing || named && trailing, MinRadiusMm = radius ?? earlier.MinRadiusMm };
    }

    private static double Parse(string number) => double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture);
}
