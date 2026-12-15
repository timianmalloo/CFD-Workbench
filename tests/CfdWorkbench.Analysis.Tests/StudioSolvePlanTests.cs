using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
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
    }

    private static void IsTheWingRunsCase()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var plan = StudioSolvePlan.From(session, Setup(session, "30 kn at 3 degrees, 45 cm deep, salt water at 15 C"));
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
        var water = StudioSolvePlan.From(session, Setup(session, "25 kn at 3 degrees, 45 cm deep, fresh water at 25 C")).Water;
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
            string said = StudioSolvePlan.From(session, Setup(session, answer)).CheckedOn();
            Must(said.Contains("salt water at 15 °C", StringComparison.Ordinal), "it names the checked water: " + said);
            return said.Contains("outside", StringComparison.Ordinal);
        }
        Must(!Outside("6 kn at 3 degrees, 45 cm deep, salt water at 15 C"), "the slowest checked speed");
        Must(!Outside("30 kn at 3 degrees, 45 cm deep, salt water at 15 C"), "the fastest checked speed");
        Must(Outside("31 kn at 3 degrees, 45 cm deep, salt water at 15 C"), "a faster point");
        Must(Outside("5 kn at 3 degrees, 45 cm deep, salt water at 15 C"), "a slower point");
        Must(Outside("30 kn at 3 degrees, 45 cm deep, salt water at 25 C"), "30 knots in warm water, where the wall layer is thinner");
        Must(!Outside("20 kn at 3 degrees, 45 cm deep, fresh water at 25 C"), "20 knots in warm water is not");
    }

    /// <summary>The carve speed the setup derives is never below 4, so at 4 m/s both points are the same one.</summary>
    private static void OneRunPerPoint()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var step = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", session.Snapshot().SurfaceHash, 2).Draft, "4 m/s at 3 degrees, 45 cm deep, salt water at 15 C");
        Equal(2, step.Document!.Scenarios.Count, "the setup has two scenarios");
        Equal(1, StudioSolvePlan.From(session, step.Document).Points.Count, "and one run");
    }

    private static SimReqDocument Setup(AuthoringSession session, string answer)
    {
        var step = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", session.Snapshot().SurfaceHash).Draft, answer);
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
