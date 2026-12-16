namespace CfdWorkbench.Cli.Tests;

/// <summary>`--harness` runs the CLI console harness; anything else is xunit (tests/HarnessTests.cs).</summary>
internal static class Program
{
    private static Task<int> Main(string[] args) =>
        CfdWorkbench.Tests.HarnessEntry.Run(args, rest => { CfdWorkbench.Analysis.CfdRun.RealSolverGuard.Arm(); return CliHarness.Run(rest); }, SelfRegisteredExtensions.AddSelfRegisteredExtensions);
}
