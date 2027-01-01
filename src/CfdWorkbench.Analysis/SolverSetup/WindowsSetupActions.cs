using System.Runtime.Versioning;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.SolverSetup;

/// <summary>
/// The setup executor's real actions on this computer (Ruling 340): each member calls the existing adapter, so the pinned hashes,
/// HTTPS, the owned-parent check and the argv-only process runner apply unchanged. Only the product's own service and the console
/// verb construct it; checks drive the executor over a stub.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSetupActions : ISetupActions
{
    private readonly SetupExecutorOptions options;
    private readonly IHostSurveyProbe surveyProbe;
    private readonly IProcessRunner runner;
    private readonly SolverLauncher launcher;

    public WindowsSetupActions(SetupExecutorOptions options, IHostSurveyProbe? surveyProbe = null, IProcessRunner? runner = null)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        options.Validate();
        this.surveyProbe = surveyProbe ?? new WindowsHostSurveyProbe();
        this.runner = runner ?? new SystemProcessRunner();
        launcher = new SolverLauncher(options.LauncherRoot, this.runner);
    }

    public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null) => surveyProbe.SurveyAsync(cancellationToken, watcher);

    public long? FreeBytes(string folder)
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public Task<bool> FileMatchesPinAsync(string path, RoutePin pin, CancellationToken cancellationToken) =>
        Task.Run(() => File.Exists(path) && new FileInfo(path).Length == pin.SizeBytes &&
                       string.Equals(SolverLauncher.ComputeFileSha256(path), pin.Sha256, StringComparison.OrdinalIgnoreCase), cancellationToken);

    public Task<AdapterStepResult> DownloadAsync(RoutePin pin, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken) =>
        WindowsSetupAdapters.DownloadAndVerifyAsync(new Uri(pin.Url), destinationPath, pin.Sha256, pin.SizeBytes, progress, cancellationToken, pace: options.Pace);

    public Task<(AdapterStepResult Result, byte[]? Bytes)> FetchAsync(Uri url, TimeSpan limit, CancellationToken cancellationToken) =>
        WindowsSetupAdapters.FetchHttpsAsync(url, 65536, cancellationToken, limit: limit);

    public Task<AdapterStepResult> EnableWslElevatedAsync(CancellationToken cancellationToken) =>
        WindowsSetupAdapters.RunElevatedWslEnableAsync(cancellationToken);

    public Task<AdapterStepResult> ImportAsync(string distro, string folder, string imagePath, TimeSpan limit, CancellationToken cancellationToken) =>
        WindowsSetupAdapters.RunWslImportStepAsync(distro, folder, imagePath, runner, cancellationToken, limit);

    public async Task<AdapterStepResult> UnregisterAsync(string distro, TimeSpan limit, CancellationToken cancellationToken)
    {
        // The executor has just read setup's mark inside this Linux. Here once more: only the executor's own target, and only while WSL
        // keeps its disk in setup's import folder, so a slip upstream or a run from another app root cannot reach another distro.
        if (!string.Equals(distro, options.DistroName, StringComparison.Ordinal))
            throw new Core.ContractError("SETUP-DISTRO-NAME", $"Setup removes only the distro it makes ('{options.DistroName}').");
        if (!SetupExecutor.SamePath(await DistroBasePathAsync(distro, cancellationToken).ConfigureAwait(false), options.ImportFolder))
            throw new Core.ContractError("SETUP-DISTRO-NOT-OURS", $"'{distro}' does not keep its disk in setup's folder, so setup does not remove it.");
        return await WindowsSetupAdapters.UnregisterWslDistroAsync(distro, WorkingDirectory(), limit, runner, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// WSL's own record of a distro, read-only: the BasePath of the HKCU Lxss entry whose DistributionName is <paramref name="distro"/>.
    /// assume: WSL 2 keeps one Lxss subkey per registered distro with DistributionName and BasePath values (seen on this laptop's
    /// WSL 2.x, 2026-12-16); if a WSL release moves them, every distro reads as not setup's and setup removes nothing.
    /// </summary>
    public Task<string?> DistroBasePathAsync(string distro, CancellationToken cancellationToken)
    {
        using var lxss = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss", writable: false);
        if (lxss is null) return Task.FromResult<string?>(null);
        foreach (string id in lxss.GetSubKeyNames())
        {
            using var entry = lxss.OpenSubKey(id, writable: false);
            if (entry?.GetValue("DistributionName") is string name && string.Equals(name, distro, StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(entry.GetValue("BasePath") as string);
        }
        return Task.FromResult<string?>(null);
    }

    public Task<ProcessRunResult> RunAsRootAsync(string distro, IReadOnlyList<string> argv, TimeSpan timeout, CancellationToken cancellationToken)
    {
        // Setup never changes a distro it did not make: there (the hand-installed one) only the read-only commands run.
        if (!string.Equals(distro, options.DistroName, StringComparison.Ordinal) && !SetupCommands.ReadOnlyRootCommands.Any(argv.SequenceEqual))
            throw new Core.ContractError("SETUP-DISTRO-NAME", $"Setup only reads '{distro}', which it did not make.");
        return WindowsSetupAdapters.RunWslAsRootAsync(distro, argv, WorkingDirectory(), timeout, runner, cancellationToken);
    }

    public Task<SolverLaunchResult> IdentifyAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken) =>
        launcher.IdentifyOpenFoamAsync(SetupOs.Windows, distro, runKey, expectedBuildId, cancellationToken, limit);

    public async Task<SolverLaunchResult> SmokeAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken)
    {
        try
        {
            return await launcher.RunOpenFoamSmokeAsync(SetupOs.Windows, distro, runKey, expectedBuildId, perStepTimeout: limit, cancellationToken: cancellationToken);
        }
        finally
        {
            launcher.SafeDeleteRunDirectory(runKey);
        }
    }

    private string WorkingDirectory()
    {
        Directory.CreateDirectory(options.AppRoot);
        return options.AppRoot;
    }
}
