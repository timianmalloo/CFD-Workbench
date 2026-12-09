using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// W6 track R2, read OUT of process through the <c>--uia-read-probe</c> rail (<see cref="UiaCurrentStateTests"/>): FR-038's CFD check
/// sets no LiveSetting, so its states reach a screen reader by focus (Ruling 318). This proves it from another process: Cancel
/// holds keyboard focus while the check runs, and the status line holds it, with its text as the name, when the check ends.
/// Registered from <c>--uia-probe</c> by <see cref="GuidedUiaTests"/>; select with <c>CFD_TEST_ONLY=UiaOutOfProcess_GuidedCfdCheck</c>.
/// </summary>
public static class GuidedCfdCheckUiaTests
{
    public static void Run() =>
        DesktopChecks.Check("UiaOutOfProcess_GuidedCfdCheck_RunningAndDone_ReachScreenReaderByFocus", RunningAndDone);

    private static void RunningAndDone()
    {
        var window = new MainWindow(null) { Width = 1280, Height = 800, RequestedThemeVariant = ThemeVariant.Light };
        try
        {
            window.Show();
            Settle(window);
            IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("MainWindow HWND unavailable");
            var host = (ShellHost)window.Content!;
            DesktopChecks.PumpToCompletion(host.Controller.OpenExampleAsync(), "open the example", TimeSpan.FromSeconds(30));
            host.Controller.EnterCad();
            host.ModelView.ToggleGuidedSidebar();
            Settle(window);
            var sidebar = host.ModelView.GuidedSidebar;
            Need<TabControl>(sidebar, "GuidedTabs").SelectedItem = Need<TabItem>(sidebar, "GuideTab");
            var substrate = new GatedStagingSubstrate();
            host.Controller.CfdSubstrateFactory = new StubSubstrateFactory(substrate);
            sidebar.Refresh();
            Settle(window);

            var button = Need<Button>(sidebar, "CfdCheckButton");
            button.Focus();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            DesktopChecks.PumpToCompletion(substrate.Entered.Task, "the check reaches its first solver step", TimeSpan.FromSeconds(30));
            var running = Focused(window, hwnd, "CfdCheckCancelButton");
            Require(running.Name == GuidedCopy.CfdCheckCancelName, $"out of process, Cancel reads '{running.Name}'");

            substrate.Release.SetResult();
            DesktopChecks.PumpToCompletion(sidebar.PendingCfdCheck ?? Task.CompletedTask, "the check ends", TimeSpan.FromSeconds(30));
            var done = Focused(window, hwnd, "CfdCheckStatusText");
            string shown = Need<TextBlock>(sidebar, "CfdCheckStatusText").Text ?? "";
            Require(shown.StartsWith("CFD check ", StringComparison.Ordinal) && done.Name == shown,
                $"out of process, the status line reads '{done.Name}', the screen shows '{shown}'");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// Track E8 (Ruling 321): the check is started and held at its first solver step, then <paramref name="body"/> runs with the
    /// window, the sidebar and an action that lets the check end and waits for it. Used by the live-region row for the case
    /// where focus left the CFD step while the check ran.
    /// </summary>
    internal static void WithCheckRunning(Action<Window, GuidedAssistantSidebar, Action> body)
    {
        var window = new MainWindow(null) { Width = 1280, Height = 800, RequestedThemeVariant = ThemeVariant.Light };
        try
        {
            window.Show();
            Settle(window);
            var host = (ShellHost)window.Content!;
            DesktopChecks.PumpToCompletion(host.Controller.OpenExampleAsync(), "open the example", TimeSpan.FromSeconds(30));
            host.Controller.EnterCad();
            host.ModelView.ToggleGuidedSidebar();
            Settle(window);
            var sidebar = host.ModelView.GuidedSidebar;
            Need<TabControl>(sidebar, "GuidedTabs").SelectedItem = Need<TabItem>(sidebar, "GuideTab");
            var substrate = new GatedStagingSubstrate();
            host.Controller.CfdSubstrateFactory = new StubSubstrateFactory(substrate);
            sidebar.Refresh();
            Settle(window);
            var button = Need<Button>(sidebar, "CfdCheckButton");
            button.Focus();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            DesktopChecks.PumpToCompletion(substrate.Entered.Task, "the check reaches its first solver step", TimeSpan.FromSeconds(30));
            Settle(window);
            body(window, sidebar, () =>
            {
                substrate.Release.SetResult();
                DesktopChecks.PumpToCompletion(sidebar.PendingCfdCheck ?? Task.CompletedTask, "the check ends", TimeSpan.FromSeconds(30));
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Reads the tree from another process and requires keyboard focus on <paramref name="automationId"/>.</summary>
    private static UiaCurrentStateTests.ReadNode Focused(Window window, IntPtr hwnd, string automationId)
    {
        Settle(window);
        var (nodes, readerPid) = UiaCurrentStateTests.ReadOutOfProcess(hwnd);
        Require(readerPid != Environment.ProcessId, "the UIA reader ran in the app's own process");
        var focused = nodes.Where(n => n.HasKeyboardFocus).Select(n => n.AutomationId).ToArray();
        Console.WriteLine($"INFO uia-cfd-check {automationId}: keyboard focus on [{string.Join(", ", focused)}]");
        Require(focused.Contains(automationId), $"out of process, keyboard focus is on [{string.Join(", ", focused)}], not {automationId}");
        return nodes.First(n => n.AutomationId == automationId);
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Thread.Sleep(20);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
