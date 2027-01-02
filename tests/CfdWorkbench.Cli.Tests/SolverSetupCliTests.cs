using System.Text.Json;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Cli;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Tests.Shared;

/// <summary>
/// CLI tests for `cfd-workbench solver-setup survey|status|report --json` (W8-SLV-CORE).
/// Verifies schema, zero-PII scrubbing, and usage error handling.
/// </summary>
internal static class SolverSetupCliTests
{
    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunOne("Cli_SolverSetup_SurveyStatusReportJson_ZeroPii", SurveyStatusReportAsync);
        failures += await RunOne("Cli_SolverSetup_RunAndRemove_DriveTheExecutor_PrintEachStepsOutcome", RunAndRemoveAsync);
        failures += await RunOne("Cli_SolverSetup_StatusAndRun_FourRegistrations", StatusAndRunAsync);
        failures += await RunOne("Cli_SolverSetup_Run_LinuxReplacedAfterItsSurvey_NotReady", RunReplacedAfterSurveyAsync);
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
    }

    /// <summary>`status` and `run` on the same record, with what is there now in each of four states.</summary>
    private static async Task StatusAndRunAsync()
    {
        const string Linux = RouteCatalogue.LegacyArm64WslDistroName;
        var real = SolverSetupVerb.ActionsFactory;
        try
        {
            foreach (string what in new[] { "same", "another", "gone", "no id in the record", "unreadable" })
            {
                string root = TestTemp.NewDirectory("solver-setup-cli-");
                var world = new SetupStubWorld();
                world.PreInstall(Linux);
                SolverSetupVerb.ActionsFactory = _ => world;
                async Task<(int Exit, string Text)> Verb(params string[] args)
                {
                    var output = new StringWriter();
                    int exit = await Cli.RunAsync(["solver-setup", .. args], output);
                    return (exit, output.ToString());
                }
                var seeded = await Verb("run", "--root", root);
                if (seeded.Exit != 0) throw new Exception($"{what}: the first run: {seeded.Text}");
                string store = Path.Combine(root, "solver-setup");
                if (what == "another") world.ReplaceByHand(Linux, copy: true);
                if (what == "gone") world.RemoveByHand(Linux);
                if (what == "no id in the record")
                {
                    string file = Directory.GetFiles(store, "*.jsonl").Single();
                    File.WriteAllText(file, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file),
                        "\"registration\":\"[^\"]+\"", "\"registration\":null", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                }
                world.RegistrationThrows = what == "unreadable";
                string? words = what switch { "same" => null, "unreadable" => "Cannot tell", "gone" => "run without --store: cfd-workbench solver-setup run",
                    _ => "run without --store: cfd-workbench solver-setup survey" };
                foreach (bool json in new[] { true, false })
                {
                    var status = await Verb(json ? ["status", "--store", store, "--json"] : ["status", "--store", store]);
                    if (status.Exit != 0 || status.Text.Contains("Solver: Ready", StringComparison.Ordinal) != (words is null) ||
                        (words is not null && !status.Text.Contains(words, StringComparison.Ordinal)))
                        throw new Exception($"{what}, json {json}: {status.Text}");
                }
                if (what == "gone") { Directory.Delete(root, recursive: true); continue; }
                world.RegistrationThrows = false;
                world.RegistrationUnreadable = what == "unreadable";
                int Tests() => world.Calls.Count(c => c.StartsWith("smoke ", StringComparison.Ordinal));
                int before = Tests();
                var run = await Verb("run", "--root", root);
                if ((run.Exit == 0) != (what != "unreadable") || (what == "same" && Tests() != before) ||
                    (what is "another" or "no id in the record" && Tests() != before + 1))
                    throw new Exception($"{what}: run exit {run.Exit}, {Tests() - before} tests: {run.Text}");
                Directory.Delete(root, recursive: true);
            }
        }
        finally { SolverSetupVerb.ActionsFactory = real; }
    }

    /// <summary>`run` looks at the computer first; a Linux replaced after that look is caught by the read at the test step.</summary>
    private static async Task RunReplacedAfterSurveyAsync()
    {
        const string Linux = RouteCatalogue.LegacyArm64WslDistroName;
        var real = SolverSetupVerb.ActionsFactory;
        string root = TestTemp.NewDirectory("solver-setup-cli-");
        try
        {
            var world = new SetupStubWorld();
            world.PreInstall(Linux);
            SolverSetupVerb.ActionsFactory = _ => world;
            var first = new StringWriter();
            if (await Cli.RunAsync(["solver-setup", "run", "--root", root], first) != 0) throw new Exception("the first run: " + first);
            string title = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId).Steps.Single(s => s.Id == "smoke.openfoam").Title;
            var output = new OnLine(title, () => world.ReplaceByHand(Linux, copy: true));
            int exit = await Cli.RunAsync(["solver-setup", "run", "--root", root], output);
            if (!output.Seen) throw new Exception("positive control: the test step was announced: " + output);
            if (exit == 0) throw new Exception("Ready for a Linux that was never tested: " + output);
        }
        finally
        {
            SolverSetupVerb.ActionsFactory = real;
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Acts once, when a line holding <paramref name="text"/> is written.</summary>
    private sealed class OnLine(string text, Action act) : StringWriter
    {
        public bool Seen { get; private set; }

        private void Look(string? value)
        {
            if (Seen || value?.Contains(text, StringComparison.Ordinal) != true) return;
            Seen = true;
            act();
        }

        public override void WriteLine(string? value) { Look(value); base.WriteLine(value); }
        public override Task WriteLineAsync(string? value) { Look(value); return base.WriteLineAsync(value); }
    }

    private static async Task SurveyStatusReportAsync()
    {
        string storeDir = TestTemp.NewDirectory("solver-setup-cli-");
        try
        {
            // 1. solver-setup survey --json (live read-only survey, zero PII).
            var surveyOut = new StringWriter();
            int surveyExit = await Cli.RunAsync(["solver-setup", "survey", "--store", storeDir, "--json"], surveyOut);
            if (surveyExit != 0)
                throw new Exception($"solver-setup survey failed ({surveyExit}): {surveyOut}");
            string surveyJsonText = surveyOut.ToString();
            AssertNoPii(surveyJsonText, "survey");
            using (var doc = JsonDocument.Parse(surveyJsonText))
            {
                var root = doc.RootElement;
                if (root.GetProperty("schemaVersion").GetInt32() != 1) throw new Exception("survey schemaVersion != 1");
                if (string.IsNullOrWhiteSpace(root.GetProperty("os").GetString())) throw new Exception("survey os missing");
                if (root.GetProperty("durationMs").GetInt64() >= 5000) throw new Exception("survey exceeded 5 s budget");
                // An unrelated Windows Update rebootPending flag on the live host must not hijack a fresh store into
                // NeedsRestart (UNRELATED-OS-REBOOT-FLAG-BLOCKS-READY-SUBSYSTEM); NeedsRestart requires an actual
                // wsl.enable -> NeedsRestart step fact with 0 WSL 2 distros.
                _ = root.GetProperty("rebootPending").GetBoolean();
            }

            // 2. solver-setup status --json.
            var statusOut = new StringWriter();
            int statusExit = await Cli.RunAsync(["solver-setup", "status", "--store", storeDir, "--json"], statusOut);
            if (statusExit != 0)
                throw new Exception($"solver-setup status failed ({statusExit}): {statusOut}");
            string statusJsonText = statusOut.ToString();
            AssertNoPii(statusJsonText, "status");
            using (var doc = JsonDocument.Parse(statusJsonText))
            {
                var root = doc.RootElement;
                if (root.GetProperty("readiness").GetString() != "NotSetUp")
                    throw new Exception("expected NotSetUp on fresh store regardless of host rebootPending, got " + root.GetProperty("readiness").GetString());
                if (root.GetProperty("stripLabel").GetString() != "Solver: not set up")
                    throw new Exception("unexpected stripLabel: " + root.GetProperty("stripLabel").GetString());
            }

            // 3. solver-setup report --json.
            var reportOut = new StringWriter();
            int reportExit = await Cli.RunAsync(["solver-setup", "report", "--store", storeDir, "--json"], reportOut);
            if (reportExit != 0)
                throw new Exception($"solver-setup report failed ({reportExit}): {reportOut}");
            string reportJsonText = reportOut.ToString();
            AssertNoPii(reportJsonText, "report");
            using (var doc = JsonDocument.Parse(reportJsonText))
            {
                string text = doc.RootElement.GetProperty("report").GetString() ?? "";
                if (!text.Contains("CFD Workbench Solver Setup Report", StringComparison.Ordinal))
                    throw new Exception("report header missing");
            }

            // 4. Unknown subcommand -> exit 2 with usage.
            var badOut = new StringWriter();
            int badExit = await Cli.RunAsync(["solver-setup", "bogus"], badOut);
            if (badExit != 2)
                throw new Exception($"expected exit 2 on bogus subcommand, got {badExit}: {badOut}");
        }
        finally
        {
            if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true);
        }
    }

    private static void AssertNoPii(string text, string label)
    {
        string user = Environment.UserName;
        if (user.Length >= 4 && text.Contains(user, StringComparison.OrdinalIgnoreCase))
            throw new Exception($"CLI solver-setup {label} leaked username");
        string host = Environment.MachineName;
        if (host.Length >= 4 && !host.Equals("localhost", StringComparison.OrdinalIgnoreCase) &&
            text.Contains(host, StringComparison.OrdinalIgnoreCase))
            throw new Exception($"CLI solver-setup {label} leaked hostname");
    }
    /// <summary>
    /// Ruling 340 (FR-113): <c>solver-setup run</c> drives the window's step executor and prints each step's outcome, here over a stub
    /// computer that can never reach WSL, the network or a real download. A name setup may not make is refused before any action;
    /// the licensed step waits for --accept-terms; <c>remove</c> removes only the distro the run made.
    /// </summary>
    private static async Task RunAndRemoveAsync()
    {
        const string Scratch = SetupExecutorOptions.ScratchPrefix + "cli-stub";
        string root = TestTemp.NewDirectory("solver-setup-run-");
        var before = SolverSetupVerb.ActionsFactory;
        var world = new SetupStubWorld();
        world.AddDistro("Ubuntu-24.04");
        SolverSetupVerb.ActionsFactory = _ => world;
        try
        {
            var usage = new StringWriter();
            await Cli.RunAsync([], usage);
            Require(usage.ToString().Contains("solver-setup run|remove", StringComparison.Ordinal), "the top-level usage lists run and remove: " + usage);
            var help = new StringWriter();
            int helpExit = await Cli.RunAsync(["solver-setup", "--help"], help);
            Require(helpExit == 0 && help.ToString().Contains("Exit codes for run and remove: 0 ready or removed, 3 paused or restart needed, 1 stopped, 130 stopped by Ctrl+C, 2 usage.", StringComparison.Ordinal),
                $"--help lists the exit codes (Ruling 346 D6) ({helpExit}): {help}");

            var refused = new StringWriter();
            int refusedExit = await Cli.RunAsync(["solver-setup", "run", "--root", root, "--distro", "Ubuntu-24.04", "--json"], refused);
            Require(refusedExit != 0 && refused.ToString().Contains("SETUP-DISTRO-NAME", StringComparison.Ordinal), "a name setup may not make is refused: " + refused);
            Require(world.Calls.Count == 0, "refused before any action: " + string.Join(",", world.Calls));

            var paused = new StringWriter();
            int pausedExit = await Cli.RunAsync(["solver-setup", "run", "--root", root, "--distro", Scratch], paused);
            string pausedText = paused.ToString();
            Require(pausedExit == 3 && pausedText.Contains("--accept-terms", StringComparison.Ordinal) && pausedText.Contains("Setup: Paused", StringComparison.Ordinal),
                $"without --accept-terms the licensed step waits ({pausedExit}): {pausedText}");
            Require(!world.Calls.Any(c => c.Contains(string.Join(' ', SetupCommands.AptGetInstall), StringComparison.Ordinal)), "nothing licensed ran");
            foreach (string expected in new[] { "4. ", "5. ", "6. " })
                Require(pausedText.Split('\n').Any(l => l.StartsWith(expected, StringComparison.Ordinal) && l.Contains(" Succeeded ", StringComparison.Ordinal)),
                    $"each step's outcome is printed ({expected.Trim()}): {pausedText}");

            var run = new StringWriter();
            int runExit = await Cli.RunAsync(["solver-setup", "run", "--root", root, "--distro", Scratch, "--accept-terms", "--json"], run);
            Require(runExit == 0, $"the run finishes ({runExit}): {run}");
            using (var doc = JsonDocument.Parse(run.ToString()))
            {
                var json = doc.RootElement;
                Require(json.GetProperty("outcome").GetString() == "Ready", "Ready: " + run);
                var steps = json.GetProperty("steps").EnumerateArray().ToList();
                Require(steps.Count == 9, "every step reports: " + steps.Count);
                foreach (var step in steps)
                    Require(step.GetProperty("durationMs").GetInt64() >= 0 && !string.IsNullOrEmpty(step.GetProperty("message").GetString()),
                        "each step has its time and its line: " + step);
                Require(steps[3].GetProperty("outcome").GetString() == "Skipped" && steps[6].GetProperty("outcome").GetString() == "Succeeded",
                    "the second run resumes: the download skips, the install runs");
            }
            Require(string.Join(",", world.DistroNames()) == "Ubuntu-24.04," + Scratch, "the run made only its own distro");

            var remove = new StringWriter();
            int removeExit = await Cli.RunAsync(["solver-setup", "remove", "--root", root, "--distro", Scratch, "--json"], remove);
            Require(removeExit == 0 && remove.ToString().Contains("\"Removed\"", StringComparison.Ordinal), $"remove ({removeExit}): {remove}");
            var plain = new StringWriter();
            await Cli.RunAsync(["solver-setup", "remove", "--root", root, "--distro", Scratch], plain);
            Require(plain.ToString().Contains(SetupRunCopy.RemoveNotice(Scratch, new SetupExecutorOptions(Path.GetFullPath(root), Scratch).ImportFolder), StringComparison.Ordinal),
                "remove names the Linux and its folder first: " + plain);
            Require(string.Join(",", world.Unregistered) == Scratch && string.Join(",", world.DistroNames()) == "Ubuntu-24.04",
                "remove took only the distro the run made");
        }
        finally
        {
            SolverSetupVerb.ActionsFactory = before;
            try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new Exception(what);
    }
}
