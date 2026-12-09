using Avalonia.Controls;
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
