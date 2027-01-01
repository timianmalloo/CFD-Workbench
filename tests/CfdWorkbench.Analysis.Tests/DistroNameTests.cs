using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Ruling 339 (OQ-3): the guided Solver setup and Run agree on the WSL distro's name. The setup imports one neutral name on
/// every processor; a run takes the first of the neutral name and the hand-installed <c>-arm64</c> distro that the survey lists
/// as WSL 2. The setup's image and OpenFOAM package come from the surveyed processor. Pure apart from a temporary store; the
/// live check only lists distros (read-only) and reads the user's store, and runs only with CFDW_LIVE_WSL_NAME=1.
/// </summary>
internal static class DistroNameTests
{
    /// <summary>
    /// Stays literal: it is data, the name of the distro installed by hand on the developer laptop (Ruling 339 condition 1).
    /// A rename of the product's names must keep this distro qualifying, so the check does not derive it.
    /// </summary>
    private const string ThisLaptopDistro = "cfdw-openfoam2512-arm64";

    internal static void Run()
    {
        Check("DistroName_SetupImportName_IsTheNameRunsQualify", SetupAndRunsAgree);
        Check("DistroName_NeutralFirst_ThenThisLaptopsArm64_FirstThatQualifiesIsUsed", CandidateOrder);
        Check("DistroName_SetupPins_ImageAndPackagePerProcessor_RecordedHashes", PinsPerProcessor);
        Check("DistroName_SetupCard_Arm64SurveyShowsArm64ImageHash", CardShowsProcessorPin);
        Check("DistroName_CliDefault_FromTheSetupSurvey_ThisLaptopResolvesArm64", CliDefaultFromStore);
        if (!string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_NAME"), "1", StringComparison.Ordinal) || !OperatingSystem.IsWindows())
            Console.WriteLine("SKIP DistroName_Live_ThisLaptop_StoreAndWslListResolveArm64 live-wsl-only (set CFDW_LIVE_WSL_NAME=1)");
        else
            Check("DistroName_Live_ThisLaptop_StoreAndWslListResolveArm64", LiveThisLaptop);
        DistroSetupLiveProof.Run();
    }

    private static void Assert(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static RouteDefinition Route =>RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);

    /// <summary>The name the setup's import step creates, read from the command the step shows.</summary>
    private static string SetupImportName()
    {
        string command = Route.Steps.Single(s => s.Id == "wsl.base.import").TechnicalCommand;
        var m = Regex.Match(command, @"wsl\.exe --import (\S+) ");
        Assert(m.Success, "the import step names its distro: " + command);
        return m.Groups[1].Value;
    }

    private static HostSurveyFact Survey(SetupArch arch, params WslDistroInfo[] distros) =>
        new("survey-name", DateTimeOffset.UnixEpoch, SetupOs.Windows, "Windows 11", 28000, arch, 50_000_000_000L, false, true, true,
            true, 2, distros, [], null, null, null, 1);

    private static WslDistroInfo Wsl2(string name) => new(name, "Stopped", 2, false);

    private static string NewRoot(string tag) =>
        Path.Combine(StripFixtureTests.RepoRoot(), ".tmp-cfd", "tests", "distro-" + tag + "-" + Guid.NewGuid().ToString("N")[..8]);

    /// <summary>What a run with no named distro decides for a survey: the refusal, and the distro it would use.</summary>
    private static (CfdSubstrateRefusal? Refusal, string Distro) RunDecides(HostSurveyFact survey)
    {
        string root = NewRoot("run");
        try
        {
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(survey));
            var factory = new LocalCfdRunSubstrateFactory(store, Path.Combine(root, "runs"));
            var refusal = factory.Qualify();
            if (refusal is not null) return (refusal, "");
            return (null, factory.Create().Distro);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static void SetupAndRunsAgree()
    {
        if (!OperatingSystem.IsWindows()) return;
        string imported = SetupImportName();

        // Every later step of the setup works in the distro the import created.
        foreach (var step in Route.Steps.Where(s => s.TechnicalCommand.Contains("wsl.exe -d ", StringComparison.Ordinal)))
        {
            foreach (Match m in Regex.Matches(step.TechnicalCommand, @"wsl\.exe -d (\S+) "))
                Equal(imported, m.Groups[1].Value, $"step {step.Id} works in the imported distro");
        }

        // A computer the setup finished on qualifies for runs, in that distro.
        var survey = Survey(SetupArch.X64, Wsl2(imported));
        var (refusal, distro) = RunDecides(survey);
        Equal<CfdSubstrateRefusal?>(null, refusal, "the distro the setup imports qualifies for runs");
        Equal(imported, distro, "runs use the distro the setup imported");

        // And the setup itself treats its own distro as imported.
        Assert(StepSelector.IsStepDone(Route, "wsl.base.import", survey, [], _ => new RegistrationNow(false, null), null), "the setup sees its imported distro as done");
    }

    private static void CandidateOrder()
    {
        if (!OperatingSystem.IsWindows()) return;
        string neutral = SetupImportName();

        // This laptop: only the hand-installed -arm64 distro (and the user's own Ubuntu). Runs must keep finding it.
        Equal((default(CfdSubstrateRefusal?), ThisLaptopDistro),
            RunDecides(Survey(SetupArch.Arm64, new WslDistroInfo("Ubuntu-24.04", "Stopped", 2, true), Wsl2(ThisLaptopDistro))),
            "this laptop's -arm64 distro keeps qualifying with no reinstall");
        Assert(StepSelector.IsStepDone(Route, "wsl.base.import", Survey(SetupArch.Arm64, Wsl2(ThisLaptopDistro)), [], _ => new RegistrationNow(false, null), null),
            "the setup does not ask this laptop to import again");

        // Both exist: the neutral name is tried first.
        Equal((default(CfdSubstrateRefusal?), neutral), RunDecides(Survey(SetupArch.Arm64, Wsl2(ThisLaptopDistro), Wsl2(neutral))),
            "both distros: the neutral name first");

        // The neutral one under WSL 1 does not qualify, so the next candidate is used.
        Equal((default(CfdSubstrateRefusal?), ThisLaptopDistro),
            RunDecides(Survey(SetupArch.Arm64, new WslDistroInfo(neutral, "Stopped", 1, false), Wsl2(ThisLaptopDistro))),
            "the first that qualifies is used");

        // Refusals name the real reason.
        Equal(CfdSubstrateRefusal.DistroNotWsl2, RunDecides(Survey(SetupArch.X64, new WslDistroInfo(neutral, "Stopped", 1, false))).Refusal,
            "only the neutral distro, under WSL 1");
        Equal(CfdSubstrateRefusal.DistroMissing, RunDecides(Survey(SetupArch.X64, new WslDistroInfo("Ubuntu-24.04", "Stopped", 2, true))).Refusal,
            "no candidate at all");
        Equal(CfdSubstrateRefusal.DistroMissing, RunDecides(Survey(SetupArch.X64, Wsl2(neutral + "-old"))).Refusal,
            "a name that only starts like a candidate is not one");
    }

    /// <summary>
    /// The recorded sources (docs/proof/distro-name/README.md): the Ubuntu 24.04.5 WSL image per processor from Canonical's
    /// published SHA256SUMS, and openfoam2512 2512.0-2 per processor from OpenFOAM's signed noble Packages index.
    /// </summary>
    private static readonly (SetupArch Arch, string Image, string ImageUrl, long ImageBytes, string ImageSha, string Deb, long DebBytes, string DebSha)[] Recorded =
    [
        (SetupArch.X64, "ubuntu-24.04.5-wsl-amd64.wsl", "https://releases.ubuntu.com/noble/ubuntu-24.04.5-wsl-amd64.wsl", 388_975_696L,
            "bb415d824822c4b878125729af451a5d18fb13d1cf5cbed9a7393ad64ac6039e",
            "openfoam2512_2512.0-2_amd64.deb", 68_264_976L, "c59e65ffd99c9143fd7c2594dc9776e9d7190124965efdb667e28677d93f3fed"),
        (SetupArch.Arm64, "ubuntu-24.04.5-wsl-arm64.wsl", "https://cdimage.ubuntu.com/releases/noble/release/ubuntu-24.04.5-wsl-arm64.wsl", 388_300_496L,
            "74478b5024d9047397ba79d17c27f73caf85ada4988f88cffc2892d65e6a806b",
            "openfoam2512_2512.0-2_arm64.deb", 61_532_936L, "f01ec4093ac66ad6afcb61ed0144e5ee3df2425a16ffea52f45c93f7c1e588a5"),
    ];

    private static void PinsPerProcessor()
    {
        RouteCatalogue.VerifyManifest();
        Equal("X64,Arm64", string.Join(",", Route.SupportedArches), "the route's processors");
        foreach (var r in Recorded)
        {
            var image = Route.Pins.Where(p => p.FileName.EndsWith(".wsl", StringComparison.Ordinal) && p.FileName == r.Image).ToList();
            Equal(1, image.Count, $"{r.Arch}: one image pin {r.Image}");
            Equal(r.ImageUrl, image[0].Url, $"{r.Arch}: image URL");
            Equal(r.ImageBytes, image[0].SizeBytes, $"{r.Arch}: image size");
            Equal(r.ImageSha, image[0].Sha256, $"{r.Arch}: image SHA-256");
            var deb = Route.Pins.Where(p => p.FileName == r.Deb).ToList();
            Equal(1, deb.Count, $"{r.Arch}: one package pin {r.Deb}");
            Equal(r.DebBytes, deb[0].SizeBytes, $"{r.Arch}: package size");
            Equal(r.DebSha, deb[0].Sha256, $"{r.Arch}: package SHA-256");
            Equal("GPL-3.0", deb[0].LicenseId, $"{r.Arch}: the package carries its licence");
        }
    }

    private static void CardShowsProcessorPin()
    {
        foreach (var r in Recorded)
        {
            var survey = Survey(r.Arch);
            var vm = SolverSetupProjection.Build(Route, survey, [SetupFactEnvelope.ForSurvey(survey)], _ => new RegistrationNow(false, null));
            Assert(vm.CurrentCard is { StepId: "wsl.base.download" }, $"{r.Arch}: the card is the image download (was {vm.CurrentCard?.StepId})");
            string summary = vm.CurrentCard!.TechnicalPinSummary;
            Assert(summary.Contains(r.Image, StringComparison.Ordinal) && summary.Contains(r.ImageSha[..16], StringComparison.Ordinal),
                $"{r.Arch}: the download card shows this processor's image and hash: {summary}");
        }
    }

    private static void CliDefaultFromStore()
    {
        string root = NewRoot("cli");
        try
        {
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            Equal(SetupImportName(), CfdSubstrateQualification.SetupDistro(store), "no survey yet: the name the setup imports");
            store.Append(SetupFactEnvelope.ForSurvey(Survey(SetupArch.Arm64,
                new WslDistroInfo("Ubuntu-24.04", "Stopped", 2, true), Wsl2(ThisLaptopDistro))));
            Equal(ThisLaptopDistro, CfdSubstrateQualification.SetupDistro(store), "this laptop's survey: the -arm64 distro");
            store.Append(SetupFactEnvelope.ForSurvey(Survey(SetupArch.Arm64, Wsl2(ThisLaptopDistro), Wsl2(SetupImportName()))));
            Equal(SetupImportName(), CfdSubstrateQualification.SetupDistro(store), "the newest survey decides; neutral first");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>Read-only on this laptop: the user's store and <c>wsl.exe --status</c> / <c>--list --verbose</c>; nothing starts.</summary>
    private static void LiveThisLaptop()
    {
        Equal(ThisLaptopDistro, CfdSubstrateQualification.SetupDistro(new SetupFactStore()), "the stored survey resolves to the -arm64 distro");
        var live = new WindowsHostSurveyProbe().SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
        Equal(ThisLaptopDistro, RouteCatalogue.PickWslDistro(live.WslDistros), "the live distro list resolves to the -arm64 distro");
        Equal<CfdSubstrateRefusal?>(null, CfdSubstrateQualification.Qualify(true, live), "and it qualifies");
    }
}
