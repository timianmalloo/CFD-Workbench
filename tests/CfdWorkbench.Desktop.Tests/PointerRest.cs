using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace CfdWorkbench.Desktop.Tests;

internal static class PointerRest
{
    // GUI-AMBIENT-INPUT: a layout can hit-test a stationary mouse. Reset the target's hover
    // through the same routed exit that a real pointer leaving it would raise.
    internal static void EstablishAfterFirstRender(Control target) => SetHover(target, entered: false);

    internal static void SetHover(Control target, bool entered)
    {
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        var root = TopLevel.GetTopLevel(target)
            ?? throw new InvalidOperationException("pointer rest needs an attached test control");
        var center = new Point(target.Bounds.Width / 2, target.Bounds.Height / 2);
        var at = target.TranslatePoint(center, root)
            ?? throw new InvalidOperationException("pointer rest could not locate the test control");
        target.RaiseEvent(new PointerEventArgs(entered ? InputElement.PointerEnteredEvent : InputElement.PointerExitedEvent,
            target, pointer, root, at, 0, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other),
            KeyModifiers.None));
    }
}
