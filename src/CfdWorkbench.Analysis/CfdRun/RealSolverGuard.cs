using CfdWorkbench.Analysis.SolverSetup;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>What a run's first event records about how it was started (<see cref="CfdCasePipelineService.ExecuteAsync"/>).</summary>
public sealed record CfdRunStartNote(string Code, string Reason);

/// <summary>
/// The lease guard for test harnesses (Ruling 345 item 6; class REFUSAL-CHECK-REACHES-REAL-SOLVER): a harness arms it at its entry, and
/// while it is armed a <see cref="LocalCfdRunSubstrate"/> built with the real process runner gets one that refuses every process, so no
/// check can mesh or solve in WSL without the solver lease. A live check opts in as it always has, with a <c>CFDW_LIVE_WSL_*</c> variable set
/// to 1. The product never arms it. Desktop checks have their own guard (the harness swaps in a factory with no real solver).
/// </summary>
public static class RealSolverGuard
{
    /// <summary>The code in the refused process's error output, which the run's failure reason carries.</summary>
    public const string RefusedCode = "CFD-TEST-NO-LEASE";

    /// <summary>Set by a test harness at its entry; never by the product.</summary>
    public static bool Armed { get; private set; }

    public static void Arm() => Armed = true;

    /// <summary>Whether this process opted in to a live run: any <c>CFDW_LIVE_WSL_*</c> variable set to 1.</summary>
    public static bool LiveOptIn() =>
        Environment.GetEnvironmentVariables().Keys.OfType<string>()
            .Any(name => name.StartsWith("CFDW_LIVE_WSL_", StringComparison.OrdinalIgnoreCase) && Environment.GetEnvironmentVariable(name) == "1");

    /// <summary>The runner a real substrate uses: the system's, or, in an armed harness with no live opt-in, one that refuses.</summary>
    public static IProcessRunner Runner() => Armed && !LiveOptIn() ? new RefusingRunner() : new SystemProcessRunner();

    /// <summary>Starts nothing: every process fails at once with <see cref="RefusedCode"/>, so the run ends Failed on its normal path.</summary>
    private sealed class RefusingRunner : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new ProcessRunResult(126, "",
                $"A test harness may not start {request.Executable} without the solver lease ({RefusedCode}); set a CFDW_LIVE_WSL_* opt-in in a lease window.",
                Cancelled: false, TimedOut: false, DurationMs: 0));
    }
}
