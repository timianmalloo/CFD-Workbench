using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.Export;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Results;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.SolverSetup;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 5 Track T5 verification suite:
/// 1. SolverSetupView LAB-01 cleanliness ("Suggested", zero forbidden claims).
/// 2. Seamless Run &amp; Results handoffs across ShellHost (Results, CAD, Studio).
/// 3. Universal terminal AiNextActionsBar across Run, Results, GuidedAssistantSidebar, and SolverSetupView.
/// 4. Offline ExplainFlyoutButton (?) What/Why/How cards without an API key across Run, Results, SolverSetup, Guided, and Export.
/// 5. 100% tooltip coverage, AutomationProperties.Name on every Button, and LAB-01 cleanliness across all owned views and dialogs.
/// </summary>
public static class RunResultsDialogsWave5ExplainTests
{
    public static void Run()
    {
        DesktopChecks.Check("Wave5T5_SolverSetupView_Lab01Clean_UsesSuggestedBadge", CheckSolverSetupLab01Clean);
        DesktopChecks.Check("Wave5T5_RunAndResults_SeamlessHandoffs_NavigateAcrossShellHost", CheckSeamlessHandoffs);
        DesktopChecks.Check("Wave5T5_AiNextActionsBar_RendersActionableButtons_OnTerminalStates", CheckAiNextActionsBars);
        DesktopChecks.Check("Wave5T5_OfflineExplainFlyoutCards_RenderWhatWhyHow_WithoutApiKey", CheckOfflineExplainCards);
        DesktopChecks.Check("Wave5T5_AllOwnedViewsAndDialogs_100PercentTooltips_AutomationNames_Lab01Clean", CheckAllOwnedViewsTooltipsAndNames);
    }

    private static void CheckSolverSetupLab01Clean()
    {
        if (!string.Equals(SolverSetupCopy.RecommendedBadge, "Suggested", StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected SolverSetupCopy.RecommendedBadge to be 'Suggested', got '{SolverSetupCopy.RecommendedBadge}'");

        foreach (var (name, text) in SolverSetupCopy.AllUserFacingCopy())
        {
            var lint = Lab01CopyLint.CheckText(text);
            if (!lint.Passed)
            {
                string detail = string.Join(", ", lint.Violations.Select(v => $"{v.Rule}({v.Snippet})"));
                throw new InvalidOperationException($"SolverSetupCopy.{name} failed LAB copy lint: {detail}");
            }
        }

        var view = new SolverSetupView();
        var window = new Window { Content = view, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);

            var routeBadge = view.FindControl<TextBlock>("RouteBadgeText")
                ?? throw new InvalidOperationException("RouteBadgeText missing from SolverSetupView");
            if (!string.Equals(routeBadge.Text, "Suggested", StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected RouteBadgeText 'Suggested', got '{routeBadge.Text}'");

            foreach (var tb in CollectAllControls(view).OfType<TextBlock>())
            {
                if (string.IsNullOrWhiteSpace(tb.Text)) continue;
                var lint = Lab01CopyLint.CheckText(tb.Text);
                if (!lint.Passed)
                {
                    string detail = string.Join(", ", lint.Violations.Select(v => $"{v.Rule}({v.Snippet})"));
                    throw new InvalidOperationException($"SolverSetupView TextBlock '{tb.Name ?? tb.Text}' failed LAB copy lint: {detail}");
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckSeamlessHandoffs()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
            host.SwitchToManualArea(WorkbenchArea.Run);
            Settle(window);

            if (controller.ActiveArea != WorkbenchArea.Run)
                throw new InvalidOperationException($"Expected Run area, got {controller.ActiveArea}");

            var inspectResultsBtn = host.ModelView.RunView.FindControl<Button>("InspectFieldResultsButton")
                ?? throw new InvalidOperationException("InspectFieldResultsButton missing from RunWorkspaceView");
            inspectResultsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if (host.IsStudioActive || controller.ActiveArea != WorkbenchArea.Results)
                throw new InvalidOperationException($"InspectFieldResultsButton did not open Results (studio={host.IsStudioActive}, area={controller.ActiveArea})");

            var openCadBtn = host.ModelView.ResultsView.FindControl<Button>("ResultsOpenCadButton")
                ?? throw new InvalidOperationException("ResultsOpenCadButton missing from ResultsWorkspaceView");
            openCadBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if (host.IsStudioActive || controller.ActiveArea != WorkbenchArea.Cad)
                throw new InvalidOperationException($"ResultsOpenCadButton did not open CAD (studio={host.IsStudioActive}, area={controller.ActiveArea})");

            host.SwitchToManualArea(WorkbenchArea.Results);
            Settle(window);
            var openStudioBtn = host.ModelView.ResultsView.FindControl<Button>("ResultsOpenStudioButton")
                ?? throw new InvalidOperationException("ResultsOpenStudioButton missing from ResultsWorkspaceView");
            openStudioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if (!host.IsStudioActive)
                throw new InvalidOperationException("ResultsOpenStudioButton did not switch ShellHost to CFD Studio");

            host.SwitchToManualArea(WorkbenchArea.Run);
            Settle(window);
            var runStudioBtn = host.ModelView.RunView.FindControl<Button>("RunStudioReturnButton")
                ?? throw new InvalidOperationException("RunStudioReturnButton missing from RunWorkspaceView");
            runStudioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if (!host.IsStudioActive)
                throw new InvalidOperationException("RunStudioReturnButton did not switch ShellHost to CFD Studio");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckAiNextActionsBars()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));

            // 1. RunWorkspaceView terminal offline state
            host.SwitchToManualArea(WorkbenchArea.Run);
            host.ModelView.RunView.RefreshAssistantStatus();
            Settle(window);

            var runBar = host.ModelView.RunView.FindControl<AiNextActionsBar>("RunAiNextActionsBar")
                ?? throw new InvalidOperationException("RunAiNextActionsBar missing from RunWorkspaceView");
            if (!runBar.IsVisible || runBar.ActionButtons.Count < 3)
                throw new InvalidOperationException($"Expected visible RunAiNextActionsBar with >= 3 buttons, got visible={runBar.IsVisible} count={runBar.ActionButtons.Count}");

            var runEditCadBtn = runBar.ActionButtons.FirstOrDefault(b => Equals(b.Content, "Edit Geometry in CAD"))
                ?? throw new InvalidOperationException("RunAiNextActionsBar missing 'Edit Geometry in CAD' action");
            runEditCadBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if (controller.ActiveArea != WorkbenchArea.Cad)
                throw new InvalidOperationException($"RunAiNextActionsBar 'Edit Geometry in CAD' did not switch to CAD (area={controller.ActiveArea})");

            // 2. ResultsWorkspaceView terminal offline state
            host.SwitchToManualArea(WorkbenchArea.Results);
            host.ModelView.ResultsView.RefreshAssistantStatus();
            Settle(window);

            var resultsBar = host.ModelView.ResultsView.FindControl<AiNextActionsBar>("ResultsAiNextActionsBar")
                ?? throw new InvalidOperationException("ResultsAiNextActionsBar missing from ResultsWorkspaceView");
            if (!resultsBar.IsVisible || resultsBar.ActionButtons.Count < 4)
                throw new InvalidOperationException($"Expected visible ResultsAiNextActionsBar with >= 4 buttons, got visible={resultsBar.IsVisible} count={resultsBar.ActionButtons.Count}");

            var twinToggle = host.ModelView.ResultsView.FindControl<ToggleButton>("TableTwinToggle")
                ?? throw new InvalidOperationException("TableTwinToggle missing");
            bool beforeTwin = twinToggle.IsChecked == true;
            var toggleTwinBtn = resultsBar.ActionButtons.FirstOrDefault(b => Equals(b.Content, "Toggle Table Twin"))
                ?? throw new InvalidOperationException("ResultsAiNextActionsBar missing 'Toggle Table Twin' action");
            toggleTwinBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if ((twinToggle.IsChecked == true) == beforeTwin)
                throw new InvalidOperationException("ResultsAiNextActionsBar 'Toggle Table Twin' did not toggle TableTwinToggle");

            // 3. GuidedAssistantSidebar terminal offline state
            host.SwitchToManualArea(WorkbenchArea.Cad);
            Settle(window);
            var guidedSidebar = host.ModelView.FindControl<GuidedAssistantSidebar>("GuidedAssistantView")
                ?? host.GetVisualDescendants().OfType<GuidedAssistantSidebar>().FirstOrDefault()
                ?? throw new InvalidOperationException("GuidedAssistantSidebar not found in ShellHost");
            guidedSidebar.IsVisible = true;
            guidedSidebar.Refresh();
            Settle(window);

            var guidedBar = guidedSidebar.FindControl<AiNextActionsBar>("GuidedAiNextActionsBar")
                ?? throw new InvalidOperationException("GuidedAiNextActionsBar missing from GuidedAssistantSidebar");
            if (!guidedBar.IsVisible || guidedBar.ActionButtons.Count < 3)
                throw new InvalidOperationException($"Expected visible GuidedAiNextActionsBar with >= 3 buttons, got visible={guidedBar.IsVisible} count={guidedBar.ActionButtons.Count}");

            var evalBtn = guidedBar.ActionButtons.FirstOrDefault(b => Equals(b.Content, "Evaluate in Analysis"))
                ?? throw new InvalidOperationException("GuidedAiNextActionsBar missing 'Evaluate in Analysis' action");
            evalBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            if (controller.ActiveArea != WorkbenchArea.Analysis)
                throw new InvalidOperationException($"GuidedAiNextActionsBar 'Evaluate in Analysis' did not switch to Analysis (area={controller.ActiveArea})");

            // 4. SolverSetupView terminal state (offline + refused response)
            host.OpenSolverSetup();
            Settle(window);
            var solverBar = host.SolverSetup.FindControl<AiNextActionsBar>("SolverAiNextActionsBar")
                ?? throw new InvalidOperationException("SolverAiNextActionsBar missing from SolverSetupView");
            if (!solverBar.IsVisible || solverBar.ActionButtons.Count < 3)
                throw new InvalidOperationException($"Expected visible SolverAiNextActionsBar with >= 3 buttons, got visible={solverBar.IsVisible} count={solverBar.ActionButtons.Count}");

            var refused = host.SolverSetup.ApplyAssistantResponse("""{"kind":"environment-step","stepId":"of.install"}""");
            Settle(window);
            if (refused.Verdict != AssistantVerdict.Refused || !solverBar.IsVisible || solverBar.ActionButtons.Count < 3)
                throw new InvalidOperationException("SolverAiNextActionsBar did not stay populated on refused assistant response");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckOfflineExplainCards()
    {
        using var controller = new WorkbenchController();
        DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));

        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);

            // RunWorkspaceView topics
            VerifyExplainTopics(host.ModelView.RunView, "RunWorkspaceView",
                ["cfd.openfoam-wsl", "cfd.mesh-gate", "cfd.k-omega-sst", "cfd.residual-settling"]);

            // ResultsWorkspaceView topics
            VerifyExplainTopics(host.ModelView.ResultsView, "ResultsWorkspaceView",
                ["cfd.provenance-strip", "cfd.wall-yplus", "section.cp-envelope", "cfd.wall-shear-reversal", "cfd.q-criterion-vortex", "cfd.difference-flood"]);

            // SolverSetupView topics
            VerifyExplainTopics(host.SolverSetup, "SolverSetupView",
                ["cfd.openfoam-wsl"]);

            // GuidedAssistantSidebar offline fallback topics
            var guided = CollectAllControls(host.ModelView).OfType<GuidedAssistantSidebar>().FirstOrDefault()
                ?? throw new InvalidOperationException("GuidedAssistantSidebar missing from ModelArea");
            VerifyExplainTopics(guided, "GuidedAssistantSidebar",
                ["workflow.fidelity-tiers", "cad.span", "section.thickness-ratio"]);
        }
        finally
        {
            window.Close();
        }

        // ExportDialog offline explain topics
        var exportDialog = new ExportDialog(new ExportSession(controller.ExportSnapshot()!), (_, _) => Task.FromResult<string?>(null));
        try
        {
            exportDialog.Show();
            Settle(exportDialog);
            VerifyExplainTopics(exportDialog, "ExportDialog",
                ["section.trailing-edge-gap", "cad.compatible-loft"]);
        }
        finally
        {
            exportDialog.Close();
        }
    }

    private static void CheckAllOwnedViewsTooltipsAndNames()
    {
        using var controller = new WorkbenchController();
        DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
        DesktopChecks.PumpToCompletion(controller.EnterSectionAsync(0, EntryOrigin.Properties), "enter section", TimeSpan.FromSeconds(15));

        var failures = new List<string>();
        int totalControlsChecked = 0;

        void SweepHost(Control root, string surfaceName)
        {
            foreach (var control in CollectAllControls(root))
            {
                if (!IsOwnedInteractiveControl(control))
                    continue;
                totalControlsChecked++;
                string label = $"{surfaceName}/{control.GetType().Name}({control.Name ?? control.ToString()})";
                string? tip = ToolTip.GetTip(control) as string;
                if (string.IsNullOrWhiteSpace(tip))
                {
                    failures.Add($"{label}: missing ToolTip.Tip");
                }
                else
                {
                    var lint = Lab01CopyLint.CheckText(tip);
                    if (!lint.Passed)
                        failures.Add($"{label}: tooltip failed LAB copy lint ({string.Join(", ", lint.Violations.Select(v => v.Snippet))})");
                }

                if (control is Button btn && control is not ToggleButton)
                {
                    string? autoName = AutomationProperties.GetName(btn);
                    if (string.IsNullOrWhiteSpace(autoName))
                        failures.Add($"{label}: Button missing AutomationProperties.Name");
                }
            }
        }

        // 1. Shell-hosted Run, Results, SolverSetup, GuidedAssistantSidebar
        var host = new ShellHost(controller);
        var hostWindow = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            hostWindow.Show();
            host.ModelView.RunView.RefreshAssistantStatus();
            host.ModelView.ResultsView.RefreshAssistantStatus();
            Settle(hostWindow);

            SweepHost(host.ModelView.RunView, "RunWorkspaceView");
            SweepHost(host.ModelView.ResultsView, "ResultsWorkspaceView");
            SweepHost(host.SolverSetup, "SolverSetupView");

            var guided = CollectAllControls(host.ModelView).OfType<GuidedAssistantSidebar>().FirstOrDefault()
                ?? throw new InvalidOperationException("GuidedAssistantSidebar missing");
            guided.Refresh();
            Settle(hostWindow);
            SweepHost(guided, "GuidedAssistantSidebar");
        }
        finally
        {
            hostWindow.Close();
        }

        // 2. AssistantPromptBar
        var promptBar = new AssistantPromptBar();
        var promptWindow = new Window { Content = promptBar, Width = 640, Height = 200 };
        try
        {
            promptWindow.Show();
            Settle(promptWindow);
            SweepHost(promptBar, "AssistantPromptBar");
        }
        finally
        {
            promptWindow.Close();
        }

        // 3. AssistantSettingsDialog
        var settingsDialog = new AssistantSettingsDialog(controller.Assistant);
        try
        {
            settingsDialog.Show();
            Settle(settingsDialog);
            SweepHost(settingsDialog, "AssistantSettingsDialog");
        }
        finally
        {
            settingsDialog.Close();
        }

        // 4. AssistantConsentPreviewDialog
        var consentDialog = new AssistantConsentPreviewDialog();
        try
        {
            consentDialog.Show();
            Settle(consentDialog);
            SweepHost(consentDialog, "AssistantConsentPreviewDialog");
        }
        finally
        {
            consentDialog.Close();
        }

        // 5. ExportDialog
        var exportDialog = new ExportDialog(new ExportSession(controller.ExportSnapshot()!), (_, _) => Task.FromResult<string?>(null));
        try
        {
            exportDialog.Show();
            Settle(exportDialog);
            SweepHost(exportDialog, "ExportDialog");
        }
        finally
        {
            exportDialog.Close();
        }

        // 6. CatalogDialog
        var catalogDialog = new CatalogDialog(controller, controller.OpenCatalog());
        try
        {
            catalogDialog.Show();
            Settle(catalogDialog);
            SweepHost(catalogDialog, "CatalogDialog");
        }
        finally
        {
            catalogDialog.Close();
        }

        // 7. SaveSectionDialog
        var saveDialog = new SaveSectionDialog(controller, _ => Task.CompletedTask);
        try
        {
            saveDialog.Show();
            Settle(saveDialog);
            SweepHost(saveDialog, "SaveSectionDialog");
        }
        finally
        {
            saveDialog.Close();
        }

        if (totalControlsChecked < 100)
            throw new InvalidOperationException($"Expected >= 100 interactive controls swept across owned views and dialogs, got {totalControlsChecked}");
        if (failures.Count > 0)
            throw new InvalidOperationException($"Tooltip / AutomationProperties / LAB lint failures ({failures.Count}):\n  " + string.Join("\n  ", failures));
    }

    private static void VerifyExplainTopics(Control root, string surfaceName, IReadOnlyList<string> requiredTopicIds)
    {
        var buttons = CollectAllControls(root).OfType<ExplainFlyoutButton>().ToArray();
        foreach (string topicId in requiredTopicIds)
        {
            var btn = buttons.FirstOrDefault(b => string.Equals(b.TopicId, topicId, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"{surfaceName} missing ExplainFlyoutButton for topic '{topicId}'");
            var card = btn.BuildFlyoutCard();
            var texts = CollectAllControls(card).OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            if (!texts.Any(t => t.Contains("What it is", StringComparison.Ordinal)) ||
                !texts.Any(t => t.Contains("Why it matters", StringComparison.Ordinal)) ||
                !texts.Any(t => t.Contains("How to use it here", StringComparison.Ordinal)))
            {
                throw new InvalidOperationException($"{surfaceName} ExplainFlyoutButton '{topicId}' card missing What/Why/How sections");
            }

            foreach (string text in texts)
            {
                var lint = Lab01CopyLint.CheckText(text);
                if (!lint.Passed)
                    throw new InvalidOperationException($"{surfaceName} ExplainFlyoutButton '{topicId}' card failed LAB lint: {text}");
            }
        }
    }

    private static bool IsOwnedInteractiveControl(Control control)
    {
        if (control.TemplatedParent is not null)
            return false;
        if (control.Name?.StartsWith("PART_", StringComparison.Ordinal) == true)
            return false;
        return control is Button or ToggleButton or ComboBox or TextBox or CheckBox or RadioButton or ListBox or Slider or Expander;
    }

    private static IReadOnlyList<Control> CollectAllControls(Control root)
    {
        var visited = new HashSet<Control>();
        var queue = new Queue<Control>();
        void Enqueue(Control? c)
        {
            if (c is not null && visited.Add(c))
                queue.Enqueue(c);
        }

        Enqueue(root);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var logical in current.GetLogicalChildren().OfType<Control>())
                Enqueue(logical);
            foreach (var visual in current.GetVisualChildren().OfType<Control>())
                Enqueue(visual);
            if (current is Popup popup && popup.Child is Control popupChild)
                Enqueue(popupChild);
        }
        return visited.ToArray();
    }
}
