using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Tests.Shared;

/// <summary>
/// T2b (Ruling 333 change 2): <c>studio cmd --exec "/solve confirm ..."</c> runs the plan Studio builds through
/// <see cref="StudioPlanRunner"/> and writes each converged run's flow bundle through <see cref="StudioFlowStore"/>. Every check solves on a
/// stub substrate in a temporary runs root: nothing here starts a solver or touches the product runs root.
/// </summary>
internal static class StudioSolveCliTests
{
    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunOne("StudioSolveCli_ConfirmRunsStubbedPlan_PrintsProgress_WritesBundleThroughT1", CheckConfirmAsync);
        failures += await RunOne("StudioSolveCli_BatchPrepareThenConfirm_RunsWhatWasSetUp_ThreePointsWriteThreeBundles", CheckBatchAndMultiPointAsync);
        failures += await RunOne("StudioSolveCli_SpeedPolicy_PlainExperimentNoteAndRefusalsByName", CheckSpeedPolicyAsync);
        failures += await RunOne("StudioSolveCli_ProductRunsRoot_RetentionNotePrinted_NamedRunsFolderNeverTrimmed", CheckRetentionAsync);
        failures += await RunOne("StudioSolveCli_Water_FreshAtTwentyReachesTheRunRecord_OutOfRangeRefusedByName", CheckWaterAsync);
        failures += await RunOne("StudioSolveCli_DefaultedWaterAndDepth_SaidInTheOutput_NothingSaidWhenStated", CheckDefaultsSaidAsync);
        failures += await StatusCardAsync();
        failures += await WallFailedJsonAsync();
        failures += await RunOne("CfdRunCli_Water_ChangesTheCaseHash_OutOfRangeRefusedByName", CheckCfdRunWaterAsync);
        failures += await RunOne("StudioSolveCli_OneRunner_NoSecondPipelineNoSecondBundleWriter", CheckOneRunner);
        failures += await RunOne("StudioSolveCli_Fr129_EveryPrintedLine_PassesTheLab01ClaimLint", CheckLab01LintAsync);
        failures += await RunOne("StudioSolveCli_Fr172_WaterFlagsReadByTheSharedParser_EchoedWithUnits_InvalidRefused", CheckWaterFlagsSharedAsync);
        failures += await RunOne("StudioSolveCli_Fr226_ARepeatedPoint_ReturnsTheStoredResult_StartsNothing", CheckRepeatedPointAsync);
        failures += await RunOne("StudioSolveCli_SquaredTip_RefusedByName_SolvedOnlyWithTheFlag_AndSaysSo", CheckSquaredTipAsync);
        failures += await RunOne("StudioSolveCli_Fr171_SamplingPhaseAndSampleFailure_SaidInCleanCopy", CheckSamplingCopy);
        failures += await RunOne("StudioSolveCli_Fr171_HeldSampler_ProgressBeforeRelease_FailureKeepsForces", CheckHeldSamplerAsync);
        return failures;
    }

    /// <summary>FR-172: the console reads the water flags through the window's parser (one reading), echoes them with units and what the
    /// depth is for, and refuses an invalid value by name.</summary>
    private static async Task CheckWaterFlagsSharedAsync()
    {
        const string command = "/solve --points 15kn@3deg --water fresh --water-temp 18 --depth 45cm";
        var shared = (CfdWorkbench.Core.Studio.StudioSlashCommand.Solve)CfdWorkbench.Core.Studio.StudioSlashCommandParser.Parse(command).Command!;
        var parsed = StudioSolveConsole.Parse(command, out var options);
        Require(parsed.IsValid && options == new ConsoleSolveOptions(true, 18, 0.45) && shared.Fresh == true && shared.WaterTempC == 18 && shared.DepthMeters == 0.45,
            $"one reading for both clients: {options} / {shared.Fresh} {shared.WaterTempC} {shared.DepthMeters}");
        Require(StudioSolvePlan.WaterAnswer(true, 18, 0.45) == "fresh water at 18 C, 0.45 m deep", "the setup answer: " + StudioSolvePlan.WaterAnswer(true, 18, 0.45));

        (_, _) = await StubAsync();
        var (exit, text) = await CommandAsync(command);
        Require(exit == 0 && text.Contains("From the command: fresh water at 18 °C; depth 0.45 m, used for the cavitation check", StringComparison.Ordinal),
            $"the ready line echoes the water and depth with units ({exit}): {text}");
        string project = Path.Combine(TestTemp.NewDirectory("studio-solve-water-"), "staged.cfdw.json");
        (exit, text) = await CommandAsync("/solve --points 15kn@3deg --water fresh\n/solve confirm --water-temp 18 --depth 45cm", "--out", project);
        Require(exit == 0 && text.Contains("From the command: water temperature 18 °C; depth 0.45 m", StringComparison.Ordinal) &&
            !text.Contains("Assumed because it was not stated: salt water", StringComparison.Ordinal), "confirmation states only the supplied flags: " + text);
        using (var saved = await Cli.OpenAsync(project, CancellationToken.None))
        {
            var run = saved.ReadCfdLedger().Runs.Single().Run;
            Require(run.Water == WaterTable.At(18, 0) && run.Op.HRef == 0.45, "the staged point keeps fresh water at the confirmed temperature and depth");
        }
        foreach (var (bad, reason) in new[] { ("--water brackish", "--water must be salt or fresh."), ("--water-temp NaN", "--water-temp takes a temperature"),
                     ("--depth 0cm", "--depth takes a depth below the surface"), ("--depth", "Missing value after '--depth'.") })
        {
            var refused = StudioSolveConsole.Parse("/solve --points 15kn@3deg " + bad, out _);
            Require(!refused.IsValid && refused.ErrorMessage!.Contains(reason, StringComparison.Ordinal), $"{bad} is refused by name: {refused.ErrorMessage}");
        }
    }

    /// <summary>FR-171: the sampling phase line and the sample-failure line pass the claim lint and carry no internal id.</summary>
    private static Task CheckSamplingCopy()
    {
        var phase = new CfdRunProgress("run", "key", CfdRunState.Completed, null, 500, SamplingElapsed: TimeSpan.FromSeconds(65)).SamplingText!;
        Require(phase == "Solve complete · sampling velocity · 1 min 05 s", "the phase says how long the sample has taken: " + phase);
        string failed = StudioSolveConsole.SampleFailedLine("The velocity sampling exited with code 1.");
        foreach (string line in new[] { phase, failed })
        {
            var lint = CfdWorkbench.Core.Assistant.Lab01CopyLint.CheckText(line);
            Require(lint.Passed && !System.Text.RegularExpressions.Regex.IsMatch(line, @"\b[A-Z]{2,}-\d"),
                $"clean copy ({string.Join(", ", lint.Violations.Select(v => v.Rule))}): {line}");
        }
        Require(failed.Contains("Forces kept", StringComparison.Ordinal) && failed.Contains("solve this point again", StringComparison.Ordinal), "the repair is said: " + failed);
        return Task.CompletedTask;
    }

    /// <summary>FR-226: the same point of the same foil again gives the stored run and its flow, and says so; without the flow, or at another angle, it is solved.</summary>
    private static async Task CheckRepeatedPointAsync()
    {
        using var session = await Cli.OpenAsync("example", CancellationToken.None);
        double halfSpan = Placement.TipOf(session.Snapshot().Source).HalfSpanMeters;
        string runs = TestTemp.NewDirectory("studio-solve-repeat-");
        async Task<(FakeCfdRunSubstrate Solver, StudioSolveStep Step, string Text)> Solve(string name, string point)
        {
            var solver = new FakeCfdRunSubstrate(Path.Combine(runs, name), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { RunsRoot = runs, OnSolveOutputs = dir => WriteFlow(dir, halfSpan) };
            StudioSolveConsole.SubstrateFactory = new StubFactory(solver, null);
            var parsed = StudioSolveConsole.Parse("/solve confirm --depth 45cm --points " + point, out var options);
            using var output = new StringWriter();
            var step = await new StudioSolveConsole().RunAsync(session, (CfdWorkbench.Core.Studio.StudioSlashCommand.Solve)parsed.Command!, options, output, print: true, CancellationToken.None);
            return (solver, step, output.ToString());
        }
        var first = await Solve("one", "15kn@3deg");
        var stored = session.ReadCfdLedger().Runs.Single().Run;
        Require(first.Solver.SolveStepExecuted && first.Step.AllConverged, "the first time it is solved: " + first.Text);
        var again = await Solve("two", "15kn@3deg");
        Require(again.Step.AllConverged && !again.Solver.MeshStepExecuted && again.Solver.LastCaseDirectory is null, "nothing is staged or started: " + again.Text);
        Require(session.ReadCfdLedger().Runs.Count == 1 && again.Text.Contains("Stored result of the run of ", StringComparison.Ordinal) && again.Text.Contains("nothing was solved.", StringComparison.Ordinal)
            && JsonSerializer.Serialize(again.Step.Report).Contains(stored.RunId, StringComparison.Ordinal), "the stored run, and where it is from: " + again.Text);
        foreach (string line in again.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries)) Require(CfdWorkbench.Core.Assistant.Lab01CopyLint.CheckText(line).Passed, "LAB-01 failed on: " + line);
        Require((await Solve("three", "15kn@4deg")).Solver.SolveStepExecuted, "another angle is solved");
        Directory.Delete(Path.Combine(runs, "one", "runs", stored.RunKey, StudioFlowStore.FolderName), recursive: true);
        Require((await Solve("four", "15kn@3deg")).Solver.SolveStepExecuted, "a stored run whose flow is gone is solved again");
    }

    /// <summary>FR-200, Ruling 436: LowSweepHighCamber's tip would be meshed 4.6 mm off. The console refuses it by name, and solves it with --squared-tip and that distance under that name.</summary>
    private static async Task CheckSquaredTipAsync()
    {
        using var session = await Cli.OpenAsync(SquaredTipPath(), CancellationToken.None);
        double halfSpan = Placement.TipOf(session.Snapshot().Source).HalfSpanMeters;
        async Task<(FakeCfdRunSubstrate Solver, string Text)> Solve(string flag)
        {
            var solver = new FakeCfdRunSubstrate(TestTemp.NewDirectory("studio-solve-squared-"), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) };
            StudioSolveConsole.SubstrateFactory = new StubFactory(solver, null);
            var parsed = StudioSolveConsole.Parse("/solve confirm --points 15kn@3deg --depth 45cm" + flag, out var options);
            using var output = new StringWriter();
            var step = await new StudioSolveConsole().RunAsync(session, (CfdWorkbench.Core.Studio.StudioSlashCommand.Solve)parsed.Command!, options, output, print: true, CancellationToken.None);
            return (solver, output + step.Outcome.ReceiptLine);
        }
        var refused = await Solve("");
        var run = session.ReadCfdLedger().Runs.Single().Run;
        Require(!refused.Solver.MeshStepExecuted && run.Events[^1].Code == WingShapeRule.RefusalCode && refused.Text.Contains("would square off this tip, 4.6 mm from the design", StringComparison.Ordinal), "refused by name, nothing staged: " + refused.Text);
        var solved = await Solve(" --squared-tip 4.6mm");
        run = session.ReadCfdLedger().Runs[^1].Run;
        Require(solved.Solver.SolveStepExecuted && run.CurrentState == CfdRunState.Completed && WingShapeRule.Accepted(run), "solved when asked for: " + solved.Text);
        Require(!solved.Text.Contains("Converged: ", StringComparison.Ordinal), "no line says that the design converged: " + solved.Text);
        var other = await Solve(" --squared-tip 2.1mm");
        Require(!other.Solver.MeshStepExecuted && other.Text.Contains("you agreed to a squared tip 2.1 mm from your design, and this mesh is 4.6 mm from it", StringComparison.Ordinal), "another distance is refused: " + other.Text);
        foreach (string bad in new[] { "/solve status --squared-tip 4.6mm", "/solve confirm --squared-tip", "/solve confirm --squared-tip yes", "/solve confirm --squared-tip -1mm" })
            Require(!StudioSolveConsole.Parse(bad, out _).IsValid, "refused: " + bad);
    }

    private static string SquaredTipPath([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", "fixtures", "mesh-wings", "LowSweepHighCamber.foil"));

    private static async Task CheckHeldSamplerAsync()
    {
        using var session = await Cli.OpenAsync("example", CancellationToken.None);
        double halfSpan = Placement.TipOf(session.Snapshot().Source).HalfSpanMeters;
        using var output = new StringWriter();
        var entered = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<SubstrateProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var solver = new FakeCfdRunSubstrate(TestTemp.NewDirectory("studio-solve-sample-"), cancelDuringSolve: false, writeValidOutputsOnSolve: true)
        {
            OnSolveOutputs = dir => WriteFlow(dir, halfSpan),
            SampleFlowAsync = (_, ct) =>
            {
                entered.SetResult(output.ToString());
                return release.Task.WaitAsync(ct);
            }
        };
        StudioSolveConsole.SubstrateFactory = new StubFactory(solver, null);
        var parsed = StudioSolveConsole.Parse("/solve confirm --points 15kn@3deg --depth 45cm", out var options);
        var running = new StudioSolveConsole().RunAsync(session, (CfdWorkbench.Core.Studio.StudioSlashCommand.Solve)parsed.Command!,
            options, output, print: true, CancellationToken.None);
        try
        {
            await Task.WhenAny(entered.Task, running).WaitAsync(TimeSpan.FromSeconds(30));
            Require(entered.Task.IsCompleted && !running.IsCompleted, "the console waits for the velocity sample");
            string live = await entered.Task;
            Require(live.Contains("Solve complete · sampling velocity · 0 min 00 s", StringComparison.Ordinal) &&
                !live.Contains("Solve ended:", StringComparison.Ordinal) && !live.Contains("Flow bundle:", StringComparison.Ordinal), "in progress: " + live);
        }
        finally { release.SetResult(new(1, "", "", false, false, 10)); }
        var result = await running;
        string text = output.ToString();
        var run = session.ReadCfdLedger().Runs.Single().Run;
        Require(result.AllConverged && run.CurrentState == CfdRunState.Completed && run.ResidualSummary?.ClWindowMean is > 0.411 and < 0.413,
            "the converged force result survives the failed sample: " + text);
        Require(text.Split("Forces kept", StringSplitOptions.None).Length == 2 && text.Contains("The velocity sampling exited with code 1.", StringComparison.Ordinal) &&
            text.Contains("solve this point again", StringComparison.Ordinal) && !text.Contains("Flow not read:", StringComparison.Ordinal), "one repair: " + text);
        foreach (string line in (text + result.Outcome.ReceiptLine).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            Require(CfdWorkbench.Core.Assistant.Lab01CopyLint.CheckText(line).Passed, "LAB-01 failed on: " + line);
    }

    internal static Task<int> StatusCardAsync() => RunOne("CfdRunCli_Status_GivesTheClassAndTheCardOfTheWindow", CheckCfdRunStatusCardAsync);

    internal static Task<int> WallFailedJsonAsync() => RunOne("StudioSolveCli_WallFailedAfterSolve_JsonReportNamesYPlusAndFailedGate", CheckWallFailedJsonAsync);

    /// <summary>A y+ check that fails after the solve: the JSON report names the failed gate and says what the card says.</summary>
    private static async Task CheckWallFailedJsonAsync()
    {
        string root = TestTemp.NewDirectory("studio-solve-wall-");
        using var session = await Cli.OpenAsync("example", CancellationToken.None);
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { RunsRoot = root, WallYPlusMax = 6 };
        StudioSolveConsole.SubstrateFactory = new StubFactory(solver, null);
        var parsed = StudioSolveConsole.Parse("/solve confirm --points 15kn@3deg --depth 45cm", out var options);
        using var output = new StringWriter();
        var step = await new StudioSolveConsole().RunAsync(session, (CfdWorkbench.Core.Studio.StudioSlashCommand.Solve)parsed.Command!, options, output, print: false, CancellationToken.None);
        var run = session.ReadCfdLedger().Runs.Single().Run;
        string cardText = CfdRunClass.Of(run, null).Card!.WhatHappened;
        Require(!step.AllConverged && run.CurrentState == CfdRunState.Completed && run.MeshGate is { Passed: false }, "setup: post-solve y+ failure");
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(step.Report));
        var row = doc.RootElement[0];
        Require(row.TryGetProperty("meshGatePassed", out var passed) && passed.ValueKind == JsonValueKind.False, "JSON report records meshGatePassed=false: " + row);
        Require(row.GetProperty("reason").GetString() == cardText && cardText.Contains("y+", StringComparison.Ordinal), "JSON report reason matches the card and names y+: " + row);
        Require(row.GetProperty("notes").EnumerateArray().Any(n => n.GetString() == MeshCardCopy.WallFailedAfter), "JSON report notes include wall failure: " + row);
        Require(row.GetProperty("card").EnumerateArray().Any(p => p.GetProperty("title").GetString() == MeshCardCopy.Happened && p.GetProperty("text").GetString() == cardText), "JSON report carries the card: " + row);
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
        finally { StudioSolveConsole.SubstrateFactory = null; }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>A stub solver in a folder of the check's own, whose converged run leaves the solver's surface fields a flow can be read from.</summary>
    private static async Task<(StubFactory Factory, string Root)> StubAsync(string? retentionNote = null)
    {
        string root = TestTemp.NewDirectory("studio-solve-cli-");
        using var open = await Cli.OpenAsync("example", CancellationToken.None);
        double halfSpan = Placement.TipOf(open.Snapshot().Source).HalfSpanMeters;
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) };
        var factory = new StubFactory(solver, retentionNote);
        StudioSolveConsole.SubstrateFactory = factory;
        return (factory, root);
    }

    private static async Task<(int Exit, string Text)> CommandAsync(string exec, params string[] more)
    {
        var output = new StringWriter();
        int exit = await Cli.RunAsync(["studio", "cmd", "example", "--exec", exec, .. more], output);
        return (exit, output.ToString());
    }

    private static string[] Bundles(string root) => Directory.GetFiles(root, "*" + FlowArtifactExtractor.BundleExtension, SearchOption.AllDirectories);

    private static async Task CheckConfirmAsync()
    {
        var (factory, root) = await StubAsync();
        var (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm");
        Require(exit == 0, $"the solve exits 0 ({exit}): {text}");
        Require(!text.Contains("queued", StringComparison.OrdinalIgnoreCase), "the console no longer says the run is queued: " + text);
        Require(factory.CreateCalls == 1, $"one substrate was made ({factory.CreateCalls})");
        Require(text.Contains("Point 1 of 1: 15 kn at 3.0 deg", StringComparison.Ordinal), "the point is named: " + text);
        Require(text.Contains("Solve ended: 1 of 1 point passed the convergence check; each point's line says what was checked.", StringComparison.Ordinal), "the plan's end is said: " + text);
        var files = Bundles(root);
        Require(files.Length == 1, $"one flow bundle was written ({files.Length})");
        Require(Path.GetFileName(Path.GetDirectoryName(files[0])) == StudioFlowStore.FolderName && text.Contains(files[0], StringComparison.Ordinal),
            "the bundle is in the run's flow folder, and its path is printed: " + text);
        var flow = FlowArtifactExtractor.ReadBundle(files[0]);
        Require(Math.Abs(flow.Provenance.SpeedMps - 15 * CfdWorkbench.Core.DisciplinePresets.KnotsToMps) < 1e-9 && flow.Provenance.AlphaDeg == 3, "the bundle is of the stated point");
        Require(text.Contains("Converged", StringComparison.Ordinal) || text.Contains("Did not pass the convergence check", StringComparison.Ordinal), "the outcome is printed: " + text);
    }

    private static async Task CheckBatchAndMultiPointAsync()
    {
        var (_, root) = await StubAsync();
        var (exit, text) = await CommandAsync("/solve --points 15kn@3deg,18kn@4deg,20kn@2deg --depth 45cm\n/solve confirm");
        Require(exit == 0, $"the batch exits 0 ({exit}): {text}");
        Require(text.Contains("Simulation setup ready: 3 points.", StringComparison.Ordinal), "the prepare step says what is set up: " + text);
        foreach (string label in new[] { "Point 1 of 3: 15 kn at 3.0 deg", "Point 2 of 3: 18 kn at 4.0 deg", "Point 3 of 3: 20 kn at 2.0 deg" })
            Require(text.Contains(label, StringComparison.Ordinal), "missing " + label + ": " + text);
        Require(Bundles(root).Length == 3, $"three flow bundles were written ({Bundles(root).Length})");

        // Alone, a confirm has no points to run: it asks for them and starts nothing.
        var (factory2, root2) = await StubAsync();
        var (exit2, text2) = await CommandAsync("/solve confirm");
        Require(exit2 == 2 && text2.Contains("STU-SIMREQ-INCOMPLETE", StringComparison.Ordinal) && factory2.CreateCalls == 0 && Bundles(root2).Length == 0,
            $"a confirm with no setup asks and runs nothing ({exit2}): {text2}");
    }

    /// <summary>FR-129 / FR-055: the console's own words (the plan's end, the point lines, a point that did not converge) pass the same LAB-01 claim lint as every other surface.</summary>
    private static async Task CheckLab01LintAsync()
    {
        var (_, _) = await StubAsync();
        var (exit, converged) = await CommandAsync("/solve --points 15kn@3deg,18kn@4deg --depth 45cm\n/solve confirm");
        Require(exit == 0 && converged.Contains("Solve ended:", StringComparison.Ordinal), $"the plan's end is said ({exit}): {converged}");

        string root = TestTemp.NewDirectory("studio-solve-cli-lint-");
        StudioSolveConsole.SubstrateFactory = new StubFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: false), null);
        var (_, failed) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm");
        Require(failed.Contains("Solve ended:", StringComparison.Ordinal), "a point that did not finish still ends the plan with a line: " + failed);

        foreach (string text in new[] { converged, failed })
            foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var lint = CfdWorkbench.Core.Assistant.Lab01CopyLint.CheckText(line);
                Require(lint.Passed, $"LAB-01 failed ({string.Join(", ", lint.Violations.Select(v => v.Rule))}) on: {line}");
            }
    }

    private static async Task CheckSpeedPolicyAsync()
    {
        var (factory, root) = await StubAsync();
        // Above 25 knots: refused by name, with the flag named, and nothing started.
        var (exit, text) = await CommandAsync("/solve confirm --points 28kn@3deg");
        Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains(StudioSolvePlan.ExperimentCommand, StringComparison.Ordinal),
            $"28 kn without the flag is refused by name ({exit}): {text}");
        // Beyond the range either way: refused by name even with the flag.
        foreach (string speed in new[] { "5kn", "31kn" })
        {
            (exit, text) = await CommandAsync($"/solve confirm --experiment --points {speed}@3deg");
            Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal), $"{speed} is refused by name ({exit}): {text}");
        }
        Require(factory.CreateCalls == 0 && Bundles(root).Length == 0, "a refused speed starts no solver");

        // With the flag: the call-out is printed before the first point starts.
        (exit, text) = await CommandAsync("/solve confirm --experiment --points 28kn@3deg --depth 45cm");
        int callOut = text.IndexOf("Experiment: above 25 knots", StringComparison.Ordinal), firstPoint = text.IndexOf("Point 1 of 1", StringComparison.Ordinal);
        Require(exit == 0 && callOut >= 0 && callOut < firstPoint, $"the experiment call-out comes before the run ({exit}): {text}");
        Require(Bundles(root).Length == 1, "the experiment ran and wrote its bundle");

        // Below 8 knots: it runs, with the note that accuracy there is not a product target.
        (exit, text) = await CommandAsync("/solve confirm --points 7kn@3deg --depth 45cm");
        Require(exit == 0 && text.Contains("Accuracy below 8 knots is not a product target", StringComparison.Ordinal), $"7 kn runs with the note ({exit}): {text}");
        // 25 knots and 15 knots: plain, with no call-out.
        (exit, text) = await CommandAsync("/solve confirm --points 25kn@3deg --depth 45cm");
        Require(exit == 0 && !text.Contains("Experiment:", StringComparison.Ordinal), $"25 kn is plain ({exit}): {text}");
    }

    private static async Task CheckRetentionAsync()
    {
        var (_, _) = await StubAsync(retentionNote: "Freed 4.0 GB of disk space by removing the meshes and fields of 2 earlier runs.");
        var (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm");
        int note = text.IndexOf("Freed 4.0 GB", StringComparison.Ordinal);
        Require(exit == 0 && note >= 0 && note < text.IndexOf("Point 1 of 1", StringComparison.Ordinal), $"the factory's retention note is printed before the run ({exit}): {text}");

        // With no factory given, /solve makes the product's own: it stages under the product runs root, whose creation applies the retention rule.
        string source = File.ReadAllText(Path.Combine(SourceRoot(), "CfdWorkbench.Cli", "StudioSolveConsole.cs"));
        Require(source.Contains("new LocalCfdRunSubstrateFactory()", StringComparison.Ordinal), "the console default is the product's substrate factory with its own runs root");

        // `cfd-run run --runs <folder>` leaves the folder to the user, and its help says so.
        var help = new StringWriter();
        await Cli.RunAsync(["cfd-run", "bogus"], help);
        Require(help.ToString().Contains("no run is trimmed there", StringComparison.Ordinal), "the cfd-run help says a named runs folder is never trimmed");
        string verb = File.ReadAllText(Path.Combine(SourceRoot(), "CfdWorkbench.Cli", "CfdRunVerb.cs"));
        Require(!verb.Contains("CfdRunRetention", StringComparison.Ordinal) && !verb.Contains("LocalCfdRunSubstrateFactory", StringComparison.Ordinal),
            "cfd-run run never applies retention: its folder is the user's");
    }

    private static async Task CheckWaterAsync()
    {
        var (_, _) = await StubAsync();
        string project = Path.Combine(TestTemp.NewDirectory("studio-solve-water-"), "water.cfdw.json");
        var (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm --water fresh --water-temp 20", "--out", project);
        Require(exit == 0, $"a fresh water solve exits 0 ({exit}): {text}");
        using (var saved = await Cli.OpenAsync(project, CancellationToken.None))
        {
            var run = saved.ReadCfdLedger().Runs.Single().Run;
            Require(run.Water == WaterTable.At(20, 0), $"the run record holds fresh water at 20 C ({run.Water.TemperatureC} C, {run.Water.SalinityGPerKg} g/kg)");
            Require(run.Water != WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg), "it is not the old 15 C salt water");
        }

        // Without the flags it is the salt water at 15 C the run command has always used.
        (_, _) = await StubAsync();
        string plain = Path.Combine(TestTemp.NewDirectory("studio-solve-water-"), "plain.cfdw.json");
        (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm", "--out", plain);
        using (var saved = await Cli.OpenAsync(plain, CancellationToken.None))
            Require(exit == 0 && saved.ReadCfdLedger().Runs.Single().Run.Water == WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg), "the default water is salt at 15 C");

        var (factory, root) = await StubAsync();
        (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm --water-temp 60");
        Require(exit == 2 && text.Contains("STU-SIMREQ-BOUNDS", StringComparison.Ordinal) && factory.CreateCalls == 0 && Bundles(root).Length == 0,
            $"60 C is refused by name before anything runs ({exit}): {text}");
        (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --water brackish");
        Require(exit == 2 && text.Contains("--water must be salt or fresh", StringComparison.Ordinal), $"an unknown water is refused ({exit}): {text}");
        foreach (string bad in new[] { "--depth deep", "--depth 0cm", "--water-temp warm", "--water-temp" })
        {
            (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg " + bad);
            Require(exit == 2 && factory.CreateCalls == 0, $"'{bad}' is refused and starts nothing ({exit}): {text}");
        }

        // FR-172: Studio's own parser reads these flags for the window and the console alike, so neither ignores them silently.
        foreach (string flag in new[] { "--water fresh", "--water-temp 20", "--depth 45cm" })
            Require(CfdWorkbench.Core.Studio.StudioSlashCommandParser.Parse("/solve " + flag).Command is CfdWorkbench.Core.Studio.StudioSlashCommand.Solve solve && solve.HasStatedWater(),
                $"Studio's parser takes {flag}");
    }

    private static async Task CheckDefaultsSaidAsync()
    {
        var (_, _) = await StubAsync();
        var (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg");
        int said = text.IndexOf("Assumed because it was not stated: salt water at 15 C; depth unknown.", StringComparison.Ordinal);
        Require(exit == 0 && said >= 0 && said < text.IndexOf("Point 1 of 1", StringComparison.Ordinal), $"both defaults are said before the run ({exit}): {text}");
        (exit, text) = await CommandAsync("/solve --points 15kn@3deg");
        Require(text.Contains("Assumed because it was not stated: salt water at 15 C; depth unknown.", StringComparison.Ordinal), "the prepare step says it too: " + text);
        (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm --water-temp 20");
        Require(exit == 0 && text.Contains("Assumed because it was not stated: salt water.", StringComparison.Ordinal) && !text.Contains("depth unknown", StringComparison.Ordinal),
            $"only the water kind was assumed ({exit}): {text}");
        (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm --water fresh --water-temp 20");
        Require(exit == 0 && !text.Contains("Assumed", StringComparison.Ordinal), $"nothing is said when everything is stated ({exit}): {text}");
        (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --water-temp 20 --depth 45cm", "--json");
        Require(text.Contains("\"assumed\"", StringComparison.Ordinal), "the JSON result carries what was assumed: " + text);
    }

    /// <summary>The window draws <see cref="CfdRunClass.Of"/> of the run; the command line prints the same class, sentences and card, part for part.</summary>
    private static async Task CheckCfdRunStatusCardAsync()
    {
        string work = TestTemp.NewDirectory("cfd-run-card-");
        using var session = new AuthoringSession();
        byte[] drawn = FoilSource.NewDefault();   // made 7 % thick, a class without a mesher
        session.Open(FoilSource.PatchControlValues(drawn, [.. FoilSource.MasterCurveControls(drawn).Where(c => c.Channel == "thickness").Select(c => (c.Channel, c.VertexId, 0.07))]), Guid.NewGuid().ToString("D"), true);
        var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg));
        foreach (var metrics in new[] { CfdRunFakes.GoodMeshMetrics(), CfdRunFakes.GoodMeshMetrics() with { MaxNonOrthogonalityDeg = 71.2 } })
            await new CfdCasePipelineService(session, new FakeCfdRunSubstrate(Path.Combine(work, Guid.NewGuid().ToString("N")), false, true, metrics)).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512);
        string file = Path.Combine(work, "card.cfdw");
        await File.WriteAllBytesAsync(file, session.SaveImage());
        var output = new StringWriter();
        Require(await Cli.RunAsync(["cfd-run", "status", file], output) == 0, "cfd-run status: " + output);
        var printed = JsonDocument.Parse(output.ToString()).RootElement.GetProperty("runs").EnumerateArray().ToDictionary(r => r.GetProperty("runId").GetString()!, StringComparer.Ordinal);
        int cards = 0;
        foreach (var stored in session.ReadCfdLedger().Runs)
        {
            var (shown, row) = (CfdRunClass.Of(stored.Run, null), printed[stored.Run.RunId]);
            string[] card = shown.Card is null ? [] : [.. shown.Card.Parts.Select(p => p.Title + ": " + p.Text)];
            string[] text = row.GetProperty("card") is { ValueKind: JsonValueKind.Array } parts ? [.. parts.EnumerateArray().Select(p => p.GetProperty("title").GetString() + ": " + p.GetProperty("text").GetString())] : [];
            Require(shown.ClassLine is not null && row.GetProperty("foilClass").GetString() == shown.ClassLine, "the class: " + row.GetProperty("foilClass"));
            Require(row.GetProperty("notes").EnumerateArray().Select(n => n.GetString()).SequenceEqual(shown.Notes), "the sentences: " + row.GetProperty("notes"));
            Require(text.SequenceEqual(card), "the card: " + string.Join(" | ", text));
            cards += card.Length > 0 ? 1 : 0;
        }
        Require(cards >= 1, "the case: one of the two runs has a card");
    }

    private static async Task CheckCfdRunWaterAsync()
    {
        string keys(string text) => JsonDocument.Parse(text).RootElement.GetProperty("runKey").GetString()!;
        string work = TestTemp.NewDirectory("cfd-run-water-");
        async Task<(int, string)> Emit(string name, params string[] water)
        {
            var output = new StringWriter();
            int exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "openfoam", "--out", Path.Combine(work, name), "--json", .. water], output);
            return (exit, output.ToString());
        }
        var (e0, plain) = await Emit("plain");
        var (e1, fresh) = await Emit("fresh", "--water", "fresh", "--water-temp", "20");
        var (e2, salt15) = await Emit("salt15", "--water", "salt", "--water-temp", "15");
        Require(e0 == 0 && e1 == 0 && e2 == 0, $"the emits succeed ({e0}, {e1}, {e2}): {plain}{fresh}{salt15}");
        Require(keys(plain) == keys(salt15) && keys(plain) != keys(fresh), "fresh water at 20 C is another case; salt at 15 C is the default case");
        var (e3, tooWarm) = await Emit("warm", "--water-temp", "60");
        Require(e3 == 2 && tooWarm.Contains("ANA-INPUT-WATER", StringComparison.Ordinal), $"60 C is refused by name ({e3}): {tooWarm}");
        string verb = File.ReadAllText(Path.Combine(SourceRoot(), "CfdWorkbench.Cli", "CfdRunVerb.cs"));
        Require(verb.Contains("--water salt|fresh", StringComparison.Ordinal) && verb.Contains("[--water-temp <C>]", StringComparison.Ordinal), "cfd-run run documents the water options");
    }

    /// <summary>One runner, one writer: <c>/solve</c> on the command line calls <see cref="StudioPlanRunner"/> and builds no pipeline of its own, and only the
    /// runner writes a flow bundle.</summary>
    private static Task CheckOneRunner()
    {
        string src = SourceRoot();
        string console = File.ReadAllText(Path.Combine(src, "CfdWorkbench.Cli", "StudioSolveConsole.cs"));
        Require(console.Contains("StudioPlanRunner.RunAsync(", StringComparison.Ordinal), "the console calls the plan runner");
        Require(!console.Contains("CfdCasePipelineService(", StringComparison.Ordinal) && !console.Contains("SolvePointAsync", StringComparison.Ordinal) &&
            !console.Contains("ExtractAndWrite", StringComparison.Ordinal) && !console.Contains("WriteBundle", StringComparison.Ordinal),
            "the console builds no pipeline, solves no point itself and writes no bundle");
        Require(!File.ReadAllText(Path.Combine(src, "CfdWorkbench.Cli", "StudioVerb.cs")).Contains("CfdCasePipelineService", StringComparison.Ordinal), "StudioVerb has no pipeline of its own");

        // Across the product: one call site of the runner's loop per surface (Studio's window and this one), and one writer of a flow bundle.
        string[] code = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)).ToArray();
        string[] Calling(string text) => code.Where(f => File.ReadAllText(f).Contains(text, StringComparison.Ordinal)).Select(Path.GetFileName).Order().ToArray()!;
        var runners = Calling("StudioPlanRunner.RunAsync(");
        Require(runners.SequenceEqual(["StudioSolveConsole.cs", "StudioWorkspaceView.axaml.cs"]), "the plan runner is called from Studio and the command line only: " + string.Join(", ", runners));
        var writers = Calling("StudioFlowStore.ExtractAndWrite(");
        Require(writers.SequenceEqual(["StudioPlanRunner.cs"]), "only the runner writes a flow bundle: " + string.Join(", ", writers));
        var bundleWriters = Calling("FlowArtifactExtractor.WriteBundle(");
        Require(bundleWriters.SequenceEqual(["StudioPlanRunner.cs"]), "no second bundle writer: " + string.Join(", ", bundleWriters));
        return Task.CompletedTask;
    }

    /// <summary>The repo's <c>src</c> folder: the harness runs from the repo root (AGENTS.md); a test of the source says so when it cannot find it.</summary>
    private static string SourceRoot()
    {
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "src");
        return Directory.Exists(dir) ? dir : throw new InvalidOperationException("run the harness from the repo root: " + dir);
    }

    /// <summary>The solver's surface fields on a flat elliptic-section wing of the open foil's span: enough to read a flow from.</summary>
    internal static void WriteFlow(string caseDirectory, double halfSpan)
    {
        const double q = 0.5 * 7.717 * 7.717, chord = 0.12;
        var p = new StringBuilder("# p POINT_DATA\n# x y z p\n");
        var shear = new StringBuilder("# wallShearStress POINT_DATA\n# x y z wallShearStress_x wallShearStress_y wallShearStress_z\n");
        for (int s = 0; s <= 40; s++)
            for (int c = 0; c <= 30; c++)
                foreach (int side in new[] { 1, -1 })
                {
                    double xc = 0.5 * (1 - Math.Cos(Math.PI * c / 30.0)), z = side * 0.12 * chord * Math.Sqrt(xc * (1 - xc));
                    string at = string.Create(CultureInfo.InvariantCulture, $"{xc * chord:0.########} {halfSpan * s / 40.0:0.########} {z:0.########} ");
                    p.Append(at).Append((-side * 0.5 * q * (1 - xc)).ToString("0.######", CultureInfo.InvariantCulture)).Append('\n');
                    shear.Append(at).Append((-0.004 * q).ToString("0.######", CultureInfo.InvariantCulture)).Append(" 0 0\n");
                }
        string folder = Directory.CreateDirectory(Path.Combine(caseDirectory, "postProcessing", "wingSurface", "500")).FullName;
        File.WriteAllText(Path.Combine(folder, "p_wing.raw"), p.ToString());
        File.WriteAllText(Path.Combine(folder, "wallShearStress_wing.raw"), shear.ToString());
    }

    /// <summary>Hands out one stub substrate, and says what the product factory says after a retention pass.</summary>
    private sealed class StubFactory(ICfdRunSubstrate substrate, string? retentionNote) : ICfdRunSubstrateFactory
    {
        public int CreateCalls { get; private set; }
        public CfdSubstrateRefusal? Qualify() => null;
        public CfdSubstrateChoice Create()
        {
            CreateCalls++;
            return new CfdSubstrateChoice(substrate, "stub-distro", null, retentionNote);
        }
    }
}
