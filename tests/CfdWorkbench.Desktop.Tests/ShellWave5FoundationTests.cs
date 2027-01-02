using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

public static class ShellWave5FoundationTests
{
    public static void Run()
    {
        DesktopChecks.Check("Wave5F0_ActivityRail_HasStudioReturnButton_And100PercentTooltips", () =>
        {
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);

                var railButtons = host.ActivityRail.GetVisualDescendants().OfType<Button>().ToArray();
                if (railButtons.Length < 11)
                    throw new InvalidOperationException($"Expected >= 11 ActivityRail buttons, found {railButtons.Length}");

                foreach (var btn in railButtons)
                {
                    string? tip = ToolTip.GetTip(btn) as string;
                    if (string.IsNullOrWhiteSpace(tip))
                        throw new InvalidOperationException($"ActivityRail button '{btn.Name}' is missing ToolTip.Tip");
                    if (!Lab01CopyLint.CheckText(tip).Passed)
                        throw new InvalidOperationException($"ActivityRail button '{btn.Name}' tooltip failed LAB copy lint: {tip}");
                }

                string? leftToggleTip = ToolTip.GetTip(host.LeftSidebarToggle) as string;
                if (leftToggleTip?.Contains("Ctrl+B", StringComparison.Ordinal) != true)
                    throw new InvalidOperationException($"LeftSidebarToggle tooltip missing (Ctrl+B): '{leftToggleTip}'");

                var studioRailBtn = host.ActivityRail.FindControl<Button>("RailStudioButton")
                    ?? throw new InvalidOperationException("RailStudioButton missing from ActivityRail");
                studioRailBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitIdle(controller, window);
                if (!host.IsStudioActive)
                    throw new InvalidOperationException("Clicking RailStudioButton did not switch ShellHost to CFD Studio");
            }
            finally
            {
                window.Close();
            }
        });

        DesktopChecks.Check("Wave5F0_StatusStrip_ShowsRevisionPill_TogglesStudioMode_AndFitsAt800px", () =>
        {
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
                host.RefreshPanes();
                Settle(window);

                var revItem = host.StatusStrip.FindControl<Border>("RevisionItem")
                    ?? throw new InvalidOperationException("RevisionItem missing from StatusStrip");
                var revText = host.StatusStrip.FindControl<TextBlock>("RevisionItemText")
                    ?? throw new InvalidOperationException("RevisionItemText missing from StatusStrip");
                if (!revItem.IsVisible || string.IsNullOrWhiteSpace(revText.Text) || !revText.Text.StartsWith("Rev ", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected visible RevisionItem 'Rev ...', got visible={revItem.IsVisible} text='{revText.Text}'");

                var studioBtn = host.StatusStrip.FindControl<Button>("StudioModeButton")
                    ?? throw new InvalidOperationException("StudioModeButton missing from StatusStrip");
                if (string.IsNullOrWhiteSpace(ToolTip.GetTip(studioBtn) as string))
                    throw new InvalidOperationException("StudioModeButton missing ToolTip.Tip");

                studioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitIdle(controller, window);
                if (!host.IsStudioActive || !Equals(studioBtn.Content, "↔ Manual"))
                    throw new InvalidOperationException($"Expected Studio active with '↔ Manual' button, got active={host.IsStudioActive}, label='{studioBtn.Content}'");

                studioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitIdle(controller, window);
                if (host.IsStudioActive || !Equals(studioBtn.Content, "↔ Studio"))
                    throw new InvalidOperationException("Second StudioModeButton click did not return to Manual Workbench");

                window.Width = 800;
                Settle(window);
                if (!(host.StatusStrip.Bounds.Height <= 24.5))
                    throw new InvalidOperationException($"StatusStrip wrapped above 24px at 800px width: {host.StatusStrip.Bounds.Height}");
            }
            finally
            {
                window.Close();
            }
        });

        DesktopChecks.Check("Wave5F0_ShellHostDeepLinks_OpenCadAtStationAndEnterSectionEditor", () =>
        {
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
                host.SwitchToStudio();
                Settle(window);
                if (!host.IsStudioActive)
                    throw new InvalidOperationException("SwitchToStudio did not activate Studio");

                DesktopChecks.PumpToCompletion(host.OpenCadAtStationAsync(eta: 1.0, enterSectionEditor: true), "open cad tip section", TimeSpan.FromSeconds(15));
                Settle(window);
                if (host.IsStudioActive || controller.ActiveArea != WorkbenchArea.Cad || controller.Section is null)
                    throw new InvalidOperationException($"OpenCadAtStationAsync did not open Section Editor in Manual CAD (studio={host.IsStudioActive}, area={controller.ActiveArea}, section={controller.Section is not null})");

                int lastAssign = controller.Inspection!.Authored.Assignments.Count - 1;
                if (controller.Section.Draft.Assignment != lastAssign)
                    throw new InvalidOperationException($"Expected tip assignment {lastAssign} for eta=1.0, got {controller.Section.Draft.Assignment}");
            }
            finally
            {
                window.Close();
            }
        });

        DesktopChecks.Check("Wave5F0_ExplainFlyoutButton_And_AiNextActionsBar_RenderCleanTokensAndCallbacks", () =>
        {
            EngineeringExplainTopic? askedTopic = null;
            var explainBtn = new ExplainFlyoutButton(
                "hydro.cavitation-number-sigma",
                onAskAiDeeper: t => askedTopic = t,
                liveContextProvider: () => "sigma = 1.24 at 22 kn, h = 0.35 m");

            int actionClicked = 0;
            var nextBar = new AiNextActionsBar();
            nextBar.BindActions(
                [
                    new AiNextActionItem("Load closest feasible wing", "Promote closest candidate into live 3D viewport", () => actionClicked = 1, IsPrimary: true),
                    new AiNextActionItem("Fine-tune in CAD", "Open 4-view CAD workspace on active foil", () => actionClicked = 2)
                ],
                diagnosis: "Steady 1g lift at 8.0 kn on 700 cm2 requires CL 1.45 above attached-flow trim limit 0.85.");

            using var controller = new WorkbenchController();
            var card = explainBtn.BuildFlyoutCard();
            var stack = new StackPanel { Children = { explainBtn, card, nextBar } };
            var window = new Window { Content = stack, Width = 640, Height = 480 };
            try
            {
                window.Show();
                Settle(window);

                string? explainName = AutomationProperties.GetName(explainBtn);
                string? explainTip = ToolTip.GetTip(explainBtn) as string;
                if (string.IsNullOrWhiteSpace(explainName) || string.IsNullOrWhiteSpace(explainTip))
                    throw new InvalidOperationException("ExplainFlyoutButton missing AutomationProperties.Name or ToolTip.Tip");

                var texts = card.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
                if (!texts.Any(t => t.Contains("What it is", StringComparison.Ordinal)) ||
                    !texts.Any(t => t.Contains("Why it matters", StringComparison.Ordinal)) ||
                    !texts.Any(t => t.Contains("How to use it here", StringComparison.Ordinal)) ||
                    !texts.Any(t => t.Contains("sigma = 1.24", StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException("ExplainFlyoutCard missing What/Why/How or live context sections");
                }

                var askBtn = card.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "ExplainAskAiButton")
                    ?? throw new InvalidOperationException("ExplainAskAiButton missing when OnAskAiDeeper is provided");
                askBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitIdle(controller, window);
                if (askedTopic?.TopicId != "hydro.cavitation-number-sigma")
                    throw new InvalidOperationException("Clicking ExplainAskAiButton did not invoke OnAskAiDeeper");

                if (!nextBar.IsVisible || nextBar.ActionButtons.Count != 2 || nextBar.Diagnosis is null)
                    throw new InvalidOperationException("AiNextActionsBar did not render diagnosis and 2 buttons");
                if (!Lab01CopyLint.CheckText("Next actions " + nextBar.Diagnosis).Passed)
                    throw new InvalidOperationException("AiNextActionsBar copy failed LAB lint");

                nextBar.ActionButtons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitIdle(controller, window);
                if (actionClicked != 1)
                    throw new InvalidOperationException("Clicking primary AiNextActionsBar button did not invoke callback");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
