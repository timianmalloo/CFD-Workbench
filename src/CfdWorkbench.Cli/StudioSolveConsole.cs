using System.Globalization;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Cli;

/// <summary>Water and depth flags read by the shared parser. Null means the command left that answer unstated (FR-172).</summary>
internal sealed record ConsoleSolveOptions(bool? Fresh = null, double? WaterTempC = null, double? DepthMeters = null,
    bool ProjectKind = false, bool ProjectTemperature = false);

/// <summary>What one console <c>/solve</c> did: the receipt the command line prints, and what ended (null when nothing ran).</summary>
internal sealed record StudioSolveStep(StudioCommandOutcome Outcome, object? Report, bool AllConverged, string? RetentionNote = null, string? Assumed = null);

/// <summary>
/// <c>/solve</c> on the command line (<c>studio cmd</c>): the same setup, plan and runner Studio uses. The setup is made by
/// <see cref="StudioOrchestrator"/> from the stated points, the plan by <see cref="StudioSolvePlan"/> (its speed rule included), and a
/// confirmed plan is solved by <see cref="StudioPlanRunner"/>, which also writes each converged run's flow bundle. This file adds the
/// command line's own parts only: the answers a command line states as flags, and the lines it prints. A batch keeps its setup from
/// one <c>/solve</c> to the next, so <c>/solve --points 15kn@3deg</c> then <c>/solve confirm</c> runs what the first one set up.
/// </summary>
internal sealed class StudioSolveConsole
{
    private StudioSimReqDraft? draft;

    /// <summary>The flags supplied for the draft, before console defaults filled its missing answers.</summary>
    private ConsoleSolveOptions draftOptions = new();

    /// <summary>Make the substrate factory a checks injects; null is the product's own, which stages under the product runs root.</summary>
    internal static ICfdRunSubstrateFactory? SubstrateFactory { get; set; }

    /// <summary>
    /// Parses one command line with the shared parser, which reads <c>--water salt|fresh</c>, <c>--water-temp &lt;C&gt;</c> and
    /// <c>--depth &lt;length&gt;</c> for the window and the console alike (FR-172); <paramref name="options"/> carries what it read.
    /// </summary>
    public static StudioCommandParseResult Parse(string raw, out ConsoleSolveOptions options)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var parsed = StudioSlashCommandParser.Parse(raw);
        options = parsed.Command is StudioSlashCommand.Solve s ? new ConsoleSolveOptions(s.Fresh, s.WaterTempC, s.DepthMeters) : new ConsoleSolveOptions();
        return parsed;
    }

    /// <summary>FR-171: a point whose forces stand while its velocity sample failed, said once with its repair (Studio says the same).</summary>
    // assume: solving the point again retakes the sample (a new run of the case ends with the sampling step again); confirmed when a
    // repeated live run samples; if wrong, only this repair sentence changes.
    internal static string SampleFailedLine(string reason) =>
        $"Forces kept; the velocity sample failed: {reason} The force result above stands. To get the flow pictures, solve this point again."; // COPY-1724

    public async Task<StudioSolveStep> RunAsync(AuthoringSession session, StudioSlashCommand.Solve solve, ConsoleSolveOptions options, TextWriter live, bool print, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(solve);
        if (solve.Action == "stop")
            return Done("Nothing to stop: the command line solves in the foreground, and Ctrl+C stops it."); // COPY-1153
        if (solve.Action == "pause") return Pause();
        if (session.CurrentAcceptedId is null)
            return Refuse("DOC-EMPTY", "Open or seed a foil before configuring a simulation.");
        if (solve.Action == "sweep") return await SweepAsync(session, solve, options, live, print, ct).ConfigureAwait(false);
        if (solve.Action == "resume") return await ResumeAsync(session, live, print, ct).ConfigureAwait(false);
        if (solve.Action == "status" && draft is null && Store().ReadAll() is [.., var newest]) return Status(StudioStudyView.Of(newest));

        var snapshot = session.Snapshot();
        var (step, stated) = Setup(session, snapshot, solve, options);
        var water = StudioSolvePlan.TryWater(step.Draft.WaterKind, step.Draft.WaterTemp);
        if (StudioSolvePlan.FirstSpeedRefusal(step.Draft.Speeds, step.Draft.Trims, step.Draft.Experiment, water) is { } refused)
            return Refuse(StudioSolvePlan.SpeedCode, refused);
        draft = step.Draft;
        draftOptions = stated;

        if (step.Document is null && step.NextQuestion is null)
            return Refuse(step.Findings.FirstOrDefault()?.Code ?? "STU-SIMREQ-INCOMPLETE", step.Findings.FirstOrDefault()?.Message ?? "The simulation setup could not be made.");
        if (step.Document is null)
            return solve.Action == "status"
                ? Done($"Simulation setup awaiting {step.MissingSlot ?? "details"}: {step.NextQuestion}")
                : Refuse("STU-SIMREQ-INCOMPLETE", step.NextQuestion + " For example: /solve confirm --points 15kn@3deg"); // COPY-1155
        if (step.Findings.FirstOrDefault(f => f.Severity == "error") is { } finding)
            return Refuse(finding.Code, finding.Message);

        int points = step.Document.Scenarios.Count;
        string notes = string.Join(" ", step.Notes ?? []);
        string? echo = StudioSolvePlan.WaterEcho(options.Fresh, options.WaterTempC, options.DepthMeters);
        string? assumed = Assumptions(stated);
        if (solve.Action != "confirm")
        {
            string ready = $"Simulation setup ready: {points} point{(points == 1 ? "" : "s")}. Type /solve confirm to run it."; // COPY-1154
            return Done(string.Join(" ", new[] { ready, echo, assumed, notes }.Where(t => !string.IsNullOrEmpty(t))), assumed);
        }
        if (print && echo is not null) live.WriteLine(echo);
        return await ConfirmAsync(session, step.Document, step.Draft.Experiment, assumed, live, print, Consent(session, solve), ct).ConfigureAwait(false);
    }

    /// <summary>A confirmation can finish the batch's setup with just the water or depth flags. Only a new setup takes defaults.</summary>
    private (StudioSimReqGrillStep Step, ConsoleSolveOptions Stated) Setup(AuthoringSession session, SessionView snapshot, StudioSlashCommand.Solve solve, ConsoleSolveOptions options)
    {
        bool restated = solve.Points is not null || solve.PointCount is not null || solve.PressureArm is not null
            || (solve.Action != "confirm" && solve.HasStatedWater());
        if (draft is { } kept && kept.SurfaceHash == snapshot.SurfaceHash && !restated)
        {
            if (solve.Experiment && !kept.Experiment) kept = StudioOrchestrator.WithExperiment(kept).Draft;
            var stated = new ConsoleSolveOptions(options.Fresh ?? draftOptions.Fresh, options.WaterTempC ?? draftOptions.WaterTempC,
                options.DepthMeters ?? draftOptions.DepthMeters, options.Fresh is null && draftOptions.ProjectKind,
                options.WaterTempC is null && draftOptions.ProjectTemperature);
            string? answer = StudioSolvePlan.WaterAnswer(options.Fresh, options.WaterTempC, options.DepthMeters);
            return (StudioOrchestrator.AnswerSimReq(kept, answer ?? ""), stated);
        }

        var first = StudioOrchestrator.StartSimReqGrill($"r{session.RevisionOf(snapshot.AcceptedId).Ordinal}", snapshot.SurfaceHash, solve.PointCount, solve.PressureArm, solve.Experiment, solve.Points);
        var project = OperatingPoints.ProjectWater(session);
        options = options with
        {
            ProjectKind = options.Fresh is null && project.SalinityGPerKg.HasValue,
            ProjectTemperature = options.WaterTempC is null && project.TemperatureC.HasValue,
            Fresh = options.Fresh ?? (project.SalinityGPerKg.HasValue ? project.SalinityGPerKg == 0 : null),
            WaterTempC = options.WaterTempC ?? project.TemperatureC
        };
        // assume: when neither command nor project supplies a field, use salt water at 15 C and leave depth unknown.
        // Confirm with the Owner's ruling on console defaults. A different ruling changes the fallback and its receipt.
        return (StudioOrchestrator.AnswerSimReq(first.Draft,
            StudioSolvePlan.WaterAnswer(options.Fresh ?? false, options.WaterTempC ?? OperatingPoints.DefaultTemperatureC, options.DepthMeters, depthUnknownWhenUnstated: true)!), options);
    }

    private static string? Assumptions(ConsoleSolveOptions options)
    {
        var assumes = new List<string>(2);
        if (options.Fresh is null || options.WaterTempC is null)
            assumes.Add((options.Fresh is null, options.WaterTempC is null) switch
            {
                (true, true) => string.Create(CultureInfo.InvariantCulture, $"salt water at {OperatingPoints.DefaultTemperatureC:0.#} C"),
                (true, false) => "salt water",
                _ => string.Create(CultureInfo.InvariantCulture, $"a water temperature of {OperatingPoints.DefaultTemperatureC:0.#} C"),
            });
        if (options.DepthMeters is null) assumes.Add("depth unknown");
        string? note = assumes.Count == 0 ? null : "Assumed because it was not stated: " + string.Join("; ", assumes) + "."; // COPY-1158
        if (!options.ProjectKind && !options.ProjectTemperature) return note;
        string source = options.ProjectKind && options.ProjectTemperature ? "kind and temperature" : options.ProjectKind ? "kind" : "temperature";
        string water = StudioSolvePlan.WaterAnswer(options.Fresh ?? false, options.WaterTempC ?? OperatingPoints.DefaultTemperatureC, null)!;
        return $"Using {water} ({source} from the project)." + (note is null ? "" : " " + note);
    }

    private async Task<StudioSolveStep> ConfirmAsync(AuthoringSession session, SimReqDocument doc, bool experiment, string? assumed, TextWriter live, bool print, SquaredTipConsent? squaredTip, CancellationToken ct)
    {
        StudioSolvePlan plan;
        try { plan = await Task.Run(() => StudioSolvePlan.From(session, doc, experiment), ct).ConfigureAwait(false); }
        catch (ContractError refusal) { return Refuse(refusal.Code, refusal.Reason ?? refusal.Message); }

        CfdSubstrateChoice choice;
        try { choice = (SubstrateFactory ?? new LocalCfdRunSubstrateFactory()).Create(); }
        catch (ContractError refusal) { return Refuse(refusal.Code, refusal.Reason ?? refusal.Message); }
        if (!choice.Qualified)
            return Refuse("STU-SOLVER-UNAVAILABLE", $"This computer's solver is not ready ({choice.Refusal}). Run solver-setup first."); // COPY-1156

        // The call-out and the checked-on note are said before the first point starts, as Studio says them before it confirms.
        if (print)
        {
            if (assumed is not null) await live.WriteLineAsync(assumed).ConfigureAwait(false);
            await live.WriteLineAsync(plan.CheckedOn()).ConfigureAwait(false);
            if (choice.RetentionNote is { } trimmed) await live.WriteLineAsync(trimmed).ConfigureAwait(false);
        }

        var lines = new Printer(live, print, plan);
        var results = await StudioPlanRunner.RunAsync(plan,
            async (build, progress, token) =>
            {
                var model = await Task.Run(() => build(session), CancellationToken.None).ConfigureAwait(false);
                return await CfdCaseRun.ExecuteAsync(session, choice.Substrate!, model, null, progress, token, squaredTip: squaredTip).ConfigureAwait(false);
            },
            lines.Starting, lines.EndedAsync, ct, choice.Substrate!.RunsRoot).ConfigureAwait(false);

        bool all = results.Count == plan.Points.Count && results.All(r => r.Converged);
        int converged = results.Count(r => r.Converged);
        string summary = string.Create(CultureInfo.InvariantCulture, $"Solve ended: {converged} of {plan.Points.Count} point{(plan.Points.Count == 1 ? "" : "s")} passed the convergence check; each point's line says what was checked."); // COPY-1159
        var report = results.Select(r =>
        {
            var run = r.Outcome?.Run;
            string? wall = run is null ? null : MeshCards.WallFailure(run);
            var card = run is null ? null : CfdRunClass.Of(run, null).Card;
            return new
            {
                index = r.Index,
                label = Label(plan, r.Index),
                runId = r.RunId,
                state = run?.CurrentState.ToString(),
                convergedLabel = r.Outcome?.ConvergedLabel,
                meshGatePassed = run is { IsSu2: false } ? run.MeshGate?.Passed : null,
                code = run?.Events[^1].Code ?? (wall is not null ? "MESH-GATE-FAIL" : null),
                reason = wall ?? run?.Events[^1].Reason ?? r.Error,
                notes = run is null ? null : MeshCardCopy.Notes(run),
                card = card?.Parts.Select(p => new { title = p.Title, text = p.Text }).ToArray(),
                stopped = r.Stopped,
                storedFrom = r.StoredFrom,
                flowPath = r.FlowPath,
                flowError = r.FlowError
            };
        }).ToArray();
        return new StudioSolveStep(new StudioCommandOutcome(true, false, "solve-confirm", summary, plan.AcceptedId, plan.SurfaceHash), report, all, choice.RetentionNote, assumed);
    }

    /// <summary>Make the runs root a check injects (the studies live in it); null is the product's own root, where the default factory stages.</summary>
    internal static string? RunsRoot { get; set; }

    /// <summary>Make the disk-free reading a check injects; null reads the runs root's drive.</summary>
    internal static Func<string, long?>? FreeBytes { get; set; }

    private static StudioStudyStore Store() => new(RunsRoot ?? LocalCfdRunSubstrateFactory.DefaultRunsRoot());

    /// <summary>
    /// <c>/solve sweep</c>: the setup of its first speed made as for <c>/solve</c> (the water and depth flags, and what was assumed), then a
    /// study of every speed (<see cref="StudioSweepQueue.Define"/>, each speed held to the speed rule), confirmed and run by the queue in the
    /// foreground. Ctrl+C stops the point that is solving; <c>/solve resume</c> goes on later.
    /// </summary>
    private async Task<StudioSolveStep> SweepAsync(AuthoringSession session, StudioSlashCommand.Solve solve, ConsoleSolveOptions options, TextWriter live, bool print,
        CancellationToken ct)
    {
        var (step, stated) = Setup(session, session.Snapshot(), solve with { Points = [solve.Points![0]], PointCount = 1 }, options);
        var water = StudioSolvePlan.TryWater(step.Draft.WaterKind, step.Draft.WaterTemp);
        if (StudioSolvePlan.FirstSpeedRefusal(step.Draft.Speeds, step.Draft.Trims, step.Draft.Experiment, water) is { } refused)
            return Refuse(StudioSolvePlan.SpeedCode, refused);
        if (step.Document is null)
            return Refuse(step.Findings.FirstOrDefault()?.Code ?? "STU-SIMREQ-INCOMPLETE", step.NextQuestion ?? step.Findings.FirstOrDefault()?.Message ?? "The simulation setup could not be made.");
        if (step.Findings.FirstOrDefault(f => f.Severity == "error") is { } finding)
            return Refuse(finding.Code, finding.Message);
        var factory = SubstrateFactory ?? new LocalCfdRunSubstrateFactory();
        if (factory.Qualify() is { } notReady)
            return Refuse("STU-SOLVER-UNAVAILABLE", $"This computer's solver is not ready ({notReady}). Run solver-setup first."); // COPY-1156

        // The wing is the same in every case, so it is asked about before the study is written.
        var consent = Consent(session, solve);
        var shape = await Task.Run(() => CfdCaseRun.TipShape(session), ct).ConfigureAwait(false);
        if (WingShapeRule.SolveRefusal(session.Snapshot().SurfaceHash, shape, consent) is { } unasked) return Refuse(WingShapeRule.RefusalCode, unasked);

        StudioStudyDefinition study;
        var knots = solve.Points!.Select(p => p.Speed.TryToMps(out double mps) ? mps / DisciplinePresets.KnotsToMps : double.NaN).ToArray();
        try { study = await Task.Run(() => StudioSweepQueue.Define(session, step.Document, knots, solve.Experiment, solve.StopOnFail, DateTimeOffset.UtcNow, consent), ct).ConfigureAwait(false); }
        catch (ContractError refusal) { return Refuse(refusal.Code, refusal.Reason ?? refusal.Message); }

        var plan = study.Plan();
        if (print)
        {
            if (Assumptions(stated) is { } assumed) await live.WriteLineAsync(assumed).ConfigureAwait(false);
            await live.WriteLineAsync(StudioSweepCopy.Started(study)).ConfigureAwait(false);
            await live.WriteLineAsync(plan.CheckedOn()).ConfigureAwait(false);
        }
        var lines = new Printer(live, print, plan);
        var ran = await StudioSweepQueue.StartAsync(Store(), study, session, factory, Runner(session, study.SquaredTip), Listener(lines), FreeBytes, null, ct).ConfigureAwait(false);
        return await EndedAsync(ran, study, live, print).ConfigureAwait(false);
    }

    /// <summary><c>/solve resume</c>: the newest unfinished sweep goes on with its first point that has no result, from that point's start.</summary>
    private async Task<StudioSolveStep> ResumeAsync(AuthoringSession session, TextWriter live, bool print, CancellationToken ct)
    {
        var store = Store();
        if (store.NewestUnfinished() is not { } newest) return Refuse(StudioStudyCopy.NoneCode, StudioSweepCopy.NoStudy);
        var study = newest.Definition;
        var factory = SubstrateFactory ?? new LocalCfdRunSubstrateFactory();
        if (print) await live.WriteLineAsync(StudioSweepCopy.Resuming(StudioStudyView.Of(newest))).ConfigureAwait(false);
        var lines = new Printer(live, print, study.Plan());
        var ran = await StudioSweepQueue.ResumeAsync(store, study.StudyId, session, factory, Runner(session, study.SquaredTip), Listener(lines), FreeBytes, null, ct).ConfigureAwait(false);
        return await EndedAsync(ran, study, live, print).ConfigureAwait(false);
    }

    /// <summary><c>/solve pause</c>: asks the queue running the newest unfinished sweep, in another console or window, to stop after its point.</summary>
    private static StudioSolveStep Pause()
    {
        var store = Store();
        if (store.NewestUnfinished() is not { } newest) return Refuse(StudioStudyCopy.NoneCode, StudioSweepCopy.NoStudy);
        store.RequestPause(newest.Definition.StudyId);
        return Done(StudioSweepCopy.PauseAsked(newest.Definition));
    }

    private static StudioSolveStep Status(StudioStudyView view) =>
        new(new StudioCommandOutcome(true, false, "solve", StudioSweepCopy.Status(view), RequestedLens: "Sim"), Report(view, null), true);

    /// <summary>What the command agreed to: the open wing, at the distance that was typed.</summary>
    private static SquaredTipConsent? Consent(AuthoringSession session, StudioSlashCommand.Solve solve) =>
        solve.SquaredTipMillimetres is { } mm ? new SquaredTipConsent(session.Snapshot().SurfaceHash, mm / 1000) : null;

    /// <summary>Each case runs through the case run every surface uses, carrying the study's id and the case's index into its record.</summary>
    private static StudioStudyCaseRunner Runner(AuthoringSession session, SquaredTipConsent? squaredTip) => async (substrate, build, studyId, caseIndex, progress, token) =>
    {
        var model = await Task.Run(() => build(session), CancellationToken.None).ConfigureAwait(false);
        return await CfdCaseRun.ExecuteAsync(session, substrate, model, null, progress, token, studyId, caseIndex, squaredTip).ConfigureAwait(false);
    };

    private static StudioSweepListener Listener(Printer lines) => new(
        c => lines.Starting(c.Index),
        async (_, result) => await lines.EndedAsync(result).ConfigureAwait(false),
        lines.Say);

    private static async Task<StudioSolveStep> EndedAsync(StudioSweepRun ran, StudioStudyDefinition study, TextWriter live, bool print)
    {
        if (ran is { End: StudioSweepEnd.Refused } or { View: null })
            return Refuse(ran.Code ?? StudioStudyCopy.NoneCode, ran.Reason ?? StudioSweepCopy.NoStudy);
        var view = ran.View!;
        if (print)
            foreach (string line in StudioSweepCopy.Table(view))
                await live.WriteLineAsync(line).ConfigureAwait(false);
        string summary = StudioSweepCopy.Ended(view, ran);
        bool all = view.Finished && view.Cases.All(c => c.Converged);
        return new StudioSolveStep(new StudioCommandOutcome(true, false, "solve-sweep", summary, study.DesignRef.AcceptedId, study.DesignRef.SurfaceHash), Report(view, ran), all);
    }

    /// <summary>The JSON a sweep prints with <c>--json</c>: the study, how the queue ended, each case and the curve (derived on this read).</summary>
    private static object Report(StudioStudyView view, StudioSweepRun? ran) => new
    {
        studyId = view.Definition.StudyId,
        end = ran?.End.ToString(),
        code = ran?.Code,
        reason = ran?.Reason,
        done = view.DoneCount,
        total = view.Cases.Count,
        finished = view.Finished,
        cases = view.Cases.Select(c =>
        {
            var run = c.Selected is { Run: { } r, Intact: true } ? r : null;
            return new
            {
                index = c.Case.Index,
                speedKnots = c.Case.SpeedKnots,
                alphaDeg = c.Case.AlphaDeg,
                runKey = c.Case.RunKey,
                state = c.State.ToString(),
                attempts = c.Attempts.Count,
                runId = c.Selected?.Run?.RunId,
                convergedLabel = run is null ? null : StudioStudyView.ConvergedLabel(run),
                meshGatePassed = run is { IsSu2: false } ? run.MeshGate?.Passed : null,
                reason = run is null ? null : MeshCards.WallFailure(run),
                reusedFrom = c.Selected?.From?.StudyId,
                flowBundle = c.Selected?.FlowBundle
            };
        }).ToArray(),
        curve = view.Curve()
    };

    private static string Label(StudioSolvePlan plan, int index) =>
        string.Create(CultureInfo.InvariantCulture, $"Point {index + 1} of {plan.Points.Count}: {plan.Points[index].SpeedKnots:0.#} kn at {plan.Points[index].Op.AlphaDeg:0.0} deg");

    private static StudioSolveStep Done(string receipt, string? assumed = null) => new(new StudioCommandOutcome(true, false, "solve", receipt, RequestedLens: "Sim"), null, true, null, assumed);

    private static StudioSolveStep Refuse(string code, string reason) =>
        new(new StudioCommandOutcome(false, false, "solve", $"Error {code}: {reason}", RefusalCode: code), null, false);

    /// <summary>Prints a point's stage and iterations as it solves, and how it ended: the Converged label, or the refusal by its name.</summary>
    private sealed class Printer(TextWriter live, bool print, StudioSolvePlan plan)
    {
        private readonly object gate = new();
        private CfdRunState? stage;
        private int lastIteration = int.MinValue;
        private const int IterationStep = 100;

        private int sampledMinute = -1;

        public IProgress<StudioPointProgress>? Starting(int index)
        {
            (stage, lastIteration, sampledMinute) = (null, int.MinValue, -1);
            Write(Label(plan, index));
            return new Sink(this);
        }

        public Task<bool> EndedAsync(StudioPointResult result)
        {
            if (result.StoredFrom is { } made)
                Write(string.Create(CultureInfo.InvariantCulture, $"  Stored result of the run of {made.UtcDateTime:yyyy-MM-dd HH:mm} UTC: this point was solved before, so nothing was solved.")); // COPY-2036
            if (result.Outcome is { } outcome)
            {
                var last = outcome.Run.Events[^1];
                string state = CfdRunProjection.StateDisplay(outcome.Run);
                if (outcome.Run.IsSu2) Write("  " + state);
                else if (outcome.ConvergedLabel is { } label) Write($"  {label}");
                else
                {
                    string reason = !string.IsNullOrWhiteSpace(last.Reason) && !state.Contains(last.Reason, StringComparison.Ordinal)
                        ? " " + last.Reason : "";
                    Write($"  Did not pass the convergence check: {state} ({last.Code}){reason}"); // COPY-1660
                }
                foreach (string note in MeshCardCopy.Notes(outcome.Run).Where(_ => outcome.ConvergedLabel is null && outcome.Run.Events.Any(e => e.State == CfdRunState.Solving))) Write("  " + note);
                foreach (var (title, text) in CfdRunClass.Of(outcome.Run, null).Card?.Parts ?? []) Write($"  {title}: {text}");
            }
            else if (result.Stopped) Write("  Stopped before this point became a run.");
            else Write("  Not run: " + result.Error);
            if (result.FlowPath is { } path) Write("  Flow bundle: " + path);
            // FR-171: the force result and the velocity sample end apart, and a failed sample is said once, with its repair.
            if (result.Outcome?.FlowSample is { Succeeded: false } sample) Write("  " + SampleFailedLine(sample.Failure!));
            else if (result.FlowError is { } why) Write("  Flow not read: " + why);
            return Task.FromResult(true);
        }

        public void Say(string line) => Write(line);

        private void Write(string line)
        {
            if (!print) return;
            lock (gate) live.WriteLine(line);
        }

        private void Heard(CfdRunProgress now)
        {
            lock (gate)
            {
                // FR-171: the sampling phase is said at its start and once a minute after, never as the run's end.
                if (now.SamplingElapsed is { } sampling)
                {
                    stage = now.State;
                    if ((int)sampling.TotalMinutes > sampledMinute)
                    {
                        sampledMinute = (int)sampling.TotalMinutes;
                        Write("  " + now.SamplingText);
                    }
                    return;
                }
                if (stage != now.State)
                {
                    stage = now.State;
                    Write("  " + CfdRunStateMachine.DisplayString(now.State));
                }
                if (now.Iteration is { } iteration && iteration >= lastIteration + IterationStep)
                {
                    lastIteration = iteration;
                    Write(string.Create(CultureInfo.InvariantCulture, $"  iteration {iteration} of at most {now.MaxIterations}: Cl {now.Cl:0.0000}, Cd {now.Cd:0.00000}"));
                }
            }
        }

        private sealed class Sink(Printer owner) : IProgress<StudioPointProgress>
        {
            public void Report(StudioPointProgress value) => owner.Heard(value.Now);
        }
    }
}
