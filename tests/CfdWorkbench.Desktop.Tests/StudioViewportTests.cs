using CfdWorkbench.Tests;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using SkiaSharp;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Results;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 2B verification suite (<c>--studio-viewport</c>): verifies <see cref="StudioCamera3D"/> 5 presets &amp; free orbit,
/// direct 3D <c>↔ Slice η</c> hit-testing &amp; 1:1 span projection, headless Skia <c>DrawVertices</c> rendering of
/// <see cref="FlowArtifactBundle"/> + <see cref="StiffnessSizingResult"/>, <see cref="StudioCopy"/> <c>LAB-01</c> /
/// <c>FR-020</c> / Windows-only / Ruling 329 D1 disclosures, and zero unwired C# events.
/// </summary>
public static class StudioViewportTests
{
    private static readonly Regex Lab01BannedRegex = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Fr020InternalIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex WindowsOnlyForbiddenRegex = new(
        "(?i:Is" + "Ma" + "cOS|OSPlatform\\.O" + "SX|o" + "sx-|m" + "acos|dar" + "win)|(?-i:\\bM" + "ac\\b|\\bC" + "md\\b)|\u2318",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static void Run()
    {
        DesktopChecks.Check("StudioCamera_AllFivePresets_HaveDistinctUnitForwardVectorsAndKeys1To5", CheckCameraPresets);
        DesktopChecks.Check("StudioCamera_FreeOrbitZoomPanAndReset_DeterministicAndBounded", CheckCameraOrbitZoomPanReset);
        DesktopChecks.Check("StudioCamera_ScreenToSpanEta_RoundTripTracksMonotonicallyWithin002", CheckScreenToSpanEtaRoundTrip);
        DesktopChecks.Check("StudioViewport_DirectSlicePlaneHitTestAndDrag_UpdatesEtaWithoutRotatingCamera", CheckDirectSlicePlaneDragAndKeys);
        DesktopChecks.Check("StudioViewport_KeyboardPresetsArrowsResetAndSpaceReducedMotion", CheckViewportKeyboardControls);
        DesktopChecks.Check("StudioViewport_HeadlessSkiaRender_DrawsBundleStiffnessGhostHotspotsWithinBudget", CheckHeadlessSkiaRender);
        DesktopChecks.Check("StudioViewport_NonFiniteAndNullSamples_RenderAsNoDataNotPlausibleScalar", CheckNoDataAndYPlusBands);
        DesktopChecks.Check("StudioViewport_FR180_SignedCfZeroPinnedVik_DiscreteYPlusBandsMatchLegend", CheckSignedCfAndDiscreteYPlus);
        DesktopChecks.Check("StudioViewport_CompositionThreadConcurrentRender_ZeroLegendSnapshotTears", CheckCompositionThreadZeroLegendTears);
        DesktopChecks.Check("StudioViewport_EmptyLoadingErrorStaleStates_RenderAndRecoverCleanly", CheckEmptyLoadingErrorStaleStates);
        DesktopChecks.Check("StudioViewport_50kTriangles_BuildsWithin33MsFrameBudget", CheckFiftyThousandTriangleBudget);
        DesktopChecks.Check("StudioViewport_TheDrawnLinesFit", CheckDrawnLinesFit);
        DesktopChecks.Check("StudioCopy_AllPublicStrings_PassLab01Fr020WindowsOnlyAndRuling329D1Disclosures", CheckStudioCopyHygiene);
        DesktopChecks.Check("StudioViewport_ZeroDeclaredEvents_EventSubscriberGuardCompliant", CheckZeroDeclaredEvents);
        DesktopChecks.Check("StudioViewport_CandidateSurface_RendersShaded3DWingAndSliceContourWithoutFlowBundle", CheckCandidateSurfaceHeadlessRender);
        DesktopChecks.Check("StudioLiveCurves_StubbedLogTailDrivesCurves_LiveInProgressUntilTheGatePasses", CheckLiveCurvesFromStubbedLogTail);
        DesktopChecks.Check("StudioViewport_NoSolvedVelocity_DrawsNoStreamlineOrCoreAndSaysWhy", CheckNoSolvedVelocityDrawsNothing);
        DesktopChecks.Check("StudioSectionCp_PlotShowsCfdAndLocalAtTheSlice", CheckSectionCpPlotShowsCfdAndLocal);
        DesktopChecks.Check("StudioViewport_FiveOneClickFlowPresets_RenderLocalSynthesisAndOpenFoamBundlesWithRuling333D5", CheckFiveOneClickFlowPresetsInViewport);
        DesktopChecks.Check("StudioViewport_RoundedAndSculptedTips_ProjectFlowOntoFullSpanSmoothMeshWith3DTipCap", CheckRoundedAndSculptedTipParityInStudioViewport);
        DesktopChecks.Check("ResultsWorkspaceView_FiveOneClickFlowPresets_LocalSynthesisAndOpenFoamSwitchWithWaitIdle", CheckResultsOneClickFlowPresets);
    }

    /// <summary>
    /// Ruling 333 D5 on the pane: a bundle that names no solved velocity sample draws no streamline and no tip core, even when it holds
    /// lines (a result saved before streamlines were read from the solved flow), and the viewport says why; the extractor's own reason
    /// is shown when it gives one; a bundle traced through the solved flow draws them and says nothing.
    /// </summary>
    private static void CheckNoSolvedVelocityDrawsNothing()
    {
        var traced = BuildSampleFlowBundle();
        StudioViewportRenderStats Render(FlowArtifactBundle bundle)
        {
            var viewport = new StudioFlowViewportControl
            {
                Width = 720, Height = 480, Bundle = bundle, ShowSurfaceField = true, ShowStreamlines = true, ShowTipVortex = true
            };
            viewport.Measure(new Size(720, 480));
            viewport.Arrange(new Rect(0, 0, 720, 480));
            using var rtb = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96));
            rtb.Render(viewport);
            if (viewport.RenderError is not null) throw new Exception("Render failed: " + viewport.RenderError);
            return viewport.LastRenderStats ?? throw new Exception("No render stats.");
        }

        var older = Render(traced with { FlowFieldSource = null });
        if (older.StreamlineCount != 0 || older.VortexRibbonCount != 0)
            throw new Exception($"A bundle with no solved velocity drew {older.StreamlineCount} streamlines and {older.VortexRibbonCount} cores.");
        if (older.FlowFieldCaption != StudioFlowViewportControl.OlderFlowResultNote)
            throw new Exception($"The viewport does not say why: '{older.FlowFieldCaption}'.");
        // Ruling 334 T4-4: a converged wing run now samples the velocity after its solve (FlowFieldSampling, T4b), so the note says
        // that solving again draws them.
        if (!older.FlowFieldCaption.EndsWith("Solve again to see them.", StringComparison.Ordinal))
            throw new Exception("The older-result note does not say a new solve draws them: " + older.FlowFieldCaption);

        const string reason = "This run did not sample the water velocity around the wing, so no streamlines or tip vortex are drawn.";
        var unsampled = Render(traced with { FlowFieldSource = null, Streamlines = [], VortexRibbons = [], FlowFieldNote = reason });
        if (unsampled.StreamlineCount != 0 || unsampled.VortexRibbonCount != 0 || unsampled.FlowFieldCaption != reason)
            throw new Exception($"An unsampled run shows '{unsampled.FlowFieldCaption}' with {unsampled.StreamlineCount} lines.");

        var drawn = Render(traced);
        if (drawn.StreamlineCount < 2 || drawn.VortexRibbonCount < 2 || drawn.FlowFieldCaption is not null)
            throw new Exception($"A traced bundle drew {drawn.StreamlineCount} lines, {drawn.VortexRibbonCount} cores, caption '{drawn.FlowFieldCaption}'.");
        foreach (string copy in new[] { StudioFlowViewportControl.OlderFlowResultNote, reason })
            if (Lab01BannedRegex.IsMatch(copy) || Fr020InternalIdRegex.IsMatch(copy)) throw new Exception("Unclean copy: " + copy);
    }

    /// <summary>
    /// Item 14 (US-7) on the pane: the section pressure plot shows a slice of a flow result with the local section method built for
    /// that result's own operating point (the example wing): one plot, the CFD and local lines labelled, drawn, with the legend; a
    /// missing local curve leaves the CFD lines and says why; Clear hides it.
    /// </summary>
    private static void CheckSectionCpPlotShowsCfdAndLocal()
    {
        var bundle = BuildSampleFlowBundle();
        var slice = bundle.SectionSlices[0];
        byte[] foil = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Assets", "example.foil"));
        var (solver, unavailable) = StudioSectionCpPlotView.CreateLocalSolver(foil, bundle.Provenance).GetAwaiter().GetResult();
        if (solver is null) throw new Exception("The local solver could not be built: " + unavailable);
        var (local, why) = StudioSectionCpPlotView.LocalAt(solver, slice.Eta);
        if (local is null) throw new Exception("No local curve at the slice: " + why);

        var view = new StudioSectionCpPlotView();
        if (view.IsVisible) throw new Exception("The plot shows before a slice is given.");
        view.Show(slice, local);
        view.Measure(new Size(360, 260));
        view.Arrange(new Rect(0, 0, 360, 260));
        using var rtb = new RenderTargetBitmap(new PixelSize(360, 260), new Vector(96, 96));
        rtb.Render(view);
        var names = view.Model?.Plots.Single().Series.Select(s => s.Name).ToArray() ?? [];
        if (!view.IsVisible || !names.SequenceEqual([StudioFlowCharts.CfdUpper, StudioFlowCharts.CfdLower, StudioFlowCharts.LocalUpper, StudioFlowCharts.LocalLower]))
            throw new Exception("The plot does not show the CFD and local lines: " + string.Join(", ", names));
        if (view.Chart.Drawn.Plots != 1 || view.Chart.Drawn.Points < slice.UpperSamples.Count + local.Upper.Count)
            throw new Exception("The plot drew too little: " + view.Chart.Drawn);
        if (!view.LegendText.Contains("panel method", StringComparison.Ordinal) || Lab01BannedRegex.IsMatch(view.LegendText) || Fr020InternalIdRegex.IsMatch(view.LegendText))
            throw new Exception("Legend: " + view.LegendText);

        view.Show(slice, null, "The foil does not parse.");
        if (view.Model?.Plots.Single().Series.Count != 2 || !view.LegendText.EndsWith("The foil does not parse.", StringComparison.Ordinal))
            throw new Exception("Without a local curve: " + view.LegendText);
        view.Clear();
        if (view.IsVisible || view.Model is not null) throw new Exception("Clear does not hide the plot.");
    }

    /// <summary>
    /// Item 15 (US-6): a stubbed log tail (the solver's solverInfo.dat and coefficient.dat, appended while a writer holds them open,
    /// the last row half written) drives the live curves through the real 1 Hz streamer. Every frame reads "Live, in progress", even
    /// once the residuals are far below the convergence criteria: only the run's converged label, which exists only when the mesh
    /// gate and the convergence check have both passed, ends it. A run that ends without it says so.
    /// </summary>
    private static void CheckLiveCurvesFromStubbedLogTail()
    {
        string dir = TestTemp.NewDirectory("cfdw-live-curves-");
        string infoPath = Path.Combine(dir, "postProcessing", "solverInfo", "0", "solverInfo.dat");
        string coeffPath = Path.Combine(dir, "postProcessing", "forceCoeffs", "0", "coefficient.dat");
        Directory.CreateDirectory(Path.GetDirectoryName(infoPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(coeffPath)!);
        try
        {
            using var info = new StreamWriter(new FileStream(infoPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete));
            using var coeff = new StreamWriter(new FileStream(coeffPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete));
            info.Write("# Solver information\n# Time U_solver Ux_initial Ux_final Ux_iters Uy_initial Uy_final Uy_iters Uz_initial Uz_final Uz_iters p_solver p_initial p_final p_iters nuTilda_solver nuTilda_initial nuTilda_final nuTilda_iters\n");
            coeff.Write("# Force coefficients\n# Time Cd Cd(f) Cd(r) Cl Cl(f) Cl(r) CmPitch\n");
            int written = 0;
            void Append(int to, bool halfRow)
            {
                for (int it = written + 1; it <= to; it++)
                {
                    double r = Math.Pow(10, -7.0 * it / 300.0);
                    string F(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                    info.Write($"{it} smoothSolver {F(r)} {F(r * 0.01)} 2 {F(2 * r)} {F(r * 0.02)} 2 {F(0.5 * r)} {F(r * 0.005)} 2 GAMG {F(3 * r)} {F(r * 0.03)} 5 smoothSolver {F(0.7 * r)} {F(r * 0.007)} 2\n");
                    coeff.Write($"{it} {F(0.012 + 0.01 * Math.Exp(-it / 40.0))} 0 0 {F(0.19 - 0.1 * Math.Exp(-it / 40.0))} 0 0 -0.01\n");
                }
                written = to;
                if (halfRow) { info.Write($"{to + 1} smoothSolver 1.2"); coeff.Write($"{to + 1} 0.0"); }
                info.Flush();
                coeff.Flush();
            }

            var view = new StudioLiveCurvesView { Width = 360 };
            if (view.StatusText != StudioFlowCharts.LiveLabel) throw new Exception($"Before the first frame the status reads '{view.StatusText}'.");
            var streamer = new StudioInSituStreamer(new StudioStreamOptions(dir));
            int[] steps = [20, 120, 300];
            foreach (int step in steps)
            {
                Append(step, halfRow: step != steps[^1]);
                view.ApplyFrame(streamer.Poll());
                if (view.StatusText != StudioFlowCharts.LiveLabel)
                    throw new Exception($"At iteration {step} the status reads '{view.StatusText}', not '{StudioFlowCharts.LiveLabel}'.");
                var series = view.Series;
                if (series.Cl is null || series.Cd is null || series.Cl.Iterations[^1] != step || series.Cd.Iterations[^1] != step)
                    throw new Exception($"At iteration {step} the Cl and Cd curves end at {series.Cl?.Iterations[^1]} and {series.Cd?.Iterations[^1]} (a half-written row is not read).");
                var names = series.Residuals.Select(l => l.Name).ToArray();
                if (!names.SequenceEqual(["U", "p", "nuTilda"]))
                    throw new Exception("Residual curves are [" + string.Join(", ", names) + "], expected U (its components as one), p and nuTilda.");
                var u = series.Residuals[0];
                double expectedU = 2 * Math.Pow(10, -7.0 * u.Iterations[^1] / 300.0);
                if (!(Math.Abs(u.Values[^1] - expectedU) <= 1e-12 * Math.Max(1, expectedU)) || u.Iterations[^1] != step)
                    throw new Exception($"The U residual is not the largest component at iteration {step}: {u.Values[^1]} vs {expectedU}.");
                if (series.Cl.Iterations.Count > FlowRunSeries.MaxPoints + 1) throw new Exception("The Cl curve is not thinned.");

                view.Measure(new Size(360, 600));
                view.Arrange(new Rect(0, 0, 360, 600));
                using var rtb = new RenderTargetBitmap(new PixelSize(360, 600), new Vector(96, 96));
                rtb.Render(view);
                if (view.Charts.Any(c => c.Drawn.Plots != 1 || c.Drawn.Points < 2))
                    throw new Exception("A live chart drew nothing: " + string.Join(", ", view.Charts.Select(c => $"{c.Name} {c.Drawn}")));
            }
            // Residuals are now 1e-7 relative, far below any criterion: still live, because the gate has not been read.
            if (view.Series.Residuals.Any(l => !(l.Values[^1] <= 1e-5))) throw new Exception("The stub did not reach small residuals.");

            view.Complete(null);
            if (view.StatusText != StudioFlowCharts.EndedLabel) throw new Exception($"A run that ended unconverged reads '{view.StatusText}'.");
            view.Reset();
            if (view.StatusText != StudioFlowCharts.LiveLabel || view.Series.Cl is not null) throw new Exception("Reset does not start a new live run.");
            const string converged = "Converged: residuals <= 1.0e-05 · outputs complete · single mesh";
            view.Complete(converged);
            if (view.StatusText != converged || view.Models.Any(m => m.Label != converged))
                throw new Exception($"After the gate passed the status reads '{view.StatusText}'.");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static void CheckCameraPresets()
    {
        var expected = new[]
        {
            (1, StudioCameraPreset.Iso, false),
            (2, StudioCameraPreset.Top, true),
            (3, StudioCameraPreset.Side, true),
            (4, StudioCameraPreset.Front, true),
            (5, StudioCameraPreset.Back, true)
        };

        var forwards = new List<(StudioCameraPreset Preset, FlowPoint3D Forward)>();
        foreach (var (key, preset, expectOrtho) in expected)
        {
            var fromKey = StudioCamera3D.PresetFromKey(key);
            if (fromKey != preset)
                throw new Exception($"Key {key} mapped to {fromKey}, expected {preset}.");

            var cam = StudioCamera3D.FromPreset(preset);
            if (cam.Preset != preset)
                throw new Exception($"FromPreset({preset}) returned Preset={cam.Preset}.");
            if (cam.IsFreeOrbit)
                throw new Exception($"Preset {preset} should not be marked IsFreeOrbit.");
            if (cam.IsOrthographic != expectOrtho)
                throw new Exception($"Preset {preset} IsOrthographic={cam.IsOrthographic}, expected {expectOrtho}.");

            double fwdLen = Length(cam.Forward);
            double rightLen = Length(cam.Right);
            double upLen = Length(cam.Up);
            if (!(Math.Abs(fwdLen - 1.0) <= 1e-6))
                throw new Exception($"Preset {preset} Forward length {fwdLen:F6} is not unit.");
            if (!(Math.Abs(rightLen - 1.0) <= 1e-6) || !(Math.Abs(upLen - 1.0) <= 1e-6))
                throw new Exception($"Preset {preset} basis lengths right={rightLen:F6} up={upLen:F6} not unit.");
            if (!(Math.Abs(Dot(cam.Right, cam.Up)) <= 1e-6) || !(Math.Abs(Dot(cam.Right, cam.Forward)) <= 1e-6) || !(Math.Abs(Dot(cam.Up, cam.Forward)) <= 1e-6))
                throw new Exception($"Preset {preset} camera basis is not orthogonal.");

            forwards.Add((preset, cam.Forward));
        }

        if (StudioCamera3D.PresetFromKey(0) is not null || StudioCamera3D.PresetFromKey(6) is not null)
            throw new Exception("Out-of-range camera preset key must return null.");

        for (int i = 0; i < forwards.Count; i++)
        {
            for (int j = i + 1; j < forwards.Count; j++)
            {
                double alignment = Dot(forwards[i].Forward, forwards[j].Forward);
                if (!(alignment <= 0.98))
                    throw new Exception($"Presets {forwards[i].Preset} and {forwards[j].Preset} are not distinct (dot={alignment:F4}).");
            }
        }
    }

    private static void CheckCameraOrbitZoomPanReset()
    {
        var cam = StudioCamera3D.FromPreset(StudioCameraPreset.Iso);
        double yaw0 = cam.YawDeg;
        double pitch0 = cam.PitchDeg;

        // Orbit across wrap boundary and pitch ceiling
        var orbited = cam.Orbit(240.0, 20.0);
        if (!orbited.IsFreeOrbit)
            throw new Exception("Orbit must set IsFreeOrbit=true.");
        if (!(orbited.YawDeg > -180.0) || !(orbited.YawDeg <= 180.0))
            throw new Exception($"Orbit yaw {orbited.YawDeg} was not wrapped into (-180, 180].");
        if (!(Math.Abs(orbited.PitchDeg - (pitch0 + 20.0)) <= 1e-6))
            throw new Exception($"Orbit pitch expected {pitch0 + 20.0}, got {orbited.PitchDeg}.");

        var clampedHigh = cam.Orbit(0.0, 500.0);
        var clampedLow = cam.Orbit(0.0, -500.0);
        if (!(clampedHigh.PitchDeg <= 89.0) || !(clampedHigh.PitchDeg >= 80.0))
            throw new Exception($"High pitch clamp unexpected: {clampedHigh.PitchDeg}.");
        if (!(clampedLow.PitchDeg >= -85.0) || !(clampedLow.PitchDeg <= -75.0))
            throw new Exception($"Low pitch clamp unexpected: {clampedLow.PitchDeg}.");

        // Zoom bounds
        var zoomedIn = cam.ZoomByFactor(100.0);
        var zoomedOut = cam.ZoomByFactor(0.001);
        if (!(zoomedIn.Zoom > cam.Zoom) || !(zoomedIn.Zoom <= 4.0 + 1e-9))
            throw new Exception($"Zoom upper bound violated: {zoomedIn.Zoom}.");
        if (!(zoomedOut.Zoom < cam.Zoom) || !(zoomedOut.Zoom >= 0.45 - 1e-9))
            throw new Exception($"Zoom lower bound violated: {zoomedOut.Zoom}.");

        // Pan shifts target deterministically
        var panned = cam.PanByPointerDelta(40.0, -20.0, 800.0, 520.0);
        double targetDelta = Length(new FlowPoint3D(
            panned.Target.X - cam.Target.X,
            panned.Target.Y - cam.Target.Y,
            panned.Target.Z - cam.Target.Z));
        if (!(targetDelta >= 1e-4))
            throw new Exception("PanByPointerDelta did not move camera target.");

        // Reset restores Iso
        var reset = panned.Orbit(15.0, -10.0).ZoomByFactor(1.5).Reset();
        if (reset.Preset != StudioCameraPreset.Iso || reset.IsFreeOrbit)
            throw new Exception($"Reset did not restore Iso preset (Preset={reset.Preset}, IsFreeOrbit={reset.IsFreeOrbit}).");
        if (!(Math.Abs(reset.YawDeg - yaw0) <= 1e-6) || !(Math.Abs(reset.PitchDeg - pitch0) <= 1e-6))
            throw new Exception($"Reset angles ({reset.YawDeg}, {reset.PitchDeg}) did not match Iso ({yaw0}, {pitch0}).");
    }

    private static void CheckScreenToSpanEtaRoundTrip()
    {
        const double width = 800.0;
        const double height = 520.0;
        const double halfSpan = 0.46;
        const double anchorX = 0.04;
        const double anchorZ = 0.08;

        var testCameras = new[]
        {
            StudioCamera3D.FromPreset(StudioCameraPreset.Iso, halfSpan),
            StudioCamera3D.FromPreset(StudioCameraPreset.Top, halfSpan),
            StudioCamera3D.FromPreset(StudioCameraPreset.Front, halfSpan),
            StudioCamera3D.FromPreset(StudioCameraPreset.Back, halfSpan),
            StudioCamera3D.FromPreset(StudioCameraPreset.Iso, halfSpan).Orbit(32.0, -12.0)
        };

        double[] sampleEtas = [-0.96, -0.75, -0.50, -0.25, 0.00, 0.25, 0.50, 0.75, 0.96];
        foreach (var cam in testCameras)
        {
            double prev = double.NegativeInfinity;
            foreach (double eta in sampleEtas)
            {
                double worldY = eta * halfSpan;
                var proj = cam.Project(anchorX, worldY, anchorZ, width, height);
                double recovered = cam.ScreenToSpanEta(proj.ScreenX, proj.ScreenY, width, height, halfSpan, anchorX, anchorZ);
                if (!(Math.Abs(recovered - eta) <= 0.02))
                    throw new Exception($"ScreenToSpanEta round-trip error {Math.Abs(recovered - eta):F4} > 0.02 at preset={cam.Preset} orbit={cam.IsFreeOrbit} eta={eta:F2} recovered={recovered:F4}.");
                if (!(recovered >= prev - 1e-6))
                    throw new Exception($"ScreenToSpanEta was not monotonic at preset={cam.Preset}: {recovered:F4} < {prev:F4}.");
                prev = recovered;
            }

            // Off-screen clamp bounds
            double farLeft = cam.ScreenToSpanEta(-5000.0, height * 0.5, width, height, halfSpan, anchorX, anchorZ);
            double farRight = cam.ScreenToSpanEta(5000.0, height * 0.5, width, height, halfSpan, anchorX, anchorZ);
            if (!(farLeft >= -0.96 - 1e-9) || !(farLeft <= 0.96 + 1e-9) || !(farRight >= -0.96 - 1e-9) || !(farRight <= 0.96 + 1e-9))
                throw new Exception($"ScreenToSpanEta exceeded [-0.96, +0.96] clamp: left={farLeft:F3} right={farRight:F3}.");
        }
    }

    private static void CheckDirectSlicePlaneDragAndKeys()
    {
        var bundle = BuildSampleFlowBundle();
        var viewport = new StudioFlowViewportControl
        {
            Width = 800,
            Height = 520,
            Bundle = bundle,
            SliceEta = 0.28
        };
        viewport.Measure(new Size(800, 520));
        viewport.Arrange(new Rect(0, 0, 800, 520));

        var observedEtas = new List<double>();
        viewport.OnSliceEtaChanged = eta => observedEtas.Add(eta);

        var stats = viewport.BuildRenderStats(new Size(800, 520));
        if (!stats.SlicePlaneRendered || !stats.HasSliceHandleHitTarget)
            throw new Exception("Slice plane or handle hit target was not built.");

        Point handleCenter = stats.SliceHandleBounds.Center;
        if (!viewport.HitTestSlicePlane(handleCenter, new Size(800, 520)))
            throw new Exception($"HitTestSlicePlane missed handle center {handleCenter}.");
        if (viewport.HitTestSlicePlane(new Point(10, 10), new Size(800, 520)))
            throw new Exception("HitTestSlicePlane falsely hit empty top-left corner.");

        double yawBefore = viewport.Camera.YawDeg;
        double pitchBefore = viewport.Camera.PitchDeg;
        var presetBefore = viewport.CameraPreset;

        // Simulate direct pointer drag on the 3D slice handle across target stations
        var pointer = new Avalonia.Input.Pointer(1, PointerType.Mouse, true);
        var pressedProps = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        var heldProps = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
        var releasedProps = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);

        viewport.RaiseEvent(new PointerPressedEventArgs(viewport, pointer, viewport, handleCenter, 1, pressedProps, KeyModifiers.None, 1));

        double[] dragTargets = [-0.60, -0.20, 0.00, 0.45, 0.80];
        double prevEta = double.NegativeInfinity;
        foreach (double targetEta in dragTargets)
        {
            Point targetScreen = viewport.GetProjectedSliceAnchor(targetEta, new Size(800, 520));
            viewport.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, viewport, pointer, viewport, targetScreen, 2, heldProps, KeyModifiers.None));
            if (!(Math.Abs(viewport.SliceEta - targetEta) <= 0.02))
                throw new Exception($"Direct slice drag missed target eta={targetEta:F2}: actual={viewport.SliceEta:F4}.");
            if (!(viewport.SliceEta >= prevEta - 1e-6))
                throw new Exception($"Direct slice drag was not monotonic: {viewport.SliceEta:F4} < {prevEta:F4}.");
            prevEta = viewport.SliceEta;
        }

        Point releasePt = viewport.GetProjectedSliceAnchor(0.80, new Size(800, 520));
        viewport.RaiseEvent(new PointerReleasedEventArgs(viewport, pointer, viewport, releasePt, 3, releasedProps, KeyModifiers.None, MouseButton.Left));

        if (observedEtas.Count < dragTargets.Length)
            throw new Exception($"OnSliceEtaChanged fired {observedEtas.Count} times, expected >= {dragTargets.Length}.");
        if (!(Math.Abs(viewport.Camera.YawDeg - yawBefore) <= 1e-9) ||
            !(Math.Abs(viewport.Camera.PitchDeg - pitchBefore) <= 1e-9) ||
            viewport.CameraPreset != presetBefore)
            throw new Exception("Dragging the 3D slice plane rotated the camera.");

        // Keyboard [, ], 0
        double beforeBracket = viewport.SliceEta;
        SendKey(viewport, Key.OemOpenBrackets);
        if (!(viewport.SliceEta < beforeBracket - 0.02))
            throw new Exception($"'[' did not nudge SliceEta toward port: before={beforeBracket:F3}, after={viewport.SliceEta:F3}.");

        double afterOpen = viewport.SliceEta;
        SendKey(viewport, Key.OemCloseBrackets);
        if (!(viewport.SliceEta > afterOpen + 0.02))
            throw new Exception($"']' did not nudge SliceEta toward starboard: before={afterOpen:F3}, after={viewport.SliceEta:F3}.");

        SendKey(viewport, Key.D0);
        if (!(Math.Abs(viewport.SliceEta) <= 1e-6))
            throw new Exception($"'0' did not reset SliceEta to 0.00 (Root): actual={viewport.SliceEta:F4}.");
    }

    private static void CheckViewportKeyboardControls()
    {
        var viewport = new StudioFlowViewportControl
        {
            Width = 720,
            Height = 480,
            Bundle = BuildSampleFlowBundle()
        };
        viewport.Measure(new Size(720, 480));
        viewport.Arrange(new Rect(0, 0, 720, 480));

        var presetsSeen = new List<StudioCameraPreset>();
        viewport.OnCameraPresetChanged = p => presetsSeen.Add(p);

        SendKey(viewport, Key.D2);
        if (viewport.CameraPreset != StudioCameraPreset.Top) throw new Exception("Key 2 did not select Top.");
        SendKey(viewport, Key.D3);
        if (viewport.CameraPreset != StudioCameraPreset.Side) throw new Exception("Key 3 did not select Side.");
        SendKey(viewport, Key.D4);
        if (viewport.CameraPreset != StudioCameraPreset.Front) throw new Exception("Key 4 did not select Front.");
        SendKey(viewport, Key.D5);
        if (viewport.CameraPreset != StudioCameraPreset.Back) throw new Exception("Key 5 did not select Back.");
        SendKey(viewport, Key.D1);
        if (viewport.CameraPreset != StudioCameraPreset.Iso) throw new Exception("Key 1 did not select Iso.");

        if (presetsSeen.Count != 5)
            throw new Exception($"Expected 5 OnCameraPresetChanged callbacks, saw {presetsSeen.Count}.");

        double yaw0 = viewport.Camera.YawDeg;
        double pitch0 = viewport.Camera.PitchDeg;
        SendKey(viewport, Key.Left);
        SendKey(viewport, Key.Up);
        if (!viewport.Camera.IsFreeOrbit ||
            !(Math.Abs(viewport.Camera.YawDeg - yaw0) >= 1.0) ||
            !(Math.Abs(viewport.Camera.PitchDeg - pitch0) >= 1.0))
            throw new Exception("Arrow keys did not orbit the camera.");

        SendKey(viewport, Key.R);
        if (viewport.Camera.IsFreeOrbit || viewport.CameraPreset != StudioCameraPreset.Iso)
            throw new Exception("Key R did not reset camera to Iso.");

        // Space toggles streamline animation, respecting ReducedMotion
        viewport.ReducedMotion = false;
        viewport.StreamlineAnimationActive = false;
        SendKey(viewport, Key.Space);
        if (!viewport.StreamlineAnimationActive)
            throw new Exception("Space did not enable streamline animation when ReducedMotion=false.");
        SendKey(viewport, Key.Space);
        if (viewport.StreamlineAnimationActive)
            throw new Exception("Second Space press did not pause streamline animation.");

        viewport.ReducedMotion = true;
        SendKey(viewport, Key.Space);
        if (viewport.StreamlineAnimationActive)
            throw new Exception("Space enabled streamline animation while ReducedMotion=true.");
    }

    private static void CheckHeadlessSkiaRender()
    {
        var bundle = BuildSampleFlowBundle();
        var stiffness = BuildRealStiffnessResult();
        var viewport = new StudioFlowViewportControl
        {
            Width = 720,
            Height = 480,
            Bundle = bundle,
            StiffnessGhost = stiffness,
            SliceEta = 0.28,
            FieldMode = StudioFlowFieldMode.SurfaceCp,
            ShowSurfaceField = true,
            ShowStreamlines = true,
            ShowTipVortex = true,
            ShowDeflectionGhost = true,
            ShowHotspots = true,
            ShowSlicePlane = true
        };
        viewport.Measure(new Size(720, 480));
        viewport.Arrange(new Rect(0, 0, 720, 480));

        StudioViewportRenderStats? frameStats = null;
        viewport.OnFrameRendered = s => frameStats = s;

        // Render via Avalonia RenderTargetBitmap (real SkiaSharp ICustomDrawOperation + DrawVertices path)
        using var rtbCp = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96));
        rtbCp.Render(viewport);
        if (viewport.RenderError is not null)
            throw new Exception($"Headless Skia render reported RenderError={viewport.RenderError}.");
        if (viewport.RenderSerial < 1 || frameStats is null)
            throw new Exception("Headless Skia render did not advance RenderSerial or fire OnFrameRendered.");

        int uniqueColorsCp = CountDistinctSampledColors(rtbCp);
        if (uniqueColorsCp < 4)
            throw new Exception($"Headless Skia Cp render appears blank (only {uniqueColorsCp} distinct colors sampled).");

        // Verify stats & budget
        if (frameStats.MeshTriangleCount < 100 || frameStats.MeshVertexCount < 100)
            throw new Exception($"Mesh triangle/vertex counts too low: tris={frameStats.MeshTriangleCount} verts={frameStats.MeshVertexCount}.");
        if (frameStats.StreamlineCount < 2 || frameStats.StreamlineSegmentCount < 10)
            throw new Exception($"Streamlines not rendered: count={frameStats.StreamlineCount} segs={frameStats.StreamlineSegmentCount}.");
        if (frameStats.VortexRibbonCount < 2)
            throw new Exception($"Vortex ribbons not rendered: count={frameStats.VortexRibbonCount}.");
        if (frameStats.DeflectionGhostSegmentCount < 20)
            throw new Exception($"2g deflection ghost not rendered: segs={frameStats.DeflectionGhostSegmentCount}.");
        if (frameStats.HotspotPinCount != 2)
            throw new Exception($"Expected 2 hotspot pins, got {frameStats.HotspotPinCount}.");
        if (!frameStats.SlicePlaneRendered || !frameStats.HasSliceHandleHitTarget)
            throw new Exception("Slice plane was not rendered in full frame.");
        LaptopChecks.Budget("viewport frame build", frameStats.BuildDurationMs, 250);
        if (string.IsNullOrWhiteSpace(frameStats.DeflectionDisclosureCaption) ||
            !frameStats.DeflectionDisclosureCaption.Contains("inferred", StringComparison.OrdinalIgnoreCase) ||
            !frameStats.DeflectionDisclosureCaption.Contains("sizing", StringComparison.OrdinalIgnoreCase))
            throw new Exception($"Deflection ghost disclosure caption missing Ruling 329 D1 wording: '{frameStats.DeflectionDisclosureCaption}'.");
        if (string.IsNullOrWhiteSpace(frameStats.ColorbarLabel) || !frameStats.ColorbarLabel.Contains("Cp", StringComparison.Ordinal))
            throw new Exception($"Dynamic Cp colorbar label missing from stats: '{frameStats.ColorbarLabel}'.");

        // Switch to batlow wall shear and y+ modes and render cleanly
        viewport.FieldMode = StudioFlowFieldMode.WallShear;
        using var rtbShear = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96));
        rtbShear.Render(viewport);
        if (CountDistinctSampledColors(rtbShear) < 4)
            throw new Exception("Headless Skia WallShear (batlow) render appears blank.");
        if (string.IsNullOrWhiteSpace(frameStats.ColorbarLabel) || !frameStats.ColorbarLabel.Contains("Cf,x", StringComparison.Ordinal))
            throw new Exception($"Dynamic WallShear colorbar label missing from stats: '{frameStats.ColorbarLabel}'.");

        viewport.FieldMode = StudioFlowFieldMode.YPlusWall;
        using var rtbYPlus = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96));
        rtbYPlus.Render(viewport);
        if (CountDistinctSampledColors(rtbYPlus) < 4)
            throw new Exception("Headless Skia YPlusWall (batlow) render appears blank.");
        if (frameStats.ColorbarLabel != StudioCopy.YPlusBandsLegend)
            throw new Exception($"YPlusWall colorbar label did not show 5 discrete bands: '{frameStats.ColorbarLabel}'.");

        // Hotspot pin hit-testing & selection callback
        var pin1Pos = viewport.GetProjectedHotspotCenter("pin-1", new Size(720, 480))
                      ?? throw new Exception("Projected position for pin-1 was null.");
        var hit = viewport.HitTestHotspot(pin1Pos, new Size(720, 480));
        if (hit is null || !string.Equals(hit.PinId, "pin-1", StringComparison.Ordinal))
            throw new Exception($"HitTestHotspot at pin-1 center returned {hit?.PinId ?? "<null>"}.");

        FlowHotspotPin? selectedPin = null;
        viewport.OnHotspotSelected = p => selectedPin = p;
        var pointer = new Avalonia.Input.Pointer(2, PointerType.Mouse, true);
        var pressedProps = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        viewport.RaiseEvent(new PointerPressedEventArgs(viewport, pointer, viewport, pin1Pos, 10, pressedProps, KeyModifiers.None, 1));
        if (selectedPin is null || selectedPin.PinId != "pin-1")
            throw new Exception($"Clicking hotspot pin-1 did not fire OnHotspotSelected (got {selectedPin?.PinId ?? "<null>"}).");
    }

    private static void CheckNoDataAndYPlusBands()
    {
        // Build a simple flat upper quad centered at (0, 0, 0.05) with NaN Cp, null YPlus, and NaN CfX.
        var samples = new List<FlowSurfaceSample>
        {
            new(-0.5, 0.0, true, -0.20, -0.25, 0.05, double.NaN, double.NaN, double.NaN, null, null),
            new(-0.5, 1.0, true,  0.20, -0.25, 0.05, double.NaN, double.NaN, double.NaN, null, null),
            new( 0.5, 0.0, true, -0.20,  0.25, 0.05, double.NaN, double.NaN, double.NaN, null, null),
            new( 0.5, 1.0, true,  0.20,  0.25, 0.05, double.NaN, double.NaN, double.NaN, null, null)
        };
        var prov = new FlowArtifactProvenance("run-nan", "rev-nan", new string('a', 64), new string('b', 64),
            "100", "v2512", "kOmegaSST", 10.0, 2.0, 1026.02, 1671.0, 0.45, false);
        var bundle = new FlowArtifactBundle("bundle-nan", new string('d', 64), prov, 1024,
            samples, [], [], [], [], null, null, null, null, null, false);

        var viewport = new StudioFlowViewportControl
        {
            Width = 400,
            Height = 400,
            Bundle = bundle,
            CameraPreset = StudioCameraPreset.Top,
            FieldMode = StudioFlowFieldMode.SurfaceCp,
            ShowSurfaceField = true,
            ShowStreamlines = false,
            ShowTipVortex = false,
            ShowDeflectionGhost = false,
            ShowHotspots = false,
            ShowSlicePlane = false
        };
        viewport.Measure(new Size(400, 400));
        viewport.Arrange(new Rect(0, 0, 400, 400));

        // Resolve expected PlanMuteBrush and VikZeroBrush RGBs from loaded Styles.axaml
        var theme = Application.Current!.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Default
            ? Avalonia.Styling.ThemeVariant.Dark
            : Application.Current!.ActualThemeVariant;
        if (!Application.Current!.TryFindResource("PlanMuteBrush", theme, out var muteObj) ||
            muteObj is not Avalonia.Media.ISolidColorBrush muteBrush)
            throw new Exception("PlanMuteBrush did not resolve from Styles.axaml.");
        if (!Application.Current!.TryFindResource("VikZeroBrush", theme, out var vikZeroObj) ||
            vikZeroObj is not Avalonia.Media.ISolidColorBrush vikZeroBrush)
            throw new Exception("VikZeroBrush did not resolve from Styles.axaml.");

        using var rtbCp = new RenderTargetBitmap(new PixelSize(400, 400), new Vector(96, 96));
        rtbCp.Render(viewport);
        if (viewport.LastRenderStats is not { NoDataTriangleCount: >= 2 } cpStats)
            throw new Exception($"NaN-Cp mesh did not record NoDataTriangleCount >= 2 (got {viewport.LastRenderStats?.NoDataTriangleCount}).");

        var centerProj = viewport.Camera.Project(0.0, 0.0, 0.05, 400, 400);
        var (r, g, b) = SampleRgb(rtbCp, (int)Math.Round(centerProj.ScreenX), (int)Math.Round(centerProj.ScreenY));
        int distToMute = Math.Abs(r - muteBrush.Color.R) + Math.Abs(g - muteBrush.Color.G) + Math.Abs(b - muteBrush.Color.B);
        int distToVikZero = Math.Abs(r - vikZeroBrush.Color.R) + Math.Abs(g - vikZeroBrush.Color.G) + Math.Abs(b - vikZeroBrush.Color.B);
        if (distToMute > 12 || distToVikZero < 40)
        {
            var corner = SampleRgb(rtbCp, 5, 5);
            var distinctColors = SampleDistinctColors(rtbCp);
            throw new Exception($"NaN-Cp triangle pixel rgb=({r},{g},{b}) at ({centerProj.ScreenX:F1},{centerProj.ScreenY:F1}) did not render as PlanMuteBrush ({muteBrush.Color.R},{muteBrush.Color.G},{muteBrush.Color.B}); corner={corner}, colors=[{string.Join(",", distinctColors.Select(c => $"0x{c:X8}"))}], theme={viewport.ActualThemeVariant}/{Application.Current!.ActualThemeVariant}, bounds={viewport.Bounds}, err={viewport.RenderError ?? "<none>"}, tris={cpStats.MeshTriangleCount}, noData={cpStats.NoDataTriangleCount}.");
        }

        // Null YPlus must also render as no-data
        viewport.FieldMode = StudioFlowFieldMode.YPlusWall;
        using var rtbYp = new RenderTargetBitmap(new PixelSize(400, 400), new Vector(96, 96));
        rtbYp.Render(viewport);
        if (viewport.LastRenderStats is not { NoDataTriangleCount: >= 2 })
            throw new Exception($"Null-y+ mesh did not record NoDataTriangleCount >= 2 (got {viewport.LastRenderStats?.NoDataTriangleCount}).");
        var (yr, yg, yb) = SampleRgb(rtbYp, (int)Math.Round(centerProj.ScreenX), (int)Math.Round(centerProj.ScreenY));
        int distYpMute = Math.Abs(yr - muteBrush.Color.R) + Math.Abs(yg - muteBrush.Color.G) + Math.Abs(yb - muteBrush.Color.B);
        if (distYpMute > 12)
            throw new Exception($"Null-y+ triangle pixel rgb=({yr},{yg},{yb}) did not render as PlanMuteBrush.");

        // NaN Cf,x must also render as no-data
        viewport.FieldMode = StudioFlowFieldMode.WallShear;
        using var rtbCf = new RenderTargetBitmap(new PixelSize(400, 400), new Vector(96, 96));
        rtbCf.Render(viewport);
        if (viewport.LastRenderStats is not { NoDataTriangleCount: >= 2 })
            throw new Exception($"NaN-Cf,x mesh did not record NoDataTriangleCount >= 2 (got {viewport.LastRenderStats?.NoDataTriangleCount}).");

        // Verify Spec C5.1 5 discrete y+ bands (<1, 1-5, 5-30, 30-300, >300)
        int[] bands =
        [
            StudioFlowViewportControl.YPlusBandIndex(0.4),
            StudioFlowViewportControl.YPlusBandIndex(2.5),
            StudioFlowViewportControl.YPlusBandIndex(14.0),
            StudioFlowViewportControl.YPlusBandIndex(120.0),
            StudioFlowViewportControl.YPlusBandIndex(420.0)
        ];
        for (int i = 0; i < bands.Length; i++)
        {
            if (bands[i] != i)
                throw new Exception($"y+ band index mismatch at slot {i}: got {bands[i]}.");
        }
    }

    /// <summary>Signed Cf,x pins zero on vik. y+ legend swatches are the same five flat bands as the surface.</summary>
    private static void CheckSignedCfAndDiscreteYPlus()
    {
        (double Value, int Band)[] edges =
        [
            (0.999, 0), (1, 1), (1.001, 1), (4.999, 1), (5, 2), (29.999, 2), (30, 3), (299.999, 3), (300, 3), (300.001, 4)
        ];
        foreach (var edge in edges)
        {
            int band = StudioFlowViewportControl.YPlusBandIndex(edge.Value);
            if (band != edge.Band)
                throw new Exception($"y+ {edge.Value} mapped to band {band}, expected {edge.Band}.");
        }

        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark, NativeReviewThemes.HighContrast })
        {
            var vik = ThemeStops(theme, "VikNeg2Brush", "VikNeg1Brush", "VikZeroBrush", "VikPos1Brush", "VikPos2Brush");
            var batlow = ThemeStops(theme, "Batlow0Brush", "Batlow1Brush", "Batlow2Brush", "Batlow3Brush", "Batlow4Brush");
            var zero = StudioFlowViewportControl.SampleZeroCentered(vik, 0, 0.02, vik[2]);
            var neg = StudioFlowViewportControl.SampleZeroCentered(vik, -0.01, 0.02, vik[2]);
            var pos = StudioFlowViewportControl.SampleZeroCentered(vik, 0.02, 0.02, vik[2]);
            if (zero != vik[2] || neg == zero || pos == zero || neg == pos)
                throw new Exception($"signed Cf,x is not zero-centered and distinct under {theme}.");
            if (RgbDist(neg, vik[0]) > RgbDist(neg, vik[4]) || RgbDist(pos, vik[4]) > RgbDist(pos, vik[0]))
                throw new Exception($"negative and positive Cf,x landed on the wrong side of zero under {theme}.");

            var viewport = new StudioFlowViewportControl
            {
                Width = 400,
                Height = 400,
                CameraPreset = StudioCameraPreset.Top,
                ShowSurfaceField = true,
                ShowStreamlines = false,
                ShowTipVortex = false,
                ShowDeflectionGhost = false,
                ShowHotspots = false,
                ShowSlicePlane = false
            };
            var scope = new ThemeVariantScope
            {
                Width = 400,
                Height = 400,
                RequestedThemeVariant = theme,
                Child = viewport
            };
            scope.Measure(new Size(400, 400));
            scope.Arrange(new Rect(0, 0, 400, 400));
            if (viewport.ActualThemeVariant != theme)
                throw new Exception($"ThemeVariantScope did not resolve ActualThemeVariant={theme} headlessly (got {viewport.ActualThemeVariant}).");

            viewport.Bundle = FieldQuad([-0.01, 0, 0.02, 0], [1, 1, 1, 1], [0.2, 0, -0.2, 0]);
            viewport.FieldMode = StudioFlowFieldMode.WallShear;
            using (var shear = Draw(viewport))
            {
                double[] cfs = [-0.01, 0, 0.02, 0];
                var fills = viewport.LastUnshadedFillColors;
                if (fills.Length != 4)
                    throw new Exception($"Cf,x fill count {fills.Length} under {theme}.");
                for (int i = 0; i < 4; i++)
                {
                    var expected = StudioFlowViewportControl.SampleZeroCentered(vik, cfs[i], 0.02, vik[2]);
                    if (fills[i] != expected)
                        throw new Exception($"Cf,x {cfs[i]} fill {fills[i]} != {expected} under {theme}.");
                }
                string caption = viewport.LastRenderStats?.ColorbarLabel ?? "";
                if (!caption.Contains("Cf,x", StringComparison.Ordinal) || !caption.Contains('\u2212') || !caption.Contains('+'))
                    throw new Exception($"Cf,x legend is not signed and symmetric: '{caption}'.");
                var legend = viewport.LastLegendSnapshot;
                var swatches = legend.Swatches;
                if (legend.Mode != "vik" || swatches.Length != 1)
                    throw new Exception($"Cf,x legend mode '{legend.Mode}' under {theme}.");
                var bar = swatches[0];
                var mid = SampleRgb(shear, (int)(bar.X + bar.Width / 2), (int)(bar.Y + bar.Height / 2));
                if (Math.Abs(mid.R - vik[2].Red) + Math.Abs(mid.G - vik[2].Green) + Math.Abs(mid.B - vik[2].Blue) > 12)
                    throw new Exception($"Cf,x legend center ({mid.R},{mid.G},{mid.B}) is not VikZero under {theme}.");
            }

            viewport.FieldMode = StudioFlowFieldMode.YPlusWall;
            viewport.Bundle = FieldQuad([0, 0, 0, 0], [0.999, 1, 5, 300], [0, 0, 0, 0]);
            using (var yplus = Draw(viewport))
            {
                var legend = viewport.LastLegendSnapshot;
                var swatches = legend.Swatches;
                var fills = viewport.LastUnshadedFillColors;
                if (legend.Mode != "yplus" || swatches.Length != 5)
                    throw new Exception($"y+ legend '{legend.Mode}' has {swatches.Length} swatches under {theme}.");
                if (!legend.Thresholds.SequenceEqual(StudioFlowViewportControl.YPlusThresholdLabels))
                    throw new Exception("y+ thresholds are not 1, 5, 30, 300.");
                double[] yps = [0.999, 1, 5, 300];
                for (int i = 0; i < 4; i++)
                {
                    int band = StudioFlowViewportControl.YPlusBandIndex(yps[i]);
                    var fill = fills[i];
                    if (fill.Red != batlow[band].Red || fill.Green != batlow[band].Green || fill.Blue != batlow[band].Blue)
                        throw new Exception($"y+ {yps[i]} surface is not band {band} under {theme}.");
                }
                for (int i = 0; i < 5; i++)
                {
                    var sw = swatches[i];
                    var pix = SampleRgb(yplus, (int)(sw.X + sw.Width / 2), (int)(sw.Y + sw.Height / 2));
                    if (Math.Abs(pix.R - batlow[i].Red) + Math.Abs(pix.G - batlow[i].Green) + Math.Abs(pix.B - batlow[i].Blue) > 2)
                        throw new Exception($"y+ swatch {i} pixel ({pix.R},{pix.G},{pix.B}) != stop ({batlow[i].Red},{batlow[i].Green},{batlow[i].Blue}) under {theme}.");
                }
            }

            viewport.Bundle = FieldQuad([0, 0, 0, double.NaN], [4.999, 29.999, 300.001, null], [double.NaN, 0, 0, 0]);
            using (var edgesBmp = Draw(viewport))
            {
                _ = edgesBmp;
                var fills = viewport.LastUnshadedFillColors;
                (double Value, int Band)[] more = [(4.999, 1), (29.999, 2), (300.001, 4)];
                for (int i = 0; i < more.Length; i++)
                {
                    var fill = fills[i];
                    var stop = batlow[more[i].Band];
                    if (fill.Red != stop.Red || fill.Green != stop.Green || fill.Blue != stop.Blue)
                        throw new Exception($"y+ {more[i].Value} surface is not band {more[i].Band} under {theme}.");
                }
                var mute = ThemeStops(theme, "PlanMuteBrush")[0];
                var missing = fills[3];
                if (Math.Abs(missing.Red - mute.Red) + Math.Abs(missing.Green - mute.Green) + Math.Abs(missing.Blue - mute.Blue) > 2)
                    throw new Exception($"null y+ was painted as a data color under {theme}.");
            }

            viewport.FieldMode = StudioFlowFieldMode.SurfaceCp;
            viewport.Bundle = FieldQuad([0, 0, 0, 0], [1, 1, 1, 1], [-0.4, 0, 0.2, 0]);
            using (var cp = Draw(viewport))
            {
                _ = cp;
                var fills = viewport.LastUnshadedFillColors;
                var legend = viewport.LastLegendSnapshot;
                if (fills[1] != vik[2] || legend.Mode != "vik")
                    throw new Exception($"Cp 0 left the neutral vik stop under {theme}.");
            }
        }
    }

    /// <summary>
    /// Regression proof for AVALONIA-COMPOSITION-TORN-RENDER-SNAPSHOT: even with a live Window driving Avalonia's
    /// background composition thread alongside synchronous Draw(viewport) calls across Light, Dark, and HighContrast,
    /// LastLegendSnapshot / LastLegendSwatches never transiently tear to empty or mismatch mode/swatches/thresholds.
    /// </summary>
    private static void CheckCompositionThreadZeroLegendTears()
    {
        var yPlusBundle = FieldQuad([0, 0, 0, 0], [0.999, 1, 5, 300], [0, 0, 0, 0]);
        var cfBundle = FieldQuad([-0.01, 0, 0.02, 0], [1, 1, 1, 1], [0.2, 0, -0.2, 0]);

        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark, NativeReviewThemes.HighContrast })
        {
            var viewport = new StudioFlowViewportControl
            {
                Width = 400,
                Height = 400,
                CameraPreset = StudioCameraPreset.Top,
                ShowSurfaceField = true,
                ShowStreamlines = false,
                ShowTipVortex = false,
                ShowDeflectionGhost = false,
                ShowHotspots = false,
                ShowSlicePlane = false,
                FieldMode = StudioFlowFieldMode.YPlusWall,
                Bundle = yPlusBundle
            };
            var window = new Window { Width = 420, Height = 420, Content = viewport, RequestedThemeVariant = theme };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
                viewport.Measure(new Size(400, 400));
                viewport.Arrange(new Rect(0, 0, 400, 400));
                using (var prime = Draw(viewport))
                    _ = prime;

                using var cts = new CancellationTokenSource();
                int drawing = 0, polledWhileDrawing = 0;
                int tearCount = 0;
                string? firstTear = null;

                var reader = Task.Run(() =>
                {
                    while (!cts.IsCancellationRequested)
                    {
                        bool began = Volatile.Read(ref drawing) == 1;
                        var snap = viewport.LastLegendSnapshot;
                        var swatches = snap.Swatches;
                        var thresholds = snap.Thresholds;
                        bool valid = snap.Mode switch
                        {
                            "yplus" => swatches.Length == 5 && thresholds.Length == 4,
                            "vik" or "batlow" => swatches.Length == 1 && thresholds.Length == 0,
                            _ => false
                        };
                        if (!valid)
                        {
                            Interlocked.Increment(ref tearCount);
                            Interlocked.CompareExchange(
                                ref firstTear,
                                $"torn snapshot mode='{snap.Mode}' swatches={swatches.Length} thresholds={thresholds.Length} under {theme}",
                                null);
                        }
                        var fills = viewport.LastUnshadedFillColors;
                        if (fills.Length != 4)
                        {
                            Interlocked.Increment(ref tearCount);
                            Interlocked.CompareExchange(
                                ref firstTear,
                                $"torn fills count={fills.Length} under {theme}",
                                null);
                        }
                        if (began && Volatile.Read(ref drawing) == 1) Interlocked.Increment(ref polledWhileDrawing);
                    }
                });
                RenderTargetBitmap DrawPolled()
                {
                    Volatile.Write(ref drawing, 1);
                    try { return Draw(viewport); }
                    finally { Volatile.Write(ref drawing, 0); }
                }
                // A tear can only be seen by a poll during a drawing. On a busy machine the reader may not run for a while, so a phase goes
                // on until it had such a poll; a reader that failed ends it, and after 30 s the check is red.
                var phase = Stopwatch.StartNew();
                void Begin() { Interlocked.Exchange(ref polledWhileDrawing, 0); phase.Restart(); }
                bool Unpolled()
                {
                    if (Volatile.Read(ref polledWhileDrawing) > 0 || reader.IsCompleted) return false;
                    if (phase.Elapsed <= TimeSpan.FromSeconds(30)) return true;
                    cts.Cancel();   // else the reader would go on beside the next checks
                    throw new Exception($"The concurrent reader did not poll during a drawing in 30 s under {theme}.");
                }

                // Phase 1: Steady y+ mode while hammering both compositor invalidations and synchronous Draw(viewport).
                Begin();
                for (int iter = 0; iter < 12 || Unpolled(); iter++)
                {
                    viewport.InvalidateVisual();
                    Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
                    using var bmp = DrawPolled();
                    _ = bmp;
                    var swatches = viewport.LastLegendSwatches;
                    if (viewport.LastLegendMode != "yplus" || swatches.Length != 5)
                        throw new Exception($"Steady y+ iter {iter} tore: mode='{viewport.LastLegendMode}', swatches={swatches.Length} under {theme}.");
                    for (int s = 0; s < 5; s++)
                        _ = swatches[s];
                }

                // Phase 2: Alternating WallShear <-> YPlusWall under live composition churn.
                Begin();
                for (int iter = 0; iter < 12 || Unpolled(); iter++)
                {
                    bool useYPlus = (iter & 1) == 0;
                    viewport.FieldMode = useYPlus ? StudioFlowFieldMode.YPlusWall : StudioFlowFieldMode.WallShear;
                    viewport.Bundle = useYPlus ? yPlusBundle : cfBundle;
                    viewport.InvalidateVisual();
                    Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
                    using var bmp = DrawPolled();
                    _ = bmp;
                    var snap = viewport.LastLegendSnapshot;
                    string expectedMode = useYPlus ? "yplus" : "vik";
                    int expectedCount = useYPlus ? 5 : 1;
                    if (snap.Mode != expectedMode || snap.Swatches.Length != expectedCount)
                        throw new Exception($"Alternating iter {iter} expected ({expectedMode},{expectedCount}) got ({snap.Mode},{snap.Swatches.Length}) under {theme}.");
                }

                cts.Cancel();
                reader.GetAwaiter().GetResult();

                if (tearCount > 0)
                    throw new Exception($"Observed {tearCount} torn render snapshots under {theme}: {firstTear}");
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
            }
        }
    }

    private static FlowArtifactBundle FieldQuad(double[] cfX, double?[] yPlus, double[] cp)
    {
        var samples = new List<FlowSurfaceSample>
        {
            new(-0.5, 0.0, true, -0.20, -0.25, 0.05, cp[0], cfX[0], 0.001, yPlus[0], 12),
            new(-0.5, 1.0, true, 0.20, -0.25, 0.05, cp[1], cfX[1], 0.001, yPlus[1], 12),
            new(0.5, 0.0, true, -0.20, 0.25, 0.05, cp[2], cfX[2], 0.001, yPlus[2], 12),
            new(0.5, 1.0, true, 0.20, 0.25, 0.05, cp[3], cfX[3], 0.001, yPlus[3], 12)
        };
        var prov = new FlowArtifactProvenance("run-fr180", "rev-fr180", new string('a', 64), new string('b', 64),
            "100", "v2512", "kOmegaSST", 10.0, 2.0, 1026.02, 1671.0, 0.45, false);
        return new FlowArtifactBundle("bundle-fr180", new string('d', 64), prov, 1024, samples, [], [], [], [], null, null, null, null, null, false);
    }

    private static RenderTargetBitmap Draw(StudioFlowViewportControl viewport)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(400, 400), new Vector(96, 96));
        bitmap.Render(viewport);
        if (viewport.RenderError is not null)
            throw new Exception(viewport.RenderError);
        return bitmap;
    }

    private static SKColor[] ThemeStops(ThemeVariant theme, params string[] keys)
    {
        var stops = new SKColor[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            if (Application.Current?.TryFindResource(keys[i], theme, out var obj) != true || obj is not ISolidColorBrush brush)
                throw new Exception($"{keys[i]} did not resolve under {theme}.");
            stops[i] = new SKColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A);
        }
        return stops;
    }

    private static int RgbDist(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);

    private static void CheckEmptyLoadingErrorStaleStates()
    {
        var viewport = new StudioFlowViewportControl { Width = 480, Height = 320 };
        viewport.Measure(new Size(480, 320));
        viewport.Arrange(new Rect(0, 0, 480, 320));

        // 1. Empty state
        using (var rtbEmpty = new RenderTargetBitmap(new PixelSize(480, 320), new Vector(96, 96)))
        {
            rtbEmpty.Render(viewport);
            if (viewport.RenderError is not null || viewport.LastRenderStats is not { MeshTriangleCount: 0, SlicePlaneRendered: false })
                throw new Exception("Empty state did not render cleanly with zero triangles and no slice plane.");
        }

        // 2. Loading state
        viewport.IsLoading = true;
        using (var rtbLoading = new RenderTargetBitmap(new PixelSize(480, 320), new Vector(96, 96)))
        {
            rtbLoading.Render(viewport);
            if (viewport.RenderError is not null)
                throw new Exception($"Loading state failed with RenderError={viewport.RenderError}.");
        }
        viewport.IsLoading = false;

        // 3. Stale state with bundle
        viewport.Bundle = BuildSampleFlowBundle();
        viewport.IsFlowStale = true;
        using (var rtbStale = new RenderTargetBitmap(new PixelSize(480, 320), new Vector(96, 96)))
        {
            rtbStale.Render(viewport);
            if (viewport.RenderError is not null || viewport.LastRenderStats is not { MeshTriangleCount: > 100 })
                throw new Exception("Stale state did not render bundle cleanly.");
        }

        // 4. Error & RetryRender recovery
        Exception? captured = null;
        viewport.OnRenderFailed = ex => captured = ex;
        viewport.RenderGuard = () => throw new InvalidOperationException("Simulated viewport draw error");
        using (var rtbErr = new RenderTargetBitmap(new PixelSize(480, 320), new Vector(96, 96)))
        {
            rtbErr.Render(viewport);
            if (viewport.RenderError != nameof(InvalidOperationException) || captured is null)
                throw new Exception($"Error state did not capture RenderError or fire OnRenderFailed (error={viewport.RenderError}).");
        }

        viewport.RenderGuard = null;
        viewport.RetryRender();
        using (var rtbRecovered = new RenderTargetBitmap(new PixelSize(480, 320), new Vector(96, 96)))
        {
            rtbRecovered.Render(viewport);
            if (viewport.RenderError is not null)
                throw new Exception($"RetryRender did not clear RenderError (still {viewport.RenderError}).");
        }
    }

    private static void CheckFiftyThousandTriangleBudget()
    {
        // 126 span x 101 chord x 2 surfaces => 125 * 100 * 2 quads * 2 tris = 50,000 triangles.
        const int spanSteps = 126;
        const int chordSteps = 101;
        const double halfSpan = 0.46;
        const double rootChord = 0.14;

        var samples = new List<FlowSurfaceSample>(spanSteps * chordSteps * 2);
        for (int i = 0; i < spanSteps; i++)
        {
            double eta = -0.96 + (1.92 * i) / (spanSteps - 1);
            double absEta = Math.Abs(eta);
            double chord = rootChord * (1.0 - 0.50 * absEta * absEta);
            double y = eta * halfSpan;
            for (int j = 0; j < chordSteps; j++)
            {
                double xc = j / (double)(chordSteps - 1);
                double x = (xc - 0.25) * chord;
                double t = 0.055 * chord * Math.Sin(Math.PI * xc);
                double cp = -0.95 * (1.0 - absEta * absEta) * Math.Sin(Math.PI * xc);
                samples.Add(new FlowSurfaceSample(eta, xc, true, x, y, t, cp, 0.0025, 210.0, 0.75, 28.0));
                samples.Add(new FlowSurfaceSample(eta, xc, false, x, y, -t, 0.25 * (1.0 - xc), 0.0022, 185.0, 0.75, 34.0));
            }
        }

        var prov = new FlowArtifactProvenance("run-50k", "rev-50k", new string('a', 64), new string('b', 64),
            "1240", "v2512", "kOmegaSST", 12.86, 2.1, 1026.02, 1671.0, 0.45, false);
        var bundle = new FlowArtifactBundle("bundle-50k", new string('e', 64), prov, 24_000_000,
            samples, [], [], [], [], 0.15, 0.009, 0.75, -0.95, 28.0, false);

        var viewport = new StudioFlowViewportControl
        {
            Width = 960,
            Height = 640,
            Bundle = bundle,
            SliceEta = 0.28,
            FieldMode = StudioFlowFieldMode.SurfaceCp
        };
        viewport.Measure(new Size(960, 640));
        viewport.Arrange(new Rect(0, 0, 960, 640));

        // Warm up one-time cached topology + JIT
        viewport.BuildRenderStats(new Size(960, 640));

        // Three distinct views; their median is judged, so one scheduler or GC pause cannot fail the frame budget.
        var frames = new StudioViewportRenderStats[3];
        for (int i = 0; i < frames.Length; i++)
        {
            viewport.OrbitCamera(5.0, -2.0);
            frames[i] = viewport.BuildRenderStats(new Size(960, 640));
        }
        foreach (var frame in frames)
        {
            if (frame.MeshTriangleCount < 48_000)
                throw new Exception($"Expected >= 48,000 triangles in 50k stress mesh, got {frame.MeshTriangleCount}.");
        }
        Console.WriteLine($"MEASURE StudioViewport_50kTriangles triangles={frames[0].MeshTriangleCount} samples_ms={string.Join(",", frames.Select(f => f.BuildDurationMs.ToString("F2")))}");
        LaptopChecks.MedianBudget("50k-triangle orbit frame build (30 fps)", [.. frames.Select(frame => frame.BuildDurationMs)], 33);
    }

    private static unsafe (byte R, byte G, byte B) SampleRgb(RenderTargetBitmap bitmap, int x, int y)
    {
        int w = bitmap.PixelSize.Width;
        int h = bitmap.PixelSize.Height;
        int cx = Math.Clamp(x, 0, w - 1);
        int cy = Math.Clamp(y, 0, h - 1);
        int stride = w * 4;
        byte[] buffer = new byte[stride * h];
        fixed (byte* ptr = buffer)
        {
            bitmap.CopyPixels(new PixelRect(0, 0, w, h), (IntPtr)ptr, buffer.Length, stride);
        }
        int idx = cy * stride + cx * 4;
        // Avalonia RenderTargetBitmap is BGRA8888 on Windows
        return (buffer[idx + 2], buffer[idx + 1], buffer[idx]);
    }

    /// <summary>
    /// The view draws its lines with one font and without a second one for what that lacks, so the slice's label may hold no sign that the font
    /// has not. And a caption that is wider than the view is not cut: its last words say that it is no structural sign-off.
    /// </summary>
    private static void CheckDrawnLinesFit()
    {
        using var mono = SKTypeface.FromFamilyName("Consolas", SKFontStyle.Normal);
        string caption = StudioCopy.FormatDeflectionGhostCaption(2.20, -1.27);
        foreach (string line in new[] { StudioCopy.FormatSliceHandleLabel(0.28), StudioCopy.FormatSliceHandleLabel(-0.91), caption })
            if (!mono.ContainsGlyphs(line)) throw new Exception($"The font of the 3D view lacks a sign of \"{line}\".");
        using var paint = new SKPaint { TextSize = 11f, Typeface = mono };
        foreach (float width in new[] { 320f, 600f, 2000f })
        {
            var lines = StudioFlowViewportControl.CaptionLines(caption, width, paint);
            if (string.Join(" ", lines) != caption || lines.Any(l => paint.MeasureText(l) > width) || lines.Count > 1 != paint.MeasureText(caption) > width)
                throw new Exception($"{width}: {string.Join(" | ", lines)}");
        }
    }

    private static void CheckStudioCopyHygiene()
    {
        var type = typeof(StudioCopy);
        var entries = new List<(string Name, string Value)>();

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.FieldType == typeof(string) && field.GetValue(null) is string val)
                entries.Add((field.Name, val));
        }
        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Static))
        {
            if (prop.PropertyType == typeof(string) && prop.GetIndexParameters().Length == 0 && prop.GetValue(null) is string val)
                entries.Add((prop.Name, val));
        }

        // Also include formatted helper outputs
        entries.Add(("FormatSliceHandleLabel(+0.28)", StudioCopy.FormatSliceHandleLabel(0.28)));
        entries.Add(("FormatSliceHandleLabel(-0.91)", StudioCopy.FormatSliceHandleLabel(-0.91)));
        entries.Add(("FormatDeflectionGhostCaption", StudioCopy.FormatDeflectionGhostCaption(2.06, -0.84)));
        entries.Add(("FormatColorbarRange(Cp)", StudioCopy.FormatColorbarRange(-1.35, 1.35, "Cp")));
        entries.Add(("FormatColorbarRange(Cf,x)", StudioCopy.FormatColorbarRange(-0.0014, 0.0042, "Cf,x")));
        entries.Add(("FormatColorbarRange(NaN)", StudioCopy.FormatColorbarRange(double.NaN, 1.0, "Cp")));

        if (entries.Count < 20)
            throw new Exception($"Expected >= 20 public strings on StudioCopy, found {entries.Count}.");

        var violations = new List<string>();
        foreach (var (name, value) in entries)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                violations.Add($"{name}: empty or whitespace");
                continue;
            }
            var labMatch = Lab01BannedRegex.Match(value);
            if (labMatch.Success)
                violations.Add($"{name}: LAB-01 banned word '{labMatch.Value}' in \"{value}\"");

            var labResult = Lab01CopyLint.CheckText(value);
            if (!labResult.Passed)
                violations.Add($"{name}: Lab01CopyLint failed ({labResult.Violations[0].Rule}: {labResult.Violations[0].Snippet})");

            string cleaned = value.Replace("UTF-8", "", StringComparison.Ordinal).Replace("SHA-256", "", StringComparison.Ordinal);
            var idMatch = Fr020InternalIdRegex.Match(cleaned);
            if (idMatch.Success)
                violations.Add($"{name}: FR-020 internal id '{idMatch.Value}' in \"{value}\"");

            if (value.Contains("Grill-Me", StringComparison.OrdinalIgnoreCase) ||
                value.Contains("Accepted source bytes", StringComparison.OrdinalIgnoreCase))
                violations.Add($"{name}: FR-020 internal jargon in \"{value}\"");

            var forbiddenWinMatch = WindowsOnlyForbiddenRegex.Match(value);
            if (forbiddenWinMatch.Success)
                violations.Add($"{name}: Windows-only forbidden token '{forbiddenWinMatch.Value}' in \"{value}\"");
        }

        if (violations.Count > 0)
            throw new Exception("StudioCopy hygiene failures:\n  " + string.Join("\n  ", violations));

        // Verify Ruling 329 D1 mandatory inferred-coupling & sizing-only disclosures
        AssertContainsInsensitive(StudioCopy.StiffnessSizingDisclosure, "inferred", nameof(StudioCopy.StiffnessSizingDisclosure));
        AssertContainsInsensitive(StudioCopy.StiffnessSizingDisclosure, "sizing estimate", nameof(StudioCopy.StiffnessSizingDisclosure));
        AssertContainsInsensitive(StudioCopy.StiffnessSizingDisclosure, "sign-off", nameof(StudioCopy.StiffnessSizingDisclosure));

        AssertContainsInsensitive(StudioCopy.StiffnessInferredCouplingDisclosure, "inferred", nameof(StudioCopy.StiffnessInferredCouplingDisclosure));
        AssertContainsInsensitive(StudioCopy.StiffnessInferredCouplingDisclosure, "bend-twist", nameof(StudioCopy.StiffnessInferredCouplingDisclosure));
        AssertContainsInsensitive(StudioCopy.StiffnessInferredCouplingDisclosure, "sign-off", nameof(StudioCopy.StiffnessInferredCouplingDisclosure));

        AssertContainsInsensitive(StudioCopy.DeflectionGhostCaption, "inferred", nameof(StudioCopy.DeflectionGhostCaption));
        AssertContainsInsensitive(StudioCopy.DeflectionGhostCaption, "sizing estimate", nameof(StudioCopy.DeflectionGhostCaption));
        AssertContainsInsensitive(StudioCopy.DeflectionGhostCaption, "sign-off", nameof(StudioCopy.DeflectionGhostCaption));
    }

    private static void CheckZeroDeclaredEvents()
    {
        var studioTypes = new[]
        {
            typeof(StudioFlowViewportControl),
            typeof(StudioCamera3D),
            typeof(StudioCopy)
        };
        foreach (var t in studioTypes)
        {
            var events = t.GetEvents(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
            if (events.Length > 0)
                throw new Exception($"{t.Name} declares {events.Length} C# event(s) ({string.Join(", ", events.Select(e => e.Name))}); use Action<...>? callbacks instead.");
        }
    }

    private static void SendKey(StudioFlowViewportControl control, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        control.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Source = control,
            Key = key,
            KeyModifiers = modifiers
        });

    private static void AssertContainsInsensitive(string text, string token, string fieldName)
    {
        if (!text.Contains(token, StringComparison.OrdinalIgnoreCase))
            throw new Exception($"{fieldName} missing required Ruling 329 D1 token '{token}': \"{text}\".");
    }

    private static double Dot(FlowPoint3D a, FlowPoint3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static double Length(FlowPoint3D v) => Math.Sqrt(Dot(v, v));

    private static int CountDistinctSampledColors(RenderTargetBitmap bitmap) => SampleDistinctColors(bitmap).Count;

    private static unsafe HashSet<int> SampleDistinctColors(RenderTargetBitmap bitmap)
    {
        int w = bitmap.PixelSize.Width;
        int h = bitmap.PixelSize.Height;
        int stride = w * 4;
        byte[] buffer = new byte[stride * h];
        fixed (byte* ptr = buffer)
        {
            bitmap.CopyPixels(new PixelRect(0, 0, w, h), (IntPtr)ptr, buffer.Length, stride);
        }

        var colors = new HashSet<int>();
        for (int y = 0; y < h; y += 8)
        {
            int rowOffset = y * stride;
            for (int x = 0; x < w; x += 8)
            {
                int idx = rowOffset + x * 4;
                int argb = (buffer[idx + 3] << 24) | (buffer[idx + 2] << 16) | (buffer[idx + 1] << 8) | buffer[idx];
                colors.Add(argb);
            }
        }
        return colors;
    }

    private static FlowArtifactBundle BuildSampleFlowBundle()
    {
        const double halfSpan = 0.46;
        const double rootChord = 0.14;
        const int spanSteps = 17;
        const int chordSteps = 9;

        var samples = new List<FlowSurfaceSample>(spanSteps * chordSteps * 2);
        var slices = new List<FlowSectionSlice>();

        for (int i = 0; i < spanSteps; i++)
        {
            double eta = -0.96 + (1.92 * i) / (spanSteps - 1);
            double absEta = Math.Abs(eta);
            double chord = rootChord * (1.0 - 0.55 * absEta * absEta);
            double y = eta * halfSpan;
            double xSweep = 0.04 * absEta * absEta;
            double zAnhedral = -0.025 * absEta * absEta;

            var upperList = new List<FlowSurfaceSample>(chordSteps);
            var lowerList = new List<FlowSurfaceSample>(chordSteps);

            for (int j = 0; j < chordSteps; j++)
            {
                double xc = j / (double)(chordSteps - 1);
                double thickness = 0.11 * chord * (2.969 * Math.Sqrt(xc) - 1.26 * xc - 3.516 * xc * xc + 2.843 * xc * xc * xc - 1.015 * xc * xc * xc * xc) * 0.5;
                double camber = 0.02 * chord * Math.Sin(Math.PI * xc);
                double x = (xc - 0.25) * chord + xSweep;

                double spanLoad = Math.Exp(-Math.Pow((absEta - 0.28) / 0.50, 2));
                double cpUpper = xc < 0.05 ? 0.45 - xc * 18.0 : -1.05 * spanLoad * Math.Exp(-Math.Pow((xc - 0.15) / 0.35, 2));
                double cpLower = 0.35 * (1.0 - 0.7 * xc) * (1.0 - 0.3 * absEta);
                double cfUpper = (absEta > 0.85 && xc > 0.75) ? -0.0014 : 0.0032 * (1.0 - 0.6 * xc);
                double cfLower = 0.0028 * (1.0 - 0.5 * xc);
                double yPlus = 0.45 + 0.45 * (1.0 - xc);

                var sUp = new FlowSurfaceSample(eta, xc, true, x, y, zAnhedral + camber + thickness, cpUpper, cfUpper, cfUpper * 85000.0, yPlus, 27.6);
                var sLo = new FlowSurfaceSample(eta, xc, false, x, y, zAnhedral + camber - thickness, cpLower, cfLower, cfLower * 85000.0, yPlus, 34.0);
                samples.Add(sUp);
                samples.Add(sLo);
                upperList.Add(sUp);
                lowerList.Add(sLo);
            }

            if (i % 4 == 0)
            {
                slices.Add(new FlowSectionSlice(
                    eta, y, chord, "RootProfile", upperList, lowerList,
                    upperList.Min(s => s.Cp), 27.6, upperList.Min(s => s.CfX), absEta > 0.85));
            }
        }

        var streamlines = new List<FlowStreamline3D>();
        foreach (double seedEta in new[] { -0.60, 0.0, 0.28, 0.60 })
        {
            var pts = new List<FlowPoint3D>();
            double y = seedEta * halfSpan;
            for (int k = 0; k <= 12; k++)
            {
                double x = -0.18 + (k / 12.0) * 0.52;
                double z = 0.015 * Math.Sin(Math.PI * Math.Clamp((x + 0.05) / 0.22, 0.0, 1.0)) - 0.025 * seedEta * seedEta;
                pts.Add(new FlowPoint3D(x, y, z));
            }
            streamlines.Add(new FlowStreamline3D($"sl-{seedEta:+0.00;-0.00}", seedEta, pts, "exit-domain"));
        }

        var vortices = new List<FlowVortexRibbon3D>();
        foreach (double sign in new[] { -1.0, 1.0 })
        {
            var pts = new List<FlowPoint3D>();
            for (int k = 0; k <= 10; k++)
            {
                double dx = (k / 10.0) * 0.34;
                pts.Add(new FlowPoint3D(0.08 + dx, sign * (halfSpan * 0.98 - 0.012 * dx), -0.025 + 0.01 * dx));
            }
            vortices.Add(new FlowVortexRibbon3D(sign > 0 ? "vortex-stbd" : "vortex-port", 6.2e4, pts, 0.014));
        }

        var pins = new List<FlowHotspotPin>
        {
            new("pin-1", "suction-peak", "Peak suction", "Inner-mid upper surface suction peak", 0.28, 0.15, -0.01, 0.28 * halfSpan, 0.012, -1.05, "Cp", "RootProfile", "/edit tc 10.8"),
            new("pin-2", "shear-reversal", "Tip shear reversal", "Outer trailing-edge wall-shear reversal", 0.91, 0.85, 0.07, 0.91 * halfSpan, -0.016, -0.0014, "Cf,x", "TipProfile", "/edit washout -1.8")
        };

        var prov = new FlowArtifactProvenance(
            RunId: "run-w2b-01",
            AcceptedId: "rev-w2b-01",
            SurfaceHash: new string('a', 64),
            MeshHash: new string('b', 64),
            TimeDirectory: "1240",
            SolverVersion: "v2512",
            TurbulenceModel: "kOmegaSST",
            SpeedMps: 12.86,
            AlphaDeg: 2.1,
            WaterRhoKgPerM3: 1026.02,
            WaterPvPa: 1671.0,
            DepthRefMeters: 0.45,
            IsInSituCheckpoint: false);

        return new FlowArtifactBundle(
            BundleId: "bundle-w2b-01",
            ContentHash: new string('c', 64),
            Provenance: prov,
            EstimatedDiskBytes: 2_400_000,
            SurfaceSamples: samples,
            HotspotPins: pins,
            SectionSlices: slices,
            Streamlines: streamlines,
            VortexRibbons: vortices,
            Cl: 0.149,
            Cd: 0.0091,
            YPlusP95: 0.78,
            MinCp: -1.05,
            MinVCritKnots: 27.6,
            HasShearReversal: true) { FlowFieldSource = "postProcessing/flowField/1240: near, tip" };
    }

    private static StiffnessSizingResult BuildRealStiffnessResult()
    {
        string examplePath = Path.Combine(AppContext.BaseDirectory, "Assets", "example.foil");
        byte[] foilBytes = File.ReadAllBytes(examplePath);
        var spec = new StiffnessSpecInput(
            Construction: StiffnessConstructions.MonolithicSpar,
            LaminateId: "ud-sm-carbon-135",
            FiberBiasDeg: 10.0,
            TotalLoadNewtons: 1050.0);
        return StiffnessSizingEngine.Evaluate(foilBytes, spec);
    }

    private static void CheckCandidateSurfaceHeadlessRender()
    {
        string examplePath = Path.Combine(AppContext.BaseDirectory, "Assets", "example.foil");
        byte[] foilBytes = File.ReadAllBytes(examplePath);
        var candidateSurface = Placement.Surface(foilBytes, "candidate-test", 1, CancellationToken.None, stations: 29, chordSamples: 45);
        var stiffness = BuildRealStiffnessResult();

        var viewport = new StudioFlowViewportControl
        {
            Width = 720,
            Height = 480,
            Bundle = null,
            CandidateSurface = candidateSurface,
            StiffnessGhost = stiffness,
            SliceEta = 0.35,
            ShowSurfaceField = true,
            ShowDeflectionGhost = true,
            ShowSlicePlane = true
        };
        viewport.Measure(new Size(720, 480));
        viewport.Arrange(new Rect(0, 0, 720, 480));

        using var rtb = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96));
        rtb.Render(viewport);

        if (viewport.RenderError is not null)
            throw new Exception($"CandidateSurface headless render failed with RenderError={viewport.RenderError}.");
        var stats = viewport.LastRenderStats
            ?? throw new Exception("CandidateSurface headless render did not record LastRenderStats.");
        if (stats.MeshTriangleCount < 1000 || !stats.SlicePlaneRendered || stats.DeflectionGhostSegmentCount < 20)
            throw new Exception(
                $"CandidateSurface stats incomplete: tris={stats.MeshTriangleCount}, slice={stats.SlicePlaneRendered}, ghostSegs={stats.DeflectionGhostSegmentCount}.");
        if (stats.ColorbarLabel is not null)
            throw new Exception($"CandidateSurface without FlowBundle must not display a fake CFD colorbar ('{stats.ColorbarLabel}').");
        if (CountDistinctSampledColors(rtb) < 4)
            throw new Exception("CandidateSurface headless render appears visually blank.");
    }

    private static void CheckFiveOneClickFlowPresetsInViewport()
    {
        string examplePath = Path.Combine(AppContext.BaseDirectory, "Assets", "example.foil");
        byte[] foilBytes = File.ReadAllBytes(examplePath);
        string surfaceHash = Identity.Blake3(foilBytes);

        // 1. Local synthesized bundle at elevated AoA: suction pockets, and no wall shear, because the local preview computes none
        var localBundle = LocalFlowBundleSynthesizer.Synthesize(
            foilDslBytes: foilBytes,
            acceptedId: "rev-w7-local",
            surfaceHash: surfaceHash,
            speedKnots: 18.0,
            alphaDeg: 8.5);
        if (!localBundle.IsLocalSynthesis)
            throw new Exception("Synthesized bundle must mark IsLocalSynthesis=true.");

        // The 2D slice of the same preview says so too, inside and outside the angles of the Live GPU screen.
        foreach (double alpha in new[] { 3.5, 8.5 })
        {
            var cut = LocalFlowBundleSynthesizer.Synthesize(foilBytes, "rev-w7-local", surfaceHash, 18.0, alpha);
            var slice = new StudioSlice2DViewportControl { Width = 720, Height = 420, Snapshot = CfdWorkbench.Analysis.LiveGpu.LiveSlice2DSynthesizer.Build(foilBytes, 0.38, cut) };
            slice.Measure(new Size(720, 420));
            slice.Arrange(new Rect(0, 0, 720, 420));
            using var frame = new RenderTargetBitmap(new PixelSize(720, 420), new Vector(96, 96));
            frame.Render(slice);
            string sliceSaid = string.Join(" | ", slice.LastDrawnText);
            if (!sliceSaid.Contains("separation not assessed: the local preview computes no wall shear", StringComparison.Ordinal) || sliceSaid.Contains("pressure recovery flagged", StringComparison.Ordinal))
                throw new Exception($"the slice of the local preview at {alpha}° says: {sliceSaid}");
        }

        // The recovery field of the Live GPU tier is a screen and no wall shear.
        var live = new StudioFlowViewportControl { Width = 720, Height = 480, Bundle = localBundle with { IsLocalSynthesis = false, IsLiveGpuSimulation = true }, FieldMode = StudioFlowFieldMode.WallShear, ShowSurfaceField = true };
        live.Measure(new Size(720, 480));
        live.Arrange(new Rect(0, 0, 720, 480));
        using (var liveFrame = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96))) liveFrame.Render(live);
        if (!live.LastDrawnText.Contains("pressure recovery screen: colours only, no scale"))
            throw new Exception("the recovery field of the Live GPU tier is captioned: " + string.Join(" | ", live.LastDrawnText));

        // 2. OpenFOAM RANS bundle (un-enriched on input; StudioFlowViewportControl enriches in memory without altering ContentHash)
        var openFoamBundle = BuildSampleFlowBundle();
        string originalHash = openFoamBundle.ContentHash;
        if (openFoamBundle.IsLocalSynthesis || openFoamBundle.VelocityVectors is not null || openFoamBundle.CavitationPockets is not null)
            throw new Exception("Sample OpenFOAM bundle fixture expected un-enriched IsLocalSynthesis=false state.");

        foreach (var (label, bundle) in new[] { ("LocalSynthesis", localBundle), ("OpenFoamRans", openFoamBundle) })
        {
            var viewport = new StudioFlowViewportControl
            {
                Width = 800,
                Height = 520,
                Bundle = bundle,
                SliceEta = 0.38
            };
            viewport.Measure(new Size(800, 520));
            viewport.Arrange(new Rect(0, 0, 800, 520));

            FlowVisualizationPreset? lastCallbackPreset = null;
            viewport.OnVisualizationPresetChanged = p => lastCallbackPreset = p;

            StudioViewportRenderStats RenderPreset(FlowVisualizationPreset preset, bool viaProperty)
            {
                if (viaProperty)
                    viewport.VisualizationPreset = preset;
                else
                    viewport.SelectVisualizationPreset(preset);

                using var rtb = new RenderTargetBitmap(new PixelSize(800, 520), new Vector(96, 96));
                rtb.Render(viewport);
                if (viewport.RenderError is not null)
                    throw new Exception($"{label}/{preset} reported RenderError={viewport.RenderError}.");
                if (CountDistinctSampledColors(rtb) < 5)
                    throw new Exception($"{label}/{preset} rendered fewer than 5 distinct colors.");
                return viewport.LastRenderStats
                    ?? throw new Exception($"{label}/{preset} did not publish LastRenderStats.");
            }

            // Preset 1: VelocityVectorsAndForces
            var sVel = RenderPreset(FlowVisualizationPreset.VelocityVectorsAndForces, viaProperty: false);
            if (sVel.ActivePreset != FlowVisualizationPreset.VelocityVectorsAndForces ||
                lastCallbackPreset != FlowVisualizationPreset.VelocityVectorsAndForces)
                throw new Exception($"{label}: VelocityVectorsAndForces did not activate or fire callback.");
            if (sVel.VelocityVectorCount < 10 || sVel.ForceVectorCount < 8)
                throw new Exception($"{label}: VelocityVectorsAndForces counts too low: vel={sVel.VelocityVectorCount}, force={sVel.ForceVectorCount}.");
            if (viewport.Bundle is { IsLocalSynthesis: true, Cd: not null } && !viewport.LastDrawnText.Any(t => t.EndsWith("(local preview, Ncrit 4)", StringComparison.Ordinal)))
                throw new Exception($"{label}: the drag of the local preview does not name its Ncrit: {string.Join(" | ", viewport.LastDrawnText)}");

            if (viewport.Bundle is { IsLocalSynthesis: true } shown)
            {
                const string forward = "Some strips show a forward force: the wake's upwash tilts their lift forward. Only the sum over the wing is a drag.";
                bool Says() => viewport.LastDrawnText.Any(t => t.Contains(forward, StringComparison.Ordinal));
                bool before = Says();
                viewport.Bundle = shown with { SpanForceVectors = [.. shown.SpanForceVectors!.Select((f, i) => i == 2 ? f with { DragPerMeterN = -4.0, DragFx = -4.0 } : f)] };
                RenderPreset(FlowVisualizationPreset.VelocityVectorsAndForces, viaProperty: false);
                if (before != shown.SpanForceVectors!.Any(f => f.DragPerMeterN < 0) || !Says())
                    throw new Exception($"{label}: an arrow against the flow is not named: {string.Join(" | ", viewport.LastDrawnText)}");
                viewport.Bundle = shown;
            }

            // Preset 2: SurfacePressureAndSeparation (via VisualizationPreset property setter to test T4 binding seam)
            var sSep = RenderPreset(FlowVisualizationPreset.SurfacePressureAndSeparation, viaProperty: true);
            if (sSep.ActivePreset != FlowVisualizationPreset.SurfacePressureAndSeparation ||
                viewport.FieldMode != StudioFlowFieldMode.SurfaceCp ||
                !viewport.ShowSurfaceField ||
                !viewport.ShowHotspots)
                throw new Exception($"{label}: SurfacePressureAndSeparation did not configure SurfaceCp + Hotspots.");
            if (viewport.Bundle is { IsLocalSynthesis: true })
            {
                string said = string.Join(" | ", viewport.LastDrawnText);
                if (sSep.SeparationSegmentCount != 0 || said.Contains("Cf,x", StringComparison.Ordinal) ||
                    !said.Contains("separation not assessed: the local preview computes no wall shear", StringComparison.Ordinal))
                    throw new Exception($"{label}: the local preview draws {sSep.SeparationSegmentCount} separation segments and says: {said}");
                viewport.FieldMode = StudioFlowFieldMode.WallShear;
                using var shearFrame = new RenderTargetBitmap(new PixelSize(800, 520), new Vector(96, 96));
                shearFrame.Render(viewport);
                if (!viewport.LastDrawnText.Contains("Wall shear not assessed: the local preview computes none"))
                    throw new Exception($"{label}: the wall shear view of the local preview says: {string.Join(" | ", viewport.LastDrawnText)}");
            }
            else if (sSep.SeparationSegmentCount < 2)
                throw new Exception($"{label}: SurfacePressureAndSeparation expected SeparationSegmentCount >= 2, got {sSep.SeparationSegmentCount}.");

            // Preset 3: StreamlinesAndSpanwiseSlices
            var sSlice = RenderPreset(FlowVisualizationPreset.StreamlinesAndSpanwiseSlices, viaProperty: false);
            if (sSlice.ActivePreset != FlowVisualizationPreset.StreamlinesAndSpanwiseSlices ||
                !viewport.ShowStreamlines ||
                !viewport.ShowSlicePlane)
                throw new Exception($"{label}: StreamlinesAndSpanwiseSlices did not enable streamlines and slice plane.");
            if (sSlice.StreamlineCount < 2 || !sSlice.SlicePlaneRendered)
                throw new Exception($"{label}: StreamlinesAndSpanwiseSlices expected streamlines >= 2 & SlicePlaneRendered, got sl={sSlice.StreamlineCount}, slice={sSlice.SlicePlaneRendered}.");

            // Preset 4: WingtipVortices
            var sVortex = RenderPreset(FlowVisualizationPreset.WingtipVortices, viaProperty: true);
            if (sVortex.ActivePreset != FlowVisualizationPreset.WingtipVortices || !viewport.ShowTipVortex)
                throw new Exception($"{label}: WingtipVortices did not enable ShowTipVortex.");
            if (sVortex.VortexRibbonCount < 2 || sVortex.SwirlRingSegmentCount < 40)
                throw new Exception($"{label}: WingtipVortices expected >= 2 ribbons and >= 40 swirl segments, got ribbons={sVortex.VortexRibbonCount}, swirlSegs={sVortex.SwirlRingSegmentCount}.");

            // Preset 5: Cavitation
            var sCav = RenderPreset(FlowVisualizationPreset.Cavitation, viaProperty: false);
            if (sCav.ActivePreset != FlowVisualizationPreset.Cavitation ||
                viewport.FieldMode != StudioFlowFieldMode.CavitationVCrit)
                throw new Exception($"{label}: Cavitation did not switch FieldMode to CavitationVCrit.");
            if (sCav.CavitationPocketCount < 1)
                throw new Exception($"{label}: Cavitation expected CavitationPocketCount >= 1, got {sCav.CavitationPocketCount}.");
        }

        if (!string.Equals(openFoamBundle.ContentHash, originalHash, StringComparison.Ordinal))
            throw new Exception("In-memory preset enrichment mutated OpenFOAM FlowArtifactBundle.ContentHash.");

        // Ruling 333 D5 under presets: when FlowFieldSource is null, VelocityVectorCount == 0, StreamlineCount == 0,
        // VortexRibbonCount == 0, SwirlRingSegmentCount == 0, and FlowFieldCaption == OlderFlowResultNote.
        var unsampledOpenFoam = openFoamBundle with { FlowFieldSource = null };
        var vpUnsampled = new StudioFlowViewportControl
        {
            Width = 720,
            Height = 480,
            Bundle = unsampledOpenFoam
        };
        vpUnsampled.Measure(new Size(720, 480));
        vpUnsampled.Arrange(new Rect(0, 0, 720, 480));

        vpUnsampled.SelectVisualizationPreset(FlowVisualizationPreset.VelocityVectorsAndForces);
        using (var rtb1 = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96)))
            rtb1.Render(vpUnsampled);
        var stUnsampledVel = vpUnsampled.LastRenderStats!;
        if (stUnsampledVel.VelocityVectorCount != 0 ||
            stUnsampledVel.StreamlineCount != 0 ||
            stUnsampledVel.VortexRibbonCount != 0 ||
            stUnsampledVel.FlowFieldCaption != StudioFlowViewportControl.OlderFlowResultNote)
            throw new Exception($"Ruling 333 D5 violated in VelocityVectorsAndForces: vel={stUnsampledVel.VelocityVectorCount}, caption='{stUnsampledVel.FlowFieldCaption}'.");

        vpUnsampled.SelectVisualizationPreset(FlowVisualizationPreset.WingtipVortices);
        using (var rtb2 = new RenderTargetBitmap(new PixelSize(720, 480), new Vector(96, 96)))
            rtb2.Render(vpUnsampled);
        var stUnsampledVor = vpUnsampled.LastRenderStats!;
        if (stUnsampledVor.VortexRibbonCount != 0 ||
            stUnsampledVor.SwirlRingSegmentCount != 0 ||
            stUnsampledVor.FlowFieldCaption != StudioFlowViewportControl.OlderFlowResultNote)
            throw new Exception($"Ruling 333 D5 violated in WingtipVortices: ribbons={stUnsampledVor.VortexRibbonCount}, swirl={stUnsampledVor.SwirlRingSegmentCount}.");
    }

    private static void CheckResultsOneClickFlowPresets()
    {
        string caseDir = TestTemp.NewDirectory("w7-t3-results-presets-");
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            PropertiesViewTests.WaitIdle(controller, window);
            PropertiesViewTests.Pump(controller.OpenExampleAsync());
            PropertiesViewTests.WaitIdle(controller, window);

            controller.SetAnalysisConditions(controller.AnalysisOperatingPoint with { HRef = 0.45 }, controller.AnalysisWater); // the cavitation view needs a depth
            controller.EnterResults();
            PropertiesViewTests.WaitIdle(controller, window);

            var resultsView = host.ModelView.ResultsView;
            var canvas = resultsView.FindControl<ResultsFieldCanvas>("FieldCanvas")
                ?? throw new Exception("FieldCanvas missing in ResultsWorkspaceView.");
            var btnPressure = resultsView.FindControl<Button>("ResultsPresetSurfacePressureButton")
                ?? throw new Exception("ResultsPresetSurfacePressureButton missing.");
            var btnVelocity = resultsView.FindControl<Button>("ResultsPresetVelocityForcesButton")
                ?? throw new Exception("ResultsPresetVelocityForcesButton missing.");
            var btnStreamlines = resultsView.FindControl<Button>("ResultsPresetStreamlinesSliceButton")
                ?? throw new Exception("ResultsPresetStreamlinesSliceButton missing.");
            var btnVortices = resultsView.FindControl<Button>("ResultsPresetWingtipVorticesButton")
                ?? throw new Exception("ResultsPresetWingtipVorticesButton missing.");
            var btnCavitation = resultsView.FindControl<Button>("ResultsPresetCavitationButton")
                ?? throw new Exception("ResultsPresetCavitationButton missing.");
            var slicePanel = resultsView.FindControl<Control>("ResultsSliceEtaPanel")
                ?? throw new Exception("ResultsSliceEtaPanel missing.");
            var sliceSlider = resultsView.FindControl<Slider>("ResultsSliceEtaSlider")
                ?? throw new Exception("ResultsSliceEtaSlider missing.");
            var tierBadgeText = resultsView.FindControl<TextBlock>("ResultsPresetTierBadgeText")
                ?? throw new Exception("ResultsPresetTierBadgeText missing.");
            var provMethodText = resultsView.FindControl<TextBlock>("ProvMethodText")
                ?? throw new Exception("ProvMethodText missing.");
            var provEvidenceText = resultsView.FindControl<TextBlock>("ProvEvidenceLabelText")
                ?? throw new Exception("ProvEvidenceLabelText missing.");

            foreach (Control ctrl in new Control[] { btnPressure, btnVelocity, btnStreamlines, btnVortices, btnCavitation, sliceSlider })
            {
                string? a11yName = AutomationProperties.GetName(ctrl);
                string? tip = ToolTip.GetTip(ctrl) as string;
                if (string.IsNullOrWhiteSpace(a11yName) || string.IsNullOrWhiteSpace(tip))
                    throw new Exception($"Control '{ctrl.Name}' missing AutomationProperties.Name or ToolTip.Tip.");
                string labelText = (ctrl as ContentControl)?.Content as string ?? "";
                foreach (string s in new[] { a11yName, tip, labelText })
                {
                    if (string.IsNullOrEmpty(s)) continue;
                    if (Lab01BannedRegex.IsMatch(s) || Fr020InternalIdRegex.IsMatch(s))
                        throw new Exception($"Control '{ctrl.Name}' failed LAB-01 / FR-020 copy hygiene: \"{s}\".");
                }
            }

            void ClickAndSettle(Button button)
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PropertiesViewTests.WaitIdle(controller, window);
            }

            void RenderCanvas()
            {
                canvas.Measure(new Size(640, 320));
                canvas.Arrange(new Rect(0, 0, 640, 320));
                using var rtb = new RenderTargetBitmap(new PixelSize(640, 320), new Vector(96, 96));
                rtb.Render(canvas);
            }

            // Phase 1: No OpenFOAM .cfdflow.json loaded -> auto-synthesizes LocalFlowBundleSynthesizer bundle & discloses local provenance!
            ClickAndSettle(btnVelocity);
            RenderCanvas();
            if (resultsView.ActiveVisualizationPreset != FlowVisualizationPreset.VelocityVectorsAndForces ||
                resultsView.ActiveFlowBundle is not { IsLocalSynthesis: true })
                throw new Exception("Velocity & Forces preset did not auto-synthesize a local 3D preview bundle.");
            if (canvas.RenderedVelocityVectorCount < 10 || canvas.RenderedForceVectorCount < 8)
                throw new Exception($"ResultsFieldCanvas local Velocity & Forces counts too low: vel={canvas.RenderedVelocityVectorCount}, force={canvas.RenderedForceVectorCount}.");
            if (tierBadgeText.Text != ResultsFieldCanvas.LocalSynthesisBadgeLabel ||
                !(provMethodText.Text ?? "").Contains("Local 3D VLM", StringComparison.Ordinal) ||
                !(provEvidenceText.Text ?? "").Contains("Local synthesis", StringComparison.OrdinalIgnoreCase))
                throw new Exception($"Results provenance did not clearly disclose local synthesis: badge='{tierBadgeText.Text}', method='{provMethodText.Text}', evidence='{provEvidenceText.Text}'.");
            if (slicePanel.IsVisible)
                throw new Exception("ResultsSliceEtaPanel must stay hidden when Streamlines & Slices is not active.");

            ClickAndSettle(btnPressure);
            RenderCanvas();
            string pressureSaid = resultsView.FindControl<TextBlock>("ProvVariableText")!.Text + " | " + resultsView.FindControl<TextBlock>("ProvRangeText")!.Text + " | " + canvas.LastPresetHeader;
            if (canvas.RenderedSeparationSegmentCount != 0 || pressureSaid.Contains("Cf,x", StringComparison.Ordinal) || pressureSaid.Contains("attached", StringComparison.Ordinal) ||
                pressureSaid.Split("separation not assessed: the local preview computes no wall shear").Length != 3)
                throw new Exception($"Results, local preview: a wall shear that nothing computed: {pressureSaid}");

            ClickAndSettle(btnStreamlines);
            RenderCanvas();
            if (!slicePanel.IsVisible || !canvas.RenderedSlicePlane || canvas.RenderedStreamlineCount < 4)
                throw new Exception($"Results Streamlines & Slices failed: panelVisible={slicePanel.IsVisible}, slice={canvas.RenderedSlicePlane}, streamlines={canvas.RenderedStreamlineCount}.");
            sliceSlider.Value = -0.44;
            PropertiesViewTests.WaitIdle(controller, window);
            if (!(Math.Abs(canvas.SliceEta - (-0.44)) <= 1e-3))
                throw new Exception($"ResultsSliceEtaSlider did not update FieldCanvas.SliceEta (got {canvas.SliceEta}).");

            ClickAndSettle(btnVortices);
            RenderCanvas();
            if (slicePanel.IsVisible || canvas.RenderedVortexRibbonCount < 2 || canvas.RenderedSwirlRingSegmentCount < 30)
                throw new Exception($"Results Wingtip Vortices failed: panelVisible={slicePanel.IsVisible}, ribbons={canvas.RenderedVortexRibbonCount}, swirl={canvas.RenderedSwirlRingSegmentCount}.");

            ClickAndSettle(btnCavitation);
            RenderCanvas();
            if (canvas.RenderedCavitationPocketCount < 1)
                throw new Exception($"Results Cavitation preset expected >= 1 pocket, got {canvas.RenderedCavitationPocketCount}.");

            // Phase 2: Persisted 3D OpenFOAM .cfdflow.json bundle in CaseRootDirectory/flow -> switches to 3D OpenFOAM RANS provenance!
            string flowDir = Path.Combine(caseDir, StudioFlowStore.FolderName);
            Directory.CreateDirectory(flowDir);
            FlowArtifactExtractor.WriteBundle(SealFlowBundleForDisk(BuildSampleFlowBundle()), flowDir);
            resultsView.CaseRootDirectory = caseDir;

            ClickAndSettle(btnPressure);
            RenderCanvas();
            if (resultsView.ActiveFlowBundle is not { IsLocalSynthesis: false } ||
                tierBadgeText.Text != ResultsFieldCanvas.OpenFoamRansBadgeLabel ||
                canvas.LastProvenanceBadge != ResultsFieldCanvas.OpenFoamRansBadgeLabel)
                throw new Exception($"OpenFOAM bundle was not loaded or badged: local={resultsView.ActiveFlowBundle?.IsLocalSynthesis}, badge='{tierBadgeText.Text}'.");
            if (canvas.RenderedSeparationSegmentCount < 2)
                throw new Exception($"Results OpenFOAM Pressure & Separation expected >= 2 separation segments, got {canvas.RenderedSeparationSegmentCount}.");

            ClickAndSettle(btnVelocity);
            RenderCanvas();
            if (canvas.RenderedVelocityVectorCount < 8 || canvas.RenderedForceVectorCount < 8)
                throw new Exception($"Results OpenFOAM Velocity & Forces counts too low: vel={canvas.RenderedVelocityVectorCount}, force={canvas.RenderedForceVectorCount}.");

            // Check visible text hygiene across ResultsWorkspaceView after preset renders
            foreach (var tb in resultsView.GetLogicalDescendants().OfType<TextBlock>())
            {
                string txt = tb.Text ?? "";
                if (string.IsNullOrWhiteSpace(txt)) continue;
                if (Lab01BannedRegex.IsMatch(txt))
                    throw new Exception($"LAB-01 violation in ResultsWorkspaceView TextBlock '{tb.Name}': \"{txt}\"");
            }
        }
        finally
        {
            window.Close();
            try
            {
                if (Directory.Exists(caseDir))
                    Directory.Delete(caseDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static void CheckRoundedAndSculptedTipParityInStudioViewport()
    {
        var spec = new CfdWorkbench.Core.WingDesign.MultiSectionWingSpec(
            WingName: "Sculpted Rounded Tip Test",
            SpanMeters: 0.90,
            RootChordMeters: 0.112,
            TipChordMeters: 0.032,
            SweepQuarterChordDeg: 5.0,
            PlanformOutline: CfdWorkbench.Core.WingDesign.PlanformOutline.SweptInflectedSurf,
            ArchFamily: CfdWorkbench.Core.WingDesign.ArchFamily.Gull,
            ArchAngleDeg: 3.0,
            WashoutDeg: -1.5,
            TeThicknessMm: 0.50,
            Stations:
            [
                new CfdWorkbench.Core.WingDesign.SpanStationSpec("root", 0.0, "cfdw-glide-root-115", 0.115),
                new CfdWorkbench.Core.WingDesign.SpanStationSpec("55%", 0.55, "cfdw-dw-105", 0.105),
                new CfdWorkbench.Core.WingDesign.SpanStationSpec("tip", 1.0, "cfdw-tip-ramp-084", 0.084)
            ],
            TipStyle: "rounded",
            TipCapRatio: 1.0);
        var seeded = CfdWorkbench.Core.WingDesign.MultiSectionRecipeSeeder.EmitFoilDsl(spec);
        var openSpec = spec with { TipStyle = "open" };
        var openSeeded = CfdWorkbench.Core.WingDesign.MultiSectionRecipeSeeder.EmitFoilDsl(openSpec);

        var roundedSurface = Placement.Surface(seeded.FoilDslBytes, seeded.SurfaceHash, 1, CancellationToken.None, stations: 41, chordSamples: 51);
        var flatTipSurface = Placement.Surface(openSeeded.FoilDslBytes, openSeeded.SurfaceHash, 1, CancellationToken.None, stations: 41, chordSamples: 51);

        int outboardStations = roundedSurface.Sections.Count(s => s.Eta > 0.95);
        if (outboardStations < 5)
            throw new Exception($"Expected smooth tip-clustered stations (> 0.95), got only {outboardStations}.");

        var localBundle = LocalFlowBundleSynthesizer.Synthesize(
            foilDslBytes: seeded.FoilDslBytes,
            acceptedId: "rev-round-tip",
            surfaceHash: seeded.SurfaceHash,
            speedKnots: 16.0,
            alphaDeg: 3.5);

        // 1. Compare flat tip vs 3D rounded tip cap triangle counts in shaded mode (ShowSurfaceField = false)
        var vpFlat = new StudioFlowViewportControl
        {
            Width = 720, Height = 480, CandidateSurface = flatTipSurface, Bundle = null, ShowSurfaceField = false
        };
        vpFlat.Measure(new Size(720, 480));
        vpFlat.Arrange(new Rect(0, 0, 720, 480));
        var flatStats = vpFlat.BuildRenderStats(new Size(720, 480));

        var vpRounded = new StudioFlowViewportControl
        {
            Width = 720, Height = 480, CandidateSurface = roundedSurface, Bundle = localBundle, IsFlowStale = false, ShowSurfaceField = false
        };
        vpRounded.Measure(new Size(720, 480));
        vpRounded.Arrange(new Rect(0, 0, 720, 480));
        var shadedStats = vpRounded.BuildRenderStats(new Size(720, 480));

        if (shadedStats.MeshTriangleCount <= flatStats.MeshTriangleCount + 200)
            throw new Exception(
                $"Expected 3D TipCapMath rounded end-cap triangles in Studio viewport ({shadedStats.MeshTriangleCount} vs flat {flatStats.MeshTriangleCount}).");

        // 2. Turn ShowSurfaceField = true (Cp scalar view) and verify zero mesh degradation (exact same full-span tip-capped triangle count!)
        vpRounded.ShowSurfaceField = true;
        var cpStats = vpRounded.BuildRenderStats(new Size(720, 480));
        if (cpStats.MeshTriangleCount != shadedStats.MeshTriangleCount)
            throw new Exception(
                $"Toggling ShowSurfaceField on must project Cp onto the full rounded CandidateSurface mesh without dropping tip geometry (cpTris={cpStats.MeshTriangleCount}, shadedTris={shadedStats.MeshTriangleCount}).");
        if (cpStats.NoDataTriangleCount != 0 || string.IsNullOrWhiteSpace(cpStats.ColorbarLabel))
            throw new Exception(
                $"Projected rounded-tip Cp mesh had unexpected NoDataTriangleCount={cpStats.NoDataTriangleCount} or missing colorbar '{cpStats.ColorbarLabel}'.");
    }

    private static FlowArtifactBundle SealFlowBundleForDisk(FlowArtifactBundle draft)
    {
        string hash = Identity.Blake3(FlowArtifactExtractor.Serialize(draft with { BundleId = "", ContentHash = "", EstimatedDiskBytes = 0 }));
        var sealedBundle = draft with { BundleId = "flow-" + hash[..24], ContentHash = hash };
        long size = FlowArtifactExtractor.Serialize(sealedBundle).LongLength;
        for (int pass = 0; pass < 4 && sealedBundle.EstimatedDiskBytes != size; pass++)
        {
            sealedBundle = sealedBundle with { EstimatedDiskBytes = size };
            size = FlowArtifactExtractor.Serialize(sealedBundle).LongLength;
        }
        return sealedBundle;
    }
}
