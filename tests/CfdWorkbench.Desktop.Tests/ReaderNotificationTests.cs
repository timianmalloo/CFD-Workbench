using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Ruling 323 (W4 track E9): a UIA Notification event raised from the window's root provider reaches a listener that holds only
/// the window element (from its HWND, no walk), as a screen reader that has the window and has reached nothing in it. Read OUT of
/// process; each row prints one <c>INFO reader-notification</c> line, the measurement in <c>docs/proof/w4-reader-notification</c>.
/// Registered from <c>--uia-probe</c>.
/// </summary>
public static class ReaderNotificationTests
{
    public static void Run()
    {
        DesktopChecks.Check("UiaOutOfProcess_Notification_ColdWindowListener", () => Spike("window-cold", desktop: false));
        DesktopChecks.Check("UiaOutOfProcess_Notification_DesktopListener", () => Spike("desktop-cold", desktop: true));
        DesktopChecks.Check("UiaOutOfProcess_Notification_PopupMeasure", PopupMeasure);
        DesktopChecks.Check("UiaOutOfProcess_Notification_QuietAfterLiveSameTurn", QuietAfterLiveSameTurn);
        DesktopChecks.Check("LiveRegionNotification_FailedRaiseLoggedOnce", FailedRaiseLoggedOnce);
        DesktopChecks.Check("LiveRegionNotification_JoinedMessagesHaveSentenceBreaks", SentenceBreaks);
    }

    // Ruling 324 (track E10), measured, not gated on the answer: a live text in a Popup. Its top level is the PopupRoot, so the
    // announcer raises from the PopupRoot's root provider. The row prints which HWND the notification came from and whether a cold
    // listener that holds only the main window received it.
    private static void PopupMeasure()
    {
        var text = new TextBlock { Name = "PopupLiveText", Text = "Popup check: before." };
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        var popup = new Popup { Child = new Border { Child = text, Padding = new Avalonia.Thickness(8), Background = Avalonia.Media.Brushes.White } };
        var window = new Window { Width = 800, Height = 600, RequestedThemeVariant = ThemeVariant.Light, Content = new Panel { Children = { popup } } };
        try
        {
            window.Show();
            LiveRegionUiaTests.Settle(window);
            popup.PlacementTarget = window;
            popup.IsOpen = true;
            LiveRegionUiaTests.Settle(window);
            IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("the window has no HWND");
            var popupTop = TopLevel.GetTopLevel(text) ?? throw new InvalidOperationException("the popup's text has no top level");
            IntPtr popupHwnd = popupTop.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            string words = "Popup check " + Guid.NewGuid().ToString("N");
            var (events, _, _) = UiaCurrentStateTests.ListenOutOfProcess(hwnd, () =>
            {
                text.Text = words;
                LiveRegionUiaTests.Settle(window);
            }, () => LiveRegionUiaTests.Settle(window), () =>
            {
                string token = "Barrier" + Guid.NewGuid().ToString("N");
                UiaNotification.Raise(window, token, UiaNotification.Processing.All, "UiaListenBarrier");
                LiveRegionUiaTests.Settle(window);
                return token;
            }, cold: true);
            var heard = events.FirstOrDefault(e => e.EventId == UiaCurrentStateTests.NotificationEventId && e.Name == words);
            Console.WriteLine($"INFO reader-notification\tlistener=popup-cold-main-window\treceived={(heard is not null ? "yes" : "no")}\t" +
                $"popupTopLevel={popupTop.GetType().Name}\tmainHwnd={hwnd.ToInt64()}\tpopupHwnd={popupHwnd.ToInt64()}\t" +
                $"sender={heard?.SenderWindow}\tsenderIsPopup={heard?.SenderWindow == popupHwnd.ToInt64()}\tactivity='{heard?.Activity}'\t" +
                $"notifications={events.Count(e => e.EventId == UiaCurrentStateTests.NotificationEventId)}");
            if (!events.Any(e => e.Name.StartsWith("Barrier", StringComparison.Ordinal)))
                throw new InvalidOperationException("the listener stopped before the barrier, so the measurement is not complete");
        }
        finally
        {
            popup.IsOpen = false;
            window.Close();
        }
    }

    // E10 review finding 2: a live text changed (a ] walk, Polite) and then made quiet and changed again (a nudge, Off) in one
    // dispatcher turn. The announcer's pass runs after both, so it must not speak the quiet words.
    private static void QuietAfterLiveSameTurn()
    {
        var text = new TextBlock { Name = "QuietAfterLiveText", Text = "Quiet check: before." };
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        var window = new Window { Width = 600, Height = 400, RequestedThemeVariant = ThemeVariant.Light, Content = new StackPanel { Children = { text } } };
        try
        {
            window.Show();
            LiveRegionUiaTests.Settle(window);
            IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("the window has no HWND");
            string quiet = "Quiet check nudge " + Guid.NewGuid().ToString("N");
            var (events, _, _) = UiaCurrentStateTests.ListenOutOfProcess(hwnd, () =>
            {
                text.Text = "Quiet check walk " + Guid.NewGuid().ToString("N");
                AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Off);
                text.Text = quiet;
                LiveRegionUiaTests.Settle(window);
            }, () => LiveRegionUiaTests.Settle(window), () =>
            {
                string token = "Barrier" + Guid.NewGuid().ToString("N");
                UiaNotification.Raise(window, token, UiaNotification.Processing.All, "UiaListenBarrier");
                LiveRegionUiaTests.Settle(window);
                return token;
            }, cold: true);
            if (!events.Any(e => e.Name.StartsWith("Barrier", StringComparison.Ordinal)))
                throw new InvalidOperationException("the listener stopped before the barrier, so the check proves nothing");
            if (events.FirstOrDefault(e => e.EventId == UiaCurrentStateTests.NotificationEventId && e.Name == quiet) is { } spoken)
                throw new InvalidOperationException($"the quiet words were spoken: '{spoken.Name}' activity={spoken.Activity}");
        }
        finally
        {
            window.Close();
        }
    }

    // Ruling 324 (track E10): a failed raise is logged once per process, with a stable code, in the app's event log.
    private static void FailedRaiseLoggedOnce()
    {
        int Logged() => ShellEvents.Read().Count(e => e.Code == UiaNotification.FailedCode);
        int before = Logged();
        bool first = UiaNotification.LogIfFailed(new UiaNotification.Raised(unchecked((int)0x80004005), NodeExisted: true), "CfdWorkbench.LiveRegion.Test");
        bool second = UiaNotification.LogIfFailed(null, "CfdWorkbench.LiveRegion.Test");
        bool ok = UiaNotification.LogIfFailed(new UiaNotification.Raised(0, NodeExisted: true), "CfdWorkbench.LiveRegion.Test");
        // A real failure earlier in this process already took the one log line; then this check sees it, and logs nothing more.
        if (Logged() != 1 || second || ok || first == (before == 1))
            throw new InvalidOperationException($"{UiaNotification.FailedCode} logged {Logged()} time(s) (before {before}; first {first}, second {second}, success {ok})");
        var line = ShellEvents.Read().Last(e => e.Code == UiaNotification.FailedCode);
        if (line.Name != "a11y.notification" || line.Outcome != "error" || string.IsNullOrEmpty(line.ExceptionMessage))
            throw new InvalidOperationException($"the log line is {line}");
    }

    // Ruling 324 (track E10): a container's texts joined into one message are separate sentences, so a reader pauses between them.
    private static void SentenceBreaks()
    {
        var panel = new StackPanel { Children = { new TextBlock { Text = "Speed 10 knots" }, new TextBlock { Text = "Angle 2 degrees" }, new TextBlock { Text = "Done." }, new TextBlock { Text = "Next" } } };
        var window = new Window { Width = 400, Height = 300, Content = panel };
        try
        {
            window.Show();
            LiveRegionUiaTests.Settle(window);
            string message = LiveRegionAnnouncer.MessageOf(panel);
            if (message != "Speed 10 knots. Angle 2 degrees. Done. Next")
                throw new InvalidOperationException($"joined message '{message}'");
        }
        finally
        {
            window.Close();
        }
    }

    // One window, one notification from its root provider, one listener that walks nothing: the window element (desktop false) or
    // the desktop root without touching the window (desktop true). The listener stops when it has received the notification.
    private static void Spike(string listener, bool desktop)
    {
        var window = new MainWindow(null) { Width = 1280, Height = 800, RequestedThemeVariant = ThemeVariant.Light };
        try
        {
            window.Show();
            LiveRegionUiaTests.Settle(window);
            IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("MainWindow HWND unavailable");
            string words = "";
            UiaNotification.Raised? raised = null;
            IReadOnlyList<UiaCurrentStateTests.ReadEvent> events = [];
            string failure = "";
            try
            {
                (events, _, _) = UiaCurrentStateTests.ListenOutOfProcess(desktop ? IntPtr.Zero : hwnd, () => { }, () => LiveRegionUiaTests.Settle(window), () =>
                {
                    string token = "Spike" + Guid.NewGuid().ToString("N");
                    words = "Reader notification spike " + token;
                    raised = UiaNotification.Raise(window, words, UiaNotification.Processing.MostRecent);
                    LiveRegionUiaTests.Settle(window);
                    return token;
                }, cold: true);
            }
            catch (Exception exception)
            {
                failure = exception.Message;
            }
            var heard = events.FirstOrDefault(e => e.EventId == UiaCurrentStateTests.NotificationEventId && e.Name == words);
            Console.WriteLine($"INFO reader-notification\tlistener={listener}\treceived={(heard is not null ? "yes" : "no")}\t" +
                $"display='{heard?.Name}'\tkind={heard?.Kind}\tprocessing={heard?.Processing}\tactivity='{heard?.Activity}'\tsender='{heard?.AutomationId}'\t" +
                $"hr=0x{raised?.HResult:X8}\trootNodeBefore={raised?.NodeExisted}\tnotifications={events.Count(e => e.EventId == UiaCurrentStateTests.NotificationEventId)}\t" +
                $"process={System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}\tos={System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}\t" +
                $"senderIsWindowRoot={heard?.SenderWindow == hwnd.ToInt64()}\tforeground={GetForegroundWindow() == hwnd}\t" +
                $"narrator={string.Join(",", System.Diagnostics.Process.GetProcessesByName("Narrator").Select(p => p.Id))}\t{failure}");
            if (failure.Length > 0) throw new InvalidOperationException($"{listener}: {failure}");
            if (heard is null) throw new InvalidOperationException($"{listener}: the notification '{words}' was not received");
            // The sender is the element whose HWND is the window's: its root provider, the one every client that has the window holds.
            if (heard.SenderWindow != hwnd.ToInt64())
                throw new InvalidOperationException($"{listener}: the notification came from HWND {heard.SenderWindow}, not the window's {hwnd}");
        }
        finally
        {
            window.Close();
        }
    }

    // user32.dll: HWND GetForegroundWindow(void) (learn.microsoft.com/windows/win32/api/winuser/nf-winuser-getforegroundwindow).
    [System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetForegroundWindow();
}
