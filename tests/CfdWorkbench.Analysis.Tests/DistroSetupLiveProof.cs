using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Ruling 339 condition 4: the guided setup's own code makes a solver that runs, on this computer's processor, under a scratch
/// name. Opt-in only (CFDW_LIVE_SETUP_PROOF=1 and CFDW_SETUP_PROOF_DISTRO=cfdw-setupproof-...), in a lease window the coordinator
/// grants; reproduced by docs/proof/distro-name/live-setup-proof.sh. It downloads about 390 MB, imports a WSL distro under the
/// scratch name, installs OpenFOAM in it, runs the smoke, and always unregisters that scratch distro and nothing else.
/// Scratch files stay under the repo's .tmp-cfd; nothing is written under %LOCALAPPDATA%\CFD Workbench.
/// </summary>
internal static class DistroSetupLiveProof
{
    private const string ScratchPrefix = "cfdw-setupproof-";

    internal static void Run()
    {
        string? name = Environment.GetEnvironmentVariable("CFDW_SETUP_PROOF_DISTRO");
        if (!string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_SETUP_PROOF"), "1", StringComparison.Ordinal) ||
            !OperatingSystem.IsWindows() || name is null)
        {
            Console.WriteLine("SKIP DistroSetup_Live_ScratchName_DownloadImportInstallSmoke live-setup-only (set CFDW_LIVE_SETUP_PROOF=1 and CFDW_SETUP_PROOF_DISTRO=" + ScratchPrefix + "...)");
            return;
        }
        Check("DistroSetup_Live_ScratchName_DownloadImportInstallSmoke", () => Prove(name));
    }

    private static void Prove(string name)
    {
        // The scratch name can never be a name runs use: unregistering it cannot touch a solver distro.
        if (!name.StartsWith(ScratchPrefix, StringComparison.Ordinal) || RouteCatalogue.WslDistroCandidates.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException($"the scratch name must start with {ScratchPrefix}: {name}");

        string root = Path.Combine(StripFixtureTests.RepoRoot(), ".tmp-cfd", "setupproof");
        string receiptPath = Environment.GetEnvironmentVariable("CFDW_SETUP_PROOF_RECEIPT") ?? Path.Combine(root, "receipt.json");
        var receipt = new Dictionary<string, object?> { ["scratchDistro"] = name, ["startedUtc"] = DateTimeOffset.UtcNow.ToString("O") };
        var steps = new List<Dictionary<string, object?>>();
        receipt["steps"] = steps;
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var runner = new SystemProcessRunner();
        bool imported = false;
        var total = Stopwatch.StartNew();
        long freeBefore = FreeBytes(root);
        receipt["systemDriveFreeBytesBefore"] = freeBefore;

        try
        {
            if (ListDistros().Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"{name} already exists; unregister it by hand first");

            // 1. The processor, as the setup's survey reads it, picks the pins.
            var survey = new WindowsHostSurveyProbe().SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            var pins = RouteCatalogue.PinsFor(route, survey.Arch);
            var image = pins.Single(p => p.FileName.EndsWith(".wsl", StringComparison.Ordinal));
            var deb = pins.Single(p => p.FileName.EndsWith(".deb", StringComparison.Ordinal));
            receipt["arch"] = survey.Arch.ToString();
            receipt["imagePin"] = new { image.Id, image.FileName, image.Url, image.SizeBytes, image.Sha256 };
            receipt["packagePin"] = new { deb.Id, deb.FileName, deb.SizeBytes, deb.Sha256 };
            receipt["runDistroBefore"] = RouteCatalogue.PickWslDistro(survey.WslDistros);

            // 2. wsl.base.download: the product adapter downloads and checks size and SHA-256.
            string imagePath = Path.Combine(root, "cache", image.FileName);
            var download = Timed(steps, "wsl.base.download", () => WindowsSetupAdapters.DownloadAndVerifyAsync(
                new Uri(image.Url), imagePath, image.Sha256, image.SizeBytes, null, CancellationToken.None).GetAwaiter().GetResult());
            Require(download.Succeeded, "download: " + download.CauseCode + " " + download.Message);

            // 3. wsl.base.import: the product adapter, with the name overridden to the scratch name.
            string importDir = Path.Combine(root, "wsl", name);
            var import = Timed(steps, "wsl.base.import", () => WindowsSetupAdapters.RunWslImportStepAsync(
                name, importDir, imagePath, runner, CancellationToken.None).GetAwaiter().GetResult());
            imported = import.Succeeded || ListDistros().Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
            Require(import.Succeeded, "import: " + import.CauseCode + " " + import.OutputExcerpt);

            // 4. of.repo: write the signed source (proof script), then the catalogue's own apt-get update command.
            string ofRepo = SolverLauncherPolicy.ToWslPath(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "proof", "distro-name", "of-repo.sh"));
            Timed(steps, "of.repo.write", () => RequireExit0(Wsl(["-d", name, "-u", "root", "-e", "/bin/sh", ofRepo, RouteCatalogue.OpenFoamGpgFingerprint], 300)));
            string repoCommand = route.Steps.Single(s => s.Id == "of.repo").TechnicalCommand;
            Timed(steps, "of.repo.update", () => RequireExit0(CatalogueCommand(repoCommand[(repoCommand.IndexOf("; ", StringComparison.Ordinal) + 2)..], name, 600)));

            // 5. of.install: the catalogue's command, then the installed package's file against this processor's pin.
            Timed(steps, "of.install", () => RequireExit0(CatalogueCommand(route.Steps.Single(s => s.Id == "of.install").TechnicalCommand, name, 1800)));
            var installed = RequireExit0(Wsl(["-d", name, "-u", "root", "-e", "/usr/bin/dpkg-query", "-W", "-f", "${Package} ${Version} ${Architecture}\\n", "openfoam2512", "openfoam2512-common"], 60));
            receipt["installed"] = installed.Trim();
            var cached = Wsl(["-d", name, "-u", "root", "-e", "/usr/bin/sha256sum", "/var/cache/apt/archives/" + deb.FileName], 120);
            string cachedSha = cached.ExitCode == 0 ? cached.Output.Split(' ', 2)[0].Trim() : "";
            receipt["packageSha256Observed"] = cached.ExitCode == 0 ? cachedSha : "not recorded (apt kept no copy)";
            if (cached.ExitCode == 0) Equal(deb.Sha256, cachedSha, "the installed package is the pinned one for this processor");

            // 6. of.identify + smoke.openfoam: the product launcher in the scratch distro.
            var launcher = new SolverLauncher(Path.Combine(root, "app"));
            var smoke = Timed(steps, "smoke.openfoam", () => launcher.RunOpenFoamSmokeAsync(SetupOs.Windows, name, "setupproof-smoke",
                route.ExpectedBuildId, cancellationToken: CancellationToken.None).GetAwaiter().GetResult());
            receipt["smoke"] = new { smoke.Succeeded, smoke.CauseCode, smoke.BannerStatus, smoke.BuildId, smoke.CourantMean };
            Require(smoke.Succeeded, $"smoke: {smoke.CauseCode} {smoke.Reason}\n{smoke.OutputExcerptRedacted}");

            // 7. Disk the setup used, and the run rule: a scratch name is never what a run picks.
            receipt["importFolderBytes"] = FolderBytes(importDir);
            receipt["imageBytes"] = new FileInfo(imagePath).Length;
            receipt["freeBytesUsedBeforeUnregister"] = freeBefore - FreeBytes(root);
            // The product's run qualification, given the scratch distro by name, accepts what the setup made.
            var after = new WindowsHostSurveyProbe().SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            var qualify = CfdSubstrateQualification.Qualify(true, after, name);
            receipt["runQualificationOfScratch"] = qualify?.ToString() ?? "qualified";
            Equal<CfdSubstrateRefusal?>(null, qualify, "the run qualification accepts the distro the setup made");
            receipt["runDistroWithScratchPresent"] = RouteCatalogue.PickWslDistro(after.WslDistros);
            Equal(receipt["runDistroBefore"], receipt["runDistroWithScratchPresent"], "the scratch distro does not change what runs pick");
        }
        finally
        {
            if (imported || ListDistros().Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                var un = Wsl(["--unregister", name], 300);
                receipt["unregistered"] = un.ExitCode == 0;
            }
            receipt["listAfter"] = ListDistros().Select(d => d.Name).ToList();
            foreach (string scratch in new[] { "cache", "wsl", "app" })
            {
                try { if (Directory.Exists(Path.Combine(root, scratch))) Directory.Delete(Path.Combine(root, scratch), recursive: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { receipt["cleanupLeft"] = scratch; }
            }
            receipt["freeBytesDropAfterCleanup"] = freeBefore - FreeBytes(root);
            receipt["totalSeconds"] = Math.Round(total.Elapsed.TotalSeconds, 1);
            Directory.CreateDirectory(Path.GetDirectoryName(receiptPath)!);
            File.WriteAllText(receiptPath, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("SETUP-PROOF receipt " + receiptPath);
        }
        Require(!ListDistros().Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)), "the scratch distro is unregistered");
    }

    private static T Timed<T>(List<Dictionary<string, object?>> steps, string id, Func<T> step)
    {
        var sw = Stopwatch.StartNew();
        try { return step(); }
        finally
        {
            steps.Add(new Dictionary<string, object?> { ["step"] = id, ["seconds"] = Math.Round(sw.Elapsed.TotalSeconds, 1) });
            Console.WriteLine($"SETUP-PROOF {id} {sw.Elapsed.TotalSeconds:0.0}s");
        }
    }

    /// <summary>A catalogue command line run as argv (no shell), with the catalogue's distro name swapped for the scratch name.</summary>
    private static (int ExitCode, string Output) CatalogueCommand(string text, string name, int timeoutSeconds)
    {
        var argv = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        Require(argv[0] == "wsl.exe" && argv[1] == "-d" && argv[2] == RouteCatalogue.WslDistroName, "a catalogue wsl.exe command: " + text);
        argv[2] = name;
        return Wsl(argv.Skip(1).ToList(), timeoutSeconds);
    }

    private static string RequireExit0((int ExitCode, string Output) result)
    {
        Require(result.ExitCode == 0, $"exit {result.ExitCode}: {Tail(result.Output)}");
        return result.Output;
    }

    private static (int ExitCode, string Output) Wsl(IReadOnlyList<string> args, int timeoutSeconds)
    {
        var psi = new ProcessStartInfo("wsl.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        psi.Environment["WSL_UTF8"] = "1";
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutSeconds * 1000))
        {
            p.Kill(entireProcessTree: true);
            return (-1, "timed out after " + timeoutSeconds + " s");
        }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    private static IReadOnlyList<WslDistroInfo> ListDistros()
    {
        var (exit, output) = Wsl(["--list", "--verbose"], 60);
        return exit == 0 ? HostSurveyParsers.ParseWslListVerbose(output) : [];
    }

    private static long FreeBytes(string path) => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;

    private static long FolderBytes(string dir) =>
        Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;

    private static string Tail(string text) => text.Length <= 800 ? text : text[^800..];

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }
}
