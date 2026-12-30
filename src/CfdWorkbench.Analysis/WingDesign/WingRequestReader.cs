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
    public const string Version = "wing-request/3";
    public const string UnreadableCode = "WING-REQUEST-UNREADABLE";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // A number starts after no letter and no single point. Two points before it are the sign of a range.
    private const string NumberStart = @"(?<!\w|(?<!\.)\.)";
    private const string Digits = NumberStart + @"(?:\d+(?:\.\d+)?|\.\d+)(?!\.?\d)";
    private const string Number = "(" + Digits + ")";
    private const string SpeedUnit = @"(?:knots?|kts?|kn)\b";
    private const string Compare = @"no\s+more\s+than|not\s+more\s+than|no\s+less\s+than|not\s+less\s+than|(?:must\s+)?not\s+exceed(?:ing)?|" +
        @"less\s+than|smaller\s+than|more\s+than|greater\s+than|larger\s+than|at\s+most|at\s+least|up\s+to|under|below|above|over|" +
        @"max(?:imum)?|min(?:imum)?|around|about|approximately|roughly|<=|>=|≤|≥|<|>|~";
    private const string To = @"\s*(?:(?:to|through)\b|-|–|—|\.\.)\s*";
    private const string RangeJoint = "(?<joint>" + To + @"|\s*and\b\s*)";
    /// <summary>"but no more than": joins two values that each have a comparison of their own.</summary>
    private const string PairJoint = @"\s*,?\s*(?:(?:and|but|to)\s+)?(?:(?:must|stay|keep|be|is)\s+)*";
    private const string Before = @"(?:(?:of|is)\s+|[:=]\s*)?";
    /// <summary>What may follow an end of a range that has no unit. Any other word can be a unit or a thing that is counted.</summary>
    private const string Closes = @"(?=\s*(?:$|[,:)]|\.(?!\d)|(?:and|but|with|for|at|in)\b))";
    private const string LengthUnit = @"\s*(?:mm|cm|m)\b";
    private const string Adjectives = @"\s*(?:max(?:imum)?\s+)?(?:wing\s*|total\s*|surface\s*)*$";
    /// <summary>Stands in the text for a digit that a speed has used, so that no limit reads it again.</summary>
    private const char Taken = '\u0001';

    private static readonly Regex Clause = new(@"[^\r\n;]+", Options);
    private static readonly Regex Quantity = new(@"\b(?:(?<span>span)|(?<ar>aspect\s+ratio|AR)|(?<area>area)|(?<tip>tip\s+chord)|(?<root>root\s+chord)|(?<radius>radius))\b", Options);
    // Every member of a list, in one match: the unit may stand after each of them and must stand after the last.
    private static readonly Regex SpeedList = new($@"(?<n>{NumberStart}(?:\d+(?:\.\d+)?|\.\d+))(?:\s*(?:{SpeedUnit})?\s*(?:,\s*(?:and\b|or\b|to\b|then\b)?|/|&|\band\b|\bor\b|\bto\b|\bthen\b|\bthrough\b|-|–|—|\.\.)\s*(?<n>(?:\d+(?:\.\d+)?|\.\d+)))*\s*{SpeedUnit}", Options);
    // "AR 9, 10 to 20 kn": a number, or two, behind the name of another quantity and before a comma and a space is no speed.
    // The list of labels in StudioBriefExtractor is another one: it stands before a temperature, where a list of speeds is
    // another quantity too, so it holds "speed" and "wind", and it lets a list run on over its commas.
    // simplify: a fixed list of names. Add one when a request shows a new one.
    private static readonly Regex LabelledNumber = new(
        @"\b(?:ar|ratio|rider|mass|weight|load|span|area|chord|radius|taper|thickness|length|width|height|volume|depth|board|water|temperature|number|naca|section|version|option|candidate)\b" +
        $@"{Filler}(?<own>{Digits})(?:(?:{RangeJoint}|{PairJoint}(?:{Compare})\s*)(?<own>{Digits}))?(?=,\s)", Options);
    // The same words before a number that a list of speeds has taken all the same.
    private const string Filler = $@"(?:\s*(?:[:=]|(?:of|is|be|should|must|between|from)\b|{Compare}))*\s*";
    private static readonly Regex LabelledSpeed = new($"^{Filler}{Taken}", Options);
    private static readonly Regex SpeedWord = new(@"\b(?<wind>wind)\b|\b(?:foil(?:ing)?|speeds?|velocity|cruise|take-?off|top|stall|glide)\b", Options);
    private static readonly Regex Rounded = new(@"\btips?\b[^.\r\n;]{0,40}?\bround(?:ed|ing)?\b|\bround(?:ed)?\b[^.\r\n;]{0,16}?\btips?\b", Options);
    private static readonly Regex EdgeName = new(@"\b(?<edge>leading|trailing)\b(?:\s+edge\b)?", Options);
    private const string RadiusSize = $@"(?:(?:between\s+(?<lo>{Digits})(?<lou>{LengthUnit})?\s*and\s*|(?<lo>{Digits})(?<lou>{LengthUnit})?{To}))?(?<hi>{Digits})(?<hiu>{LengthUnit})";
    private static readonly Regex Radius = new($@"\bradius\b(?:(?<cmp>\s+(?:{Compare}))|[^\d.,;]){{0,20}}?\s*{RadiusSize}|(?:(?<cmp>{Compare})\s*)?{RadiusSize}\s+(?:corner\s+|tip\s+)?(?<name>radius)\b", Options);
    private static readonly Regex OtherRadius = new($@"(?<n>{Digits})(?:{LengthUnit})?\s*(?:and\b|or\b|/)\s*(?:an?\s+)?$", Options);
    private static readonly Regex Condition = new($@"{Number}\s*(?:kg\b|°|degrees?\b|celsius\b)", Options);
    // The 2 of "cm2" is part of its unit. Everything else with a digit is a number of the request.
    private static readonly Regex AnyNumber = new(@"(?<!\d|(?<!\.)\.)(?!(?<=\d\s*(?:[cm]?m)\s*\^?)[23]\b)(?:\d+(?:\.\d+)*|\.\d+)", Options);
    // "0,95" and "1,000" can each mean two things. A list of short numbers with a comma between them is read as a list.
    private static readonly Regex DigitComma = new(@"[\d.]*\d,\d[\d.,]*", Options);
    private static readonly Regex TightList = new(@"^\d{1,2}(?:\.\d+)?(?:,\d{1,2}(?:\.\d+)?){2,}$", Options);
    private static readonly Regex Thousands = new(@"^[1-9]\d{0,2}(?:,\d{3})+(?:\.\d+)?$", Options);
    private static readonly Regex PointThousands = new(@"(?<![\d.,])[1-9]\d{0,2}(?:\.\d{3})+(?![\d.])", Options);
    private const string CommaUnit = @"(?<unit>mm\b|cm\s*(?:2\b|²|\^2)|cm\b|m\s*(?:2\b|²|\^2)|m\b(?!\s*/)|°\s*C\b|degrees?\s*C(?:elsius)?\b|celsius\b)";
    private const string CommaJoint = @"(?:(?:(?:to|through|and|or|but)\b|-|–|—|\.\.|,|/)\s*)+";
    private static readonly Regex UnitAfter = new($@"\G\s*(?:{CommaJoint}(?:(?:{Compare})\s*)?[\d.,]*\d\s*)*{CommaUnit}", Options);
    private static readonly Regex UnitBefore = new($@"\d\s*{CommaUnit}\s*{CommaJoint}(?:(?:{Compare})\s*)?$", Options);
    private static readonly Regex NoUnitName = new(@"\b(?:AR|ratio)\b[^\d\r\n]{0,20}$", Options);

    public static WingRequest Read(string approvedText)
    {
        ArgumentNullException.ThrowIfNull(approvedText);
        string settled = SettleCommas(approvedText);
        var numbers = AnyNumber.Matches(settled).ToDictionary(n => n.Index, n => n.Value);
        var uses = new Dictionary<int, WingNumberUse>();
        void Use(Group number, int offset, WingNumberUse use)
        {
            int at = number.Index + offset;
            // A part of a number, or a number that already has a use, would change what the person wrote.
            if (!numbers.TryGetValue(at, out string? whole) || whole != number.Value || !uses.TryAdd(at, use)) throw Unreadable(approvedText, at);
        }
        foreach (Match condition in Condition.Matches(settled)) Use(condition.Groups[1], 0, WingNumberUse.LoadOrWater);

        var speeds = ReadSpeeds(settled, approvedText, g => Use(g, 0, WingNumberUse.Speed));
        char[] rest = settled.ToCharArray();
        foreach (var (at, _) in uses.Where(u => u.Value == WingNumberUse.Speed)) Array.Fill(rest, Taken, at, numbers[at].Length);
        string text = new(rest);
        var limits = new List<WingLimit>();
        WingRoundingRequest? rounding = null;
        foreach (Match clause in Clause.Matches(text))
        {
            string quote = approvedText.Substring(clause.Index, clause.Length).Trim(' ', '-', '\t');
            ReadLimits(clause, quote, limits, (g, offset) => Use(g, offset, WingNumberUse.Limit));
            if (Rounded.Match(clause.Value) is { Success: true } round && !Negated(clause.Value, round))
                rounding = ReadRounding(clause, quote, rounding, g => uses.ContainsKey(g.Index + clause.Index), g => Use(g, clause.Index, WingNumberUse.Rounding));
        }

        var all = numbers.OrderBy(n => n.Key).Select(n => new WingRequestNumber(n.Key, approvedText.Substring(n.Key, n.Value.Length), uses.GetValueOrDefault(n.Key))).ToArray();
        return new(speeds, limits, rounding, all, all.Where(n => n.Use == WingNumberUse.NotChecked).Select(n => LineAt(approvedText, n.Index)).Distinct().ToArray());
    }

    private static string LineAt(string text, int index) =>
        Clause.Matches(text).First(c => index >= c.Index && index < c.Index + c.Length).Value.Trim(' ', '-', '\t');

    private static ContractError Unreadable(string text, int index) => new(UnreadableCode, $"Workbench cannot read this line: \"{LineAt(text, index)}\"");

    private static ContractError UnreadableLine(string quote) => new(UnreadableCode, $"Workbench cannot read this line: \"{quote}\"");

    /// <summary>
    /// The text with a point for each decimal comma and with no thousands mark, in the same length, so that every position is one
    /// of the approved text too. A comma that its number and its unit do not settle is refused, and so is a text in which a
    /// comma has two meanings.
    /// </summary>
    private static string SettleCommas(string approvedText)
    {
        char[] text = approvedText.ToCharArray();
        var commas = DigitComma.Matches(approvedText).Select(m => (m.Index, Value: m.Value.TrimEnd(',', '.'))).Where(c => !TightList.IsMatch(c.Value))
            .Select(c => (c.Index, c.Value, Unit: CommaUnitOf(approvedText, c.Index, c.Index + c.Value.Length))).ToArray();
        static bool IsShort(string value) => Regex.IsMatch(value, @"^\d+,\d{1,2}$");
        // Two numbers "1,5 mm" are as good a reading as one, so a short part after the comma settles it only before m, m² and °C.
        static bool Settles(string value, string unit) =>
            (unit.StartsWith('m') || unit.StartsWith("cm", StringComparison.Ordinal)) && Regex.IsMatch(value, @"^0,\d+$") || unit is not ("" or "mm" or "cm" or "cm2") && IsShort(value);
        bool decimalComma = commas.Any(c => Settles(c.Value, c.Unit));
        foreach (var (index, value, unit) in commas)
        {
            bool isDecimal = Settles(value, unit) || decimalComma && unit is "mm" or "cm" && IsShort(value);
            if (!isDecimal && (decimalComma || unit is not ("mm" or "cm2") || !Thousands.IsMatch(value))) throw Unreadable(approvedText, index);
            string settled = isDecimal ? value.Replace(',', '.') : value.Replace(",", "", StringComparison.Ordinal).PadLeft(value.Length, '0');
            settled.CopyTo(0, text, index, settled.Length);
        }
        if (decimalComma && PointThousands.Match(approvedText) is { Success: true } point) throw Unreadable(approvedText, point.Index);
        return new(text);
    }

    /// <summary>The unit of the number at this place: its own, or that of the range or list that it stands in. Empty when there is none.</summary>
    private static string CommaUnitOf(string text, int start, int end)
    {
        int line = text.LastIndexOfAny(['\r', '\n'], Math.Max(0, start - 1)) + 1;
        string before = text[Math.Min(line, start)..start];
        if (NoUnitName.IsMatch(before)) return "";
        var unit = UnitAfter.Match(text, end);
        if (!unit.Success) unit = UnitBefore.Match(before);
        return Regex.Replace(unit.Groups["unit"].Value.ToLowerInvariant(), @"[\s^]", "").Replace('²', '2');
    }

    private static List<WingRequestSpeed> ReadSpeeds(string settled, string approvedText, Action<Group> use)
    {
        char[] open = settled.ToCharArray();
        foreach (Match label in LabelledNumber.Matches(settled))
            foreach (Capture own in label.Groups["own"].Captures) Array.Fill(open, Taken, own.Index, own.Length);
        string text = new(open);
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
                if (value is not (> 0 and <= 100)) throw Unreadable(approvedText, member.Index);
                use(AsGroup(text, member));
                if (typed.All(s => s.SpeedKn != value)) typed.Add(new(value, true, approvedText.Substring(token.Index, token.Length).Trim()));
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
            // "AR 9 and 10 to 20 kn": the list of speeds has taken the number that belongs to this name.
            if (LabelledSpeed.IsMatch(clause.Value[from..to])) throw UnreadableLine(quote);
            // "less than 20% of root chord": the root named there is the base of the ratio, not another limit.
            bool ratio = kind == WingLimitKind.TipChord && (Regex.IsMatch(clause.Value[from..], $@"^[^\d]{{0,40}}{Number}\s*%", Options) ||
                TwoEnds(clause.Value[from..to], @"\s*%", atStart: true).Success);
            if (ratio)
            {
                kind = WingLimitKind.TipChordRatio;
                if (i + 1 < names.Count && names[i + 1].Groups["root"].Success && Regex.IsMatch(clause.Value[from..to], @"%\s*(?:of\s+)?(?:the\s+)?$", Options)) i++;
            }
            string unit = kind switch
            {
                WingLimitKind.AspectRatio => @"(?!\s*(?:mm|cm|m|kg|kn|kts?|%|°|degrees?)(?![a-z]))",
                WingLimitKind.Area => @"\s*(?:cm\s*(?:2|²|\^2)|m\s*(?:2|²|\^2))",
                WingLimitKind.TipChordRatio => @"\s*%",
                _ => LengthUnit
            };
            string lead = Regex.Match(clause.Value[..name.Index], $@"(?:(?:{Compare})\s*(?:wing\s*|total\s*|surface\s*)*)$", Options).Value;
            var found = Bounds(clause.Value[from..to], unit, kind, lead, quote, atStart: true);
            int origin = clause.Index + from;
            if (found.Count == 0)
            {
                // "under 950 mm span": the value stands before the name.
                int back = i > 0 && !ratio ? names[i - 1].Index + names[i - 1].Length : 0;
                string head = clause.Value[back..name.Index];
                found = Bounds(head, unit, kind, "", quote, atStart: false);
                origin = clause.Index + back;
            }
            foreach (var bound in found)
            {
                limits.Add(new(kind, bound.Relation, Display(kind, bound.Number.Value, bound.Unit), quote));
                use(bound.Number, origin);
            }
        }
    }

    /// <summary>
    /// Two values that belong together: a range, or two comparisons. Behind the name they are the first numbers, before it the
    /// last ones. Each keeps its own unit, and one without a unit takes that of the other.
    /// </summary>
    private static Match TwoEnds(string text, string unit, bool atStart)
    {
        string ends = $@"(?<between>between\s+)?(?:(?<cmp1>{Compare})\s*)?{Before}(?<n1>{Digits})(?<u1>{unit})?" +
            $@"(?:{RangeJoint}|{PairJoint}(?<cmp2>{Compare})\s*{Before})(?<n2>{Digits})(?:(?<u2>{unit})|{Closes})";
        var match = Regex.Match(text, atStart ? @"^[^\d]{0,40}?" + ends : ends + Adjectives, Options);
        bool one = match.Groups["cmp1"].Success, two = match.Groups["cmp2"].Success, second = match.Groups["u2"].Success;
        bool list = !two && !second && !match.Groups["between"].Success && match.Groups["joint"].Value.Trim().Equals("and", StringComparison.OrdinalIgnoreCase);
        // "Under 900 to 950 mm" is no range, and "0.95 m and 3" names two things.
        return one && !two || !second && !match.Groups["u1"].Success || list ? Match.Empty : match;
    }

    private static List<(WingLimitRelation Relation, Group Number, string Unit)> Bounds(string text, string unit, WingLimitKind kind, string lead, string quote, bool atStart)
    {
        var result = new List<(WingLimitRelation, Group, string)>();
        if (TwoEnds(text, unit, atStart) is { Success: true } pair)
        {
            Group n1 = pair.Groups["n1"], n2 = pair.Groups["n2"], u1 = pair.Groups["u1"], u2 = pair.Groups["u2"];
            string first = (u1.Success ? u1 : u2).Value, second = (u2.Success ? u2 : u1).Value;
            if (pair.Groups["cmp2"].Success)
                return [(RelationOf(pair.Groups["cmp1"].Success ? pair.Groups["cmp1"].Value : lead), n1, first), (RelationOf(pair.Groups["cmp2"].Value), n2, second)];
            bool falls = Display(kind, n1.Value, first) > Display(kind, n2.Value, second);
            // "Between" holds in both orders. "115 to 20 mm" can be a change along the wing, and nobody means 950 m in "between 950 and 1 m".
            if (falls && !(pair.Groups["between"].Success && u1.Success && u2.Success)) throw UnreadableLine(quote);
            return falls ? [(WingLimitRelation.AtLeast, n2, second), (WingLimitRelation.AtMost, n1, first)] : [(WingLimitRelation.AtLeast, n1, first), (WingLimitRelation.AtMost, n2, second)];
        }
        // "Under 950 mm span": before the name, only the value that touches it counts.
        foreach (Match m in Regex.Matches(text, $@"(?<cmp>{Compare})?\s*{Before}(?<n>{Digits})(?<unit>{unit})" + (atStart ? "" : Adjectives), Options))
        {
            string word = m.Groups["cmp"].Success ? m.Groups["cmp"].Value : result.Count == 0 ? lead : "";
            result.Add((RelationOf(word), m.Groups["n"], m.Groups["unit"].Value));
            if (result.Count == 2) break;
        }
        return result;
    }

    private static WingLimitRelation RelationOf(string word)
    {
        string w = Regex.Replace(word.Trim().ToLowerInvariant(), @"\s+", " ");
        if (Regex.IsMatch(w, @"^(?:no more|not more|at most|up to|max|≤|<=|(?:must )?not exceed)")) return WingLimitRelation.AtMost;
        if (Regex.IsMatch(w, @"^(?:no less|not less|at least|min|≥|>=)")) return WingLimitRelation.AtLeast;
        if (Regex.IsMatch(w, @"^(?:less|smaller|under|below|<)")) return WingLimitRelation.Below;
        if (Regex.IsMatch(w, @"^(?:more|greater|larger|above|over|>)")) return WingLimitRelation.Above;
        return WingLimitRelation.About;
    }

    private static double Display(WingLimitKind kind, string number, string unit)
    {
        string u = unit.Trim().ToLowerInvariant();
        double value = Parse(number);
        // Rounded, because 0.07 m² times 10,000 is a little over 700.
        return Math.Round(kind switch
        {
            WingLimitKind.AspectRatio or WingLimitKind.TipChordRatio => value,
            WingLimitKind.Area => u.StartsWith('m') ? value * 10_000 : value,
            _ => u switch { "m" => value * 1000, "cm" => value * 10, _ => value }
        }, 9);
    }

    private static bool Negated(string clause, Match round) =>
        Regex.IsMatch(clause[..(round.Index + round.Length)], @"\b(?:not|no|never|without)\s+(?:be\s+|a\s+)?(?:rounded|round|rounding)\b\s*(?:tips?)?$", Options);

    private static WingRoundingRequest ReadRounding(Match clause, string quote, WingRoundingRequest? earlier, Func<Group, bool> used, Action<Group> use)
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
            .Select(LeastRadius).ToArray();
        // One radius holds for every edge. Two radii belong to two edges in the order of the text. Anything else has no one reading.
        if (radii.Length > 1 && (radii.Length != edges.Length || edges.DistinctBy(e => e.IsLeading).Count() != edges.Length))
            throw UnreadableLine(quote);
        for (int i = 0; i < radii.Length; i++)
        {
            double value = radii[i].Mm;
            use(radii[i].Number);
            bool Holds(bool isLeading) => radii.Length == 1 ? edges.Length == 0 || edges.Any(e => e.IsLeading == isLeading) : edges[i].IsLeading == isLeading;
            if (Holds(true)) leadingMin = value;
            if (Holds(false)) trailingMin = value;
        }
        (Group Number, double Mm) LeastRadius(Match m)
        {
            Group high = m.Groups["hi"], low = m.Groups["lo"];
            // "4 mm and 1 mm radius": the first one belongs to an edge that nobody can tell.
            if (m.Groups["name"].Success && OtherRadius.Match(clause.Value[..m.Index]) is { Success: true } other && !used(other.Groups["n"])) throw UnreadableLine(quote);
            double highMm = Display(WingLimitKind.TipChord, high.Value, m.Groups["hiu"].Value);
            if (!low.Success || used(low)) return (high, highMm);
            double lowMm = Display(WingLimitKind.TipChord, low.Value, (m.Groups["lou"].Success ? m.Groups["lou"] : m.Groups["hiu"]).Value);
            return lowMm <= highMm ? (low, lowMm) : (high, highMm);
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
