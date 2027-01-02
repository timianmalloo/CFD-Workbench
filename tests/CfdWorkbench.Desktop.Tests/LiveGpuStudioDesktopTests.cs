using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Results;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 7B Track G2 Desktop verification suite (<c>--studio-viewport</c>):
/// proves composable multi-fidelity Live GPU 3D viewport rendering (particle comet trails + depth-sorted iso-cloud splats),
/// <c>E10</c> tier provenance badge separation, live side-pane <c>rho_rms</c> / <c>Cl(t)</c> / <c>Cd(t)</c> curves,
/// live geometry hot-swap on <c>/edit</c> without resetting <c>TotalSteps</c>, <c>/analyze</c> + <c>/explain</c> + <c>/solve</c>
/// continuity in one shared session context, Area 6 <c>Results</c> snapshot handoff, and clean copy / disposal / preview restore.
/// </summary>
public static partial class LiveGpuStudioDesktopTests
{
    private static readonly LiveGpuSimulatorOptions CompactTestOptions = new(
        GridPreset: LiveGpuGridPreset.Compact,
        SubStepsPerFrame: 4,
        ParticleCount: 96,
        DepthRefMeters: 0.45,
        AllowHardwareGpu: false);

    public static void Run()
    {
        DesktopChecks.Check(
            "StudioLiveGpu_Progression_SeedAnalyzeVisualizeEditAndSolveHandoff",
            CheckProgressionSeedAnalyzeVisualizeEditAndSolveHandoff);
        DesktopChecks.Check(
            "StudioLiveGpu_ResultsHandoff_PreservesSnapshotAndE10ProvenanceBadge",
            CheckResultsHandoffPreservesSnapshotAndE10Badge);
        DesktopChecks.Check(
            "StudioLiveGpu_CopyAndStopCleanup_DisposesAndRestoresPreview",
            CheckCopyAndStopCleanupDisposesAndRestoresPreview);
        DesktopChecks.Check(
            "StudioLiveGpu_VisibilityPauseStartFailureAndE10Labels",
            CheckVisibilityPauseStartFailureAndE10Labels);
        DesktopChecks.Check(
            "StudioLiveGpu_Slice2DVisualizer_SpanDragAll5ModesForceVectorsAndPitchYawSliders",
            CheckSlice2DVisualizerSpanDragModesForceVectorsAndPitchYaw);
        RunNumbers();
    }

    private static void CheckProgressionSeedAnalyzeVisualizeEditAndSolveHandoff()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView
        {
            Width = 1280,
            Height = 820,
            LiveGpuOptionsOverride = CompactTestOptions,
            SectionSolverFactory = (_, _) => Task.FromResult<(StudioFlowCharts.LocalSectionSolver?, string?)>((null, null))
        };
        var window = new Window { Content = studio, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            studio.BindController(controller);
            WaitIdle(controller, window);

            // 1. Seed candidate wing (/seed wingfoil-freeride) and run local physics (/analyze).
            var seedOut = PumpTask(studio.ExecuteCommandAsync("/seed wingfoil-freeride"));
            WaitIdle(controller, window);
            if (!seedOut.Succeeded || controller.Inspection is null)
                throw new InvalidOperationException($"Expected /seed wingfoil-freeride to succeed, got: {seedOut.ReceiptLine}");

            // Verify AiNextActionsBar offers 1-click Visualize live flow (GPU) follow-up.
            bool hasVisualizeFollowUp = studio.GetLogicalDescendants()
                .OfType<AiNextActionsBar>()
                .SelectMany(b => b.ActionButtons)
                .Any(btn => string.Equals(btn.Content as string, "Visualize live flow (GPU)", StringComparison.Ordinal));
            if (!hasVisualizeFollowUp)
                throw new InvalidOperationException("AiNextActionsBar missing 'Visualize live flow (GPU)' 1-click follow-up action.");

            var analyzeBefore = PumpTask(studio.ExecuteCommandAsync("/analyze"));
            WaitIdle(controller, window);
            if (!analyzeBefore.Succeeded || !analyzeBefore.ReceiptLine.Contains("Accepted foil at ", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected initial /analyze local summary, got: {analyzeBefore.ReceiptLine}");

            // 2. Start composable Live GPU simulation (/visualize 18kn 4deg) and pump two deterministic frames.
            var visOut = PumpTask(studio.ExecuteCommandAsync("/visualize 18kn 4deg"));
            WaitIdle(controller, window);
            if (!visOut.Succeeded || !studio.IsLiveGpuActive || studio.IsLiveGpuPaused)
                throw new InvalidOperationException($"Expected /visualize 18kn 4deg to activate live GPU mode, got: {visOut.ReceiptLine}");

            var frame1 = PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            var frame2 = PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            WaitIdle(controller, window);
            if (frame1 is null || frame2 is null)
                throw new InvalidOperationException("PumpLiveGpuFrameOnceAsync returned null while Live GPU was active.");

            var toggleChip = studio.FindControl<ToggleButton>("LiveGpuFlowToggleChip")
                ?? throw new InvalidOperationException("LiveGpuFlowToggleChip missing.");
            var controlStrip = studio.FindControl<Border>("LiveGpuControlStrip")
                ?? throw new InvalidOperationException("LiveGpuControlStrip missing.");
            var liveCurves = studio.FindControl<StudioLiveCurvesView>("LiveCurves")
                ?? throw new InvalidOperationException("LiveCurves missing.");
            var verifySolveBtn = studio.FindControl<Button>("LiveGpuVerifySolveButton")
                ?? throw new InvalidOperationException("LiveGpuVerifySolveButton missing.");

            if (toggleChip.IsChecked != true || !controlStrip.IsVisible)
                throw new InvalidOperationException($"Expected LiveGpuFlowToggleChip checked and LiveGpuControlStrip visible (checked={toggleChip.IsChecked}, strip={controlStrip.IsVisible}).");
            if (!(Math.Abs(studio.LiveGpuSpeedKnots - 18.0) <= 1e-6) || !(Math.Abs(studio.LiveGpuAlphaDeg - 4.0) <= 1e-6))
                throw new InvalidOperationException($"Expected operating point (18.0 kn, +4.0 deg), got ({studio.LiveGpuSpeedKnots}, {studio.LiveGpuAlphaDeg}).");

            var stats = RenderViewport(studio.Viewport);
            if (stats.LiveParticleTrailCount <= 0 || stats.LiveIsoCloudSplatCount <= 0)
                throw new InvalidOperationException($"Expected LiveParticleTrailCount > 0 and LiveIsoCloudSplatCount > 0, got trails={stats.LiveParticleTrailCount}, splats={stats.LiveIsoCloudSplatCount}.");
            if (studio.Viewport.LastProvenanceTierBadge != LiveGpuProvenance.CompactBadgeLabel)
                throw new InvalidOperationException($"E10 provenance badge mismatch: expected '{LiveGpuProvenance.CompactBadgeLabel}', got '{studio.Viewport.LastProvenanceTierBadge}'.");

            if (!liveCurves.IsVisible || liveCurves.Series.Cl is not null || liveCurves.Series.Cd is not null || liveCurves.Series.Residuals.Count == 0)
                throw new InvalidOperationException($"LiveCurves not populated during Live GPU flow (visible={liveCurves.IsVisible}, cl={liveCurves.Series.Cl is not null}).");
            if (liveCurves.StatusText != StudioLiveCurvesView.LiveGpuInProgressLabel)
                throw new InvalidOperationException($"Expected LiveCurves status '{StudioLiveCurvesView.LiveGpuInProgressLabel}', got '{liveCurves.StatusText}'.");

            // Verify E10 SectionCpPlot series labels use Live GPU preview (never "CFD, suction side").
            var sectionCpPlot = studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")
                ?? throw new InvalidOperationException("SectionCpPlot missing.");
            var plottedNames = sectionCpPlot.Model?.Plots.SelectMany(p => p.Series).Select(s => s.Name).ToArray() ?? [];
            if (!plottedNames.Contains(StudioFlowCharts.LiveGpuUpper, StringComparer.Ordinal) ||
                plottedNames.Contains(StudioFlowCharts.CfdUpper, StringComparer.Ordinal))
            {
                throw new InvalidOperationException($"SectionCpPlot mislabeled Live GPU pressure series: [{string.Join(", ", plottedNames)}].");
            }

            // 3. Switch all 5 flow preset chips live while IsLiveGpuActive == true.
            string[] presetChips =
            [
                "FlowPresetVelocityForcesChip",
                "FlowPresetPressureSepChip",
                "FlowPresetStreamlinesSliceChip",
                "FlowPresetTipVorticesChip",
                "FlowPresetCavitationChip"
            ];
            foreach (string chipName in presetChips)
            {
                var chip = studio.FindControl<ToggleButton>(chipName)
                    ?? throw new InvalidOperationException($"Preset chip '{chipName}' missing.");
                chip.IsChecked = true;
                chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, chip));
                WaitIdle(controller, window);

                var presetStats = RenderViewport(studio.Viewport);
                if (!studio.IsLiveGpuActive || studio.Viewport.Bundle is not { IsLiveGpuSimulation: true })
                    throw new InvalidOperationException($"Switching '{chipName}' lost Live GPU simulation bundle.");
                if (studio.Viewport.LastProvenanceTierBadge != LiveGpuProvenance.CompactBadgeLabel)
                    throw new InvalidOperationException($"Switching '{chipName}' lost E10 Live GPU badge ('{studio.Viewport.LastProvenanceTierBadge}').");
                if (presetStats.LiveParticleTrailCount <= 0)
                    throw new InvalidOperationException($"Expected LiveParticleTrailCount > 0 under preset '{chipName}', got {presetStats.LiveParticleTrailCount}.");
            }

            // 4. Edit geometry live via /edit washout -0.5deg and verify hot-swap WITHOUT resetting TotalSteps.
            int stepsBeforeEdit = studio.LatestLiveGpuFrame!.Telemetry.TotalSteps;
            string? hashBeforeEdit = controller.Inspection.Authored.Binding.SurfaceHash;

            var editOut = PumpTask(studio.ExecuteCommandAsync("/edit washout -0.5deg"));
            WaitIdle(controller, window);
            if (!editOut.Succeeded || !studio.IsLiveGpuActive)
                throw new InvalidOperationException($"Expected /edit washout -0.5deg to succeed with Live GPU active, got: {editOut.ReceiptLine}");

            string? hashAfterEdit = controller.Inspection.Authored.Binding.SurfaceHash;
            if (string.Equals(hashBeforeEdit, hashAfterEdit, StringComparison.Ordinal))
                throw new InvalidOperationException("Geometry SurfaceHash did not change after /edit washout -0.5deg.");

            var postEditFrame = PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            WaitIdle(controller, window);
            if (postEditFrame is null)
                throw new InvalidOperationException("Post-edit PumpLiveGpuFrameOnceAsync returned null.");
            if (postEditFrame.Telemetry.GeometryUpdates < 2)
                throw new InvalidOperationException($"Expected in-place geometry hot-swap GeometryUpdates >= 2, got {postEditFrame.Telemetry.GeometryUpdates}.");
            if (postEditFrame.Telemetry.TotalSteps <= stepsBeforeEdit)
                throw new InvalidOperationException($"Expected TotalSteps to continue increasing across live edit (before={stepsBeforeEdit}, after={postEditFrame.Telemetry.TotalSteps}).");
            if (!string.Equals(postEditFrame.Bundle.Provenance.SurfaceHash, hashAfterEdit, StringComparison.Ordinal))
                throw new InvalidOperationException("Hot-swapped Live GPU frame did not bind to the edited SurfaceHash.");

            // 5. Run /analyze while Live GPU is active -> includes transient GPU reading in the shared session context.
            var analyzeDuring = PumpTask(studio.ExecuteCommandAsync("/analyze"));
            WaitIdle(controller, window);
            if (!analyzeDuring.Succeeded ||
                !analyzeDuring.ReceiptLine.Contains("Live GPU preview at 18.0 kn, +4.0 deg", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Expected /analyze to include transient Live GPU reading, got:\n{analyzeDuring.ReceiptLine}");
            }

            var historyOut = PumpTask(studio.ExecuteCommandAsync("/history"));
            WaitIdle(controller, window);
            if (!historyOut.Succeeded || !historyOut.ReceiptLine.Contains("/visualize 18kn 4deg", StringComparison.Ordinal))
                throw new InvalidOperationException($"/history did not include /visualize turn:\n{historyOut.ReceiptLine}");

            // 6. Click LiveGpuVerifySolveButton -> stops Live GPU cleanly and opens the Stage-2 OpenFOAM setup, which asks the speed
            // (FR-196: the old pre-seed at 18 kn answered a question the person was never asked). The 18 kn point is the quick answer.
            verifySolveBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, verifySolveBtn));
            WaitIdle(controller, window);

            var stage2Card = studio.FindControl<Border>("Stage2GrillCard")
                ?? throw new InvalidOperationException("Stage2GrillCard missing.");
            if (studio.IsLiveGpuActive || toggleChip.IsChecked == true || controlStrip.IsVisible)
                throw new InvalidOperationException("LiveGpuVerifySolveButton did not stop and hide Live GPU controls.");
            if (studio.UxState != StudioUxState.CfdGrilling || !stage2Card.IsVisible)
                throw new InvalidOperationException($"Expected transition into Stage-2 CfdGrilling, got UxState={studio.UxState}, cardVisible={stage2Card.IsVisible}.");
            if (studio.ActiveSimReqStep is not { MissingSlot: "speed", Draft.Speeds.Count: 0 } ||
                studio.FindControl<Button>("Stage2QuickAnswerButton")?.Content is not string quick || !quick.Contains("18.0 kn", StringComparison.Ordinal))
                throw new InvalidOperationException("Stage-2 OpenFOAM setup must ask the speed and offer the 18.0 kn Live GPU point as the quick answer.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckResultsHandoffPreservesSnapshotAndE10Badge()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView
        {
            Width = 1280,
            Height = 800,
            LiveGpuOptionsOverride = CompactTestOptions,
            SectionSolverFactory = (_, _) => Task.FromResult<(StudioFlowCharts.LocalSectionSolver?, string?)>((null, null))
        };
        var resultsView = new ResultsWorkspaceView { Width = 1280, Height = 800 };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            studio.BindController(controller);
            WaitIdle(controller, window);

            PumpTask(studio.ExecuteCommandAsync("/seed wingfoil-race"));
            PumpTask(studio.ExecuteCommandAsync("/visualize 19kn 3.5deg"));
            PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            WaitIdle(controller, window);

            if (controller.LatestLiveGpuFrame is null || controller.IsLatestLiveGpuFrameStale)
                throw new InvalidOperationException("WorkbenchController did not retain fresh LatestLiveGpuFrame from Studio.");

            // Switch window content to Area 6 ResultsWorkspaceView bound to the same shared WorkbenchController.
            window.Content = resultsView;
            resultsView.Bind(controller);
            WaitIdle(controller, window);

            var canvas = resultsView.FindControl<ResultsFieldCanvas>("FieldCanvas")
                ?? throw new InvalidOperationException("FieldCanvas missing in ResultsWorkspaceView.");
            var tierBadgeText = resultsView.FindControl<TextBlock>("ResultsPresetTierBadgeText")
                ?? throw new InvalidOperationException("ResultsPresetTierBadgeText missing.");
            var provEvidenceText = resultsView.FindControl<TextBlock>("ProvEvidenceLabelText")
                ?? throw new InvalidOperationException("ProvEvidenceLabelText missing.");
            var btnVortices = resultsView.FindControl<Button>("ResultsPresetWingtipVorticesButton")
                ?? throw new InvalidOperationException("ResultsPresetWingtipVorticesButton missing.");

            // Render initial auto-adopted snapshot and then select Wingtip Vortices 3D preset.
            RenderResultsCanvas(canvas);
            if (canvas.LastProvenanceBadge != LiveGpuProvenance.CompactBadgeLabel || canvas.RenderedLiveParticleTrailCount <= 0)
                throw new InvalidOperationException($"Initial Results handoff missed Live GPU snapshot (badge='{canvas.LastProvenanceBadge}', trails={canvas.RenderedLiveParticleTrailCount}).");

            btnVortices.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, btnVortices));
            WaitIdle(controller, window);
            RenderResultsCanvas(canvas);

            if (canvas.LastProvenanceBadge != LiveGpuProvenance.CompactBadgeLabel)
                throw new InvalidOperationException($"Expected ResultsFieldCanvas E10 badge '{LiveGpuProvenance.CompactBadgeLabel}', got '{canvas.LastProvenanceBadge}'.");
            if (tierBadgeText.Text != LiveGpuProvenance.CompactBadgeLabel)
                throw new InvalidOperationException($"Expected ResultsPresetTierBadgeText '{LiveGpuProvenance.CompactBadgeLabel}', got '{tierBadgeText.Text}'.");
            if (canvas.RenderedLiveParticleTrailCount <= 0 || canvas.RenderedLiveIsoCloudSplatCount <= 0)
                throw new InvalidOperationException($"Expected live trails & vortex splats in ResultsFieldCanvas, got trails={canvas.RenderedLiveParticleTrailCount}, splats={canvas.RenderedLiveIsoCloudSplatCount}.");
            if (!(provEvidenceText.Text ?? "").Contains("Live GPU LBM Explorer", StringComparison.Ordinal) ||
                !(provEvidenceText.Text ?? "").Contains("not 3D OpenFOAM RANS", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Results provenance evidence did not enforce E10 tier disclosure: '{provEvidenceText.Text}'.");
            }

            // Creating a new foil project clears LatestLiveGpuFrame so stale frames never bleed across files.
            PumpTask(controller.NewFoilAsync());
            WaitIdle(controller, window);
            if (controller.LatestLiveGpuFrame is not null)
                throw new InvalidOperationException("NewFoilAsync did not clear WorkbenchController.LatestLiveGpuFrame.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckCopyAndStopCleanupDisposesAndRestoresPreview()
    {
        int disposeCount = 0;
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView
        {
            Width = 1280,
            Height = 800,
            LiveGpuOptionsOverride = CompactTestOptions,
            SectionSolverFactory = (_, _) => Task.FromResult<(StudioFlowCharts.LocalSectionSolver?, string?)>((null, null)),
            LiveGpuSimulatorFactoryOverride = opts => new DisposeTrackingLiveSimulator(
                LiveGpuSimulatorFactory.Create(opts ?? CompactTestOptions),
                () => Interlocked.Increment(ref disposeCount))
        };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            studio.BindController(controller);
            WaitIdle(controller, window);

            PumpTask(studio.ExecuteCommandAsync("/seed surf"));
            PumpTask(studio.ExecuteCommandAsync("/visualize 15kn 3deg"));
            PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            WaitIdle(controller, window);

            // Verify pause, resume, reset, ReducedMotion steady render, and /explain your last decision copy hygiene.
            studio.Viewport.ReducedMotion = true;
            var reducedStats = RenderViewport(studio.Viewport);
            if (reducedStats.LiveParticleTrailCount <= 0 || studio.Viewport.StreamlineAnimationActive)
                throw new InvalidOperationException("ReducedMotion must render steady particle streaklines with pulsing animation off.");

            var pauseOut = PumpTask(studio.ExecuteCommandAsync("/visualize pause"));
            WaitIdle(controller, window);
            if (!pauseOut.Succeeded || !studio.IsLiveGpuPaused)
                throw new InvalidOperationException($"Expected /visualize pause to pause stepping, got: {pauseOut.ReceiptLine}");

            var resumeOut = PumpTask(studio.ExecuteCommandAsync("/visualize resume"));
            var resetOut = PumpTask(studio.ExecuteCommandAsync("/visualize reset"));
            var explainDecision = PumpTask(studio.ExecuteCommandAsync("/explain your last decision"));
            WaitIdle(controller, window);
            if (!resumeOut.Succeeded || !resetOut.Succeeded || !explainDecision.Succeeded)
                throw new InvalidOperationException("Pause/resume/reset or /explain your last decision failed.");

            foreach (string copy in studio.CollectRenderedCopy())
            {
                if (!StudioNarrativeBuilder.IsCopyClean(copy, out string? violation))
                    throw new InvalidOperationException($"CollectRenderedCopy failed LAB-01 / FR-020 hygiene on '{violation}' in: \"{copy}\"");
            }

            // /visualize stop disposes simulator and restores static local flow preview.
            var stopOut = PumpTask(studio.ExecuteCommandAsync("/visualize stop"));
            WaitIdle(controller, window);
            if (!stopOut.Succeeded || studio.IsLiveGpuActive || Volatile.Read(ref disposeCount) != 1)
                throw new InvalidOperationException($"/visualize stop did not dispose simulator (active={studio.IsLiveGpuActive}, disposes={disposeCount}).");
            if (studio.Viewport.LiveGpuFrame is not null)
                throw new InvalidOperationException("FlowViewport.LiveGpuFrame was not cleared on /visualize stop.");

            RenderViewport(studio.Viewport);
            if (studio.Viewport.Bundle is not { IsLocalSynthesis: true } ||
                studio.Viewport.LastProvenanceTierBadge != StudioFlowViewportControl.LocalSynthesisTierBadge)
            {
                throw new InvalidOperationException($"Local flow preview was not restored after /visualize stop (badge='{studio.Viewport.LastProvenanceTierBadge}').");
            }

            // Start again and verify detaching StudioWorkspaceView disposes the active simulator cleanly.
            PumpTask(studio.ExecuteCommandAsync("/visualize 16kn 2.5deg"));
            WaitIdle(controller, window);
            if (!studio.IsLiveGpuActive)
                throw new InvalidOperationException("Second /visualize did not start.");

            window.Content = null;
            WaitIdle(controller, window);
            if (studio.IsLiveGpuActive || Volatile.Read(ref disposeCount) != 2)
                throw new InvalidOperationException($"Detaching StudioWorkspaceView did not dispose active simulator (active={studio.IsLiveGpuActive}, disposes={disposeCount}).");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckVisibilityPauseStartFailureAndE10Labels()
    {
        // 1. Start failure disposes newly created simulator (0 VRAM/COM leaks) and returns clean refusal.
        int failedStartDisposes = 0;
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView
        {
            Width = 1280,
            Height = 800,
            LiveGpuOptionsOverride = CompactTestOptions,
            SectionSolverFactory = (_, _) => Task.FromResult<(StudioFlowCharts.LocalSectionSolver?, string?)>((null, null)),
            LiveGpuSimulatorFactoryOverride = _ => new FailingStartLiveSimulator(() => Interlocked.Increment(ref failedStartDisposes))
        };
        var window = new Window { Content = studio, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            studio.BindController(controller);
            WaitIdle(controller, window);

            PumpTask(studio.ExecuteCommandAsync("/seed wingfoil-freeride"));
            var refusedStart = PumpTask(studio.ExecuteCommandAsync("/visualize 20kn 3deg"));
            WaitIdle(controller, window);
            if (refusedStart.Succeeded || studio.IsLiveGpuActive || Volatile.Read(ref failedStartDisposes) != 1)
                throw new InvalidOperationException($"Failing start must refuse cleanly and dispose simulator (succeeded={refusedStart.Succeeded}, active={studio.IsLiveGpuActive}, disposes={failedStartDisposes}).");

            // 2. Restore working factory; verify [4,45] kn & [-8,18] deg slider ranges, TableSurface Source tier badge, and Ctrl+\ visibility timer gating.
            studio.LiveGpuSimulatorFactoryOverride = null;
            var started = PumpTask(studio.ExecuteCommandAsync("/visualize 38kn 15deg"));
            PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            WaitIdle(controller, window);
            if (!started.Succeeded || !studio.IsLiveGpuActive || !studio.IsLiveGpuTimerRunning)
                throw new InvalidOperationException("Expected /visualize 38kn 15deg to start and enable timer.");

            var speedSlider = studio.FindControl<Slider>("LiveGpuSpeedSlider")!;
            var alphaSlider = studio.FindControl<Slider>("LiveGpuAlphaSlider")!;
            if (!(Math.Abs(speedSlider.Value - 38.0) <= 1e-6) || !(Math.Abs(alphaSlider.Value - 15.0) <= 1e-6))
                throw new InvalidOperationException($"Slider values desynced from /visualize 38kn 15deg ({speedSlider.Value}, {alphaSlider.Value}).");

            studio.SetRightSurface(StudioRightSurface.Table);
            WaitIdle(controller, window);
            bool hasLiveTierRow = studio.CollectRenderedCopy().Any(t => t.Contains(LiveGpuProvenance.CompactBadgeLabel, StringComparison.Ordinal));
            if (!hasLiveTierRow)
                throw new InvalidOperationException("TableSurface did not render explicit Live GPU Source tier disclosure.");
            studio.SetRightSurface(StudioRightSurface.Flow3D);
            WaitIdle(controller, window);

            // Simulate Ctrl+\ hiding Studio -> timer must pause immediately while hidden, and resume on return.
            studio.IsVisible = false;
            WaitIdle(controller, window);
            if (studio.IsLiveGpuTimerRunning)
                throw new InvalidOperationException("Hiding StudioWorkspaceView (Ctrl+\\) must pause liveGpuTimer.");

            studio.IsVisible = true;
            WaitIdle(controller, window);
            if (!studio.IsLiveGpuTimerRunning)
                throw new InvalidOperationException("Re-showing StudioWorkspaceView must resume liveGpuTimer.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckSlice2DVisualizerSpanDragModesForceVectorsAndPitchYaw()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView
        {
            Width = 1360,
            Height = 860,
            LiveGpuOptionsOverride = CompactTestOptions,
            SectionSolverFactory = (_, _) => Task.FromResult<(StudioFlowCharts.LocalSectionSolver?, string?)>((null, null))
        };
        var window = new Window { Content = studio, Width = 1360, Height = 860 };
        try
        {
            window.Show();
            studio.BindController(controller);
            WaitIdle(controller, window);

            PumpTask(studio.ExecuteCommandAsync("/seed wingfoil-surf"));
            WaitIdle(controller, window);

            // Drag spanwise slicer to eta = 0.35 and click "Visualize in 2D" right on the SectionSliceCard
            studio.SetSliceEta(0.35);
            WaitIdle(controller, window);

            var vis2DBtn = studio.FindControl<Button>("VisualizeSlice2DButton")
                ?? throw new InvalidOperationException("VisualizeSlice2DButton missing on SectionSliceCard.");
            var slice2DToggle = studio.FindControl<ToggleButton>("Slice2DViewToggleChip")
                ?? throw new InvalidOperationException("Slice2DViewToggleChip missing.");
            var pitchSlider = studio.FindControl<Slider>("LiveGpuPitchSlider")
                ?? throw new InvalidOperationException("LiveGpuPitchSlider missing.");
            var yawSlider = studio.FindControl<Slider>("LiveGpuYawSlider")
                ?? throw new InvalidOperationException("LiveGpuYawSlider missing.");
            var speedSlider = studio.FindControl<Slider>("LiveGpuSpeedSlider")!;
            var alphaSlider = studio.FindControl<Slider>("LiveGpuAlphaSlider")!;
            var zeroAttBtn = studio.FindControl<Button>("LiveGpuZeroAttitudeButton")
                ?? throw new InvalidOperationException("LiveGpuZeroAttitudeButton missing.");
            var forceVecToggle = studio.FindControl<ToggleButton>("Slice2DForceVectorsToggle")
                ?? throw new InvalidOperationException("Slice2DForceVectorsToggle missing.");
            var wallCpToggle = studio.FindControl<ToggleButton>("Slice2DWallCpToggle")
                ?? throw new InvalidOperationException("Slice2DWallCpToggle missing.");

            foreach (Control ctrl in new Control[]
            {
                vis2DBtn, slice2DToggle, pitchSlider, yawSlider, zeroAttBtn, forceVecToggle, wallCpToggle,
                studio.FindControl<Button>("ExplainSlice2DButton")!,
                studio.FindControl<ToggleButton>("Slice2DModeVelocityChip")!,
                studio.FindControl<ToggleButton>("Slice2DModePressureChip")!,
                studio.FindControl<ToggleButton>("Slice2DModeStreamlinesChip")!,
                studio.FindControl<ToggleButton>("Slice2DModeVorticityChip")!,
                studio.FindControl<ToggleButton>("Slice2DModeCavitationChip")!
            })
            {
                if (string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(ctrl)) ||
                    string.IsNullOrWhiteSpace(ToolTip.GetTip(ctrl)?.ToString()))
                {
                    throw new InvalidOperationException($"Control '{ctrl.Name}' is missing AutomationProperties.Name or ToolTip.Tip.");
                }
            }

            vis2DBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, vis2DBtn));
            WaitIdle(controller, window);

            if (!studio.IsSlice2DViewActive || !studio.IsLiveGpuActive || !studio.Slice2DCanvas.IsVisible || studio.Viewport.IsVisible)
            {
                throw new InvalidOperationException(
                    $"Clicking VisualizeSlice2DButton must activate 2D Slice Live GPU canvas (slice2D={studio.IsSlice2DViewActive}, gpu={studio.IsLiveGpuActive}, canvasVis={studio.Slice2DCanvas.IsVisible}).");
            }
            if (!string.Equals(vis2DBtn.Content as string, "← Back to 3D Wing", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected VisualizeSlice2DButton label '← Back to 3D Wing', got '{vis2DBtn.Content}'.");

            // Render all 5 2D fluid visualization choices from the slicer card's 2D mode chips
            (string ChipName, Slice2DVisualizationMode ExpectedMode)[] modes =
            [
                ("Slice2DModeVelocityChip", Slice2DVisualizationMode.VelocityAndForces),
                ("Slice2DModePressureChip", Slice2DVisualizationMode.PressureAndSeparation),
                ("Slice2DModeStreamlinesChip", Slice2DVisualizationMode.StreamlinesAndComets),
                ("Slice2DModeVorticityChip", Slice2DVisualizationMode.VorticityAndWakeShear),
                ("Slice2DModeCavitationChip", Slice2DVisualizationMode.CavitationMargin)
            ];

            foreach (var (chipName, expectedMode) in modes)
            {
                var chip = studio.FindControl<ToggleButton>(chipName)!;
                chip.IsChecked = true;
                chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, chip));
                WaitIdle(controller, window);

                var s2d = RenderSlice2D(studio.Slice2DCanvas);
                if (s2d.Mode != expectedMode || s2d.FieldTriangleCount < 400 || s2d.ForceVectorCount != 1 || s2d.CometTrailCount <= 0)
                {
                    throw new InvalidOperationException(
                        $"2D mode '{chipName}' render mismatch: mode={s2d.Mode}, tris={s2d.FieldTriangleCount}, forces={s2d.ForceVectorCount}, comets={s2d.CometTrailCount}.");
                }
            }

            // Drag the spanwise slicer live from near-root (0.10) to near-tip (0.85) while in 2D Slice view
            studio.SetSliceEta(0.10);
            WaitIdle(controller, window);
            var rootStats = RenderSlice2D(studio.Slice2DCanvas);

            studio.SetSliceEta(0.85);
            WaitIdle(controller, window);
            var tipStats = RenderSlice2D(studio.Slice2DCanvas);

            if (!(rootStats.LiftPerMeterN > tipStats.LiftPerMeterN))
            {
                throw new InvalidOperationException(
                    $"Expected inboard 2D slice Lift/m ({rootStats.LiftPerMeterN:0.0} N/m) > near-tip 2D slice Lift/m ({tipStats.LiftPerMeterN:0.0} N/m).");
            }

            // Adjust Speed, AoA, Pitch, and Yaw live via sliders and pump a frame -> drives both 2D slice and 3D GPU telemetry!
            studio.SetSliceEta(0.38);
            WaitIdle(controller, window);
            int stepsBeforeAttitude = studio.LatestLiveGpuFrame!.Telemetry.TotalSteps;

            double baseSpeedKn = studio.LiveGpuSpeedKnots;
            speedSlider.Value = Math.Min(42.0, baseSpeedKn + 3.5);
            alphaSlider.Value = 5.0;
            pitchSlider.Value = 2.5;
            yawSlider.Value = -9.0;
            WaitIdle(controller, window);

            var attFrame = PumpTask(studio.PumpLiveGpuFrameOnceAsync());
            WaitIdle(controller, window);
            if (attFrame is null)
                throw new InvalidOperationException("PumpLiveGpuFrameOnceAsync returned null after attitude scrub.");
            if (attFrame.Telemetry.TotalSteps <= stepsBeforeAttitude)
                throw new InvalidOperationException("Speed/AoA/Pitch/Yaw hot-swap must preserve evolving GPU wake steps.");
            if (!(Math.Abs(attFrame.Telemetry.PitchDeg - 2.5) <= 1e-4) || !(Math.Abs(attFrame.Telemetry.YawDeg - (-9.0)) <= 1e-4))
                throw new InvalidOperationException($"3D GPU telemetry did not receive Pitch/Yaw ({attFrame.Telemetry.PitchDeg}, {attFrame.Telemetry.YawDeg}).");

            var afterAttStats = RenderSlice2D(studio.Slice2DCanvas);
            if (afterAttStats.ForceVectorCount != 0 || !double.IsNaN(afterAttStats.LiftPerMeterN) ||
                !(Math.Abs(afterAttStats.PitchDeg - 2.5) <= 1e-4) ||
                !(Math.Abs(afterAttStats.YawDeg - (-9.0)) <= 1e-4))
            {
                throw new InvalidOperationException(
                    $"2D slice at 7.5 deg and -9 deg yaw must show pitch and yaw and no lift (forces={afterAttStats.ForceVectorCount}, lift={afterAttStats.LiftPerMeterN:0.0}, pitch={afterAttStats.PitchDeg}, yaw={afterAttStats.YawDeg}).");
            }

            // Return seamlessly to 3D Wing view via VisualizeSlice2DButton while preserving live GPU attitude
            vis2DBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, vis2DBtn));
            WaitIdle(controller, window);
            if (studio.IsSlice2DViewActive || !studio.Viewport.IsVisible || studio.Slice2DCanvas.IsVisible || !studio.IsLiveGpuActive)
                throw new InvalidOperationException("Returning to 3D Wing must show FlowViewport and keep Live GPU running.");

            zeroAttBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, zeroAttBtn));
            WaitIdle(controller, window);
            if (!(Math.Abs(studio.LiveGpuPitchDeg) <= 1e-6) || !(Math.Abs(studio.LiveGpuYawDeg) <= 1e-6))
                throw new InvalidOperationException("Zero Pitch/Yaw button must reset Pitch and Yaw to 0.0 deg.");

            foreach (string copy in studio.CollectRenderedCopy())
            {
                if (!StudioNarrativeBuilder.IsCopyClean(copy, out string? violation))
                    throw new InvalidOperationException($"2D Slice Studio UI copy failed LAB-01 / FR-020 hygiene on '{violation}' in: \"{copy}\"");
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static StudioSlice2DRenderStats RenderSlice2D(StudioSlice2DViewportControl canvas)
    {
        canvas.Measure(new Size(720, 480));
        canvas.Arrange(new Rect(0, 0, 720, 480));
        using var rtb = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96));
        rtb.Render(canvas);
        if (canvas.RenderError is not null)
            throw new InvalidOperationException("StudioSlice2DViewportControl render error: " + canvas.RenderError);
        return canvas.LastRenderStats ?? throw new InvalidOperationException("StudioSlice2DViewportControl produced null LastRenderStats.");
    }

    private static StudioViewportRenderStats RenderViewport(StudioFlowViewportControl viewport)
    {
        viewport.Measure(new Size(720, 480));
        viewport.Arrange(new Rect(0, 0, 720, 480));
        using var rtb = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96));
        rtb.Render(viewport);
        if (viewport.RenderError is not null)
            throw new InvalidOperationException("StudioFlowViewportControl render error: " + viewport.RenderError);
        return viewport.LastRenderStats ?? throw new InvalidOperationException("StudioFlowViewportControl produced null LastRenderStats.");
    }

    private static void RenderResultsCanvas(ResultsFieldCanvas canvas)
    {
        canvas.Measure(new Size(640, 320));
        canvas.Arrange(new Rect(0, 0, 640, 320));
        using var rtb = new RenderTargetBitmap(new PixelSize(640, 320), new Vector(96, 96));
        rtb.Render(canvas);
    }

    private static T PumpTask<T>(Task<T> task)
    {
        DesktopChecks.PumpToCompletion(task, "LiveGpuStudioDesktopTests async step", TimeSpan.FromSeconds(30));
        return task.GetAwaiter().GetResult();
    }

    /// <summary>A Studio has more to end than the controller: a command, its verdict, and the preview that follows it.</summary>
    private static void WaitIdle(WorkbenchController controller, Window window)
    {
        PropertiesViewTests.WaitIdle(controller, window);
        if (window.Content is not StudioWorkspaceView studio) return;
        StudioDesktopTests.WaitIdle(controller, studio);
        PropertiesViewTests.WaitIdle(controller, window);
    }

    private sealed class DisposeTrackingLiveSimulator(ILiveGpuFlowSimulator inner, Action onDispose) : ILiveGpuFlowSimulator
    {
        private int disposed;

        public string AdapterName => inner.AdapterName;
        public bool IsHardwareGpu => inner.IsHardwareGpu;
        public (int Nx, int Ny, int Nz) GridDimensions => inner.GridDimensions;
        public int TotalSteps => inner.TotalSteps;
        public int GeometryUpdates => inner.GeometryUpdates;
        public FlowRunSeries RunSeries => inner.RunSeries;

        public void HotSwapOperatingState(
            byte[] foilDslBytes,
            string acceptedId,
            string surfaceHash,
            double speedKnots,
            double alphaDeg,
            WaterRecord? water = null,
            CancellationToken cancellation = default) =>
            inner.HotSwapOperatingState(foilDslBytes, acceptedId, surfaceHash, speedKnots, alphaDeg, water, cancellation);

        public void HotSwapOperatingAttitude(
            byte[] foilDslBytes,
            string acceptedId,
            string surfaceHash,
            double speedKnots,
            double alphaDeg,
            double pitchDeg,
            double yawDeg,
            WaterRecord? water = null,
            CancellationToken cancellation = default) =>
            inner.HotSwapOperatingAttitude(foilDslBytes, acceptedId, surfaceHash, speedKnots, alphaDeg, pitchDeg, yawDeg, water, cancellation);

        public LiveSlice2DFluidSnapshot? SampleSlice2D(double eta) => inner.SampleSlice2D(eta);

        public void ResetFlow() => inner.ResetFlow();

        public LiveGpuFlowFrame StepFrame(int? subStepsOverride = null, bool isPaused = false, CancellationToken cancellation = default) =>
            inner.StepFrame(subStepsOverride, isPaused, cancellation);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
                onDispose();
            inner.Dispose();
        }
    }

    private sealed class FailingStartLiveSimulator(Action onDispose) : ILiveGpuFlowSimulator
    {
        private int disposed;

        public string AdapterName => "Failing Test Simulator";
        public bool IsHardwareGpu => false;
        public (int Nx, int Ny, int Nz) GridDimensions => (64, 48, 32);
        public int TotalSteps => 0;
        public int GeometryUpdates => 0;
        public FlowRunSeries RunSeries => FlowRunSeries.Empty;

        public void HotSwapOperatingState(
            byte[] foilDslBytes,
            string acceptedId,
            string surfaceHash,
            double speedKnots,
            double alphaDeg,
            WaterRecord? water = null,
            CancellationToken cancellation = default) =>
            throw new ContractError("ANA-TEST-REFUSED", "Simulated geometry hot-swap refusal.");

        public void ResetFlow() { }

        public LiveGpuFlowFrame StepFrame(int? subStepsOverride = null, bool isPaused = false, CancellationToken cancellation = default) =>
            throw new InvalidOperationException("Not reachable.");

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
                onDispose();
        }
    }
}
