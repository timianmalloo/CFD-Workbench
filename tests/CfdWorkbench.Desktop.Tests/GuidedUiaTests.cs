using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// W4 track E3, read OUT of process through the <c>--uia-read-probe</c> rail (<see cref="UiaCurrentStateTests"/>): the Assistant
/// toggle's state (the ux-accessibility condition before E's join) and the control the guided "Open" actions focus. Registered from
/// <c>--uia-probe</c> after the rail's own checks; select with <c>CFD_TEST_ONLY=UiaOutOfProcess_Guided</c>.
/// </summary>
public static class GuidedUiaTests
{
    public static void Run()
    {
        DesktopChecks.Check("UiaOutOfProcess_GuidedAssistantToggle_ReportsOffThenOn", AssistantToggle);
        DesktopChecks.Check("UiaOutOfProcess_GuidedOpenManually_FocusesNamedPropertiesControl", OpenManuallyFocus);
        DesktopChecks.Check("UiaOutOfProcess_GuidedAskAnswer_ReachesScreenReader", () => AskReachesScreenReader("qa-grounded.json", "AskAnswerText"));
        DesktopChecks.Check("UiaOutOfProcess_GuidedWithheldNotice_ReachesScreenReader", () => AskReachesScreenReader("qa-ungrounded.json", "AskWithheldText"));
        GuidedCfdCheckUiaTests.Run();
    }

    // The ux-accessibility Major left open by E3: the Ask answer and the withheld notice carry LiveSetting="Polite", but nothing
    // showed that Avalonia raises a UIA event for them on Windows. Another process subscribes to LiveRegionChanged and Notification
    // on the window, the real Ask flow runs (consent, Send, the loopback reply), and the check prints what that process received.
    // It passes when the text reaches a screen reader out of process: a LiveRegionChanged from the element, or keyboard focus on it.
    private static void AskReachesScreenReader(string fixture, string target) => GuidedDesktopStoryTests.WithRig(GuidedDesktopStoryTests.Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("AskTab");
        IntPtr hwnd = rig.Window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("the rig window has no HWND");
        Read(rig.Window, hwnd);   // the peers exist before the listener subscribes, as they do for a running screen reader
        var (events, subscriptions, readerPid) = UiaCurrentStateTests.ListenOutOfProcess(hwnd, () =>
        {
            // The positive control's source: the Assistant toggle goes Off and On (ToggleState, read out of process above).
            rig.Host.ModelView.ToggleGuidedSidebar();
            rig.Settle();
            rig.Host.ModelView.ToggleGuidedSidebar();
            rig.Settle();
            rig.SelectTab("AskTab");
            rig.Ask("Why is my takeoff speed what it is?", fixture);
            rig.Send();
        }, rig.Settle);
        Require(readerPid != Environment.ProcessId, "the UIA listener ran in the app's own process");
        Console.WriteLine($"INFO uia-listen {target}: subscriptions [{string.Join("; ", subscriptions.Select(s => s.Replace('\t', ' ')))}], " +
            $"events [{string.Join("; ", events.Select(e => $"{e.EventId} {e.AutomationId} '{e.Name}'"))}]");
        Require(subscriptions.All(s => s.EndsWith("0x00000000", StringComparison.Ordinal)), "a UIA subscription failed");
        Require(events.Any(e => e.EventId is UiaCurrentStateTests.NamePropertyId or UiaCurrentStateTests.ToggleStatePropertyId),
            "the listener heard no Name or ToggleState change at all (the positive control), so it cannot judge the live region");
        var nodes = Read(rig.Window, hwnd);
        var focused = nodes.Where(n => n.HasKeyboardFocus).Select(n => n.AutomationId).ToArray();
        Console.WriteLine($"INFO uia-listen {target}: keyboard focus on [{string.Join(", ", focused)}]");
        bool announced = events.Any(e => e.EventId == UiaCurrentStateTests.LiveRegionChangedEventId && e.AutomationId == target);
        Require(announced || focused.Contains(target),
            $"out of process, {target} raised no LiveRegionChanged and does not hold keyboard focus (focus on [{string.Join(", ", focused)}])");
        var node = nodes.FirstOrDefault(n => n.AutomationId == target) ?? throw new InvalidOperationException($"{target} is not in the UIA tree");
        Require(node.Name.Length > 0, $"out of process, {target} has no name for a screen reader to read");
    });

    private static void AssistantToggle() => WithWindow(null, (hwnd, window, host) =>
    {
        host.Controller.EnterCad();
        RequireToggle(Read(window, hwnd), "NavCadAssistantButton", "Off");
        host.ModelView.ToggleGuidedSidebar();
        RequireToggle(Read(window, hwnd), "NavCadAssistantButton", "On");
        host.ModelView.ToggleGuidedSidebar();
        RequireToggle(Read(window, hwnd), "NavCadAssistantButton", "Off");
    });

    // "Open manually" and the card's "Open control" share one path: reveal the step's area, then focus its named control.
    private static void OpenManuallyFocus() => WithWindow(GuidedDesktopStoryTests.SharpTip(), (hwnd, window, host) =>
    {
        host.Controller.EnterCad();
        host.ModelView.ToggleGuidedSidebar();
        Settle(window);
        var sidebar = host.ModelView.GuidedSidebar;
        Need<TabControl>(sidebar, "GuidedTabs").SelectedItem = Need<TabItem>(sidebar, "GuideTab");
        Settle(window);
        Need<Button>(sidebar, "OpenManually_tip-round-flat").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PropertiesViewTests.WaitIdle(host.Controller, window);
        var nodes = Read(window, hwnd);
        var focused = nodes.Where(n => n.HasKeyboardFocus).Select(n => n.AutomationId).ToArray();
        Require(focused.Contains("TipCornerShapeControl"),
            $"out of process, keyboard focus is on [{string.Join(", ", focused)}], not TipCornerShapeControl");
    });

    private static IReadOnlyList<UiaCurrentStateTests.ReadNode> Read(Window window, IntPtr hwnd)
    {
        Settle(window);
        var (nodes, readerPid) = UiaCurrentStateTests.ReadOutOfProcess(hwnd);
        Require(readerPid != Environment.ProcessId, "the UIA reader ran in the app's own process");
        return nodes;
    }

    private static void RequireToggle(IReadOnlyList<UiaCurrentStateTests.ReadNode> nodes, string automationId, string expected)
    {
        var node = nodes.FirstOrDefault(n => n.AutomationId == automationId)
            ?? throw new InvalidOperationException($"{automationId} is not in the UIA tree ({nodes.Count} elements)");
        Require(node.ToggleState == expected, $"out of process, {automationId} reports toggle state '{node.ToggleState}', not '{expected}'");
        Require(node.ProcessId == Environment.ProcessId, $"{automationId} belongs to process {node.ProcessId}, not the app");
    }

    private static void WithWindow(byte[]? foil, Action<IntPtr, Window, ShellHost> body)
    {
        var window = new MainWindow(null) { Width = 1280, Height = 800, RequestedThemeVariant = ThemeVariant.Light };
        try
        {
            window.Show();
            Settle(window);
            IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("MainWindow HWND unavailable");
            var host = (ShellHost)window.Content!;
            var open = foil is null ? host.Controller.OpenExampleAsync() : host.Controller.OpenFoilAsync(foil, "Guided sharp tip");
            DesktopChecks.PumpToCompletion(open, "open the foil", TimeSpan.FromSeconds(30));
            Settle(window);
            body(hwnd, window, host);
        }
        finally
        {
            window.Close();
        }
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
