using System.Globalization;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// Item 25 in the window: <c>/solve sweep</c> sets up its first speed with the same questions as <c>/solve</c>, and its confirm runs every
/// speed through the study queue the console uses (StudioSweepQueue), each point shown as it solves like a point of a plan. <c>/solve pause</c>
/// stops after the point solving, <c>/solve resume</c> goes on with the newest unfinished sweep, <c>/solve stop</c> stops at once. The study
/// lives beside the run folders (<see cref="WorkbenchController.FlowRunsRoot"/>), so a sweep started in a console can be resumed here.
/// </summary>
public sealed partial class StudioWorkspaceView
{
    /// <summary>A <c>/solve sweep</c> whose setup is being asked: its speeds and its rule on a point that does not converge.</summary>
    private sealed record PendingSweep(IReadOnlyList<double> Knots, bool StopOnFail, string SurfaceHash);

    private PendingSweep? pendingSweep;

    /// <summary>The study this window's queue runs, while it runs.</summary>
    private string? sweepRunning;

    /// <summary>The last sweep shown, for the speed curve (derived from its ledger on each read).</summary>
    public StudioStudyView? SweepShown { get; private set; }

    /// <summary>The rule of the sweep being asked: true stops at a point that does not converge, null when no sweep is being asked.</summary>
    public bool? SweepStopsOnFail => pendingSweep?.StopOnFail;

    private StudioStudyStore SweepStore() => new(controller!.FlowRunsRoot);

    /// <summary><c>/solve sweep|pause|resume</c>, and <c>/solve status</c> when there is a sweep and nothing else to say; null: not a sweep's.</summary>
    private StudioCommandOutcome? ExecuteSweepCommand(StudioSlashCommand.Solve solve)
    {
        if (solve.Action == "pause")
        {
            if (controller is null) return new StudioCommandOutcome(false, false, "solve", StudioSweepCopy.NoStudy, RefusalCode: StudioStudyCopy.NoneCode);
            var store = SweepStore();
            var study = sweepRunning is { } id ? store.Read(id) : store.NewestUnfinished();
            if (study is null) return new StudioCommandOutcome(false, false, "solve", StudioSweepCopy.NoStudy, RefusalCode: StudioStudyCopy.NoneCode);
            store.RequestPause(study.Definition.StudyId);
            return new StudioCommandOutcome(true, false, "solve", StudioSweepCopy.PauseAsked(study.Definition), RequestedLens: "Sim");
        }
        if (solve.Action == "resume")
        {
            if (IsSolveRunning || confirmingSolve || controller is { CfdRunInProgress: true })
                return new StudioCommandOutcome(false, false, "solve", StudioCopy.SolveAlreadyRunning, RefusalCode: "STU-SOLVE-BUSY");
            if (controller?.Inspection is null || SweepStore().NewestUnfinished() is not { } newest)
                return new StudioCommandOutcome(false, false, "solve", StudioSweepCopy.NoStudy, RefusalCode: StudioStudyCopy.NoneCode);
            var view = StudioStudyView.Of(newest);
            var open = controller.ActiveSession;
            var factory = controller.CfdSubstrateFactory;
            string studyId = newest.Definition.StudyId;
            BeginSidePaneRun();
            ActiveSolve = RunSweepAsync(newest.Definition, open,
                (listener, ct) => StudioSweepQueue.ResumeAsync(SweepStore(), studyId, open, factory, SweepCaseRunner(newest.Definition.SquaredTip), listener, null, null, ct));
            return new StudioCommandOutcome(true, false, "solve", StudioSweepCopy.Resuming(view), RequestedLens: "Sim");
        }
        // Nothing solving here: an unfinished sweep is what there is to go on with; a finished one only when no setup is being asked.
        if (solve.Action == "status" && !IsSolveRunning && !IsLiveRunActive && controller is not null
            && (SweepStore().NewestUnfinished() ?? (activeSimReqStep is null ? SweepStore().ReadAll().LastOrDefault() : null)) is { } last)
        {
            return new StudioCommandOutcome(true, false, "solve", StudioSweepCopy.Status(StudioStudyView.Of(last)), RequestedLens: "Sim");
        }
        // Any other /solve sets up a plan, not a sweep: a sweep being asked is dropped. /solve sweep asks its first speed's setup.
        pendingSweep = solve.Action == "sweep"
            ? new PendingSweep([.. solve.Points!.Select(p => p.Speed.TryToMps(out double mps) ? mps / DisciplinePresets.KnotsToMps : double.NaN)], solve.StopOnFail,
                controller?.Inspection?.Authored.Binding.SurfaceHash ?? "")
            : solve.Action is "status" or "stop" ? pendingSweep : null;
        return null;
    }

    /// <summary>The confirm of a <c>/solve sweep</c> setup: the study is made from the setup and the speeds, then run.</summary>
    private async Task<StudioCommandOutcome> ConfirmSweepAsync(SimReqDocument doc, PendingSweep sweep, SquaredTipConsent? squaredTip)
    {
        var open = controller!.ActiveSession;
        bool experiment = activeSimReqStep!.Draft.Experiment;
        StudioStudyDefinition study;
        confirmingSolve = true;
        try
        {
            // One plan per speed, each through the speed rule; a held load finds its angle with the lattice, so off the window's thread.
            study = await Task.Run(() => StudioSweepQueue.Define(open, doc, sweep.Knots, experiment, sweep.StopOnFail, DateTimeOffset.UtcNow, squaredTip));
            if (!ReferenceEquals(open, controller.ActiveSession))
                return FailSimReqConfirm(StudioCopy.SolveFoilChanged, StudioSolvePlan.ChangedCode);
        }
        catch (ContractError ex) { return FailSimReqConfirm(ex.Reason ?? ex.Message, ex.Code); }
        finally { confirmingSolve = false; }

        pendingSweep = null;
        string receipt = StudioSweepCopy.Started(study);
        AppendStreamEntry("sim-confirm", "/solve confirm", receipt);
        var factory = controller.CfdSubstrateFactory;
        BeginSidePaneRun();
        ActiveSolve = RunSweepAsync(study, open,
            (listener, ct) => StudioSweepQueue.StartAsync(SweepStore(), study, open, factory, SweepCaseRunner(study.SquaredTip), listener, null, null, ct));
        RefreshAllSurfaces();
        OnStatusReported?.Invoke(new StatusReport(receipt));
        var outcome = new StudioCommandOutcome(true, false, "solve-confirm", receipt, AcceptedId: study.DesignRef.AcceptedId, SurfaceHash: study.DesignRef.SurfaceHash);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    /// <summary>Each case runs through the controller's run, as a plan's point does, carrying the study's id and the case's index.</summary>
    private StudioStudyCaseRunner SweepCaseRunner(SquaredTipConsent? squaredTip) => (substrate, build, studyId, caseIndex, progress, ct) =>
        controller!.RunCfdCaseAsync(substrate, build, null, progress, ct, studyId, caseIndex, squaredTip);

    /// <summary>Runs a queue, showing each case as a plan's point while it solves, and the speed curve when the queue ends. It never faults.</summary>
    private async Task RunSweepAsync(StudioStudyDefinition study, AuthoringSession open,
        Func<StudioSweepListener, CancellationToken, Task<StudioSweepRun>> queue)
    {
        using var stop = new CancellationTokenSource();
        solveCts = stop;
        sweepRunning = study.StudyId;
        var plan = study.Plan(open.Snapshot().AcceptedId);
        var solved = new List<SolvedPoint>();
        PointRun? current = null;
        solvedPoints = [];
        shownPointNote = null;
        ShowSolvedPoints();
        try
        {
            var listener = new StudioSweepListener(
                c => (current = StartPoint(plan, c.Index, stop.Token)).Progress,
                async (_, result) => await EndPointAsync(plan, result, current!, open, solved, null),
                line => AppendStreamEntry("sweep", "/solve sweep", line));
            StudioSweepRun ran;
            try { ran = await queue(listener, stop.Token); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ContractError)
            {
                ran = new StudioSweepRun(null, StudioSweepEnd.Refused, (ex as ContractError)?.Code ?? "STU-SOLVE-START", (ex as ContractError)?.Reason ?? ex.Message);
            }
            if (ran.View is { } view && ran.End != StudioSweepEnd.Refused)
            {
                AppendStreamEntry("sim-result", "/solve sweep", StudioSweepCopy.Ended(view, ran) + "\n" + string.Join("\n", StudioSweepCopy.Table(view)));
                ShowSweepCurve(view);
            }
            else
            {
                AppendStreamEntry("refusal", "/solve sweep", ran.Reason ?? StudioSweepCopy.NoStudy);
                OnStatusReported?.Invoke(new StatusReport(ran.Reason ?? StudioSweepCopy.NoStudy, ReportKind.Warning));
            }
        }
        finally
        {
            sweepRunning = null;
            solveCts = null;
            SetUxState(UxState == StudioUxState.Running ? StateAfterRun() : UxState);
            RebuildNarrative();
            RefreshAllSurfaces();
        }
    }

    /// <summary>The speed curve: L/D (mean Cl over mean Cd of each converged point) against speed, a gap where a speed has no point.</summary>
    private void ShowSweepCurve(StudioStudyView view)
    {
        SweepShown = view;
        var (points, gaps) = view.Series(p => p.LiftOverDrag);
        // Segments break at a gap: a line is never drawn across a speed that has no point.
        var segments = new List<SweepSeriesSegment>();
        var run = new List<SweepPlotPoint>();
        foreach (var p in view.Curve())
        {
            if (points.FirstOrDefault(q => q.CaseIndex == p.CaseIndex) is { } drawn) run.Add(drawn);
            else if (run.Count > 0) { segments.Add(new SweepSeriesSegment([.. run])); run.Clear(); }
        }
        if (run.Count > 0) segments.Add(new SweepSeriesSegment([.. run]));
        string note = StudioSweepCopy.CurveNote(view, points.Count);
        var series = new SweepCurveSeries("sweep", StudioStudyCopy.Short(view.Definition.StudyId), 0, "", 0, segments, [], [], gaps);
        // simplify: no table rows in the chart's own record, so its arrow keys select nothing; the curve's values are in the Table view's
        // plotted values (item 16) and the run stream (COPY-1286/1287). Upgrade trigger: a sweep results pane with a selectable table.
        SweepCurveChart.Update(new SweepChartData(SweepCurveMetric.LdWing, SweepXAxis.Speed, "L/D", note, "Speed (kn)", "L/D",
            points.Count == 0 ? note : null, [series], [], null), -1);
        SweepCurveEmptyText.IsVisible = false;
        SweepCurveText.IsVisible = SweepCurveChart.IsVisible = true;
        SweepCurveText.Text = note;
        ShowSidePaneChartOnArrival(SidePaneChart.SpeedCurve);
        ShowPlottedValues();
    }

    /// <summary>
    /// FR-170: the points of the study one of whose cases ran <paramref name="shown"/>, in case order, read off the window's thread. Each
    /// point names its own case's run; a point without a converged run or without its flow on disk is a gap, never another run's flow.
    /// Null when no study of this wing has the shown run, or the study has one case.
    /// </summary>
    private static IReadOnlyList<SolvedPoint>? StudyPoints(string runsRoot, string surfaceHash, FlowArtifactBundle shown)
    {
        string runId = shown.Provenance.RunId;
        // Newest first: a later study that reused this run is the one the designer last ran.
        foreach (var record in new StudioStudyStore(runsRoot).ReadAll().Reverse())
        {
            if (record.Definition.DesignRef.SurfaceHash != surfaceHash) continue;
            var view = StudioStudyView.Of(record);
            if (view.Cases.Count < 2 || !view.Cases.Any(c => c.Selected?.Run?.RunId == runId)) continue;
            var plan = record.Definition.Plan();
            return [.. view.Cases.OrderBy(c => c.Case.Index).Select(c => new SolvedPoint(
                c.Case.Index,
                StudioCopy.SolvePoint(plan, c.Case.Index),
                c.Selected?.Run?.RunId ?? "",
                c.Converged,
                c.Selected?.Run?.RunId == runId ? shown : PointFlow(runsRoot, surfaceHash, c)))];
        }
        return null;
    }

    /// <summary>The flow written with a converged case's run, or null: missing, damaged, or not this run's or this wing's.</summary>
    private static FlowArtifactBundle? PointFlow(string runsRoot, string surfaceHash, StudioCaseView point)
    {
        if (point.Selected is not { Converged: true, Run: { } run, FlowBundle: { } bundle }) return null;
        string file = Path.Combine(runsRoot, bundle);
        if (!File.Exists(file)) return null;
        try
        {
            var flow = FlowArtifactExtractor.ReadBundle(file);
            return flow.Provenance.RunId == run.RunId && flow.Provenance.SurfaceHash == surfaceHash ? flow : null;
        }
        catch (Exception ex) when (ex is ContractError or IOException or UnauthorizedAccessException) { return null; }   // a damaged copy is a gap
    }

    /// <summary>A foil change: the last foil's speed curve goes with its run curves.</summary>
    private void ClearSweepCurve()
    {
        SweepShown = null;
        SweepCurveChart.Update(null, -1);
        SweepCurveText.IsVisible = SweepCurveChart.IsVisible = false;
        SweepCurveEmptyText.IsVisible = true;
        ShowPlottedValues();
    }
}
