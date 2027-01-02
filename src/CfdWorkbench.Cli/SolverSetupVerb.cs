using System.Globalization;
using System.Runtime.CompilerServices;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;

[assembly: InternalsVisibleTo("CfdWorkbench.Cli.Tests")]

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>cfd-workbench solver-setup survey|status|report [--store &lt;dir&gt;] [--route &lt;id&gt;] [--json]</c>
/// Zero-PII CLI parity for Guided Solver Setup (W8-SLV-CORE, Ruling 69).
/// <c>solver-setup run|remove [--root &lt;dir&gt;] [--distro cfdw-setupproof-...] [--accept-terms] [--json]</c> drives the same step
/// executor as the window's primary button and prints the same per-step outcomes (Ruling 340, FR-113).
/// </summary>
internal static class SolverSetupVerb
{
    internal const string Usage =
        "Usage: cfd-workbench solver-setup survey|status|report [--store <dir>] [--route <id>] [--json]\n" +
        "       cfd-workbench solver-setup run|remove [--root <dir>] [--distro <name>] [--accept-terms] [--json]\n" +
        "       Exit codes for run and remove: 0 ready or removed, 3 paused or restart needed, 1 stopped, 130 stopped by Ctrl+C, 2 usage.";

    /// <summary>The actions a run uses: this computer's, or a check's stub. A check sets it and puts it back.</summary>
    internal static Func<SetupExecutorOptions, ISetupActions> ActionsFactory { get; set; } = RealActions;

    private static ISetupActions RealActions(SetupExecutorOptions options) =>
        OperatingSystem.IsWindows()
            ? new WindowsSetupActions(options)
            : throw new Core.ContractError("SETUP-OS-UNSUPPORTED", "Setup runs on Windows only.");

    public static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        if (args.Length < 2)
        {
            await output.WriteLineAsync(Usage);
            return 2;
        }

        string sub = args[1];
        if (sub is "--help" or "-h" or "help")
        {
            await output.WriteLineAsync(Usage);
            return 0;
        }
        if (sub is "run" or "remove")
            return await RunStepsAsync(sub, args, output, cancellation);
        if (sub is not ("survey" or "status" or "report"))
        {
            await output.WriteLineAsync($"Error SOLVER-SETUP-USAGE: unknown subcommand '{sub}'.");
            await output.WriteLineAsync(Usage);
            return 2;
        }

        string? storeDir = null;
        string? routeId = null;
        bool json = false;
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (args[i] == "--store" && i + 1 < args.Length) { storeDir = args[++i]; continue; }
            if (args[i] == "--route" && i + 1 < args.Length) { routeId = args[++i]; continue; }
            await output.WriteLineAsync($"Error SOLVER-SETUP-USAGE: unknown or incomplete option '{args[i]}'.");
            await output.WriteLineAsync(Usage);
            return 2;
        }

        try
        {
            cancellation.ThrowIfCancellationRequested();
            // Which Linux is there is read for a named store too: one read of the registry, which starts and changes nothing.
            var service = new SolverSetupService(storeDir,
                registrationNow: SetupExecutor.ReadingFrom(ActionsFactory(SetupExecutorOptions.Product())));

            if (sub == "survey")
            {
                var res = await service.RunSurveyAsync(cancellation);
                var s = res.Survey;
                var payload = new
                {
                    schemaVersion = 1,
                    os = s.Os.ToString(),
                    osName = SetupReportBuilder.Redact(s.OsName, Environment.UserName, Environment.MachineName),
                    osBuild = s.OsBuild,
                    arch = s.Arch.ToString(),
                    freeDiskBytes = s.FreeDiskBytes,
                    rebootPending = s.RebootPending,
                    virtualizationFirmwareEnabled = s.VirtualizationFirmwareEnabled,
                    hypervisorPresent = s.HypervisorPresent,
                    wslAvailable = s.WslAvailable,
                    wslDefaultVersion = s.WslDefaultVersion,
                    virtualMachineService = s.VirtualMachineService,
                    bootId = s.BootId,
                    wslDistros = s.WslDistros.Select(d => new { name = d.Name, state = d.State, version = d.Version, isDefault = d.IsDefault }).ToArray(),
                    recommendedRoute = res.RecommendedRoute?.Id,
                    availableRoutes = res.AvailableRoutes.Select(r => r.Id).ToArray(),
                    blockerCauseCode = res.BlockerCauseCode,
                    durationMs = s.DurationMs
                };
                if (json) await Cli.WriteAsync(output, payload);
                else await output.WriteLineAsync($"OS: {payload.osName} ({payload.arch}, build {payload.osBuild}) · recommended: {payload.recommendedRoute ?? "none"} · {payload.durationMs} ms");
                return 0;
            }

            if (sub == "status")
            {
                var vm = service.Project(selectedRouteId: routeId, hasApiKey: false);
                var st = vm.StatusSummary;
                string? testWords = vm.RouteId is null or RouteCatalogue.WinWslOpenFoamId
                    ? service.JudgeStoredTest() switch
                    {
                        StoredTest.CannotTell => SetupRunCopy.CannotTell,
                        StoredTest.HasToRunAgain => storeDir is null ? SetupRunCopy.TestAgain : SetupRunCopy.StoreReadOnly,
                        StoredTest.LinuxGone => storeDir is null ? SetupRunCopy.Gone : SetupRunCopy.StoreReadOnlyGone,
                        _ => null
                    }
                    : null;
                var payload = new
                {
                    schemaVersion = 1,
                    readiness = st.Readiness.ToString(),
                    stripLabel = st.StripLabel,
                    routeId = vm.RouteId,
                    screen = vm.Screen.ToString(),
                    backend = st.Backend,
                    version = st.Version,
                    buildId = st.BuildId,
                    verifiedInstall = st.VerifiedInstall,
                    currentStepId = vm.CurrentCard?.StepId,
                    currentStepNumber = st.CurrentStepNumber,
                    totalSteps = st.TotalSteps,
                    reason = testWords ?? SetupReportBuilder.Redact(st.Reason, Environment.UserName, Environment.MachineName)
                };
                if (json) await Cli.WriteAsync(output, payload);
                else await output.WriteLineAsync($"{payload.stripLabel} (route={payload.routeId ?? "none"}, screen={payload.screen})");
                if (!json && testWords is not null) await output.WriteLineAsync(testWords);
                return 0;
            }

            string report = service.BuildSupportReport(
                typeof(SolverSetupVerb).Assembly.GetName().Version?.ToString() ?? "0.1.0",
                selectedRouteId: routeId);
            if (json) await Cli.WriteAsync(output, new { schemaVersion = 1, report });
            else await output.WriteLineAsync(report);
            return 0;
        }
        catch (OperationCanceledException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}");
            return 130;
        }
        catch (Core.ContractError err)
        {
            await Cli.WriteAsync(output, new { code = err.Code, reason = err.Reason });
            return Cli.ExitForCode(err.Code);
        }
    }

    /// <summary>
    /// <c>run</c> runs every step still to do, each after its own check (a done step is skipped); <c>remove</c> removes what setup
    /// made. Each step that runs records consent with its technical command, as the window's button does; a step with a licence runs
    /// only with <c>--accept-terms</c>. Exit 0 Ready or removed, 3 paused or restart needed, 1 stopped, 130 stopped by Ctrl+C.
    /// </summary>
    private static async Task<int> RunStepsAsync(string sub, string[] args, TextWriter output, CancellationToken cancellation)
    {
        string? root = null;
        string? distro = null;
        bool acceptTerms = false;
        bool json = false;
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (args[i] == "--accept-terms") { acceptTerms = true; continue; }
            if (args[i] == "--root" && i + 1 < args.Length) { root = args[++i]; continue; }
            if (args[i] == "--distro" && i + 1 < args.Length) { distro = args[++i]; continue; }
            await output.WriteLineAsync($"Error SOLVER-SETUP-USAGE: unknown or incomplete option '{args[i]}'.");
            await output.WriteLineAsync(Usage);
            return 2;
        }

        try
        {
            var options = new SetupExecutorOptions(
                root is null ? SetupExecutorOptions.DefaultAppRoot() : Path.GetFullPath(root),
                distro ?? RouteCatalogue.WslDistroName);
            options.Validate();
            var service = new SolverSetupService(Path.Combine(options.AppRoot, "solver-setup"), setupActions: ActionsFactory(options),
                executorOptions: options);
            var executor = service.Executor!;
            string sessionId = "cli-" + Guid.NewGuid().ToString("N")[..8];
            var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
            var progress = json ? null : new LineProgress(output);
            SetupRunResult result;
            if (sub == "remove")
            {
                foreach (string undo in route.UndoStepIds)
                    service.RecordConsent(sessionId, route.Id, undo, undo, null, false);
                if (!json) await output.WriteLineAsync(SetupRunCopy.RemoveNotice(options.DistroName, options.ImportFolder));
                result = await executor.RemoveAsync(sessionId, progress, cancellation);
            }
            else
            {
                StepDefinition? waitingForTerms = null;
                result = await executor.RunAsync(sessionId, step =>
                {
                    bool terms = !string.IsNullOrEmpty(step.TermsId);
                    if (terms && !acceptTerms)
                    {
                        waitingForTerms = step;
                        return false;
                    }
                    IReadOnlySet<string>? cliShownTerms = terms && !string.IsNullOrWhiteSpace(RouteCatalogue.TermsTextFor(step.TermsId))
                        ? new HashSet<string>(StringComparer.Ordinal) { step.TermsId! }
                        : null;
                    service.RecordConsent(sessionId, route.Id, step.Id, step.TechnicalCommand, terms ? "COPY-782" : null, terms, cliShownTerms);
                    return true;
                }, progress, cancellation);
                if (waitingForTerms is not null && !json)
                {
                    if (RouteCatalogue.TermsTextFor(waitingForTerms.TermsId) is { Length: > 0 } licenceText)
                        await output.WriteLineAsync($"Licence ({waitingForTerms.TermsId}): {licenceText}");
                    await output.WriteLineAsync($"'{waitingForTerms.Title}' has a licence to accept: read it above or in the app, then run again with --accept-terms.");
                }
            }

            if (json)
            {
                await Cli.WriteAsync(output, new
                {
                    schemaVersion = 1,
                    outcome = result.Outcome.ToString(),
                    distro = options.DistroName,
                    solverDistro = result.SolverDistro,
                    totalMs = result.TotalMs,
                    removedByCleanup = result.RemovedByCleanup,
                    steps = result.Steps.Select(r => new
                    {
                        stepId = r.StepId, stepNumber = r.StepNumber, title = r.Title, outcome = r.Outcome.ToString(),
                        durationMs = r.DurationMs, bytes = r.Bytes, causeCode = r.CauseCode, message = r.Message, target = r.Target
                    }).ToArray()
                });
            }
            else
            {
                foreach (var r in result.Steps)
                    await output.WriteLineAsync(StepLine(r));
                if (result.Steps.Any(r => SetupExecutor.LeavesLinuxAlone(r.CauseCode)))
                    await output.WriteLineAsync("To remove it yourself: " + SetupCommands.RemoveYourself(options.DistroName));
                await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Setup: {result.Outcome} in {result.TotalMs} ms."));
            }
            return result.Outcome switch
            {
                SetupRunOutcome.Ready or SetupRunOutcome.Removed => 0,
                SetupRunOutcome.Paused or SetupRunOutcome.NeedsRestart => 3,
                SetupRunOutcome.Cancelled => 130,
                _ => 1
            };
        }
        catch (SetupNotesException e)
        {
            await output.WriteLineAsync(e.Message);
            return 1;
        }
        catch (Core.ContractError err)
        {
            await Cli.WriteAsync(output, new { code = err.Code, reason = err.Reason });
            return Cli.ExitForCode(err.Code);
        }
    }

    /// <summary>One step's outcome as the console prints it: the same line the window shows, with its time and bytes.</summary>
    internal static string StepLine(SetupStepReport r) =>
        string.Create(CultureInfo.InvariantCulture, $"{r.StepNumber}. {r.Title}: {r.Message} [{r.StepId} {r.Outcome} {r.DurationMs} ms {r.Bytes} B") +
        (r.CauseCode is null ? "]" : " " + r.CauseCode + "]");

    /// <summary>
    /// Prints a line when a step starts, so a long step is seen running, and at most every 30 s what a waiting step waits for (Ctrl+C stops
    /// it); byte counts are left to the end line.
    /// </summary>
    private sealed class LineProgress(TextWriter output) : IProgress<SetupProgress>
    {
        private string? started;
        private long lastWaitAt = long.MinValue;

        public void Report(SetupProgress value)
        {
            if (value.Wait is { } wait)
            {
                if (lastWaitAt != long.MinValue && Environment.TickCount64 - lastWaitAt < 30_000) return;
                lastWaitAt = Environment.TickCount64;
                output.WriteLine(wait.Text);
                return;
            }
            if (value.Outcome is not null || value.BytesDone is not null || value.StepId == started) return;
            started = value.StepId;
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Step {value.StepNumber} of {value.TotalSteps}: {value.Title}…"));
        }
    }
}
