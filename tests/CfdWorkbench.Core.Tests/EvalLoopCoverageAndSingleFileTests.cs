using System.Diagnostics;
using System.Text.Json;
using CfdWorkbench.Core.Assistant;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class EvalLoopCoverageAndSingleFileTests
{
    private const string Probe = "--foil-without-json-reflection";

    internal static int Run(string[] args)
    {
        if (args is [Probe]) return ParseWithoutReflection();

        // IdentityTests sets up partitioning inside Run. Use part 1 for these entry-point checks
        // and leave readiness and fixture-writing modes alone.
        if (args is [] || args is [var part] && part.StartsWith("--part=1/", StringComparison.Ordinal))
        {
            Check("EvalLoop_D2_AllSixStepsCovered", LoopCoverage);
            Check("EvalLoop_V3_ReceiptAndLiveRequestCount", ReceiptAndLiveRequestCount);
            Check("FoilSingleFile_ExampleParsesWithoutJsonReflection", SingleFile);
        }
        return IdentityTests.Run(args);
    }

    private static void LoopCoverage()
    {
        const string loop = "eval-15-guided-loop";
        (string Step, string Item, string Case, AssistantProposalKind Kind)[] expected =
        [
            ("goal", loop, "c15-loop-goal", AssistantProposalKind.RequirementDecomp),
            ("candidate", loop, "c15-loop-candidate", AssistantProposalKind.CandidateIntentDelta),
            ("CAD edit", loop, "c15-loop-cad-edit", AssistantProposalKind.GeometryEdit),
            ("re-analysis", loop, "c15-loop-reanalysis", AssistantProposalKind.AnalysisExplanation),
            ("Explain", "eval-14-contextual-qa", "c14-explanation-step", AssistantProposalKind.ContextualQa),
            ("optimize seed", loop, "c15-loop-optimize-seed", AssistantProposalKind.ExperimentConfig)
        ];
        var live = LiveCases()
            .Select(c => (c.ItemId, c.CaseId, c.ProposalKind)).ToHashSet();
        var uncovered = expected.Where(step => !live.Contains((step.Item, step.Case, step.Kind)))
            .Select(step => step.Step).ToArray();
        Equal(6, expected.Select(step => step.Step).Distinct().Count());
        Equal(6, expected.Select(step => step.Case).Distinct().Count());
        Equal(0, uncovered.Length, "Uncovered D2 steps: " + string.Join(", ", uncovered));
    }

    private static IEnumerable<AssistantEvalCase> LiveCases() =>
        AssistantEvalSuite.GetSuiteDefinition().Where(item => !item.Reserved)
            .SelectMany(item => item.Cases.Where(c => c.ItemId == item.ItemId))
            .Where(AssistantEvalSuite.SentToModelWhenLive);

    private static void ReceiptAndLiveRequestCount()
    {
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        Equal(AssistantEvalThresholds.V3, AssistantEvalSuite.EvalThresholdsVersion);
        Equal(15, suite.Count);
        // W4 (ebf48cfb) predates the CFD and chord cases added in 934c0631 and e33947aa.
        int w4Cases = LiveCases().Count(c => c.CaseId is not ("c15-loop-cfd-check" or "c13-set-chord-dimension-and-sweep"));
        Equal(75, w4Cases * AssistantEvalSuite.SamplesPerCase);
        Equal(85, AssistantEvalSuite.LiveRequestCount);
    }

    private static void SingleFile()
    {
        // JsonSerializer caches the switch on first use. Isolate it from every other check.
        string host = Path.Combine(AppContext.BaseDirectory, "CfdWorkbench.Core.Tests" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        var start = new ProcessStartInfo(host) { UseShellExecute = false, ArgumentList = { "--harness", Probe } };
        start.Environment["CFD_TEST_ONLY"] = "FoilSingleFile_";
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Could not start the FoilDSL probe");
        if (!child.WaitForExit(4000))
        {
            child.Kill();
            throw new TimeoutException("FoilDSL probe timed out");
        }
        Equal(0, child.ExitCode, "FoilDSL probe");
    }

    private static int ParseWithoutReflection()
    {
        AppContext.SetSwitch("System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault", false);
        if (JsonSerializer.IsReflectionEnabledByDefault)
        {
            Console.WriteLine("JSON reflection is still enabled in the FoilDSL probe");
            return 1;
        }
        string path = Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil");
        var parsed = FoilSource.Parse(File.ReadAllBytes(path));
        if (parsed.IsParsed) return 0;
        foreach (var diagnostic in parsed.Diagnostics)
            Console.WriteLine($"{diagnostic.Code} at {diagnostic.Line}:{diagnostic.ScalarColumn}");
        return 2;
    }
}
