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

    public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken) => surveyProbe.SurveyAsync(cancellationToken);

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
        WindowsSetupAdapters.DownloadAndVerifyAsync(new Uri(pin.Url), destinationPath, pin.Sha256, pin.SizeBytes, progress, cancellationToken);

    public Task<(AdapterStepResult Result, byte[]? Bytes)> FetchAsync(Uri url, CancellationToken cancellationToken) =>
        WindowsSetupAdapters.FetchHttpsAsync(url, 65536, cancellationToken);

    public Task<AdapterStepResult> EnableWslElevatedAsync(CancellationToken cancellationToken) =>
        WindowsSetupAdapters.RunElevatedWslEnableAsync(cancellationToken);

    public Task<AdapterStepResult> ImportAsync(string distro, string folder, string imagePath, CancellationToken cancellationToken) =>
        WindowsSetupAdapters.RunWslImportStepAsync(distro, folder, imagePath, runner, cancellationToken);

    public Task<AdapterStepResult> UnregisterAsync(string distro, CancellationToken cancellationToken)
    {
        // The executor removes only its own target; this refuses any other name, so a slip upstream cannot reach another distro.
        if (!string.Equals(distro, options.DistroName, StringComparison.Ordinal))
            throw new Core.ContractError("SETUP-DISTRO-NAME", $"Setup removes only the distro it makes ('{options.DistroName}').");
        return WindowsSetupAdapters.UnregisterWslDistroAsync(distro, WorkingDirectory(), runner, cancellationToken);
    }

    public Task<ProcessRunResult> RunAsRootAsync(string distro, IReadOnlyList<string> argv, TimeSpan timeout, CancellationToken cancellationToken) =>
        WindowsSetupAdapters.RunWslAsRootAsync(distro, argv, WorkingDirectory(), timeout, runner, cancellationToken);

    public Task<SolverLaunchResult> IdentifyAsync(string distro, string runKey, string? expectedBuildId, CancellationToken cancellationToken) =>
        launcher.IdentifyOpenFoamAsync(SetupOs.Windows, distro, runKey, expectedBuildId, cancellationToken);

    public async Task<SolverLaunchResult> SmokeAsync(string distro, string runKey, string? expectedBuildId, CancellationToken cancellationToken)
    {
        try
        {
            return await launcher.RunOpenFoamSmokeAsync(SetupOs.Windows, distro, runKey, expectedBuildId, cancellationToken: cancellationToken);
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
