namespace CfdWorkbench.Analysis.Tests;

/// <summary>`--hold-run-log &lt;folder&gt;` is the second process of a CfdRunLogTests check; `--harness …` runs the Analysis console harness; anything else is xunit (tests/HarnessTests.cs).</summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        if (args is ["--hold-run-log", var folder])
        {
            CfdRunLogTests.HoldUntilKilled(folder);
            return Task.FromResult(0);
        }
        return CfdWorkbench.Tests.HarnessEntry.Run(args, rest =>
        {
            CfdWorkbench.Analysis.CfdRun.RealSolverGuard.Arm();
            GeminiTransportAndSettingsV2Tests.Run(rest);
            Wave7WingfoilBenchmarksTests.Run(rest);
            LiveGpuLbmSimulatorTests.Run(rest);
            return Task.FromResult(AnalysisChecks.Run(rest));
        }, SelfRegisteredExtensions.AddSelfRegisteredExtensions);
    }
}
