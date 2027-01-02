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
        if (way.StraightEdge) name = StudioCopy.StraightTipEdge;
        string asked = way.Relation switch { WingLimitRelation.Below => "under ", WingLimitRelation.AtMost => "at most ", WingLimitRelation.Above => "above ", WingLimitRelation.AtLeast => "at least ", _ => "about " } + N(way.Stated) + unit;
        // "115 to 130 mm" when both ends are stated, else the one that is.
        var own = way.Relation == WingLimitRelation.About ? [] : (limits ?? []).Where(l => l.Kind == way.Kind && l.Relation != WingLimitRelation.About).Select(l => l.Value).Order().ToArray();
        return (double.IsFinite(way.Actual) ? $"{name} {N(way.Actual)}{unit}" : StudioCopy.SizeNotKnown(name), own.Length == 2 && !way.Wish ? $"{N(own[0])} to {N(own[1])}{unit}" : asked);
    }

    /// <summary>The limits of the brief on a wing of the council: what the engine decided stays as it is, and the built size says the rest.</summary>
    private static WingGoalSeekCandidateResult WithLimits(WingGoalSeekCandidateResult wing, WingDesignBrief brief)
    {
        var limits = WingLimits.Of(brief);
        if (SizeOf(wing.FoilDslBase64Chunks) is not { } size) return wing with { GaveWay = WingLimits.AllMissed(limits), Holds = [] };
        return wing with
        {
            GaveWay = WingLimits.Missed(limits, size),
            Holds = WingLimits.Held(limits, size),
            TipStaysSharp = WingLimits.LacksRounding(brief.StatedRounding, Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks)))
        };
    }

    /// <summary>What measures the drafts of a council. A check puts a method there that waits or fails.</summary>
    internal WingSourceEvaluator? DraftEvaluator { get; set; }

    /// <summary>What draws a wing for review.</summary>
    internal Func<byte[], string, SurfaceView> ReviewSurface { get; set; } = (bytes, hash) => Placement.Surface(bytes, hash, 0, CancellationToken.None, stations: 57, chordSamples: 81);

    /// <summary>Measures the drafts of a finished review off the UI thread. Cancel ends the measuring and keeps every draft.</summary>
    private async Task<IReadOnlyList<WingGoalSeekCandidateResult>> MeasureDraftsAsync(WingDesignBrief brief, WingCouncilReport report)
    {
        if (!report.Facts.Any(f => f.Kind == "model-answer")) return [];
        using var stop = new CancellationTokenSource();
        activeBusyCts = stop;
        StartStudioBusy(StudioCopy.DraftsBusyHeader, StudioCopy.DraftsBusyLine, modelId: null, timeoutSeconds: null, isNetworkCall: false, cts: stop);
        try
        {
            int workers = Math.Max(1, Environment.ProcessorCount / 2);
            return await Task.Run(() => CouncilDrafts.Measure(brief, report, workers, (at, of) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(activeBusyCts, stop)) UpdateStudioBusyPhase(StudioCopy.DraftsBusyHeader, StudioCopy.DraftsBusyAt(at, of), null, null, false, true);
            }), stop.Token, DraftEvaluator));
        }
        // The review is kept already. A fault of this check is said, and it takes nothing with it.
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            AppendStreamEntry("refusal", StudioCopy.DraftsBusyHeader, SanitizeUserText(StudioCopy.DraftsNotMeasured(CouncilDrafts.Cause(error))));
            return [];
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

    /// <summary>A wing that cannot be drawn says why, and what stands beside the drawing stays.</summary>
    private bool DrawForReview(byte[] bytes, string surfaceHash)
    {
        try { reviewSurface = ReviewSurface(bytes, surfaceHash); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            EndCandidateReview();
            OnStatusReported?.Invoke(new StatusReport(SanitizeUserText(StudioCopy.WingNotDrawn(CouncilDrafts.Cause(error))), ReportKind.Warning));
            return false;
        }
        FlowViewport.Bundle = null;
        FlowViewport.StiffnessGhost = null;
        FlowViewport.IsFlowStale = false;
        FlowViewport.CandidateSurface = reviewSurface;
        SetRightSurface(StudioRightSurface.Flow3D);
        return true;
    }

    /// <summary>What a wing misses and holds of a stated brief, in lines. Null when it misses nothing. Every surface outside the council asks here before it applies a wing.</summary>
    internal static (IReadOnlyList<string> Missed, IReadOnlyList<string> Held)? MissesOf(StatedBrief stated, byte[] source)
    {
        WingEstimates? size = null;
        try { size = WingEstimates.From(source, "draft", 0); }
        catch (ContractError) { }   // no size is known, so no limit is held
        var missed = size is null ? WingLimits.AllMissed(stated.Limits) : WingLimits.Missed(stated.Limits, size);
        bool sharp = WingLimits.LacksRounding(stated.Rounding, source);
        if (missed.Count == 0 && !sharp) return null;
        return ([.. LimitLines(missed, [], sharp, stated.Limits)],
            size is null ? [] : [.. LimitLines([], [.. WingLimits.Held(stated.Limits, size).Where(h => missed.All(m => m.Kind != h.Kind))], false, stated.Limits)]);
    }

    /// <summary>The words, the answers and the flags that stand now.</summary>
    private StatedBrief StatedNow(string? words)
    {
        var stated = StatedBrief.Of(StatedBrief.Read(words), activeFoilReq?.Envelope);
        if (activeWingRequest is not { Typed: { } typed }) return stated;
        return stated with { Limits = [.. stated.Without(typed).Limits, .. StatedBrief.Flags(typed)] };
    }

    /// <summary>Applies the wing of a single model, or holds it on a card when it misses anything that the person stated.</summary>
    internal async Task LandInitialCandidateAsync(string briefText, CandidateIterationRecord wing, Stopwatch sw)
    {
        byte[] source = NotebookRecords.MaterializeCandidateDsl(wing.Delta, $"Notebook {wing.CandidateId}");
        if (MissesOf(StatedNow(briefText), source) is not { } misses)
        {
            await ApplyInitialCandidateAsync(briefText, wing.CandidateId, "", sw);
            return;
        }

        string held = string.Join("\n", [StudioCopy.ModelWingHeld, .. misses.Missed]);
        AppendStreamEntry("assistant-limits", briefText, held);
        PersistTurnToEnvelope("assistant-limits", briefText, held, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        HoldOnCard(briefText, source, misses, although => ApplyInitialCandidateAsync(briefText, wing.CandidateId, although, Stopwatch.StartNew()));
        OnStatusReported?.Invoke(new StatusReport(held, ReportKind.Warning));
        OnCommandExecuted?.Invoke(new StudioCommandOutcome(true, false, "assistant-limits", held));
    }

    /// <summary>The card that names what a wing misses and waits for the person. <paramref name="applyIt"/> gets the words of the receipt.</summary>
    private void HoldOnCard(string briefText, byte[] source, (IReadOnlyList<string> Missed, IReadOnlyList<string> Held) misses, Func<string, Task> applyIt)
    {
        var session = controller!.ActiveSession;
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
            try { await applyIt($" {StudioCopy.ModelWingByChoice} {string.Join(" ", misses.Missed)}"); }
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
    }

    /// <summary>The seed that the person chose on its card although it misses something, as it was typed.</summary>
    private string? seededAlthough;

    /// <summary>Holds a recipe on the card when it misses what the person stated. Null when it can be applied.</summary>
    private StudioCommandOutcome? HoldSeed(StudioSlashCommand.Seed seed)
    {
        if (seededAlthough == seed.RawCommand || controller!.Setup.SeedSource() is not { } source || MissesOf(StatedNow(activeUserRawBriefPrompt), source) is not { } misses) return null;
        HoldOnCard(seed.RawCommand, source, misses, async _ =>
        {
            seededAlthough = seed.RawCommand;
            StopStudioBusy();
            try { await ExecuteUiSecondaryCommandAsync(seed.RawCommand); }
            finally { seededAlthough = null; }
        });
        return new StudioCommandOutcome(false, false, "seed", string.Join("\n", [StudioCopy.ModelWingHeld, .. misses.Missed]), RefusalCode: "WING-OUTSIDE-CONSTRAINT");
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
