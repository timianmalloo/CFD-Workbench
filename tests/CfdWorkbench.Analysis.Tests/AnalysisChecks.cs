using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// The Analysis console harness (design area3-analysis.md §18.2 PRE). Each check prints <c>PASS name</c> or
/// <c>FAIL name …</c>, then <c>COST name ms</c> (its wall time, invariant culture, three decimals) for the C-5 cost
/// check. Repository files are never read: a file a check needs ships beside the binary as Content (DESIGN.md).
/// </summary>
internal static class AnalysisChecks
{
    private static int failures;
    // The Core harness's subset selector: comma-separated check-name prefixes. A prefix that selects no check fails the
    // run, so a subset can never pass empty (HARNESS-SILENT-EXIT).
    private static readonly string[]? only = Environment.GetEnvironmentVariable("CFD_TEST_ONLY")?
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static readonly HashSet<string> matched = [];
    // Measurement-only switch for the CompareFields encode check (about 2.5 minutes at the 32 MB cap, asserts no bound): off by
    // default, so the ring and CI print one SKIP line for it. tools/run-tests.sh unsets it.
    internal static readonly bool EncodeTiming = Environment.GetEnvironmentVariable("CFD_COMPARE_ENCODE_TIMING") == "1";

    internal static int Run(string[] args)
    {
        (int Index, int Count)? part;
        try { part = ParsePart(args); }
        catch (ArgumentException error) { Console.WriteLine("FAIL PARTITION " + error.Message); return 1; }
        // Readiness tier: tools/readiness-ring.sh starts it, in parts; tools/run-tests.sh never does. The hints are the summed COST
        // lines of a run of 2026-12-30 (Release, ARM64 laptop); a stale hint costs balance, never coverage.
        if (args.Contains("--readiness"))
        {
            var tier = new (int CostHintMs, Action Run)[]
            {
                (8760, LatticeFixtureTests.RunReadiness), (852, RunStoreTests.RunReadiness), (623, FreshnessTests.RunReadiness),
                (145, PanelCpTests.RunReadiness), (1279, StripFixtureTests.RunReadiness), (3428, SectionSeamTests.RunReadiness),
                (3302, TipCavitationTests.RunReadiness), (5739, DxSectionTests.RunReadiness), (15636, SectionForceTests.RunReadiness),
                (1311, ProjectionTests.RunReadiness), (152, PolarSeamTests.RunReadiness), (194, PolarNumericsTests.RunReadiness),
            };
            int[] share = Assign(tier.Select(suite => suite.CostHintMs).ToArray(), part?.Count ?? 1);
            for (int i = 0; i < tier.Length; i++)
                if (part is not { } mine || share[i] == mine.Index - 1) tier[i].Run();
            return Finish();
        }
        // B4 (ANALYSIS-HARNESS-GROWTH): the fast ring runs this harness as parts, `--part=k/n`. A group is one test class and
        // runs whole, because checks inside a class share fixtures (F-6's trio feeds F-15, F-15b). Every group lands in exactly
        // one part: groups are placed longest first onto the least-loaded part by CostHintMs (ties to the lower part), the same
        // arithmetic in every part, so the parts together run each check once. Hints are the GROUP wall times of one whole run (2026-12-31, Release, the join ring of the ARM64 laptop); a group costs more cold than after the groups that warm it, so do not feed a part's own GROUP lines back in (docs/proof/abl/measure.md). Re-measure when a track adds checks. A stale hint costs balance, never coverage.
        var groups = new List<(string Name, int CostHintMs, Action Run)>
        {
            ("Architecture", 6, ArchitectureTests.Run), ("RunStore", 681, RunStoreTests.Run), ("Lattice", 593, LatticeFixtureTests.Run),
            ("Strip", 171, StripFixtureTests.Run), ("Service", 882, ServiceTests.Run), ("Freshness", 581, FreshnessTests.Run),
            ("Projection", 34, ProjectionTests.Run), ("Labels", 151, LabelsTests.Run), ("LoadsView", 6, LoadsViewTests.Run),
            ("PanelCp", 28, PanelCpTests.Run), ("SectionEstimator", 49, SectionEstimatorTests.Run),
            ("Cavitation", 7, CavitationTests.Run), ("NeuralFoil", 1755, NeuralFoilTests.Run), ("SectionRange", 26955, SectionRangeTests.Run),
            ("PolarSeam", 14, PolarSeamTests.Run),
            ("SectionSeam", 1207, SectionSeamTests.Run),
            ("ProvenanceSeam", 35, ProvenanceSeamTests.Run),
            ("PolarNumerics", 20, PolarNumericsTests.Run),
            ("OperatingSearch", 21, OperatingSearchTests.Run),
            ("TipPolar", 3, TipPolarTests.Run),
            ("DxSection", 980, DxSectionTests.Run),
            ("NotResolved+SectionForce", 797, () => { NotResolvedTests.Run(); SectionForceTests.Run(); }),
            ("TeFloor", 27, () => { TeFloorLabelTests.Run(); StationGoldenTests.Run(); }),
            ("WingEstimator", 387, WingEstimatorTests.Run),
            ("Compare", 4216, CompareTests.Run),
            ("Sweeps", 5167, SweepTests.Run),
            ("SetupFeasibility", 13, SetupFeasibilityTests.Run),
            ("SolverLauncherSecurity", 2271, SolverLauncherSecurityTests.Run),
            ("SolverSetupAdapters", 845, SolverSetupAdapterTests.Run),
            ("SolverSetupService", 159, SolverSetupServiceTests.Run),
            ("SetupExecutor", 1503, SetupExecutorTests.Run),
            ("CfdRunPipeline", 104191, CfdRunPipelineTests.Run),
            ("CfdHarvester", 1209, CfdHarvesterTests.Run),
            ("ResultsService", 1251, ResultsServiceTests.Run),
            ("AssistantService", 6587, AssistantServiceTests.Run),
            ("Guided", 5562, () => { GuidedLoopbackTests.Run(); GuidedServiceTests.Run(); }),
            ("EvalGateHardening", 17119, EvalGateHardeningServiceTests.Run), ("EvalV3", 10193, EvalV3ReplayTests.Run),
            ("NotebookOrchestrator", 4477, NotebookOrchestratorTests.Run),
            ("RoundedTipAnalysis", 9896, RoundedTipAnalysisTests.Run),
            ("OptimizationEngine", 239829, OptimizationEngineTests.Run),
            ("StudioAnalysis", 20837, StudioAnalysisTests.Run),
            ("MeshHashInvariance", 682, MeshHashInvarianceTests.Run),
            ("SpaldingContingency", 492, SpaldingWallLawContingencyTests.Run),
            ("WingGoalSeeker", 56966, WingGoalSeekerTests.Run),
            ("CouncilSourceAssessment", 942, CouncilSourceAssessmentTests.Run),
            ("WingDraft", 96900, () => { WingRequestReaderTests.Run(); WingRequestRuleTests.Run(); WingRecipeSizeTests.Run(); WingRoundingCheckTests.Run(); WingSourceEvaluatorTests.Run(); }),
            ("Wave6UnitsAndLiftDragChart", 2116, Wave6UnitsAndLiftDragChartTests.Run),
            ("BriefStyleCorpus", 44, BriefStyleCorpusTests.Run),
        };
        // Stage B adds these suites independently. Assign the whole class to one part, like every other group.
        foreach (var (name, costHintMs) in new[] { ("MultiModelRigorCouncil", 74419), ("WingCouncilBenchmark", 22917) })
        {
            var type = typeof(AnalysisChecks).Assembly.GetType($"{typeof(AnalysisChecks).Namespace}.{name}Tests");
            if (type == null) continue;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            Action run;
            if (type.GetMethod("Run", flags, Type.EmptyTypes) is { } simple)
                run = simple.CreateDelegate<Action>();
            else if (type.GetMethod("Run", flags, [typeof(string[])]) is { } withArgs)
            {
                var suite = withArgs.CreateDelegate<Action<string[]>>();
                run = () => suite([]); // The harness already handled --part.
            }
            else throw new MissingMethodException(type.FullName, "Run");
            groups.Add((name, costHintMs, run));
        }
        int[] owner = Assign(groups.Select(group => group.CostHintMs).ToArray(), part?.Count ?? 1);
        for (int i = 0; i < groups.Count; i++)
        {
            if (part is { } p && owner[i] != p.Index - 1) continue;
            long begun = Stopwatch.GetTimestamp();
            groups[i].Run();
            Console.WriteLine("GROUP " + groups[i].Name + " " + Stopwatch.GetElapsedTime(begun).TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture));
        }
        if (part is { } q) Console.WriteLine($"PARTITION {q.Index}/{q.Count} of {groups.Count} groups");
        return Finish();
    }

    // Longest first onto the least-loaded part; ties keep the lower part and the earlier group, so the result is a pure function.
    internal static int[] Assign(int[] costs, int parts)
    {
        var load = new long[parts];
        var owner = new int[costs.Length];
        foreach (int g in Enumerable.Range(0, costs.Length).OrderByDescending(g => costs[g]).ThenBy(g => g))
        {
            int best = 0;
            for (int k = 1; k < parts; k++) if (load[k] < load[best]) best = k;
            owner[g] = best;
            load[best] += costs[g];
        }
        return owner;
    }

    private static (int Index, int Count)? ParsePart(string[] args)
    {
        string? value = args.LastOrDefault(arg => arg.StartsWith("--part=", StringComparison.Ordinal))?["--part=".Length..];
        if (value is null) return null;
        string[] fields = value.Split('/');
        if (fields.Length == 2 && int.TryParse(fields[0], out int k) && int.TryParse(fields[1], out int n) && k >= 1 && k <= n) return (k, n);
        throw new ArgumentException($"--part={value} is not k/n with 1 <= k <= n");
    }

    private static int Finish()
    {
        bool selectionMatched = true;
        if (only is not null)
        {
            string[] unmatched = only.Length == 0 ? ["(empty selector)"] : only.Where(prefix => !matched.Contains(prefix)).ToArray();
            foreach (string prefix in unmatched) Console.WriteLine("FAIL SELECTOR " + prefix + " matched no check");
            selectionMatched = unmatched.Length == 0;
        }
        Console.WriteLine($"RESULT failures={failures}");
        return failures == 0 && selectionMatched ? 0 : 1;
    }

    internal static void Check(string name, Action assertion)
    {
        if (only is not null)
        {
            string[] hits = only.Where(prefix => name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (hits.Length == 0) return;
            matched.UnionWith(hits);
        }
        long started = Stopwatch.GetTimestamp();
        // Test-runner boundary: report unexpected exceptions as failures and continue.
        try { assertion(); Console.WriteLine("PASS " + name); }
        catch (Exception failure) { failures++; Console.WriteLine("FAIL " + name + " " + failure.GetType().Name + ": " + failure.Message); }
        double ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Console.WriteLine("COST " + name + " " + ms.ToString("F3", CultureInfo.InvariantCulture));
    }

    internal static void Equal<T>(T expected, T actual, string what = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{what} expected {expected}; actual {actual}".TrimStart());
    }
}
