using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.Studio;

// The local flow preview (FR-037): worked out off the UI thread at the point, the water and the depth of the verdict on the screen. While either is in work the
// 3D view says so, and nothing of an older question is shown or lands for a newer one.
public sealed partial class StudioWorkspaceView
{
    private sealed record PreviewRun(object Session, string SurfaceHash, StudioVerdictQuestion Question, CancellationTokenSource Stop);

    private PreviewRun? previewRun;
    private (FlowArtifactBundle Bundle, StudioVerdictQuestion Question)? landedPreview;

    /// <summary>True while the flow preview of the open wing is worked out.</summary>
    internal bool IsWorkingOutPreview => previewRun is not null;

    /// <summary>The surface that may get a local preview now; null when there is no wing, or when something else owns the 3D view.</summary>
    private string? PreviewSurface()
    {
        if (controller?.Inspection?.Authored.Binding.SurfaceHash is not { Length: > 0 } hash) return null;
        if (IsSolveRunning || confirmingSolve || IsLiveRunActive || IsLiveGpuActive || restoreFlowInFlight || reviewSurface is not null) return null;
        if (latestFlowBundle is not null || FlowViewport.Bundle is { IsLocalSynthesis: false }) return null;
        return string.Equals(suppressedLocalPreviewSurfaceHash, hash, StringComparison.Ordinal) ? null : hash;
    }

    private void RefreshLocalFlowPreview()
    {
        if (controller?.Inspection is null && FlowViewport.Bundle is { IsLocalSynthesis: true })
        {
            FlowViewport.Bundle = null;
            FlowViewport.IsFlowStale = false;
        }
        if (controller is null || PreviewSurface() is not { } hash)
        {
            StopPreview();
            return;
        }
        var now = QuestionNow?.Local;
        if (previewRun is { } running && (running.Question != now || !ReferenceEquals(running.Session, controller.ActiveSession))) StopPreview();
        bool shown = FlowViewport.Bundle is { } old && landedPreview is { } landed && ReferenceEquals(landed.Bundle, old) && landed.Question == now;
        if (!shown) FlowViewport.Bundle = null;   // the flow of an older question
        // The preview comes with the verdict. Without one there is no point to show a flow at.
        if (shown || previewRun is not null || now is null || latestLocalEval is not { Point: { } at } local) return;

        try
        {
            if (VerdictRequest() is not { } request) return;
            double depthM = StudioLocalPoint.DepthOf(request).Meters;
            // The angle is that of the verdict. Where no angle carries the load, the view says so beside the flow at the last angle.
            double? missed = at.Try.Answer == StudioPointAnswer.NoAngle ? at.Load?.Newtons : null;
            var run = previewRun = new(controller.ActiveSession, hash, now, new CancellationTokenSource());
            ShowPreviewProgress();
            var stop = run.Stop.Token;
            _ = LandPreviewAsync(run, Task.Run(() => LocalFlowBundleSynthesizer.Synthesize(request.FoilDslBytes, request.AcceptedId, hash, speedKnots: at.SpeedKn,
                alphaDeg: local.AlphaDeg, targetLoadNewtons: missed, depthRefMeters: depthM, water: at.Water, cancellation: stop, findAngle: false), stop));
        }
        catch (ContractError) { }   // the wing cannot be read now: its bare surface stays in the view
    }

    private async Task LandPreviewAsync(PreviewRun run, Task<FlowArtifactBundle> work)
    {
        try
        {
            var bundle = await work;
            if (!ReferenceEquals(previewRun, run)) return;
            // Asked again on landing: an edit, another foil, a solve or a live view can have taken the 3D view since.
            if (PreviewSurface() != run.SurfaceHash || QuestionNow?.Local != run.Question || !ReferenceEquals(controller?.ActiveSession, run.Session)) return;
            landedPreview = (bundle, run.Question);
            FlowViewport.Bundle = bundle;
            FlowViewport.IsFlowStale = false;
            RefreshSlice2DIfVisible(FlowViewport.SliceEta);
            UpdateSliceCardReadout(FlowViewport.SliceEta);
        }
        catch (OperationCanceledException) when (run.Stop.IsCancellationRequested) { }   // a newer question took its place
        catch (Exception error) when (error is ContractError or ArgumentException or InvalidOperationException) { }   // no preview for this shape: its bare surface stays
        finally
        {
            if (ReferenceEquals(previewRun, run))
            {
                previewRun = null;
                ShowPreviewProgress();
            }
            run.Stop.Dispose();
        }
    }

    private void StopPreview()
    {
        if (previewRun is not { } run) return;
        previewRun = null;
        run.Stop.Cancel();
        ShowPreviewProgress();
    }

    /// <summary>The 3D view says that its flow is being updated while a run goes on or a preview is worked out.</summary>
    private void ShowPreviewProgress() => FlowViewport.IsLoading = UxState == StudioUxState.Running || previewRun is not null;
}
