using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>A speed the draft is measured at. <paramref name="Stated"/> is false for one that Workbench added.</summary>
public sealed record WingRequestSpeed(double SpeedKn, bool Stated, string? Quote);

public enum WingLimitKind { Span, AspectRatio, Area, TipChordRatio, TipChord, RootChord }

/// <summary><see cref="About"/> is shown beside the measured value and never judged.</summary>
public enum WingLimitRelation { Below, AtMost, Above, AtLeast, About }

/// <summary>One stated limit in its display unit: mm, cm², %, or none for an aspect ratio.</summary>
public sealed record WingLimit(WingLimitKind Kind, WingLimitRelation Relation, double Value, string Quote);

/// <summary>Which outline corners the text asks to round. A stated radius is the least one that meets the request, for its own edge.</summary>
public sealed record WingRoundingRequest(bool Leading, bool Trailing, double? LeadingMinMm, double? TrailingMinMm, string Quote);

/// <summary>What became of one number of the text.</summary>
public enum WingNumberUse { NotChecked, Speed, Limit, Rounding, LoadOrWater }

public sealed record WingRequestNumber(int Index, string Text, WingNumberUse Use);

/// <summary>What the approved text says that Workbench can measure. <paramref name="Numbers"/> holds every number of the text.</summary>
public sealed record WingRequest(IReadOnlyList<WingRequestSpeed> Speeds, IReadOnlyList<WingLimit> Limits,
    WingRoundingRequest? Rounding, IReadOnlyList<WingRequestNumber> Numbers, IReadOnlyList<string> NotChecked);

/// <summary>
/// Reads speeds, limits and rounding from the approved request text (design-council-native-design, round r4, parts 1 and 4).
/// Pure. It never derives a value: a range gives its two ends as typed and its middle as added. No number is lost: each one
/// is used, or stands in <see cref="WingRequest.NotChecked"/>, or the request is refused with the words that cannot be read.
/// </summary>
// simplify: a second reader beside StudioBriefExtractor, whose grammar has no strict sign and turns a range into one target.
// Ceiling: English, the quantities below. Upgrade trigger: FoilReq gets "<", ">" and ranges.
public static class WingRequestReader
{
    public const string Version = "wing-request/2";
    public const string UnreadableCode = "WING-REQUEST-UNREADABLE";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Number = @"(?<![\w.])(\d+(?:\.\d+)?|\.\d+)(?!\.?\d)";
    private const string SpeedUnit = @"(?:knots?|kts?|kn)\b";
    private const string Compare = @"no\s+more\s+than|not\s+more\s+than|no\s+less\s+than|not\s+less\s+than|(?:must\s+)?not\s+exceed(?:ing)?|" +
        @"less\s+than|smaller\s+than|more\s+than|greater\s+than|larger\s+than|at\s+most|at\s+least|up\s+to|under|below|above|over|" +
        @"max(?:imum)?|min(?:imum)?|around|about|approximately|roughly|<=|>=|≤|≥|<|>|~";
    /// <summary>Stands in the text for a digit that a speed has used, so that no limit reads it again.</summary>
    private const char Taken = '\u0001';

    private static readonly Regex Clause = new(@"[^\r\n;]+", Options);
    private static readonly Regex Quantity = new(@"\b(?:(?<span>span)|(?<ar>aspect\s+ratio|AR)|(?<area>area)|(?<tip>tip\s+chord)|(?<root>root\s+chord)|(?<radius>radius))\b", Options);
    // Every member of a list, in one match: the unit may stand after each of them and must stand after the last.
    private static readonly Regex SpeedList = new($@"(?<n>(?<![\w.])(?:\d+(?:\.\d+)?|\.\d+))(?:\s*(?:{SpeedUnit})?\s*(?:,\s*(?:and\b|or\b|to\b|then\b)?|/|&|\band\b|\bor\b|\bto\b|\bthen\b|\bthrough\b|-|–|—|\.\.)\s*(?<n>(?:\d+(?:\.\d+)?|\.\d+)))*\s*{SpeedUnit}", Options);
    private static readonly Regex SpeedWord = new(@"\b(?<wind>wind)\b|\b(?:foil(?:ing)?|speeds?|velocity|cruise|take-?off|top|stall|glide)\b", Options);
    private static readonly Regex Rounded = new(@"\btips?\b[^.\r\n;]{0,40}?\bround(?:ed|ing)?\b|\bround(?:ed)?\b[^.\r\n;]{0,16}?\btips?\b", Options);
    private static readonly Regex EdgeName = new(@"\b(?<edge>leading|trailing)\b(?:\s+edge\b)?", Options);
    private static readonly Regex Radius = new($@"\bradius\b(?:(?<cmp>\s+(?:{Compare}))|[^\d.,;]){{0,20}}?\s*{Number}\s*mm\b|(?:(?<cmp>{Compare})\s*)?{Number}\s*mm\s+(?:corner\s+|tip\s+)?radius\b", Options);
    private static readonly Regex Condition = new($@"{Number}\s*(?:kg\b|°|degrees?\b|celsius\b)", Options);
    // The 2 of "cm2" is part of its unit. Everything else with a digit is a number of the request.
    private static readonly Regex AnyNumber = new(@"(?<![\d.])(?!(?<=\d\s*(?:[cm]?m)\s*\^?)[23]\b)(?:\d+(?:\.\d+)*|\.\d+)", Options);
    // "0,95" and "1,000" can each mean two things. A list of short numbers with a comma between them is read as a list.
    private static readonly Regex DigitComma = new(@"[\d.]*\d,\d[\d.,]*", Options);
    private static readonly Regex TightList = new(@"^\d{1,2}(?:\.\d+)?(?:,\d{1,2}(?:\.\d+)?){2,}$", Options);

    public static WingRequest Read(string approvedText)
    {
        ArgumentNullException.ThrowIfNull(approvedText);
        foreach (Match comma in DigitComma.Matches(approvedText))
            if (!TightList.IsMatch(comma.Value.TrimEnd(','))) throw Unreadable(approvedText, comma.Index);

        var numbers = AnyNumber.Matches(approvedText).ToDictionary(n => n.Index, n => n.Value);
        var uses = new Dictionary<int, WingNumberUse>();
        void Use(Group number, int offset, WingNumberUse use)
        {
            int at = number.Index + offset;
            // A part of a number, or a number that already has a use, would change what the person wrote.
            if (!numbers.TryGetValue(at, out string? whole) || whole != number.Value || !uses.TryAdd(at, use)) throw Unreadable(approvedText, at);
        }
        foreach (Match condition in Condition.Matches(approvedText)) Use(condition.Groups[1], 0, WingNumberUse.LoadOrWater);

        var speeds = ReadSpeeds(approvedText, g => Use(g, 0, WingNumberUse.Speed));
        char[] rest = approvedText.ToCharArray();
        foreach (var (at, _) in uses.Where(u => u.Value == WingNumberUse.Speed)) Array.Fill(rest, Taken, at, numbers[at].Length);
        string text = new(rest);
        var limits = new List<WingLimit>();
        WingRoundingRequest? rounding = null;
        foreach (Match clause in Clause.Matches(text))
        {
            string quote = approvedText.Substring(clause.Index, clause.Length).Trim(' ', '-', '\t');
            ReadLimits(clause, quote, limits, (g, offset) => Use(g, offset, WingNumberUse.Limit));
            if (Rounded.Match(clause.Value) is { Success: true } round && !Negated(clause.Value, round))
                rounding = ReadRounding(clause, quote, rounding, g => Use(g, clause.Index, WingNumberUse.Rounding));
        }

        var all = numbers.OrderBy(n => n.Key).Select(n => new WingRequestNumber(n.Key, n.Value, uses.GetValueOrDefault(n.Key))).ToArray();
        return new(speeds, limits, rounding, all, all.Where(n => n.Use == WingNumberUse.NotChecked).Select(n => LineAt(approvedText, n.Index)).Distinct().ToArray());
    }

    private static string LineAt(string text, int index) =>
        Clause.Matches(text).First(c => index >= c.Index && index < c.Index + c.Length).Value.Trim(' ', '-', '\t');

    private static ContractError Unreadable(string text, int index) => new(UnreadableCode, $"Workbench cannot read this line: \"{LineAt(text, index)}\"");

    private static List<WingRequestSpeed> ReadSpeeds(string text, Action<Group> use)
    {
        var typed = new List<WingRequestSpeed>();
        foreach (Match token in SpeedList.Matches(text))
        {
            int start = text.LastIndexOfAny(['\r', '\n', ';', '.'], Math.Max(0, token.Index - 1)) + 1;
            if (start > token.Index) start = token.Index;
            string before = text[start..token.Index], after = text[(token.Index + token.Length)..];
            var word = SpeedWord.Matches(before).LastOrDefault();
            // A wind is no foil speed. It stays in the list of what is not checked.
            if (Regex.IsMatch(after, @"^\s*(?:of\s+)?(?:true\s+)?wind\b", Options) || word is { } w && w.Groups["wind"].Success) continue;
            foreach (Capture member in token.Groups["n"].Captures)
            {
                double value = Parse(member.Value);
                if (value is not (> 0 and <= 100)) throw Unreadable(text, member.Index);
                use(AsGroup(text, member));
                if (typed.All(s => s.SpeedKn != value)) typed.Add(new(value, true, token.Value.Trim()));
            }
        }
        typed.Sort((a, b) => a.SpeedKn.CompareTo(b.SpeedKn));
        if (typed.Count == 2) typed.Insert(1, new((typed[0].SpeedKn + typed[1].SpeedKn) / 2, false, null));
        return typed;
    }

    /// <summary>One member of a repeated group, as a match of its own.</summary>
    private static Group AsGroup(string text, Capture member) => new Regex(@"\G[\d.]+", Options).Match(text[..(member.Index + member.Length)], member.Index);

    private static void ReadLimits(Match clause, string quote, List<WingLimit> limits, Action<Group, int> use)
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
            // "AR 9, 10 to 20 kn": the list of speeds has taken the number that belongs to this name.
            if (Regex.IsMatch(clause.Value[from..to], $@"^\s*(?:of\s+|is\s+|:\s*|=\s*)?(?:{Compare})?\s*{Taken}", Options))
                throw new ContractError(UnreadableCode, $"Workbench cannot read this line: \"{quote}\"");
            // "less than 20% of root chord": the root named there is the base of the ratio, not another limit.
            bool ratio = kind == WingLimitKind.TipChord && Regex.IsMatch(clause.Value[from..], $@"^[^\d]{{0,40}}{Number}\s*%", Options);
            if (ratio) { kind = WingLimitKind.TipChordRatio; i++; }
            string unit = kind switch
            {
                WingLimitKind.AspectRatio => @"(?!\s*(?:mm|cm|m|kg|kn|kts?|%|°|degrees?)(?![a-z]))",
                WingLimitKind.Area => @"\s*(?<unit>cm\s*(?:2|²|\^2)|m\s*(?:2|²|\^2))",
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
                found = Bounds(head, unit, "").Where(b => Regex.IsMatch(head[(b.Number.Index + b.Number.Length)..], $@"^{unit}\s*(?:max(?:imum)?\s+)?(?:wing\s*|total\s*|surface\s*)*$", Options)).ToList();
                origin = clause.Index + back;
            }
            foreach (var bound in found)
            {
                limits.Add(new(kind, bound.Relation, Display(kind, Parse(bound.Number.Value), bound.Unit), quote));
                use(bound.Number, origin);
            }
        }
    }

    private static List<(WingLimitRelation Relation, Group Number, string Unit)> Bounds(string text, string unit, string lead)
    {
        var result = new List<(WingLimitRelation, Group, string)>();
        var range = Regex.Match(text, $@"^[^\d]{{0,40}}?(?:between\s+)?{Number}{Second(unit)}\s*(?:to|-|–|\.\.|and)\s*{Number}{unit}", Options);
        if (range.Success && !Regex.IsMatch(text[..range.Groups[1].Index], $@"(?:{Compare})\s*$", Options))
        {
            string u = range.Groups["unit"].Value;
            result.Add((WingLimitRelation.AtLeast, range.Groups[1], u));
            result.Add((WingLimitRelation.AtMost, range.Groups[2], u));
            return result;
        }
        foreach (Match m in Regex.Matches(text, $@"(?<cmp>{Compare})?\s*(?:of\s+|:\s*|=\s*|is\s+)?{Number}{unit}", Options))
        {
            string word = m.Groups["cmp"].Success ? m.Groups["cmp"].Value : result.Count == 0 ? lead : "";
            result.Add((RelationOf(word), m.Groups[1], m.Groups["unit"].Value));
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

    private static WingRoundingRequest ReadRounding(Match clause, string quote, WingRoundingRequest? earlier, Action<Group> use)
    {
        bool leading = false, trailing = false;
        int from = 0;
        var edges = EdgeName.Matches(clause.Value).Select(m => (IsLeading: m.Groups["edge"].Value.StartsWith("l", StringComparison.OrdinalIgnoreCase), m.Index, End: m.Index + m.Length)).ToArray();
        foreach (var edge in edges)
        {
            bool optional = Regex.IsMatch(clause.Value[from..edge.Index], @"\b(?:can|may|could|optional(?:ly)?)\b", Options);
            from = edge.End;
            if (optional) continue;
            if (edge.IsLeading) leading = true; else trailing = true;
        }
        if (edges.Length == 0) leading = trailing = true;

        double? leadingMin = null, trailingMin = null;
        // "At most 5 mm" is no least radius. It stays in the list of what is not checked.
        var radii = Radius.Matches(clause.Value).Where(m => RelationOf(m.Groups["cmp"].Value) is not (WingLimitRelation.AtMost or WingLimitRelation.Below))
            .Select(m => m.Groups[1].Success ? m.Groups[1] : m.Groups[2]).ToArray();
        // One radius holds for every edge. Two radii belong to two edges in the order of the text. Anything else has no one reading.
        if (radii.Length > 1 && (radii.Length != edges.Length || edges.DistinctBy(e => e.IsLeading).Count() != edges.Length))
            throw new ContractError(UnreadableCode, $"Workbench cannot read this line: \"{quote}\"");
        for (int i = 0; i < radii.Length; i++)
        {
            double value = Parse(radii[i].Value);
            use(radii[i]);
            bool Holds(bool isLeading) => radii.Length == 1 ? edges.Length == 0 || edges.Any(e => e.IsLeading == isLeading) : edges[i].IsLeading == isLeading;
            if (Holds(true)) leadingMin = value;
            if (Holds(false)) trailingMin = value;
        }
        if (earlier is null) return new(leading, trailing, leadingMin, trailingMin, quote);
        // A later line that names no edge does not widen one that did. Of two radii for one edge the larger is the least that meets both.
        static double? Larger(double? a, double? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);
        return earlier with
        {
            Leading = earlier.Leading || edges.Length > 0 && leading, Trailing = earlier.Trailing || edges.Length > 0 && trailing,
            LeadingMinMm = Larger(earlier.LeadingMinMm, leadingMin), TrailingMinMm = Larger(earlier.TrailingMinMm, trailingMin)
        };
    }

    private static double Parse(string number) => double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture);
}
