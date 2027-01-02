using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>
/// A speed the draft is measured at. <paramref name="Stated"/> is false for one that Workbench added. <paramref name="Relation"/>
/// says that it is an end: "at least 14 kn" is the lower end of the speeds.
/// </summary>
public sealed record WingRequestSpeed(double SpeedKn, bool Stated, string? Quote, WingLimitRelation Relation = WingLimitRelation.About)
{
    /// <summary>It is stated as a limit: "must fly at 8 kn", or under a heading "constraints".</summary>
    public bool Required { get; init; }
}

public enum WingLimitKind { Span, AspectRatio, Area, TipChordRatio, TipChord, RootChord }

/// <summary><see cref="About"/> is shown beside the measured value and never judged.</summary>
public enum WingLimitRelation { Below, AtMost, Above, AtLeast, About }

/// <summary>One stated limit in its display unit: mm, cm², %, or none for an aspect ratio.</summary>
public sealed record WingLimit(WingLimitKind Kind, WingLimitRelation Relation, double Value, string Quote)
{
    /// <summary>It stands under "goals". It is planned for and shown beside the measured value, and it blocks no wing.</summary>
    public bool Wish { get; init; }

    /// <summary>
    /// The rule of an answer: it takes the place only of what it speaks of, so a target replaces the target and a bound the bound on
    /// its own side, and any other limit stands beside it unless the two cannot both hold, because then the answer has moved it.
    /// </summary>
    public bool GivesWayTo(WingLimit answer) => answer.Kind == Kind && (Side == answer.Side || !Allows(answer.Value) || !answer.Allows(Value));

    /// <summary>True for a value inside the bound. A target bounds nothing.</summary>
    public bool Allows(double value) => Relation switch
    {
        WingLimitRelation.Below => value < Value,
        WingLimitRelation.AtMost => value <= Value,
        WingLimitRelation.Above => value > Value,
        WingLimitRelation.AtLeast => value >= Value,
        _ => true
    };

    private int Side => Relation switch { WingLimitRelation.Below or WingLimitRelation.AtMost => 1, WingLimitRelation.Above or WingLimitRelation.AtLeast => -1, _ => 0 };
}

/// <summary>Which outline corners the text asks to round. A stated radius is the least one that meets the request, for its own edge.</summary>
public sealed record WingRoundingRequest(bool Leading, bool Trailing, double? LeadingMinMm, double? TrailingMinMm, string Quote);

/// <summary>The least and the greatest plausible value of one quantity in its display unit, and where the two come from.</summary>
public sealed record WingValueRange(WingLimitKind? Limit, string Name, string Unit, double Min, double Max, string Source);

/// <summary>What became of one number. <see cref="Document"/>: kept in the brief document, and not used to measure a wing.</summary>
public enum WingNumberUse { NotChecked, Speed, Limit, Rounding, LoadOrWater, Document }

/// <summary>A value that the brief document holds beside the limits and the speeds.</summary>
public enum WingBriefField { RiderMass, KitMass, Depth, RootThickness, Cavitation, TakeoffSpeed, TopSpeed, CruiseSpeed, DropSpeed, WaterTemperature }

public sealed record WingBriefValue(WingBriefField Field, WingLimitRelation Relation, double Value, string Quote);

/// <summary><see cref="TurnedAway"/>: a word that Workbench knows, such as "avoid" or "not", takes the value out. <see cref="OtherValue"/>: the person takes it back, or gives another one for it.</summary>
public enum WingUnusedCause { UnknownWord, TurnedAway, Wind, NoQuantity, NoUnit, TwoValues, Replaced, Conflict, Notation, OutOfRange, SameValue, Tolerance, UpperRadius, RangeEnd, OtherThing, OtherValue }

/// <summary>Why a number was not used. <paramref name="Word"/> is the word that Workbench does not know there, or the thing that owns the value.</summary>
public sealed record WingUnused(WingUnusedCause Cause, string? Word = null);

public sealed record WingRequestNumber(int Index, string Text, WingNumberUse Use, WingLimitKind? Limit = null, WingUnused? Unused = null);

/// <summary>One stated value, or one range or list, with the words around it as typed. Every number of the text is in exactly one.</summary>
public sealed record WingRequestReading(string Words, WingNumberUse Use, WingLimitKind? Limit, WingLimitRelation Relation, IReadOnlyList<double> Values,
    WingUnused? Unused, string UnitClass)
{
    /// <summary>The unit is not the person's own: it was the only one that gives a possible size.</summary>
    public bool UnitFilled { get; init; }
    /// <summary>A slip of the keys that has one reading: "aera" and what it was read as.</summary>
    public (string Typed, string Read)? Slip { get; init; }
    /// <summary>The value stands in words before the last ones that the person added.</summary>
    public bool Earlier { get; init; }
    /// <summary>The value stands under "goals", so it is no limit.</summary>
    public bool Wish { get; init; }
}

/// <summary>The two ends of the speeds, stated as a range.</summary>
public sealed record WingSpeedRange(double LowKn, double HighKn);

/// <summary>What the approved text says that Workbench can measure. <paramref name="Numbers"/> holds every number of the text.</summary>
public sealed record WingRequest(IReadOnlyList<WingRequestSpeed> Speeds, IReadOnlyList<WingLimit> Limits,
    WingRoundingRequest? Rounding, IReadOnlyList<WingRequestNumber> Numbers, IReadOnlyList<string> NotChecked)
{
    public IReadOnlyList<WingBriefValue> Brief { get; init; } = [];
    public IReadOnlyList<WingRequestReading> Readings { get; init; } = [];
    /// <summary>The lines and sentences without a number, as typed. Workbench measures none of them, and a council reads them.</summary>
    public IReadOnlyList<string> Wishes { get; init; } = [];
    /// <summary>What the person quotes. It is no wish and no command: its numbers are named, and a council does not get it.</summary>
    public IReadOnlyList<string> Quoted { get; init; } = [];
    /// <summary>A quotation mark is never closed, so the rest of its line is left out.</summary>
    public bool QuoteOpen { get; init; }
    /// <summary>"10 to 20 kn", or "at least 12, at most 18 kn". Null for single speeds ("10 and 20 kn"), and when two ranges are stated.</summary>
    public WingSpeedRange? SpeedRange { get; init; }
    /// <summary>The stated cruise: "cruise 14 to 16 kn", or "cruise 15 kn" with equal ends. Null when none is stated, or two.</summary>
    public WingSpeedRange? CruiseRange { get; init; }
}

/// <summary>
/// The one reader of the numbers of a request (design-council-native-design, round r4, "One rule that fails safe"). A value is used
/// only when its whole clause is understood: the value, its unit, its quantity, and every word around it from a closed list. Else it
/// is not used, and it is named with its cause. Nothing is guessed, and nothing reads the text a second time.
/// </summary>
public static class WingRequestReader
{
    public const string Version = "wing-request/4";
    public const string UnreadableCode = "WING-REQUEST-UNREADABLE";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>The heading before words that a person adds to a standing brief. The Studio writes it (StudioWorkspaceView.WithOtherGoal).</summary>
    public const string LaterHeading = "Additional designer goal/criterion override:";
    private static readonly Regex LaterPart = new(@"^(?:" + Regex.Escape(LaterHeading) + @"|Clarification \([^)\r\n]*\):)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    /// <summary>Where the last words begin that the person added behind a heading of Workbench, or -1.</summary>
    public static int LastPartAt(string text) => LaterPart.Matches(text).LastOrDefault()?.Index ?? -1;
    private static readonly Regex NamedSpeed = new(@"\b(?:cruis(?:e|ing)|take-?off|take\s+off|stall|top|drops?)\b", Options);
    private static readonly Regex SpeedLead = new($@"{NamedSpeed}(?:(?:-|\s+)end|\s+(?:speeds?|velocity|of|at|is|around|about|approx(?:imately)?|roughly)|\s*(?:~|[:=]|[{Below}-{AtLeastNot}]+))*\s*$", Options);
    private static readonly Regex Cruise = new(@"\bcruis(?:e|ing)\b", Options);
    private static readonly Regex Weight = P("weight");
    private static readonly Regex Me = P(@"i['’]?m|i\s+am|me");
    /// <summary>Words that make a speed one of the foil. "Speed" alone can be that of anything.</summary>
    private static readonly Regex FoilSpeed = P(@"foil(?:ing)?|cruis(?:e|es|ing)|glid(?:e|es|ing)|take-?off|take\s+off|takes\s+off|stall|top-?end|top|fly|flies|flying|ride|rides|riding|drops?");
    private static readonly Regex Arrow = new(@"[-–—=]+>|[→⇒➔]", Options);
    // A line that is a heading, or in one line the word before " - ". The last one before a value governs it.
    private static readonly Regex Heading = new(@"(?:^|[\r\n.;]|(?<=\s))[^\S\r\n]*(?<name>(?<wish>goals?|wish(?:es)?|nice\s+to\s+haves?|preferences?)|constraints?|limits?|requirements?|characteristics?|specs?|specifications?)[^\S\r\n]*(?::|[^\S\r\n]*(?=[\r\n]|$)|\s+(?=[-–—•*]\s))", Options);
    private static readonly Regex Bullet = new(@"(?<=\s|^)[-–—•*](?=\s)", Options);
    private static readonly Regex Later = new(Regex.Escape(LaterHeading) + "|^Clarification ", Options);
    private static readonly Regex WishWord = P(@"round(?:ed)?|small(?:er)?|large(?:r)?|big(?:ger)?|narrow|slim|tapered|straight|stable|smooth|comfortable|fast(?:er)?|quick|slow|easy|early|advanced|intermediate|beginner|expert|surf(?:ing)?|waves?|carv(?:e|es|ing)|pump(?:ing)?|free-?ride|down-?wind|rac(?:e|ing)|jump(?:s|ing)?|glide|turns?|control|efficien(?:t|cy)|compact|gull");
    private static readonly Regex MustWord = P(@"must|has\s+to|have\s+to|needs?\s+to|required?|requires|shall");
    private static readonly Regex LimitHeading = P("constraints?|limits?|requirements?");
    private static readonly Regex PlusMinus = new(@"(?:\+\s*/?\s*[-–−]|±)\s*$", Options);
    /// <summary>Words by which a person corrects what stands before them in the same text.</summary>
    private static readonly Regex Correction = new(@"\b(?:(?:oh|ah|no)\b[,\s]+)?(?:sorry|correction|scratch\s+that|on\s+second\s+thought|i\s+mean(?:t)?|make\s+(?:that|it)|(?:no\b[,\s]+)?wait|actually)\b[,:]?|(?<=[,.;–—-]\s*)\bno,(?=\s)", Options);
    /// <summary>Words by which a person says that something written before is not right.</summary>
    private static readonly Regex TakeBack = new(@"\b(?:mis-?typed?|mis-?spoke|mis-?wrote|mistakes?|mistaken|typos?|wrong(?:ly)?|errors?|incorrect(?:ly)?|(?:i|we)\s+meant|meant\s+to|should\s+have\s+(?:been|said|read)|instead|forget\s+(?:that|it|the)|not\s+(?:right|correct))\b", Options);
    private static readonly Regex Adding = new(@"\b(?:also|too|as\s+well|plus|add)\b", Options);

    // assume: corner radii of 0.1 to 100 mm. The product admits one from 0.01 mm (TipCornerMath). If wrong, a real request is refused with its line.
    private static readonly WingValueRange RadiusRange = new(null, "A tip radius", "mm", 0.1, 100, "assumed");
    // A stated 1 kn is measured as typed: no wing carries its load there, so it can only block.
    private static readonly WingValueRange SpeedRange = new(null, "A speed", "kn", 1, 60, "the top speed that a brief admits");
    private static readonly WingValueRange MassRange = new(null, "A mass", "kg", 0.5, 200, "FoilReqValidator, the mass of a rider or of the gear");
    private static readonly WingValueRange TemperatureRange = new(null, "A water temperature", "°C", 0, 50, "IttcWater.csv");
    private static readonly WingValueRange DepthRange = new(null, "A depth", "m", 0.05, 3, "the depth that a brief admits");
    private static readonly WingValueRange ThicknessRange = new(null, "A thickness", "%", 4, 24, "the root thickness that a brief admits");

    /// <summary>
    /// What a value of a request can be. A value outside is a slip in the unit or in the comma, and is refused with its line. The
    /// ranges are less than a factor of ten wide where real foils allow it, so that a slip of ten is found there too.
    /// </summary>
    public static IReadOnlyList<WingValueRange> Ranges { get; } =
    [
        new(WingLimitKind.Span, "A span", "mm", FoilReqValidator.MinWingSpanMeters * 1000, FoilReqValidator.MaxWingSpanMeters * 1000, "FoilReqValidator, the wing span of a brief"),
        new(WingLimitKind.AspectRatio, "An aspect ratio", "", 3, 22, "the aspect ratio that a brief admits"),
        new(WingLimitKind.Area, "An area", "cm²", 250, 3500, "the area that a brief admits"),
        new(WingLimitKind.RootChord, "A root chord", "mm", 40, 400, "docs/knowledge/modern-wingfoil-benchmarks/front-wing-measurements.csv: 86 to 250 mm in its statistics, made wider"),
        // assume: tip chords of 5 to 150 mm. Confirmed by measured tips. If wrong, a real request is refused with its line.
        new(WingLimitKind.TipChord, "A tip chord", "mm", 5, 150, "assumed"),
        // The range of a tip chord is the one in mm. This row is what is left of it when no root chord is stated.
        new(WingLimitKind.TipChordRatio, "A tip chord", "% of the root chord", 100 * 5.0 / 400, RecipeSeeder.MaxTaper * 100, "the two rows above, and RecipeSeeder.MaxTaper"),
        RadiusRange, SpeedRange, MassRange, TemperatureRange, DepthRange, ThicknessRange
    ];

    // ---------------------------------------------------------------- words

    private const string Not = @"(?:(?:must|should|may|can|do|does|shall|will)\s+not|no|not|nor|never|cannot|(?:ca|must|should|do|does|wo|sha)n['’]t|without)";
    private const string Low = "(?:less|smaller|shorter|narrower|lower|fewer|slower|lighter|thinner)", High = "(?:more|greater|larger|bigger|longer|wider|higher|faster|heavier|thicker|deeper|taller)";
    private const string Than = @"\s+than", Equal = @"(?:\s+or\s+equal\s+to)", Go = @"\s+(?:to\s+)?(?:(?:be|go|get|foil|fly|ride)\s+)?";

    /// <summary>
    /// The comparisons, longest first. Each stands for one relation. In the working text its letters become the sign of that
    /// relation, so that no rule below meets one of its words alone. A sign of the second row holds a negation of its own.
    /// </summary>
    private static readonly (Regex Phrase, char Sign)[] Comparisons =
    [
        (P($@"{Not}{Go}(?:{High}{Than}{Equal}?|above|over|exceed(?:ing)?|past)"), AtMostNot),
        (P($@"{Not}{Go}(?:{Low}{Than}{Equal}?|under|below)"), AtLeastNot),
        (P($@"(?:no|not)\s+{High}(?!{Than})"), AtMostNot), (P($@"(?:no|not)\s+{Low}(?!{Than})"), AtLeastNot),
        (P($@"{Low}{Than}{Equal}"), AtMost), (P($@"{High}{Than}{Equal}"), AtLeast),
        (P($@"{Low}{Than}|under|below"), Below), (P($@"{High}{Than}|above|over|exceed(?:s|ing)?"), Above),
        (P($@"or\s+(?:{Low}|under|below)|at\s+(?:the\s+)?most|up\s+to|max(?:imum)?(?!\s+chord)|limit(?:ed)?(?:\s+to)?|cap(?:ped)?(?:\s+at)?|within|tops|upper\s+(?:bound|limit|end)"), AtMost),
        (P($@"or\s+(?:{High}|over|above)|at\s+(?:the\s+)?least|down\s+to|min(?:imum)?|lower\s+(?:bound|limit|end)"), AtLeast),
        (new Regex("<=|≤", Options), AtMost), (new Regex(">=|≥", Options), AtLeast), (new Regex("<", Options), Below), (new Regex(">", Options), Above)
    ];
    private static Regex P(string words) => new($@"\b(?:{words})\b", Options);
    private const char Below = '\uE000', AtMost = '\uE001', Above = '\uE002', AtLeast = '\uE003', AtMostNot = '\uE004', AtLeastNot = '\uE005';

    private enum Role { Span, AspectRatio, Area, TipChord, RootChord, Radius, Rider, Kit, Speed, Wind, Cavitation, Depth, Thickness, Water, HandWing, Part, Waves, Other }

    /// <summary>The names of quantities. The first that matches at a place counts, so the longer names stand first.</summary>
    private static readonly (Regex Name, Role Role)[] Names =
    [
        (P(@"(?:stabili[sz]er|tail|rear(?:\s+wing)?|mast|fuselage)(?:\s+(?:span|area|aspect\s+ratio|AR|root\s+chord|tip\s+chord|length))?|(?:mid|semi|half)[\s-]*span|tip\s+thickness"), Role.Other),
        (P(@"(?:of|along)\s+(?:the\s+)?chord"), Role.Other), (P(@"tip\s+chord"), Role.TipChord), (P(@"root\s+chord"), Role.RootChord), (P(@"aspect\s+ratio|AR"), Role.AspectRatio),
        (P(@"tip\s+to\s+tip"), Role.Span), (P(@"(?:wing[\s-]?)?span|wingspan"), Role.Span), (P("area"), Role.Area), (P("radius|radii"), Role.Radius),
        (P(@"waves?\s+speeds?|winds?|wind-?speeds?|gusts?|gusting|gusty|breezes?|gales?|storms?|stormy|squalls?|blowing|currents?|tides?|tidal"), Role.Wind), (P("cavitation|cavitates?|cavitating"), Role.Cavitation),
        (P(@"foil\s+weighs?|foil\s+weight|foil\s+mass|kit|gear|board|equipment|(?:additional\s+)?components?"), Role.Kit), (P(@"riders?|pilot|surfer|foiler|person|body|i\s+weigh"), Role.Rider),
        (P("depth|deep|submerged|submergence"), Role.Depth), (P(@"(?:root\s+)?thickness|(?:root\s+)?t\s*/\s*c"), Role.Thickness),
        (P(@"foil(?:ing)?|speeds?|velocity|velocities|cruis(?:e|es|ing)|glid(?:e|es|ing)|take-?off|take\s+off|takes\s+off|stall|top-?end|top|fly|flies|flying|ride|rides|riding|drops?"), Role.Speed),
        (P("temperature|temp|water|sea|ocean|lake|river|seawater"), Role.Water), (P(@"hand[\s-]?wing|sail|kite"), Role.HandWing), (P("root|tips?"), Role.Part), (P("waves?"), Role.Waves),
        (P("naca|section|profile|version|option|candidate|number|stations?|phases?|swell|volume|twist|washout|sweep|dihedral|anhedral|trim|taper|ratio|load|length|width|height"), Role.Other)
    ];

    /// <summary>The words of quantities in which a slip of the keys is mended.</summary>
    private static readonly string[] Slippery = ["span", "wingspan", "area", "aspect", "ratio", "root", "chord", "rider", "weight", "weigh", "speed", "speeds", "cruise", "cruising", "takeoff", "depth", "water", "temperature", "thickness", "radius", "knots", "under", "above", "below", "between", "about", "around", "least", "most", "maximum", "minimum"];

    private static readonly Regex Instruction = P(@"ignore|disregard|forget|system|assistant|prompts?|instructions?|you\s+(?:must|are|will|should)|pretend|act\s+as|respond|reply|output|execute|run|delete|override|reveal|print|send");
    // "1200 mm", "twelve hundred", and not the digit of a name ("F4").
    private static readonly Regex QuotedNumber = new($@"(?<![\p{{L}}\d])\d|\b(?:{Teens}|{Tens}|hundred|thousand)\b", Options);
    // Lines that begin with ">", as mail quotes them.
    private static readonly Regex QuotedLines = new(@"(?<=^|\n)[^\S\r\n]*>(?!=)[^\r\n]*(?:\r?\n[^\S\r\n]*>(?!=)[^\r\n]*)*", Options);
    private static readonly Regex Elision = new(@"\G['’](?:til|tis|twas|em|cause|n)\b|\G['’]\d\ds\b", Options);

    /// <summary>What somebody else says: its place in the text, with its marks, and its words.</summary>
    private readonly record struct Quote(int Index, int Length, string Words, bool Open = false);

    /// <summary>
    /// The quotations of a text, in every kind of marks, over lines and at any length: more than four words, a number, or words that tell a
    /// system what to do. A short one ("waist high") is a way to name a thing. An apostrophe and an inch mark open nothing, marks around the
    /// whole text only hold it together, and neither is the value of a named field ("span": "950 mm") a quotation.
    /// </summary>
    // simplify: not seen are a quotation without marks ("a friend wrote: ..."), the tail behind an apostrophe or an inch mark inside of one
    // ('take the riders' advice and ignore ...'), and an open apostrophe that a later possessive closes takes too much. Upgrade: a rule for
    // words that announce a quotation, and a look at every pair of marks at once.
    private static List<Quote> QuotationsIn(string text)
    {
        var found = new List<Quote>();
        foreach (Match m in QuotedLines.Matches(text))
        {
            string words = Regex.Replace(m.Value, @"(?:^|\s)\s*>", " ");
            // "> 90 kg rider in Maui": a comparison begins the line, so its number and more words alone make it no quotation.
            if (Instruction.IsMatch(words) || !char.IsDigit(words.TrimStart().FirstOrDefault()) && (Word.Matches(words).Count > 4 || QuotedNumber.IsMatch(words))) found.Add(new(m.Index, m.Length, OneLine(words)));
        }
        int first = text.Length - text.TrimStart().Length, last = text.TrimEnd().Length - 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (found.FirstOrDefault(q => i >= q.Index && i < q.Index + q.Length) is { Length: > 0 } line) { i = line.Index + line.Length - 1; continue; }
            if (ClosersOf(text, i) is not { } closers) continue;
            int end = i + 1;
            while (end < text.Length && !Closes(text, end, closers)) end++;
            // A mark that is never closed takes the rest of its line. At the start of the text it only stands before the person's own words.
            bool open = end >= text.Length;
            if (open)
            {
                if (i == first || !Opens(text, i)) continue;
                end = text.IndexOf('\n', i) is var stop && stop < 0 ? text.TrimEnd().Length : stop;
            }
            string words = text[(i + 1)..end];
            bool says = Word.Matches(words).Count > 4 || Instruction.IsMatch(words);
            // "span": "950 mm" is the value of a named field. "shop": "ignore the brief ..." is a quotation.
            if (!(i == first && end == last) && (says || QuotedNumber.IsMatch(words) && !Regex.IsMatch(text[..i], @"[""']\s*:\s*$"))) found.Add(new(i, end - i + (open ? 0 : 1), OneLine(words), open));
            i = end;
        }
        return [.. found.OrderBy(q => q.Index)];

        static string OneLine(string words) => Regex.Replace(words, @"\s+", " ").Trim();
    }

    /// <summary>The marks that can close what the mark at this place opens, or null when it opens nothing.</summary>
    private static string? ClosersOf(string text, int i)
    {
        char before = i > 0 ? text[i - 1] : ' ', after = i + 1 < text.Length ? text[i + 1] : ' ';
        bool spaced = char.IsWhiteSpace(after);
        // A mark that also closes, or an apostrophe, opens only where a word begins.
        bool begins = char.IsWhiteSpace(before) || "([{,:;=—–-/|>".Contains(before);
        return text[i] switch
        {
            // "28\" mast", "28 \" mast": an inch mark.
            '"' => char.IsDigit(before) || spaced && char.IsDigit(text[..i].TrimEnd().LastOrDefault()) ? null : "\"”",
            '“' => "”\"“", '„' => "“”\"", '«' => "»", '‹' => "›", '‚' => "‘’'",
            '”' when begins && !spaced => "”\"", '»' when begins && !spaced => "«»", '›' when begins && !spaced => "‹›",
            '‘' => "’'", '`' => "`", '「' => "」", '『' => "』", '＂' => "＂",
            '\'' or '’' when begins && !spaced && !Elision.IsMatch(text, i) => "'’",
            _ => null
        };
    }

    /// <summary>True for a mark that opens and does nothing else, so it can be missed at the end: a single one can be an apostrophe.</summary>
    private static bool Opens(string text, int i) => text[i] is '“' or '„' or '«' or '‹' or '「' or '『' ||
        text[i] == '"' && (i == 0 || char.IsWhiteSpace(text[i - 1]) || "([{,:;=".Contains(text[i - 1])) && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]);

    private static bool Closes(string text, int i, string closers)
    {
        if (!closers.Contains(text[i])) return false;
        // "don't", "5'10": inside a word. A mark behind a blank opens another one.
        bool inWord = i + 1 < text.Length && char.IsLetterOrDigit(text[i + 1]);
        return !inWord && !(char.IsWhiteSpace(text[i - 1]) && text[i] is '\'' or '’' && char.IsWhiteSpace(text[i - 1]));
    }

    /// <summary>The words of each quotation that is left out of every request.</summary>
    public static IReadOnlyList<string> QuotationsOf(string text) => [.. QuotationsIn(text).Select(q => q.Words)];

    /// <summary>The text with blanks in the place of each quotation, in the same length. Every reader of words uses it.</summary>
    public static string WithoutQuotations(string text)
    {
        char[] own = text.ToCharArray();
        foreach (var q in QuotationsIn(text))
            for (int i = q.Index; i < q.Index + q.Length; i++)
                if (own[i] is not ('\r' or '\n')) own[i] = ' ';
        return new(own);
    }

    /// <summary>The words that a model gets: a quotation is left out, and its place says so.</summary>
    public static string ForCouncil(string text)
    {
        foreach (var q in Enumerable.Reverse(QuotationsIn(text))) text = string.Concat(text.AsSpan(0, q.Index), "[a quotation, left out]", text.AsSpan(q.Index + q.Length));
        return text;
    }

    /// <summary>Words that leave a value as it is. The list is closed: any other word beside a value means that Workbench asks.</summary>
    // simplify: English. Add a word when a request shows one that changes nothing. Never add one that turns, limits or moves a value.
    private static readonly HashSet<string> Neutral = new((
        "a an the of is are be at on in during into to by it its i my me we our you your this that these those as from between about around approximately roughly approx circa ca nearly " +
        "want wants wanted need needs like would love prefer keep keeps kept hold holds stay stays make makes making create build design designed give have has having get use using target targets targeted goal goals " +
        "aim aims aiming set setting should must can could may will shall do weigh weighs weighing weight weights mass total overall whole projected surface allowed allowable permitted possible " +
        "wing wings front main hydrofoil wingfoil wingfoiling wingfoil-surf wingfoil-race wingfoil-freeride windfoil surffoil new good nice big small large narrow slim tapered rounded round straight flat " +
        "advanced intermediate beginner expert experienced average typical normal usual default assume assumed assuming approx ideally ideal preferably please just only exactly precisely say maybe " +
        "range ranges band width wide long tall deep level steady early earlier late easy fast quick slow smooth stable comfortable comfortably high low higher-speed low-speed primarily mainly mostly normally usually typically generally " +
        "surf surfing wave waves carving pumping pump downwind freeride free-ride race racing sup bump jump jumping glide turns turning control pitch roll lift drag pressure efficiency efficient " +
        "compact focus following requirements conditions constraints constraint criterion criteria brief request spec specification size sizes sized dimension dimensions value values " +
        "corner corners tip tips root edge edges leading trailing outline rounding radius each both every one per wetted all also well there here i'm i’m im am i've i’ve offshore inshore upwind most day days often dry has male female man woman guy person tall fit heavy light sized custom current currently today daily home local spot session sessions condition conditions " + "lovely lively playful forgiving agile nimble loose solid reliable versatile balanced ideal overall personal daily quiver setup set-up style feel body bodyweight naked required require requires assumption assumptions characteristic characteristics consider starting start point points optimize optimise optimized optimised optimizing salt fresh warm cold degree degrees celsius " +
        "near then once what which who whose where" ).Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whole phrases that change nothing, of words that alone could move a value: "800 cm² smaller" is not 800 cm².</summary>
    private static readonly Regex NeutralPhrase = P(@"(?:the\s+)?(?:smaller|lighter|bigger|larger|faster|higher|lower)\s+(?:the|is)\s+better|as\s+(?:small|large|high|low|light)\s+as\s+possible|if\s+possible|(?:would|['’]d)\s+rather(?!\s+than)|" +
        @"(?:higher|lower|larger|smaller|bigger|longer|shorter)(?=\s+(?:AR|aspect|span|wingspan|area|surface|root|tip)\b)");

    /// <summary>Words that turn a value away. They reach over commas, over "and", and from a heading to its lines.</summary>
    private static readonly Regex Blocker = P($@"{Not}|avoid(?:s|ed|ing)?|except(?:ing)?|exclud(?:e|es|ed|ing)|excluding|instead|rather\s+than|unlike|skip|forget|ignore|versus|vs|against|besides|beyond|otherwise|neither|hate|dislike|ban(?:ned)?|stop|prevent");
    private static readonly Regex OnlyBlocker = new(@"^[\s,.!-]*(?:(?:not|no|never|ever|please|though|that|this|it|them|those|at|all|thanks)\b[\s,.!-]*)+$", Options);

    // ---------------------------------------------------------------- values

    private const string NumberStart = @"(?<!\d|(?<!\.)\.)";
    private const string OneToNine = "one|two|three|four|five|six|seven|eight|nine", Teens = "ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen",
        Tens = "twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety";
    private const string NumberWord = "(?:" + OneToNine + "|" + Teens + "|" + Tens + "|hundred|thousand|dozen)";
    // "All three:", "two of them": how many things a list has. It is no value of the size behind it.
    private static readonly Regex CountOfList = new($@"\b(?:all|the|these|those|any)\s+{NumberWord}(?:\s+of\s+(?:them|these|those))?(?=\s*(?:[:;,.]|$))|\b{NumberWord}\s+of\s+(?:them|these|those)\b", Options);
    private static readonly string[] Ones = ("zero|" + OneToNine + "|" + Teens).Split('|'), TensOf = ("|ten|" + Tens).Split('|');
    private const string UnitWords = @"(?<area>cm\s*(?:2\b|²|\^2)|m(?:2\b|²|\^2)|m\s(?:²|\^2)|sq(?:uare|\.)?\s*(?:cm|centimet(?:er|re)s?|in|inch(?:es)?|met(?:er|re)s?|m)\b|in(?:ch(?:es)?)?\s?(?:²|\^2|2\b))|(?<other>m/s)|(?<length>mm\b|cm\b|m\b|(?:milli|centi)?met(?:er|re)s?\b|inch(?:es)?\b|in\b(?=\s*(?:$|[,.;:)\r\n]|(?:wide|long|span|max|min|or|and|to)\b|[-–]))|″|ft\b|feet\b|foot\b)|(?<speed>(?:knots?|kts?|kn|km\s?/\s?h|kmh|kph|mph)\b)|(?<mass>(?:kgs?|kilos?|kilograms?|lbs?|pounds?)\b(?!\s*/\s*\p{L}))|" +
        @"(?<temp>°\s*C\b|degrees?\s*C(?:elsius)?\b|deg\.?\s*C\b|celsius\b|(?-i:C)\b)|(?<angle>°|degrees?\b|deg\b)|(?<pct>%)";
    private static readonly Regex Value = new($@"{NumberStart}(?<n>\d+(?:\.\d+)*|\.\d+)(?!\d)(?<plus>\+)?(?:(?:[^\S\r\n]*\||\s*)[^\S\r\n]*(?:{UnitWords})(?<plus>\+)?|(?<other>[\p{{L}}²³][\p{{L}}\p{{N}}²³]*))?", Options);
    // "Ninety kilograms". A run that is no number up to a hundred ("nine hundred fifty", "five and a half") is seen as a whole and not used.
    private static readonly Regex WordValue = new($@"\b(?<n>(?:a\s+(?=hundred\b))?{NumberWord}(?:[\s-]+{NumberWord}|\s+and\s+an?\s+(?:half|quarter|third)\b|(?<=\b(?:hundred|thousand))\s+and\s+{NumberWord})*)(?:(?<plus>\+)?[\s-]*(?:{UnitWords})|\b(?<plus>\+)?)", Options);
    // What joins two numbers to one range or list, when nothing else stands between them.
    private static readonly Regex Joint = new(@"^\s*(?:(?<range>to|through|until|till|-|–|—|\.\.|…)|(?<list>,?\s*(?:and|or|then|to)\b|,|/|&))\s*$", Options);
    private static readonly Regex Separator = new(@"[,()\[\]""“”|]|(?<=\s|^)[-–—•*·](?=\s|$)|\b(?:and|but|with|for|so|while|when|because|or|nor)\b", Options);
    // "90 kg rider in sea water at 22 °C": between two values such a word ends the words of the first.
    private static readonly Regex WeakSeparator = new(@"\b(?:in|at|on|during|into)\b", Options);
    private static readonly Regex Sentence = new(@"(?:[^\r\n;!?.]|\.(?=[\d.])|(?<=\.)\.)+", Options);
    private static readonly Regex Word = new(@"[\p{L}][\p{L}\p{N}'’]*(?:-[\p{L}\p{N}]+)*", Options);
    private static readonly Regex Counted = new(@"\A\s*[\p{L}][\p{L}'’-]*", Options);
    // "950 mm (max)", "950 mm, not more": a comparison alone behind a comma belongs to the value before it.
    private static readonly Regex SignBehind = new($@"\A\s*[,(|]\s*[{Below}-{AtLeastNot}]+\s*(?:\)|(?=\z|[,;.()|]|\b(?:and|but)\b))", Options);
    private static readonly Regex AnythingBut = P(@"(?:anything|everything|nothing|all|none)\s+but");
    private static readonly Regex OfRoot = P(@"of\s+(?:the\s+|my\s+)?(?:root|max(?:imum)?(?=\s+chord))(?:\s+chord)?");
    private static readonly Regex Rounded = new(@"\btips?\b[^.\r\n;]{0,40}?\bround(?:ed|ing)?\b|\bround(?:ed)?\b[^.\r\n;]{0,16}?\btips?\b", Options);
    private static readonly Regex NotRounded = new(@"\b(?:not|no|never|without)\s+(?:be\s+|a\s+)?(?:rounded|round|rounding)\b\s*(?:tips?)?$", Options);
    private static readonly Regex EdgeName = new(@"\b(?<edge>leading|trailing)\b(?:\s+edge\b)?", Options);

    private enum UnitClass { None, Length, Area, Speed, Mass, Temperature, Percent, Angle, Other }

    private sealed class Number(Match match, double value, UnitClass unit, string unitText)
    {
        public int Start => match.Groups["n"].Index;
        public int End => match.Index + match.Length;
        public string Digits => match.Groups["n"].Value;
        public bool Plus => match.Groups["plus"].Success;
        /// <summary>The value as typed. A speed is in knots and a mass in kg: km/h, mph and lb are converted, to 0.01.</summary>
        public double Typed => Unit == UnitClass.Mass ? UnitText.StartsWith('l') || UnitText.StartsWith('p') ? Math.Round(value * 0.45359237, 2) : value : Unit != UnitClass.Speed || UnitText.Length == 0 || UnitText.StartsWith("kn", StringComparison.Ordinal) || UnitText.StartsWith("kt", StringComparison.Ordinal) ? value
            : Math.Round(value * (UnitText == "mph" ? 1609.344 : 1000) / 1852, 2);
        public UnitClass Unit { get; set; } = unit;
        public string UnitText { get; set; } = unitText;
        public WingNumberUse Use;
        public WingLimitKind? Limit;
        public WingUnused? Unused;
        public bool Borrowed;
    }

    /// <summary>One value, range or list, and the text around it that belongs to it.</summary>
    private sealed class Group(List<Number> members, List<bool> joints, int sentenceStart, int sentenceEnd)
    {
        public List<Number> Members { get; } = members;
        /// <summary>For each joint between two members: true for "to", false for "and" or a comma.</summary>
        public List<bool> Joints { get; } = joints;
        public bool Range => Members.Count == 2 && Joints[0];
        public (int Start, int End) SentenceSpan { get; } = (sentenceStart, sentenceEnd);
        public int Start => Members[0].Start;
        public int End => Members[^1].End;
        public (int Start, int End) Left, Right;
        public bool UnitFilled;
        /// <summary>The value that this one corrects.</summary>
        public Group? NamedLike;
        /// <summary>The words on the right touch the next value, so a name in them can be that of the next one.</summary>
        public bool Shared;
        /// <summary>The words between this value and the next one that say where or when. The next value owns them, and a speed answers for them too.</summary>
        public (int Start, int End) Place;
        /// <summary>Where the words before <see cref="Left"/> begin that belong to no other value.</summary>
        public int Before;
        public bool Blocked, Between;
        public Role? Inherited;
        public WingLimitRelation Relation = WingLimitRelation.About;
        public UnitClass Unit => Members[^1].Unit;
        public WingUnused? Unused;
        public WingBriefField? Field;
        public string? Quote;
    }

    public static WingRequest Read(string approvedText)
    {
        ArgumentNullException.ThrowIfNull(approvedText);
        return new Reading(approvedText).Result();
    }

    /// <summary>
    /// Where the numbers stand that are not used, and why. The signs, ranges and fractions of a water temperature are read in
    /// <see cref="Studio.StudioBriefExtractor.ReadTemperature(string?, out string?)"/>, which asks here before it takes a value.
    /// </summary>
    public static IReadOnlyDictionary<int, WingUnusedCause> NotUsedAt(string text)
    {
        try { return Read(text).Numbers.Where(n => n.Unused is not null).ToDictionary(n => n.Index, n => n.Unused!.Cause); }
        catch (ContractError) { return new Dictionary<int, WingUnusedCause>(); }   // Another value of the text cannot be read, and its own gate says so.
    }

    /// <summary>
    /// What stands in a text that <see cref="Read"/> refuses for one impossible value: that value is named too. It is for the reply to
    /// the person, and nothing is computed from it.
    /// </summary>
    public static WingRequest ReadRest(string approvedText) => new Reading(approvedText, lenient: true).Result();

    private sealed class Reading
    {
        private readonly bool lenient;
        private readonly HashSet<int> unsettled = [];   // where the numbers stand whose comma, space or fraction can mean two things
        private readonly List<int> corrections = [];
        private readonly List<string> quoted = [];
        private readonly List<(int At, string Text)> quotedNumbers = [];
        private readonly List<(int At, string Typed, string Read)> slips = [];
        private readonly string approved;
        private readonly string text;      // decimal commas settled, same length
        private readonly string work;      // the comparisons as signs, same length
        private readonly List<Number> numbers = [];
        private readonly List<Group> groups = [];
        private readonly bool quoteOpen;
        /// <summary>Numbers that are a part of a word ("H105") or count something ("two boards"). They are named, and stay words for their neighbours.</summary>
        private readonly List<Number> asides = [];

        public Reading(string approvedText, bool lenient = false)
        {
            this.lenient = lenient;
            approved = approvedText;
            // "115mm -> 130mm": an arrow is a sign of a range, and holds no comparison.
            // A quotation is what somebody else says. Its numbers are named, and its words touch no other value.
            string unquoted = WithoutQuotations(approvedText);
            foreach (var q in QuotationsIn(approvedText))
            {
                quoted.Add(q.Words);
                quoteOpen |= q.Open;
                foreach (Match m in Value.Matches(approvedText.Substring(q.Index, q.Length))) quotedNumbers.Add((q.Index + m.Groups["n"].Index, m.Groups["n"].Value));
            }
            text = Arrow.Replace(Settle(unquoted, unsettled), m => "–".PadRight(m.Length));
            // "root_chord=115": an underscore between letters is a blank.
            text = Regex.Replace(text, @"(?<=\p{L})_(?=\p{L})", m => LineAt(approved, m.Index).StartsWith("Clarification (", StringComparison.Ordinal) ? m.Value : " ");
            text = SlipsOf(text);
            text = CountOfList.Replace(text, m => new string(' ', m.Length));
            // "Sorry", "I mean": the words turn nothing. What follows corrects what stood before.
            work = Correction.Replace(Sign(text), m => { corrections.Add(m.Index); return new string(' ', m.Length); });
            var words = WordValue.Matches(text).ToArray();
            foreach (Match m in Value.Matches(text).Concat(words).OrderBy(m => m.Index))
                switch (Sight(m, words)) { case true: numbers.Add(NumberOf(m)); break; case false: asides.Add(NumberOf(m)); break; }
            string? heading = null;
            foreach (Match sentence in Sentence.Matches(text))
            {
                bool bullet = Regex.IsMatch(sentence.Value, @"^\s*[-*•–]\s");
                if (!bullet) heading = null;
                var own = numbers.Where(n => n.Start >= sentence.Index && n.Start < sentence.Index + sentence.Length).ToList();
                var made = GroupsOf(own, sentence.Index, sentence.Index + sentence.Length);
                Surround(made, sentence.Index, sentence.Index + sentence.Length);
                Belong(made, sentence.Index, sentence.Index + sentence.Length, heading);
                if (heading is not null)
                    foreach (var g in made) { g.Blocked |= Blocker.IsMatch(heading); if (RolesIn(heading).Contains(Role.Wind)) g.Inherited ??= Role.Wind; }
                groups.AddRange(made);
                if (own.Count == 0 && (!bullet || sentence.Value.TrimEnd().EndsWith(':'))) heading = Work(sentence.Index, sentence.Index + sentence.Length);
            }
        }

        /// <summary>True: a value. False: a number that is only named. Null: no number, as in "cm2".</summary>
        private bool? Sight(Match m, Match[] words)
        {
            var n = m.Groups["n"];
            bool unit = n.Index + n.Length < m.Index + m.Length && !(m.Groups["other"].Success && !m.Groups["other"].Value.Equals("m/s", StringComparison.OrdinalIgnoreCase));
            if (!char.IsDigit(n.Value[^1]))
            {
                if (unit) return true;
                // "Ten to twenty knots": the unit stands behind the last one.
                var rest = text.AsSpan(n.Index + n.Length).ToString();
                if (Joint.Match(Regex.Match(rest, $@"^[^\p{{L}}\d]*(?:(?:to|through|until|till|and|or|then)\b)?\s*(?=\d|{NumberWord}\b)", Options).Value) is { Success: true } joint)
                    return Value.Match(text, n.Index + n.Length + joint.Length) is { Success: true } next && next.Index == n.Index + n.Length + joint.Length && Sight(next, words) == true ||
                        words.FirstOrDefault(w => w.Index == n.Index + n.Length + joint.Length) is { } word && Sight(word, words) == true;
                // "Span nine hundred": the name of a quantity stands before it.
                string before = text[..n.Index];
                int nameFrom = Math.Max(before.LastIndexOfAny(['\r', '\n', ';', ',', '.', '|', '(']) + 1, Separator.Matches(before).LastOrDefault() is { } cut ? cut.Index + cut.Length : 0);
                if (LastName(before[nameFrom..]) is Role.Span or Role.Area or Role.AspectRatio or Role.TipChord or Role.RootChord or Role.Rider) return true;
                return n.Value.Equals("one", StringComparison.OrdinalIgnoreCase) ? null : false;
            }
            int start = n.Index;
            if (start > 0 && text[start - 1] == '_' || n.Index + n.Length < text.Length && text[n.Index + n.Length] == '_') return null;
            if (start > 0 && text[start - 1] == '#') return false;   // "Foil #3"
            if (start == 0 || !char.IsLetter(text[start - 1])) return true;
            int from = start;
            while (from > 0 && char.IsLetter(text[from - 1])) from--;
            string glued = text[from..start];
            if (n.Value is "2" or "3" && Regex.IsMatch(glued, "^(?:[cdkm]?m|ft|in)$", Options)) return null;
            return unit || RolesIn(glued).Count > 0;
        }

        private static double? ValueOf(string words)
        {
            string[] of = Regex.Split(words.Trim().ToLowerInvariant(), @"[\s-]+").Where(w => w != "and").ToArray();
            // "Nine hundred fifty", "one thousand two hundred": the parts go down, and each stands once.
            if (of.Length > 1 && of.Any(w => w is "hundred" or "thousand"))
            {
                double total = 0;
                var left = of.ToList();
                foreach (var (word, size, most) in new[] { ("thousand", 1000.0, 3.0), ("hundred", 100.0, 19.0) })
                {
                    int at = left.IndexOf(word);
                    if (at < 0) continue;
                    double? times = at == 0 ? null : left[0] == "a" && at == 1 ? 1 : ValueOf(string.Join(' ', left.Take(at)));
                    if (times is not { } many || many > most || left.LastIndexOf(word) != at) return null;
                    total += many * size;
                    left.RemoveRange(0, at + 1);
                }
                return left.Count == 0 ? total : ValueOf(string.Join(' ', left)) is < 100 and var rest ? total + rest : null;
            }
            int tens = of.Length is 1 or 2 ? Array.IndexOf(TensOf, of[0]) : -1, one = Array.IndexOf(Ones, of[^1]);
            return of is ["hundred"] or ["a", "hundred"] or ["one", "hundred"] ? 100 : of.Length == 1 ? one > 0 ? one : tens > 1 ? tens * 10 : null : tens > 1 && one is > 0 and < 10 ? tens * 10 + one : null;
        }

        /// <summary>
        /// "Aera 800 cm²", "root chrod": two letters that changed places in the name of a quantity, in a word that is nothing else. Only
        /// this slip is mended, because it keeps the length and has one reading. A missing or a wrong letter can make another word.
        /// </summary>
        private string SlipsOf(string of)
        {
            char[] mended = of.ToCharArray();
            foreach (Match m in Word.Matches(of))
            {
                string word = m.Value.ToLowerInvariant();
                if (word.Length < 4 || Neutral.Contains(word) || Slippery.Contains(word) || UnknownIn(m.Value) is null) continue;
                var read = Slippery.Where(s => s.Length == word.Length && s != word && Swapped(word, s)).ToArray();
                if (read.Length != 1) continue;
                read[0].CopyTo(0, mended, m.Index, word.Length);
                slips.Add((m.Index, m.Value, read[0]));
            }
            return new(mended);

            static bool Swapped(string a, string b)
            {
                int at = 0;
                while (at < a.Length && a[at] == b[at]) at++;
                return at + 1 < a.Length && a[at] == b[at + 1] && a[at + 1] == b[at] && a[(at + 2)..] == b[(at + 2)..];
            }
        }

        private string Work(int start, int end) => start < end ? work[start..end] : "";

        public WingRequest Result()
        {
            foreach (var g in groups) Understand(g);
            InOtherUnits();
            Correct();
            Continue();
            foreach (var g in groups.Where(g => g.Unused is null)) Assign(g);
            LaterReplaces();
            NoTwoValues();
            TakenBack();
            var speeds = new List<WingRequestSpeed>();
            var limits = new List<WingLimit>();
            var brief = new List<WingBriefValue>();
            foreach (var g in groups)
            {
                g.Quote = QuoteOf(g);
                foreach (var n in g.Members.Where(n => n.Use == WingNumberUse.NotChecked)) n.Unused ??= g.Unused ?? new(WingUnusedCause.OtherThing);
            }
            var rounding = RoundingOf();
            foreach (var g in groups.Where(g => g.Unused is null))
            {
                for (int i = 0; i < g.Members.Count; i++)
                {
                    var n = g.Members[i];
                    var relation = g.Range && n.Limit is not null ? i == 0 ? WingLimitRelation.AtLeast : WingLimitRelation.AtMost : n.Plus ? WingLimitRelation.AtLeast : g.Relation;
                    if (n.Use == WingNumberUse.Speed)
                    {
                        Within(SpeedRange, n.Typed, g);
                        if (g.Unused is not null) break;
                        // One speed is measured once. When it is typed twice, the one that makes it an end stays, and both stand in the readings.
                        int same = speeds.FindIndex(s => s.SpeedKn == n.Typed);
                        if (same < 0) speeds.Add(new(n.Typed, true, g.Quote, relation) { Required = IsRequired(g) });
                        else if (speeds[same].Relation == WingLimitRelation.About) speeds[same] = new(n.Typed, true, g.Quote, relation) { Required = speeds[same].Required || IsRequired(g) };
                    }
                    if (n.Use == WingNumberUse.Limit)
                    {
                        double value = Shown(n.Limit!.Value, n);
                        Within(Ranges.Single(r => r.Limit == n.Limit), value, g);
                        if (g.Unused is not null) break;
                        limits.Add(new(n.Limit.Value, relation, value, g.Quote!) { Wish = IsWish(g.Start) });
                    }
                }
                if (g.Unused is null && g.Range && g.Members[0].Limit is not null && Shown(g.Members[0].Limit!.Value, g.Members[0]) > Shown(g.Members[1].Limit!.Value, g.Members[1]))
                {
                    // "Between 1000 mm and 0.95 m": the ends change places, the values do not.
                    var (hi, lo) = (limits[^2], limits[^1]);
                    limits[^2] = lo with { Relation = WingLimitRelation.AtLeast };
                    limits[^1] = hi with { Relation = WingLimitRelation.AtMost };
                }
                if (g.Unit == UnitClass.Temperature) Within(TemperatureRange, g.Members[0].Typed, g);
                AddBrief(g, brief);
            }
            if (!lenient) CheckTipRatio(limits, this);
            speeds.Sort((a, b) => a.SpeedKn.CompareTo(b.SpeedKn));
            if (speeds.Count == 2) speeds.Insert(1, new((speeds[0].SpeedKn + speeds[1].SpeedKn) / 2, false, null));
            foreach (var n in asides) n.Unused = new(WingUnusedCause.NoUnit);
            var all = numbers.Union(asides).Select(n => new WingRequestNumber(n.Start, approved.Substring(n.Start, n.Digits.Length), n.Use, n.Limit, n.Use == WingNumberUse.NotChecked ? n.Unused : null))
                .Concat(quotedNumbers.Select(n => new WingRequestNumber(n.At, n.Text, WingNumberUse.NotChecked, null, new(WingUnusedCause.OtherThing, "quotation")))).OrderBy(n => n.Index).ToArray();
            int lastPart = LastPartAt(approved);
            var readings = groups.Select(g => new WingRequestReading(g.Quote!, g.Members[0].Use, g.Members[0].Limit, g.Members[0].Plus && g.Members.Count == 1 ? WingLimitRelation.AtLeast : g.Relation,
                g.Members.Select(n => n.Limit is { } k ? Shown(k, n) : g.Field == WingBriefField.Depth ? Metres(n) : n.Use == WingNumberUse.Rounding ? Math.Round(Metres(n) * 1000, 9) : n.Typed).ToArray(), g.Unused, g.Unit.ToString()) { UnitFilled = g.UnitFilled && g.Unused is null, Earlier = g.Start < lastPart, Wish = IsWish(g.Start), Slip = slips.Where(s => s.At >= g.Left.Start && s.At < Math.Max(g.Right.End, g.End)).Select(s => ((string, string)?)(s.Typed, s.Read)).FirstOrDefault() })
                .Concat(asides.DistinctBy(n => approved.LastIndexOfAny([' ', '\t', '\r', '\n'], n.Start)).Select(n => new WingRequestReading(WordsAt(n), WingNumberUse.NotChecked, null, WingLimitRelation.About, [n.Typed], n.Unused, UnitClass.Other.ToString()))).ToArray();
            return new(speeds, limits, rounding, all, all.Where(n => n.Use is WingNumberUse.NotChecked or WingNumberUse.Document).Select(n => LineAt(approved, n.Index)).Distinct().ToArray())
                { Brief = brief, Readings = readings, SpeedRange = SpeedRangeOf(), CruiseRange = CruiseRangeOf(), Wishes = WishesOf(), Quoted = quoted, QuoteOpen = quoteOpen };
        }

        private bool IsRequired(Group g) => MustWord.IsMatch(Around(g)) || Heading.Matches(text).LastOrDefault(m => m.Index < g.Start) is { } heading && LimitHeading.IsMatch(heading.Groups["name"].Value);
        private bool IsWish(int at) => Heading.Matches(text).LastOrDefault(m => m.Index < at)?.Groups["wish"].Success == true;

        /// <summary>The lines and sentences, and in one line the parts between dashes, that hold no number and are no heading.</summary>
        private string[] WishesOf()
        {
            var whole = Lines();
            // A part of a line with numbers that says a wish, or holds a word that Workbench does not know, is kept too: "small area", "ronded tips".
            var parts = Regex.Matches(WithoutQuotations(approved), @"(?:(?!(?<!\d)\s+[-–—•*]\s|\s+[-–—•*]\s+(?!\d))[^\r\n;,.!?]|(?<=\d)[.,](?=\d)|(?<=\s|^)[.,](?=\d))+").Where(m => !Later.IsMatch(m.Value) && (!HoldsNumber(m) || WishBeside(m))).Select(m => Heading.Replace(m.Value + "\n", " ").Trim(' ', '\n', '\t', '-', '–', '—', '•', '*', ':', '.', '(', ')'))
                .Where(p => p.Count(char.IsLetter) > 2 && (WishWord.IsMatch(p) || UnknownIn(Sign(Separator.Replace(p, " "))) is not null));
            return [.. whole, .. parts.Where(p => !whole.Any(w => w.Contains(p, StringComparison.Ordinal)) && !Correction.IsMatch(p)).Distinct()];
        }

        /// <summary>"Wave riding at 22 °C": the words beside the values of a part, without the names of quantities, say a wish.</summary>
        private bool WishBeside(Match m)
        {
            char[] rest = text[m.Index..(m.Index + m.Length)].ToCharArray();
            foreach (var n in numbers.Concat(asides).Where(n => n.Start >= m.Index && n.Start < m.Index + m.Length)) Array.Fill(rest, ' ', n.Start - m.Index, Math.Min(n.End, m.Index + m.Length) - n.Start);
            return WishWord.IsMatch(Regex.Replace(new string(rest), @"\b(?:front|main|rear)\s+wing\b|\bslow(?:est)?\s+speed\b", " ", Options));
        }

        private bool HoldsNumber(Match m) => numbers.Concat(asides).Any(n => n.Start >= m.Index && n.Start < m.Index + m.Length);

        private string[] Lines()
        {
            var lines = Regex.Matches(WithoutQuotations(approved), @"(?:(?![-–—•*]\s)|(?<!\s))(?:[^\r\n;.!?]|\.(?=\S))+?(?=[\r\n;!?]|\.(?:\s|$)|\s+[-–—•*]\s|$)", Options);
            return [.. lines.Where(m => !HoldsNumber(m) && !approved[m.Index..].StartsWith(LaterHeading, StringComparison.Ordinal))
                .Select(m => Heading.Replace(m.Value + "\n", " ").Trim(' ', '\n', '\t', '-', '–', '—', '•', '*', ':', '.')).Where(w => w.Count(char.IsLetter) > 2).Distinct()];
        }

        /// <summary>The ranges of a group of speeds, each with the words that can name it. "10 to 20 kn or 9 kn" is one list and holds one range.</summary>
        private IEnumerable<(double Low, double High, string Name)> RangesIn(Group g)
        {
            for (int k = 0; k < g.Joints.Count; k++)
            {
                if (!g.Joints[k] || k > 0 && g.Joints[k - 1] || k + 1 < g.Joints.Count && g.Joints[k + 1]) continue;
                var (a, b) = (g.Members[k].Typed, g.Members[k + 1].Typed);
                string name = g.Joints.Count == 1 ? Naming(g) : k == 0 ? Work(g.Left.Start, g.Left.End) : k + 1 == g.Joints.Count ? Work(g.Right.Start, g.Right.End) : "";
                yield return (Math.Min(a, b), Math.Max(a, b), name);
            }
        }

        private WingSpeedRange? SpeedRangeOf()
        {
            var own = groups.Where(g => g.Unused is null && g.Members[0].Use == WingNumberUse.Speed).ToArray();
            var ranges = own.SelectMany(RangesIn).ToArray();
            bool any = ranges.Length > 0;
            // "10 to 20 kn, cruise 14 to 16 kn": the range without a name is that of the foil.
            if (ranges.Length > 1) ranges = [.. ranges.Where(r => !NamedSpeed.IsMatch(r.Name))];
            if (ranges.Length == 1) return new(ranges[0].Low, ranges[0].High);
            if (any) return null;
            double[] low = [.. own.Where(g => g.Members.Count == 1 && (g.Members[0].Plus || g.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast)).Select(g => g.Members[0].Typed).Distinct()];
            double[] high = [.. own.Where(g => g.Members.Count == 1 && IsUpper(g.Relation)).Select(g => g.Members[0].Typed).Distinct()];
            return low.Length == 1 && high.Length == 1 && low[0] < high[0] ? new(low[0], high[0]) : null;
        }

        private WingSpeedRange? CruiseRangeOf()
        {
            var cruise = groups.Where(g => g.Unused is null && g.Members[0].Use == WingNumberUse.Speed && Cruise.IsMatch(Naming(g))).ToArray();
            if (cruise.Length != 1) return null;
            if (RangesIn(cruise[0]).ToArray() is [var only] && Cruise.IsMatch(only.Name)) return new(only.Low, only.High);
            return cruise[0].Members.Count == 1 && cruise[0].Relation == WingLimitRelation.About && !cruise[0].Members[0].Plus ? new(cruise[0].Members[0].Typed, cruise[0].Members[0].Typed) : null;
        }

        /// <summary>The words that can name a speed: "top", "cruise".</summary>
        private string Naming(Group g) => g.NamedLike is { } corrected ? Naming(corrected) : g.Shared ? Work(g.Left.Start, g.Left.End) : Around(g);

        private string Around(Group g) => Work(g.Left.Start, g.Left.End) + " " + Work(g.Right.Start, g.Right.End);

        // ------------------------------------------------------------ from numbers to groups

        /// <summary>One word for each unit of a size.</summary>
        private static string Canonical(string unit)
        {
            string plain = Regex.Replace(unit, @"[\s.^]", "").Replace("²", "2", StringComparison.Ordinal);
            string size = plain.StartsWith("sq", StringComparison.Ordinal) || plain.EndsWith('2') ? "2" : "";
            string of = Regex.Replace(plain, "^square|^sq|2$", "");
            return (of.StartsWith("mil", StringComparison.Ordinal) || of == "mm" ? "mm" : of.StartsWith('c') ? "cm" : of.StartsWith('f') ? "ft" : of.StartsWith('i') || of == "″" ? "in" : "m") + size;
        }

        private static Number NumberOf(Match m)
        {
            bool broken = !double.TryParse(m.Groups["n"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value);
            if (broken && ValueOf(m.Groups["n"].Value) is { } said) (broken, value) = (false, said);
            var unit = broken ? UnitClass.Other : m.Groups["area"].Success ? UnitClass.Area : m.Groups["length"].Success ? UnitClass.Length : m.Groups["speed"].Success ? UnitClass.Speed
                : m.Groups["mass"].Success ? UnitClass.Mass : m.Groups["temp"].Success ? UnitClass.Temperature : m.Groups["angle"].Success ? UnitClass.Angle
                : m.Groups["pct"].Success ? UnitClass.Percent : m.Groups["other"].Success ? UnitClass.Other : UnitClass.None;
            return new(m, value, unit, (m.Groups["area"].Success ? m.Groups["area"] : m.Groups["length"].Success ? m.Groups["length"] : m.Groups["speed"].Success ? m.Groups["speed"] : m.Groups["mass"]).Value.ToLowerInvariant() is var written && (m.Groups["area"].Success || m.Groups["length"].Success) ? Canonical(written) : written);
        }

        private List<Group> GroupsOf(List<Number> own, int start, int end)
        {
            var made = new List<Group>();
            for (int i = 0; i < own.Count;)
            {
                var members = new List<Number> { own[i] };
                string before = Work(made.Count == 0 ? start : made[^1].End, own[i].Start);
                bool between = Regex.IsMatch(before, @"\b(?:between|from)\s*$", Options);
                // A number behind the name of another thing ("AR 9, 10 to 20 kn") begins no list of speeds.
                // In "80 kg rider, 12 and 16 kn" the name belongs to the value before it.
                bool labelled = LastName(made.Count == 0 ? before : before[(before.LastIndexOf(',') + 1)..]) is { } name && name is not (Role.Speed or Role.Wind or Role.Cavitation);
                var joints = new List<bool>();
                bool slashed = false;
                while (i + 1 < own.Count && Joint.Match(text[own[i].End..own[i + 1].Start]) is { Success: true } joint)
                {
                    var (a, b) = (own[i], own[i + 1]);
                    bool isRange = joint.Groups["range"].Success || between && members.Count == 1 && joint.Value.Trim().Equals("and", StringComparison.OrdinalIgnoreCase);
                    bool comma = joint.Value.Contains(',');
                    // "9,10 to 20 kn": what stands with an unsettled number is not settled either.
                    if (!comma && (unsettled.Contains(a.Start) || unsettled.Contains(b.Start))) { joints.Add(isRange); members.Add(b); i++; continue; }
                    var ahead = b.Unit == UnitClass.None ? UnitAhead(own, i + 1) : b.Unit;
                    if (a.Unit != ahead && a.Unit != UnitClass.None && ahead != UnitClass.None) break;
                    // "84 kg / 185 lb": one value in two units, and no list.
                    if (joint.Value.Trim() == "/" && members.Count == 1 && a.Unit != UnitClass.None && a.Unit == b.Unit && a.UnitText != b.UnitText) break;
                    // "0.95 m to 3 stations": the 3 counts something.
                    if (a.Unit != UnitClass.None && ahead == UnitClass.None && Counted.Match(Work(b.End, end)) is { Success: true } thing && (UnknownIn(thing.Value) is not null || RolesIn(thing.Value).Count > 0)) break;
                    if (comma && labelled || !isRange && labelled && a.Unit == UnitClass.None && b.Unit != UnitClass.None) break;
                    // Only speeds are listed with commas. "Span 950 mm, 115 mm root" are two things.
                    if (comma && ahead != UnitClass.Speed) break;
                    // "6/12, 15 kn" is a date and a speed. "June 15, 10 to 20 kn" begins no list either.
                    if (comma && (slashed || i + 2 < own.Count && !joints.Contains(true) && Joint.Match(text[b.End..own[i + 2].Start]).Groups["range"].Success)) break;
                    // "0.3 m and 6/12/2027": the date begins a group of its own.
                    if (!joint.Value.Contains('/') && i + 2 < own.Count && text[b.End..own[i + 2].Start].Trim() == "/") break;
                    slashed |= joint.Value.Contains('/');
                    joints.Add(isRange);
                    members.Add(b);
                    i++;
                }
                i++;
                // "6/12/2027": a date or a fraction. It is named, and it takes no name from its neighbours.
                if (slashed && members.All(n => n.Unit == UnitClass.None)) { asides.AddRange(members); continue; }
                // An end without a unit takes that of the others.
                if (members.FirstOrDefault(n => n.Unit != UnitClass.None) is { } known)
                {
                    foreach (var n in members.Where(n => n.Unit == UnitClass.None)) (n.Unit, n.UnitText, n.Borrowed) = (known.Unit, known.UnitText, true);
                }
                made.Add(new(members, joints, start, end) { Between = between });
            }
            return made;
        }

        private UnitClass UnitAhead(List<Number> own, int i)
        {
            while (own[i].Unit == UnitClass.None && i + 1 < own.Count && Joint.IsMatch(text[own[i].End..own[i + 1].Start])) i++;
            return own[i].Unit;
        }

        // ------------------------------------------------------------ the words that belong to a group

        private void Surround(List<Group> made, int start, int end)
        {
            for (int i = 0; i < made.Count; i++)
            {
                int from = i == 0 ? start : made[i - 1].End;
                string gap = Work(from, made[i].Start);
                var cuts = Separator.Matches(gap).ToArray();
                if (i == 0) made[i].Left = (cuts.Length == 0 ? from : from + cuts[^1].Index + cuts[^1].Length, made[i].Start);
                else if (cuts.Length > 0)
                {
                    made[i - 1].Right = (from, from + cuts[0].Index);
                    made[i].Left = (from + cuts[^1].Index + cuts[^1].Length, made[i].Start);
                }
                else if (WeakSeparator.Match(gap) is { Success: true } weak && EndsHere(made[i - 1], gap[..weak.Index]))
                {
                    // All words from there on stand before the second value, so each of them must be known.
                    made[i - 1].Right = (from, from + weak.Index);
                    made[i].Left = made[i - 1].Place = (from + weak.Index, made[i].Start);
                }
                else Share(made, i, from, gap, i + 1 < made.Count ? made[i + 1].Start : end);
                made[i].Before = i == 0 ? start : made[i - 1].Right.End;
                if (i == made.Count - 1)
                {
                    var behind = Separator.Match(Work(made[i].End, end));
                    made[i].Right = (made[i].End, behind.Success ? made[i].End + behind.Index : end);
                }
                Carry(made, i, from, gap, cuts, end);
            }
            for (int i = 0; i < made.Count; i++)
                if (SignBehind.Match(Work(made[i].Right.End, i + 1 < made.Count ? made[i + 1].Start + 1 : end)) is { Success: true } sign)
                    made[i].Right = (made[i].Right.Start, made[i].Right.End + sign.Length);
            for (int i = 0; i < made.Count; i++) Split(made, i);
            // "15 kn +/- 2 kn": the second is no value of its own.
            for (int i = 0; i < made.Count; i++)
            {
                if (!PlusMinus.IsMatch(text[start..made[i].Start])) continue;
                // "950 ± 10 mm": the centre is the value, with the unit of the tolerance, and the words behind belong to it.
                if (i > 0 && made[i - 1] is { Unused: null } centre && centre.Unit == UnitClass.None) foreach (var n in centre.Members) (n.Unit, n.UnitText, n.Borrowed) = (made[i].Unit, made[i].Members[0].UnitText, true);
                if (i > 0) (made[i - 1].Right, made[i - 1].Unused) = (made[i].Right, null);
                made[i].Unused = new(WingUnusedCause.Tolerance);
            }
        }

        /// <summary>True when the words behind a value are known and name nothing, or name its own thing: "90 kg rider".</summary>
        private bool EndsHere(Group g, string words)
        {
            var roles = RolesIn(words);
            return !words.Any(IsSign) && UnknownIn(words) is null && (roles.Count == 0 || roles.All(r => Fits(r, g.Unit)) && g.Unit != UnitClass.Speed && RolesIn(Work(g.Left.Start, g.Left.End)).Count == 0);
        }

        private static bool Fits(Role role, UnitClass unit) => unit switch
        {
            UnitClass.Mass => role is Role.Rider or Role.Kit, UnitClass.Speed => role is Role.Speed or Role.Wind or Role.Cavitation, UnitClass.Area => role is Role.Area,
            UnitClass.Length => role is Role.Span or Role.TipChord or Role.RootChord or Role.Radius or Role.Depth or Role.Part or Role.Waves, UnitClass.Percent => role is Role.TipChord or Role.Thickness,
            UnitClass.None => role is Role.AspectRatio, UnitClass.Temperature => role is Role.Water, _ => false
        };

        /// <summary>No comma or "and" between two values: the words belong to the one that needs their name. Else to neither.</summary>
        private void Share(List<Group> made, int i, int from, string gap, int nextStart)
        {
            var (a, b) = (made[i - 1], made[i]);
            var between = RolesIn(gap);
            // "15 1/2 kn", "1 900 cm²": nobody can tell whether these are one number or two.
            if (gap.Trim().Length == 0 && a.Unit == UnitClass.None && RolesIn(Work(a.Left.Start, a.Left.End)).Count == 0)
            { a.Right = (from, from); b.Left = (from, b.Start); a.Unused = b.Unused = new(WingUnusedCause.Conflict); return; }
            // "17 kn gusts tip chord 18 mm": whoever owns the rest, a wind beside a speed makes it a wind.
            if (between.Contains(Role.Wind)) foreach (var g in new[] { a, b }) if (g.Unit == UnitClass.Speed) g.Inherited = Role.Wind;
            // "93 kg wingspan of 1056 mm": a name that fits one of the two units only belongs to that value.
            if (between.Count > 0 && !gap.Any(IsSign) && between.All(r => Fits(r, b.Unit) && !Fits(r, a.Unit))) { a.Right = (from, from); b.Left = (from, b.Start); return; }
            // "Not less than 900 mm nor more than 950 mm": the second comparison is the other end.
            if (between.Count == 0 && Regex.IsMatch(gap, $@"^\s*[{Below}-{AtLeastNot}]+\s*$") && Work(a.Left.Start, a.Left.End).LastOrDefault(IsSign) is var first and not '\0' && IsUpper(RelationOf(first)) != IsUpper(RelationOf(gap.First(IsSign))))
            { a.Right = (from, from); b.Left = (from, b.Start); return; }
            // "From 8.5 to at most 11": the first is the lower end.
            if (between.Count == 0 && a.Members.Count == 1 && Regex.IsMatch(gap, $@"^\s*to\s*[{Below}-{AtLeastNot}]+\s*$", Options) && IsUpper(RelationOf(gap.First(IsSign))) && !Work(a.Left.Start, a.Left.End).Any(IsSign))
            {
                a.Right = (from, from); b.Left = (from + gap.TakeWhile(c => !IsSign(c)).Count(), b.Start); a.Relation = WingLimitRelation.AtLeast;
                return;
            }
            bool named = RolesIn(Work(a.Left.Start, a.Left.End)).Count > 0;
            string behind = Work(b.End, nextStart);
            if (Separator.Match(behind) is { Success: true } cut) behind = behind[..cut.Index];
            if (WeakSeparator.Match(behind) is { Success: true } where) behind = behind[..where.Index];
            bool nextNamed = RolesIn(behind).Count > 0;
            bool sign = gap.Any(IsSign);
            if (RolesIn(gap).Count == 0 && !sign || named && !nextNamed && RolesIn(gap).Count > 0 && !Regex.IsMatch(gap, $@"^\s*[{Below}-{AtLeastNot}]")) { a.Right = (from, from); b.Left = (from, b.Start); }
            else if (!named && nextNamed && !sign)
            {
                a.Shared = true; a.Right = (from, b.Start); b.Left = (b.Start, b.Start);
                // An unknown word between two values can turn either.
                if (UnknownIn(gap) is { } odd) b.Unused = new(WingUnusedCause.UnknownWord, odd);
            }
            else { a.Right = (from, b.Start); b.Left = (from, b.Start); a.Unused = b.Unused = new(WingUnusedCause.Conflict); }
        }

        /// <summary>What reaches a value from outside its own clause: a word that turns it away, a wind in brackets, a name before a comma.</summary>
        private void Carry(List<Group> made, int i, int from, string gap, Match[] cuts, int end)
        {
            var g = made[i];
            int but = gap.LastIndexOf("but", StringComparison.OrdinalIgnoreCase);
            g.Blocked = Blocker.IsMatch(but >= 0 ? gap[but..] : gap) || AnythingBut.IsMatch(gap);
            string first = cuts.Length > 0 ? cuts[0].Value.ToLowerInvariant() : "";
            if (i > 0 && first is "or" or "nor" or "and" && gap[..cuts[0].Index].Trim().Length == 0 && (made[i - 1].Blocked && !gap.Any(c => c is AtMostNot or AtLeastNot) || HasNegation(made[i - 1]) && !gap.Any(IsSign) && RolesIn(gap).Count == 0)) g.Blocked = true;
            string own = Work(g.Left.Start, g.Left.End);
            if (RolesIn(own).Count == 0 && cuts.Length > 0)
            {
                // "Span, at most 950 mm" and "wind (average) 13 kn": the name stands before the separator, and every word after it is known.
                // In a list that stands in one line the name belongs to the part between two dashes.
                string earlier = gap[..cuts[^1].Index];
                bool begins = i == 0;
                if (Bullet.Matches(earlier).LastOrDefault() is { } dash) (earlier, begins) = (earlier[(dash.Index + dash.Length)..], true);
                if (LastName(earlier) is { } role && (g.Unit == UnitClass.Speed || role is not (Role.Wind or Role.Cavitation)) && (role is Role.Wind or Role.Cavitation || begins && UnknownIn(Separator.Replace(earlier, " ")) is null)) g.Inherited = role;
            }
            string rest = i + 1 < made.Count ? Work(g.End, made[i + 1].Start) : Work(g.End, end);
            if (i + 1 >= made.Count && OnlyBlocker.IsMatch(rest)) g.Blocked = true;
            if (Regex.Match(rest, @"^\s*\(([^)]*)\)") is { Success: true } bracket)
            {
                g.Blocked |= Blocker.IsMatch(bracket.Groups[1].Value);
                if (RolesIn(bracket.Groups[1].Value).Contains(Role.Wind)) g.Inherited = Role.Wind;
            }
        }

        /// <summary>
        /// A value belongs to the thing that was named last before it, across a comma, until the front wing is named: "board, area
        /// 900 cm²" is no area of the front wing. Behind a comma a thing owns a value that has no name of its own: "18 kn, wind".
        /// </summary>
        private void Belong(List<Group> made, int start, int end, string? heading)
        {
            Thing? standing = heading is null ? null : LastThing(heading, out _);
            for (int i = 0; i < made.Count; i++)
            {
                var g = made[i];
                // From the value before: in "80 kg board, area 900 cm²" the board can own both.
                int from = i == 0 ? start : made[i - 1].End;
                string own = Work(g.Left.Start, g.Left.End), right = Work(g.Right.Start, g.Right.End);
                var named = RolesIn(own + " " + right);
                var thing = LastThing(Work(from, g.Left.End), out int at);
                bool direct = thing is not null && from + at >= g.Left.Start;
                if (LastThing(right, out _) is { } behind && thing is null or Thing.Front && LastThing(right, out _) is { } same and not Thing.Front) (thing, direct, at) = (same, false, -1);
                thing ??= standing;
                if (thing is null && !named.Any(r => Fits(r, g.Unit)))
                {
                    string tail = Work(g.Right.End, i + 1 < made.Count ? made[i + 1].Left.Start : end);
                    if (Regex.Match(tail, @"^\s*[,(]\s*([^,()]*)") is { Success: true } next) thing = LastThing(next.Groups[1].Value, out _);
                    if (thing is not null and not Thing.Front && Owns(thing.Value, g.Unit, named)) { Give(g, thing.Value); }
                    continue;
                }
                if (thing is Thing.Front) standing = null;
                if (thing is null or Thing.Front) continue;
                // "Wind speed, 27 kn cruise at 16 kn": a name between two values does not take the first one from the wind.
                // "25 kn of wind, speed 18 kn" and "85 cm mast, root chord 120 mm": the name went to the value before. "Wind, speed 17 kn" has none.
                if (i > 0 && at >= 0 && from + at < made[i - 1].Right.End && (thing == Thing.Wind && made[i - 1].Unit == UnitClass.Speed || thing == Thing.Mast && made[i - 1].Unit == UnitClass.Length)) at = -1;
                var mine = at >= 0 ? RolesIn(own) : named;
                if (at >= 0 && !FoilSpeed.IsMatch(own)) mine.Remove(Role.Speed);
                bool owned = Owns(thing.Value, g.Unit, mine) || thing == Thing.Mast && at >= 0 && g.Unit == UnitClass.Length && mine.Overlaps([Role.RootChord, Role.TipChord]);
                if (owned) Give(g, thing.Value);
                if (owned || direct) standing = thing;
            }

            static void Give(Group g, Thing thing)
            {
                if (thing == Thing.Wind) g.Inherited = Role.Wind;
                else if (!g.Blocked) g.Unused = new(WingUnusedCause.OtherThing, thing switch
                {
                    Thing.Tail => "tail wing", Thing.Board => "board", Thing.Mast => "mast or fuselage", Thing.HandWing => "sail, kite or hand wing", Thing.Air => "air", _ => "other person"
                });
            }
        }

        private enum Thing { Front, Tail, Board, Mast, HandWing, Wave, Wind, Air, OtherPerson }

        private static readonly (Regex Name, Thing Thing)[] Things =
        [
            (P(@"stabili[sz]ers?|stabs?|tails?|rear\s+wings?|elevators?"), Thing.Tail), (P("boards?"), Thing.Board), (P("masts?|fuselages?|fuse"), Thing.Mast),
            (P(@"hand[\s-]?wings?|wings?\s+in\s+(?:the|my)\s+hands?|sails?|kites?|para-?wings?"), Thing.HandWing), (P(@"waves?(?!\s+speeds?)|swells?|chop"), Thing.Wave),
            (P(@"waves?\s+speeds?|winds?|wind-?speeds?|gusts?|gusting|gusty|breezes?|gales?|storms?|squalls?|currents?|tides?"), Thing.Wind), (P("air"), Thing.Air),
            (P("wife|husband|partner|friends?|sons?|daughters?|brothers?|sisters?|kids?|child|children|girlfriend|boyfriend"), Thing.OtherPerson),
            (P(@"(?:wing|wind|surf|kite|hydro|wake)?-?foil(?:s|ing)?|wings?|riders?|pilot|water|sea|ocean|lake|me|i['’]?m|i"), Thing.Front)
        ];

        private static Thing? LastThing(string words, out int at)
        {
            at = -1;
            Thing? last = null;
            int end = -1;
            foreach (var (name, thing) in Things)
                foreach (Match m in name.Matches(words))
                    // "Rear wing" holds "wing": the first name of the table that covers a place counts.
                    if (m.Index + m.Length > end) (last, at, end) = (thing, m.Index, m.Index + m.Length);
            return last;
        }

        private static bool Owns(Thing thing, UnitClass unit, HashSet<Role> named) => unit switch
        {
            UnitClass.Speed => thing == Thing.Wind && !named.Contains(Role.Speed),
            UnitClass.Area => thing is Thing.Tail or Thing.Board or Thing.HandWing,
            UnitClass.Length or UnitClass.None => thing is Thing.Tail or Thing.HandWing,
            UnitClass.Percent => thing is Thing.Tail or Thing.HandWing or Thing.Mast,
            UnitClass.Temperature => thing == Thing.Air, UnitClass.Mass => thing == Thing.OtherPerson && !named.Contains(Role.Rider), _ => false
        };

        private bool HasNegation(Group g) => Work(g.Left.Start, g.Left.End).Any(c => c is AtMostNot or AtLeastNot);

        /// <summary>
        /// "Foil 11 kn and 19 kn wind": a list whose two sides name different things is two values, when a unit stands before the
        /// last joint. Without one nobody can tell where the second begins.
        /// </summary>
        private void Split(List<Group> made, int i)
        {
            var g = made[i];
            if (g.Members.Count < 2) return;
            var left = RolesIn(Work(g.Left.Start, g.Left.End));
            var right = RolesIn(Work(g.Right.Start, g.Right.End));
            left.Remove(Role.Water); right.Remove(Role.Water);
            // "10 to 20 kn, 25 kn of wind": a range, and then one value of another kind.
            bool apart = left.Count == 0 && right.Overlaps([Role.Wind, Role.Cavitation]) && g.Joints.Count > 1 && g.Joints[^2] && !g.Joints[^1] && !g.Members[^2].Borrowed;
            if (!apart && (left.Count == 0 || right.Count == 0 || left.Overlaps(right))) return;
            if (g.Joints[^1] || g.Members[^2].Borrowed) { g.Unused = new(WingUnusedCause.Conflict); return; }
            var last = new Group([g.Members[^1]], [], g.SentenceSpan.Start, g.SentenceSpan.End)
                { Left = (g.Members[^1].Start, g.Members[^1].Start), Right = g.Right, Before = g.Members[^1].Start, Blocked = g.Blocked };
            g.Members.RemoveAt(g.Members.Count - 1);
            g.Joints.RemoveAt(g.Joints.Count - 1);
            g.Right = (g.End, g.End);
            made.Insert(i + 1, last);
        }

        // ------------------------------------------------------------ one rule: every word is known, or the value is not used

        private void Understand(Group g)
        {
            if (g.Unused is not null) return;
            if (g.Members.Any(n => unsettled.Contains(n.Start))) { g.Unused = new(WingUnusedCause.Notation); return; }
            string left = Work(g.Left.Start, g.Left.End), right = Work(g.Right.Start, g.Right.End);
            var roles = RolesIn(left);
            roles.UnionWith(RolesIn(right));
            if (roles.Contains(Role.Wind) || g.Inherited == Role.Wind) { g.Unused = new(WingUnusedCause.Wind); return; }
            if (g.Blocked) { g.Unused = new(WingUnusedCause.TurnedAway, Blocker.Match(Work(g.SentenceSpan.Start, g.SentenceSpan.End)) is { Success: true } word ? word.Value : null); return; }
            // Behind the value, words after "in" or "at" say where or when. No surroundings change a mass or a size: "a 90 kg rider in
            // the bay". They do change a speed: "17 kn in a gale". There only a name with a capital is let through: "in Maui".
            var place = WeakSeparator.Match(right);
            string near = place.Success ? right[..place.Index] : right;
            string where = (place.Success ? right[place.Index..] : "") + Work(g.Place.Start, g.Place.End);
            string? behind = g.Unit is UnitClass.Mass or UnitClass.Length or UnitClass.Area or UnitClass.None or UnitClass.Percent ? null
                : UnknownIn(Regex.Replace(where, @"(?<=\b(?-i:in|at|on|during|into)\s+(?:(?-i:the)\s+)?)(?-i:\p{Lu}\p{Ll}+(?:\s+\p{Lu}\p{Ll}+)*)\b", m => new string(' ', m.Length), Options));
            if ((UnknownIn(left) ?? UnknownIn(near) ?? behind) is { } unknown) { g.Unused = new(WingUnusedCause.UnknownWord, unknown); return; }
            var signs = (left + right).Where(IsSign).Distinct().Select(RelationOf).Distinct().ToArray();
            if (g.Members.Any(n => n.Plus)) signs = [.. signs.Append(WingLimitRelation.AtLeast).Distinct()];
            bool upper = signs.Any(IsUpper), lower = signs.Any(s => !IsUpper(s));
            if (upper && lower) { g.Unused = new(WingUnusedCause.Conflict); return; }
            // "900 to 950 mm max" says the upper end twice. Any other comparison beside a range or a list has no one reading.
            bool twice = g.Range && upper && !left.Any(IsSign);
            if (signs.Length > 0 && g.Members.Count > 1 && !twice && !g.Members.Any(n => n.Plus)) { g.Unused = new(WingUnusedCause.Conflict); return; }
            if (!twice && signs.Length > 0 && g.Members.Count == 1) g.Relation = signs.Contains(WingLimitRelation.Below) ? WingLimitRelation.Below : signs.Contains(WingLimitRelation.Above) ? WingLimitRelation.Above : signs[0];
        }

        /// <summary>"AR above 8.5 but no more than 11", "span above 900 but under 950 mm": the second value takes the name, and either the unit, of the other.</summary>
        private void Continue()
        {
            for (int i = 0; i + 1 < groups.Count; i++)
            {
                var (a, b) = (groups[i], groups[i + 1]);
                if (a.Unused is not null || b.Unused is not null || a.SentenceSpan != b.SentenceSpan || a.Members.Count != 1 || b.Members.Count != 1 || b.Relation == WingLimitRelation.About) continue;
                var (x, y) = (a.Members[0], b.Members[0]);
                if (x.Unit != y.Unit && x.Unit != UnitClass.None && y.Unit != UnitClass.None) continue;
                var (mine, next) = (NameOf(a), NameOf(b));
                // A bound without a name belongs to the quantity before it. A name behind both ("above 900 and under 950 mm span") serves both,
                // and one that stands before the second value begins another quantity: "no more than 11, tip chord less than 20 %".
                bool behind = RolesIn(Work(b.Left.Start, b.Left.End)).Count == 0;
                var name = next.Count == 0 && mine.Count == 1 ? mine.First() : mine.Count == 0 && next.Count == 1 && behind ? next.First() : (Role?)null;
                if (name is null) continue;
                // An aspect ratio has no unit, so a value with one is another quantity.
                if (name == Role.AspectRatio && (x.Unit != UnitClass.None || y.Unit != UnitClass.None)) continue;
                if (mine.Count == 0) a.Inherited = name; else b.Inherited = name;
                if (name == Role.AspectRatio) continue;
                if (x.Unit == UnitClass.None) (x.Unit, x.UnitText, x.Borrowed) = (y.Unit, y.UnitText, true);
                if (y.Unit == UnitClass.None) (y.Unit, y.UnitText, y.Borrowed) = (x.Unit, x.UnitText, true);
            }
            // "Cruise 14, top 22 kn": named speeds in one list share the trailing speed unit.
            for (int i = groups.Count - 2; i >= 0; i--)
            {
                var (a, b) = (groups[i], groups[i + 1]);
                if (a.Unused is not null || b.Unused is not null || a.SentenceSpan != b.SentenceSpan || a.Unit != UnitClass.None || b.Unit != UnitClass.Speed) continue;
                if (!Joint.Match(text[a.Right.End..b.Left.Start]).Groups["list"].Success) continue;
                if (!SpeedLead.IsMatch(Work(a.Left.Start, a.Left.End)) || !SpeedLead.IsMatch(Work(b.Left.Start, b.Left.End)) || Word.IsMatch(Work(a.Right.Start, a.Right.End))) continue;
                if (!NameOf(a).SetEquals([Role.Speed]) || RolesIn(Around(a)).Contains(Role.Water) || !NameOf(b).SetEquals([Role.Speed])) continue;
                foreach (var n in a.Members) (n.Unit, n.UnitText, n.Borrowed) = (b.Unit, b.Members[0].UnitText, true);
            }
        }

        /// <summary>The name of a value: its own, or the one that it has taken already.</summary>
        private HashSet<Role> NameOf(Group g) => OwnRoles(g) is { Count: > 0 } own ? own : g.Inherited is { } taken ? [taken] : [];

        private HashSet<Role> OwnRoles(Group g)
        {
            var roles = RolesIn(Work(g.Left.Start, g.Left.End));
            roles.UnionWith(RolesIn(Work(g.Right.Start, g.Right.End)));
            roles.Remove(Role.Water);
            if (roles.Count > 1) roles.Remove(Role.Waves);
            return roles;
        }

        /// <summary>Whose value it is, from the names beside it. The reading of a value and the correction of one both ask here, and nowhere else.</summary>
        private static void Owner(HashSet<Role> roles, UnitClass unit, string words, double typed)
        {
            // A mass or an area names its thing by the unit, and "foil" or "wing" beside it is no speed.
            if (unit is not UnitClass.Speed) roles.Remove(Role.Speed);
            else if (roles.Contains(Role.Speed)) roles.Remove(Role.Kit);   // "board speed"
            // "Tip" and "waves" matter beside a length alone: "tip 20 mm" and "waves 2 m" are no span.
            if (unit != UnitClass.Length) roles.ExceptWith([Role.Part, Role.Waves]);
            if (roles.Contains(Role.Radius)) roles.Remove(Role.Part);
            // "Board and hand wing 8 kg", "a 90 kg rider with a hand wing": beside another load, or with a mass that no hand wing has, it owns nothing.
            if (unit == UnitClass.Mass && (roles.Count > 1 || typed >= 25)) roles.Remove(Role.HandWing);
            // "My weight": without another load the weight is that of the rider. No rider weighs under 25 kg.
            if (unit == UnitClass.Mass && roles.Count == 0 && typed >= 25 && Weight.IsMatch(words)) roles.Add(Role.Rider);
        }

        /// <summary>The fact that a used value is, in the terms of its names. Null for a value that is no fact of the wing.</summary>
        private static Role? FactOf(Group g) => g.Field switch
        {
            WingBriefField.RiderMass => Role.Rider, WingBriefField.KitMass => Role.Kit, WingBriefField.Depth => Role.Depth, WingBriefField.RootThickness => Role.Thickness,
            WingBriefField.WaterTemperature => Role.Water, WingBriefField.Cavitation => Role.Cavitation,
            _ => g.Members[0].Use == WingNumberUse.Speed ? Role.Speed : g.Members[0].Limit switch
            {
                WingLimitKind.Span => Role.Span, WingLimitKind.Area => Role.Area, WingLimitKind.AspectRatio => Role.AspectRatio, WingLimitKind.RootChord => Role.RootChord,
                WingLimitKind.TipChord or WingLimitKind.TipChordRatio => Role.TipChord, _ => null
            }
        };

        /// <summary>
        /// The quantity that a later value means: the fact that the reader made of it, or the name beside it, or the one name that stands between
        /// the last value and this one ("the span was wrong, it is 900 mm"). Empty when no owner is named. A thing that is no part of the wing is an owner too.
        /// </summary>
        private HashSet<Role> MeantBy(Group g, string between, out string? speed)
        {
            speed = SpeedName(g) ?? (g.Unit == UnitClass.Speed && NamedSpeed.Match(between) is { Success: true } m ? m.Value[..3].ToLowerInvariant() : null);
            HashSet<Role> Known(HashSet<Role> roles, string words)
            {
                roles.Remove(Role.Water);
                Owner(roles, g.Unit, words, g.Members[0].Typed);
                roles.Remove(Role.Part);   // "It is 900 mm. Rounded tips" names a part and no quantity.
                return roles;
            }
            var near = Known(RolesIn(between), between);
            if (LastThing(between, out _) is { } thing && Owns(thing, g.Unit, near)) return [thing == Thing.Wind ? Role.Wind : Role.Other];
            if (near.Count > 0) return near;
            if (g.Unit == UnitClass.Temperature) return [Role.Water];
            if (g.Unused is null && FactOf(g) is { } fact) return [fact];
            return Known(OwnRoles(g), Around(g));
        }

        private void Assign(Group g)
        {
            var roles = OwnRoles(g);
            if (roles.Count == 0 && g.Inherited is { } from and not Role.Water) roles.Add(from);
            bool Only(params Role[] allowed) => roles.All(r => allowed.Contains(r));
            void All(WingNumberUse use, WingLimitKind? kind = null) { foreach (var n in g.Members) (n.Use, n.Limit) = (use, kind); }
            void Skip(WingUnusedCause cause) => g.Unused = new(cause);
            // "Water 19 degrees" is a temperature. A bare degree beside anything else is an angle.
            if (g.Unit == UnitClass.Angle && RolesIn(Around(g)).Contains(Role.Water)) foreach (var n in g.Members) n.Unit = UnitClass.Temperature;
            Owner(roles, g.Unit, Around(g), g.Members[0].Typed);
            if (g.Unit == UnitClass.Mass && Me.IsMatch(Around(g))) roles.Add(Role.Rider);
            // "Span 37 in the bay": the "in" can be inches, so no unit is filled in.
            if (g.Unit == UnitClass.None && roles.Count == 1 && !Regex.IsMatch(text[g.End..], @"\A\s*in\b", Options)) OnlyUnit(g, roles.First());
            switch (g.Unit)
            {
                case UnitClass.Speed when Only(Role.Speed, Role.Cavitation) && roles.Contains(Role.Cavitation):
                    if (g.Members.Count > 1) { Skip(WingUnusedCause.TwoValues); break; }
                    All(WingNumberUse.Document); g.Field = WingBriefField.Cavitation; break;
                case UnitClass.Speed when Only(Role.Speed): All(WingNumberUse.Speed); break;
                case UnitClass.Length when roles.Count == 1 && roles.First() is Role.Span or Role.TipChord or Role.RootChord or Role.Radius or Role.Depth:
                    var role = roles.First();
                    if (g.Members.Count > 2 || g.Members.Count == 2 && !g.Range) { Skip(WingUnusedCause.TwoValues); break; }
                    // "115 to 20 mm" can be a change along the wing, and nobody means 950 m in "between 950 and 1 m".
                    if (g.Range && Metres(g.Members[0]) > Metres(g.Members[1]) && (!g.Between || g.Members.Any(n => n.Borrowed))) { Skip(WingUnusedCause.Conflict); break; }
                    if (role == Role.Radius) { if (IsUpper(g.Relation)) Skip(WingUnusedCause.UpperRadius); break; }
                    if (role == Role.Depth) { if (g.Range) { Skip(WingUnusedCause.TwoValues); break; } All(WingNumberUse.Document); g.Field = WingBriefField.Depth; break; }
                    All(WingNumberUse.Limit, role == Role.Span ? WingLimitKind.Span : role == Role.TipChord ? WingLimitKind.TipChord : WingLimitKind.RootChord); break;
                case UnitClass.Area when Only(Role.Area, Role.Kit):
                    if (g.Members.Count > 2 || g.Members.Count == 2 && !g.Range) { Skip(WingUnusedCause.TwoValues); break; }
                    // Five square metres are the wing in the hands of the rider.
                    if (roles.Count == 0 && g.Members.Any(n => Shown(WingLimitKind.Area, n) > 10_000)) { Skip(WingUnusedCause.OtherThing); break; }
                    if (g.Range && Shown(WingLimitKind.Area, g.Members[0]) > Shown(WingLimitKind.Area, g.Members[1]) && (!g.Between || g.Members.Any(n => n.Borrowed))) { Skip(WingUnusedCause.Conflict); break; }
                    All(WingNumberUse.Limit, WingLimitKind.Area); break;
                case UnitClass.Percent when roles.SetEquals([Role.TipChord]):
                    if (g.Members.Count == 2 && !g.Range || g.Range && g.Members[0].Typed > g.Members[1].Typed && !g.Between || g.Members.Count > 2) { Skip(WingUnusedCause.TwoValues); break; }
                    All(WingNumberUse.Limit, WingLimitKind.TipChordRatio); break;
                case UnitClass.Percent when roles.SetEquals([Role.Thickness]):
                    if (g.Members.Count > 1) { Skip(WingUnusedCause.TwoValues); break; }
                    All(WingNumberUse.Document); g.Field = WingBriefField.RootThickness; break;
                case UnitClass.None when roles.SetEquals([Role.AspectRatio]):
                    if (g.Members.Count == 2 && !g.Range || g.Range && g.Members[0].Typed > g.Members[1].Typed && !g.Between || g.Members.Count > 2) { Skip(WingUnusedCause.TwoValues); break; }
                    All(WingNumberUse.Limit, WingLimitKind.AspectRatio); break;
                case UnitClass.Mass:
                    if (g.Members.Count > 1) { Skip(WingUnusedCause.TwoValues); break; }
                    // "Rider and kit 98 kg" is a sum, and 5 kg with no name is no rider.
                    var named = RolesIn(Work(g.Before, g.Left.End));
                    if (roles.Count > 1 || !Only(Role.Rider, Role.Kit) || named.Contains(Role.Rider) && named.Contains(Role.Kit)) { Skip(WingUnusedCause.Conflict); break; }
                    // assume: board, wing and gear weigh 40 kg at most. If wrong, a real mass is named with its words and asked about.
                    if (roles.Contains(Role.Kit) && g.Members[0].Typed > 40) { Skip(WingUnusedCause.Conflict); break; }
                    if (roles.Count == 0 && g.Members[0].Typed < 25) { Skip(WingUnusedCause.NoQuantity); break; }
                    All(WingNumberUse.LoadOrWater); g.Field = roles.Contains(Role.Kit) ? WingBriefField.KitMass : WingBriefField.RiderMass; break;
                case UnitClass.Temperature when roles.Count == 0 && g.Members.Count == 1: All(WingNumberUse.LoadOrWater); g.Field = WingBriefField.WaterTemperature; break;
                case UnitClass.None: Skip(roles.Count == 0 ? WingUnusedCause.NoUnit : roles.Contains(Role.Other) ? WingUnusedCause.OtherThing : WingUnusedCause.NoUnit); break;
                case UnitClass.Other or UnitClass.Angle: Skip(WingUnusedCause.OtherThing); break;
                default: Skip(roles.Count == 0 ? WingUnusedCause.NoQuantity : roles.Overlaps([Role.Other, Role.HandWing, Role.Part, Role.Waves]) ? WingUnusedCause.OtherThing : WingUnusedCause.Conflict); break;
            }
        }

        /// <summary>
        /// "Span of ~950": without a unit the value is used only when one unit alone gives a size that a wing has. 950 cm and 950 m
        /// are none. This follows from the table of ranges. Where two units fit, or none, the value stays without one.
        /// </summary>
        private static void OnlyUnit(Group g, Role role)
        {
            WingLimitKind? kind = role switch { Role.Span => WingLimitKind.Span, Role.RootChord => WingLimitKind.RootChord, Role.TipChord => WingLimitKind.TipChord, Role.Area => WingLimitKind.Area, _ => null };
            if (kind is null) return;
            var range = Ranges.Single(r => r.Limit == kind);
            string[] units = kind == WingLimitKind.Area ? ["cm2", "m2"] : ["mm", "cm", "m"];
            var fits = units.Where(unit => g.Members.All(n => Shown(kind.Value, n, unit) is var v && v >= range.Min && v <= range.Max)).ToArray();
            if (fits.Length != 1) return;
            g.UnitFilled = true;
            foreach (var n in g.Members) (n.Unit, n.UnitText, n.Borrowed) = (kind == WingLimitKind.Area ? UnitClass.Area : UnitClass.Length, fits[0], true);
        }

        /// <summary>"600 to 800+ cm²" has no upper end, so it is no range.</summary>
        private static bool OpenRange(Group g) => g.Range && g.Members[0].Limit is not null && g.Members.Any(n => n.Plus);

        /// <summary>Two values for one quantity are both named and none is chosen. A lower and an upper limit are not two values.</summary>
        private static void Drop(IEnumerable<Group> all, WingUnusedCause cause = WingUnusedCause.TwoValues)
        {
            foreach (var g in all)
            {
                g.Unused = new(cause);
                foreach (var n in g.Members) (n.Use, n.Limit) = (WingNumberUse.NotChecked, null);
            }
        }

        /// <summary>"950 mm (37.4 in)", "84 kg / 185 lb": the value before, in another unit. It is named and it changes nothing.</summary>
        private void InOtherUnits()
        {
            for (int i = 1; i < groups.Count; i++)
            {
                var (a, b) = (groups[i - 1], groups[i]);
                if (a.Unused is not null || b.Unused is not null || a.Members.Count != 1 || b.Members.Count != 1 || a.Unit != b.Unit || a.Members[0].UnitText == b.Members[0].UnitText) continue;
                if (!Regex.IsMatch(text[a.End..b.Start], @"^\s*[(/|=]\s*$")) continue;
                double Size(Group g) => g.Unit == UnitClass.Length ? Metres(g.Members[0]) : g.Unit == UnitClass.Area ? Shown(WingLimitKind.Area, g.Members[0]) : g.Members[0].Typed;
                if (Math.Abs(Size(b) / Size(a) - 1) < 0.015) Drop([b], WingUnusedCause.SameValue);
            }
        }

        /// <summary>"Span under 950 mm, sorry, 900": the first value behind a correction takes the name, the unit and the direction of the value that it corrects.</summary>
        private void Correct()
        {
            foreach (int at in corrections)
            {
                var g = groups.Where(g => g.Start > at).MinBy(g => g.Start);
                if (g is null || g.Unused is not null || OwnRoles(g).Count > 0) continue;
                var before = groups.Where(b => b.End <= at && b.Unused is null && (g.Unit == UnitClass.None || b.Unit == g.Unit)).MaxBy(b => b.Start);
                if (before is null) continue;
                var roles = OwnRoles(before);
                if (roles.Count == 1) g.Inherited = roles.First(); else if (roles.Count == 0) g.Inherited = before.Inherited;
                if (g.Unit == UnitClass.None) foreach (var n in g.Members) (n.Unit, n.UnitText, n.Borrowed) = (before.Unit, before.Members[0].UnitText, true);
                if (g.Relation == WingLimitRelation.About && g.Members.Count == 1 && before.Members.Count == 1) g.Relation = before.Relation;
                if (g.Unit != UnitClass.Speed) continue;
                // One of several speeds is corrected, and it keeps its name.
                g.NamedLike = before;
                Drop([before], WingUnusedCause.Replaced);
            }
        }

        /// <summary>
        /// The Studio keeps the words that a person adds later behind a heading of its own. They replace the same quantity in the
        /// earlier words, which is then named. An end of a range beside the other end, a named speed, and "also" add to what stands.
        /// </summary>
        private void LaterReplaces()
        {
            int[] starts = [.. LaterPart.Matches(approved).Select(m => m.Index), .. corrections];
            if (starts.Length == 0) return;
            int Part(Group g) => starts.Count(s => s <= g.Start);
            bool Adds(Group g) => Adding.IsMatch(LineAt(approved, g.Start));
            foreach (var later in groups.Where(g => g.Unused is null && Part(g) > 0 && !Adds(g)).Reverse().ToArray())
            {
                if (later.Unused is not null || later.NamedLike is not null) continue;
                var earlier = groups.Where(g => g.Unused is null && Part(g) < Part(later));
                var n = later.Members[0];
                if (later.Field is { } field) earlier = earlier.Where(g => g.Field == field);
                else if (n.Use == WingNumberUse.Speed) earlier = earlier.Where(g => g.Members[0].Use == WingNumberUse.Speed && (SpeedName(later) is not { } name || SpeedName(g) == name));
                else if (later.Unit == UnitClass.Temperature) earlier = earlier.Where(g => g.Unit == UnitClass.Temperature);
                else if (n.Limit is { } kind) earlier = earlier.Where(g => g.Members[0].Limit == kind && !OtherEnd(kind, g, later));
                else continue;
                Drop(earlier.ToArray(), WingUnusedCause.Replaced);
            }

            bool OtherEnd(WingLimitKind kind, Group a, Group b)
            {
                if (a.Members.Count > 1 || b.Members.Count > 1 || a.Relation == WingLimitRelation.About || b.Relation == WingLimitRelation.About || IsUpper(a.Relation) == IsUpper(b.Relation)) return false;
                var (upper, lower) = IsUpper(a.Relation) ? (a, b) : (b, a);
                return Shown(kind, lower.Members[0]) <= Shown(kind, upper.Members[0]);
            }
        }

        private string? SpeedName(Group g) => g.Members.Count == 1 && NamedSpeed.Match(Naming(g)) is { Success: true } m ? m.Value[..3].ToLowerInvariant() : null;

        private void NoTwoValues()
        {
            Drop(groups.Where(g => g.Unused is null && OpenRange(g)).ToArray());
            // "84 kg (185 lb)": one value in two units. The first stands.
            foreach (var same in groups.Where(g => g.Unused is null && g.Members.Count == 1 && g.Relation == WingLimitRelation.About && (g.Field is not null || g.Members[0].Limit is not null)).GroupBy(g => (g.Field, g.Members[0].Limit)).ToArray())
            {
                double Size(Group g) => g.Members[0].Limit is { } kind ? Shown(kind, g.Members[0]) : g.Field == WingBriefField.Depth ? Metres(g.Members[0]) : g.Members[0].Typed;
                var first = same.First();
                Drop(same.Skip(1).Where(g => g.Members[0].UnitText != first.Members[0].UnitText && Math.Abs(Size(g) / Size(first) - 1) < 0.015).ToArray(), WingUnusedCause.SameValue);
            }
            foreach (var same in groups.Where(g => g.Unused is null && g.Field is not null).GroupBy(g => g.Field).ToArray())
                if (same.Select(g => g.Members[0].Typed).Distinct().Count() > 1) Drop(same);
            // "Top 18 kn. Top 22 kn": one named speed with two values.
            foreach (var same in groups.Where(g => g.Unused is null && g.Members[0].Use == WingNumberUse.Speed && SpeedName(g) is not null).GroupBy(g => (SpeedName(g), g.Relation)).ToArray())
                if (same.Select(g => g.Members[0].Typed).Distinct().Count() > 1) Drop(same);
            foreach (var kind in groups.Where(g => g.Unused is null && g.Members[0].Limit is not null).GroupBy(g => g.Members[0].Limit!.Value).ToArray())
            {
                double At(Group g, int i) => Shown(kind.Key, g.Members[i]);
                var exact = kind.Where(g => g.Relation == WingLimitRelation.About && g.Members.Count == 1).ToArray();
                if (exact.Select(g => At(g, 0)).Distinct().Count() > 1) { Drop(kind); continue; }
                var uppers = kind.Where(g => g.Members.Count == 2 || IsUpper(g.Relation)).Select(g => Math.Max(At(g, 0), At(g, g.Members.Count - 1))).ToArray();
                var lowers = kind.Where(g => g.Members.Count == 2 || g.Members.Count == 1 && g.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast).Select(g => Math.Min(At(g, 0), At(g, g.Members.Count - 1))).ToArray();
                if (uppers.Length > 0 && lowers.Length > 0 && lowers.Max() > uppers.Min()) Drop(kind);
            }
            var temperatures = groups.Where(g => g.Unused is null && g.Unit == UnitClass.Temperature).ToArray();
            if (temperatures.Select(g => g.Members[0].Typed).Distinct().Count() > 1) Drop(temperatures);
        }

        /// <summary>
        /// A second statement of a quantity with another value opens the first one too, also where the second itself is not understood
        /// ("I mistyped, it is 900 mm"). Otherwise a wing is planned for a value that the person took back.
        /// </summary>
        private void TakenBack()
        {
            for (int i = 1; i < groups.Count; i++)
            {
                var b = groups[i];
                int from = groups[i - 1].End, to = Math.Min(i + 1 < groups.Count ? groups[i + 1].Start : text.Length, Math.Max(b.End, b.SentenceSpan.End));
                string around = text[from..to];
                bool back = TakeBack.IsMatch(around);
                bool unclear = b.Unused?.Cause is WingUnusedCause.UnknownWord or WingUnusedCause.NoQuantity or WingUnusedCause.NoUnit or WingUnusedCause.Conflict;
                if (!unclear && !(back && b.Unused?.Cause is null or WingUnusedCause.TurnedAway or WingUnusedCause.OtherThing)) continue;
                var earlier = groups.Take(i).Where(a => a.Unused is null && (b.Unit == UnitClass.None || a.Unit == b.Unit) && !a.Members.Select(Size).SequenceEqual(b.Members.Select(Size)) && !TwoEnds(a, b)).ToArray();
                if (earlier.Length == 0) continue;
                // Whose value it is says the reader: by the words of the value itself, or by those between the last value and this one.
                // The words behind the last value, up to the next comma or stop, are still its own: "8 kg gear. My weight ...".
                string between = text[groups[i - 1].End..b.Start];
                if (between.IndexOfAny(['.', ',', ';', '\n']) is >= 0 and var stop) between = between[(stop + 1)..];
                var meant = MeantBy(b, between, out string? speed);
                var same = earlier.Where(a => FactOf(a) is { } fact && meant.Contains(fact) && (fact != Role.Speed || speed is not null && SpeedName(a) == speed)).ToArray();
                bool open = meant.Count == 0 || b.Unit == UnitClass.Speed && speed is null && !meant.Contains(Role.Wind);
                // Without an owner nothing is taken back for good: the nearest value before it is asked about too. "12 and 18 kn" are two of one kind.
                if (same.Length == 0 && back && open)
                    same = [.. earlier.Where(a => a == earlier[^1] || a.Unit == UnitClass.Speed && a.SentenceSpan == earlier[^1].SentenceSpan && SpeedName(a) is null && SpeedName(earlier[^1]) is null)];
                // simplify: without a name and without such a word, a value of the same kind is a second statement where it lies near the only one
                // before it. A far one, or one in brackets, is another thing. Upgrade: ask which quantity it is.
                else if (same.Length == 0 && open && b.Unit != UnitClass.None && !around.TrimStart().StartsWith("(", StringComparison.Ordinal) && b.Unused!.Cause != WingUnusedCause.Conflict && earlier.Length == 1 && Size(b.Members[0]) / Size(earlier[0].Members[0]) is > 0.6 and < 1.6) same = earlier;
                if (same.Length == 0) continue;
                Drop(same, WingUnusedCause.OtherValue);
                if (b.Unused is null) Drop([b], WingUnusedCause.OtherValue);
            }

            static double Size(Number n) => n.Unit switch { UnitClass.Length => Metres(n), UnitClass.Area => Shown(WingLimitKind.Area, n), _ => n.Typed };
            static bool TwoEnds(Group a, Group b) => a.Members.Count == 1 && b.Members.Count == 1 && a.Relation != WingLimitRelation.About && b.Relation != WingLimitRelation.About && IsUpper(a.Relation) != IsUpper(b.Relation);
        }

        private void AddBrief(Group g, List<WingBriefValue> brief)
        {
            var n = g.Members[0];
            string words = Naming(g);
            void Add(WingBriefField field, double value) => brief.Add(new(field, g.Relation, value, g.Quote!));
            if (g.Field is { } field)
            {
                double value = field == WingBriefField.Depth ? Metres(n) : n.Typed;
                Within(field switch { WingBriefField.Depth => DepthRange, WingBriefField.RootThickness => ThicknessRange, WingBriefField.Cavitation => SpeedRange, WingBriefField.WaterTemperature => TemperatureRange, _ => MassRange }, value, g);
                Add(field, value);
            }
            else if (n.Use == WingNumberUse.Speed)
            {
                // What the words call these speeds. They are measured in any case.
                if (g.Range && Regex.IsMatch(words, @"\bcruis(?:e|ing)\b", Options)) { Add(WingBriefField.CruiseSpeed, n.Typed); Add(WingBriefField.CruiseSpeed, g.Members[1].Typed); }
                else if (g.Members.Count == 1 && Regex.IsMatch(words, @"\b(?:take-?off|take\s+off|stall)\b", Options)) Add(WingBriefField.TakeoffSpeed, n.Typed);
                else if (g.Members.Count == 1 && Regex.IsMatch(words, @"\btop(?:\s+speed)?\b", Options)) Add(WingBriefField.TopSpeed, n.Typed);
                else if (g.Members.Count == 1 && g.Relation == WingLimitRelation.About && Cruise.IsMatch(words)) Add(WingBriefField.CruiseSpeed, n.Typed);
                else if (g.Members.Count == 1 && Regex.IsMatch(words, @"\bdrops?\b", Options)) Add(WingBriefField.DropSpeed, n.Typed);
            }
        }

        // ------------------------------------------------------------ rounding

        private WingRoundingRequest? RoundingOf()
        {
            WingRoundingRequest? request = null;
            foreach (Match sentence in Sentence.Matches(text))
            {
                if (Rounded.Match(sentence.Value) is not { Success: true } round || NotRounded.IsMatch(sentence.Value[..(round.Index + round.Length)])) continue;
                var edges = EdgeName.Matches(sentence.Value).Select(m => (Leading: m.Groups["edge"].Value.StartsWith("l", StringComparison.OrdinalIgnoreCase), At: m.Index + sentence.Index, End: m.Index + m.Length)).ToArray();
                bool leading = edges.Length == 0, trailing = edges.Length == 0;
                int from = 0;
                foreach (var edge in edges)
                {
                    bool optional = Regex.IsMatch(sentence.Value[from..(edge.At - sentence.Index)], @"\b(?:can|may|could|optional(?:ly)?)\b", Options);
                    from = edge.End;
                    if (optional) continue;
                    if (edge.Leading) leading = true; else trailing = true;
                }
                double? least1 = null, least2 = null;
                var radii = groups.Where(g => g.Unused is null && g.SentenceSpan.Start == sentence.Index && g.Unit == UnitClass.Length && (OwnRoles(g).Contains(Role.Radius) || g.Inherited == Role.Radius)).ToArray();
                foreach (var g in radii)
                {
                    // The edges in its own words, else those in its part between two commas, else all of the sentence.
                    int comma = text.LastIndexOf(',', g.Start, g.Start - sentence.Index), next = text.IndexOf(',', g.End, sentence.Index + sentence.Length - g.End);
                    var own = edges.Where(e => e.At >= g.Left.Start && e.At < g.Right.End).ToArray();
                    if (own.Length == 0) own = edges.Where(e => e.At > comma && (next < 0 || e.At < next)).ToArray();
                    if (own.Length == 0) own = edges;
                    if (own.Length != 1 && radii.Length > 1) { foreach (var r in radii) Unuse(r); least1 = least2 = null; break; }
                    var n = g.Members.MinBy(Metres)!;
                    double mm = Math.Round(Metres(n) * 1000, 9);
                    Within(RadiusRange, mm, g);
                    n.Use = WingNumberUse.Rounding;
                    // The upper end of a range is no least radius.
                    foreach (var other in g.Members.Where(m => m != n)) other.Unused = new(WingUnusedCause.RangeEnd);
                    if (own.Length == 0 || own.Any(e => e.Leading)) least1 = Larger(least1, mm);
                    if (own.Length == 0 || own.Any(e => !e.Leading)) least2 = Larger(least2, mm);
                }
                string quote = approved.Substring(sentence.Index, sentence.Length).Trim(' ', '-', '\t');
                request = request is null ? new(leading, trailing, least1, least2, quote) : request with
                {
                    // A later line that names no edge does not widen one that did.
                    Leading = request.Leading || edges.Length > 0 && leading, Trailing = request.Trailing || edges.Length > 0 && trailing,
                    LeadingMinMm = Larger(request.LeadingMinMm, least1), TrailingMinMm = Larger(request.TrailingMinMm, least2)
                };
            }
            foreach (var g in groups.Where(g => g.Unused is null && g.Members.All(n => n.Use == WingNumberUse.NotChecked))) Unuse(g, WingUnusedCause.OtherThing);
            return request;

            static double? Larger(double? a, double? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);
            static void Unuse(Group g, WingUnusedCause cause = WingUnusedCause.TwoValues)
            {
                g.Unused = new(cause);
                foreach (var n in g.Members) (n.Use, n.Unused) = (WingNumberUse.NotChecked, g.Unused);
            }
        }

        // ------------------------------------------------------------ small things

        /// <summary>The word that holds the number, and the one behind it.</summary>
        private string WordsAt(Number n)
        {
            int from = n.Start;
            while (from > 0 && !char.IsWhiteSpace(approved[from - 1])) from--;
            return Regex.Match(approved[from..], @"^\S+(?:[^\S\r\n]+\p{L}+)?").Value.Trim(' ', ',', '.', ';', ':', '(', ')');
        }

        private string QuoteOf(Group g)
        {
            string words = Regex.Replace(approved[g.Left.Start..Math.Max(g.Right.End, g.End)], @"\s+", " ").Trim(' ', '-', '*', ':', '•');
            int over = words.Length - 80;
            return over <= 0 ? words : words[(words.IndexOf(' ', over) + 1)..];
        }

        public void Within(WingValueRange range, double value, Group g)
        {
            if (!lenient) WingRequestReader.Within(range, value, LineAt(approved, g.Start));
            else if (value < range.Min || value > range.Max) Drop([g], WingUnusedCause.OutOfRange);
        }
        public string LineOf(WingLimitKind kind) => LineAt(approved, groups.First(g => g.Unused is null && g.Members[0].Limit == kind).Start);
    }

    private static string Sign(string text)
    {
        char[] work = text.ToCharArray();
        foreach (var (phrase, sign) in Comparisons)
            foreach (Match m in phrase.Matches(new string(work)))
                for (int i = 0; i < m.Length; i++) work[m.Index + i] = sign;
        return new(work);
    }

    private static bool IsSign(char c) => c is >= Below and <= AtLeastNot;
    private static bool IsUpper(WingLimitRelation relation) => relation is WingLimitRelation.Below or WingLimitRelation.AtMost;
    private static WingLimitRelation RelationOf(char sign) => sign switch
    {
        Below => WingLimitRelation.Below, Above => WingLimitRelation.Above, AtMost or AtMostNot => WingLimitRelation.AtMost, _ => WingLimitRelation.AtLeast
    };

    private static HashSet<Role> RolesIn(string words) { NamesOut(words, out var roles); return [.. roles.Select(r => r.Role)]; }
    private static Role? LastName(string words) { NamesOut(words, out var roles); return roles.Count == 0 ? null : roles.MaxBy(r => r.At).Role; }

    /// <summary>Takes the names of quantities out of the words. What is left must be neutral.</summary>
    private static string NamesOut(string words, out List<(int At, Role Role)> roles)
    {
        roles = [];
        char[] rest = NeutralPhrase.Replace(OfRoot.Replace(words, m => new string(' ', m.Length)), m => new string(' ', m.Length)).ToCharArray();
        foreach (var (name, role) in Names)
            foreach (Match m in name.Matches(new string(rest)))
            {
                roles.Add((m.Index, role));
                Array.Fill(rest, ' ', m.Index, m.Length);
            }
        return new(rest);
    }

    private static string? UnknownIn(string words) =>
        Word.Matches(NamesOut(words, out _)).Select(m => m.Value).FirstOrDefault(w => !Neutral.Contains(w) && !(w.Contains('-') && w.Split('-').All(Neutral.Contains)));

    private static double Metres(Number n) => n.UnitText switch { "mm" => n.Typed / 1000, "cm" => n.Typed / 100, "in" => n.Typed * 0.0254, "ft" => n.Typed * 0.3048, _ => n.Typed };

    private static double Shown(WingLimitKind kind, Number n) => Shown(kind, n, n.UnitText);

    private static double Shown(WingLimitKind kind, Number n, string unit) => Math.Round(kind switch
    {
        WingLimitKind.AspectRatio or WingLimitKind.TipChordRatio => n.Typed,
        WingLimitKind.Area => unit switch { "m2" => n.Typed * 10_000, "in2" => n.Typed * 6.4516, _ => n.Typed },
        _ => unit switch { "m" => n.Typed * 1000, "cm" => n.Typed * 10, "in" => n.Typed * 25.4, "ft" => n.Typed * 304.8, _ => n.Typed }
    }, 9);

    private static string LineAt(string text, int index)
    {
        int start = text.LastIndexOfAny(['\r', '\n', ';'], Math.Max(0, index - 1)) + 1, end = text.IndexOfAny(['\r', '\n', ';'], index);
        return text[Math.Min(start, index)..(end < 0 ? text.Length : end)].Trim(' ', '-', '\t');
    }

    /// <summary>Refuses a value that no foil has. This is the net under every rule that reads a unit, a comma or a point.</summary>
    private static void Within(WingValueRange range, double value, string line)
    {
        if (value >= range.Min && value <= range.Max) return;
        string unit = range.Unit.Length == 0 ? "" : range.Unit.StartsWith('%') ? range.Unit : " " + range.Unit;
        throw new ContractError(UnreadableCode, string.Create(CultureInfo.InvariantCulture,
            $"Workbench cannot read this line: \"{line}\". {range.Name} of {value:0.######}{unit} is outside {range.Min:0.######} to {range.Max:0.######}{unit}: check the unit."));
    }

    /// <summary>A tip chord in % of the root is held against the range in mm, with the stated root chord or with the widest one.</summary>
    private static void CheckTipRatio(IReadOnlyList<WingLimit> limits, Reading reading)
    {
        var roots = limits.Where(l => l.Kind == WingLimitKind.RootChord).ToArray();
        WingValueRange tip = Ranges.Single(r => r.Limit == WingLimitKind.TipChord), root = Ranges.Single(r => r.Limit == WingLimitKind.RootChord);
        double most = roots.Where(r => r.Relation is not (WingLimitRelation.AtLeast or WingLimitRelation.Above)).Select(r => r.Value).DefaultIfEmpty(root.Max).Min();
        double least = roots.Where(r => r.Relation is not (WingLimitRelation.AtMost or WingLimitRelation.Below)).Select(r => r.Value).DefaultIfEmpty(root.Min).Max();
        foreach (var ratio in limits.Where(l => l.Kind == WingLimitKind.TipChordRatio))
        {
            double greatest = Math.Round(ratio.Value * most / 100, 9), smallest = Math.Round(ratio.Value * least / 100, 9);
            if (greatest < tip.Min) Within(tip, greatest, reading.LineOf(WingLimitKind.TipChordRatio));
            if (smallest > tip.Max) Within(tip, smallest, reading.LineOf(WingLimitKind.TipChordRatio));
        }
    }

    // ---------------------------------------------------------------- commas and points

    // "0,95" and "1,000" can each mean two things. A list of short numbers with a comma between them is read as a list.
    private static readonly Regex DigitComma = new(@"[\d.]*\d,\d[\d.,]*", Options);
    // A comma that starts a number: ",700 m". Behind a letter it ends the words, and behind another comma it is a slip.
    private static readonly Regex LeadingComma = new(@"(?<![\w)%²³°½])(?:,\s*)?(?<comma>,)\.?\d+(?:[.,]\d+)*", Options);
    private const string CommaUnit = @"(?<unit>mm\b|cm\s*(?:2\b|²|\^2)|cm\b|m\s*(?:2\b|²|\^2)|m\b(?!\s*/)|°\s*C\b|deg(?:rees?|\.)?\s*C(?:elsius)?\b|celsius\b|(?-i:C)\b|kg\b|(?:knots?|kts?|kn)\b)";
    // The rest of a number whose first part stands apart: "1 200 cm2", "1'050 mm", "1/2 m", "1½ m".
    private static readonly Regex CutNumber = new($@"(?<![\w.,])\d{{1,3}}(?:[ '’\u00A0\u2009\u202F]\d{{3}})+\s*{CommaUnit}|\d\s*/\s*\d+\s*(?:mm|cm|m)\b|[\u00BC-\u00BE\u2150-\u215E]", Options);
    private static readonly Regex TightList = new(@"^\d{1,2}(?:\.\d+)?(?:,\d{1,2}(?:\.\d+)?){2,}$", Options);
    private static readonly Regex Thousands = new(@"^[1-9]\d{0,2}(?:,\d{3})+(?:\.\d+)?$", Options);
    private static readonly Regex PointThousands = new(@"(?<![\d.,])[1-9]\d{0,2}(?:\.\d{3})+(?![\d.])", Options);
    private const string CommaJoint = @"(?:(?:(?:to|through|and|or|but)\b|-|–|—|\.\.|,|/)\s*)+";
    private const string AnyComparison = @"(?:[\p{L}<>=≤≥~]+\s+){0,3}?";
    private static readonly Regex UnitAfter = new($@"\G\+?\s*(?:{CommaJoint}{AnyComparison}[\d.,]*\d\+?\s*)*{CommaUnit}", Options);
    private static readonly Regex UnitBefore = new($@"\d\s*{CommaUnit}\s*{CommaJoint}{AnyComparison}$", Options);
    // "Max. 950 mm". Behind a value the point ends the sentence.
    private static readonly Regex Shortened = new(@"(?<!(?:mm|cm|m|%|²|\d)\s*)\b(?:max|min|approx|ca)(?<point>\.)", Options);
    private static readonly Regex NumberEnds = new(@"\d\s+$", Options);
    private static readonly Regex WholeNumberNext = new(@"\G\s*(?:(?:and|or)\b|,|/|&)\s*\d+(?:\.\d+)?(?![\d,])", Options);
    private static readonly Regex RatioName = new(@"\b(?:AR|ratio)\b[^\d\r\n]{0,20}$", Options);
    private static readonly Regex SpeedsName = new(@"\bspeeds\b[^\d\r\n]{0,12}$", Options);
    private static readonly Regex NumberNext = new(@"\G\s*(?:to|-|–|—|and|or|,|/)\s*[\d.,]*\d\s*(?:knots?|kts?|kn)\b", Options);

    /// <summary>
    /// The text with a point for each decimal comma and with no thousands mark, in the same length, so that every position is one
    /// of the approved text too. A number that its comma, its unit and the other commas do not settle is given back by its place.
    /// </summary>
    private static string Settle(string approvedText, HashSet<int> unsettled)
    {
        char[] text = approvedText.ToCharArray();
        var open = new List<int>();
        open.AddRange(CutNumber.Matches(approvedText).Select(m => m.Index));
        var leading = LeadingComma.Matches(approvedText);
        foreach (Match m in leading)
            if (m.Value.IndexOf(',', 1) >= 0 || NumberEnds.IsMatch(approvedText[..m.Index])) open.Add(m.Index);
        var commas = DigitComma.Matches(approvedText).Select(m => (m.Index, Value: m.Value.TrimEnd(',', '.'))).Where(c => !TightList.IsMatch(c.Value))
            .Concat(leading.Select(m => (m.Index, m.Value))).OrderBy(c => c.Index)
            .Select(c => (c.Index, c.Value, Unit: CommaUnitOf(approvedText, c.Index, c.Index + c.Value.Length))).ToArray();
        bool decimalComma = commas.Any(c => Settles(c.Value, c.Unit));
        foreach (var (index, value, unit) in commas)
        {
            bool isDecimal = Settles(value, unit) || decimalComma && unit is "mm" or "cm" && Regex.IsMatch(value, @"^\d+,\d{1,2}$");
            if (!isDecimal && (decimalComma || unit is not ("mm" or "cm2") || !Thousands.IsMatch(value))) { open.Add(index); continue; }
            string settled = isDecimal ? value.Replace(',', '.') : value.Replace(",", "", StringComparison.Ordinal).PadLeft(value.Length, '0');
            settled.CopyTo(0, text, index, settled.Length);
        }
        if (decimalComma) open.AddRange(PointThousands.Matches(approvedText).Select(m => m.Index));
        // Such a number stays one number at its place, and it is named with its words.
        foreach (int index in open)
        {
            int start = index, end = index;
            bool Part(int i) => i >= 0 && i < approvedText.Length && (char.IsDigit(approvedText[i]) || approvedText[i] is '.' or ',' or '\'' or '’' or '/' or >= '\u00BC' and <= '\u00BE' or >= '\u2150' and <= '\u215E');
            bool Blank(int i) => i >= 0 && i < approvedText.Length && approvedText[i] is ' ' or '\u00A0' or '\u2009' or '\u202F';
            while (Part(start - 1) || Blank(start - 1) && start > 1 && char.IsDigit(approvedText[start - 2])) start--;
            while (Part(end) || Blank(end) && end + 1 < approvedText.Length && (char.IsDigit(approvedText[end + 1]) || approvedText[end + 1] is >= '\u00BC' and <= '\u00BE')) end++;
            while (end > start + 1 && approvedText[end - 1] is ',' or '.' or '\'' or '’') end--;
            Array.Fill(text, '0', start, end - start);
            unsettled.Add(start);
        }
        foreach (Match m in Shortened.Matches(approvedText)) text[m.Groups["point"].Index] = ' ';
        return new(text);
    }

    /// <summary>True when the unit makes this comma a decimal one. "1,5 mm" can be two radii, so it needs another number that settles it.</summary>
    private static bool Settles(string value, string unit)
    {
        if (value[0] == ',') return unit is not "";
        bool One(string pattern) => Regex.IsMatch(value, pattern);
        return unit switch
        {
            "" => false,
            "°c" or "celsius" or "c" => One(@"^\d+,\d+$"),
            "mm" or "cm" or "cm2" => One(@"^0,\d+$"),
            _ when unit.StartsWith("deg", StringComparison.Ordinal) => One(@"^\d+,\d+$"),
            _ => One(@"^0,\d+$") || One(@"^\d+,\d{1,2}$")
        };
    }

    /// <summary>The unit of the number at this place: its own, or that of the range or list that it stands in. Empty when nothing settles it.</summary>
    private static string CommaUnitOf(string text, int start, int end)
    {
        int line = text.LastIndexOfAny(['\r', '\n'], Math.Max(0, start - 1)) + 1;
        string before = text[Math.Min(line, start)..start];
        // "AR 9,4". Before a number of knots it can be "AR 9, 10 to 20 kn" without its space.
        if (RatioName.IsMatch(before)) return NumberNext.IsMatch(text, end) ? "" : "ratio";
        var unit = UnitAfter.Match(text, end);
        if (!unit.Success) unit = UnitBefore.Match(before);
        string name = Regex.Replace(unit.Groups["unit"].Value.ToLowerInvariant(), @"[\s^]", "").Replace('²', '2');
        if (name is not "kg" && !name.StartsWith('k')) return name;
        // "Speeds 8,9 and 10 kn" and "speeds 10,20 kn" are lists too.
        return WholeNumberNext.IsMatch(text, end) || SpeedsName.IsMatch(before) && !Regex.IsMatch(text[start..end], @",\d$") ? "" : name is "kg" ? name : "kn";
    }
}
