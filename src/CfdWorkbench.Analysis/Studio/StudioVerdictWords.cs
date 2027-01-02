using System.Globalization;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>The words of the local verdict (docs/design/local-verdict-speed.md, section 3; DESIGN.md, COPY-2300 to 2319). No text holds a code.</summary>
public static class StudioVerdictWords
{
    public const string WorkingOut = "Working out the local verdict…"; // COPY-2318
    public const string AnotherSpeed = "Still working: trying another speed…"; // COPY-2318
    public const string NoWing = "No verdict: no wing is open. Open or seed a hydrofoil first."; // COPY-2355
    public const string Replaced = "No verdict for this command: the wing or its brief changed, or the wing was closed, before it was worked out. Type /verdict for the one that stands now."; // COPY-2356
    /// <summary>A run that ended without an answer. Without a reason of the program's own, the text names none.</summary>
    public static string Failed(string? reason) => "The local verdict could not be worked out: " + (reason is null ? "the calculation stopped with an error." : reason.Trim().TrimEnd('.') + ".") + " Type /verdict to try again."; // COPY-2357
    /// <summary>The lift and the drag stand, and the run ended before what stands beside them.</summary>
    public static string ScreensFailed(string? reason) => "The pressure screen could not be worked out: " + (reason is null ? "the calculation stopped with an error." : reason.Trim().TrimEnd('.') + ".") + " Type /verdict to try again."; // COPY-2357
    public const string RequestIsOlder = "Nothing was sent: the wing, its brief or the shown 3D result changed after this request was prepared. Ask again."; // COPY-2358
    public const string AnswerIsOlder = "The answer of the assistant is not shown: the wing, its brief or the shown 3D result changed after it was asked. Ask again."; // COPY-2358
    public const string NoSpeedAnswers = "No speed with an answer was found for this load in this water."; // COPY-2313

    private static string F(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    /// <summary>Newtons and knots: what a text holds that has no view, and so no units setting.</summary>
    public static UnitPreferences Newtons { get; } = new(Units.Metric, ForceUnitMode.Scientific, SpeedUnitMode.Knots);

    /// <summary>A speed in the unit of the units setting.</summary>
    internal static string Speed(double knots, UnitPreferences? units = null) => F($"{SpeedValue(knots, units):0.##} {Labels.SpeedUnit(units ?? Newtons)}");
    private static double SpeedValue(double knots, UnitPreferences? units) => Labels.SpeedUnit(units ?? Newtons) == "kn" ? knots : knots * DisciplinePresets.KnotsToMps;
    private static string Ends(double low, double high, UnitPreferences? units) => F($"{SpeedValue(low, units):0.##} to {Speed(high, units)}");
    private static string Ends(WingSpeedRange range, UnitPreferences? units) => Ends(range.LowKn, range.HighKn, units);
    /// <summary>A force in the one unit of the units setting.</summary>
    internal static string Force(double newtons, UnitPreferences? units = null)
    {
        double shown = Labels.Force(newtons, units ?? Newtons);
        // Three figures or so in every unit, and the same decimals for both values of a pair.
        string figures = shown.ToString(shown >= 200 ? "0" : shown >= 20 ? "0.0" : "0.00", CultureInfo.InvariantCulture);
        return figures + " " + Labels.ForceUnit(units ?? Newtons);
    }

    /// <summary>The load in the unit of the setting. In kilograms it is the person's own figure, rider and gear, and never the newtons divided back.</summary>
    public static string Load(StudioLocalLoad load, UnitPreferences? units = null)
    {
        if (Labels.ForceUnit(units ?? Newtons) != "kg" || load.RiderKg is not { } rider) return Labels.ForceUnit(units ?? Newtons) == "N" ? F($"{load.Newtons:0} N") : Force(load.Newtons, units);
        return load.GearKg is not { } gear ? F($"{rider:0.##} kg") : F($"{rider + gear:0.##} kg ({rider:0.##} kg rider and {(load.GearIsUpperLimit ? "up to " : "")}{gear:0.##} kg gear)");
    }

    /// <summary>The line above the rows: speed and why, angle, load and water.</summary>
    public static string Point(StudioVerdictPoint point, UnitPreferences? units = null)
    {
        string speed = point.Source switch
        {
            StudioSpeedSource.Stated => $"{Speed(point.SpeedKn, units)}, stated in the brief", // COPY-2300
            StudioSpeedSource.BandMiddle => $"{Speed(point.SpeedKn, units)}: middle of the {point.Discipline} cruise band ({Ends(point.BandMinKn, point.BandMaxKn, units)})", // COPY-2301
            StudioSpeedSource.RangeMiddle => $"{Speed(point.SpeedKn, units)}: middle of the {point.Discipline} cruise band, inside your {Ends(point.Stated.Range!, units)}", // COPY-2302
            StudioSpeedSource.RangeEnd => $"{Speed(point.SpeedKn, units)}: the end of your {Ends(point.Stated.Range!, units)} that is nearest to the {point.Discipline} cruise band", // COPY-2302
            StudioSpeedSource.RangeNearest => $"{Speed(point.SpeedKn, units)}: inside your {Ends(point.Stated.Range!, units)}, the speed nearest to the middle of the {point.Discipline} cruise band that can be assessed", // COPY-2302
            StudioSpeedSource.CruiseMiddle => $"{Speed(point.SpeedKn, units)}: middle of your cruise range, {Ends(point.Stated.Cruise!, units)}", // COPY-2303
            _ => point.Stated.Cruise is { } cruise && cruise.LowKn == cruise.HighKn
                ? $"{Speed(point.SpeedKn, units)}: the speed nearest to your cruise speed of {Speed(cruise.LowKn, units)} that can be assessed" // COPY-2303
                : $"{Speed(point.SpeedKn, units)}: the speed nearest to the middle of your cruise range, {Ends(point.Stated.Cruise!, units)}, that can be assessed" // COPY-2303
        };
        string angle = point.Load is not { } load ? F($"{StudioLocalPoint.FixedAlphaDeg:0.0}° fixed angle, no load given") // COPY-2305
            : point.Try is { Answer: StudioPointAnswer.Assessed, AlphaDeg: { } alpha } ? F($"{alpha:0.0}°, the angle at which the front wing alone carries {(load.Assumed ? "an assumed " : "")}{Load(load, units)}") // COPY-2300, 2304
            : $"{(load.Assumed ? "an assumed " : "")}{Load(load, units)} on the front wing alone"; // COPY-2300, 2304
        return $"{speed} · {angle} · {WaterText(point.Water)}";
    }

    public static string WaterText(WaterRecord water) => F($"{(water.SalinityGPerKg > 0 ? "salt" : "fresh")} water, {water.TemperatureC:0.#} °C");

    /// <summary>The stated speed that was passed over, and why; null when none was.</summary>
    public static string? PassedOver(StudioVerdictPoint point, UnitPreferences? units = null)
    {
        if (point.PassedOver is not { } first) return null;
        string cause = first.Answer switch
        {
            StudioPointAnswer.NoAngle => $"no angle from −4° to 10° carries {Load(point.Load!, units)} there", // COPY-2307
            StudioPointAnswer.OutsideMethod => $"carrying {Load(point.Load!, units)} there takes part of the wing beyond what the lift method covers", // COPY-2308
            _ => "the drag data does not cover part of the wing there" // COPY-2306
        };
        string outside = point.InsideCruise ? "" : point.Stated.Cruise is { } cruise ? $", outside your cruise range ({Ends(cruise, units)})" // COPY-2309
            : $", outside the {point.Discipline} cruise band ({Ends(point.BandMinKn, point.BandMaxKn, units)})"; // COPY-2309
        return $"The brief also states {Speed(first.SpeedKn, units)}, but {cause}, so this verdict is at {Speed(point.SpeedKn, units)}{outside}.";
    }

    /// <summary>Why the point has no drag and no lift-to-drag ratio, and which speeds have one.</summary>
    public static string NotAssessed(StudioLocalEvaluation local, UnitPreferences? units = null)
    {
        var point = local.Point ?? throw new ArgumentException("The estimate has no verdict point.", nameof(local));
        string cause = Cause(point.Try, point.Load, local, units);
        return cause + " " + (point.Span is { } span
            ? $"The method can assess this wing from {Ends(span.LowKn, span.HighKn, units)}{(point.Load is null ? "" : " with this load")}, in this water. That is the reach of the method, not the wing's speed range." // COPY-2312
            : NoSpeedAnswers);
    }

    private static string Cause(StudioPointTry at, StudioLocalLoad? load, StudioLocalEvaluation local, UnitPreferences? units) => at.Answer switch
    {
        StudioPointAnswer.NoAngle => F($"Not assessed at {Speed(at.SpeedKn, units)}: no angle from −4° to 10° carries {Load(load!, units)}. At {(at.LimitAlphaDeg < 0 ? "−" : "")}{Math.Abs(at.LimitAlphaDeg):0}° the wing lifts {Force(at.LimitLiftN ?? 0, units)}."), // COPY-2316
        StudioPointAnswer.OutsideMethod => $"Not assessed at {Speed(at.SpeedKn, units)}: carrying {Load(load!, units)} takes part of the wing beyond what the lift method covers. Stall is not modelled, so the wing may not carry this load.", // COPY-2317
        _ => Range(local) is { } range ? $"Not assessed at {Speed(at.SpeedKn, units)}: the drag data does not cover part of the wing at this speed, because {range}." // COPY-2310
            : $"Not assessed at {Speed(at.SpeedKn, units)}: {Reason(local.MissingDragCode)}." // COPY-2310
    };

    /// <summary>The causes that lie in the range of the data; null for every other cause.</summary>
    private static string? Range(StudioLocalEvaluation local) => local.MissingDragCode switch // COPY-2311
    {
        "ANA-POLAR-RE-OUTSIDE" when local.HighestReynolds > NeuralFoilPolarSource.ReynoldsMax =>
            F($"its widest chords are too wide for this speed (Reynolds number above {NeuralFoilPolarSource.ReynoldsMax:#,0}, where the data ends)"),
        "ANA-POLAR-RE-OUTSIDE" => F($"its narrowest chords are too narrow for this speed (Reynolds number below {NeuralFoilPolarSource.ReynoldsMin:#,0}, where the data starts)"),
        "ANA-POLAR-ALPHA-OUTSIDE" => "the water meets it at an angle that the data does not hold",
        _ => null
    };

    internal static string Reason(string? code) => code switch // COPY-2311
    {
        "ANA-POLAR-NOT-CONVERGED" => "the drag calculation did not settle for part of the wing",
        "ANA-POLAR-NONCOMPUTABLE" => "the section shape of part of the wing is outside what the drag calculation can describe",
        "ANA-POLAR-PROFILE-MISSING" => "part of the wing has no section shape on record",
        "ANA-POLAR-CD-UNAVAILABLE" or "ANA-POLAR-UNAVAILABLE" => "the drag calculation gave no value for part of the wing",
        _ => "the program could not compute the drag. This is a fault of the program, not of the wing"
    };

    /// <summary>The drag names what its section was compared with (Ruling 431). One copy row, so that the state of each section can take its place here.</summary>
    public const string SectionCompared = "The section drag was compared with XFOIL, a calculation, and not with a measurement."; // COPY-2444
    public const string SharpEdge = "Computed for a sharp trailing edge; a built edge is not included."; // COPY-2445 (Ruling 431 D2)
    public const string LiftWithoutViscosity = "Lift is computed without viscosity. Sections measured in air near Reynolds 1 million carried up to 15 % less lift per degree; the angle and the lowest speed may be higher."; // COPY-2446 (Ruling 433 D6)
    private const string RatioNote = "Lift-to-drag ratio of the front wing alone at this speed and angle; mast, fuselage and tail are not in it. The brief sets no target for it."; // COPY-2314

    /// <summary>
    /// The local verdict in the order that a rider reads it: the speeds, the drag, and what was not checked. The terms of the method stand
    /// in <see cref="StudioLocalWords.Details"/>. Null for an estimate without a verdict point.
    /// </summary>
    public static StudioLocalWords? Of(StudioLocalEvaluation local, UnitPreferences? units = null)
    {
        if (local.Point is not { } point) return null;
        var screens = local.Screens;
        bool assessed = local.GlideLd is not null && local.TotalDragNewtons is not null;
        string? flagged = screens is null ? null : StudioScreenWords.Flagged(screens, point.Load, units);
        var details = new List<string> { LiftWithoutViscosity };
        if (assessed) details.Insert(0, F($"Reynolds number of the widest chords {local.HighestReynolds:#,0}, checked up to {NeuralFoilPolarSource.ReynoldsMax:#,0}. The drag is the mean of two inflows, Ncrit 2 and 4, and holds the induced drag."));
        if (local.TakeoffKnots is not null) details.Add(LowestSpeedDetail);
        if (screens is not null) details.AddRange(StudioScreenWords.Details(screens));
        return new StudioLocalWords(Point(point, units), assessed ? RatioNote : NotAssessed(local, units))
        {
            PassedOver = PassedOver(point, units),
            LowestSpeed = local.TakeoffKnots is { } low && point.Load is { } carried ? LowestSpeed(low, carried, units) : null,
            Glide = assessed ? F($"{local.GlideLd:0.0}, drag {Force(local.TotalDragNewtons!.Value, units)}") : null,
            Flagged = flagged,
            NotChecked = assessed || flagged is not null ? (TipStrips(point) is { } tips ? tips + " " : "") + SharpEdge + " " + SectionCompared : null,
            Pressure = screens?.Governing is { UsedPercent: { } used } worst ? F($"uses {used:0} % of the pressure available at {Speed(worst.SpeedKn, units)}") : null,
            PressureNote = screens is null ? local.ScreensNotComputed ?? ScreensRunning : StudioScreenWords.Pressure(screens, point.Load, units),
            PressureStatus = screens?.PressureStatus ?? "Pending",
            PressureTarget = screens is null || screens.OnlyInforms || screens.Pressure is not [{ Role: StudioSpeedRole.Cavitation or StudioSpeedRole.RangeTop or StudioSpeedRole.HighestStated } first, ..] ? null : "clear at " + Speed(first.SpeedKn, units),
            Details = details
        };
    }

    /// <summary>The word that stands wherever the drag of a wing with such strips does (Ruling 435 D2); null for every other wing.</summary>
    public static string? TipStrips(StudioVerdictPoint point) => point.Try.TipsNotJudged is { } tips
        ? F($"The tips, {100 * tips.Area:0.0} % of the area and {100 * tips.Lift:0.0} % of the lift, are swept past 30 degrees and are not judged; their drag counts as computed.") : null; // COPY-2654

    /// <summary>How the lowest speed is rounded; it stands behind Details beside <see cref="LowestSpeed"/>.</summary>
    public const string LowestSpeedDetail = "Lowest speed: the wing stands at the first limit it meets, 10 degrees of wing angle, 10 degrees from zero lift on a strip, or a strip lift coefficient of 1.0. Half a percent is added, and the speed is rounded up to the next 0.1 kn."; // COPY-2449

    /// <summary>The lowest speed with its load, for every surface that shows it (Ruling 438).</summary>
    public static string LowestSpeed(double knots, StudioLocalLoad load, UnitPreferences? units = null) =>
        $"The front wing alone carries {(load.Assumed ? "an assumed " : "")}{Load(load, units)} from {Speed(knots, units)}, inside every limit of the lift method. Stall is not modelled; the real lowest speed may be higher."; // COPY-2449

    public const string ScreensRunning = "Working out the pressure screen…"; // COPY-2447

    /// <summary>The place of the lowest pressure of the governing station, in words; null without a judged station.</summary>
    internal static string? Place(SectionTierResult tier)
    {
        if (tier.Cavitation.CpMin is null || tier.Stations.FirstOrDefault(s => s.Eta == tier.GoverningEta) is not { } station) return null;
        (double x, string side) = SectionDisplay.CpMinLocation(station.Estimate.Panel);
        return F($"{Math.Abs(station.Eta) * 100:0} % of the half span, {x * 100:0} % of the chord, {side} side");
    }
}
