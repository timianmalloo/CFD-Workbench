using System.Diagnostics;
using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// FR-197: the run log of a case folder (docs/design/cfd-run-start-record.md; the numbers are the checks of its section 7). Every root is a
/// temporary one, and every distro is a fake.
/// </summary>
internal static class CfdRunLogTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 30, 14, 2, 0, TimeSpan.Zero);
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    internal static void Run()
    {
        Check("RunLog_StartLineIsFlushedBeforeTheFirstStep_AndOnAResume", StartLineBeforeTheFirstStep);
        Check("RunLog_StartLineCannotBeWritten_StartsNothing", StartLineFails);
        Check("RunLog_ProcessesBeforeTheStartLine_AreTheCoreCountOnly", ProcessesBeforeTheStartLine);
        Check("RunLog_Owner_IsSeenWithoutALock_AndGoneWithItsProcess", OwnerProcess);
        Check("RunLog_TornDamagedAndNewer_EachItsState_NoLineIsAdded", TornDamagedNewer);
        Check("RunLog_Interrupted_ReportedByName_InItsOwnDistro", InterruptedIsReported);
        Check("RunLog_Retention_KeepsWhatIsNotOver_JudgesAgainUnderItsHold", RetentionKeeps);
        Check("RunLog_CloseAndDelete_RefuseWhatTheyDoNotKnow", CloseAndDelete);
        Check("RunLog_FinishedAndAbsent_OnlyAgainstTheProjectThatHoldsTheDesign", FinishedAndAbsent);
        Check("RunLog_TwoResumes_OneStarts", TwoResumes);
        Check("RunLog_NoEndedLineWithoutACleanScan_StopLimitSampleAndExitZero", NoEndedWithoutACleanScan);
        Check("StartGate_ASecondSolve_IsRefusedAndNamesTheFirst", SecondSolveIsRefused);
        Check("StartGate_AnInterruptedRun_IsLookedForFirst", InterruptedRunBeforeASolve);
        Check("StartGate_ADamagedOrNewerLog_RefusesUntilItIsSafe", DamagedOrNewerBeforeASolve);
        Check("StartGate_AnActOfThisProgram_IsNotARun", ActIsNotARun);
        Check("RunLog_CaseFolders_AreFoundBesideAnyFolderName", CaseFoldersAreFound);
        Check("StartGate_TwoProgramsStartAtOnce_OneStarts", TwoProgramsStartAtOnce);
        Check("StartGate_TwoRunsOfOneProgram_BothStart", TwoRunsOfOneProgram);
        Check("RunLog_LastLineCannotBeWritten_TheResultStands", LastLineFails);
        Check("ProcessRunner_OutputFile_HoldsTheOutputBeforeTheProcessEnds", OutputArrivesInTheFile);
    }

    /// <summary>The child of <see cref="OwnerProcess"/>: owns the log of a folder until it is killed.</summary>
    internal static void HoldUntilKilled(string folder)
    {
        using var hold = CfdRunLogHold.TryTake(folder);
        Console.WriteLine(hold is null ? "refused" : "held");
        Thread.Sleep(TimeSpan.FromMinutes(2));
    }

    /// <summary>One of the two programs of <see cref="TwoProgramsStartAtOnce"/>: says "solving" and goes on, or why it did not start.</summary>
    internal static void StartUntilKilled(string runsRoot, string name)
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var fake = new FakeCfdRunSubstrate(Path.Combine(runsRoot, name), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { HoldSolve = new TaskCompletionSource() };
        var watched = new Watched(fake) { RunsRoot = runsRoot, OnStep = r => { if (r.Step == SubstrateStepKind.Solve) Console.WriteLine("solving"); } };
        Console.WriteLine("ready");
        Console.ReadLine();
        var running = new CfdCasePipelineService(session, watched) { GateScan = NoAnswer }.ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512);
        if (running.Wait(TimeSpan.FromMinutes(2))) Console.WriteLine(running.Result.Run.Events[^1].Code);
    }

    private static string NewRoot() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-runlog-" + Guid.NewGuid().ToString("N"))).FullName;
    private static string Id() => Guid.NewGuid().ToString("D");
    private static string LogText(string folder)
    {
        using var reader = new StreamReader(new FileStream(CfdRunLog.PathOf(folder), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    /// <summary>A case folder with the log <paramref name="lines"/> makes, and a mesh for retention to trim.</summary>
    private static string Folder(string root, string name, Action<CfdRunLogHold>? lines)
    {
        string folder = Path.Combine(root, name, "runs", "key-" + name);
        Directory.CreateDirectory(Path.Combine(folder, "constant", "polyMesh"));
        File.WriteAllBytes(Path.Combine(folder, "constant", "polyMesh", "points"), new byte[1000]);
        File.WriteAllText(Path.Combine(folder, "log.simpleFoam"), "x");
        if (lines is null) return folder;
        using var hold = CfdRunLogHold.Create(folder);
        lines(hold);
        return folder;
    }

    private static void Start(CfdRunLogHold hold, string runId, string? design = "Front", string? distro = "distro-a", string accepted = "accepted-1") =>
        hold.Started(runId, At, Path.GetFileName(hold.CaseDirectory), Hash, Hash, accepted, Hash, distro, design);

    private static CfdDistroScan Distro(List<string> asked, params int[] pids) => (distro, key, _) =>
    {
        lock (asked) asked.Add(distro + " " + key);
        return Task.FromResult(new OrphanScanResult(key, pids));
    };
    private static readonly CfdDistroScan NoAnswer = (_, key, _) => Task.FromResult(new OrphanScanResult(key, [], ScanFailed: true));

    /// <summary>The shared fake, with a hook before each step, and the answer of the scan after the last one.</summary>
    private sealed class Watched(FakeCfdRunSubstrate inner) : ICfdRunSubstrate
    {
        public Action<SubstrateStepRequest>? OnStep { get; init; }
        public Func<SubstrateStepRequest, SubstrateProcessResult?>? Answer { get; init; }
        public OrphanScanResult? AfterRun { get; init; }
        public SubstrateCancelResult? AfterStop { get; init; }
        public string? DistroName => inner.DistroName;
        public string? RunsRoot { get; init; }
        public Task<int?> ReadCoreCountAsync(CancellationToken ct) => inner.ReadCoreCountAsync(ct);
        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) => inner.StageCaseAsync(model, files, ct);
        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct) =>
            inner.StageCaseAsync(model, files, binaryFiles, ct);
        public async Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
        {
            OnStep?.Invoke(request);
            var made = await inner.ExecuteStepAsync(request, ct);
            return Answer?.Invoke(request) ?? made;
        }
        public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) =>
            AfterStop is { } stop ? Task.FromResult(stop) : inner.CancelRunAsync(runKey, boundedWait, ct);
        public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => AfterRun is { } scan ? Task.FromResult(scan) : inner.ScanOrphansAsync(runKey, ct);
    }

    private static FakeCfdRunSubstrate Solver(string root) => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
    {
        OnSolveOutputs = dir =>
        {
            Directory.CreateDirectory(Path.Combine(dir, "constant", "polyMesh"));
            File.WriteAllText(Path.Combine(dir, "constant", "polyMesh", "points"), "FoamFile { object points; }\n");
        }
    };

    private static void StartLineBeforeTheFirstStep()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            var order = new List<string>();
            var fake = Solver(root);
            var watched = new Watched(fake)
            {
                OnStep = r =>
                {
                    var log = CfdRunLog.Read(r.CaseDirectory);
                    order.Add($"{r.Step} {log.State} {log.Runs.Count} {(LogText(r.CaseDirectory).EndsWith('\n') ? "whole" : "torn")}");
                }
            };
            CfdCasePipelineService Service() => new(session, watched) { RunLogWrite = (stream, line) => { CfdRunLogHold.WriteAndFlush(stream, line); order.Add("flushed"); } };
            var run = Service().ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal("flushed | Mesh InFlight 1 whole | Solve InFlight 1 whole | flushed", string.Join(" | ", order), "a run");

            string folder = fake.LastCaseDirectory!;
            var logged = CfdRunLog.Read(folder);
            Equal(CfdRunLogState.Ended, logged.State);
            Equal(new CfdLoggedRun(run.RunId, logged.Runs[0].StartedAtUtc, run.RunKey, run.Inputs.AcceptedId, run.Inputs.SurfaceHash, "fake-distro",
                session.InspectAccepted().Authored.Name, "Completed"), logged.Runs[0], "every member of the start line, and the copied end");
            foreach (string member in new[] { "schemaVersion", "caseModelHash", "meshHash" })
                Equal(true, LogText(folder).Split('\n')[0].Contains("\"" + member + "\":", StringComparison.Ordinal), member);

            order.Clear();
            var resumed = Service().ResumeFromCheckpointAsync(model, run, folder).GetAwaiter().GetResult().Run;
            Equal("flushed | Solve InFlight 2 whole | flushed", string.Join(" | ", order), "a resume");
            Equal(run.RunId + " " + resumed.RunId, string.Join(' ', CfdRunLog.Read(folder).Runs.Select(r => r.RunId)), "the resume is a second run in the same log");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void StartLineFails()
    {
        foreach (string fault in new[] { "write", "flush" })
        {
            string root = NewRoot();
            try
            {
                using var session = CfdRunPipelineTests.OpenDefault();
                var fake = Solver(root);
                var outcome = new CfdCasePipelineService(session, fake)
                {
                    RunLogWrite = (stream, line) =>
                    {
                        if (fault == "flush") RandomAccess.Write(stream.SafeFileHandle, line, 0);
                        throw new IOException("no space");
                    }
                }.ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(CfdRunState.Failed, outcome.Run.CurrentState, fault);
                Equal(CfdRunLog.StartRecordCode, outcome.Run.Events[^1].Code);
                Equal(false, fake.MeshStepExecuted, fault + " fails: no step started");
            }
            finally { Directory.Delete(root, recursive: true); }
        }
    }

    /// <summary>Ruling 414 D1: a second name here goes to the Owner, not into the list.</summary>
    private static void ProcessesBeforeTheStartLine()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var before = new List<string>();
            var runner = new RecordingRunner(request =>
            {
                if (CfdRunLog.CaseFolders(root).Count == 0) before.Add(request.Arguments.First(a => a.StartsWith('/')));
                return new ProcessRunResult(1, "", "", false, false, 1);
            });
            var wing = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg));
            // The first step of a wing builds its mesh in this process; the run is stopped there, after the start line.
            using var stop = new CancellationTokenSource();
            var service = new CfdCasePipelineService(session, new LocalCfdRunSubstrate(root, runner, SetupOs.Windows, RouteCatalogue.WslDistroName),
                progress: new Heard(p => { if (p.State == CfdRunState.Meshing) stop.Cancel(); }));
            service.ExecuteAsync(wing, BackendCapability.OpenFoamEsiV2512, ct: stop.Token).GetAwaiter().GetResult();
            Equal(1, CfdRunLog.CaseFolders(root).Count, "the run got as far as its start line");
            Equal("/usr/bin/nproc", string.Join(' ', before), "the processes started before the start line");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Heard(Action<CfdRunProgress> hear) : IProgress<CfdRunProgress> { public void Report(CfdRunProgress value) => hear(value); }

    private sealed class RecordingRunner(Func<ProcessRunRequest, ProcessRunResult> handler) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken) => Task.FromResult(handler(request));
    }

    private static void OwnerProcess()
    {
        string root = NewRoot();
        try
        {
            string folder = Folder(root, "a", h => Start(h, Id()));
            Equal(CfdRunLogState.Interrupted, CfdRunLog.Read(folder).State, "no owner");
            using (var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--hold-run-log", folder]) { RedirectStandardOutput = true, UseShellExecute = false })!)
            {
                try
                {
                    Equal("held", child.StandardOutput.ReadLine());
                    Equal(CfdRunLogState.InFlight, CfdRunLog.Read(folder).State, "the child owns it");
                    Equal(true, CfdRunLogHold.TryTake(folder) is null, "a second owner is refused");
                    Equal(1, CfdRunLog.Read(folder).Runs.Count, "the lines can be read while it is owned");
                }
                finally { child.Kill(); child.WaitForExit(); }
            }
            Equal(true, SpinWait.SpinUntil(() => CfdRunLog.Read(folder).State == CfdRunLogState.Interrupted, TimeSpan.FromSeconds(10)), "the owner died: interrupted");

            // A foreign program: one that only reads changes no answer, one that shares nothing leaves nothing known.
            using (new FileStream(CfdRunLog.PathOf(folder), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                Equal(CfdRunLogState.Interrupted, CfdRunLog.Read(folder).State, "a foreign reader");
            using (new FileStream(CfdRunLog.PathOf(folder), FileMode.Open, FileAccess.Read, FileShare.None))
                Equal(CfdRunLogState.CannotTell, CfdRunLog.Read(folder).State, "a foreign handle that shares nothing");

            // A reader never keeps an owner out: a hold is taken at the first try beside a reading loop.
            using var stop = new CancellationTokenSource();
            var reading = Task.Run(() => { while (!stop.IsCancellationRequested) CfdRunLog.Read(folder); });
            for (int i = 0; i < 200; i++)
            {
                using var stream = new FileStream(CfdRunLog.PathOf(folder), FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1);
                CfdRunLogHold.Own(stream);
            }
            stop.Cancel();
            reading.Wait();
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void TornDamagedNewer()
    {
        string root = NewRoot();
        try
        {
            int n = 0;
            void Is(CfdRunLogState expected, string what, Action<CfdRunLogHold>? lines, Func<string, string> change, bool taken = false)
            {
                string folder = Folder(root, "f" + n++, h => lines?.Invoke(h));
                File.WriteAllText(CfdRunLog.PathOf(folder), change(LogText(folder)));
                string before = LogText(folder);
                Equal(expected, CfdRunLog.Read(folder).State, what);
                using (var hold = CfdRunLogHold.TryTake(folder)!)
                {
                    string answer = "taken";
                    try { Start(hold, Id()); }
                    catch (ContractError e) { answer = e.Code; }
                    Equal(taken ? "taken" : CfdRunLog.UnusableCode, answer, what + ": another line");
                }
                if (!taken) Equal(before, LogText(folder), what + ": the same bytes");
            }
            static string Cut(string text) => text[..^20];
            string one = Id(), two = Id();
            Is(CfdRunLogState.Damaged, "a torn first start line", h => Start(h, one), Cut);
            Is(CfdRunLogState.Damaged, "an empty log", null, t => t + "\n");
            Is(CfdRunLogState.Ended, "a torn start line of a resume", h => { Start(h, one); h.Ended(one, At, "Completed", null); Start(h, two); }, Cut);
            Is(CfdRunLogState.Interrupted, "a torn ended line", h => { Start(h, one); h.Ended(one, At, "Completed", null); }, Cut);
            Is(CfdRunLogState.Interrupted, "a torn unconfirmed line", h => { Start(h, one); h.Unconfirmed(one, At, "solve"); }, Cut);
            Is(CfdRunLogState.Interrupted, "a torn closed line", h => { Start(h, one); h.Closed(one, At); }, Cut);
            Is(CfdRunLogState.Newer, "a torn line of version 2", h => Start(h, one), t => t + "{\"schemaVersion\":2,\"eve");
            Is(CfdRunLogState.Newer, "a torn line of version 12", h => Start(h, one), t => t + "{\"schemaVersion\":12");
            Is(CfdRunLogState.Newer, "a whole line of version 2", h => Start(h, one), t => t.Replace("\"schemaVersion\":1,", "\"schemaVersion\":2,", StringComparison.Ordinal));
            Is(CfdRunLogState.Damaged, "a torn line that may be of any version", h => Start(h, one), t => t + "{\"schemaVersion\":1");
            Is(CfdRunLogState.Damaged, "a line that is not one", h => Start(h, one), t => t + "hello\n");
            Is(CfdRunLogState.Damaged, "an unknown event", h => { Start(h, one); h.Closed(one, At); }, t => t.Replace("\"closed\"", "\"paused\"", StringComparison.Ordinal));
            Is(CfdRunLogState.Damaged, "a line without a member", h => Start(h, one), t => t.Replace("\"surfaceHash\"", "\"surface\"", StringComparison.Ordinal));
            Is(CfdRunLogState.Damaged, "a run key unlike the folder", h => Start(h, one), t => t.Replace("\"key-f", "\"key-g", StringComparison.Ordinal));
            Is(CfdRunLogState.Damaged, "a run that starts twice", h => Start(h, one), t => t + t);
            Is(CfdRunLogState.Interrupted, "a log that is whole", h => Start(h, one), t => t, taken: true);

            // The order of a run's lines, refused by the writer and damaged to a reader.
            Action<CfdRunLogHold> end = h => h.Ended(one, At, "Completed", null), un = h => h.Unconfirmed(one, At, "solve"), close = h => h.Closed(one, At);
            foreach (var (what, first, second) in new[] { ("ended after closed", close, end), ("unconfirmed after closed", close, un), ("a second unconfirmed", un, un), ("ended after unconfirmed", un, end),
                         ("unconfirmed after ended", end, un), ("a second ended", end, end), ("a second closed", close, close) })
            {
                string wrongFolder = Folder(root, "o" + n++, h => { Start(h, one); first(h); }), donor = Folder(root, "d" + n++, h => { Start(h, one); second(h); });
                string kept = LogText(wrongFolder), answer = "written";
                using (var hold = CfdRunLogHold.TryTake(wrongFolder)!)
                {
                    try { second(hold); }
                    catch (ContractError e) { answer = e.Code; }
                }
                Equal(CfdRunLog.UnusableCode, answer, what + ": the writer");
                Equal(kept, LogText(wrongFolder), what + ": the same bytes");
                File.AppendAllText(CfdRunLog.PathOf(wrongFolder), LogText(donor).Split('\n')[1] + "\n");
                Equal(CfdRunLogState.Damaged, CfdRunLog.Read(wrongFolder).State, what + ": a reader");
            }
            string fine = Folder(root, "ok", h => { Start(h, one); end(h); close(h); });
            Equal(CfdRunLogState.Ended, CfdRunLog.Read(fine).State, "a closed line after ended acknowledges the absence only");
            Equal(CfdRunLogState.Closed, CfdRunLog.Read(Folder(root, "ok2", h => { Start(h, one); un(h); close(h); })).State, "a closed interruption is not an end");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void InterruptedIsReported()
    {
        string root = NewRoot();
        try
        {
            string one = Id(), crash = Folder(root, "a", h => Start(h, one, "Race 90", "distro-old")), noName = Folder(root, "b", h => { Start(h, Id(), null); h.Unconfirmed(h.Judge().Runs[0].RunId, At, "sample"); });
            Folder(root, "c", h => { Start(h, Id()); h.Ended(h.Judge().Runs[0].RunId, At, "Completed", null); });
            Folder(root, "d", h => { Start(h, Id()); h.Closed(h.Judge().Runs[0].RunId, At); });
            Folder(root, "e", null);
            string newer = Folder(root, "f", h => Start(h, Id()));
            File.AppendAllText(CfdRunLog.PathOf(newer), "{\"schemaVersion\":2}\n");
            string newerText = LogText(newer);
            string held = Folder(root, "g", h => Start(h, Id()));
            using var owner = CfdRunLogHold.TryTake(held);

            var asked = new List<string>();
            var found = CfdRunRecovery.RecoverInterruptedRunsAsync(root, Distro(asked)).GetAwaiter().GetResult();
            Equal($"A CFD run of a foil named \"Race 90\" when the run started, started 2026-12-30 14:02 UTC, was interrupted. Its files are in {crash}. | "
                + $"The end of a CFD run of a foil with no name, started 2026-12-30 14:02 UTC, was not confirmed (step: sample). Its files are in {noName}. | "
                + $"The run log in {newer} cannot be used: a later version of the program wrote it. The folder is kept.", string.Join(" | ", found.Select(f => f.Text)));
            Equal("distro-old key-a | distro-a key-b", string.Join(" | ", asked), "each run is looked for in the distro of its start line, and only an interrupted one");
            Equal(newerText, LogText(newer), "a newer log is not written");

            string Said(CfdDistroScan scan) => CfdRunRecovery.RecoverInterruptedRunsAsync(root, scan).GetAwaiter().GetResult()[0].Text;
            Equal(true, Said(Distro(asked, 700)).EndsWith(" A process of this run is still alive in the solver's Linux system.", StringComparison.Ordinal), "a live solver is said");
            Equal(true, Said(NoAnswer).EndsWith(" Whether a process of this run is still alive could not be checked.", StringComparison.Ordinal), "a scan that failed is said");
            Equal(0, CfdRunRecovery.RecoverInterruptedRunsAsync(Path.Combine(root, "absent"), NoAnswer).GetAwaiter().GetResult().Count, "no runs folder yet");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void RetentionKeeps()
    {
        string root = NewRoot();
        try
        {
            string Named(int day) => $"202601{day:00}T000000Z-aaaaaaaa";
            string Run(int day, Action<CfdRunLogHold>? lines)
            {
                string folder = Folder(root, Named(day), lines);
                Directory.CreateDirectory(Path.Combine(folder, "constant", "cfdw"));
                File.WriteAllText(Path.Combine(folder, StructuredCase.FoilPath), "wing-A");
                return folder;
            }
            static bool Whole(string folder) => Directory.Exists(Path.Combine(folder, "constant", "polyMesh"));
            string one = Id(), two = Id();
            Action<CfdRunLogHold> over = h => { Start(h, Id()); h.Ended(h.Judge().Runs[0].RunId, At, "Completed", null); };
            string interrupted = Run(1, h => Start(h, one)), unconfirmed = Run(2, h => { Start(h, one); h.Unconfirmed(one, At, "solve"); }),
                mixed = Run(3, h => { Start(h, one); h.Closed(one, At); Start(h, two); }), newer = Run(4, h => Start(h, one)), damaged = Run(5, h => Start(h, one)),
                ended = Run(6, over), closed = Run(7, h => { Start(h, one); h.Closed(one, At); }), old = Run(8, null), held = Run(9, over);
            foreach (int day in new[] { 20, 21, 22 }) Run(day, over);   // the newest three, which no pass trims
            File.AppendAllText(CfdRunLog.PathOf(newer), "{\"schemaVersion\":2}\n");
            File.AppendAllText(CfdRunLog.PathOf(damaged), "hello\n");
            CfdRetentionReport report;
            using (CfdRunLogHold.TryTake(held))
                report = CfdRunRetention.Apply(root, new CfdRetentionPolicy(CapBytes: 0), DateTimeOffset.UtcNow.AddDays(30));
            foreach (var (folder, what) in new[] { (interrupted, "interrupted"), (unconfirmed, "unconfirmed"), (mixed, "one closed and one interrupted run"), (newer, "newer"), (damaged, "damaged"), (held, "in use") })
                Equal(true, Whole(folder), what + ": kept whole");
            foreach (var (folder, what) in new[] { (ended, "ended"), (closed, "closed"), (old, "from before the run log") })
                Equal(false, Whole(folder), what + ": trimmed");
            Equal(true, report.Statement!.Contains(" Kept whole because nothing says that their work is over: 6.", StringComparison.Ordinal), "the statement counts them: " + report.Statement);

            // Free at the survey and not when it acts: the judgement under the hold decides.
            string late = Run(10, over);
            var trims = CfdRunRetention.Apply(root, new CfdRetentionPolicy(CapBytes: 0), DateTimeOffset.UtcNow.AddDays(30),
                beforeActs: () => { using var hold = CfdRunLogHold.TryTake(late)!; Start(hold, Id()); });
            Equal(true, Whole(late) && trims.Trimmed.All(t => t.Folder != Named(10)), "a run that started after the survey keeps its folder");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void CloseAndDelete()
    {
        string root = NewRoot();
        try
        {
            string one = Id(), folder = Folder(root, "a", h => { Start(h, one); h.Unconfirmed(one, At, "solve"); Start(h, Id(), distro: "distro-b"); }), text = LogText(folder);
            string Close(string id, CfdDistroScan scan) => CfdRunRecovery.CloseAsync(root, id, scan, TimeProvider.System).GetAwaiter().GetResult() ?? "closed";
            string Delete(string id, CfdDistroScan scan) => CfdRunRecovery.DeleteAsync(root, id, scan).GetAwaiter().GetResult() ?? "deleted";
            void Refused(string what, string expected, string answer, string at, string bytes)
            {
                Equal(expected, answer, what);
                Equal(true, File.Exists(Path.Combine(at, "log.simpleFoam")) && Directory.Exists(Path.Combine(at, "constant", "polyMesh")) && LogText(at) == bytes, what + ": nothing changed");
            }
            var asked = new List<string>();
            const string live = "A process of this run is still alive in the solver's Linux system. Nothing was changed.",
                unknown = "The solver's Linux system could not be checked for a process of this run. Nothing was changed.";
            Refused("close, a live process", live, Close(one, Distro(asked, 700)), folder, text);
            Refused("close, a scan that fails", unknown, Close(one, NoAnswer), folder, text);
            Refused("delete, a live process", live, Delete(one, Distro(asked, 700)), folder, text);
            Refused("delete, a scan that fails", unknown, Delete(one, NoAnswer), folder, text);
            CfdDistroScan secondFails = (distro, key, _) => Task.FromResult(new OrphanScanResult(key, [], ScanFailed: distro == "distro-b"));
            Refused("delete, the second distro does not answer", unknown, Delete(one, secondFails), folder, text);
            using (CfdRunLogHold.TryTake(folder))
            {
                Refused("close, in use", "The folder is in use by a run or another program. Nothing was changed.", Close(one, Distro(asked)), folder, text);
                Refused("delete, in use", "The folder is in use by a run or another program. Nothing was changed.", Delete(one, Distro(asked)), folder, text);
            }
            string noDistro = Folder(root, "n", h => Start(h, Id(), distro: null)), noDistroText = LogText(noDistro);
            Refused("delete, no distro recorded", unknown, Delete("key-n", Distro(asked)), noDistro, noDistroText);

            Equal("closed", Close(one, Distro(asked)));
            Equal(true, LogText(folder).StartsWith(text, StringComparison.Ordinal), "one line more, nothing else");
            var closed = CfdRunLog.Read(folder).Runs[0];
            Equal(true, closed is { Closed: true, EndState: null, UnconfirmedStep: "solve" }, "a closed run is not shown as finished");
            Equal("The run is closed already.", Close(one, Distro(asked)));

            asked.Clear();
            Equal("deleted", Delete(one, Distro(asked)));
            Equal("distro-a key-a | distro-b key-a", string.Join(" | ", asked), "every distro of the log");
            Equal(false, Directory.Exists(Path.Combine(root, "a")), "the run folder is gone");

            string newer = Folder(root, "b", h => Start(h, one));
            File.AppendAllText(CfdRunLog.PathOf(newer), "{\"schemaVersion\":2}\n");
            string newerText = LogText(newer);
            Refused("delete, a newer version", "A later version of the program wrote this run log. Use that version. Nothing was changed.", Delete("key-b", Distro(asked)), newer, newerText);
            string damaged = Folder(root, "c", h => Start(h, one));
            File.AppendAllText(CfdRunLog.PathOf(damaged), "hello\n");
            string damagedText = LogText(damaged);
            Refused("delete, a line that may hide a start", "The run log is damaged, so it does not say where every run of this folder was started. Nothing was changed. When you are sure that no solver runs for the folder, remove it by hand.",
                Delete("key-c", Distro(asked)), damaged, damagedText);
            // Damaged, and every start line can still be read: design 4.5 lets it go after a clean scan of each distro.
            foreach (var (name, add) in new[] { ("k1", "{\"sche"), ("k2", "{\"schemaVersion\":1,\"event\":\"paused\"}\n") })
            {
                string readable = Folder(root, name, h => { Start(h, one); h.Closed(one, At); Start(h, Id(), distro: "distro-b"); });
                File.AppendAllText(CfdRunLog.PathOf(readable), add);
                string readableText = LogText(readable);
                Equal(CfdRunLogState.Damaged, CfdRunLog.Read(readable).State, name);
                Refused("delete, damaged, a live process", live, Delete("key-" + name, Distro(asked, 700)), readable, readableText);
                Refused("delete, damaged, the second distro does not answer", unknown, Delete("key-" + name, secondFails), readable, readableText);
                asked.Clear();
                Equal("deleted", Delete("key-" + name, Distro(asked)), "damaged, a clean scan");
                Equal($"distro-a key-{name} | distro-b key-{name}", string.Join(" | ", asked), "every distro of its start lines");
            }
            string ended = Folder(root, "d", h => { Start(h, one); h.Ended(one, At, "Completed", null); }), endedText = LogText(ended);
            Refused("delete, finished", "The run has finished. Its folder is under the normal size rule and is not deleted here.", Delete("key-d", Distro(asked)), ended, endedText);

            // A torn log cannot be closed, only deleted; a torn first line started nothing, so nothing is scanned for.
            string two = Id(), torn = Folder(root, "e", h => { Start(h, two); h.Ended(two, At, "Completed", null); });
            File.WriteAllText(CfdRunLog.PathOf(torn), LogText(torn)[..^9]);
            Refused("close, torn", "The run log cannot take another line, so the run cannot be closed. It can be deleted.", Close(two, Distro(asked)), torn, LogText(torn));
            Refused("delete, torn ended line beside a live solver", live, Delete(two, Distro(asked, 700)), torn, LogText(torn));
            Equal("deleted", Delete(two, Distro(asked)));
            string first = Folder(root, "g", h => Start(h, one));
            File.WriteAllText(CfdRunLog.PathOf(first), LogText(first)[..^9]);
            Equal("deleted", Delete("g", NoAnswer), "by the name of its run folder");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void FinishedAndAbsent()
    {
        string root = NewRoot();
        try
        {
            string one = Id(), folder = Folder(root, "a", h => { Start(h, one); h.Ended(one, At, "Completed", null); });
            Folder(root, "b", h => Start(h, Id()));
            string[] Absent(string accepted, params string[] runs) => [.. CfdRunRecovery.FindAbsent(root, a => a == accepted, runs.Contains).Select(f => f.Text)];
            Equal($"A CFD run of a foil named \"Front\" when the run started, started 2026-12-30 14:02 UTC: finished, absent from this project. Its files are in {folder}.",
                string.Join(" | ", Absent("accepted-1")), "the project holds the design and not the run");
            Equal(0, Absent("accepted-1", one).Length, "the project holds the run");
            Equal(0, Absent("accepted-2").Length, "another project: nothing is claimed");
            Equal<string?>(null, CfdRunRecovery.CloseAsync(root, one, Distro([])).GetAwaiter().GetResult());
            Equal(0, Absent("accepted-1").Length, "a closed line ends the report");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void TwoResumes()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            var fake = Solver(root);
            var run = new CfdCasePipelineService(session, fake).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            string folder = fake.LastCaseDirectory!;
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int started = 0;
            var watched = new Watched(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { HoldSolve = release }) { OnStep = _ => Interlocked.Increment(ref started) };
            var both = Enumerable.Range(0, 2).Select(_ => Task.Run(() => new CfdCasePipelineService(session, watched).ResumeFromCheckpointAsync(model, run, folder))).ToArray();
            int refused = Task.WaitAny(both, TimeSpan.FromSeconds(30));
            Equal(true, refused >= 0 && both[refused].IsFaulted && both[refused].Exception!.InnerException is ContractError { Code: CfdRunLog.InUseCode }, "one of the two is refused");
            Equal(1, started, "one solver started");
            Equal(2, CfdRunLog.Read(folder).Runs.Count, "the refused one wrote nothing");
            release.SetResult();
            both[1 - refused].GetAwaiter().GetResult();
            Equal(CfdRunLogState.Ended, CfdRunLog.Read(folder).State);

            // A folder with a run that is not over takes no resume.
            using (var hold = CfdRunLogHold.TryTake(folder)!) hold.Started(Id(), At, Path.GetFileName(folder), Hash, Hash, "a", Hash, null, null);
            string answer = "resumed";
            try { new CfdCasePipelineService(session, fake).ResumeFromCheckpointAsync(model, run, folder).GetAwaiter().GetResult(); }
            catch (ContractError e) { answer = e.Code; }
            Equal(CfdRunLog.UnusableCode, answer, "an interrupted run in the folder");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void NoEndedWithoutACleanScan()
    {
        const string warning = " The kill inside the solver's Linux system was not confirmed, so the solver may still be running.";
        foreach (bool clean in new[] { false, true })
        {
            foreach (string end in new[] { "stop", "limit", "sample", "exit 0" })
            {
                string root = NewRoot();
                try
                {
                    using var session = CfdRunPipelineTests.OpenDefault();
                    using var stop = new CancellationTokenSource();
                    var scan = new OrphanScanResult("k", clean ? [] : end == "exit 0" ? [700] : [], ScanFailed: !clean && end != "exit 0");
                    var fake = new FakeCfdRunSubstrate(root, cancelDuringSolve: end == "stop", writeValidOutputsOnSolve: true)
                    {
                        SolveTimesOut = end == "limit", OnSolveStarted = stop.Cancel, DistroCores = 16,
                        OnSolveOutputs = UseFixtureWallSample,
                        SampleFlowAsync = (_, _) => Task.FromResult(new SubstrateProcessResult(end == "sample" ? -1 : 1, "", "", false, end == "sample", 5))
                    };
                    var watched = new Watched(fake) { AfterRun = scan, AfterStop = new SubstrateCancelResult(false, false, 5, scan) };
                    var outcome = new CfdCasePipelineService(session, watched).ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512, ct: stop.Token).GetAwaiter().GetResult();
                    string what = $"{end}, {(clean ? "a clean scan" : "no clean scan")}";
                    var log = CfdRunLog.Read(fake.LastCaseDirectory!);
                    var run = log.Runs.Single();
                    Equal(clean ? CfdRunLogState.Ended : CfdRunLogState.Interrupted, log.State, what);
                    Equal(clean ? null : end is "stop" or "limit" ? "solve" : "sample", run.UnconfirmedStep, what + ": the step");
                    var stored = session.ReadCfdLedger().Runs.Single().Run;
                    Equal(end == "stop" ? CfdRunState.Cancelled : end == "limit" ? CfdRunState.Failed : CfdRunState.Completed, stored.CurrentState, what + ": the sealed record");
                    if (end is "stop" or "limit") Equal(!clean, stored.Events[^1].Reason!.EndsWith(warning, StringComparison.Ordinal), what + ": the record's words");
                    if (end == "sample") Equal(!clean, outcome.FlowSample!.Failure!.EndsWith(warning, StringComparison.Ordinal), what + ": the outcome's words");
                }
                finally { Directory.Delete(root, recursive: true); }
            }
        }
    }

    /// <summary>FR-212: the first run is another process's; it owns its log, and the second start names it, stages nothing and starts nothing.</summary>
    private static void SecondSolveIsRefused()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            string first = Folder(root, "first", h => Start(h, Id(), "Race 90"));
            var fake = Solver(Path.Combine(root, "second"));
            CfdRunRecord Solve(CfdDistroScan scan) => new CfdCasePipelineService(session, new Watched(fake) { RunsRoot = root }) { GateScan = scan }
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            using (var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--hold-run-log", first]) { RedirectStandardOutput = true, UseShellExecute = false })!)
            {
                try
                {
                    Equal("held", child.StandardOutput.ReadLine());
                    var refused = Solve(NoAnswer);
                    Equal($"CFD-SOLVE-BUSY: Another CFD run goes on: a foil named \"Race 90\" when the run started, started 2026-12-30 14:02 UTC, in {first}. Nothing was started. Wait until it has ended, or stop it.",
                        refused.Events[^1].Code + ": " + refused.Events[^1].Reason);
                    Equal(true, !fake.MeshStepExecuted && fake.LastCaseDirectory is null, "nothing was staged or started");
                }
                finally { child.Kill(); child.WaitForExit(); }
            }
            using (new FileStream(CfdRunLog.PathOf(first), FileMode.Open, FileAccess.Read, FileShare.None))
                Equal(CfdStartGate.BusyCode, Solve(NoAnswer).Events[^1].Code, "a log that cannot be read");
            using (new FileStream(Path.Combine(root, CfdStartGate.FileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                Equal("Another start is being checked in this runs folder. Nothing was started. Try again in a minute.", Solve(NoAnswer).Events[^1].Reason, "the gate is held");
            Equal(false, fake.MeshStepExecuted);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Ruling 414 D4: a solver can outlive its app, so an interrupted run is looked for in its own distro before another starts.</summary>
    private static void InterruptedRunBeforeASolve()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            Folder(root, "done", h => { Start(h, Id()); h.Ended(h.Judge().Runs[0].RunId, At, "Completed", null); });
            var asked = new List<string>();
            (CfdRunRecord Run, bool Started) Solve(string name, CfdDistroScan scan)
            {
                var fake = Solver(Path.Combine(root, name));
                var run = new CfdCasePipelineService(session, new Watched(fake) { RunsRoot = root }) { GateScan = scan }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
                return (run, fake.MeshStepExecuted);
            }
            Equal(CfdRunState.Completed, Solve("s1", Distro(asked, 700)).Run.CurrentState, "no interrupted run");
            Equal(0, asked.Count, "nothing is looked for then");
            string left = Folder(root, "left", h => Start(h, Id(), "Race 90", "distro-old"));
            string command = $" On the command line, cfd-run interrupted --runs \"{root}\" lists the run and can close or delete it.";
            foreach (var (scan, words) in new[]
            {
                (Distro(asked, 700), "A process of this run is still alive in the solver's Linux system. Nothing was started. Start again when that process has ended: each start looks for it first." + command),
                (NoAnswer, "Whether a process of this run is still alive could not be checked. Nothing was started. Open Solver setup and check the solver, then start again: each start looks for the process first." + command)
            })
            {
                var (run, started) = Solve("s2", scan);
                Equal(CfdStartGate.BusyCode, run.Events[^1].Code);
                Equal(true, run.Events[^1].Reason!.Contains("\"Race 90\"", StringComparison.Ordinal) && run.Events[^1].Reason!.EndsWith(words, StringComparison.Ordinal), "named, with the reason: " + run.Events[^1].Reason);
                Equal(false, started, "nothing started");
                Equal(true, CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(run.Events[^1].Reason, out string? wrong), "Studio shows these words as they are, not only that the Run area shows why: " + wrong);
            }
            Equal("distro-old key-left", string.Join(" | ", asked), "in the distro of its start line");
            Equal(CfdRunState.Completed, Solve("s3", Distro(asked)).Run.CurrentState, "no process of it: the solve starts");
            Equal(CfdRunLogState.Interrupted, CfdRunLog.Read(left).State, "and the interrupted run is still reported");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A solver of the run that a spoiled log is about can live on, so the log is not passed over: it is scanned for, or the start is refused.</summary>
    private static void DamagedOrNewerBeforeASolve()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            var wrong = new List<string>();
            int n = 0;
            void Solve(string what, string spoil, string asks, Action<CfdRunLogHold> lines, Func<string, string> change, params (CfdDistroScan? Scan, string Expected)[] answers)
            {
                string folder = Folder(root, "x" + n++, lines);
                File.WriteAllText(CfdRunLog.PathOf(folder), change(LogText(folder)) + spoil);
                string kept = LogText(folder);
                foreach (var (scan, expected) in answers)
                {
                    var asked = new List<string>();
                    var fake = Solver(Path.Combine(root, "s" + n++));
                    var run = new CfdCasePipelineService(session, new Watched(fake) { RunsRoot = root }) { GateScan = scan ?? Distro(asked) }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
                    string reason = run.Events[^1].Reason ?? "";
                    bool ok = expected == "starts"
                        ? run.CurrentState == CfdRunState.Completed && string.Join(" ", asked) == asks
                        : run.Events[^1].Code == CfdStartGate.BusyCode && !fake.MeshStepExecuted && reason.Contains(folder, StringComparison.Ordinal) && reason.Contains(expected, StringComparison.Ordinal)
                            && CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(reason, out _);
                    if (!ok) wrong.Add($"{what}, expected '{expected}' (asks {asks}): {run.CurrentState} {run.Events[^1].Code} {reason} [asked {string.Join(" ", asked)}]");
                }
                Equal(kept, LogText(folder), what + ": the same bytes");
                Directory.Delete(Path.Combine(root, Path.GetRelativePath(root, folder).Split(Path.DirectorySeparatorChar)[0]), recursive: true);
            }
            var live = Distro([], 700);
            const string lives = "A process of this run is still alive", unknown = "could not be checked", byHand = "remove the folder by hand";
            Solve("a start line, then a line cut before its version", "{\"sche", "distro-old key-x0", h => Start(h, Id(), "Race 90", "distro-old"), t => t, (live, lives), (NoAnswer, unknown), (null, "starts"));
            string twice = Id();
            Solve("a start line that lacks a member, and one in another distro", "", "distro-a key-x4 distro-b key-x4", h => { Start(h, twice); h.Closed(twice, At); Start(h, Id(), distro: "distro-b"); },
                t => t.Replace("\"surfaceHash\"", "\"surface\"", StringComparison.Ordinal), (live, lives), (null, "starts"));
            Solve("a line that may hide a start", "hello\n", "", h => Start(h, Id()), t => t, (null, byHand));
            Solve("a start line that names no distro", "x\n", "", h => Start(h, Id(), distro: null), t => t, (null, byHand));
            Solve("a later version", "{\"schemaVersion\":2}\n", "", h => Start(h, Id()), t => t, (null, byHand), (live, byHand));
            Solve("a first start line that was cut off: no step had started", "", "", h => Start(h, Id()), t => t[..^20], (null, "starts"));
            Equal("", string.Join(" || ", wrong), "starts beside a log that cannot be used");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Only a run of this program is known as live. A close, a deletion or a trim holds the log of a folder whose solver may live.</summary>
    private static void ActIsNotARun()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            string left = Folder(root, "left", h => Start(h, Id(), "Race 90"));
            // The deletion waits for its scan and holds the folder; the solver lives.
            var scanning = new TaskCompletionSource<OrphanScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var deleting = Task.Run(() => CfdRunRecovery.DeleteAsync(root, "key-left", (_, _, _) => { reached.SetResult(); return scanning.Task; }));
            Equal(true, reached.Task.Wait(TimeSpan.FromSeconds(20)), "the deletion scans");
            var fake = Solver(Path.Combine(root, "s1"));
            var run = new CfdCasePipelineService(session, new Watched(fake) { RunsRoot = root }) { GateScan = Distro([], 700) }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            scanning.SetResult(new OrphanScanResult("key-left", [700]));
            Equal(true, deleting.GetAwaiter().GetResult() is not null, "the deletion is refused: the solver lives");
            Equal(CfdStartGate.BusyCode + " False", run.Events[^1].Code + " " + fake.MeshStepExecuted, "a start beside a deletion of this program: " + run.Events[^1].Reason);
            Equal(true, Directory.Exists(left), "the folder stays");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>The person chooses the runs folder, so it can hold a folder of any name: a run below it is found all the same.</summary>
    private static void CaseFoldersAreFound()
    {
        var hidden = new List<string>();
        foreach (string beside in new[] { "", "system", "constant", "x/system", "x/constant", "runs/system" })
        {
            string root = NewRoot();
            try
            {
                string folder = Folder(root, "x", h => Start(h, Id())), direct = Path.Combine(root, "runs", "key-direct");
                Directory.CreateDirectory(direct);
                File.WriteAllText(CfdRunLog.PathOf(direct), "");
                if (beside.Length > 0) File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, beside)).FullName, "controlDict"), "");
                // A case with no log is not searched: its ranks and times are thousands of folders.
                string inside = Path.Combine(root, "old", "runs", "key-old", "processor0");
                Directory.CreateDirectory(inside);
                Directory.CreateDirectory(Path.Combine(root, "old", "runs", "key-old", "system"));
                File.WriteAllText(Path.Combine(root, "old", "runs", "key-old", "system", "controlDict"), "");
                File.WriteAllText(CfdRunLog.PathOf(inside), "");
                string found = string.Join(" ", CfdRunLog.CaseFolders(root).Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')));
                if (found != "runs/key-direct x/runs/key-x") hidden.Add($"beside '{beside}': {found}");
                if (CfdRunLog.CaseFolders(folder).Count != 1) hidden.Add("the case folder itself");
            }
            finally { Directory.Delete(root, recursive: true); }
        }
        Equal("", string.Join(" | ", hidden), "the runs that are found");
    }

    /// <summary>FR-212, the race: two programs start under one root at the same moment. The gate decides, so exactly one solves.</summary>
    private static void TwoProgramsStartAtOnce()
    {
        string root = NewRoot();
        var programs = new List<Process>();
        try
        {
            for (int i = 0; i < 2; i++)
                programs.Add(Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--start-run", root, "r" + i]) { RedirectStandardOutput = true, RedirectStandardInput = true, UseShellExecute = false })!);
            foreach (var program in programs) Equal("ready", program.StandardOutput.ReadLine());
            foreach (var program in programs) program.StandardInput.WriteLine("go");
            var said = programs.Select(p => Task.Run(p.StandardOutput.ReadLine)).ToArray();
            Equal(true, Task.WaitAll(said, TimeSpan.FromSeconds(60)), "both answered");
            Equal("CFD-SOLVE-BUSY solving", string.Join(' ', said.Select(s => s.Result).Order(StringComparer.Ordinal)), "one solves and the other is refused");
        }
        finally
        {
            foreach (var program in programs) { program.Kill(); program.WaitForExit(); program.Dispose(); }
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>What main lets the app do stays: the guided 2D check beside a solve. This process holds both runs and knows them as live.</summary>
    private static void TwoRunsOfOneProgram()
    {
        string root = NewRoot();
        try
        {
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var solving = new CountdownEvent(2);
            var both = Enumerable.Range(0, 2).Select(i => Task.Run(async () =>
            {
                using var session = CfdRunPipelineTests.OpenDefault();
                var fake = new FakeCfdRunSubstrate(Path.Combine(root, "r" + i), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { HoldSolve = release };
                var watched = new Watched(fake) { RunsRoot = root, OnStep = r => { if (r.Step == SubstrateStepKind.Solve) solving.Signal(); } };
                return (await new CfdCasePipelineService(session, watched) { GateScan = NoAnswer }.ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512)).Run;
            })).ToArray();
            bool together = solving.Wait(TimeSpan.FromSeconds(30));
            release.SetResult();
            Task.WaitAll(both);
            Equal(true, together, "both solve at the same time: " + string.Join(", ", both.Select(b => b.Result.Events[^1].Code)));
            foreach (var run in both) Equal(CfdRunState.Completed, run.Result.CurrentState);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>The wall sample that the velocity sampling reads its boxes from.</summary>
    private static void UseFixtureWallSample(string caseDir)
    {
        string fixture = StudioAnalysisTests.WriteFixtureCase();
        try
        {
            string to = Path.Combine(caseDir, "postProcessing", "wingSurface", "500");
            if (Directory.Exists(to)) Directory.Delete(to, recursive: true);
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(Path.Combine(fixture, "postProcessing", "wingSurface", "500"))) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
        finally { Directory.Delete(fixture, recursive: true); }
    }

    private static void LastLineFails()
    {
        foreach (bool clean in new[] { true, false })
        {
            string root = NewRoot();
            try
            {
                using var session = CfdRunPipelineTests.OpenDefault();
                var fake = Solver(root);
                int lines = 0;
                var watched = new Watched(fake) { AfterRun = new OrphanScanResult("k", [], ScanFailed: !clean) };
                var outcome = new CfdCasePipelineService(session, watched)
                {
                    RunLogWrite = (stream, line) => { if (++lines > 1) throw new IOException("no space"); CfdRunLogHold.WriteAndFlush(stream, line); }
                }.ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(CfdRunState.Completed, outcome.Run.CurrentState, "the result stands");
                Equal(outcome.Run.RunId, session.ReadCfdLedger().Runs.Single().Run.RunId, "and is in the ledger");
                Equal(CfdRunLogState.Interrupted, CfdRunLog.Read(fake.LastCaseDirectory!).State, "the folder is kept");
                Equal(clean ? "ended-not-written" : "unconfirmed-not-written", session.ReadLocalEvents().Last(e => e.Operation == "cfd.run-log").Outcome, "the failure is reported");
            }
            finally { Directory.Delete(root, recursive: true); }
        }
    }

    /// <summary>A process of this machine that says something and goes on: its words are in the file while it runs, and after it is cut off.</summary>
    private static void OutputArrivesInTheFile()
    {
        string root = NewRoot();
        try
        {
            string file = Path.Combine(root, "log.simpleFoam");
            using var stop = new CancellationTokenSource();
            var env = new Dictionary<string, string> { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")!, ["PATH"] = Environment.SystemDirectory };
            var running = new SystemProcessRunner().RunAsync(new ProcessRunRequest("cmd.exe", ["/c", "echo Time = 1&ping -n 120 127.0.0.1"], root, env, TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(2), file), stop.Token);
            string Now()
            {
                if (!File.Exists(file)) return "";
                using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return reader.ReadToEnd();
            }
            Equal(true, SpinWait.SpinUntil(() => Now().StartsWith("Time = 1", StringComparison.Ordinal), TimeSpan.FromSeconds(20)), "the output is in the file before the process ends");
            Equal(false, running.IsCompleted, "and the process still runs");
            stop.Cancel();
            Equal(true, running.GetAwaiter().GetResult().StandardOutput.StartsWith("Time = 1", StringComparison.Ordinal), "the caller gets it too");

            ProcessRunRequest? seen = null;
            var substrate = new LocalCfdRunSubstrate(root, new RecordingRunner(r => { seen = r; return new ProcessRunResult(0, "", " and the errors", false, false, 1); }), SetupOs.Windows, RouteCatalogue.WslDistroName);
            File.WriteAllText(file, "what arrived");
            substrate.ExecuteStepAsync(new SubstrateStepRequest("k", root, Path.Combine(root, ".home"), CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Solve), CancellationToken.None).GetAwaiter().GetResult();
            Equal(file, seen!.OutputFile, "the solver's log");
            Equal("what arrived and the errors", File.ReadAllText(file), "an output that was lost does not empty the log");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
