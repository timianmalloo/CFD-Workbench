using System.Globalization;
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
    internal sealed record BriefCheck(StudioBriefExtractionResult? Words, string? Refusal);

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
        return new(words, null);
    }

    /// <summary>What stands for a brief by numbers alone: its document as it was accepted, and the numbers of its words.</summary>
    private StudioBriefExtractionResult? StandingBrief() => string.IsNullOrWhiteSpace(activeUserRawBriefPrompt) || activeFoilReq is null ? null
        : new(true, false, activeFoilReq, []) { Request = WingRequestReader.Read(activeUserRawBriefPrompt) };

    /// <summary>
    /// The speeds that the person stated, without those that Workbench added: of the active brief, or of the reopened one. Empty when
    /// none was stated. The local verdict takes its speed from here (Ruling 424).
    /// </summary>
    internal IReadOnlyList<double> StatedSpeedsKn => activeWingBrief?.StatedSpeedsKn ?? activeWingRequest?.StatedSpeedsKn ?? ReadableStanding()?.Request!.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn).ToArray() ?? [];

    /// <summary>The answer that a solve offers from the brief.</summary>
    internal string OfferedSolveAnswer => ResolveEffectiveStage2QuickAnswer().Command;

    /// <summary>The standing brief of a reopened project, or null when an earlier build stored words that cannot be read.</summary>
    private StudioBriefExtractionResult? ReadableStanding()
    {
        try { return StandingBrief(); }
        catch (ContractError) { return null; }
    }

    // ---------------------------------------------------------------- what was read, beside the words of the person

    /// <summary>One line for each stated value: the words as typed, what was read, and what the recipe does with it.</summary>
    private static IReadOnlyList<string> StatedLines(WingRequest read, StudioWingBriefArgs args, WingBriefRequest request, WingDesignBrief brief) =>
        read.Readings.Select(r => StudioCopy.WingBriefStated(r.Words, r.Unused is { } unused ? NotUsed(r, unused) : Used(r, args, request, brief) + (r.Earlier ? StudioCopy.WingBriefKept : ""))).ToArray();

    private static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    private static string Used(WingRequestReading r, StudioWingBriefArgs args, WingBriefRequest request, WingDesignBrief brief)
    {
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        string values = r.Values.Count switch { 1 => N(r.Values[0]), 2 => N(r.Values[0]) + " and " + N(r.Values[1]), _ => string.Join(", ", r.Values.Select(N)) };
        string relation = r.Relation switch
        {
            WingLimitRelation.Below => "under ", WingLimitRelation.AtMost => "at most ", WingLimitRelation.Above => "above ", WingLimitRelation.AtLeast => "at least ", _ => ""
        };
        string Replaced(object? typed, string flag) => typed is null ? "" : StudioCopy.WingBriefReplacedBy(flag);
        switch (r.Use)
        {
            case WingNumberUse.Speed:
                return StudioCopy.WingBriefRead($"foil speed {relation}{values} kn") + Replaced(args.SpeedsKn, "--speeds-kn");
            case WingNumberUse.Rounding:
                return StudioCopy.WingBriefRead($"a tip radius of at least {N(r.Values.Min())} mm") + StudioCopy.WingBriefNotPartOfRecipe;
            case WingNumberUse.LoadOrWater when r.UnitClass == "Temperature":
                return StudioCopy.WingBriefRead($"water at {values} °C");
            case WingNumberUse.LoadOrWater:
                bool rider = request.MassKg is { } mass && Near(mass, r.Values[0]), kit = request.KitKg is { } gear && Near(gear, r.Values[0]);
                string flag = args.LoadN is not null ? "--load-n" : args.MassKg is not null && !kit ? "--mass-kg" : "--kit-kg";
                return StudioCopy.WingBriefRead($"a mass of {relation}{values} kg") +
                    (args.LoadN is not null || !rider && !kit ? StudioCopy.WingBriefReplacedBy(flag) : relation.Length > 0 ? StudioCopy.WingBriefUpperLoad : "");
            case WingNumberUse.Document:
                bool depth = r.UnitClass == "Length";
                return StudioCopy.WingBriefRead(depth ? $"a depth of {relation}{values} m" : r.UnitClass == "Speed" ? $"a cavitation speed of at least {values} kn" : $"a root thickness of {relation}{values} %") +
                    (depth ? Replaced(args.DepthM, "--depth-m") : StudioCopy.WingBriefNotPartOfRecipe);
        }
        var (name, unit, typed, option, planned) = r.Limit switch
        {
            WingLimitKind.Span => ("span", " mm", (object?)args.MaxSpanM, "--max-span-m", brief.MaxSpanM * 1000),
            WingLimitKind.Area => ("area", " cm²", args.TargetAreaM2, "--area-cm2", brief.TargetAreaM2 * 1e4),
            WingLimitKind.AspectRatio => ("aspect ratio", "", null, "", brief.AspectRatio),
            WingLimitKind.TipChordRatio => ("tip chord", " % of the root chord", args.Taper, "--taper", brief.EstimatedTaper * 100),
            WingLimitKind.TipChord => ("tip chord", " mm", null, "", brief.EstimatedTipChordM * 1000),
            _ => ("root chord", " mm", null, "", brief.EstimatedRootChordM * 1000)
        };
        string read = r.Values.Count == 2 ? $"{name} from {N(r.Values.Min())} to {N(r.Values.Max())}{unit}" : $"{name} {relation}{values}{unit}";
        return StudioCopy.WingBriefRead(read) + (r.UnitFilled ? StudioCopy.WingBriefUnitFilled : "") + (typed is not null ? StudioCopy.WingBriefReplacedBy(option)
            : r.Values.Count == 1 && r.Relation == WingLimitRelation.About && Near(planned, r.Values[0]) ? "" : StudioCopy.WingBriefPlanned(planned.ToString("0.##", CultureInfo.InvariantCulture) + unit));
    }

    private static string NotUsed(WingRequestReading r, WingUnused unused)
    {
        string value = N(r.Values[^1]);
        // What the person can type instead. A thing that Workbench does not measure has none.
        string? example = unused.Cause is WingUnusedCause.TurnedAway or WingUnusedCause.OtherThing or WingUnusedCause.Wind or WingUnusedCause.RangeEnd or WingUnusedCause.UpperRadius or WingUnusedCause.Replaced ? null : r.UnitClass switch
        {
            "Speed" => $"foil speed {value} kn", "Length" => $"span at most {value} mm", "Area" => $"area at most {value} cm2", "Mass" => $"{value} kg rider",
            "Percent" => $"tip chord under {value} % of the root chord", "None" => $"aspect ratio {value}", "Temperature" => $"water at {value} °C", _ => null
        };
        if (unused.Cause == WingUnusedCause.Replaced) return "not used." + StudioCopy.WingBriefReplacedBy("later words");
        return StudioCopy.WingBriefNotUsed(unused.Cause switch
        {
            WingUnusedCause.UnknownWord => StudioCopy.WingBriefUnknownWord(unused.Word), WingUnusedCause.TurnedAway => StudioCopy.WingBriefTurnedAway(unused.Word), WingUnusedCause.Wind => StudioCopy.WingBriefIsWind,
            WingUnusedCause.NoQuantity => StudioCopy.WingBriefNoQuantity, WingUnusedCause.NoUnit => StudioCopy.WingBriefNoUnit,
            WingUnusedCause.TwoValues => StudioCopy.WingBriefTwoValues, WingUnusedCause.Conflict => StudioCopy.WingBriefConflict,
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
