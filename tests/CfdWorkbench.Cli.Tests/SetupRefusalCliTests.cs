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

    /// <summary>Ruling 372 (WarmWaterBase): 25 kn (12.861111 m/s) in 24.5 C fresh (+10°/-4°), 25 C salt (+3°), and 15 C salt (+10°) are admitted
    /// with null beyondCheckedLimit; 25 kn in 25 C fresh and 26 kn in 24.5 C fresh are refused before staging with COPY-1554 in m/s.</summary>
    private static async Task CheckCfdRunSpeedAsync()
    {
        string work = Work("setup-refusal-speed-");
        string runs = Path.Combine(work, "runs"), output = Path.Combine(work, "out.cfdw.json");
        // Above WarmWaterBase speed-over-viscosity ceiling: 25 kn fresh 25 C (fastest 12.72 m/s) and 26 kn fresh 24.5 C (fastest 12.87 m/s).
        var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "12.861111", "--water", "fresh", "--water-temp", "25", "--distro", NoSuchDistro, "--json");
        var (code, reason) = Refusal(text);
        Require(exit == 2 && code == RunSetupRefusals.SpeedCode, $"refused by name ({exit}): {text}");
        Require(reason.Contains("checked envelope", StringComparison.Ordinal) && reason.Contains("fresh water at 25 °C", StringComparison.Ordinal)
            && reason.Contains("12.72 m/s", StringComparison.Ordinal), "COPY-1554 water and fastest speed in m/s: " + reason);
        Require(!Directory.Exists(runs) && !File.Exists(output), "nothing staged and nothing saved");

        (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "13.375556", "--alpha", "10", "--water", "fresh", "--water-temp", "24.5", "--distro", NoSuchDistro, "--json");
        Require(exit == 2 && Refusal(text).Code == RunSetupRefusals.SpeedCode && Refusal(text).Reason.Contains("12.87 m/s", StringComparison.Ordinal),
            $"26 kn fresh 24.5 C refused with 12.87 m/s ({exit}): {text}");
        Require(!Directory.Exists(runs), "nothing staged");

        // Admitted WarmWaterBase corners: 25 kn 24.5 C fresh (+10° and -4°), 25 kn 25 C salt (+3°), 25 kn 15 C salt (+10°) -> null beyondCheckedLimit.
        foreach (var (waterKind, temp, alpha) in new[] { ("fresh", "24.5", "10"), ("fresh", "24.5", "-4"), ("salt", "25", "3"), ("salt", "15", "10") })
        {
            (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
                "--speed", "12.861111", "--alpha", alpha, "--water", waterKind, "--water-temp", temp, "--distro", NoSuchDistro, "--json");
            using var doc = JsonDocument.Parse(text);
            Require(doc.RootElement.TryGetProperty("runId", out _) && doc.RootElement.GetProperty("beyondCheckedLimit").ValueKind == JsonValueKind.Null,
                $"WarmWaterBase corner ({waterKind} {temp} C, {alpha}°) admitted without beyondCheckedLimit ({exit}): {text}");
        }
    }

    /// <summary>
    /// Ruling 372 (WarmWaterBase angle bounds) on the command line's two surfaces: angles &lt; -4° or &gt; +10° are refused before staging with
    /// COPY-1555 by both cfd-run and Studio console, while cfd-run's --beyond-checked-limit overrides COPY-1555 and records CFD-SETUP-BEYOND-LIMIT.
    /// </summary>
    private static async Task CheckAngleTermAsync()
    {
        string work = Work("setup-refusal-angle-");
        string runs = Path.Combine(work, "runs"), output = Path.Combine(work, "out.cfdw.json");
        foreach (string badAlpha in new[] { "-5", "11" })
        {
            var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
                "--speed", "7.716667", "--alpha", badAlpha, "--water", "salt", "--water-temp", "20", "--distro", NoSuchDistro, "--json");
            var (code, reason) = Refusal(text);
            Require(exit == 2 && code == RunSetupRefusals.SpeedCode && reason.Contains("-4° to 10°", StringComparison.Ordinal),
                $"cfd-run refuses angle {badAlpha}° with COPY-1555 ({exit}): {text}");
            Require(!Directory.Exists(runs) && !File.Exists(output), "nothing staged and nothing saved");
        }

        // cfd-run --beyond-checked-limit overrides COPY-1555 on console only and records CFD-SETUP-BEYOND-LIMIT.
        foreach (string badAlpha in new[] { "-5", "11" })
        {
            var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
                "--speed", "7.716667", "--alpha", badAlpha, "--water", "salt", "--water-temp", "20", "--distro", NoSuchDistro, RunSetupRefusals.BeyondLimitFlag, "--json");
            using (var doc = JsonDocument.Parse(text))
                Require(doc.RootElement.TryGetProperty("runId", out _) && doc.RootElement.GetProperty("beyondCheckedLimit").GetString() == RunSetupRefusals.BeyondLimitLabel,
                    $"--beyond-checked-limit overrides angle {badAlpha}° and labels it ({exit}): {text}");
            string saved = await File.ReadAllTextAsync(output);
            Require(saved.Contains(RunSetupRefusals.BeyondLimitCode, StringComparison.Ordinal), $"saved record carries CFD-SETUP-BEYOND-LIMIT for angle {badAlpha}°");
        }

        // Studio console refuses out-of-range fixed angles (-5° and 12°) before staging with COPY-1555.
        var factory = new CountingFactory();
        StudioSolveConsole.SubstrateFactory = factory;
        foreach (string badPoint in new[] { "15kn@-5deg", "15kn@12deg" })
        {
            var (exit, text) = await RunAsync("studio", "cmd", "example", "--exec", $"/solve confirm --points {badPoint} --depth 45cm --water salt --water-temp 20");
            Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains("-4° to 10°", StringComparison.Ordinal)
                && factory.CreateCalls == 0, $"Studio console refuses {badPoint} with COPY-1555 ({exit}): {text}");
        }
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
        // Above WarmWaterBase speed ceiling (25 kn fresh 25 C): --beyond-checked-limit overrides COPY-1554 and records CFD-SETUP-BEYOND-LIMIT.
        var (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "12.861111", "--water", "fresh", "--water-temp", "25", "--distro", NoSuchDistro, RunSetupRefusals.BeyondLimitFlag, "--json");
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

        // Within WarmWaterBase (even at its worst corner: 25 kn fresh 24.5 C +10°) the flag adds no label.
        (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--mesher", "structured",
            "--speed", "12.861111", "--alpha", "10", "--water", "fresh", "--water-temp", "24.5", "--distro", NoSuchDistro, RunSetupRefusals.BeyondLimitFlag, "--json");
        using (var doc = JsonDocument.Parse(text))
            Require(doc.RootElement.GetProperty("beyondCheckedLimit").ValueKind == JsonValueKind.Null, $"within WarmWaterBase, no label ({exit}): {text}");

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
            $"/solve confirm --points 25kn@3deg --depth 45cm --water fresh --water-temp 25 {RunSetupRefusals.BeyondLimitFlag}");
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
        // Admitted WarmWaterBase corners prepare cleanly with zero "never above 6°" copy.
        foreach (string okCmd in new[]
        {
            "/solve --points 25kn@10deg --depth 45cm --water fresh --water-temp 24.5",
            "/solve --points 25kn@-4deg --depth 45cm --water fresh --water-temp 24.5",
            "/solve --points 25kn@3deg --depth 45cm --water salt --water-temp 25",
            "/solve --points 25kn@10deg --depth 45cm --water salt --water-temp 15",
        })
        {
            var (okExit, okText) = await RunAsync("studio", "cmd", "example", "--exec", okCmd);
            Require(okExit == 0 && okText.Contains("Simulation setup ready", StringComparison.Ordinal)
                && !okText.Contains("never above 6°", StringComparison.Ordinal),
                $"WarmWaterBase corner ready ({okCmd}, exit {okExit}): {okText}");
        }

        // Above WarmWaterBase speed ceiling: refused with COPY-1554, with or without --experiment.
        foreach (string flag in new[] { "", "--experiment " })
        {
            var (exit, text) = await RunAsync("studio", "cmd", "example", "--exec", $"/solve confirm {flag}--points 25kn@3deg --depth 45cm --water fresh --water-temp 25");
            Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains("24.74 knots", StringComparison.Ordinal)
                && text.Contains("checked envelope", StringComparison.Ordinal), $"25 kn fresh 25 C, '{flag}' ({exit}): {text}");
        }
        // The setup step says it before it says "ready".
        var (setupExit, setupText) = await RunAsync("studio", "cmd", "example", "--exec", "/solve --experiment --points 26kn@10deg --depth 45cm --water fresh --water-temp 24.5");
        Require(setupExit == 2 && setupText.Contains("25.02 knots", StringComparison.Ordinal) && !setupText.Contains("Simulation setup ready", StringComparison.Ordinal),
            $"26 kn fresh 24.5 C is refused at setup, as an experiment too ({setupExit}): {setupText}");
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
