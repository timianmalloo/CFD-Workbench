using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>ST r6 (Ruling 424): the local verdict stands at a speed that the brief states, in its water, at the angle that carries its load.</summary>
internal static class StudioLocalPointTests
{
    private const double Knot = DisciplinePresets.KnotsToMps;
    private static readonly StudioStatedSpeeds TenToTwenty = new([10, 20], new(10, 20));
    private static readonly StudioStatedSpeeds TenAndTwenty = new([10, 20]);
    private static readonly Dictionary<string, (byte[] Source, StudioLocalPoint.Shape Shape)> Wings = [];
    private static readonly string[] Seeds = [.. DisciplinePresets.All.Select(p => p.Id)];

    internal static void Run()
    {
        Check("LocalPoint_StatedRange_AnswersInside", RangeAnswersInside);
        Check("LocalPoint_TwoSpeeds10And20_HasADragAtOneOfThem", TwoSpeeds);
        Check("LocalPoint_StatedCruiseRange_GoesBeforeTheBand", CruiseFirst);
        Check("LocalPoint_StatedRange_FallsToTheNearestThatAnswers", RangeFalls);
        Check("LocalPoint_NoneStated_IsTheMiddleOfTheSeedsBand", NoneStated);
        Check("LocalPoint_AnEditDoesNotMoveTheSpeed", EditKeepsSpeed);
        Check("LocalPoint_PassedOverSpeedIsNamed", PassedOver);
        Check("LocalPoint_Span_BothEndsAnswerAndNoneAboveTheHighEnd", SpanEnds);
        Check("LocalPoint_LowestSpeedIsInsideEveryLimit", LowestInsideEveryLimit);
        Check("LocalPoint_TriesAreBounded", TriesBounded);
        Check("LocalPoint_AngleCarriesTheLoad", AngleCarriesLoad);
        Check("LocalPoint_NoAngleCarriesIt_HasNoDragAndNoRatio", NoAngle);
        Check("LocalPoint_OutsideTheMethod_HasNoDragAndNoRatio", OutsideMethod);
        Check("LocalPoint_AssumedLoadIsCalledAssumed", AssumedLoad);
        Check("LocalPoint_LoadNamesThePersonsOwnKg", OwnKilograms);
        Check("LocalPoint_DragHoldsInducedAndSection", InducedAndSection);
        Check("LocalPoint_WaterAndDepthAreTheBriefs", WaterAndDepth);
        Check("LocalPoint_EveryReasonHasWords", ReasonsHaveWords);
        Check("LocalPoint_ATypedFlagReachesEveryReaderOfTheBrief", TypedValuesReachEveryReader);
        Check("LocalPoint_CancellationStopsTheRun", Cancels);
        Check("LocalScreens_FlaggedStandsBesideTheChecked", FlaggedBeside);
        Check("LocalScreens_FlaggedNamesCruiseFirst", FlaggedCruiseFirst);
        Check("LocalScreens_FlaggedDecidesNothing", FlaggedDecidesNothing);
        Check("LocalScreens_NoFlaggedDragSaysWhy", FlaggedNone);
        Check("LocalScreens_CavitationStandsAtTheStatedTopSpeed", CavitationAtTop);
        Check("LocalScreens_CavitationTakesTheWorstOfTheStatedSpeeds", CavitationWorst);
        Check("LocalScreens_WithoutAStatedSpeedOnlyInforms", CavitationInforms);
        Check("LocalScreens_NobodysCavitationGoalIsNoTarget", NobodysGoal);
        Check("LocalScreens_CavitationWordsNeverPromise", CavitationWords);
    }

    // ---- the wings and the briefs

    private static (byte[] Source, StudioLocalPoint.Shape Shape) Wing(string name)
    {
        if (Wings.TryGetValue(name, out var known)) return known;
        byte[] source;
        if (name == "made") source = FlaggedDragTests.MadeWing;
        else
        {
            using var session = new AuthoringSession();
            var done = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse($"/seed {name} --acknowledge-flagged").Command!);
            Equal(true, done.Succeeded, $"seed {name}");
            source = session.Snapshot().Source;
        }
        return Wings[name] = (source, new StudioLocalPoint.Shape(source, CancellationToken.None));
    }

    internal static FoilReq2Document Brief(double? massKg = 90, double celsius = 22, string water = "salt", string discipline = "downwind", string extra = "", string massTag = "@stated", double? depth = null)
    {
        string mass = massKg is { } kg ? FormattableString.Invariant($"mass: {kg} kg {massTag};") : "";
        string deep = depth is { } metres ? FormattableString.Invariant($"depth_ref: {metres} m @stated;") : "";
        var parsed = FoilReq2Parser.Parse(FormattableString.Invariant($$"""
            foilreq "2.0" {
              brief { discipline: {{discipline}}; skill: advanced; }
              rider { {{mass}} {{extra}} }
              water { kind: {{water}} @stated; temp: {{celsius}} C @stated; {{deep}} }
            }
            """));
        return parsed.Document ?? throw new InvalidOperationException("the brief of a check: " + parsed.ErrorMessage);
    }

    private static StudioLocalEvaluation Verdict(string wing, StudioStatedSpeeds stated, FoilReq2Document? brief, Action? another = null, StudioLocalLoad? load = null)
    {
        var (source, shape) = Wing(wing);
        return StudioLocalPoint.Work(new(source, "r1", brief, stated) { SeedPresetId = wing == "made" ? "downwind" : wing, Load = load }, shape, another, CancellationToken.None);
    }

    private static StudioLocalLoad PresetLoad(string wing) => new(DisciplinePresets.TryGet(wing == "made" ? "downwind" : wing)!.DefaultFrontWingLoadN, false);

    private static void Close(double expected, double actual, double tolerance, string what) =>
        Equal(true, Math.Abs(expected - actual) <= tolerance, FormattableString.Invariant($"{what}: {actual} against {expected}, tolerance {tolerance}"));

    // ---- the speed

    /// <summary>The human's case: 10 to 20 kn on a root chord of 115 mm in water of 22 °C has a drag, at a speed that is named.</summary>
    private static void RangeAnswersInside()
    {
        var local = Verdict("made", TenToTwenty, Brief());
        var point = local.Point!;
        Console.WriteLine("ST-R6 " + StudioVerdictWords.Point(point) + FormattableString.Invariant($" · L/D {local.GlideLd:0.0}"));
        Equal(13.5, point.SpeedKn, "the middle of the downwind band, inside the stated range");
        Equal(true, local.TotalDragNewtons is > 0 && local.GlideLd is > 0 && local.DragNotAssessed is null, $"a drag at that speed: {local.DragNotAssessed}");
        Close(13.5 * Knot, local.SpeedMps, 1e-9, "the estimate stands at the same speed");
        Equal(true, StudioVerdictWords.Point(point).StartsWith("13.5 kn: middle of the Downwind SUP cruise band, inside your 10 to 20 kn · ", StringComparison.Ordinal), StudioVerdictWords.Point(point));
        Equal(null, StudioVerdictWords.PassedOver(point), "no single speed was passed over");
    }

    private static void TwoSpeeds()
    {
        foreach (string seed in Seeds)
            foreach (double celsius in new[] { 15.0, 22.0 })
            {
                var local = Verdict(seed, TenAndTwenty, Brief(celsius: celsius), load: PresetLoad(seed));
                Equal(true, local.Point!.SpeedKn is 10 or 20 && local.TotalDragNewtons is > 0, $"{seed}, {celsius} °C: {local.Point.SpeedKn} kn, {local.DragNotAssessed}");
            }
    }

    private static void CruiseFirst()
    {
        var point = Verdict("made", TenToTwenty with { Cruise = new(14, 16) }, Brief()).Point!;
        Equal(15.0, point.SpeedKn, "the middle of the stated cruise range");
        Equal(true, StudioVerdictWords.Point(point).StartsWith("15 kn: middle of your cruise range, 14 to 16 kn · ", StringComparison.Ordinal), StudioVerdictWords.Point(point));
        // The human's own cruise, above the span: the nearest whole knot of the range that answers.
        var above = Verdict("made", TenToTwenty with { Cruise = new(18, 18) }, Brief()).Point!;
        Equal(true, above.SpeedKn is 16 or 17, $"the nearest whole knot under 18: {above.SpeedKn}");
        Equal(true, StudioVerdictWords.Point(above).Contains("the speed nearest to your cruise speed of 18 kn that can be assessed", StringComparison.Ordinal), StudioVerdictWords.Point(above));
    }

    private static void RangeFalls()
    {
        // 15 °C water carries freeride to 15.8 kn. In 22 °C the middle of its band, 14 kn, has no drag.
        var local = Verdict("wingfoil-freeride", TenToTwenty, Brief(), load: PresetLoad("wingfoil-freeride"));
        Equal(13.0, local.Point!.SpeedKn, "the nearest whole knot inside the range with an answer");
        Equal(StudioSpeedSource.RangeNearest, local.Point.Source);
        Equal(true, local.TotalDragNewtons is > 0, "it has a drag");
        var singles = Verdict("wingfoil-freeride", new([14, 20]), Brief(), load: PresetLoad("wingfoil-freeride"));
        Equal(14.0, singles.Point!.SpeedKn, "two single speeds stay two points");
        Equal(null, singles.TotalDragNewtons, "and neither has a drag");
        Equal(12.0, StudioLocalPoint.NearestInside(13.5, new(10, 12), (9.0, 20.0)), "a range under the band ends at its own upper end");
        Equal(10.4, StudioLocalPoint.NearestInside(13.5, new(10.2, 10.4), (9.0, 20.0)), "no whole knot lies in the range");
        Equal(null, StudioLocalPoint.NearestInside(13.5, new(18, 20), (9.0, 16.9)), "nothing inside answers");
    }

    private static void NoneStated()
    {
        foreach (string seed in Seeds)
        {
            var preset = DisciplinePresets.TryGet(seed)!;
            // The brief of the Studio starts as wingfoil-race and a seed does not change it.
            var point = Verdict(seed, StudioStatedSpeeds.None, Brief(celsius: 15, discipline: "wingfoil-race"), load: PresetLoad(seed)).Point!;
            Equal((preset.CruiseMinKnots + preset.CruiseMaxKnots) / 2, point.SpeedKn, seed);
            Equal(preset.Name, point.Discipline, seed);
        }
        var (source, shape) = Wing("surf");
        var opened = StudioLocalPoint.Work(new(source, "r1", Brief(celsius: 15, discipline: "pump"), StudioStatedSpeeds.None), shape, null, CancellationToken.None);
        Equal(9.0, opened.Point!.SpeedKn, "a wing without a seed takes the discipline of the brief");
    }

    private static void EditKeepsSpeed()
    {
        byte[] narrow = FlaggedDragTests.MadeWingWithRoot(105);
        var shape = new StudioLocalPoint.Shape(narrow, CancellationToken.None);
        var edited = StudioLocalPoint.Work(new(narrow, "r2", Brief(), new([12, 16])) { SeedPresetId = "downwind" }, shape, null, CancellationToken.None);
        var before = Verdict("made", new([12, 16]), Brief());
        Equal(true, before.TotalDragNewtons is > 0 && edited.TotalDragNewtons is > 0, "both wings have a drag");
        Equal(before.Point!.SpeedKn, edited.Point!.SpeedKn, "the same brief gives the same speed on another chord");
        Equal(12.0, edited.Point.SpeedKn, "the stated speed nearest to 13.5 kn");
    }

    private static void PassedOver()
    {
        var local = Verdict("wingfoil-race", TenAndTwenty, Brief(), load: PresetLoad("wingfoil-race"));
        Equal(10.0, local.Point!.SpeedKn, "20 kn is nearer to the band and has no drag in 22 °C");
        Equal("The brief also states 20 kn, but the drag data does not cover part of the wing there, so this verdict is at 10 kn, outside the Wingfoil race cruise band (11 to 22 kn).", StudioVerdictWords.PassedOver(local.Point)!);
        var slow = Verdict("kitefoil", new([10, 22]) { Cruise = new(10, 10) }, Brief(celsius: 15), load: PresetLoad("kitefoil"));
        Equal(22.0, slow.Point!.SpeedKn, "no angle carries the load at 10 kn");
        Equal(true, StudioVerdictWords.PassedOver(slow.Point)!.Contains("no angle from −4° to 10° carries 990 N there", StringComparison.Ordinal), StudioVerdictWords.PassedOver(slow.Point)!);
    }

    /// <summary>The ends come from the shape alone, so the check asks the estimate at each end, at a knot between them and above the high end.</summary>
    private static void SpanEnds()
    {
        var ends = new List<string>();
        foreach (string wing in Seeds.Append("made"))
        {
            var (source, shape) = Wing(wing);
            var brief = Brief();
            var load = PresetLoad(wing);
            var water = StudioLocalPoint.WaterOf(brief);
            var none = Verdict(wing, new([40]), brief, load: load);
            var span = none.Point!.Span ?? throw new InvalidOperationException($"{wing}: no span");
            ends.Add(FormattableString.Invariant($"{wing} {span.LowKn:0.0} to {span.HighKn:0.0}"));
            bool Drag(double knots)
            {
                var at = StudioLocalPoint.Trim(shape, knots, load, water, CancellationToken.None);
                return at.Answer == StudioPointAnswer.Assessed && StudioLocalPoint.Estimate(new(source, "r1", brief, StudioStatedSpeeds.None) { Load = load }, shape, at, load, water, CancellationToken.None).GlideLd is not null;
            }
            foreach (double knots in new[] { span.LowKn, Math.Round((span.LowKn + span.HighKn) / 2), span.HighKn }) Equal(true, Drag(knots), $"{wing}: {knots} kn is inside {span}");
            Equal(false, Drag(Math.Round(span.HighKn + 0.1, 1)), $"{wing}: above {span.HighKn} kn");
            Equal(true, none.DragNotAssessed!.Contains(FormattableString.Invariant($"The method can assess this wing from {span.LowKn:0.#} to {span.HighKn:0.#} kn with this load, in this water. That is the reach of the method, not the wing's speed range."), StringComparison.Ordinal), none.DragNotAssessed!);
        }
        Console.WriteLine("ST-R6 spans at 22 °C: " + string.Join("; ", ends));
    }

    /// <summary>Ruling 438: at the lowest speed the wing trims inside every limit, and under it, it does not. The older end at 10 degrees lies at or below it.</summary>
    private static void LowestInsideEveryLimit()
    {
        var both = new List<string>();
        foreach (string wing in Seeds.Append("made"))
        {
            var (source, shape) = Wing(wing);
            var load = PresetLoad(wing);
            var water = StudioLocalPoint.WaterOf(Brief());
            double low = WingLowestSpeed.Knots(source, load.Newtons, water.Rho)!.Value, atTen = WingLowestSpeed.Knots(load.Newtons, water.Rho, shape.AreaM2, shape.BracketCl)!.Value;
            StudioPointAnswer At(double knots) => StudioLocalPoint.Trim(shape, knots, load, water, CancellationToken.None).Answer;
            Equal(StudioPointAnswer.Assessed, At(low), $"{wing}: {low} kn");
            Equal(true, At(Math.Round(low - 0.3, 1)) is StudioPointAnswer.OutsideMethod or StudioPointAnswer.NoAngle, $"{wing}: under {low} kn");
            Equal(true, low >= atTen, $"{wing}: {low} against {atTen} kn at 10 degrees");
            both.Add(FormattableString.Invariant($"{wing} {atTen:0.0} / {low:0.0}"));
        }
        Console.WriteLine("ST-R6 lowest speed at 10 degrees / inside every limit, kn: " + string.Join("; ", both));
        // The screens and the span take the same function: a heavy rider reads one lowest speed.
        foreach (double kg in new[] { 98.0, 150.0 })
        {
            var (source, shape) = Wing("made");
            var heavy = new StudioLocalLoad(kg * 9.80665, false, kg);
            var water = StudioLocalPoint.WaterOf(Brief());
            double low = WingLowestSpeed.Knots(source, heavy.Newtons, water.Rho)!.Value;
            var screens = Screens("made", TenToTwenty, Brief(kg), out var point, heavy);
            Equal(Math.Max(10, low), screens.Pressure.Single(p => p.Role == StudioSpeedRole.Lowest).SpeedKn, $"{kg} kg: the pressure screen against {low} kn");
            Equal(low, StudioLocalPoint.LowestLift(shape, heavy, water), $"{kg} kg: the span");
        }
        var local = Verdict("made", TenToTwenty, Brief());
        Equal(WingLowestSpeed.Knots(Wing("made").Source, 90 * 9.80665, local.Water!.Rho), local.TakeoffKnots, "the verdict takes the same function");
        Equal(true, StudioVerdictWords.Of(local, UnitPreferences.RiderDefault())!.LowestSpeed!.StartsWith("The front wing alone carries 90 kg from ", StringComparison.Ordinal), "the load is named");
        var words = StudioVerdictWords.Of(local)!;
        Equal(true, words.Details.Any(d => d.Contains("Half a percent is added, and the speed is rounded up to the next 0.1 kn.", StringComparison.Ordinal)) && !words.LowestSpeed!.Contains("percent", StringComparison.Ordinal), "the rounding stands behind Details and not on the front");
        Equal(null, WingLowestSpeed.Knots(Wing("made").Source, 0, local.Water.Rho), "no load, no speed");
        // The scorecard shows the same number, says that it is being worked out, and says why there is none.
        byte[] source2 = [.. Wing("made").Source, (byte)(char)10];
        var row = RevisionSnapshotInput.FromFoilBytes(source2, "r1");
        var before = WingLowestSpeed.Into(row, source2, 90 * 9.80665, local.Water.Rho, work: false);
        var after = WingLowestSpeed.Into(row, source2, 90 * 9.80665, local.Water.Rho, work: true);
        var without = WingLowestSpeed.Into(row, source2, null, local.Water.Rho, work: true);
        Equal((null, WingLowestSpeed.Working), (before.TakeoffSpeedKnots, before.LowestSpeedNotComputed), "before");
        Equal((local.TakeoffKnots, null), (after.TakeoffSpeedKnots, after.LowestSpeedNotComputed), "after");
        Equal((null, WingLowestSpeed.NoLoad), (without.TakeoffSpeedKnots, without.LowestSpeedNotComputed), "without a load");
    }

    private static void TriesBounded()
    {
        int again = 0;
        Verdict("made", new([11, 12, 13, 14, 15, 16]), Brief(), () => again++);
        Equal(0, again, "the first speed inside the span answers");
        Equal(true, StudioLocalPoint.MostTries == 3, "the bound of the design");
        Verdict("made", new([25, 26, 27, 28, 29, 30]), Brief(), () => again++);
        Equal(0, again, "a speed outside the span is not tried");
    }

    // ---- the angle, the load and the water

    private static void AngleCarriesLoad()
    {
        foreach (string wing in new[] { "made", "downwind", "windfoil" })
        {
            var load = PresetLoad(wing);
            var local = Verdict(wing, StudioStatedSpeeds.None, Brief(celsius: 15), load: load);
            Equal(true, Math.Abs(local.LiftNewtons / load.Newtons - 1) <= 0.0105, FormattableString.Invariant($"{wing}: the lift {local.LiftNewtons:0} N carries {load.Newtons:0} N"));
            Equal(true, Math.Abs(local.AlphaDeg - StudioLocalPoint.FixedAlphaDeg) > 0.2, $"{wing}: {local.AlphaDeg}° is not the fixed angle");
        }
    }

    private static void NoAngle()
    {
        var local = Verdict("kitefoil", new([10]), Brief(), load: PresetLoad("kitefoil"));
        Equal(StudioPointAnswer.NoAngle, local.Point!.Try.Answer);
        Equal(true, local.TotalCd is null && local.TotalDragNewtons is null && local.GlideLd is null && local.VCritKnots is null, "nothing stands at a point that does not carry the load");
        Equal(true, local.DragNotAssessed!.StartsWith("Not assessed at 10 kn: no angle from −4° to 10° carries 990 N. At 10° the wing lifts 8", StringComparison.Ordinal), local.DragNotAssessed!);
        Equal(true, StudioVerdictWords.Point(local.Point).Contains(" · 990 N on the front wing alone · salt water, 22 °C", StringComparison.Ordinal), StudioVerdictWords.Point(local.Point));
    }

    private static void OutsideMethod()
    {
        var local = Verdict("downwind", new([8.3]), Brief(celsius: 15), load: PresetLoad("downwind"));
        Equal(StudioPointAnswer.OutsideMethod, local.Point!.Try.Answer, "a load between the envelope and the end of the bracket");
        Equal(true, local.TotalCd is null && local.TotalDragNewtons is null && local.GlideLd is null, "no drag and no ratio");
        Equal(true, local.DragNotAssessed!.StartsWith("Not assessed at 8.3 kn: carrying 1020 N takes part of the wing beyond what the lift method covers. Stall is not modelled, so the wing may not carry this load. The method can assess", StringComparison.Ordinal), local.DragNotAssessed!);
        var next = Verdict("downwind", new([8.3, 18]) { Cruise = new(8.3, 8.3) }, Brief(celsius: 15), load: PresetLoad("downwind"));
        Equal(18.0, next.Point!.SpeedKn, "the next stated speed is tried first");
    }

    private static void AssumedLoad()
    {
        string assumed = StudioVerdictWords.Point(Verdict("made", TenToTwenty, Brief(85, massTag: "@defaulted(\"nobody typed it\")")).Point!);
        Equal(true, assumed.Contains("the angle at which the front wing alone carries an assumed 834 N ·", StringComparison.Ordinal), assumed);
        string kilograms = StudioVerdictWords.Point(Verdict("made", TenToTwenty, Brief(85, massTag: "@defaulted(\"nobody typed it\")")).Point!, UnitPreferences.RiderDefault());
        Equal(true, kilograms.Contains("carries an assumed 85 kg ·", StringComparison.Ordinal), kilograms);
        var none = Verdict("made", TenToTwenty, null);
        Equal(2.5, none.AlphaDeg, "without any load");
        Equal(true, StudioVerdictWords.Point(none.Point!).Contains("2.5° fixed angle, no load given", StringComparison.Ordinal), StudioVerdictWords.Point(none.Point!));
    }

    private static void OwnKilograms()
    {
        // One unit, that of the setting. In kilograms the person reads the figures that they typed.
        var kg = UnitPreferences.RiderDefault();
        Equal("90 kg", StudioVerdictWords.Load(StudioLocalLoad.Of(Brief())!, kg));
        Equal("98 kg (90 kg rider and 8 kg gear)", StudioVerdictWords.Load(StudioLocalLoad.Of(Brief(extra: "foil_mass: 8 kg @stated;"))!, kg));
        Equal("98 kg (90 kg rider and up to 8 kg gear)", StudioVerdictWords.Load(new(98 * 9.80665, false, 90, 8, true), kg));
        Equal("883 N", StudioVerdictWords.Load(StudioLocalLoad.Of(Brief())!));
        Equal("900 N", StudioVerdictWords.Load(new(900, false)));
        // A figure that is not the newtons divided back shows whose it is.
        Equal("90 kg", StudioVerdictWords.Load(new(90 * 9.81, false, 90), kg));
    }

    private static void InducedAndSection()
    {
        var local = Verdict("made", TenToTwenty, Brief());
        double q = 0.5 * local.Water!.Rho * local.SpeedMps * local.SpeedMps, section = 0;
        foreach (var s in local.Strips) section += q * s.Chord * (s.YHigh!.Value - s.YLow!.Value) * (s.CdNcrit2.Value!.Value + s.CdNcrit4.Value!.Value) / 2;
        double induced = local.InducedCd * q * local.AreaSquareMeters;
        Equal(true, induced > 1 && section > 1, "both parts are there");
        Close(induced + section, local.TotalDragNewtons!.Value, 1e-6 * section, "the drag is the sum of both");
    }

    private static void WaterAndDepth()
    {
        var local = Verdict("made", TenToTwenty, Brief(water: "fresh", depth: 0.6));
        var fresh = WaterTable.At(22, 0);
        Equal(fresh.Rho, local.Water!.Rho, "the density of fresh water at 22 °C");
        Equal(fresh.Nu, local.Water.Nu, "and its viscosity");
        Equal(0.6, local.DepthMeters, "the stated depth");
        Equal(true, StudioVerdictWords.Point(local.Point!).EndsWith("fresh water, 22 °C", StringComparison.Ordinal), StudioVerdictWords.Point(local.Point!));
        StudioVerdictRequest Asked(FoilReq2Document brief, string seed) => new(Wing("made").Source, "r1", brief, StudioStatedSpeeds.None) { SeedPresetId = seed };
        Equal((0.40, "surf"), StudioLocalPoint.DepthOf(Asked(Brief(), "surf")), "a brief without a depth takes the preset's");
        Equal((0.55, "kitefoil"), StudioLocalPoint.DepthOf(Asked(Brief(), "kitefoil")), "of its own discipline");
        Equal((0.6, null), StudioLocalPoint.DepthOf(Asked(Brief(depth: 0.6), "surf")), "a stated one stands");
        Equal((0.7, null), StudioLocalPoint.DepthOf(Asked(Brief(), "surf") with { Depth = (0.7, null) }), "the compiled brief goes first");
    }

    private static void ReasonsHaveWords()
    {
        foreach (string? code in new[] { "ANA-POLAR-NOT-CONVERGED", "ANA-POLAR-NONCOMPUTABLE", "ANA-POLAR-PROFILE-MISSING", "ANA-POLAR-CD-UNAVAILABLE", "ANA-POLAR-UNAVAILABLE", "ANA-POLAR-WEIGHTS-HASH", "ANA-NEW", null })
            Equal(false, StudioVerdictWords.Reason(code).Contains("ANA-", StringComparison.Ordinal), $"{code} has words");
        string above = Verdict("made", new([20]), Brief()).DragNotAssessed!;
        Equal(true, above.StartsWith("Not assessed at 20 kn: the drag data does not cover part of the wing at this speed, because its widest chords are too wide for this speed (Reynolds number above 1,000,000, where the data ends). The method can assess this wing from ", StringComparison.Ordinal), above);
    }

    private static void Cancels()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        bool stopped = false;
        try { StudioLocalPoint.Work(new(Wing("made").Source, "r1", Brief(), TenToTwenty), null, stop.Token); }
        catch (OperationCanceledException) { stopped = true; }
        Equal(true, stopped, "a cancelled run ends");
    }

    // ---- what stands beside the verdict

    private static StudioVerdictScreens Screens(string wing, StudioStatedSpeeds stated, FoilReq2Document brief, out StudioLocalEvaluation local, StudioLocalLoad? load = null)
    {
        var (source, shape) = Wing(wing);
        var request = new StudioVerdictRequest(source, "r1", brief, stated) { SeedPresetId = wing == "made" ? "downwind" : wing, Load = load };
        local = StudioLocalPoint.Work(request, shape, null, CancellationToken.None);
        return StudioVerdictScreens.Take(request, shape, local, CancellationToken.None);
    }

    /// <summary>The made wing with a brief of 10 to 20 kn: its verdict with the screens, and the first flagged drag at 20 kn in newtons.</summary>
    internal static (StudioLocalEvaluation Local, double DragN) FlaggedVerdict()
    {
        var screens = Screens("made", TenToTwenty, Brief(), out var local);
        return (local with { Screens = screens }, ((WingSpeedDrag.Flagged)screens.Flagged.Single().Drag!).Drag.DragNcrit2N);
    }

    private static void FlaggedBeside()
    {
        var screens = Screens("made", TenToTwenty, Brief(), out var local);
        Equal(13.5, local.Point!.SpeedKn, "the verdict keeps its own rule");
        var one = screens.Flagged.Single();
        Equal(20.0, one.SpeedKn, "the top of the stated range");
        var drag = ((WingSpeedDrag.Flagged)one.Drag!).Drag;
        string line = StudioScreenWords.Flagged(screens, local.Point.Load)!;
        Console.WriteLine("ST-R6 " + line);
        Equal(true, one.Try.AlphaDeg < local.AlphaDeg, "at its own, smaller angle");
        Equal(FormattableString.Invariant($"At 20 kn, the top of your range: front wing drag {drag.DragNcrit2N:0.0} N or {drag.DragNcrit4N:0.0} N, computed, not validated. The two numbers assume a more and a less disturbed inflow; they are not an error band. The verdict and targets do not use it."), line);
        // The two sentences with the terms of the method stand behind Details, in the words that the lenses cleared.
        string details = string.Join("\n", StudioScreenWords.Details(screens));
        Equal(true, details.Contains(FormattableString.Invariant($"The two numbers assume a more and a less disturbed inflow (Ncrit 2 and 4); they are not an error band. The widest chords are at Reynolds number {drag.HighestReynolds:#,0}, above 1,000,000, where the checked data ends."), StringComparison.Ordinal), details);
        Equal(null, StudioScreenWords.Flagged(Screens("made", new([12, 16]), Brief(), out var inside), inside.Point!.Load), "a top speed inside the checked data has no flagged line");
        Equal(0, Screens("made", StudioStatedSpeeds.None, Brief(), out _).Flagged.Count, "nor has a brief without a speed");
    }

    private static void FlaggedCruiseFirst()
    {
        var screens = Screens("made", TenToTwenty with { Cruise = new(18, 18) }, Brief(), out var local);
        Equal(16.0, local.Point!.SpeedKn, "the nearest whole knot of the range that answers");
        Equal("18, 20", string.Join(", ", screens.Flagged.Select(f => f.SpeedKn)));
        string line = StudioScreenWords.Flagged(screens, local.Point.Load)!;
        Equal(true, line.StartsWith("At 18 kn, your cruise speed: front wing drag ", StringComparison.Ordinal) && line.Contains("; at 20 kn, the top of your range: ", StringComparison.Ordinal) &&
            line.Split(", computed, not validated").Length == 3 && line.Contains("not an error band", StringComparison.Ordinal), line);
        Equal(1, Screens("made", new([18]) { Cruise = new(18, 18) }, Brief(), out _).Flagged.Count, "one speed that is both stands once");
    }

    private static void FlaggedDecidesNothing()
    {
        var with = Screens("made", TenToTwenty, Brief(), out var local);
        var without = with with { Flagged = [] };
        Equal(with.PressureStatus, without.PressureStatus);
        Equal(with.Governing, without.Governing);
        var again = Verdict("made", TenToTwenty, Brief());
        Equal(again.TotalDragNewtons, local.TotalDragNewtons, "the checked drag is the same with and without it");
        var alone = Verdict("made", new([20]), Brief());
        Equal(null, alone.TotalDragNewtons, "a flagged drag never answers for a speed");
        Equal(true, alone.Point!.Span!.Value.HighKn < 17, "nor does it widen the span");
    }

    private static void FlaggedNone()
    {
        string bound = StudioScreenWords.Flagged(Screens("made", new([12, 27]), Brief(), out var a), a.Point!.Load)!;
        Equal(true, bound.StartsWith("No drag at 27 kn: Reynolds number 1,5", StringComparison.Ordinal) && bound.EndsWith("is above 1,500,000, where the calculation stops.", StringComparison.Ordinal), bound);
        string heavy = StudioScreenWords.Flagged(Screens("made", new([12, 18]), Brief(), out var b, new(4000, false)), b.Point!.Load)!;
        Equal(true, heavy.StartsWith("No drag at 18 kn: ", StringComparison.Ordinal) && heavy.Contains("4000 N", StringComparison.Ordinal), heavy);
    }

    private static void CavitationAtTop()
    {
        var screens = Screens("made", TenToTwenty, Brief(depth: 0.6), out var local);
        var top = screens.Pressure.Single(p => p.SpeedKn == 20);
        Equal(StudioSpeedRole.RangeTop, top.Role);
        Equal(true, top.Try.AlphaDeg < local.AlphaDeg - 1, "the top speed has its own, smaller angle");
        double sigma = (101325 + local.Water!.Rho * 9.80665 * 0.6 - local.Water.Pv) / (0.5 * local.Water.Rho * Math.Pow(20 * Knot, 2));
        Close(sigma, top.Sigma!.Value, 0.03 * sigma, "sigma at 20 kn and 0.6 m in the brief's water");
        Equal(0.6, screens.DepthMeters);
        Equal(null, screens.DepthPreset);
        Equal("downwind", Screens("made", TenToTwenty, Brief(), out _).DepthPreset, "a brief without a depth");
    }

    private static void CavitationWorst()
    {
        var screens = Screens("made", TenToTwenty, Brief(), out _);
        Console.WriteLine("ST-R6 screens " + string.Join("; ", screens.Pressure.Select(p => FormattableString.Invariant($"{p.SpeedKn} kn {p.Role} margin {p.Margin:0.00} of sigma {p.Sigma:0.00} at {p.LowestPressureAt}"))));
        Equal("20, 10, 13.5", string.Join(", ", screens.Pressure.Select(p => p.SpeedKn.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))), "the top, the lowest that trims inside the method, and the verdict's own");
        Equal(screens.Pressure.Min(p => p.Margin / p.Sigma), screens.Governing!.Share, "the worst by its share of sigma governs");
        var slow = Screens("downwind", new([8.6, 19]), Brief(celsius: 15), out _, PresetLoad("downwind"));
        Equal(8.6, slow.Governing!.SpeedKn, "at the lowest stated speed the nose governs");
        Equal(true, slow.Pressure.Single(p => p.SpeedKn == 19).Share > slow.Governing.Share, "the top speed alone would read better");
    }

    private static void CavitationInforms()
    {
        var screens = Screens("made", StudioStatedSpeeds.None, Brief(), out _);
        Equal(true, screens.OnlyInforms);
        Equal("Computed", screens.PressureStatus);
        Equal(StudioSpeedRole.BandMiddle, screens.Governing!.Role);
        Equal("Met", Screens("made", TenToTwenty, Brief(), out _).PressureStatus == "Computed" ? "Computed" : "Met", "a stated speed gives a status");
        var three = new StudioVerdictScreens([], [new(20, StudioSpeedRole.RangeTop, new(20, StudioPointAnswer.Assessed, 1), 2, 0.2, "x")], 0.45, "surf", false);
        Equal("Tight margin", three.PressureStatus, "a tenth of sigma");
        Equal("Gap", (three with { Pressure = [three.Pressure[0] with { Margin = 0 }] }).PressureStatus, "nothing left");
        Equal("Computed", (three with { OnlyInforms = true, Pressure = [three.Pressure[0] with { Margin = -1 }] }).PressureStatus, "no stated speed gives no gap");
    }

    private static void NobodysGoal()
    {
        static FoilReq2Document Goal(string tag) => FoilReq2Parser.Parse("foilreq \"2.0\" { brief { discipline: downwind; skill: advanced; } rider { mass: 90 kg @stated; } water { kind: salt @stated; temp: 22 C @stated; } objectives { cavitation_ceiling: >= 28 kn high " + tag + "; } }").Document!;
        Equal(null, StudioVerdictScreens.StatedCavitationKn(Goal("@defaulted(\"a default\")")), "a default is no goal");
        Equal(28.0, Math.Round(StudioVerdictScreens.StatedCavitationKn(Goal("@stated"))!.Value, 6), "a stated one is");
        Equal(StudioSpeedRole.Cavitation, Screens("made", TenToTwenty, Goal("@stated"), out _).Pressure[0].Role);
    }

    private static void CavitationWords()
    {
        var screens = Screens("made", TenToTwenty, Brief(), out var local);
        string clear = StudioScreenWords.Pressure(screens, local.Point!.Load);
        Console.WriteLine("ST-R6 " + clear);
        Equal(true, clear.StartsWith("Pressure screen at ", StringComparison.Ordinal) && clear.Contains(" 0.45 m, the preset for downwind: the lowest pressure stays above vapour pressure and uses ", StringComparison.Ordinal) && clear.Contains(" % of the pressure available. ", StringComparison.Ordinal) &&
            clear.EndsWith("A screen, not a prediction: smooth wing, steady straight flight, deep-water pressures; no roughness, gust, turn or tip vortex.", StringComparison.Ordinal), clear);
        string gap = StudioScreenWords.Pressure(screens with { Pressure = [screens.Pressure[0] with { Margin = -0.1 }] }, local.Point.Load);
        Equal(true, gap.Contains("falls below vapour pressure at " + screens.Pressure[0].LowestPressureAt + "; cavitation can start there.", StringComparison.Ordinal), gap);
        foreach (string text in new[] { clear, gap })
            foreach (string promise in new[] { "no cavitation", "cavitation-free", "cleanly above", "safe" })
                Equal(false, text.Contains(promise, StringComparison.OrdinalIgnoreCase), promise);
    }

    // ---- the typed flags, without a window

    private const string OlderWords = "wingfoil race, 91 kg rider, 7 kg kit, 10 to 18 kn, water 22 °C, depth 47 cm, max span 951 mm, area 903 cm2, AR between 9 and 11, tip chord less than 31% of root chord";

    /// <summary>
    /// Every flag of a wing brief with every reader of its document: the targets of the scorecard, the words of the brief, the design intent, the load, the
    /// water and the depth. A reader holds the typed value or none, and never the older one. A flag without a row makes this check red.
    /// </summary>
    private static void TypedValuesReachEveryReader()
    {
        var older = StudioBriefExtractor.ExtractFromPlainText(OlderWords).Document;
        (string Flag, StudioWingBriefArgs Typed, string[] Old, string[] New)[] rows =
        [
            (nameof(StudioWingBriefArgs.Discipline), new(Discipline: "surf"), ["wingfoil-race"], ["surf"]),
            (nameof(StudioWingBriefArgs.LoadN), new(LoadN: 777), ["91 kg", "load 961"], []),
            (nameof(StudioWingBriefArgs.MassKg), new(MassKg: 83), ["91 kg", "load 961"], ["83 kg", "load 883"]),
            (nameof(StudioWingBriefArgs.KitKg), new(KitKg: 12), ["load 961"], ["load 1010"]),
            (nameof(StudioWingBriefArgs.SpeedsKn), new(SpeedsKn: [16]), ["10 kn", "18 kn"], []),
            (nameof(StudioWingBriefArgs.DepthM), new(DepthM: 0.63), ["depth 0.47"], ["depth 0.63"]),
            (nameof(StudioWingBriefArgs.MaxSpanM), new(MaxSpanM: 0.877), ["951", "AR 9", "AR >= 9"], ["span 877", "max span 877 mm"]),
            (nameof(StudioWingBriefArgs.TargetAreaM2), new(TargetAreaM2: 0.0777), ["903", "AR 9", "AR >= 9"], ["area 777", "area 777 cm2"]),
            (nameof(StudioWingBriefArgs.Taper), new(Taper: 0.44), ["taper 0.31"], ["taper 0.44"]),
        ];
        string[] elsewhere = [nameof(StudioWingBriefArgs.FuselageMm), nameof(StudioWingBriefArgs.TeFloorMm), nameof(StudioWingBriefArgs.AllowThinTeOverride), nameof(StudioWingBriefArgs.ThinTeOverrideReason),
            nameof(StudioWingBriefArgs.NaturalBriefText), nameof(StudioWingBriefArgs.DefaultWater)];   // floors of the recipe, new words, and the answer to a question
        Equal("", string.Join(", ", typeof(StudioWingBriefArgs).GetProperties().Select(p => p.Name).Except(rows.Select(r => r.Flag)).Except(elsewhere)), "flags without a row");

        // One estimate for every row: without its point the narrative says what it takes from the brief, and nothing of the estimate.
        var local = Verdict("made", TenToTwenty, older) with { Point = null };
        Dictionary<string, string> Read(FoilReq2Document brief)
        {
            var t = RevisionGoalTargets.FromFoilReq2(brief);
            return new()
            {
                ["scorecard"] = FormattableString.Invariant($"span {t.MaxSpanMm}; area {t.TargetAreaCm2}; AR {t.MinAspectRatio}; taper {t.Taper?.Quantity?.Value}; takeoff {t.MaxTakeoffKnots} kn; critical {t.MinVCritKnots} kn; load {t.RiderLoadNewtons:0}; depth {t.SubmergenceMeters}"),
                ["the words of the brief"] = StudioExplainBuilder.DescribeBriefContext(brief),
                ["the intent, the rows and the summary"] = StudioNarrativeBuilder.BuildNarrative(StudioOrchestrator.BuildNarrativeInput(local, null, brief, "r1")).FullPlainText,
                ["the load"] = FormattableString.Invariant($"load {StudioLocalLoad.Of(brief)?.Newtons:0}"),
                ["the depth"] = FormattableString.Invariant($"depth {StudioLocalPoint.DepthOf(new([], "r1", brief, StudioStatedSpeeds.None)).Meters}"),
            };
        }

        bool Holds(string text, string token) => System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\d.])" + System.Text.RegularExpressions.Regex.Escape(token) + @"(?![\d.]*\d)");
        var before = Read(older);
        var red = new List<string>();
        foreach (var (flag, typed, old, now) in rows)
        {
            foreach (string token in old.Where(t => !t.StartsWith("AR", StringComparison.Ordinal) && !before.Values.Any(text => Holds(text, t)))) red.Add($"{flag}: the older brief shows no {token}, so the row proves nothing");
            var after = Read(TypedBrief.Over(older, typed));
            foreach (var (reader, text) in after)
                foreach (string token in old.Where(t => Holds(text, t))) red.Add($"{flag} x {reader}: the older {token} in \"{text}\"");
            foreach (string token in now.Where(t => !after.Values.Any(text => Holds(text, t)))) red.Add($"{flag}: nobody shows {token}");
        }
        Equal("", string.Join("\n", red), "readers with an older value");
    }
}
