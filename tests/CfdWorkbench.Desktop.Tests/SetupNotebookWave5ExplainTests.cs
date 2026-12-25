using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Notebook;
using CfdWorkbench.Desktop.Setup;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 5 Track T3 tests covering Area 1 Setup and Area 7 AI Notebook:
/// seamless bi-directional handoffs via <see cref="ShellHost"/>, 3-way Revision / Candidate vs Prompt Goal
/// scorecard comparison, universal terminal <see cref="AiNextActionsBar"/>, offline <see cref="ExplainFlyoutButton"/>
/// cards with live foil context, and 100% interactive tooltip + <c>AutomationProperties.Name</c> + LAB copy hygiene.
/// </summary>
public static class SetupNotebookWave5ExplainTests
{
    public static void Run()
    {
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_Handoffs_SwitchStudioAnalysisAndExperiment", CheckSeamlessHandoffs);
        DesktopChecks.Check("Wave5T3_NotebookScorecard_ThreeWayRevisionVsPromptGoal_Comparison", CheckThreeWayGoalScorecard);
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_UniversalAiNextActionsBar_AllTerminalStates", CheckUniversalNextActionsBars);
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_OfflineExplainFlyoutCards_AndLiveContext", CheckOfflineExplainFlyouts);
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_100PercentTooltips_AutomationNames_AndLab01Clean", CheckTooltipsAutomationAndCopyHygiene);
    }

    private static void CheckSeamlessHandoffs()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
            controller.EnterSetup();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            var setupStudioBtn = setupView.FindControl<Button>("SetupOpenStudioButton")
                ?? throw new InvalidOperationException("SetupOpenStudioButton missing from SetupWorkspaceView");
            var setupAnalysisBtn = setupView.FindControl<Button>("SetupEvaluateAnalysisButton")
                ?? throw new InvalidOperationException("SetupEvaluateAnalysisButton missing from SetupWorkspaceView");

            setupStudioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(host.IsStudioActive, "SetupOpenStudioButton did not switch ShellHost to CFD Studio");

            host.SwitchToManualArea(WorkbenchArea.Setup);
            WaitIdle(controller, window);
            Require(!host.IsStudioActive && controller.ActiveArea == WorkbenchArea.Setup, "Failed to return to Setup");

            setupAnalysisBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(!host.IsStudioActive && controller.ActiveArea == WorkbenchArea.Analysis,
                $"SetupEvaluateAnalysisButton did not switch to Analysis (area={controller.ActiveArea})");

            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            var nbStudioBtn = notebookView.FindControl<Button>("NotebookOpenStudioButton")
                ?? throw new InvalidOperationException("NotebookOpenStudioButton missing from NotebookWorkspaceView");
            var nbSweepsBtn = notebookView.FindControl<Button>("NotebookOpenSweepsButton")
                ?? throw new InvalidOperationException("NotebookOpenSweepsButton missing from NotebookWorkspaceView");

            nbStudioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(host.IsStudioActive, "NotebookOpenStudioButton did not switch ShellHost to CFD Studio");

            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            nbSweepsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(!host.IsStudioActive && controller.ActiveArea == WorkbenchArea.Experiment,
                $"NotebookOpenSweepsButton did not switch to Experiment (area={controller.ActiveArea})");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckThreeWayGoalScorecard()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);

            var notebookView = host.ModelView.NotebookView;
            notebookView.ApplyPreviewState(NotebookWorkspaceState.Overflow);
            notebookView.SelectTab(NotebookWorkspaceView.TabScorecard);
            WaitIdle(controller, window);

            var scorecard = notebookView.FindControl<NotebookScorecardView>("ScorecardTabPanel")
                ?? throw new InvalidOperationException("ScorecardTabPanel missing");
            var revA = scorecard.FindControl<ComboBox>("RevAPicker")
                ?? throw new InvalidOperationException("RevAPicker missing");
            var revB = scorecard.FindControl<ComboBox>("RevBPicker")
                ?? throw new InvalidOperationException("RevBPicker missing");
            var revC = scorecard.FindControl<ComboBox>("RevCPicker")
                ?? throw new InvalidOperationException("RevCPicker missing");
            var summary = scorecard.FindControl<TextBlock>("GoalCompareSummaryText")
                ?? throw new InvalidOperationException("GoalCompareSummaryText missing");
            var rowsPanel = scorecard.FindControl<StackPanel>("GoalCompareRowsPanel")
                ?? throw new InvalidOperationException("GoalCompareRowsPanel missing");

            Require(scorecard.ClauseCount >= 4, $"Existing RequirementScorecard clauses must stay intact (got {scorecard.ClauseCount})");
            Require(scorecard.CurrentGoalComparisonReport is not null, "3-way goal comparison report must populate");
            Require(scorecard.CurrentGoalComparisonReport!.RevisionLabels.Count == 3,
                $"Expected 3 revisions compared in Overflow state, got {scorecard.CurrentGoalComparisonReport.RevisionLabels.Count}");
            Require(scorecard.GoalCompareRowCount >= 5, $"Expected >= 5 comparison rows, got {scorecard.GoalCompareRowCount}");
            Require(rowsPanel.Children.Count >= 6, $"Expected header + >=5 rendered comparison rows, got {rowsPanel.Children.Count}");
            Require(summary.Text?.Contains("Compared ", StringComparison.Ordinal) == true &&
                    summary.Text.Contains("top-ranked", StringComparison.Ordinal),
                $"Plain-English goal summary missing expected comparison wording: '{summary.Text}'");

            var renderedTexts = rowsPanel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Require(renderedTexts.Any(t => t is "Met" or "Tight margin" or "Gap"),
                "3-way scorecard must render Met / Tight margin / Gap status chips");

            // Change Rev C picker to a different candidate and confirm live re-evaluation
            revC.SelectedIndex = 4;
            WaitIdle(controller, window);
            Require(scorecard.CurrentGoalComparisonReport is not null &&
                    scorecard.CurrentGoalComparisonReport.RevisionLabels.Count == 3,
                "Updating RevCPicker must re-evaluate 3-way comparison cleanly");

            // Also verify accepted document revisions (r1, r2, r3) from AuthoringSession populate cleanly
            controller.Setup.SelectPurpose("wingfoil-race");
            controller.Setup.SetFlaggedAcknowledged(true);
            controller.Setup.SeedDesign();
            DesktopChecks.PumpToCompletion(controller.ApplySpanAsync("1040"), "r2 span edit", TimeSpan.FromSeconds(10));
            DesktopChecks.PumpToCompletion(controller.ApplySpanAsync("980"), "r3 span edit", TimeSpan.FromSeconds(10));

            var freshNotebook = new NotebookWorkspaceView();
            freshNotebook.Bind(controller);
            freshNotebook.SelectTab(NotebookWorkspaceView.TabScorecard);
            var freshScorecard = freshNotebook.FindControl<NotebookScorecardView>("ScorecardTabPanel")!;
            Require(freshScorecard.CurrentGoalComparisonReport is not null &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Count == 3 &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Contains("r1") &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Contains("r2") &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Contains("r3"),
                $"Expected r1/r2/r3 comparison on AuthoringSession revisions, got [{string.Join(", ", freshScorecard.CurrentGoalComparisonReport?.RevisionLabels ?? [])}]");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckUniversalNextActionsBars()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            controller.EnterSetup();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            var setupBar = setupView.FindControl<AiNextActionsBar>("SetupAiNextActionsBar")
                ?? throw new InvalidOperationException("SetupAiNextActionsBar missing");

            // Default no-key state renders Next actions bar
            Require(setupBar.IsVisible && setupBar.ActionButtons.Count >= 3,
                $"SetupAiNextActionsBar must render in no-key state (visible={setupBar.IsVisible}, buttons={setupBar.ActionButtons.Count})");
            Require(Lab01CopyLint.CheckText("Next actions " + (setupBar.Diagnosis ?? "")).Passed,
                $"SetupAiNextActionsBar diagnosis failed LAB copy lint: '{setupBar.Diagnosis}'");

            // Completed and refused terminal states
            foreach (string kind in new[] { "completed", "refused", "failed", "blocked" })
            {
                setupView.BindAiTerminalNextActions(hasKey: true, terminalKind: kind, diagnosis: $"Terminal {kind} state check.");
                WaitIdle(controller, window);
                Require(setupBar.IsVisible && setupBar.ActionButtons.Count >= 3,
                    $"SetupAiNextActionsBar missing actions for terminal state '{kind}'");
            }

            // Clicking Switch to CFD Studio action inside SetupAiNextActionsBar navigates to Studio
            var studioActionBtn = setupBar.ActionButtons.FirstOrDefault(b => Equals(b.Content, "Switch to CFD Studio"))
                ?? throw new InvalidOperationException("Switch to CFD Studio action missing from SetupAiNextActionsBar");
            studioActionBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(host.IsStudioActive, "Clicking Switch to CFD Studio in SetupAiNextActionsBar did not switch to Studio");

            // Notebook AiNextActionsBar across terminal states + cleared while Simulating
            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            var nbBar = notebookView.FindControl<AiNextActionsBar>("NotebookAiNextActionsBar")
                ?? throw new InvalidOperationException("NotebookAiNextActionsBar missing");

            notebookView.ApplyPreviewState(NotebookWorkspaceState.Simulating);
            WaitIdle(controller, window);
            Require(!nbBar.IsVisible, "NotebookAiNextActionsBar should stay hidden while Simulating");

            foreach (var state in new[]
            {
                NotebookWorkspaceState.NoKey,
                NotebookWorkspaceState.Empty,
                NotebookWorkspaceState.Grill,
                NotebookWorkspaceState.Refused,
                NotebookWorkspaceState.Iterated,
                NotebookWorkspaceState.Overflow
            })
            {
                notebookView.ApplyPreviewState(state);
                WaitIdle(controller, window);
                Require(nbBar.IsVisible && nbBar.ActionButtons.Count >= 3,
                    $"NotebookAiNextActionsBar must render >= 3 actions in state {state} (visible={nbBar.IsVisible}, count={nbBar.ActionButtons.Count})");
                Require(Lab01CopyLint.CheckText("Next actions " + (nbBar.Diagnosis ?? "")).Passed,
                    $"NotebookAiNextActionsBar diagnosis failed LAB copy lint in {state}: '{nbBar.Diagnosis}'");
            }

            // Clicking Compare 3 revisions on Scorecard action switches Notebook to TabScorecard
            notebookView.SelectTab(NotebookWorkspaceView.TabSection);
            WaitIdle(controller, window);
            var compareBtn = nbBar.ActionButtons.FirstOrDefault(b => Equals(b.Content, "Compare 3 revisions on Scorecard"))
                ?? throw new InvalidOperationException("Compare 3 revisions on Scorecard action missing from NotebookAiNextActionsBar");
            compareBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(notebookView.ActiveTabIndex == NotebookWorkspaceView.TabScorecard,
                "Clicking Compare 3 revisions on Scorecard did not switch to TabScorecard");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckOfflineExplainFlyouts()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            controller.EnterSetup();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            string[] expectedSetupTopics =
            [
                "setup.soft-targets",
                "cad.aspect-ratio",
                "setup.rider-system-load",
                "setup.water-properties",
                "setup.submergence-depth",
                "setup.froude-depth-number",
                "setup.speed-envelope-vs-trim",
                "setup.class-rules-drc"
            ];

            var setupExplainers = setupView.GetLogicalDescendants().OfType<ExplainFlyoutButton>().ToArray();
            foreach (string topicId in expectedSetupTopics)
            {
                var btn = setupExplainers.FirstOrDefault(b => string.Equals(b.TopicId, topicId, StringComparison.Ordinal))
                    ?? throw new InvalidOperationException($"SetupWorkspaceView missing ExplainFlyoutButton for topic '{topicId}'");
                VerifyExplainCard(btn, expectLiveContext: true, $"Setup/{topicId}");
            }

            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            notebookView.ApplyPreviewState(NotebookWorkspaceState.Iterated);
            WaitIdle(controller, window);

            string[] expectedNotebookTopics =
            [
                "setup.soft-targets",
                "workflow.proof-gates",
                "hydro.multi-point-optimizer",
                "scorecard.goal-status"
            ];

            var nbExplainers = notebookView.GetLogicalDescendants().OfType<ExplainFlyoutButton>().ToArray();
            foreach (string topicId in expectedNotebookTopics)
            {
                var btn = nbExplainers.FirstOrDefault(b => string.Equals(b.TopicId, topicId, StringComparison.Ordinal))
                    ?? throw new InvalidOperationException($"NotebookWorkspaceView missing ExplainFlyoutButton for topic '{topicId}'");
                VerifyExplainCard(btn, expectLiveContext: true, $"Notebook/{topicId}");
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void VerifyExplainCard(ExplainFlyoutButton button, bool expectLiveContext, string label)
    {
        var card = button.BuildFlyoutCard();
        var texts = card.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
        Require(texts.Any(t => t == "What it is"), $"{label}: missing 'What it is'");
        Require(texts.Any(t => t == "Why it matters"), $"{label}: missing 'Why it matters'");
        Require(texts.Any(t => t == "How to use it here"), $"{label}: missing 'How to use it here'");
        if (expectLiveContext)
            Require(texts.Any(t => t == "Current foil context"), $"{label}: missing 'Current foil context'");
        Require(card.GetLogicalDescendants().OfType<Button>().Any(b => b.Name == "ExplainAskAiButton"),
            $"{label}: missing 'Ask AI deeper…' button");
        foreach (string text in texts)
            Require(Lab01CopyLint.CheckText(text).Passed, $"{label}: explain card failed LAB copy lint: '{text}'");
    }

    private static void CheckTooltipsAutomationAndCopyHygiene()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();

            // 1. SetupWorkspaceView across all 3 sub-tabs including dynamic Constraints and DRC findings
            controller.EnterSetup();
            controller.Setup.SelectPurpose("wingfoil-race");
            controller.Setup.TargetAreaCm2 = 650.0;
            controller.Setup.MastLengthCm = 120.0;
            controller.Setup.RecomputePreview();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            foreach (string tab in new[] { "brief", "goal", "checks" })
            {
                controller.Setup.SetSubTab(tab);
                WaitIdle(controller, window);
                AssertAllInteractiveControlsClean(setupView, $"Setup/{tab}");
            }

            // 2. NotebookWorkspaceView across Empty, Grill, Refused, and Iterated/Scorecard states
            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            foreach (var state in new[]
            {
                NotebookWorkspaceState.Empty,
                NotebookWorkspaceState.NoKey,
                NotebookWorkspaceState.Grill,
                NotebookWorkspaceState.Refused,
                NotebookWorkspaceState.Iterated
            })
            {
                notebookView.ApplyPreviewState(state);
                WaitIdle(controller, window);
                AssertAllInteractiveControlsClean(notebookView, $"Notebook/{state}");
            }

            // 3. CadHandoffDialog buttons
            var activeCand = notebookView.ActiveCandidate
                ?? throw new InvalidOperationException("Iterated Notebook state must have ActiveCandidate");
            var handoffDlg = new CadHandoffDialog(activeCand, 2, "v1.4", "wingfoil-surf");
            AssertAllInteractiveControlsClean(handoffDlg, "CadHandoffDialog");
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertAllInteractiveControlsClean(Control root, string scope)
    {
        var interactive = root.GetLogicalDescendants()
            .OfType<Control>()
            .Where(c => c is Button or ToggleButton or ComboBox or TextBox or CheckBox)
            .ToArray();

        Require(interactive.Length > 0, $"{scope}: expected interactive controls");

        foreach (var ctrl in interactive)
        {
            // Skip internal template parts inside ComboBox/TextBox if any exist in logical tree
            if (ctrl.GetLogicalAncestors().Any(a => a is ComboBox or TextBox))
                continue;

            string id = ctrl.Name ?? ctrl.GetType().Name;
            string? tip = ToolTip.GetTip(ctrl) as string;
            Require(!string.IsNullOrWhiteSpace(tip), $"{scope}: control '{id}' ({ctrl.GetType().Name}) is missing ToolTip.Tip");
            Require(Lab01CopyLint.CheckText(tip!).Passed, $"{scope}: control '{id}' tooltip failed LAB copy lint: '{tip}'");

            if (ctrl is Button btn)
            {
                string? autoName = AutomationProperties.GetName(btn);
                Require(!string.IsNullOrWhiteSpace(autoName), $"{scope}: Button '{id}' is missing AutomationProperties.Name");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
