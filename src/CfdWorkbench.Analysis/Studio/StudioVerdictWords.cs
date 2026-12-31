using System.Globalization;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>The words of the local verdict (docs/design/local-verdict-speed.md, section 3; DESIGN.md, COPY-2300 to 2319). No text holds a code.</summary>
public static class StudioVerdictWords
{
    public const string WorkingOut = "Working out the local verdict…"; // COPY-2318
    public const string AnotherSpeed = "Still working: trying another speed…"; // COPY-2318
    public const string NoSpeedAnswers = "No speed with an answer was found for this load in this water."; // COPY-2313

    private static string F(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    private static string Kn(double knots) => F($"{knots:0.##} kn");
    private static string Ends(WingSpeedRange range) => F($"{range.LowKn:0.##} to {range.HighKn:0.##} kn");

    /// <summary>The newtons with the kilograms that the person typed. A load typed in newtons has none.</summary>
    public static string Load(StudioLocalLoad load) => F($"{load.Newtons:0} N") + (load.RiderKg is not { } rider ? ""
        : load.GearKg is not { } gear ? F($" ({rider:0.##} kg)")
        : F($" ({rider:0.##} kg rider and {(load.GearIsUpperLimit ? "up to " : "")}{gear:0.##} kg gear)"));

    /// <summary>The line above the rows: speed and why, angle, load and water.</summary>
    public static string Point(StudioVerdictPoint point)
    {
        string speed = point.Source switch
        {
            StudioSpeedSource.Stated => $"{Kn(point.SpeedKn)}, stated in the brief", // COPY-2300
            StudioSpeedSource.BandMiddle => $"{Kn(point.SpeedKn)}: middle of the {point.Discipline} cruise band ({F($"{point.BandMinKn:0.##} to {point.BandMaxKn:0.##}")} kn)", // COPY-2301
            StudioSpeedSource.RangeMiddle => $"{Kn(point.SpeedKn)}: middle of the {point.Discipline} cruise band, inside your {Ends(point.Stated.Range!)}", // COPY-2302
            StudioSpeedSource.RangeEnd => $"{Kn(point.SpeedKn)}: the end of your {Ends(point.Stated.Range!)} that is nearest to the {point.Discipline} cruise band", // COPY-2302
            StudioSpeedSource.RangeNearest => $"{Kn(point.SpeedKn)}: inside your {Ends(point.Stated.Range!)}, the speed nearest to the middle of the {point.Discipline} cruise band that can be assessed", // COPY-2302
            StudioSpeedSource.CruiseMiddle => $"{Kn(point.SpeedKn)}: middle of your cruise range, {Ends(point.Stated.Cruise!)}", // COPY-2303
            _ => point.Stated.Cruise is { } cruise && cruise.LowKn == cruise.HighKn
                ? $"{Kn(point.SpeedKn)}: the speed nearest to your cruise speed of {Kn(cruise.LowKn)} that can be assessed" // COPY-2303
                : $"{Kn(point.SpeedKn)}: the speed nearest to the middle of your cruise range, {Ends(point.Stated.Cruise!)}, that can be assessed" // COPY-2303
        };
        string angle = point.Load is not { } load ? F($"{StudioLocalPoint.FixedAlphaDeg:0.0}° fixed angle, no load given") // COPY-2305
            : point.Try is { Answer: StudioPointAnswer.Assessed, AlphaDeg: { } alpha } ? F($"{alpha:0.0}°, the angle at which the front wing alone carries {(load.Assumed ? "an assumed " : "")}{Load(load)}") // COPY-2300, 2304
            : $"{(load.Assumed ? "an assumed " : "")}{Load(load)} on the front wing alone"; // COPY-2300, 2304
        return $"{speed} · {angle} · {WaterText(point.Water)}";
    }

    public static string WaterText(WaterRecord water) => F($"{(water.SalinityGPerKg > 0 ? "salt" : "fresh")} water, {water.TemperatureC:0.#} °C");

    /// <summary>The stated speed that was passed over, and why; null when none was.</summary>
    public static string? PassedOver(StudioVerdictPoint point)
    {
        if (point.PassedOver is not { } first) return null;
        string cause = first.Answer switch
        {
            StudioPointAnswer.NoAngle => $"no angle from −4° to 10° carries {Load(point.Load!)} there", // COPY-2307
            StudioPointAnswer.OutsideMethod => $"carrying {Load(point.Load!)} there takes part of the wing beyond what the lift method covers", // COPY-2308
            _ => "the drag data does not cover part of the wing there" // COPY-2306
        };
        string outside = point.InsideCruise ? "" : point.Stated.Cruise is { } cruise ? $", outside your cruise range ({Ends(cruise)})" // COPY-2309
            : F($", outside the {point.Discipline} cruise band ({point.BandMinKn:0.##} to {point.BandMaxKn:0.##} kn)"); // COPY-2309
        return $"The brief also states {Kn(first.SpeedKn)}, but {cause}, so this verdict is at {Kn(point.SpeedKn)}{outside}.";
    }

    /// <summary>Why the point has no drag and no lift-to-drag ratio, and which speeds have one.</summary>
    public static string NotAssessed(StudioLocalEvaluation local)
    {
        var point = local.Point ?? throw new ArgumentException("The estimate has no verdict point.", nameof(local));
        string cause = Cause(point.Try, point.Load, local);
        return cause + " " + (point.Span is { } span
            ? $"The method can assess this wing from {F($"{span.LowKn:0.#} to {span.HighKn:0.#}")} kn{(point.Load is null ? "" : " with this load")}, in this water. That is the reach of the method, not the wing's speed range." // COPY-2312
            : NoSpeedAnswers);
    }

    private static string Cause(StudioPointTry at, StudioLocalLoad? load, StudioLocalEvaluation local) => at.Answer switch
    {
        StudioPointAnswer.NoAngle => F($"Not assessed at {at.SpeedKn:0.##} kn: no angle from −4° to 10° carries {Load(load!)}. At {(at.LimitAlphaDeg < 0 ? "−" : "")}{Math.Abs(at.LimitAlphaDeg):0}° the wing lifts {at.LimitLiftN:0} N."), // COPY-2316
        StudioPointAnswer.OutsideMethod => $"Not assessed at {Kn(at.SpeedKn)}: carrying {Load(load!)} takes part of the wing beyond what the lift method covers. Stall is not modelled, so the wing may not carry this load.", // COPY-2317
        _ => Range(local) is { } range ? $"Not assessed at {Kn(at.SpeedKn)}: the drag data does not cover part of the wing at this speed, because {range}." // COPY-2310
            : $"Not assessed at {Kn(at.SpeedKn)}: {Reason(local.MissingDragCode)}." // COPY-2310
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

    /// <summary>The place of the lowest pressure of the governing station, in words; null without a judged station.</summary>
    internal static string? Place(SectionTierResult tier)
    {
        if (tier.Cavitation.CpMin is null || tier.Stations.FirstOrDefault(s => s.Eta == tier.GoverningEta) is not { } station) return null;
        (double x, string side) = SectionDisplay.CpMinLocation(station.Estimate.Panel);
        return F($"{Math.Abs(station.Eta) * 100:0} % of the half span, {x * 100:0} % of the chord, {side} side");
    }
}
