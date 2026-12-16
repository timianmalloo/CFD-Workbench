namespace CfdWorkbench.Cli.Tests;

/// <summary>`--harness` runs the CLI console harness and `--harness --sweep` only its sweep suite (item 25); `--sweep-child &lt;root&gt;` is the restart check's second process (StudioSweepCliTests),
/// on stubs only; anything else is xunit (tests/HarnessTests.cs).</summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        if (args is ["--sweep-child", var root])
        {
            CfdWorkbench.Analysis.CfdRun.RealSolverGuard.Arm();
            return StudioSweepCliTests.ChildAsync(root);
        }
        if (args is ["--harness", "--sweep"])
        {
            CfdWorkbench.Analysis.CfdRun.RealSolverGuard.Arm();
            return StudioSweepCliTests.RunAsync().ContinueWith(t => t.Result == 0 ? 0 : 1, TaskScheduler.Default);
        }
        return CfdWorkbench.Tests.HarnessEntry.Run(args, rest => { CfdWorkbench.Analysis.CfdRun.RealSolverGuard.Arm(); return CliHarness.Run(rest); },
            SelfRegisteredExtensions.AddSelfRegisteredExtensions);
    }
}
