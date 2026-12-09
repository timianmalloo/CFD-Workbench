using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-019 (Ruling 310 D2): in each 2D view (plan, elevation, section) a two-finger scroll pans, a pinch zooms and a mouse wheel
/// still zooms.
///
/// THE RULE, written before the checks (WheelIntent.Classify is its one implementation). A Windows precision touchpad and a
/// mouse both reach Avalonia as a wheel event. Three things tell them apart:
///   1. Control held: a pinch. Windows delivers a precision-touchpad pinch as Ctrl + wheel, and Ctrl + wheel is zoom for a mouse
///      too. Zoom, whatever the delta.
///   2. A horizontal delta (X != 0): a two-finger scroll. A mouse notch has none. Pan.
///   3. A vertical-only delta: a mouse notch is a whole number of notches (Delta.Y = 120 / 120 = 1.0, 2.0, ...), and a
///      two-finger scroll reports the fractional steps between them (0.25, 0.4, 1.5). Whole: zoom. Fractional: pan.
/// The cost, recorded as a decision request: a free-spinning high-resolution mouse wheel also reports fractional steps, so on
/// it a vertical scroll pans and Ctrl + wheel zooms. Panning is by <see cref="WheelIntent.PanPixelsPerUnit"/> screen pixels per
/// unit of delta. The 3D view keeps its own rule (View3d.IsTrackpadPan: only a horizontal delta pans) and is not in FR-019.
///
/// Each check raises the same events through the view and reads the camera: a wheel notch, a fractional delta, a horizontal
/// delta and a pinch (Ctrl + fractional).
/// </summary>
internal static class TrackpadWheelTests
{
    public static void Run()
    {
        DesktopChecks.Check("Trackpad_PlanCanvas_TwoFingerScrollPans_PinchZooms_WheelNotchZooms", PlanCanvasRule);
        DesktopChecks.Check("Trackpad_ElevationView_TwoFingerScrollPans_PinchZooms_WheelNotchZooms", ElevationRule);
        DesktopChecks.Check("Trackpad_SectionCanvas_TwoFingerScrollPans_PinchZooms_WheelNotchZooms", SectionRule);
    }

    private readonly record struct View(double Zoom, object Pan);

    private static void PlanCanvasRule()
    {
        using var controller = new WorkbenchController();
        DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(30));
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            var canvas = host.ModelView.FindControl<PlanCanvas>("PlanCanvas")!;
            AssertRule("PlanCanvas", () => { var c = controller.PlanCamera; return new View(c.PixelsPerMeter, (c.PanSpanPixels, c.PanAftPixels)); },
                (delta, modifiers) => Wheel(canvas, window, delta, modifiers));
        }
        finally { window.Close(); }
    }

    private static void ElevationRule()
    {
        using var controller = new WorkbenchController();
        DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(30));
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1484, Height = 1000 };
        try
        {
            window.Show();
            host.RefreshPanes();
            controller.Layout = ViewLayout.Four;
            Settle(window);
            var front = host.ModelView.FindControl<ElevationView>("FrontElevation")!;
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (front.Camera is null && deadline.Elapsed.TotalSeconds < 30) { Dispatcher.UIThread.RunJobs(); Thread.Yield(); }
            if (front.Camera is null) throw new InvalidOperationException("the front elevation never got a camera");
            AssertRule("ElevationView", () => { var c = front.Camera!.Value; return new View(c.Distance, c.Target); },
                (delta, modifiers) => Wheel(front, window, delta, modifiers));
        }
        finally { window.Close(); }
    }

    private static void SectionRule()
    {
        using var controller = new WorkbenchController();
        DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(30));
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            DesktopChecks.PumpToCompletion(controller.EnterSectionAsync(0, EntryOrigin.Properties), "enter section", TimeSpan.FromSeconds(15));
            host.RefreshPanes();
            Settle(window);
            var canvas = host.ModelView.SectionModeEditor.ModeCanvas;
            AssertRule("SectionCanvas", () =>
            {
                double left = canvas.ScreenToModel(new Point(0, 0)).X, right = canvas.ScreenToModel(new Point(canvas.Bounds.Width, 0)).X;
                return new View(right - left, (left, canvas.ScreenToModel(new Point(0, 0)).Y));
            }, (delta, modifiers) => Wheel(canvas, window, delta, modifiers));
        }
        finally { window.Close(); }
    }

    private static void AssertRule(string view, Func<View> read, Action<Vector, KeyModifiers> wheel)
    {
        View Step(string what, Vector delta, KeyModifiers modifiers = KeyModifiers.None)
        {
            var before = read();
            wheel(delta, modifiers);
            var after = read();
            Console.WriteLine($"INFO {view} {what}: zoom {before.Zoom:G6} -> {after.Zoom:G6}, pan {before.Pan} -> {after.Pan}");
            double zoomed = Math.Abs(after.Zoom - before.Zoom) <= 1e-9 * Math.Abs(before.Zoom) ? 0 : after.Zoom - before.Zoom;
            return before with { Zoom = zoomed, Pan = Equals(before.Pan, after.Pan) ? "same" : "moved" };
        }
        void Zooms(string what, View step)
        {
            if (step.Zoom == 0) throw new InvalidOperationException($"{view}: {what} did not zoom");
        }
        void Pans(string what, View step)
        {
            if (step.Zoom != 0) throw new InvalidOperationException($"{view}: {what} zoomed ({step.Zoom:G6}) instead of panning");
            if (!Equals(step.Pan, "moved")) throw new InvalidOperationException($"{view}: {what} did not pan");
        }
        Zooms("a wheel notch (0, 1)", Step("notch", new Vector(0, 1)));
        Zooms("a wheel notch the other way (0, -1)", Step("notch back", new Vector(0, -1)));
        Zooms("a two-notch step (0, 2)", Step("two notches", new Vector(0, 2)));
        Pans("a fractional vertical delta (0, 0.25): a two-finger scroll", Step("fractional", new Vector(0, 0.25)));
        Pans("a fractional vertical delta (0, 1.5)", Step("fractional 1.5", new Vector(0, 1.5)));
        Pans("a horizontal delta (0.5, 0)", Step("horizontal", new Vector(0.5, 0)));
        Zooms("a pinch (Ctrl + (0, 0.25))", Step("pinch", new Vector(0, 0.25), KeyModifiers.Control));
    }

    private static void Wheel(Control target, Window window, Vector delta, KeyModifiers modifiers)
    {
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        target.RaiseEvent(new PointerWheelEventArgs(target, pointer, window, at, 1, new PointerPointProperties(), modifiers, delta));
        Settle(window);
    }

    private static void Settle(Window window)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
