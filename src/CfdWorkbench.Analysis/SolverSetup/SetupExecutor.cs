using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.SolverSetup;

/// <summary>
/// What the setup executor does to the computer, one member per adapter (Ruling 340). <see cref="WindowsSetupActions"/> is the real
/// one; checks drive the executor end to end over a stub. Every member is typed: no member takes command text. A <c>limit</c> is
/// <see cref="Timeout.InfiniteTimeSpan"/> where a person sees the wait and can stop it.
/// </summary>
public interface ISetupActions
{
    Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null);
    /// <summary>Free bytes on the drive holding <paramref name="folder"/>, or null when it cannot be read.</summary>
    long? FreeBytes(string folder);
    /// <summary>True when the file exists with the pin's size and SHA-256.</summary>
    Task<bool> FileMatchesPinAsync(string path, RoutePin pin, CancellationToken cancellationToken);
    Task<AdapterStepResult> DownloadAsync(RoutePin pin, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken);
    Task<(AdapterStepResult Result, byte[]? Bytes)> FetchAsync(Uri url, TimeSpan limit, CancellationToken cancellationToken);
    /// <summary>The one elevated action: Windows' administrator prompt turns on WSL.</summary>
    Task<AdapterStepResult> EnableWslElevatedAsync(CancellationToken cancellationToken);
    Task<AdapterStepResult> ImportAsync(string distro, string folder, string imagePath, TimeSpan limit, CancellationToken cancellationToken);
    Task<AdapterStepResult> UnregisterAsync(string distro, CancellationToken cancellationToken);
    /// <summary>The folder WSL keeps the distro's disk in (its BasePath), or null when no distro has that name.</summary>
    Task<string?> DistroBasePathAsync(string distro, CancellationToken cancellationToken);
    Task<ProcessRunResult> RunAsRootAsync(string distro, IReadOnlyList<string> argv, TimeSpan timeout, CancellationToken cancellationToken);
    Task<SolverLaunchResult> IdentifyAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken);
    Task<SolverLaunchResult> SmokeAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken);
}

/// <summary>
/// Where the executor works and which distro it makes. The product's distro is <see cref="RouteCatalogue.WslDistroName"/>; a proof
/// may name a scratch distro starting <see cref="ScratchPrefix"/>, which no run ever picks. No other name is accepted.
/// </summary>
public sealed record SetupExecutorOptions(string AppRoot, string DistroName)
{
    public const string ScratchPrefix = "cfdw-setupproof-";
    private static readonly Regex ScratchName = new("^cfdw-setupproof-[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant);

    /// <summary>The app-owned folder: <c>%LOCALAPPDATA%\CFD Workbench</c>.</summary>
    public static string DefaultAppRoot() => Path.GetDirectoryName(SetupFactStore.DefaultStoreDirectory())!;

    public static SetupExecutorOptions Product() => new(DefaultAppRoot(), RouteCatalogue.WslDistroName);

    /// <summary>When waits are said and how often they are looked at; checks set a fast one.</summary>
    public SetupPace Pace { get; init; } = SetupPace.Normal;

    public string CacheFolder => Path.Combine(AppRoot, "cache");
    public string ImportFolder => Path.Combine(AppRoot, "wsl", DistroName);
    public string StagingFolder => Path.Combine(AppRoot, "solver-setup", "staging");
    public string LauncherRoot => Path.Combine(AppRoot, "solver-setup");

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(AppRoot) || !Path.IsPathFullyQualified(AppRoot))
            throw new ContractError("SETUP-ROOT", "The setup folder must be a full path.");
        if (!string.Equals(DistroName, RouteCatalogue.WslDistroName, StringComparison.Ordinal) && !ScratchName.IsMatch(DistroName))
            throw new ContractError("SETUP-DISTRO-NAME",
                $"Setup makes only '{RouteCatalogue.WslDistroName}', or a proof's scratch distro named '{ScratchPrefix}...'.");
    }
}

/// <summary>One step as it is happening (Running) or as it ended (Outcome set); <paramref name="Wait"/> is set while it only waits.</summary>
public sealed record SetupProgress(
    string StepId, int StepNumber, int TotalSteps, string Title, StepOutcome? Outcome, string Message, long? BytesDone, long? BytesTotal,
    SetupWait? Wait = null);

/// <summary>One step's outcome on the normal path: its time, bytes and outcome (Ruling 340), and the line both surfaces show.</summary>
public sealed record SetupStepReport(
    string StepId, int StepNumber, string Title, StepOutcome Outcome, long DurationMs, long Bytes, string? CauseCode, string Message,
    string? Target);

public enum SetupRunOutcome
{
    /// <summary>The smoke passed: the solver is ready.</summary>
    Ready,
    /// <summary>The next step needs the user's go (the window runs one step per click).</summary>
    Paused,
    /// <summary>Windows needs a restart before setup can go on.</summary>
    NeedsRestart,
    /// <summary>A step failed, was refused or was declined; the last report says why.</summary>
    Stopped,
    /// <summary>The user stopped the run.</summary>
    Cancelled,
    /// <summary>Remove finished.</summary>
    Removed
}

public sealed record SetupRunResult(
    SetupRunOutcome Outcome,
    IReadOnlyList<SetupStepReport> Steps,
    IReadOnlyList<string> RemovedByCleanup,
    string? SolverDistro,
    long TotalMs)
{
    public SetupStepReport? Last => Steps.Count > 0 ? Steps[^1] : null;
}

/// <summary>
/// The guided Solver setup's step executor (Ruling 340, FR-113): no UI in it, so the window and the console drive the same code.
/// Each catalogue step of the WSL OpenFOAM route is a typed handler: it checks its own result first and records <c>Skipped</c> when
/// done (resume), otherwise runs through the existing adapters with pinned hashes, HTTPS and the signed repository key. It never
/// touches a distro it did not make: an existing target name stops the run and says so, and a failed or cancelled run removes only
/// what that run made. Every step records its time, bytes and outcome as an <see cref="EnvironmentStepFact"/>.
/// </summary>
/// <summary>
/// A distro's OpenFOAM packages against the pins, read only (Ruling 346 D4): the installed versions, and the signed index's
/// Architecture and SHA-256 for openfoam2512 and openfoam2512-common.
/// </summary>
internal sealed record PackageCheck(string Distro, bool Installed, string? IndexArch, string? IndexSha256, bool MainMatchesPin, bool CommonMatchesPin)
{
    public bool Matches => Installed && MainMatchesPin && CommonMatchesPin;
}

public sealed class SetupExecutor
{
    private const string Backend = "OpenFOAM";
    private const string Version = "v2512";
    private const long SigningKeyMaxBytes = 65536;
    private static readonly Regex FetchedLine = new(@"Fetched ([0-9][0-9,.]*) ?(B|kB|MB|GB)\b", RegexOptions.CultureInvariant);

    private readonly SetupFactStore store;
    private readonly ISetupActions actions;
    private readonly SetupExecutorOptions options;

    public SetupExecutor(SetupFactStore store, ISetupActions actions, SetupExecutorOptions options)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.actions = actions ?? throw new ArgumentNullException(nameof(actions));
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        options.Validate();
    }

    public SetupExecutorOptions Options => options;

    /// <summary>The bytes of the images setup keeps in its cache (finished or part-downloaded); 0 when there are none.</summary>
    public long CachedBytes() => CachedFiles().Sum(path => new FileInfo(path).Length);

    private IEnumerable<string> CachedFiles() =>
        RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId).Pins
            .Where(p => p.FileName.EndsWith(".wsl", StringComparison.Ordinal))
            .SelectMany(p => new[] { Path.Combine(options.CacheFolder, p.FileName), Path.Combine(options.CacheFolder, p.FileName + ".part") })
            .Where(File.Exists)
            .ToList();

    /// <summary>
    /// Ruling 346 D4: reads a distro's packages against this processor's pins and changes nothing, in the distro or in the store.
    /// Three read-only commands run as root: dpkg-query and apt-cache show for each package. Internal: the live proof and the stub
    /// check call it; the run itself checks a hand-installed distro read-only in of.install.
    /// </summary>
    internal async Task<PackageCheck> CheckPackagesAsync(string distro, SetupArch arch, CancellationToken cancellationToken = default,
        IProgress<SetupWait?>? watcher = null)
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var debPin = RouteCatalogue.PinsFor(route, arch).Single(p => p.FileName.EndsWith(".deb", StringComparison.Ordinal));
        bool installed = await InstalledAsync(distro, watcher, cancellationToken).ConfigureAwait(false);
        var index = await ReadIndexAsync(distro, watcher, cancellationToken).ConfigureAwait(false);
        bool main = index.Arch == SetupCommands.DebArch(arch) && index.Sha is { } sha &&
            SolverLauncher.VerifyInstallIdentity(route, new Dictionary<string, string> { [debPin.Id] = sha }).Verified;
        return new PackageCheck(distro, installed, index.Arch, index.Sha, main, index.CommonMatches);
    }

    /// <summary>
    /// Non-destructively verifies an already-installed qualified WSL 2 OpenFOAM distro (<c>cfdw-openfoam2512</c> or
    /// <c>cfdw-openfoam2512-arm64</c>) using strictly read-only package queries plus <c>Identify</c> and <c>Smoke</c> checks,
    /// recording authentic <see cref="BackendCheckFact"/> entries (<c>SETUP-08</c>) without downloading, importing, or elevating.
    /// </summary>
    public async Task<bool> TryVerifyExistingReadOnlyAsync(HostSurveyFact survey, CancellationToken cancellationToken = default,
        IProgress<SetupWait?>? watcher = null)
    {
        ArgumentNullException.ThrowIfNull(survey);
        if (survey.Os != SetupOs.Windows || Wsl(survey) != WslState.Ready)
            return false;

        string? qualified = RouteCatalogue.QualifiedWslDistro(survey.WslDistros);
        if (string.IsNullOrWhiteSpace(qualified))
            return false;

        var distroInfo = survey.WslDistros.FirstOrDefault(d => string.Equals(d.Name, qualified, StringComparison.OrdinalIgnoreCase));
        if (distroInfo is null || distroInfo.Version < 2)
            return false;

        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        if (!route.SupportedArches.Contains(survey.Arch) || survey.OsBuild < route.MinOsBuild)
            return false;

        if (StepSelector.IsReady(route, store.ReadAll()))
            return true;

        using var hold = TryHoldRunLock();
        if (hold is null)
            return false;

        var pkg = await CheckPackagesAsync(qualified, survey.Arch, cancellationToken, watcher).ConfigureAwait(false);
        if (!pkg.Matches || string.IsNullOrWhiteSpace(pkg.IndexSha256))
            return false;

        var debPin = RouteCatalogue.PinsFor(route, survey.Arch).Single(p => p.FileName.EndsWith(".deb", StringComparison.Ordinal));
        var identity = SolverLauncher.VerifyInstallIdentity(route, new Dictionary<string, string> { [debPin.Id] = pkg.IndexSha256 });
        if (!identity.Verified)
            return false;

        string installRoot = "wsl://" + qualified;
        var idRes = await Seen(watcher, SetupRunCopy.ForStart,
            actions.IdentifyAsync(qualified, RunKey("identify"), route.ExpectedBuildId, Limit(watcher, SolverLimit), cancellationToken)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        store.Append(SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "chk-" + Guid.NewGuid().ToString("N")[..12],
            DateTimeOffset.UtcNow,
            route.Id,
            Backend,
            Version,
            installRoot,
            identity.CombinedIdentitySha256,
            identity.Verified,
            BackendCheckKind.Identify,
            idRes.Succeeded,
            idRes.BuildId,
            idRes.BannerStatus,
            null,
            null,
            null,
            idRes.Succeeded,
            idRes.DurationMs,
            idRes.CauseCode)));
        if (!idRes.Succeeded)
            return false;

        var smRes = await Seen(watcher, SetupRunCopy.ForTest,
            actions.SmokeAsync(qualified, RunKey("smoke"), route.ExpectedBuildId, Limit(watcher, SolverLimit), cancellationToken)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        double reference = route.SmokeScalarReference!.Value;
        double tolerance = route.SmokeRelativeTolerance!.Value;
        bool withinTolerance = smRes.CourantMean is { } c && double.IsFinite(c) && Math.Abs(c - reference) / Math.Abs(reference) <= tolerance;
        bool passed = smRes.Succeeded && withinTolerance;
        string? cause = smRes.Succeeded && !withinTolerance ? "smoke.scalar" : smRes.CauseCode;
        store.Append(SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "chk-" + Guid.NewGuid().ToString("N")[..12],
            DateTimeOffset.UtcNow,
            route.Id,
            Backend,
            Version,
            installRoot,
            identity.CombinedIdentitySha256,
            identity.Verified,
            BackendCheckKind.Smoke,
            passed,
            smRes.BuildId,
            smRes.BannerStatus,
            route.SmokeScalarName,
            smRes.CourantMean,
            tolerance,
            smRes.Succeeded,
            smRes.DurationMs,
            cause)));

        return passed && StepSelector.IsReady(route, store.ReadAll());
    }

    /// <summary>The actions every step acts through (a check confirms the harness's product service holds refusing ones).</summary>
    public ISetupActions Actions => actions;

    /// <summary>The routes this executor runs. The SU2 route has no smoke runner in the product yet, so the app does not run it.</summary>
    public static IReadOnlyList<string> RoutesRun { get; } = [RouteCatalogue.WinWslOpenFoamId];

    /// <summary>The step ids with an executor path: the handler table the run dispatches through, so the two cannot drift.</summary>
    public static IReadOnlyCollection<string> StepIdsRun => Handlers.Keys;

    /// <summary>The undo step ids <see cref="RemoveAsync"/> runs.</summary>
    public static IReadOnlyList<string> UndoStepIdsRun { get; } = ["wsl.unregister", "cache.clear"];

    public static bool HasExecutorPath(string routeId, string stepId) =>
        RoutesRun.Contains(routeId, StringComparer.Ordinal) &&
        (Handlers.ContainsKey(stepId) || UndoStepIdsRun.Contains(stepId, StringComparer.Ordinal));

    private enum VerdictKind { Run, Skip, Refuse, NeedsRestart }

    private sealed record Verdict(VerdictKind Kind, string Message = "", string? CauseCode = null, string? Target = null)
    {
        public static readonly Verdict Run = new(VerdictKind.Run);
        public static Verdict Skip(string message, string? target = null) => new(VerdictKind.Skip, message, null, target);
        public static Verdict Refuse(string cause, string message, string? target = null) => new(VerdictKind.Refuse, message, cause, target);
    }

    private sealed record Done(
        StepOutcome Outcome, string Message, string? CauseCode = null, long Bytes = 0, int? ExitCode = null, string? Excerpt = null,
        bool Elevation = false, string? Target = null);

    private sealed record StepHandler(
        Func<SetupExecutor, RunState, CancellationToken, Task<Verdict>> Check,
        Func<SetupExecutor, RunState, CancellationToken, Task<Done>> Act);

    private enum Origin { None, Made, HalfMade }

    private sealed class RunState(string sessionId, RouteDefinition route, IProgress<SetupProgress>? progress)
    {
        public string SessionId { get; } = sessionId;
        public RouteDefinition Route { get; } = route;
        public IProgress<SetupProgress>? Progress { get; } = progress;
        public HostSurveyFact Survey { get; set; } = null!;
        public RoutePin ImagePin { get; set; } = null!;
        public RoutePin DebPin { get; set; } = null!;
        public RoutePin KeyPin { get; set; } = null!;
        public bool TargetListed { get; set; }
        public Origin TargetOrigin { get; set; }
        /// <summary>A distro a run already uses, set up by hand (not the target): setup changes nothing in it.</summary>
        public string? HandInstalled { get; set; }
        public string SolverDistro { get; set; } = "";
        public bool MayHaveImported { get; set; }
        /// <summary>The target's BasePath is this run's import folder: the one proof that setup made the distro.</summary>
        public bool TargetOwned { get; set; }
        public string? InstallIdentity { get; set; }
        public bool VerifiedInstall { get; set; }
        public StepDefinition Step { get; set; } = null!;
        public int StepNumber { get; set; }
        /// <summary>Set where a person looks on: each wait is said there, and none is ended by a clock.</summary>
        public IProgress<SetupWait?>? Watcher => Progress is null ? null : new InlineProgress<SetupWait?>(wait => Progress.Report(
            new SetupProgress(Step.Id, StepNumber, Route.Steps.Count, Step.Title, null, Step.PlainWhat, null, null, wait)));
    }

    private static readonly TimeSpan SolverLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan QueryLimit = TimeSpan.FromMinutes(2);

    private static TimeSpan Limit(IProgress<SetupWait?>? watcher, TimeSpan unseen) => watcher is null ? unseen : Timeout.InfiniteTimeSpan;

    private Task<T> Seen<T>(IProgress<SetupWait?>? watcher, string what, Task<T> work) =>
        WatchedWait.RunAsync(work, seconds => SetupRunCopy.Waiting(what, seconds), watcher, options.Pace);

    private Task<ProcessRunResult> RootAsync(
        string distro, IReadOnlyList<string> argv, string what, TimeSpan unseen, IProgress<SetupWait?>? watcher, CancellationToken ct) =>
        Seen(watcher, what, actions.RunAsRootAsync(distro, argv, Limit(watcher, unseen), ct));

    /// <summary>
    /// One apt or dpkg command. While the Linux holds its package lock for its own updates, setup waits and tries again: a person who
    /// looks on sees for how long and can stop; where nobody does, it gives up after five minutes and says why.
    /// </summary>
    private async Task<ProcessRunResult> PackagesAsync(RunState s, string stepId, IReadOnlyList<string> argv, string what, TimeSpan unseen, CancellationToken ct)
    {
        var held = Stopwatch.StartNew();
        bool said = false;
        while (true)
        {
            var result = await RootAsync(s.SolverDistro, argv, what, unseen, s.Watcher, ct).ConfigureAwait(false);
            if (result.ExitCode == 0 || WindowsSetupAdapters.ClassifyWindowsFailure(stepId, result.ExitCode, Excerpt(result)) != "apt.locked" ||
                (s.Watcher is null && held.Elapsed > TimeSpan.FromMinutes(5)))
            {
                if (said) s.Watcher?.Report(null);
                return result;
            }
            said = true;
            s.Watcher?.Report(new SetupWait(SetupRunCopy.Waiting(SetupRunCopy.ForLock, (int)held.Elapsed.TotalSeconds)));
            await Task.Delay(options.Pace.LockPoll, ct).ConfigureAwait(false);
        }
    }

    private static readonly Dictionary<string, StepHandler> Handlers = new(StringComparer.Ordinal)
    {
        ["survey.win"] = new((_, _, _) => Task.FromResult(Verdict.Run), (x, s, ct) => x.SurveyAsync(s, ct)),
        ["wsl.enable"] = new((x, s, _) => Task.FromResult(x.CheckWslEnable(s)), (x, s, ct) => x.EnableWslAsync(s, ct)),
        ["os.restart"] = new((x, s, _) => Task.FromResult(x.CheckRestart(s)), (_, _, _) => Task.FromResult(new Done(StepOutcome.NeedsRestart, SetupRunCopy.RestartNeeded))),
        ["wsl.base.download"] = new((x, s, ct) => x.CheckDownloadAsync(s, ct), (x, s, ct) => x.DownloadAsync(s, ct)),
        ["wsl.base.import"] = new((x, s, ct) => x.CheckImportAsync(s, ct), (x, s, ct) => x.ImportAsync(s, ct)),
        ["of.repo"] = new((x, s, ct) => x.CheckRepoAsync(s, ct), (x, s, ct) => x.WriteRepoAsync(s, ct)),
        ["of.install"] = new((x, s, ct) => x.CheckInstallAsync(s, ct), (x, s, ct) => x.InstallAsync(s, ct)),
        ["of.identify"] = new((x, s, _) => Task.FromResult(x.CheckIdentify(s)), (x, s, ct) => x.IdentifyAsync(s, ct)),
        ["smoke.openfoam"] = new((x, s, _) => Task.FromResult(x.CheckSmoke(s)), (x, s, ct) => x.SmokeAsync(s, ct)),
    };

    /// <summary>
    /// Runs the WSL OpenFOAM route from its first step. Each step checks itself first; a step that must act runs only when
    /// <paramref name="mayRun"/> says so (the window: the step whose card the user started; the console: every step it printed),
    /// else the run pauses there. A failed, refused, declined or cancelled run removes only what this run made.
    /// </summary>
    public async Task<SetupRunResult> RunAsync(
        string sessionId,
        Func<StepDefinition, bool> mayRun,
        IProgress<SetupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(mayRun);
        var total = Stopwatch.StartNew();
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var reports = new List<SetupStepReport>();
        var removed = new List<string>();
        using var hold = TryHoldRunLock();
        if (hold is null)
        {
            reports.Add(new SetupStepReport(route.Steps[0].Id, 1, route.Steps[0].Title, StepOutcome.Refused, 0, 0, null, SetupRunCopy.BusyElsewhere, null));
            return new SetupRunResult(SetupRunOutcome.Stopped, reports, removed, null, total.ElapsedMilliseconds);
        }
        // This run holds the lock, so an attempt still open in the store belongs to a run that was stopped (resume).
        store.RecoverInterruptedOnLaunch();

        var state = new RunState(sessionId, route, progress);
        var outcome = SetupRunOutcome.Ready;
        for (int i = 0; i < route.Steps.Count; i++)
        {
            var step = route.Steps[i];
            state.Step = step;
            state.StepNumber = i + 1;
            var handler = Handlers[step.Id];
            var watch = Stopwatch.StartNew();
            var started = DateTimeOffset.UtcNow;
            Report(state, null, step.PlainWhat, null, null);
            EnvironmentStepFact? open = null;
            Done done;
            try
            {
                var verdict = await handler.Check(this, state, cancellationToken).ConfigureAwait(false);
                if (verdict.Kind == VerdictKind.Skip)
                {
                    reports.Add(Record(state, null, started, watch, new Done(StepOutcome.Skipped, verdict.Message, Target: verdict.Target)));
                    continue;
                }
                if (verdict.Kind == VerdictKind.Refuse)
                {
                    reports.Add(Record(state, null, started, watch, new Done(StepOutcome.Refused, verdict.Message, verdict.CauseCode, Target: verdict.Target)));
                    removed.AddRange(await CleanupAsync(state).ConfigureAwait(false));
                    outcome = SetupRunOutcome.Stopped;
                    break;
                }
                if (verdict.Kind == VerdictKind.NeedsRestart)
                {
                    reports.Add(Record(state, null, started, watch, new Done(StepOutcome.NeedsRestart, verdict.Message)));
                    outcome = SetupRunOutcome.NeedsRestart;
                    break;
                }
                if (step.Kind != StepKind.Survey && !mayRun(step))
                {
                    outcome = SetupRunOutcome.Paused;
                    break;
                }
                open = Open(state, started);
                done = await handler.Act(this, state, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                removed.AddRange(await CleanupAsync(state).ConfigureAwait(false));
                string line = removed.Count > 0 ? SetupRunCopy.StoppedByYou + " " + string.Join(" ", removed.Select(SetupRunCopy.RemovedByRun)) : SetupRunCopy.StoppedByYou;
                reports.Add(Record(state, open, started, watch, new Done(StepOutcome.Interrupted, line)));
                outcome = SetupRunOutcome.Cancelled;
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                done = new Done(StepOutcome.Failed, RouteCatalogue.GetCause("unknown").Summary, "unknown",
                    Excerpt: ex is ContractError ce ? ce.Code + ": " + ce.Reason : ex.GetType().Name + ": " + ex.Message);
            }

            if (done.Outcome is StepOutcome.Succeeded)
            {
                reports.Add(Record(state, open, started, watch, done with { Message = done.Message.Length > 0 ? done.Message : SetupRunCopy.DoneIn(watch.ElapsedMilliseconds, done.Bytes) }));
                continue;
            }
            if (done.Outcome is StepOutcome.NeedsRestart)
            {
                reports.Add(Record(state, open, started, watch, done));
                outcome = SetupRunOutcome.NeedsRestart;
                break;
            }
            // Failed or declined: remove what this run made first, so the failure is the last fact the window reads.
            var gone = await CleanupAsync(state).ConfigureAwait(false);
            removed.AddRange(gone);
            string message = gone.Count > 0 ? done.Message + " " + string.Join(" ", gone.Select(SetupRunCopy.RemovedByRun)) : done.Message;
            reports.Add(Record(state, open, started, watch, done with { Message = message }));
            outcome = SetupRunOutcome.Stopped;
            break;
        }
        return new SetupRunResult(outcome, reports, removed, state.SolverDistro.Length > 0 ? state.SolverDistro : null, total.ElapsedMilliseconds);
    }

    /// <summary>
    /// Remove what setup installed: <c>wsl.unregister</c> removes the target distro only when the store shows setup made it, and
    /// <c>cache.clear</c> deletes only the pinned files in setup's own cache folder. A distro setup did not make is left as it is.
    /// </summary>
    public async Task<SetupRunResult> RemoveAsync(string sessionId, IProgress<SetupProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var total = Stopwatch.StartNew();
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var reports = new List<SetupStepReport>();
        using var hold = TryHoldRunLock();
        if (hold is null)
        {
            reports.Add(new SetupStepReport("wsl.unregister", 1, "wsl.unregister", StepOutcome.Refused, 0, 0, null, SetupRunCopy.BusyElsewhere, null));
            return new SetupRunResult(SetupRunOutcome.Stopped, reports, [], null, total.ElapsedMilliseconds);
        }
        store.RecoverInterruptedOnLaunch();
        var state = new RunState(sessionId, route, progress) { Step = UndoStep("wsl.unregister"), StepNumber = 1 };
        var survey = await actions.SurveyAsync(cancellationToken, state.Watcher).ConfigureAwait(false);
        store.Append(SetupFactEnvelope.ForSurvey(survey));
        state.Survey = survey;
        await ReadTargetAsync(state, cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var started = DateTimeOffset.UtcNow;
        if (survey.WslAvailable is null)
        {
            // An unknown list is not an empty one: setup cannot say that there is nothing to remove.
            reports.Add(Record(state, null, started, watch,
                new Done(StepOutcome.Refused, RouteCatalogue.GetCause("wsl.no-answer").Summary, "wsl.no-answer", Target: options.DistroName)));
            return new SetupRunResult(SetupRunOutcome.Stopped, reports, [], null, total.ElapsedMilliseconds);
        }
        if (!state.TargetListed)
        {
            reports.Add(Record(state, null, started, watch, new Done(StepOutcome.Skipped, SetupRunCopy.NothingToRemove, Target: options.DistroName)));
        }
        else if (state.TargetOrigin == Origin.None)
        {
            reports.Add(Record(state, null, started, watch,
                new Done(StepOutcome.Refused, SetupRunCopy.NotMadeBySetup(options.DistroName), "wsl.name-taken", Target: options.DistroName)));
        }
        else
        {
            var open = Open(state, started, options.DistroName);
            // A removal is not stopped half-way, so it keeps its own limit; the person sees how long it takes.
            var un = await Seen(state.Watcher, SetupRunCopy.ForRemoval, actions.UnregisterAsync(options.DistroName, CancellationToken.None)).ConfigureAwait(false);
            if (un.Succeeded) TryDeleteFolder(options.ImportFolder);
            reports.Add(Record(state, open, started, watch, un.Succeeded
                ? new Done(StepOutcome.Succeeded, SetupRunCopy.Removed(options.DistroName), ExitCode: un.ExitCode, Target: options.DistroName)
                : new Done(StepOutcome.Failed, RouteCatalogue.GetCause(un.CauseCode).Summary, un.CauseCode, ExitCode: un.ExitCode, Excerpt: un.OutputExcerpt, Target: options.DistroName)));
        }

        state.Step = UndoStep("cache.clear");
        state.StepNumber = 2;
        watch.Restart();
        started = DateTimeOffset.UtcNow;
        long freed = 0;
        foreach (string path in CachedFiles())
        {
            freed += new FileInfo(path).Length;
            File.Delete(path);
        }
        reports.Add(Record(state, null, started, watch, freed > 0
            ? new Done(StepOutcome.Succeeded, SetupRunCopy.Removed("the downloads setup kept"), Bytes: freed)
            : new Done(StepOutcome.Skipped, SetupRunCopy.NothingToRemove)));
        var outcome = reports.Any(r => r.Outcome is StepOutcome.Failed or StepOutcome.Refused) ? SetupRunOutcome.Stopped : SetupRunOutcome.Removed;
        return new SetupRunResult(outcome, reports, [], null, total.ElapsedMilliseconds);
    }

    private static StepDefinition UndoStep(string id) =>
        new(id, StepKind.Undo, id, "", "", "", "none", false, false, false, null, id, id, null, []);

    // ---- survey.win -------------------------------------------------------------------------------------------------------------

    private async Task<Done> SurveyAsync(RunState s, CancellationToken ct)
    {
        var survey = await actions.SurveyAsync(ct, s.Watcher).ConfigureAwait(false);
        store.Append(SetupFactEnvelope.ForSurvey(survey));
        s.Survey = survey;
        if (survey.Os != SetupOs.Windows || !s.Route.SupportedArches.Contains(survey.Arch) || survey.OsBuild < s.Route.MinOsBuild)
        {
            string cause = survey.Os == SetupOs.Windows && survey.OsBuild < s.Route.MinOsBuild ? "win.build-too-old" : "unknown";
            return new Done(StepOutcome.Refused, RouteCatalogue.GetCause(cause).Summary, cause);
        }
        var pins = RouteCatalogue.PinsFor(s.Route, survey.Arch);
        s.ImagePin = pins.Single(p => p.FileName.EndsWith(".wsl", StringComparison.Ordinal));
        s.DebPin = pins.Single(p => p.FileName.EndsWith(".deb", StringComparison.Ordinal));
        s.KeyPin = pins.Single(p => p.Id == "openfoam2512-gpg");
        await ReadTargetAsync(s, ct).ConfigureAwait(false);
        return new Done(StepOutcome.Succeeded, "");
    }

    /// <summary>
    /// Reads, from the survey and the store, whether the target exists and whether setup made it, and which distro the OpenFOAM steps
    /// act on. Setup made it when its last import attempt of that name is later than its last removal: setup starts an import only
    /// when the name is free, so whatever holds the name after an attempt is setup's.
    /// Both must hold: the facts say setup imported it, and WSL keeps its disk in this run's import folder (its BasePath). A name
    /// re-created by hand, by another app root, or with the facts lost counts as not setup's, so it is never removed (Ruling 346 D5).
    /// </summary>
    private async Task ReadTargetAsync(RunState s, CancellationToken ct)
    {
        string name = options.DistroName;
        s.TargetListed = s.Survey.WslDistros.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
        s.TargetOwned = s.TargetListed && await OwnedAsync(ct).ConfigureAwait(false);
        var origin = Origin.None;
        foreach (var f in store.ReadAll())
        {
            if (f.Kind != SetupFactEnvelope.KindStep || f.Step is not { } step || !string.Equals(step.Target, name, StringComparison.Ordinal)) continue;
            if (step.StepId == "wsl.base.import" && step.Outcome != StepOutcome.Skipped && step.Outcome != StepOutcome.Refused)
                origin = step.Outcome == StepOutcome.Succeeded ? Origin.Made : Origin.HalfMade;
            else if (step.StepId == "wsl.unregister" && step.Outcome == StepOutcome.Succeeded)
                origin = Origin.None;
        }
        s.TargetOrigin = s.TargetOwned ? origin : Origin.None;
        s.HandInstalled = null;
        // The product's name absent while a run already qualifies another candidate (the hand-installed -arm64 distro, Ruling 339):
        // setup uses it as it is. A proof's scratch target never takes this path: it always imports its own distro.
        if (!s.TargetListed && string.Equals(name, RouteCatalogue.WslDistroName, StringComparison.Ordinal) &&
            RouteCatalogue.QualifiedWslDistro(s.Survey.WslDistros) is { } qualified &&
            !string.Equals(qualified, name, StringComparison.OrdinalIgnoreCase))
            s.HandInstalled = qualified;
        s.SolverDistro = s.HandInstalled ?? name;
    }

    // ---- wsl.enable and os.restart ----------------------------------------------------------------------------------------------

    private WslState Wsl(HostSurveyFact survey) => WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, survey, store.ReadAll());

    private Verdict CheckWslEnable(RunState s) => Wsl(s.Survey) switch
    {
        _ when s.Survey.ManagedDeviceHint == true => Verdict.Refuse("win.policy-blocked", RouteCatalogue.GetCause("win.policy-blocked").Summary),
        WslState.Ready => Verdict.Skip(SetupRunCopy.AlreadyDone),
        WslState.NoAnswer => Verdict.Refuse("wsl.no-answer", RouteCatalogue.GetCause("wsl.no-answer").Summary),
        // Turned on already and waiting for the restart: never ask Windows twice.
        WslState.RestartNeeded => Verdict.Skip(SetupRunCopy.WslTurnedOn),
        _ => Verdict.Run
    };

    private async Task<Done> EnableWslAsync(RunState s, CancellationToken ct)
    {
        var r = await Seen(s.Watcher, SetupRunCopy.ForWindows, actions.EnableWslElevatedAsync(ct)).ConfigureAwait(false);
        if (r.Succeeded) return new Done(StepOutcome.NeedsRestart, SetupRunCopy.WslTurnedOn, ExitCode: r.ExitCode, Elevation: true);
        var outcome = r.CauseCode == "win.uac-declined" ? StepOutcome.Declined : StepOutcome.Failed;
        return new Done(outcome, RouteCatalogue.GetCause(r.CauseCode).Summary, r.CauseCode, ExitCode: r.ExitCode, Excerpt: r.OutputExcerpt, Elevation: true);
    }

    private Verdict CheckRestart(RunState s) => Wsl(s.Survey) == WslState.Ready
        ? Verdict.Skip(SetupRunCopy.AlreadyDone)
        : new Verdict(VerdictKind.NeedsRestart, SetupRunCopy.RestartNeeded);

    // ---- wsl.base.download ------------------------------------------------------------------------------------------------------

    private string CachedImage(RunState s) => Path.Combine(options.CacheFolder, s.ImagePin.FileName);

    private async Task<Verdict> CheckDownloadAsync(RunState s, CancellationToken ct)
    {
        if (s.HandInstalled is { } hand) return Verdict.Skip(SetupRunCopy.HandInstalled(hand), hand);
        if (s.TargetListed && s.TargetOrigin == Origin.None)
            return Verdict.Refuse("wsl.name-taken", SetupRunCopy.NameTaken(options.DistroName), options.DistroName);
        if (s.TargetListed && s.TargetOrigin == Origin.Made) return Verdict.Skip(SetupRunCopy.AlreadyDone, options.DistroName);
        if (await actions.FileMatchesPinAsync(CachedImage(s), s.ImagePin, ct).ConfigureAwait(false))
            return Verdict.Skip(SetupRunCopy.AlreadyDone, s.ImagePin.FileName);
        // Free disk before the download: the image, the distro it becomes and the packages (the route's RequiredDiskBytes).
        long? free = actions.FreeBytes(options.AppRoot);
        if (free is null) return Verdict.Refuse("disk.low", SetupRunCopy.DiskUnknown);
        if (free < s.Route.RequiredDiskBytes) return Verdict.Refuse("disk.low", SetupRunCopy.DiskLow(s.Route.RequiredDiskBytes, free.Value));
        return Verdict.Run;
    }

    private async Task<Done> DownloadAsync(RunState s, CancellationToken ct)
    {
        RequireHttps(s.ImagePin.Url);
        var bytes = new InlineProgress<DownloadProgress>(p => Report(s, null, s.Step.PlainWhat, p.BytesRead, p.TotalBytes ?? s.ImagePin.SizeBytes, p.Wait));
        var r = await actions.DownloadAsync(s.ImagePin, CachedImage(s), s.Progress is null ? null : bytes, ct).ConfigureAwait(false);
        return r.Succeeded
            ? new Done(StepOutcome.Succeeded, "", Bytes: r.BytesDownloaded, Target: s.ImagePin.FileName)
            : new Done(StepOutcome.Failed, RouteCatalogue.GetCause(r.CauseCode).Summary, r.CauseCode, r.BytesDownloaded, Excerpt: r.Message);
    }

    // ---- wsl.base.import --------------------------------------------------------------------------------------------------------

    private async Task<Verdict> CheckImportAsync(RunState s, CancellationToken ct)
    {
        if (s.HandInstalled is { } hand) return Verdict.Skip(SetupRunCopy.HandInstalled(hand), hand);
        if (s.TargetListed && s.TargetOrigin == Origin.None)
            return Verdict.Refuse("wsl.name-taken", SetupRunCopy.NameTaken(options.DistroName), options.DistroName);
        if (s.TargetListed && s.TargetOrigin == Origin.Made) return Verdict.Skip(SetupRunCopy.AlreadyDone, options.DistroName);
        if (!await actions.FileMatchesPinAsync(CachedImage(s), s.ImagePin, ct).ConfigureAwait(false))
            return Verdict.Refuse("download.hash-mismatch", RouteCatalogue.GetCause("download.hash-mismatch").Summary, s.ImagePin.FileName);
        // An image kept from an earlier try skipped the check before the download; what it takes itself is not needed again.
        return actions.FreeBytes(options.AppRoot) is { } free && free < s.Route.RequiredDiskBytes - s.ImagePin.SizeBytes
            ? Verdict.Refuse("disk.low", RouteCatalogue.GetCause("disk.low").Summary)
            : Verdict.Run;
    }

    private async Task<Done> ImportAsync(RunState s, CancellationToken ct)
    {
        // The name may have been taken since the survey at step 1 (by hand, or by a run from another app root): look again.
        var now = await actions.SurveyAsync(ct, s.Watcher).ConfigureAwait(false);
        store.Append(SetupFactEnvelope.ForSurvey(now));
        s.Survey = now;
        if (now.WslAvailable is null) return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("wsl.no-answer").Summary, "wsl.no-answer", Target: options.DistroName);
        await ReadTargetAsync(s, ct).ConfigureAwait(false);
        if (s.TargetListed && s.TargetOrigin == Origin.None)
            return new Done(StepOutcome.Refused, SetupRunCopy.NameTaken(options.DistroName), "wsl.name-taken", Target: options.DistroName);
        if (s.TargetListed && s.TargetOrigin == Origin.Made)
            return new Done(StepOutcome.Succeeded, SetupRunCopy.AlreadyDone, Target: options.DistroName);
        if (s.TargetListed && s.TargetOrigin == Origin.HalfMade)
        {
            // An import of setup's own that a stop cut short: remove it (setup made it) and import again.
            var un = await actions.UnregisterAsync(options.DistroName, ct).ConfigureAwait(false);
            if (!un.Succeeded)
                return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("wsl.import-failed").Summary, "wsl.import-failed", ExitCode: un.ExitCode, Excerpt: un.OutputExcerpt, Target: options.DistroName);
            RecordUndo(s, "wsl.unregister", SetupRunCopy.Removed(options.DistroName));
            s.TargetListed = false;
            s.TargetOrigin = Origin.None;
        }
        // The checked image is held open with writes and deletes refused from its hash check through the import, so the file WSL
        // imports is the file whose hash matched the pin (an app root others can write to cannot swap it in between).
        using var held = HoldAgainstWrites(CachedImage(s));
        if (held is null || !await actions.FileMatchesPinAsync(CachedImage(s), s.ImagePin, ct).ConfigureAwait(false))
            return new Done(StepOutcome.Refused, RouteCatalogue.GetCause("download.hash-mismatch").Summary, "download.hash-mismatch", Target: s.ImagePin.FileName);
        // The name was free when this attempt began, so whatever holds it from here on is this run's.
        s.MayHaveImported = true;
        var r = await Seen(s.Watcher, SetupRunCopy.ForImport, actions.ImportAsync(options.DistroName, options.ImportFolder, CachedImage(s),
            Limit(s.Watcher, TimeSpan.FromMinutes(10)), ct)).ConfigureAwait(false);
        if (r.CauseCode == "wsl.name-taken")
        {
            // WSL refused because the name exists: this attempt made nothing, so nothing of it may be removed.
            s.MayHaveImported = false;
            return new Done(StepOutcome.Refused, SetupRunCopy.NameTaken(options.DistroName), "wsl.name-taken", ExitCode: r.ExitCode, Excerpt: r.OutputExcerpt, Target: options.DistroName);
        }
        if (!r.Succeeded)
            return new Done(StepOutcome.Failed, RouteCatalogue.GetCause(r.CauseCode).Summary, r.CauseCode, ExitCode: r.ExitCode, Excerpt: r.OutputExcerpt, Target: options.DistroName);
        // The import asks for version 2 by name; the list says what was made. Anything else than version 2 cannot run the solver.
        var made = await actions.SurveyAsync(ct, s.Watcher).ConfigureAwait(false);
        store.Append(SetupFactEnvelope.ForSurvey(made));
        s.Survey = made;
        if (made.WslAvailable is null) return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("wsl.no-answer").Summary, "wsl.no-answer", ExitCode: r.ExitCode, Target: options.DistroName);
        var linux = made.WslDistros.FirstOrDefault(d => string.Equals(d.Name, options.DistroName, StringComparison.OrdinalIgnoreCase));
        if (linux is not { Version: >= 2 })
            return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("wsl.import-failed").Summary, "wsl.import-failed", ExitCode: r.ExitCode,
                Excerpt: linux is null ? "The imported Linux is not in WSL's list." : $"The imported Linux is WSL version {linux.Version}.", Target: options.DistroName);
        s.TargetListed = true;
        s.TargetOrigin = Origin.Made;
        return new Done(StepOutcome.Succeeded, "", ExitCode: r.ExitCode, Target: options.DistroName);
    }

    // ---- of.repo ----------------------------------------------------------------------------------------------------------------

    private async Task<Verdict> CheckRepoAsync(RunState s, CancellationToken ct)
    {
        if (s.HandInstalled is { } hand) return Verdict.Skip(SetupRunCopy.HandInstalled(hand), hand);
        return await RepoReadyAsync(s, ct).ConfigureAwait(false) ? Verdict.Skip(SetupRunCopy.AlreadyDone, s.SolverDistro) : Verdict.Run;
    }

    /// <summary>The source line is this processor's, and the signed index knows the pinned package version.</summary>
    private async Task<bool> RepoReadyAsync(RunState s, CancellationToken ct)
    {
        var list = await RootAsync(s.SolverDistro, SetupCommands.ReadSourceList, SetupRunCopy.ForLinux, QueryLimit, s.Watcher, ct).ConfigureAwait(false);
        if (list.ExitCode != 0 || !string.Equals(list.StandardOutput.Trim(), SetupCommands.SourceLine(s.Survey.Arch), StringComparison.Ordinal))
            return false;
        var entry = await RootAsync(s.SolverDistro, SetupCommands.IndexEntry, SetupRunCopy.ForLinux, QueryLimit, s.Watcher, ct).ConfigureAwait(false);
        return entry.ExitCode == 0 && entry.StandardOutput.Contains("Version: " + SetupCommands.OpenFoamPackageVersion, StringComparison.Ordinal);
    }

    private async Task<Done> WriteRepoAsync(RunState s, CancellationToken ct)
    {
        RequireHttps(s.KeyPin.Url);
        var (fetched, key) = await Seen(s.Watcher, SetupRunCopy.ForKey, actions.FetchAsync(new Uri(s.KeyPin.Url), Limit(s.Watcher, QueryLimit), ct)).ConfigureAwait(false);
        if (!fetched.Succeeded || key is null)
            return new Done(StepOutcome.Failed, RouteCatalogue.GetCause(fetched.CauseCode).Summary, fetched.CauseCode, Excerpt: fetched.Message);
        string fingerprint;
        byte[] ring;
        try
        {
            // One public key and nothing else, its fingerprint the pinned one, and the whole ring the pinned bytes: a signed-by keyring
            // trusts every key in it, so only the pinned ring is ever written.
            ring = OpenPgpKey.SinglePublicKey(key);
            fingerprint = OpenPgpKey.PrimaryFingerprint(ring);
        }
        catch (FormatException ex)
        {
            return new Done(StepOutcome.Failed, SetupRunCopy.KeyMismatch, "download.hash-mismatch", key.Length, Excerpt: ex.Message);
        }
        if (!string.Equals(fingerprint, RouteCatalogue.OpenFoamGpgFingerprint, StringComparison.Ordinal))
            return new Done(StepOutcome.Failed, SetupRunCopy.KeyMismatch, "download.hash-mismatch", key.Length, Excerpt: "fingerprint " + fingerprint);
        string ringSha = Convert.ToHexString(SHA256.HashData(ring)).ToLowerInvariant();
        if (!string.Equals(ringSha, RouteCatalogue.OpenFoamKeyringSha256, StringComparison.Ordinal))
            return new Done(StepOutcome.Failed, SetupRunCopy.KeyMismatch, "download.hash-mismatch", key.Length, Excerpt: "keyring sha256 " + ringSha);

        string keyring = Path.Combine(options.StagingFolder, "openfoam-archive-keyring.gpg");
        string sourceList = Path.Combine(options.StagingFolder, "openfoam.list");
        var parent = WindowsSetupAdapters.EnsureOwnedParentDirectory(keyring);
        if (!parent.Succeeded) return new Done(StepOutcome.Failed, RouteCatalogue.GetCause(parent.CauseCode).Summary, parent.CauseCode);
        try
        {
            await File.WriteAllBytesAsync(keyring, ring, ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(sourceList, SetupCommands.SourceLine(s.Survey.Arch) + "\n", new UTF8Encoding(false), ct).ConfigureAwait(false);
            foreach (var (staged, destination) in new[] { (keyring, SetupCommands.KeyringPath), (sourceList, SetupCommands.SourceListPath) })
            {
                var place = await RootAsync(s.SolverDistro, SetupCommands.Place(SolverLauncherPolicy.ToWslPath(staged), destination),
                    SetupRunCopy.ForLinux, QueryLimit, s.Watcher, ct).ConfigureAwait(false);
                if (place.ExitCode != 0) return Failed("of.repo", place, "wsl.no-answer");
            }
        }
        finally
        {
            TryDeleteFile(keyring);
            TryDeleteFile(sourceList);
        }
        var update = await PackagesAsync(s, "of.repo", SetupCommands.AptGetUpdate, SetupRunCopy.ForIndex, TimeSpan.FromMinutes(10), ct).ConfigureAwait(false);
        if (update.ExitCode != 0) return Failed("of.repo", update, "apt.unreachable");
        long bytes = key.Length + FetchedBytes(update.StandardOutput);
        if (!await RepoReadyAsync(s, ct).ConfigureAwait(false))
        {
            // apt only warns when it could not reach a server, and ends with 0: then the version is not gone, it was not looked up.
            string cause = WindowsSetupAdapters.ClassifyWindowsFailure("of.repo", update.ExitCode, Excerpt(update)) == "apt.unreachable" ? "apt.unreachable" : "apt.version-gone";
            return new Done(StepOutcome.Failed, RouteCatalogue.GetCause(cause).Summary, cause, bytes, Excerpt: Excerpt(update));
        }
        return new Done(StepOutcome.Succeeded, "", Bytes: bytes, Target: s.SolverDistro);
    }

    // ---- of.install -------------------------------------------------------------------------------------------------------------

    private async Task<Verdict> CheckInstallAsync(RunState s, CancellationToken ct)
    {
        bool installed = await InstalledAsync(s.SolverDistro, s.Watcher, ct).ConfigureAwait(false);
        if (s.HandInstalled is { } hand)
        {
            // Read-only: the hand-installed packages must be the tested ones, read from the signed index; nothing is changed.
            if (!installed || !await IdentifyPackageAsync(s, ct).ConfigureAwait(false))
                return Verdict.Refuse("smoke.build-mismatch", RouteCatalogue.GetCause("smoke.build-mismatch").Summary, hand);
            return Verdict.Skip(SetupRunCopy.HandInstalled(hand), hand);
        }
        if (!installed) return Verdict.Run;
        return await IdentifyPackageAsync(s, ct).ConfigureAwait(false)
            ? Verdict.Skip(SetupRunCopy.AlreadyDone, s.SolverDistro)
            : Verdict.Refuse("download.hash-mismatch", RouteCatalogue.GetCause("download.hash-mismatch").Summary, s.SolverDistro);
    }

    private async Task<bool> InstalledAsync(string distro, IProgress<SetupWait?>? watcher, CancellationToken ct)
    {
        var query = await RootAsync(distro, SetupCommands.InstalledQuery, SetupRunCopy.ForLinux, QueryLimit, watcher, ct).ConfigureAwait(false);
        if (query.ExitCode != 0) return false;
        var rows = query.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(parts => parts.Length >= 3).ToList();
        return new[] { "openfoam2512", "openfoam2512-common" }.All(package =>
            rows.Any(r => r[0] == package && r[1] == SetupCommands.OpenFoamPackageVersion && r[2] == "ii"));
    }

    /// <summary>
    /// The installed package is the pinned one for this processor: the signed index's entry for the pinned version names this
    /// processor and the pin's SHA-256 (apt checked the downloaded file against that entry). Sets the install identity both checks carry.
    /// </summary>
    private async Task<bool> IdentifyPackageAsync(RunState s, CancellationToken ct)
    {
        var (arch, sha, commonMatches) = await ReadIndexAsync(s.SolverDistro, s.Watcher, ct).ConfigureAwait(false);
        if (arch != SetupCommands.DebArch(s.Survey.Arch) || sha is null || !commonMatches) return false;
        var identity = SolverLauncher.VerifyInstallIdentity(s.Route, new Dictionary<string, string> { [s.DebPin.Id] = sha });
        s.InstallIdentity = identity.CombinedIdentitySha256;
        s.VerifiedInstall = identity.Verified;
        return identity.Verified;
    }

    /// <summary>
    /// The signed index's openfoam2512 Architecture and SHA-256, and whether openfoam2512-common's entry is the pinned one: it comes
    /// in the same install, so its index hash is pinned too (apt checks each package against the index).
    /// </summary>
    private async Task<(string? Arch, string? Sha, bool CommonMatches)> ReadIndexAsync(string distro, IProgress<SetupWait?>? watcher, CancellationToken ct)
    {
        var entry = await RootAsync(distro, SetupCommands.IndexEntry, SetupRunCopy.ForLinux, QueryLimit, watcher, ct).ConfigureAwait(false);
        var common = await RootAsync(distro, SetupCommands.CommonIndexEntry, SetupRunCopy.ForLinux, QueryLimit, watcher, ct).ConfigureAwait(false);
        bool commonMatches = common.ExitCode == 0 && Field(common.StandardOutput, "Architecture") == "all" &&
            string.Equals(Field(common.StandardOutput, "SHA256"), SetupCommands.OpenFoamCommonSha256, StringComparison.OrdinalIgnoreCase);
        return entry.ExitCode == 0
            ? (Field(entry.StandardOutput, "Architecture"), Field(entry.StandardOutput, "SHA256"), commonMatches)
            : (null, null, commonMatches);
    }

    private async Task<Done> InstallAsync(RunState s, CancellationToken ct)
    {
        if (!await IdentifyPackageAsync(s, ct).ConfigureAwait(false))
            return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("download.hash-mismatch").Summary, "download.hash-mismatch", Target: s.SolverDistro);
        var install = await PackagesAsync(s, "of.install", SetupCommands.AptGetInstall, SetupRunCopy.ForPackages, TimeSpan.FromMinutes(30), ct).ConfigureAwait(false);
        if (install.ExitCode != 0)
        {
            // One repair, then one more try. Only in a Linux setup made: a hand-installed one never comes here.
            string text = Excerpt(install);
            bool interrupted = WindowsSetupAdapters.ClassifyWindowsFailure("of.install", install.ExitCode, text) == "apt.broken";
            bool staleIndex = !interrupted && text.Contains("Failed to fetch", StringComparison.Ordinal) && text.Contains("404", StringComparison.Ordinal);
            if (!install.TimedOut && (interrupted || staleIndex))
            {
                var cure = await PackagesAsync(s, "of.install", interrupted ? SetupCommands.RepairPackages : SetupCommands.AptGetUpdate,
                    interrupted ? SetupRunCopy.ForRepair : SetupRunCopy.ForIndex, TimeSpan.FromMinutes(10), ct).ConfigureAwait(false);
                // A refreshed index is checked against the pins before anything it names is installed.
                if (staleIndex && !await IdentifyPackageAsync(s, ct).ConfigureAwait(false))
                    return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("download.hash-mismatch").Summary, "download.hash-mismatch", Target: s.SolverDistro);
                if (cure.ExitCode == 0)
                    install = await PackagesAsync(s, "of.install", SetupCommands.AptGetInstall, SetupRunCopy.ForPackages, TimeSpan.FromMinutes(30), ct).ConfigureAwait(false);
            }
            if (install.ExitCode != 0) return Failed("of.install", install, "apt.unreachable");
        }
        if (!await InstalledAsync(s.SolverDistro, s.Watcher, ct).ConfigureAwait(false))
            return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("apt.version-gone").Summary, "apt.version-gone", Excerpt: Excerpt(install));
        return new Done(StepOutcome.Succeeded, "", Bytes: FetchedBytes(install.StandardOutput), Target: s.SolverDistro);
    }

    // ---- of.identify and smoke.openfoam -----------------------------------------------------------------------------------------

    private string InstallRoot(RunState s) => "wsl://" + s.SolverDistro;

    private BackendCheckFact? LatestCheck(RunState s, BackendCheckKind kind)
    {
        var (identify, smoke) = StepSelector.LatestChecks(s.Route.Id, store.ReadAll());
        return kind == BackendCheckKind.Identify ? identify : smoke;
    }

    private bool CheckMatches(RunState s, BackendCheckFact? check) =>
        check is { Passed: true } && check.InstallRoot == InstallRoot(s) && s.InstallIdentity is not null &&
        check.InstallIdentitySha256 == s.InstallIdentity;

    private Verdict CheckIdentify(RunState s) =>
        CheckMatches(s, LatestCheck(s, BackendCheckKind.Identify)) ? Verdict.Skip(SetupRunCopy.AlreadyDone, s.SolverDistro) : Verdict.Run;

    private Verdict CheckSmoke(RunState s) =>
        StepSelector.IsReady(s.Route, store.ReadAll()) && CheckMatches(s, LatestCheck(s, BackendCheckKind.Smoke))
            ? Verdict.Skip(SetupRunCopy.AlreadyDone, s.SolverDistro)
            : Verdict.Run;

    private static string RunKey(string kind) => "setup-" + kind + "-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);

    private async Task<Done> IdentifyAsync(RunState s, CancellationToken ct)
    {
        if (s.InstallIdentity is null) return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("smoke.build-mismatch").Summary, "smoke.build-mismatch");
        var r = await Seen(s.Watcher, SetupRunCopy.ForStart, actions.IdentifyAsync(s.SolverDistro, RunKey("identify"), s.Route.ExpectedBuildId,
            Limit(s.Watcher, SolverLimit), ct)).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        store.Append(SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "chk-" + Guid.NewGuid().ToString("N")[..12], DateTimeOffset.UtcNow, s.Route.Id, Backend, Version, InstallRoot(s), s.InstallIdentity,
            s.VerifiedInstall, BackendCheckKind.Identify, r.Succeeded, r.BuildId, r.BannerStatus, null, null, null, r.Succeeded, r.DurationMs, r.CauseCode)));
        return r.Succeeded
            ? new Done(StepOutcome.Succeeded, "", Target: s.SolverDistro)
            : new Done(StepOutcome.Failed, RouteCatalogue.GetCause(r.CauseCode).Summary, r.CauseCode ?? "unknown", ExitCode: r.ExitCode, Excerpt: r.OutputExcerptRedacted);
    }

    private async Task<Done> SmokeAsync(RunState s, CancellationToken ct)
    {
        if (s.InstallIdentity is null) return new Done(StepOutcome.Failed, RouteCatalogue.GetCause("smoke.build-mismatch").Summary, "smoke.build-mismatch");
        var r = await Seen(s.Watcher, SetupRunCopy.ForTest, actions.SmokeAsync(s.SolverDistro, RunKey("smoke"), s.Route.ExpectedBuildId,
            Limit(s.Watcher, SolverLimit), ct)).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        double reference = s.Route.SmokeScalarReference!.Value, tolerance = s.Route.SmokeRelativeTolerance!.Value;
        bool withinTolerance = r.CourantMean is { } c && double.IsFinite(c) && Math.Abs(c - reference) / Math.Abs(reference) <= tolerance;
        bool passed = r.Succeeded && withinTolerance;
        string? cause = r.Succeeded && !withinTolerance ? "smoke.scalar" : r.CauseCode;
        store.Append(SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "chk-" + Guid.NewGuid().ToString("N")[..12], DateTimeOffset.UtcNow, s.Route.Id, Backend, Version, InstallRoot(s), s.InstallIdentity,
            s.VerifiedInstall, BackendCheckKind.Smoke, passed, r.BuildId, r.BannerStatus, s.Route.SmokeScalarName, r.CourantMean, tolerance,
            r.Succeeded, r.DurationMs, cause)));
        if (!passed)
            return new Done(StepOutcome.Failed, RouteCatalogue.GetCause(cause).Summary, cause ?? "unknown", ExitCode: r.ExitCode, Excerpt: r.OutputExcerptRedacted);
        // Setup is complete: the image has become the distro, so setup's own cache copy goes (about 390 MB).
        TryDeleteFile(CachedImage(s));
        return new Done(StepOutcome.Succeeded, "", Target: s.SolverDistro);
    }

    // ---- recording, cleanup and helpers -----------------------------------------------------------------------------------------

    /// <summary>
    /// After a failed, refused, declined or cancelled run: removes only what this run made. That is the target distro when this run
    /// started its import (the name was free before), and nothing else: a verified download stays in setup's cache so the next try
    /// skips it (Remove what setup installed deletes it).
    /// </summary>
    private async Task<IReadOnlyList<string>> CleanupAsync(RunState s)
    {
        if (!s.MayHaveImported) return [];
        s.MayHaveImported = false;
        var survey = await actions.SurveyAsync(CancellationToken.None).ConfigureAwait(false);
        store.Append(SetupFactEnvelope.ForSurvey(survey));
        if (!survey.WslDistros.Any(d => string.Equals(d.Name, options.DistroName, StringComparison.OrdinalIgnoreCase)))
            return [];
        // Only a distro whose disk is in this run's import folder: anything else holding the name is not this run's.
        if (!await OwnedAsync(CancellationToken.None).ConfigureAwait(false)) return [];
        var un = await actions.UnregisterAsync(options.DistroName, CancellationToken.None).ConfigureAwait(false);
        if (!un.Succeeded) return [];
        TryDeleteFolder(options.ImportFolder);
        RecordUndo(s, "wsl.unregister", SetupRunCopy.RemovedByRun(options.DistroName));
        return [options.DistroName];
    }

    private async Task<bool> OwnedAsync(CancellationToken ct) =>
        SamePath(await actions.DistroBasePathAsync(options.DistroName, ct).ConfigureAwait(false), options.ImportFolder);

    /// <summary>Two folder paths name the same folder: WSL's BasePath may carry the <c>\\?\</c> prefix and a trailing separator.</summary>
    internal static bool SamePath(string? basePath, string folder)
    {
        if (string.IsNullOrWhiteSpace(basePath)) return false;
        static string Norm(string p) =>
            Path.GetFullPath(p.StartsWith(@"\\?\", StringComparison.Ordinal) ? p[4..] : p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(Norm(basePath), Norm(folder), StringComparison.OrdinalIgnoreCase);
    }

    private void RecordUndo(RunState s, string undoStepId, string message)
    {
        var at = DateTimeOffset.UtcNow;
        store.Append(SetupFactEnvelope.ForStep(new EnvironmentStepFact(
            "step-" + Guid.NewGuid().ToString("N")[..12], s.SessionId, s.Route.Id, s.Route.Version, undoStepId, null, at, at,
            StepOutcome.Succeeded, null, 0, false, 0, null, 0, options.DistroName, message)));
    }

    private EnvironmentStepFact Open(RunState s, DateTimeOffset started, string? target = null)
    {
        var fact = new EnvironmentStepFact(
            "step-" + Guid.NewGuid().ToString("N")[..12], s.SessionId, s.Route.Id, s.Route.Version, s.Step.Id, null, started, null,
            StepOutcome.Started, null, null, s.Step.NeedsAdmin, 0, null, null, target ?? TargetOf(s), null);
        store.Append(SetupFactEnvelope.ForStep(fact));
        return fact;
    }

    private string? TargetOf(RunState s) => s.Step.Id switch
    {
        "wsl.base.download" => s.ImagePin.FileName,
        "wsl.base.import" => options.DistroName,
        "of.repo" or "of.install" or "of.identify" or "smoke.openfoam" => s.SolverDistro,
        _ => null
    };

    private SetupStepReport Record(RunState s, EnvironmentStepFact? open, DateTimeOffset started, Stopwatch watch, Done done)
    {
        long ms = watch.ElapsedMilliseconds;
        string? excerpt = done.Excerpt is null ? null : TrimExcerpt(SetupReportBuilder.Redact(done.Excerpt, Environment.UserName, Environment.MachineName));
        string? target = done.Target ?? open?.Target ?? TargetOf(s);
        var fact = new EnvironmentStepFact(
            open?.FactId is { } id ? id + "-end" : "step-" + Guid.NewGuid().ToString("N")[..12],
            s.SessionId, s.Route.Id, s.Route.Version, s.Step.Id, null, open?.StartedUtc ?? started, DateTimeOffset.UtcNow,
            done.Outcome, done.CauseCode, done.ExitCode, done.Elevation, done.Bytes, excerpt, ms, target, done.Message, s.Survey?.BootId);
        store.Append(SetupFactEnvelope.ForStep(fact));
        Report(s, done.Outcome, done.Message, done.Bytes > 0 ? done.Bytes : null, null);
        return new SetupStepReport(s.Step.Id, s.StepNumber, s.Step.Title, done.Outcome, ms, done.Bytes, done.CauseCode, done.Message, target);
    }

    private static void Report(RunState s, StepOutcome? outcome, string message, long? bytesDone, long? bytesTotal, SetupWait? wait = null) =>
        s.Progress?.Report(new SetupProgress(s.Step.Id, s.StepNumber, s.Route.Steps.Count, s.Step.Title, outcome, message, bytesDone, bytesTotal, wait));

    private static Done Failed(string stepId, ProcessRunResult result, string causeAtUnseenLimit)
    {
        string text = result.StandardOutput + "\n" + result.StandardError;
        string cause = result.TimedOut ? causeAtUnseenLimit : WindowsSetupAdapters.ClassifyWindowsFailure(stepId, result.ExitCode, text);
        return new Done(StepOutcome.Failed, RouteCatalogue.GetCause(cause).Summary, cause, ExitCode: result.ExitCode, Excerpt: Excerpt(result));
    }

    private static string Excerpt(ProcessRunResult result) => result.StandardOutput + "\n" + result.StandardError;

    private static string TrimExcerpt(string text) => text.Length <= 4096 ? text : text[^4096..];

    private static string? Field(string text, string name)
    {
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith(name + ":", StringComparison.Ordinal)) return line[(name.Length + 1)..].Trim();
        }
        return null;
    }

    /// <summary>apt's own count of what it fetched ("Fetched 63.2 MB in 9s"), to the precision apt prints; 0 when it printed none.</summary>
    internal static long FetchedBytes(string aptOutput)
    {
        var match = FetchedLine.Match(aptOutput ?? "");
        if (!match.Success || !double.TryParse(match.Groups[1].Value.Replace(",", "", StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            return 0;
        double scale = match.Groups[2].Value switch { "kB" => 1e3, "MB" => 1e6, "GB" => 1e9, _ => 1 };
        return (long)Math.Round(value * scale);
    }

    private static void RequireHttps(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new ContractError("SETUP-NOT-HTTPS", $"Setup downloads over HTTPS only: {url}");
    }

    private FileStream? TryHoldRunLock()
    {
        Directory.CreateDirectory(store.DirectoryPath);
        try
        {
            return new FileStream(Path.Combine(store.DirectoryPath, "setup-run.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>The file opened for reading with writes and deletes refused to everyone else, or null when it cannot be.</summary>
    private static FileStream? HoldAgainstWrites(string path)
    {
        // No FileShare.Delete: with NTFS POSIX delete semantics a delete frees the name at once, so a new file could take the path.
        // reader-share: reviewed Ruling 340
        try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDeleteFolder(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Reports on the caller's thread, in order (a <see cref="Progress{T}"/> built off the UI thread would post each report to the pool).</summary>
internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
