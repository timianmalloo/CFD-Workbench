using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;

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

/// <summary>The least and the greatest plausible value of one quantity in its display unit, and where the two come from.</summary>
public sealed record WingValueRange(WingLimitKind? Limit, string Name, string Unit, double Min, double Max, string Source);

/// <summary>What became of one number of the text.</summary>
public enum WingNumberUse { NotChecked, Speed, Limit, Rounding, LoadOrWater }

public sealed record WingRequestNumber(int Index, string Text, WingNumberUse Use, WingLimitKind? Limit = null);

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

    // assume: corner radii of 0.1 to 100 mm. The product admits one from 0.01 mm (TipCornerMath). Confirmed and wrong as for the tip chord.
    private static readonly WingValueRange RadiusRange = new(null, "A tip radius", "mm", 0.1, 100, "assumed");
    // A stated 1 kn is measured as typed: no wing carries its load there, so it can only block.
    private static readonly WingValueRange SpeedRange = new(null, "A speed", "kn", 1, 60, "StudioBriefExtractor, the top speed that a brief admits");
    private static readonly WingValueRange MassRange = new(null, "A mass", "kg", 0.5, 200, "StudioBriefExtractor, the mass of a rider or of the gear");
    private static readonly WingValueRange TemperatureRange = new(null, "A water temperature", "°C", OperatingPoints.TableMinTemperatureC, OperatingPoints.TableMaxTemperatureC, "IttcWater.csv");
    private static readonly WingValueRange DepthRange = new(null, "A depth", "m", 0.05, 3, "StudioBriefExtractor, the depth that a brief admits");
    private static readonly WingValueRange ThicknessRange = new(null, "A thickness", "%", 4, 24, "StudioBriefExtractor, the root thickness that a brief admits");

    /// <summary>
    /// What a value of a request can be. A value outside is a slip in the unit or in the comma, and is refused with its line. The
    /// ranges are less than a factor of ten wide where real foils allow it, so that a slip of ten is found there too.
    /// </summary>
    public static IReadOnlyList<WingValueRange> Ranges { get; } =
    [
        new(WingLimitKind.Span, "A span", "mm", FoilReqValidator.MinWingSpanMeters * 1000, FoilReqValidator.MaxWingSpanMeters * 1000, "FoilReqValidator, the wing span of a brief"),
        new(WingLimitKind.AspectRatio, "An aspect ratio", "", 3, 22, "StudioBriefExtractor, the aspect ratio that a brief admits"),
        new(WingLimitKind.Area, "An area", "cm²", 250, 3500, "StudioBriefExtractor, the area that a brief admits"),
        new(WingLimitKind.RootChord, "A root chord", "mm", 40, 400, "docs/knowledge/modern-wingfoil-benchmarks/front-wing-measurements.csv: 86 to 250 mm in its statistics, made wider"),
        // assume: tip chords of 5 to 150 mm. Confirmed by measured tips. If wrong, a real request is refused with its line.
        new(WingLimitKind.TipChord, "A tip chord", "mm", 5, 150, "assumed"),
        // The range of a tip chord is the one in mm. This row is what is left of it when no root chord is stated.
        new(WingLimitKind.TipChordRatio, "A tip chord", "% of the root chord", 100 * 5.0 / 400, RecipeSeeder.MaxTaper * 100, "the two rows above, and RecipeSeeder.MaxTaper"),
        RadiusRange, SpeedRange, MassRange, TemperatureRange, DepthRange, ThicknessRange
    ];
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // A number starts after no letter and no single point. Two points before it are the sign of a range.
    private const string NumberStart = @"(?<!\w|(?<!\.)\.)";
    private const string Digits = NumberStart + @"(?:\d+(?:\.\d+)?|\.\d+)(?!\.?\d)";
    private const string Number = "(" + Digits + ")";
    private const string SpeedUnit = @"(?:knots?|kts?|kn)\b";
    private const string Not = @"(?:(?:must|should|may|can|do|does|shall|will)\s+not|no|not|nor|never|cannot|(?:ca|must|should|do|does|wo|sha)n['’]t|without)";
    private const string Than = @"(?:less|smaller|shorter|narrower|lower|fewer|more|greater|larger|bigger|longer|wider|higher)\s+than(?:\s+or\s+equal\s+to)?";
    private const string Compare = $@"\b(?:{Not}\s+(?:be\s+|go\s+|get\s+)?(?:{Than}|under|below|above|over|exceed(?:ing)?)|{Than}|at\s+(?:the\s+)?most|at\s+(?:the\s+)?least|" +
        @"up\s+to|down\s+to|exceed(?:s|ing)?|under|below|above|over|max(?:imum)?|min(?:imum)?|around|about|approximately|roughly)\b|<=|>=|≤|≥|<|>|~";
    // Words that say a limit. One of them that no value has used refuses the line.
    private const string UpperWord = @"\b(?:limit(?:ed|s)?|cap(?:ped)?|within|upper|tops)\b";
    private const string LimitWord = @"\b(?:max(?:imum)?|min(?:imum)?|at\s+(?:the\s+)?(?:most|least)|or\s+(?:less|fewer|smaller|lower|more|greater|larger|bigger|higher)|lower)\b|" + UpperWord;
    private const string To = @"\s*(?:(?:to|through)\b|-|–|—|\.\.)\s*";
    private const string RangeJoint = "(?<joint>" + To + @"|\s*and\b\s*)";
    /// <summary>"but no more than": joins two values that each have a comparison of their own.</summary>
    private const string PairJoint = @"\s*,?\s*(?:(?:and|but|to)\s+)?(?:(?:must|stay|keep|be|is)\s+)*";
    private const string Before = @"(?:(?:of|is)\s+|[:=]\s*)?";
    /// <summary>What may follow an end of a range that has no unit. Any other word can be a unit or a thing that is counted.</summary>
    private const string Closes = @"(?=\s*(?:$|[,:)]|\.(?!\d)|(?:and|but|with|for|at|in)\b))";
    private const string LengthUnit = @"\s*(?:mm|cm|m)\b";
    private const string Adjectives = @"\s*(?:(?<post>max(?:imum)?|min(?:imum)?)\s+)?" + Kinds + "$";
    private const string Kinds = @"(?:(?:wing|total|surface|projected|overall|allowed|allowable|permitted)\s*)*";
    /// <summary>Stands in the text for a digit that a speed has used, so that no limit reads it again.</summary>
    private const char Taken = '\u0001';

    private static readonly Regex Clause = new(@"[^\r\n;]+", Options);
    private static readonly Regex Quantity = new(@"\b(?:(?<other>(?:mid|semi|half)[\s-]*span|(?:stabili[sz]er|tail|rear(?:\s+wing)?|mast)\s+(?:span|area|aspect\s+ratio|AR|root\s+chord|tip\s+chord))|(?<span>span)|(?<ar>aspect\s+ratio|AR)|(?<area>area)|(?<tip>tip\s+chord)|(?<root>root\s+chord)|(?<radius>radius)|" +
        // Names that end the words of the name before them. "Of root" is the base of a ratio, and "tip to tip" is a span.
        @"(?<other>depth|deep|thickness|mast|fuselage|stabili[sz]er|board|waves?|swell|volume|(?<!of\s+(?:the\s+)?)root|(?<!to\s+)tip(?!\s+(?:to|radius|corner)\b)))\b", Options);
    // Every member of a list, in one match: the unit may stand after each of them and must stand after the last.
    private static readonly Regex SpeedList = new($@"(?<n>{NumberStart}(?:\d+(?:\.\d+)?|\.\d+))\+?(?:\s*(?:{SpeedUnit})?\+?\s*(?:,\s*(?:and\b|or\b|to\b|then\b)?|/|&|\band\b|\bor\b|\bto\b|\bthen\b|\bthrough\b|-|–|—|\.\.)\s*(?<n>(?:\d+(?:\.\d+)?|\.\d+))\+?)*\s*{SpeedUnit}", Options);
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
    private static readonly Regex SpeedWord = new(@"\b(?<wind>wind|gusts?|cavitation)\b(?:\s+(?:speeds?|velocity)\b)?|\b(?:foil(?:ing)?|speeds?|velocity|cruise|take-?off|top|stall|glide)\b", Options);
    private static readonly Regex ListBreak = new($@"{SpeedUnit}\+?\s*,", Options | RegexOptions.RightToLeft);
    private static readonly Regex Rounded = new(@"\btips?\b[^.\r\n;]{0,40}?\bround(?:ed|ing)?\b|\bround(?:ed)?\b[^.\r\n;]{0,16}?\btips?\b", Options);
    private static readonly Regex EdgeName = new(@"\b(?<edge>leading|trailing)\b(?:\s+edge\b)?", Options);
    private const string RadiusSize = $@"(?:(?:between\s+(?<lo>{Digits})(?<lou>{LengthUnit})?\s*and\s*|(?<lo>{Digits})(?<lou>{LengthUnit})?{To}))?(?<hi>{Digits})(?<hiu>{LengthUnit})";
    private static readonly Regex Radius = new($@"(?:(?<lead>{Compare})\s*(?:(?:corner|tip|edge|allowed|allowable|permitted)\s+)*)?\bradius\b(?:(?<cmp>\s+(?:{Compare}))|[^\d.,;]){{0,20}}?\s*{RadiusSize}|(?:(?<cmp>{Compare})\s*)?{Before}{RadiusSize}\s+(?:corner\s+|tip\s+)?(?<name>radius)\b", Options);
    private static readonly Regex OtherRadius = new($@"(?<n>{Digits})(?:{LengthUnit})?\s*(?:and\b|or\b|/)\s*(?:an?\s+)?$", Options);
    private static readonly Regex Condition = new($@"{Number}\s*(?:kg\b(?!\s*/)|°|degrees?\b|celsius\b)", Options);
    private static readonly Regex Celsius = new(@"\G[\d.]+\s*(?:(?:°|degrees?)\s*c(?:elsius)?|celsius)\b", Options);
    private static readonly Regex Depth = new($@"\bdepth\b{Filler}(?<n>{Digits})(?<unit>{LengthUnit})|(?<n>{Digits})(?<unit>{LengthUnit})\s+(?:deep|depth)\b", Options);
    private static readonly Regex Thickness = new($@"\b(?:thickness|t\s*/\s*c)\b{Filler}(?<n>{Digits})\s*%", Options);
    // The 2 of "cm2" is part of its unit. Everything else with a digit is a number of the request.
    private static readonly Regex AnyNumber = new(@"(?<!\d|(?<!\.)\.)(?!(?<=\d\s*(?:[cm]?m)\s*\^?)[23]\b)(?:\d+(?:\.\d+)*|\.\d+)", Options);
    // "0,95" and "1,000" can each mean two things. A list of short numbers with a comma between them is read as a list.
    private static readonly Regex DigitComma = new(@"[\d.]*\d,\d[\d.,]*", Options);
    // A comma that starts a number: ",700 m". Behind a letter it ends the words, and behind another comma it is a slip.
    private static readonly Regex LeadingComma = new(@"(?<![\w)%²³°½])(?:,\s*)?(?<comma>,)\.?\d+(?:[.,]\d+)*", Options);
    // The rest of a number whose first part stands apart: "1 200 cm2", "1'050 mm", "1/2 m", "1½ m".
    private static readonly Regex CutNumber = new($@"(?<![\w.,])\d{{1,3}}(?:[ '’\u00A0\u2009\u202F]\d{{3}})+\s*{CommaUnit}|\d\s*/\s*\d+\s*(?:mm|cm|m)\b|[\u00BC-\u00BE\u2150-\u215E]", Options);
    private static readonly Regex TightList = new(@"^\d{1,2}(?:\.\d+)?(?:,\d{1,2}(?:\.\d+)?){2,}$", Options);
    private static readonly Regex Thousands = new(@"^[1-9]\d{0,2}(?:,\d{3})+(?:\.\d+)?$", Options);
    private static readonly Regex PointThousands = new(@"(?<![\d.,])[1-9]\d{0,2}(?:\.\d{3})+(?![\d.])", Options);
    private const string CommaUnit = @"(?<unit>mm\b|cm\s*(?:2\b|²|\^2)|cm\b|m\s*(?:2\b|²|\^2)|m\b(?!\s*/)|°\s*C\b|degrees?\s*C(?:elsius)?\b|celsius\b|kg\b|" + SpeedUnit + ")";
    private const string CommaJoint = @"(?:(?:(?:to|through|and|or|but)\b|-|–|—|\.\.|,|/)\s*)+";
    private static readonly Regex UnitAfter = new($@"\G\s*(?:{CommaJoint}(?:(?:{Compare})\s*)?[\d.,]*\d\s*)*{CommaUnit}", Options);
    private static readonly Regex UnitBefore = new($@"\d\s*{CommaUnit}\s*{CommaJoint}(?:(?:{Compare})\s*)?$", Options);
    // "Max. 950 mm". Behind a value the point ends the sentence.
    private static readonly Regex Shortened = new(@"(?<!(?:mm|cm|m|%|²|\d)\s*)\b(?:max|min)(?<point>\.)", Options);
    private static readonly Regex NumberEnds = new(@"\d\s+$", Options);
    private static readonly Regex WholeNumberNext = new(@"\G\s*(?:(?:and|or)\b|,|/|&)\s*\d+(?:\.\d+)?(?![\d,])", Options);
    private static readonly Regex After = new(@"^\s*(?<sep>[,(])?\s*(?<post>max(?:imum)?|min(?:imum)?|at\s+most|at\s+least|or\s+(?:less|fewer|smaller|shorter|lower|under|below|more|greater|larger|bigger|longer|higher|over|above)|(?:no|not)\s+(?:more|greater|larger|bigger|longer|higher|less|smaller|shorter|lower)(?!\s+than))\b(?<close>\s*\))?", Options);
    private static readonly Regex OfRoot = new(@"^\s*(?:of\s+)?(?:the\s+)?(?:root|max(?:imum)?(?=\s+chord))(?:\s+chord)?\b", Options);
    private static readonly Regex Closed = new(@"^\s*(?:$|[,:)]|\.(?!\d)|and\b)", Options);
    private static readonly Regex OnlyFiller = new($"^{Filler}$", Options);
    private static readonly Regex NoUnitName = new(@"\b(?:AR|ratio)\b[^\d\r\n]{0,20}$", Options);

    public static WingRequest Read(string approvedText)
    {
        ArgumentNullException.ThrowIfNull(approvedText);
        string settled = Settle(approvedText);
        var numbers = AnyNumber.Matches(settled).ToDictionary(n => n.Index, n => n.Value);
        var uses = new Dictionary<int, WingNumberUse>();
        var kinds = new Dictionary<int, WingLimitKind>();
        void Use(Group number, int offset, WingNumberUse use)
        {
            int at = number.Index + offset;
            // A part of a number, or a number that already has a use, would change what the person wrote.
            if (!numbers.TryGetValue(at, out string? whole) || whole != number.Value || !uses.TryAdd(at, use)) throw Unreadable(approvedText, at);
        }
        foreach (Match condition in Condition.Matches(settled))
        {
            if (condition.Value.EndsWith("kg", StringComparison.OrdinalIgnoreCase)) Within(MassRange, Parse(condition.Groups[1].Value), LineAt(approvedText, condition.Index));
            else if (Celsius.IsMatch(settled, condition.Index)) Within(TemperatureRange, Parse(condition.Groups[1].Value), LineAt(approvedText, condition.Index));
            Use(condition.Groups[1], 0, WingNumberUse.LoadOrWater);
        }
        // The brief reads these two, and drops a value outside its bounds without a word.
        foreach (Match depth in Depth.Matches(settled))
            Within(DepthRange, Display(WingLimitKind.Span, depth.Groups["n"].Value, depth.Groups["unit"].Value) / 1000, LineAt(approvedText, depth.Index));
        foreach (Match thickness in Thickness.Matches(settled)) Within(ThicknessRange, Parse(thickness.Groups["n"].Value), LineAt(approvedText, thickness.Index));

        var speeds = ReadSpeeds(settled, approvedText, g => Use(g, 0, WingNumberUse.Speed));
        char[] rest = settled.ToCharArray();
        foreach (var (at, _) in uses.Where(u => u.Value == WingNumberUse.Speed)) Array.Fill(rest, Taken, at, numbers[at].Length);
        string text = new(rest);
        var limits = new List<WingLimit>();
        WingRoundingRequest? rounding = null;
        foreach (Match clause in Clause.Matches(text))
        {
            string quote = approvedText.Substring(clause.Index, clause.Length).Trim(' ', '-', '\t');
            ReadLimits(clause, quote, limits, (g, offset, kind) =>
            {
                Use(g, offset, WingNumberUse.Limit);
                kinds[g.Index + offset] = kind;
            });
            if (Rounded.Match(clause.Value) is { Success: true } round && !Negated(clause.Value, round))
                rounding = ReadRounding(clause, quote, rounding, g => uses.ContainsKey(g.Index + clause.Index), g => Use(g, clause.Index, WingNumberUse.Rounding));
        }

        CheckTipRatio(limits);
        var all = numbers.OrderBy(n => n.Key).Select(n => new WingRequestNumber(n.Key, approvedText.Substring(n.Key, n.Value.Length), uses.GetValueOrDefault(n.Key),
            kinds.TryGetValue(n.Key, out var limit) ? limit : null)).ToArray();
        return new(speeds, limits, rounding, all, all.Where(n => n.Use == WingNumberUse.NotChecked).Select(n => LineAt(approvedText, n.Index)).Distinct().ToArray());
    }

    private static string LineAt(string text, int index) =>
        Clause.Matches(text).First(c => index >= c.Index && index < c.Index + c.Length).Value.Trim(' ', '-', '\t');

    private static ContractError Unreadable(string text, int index) => new(UnreadableCode, $"Workbench cannot read this line: \"{LineAt(text, index)}\"");

    /// <summary>Refuses a value that no foil has. This is the net under every rule above that reads a unit, a comma or a point.</summary>
    private static void Within(WingValueRange range, double value, string quote)
    {
        if (value >= range.Min && value <= range.Max) return;
        string unit = range.Unit.Length == 0 ? "" : range.Unit.StartsWith('%') ? range.Unit : " " + range.Unit;
        throw new ContractError(UnreadableCode, UnreadableLine(quote).Reason + string.Create(CultureInfo.InvariantCulture,
            $". {range.Name} of {value:0.######}{unit} is outside {range.Min:0.######} to {range.Max:0.######}{unit}: check the unit."));
    }

    private static ContractError UnreadableLine(string quote) => new(UnreadableCode, $"Workbench cannot read this line: \"{quote}\"");

    /// <summary>
    /// The text with a point for each decimal comma and with no thousands mark, in the same length, so that every position is one
    /// of the approved text too. A comma that its number and its unit do not settle is refused, and so is a text in which a
    /// comma has two meanings.
    /// </summary>
    public static string Settle(string approvedText)
    {
        char[] text = approvedText.ToCharArray();
        if (CutNumber.Match(approvedText) is { Success: true } cut) throw Unreadable(approvedText, cut.Index);
        var leading = LeadingComma.Matches(approvedText);
        foreach (Match m in leading)
            if (m.Value.IndexOf(',', 1) >= 0 || NumberEnds.IsMatch(approvedText[..m.Index])) throw Unreadable(approvedText, m.Index);
        var commas = DigitComma.Matches(approvedText).Select(m => (m.Index, Value: m.Value.TrimEnd(',', '.'))).Where(c => !TightList.IsMatch(c.Value))
            .Concat(leading.Select(m => (m.Index, m.Value))).OrderBy(c => c.Index)
            .Select(c => (c.Index, c.Value, Unit: CommaUnitOf(approvedText, c.Index, c.Index + c.Value.Length))).ToArray();
        static bool IsShort(string value) => Regex.IsMatch(value, @"^\d+,\d{1,2}$");
        // Two numbers "1,5 mm" are as good a reading as one, so a short part after the comma settles it only before m, m² and °C,
        // and one digit before kn and kg.
        static bool Settles(string value, string unit) => value[0] == ',' ? unit is not "" : unit is "kn" or "kg" ? Regex.IsMatch(value, @"^\d+,\d$") : unit.StartsWith('°') || unit.StartsWith("deg", StringComparison.Ordinal) || unit is "celsius" ? Regex.IsMatch(value, @"^\d+,\d+$") :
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
        foreach (Match m in Shortened.Matches(approvedText)) text[m.Groups["point"].Index] = ' ';
        return new(text);
    }

    /// <summary>
    /// The comparison that follows a value ("1.05 m max", "or less"), or nothing. Behind a comma a word before another number or
    /// name belongs to that one. With no comma it can belong to both, and the line is refused.
    /// </summary>
    private static string ComparisonAfter(string text, bool endsAtName, string quote, out int length)
    {
        length = 0;
        var after = After.Match(text);
        if (!after.Success) return "";
        string word = after.Groups["post"].Value, rest = text[after.Length..];
        bool other = Regex.IsMatch(rest, @"^\s*(?:of\s+)?\.?\d", Options) || endsAtName && Regex.IsMatch(rest, "^" + Adjectives, Options);
        if (other && !after.Groups["close"].Success && !word.StartsWith("or", StringComparison.OrdinalIgnoreCase))
            return after.Groups["sep"].Value == "," ? "" : throw UnreadableLine(quote);
        length = after.Length;
        return word;
    }

    /// <summary>One relation from the word before a value and the word after it. "Max 950 mm or more" is refused.</summary>
    private static WingLimitRelation Combined(WingLimitRelation before, string word, string quote)
    {
        if (word.Length == 0) return before;
        var after = Regex.IsMatch(word, @"^(?:max|at\s+most|or\s+(?:less|fewer|smaller|shorter|lower|under|below)|(?:no|not)\s+(?:more|greater|larger|bigger|longer|higher))", Options) ? WingLimitRelation.AtMost : WingLimitRelation.AtLeast;
        if (before == WingLimitRelation.About) return after;
        bool upper = before is WingLimitRelation.Below or WingLimitRelation.AtMost;
        return upper == (after == WingLimitRelation.AtMost) ? before : throw UnreadableLine(quote);
    }

    /// <summary>The unit of the number at this place: its own, or that of the range or list that it stands in. Empty when there is none.</summary>
    private static string CommaUnitOf(string text, int start, int end)
    {
        int line = text.LastIndexOfAny(['\r', '\n'], Math.Max(0, start - 1)) + 1;
        string before = text[Math.Min(line, start)..start];
        if (NoUnitName.IsMatch(before)) return "";
        var unit = UnitAfter.Match(text, end);
        if (!unit.Success) unit = UnitBefore.Match(before);
        string name = Regex.Replace(unit.Groups["unit"].Value.ToLowerInvariant(), @"[\s^]", "").Replace('²', '2');
        if (name is not "kg" && !name.StartsWith('k')) return name;
        // "Speeds 8,9 and 10 kn" is a list too.
        return WholeNumberNext.IsMatch(text, end) ? "" : name is "kg" ? name : "kn";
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
            // A wind or a cavitation limit is no foil speed. It stays in the list of what is not checked.
            if (word is { } w && w.Groups["wind"].Success) continue;
            // "10 to 20 kn, 25 kn of wind": the word behind the list names what stands after its last comma.
            int foreign = !Regex.IsMatch(after, @"^\s*(?:of\s+)?(?:true\s+)?(?:wind|cavitation)\b", Options) ? int.MaxValue
                : ListBreak.Match(token.Value) is { Success: true } comma ? token.Index + comma.Index : token.Index;
            foreach (Capture member in token.Groups["n"].Captures)
            {
                if (member.Index >= foreign) continue;
                double value = Parse(member.Value);
                Within(SpeedRange, value, LineAt(approvedText, member.Index));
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

    private static void ReadLimits(Match clause, string quote, List<WingLimit> limits, Action<Group, int, WingLimitKind> use)
    {
        var names = Quantity.Matches(clause.Value);
        for (int i = 0; i < names.Count; i++)
        {
            Match name = names[i];
            if (name.Groups["radius"].Success || name.Groups["other"].Success) continue;
            var kind = KindOf(name);
            int nameAt = i;
            int from = name.Index + name.Length;
            var own = BeforeName(clause.Value, names, i, quote);
            // The value that the next name has before it is not one of this name.
            var next = i + 1 < names.Count ? BeforeName(clause.Value, names, i + 1, quote) : null;
            int to = next is { Claimed: true } ? next.Start : i + 1 < names.Count ? names[i + 1].Index : clause.Length;
            // "AR 9 and 10 to 20 kn": the list of speeds has taken the number that belongs to this name.
            if (LabelledSpeed.IsMatch(clause.Value[from..to])) throw UnreadableLine(quote);
            // "less than 20% of root chord": the root named there is the base of the ratio, not another limit.
            bool ratio = kind == WingLimitKind.TipChord && (Regex.IsMatch(clause.Value[from..], $@"^[^\d]{{0,40}}{Number}\s*%", Options) ||
                TwoEnds(clause.Value[from..to], @"\s*%", atStart: true).Success);
            if (ratio)
            {
                kind = WingLimitKind.TipChordRatio;
                if (i + 1 < names.Count && names[i + 1].Groups["root"].Success && Regex.IsMatch(clause.Value[from..to], $@"%\s*(?:(?:max(?:imum)?|min(?:imum)?|at\s+most|at\s+least|or\s+(?:less|more))\s+)?(?:of\s+)?(?:the\s+)?$", Options))
                {
                    // The comparison can stand behind that root.
                    i++;
                    to = i + 1 < names.Count ? names[i + 1].Index : clause.Length;
                }
            }
            string lead = Regex.Match(clause.Value[..name.Index], $@"(?:(?:{Compare})\s*{Kinds})$", Options).Value;
            var found = own is { Claimed: true } && !ratio ? [] : Bounds(clause.Value[from..to], UnitOf(kind), kind, lead, quote, atStart: true, endsAtName: to < clause.Length);
            int origin = clause.Index + from;
            if (own is not null && !ratio)
            {
                // "115 mm root chord 950 mm" has a value on each side.
                if (found.Count > 0 && !own.Adjacent) throw UnreadableLine(quote);
                if (found.Count == 0) (found, origin) = (own.Values, clause.Index + own.Origin);
            }
            if (found.Count > 0)
            {
                int[] at = [.. found.Select(f => f.Number.Index + origin - clause.Index)];
                int last = found.Max(f => f.Number.Index + f.Number.Length + (clause.Value[(f.Number.Index + f.Number.Length + origin - clause.Index)..].StartsWith(f.Unit, StringComparison.Ordinal) ? f.Unit.Length : 0)) + origin - clause.Index;
                if (ratio) last += OfRoot.Match(clause.Value[last..]).Length;
                if (RefuseUnheard(clause.Value, names, nameAt, at.Min(), last, quote))
                    found = [.. found.Select(f => f with { Relation = Combined(f.Relation, found.Count == 1 ? "max" : "", quote) })];
            }
            foreach (var bound in found)
            {
                double value = Display(kind, bound.Number.Value, bound.Unit);
                Within(RangeOf(kind), value, quote);
                limits.Add(new(kind, bound.Relation, value, quote));
                use(bound.Number, origin, kind);
            }
        }
    }

    private static WingValueRange RangeOf(WingLimitKind kind) => Ranges.Single(r => r.Limit == kind);

    /// <summary>A tip chord in % of the root is held against the range in mm, with the stated root chord or with the widest one.</summary>
    private static void CheckTipRatio(IReadOnlyList<WingLimit> limits)
    {
        var roots = limits.Where(l => l.Kind == WingLimitKind.RootChord).ToArray();
        double most = roots.Where(r => r.Relation is not (WingLimitRelation.AtLeast or WingLimitRelation.Above)).Select(r => r.Value).DefaultIfEmpty(RangeOf(WingLimitKind.RootChord).Max).Min();
        double least = roots.Where(r => r.Relation is not (WingLimitRelation.AtMost or WingLimitRelation.Below)).Select(r => r.Value).DefaultIfEmpty(RangeOf(WingLimitKind.RootChord).Min).Max();
        var tip = RangeOf(WingLimitKind.TipChord);
        foreach (var ratio in limits.Where(l => l.Kind == WingLimitKind.TipChordRatio))
        {
            double greatest = Math.Round(ratio.Value * most / 100, 9), smallest = Math.Round(ratio.Value * least / 100, 9);
            if (greatest < tip.Min) Within(tip, greatest, ratio.Quote);
            if (smallest > tip.Max) Within(tip, smallest, ratio.Quote);
        }
    }

    private static readonly Regex LeftEnd = new(@"[,.;:()\d]|\b(?:and|but|with|for|or)\b", Options | RegexOptions.RightToLeft);
    private static readonly Regex RightEnd = new(@"[,.;(\d]|\b(?:and|but|with|for|at(?!\s+(?:the\s+)?(?:most|least)\b))\b", Options);

    /// <summary>
    /// Refuses a line in which a comparison stands beside a value and was not used for it: "span should not be 950 mm", "950 mm
    /// wide max". So a word that the lists above do not hold cannot weaken a limit or turn it round.
    /// </summary>
    /// <returns>True when a word such as "limit" or "cap" makes an upper limit of the value.</returns>
    private static bool RefuseUnheard(string clause, MatchCollection names, int i, int first, int last, string quote)
    {
        int name = names[i].Index, nameEnd = name + names[i].Length, begin = Math.Min(name, first), end = Math.Max(nameEnd, last);
        int from = i > 0 ? names[i - 1].Index + names[i - 1].Length : 0;
        from = Math.Min(begin, from);
        if (LeftEnd.Match(clause[from..begin]) is { Success: true } stop) from += stop.Index + stop.Length;
        string left = clause[from..begin], middle = first > nameEnd ? clause[nameEnd..first] : "";
        left = Regex.Replace(left, $@"(?:{Compare})\s*{(first > nameEnd ? Kinds : Before)}$", "", Options);
        middle = Regex.Replace(middle, $@"(?:{Compare})\s*{Before}$", "", Options);
        string open = Regex.Replace(left + "|" + middle, @"\b(?:around|about|approximately|roughly)\b|~", "", Options);
        string right = clause[end..];
        if (After.Match(right) is { Success: true } after) right = right[after.Length..];
        int next = i + 1 < names.Count && names[i + 1].Index >= end ? names[i + 1].Index - (clause.Length - right.Length) : right.Length;
        right = right[..Math.Clamp(next, 0, right.Length)];
        if (RightEnd.Match(right) is { Success: true } halt) right = right[..halt.Index];
        bool upper = Regex.IsMatch(open + "|" + right, UpperWord, Options);
        open = Regex.Replace(open, UpperWord, "", Options);
        right = Regex.Replace(right, UpperWord, "", Options);
        if (Regex.IsMatch(open, $@"{Compare}|\b{Not}\b|{LimitWord}", Options) || Regex.IsMatch(right, LimitWord, Options)) throw UnreadableLine(quote);
        return upper;
    }

    private static WingLimitKind KindOf(Match name) =>
        name.Groups["span"].Success ? WingLimitKind.Span : name.Groups["ar"].Success ? WingLimitKind.AspectRatio
        : name.Groups["area"].Success ? WingLimitKind.Area : name.Groups["tip"].Success ? WingLimitKind.TipChord : WingLimitKind.RootChord;

    private static string UnitOf(WingLimitKind kind) => kind switch
    {
        WingLimitKind.AspectRatio => @"(?!\s*(?:mm|cm|m|kg|kn|kts?|%|°|degrees?)(?![a-z]))",
        WingLimitKind.Area => @"\s*(?:cm\s*(?:2|²|\^2)|m\s*(?:2|²|\^2))",
        WingLimitKind.TipChordRatio => @"\s*%",
        _ => LengthUnit
    };

    /// <summary>
    /// The value that touches a name from the left ("under 950 mm span"). It is claimed for the name when a comma, a full stop,
    /// "and" or the end follows the name. <paramref name="Adjacent"/>: it touches the name before it as well.
    /// </summary>
    private sealed record ValueBefore(List<(WingLimitRelation Relation, Group Number, string Unit)> Values, int Origin, int Start, bool Claimed, bool Adjacent);

    private static ValueBefore? BeforeName(string clause, MatchCollection names, int i, string quote)
    {
        Match name = names[i];
        bool radius = name.Groups["radius"].Success, other = name.Groups["other"].Success;
        int back = i > 0 ? names[i - 1].Index + names[i - 1].Length : 0;
        if (i > 0 && !names[i - 1].Groups["radius"].Success)
        {
            // "AR 9 to 11 and 950 mm span": the value of the name before ends at its comma or "and".
            string unitBefore = UnitOf(KindOf(names[i - 1]));
            var ends = Regex.Match(clause[back..name.Index], $@"^{Filler}{Digits}(?:(?:{unitBefore})?(?<two>{RangeJoint}|{PairJoint}(?:{Compare})\s*){Digits})?{unitBefore}\s*(?:,|and\b)\s*", Options);
            if (ends.Success && (ends.Groups["two"].Success || !ends.Value.Contains("between", StringComparison.OrdinalIgnoreCase))) back += ends.Length;
        }
        string head = clause[back..name.Index];
        List<(WingLimitRelation Relation, Group Number, string Unit)> values;
        if (radius)
            values = Regex.Match(head, $@"{RadiusSize}\s+(?:corner\s+|tip\s+)?$", Options) is { Success: true } size
                ? [(WingLimitRelation.AtLeast, size.Groups["lo"].Success ? size.Groups["lo"] : size.Groups["hi"], "")] : [];
        else if (other)
            values = Regex.Match(head, $@"(?<n>{Digits})(?:{LengthUnit}|\s*%)\s+$", Options) is { Success: true } value ? [(WingLimitRelation.About, value.Groups["n"], "")] : [];
        else values = Bounds(head, UnitOf(KindOf(name)), KindOf(name), "", quote, atStart: false, endsAtName: true);
        if (values.Count == 0) return null;
        int start = back + values.Min(v => v.Number.Index);
        int previous = i > 0 ? names[i - 1].Index + names[i - 1].Length : -1;
        bool adjacent = previous >= 0 && OnlyFiller.IsMatch(clause[previous..start]);
        int end = name.Index + name.Length, following = i + 1 < names.Count ? names[i + 1].Index : clause.Length;
        if (!adjacent && !radius && !other && values.Count == 1)
        {
            // "950 mm span or less"
            string word = ComparisonAfter(clause[end..following], following < clause.Length, quote, out int length);
            if (length > 0) values = [values[0] with { Relation = Combined(values[0].Relation, word, quote) }];
            end += length;
        }
        bool closed = Closed.IsMatch(clause[end..]);
        if (adjacent && closed && !other) throw UnreadableLine(quote);
        return new(values, back, start, !adjacent && (closed || radius || other), adjacent);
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
        // "Root 115 mm and 950 mm span": before a name an "and" alone joins two things.
        list |= !atStart && !two && !match.Groups["between"].Success && match.Groups["joint"].Value.Trim().Equals("and", StringComparison.OrdinalIgnoreCase);
        // Two upper limits are not the two ends of one quantity.
        list |= one && two && IsUpper(match.Groups["cmp1"].Value) == IsUpper(match.Groups["cmp2"].Value);
        // "Under 900 to 950 mm" is no range, and "0.95 m and 3" names two things.
        return one && !two || !second && !match.Groups["u1"].Success || list ? Match.Empty : match;
    }

    private static List<(WingLimitRelation Relation, Group Number, string Unit)> Bounds(string text, string unit, WingLimitKind kind, string lead, string quote, bool atStart, bool endsAtName)
    {
        var result = new List<(WingLimitRelation, Group, string)>();
        if (TwoEnds(text, unit, atStart) is { Success: true } pair)
        {
            Group n1 = pair.Groups["n1"], n2 = pair.Groups["n2"], u1 = pair.Groups["u1"], u2 = pair.Groups["u2"];
            string first = (u1.Success ? u1 : u2).Value, second = (u2.Success ? u2 : u1).Value;
            // "700 cm2 min 900 cm2 max": the first word belongs to the first value.
            if (pair.Groups["cmp2"].Success && !pair.Groups["cmp1"].Success && lead.Length == 0 && After.Match(text[(pair.Index + pair.Length)..]) is { Success: true } last && last.Groups["sep"].Value != ",")
                throw UnreadableLine(quote);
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
            // A second number with no comparison is another thing: "AR 9, 2 wings". It stands in the list of what is not checked.
            int end = m.Index + m.Length;
            if (kind == WingLimitKind.TipChordRatio) end += OfRoot.Match(text[end..]).Length;
            string post = atStart ? ComparisonAfter(text[end..], endsAtName, quote, out _) : m.Groups["post"].Value;
            if (!m.Groups["cmp"].Success && post.Length == 0 && result.Count > 0) break;
            // "Max span at least 900 mm" says two things.
            if (m.Groups["cmp"].Success && result.Count == 0 && RelationOf(lead) != WingLimitRelation.About && RelationOf(m.Groups["cmp"].Value) != WingLimitRelation.About && IsUpper(lead) != IsUpper(m.Groups["cmp"].Value))
                throw UnreadableLine(quote);
            string word = m.Groups["cmp"].Success ? m.Groups["cmp"].Value : result.Count == 0 ? lead : "";
            result.Add((Combined(RelationOf(word), post, quote), m.Groups["n"], m.Groups["unit"].Value));
            if (result.Count == 2) break;
        }
        return result;
    }

    private static bool IsUpper(string word) => RelationOf(word) is WingLimitRelation.Below or WingLimitRelation.AtMost;

    private static WingLimitRelation RelationOf(string word)
    {
        string w = Regex.Replace(word.Trim().ToLowerInvariant(), @"\s+", " ");
        if (Regex.IsMatch(w, @"^(?:at (?:the )?most|up to|max|≤|<=)")) return WingLimitRelation.AtMost;
        if (Regex.IsMatch(w, @"^(?:at (?:the )?least|down to|min|≥|>=)")) return WingLimitRelation.AtLeast;
        bool not = Regex.IsMatch(w, $"^{Not} "), equal = w.EndsWith("or equal to", StringComparison.Ordinal);
        string core = not ? Regex.Replace(w, $"^{Not} (?:(?:be|go|get) )?", "") : w;
        if (Regex.IsMatch(core, "^(?:less|smaller|shorter|narrower|lower|fewer|under|below|<)")) return not ? WingLimitRelation.AtLeast : equal ? WingLimitRelation.AtMost : WingLimitRelation.Below;
        if (Regex.IsMatch(core, "^(?:more|greater|larger|bigger|longer|wider|higher|above|over|exceed|>)")) return not ? WingLimitRelation.AtMost : equal ? WingLimitRelation.AtLeast : WingLimitRelation.Above;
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
        var stated = Radius.Matches(clause.Value).Select(m => (Match: m, Upper: IsUpperRadius(m))).ToArray();
        var radii = stated.Where(m => !m.Upper).Select(m => LeastRadius(m.Match)).ToArray();
        // A least radius holds for every edge of its line, so it cannot stand beside a greatest one of another edge.
        if (radii.Length > 0 && radii.Length < stated.Length) throw UnreadableLine(quote);
        // One radius holds for every edge. Two radii belong to two edges in the order of the text. Anything else has no one reading.
        if (radii.Length > 1 && (radii.Length != edges.Length || edges.DistinctBy(e => e.IsLeading).Count() != edges.Length))
            throw UnreadableLine(quote);
        for (int i = 0; i < radii.Length; i++)
        {
            double value = radii[i].Mm;
            Within(RadiusRange, value, quote);
            use(radii[i].Number);
            bool Holds(bool isLeading) => radii.Length == 1 ? edges.Length == 0 || edges.Any(e => e.IsLeading == isLeading) : edges[i].IsLeading == isLeading;
            if (Holds(true)) leadingMin = value;
            if (Holds(false)) trailingMin = value;
        }
        bool IsUpperRadius(Match m)
        {
            var before = m.Groups["cmp"].Success ? RelationOf(m.Groups["cmp"].Value) : WingLimitRelation.About;
            if (m.Groups["lead"].Success && RelationOf(m.Groups["lead"].Value) is var lead and not WingLimitRelation.About)
                before = Combined(before, lead is WingLimitRelation.AtMost or WingLimitRelation.Below ? "max" : "min", quote);
            if (After.Match(clause.Value[(m.Index + m.Length)..]) is { Success: true } after) before = Combined(before, after.Groups["post"].Value, quote);
            string words = clause.Value[..m.Index];
            if (LeftEnd.Match(words) is { Success: true } stop) words = words[(stop.Index + stop.Length)..];
            string own = m.Groups["cmp"].Success ? m.Value.Replace(m.Groups["cmp"].Value, "", StringComparison.Ordinal) : m.Value;
            if (m.Groups["lead"].Success) own = own[m.Groups["lead"].Length..];
            if (Regex.IsMatch(Regex.Replace(words + "|" + own, @"\b(?:around|about|approximately|roughly)\b|~", "", Options), $@"{Compare}|\b{Not}\b|{LimitWord}", Options)) throw UnreadableLine(quote);
            return before is WingLimitRelation.AtMost or WingLimitRelation.Below;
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
