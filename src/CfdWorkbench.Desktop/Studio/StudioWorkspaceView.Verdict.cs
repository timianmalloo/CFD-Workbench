using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Studio;

// The local verdict (ST r6, Ruling 424): one function works it out, off the UI thread, for one question (StudioVerdictQuestion). A newer
// question cancels the older run, and nothing of an older one is shown or stored for it.
public sealed partial class StudioWorkspaceView
{
    private sealed record VerdictRun(StudioVerdictQuestion Question, CancellationTokenSource Stop)
    {
        /// <summary>Ends when the verdict stands, or cannot.</summary>
        public TaskCompletionSource<StudioVerdictEnd> Stands { get; } = new();
        /// <summary>Ends with its flagged speeds and its pressure screen.</summary>
        public TaskCompletionSource<StudioVerdictEnd> Ended { get; } = new();
        public bool AnotherSpeed { get; set; }
    }

    private readonly System.Diagnostics.Stopwatch verdictClock = new();
    private DispatcherTimer? verdictTimer;
    private VerdictRun? verdictRun;
    private (StudioVerdictQuestion Question, StudioLocalEvaluation Value)? answered;
    private (StudioVerdictQuestion Question, string Reason)? failed;
    private (StudioVerdictQuestion Question, StudioLocalEvaluation Of, UnitPreferences Units, int Revision, StudioAssessmentNarrative Text)? narrated;
    private (StudioVerdictQuestion Question, string Text)? assistantSummary;
    private (StudioVerdictQuestion? Question, StudioLocalEvaluation? Value) drawn;

    /// <summary>The verdict of the question on the screen, or null while none stands for it. Every reader takes it from here, so no surface can show that of another question.</summary>
    private StudioLocalEvaluation? latestLocalEval => answered is { } known && known.Question == QuestionNow?.Local ? known.Value : null;

    /// <summary>The words of <see cref="latestLocalEval"/>, with the solved point beside it, in the units of the setting.</summary>
    private StudioAssessmentNarrative? latestNarrative
    {
        get
        {
            if (latestLocalEval is not { } local) return null;
            if (narrated is not { } told || told.Question != QuestionNow || !ReferenceEquals(told.Of, local) || told.Units != DisplayUnits || told.Revision != (controller?.CurrentRevisionOrdinal ?? 0)) RebuildNarrative();
            return narrated?.Text;
        }
    }

    // The revision whose sizing gate waits for the verdict, and with it for the sizing.
    private (string AcceptedId, string SurfaceHash)? sizingWaits;

    /// <summary>True until the verdict and what stands beside it are worked out for the open wing.</summary>
    internal bool IsWorkingOutVerdict => verdictRun is not null;

    /// <summary>The run in hand, for a caller that needs its end; completed when none is.</summary>
    internal Task VerdictWork => verdictRun?.Stands.Task ?? Task.CompletedTask;

    /// <summary>The calculation; a check puts one in its place that waits or fails.</summary>
    internal Func<StudioVerdictRequest, Action?, CancellationToken, StudioLocalEvaluation> WorkVerdict { get; set; } = StudioLocalPoint.Work;

    /// <summary>The flagged speeds and the pressure screen beside the verdict, with the same seam.</summary>
    internal Func<StudioVerdictRequest, StudioLocalEvaluation, CancellationToken, StudioVerdictScreens> WorkScreens { get; set; } = StudioVerdictScreens.Take;

    /// <summary>Why no verdict stands for the question on the screen, when its run failed.</summary>
    private string? FailureNow => failed is { } none && none.Question == QuestionNow?.Local ? none.Reason : null;

    /// <summary>A check puts other words in the place of those that stand.</summary>
    internal void PlantNarrative(StudioAssessmentNarrative text) => narrated = narrated!.Value with { Text = text };

    /// <summary>A check puts words of the assistant beside the question on the screen, as an answer does.</summary>
    internal void PlantAssistantSummary(string text)
    {
        assistantSummary = (QuestionNow!, text);
        RebuildNarrative();
        RefreshAllSurfaces();
    }

    // The question is asked for by each reader, so it is built again only when one of its sources is another object.
    private (object? Session, object? Wing, object? Document, object? Brief, object? Request, string? From, string? Words, string? Water, object? Refused) questionFrom;
    private (StudioVerdictQuestion Question, StudioStatedSpeeds Stated)? questionBuilt;

    /// <summary>The question on the screen, or null without a wing.</summary>
    internal StudioVerdictQuestion? QuestionNow => LocalQuestion() is not { } local ? null
        : ActiveFreshFlowBundle() is { } flow ? local.Question with { SolvedPoint = flow.ContentHash } : local.Question;

    private (StudioVerdictQuestion Question, StudioStatedSpeeds Stated)? LocalQuestion()
    {
        if (controller?.Inspection is not { } inspection) return null;
        var from = (controller.ActiveSession, inspection, activeFoilReq, compiledWingBrief, compiledWingRequest, compiledFrom, activeUserRawBriefPrompt, acceptedWaterFor, refusedBrief?.Session);
        if (questionBuilt is { } built && ReferenceEquals(questionFrom.Session, from.ActiveSession) && ReferenceEquals(questionFrom.Wing, inspection) && ReferenceEquals(questionFrom.Document, activeFoilReq)
            && ReferenceEquals(questionFrom.Brief, compiledWingBrief) && ReferenceEquals(questionFrom.Request, compiledWingRequest) && questionFrom.From == compiledFrom
            && questionFrom.Words == activeUserRawBriefPrompt && questionFrom.Water == acceptedWaterFor && ReferenceEquals(questionFrom.Refused, refusedBrief?.Session)) return built;
        static string Range(CfdWorkbench.Core.WingDesign.WingSpeedRange? range) => range is null ? "-" : FormattableString.Invariant($"{range.LowKn:R}..{range.HighKn:R}");
        try
        {
            string? seeded = controller.ActiveSession.RecipeStatus().PresetId;
            var brief = StandingWingBrief;
            var stated = new StudioStatedSpeeds(StatedSpeedsKn, StatedSpeedRangeKn, StatedCruiseRangeKn);
            var question = new StudioVerdictQuestion(inspection.Authored.Binding.SourceHash, seeded, BriefAsTyped is { } asked ? FoilReq2Serializer.ComputeContentHash(asked) : null, brief?.BriefBlake3,
                string.Join(';', brief?.StatedLimits?.Select(l => l.ToString()) ?? []),
                string.Join('|', string.Join(',', stated.SpeedsKn.Select(v => v.ToString("R", CultureInfo.InvariantCulture))), Range(stated.Range), Range(stated.Cruise)),
                TypedLoad() ?? StudioLocalLoad.Of(BriefAsTyped), StudioLocalPoint.WaterOf(BriefAsTyped),
                brief is null ? null : (brief.DepthM, activeWingRequest?.DepthM is null && BriefAsTyped?.Water.DepthRefTag?.Kind != "@stated" ? brief.Discipline : null));   // the cards of this brief show the same one
            (questionFrom, questionBuilt) = (from, (question, stated));
            return questionBuilt;
        }
        catch (ContractError) { return null; }   // the foil was closed under a queued refresh
    }

    /// <summary>What the calculation takes for the question on the screen.</summary>
    private StudioVerdictRequest? VerdictRequest()
    {
        if (LocalQuestion() is not { } now) return null;
        try
        {
            var snap = controller!.ActiveSession.Snapshot();
            if (snap.AcceptedId is null || snap.SourceHash != now.Question.WingHash) return null;   // the wing moved on, and its view comes after
            return new(snap.Source, snap.AcceptedId, BriefAsTyped, now.Stated) { SeedPresetId = now.Question.SeedPresetId, Load = TypedLoad(), Depth = now.Question.Depth };
        }
        catch (ContractError) { return null; }
    }

    /// <summary>The load that the flags of the brief give, with the kit. Null when it is that of the document, which also knows how each weight was stated.</summary>
    private StudioLocalLoad? TypedLoad()
    {
        if (activeWingRequest is not { } request) return null;
        if (request.LoadN is { } newtons) return new(newtons, false);
        if (request.MassKg is not { } rider) return null;
        var document = StudioLocalLoad.Of(activeFoilReq);
        if (rider == document?.RiderKg && (request.KitKg is null || request.KitKg.Value == (document.GearKg ?? 0))) return null;
        return new((rider + (request.KitKg ?? 0)) * GoalStateVersion.StandardGravity, false, rider, request.KitKg is > 0 ? request.KitKg : null);
    }

    /// <summary>
    /// The verdict of the open wing for the brief as it stands. What is known is shown at once. Otherwise the older one goes from every
    /// surface, and the new one is worked out off the UI thread; the task ends when the verdict stands, before its screens do.
    /// </summary>
    private Task<StudioVerdictEnd> WorkOutVerdictAsync()
    {
        if (VerdictRequest() is not { } request || LocalQuestion()?.Question is not { } asked)
        {
            ForgetVerdict();
            DrawSoon();
            return Task.FromResult(StudioVerdictEnd.NoWing);
        }
        if (verdictRun is { } running && running.Question == asked) return running.Stands.Task;
        if (latestLocalEval is { Screens: not null } stands && stands.AcceptedId == request.AcceptedId) return Task.FromResult(new StudioVerdictEnd(stands));
        StopVerdict();
        DrawSoon();
        if (localEvalCache.TryGetValue(asked, out var known))
        {
            known = known with { AcceptedId = request.AcceptedId };   // the same wing can be another revision, or stand in another project
            ShowVerdict(asked, known);
            return Task.FromResult(new StudioVerdictEnd(known));
        }
        ForgetVerdict();
        var run = verdictRun = new(asked, new CancellationTokenSource());
        verdictClock.Restart();
        verdictTimer ??= new(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => ShowVerdictProgress());
        verdictTimer.Start();
        _ = RunVerdictAsync(run, request);
        ShowVerdictProgress();
        return run.Stands.Task;
    }

    /// <summary>The verdict with its flagged speeds and its pressure screen, for a text that is written once and not renewed when they come.</summary>
    private async Task<StudioVerdictEnd> WorkOutWholeVerdictAsync()
    {
        var stands = WorkOutVerdictAsync();
        var run = verdictRun;
        var end = await stands;
        return run is null ? end : await run.Ended.Task;
    }

    /// <summary>A brief can change by an answer, a picked option or a command. Whatever changed it, the verdict on the view is of the brief as it stands.</summary>
    private void KeepVerdictCurrent()
    {
        if (executingStudioMutation || (answered is null && verdictRun is null && failed is null) || QuestionNow?.Local is not { } now) return;
        if (now != answered?.Question && now != verdictRun?.Question && now != failed?.Question) _ = WorkOutVerdictAsync();
    }

    /// <summary>Draws the surfaces before the next picture when they show another question or answer than the one that stands. Who draws them by itself pays nothing.</summary>
    private void DrawSoon() => Dispatcher.UIThread.Post(() =>
    {
        if (drawn.Question != QuestionNow || !ReferenceEquals(drawn.Value, latestLocalEval)) RefreshAllSurfaces();
    }, DispatcherPriority.Normal);

    private async Task RunVerdictAsync(VerdictRun run, StudioVerdictRequest request)
    {
        var stop = run.Stop.Token;
        var end = StudioVerdictEnd.Replaced;
        try
        {
            var verdict = await Task.Run(() => WorkVerdict(request, () => run.AnotherSpeed = true, stop), stop);
            if (!ReferenceEquals(verdictRun, run)) return;
            end = new(verdict);
            ShowVerdict(run.Question, verdict);
            FinishSizingGate();
            RefreshAllSurfaces();
            var screens = Task.Run(() => verdict with { Screens = WorkScreens(request, verdict, stop) }, stop);
            await InputFirst();
            run.Stands.TrySetResult(end);
            var whole = await screens;
            if (!ReferenceEquals(verdictRun, run)) return;
            end = new(whole);
            ShowVerdict(run.Question, whole);
            EndVerdict(run);
            // The screens change the words and the gates only; the curve, the slice and the flow stand since the verdict.
            curveEvaluation = ReferenceEquals(curveEvaluation, verdict) ? whole : curveEvaluation;
            RefreshProof();
            RefreshActiveSurface();
            drawn = (QuestionNow, latestLocalEval);
            await InputFirst();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }   // a newer question took its place
        catch (Exception error)
        {
            // Nobody waits for this task, so an error that is not told here is lost.
            controller?.RecordAudit("studio", "verdict", "failed", WorkbenchAuditLogStore.ScrubSensitiveText($"{error.GetType().Name}: {error.Message}"));
            if (!ReferenceEquals(verdictRun, run)) return;
            string reason = SanitizeUserText(StudioVerdictWords.Failed((error as ContractError)?.Reason));
            if (end.Value is { } stands)
            {
                // The verdict stands, and only what comes beside it is missing. It is not kept, so that /verdict tries again.
                reason = SanitizeUserText(StudioVerdictWords.ScreensFailed((error as ContractError)?.Reason));
                end = new(stands with { ScreensNotComputed = reason });
                ShowVerdict(run.Question, end.Value!);
            }
            else (end, failed) = (new(null, reason), (run.Question, reason));
            EndVerdict(run);
            if (end.Value is null) SetUxState(StudioUxState.Error, reason);
            OnStatusReported?.Invoke(new StatusReport(reason, ReportKind.Warning));
            RefreshAllSurfaces();
        }
        finally
        {
            EndVerdict(run);
            run.Stands.TrySetResult(end);
            run.Ended.TrySetResult(end);
            run.Stop.Dispose();
        }
    }

    /// <summary>Who waits for the verdict goes on in the same turn of the window. This ends the turn first, so that a key press comes between.</summary>
    private static async Task InputFirst() => await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

    /// <summary>The time since the run in hand began, for a check that judges only the turns of the window from then on.</summary>
    internal TimeSpan VerdictElapsed => verdictClock.Elapsed;

    private void ShowVerdict(StudioVerdictQuestion question, StudioLocalEvaluation verdict)
    {
        // Only a whole verdict is kept: a run can be stopped between the verdict and its screens.
        if (verdict.Screens is not null)
        {
            if (localEvalCache.Count >= 64) localEvalCache.Clear();
            localEvalCache[question] = verdict;
        }
        if (failed is not null && UxState == StudioUxState.Error) SetUxState(StateAfterRun());
        (answered, failed) = ((question, verdict), null);
        FlowViewport.StiffnessGhost = latestLocalEval?.Stiffness;
    }

    /// <summary>No run and no answer: another project, a closed wing, or a new question.</summary>
    private void ForgetVerdict()
    {
        StopVerdict();
        (answered, failed) = (null, null);
        FlowViewport.StiffnessGhost = null;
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
    /// A decision is stored at once, so a save right after it holds it. Its lift and drag come with the run of its own question and are
    /// added then. When a newer question or a closed project ends that run, the decision stays without numbers and says so.
    /// </summary>
    private static async Task AddNumbersToDecisionAsync(VerdictRun run, AuthoringSession session, string decisionId)
    {
        if ((await run.Stands.Task).Value is not { } local) return;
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

    /// <summary>The numbers of a decision. The point comes first: a later reader compares two of these at one speed, load and water only.</summary>
    private static StudioExplainScalarFact[] LocalNumbers(StudioLocalEvaluation local) =>
    [
        .. new (string Name, double? Value, string Unit)[]
        {
            ("Speed", local.SpeedMps / DisciplinePresets.KnotsToMps, "kn"), ("Angle", local.AlphaDeg, "°"), ("Load", local.Point?.Load?.Newtons, "N"),
            ("Water temperature", local.Water?.TemperatureC, "°C"), ("Water density", local.Water?.Rho, "kg/m³"),
            ("Lift", local.LiftNewtons, "N"), ("Drag", local.TotalDragNewtons, "N"), ("Lowest speed", local.TakeoffKnots, "kn")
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
