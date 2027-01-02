using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>Runs one case of a study on its own substrate, carrying the study's id and the case's index into the run record. Studio passes the
/// controller's run, the command line its own.</summary>
public delegate Task<CfdPipelineOutcome> StudioStudyCaseRunner(ICfdRunSubstrate substrate, Func<AuthoringSession, TypedCaseModel> build,
    string studyId, int caseIndex, IProgress<CfdRunProgress> progress, CancellationToken ct);

/// <summary>Why a queue stopped.</summary>
public enum StudioSweepEnd { Finished, Paused, Stopped, StoppedOnFail, Refused, CaseNotRun }

/// <summary>How a queue ended: the study as it now stands (null when it could not be read), why it stopped, and the reason by name.</summary>
public sealed record StudioSweepRun(StudioStudyView? View, StudioSweepEnd End, string? Code = null, string? Reason = null);

/// <summary>What a surface hears from a queue: a case starting (its progress sink), a case ending, and lines to say (disk, retention, skips).</summary>
public sealed record StudioSweepListener(
    Func<StudioStudyCase, IProgress<StudioPointProgress>?>? Starting = null,
    Func<StudioStudyCase, StudioPointResult, Task>? Ended = null,
    Action<string>? Said = null);

/// <summary>
/// The sweep (proposal step 1, item 25): a study's cases one after another, each a run of the wing case through
/// <see cref="StudioPlanRunner.SolvePointAsync"/> (no second pipeline, no second bundle writer), each on its own run folder, so a finished
/// case loses its folder's protection while the others keep theirs (Ruling 347 item 5, Ruling 348). A queue holds its study's lock for its
/// whole run; it can pause after a case, stop, and resume after a restart. A resumed case starts again from its start (Ruling 347 item 6).
/// </summary>
public static class StudioSweepQueue
{
    /// <summary>At most this many cases without a second confirmation (proposal question 4: about 20 hours).</summary>
    public const int MaxCases = StudioSlashCommandParser.MaxSweepSpeeds;

    /// <summary>
    /// The study of <paramref name="speedsKnots"/> on the open foil's accepted revision: each speed is <paramref name="template"/>'s point at
    /// that speed, made into a plan by <see cref="StudioSolvePlan.From"/>, so every case is held to the speed rule (Ruling 333 D1, Ruling 342)
    /// and a held load finds its angle as a single solve does, once, here. Throws a <see cref="ContractError"/> naming the first case refused.
    /// </summary>
    public static StudioStudyDefinition Define(AuthoringSession session, SimReqDocument template, IReadOnlyList<double> speedsKnots, bool experiment,
        bool stopOnFail, DateTimeOffset now, SquaredTipConsent? squaredTip = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(speedsKnots);
        var speeds = speedsKnots.Distinct().ToArray();
        if (speeds.Length is < 2 or > MaxCases)
            throw new ContractError(StudioStudyCopy.CountCode, StudioSweepCopy.Count(speeds.Length));
        var point = template.Scenarios[0];
        bool held = point.TrimKind != "fixed_alpha";
        double? load = !held ? null : point.TrimValue.Unit == "N" ? point.TrimValue.Value : point.TrimValue.Value * GoalStateVersion.StandardGravity;
        var cases = new List<StudioStudyCase>(speeds.Length);
        StudioSolvePlan? first = null;
        for (int i = 0; i < speeds.Length; i++)
        {
            var plan = StudioSolvePlan.From(session, template with { Scenarios = [point with { Speed = new FoilReqQty(speeds[i], "kn") }] }, experiment);
            first ??= plan;
            var op = plan.Points[0].Op;
            var sweepCase = new SweepCase(i, "", string.Create(CultureInfo.InvariantCulture, $"{speeds[i]:0.#} kn"), op.Speed, op.HRef, op.Datum, op.PAtm,
                held ? null : op.AlphaDeg, load);
            // The secant of StudioSolvePlan.Point: two steps of two lattice solves, inside the angles Studio runs.
            var solved = held ? new SolvedAlphaRecord(op.AlphaDeg, StudioSolvePlan.MinHoldAlphaDeg, StudioSolvePlan.MaxHoldAlphaDeg, 2, 4, SolvedAlphaBasis) : null;
            cases.Add(new StudioStudyCase(sweepCase with { CaseKey = SweepRecords.CaseKey(sweepCase) }, solved, plan.Model(session, plan.Points[0]).ComputeCaseKey()));
        }
        return new StudioStudyDefinition(StudioStudyDefinition.CurrentSchema, Guid.NewGuid().ToString("D"), now, StudioStudyDefinition.SpeedSweep,
            new SweepDesignRef(first!.AcceptedId, first.SurfaceHash), first.Water, first.HalfSpanMeters, first.Stations, experiment, stopOnFail, cases, squaredTip);
    }

    /// <summary>How a held load's angle was found: the lattice secant Studio's plan uses.</summary>
    public const string SolvedAlphaBasis = "studio-lattice-secant";

    /// <summary>
    /// Confirms and runs a new study: the disk is checked before anything is written, then the study is committed under its lock and run.
    /// </summary>
    public static async Task<StudioSweepRun> StartAsync(StudioStudyStore store, StudioStudyDefinition definition, AuthoringSession session,
        ICfdRunSubstrateFactory factory, StudioStudyCaseRunner run, StudioSweepListener? listener = null, Func<string, long?>? freeBytes = null,
        TimeProvider? clock = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(definition);
        var (disk, isShort) = StudioStudyDisk.Check(definition.Cases, definition.Water, (freeBytes ?? StudioStudyDisk.FreeBytes)(store.RunsRoot));
        if (isShort) return new StudioSweepRun(null, StudioSweepEnd.Refused, StudioStudyCopy.DiskCode, disk);
        using var hold = store.Create(definition, (clock ?? TimeProvider.System).GetUtcNow());
        return await RunAsync(hold, session, factory, run, listener, freeBytes, clock, ct).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);
    }

    /// <summary>Takes the study's lock and runs it on; refused by name when another queue holds it or there is no such study.</summary>
    public static async Task<StudioSweepRun> ResumeAsync(StudioStudyStore store, string studyId, AuthoringSession session, ICfdRunSubstrateFactory factory,
        StudioStudyCaseRunner run, StudioSweepListener? listener = null, Func<string, long?>? freeBytes = null, TimeProvider? clock = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        using var hold = store.TryHold(studyId);
        if (hold is null) return new StudioSweepRun(null, StudioSweepEnd.Refused, StudioStudyCopy.BusyCode, StudioStudyCopy.Busy);
        StudioStudyRecord? study;
        try { study = store.Read(studyId); }
        catch (ContractError damaged) { return new StudioSweepRun(null, StudioSweepEnd.Refused, damaged.Code, damaged.Reason); }
        if (study is null) return new StudioSweepRun(null, StudioSweepEnd.Refused, StudioStudyCopy.NoneCode, StudioSweepCopy.NoStudy);
        return await RunAsync(hold, session, factory, run, listener, freeBytes, clock, ct).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);
    }

    /// <summary>
    /// Runs the held study's cases that have no result, in order. First: the marks are brought in line with the ledger; an attempt a restart
    /// left is ended (after the orphan scan finds no solver still on it); a case another study already solved with a flow bundle is reused;
    /// the disk the rest need is checked against the disk free. Ends when every case has a result, at a pause, at a stop, at a failed case
    /// when the study stops on one, or when a case could not become a run.
    /// </summary>
    public static async Task<StudioSweepRun> RunAsync(StudioStudyHold hold, AuthoringSession session, ICfdRunSubstrateFactory factory,
        StudioStudyCaseRunner run, StudioSweepListener? listener = null, Func<string, long?>? freeBytes = null, TimeProvider? clock = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(run);
        clock ??= TimeProvider.System;
        listener ??= new StudioSweepListener();
        freeBytes ??= StudioStudyDisk.FreeBytes;
        string root = hold.Store.RunsRoot, studyId = hold.StudyId;
        StudioStudyView view;
        try { view = hold.View(); }
        catch (ContractError damaged) { return new StudioSweepRun(null, StudioSweepEnd.Refused, damaged.Code, damaged.Reason); }
        var def = view.Definition;
        if (session.CurrentAcceptedId is null || session.Snapshot().SurfaceHash != def.DesignRef.SurfaceHash)
            return new StudioSweepRun(view, StudioSweepEnd.Refused, StudioStudyCopy.ChangedCode, StudioSweepCopy.FoilChanged);

        StudioStudyMark.Reconcile(root, view);
        CfdSubstrateChoice? choice = null;
        var left = view.Running.ToArray();
        if (left.Length > 0)
        {
            // Ruling 348 (b): a case left by a restart is ended only when no solver still writes to it. The scan matches the run key, so the same
            // case solving for another study refuses too.
            if (Choose(factory, ref choice) is { } refused) return refused with { View = view };
            foreach (var c in left)
            {
                var scan = await choice!.Substrate!.ScanOrphansAsync(c.Case.RunKey, ct).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);
                if (!scan.Clean) return new StudioSweepRun(view, StudioSweepEnd.Refused, StudioStudyCopy.SolverLiveCode, StudioSweepCopy.SolverLive(c.Case, scan));
            }
            foreach (var c in left)
            {
                var a = c.Selected!;
                hold.Append(AttemptFact(clock, c.Case.Index, a.Attempt.AttemptIndex, a.Attempt.AttemptId, SweepAttemptState.Cancelled, StudioStudyCopy.RestartCode,
                    StudioSweepCopy.Interrupted(a.Attempt.AttemptIndex + 1), a.RunFolder));
                if (a.RunFolder is { } folder) StudioStudyMark.Write(Path.Combine(root, folder), studyId, c.Case.Index, finished: true);
            }
            listener.Said?.Invoke(StudioSweepCopy.Restarting(left.Length));
            view = hold.View();
        }
        if (view.PauseRequested || view.StopRequested) hold.Append(new StudioStudyFact(0, StudioStudyFactKind.Resumed, clock.GetUtcNow()));

        // Skip-done: another study's converged run of the same run key is this case's result.
        foreach (var c in hold.View().Cases.Where(c => !c.Done))
            if (hold.Store.FindConverged(c.Case.RunKey, studyId) is { } found)
            {
                hold.Append(new StudioStudyFact(0, StudioStudyFactKind.Reused, clock.GetUtcNow(), c.Case.Index, (c.Selected?.Attempt.AttemptIndex ?? 0) + 1,
                    Guid.NewGuid().ToString("D"), SweepAttemptState.Completed, RunFolder: found.Attempt.RunFolder, Run: found.Attempt.Run,
                    RunContentHash: found.Source.ContentHash, FlowBundle: found.Attempt.FlowBundle, From: found.Source));
                listener.Said?.Invoke(StudioSweepCopy.Reused(c.Case, found.Source.StudyId));
            }

        var plan = def.Plan(session.Snapshot().AcceptedId);
        bool first = true;
        while (hold.View() is { Next: { } next } now)
        {
            hold.TakePauseRequest(clock.GetUtcNow());
            if (hold.View().PauseRequested) return new StudioSweepRun(hold.View(), StudioSweepEnd.Paused);
            if (ct.IsCancellationRequested)
            {
                hold.Append(new StudioStudyFact(0, StudioStudyFactKind.StopRequested, clock.GetUtcNow()));
                return new StudioSweepRun(hold.View(), StudioSweepEnd.Stopped);
            }
            // The disk before each case: short before the first refuses; short later pauses, so the finished cases stand and a resume goes on.
            var (disk, isShort) = StudioStudyDisk.Check(now.Cases.Where(c => !c.Done).Select(c => c.Case).ToArray(), def.Water, freeBytes(root));
            if (isShort && first) return new StudioSweepRun(now, StudioSweepEnd.Refused, StudioStudyCopy.DiskCode, disk);
            if (isShort)
            {
                hold.Append(new StudioStudyFact(0, StudioStudyFactKind.PauseRequested, clock.GetUtcNow(), Code: StudioStudyCopy.DiskCode, Reason: disk));
                return new StudioSweepRun(hold.View(), StudioSweepEnd.Paused, StudioStudyCopy.DiskCode, disk);
            }
            if (first) listener.Said?.Invoke(disk);
            first = false;

            if (Choose(factory, ref choice) is { } refusal) return refusal with { View = hold.View() };
            var substrate = choice!.Substrate!;
            if (choice.RetentionNote is { Length: > 0 } trimmed) listener.Said?.Invoke(trimmed);
            choice = null;   // one run folder per case

            var c = next.Case;
            int attempt = (next.Selected?.Attempt.AttemptIndex ?? 0) + 1;
            string attemptId = Guid.NewGuid().ToString("D");
            hold.Append(AttemptFact(clock, c.Index, attempt, attemptId, SweepAttemptState.Running, null, null, null));
            string? runFolder = null;
            var heard = listener.Starting?.Invoke(c);
            var tap = new Tap(progress =>
            {
                // Staged: the folder goes in the ledger, then its mark, before its mesh. Retention keeps it whole until the attempt ends.
                if (runFolder is null && progress.Now.CaseDirectory is { } dir && StudioStudyMark.RunFolderOf(dir, root) is { } folder)
                {
                    runFolder = folder;
                    hold.Append(AttemptFact(clock, c.Index, attempt, attemptId, SweepAttemptState.Running, null, "staged", Path.GetFileName(folder)));
                    StudioStudyMark.Write(folder, studyId, c.Index, finished: false);
                }
                heard?.Report(progress);
            });
            var result = await StudioPlanRunner.SolvePointAsync(plan, c.Index,
                (build, progress, token) => run(substrate, s => SameCase(build(s), c), studyId, c.Index, progress, token), tap, ct)
                .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);

            string? folderName = runFolder is null ? null : Path.GetFileName(runFolder);
            var ran = result.Outcome?.Run;
            if (result.Cancelled) hold.Append(new StudioStudyFact(0, StudioStudyFactKind.StopRequested, clock.GetUtcNow()));
            var (state, code, reason) = result switch
            {
                { Cancelled: true } => (SweepAttemptState.Cancelled, (string?)null, (string?)"stopped"),
                { Outcome.Run: { } refusedRun } when refusedRun.Events[^1].Code == WingShapeRule.RefusalCode => (SweepAttemptState.Failed, WingShapeRule.RefusalCode, refusedRun.Events[^1].Reason),
                { Outcome: not null } => (SweepAttemptState.Completed, null, null),
                _ => (SweepAttemptState.Failed, StudioStudyCopy.ChangedCode, result.Error)
            };
            hold.Append(AttemptFact(clock, c.Index, attempt, attemptId, state, code, reason, folderName) with
            {
                Run = ran,
                RunContentHash = ran is null ? null : CfdRunRecords.ContentHash(ran),
                FlowBundle = result.FlowPath is { } flow ? Path.GetRelativePath(root, flow) : null
            });
            // After the fact, which is on the disk: a stop between the two leaves the folder kept.
            if (runFolder is not null) StudioStudyMark.Write(runFolder, studyId, c.Index, finished: true);
            if (listener.Ended is { } ended) await ended(c, result).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);

            if (result.Cancelled) return new StudioSweepRun(hold.View(), StudioSweepEnd.Stopped);
            // Every case has the same wing, so the next would be refused too.
            if (code == WingShapeRule.RefusalCode) return new StudioSweepRun(hold.View(), StudioSweepEnd.CaseNotRun, code, reason);
            if (result.Outcome is null) return new StudioSweepRun(hold.View(), StudioSweepEnd.CaseNotRun, StudioStudyCopy.ChangedCode, result.Error);
            if (def.StopOnFail && !result.Converged) return new StudioSweepRun(hold.View(), StudioSweepEnd.StoppedOnFail);
        }
        return new StudioSweepRun(hold.View(), StudioSweepEnd.Finished);
    }

    private static StudioStudyFact AttemptFact(TimeProvider clock, int caseIndex, int attempt, string attemptId, SweepAttemptState state, string? code,
        string? reason, string? runFolder) =>
        new(0, StudioStudyFactKind.Attempt, clock.GetUtcNow(), caseIndex, attempt, attemptId, state, code, reason, runFolder);

    /// <summary>A substrate for the next case, made once and kept until used; the refusal by name when there is none.</summary>
    private static StudioSweepRun? Choose(ICfdRunSubstrateFactory factory, ref CfdSubstrateChoice? choice)
    {
        try { choice ??= factory.Create(); }
        catch (ContractError refusal) { return new StudioSweepRun(null, StudioSweepEnd.Refused, refusal.Code, refusal.Reason ?? refusal.Message); }
        return choice.Qualified ? null : new StudioSweepRun(null, StudioSweepEnd.Refused, "STU-SOLVER-UNAVAILABLE", StudioSweepCopy.SolverNotReady(choice.Refusal));
    }

    /// <summary>The case built now must be the case confirmed: a mesh or limit changed since by a newer build is another case, refused by name.</summary>
    private static TypedCaseModel SameCase(TypedCaseModel model, StudioStudyCase c) =>
        model.ComputeCaseKey() == c.RunKey ? model : throw new ContractError(StudioStudyCopy.ChangedCode, StudioSweepCopy.CaseChanged);

    private sealed class Tap(Action<StudioPointProgress> heard) : IProgress<StudioPointProgress>
    {
        public void Report(StudioPointProgress value) => heard(value);
    }
}

/// <summary>The words of a sweep (COPY-1257 onward).</summary>
public static class StudioSweepCopy
{
    public static string Count(int cases) => string.Create(CultureInfo.InvariantCulture,
        $"A sweep runs 2 to {StudioSweepQueue.MaxCases} speeds; this one has {cases}. For example: /solve sweep --speeds 10..30/5 --hold 90kg"); // COPY-1257

    public const string NoStudy = "There is no unfinished sweep to go on with. Start one with /solve sweep."; // COPY-1258

    public const string FoilChanged = "This sweep was set up for another version of the foil. Open that version to go on with it, or start a new sweep with /solve sweep."; // COPY-1259

    public const string CaseChanged = "This point can no longer be built as it was set up: the mesh or the stop limits have changed since. Start a new sweep with /solve sweep."; // COPY-1260

    public static string SolverNotReady(CfdSubstrateRefusal? why) => $"This computer's solver is not ready ({why}). Run solver-setup first."; // COPY-1261

    private static string How(StudioStudyDefinition s) => s.Cases[0] switch
    {
        { SolvedAlpha: not null, Case.TargetLoadN: { } n } => string.Create(CultureInfo.InvariantCulture, $"holding {n / GoalStateVersion.StandardGravity:0.#} kg"),
        var c => string.Create(CultureInfo.InvariantCulture, $"at {c.AlphaDeg:0.0}°")
    };

    /// <summary>What a confirmed sweep says before its first point: its id, speeds, angle or load, the rule on a failed point, and the time.</summary>
    public static string Started(StudioStudyDefinition s) => string.Create(CultureInfo.InvariantCulture,
        $"Sweep {StudioStudyCopy.Short(s.StudyId)}: {s.Cases.Count} speeds ({string.Join(", ", s.Cases.Select(c => c.SpeedKnots.ToString("0.#", CultureInfo.InvariantCulture)))} kn) {How(s)}, one after another, about {s.Cases.Count * StudioSolvePlan.EstimatedMinutesPerPoint / 60.0:0.#} hours. {(s.StopOnFail ? "A point that does not converge ends the sweep." : "A point that does not converge is shown as a gap, and the sweep goes on.")} Type /solve pause to stop after a point, /solve resume to go on later."); // COPY-1276

    public static string Resuming(StudioStudyView v) => string.Create(CultureInfo.InvariantCulture,
        $"Sweep {StudioStudyCopy.Short(v.Definition.StudyId)} goes on: {v.DoneCount} of {v.Cases.Count} points have a result. A point that had started begins again from its start."); // COPY-1277

    public static string PauseAsked(StudioStudyDefinition s) =>
        $"Pause asked: sweep {StudioStudyCopy.Short(s.StudyId)} stops after the point it is solving. Type /solve resume to go on."; // COPY-1278

    public static string Status(StudioStudyView v) => string.Create(CultureInfo.InvariantCulture,
        $"Sweep {StudioStudyCopy.Short(v.Definition.StudyId)}: {v.DoneCount} of {v.Cases.Count} points have a result{(v.Finished ? "." : v.PauseRequested ? ", paused." : v.StopRequested ? ", stopped." : ".")}"); // COPY-1279

    /// <summary>How a queue ended, in one line.</summary>
    public static string Ended(StudioStudyView v, StudioSweepRun ran)
    {
        int converged = v.Cases.Count(c => c.Converged);
        string head = string.Create(CultureInfo.InvariantCulture, $"Sweep {StudioStudyCopy.Short(v.Definition.StudyId)}: {converged} of {v.Cases.Count} points passed the convergence check");
        return ran.End switch
        {
            StudioSweepEnd.Finished => head + ".", // COPY-1280
            StudioSweepEnd.Paused when ran.Code == StudioStudyCopy.DiskCode => head + ". Paused: " + ran.Reason, // COPY-1281
            StudioSweepEnd.Paused => head + ". Paused; type /solve resume to go on.", // COPY-1282
            StudioSweepEnd.Stopped => head + ". Stopped; the point that was solving has no result. Type /solve resume to go on.", // COPY-1283
            StudioSweepEnd.StoppedOnFail => head + ". Ended at a point that did not converge, as set up (--on-fail stop).", // COPY-1284
            _ => head + ". Ended: a point could not start. " + ran.Reason // COPY-1285
        };
    }

    /// <summary>The finished points as a table, one line each, ordered by speed: the run's window means, or the gap and its reason.</summary>
    public static IReadOnlyList<string> Table(StudioStudyView v) => [.. v.Curve().Select(p => p.Gap is null
        ? string.Create(CultureInfo.InvariantCulture, $"  {p.SpeedKnots,5:0.#} kn  {p.AlphaDeg,5:0.00}°  Cl {p.Cl:0.0000}  Cd {p.Cd:0.00000}  L/D {p.LiftOverDrag:0.0}{p.Qualification}") // COPY-1286
        : string.Create(CultureInfo.InvariantCulture, $"  {p.SpeedKnots,5:0.#} kn  {p.AlphaDeg,5:0.00}°  no point: {p.Gap}"))]; // COPY-1287

    /// <summary>What the speed curve shows: how many speeds it has points for, and what a gap is.</summary>
    public static string CurveNote(StudioStudyView v, int drawn) => drawn == 0
        ? "No point of this sweep has passed the convergence check yet, so there is no curve." // COPY-1288
        : string.Create(CultureInfo.InvariantCulture,
            $"L/D by speed: {drawn} of {v.Cases.Count} speeds have a point that passed the convergence check. A gap marks a speed with no point; the run stream says why.") // COPY-1289
            + string.Concat(v.Curve().SelectMany(p => p.Qualification.Split(" · ", StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal).Select(q => " " + q + "."));

    public static string Reused(StudioStudyCase c, string fromStudy) => string.Create(CultureInfo.InvariantCulture,
        $"{c.SpeedKnots:0.#} kn at {c.AlphaDeg:0.0}° already has a result that passed the convergence check, from sweep {StudioStudyCopy.Short(fromStudy)}: it is used, not run again."); // COPY-1262

    public static string Restarting(int cases) => string.Create(CultureInfo.InvariantCulture,
        $"{(cases == 1 ? "A point" : $"{cases} points")} stopped before {(cases == 1 ? "it" : "they")} ended: {(cases == 1 ? "it starts" : "they start")} again from the beginning."); // COPY-1263

    public static string Interrupted(int replacedBy) => string.Create(CultureInfo.InvariantCulture,
        $"interrupted with no result; replaced by attempt {replacedBy}"); // COPY-1266

    /// <summary>The scan reports process ids only (its result has no command line), so the message names the ids and what to do.</summary>
    public static string SolverLive(StudioStudyCase c, OrphanScanResult scan) => scan.ScanFailed
        ? string.Create(CultureInfo.InvariantCulture, $"Not resumed: it could not be checked whether a solver is still running {c.SpeedKnots:0.#} kn. Check that no solve is running, then type /solve resume.") // COPY-1267
        : string.Create(CultureInfo.InvariantCulture, $"Not resumed: a solver is still running {c.SpeedKnots:0.#} kn (process {string.Join(", ", scan.SurvivingPids)} in the solver's Linux). Wait for it to end, or stop it with /solve stop where it was started."); // COPY-1268
}
