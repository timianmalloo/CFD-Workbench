using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Common;

namespace CfdWorkbench.Desktop.Studio;

// The stated limits of the brief on a wing that a model made (FR-356 to FR-358). WingLimits answers for every way; here are the words, the
// check of the drafts after a council, and the card that waits for the person before a wing outside a limit is applied.
public sealed partial class StudioWorkspaceView
{
    /// <summary>What a wing misses and holds of the stated limits, a line each. A wing that a model made gets no word on what its outline could hold.</summary>
    internal static IEnumerable<string> LimitLines(IReadOnlyList<WingGaveWay>? gaveWay, IReadOnlyList<WingGaveWay>? holds, bool tipStaysSharp, IReadOnlyList<WingLimit>? limits)
    {
        bool ofAModel = holds is not null;
        if (tipStaysSharp) yield return ofAModel ? StudioCopy.ModelWingLacksRounding : StudioCopy.WingTipStaysSharp;
        foreach (var way in gaveWay ?? [])
        {
            var (size, asked) = Words(way, limits);
            if (way.Relation != WingLimitRelation.About && !way.Wish) yield return ofAModel ? StudioCopy.ModelWingOutside(size, asked) : StudioCopy.WingOutside(size, asked);
            else if (ofAModel) yield return StudioCopy.ModelWingBeside(size, asked);
            else yield return StudioCopy.WingGaveWay("the " + NameOf(way.Kind).Name, asked, N(way.Actual) + NameOf(way.Kind).Unit);
        }
        // Both ends of a range are one line, and a range with one end missed is no line here.
        foreach (var way in (holds ?? []).DistinctBy(h => (h.Kind, h.Relation == WingLimitRelation.About)).Where(h => gaveWay?.Any(g => g.Kind == h.Kind) != true))
            if (Words(way, limits) is var (size, asked)) yield return StudioCopy.ModelWingHolds(size, asked);
    }

    private static (string Size, string Asked) Words(WingGaveWay way, IReadOnlyList<WingLimit>? limits)
    {
        var (name, unit) = NameOf(way.Kind);
        string asked = way.Relation switch { WingLimitRelation.Below => "under ", WingLimitRelation.AtMost => "at most ", WingLimitRelation.Above => "above ", WingLimitRelation.AtLeast => "at least ", _ => "about " } + N(way.Stated) + unit;
        // "115 to 130 mm" when both ends are stated, else the one that is.
        var own = way.Relation == WingLimitRelation.About ? [] : (limits ?? []).Where(l => l.Kind == way.Kind && l.Relation != WingLimitRelation.About).Select(l => l.Value).Order().ToArray();
        return ($"{name} {N(way.Actual)}{unit}", own.Length == 2 && !way.Wish ? $"{N(own[0])} to {N(own[1])}{unit}" : asked);
    }

    /// <summary>The limits of the brief on a wing of the council: what the engine decided stays as it is, and the built size says the rest.</summary>
    private static WingGoalSeekCandidateResult WithLimits(WingGoalSeekCandidateResult wing, WingDesignBrief brief)
    {
        if (SizeOf(wing.FoilDslBase64Chunks) is not { } size) return wing;
        return wing with
        {
            GaveWay = WingLimits.Missed(brief.StatedLimits, size),
            Holds = WingLimits.Held(brief.StatedLimits, size),
            TipStaysSharp = WingLimits.LacksRounding(brief.StatedRounding, Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)))
        };
    }

    /// <summary>Measures the drafts of a finished review off the UI thread. Cancel ends the measuring and keeps every draft.</summary>
    private async Task<IReadOnlyList<WingGoalSeekCandidateResult>> MeasureDraftsAsync(WingDesignBrief brief, WingCouncilReport report)
    {
        if (!report.Facts.Any(f => f.Kind == "model-answer")) return [];
        using var stop = new CancellationTokenSource();
        StartStudioBusy(StudioCopy.DraftsBusyHeader, StudioCopy.DraftsBusyLine, modelId: null, timeoutSeconds: null, isNetworkCall: false, cts: stop);
        try
        {
            int workers = Math.Max(1, Environment.ProcessorCount / 2);
            return await Task.Run(() => CouncilDrafts.Measure(brief, report, workers, (at, of) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(activeBusyCts, stop)) UpdateStudioBusyPhase(StudioCopy.DraftsBusyHeader, StudioCopy.DraftsBusyAt(at, of), null, null, false, true);
            }), stop.Token));
        }
        finally
        {
            if (ReferenceEquals(activeBusyCts, stop)) activeBusyCts = null;
            StopStudioBusy();
        }
    }

    /// <summary>Draws the selected draft in the 3D view. The open wing, its revisions and its results stay as they are.</summary>
    private void DrawDraft(WingGoalSeekCandidateResult draft)
    {
        // A solve or a live view that runs keeps the 3D view.
        if (IsSolveRunning || IsLiveRunActive || IsLiveGpuActive) return;
        if (draft.SurfaceHash.Length == 0) { EndCandidateReview(); return; }
        if (TryVerifyWingCandidateForPromotion(draft.FoilDslBase64Chunks, draft.SourceBlake3, draft.SurfaceHash, out byte[]? bytes, out _, out _, out _) && bytes is not null)
            DrawForReview(bytes, draft.SurfaceHash);
    }

    private void DrawForReview(byte[] bytes, string surfaceHash)
    {
        reviewSurface = Placement.Surface(bytes, surfaceHash, 0, CancellationToken.None, stations: 57, chordSamples: 81);
        FlowViewport.Bundle = null;
        FlowViewport.StiffnessGhost = null;
        FlowViewport.IsFlowStale = false;
        FlowViewport.CandidateSurface = reviewSurface;
        SetRightSurface(StudioRightSurface.Flow3D);
    }

    /// <summary>What the wing of a single model misses of the brief, and whether the person must choose first. Null when it misses nothing.</summary>
    private (IReadOnlyList<string> Missed, IReadOnlyList<string> Held, bool Waits)? MissesOfModelWing(string briefText, byte[] source)
    {
        // A flag that replaced a word counts as in the compiled brief; without one the words are read by the one reader.
        var compiled = activeWingRequest is { StatedLimits: not null } own && own.RawUserPrompt == briefText ? own : null;
        var words = compiled is null ? WingRequestReader.Read(briefText) : null;
        var limits = compiled?.StatedLimits ?? words!.Limits;
        var size = WingEstimates.From(source, "draft", 0);
        var missed = WingLimits.Missed(limits, size);
        bool sharp = WingLimits.LacksRounding(compiled is null ? words!.Rounding : compiled.StatedRounding, source);
        if (missed.Count == 0 && !sharp) return null;
        return ([.. LimitLines(missed, [], sharp, limits)], [.. LimitLines([], [.. WingLimits.Held(limits, size).Where(h => missed.All(m => m.Kind != h.Kind))], false, limits)],
            sharp || missed.Any(m => m.Relation != WingLimitRelation.About && !m.Wish));
    }

    /// <summary>Applies the wing of a single model, or holds it on a card when it is outside a stated limit.</summary>
    private async Task LandInitialCandidateAsync(string briefText, CandidateIterationRecord wing, Stopwatch sw)
    {
        byte[] source = NotebookRecords.MaterializeCandidateDsl(wing.Delta, $"Notebook {wing.CandidateId}");
        if (MissesOfModelWing(briefText, source) is not { } misses)
        {
            await ApplyInitialCandidateAsync(briefText, wing.CandidateId, "", sw);
            return;
        }
        if (!misses.Waits)
        {
            await ApplyInitialCandidateAsync(briefText, wing.CandidateId, " " + string.Join(" ", misses.Missed), sw);
            return;
        }

        var session = controller!.ActiveSession;
        string held = string.Join("\n", [StudioCopy.ModelWingHeld, .. misses.Missed]);
        AppendStreamEntry("assistant-limits", briefText, held);
        PersistTurnToEnvelope("assistant-limits", briefText, held, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        var card = new StackPanel { Name = "WingLimitCard" };
        card.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap2"));
        AutomationProperties.SetName(card, StudioCopy.ModelWingHeld);
        foreach (string line in (string[])[StudioCopy.ModelWingHeld, .. misses.Missed, .. misses.Held, StudioCopy.WingIsAnEstimateOfSize])
            card.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, FontWeight = ReferenceEquals(line, StudioCopy.ModelWingHeld) ? FontWeight.SemiBold : FontWeight.Normal });
        var apply = new Button { Name = "WingLimitApply", Content = StudioCopy.ModelWingApply, Classes = { "cli-term-action" } };
        var leave = new Button { Name = "WingLimitLeave", Content = StudioCopy.ModelWingLeave, Classes = { "cli-term-action" } };
        Describe(apply, StudioCopy.ModelWingApplyTip);
        Describe(leave, StudioCopy.ModelWingLeaveTip);
        void Close() => apply.IsEnabled = leave.IsEnabled = false;
        apply.Click += async (_, _) =>
        {
            if (TryRejectWhileStudioBusy(out string _)) return;
            Close();
            if (!ReferenceEquals(controller?.ActiveSession, session))
            {
                AppendStreamEntry("refusal", briefText, StudioCopy.ModelWingOtherProject);
                OnStatusReported?.Invoke(new StatusReport(StudioCopy.ModelWingOtherProject, ReportKind.Warning));
                return;
            }
            EndCandidateReview();
            StartStudioBusy(StudioCopy.BusyHeaderEvaluatingLocal, "", modelId: null, timeoutSeconds: null, isNetworkCall: false, cts: null);
            try { await ApplyInitialCandidateAsync(briefText, wing.CandidateId, $" {StudioCopy.ModelWingByChoice} {string.Join(" ", misses.Missed)}", Stopwatch.StartNew()); }
            catch (ContractError error) { AppendStreamEntry("refusal", briefText, CleanWingReason(error.Reason, StudioCopy.WingPromoteGenericRefused)); }
            finally { StopStudioBusy(); }
        };
        leave.Click += (_, _) =>
        {
            Close();
            EndCandidateReview();
            AppendStreamEntry("assistant-limits", briefText, StudioCopy.ModelWingLeft);
            OnStatusReported?.Invoke(new StatusReport(StudioCopy.ModelWingLeft));
        };
        card.Children.Add(new WrapPanel { Classes = { "toolbar-wrap" }, Children = { apply, leave } });
        if (StreamItemsPanel.Children.LastOrDefault() is StackPanel receipt) receipt.Children.Add(card);
        else CliBufferStack.Children.Insert(CliBufferStack.Children.IndexOf(StreamItemsPanel) + 1, card);
        DrawForReview(source, FoilSource.Parse(source).SurfaceHash!);
        OnStatusReported?.Invoke(new StatusReport(held, ReportKind.Warning));
        OnCommandExecuted?.Invoke(new StudioCommandOutcome(true, false, "assistant-limits", held));
    }

    private async Task ApplyInitialCandidateAsync(string briefText, string candidateId, string although, Stopwatch sw)
    {
        CadHandoffOutcome handoff;
        executingStudioMutation = true;
        try
        {
            handoff = controller!.CommitStudioNotebookCandidate(candidateId);
            lastStudioCommittedHash = handoff.SeedOutcome.SurfaceHash;
        }
        finally
        {
            executingStudioMutation = false;
        }

        if (activeFoilReq is not null)
            PersistFoilReqVersion(activeFoilReq);

        UpdateStudioBusyPhase(
            StudioCopy.BusyHeaderEvaluatingLocal,
            "Evaluating local 3D hydrodynamics and 1D beam stiffness\u2026",
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            showCancel: false);
        await WorkOutVerdictAsync();
        SetUxState(StudioUxState.Candidate);

        var est = controller.Estimates;
        int revOrd = handoff.SeedOutcome.RevisionOrdinal;
        string nextHash = handoff.SeedOutcome.SurfaceHash;
        string? hashTag = nextHash.Length >= 8 ? $"r{revOrd} · {nextHash[..8]}" : null;
        string receipt = est is not null
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Synthesized initial wing revision r{revOrd} ({est.SpanMeters * 1000.0:0} mm span, {est.AreaSquareMeters * 1e4:0} cm2, AR {est.AspectRatio:0.00}).")
            : $"Synthesized initial wing revision r{revOrd}.";
        string cleanReceipt = SanitizeUserText(receipt + although);
        AppendStreamEntry("assistant-seed", briefText, cleanReceipt, hashTag, canUndo: controller.CanUndo);
        PersistTurnToEnvelope("assistant-seed", briefText, cleanReceipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: true);
        SyncFromController();
        OnStatusReported?.Invoke(new StatusReport(cleanReceipt));
        OnCommandExecuted?.Invoke(new StudioCommandOutcome(
            true, true, "assistant-seed", cleanReceipt,
            AcceptedId: handoff.SeedOutcome.AcceptedId,
            SurfaceHash: nextHash,
            RequestedLens: "Foil"));
    }
}
