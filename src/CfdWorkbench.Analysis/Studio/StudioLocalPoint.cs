using System.Collections.Concurrent;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>The speeds that the person stated, from the one reader of a brief. A speed that Workbench added is never in it.</summary>
public sealed record StudioStatedSpeeds(IReadOnlyList<double> SpeedsKn, WingSpeedRange? Range = null, WingSpeedRange? Cruise = null)
{
    public static StudioStatedSpeeds None { get; } = new([]);

    /// <summary>The upper end of a stated range, or the highest single speed.</summary>
    public double? TopKn => Range?.HighKn ?? (SpeedsKn.Count == 0 ? null : SpeedsKn.Max());
}

/// <summary>What the front wing has to carry. The kilograms are the person's own figures, never the newtons divided back.</summary>
public sealed record StudioLocalLoad(double Newtons, bool Assumed, double? RiderKg = null, double? GearKg = null, bool GearIsUpperLimit = false)
{
    public static StudioLocalLoad? Of(FoilReq2Document? brief)
    {
        if (brief?.Rider.Find("mass") is not { } mass || !mass.Quantity.TryToKg(out double rider) || !(rider > 0)) return null;
        var gear = brief.Rider.Find("kit") ?? brief.Rider.Find("foil_mass");
        double? kg = gear is not null && gear.Quantity.TryToKg(out double found) && found > 0 ? found : null;
        return new((rider + (kg ?? 0)) * GoalStateVersion.StandardGravity, mass.Tag.Kind != "@stated", rider, kg, gear?.Tag.Rationale == "Upper limit");
    }
}

/// <summary>Everything that the local verdict depends on.</summary>
public sealed record StudioVerdictRequest(byte[] FoilDslBytes, string AcceptedId, FoilReq2Document? Brief, StudioStatedSpeeds Stated)
{
    /// <summary>The preset that seeded the wing; null takes the discipline of the brief.</summary>
    public string? SeedPresetId { get; init; }
    /// <summary>A load that the person typed in newtons, or a wing brief's own; overrides the mass of the document.</summary>
    public StudioLocalLoad? Load { get; init; }
    /// <summary>The depth of the compiled wing brief, and the preset that it comes from when the person stated none.</summary>
    public (double Meters, string? PresetOf)? Depth { get; init; }
}

/// <summary>Where the speed of a verdict comes from, which is what the person reads beside it.</summary>
public enum StudioSpeedSource { Stated, BandMiddle, RangeMiddle, RangeEnd, RangeNearest, CruiseMiddle, CruiseNearest }

/// <summary>What the method can say at one speed.</summary>
public enum StudioPointAnswer
{
    Assessed,
    /// <summary>A part of the wing has no section drag.</summary>
    NoDrag,
    /// <summary>No angle in the bracket carries the load.</summary>
    NoAngle,
    /// <summary>The load takes part of the wing outside the envelope of the lift method.</summary>
    OutsideMethod
}

/// <summary>One speed with its own trim. <paramref name="LimitLiftN"/> is the lift at the end of the bracket when no angle carries the load.</summary>
public sealed record StudioPointTry(double SpeedKn, StudioPointAnswer Answer, double? AlphaDeg, double? LimitLiftN = null, double LimitAlphaDeg = StudioSolvePlan.MaxHoldAlphaDeg)
{
    /// <summary>The shares of the area and the lift of tips past the sweep limit: their drag counts, and it is not judged. Null without any.</summary>
    public (double Area, double Lift)? TipsNotJudged { get; init; }
}

/// <summary>The point of a local verdict: its speed and why, the angle, the load, the water, and what stands when it has no answer.</summary>
public sealed record StudioVerdictPoint(double SpeedKn, StudioSpeedSource Source, StudioPointTry Try, StudioLocalLoad? Load, WaterRecord Water)
{
    public string Discipline { get; init; } = "";
    public double BandMinKn { get; init; }
    public double BandMaxKn { get; init; }
    public StudioStatedSpeeds Stated { get; init; } = StudioStatedSpeeds.None;
    /// <summary>The stated speed that would have come first and has no answer, when another one answers.</summary>
    public StudioPointTry? PassedOver { get; init; }
    /// <summary>The span with an answer, each end confirmed at its own angle. Asked for only when the verdict has none.</summary>
    public (double LowKn, double HighKn)? Span { get; init; }

    public bool InsideCruise => Stated.Cruise is { } c ? SpeedKn >= c.LowKn && SpeedKn <= c.HighKn : SpeedKn >= BandMinKn && SpeedKn <= BandMaxKn;
}

/// <summary>
/// Which speed, angle and water the local verdict of the Studio stands at (Ruling 424; docs/design/local-verdict-speed.md). At a fixed
/// angle the lift coefficient of the lattice does not depend on speed, so each limit of the method gives one speed, without a search.
/// </summary>
public static class StudioLocalPoint
{
    /// <summary>The angle of a brief without any load.</summary>
    public const double FixedAlphaDeg = 2.5;
    public const int MostTries = 3;
    private const double Knot = DisciplinePresets.KnotsToMps;
    private const double ReferenceKn = 10;

    /// <summary>What depends on the shape alone: placed stations, zero-lift angles and the lift at the ends of the bracket.</summary>
    internal sealed class Shape
    {
        private readonly ProductWingMethod method = new();
        private readonly IReadOnlyDictionary<double, double> zeroLift;
        private readonly double? blendStart;
        // The searches bisect one bracket, so runs at other speeds ask for the same angles again.
        private readonly ConcurrentDictionary<double, double> lifts = new();
        private readonly ConcurrentDictionary<double, WingEnvelopeReading> readings = new();

        private const int Kept = 16;
        private static readonly Lock Gate = new();
        private static readonly Dictionary<string, Task<Shape?>> Shapes = new(StringComparer.Ordinal);

        /// <summary>
        /// The shape of a source, worked out once for every reader: the verdict, its screens, the lowest speed of a scorecard, another view.
        /// Who comes second waits for the first. When the first is cancelled, the next one works it out.
        /// </summary>
        public static Shape Of(byte[] source, CancellationToken cancellation)
        {
            string key = Identity.Blake3(source);
            while (true)
            {
                TaskCompletionSource<Shape?>? own = null;
                Task<Shape?>? known;
                lock (Gate)
                {
                    if (!Shapes.TryGetValue(key, out known))
                    {
                        if (Shapes.Count >= Kept)
                            foreach (string done in Shapes.Where(s => s.Value.IsCompleted).Select(s => s.Key).ToArray()) Shapes.Remove(done);
                        own = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        Shapes[key] = own.Task;
                    }
                }
                if (own is null)
                {
                    known!.Wait(cancellation);
                    if (known.Result is { } shape) return shape;
                    continue;
                }
                Shape? made = null;
                try { return made = new Shape(source, cancellation); }
                finally
                {
                    // A shape that was not finished is not kept: its reader gets the reason, and the next one tries again.
                    if (made is null) lock (Gate) Shapes.Remove(key);
                    own.SetResult(made);
                }
            }
        }

        internal Shape(byte[] source, CancellationToken cancellation)
        {
            Source = source;
            var parsed = FoilSource.Parse(source);
            if (!parsed.IsParsed || parsed.SurfaceHash is null) throw new ContractError("STU-LOCAL-INPUT", "The accepted foil does not parse.");
            SurfaceHash = parsed.SurfaceHash;
            Sections = Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, cancellation);
            AreaM2 = method.Reference(source).SRef;
            var water = DisciplinePresets.DefaultSaltWater15C;   // coefficients only: neither the lift nor the envelope depends on it
            var at = Op(ReferenceKn, 0, null);
            blendStart = Planform.TipBlends(source).Select(blend => (double?)blend.StartEta).Min();
            var strips = method.Couple(Sections, method.Solve(Sections, at, water, cancellation), at, water, cancellation);
            WidestChordM = strips.Max(s => s.Chord);
            NarrowestChordM = strips.Min(s => s.Chord);
            zeroLift = WingSourceEvaluator.ZeroLiftOf(source, strips, cancellation);
            LeastCl = Cl(StudioSolvePlan.MinHoldAlphaDeg, cancellation);
            BracketCl = Cl(StudioSolvePlan.MaxHoldAlphaDeg, cancellation);
            double most = StudioSolvePlan.MaxHoldAlphaDeg;
            if (!Inside(most, cancellation))
            {
                double good = 0, bad = most;
                for (int i = 0; i < 12; i++)
                {
                    double middle = (good + bad) / 2;
                    if (Inside(middle, cancellation)) good = middle; else bad = middle;
                }
                most = good;
            }
            // The search starts from an angle inside. Where 0 degrees is not, no lift is inside, and the wing has no lowest speed.
            MostCl = most == StudioSolvePlan.MaxHoldAlphaDeg ? BracketCl : Inside(most, cancellation) ? Cl(most, cancellation) : 0;
        }

        public byte[] Source { get; }
        public string SurfaceHash { get; }
        public IReadOnlyList<SectionSample> Sections { get; }
        public double AreaM2 { get; }
        public double WidestChordM { get; }
        public double NarrowestChordM { get; }
        /// <summary>The lift coefficient at the lower end of the bracket, at its upper end, and at the largest angle inside the method.</summary>
        public double LeastCl { get; }
        public double BracketCl { get; }
        public double MostCl { get; }

        public double Cl(double alphaDeg, CancellationToken cancellation) => lifts.TryGetValue(alphaDeg, out double known) ? known : lifts[alphaDeg] = LiftAt(alphaDeg, cancellation);

        public bool Inside(double alphaDeg, CancellationToken cancellation) => Reading(alphaDeg, cancellation).InsideButTip;

        /// <summary>The strips against the limits. Tip strips past the sweep limit alone are not judged, here as on the card of the wing (Ruling 435 D2).</summary>
        public WingEnvelopeReading Reading(double alphaDeg, CancellationToken cancellation) => readings.TryGetValue(alphaDeg, out var known) ? known : readings[alphaDeg] = ReadingAt(alphaDeg, cancellation);

        private double LiftAt(double alphaDeg, CancellationToken cancellation)
        {
            var forces = method.Solve(Sections, Op(ReferenceKn, alphaDeg, null), DisciplinePresets.DefaultSaltWater15C, cancellation).Forces;
            return forces.Sum(f => Loads.Lift(f.Fx, f.Fz, alphaDeg)) / (Pressure(ReferenceKn, DisciplinePresets.DefaultSaltWater15C) * AreaM2);
        }

        private WingEnvelopeReading ReadingAt(double alphaDeg, CancellationToken cancellation)
        {
            var water = DisciplinePresets.DefaultSaltWater15C;
            var at = Op(ReferenceKn, alphaDeg, null);
            var solved = method.Solve(Sections, at, water, cancellation);
            var strips = ProductWingMethod.MarkBlendProvisional(method.Couple(Sections, solved, at, water, cancellation), blendStart);
            return WingSourceEvaluator.EnvelopeOf(solved, strips, zeroLift);
        }
    }

    internal static OperatingPoint Op(double knots, double alphaDeg, double? loadN) => new(knots * Knot, DisciplinePresets.StandardAtmospherePa, null, DisciplinePresets.RootLeadingEdgeDatum, alphaDeg, loadN);

    internal static double Pressure(double knots, WaterRecord water) => 0.5 * water.Rho * knots * Knot * knots * Knot;

    /// <summary>The speeds that the limits of the method leave, before any is confirmed. Low above high means none.</summary>
    internal static (double LowKn, double HighKn) Limits(Shape shape, StudioLocalLoad? load, WaterRecord water)
    {
        double low = NeuralFoilPolarSource.ReynoldsMin * water.Nu / shape.NarrowestChordM / Knot;
        double high = NeuralFoilPolarSource.ReynoldsMax * water.Nu / shape.WidestChordM / Knot;
        if (load is null) return (low, high);
        if (shape.LeastCl > 0) high = Math.Min(high, Math.Sqrt(load.Newtons / (0.5 * water.Rho * shape.AreaM2 * shape.LeastCl)) / Knot);
        return (Math.Max(low, LowestLift(shape, load, water)), high);
    }

    /// <summary>The one lowest speed (<see cref="WingLowestSpeed"/>) as a limit: 0 without a load, and beyond every speed when the wing has none.</summary>
    internal static double LowestLift(Shape shape, StudioLocalLoad? load, WaterRecord water) =>
        load is null ? 0 : WingLowestSpeed.Knots(load.Newtons, water.Rho, shape.AreaM2, shape.MostCl) ?? double.PositiveInfinity;

    /// <summary>The water of the brief: kind, temperature and density from one row of the table.</summary>
    public static WaterRecord WaterOf(FoilReq2Document? brief)
    {
        double celsius = brief?.Water.Temp is { } temp && temp.TryToCelsius(out double read) ? Math.Clamp(read, 0, 50) : OperatingPoints.DefaultTemperatureC;
        return WaterTable.At(celsius, string.Equals(brief?.Water.Kind, "fresh", StringComparison.OrdinalIgnoreCase) ? 0 : OperatingPoints.SaltSalinityGPerKg);
    }

    /// <summary>The depth of the compiled wing brief, which its cards show too; else the depth of the document; else the preset's, with its name.</summary>
    public static (double Meters, string? PresetOf) DepthOf(StudioVerdictRequest request) => request.Depth
        ?? (request.Brief?.Water is { IsDepthUnset: false, DepthRef: { } depth } && depth.TryToMeters(out double metres) && metres > 0 ? (metres, null) : (PresetOf(request).DefaultHRefMeters, PresetOf(request).Id));

    private static DisciplinePreset PresetOf(StudioVerdictRequest request)
    {
        if (request.SeedPresetId is { } seeded && DisciplinePresets.TryGet(seeded) is { } preset) return preset;
        try { return DisciplinePresets.ResolvePurpose(request.Brief?.Brief.Discipline ?? "wingfoil-race").Preset; }
        catch (ContractError) { return DisciplinePresets.TryGet("wingfoil-race")!; }
    }

    /// <summary>One speed that may carry the verdict. <paramref name="Within"/> lets it move to the nearest whole knot inside with an answer.</summary>
    private sealed record Candidate(double SpeedKn, StudioSpeedSource Source, WingSpeedRange? Within, StudioSpeedSource Moved);

    private static IReadOnlyList<Candidate> CandidatesOf(StudioStatedSpeeds stated, double bandMiddle)
    {
        double target = stated.Cruise is { } named ? (named.LowKn + named.HighKn) / 2 : bandMiddle;
        var list = new List<Candidate>();
        if (stated.Cruise is { } cruise)
            list.Add(cruise.LowKn == cruise.HighKn ? new(cruise.LowKn, StudioSpeedSource.Stated, null, StudioSpeedSource.Stated)
                : new(target, StudioSpeedSource.CruiseMiddle, cruise, StudioSpeedSource.CruiseNearest));
        if (stated.Range is { } range)
            list.Add(new(Math.Clamp(target, range.LowKn, range.HighKn), target >= range.LowKn && target <= range.HighKn ? StudioSpeedSource.RangeMiddle : StudioSpeedSource.RangeEnd, range,
                stated.Cruise is null ? StudioSpeedSource.RangeNearest : StudioSpeedSource.CruiseNearest));
        list.AddRange(stated.SpeedsKn.Where(v => stated.Range is not { } r || v < r.LowKn || v > r.HighKn).Distinct()
            .OrderBy(v => Math.Abs(v - target)).ThenBy(v => v).Select(v => new Candidate(v, StudioSpeedSource.Stated, null, StudioSpeedSource.Stated)));
        if (list.Count == 0) list.Add(new(target, StudioSpeedSource.BandMiddle, null, StudioSpeedSource.BandMiddle));
        return list;
    }

    /// <summary>The whole knot nearest to <paramref name="wanted"/> in a range and inside the limits, or the nearer end when no whole knot lies there.</summary>
    internal static double? NearestInside(double wanted, WingSpeedRange range, (double LowKn, double HighKn) limits)
    {
        double low = Math.Max(range.LowKn, Up(limits.LowKn)), high = Math.Min(range.HighKn, Down(limits.HighKn));
        if (low > high) return null;
        double first = Math.Ceiling(low - 1e-9), last = Math.Floor(high + 1e-9);
        return first > last ? (Math.Abs(low - wanted) <= Math.Abs(high - wanted) ? low : high) : Math.Clamp(Math.Round(wanted, MidpointRounding.ToZero), first, last);
    }

    internal static double Up(double knots) => Math.Ceiling(knots * 10 - 1e-9) / 10;
    internal static double Down(double knots) => Math.Floor(knots * 10 + 1e-9) / 10;

    /// <summary>
    /// The local verdict. <paramref name="anotherSpeed"/> is called when a second speed is tried. The result holds the estimate at the
    /// point; where the point has no answer, it holds no drag, no lift-to-drag ratio and no critical speed.
    /// </summary>
    public static StudioLocalEvaluation Work(StudioVerdictRequest request, Action? anotherSpeed = null, CancellationToken cancellation = default)
        => Work(request, Shape.Of(request.FoilDslBytes, cancellation), anotherSpeed, cancellation);

    internal static StudioLocalEvaluation Work(StudioVerdictRequest request, Shape shape, Action? anotherSpeed, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(request);
        var preset = PresetOf(request);
        var water = WaterOf(request.Brief);
        var load = request.Load ?? StudioLocalLoad.Of(request.Brief);
        var limits = Limits(shape, load, water);
        var candidates = CandidatesOf(request.Stated, (preset.CruiseMinKnots + preset.CruiseMaxKnots) / 2);

        StudioLocalEvaluation? answer = null;
        StudioPointTry? chosen = null;
        var source = candidates[0].Source;
        double speed = candidates[0].SpeedKn;
        int tries = 0;
        foreach (var candidate in candidates)
        {
            foreach (var (knots, origin) in new[] { (candidate.SpeedKn, candidate.Source), (candidate.Within is { } within ? NearestInside(candidate.SpeedKn, within, limits) : null, candidate.Moved) })
            {
                if (knots is not { } v || v < limits.LowKn || v > limits.HighKn || tries == MostTries) continue;
                if (tries++ > 0) anotherSpeed?.Invoke();
                var tried = Trim(shape, v, load, water, cancellation);
                if (tried.Answer != StudioPointAnswer.Assessed) continue;
                var estimate = Estimate(request, shape, tried, load, water, cancellation);
                if (estimate.GlideLd is null) continue;
                (answer, chosen, source, speed) = (estimate, tried, origin, v);
                break;
            }
            if (answer is not null) break;
        }

        var first = candidates[0];
        StudioPointTry? passedOver = null;
        (double, double)? span = null;
        if (answer is null || chosen is null)
        {
            chosen = Trim(shape, first.SpeedKn, load, water, cancellation);
            answer = Estimate(request, shape, chosen, load, water, cancellation);
            if (chosen.Answer == StudioPointAnswer.Assessed && answer.GlideLd is null) chosen = chosen with { Answer = StudioPointAnswer.NoDrag };
            (source, speed) = (first.Source, first.SpeedKn);
            span = ConfirmedSpan(request, shape, load, water, limits, cancellation);
        }
        else if (first.Source == StudioSpeedSource.Stated && speed != first.SpeedKn)
        {
            passedOver = Trim(shape, first.SpeedKn, load, water, cancellation);
            if (passedOver.Answer == StudioPointAnswer.Assessed) passedOver = passedOver with { Answer = StudioPointAnswer.NoDrag };
        }
        if (chosen.Answer != StudioPointAnswer.Assessed)
            answer = answer with { TotalCd = null, GlideLd = null, TotalDragNewtons = null, VCritKnots = null };
        var point = new StudioVerdictPoint(speed, source, chosen, load, water)
        {
            Discipline = preset.Name, BandMinKn = preset.CruiseMinKnots, BandMaxKn = preset.CruiseMaxKnots,
            Stated = request.Stated, PassedOver = passedOver, Span = span
        };
        answer = answer with { Point = point, TakeoffKnots = load is null ? null : WingLowestSpeed.Knots(load.Newtons, water.Rho, shape.AreaM2, shape.MostCl) };
        return chosen.Answer == StudioPointAnswer.Assessed ? answer : answer with { DragNotAssessed = StudioVerdictWords.NotAssessed(answer) };
    }

    /// <summary>The angle that carries the load at one speed, by the product's own search, and whether the wing stays inside the method there.</summary>
    internal static StudioPointTry Trim(Shape shape, double knots, StudioLocalLoad? load, WaterRecord water, CancellationToken cancellation)
    {
        if (load is null) return new(knots, StudioPointAnswer.Assessed, FixedAlphaDeg);
        double pressureArea = Pressure(knots, water) * shape.AreaM2;
        double needed = load.Newtons / pressureArea;
        var found = OperatingSearch.FindAlpha(alpha => new StripValue(shape.Cl(alpha, cancellation), null), needed,
            StudioSolvePlan.MinHoldAlphaDeg, StudioSolvePlan.MaxHoldAlphaDeg, "deep water, uncorrected", cancellation);
        if (found.Value is not { } angle)
            return needed > shape.BracketCl ? new(knots, StudioPointAnswer.NoAngle, null, shape.BracketCl * pressureArea)
                : new(knots, StudioPointAnswer.NoAngle, null, shape.LeastCl * pressureArea, StudioSolvePlan.MinHoldAlphaDeg);
        var reading = shape.Reading(angle, cancellation);
        return new(knots, reading.InsideButTip ? StudioPointAnswer.Assessed : StudioPointAnswer.OutsideMethod, angle) { TipsNotJudged = reading is { InsideButTip: true, TipSwept: > 0 } ? (reading.UnjudgedArea, reading.UnjudgedLift) : null };
    }

    internal static StudioLocalEvaluation Estimate(StudioVerdictRequest request, Shape shape, StudioPointTry at, StudioLocalLoad? load, WaterRecord water, CancellationToken cancellation) =>
        StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(shape.Source, request.AcceptedId, at.SpeedKn * Knot, at.AlphaDeg ?? at.LimitAlphaDeg, water.Rho)
        {
            FoilReq = request.Brief, WaterTempC = water.TemperatureC, DepthRefMeters = DepthOf(request).Meters, TotalLoadNewtons = request.Load?.Newtons
        }, cancellation);

    /// <summary>
    /// The span with an answer, or null. Each end is confirmed by one trim and one estimate at its own angle. The trim stops within 1 %
    /// of the load and can land just past a limit, so the low end may move up by 0.1 kn, once.
    /// </summary>
    private static (double LowKn, double HighKn)? ConfirmedSpan(StudioVerdictRequest request, Shape shape, StudioLocalLoad? load, WaterRecord water, (double LowKn, double HighKn) limits, CancellationToken cancellation)
    {
        if (!double.IsFinite(limits.LowKn) || !double.IsFinite(limits.HighKn)) return null;
        double low = Up(limits.LowKn), high = Down(limits.HighKn);
        bool Answers(double knots)
        {
            var at = Trim(shape, knots, load, water, cancellation);
            return at.Answer == StudioPointAnswer.Assessed && Estimate(request, shape, at, load, water, cancellation).GlideLd is not null;
        }
        if (low > high || !Answers(high)) return null;
        if (Answers(low)) return (low, high);
        low = Math.Round(low + 0.1, 1);
        return low <= high && Answers(low) ? (low, high) : null;
    }
}
