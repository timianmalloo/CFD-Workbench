using System.Text;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>One unchanged draft, measured at every speed of the request (CN r4, step A).</summary>
internal static class WingSourceEvaluatorTests
{
    private static readonly WaterRecord Warm = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
    private static readonly WingSourceEvaluator Evaluator = new();
    private static readonly Lazy<string> Wing = new(() => Recipe("fast-reef-point"));
    private static readonly Lazy<WingDraftAssessment> Measured = new(() => Evaluator.Evaluate(Setup(), Wing.Value, 6, default));

    internal static void Run()
    {
        Check("WingGoalSeek_NoTrimNamesLoadAreaAndLift", () =>
        {
            WingGoalSeekReport Screen(double loadN, double[] speeds)
            {
                var brief = WingBriefCompiler.Compile(new WingBriefRequest("surf", loadN, null, null, speeds, 0.40, 0.826, 0.07));
                return new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, new OfflineWingStrategist(new CatalogEnvelopeEvaluator()).Strategize(brief, candidateCount: 2), 1, 300, 42), default);
            }
            foreach (var wing in Screen(98 * 9.80665, [8, 16.5, 25]).Candidates)
            {
                // The area is that of the wing, and the lift coefficient follows from the two numbers beside it.
                var said = System.Text.RegularExpressions.Regex.Match(wing.RefusalReason ?? "",
                    @"^No steady trim at 8 kn: 961 N on (\d+) cm² needs CL (\d\.\d\d), more than the wing gives up to 10 degrees\. Lower the load, raise the area or raise the lowest speed\.$");
                Equal(true, said.Success, wing.RefusalReason ?? "no reason");
                double v = 8 * DisciplinePresets.KnotsToMps, area = double.Parse(said.Groups[1].Value) / 1e4;
                Equal(true, Math.Abs(double.Parse(said.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) - 98 * 9.80665 / (0.5 * DisciplinePresets.DefaultSaltWater15C.Rho * v * v * area)) < 0.01, said.Value);
            }
            // A load that the wing exceeds at every angle of the bracket is not too much lift.
            foreach (var wing in Screen(1, [20, 40]).Candidates) Equal(false, (wing.RefusalReason ?? "").Contains("more than the wing gives", StringComparison.Ordinal), wing.RefusalReason ?? "");
        });
        Check("CouncilSetup_ChangedSpeedsAreRefused", () =>
        {
            var request = WingRequestReader.Read(WingRequestReaderTests.Canonical);
            try { _ = new WingDraftSetup(Brief([11, 13.5, 16], Warm), request); }
            catch (ContractError error) { Equal("WING-BRIEF-INVALID", error.Code); return; }
            throw new InvalidOperationException("A brief with other speeds was measured.");
        });
        Check("CouncilSetup_DerivedNumbersAreMadeAgain", () =>
        {
            var request = WingRequestReader.Read("fly it at 10 and 40 kn");
            var brief = Brief([10, 20, 40], Warm);
            request = request with { Speeds = [new(10, true, ""), new(20, false, null), new(40, true, "")] };
            _ = new WingDraftSetup(brief, request);
            WingDesignBrief With(Func<WingOperatingTarget, WingOperatingTarget> change) => brief with { OperatingTargets = [brief.OperatingTargets[0], brief.OperatingTargets[1], change(brief.OperatingTargets[2])] };
            foreach (var (what, bad) in new (string, WingDesignBrief)[]
            {
                ("20 kn called 40", With(_ => brief.OperatingTargets[1] with { SpeedKn = 40 })), ("speed", With(t => t with { SpeedMps = t.SpeedMps / 2 })),
                ("pressure", With(t => t with { DynamicPressurePa = t.DynamicPressurePa * 0.99 })), ("lift coefficient", With(t => t with { RequiredCl = t.RequiredCl * 0.99 })),
                ("load", brief with { LoadN = brief.LoadN * 0.9 }), ("depth", brief with { DepthM = 2 }), ("water", brief with { Water = WaterTable.At(5, OperatingPoints.SaltSalinityGPerKg) })
            })
            {
                try { _ = new WingDraftSetup(bad, request); }
                catch (ContractError error) { Equal("WING-BRIEF-INVALID", error.Code, what); continue; }
                throw new InvalidOperationException("A changed brief was accepted: " + what);
            }
        });
        Check("CouncilDraft_LiftMustCarryTheLoad", () =>
        {
            var good = Measured.Value.Points[0];
            string Codes(double? lift) => string.Join(',', WingSourceEvaluator.PointReasons(good with { LiftNewtons = lift }).Select(r => r.Code));
            double load = good.RequiredLiftNewtons!.Value;
            Equal(Setup().Brief.LoadN, load);
            Equal("", Codes(load * 1.0099));
            Equal("lift", Codes(load * 1.0101));
            Equal("lift", Codes(load * 0.98));
            Equal("lift", Codes(double.NaN));
            Equal("lift", Codes(null));
        });
        Check("CouncilDraft_LeftOutStripsBlock", () =>
        {
            Equal(0, Measured.Value.Points.Sum(p => p.StripsLeftOut.Count));
            foreach (string? cause in new[] { "strip η 0.99 excluded: control-point chord below 10 µm", null })
            {
                var short1 = new WingSourceEvaluator(new Dropping(cause)).Evaluate(Setup(OneSpeed), Wing.Value, 6, default);
                Equal(true, short1.Reasons.Any(r => r.Code == "strips-left-out" && r.Detail!.Contains(cause ?? "without a cause", StringComparison.Ordinal)), string.Join(", ", short1.Reasons));
            }
        });
        Check("CouncilDraft_CanonicalPromptIsMeasuredAtEverySpeed", () =>
        {
            var a = Measured.Value;
            Equal("10s 15a 20s", string.Join(' ', a.Points.Select(p => $"{p.SpeedKn}{(p.Stated ? 's' : 'a')}")));
            Equal("Assessed Assessed AboveRange", string.Join(' ', a.Points.Select(p => p.Drag)));
            Equal(0, a.Reasons.Count, string.Join(", ", a.Reasons));
            Equal(null, a.Points[2].DragNcrit2Newtons);
            Equal(true, a.Points[2].CavitationMargin > 0 && a.Points[2].Envelope!.Inside);
            Equal(2, a.DragSpeedCount);
            Equal(true, a.DragCoveredUpToKn is > 16.5 and < 17.5, $"{a.DragCoveredUpToKn}");
        });
        Check("CouncilDraft_SubmittedBytesAreMeasured", () =>
        {
            Equal(Identity.Blake3(Encoding.UTF8.GetBytes(Wing.Value)), Measured.Value.SourceBlake3);
            Equal(false, Evaluator.Evaluate(Setup(OneSpeed), Wing.Value + "\n", 6, default).SourceBlake3 == Measured.Value.SourceBlake3);
        });
        Check("CouncilDraft_EqualsTheAnalysisFunctions", () =>
        {
            byte[] source = Encoding.UTF8.GetBytes(Wing.Value);
            var method = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
            var brief = Setup().Brief;
            var parsed = FoilSource.Parse(source);
            var sections = Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, default);
            foreach (var (point, target) in Measured.Value.Points.Zip(brief.OperatingTargets))
            {
                var op = new OperatingPoint(target.SpeedMps, DisciplinePresets.StandardAtmospherePa, brief.DepthM, DisciplinePresets.RootLeadingEdgeDatum, point.AlphaDeg!.Value, brief.LoadN);
                var strips = method.Couple(source, sections, method.Solve(sections, op, Warm, default), op, Warm, default);
                var run = new AnalysisRun("run", "a", "a", new RunOutcome.Completed(), SweepRecords.TierVlmStrip, method.Method, method.Settings,
                    RunRecord.SettingsHash(method.Settings), Freshness.Inputs(new SessionView("a", parsed.SourceHash, parsed.SurfaceHash!, source, null, null, false)),
                    Warm, op, method.Reference(source), method.ReconciliationTolerance, strips, 0, new RunPlatform("local", "in-process", "10.0"));
                Equal(Loads.WingDrag(run, 2).Value, point.DragNcrit2Newtons, "drag at Ncrit 2");
                Equal(Loads.WingDrag(run, 4).Value, point.DragNcrit4Newtons, "drag at Ncrit 4");
                Equal(SectionTier.Derive(run, source).Cavitation, point.Cavitation, "cavitation");
                var verdicts = MethodRecord.DeriveVerdicts(run, source)!;
                Equal(verdicts.Count(v => !v.Provisional && !v.Inside), point.Envelope!.Outside, "outside the envelope");
                Equal(verdicts.Count(v => v.Provisional), point.Envelope.NotJudged, "not judged");
                Equal(true, Math.Abs(point.LiftNewtons!.Value - brief.LoadN) <= 0.01 * brief.LoadN, "lift carries the load");
            }
        });
        Check("CouncilDraft_EachConditionReachesTheEvaluator", () =>
        {
            var at = Measured.Value.Points[0];
            WingDraftPoint First(WingDraftSetup setup) => Evaluator.Evaluate(setup, Wing.Value, 6, default).Points[0];
            Equal(false, First(Setup(OneSpeed, water: WaterTable.At(10, OperatingPoints.SaltSalinityGPerKg))).DragNcrit2Newtons == at.DragNcrit2Newtons, "water");
            Equal(false, First(Setup(OneSpeed, depth: 0.8)).CavitationMargin == at.CavitationMargin, "depth");
            Equal(false, First(Setup(OneSpeed, massKg: 70)).AlphaDeg == at.AlphaDeg, "load");
            Equal(false, First(Setup("fly it at 12 kn")).AlphaDeg == at.AlphaDeg, "speed");
        });
        Check("CouncilDraft_OutsideTheEnvelopeBlocks", () =>
        {
            Equal(true, Judge(1.0, 10, 30).Inside, "at each limit");
            Equal(false, Judge(1.13, 5, 5).Inside, "local cl");
            Equal(false, Judge(0.5, 11, 5).Inside, "angle");
            Equal(false, Judge(0.5, 5, 31).Inside, "sweep");
            Equal(false, Judge(0.5, 5, double.NaN).Inside, "a missing sweep");
            WingEnvelopeReading Unjudged(string? reason, params StripLoad[] others) => WingSourceEvaluator.EnvelopeOf([Strip() with { Provisional = true, ProvisionalReason = reason, ClLocal = 1.5 }, .. others], _ => 0, _ => 0, _ => 1);
            Equal(false, Unjudged(StripLoad.TipProvisionalReason).Inside, "nothing judged");
            Equal((true, 1), (Unjudged(StripLoad.BlendProvisionalReason, Strip()).Inside, Unjudged(StripLoad.BlendProvisionalReason, Strip()).NotJudged));
            Equal(false, Unjudged(null, Strip()).Inside, "unjudged without a reason");
            // The small recipe wing cannot carry the load at 10 kn inside the limits of the method.
            var small = Evaluator.Evaluate(Setup(OneSpeed), Recipe("tapered-pocket-cruiser"), 6, default);
            Equal(true, small.Reasons.Contains(new("envelope", 10)), string.Join(", ", small.Reasons));
        });
        Check("CouncilDraft_CavitationUsesTheRefinedScreen", () =>
        {
            var good = Measured.Value.Points[2];
            Equal(PanelMethod.GoverningPanelCount, good.Cavitation!.StationCount > PanelMethod.DefaultPanelCount ? PanelMethod.GoverningPanelCount : 0, $"stations {good.Cavitation.StationCount}");
            string Codes(double? margin) => string.Join(',', WingSourceEvaluator.PointReasons(good with { CavitationMargin = margin }).Select(r => r.Code));
            Equal("", Codes(1e-9));
            Equal("cavitation", Codes(0));
            Equal("cavitation", Codes(-0.1));
            Equal("cavitation", Codes(null));
        });
        Check("CouncilDraft_MissingValueIsNotAssessed", () =>
        {
            var heavy = Evaluator.Evaluate(Setup(OneSpeed, massKg: 400), Wing.Value, 6, default).Points[0];
            Equal(true, heavy is { AlphaDeg: null, LiftNewtons: null, CavitationMargin: null, DragNcrit2Newtons: null, Drag: WingDragState.NotAssessed });
            Equal("trim", WingSourceEvaluator.PointReasons(heavy).Single().Code);
            // An open trailing edge is valid geometry that the panel method cannot measure.
            string open = WingRoundingCheckTests.Text("corners { leading 4 trailing 2 }").Replace("(0.88,0.02),(1,0)", "(0.88,0.022),(1,0.012)")
                .Replace("(0.88,-0.01),(1,0)", "(0.88,-0.012),(1,-0.012)").Replace("\"e\",\"f\"] }\n    }", "\"e\",\"f\"] }\n      closure open\n    }");
            var edge = Evaluator.Evaluate(Setup(OneSpeed), open, 6, default);
            Equal(true, edge.Geometry.Certified, edge.Geometry.Status);
            Equal(true, edge.Reasons.Contains(new("method", Detail: "ANA-PANEL-GEOMETRY")), string.Join(", ", edge.Reasons));
            Equal(true, edge.TrailingEdge!.LeastMm > 0.1);
        });
        Check("CouncilDrag_OnlyTheUpperRangeIsExcused", () =>
        {
            const string range = "ANA-POLAR-RE-OUTSIDE";
            var good = Strip();
            StripLoad Missing(double reynolds, double alpha, string code, bool second = false) => good with
            { ReLocal = reynolds, AlphaEff = alpha, CdNcrit2 = second ? good.CdNcrit2 : new(null, code), CdNcrit4 = second ? new(null, code) : good.CdNcrit4 };
            // The polar as it answers: above the range it still reports its angle and whether it converged.
            static PolarResult Polar(StripLoad strip, bool converged = true) => new(new PolarSample("", "", "", strip.ReLocal, 2, "clean", strip.AlphaEff, "", 0.4, 0.01, 0, 0, 0, null, null, 1, converged),
                strip.ReLocal is > 1e6 or < 5e4 ? ["Re outside the validated 50000..1000000"] : [], false, 0, 0);
            WingDragState State(params StripLoad[] strips) => WingSourceEvaluator.DragStateOf(strips, (s, _) => Polar(s)).State;
            foreach (int failing in new[] { 2, 4 })
            {
                var both = Missing(1.2e6, 2, range) with { CdNcrit4 = new(null, range) };
                var (state, causes) = WingSourceEvaluator.DragStateOf([good, both], (s, ncrit) => Polar(s, converged: ncrit != failing));
                Equal((WingDragState.NotAssessed, true), (state, causes.Contains("ANA-POLAR-NOT-CONVERGED")), $"above the range and not converged at Ncrit {failing}");
            }
            Equal(WingDragState.NotAssessed, WingSourceEvaluator.DragStateOf([Missing(1.2e6, 2, range)], (_, _) => null).State, "no polar");
            Equal(WingDragState.Assessed, State(good, good));
            Equal(WingDragState.AboveRange, State(good, Missing(1.2e6, 2, range)));
            Equal(WingDragState.AboveRange, State(good, Missing(1.2e6, 2, range, second: true)));
            foreach (var (what, bad) in new[]
            {
                ("below the range", Missing(4e4, 2, range)), ("above the range and outside the angles", Missing(1.2e6, 15, range)),
                ("outside the angles", Missing(5e5, 15, "ANA-POLAR-ALPHA-OUTSIDE")), ("not converged", Missing(5e5, 2, "ANA-POLAR-NOT-CONVERGED")),
                ("no cause", Missing(1.2e6, 2, "ANA-POLAR-CD-UNAVAILABLE"))
            })
            {
                Equal(WingDragState.NotAssessed, State(good, Missing(1.2e6, 2, range), bad), what);
                Equal(WingDragState.NotAssessed, State(bad with { CdNcrit2 = good.CdNcrit2, CdNcrit4 = bad.CdNcrit2 }), what + " at Ncrit 4 only");
            }
            Equal(WingDragState.NotAssessed, State());
            Equal("re-above-range,re-below-range", string.Join(',', WingSourceEvaluator.DragStateOf([Missing(1.2e6, 2, range), Missing(4e4, 2, range)], (s, _) => Polar(s)).Causes));
        });
        Check("CouncilDrag_TwoSpeedsAreNeeded", () =>
        {
            WingDraftPoint P(double speed, bool stated, WingDragState drag) => new(speed, stated) { Drag = drag };
            Equal(true, WingSourceEvaluator.EnoughDrag([P(10, true, WingDragState.Assessed), P(15, false, WingDragState.Assessed), P(20, true, WingDragState.AboveRange)]));
            Equal(false, WingSourceEvaluator.EnoughDrag([P(10, true, WingDragState.Assessed), P(15, false, WingDragState.AboveRange)]));
            Equal(false, WingSourceEvaluator.EnoughDrag([P(12, false, WingDragState.Assessed), P(15, false, WingDragState.Assessed), P(20, true, WingDragState.AboveRange)]), "added speeds alone");
            Equal(false, WingSourceEvaluator.EnoughDrag([P(10, true, WingDragState.Assessed), P(10, true, WingDragState.Assessed)]), "one speed twice");
            var above = Evaluator.Evaluate(Setup("foiling speed 18 to 22 kn"), Wing.Value, 6, default);
            Equal(true, above.Reasons.Contains(new("drag-speeds")), string.Join(", ", above.Reasons));
            Equal(null, above.MeanDragNcrit2Newtons);
        });
        Check("CouncilDrag_MeansUseAssessedSpeedsOnly", () =>
        {
            var a = Measured.Value;
            Equal((a.Points[0].DragNcrit2Newtons + a.Points[1].DragNcrit2Newtons) / 2, a.MeanDragNcrit2Newtons);
            Equal(true, Math.Abs(a.Guard!.NcritSpreadPct - 100 * Math.Abs(a.MeanDragNcrit2Newtons!.Value - a.MeanDragNcrit4Newtons!.Value) /
                Math.Min(a.MeanDragNcrit2Newtons.Value, a.MeanDragNcrit4Newtons.Value)) < 1e-9);
        });
        Check("CouncilLimits_ShownValueDecides", () =>
        {
            var limits = WingRequestReader.Read(WingRequestReaderTests.Canonical).Limits.Where(l => l.Kind == WingLimitKind.TipChordRatio).ToArray();
            string Met(double corner, double flat) => string.Join(' ', WingLimits.Judge(limits, Tip(0.125, corner, flat)).Select(r => r.Met));
            Equal("False True", Met(0.025, 0.02), "25 mm of 125 mm is 20 %, and a short straight edge does not hide it");
            Equal("False True", Met(0.02499999999, 0.02), "reads 20.0000 %");
            Equal("True True", Met(0.0249998, 0.02), "reads 19.9998 %");
            Equal("True False", Met(0.02, 0.025), "the straight edge counts too");
        });
        Check("WingLimits_EveryStatedLimitCounts_OneAtATime", () =>
        {
            // 900 mm, 720 cm2, aspect ratio 11.25, root 100 mm, tip 30 mm before rounding and 12 mm after it.
            var wing = Built.Value with { OverallSpanMeters = 0.9, AreaSquareMeters = 0.072, AspectRatio = 11.25, RootChordMeters = 0.1, TipChordBeforeRoundingMeters = 0.03, TipChordMeters = 0.012 };
            foreach (var (kind, relation, value, missed) in new (WingLimitKind, WingLimitRelation, double, bool)[]
            {
                (WingLimitKind.Span, WingLimitRelation.Below, 900, true), (WingLimitKind.Span, WingLimitRelation.AtMost, 900, false),
                (WingLimitKind.Area, WingLimitRelation.AtLeast, 725, true), (WingLimitKind.Area, WingLimitRelation.AtMost, 720, false),
                (WingLimitKind.AspectRatio, WingLimitRelation.AtMost, 11, true), (WingLimitKind.AspectRatio, WingLimitRelation.Above, 8.5, false),
                (WingLimitKind.RootChord, WingLimitRelation.Above, 100, true), (WingLimitKind.RootChord, WingLimitRelation.AtLeast, 100, false),
                (WingLimitKind.TipChordRatio, WingLimitRelation.Below, 30, true), (WingLimitKind.TipChordRatio, WingLimitRelation.Below, 31, false),
                (WingLimitKind.TipChord, WingLimitRelation.AtLeast, 31, true), (WingLimitKind.TipChord, WingLimitRelation.AtLeast, 12, false),
                // 12 mm of the corner of 30 mm are left: both must meet a tip limit (council-native-design.md, L5).
                (WingLimitKind.TipChord, WingLimitRelation.AtLeast, 30, true), (WingLimitKind.TipChord, WingLimitRelation.Above, 11, false), (WingLimitKind.TipChordRatio, WingLimitRelation.AtLeast, 30, true),
                (WingLimitKind.RootChord, WingLimitRelation.About, 120, true), (WingLimitKind.RootChord, WingLimitRelation.About, 104, false),
            })
            {
                WingLimit[] stated = [new(kind, relation, value, "")];
                Equal(missed ? 1 : 0, WingLimits.Missed(stated, wing).Count, $"{kind} {relation} {value}");
                Equal(missed ? 0 : 1, WingLimits.Held(stated, wing).Count, $"{kind} {relation} {value}: held");
            }
            foreach (double size in new[] { double.NaN, double.PositiveInfinity, 0 })
                foreach (var relation in Enum.GetValues<WingLimitRelation>())
                    foreach (var kind in Enum.GetValues<WingLimitKind>())
                        Equal(1, WingLimits.Missed([new(kind, relation, 1, "")], wing with { OverallSpanMeters = size, AreaSquareMeters = size, AspectRatio = size, RootChordMeters = size, TipChordBeforeRoundingMeters = size, TipChordMeters = size }).Count, $"a size of {size} holds no limit: {kind} {relation}");
            var near = WingLimits.Missed([new(WingLimitKind.Span, WingLimitRelation.Below, 900, "")], wing with { OverallSpanMeters = 0.900004 }).Single();
            Equal(900.0, near.Actual, "900 mm is not under 900 mm, so two decimals say enough");
            near = WingLimits.Missed([new(WingLimitKind.Span, WingLimitRelation.AtMost, 900, "")], wing with { OverallSpanMeters = 0.900004 }).Single();
            Equal(900.004, near.Actual, "900 mm is no reason against at most 900 mm");
            string sharp = Wing.Value.Replace("    corners { leading 0.002 }\n", "");
            bool Lacks(string text, string wingText) => WingLimits.LacksRounding(WingRequestReader.Read(text).Rounding, Encoding.UTF8.GetBytes(wingText));
            Equal(false, Lacks("Tip must be rounded at leading edge", Wing.Value), "it has 2 mm");
            Equal(true, Lacks("Tip must be rounded at leading edge", sharp), "a sharp corner");
            Equal(true, Lacks("Tip must be rounded at leading edge with a 4 mm radius", Wing.Value), "2 mm for 4 mm");
            Equal(false, Lacks("span under 900 mm", sharp), "nobody asked");
        });
        Check("StatedBrief_AnAnswerReplacesOnlyWhatItSpeaksOf", () =>
        {
            string[] signs = ["under ", "at most ", "above ", "at least ", "about "];
            string Said(IEnumerable<WingLimit> limits) => string.Join(", ", limits.Where(l => l.Kind == WingLimitKind.AspectRatio).OrderBy(l => l.Relation).Select(l => FormattableString.Invariant($"{signs[(int)l.Relation]}{l.Value:0.###}")));
            FoilReqConstraint Answer(string sign, double value) => new("target_ar", sign, new FoilReqQty(value, null), false, new FoilReqPriority("soft", 0.8), new FoilReqTag("@stated", GrillTreeEngine.Answer));
            WingLimit Word(int relation, double value) => new(WingLimitKind.AspectRatio, (WingLimitRelation)relation, value, "");
            const int Below = 0, AtMost = 1, AtLeast = 3, About = 4;
            foreach (var (words, answers, counts) in new (WingLimit[], FoilReqConstraint[], string)[]
            {
                // A target in the answer: it is the target now, and a bound of the words stands unless the answer lies beyond it.
                ([Word(About, 10)], [Answer("~", 9.1)], "about 9.1"),
                ([Word(AtMost, 9.4)], [Answer("~", 9.1)], "at most 9.4, about 9.1"),
                ([Word(Below, 9.4)], [Answer("~", 9.1)], "under 9.4, about 9.1"),
                ([Word(AtLeast, 8.5), Word(AtMost, 11)], [Answer("~", 9.1)], "at most 11, at least 8.5, about 9.1"),
                ([Word(AtMost, 9.4)], [Answer("~", 10.2)], "about 10.2"),
                ([Word(Below, 9.1)], [Answer("~", 9.1)], "about 9.1"),
                ([Word(AtLeast, 8), Word(AtMost, 9)], [Answer("~", 9.1)], "at least 8, about 9.1"),
                // A bound in the answer: it is the bound of its side now, and what it shuts out falls.
                ([Word(AtMost, 9.4)], [Answer("<=", 10.5)], "at most 10.5"),
                ([Word(AtMost, 10.5)], [Answer("<=", 9.4)], "at most 9.4"),
                ([Word(AtLeast, 8.5)], [Answer("<=", 9.4)], "at most 9.4, at least 8.5"),
                ([Word(AtLeast, 10)], [Answer("<=", 9.4)], "at most 9.4"),
                ([Word(About, 9)], [Answer("<=", 9.4)], "at most 9.4, about 9"),
                ([Word(About, 10)], [Answer("<=", 9.4)], "at most 9.4"),
                ([Word(AtMost, 9.4)], [Answer(">=", 10), Answer("<=", 10.5)], "at most 10.5, at least 10"),
                ([Word(About, 9)], [Answer(">=", 10), Answer("<=", 10.5)], "at most 10.5, at least 10"),
            })
            {
                string pair = Said(words) + " | " + string.Join(", ", answers.Select(a => $"{a.Comparator} {a.Quantity!.Value}"));
                var of = StatedBrief.Of(WingRequestReader.Read("surf, 90 kg rider, 15 kn, span under 900 mm") is var read ? read with { Limits = [.. read.Limits, .. words] } : null, answers);
                Equal(counts, Said(of.Limits), pair);
                Equal(1, of.Limits.Count(l => l.Kind == WingLimitKind.Span), pair + ": an answer on the aspect ratio says nothing on the span");
            }

            // The whole way of the button, and the bound stands in the requirements too, where no words can be read.
            FoilReqDocument Doc(string words) => StudioBriefExtractor.ExtractFromPlainText("surf, 90 kg rider, 15 kn, " + words).Document.ToFoilReq1Document();
            var pressed = GrillTreeEngine.ResolveQuestion(Doc("aspect ratio at most 9.4, area 600 to 960 cm2"), GrillTreeEngine.Q2PhysicsTensionId, "opt-early-takeoff");
            var stated = StatedBrief.Of(null, pressed.Envelope);
            Equal("at most 9.4, about 9.1", Said(stated.Limits), "after the button");
            Equal("AtMost 960, AtLeast 600, About 930", string.Join(", ", stated.Limits.Where(l => l.Kind == WingLimitKind.Area).OrderBy(l => l.Relation).Select(l => $"{l.Relation} {l.Value}")), "both ends of a stated range");
            Equal(9.1, pressed.FindConstraint("target_ar")!.Quantity!.Value, "who reads one value reads the answer");
            var outside = WingLimits.Missed(stated.Limits, Built.Value with { AspectRatio = 9.5, AreaSquareMeters = 0.093 });
            Equal("AspectRatio AtMost 9.4", string.Join("; ", outside.Select(m => $"{m.Kind} {m.Relation} {m.Stated}")), "9.5 is outside the ceiling of 9.4");
            var moved = StatedBrief.Of(null, GrillTreeEngine.ResolveQuestion(Doc("aspect ratio at most 9.4, area 600 to 800 cm2"), GrillTreeEngine.Q2PhysicsTensionId, "opt-balanced-ar").Envelope);
            Equal("about 10.2", Said(moved.Limits), "'Relax to AR 10.0-10.5 (810-860 cm2)' moves the ceiling");
            Equal("AtLeast 600, About 845", string.Join(", ", moved.Limits.Where(l => l.Kind == WingLimitKind.Area).OrderBy(l => l.Relation).Select(l => $"{l.Relation} {l.Value}")), "and the upper end of the area");
            // The same when a model reads the words again after the answer.
            Equal("at most 9.4, about 9.1", Said(StatedBrief.Of(null, StatedBrief.WithAnswers(Doc("aspect ratio at most 9.4").Envelope, [Answer("~", 9.1)])).Limits), "read again");
            var planned = StudioBriefExtractor.ExtractFromPlainText("surf, 90 kg rider, 15 kn, aspect ratio at most 9.4").Document;
            Equal(true, StudioBriefExtractor.BuildSeedCommand(GrillTreeEngine.ResolveQuestion(planned, GrillTreeEngine.Q2PhysicsTensionId, "opt-early-takeoff")).Contains("--ar 9.1", StringComparison.Ordinal), "a wing is planned to the answer, not to the middle between it and the ceiling");
            // New words on that size take the place of the answer and of what stood beside it.
            var again = StudioBriefExtractor.ExtractFromPlainText("area 700 cm2", GrillTreeEngine.ResolveQuestion(StudioBriefExtractor.ExtractFromPlainText("surf, 90 kg rider, 15 kn, area 600 to 960 cm2").Document, GrillTreeEngine.Q2PhysicsTensionId, "opt-early-takeoff")).Document;
            Equal("700", string.Join(", ", again.Envelope.Where(c => c.Key == "target_area").Select(c => $"{c.Quantity!.Value}")), "one area");
        });
        Check("CouncilLimits_DerivedValuesAreNoLimits", () =>
        {
            Equal(true, Math.Abs(Setup().Brief.MaxSpanM - 0.8832) < 1e-3, "the brief holds a derived span");
            Equal(true, Measured.Value.Limits.Where(l => l.Limit.Kind == WingLimitKind.Span).All(l => l.Limit.Value == 950 && l.Met == true));
            Equal(null, Measured.Value.Limits.Single(l => l.Limit.Kind == WingLimitKind.RootChord).Met);
        });
        Check("CouncilDraft_TrailingEdgeIsShownNotJudged", () =>
        {
            var edge = Measured.Value.TrailingEdge!;
            var shared = StlExport.TrailingEdge(Placement.Surface(Encoding.UTF8.GetBytes(Wing.Value), "test", 0, default));
            Equal((shared.LeastMm, shared.LeastYMm, shared.GreatestMm), (edge.LeastMm, edge.LeastSpanMm, edge.GreatestMm));
            Equal(true, edge.LeastMm < 1e-9 && edge.SampledFromEta == 0 && edge.SampledToEta == 1, edge.ToString());
            Equal(false, Measured.Value.Reasons.Any(r => r.Code.Contains("edge", StringComparison.Ordinal)));
        });
        Check("CouncilDraft_RoundingIsPartOfTheAnswer", () =>
        {
            Equal(null, Measured.Value.Corners.Single(c => c.Rail == "leading").Refusal);
            string sharp = Wing.Value.Replace("    corners { leading 0.002 }\n", "");
            Equal(true, Evaluator.Evaluate(Setup(OneSpeed + "\nTip must be rounded at leading edge"), sharp, 6, default).Reasons.Contains(new("rounding", Detail: "leading:" + WingRoundingCheck.NoCornerRadius)));
        });
        Check("CouncilRounding_EachEdgeKeepsItsRadius", () =>
        {
            // The passing wing has a leading radius of 2 mm. A smaller optional radius on the other edge must not lower the 4 mm.
            var a = Evaluator.Evaluate(Setup(OneSpeed + "\nTip must be rounded at leading edge with a 4 mm radius, can be rounded at trailing edge with a 1 mm radius"), Wing.Value, 6, default);
            Equal(true, a.Reasons.Contains(new("rounding", Detail: "leading:" + WingRoundingCheck.RadiusTooSmall)), string.Join(", ", a.Reasons));
        });
        Check("CouncilDrafts_NoneIsLost", () =>
        {
            var brief = WingBriefCompiler.Compile(new WingBriefRequest("surf", null, 90, 8, [15], MaxSpanM: Math.Sqrt(0.08 * 9.75), TargetAreaM2: 0.08, Taper: 0.2, Water: Warm)
                { StatedLimits = [new(WingLimitKind.Span, WingLimitRelation.Below, 500, "")], StatedRounding = new(true, false, 4, null, "") });
            CouncilSeatSnapshot Seat(string id, string kind, bool closes) => new(id, kind, "https://example.invalid", "m", "r", DateTimeOffset.UnixEpoch, closes, 50, 0);
            CouncilFact Fact(string id, string kind, string stage, object data) => new(id, kind, stage, System.Text.Json.JsonSerializer.SerializeToElement(data));
            CouncilFact Reply(string stage, string seat, string draft) => Fact(stage + seat, "model-answer", stage,
                new { seat, answer = "a", foilDsl = draft, sourceBlake3 = draft.Length == 0 ? null : Identity.Blake3(Encoding.UTF8.GetBytes(draft)), withheld = false });
            var report = new WingCouncilReport("run", "consent", "packet", brief.BriefBlake3, 1, new Dictionary<string, string> { ["template.open"] = "council-source-open/2" },
                [Seat("s1", "Anthropic", true), Seat("s2", "GoogleGemini", false)], [],
                [Reply("open", "s1", "no wing"), Reply("open", "s2", Wing.Value), Reply("collaborate", "s1", Wing.Value), Fact("end", "terminal", "collaborate", new { outcome = "SourcePartial", stage = "collaborate" })]);
            int measured = 0;
            var rows = CouncilDrafts.Measure(brief, report, 6, (_, _) => measured++, default);
            Equal("googlegemini-open,anthropic-collaborate,anthropic-open", string.Join(",", rows.Select(r => r.CandidateSlug)));
            Equal(2, measured, "the same draft is measured once");
            Equal((2, true, CouncilDrafts.NotBuiltCode), (rows[0].Misses, rows[0].TipStaysSharp, rows[2].RefusalCode), "a span of 500 mm and 4 mm at the corner are not held");
            Equal(true, CouncilDrafts.Summary(rows).StartsWith("0 of 3 drafts hold your brief", StringComparison.Ordinal), CouncilDrafts.Summary(rows));
            var broken = CouncilDrafts.Measure(brief, report, 6, null, default, new WingSourceEvaluator(new Failing(_ => throw new InvalidOperationException("no lattice"))));
            Equal("WING-DRAFT-NOT-MEASURED,WING-DRAFT-NOT-MEASURED,WING-DRAFT-NOT-BUILT", string.Join(",", broken.Select(r => r.RefusalCode)), "a failure stays with its draft");
            Equal("This draft was not measured: no lattice.", broken[0].RefusalReason);
            using (var middle = new CancellationTokenSource())
            {
                var half = CouncilDrafts.Measure(brief, report, 1, null, middle.Token, new WingSourceEvaluator(new Failing(token => { middle.Cancel(); token.ThrowIfCancellationRequested(); })));
                Equal("This draft was not measured: you stopped the check.", half[0].RefusalReason);
                Equal(3, half.Count);
            }
            using var stop = new CancellationTokenSource();
            stop.Cancel();
            var stopped = CouncilDrafts.Measure(brief, report, 6, null, stop.Token);
            Equal("WING-DRAFT-NOT-MEASURED,WING-DRAFT-NOT-MEASURED,WING-DRAFT-NOT-BUILT", string.Join(",", stopped.Select(r => r.RefusalCode)));
            Equal("This draft was not measured: you stopped the check.", stopped[0].RefusalReason);
            Equal(2, stopped[0].Misses, "its size is still judged");
        });
        Check("CouncilDraft_StopDuringTheCheck", () =>
        {
            using var stop = new CancellationTokenSource(300);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { Evaluator.Evaluate(Setup(), Wing.Value, 1, stop.Token); }
            catch (OperationCanceledException) { Equal(true, clock.Elapsed.TotalSeconds < 2, $"{clock.Elapsed}"); return; }
            throw new InvalidOperationException("The stopped check returned a result.");
        });
        Check("CouncilDraft_VersionMovesWithTheNumbers", () =>
        {
            // When a number here moves, the version of the rules (WingSourceEvaluator.Rules) moves with it.
            Equal("wing-draft/2", WingSourceEvaluator.Rules);
            var a = Measured.Value;
            Golden(GoldenDrag, a.MeanDragNcrit4Newtons!.Value, "mean drag");
            Golden(GoldenMargin, a.Points[2].CavitationMargin!.Value, "margin at 20 kn");
            Golden(GoldenPeak, a.Points[0].Envelope!.PeakClLocal, "peak local cl at 10 kn");
            static void Golden(double expected, double actual, string what) => Equal(true, Math.Abs(actual - expected) <= 1e-6 * Math.Abs(expected), $"{what} {actual:R}");
        });
    }

    private const string OneSpeed = "fly it at 10 kn";
    private const double GoldenDrag = 35.50618960562676, GoldenMargin = 1.234385334792089, GoldenPeak = 0.8852948476331417;

    private static WingEnvelopeReading Judge(double cl, double alpha, double sweep) => WingSourceEvaluator.EnvelopeOf([Strip() with { ClLocal = cl, AlphaEff = alpha }], _ => 0, _ => sweep, _ => 1);

    private static StripLoad Strip() => new(0, 0.1, 0.2, 0.1, 0, 0, 2, 5e5, 0.4, new(0.01, null), new(0.01, null), 0, 0, 0, 0, 0, 0, 0);

    private static WingEstimates Tip(double root, double corner, double flat) =>
        Built.Value with { RootChordMeters = root, TipChordBeforeRoundingMeters = corner, TipChordMeters = flat };
    private static readonly Lazy<WingEstimates> Built = new(() => WingEstimates.From(Encoding.UTF8.GetBytes(Wing.Value), "test", 0));

    internal static WingDraftSetup Setup(string? text = null, WaterRecord? water = null, double? depth = null, double massKg = 90)
    {
        var request = WingRequestReader.Read(text ?? WingRequestReaderTests.Canonical);
        return new(Brief(request.Speeds.Select(s => s.SpeedKn).ToArray(), water ?? Warm, depth, massKg), request);
    }

    private static WingDesignBrief Brief(double[] speeds, WaterRecord water, double? depth = null, double massKg = 90) =>
        WingBriefCompiler.Compile(new WingBriefRequest("surf", null, massKg, 8, speeds, DepthM: depth, MaxSpanM: Math.Sqrt(0.08 * 9.75), TargetAreaM2: 0.08, Taper: 0.2, Water: water));

    /// <summary>A recipe wing with a 2 mm leading corner. The recipe search is not used, only its geometry.</summary>
    internal static string Recipe(string slug)
    {
        const string end = "  }\n  dihedral cv";
        var wing = new OfflineWingStrategist().Strategize(Brief([10, 15, 20], Warm), candidateCount: 4).Candidates.Single(c => c.CandidateSlug == slug);
        return Encoding.UTF8.GetString(WingReportModels.DecodeChunks(wing.FoilDslBase64Chunks)).Replace(end, "    corners { leading 0.002 }\n" + end);
    }

    /// <summary>The product method; <paramref name="before"/> runs at the start of each solve.</summary>
    private sealed class Failing(Action<CancellationToken> before) : IWingMethod
    {
        private readonly IWingMethod inner = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        public RunMethod Method => inner.Method;
        public RunSettings Settings => inner.Settings;
        public double ReconciliationTolerance => inner.ReconciliationTolerance;
        public RunReference Reference(byte[] source) => inner.Reference(source);
        public LatticeSolution Solve(IReadOnlyList<SectionSample> sections, OperatingPoint op, WaterRecord water, CancellationToken cancellation)
        {
            before(cancellation);
            return inner.Solve(sections, op, water, cancellation);
        }
        public IReadOnlyList<StripLoad> Couple(IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            inner.Couple(sections, solution, op, water, cancellation);
    }

    /// <summary>The product method, with its last strip gone from the answer.</summary>
    private sealed class Dropping(string? cause) : IWingMethod
    {
        private readonly IWingMethod inner = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        public RunMethod Method => inner.Method;
        public RunSettings Settings => inner.Settings;
        public double ReconciliationTolerance => inner.ReconciliationTolerance;
        public RunReference Reference(byte[] source) => inner.Reference(source);
        public LatticeSolution Solve(IReadOnlyList<SectionSample> sections, OperatingPoint op, WaterRecord water, CancellationToken cancellation)
        {
            var whole = inner.Solve(sections, op, water, cancellation);
            return whole with { Strips = whole.Strips.SkipLast(1).ToArray(), Forces = whole.Forces.SkipLast(1).ToArray(), Exclusions = cause is null ? [] : [cause] };
        }
        public IReadOnlyList<StripLoad> Couple(IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            inner.Couple(sections, solution, op, water, cancellation);
        public IReadOnlyList<StripLoad> Couple(byte[] source, IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            inner.Couple(source, sections, solution, op, water, cancellation);
    }
}
