using System.Globalization;
using System.Text.RegularExpressions;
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
    internal sealed record BriefCheck(WingBriefWords? Words, string? Refusal);

    /// <summary>
    /// The one gate for the words of a brief. Every path that adopts words calls it first: the water, the numbers, and every limit
    /// of the compiler. It changes nothing. Words that hold no brief value pass with <see cref="BriefCheck.Words"/> null, unless
    /// <paramref name="isBrief"/> says that the person meant them as one.
    /// </summary>
    /// <param name="combined">The words that will stand together with the earlier ones, when they are added to them.</param>
    internal static BriefCheck CheckBrief(string text, FoilReq2Document? baseline, bool isBrief = false, string? combined = null)
    {
        if (WaterRefusal(text) is { } water) return new(null, water);
        WingBriefWords words;
        try
        {
            words = WingBriefWords.Read(text, baseline);
            if (!isBrief && !words.Extracted.MatchedAnyField) return new(null, null);
            if (combined is not null) WingRequestReader.Read(combined);
            WingBriefCompiler.Compile(BuildWingBriefRequest(new StudioWingBriefArgs(NaturalBriefText: text), words, words.Extracted.Document, null, applyDefaultMassWhenMissing: true));
        }
        catch (ContractError error)
        {
            bool brief = isBrief || StudioBriefExtractor.ExtractFromPlainText(text, baseline).MatchedAnyField;
            return new(null, brief ? CleanWingReason(error.Reason, StudioCopy.WingBriefBoundsReason) : null);
        }
        return new(words, null);
    }

    /// <summary>What stands for a brief by numbers alone: its document as it was accepted, and the numbers of its words.</summary>
    private WingBriefWords? StandingBrief() => string.IsNullOrWhiteSpace(activeUserRawBriefPrompt) || activeFoilReq is null ? null
        : new(new StudioBriefExtractionResult(true, false, activeFoilReq, []), WingRequestReader.Read(activeUserRawBriefPrompt));

    // ---------------------------------------------------------------- what became of each stated value

    private static readonly Regex GroupGap = new(@"^\s*(?:°?\s*[\p{L}°²%]+\s*\d?\s*)?(?:,?\s*(?:to|through|and|or|but|then)\b|,|/|&|-|–|—|\.\.)\s*(?:(?:no|not|more|less|than|at|most|least|under|over|above|below|max|min|up|to|maximum|minimum)\s+)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex WordsBefore = new(@"[,.;:()\r\n]|\b(?:and|but|with|for)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.RightToLeft);
    private static readonly Regex UnitBehind = new(@"\G\s*(?:%(?:\s+of\s+(?:the\s+)?(?:root|max)(?:\s+chord)?)?|°\s*C?|degrees?(?:\s+c(?:elsius)?)?|[\p{L}²]+[23]?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// One line for each stated value that the recipe does not use exactly as typed. A value that has no line was used as typed.
    /// </summary>
    private static IReadOnlyList<string> StatedLines(string words, WingBriefWords read, StudioWingBriefArgs args, WingBriefRequest request, WingDesignBrief brief)
    {
        var lines = new List<string>();
        var numbers = read.Request.Numbers;
        for (int i = 0; i < numbers.Count;)
        {
            int last = i;
            while (last + 1 < numbers.Count && numbers[last + 1].Use == numbers[i].Use && numbers[last + 1].Limit == numbers[i].Limit &&
                GroupGap.IsMatch(words[End(numbers[last])..numbers[last + 1].Index])) last++;
            int from = i == 0 ? 0 : End(numbers[i - 1]);
            string before = words[from..numbers[i].Index];
            if (WordsBefore.Match(before) is { Success: true } stop) before = before[(stop.Index + stop.Length)..];
            else if (i > 0) before = UnitBehind.Replace(before, "", 1, 0);
            if (before.Length > 48) before = before[(before.IndexOf(' ', before.Length - 48) + 1)..];
            int end = End(numbers[last]);
            end += UnitBehind.Match(words, end).Length;
            string quote = Regex.Replace(before + words[numbers[i].Index..end], @"\s+", " ").Trim(' ', '-');
            var group = numbers.Skip(i).Take(last - i + 1).ToArray();
            if (Outcome(words, quote, group, read, args, request, brief) is { } outcome) lines.Add(StudioCopy.WingBriefStated(quote, outcome));
            i = last + 1;
        }
        return lines;

        static int End(WingRequestNumber n) => n.Index + n.Text.Length;
    }

    private static string? Outcome(string words, string quote, WingRequestNumber[] group, WingBriefWords read, StudioWingBriefArgs args, WingBriefRequest request, WingDesignBrief brief)
    {
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        string settled = WingRequestReader.Settle(words);
        double Value(WingRequestNumber n) => double.TryParse(settled.AsSpan(n.Index, n.Text.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN;
        var doc = read.Extracted.Document;
        switch (group[0].Use)
        {
            case WingNumberUse.Speed:
                return args.SpeedsKn is null ? null : StudioCopy.WingBriefReplacedBy("--speeds-kn");
            case WingNumberUse.Rounding:
                return StudioCopy.WingBriefNotUsedByRecipe;
            case WingNumberUse.LoadOrWater:
                double value = Value(group[0]);
                string unit = UnitBehind.Match(words, group[0].Index + group[0].Text.Length).Value.Trim();
                if (!unit.StartsWith("k", StringComparison.OrdinalIgnoreCase)) return Near(value, brief.Water.TemperatureC) ? null : StudioCopy.WingBriefNotUsedByRecipe;
                if (args.LoadN is not null) return StudioCopy.WingBriefReplacedBy("--load-n");
                if (request.MassKg is { } mass && Near(mass, value)) return null;
                if (request.KitKg is { } kit && Near(kit, value)) return Regex.IsMatch(quote, @"less\s+than|under|below|max|at\s+most|<", RegexOptions.IgnoreCase) ? StudioCopy.WingBriefUpperLoad : null;
                if (args.MassKg is not null && doc.Rider.Find("mass") is { Tag.Kind: "@stated" } typed && Near(typed.Quantity.Value, value)) return StudioCopy.WingBriefReplacedBy("--mass-kg");
                return args.KitKg is not null ? StudioCopy.WingBriefReplacedBy("--kit-kg") : StudioCopy.WingBriefNotUsedByRecipe;
            case WingNumberUse.Limit:
                var (flag, planned, name) = group[0].Limit switch
                {
                    WingLimitKind.Span => (args.MaxSpanM is null ? null : "--max-span-m", brief.MaxSpanM * 1000, $"{N(brief.MaxSpanM * 1000)} mm"),
                    WingLimitKind.Area => (args.TargetAreaM2 is null ? null : "--area-cm2", brief.TargetAreaM2 * 1e4, $"{N(brief.TargetAreaM2 * 1e4)} cm²"),
                    WingLimitKind.AspectRatio => (null, brief.AspectRatio, N(brief.AspectRatio)),
                    WingLimitKind.TipChordRatio => (args.Taper is null ? null : "--taper", brief.EstimatedTaper * 100, $"{N(brief.EstimatedTaper * 100)} % of the root chord"),
                    WingLimitKind.TipChord => ((string?)null, brief.EstimatedTipChordM * 1000, $"{N(brief.EstimatedTipChordM * 1000)} mm"),
                    _ => (null, brief.EstimatedRootChordM * 1000, $"{N(brief.EstimatedRootChordM * 1000)} mm")
                };
                if (flag is not null) return StudioCopy.WingBriefReplacedBy(flag);
                var limits = read.Request.Limits.Where(l => l.Kind == group[0].Limit).ToArray();
                if (limits.Length == 1 && Near(planned, limits[0].Value)) return null;
                bool met = limits.All(l => l.Relation switch
                {
                    WingLimitRelation.Below => planned < l.Value, WingLimitRelation.AtMost => planned <= l.Value + 1e-9,
                    WingLimitRelation.Above => planned > l.Value, WingLimitRelation.AtLeast => planned >= l.Value - 1e-9, _ => false
                });
                return met ? StudioCopy.WingBriefPlanned(name) : StudioCopy.WingBriefPlannedOutside(name);
            default:
                // The document can hold a number that the reader leaves open: a depth, or a span without a unit.
                bool depth = group.Length == 1 && quote.Contains("dep", StringComparison.OrdinalIgnoreCase) && doc.Water is { DepthRefTag.Kind: "@stated", DepthRef: { } reference } &&
                    reference.TryToMeters(out double metres) && Near(metres, brief.DepthM);
                bool span = group.Length == 1 && quote.Contains("span", StringComparison.OrdinalIgnoreCase) && Near(Value(group[0]), brief.MaxSpanM * 1000);
                bool water = group.Length == 1 && UnitBehind.Match(words, group[0].Index + group[0].Text.Length).Value.Trim() == "C" && Near(Value(group[0]), brief.Water.TemperatureC);
                bool area = group.Length == 1 && args.TargetAreaM2 is null && Regex.IsMatch(words[(group[0].Index + group[0].Text.Length)..], @"^\s*(?:c?m)\s*(?:2|²|\^2)") &&
                    (Near(Value(group[0]), brief.TargetAreaM2 * 1e4) || Near(Value(group[0]), brief.TargetAreaM2));
                return water || area || depth && args.DepthM is null || span && args.MaxSpanM is null ? null : depth ? StudioCopy.WingBriefReplacedBy("--depth-m") : StudioCopy.WingBriefNotUsedByRecipe;
        }
    }

    /// <summary>What one speed of the brief is: added or stated, and what cannot be computed there with its cause.</summary>
    private static string PointNotes(WingOperatingTarget point, IReadOnlyList<double> added)
    {
        var notes = new List<string>();
        if (added.Contains(point.SpeedKn)) notes.Add(StudioCopy.WingBriefSpeedAdded);
        if (point.EstimatedReRoot > WingBriefCompiler.AdmittedReMax) notes.Add(StudioCopy.WingBriefDragNotAssessedRoot);
        if (point.EstimatedReTip < WingBriefCompiler.AdmittedReMin) notes.Add(StudioCopy.WingBriefDragNotAssessedTip);
        return notes.Count == 0 ? StudioCopy.WingBriefPointInside : string.Join("; ", notes);
    }
}
