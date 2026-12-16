using System.Text.Json;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Ruling 340 (FR-113) live proof: T6's live setup run repeated through the setup executor on this computer, under a scratch name
/// in an app root whose path holds a space. Opt-in only (CFDW_LIVE_SETUP_EXECUTOR=1 and CFDW_SETUP_EXEC_DISTRO=cfdw-setupproof-...),
/// in a lease window the coordinator grants (docs/proof/setup-executor). The executor downloads, imports, adds the package source,
/// installs, identifies and smokes; the scratch distro then qualifies by the product's own check, and Remove takes it away.
/// </summary>
internal static class SetupExecutorLiveProof
{
    private const string Name = "SetupExecutor_Live_ScratchName_RunQualifyRemove";

    internal static void Run()
    {
        string? name = Environment.GetEnvironmentVariable("CFDW_SETUP_EXEC_DISTRO");
        if (!string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_SETUP_EXECUTOR"), "1", StringComparison.Ordinal) || name is null ||
            !name.StartsWith(SetupExecutorOptions.ScratchPrefix, StringComparison.Ordinal) || !OperatingSystem.IsWindows())
        {
            Console.WriteLine($"SKIP {Name} live-setup-only (set CFDW_LIVE_SETUP_EXECUTOR=1 and CFDW_SETUP_EXEC_DISTRO={SetupExecutorOptions.ScratchPrefix}...)");
            return;
        }
        Check(Name, () => Live(name));
    }

    private static void Live(string name)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("setup runs on Windows only");
        string root = Environment.GetEnvironmentVariable("CFDW_SETUP_EXEC_ROOT") ??
                      Path.Combine(StripFixtureTests.RepoRoot(), ".tmp-cfd", "setup proof root");
        Require(root.Contains(' ', StringComparison.Ordinal), "the app root holds a space, as the product's does (TOOL-NAME-RULE)");
        var options = new SetupExecutorOptions(Path.GetFullPath(root), name);
        options.Validate();
        string receiptPath = Environment.GetEnvironmentVariable("CFDW_SETUP_EXEC_RECEIPT") ?? Path.Combine(options.AppRoot, "receipt.json");
        var receipt = new Dictionary<string, object?> { ["scratchDistro"] = name, ["startedUtc"] = DateTimeOffset.UtcNow.ToString("O") };

        var probe = new WindowsHostSurveyProbe();
        var before = probe.SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
        Require(!before.WslDistros.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)), $"{name} already exists; this proof makes its own");
        receipt["arch"] = before.Arch.ToString();
        receipt["distrosBefore"] = before.WslDistros.Select(d => d.Name).ToList();
        receipt["runDistroBefore"] = RouteCatalogue.PickWslDistro(before.WslDistros);

        Directory.CreateDirectory(options.AppRoot);
        var store = new SetupFactStore(Path.Combine(options.AppRoot, "solver-setup"));
        var executor = new SetupExecutor(store, new WindowsSetupActions(options), options);
        try
        {
            var run = executor.RunAsync("live-t9", _ => true, new InlineProgress<SetupProgress>(p =>
            {
                if (p.Outcome is null && p.BytesDone is null) Console.WriteLine($"SETUP-EXEC step {p.StepNumber} of {p.TotalSteps}: {p.StepId}");
            })).GetAwaiter().GetResult();
            receipt["run"] = Describe(run);
            foreach (var step in run.Steps) Console.WriteLine($"SETUP-EXEC {step.StepId} {step.Outcome} {step.DurationMs} ms {step.Bytes} B {step.Message}");
            Equal(SetupRunOutcome.Ready, run.Outcome, run.Last?.Message ?? "");

            var after = probe.SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            var refusal = CfdSubstrateQualification.Qualify(true, after, name);
            receipt["qualificationOfScratch"] = refusal?.ToString() ?? "qualified";
            receipt["runDistroWithScratchPresent"] = RouteCatalogue.PickWslDistro(after.WslDistros);
            Require(refusal is null, "the scratch distro qualifies by the product's own check: " + refusal);
            Equal(receipt["runDistroBefore"], receipt["runDistroWithScratchPresent"], "the scratch distro does not change what runs pick");
        }
        finally
        {
            var removal = executor.RemoveAsync("live-t9").GetAwaiter().GetResult();
            receipt["remove"] = Describe(removal);
            foreach (var step in removal.Steps) Console.WriteLine($"SETUP-EXEC {step.StepId} {step.Outcome} {step.DurationMs} ms {step.Bytes} B {step.Message}");
            var end = probe.SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            receipt["distrosAfter"] = end.WslDistros.Select(d => d.Name).ToList();
            receipt["finishedUtc"] = DateTimeOffset.UtcNow.ToString("O");
            Directory.CreateDirectory(Path.GetDirectoryName(receiptPath)!);
            File.WriteAllText(receiptPath, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("SETUP-EXEC receipt " + receiptPath);
        }
        var gone = probe.SurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
        Require(!gone.WslDistros.Any(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)), "the scratch distro is removed");
        Require(gone.WslDistros.Select(d => d.Name).Order(StringComparer.Ordinal).SequenceEqual(before.WslDistros.Select(d => d.Name).Order(StringComparer.Ordinal)),
            "every other distro is as it was");
    }

    private static object Describe(SetupRunResult r) => new
    {
        outcome = r.Outcome.ToString(),
        totalMs = r.TotalMs,
        solverDistro = r.SolverDistro,
        removedByCleanup = r.RemovedByCleanup,
        steps = r.Steps.Select(s => new { s.StepId, outcome = s.Outcome.ToString(), s.DurationMs, s.Bytes, s.CauseCode, s.Message }).ToList()
    };

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }
}
