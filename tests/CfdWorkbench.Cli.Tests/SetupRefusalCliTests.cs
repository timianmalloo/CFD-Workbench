using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Cli;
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
        failures += await RunOne("SetupRefusalCli_CfdRun_RunsFolderWithAQuote_RefusedByCharacterAndFolder", CheckCfdRunFolderAsync);
        failures += await RunOne("SetupRefusalCli_StudioSolve_SpeedTooFastForTheWater_RefusedAtSetupAndConfirm_FlagOrNot", CheckConsoleSpeedAsync);
        failures += await RunOne("SetupRefusalCli_StudioSolve_ProductRootWithAQuote_RefusedByName_SaysWhereItIsSet", CheckConsoleFolderAsync);
        return failures;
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

        // The flag Studio has does not exist here; fresh water at 15 C refuses 30 knots (15.433 m/s) too, at 28.75 knots (14.79 m/s).
        (exit, text) = await RunAsync("cfd-run", "run", "example", "--out", output, "--runs", runs, "--speed", "15.433", "--water", "fresh", "--water-temp", "15", "--distro", NoSuchDistro, "--json");
        Require(exit == 2 && Refusal(text).Code == RunSetupRefusals.SpeedCode && Refusal(text).Reason.Contains("14.79 m/s", StringComparison.Ordinal), $"fresh water at 15 C ({exit}): {text}");
        Require(!Directory.Exists(runs), "nothing staged");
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
        Require(exit == 2 && text.Contains(RunSetupRefusals.RunsFolderCode, StringComparison.Ordinal) && text.Contains("Windows user folder", StringComparison.Ordinal)
            && text.Contains("cfd-run run", StringComparison.Ordinal), $"refused by name, saying where the folder is set ({exit}): {text}");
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
