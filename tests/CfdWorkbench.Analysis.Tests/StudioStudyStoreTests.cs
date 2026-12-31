using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// The study record of a 3D sweep (item 25) as the Data &amp; Persistence lens set it: one runner per study, the torn-line rule, sequence 0 as
/// the commit point, a pause request dropped when the lock is taken, marks brought in line with the ledger, and no resume over a live solver.
/// The queue end to end, over stub substrates and a second process, is in the Cli harness (StudioSweepCliTests).
/// </summary>
internal static class StudioStudyStoreTests
{
    public static void Register(Action<string, Action> check)
    {
        check("StudioStudy_TornLastLine_NotWritten_CutBeforeTheNextAppend", TornLastLine);
        check("StudioStudy_BadLineBeforeTheLast_RefusedByName_NothingGuessed", BadMiddleLine);
        check("StudioStudy_SequenceZeroIsTheCommitPoint_UncommittedRemoved_WrongHashRefused", CommitPoint);
        check("StudioStudy_OneHolderAtATime_StalePauseRequestDroppedWhenTheLockIsTaken", OneHolderAndStalePause);
        check("StudioStudy_MarksReconciledFromTheLedger_Idempotent_RunningFolderKept", ReconcileMarks);
        check("StudioStudy_ResumeOverALiveSolver_RefusedByNameWithItsProcess_WritesNothing", LiveSolverRefused);
        check("StudioStudy_SweepGrammar_SpeedsAndOneTrim_RefusalsByName", Grammar);
        check("StudioStudy_EverySweepLine_PassesTheLab01ClaimLint", CopyLint);
    }

    private static string NewRoot() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-study-" + Guid.NewGuid().ToString("N"))).FullName;

    private static void Must(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    /// <summary>A two-case study of <paramref name="surfaceHash"/>, written by hand: the store's rules do not need a solve.</summary>
    internal static StudioStudyDefinition Definition(string surfaceHash = "ab")
    {
        var water = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);
        StudioStudyCase Case(int i, double knots)
        {
            var c = new SweepCase(i, "", $"{knots} kn", knots * DisciplinePresets.KnotsToMps, 0.45, DisciplinePresets.RootLeadingEdgeDatum,
                DisciplinePresets.StandardAtmospherePa, 3.0, null);
            return new StudioStudyCase(c with { CaseKey = SweepRecords.CaseKey(c) }, null, new string((char)('a' + i), 64));
        }
        return new StudioStudyDefinition(StudioStudyDefinition.CurrentSchema, Guid.NewGuid().ToString("D"), DateTimeOffset.UnixEpoch,
            StudioStudyDefinition.SpeedSweep, new SweepDesignRef(Guid.NewGuid().ToString("D"), surfaceHash), water, 0.4, [], false, false, [Case(0, 12), Case(1, 16)]);
    }

    private static string FactsPath(StudioStudyStore store, string id) => Path.Combine(store.StudiesFolder, id, StudioStudyStore.FactsFile);

    private static StudioStudyFact Resumed => new(0, StudioStudyFactKind.Resumed, DateTimeOffset.UnixEpoch);

    private static void TornLastLine()
    {
        var store = new StudioStudyStore(NewRoot());
        var def = Definition();
        using var hold = store.Create(def, DateTimeOffset.UnixEpoch);
        hold.Append(Resumed);
        string path = FactsPath(store, def.StudyId);
        foreach (string torn in new[] { "{\"seq\":2,\"kind\":\"Resu", "not json at all\n" })
        {
            File.AppendAllText(path, torn);
            var read = store.Read(def.StudyId)!;
            Must(read.Facts.Count == 2, $"a torn last line ({torn.Trim()}) is not written: {read.Facts.Count} facts");
            var written = hold.Append(new StudioStudyFact(0, StudioStudyFactKind.PauseRequested, DateTimeOffset.UnixEpoch));
            Must(written.Seq == 2, "the next fact takes the torn line's number");
            string text = File.ReadAllText(path);
            Must(!text.Contains(torn, StringComparison.Ordinal) && text.EndsWith('\n') && text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 3,
                "the torn line was cut before the append: " + text);
            Must(store.Read(def.StudyId)!.Facts[2].Kind == StudioStudyFactKind.PauseRequested, "the appended fact reads back");
            // Back to two facts for the next shape.
            File.WriteAllText(path, string.Join("", text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(l => l + "\n")));
        }
    }

    private static void BadMiddleLine()
    {
        var store = new StudioStudyStore(NewRoot());
        var def = Definition();
        using (var hold = store.Create(def, DateTimeOffset.UnixEpoch))
        {
            hold.Append(Resumed);
            hold.Append(Resumed);
        }
        string path = FactsPath(store, def.StudyId);
        var lines = File.ReadAllText(path).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        File.WriteAllText(path, lines[0] + "\n" + "{\"seq\":1,\"kind\":\"Resu\n" + lines[2] + "\n", new UTF8Encoding(false));
        try
        {
            store.Read(def.StudyId);
            Must(false, "a bad line before the last was read");
        }
        catch (ContractError e) { Must(e.Code == StudioStudyCopy.DamagedCode, "refused as damaged: " + e.Code); }
        Must(store.ReadAll().Count == 0, "a damaged study is no other study's source");
        using var again = store.TryHold(def.StudyId)!;
        try
        {
            again.Append(Resumed);
            Must(false, "a damaged ledger took an append");
        }
        catch (ContractError e) { Must(e.Code == StudioStudyCopy.DamagedCode, "an append to a damaged ledger is refused: " + e.Code); }
        Must(File.ReadAllText(path).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 3, "nothing was written to it");
    }

    private static void CommitPoint()
    {
        var store = new StudioStudyStore(NewRoot());
        // A confirm that stopped after study.json and before sequence 0 left no study: it is not read, and it is removed.
        var lost = Definition();
        string lostFolder = Directory.CreateDirectory(Path.Combine(store.StudiesFolder, lost.StudyId)).FullName;
        File.WriteAllText(Path.Combine(lostFolder, StudioStudyStore.DefinitionFile), "{}");
        Must(store.Read(lost.StudyId) is null, "a study.json without sequence 0 is not a study");
        Must(store.ReadAll().Count == 0 && Directory.Exists(lostFolder), "a read lists no study and removes nothing");

        // Sequence 0 with study.json changed after it, or gone: refused by name.
        var def = Definition();
        store.Create(def, DateTimeOffset.UnixEpoch).Dispose();
        Must(!Directory.Exists(lostFolder), "the next new study removes the uncommitted folder when nobody holds it");
        Must(store.Read(def.StudyId) is { Facts: [{ Kind: StudioStudyFactKind.Confirmed }] }, "a committed study reads with its confirmed fact");
        string json = Path.Combine(store.StudiesFolder, def.StudyId, StudioStudyStore.DefinitionFile);
        File.WriteAllText(json, File.ReadAllText(json).Replace("\"stopOnFail\":false", "\"stopOnFail\":true", StringComparison.Ordinal));
        foreach (bool gone in new[] { false, true })
        {
            if (gone) File.Delete(json);
            try
            {
                store.Read(def.StudyId);
                Must(false, gone ? "a missing study.json was read" : "a changed study.json was read");
            }
            catch (ContractError e) { Must(e.Code == StudioStudyCopy.DamagedCode, "refused as damaged: " + e.Code); }
        }
        Must(!File.Exists(json + ".tmp"), "no temporary definition is left behind");
    }

    private static void OneHolderAndStalePause()
    {
        var store = new StudioStudyStore(NewRoot());
        var def = Definition();
        using (var hold = store.Create(def, DateTimeOffset.UnixEpoch))
        {
            Must(store.TryHold(def.StudyId) is null, "a second holder is refused while the first holds the study");
            store.RequestPause(def.StudyId);
            Must(hold.TakePauseRequest(DateTimeOffset.UnixEpoch) && hold.View().PauseRequested, "the holder takes a request as a fact");
            hold.Append(Resumed);
        }
        // A request written while nobody holds the study is not for the next queue.
        store.RequestPause(def.StudyId);
        using var next = store.TryHold(def.StudyId);
        Must(next is not null, "the lock is free once its holder has gone");
        Must(!File.Exists(Path.Combine(store.StudiesFolder, def.StudyId + StudioStudyStore.PauseSuffix)) && !next!.TakePauseRequest(DateTimeOffset.UnixEpoch)
            && !next.View().PauseRequested, "taking the lock dropped the stale request");
    }

    private static void ReconcileMarks()
    {
        string root = NewRoot();
        var store = new StudioStudyStore(root);
        var def = Definition();
        using var hold = store.Create(def, DateTimeOffset.UnixEpoch);
        string ended = Directory.CreateDirectory(Path.Combine(root, "20261216T000000Z-0000000a")).FullName;
        string running = Directory.CreateDirectory(Path.Combine(root, "20261216T000100Z-0000000b")).FullName;
        StudioStudyMark.Write(ended, def.StudyId, 0, finished: false);
        StudioStudyMark.Write(running, def.StudyId, 1, finished: false);
        StudioStudyFact Attempt(int i, SweepAttemptState state, string folder) =>
            new(0, StudioStudyFactKind.Attempt, DateTimeOffset.UnixEpoch, i, 1, $"0000000{i}-0000-4000-8000-000000000000", state, RunFolder: Path.GetFileName(folder));
        hold.Append(Attempt(0, SweepAttemptState.Running, ended));
        hold.Append(Attempt(0, SweepAttemptState.Failed, ended));
        hold.Append(Attempt(1, SweepAttemptState.Running, running));
        var turned = StudioStudyMark.Reconcile(root, hold.View());
        Must(turned.SequenceEqual([Path.GetFileName(ended)]), "the folder whose attempt ended is marked finished: " + string.Join(",", turned));
        Must(StudioStudyMark.Read(ended) is { Finished: true } && StudioStudyMark.Read(running) is { Finished: false }, "the running attempt's folder stays kept");
        Must(StudioStudyMark.Reconcile(root, hold.View()).Count == 0, "a second pass changes nothing");
    }

    private static void LiveSolverRefused()
    {
        string root = NewRoot();
        var store = new StudioStudyStore(root);
        using var session = CfdRunPipelineTests.OpenDefault();
        var def = Definition(session.Snapshot().SurfaceHash);
        string folder = Directory.CreateDirectory(Path.Combine(root, "20261216T000000Z-0000000c")).FullName;
        using (var hold = store.Create(def, DateTimeOffset.UnixEpoch))
        {
            hold.Append(new StudioStudyFact(0, StudioStudyFactKind.Attempt, DateTimeOffset.UnixEpoch, 0, 1, "00000000-0000-4000-8000-000000000001",
                SweepAttemptState.Running, RunFolder: Path.GetFileName(folder)));
        }
        StudioStudyMark.Write(folder, def.StudyId, 0, finished: false);
        int facts = store.Read(def.StudyId)!.Facts.Count;
        var factory = new OneSubstrate(new LiveSolver([4242]));
        var ran = StudioSweepQueue.ResumeAsync(store, def.StudyId, session, factory, (_, _, _, _, _, _) => throw new InvalidOperationException("nothing may run"),
            freeBytes: _ => 1L << 40).GetAwaiter().GetResult();
        Must(ran is { End: StudioSweepEnd.Refused, Code: StudioStudyCopy.SolverLiveCode } && ran.Reason!.Contains("process 4242", StringComparison.Ordinal),
            $"refused by name with the process: {ran.End} {ran.Code} {ran.Reason}");
        Must(store.Read(def.StudyId)!.Facts.Count == facts && StudioStudyMark.Read(folder) is { Finished: false }, "nothing was appended and the folder is still kept");

        var failed = StudioSweepQueue.ResumeAsync(store, def.StudyId, session, new OneSubstrate(new LiveSolver([], scanFailed: true)),
            (_, _, _, _, _, _) => throw new InvalidOperationException("nothing may run"), freeBytes: _ => 1L << 40).GetAwaiter().GetResult();
        Must(failed is { End: StudioSweepEnd.Refused, Code: StudioStudyCopy.SolverLiveCode }, "a scan that could not run refuses too: " + failed.Reason);
    }

    private static void Grammar()
    {
        StudioSlashCommand.Solve Parse(string text) => StudioSlashCommandParser.Parse(text) is { IsValid: true, Command: StudioSlashCommand.Solve s }
            ? s : throw new InvalidOperationException("did not parse: " + text);
        var held = Parse("/solve sweep --speeds 10..30/5 --hold 90kg");
        Must(held is { Action: "sweep", StopOnFail: false, Points.Count: 5 } && held.Points.Select(p => p.Speed.Value).SequenceEqual([10.0, 15, 20, 25, 30])
            && held.Points.All(p => p is { TrimKind: "hold_load", Trim: { Value: 90, Unit: "kg" }, Speed.Unit: "kn" }), "a range with a held load");
        var fixedAngle = Parse("/solve sweep --speeds 12,16kn --angle 3deg --on-fail stop --experiment");
        Must(fixedAngle is { StopOnFail: true, Experiment: true, Points.Count: 2 } && fixedAngle.Points.All(p => p is { TrimKind: "fixed_alpha", Trim.Value: 3 }), "a list at a fixed angle");
        Must(Parse("/solve pause").Action == "pause" && Parse("/solve resume").Action == "resume", "pause and resume");
        foreach (string bad in new[]
        {
            "/solve sweep --speeds 10..30/5", "/solve sweep --hold 90kg", "/solve sweep --speeds 10..30/1 --hold 90kg", "/solve sweep --speeds 10 --hold 90kg",
            "/solve sweep --speeds 10,10 --hold 90kg", "/solve sweep --speeds 30..10/5 --hold 90kg", "/solve sweep --speeds 10,15 --hold 3deg",
            "/solve sweep --speeds 10,15 --hold 90kg --angle 3deg", "/solve sweep --speeds 10,15 --hold 90kg --on-fail maybe", "/solve --speeds 10,15",
            "/solve confirm --hold 90kg", "/solve sweep --points 15kn@3deg --hold 90kg"
        })
            Must(!StudioSlashCommandParser.Parse(bad).IsValid, "refused: " + bad);
    }

    /// <summary>
    /// The console prints the sweep's lines and the window's stream lints them: every line is held to LAB-01 here, so a claim word such as an
    /// unqualified "converged" fails in the Analysis harness and not only when a window shows it.
    /// </summary>
    private static void CopyLint()
    {
        var store = new StudioStudyStore(NewRoot());
        var def = Definition();
        using var hold = store.Create(def, DateTimeOffset.UnixEpoch);
        var v = hold.View();
        var c = def.Cases[0];
        var lines = new List<string>
        {
            StudioSweepCopy.Count(13), StudioSweepCopy.NoStudy, StudioSweepCopy.FoilChanged, StudioSweepCopy.CaseChanged, StudioSweepCopy.SolverNotReady(null),
            StudioSweepCopy.Started(def), StudioSweepCopy.Started(def with { StopOnFail = true }), StudioSweepCopy.Resuming(v), StudioSweepCopy.PauseAsked(def),
            StudioSweepCopy.Status(v), StudioSweepCopy.CurveNote(v, 0), StudioSweepCopy.CurveNote(v, 1), StudioSweepCopy.Reused(c, def.StudyId),
            StudioSweepCopy.Restarting(1), StudioSweepCopy.Restarting(2), StudioSweepCopy.Interrupted(2),
            StudioSweepCopy.SolverLive(c, new OrphanScanResult(c.RunKey, [4242], false)), StudioSweepCopy.SolverLive(c, new OrphanScanResult(c.RunKey, [], true)),
            StudioStudyCopy.Damaged(def.StudyId), StudioStudyCopy.GapNotConverged, StudioStudyCopy.GapRunning, StudioStudyCopy.GapNotRun, StudioStudyCopy.GapDamaged,
            StudioStudyCopy.Busy, StudioStudyCopy.DiskEnough(5, 20L << 30, 40L << 30), StudioStudyCopy.DiskShort(5, 20L << 30, 10L << 30), StudioStudyCopy.DiskUnknown(5, 20L << 30),
        };
        foreach (var end in Enum.GetValues<StudioSweepEnd>())
            lines.Add(StudioSweepCopy.Ended(v, new StudioSweepRun(v, end, end == StudioSweepEnd.Paused ? StudioStudyCopy.DiskCode : null, "the reason")));
        lines.Add(StudioSweepCopy.Ended(v, new StudioSweepRun(v, StudioSweepEnd.Paused)));
        lines.AddRange(StudioSweepCopy.Table(v));
        foreach (string line in lines)
        {
            var lint = CfdWorkbench.Core.Assistant.Lab01CopyLint.CheckText(line);
            Must(lint.Passed, $"LAB-01 ({string.Join(", ", lint.Violations.Select(x => x.Snippet))}): {line}");
        }
    }

    private sealed class OneSubstrate(ICfdRunSubstrate substrate) : ICfdRunSubstrateFactory
    {
        public CfdSubstrateRefusal? Qualify() => null;
        public CfdSubstrateChoice Create() => new(substrate, "stub-distro", null);
    }

    /// <summary>A solver whose orphan scan finds a process on the run key (or cannot scan); nothing else may be called.</summary>
    private sealed class LiveSolver(IReadOnlyList<int> pids, bool scanFailed = false) : ICfdRunSubstrate
    {
        public string? DistroName => "fake-distro";
        public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => Task.FromResult(new OrphanScanResult(runKey, pids, scanFailed));
        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) => throw new NotSupportedException();
        public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) => throw new NotSupportedException();
    }
}
