using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Cli;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;

/// <summary>
/// The two setup refusals (Rulings 342, 344) on the command line's two surfaces: <c>cfd-run run</c> and <c>studio cmd "/solve ..."</c>.
/// Each refuses by name before anything is staged. Nothing here starts a solver: a refused run never reaches one, and the console's
/// factory is a counting stub or the product factory under a temporary root.
/// </summary>
internal static class SetupRefusalCliTests
{
    /// <summary>A distro no computer has: with a refusal removed (a red-first run), a check fails at the first WSL call and never solves
    /// (class REFUSAL-CHECK-REACHES-REAL-SOLVER).</summary>
    private const string NoSuchDistro = "cfdw-no-such-distro-t8";

    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunOne("SetupRefusalCli_CfdRun_SpeedTooFastForTheWater_RefusedBeforeStaging", CheckCfdRunSpeedAsync);
        failures += await RunOne("SetupRefusalCli_AngleTerm_Ruling351_CfdRunAndStudioConsole_RefuseEe4eb867_OverrideStillStarts", CheckAngleTermAsync);
        failures += await RunOne("SetupRefusalCli_CfdRun_RunsFolderWithAQuote_RefusedByCharacterAndFolder", CheckCfdRunFolderAsync);
        failures += await RunOne("SetupRefusalCli_StudioSolve_SpeedTooFastForTheWater_RefusedAtSetupAndConfirm_FlagOrNot", CheckConsoleSpeedAsync);
        failures += await RunOne("SetupRefusalCli_StudioSolve_ProductRootWithAQuote_RefusedByName_SaysWhereItIsSet", CheckConsoleFolderAsync);
        failures += await RunOne("SetupRefusalCli_CfdRun_BeyondCheckedLimit_RunsAndIsLabelledInRecordAndResult", CheckCfdRunBeyondLimitAsync);
        failures += await RunOne("SetupRefusalCli_StudioSolve_TakesNoSpeedOverride", CheckStudioHasNoOverrideAsync);
        failures += await RunOne("SetupRefusalCli_HarnessLeaseGuard_RealSubstrateStartsNoProcessWithoutOptIn", CheckHarnessLeaseGuardAsync);
        failures += await RunOne("SetupRefusalCli_ArmedHarness_NeverChangesTheRealRememberedRunsFolder", CheckRealRunsFolderGuardAsync);
        return failures;
    }

    /// <summary>
    /// FR-117: the armed harness refuses to change the real remembered runs folder. The folder given is one OpenFOAM refuses, so with the
    /// guard removed (red first) the call returns a refusal and writes nothing.
    /// </summary>
    private static Task CheckRealRunsFolderGuardAsync()
    {
        Require(RealSolverGuard.Armed, "the harness entry arms the guard");
        var real = RunsFolderSetting.Product();
        bool existed = File.Exists(real.FilePath);
        string? code = null;
        try { real.Choose(@"C:\never'here"); } catch (CfdWorkbench.Core.ContractError e) { code = e.Code; }
        Require(code == RunsFolderSetting.HarnessWriteCode, "a write to the real remembered folder is refused: " + code);
        Require(File.Exists(real.FilePath) == existed, "the real record is as it was");
        return Task.CompletedTask;
    }

    private static async Task<int> RunOne(string name, Func<Task> check)
    {
        try
        {
            await check();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
        finally
        {
            StudioSolveConsole.SubstrateFactory = null;
            foreach (string dir in made) if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            made.Clear();
        }
    }

    /// <summary>The folders this check made; each check removes its own when it ends.</summary>
    private static readonly List<string> made = [];

    private static string Work(string prefix)
    {
        string dir = TestTemp.NewDirectory(prefix);
        made.Add(dir);
        return dir;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task<(int Exit, string Text)> RunAsync(params string[] args)
    {
        var output = new StringWriter();
        int exit = await Cli.RunAsync(args, output);
        return (exit, output.ToString());
    }

    private static (string Code, string Reason) Refusal(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return (doc.RootElement.GetProperty("code").GetString()!, doc.RootElement.GetProperty("reason").GetString()!);
    }

    /// <summary>25 knots (12.861 m/s) in salt water at 25 C is run def899b6's point: refused with the fastest speed in m/s, the unit --speed takes.</summary>
    private static async Task CheckCfdRunSpeedAsync()
    {
        string work = Work("setup-refusal-speed-");
        string runs = Path.Combine(work, "runs"), output = Path.Combine(work, "out.cfdw.json");
        var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "12.861", "--water-temp", "25", "--distro", NoSuchDistro, "--json");
        var (code, reason) = Refusal(text);
        Require(exit == 2 && code == RunSetupRefusals.SpeedCode, $"refused by name ({exit}): {text}");
        Require(reason.Contains("too warm for the mesh", StringComparison.Ordinal) && reason.Contains("salt water at 25 °C", StringComparison.Ordinal)
            && reason.Contains("12.17 m/s", StringComparison.Ordinal), "the water and the fastest speed in m/s: " + reason);
        Require(!Directory.Exists(runs) && !File.Exists(output), "nothing staged and nothing saved");

        // Studio's --experiment does not exist here; fresh water at 15 C refuses 30 knots (15.433 m/s) too, at 28.75 knots (14.79 m/s).
        (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--speed", "15.433", "--water", "fresh", "--water-temp", "15", "--distro", NoSuchDistro, "--json");
        Require(exit == 2 && Refusal(text).Code == RunSetupRefusals.SpeedCode && Refusal(text).Reason.Contains("14.79 m/s", StringComparison.Ordinal), $"fresh water at 15 C ({exit}): {text}");
        Require(!Directory.Exists(runs), "nothing staged");
    }

    /// <summary>
    /// Ruling 351 on the command line's two surfaces: run ee4eb867's point (30 kn, 6 degrees, salt at 15 C) is refused by both, FR-084's
    /// 25 kn at 6 degrees is not, and cfd-run's override still starts past the new limit. Every start here is on a distro that does not
    /// exist, so a refusal removed (red first) fails at the first WSL call and never solves.
    /// </summary>
    private static async Task CheckAngleTermAsync()
    {
        string work = Work("setup-refusal-angle-");
        string runs = Path.Combine(work, "runs"), output = Path.Combine(work, "out.cfdw.json");
        var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "15.433333", "--alpha", "6", "--water-temp", "15", "--distro", NoSuchDistro, "--json");
        var (code, reason) = Refusal(text);
        Require(exit == 2 && code == RunSetupRefusals.SpeedCode && reason.Contains("14.57 m/s", StringComparison.Ordinal) && reason.Contains("and 6°", StringComparison.Ordinal),
            $"cfd-run refuses ee4eb867's point, with the fastest at 6 degrees in m/s ({exit}): {text}");
        Require(!Directory.Exists(runs) && !File.Exists(output), "nothing staged and nothing saved");

        (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "12.861", "--alpha", "6", "--water-temp", "15", "--distro", NoSuchDistro, "--json");
        using (var doc = JsonDocument.Parse(text))
            Require(doc.RootElement.TryGetProperty("runId", out _) && doc.RootElement.GetProperty("beyondCheckedLimit").ValueKind == JsonValueKind.Null,
                $"FR-084's 25 kn at 6 degrees is not refused, and is not labelled ({exit}): {text}");

        (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "15.433333", "--alpha", "6", "--water-temp", "15", "--distro", NoSuchDistro, RunSetupRefusals.BeyondLimitFlag, "--json");
        using (var doc = JsonDocument.Parse(text))
            Require(doc.RootElement.TryGetProperty("runId", out _) && doc.RootElement.GetProperty("beyondCheckedLimit").GetString() == RunSetupRefusals.BeyondLimitLabel,
                $"the override still starts past the new limit, and says so ({exit}): {text}");

        var factory = new CountingFactory();
        StudioSolveConsole.SubstrateFactory = factory;
        (exit, text) = await RunAsync("studio", "cmd", "example", "--exec", "/solve confirm --experiment --points 30kn@6deg --depth 45cm --water salt --water-temp 15");
        Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains("28.33 knots", StringComparison.Ordinal)
            && factory.CreateCalls == 0, $"the Studio console refuses ee4eb867's point at confirm ({exit}): {text}");
    }

    private static async Task CheckCfdRunFolderAsync()
    {
        string work = Work("setup-refusal-folder-");
        string runs = Path.Combine(work, "O'Brien runs"), output = Path.Combine(work, "out.cfdw.json");
        var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--section", "root", "--distro", NoSuchDistro, "--json");
        var (code, reason) = Refusal(text);
        Require(exit == 2 && code == RunSetupRefusals.RunsFolderCode, $"refused by name ({exit}): {text}");
        Require(reason.Contains(runs, StringComparison.Ordinal) && reason.Contains("apostrophe (')", StringComparison.Ordinal) && reason.Contains("--runs", StringComparison.Ordinal),
            "the folder, the character and --runs: " + reason);
        Require(!Directory.Exists(runs) && !File.Exists(output), "nothing staged and nothing saved");

        var help = new StringWriter();
        await Cli.RunAsync(["cfd-run", "bogus"], help);
        Require(help.ToString().Contains(RunSetupRefusals.RunsFolderCode, StringComparison.Ordinal) && help.ToString().Contains(RunSetupRefusals.SpeedCode, StringComparison.Ordinal),
            "the help names both refusals");
    }

    /// <summary>
    /// Ruling 345 item 2: with the console's one override, run def899b6's point goes past the refusal, and the run's record (its first
    /// event, in the saved project) and its result both say it ran beyond the checked limit. Within the limit the flag adds no label.
    /// Nothing reaches WSL: the harness's lease guard fails the run's first process, and the distro does not exist.
    /// </summary>
    private static async Task CheckCfdRunBeyondLimitAsync()
    {
        string work = Work("setup-refusal-beyond-");
        string runs = Path.Combine(work, "runs"), output = Path.Combine(work, "out.cfdw.json");
        var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "12.861", "--water-temp", "25", "--distro", NoSuchDistro, RunSetupRefusals.BeyondLimitFlag, "--json");
        using (var doc = JsonDocument.Parse(text))
        {
            var root = doc.RootElement;
            Require(root.TryGetProperty("runId", out _), $"past the refusal, the run is recorded ({exit}): {text}");
            Require(root.GetProperty("beyondCheckedLimit").GetString() == RunSetupRefusals.BeyondLimitLabel, "the result is labelled as run beyond the checked limit: " + text);
            // The run fails at its first process, which the guard refuses: the step's log in the case folder carries the guard's code.
            Require(exit == 6 && root.GetProperty("state").GetString() == "Failed"
                && Directory.EnumerateFiles(runs, "log.*", SearchOption.AllDirectories).Any(log => File.ReadAllText(log).Contains(RealSolverGuard.RefusedCode, StringComparison.Ordinal)),
                $"the lease guard stopped it before WSL ({exit}): {text}");
        }
        string saved = await File.ReadAllTextAsync(output);
        Require(saved.Contains(RunSetupRefusals.BeyondLimitCode, StringComparison.Ordinal), "the saved run record carries the override");

        // Within the limit the flag changes nothing: no label.
        (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "5", "--distro", NoSuchDistro, RunSetupRefusals.BeyondLimitFlag, "--json");
        using (var doc = JsonDocument.Parse(text))
            Require(doc.RootElement.GetProperty("beyondCheckedLimit").ValueKind == JsonValueKind.Null, $"within the limit, no label ({exit}): {text}");

        var help = new StringWriter();
        await Cli.RunAsync(["cfd-run", "bogus"], help);
        Require(help.ToString().Contains(RunSetupRefusals.BeyondLimitFlag, StringComparison.Ordinal), "the help names the override");
    }

    /// <summary>Ruling 345 item 2: the override is console only. Studio's /solve does not take it: the point is still refused and nothing is made.</summary>
    private static async Task CheckStudioHasNoOverrideAsync()
    {
        var factory = new CountingFactory();
        StudioSolveConsole.SubstrateFactory = factory;
        var (exit, text) = await RunAsync("studio", "cmd", "example", "--exec",
            $"/solve confirm --points 25kn@3deg --depth 45cm --water salt --water-temp 25 {RunSetupRefusals.BeyondLimitFlag}");
        Require(exit != 0 && factory.CreateCalls == 0, $"Studio takes no override ({exit}): {text}");
    }

    /// <summary>
    /// Ruling 345 item 6 (class REFUSAL-CHECK-REACHES-REAL-SOLVER): this harness arms the lease guard at its entry, so a real substrate
    /// built here starts no process without a CFDW_LIVE_WSL_* opt-in: its step fails with the guard's code, where without the guard it
    /// would call wsl.exe (here for a distro that does not exist, so a red-first run of this check never reaches a solver).
    /// </summary>
    private static async Task CheckHarnessLeaseGuardAsync()
    {
        Require(RealSolverGuard.Armed, "the harness entry arms the guard");
        if (RealSolverGuard.LiveOptIn()) return;   // a live run in a lease window: the guard stands down, as it should
        string work = Work("setup-refusal-guard-");
        var substrate = new LocalCfdRunSubstrate(work, hostOs: SetupOs.Windows, activationPathOrDistro: NoSuchDistro);
        var step = await substrate.ExecuteStepAsync(new SubstrateStepRequest("guard-check", work, work, CfdBackendKind.OpenFoamEsi, SubstrateStepKind.CheckMesh), CancellationToken.None);
        Require(step.ExitCode != 0 && step.StandardError.Contains(RealSolverGuard.RefusedCode, StringComparison.Ordinal),
            $"refused before any WSL call ({step.ExitCode}): {step.StandardError}");
    }

    private static async Task CheckConsoleSpeedAsync()
    {
        var factory = new CountingFactory();
        StudioSolveConsole.SubstrateFactory = factory;
        foreach (string flag in new[] { "", "--experiment " })
        {
            var (exit, text) = await RunAsync("studio", "cmd", "example", "--exec", $"/solve confirm {flag}--points 25kn@3deg --depth 45cm --water salt --water-temp 25");
            Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains("23.66 knots", StringComparison.Ordinal)
                && text.Contains("too warm for the mesh", StringComparison.Ordinal), $"run def899b6's point, '{flag}' ({exit}): {text}");
        }
        // The setup step says it before it says "ready".
        var (setupExit, setupText) = await RunAsync("studio", "cmd", "example", "--exec", "/solve --experiment --points 30kn@3deg --depth 45cm --water fresh --water-temp 15");
        Require(setupExit == 2 && setupText.Contains("28.75 knots", StringComparison.Ordinal) && !setupText.Contains("Simulation setup ready", StringComparison.Ordinal),
            $"30 kn fresh at 15 C is refused at setup, as an experiment too ({setupExit}): {setupText}");
        Require(factory.CreateCalls == 0, "a refused speed makes no substrate");
    }

    private static async Task CheckConsoleFolderAsync()
    {
        if (!OperatingSystem.IsWindows()) return;
        string work = Work("setup-refusal-root-");
        var store = new SetupFactStore(Path.Combine(work, "setup"));
        store.Append(SetupFactEnvelope.ForSurvey(new HostSurveyFact("survey-t", DateTimeOffset.UnixEpoch, SetupOs.Windows, "Windows 11", 28000, SetupArch.Arm64,
            null, false, true, true, true, 2, [new WslDistroInfo(NoSuchDistro, "Stopped", 2, false)], [], null, null, null, 1)));
        string root = Path.Combine(work, "O'Brien", "cfd-runs");
        StudioSolveConsole.SubstrateFactory = new LocalCfdRunSubstrateFactory(store, root, NoSuchDistro);
        var (exit, text) = await RunAsync("studio", "cmd", "example", "--exec", "/solve confirm --points 15kn@3deg --depth 45cm");
        // FR-117: the app now has the choice; the refusal says where it is made, and keeps the command line's own flag.
        Require(exit == 2 && text.Contains(RunSetupRefusals.RunsFolderCode, StringComparison.Ordinal) && text.Contains("Change runs folder", StringComparison.Ordinal)
            && text.Contains("cfd-run run --runs <folder>", StringComparison.Ordinal) && !text.Contains("cannot change the runs folder yet", StringComparison.Ordinal), $"refused by name, saying where the folder is set ({exit}): {text}");
        Require(!text.Contains("started", StringComparison.OrdinalIgnoreCase), "nothing reads as started (Ruling 345 item 4): " + text);
        Require(!Directory.Exists(root), "nothing staged under the root");
    }

    private sealed class CountingFactory : ICfdRunSubstrateFactory
    {
        public int CreateCalls { get; private set; }
        public CfdSubstrateRefusal? Qualify() => null;
        public CfdSubstrateChoice Create()
        {
            CreateCalls++;
            return new CfdSubstrateChoice(null, "stub-distro", CfdSubstrateRefusal.NotSurveyed);
        }
    }
}
