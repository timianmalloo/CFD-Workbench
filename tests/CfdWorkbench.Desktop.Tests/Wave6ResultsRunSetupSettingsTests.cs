using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Notebook;
using CfdWorkbench.Desktop.Results;
using CfdWorkbench.Desktop.Setup;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Sweeps;
using CfdWorkbench.Persistence;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 6 Track T3 end-to-end Desktop verification suite (<c>--wave6-ux</c>):
/// 1. Area 6 <see cref="ResultsWorkspaceView"/>: primary 3D OpenFOAM &amp; Local dual-axis Velocity (kn) vs Total Lift &amp; Drag (kg/lb)
///    <see cref="PerformanceCurveChart"/>, tier isolation toggle, interactive AoA (α) pill switcher, empty-state guidance, and units toggle.
/// 2. <see cref="AssistantSettingsDialog"/>: "Units &amp; Display" card live update + <see cref="PreferenceStore"/> persistence,
///    graceful null-DataContext handling, and "Session &amp; Audit Log" scrubbed viewer/filter/refresh/copy card.
/// 3. <see cref="SetupWorkspaceView"/>, <see cref="RunWorkspaceView"/>, and <see cref="NotebookWorkspaceView"/>:
///    universal kn speeds, kg/lb forces + ScientificLegacy N/(m/s) mode, quick Metric/Imperial header toggles,
///    Notebook <see cref="InfeasibleGrillCard"/> walkthrough, and durable <see cref="WorkbenchController.RecordAudit"/> hooks.
/// </summary>
public static class Wave6ResultsRunSetupSettingsTests
{
    private static readonly string[] Lab01Banned =
    [
        "cavitation-free", "ventilation-safe", "validated", "optimized", "best", "recommended", "certified"
    ];

    public static void Run()
    {
        DesktopChecks.Check("Wave6_Results_3dOpenFoamAndLocalLiftDragChart_AlphaSwitcher_AndUnitsToggle", CheckResultsLiftDragChartAndUnits);
        DesktopChecks.Check("Wave6_Settings_UnitsDisplayPersistence_And_SessionAuditLogViewer", CheckSettingsUnitsAndAuditViewer);
        DesktopChecks.Check("Wave6_SetupRunNotebook_UnitsToggles_NotebookInfeasibleGrill_AndAuditHooks", CheckSetupRunNotebookUnitsGrillAndAudit);
    }

    private static void CheckResultsLiftDragChartAndUnits()
    {
        string auditDir = TestTemp.NewDirectory("wave6-t3-results-audit-");
        string? priorAuditOverride = WorkbenchAuditLogStore.TestDefaultPathOverride;
        WorkbenchAuditLogStore.TestDefaultPathOverride = Path.Combine(auditDir, "workbench-audit.jsonl");

        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            Settle(window);
            Pump(controller.OpenExampleAsync());
            Settle(window);

            // Initially no 3D CFD runs exist: Results chart falls back to Local tier with clean empty-state guidance.
            controller.EnterResults();
            Settle(window);
            var resultsView = host.ModelView.ResultsView;
            var chart = Need<PerformanceCurveChart>(resultsView, "ResultsLiftDragChart");
            var cfdBtn = Need<Button>(resultsView, "ResultsChartSourceCfdButton");
            var localBtn = Need<Button>(resultsView, "ResultsChartSourceLocalButton");
            var unitsBtn = Need<Button>(resultsView, "ResultsUnitsToggleButton");
            var guidance = Need<TextBlock>(resultsView, "ResultsChartGuidanceText");
            var tierBadge = Need<TextBlock>(resultsView, "ResultsChartTierBadgeText");

            RequireAccessibilityAndTooltip(cfdBtn, "ResultsChartSourceCfdButton");
            RequireAccessibilityAndTooltip(localBtn, "ResultsChartSourceLocalButton");
            RequireAccessibilityAndTooltip(unitsBtn, "ResultsUnitsToggleButton");
            Require(resultsView.ActiveChartTier == ResultsPerformanceChartBuilder.TierLocal,
                $"Expected local tier when no 3D CFD runs exist, got '{resultsView.ActiveChartTier}'");
            Require(guidance.IsVisible && !string.IsNullOrWhiteSpace(guidance.Text),
                "Empty local tier must display clean empty-state guidance");
            Require((unitsBtn.Content as string) == "Metric (kg, kn)",
                $"Expected default 'Metric (kg, kn)' toggle label, got '{unitsBtn.Content}'");

            // Record 3D OpenFOAM wing runs across two AoAs (2 deg, 4 deg) and three speeds (12, 16, 20 kn), plus one local VLM run.
            var snap = controller.ActiveSession.Snapshot();
            string mh = new string('b', 64);
            double[] speedsKn = [12.0, 16.0, 20.0];
            foreach (double alpha in new[] { 2.0, 4.0 })
            {
                foreach (double kn in speedsKn)
                {
                    double cl = 0.25 + 0.08 * alpha;
                    double cd = 0.014 + 0.002 * alpha;
                    var run = Build3dWingCfdRun(snap, mh, alpha, kn * DisciplinePresets.KnotsToMps, cl, cd);
                    controller.RecordCfdRun(run);
                }
            }

            // Re-enter / refresh Results: 3D OpenFOAM must automatically become the default tier!
            resultsView.RefreshFromController();
            Settle(window);

            Require(resultsView.ActiveChartTier == ResultsPerformanceChartBuilder.TierCfd3d,
                $"Expected 3D OpenFOAM default tier once 3D wing runs exist, got '{resultsView.ActiveChartTier}'");
            Require(cfdBtn.Classes.Contains("primary") && !localBtn.Classes.Contains("primary"),
                "3D OpenFOAM button must be marked active when viewing CFD tier");
            Require((tierBadge.Text ?? "").Contains("3D", StringComparison.OrdinalIgnoreCase) ||
                    (tierBadge.Text ?? "").Contains("OpenFOAM", StringComparison.OrdinalIgnoreCase),
                $"Expected 3D OpenFOAM tier badge, got '{tierBadge.Text}'");
            Require(!guidance.IsVisible, "Chart guidance must hide when 3D CFD curve points are plotted");

            var data = resultsView.ActiveLiftDragChart ?? throw new InvalidOperationException("ActiveLiftDragChart was null");
            Require(data.Series.Count == 2, $"Expected 2 dual-axis series (Lift + Drag), got {data.Series.Count}");
            Require(data.YAxisLabel == "Lift (kg)" && data.SecondaryYAxisLabel == "Drag (kg)" && data.XAxisLabel == "Velocity (kn)",
                $"Expected Metric RiderDefault axes Lift (kg)/Drag (kg)/Velocity (kn), got '{data.YAxisLabel}' / '{data.SecondaryYAxisLabel}' / '{data.XAxisLabel}'");
            Require(chart.ChartData is not null && chart.RenderedSegmentCount >= 2,
                $"PerformanceCurveChart must render dual-axis segments (count={chart.RenderedSegmentCount})");

            // Verify AoA pill switcher populates α 2° and α 4° pills with tooltips/names and switches selectedAlphaDeg live.
            var alphaBar = Need<WrapPanel>(resultsView, "ResultsAlphaSwitcherBar");
            var alphaButtons = alphaBar.Children.OfType<Button>().ToArray();
            Require(alphaButtons.Length == 2, $"Expected 2 AoA pills (2 deg, 4 deg), got {alphaButtons.Length}");
            foreach (var pill in alphaButtons)
                RequireAccessibilityAndTooltip(pill, pill.Name ?? "ResultsAlphaPill");

            var alpha4Btn = alphaButtons.Single(b => (b.Content as string) == "α 4°");
            Press(alpha4Btn, controller, window);
            Require(resultsView.SelectedChartAlphaDeg is { } selA && Math.Abs(selA - 4.0) < 1e-6,
                $"Clicking α 4° pill must select 4 deg, got {resultsView.SelectedChartAlphaDeg}");
            Require(resultsView.ActiveLiftDragChart?.SelectedAlphaDeg is { } chartA && Math.Abs(chartA - 4.0) < 1e-6,
                "ActiveLiftDragChart must update to SelectedAlphaDeg == 4.0");

            // Verify units header toggle switches live to Imperial (lb, kn) and updates Lift/Drag Y-axes.
            Press(unitsBtn, controller, window);
            Require(controller.AnalysisUnits == Units.Imperial, "ResultsUnitsToggleButton must switch controller to Imperial");
            Require((unitsBtn.Content as string) == "Imperial (lb, kn)",
                $"Expected 'Imperial (lb, kn)' after toggle, got '{unitsBtn.Content}'");
            Require(resultsView.ActiveLiftDragChart?.YAxisLabel == "Lift (lb)" &&
                    resultsView.ActiveLiftDragChart?.SecondaryYAxisLabel == "Drag (lb)" &&
                    resultsView.ActiveLiftDragChart?.XAxisLabel == "Velocity (kn)",
                $"Expected Imperial axes Lift (lb)/Drag (lb)/Velocity (kn), got '{resultsView.ActiveLiftDragChart?.YAxisLabel}' / '{resultsView.ActiveLiftDragChart?.SecondaryYAxisLabel}'");

            // Switch to Local solve tier explicitly -> strictly isolates Local tier (zero cross-tier averaging) and shows honest empty guidance since no local run yet.
            Press(localBtn, controller, window);
            Require(resultsView.ActiveChartTier == ResultsPerformanceChartBuilder.TierLocal,
                "Clicking Local solve must switch tier to local");
            Require((tierBadge.Text ?? "").Contains("Local", StringComparison.OrdinalIgnoreCase),
                $"Expected Local solve badge, got '{tierBadge.Text}'");
            Require(guidance.IsVisible, "Local tier with 0 local runs must display empty-state guidance rather than mixing 3D CFD runs");

            // CN r3e, Ruling 427: a local point above the checked range has a lift and no drag, and the note under the chart says why.
            var local = new AnalysisService(controller.ActiveSession, new ProductWingMethod(global::CfdWorkbench.Analysis.Settings.Default with { NSpanPerHalf = 8, NChord = 2 }));
            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
            foreach (double kn in new[] { 12.0, 26.0 })
                local.EvaluateAsync(OperatingPoints.Custom(kn * DisciplinePresets.KnotsToMps, 2, 0.5), water, Tier.VlmStrip, new Scope.Wing(), CancellationToken.None).GetAwaiter().GetResult();
            resultsView.RefreshFromController();
            Settle(window);
            var localChart = resultsView.ActiveLiftDragChart!;
            Require(localChart.Series[0].PrimarySegments.Sum(s => s.Points.Count) == 2 && localChart.Series[1].PrimarySegments.Sum(s => s.Points.Count) == 1,
                "The local chart must draw two lifts and one drag, none from the induced part");
            Require(guidance.IsVisible && guidance.Text == "Drag at 26 kn: Not assessed: a part of the wing has no section drag, because Re is outside the polar's range",
                $"The note under the chart must name the point without a drag, got '{guidance.Text}'");

            // Audit log recorded tier + alpha + units changes.
            var auditEntries = controller.AuditLog.Query();
            Require(auditEntries.Any(e => e.Area == "results" && e.Action == "chart.alpha_selected"),
                "Selecting AoA pill must record results/chart.alpha_selected audit entry");
            Require(auditEntries.Any(e => e.Area == "results" && e.Action == "chart.tier_selected"),
                "Switching chart tier must record results/chart.tier_selected audit entry");
            AssertLab01Clean(resultsView, "results-wave6");
        }
        finally
        {
            window.Close();
            WorkbenchAuditLogStore.TestDefaultPathOverride = priorAuditOverride;
            TryDeleteDir(auditDir);
        }
    }

    private static void CheckSettingsUnitsAndAuditViewer()
    {
        string tempRoot = TestTemp.NewDirectory("wave6-t3-settings-");
        string auditPath = Path.Combine(tempRoot, "workbench-audit.jsonl");
        string? priorAuditOverride = WorkbenchAuditLogStore.TestDefaultPathOverride;
        WorkbenchAuditLogStore.TestDefaultPathOverride = auditPath;

        try
        {
            // 1. Standalone dialog with null DataContext opens safely and handles unit toggles + scrubbed audit view.
            using var standaloneHub = new AssistantRuntimeHub();
            var standalone = new AssistantSettingsDialog(standaloneHub);
            standalone.Show();
            try
            {
                Settle(standalone);
                Require(Need<Border>(standalone, "SettingsUnitsSection").IsVisible, "SettingsUnitsSection must be visible");
                Require(Need<Border>(standalone, "SettingsAuditSection").IsVisible, "SettingsAuditSection must be visible");
                using var standaloneController = new WorkbenchController();
                Press(Need<Button>(standalone, "SettingsUnitSystemImperialButton"), standaloneController, standalone);
                Require(standalone.ActiveUnitPreferences.System == Units.Imperial,
                    "Standalone Settings dialog must update local unit state safely when DataContext is null");
            }
            finally
            {
                standalone.Close();
            }

            // 2. Bound dialog with WorkbenchController DataContext + PreferenceStore persistence + Audit Log filtering & scrubbing.
            using var controller = new WorkbenchController();
            var prefStore = new PreferenceStore(Path.Combine(tempRoot, "prefs"), () => new ProjectStore());
            Pump(controller.OpenExampleAsync());

            // Record both an OK audit entry and a failed/veto entry containing a fake secret & Windows user path to prove scrubbing.
            string syntheticHome = string.Concat("C:", "\\", "Users", "\\", "sample");
            controller.RecordAudit("setup", "setup.seed", "ok", "Seeded test foil cleanly.", persistInProjectSession: false);
            controller.RecordAudit("run", "cfd.mesh_gate", "vetoed",
                $"Mesh gate rejected {syntheticHome}\\secret.foil with token sk-abcdefghij1234567890",
                errorCode: "CFD-MESH-GATE",
                persistInProjectSession: true);

            var dialog = new AssistantSettingsDialog(controller.Assistant)
            {
                DataContext = controller,
                PreferenceStoreOverride = prefStore
            };
            dialog.Show();
            try
            {
                Settle(dialog);

                var metricBtn = Need<Button>(dialog, "SettingsUnitSystemMetricButton");
                var imperialBtn = Need<Button>(dialog, "SettingsUnitSystemImperialButton");
                var weightBtn = Need<Button>(dialog, "SettingsForceWeightButton");
                var sciBtn = Need<Button>(dialog, "SettingsForceScientificButton");
                var knotsBtn = Need<Button>(dialog, "SettingsSpeedKnotsButton");
                var sysSpeedBtn = Need<Button>(dialog, "SettingsSpeedSystemButton");
                var filterPicker = Need<ComboBox>(dialog, "SettingsAuditFilterPicker");
                var refreshBtn = Need<Button>(dialog, "SettingsAuditRefreshButton");
                var copyBtn = Need<Button>(dialog, "SettingsAuditCopyButton");
                var previewBox = Need<TextBox>(dialog, "SettingsAuditLogPreviewText");
                var pathText = Need<TextBlock>(dialog, "SettingsAuditPathText");
                var summaryText = Need<TextBlock>(dialog, "SettingsAuditSessionSummaryText");

                foreach (Control ctrl in new Control[] { metricBtn, imperialBtn, weightBtn, sciBtn, knotsBtn, sysSpeedBtn, filterPicker, refreshBtn, copyBtn, previewBox })
                    RequireAccessibilityAndTooltip(ctrl, ctrl.Name ?? ctrl.GetType().Name);

                // Toggle to Imperial + Scientific + SystemDefault speed -> live controller update + persisted display.json!
                Press(imperialBtn, controller, dialog);
                Require(controller.UnitPreferences == new UnitPreferences(Units.Imperial, ForceUnitMode.WeightEquivalent, SpeedUnitMode.Knots),
                    $"Expected Imperial RiderDefault, got {controller.UnitPreferences}");

                Press(metricBtn, controller, dialog);
                Press(sciBtn, controller, dialog);
                Press(sysSpeedBtn, controller, dialog);
                Require(controller.UnitPreferences == UnitPreferences.ScientificLegacy(Units.Metric),
                    $"Expected Metric ScientificLegacy, got {controller.UnitPreferences}");

                var loaded = prefStore.LoadUnitPreferencesAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(loaded.Units == DisplayPreferences.Metric &&
                        loaded.ForceUnit == DisplayPreferences.ForceNewtons &&
                        loaded.SpeedUnit == DisplayPreferences.SpeedMetersPerSecond,
                    $"PreferenceStore must persist metric/newtons/mps, got {loaded.Units}/{loaded.ForceUnit}/{loaded.SpeedUnit}");

                // Switch back to RiderDefault Metric (kg, kn) and verify persistence.
                Press(weightBtn, controller, dialog);
                Press(knotsBtn, controller, dialog);
                var loadedRider = prefStore.LoadUnitPreferencesAsync(CancellationToken.None).GetAwaiter().GetResult();
                Require(loadedRider.ForceUnit == DisplayPreferences.ForceMass && loadedRider.SpeedUnit == DisplayPreferences.SpeedKnots,
                    $"PreferenceStore must persist mass/knots, got {loadedRider.ForceUnit}/{loadedRider.SpeedUnit}");

                // Verify Session & Audit Log viewer, scrubbing, outcome filtering, refresh, and copy!
                Press(refreshBtn, controller, dialog);
                string allPreview = previewBox.Text ?? "";
                Require(!string.IsNullOrWhiteSpace(pathText.Text) && !pathText.Text.Contains(@"\Users\", StringComparison.OrdinalIgnoreCase),
                    $"Audit log path must scrub user home path, got '{pathText.Text}'");
                Require(!string.IsNullOrWhiteSpace(summaryText.Text), "Session summary must be populated");
                Require(allPreview.Contains("setup/setup.seed", StringComparison.Ordinal) &&
                        allPreview.Contains("run/cfd.mesh_gate", StringComparison.Ordinal),
                    $"All-entries preview must show both ok and vetoed entries, got:\n{allPreview}");
                Require(!allPreview.Contains("sk-abcdefghij1234567890", StringComparison.Ordinal) &&
                        !allPreview.Contains(syntheticHome, StringComparison.OrdinalIgnoreCase) &&
                        allPreview.Contains("[REDACTED_SECRET]", StringComparison.Ordinal) &&
                        allPreview.Contains("[REDACTED_HOME]", StringComparison.Ordinal),
                    $"Audit preview must scrub secrets and Windows user paths, got:\n{allPreview}");

                // Filter to "Failures & Vetoes" -> hides OK setup.seed, keeps vetoed cfd.mesh_gate.
                filterPicker.SelectedIndex = 1;
                Settle(dialog);
                string failPreview = previewBox.Text ?? "";
                Require(!failPreview.Contains("setup/setup.seed", StringComparison.Ordinal) &&
                        failPreview.Contains("run/cfd.mesh_gate", StringComparison.Ordinal),
                    $"Failures & Vetoes filter must keep vetoed entry and hide ok entry, got:\n{failPreview}");

                // Copy audit report stores scrubbed report and displays feedback.
                Press(copyBtn, controller, dialog);
                Require(dialog.LastCopiedAuditReport == failPreview && failPreview.Length > 20,
                    "Copy audit report must capture the currently displayed scrubbed report");
            }
            finally
            {
                dialog.Close();
            }
        }
        finally
        {
            WorkbenchAuditLogStore.TestDefaultPathOverride = priorAuditOverride;
            TryDeleteDir(tempRoot);
        }
    }

    private static void CheckSetupRunNotebookUnitsGrillAndAudit()
    {
        string auditDir = TestTemp.NewDirectory("wave6-t3-srn-audit-");
        string? priorAuditOverride = WorkbenchAuditLogStore.TestDefaultPathOverride;
        WorkbenchAuditLogStore.TestDefaultPathOverride = Path.Combine(auditDir, "workbench-audit.jsonl");

        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            Settle(window);

            // ---- 1. Setup: kg/lb front-wing load, universal kn speeds, header toggle, audit hook ----
            controller.EnterSetup();
            Settle(window);
            var setupView = host.ModelView.SetupView;
            var setupUnitsBtn = Need<Button>(setupView, "SetupUnitsToggleButton");
            RequireAccessibilityAndTooltip(setupUnitsBtn, "SetupUnitsToggleButton");
            Require((setupUnitsBtn.Content as string) == "Metric (kg, kn)",
                $"SetupUnitsToggleButton expected 'Metric (kg, kn)', got '{setupUnitsBtn.Content}'");

            controller.Setup.SelectPurpose("wingfoil-race");
            controller.Setup.SetFlaggedAcknowledged(true);
            Press(Need<Button>(setupView, "SeedButton"), controller, window);

            Require(controller.AuditLog.Query().Any(e => e.Area == "setup" && e.Action == "setup.seed"),
                "Seeding from SetupWorkspaceView must record setup/setup.seed audit entry");

            controller.Setup.SetSubTab("goal");
            Settle(window);
            var goalSummary = Need<TextBlock>(setupView, "GoalSummaryText");
            Require((goalSummary.Text ?? "").Contains(" kg · Wing loading", StringComparison.Ordinal),
                $"Setup GoalSummaryText must display kg under Metric RiderDefault, got '{goalSummary.Text}'");

            Press(setupUnitsBtn, controller, window);
            Require((setupUnitsBtn.Content as string) == "Imperial (lb, kn)",
                $"SetupUnitsToggleButton after click expected 'Imperial (lb, kn)', got '{setupUnitsBtn.Content}'");
            Require((goalSummary.Text ?? "").Contains(" lb · Wing loading", StringComparison.Ordinal),
                $"Setup GoalSummaryText must display lb under Imperial RiderDefault, got '{goalSummary.Text}'");

            // Flip back to Metric RiderDefault
            Press(setupUnitsBtn, controller, window);

            // ---- 2. Run: universal kn queue, kg/lb dimensional forces, header toggle, refusal audit hook ----
            var snap = controller.ActiveSession.Snapshot();
            var wingRun = Build3dWingCfdRun(snap, new string('c', 64), 3.0, 15.0 * DisciplinePresets.KnotsToMps, 0.48, 0.019);
            controller.RecordCfdRun(wingRun);
            controller.EnterRun();
            Settle(window);

            var runView = host.ModelView.RunView;
            var runUnitsBtn = Need<Button>(runView, "RunUnitsToggleButton");
            var runDimForces = Need<TextBlock>(runView, "ForcesDimensionalText");
            RequireAccessibilityAndTooltip(runUnitsBtn, "RunUnitsToggleButton");
            Require((runUnitsBtn.Content as string) == "Metric (kg, kn)",
                $"RunUnitsToggleButton expected 'Metric (kg, kn)', got '{runUnitsBtn.Content}'");
            Require(runDimForces.IsVisible && (runDimForces.Text ?? "").Contains(" kg", StringComparison.Ordinal) &&
                    (runDimForces.Text ?? "").Contains(" kn", StringComparison.Ordinal),
                $"Run ForcesDimensionalText must display kg and kn under Metric RiderDefault, got '{runDimForces.Text}'");

            Press(runUnitsBtn, controller, window);
            Require((runUnitsBtn.Content as string) == "Imperial (lb, kn)" &&
                    (runDimForces.Text ?? "").Contains(" lb", StringComparison.Ordinal),
                $"RunUnitsToggleButton must switch dimensional forces to lb, got '{runDimForces.Text}'");

            controller.UnitPreferences = UnitPreferences.ScientificLegacy(Units.Metric);
            Settle(window);
            Require((runDimForces.Text ?? "").Contains(" N", StringComparison.Ordinal) &&
                    (runDimForces.Text ?? "").Contains(" m/s", StringComparison.Ordinal),
                $"Run ForcesDimensionalText must display N and m/s under ScientificLegacy Metric, got '{runDimForces.Text}'");
            controller.UnitPreferences = UnitPreferences.RiderDefault(Units.Metric);
            Settle(window);

            runView.SubstrateFactory = new RefusingStubFactory();
            Press(Need<Button>(runView, "RunButton"), controller, window);
            Require(controller.AuditLog.Query().Any(e => e.Area == "run" && e.Outcome == "refused"),
                "Refused Run start must record run audit entry with outcome refused");

            // ---- 3. Notebook: kg/lb & kn readouts/polars, header toggle, InfeasibleGrillCard & audit hooks ----
            var notebookView = new NotebookWorkspaceView();
            var nbWindow = new Window { Content = notebookView, Width = 1280, Height = 820 };
            nbWindow.Show();
            try
            {
                notebookView.Bind(controller);
                var infeasibleSession = BuildTightTakeoffNotebookSession();
                notebookView.BindSession(infeasibleSession);
                Settle(nbWindow);

                var nbUnitsBtn = Need<Button>(notebookView, "NotebookUnitsToggleButton");
                var openGrillBtn = Need<Button>(notebookView, "NotebookOpenGrillButton");
                var grillCard = Need<InfeasibleGrillCard>(notebookView, "NotebookInfeasibleGrillCard");
                var takeoffText = Need<TextBlock>(notebookView, "MetricTakeoffText");

                RequireAccessibilityAndTooltip(nbUnitsBtn, "NotebookUnitsToggleButton");
                RequireAccessibilityAndTooltip(openGrillBtn, "NotebookOpenGrillButton");

                Require((nbUnitsBtn.Content as string) == "Metric (kg, kn)",
                    $"NotebookUnitsToggleButton expected 'Metric (kg, kn)', got '{nbUnitsBtn.Content}'");
                Require((takeoffText.Text ?? "").EndsWith(" kn", StringComparison.Ordinal),
                    $"Notebook MetricTakeoffText must default to universal kn, got '{takeoffText.Text}'");

                // Verify Polars table twin renders Lift(kg) & Drag(kg) & Speed(kn), then toggles to lb on Imperial!
                notebookView.SelectTab(NotebookWorkspaceView.TabPolars);
                Need<Avalonia.Controls.Primitives.ToggleButton>(notebookView, "TableTwinToggleButton").IsChecked = true;
                Settle(nbWindow);
                string polarsMetric = Need<TextBlock>(notebookView, "PolarsTableTwinText").Text ?? "";
                Require(polarsMetric.Contains("Speed(kn", StringComparison.Ordinal) &&
                        polarsMetric.Contains("Lift(kg", StringComparison.Ordinal) &&
                        polarsMetric.Contains("Drag(kg", StringComparison.Ordinal),
                    $"Notebook Polars table twin must show Speed(kn), Lift(kg), Drag(kg), got:\n{polarsMetric}");

                Press(nbUnitsBtn, controller, nbWindow);
                string polarsImperial = Need<TextBlock>(notebookView, "PolarsTableTwinText").Text ?? "";
                Require((nbUnitsBtn.Content as string) == "Imperial (lb, kn)" &&
                        polarsImperial.Contains("Lift(lb", StringComparison.Ordinal) &&
                        polarsImperial.Contains("Drag(lb", StringComparison.Ordinal),
                    $"Notebook Imperial toggle must update Polars table twin to lb, got:\n{polarsImperial}");

                // Infeasible/tight takeoff candidate must reveal "Review parameter tradeoffs…" and open InfeasibleGrillCard!
                Require(Need<Border>(notebookView, "NotebookTradeoffTriggerBar").IsVisible && openGrillBtn.IsVisible,
                    "Notebook must reveal NotebookOpenGrillButton when takeoff/candidate goal check is tight or infeasible");
                Require(!grillCard.IsVisible, "NotebookInfeasibleGrillCard starts hidden until opened");

                Press(openGrillBtn, controller, nbWindow);
                Require(grillCard.IsVisible && grillCard.Plan is { Questions.Count: > 0 },
                    "Clicking NotebookOpenGrillButton must open NotebookInfeasibleGrillCard with physics tradeoff questions");
                Require(controller.AuditLog.Query().Any(e => e.Area == "notebook" && e.Action == "notebook.grill_opened"),
                    "Opening Notebook InfeasibleGrillCard must record notebook/notebook.grill_opened audit entry");

                Press(grillCard.ApplyRerunButton, controller, nbWindow);
                Require(controller.AuditLog.Query().Any(e => e.Area == "notebook" && e.Action == "notebook.grill_applied"),
                    "Applying Notebook InfeasibleGrillCard choices must record notebook/notebook.grill_applied audit entry");
                Require((Need<TextBox>(notebookView, "PromptInputBox").Text ?? "").Contains("Apply parameter walkthrough choices:", StringComparison.Ordinal),
                    "Applying Notebook InfeasibleGrillCard choices must populate PromptInputBox with compiled summary");

                AssertLab01Clean(notebookView, "notebook-wave6");
            }
            finally
            {
                nbWindow.Close();
            }
        }
        finally
        {
            window.Close();
            WorkbenchAuditLogStore.TestDefaultPathOverride = priorAuditOverride;
            TryDeleteDir(auditDir);
        }
    }

    private static CfdRunRecord Build3dWingCfdRun(
        SessionView snap,
        string meshHash,
        double alphaDeg,
        double speedMs,
        double cl,
        double cd)
    {
        string runId = Guid.NewGuid().ToString("D");
        var now = DateTimeOffset.UtcNow;
        var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
        var op = OperatingPoints.Custom(speedMs, alphaDeg, 0.50);
        var reference = new RunReference(0.085, 0.90, 0.10, "root-le", "x-aft,y-stbd,z-up");
        var inputs = new RunInputs(snap.AcceptedId, snap.SurfaceHash, [new string('c', 64)], "cfdw-cv/2", "rule-a/1");
        var pin = new CfdBackendPin("openfoam-esi", "v2512", "wsl2", "_bd2b6720-20260127", new string('e', 64), true);

        var meshGate = new MeshGateResult(
            Passed: true,
            Branch: "wall-resolved",
            MaxNonOrthogonalityDeg: 40.0,
            MaxInternalSkewness: 1.6,
            MaxBoundarySkewness: 3.1,
            MinCellVolume: 1.5e-11,
            MinCellDeterminantLayer: 0.05,
            MinCellDeterminantCore: 0.72,
            LayerCoverage20PlusFraction: 0.99,
            LayerCoverage10PlusFraction: 1.0,
            RegionCoverage: [new RegionLayerCoverage("leading-edge", 20, 0.99, 1.0)],
            YPlusP95: 0.65,
            YPlusMax: 1.25,
            IsScreenOnly: false,
            Failures: [],
            YPlusP95Basis: YPlusP95Bases.AreaWeighted);

        var residuals = new ResidualSummary(
            MaxInitialResidualRatio: 3.5e-4,
            ClWindowMean: cl,
            CdWindowMean: cd,
            CmWindowMean: -0.04,
            ClHalfBandUi: 1.5e-4,
            CdHalfBandUi: 4.0e-5,
            ClHalfBandCap: 1.0e-3,
            CdHalfBandCap: 2.0e-4,
            AveragingWindowIterations: 200,
            TurbulenceBoundingCountInWindow: 0,
            RanToIterationLimit: false,
            CriterionMet: true,
            ClDriftToCome: 2.0e-4,
            CdDriftToCome: 3.0e-5);

        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(runId, now)];
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Readiness, now.AddSeconds(1));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Meshing, now.AddSeconds(2));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.MeshGate, now.AddSeconds(3));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Solving, now.AddSeconds(4));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Harvesting, now.AddSeconds(5));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Completed, now.AddSeconds(6));

        string caseModelHash = new string('d', 64);
        string runKey = CfdRunRecords.ComputeRunKey(inputs, water, op, pin, caseModelHash);
        return CfdRunRecords.Seal(new CfdRunRecord(
            runId, null, null, 0, runKey, "", caseModelHash, meshHash, pin, inputs, water, op, reference,
            meshGate, residuals, new CfdRunResources(1_500_000, 4, 120_000, 420.0, 2_000_000_000), null, events));
    }

    private static NotebookSessionRecord BuildTightTakeoffNotebookSession()
    {
        const string dsl = """
            foilreq "1.0" {
              brief {
                discipline: wingfoil-surf;
                skill: advanced;
              }
              rider {
                mass: 95.0 kg @stated;
              }
              water {
                kind: salt @defaulted("ocean");
                temp: 15.0 C @defaulted("ITTC 15 C");
                depth_ref: 0.45 m @defaulted("submergence");
              }
              envelope {
                max_span: <= 850.0 mm hard @stated;
                target_ar: ~ 10.50 soft(0.85) @stated;
              }
              objectives {
                takeoff_speed: <= 9.5 kn high @stated;
                drop_speed: >= 24.0 kn high @stated;
              }
              open_questions {
              }
            }
            """;
        var doc = FoilReqParser.Parse(dsl).Document!;
        var reqVer = NotebookRecords.CreateRequirementVersion(doc, "v1.0", null);
        var draftDelta = new CandidateIntentDelta(
            DeltaHash: "",
            SpanMeters: 0.84,
            AreaSquareMeters: 0.068,
            Taper: 0.25,
            RootThicknessRatio: 0.105,
            AnhedralDeg: -5.0,
            WashoutDeg: -1.5,
            SweepQuarterChordDeg: 4.0,
            RootProfileId: "naca-4412",
            TipProfileId: "naca-4412",
            Provenance: []);
        var delta = draftDelta with { DeltaHash = CandidateIntentDelta.ComputeDeltaHash(draftDelta) };
        byte[] foilBytes = NotebookRecords.MaterializeCandidateDsl(delta, "Tight Takeoff v1");
        var parsedFoil = FoilSource.Parse(foilBytes);
        string hash = parsedFoil.SurfaceHash!;

        CandidateOperatingPointSummary[] ops =
        [
            new("takeoff", 9.5, 6.2, 1.18, 0.055, 16.2, 15.5, 16.8, 3.6e5, -1.65, 6.2, 3.76, 26.0, 0.0, 4.1, 2.2, false, "ProductWingMethod/1+PanelMethod200p", null, 300),
            new("glide", 15.0, 2.6, 0.46, 0.018, 24.1, 23.0, 24.9, 5.8e5, -1.12, 3.4, 3.04, 26.0, 0.0, 4.1, 3.5, false, "ProductWingMethod/1+PanelMethod200p", null, 310),
            new("steep_drop", 24.0, 0.5, 0.18, 0.012, 14.5, 13.8, 15.0, 9.2e5, -1.25, 1.33, 1.06, 24.5, 0.0, 4.1, 5.6, false, "ProductWingMethod/1+PanelMethod200p", null, 320)
        ];

        var cand = NotebookRecords.CreateCandidateRecord(1, reqVer.ReqVersionId, delta, hash, nameof(GeometryStatus.Certified), null, ops, 0, "v1");
        return NotebookRecords.FinalizeSession(new NotebookSessionRecord(
            SessionId: Guid.NewGuid().ToString("D"),
            Title: "Tight Takeoff 95 kg Wingfoil",
            CreatedUtc: DateTimeOffset.UtcNow,
            Requirements: [reqVer],
            Turns: [],
            Candidates: [cand],
            Handoffs: [],
            ContentHash: ""));
    }

    private sealed class RefusingStubFactory : ICfdRunSubstrateFactory
    {
        public CfdSubstrateRefusal? Qualify() => CfdSubstrateRefusal.DistroMissing;
        public CfdSubstrateChoice Create() => new(null, "", CfdSubstrateRefusal.DistroMissing);
    }

    private static void RequireAccessibilityAndTooltip(Control ctrl, string label)
    {
        string? name = AutomationProperties.GetName(ctrl);
        object? tip = ToolTip.GetTip(ctrl);
        Require(!string.IsNullOrWhiteSpace(name), $"{label} must set non-empty AutomationProperties.Name");
        Require(tip is string s && !string.IsNullOrWhiteSpace(s), $"{label} must set non-empty ToolTip.Tip");
    }

    private static void AssertLab01Clean(Control root, string stateName)
    {
        foreach (var node in root.GetLogicalDescendants())
        {
            string? text = node switch
            {
                TextBlock tb => tb.Text,
                ContentControl cc when cc.Content is string s => s,
                TextBox box => box.Watermark,
                _ => null
            };
            if (string.IsNullOrWhiteSpace(text)) continue;
            foreach (string word in Lab01Banned)
            {
                if (Regex.IsMatch(text, $@"\b{Regex.Escape(word)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    throw new InvalidOperationException($"LAB-01 banned word '{word}' in {stateName}: \"{text}\"");
            }
        }
    }

    private static void Press(Button button, WorkbenchController controller, Window window)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitIdle(controller, window);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
