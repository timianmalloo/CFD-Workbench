using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Desktop.Analysis;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Sweeps;

namespace CfdWorkbench.Desktop.Tests;

public static class AnalysisSweepsWave5ExplainTests
{
    public static void Run()
    {
        DesktopChecks.Check("Wave5T4_CompareThreeAcceptedRevisions", () => WithShell((controller, host, window) =>
        {
            host.SwitchToManualArea(WorkbenchArea.Cad);
            foreach (string span in new[] { "1400", "1500" })
                DesktopChecks.PumpToCompletion(controller.ApplySpanAsync(span), "edit span", TimeSpan.FromSeconds(20));
            host.SwitchToManualArea(WorkbenchArea.Analysis);
            var panel = host.AnalysisPanel;
            panel.PanelTabs.SelectedItem = panel.CompareTab;
            PropertiesViewTests.WaitIdle(controller, window);
            var pane = panel.ComparePaneView;
            Press(pane, "Goal Scorecard (3-Revision)", controller, window);
            var cells = pane.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Require(cells.Any(t => t?.Contains("r1 vs r2 vs r3") == true), "Missing three-revision summary");
            Require(cells.Any(t => t?.Contains("Surf foil preset defaults") == true), "Unidentified fallback goals");
            Require(cells.Any(t => t?.StartsWith("1400 mm", StringComparison.Ordinal) == true) &&
                cells.Any(t => t?.StartsWith("1500 mm", StringComparison.Ordinal) == true), "Columns do not show their own accepted spans");
            Require(cells.Contains("r1") && cells.Contains("r2") && cells.Contains("r3"), "Missing revision columns");
            Require(ButtonNamed(pane, "Evaluate current CAD revision").IsVisible, "Missing evaluation action");
            CheckControls(pane, "scorecard.goal-status");
            var pickers = pane.GetVisualDescendants().OfType<ComboBox>()
                .Where(c => AutomationProperties.GetName(c)?.StartsWith("Rev ", StringComparison.Ordinal) == true).ToArray();
            Require(pickers.Length == 3, "Expected three revision pickers");
            pickers[1].SelectedIndex = 0;
            Require(pane.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("r1 vs r3") == true),
                "Removing the middle revision did not recalculate the scorecard");
            pickers[1].SelectedIndex = 2;

            var finished = new TaskCompletionSource();
            void CheckEvaluation()
            {
                if (!controller.AnalysisRunning && controller.CompareRuns.Runs.Count > 0) finished.TrySetResult();
            }
            controller.Changed += CheckEvaluation;
            try
            {
                Press(pane, "Evaluate current CAD revision", controller, window);
                DesktopChecks.PumpToCompletion(finished.Task, "evaluate current revision", TimeSpan.FromSeconds(30));
                PropertiesViewTests.WaitIdle(controller, window);
                Require(!ButtonNamed(pane, "Evaluate current CAD revision").IsVisible &&
                    pane.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("r3 · VLM + strip") == true),
                    "The completed local evaluation was not linked to r3");
                // TV r2: a run gives r3 a glide ratio, and no goal names one.
                string[] glide = [.. pane.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == "Wing-only cruise L/D")
                    .GetLogicalParent()!.GetLogicalChildren().OfType<TextBlock>().Select(t => t.Text ?? "")];
                Require(glide[1] == "No target stated" && glide[^1].Length > 0 && !glide[^1].Contains("Met", StringComparison.Ordinal),
                    "A glide ratio without a target has a verdict: " + string.Join(" | ", glide));
            }
            finally { controller.Changed -= CheckEvaluation; }
            Press(pane, "Compare two runs", controller, window);
            Require(pane.BasePicker.IsEffectivelyVisible, "The two-run view did not return");
        }));

        DesktopChecks.Check("Wave5T4_OfflineHelpAndControlCoverage", () => WithShell((controller, host, window) =>
        {
            host.SwitchToManualArea(WorkbenchArea.Analysis);
            PropertiesViewTests.WaitIdle(controller, window);
            CheckControls(host.ModelView.FindControl<ConditionsBand>("AnalysisConditionsBand")!,
                "hydro.reynolds-number", "hydro.lift-coefficient", "hydro.cavitation-number-sigma", "setup.water-properties");
            var panel = host.AnalysisPanel;
            CheckControls(panel, "hydro.spanwise-loading");
            var offline = panel.GetVisualDescendants().OfType<ExplainFlyoutButton>().First(b => b.TopicId == "hydro.spanwise-loading");
            offline.ExplainFlyout.ShowAt(offline);
            PropertiesViewTests.WaitIdle(controller, window);
            Require(offline.ExplainFlyout.IsOpen && offline.OnAskAiDeeper is null && offline.ExplainFlyout.Content is Border,
                "Offline flyout did not open independently of AI");
            offline.ExplainFlyout.Hide();
            panel.ToggleAssistantDrawer();
            panel.ShowAssistantAnswer("Review the operating point.");
            CheckControls(panel);
            Require(panel.GetLogicalDescendants().OfType<AiNextActionsBar>().Any(b => b.ActionButtons.Count == 3),
                "Missing offline assistant actions");
            panel.ToggleAssistantDrawer();
            CheckControls(panel.SectionView, "section.cp-envelope", "hydro.critical-speed-vcrit");
            foreach (TabItem tab in panel.PanelTabs.Items.OfType<TabItem>())
            {
                panel.PanelTabs.SelectedItem = tab;
                PropertiesViewTests.WaitIdle(controller, window);
                CheckControls(tab.Content as Control ?? tab);
            }
            CheckControls(panel.PanelTabs.Items.OfType<TabItem>().Single(t => Equals(t.Header, "Loads")).Content as Control
                ?? throw new InvalidOperationException("Missing Loads"), "hydro.glide-ratio-ld", "hydro.induced-drag",
                "hydro.profile-viscous-drag", "hydro.pitching-moment");
            host.SwitchToManualArea(WorkbenchArea.Experiment);
            controller.Sweeps.NewSweep();
            PropertiesViewTests.WaitIdle(controller, window);
            CheckControls(host.GetVisualDescendants().OfType<SweepsWorkspaceView>().Single(),
                "hydro.polar-sweep", "section.boundary-layer-ncrit", "hydro.multi-point-optimizer", "hydro.pareto-front");
        }));

        DesktopChecks.Check("Wave5T4_WorkflowHandoffs", () => WithShell((controller, host, window) =>
        {
            host.SwitchToManualArea(WorkbenchArea.Analysis);
            PropertiesViewTests.WaitIdle(controller, window);
            var band = host.ModelView.FindControl<ConditionsBand>("AnalysisConditionsBand")!;
            band.FindControl<TextBox>("SpeedInput")!.Text = "6";
            band.FindControl<TextBox>("DepthInput")!.Text = "0.4";
            band.FindControl<ComboBox>("WaterInput")!.SelectedIndex = 1;
            double expectedSpeedMps = 6.0 / CfdWorkbench.Analysis.Labels.KnotsPerMeterSecond;
            Press(host.AnalysisPanel, "Open polar sweep in Experiment", controller, window);
            Require(controller.Sweeps.Preview?.Definition is
                { SpeedsMetersPerSecond: [var polarSpeed], Water.SalinityGPerKg: 0, HRefMeters: 0.4 } &&
                Math.Abs(polarSpeed - expectedSpeedMps) < 1e-9, "Polar conditions changed");
            Require(controller.IsSweeps && controller.Sweeps.HasDraft, "Polar handoff lost its draft");
            var sweeps = host.GetVisualDescendants().OfType<SweepsWorkspaceView>().Single();
            Require(controller.Sweeps.Queue() is not null, "Could not queue the polar draft");
            controller.Sweeps.SelectCase(2);
            controller.Sweeps.SetSubTab(SweepSubTab.Results);
            PropertiesViewTests.WaitIdle(controller, window);
            CheckControls(sweeps);
            Require(sweeps.ExperimentSetup.GetLogicalDescendants().OfType<AiNextActionsBar>().Any(bar => bar.ActionButtons.Count == 3),
                "Missing sweep actions for the unconfigured assistant");
            Press(sweeps, "⇄ Studio", controller, window);
            Require(host.IsStudioActive, "Studio did not open");
            host.SwitchToManualArea(WorkbenchArea.Experiment);
            Press(sweeps, "Edit in CAD →", controller, window);
            Require(controller.ActiveArea == WorkbenchArea.Cad, "CAD did not open");
            host.SwitchToManualArea(WorkbenchArea.Experiment);
            Press(sweeps, "Verify Selected Point in 3D Run →", controller, window);
            Require(controller.IsRun && controller.AnalysisOperatingPoint is { Speed: var runSpeed, AlphaDeg: 4, HRef: 0.4 } &&
                Math.Abs(runSpeed - expectedSpeedMps) < 1e-9,
                "Experiment to Run lost the selected case");
            host.SwitchToManualArea(WorkbenchArea.Analysis);
            Press(host.AnalysisPanel, "Open 3D RANS verification in Run", controller, window);
            Require(controller.IsRun, "Analysis to Run failed");
            host.SwitchToManualArea(WorkbenchArea.Analysis);
            int tip = controller.Inspection!.Authored.Assignments.Count - 1;
            controller.Select(new Selection.Station(tip, controller.Inspection.Authored.Assignments[tip].Eta));
            host.AnalysisPanel.PanelTabs.SelectedIndex = 1;
            PropertiesViewTests.WaitIdle(controller, window);
            Press(host.AnalysisPanel, "OpenInMainAreaButton", controller, window);
            Press(host.AnalysisPanel.SectionView, "Sculpt 2D Section in CAD →", controller, window);
            Require(controller.ActiveArea == WorkbenchArea.Cad && controller.Section?.Draft.Assignment == tip, "Section editor lost the tip station");
        }));
    }

    private static void WithShell(Action<WorkbenchController, ShellHost, Window> check)
    {
        using var controller = new WorkbenchController(credentialStore: new InMemoryCredentialStore(),
            assistantSettingsStore: new InMemoryAssistantSettingsStore());
        Require(!controller.Assistant.HasApiKey, "Offline fixture has a key");
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
            host.RefreshPanes();
            check(controller, host, window);
        }
        finally { window.Close(); }
    }

    private static Button ButtonNamed(Control root, string name) =>
        root.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name || AutomationProperties.GetName(b) == name)
        ?? throw new InvalidOperationException($"Missing button {name}");

    private static void Press(Control root, string name, WorkbenchController controller, Window window)
    {
        ButtonNamed(root, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PropertiesViewTests.WaitIdle(controller, window);
    }

    private static void CheckControls(Control root, params string[] topics)
    {
        var controls = root.GetLogicalDescendants().OfType<Control>().ToArray();
        foreach (var c in controls.Where(c => c is Button or ComboBox or TextBox or Slider or TabItem or ListBox))
        {
            var tip = ToolTip.GetTip(c) as string;
            Require(!string.IsNullOrWhiteSpace(tip) && Lab01CopyLint.CheckText(tip).Passed, $"Bad tooltip on {c.Name} ({c.GetType().Name}) {tip}");
            if (c is Button button)
            {
                string? name = AutomationProperties.GetName(button);
                Require(!string.IsNullOrWhiteSpace(name) && Lab01CopyLint.CheckText(name).Passed, $"Bad name on {c.Name}");
                if (button.Content is string label) Require(Lab01CopyLint.CheckText(label).Passed, $"Bad label on {c.Name}");
            }
        }
        foreach (string id in topics)
        {
            var help = controls.OfType<ExplainFlyoutButton>().FirstOrDefault(b => b.TopicId == id)
                ?? throw new InvalidOperationException($"Missing {id}");
            var card = help.BuildFlyoutCard();
            Require(card.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == help.Topic.Title), $"Missing offline title for {id}");
        }
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
