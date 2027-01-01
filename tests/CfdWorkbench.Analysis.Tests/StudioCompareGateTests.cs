using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// W2-S S-b, pure parts: the CFD-backed revision compare (item 28), the plotted values' table and its parity check (item 16), and the
/// P1, P2 and P5 rules (item 29, item 16's P5 check). The window's use of them is in the Desktop harness (--studio-desktop).
/// </summary>
internal static class StudioCompareGateTests
{
    public static void Register(Action<string, Action> check)
    {
        check("StudioCompare_ConvergedRunsOnly_EveryOtherPointAGapWithItsReason", CompareConvergedOnly);
        check("StudioCompare_BothRevisionsOnOneChart_GapsNeverDrawn_NoneConvergedSaysWhy", CompareChart);
        check("StudioCompare_MatchedBySpeedWaterAndStatedTrim_DifferentAngleIsAGap_HeldLoadOffItsLoadIsFlagged", CompareByTrim);
        check("StudioCompare_FR179_FreshAndSaltStayApart_DisplayRoundingIsNotTheMatch_DepthIsUnused", CompareWaterIdentity);
        check("StudioCompare_FR178_ConfirmedSetupSuppliesHeldLoad_MissingOrAmbiguousSetupDoesNot", CompareConfirmedSetup);
        check("StudioCompare_ASquaredTip_IsNotCompared_AndSaysWhy", CompareSquaredTip);
        check("StudioTableTwin_RowsInPlotOrder_ParityCatchesMissingExtraReorderedAndRounding", TwinParity);
        check("StudioGates_P1_MetOnlyWithEveryTensionResolvedOrFlagged", P1Tensions);
        check("StudioGates_P2_MetOnlyAfterSizingOnCertifiedGeometry", P2Sizing);
        check("StudioGates_P5_ShownMetOnlyWithTableParityAndGroundedNumerals", P5Check);
        check("StudioGates_P2Shown_FollowsSizingOfTheOpenRevision", P2Shown);
        check("StudioGates_RevisedAnswer_LeavesEarlierResultsOutOfDate_DerivedFromItsTurn", RevisedAnswer);
        check("StudioGates_FR131_StiffnessTension_GrillOfferedAnsweredAndP1Rules", StiffnessTensionGrillAndP1);
        check("StudioGates_FR132_SimSetupRevise_ReopensSlotAndDerivesGatesOutOfDate", SimSetupReviseAndGates);
        check("StudioProvenance_NineFieldsInOrder_CleanCopy", Provenance);
        check("StudioCompareGates_EveryNewLine_PassesTheCopyRules", CopyLint);
    }

    private static void Must(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected {expected}, got {actual}");
    }

    // ---------------------------------------------------------------- fixture

    private const string HashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string HashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static readonly MeshGateResult PassedGate =
        new(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1.0, 1.0, [], 0.92, 0.92, false, []);

    /// <summary>A wing run of <paramref name="hash"/> at <paramref name="knots"/>, ended in <paramref name="end"/>, with these window means.</summary>
    private static StoredCfdRun Run(string hash, double knots, CfdRunState end, double cl = 0.5, double cd = 0.02, bool intact = true,
        double alpha = 2.0, double waterC = 15, bool section = false, string? runKey = null, double? salinityGPerKg = null,
        double? hRef = 0.5, string acceptedId = "a", CfdShapeDeviation? shape = null)
    {
        var t = DateTimeOffset.UnixEpoch;
        string id = Guid.NewGuid().ToString("D");
        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(id, t)];
        CfdRunState[] path = end switch
        {
            CfdRunState.Completed or CfdRunState.CompletedResidualNotMet =>
                [CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.MeshGate, CfdRunState.Solving, CfdRunState.Harvesting, end],
            CfdRunState.Failed => [CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.Failed],
            _ => [CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.MeshGate, CfdRunState.Solving],
        };
        foreach (var state in path) events = CfdRunStateMachine.AppendEvent(events, state, t);
        bool met = end == CfdRunState.Completed;
        var run = new CfdRunRecord(id, null, null, 0, runKey ?? new string('k', 64), "", "h", null, CfdCaseModels.OpenFoamPin,
            new RunInputs(acceptedId, hash, [], "e", "rule-a/1"), WaterTable.At(waterC, salinityGPerKg ?? OperatingPoints.SaltSalinityGPerKg),
            OperatingPoints.Custom(knots * DisciplinePresets.KnotsToMps, alpha, hRef), new RunReference(0.00144, 0.012, 0.12, "o", "x"), PassedGate,
            new ResidualSummary(1e-5, cl, cd, 0, 1e-4, 1e-6, 1e-3, 2e-4, 200, 0, false, met), new CfdRunResources(null, 1, 0, null, null), null, events,
            section ? new CfdSectionSummary("root", 0, 0.12, 0.012, 0, new string('0', 64), CfdCaseModels.SectionRecipe) : null, shape ?? Shape(0.01));
        return new StoredCfdRun(run, intact ? CfdRecordIntegrity.Intact : CfdRecordIntegrity.PayloadFailedCheck);
    }

    private static CfdLedger Ledger(params StoredCfdRun[] runs) => new(runs, [], []);

    private static CfdShapeDeviation Shape(double millimetres) =>
        new(WingShapeDeviation.StructuredMesher, StructuredWingMesh.Revision, true, null, [new CfdShapeRegion(WingShapeDeviation.Nose, millimetres / 1000, 0.1, 1, 0)], WingShapeDeviation.MeasureVersion);

    /// <summary>FR-200, Ruling 436: the pair of a wing solved on a squared tip is flagged with the reason and gives no difference; so is a run whose deviation is not known.</summary>
    private static void CompareSquaredTip()
    {
        StudioComparePoint Point(StoredCfdRun a, StoredCfdRun b, string hashB = HashB) => StudioRevisionCompare.Of(Ledger(a, b), "r1", HashA, "r2", hashB).Points.Single();
        var close = Point(Run(HashA, 14, CfdRunState.Completed), Run(HashB, 14, CfdRunState.Completed, cd: 0.01, shape: Shape(0.9)));
        Must(close.Flag is null && close.ComputedDelta > 0, "both within 1 mm are compared: " + close.Flag);
        var squared = Point(Run(HashA, 14, CfdRunState.Completed), Run(HashB, 14, CfdRunState.Completed, cd: 0.01, shape: Shape(4.6)));
        Equal("Not compared: r2 was solved on a squared tip, 4.6 mm from the design.", squared.Flag, "the reason names the wing");
        Equal(0.0, squared.ComputedDelta, "and there is no difference");
        var old = Run(HashB, 14, CfdRunState.Completed);
        Equal("Not compared: deviation from the design not recorded.", Point(Run(HashA, 14, CfdRunState.Completed), old with { Run = old.Run with { ShapeDeviation = null } }).Flag, "an unknown deviation");
    }

    // ---------------------------------------------------------------- item 28

    private static void CompareConvergedOnly()
    {
        var ledger = Ledger(
            Run(HashA, 12, CfdRunState.Completed, cl: 0.512, cd: 0.0185),
            Run(HashA, 12, CfdRunState.Failed),                                   // a later run without a result does not hide the converged one
            Run(HashA, 16, CfdRunState.CompletedResidualNotMet, cl: 0.4, cd: 0.02),
            Run(HashA, 20, CfdRunState.Completed, intact: false),
            Run(HashB, 12, CfdRunState.Completed, cl: 0.498, cd: 0.0172),
            Run(HashB, 16, CfdRunState.Failed),
            Run(HashB, 20, CfdRunState.Solving),
            Run(HashB, 24, CfdRunState.Completed, section: true),                 // a 2D section run is not a wing result
            Run(new string('c', 64), 28, CfdRunState.Completed));                 // another revision's run is not in this compare
        var cmp = StudioRevisionCompare.Of(ledger, "r1", HashA, "r2", HashB);
        Equal("12,16,20", string.Join(",", cmp.Points.Select(p => p.SpeedKnots)), "the points, by speed, from both revisions' wing runs only");

        var at12 = cmp.Points[0];
        Must(at12.A is { Gap: null, Cl: 0.512, Cd: 0.0185, AlphaDeg: 2.0 } && at12.B is { Gap: null, Cl: 0.498, Cd: 0.0172, AlphaDeg: 2.0 },
            $"both converged at 12 kn at the same angle: {at12}");
        Must(Math.Abs(at12.A.LiftOverDrag!.Value - 0.512 / 0.0185) < 1e-12, "L/D is the run's mean Cl over its mean Cd");

        Equal(StudioStudyCopy.GapNotConverged, cmp.Points[1].A.Gap, "r1 at 16 kn completed without meeting its criterion");
        Equal(StudioCompareCopy.GapEnded, cmp.Points[1].B.Gap, "r2 at 16 kn failed");
        Equal(StudioStudyCopy.GapDamaged, cmp.Points[2].A.Gap, "r1 at 20 kn: its record does not match");
        Equal(StudioStudyCopy.GapRunning, cmp.Points[2].B.Gap, "r2 at 20 kn is still solving");
        foreach (var p in cmp.Points.Skip(1))
            Must(p.A.Cl is null && p.A.Cd is null && p.B.Cl is null && p.B.Cd is null && p.A.LiftOverDrag is null && p.B.LiftOverDrag is null,
                $"a gap carries no number: {p}");

        var onlyA = StudioRevisionCompare.Of(Ledger(Run(HashA, 14, CfdRunState.Completed)), "r1", HashA, "r2", HashB);
        Equal(StudioStudyCopy.GapNotRun, onlyA.Points.Single().B.Gap, "a speed one revision never ran is a gap, not run yet");

        var twoWaters = StudioRevisionCompare.Of(Ledger(Run(HashA, 14, CfdRunState.Completed, waterC: 15), Run(HashB, 14, CfdRunState.Completed, waterC: 25)),
            "r1", HashA, "r2", HashB);
        Equal(2, twoWaters.Points.Count, "runs in different water are different points, never compared as one");
    }

    private static void CompareChart()
    {
        var ledger = Ledger(
            Run(HashA, 12, CfdRunState.Completed, cl: 0.5, cd: 0.02),
            Run(HashA, 16, CfdRunState.Failed),
            Run(HashA, 20, CfdRunState.Completed, cl: 0.3, cd: 0.015),
            Run(HashB, 12, CfdRunState.Completed, cl: 0.45, cd: 0.018));
        var chart = StudioRevisionCompare.Of(ledger, "r1", HashA, "r2", HashB).Chart();
        Equal(2, chart.Series.Count, "both revisions are series of one chart, so they share its axes (the locked scale)");
        Equal<string?>(null, chart.UnavailableReason, "a chart with converged points is drawn");
        var a = chart.Series[0];
        Equal(2, a.PrimarySegments.Count, "r1's line breaks at its gap: never drawn across a point without a result");
        Equal("0,2", string.Join(",", a.PrimarySegments.SelectMany(s => s.Points).Select(p => p.CaseIndex)), "r1 draws 12 and 20 kn");
        Equal("1", string.Join(",", a.Gaps.Select(g => g.CaseIndex)), "r1's gap is 16 kn");
        Equal(StudioCompareCopy.GapEnded, a.Gaps.Single().Reason, "with its reason");
        var b = chart.Series[1];
        Equal("0", string.Join(",", b.PrimarySegments.SelectMany(s => s.Points).Select(p => p.CaseIndex)), "r2 draws 12 kn only");
        Equal("1,2", string.Join(",", b.Gaps.Select(g => g.CaseIndex)), "r2's gaps are 16 and 20 kn");
        Must(chart.Series.All(s => s.PrimarySegments.SelectMany(x => x.Points).All(p => !s.Gaps.Any(g => g.CaseIndex == p.CaseIndex))),
            "no point is both drawn and a gap");

        var none = StudioRevisionCompare.Of(Ledger(Run(HashA, 12, CfdRunState.Failed)), "r1", HashA, "r2", HashB);
        Must(!none.AnyConverged, "nothing converged");
        Equal(StudioCompareCopy.NoConverged("r1", "r2"), none.Chart().UnavailableReason, "the chart says why it draws nothing");
        Equal(0, StudioRevisionCompare.Of(Ledger(), "r1", HashA, "r2", HashB).Points.Count, "no runs, no points");
    }

    /// <summary>Ruling 350 A a: a pair is one speed, one water and one stated trim (same kind, same value).</summary>
    private static void CompareByTrim()
    {
        // Fixed angles: the same speed and water at another angle is a gap, "different angle", never a compared pair.
        var fixedAngles = StudioRevisionCompare.Of(Ledger(Run(HashA, 12, CfdRunState.Completed, alpha: 2.0), Run(HashB, 12, CfdRunState.Completed, alpha: 3.0)),
            "r1", HashA, "r2", HashB);
        Equal("at 2.00°|at 3.00°", string.Join("|", fixedAngles.Points.Select(p => p.Trim.Label)), "two angles are two points");
        Must(fixedAngles.Points[0] is { A.Gap: null, B.Gap: StudioCompareCopy.GapDifferentAngle }
            && fixedAngles.Points[1] is { A.Gap: StudioCompareCopy.GapDifferentAngle, B.Gap: null },
            "each revision's angle the other did not run is a gap with that reason: " + string.Join(" | ", fixedAngles.Points));
        Must(fixedAngles.Points.All(p => p.A.Gap is not null || p.B.Gap is not null), "no point holds both revisions at two angles");

        // Held loads: compared at the equal load, each revision at its own angle; the load comes from the studies by run key.
        var a = Run(HashA, 20, CfdRunState.Completed, cl: 0.5, cd: 0.02, alpha: 2.6, runKey: new string('p', 64));
        double load = StudioRevisionCompare.WingLiftN(a.Run, 0.5);
        StoredCfdRun B(double clRatio) => Run(HashB, 20, CfdRunState.Completed, cl: 0.5 * clRatio, cd: 0.021, alpha: 3.1, runKey: new string('q', 64));
        var studies = new[] { Study(HashA, 'p', load), Study(HashB, 'q', load) };
        var held = StudioRevisionCompare.Of(Ledger(a, B(1.002)), "r1", HashA, "r2", HashB, StudioStatedTrim.FromStudies(studies));
        var point = held.Points.Single();
        Must(point is { Trim.HeldLoad: true, Flag: null, A: { Gap: null, AlphaDeg: 2.6 }, B: { Gap: null, AlphaDeg: 3.1 } },
            $"one pair at the equal load, each revision's angle beside its numbers: {point}");
        Must(point.Label.Contains(StudioCompareCopy.TrimHeld(load / GoalStateVersion.StandardGravity), StringComparison.Ordinal), "the point names the load: " + point.Label);
        Equal(2, held.Chart().Series.Sum(s => s.PrimarySegments.Count), "both revisions are drawn at the held load");

        // A run whose 3D lift is more than 0.5 % off its load flags the pair: no line, the reason in place of its values.
        var off = B(1.01);
        var missed = StudioRevisionCompare.Of(Ledger(a, off), "r1", HashA, "r2", HashB, StudioStatedTrim.FromStudies(studies));
        var flagged = missed.Points.Single();
        double stated = StudioStatedTrim.Load(load).Value;
        Equal<string?>(StudioCompareCopy.LoadMissed([("r2", 100 * (StudioRevisionCompare.WingLiftN(off.Run, off.Run.ResidualSummary!.ClWindowMean) - stated) / stated)]), flagged.Flag,
            "the pair is flagged, naming only the run off its load");
        var chart = missed.Chart();
        Must(chart.Series.All(s => s.PrimarySegments.Count == 0 && s.Gaps.Single().Reason == flagged.Flag), "a flagged pair is never drawn as compared");
        Must(!missed.AnyConverged, "a flagged pair is not a compared result");

        // Without a study, a run states its own angle: two held-load runs at different angles are not paired by guess.
        var unstated = StudioRevisionCompare.Of(Ledger(a, B(1.0)), "r1", HashA, "r2", HashB);
        Equal(2, unstated.Points.Count, "no study, no load: each run is its own fixed angle");
    }

    /// <summary>A study of <paramref name="hash"/> with one held-load case at 20 kn whose run key is <paramref name="key"/> repeated.</summary>
    private static StudioStudyRecord Study(string hash, char key, double loadN)
    {
        var c = new SweepCase(0, "", "20 kn", 20 * DisciplinePresets.KnotsToMps, 0.45, DisciplinePresets.RootLeadingEdgeDatum,
            DisciplinePresets.StandardAtmospherePa, null, loadN);
        var solved = new SolvedAlphaRecord(2.6, 2.0, 3.0, 2, 3, "lattice secant");
        var definition = new StudioStudyDefinition(StudioStudyDefinition.CurrentSchema, Guid.NewGuid().ToString("D"), DateTimeOffset.UnixEpoch,
            StudioStudyDefinition.SpeedSweep, new SweepDesignRef(Guid.NewGuid().ToString("D"), hash), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg),
            0.4, [], false, false, [new StudioStudyCase(c, solved, new string(key, 64))]);
        return new StudioStudyRecord(definition, []);
    }

    // ---------------------------------------------------------------- item 16

    private static void TwinParity()
    {
        var model = new ChartModel("section-cp", "Pressure", [new ChartPlot("Pressure", "x/c", "Cp", true,
            [
                new ChartSeries("CFD upper", [new ChartPoint(0.0, -0.81234), new ChartPoint(0.5, -0.4)], false, "none", 0),
                new ChartSeries("Local upper", [new ChartPoint(0.0, -0.79), new ChartPoint(0.5, -0.38)], true, "none", 1),
            ], [new ChartMarker("Cp min", 0.0, -0.81234)])], "legend", "label");
        var twin = StudioTableTwin.Of(model);
        Equal("CFD upper 0 -0.8123|CFD upper 0.5 -0.4|Local upper 0 -0.79|Local upper 0.5 -0.38|Marker · Cp min 0 -0.8123",
            string.Join("|", twin.Rows.Select(r => $"{r.Series} {r.X} {r.Y}")), "rows in the plot's order, one rounding");
        Equal(0, StudioTableTwin.Mismatches(twin, twin.Rows).Count, "the same rows agree");

        var rows = twin.Rows.ToList();
        Must(StudioTableTwin.Mismatches(twin, rows.Take(4).ToArray()).Count > 0, "a missing row is found");
        Must(StudioTableTwin.Mismatches(twin, [.. rows, rows[0]]).Count > 0, "an extra row is found");
        Must(StudioTableTwin.Mismatches(twin, [rows[1], rows[0], .. rows.Skip(2)]).Count > 0, "a reordered row is found");
        Must(StudioTableTwin.Mismatches(twin, [rows[0] with { Y = "-0.812" }, .. rows.Skip(1)]).Count > 0, "a value written to another rounding is found");
        Must(StudioTableTwin.Mismatches(twin, [rows[0] with { Y = "-0.8124" }, .. rows.Skip(1)]).Count > 0, "a different number is found");

        var chart = StudioRevisionCompare.Of(Ledger(Run(HashA, 12, CfdRunState.Completed, cl: 0.5, cd: 0.02), Run(HashA, 16, CfdRunState.Failed),
            Run(HashA, 20, CfdRunState.Completed, cl: 0.3, cd: 0.015)), "r1", HashA, "r2", HashB).Chart();
        var curve = StudioTableTwin.Of("compare", chart);
        Equal("r1 12 25|r1 16 No result: ended without a result|r1 20 20|r2 12 No result: not run yet|r2 16 No result: not run yet|r2 20 No result: not run yet",
            string.Join("|", curve.Rows.Select(r => $"{r.Series} {r.X} {r.Y}")), "a curve's rows: each series by point, a gap's reason in place of its value");
        Must(StudioTableTwin.Text([twin, curve]).Contains("-0.8123", StringComparison.Ordinal), "the table text holds the values as written");
    }

    // ---------------------------------------------------------------- item 29

    private const string ThinWoven = """
        foilreq "2.0" {
          brief { discipline: wingfoil-surf; skill: advanced; }
          rider { mass: 90 kg @stated; }
          water { kind: salt @defaulted; temp: 15 C @defaulted; depth_ref: 0.45 m @stated; }
          envelope {
            max_span: <= 920 mm hard @stated;
            target_area: ~ 830 cm2 soft(0.8) @stated;
            target_ar: ~ 10.2 soft(0.85) @stated;
            root_tc: ~ 8.5 % soft(0.7) @stated;
          }
          stiffness {
            construction: monolithic_spar @stated;
            laminate: woven-carbon-70 @stated;
            fiber_bias_deg: 0 deg @stated;
            max_tip_deflection: <= 2.0 % hard @stated;
            load_factor: 1.0 @stated;
            scope: "sizing-only-not-structural-signoff";
          }
          objectives { takeoff_speed: <= 10.8 kn high @stated; cavitation_ceiling: >= 25 kn hard @stated; }
        OPEN
        }
        """;

    private static FoilReq2Document Brief(string text)
    {
        var parsed = FoilReq2Parser.Parse(text);
        Must(parsed.IsValid && parsed.Document is not null, "fixture brief parses: " + parsed.ErrorMessage);
        return parsed.Document!;
    }

    private static void P1Tensions()
    {
        var open = Brief(ThinWoven.Replace("OPEN", ""));
        Must(FoilReq2Validator.Validate(open).Findings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode), "fixture raises the stiffness tension");
        var (status, summary) = StudioGateRules.P1(open);
        Equal(StudioProofStatus.Clarifying, status, "an open tension keeps P1 from being met");
        Equal(StudioGateCopy.P1TensionOpen("stiffness"), summary, "and names it");

        // FR-131 (Ruling 350 A(b)): without an explicit answer/skip on stiffness_tension, P1 stays unmet; an unrelated or ungiven @skipped never satisfies it.
        var unrelatedFlag = Brief(ThinWoven.Replace("OPEN", "  open_questions { other_flag: \"Keep it\" @skipped; }"));
        Equal((StudioProofStatus.Clarifying, StudioGateCopy.P1TensionOpen("stiffness")), StudioGateRules.P1(unrelatedFlag),
            "an unrelated skipped flag never meets stiffness P1");

        var stillOpen = Brief(ThinWoven.Replace("OPEN", "  open_questions { stiffness_tension: \"Keep the woven laminate\" @open; }"));
        Equal(StudioProofStatus.Clarifying, StudioGateRules.P1(stillOpen).Status, "an open question that was not skipped is not a flag");

        var falseResolved = Brief(ThinWoven.Replace("OPEN", "  open_questions { stiffness_tension: \"Claimed resolved\" @resolved; }"));
        Equal(StudioProofStatus.Clarifying, StudioGateRules.P1(falseResolved).Status, "marking @resolved without resolving the tension keeps P1 unmet");

        // Designer flags stiffness_tension explicitly in the grill -> recorded as @skipped and P1 is met as flagged.
        var flaggedByDesigner = StudioOrchestrator.ResolveFoilReqQuestion(
            open,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessKeepFlaggedOptionId);
        Equal((StudioProofStatus.Met, StudioGateCopy.P1MetFlagged(1)), StudioGateRules.P1(flaggedByDesigner),
            "answering stiffness_tension in the grill with the flag option meets P1 as flagged");

        var resolved = Brief(ThinWoven.Replace("OPEN", "").Replace("woven-carbon-70", "ud-hm-carbon-175").Replace("root_tc: ~ 8.5 %", "root_tc: ~ 12.0 %"));
        Must(!FoilReq2Validator.Validate(resolved).Findings.Any(f => StudioGateRules.Tensions.ContainsKey(f.Code)), "fixture: the stiffer brief has no tension");
        Equal((StudioProofStatus.Met, StudioGateCopy.P1Met), StudioGateRules.P1(resolved), "a resolved tension meets P1");

        string PhysicsText(string open) => ThinWoven.Replace("OPEN", open).Replace("woven-carbon-70", "ud-hm-carbon-175")
            .Replace("root_tc: ~ 8.5 %", "root_tc: ~ 12.0 %").Replace("target_area: ~ 830 cm2", "target_area: ~ 400 cm2")
            .Replace("takeoff_speed: <= 10.8 kn", "takeoff_speed: <= 7.0 kn");
        FoilReq2Document Physics(string open) => Brief(PhysicsText(open));
        var physics = Physics("");
        Must(FoilReq2Validator.Validate(physics).Findings.Any(f => f.Code == CfdWorkbench.Core.Notebook.FoilReqValidator.PhysicsTensionCode),
            "fixture raises the takeoff lift tension");
        Equal(StudioGateCopy.P1TensionOpen("takeoff lift and stiffness"), StudioGateRules.P1(physics).Summary, "both tensions are named");
        // The takeoff lift question is the grill's: its skip is the designer's flag, and only the stiffness tension stays open.
        var liftFlagged = Physics($"  open_questions {{ {CfdWorkbench.Core.Notebook.GrillTreeEngine.Q2PhysicsTensionId}: \"Keep the area\" @skipped; }}");
        Equal((StudioProofStatus.Clarifying, StudioGateCopy.P1TensionOpen("stiffness")), StudioGateRules.P1(liftFlagged),
            "the designer's flag keeps its tension as flagged; the other stays open");
        var bothFlagged = StudioOrchestrator.ResolveFoilReqQuestion(
            liftFlagged,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessKeepFlaggedOptionId);
        Equal((StudioProofStatus.Met, StudioGateCopy.P1MetFlagged(2)), StudioGateRules.P1(bothFlagged),
            "flagging both tensions in the grill meets P1 and counts both");

        // Only the takeoff lift tension: without a stiffness block there is no stiffness estimate, so no stiffness tension.
        static string NoStiffness(string text)
        {
            int at = text.IndexOf("  stiffness {", StringComparison.Ordinal);
            return text.Remove(at, text.IndexOf('}', at) + 1 - at);
        }
        string skipLift = $"  open_questions {{ {CfdWorkbench.Core.Notebook.GrillTreeEngine.Q2PhysicsTensionId}: \"Keep the area\" @skipped; }}";
        var liftOnly = Brief(NoStiffness(PhysicsText("")));
        var liftOnlyFindings = FoilReq2Validator.Validate(liftOnly).Findings;
        Must(liftOnlyFindings.Any(f => f.Code == CfdWorkbench.Core.Notebook.FoilReqValidator.PhysicsTensionCode)
            && !liftOnlyFindings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode), "fixture: only the takeoff lift tension");
        Equal((StudioProofStatus.Clarifying, StudioGateCopy.P1TensionOpen("takeoff lift")), StudioGateRules.P1(liftOnly), "the open tension is named");
        Equal((StudioProofStatus.Met, StudioGateCopy.P1MetFlagged(1)), StudioGateRules.P1(Brief(NoStiffness(PhysicsText(skipLift)))),
            "the designer's flag on the only tension meets P1 and says so");
    }

    private static void P2Sizing()
    {
        Equal((StudioProofStatus.Refused, StudioGateCopy.P2NotCertified), StudioGateRules.P2(false, true), "geometry that failed its checks");
        Equal((StudioProofStatus.Clarifying, StudioProofLedger.P2SizingNotRun), StudioGateRules.P2(true, false), "certified, sizing not run");
        Equal((StudioProofStatus.Met, StudioGateCopy.P2Met), StudioGateRules.P2(true, true), "certified and sized");
    }

    // ---------------------------------------------------------------- item 16's P5 check

    private static void P5Check()
    {
        var now = DateTimeOffset.UnixEpoch;
        StudioProofGateFact Fact(string id) => new(Guid.NewGuid().ToString("D"), id, StudioProofStatus.Met, now, "met", SurfaceHash: HashA);
        var record = new StudioSessionRecord(Guid.NewGuid().ToString("D"), "t", now, [], [], [],
            [.. StudioProofGateIds.Ordered.Select(Fact)], "");
        var met = StudioProofLedger.EvaluateGates(record, HashA, hasCertifiedGeometry: true);
        Must(met.AllMet, "fixture: all five met");

        Must(ReferenceEquals(met, StudioGateRules.WithP5Check(met, [], [])), "parity and grounded numerals: the state is unchanged");
        var differs = StudioGateRules.WithP5Check(met, ["row 1 differs"], []);
        var p5 = differs.Gates.Single(g => g.GateId == StudioProofGateIds.P5);
        Must(p5 is { Status: StudioProofStatus.Clarifying, Summary: StudioGateCopy.P5TableDiffers }, $"a table that differs holds P5: {p5}");
        Must(!differs.AllMet && differs.Headline == "4 of 5 proof gates settled", "and the headline counts it: " + differs.Headline);
        var ungrounded = StudioGateRules.WithP5Check(met, [], ["31.4"]);
        Equal(StudioGateCopy.P5Ungrounded(["31.4"]), ungrounded.Gates.Single(g => g.GateId == StudioProofGateIds.P5).Summary, "an ungrounded numeral holds P5 and is named");

        var refused = StudioProofLedger.EvaluateGates(record with { ProofFacts = [.. record.ProofFacts.Take(4)] }, HashA, true);
        Must(ReferenceEquals(refused, StudioGateRules.WithP5Check(refused, ["x"], ["1"])), "a P5 that is not met is left as it is");
    }

    private static StudioSessionRecord AllMet(DateTimeOffset at) => new(Guid.NewGuid().ToString("D"), "t", at, [], [], [],
        [.. StudioProofGateIds.Ordered.Select(id => new StudioProofGateFact(Guid.NewGuid().ToString("D"), id, StudioProofStatus.Met, at, "met", SurfaceHash: HashA))], "");

    private static void P2Shown()
    {
        var state = StudioProofLedger.EvaluateGates(AllMet(DateTimeOffset.UnixEpoch), HashA, hasCertifiedGeometry: true);
        StudioProofGateState P2(StudioProofState s) => s.Gates.Single(g => g.GateId == StudioProofGateIds.P2);
        Equal(StudioProofStatus.Clarifying, P2(StudioGateRules.WithP2(state, true, false)).Status, "a stored met P2 is not shown met before sizing ran");
        Equal(StudioProofStatus.Met, P2(StudioGateRules.WithP2(state, true, true)).Status, "met once sized");
        Equal(StudioProofStatus.Refused, P2(StudioGateRules.WithP2(state, false, true)).Status, "refused without certified geometry");
        Equal("4 of 5 proof gates settled", StudioGateRules.WithP2(state, true, false).Headline, "the headline counts the shown P2");
        var none = StudioProofLedger.EvaluateGates(null, null, false);
        Must(ReferenceEquals(none, StudioGateRules.WithP2(none, true, true)), "no foil open: nothing to derive");
    }

    private static void RevisedAnswer()
    {
        var t0 = DateTimeOffset.UnixEpoch;
        var record = AllMet(t0);
        StudioTurnRecord Turn(string kind, DateTimeOffset at) =>
            new(Guid.NewGuid().ToString("D"), at, kind, null, null, null, null, null, ["x"]);
        StudioProofStatus Gate(StudioProofState s, string id) => s.Gates.Single(g => g.GateId == id).Status;
        var state = StudioProofLedger.EvaluateGates(record, HashA, true);

        Must(ReferenceEquals(state, StudioGateRules.WithRevisedAnswers(state, record with { Turns = [Turn("grill-choice", t0.AddMinutes(1))] })),
            "a first answer revises nothing");
        var revised = StudioGateRules.WithRevisedAnswers(state, record with { Turns = [Turn(StudioGateRules.RevisedAnswerTurnKind, t0.AddMinutes(1))] });
        foreach (string id in new[] { StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
            Equal(StudioProofStatus.OutOfDate, Gate(revised, id), id + " before the revised answer");
        Equal(StudioProofStatus.Met, Gate(revised, StudioProofGateIds.P1), "P1 is the brief itself");
        Must(revised.AnyOutOfDate, "the headline says out of date: " + revised.Headline);

        var newer = record with
        {
            Turns = [Turn(StudioGateRules.RevisedAnswerTurnKind, t0.AddMinutes(1))],
            ProofFacts = [.. record.ProofFacts, new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P3, StudioProofStatus.Met, t0.AddMinutes(2), "met", SurfaceHash: HashA)],
        };
        Equal(StudioProofStatus.Met, Gate(StudioGateRules.WithRevisedAnswers(StudioProofLedger.EvaluateGates(newer, HashA, true), newer), StudioProofGateIds.P3),
            "a setup confirmed after the revision is current");
    }

    private static void StiffnessTensionGrillAndP1()
    {
        var open = Brief(ThinWoven.Replace("OPEN", "")
            .Replace("cavitation_ceiling: >= 25 kn hard @stated;", "cavitation_ceiling: >= 25 kn hard @stated; drop_speed: >= 24 kn high @stated;"));
        Equal(StudioProofStatus.Clarifying, StudioGateRules.P1(open).Status, "unanswered stiffness tension leaves P1 unmet");

        var q = StudioOrchestrator.NextFoilReqQuestion(open, []);
        Must(q is not null && q.QuestionId == CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
            $"expected grill to offer 'stiffness_tension', got '{q?.QuestionId ?? "<null>"}'");
        Must(q!.Options.Count == 3, $"expected 3 stiffness options (upgrade, relax, keep-flagged), got {q.Options.Count}");
        Must(StudioNarrativeBuilder.IsCopyClean(q.Prompt + " " + string.Join(" ", q.Options.Select(o => o.Label)), out string? bad),
            $"stiffness grill copy must be clean: {bad}");

        // Answering with the flag option records @skipped and meets P1 as flagged.
        var flagged = StudioOrchestrator.ResolveFoilReqQuestion(open, q.QuestionId, CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessKeepFlaggedOptionId);
        Equal((StudioProofStatus.Met, StudioGateCopy.P1MetFlagged(1)), StudioGateRules.P1(flagged), "flagging in grill meets P1");
        Must(StudioOrchestrator.NextFoilReqQuestion(flagged, []) is null, "flagged stiffness question is no longer active");

        // Reopening flips it back to @open so P1 is unmet again and the question returns.
        var reopened = StudioOrchestrator.ReopenFoilReqQuestion(flagged, q.QuestionId);
        Equal(StudioProofStatus.Clarifying, StudioGateRules.P1(reopened).Status, "reopened stiffness tension leaves P1 unmet");
        Equal(CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId, StudioOrchestrator.NextFoilReqQuestion(reopened, [])?.QuestionId, "reopened question offered again");

        // Answering with upgrade or relax resolves the tension so P1 is met with zero flags.
        var upgraded = StudioOrchestrator.ResolveFoilReqQuestion(reopened, q.QuestionId, CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessUpgradeLayupOptionId);
        Equal((StudioProofStatus.Met, StudioGateCopy.P1Met), StudioGateRules.P1(upgraded), "upgrade option resolves tension and meets P1");
        var relaxed = StudioOrchestrator.ResolveFoilReqQuestion(reopened, q.QuestionId, CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessRelaxTargetOptionId);
        Equal((StudioProofStatus.Met, StudioGateCopy.P1Met), StudioGateRules.P1(relaxed), "relax option resolves tension and meets P1");
    }

    private static void SimSetupReviseAndGates()
    {
        // 1. Slot detection and selective slot reopening preserve unrelated answers.
        var step = StudioOrchestrator.StartSimReqGrill("r1", HashA);
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "15 kn");
        Equal("speed", string.Join(",", step.AnsweredSlots ?? []), "speed slot detected");
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "at 3 degrees");
        Equal("trim", string.Join(",", step.AnsweredSlots ?? []), "trim slot detected");
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "45 cm deep");
        Equal("depth", string.Join(",", step.AnsweredSlots ?? []), "depth slot detected");
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "salt water at 15 C");
        Equal("water", string.Join(",", step.AnsweredSlots ?? []), "water slot detected");
        Must(step.Ready && step.Document is not null, "setup ready after all 4 slots");

        // Reopen only speed: trim, depth, and water stay intact.
        var reopenedSpeed = StudioOrchestrator.ReopenSimReqSlots(step.Draft, ["speed"]);
        Must(!reopenedSpeed.Ready && reopenedSpeed.MissingSlot == "speed", "reopened speed asks for speed again");
        Must(reopenedSpeed.Draft.Trims.Count == 1 && reopenedSpeed.Draft.Depth is not null && reopenedSpeed.Draft.WaterKind is not null,
            "unrelated sim-setup slots stay preserved when revising speed");
        var reanswered = StudioOrchestrator.AnswerSimReq(reopenedSpeed.Draft, "20 kn");
        Must(reanswered.Ready && reanswered.Document!.Scenarios[0].Speed.Value == 20.0,
            "answering the revised speed immediately makes the setup ready with the new speed");

        // DraftFromSimReq reconstructs a persisted setup so it can be revised after reload.
        var reconstructed = StudioOrchestrator.ReopenSimReqSlots(StudioOrchestrator.DraftFromSimReq(step.Document!), ["water"]);
        Must(!reconstructed.Ready && reconstructed.MissingSlot == "water" && reconstructed.Draft.Speeds.Count == 1,
            "reconstructed draft reopens water while keeping speed");

        // 2. Derived gate staleness (DM7): sim-revise marks P3..P5 OutOfDate and leaves P1..P2 Met.
        var t0 = DateTimeOffset.UnixEpoch;
        var record = AllMet(t0);
        var state = StudioProofLedger.EvaluateGates(record, HashA, true);
        var simReviseTurn = new StudioTurnRecord(Guid.NewGuid().ToString("D"), t0.AddMinutes(1), StudioGateRules.RevisedSimAnswerTurnKind, null, null, null, null, null, ["Revise: 15 kn"]);
        var revised = StudioGateRules.WithRevisedAnswers(state, record with { Turns = [simReviseTurn] });
        foreach (string id in new[] { StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
        {
            var g = revised.Gates.Single(x => x.GateId == id);
            Equal(StudioProofStatus.OutOfDate, g.Status, $"{id} must be derived OutOfDate after sim-revise");
            Equal(StudioGateCopy.OutOfDateAfterSimRevision, g.Summary, $"{id} names sim-setup revision");
        }
        Equal(StudioProofStatus.Met, revised.Gates.Single(g => g.GateId == StudioProofGateIds.P1).Status, "P1 is not fed by sim-setup");
        Equal(StudioProofStatus.Met, revised.Gates.Single(g => g.GateId == StudioProofGateIds.P2).Status, "P2 is not fed by sim-setup");

        // Re-confirming P3 after sim-revise restores P3 to Met while P4/P5 remain OutOfDate until re-solved.
        var reconfirmed = record with
        {
            Turns = [simReviseTurn],
            ProofFacts = [.. record.ProofFacts, new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P3, StudioProofStatus.Met, t0.AddMinutes(2), "confirmed", SurfaceHash: HashA)],
        };
        var afterConfirm = StudioGateRules.WithRevisedAnswers(StudioProofLedger.EvaluateGates(reconfirmed, HashA, true), reconfirmed);
        Equal(StudioProofStatus.Met, afterConfirm.Gates.Single(g => g.GateId == StudioProofGateIds.P3).Status, "P3 confirmed after sim-revise is current");
        Equal(StudioProofStatus.OutOfDate, afterConfirm.Gates.Single(g => g.GateId == StudioProofGateIds.P4).Status, "P4 from before sim-revise stays out of date");
        Equal(StudioProofStatus.OutOfDate, afterConfirm.Gates.Single(g => g.GateId == StudioProofGateIds.P5).Status, "P5 from before sim-revise stays out of date");
    }

    private static void Provenance()
    {
        var p = new FlowArtifactProvenance(new string('1', 36), new string('2', 36), HashA, HashB, "1240", "OpenFOAM v2512", "kOmegaSST",
            18 * DisciplinePresets.KnotsToMps, 2.25, 1025.9, 1704, 0.45, false);
        var lines = StudioProvenanceText.Lines(p);
        Equal(9, lines.Count, "nine fields");
        Equal("Run 11111111|Revision 22222222|Surface aaaaaaaaaaaa|Mesh bbbbbbbbbbbb|Written at time 1240|Solver OpenFOAM v2512|Turbulence model kOmegaSST",
            string.Join("|", lines.Take(7)), "in order");
        Equal("Speed 18.0 kn at 2.25°", lines[7], "the operating point");
        Equal("Water 1025.9 kg/m³, vapour pressure 1704 Pa, depth 0.45 m", lines[8], "the water");
        Must(StudioProvenanceText.Lines(p with { IsInSituCheckpoint = true, DepthRefMeters = null }) is var c && c[4].Contains("checkpoint", StringComparison.Ordinal)
            && c[8].EndsWith("not set", StringComparison.Ordinal), "a checkpoint and an unset depth say so");
        foreach (string line in lines) Must(StudioNarrativeBuilder.IsCopyClean(line, out string? why), $"copy rule: {line} ({why})");
    }

    private static void CopyLint()
    {
        string[] lines =
        [
            StudioCompareCopy.GapEnded, StudioCompareCopy.ChartTitle("r1", "r2"), StudioCompareCopy.ChartNote("r1", "r2"),
            StudioCompareCopy.NoConverged("r1", "r2"), StudioTableTwin.NoResult + "x",
            StudioCompareCopy.GapDifferentAngle, StudioCompareCopy.LoadMissed([("r1", 1.04), ("r2", -0.7)]), StudioCompareCopy.TrimAngle(2.5),
            StudioCompareCopy.TrimHeld(80),
            StudioCompareCopy.GapDifferentWater, StudioCompareCopy.AmbiguousSetup,
            StudioCompareCopy.WaterName(0), StudioCompareCopy.WaterName(OperatingPoints.SaltSalinityGPerKg), StudioCompareCopy.WaterName(10),
            StudioCompareCopy.DepthUnused(null), StudioCompareCopy.DepthUnused(0.45),
            StudioGateCopy.P1BriefError, StudioGateCopy.P1TensionOpen("stiffness"), StudioGateCopy.P1TensionOpen("takeoff lift and stiffness"), StudioGateCopy.P1Met, StudioGateCopy.P1MetFlagged(1),
            StudioGateCopy.P1MetFlagged(2), StudioGateCopy.P2Met, StudioProofLedger.P2SizingNotRun, StudioGateCopy.P2NotCertified,
            StudioGateCopy.P5TableDiffers, StudioGateCopy.P5Ungrounded(["1.5"]), StudioGateCopy.OutOfDateAfterRevision, StudioGateCopy.OutOfDateAfterSimRevision,
        ];
        foreach (string line in lines)
            Must(StudioNarrativeBuilder.IsCopyClean(line, out string? why), $"copy rule: '{line}' ({why})");
    }

    /// <summary>Fresh and salt are different water. A shared label is not a shared point. Depth is written and is not part of the match.</summary>
    private static void CompareWaterIdentity()
    {
        var salt = Run(HashA, 18, CfdRunState.Completed, cl: 0.50);
        var fresh = Run(HashA, 18, CfdRunState.Completed, cl: 0.80, salinityGPerKg: 0);
        var both = StudioRevisionCompare.Of(Ledger(salt, fresh), "r1", HashA, "r2", HashB);
        Equal(2, both.Points.Count, "a later fresh run does not replace the salt run");
        Must(both.Points.Any(p => p.Label.Contains("salt", StringComparison.Ordinal) && p.A.Cl == 0.50)
            && both.Points.Any(p => p.Label.Contains("fresh", StringComparison.Ordinal) && p.A.Cl == 0.80),
            "both water records stay, each with its own lift: " + string.Join(" | ", both.Points));
        Equal(2, both.Chart().Series[0].PrimarySegments.Count, "the chart breaks where the water changes");

        var other = StudioRevisionCompare.Of(Ledger(
            Run(HashA, 14, CfdRunState.Completed, cl: 0.4),
            Run(HashB, 14, CfdRunState.Completed, cl: 0.6, salinityGPerKg: 0)), "r1", HashA, "r2", HashB);
        Equal(2, other.Points.Count, "fresh and salt are two points");
        Must(other.Points.All(p => p.ComputedDelta == 0 && (p.A.Gap == StudioCompareCopy.GapDifferentWater || p.B.Gap == StudioCompareCopy.GapDifferentWater)),
            "unlike water is a labeled gap and the delta is zero: " + string.Join(" | ", other.Points));

        var near = StudioRevisionCompare.Of(Ledger(
            Run(HashA, 12.141, CfdRunState.Completed, cl: 0.41),
            Run(HashA, 12.149, CfdRunState.Completed, cl: 0.42)), "r1", HashA, "r2", HashB);
        Equal(2, near.Points.Count, "two speeds that round to one label stay two points");
        Equal(near.Points[0].DisplayKnots, near.Points[1].DisplayKnots, "the label rounds both to the same tenth: " + near.Points[0].Label);
        Must(near.Points[0].SpeedKnots != near.Points[1].SpeedKnots, "the match keeps the hundredth");
        Must(near.Points.All(p => p.Label.Contains("12.1 kn", StringComparison.Ordinal)), "the shared label is 12.1 kn: " + near.Points[0].Label);

        var deep = StudioRevisionCompare.Of(Ledger(
            Run(HashA, 16, CfdRunState.Completed, hRef: 0.30),
            Run(HashB, 16, CfdRunState.Completed, hRef: 0.70)), "r1", HashA, "r2", HashB);
        var one = deep.Points.Single();
        Must(one.A.Gap is null && one.B.Gap is null, "different reference depths are still one point");
        Must(one.Label.Contains(StudioCompareCopy.DepthUnused(0.30), StringComparison.Ordinal)
            && !one.Label.Contains("0.70", StringComparison.Ordinal),
            "the label keeps one depth and says the half wing does not use it: " + one.Label);
        var unset = StudioRevisionCompare.Of(Ledger(Run(HashA, 16, CfdRunState.Completed, hRef: null), Run(HashB, 16, CfdRunState.Completed, hRef: null)),
            "r1", HashA, "r2", HashB);
        Must(unset.Points.Single().Label.Contains(StudioCompareCopy.DepthUnused(null), StringComparison.Ordinal), "an unset depth says it is not set");
        foreach (var point in both.Points.Concat(other.Points).Concat(near.Points).Concat(deep.Points).Concat(unset.Points))
            Must(StudioNarrativeBuilder.IsCopyClean(point.Label, out string? why), $"copy rule: '{point.Label}' ({why})");
    }

    /// <summary>A confirmed single setup lends its held load only when the link is unique. 1,005 N on 1,000 N is inside the band. 1,005.1 N is not.</summary>
    private static void CompareConfirmedSetup()
    {
        var onLoadA = AtLift(HashA, 2.6, 1000);
        var onLoadB = AtLift(HashB, 3.1, 1000);
        var paired = CompareWithSetup(onLoadA, onLoadB, "hold_load(1000 N)", confirmed: true, linkRuns: true);
        var held = paired.Points.Single(p => p.Trim.HeldLoad);
        Must(held is { Flag: null, A.AlphaDeg: 2.6, B.AlphaDeg: 3.1, A.Gap: null, B.Gap: null },
            "the confirmed load pairs both angles: " + held);
        var angles = paired.Points.Where(p => !p.Trim.HeldLoad).ToArray();
        Equal(2, angles.Length, "each run also keeps the angle it reached");
        Must(angles.All(p => p.A.Gap is not null || p.B.Gap is not null), "different fixed angles stay a gap");

        var inside = CompareWithSetup(onLoadA, AtLift(HashB, 3.1, 1005), "hold_load(1000 N)", confirmed: true, linkRuns: true);
        Must(inside.Points.Single(p => p.Trim.HeldLoad).Flag is null, "1,005 N on 1,000 N is not flagged");
        var outside = CompareWithSetup(onLoadA, AtLift(HashB, 3.1, 1005.1), "hold_load(1000 N)", confirmed: true, linkRuns: true);
        Must(outside.Points.Single(p => p.Trim.HeldLoad).Flag is not null, "1,005.1 N on 1,000 N is flagged: " + outside.Points.Single(p => p.Trim.HeldLoad).Flag);

        var missing = CompareWithSetup(onLoadA, onLoadB, "hold_load(1000 N)", confirmed: true, linkRuns: false);
        Must(missing.Points.All(p => !p.Trim.HeldLoad), "a setup with no turn does not lend a load");
        var unconfirmed = CompareWithSetup(onLoadA, onLoadB, "hold_load(1000 N)", confirmed: false, linkRuns: true);
        Must(unconfirmed.Points.All(p => !p.Trim.HeldLoad), "an unconfirmed setup does not lend a load");

        var wrongAngle = CompareWithSetup(Run(HashA, 20, CfdRunState.Completed, alpha: 2), Run(HashB, 20, CfdRunState.Completed, alpha: 3),
            "fixed_alpha(4.50 deg)", confirmed: true, linkRuns: true);
        Must(wrongAngle.Points.All(p => !p.Trim.Label.Contains("4.50", StringComparison.Ordinal)),
            "a fixed angle attaches only when the run reached it");

        var ambiguous = AmbiguousPair();
        Must(ambiguous.Points.All(p => !p.Trim.HeldLoad && p.Note == StudioCompareCopy.AmbiguousSetup),
            "an accepted id that fits two runs lends nothing and says so: " + string.Join(" | ", ambiguous.Points.Select(p => p.Note)));
    }

    private static StoredCfdRun AtLift(string hash, double alpha, double liftN)
    {
        var probe = Run(hash, 20, CfdRunState.Completed, cl: 1, alpha: alpha);
        double cl = liftN / StudioRevisionCompare.WingLiftN(probe.Run, 1);
        var run = Run(hash, 20, CfdRunState.Completed, cl: cl, alpha: alpha);
        double got = StudioRevisionCompare.WingLiftN(run.Run, run.Run.ResidualSummary!.ClWindowMean);
        Must(Math.Round(got, 1, MidpointRounding.AwayFromZero) == Math.Round(liftN, 1, MidpointRounding.AwayFromZero),
            $"lift {got} did not round to {liftN}");
        return run;
    }

    private static StudioRevisionComparison CompareWithSetup(StoredCfdRun a, StoredCfdRun b, string trim, bool confirmed, bool linkRuns)
    {
        var setup = SetupRecord("sim-1", HashA, trim, confirmed);
        StudioTurnRecord[] turns = linkRuns
            ? [Turn("sim-1", a.Run), Turn("sim-1", b.Run)]
            : [];
        var sources = StudioStatedTrim.FromStudiesAndConfirmedSetups([], [setup], turns, [a.Run, b.Run]);
        return StudioRevisionCompare.Of(Ledger(a, b), "r1", HashA, "r2", HashB, sources.TrimsOf, sources.AmbiguousRunIds);
    }

    private static StudioRevisionComparison AmbiguousPair()
    {
        var a = Run(HashA, 20, CfdRunState.Completed, alpha: 2.0, acceptedId: "shared");
        var b = Run(HashB, 20, CfdRunState.Completed, alpha: 3.0, acceptedId: "shared");
        var setup = SetupRecord("sim-amb", HashA, "hold_load(1000 N)", confirmed: true);
        var turn = new StudioTurnRecord("t-amb", DateTimeOffset.UnixEpoch, "solve", null, "sim-amb", "shared", null, null, ["solved"]);
        var sources = StudioStatedTrim.FromStudiesAndConfirmedSetups([], [setup], [turn], [a.Run, b.Run]);
        return StudioRevisionCompare.Of(Ledger(a, b), "r1", HashA, "r2", HashB, sources.TrimsOf, sources.AmbiguousRunIds);
    }

    private static SimReqVersionRecord SetupRecord(string simId, string surfaceHash, string trim, bool confirmed)
    {
        string dsl = $$"""
            simreq "1.0" {
              target { revision: r1; surface_hash: "{{surfaceHash}}"; }
              scenarios {
                point p1 {
                  intent: "one solve";
                  speed: 20 kn @stated;
                  trim: {{trim}} @stated;
                  depth_ref: 0.45 m @stated;
                }
              }
              physics {
                regime: steady_rans_SpalartAllmaras;
                water: ittc_seawater(15 C);
                cavitation_mode: single_phase_cp_screen;
              }
              verification {
                mesher: structured @defaulted;
                density: standard @defaulted;
                yplus_p95_max: 1.0;
                cl_half_band: 0.001;
                cd_half_band: 0.0002;
                max_iterations: 2000;
              }
              execution {
                pressure_arm: cpu_gamg @defaulted;
                in_situ_interval: 500;
                est_wall_minutes: 18;
              }
            }
            """;
        var parsed = SimReqParser.Parse(dsl);
        Must(parsed.IsValid && parsed.Document is not null, parsed.ErrorMessage ?? "the setup did not parse");
        return new SimReqVersionRecord(simId, "s1", "r1", surfaceHash, DateTimeOffset.UnixEpoch, [dsl], "hash", confirmed);
    }

    private static StudioTurnRecord Turn(string simId, CfdRunRecord run) =>
        new(run.RunId, DateTimeOffset.UnixEpoch, "solve", null, simId, run.Inputs.AcceptedId, run.Inputs.SurfaceHash, run.RunId, ["solved"]);
}
