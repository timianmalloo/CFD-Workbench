using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace CfdWorkbench.Desktop.Shell;

/// <summary>
/// Raises a UIA Notification event (UIA_NotificationEventId 20035) from a window's root provider (Ruling 323, track E9; proof in
/// <c>docs/proof/w4-reader-notification</c>). The root provider is the element every UIA client holds once it has the window, so
/// a screen reader receives the words without having reached any element inside it; Avalonia raises LiveRegionChanged only from
/// an element a client has reached.
/// </summary>
internal static class UiaNotification
{
    /// <summary>NotificationKind, uiautomationcore.h (Windows SDK 10.0.26100; learn.microsoft.com/windows/win32/api/uiautomationcore/ne-uiautomationcore-notificationkind).</summary>
    internal enum Kind { ItemAdded = 0, ItemRemoved = 1, ActionCompleted = 2, ActionAborted = 3, Other = 4 }

    /// <summary>NotificationProcessing, uiautomationcore.h (Windows SDK 10.0.26100; learn.microsoft.com/windows/win32/api/uiautomationcore/ne-uiautomationcore-notificationprocessing).</summary>
    internal enum Processing { ImportantAll = 0, ImportantMostRecent = 1, All = 2, MostRecent = 3, CurrentThenMostRecent = 4 }

    /// <summary>The prefix of a live region's activityId (LiveRegionAnnouncer.ActivityOf adds the region): a newer message of one region supersedes its older one (MostRecent).</summary>
    internal const string LiveRegionActivity = "CfdWorkbench.LiveRegion";

    /// <summary>One raise: the HRESULT UIA returned, and whether the window's root node existed before it (a client had the window).</summary>
    internal readonly record struct Raised(int HResult, bool NodeExisted);

    // HRESULT UiaRaiseNotificationEvent(IRawElementProviderSimple* provider, NotificationKind notificationKind,
    //     NotificationProcessing notificationProcessing, BSTR displayString, BSTR activityId);
    // uiautomationcoreapi.h, UIAutomationCore.dll, Windows 10 1709+
    // (learn.microsoft.com/windows/win32/api/uiautomationcoreapi/nf-uiautomationcoreapi-uiaraisenotificationevent).
    // Every argument is blittable (the enums are 32-bit ints, the BSTRs are made and freed here), so no marshalling code is needed.
    [DllImport("UIAutomationCore.dll", ExactSpelling = true)]
    private static extern int UiaRaiseNotificationEvent(IntPtr provider, Kind notificationKind, Processing notificationProcessing,
        IntPtr displayString, IntPtr activityId);

    // IID_IRawElementProviderSimple, uiautomationcore.h.
    private static readonly Guid IidRawElementProviderSimple = new("D6DD68D1-86FD-4332-8666-9ABEDEA2D24C");

    // Avalonia.Win32.Automation 11.3.14 (read by reflection, track E9): AutomationNode is a [GeneratedComClass]; the window's root
    // node is AutomationNode.GetOrCreate(the window's peer), kept in s_nodes. A later Avalonia that renames them makes Raise return
    // null, and UiaOutOfProcess_LiveRegion_Cold_* fail as silent.
    private static readonly Type? NodeType = Type.GetType("Avalonia.Win32.Automation.AutomationNode, Avalonia.Win32.Automation");
    private static readonly MethodInfo? GetOrCreate = NodeType?.GetMethod("GetOrCreate",
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(AutomationPeer)]);
    private static readonly FieldInfo? Nodes = NodeType?.GetField("s_nodes", BindingFlags.Static | BindingFlags.NonPublic);
    private static readonly StrategyBasedComWrappers Wrappers = new();

    /// <summary>
    /// Raises <paramref name="text"/> as a Notification event from <paramref name="top"/>'s root provider. Null when this is not
    /// Windows or the root node cannot be found.
    /// </summary>
    internal static Raised? Raise(TopLevel top, string text, Processing processing, string activityId = LiveRegionActivity)
    {
        if (!OperatingSystem.IsWindows() || GetOrCreate is null) return null;
        var peer = ControlAutomationPeer.CreatePeerForElement(top);
        bool existed = NodeExists(peer);
        if (GetOrCreate.Invoke(null, [peer]) is not { } node) return null;
        IntPtr unknown = Wrappers.GetOrCreateComInterfaceForObject(node, CreateComInterfaceFlags.None);
        try
        {
            int qi = Marshal.QueryInterface(unknown, in IidRawElementProviderSimple, out IntPtr provider);
            if (qi < 0) return new Raised(qi, existed);
            IntPtr display = Marshal.StringToBSTR(text), activity = Marshal.StringToBSTR(activityId);
            try
            {
                return new Raised(UiaRaiseNotificationEvent(provider, Kind.Other, processing, display, activity), existed);
            }
            finally
            {
                Marshal.FreeBSTR(display);
                Marshal.FreeBSTR(activity);
                Marshal.Release(provider);
            }
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    /// <summary>The stable code of a raise that failed, in the app's event log (<see cref="ShellEvents"/>).</summary>
    internal const string FailedCode = "A11Y-NOTIFY-FAILED";

    private static int failureLogged;

    /// <summary>
    /// Logs <paramref name="raised"/> once per process when it failed: null (not Windows, or a reflection lookup of the window's
    /// root node found nothing, so a later Avalonia renamed it) or a failing HRESULT. True when this call logged it. A reader then
    /// hears no live text that Avalonia does not raise itself, and the code is the runtime signal (Ruling 324).
    /// </summary>
    internal static bool LogIfFailed(Raised? raised, string activityId)
    {
        if (raised is { HResult: >= 0 } || Interlocked.Exchange(ref failureLogged, 1) == 1) return false;
        ShellEvents.Record("a11y.notification", "error", 0, "live-region", code: FailedCode, trigger: activityId,
            exceptionMessage: raised is { } failed ? $"UiaRaiseNotificationEvent HRESULT 0x{failed.HResult:X8}"
                : "the window's root UIA node was not found (Avalonia.Win32.Automation's AutomationNode)");
        return true;
    }

    private static bool NodeExists(AutomationPeer peer)
    {
        if (Nodes?.GetValue(null) is not { } table) return false;
        object?[] args = [peer, null];
        return table.GetType().GetMethod("TryGetValue")?.Invoke(table, args) is true;
    }
}
