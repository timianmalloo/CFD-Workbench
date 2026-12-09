using Avalonia;
using Avalonia.Input;

namespace CfdWorkbench.Desktop;

/// <summary>
/// FR-019: what a wheel event means in a 2D view (plan, elevation, section). A Windows precision touchpad and a mouse both
/// reach Avalonia as a wheel event, so the rule reads the event itself.
/// <list type="number">
/// <item>Control held is a pinch (Windows sends a precision-touchpad pinch as Ctrl + wheel): zoom.</item>
/// <item>A horizontal delta is a two-finger scroll: pan.</item>
/// <item>A vertical-only delta that is a whole number is a mouse wheel (a notch reports 1.0): zoom. A fractional one is a
/// two-finger scroll (0.25, 1.5): pan.</item>
/// </list>
/// Known cost: a high-resolution free-spinning mouse wheel also reports fractional steps, so it pans and needs Ctrl to zoom.
/// </summary>
public static class WheelIntent
{
    /// <summary>Screen pixels a two-finger scroll pans per unit of wheel delta (the 3D view's value).</summary>
    public const double PanPixelsPerUnit = 20;

    public static bool IsPan(Vector delta, KeyModifiers modifiers)
    {
        if (modifiers.HasFlag(KeyModifiers.Control)) return false;
        if (delta.X != 0) return true;
        return delta.Y != Math.Round(delta.Y);
    }
}
