using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Studio;

/// <summary>Result of deterministic plain-English brief extraction into <see cref="FoilReq2Document"/>.</summary>
public sealed record StudioBriefExtractionResult(
    bool MatchedAnyField,
    bool RequestsImmediateSeed,
    FoilReq2Document Document,
    IReadOnlyList<string> SummaryParts)
{
    /// <summary>The numbers of the text, each with what became of it. Null when the text cannot be read.</summary>
    public WingRequest? Request { get; init; }
    /// <summary>Why the numbers cannot be read. The document is the baseline then, unchanged.</summary>
    public string? Unreadable { get; init; }
}

/// <summary>
/// Pure zero-I/O deterministic plain-English riding brief extractor and brief-to-<c>/seed</c> compiler for CFD Studio.
/// Maps stated discipline, rider mass, span/area/AR/thickness bounds, speed/cavitation targets, water properties,
/// and stiffness intent into <see cref="FoilReq2Document"/> with <c>@stated</c> provenance, without guessing unstated values.
/// </summary>
/// <remarks>
/// Method names avoid <c>ArchitectureTests.cs</c> forbidden names/prefixes (<c>Begin*</c>, <c>Update*</c>, <c>Apply*</c>).
/// </remarks>
public static class StudioBriefExtractor
{
    private static readonly Regex DeemphasizedClauseRegex = new(
        @"\b(?:moreso\s+than|more\s+than|rather\s+than|instead\s+of|not(?:\s+(?:for|aimed\s+at|intended\s+for|a))?)\s+(?:for\s+)?(?:pure\s+)?(?:down-?wind(?:\s+ability|\s+sup)?|rac(?:e|ing)|course\s+rac(?:e|ing)|slalom|dock-?start|pump(?:-?foil|ing)?|free-?ride|bump(?:\s+and\s+|-?and-?)jump|waves?(?:\s+riding)?|surf(?:-?foil|ing)?|wake-?foil|para-?wing|kite-?foil|wind-?foil|e-?foil)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PurposeClauseRegex = new(
        @"\bpurpose\b[:\s-]*([^\n.;]{3,120})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SeedIntentRegex = new(
        @"(?:\b(?:create|generate|gen|seed|start)\b[^.\n]{0,80}\b(?:new\s+|the\s+|a\s+|an\s+|my\s+)?(?:wingfoil|windfoil|kitefoil|hydrofoil|surffoil|wakefoil|efoil|e-foil|foil|wing)\b|\b(?:build|make|design)\s+(?:me\s+)?(?:a\s+|an\s+)?new\b[^.\n]{0,80}\b(?:wingfoil|windfoil|kitefoil|hydrofoil|surffoil|wakefoil|efoil|e-foil|foil|wing)\b|\bnew\s+(?:wingfoil\s+|windfoil\s+|surf\s+|wave\s+)?(?:hydrofoil|foil|wing)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string SubPartLookahead =
        @"(?!\s+(?:sections?|profiles?|tips?|roots?|stations?|chords?|edges?|corners?|caps?|outlines?|planforms?|dihedrals?|anhedrals?|sweeps?|twists?|washouts?|cambers?|thickness|spans?|points?|kinks?|bends?)\b)";

    private const string NonPartAdjectiveTokens =
        @"(?:(?!(?:on|in|at|of|to|from|into|onto|across|along|with|for|by|under|over|between|stations?|sections?|profiles?|tips?|roots?|corners?|caps?|chords?|edges?|points?|kinks?|bends?|outlines?|planforms?|dihedrals?|anhedrals?|sweeps?|twists?|washouts?|cambers?|thickness|spans?)\b)[a-z0-9-]+\s+){0,4}?";

    private static readonly Regex NegatedNewWingClauseRegex = new(
        @"\b(?:do\s+not|don't|dont|never|without|not(?:\s+to)?)\s+(?:re-?seed|start\s+over|from\s+scratch|(?:create|generate|gen|seed|build|design|start|make)\b[^,.;\n]{0,80})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ExplicitNewWingResetRegex = new(
        @"(?:\b(?:re-?seed|start\s+over|from\s+scratch)\b|\b(?:create|generate|gen|seed|build|design|start)\b(?:\s+me)?\s+(?:a|an|new|another|fresh)\s+" +
        NonPartAdjectiveTokens +
        @"(?:hydrofoil|wingfoil|windfoil|kitefoil|surffoil|wakefoil|efoil|e-foil|foil|wing)\b" + SubPartLookahead +
        @"|\bmake\b(?:\s+me)?\s+(?:a\s+|an\s+)?new\s+" +
        NonPartAdjectiveTokens +
        @"(?:hydrofoil|wingfoil|windfoil|kitefoil|surffoil|wakefoil|efoil|e-foil|foil|wing)\b" + SubPartLookahead +
        @"|\bnew\s+(?:wingfoil\s+|windfoil\s+|kitefoil\s+|surf\s+|wave\s+)?(?:hydrofoil|foil|wing)\b" + SubPartLookahead + @")",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PostSeedPlanformEditCueRegex = new(
        @"\b(?:tip\s+chord|root\s+chord|tip\s+corners?|leading\s+edge|trailing\s+edge|washout|straighter|straighten|rounder|more\s+rounded)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OpenWingGeometryEditVerbRegex = new(
        @"\b(?:reshape|re-?profile|sculpt|modify|adjust|tweak|refine|tune|thin|thicken|narrow|widen|flatten|camber|sweep|taper|twist|attach|add|remove)\b|\b(?:outer\s+(?:foil|wing|panel|span)|inner\s+(?:foil|wing)|wing-?tips?|mid-?span|root\s+section|tip\s+section)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CompactAreaRegex = new(
        @"\b(?:smaller\s+is\s+better|compact|as\s+small\s+as)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool PrefersCompactArea(string? text) => !string.IsNullOrWhiteSpace(text) && CompactAreaRegex.IsMatch(text);

    // Character sets for the Celsius reader: every dash, the vulgar fractions, and blanks that stay on one line.
    private const string Dash = @"\-\u2010-\u2015\u2212\uFE58\uFE63\uFF0D";
    private const string Fraction = @"\u00BC-\u00BE\u2150-\u215E";
    private const string Blank = @"[^\S\n]*";
    private const string ExplicitCelsius = @"(?:\u00B0\s*C|deg(?:rees?|\.)?\s*C(?:elsius)?|celsius)\b";
    // "Water 19 degrees": without a letter only behind a water.
    private const string WaterDegree = @"(?<=\b(?:water|sea|ocean|lake|river)\b(?:\s+(?:temp(?:erature)?|is|at|of|about|around))*[\s:=]*[0-9.,]+\s*)(?:\u00B0|deg(?:rees?)?\b)(?!\s*[CFK]\b)";
    private const string BeforeWater = @"(?:\u00B0|degrees?\b)(?=\s*(?:(?:fresh|salt)\s*-?\s*)?water\b)";
    private const string Celsius = @"(?:" + ExplicitCelsius + "|" + WaterDegree + "|" + BeforeWater + @"|(?<bare>(?-i:C)\b))";
    private const string OtherUnit =
        @"(?:%|(?:kgs?|lbs?|kn|kts?|knots?|[ckm]?m[23]?|km/?h|mph|m/s|ft|feet|inch(?:es)?|sq|\u00B0?\s*F|deg(?:rees?)?(?!\s*C))\b)";

    private static readonly Regex CelsiusValueRegex = new(
        @"(?<![0-9.," + Fraction + @"])(?<number>[0-9.," + Fraction + @"]*[0-9" + Fraction + @"])\s*" + Celsius,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CelsiusWithoutNumberRegex = new(@"\S*\s*" + ExplicitCelsius,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // simplify: a fixed list of labels before a letter C that is not a unit ("AR 9 C"). Add a label when a brief shows a new one.
    private static readonly Regex LabelBeforeRegex = new(
        @"\b(?:ar|ratio|section|profile|naca|type|class|grade|option|candidate|version|series|model|mark|mk|size|fig(?:ure)?|table|case)[\s:=]*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // One sign that belongs to the number: attached to it, or a true minus sign, a plus or the word with a space after.
    private static readonly Regex SignRegex = new(
        @"(?<=^|[\s(\[:=,;])(?:(?<minus>[\-\u2010-\u2013\u2212\uFE63\uFF0D]|[\u2212\uFE63\uFF0D]\s+|(?:minus|negative)\s*)|\+\s*)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // A bullet starts the line, and the line above does not end in a bare number: "18" and then "- 22 °C" is a range.
    private static readonly Regex BulletRegex = new(
        @"(?<=(?:^|\n)(?:[^\S\n]*[\-*\u2022\u2013][^\S\n][^\n]*|[^\n]*[^0-9\s][^\S\n]*|[^\S\n]*))\n[^\S\n]*[\-*\u2022\u2013][^\S\n]+\z",
        RegexOptions.CultureInvariant);

    // simplify: a fixed list of labels for a number with no unit ("AR 9, 22 °C"). Add a label when a brief shows a new one.
    private static readonly Regex LabelledNumberRegex = new(
        @"\b(?:ar|ratio|mass|weight|load|rider|span|area|chord|speeds?|velocity|wind|depth|taper|thickness|length|width|height|volume)[\s:=]+" +
        @"(?:(?:of|is|at|around|about|under|over|above|below|between|from)\s+)*[0-9.]+(?:\s*(?:,|and|to|[" + Dash + @"])\s*[0-9.]+)*[.,]\s+\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Text before a number that makes it something other than one stated value.</summary>
    private static readonly Regex UnknownBeforeRegex = new(
        // Another number: a range, also with a degree sign alone or over a line end, a list, a fraction or a broken decimal.
        @"(?:(?<![\p{L}0-9.," + Fraction + @"])[0-9" + Fraction + @"][0-9.," + Fraction + @"]*" + Blank + @"(?:" + Celsius + Blank + @")?" +
        @"(?:[.,\u2026]+\s*|(?:(?:\u00B0|deg(?:rees?)?\b)" + Blank + @")?(?:\s*[/" + Dash + @"]+\s*|\s*(?:to|through|until)\s+|(?:or|and)\s+))?" +
        // A dash or slash attached to the number or to the text before it, or one where no words stand before it.
        @"|\S*[/" + Dash + @"]|[^\s/" + Dash + @"][/" + Dash + @"]+\s+" +
        @"|(?:^|[,;:=(\[]|\b(?:at|is|was|are|of|be|in))\s*[/" + Dash + @"]+\s+" +
        // A word that signs, bounds or estimates.
        @"|\b(?:minus|negative|below|under|over|above|about|around|approx(?:imately)?|roughly|circa|ca|nearly|almost|near|between|up\s+to|down\s+to" +
        @"|at\s+least|at\s+most|less\s+than|more\s+than|max(?:imum)?|min(?:imum)?)\.?\s*" +
        // Text that touches the number, and every symbol that is not plain punctuation.
        @"|[\p{L}_]+|[^\s\p{L}0-9_/.,;:=()\[\]""'\u201C\u201D\u2018\u2019|%!?*\u2022\u00B7@&+#\u00B0\u00B2\u00B3\u2026" + Fraction + Dash + @"]\s*)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Text after the unit that makes the value a range, an estimate or a value below zero.</summary>
    private static readonly Regex UnknownAfterRegex = new(
        @"^(?:(?:" + Blank + @"(?:[/~\u2026" + Dash + @"]+|\.{2,}|or\b)|\s*(?:to|through|until)\b)" + Blank + @"(?:about\s+)?[+" + Dash + @"]?[0-9.," + Fraction +
        @"]+(?![0-9.," + Fraction + @"])(?!(?:\s*(?:to|and|,|[" + Dash + @"])\s*[0-9.]+)*\s*" + OtherUnit + @")(?:\s*" + Celsius + @")?" +
        @"|(?:" + Blank + @"and\s+|\s*[" + Dash + @"]+\s*)[0-9.,]+\s*" + Celsius +
        @"|\s*(?:\u00B1|\+\s*/?\s*[" + Dash + @"]|plus\s+or\s+minus)\s*[0-9.,]*" +
        @"|[\s,(]*(?:below|under|beneath|above|over)\s+(?:zero|0|freezing)\b|[\s,(]*sub[\s" + Dash + @"]?zero\b" +
        @"|" + Blank + @"or\s+(?:so|less|more|colder|cooler|warmer|hotter|below|above|higher|lower)\b|[" + Dash + @"]?ish\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PlainNumberRegex = new(@"^[0-9]+(?:[.,][0-9]+)?\z", RegexOptions.CultureInvariant);

    /// <summary>The first stated Celsius value, including an out-of-table value so Studio can refuse it before adoption.</summary>
    public static FoilReqQty? ReadTemperature(string? text) => ReadTemperature(text, out _);

    /// <summary>
    /// The first Celsius value, only when the text before and after it is of a known form. Otherwise null, and
    /// <paramref name="unreadable"/> holds the words as written, so the caller can refuse them by name.
    /// </summary>
    public static FoilReqQty? ReadTemperature(string? text, out string? unreadable)
    {
        unreadable = null;
        text ??= "";
        text = WingRequestReader.WithoutQuotations(text);
        // A temperature in words that the person added later stands for the earlier one, also when that one cannot be read.
        if (WingRequestReader.LastPartAt(text) is > 0 and var later && (CelsiusValueRegex.IsMatch(text[later..]) || CelsiusWithoutNumberRegex.IsMatch(text[later..])))
            text = new string(' ', later) + text[later..];
        IReadOnlyDictionary<int, WingUnusedCause>? notUsed = null;
        foreach (Match match in CelsiusValueRegex.Matches(text))
        {
            string number = match.Groups["number"].Value;
            int start = match.Index;
            bool touches = start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] is '_' or ')');
            if (touches && number[0] is ',' or '.')
            {
                number = number[1..];   // the comma or full stop ends the words before it
                start++;
                touches = false;
            }
            string before = text[Math.Max(0, start - 200)..start];
            if (match.Groups["bare"].Success && (touches || LabelBeforeRegex.IsMatch(before))) continue;

            var sign = SignRegex.Match(before);
            string rest = sign.Success ? before[..sign.Index] : BulletRegex.IsMatch(before) ? "" : before;
            if (LabelledNumberRegex.IsMatch(rest)) rest = "";
            int end = match.Index + match.Length;
            var odd = UnknownBeforeRegex.Match(sign.Success ? rest.TrimEnd() + (rest.Length > 0 ? " " : "") : rest);
            var tail = UnknownAfterRegex.Match(text[end..Math.Min(text.Length, end + 48)]);
            if (!PlainNumberRegex.IsMatch(number) || odd.Success || tail.Success)
            {
                unreadable = Regex.Replace(odd.Value + sign.Value + text[start..end] + tail.Value, @"\s+", " ").Trim();
                return null;
            }
            // "Not 18 °C", or two values. The word "minus" is a sign here, so the value below zero goes on to its refusal.
            if ((notUsed ??= WingRequestReader.NotUsedAt(text)).TryGetValue(start, out var cause) && cause != WingUnusedCause.Notation && !(cause == WingUnusedCause.UnknownWord && sign.Groups["minus"].Success)) continue;
            double magnitude = double.Parse(number.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            return new FoilReqQty(sign.Groups["minus"].Success && magnitude > 0 ? -magnitude : magnitude, "C");
        }
        if (notUsed is null && CelsiusWithoutNumberRegex.Match(text) is { Success: true } words) unreadable = words.Value.Trim();
        return null;
    }

    private static readonly Regex HighStiffnessRegex = new(
        @"\b(?:stiff(?:er|ness)?|jump(?:ed|ing|s)?\s+high|high\s+jumps?|hm\s+carbon|high[- ]modulus)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const RegexOptions WaterOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex BrackishWater = new(@"\bbrackish(?:\s+water)?\b", WaterOptions);
    private static readonly Regex FreshWater = new(
        @"\b(?:fresh\s*-?\s*water|water\s*(?:is\s+|[:=,]\s*)?fresh|lakes?|rivers?|reservoir|pond|loch)\b", WaterOptions);
    private static readonly Regex SaltWater = new(
        @"\b(?:salt\s*-?water|salt|salty|sea\s*-?water|seas?|oceans?|coastal|coast)\b", WaterOptions);
    private static readonly Regex AnyWaterKind = new($"{BrackishWater}|{FreshWater}|{SaltWater}", WaterOptions);

    public static IReadOnlyList<string> WaterKindWords(string prompt) =>
        [.. AnyWaterKind.Matches(WingRequestReader.WithoutQuotations(prompt)).Select(m => m.Value)];

    public static string? ReadWaterKind(string text)
    {
        text = WingRequestReader.WithoutQuotations(text);
        return WaterKind(FreshWater.Match(text), SaltWater.Match(text));
    }

    private static string? WaterKind(Match fresh, Match salt) =>
        fresh.Success ? "fresh" : salt.Success ? "salt" : null;

    // A lowercase scale letter must touch the number.
    private const string Scale = @"(?:Celsius|Fahrenheit|Kelvin|[CFK])\b";
    private const string WaterName = @"\b(?:(?:sea|fresh|salt)[ \t-]*)?(?:water|sea|lake|river|(?<ocean>ocean))\b(?:['’]s\b)?";
    private const string TemperatureWithUnit =
        @"(?<!\w)(?<range>[+-]?\d+(?:[.,]\d+)?[ \t]*(?:or|and|to|[/" + Dash + @"])[ \t]*)?" +
        @"(?<value>[+\u2212-]?[0-9][0-9.,]*)[ \t]*" +
        @"(?:(?:°|deg(?:rees?|\.)?(?!\p{L}))(?:[ \t]*(?<unit>" + Scale + @"))?" +
        @"|(?<unit>Celsius|Fahrenheit|Kelvin|(?<bare>(?-i:[CFK]))|(?<=\d)[cf])\b)";

    // Only linking words may stand between an owner and a temperature. An unfamiliar name
    // (including a product) stops the search just as "wing" does. Never cross a clause or value.
    private static readonly Regex WaterWords = new(
        TemperatureWithUnit +
        @"|(?<water>" + WaterName + @",?)" +
        @"|(?<link>\b(?:at|is|of|temp(?:erature)?|in|the|was|currently|about|around|only|usually|here|minus|negative|not)\b)" +
        @"|(?<break>\b(?:and|or|to|but|with|for|while|versus|vs|today|below|above|over|under)\b|[^\w \t:=])|[\w-]+", WaterOptions);

    // Independent of ownership. Skip whole measurements, including ranges sharing a unit.
    private static readonly Regex Sentence = new(@"(?:[^.!?\r\n]|\.(?=\d)|(?<=\bdeg)\.)+", WaterOptions);
    private static readonly Regex PossibleTemperature = new(
        TemperatureWithUnit + @"|(?<!\w)[+-]?\d+(?:[.,]\d+)?" +
        @"(?:(?<other>(?:[ \t]*(?:to|[" + Dash + @"])[ \t]*\d+(?:[.,]\d+)?)*[ \t]*" +
        @"(?:%|(?:kgs?|lbs?|mm|cm[2²]?|m[2²]?|kn|kts?|knots?|L|years?|ft|seconds?)\b))|-degrees?\b|[ \t]+[cfk]\b|\b)", WaterOptions);

    // Keep the existing request for a unit on an unfinished "water at 21".
    // A following measurement unit ("water at 10 kn") is a different quantity.
    private static readonly Regex MissingScale = new(
        @"\bwater[ \t]+(?:at|temp(?:erature)?)[ \t:=]+[+-]?\d+(?:[.,]\d+)?(?=[ \t]*(?:$|[;!?]|[.,](?![\d.,])))", WaterOptions);

    private static readonly Regex DirectLink = new(@"^(?:temp(?:erature)?\b|here\b)?[ \t:=]*(?:is\b[ \t]*)?(?:(?:at|of)\b[ \t]*)?(?:only|about|around|usually)?$", WaterOptions);

    private static Match? TemperatureOwner(Match[] words, int i, string text)
    {
        Match? Name(int index) => index >= 0 && index < words.Length &&
            !words[index].Groups["break"].Success && !words[index].Groups["value"].Success ? words[index] : null;

        var left = Name(i - 1);
        var right = Name(i + 1);
        if (left == null || right == null) return left ?? right;

        // Leave the middle name to the value that needs it in "air 20 C water 16 C"
        // and "20 C air 16 C water".
        if (i >= 2 && words[i - 2].Groups["value"].Success && Name(i - 3) == null) return right;
        if (i + 2 < words.Length && words[i + 2].Groups["value"].Success && Name(i + 3) == null) return left;

        // An adjacent name beats a linked name. A tie with another owner cannot state water.
        static int Distance(string gap) => gap.Length == 0 ? 0 : DirectLink.IsMatch(gap) ? 1 : 2;
        var value = words[i];
        int before = Distance(text[(left.Index + left.Length)..value.Index].Trim());
        int after = Distance(text[(value.Index + value.Length)..right.Index].Trim());
        if (before != after) return before < after ? left : right;
        return left.Groups["water"].Success ? right : left;
    }

    public static (string? Kind, double? TemperatureC, string? ConvertedFrom) ReadWingWater(string prompt) =>
        ReadWingWater(prompt, out _);

    public static (string? Kind, double? TemperatureC, string? ConvertedFrom) ReadWingWater(
        string prompt, out (string? Kind, string? Temperature, string? Unowned) wordsRead) =>
        ReadWingWater(prompt, out wordsRead, out _);

    /// <summary>Only a temperature belonging to water can change or invalidate the brief.</summary>
    public static (string? Kind, double? TemperatureC, string? ConvertedFrom) ReadWingWater(
        string prompt, out (string? Kind, string? Temperature, string? Unowned) wordsRead, out string? assumedCelsius,
        bool readKind = true, bool readTemperature = true)
    {
        string text = WingRequestReader.WithoutQuotations(prompt);
        string? kind = null, kindWord = null;
        if (readKind)
        {
            if (BrackishWater.Match(text) is { Success: true } brackish)
                throw new ContractError("WING-BRIEF-INVALID", $"Unsupported '{brackish.Value}'. Write 'fresh water' or 'salt water'.");
            var fresh = FreshWater.Match(text);
            var salt = SaltWater.Match(text);
            if (fresh.Success && salt.Success)
                throw new ContractError("WING-BRIEF-INVALID", $"Conflicting water kinds '{fresh.Value}' and '{salt.Value}'. Write either 'fresh water' or 'salt water'.");
            kind = WaterKind(fresh, salt);
            kindWord = fresh.Success ? fresh.Value : salt.Success ? salt.Value : null;
        }
        wordsRead = (kindWord, null, null);
        assumedCelsius = null;
        if (!readTemperature) return (kind, null, null);

        static ContractError Invalid(string words) => new("WING-BRIEF-INVALID",
            $"Unclear or conflicting water temperatures in '{words}'. Write one water temperature from 0 to 50 °C, for example 'water at 18 °C'.");
        if (MissingScale.Match(text) is { Success: true } missing) throw Invalid(missing.Value);

        // Start with every plausible reading. Only using that exact occurrence clears it.
        Dictionary<int, string> unused = [];
        foreach (Match sentence in Sentence.Matches(text))
        {
            if (!Regex.IsMatch(sentence.Value, WaterName + @"|\bwater_", WaterOptions)) continue;
            foreach (Match candidate in PossibleTemperature.Matches(sentence.Value))
                if (!candidate.Groups["other"].Success)
                    unused[sentence.Index + candidate.Index] = candidate.Value;
        }

        Match[] words = WaterWords.Matches(text).Where(m => !m.Groups["link"].Success).ToArray();
        Match? lastWater = null;
        double? temperature = null;
        string? convertedFrom = null;
        for (int i = 0; i < words.Length; i++)
        {
            var value = words[i];
            if (!value.Groups["value"].Success) continue;
            var owner = TemperatureOwner(words, i, text);
            int end = value.Index + value.Length;
            // A second alternative, including "8 C in winter and 19 C in summer".
            if (lastWater != null && (owner == null || owner.Index > end && text[end..owner.Index].Trim().Equals("in", StringComparison.OrdinalIgnoreCase)) &&
                Regex.IsMatch(text[(lastWater.Index + lastWater.Length)..value.Index],
                    @"^[ \t]*(?:in\s+\w+\s+)?(?:and|or|to|[/" + Dash + @"])[ \t]*$", WaterOptions))
                throw Invalid(text[lastWater.Index..end]);
            if (owner == null)
            {
                unused[value.Index] = value.Value;
                continue;
            }
            if (!owner.Groups["water"].Success) continue;
            bool precedes = owner.Index < value.Index;
            string link = (precedes ? text[(owner.Index + owner.Length)..value.Index] : text[end..owner.Index]).Trim();
            string phrase = precedes ? text[owner.Index..end] : text[value.Index..(owner.Index + owner.Length)];
            if (value.Groups["range"].Success || Regex.IsMatch(link, @"\b(?:not|minus|negative)\b", WaterOptions))
                throw Invalid(phrase);
            if (value.Groups["bare"].Success && (owner.Groups["ocean"].Success || !DirectLink.IsMatch(link)))
                continue;

            var tail = UnknownAfterRegex.Match(text[end..Math.Min(text.Length, end + 48)]);
            if (tail.Success && !(i + 2 < words.Length && words[i + 2].Groups["value"].Success &&
                TemperatureOwner(words, i + 2, text) != null))
                throw Invalid(phrase + tail.Value);
            string number = value.Groups["value"].Value.Replace(',', '.').Replace('−', '-');
            if (!PlainNumberRegex.IsMatch(number.TrimStart('+', '-')) ||
                !decimal.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal raw))
                throw Invalid(phrase);
            if (!value.Groups["unit"].Success)
            {
                if (raw is < 0 or > 40) continue;
                assumedCelsius = value.Value;
            }
            char unit = value.Groups["unit"].Success ? char.ToUpperInvariant(value.Groups["unit"].Value[0]) : 'C';
            if (unit switch { 'F' => raw is < 32 or > 122, 'K' => raw is < 273.15m or > 323.15m, _ => raw is < 0 or > 50 })
                throw Invalid(phrase);
            decimal degrees = unit switch { 'F' => (raw - 32) * 5 / 9, 'K' => raw - 273.15m, _ => raw };
            double celsius = double.Parse(degrees.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            if (temperature != null && temperature != celsius) throw Invalid($"{wordsRead.Temperature}' and '{phrase}");
            lastWater = value;
            unused.Remove(value.Index);
            wordsRead.Temperature = phrase;
            temperature = celsius;
            if (unit != 'C') convertedFrom = FormattableString.Invariant($"{raw} {unit}");
        }
        if (unused.Count != 0) wordsRead.Unowned = string.Join("', '", unused.Values);
        return (kind, temperature, convertedFrom);
    }

    public static StudioBriefExtractionResult ExtractFromPlainText(string? rawText, FoilReq2Document? baseline = null)
    {
        var baseDoc = baseline ?? CreateDefaultBaseline();
        if (string.IsNullOrWhiteSpace(rawText))
            return new StudioBriefExtractionResult(false, false, baseDoc, []);

        string text = rawText.Trim();
        var stated = new FoilReqTag("@stated");
        var summaries = new List<string>();
        bool matched = false;

        // One reader holds the answer for every number. Here only words are read.
        WingRequest request;
        try { request = WingRequestReader.Read(text); }
        catch (ContractError error)
        {
            bool words = TryDetectDiscipline(text, out _) || Regex.IsMatch(text, @"\d\s*\+?\s*(?:mm|cm|m|kg|kn|kts?|knots?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return new StudioBriefExtractionResult(words, SeedRequested(text), baseDoc, []) { Unreadable = error.Reason };
        }
        // What the person quotes names no discipline, no water and no stiffness.
        text = WingRequestReader.WithoutQuotations(text);
        IReadOnlyList<WingBriefValue> Values(WingBriefField field) => request.Brief.Where(b => b.Field == field).ToArray();

        // 1. Discipline
        var brief = baseDoc.Brief;
        if (TryDetectDiscipline(text, out string? detectedDiscipline) && detectedDiscipline is not null)
        {
            brief = brief with { Discipline = detectedDiscipline };
            matched = true;
            summaries.Add(detectedDiscipline);
        }

        // Wing foiling without a style is no racing: the wing for all of it is assumed, and the receipt says so.
        else if (OpenDiscipline(text) == "wingfoil" && brief.Discipline == "wingfoil-race") brief = brief with { Discipline = "wingfoil-freeride" };

        // 2. Rider and equipment
        var riderFields = baseDoc.Rider.Fields.ToList();
        if (Values(WingBriefField.KitMass) is [var kit, ..])
        {
            ReplaceOrAdd(riderFields, f => f.Key == "foil_mass", new FoilReqRiderField("foil_mass", new FoilReqQty(kit.Value, "kg"),
                kit.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost ? stated with { Rationale = "Upper limit" } : stated));
            summaries.Add(kit.Quote);
            matched = true;
        }
        if (Values(WingBriefField.RiderMass) is [var rider, ..])
        {
            ReplaceOrAdd(riderFields, f => f.Key == "mass", new FoilReqRiderField("mass", new FoilReqQty(rider.Value, "kg"), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"{rider.Value:0.#} kg rider"));
        }

        // 3. Water properties
        var water = baseDoc.Water;
        if (ReadWaterKind(text) is { } kind)
        {
            water = water with { Kind = kind, KindTag = stated };
            matched = true;
        }

        var degrees = ReadTemperature(text, out string? openWater);
        // The person is asked for it (Ruling 426 D2). Until then nothing states a temperature, the earlier words neither.
        if (openWater is not null) water = water with { Temp = CreateDefaultBaseline().Water.Temp, TempTag = new FoilReqTag("@defaulted") };
        if (openWater is null && Values(WingBriefField.WaterTemperature).Count > 0 && degrees is { Value: >= 0 and <= 50 } temperature)
        {
            water = water with { Temp = temperature, TempTag = stated };
            matched = true;
        }

        if (Values(WingBriefField.Depth) is [var depth, ..])
        {
            water = water with { DepthRef = new FoilReqQty(Math.Round(depth.Value, 4), "m"), DepthRefTag = stated, DepthExplicitUnknown = false };
            matched = true;
        }

        // 4. Envelope constraints. A stated limit is stored as typed. A middle that nobody typed is marked as derived.
        var envelope = baseDoc.Envelope.ToList();
        WingLimit? Upper(WingLimitKind kind) => request.Limits.Where(l => l.Kind == kind && l.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost).MinBy(l => l.Value);
        WingLimit? Lower(WingLimitKind kind) => request.Limits.Where(l => l.Kind == kind && l.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast).MaxBy(l => l.Value);
        WingLimit? About(WingLimitKind kind) => request.Limits.FirstOrDefault(l => l.Kind == kind && l.Relation == WingLimitRelation.About);
        // FoilReq has no strict sign, so a strict limit says it in its tag.
        FoilReqTag Tag(WingLimit limit) => limit.Relation is WingLimitRelation.Below or WingLimitRelation.Above ? stated with { Rationale = StrictLimit } : stated;
        void Constrain(string key, string comparator, FoilReqQty quantity, FoilReqPriority priority, FoilReqTag tag)
        {
            ReplaceOrAdd(envelope, c => c.Key == key, new FoilReqConstraint(key, comparator, quantity, false, priority, tag));
            matched = true;
        }
        if ((Upper(WingLimitKind.Span) ?? About(WingLimitKind.Span)) is { } span)
        {
            var spanQty = new FoilReqQty(span.Value, "mm");
            Constrain("max_span", "<=", spanQty, span.Wish ? new FoilReqPriority("soft", 0.85) : new FoilReqPriority("hard"), Tag(span));
            summaries.Add($"span <= {spanQty.Format()}");
        }

        if (About(WingLimitKind.Area) is { } area)
            AddArea("~", area.Value, stated);
        else if (Lower(WingLimitKind.Area) is { } least && Upper(WingLimitKind.Area) is { } most)
            AddArea("~", least.Value + (CompactAreaRegex.IsMatch(text) ? 0.35 : 0.5) * (most.Value - least.Value), new FoilReqTag("@inferred",
                string.Create(CultureInfo.InvariantCulture, $"{AreaRange} {least.Value:0.##} and {most.Value:0.##} cm2")));
        else if ((Upper(WingLimitKind.Area) ?? Lower(WingLimitKind.Area)) is { } one)
            AddArea(one.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost ? "<=" : ">=", one.Value, Tag(one));
        void AddArea(string comparator, double cm2, FoilReqTag tag)
        {
            var areaQty = new FoilReqQty(Math.Round(cm2, 1), "cm2");
            Constrain("target_area", comparator, areaQty, new FoilReqPriority("soft", 0.85), tag);
            summaries.Add($"area {comparator} {areaQty.Format()}");
        }

        if ((Upper(WingLimitKind.TipChordRatio) ?? About(WingLimitKind.TipChordRatio)) is { } tip)
        {
            Constrain("taper", tip.Relation == WingLimitRelation.About ? "~" : "<=", new FoilReqQty(tip.Value / 100, null), new FoilReqPriority("soft", 0.85), Tag(tip));
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"tip chord {(tip.Relation == WingLimitRelation.About ? "~" : "<=")} {tip.Value:0.##}% of root"));
        }

        WingLimit? arLow = Lower(WingLimitKind.AspectRatio), arHigh = Upper(WingLimitKind.AspectRatio), arAbout = About(WingLimitKind.AspectRatio);
        if (arLow is not null || arHigh is not null || arAbout is not null)
        {
            envelope.RemoveAll(c => c.Key == "target_ar");
            void AddRatio(string comparator, WingLimit limit) => envelope.Add(new FoilReqConstraint("target_ar", comparator, new FoilReqQty(Math.Round(limit.Value, 2), null), false,
                arLow is { Wish: false } && arHigh is { Wish: false } ? new FoilReqPriority("hard") : new FoilReqPriority("soft", 0.85), Tag(limit)));
            if (arLow is { } low) AddRatio(">=", low);
            if (arHigh is { } high) AddRatio("<=", high);
            if (arLow is null && arHigh is null) AddRatio("~", arAbout!);
            matched = true;
            summaries.Add(arLow is { } a && arHigh is { } b ? FormattableString.Invariant($"AR {a.Value:0.##} to {b.Value:0.##}")
                : string.Create(CultureInfo.InvariantCulture, $"AR {(arLow is not null ? ">=" : arHigh is not null ? "<=" : "~")} {(arLow ?? arHigh ?? arAbout)!.Value:0.##}"));
        }

        if (Values(WingBriefField.RootThickness) is [var thickness, ..])
        {
            Constrain("root_tc", Sign(thickness.Relation), new FoilReqQty(Math.Round(thickness.Value, 2), "%"), new FoilReqPriority("soft", 0.85), stated);
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"root t/c {Sign(thickness.Relation)} {thickness.Value:0.#}%"));
        }
        static string Sign(WingLimitRelation relation) => relation switch
        {
            WingLimitRelation.Below or WingLimitRelation.AtMost => "<=", WingLimitRelation.Above or WingLimitRelation.AtLeast => ">=", _ => "~"
        };

        // 5. Speed & cavitation objectives
        var objectives = baseDoc.Objectives.ToList();
        // What Workbench derived from the speeds of the older words goes with them. A goal that the person stated stays until another one takes its place.
        // In its place stands the default of a new brief, when that has one.
        if (request.Speeds.Count > 0)
            objectives = [.. objectives.Select(o => o.Tag is { Kind: "@inferred", Rationale: { } why } && (why.StartsWith(RangeEnd, StringComparison.Ordinal) || why.StartsWith(RangeMiddle, StringComparison.Ordinal))
                ? CreateDefaultBaseline().FindObjective(o.Key) : o).OfType<FoilReqObjective>()];
        matched |= ProjectSpeedObjectives(request, objectives, summaries);
        // A speed that no goal above holds is still a value of the brief.
        matched |= request.Speeds.Count > 0 || request.Limits.Count > 0;

        // 6. Stiffness sizing intent
        var stiffness = baseDoc.Stiffness;
        if (HighStiffnessRegex.IsMatch(text))
        {
            var baseStiff = stiffness ?? new FoilReqStiffnessBlock(
                Construction: StiffnessConstructions.SkinOverCore,
                ConstructionTag: new FoilReqTag("@defaulted"),
                Laminate: "ud-hm-carbon-175",
                LaminateTag: stated,
                FiberBiasDeg: new FoilReqQty(15.0, "deg"),
                FiberBiasTag: new FoilReqTag("@defaulted"),
                SkinThickness: new FoilReqQty(1.2, "mm"),
                SkinThicknessTag: new FoilReqTag("@defaulted"),
                Scope: FoilReq2Document.SizingOnlyScope);

            stiffness = baseStiff with
            {
                Laminate = "ud-hm-carbon-175",
                LaminateTag = stated,
                // The words are a wish and no number. A limit that the person stated earlier stays.
                MaxTipDeflection = baseStiff.MaxTipDeflection is { Tag.Kind: "@stated" } own ? own
                    : new FoilReqConstraint("max_tip_deflection", "<=", new FoilReqQty(1.5, "%"), false, new FoilReqPriority("soft", 0.9), new FoilReqTag("@inferred", OwnValueForWish)),
                Scope = FoilReq2Document.SizingOnlyScope
            };
            matched = true;
            summaries.Add("high-modulus stiffness sizing");
        }

        bool requestsSeed = SeedRequested(text);
        if (!matched)
            return new StudioBriefExtractionResult(false, requestsSeed, baseDoc, []) { Request = request };

        var candidate = baseDoc with
        {
            Brief = brief,
            Rider = new FoilReqRider(riderFields),
            Water = water,
            Envelope = envelope,
            Stiffness = stiffness,
            Objectives = objectives
        };

        // Enforce 100% FoilReq 2.0 EBNF round-trip and non-blocking validator integrity.
        var reparsed = FoilReq2Parser.Parse(FoilReq2Serializer.Format(candidate));
        if (!reparsed.IsValid || reparsed.Document is null)
            return new StudioBriefExtractionResult(false, false, baseDoc, []) { Request = request };

        var validation = FoilReq2Validator.Validate(reparsed.Document);
        if (validation.HasBlockingError)
            return new StudioBriefExtractionResult(false, false, baseDoc, []) { Request = request };

        return new StudioBriefExtractionResult(true, requestsSeed, reparsed.Document, summaries) { Request = request };
    }

    /// <summary>The rationale of a goal that is an end of the stated range of speeds. Nobody stated it as a goal.</summary>
    public const string RangeEnd = "End of the stated range";
    private const string RangeMiddle = "Middle of";

    /// <summary>Projects stated and range-derived speed objectives from <paramref name="request"/> into <paramref name="objectives"/>.</summary>
    public static bool ProjectSpeedObjectives(
        WingRequest request,
        List<FoilReqObjective> objectives,
        List<string>? summaries = null,
        bool includeCavitation = true)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(objectives);

        bool matched = false;
        var stated = new FoilReqTag("@stated");
        IReadOnlyList<WingBriefValue> Values(WingBriefField field) => request.Brief.Where(b => b.Field == field).ToArray();
        // Of two that differ none is chosen: both are computed.
        IReadOnlyList<WingBriefValue> One(WingBriefField field) => Values(field).DistinctBy(v => v.Value).ToArray() is [var own] ? [own] : [];
        static FoilReqTag Strict(WingBriefValue value) => new FoilReqTag("@stated") is var tag && value.Relation is WingLimitRelation.Below or WingLimitRelation.Above ? tag with { Rationale = StrictLimit } : tag;
        static string Shown(string sign, WingBriefValue value) => value.Relation is WingLimitRelation.Below or WingLimitRelation.Above ? sign.TrimEnd('=') : sign;
        void Aim(string key, string comparator, double knots, string priority, FoilReqTag tag)
        {
            ReplaceOrAdd(objectives, o => o.Key == key, new FoilReqObjective(key, comparator, new FoilReqQty(knots, "kn"), null, false, new FoilReqPriority(priority), tag));
            matched = true;
        }

        var takeoff = One(WingBriefField.TakeoffSpeed);
        var top = One(WingBriefField.TopSpeed);
        if (includeCavitation && Values(WingBriefField.Cavitation) is [var cavitation, ..])
        {
            Aim("cavitation_ceiling", ">=", cavitation.Value, "high", stated);
            summaries?.Add(string.Create(CultureInfo.InvariantCulture, $"cavitation >= {cavitation.Value:0.#} kn"));
        }
        // A take-off is reached at the latest there, and a top at least there, unless the words say it the other way round.
        string TakeoffSign() => takeoff[0].Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast ? ">=" : "<=";
        string TopSign() => top[0].Relation is WingLimitRelation.Below or WingLimitRelation.AtMost ? "<=" : ">=";
        if (takeoff.Count > 0) Aim("takeoff_speed", TakeoffSign(), takeoff[0].Value, "high", Strict(takeoff[0]));
        if (top.Count > 0) Aim("top_speed", TopSign(), top[0].Value, "medium", Strict(top[0]));
        if (takeoff.Count > 0) summaries?.Add(string.Create(CultureInfo.InvariantCulture, $"takeoff {Shown(TakeoffSign(), takeoff[0])} {takeoff[0].Value:0.#} kn"));
        if (top.Count > 0) summaries?.Add(string.Create(CultureInfo.InvariantCulture, $"top speed {Shown(TopSign(), top[0])} {top[0].Value:0.#} kn"));
        // The two ends of a stated range stand in the document as what they are: derived from it. Without them the defaults would stand there.
        if (request.SpeedRange is { } ends && ends != request.CruiseRange)
        {
            var end = new FoilReqTag("@inferred", string.Create(CultureInfo.InvariantCulture, $"{RangeEnd} {ends.LowKn:0.##} to {ends.HighKn:0.##} kn"));
            if (Values(WingBriefField.TakeoffSpeed).Count == 0) Aim("takeoff_speed", "<=", ends.LowKn, "high", end);
            if (Values(WingBriefField.TopSpeed).Count == 0) Aim("top_speed", ">=", ends.HighKn, "medium", end);
        }
        // One cruise with its own value comes before a range of them. Of two that differ none is chosen.
        var cruises = Values(WingBriefField.CruiseSpeed).GroupBy(v => v.Quote).ToArray();
        if (cruises.Where(c => c.Count() == 1).Select(c => c.First()).DistinctBy(c => c.Value).ToArray() is [var cruise])
        {
            Aim("cruise_speed", "~", cruise.Value, "high", stated);
            summaries?.Add(string.Create(CultureInfo.InvariantCulture, $"cruise {cruise.Value:0.#} kn"));
        }
        else if (cruises.Length < 2 && (cruises.Length == 1 && cruises[0].ToArray() is [var slow, var fast] ? new(slow.Value, fast.Value) : request.CruiseRange) is { } between && (cruises.Length == 1 || between.LowKn < between.HighKn))
        {
            Aim("cruise_speed", "~", (between.LowKn + between.HighKn) / 2, "high", new FoilReqTag("@inferred",
                string.Create(CultureInfo.InvariantCulture, $"{RangeMiddle} {between.LowKn:0.##} to {between.HighKn:0.##} kn")));
            summaries?.Add(string.Create(CultureInfo.InvariantCulture, $"cruise {between.LowKn:0.##} to {between.HighKn:0.##} kn"));
        }
        if (Values(WingBriefField.DropSpeed) is [var drop, ..])
        {
            Aim("drop_speed", ">=", drop.Value, "high", stated);
            summaries?.Add(string.Create(CultureInfo.InvariantCulture, $"drop >= {drop.Value:0.#} kn"));
        }
        return matched;
    }

    /// <summary>The rationale of a stated limit that leaves its own value out ("under 930 mm").</summary>
    public const string StrictLimit = "Strict limit";

    /// <summary>The rationale of an area taken from inside a stated range starts with this and names both ends.</summary>
    public const string AreaRange = "Planned between";

    /// <summary>The two ends of the range that the person stated for the area; null when the area comes from no range.</summary>
    public static (double LowCm2, double HighCm2)? StatedAreaRange(FoilReqTag tag) =>
        tag.Kind == "@inferred" && tag.Rationale is { } why && why.StartsWith(AreaRange, StringComparison.Ordinal)
        && why[AreaRange.Length..].Replace("cm2", "", StringComparison.Ordinal).Split(" and ") is [var low, var high]
        && double.TryParse(low, NumberStyles.Float, CultureInfo.InvariantCulture, out double least) && double.TryParse(high, NumberStyles.Float, CultureInfo.InvariantCulture, out double most)
            ? (least, most) : null;

    /// <summary>The rationale of a number that Workbench puts in the place of a wish. It judges no wing.</summary>
    public const string OwnValueForWish = "Workbench's own value for your wish";

    private static bool SeedRequested(string text) =>
        SeedIntentRegex.IsMatch(text) && (!PostSeedPlanformEditCueRegex.IsMatch(text) || RequestsExplicitNewWingReset(text)) || RequestsExplicitNewWingReset(text);

    /// <summary>An offline <c>/seed</c> command compiled from a brief, plus any read brief items that <c>/seed</c> does not apply and why (FR-360).</summary>
    public sealed record OfflinePresetCommand(string Command, IReadOnlyList<string> NotUsed);

    /// <summary>
    /// Compiles a <see cref="FoilReq2Document"/> (and the same <see cref="WingRequest"/> numbers from <see cref="WingRequestReader"/>)
    /// into an executable deterministic <c>/seed</c> slash command, carrying tip share, root chord, tip rounding, and envelope targets,
    /// and naming every read item that <c>/seed</c> cannot apply with its reason (FR-360).
    /// </summary>
    public static OfflinePresetCommand CompileOfflinePreset(
        FoilReq2Document? doc,
        WingRequest? request = null,
        bool acknowledgeFlagged = true,
        string? rawText = null)
    {
        if (doc is null && request is null)
            return new(acknowledgeFlagged ? "/seed wingfoil-race --acknowledge-flagged" : "/seed wingfoil-race", []);

        string purpose = string.IsNullOrWhiteSpace(doc?.Brief.Discipline)
            ? "wingfoil-race"
            : doc!.Brief.Discipline.Trim().Replace('_', '-');

        var sb = new StringBuilder();
        var notUsed = new List<string>();
        sb.Append("/seed ").Append(purpose);

        WingLimit? Upper(WingLimitKind kind) => request?.Limits.Where(l => l.Kind == kind && l.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost).MinBy(l => l.Value);
        WingLimit? Lower(WingLimitKind kind) => request?.Limits.Where(l => l.Kind == kind && l.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast).MaxBy(l => l.Value);
        WingLimit? About(WingLimitKind kind) => request?.Limits.FirstOrDefault(l => l.Kind == kind && l.Relation == WingLimitRelation.About);

        // Span (--max-span)
        if ((Upper(WingLimitKind.Span) ?? About(WingLimitKind.Span)) is { } reqSpan)
        {
            double spanMm = reqSpan.Value - (reqSpan.Relation == WingLimitRelation.Below ? 1.0 : 0.0);
            double spanM = spanMm / 1000.0;
            if (spanM is >= FoilReqValidator.MinWingSpanMeters and <= FoilReqValidator.MaxWingSpanMeters)
                sb.Append(CultureInfo.InvariantCulture, $" --max-span {spanMm:0.#}mm");
        }
        else if (doc?.FindConstraint("max_span") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } spanQ } &&
            spanQ.TryToMeters(out double spanM) &&
            spanM is >= FoilReqValidator.MinWingSpanMeters and <= FoilReqValidator.MaxWingSpanMeters)
        {
            sb.Append(CultureInfo.InvariantCulture, $" --max-span {spanM * 1000.0:0.#}mm");
        }
        else if (Lower(WingLimitKind.Span) is { } minSpan)
        {
            notUsed.Add(string.Create(CultureInfo.InvariantCulture, $"span lower bound ({minSpan.Value:0.#} mm): Run offline preset only sets a maximum span"));
        }

        // Area (--area)
        if (doc?.FindConstraint("target_area") is { IsUnknown: false, Tag.Kind: "@stated" or "@inferred", Quantity: { } areaQ } &&
            areaQ.TryToSquareMeters(out double areaM2) &&
            areaM2 is >= 0.02 and <= 0.40)
        {
            sb.Append(CultureInfo.InvariantCulture, $" --area {areaM2 * 1e4:0.#}cm2");
        }

        // Aspect ratio (--ar)
        if (doc?.FindConstraint("target_ar") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } arQ } &&
            double.IsFinite(arQ.Value) &&
            arQ.Value is >= 3.0 and <= 22.0)
        {
            double ar = doc.Envelope.Where(c => c.Key == "target_ar" && c.Quantity != null).Average(c => c.Quantity!.Value);
            sb.Append(CultureInfo.InvariantCulture, $" --ar {ar:0.##}");
        }

        // Tip share / taper (--taper)
        double? taperVal = null;
        if (About(WingLimitKind.TipChordRatio) is { } tipAbout) taperVal = tipAbout.Value / 100.0;
        else if (Lower(WingLimitKind.TipChordRatio) is { } tipLow && Upper(WingLimitKind.TipChordRatio) is { } tipHigh)
            taperVal = 0.5 * (tipLow.Value + tipHigh.Value) / 100.0;
        else if (Upper(WingLimitKind.TipChordRatio) is { } tipUp)
            taperVal = tipUp.Value / 100.0 - (tipUp.Relation == WingLimitRelation.Below ? 0.001 : 0.0);
        else if (Lower(WingLimitKind.TipChordRatio) is { } tipLo)
            taperVal = tipLo.Value / 100.0 + (tipLo.Relation == WingLimitRelation.Above ? 0.001 : 0.0);
        else if (doc?.FindConstraint("taper") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } tapQ } tapCon && double.IsFinite(tapQ.Value))
            taperVal = tapQ.Value - (tapCon.Tag.Rationale == StrictLimit ? 0.001 : 0.0);
        if (taperVal is { } tap && double.IsFinite(tap) && tap is >= RecipeSeeder.MinTaper and <= RecipeSeeder.MaxTaper)
            sb.Append(CultureInfo.InvariantCulture, $" --taper {tap:0.###}");
        else if ((About(WingLimitKind.TipChord) ?? Upper(WingLimitKind.TipChord) ?? Lower(WingLimitKind.TipChord)) is { } tipMm)
            notUsed.Add(string.Create(CultureInfo.InvariantCulture, $"tip chord ({tipMm.Value:0.#} mm): Run offline preset takes taper as a share of root chord (--taper), not tip chord in mm"));

        // Root chord (--root-chord target or --max-chord ceiling)
        double? rootChordMm = null;
        bool rootChordIsTarget = false;
        if (About(WingLimitKind.RootChord) is { } rcAbout) { rootChordMm = rcAbout.Value; rootChordIsTarget = true; }
        else if (Lower(WingLimitKind.RootChord) is { } rcLow && Upper(WingLimitKind.RootChord) is { } rcHigh)
        {
            rootChordMm = 0.5 * (rcLow.Value + rcHigh.Value);
            rootChordIsTarget = true;
        }
        else if (Upper(WingLimitKind.RootChord) is { } rcUp)
            rootChordMm = rcUp.Value - (rcUp.Relation == WingLimitRelation.Below ? 1.0 : 0.0);
        if (rootChordMm is { } rcMm && double.IsFinite(rcMm) &&
            rcMm is >= RecipeSeeder.MinRootChordMeters * 1000.0 and <= RecipeSeeder.MaxRootChordMeters * 1000.0)
        {
            sb.Append(CultureInfo.InvariantCulture, $" {(rootChordIsTarget ? "--root-chord" : "--max-chord")} {rcMm:0.#}mm");
        }
        else if (Lower(WingLimitKind.RootChord) is { } rcMin && Upper(WingLimitKind.RootChord) is null && About(WingLimitKind.RootChord) is null)
        {
            notUsed.Add(string.Create(CultureInfo.InvariantCulture, $"root chord lower bound ({rcMin.Value:0.#} mm): Run offline preset only sets a maximum root chord"));
        }

        // Root thickness (--tc)
        if (doc?.FindConstraint("root_tc") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } tcQ } &&
            double.IsFinite(tcQ.Value) &&
            tcQ.Value > 0.0)
        {
            double pct = (tcQ.Unit == "%" || tcQ.Value > 1.0) ? tcQ.Value : tcQ.Value * 100.0;
            if (pct is >= 4.0 and <= 24.0)
                sb.Append(CultureInfo.InvariantCulture, $" --tc {pct:0.##}%");
        }

        // Rider mass (--rider-kg)
        if (doc?.Rider.Find("mass") is { Tag.Kind: "@stated", Quantity: { } massQ } &&
            massQ.TryToKg(out double riderKg) &&
            riderKg is > 0.0 and <= 200.0)
        {
            sb.Append(CultureInfo.InvariantCulture, $" --rider-kg {riderKg:0.#}");
        }

        // Tip rounding (--tip-round / --tip-le / --tip-te)
        if (request?.Rounding is { } round && (round.Leading || round.Trailing))
        {
            if (round.Leading && round.Trailing && round.LeadingMinMm is null && round.TrailingMinMm is null)
                sb.Append(" --tip-round");
            else
            {
                if (round.Leading && round.LeadingMinMm is null) sb.Append(" --tip-round leading");
                if (round.Trailing && round.TrailingMinMm is null) sb.Append(" --tip-round trailing");
                if (round.LeadingMinMm is > 0 and var leMm) sb.Append(CultureInfo.InvariantCulture, $" --tip-le {leMm:0.##}mm");
                if (round.TrailingMinMm is > 0 and var teMm) sb.Append(CultureInfo.InvariantCulture, $" --tip-te {teMm:0.##}mm");
            }
        }

        if (acknowledgeFlagged)
            sb.Append(" --acknowledge-flagged");

        // Speeds (not used by /seed parametric preset)
        var statedSpeeds = new List<double>();
        if (request is not null)
        {
            foreach (var s in request.Speeds.Where(s => s.Stated)) statedSpeeds.Add(s.SpeedKn);
            foreach (var c in request.Brief.Where(b => b.Field == WingBriefField.Cavitation)) statedSpeeds.Add(c.Value);
        }
        else if (doc is not null)
        {
            foreach (var o in doc.Objectives.Where(o => o.Tag.Kind == "@stated" && o.Quantity is { } q && q.TryToKnots(out _)))
                if (o.Quantity!.TryToKnots(out double kn)) statedSpeeds.Add(kn);
        }
        double[] distinctSpeeds = [.. statedSpeeds.Distinct().Order()];
        if (distinctSpeeds.Length > 0)
        {
            string joined = string.Join(", ", distinctSpeeds.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)));
            notUsed.Add($"speeds ({joined} kn): Run offline preset seeds one parametric wing without speed screening; speeds apply when you run /solve, /verdict, or /wing goal-seek");
        }

        // Requested outline / arch shape (not used by /seed parametric preset)
        bool ellipse = WingOutlineWords.AsksForShearedEllipse(rawText);
        bool gull = WingArch.AsksForGull(rawText);
        if (ellipse || gull)
        {
            string shapes = (ellipse, gull) switch { (true, true) => "sheared ellipse and gull arch", (true, false) => "sheared ellipse", _ => "gull arch" };
            notUsed.Add($"{shapes}: Run offline preset builds the standard tapered preset; use /wing goal-seek for that shape");
        }

        return new(sb.ToString(), notUsed);
    }

    /// <summary>
    /// Compiles a <see cref="FoilReq2Document"/> into an executable deterministic <c>/seed</c> slash command
    /// carrying stated envelope and rider constraints so seeding from a brief honors every stated target.
    /// </summary>
    public static string BuildSeedCommand(FoilReq2Document? doc, bool acknowledgeFlagged = true, WingRequest? request = null) =>
        CompileOfflinePreset(doc, request, acknowledgeFlagged).Command;

    /// <summary>
    /// Returns true when a prompt on an already-open wing expresses a geometry modification attempt rather than a Stage-1
    /// riding-condition brief update, preventing discipline/maneuver keywords inside edit prose (e.g. "for tighter wave turns")
    /// from silently swallowing the edit as a brief note.
    /// </summary>
    public static bool LooksLikeOpenWingEditAttempt(string? rawText) =>
        !string.IsNullOrWhiteSpace(rawText) &&
        !RequestsExplicitNewWingReset(rawText) &&
        (PostSeedPlanformEditCueRegex.IsMatch(rawText) || OpenWingGeometryEditVerbRegex.IsMatch(rawText));

    private const string PlainWingfoil = @"\b(?:wing[ -]?foil(?:s|ers?|ing)?|winging|hand\s+wing|wind\s+range)\b";

    /// <summary>
    /// What the words leave open about the discipline: null when they name one, "wingfoil" when they say wing foiling and no style,
    /// and "none" when they name none that Workbench knows. The caller names what is assumed.
    /// </summary>
    public static string? OpenDiscipline(string? text) => string.IsNullOrWhiteSpace(text) || TryDetectDiscipline(text = WingRequestReader.WithoutQuotations(text), out _) ? null
        : Regex.IsMatch(text, PlainWingfoil, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? "wingfoil" : "none";

    private static bool TryDetectDiscipline(string rawText, out string? discipline)
    {
        discipline = null;
        string cleaned = DeemphasizedClauseRegex.Replace(rawText, " ");

        // Explicit craft families with unique FoilReq discipline IDs
        if (Regex.IsMatch(cleaned, @"\b(?:e-?foil(?:s|ing)?|electric\s+(?:hydro)?foil(?:s|ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "e-foil";
            return true;
        }
        if (Regex.IsMatch(cleaned, @"\b(?:kite[\s-]?foil(?:s|ers?|ing)?|formula\s+kite|kiting|kite\s?surf(?:ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "kitefoil";
            return true;
        }
        if (Regex.IsMatch(cleaned, @"\bpara[\s-]?wing(?:s|ing)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "parawing";
            return true;
        }
        if (Regex.IsMatch(cleaned, @"\b(?:wake[\s-]?foil(?:s|ing)?|boat\s+wake|wake\s?surf(?:ing)?|behind\s+(?:a|the)\s+boat)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "wakefoil";
            return true;
        }

        bool isWindfoil = Regex.IsMatch(cleaned, @"\b(?:wind[\s-]?foil(?:s|ers?|ing)?|iq-?foil(?:ing)?|wind\s?surf(?:ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool isWingfoil = Regex.IsMatch(cleaned, PlainWingfoil, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Inspect explicit "purpose ..." clause first if present, falling back to cleaned body
        string purposeFocus = PurposeClauseRegex.Match(cleaned) is { Success: true } pm
            ? pm.Groups[1].Value + " " + cleaned
            : cleaned;

        bool hasFreeride = Regex.IsMatch(purposeFocus, @"\b(?:free-?rid(?:e|ing)|bump\s+and\s+jump|bump-?and-?jump|all-?round|cruis(?:e|ing))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool hasWave = Regex.IsMatch(purposeFocus, @"\b(?:waves?|wave-?riding|surf(?:ing|-?foil)?|double\s+overhead|waist\s+high|carv(?:e|ing)|rail-to-rail|cutbacks?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool hasDownwind = Regex.IsMatch(purposeFocus, @"\b(?:down-?wind(?:ing|er|ers)?|dw\s+sup|open-?ocean\s+swell)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool hasPump = Regex.IsMatch(purposeFocus, @"\b(?:dock[\s-]?start(?:s|ing)?|pump[\s-]?foil(?:ing)?|flatwater\s+pump)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool hasRace = Regex.IsMatch(purposeFocus, @"\b(?:rac(?:e|ing)|course\s+rac|slalom|gwa\s+race)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        if (isWindfoil)
        {
            discipline = hasFreeride ? "windfoil-freeride" : "windfoil-race";
            return true;
        }

        if (hasPump && !hasWave && !hasFreeride)
        {
            discipline = "pump";
            return true;
        }

        if (hasDownwind && !hasFreeride && !hasWave)
        {
            discipline = "downwind";
            return true;
        }

        if (hasFreeride && hasWave)
        {
            // Both freeride/bump-and-jump and wave riding stated: wingfoil-freeride gives the balanced wave/bump-and-jump preset;
            // if explicitly prone/surf without wingfoil, use wingfoil-freeride as the closest multi-purpose wingfoil preset.
            discipline = "wingfoil-freeride";
            return true;
        }

        if (hasFreeride)
        {
            discipline = "wingfoil-freeride";
            return true;
        }

        if (hasWave)
        {
            discipline = isWingfoil ? "wingfoil-surf" : "surffoil";
            return true;
        }

        if (hasRace)
        {
            discipline = "wingfoil-race";
            return true;
        }

        return false;
    }

    /// <summary>
    /// Returns true only when <paramref name="rawText"/> explicitly requests creating/seeding a fresh foil or starting over,
    /// guarding an already-open edited wing against accidental re-seeding on edit prompts (S1).
    /// </summary>
    public static bool RequestsExplicitNewWingReset(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return false;
        string cleaned = NegatedNewWingClauseRegex.Replace(rawText, " ");
        return ExplicitNewWingResetRegex.IsMatch(cleaned);
    }

    private static void ReplaceOrAdd<T>(List<T> list, Predicate<T> match, T item)
    {
        int idx = list.FindIndex(match);
        if (idx >= 0) list[idx] = item;
        else list.Add(item);
    }

    private static FoilReq2Document CreateDefaultBaseline()
    {
        var defaulted = new FoilReqTag("@defaulted");
        return new FoilReq2Document(
            FoilReq2Document.CurrentVersion,
            new FoilReqBrief("wingfoil-race", "advanced"),
            new FoilReqRider([new FoilReqRiderField("mass", new FoilReqQty(85.0, "kg"), defaulted)]),
            new FoilReqWater("salt", defaulted, new FoilReqQty(15.0, "C"), defaulted),
            [new FoilReqConstraint("max_span", "<=", new FoilReqQty(1050.0, "mm"), false, new FoilReqPriority("soft", 0.8), defaulted)],
            new FoilReqStiffnessBlock(
                StiffnessConstructions.SkinOverCore,
                defaulted,
                "ud-hm-carbon-175",
                defaulted,
                new FoilReqQty(15.0, "deg"),
                defaulted,
                new FoilReqQty(1.2, "mm"),
                defaulted,
                new FoilReqConstraint("max_tip_deflection", "<=", new FoilReqQty(2.0, "%"), false, new FoilReqPriority("soft", 0.8), defaulted),
                Scope: FoilReq2Document.SizingOnlyScope),
            [],
            [
                new FoilReqObjective("cavitation_ceiling", ">=", new FoilReqQty(28.0, "kn"), null, false, new FoilReqPriority("high"), defaulted),
                new FoilReqObjective("takeoff_speed", "<=", new FoilReqQty(10.0, "kn"), null, false, new FoilReqPriority("medium"), defaulted)
            ],
            [],
            []);
    }
}
