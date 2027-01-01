using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// FR-009 (track R): the substrate factory's qualification rule (owner request req-01M9DYG47VC1VSVH5P00RXZ8GW, fallback (a))
/// and the 2D-section reference matcher. Pure; no WSL.
/// </summary>
internal static class CfdSubstrateFactoryTests
{
    private const string Distro = RouteCatalogue.WslDistroName;

    internal static void Run()
    {
        Check("CfdSubstrateFactory_Qualify_EachRefusal_AndTheQualifiedSurvey", QualifyRule);
        Check("CfdSubstrateFactory_Production_ReadsSetupStore_BuildsLocalSubstratePerRun", ProductionFactory);
        Check("CfdSectionReferences_MatchesOnlySameDatAlphaAndReynolds", ReferenceMatch);
        Check("CfdSectionRecipe_FingerprintPinnedPerRecipeId_ReferenceRecipeIsLiteral", RecipeFingerprint);
        DistroNameTests.Run();
        RunSetupRefusalsTests.Run();
    }

    /// <summary>
    /// CFD lens C2: the recipe id is a control, not a comment. Each id pins one fingerprint of what the reference depends on (the
    /// section mesh and domain, the turbulence model, wall treatment, transition mode, inflow turbulence, iteration cap and window,
    /// and the emitted fvSchemes and fvSolution). A change to any of them without a new id fails here; a new id needs its own
    /// reference, because the committed reference names its recipe as a literal.
    /// </summary>
    private static readonly Dictionary<string, string> PinnedRecipeFingerprints = new(StringComparer.Ordinal)
    {
        ["section-case/1"] = "71d4388edd113bcdd8cfef94f0dae8405e7cf503df38e2ea88b71a1c09c5335b",
        ["section-case/2"] = "3d219abd1da6f03eaef07695b4413f7eec85e4da3cf93e34f705107ca50c1c50",
    };

    private static void RecipeFingerprint()
    {
        Equal("section-case/2", CfdSectionReferences.ExampleRootXfoil.Recipe, "the reference's recipe is the literal it was computed for");
        Equal("section-case/1", CfdSectionReferences.ExampleRootXfoilRecipe1.Recipe, "runs saved under /1 keep their reference");
        using var session = CfdRunPipelineTests.OpenDefault();
        var model = CfdCaseModels.Section(session, 0, OperatingPoints.Custom(7.0, 3.0, 0.5),
            WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
        var files = OpenFoamCaseEmitter.EmitCaseFiles(model);
        // The record's printed shape is not the recipe: a field added for another mesher (the structured grid study, always null
        // on a section and refused there) prints as "Study = ", so it is dropped while null and the pin still holds.
        Assert(model.EffectiveMesh.Study is null, "a section case carries no grid study");
        string text = string.Join("\n",
            model.EffectiveMesh.ToString().Replace(", Study =  }", " }", StringComparison.Ordinal), model.EffectiveDomain.ToString(), model.TurbulenceModel.ToString(), model.WallTreatment.ToString(),
            model.TransitionMode.ToString(), model.TurbulenceIntensity.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            model.ViscosityRatio.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            model.MaxIterations.ToString(System.Globalization.CultureInfo.InvariantCulture),
            model.AveragingWindowIterations.ToString(System.Globalization.CultureInfo.InvariantCulture),
            files["system/fvSchemes"], files["system/fvSolution"]);
        string fingerprint = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(text));
        Assert(PinnedRecipeFingerprints.TryGetValue(CfdCaseModels.SectionRecipe, out var pinned),
            $"recipe {CfdCaseModels.SectionRecipe} has no pinned fingerprint (computed {fingerprint})");
        Equal(pinned, fingerprint, $"recipe {CfdCaseModels.SectionRecipe} changed: bump CfdCaseModels.SectionRecipe and pin the new fingerprint");
    }

    internal static HostSurveyFact Survey(bool? wsl, params WslDistroInfo[] distros) =>
        new("survey-t", DateTimeOffset.UnixEpoch, SetupOs.Windows, "Windows 11", 28000, SetupArch.Arm64, null, false, true, true,
            wsl, 2, distros, [], null, null, null, 1);

    private static void QualifyRule()
    {
        var good = new WslDistroInfo(Distro, "Stopped", 2, false);
        Equal(CfdSubstrateRefusal.NotWindows, CfdSubstrateQualification.Qualify(false, Survey(true, good), Distro), "off Windows");
        Equal(CfdSubstrateRefusal.NotSurveyed, CfdSubstrateQualification.Qualify(true, null, Distro), "no survey");
        Equal(CfdSubstrateRefusal.WslUnavailable, CfdSubstrateQualification.Qualify(true, Survey(false, good), Distro), "no WSL");
        Equal(CfdSubstrateRefusal.WslUnavailable, CfdSubstrateQualification.Qualify(true, Survey(null, good), Distro), "WSL unknown");
        Equal(CfdSubstrateRefusal.DistroMissing,
            CfdSubstrateQualification.Qualify(true, Survey(true, new WslDistroInfo("Ubuntu-24.04", "Stopped", 2, true)), Distro), "distro missing");
        Equal(CfdSubstrateRefusal.DistroNotWsl2,
            CfdSubstrateQualification.Qualify(true, Survey(true, good with { Version = 1 }), Distro), "WSL 1");
        Equal<CfdSubstrateRefusal?>(null, CfdSubstrateQualification.Qualify(true, Survey(true, good), Distro), "qualified");

        var older = SetupFactEnvelope.ForSurvey(Survey(true));
        var newer = SetupFactEnvelope.ForSurvey(Survey(true, good));
        Assert(ReferenceEquals(CfdSubstrateQualification.LatestSurvey([older, newer]), newer.Survey), "the newest survey decides");
        Assert(CfdSubstrateQualification.LatestSurvey([]) is null, "no facts: no survey");
    }

    private static void ProductionFactory()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-factory-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            var factory = new LocalCfdRunSubstrateFactory(store, Path.Combine(root, "runs"), Distro);
            var refused = factory.Create();
            Assert(!refused.Qualified && refused.Substrate is null, "an empty store refuses");
            Equal(OperatingSystem.IsWindows() ? CfdSubstrateRefusal.NotSurveyed : CfdSubstrateRefusal.NotWindows, refused.Refusal, "empty store reason");

            store.Append(SetupFactEnvelope.ForSurvey(Survey(true, new WslDistroInfo(Distro, "Stopped", 2, false))));
            if (!OperatingSystem.IsWindows()) return;
            var first = factory.Create();
            var second = factory.Create();
            Assert(first.Qualified && first.Substrate is LocalCfdRunSubstrate, "a qualified store builds the production substrate");
            Equal(Distro, first.Distro, "the qualified distro");
            Assert(!ReferenceEquals(first.Substrate, second.Substrate), "one substrate per run");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void ReferenceMatch()
    {
        var reference = CfdSectionReferences.ExampleRootXfoil;
        var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
        var t = DateTimeOffset.UnixEpoch;
        IReadOnlyList<CfdRunStateEvent> completed = [CfdRunStateMachine.CreatePending("0f1e2d3c-4b5a-4968-8778-695a4b3c2d1e", t)];
        foreach (var state in new[] { CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.MeshGate, CfdRunState.Solving, CfdRunState.Harvesting, CfdRunState.Completed })
            completed = CfdRunStateMachine.AppendEvent(completed, state, t);
        var gate = new MeshGateResult(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1.0, 1.0, [], 0.92, 0.92, false, []);
        CfdRunRecord Run(string dat, double alpha, double speed, double cd = 0.012321, string? recipe = CfdCaseModels.SectionRecipe) => new(
            "r", null, null, 0, "k", "", "h", null, CfdCaseModels.OpenFoamPin,
            new RunInputs("a", "s", [], "e", "rule-a/1"), water, OperatingPoints.Custom(speed, alpha, 0.5),
            new RunReference(0.00144, 0.012, 0.12, "o", "x"), gate,
            new ResidualSummary(1e-5, 0.32081, cd, 0, 1e-4, 1e-6, 1e-3, 2e-4, 200, 0, false, true),
            new CfdRunResources(null, 1, 0, null, null), null, completed, new CfdSectionSummary("root", 0, 0.12, 0.012, 0, dat, recipe));

        var match = CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0));
        Assert(match is not null, $"the receipt case matches (Re {CfdSectionReferences.Reynolds(Run(reference.DatBlake3, 3.0, 7.0)):0})");
        Near(-0.000903, match!.ClDeviation, 1e-6, "Cl deviation");
        Near(0.013240, match.CdDeviation, 1e-6, "Cd deviation");
        Assert(match.ClInBand && match.CdInBand, "both in band");
        Assert(CfdSectionReferences.Compare(Run(new string('0', 64), 3.0, 7.0)) is null, "other section bytes: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 2.0, 7.0)) is null, "other angle: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 5.14)) is null, "other Reynolds number: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0) with { Section = null }) is null, "a wing run: no reference");

        // CFD lens C2: the case recipe must match; a record with no recipe fails closed (never a guessed backfill).
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0, recipe: null)) is null, "no recipe: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0, recipe: "section-case/0")) is null, "other recipe: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0, recipe: "section-case/1"))?.Reference.Recipe == "section-case/1", "a run saved under /1 keeps its comparison");

        // CFD lens C1: compared only when the run completed, met its criterion before the limit, and passed the mesh gate.
        var good = Run(reference.DatBlake3, 3.0, 7.0);
        Assert(CfdSectionReferences.IsComparable(good), "the receipt case is comparable");
        var notMet = good with { Events = CfdRunStateMachine.AppendEvent(completed.Take(completed.Count - 1).ToList(), CfdRunState.CompletedResidualNotMet, t),
            ResidualSummary = good.ResidualSummary! with { CriterionMet = false } };
        Assert(!CfdSectionReferences.IsComparable(notMet) && CfdSectionReferences.Compare(notMet) is null, "residual not met: not compared");
        Assert(CfdSectionReferences.Compare(good with { ResidualSummary = good.ResidualSummary! with { RanToIterationLimit = true } }) is null, "ran to the limit: not compared");
        Assert(CfdSectionReferences.Compare(good with { MeshGate = gate with { Passed = false } }) is null, "gate failed: not compared");
        Assert(CfdSectionReferences.Compare(good with { MeshGate = null }) is null, "no gate: not compared");

        // Lens F8: the outside-the-band branch.
        var outside = CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0, cd: 0.0140));
        Assert(outside is { ClInBand: true, CdInBand: false }, "Cd 0.0140 is outside the ±10 % band");
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected {expected}, got {actual}");
    }

    private static void Assert(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static void Near(double expected, double actual, double tolerance, string what)
    {
        if (!(Math.Abs(expected - actual) <= tolerance)) throw new InvalidOperationException($"{what}: expected {expected}, got {actual}");
    }
}
