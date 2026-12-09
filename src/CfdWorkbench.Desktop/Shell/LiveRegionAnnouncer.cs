using System.Runtime.CompilerServices;
using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace CfdWorkbench.Desktop.Shell;

/// <summary>
/// Makes every <see cref="AutomationProperties.LiveSettingProperty"/> text reach a screen reader (Ruling 318; proof in
/// <c>docs/proof/w4-live-region-sweep</c>). Avalonia 11.3 on Windows raises UIA LiveRegionChanged only when the Text of a live
/// <see cref="TextBlock"/> changes and only from an automation node a client has already reached (Verified: its
/// <c>AutomationNode.OnPeerPropertyChanged</c>; nodes are made on navigation or focus). So a live text that is shown by
/// <see cref="Visual.IsVisible"/> and a live container whose child text changes raise nothing. This class echoes those two
/// through one announcer per top level: a visible, transparent live <see cref="TextBlock"/> in the overlay layer, which a
/// client reaches like any other element and whose Text change does raise the event.
/// </summary>
public static class LiveRegionAnnouncer
{
    /// <summary>The announcer's name, and so its UIA AutomationId.</summary>
    public const string AnnouncerName = "LiveRegionAnnouncer";

    private static readonly ConditionalWeakTable<TopLevel, TextBlock> Announcers = new();
    private static readonly List<Control> Pending = [];
    private static readonly HashSet<Control> NodeHeard = [];
    private static bool registered, flushQueued;

    /// <summary>Installs the class handlers once per process. <see cref="App.Initialize"/> calls it.</summary>
    public static void Register()
    {
        if (registered) return;
        registered = true;
        Visual.IsVisibleProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            if (e.NewValue is not true) return;
            if (IsLive(control) && !HoldsLiveText(control)) Schedule(control);
            // A live text shown by an ancestor (a busy banner whose text never changes) is a message that appears, as one shown by
            // its own IsVisible is (UiaOutOfProcess_LiveRegion_BusyStatusText, _EvalBusyStatusText; track E7).
            foreach (var live in control.GetVisualDescendants().OfType<Control>())
                if (IsLive(live) && !HoldsLiveText(live) && live.IsVisible) Schedule(live);
            foreach (var (hidden, _) in Unheard) Schedule(hidden);   // a card or panel that holds one was shown
        });
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((text, _) =>
        {
            // A live TextBlock's own Text change, while shown, is raised by Avalonia only from a UIA node a client has reached; a
            // live container's child never is. A peer is not a node: a reader that lists a parent's children makes their peers
            // (UiaOutOfProcess_LiveRegion_GuidedStateText_PeerWithoutNode), so the test is the node; when it cannot be read
            // the text is echoed (read twice is a Minor; never read is a Blocker).
            if (IsLive(text))
            {
                if (!Shown(text)) Unheard.AddOrUpdate(text, true);
                else Schedule(text, nodeListened: NodeListens(text));
            }
            else if (LiveContainerOf(text) is { } container)
            {
                if (Shown(container)) Schedule(container);
                else Unheard.AddOrUpdate(container, true);
            }
        });
        Control.LoadedEvent.AddClassHandler<Control>((control, _) =>
        {
            // Every window gets its announcer when it loads, so a reader that walks the window on open reaches it (a dialog whose
            // first live text arrives later had an announcer no reader had reached; track E7).
            if (control is TopLevel window) AnnouncerFor(window);
            if (IsLive(control) && TopLevel.GetTopLevel(control) is { } top) AnnouncerFor(top);
            // A live text whose words changed while it was detached is read when it is attached again, with or without a
            // visibility change (E6 review Major 5; UiaOutOfProcess_LiveRegion_GuidedStateText_Reattached).
            if (Unheard.TryGetValue(control, out object? unheard) && unheard is not null && Shown(control)) Schedule(control);
        }, handledEventsToo: true);
    }

    /// <summary>The top level's announcer, made on first use (when its first live element loads).</summary>
    public static TextBlock? AnnouncerFor(TopLevel top)
    {
        if (Announcers.TryGetValue(top, out var existing)) return existing;
        if (OverlayLayer.GetOverlayLayer(top) is not { } layer) return null;
        var announcer = new TextBlock
        {
            Name = AnnouncerName,
            Width = 1,
            Height = 1,
            Opacity = 0,
            IsHitTestVisible = false,
            Focusable = false,
        };
        AutomationProperties.SetLiveSetting(announcer, AutomationLiveSetting.Polite);   // live-region: LiveRegionAnnouncer
        layer.Children.Add(announcer);
        Announcers.Add(top, announcer);
        return announcer;
    }

    // A live text whose words changed while it was hidden (its own Text, or a live container's child): read when it is shown.
    private static readonly ConditionalWeakTable<Control, object> Unheard = new();

    // Avalonia.Win32's AutomationNode subscribes to its peer's PropertyChanged when a client first reaches the element, and turns a
    // Name change into LiveRegionChanged (decompiled 11.3.14; measured: the field holds AutomationNode.OnPeerPropertyChanged after
    // a walk; docs/proof/w4-live-region-sweep). The event's backing field is the only place that subscription can be read. If a
    // later Avalonia renames it, the field is null, no node is ever seen, and every text is echoed:
    // UiaOutOfProcess_LiveRegion_StatusText and _FindSentence then fail as read twice.
    private static readonly FieldInfo? PeerPropertyChanged =
        typeof(AutomationPeer).GetField(nameof(AutomationPeer.PropertyChanged), BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>True when the field that shows whether a UIA node listens to a peer can be read on this Avalonia.</summary>
    internal static bool CanSeeNodes => PeerPropertyChanged is not null;

    /// <summary>True only when a UIA node listens to <paramref name="control"/>'s peer, so Avalonia raises its Name changes.</summary>
    internal static bool NodeListens(Control control) =>
        ControlAutomationPeer.FromElement(control) is { } peer
        && PeerPropertyChanged?.GetValue(peer) is Delegate handlers
        && handlers.GetInvocationList().Any(h => h.Target?.GetType().Namespace == "Avalonia.Win32.Automation");

    // Avalonia raised the text's change itself when a node listened at the change and the peer's name is the text now: a name
    // set to the text after it (the status strip) is a Name change too; a fixed explicit name is not.
    private static bool AvaloniaRaised(Control control) =>
        control is TextBlock text && ControlAutomationPeer.FromElement(text)?.GetName() == (text.Text ?? "");

    private static bool Shown(Control control) => control.IsEffectivelyVisible && control.IsAttachedToVisualTree();

    private static bool IsLive(Control control) =>
        AutomationProperties.GetLiveSetting(control) != AutomationLiveSetting.Off && control.Name != AnnouncerName;

    private static bool HoldsLiveText(Control control) => control.GetVisualDescendants().OfType<Control>().Any(IsLive);

    private static Control? LiveContainerOf(TextBlock text)
    {
        foreach (var ancestor in text.GetVisualAncestors())
        {
            if (ancestor is Button) return null;   // a button's label is not the region's message
            // A live container that holds a live text (a message box and its message) is spoken by that text, not twice.
            if (ancestor is Control control && IsLive(control))
                return HoldsLiveText(control) ? null : control;
        }
        return null;
    }

    // nodeListened: the text's own change, seen while a UIA node listened to its peer. Any other reason to read it (shown, a
    // child changed, a change with no node) overrides that, so the text is echoed.
    private static void Schedule(Control control, bool nodeListened = false)
    {
        bool fresh = !Pending.Contains(control);
        if (fresh) Pending.Add(control);
        if (!nodeListened) NodeHeard.Remove(control);
        else if (fresh) NodeHeard.Add(control);
        if (flushQueued) return;
        flushQueued = true;
        // Background runs after layout and after any Loaded-priority focus move, so a text that took focus is not read twice.
        Dispatcher.UIThread.Post(Flush, DispatcherPriority.Background);
    }

    private static void Flush()
    {
        flushQueued = false;
        var due = Pending.ToArray();
        var nodeHeard = NodeHeard.ToHashSet();
        Pending.Clear();
        NodeHeard.Clear();
        var shown = due.Where(Shown).ToList();
        foreach (var control in shown) Unheard.Remove(control);
        // One hidden since it was scheduled (its card hid in the same turn) stays unheard until it is shown
        // (UiaOutOfProcess_LiveRegion_GuidedStateText_HiddenBeforePass).
        foreach (var control in due.Except(shown)) Unheard.AddOrUpdate(control, true);
        // One announcement per window per pass: a reader reads a live region's text when it handles the event, so two quick
        // changes would read the second twice. A focused text is read by focus; one Avalonia raised is read from its own node.
        var echo = shown.Where(c => !c.IsFocused && !(nodeHeard.Contains(c) && AvaloniaRaised(c)));
        foreach (var window in echo.GroupBy(TopLevel.GetTopLevel))
        {
            string message = string.Join(" ", window.Select(MessageOf).Where(m => m.Length > 0).Distinct());
            if (message.Length == 0 || window.Key is not { } top || AnnouncerFor(top) is not { } announcer) continue;
            bool assertive = window.Any(c => AutomationProperties.GetLiveSetting(c) == AutomationLiveSetting.Assertive);
            AutomationProperties.SetLiveSetting(announcer, assertive ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);   // live-region: LiveRegionAnnouncer
            announcer.Text = "";   // the same message twice is still a change
            announcer.Text = message;
        }
    }


    /// <summary>The words a screen reader should hear for <paramref name="control"/>: its own text, else its visible texts.</summary>
    internal static string MessageOf(Control control)
    {
        if (control is TextBlock text) return (text.Inlines?.Text ?? text.Text ?? "").Trim();
        var parts = control.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && !t.GetVisualAncestors().TakeWhile(a => a != control).Any(a => a is Button))
            .Select(t => (t.Inlines?.Text ?? t.Text ?? "").Trim())
            .Where(t => t.Length > 0);
        string joined = string.Join(" ", parts);
        return joined.Length > 0 ? joined : (AutomationProperties.GetName(control) ?? "").Trim();
    }
}
