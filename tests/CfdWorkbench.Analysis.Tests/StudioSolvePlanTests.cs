using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>What a confirmed Studio setup runs (<see cref="StudioSolvePlan"/>): the wing run's own case, at the angle that holds the load.</summary>
internal static class StudioSolvePlanTests
{
    public static void Register(Action<string, Action> check)
    {
        check("Studio_SolvePlan_IsTheWingRunsCase", IsTheWingRunsCase);
        check("Studio_SolvePlan_WarmFreshWater_ChangesTheCase", WarmFreshWater);
        check("Studio_SolvePlan_HoldLoad_TheLatticeCarriesIt", HoldLoad);
        check("Studio_SolvePlan_RefusesWhatTheWingRunDoesNotHave", Refusals);
        check("Studio_SolvePlan_SaysWhatWasChecked", CheckedOn);
        check("Studio_SolvePlan_TwoScenariosAtOnePoint_AreOneRun", OneRunPerPoint);
        check("Studio_SolvePlan_SpeedPolicy_RefusedByName_OnTheShownKnots", SpeedPolicy);
        check("Studio_SolvePlan_SpeedOverViscosity_RefusedWithOrWithoutExperiment_AtTheSetupStep", SpeedOverViscosity);
        check("Studio_SolvePlan_SpeedOverViscosity_ReadsTheStatedAngle_Ruling351", SpeedOverViscosityAngle);
        check("Studio_SolvePlan_SpeedOverViscosity_HeldLoadAndNegativeAngle_FR136", SpeedOverViscosityFr136);
        check("Studio_SolvePlan_SpaldingPoint_AcceptedWithoutSettingRefusal", SpaldingPointAccepted);
        check("Studio_SimReqGrill_StatedPoints_UpToThree_NoInventedPoints", StatedPoints);
        check("Studio_SimReqGrill_SpeedStatedWhenThreeAreFull_IsAskedAbout_NeverDropped", FullThenOneMore);
    }

    /// <summary>Item 6: the designer states up to 3 speeds and trims; Studio solves those and no point it made up.</summary>
    /// <summary>Ruling 336 (3): a speed stated when three points are full is asked about (COPY-1111), never dropped silently.</summary>
    private static void FullThenOneMore()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        string hash = session.Snapshot().SurfaceHash;
        var three = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, "15, 20 and 25 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        Must(three.Ready, "three speeds settle the setup: " + three.NextQuestion);
        var more = StudioOrchestrator.AnswerSimReq(three.Draft, "22 kn");
        Must(more is { Ready: false, MissingSlot: "speed" } && more.NextQuestion!.Contains("up to 3 points", StringComparison.Ordinal),
            $"the fourth speed is asked about: ready={more.Ready}, {more.NextQuestion}, {string.Join(",", more.Draft.Speeds.Select(s => s.Format()))}");
        Equal("15 kn,20 kn,25 kn,22 kn", string.Join(",", more.Draft.Speeds.Select(s => s.Format())), "no stated speed is dropped");
        var chosen = StudioOrchestrator.AnswerSimReq(more.Draft, "15, 20 and 22 kn");
        Must(chosen.Ready && chosen.Document!.Scenarios.Count == 3, "the three named are solved: " + chosen.NextQuestion);
    }

    private static void StatedPoints()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        string hash = session.Snapshot().SurfaceHash;
        const string Water = ", 45 cm deep, salt water at 15 C";
        static string Points(StudioSimReqGrillStep step) => string.Join("; ", step.Document!.Scenarios.Select(p => $"{p.Speed.Format()} {p.TrimKind} {p.TrimValue.Format()}"));

        var three = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, "15, 20 and 25 kn at 3 degrees" + Water);
        Must(three.Ready, "three speeds and one angle: " + three.NextQuestion);
        Equal("15 kn fixed_alpha 3 deg; 20 kn fixed_alpha 3 deg; 25 kn fixed_alpha 3 deg", Points(three), "one angle for every stated speed");

        var paired = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, "15 kn at 3 degrees and 22 kn holding 90 kg" + Water);
        Equal("15 kn fixed_alpha 3 deg; 22 kn hold_load 90 kg", Points(paired), "each speed with its own trim, in order");
        Equal(2, StudioSolvePlan.From(session, paired.Document!).Points.Count, "and the plan runs both");

        // A count asks for the speeds it lacks; it never makes one up.
        var asked = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash, 3).Draft, "20 kn at 3 degrees" + Water);
        Must(asked is { Ready: false, MissingSlot: "speed", Document: null } && asked.NextQuestion!.Contains('2'), "two more speeds are asked for: " + asked.NextQuestion);
        var filled = StudioOrchestrator.AnswerSimReq(asked.Draft, "15 and 25 kn");
        Equal("20 kn fixed_alpha 3 deg; 15 kn fixed_alpha 3 deg; 25 kn fixed_alpha 3 deg", Points(filled), "the answer adds the missing speeds");

        var four = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, "12, 15, 20 and 25 kn at 3 degrees" + Water);
        Must(four is { Ready: false, MissingSlot: "speed" } && four.NextQuestion!.Contains('3'), "at most 3 points: " + four.NextQuestion);
        var unpaired = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, "15, 20 and 25 kn at 3 and 4 degrees" + Water);
        Must(unpaired is { Ready: false, MissingSlot: "trim" }, "two trims for three speeds are asked again: " + unpaired.NextQuestion);
        // The typed form: /solve --points 15kn@3deg,7m/s@90kg.
        var typed = StudioSlashCommandParser.Parse("/solve --points 15kn@3deg,7m/s@90kg").Command as StudioSlashCommand.Solve;
        var fromCommand = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash, typed!.PointCount, points: typed.Points).Draft, Water);
        Equal("15 kn fixed_alpha 3 deg; 7 m/s hold_load 90 kg", Points(fromCommand), "the typed points, as typed");
        foreach (var step in new[] { three, paired, asked, filled, four, unpaired, fromCommand })
            Must(StudioNarrativeBuilder.IsCopyClean(step.NextQuestion ?? "", out string? why), "clean copy: " + why);
    }

    /// <summary>Ruling 333 D1: 8 to 25 knots runs plainly, 25 to 30 only as a stated experiment, 6 to 8 with a note, and below 6 or
    /// above 30 is refused by name. The rule reads the knots as shown (one decimal).</summary>
    private static void SpeedPolicy()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        SimReqDocument At(double knots) => doc with { Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(knots, "kn") }] };
        foreach (double plain in new[] { 8.0, 20.0, 25.0, 25.04 })
            Must(StudioSolvePlan.From(session, At(plain)).Points.Count == 1, $"{plain} knots runs plainly");
        foreach (var (knots, shown) in new[] { (25.06, "25.1"), (28.0, "28"), (30.0, "30") })
        {
            var refused = Throws(() => StudioSolvePlan.From(session, At(knots)));
            Equal(StudioSolvePlan.SpeedCode, refused.Code, $"{knots} knots without the experiment flag");
            Must(refused.Reason!.Contains(shown + " knots", StringComparison.Ordinal) && refused.Reason.Contains("/solve --experiment", StringComparison.Ordinal),
                "the refusal names the speed and the flag: " + refused.Reason);
        }
        foreach (var (knots, shown) in new[] { (5.94, "5.9"), (3.0, "3"), (30.06, "30.1"), (31.0, "31") })
        {
            var refused = Throws(() => StudioSolvePlan.From(session, At(knots)));
            Equal(StudioSolvePlan.SpeedCode, refused.Code, $"{knots} knots");
            Must(refused.Reason!.Contains(shown + " knots", StringComparison.Ordinal) && !refused.Reason.Contains("--experiment", StringComparison.Ordinal),
                "refused by name, with no experiment offered: " + refused.Reason);
        }
        Must(StudioSolvePlan.From(session, At(5.96)).Points.Count == 1, "5.96 knots shows as 6");
        string slow = StudioSolvePlan.From(session, At(7)).CheckedOn();
        Must(slow.Contains("below 8 knots", StringComparison.Ordinal), "6 to 8 knots runs with its note: " + slow);
        Must(!StudioSolvePlan.From(session, At(8)).CheckedOn().Contains("below 8 knots", StringComparison.Ordinal), "8 knots has no note");

        // The typed flag runs 25 to 30 knots, with the call-out; nothing runs above 30.
        var experiment = StudioSolvePlan.From(session, At(28), experiment: true);
        Must(experiment.Experiment && experiment.CheckedOn().Contains("25.5 knots", StringComparison.Ordinal), "the call-out is said: " + experiment.CheckedOn());
        Must(!StudioSolvePlan.From(session, At(20), experiment: true).CheckedOn().Contains("25.5 knots", StringComparison.Ordinal), "no call-out at 20 knots");
        Equal(StudioSolvePlan.SpeedCode, Throws(() => StudioSolvePlan.From(session, At(31), experiment: true)).Code, "31 knots even as an experiment");

        // The setup asks again before there is one to confirm, and only stages the flag: words never set it.
        var refused28 = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", session.Snapshot().SurfaceHash).Draft,
            "28 kn at 3 degrees as an experiment, 45 cm deep, salt water at 15 C");
        Must(refused28 is { Ready: false, Document: null, MissingSlot: "speed" } && refused28.NextQuestion!.Contains("28 knots", StringComparison.Ordinal),
            "28 knots is asked again by name: " + refused28.NextQuestion);
        Equal(StudioSolvePlan.ExperimentCommand, refused28.StagedCommand, "the flag is staged");
        Must(!refused28.Draft.Experiment, "and not set by the words");
        var flagged = StudioOrchestrator.WithExperiment(refused28.Draft);
        Must(flagged is { Ready: true, Document: not null } && flagged.Notes!.Any(n => n.Contains("25.5 knots", StringComparison.Ordinal)), "with the flag the call-out comes before the confirm");
        Must(StudioOrchestrator.WithExperiment(StudioOrchestrator.AnswerSimReq(refused28.Draft, "31 kn").Draft) is { Ready: false, StagedCommand: null },
            "31 knots is refused with no flag to stage");
    }

    private static void IsTheWingRunsCase()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var plan = StudioSolvePlan.From(session, Setup(session, "30 kn at 3 degrees, 45 cm deep, salt water at 15 C", experiment: true), experiment: true);
        var model = plan.Model(session, plan.Points.Single());
        var water = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);
        var op = OperatingPoints.Custom(30 * DisciplinePresets.KnotsToMps, 3, 0.45);
        Equal(CfdCaseModels.WingRun(session, op, water).ComputeCaseKey(), model.ComputeCaseKey(), "the case the command line solves at these conditions");
        Equal(TurbulenceModelKind.SpalartAllmaras, model.TurbulenceModel, "its turbulence model");
        var flow = plan.FlowRequest(model, Guid.NewGuid().ToString("D"), "case");
        Equal(model.ComputeMeshHash(), flow.MeshHash, "the flow result names the solved mesh");
        Equal(MeshGateEvaluator.WallResolvedYPlusMaxLimit, flow.YPlusLimit, "a single face is held to the gate's limit for one");
        Equal(session.Snapshot().SurfaceHash, flow.SurfaceHash, "and the solved wing");
    }

    private static void WarmFreshWater()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var water = StudioSolvePlan.From(session, Setup(session, "20 kn at 3 degrees, 45 cm deep, fresh water at 25 C")).Water;
        Equal(WaterTable.At(25, 0), water, "the water table's record, viscosity and vapour pressure with it");
    }

    private static void HoldLoad()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var plan = StudioSolvePlan.From(session, Setup(session, "15 kn holding 90 kg, 45 cm deep, salt water at 15 C"));
        var point = plan.Points.Single();
        Must(point.AngleFromLoad, "the angle was found from the load");
        var wing = new ProductWingMethod();
        var sections = Placement.Sections(session.Snapshot().Source, wing.Settings.SectionEtas!, wing.Settings.SectionXs!, default);
        double lift = wing.Solve(sections, point.Op, plan.Water, default).Forces.Sum(f => -f.Fx * Math.Sin(point.Op.AlphaDeg * Math.PI / 180) + f.Fz * Math.Cos(point.Op.AlphaDeg * Math.PI / 180)), load = 90 * GoalStateVersion.StandardGravity;
        Must(Math.Abs(lift / load - 1) < 0.01, $"the lattice lifts {lift:0.0} N at {point.Op.AlphaDeg} degrees for {load:0.0} N");
        var error = Throws(() => StudioSolvePlan.From(session, Setup(session, "6 kn holding 120 kg, 45 cm deep, salt water at 15 C")));
        Equal(StudioSolvePlan.AngleCode, error.Code, "a load the wing cannot hold below 10 degrees");
    }

    private static void Refusals()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "25 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        foreach (var (what, changed) in new (string, SimReqDocument)[]
        {
            ("the graphics card", doc with { Execution = doc.Execution with { PressureArm = "gpu_petsc4foam" } }),
            ("another picture interval", doc with { Execution = doc.Execution with { InSituInterval = 200 } }),
            ("another turbulence model", doc with { Physics = doc.Physics with { Regime = SimReqDocument.SteadyRansKOmegaSst } }),
            ("another mesh", doc with { Verification = doc.Verification with { Density = "screening" } }),
            ("another mesher", doc with { Verification = doc.Verification with { Mesher = "gmsh" } }),
            ("another wall target", doc with { Verification = doc.Verification with { YPlusP95Max = 2 } }),
            ("another lift band", doc with { Verification = doc.Verification with { ClHalfBand = 0.01 } }),
            ("another drag band", doc with { Verification = doc.Verification with { CdHalfBand = 0.01 } }),
            ("another iteration limit", doc with { Verification = doc.Verification with { MaxIterations = 4000 } }),
        })
            Equal(StudioSolvePlan.SettingCode, Throws(() => StudioSolvePlan.From(session, changed)).Code, what);
        Equal(SimReqValidator.StaleSurfaceCode,
            Throws(() => StudioSolvePlan.From(session, doc with { Target = doc.Target with { SurfaceHash = new string('f', 64) } })).Code, "a setup of another wing");
    }

    private static void CheckedOn()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        bool Outside(string answer)
        {
            string said = StudioSolvePlan.From(session, Setup(session, answer, experiment: true), experiment: true).CheckedOn();
            Must(said.Contains("salt water at 15 °C", StringComparison.Ordinal), "it names the checked water: " + said);
            return said.Contains("outside", StringComparison.Ordinal);
        }
        Must(!Outside("6 kn at 3 degrees, 45 cm deep, salt water at 15 C"), "the slowest checked speed");
        Must(!Outside("30 kn at 3 degrees, 45 cm deep, salt water at 15 C"), "the fastest checked speed");
        Must(!Outside("20 kn at 3 degrees, 45 cm deep, fresh water at 25 C"), "20 knots in warm water is not");
        // Ruling 343 item 4: above 6 degrees on the thin wall layer is unmeasured, a note and not a refusal; angle is not in the limit.
        Must(Outside("28 kn at 8 degrees, 45 cm deep, salt water at 15 C"), "28 knots at 8 degrees takes the thin layer above 6 degrees");
        Must(!Outside("28 kn at 6 degrees, 45 cm deep, salt water at 15 C"), "6 degrees has evidence");
        Must(!Outside("20 kn at 8 degrees, 45 cm deep, salt water at 15 C"), "20 knots keeps the standard layer");
    }

    /// <summary>Ruling 342: a point over the speed-over-viscosity limit is refused by name, with or without the experiment flag, and the
    /// setup asks again before it is ready (the window's and console's grill); at or under the limit D1 is unchanged.</summary>
    private static void SpeedOverViscosity()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        SimReqDocument At(double knots, string kind, double celsius) => doc with
        {
            Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(knots, "kn") }],
            Physics = doc.Physics with { WaterKind = kind, WaterTemp = new FoilReqQty(celsius, "C") },
        };
        foreach (bool experiment in new[] { false, true })
        {
            var refused = Throws(() => StudioSolvePlan.From(session, At(25, "ittc_seawater", 25), experiment));
            Equal(StudioSolvePlan.SpeedCode, refused.Code, $"run def899b6's point, experiment {experiment}");
            Must(refused.Reason!.Contains("too warm for the mesh", StringComparison.Ordinal) && refused.Reason.Contains("23.66 knots", StringComparison.Ordinal)
                && !refused.Reason.Contains("--experiment", StringComparison.Ordinal), "the water is too warm, the fastest is given, no flag offered: " + refused.Reason);
        }
        Must(Throws(() => StudioSolvePlan.From(session, At(30, "ittc_freshwater", 15), experiment: true)).Reason!.Contains("28.75 knots", StringComparison.Ordinal),
            "30 knots in fresh water at 15 C, even as an experiment");
        Must(StudioSolvePlan.From(session, At(30, "ittc_seawater", 15), experiment: true).Points.Count == 1, "the limit point runs as an experiment");
        Must(StudioSolvePlan.From(session, At(25, "ittc_seawater", 22)).Points.Count == 1, "25 knots at 22 C runs plainly");
        Must(Throws(() => StudioSolvePlan.From(session, At(25, "ittc_seawater", 22.6))).Code == StudioSolvePlan.SpeedCode, "25 knots at 22.6 C is refused");

        // The grill asks again before there is a setup to confirm, and stages no flag: the flag would not help.
        string hash = session.Snapshot().SurfaceHash;
        var grill = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, "25 kn at 3 degrees, 45 cm deep, salt water at 25 C");
        Must(grill is { Ready: false, Document: null, MissingSlot: "speed", StagedCommand: null } && grill.NextQuestion!.Contains("23.66 knots", StringComparison.Ordinal),
            $"the setup step refuses run def899b6's point before ready: ready={grill.Ready}, {grill.NextQuestion}");
        var flagged = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash, experiment: true).Draft, "30 kn at 3 degrees, 45 cm deep, fresh water at 15 C");
        Must(flagged is { Ready: false, MissingSlot: "speed" } && flagged.NextQuestion!.Contains("28.75 knots", StringComparison.Ordinal), "and as an experiment: " + flagged.NextQuestion);
        Must(StudioNarrativeBuilder.IsCopyClean(grill.NextQuestion, out string? why), "clean copy: " + why);
    }

    /// <summary>Ruling 351: Studio's plan and setup step read the angle the point states: ee4eb867's point is refused, FR-084's passes, a held
    /// load (no stated angle at setup) is checked at 3 degrees or less.</summary>
    private static void SpeedOverViscosityAngle()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        SimReqDocument At(double knots, double alphaDeg) => doc with
        {
            Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(knots, "kn"), TrimKind = "fixed_alpha", TrimValue = new FoilReqQty(alphaDeg, "deg") }],
        };
        var refused = Throws(() => StudioSolvePlan.From(session, At(30, 6), experiment: true));
        Equal(StudioSolvePlan.SpeedCode, refused.Code, "run ee4eb867's point (30 kn, 6 degrees, salt at 15 C) is refused by the plan");
        Must(refused.Reason!.Contains("28.33 knots", StringComparison.Ordinal), "with the fastest at 6 degrees: " + refused.Reason);
        Must(StudioSolvePlan.From(session, At(25, 6)).Points.Count == 1, "FR-084's 25 kn at 6 degrees runs");
        Must(StudioSolvePlan.From(session, At(30, 3), experiment: true).Points.Count == 1, "30 kn at 3 degrees runs");
        Must(StudioSolvePlan.RefusalAlphaDeg("hold_load", 90) == RunSetupRefusals.FullLimitAlphaDeg, "a held load is checked at 3 degrees or less");

        // The setup step asks again, with the same words, before it is ready.
        string hash = session.Snapshot().SurfaceHash;
        var grill = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash, experiment: true).Draft, "30 kn at 6 degrees, 45 cm deep, salt water at 15 C");
        Must(grill is { Ready: false, MissingSlot: "speed" } && grill.NextQuestion!.Contains("28.33 knots", StringComparison.Ordinal),
            "the setup step refuses ee4eb867's point before ready: " + grill.NextQuestion);
        Must(StudioNarrativeBuilder.IsCopyClean(grill.NextQuestion, out string? why), "clean copy: " + why);
        var held = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash, experiment: true).Draft, "30 kn holding 90 kg, 45 cm deep, salt water at 15 C");
        Must(held.MissingSlot != "speed", "a held load at 30 kn is not refused at setup by the angle rule: " + held.NextQuestion);
    }

    /// <summary>FR-136: negative fixed angle (-5°) and a held load whose solved angle exceeds 3° near the limit are refused before staging.</summary>
    private static void SpeedOverViscosityFr136()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        SimReqDocument Fixed(double knots, double alphaDeg) => doc with
        {
            Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(knots, "kn"), TrimKind = "fixed_alpha", TrimValue = new FoilReqQty(alphaDeg, "deg") }],
        };
        var neg5 = Throws(() => StudioSolvePlan.From(session, Fixed(30, -5), experiment: true));
        Equal(StudioSolvePlan.SpeedCode, neg5.Code, "-5° at 30 kn is refused");
        Must(neg5.Reason!.Contains("28.33 knots", StringComparison.Ordinal) && neg5.Reason.Contains("-5°", StringComparison.Ordinal),
            "negative angle names 28.33 knots and -5°: " + neg5.Reason);

        // Held load: find a load at 25 kn salt 15 C whose resolved angle lies in (3°, 6°], then verify it is refused at 25 kn salt 21 C
        // (where 25 kn passes at <= 3° but fails above 3°).
        var coldPlan = StudioSolvePlan.From(session, Setup(session, "25 kn holding 450 kg, 45 cm deep, salt water at 15 C"));
        var coldPoint = coldPlan.Points.Single();
        Must(coldPoint.AngleFromLoad && coldPoint.Op.AlphaDeg is > 3.0 and <= 6.0,
            $"control load trims into (3°, 6°]: alpha={coldPoint.Op.AlphaDeg}");
        var warmDoc = Setup(session, "25 kn holding 450 kg, 45 cm deep, salt water at 21 C");
        var heldRefused = Throws(() => StudioSolvePlan.From(session, warmDoc));
        Equal(StudioSolvePlan.SpeedCode, heldRefused.Code, "held load resolving above 3° near the limit is refused before staging");
        Must(heldRefused.Reason!.Contains("too warm for the mesh", StringComparison.Ordinal), "plain-words speed refusal: " + heldRefused.Reason);

        // Positive control: 90 kg at 25 kn salt 21 C trims under 3° and still runs.
        var lightPlan = StudioSolvePlan.From(session, Setup(session, "25 kn holding 90 kg, 45 cm deep, salt water at 21 C"));
        Must(lightPlan.Points.Single().Op.AlphaDeg <= 3.0, $"light load trims <= 3°: alpha={lightPlan.Points.Single().Op.AlphaDeg}");
    }

    /// <summary>Ruling 363 §2.4: a high-angle point that selects SpaldingAllYPlus drafts yplus_p95_max 2.0 and builds StudioSolvePlan without STU-SOLVE-SETTING.</summary>
    private static void SpaldingPointAccepted()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "25 kn at 10 degrees, 45 cm deep, salt water at 15 C");
        Equal(MeshGateEvaluator.SpaldingYPlusP95Limit, doc.Verification.YPlusP95Max, "Spalding point drafts yplus_p95_max 2.0");
        var plan = StudioSolvePlan.From(session, doc);
        var model = plan.Model(session, plan.Points.Single());
        Equal(WallTreatmentKind.SpaldingAllYPlus, model.WallTreatment, "Studio plan model selects SpaldingAllYPlus");
        Equal(CfdCaseModels.WingRun(session, plan.Points.Single().Op, plan.Water).ComputeCaseKey(), model.ComputeCaseKey(), "matches WingRun case key");
        Equal(MeshGateEvaluator.SpaldingYPlusMaxLimit, plan.FlowRequest(model, Guid.NewGuid().ToString("D"), "case").YPlusLimit, "flow request takes Spalding y+ max 3.5");
        Equal(StudioSolvePlan.SettingCode, Throws(() => StudioSolvePlan.From(session, doc with { Verification = doc.Verification with { YPlusP95Max = 1.0 } })).Code,
            "fixed-angle Spalding point refuses mismatched 1.0 target");
    }

    /// <summary>Two stated points at one speed and angle are one run.</summary>
    private static void OneRunPerPoint()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var step = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", session.Snapshot().SurfaceHash).Draft, "4 m/s and 4 m/s at 3 degrees, 45 cm deep, salt water at 15 C");
        Equal(2, step.Document!.Scenarios.Count, "the setup has two scenarios");
        Equal(1, StudioSolvePlan.From(session, step.Document).Points.Count, "and one run");
    }

    private static SimReqDocument Setup(AuthoringSession session, string answer, bool experiment = false)
    {
        var step = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", session.Snapshot().SurfaceHash, experiment: experiment).Draft, answer);
        Must(step is { Ready: true, Document: not null }, "the answer settles the setup: " + step.NextQuestion);
        return step.Document!;
    }

    private static ContractError Throws(Action action)
    {
        try { action(); }
        catch (ContractError expected) when (expected.Reason is { Length: > 0 }) { return expected; }
        throw new InvalidOperationException("a refusal with a reason was expected");
    }

    private static void Must(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected {expected}; actual {actual}");
    }
}
