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
        check("Studio_SolvePlan_WingMesher_RequiresExperimentAndWarns", WingMesherExperimentGuard);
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
        string Said(string answer, bool experiment = false)
        {
            string said = StudioSolvePlan.From(session, Setup(session, answer, experiment: experiment), experiment: experiment).CheckedOn();
            Must(!said.Contains("never above 6°", StringComparison.Ordinal), "stale 'never above 6°' copy retired under Ruling 372: " + said);
            Must(StudioNarrativeBuilder.IsCopyClean(said, out string? why), $"CheckedOn is LAB-01/FR-020 clean ({why}): {said}");
            return said;
        }
        // Points up to 25 kn inside WarmWaterBase (including +10° and -4° in 24.5 C fresh, 25 C salt, and 15 C salt) emit COPY-1557 with zero 'never above 6°' claim.
        foreach (string inside in new[]
        {
            "6 kn at 3 degrees, 45 cm deep, salt water at 15 C",
            "25 kn at 10 degrees, 45 cm deep, fresh water at 24.5 C",
            "25 kn at -4 degrees, 45 cm deep, fresh water at 24.5 C",
            "25 kn at 3 degrees, 45 cm deep, salt water at 25 C",
            "25 kn at 10 degrees, 45 cm deep, salt water at 15 C",
            "20 kn at 8 degrees, 45 cm deep, fresh water at 24.5 C",
        })
        {
            string said = Said(inside);
            Must(said.Contains("example and tapered wings", StringComparison.Ordinal) && said.Contains("-4° to 10°", StringComparison.Ordinal)
                && !said.Contains("Above 25 knots, the wing run was checked", StringComparison.Ordinal),
                $"WarmWaterBase point gets COPY-1557 ({inside}): {said}");
        }
        // Experiment speed > 25 kn at 3 deg keeps COPY-1102 + COPY-1557; above 3 deg (e.g. 28 kn at 8 deg) adds COPY-1558 scope note.
        string fast3 = Said("30 kn at 3 degrees, 45 cm deep, salt water at 15 C", experiment: true);
        Must(fast3.Contains("25.5 knots", StringComparison.Ordinal) && fast3.Contains("example and tapered wings", StringComparison.Ordinal),
            "30 kn at 3 deg experiment note: " + fast3);
        string fast8 = Said("28 kn at 8 degrees, 45 cm deep, salt water at 15 C", experiment: true);
        Must(fast8.Contains("25.5 knots", StringComparison.Ordinal) && fast8.Contains("Above 25 knots, the wing run was checked", StringComparison.Ordinal),
            "28 kn at 8 deg experiment scope note (COPY-1558): " + fast8);
    }

    /// <summary>Ruling 372 (WarmWaterBase): points inside WarmWaterBase (incl. 25 kn 25 C salt, 25 kn 24.5 C fresh -4..+10 deg, 25 kn 15 C salt +10 deg) run;
    /// points over MaxSpeedOverViscosity (26 kn 24.5 C fresh, 25 kn 25 C fresh, 30 kn 20 C salt) are refused by name with COPY-1554, with or without --experiment.</summary>
    private static void SpeedOverViscosity()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        SimReqDocument At(double knots, string kind, double celsius, double alphaDeg = 3.0) => doc with
        {
            Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(knots, "kn"), TrimKind = "fixed_alpha", TrimValue = new FoilReqQty(alphaDeg, "deg") }],
            Physics = doc.Physics with { WaterKind = kind, WaterTemp = new FoilReqQty(celsius, "C") },
        };
        // Admitted WarmWaterBase corners (no refusal).
        Must(StudioSolvePlan.From(session, Setup(session, "25 kn at 3 degrees, 45 cm deep, salt water at 25 C")).Points.Count == 1, "R1 (25 kn, 25 C salt, +3°) runs plainly");
        Must(StudioSolvePlan.From(session, Setup(session, "25 kn at 3 degrees, 45 cm deep, fresh water at 24.5 C")).Points.Count == 1, "25 kn, 24.5 C fresh, +3° runs plainly");
        Must(StudioSolvePlan.From(session, Setup(session, "30 kn at 3 degrees, 45 cm deep, salt water at 15 C", experiment: true), experiment: true).Points.Count == 1, "30 kn, 15 C salt, +3° runs as experiment");
        Must(StudioSolvePlan.From(session, Setup(session, "30 kn at 3 degrees, 45 cm deep, fresh water at 15 C", experiment: true), experiment: true).Points.Count == 1, "30 kn, 15 C fresh, +3° runs as experiment");

        // Refused above WarmWaterBase.MaxSpeedOverViscosity with COPY-1554, with or without --experiment.
        foreach (bool experiment in new[] { false, true })
        {
            var refused = Throws(() => StudioSolvePlan.From(session, At(25, "ittc_freshwater", 25, 3), experiment));
            Equal(StudioSolvePlan.SpeedCode, refused.Code, $"25 kn fresh 25 C, experiment {experiment}");
            Must(refused.Reason!.Contains("checked envelope", StringComparison.Ordinal) && refused.Reason.Contains("24.74 knots", StringComparison.Ordinal)
                && !refused.Reason.Contains("--experiment", StringComparison.Ordinal), "COPY-1554 fastest speed, no flag offered: " + refused.Reason);
        }
        var refused26 = Throws(() => StudioSolvePlan.From(session, At(26, "ittc_freshwater", 24.5, 10), experiment: true));
        Equal(StudioSolvePlan.SpeedCode, refused26.Code, "26 kn fresh 24.5 C refused even with --experiment");
        Must(refused26.Reason!.Contains("25.02 knots", StringComparison.Ordinal), "COPY-1554 25.02 knots: " + refused26.Reason);
        Must(Throws(() => StudioSolvePlan.From(session, At(30, "ittc_seawater", 20, 3), experiment: true)).Reason!.Contains("29.12 knots", StringComparison.Ordinal),
            "30 kn salt 20 C refused even as experiment");

        // The grill asks again before there is a setup to confirm, and stages no flag: the flag would not help.
        string hash = session.Snapshot().SurfaceHash;
        var grill = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, "25 kn at 3 degrees, 45 cm deep, fresh water at 25 C");
        Must(grill is { Ready: false, Document: null, MissingSlot: "speed", StagedCommand: null } && grill.NextQuestion!.Contains("24.74 knots", StringComparison.Ordinal),
            $"the setup step refuses 25 kn fresh 25 C before ready: ready={grill.Ready}, {grill.NextQuestion}");
        var flagged = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash, experiment: true).Draft, "26 kn at 10 degrees, 45 cm deep, fresh water at 24.5 C");
        Must(flagged is { Ready: false, MissingSlot: "speed" } && flagged.NextQuestion!.Contains("25.02 knots", StringComparison.Ordinal), "and as an experiment: " + flagged.NextQuestion);
        Must(StudioNarrativeBuilder.IsCopyClean(grill.NextQuestion, out string? why), "clean copy: " + why);
    }

    /// <summary>Ruling 372 (WarmWaterBase angle bounds): [-4°, +10°] is admitted; angles &lt; -4° or &gt; +10° are refused with COPY-1555 at grill and confirm.</summary>
    private static void SpeedOverViscosityAngle()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 20 C");
        SimReqDocument At(double knots, double alphaDeg) => doc with
        {
            Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(knots, "kn"), TrimKind = "fixed_alpha", TrimValue = new FoilReqQty(alphaDeg, "deg") }],
        };
        foreach (double badAlpha in new[] { -5.0, -4.1, 10.1, 12.0 })
        {
            var refused = Throws(() => StudioSolvePlan.From(session, At(15, badAlpha)));
            Equal(StudioSolvePlan.SpeedCode, refused.Code, $"fixed angle {badAlpha}° refused by plan");
            Must(refused.Reason!.Contains("-4° to 10°", StringComparison.Ordinal), $"COPY-1555 for {badAlpha}°: " + refused.Reason);
        }
        Must(StudioSolvePlan.From(session, Setup(session, "25 kn at 10 degrees, 45 cm deep, fresh water at 24.5 C")).Points.Count == 1, "25 kn 10° fresh 24.5 C runs");
        Must(StudioSolvePlan.From(session, Setup(session, "25 kn at -4 degrees, 45 cm deep, fresh water at 24.5 C")).Points.Count == 1, "25 kn -4° fresh 24.5 C runs");
        Must(StudioSolvePlan.RefusalAlphaDeg("hold_load", 90) == RunSetupRefusals.FullLimitAlphaDeg, "a held load is checked at 3 degrees or less");

        // The setup step asks again, with COPY-1555, before it is ready.
        string hash = session.Snapshot().SurfaceHash;
        foreach (string badAnswer in new[] { "15 kn at 12 degrees, 45 cm deep, salt water at 20 C", "15 kn at -5 degrees, 45 cm deep, salt water at 20 C" })
        {
            var grill = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft, badAnswer);
            Must(grill is { Ready: false, Document: null, StagedCommand: null } && grill.NextQuestion!.Contains("-4° to 10°", StringComparison.Ordinal),
                $"the setup step refuses out-of-range angle before ready ({badAnswer}): {grill.NextQuestion}");
            Must(StudioNarrativeBuilder.IsCopyClean(grill.NextQuestion, out string? why), "clean copy: " + why);
        }
    }

    /// <summary>FR-136 under Ruling 372 (WarmWaterBase): negative fixed angle (-5°) is refused with COPY-1555; held loads resolving inside [-4°, +10°]
    /// in warm water (e.g. 25 kn 450 kg in 24.5 C fresh) run, while held loads outside [-4°, +10°] or above MaxSpeedOverViscosity are refused before staging.</summary>
    private static void SpeedOverViscosityFr136()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 20 C");
        SimReqDocument Fixed(double knots, double alphaDeg) => doc with
        {
            Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(knots, "kn"), TrimKind = "fixed_alpha", TrimValue = new FoilReqQty(alphaDeg, "deg") }],
        };
        var neg5 = Throws(() => StudioSolvePlan.From(session, Fixed(20, -5)));
        Equal(StudioSolvePlan.SpeedCode, neg5.Code, "-5° is refused");
        Must(neg5.Reason!.Contains("-4° to 10°", StringComparison.Ordinal) && neg5.Reason.Contains("-5°", StringComparison.Ordinal),
            "negative angle uses COPY-1555: " + neg5.Reason);

        // Held load resolving inside [-4°, +10°] at the WarmWaterBase worst water corner (25 kn, 24.5 C fresh) is admitted!
        var warmHeld = StudioSolvePlan.From(session, Setup(session, "25 kn holding 450 kg, 45 cm deep, fresh water at 24.5 C"));
        var warmPoint = warmHeld.Points.Single();
        Must(warmPoint.AngleFromLoad && warmPoint.Op.AlphaDeg is > 3.0 and <= 10.0,
            $"450 kg at 25 kn fresh 24.5 C trims inside [-4°, +10°] and is admitted: alpha={warmPoint.Op.AlphaDeg}");

        // Held load resolving outside [-4°, +10°] (6 kn holding 120 kg) is refused before staging.
        var tooSteep = Throws(() => StudioSolvePlan.From(session, Setup(session, "6 kn holding 120 kg, 45 cm deep, salt water at 20 C")));
        Equal(StudioSolvePlan.AngleCode, tooSteep.Code, "held load resolving above 10° is refused before staging");

        // Held load above WarmWaterBase speed-over-viscosity ceiling (25 kn fresh 25 C) is refused before staging with COPY-1554.
        var tooWarmHeld = Throws(() => StudioSolvePlan.From(session, doc with
        {
            Scenarios = [doc.Scenarios[0] with { Speed = new FoilReqQty(25, "kn"), TrimKind = "hold_load", TrimValue = new FoilReqQty(90, "kg") }],
            Physics = doc.Physics with { WaterKind = "ittc_freshwater", WaterTemp = new FoilReqQty(25, "C") },
        }));
        Equal(StudioSolvePlan.SpeedCode, tooWarmHeld.Code, "held load at 25 kn fresh 25 C is refused before staging");
        Must(tooWarmHeld.Reason!.Contains("24.74 knots", StringComparison.Ordinal), "COPY-1554 speed refusal: " + tooWarmHeld.Reason);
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

    /// <summary>W9 M3 slice 1 (Point 1): Studio and sweeps have no other wing mesher even with --experiment; refusals name cfd-run --experiment before any write, and old sweeps resume unchanged.</summary>
    private static void WingMesherExperimentGuard()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var doc = Setup(session, "20 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        Equal("structured", doc.Verification.Mesher, "Studio defaults to the structured mesher");
        var defaultPlan = StudioSolvePlan.From(session, doc);
        var defaultModel = defaultPlan.Model(session, defaultPlan.Points.Single());
        Equal("openfoam-esi", defaultModel.BackendPin.Backend, "Studio defaults to OpenFOAM");
        Equal(MeshGenerator.Structured, defaultModel.EffectiveMesh.Mesher, "Studio plan builds the structured wing mesh");
        Must(!defaultPlan.CheckedOn().Contains("not the route for a", StringComparison.Ordinal), "default structured plan has no mesher warning");

        string sweepRoot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-stu-nomesh-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var store = new StudioStudyStore(sweepRoot);
            foreach (string name in new[] { "gmsh", "cfmesh", "snappy" })
            {
                string formatted = SimReqSerializer.Format(doc with { Verification = doc.Verification with { Mesher = name, MesherTag = new FoilReqTag("@stated") } });
                var parsed = SimReqParser.Parse(formatted);
                Must(parsed.IsValid && parsed.Document is not null, $"SimReqParser accepts {name}: {parsed.ErrorMessage}");

                foreach (bool exp in new[] { false, true })
                {
                    var refused = Throws(() => StudioSolvePlan.From(session, parsed.Document!, experiment: exp));
                    Equal(StudioSolvePlan.SettingCode, refused.Code, $"{name} (experiment={exp}) is refused in Studio");
                    bool cleanRefused = StudioNarrativeBuilder.IsCopyClean(refused.Reason, out string? whyRefused);
                    Must(refused.Reason!.Contains("cfd-run", StringComparison.Ordinal)
                        && refused.Reason.Contains("--experiment", StringComparison.Ordinal)
                        && refused.Reason.Contains(name, StringComparison.OrdinalIgnoreCase)
                        && !refused.Reason.Contains(StudioSolvePlan.ExperimentCommand, StringComparison.Ordinal)
                        && cleanRefused,
                        $"{name} (experiment={exp}) refusal names cfd-run --experiment, not /solve --experiment ({whyRefused}): {refused.Reason}");

                    var sweepRefused = Throws(() => StudioSweepQueue.Define(session, parsed.Document!, [12.0, 16.0], experiment: exp, stopOnFail: false, DateTimeOffset.UnixEpoch));
                    Equal(StudioSolvePlan.SettingCode, sweepRefused.Code, $"sweep Define refuses {name} (experiment={exp}) before any write");
                    Must(!Directory.Exists(store.StudiesFolder), $"refused sweep Define ({name}, experiment={exp}) wrote nothing");
                }

                foreach (string cmd in new[]
                {
                    $"/solve --experiment --mesher {name}",
                    $"/solve sweep --experiment --speeds 12,16 --angle 3deg --mesher {name}"
                })
                {
                    var cmdParsed = StudioSlashCommandParser.Parse(cmd);
                    Must(!cmdParsed.IsValid && cmdParsed.ErrorMessage is { } msg
                        && msg.Contains("cfd-run", StringComparison.Ordinal)
                        && msg.Contains("--experiment", StringComparison.Ordinal),
                        $"slash command '{cmd}' must refuse naming cfd-run --experiment: {cmdParsed.ErrorCode} {cmdParsed.ErrorMessage}");
                }
            }

            // The closing-tip mesher is offered to nobody yet, also not as an experiment (FR-376): every entry of Studio refuses it like a name that does not exist.
            string closing = SimReqSerializer.Format(doc).Replace("mesher: structured", "mesher: closing-tip", StringComparison.Ordinal);
            var unread = SimReqParser.Parse(closing);
            Must(closing.Contains("closing-tip", StringComparison.Ordinal) && !unread.IsValid && unread.ErrorMessage!.Contains("closing-tip", StringComparison.Ordinal), $"a setup that names it is refused: {unread.ErrorMessage}");
            var named = doc with { Verification = doc.Verification with { Mesher = "closing-tip", MesherTag = new FoilReqTag("@stated") } };
            foreach (bool exp in new[] { false, true })
            {
                foreach (var refused in new[]
                {
                    Throws(() => StudioSolvePlan.From(session, named, experiment: exp)),
                    Throws(() => StudioSweepQueue.Define(session, named, [12.0, 16.0], experiment: exp, stopOnFail: false, DateTimeOffset.UnixEpoch))
                })
                    Must(refused.Code == StudioSolvePlan.SettingCode && refused.Reason!.EndsWith("the meshers are structured, gmsh, cfmesh, snappy.", StringComparison.Ordinal), $"plan and sweep refuse it (experiment={exp}): {refused.Reason}");
                foreach (string cmd in new[] { "/solve", "/solve sweep --speeds 12,16 --angle 3deg" })
                {
                    var refused = StudioSlashCommandParser.Parse(cmd + (exp ? " --experiment" : "") + " --mesher closing-tip");
                    Must(!refused.IsValid && refused.ErrorCode == "CFD-MESHER-UNKNOWN", $"'{cmd}' refuses it (experiment={exp}): {refused.ErrorCode} {refused.ErrorMessage}");
                }
            }
            Must(!Directory.Exists(store.StudiesFolder), "and none of them wrote anything");

            // Old sweep study.json + facts.jsonl (no route field) opens and resumes cleanly.
            var oldDef = StudioSweepQueue.Define(session, doc, [12.0, 16.0], experiment: false, stopOnFail: false, DateTimeOffset.UnixEpoch);
            using (var hold = store.Create(oldDef, DateTimeOffset.UnixEpoch)) { }
            string rawStudyJson = File.ReadAllText(Path.Combine(store.StudiesFolder, oldDef.StudyId, StudioStudyStore.DefinitionFile));
            Must(!rawStudyJson.Contains("mesher", StringComparison.OrdinalIgnoreCase) && !rawStudyJson.Contains("route", StringComparison.OrdinalIgnoreCase),
                "sweep study.json stores no mesher or route: " + rawStudyJson);
            var reopened = store.Read(oldDef.StudyId);
            Must(reopened is not null && reopened.Definition.ContentHash() == oldDef.ContentHash(), "old sweep study opens with unchanged DefinitionHash");
        }
        finally { if (Directory.Exists(sweepRoot)) Directory.Delete(sweepRoot, recursive: true); }

        // Unknown mesher in SimReqParser lists known names.
        string badSimReq = SimReqSerializer.Format(doc).Replace("mesher: structured", "mesher: octree", StringComparison.Ordinal);
        var badParsed = SimReqParser.Parse(badSimReq);
        Must(!badParsed.IsValid && badParsed.ErrorMessage is { } badMsg
            && badMsg.Contains("octree", StringComparison.Ordinal)
            && badMsg.Contains("structured", StringComparison.Ordinal)
            && badMsg.Contains("gmsh", StringComparison.Ordinal)
            && badMsg.Contains("cfmesh", StringComparison.Ordinal)
            && badMsg.Contains("snappy", StringComparison.Ordinal),
            $"unknown SimReq mesher lists known names: {badParsed.ErrorMessage}");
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
