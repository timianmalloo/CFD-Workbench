using System.Runtime.CompilerServices;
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
            foreach (var (hidden, _) in Unheard) Schedule(hidden);   // a card or panel that holds one was shown
        });
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((text, _) =>
        {
            // A live TextBlock's own Text change, while shown, is raised by Avalonia from its peer's node, if a client has reached
            // it (no peer: nobody has, for example a card shown after the reader last walked); a live container's child never is.
            if (IsLive(text))
            {
                if (!Shown(text)) Unheard.AddOrUpdate(text, true);
                else if (ControlAutomationPeer.FromElement(text) is null) Schedule(text);
            }
            else if (LiveContainerOf(text) is { } container)
            {
                if (Shown(container)) Schedule(container);
                else Unheard.AddOrUpdate(container, true);
            }
        });
        Control.LoadedEvent.AddClassHandler<Control>((control, _) =>
        {
            if (IsLive(control) && TopLevel.GetTopLevel(control) is { } top) AnnouncerFor(top);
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

    private static void Schedule(Control control)
    {
        if (!Pending.Contains(control)) Pending.Add(control);
        if (flushQueued) return;
        flushQueued = true;
        // Background runs after layout and after any Loaded-priority focus move, so a text that took focus is not read twice.
        Dispatcher.UIThread.Post(Flush, DispatcherPriority.Background);
    }

    private static void Flush()
    {
        flushQueued = false;
        var due = Pending.ToArray();
        Pending.Clear();
        var shown = due.Where(Shown).ToList();   // one still hidden stays unheard until it is shown
        foreach (var control in shown) Unheard.Remove(control);
        // One announcement per window per pass: a reader reads a live region's text when it handles the event, so two quick
        // changes would read the second twice.
        foreach (var window in shown.Where(c => !c.IsFocused).GroupBy(TopLevel.GetTopLevel))   // a focused text is read by focus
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
