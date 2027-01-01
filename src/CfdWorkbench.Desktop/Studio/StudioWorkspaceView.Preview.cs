using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.Studio;

// The local flow preview (FR-037): worked out off the UI thread for one shape at one point, that of the verdict. While it is in work the 3D view says so, and nothing of an
// older shape is shown or lands for a newer one.
public sealed partial class StudioWorkspaceView
{
    private sealed record PreviewPoint(double SpeedKn, double AlphaDeg, double? LoadN, double DepthM);

    private sealed record PreviewRun(object Session, string SurfaceHash, PreviewPoint Point, CancellationTokenSource Stop);

    private PreviewRun? previewRun;
    private (FlowArtifactBundle Bundle, PreviewPoint Point)? landedPreview;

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
        bool sameShape = previewRun is { } running && running.SurfaceHash == hash && ReferenceEquals(running.Session, controller.ActiveSession);
        if (!sameShape) StopPreview();
        if (FlowViewport.Bundle is { } old && !string.Equals(old.Provenance.SurfaceHash, hash, StringComparison.Ordinal)) FlowViewport.Bundle = null;   // the flow of an older shape

        try
        {
            var snapshot = controller.ActiveSession.Snapshot();
            if (snapshot.Source is not { Length: > 0 } || snapshot.AcceptedId is not { } acceptedId || snapshot.SurfaceHash != hash) return;

            double speedKn = 16.0;
            double alphaDeg = 3.5;
            double? loadN = null;
            // The depth of the verdict: the stated one, else the preset of the discipline.
            double depthM = VerdictRequest() is { } request ? StudioLocalPoint.DepthOf(request).Meters : 0.45;

            if (StandingWingBrief is { } wb)
            {
                if (wb.OperatingTargets.Count > 0)
                    speedKn = wb.OperatingTargets[wb.OperatingTargets.Count / 2].SpeedKn;
                loadN = wb.LoadN;
                depthM = wb.DepthM;
            }
            else if (latestLocalEval is { } local && string.Equals(local.SurfaceHash, hash, StringComparison.Ordinal))
            {
                speedKn = local.SpeedMps / DisciplinePresets.KnotsToMps;
                alphaDeg = local.AlphaDeg;
            }
            else if (IsWorkingOutVerdict) return;   // the preview comes with the verdict, at its speed and angle

            var point = new PreviewPoint(speedKn, alphaDeg, loadN, depthM);
            if (sameShape && previewRun!.Point == point) return;
            if (!sameShape && FlowViewport.Bundle is { } shown && landedPreview is { } landed && ReferenceEquals(landed.Bundle, shown) && landed.Point == point) return;
            StopPreview();
            var run = previewRun = new(controller.ActiveSession, hash, point, new CancellationTokenSource());
            ShowPreviewProgress();
            var stop = run.Stop.Token;
            _ = LandPreviewAsync(run, Task.Run(() => LocalFlowBundleSynthesizer.Synthesize(snapshot.Source, acceptedId, hash, speedKnots: speedKn,
                alphaDeg: alphaDeg, targetLoadNewtons: loadN, depthRefMeters: depthM, cancellation: stop), stop));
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
            if (PreviewSurface() != run.SurfaceHash || !ReferenceEquals(controller?.ActiveSession, run.Session)) return;
            landedPreview = (bundle, run.Point);
            FlowViewport.Bundle = bundle;
            FlowViewport.IsFlowStale = false;
            RefreshSlice2DIfVisible(FlowViewport.SliceEta);
            UpdateSliceCardReadout(FlowViewport.SliceEta);
        }
        catch (OperationCanceledException) when (run.Stop.IsCancellationRequested) { }   // a newer shape took its place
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
