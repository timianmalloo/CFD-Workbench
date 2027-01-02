using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Desktop.Studio;

// No brief is changed in silence (CN r4, step 0; Rulings 417 and 420 D5): one gate before a text becomes the brief, and one
// list of what became of each stated value.
public sealed partial class StudioWorkspaceView
{
    /// <summary>What a text would make of the brief, before anything is stored.</summary>
    internal sealed record BriefCheck(StudioBriefExtractionResult? Words, string? Refusal)
    {
        /// <summary>The words pass, and their water has to be asked for. The Notebook has no question for it, so there it refuses.</summary>
        public string? Question { get; init; }
    }

    /// <summary>
    /// The one gate for the words of a brief. Every path that adopts words calls it first: the water, the numbers, and every limit
    /// of the compiler. It changes nothing. Words that hold no brief value pass with <see cref="BriefCheck.Words"/> null, unless
    /// <paramref name="isBrief"/> says that the person meant them as one.
    /// </summary>
    /// <param name="combined">The words that will stand together with the earlier ones, when they are added to them.</param>
    internal static BriefCheck CheckBrief(string text, FoilReq2Document? baseline, bool isBrief = false, string? combined = null)
    {
        if (WaterRefusal(text) is { } water) return new(null, water);
        var words = StudioBriefExtractor.ExtractFromPlainText(text, baseline);
        if (!isBrief && !words.MatchedAnyField) return new(null, null);
        if (words.Unreadable is { } unreadable) return new(null, unreadable);
        try
        {
            if (combined is not null) WingRequestReader.Read(combined);
            WingBriefCompiler.Compile(BuildWingBriefRequest(new StudioWingBriefArgs(NaturalBriefText: text), words, words.Document, null, applyDefaultMassWhenMissing: true));
        }
        catch (ContractError error) { return new(null, CleanWingReason(error.Reason, StudioCopy.WingBriefBoundsReason)); }
        return new(words, null) { Question = WaterQuestion(text) };
    }

    /// <summary>The question for a water temperature that is quoted but not understood, or null.</summary>
    internal static string? WaterQuestion(string? text) =>
        StudioBriefExtractor.ReadTemperature(text, out string? written) is null && written is not null ? StudioCopy.WingWaterQuestion(written, OperatingPoints.DefaultTemperatureC) : null;

    /// <summary>The question that the standing words leave open, until the person answers it or takes the default.</summary>
    private string? OpenWaterQuestion => acceptedWaterFor == activeUserRawBriefPrompt ? null : WaterQuestion(activeUserRawBriefPrompt);
    private string? acceptedWaterFor;   // the words for which the person took the default water

    /// <summary>The words with a temperature that answers the open question, or null when the text is no answer: "20 °C", "20", "water 20 °C".</summary>
    private string? WithWaterAnswer(string text)
    {
        if (OpenWaterQuestion is null) return null;
        string answer = Regex.IsMatch(text, @"^\s*\d+(?:[.,]\d+)?\s*$") ? text.Trim() + " °C" : text.Trim();
        if (StudioBriefExtractor.ReadTemperature(answer) is null) return null;
        try { return WingRequestReader.Read(answer).Numbers.Count == 1 ? WithOtherGoal(activeUserRawBriefPrompt, "water " + answer) : null; }
        catch (ContractError) { return WithOtherGoal(activeUserRawBriefPrompt, "water " + answer); }   // out of the table: the refusal of the water names it
    }

    /// <summary>What stands for a brief by numbers alone: its document as it was accepted, and the numbers of its words.</summary>
    private StudioBriefExtractionResult? StandingBrief() => string.IsNullOrWhiteSpace(activeUserRawBriefPrompt) || activeFoilReq is null ? null
        : new(true, false, activeFoilReq, []) { Request = WingRequestReader.Read(activeUserRawBriefPrompt) };

    /// <summary>
    /// The speeds that the person stated, without those that Workbench added: of the active brief, or of the reopened one. Empty when
    /// none was stated. The local verdict takes its speed from here (Ruling 424).
    /// </summary>
    internal IReadOnlyList<double> StatedSpeedsKn => activeWingBrief?.StatedSpeedsKn ?? activeWingRequest?.StatedSpeedsKn ?? ReadableStanding()?.Request!.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn).ToArray() ?? [];

    /// <summary>The two ends when the person stated the speeds as a range ("10 to 20 kn", "at least 12, at most 18 kn"), else null.</summary>
    internal WingSpeedRange? StatedSpeedRangeKn => activeWingBrief is { StatedSpeedsKn: not null } brief ? brief.StatedSpeedRangeKn
        : activeWingRequest is { StatedSpeedsKn: not null } request ? request.StatedSpeedRangeKn : ReadableStanding()?.Request?.SpeedRange;

    /// <summary>The cruise that the person stated, a single speed with equal ends, else null. The document keeps only the middle of a range.</summary>
    internal WingSpeedRange? StatedCruiseRangeKn => activeWingBrief is { StatedSpeedsKn: not null } brief ? brief.StatedCruiseRangeKn
        : activeWingRequest is { StatedSpeedsKn: not null } request ? request.StatedCruiseRangeKn : ReadableStanding()?.Request?.CruiseRange;

    /// <summary>The answer that a solve offers from the brief.</summary>
    internal string OfferedSolveAnswer => ResolveEffectiveStage2QuickAnswer().Command;

    internal string OfferedSolveLabel => ResolveEffectiveStage2QuickAnswer().Label;
    /// <summary>The replies of the stream, one after the other.</summary>
    internal string StreamText => string.Join("\n", streamEntries.Select(e => e.Summary));

    private bool WeightIsAssumed(StudioWingBriefArgs? args = null) =>
        (args?.LoadN ?? args?.MassKg) is null && activeFoilReq?.Rider.Find("mass") is not { Tag.Kind: "@stated" };

    private static string WeightText(WingDesignBrief brief) => string.Create(CultureInfo.InvariantCulture, $"{brief.LoadN / 9.80665:0.#} kg ({brief.LoadN:0} N)");

    /// <summary>
    /// What Workbench read, beside the words of the person, on each path that adopts words without `/wing brief`. It stands in the reply to
    /// those words, before anything is screened or sent: the next entry of the stream takes it. A weight or a foil speed that the words lack is assumed by the views, and it is named here.
    /// </summary>
    private string ReadingInReply()
    {
        readingIsDue = false;
        if (ReadableStanding() is not { Request: { } numbers } standing) return "";
        var args = new StudioWingBriefArgs();
        var lines = new List<string>();
        try
        {
            var request = BuildWingBriefRequest(args, standing, activeFoilReq, activeUserRawBriefPrompt, applyDefaultMassWhenMissing: true);
            var used = WingBriefCompiler.Compile(request);
            lines.AddRange(StatedLines(numbers, args, request, used, activeUserRawBriefPrompt));
            lines.AddRange(AssumedDiscipline(activeUserRawBriefPrompt, args, used));
            lines.AddRange(KeptFromDocument(numbers, args, standing.Document));
            if (WeightIsAssumed()) lines.Add(StudioCopy.WingBriefAssumed("weight", WeightText(used)));
            if (StatedSpeedsKn.Count == 0) lines.Add(StudioCopy.WingBriefAssumed("foil speed", string.Join(", ", used.OperatingTargets.Select(t => N(t.SpeedKn))) + " kn"));
        }
        // The earlier and the new values together make no brief. The values that are not used are still named.
        catch (ContractError) { lines.AddRange(numbers.Readings.Where(r => r.Unused is not null).Select(r => StudioCopy.WingBriefStated(r.Words, NotUsed(r, r.Unused!)))); }
        if (OpenWaterQuestion is { } question) lines.Add(question);
        return lines.Count == 0 ? "" : "\n" + string.Join("\n", lines.Prepend(StudioCopy.WingBriefReadBack));
    }
    private bool readingIsDue;

    /// <summary>What the brief takes from the stored document although the words that stand do not say it: earlier words or answers.</summary>
    private static IEnumerable<string> KeptFromDocument(WingRequest read, StudioWingBriefArgs args, FoilReq2Document document)
    {
        bool Says(params WingLimitKind[] kinds) => read.Limits.Any(l => kinds.Contains(l.Kind));
        static bool Kept(FoilReqTag? tag) => tag?.Kind == "@stated" || tag is { Kind: "@inferred", Rationale: { } why } && why.StartsWith(StudioBriefExtractor.AreaRange, StringComparison.Ordinal);
        var kept = new List<string>();
        if ((args.LoadN ?? args.MassKg) is null && document.Rider.Find("mass") is { } mass && Kept(mass.Tag) && !read.Brief.Any(b => b.Field == WingBriefField.RiderMass)) kept.Add("rider " + mass.Quantity.Format());
        foreach (var (key, name, typed, kinds) in new (string, string, object?, WingLimitKind[])[]
        {
            ("max_span", "span", args.MaxSpanM, [WingLimitKind.Span]), ("target_area", "area", args.TargetAreaM2, [WingLimitKind.Area]),
            ("target_ar", "aspect ratio", args.MaxSpanM, [WingLimitKind.AspectRatio]), ("taper", "taper", args.Taper, [WingLimitKind.TipChordRatio, WingLimitKind.TipChord])
        })
            if (typed is null && !Says(kinds))
                kept.AddRange(document.Envelope.Where(c => c.Key == key && c.Quantity is not null && Kept(c.Tag)).Select(c => $"{name} {c.Comparator} {c.Quantity!.Format()}"));
        if (Kept(document.Water.TempTag) && !read.Readings.Any(r => r.UnitClass == "Temperature" && r.Unused is null)) kept.Add("water at " + document.Water.Temp.Format());
        if (args.DepthM is null && Kept(document.Water.DepthRefTag) && document.Water.DepthRef is { } depth && !read.Brief.Any(b => b.Field == WingBriefField.Depth)) kept.Add("depth " + depth.Format());
        return kept.Count == 0 ? [] : [StudioCopy.WingBriefKeptValues(string.Join(", ", kept))];
    }

    /// <summary>The standing brief of a reopened project, or null when an earlier build stored words that cannot be read.</summary>
    private StudioBriefExtractionResult? ReadableStanding()
    {
        try { return StandingBrief(); }
        catch (ContractError) { return null; }
    }

    // ---------------------------------------------------------------- what was read, beside the words of the person

    /// <summary>One line for each stated value: the words as typed, what was read, and what the recipe does with it.</summary>
    private static IReadOnlyList<string> StatedLines(WingRequest read, StudioWingBriefArgs args, WingBriefRequest request, WingDesignBrief brief, string? words) =>
        read.Readings.Where(r => r.UnitClass != "Temperature" || WaterQuestion(words) is null).Select(r => StudioCopy.WingBriefStated(r.Words, AsksForThreeSections(r) ? ThreeSections(brief) : GullHeight(r, words) is { } height ? height : r.Unused is { } unused ? NotUsed(r, unused) + SizesWait(read, r) : Used(r, args, request, brief) + (r.Slip is { } slip ? StudioCopy.WingBriefSlip(slip.Typed, slip.Read) : "") + (r.Earlier ? StudioCopy.WingBriefKept : "")))
            .Concat(StudioBriefExtractor.ReadTemperature(words, out string? written) is null && written is not null ? [StudioCopy.WingBriefStated(written, StudioCopy.WingBriefNotUsed(StudioCopy.WingWaterNotUsed, null))] : [])
            .Concat(ConflictOf(read) is { } conflict ? [conflict] : [])
            .Concat(read.Quoted.Count > 0 ? [StudioCopy.WingBriefQuoted(read.Quoted)] : [])
            .Concat(read.QuoteOpen ? [StudioCopy.WingBriefQuoteOpen] : [])
            .Concat(read.Wishes.Any(w => w.Contains("eppler", StringComparison.OrdinalIgnoreCase)) ? [StudioCopy.WingBriefNoEppler] : [])
            .Concat(read.Rounding is not null && read.Wishes.Where(w => RoundedTipWish().IsMatch(w)).ToArray() is { Length: > 0 } rounded ? [StudioCopy.WingBriefRoundedUsed(rounded)] : [])
            .Concat(WingOutlineWords.OutlineIn(words, read.Wishes) is { Count: > 0 } used ? [StudioCopy.WingBriefOutlineUsed(used, OfflineWingStrategist.PlaceOfTheEllipse(brief))] : [])
            .Concat(HeightsRead(words))
            .Concat(WingHeightRequest.In(words) is null && WingOutlineWords.GullIn(words, read.Wishes) is { Count: > 0 } gull ? [StudioCopy.WingBriefGullUsed(gull)] : [])
            .Concat(read.Wishes.Except(WingOutlineWords.UsedOf(read.Wishes)).Except(WingOutlineWords.GullOf(read.Wishes)).Where(w => read.Rounding is null || !RoundedTipWish().IsMatch(w)).Select(w => WithoutReadParts(w, read)).OfType<string>().ToArray() is { Length: > 0 } unused2 ? [StudioCopy.WingBriefWishes(unused2)] : []).ToArray();

    [System.Text.RegularExpressions.GeneratedRegex(@"\btips?\b[^.;]*\bround(?:ed)?\b|\bround(?:ed)?\b[^.;]*\btips?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex RoundedTipWish();

    [System.Text.RegularExpressions.GeneratedRegex(@"\b3[\s-]+(?:phases?|sections?|stages?|stations?|parts?)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ThreeOfThem();

    /// <summary>"3 phase foil section": every recipe has a section at the root, one between and one at the tip.</summary>
    private static bool AsksForThreeSections(WingRequestReading r) => r.Unused is not null && r.Values is [3] && ThreeOfThem().IsMatch(r.Words);

    /// <summary>"A 5 percent gull": a height of the gull and no value without a name. Null for every other value.</summary>
    private static string? GullHeight(WingRequestReading r, string? words) => r.Unused is null || r.Values is not [var value] ? null
        : WingArch.DrawsHeight(words, value) switch { true => StudioCopy.WingBriefGullHeight, false => StudioCopy.WingBriefOtherGullHeight, _ => null };

    private static string ThreeSections(WingDesignBrief brief)
    {
        var (root, middle, tip, thickness) = OfflineWingStrategist.SectionsOfTheFirstWing(brief);
        string Of(string name, double? percent) => name + (percent is { } t ? $" ({t.ToString("0.0", CultureInfo.InvariantCulture)} %)" : "");
        return StudioCopy.WingBriefThreeSections(Of(root, thickness?.Root), Of(middle, thickness?.Middle), Of(tip, thickness?.Tip));
    }

    /// <summary>
    /// A line of wishes without the phrases of which a value was read: those have a line of their own, and what is used in part does not stand
    /// under "does not use". Null when nothing of its own is left. Every recipe tapers, so "tapered outline" is no open wish either.
    /// </summary>
    private static string? WithoutReadParts(string wish, WingRequest read)
    {
        string rest = wish;
        foreach (string words in read.Readings.Select(r => r.Words).OrderByDescending(w => w.Length))
        {
            if (words.Contains(rest, StringComparison.OrdinalIgnoreCase)) return null;
            rest = rest.Replace(words, " ", StringComparison.OrdinalIgnoreCase);
        }
        if (rest != wish && TaperedAlone().IsMatch(rest)) return null;
        rest = string.Join(" ", rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', ',', ';', ':', '-', '(', ')');
        return rest.Count(char.IsLetter) > 2 ? rest : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\W*(?:i\s+want\s+)?(?:an?\s+)?tapered\s+(?:outline|planform|wing|shape)?(?:\s+with)?\W*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TaperedAlone();

    private static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>What a used value was read as.</summary>
    private static string Plain(WingRequestReading r)
    {
        string values = r.Values.Count switch { 1 => N(r.Values[0]), 2 => N(r.Values[0]) + " and " + N(r.Values[1]), _ => string.Join(", ", r.Values.Select(N)) };
        string relation = r.Relation switch
        {
            WingLimitRelation.Below => "under ", WingLimitRelation.AtMost => "at most ", WingLimitRelation.Above => "above ", WingLimitRelation.AtLeast => "at least ", _ => ""
        };
        if (r.Limit is not null)
        {
            var (name, unit) = NameOf(r.Limit.Value);
            return r.Values.Count == 2 ? $"{name} from {N(r.Values.Min())} to {N(r.Values.Max())}{unit}" : $"{name} {relation}{values}{unit}";
        }
        return r.Use switch
        {
            WingNumberUse.Speed => $"foil speed {relation}{values} kn",
            WingNumberUse.Rounding => $"a tip radius of at least {N(r.Values.Min())} mm",
            WingNumberUse.LoadOrWater => r.UnitClass == "Temperature" ? $"water at {values} °C" : $"a mass of {relation}{values} kg",
            _ => r.UnitClass == "Length" ? $"a depth of {relation}{values} m" : r.UnitClass == "Speed" ? $"a cavitation speed of at least {values} kn" : $"a root thickness of {relation}{values} %"
        };
    }

    private static (string Name, string Unit) NameOf(WingLimitKind kind) => kind switch
    {
        WingLimitKind.Span => ("span", " mm"), WingLimitKind.Area => ("area", " cm²"), WingLimitKind.AspectRatio => ("aspect ratio", ""), WingLimitKind.TipChordRatio => ("tip chord", " % of the root chord"),
        WingLimitKind.TipChord => ("tip chord", " mm"), _ => ("root chord", " mm")
    };

    private static string Used(WingRequestReading r, StudioWingBriefArgs args, WingBriefRequest request, WingDesignBrief brief)
    {
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        string read = StudioCopy.WingBriefRead(Plain(r)) + (r.Limit is not null && SizeWish().Match(r.Words) is { Success: true } wish ? StudioCopy.WingWishNotUsed(wish.Value.Trim()) : "");
        string Replaced(object? typed, string flag) => typed is null ? "" : StudioCopy.WingBriefReplacedBy(flag);
        switch (r.Use)
        {
            case WingNumberUse.Speed: return read + Replaced(args.SpeedsKn, "--speeds-kn");
            case WingNumberUse.Rounding: return read;
            case WingNumberUse.LoadOrWater when r.UnitClass == "Temperature": return read;
            case WingNumberUse.LoadOrWater:
                bool rider = request.MassKg is { } mass && Near(mass, r.Values[0]), kit = request.KitKg is { } gear && Near(gear, r.Values[0]);
                string flag = args.LoadN is not null ? "--load-n" : args.MassKg is not null && !kit ? "--mass-kg" : "--kit-kg";
                return read + (args.LoadN is not null || !rider && !kit ? StudioCopy.WingBriefReplacedBy(flag) : r.Relation != WingLimitRelation.About ? StudioCopy.WingBriefUpperLoad : "");
            case WingNumberUse.Document: return read + (r.UnitClass == "Length" ? Replaced(args.DepthM, "--depth-m") : StudioCopy.WingBriefNotPartOfRecipe);
        }
        var (typed, option, planned) = r.Limit switch
        {
            WingLimitKind.Span => ((object?)args.MaxSpanM, "--max-span-m", brief.MaxSpanM * 1000),
            WingLimitKind.Area => (args.TargetAreaM2, "--area-cm2", brief.TargetAreaM2 * 1e4),
            WingLimitKind.AspectRatio => (null, "", brief.AspectRatio),
            WingLimitKind.TipChordRatio => (args.Taper, "--taper", brief.EstimatedTaper * 100),
            WingLimitKind.TipChord => (null, "", brief.EstimatedTipChordM * 1000),
            _ => (null, "", brief.EstimatedRootChordM * 1000)
        };
        return read + (r.UnitFilled ? StudioCopy.WingBriefUnitFilled : "") + (typed is not null ? StudioCopy.WingBriefReplacedBy(option)
            : r.Limit is WingLimitKind.RootChord or WingLimitKind.TipChord or WingLimitKind.TipChordRatio ? StudioCopy.WingBriefEachWing
            : r.Values.Count == 1 && r.Relation == WingLimitRelation.About && Near(planned, r.Values[0]) ? "" : StudioCopy.WingBriefPlanned(planned.ToString("0.##", CultureInfo.InvariantCulture) + NameOf(r.Limit!.Value).Unit)
                + (!r.Wish && (r.Values.Count == 2 || r.Relation != WingLimitRelation.About) && !Meets() ? StudioCopy.WingBriefPlanOutside : ""))
            + (r.Wish && r.Limit is not (WingLimitKind.RootChord or WingLimitKind.TipChord or WingLimitKind.TipChordRatio) ? StudioCopy.WingBriefGoal(Meets()) : "");

        bool Meets() => r.Values.Count == 2 ? planned >= r.Values.Min() - 1e-6 && planned <= r.Values.Max() + 1e-6 : r.Relation switch
        {
            WingLimitRelation.Below => planned < r.Values[0], WingLimitRelation.AtMost => planned <= r.Values[0] + 1e-6, WingLimitRelation.Above => planned > r.Values[0],
            WingLimitRelation.AtLeast => planned >= r.Values[0] - 1e-6, _ => Math.Abs(planned / r.Values[0] - 1) <= 0.02   // "about": within 2 %
        };
    }

    /// <summary>A refused brief still shows what was understood of it, so that the person mends one value and not all.</summary>
    private static string RestOf(string text)
    {
        // The water has a refusal of its own, which names its words.
        var lines = WingRequestReader.ReadRest(text).Readings.Where(r => r.UnitClass != "Temperature")
            .Select(r => StudioCopy.WingBriefStated(r.Words, r.Unused is { } unused ? NotUsed(r, unused) : StudioCopy.WingBriefRead(Plain(r)))).ToArray();
        return lines.Length == 0 ? "" : "\n" + string.Join("\n", lines.Prepend(StudioCopy.WingBriefReadBack));
    }

    /// <summary>The discipline when the words leave it open. It shapes the wing, so it is never assumed without a word.</summary>
    private static string[] AssumedDiscipline(string? text, StudioWingBriefArgs args, WingDesignBrief brief) => args.Discipline is not null ? [] : StudioBriefExtractor.OpenDiscipline(text) switch
    {
        "wingfoil" => [StudioCopy.WingBriefNoStyle(brief.Discipline)], "none" => [StudioCopy.WingBriefNoDiscipline(brief.Discipline)], _ => []
    };

    /// <summary>The line for a span, an area and an aspect ratio that no wing has together, or null. A value without a direction has 2 % of room.</summary>
    private static string? ConflictOf(WingRequest? read)
    {
        if (Bounds(WingLimitKind.Span) is not { } span || Bounds(WingLimitKind.Area) is not { } area || Bounds(WingLimitKind.AspectRatio) is not { } ratio) return null;
        // Millimetres squared over square centimetres.
        double least = span.Low * span.Low / area.High / 100, most = span.High * span.High / area.Low / 100;
        bool tooLow = most * 1.02 < ratio.Low, tooHigh = least > ratio.High * 1.02;
        if (!tooLow && !tooHigh) return null;
        double gives = tooLow ? most : least;
        bool exact = span.Low == span.High && area.Low == area.High;
        return StudioCopy.WingSizesConflict(span.Words + " mm", area.Words + " cm²", (exact ? "" : tooLow ? "at most " : "at least ") + gives.ToString("0.##", CultureInfo.InvariantCulture), ratio.Words);

        (double Low, double High, string Words)? Bounds(WingLimitKind kind)
        {
            var own = (read?.Limits ?? []).Where(l => l.Kind == kind).ToArray();
            if (own.Length == 0) return null;
            if (own.FirstOrDefault(l => l.Relation == WingLimitRelation.About) is { } about) return (about.Value, about.Value, N(about.Value));
            double low = own.Where(l => l.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast).Select(l => l.Value).DefaultIfEmpty(0).Max();
            double high = own.Where(l => l.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost).Select(l => l.Value).DefaultIfEmpty(double.PositiveInfinity).Min();
            string words = own.Length > 1 && low > 0 && double.IsFinite(high) ? $"from {N(low)} to {N(high)}"
                : own[0].Relation switch { WingLimitRelation.Below => "under ", WingLimitRelation.AtMost => "at most ", WingLimitRelation.Above => "above ", _ => "at least " } + N(own[0].Value);
            return (low, high, words);
        }
    }

    /// <summary>A span, an area or an aspect ratio that is asked about can contradict one that stands, so the check of the sizes waits for it.</summary>
    private static string SizesWait(WingRequest read, WingRequestReading r) =>
        r.Unused?.Cause is WingUnusedCause.UnknownWord or WingUnusedCause.NoQuantity or WingUnusedCause.NoUnit or WingUnusedCause.TwoValues or WingUnusedCause.OtherValue or WingUnusedCause.Conflict or WingUnusedCause.Notation or WingUnusedCause.TurnedAway &&
        SizeName().IsMatch(r.Words) && read.Limits.Any(l => l.Kind is WingLimitKind.Span or WingLimitKind.Area or WingLimitKind.AspectRatio) ? StudioCopy.WingBriefSizesWait : "";

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:wing)?span\b|\barea\b|\bsurface\b|\baspect\b|\bAR\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SizeName();

    // "The smaller the better", "as light as possible": a direction beside a range. The recipe plans the middle.
    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:the\s+)?(?:smaller|lighter|bigger|larger|higher|lower|shorter|longer)\s+(?:the|is)\s+better\b|\bas\s+(?:small|large|high|low|short|long)\s+as\s+possible\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SizeWish();

    private static string NotUsed(WingRequestReading r, WingUnused unused)
    {
        string value = N(r.Values[^1]);
        // What the person can type instead. A thing that Workbench does not measure has none.
        string? example = unused.Cause is WingUnusedCause.TurnedAway or WingUnusedCause.OtherThing or WingUnusedCause.Wind or WingUnusedCause.RangeEnd or WingUnusedCause.UpperRadius or WingUnusedCause.Replaced or WingUnusedCause.Notation or WingUnusedCause.OutOfRange or WingUnusedCause.SameValue or WingUnusedCause.Tolerance ? null : r.UnitClass switch
        {
            "Speed" => $"foil speed {value} kn", "Length" => $"span at most {value} mm", "Area" => $"area at most {value} cm2", "Mass" => $"{value} kg rider",
            "Percent" => $"tip chord under {value} % of the root chord", "None" => $"aspect ratio {value}", "Temperature" => $"water at {value} °C", _ => null
        };
        if (unused.Cause == WingUnusedCause.Replaced) return "not used." + StudioCopy.WingBriefReplacedBy("later words");
        // One more word mends a value that was taken for another thing.
        if (unused is { Cause: WingUnusedCause.OtherThing, Word: not null }) example = r.UnitClass == "Area" ? $"front wing area {value} cm2" : r.UnitClass == "Length" ? $"front wing span {value} mm" : null;
        return StudioCopy.WingBriefNotUsed(unused.Cause switch
        {
            WingUnusedCause.UnknownWord => StudioCopy.WingBriefUnknownWord(unused.Word), WingUnusedCause.TurnedAway => StudioCopy.WingBriefTurnedAway(unused.Word), WingUnusedCause.Wind => StudioCopy.WingBriefIsWind,
            WingUnusedCause.NoQuantity => StudioCopy.WingBriefNoQuantity, WingUnusedCause.NoUnit => StudioCopy.WingBriefNoUnit,
            WingUnusedCause.TwoValues => StudioCopy.WingBriefTwoValues, WingUnusedCause.OtherValue => StudioCopy.WingBriefOtherValue, WingUnusedCause.Conflict => StudioCopy.WingBriefConflict,
            WingUnusedCause.Notation => StudioCopy.WingBriefNotation, WingUnusedCause.OutOfRange => StudioCopy.WingBriefOutOfRange, WingUnusedCause.SameValue => StudioCopy.WingBriefSameValue, WingUnusedCause.Tolerance => StudioCopy.WingBriefTolerance,
            WingUnusedCause.OtherThing when unused.Word is { } thing => StudioCopy.WingBriefOfThing(thing),
            WingUnusedCause.UpperRadius => StudioCopy.WingBriefUpperRadius, WingUnusedCause.RangeEnd => StudioCopy.WingBriefRangeEnd, _ => StudioCopy.WingBriefOtherThing
        }, example);
    }

    /// <summary>What one speed of the brief is: added or stated, and what cannot be computed there with its cause.</summary>
    private string PointNotes(WingOperatingTarget point, IReadOnlyList<double> added)
    {
        var notes = new List<string>();
        if (added.Contains(point.SpeedKn)) notes.Add(StudioCopy.WingBriefSpeedAdded);
        if (point.EstimatedReRoot > WingBriefCompiler.AdmittedReMax) 
            // The root is the longest chord of a recipe, so it passes the limit first. Rounded down: the speed that is named still has a drag.
            notes.Add(StudioCopy.WingBriefDragNotAssessedRoot(KnotText(Math.Floor(10 * point.SpeedKn * WingBriefCompiler.AdmittedReMax / point.EstimatedReRoot) / 10)));
        if (point.EstimatedReTip < WingBriefCompiler.AdmittedReMin) notes.Add(StudioCopy.WingBriefDragNotAssessedTip);
        return notes.Count == 0 ? StudioCopy.WingBriefPointInside : string.Join("; ", notes);
    }
}
