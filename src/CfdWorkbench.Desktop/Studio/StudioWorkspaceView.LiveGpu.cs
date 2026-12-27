using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Desktop.Studio;

public sealed partial class StudioWorkspaceView
{
    private const string DefaultStage2QuickAnswerCommand = "25 kn holding 90 kg at 45 cm depth in salt water at 15 C";
    private const string DefaultStage2QuickAnswerButtonLabel = "Use 25 kn · 90 kg · 45 cm · salt 15 C";

    private sealed record PendingLiveGpuHotSwap(
        byte[] Source,
        string AcceptedId,
        string SurfaceHash,
        double SpeedKnots,
        double AlphaDeg,
        WaterRecord Water,
        long Generation);

    private readonly SemaphoreSlim liveGpuGate = new(1, 1);
    private DispatcherTimer? liveGpuTimer;
    private ILiveGpuFlowSimulator? liveGpuSimulator;
    private LiveGpuFlowFrame? latestLiveGpuFrame;
    private PendingLiveGpuHotSwap? pendingLiveGpuHotSwap;
    private string? liveGpuBoundSurfaceHash;
    private bool isLiveGpuPaused;
    private double liveGpuSpeedKnots = 16.0;
    private double liveGpuAlphaDeg = 3.5;
    private int liveGpuTimerStepInFlight;
    private int liveGpuHotSwapInFlight;
    private long liveGpuGeneration;
    private bool syncingLiveGpuControls;
    private (string Label, string Command)? stage2QuickAnswerOverride;

    private (string OpKey, StudioFlowCharts.LocalSectionSolver? Solver, string? Unavailable, bool Built)? liveGpuSectionSolver;
    private (string OpKey, double Eta, PanelResult? Local, string? Unavailable)? liveGpuSectionLocal;
    private (string OpKey, double Eta)? liveGpuSectionAsked;
    private Task liveGpuSectionSolveTask = Task.CompletedTask;

    /// <summary>Optional simulator factory seam for deterministic Desktop tests (defaults to <see cref="LiveGpuSimulatorFactory.Create"/>).</summary>
    public Func<LiveGpuSimulatorOptions?, ILiveGpuFlowSimulator>? LiveGpuSimulatorFactoryOverride { get; set; }

    /// <summary>Optional grid/substep configuration override for <see cref="LiveGpuSimulatorFactory"/>.</summary>
    public LiveGpuSimulatorOptions? LiveGpuOptionsOverride { get; set; }

    /// <summary>True while the composable Live GPU D3Q19 fluid explorer session is active in Studio.</summary>
    public bool IsLiveGpuActive => liveGpuSimulator is not null;

    /// <summary>True when Live GPU fluid stepping is paused on the current frame.</summary>
    public bool IsLiveGpuPaused => isLiveGpuPaused;

    /// <summary>True while the background Live GPU frame pacing timer is actively ticking.</summary>
    internal bool IsLiveGpuTimerRunning => liveGpuTimer?.IsEnabled == true;

    /// <summary>Most recent <see cref="LiveGpuFlowFrame"/> applied to the Studio 3D viewport.</summary>
    public LiveGpuFlowFrame? LatestLiveGpuFrame => latestLiveGpuFrame;

    /// <summary>Active freestream water speed (knots) of the Live GPU fluid explorer.</summary>
    public double LiveGpuSpeedKnots => liveGpuSpeedKnots;

    /// <summary>Active angle of attack (degrees) of the Live GPU fluid explorer.</summary>
    public double LiveGpuAlphaDeg => liveGpuAlphaDeg;

    private void WireLiveGpu()
    {
        liveGpuTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        liveGpuTimer.Tick += OnLiveGpuTimerTick;

        FlowViewport.PropertyChanged += (_, args) =>
        {
            if (args.Property == StudioFlowViewportControl.ReducedMotionProperty)
                UpdateLiveGpuTimerState();
        };

        LiveGpuFlowToggleChip.Click += async (_, _) =>
        {
            if (syncingLiveGpuControls || syncingControls) return;
            string command = LiveGpuFlowToggleChip.IsChecked == true ? "/visualize" : "/visualize stop";
            await ExecuteUiSecondaryCommandAsync(command);
            SyncLiveGpuControls();
        };

        LiveGpuPlayPauseButton.Click += async (_, _) =>
        {
            if (!IsLiveGpuActive) return;
            await ExecuteUiSecondaryCommandAsync(isLiveGpuPaused ? "/visualize resume" : "/visualize pause");
        };

        LiveGpuResetButton.Click += async (_, _) =>
        {
            if (!IsLiveGpuActive) return;
            await ExecuteUiSecondaryCommandAsync("/visualize reset");
        };

        LiveGpuVerifySolveButton.Click += async (_, _) =>
        {
            if (controller?.Inspection is null) return;
            await ExecuteUiSecondaryCommandAsync(BuildVerifyInOpenFoamSlashCommand());
        };

        LiveGpuSpeedSlider.PropertyChanged += (_, args) =>
        {
            if (syncingLiveGpuControls || syncingControls || args.Property != RangeBase.ValueProperty)
                return;
            liveGpuSpeedKnots = Math.Round(LiveGpuSpeedSlider.Value, 1);
            LiveGpuSpeedText.Text = FormatLiveGpuSpeed(liveGpuSpeedKnots);
            if (IsLiveGpuActive)
                HotSwapLiveGpuOperatingPoint();
        };

        LiveGpuAlphaSlider.PropertyChanged += (_, args) =>
        {
            if (syncingLiveGpuControls || syncingControls || args.Property != RangeBase.ValueProperty)
                return;
            liveGpuAlphaDeg = Math.Round(LiveGpuAlphaSlider.Value, 1);
            LiveGpuAlphaText.Text = FormatLiveGpuAlpha(liveGpuAlphaDeg);
            if (IsLiveGpuActive)
                HotSwapLiveGpuOperatingPoint();
        };

        SyncLiveGpuControls();
    }

    private void OnLiveGpuAttached()
    {
        UpdateLiveGpuTimerState();
    }

    private void OnStudioVisibilityChanged()
    {
        UpdateLiveGpuTimerState();
        if (IsVisible && IsLiveGpuActive && controller?.Inspection?.Authored.Binding.SurfaceHash is { Length: > 0 } currentHash)
        {
            SyncLiveGpuWithActiveGeometry(currentHash);
        }
    }

    private void UpdateLiveGpuTimerState()
    {
        if (liveGpuTimer is null)
            return;

        bool reduced = FlowViewport.ReducedMotion || OsAccessibility.IsReducedMotion();
        liveGpuTimer.Interval = TimeSpan.FromMilliseconds(reduced ? 180 : 45);

        if (IsLiveGpuActive && !isLiveGpuPaused && IsVisible && VisualRoot is not null)
        {
            if (!liveGpuTimer.IsEnabled)
                liveGpuTimer.Start();
        }
        else if (liveGpuTimer.IsEnabled)
        {
            liveGpuTimer.Stop();
        }
    }

    private void OnLiveGpuTimerTick(object? sender, EventArgs e)
    {
        if (!IsLiveGpuActive || isLiveGpuPaused || !IsVisible || VisualRoot is null || liveGpuSimulator is null)
        {
            liveGpuTimer?.Stop();
            return;
        }

        if (Interlocked.CompareExchange(ref liveGpuTimerStepInFlight, 1, 0) != 0)
            return;

        long capturedGen = Volatile.Read(ref liveGpuGeneration);
        _ = Task.Run(async () =>
        {
            try
            {
                await StepLiveGpuInternalAsync(capturedGen).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is ContractError or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
            {
                // Transient geometry/disposal/shutdown race is discarded without crashing the UI loop.
            }
            finally
            {
                Volatile.Write(ref liveGpuTimerStepInFlight, 0);
            }
        });
    }

    /// <summary>
    /// Runs one deterministic single-flight <see cref="ILiveGpuFlowSimulator.StepFrame"/> off the UI thread
    /// (applying any queued geometry or operating-point hot-swap first) and applies the resulting
    /// <see cref="LiveGpuFlowFrame"/> to the Studio 3D viewport, side-pane curves, section Cp plot,
    /// and shared <see cref="WorkbenchController"/> context.
    /// </summary>
    public async Task<LiveGpuFlowFrame?> PumpLiveGpuFrameOnceAsync()
    {
        if (!IsLiveGpuActive || liveGpuSimulator is null)
            return null;

        long capturedGen = Volatile.Read(ref liveGpuGeneration);
        return await StepLiveGpuInternalAsync(capturedGen).ConfigureAwait(true);
    }

    private async Task<LiveGpuFlowFrame?> StepLiveGpuInternalAsync(long expectedGeneration)
    {
        LiveGpuFlowFrame? frame = null;
        FlowRunSeries series = FlowRunSeries.Empty;

        await liveGpuGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (expectedGeneration != Volatile.Read(ref liveGpuGeneration) || liveGpuSimulator is not { } sim)
                return null;

            DrainPendingHotSwapInsideGate(sim, expectedGeneration);

            bool paused = isLiveGpuPaused;
            frame = await Task.Run(() => sim.StepFrame(isPaused: paused)).ConfigureAwait(false);
            series = sim.RunSeries;
        }
        finally
        {
            liveGpuGate.Release();
        }

        if (frame is null || expectedGeneration != Volatile.Read(ref liveGpuGeneration))
            return null;

        if (Dispatcher.UIThread.CheckAccess())
        {
            if (expectedGeneration != Volatile.Read(ref liveGpuGeneration) || !IsLiveGpuActive)
                return null;
            ApplyLiveGpuFrame(frame, series);
        }
        else
        {
            bool applied = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (expectedGeneration != Volatile.Read(ref liveGpuGeneration) || !IsLiveGpuActive)
                    return false;
                ApplyLiveGpuFrame(frame, series);
                return true;
            });
            if (!applied)
                return null;
        }

        return frame;
    }

    private void DrainPendingHotSwapInsideGate(ILiveGpuFlowSimulator sim, long expectedGeneration)
    {
        var pending = Interlocked.Exchange(ref pendingLiveGpuHotSwap, null);
        if (pending is null || pending.Generation != expectedGeneration)
            return;

        sim.HotSwapOperatingState(
            pending.Source,
            pending.AcceptedId,
            pending.SurfaceHash,
            pending.SpeedKnots,
            pending.AlphaDeg,
            pending.Water);
    }

    private void QueueLiveGpuHotSwap()
    {
        if (!IsLiveGpuActive || liveGpuSimulator is null || controller?.Inspection is null)
            return;

        SessionView snap;
        try { snap = controller.ActiveSession.Snapshot(); }
        catch (ContractError) { return; }

        if (snap.Source is not { Length: > 0 } || string.IsNullOrEmpty(snap.SurfaceHash))
            return;

        long gen = Volatile.Read(ref liveGpuGeneration);
        liveGpuBoundSurfaceHash = snap.SurfaceHash;
        Volatile.Write(
            ref pendingLiveGpuHotSwap,
            new PendingLiveGpuHotSwap(
                snap.Source,
                snap.AcceptedId,
                snap.SurfaceHash,
                liveGpuSpeedKnots,
                liveGpuAlphaDeg,
                controller.AnalysisWater,
                gen));

        EnsurePendingLiveGpuHotSwapDraining(gen);
    }

    private void EnsurePendingLiveGpuHotSwapDraining(long expectedGeneration)
    {
        if (Interlocked.CompareExchange(ref liveGpuHotSwapInFlight, 1, 0) != 0)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                while (Volatile.Read(ref pendingLiveGpuHotSwap) is not null &&
                       expectedGeneration == Volatile.Read(ref liveGpuGeneration) &&
                       IsLiveGpuActive)
                {
                    bool needPausedFrame = false;
                    await liveGpuGate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        if (expectedGeneration != Volatile.Read(ref liveGpuGeneration) || liveGpuSimulator is not { } sim)
                            return;
                        DrainPendingHotSwapInsideGate(sim, expectedGeneration);
                        needPausedFrame = isLiveGpuPaused;
                    }
                    finally
                    {
                        liveGpuGate.Release();
                    }

                    if (needPausedFrame && Volatile.Read(ref pendingLiveGpuHotSwap) is null)
                    {
                        await StepLiveGpuInternalAsync(expectedGeneration).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is ContractError or ArgumentException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
            {
                // Transient refused edit or shutdown race is discarded cleanly without faulting the UI dispatcher.
            }
            finally
            {
                Volatile.Write(ref liveGpuHotSwapInFlight, 0);
                if (Volatile.Read(ref pendingLiveGpuHotSwap) is not null &&
                    expectedGeneration == Volatile.Read(ref liveGpuGeneration) &&
                    IsLiveGpuActive)
                {
                    EnsurePendingLiveGpuHotSwapDraining(expectedGeneration);
                }
            }
        });
    }

    private void ApplyLiveGpuFrame(LiveGpuFlowFrame frame, FlowRunSeries series)
    {
        latestLiveGpuFrame = frame;
        FlowViewport.LiveGpuFrame = frame;
        FlowViewport.Bundle = frame.Bundle;
        FlowViewport.IsFlowStale = false;

        string statusLabel = isLiveGpuPaused
            ? StudioLiveCurvesView.LiveGpuPausedLabel
            : StudioLiveCurvesView.LiveGpuInProgressLabel;
        LiveCurves.ShowLiveGpuSeries(series, statusLabel);
        LiveCurvesPointText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"Live GPU · {frame.Telemetry.SpeedKnots:0.0} kn at {frame.Telemetry.AlphaDeg:+0.0;-0.0;0.0} deg");
        LiveCurvesPointText.IsVisible = true;
        ShowLiveCurves();

        UpdateLiveGpuSectionCp(frame.Bundle);
        UpdateLiveGpuHudText(frame.Telemetry);
        controller?.SetLatestLiveGpuFrame(frame);
    }

    private void UpdateLiveGpuSectionCp(FlowArtifactBundle liveBundle)
    {
        ArgumentNullException.ThrowIfNull(liveBundle);
        UpdateSliceCardReadout(FlowViewport.SliceEta);
    }

    private FlowArtifactBundle? ActiveLiveGpuDisplayBundle()
    {
        if (!IsLiveGpuActive || latestLiveGpuFrame is not { } frame)
            return null;
        string? currentHash = controller?.Inspection?.Authored.Binding.SurfaceHash;
        if (!string.IsNullOrEmpty(currentHash) &&
            !string.Equals(frame.Bundle.Provenance.SurfaceHash, currentHash, StringComparison.Ordinal))
            return null;
        return frame.Bundle;
    }

    private void ShowLiveGpuSectionCp(FlowArtifactBundle liveFlow, FlowSectionSlice? slice)
    {
        if (slice is null)
        {
            SectionCpStateText.Text = SectionCpNoSection;
            SectionCpStateText.IsVisible = true;
            SectionCpPlot.Clear();
            ShowPlottedValues();
            return;
        }

        SectionCpStateText.Text = "";
        SectionCpStateText.IsVisible = false;
        FlowFieldNoteText.Text = "";
        FlowFieldNoteText.IsVisible = false;

        var (local, unavailable) = LocalSectionForLiveGpu(liveFlow, slice.Eta);
        SectionCpPlot.Show(slice, local, unavailable, isLiveGpuPreview: true);
        ShowPlottedValues();
    }

    private (PanelResult? Local, string? Unavailable) LocalSectionForLiveGpu(FlowArtifactBundle flow, double eta)
    {
        var prov = flow.Provenance;
        string opKey = string.Create(
            CultureInfo.InvariantCulture,
            $"{prov.SurfaceHash}:{prov.SpeedMps:0.00}:{prov.AlphaDeg:0.00}:{prov.WaterRhoKgPerM3:0.0}:{prov.DepthRefMeters ?? 0.45:0.00}");

        if (liveGpuSectionSolver is not { } known || !string.Equals(known.OpKey, opKey, StringComparison.Ordinal))
        {
            if (controller is null) return (null, null);
            byte[] source;
            try { source = controller.ActiveSession.Snapshot().Source; }
            catch (ContractError) { return (null, null); }
            liveGpuSectionSolver = (opKey, null, null, false);
            liveGpuSectionLocal = null;
            _ = BuildLiveGpuSectionSolverAsync(opKey, flow, source);
            return (null, SectionCpLocalWorking);
        }

        if (!known.Built) return (null, SectionCpLocalWorking);
        if (known.Solver is not { } solver) return (null, known.Unavailable);
        if (liveGpuSectionLocal is { } cached &&
            string.Equals(cached.OpKey, opKey, StringComparison.Ordinal) &&
            Math.Abs(cached.Eta - eta) <= 1e-6)
            return (cached.Local, cached.Unavailable);

        liveGpuSectionAsked = (opKey, eta);
        if (liveGpuSectionSolveTask.IsCompleted)
            liveGpuSectionSolveTask = SolveAskedLiveGpuSectionAsync(solver);
        return (null, SectionCpLocalWorking);
    }

    private async Task BuildLiveGpuSectionSolverAsync(string opKey, FlowArtifactBundle flow, byte[] source)
    {
        (StudioFlowCharts.LocalSectionSolver? Solver, string? Unavailable) built;
        try { built = await SectionSolverFactory(source, flow.Provenance); }
        catch (Exception ex) when (ex is ContractError or ArgumentException or InvalidOperationException) { built = (null, null); }
        if (!string.Equals(liveGpuSectionSolver?.OpKey, opKey, StringComparison.Ordinal)) return;
        liveGpuSectionSolver = (opKey, built.Solver, CleanReason(built.Unavailable), true);
        if (IsLiveGpuActive)
            UpdateSliceCardReadout(FlowViewport.SliceEta);
    }

    private async Task SolveAskedLiveGpuSectionAsync(StudioFlowCharts.LocalSectionSolver solver)
    {
        while (liveGpuSectionAsked is { } next &&
               ReferenceEquals(liveGpuSectionSolver?.Solver, solver) &&
               (liveGpuSectionLocal is not { } solved ||
                !string.Equals(solved.OpKey, next.OpKey, StringComparison.Ordinal) ||
                Math.Abs(solved.Eta - next.Eta) > 1e-6))
        {
            var (local, why) = await Task.Run(() => StudioSectionCpPlotView.LocalAt(solver, next.Eta));
            liveGpuSectionLocal = (next.OpKey, next.Eta, local, CleanReason(why));
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (IsLiveGpuActive)
                UpdateSliceCardReadout(FlowViewport.SliceEta);
        });
    }

    private async Task<StudioCommandOutcome> ExecuteVisualizeCommandAsync(StudioSlashCommand.Visualize vis)
    {
        string action = (vis.Action ?? "start").Trim().ToLowerInvariant();
        switch (action)
        {
            case "stop":
            {
                bool wasActive = IsLiveGpuActive;
                StopLiveGpuFlow(restoreStaticPreview: true);
                string stopReceipt = wasActive
                    ? "Stopped live GPU fluid exploration and restored static wing diagnostics."
                    : "Live GPU fluid exploration is already stopped.";
                return new StudioCommandOutcome(
                    true,
                    false,
                    "visualize",
                    stopReceipt,
                    AcceptedId: controller?.Inspection?.Authored.Binding.AcceptedId,
                    SurfaceHash: controller?.Inspection?.Authored.Binding.SurfaceHash,
                    RequestedLens: "Flow");
            }

            case "pause":
            {
                if (!IsLiveGpuActive || liveGpuSimulator is not { } sim)
                    return new StudioCommandOutcome(
                        false,
                        false,
                        "visualize",
                        "Live GPU fluid exploration is not active. Run /visualize to start.",
                        RefusalCode: "STU-LIVE-INACTIVE");

                isLiveGpuPaused = true;
                UpdateLiveGpuTimerState();
                LiveCurves.ShowLiveGpuSeries(sim.RunSeries, StudioLiveCurvesView.LiveGpuPausedLabel);
                if (latestLiveGpuFrame is { } last)
                    UpdateLiveGpuHudText(last.Telemetry with { IsPaused = true });
                SyncLiveGpuControls();
                return new StudioCommandOutcome(
                    true,
                    false,
                    "visualize",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Paused live GPU fluid exploration at step {sim.TotalSteps} ({liveGpuSpeedKnots:0.0} kn, {liveGpuAlphaDeg:+0.0;-0.0;0.0} deg)."),
                    AcceptedId: controller?.Inspection?.Authored.Binding.AcceptedId,
                    SurfaceHash: controller?.Inspection?.Authored.Binding.SurfaceHash,
                    RequestedLens: "Flow");
            }

            case "resume":
            {
                if (!IsLiveGpuActive || liveGpuSimulator is null)
                    return new StudioCommandOutcome(
                        false,
                        false,
                        "visualize",
                        "Live GPU fluid exploration is not active. Run /visualize to start.",
                        RefusalCode: "STU-LIVE-INACTIVE");

                isLiveGpuPaused = false;
                if (vis.SpeedKnots is { } spd) liveGpuSpeedKnots = Math.Clamp(spd, 4.0, 45.0);
                if (vis.AlphaDeg is { } alp) liveGpuAlphaDeg = Math.Clamp(alp, -8.0, 18.0);
                if (vis.SpeedKnots.HasValue || vis.AlphaDeg.HasValue)
                    HotSwapLiveGpuOperatingPoint();
                if (vis.Preset is { } preset)
                    ApplyFlowVisualizationPreset(preset);

                SyncLiveGpuControls();
                UpdateLiveGpuTimerState();
                var resumedFrame = await PumpLiveGpuFrameOnceAsync();
                int stepCount = resumedFrame?.Telemetry.TotalSteps ?? liveGpuSimulator?.TotalSteps ?? 0;
                return new StudioCommandOutcome(
                    true,
                    false,
                    "visualize",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Resumed live GPU fluid exploration at {liveGpuSpeedKnots:0.0} kn, {liveGpuAlphaDeg:+0.0;-0.0;0.0} deg (step {stepCount})."),
                    AcceptedId: controller?.Inspection?.Authored.Binding.AcceptedId,
                    SurfaceHash: controller?.Inspection?.Authored.Binding.SurfaceHash,
                    RequestedLens: "Flow");
            }

            case "reset":
            {
                if (!IsLiveGpuActive || liveGpuSimulator is not { } sim)
                    return new StudioCommandOutcome(
                        false,
                        false,
                        "visualize",
                        "Live GPU fluid exploration is not active. Run /visualize to start.",
                        RefusalCode: "STU-LIVE-INACTIVE");

                await liveGpuGate.WaitAsync();
                try
                {
                    if (ReferenceEquals(sim, liveGpuSimulator))
                        sim.ResetFlow();
                }
                finally
                {
                    liveGpuGate.Release();
                }

                LiveCurves.Reset();
                await PumpLiveGpuFrameOnceAsync();
                return new StudioCommandOutcome(
                    true,
                    false,
                    "visualize",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Reset live GPU fluid wake at {liveGpuSpeedKnots:0.0} kn, {liveGpuAlphaDeg:+0.0;-0.0;0.0} deg."),
                    AcceptedId: controller?.Inspection?.Authored.Binding.AcceptedId,
                    SurfaceHash: controller?.Inspection?.Authored.Binding.SurfaceHash,
                    RequestedLens: "Flow");
            }

            case "status":
            {
                if (!IsLiveGpuActive || liveGpuSimulator is not { } sim)
                    return new StudioCommandOutcome(
                        true,
                        false,
                        "visualize",
                        "Live GPU fluid exploration is inactive. Run /visualize to explore transient 3D flow.",
                        RequestedLens: "Flow");

                var dims = sim.GridDimensions;
                string stateWord = isLiveGpuPaused ? "paused" : "running";
                string metricsPart = latestLiveGpuFrame is { } f
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $" · Cl {f.Telemetry.Cl:0.000} · Cd {f.Telemetry.Cd:0.0000} · min Cp {f.Telemetry.MinCp:0.00}")
                    : "";
                string statusText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Live GPU preview {stateWord} ({dims.Nx}x{dims.Ny}x{dims.Nz}, step {sim.TotalSteps}, {liveGpuSpeedKnots:0.0} kn, {liveGpuAlphaDeg:+0.0;-0.0;0.0} deg){metricsPart}.");
                return new StudioCommandOutcome(
                    true,
                    false,
                    "visualize",
                    statusText,
                    AcceptedId: controller?.Inspection?.Authored.Binding.AcceptedId,
                    SurfaceHash: controller?.Inspection?.Authored.Binding.SurfaceHash,
                    RequestedLens: "Flow");
            }

            case "start":
            default:
            {
                if (controller?.Inspection is null)
                {
                    SyncLiveGpuControls();
                    return new StudioCommandOutcome(
                        false,
                        false,
                        "visualize",
                        "Open or seed a hydrofoil before starting live GPU fluid exploration.",
                        RefusalCode: "DOC-EMPTY");
                }

                if (IsSolveRunning || confirmingSolve || IsLiveRunActive || controller is { CfdRunInProgress: true })
                {
                    SyncLiveGpuControls();
                    return new StudioCommandOutcome(
                        false,
                        false,
                        "visualize",
                        "A 3D OpenFOAM simulation is running. Wait for it to finish or stop it before starting live GPU exploration.",
                        RefusalCode: "STU-SOLVE-BUSY");
                }

                SetRightSurface(StudioRightSurface.Flow3D);
                if (vis.Preset is { } requestedPreset)
                    ApplyFlowVisualizationPreset(requestedPreset);

                SessionView snap;
                try { snap = controller.ActiveSession.Snapshot(); }
                catch (ContractError ex)
                {
                    SyncLiveGpuControls();
                    return new StudioCommandOutcome(
                        false,
                        false,
                        "visualize",
                        SanitizeUserText(ex.Reason ?? ex.Message),
                        RefusalCode: ex.Code);
                }

                ILiveGpuFlowSimulator? activeSim;
                if (!IsLiveGpuActive)
                {
                    var (initSpeedKn, initAlphaDeg) = ResolveInitialLiveOperatingPoint(
                        snap.SurfaceHash,
                        vis.SpeedKnots,
                        vis.AlphaDeg);
                    liveGpuSpeedKnots = initSpeedKn;
                    liveGpuAlphaDeg = initAlphaDeg;

                    var factory = LiveGpuSimulatorFactoryOverride ?? LiveGpuSimulatorFactory.Create;
                    var created = factory(LiveGpuOptionsOverride);
                    try
                    {
                        created.HotSwapOperatingState(
                            snap.Source,
                            snap.AcceptedId,
                            snap.SurfaceHash,
                            liveGpuSpeedKnots,
                            liveGpuAlphaDeg,
                            controller.AnalysisWater);
                    }
                    catch (Exception ex) when (ex is ContractError or ArgumentException or InvalidOperationException)
                    {
                        created.Dispose();
                        SyncLiveGpuControls();
                        string reason = ex is ContractError ce ? (ce.Reason ?? ce.Message) : ex.Message;
                        string code = ex is ContractError ceCode ? ceCode.Code : "STU-LIVE-FAILED";
                        return new StudioCommandOutcome(
                            false,
                            false,
                            "visualize",
                            SanitizeUserText(reason),
                            RefusalCode: code);
                    }
                    catch
                    {
                        created.Dispose();
                        SyncLiveGpuControls();
                        throw;
                    }

                    Interlocked.Increment(ref liveGpuGeneration);
                    Volatile.Write(ref pendingLiveGpuHotSwap, null);
                    liveGpuSimulator = created;
                    activeSim = created;
                    liveGpuBoundSurfaceHash = snap.SurfaceHash;
                    isLiveGpuPaused = false;
                    BeginSidePaneRun();
                }
                else
                {
                    activeSim = liveGpuSimulator;
                    if (vis.SpeedKnots is { } spd) liveGpuSpeedKnots = Math.Clamp(spd, 4.0, 45.0);
                    if (vis.AlphaDeg is { } alp) liveGpuAlphaDeg = Math.Clamp(alp, -8.0, 18.0);
                    isLiveGpuPaused = false;
                    HotSwapLiveGpuOperatingPoint();
                }

                SyncLiveGpuControls();
                UpdateLiveGpuTimerState();
                var initialFrame = await PumpLiveGpuFrameOnceAsync();
                if (activeSim is null || !ReferenceEquals(liveGpuSimulator, activeSim))
                {
                    return new StudioCommandOutcome(
                        false,
                        false,
                        "visualize",
                        "Live GPU fluid exploration was stopped while starting.",
                        RefusalCode: "STU-LIVE-CANCELLED");
                }

                var grid = activeSim.GridDimensions;
                int steps = initialFrame?.Telemetry.TotalSteps ?? activeSim.TotalSteps;
                string startReceipt = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Live GPU fluid preview active ({grid.Nx}x{grid.Ny}x{grid.Nz} lattice, {liveGpuSpeedKnots:0.0} kn, {liveGpuAlphaDeg:+0.0;-0.0;0.0} deg, step {steps}).");
                return new StudioCommandOutcome(
                    true,
                    false,
                    "visualize",
                    startReceipt,
                    AcceptedId: snap.AcceptedId,
                    SurfaceHash: snap.SurfaceHash,
                    RequestedLens: "Flow");
            }
        }
    }

    private (double SpeedKnots, double AlphaDeg) ResolveInitialLiveOperatingPoint(
        string currentSurfaceHash,
        double? explicitSpeedKnots,
        double? explicitAlphaDeg)
    {
        double speedKn = 16.0;
        double alphaDeg = 3.5;

        if (latestFlowBundle is { } flow &&
            string.Equals(flow.Provenance.SurfaceHash, currentSurfaceHash, StringComparison.Ordinal))
        {
            speedKn = flow.Provenance.SpeedMps / DisciplinePresets.KnotsToMps;
            alphaDeg = flow.Provenance.AlphaDeg;
        }
        else if (activeWingBrief is { OperatingTargets.Count: > 0 } wb)
        {
            speedKn = wb.OperatingTargets[wb.OperatingTargets.Count / 2].SpeedKn;
            if (latestLocalEval is { } wEval && string.Equals(wEval.SurfaceHash, currentSurfaceHash, StringComparison.Ordinal))
                alphaDeg = wEval.AlphaDeg;
        }
        else
        {
            bool seededSpeedFromBrief = false;
            if (activeFoilReq is { } req)
            {
                var speedObj = req.FindObjective("cruise_speed")
                               ?? req.FindObjective("top_speed")
                               ?? req.FindObjective("cavitation_ceiling")
                               ?? req.FindObjective("takeoff_speed");
                if (speedObj?.Quantity is { } qty && double.IsFinite(qty.Value) && qty.Value > 0)
                {
                    double candidateKn = string.Equals(qty.Unit, "m/s", StringComparison.OrdinalIgnoreCase)
                        ? qty.Value / DisciplinePresets.KnotsToMps
                        : qty.Value;
                    if (candidateKn is >= 4.0 and <= 45.0)
                    {
                        speedKn = candidateKn;
                        seededSpeedFromBrief = true;
                    }
                }
            }

            if (latestLocalEval is { } local &&
                string.Equals(local.SurfaceHash, currentSurfaceHash, StringComparison.Ordinal))
            {
                if (!seededSpeedFromBrief)
                    speedKn = local.SpeedMps / DisciplinePresets.KnotsToMps;
                alphaDeg = local.AlphaDeg;
            }
        }

        if (explicitSpeedKnots is { } s && double.IsFinite(s))
            speedKn = s;
        if (explicitAlphaDeg is { } a && double.IsFinite(a))
            alphaDeg = a;

        return (Math.Clamp(speedKn, 4.0, 45.0), Math.Clamp(alphaDeg, -8.0, 18.0));
    }

    private void SyncLiveGpuWithActiveGeometry(string currentSurfaceHash)
    {
        if (!IsLiveGpuActive || string.IsNullOrEmpty(currentSurfaceHash))
            return;
        if (!string.Equals(liveGpuBoundSurfaceHash, currentSurfaceHash, StringComparison.Ordinal))
            HotSwapLiveGpuGeometry();
    }

    /// <summary>
    /// Queues a single-flight off-thread hot-swap of the active FoilDSL wing geometry into the running
    /// <see cref="ILiveGpuFlowSimulator"/> without blocking the UI thread or resetting <see cref="ILiveGpuFlowSimulator.TotalSteps"/>.
    /// </summary>
    public void HotSwapLiveGpuGeometry() => QueueLiveGpuHotSwap();

    private void HotSwapLiveGpuOperatingPoint() => QueueLiveGpuHotSwap();

    /// <summary>
    /// Cleanly stops the background Live GPU stepping timer, disposes the simulator, clears <c>FlowViewport.LiveGpuFrame</c>,
    /// and optionally restores <c>latestFlowBundle</c> or the static local flow preview.
    /// </summary>
    public void StopLiveGpuFlow(bool restoreStaticPreview)
    {
        Interlocked.Increment(ref liveGpuGeneration);
        Volatile.Write(ref pendingLiveGpuHotSwap, null);
        liveGpuTimer?.Stop();

        var sim = liveGpuSimulator;
        liveGpuSimulator = null;
        isLiveGpuPaused = false;
        liveGpuBoundSurfaceHash = null;
        latestLiveGpuFrame = null;
        liveGpuSectionSolver = null;
        liveGpuSectionLocal = null;
        liveGpuSectionAsked = null;

        if (sim is not null)
        {
            liveGpuGate.Wait();
            try { sim.Dispose(); }
            finally { liveGpuGate.Release(); }
        }

        FlowViewport.LiveGpuFrame = null;
        SyncLiveGpuControls();

        if (!IsSolveRunning && !IsLiveRunActive)
        {
            LiveCurves.Reset();
            LiveCurves.IsVisible = false;
            LiveCurvesPointText.IsVisible = false;
            LiveCurvesEmptyText.IsVisible = true;
        }

        if (restoreStaticPreview)
        {
            if (latestFlowBundle is not null)
            {
                FlowViewport.Bundle = latestFlowBundle;
                bool stale = controller?.Inspection is { } insp &&
                             !string.Equals(latestFlowBundle.Provenance.SurfaceHash, insp.Authored.Binding.SurfaceHash, StringComparison.Ordinal);
                FlowViewport.IsFlowStale = stale;
            }
            else
            {
                FlowViewport.Bundle = null;
                FlowViewport.IsFlowStale = false;
                RefreshLocalFlowPreview();
            }
            UpdateSliceCardReadout(FlowViewport.SliceEta);
        }
    }

    private string BuildVerifyInOpenFoamSlashCommand()
    {
        double spd = Math.Round(Math.Clamp(liveGpuSpeedKnots, StudioSolvePlan.MinKnots, StudioSolvePlan.MaxKnots), 1);
        double alpha = Math.Round(Math.Clamp(liveGpuAlphaDeg, -8.0, 18.0), 1);
        return string.Create(CultureInfo.InvariantCulture, $"/solve --points {spd:0.0}kn@{alpha:0.0}deg");
    }

    private (string Label, string Command) BuildLiveGpuStage2QuickAnswer(double speedKnots, double alphaDeg)
    {
        double spd = Math.Round(Math.Clamp(speedKnots, StudioSolvePlan.MinKnots, StudioSolvePlan.MaxKnots), 1);
        double alpha = Math.Round(Math.Clamp(alphaDeg, -8.0, 18.0), 1);
        double depthCm = Math.Round((activeWingBrief?.DepthM ?? 0.45) * 100.0, 0);
        if (depthCm <= 0) depthCm = 45;
        string waterKind = string.Equals(activeFoilReq?.Water.Kind, "fresh", StringComparison.OrdinalIgnoreCase)
            ? "fresh"
            : "salt";
        double tempC = activeFoilReq?.Water.Temp is { } tq && double.IsFinite(tq.Value) ? tq.Value : 15.0;

        string label = string.Create(
            CultureInfo.InvariantCulture,
            $"Use {spd:0.0} kn · {alpha:+0.0;-0.0;0.0} deg · {depthCm:0} cm · {waterKind} {tempC:0} C");
        string command = string.Create(
            CultureInfo.InvariantCulture,
            $"{spd:0.0} kn at {alpha:0.0} deg at {depthCm:0} cm depth in {waterKind} water at {tempC:0} C");
        return (label, command);
    }

    private void SyncLiveGpuControls()
    {
        bool active = IsLiveGpuActive;
        syncingLiveGpuControls = true;
        try
        {
            LiveGpuFlowToggleChip.IsChecked = active;
            LiveGpuControlStrip.IsVisible = active;
            LiveGpuPlayPauseButton.Content = isLiveGpuPaused ? "Resume" : "Pause";
            AutomationProperties.SetName(
                LiveGpuPlayPauseButton,
                isLiveGpuPaused ? "Resume live GPU fluid simulation" : "Pause live GPU fluid simulation");
            LiveGpuSpeedSlider.Value = Math.Clamp(liveGpuSpeedKnots, LiveGpuSpeedSlider.Minimum, LiveGpuSpeedSlider.Maximum);
            LiveGpuAlphaSlider.Value = Math.Clamp(liveGpuAlphaDeg, LiveGpuAlphaSlider.Minimum, LiveGpuAlphaSlider.Maximum);
            LiveGpuSpeedText.Text = FormatLiveGpuSpeed(liveGpuSpeedKnots);
            LiveGpuAlphaText.Text = FormatLiveGpuAlpha(liveGpuAlphaDeg);
            if (!active)
                LiveGpuHudText.Text = "";
        }
        finally
        {
            syncingLiveGpuControls = false;
        }
    }

    private void UpdateLiveGpuHudText(LiveGpuSimulationTelemetry tel)
    {
        string backendTag = tel.IsHardwareGpu ? "GPU" : "CPU preview";
        string pausedSuffix = tel.IsPaused ? " · paused" : "";
        LiveGpuHudText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"{backendTag} {tel.Nx}x{tel.Ny}x{tel.Nz} · step {tel.TotalSteps} · {tel.Mlups:0.0} MLUPS · Cl {tel.Cl:+0.000;-0.000;0.000} · Cd {tel.Cd:0.0000} · min Cp {tel.MinCp:0.00}{pausedSuffix}");
    }

    private static string FormatLiveGpuSpeed(double speedKnots) =>
        string.Create(CultureInfo.InvariantCulture, $"{speedKnots:0.0} kn");

    private static string FormatLiveGpuAlpha(double alphaDeg) =>
        string.Create(CultureInfo.InvariantCulture, $"{alphaDeg:+0.0;-0.0;0.0} deg");
}
