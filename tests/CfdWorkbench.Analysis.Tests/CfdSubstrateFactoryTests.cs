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
    private const string Distro = "cfdw-openfoam2512-arm64";

    internal static void Run()
    {
        Check("CfdSubstrateFactory_Qualify_EachRefusal_AndTheQualifiedSurvey", QualifyRule);
        Check("CfdSubstrateFactory_Production_ReadsSetupStore_BuildsLocalSubstratePerRun", ProductionFactory);
        Check("CfdSectionReferences_MatchesOnlySameDatAlphaAndReynolds", ReferenceMatch);
    }

    private static HostSurveyFact Survey(bool? wsl, params WslDistroInfo[] distros) =>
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
        CfdRunRecord Run(string dat, double alpha, double speed) => new(
            "r", null, null, 0, "k", "", "h", null, CfdCaseModels.OpenFoamPin,
            new RunInputs("a", "s", [], "e", "rule-a/1"), water, OperatingPoints.Custom(speed, alpha, 0.5),
            new RunReference(0.00144, 0.012, 0.12, "o", "x"), null,
            new ResidualSummary(1e-5, 0.32081, 0.012321, 0, 1e-4, 1e-6, 1e-3, 2e-4, 200, 0, false, true),
            new CfdRunResources(null, 1, 0, null, null), null, [], new CfdSectionSummary("root", 0, 0.12, 0.012, 0, dat));

        var match = CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0));
        Assert(match is not null, $"the receipt case matches (Re {CfdSectionReferences.Reynolds(Run(reference.DatBlake3, 3.0, 7.0)):0})");
        Near(-0.000903, match!.ClDeviation, 1e-6, "Cl deviation");
        Near(0.013240, match.CdDeviation, 1e-6, "Cd deviation");
        Assert(match.ClInBand && match.CdInBand, "both in band");
        Assert(CfdSectionReferences.Compare(Run(new string('0', 64), 3.0, 7.0)) is null, "other section bytes: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 2.0, 7.0)) is null, "other angle: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 5.14)) is null, "other Reynolds number: no reference");
        Assert(CfdSectionReferences.Compare(Run(reference.DatBlake3, 3.0, 7.0) with { Section = null }) is null, "a wing run: no reference");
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
        if (Math.Abs(expected - actual) > tolerance) throw new InvalidOperationException($"{what}: expected {expected}, got {actual}");
    }
}
