using System.Diagnostics;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Tests.Shared;

/// <summary>
/// Item 25 on the command line (<c>studio cmd --exec "/solve sweep ..."</c>): a study's points one after another, with pause, resume,
/// skip-done and a restart. Every check solves on stub substrates in a runs root of its own: nothing here starts a solver or touches the
/// product runs root. The restart is a real second process (this harness with <c>--sweep-child</c>), killed while its second point solves.
/// </summary>
internal static class StudioSweepCliTests
{
    private const long Plenty = 1L << 40;

    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunOne("StudioSweepCli_TwoPoints_SecondProcessHoldsTheStudy_KilledPartway_ResumeRestartsOnlyTheLeftPoint", CheckRestartAsync);
        failures += await RunOne("StudioSweepCli_PauseAfterAPoint_ResumeGoesOn_SkipDoneReusesAnotherSweepsConvergedPoint", CheckPauseAndSkipDoneAsync);
        failures += await RunOne("StudioSweepCli_DiskShort_RefusedBeforeAnythingIsWritten_NeedAgainstFreeStated", CheckDiskAsync);
        failures += await RunOne("StudioSweepCli_EveryPointHeldToTheSpeedRule_RefusedByNameBeforeAnythingIsWritten", CheckSpeedRuleAsync);
        failures += await RunOne("StudioSweepCli_RunRecordsCarryTheStudyAndCase_ProjectCopyMatchesTheStudyCopy_PlainSolveUnchanged", CheckRecordLinkAsync);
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
            StudioSolveConsole.RunsRoot = null;
            StudioSolveConsole.FreeBytes = null;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task<double> HalfSpanAsync()
    {
        using var open = await Cli.OpenAsync("example", CancellationToken.None);
        return Placement.TipOf(open.Snapshot().Source).HalfSpanMeters;
    }

    /// <summary>Points the console at <paramref name="root"/> with <paramref name="factory"/> and plenty of disk.</summary>
    private static SweepFactory Use(string root, SweepFactory factory, long? free = Plenty)
    {
        StudioSolveConsole.SubstrateFactory = factory;
        StudioSolveConsole.RunsRoot = root;
        StudioSolveConsole.FreeBytes = _ => free;
        return factory;
    }

    private static async Task<(int Exit, string Text)> CommandAsync(string exec, params string[] more)
    {
        var output = new StringWriter();
        int exit = await Cli.RunAsync(["studio", "cmd", "example", "--exec", exec, .. more], output);
        return (exit, output.ToString());
    }

    private const string ChildSweep = "/solve sweep --speeds 12,16 --angle 3deg --depth 45cm";

    /// <summary>The second process: the same sweep, whose second point solves until the process is killed.</summary>
    internal static async Task<int> ChildAsync(string root)
    {
        Use(root, new SweepFactory(root, await HalfSpanAsync()) { HoldOnCreate = 2 });
        return await Cli.RunAsync(["studio", "cmd", "example", "--exec", ChildSweep], Console.Out);
    }

    private static async Task CheckRestartAsync()
    {
        string root = TestTemp.NewDirectory("studio-sweep-restart-");
        var store = new StudioStudyStore(root);
        // This harness's own apphost (the launch shape of DiscrepancyCliTests): the same program under `dotnet test`, where the process is the muxer.
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "CfdWorkbench.Cli.Tests.exe"), ["--sweep-child", root])
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = Directory.GetCurrentDirectory()
        };
        using var child = Process.Start(start)!;
        var childOut = child.StandardOutput.ReadToEndAsync();
        var childErr = child.StandardError.ReadToEndAsync();
        StudioStudyView? view = null;
        try
        {
            var clock = Stopwatch.StartNew();
            while ((view = store.ReadAll() is [var s] ? StudioStudyView.Of(s) : null) is not { Cases: [_, { Selected: { RunFolder: not null, Attempt.State: SweepAttemptState.Running } }] })
            {
                if (child.HasExited) throw new InvalidOperationException("the child ended early: " + await childOut + await childErr);
                Require(clock.Elapsed < TimeSpan.FromSeconds(90), "the child's second point never staged");
                await Task.Delay(100);
            }
            Require(view.Cases[0] is { Done: true, Converged: true }, "the first point has its converged result before the second starts");

            // Two processes: the child holds the study, so a resume here is refused by name and writes nothing.
            var factory = Use(root, new SweepFactory(root, await HalfSpanAsync()));
            int facts = view.Facts.Count;
            var (busyExit, busy) = await CommandAsync("/solve resume");
            Require(busyExit == 2 && busy.Contains(StudioStudyCopy.BusyCode, StringComparison.Ordinal), $"a second runner is refused by name ({busyExit}): {busy}");
            Require(store.Read(view.Definition.StudyId)!.Facts.Count == facts && factory.CreateCalls == 0, "the refused runner appended nothing and staged nothing");
        }
        finally
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync();
        }

        // The restart: the child is gone with its second point half done. Its folder is still kept whole until a resume ends the attempt.
        string left = Path.Combine(root, view.Cases[1].Selected!.RunFolder!);
        Require(StudioStudyMark.Read(left) is { Finished: false }, "the interrupted point's folder is kept whole before the resume");
        var again = Use(root, new SweepFactory(root, await HalfSpanAsync()));
        var (exit, text) = await CommandAsync("/solve resume");
        Require(exit == 0, $"the resume ends the sweep ({exit}): {text}");
        Require(text.Contains(StudioSweepCopy.Restarting(1), StringComparison.Ordinal), "the restart is said: " + text);
        Require(again.CreateCalls == 1, $"only the interrupted point ran again; 12 kn kept its result ({again.CreateCalls} runs)");
        var after = StudioStudyView.Of(store.ReadAll().Single());
        Require(after.Finished && after.Cases.All(c => c.Converged), "both points have converged results");
        Require(after.Cases[1].Attempts is [{ Attempt.State: SweepAttemptState.Cancelled } first, { Attempt.State: SweepAttemptState.Completed }]
            && first.Attempt.Events[^1].Code == StudioStudyCopy.RestartCode, "the interrupted attempt ended as left by a restart, and a second attempt completed");
        Require(StudioStudyMark.Read(left) is { Finished: true }, "the interrupted folder lost its whole-folder protection after its fact");
        foreach (var c in after.Cases)
            Require(StudioStudyMark.Read(Path.Combine(root, c.Selected!.RunFolder!)) is { Finished: true } m && m.StudyId == after.Definition.StudyId && m.CaseIndex == c.Case.Index,
                $"case {c.Case.Index}'s folder is marked finished for its study");
        Require(text.Contains("12 kn", StringComparison.Ordinal) && text.Contains("16 kn", StringComparison.Ordinal) && text.Contains("L/D", StringComparison.Ordinal),
            "the points are printed as a table: " + text);
    }

    private static async Task CheckPauseAndSkipDoneAsync()
    {
        string root = TestTemp.NewDirectory("studio-sweep-pause-");
        var store = new StudioStudyStore(root);
        double halfSpan = await HalfSpanAsync();
        Use(root, new SweepFactory(root, halfSpan));
        var (exit, text) = await CommandAsync("/solve sweep --speeds 12,16 --angle 3deg --depth 45cm");
        Require(exit == 0, $"the first sweep ends ({exit}): {text}");
        string firstStudy = store.ReadAll().Single().Definition.StudyId;

        // A pause asked while the first point it runs is solving: the sweep stops after that point.
        var factory = Use(root, new SweepFactory(root, halfSpan) { OnOutputs = () => store.RequestPause(store.NewestUnfinished()!.Definition.StudyId) });
        (exit, text) = await CommandAsync("/solve sweep --speeds 16,20,22 --angle 3deg --depth 45cm");
        Require(exit == 6 && text.Contains("Paused; type /solve resume", StringComparison.Ordinal), $"the sweep pauses after its point ({exit}): {text}");
        Require(text.Contains("already has a result that passed the convergence check, from sweep " + StudioStudyCopy.Short(firstStudy), StringComparison.Ordinal), "16 kn is reused, and said: " + text);
        Require(factory.CreateCalls == 1, $"one point ran before the pause ({factory.CreateCalls})");
        var paused = StudioStudyView.Of(store.NewestUnfinished()!);
        Require(paused is { PauseRequested: true, DoneCount: 2 } && paused.Cases[2].State == SweepAttemptState.Pending, "16 and 20 kn have results, 22 kn waits");
        Require(paused.Cases[0].Selected is { From: { } from, Converged: true } && from.StudyId == firstStudy && from.CaseIndex == 1 && from.AttemptIndex == 1
            && from.RunKey == paused.Cases[0].Case.RunKey, "the reused point names its source study, case, attempt and run key");

        factory = Use(root, new SweepFactory(root, halfSpan));
        (exit, text) = await CommandAsync("/solve resume");
        Require(exit == 0 && factory.CreateCalls == 1, $"the resume runs only 22 kn ({exit}, {factory.CreateCalls}): {text}");
        var done = StudioStudyView.Of(store.ReadAll().Last());
        Require(done is { Finished: true, PauseRequested: false } && done.Cases.All(c => c.Converged), "the sweep finished after its resume");
        Require(done.Curve().Select(p => p.SpeedKnots).SequenceEqual([16.0, 20.0, 22.0]) && done.Curve().All(p => p.LiftOverDrag == p.Cl / p.Cd), "the curve has its three speeds, L/D per point");
    }

    private static async Task CheckDiskAsync()
    {
        string root = TestTemp.NewDirectory("studio-sweep-disk-");
        var factory = Use(root, new SweepFactory(root, await HalfSpanAsync()), free: 10L * 1024 * 1024 * 1024);
        var (exit, text) = await CommandAsync("/solve sweep --speeds 10..30/5 --angle 3deg --depth 45cm --experiment");
        Require(exit == 2 && text.Contains(StudioStudyCopy.DiskCode, StringComparison.Ordinal), $"a short disk refuses the sweep by name ({exit}): {text}");
        Require(text.Contains("5 runs need about 20.0 GB of disk and only 10.0 GB is free", StringComparison.Ordinal), "need against free is stated: " + text);
        Require(factory.CreateCalls == 0 && !Directory.Exists(Path.Combine(root, StudioStudyStore.FolderName)), "nothing was staged or written");

        Use(root, factory, free: null);
        (exit, text) = await CommandAsync("/solve sweep --speeds 10,15 --angle 3deg --depth 45cm");
        Require(exit == 2 && text.Contains("the free space could not be read", StringComparison.Ordinal), $"an unread disk refuses too ({exit}): {text}");
    }

    private static async Task CheckSpeedRuleAsync()
    {
        string root = TestTemp.NewDirectory("studio-sweep-speed-");
        var factory = Use(root, new SweepFactory(root, await HalfSpanAsync()));
        var (exit, text) = await CommandAsync("/solve sweep --speeds 20..30/5 --angle 3deg --depth 45cm");
        Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains("30 knots", StringComparison.Ordinal),
            $"30 kn without the flag is refused by name ({exit}): {text}");
        (exit, text) = await CommandAsync("/solve sweep --speeds 20,25 --angle 3deg --depth 45cm --water fresh --water-temp 25");
        Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains("24.74 knots", StringComparison.Ordinal),
            $"25 kn in fresh water at 25 C is over WarmWaterBase (Ruling 372) ({exit}): {text}");
        (exit, text) = await CommandAsync("/solve sweep --speeds 15,20 --angle 12deg --depth 45cm --water salt --water-temp 20");
        Require(exit == 2 && text.Contains(StudioSolvePlan.SpeedCode, StringComparison.Ordinal) && text.Contains("-4° to 10°", StringComparison.Ordinal),
            $"12° is outside WarmWaterBase angle bounds (COPY-1555) ({exit}): {text}");
        (exit, text) = await CommandAsync("/solve sweep --speeds 20,25 --hold 90kg --angle 3deg");
        Require(exit == 2, $"a load and an angle together are refused ({exit}): {text}");
        Require(factory.CreateCalls == 0 && !Directory.Exists(Path.Combine(root, StudioStudyStore.FolderName)), "a refused sweep stages and writes nothing");
    }

    private static async Task CheckRecordLinkAsync()
    {
        string root = TestTemp.NewDirectory("studio-sweep-link-");
        Use(root, new SweepFactory(root, await HalfSpanAsync()));
        string project = Path.Combine(TestTemp.NewDirectory("studio-sweep-link-out-"), "sweep.cfdw.json");
        var (exit, text) = await CommandAsync("/solve sweep --speeds 12,16 --angle 3deg --depth 45cm", "--out", project);
        Require(exit == 0, $"the sweep ends ({exit}): {text}");
        var view = StudioStudyView.Of(new StudioStudyStore(root).ReadAll().Single());
        using (var saved = await Cli.OpenAsync(project, CancellationToken.None))
        {
            var runs = saved.ReadCfdLedger().Runs.Select(r => r.Run).ToArray();
            Require(runs.Length == 2 && runs.All(r => r.ExperimentId == view.Definition.StudyId) && runs.Select(r => r.CaseIndex).SequenceEqual([0, 1]),
                $"each run record carries the study and its case ({string.Join(", ", runs.Select(r => $"{r.ExperimentId}:{r.CaseIndex}"))})");
            foreach (var c in view.Cases)
            {
                var copy = c.Selected!.Run!;
                var own = runs.Single(r => r.RunId == copy.RunId);
                Require(CfdRunRecords.ContentHash(own) == CfdRunRecords.ContentHash(copy) && c.Selected.Intact, "the study's copy of the run has the project copy's content hash");
            }
        }

        // A solve that is no sweep records no study, as before.
        Use(root, new SweepFactory(root, await HalfSpanAsync()));
        string plain = Path.Combine(TestTemp.NewDirectory("studio-sweep-link-out-"), "plain.cfdw.json");
        (exit, text) = await CommandAsync("/solve confirm --points 15kn@3deg --depth 45cm", "--out", plain);
        using var one = await Cli.OpenAsync(plain, CancellationToken.None);
        Require(exit == 0 && one.ReadCfdLedger().Runs.Single().Run is { ExperimentId: null, CaseIndex: 0 }, $"a plain solve carries no study ({exit}): {text}");
    }

    /// <summary>
    /// The product factory's shape on stubs: every Create is a new run folder named as the product names them, so retention would treat it as
    /// a run folder. <see cref="HoldOnCreate"/> makes that Create's solve go on until it is cancelled or its process is killed.
    /// </summary>
    private sealed class SweepFactory(string root, double halfSpan) : ICfdRunSubstrateFactory
    {
        public int CreateCalls { get; private set; }
        public int? HoldOnCreate { get; init; }
        public Action? OnOutputs { get; init; }
        public CfdSubstrateRefusal? Qualify() => null;

        public CfdSubstrateChoice Create()
        {
            CreateCalls++;
            string folder = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8]);
            var stub = new FakeCfdRunSubstrate(folder, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            {
                OnSolveOutputs = dir =>
                {
                    StudioSolveCliTests.WriteFlow(dir, halfSpan);
                    OnOutputs?.Invoke();
                },
                HoldSolve = CreateCalls == HoldOnCreate ? new TaskCompletionSource() : null
            };
            return new CfdSubstrateChoice(stub, "stub-distro", null);
        }
    }
}
