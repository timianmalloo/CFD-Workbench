using System.Globalization;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>What a speed is to the person, for the words beside it.</summary>
public enum StudioSpeedRole { Cruise, CruiseMiddle, RangeTop, HighestStated, Cavitation, Lowest, Verdict, BandMiddle }

/// <summary>A stated speed above the checked data: its flagged drag, or why there is none. It decides nothing (Ruling 425).</summary>
public sealed record StudioFlaggedSpeed(double SpeedKn, StudioSpeedRole Role, StudioPointTry Try, WingSpeedDrag? Drag);

/// <summary>The pressure screen of one speed at its own angle. <paramref name="Margin"/> is σ + Cp_min; null where the speed cannot be screened.</summary>
public sealed record StudioPressureScreen(double SpeedKn, StudioSpeedRole Role, StudioPointTry Try, double? Sigma, double? Margin, string? LowestPressureAt)
{
    public double? Share => Margin / Sigma;
}

/// <summary>What stands beside the checked verdict: the flagged speeds, and the pressure screen of the stated speeds with the worst one governing.</summary>
public sealed record StudioVerdictScreens(IReadOnlyList<StudioFlaggedSpeed> Flagged, IReadOnlyList<StudioPressureScreen> Pressure, double DepthMeters, bool DepthAssumed, bool OnlyInforms)
{
    public StudioPressureScreen? Governing => Pressure.Where(p => p.Share is not null).MinBy(p => p.Share);

    /// <summary>"Gap", "Tight margin" or "Met" for a stated speed; "Measured" when the person stated none, and "Pending" without a screen.</summary>
    public string PressureStatus => Governing is not { Share: { } share } ? "Pending" : OnlyInforms ? "Measured" : share <= 0 ? "Gap" : share <= Cavitation.DefaultMarginFraction ? "Tight margin" : "Met";

    /// <summary>
    /// Takes the screens of a verdict that <see cref="StudioLocalPoint.Work(StudioVerdictRequest, Action?, CancellationToken)"/> gave. It runs after the
    /// verdict is on the view, and it changes neither its speed nor its values.
    /// </summary>
    public static StudioVerdictScreens Take(StudioVerdictRequest request, StudioLocalEvaluation verdict, CancellationToken cancellation = default) =>
        Take(request, new StudioLocalPoint.Shape(request.FoilDslBytes, cancellation), verdict, cancellation);

    internal static StudioVerdictScreens Take(StudioVerdictRequest request, StudioLocalPoint.Shape shape, StudioLocalEvaluation verdict, CancellationToken cancellation)
    {
        var point = verdict.Point ?? throw new ArgumentException("The estimate has no verdict point.", nameof(verdict));
        var estimates = new Dictionary<double, (StudioPointTry Try, StudioLocalEvaluation? Local)>();
        if (point.Try.Answer != StudioPointAnswer.NoAngle && point.Try.Answer != StudioPointAnswer.OutsideMethod)
            estimates[point.SpeedKn] = (point.Try with { Answer = StudioPointAnswer.Assessed }, verdict);

        (StudioPointTry Try, StudioLocalEvaluation? Local) At(double knots)
        {
            if (estimates.TryGetValue(knots, out var known)) return known;
            var at = StudioLocalPoint.Trim(shape, knots, point.Load, point.Water, cancellation);
            return estimates[knots] = (at, at.Answer == StudioPointAnswer.Assessed ? StudioLocalPoint.Estimate(request, shape, at, point.Load, point.Water, cancellation) : null);
        }

        // The flagged line: a stated cruise speed first, then the stated top speed, and only where Re alone ends the checked data.
        double checkedTo = NeuralFoilPolarSource.ReynoldsMax * point.Water.Nu / shape.WidestChordM / DisciplinePresets.KnotsToMps;
        var flagged = new List<StudioFlaggedSpeed>();
        var wanted = new List<(double Knots, StudioSpeedRole Role)>();
        if (point.Stated.Cruise is { } cruise) wanted.Add(((cruise.LowKn + cruise.HighKn) / 2, cruise.LowKn == cruise.HighKn ? StudioSpeedRole.Cruise : StudioSpeedRole.CruiseMiddle));
        if (point.Stated.TopKn is { } top) wanted.Add((top, point.Stated.Range is null ? StudioSpeedRole.HighestStated : StudioSpeedRole.RangeTop));
        foreach (var (knots, role) in wanted.Where(w => w.Knots > checkedTo).DistinctBy(w => w.Knots))
        {
            var (at, local) = At(knots);
            flagged.Add(new(knots, role, at, local is null ? null : WingSpeedDrag.Of(local.Strips, point.Water, local.SpeedMps, shape.Source, s => s.YHigh - s.YLow ?? 0, cancellation)));
        }

        var pressure = new List<StudioPressureScreen>();
        foreach (var (knots, role) in PressureSpeeds(request, shape, point, At))
        {
            if (pressure.Any(p => p.SpeedKn == knots)) continue;
            var (at, local) = At(knots);
            pressure.Add(new(knots, role, at, local?.Sigma, local?.Sigma + local?.MinCp, local?.LowestPressureAt));
        }
        var (depth, assumed) = StudioLocalPoint.DepthOf(request.Brief);
        return new(flagged, pressure, depth, assumed, point.Source == StudioSpeedSource.BandMiddle && StatedCavitationKn(request.Brief) is null);
    }

    /// <summary>A cavitation speed that the person stated. The one of the brief that the Studio starts with is a default and no target.</summary>
    internal static double? StatedCavitationKn(FoilReq2Document? brief) =>
        brief?.FindObjective("cavitation_ceiling") is { Tag.Kind: "@stated", Quantity: { } speed } && speed.TryToKnots(out double knots) ? knots : null;

    private static IEnumerable<(double Knots, StudioSpeedRole Role)> PressureSpeeds(StudioVerdictRequest request, StudioLocalPoint.Shape shape, StudioVerdictPoint point,
        Func<double, (StudioPointTry Try, StudioLocalEvaluation? Local)> at)
    {
        if (StatedCavitationKn(request.Brief) is { } goal) yield return (goal, StudioSpeedRole.Cavitation);
        else if (point.Stated.TopKn is { } top) yield return (top, point.Stated.Range is null ? StudioSpeedRole.HighestStated : StudioSpeedRole.RangeTop);
        // The nose governs at the lowest stated speed that trims inside the method. A range states every speed in it.
        double lift = StudioLocalPoint.LowestLift(shape, point.Load, point.Water);
        if (point.Stated.Range is { } range)
        {
            double low = Math.Max(range.LowKn, StudioLocalPoint.Up(lift));
            if (low <= range.HighKn && at(low).Try.Answer != StudioPointAnswer.Assessed) low = Math.Round(low + 0.1, 1);
            if (low <= range.HighKn) yield return (low, StudioSpeedRole.Lowest);
        }
        else if (point.Stated.SpeedsKn.Where(v => v >= lift).Order().Cast<double?>().FirstOrDefault(v => at(v!.Value).Try.Answer == StudioPointAnswer.Assessed) is { } single)
            yield return (single, StudioSpeedRole.Lowest);
        yield return (point.SpeedKn, point.Source == StudioSpeedSource.BandMiddle ? StudioSpeedRole.BandMiddle : StudioSpeedRole.Verdict);
    }
}

/// <summary>The words of the flagged line (COPY-2350 to 2353) and of the pressure screen (COPY-2354, 2440 to 2443).</summary>
public static class StudioScreenWords
{
    private static string F(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>The flagged line, one for all its speeds; null when none stands. The pair never stands without the sentence that it is no error band.</summary>
    public static string? Flagged(StudioVerdictScreens screens, StudioLocalLoad? load)
    {
        var drags = screens.Flagged.Where(f => f.Drag is WingSpeedDrag.Flagged).Select(f => (f.SpeedKn, f.Role, ((WingSpeedDrag.Flagged)f.Drag!).Drag)).ToArray();
        var lines = new List<string>();
        if (drags is [var one]) lines.Add(Labels.FlaggedWingDrag(one.SpeedKn, one.Drag, ", " + Role(one.Role))); // COPY-2350
        else if (drags is [var first, var second]) // COPY-2350
            lines.Add(F($"At {first.SpeedKn:0.##} kn, {Role(first.Role)}: front wing drag {first.Drag.DragNcrit2N:0.0} N or {first.Drag.DragNcrit4N:0.0} N; at {second.SpeedKn:0.##} kn, {Role(second.Role)}: {second.Drag.DragNcrit2N:0.0} N or {second.Drag.DragNcrit4N:0.0} N. Both computed, not validated. ")
                + Labels.FlaggedPairs + F($"The widest chords are at Reynolds number {first.Drag.HighestReynolds:#,0} and {second.Drag.HighestReynolds:#,0}, above {NeuralFoilPolarSource.ReynoldsMax:#,0}, where the checked data ends. The verdict and targets do not use them."));
        foreach (var f in screens.Flagged.Where(f => f.Drag is not WingSpeedDrag.Flagged))
            lines.Add(f.Try.Answer switch
            {
                StudioPointAnswer.NoAngle => F($"No drag at {f.SpeedKn:0.##} kn: no angle from −4° to 10° carries {StudioVerdictWords.Load(load!)}."), // COPY-2352
                StudioPointAnswer.OutsideMethod => F($"No drag at {f.SpeedKn:0.##} kn: carrying {StudioVerdictWords.Load(load!)} takes part of the wing beyond what the lift method covers."), // COPY-2352
                _ when f.Drag is WingSpeedDrag.None { Reason: WingSpeedDrag.AboveBoundCode } none => Labels.NoDragAboveBound(f.SpeedKn, none.HighestReynolds), // COPY-2351
                _ => F($"No drag at {f.SpeedKn:0.##} kn: {StudioVerdictWords.Reason((f.Drag as WingSpeedDrag.None)?.Reason)}.") // COPY-2351
            });
        return lines.Count == 0 ? null : string.Join(" ", lines);
    }

    /// <summary>The pressure screen that governs, and every speed that cannot be screened.</summary>
    public static string Pressure(StudioVerdictScreens screens, StudioLocalLoad? load)
    {
        const string scope = "A screen, not a prediction: smooth wing, steady straight flight, deep-water pressures; no roughness, gust, turn or tip vortex.";
        string depth = F($"{screens.DepthMeters:0.##} m") + (screens.DepthAssumed ? " (assumed)" : ""); // COPY-2441
        var lines = new List<string>();
        if (screens.Governing is { Margin: { } margin } worst)
            lines.Add(F($"Pressure screen at {worst.SpeedKn:0.##} kn{(worst.Role == StudioSpeedRole.BandMiddle ? ", middle of the cruise band" : "")}, {worst.Try.AlphaDeg:0.0}°, {depth}: ") + (margin > 0 // COPY-2354, 2440, 2443
                ? F($"the lowest pressure stays above vapour pressure, margin {margin:0.00}. ")
                : $"the lowest pressure falls below vapour pressure at {worst.LowestPressureAt ?? "the wing"}; cavitation can start there. ") + scope);
        foreach (var p in screens.Pressure.Where(p => p.Margin is null))
            lines.Add(F($"Not screened at {p.SpeedKn:0.##} kn: ") + (p.Try.Answer switch // COPY-2442
            {
                StudioPointAnswer.NoAngle => $"no angle from −4° to 10° carries {StudioVerdictWords.Load(load!)}.",
                StudioPointAnswer.OutsideMethod => $"carrying {StudioVerdictWords.Load(load!)} takes part of the wing beyond what the lift method covers.",
                _ => "the pressure could not be computed there."
            }));
        return string.Join(" ", lines);
    }

    private static string Role(StudioSpeedRole role) => role switch
    {
        StudioSpeedRole.Cruise => "your cruise speed", StudioSpeedRole.CruiseMiddle => "the middle of your cruise range",
        StudioSpeedRole.RangeTop => "the top of your range", _ => "the highest speed in your brief"
    };
}
