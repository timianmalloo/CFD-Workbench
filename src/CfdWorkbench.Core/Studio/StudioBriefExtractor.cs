using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Core.Studio;

/// <summary>Result of deterministic plain-English brief extraction into <see cref="FoilReq2Document"/>.</summary>
public sealed record StudioBriefExtractionResult(
    bool MatchedAnyField,
    bool RequestsImmediateSeed,
    FoilReq2Document Document,
    IReadOnlyList<string> SummaryParts);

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

    private static readonly Regex GearMassRegex = new(
        @"\b(?:board(?:,\s*wing\s+and\s+additional\s+components|\s+and\s+foil)?|gear|kit|foil)\s+weigh(?:t|s)?\s*(?:less\s+than|under|below|<=?|:|=|of)?\s*(\d+(?:\.\d+)?)\s*kg\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex FoilMassRegex = new(
        @"\b(?:total\s+)?foil\s+(?:mass|weight)\s*(?:less\s+than|under|below|<=?|:|=|of)?\s*(\d+(?:\.\d+)?)\s*kg\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RiderMassNounBeforeRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(?:kg|kilos?)\b\s+(?:rider|pilot|surfer|foiler|person|body)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RiderMassBareRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(?:kg|kilos?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RiderMassAfterRegex = new(
        @"\b(?:rider|pilot|body\s*weight|weight|mass)\b[^0-9\n]{0,18}?(\d+(?:\.\d+)?)\s*(?:kg|kilos?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MaxSpanComparatorWithSpanWordRegex = new(
        @"(?:\b(?:must\s+)?(?:be\s+|stay\s+|keep\s+)?(?:under|below|less\s+than|no\s+more\s+than|at\s+most|up\s+to|<=|<)|\b(?:must\s+)?not\s+exceed|\bmax(?:imum)?)\s*(\d+(?:\.\d+)?)\s*(mm|cm|m)\b\s+(?:in\s+)?(?:max(?:imum)?\s+)?(?:wing\s*)?span\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MaxSpanAfterWordRegex = new(
        @"\b(?:max(?:imum)?\s+)?(?:wing\s*)?span\b[^0-9\n.;]{0,32}?(?:(?:must\s+)?(?:be\s+|not\s+exceed\s+|stay\s+)?(?:under|below|less\s+than|no\s+more\s+than|at\s+most|up\s+to|around|about|of|max(?:imum)?|~|<=|<|:|=)\s*)?~?\s*(\d+(?:\.\d+)?)\s*(mm|cm|m)?\b(?!\s*(?:2|\u00B2|/s|%|kn|kts?|knots?|kg|deg))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MaxSpanTrailingWordRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(mm|cm|m)\s+(?:in\s+)?(?:max(?:imum)?\s+)?(?:wing\s*)?span\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HigherAspectRatioCapRegex = new(
        @"\b(?:higher|high)\s+(?:aspect\s+ratio|ar)\b[^0-9\n.;]{0,40}?\b(?:not\s+above|no\s+more\s+than|under|below|at\s+most|<=|<)\s*(\d+(?:\.\d+)?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AreaRangeRegex = new(
        @"(?:\bbetween\s+(\d+(?:\.\d+)?)\s*(?:cm2|cm\u00B2|m2|m\u00B2)?\s+and\s+(\d+(?:\.\d+)?)\s*(cm2|cm\u00B2|m2|m\u00B2)|\b(\d+(?:\.\d+)?)\s*(?:cm2|cm\u00B2|m2|m\u00B2)?\s*(?:to|-|\.\.|\u2013)\s*(\d+(?:\.\d+)?)\s*(cm2|cm\u00B2|m2|m\u00B2))(?![A-Za-z0-9_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CompactAreaRegex = new(
        @"\b(?:smaller\s+is\s+better|compact|as\s+small\s+as)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AreaRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(cm2|cm\u00B2|m2|m\u00B2)(?![A-Za-z0-9_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AspectRatioRangeRegex = new(
        @"\b(?:aspect\s+ratio|ar)\b\s*(?:(?<between>between)|above|of|:|=)?\s*(\d+(?:\.\d+)?)\s*(?:to|-|\.\.|\u2013|but\s+no\s+more\s+than|(?(between)and|(?!)))\s*(\d+(?:\.\d+)?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AspectRatioRegex = new(
        @"\b(?:aspect\s+ratio|ar)\s*(>=|<=|>|<|~|=|:|of|around|about|over|above|at\s+least|under|below|at\s+most)?\s*(\d+(?:\.\d+)?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RootThicknessRangeRegex = new(
        @"\b(?:root\s+)?(?:t\s*/\s*c|thickness)\b[^0-9\n.;]{0,20}?(\d+(?:\.\d+)?)\s*%?\s*(?:to|-|\.\.|\u2013)\s*(\d+(?:\.\d+)?)\s*%",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RootThicknessRegex = new(
        @"\b(?:root\s+)?(?:t\s*/\s*c|thickness)\s*(>=|<=|>|<|~|=|:|of|around|about|over|above|at\s+least|under|below|at\s+most)?\s*(\d+(?:\.\d+)?)\s*%",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CavitationBeforeRegex = new(
        @"\b(?:min(?:imum)?\s+)?cavitation(?:\s+(?:speed|ceiling|threshold|onset|floor|margin))?[^0-9\n]{0,18}?(\d+(?:\.\d+)?)\s*(?:kn|kts|knots?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CavitationAfterRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(?:kn|kts|knots?)\s+cavitation\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SpeedRangeRegex = new(
        @"\b(?:foiling\s+)?(?:velocity|speed)\s+range[^0-9\n]{0,16}?(\d+(?:\.\d+)?)\s*(?:kn|kts|knots?)?\s*(?:to|-|\.\.)\s*(\d+(?:\.\d+)?)\s*(?:kn|kts|knots?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TakeoffSpeedRegex = new(
        @"\b(?:take-?off|stall|low-?end)[\s_]*(?:speed|velocity)?[^0-9\n]{0,16}?(\d+(?:\.\d+)?)\s*(?:kn|kts?|knots?)\b(?!\s+of\s+(?:true\s+)?wind\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WindSpeedRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(?:kn|kts?|knots?)\s+of\s+(?:true\s+)?wind\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WaveDropSpeedRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(?:kn|kts|knots?)\s+(?:steep\s+|wave\s+)?drops?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DepthBeforeRegex = new(
        @"\b(\d+(?:\.\d+)?)\s*(cm|mm|m)\b(?!/)\s*(?:deep|depth|submerg\w*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DepthAfterRegex = new(
        @"\b(?:depth|submerg\w*)\D{0,18}?(\d+(?:\.\d+)?)\s*(cm|mm|m)\b(?!/)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Character sets for the Celsius reader: every dash, the vulgar fractions, and blanks that stay on one line.
    private const string Dash = @"\-\u2010-\u2015\u2212\uFE58\uFE63\uFF0D";
    private const string Fraction = @"\u00BC-\u00BE\u2150-\u215E";
    private const string Blank = @"[^\S\n]*";
    private const string ExplicitCelsius = @"(?:\u00B0\s*C|degrees?\s*C(?:elsius)?|celsius)\b";
    private const string Celsius = @"(?:" + ExplicitCelsius + @"|(?<bare>(?-i:C)\b))";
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
            double magnitude = double.Parse(number.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            return new FoilReqQty(sign.Groups["minus"].Success && magnitude > 0 ? -magnitude : magnitude, "C");
        }
        if (CelsiusWithoutNumberRegex.Match(text) is { Success: true } words) unreadable = words.Value.Trim();
        return null;
    }

    private static readonly Regex HighStiffnessRegex = new(
        @"\b(?:stiff(?:er|ness)?|jump(?:ed|ing|s)?\s+high|high\s+jumps?|hm\s+carbon|high[- ]modulus)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static StudioBriefExtractionResult ExtractFromPlainText(string? rawText, FoilReq2Document? baseline = null)
    {
        var baseDoc = baseline ?? CreateDefaultBaseline();
        if (string.IsNullOrWhiteSpace(rawText))
            return new StudioBriefExtractionResult(false, false, baseDoc, []);

        string text = rawText.Trim();
        var stated = new FoilReqTag("@stated");
        var summaries = new List<string>();
        bool matched = false;

        // 1. Discipline
        var brief = baseDoc.Brief;
        if (TryDetectDiscipline(text, out string? detectedDiscipline) && detectedDiscipline is not null)
        {
            brief = brief with { Discipline = detectedDiscipline };
            matched = true;
            summaries.Add(detectedDiscipline);
        }

        // 2. Rider mass
        var riderFields = baseDoc.Rider.Fields.ToList();
        var foil = FoilMassRegex.Match(text);
        if (!foil.Success) foil = GearMassRegex.Match(text);
        if (foil.Success &&
            TryParseDouble(foil.Groups[1].Value, out double foilKg) && foilKg is > 0 and <= 200)
        {
            var tag = Regex.IsMatch(foil.Value, @"less\s+than|under|below|<", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                ? stated with { Rationale = "Upper limit" } : stated;
            ReplaceOrAdd(riderFields, f => f.Key == "foil_mass",
                new FoilReqRiderField("foil_mass", new FoilReqQty(foilKg, "kg"), tag));
            summaries.Add(foil.Value);
            matched = true;
        }
        if (TryExtractRiderMassKg(GearMassRegex.Replace(FoilMassRegex.Replace(text, " "), " "), out double riderKg))
        {
            ReplaceOrAdd(
                riderFields,
                f => f.Key == "mass",
                new FoilReqRiderField("mass", new FoilReqQty(riderKg, "kg"), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"{riderKg:0.#} kg rider"));
        }

        // 3. Water properties
        var water = baseDoc.Water;
        if (Regex.IsMatch(text, @"\b(?:fresh\s*water|lake|river)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            water = water with { Kind = "fresh", KindTag = stated };
            matched = true;
        }
        else if (Regex.IsMatch(text, @"\b(?:salt\s*water|sea\s*water|ocean|coastal)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            water = water with { Kind = "salt", KindTag = stated };
            matched = true;
        }

        if (ReadTemperature(text) is { Value: >= 0 and <= 50 } temperature)
        {
            water = water with { Temp = temperature, TempTag = stated };
            matched = true;
        }

        var depthMatch = DepthBeforeRegex.Match(text);
        if (!depthMatch.Success) depthMatch = DepthAfterRegex.Match(text);
        if (depthMatch.Success && TryParseDouble(depthMatch.Groups[1].Value, out double depthVal) && depthVal > 0.0)
        {
            double depthM = depthMatch.Groups[2].Value.ToLowerInvariant() switch
            {
                "cm" => depthVal * 0.01,
                "mm" => depthVal * 0.001,
                _ => depthVal
            };
            if (depthM is >= 0.05 and <= 3.0)
            {
                water = water with { DepthRef = new FoilReqQty(Math.Round(depthM, 4), "m"), DepthRefTag = stated, DepthExplicitUnknown = false };
                matched = true;
            }
        }

        // 4. Envelope constraints (max_span, target_area, target_ar, root_tc)
        var envelope = baseDoc.Envelope.ToList();
        if (TryExtractMaxSpan(text, out FoilReqQty? spanQty) && spanQty is not null)
        {
            ReplaceOrAdd(
                envelope,
                c => c.Key == "max_span",
                new FoilReqConstraint("max_span", "<=", spanQty, false, new FoilReqPriority("hard"), stated));
            matched = true;
            summaries.Add($"span <= {spanQty.Format()}");
        }

        bool matchedArea = false;
        foreach (Match rangeAreaMatch in AreaRangeRegex.Matches(text))
        {
            string minTok = rangeAreaMatch.Groups[1].Success ? rangeAreaMatch.Groups[1].Value : rangeAreaMatch.Groups[4].Value;
            string maxTok = rangeAreaMatch.Groups[1].Success ? rangeAreaMatch.Groups[2].Value : rangeAreaMatch.Groups[5].Value;
            string unitTok = rangeAreaMatch.Groups[1].Success ? rangeAreaMatch.Groups[3].Value : rangeAreaMatch.Groups[6].Value;
            if (!TryParseDouble(minTok, out double aMin) ||
                !TryParseDouble(maxTok, out double aMax) ||
                aMin <= 0.0 || aMax < aMin)
                continue;
            string rawUnit = unitTok.ToLowerInvariant();
            double factor = rawUnit.StartsWith('m') ? 10_000.0 : 1.0;
            double targetCm2 = (CompactAreaRegex.IsMatch(text) ? aMin + 0.35 * (aMax - aMin) : 0.5 * (aMin + aMax)) * factor;
            if (targetCm2 is >= 250.0 and <= 3500.0)
            {
                var areaQty = new FoilReqQty(Math.Round(targetCm2, 1), "cm2");
                ReplaceOrAdd(
                    envelope,
                    c => c.Key == "target_area",
                    new FoilReqConstraint("target_area", "~", areaQty, false, new FoilReqPriority("soft", 0.85), stated));
                matched = true;
                matchedArea = true;
                summaries.Add($"area ~ {areaQty.Format()}");
                break;
            }
        }

        if (!matchedArea)
        {
            foreach (Match areaMatch in AreaRegex.Matches(text))
            {
                if (!TryParseDouble(areaMatch.Groups[1].Value, out double areaVal) || areaVal <= 0.0)
                    continue;
                string rawUnit = areaMatch.Groups[2].Value.ToLowerInvariant();
                double cm2 = rawUnit.StartsWith('m') ? areaVal * 10_000.0 : areaVal;
                if (cm2 is >= 250.0 and <= 3500.0)
                {
                    var areaQty = new FoilReqQty(Math.Round(cm2, 1), "cm2");
                    ReplaceOrAdd(
                        envelope,
                        c => c.Key == "target_area",
                        new FoilReqConstraint("target_area", "~", areaQty, false, new FoilReqPriority("soft", 0.85), stated));
                    matched = true;
                    summaries.Add($"area ~ {areaQty.Format()}");
                    break;
                }
            }
        }

        var tip = Regex.Match(text, @"(?i)\btip\s+chord\s+(less\s+than\s+|<\s*)?(\d+(?:\.\d+)?)\s*%\s+of\s+(?:the\s+)?root\b");
        if (tip.Success && TryParseDouble(tip.Groups[2].Value, out double percent) && percent is >= 2 and <= 100)
        {
            ReplaceOrAdd(envelope, c => c.Key == "taper", new FoilReqConstraint("taper",
                tip.Groups[1].Success ? "<=" : "~", new FoilReqQty(percent / 100, null), false, new FoilReqPriority("soft", 0.85), stated));
            summaries.Add(tip.Value);
            matched = true;
        }

        if (AspectRatioRangeRegex.Match(text) is { Success: true } arRange &&
            TryParseDouble(arRange.Groups[1].Value, out double arLo) &&
            TryParseDouble(arRange.Groups[2].Value, out double arHi) &&
            arHi >= arLo && arLo >= 3 && arHi <= 22)
        {
            envelope.RemoveAll(c => c.Key == "target_ar");
            envelope.Add(new FoilReqConstraint("target_ar", ">=", new FoilReqQty(arLo, null), false, new FoilReqPriority("hard"), stated));
            envelope.Add(new FoilReqConstraint("target_ar", "<=", new FoilReqQty(arHi, null), false, new FoilReqPriority("hard"), stated));
            matched = true;
            summaries.Add(FormattableString.Invariant($"AR {arLo:0.##} to {arHi:0.##}"));
        }
        else if (HigherAspectRatioCapRegex.Match(text) is { Success: true } hiArCap &&
                 TryParseDouble(hiArCap.Groups[1].Value, out double arCap) &&
                 arCap is >= 4.0 and <= 22.0)
        {
            double preferredLo = Math.Round(Math.Max(3.5, arCap - 0.8), 2);
            envelope.RemoveAll(c => c.Key == "target_ar");
            envelope.Add(new FoilReqConstraint("target_ar", ">=", new FoilReqQty(preferredLo, null), false, new FoilReqPriority("soft", 0.9), stated));
            envelope.Add(new FoilReqConstraint("target_ar", "<=", new FoilReqQty(Math.Round(arCap, 2), null), false, new FoilReqPriority("hard"), stated));
            matched = true;
            summaries.Add(FormattableString.Invariant($"AR {preferredLo:0.##} to {arCap:0.##}"));
        }
        else if (AspectRatioRegex.Match(text) is { Success: true } arMatch &&
                 TryParseDouble(arMatch.Groups[2].Value, out double arVal) &&
                 arVal is >= 3.0 and <= 22.0)
        {
            envelope.RemoveAll(c => c.Key == "target_ar");
            string arComp = NormalizeFoilReqComparator(arMatch.Groups[1].Value);
            var arQty = new FoilReqQty(Math.Round(arVal, 2), null);
            envelope.Add(new FoilReqConstraint("target_ar", arComp, arQty, false, new FoilReqPriority("soft", 0.85), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"AR {arComp} {arVal:0.##}"));
        }

        if (RootThicknessRangeRegex.Match(text) is { Success: true } tcRange &&
            TryParseDouble(tcRange.Groups[1].Value, out double tcLo) &&
            TryParseDouble(tcRange.Groups[2].Value, out double tcHi) &&
            tcHi >= tcLo &&
            0.5 * (tcLo + tcHi) is >= 4.0 and <= 24.0)
        {
            double tcMid = Math.Round(0.5 * (tcLo + tcHi), 2);
            var tcQty = new FoilReqQty(tcMid, "%");
            ReplaceOrAdd(
                envelope,
                c => c.Key == "root_tc",
                new FoilReqConstraint("root_tc", "~", tcQty, false, new FoilReqPriority("soft", 0.85), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"root t/c ~ {tcMid:0.#}%"));
        }
        else if (RootThicknessRegex.Match(text) is { Success: true } tcMatch &&
                 TryParseDouble(tcMatch.Groups[2].Value, out double tcPct) &&
                 tcPct is >= 4.0 and <= 24.0)
        {
            string tcComp = NormalizeFoilReqComparator(tcMatch.Groups[1].Value);
            var tcQty = new FoilReqQty(Math.Round(tcPct, 2), "%");
            ReplaceOrAdd(
                envelope,
                c => c.Key == "root_tc",
                new FoilReqConstraint("root_tc", tcComp, tcQty, false, new FoilReqPriority("soft", 0.85), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"root t/c {tcComp} {tcPct:0.#}%"));
        }

        // 5. Speed & cavitation objectives
        var objectives = baseDoc.Objectives.ToList();
        var cavMatch = CavitationBeforeRegex.Match(text);
        if (!cavMatch.Success) cavMatch = CavitationAfterRegex.Match(text);
        if (cavMatch.Success && TryParseDouble(cavMatch.Groups[1].Value, out double cavKn) && cavKn is >= 10.0 and <= 60.0)
        {
            var cavQty = new FoilReqQty(cavKn, "kn");
            ReplaceOrAdd(
                objectives,
                o => o.Key == "cavitation_ceiling",
                new FoilReqObjective("cavitation_ceiling", ">=", cavQty, null, false, new FoilReqPriority("high"), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"cavitation >= {cavKn:0.#} kn"));
        }

        if (SpeedRangeRegex.Match(text) is { Success: true } rangeMatch &&
            TryParseDouble(rangeMatch.Groups[1].Value, out double minKn) &&
            TryParseDouble(rangeMatch.Groups[2].Value, out double maxKn) &&
            minKn > 0.0 && maxKn >= minKn && maxKn <= 60.0)
        {
            ReplaceOrAdd(
                objectives,
                o => o.Key == "takeoff_speed",
                new FoilReqObjective("takeoff_speed", "<=", new FoilReqQty(minKn, "kn"), null, false, new FoilReqPriority("high"), stated));
            ReplaceOrAdd(
                objectives,
                o => o.Key == "top_speed",
                new FoilReqObjective("top_speed", ">=", new FoilReqQty(maxKn, "kn"), null, false, new FoilReqPriority("medium"), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"speed {minKn:0.#}-{maxKn:0.#} kn"));
        }
        else if (TakeoffSpeedRegex.Match(text) is { Success: true } toMatch &&
                 TryParseDouble(toMatch.Groups[1].Value, out double toKn) &&
                 toKn is >= 3.0 and <= 25.0)
        {
            ReplaceOrAdd(
                objectives,
                o => o.Key == "takeoff_speed",
                new FoilReqObjective("takeoff_speed", "<=", new FoilReqQty(toKn, "kn"), null, false, new FoilReqPriority("high"), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"takeoff <= {toKn:0.#} kn"));
        }
        else if (baseDoc.FindObjective("takeoff_speed")?.Tag.Kind != "@stated" &&
                 WindSpeedRegex.Match(text) is { Success: true } wind &&
                 TryParseDouble(wind.Groups[1].Value, out double windKn) && windKn > 0)
        {
            double releaseKn = Math.Max(10.2, Math.Round(windKn * 1.04, 1));
            double peakKn = Math.Round(Math.Max(21.0, windKn * 2.1), 1);
            var inferred = new FoilReqTag("@inferred");
            ReplaceOrAdd(objectives, o => o.Key == "takeoff_speed",
                new FoilReqObjective("takeoff_speed", "<=", new FoilReqQty(releaseKn, "kn"), null, false, new FoilReqPriority("high"), inferred));
            if (baseDoc.FindObjective("top_speed")?.Tag.Kind != "@stated")
                ReplaceOrAdd(objectives, o => o.Key == "top_speed",
                    new FoilReqObjective("top_speed", ">=", new FoilReqQty(peakKn, "kn"), null, false, new FoilReqPriority("medium"), inferred));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"takeoff <= {releaseKn:0.#} kn from {windKn:0.#} kn wind"));
        }

        var cruise = Regex.Match(text, @"(?i)\bcruise(?: speed)?\s*(\d+(?:\.\d+)?)\s*(?:to|-|\.\.|–)\s*(\d+(?:\.\d+)?)\s*(?:kn|kts?|knots?)\b");
        if (cruise.Success && TryParseDouble(cruise.Groups[1].Value, out double low) &&
            TryParseDouble(cruise.Groups[2].Value, out double high) && low > 0 && high > low && high <= 50)
        {
            ReplaceOrAdd(objectives, o => o.Key == "cruise_speed", new FoilReqObjective("cruise_speed", "~",
                new FoilReqQty((low + high) / 2, "kn"), null, false, new FoilReqPriority("high"), stated));
            summaries.Add(cruise.Value);
            matched = true;
        }
        var top = Regex.Match(text, @"(?i)\btop\s+speed\s*(?:>=?|of)?\s*(\d+(?:\.\d+)?)\s*(?:kn|kts?|knots?)\b");
        if (top.Success && TryParseDouble(top.Groups[1].Value, out double topKn) && topKn is > 0 and <= 50)
        {
            ReplaceOrAdd(objectives, o => o.Key == "top_speed", new FoilReqObjective("top_speed", ">=",
                new FoilReqQty(topKn, "kn"), null, false, new FoilReqPriority("medium"), stated));
            summaries.Add(top.Value);
            matched = true;
        }

        if (WaveDropSpeedRegex.Match(text) is { Success: true } dropMatch &&
            TryParseDouble(dropMatch.Groups[1].Value, out double dropKn) &&
            dropKn is >= 8.0 and <= 50.0)
        {
            ReplaceOrAdd(
                objectives,
                o => o.Key == "drop_speed",
                new FoilReqObjective("drop_speed", ">=", new FoilReqQty(dropKn, "kn"), null, false, new FoilReqPriority("high"), stated));
            matched = true;
            summaries.Add(string.Create(CultureInfo.InvariantCulture, $"drop >= {dropKn:0.#} kn"));
        }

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
                MaxTipDeflection = new FoilReqConstraint(
                    "max_tip_deflection",
                    "<=",
                    new FoilReqQty(1.5, "%"),
                    false,
                    new FoilReqPriority("soft", 0.9),
                    stated),
                Scope = FoilReq2Document.SizingOnlyScope
            };
            matched = true;
            summaries.Add("high-modulus stiffness sizing");
        }

        bool requestsSeed = (SeedIntentRegex.IsMatch(text) &&
                             (!PostSeedPlanformEditCueRegex.IsMatch(text) || RequestsExplicitNewWingReset(text))) ||
                            RequestsExplicitNewWingReset(text);
        if (!matched)
            return new StudioBriefExtractionResult(false, requestsSeed, baseDoc, []);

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
            return new StudioBriefExtractionResult(false, false, baseDoc, []);

        var validation = FoilReq2Validator.Validate(reparsed.Document);
        if (validation.HasBlockingError)
            return new StudioBriefExtractionResult(false, false, baseDoc, []);

        return new StudioBriefExtractionResult(true, requestsSeed, reparsed.Document, summaries);
    }

    /// <summary>
    /// Compiles a <see cref="FoilReq2Document"/> into an executable deterministic <c>/seed</c> slash command
    /// carrying stated envelope and rider constraints so seeding from a brief honors every stated target.
    /// </summary>
    public static string BuildSeedCommand(FoilReq2Document? doc, bool acknowledgeFlagged = true)
    {
        if (doc is null)
            return acknowledgeFlagged ? "/seed wingfoil-race --acknowledge-flagged" : "/seed wingfoil-race";

        string purpose = string.IsNullOrWhiteSpace(doc.Brief.Discipline)
            ? "wingfoil-race"
            : doc.Brief.Discipline.Trim().Replace('_', '-');

        var sb = new StringBuilder();
        sb.Append("/seed ").Append(purpose);

        if (doc.FindConstraint("max_span") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } spanQ } &&
            spanQ.TryToMeters(out double spanM) &&
            spanM is >= FoilReqValidator.MinWingSpanMeters and <= FoilReqValidator.MaxWingSpanMeters)
        {
            sb.Append(CultureInfo.InvariantCulture, $" --max-span {spanM * 1000.0:0.#}mm");
        }

        if (doc.FindConstraint("target_area") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } areaQ } &&
            areaQ.TryToSquareMeters(out double areaM2) &&
            areaM2 is >= 0.02 and <= 0.40)
        {
            sb.Append(CultureInfo.InvariantCulture, $" --area {areaM2 * 1e4:0.#}cm2");
        }

        if (doc.FindConstraint("target_ar") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } arQ } &&
            double.IsFinite(arQ.Value) &&
            arQ.Value is >= 3.0 and <= 22.0)
        {
            double ar = doc.Envelope.Where(c => c.Key == "target_ar" && c.Quantity != null).Average(c => c.Quantity!.Value);
            sb.Append(CultureInfo.InvariantCulture, $" --ar {ar:0.##}");
        }

        if (doc.FindConstraint("root_tc") is { IsUnknown: false, Tag.Kind: "@stated", Quantity: { } tcQ } &&
            double.IsFinite(tcQ.Value) &&
            tcQ.Value > 0.0)
        {
            double pct = (tcQ.Unit == "%" || tcQ.Value > 1.0) ? tcQ.Value : tcQ.Value * 100.0;
            if (pct is >= 4.0 and <= 24.0)
                sb.Append(CultureInfo.InvariantCulture, $" --tc {pct:0.##}%");
        }

        if (doc.Rider.Find("mass") is { Tag.Kind: "@stated", Quantity: { } massQ } &&
            massQ.TryToKg(out double riderKg) &&
            riderKg is > 0.0 and <= 200.0)
        {
            sb.Append(CultureInfo.InvariantCulture, $" --rider-kg {riderKg:0.#}");
        }

        if (acknowledgeFlagged)
            sb.Append(" --acknowledge-flagged");

        return sb.ToString();
    }

    /// <summary>
    /// Returns true when a prompt on an already-open wing expresses a geometry modification attempt rather than a Stage-1
    /// riding-condition brief update, preventing discipline/maneuver keywords inside edit prose (e.g. "for tighter wave turns")
    /// from silently swallowing the edit as a brief note.
    /// </summary>
    public static bool LooksLikeOpenWingEditAttempt(string? rawText) =>
        !string.IsNullOrWhiteSpace(rawText) &&
        !RequestsExplicitNewWingReset(rawText) &&
        (PostSeedPlanformEditCueRegex.IsMatch(rawText) || OpenWingGeometryEditVerbRegex.IsMatch(rawText));

    private static bool TryDetectDiscipline(string rawText, out string? discipline)
    {
        discipline = null;
        string cleaned = DeemphasizedClauseRegex.Replace(rawText, " ");

        // Explicit craft families with unique FoilReq discipline IDs
        if (Regex.IsMatch(cleaned, @"\b(?:e-?foil|electric\s+foil)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "e-foil";
            return true;
        }
        if (Regex.IsMatch(cleaned, @"\b(?:kite-?foil|formula\s+kite)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "kitefoil";
            return true;
        }
        if (Regex.IsMatch(cleaned, @"\bpara-?wing\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "parawing";
            return true;
        }
        if (Regex.IsMatch(cleaned, @"\b(?:wake-?foil|boat\s+wake)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            discipline = "wakefoil";
            return true;
        }

        bool isWindfoil = Regex.IsMatch(cleaned, @"\b(?:wind-?foil|iqfoil)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool isWingfoil = Regex.IsMatch(cleaned, @"\b(?:wing[ -]?foil(?:ing)?|hand\s+wing|wind\s+range)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Inspect explicit "purpose ..." clause first if present, falling back to cleaned body
        string purposeFocus = PurposeClauseRegex.Match(cleaned) is { Success: true } pm
            ? pm.Groups[1].Value + " " + cleaned
            : cleaned;

        bool hasFreeride = Regex.IsMatch(purposeFocus, @"\b(?:free-?ride|bump\s+and\s+jump|bump-?and-?jump|all-?round|cruis(?:e|ing))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool hasWave = Regex.IsMatch(purposeFocus, @"\b(?:waves?|wave-?riding|surf(?:ing|-?foil)?|double\s+overhead|waist\s+high|carv(?:e|ing)|rail-to-rail|cutbacks?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool hasDownwind = Regex.IsMatch(purposeFocus, @"\b(?:down-?wind|dw\s+sup|open-?ocean\s+swell)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        bool hasPump = Regex.IsMatch(purposeFocus, @"\b(?:dock-?start|pump-?foil|flatwater\s+pump)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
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

    private static bool TryExtractRiderMassKg(string text, out double riderKg)
    {
        riderKg = 0.0;
        foreach (var pattern in new[] { RiderMassNounBeforeRegex, RiderMassAfterRegex, RiderMassBareRegex })
        {
            foreach (Match m in pattern.Matches(text))
            {
                if (TryParseDouble(m.Groups[1].Value, out double val) && val is >= 25.0 and <= 200.0)
                {
                    riderKg = val;
                    return true;
                }
            }
        }
        return false;
    }

    private static bool TryExtractMaxSpan(string text, out FoilReqQty? qty)
    {
        qty = null;
        foreach (var pattern in new[] { MaxSpanComparatorWithSpanWordRegex, MaxSpanAfterWordRegex, MaxSpanTrailingWordRegex })
        {
            foreach (Match m in pattern.Matches(text))
            {
                if (!TryParseDouble(m.Groups[1].Value, out double val) || val <= 0.0)
                    continue;

                string unit = m.Groups[2].Value.ToLowerInvariant();
                if (string.IsNullOrEmpty(unit))
                {
                    if (val is >= 350.0 and <= 2200.0)
                        unit = "mm";
                    else
                        continue;
                }
                double meters = unit switch
                {
                    "mm" => val * 0.001,
                    "cm" => val * 0.01,
                    "m" => val,
                    _ => -1.0
                };

                // Keep legitimate wingspan range [0.35 m, 2.20 m] (or intentional cm unit-sanity range 350..2200 cm).
                bool validMeters = meters is >= FoilReqValidator.MinWingSpanMeters and <= FoilReqValidator.MaxWingSpanMeters;
                bool unitSanityCm = unit == "cm" && val is >= 350.0 and <= 2200.0;
                if (!validMeters && !unitSanityCm)
                    continue;

                qty = new FoilReqQty(val, unit);
                return true;
            }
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

    private static string NormalizeFoilReqComparator(string? rawComparator)
    {
        if (string.IsNullOrWhiteSpace(rawComparator))
            return "~";
        string norm = Regex.Replace(rawComparator.Trim().ToLowerInvariant(), @"\s+", " ");
        return norm switch
        {
            ">" or ">=" or "over" or "above" or "at least" => ">=",
            "<" or "<=" or "under" or "below" or "at most" => "<=",
            "=" => "=",
            _ => "~"
        };
    }

    private static bool TryParseDouble(string token, out double value) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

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
