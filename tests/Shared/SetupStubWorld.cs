using System.Runtime.CompilerServices;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Tests.Shared;

/// <summary>A fake ARM64 Windows computer. Inside a distro it answers only the typed commands of <see cref="SetupCommands"/>.</summary>
internal sealed class SetupStubWorld : ISetupActions
{
    private sealed class Distro
    {
        public string? SourceList;
        public bool Keyring;
        public bool IndexUpdated;
        public bool Installed;
        public int Version = 2;
        public string? Mark;
        /// <summary>WSL's id of this registration: every import makes a new one.</summary>
        public string Registration = Guid.NewGuid().ToString("B");
    }

    private readonly Dictionary<string, Distro> distros = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> verified = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> basePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly RouteDefinition route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);

    public bool WslOn { get; set; } = true;
    public bool RebootPending { get; set; }
    /// <summary>WSL gives no answer to the survey: neither its state nor its list is known.</summary>
    public bool Silent { get; set; }
    /// <summary>What each next package install fails with, in turn; then it works.</summary>
    public Queue<string> InstallErrors { get; } = new();
    /// <summary>What every package install fails with; null: it works.</summary>
    public string? InstallErrorAlways { get; set; }
    /// <summary>Runs when an index refresh worked.</summary>
    public Action? OnUpdate { get; set; }
    /// <summary>The index refresh reaches nothing, warns and ends with 0, as apt does.</summary>
    public bool UpdateOnlyWarns { get; set; }
    /// <summary>The default WSL version the survey read; null: it could not read one.</summary>
    public int? DefaultVersion { get; set; } = 2;
    /// <summary>The organisation's policy turns WSL off.</summary>
    public bool WslBlockedByPolicy { get; set; }
    /// <summary>Whether Windows' virtual machine service is installed.</summary>
    public bool? VirtualMachineService { get; set; } = true;
    /// <summary>Windows' number of this boot.</summary>
    public long BootId { get; private set; } = 7;
    /// <summary>The WSL version an import makes, whatever it was asked for.</summary>
    public int ImportedVersion { get; set; } = 2;
    /// <summary>The person restarts Windows.</summary>
    public void RestartWindows()
    {
        BootId++;
        uptimeMs = 60_000;
    }
    private long uptimeMs = 3_600_000;
    /// <summary>The limit each call was given, in order.</summary>
    public List<TimeSpan> Limits { get; } = [];
    public long? Free { get; set; } = 200_000_000_000L;
    public string? FailStep { get; set; }
    public string? StopAfter { get; set; }
    public string? HangUntilCancelled { get; set; }
    public bool DeclineElevation { get; set; }
    /// <summary>The bytes the key URL answers with; null: the real key.</summary>
    public byte[]? Key { get; set; }
    /// <summary>A name someone creates by hand while the download runs.</summary>
    public string? TakeNameDuringDownload { get; set; }
    /// <summary>The target name is created by hand in the moment before WSL imports it.</summary>
    public bool TakeNameAtImport { get; set; }
    /// <summary>Something tries to change the checked image while WSL imports it.</summary>
    public bool TamperAtImport { get; set; }
    /// <summary>Whether that change was refused by the file system.</summary>
    public bool? TamperBlocked { get; private set; }
    /// <summary>The index's SHA-256 for openfoam2512-common; null: the published one.</summary>
    public string? CommonSha { get; set; }
    public int ElevationCalls { get; private set; }
    public List<string> Calls { get; } = [];
    public List<string> Unregistered { get; } = [];
    public TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A distro made by someone else: its disk is in a folder setup does not own.</summary>
    public void AddDistro(string name)
    {
        distros[name] = new Distro();
        basePaths[name] = @"D:\elsewhere\wsl\" + name;
    }

    public void PreInstall(string name)
    {
        basePaths[name] = @"D:\elsewhere\wsl\" + name;
        distros[name] = new Distro { SourceList = SetupCommands.SourceLine(SetupArch.Arm64), Keyring = true, IndexUpdated = true, Installed = true };
    }

    public IReadOnlyList<string> DistroNames() => distros.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList();

    public HostSurveyFact Survey() => Silent ? Known() with { WslAvailable = null, WslDefaultVersion = null, WslDistros = [] } : Known();

    private HostSurveyFact Known() => new(
        "survey-" + Guid.NewGuid().ToString("N")[..8], DateTimeOffset.UtcNow, SetupOs.Windows, "Windows 11", 26100, SetupArch.Arm64,
        Free, RebootPending, true, true, WslOn, WslOn ? DefaultVersion : null,
        distros.Select(d => new WslDistroInfo(d.Key, "Stopped", d.Value.Version, false, RegistrationUnreadable ? null : d.Value.Registration)).ToList(), [], "Stub", WslBlockedByPolicy, false, 10,
        VirtualMachineService, BootId, uptimeMs += 1000);

    /// <summary>A stop after the step's work landed: the run parks for ever, as a killed process would.</summary>
    private async Task Park(string step)
    {
        if (StopAfter != step) return;
        Stopped.TrySetResult();
        await Task.Delay(Timeout.Infinite, CancellationToken.None);
    }

    /// <summary>A step that waits until the user stops the run.</summary>
    private async Task Hang(string step, CancellationToken ct)
    {
        if (HangUntilCancelled != step) return;
        Stopped.TrySetResult();
        await Task.Delay(Timeout.Infinite, ct);
    }

    public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null) => Task.FromResult(Survey());

    public long? FreeBytes(string folder) => Free;

    public Task<bool> FileMatchesPinAsync(string path, RoutePin pin, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(path) && verified.Contains(path));

    public async Task<AdapterStepResult> DownloadAsync(RoutePin pin, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        Calls.Add("download " + pin.Id);
        if (!pin.Url.StartsWith("https://", StringComparison.Ordinal)) throw new InvalidOperationException("not HTTPS");
        if (FailStep == "wsl.base.download") return new AdapterStepResult(false, "net.offline", "offline");
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        File.WriteAllText(destinationPath, "stub image " + pin.Sha256);
        verified.Add(destinationPath);
        if (TakeNameDuringDownload is { } taken) AddDistro(taken);
        progress?.Report(new DownloadProgress(pin.SizeBytes, pin.SizeBytes));
        DownloadReached.TrySetResult();
        if (DownloadGate is { } gate) await gate.Task;
        await Park("wsl.base.download");
        return new AdapterStepResult(true, null, "ok", BytesDownloaded: pin.SizeBytes);
    }

    public Task<(AdapterStepResult Result, byte[]? Bytes)> FetchAsync(Uri url, TimeSpan limit, CancellationToken cancellationToken)
    {
        Calls.Add("fetch " + url);
        Limits.Add(limit);
        if (url.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("not HTTPS");
        byte[] key = Key ?? SigningKey();
        return Task.FromResult<(AdapterStepResult, byte[]?)>((new AdapterStepResult(true, null, "ok", key.Length), key));
    }

    public Task<AdapterStepResult> EnableWslElevatedAsync(CancellationToken cancellationToken)
    {
        Calls.Add("elevate wsl.exe " + string.Join(' ', SetupCommands.WslEnableArguments));
        ElevationCalls++;
        return Task.FromResult(DeclineElevation
            ? new AdapterStepResult(false, "win.uac-declined", "no", ExitCode: 1223)
            : new AdapterStepResult(true, null, "ok", ExitCode: 0));
    }

    public async Task<AdapterStepResult> ImportAsync(string distro, string folder, string imagePath, TimeSpan limit, CancellationToken cancellationToken)
    {
        Calls.Add("import " + distro);
        Limits.Add(limit);
        if (TakeNameAtImport) AddDistro(distro);
        if (TamperAtImport)
        {
            try
            {
                File.AppendAllText(imagePath, "swapped");
                TamperBlocked = false;
            }
            catch (IOException) { TamperBlocked = true; }
        }
        // WSL's ERROR_ALREADY_EXISTS, as WindowsSetupAdapters.ClassifyWindowsFailure reads it.
        if (distros.ContainsKey(distro)) return new AdapterStepResult(false, "wsl.name-taken", "Wsl/Service/RegisterDistro/ERROR_ALREADY_EXISTS", ExitCode: -1);
        if (!verified.Contains(imagePath)) return new AdapterStepResult(false, "wsl.import-failed", "no image", ExitCode: 1);
        distros[distro] = new Distro { Version = ImportedVersion };
        basePaths[distro] = folder;
        await Park("wsl.base.import");
        return FailStep == "wsl.base.import"
            ? new AdapterStepResult(false, "wsl.import-failed", "half made", ExitCode: 1)
            : new AdapterStepResult(true, null, "ok", ExitCode: 0);
    }

    public async Task<AdapterStepResult> UnregisterAsync(string distro, string registrationId, TimeSpan limit, CancellationToken cancellationToken)
    {
        Calls.Add("unregister " + distro);
        Limits.Add(limit);
        Unregistered.Add(distro);
        if (UnregisterGate is { } gate) await gate.Task;
        basePaths.Remove(distro);
        return distros.Remove(distro)
            ? new AdapterStepResult(true, null, "ok", ExitCode: 0)
            : new AdapterStepResult(false, "unknown", "not there", ExitCode: 1);
    }

    /// <summary>How long WSL's record takes to be read.</summary>
    public TimeSpan RegistrationReadTakes { get; set; }

    /// <summary>Reading the registration of a Linux that is there fails.</summary>
    public bool RegistrationThrows { get; set; }

    public async Task<WslRegistration?> RegistrationAsync(string distro, CancellationToken cancellationToken)
    {
        if (RegistrationThrows && distros.ContainsKey(distro)) throw new IOException("stub: the registry cannot be read");
        if (RegistrationReadTakes > TimeSpan.Zero) await Task.Delay(RegistrationReadTakes, CancellationToken.None).ConfigureAwait(false);
        var now = !RegistrationUnreadable && distros.TryGetValue(distro, out var d) ? new WslRegistration(d.Registration, basePaths.GetValueOrDefault(distro)) : null;
        if (now is not null) Once(ref afterRegistrationRead);
        return now;
    }

    /// <summary>WSL's record of its registrations cannot be read.</summary>
    public bool RegistrationUnreadable { get; set; }

    private Action? afterRegistrationRead, afterMarkRead;
    /// <summary>Runs once, right after the next look at a registration that is there.</summary>
    public Action? AfterRegistrationRead { set => afterRegistrationRead = value; }
    /// <summary>Runs once, right after the next read of the mark.</summary>
    public Action? AfterMarkRead { set => afterMarkRead = value; }

    private static void Once(ref Action? action)
    {
        var now = action;
        action = null;
        now?.Invoke();
    }

    /// <summary>
    /// Someone removes setup's distro by hand and makes another of the same name, elsewhere or in the very folder setup used. A copy is
    /// setup's own, exported before and imported again: everything in it comes along, setup's mark too, and WSL gives it a new id.
    /// </summary>
    /// <summary>The person removes the Linux.</summary>
    public void RemoveByHand(string name)
    {
        distros.Remove(name);
        basePaths.Remove(name);
    }

    public void ReplaceByHand(string name, bool sameFolder = false, bool copy = false)
    {
        string? folder = sameFolder ? basePaths[name] : null;
        var was = distros[name];
        distros.Remove(name);
        AddDistro(name);
        if (folder is not null) basePaths[name] = folder;
        if (!copy) return;
        var now = distros[name];
        (now.SourceList, now.Keyring, now.IndexUpdated, now.Installed, now.Mark) = (was.SourceList, was.Keyring, was.IndexUpdated, was.Installed, was.Mark);
    }

    /// <summary>The Linux as an older version of the app made it: without a mark.</summary>
    public void ForgetMark(string name) => distros[name].Mark = null;
    public string? MarkOf(string name) => distros[name].Mark;
    /// <summary>WSL fails at reading the mark, as it does when a Linux does not start.</summary>
    public bool MarkUnreadable { get; set; }

    /// <summary>The download ends when this does, whatever is cancelled meanwhile.</summary>
    public TaskCompletionSource? DownloadGate { get; set; }
    public TaskCompletionSource DownloadReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>The removal ends when this does, whatever is cancelled meanwhile.</summary>
    public TaskCompletionSource? UnregisterGate { get; set; }

    public async Task<ProcessRunResult> RunAsRootAsync(string distro, IReadOnlyList<string> argv, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Calls.Add("root " + distro + " " + string.Join(' ', argv));
        Limits.Add(timeout);
        if (!distros.TryGetValue(distro, out var d)) return Result(1, "", "no such distro");
        foreach (string a in argv)
            if (a.Contains(';', StringComparison.Ordinal) || a.Contains("&&", StringComparison.Ordinal) || a == "-c" || a.EndsWith("/sh", StringComparison.Ordinal))
                throw new InvalidOperationException("a shell-shaped argument: " + a);

        if (argv.SequenceEqual(SetupCommands.ReadMark))
        {
            var read = MarkUnreadable ? Result(-1, "", "Wsl/Service/CreateInstance/E_FAIL")
                : d.Mark is null ? Result(1, "", "No such file or directory") : Result(0, d.Mark + "\n");
            Once(ref afterMarkRead);
            return read;
        }
        if (argv.SequenceEqual(SetupCommands.ReadSourceList))
            return d.SourceList is null ? Result(1, "", "No such file") : Result(0, d.SourceList + "\n");
        if (argv.SequenceEqual(SetupCommands.IndexEntry))
            return d.IndexUpdated
                ? Result(0, $"Package: openfoam2512\nVersion: {SetupCommands.OpenFoamPackageVersion}\nArchitecture: arm64\nSHA256: {Deb().Sha256}\n")
                : Result(100, "", "E: No packages found");
        if (argv.SequenceEqual(SetupCommands.CommonIndexEntry))
            return d.IndexUpdated
                ? Result(0, $"Package: openfoam2512-common\nVersion: {SetupCommands.OpenFoamPackageVersion}\nArchitecture: all\nSHA256: {CommonSha ?? SetupCommands.OpenFoamCommonSha256}\n")
                : Result(100, "", "E: No packages found");
        if (argv.SequenceEqual(SetupCommands.InstalledQuery))
            return d.Installed ? Result(0, $"openfoam2512 {SetupCommands.OpenFoamPackageVersion} ii\nopenfoam2512-common {SetupCommands.OpenFoamPackageVersion} ii\n") : Result(1, "", "no packages");
        if (argv.Count == 6 && argv.Take(4).SequenceEqual(SetupCommands.Place("x", "y").Take(4)))
        {
            string windowsPath = char.ToUpperInvariant(argv[4][5]) + ":" + argv[4][6..].Replace('/', '\\');
            if (!File.Exists(windowsPath)) return Result(1, "", "install: cannot stat");
            if (argv[5] == SetupCommands.KeyringPath)
            {
                if (OpenPgpKey.PrimaryFingerprint(File.ReadAllBytes(windowsPath)) != RouteCatalogue.OpenFoamGpgFingerprint) return Result(1, "", "bad key");
                d.Keyring = true;
            }
            else if (argv[5] == SetupCommands.MarkPath)
            {
                d.Mark = File.ReadAllText(windowsPath).Trim();
                await Park("mark");
            }
            else if (argv[5] == SetupCommands.SourceListPath) d.SourceList = File.ReadAllText(windowsPath).Trim();
            else throw new InvalidOperationException("an unexpected destination: " + argv[5]);
            return Result(0, "");
        }
        if (argv.SequenceEqual(SetupCommands.AptGetUpdate))
        {
            await Hang("of.repo", cancellationToken);
            if (FailStep == "of.repo") return Result(100, "", "Could not resolve 'dl.openfoam.com'");
            if (!d.Keyring || d.SourceList != SetupCommands.SourceLine(SetupArch.Arm64)) return Result(100, "", "NO_PUBKEY");
            if (UpdateOnlyWarns) return Result(0, "", "W: Some index files failed to download. They have been ignored, or old ones used instead.");
            d.IndexUpdated = true;
            OnUpdate?.Invoke();
            var result = Result(0, "Fetched 285 kB in 2s (142 kB/s)\n");
            await Park("of.repo");
            return result;
        }
        if (argv.SequenceEqual(SetupCommands.AptGetInstall))
        {
            string? error = InstallErrorAlways ?? (InstallErrors.TryDequeue(out string? once) ? once : null);
            if (error is not null) return Result(100, "", error);
            if (FailStep == "of.install") return Result(100, "", "E: Version '2512.0-2' for 'openfoam2512' was not found");
            if (!d.IndexUpdated) return Result(100, "", "E: Unable to locate package");
            d.Installed = true;
            await Park("of.install");
            return Result(0, "Fetched 63.2 MB in 9s (7,012 kB/s)\n");
        }
        if (argv.SequenceEqual(SetupCommands.RepairPackages)) return Result(0, "");
        throw new InvalidOperationException("an untyped command: " + string.Join(' ', argv));
    }

    public async Task<SolverLaunchResult> IdentifyAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken)
    {
        Calls.Add("identify " + distro);
        Limits.Add(limit);
        if (!distros.TryGetValue(distro, out var d) || !d.Installed) return Launch(false, "smoke.banner");
        await Park("of.identify");
        return FailStep == "of.identify"
            ? Launch(false, "smoke.banner")
            : Launch(true, null, expectedBuildId);
    }

    public async Task<SolverLaunchResult> SmokeAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken)
    {
        Calls.Add("smoke " + distro);
        Limits.Add(limit);
        if (!distros.TryGetValue(distro, out var d) || !d.Installed) return Launch(false, "smoke.banner");
        await Park("smoke.openfoam");
        return FailStep == "smoke.openfoam"
            ? Launch(false, "smoke.scalar")
            : Launch(true, null, expectedBuildId, 0.222158);
    }

    private RoutePin Deb() => RouteCatalogue.PinsFor(route, SetupArch.Arm64).Single(p => p.FileName.EndsWith(".deb", StringComparison.Ordinal));

    private static ProcessRunResult Result(int exit, string stdout, string stderr = "") => new(exit, stdout, stderr, false, false, 5);

    private static SolverLaunchResult Launch(bool ok, string? cause, string? build = null, double? courant = null) =>
        new(ok, ok ? 0 : 1, ok ? "Disallowing" : null, build, courant, cause, ok ? "ok" : "failed", "", 1500);

    /// <summary>The signing key as fetched on 2026-12-16 (tests/CfdWorkbench.Analysis.Tests/Fixtures/setup).</summary>
    public static byte[] SigningKey() =>
        File.ReadAllBytes(Path.Combine(RepoRoot(), "tests", "CfdWorkbench.Analysis.Tests", "Fixtures", "setup", "openfoam-pubkey.asc"));

    private static string RepoRoot([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}
