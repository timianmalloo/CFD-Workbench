namespace CfdWorkbench.Analysis.Tests;

/// <summary>`--hold-run-log &lt;folder&gt;` and `--start-run &lt;root&gt; &lt;name&gt;` are the other processes of the CfdRunLogTests checks; `--harness …` runs the Analysis console harness; anything else is xunit (tests/HarnessTests.cs).</summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        if (args is ["--hold-run-log", var folder])
        {
            CfdRunLogTests.HoldUntilKilled(folder);
            return Task.FromResult(0);
        }
        if (args is ["--start-run", var runsRoot, var name])
        {
            CfdWorkbench.Analysis.CfdRun.RealSolverGuard.Arm();
            CfdRunLogTests.StartUntilKilled(runsRoot, name);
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
