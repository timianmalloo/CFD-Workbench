using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// A navbar button that opens and closes a panel and tells assistive technology whether the panel is open (WCAG 4.1.2; the
/// ux-accessibility review of the guided sidebar). It styles as a <see cref="Button"/>, so the navbar's <c>Button.navbar</c> rules
/// apply unchanged, and its automation peer adds the UIA Toggle pattern on top of Invoke.
/// </summary>
public sealed class NavToggleButton : Button
{
    public static readonly StyledProperty<bool> IsOnProperty = AvaloniaProperty.Register<NavToggleButton, bool>(nameof(IsOn));

    static NavToggleButton()
    {
        IsOnProperty.Changed.AddClassHandler<NavToggleButton>((button, change) =>
        {
            button.Classes.Set("active", button.IsOn);
            if (ControlAutomationPeer.FromElement(button) is Peer peer)
                peer.RaiseToggleStateChanged((bool)change.OldValue! ? ToggleState.On : ToggleState.Off, button.IsOn ? ToggleState.On : ToggleState.Off);
        });
    }

    /// <summary>Whether the panel this button controls is open.</summary>
    public bool IsOn
    {
        get => GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(NavToggleButton owner) : ButtonAutomationPeer(owner), IToggleProvider
    {
        public ToggleState ToggleState => owner.IsOn ? ToggleState.On : ToggleState.Off;

        public void Toggle()
        {
            if (owner.IsEnabled) owner.OnClick();
        }

        public void RaiseToggleStateChanged(ToggleState oldState, ToggleState newState) =>
            RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, oldState, newState);
    }
}
