using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.Studio;

// The local verdict (ST r6, Ruling 424): one function works it out, off the UI thread, for one shape, one brief and the speeds that
// the person stated. A newer shape or brief cancels the older run, and nothing of an older one is shown for it.
public sealed partial class StudioWorkspaceView
{
    private sealed record VerdictRun(string Key, CancellationTokenSource Stop) { public Task Work { get; set; } = Task.CompletedTask; public TaskCompletionSource Ended { get; } = new(); public bool AnotherSpeed { get; set; } }

    private readonly System.Diagnostics.Stopwatch verdictClock = new();
    private DispatcherTimer? verdictTimer;
    private VerdictRun? verdictRun;
    private string? latestVerdictKey;
    private UnitPreferences? narrativeUnits;   // the words of the narrative are in the unit of the setting
    // The revision whose sizing gate waits for the verdict, and with it for the sizing.
    private (string AcceptedId, string SurfaceHash)? sizingWaits;

    /// <summary>True until the verdict and what stands beside it are worked out for the open wing.</summary>
    internal bool IsWorkingOutVerdict => verdictRun is not null;

    /// <summary>The run in hand, for a caller that needs its end; completed when none is.</summary>
    internal Task VerdictWork => verdictRun?.Work ?? Task.CompletedTask;

    /// <summary>The calculation; a check puts one in its place that waits or fails.</summary>
    internal Func<StudioVerdictRequest, Action?, CancellationToken, StudioLocalEvaluation> WorkVerdict { get; set; } = StudioLocalPoint.Work;

    private StudioVerdictRequest? VerdictRequest()
    {
        if (controller?.Inspection is null) return null;
        try
        {
            var snap = controller.ActiveSession.Snapshot();
            if (snap.AcceptedId is null) return null;
            string? seeded = controller.ActiveSession.RecipeStatus().PresetId;
            return new(snap.Source, snap.AcceptedId, activeFoilReq, new(StatedSpeedsKn, StatedSpeedRangeKn, StatedCruiseRangeKn)) 
            {
                SeedPresetId = seeded, Load = TypedLoad(),
                Depth = StandingWingBrief is { } brief ? (brief.DepthM, activeWingRequest?.DepthM is null ? brief.Discipline : null) : null   // the cards of this brief show the same one
            };
        }
        catch (ContractError) { return null; }   // the foil was closed under a queued refresh
    }

    /// <summary>A load that the person typed as a flag. The words of the brief are in its document.</summary>
    private StudioLocalLoad? TypedLoad()
    {
        if (activeWingRequest is not { } request) return null;
        if (request.LoadN is { } newtons) return new(newtons, false);
        double? document = activeFoilReq?.Rider.Find("mass") is { } mass && mass.Quantity.TryToKg(out double kg) ? kg : null;
        return request.MassKg is { } typed && typed != document ? new((typed + (request.KitKg ?? 0)) * GoalStateVersion.StandardGravity, false, typed, request.KitKg is > 0 ? request.KitKg : null) : null;
    }

    private string KeyOf(StudioVerdictRequest request)
    {
        static string Range(CfdWorkbench.Core.WingDesign.WingSpeedRange? range) => range is null ? "-" : FormattableString.Invariant($"{range.LowKn:R}..{range.HighKn:R}");
        return string.Join('|', controller!.Inspection!.Authored.Binding.SurfaceHash, request.Brief is null ? "-" : FoilReq2Serializer.ComputeContentHash(request.Brief),
            string.Join(',', request.Stated.SpeedsKn.Select(v => v.ToString("R", CultureInfo.InvariantCulture))), Range(request.Stated.Range), Range(request.Stated.Cruise),
            request.SeedPresetId ?? "-", request.Load is null ? "-" : FormattableString.Invariant($"{request.Load.Newtons:R}"), FormattableString.Invariant($"{request.Depth}"));
    }

    /// <summary>
    /// The verdict of the open wing for the brief as it stands. What is known is shown at once. Otherwise the older one goes from every
    /// surface, and the new one is worked out off the UI thread; the task ends when the verdict stands, before its screens do.
    /// </summary>
    private Task WorkOutVerdictAsync()
    {
        if (VerdictRequest() is not { } request)
        {
            StopVerdict();
            (latestLocalEval, latestNarrative, latestVerdictKey) = (null, null, null);
            return Task.CompletedTask;
        }
        string key = KeyOf(request);
        if (verdictRun is { } running && running.Key == key) return latestVerdictKey == key ? Task.CompletedTask : running.Work;
        if (latestVerdictKey == key && latestLocalEval is { Screens: not null })
        {
            RebuildNarrative();
            return Task.CompletedTask;
        }
        StopVerdict();
        if (localEvalCache.TryGetValue(key, out var known))
        {
            ShowVerdict(key, known with { AcceptedId = request.AcceptedId });   // the same shape can be another revision, or stand in another project
            RebuildNarrative();
            return Task.CompletedTask;
        }
        (latestLocalEval, latestNarrative, latestVerdictKey) = (null, null, null);
        FlowViewport.StiffnessGhost = null;
        var run = verdictRun = new(key, new CancellationTokenSource());
        verdictClock.Restart();
        verdictTimer ??= new(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => ShowVerdictProgress());
        verdictTimer.Start();
        var stands = new TaskCompletionSource();
        run.Work = stands.Task;
        _ = RunVerdictAsync(run, request, stands);
        ShowVerdictProgress();
        return run.Work;
    }

    /// <summary>The verdict with its flagged speeds and its pressure screen, for a text that is written once and not renewed when they come.</summary>
    private async Task WorkOutWholeVerdictAsync()
    {
        await WorkOutVerdictAsync();
        if (verdictRun is { } run) await run.Ended.Task;
    }

    /// <summary>A brief can change by an answer, a picked option or a command. Whatever changed it, the verdict on the view is of the brief as it stands.</summary>
    private void KeepVerdictCurrent()
    {
        if (executingStudioMutation || (latestLocalEval is null && verdictRun is null) || VerdictRequest() is not { } request) return;
        string key = KeyOf(request);
        if (key != latestVerdictKey && key != verdictRun?.Key) _ = WorkOutVerdictAsync();
    }

    private async Task RunVerdictAsync(VerdictRun run, StudioVerdictRequest request, TaskCompletionSource stands)
    {
        var stop = run.Stop.Token;
        try
        {
            var verdict = await Task.Run(() => WorkVerdict(request, () => run.AnotherSpeed = true, stop), stop);
            if (!ReferenceEquals(verdictRun, run)) return;
            ShowVerdict(run.Key, verdict);
            FinishSizingGate();
            RebuildNarrative();
            RefreshAllSurfaces();
            var screens = Task.Run(() => verdict with { Screens = StudioVerdictScreens.Take(request, verdict, stop) }, stop);
            await InputFirst();
            stands.TrySetResult();
            var whole = await screens;
            if (!ReferenceEquals(verdictRun, run)) return;
            ShowVerdict(run.Key, whole);
            EndVerdict(run);
            RebuildNarrative();
            // The screens change the words and the gates only; the curve, the slice and the flow stand since the verdict.
            curveEvaluation = ReferenceEquals(curveEvaluation, verdict) ? whole : curveEvaluation;
            RefreshProof();
            RefreshActiveSurface();
            await InputFirst();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }   // a newer shape or brief took its place
        catch (ContractError error)
        {
            if (!ReferenceEquals(verdictRun, run)) return;
            EndVerdict(run);
            SetUxState(StudioUxState.Error, error.Reason ?? error.Message);
            RefreshAllSurfaces();
        }
        finally
        {
            if (ReferenceEquals(verdictRun, run)) EndVerdict(run);
            stands.TrySetResult();
            run.Ended.TrySetResult();
            run.Stop.Dispose();
        }
    }

    /// <summary>Who waits for the verdict goes on in the same turn of the window. This ends the turn first, so that a key press comes between.</summary>
    private static async Task InputFirst() => await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

    /// <summary>The time since the run in hand began, for a check that judges only the turns of the window from then on.</summary>
    internal TimeSpan VerdictElapsed => verdictClock.Elapsed;

    private void ShowVerdict(string key, StudioLocalEvaluation verdict)
    {
        // Only a whole verdict is kept: a run can be stopped between the verdict and its screens.
        if (verdict.Screens is not null)
        {
            if (localEvalCache.Count >= 64) localEvalCache.Clear();
            localEvalCache[key] = verdict;
        }
        if (key != latestVerdictKey) assistantVerdictOverride = null;   // a rewritten summary belongs to one shape, brief and speed
        (latestLocalEval, latestVerdictKey) = (verdict, key);
        FlowViewport.StiffnessGhost = verdict.Stiffness;
    }

    private void StopVerdict()
    {
        if (verdictRun is not { } run) return;
        verdictRun = null;
        verdictTimer?.Stop();
        run.Stop.Cancel();
        ShowVerdictProgress();
    }

    private void EndVerdict(VerdictRun run)
    {
        if (!ReferenceEquals(verdictRun, run)) return;
        verdictRun = null;
        verdictTimer?.Stop();
        ShowVerdictProgress();
    }

    /// <summary>The busy mark while no verdict stands. Its text changes only when another speed is in fact being tried.</summary>
    private void ShowVerdictProgress()
    {
        bool working = verdictRun is not null && latestLocalEval is null;
        VerdictBusyPanel.IsVisible = working;
        VerdictBusyBar.IsIndeterminate = working && !OsAccessibility.IsReducedMotion();
        if (working) VerdictBusyText.Text = verdictRun!.AnotherSpeed && verdictClock.Elapsed > TimeSpan.FromSeconds(3) ? StudioVerdictWords.AnotherSpeed : StudioVerdictWords.WorkingOut;
    }

    /// <summary>The sizing gate of the revision that waited: it is written when the sizing exists, and never for a revision that was replaced meanwhile.</summary>
    private void FinishSizingGate()
    {
        if (sizingWaits is not { } waits || controller?.Inspection is not { } inspection || latestLocalEval is not { } local || local.SurfaceHash != waits.SurfaceHash) return;
        sizingWaits = null;
        try
        {
            var session = controller.ActiveSession;
            if (session.ReadStudioSession() is not { } existing || session.CurrentAcceptedId != waits.AcceptedId) return;
            var now = DateTimeOffset.UtcNow;
            if (existing.ProofFacts is { Count: > 0 } prior && prior[^1].UtcTimestamp >= now) now = prior[^1].UtcTimestamp.AddTicks(1);
            var (state, summary) = StudioGateRules.P2(inspection.Geometry.Status == GeometryStatus.Certified, local.Stiffness is not null);
            var fact = new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P2, state, now, summary, AcceptedId: waits.AcceptedId, SurfaceHash: waits.SurfaceHash);
            var next = StudioRecords.FinalizeSession(existing with { ProofFacts = [.. existing.ProofFacts.TakeLast(StudioRecords.MaxProofFacts - 1), fact], ContentHash = "" });
            session.RecordStudioSession(next);
            latestProofState = StudioProofLedger.EvaluateGates(next, waits.SurfaceHash, inspection.Geometry.Status == GeometryStatus.Certified);
        }
        catch (ContractError) { }   // the session cannot be written now; the gate stays open
    }

    /// <summary>
    /// A decision is stored at once, so a save right after it holds it. Its lift and drag come with the verdict of its own revision and are
    /// added then. A newer edit or a closed project ends the wait, and the decision stays without numbers.
    /// </summary>
    private async Task AddNumbersToDecisionAsync(AuthoringSession session, string decisionId, string? surfaceHash)
    {
        while (!VerdictWork.IsCompleted) await VerdictWork;   // a new brief on the same shape starts another run
        if (!ReferenceEquals(controller?.ActiveSession, session) || latestLocalEval is not { } local || local.SurfaceHash != surfaceHash) return;
        try
        {
            if (session.ReadStudioSession() is not { Decisions: { } stored } record || stored.FirstOrDefault(d => d.DecisionId == decisionId) is not { KeyMetrics: null }) return;
            session.RecordStudioSession(StudioRecords.FinalizeSession(record with
            {
                Decisions = stored.Select(d => d.DecisionId == decisionId ? d with { KeyMetrics = LocalNumbers(local) } : d).ToArray(), ContentHash = ""
            }));
        }
        catch (ContractError) { }   // the session cannot be written now; the decision stands without its numbers
    }

    /// <summary>The numbers of a decision. The point comes first: a later reader compares two of these at one speed only.</summary>
    private static StudioExplainScalarFact[] LocalNumbers(StudioLocalEvaluation local) =>
    [
        .. new (string Name, double? Value, string Unit)[]
        {
            ("Speed", local.SpeedMps / DisciplinePresets.KnotsToMps, "kn"), ("Angle", local.AlphaDeg, "°"), ("Water temperature", local.Water?.TemperatureC, "°C"),
            ("Lift", local.LiftNewtons, "N"), ("Drag", local.TotalDragNewtons, "N"), ("Takeoff", local.TakeoffKnots, "kn")
        }.Where(n => n.Value is { } v && double.IsFinite(v)).Select(n => new StudioExplainScalarFact(n.Name, n.Value!.Value, n.Unit, "local"))
    ];

    /// <summary>The line above the rows, what was not checked, and the terms of the method behind Details.</summary>
    private void RefreshVerdictWords()
    {
        ShowVerdictProgress();
        var words = latestNarrative?.Local;
        VerdictPointText.IsVisible = words is not null;
        VerdictPointText.Text = words?.Point;
        VerdictNotCheckedText.IsVisible = words?.NotChecked is not null;
        VerdictNotCheckedText.Text = words?.NotChecked;
        VerdictDetails.IsVisible = words is { Details.Count: > 0 };
        VerdictDetailsText.Text = words is null ? "" : string.Join("\n\n", words.Details);
        AutomationProperties.SetName(VerdictDetails, "Details of the method");
    }
}
