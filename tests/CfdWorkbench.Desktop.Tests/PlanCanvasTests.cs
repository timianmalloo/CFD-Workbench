using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Tests;

public static partial class PlanCanvasTests
{
    public static void Run()
    {
        RunComb();
        RunCombView();
        RunStations();
        DesktopChecks.Check("RebuildPopover_CrossingDisablesRebuildWithReason", () =>
        {
            string source = File.ReadAllText("docs/examples/foildsl/foil-basic.foil");
            string line = source.Split('\n').Single(item => item.TrimStart().StartsWith("trailing cv {", StringComparison.Ordinal));
            string changed = System.Text.RegularExpressions.Regex.Replace(line, @"points \[(.*?)\] \}", match =>
            {
                int index = 0;
                string points = System.Text.RegularExpressions.Regex.Replace(match.Groups[1].Value, @"\(([^,]+), ([^)]+)\)", point =>
                    $"({point.Groups[1].Value}, {(index++ is 0 or 1 or 6 ? "0.25" : "0.01")})");
                return $"points [{points}] }}";
            });
            // The Core crossing fixture (PointVerbTests.ThinTrailingDip) with its IDs materialised, so it opens certified.
            byte[] bytes = FoilSource.MaterializeIds(FoilSource.Parse(
                System.Text.Encoding.UTF8.GetBytes(source.Replace(line, changed, StringComparison.Ordinal))));
            using var fixture = new PlanFixture(source: bytes);
            string before = fixture.Controller.AcceptedSource;
            fixture.Host.ModelView.BeginRebuild("trailing", fixture.Canvas);
            var panel = fixture.Host.ModelView.RebuildPanel;
            if (panel.Preview?.Refusal is not { } reason || !reason.Contains("would cross", StringComparison.Ordinal) ||
                panel.FindControl<Button>("ApplyButton")!.IsEnabled)
                throw new Exception("Crossing preview did not disable Rebuild with its reason");
            panel.ApplyAsync().GetAwaiter().GetResult();
            if (fixture.Controller.AcceptedSource != before) throw new Exception("Crossing preview changed accepted source");
        });
        DesktopChecks.Check("RebuildPopover_Close_OneEventWithOutcome", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            ShellEvents.Clear();
            fixture.Host.ModelView.BeginRebuild("trailing", fixture.Canvas);
            fixture.Host.ModelView.RebuildPanel.Close(false);
            fixture.Host.ModelView.RebuildPanel.Close(false);
            var close = ShellEvents.Read().Where(item => item.Name == "rebuild.close").ToArray();
            if (close.Length != 1 || close[0].Outcome != "cancelled" || close[0].PointsAfter != 10)
                throw new Exception("Popover close did not emit one outcome with the count");
        });
        DesktopChecks.Check("EditMenu_AddPoint_TypedPositionAddsSelectsNew", () =>
        {
            using var fixture = new PlanFixture(newFoil: true);
            var selected = fixture.Controller.Planform!.Trailing.Points[1];
            fixture.Canvas.SelectPoint(new PointRef(selected.Curve, selected.Id), false, false);
            fixture.Host.RunCommand("point.add").GetAwaiter().GetResult();
            fixture.Settle();
            dynamic area = fixture.Host.ModelView;
            if (!area.AddPointInput.IsVisible) throw new Exception("Add position field did not open");
            area.AddPointInput.Text = "250";
            Task applied = area.ApplyAddPointAsync();
            for (int attempt = 0; attempt < 400 && !applied.IsCompleted; attempt++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            applied.GetAwaiter().GetResult();
            fixture.WaitGesture();
            if (fixture.Controller.Planform!.Trailing.Points.Count != 5 ||
                fixture.Controller.Selection is not Selection.Points { Items.Count: 1 } points ||
                fixture.Controller.Planform.Trailing.Points.All(point => point.Id != points.Items[0].VertexId ||
                    Math.Abs(point.SpanMeters - 0.25) > 0.001))
                throw new Exception("Typed position did not add and select the new point");
        });

        DesktopChecks.Check("EditMenu_PointVerbs_EnabledStateAndReasonPerSelection", () =>
        {
            using var fixture = new PlanFixture(newFoil: true);
            dynamic host = fixture.Host;
            var point = fixture.Controller.Planform!.Trailing.Points[1];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            if (!fixture.Host.CanRun("point.add") || !fixture.Host.CanRun("point.rebuild") ||
                fixture.Host.CanRun("point.remove") ||
                host.PointCommandReason("point.remove") != "A curve needs at least 4 points.")
                throw new Exception("Four-point selection has wrong verb enablement or floor reason");
            fixture.Controller.Select(new Selection.Points([
                new PointRef("trailing", fixture.Controller.Planform.Trailing.Points[1].Id),
                new PointRef("trailing", fixture.Controller.Planform.Trailing.Points[2].Id)]));
            if (fixture.Host.CanRun("point.remove") ||
                host.PointCommandReason("point.remove") != "Remove points one at a time, so each change is measured.")
                throw new Exception("Multi-selection did not name the one-at-a-time rule");
            // §3.6: the verbs' ceiling is 16 whatever the file version, so a 10-point 4.0 rail still takes Add.
            using var ten = new PlanFixture(tenPoint: true);
            var tenth = ten.Controller.Planform!.Trailing.Points[5];
            ten.Canvas.SelectPoint(new PointRef(tenth.Curve, tenth.Id), false, false);
            ten.Canvas.OpenOutlineMenu("trailing", 0.45);
            bool outline = ten.Canvas.ContextMenu?.Items.OfType<MenuItem>().First().IsEnabled == true;
            ten.Canvas.ContextMenu?.Close();
            if (!ten.Host.CanRun("point.add") || !outline)
                throw new Exception($"Add point disabled on a 10-point rail: Edit {ten.Host.CanRun("point.add")}, outline {outline}");
        });

        DesktopChecks.Check("PlanCanvas_BackspaceAtFloor_WarningCopyNothingChanged", () =>
        {
            using var fixture = new PlanFixture(newFoil: true);
            var point = fixture.Controller.Planform!.Trailing.Points[1];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            string before = fixture.Controller.AcceptedSource;
            fixture.Settle();
            // §11 state table: the refused point keeps its selection with a dashed warning-viewport ring, r 17.
            (byte R, byte G, byte B)[] Ring() => Enumerable.Range(0, 48).Select(step => fixture.RgbNear(point,
                (int)Math.Round(17 * Math.Cos(step * Math.PI / 24)), (int)Math.Round(17 * Math.Sin(step * Math.PI / 24)))).ToArray();
            var ringBefore = Ring();
            bool handled = fixture.KeyDown(Key.Back);
            fixture.WaitGesture();
            if (!handled || !fixture.Controller.Status.Contains("A curve needs at least 4 points.", StringComparison.Ordinal) ||
                fixture.Controller.AcceptedSource != before || fixture.Controller.StatusKind != ReportKind.Warning)
                throw new Exception("Backspace at floor did not retain source and show the reason as a warning");
            fixture.Settle();
            var warning = ((ISolidColorBrush)fixture.Canvas.WarningBrush!).Color;
            int warned = Ring().Zip(ringBefore).Count(pair => pair.First != pair.Second &&
                Math.Abs(pair.First.R - warning.R) + Math.Abs(pair.First.G - warning.G) + Math.Abs(pair.First.B - warning.B) < 90);
            if (warned < 6) throw new Exception($"Refused point has no dashed warning ring: {warned} of 48 ring samples in the warning colour");
        });

        DesktopChecks.Check("PlanCanvas_BackspaceWithSeveralSelected_OneAtATimeCopy", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var controls = fixture.Controller.Planform!.Trailing.Points.Where(item => item.Role == PointRole.Control).Take(2).ToArray();
            fixture.Controller.Select(new Selection.Points(controls.Select(point => new PointRef(point.Curve, point.Id)).ToArray()));
            string before = fixture.Controller.AcceptedSource;
            if (!fixture.KeyDown(Key.Back) || fixture.Controller.Status != "Remove points one at a time, so each change is measured." ||
                fixture.Controller.AcceptedSource != before)
                throw new Exception("Multi-selection did not refuse one-at-a-time removal");
        });

        DesktopChecks.Check("PlanCanvas_DoubleClickOnOutline_AddsPointSelectsAndFocusesIt", () =>
        {
            using var fixture = new PlanFixture(newFoil: true);
            dynamic canvas = fixture.Canvas;
            var curve = fixture.Controller.Planform!.Trailing;
            var sample = curve.Samples.OrderBy(sample => Math.Abs(sample.SpanMeters / fixture.Controller.Planform!.HalfSpanMeters - 0.5)).First();
            Point at = canvas.OutlineScreenPoint(sample, false);
            if (fixture.Canvas.HitTestPoint(at) is not null) throw new Exception("Chosen outline spot overlaps a point glyph");
            fixture.DoubleClickAt(at);
            fixture.WaitGesture();
            fixture.Settle();
            if (fixture.Controller.Planform!.Trailing.Points.Count != 5 ||
                fixture.Controller.Selection is not Selection.Points { Items.Count: 1 } selected ||
                fixture.Canvas.FocusedTarget != selected.Items[0])
                throw new Exception("Double-click on the curve did not add, select, and focus its new point");
        });

        DesktopChecks.Check("PlanCanvas_DoubleClickOnPortHalf_StatusSaysStarboard", () =>
        {
            using var fixture = new PlanFixture(newFoil: true);
            dynamic canvas = fixture.Canvas;
            var sample = fixture.Controller.Planform!.Trailing.Samples[fixture.Controller.Planform.Trailing.Samples.Count / 2];
            string before = fixture.Controller.AcceptedSource;
            fixture.DoubleClickAt(canvas.OutlineScreenPoint(sample, true));
            if (fixture.Controller.AcceptedSource != before ||
                fixture.Controller.Status != "Add points on the starboard half, where the points are.")
                throw new Exception("Port double-click changed the foil or omitted the starboard reason");
        });

        DesktopChecks.Check("PlanCanvas_DoubleClickOnPolygonLeg_NoAdd", () =>
        {
            using var fixture = new PlanFixture(newFoil: true, width: 1364);
            var curve = fixture.Controller.Planform!.Trailing;
            var a = fixture.Canvas.ScreenPoint(curve.Points[1]);
            var b = fixture.Canvas.ScreenPoint(curve.Points[2]);
            var middle = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            if (fixture.Canvas.HitTestPoint(middle) is not null) throw new Exception("Polygon-leg fixture overlaps a glyph");
            string before = fixture.Controller.AcceptedSource;
            fixture.DoubleClickAt(middle);
            fixture.WaitGesture();
            if (fixture.Controller.AcceptedSource != before)
                throw new Exception("Dashed control polygon was treated as the curve");
        });

        DesktopChecks.Check("ContextMenu_Outline_AddPointHere_AddsAtPressPoint", () =>
        {
            using var fixture = new PlanFixture(newFoil: true);
            const double eta = 0.45;
            fixture.Canvas.OpenOutlineMenu("trailing", eta);
            var add = fixture.Canvas.ContextMenu?.Items.OfType<MenuItem>().FirstOrDefault();
            if (add?.Header?.ToString() != "Add Point Here") throw new Exception("Outline Add row is missing");
            add.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            fixture.WaitGesture();
            // Oracle: Core's AddPoint at the press η. The new control point sits on the polygon, not at η, so the
            // proof is that the menu's result equals the direct command's result point for point.
            using var direct = new WorkbenchController();
            Task.Run(async () =>
            {
                await direct.NewFoilAsync();
                await direct.ApplyPointCommandAsync(new PointCommand.AddPoint("trailing", eta));
            }).GetAwaiter().GetResult();
            static string Shape(WorkbenchController controller) => string.Join(" ", controller.CurveFor("trailing")!.Points
                .Select(point => $"{point.SpanMeters:0.000000},{point.Ordinate:0.000000}"));
            if (fixture.Controller.Selection is not Selection.Points { Items: [var selected] } ||
                fixture.Controller.CurveFor("trailing")!.Points.All(point => point.Id != selected.VertexId) ||
                Shape(fixture.Controller) != Shape(direct))
                throw new Exception($"Outline menu did not add at the press position: {Shape(fixture.Controller)} vs {Shape(direct)}");
        });

        DesktopChecks.Check("PlanCanvas_RenderTargetBitmap_CapturesNonBackgroundPixels", () =>
        {
            using var controller = new WorkbenchController();
            Task.Run(() => controller.OpenExampleAsync()).GetAwaiter().GetResult();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                var canvas = host.ModelView.FindControl<PlanCanvas>("PlanCanvas")!;
                if (!ReferenceEquals(canvas.GetVisualRoot(), window) || !canvas.IsEffectivelyVisible ||
                    canvas.Bounds.Width < 320 || canvas.Bounds.Height < 240)
                    throw new Exception("Plan canvas is not realized at the required size");
                var point = canvas.ScreenPoint(controller.Planform!.Trailing.Points[4]);
                var inWindow = canvas.TranslatePoint(point, window)
                    ?? throw new Exception("Point has no window coordinate");
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
                bitmap.Render(window);
                using var pixels = new WriteableBitmap(bitmap.PixelSize, new Vector(96, 96), PixelFormats.Bgra8888,
                    AlphaFormat.Unpremul);
                using var frame = pixels.Lock();
                bitmap.CopyPixels(frame, AlphaFormat.Unpremul);
                int x = (int)Math.Round(inWindow.X);
                int y = (int)Math.Round(inWindow.Y);
                int offset = y * frame.RowBytes + x * 4;
                byte blue = Marshal.ReadByte(frame.Address, offset);
                byte green = Marshal.ReadByte(frame.Address, offset + 1);
                byte red = Marshal.ReadByte(frame.Address, offset + 2);
                int backdropOffset = (y + 20) * frame.RowBytes + x * 4;
                int difference = Math.Abs(red - Marshal.ReadByte(frame.Address, backdropOffset + 2)) +
                    Math.Abs(green - Marshal.ReadByte(frame.Address, backdropOffset + 1)) +
                    Math.Abs(blue - Marshal.ReadByte(frame.Address, backdropOffset));
                if (difference < 50)
                    throw new Exception($"Point pixel is background at {x},{y}: {red},{green},{blue}");
            }
            finally { window.Close(); }
        });

        DesktopChecks.Check("PlanCanvas_AutomationPeers_BoundsFocusSelectedInvoke", () =>
        {
            using var controller = new WorkbenchController();
            Task.Run(() => controller.OpenExampleAsync()).GetAwaiter().GetResult();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                var canvas = host.ModelView.FindControl<PlanCanvas>("PlanCanvas")!;
                var peer = ControlAutomationPeer.CreatePeerForElement(canvas)
                    ?? throw new Exception("Plan peer missing");
                var point = peer.GetChildren()?.FirstOrDefault(child => child.GetName().Contains("Trailing edge, point 5"))
                    ?? throw new Exception("Point peer missing");
                if (point.GetBoundingRectangle().Width < 24 || point.GetBoundingRectangle().Height < 24)
                    throw new Exception("Point peer has no target bounds");
                // MC-6 (§10.9): a point's spanwise coordinate is "from root"; "span" means only the wing span b.
                if (!point.GetName().Contains(", from root ", StringComparison.Ordinal) || point.GetName().Contains(", span ", StringComparison.Ordinal))
                    throw new Exception("Point peer name: " + point.GetName());
                if (point is not IInvokeProvider invoke)
                    throw new Exception("Point peer cannot invoke the value request");
                invoke.Invoke();
                if (canvas.LastValueRequest?.Contains("trailing", StringComparison.Ordinal) != true)
                    throw new Exception("Point peer Invoke had no effect");
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
                bitmap.Render(window);
                using var pixels = new WriteableBitmap(bitmap.PixelSize, new Vector(96, 96), PixelFormats.Bgra8888,
                    AlphaFormat.Unpremul);
                using var frame = pixels.Lock();
                bitmap.CopyPixels(frame, AlphaFormat.Unpremul);
                var local = canvas.ScreenPoint(controller.Planform!.Trailing.Points[4]);
                var translated = canvas.TranslatePoint(local, window)!.Value;
                int offset = (int)translated.Y * frame.RowBytes + (int)translated.X * 4;
                if (Marshal.ReadByte(frame.Address, offset + 1) < 90)
                    throw new Exception("Point peer's realized glyph is absent");
            }
            finally { window.Close(); }
        });

        DesktopChecks.Check("Workspace_NewFoil_WindowPixelsShowRailsAtTranslatedPoints", () =>
        {
            using var fixture = new PlanFixture(newFoil: true);
            var plan = fixture.Controller.Planform!;
            foreach (var rail in new[] { plan.Leading, plan.Trailing })
                foreach (var point in rail.Points)
                    fixture.AssertGlyphPixel(point);
            var leading = fixture.Canvas.ScreenPoint(plan.Leading.Points[plan.Leading.Points.Count / 2]);
            var trailing = fixture.Canvas.ScreenPoint(plan.Trailing.Points[plan.Trailing.Points.Count / 2]);
            var interior = fixture.RgbAtCanvas((leading.X + trailing.X) / 2, (leading.Y + trailing.Y) / 2);
            if (interior == fixture.BackgroundPixel())
                throw new Exception("The planform fill is absent from the rendered window");
        });

        DesktopChecks.Check("PlanCanvas_Orientation_SpanRightAftDown", () =>
        {
            using var fixture = new PlanFixture();
            var plan = fixture.Controller.Planform!;
            var root = plan.Leading.Points[0];
            var tip = plan.Leading.Points[^1];
            if (fixture.Canvas.ScreenPoint(tip).X <= fixture.Canvas.ScreenPoint(root).X)
                throw new Exception("Positive span did not run right");
            var leading = fixture.Canvas.ScreenPoint(plan.Leading.Points[4]);
            var trailing = fixture.Canvas.ScreenPoint(plan.Trailing.Points[4]);
            if (trailing.Y <= leading.Y) throw new Exception("Positive aft did not run down");
            fixture.AssertGlyphPixel(plan.Leading.Points[4]);
            fixture.AssertGlyphPixel(plan.Trailing.Points[4]);
        });

        DesktopChecks.Check("PlanCanvas_ExampleOpen_RendersBothRailsAndEveryPoint", () =>
        {
            using var fixture = new PlanFixture();
            var plan = fixture.Controller.Planform!;
            if (plan.Leading.Points.Count == 0 || plan.Trailing.Points.Count == 0)
                throw new Exception("Example rails have no points");
            foreach (var rail in new[] { plan.Leading, plan.Trailing })
                foreach (var point in rail.Points)
                    fixture.AssertGlyphPixel(point);
        });

        DesktopChecks.Check("PlanCanvas_SelectPoint_RenderedGlyphFilledAndHandlesDrawn", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[0];
            var before = fixture.RgbAtPoint(point);
            fixture.Controller.Select(new Selection.Points([new PointRef(point.Curve, point.Id)]));
            fixture.Settle();
            var after = fixture.RgbAtPoint(point);
            if (before == after) throw new Exception("Selected glyph interior did not change");
            fixture.AssertGlyphPixel(fixture.Controller.Planform!.Trailing.Points[1]);
        });

        DesktopChecks.Check("PlanCanvas_SelectedVsUnselected_RenderedAtLeastThreeToOne", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            var before = fixture.RgbAtPoint(point);
            fixture.Controller.Select(new Selection.Points([new PointRef(point.Curve, point.Id)]));
            fixture.Settle();
            var after = fixture.RgbAtPoint(point);
            if (before == after) throw new Exception("Selected control shape has the same rendered interior");
            if (Contrast(after, fixture.BackgroundPixel()) < 3)
                throw new Exception("Selected glyph does not contrast with the viewport by 3:1");
        });

        DesktopChecks.Check("PlanCanvas_HitTest_NearestWithin14Px", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            var centre = fixture.Canvas.ScreenPoint(point);
            if (fixture.Canvas.HitTestPoint(new Point(centre.X + 13, centre.Y))?.Id != point.Id ||
                fixture.Canvas.HitTestPoint(new Point(centre.X + 15, centre.Y))?.Id == point.Id)
                throw new Exception("Point hit circle is not 14 px with nearest target");
        });

        DesktopChecks.Check("PlanCanvas_HoverPoint_TooltipCopyAndRing", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.HoverAt(fixture.Canvas.ScreenPoint(point));
            fixture.Settle();
            if (fixture.Canvas.TooltipText?.Contains("Trailing edge, point 5", StringComparison.Ordinal) != true ||
                fixture.Canvas.TooltipText?.Contains(", from root ", StringComparison.Ordinal) != true ||
                fixture.Canvas.TooltipText?.Contains(", span ", StringComparison.Ordinal) == true ||
                Contrast(fixture.RgbNear(point, 10, 0), fixture.BackgroundPixel()) < 3)
                throw new Exception("Hover tooltip or rendered 10 px ring missing");
        });

        DesktopChecks.Check("PlanCanvas_HoverRail_TracingProbeReadout", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.HoverAt(fixture.Canvas.ScreenPoint(point) + new Vector(0, 30));
            // MC-6 (§10.9): "from root 206.00 mm" with η beside it; the probe never calls a position "span".
            if (fixture.Canvas.ProbeText?.Contains(" · from root ", StringComparison.Ordinal) != true ||
                fixture.Canvas.ProbeText?.Contains("· span ", StringComparison.Ordinal) == true ||
                fixture.Canvas.ProbeText?.Contains("chord", StringComparison.Ordinal) != true)
                throw new Exception("Tracing probe has no from-root and chord readout: " + fixture.Canvas.ProbeText);
        });

        DesktopChecks.Check("PlanCanvas_ShiftClickAndCommandClick_ExtendAndToggle", () =>
        {
            using var fixture = new PlanFixture();
            var points = fixture.Controller.Planform!.Trailing.Points;
            fixture.Press(points[3]);
            fixture.Press(points[4], KeyModifiers.Shift);
            if (fixture.Controller.Selection is not Selection.Points selected || selected.Items.Count != 2)
                throw new Exception("Shift selection did not extend");
            fixture.Press(points[3], KeyModifiers.Meta);
            if (fixture.Controller.Selection is not Selection.Points toggled || toggled.Items.Count != 1 ||
                toggled.Items[0].VertexId != points[4].Id)
                throw new Exception("Command selection did not toggle");
        });

        DesktopChecks.Check("PlanCanvas_SpaceAndShiftSpace_SelectAndToggle", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Leading.Points[3];
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            fixture.KeyDown(Key.Space);
            if (fixture.Controller.Selection is not Selection.Points selected || selected.Items[0].VertexId != point.Id)
                throw new Exception("Space did not select focused point");
            fixture.KeyDown(Key.Space, KeyModifiers.Shift);
            if (fixture.Controller.Selection is Selection.Points)
                throw new Exception("Shift+Space did not toggle focused point off");
        });

        DesktopChecks.Check("PlanCanvas_TargetOrder_LeadingThenTrailingThenChips", () =>
        {
            using var fixture = new PlanFixture();
            var order = fixture.Canvas.KeyboardTargets;
            var plan = fixture.Controller.Planform!;
            var expected = plan.Leading.Points.Select(point => point.Id)
                .Concat(plan.Trailing.Points.Select(point => point.Id)).ToArray();
            if (!order.Take(expected.Length).SequenceEqual(expected) ||
                order.Count != expected.Length + plan.Stations.Count)
                throw new Exception("Plan target order differs from LE, TE, station chips");
        });

        DesktopChecks.Check("Plan_BracketKeys_MoveBetweenPoints_InTargetOrder", () =>
        {
            // DR-NAV-1: ] and [ walk the target order (LE root to tip, TE root to tip, then the station chips) and stop at the
            // ends. They are the OEM bracket keys, which are the same keys on macOS and Windows layouts.
            using var fixture = new PlanFixture();
            var plan = fixture.Controller.Planform!;
            var order = plan.Leading.Points.Concat(plan.Trailing.Points).Select(point => point.Id).ToList();
            int count = fixture.Canvas.KeyboardTargets.Count;
            fixture.Controller.Select(new Selection.Foil());
            fixture.Canvas.Focus(NavigationMethod.Tab);
            var walked = new List<string?> { fixture.Canvas.FocusedTarget?.VertexId };
            for (int i = 1; i < count; i++)
            {
                if (!fixture.KeyDown(Key.OemCloseBrackets)) throw new Exception($"] was not handled at target {i - 1}");
                walked.Add(fixture.Canvas.FocusedTarget?.VertexId);
            }
            if (!walked.Take(order.Count).SequenceEqual(order)) throw new Exception("] walked " + string.Join(",", walked) + " not " + string.Join(",", order));
            if (fixture.Canvas.FocusedTarget is not null) throw new Exception("] past the points did not reach the station chips");
            if (fixture.KeyDown(Key.OemCloseBrackets)) throw new Exception("] past the last target did not stop");
            var down = new List<string>();
            while (fixture.KeyDown(Key.OemOpenBrackets))
                if (fixture.Canvas.FocusedTarget is { } target) down.Add(target.VertexId);
            if (!down.SequenceEqual(Enumerable.Reverse(order))) throw new Exception("[ walked " + string.Join(",", down) + " not the reverse order");
            if (fixture.Canvas.FocusedTarget?.VertexId != order[0]) throw new Exception("[ did not end on the first target");
        });

        DesktopChecks.Check("PlanCanvas_TabFromNoSelection_EntersFirstTarget_AndLeaves", () =>
        {
            // DR-NAV-1: with no point selected Tab into the Plan focuses the first target, and Tab from it is not taken by the
            // Plan, so the window moves focus on (no trap, 2.1.2). Tab with a point selected is the Properties move (real-window check).
            using var fixture = new PlanFixture();
            var first = fixture.Controller.Planform!.Leading.Points[0];
            fixture.Controller.Select(new Selection.Foil());
            fixture.Canvas.Focus(NavigationMethod.Tab);
            if (fixture.Canvas.FocusedTarget?.VertexId != first.Id) throw new Exception("Tab into the Plan did not focus the first target");
            fixture.KeyDown(Key.Tab);
            if (fixture.Canvas.IsFocused) throw new Exception("Tab from a target with no selection stayed in the Plan (trap)");
            fixture.Canvas.Focus(NavigationMethod.Tab);
            fixture.KeyDown(Key.Tab, KeyModifiers.Shift);
            if (fixture.Canvas.IsFocused) throw new Exception("Shift+Tab stayed in the Plan (trap)");
        });

        DesktopChecks.Check("PlanCanvas_CombToggle_RenderedTeethOnSelectedRail", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            fixture.Settle();
            var before = fixture.FrameSnapshot();
            fixture.Canvas.ToggleComb();
            fixture.Settle();
            if (!fixture.Controller.CombVisible || before.SequenceEqual(fixture.FrameSnapshot()))
                throw new Exception("Comb toggle did not paint teeth on selected rail");
        });

        DesktopChecks.Check("PlanCanvas_FitAndDefaultView_PlanformClearOfProbeAndScaleBar", () =>
        {
            // F-3, O-1, O-3 (docs/reviews/m12b-native.md §3): the default view and Fit keep both halves, every point glyph and
            // every station chip inside the canvas and clear of the Tracing probe box and the scale bar.
            using var fixture = new PlanFixture();
            void AssertClear(string view)
            {
                var canvas = fixture.Canvas;
                double width = canvas.Bounds.Width, height = canvas.Bounds.Height;
                var inside = new Rect(0, 0, width, height);
                var probe = new Rect(Math.Max(8, width - 428), 8, 420, 48);
                var scaleBar = new Rect(8, height - 50, 160, 34);
                var plan = fixture.Controller.Planform!;
                foreach (var point in plan.Leading.Points.Concat(plan.Trailing.Points))
                foreach (double side in new[] { -1d, 1d })
                {
                    var centre = canvas.ScreenPoint(point with { SpanMeters = point.SpanMeters * side });
                    var glyph = new Rect(centre.X - 8, centre.Y - 8, 16, 16);
                    if (!inside.Contains(glyph) || glyph.Intersects(probe) || glyph.Intersects(scaleBar))
                        throw new Exception($"{view}: {point.Curve} point {point.Index + 1} (side {side}) at {centre} is clipped or obscured");
                }
                var chips = canvas.VisibleStationChips;
                if (chips.Count == 0) throw new Exception(view + ": no station chip shown");
                foreach (var chip in chips)
                    if (!inside.Contains(chip.Bounds) || chip.Bounds.Intersects(probe) || chip.Bounds.Intersects(scaleBar))
                        throw new Exception($"{view}: station chip {chip.Index} at {chip.Bounds} is clipped or obscured");
            }
            AssertClear("default view");
            fixture.Canvas.PanBy(240, -120);
            fixture.Canvas.Fit();
            fixture.Settle();
            AssertClear("Fit");
        });

        DesktopChecks.Check("PlanCanvas_ZoomPanFit_KeyboardAndPointerSameCamera", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            var before = fixture.Canvas.ScreenPoint(point);
            fixture.Canvas.ZoomAt(1.2, before);
            fixture.Canvas.PanBy(12, 8);
            if (fixture.Canvas.ScreenPoint(point) == before)
                throw new Exception("Zoom and pan did not move the point");
            fixture.Canvas.Fit();
            if (fixture.Controller.PlanCamera != new PlanCamera())
                throw new Exception("Fit did not restore the camera");
        });

        DesktopChecks.Check("ModelArea_MinimumWindow_PlanAtLeast320x240", () =>
        {
            using var fixture = new PlanFixture(width: 1024, height: 700);
            if (!fixture.Canvas.IsEffectivelyVisible || fixture.Canvas.Bounds.Width < 320 ||
                fixture.Canvas.Bounds.Height < 240)
                throw new Exception($"Plan minimum bounds are {fixture.Canvas.Bounds}");
        });

        DesktopChecks.Check("PlanCanvas_FocusRing_RenderedPixelsAtLeastThreeToOne", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            fixture.Settle();
            if (Contrast(fixture.RgbNear(point, 13, 0), fixture.BackgroundPixel()) < 3)
                throw new Exception("Focused point has no contrasting 13 px ring");
        });

        DesktopChecks.Check("PlanCanvas_HighContrast_RenderedRingContrastPrimary", () =>
        {
            using var fixture = new PlanFixture(theme: NativeReviewThemes.HighContrast);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            fixture.Settle();
            var ring = fixture.RgbNear(point, 13, 0);
            if (ring.R < 200 || ring.G < 200 || Contrast(ring, fixture.BackgroundPixel()) < 7)
                throw new Exception($"High contrast ring is not the primary token: {ring}");
        });

        DesktopChecks.Check("PlanCanvas_AfterDockReattach_RendersSameScene", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            var before = fixture.RgbAtPoint(point);
            fixture.Host.LayoutFactory.MainDocumentDock.ActiveDockable = fixture.Host.LayoutFactory.SectionDocument;
            fixture.Settle();
            fixture.Host.LayoutFactory.MainDocumentDock.ActiveDockable = fixture.Host.LayoutFactory.ModelDocument;
            fixture.Settle();
            if (!fixture.Canvas.IsEffectivelyVisible || before != fixture.RgbAtPoint(point))
                throw new Exception("Plan glyph changed or disappeared after tab re-entry");
        });

        DesktopChecks.Check("PlanCanvas_Brushes_AllFromThemeResources", () =>
        {
            using var fixture = new PlanFixture();
            var canvas = fixture.Canvas;
            foreach (var brush in new[] { canvas.BackgroundBrush, canvas.FoilBrush, canvas.SelectionBrush,
                         canvas.FocusBrush, canvas.MuteBrush, canvas.DangerBrush, canvas.WarningBrush, canvas.SoftBrush })
                if (brush is not ISolidColorBrush { Color.A: 255 })
                    throw new Exception("Plan brush is missing or not opaque from the theme");
            if (canvas.FoilBrush is not ISolidColorBrush foil || foil.Color != Color.Parse("#85c9c4"))
                throw new Exception("Plan foil brush does not match the theme token");
        });

        DesktopChecks.Check("PlanCanvas_ProbeAndDelta_NotLiveRegions", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.HoverAt(fixture.Canvas.ScreenPoint(point));
            if (AutomationProperties.GetLiveSetting(fixture.Canvas) != AutomationLiveSetting.Off ||
                fixture.Canvas.GetVisualDescendants().OfType<Control>()
                    .Any(control => AutomationProperties.GetLiveSetting(control) != AutomationLiveSetting.Off))
                throw new Exception("Frame-by-frame probe is a live region");
        });

        DesktopChecks.Check("PlanCanvas_AutomationPeers_HandleNamesCarryAngleAndLength", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            Task.Run(() => fixture.Controller.ApplyPointCommandAsync(new PointCommand.MakeAnchor(point.Curve, point.Id)))
                .GetAwaiter().GetResult();
            fixture.Settle();
            var peer = ControlAutomationPeer.CreatePeerForElement(fixture.Canvas)!;
            var handles = peer.GetChildren()!.Where(child => child.GetName().Contains("handle", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (handles.Length < 2 || handles.Any(child => !child.GetName().Contains("°", StringComparison.Ordinal) ||
                                                      !child.GetName().Contains("mm", StringComparison.Ordinal)))
                throw new Exception("Handle peers omitted direction, angle or length");
        });

        DesktopChecks.Check("PlanCanvas_DragFrame_RenderedCurveThroughDraftSample", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            var before = fixture.RgbAtPoint(point);
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 0, 24);
            if (fixture.Controller.Gesture != GestureState.Dragging || fixture.Controller.Planform?.Basis != "preview")
                throw new Exception("Drag did not produce a preview generation");
            var draftPoint = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Settle();
            if (before == fixture.RgbAtPoint(draftPoint) ||
                Contrast(fixture.RgbAtPoint(draftPoint), fixture.BackgroundPixel()) < 3)
                throw new Exception("Draft control point did not move in the realized pixels");
            fixture.ReleaseDrag(point, 0, 24);
        });

        DesktopChecks.Check("PlanCanvas_DragDeltaReadout_Live", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 0, 20);
            if (fixture.Canvas.ProbeText?.Contains("Δ aft", StringComparison.Ordinal) != true)
                throw new Exception("Live drag probe omitted aft delta");
            fixture.ReleaseDrag(point, 0, 20);
        });

        DesktopChecks.Check("PlanCanvas_ShiftDragFromPoint_OrthoLocked", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 32, 3, KeyModifiers.Shift);
            var moved = fixture.Controller.Planform!.Trailing.Points[4];
            if (moved.Ordinate != point.Ordinate || moved.SpanMeters == point.SpanMeters)
                throw new Exception("Shift-drag did not lock the small aft component");
            fixture.ReleaseDrag(point, 32, 3);
        });

        DesktopChecks.Check("PlanCanvas_BracketWithMultiSelection_KeepsSelection", () =>
        {
            using var fixture = new PlanFixture();
            var points = fixture.Controller.Planform!.Leading.Points;
            fixture.Canvas.SelectPoint(new PointRef(points[3].Curve, points[3].Id), false, false);
            fixture.Canvas.SelectPoint(new PointRef(points[4].Curve, points[4].Id), true, false);
            fixture.Canvas.FocusPoint(new PointRef(points[4].Curve, points[4].Id));
            fixture.KeyDown(Key.OemCloseBrackets);
            if (fixture.Controller.Selection is not Selection.Points selected || selected.Items.Count != 2)
                throw new Exception("] collapsed multiple selection");
        });

        DesktopChecks.Check("PlanCanvas_Escape_DismissTooltipThenClearSelection", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            fixture.Canvas.HoverAt(fixture.Canvas.ScreenPoint(point));
            fixture.KeyDown(Key.Escape);
            if (fixture.Canvas.TooltipText is not null || fixture.Controller.Selection is not Selection.Points)
                throw new Exception("First Escape did not dismiss tooltip while keeping selection");
            fixture.KeyDown(Key.Escape);
            if (fixture.Controller.Selection is Selection.Points)
                throw new Exception("Second Escape did not clear selection");
        });

        DesktopChecks.Check("PlanCanvas_Escape_TooltipStaysDismissedAcrossRefresh", () =>
        {
            using var fixture = new PlanFixture(Held: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            var hover = fixture.Canvas.ScreenPoint(point);
            fixture.Canvas.HoverAt(hover);
            var probe = fixture.Canvas.ProbeText;
            if (fixture.Canvas.TooltipText is null || probe is null)
                throw new Exception("Hover did not show the tooltip and probe before Escape");
            fixture.KeyDown(Key.Escape);
            fixture.ReleaseHeld();
            fixture.Settle();
            if (fixture.Canvas.TooltipText is not null)
                throw new Exception("Refresh after Escape brought the tooltip back: " + fixture.Canvas.TooltipText);
            if (fixture.Controller.Selection is not Selection.Points)
                throw new Exception("Escape over a tooltip cleared the selection");
            if (fixture.Canvas.ProbeText != probe)
                throw new Exception("Escape changed the probe readout: " + fixture.Canvas.ProbeText);
            fixture.Canvas.HoverAt(hover + new Vector(0, 1));
            fixture.Canvas.HoverAt(hover);
            if (fixture.Canvas.TooltipText is null)
                throw new Exception("A genuine pointer move did not bring the tooltip back");
        });

        DesktopChecks.Check("PlanCanvas_CKeyInTipChordField_CombNotToggled", () =>
        {
            using var fixture = new PlanFixture();
            var tipChord = new TextBox { Name = "TipChordInput", Text = "12.0" };
            var window = new Window { Content = tipChord, Width = 400, Height = 200 };
            try
            {
                window.Show();
                Settle(window);
                tipChord.Focus();
                tipChord.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent,
                    Source = tipChord, Key = Key.C });
                if (fixture.Controller.CombVisible) throw new Exception("C in a text field toggled Plan comb");
                fixture.Canvas.Focus();
                fixture.KeyDown(Key.C);
                if (!fixture.Controller.CombVisible) throw new Exception("C on focused Plan did not toggle comb");
            }
            finally { window.Close(); }
        });

        DesktopChecks.Check("PlanCanvas_DragEmptyCanvas_PansPlainShiftMiddle_ClickStillClears", () =>
        {
            // D-1 + F-2 (docs/reviews/m12b-native.md §3): a drag that starts on empty canvas pans; Escape cancels it.
            using var fixture = new PlanFixture();
            var empty = new Point(24, fixture.Canvas.Bounds.Height / 2);
            if (fixture.Canvas.HitTestPoint(empty) is not null) throw new Exception("Test location is not empty canvas");
            string accepted = fixture.Controller.AcceptedSource;
            bool undo = fixture.Controller.CanUndo;
            foreach (var (button, modifiers) in new[] { (MouseButton.Left, KeyModifiers.None),
                         (MouseButton.Left, KeyModifiers.Shift), (MouseButton.Middle, KeyModifiers.None) })
            {
                var before = fixture.Controller.PlanCamera;
                fixture.DragAt(empty, new Vector(30, 20), button, modifiers);
                var after = fixture.Controller.PlanCamera;
                if (after.PanSpanPixels - before.PanSpanPixels != 30 || after.PanAftPixels - before.PanAftPixels != 20)
                    throw new Exception($"{modifiers} {button} drag on empty canvas did not pan: {before} -> {after}");
            }
            var start = fixture.Controller.PlanCamera;
            fixture.DragAt(empty, new Vector(40, 10), MouseButton.Left, KeyModifiers.None, escapeBeforeRelease: true);
            if (fixture.Controller.PlanCamera != start)
                throw new Exception("Escape did not cancel the pan back to its start");
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            fixture.DragAt(empty, new Vector(1, 1), MouseButton.Left, KeyModifiers.None);
            if (fixture.Controller.Selection is not Selection.Foil)
                throw new Exception("A click on empty canvas did not clear the selection to the Foil");
            if (fixture.Controller.AcceptedSource != accepted || fixture.Controller.CanUndo != undo)
                throw new Exception("Panning changed the source or the undo history");
        });

        DesktopChecks.Check("PlanCanvas_ClickStationChip_SelectsStation", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var chip = fixture.Canvas.VisibleStationChips.First();
            fixture.ClickAt(chip.Bounds.Center);
            if (fixture.Controller.Selection is not Selection.Station station || station.Index != chip.Index)
                throw new Exception("Clicking the rendered station chip did not select its station");
        });

        // Ruling 124 (SMA item 1): chips sit in one strip under the planform, each on its station line, clear of the planform,
        // the scale bar and the window edge. A taper (tip trailing edge forward of the root's) makes the old per-station rows differ.
        DesktopChecks.Check("PlanCanvas_ChipStrip_OneRowBelowPlanform_AlignedAndClear", () =>
        {
            string source = File.ReadAllText("docs/examples/foildsl/foil-basic.foil");
            string line = source.Split('\n').Single(item => item.TrimStart().StartsWith("trailing cv {", StringComparison.Ordinal));
            string tapered = line.Replace("(0.3, 120), (0.5, 120), (0.7, 120), (0.9, 120), (1, 120)",
                "(0.3, 110), (0.5, 100), (0.7, 90), (0.9, 80), (1, 70)", StringComparison.Ordinal);
            if (tapered == line) throw new Exception("Fixture edit did not apply");
            byte[] bytes = FoilSource.MaterializeIds(FoilSource.Parse(
                System.Text.Encoding.UTF8.GetBytes(source.Replace(line, tapered, StringComparison.Ordinal))));
            using var fixture = new PlanFixture(source: bytes);
            var canvas = fixture.Canvas;
            var chips = canvas.VisibleStationChips;
            var planform = canvas.PlanformBounds;
            if (chips.Count < 2) throw new Exception($"Expected a chip per station, got {chips.Count}");
            if (chips.Select(chip => Math.Round(chip.Bounds.Top, 3)).Distinct().Count() != 1)
                throw new Exception("Chips are not one strip: tops " + string.Join(", ", chips.Select(chip => chip.Bounds.Top.ToString("F1"))));
            foreach (var chip in chips)
            {
                if (chip.Bounds.Intersects(planform) || chip.Bounds.Top < planform.Bottom + 8)
                    throw new Exception($"Chip {chip.Index} {chip.Bounds} is not clear of the planform {planform}");
                if (chip.Bounds.Intersects(canvas.ScaleBarBounds))
                    throw new Exception($"Chip {chip.Index} {chip.Bounds} collides with the scale bar {canvas.ScaleBarBounds}");
                if (Math.Abs(chip.Bounds.Center.X - canvas.StationLineX(chip.Index)) > .5)
                    throw new Exception($"Chip {chip.Index} is not aligned to its station line");
                if (chip.Bounds.Left < 0 || chip.Bounds.Right > canvas.Bounds.Width || chip.Bounds.Bottom > canvas.Bounds.Height)
                    throw new Exception($"Chip {chip.Index} {chip.Bounds} leaves the canvas");
            }
        });

        DesktopChecks.Check("PlanCanvas_CollidingChips_AlternateHiddenStillInBrowser", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            fixture.Canvas.ZoomAt(.1, new Point(fixture.Canvas.Bounds.Width / 2, 100));
            fixture.Settle();
            int all = fixture.Controller.Planform!.Stations.Count;
            int shown = fixture.Canvas.VisibleStationChips.Count;
            int browser = fixture.Host.Browser.FindControl<ListBox>("StationList")!.ItemCount;
            if (all < 2 || shown >= all || browser != all)
                throw new Exception($"Overlapping chips were not alternated while Browser kept rows: {shown}/{all}/{browser}");
        });

        DesktopChecks.Check("PlanCanvas_DoubleClickOnPoint_StillOpensValueField", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.DoubleClick(point);
            if (fixture.Canvas.LastValueRequest != $"{point.Curve}:{point.Id}")
                throw new Exception("Double-click did not request the point's typed value");
        });

        DesktopChecks.Check("PlanCanvas_FocusOffscreenPoint_PansIntoView", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.Canvas.PanBy(2000, 0);
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            fixture.Settle();
            var position = fixture.Canvas.ScreenPoint(point);
            if (position.X < 16 || position.X > fixture.Canvas.Bounds.Width - 16)
                throw new Exception("Focused offscreen point was not panned into view");
            fixture.AssertGlyphPixel(point);
        });

        DesktopChecks.Check("PlanCanvas_FocusUnderProbeOrChip_PansIntoView", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            var before = fixture.Canvas.ScreenPoint(point);
            fixture.Canvas.PanBy(fixture.Canvas.Bounds.Width - 100 - before.X, 20 - before.Y);
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            fixture.Settle();
            var position = fixture.Canvas.ScreenPoint(point);
            if (position.X > fixture.Canvas.Bounds.Width - 428 && position.Y < 60)
                throw new Exception("Focused point remains under the probe");
            fixture.AssertGlyphPixel(point);
        });

        DesktopChecks.Check("PlanCanvas_LockedNudge_AssertiveLockCopy", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Leading.Points[0];
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            fixture.KeyDown(Key.Down);
            // The rendered status line too: a polite pane announcement must not land after the lock copy (PG-36).
            string? line = StatusStripTests.Text(fixture.Host).Text;
            if (fixture.Controller.Gesture != GestureState.Idle ||
                !fixture.Controller.Status.Contains("fixed", StringComparison.OrdinalIgnoreCase) ||
                line?.Contains("fixed", StringComparison.OrdinalIgnoreCase) != true ||
                AutomationProperties.GetLiveSetting(fixture.Canvas) != AutomationLiveSetting.Assertive)
                throw new Exception("Locked point nudge did not announce its lock assertively" +
                    $" (gesture {fixture.Controller.Gesture}, status \"{fixture.Controller.Status}\", line \"{line}\", live {AutomationProperties.GetLiveSetting(fixture.Canvas)})");
        });

        DesktopChecks.Check("PlanCanvas_EscapeOnHandle_FocusBackToPoint", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            Task.Run(() => fixture.Controller.ApplyPointCommandAsync(new PointCommand.MakeAnchor(point.Curve, point.Id)))
                .GetAwaiter().GetResult();
            fixture.Settle();
            var handle = fixture.Controller.Planform!.Trailing.Points.First(item => item.AnchorId == point.Id);
            fixture.Canvas.FocusPoint(new PointRef(handle.Curve, handle.Id));
            fixture.KeyDown(Key.Escape);
            if (fixture.Canvas.FocusedTarget?.VertexId != point.Id)
                throw new Exception("Escape on a handle did not return focus to its anchor");
        });

        DesktopChecks.Check("PlanCanvas_ReleaseEdgesCross_PointRenderedAtOriginal", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var plan = fixture.Controller.Planform!;
            var point = plan.Trailing.Points[4];
            var leading = CfdWorkbench.Core.Planform.Probe(plan, point.Eta).LeadingAftMeters;
            double delta = fixture.Canvas.ScreenPoint(new PointView(point.Curve, point.Id, point.Index, point.Eta,
                point.SpanMeters, leading - .04, point.Role, point.AnchorId, point.Kind, point.Freedom, point.Locks)).Y -
                fixture.Canvas.ScreenPoint(point).Y;
            string before = fixture.Controller.AcceptedSource;
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 0, delta);
            fixture.ReleaseDrag(point, 0, delta);
            fixture.WaitGesture();
            fixture.Settle();
            var restored = fixture.Controller.Planform!.Trailing.Points[4];
            if (fixture.Controller.AcceptedSource != before || restored != point)
                throw new Exception("Crossing release changed accepted geometry");
            fixture.AssertGlyphPixel(restored);
        });

        DesktopChecks.Check("PlanCanvas_AdvisoryCrossingClear_CertificateStillDecides", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var plan = fixture.Controller.Planform!;
            var point = plan.Trailing.Points[4];
            var leading = CfdWorkbench.Core.Planform.Probe(plan, point.Eta).LeadingAftMeters;
            double delta = fixture.Canvas.ScreenPoint(new PointView(point.Curve, point.Id, point.Index, point.Eta,
                point.SpanMeters, leading - .04, point.Role, point.AnchorId, point.Kind, point.Freedom, point.Locks)).Y -
                fixture.Canvas.ScreenPoint(point).Y;
            string before = fixture.Controller.AcceptedSource;
            bool undoBefore = fixture.Controller.CanUndo;
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 0, delta);
            var advisory = typeof(PlanCanvas).GetField("advisoryCrossing",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new Exception("Advisory tier field missing");
            advisory.SetValue(fixture.Canvas, false);
            fixture.ReleaseDrag(point, 0, delta);
            fixture.WaitGesture();
            if (fixture.Controller.AcceptedSource != before || fixture.Controller.CanUndo != undoBefore)
                throw new Exception($"Advisory clear overruled the geometry certificate: changed={fixture.Controller.AcceptedSource != before}, status={fixture.Controller.Status}");
            fixture.AssertGlyphPixel(fixture.Controller.Planform!.Trailing.Points[4]);
        });

        DesktopChecks.Check("StatusStrip_GestureRefused_ErrorInStrip_NoToast", () =>
        {
            // DR-STATUS-1: a refused gesture shows in the strip as an error, with its marker on the Plan; errors never toast.
            using var fixture = new PlanFixture(tenPoint: true);
            var plan = fixture.Controller.Planform!;
            var point = plan.Trailing.Points[4];
            var leading = CfdWorkbench.Core.Planform.Probe(plan, point.Eta).LeadingAftMeters;
            double cross = fixture.Canvas.ScreenPoint(point with { Ordinate = leading - .04 }).Y - fixture.Canvas.ScreenPoint(point).Y;
            var marker = typeof(PlanCanvas).GetField("advisoryCrossing",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new Exception("Advisory marker field missing");
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 0, cross);
            if (!(bool)marker.GetValue(fixture.Canvas)!) throw new Exception("no crossing marker on the Plan during the drag");
            fixture.ReleaseDrag(point, 0, cross);
            fixture.WaitGesture();
            fixture.Settle();
            string line = StatusStripTests.Text(fixture.Host).Text ?? "";
            if (StatusStripTests.Kind(fixture.Host) != "error" || line != fixture.Controller.Status || line.Length == 0 ||
                StatusStripTests.NeedToast(fixture.Host).IsVisible)
                throw new Exception($"strip '{line}' kind {StatusStripTests.Kind(fixture.Host)}, toast {StatusStripTests.NeedToast(fixture.Host).IsVisible}");
        });

        DesktopChecks.Check("PlanCanvas_HoverProbe_ParksPointerFirst", () =>
        {
            using var fixture = new PlanFixture();
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            fixture.ParkAndHover(point);
            // The probe is the Tracing strip beneath the Plan now (CAD-08), not a box drawn in the viewport.
            if (fixture.Canvas.ProbeText?.Contains("chord", StringComparison.Ordinal) != true ||
                fixture.Host.ModelView.TracingStrip.Text?.Contains("chord", StringComparison.Ordinal) != true ||
                !fixture.Host.ModelView.TracingStrip.IsEffectivelyVisible)
                throw new Exception("Parked pointer did not produce a visible probe");
        });

        DesktopChecks.Check("PlanCanvas_NotCertifiedFoil_PointsDimmedBannerNoDraft", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            var before = fixture.RgbAtPoint(point);
            var uncertified = CfdWorkbench.Core.Geometry.Assess(FoilSource.Parse(System.Text.Encoding.UTF8.GetBytes(fixture.Controller.AcceptedSource.Replace("points [(0, 0)", "points [(0, 1)", StringComparison.Ordinal))));
            if (uncertified.Status == GeometryStatus.Certified) throw new Exception("Fixture did not force an uncertified assessment");
            typeof(WorkbenchController).GetProperty("Inspection")!.SetValue(fixture.Controller,
                new AcceptedInspection(fixture.Controller.Inspection!.Authored, uncertified));
            fixture.Canvas.InvalidateVisual();
            fixture.Settle();
            if (fixture.RgbAtPoint(point) == before || fixture.Canvas.RenderBanner?.Contains("invalid", StringComparison.OrdinalIgnoreCase) != true ||
                fixture.Canvas.RenderBanner.Contains("certified", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Uncertified points were not dimmed with a LAB-01 compliant banner: " + fixture.Canvas.RenderBanner);
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 0, 20);
            if (fixture.Controller.Gesture != GestureState.Idle || fixture.Controller.Draft is not null)
                throw new Exception("Uncertified foil opened a point draft");
        });

        DesktopChecks.Check("PlanCanvas_RenderThrows_CopyTryAgainAndEvent", () =>
        {
            using var fixture = new PlanFixture();
            ShellEvents.Clear();
            fixture.Canvas.RenderGuard = () => throw new InvalidOperationException("render probe");
            fixture.Canvas.InvalidateVisual();
            fixture.Settle();
            fixture.FrameSnapshot();
            fixture.Settle();
            var error = fixture.Host.ModelView.FindControl<Border>("PlanRenderErrorBand")!;
            var retry = fixture.Host.ModelView.FindControl<Button>("PlanRenderTryAgainButton")!;
            if (!error.IsEffectivelyVisible || retry.Content?.ToString() != "Try again" ||
                !ShellEvents.Read().Any(item => item.Name == "shell.pane.render" && item.Code == "shell.pane.render"))
                throw new Exception($"Render error omitted copy, Try again, or telemetry: visible={error.IsEffectivelyVisible}, button={retry.Content}, events={ShellEvents.Read().Count}");
            fixture.Canvas.RenderGuard = null;
            retry.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: Try again re-renders Plan on the UI thread
            fixture.Settle();
            if (error.IsEffectivelyVisible) throw new Exception("Try again did not restore Plan rendering");
        });
        Capture();
    }

    /// <summary>
    /// Review captures of the built app (CFDW_PVU_CAPTURE=&lt;dir&gt;): the approved mockup's six screens
    /// (docs/mockups/planform-point-verbs.html) in a 1280 × 800 window, light and dark. A context menu is a separate
    /// popup window, so it is drawn over the window capture at its own position. The macOS Edit menu is native and
    /// cannot be rendered here: its rows as built are written to edit-menu.txt. Off by default; never part of the gate.
    /// </summary>
    private static void Capture()
    {
        if (Environment.GetEnvironmentVariable("CFDW_PVU_CAPTURE") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var (variant, theme) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
            CaptureTheme(directory, variant, theme);
    }

    private static void CaptureTheme(string directory, ThemeVariant variant, string theme)
    {
        using var fixture = new PlanFixture(theme: variant, tenPoint: true);
        var controller = fixture.Controller;
        void Save(string name, ContextMenu? menu = null, Point menuAt = default)
        {
            fixture.Settle();
            var window = fixture.Window;
            var size = new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height);
            using var shot = new RenderTargetBitmap(size);
            shot.Render(window);
            using var output = new RenderTargetBitmap(size);
            using (var context = output.CreateDrawingContext())
            {
                context.DrawImage(shot, new Rect(0, 0, size.Width, size.Height));
                if (menu?.GetVisualRoot() is TopLevel popup && !ReferenceEquals(popup, window))
                {
                    using var drawn = new RenderTargetBitmap(new PixelSize((int)popup.ClientSize.Width, (int)popup.ClientSize.Height));
                    drawn.Render(popup);
                    // Drawn where the secondary click landed (the menu opens at the pointer).
                    var at = fixture.Canvas.TranslatePoint(menuAt, window)!.Value;
                    // As the OS does, a menu that would leave the window opens to the left of the pointer.
                    if (at.X + popup.ClientSize.Width > window.ClientSize.Width) at = at.WithX(at.X - popup.ClientSize.Width - 8);
                    context.DrawImage(drawn, new Rect(at.X, at.Y, popup.ClientSize.Width, popup.ClientSize.Height));
                }
            }
            output.Save(Path.Combine(directory, $"pvu-{name}-{theme}.png"));
            Console.WriteLine($"CAPTURE pvu-{name}-{theme}.png strip '{fixture.Host.StatusStrip.Text}' selection {controller.Selection} " +
                $"te {controller.Planform!.Trailing.Points.Count} le {controller.Planform.Leading.Points.Count} menu {menu is not null}");
        }
        PointRef Ref(PointView point) => new(point.Curve, point.Id);
        void Frame()
        {
            // The mockup's framing: One view, Plan, Fit Selection on the starboard half.
            fixture.Host.RunCommand("view.fit-selection").GetAwaiter().GetResult();
            fixture.Settle();
        }
        controller.Layout = ViewLayout.One(CfdWorkbench.Persistence.SingleView.Plan);
        fixture.Settle();

        // 1 · menus: trailing-edge point 6 of 10 selected; its context menu open; the Edit menu rows as built.
        var six = controller.Planform!.Trailing.Points[5];
        fixture.Canvas.SelectPoint(Ref(six), false, false);
        Frame();
        if (theme == "light")
        {
            var native = NativeMenuBuilder.BuildMenu(fixture.Window);
            NativeMenu.SetMenu(fixture.Window, native);
            NativeMenuBuilder.RefreshEditMenu(fixture.Window, id => fixture.Host.CanRun(id));
            var edit = native.Items.OfType<NativeMenuItem>().Single(item => Equals(item.Header, "Edit")).Menu!;
            File.WriteAllLines(Path.Combine(directory, "edit-menu.txt"), edit.Items.Select(item => item is NativeMenuItem row
                ? $"{row.Header}\t{(row.IsEnabled ? "enabled" : "disabled")}\t{row.Gesture}" : "----"));
        }
        fixture.Canvas.OpenPointMenu(Ref(six));
        Save("1-menus", fixture.Canvas.ContextMenu, fixture.Canvas.ScreenPoint(controller.Planform!.Trailing.Points[5]) + new Point(4, 4));
        fixture.Canvas.ContextMenu?.Close();

        // 2 · preview: Rebuild trailing edge at Points = 4, every readout from Core.
        fixture.Host.ModelView.BeginRebuild("trailing", fixture.Canvas);
        fixture.Host.ModelView.RebuildPanel.SetCount(4);
        Save("2-preview");

        // 3 · applied: one undo step; the point selection clears.
        Task applied = fixture.Host.ModelView.RebuildPanel.ApplyAsync();
        for (int i = 0; i < 400 && !applied.IsCompleted; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        applied.GetAwaiter().GetResult();
        fixture.WaitGesture();
        Save("3-applied");

        // 4 · add: double-click on the 4-point trailing edge at 250 mm from root.
        dynamic canvas = fixture.Canvas;
        var sample = controller.Planform!.Trailing.Samples.OrderBy(item => Math.Abs(item.SpanMeters / controller.Planform.HalfSpanMeters - 0.5)).First();
        Point at = canvas.OutlineScreenPoint(sample, false);
        fixture.DoubleClickAt(at);
        fixture.WaitGesture();
        Save("4-add");
        controller.Undo();
        fixture.WaitGesture();
        fixture.Settle();

        // 5 · remove: ⌫ on leading-edge point 6 of 10; the selection moves to the nearest remaining point.
        fixture.Canvas.SelectPoint(Ref(controller.Planform!.Leading.Points[5]), false, false);
        fixture.Settle();
        fixture.KeyDown(Key.Back);
        fixture.WaitGesture();
        Save("5-remove");

        // 6 · refused: ⌫ on trailing-edge point 3 of 4; the floor reason; nothing changed.
        fixture.Canvas.SelectPoint(Ref(controller.Planform!.Trailing.Points[2]), false, false);
        fixture.Settle();
        fixture.KeyDown(Key.Back);
        fixture.WaitGesture();
        Save("6-refused");
    }

    public static void RunReadiness()
    {
        AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
        // M1.2b §11 "Plan render ≤ 8 ms at 1440 × 900": the Plan canvas alone, at the size it had before VW1 put the 3D
        // view beside it (One view: Plan), median of warm frames. It fails above its budget.
        DesktopChecks.Check("Readiness_PlanRender_Under8Ms", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true, width: 1440, height: 900);
            fixture.Controller.Layout = ViewLayout.One(CfdWorkbench.Persistence.SingleView.Plan);
            fixture.Settle();
            var canvas = fixture.Canvas;
            double median = MedianRenderMilliseconds(canvas);
            Console.WriteLine(FormattableString.Invariant(
                $"READINESS-MEASURE PlanRender median {median:F2} ms target 8.00 ms canvas {canvas.Bounds.Width:F0}x{canvas.Bounds.Height:F0}"));
            if (median > 8) throw new Exception(FormattableString.Invariant($"Plan render median {median:F2} ms is over its 8 ms budget"));
        });
        // The whole window in the default Plan + 3D layout, mesh drawn: one frame of the spec's 33 ms frame target
        // (§1237). Baseline when this check was written (VW1, 2026-10-02): see docs/design/m12b2-3d-elevations.md §12.3.
        DesktopChecks.Check("Readiness_WindowRenderPlan3d_Under33Ms", () =>
        {
            double? loadBefore = DesktopChecks.LoadAverage1();
            using var fixture = new PlanFixture(tenPoint: true, width: 1440, height: 900);
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (fixture.Controller.Surface is null || fixture.Controller.SurfaceUpdating)
            {
                if (deadline.Elapsed.TotalSeconds > 30) throw new TimeoutException("No mesh for the 3D view");
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Yield();
            }
            fixture.Settle();
            double median = MedianRenderMilliseconds(fixture.Window);
            Console.WriteLine(FormattableString.Invariant($"READINESS-MEASURE WindowRenderPlan3d median {median:F2} ms target 33.00 ms"));
            // Ruling 81: fails at a quiet load, prints READINESS-MISS (no PASS) above the load gate.
            DesktopChecks.RequireFrameBudget("Readiness_WindowRenderPlan3d_Under33Ms", median, 33, loadBefore);
        });
        DesktopChecks.Check("PlanCanvas_CrossingMarker_OnlyWhileReleaseWouldBeRefused", () =>
        {
            // D-2 (docs/reviews/m12b-native.md §3.1, design §0.1 step 6): the marker shows during the drag, never after.
            using var fixture = new PlanFixture(tenPoint: true);
            var plan = fixture.Controller.Planform!;
            var point = plan.Trailing.Points[4];
            var leading = CfdWorkbench.Core.Planform.Probe(plan, point.Eta).LeadingAftMeters;
            double cross = fixture.Canvas.ScreenPoint(point with { Ordinate = leading - .04 }).Y - fixture.Canvas.ScreenPoint(point).Y;
            var field = typeof(PlanCanvas).GetField("advisoryCrossing",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new Exception("Advisory marker field missing");
            bool Marker() => (bool)field.GetValue(fixture.Canvas)!;
            string before = fixture.Controller.AcceptedSource;
            // Bisect the drag distance down to the pixel where the release starts to be refused. At every probe, the marker
            // during the drag must equal the release outcome, and no release leaves it behind.
            bool Probe(double dy)
            {
                fixture.BeginDrag(point);
                fixture.MoveDrag(point, 0, dy);
                bool shown = Marker();
                fixture.ReleaseDrag(point, 0, dy);
                fixture.WaitGesture();
                fixture.Settle();
                bool refused = fixture.Controller.AcceptedSource == before;
                if (shown != refused)
                    throw new Exception($"dy={dy}: marker during the drag={shown}, release refused={refused}");
                if (Marker()) throw new Exception($"dy={dy}: the marker stayed after the release");
                if (!refused) { fixture.Controller.Undo(); fixture.Settle(); }
                return refused;
            }
            // The release check is spanwise-local (docs/design/rounded-wing-tips.md §3.3, Bernstein.CertifyPositiveChord, which
            // replaced the global hull test in Wave 13A): a control point 4 cm past the leading curve need not make the trailing
            // curve cross it. So the refused end starts there and doubles until Core refuses the release.
            double valid = -8, refusedAt = Math.Round(cross);
            if (Probe(valid)) throw new Exception("the bracket's valid end is refused");
            while (!Probe(refusedAt))
            {
                valid = refusedAt;
                refusedAt *= 2;
                if (refusedAt < -1000) throw new Exception("no release refused within 1000 px of the press");
            }
            cross = refusedAt;
            while (valid - refusedAt > 1)
            {
                double mid = Math.Round((valid + refusedAt) / 2);
                if (Probe(mid)) refusedAt = mid; else valid = mid;
            }
            fixture.BeginDrag(point);
            fixture.MoveDrag(point, 0, cross);
            if (!Marker()) throw new Exception("no marker on a crossing drag");
            fixture.MoveDrag(point, 0, -8);
            if (Marker()) throw new Exception("the marker stayed after the drag moved back to a valid position");
            fixture.MoveDrag(point, 0, cross);
            fixture.KeyDown(Key.Escape);
            fixture.WaitGesture();
            fixture.Settle();
            if (Marker()) throw new Exception("the marker stayed after Escape");
            fixture.ReleaseDrag(point, 0, cross);
        });
        DesktopChecks.Check("RebuildPopover_StepperReadoutsFromCore", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var area = fixture.Host.ModelView;
            area.BeginRebuild("trailing", fixture.Canvas);
            var popover = area.RebuildPanel;
            var core = fixture.Controller.PreviewRebuilds("trailing").Single(item => item.Count == 4);
            if (popover.Count != 4 || popover.Preview?.MaxChange != core.MaxChange ||
                !popover.ReadoutText.Contains("Area", StringComparison.Ordinal) ||
                !popover.ReadoutText.Contains((core.AreaAfterSquareMeters * 10000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
                throw new Exception("Rebuild readouts did not come from Core preview, including area");
            var readouts = popover.FindControl<Grid>("ReadoutGrid");
            if (readouts is null || readouts.ColumnDefinitions.Count != 2 ||
                readouts.Children.OfType<TextBlock>().Count() != 14)
                throw new Exception("Rebuild readouts are not seven two-column description rows");
        });
        DesktopChecks.Check("Properties_RebuildLink_OpensCurvePopover", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[5];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            fixture.Settle();
            var link = fixture.Host.Properties.GetLogicalDescendants().OfType<HyperlinkButton>()
                .FirstOrDefault(item => item.Name == "Link_r_rebuild");
            if (link is null) throw new Exception("Curve group has no Rebuild link");
            link.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: the Rebuild link opens the popover; it starts no command
            if (!fixture.Host.ModelView.RebuildPanel.IsVisible)
                throw new Exception("Properties Rebuild link did not open the curve popover");
        });
        DesktopChecks.Check("PlanCanvas_BackspaceOrDelete_RemovesSelectedControlSelectsNearest", () =>
        {
            foreach (var key in new[] { Key.Back, Key.Delete })
            {
                using var fixture = new PlanFixture(tenPoint: true);
                var point = fixture.Controller.Planform!.Trailing.Points.First(item => item.Role == PointRole.Control);
                fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
                fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
                if (!fixture.KeyDown(key)) throw new Exception($"{key} was not handled by Plan");
                fixture.WaitGesture();
                if (fixture.Controller.Planform!.Trailing.Points.Count != 9 ||
                    fixture.Controller.Selection is not Selection.Points { Items.Count: 1 } selected ||
                    selected.Items[0].VertexId == point.Id)
                    throw new Exception($"{key} did not remove the selected control and select its survivor");
            }
        });

        DesktopChecks.Check("Properties_BackspaceInTextField_EditsTextNotPoint", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[5];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            fixture.Settle();
            var field = PropertiesViewTests.Need<TextBox>(fixture.Host.Properties, "PointSpanInput");
            field.Text = "250";
            field.CaretIndex = 3;
            field.Focus();
            var key = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = field, Key = Key.Back };
            field.RaiseEvent(key);
            fixture.Settle();
            if (fixture.Controller.CurveFor("trailing")?.Points.Count != 10 || field.Text != "25")
                throw new Exception("Backspace did not edit the focused field while preserving the point");
        });

        DesktopChecks.Check("RebuildPopover_CancelAndEscape_NoRowBytesAndFreshnessUnchanged", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            string before = fixture.Controller.AcceptedSource;
            bool undo = fixture.Controller.CanUndo;
            var panel = fixture.Host.ModelView.RebuildPanel;
            fixture.Host.ModelView.BeginRebuild("trailing", fixture.Canvas);
            panel.Close(false);
            if (panel.IsVisible || fixture.Canvas.RebuildPreview is not null || fixture.Controller.AcceptedSource != before ||
                fixture.Controller.CanUndo != undo) throw new Exception("Cancel wrote a row or retained the preview");
            fixture.Host.ModelView.BeginRebuild("trailing", fixture.Canvas);
            var count = panel.FindControl<TextBox>("CountInput")!;
            count.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = count, Key = Key.Escape });
            if (panel.IsVisible || fixture.Controller.AcceptedSource != before)
                throw new Exception("Escape changed the source or left the popover open");
        });

        DesktopChecks.Check("RebuildPopover_ReturnApplies_OneUndoRowPointSelectionCleared", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[5];
            fixture.Canvas.SelectPoint(new PointRef(point.Curve, point.Id), false, false);
            string before = fixture.Controller.AcceptedSource;
            var panel = fixture.Host.ModelView.RebuildPanel;
            fixture.Host.RunCommand("point.rebuild").GetAwaiter().GetResult();
            if (!panel.IsVisible) throw new Exception("Edit Rebuild did not open");
            Task applied = panel.ApplyAsync();
            for (int i = 0; i < 400 && !applied.IsCompleted; i++)
            { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
            applied.GetAwaiter().GetResult();
            fixture.Settle();
            if (panel.IsVisible || fixture.Controller.Planform!.Trailing.Points.Count != 4 ||
                fixture.Controller.Selection is Selection.Points || fixture.Controller.AcceptedSource == before ||
                !fixture.Controller.CanUndo)
                throw new Exception("Rebuild did not apply and clear selection as one edit");
            fixture.Controller.Undo();
            if (fixture.Controller.AcceptedSource != before) throw new Exception("One Undo did not restore Rebuild source");
        });

        DesktopChecks.Check("RebuildPopover_FocusReturnsToPlanOnClose", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            fixture.Host.ModelView.BeginRebuild("trailing", fixture.Canvas);
            fixture.Host.ModelView.RebuildPanel.Close(false);
            fixture.Settle();
            if (!fixture.Canvas.IsFocused) throw new Exception("Plan did not regain focus after popover close");
        });

        DesktopChecks.Check("RebuildPopover_TypedCountOutOfRange_FieldErrorNothingChanged", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            string before = fixture.Controller.AcceptedSource;
            fixture.Host.ModelView.BeginRebuild("trailing", fixture.Canvas);
            var panel = fixture.Host.ModelView.RebuildPanel;
            panel.SetCount(11);
            if (panel.FieldError != "Enter a whole number from 4 to 10." ||
                fixture.Controller.AcceptedSource != before)
                throw new Exception("Out-of-range count was not refused in the field");
        });

        DesktopChecks.Check("PlanCanvas_ArrowOnHandle_MovesHandleWithCoMotion", () =>
        {
            using var fixture = new PlanFixture(tenPoint: true);
            var point = fixture.Controller.Planform!.Trailing.Points[4];
            Task.Run(() => fixture.Controller.ApplyPointCommandAsync(new PointCommand.MakeAnchor(point.Curve, point.Id)))
                .GetAwaiter().GetResult();
            fixture.Settle();
            var handles = fixture.Controller.Planform!.Trailing.Points.Where(item => item.AnchorId == point.Id).ToArray();
            var handle = handles[0];
            fixture.Canvas.FocusPoint(new PointRef(handle.Curve, handle.Id));
            fixture.KeyDown(Key.Down);
            fixture.KeyUp(Key.Down);
            fixture.WaitGesture();
            var after = fixture.Controller.Planform!.Trailing.Points.Single(item => item.Id == handle.Id);
            if (after.Ordinate == handle.Ordinate)
                throw new Exception("Arrow did not move the focused handle");
            var partner = fixture.Controller.Planform!.Trailing.Points.Single(item => item.Id == handles[1].Id);
            if (partner.Ordinate == handles[1].Ordinate)
                throw new Exception("Smooth opposite handle did not co-move");
        });

        DesktopChecks.Check("PlanCanvas_SecondaryClickPoint_SelectsAndOpensPointMenu", () =>
        {
            // D-3 (docs/reviews/m12b-native.md §3.1, design §11.3 Point type row): Control-click is a secondary click on
            // macOS; it and right-click select the point and open its menu. Shift+F10 and the menu key do the same.
            using var fixture = new PlanFixture();
            var controls = fixture.Controller.Planform!.Trailing.Points.Where(p => p.Role == PointRole.Control).ToArray();
            var point = controls[0];
            var other = controls[^1];
            ContextMenu Open(string how)
            {
                if (fixture.Controller.Selection is not Selection.Points selected || selected.Items.Count != 1 ||
                    selected.Items[0].VertexId != point.Id)
                    throw new Exception(how + " did not select the point alone");
                if (fixture.Canvas.ContextMenu is not { IsOpen: true } menu) throw new Exception(how + " opened no point menu");
                var items = menu.Items.OfType<MenuItem>().ToArray();
                string rows = string.Join(" | ", items.Select(item => $"{item.Header}:{item.IsEnabled}"));
                if (rows != "Make Anchor Point:True | Make Control Point:False | Tangent:False | Remove Point:True | Rebuild Trailing Edge…:True | Fit:True")
                    throw new Exception(how + " menu rows: " + rows);
                string tangents = string.Join(" | ", items[2].Items.OfType<MenuItem>().Select(item => item.Header));
                if (tangents != "Smooth | Symmetric | Corner") throw new Exception(how + " tangent rows: " + tangents);
                return menu;
            }
            void Close(ContextMenu menu) { menu.Close(); fixture.Settle(); }
            fixture.Press(other);
            fixture.Press(point, KeyModifiers.Control);
            if (OperatingSystem.IsMacOS()) Close(Open("Control-click"));
            else if (fixture.Controller.Selection is not Selection.Points { Items.Count: 2 })
                throw new Exception("Ctrl-click no longer toggles on Windows");
            fixture.Press(other);
            fixture.DragAt(fixture.Canvas.ScreenPoint(point), default, MouseButton.Right, KeyModifiers.None);
            Close(Open("Right-click"));
            fixture.Press(other);
            fixture.Canvas.FocusPoint(new PointRef(point.Curve, point.Id));
            fixture.KeyDown(Key.F10, KeyModifiers.Shift);
            Close(Open("Shift+F10"));
            fixture.KeyDown(Key.Apps);
            var bound = Open("Context-menu key");
            bound.Items.OfType<MenuItem>().First().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            for (int i = 0; i < 400 && fixture.Controller.Planform!.Trailing.Points.Single(p => p.Id == point.Id).Role != PointRole.Anchor; i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            if (fixture.Controller.Planform!.Trailing.Points.Single(p => p.Id == point.Id).Role != PointRole.Anchor)
                throw new Exception("Make Anchor Point did not run point.make-anchor");
        });
    }

    // One warm-up render, then the median of nine; each frame is a fresh RenderTargetBitmap of the visual's size.
    private static double MedianRenderMilliseconds(Visual visual)
    {
        var size = new PixelSize((int)visual.Bounds.Width, (int)visual.Bounds.Height);
        var times = new List<double>();
        for (int frame = 0; frame < 10; frame++)
        {
            using var bitmap = new RenderTargetBitmap(size);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bitmap.Render(visual);
            if (frame > 0) times.Add(watch.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        return times[times.Count / 2];
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 10; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static double Contrast((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        static double Linear(byte channel)
        {
            double value = channel / 255d;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        static double L((byte R, byte G, byte B) color) =>
            .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        double first = L(a), second = L(b);
        return (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
    }

    private sealed class PlanFixture : IDisposable
    {
        public WorkbenchController Controller { get; }
        private readonly List<(byte[] Bytes, string Basis, long Generation, TaskCompletionSource<SurfaceView> Gate)> held = [];
        private readonly bool holdSurfaces;
        public ShellHost Host { get; }
        public Window Window { get; }
        public PlanCanvas Canvas => Host.ModelView.FindControl<PlanCanvas>("PlanCanvas")!;
        private byte[]? frameBytes;
        private int frameStride;
        private int frameWidth;
        private int frameHeight;
        private Pointer? dragPointer;

        public PlanFixture(bool newFoil = false, double width = 1280, double height = 800,
            ThemeVariant? theme = null, bool tenPoint = false, byte[]? source = null, bool Held = false, CfdWorkbench.Persistence.PreferenceStore? preferences = null)
        {
            holdSurfaces = Held;
            Controller = new WorkbenchController(surfaceCompute: Held ? HeldCompute : null);
            if (source is not null) Task.Run(() => Controller.OpenFoilAsync(source, "Crossing preview")).GetAwaiter().GetResult();
            else if (tenPoint) Task.Run(() => Controller.OpenFoilAsync(DesktopChecks.TenPointFoil(), "New foil 10")).GetAwaiter().GetResult();
            else if (newFoil) Task.Run(() => Controller.NewFoilAsync()).GetAwaiter().GetResult();
            else Task.Run(() => Controller.OpenExampleAsync()).GetAwaiter().GetResult();
            Host = new ShellHost(Controller, preferences);
            Window = new Window { Content = Host, Width = width, Height = height,
                RequestedThemeVariant = theme ?? ThemeVariant.Light };
            Window.Show();
            Settle();
            AssertGlyphPixel(Controller.Planform!.Trailing.Points[Controller.Planform.Trailing.Points.Count / 2]);
        }

        private readonly Dictionary<PointView, Point> screenMemo = new();

        /// <summary>The mesh seam under <c>Held</c>: no surface job completes until <see cref="ReleaseHeld"/>.</summary>
        private Task<SurfaceView> HeldCompute(byte[] source, string basis, long generation, CancellationToken cancellation)
        {
            var gate = new TaskCompletionSource<SurfaceView>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (held) held.Add((source, basis, generation, gate));
            return gate.Task;
        }

        public void ReleaseHeld()
        {
            lock (held)
            {
                foreach (var (bytes, basis, generation, gate) in held)
                    gate.TrySetResult(Placement.Surface(bytes, basis, generation, CancellationToken.None));
                held.Clear();
            }
        }

        public void Settle()
        {
            PlanCanvasTests.Settle(Window);
            frameBytes = null;
            screenMemo.Clear();
        }

        public void Press(PointView point, KeyModifiers modifiers = KeyModifiers.None)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var position = Canvas.TranslatePoint(Canvas.ScreenPoint(point), Window)
                ?? throw new Exception("Point has no window coordinate");
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, pointer, Window, position, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                modifiers));
            Canvas.RaiseEvent(new PointerReleasedEventArgs(Canvas, pointer, Window, position, 2,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
                modifiers, MouseButton.Left));
            Settle();
        }

        public void ClickAt(Point local)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var position = Canvas.TranslatePoint(local, Window)!.Value;
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, pointer, Window, position, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None));
            Canvas.RaiseEvent(new PointerReleasedEventArgs(Canvas, pointer, Window, position, 2,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
                KeyModifiers.None, MouseButton.Left));
            Settle();
        }

        /// <summary>Press with <paramref name="button"/> at a canvas point, move by <paramref name="by"/>, then release (or Escape first).</summary>
        public void DragAt(Point local, Vector by, MouseButton button, KeyModifiers modifiers, bool escapeBeforeRelease = false)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var (raw, kind, released) = button switch
            {
                MouseButton.Middle => (RawInputModifiers.MiddleMouseButton, PointerUpdateKind.MiddleButtonPressed, PointerUpdateKind.MiddleButtonReleased),
                MouseButton.Right => (RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed, PointerUpdateKind.RightButtonReleased),
                _ => (RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed, PointerUpdateKind.LeftButtonReleased)
            };
            var start = Canvas.TranslatePoint(local, Window)!.Value;
            var end = Canvas.TranslatePoint(local + by, Window)!.Value;
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, pointer, Window, start, 1,
                new PointerPointProperties(raw, kind), modifiers));
            Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, pointer, Window, end, 2,
                new PointerPointProperties(raw, PointerUpdateKind.Other), modifiers));
            Settle();
            if (escapeBeforeRelease) KeyDown(Key.Escape);
            Canvas.RaiseEvent(new PointerReleasedEventArgs(Canvas, pointer, Window, end, 3,
                new PointerPointProperties(RawInputModifiers.None, released), modifiers, button));
            Settle();
        }

        public void DoubleClick(PointView point)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var position = Canvas.TranslatePoint(Canvas.ScreenPoint(point), Window)!.Value;
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, pointer, Window, position, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None, 2));
            Settle();
        }

        public void DoubleClickAt(Point local)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var position = Canvas.TranslatePoint(local, Window)!.Value;
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, pointer, Window, position, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None, 2));
            Settle();
        }

        public bool KeyDown(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            var args = new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Source = Canvas,
                Key = key,
                KeyModifiers = modifiers
            };
            Canvas.RaiseEvent(args);
            Settle();
            return args.Handled;
        }

        public void KeyUp(Key key)
        {
            Canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent,
                Source = Canvas, Key = key });
            Settle();
        }

        public void WaitGesture()
        {
            for (int i = 0; i < 400 && Controller.Gesture != GestureState.Idle; i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            if (Controller.Gesture != GestureState.Idle) throw new Exception("Gesture did not complete");
        }

        public void ParkAndHover(PointView point)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerExitedEvent, Canvas, pointer, Window,
                new Point(-100, -100), 1, default, KeyModifiers.None));
            var position = Canvas.TranslatePoint(Canvas.ScreenPoint(point) + new Vector(0, 30), Window)!.Value;
            Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, pointer, Window,
                position, 2, default, KeyModifiers.None));
            Settle();
        }

        public void BeginDrag(PointView point)
        {
            dragPointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var position = Canvas.TranslatePoint(Canvas.ScreenPoint(point), Window)!.Value;
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, dragPointer, Window, position, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None));
        }

        public void MoveDrag(PointView origin, double dx, double dy, KeyModifiers modifiers = KeyModifiers.None)
        {
            var position = Canvas.TranslatePoint(Canvas.ScreenPoint(origin) + new Vector(dx, dy), Window)!.Value;
            Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, dragPointer!, Window,
                position, 2, default, modifiers));
            Settle();
        }

        public void ReleaseDrag(PointView origin, double dx, double dy)
        {
            var position = Canvas.TranslatePoint(Canvas.ScreenPoint(origin) + new Vector(dx, dy), Window)!.Value;
            Canvas.RaiseEvent(new PointerReleasedEventArgs(Canvas, dragPointer!, Window, position, 3,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
                KeyModifiers.None, MouseButton.Left));
            dragPointer!.Dispose();
            dragPointer = null;
            Settle();
        }

        public (byte R, byte G, byte B) RgbAtPoint(PointView point) => RgbNear(point, 0, 0);

        // Empty viewport: above the model-area navbar, which covers the bottom 10–40 px at the area's centre (DR-VIEW-7 track).
        public (byte R, byte G, byte B) BackgroundPixel() => RgbAtCanvas(Canvas.Bounds.Width / 2 + 40,
            Canvas.Bounds.Height - 60);

        public (byte R, byte G, byte B) RgbNear(PointView point, int dx, int dy)
        {
            // PlanCanvas.ScreenPoint costs about 0.5 ms (it re-reads the planform, which re-parses the source), and the glyph
            // assertion and the ring probes ask for one point's position hundreds of times. A point's position is stable between
            // two Settle calls (Settle resets this), so it is asked once per point (B5, DESKTOP-HARNESS-GROWTH).
            if (!screenMemo.TryGetValue(point, out var position)) screenMemo[point] = position = Canvas.ScreenPoint(point);
            return RgbAtCanvas(position.X + dx, position.Y + dy);
        }

        public (byte R, byte G, byte B) RgbAtWindow(double x, double y)
        {
            if (frameBytes is null) Capture();
            int column = Math.Clamp((int)Math.Round(x), 0, frameWidth - 1), row = Math.Clamp((int)Math.Round(y), 0, frameHeight - 1);
            int offset = row * frameStride + column * 4;
            return (frameBytes![offset + 2], frameBytes[offset + 1], frameBytes[offset]);
        }

        public (byte R, byte G, byte B) RgbAtCanvas(double canvasX, double canvasY)
        {
            var position = Canvas.TranslatePoint(new Point(canvasX, canvasY), Window)
                ?? throw new Exception("Canvas position is not translated into the realized window");
            if (frameBytes is null) Capture();
            int x = Math.Clamp((int)Math.Round(position.X), 0, frameWidth - 1);
            int y = Math.Clamp((int)Math.Round(position.Y), 0, frameHeight - 1);
            int offset = y * frameStride + x * 4;
            return (frameBytes![offset + 2], frameBytes[offset + 1], frameBytes[offset]);
        }

        private void Capture()
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)Window.Bounds.Width, (int)Window.Bounds.Height));
            bitmap.Render(Window);
            using var pixels = new WriteableBitmap(bitmap.PixelSize, new Vector(96, 96), PixelFormats.Bgra8888,
                AlphaFormat.Unpremul);
            using var frame = pixels.Lock();
            bitmap.CopyPixels(frame, AlphaFormat.Unpremul);
            frameStride = frame.RowBytes;
            frameWidth = bitmap.PixelSize.Width;
            frameHeight = bitmap.PixelSize.Height;
            frameBytes = new byte[frameStride * frameHeight];
            Marshal.Copy(frame.Address, frameBytes, 0, frameBytes.Length);
        }

        public byte[] FrameSnapshot()
        {
            if (frameBytes is null) Capture();
            return (byte[])frameBytes!.Clone();
        }

        public void AssertGlyphPixel(PointView point)
        {
            var background = BackgroundPixel();
            double contrast = 0;
            for (int dx = -7; dx <= 7; dx++)
            for (int dy = -7; dy <= 7; dy++)
                contrast = Math.Max(contrast, Contrast(RgbNear(point, dx, dy), background));
            if (contrast < 3)
                throw new Exception($"{point.Curve} point {point.Index} is not rendered with 3:1 contrast: {contrast:F2}, screen {Canvas.ScreenPoint(point)}");
        }

        public void Dispose()
        {
            if (holdSurfaces) ReleaseHeld();
            Window.Close();
            for (int i = 0; i < 10; i++) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Controller.Dispose();
        }
    }
}
