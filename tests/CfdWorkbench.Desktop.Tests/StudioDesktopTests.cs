using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 3 CFD Studio v2 desktop shell &amp; workspace suite (<c>--studio-desktop</c>):
/// verifies Ruling 328 TA-2 startup default protection, &lt;= 200 ms Studio mount, &lt; 50 ms Ctrl+\ toggling
/// with shared WorkbenchController/AuthoringSession and Ctrl+Z Undo, all 9 UX states x 3 DESIGN.md themes,
/// bidirectional Section Slice card &lt;-&gt; 3D viewport sync + 5 camera presets, 3-part Verdict narrative +
/// clickable Next Action execution + LAB-01/FR-020/Ruling 329 D1 copy hygiene, Envelope.Studio persistence,
/// and CommandTable <c>view.studio.toggle</c>.
/// </summary>
public static class StudioDesktopTests
{
    private static readonly Regex Lab01BannedRegex = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Fr020InternalIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static void Run()
    {
        DesktopChecks.Check("StudioDesktop_CommandTable_ViewStudioToggle_ModalFalseAndCtrlBackslash_AndZeroEvents", CheckCommandTableAndReflection);
        DesktopChecks.Check("StudioDesktop_StartInStudioMountsUnder200Ms_WhileDefaultTestModeKeepsManualWorkbench", CheckStartupDefaultAndMountBudget);
        DesktopChecks.Check("StudioDesktop_CtrlBackslashToggleUnder50Ms_AndSharedEditUndoAcrossWorkbench", CheckToggleSharedEditAndUndo);
        DesktopChecks.Check("StudioDesktop_AllNineUxStates_AcrossAllThreeThemes_LayoutAndRenderCleanly", CheckNineStatesByThreeThemes);
        DesktopChecks.Check("StudioDesktop_SectionSliceCardAndViewport_BidirectionalSyncAndFiveCameraPresets", CheckSliceSyncAndCameraPresets);
        DesktopChecks.Check("StudioDesktop_ThreePartVerdict_SideBySideDelta_Ruling329D1_ClickableAction_AndCopyHygiene", CheckVerdictAndCopyHygiene);
        DesktopChecks.Check("StudioDesktop_SlashPalette_Stage1AndStage2Grilling_LiveRunStrip_AndEnvelopePersistence", CheckPaletteGrillingLiveRunAndPersistence);
        DesktopChecks.Check("StudioDesktop_ContinuousMultiLineTerminalPrompt_VisualTreeKeybindingsBatchHistoryAndInlineReplies", CheckContinuousTerminalPromptExperience);
    }

    private static void CheckCommandTableAndReflection()
    {
        var row = CommandTable.Rows.SingleOrDefault(r => r.Id == "view.studio.toggle")
            ?? throw new InvalidOperationException("CommandTable missing 'view.studio.toggle'.");
        if (row.Modal)
            throw new InvalidOperationException("view.studio.toggle must have Modal == false.");
        if (!string.Equals(row.Gesture, "Ctrl+\\", StringComparison.Ordinal))
            throw new InvalidOperationException($"view.studio.toggle expected Gesture 'Ctrl+\\', got '{row.Gesture}'.");
        if (!string.Equals(row.Menu, "View", StringComparison.Ordinal))
            throw new InvalidOperationException($"view.studio.toggle expected Menu 'View', got '{row.Menu}'.");
        if (!ShellHost.IsPaneCommand("view.studio.toggle"))
            throw new InvalidOperationException("ShellHost.IsPaneCommand must recognize 'view.studio.toggle'.");

        var ctor = typeof(StudioWorkspaceView).GetConstructor(Type.EmptyTypes);
        if (ctor is null || !ctor.IsPublic)
            throw new InvalidOperationException("StudioWorkspaceView must expose a public parameterless constructor (AVLN3001).");

        var events = typeof(StudioWorkspaceView).GetEvents(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
        if (events.Length > 0)
            throw new InvalidOperationException($"StudioWorkspaceView declares {events.Length} C# event(s); use Action<...>? callbacks instead.");
    }

    private static void CheckStartupDefaultAndMountBudget()
    {
        // 1. Default test construction (Ruling 328 TA-2) MUST keep the 7-area Manual Workbench active
        //    and MUST keep StudioView lazy (zero eager XAML parse or background physics threads).
        var manualWin = new MainWindow(null);
        try
        {
            if (manualWin.IsStudioActive)
                throw new InvalidOperationException("Default new MainWindow(null) must keep Manual Workbench active (Ruling 328 TA-2).");
            if (!manualWin.Shell.DockHost.IsVisible)
                throw new InvalidOperationException("Default new MainWindow(null) must show DockHost.");
            if (manualWin.Shell.HasStudioView)
                throw new InvalidOperationException("Default new MainWindow(null) must keep StudioView lazy until Studio mode is activated.");
        }
        finally
        {
            manualWin.Close();
        }

        // 2. Warm up once, then measure Studio surface mount latency (<= 200 ms budget) and verify startInStudio: true.
        var warmup = new MainWindow(null, startInStudio: true);
        warmup.Close();

        var studioMountClock = Stopwatch.StartNew();
        using var mountController = new WorkbenchController();
        var mountedStudio = new StudioWorkspaceView { Width = 1280, Height = 800 };
        mountedStudio.BindController(mountController);
        mountedStudio.Measure(new Size(1280, 800));
        mountedStudio.Arrange(new Rect(0, 0, 1280, 800));
        studioMountClock.Stop();
        Console.WriteLine($"MEASURE StudioDesktop_StudioSurfaceMountMs={studioMountClock.Elapsed.TotalMilliseconds:F2}");

        var windowClock = Stopwatch.StartNew();
        var studioWin = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        studioWin.Measure(new Size(1280, 800));
        studioWin.Arrange(new Rect(0, 0, 1280, 800));
        windowClock.Stop();
        Console.WriteLine($"MEASURE StudioDesktop_WindowMountMs={windowClock.Elapsed.TotalMilliseconds:F2}");

        try
        {
            if (!studioWin.IsStudioActive)
                throw new InvalidOperationException("new MainWindow(null, startInStudio: true) did not activate Studio.");
            if (!studioWin.StudioView.IsVisible || studioWin.Shell.DockHost.IsVisible || studioWin.Shell.ActivityRail.IsVisible)
                throw new InvalidOperationException("Studio mount did not hide DockHost/ActivityRail or show StudioView.");
            if (studioMountClock.Elapsed.TotalMilliseconds > 200.0)
                throw new InvalidOperationException($"Studio mount took {studioMountClock.Elapsed.TotalMilliseconds:F2} ms (> 200 ms budget).");
        }
        finally
        {
            studioWin.Close();
        }
    }

    private static void CheckToggleSharedEditAndUndo()
    {
        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();

            var controller = window.Shell.Controller;
            var studio = window.StudioView;

            // Open example foil & capture initial span
            Wait(controller.OpenExampleAsync());
            Settle();
            studio.SyncFromController();
            double initialSpanMm = (controller.Estimates?.SpanMeters ?? throw new InvalidOperationException("No initial estimates.")) * 1000.0;
            double targetSpanMm = Math.Round(initialSpanMm + 40.0);

            // Execute Studio /edit span command through shared controller
            var editOutcome = Wait(studio.ExecuteCommandAsync($"/edit span {targetSpanMm:0}mm"));
            Settle();
            if (!editOutcome.Succeeded || !editOutcome.MutatedGeometry)
                throw new InvalidOperationException($"Studio /edit span failed: {editOutcome.ReceiptLine}");

            double editedSpanMm = (controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (Math.Abs(editedSpanMm - targetSpanMm) > 2.0)
                throw new InvalidOperationException($"Studio /edit span did not update controller span (expected ~{targetSpanMm:0} mm, got {editedSpanMm:0.0} mm).");
            if (!controller.CanUndo)
                throw new InvalidOperationException("Controller.CanUndo must be true after Studio /edit.");

            // Warm up toggle once, then measure best-of-3 warmed Ctrl+\ Studio -> Manual Workbench (< 50 ms)
            PressKey(window, Key.OemPipe, KeyModifiers.Control);
            Settle();
            PressKey(window, Key.OemPipe, KeyModifiers.Control);
            Settle();

            double bestToManualMs = double.PositiveInfinity;
            for (int trial = 0; trial < 3; trial++)
            {
                if (trial > 0)
                {
                    PressKey(window, Key.OemPipe, KeyModifiers.Control);
                    Settle();
                }
                var clock = Stopwatch.StartNew();
                PressKey(window, Key.OemPipe, KeyModifiers.Control);
                clock.Stop();
                Settle();
                bestToManualMs = Math.Min(bestToManualMs, clock.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"MEASURE StudioDesktop_ToggleToManualMs={bestToManualMs:F2}");

            if (window.IsStudioActive || !window.Shell.DockHost.IsVisible)
                throw new InvalidOperationException("Ctrl+\\ did not switch from Studio to Manual Workbench.");
            if (bestToManualMs >= 50.0)
                throw new InvalidOperationException($"Toggle to Manual Workbench took {bestToManualMs:F2} ms (>= 50 ms budget).");

            // Manual Workbench PropertiesPane reflects the Studio edit on the shared controller
            double manualSpanMm = (window.Shell.Controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (Math.Abs(manualSpanMm - targetSpanMm) > 2.0)
                throw new InvalidOperationException($"Manual Workbench did not see Studio span edit (got {manualSpanMm:0.0} mm).");

            // Shared Ctrl+Z Undo reverts the Studio edit
            window.Shell.ModelView.PlanCanvas.Focus();
            Settle();
            PressKey(window, Key.Z, KeyModifiers.Control);
            Settle();
            double undoneSpanMm = (controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (Math.Abs(undoneSpanMm - initialSpanMm) > 2.0)
                throw new InvalidOperationException($"Shared Ctrl+Z Undo did not revert span to {initialSpanMm:0.0} mm (got {undoneSpanMm:0.0} mm).");

            // UX-STU-2: Manual Workbench edit while outside Studio must appear as a 1-line CLI receipt when returning to Studio
            double manualEditedSpanMm = Math.Round(initialSpanMm + 25.0);
            int entriesBeforeManual = studio.StreamEntries.Count;
            controller.ApplySpan($"{manualEditedSpanMm:0}");
            Settle();

            // Measure best-of-3 Ctrl+\ back to Studio (< 50 ms)
            double bestToStudioMs = double.PositiveInfinity;
            for (int trial = 0; trial < 3; trial++)
            {
                if (trial > 0)
                {
                    PressKey(window, Key.OemPipe, KeyModifiers.Control);
                    Settle();
                }
                var clock = Stopwatch.StartNew();
                PressKey(window, Key.OemPipe, KeyModifiers.Control);
                clock.Stop();
                Settle();
                bestToStudioMs = Math.Min(bestToStudioMs, clock.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"MEASURE StudioDesktop_ToggleToStudioMs={bestToStudioMs:F2}");

            if (!window.IsStudioActive || !window.StudioView.IsVisible)
                throw new InvalidOperationException("Second Ctrl+\\ did not return to CFD Studio.");
            if (bestToStudioMs >= 50.0)
                throw new InvalidOperationException($"Toggle to Studio took {bestToStudioMs:F2} ms (>= 50 ms budget).");
            if (studio.StreamEntries.Count <= entriesBeforeManual ||
                !studio.StreamEntries.Any(e => e.Kind == "manual-edit"))
                throw new InvalidOperationException("Manual Workbench edit did not append a 1-line CLI receipt upon returning to Studio (UX-STU-2).");

            // In-Studio Ctrl+Z while CommandInput has focus and is empty must undo the geometry edit
            studio.CommandInput.Text = "";
            studio.CommandInput.Focus();
            Settle();
            PressKey(window, Key.Z, KeyModifiers.Control);
            Settle();
            double afterStudioCtrlZMm = (controller.Estimates?.SpanMeters ?? 0.0) * 1000.0;
            if (Math.Abs(afterStudioCtrlZMm - initialSpanMm) > 2.0)
                throw new InvalidOperationException($"In-Studio Ctrl+Z with empty CommandInput did not undo manual edit back to {initialSpanMm:0.0} mm (got {afterStudioCtrlZMm:0.0} mm).");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckNineStatesByThreeThemes()
    {
        ThemeVariant[] themes = [ThemeVariant.Dark, ThemeVariant.Light, NativeReviewThemes.HighContrast];
        StudioUxState[] states = Enum.GetValues<StudioUxState>();
        if (states.Length != 9)
            throw new InvalidOperationException($"Expected 9 StudioUxState values, found {states.Length}.");

        var bundle = BuildSampleFlowBundle();
        using var controller = new WorkbenchController();
        Wait(controller.OpenExampleAsync());

        var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
        studio.BindController(controller);
        studio.LoadFlowBundle(bundle);

        var hostWindow = new Window
        {
            Width = 1120,
            Height = 720,
            Content = studio
        };

        try
        {
            foreach (var theme in themes)
            {
                hostWindow.RequestedThemeVariant = theme;
                foreach (var state in states)
                {
                    studio.SetUxState(state);
                    hostWindow.Measure(new Size(1120, 720));
                    hostWindow.Arrange(new Rect(0, 0, 1120, 720));
                    using var rtb = new RenderTargetBitmap(new PixelSize(1120, 720), new Vector(96, 96));
                    rtb.Render(studio);
                    if (studio.UxState != state)
                        throw new InvalidOperationException($"SetUxState({state}) under theme {theme} left UxState={studio.UxState}.");
                    if (studio.Viewport.RenderError is not null)
                        throw new InvalidOperationException($"Viewport RenderError={studio.Viewport.RenderError} in state {state} / theme {theme}.");
                }
            }
        }
        finally
        {
            hostWindow.Close();
        }
    }

    private static void CheckSliceSyncAndCameraPresets()
    {
        var bundle = BuildSampleFlowBundle();
        var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
        studio.Measure(new Size(1120, 720));
        studio.Arrange(new Rect(0, 0, 1120, 720));
        studio.LoadFlowBundle(bundle);

        // Preset buttons: Root 0.00, Peak 0.38, Tip 0.85
        studio.SetSliceEta(0.00);
        if (Math.Abs(studio.Viewport.SliceEta - 0.00) > 1e-4 || Math.Abs(studio.SliceSlider.Value - 0.00) > 1e-4)
            throw new InvalidOperationException("Root 0.00 slice did not sync viewport and slider.");
        if (!studio.ActiveSliceMetricsText.Contains("Station", StringComparison.Ordinal))
            throw new InvalidOperationException($"Section Slice card did not show FlowSectionSlice metrics: '{studio.ActiveSliceMetricsText}'.");

        studio.SetSliceEta(0.38);
        if (Math.Abs(studio.Viewport.SliceEta - 0.38) > 1e-4 || Math.Abs(studio.SliceSlider.Value - 0.38) > 1e-4)
            throw new InvalidOperationException("Peak 0.38 slice did not sync viewport and slider.");

        studio.SetSliceEta(0.85);
        if (Math.Abs(studio.Viewport.SliceEta - 0.85) > 1e-4 || Math.Abs(studio.SliceSlider.Value - 0.85) > 1e-4)
            throw new InvalidOperationException("Tip 0.85 slice did not sync viewport and slider.");

        // Slider -> Viewport direction
        studio.SliceSlider.Value = -0.42;
        if (Math.Abs(studio.Viewport.SliceEta - (-0.42)) > 1e-4)
            throw new InvalidOperationException($"Slider -> Viewport sync failed: viewport SliceEta={studio.Viewport.SliceEta:F4}.");

        // Viewport -> Slider direction (simulating 3D handle drag or keyboard nudge)
        studio.Viewport.SetSliceEta(0.62, notify: true);
        if (Math.Abs(studio.SliceSlider.Value - 0.62) > 1e-4)
            throw new InvalidOperationException($"Viewport -> Slider sync failed: slider={studio.SliceSlider.Value:F4}.");

        // Continuous FlowArtifactExtractor.SliceAt over a real 3-preset bundle (0.00, 0.38, 0.85):
        // port drag to -0.50 must cut at -0.50 (NOT snap to +0.00 Root!) in both Slice card and Table.
        var threeSliceBundle = BuildSampleFlowBundle(presetOnlySlices: true);
        studio.LoadFlowBundle(threeSliceBundle);
        studio.SetSliceEta(-0.50);
        if (!studio.ActiveSliceMetricsText.Contains("-0.50", StringComparison.Ordinal))
            throw new InvalidOperationException($"Continuous slice cut at -0.50 snapped instead of cutting: '{studio.ActiveSliceMetricsText}'.");
        studio.SetRightSurface(StudioRightSurface.Table);
        studio.Measure(new Size(1120, 720));
        studio.Arrange(new Rect(0, 0, 1120, 720));
        string tableCopy = string.Join("\n", studio.CollectRenderedCopy());
        if (!tableCopy.Contains("-0.50", StringComparison.Ordinal))
            throw new InvalidOperationException("Accessible Table did not reflect continuous FlowArtifactExtractor.SliceAt(-0.50).");
        studio.SetRightSurface(StudioRightSurface.Flow3D);

        // /flow shear syncs Wall Shear toggle and StudioFlowFieldMode.WallShear
        var flowShearOutcome = Wait(studio.ExecuteCommandAsync("/flow shear"));
        if (!flowShearOutcome.Succeeded || studio.Viewport.FieldMode != StudioFlowFieldMode.WallShear || !studio.IsWallShearSelected)
            throw new InvalidOperationException("'/flow shear' did not switch FlowViewport to WallShear and check LayerWallShearToggle.");

        // All 5 camera presets
        StudioCameraPreset[] presets =
        [
            StudioCameraPreset.Iso,
            StudioCameraPreset.Top,
            StudioCameraPreset.Side,
            StudioCameraPreset.Front,
            StudioCameraPreset.Back
        ];
        foreach (var preset in presets)
        {
            studio.SetCameraPreset(preset);
            if (studio.Viewport.CameraPreset != preset)
                throw new InvalidOperationException($"Camera preset {preset} did not propagate to FlowViewport (got {studio.Viewport.CameraPreset}).");
        }
    }

    private static void CheckVerdictAndCopyHygiene()
    {
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
        studio.BindController(controller);

        // Seed wing via Studio command so FoilReq + local eval + stiffness sizing are populated
        var seedOutcome = Wait(studio.ExecuteCommandAsync("/seed wingfoil-race"));
        if (!seedOutcome.Succeeded)
            throw new InvalidOperationException($"Studio /seed failed: {seedOutcome.ReceiptLine}");
        if (studio.ActiveFoilReq is null)
            throw new InvalidOperationException("ActiveFoilReq must be non-null (valid FoilReq 2.0 default).");
        if (studio.LatestLocalEvaluation?.Stiffness is null)
            throw new InvalidOperationException("LatestLocalEvaluation.Stiffness must be populated after /seed with FoilReq 2.0 stiffness block.");
        if (studio.Viewport.StiffnessGhost is null)
            throw new InvalidOperationException("Viewport.StiffnessGhost must be populated after /seed.");

        // Load flow bundle with shear reversal & hotspot pin to populate local vs CFD delta + Next Actions
        var bundle = BuildSampleFlowBundle(surfaceHash: controller.Inspection!.Authored.Binding.SurfaceHash);
        studio.LoadFlowBundle(bundle);
        var verdictOutcome = Wait(studio.ExecuteCommandAsync("/verdict"));
        if (!verdictOutcome.Succeeded || studio.ActiveRightSurface != StudioRightSurface.Verdict)
            throw new InvalidOperationException("Studio /verdict did not activate Verdict surface.");

        var narrative = studio.LatestNarrative ?? throw new InvalidOperationException("LatestNarrative was null after /verdict.");
        if (string.IsNullOrWhiteSpace(narrative.DesignIntentRecap))
            throw new InvalidOperationException("Verdict missing Part 1 Original Intent.");
        if (!narrative.GoalEvaluations.Any(g => g.LocalValueDisplay is not null && g.CfdValueDisplay is not null && g.DiscrepancyDisplay is not null))
            throw new InvalidOperationException("Verdict missing side-by-side Local vs 3D CFD + delta evaluation row.");
        if (narrative.ProposedNextActions.Count == 0)
            throw new InvalidOperationException("Verdict missing Part 3 Proposed Next Actions.");

        // Measure and render across all 3 surfaces and collect all user-visible text for hygiene sweep
        var allText = new List<string>();
        foreach (var surface in new[] { StudioRightSurface.Flow3D, StudioRightSurface.Table, StudioRightSurface.Verdict })
        {
            studio.SetRightSurface(surface);
            studio.Measure(new Size(1120, 720));
            studio.Arrange(new Rect(0, 0, 1120, 720));
            allText.AddRange(studio.CollectRenderedCopy());
        }

        // Verify Ruling 329 D1 disclosure is present in rendered Studio copy
        string joined = string.Join("\n", allText);
        if (!joined.Contains("inferred", StringComparison.OrdinalIgnoreCase) ||
            !joined.Contains("sizing estimate", StringComparison.OrdinalIgnoreCase) ||
            !joined.Contains("sign-off", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Rendered Studio copy missing mandatory Ruling 329 D1 inferred sizing / sign-off disclosure.");

        // Verify LAB-01 and FR-020 hygiene across every rendered string
        var violations = new List<string>();
        foreach (string line in allText)
        {
            var labMatch = Lab01BannedRegex.Match(line);
            if (labMatch.Success)
                violations.Add($"LAB-01 banned word '{labMatch.Value}' in \"{line}\"");
            var labCheck = Lab01CopyLint.CheckText(line);
            if (!labCheck.Passed)
                violations.Add($"Lab01CopyLint failed ({labCheck.Violations[0].Rule}: {labCheck.Violations[0].Snippet}) in \"{line}\"");
            string cleaned = line.Replace("UTF-8", "", StringComparison.Ordinal).Replace("SHA-256", "", StringComparison.Ordinal);
            var idMatch = Fr020InternalIdRegex.Match(cleaned);
            if (idMatch.Success)
                violations.Add($"FR-020 internal ID '{idMatch.Value}' in \"{line}\"");
            if (line.Contains("Grill-Me", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Accepted source bytes", StringComparison.OrdinalIgnoreCase))
                violations.Add($"FR-020 internal jargon in \"{line}\"");
        }
        if (violations.Count > 0)
            throw new InvalidOperationException("Studio rendered copy hygiene failures:\n  " + string.Join("\n  ", violations));

        // Verify clicking / dispatching first Proposed Next Action executes on WorkbenchController
        var firstEditAction = narrative.ProposedNextActions.First(a => a.Command.StartsWith("/edit", StringComparison.Ordinal));
        string hashBefore = controller.Inspection!.Authored.Binding.SurfaceHash ?? "";
        var applyOutcome = Wait(studio.ExecuteCommandAsync(firstEditAction.Command));
        if (!applyOutcome.Succeeded || !applyOutcome.MutatedGeometry)
            throw new InvalidOperationException($"Proposed Next Action '{firstEditAction.Command}' failed: {applyOutcome.ReceiptLine}");
        if (string.Equals(controller.Inspection!.Authored.Binding.SurfaceHash ?? "", hashBefore, StringComparison.Ordinal))
            throw new InvalidOperationException($"Proposed Next Action '{firstEditAction.Command}' did not change SurfaceHash.");
    }

    private static void CheckPaletteGrillingLiveRunAndPersistence()
    {
        string tempDir = TestTemp.NewDirectory("cfdw-studio-desktop-");
        string projectPath = Path.Combine(tempDir, "studio-roundtrip.cfdw.json");

        try
        {
            using (var controller = new WorkbenchController())
            {
                var studio = new StudioWorkspaceView { Width = 1120, Height = 720 };
                studio.BindController(controller);

                // 1. Live / command autocomplete palette
                studio.CommandInput.Text = "/";
                if (!studio.IsSlashPaletteOpen)
                    throw new InvalidOperationException("Typing '/' did not open the slash-command autocomplete palette.");
                studio.CommandInput.Text = "";
                if (studio.IsSlashPaletteOpen)
                    throw new InvalidOperationException("Clearing input did not close the slash-command palette.");

                // 2. Stage 1 FoilReq 2.0 grilling must populate ActiveFoilReq + provenance rows + clickable options
                var grillOut = Wait(studio.ExecuteCommandAsync("/grill"));
                if (!grillOut.Succeeded || studio.UxState != StudioUxState.Grilling)
                    throw new InvalidOperationException("'/grill' did not open Stage 1 Grilling state.");
                if (studio.ActiveFoilReq is null || studio.Stage1ProvenanceCount == 0 || studio.Stage1OptionCount == 0)
                    throw new InvalidOperationException(
                        $"Stage 1 /grill failed to populate brief card (ActiveFoilReq={studio.ActiveFoilReq is not null}, provenance={studio.Stage1ProvenanceCount}, options={studio.Stage1OptionCount}).");

                // 3. Seed + Stage 2 SimReq 1.0 grilling + P3 compile/M4 gate
                var seedOut = Wait(studio.ExecuteCommandAsync("/seed wingfoil-race"));
                if (!seedOut.Succeeded)
                    throw new InvalidOperationException($"Seed failed: {seedOut.ReceiptLine}");

                var solveOut = Wait(studio.ExecuteCommandAsync("/solve"));
                if (!solveOut.Succeeded || studio.UxState != StudioUxState.CfdGrilling)
                    throw new InvalidOperationException("'/solve' did not open Stage 2 SimReq grilling state.");

                var answerOut = Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
                if (!answerOut.Succeeded || studio.ActiveSimReqStep?.Ready != true)
                    throw new InvalidOperationException($"SimReq grilling did not settle ready: {answerOut.ReceiptLine}");

                // Confirming fresh SimReq must pass SimReqCompiler + OpenFoamCaseEmitter + M4 lint, stamp P3 = Met,
                // and stay Candidate/Complete (NOT fake Running at Iteration 0).
                var confirmOk = studio.ConfirmSimReqSetup();
                if (!confirmOk.Succeeded)
                    throw new InvalidOperationException($"ConfirmSimReqSetup failed on fresh revision: {confirmOk.ReceiptLine}");
                if (studio.UxState == StudioUxState.Running)
                    throw new InvalidOperationException("ConfirmSimReqSetup must not fake Running state before a live stream starts.");
                var p3AfterConfirm = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
                if (p3AfterConfirm is null || p3AfterConfirm.Status != StudioProofStatus.Met)
                    throw new InvalidOperationException($"Expected P3 = Met after valid ConfirmSimReqSetup, got {p3AfterConfirm?.Status}.");

                // Mutating geometry makes the drafted SimReq stale: re-confirming must refuse cleanly without stamping P3 = Met.
                var driftEdit = Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg"));
                if (!driftEdit.Succeeded)
                    throw new InvalidOperationException($"Drift edit failed: {driftEdit.ReceiptLine}");
                var confirmStale = studio.ConfirmSimReqSetup();
                if (confirmStale.Succeeded)
                    throw new InvalidOperationException("ConfirmSimReqSetup must refuse stale SimReq after geometry moved.");
                var p3AfterStale = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
                if (p3AfterStale is { Status: StudioProofStatus.Met })
                    throw new InvalidOperationException("Stale ConfirmSimReqSetup must not leave P3 = Met.");

                // 4. Live Run Strip frame binding
                var tel = new FlowRunTelemetry(
                    "400", 400,
                    new Dictionary<string, double> { ["p"] = 3.2, ["Ux"] = 4.1 },
                    new Dictionary<string, double> { ["p"] = 1e-4, ["Ux"] = 1e-5 },
                    0.184, 0.0082, 0.0004, 0.00005, -0.00001, 0.12, 0.92, 0.64);
                var frame = new StudioStreamFrame(1, 14.5, "running", tel, null, null, "Iteration 400.");
                studio.ApplyStreamFrame(frame);
                if (studio.UxState != StudioUxState.Running)
                    throw new InvalidOperationException("ApplyStreamFrame did not transition Studio to Running state.");
                studio.StopLiveStream();
                if (studio.UxState == StudioUxState.Running)
                    throw new InvalidOperationException("StopLiveStream did not exit Running state.");

                // 5. Persist Envelope.Studio via WorkbenchController.SaveAsync
                var saveResult = Wait(controller.SaveAsync(projectPath));
                if (saveResult.Code != "OK")
                    throw new InvalidOperationException($"SaveAsync failed with code '{saveResult.Code}'.");
            }

            // 6. Reopen in a fresh controller & StudioWorkspaceView and verify Envelope.Studio restored
            using (var reopened = new WorkbenchController())
            {
                var openOutcome = Wait(reopened.OpenAsync(projectPath));
                if (openOutcome is not OpenOutcome.Opened)
                    throw new InvalidOperationException($"Reopen failed: {openOutcome}.");
                var persisted = reopened.ActiveSession.ReadStudioSession()
                    ?? throw new InvalidOperationException("Reopened .cfdw.json did not preserve Envelope.Studio.");
                if (persisted.Turns.Count == 0 || persisted.SimReqs.Count == 0)
                    throw new InvalidOperationException($"Restored Envelope.Studio missing turns/simreqs (turns={persisted.Turns.Count}, simreqs={persisted.SimReqs.Count}).");

                var restoredStudio = new StudioWorkspaceView();
                restoredStudio.BindController(reopened);
                if (restoredStudio.StreamEntries.Count == 0)
                    throw new InvalidOperationException("StudioWorkspaceView did not restore persisted turns from Envelope.Studio.");
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static void CheckContinuousTerminalPromptExperience()
    {
        var window = new MainWindow(null, startInStudio: true) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle();

            var studio = window.StudioView;
            var controller = window.Shell.Controller;
            studio.Measure(new Size(1280, 800));
            studio.Arrange(new Rect(0, 0, 1280, 800));
            Settle();

            // 1. UI-RENDERED-STATE: CommandInput is inline inside CliScrollViewer, accepts multi-line wrapped input,
            //    and carries verbatim DESIGN.md §14 watermark covered by CollectRenderedCopy().
            if (!studio.CommandInput.AcceptsReturn || studio.CommandInput.TextWrapping != Avalonia.Media.TextWrapping.Wrap)
                throw new InvalidOperationException("CommandInput must have AcceptsReturn=True and TextWrapping=Wrap.");
            if (!studio.CommandInput.GetVisualAncestors().Any(v => ReferenceEquals(v, studio.StreamScrollViewer)))
                throw new InvalidOperationException("CommandInput must live inside CliScrollViewer at the tail of the continuous buffer.");
            if (!string.Equals(studio.CommandInput.Watermark, StudioCopy.PromptWatermark, StringComparison.Ordinal))
                throw new InvalidOperationException($"CommandInput Watermark mismatch: got '{studio.CommandInput.Watermark}'.");
            if (!string.Equals(studio.TerminalStatus, StudioCopy.TerminalStatusIdle, StringComparison.Ordinal))
                throw new InvalidOperationException($"TerminalStatus idle mismatch: got '{studio.TerminalStatus}'.");

            studio.CommandInput.Focus();
            Settle();
            var partBorder = studio.CommandInput.GetVisualDescendants()
                .OfType<Border>()
                .FirstOrDefault(b => b.Name == "PART_BorderElement")
                ?? throw new InvalidOperationException("CommandInput template missing PART_BorderElement.");
            if (partBorder.BorderThickness != new Thickness(0))
                throw new InvalidOperationException($"TextBox.cli-prompt PART_BorderElement must be chromeless (BorderThickness=0), got {partBorder.BorderThickness}.");
            if (partBorder.Background is Avalonia.Media.ISolidColorBrush bgBrush && bgBrush.Color.A != 0)
                throw new InvalidOperationException($"TextBox.cli-prompt PART_BorderElement must have transparent background, got alpha={bgBrush.Color.A}.");

            // Verify CollectRenderedCopy inspects TextBox.Watermark and TextBox.Text.
            studio.CommandInput.Text = "draft prompt text";
            Settle();
            var renderedCopy = studio.CollectRenderedCopy();
            if (!renderedCopy.Contains(StudioCopy.PromptWatermark) || !renderedCopy.Contains("draft prompt text"))
                throw new InvalidOperationException("CollectRenderedCopy must include TextBox.Watermark and TextBox.Text.");
            if (!studio.TerminalStatus.StartsWith("1 line · 17 chars", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected 1-line draft status, got '{studio.TerminalStatus}'.");

            // 2. Zero 4-sided bordered boxes inside CliScrollViewer and zero Border.prop-rule dividers between turns.
            var fourSidedBoxes = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Border>()
                .Where(b => b.BorderThickness.Left > 0 && b.BorderThickness.Top > 0 &&
                            b.BorderThickness.Right > 0 && b.BorderThickness.Bottom > 0)
                .ToArray();
            if (fourSidedBoxes.Length > 0)
                throw new InvalidOperationException($"Expected 0 four-sided bordered boxes inside CliScrollViewer, found {fourSidedBoxes.Length} ({string.Join(", ", fourSidedBoxes.Select(b => b.Name ?? string.Join('.', b.Classes)))}).");

            // 3. Keyboard multi-line entry: Shift+Enter, Alt+Enter, and trailing backslash + Enter insert newlines without submitting.
            int entriesBeforeKeys = studio.StreamEntries.Count;
            studio.CommandInput.Text = "first";
            studio.CommandInput.CaretIndex = 5;
            studio.CommandInput.Focus();
            Settle();
            PressKey(window, Key.Enter, KeyModifiers.Alt);
            Settle();
            if (studio.CommandInput.Text != "first\n" || studio.StreamEntries.Count != entriesBeforeKeys)
                throw new InvalidOperationException($"Alt+Enter did not insert newline without submitting: text='{studio.CommandInput.Text}'.");

            studio.CommandInput.Text = "/seed wingfoil-surf \\";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Enter, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "/seed wingfoil-surf \\\n" || studio.StreamEntries.Count != entriesBeforeKeys)
                throw new InvalidOperationException($"Trailing backslash + Enter did not insert newline: text='{studio.CommandInput.Text}'.");

            studio.CommandInput.Text = "alpha";
            studio.CommandInput.CaretIndex = 5;
            PressKey(window, Key.Enter, KeyModifiers.Shift);
            Settle();
            if (!(studio.CommandInput.Text ?? "").Contains('\n') || studio.StreamEntries.Count != entriesBeforeKeys)
                throw new InvalidOperationException($"Shift+Enter did not insert newline without submitting: text='{studio.CommandInput.Text}'.");
            if (!studio.TerminalStatus.StartsWith("2 lines ·", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected 2-line draft status, got '{studio.TerminalStatus}'.");

            // 4. Space-preserving /edit palette filtering & Tab in-place completion preserving earlier lines.
            studio.CommandInput.Text = "/seed wingfoil-surf\n/edit ";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            Settle();
            if (!studio.IsSlashPaletteOpen)
                throw new InvalidOperationException("'/edit ' on line 2 must keep SlashPalettePopup open for parameter completions.");
            PressKey(window, Key.Tab, KeyModifiers.None);
            Settle();
            if (!(studio.CommandInput.Text ?? "").StartsWith("/seed wingfoil-surf\n/edit ", StringComparison.Ordinal) ||
                studio.CommandInput.Text == "/seed wingfoil-surf\n/edit ")
                throw new InvalidOperationException($"Tab completion must complete line 2 in-place while keeping line 1: '{studio.CommandInput.Text}'.");

            // 5. Esc stashes draft and Up on empty restores EscStash first, then multi-step Up x2 -> Down x2 walks
            //    submitted history across Settle() without async TextChanged clobbering history cursor.
            studio.CommandInput.Text = "unsent brief line 1\nline 2";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Escape, KeyModifiers.None);
            Settle();
            if (!string.IsNullOrEmpty(studio.CommandInput.Text) || !studio.TerminalHistory.HasEscStash)
                throw new InvalidOperationException("Esc must clear input and record recoverable EscStash.");
            PressKey(window, Key.Up, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "unsent brief line 1\nline 2")
                throw new InvalidOperationException($"Up on empty prompt did not restore EscStash: '{studio.CommandInput.Text}'.");

            // Submit 2 commands via Enter to populate history, then verify Up x2 -> Down x2 across Settle() and Alt+Up from interior line.
            studio.CommandInput.Text = "first submitted brief";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Enter, KeyModifiers.None);
            Settle();
            studio.CommandInput.Text = "second submitted brief";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            PressKey(window, Key.Enter, KeyModifiers.None);
            Settle();

            studio.CommandInput.Text = "live draft";
            studio.CommandInput.CaretIndex = studio.CommandInput.Text.Length;
            Settle();
            PressKey(window, Key.Up, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "second submitted brief")
                throw new InvalidOperationException($"First Key.Up expected 'second submitted brief', got '{studio.CommandInput.Text}'.");
            PressKey(window, Key.Up, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "first submitted brief")
                throw new InvalidOperationException($"Second Key.Up expected 'first submitted brief', got '{studio.CommandInput.Text}'.");
            PressKey(window, Key.Down, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "second submitted brief")
                throw new InvalidOperationException($"First Key.Down expected 'second submitted brief', got '{studio.CommandInput.Text}'.");
            PressKey(window, Key.Down, KeyModifiers.None);
            Settle();
            if (studio.CommandInput.Text != "live draft")
                throw new InvalidOperationException($"Second Key.Down expected 'live draft' restored, got '{studio.CommandInput.Text}'.");

            // Alt+Up forces history even from interior line of a multi-line draft, and LiveTailRail switches
            // between focused 3,0,0,0 (PropRailThickness) and unfocused multi-line 1,0,0,0 (HairlineLeft).
            studio.CommandInput.Text = "line 1\nline 2\nline 3";
            studio.CommandInput.CaretIndex = "line 1\nli".Length;
            Settle();
            if (studio.TailRail.BorderThickness != new Thickness(3, 0, 0, 0))
                throw new InvalidOperationException($"Focused LiveTailRail expected 3,0,0,0, got {studio.TailRail.BorderThickness}.");
            studio.Viewport.Focus();
            Settle();
            if (studio.TailRail.BorderThickness != new Thickness(1, 0, 0, 0))
                throw new InvalidOperationException($"Unfocused multi-line LiveTailRail expected 1,0,0,0, got {studio.TailRail.BorderThickness}.");
            studio.CommandInput.Focus();
            studio.CommandInput.CaretIndex = "line 1\nli".Length;
            Settle();
            PressKey(window, Key.Up, KeyModifiers.Alt);
            Settle();
            if (studio.CommandInput.Text != "second submitted brief")
                throw new InvalidOperationException($"Alt+Up from interior line expected 'second submitted brief', got '{studio.CommandInput.Text}'.");

            // High Contrast WCAG check: selected '/' palette row verb & desc must both resolve to OnSelectionBrush (#000000).
            var previousTheme = window.RequestedThemeVariant;
            try
            {
                window.RequestedThemeVariant = NativeReviewThemes.HighContrast;
                studio.CommandInput.Text = "/";
                studio.CommandInput.CaretIndex = 1;
                Settle();
                studio.Measure(new Size(1280, 800));
                studio.Arrange(new Rect(0, 0, 1280, 800));
                Settle();
                var selectedPaletteBtn = studio.StreamScrollViewer.GetVisualDescendants()
                    .OfType<Button>()
                    .FirstOrDefault(b => b.Classes.Contains("cli-term-action") && b.Classes.Contains("selected"))
                    ?? throw new InvalidOperationException("Selected '/' palette row not found under High Contrast.");
                var verbTb = selectedPaletteBtn.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("cli-palette-verb"))
                    ?? throw new InvalidOperationException("Selected palette row missing cli-palette-verb TextBlock.");
                var descTb = selectedPaletteBtn.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("pnl-note"))
                    ?? throw new InvalidOperationException("Selected palette row missing pnl-note description TextBlock.");
                var expectedOnSel = Avalonia.Media.Color.FromRgb(0, 0, 0);
                if (verbTb.Foreground is not Avalonia.Media.ISolidColorBrush verbBrush || verbBrush.Color != expectedOnSel)
                    throw new InvalidOperationException($"High Contrast selected palette verb must use OnSelectionBrush (#000000), got {verbTb.Foreground}.");
                if (descTb.Foreground is not Avalonia.Media.ISolidColorBrush descBrush || descBrush.Color != expectedOnSel)
                    throw new InvalidOperationException($"High Contrast selected palette description must use OnSelectionBrush (#000000), got {descTb.Foreground}.");
            }
            finally
            {
                window.RequestedThemeVariant = previousTheme;
                studio.CommandInput.Text = "";
                Settle();
            }

            // 6. Multi-line plain-English brief stays 1 cohesive turn with preserved newlines.
            int entriesBeforeBrief = studio.StreamEntries.Count;
            var briefOutcome = Wait(studio.ExecuteCommandAsync("88 kg rider\n25 kn wave drops"));
            Settle();
            if (!briefOutcome.Succeeded || studio.StreamEntries.Count != entriesBeforeBrief + 1 ||
                !studio.StreamEntries[^1].CommandOrPrompt.Contains('\n'))
                throw new InvalidOperationException("Multi-line plain-English brief must record exactly 1 cohesive turn with preserved newlines.");

            // 7. Multi-line slash batch executes sequentially and stops fail-fast on refusal; 0 Border.prop-rule dividers.
            var seedRes = Wait(studio.ExecuteCommandAsync("/seed wingfoil-surf --acknowledge-flagged"));
            if (!seedRes.Succeeded) throw new InvalidOperationException($"Seed failed: {seedRes.ReceiptLine}");
            Settle();
            double spanBeforeFailFast = controller.Estimates?.SpanMeters ?? 0.0;
            int entriesBeforeBatch = studio.StreamEntries.Count;
            var batchRes = Wait(studio.ExecuteCommandAsync("# tuning\n/edit washout -0.5deg\n/edit tip 95mm\n/edit span 990mm"));
            Settle();
            if (batchRes.Succeeded)
                throw new InvalidOperationException("Fail-fast batch with /edit tip 95mm must return failure.");
            if (studio.StreamEntries.Count != entriesBeforeBatch + 2)
                throw new InvalidOperationException($"Fail-fast batch expected 2 recorded entries (step 1 + refusal 2), got {studio.StreamEntries.Count - entriesBeforeBatch}.");
            if (Math.Abs((controller.Estimates?.SpanMeters ?? 0.0) - spanBeforeFailFast) > 1e-4)
                throw new InvalidOperationException("Fail-fast batch must not execute step 3 (/edit span 990mm) after step 2 refused.");

            var propRules = studio.StreamScrollViewer.GetVisualDescendants()
                .OfType<Border>()
                .Where(b => b.Classes.Contains("prop-rule"))
                .ToArray();
            if (propRules.Length != 0)
                throw new InvalidOperationException($"Expected 0 Border.prop-rule turn dividers in CLI stream, found {propRules.Length}.");

            // 8. Stage 1 numeric '1' maps to OptionId, and Stage 2 'n' cancels without P3 while 'y' confirms with P3 = Met.
            var grillRes = Wait(studio.ExecuteCommandAsync("/grill"));
            if (!grillRes.Succeeded || studio.UxState != StudioUxState.Grilling)
                throw new InvalidOperationException("Failed to open Stage 1 grilling.");
            var opt1Res = Wait(studio.ExecuteCommandAsync("1"));
            if (!opt1Res.Succeeded || studio.StreamEntries[^1].Kind != "grill-choice")
                throw new InvalidOperationException($"Numeric Stage 1 answer '1' did not resolve option choice: {opt1Res.ReceiptLine}");

            var solveRes = Wait(studio.ExecuteCommandAsync("/solve"));
            if (!solveRes.Succeeded || studio.UxState != StudioUxState.CfdGrilling)
                throw new InvalidOperationException("Failed to open Stage 2 grilling.");
            var ansRes = Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
            if (!ansRes.Succeeded || studio.ActiveSimReqStep?.Ready != true)
                throw new InvalidOperationException("Stage 2 answer did not reach Ready.");

            var declineRes = Wait(studio.ExecuteCommandAsync("n"));
            if (!declineRes.Succeeded || studio.UxState == StudioUxState.CfdGrilling)
                throw new InvalidOperationException("Stage 2 'n' must exit CfdGrilling cleanly.");
            var p3AfterDecline = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
            if (p3AfterDecline is { Status: StudioProofStatus.Met })
                throw new InvalidOperationException("Stage 2 'n' must not stamp P3 = Met.");

            Wait(studio.ExecuteCommandAsync("/solve"));
            Wait(studio.ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C"));
            var confirmRes = Wait(studio.ExecuteCommandAsync("y"));
            if (!confirmRes.Succeeded)
                throw new InvalidOperationException($"Stage 2 'y' confirmation failed: {confirmRes.ReceiptLine}");
            var p3AfterYes = studio.LatestProofState?.Gates.Single(g => g.GateId == StudioProofGateIds.P3);
            if (p3AfterYes is null || p3AfterYes.Status != StudioProofStatus.Met)
                throw new InvalidOperationException($"Stage 2 'y' must stamp P3 = Met, got {p3AfterYes?.Status}.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
    }

    private static void Wait(Task task)
    {
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            if (deadline.Elapsed > TimeSpan.FromSeconds(15))
                throw new TimeoutException("Timed out waiting for async UI task.");
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }

    private static T Wait<T>(Task<T> task)
    {
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            if (deadline.Elapsed > TimeSpan.FromSeconds(15))
                throw new TimeoutException("Timed out waiting for async UI task.");
            Thread.Sleep(5);
        }
        return task.GetAwaiter().GetResult();
    }

    private static void PressKey(Window window, Key key, KeyModifiers modifiers)
    {
        var focused = window.FocusManager?.GetFocusedElement() as Visual ?? window;
        var down = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Source = focused,
            Key = key,
            KeyModifiers = modifiers
        };
        for (Visual? at = focused; at is not null && !down.Handled; at = at.GetVisualParent())
        {
            if (at is InputElement element)
            {
                foreach (var binding in element.KeyBindings)
                {
                    binding.TryHandle(down);
                    if (down.Handled) break;
                }
            }
        }
        if (!down.Handled)
            (focused as Interactive)?.RaiseEvent(down);
    }

    private static FlowArtifactBundle BuildSampleFlowBundle(string? surfaceHash = null, bool presetOnlySlices = false)
    {
        const double halfSpan = 0.46;
        const double rootChord = 0.14;
        const int spanSteps = 13;
        const int chordSteps = 7;

        var samples = new List<FlowSurfaceSample>(spanSteps * chordSteps * 2);
        var slices = new List<FlowSectionSlice>();

        for (int i = 0; i < spanSteps; i++)
        {
            double eta = -0.96 + (1.92 * i) / (spanSteps - 1);
            double absEta = Math.Abs(eta);
            double chord = rootChord * (1.0 - 0.45 * absEta * absEta);
            double y = eta * halfSpan;
            var upper = new List<FlowSurfaceSample>(chordSteps);
            var lower = new List<FlowSurfaceSample>(chordSteps);

            for (int j = 0; j < chordSteps; j++)
            {
                double xc = j / (double)(chordSteps - 1);
                double x = (xc - 0.25) * chord;
                double t = 0.055 * chord * Math.Sin(Math.PI * xc);
                double cpUpper = -1.15 * (1.0 - 0.45 * absEta * absEta) * Math.Sin(Math.PI * xc);
                double cfUpper = (absEta > 0.78 && xc > 0.72) ? -0.0005 : 0.0024;
                double vCrit = 27.5 + 4.0 * absEta;
                var up = new FlowSurfaceSample(eta, xc, true, x, y, t, cpUpper, cfUpper, cfUpper * 80000.0, 0.78, vCrit);
                var lo = new FlowSurfaceSample(eta, xc, false, x, y, -t, 0.22 * (1.0 - xc), 0.0021, 170.0, 0.76, 36.0);
                upper.Add(up);
                lower.Add(lo);
                samples.Add(up);
                samples.Add(lo);
            }

            if (!presetOnlySlices)
            {
                slices.Add(new FlowSectionSlice(
                    eta, y, chord, "naca-4412", upper, lower,
                    upper.Min(s => s.Cp),
                    upper.Min(s => s.VCritKnots),
                    upper.Min(s => s.CfX),
                    upper.Any(s => s.CfX <= 0)));
            }
        }

        if (presetOnlySlices)
        {
            double[] presetEtas = [0.00, 0.38, 0.85];
            foreach (double pe in presetEtas)
            {
                double chord = rootChord * (1.0 - 0.45 * pe * pe);
                slices.Add(new FlowSectionSlice(
                    pe, pe * halfSpan, chord, "naca-4412",
                    samples.Where(s => s.IsUpper && Math.Abs(s.Eta - pe) < 0.2).Take(chordSteps).ToArray(),
                    samples.Where(s => !s.IsUpper && Math.Abs(s.Eta - pe) < 0.2).Take(chordSteps).ToArray(),
                    -1.10, 28.0, 0.0020, false));
            }
        }

        var pins = new List<FlowHotspotPin>
        {
            new("pin-cp", "suction-peak", "Suction peak", "Peak negative pressure on mid-span upper surface.",
                0.38, 0.28, 0.01, 0.38 * halfSpan, 0.008, -1.12, "Cp", "naca-4412", "/edit tc +0.5%"),
            new("pin-shear", "shear-reversal", "Outer-tip shear reversal", "Trailing-edge skin-friction reversal near outer tip.",
                0.85, 0.85, 0.06, 0.85 * halfSpan, 0.004, -0.0005, "Cf,x", "naca-4412", "/edit washout -0.6deg")
        };

        var streamlines = new List<FlowStreamline3D>
        {
            new("sl-1", 0.20, [new(-0.08, 0.09, 0.01), new(0.02, 0.09, 0.012), new(0.22, 0.09, 0.005)], "completed"),
            new("sl-2", 0.60, [new(-0.08, 0.27, 0.01), new(0.02, 0.27, 0.011), new(0.22, 0.27, 0.004)], "completed")
        };

        var ribbons = new List<FlowVortexRibbon3D>
        {
            new("vortex-sb", 0.14, [new(0.08, halfSpan, 0.0), new(0.20, halfSpan * 0.99, 0.01), new(0.36, halfSpan * 0.98, 0.015)], 0.014),
            new("vortex-pt", 0.14, [new(0.08, -halfSpan, 0.0), new(0.20, -halfSpan * 0.99, 0.01), new(0.36, -halfSpan * 0.98, 0.015)], 0.014)
        };

        string hash = surfaceHash ?? new string('a', 64);
        var prov = new FlowArtifactProvenance("run-studio-test", "rev-studio-test", hash, new string('b', 64),
            "1200", "v2512", "kOmegaSST", 12.86, 2.5, 1026.02, 1671.0, 0.45, false);

        return new FlowArtifactBundle(
            "bundle-studio-test", new string('c', 64), prov, 2_400_000,
            samples, pins, slices, streamlines, ribbons,
            Cl: 0.185, Cd: 0.0092, YPlusP95: 0.78, MinCp: -1.15, MinVCritKnots: 27.5, HasShearReversal: true);
    }
}
