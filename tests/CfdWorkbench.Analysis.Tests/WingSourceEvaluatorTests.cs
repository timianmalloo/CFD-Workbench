using System.Text;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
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
        Check("CouncilSetup_ChangedSpeedsAreRefused", () =>
        {
            var request = WingRequestReader.Read(WingRequestReaderTests.Canonical);
            try { _ = new WingDraftSetup(Brief([11, 13.5, 16], Warm), request); }
            catch (ContractError error) { Equal("WING-BRIEF-INVALID", error.Code); return; }
            throw new InvalidOperationException("A brief with other speeds was measured.");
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
            Equal(false, WingSourceEvaluator.EnvelopeOf([Strip() with { Provisional = true }], _ => 0, _ => 0).Inside, "nothing judged");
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
            WingDragState State(params StripLoad[] strips) => WingSourceEvaluator.DragStateOf(strips).State;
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
            Equal("re-above-range,re-below-range", string.Join(',', WingSourceEvaluator.DragStateOf([Missing(1.2e6, 2, range), Missing(4e4, 2, range)]).Causes));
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
            string Met(double corner, double flat) => string.Join(' ', WingSourceEvaluator.JudgeLimits(limits, null!, Tip(0.125, corner, flat)).Select(r => r.Met));
            Equal("False True", Met(0.025, 0.02), "25 mm of 125 mm is 20 %, and a short straight edge does not hide it");
            Equal("False True", Met(0.02499999999, 0.02), "reads 20.0000 %");
            Equal("True True", Met(0.0249998, 0.02), "reads 19.9998 %");
            Equal("True False", Met(0.02, 0.025), "the straight edge counts too");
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
            Equal(true, edge.LeastMm < 1e-9 && edge.SampledFromEta == 0 && edge.SampledToEta == 1, edge.ToString());
            Equal(false, Measured.Value.Reasons.Any(r => r.Code.Contains("edge", StringComparison.Ordinal)));
        });
        Check("CouncilDraft_RoundingIsPartOfTheAnswer", () =>
        {
            Equal(null, Measured.Value.Corners.Single(c => c.Rail == "leading").Refusal);
            string sharp = Wing.Value.Replace("    corners { leading 0.002 }\n", "");
            Equal(true, Evaluator.Evaluate(Setup(OneSpeed + "\nTip must be rounded at leading edge"), sharp, 6, default).Reasons.Contains(new("rounding", Detail: "leading:" + WingRoundingCheck.NoCornerRadius)));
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
            Equal("wing-draft/1", WingSourceEvaluator.Rules);
            var a = Measured.Value;
            Golden(GoldenDrag, a.MeanDragNcrit4Newtons!.Value, "mean drag");
            Golden(GoldenMargin, a.Points[2].CavitationMargin!.Value, "margin at 20 kn");
            Golden(GoldenPeak, a.Points[0].Envelope!.PeakClLocal, "peak local cl at 10 kn");
            static void Golden(double expected, double actual, string what) => Equal(true, Math.Abs(actual - expected) <= 1e-6 * Math.Abs(expected), $"{what} {actual:R}");
        });
    }

    private const string OneSpeed = "fly it at 10 kn";
    private const double GoldenDrag = 35.50618960562676, GoldenMargin = 1.234385334792089, GoldenPeak = 0.8852948476331417;

    private static WingEnvelopeReading Judge(double cl, double alpha, double sweep) => WingSourceEvaluator.EnvelopeOf([Strip() with { ClLocal = cl, AlphaEff = alpha }], _ => 0, _ => sweep);

    private static StripLoad Strip() => new(0, 0.1, 0.2, 0.1, 0, 0, 2, 5e5, 0.4, new(0.01, null), new(0.01, null), 0, 0, 0, 0, 0, 0, 0);

    private static CouncilSourceAssessment Tip(double root, double corner, double flat) => new(true, "Certified", "", "", root, corner, flat);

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
}
