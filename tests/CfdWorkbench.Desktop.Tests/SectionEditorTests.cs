using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Desktop;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

// M1.2c EDT suite (docs/design/m12c-section-editor.md §12.4): registered empty by the PRE track; EDT adds the named checks.
public static class SectionEditorTests
{
    private static void Wait(Task task)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("Section editor setup did not complete");
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        task.GetAwaiter().GetResult();
    }

    public static void Run()
    {
        Capture();
        DesktopChecks.Check("SectionEditor_RefusedPairedRefit_MarkerAtMaximum", () =>
        {
            var profile = new CfdWorkbench.Core.ProfileView("test", "test",
                [new("upper", "u0", 0, 0, true), new("upper", "u1", 1, 0, true)],
                [new("lower", "l0", 0, 0, true), new("lower", "l1", 1, 0, true)],
                [new(0, 0), new(1, 0)], [new(0, 0), new(1, 0)], "closed");
            var canvas = new SectionCanvas
            {
                Profile = profile, Width = 800, Height = 400,
                BackgroundBrush = Brushes.Black, FoilBrush = Brushes.White,
                StationBrush = Brushes.Gray, DangerBrush = Brushes.Red,
                RefitMarker = new Point(.47, -.07)
            };
            var window = new Window { Content = canvas, Width = 800, Height = 400 };
            window.Show();
            using var pixels = PropertiesCellsTests.Render(window, 1);
            var local = canvas.ModelToScreen(.47, -.07);
            var centre = canvas.TranslatePoint(local, window)!.Value;
            int red = 0;
            for (int y = (int)centre.Y - 7; y <= (int)centre.Y + 7; y++)
                for (int x = (int)centre.X - 7; x <= (int)centre.X + 7; x++)
                {
                    var colour = pixels.At(x, y);
                    if (colour.R > 160 && colour.G < 100 && colour.B < 100) red++;
                }
            window.Close();
            if (red < 6) throw new Exception($"No red refusal marker at the reported position: {red} pixels");
        });
        DesktopChecks.Check("SectionEditor_ReturnOnSelectedStation_ModeShown", () =>
        {
            using var controller = new WorkbenchController();
            Wait(controller.OpenExampleAsync());
            var station = controller.Inspection!.Authored.Assignments[0];
            controller.Select(new Selection.Station(0, station.Eta));
            var area = new ModelArea();
            area.PlanCanvas.Controller = controller;
            var window = new Window { Content = area, Width = 1280, Height = 800 };
            window.Show();
            area.ShowFoilOpen(true);
            area.SideElevation.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Source = area.SideElevation,
                Key = Key.Return   // settle-only: EnterSectionAsync sets Section on the UI thread before it returns; the check reads Section and Mode
            });
            var mode = area.GetType().GetProperty("Mode")?.GetValue(area)?.ToString();
            if (controller.Section is null || mode != "Section")
                throw new Exception($"Selected-station Return did not show section mode: {mode ?? "missing"}");
            Dispatcher.UIThread.RunJobs();
            if (!area.GetVisualDescendants().OfType<SectionCanvas>().Any(canvas => canvas.IsEffectivelyVisible && canvas.Bounds.Width > 0))
                throw new Exception("Section canvas is not visible in the model area");
            window.Close();
        });

        using var fixture = new Fixture();
        DesktopChecks.Check("SectionEditor_ModeBar_NamesStationAndScopeChip", () =>
        {
            fixture.Reset();
            // §0.1 step 2: "Editing Root section · Shared with Tip · Make unique to Root".
            if (fixture.Text("ModeTitle").Text != "Editing Root section" || fixture.Text("ScopeChip").Text != "Shared with Tip · " ||
                fixture.Text("ScopeChipLinkText").Text != "Make unique to Root" || !fixture.Button("ScopeChipLink").IsEffectivelyVisible)
                throw new Exception($"Mode title or scope chip does not name the active Root section: '{fixture.Text("ModeTitle").Text}', '{fixture.Text("ScopeChip").Text}{fixture.Text("ScopeChipLinkText").Text}'");
            if (!fixture.Button("ModeFinishButton").IsEffectivelyVisible || !fixture.Button("ModeCancelButton").IsEffectivelyVisible)
                throw new Exception("Mode actions are not in the realized surface");
        });
        DesktopChecks.Check("SectionView_Drag_HidesLinesFromFirstMovement", () =>
        {
            fixture.Reset();
            void Draw() { fixture.Canvas.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); using var frame = PropertiesCellsTests.Render(fixture.Window, 1); }
            (int Outline, int Camber) Lines() { Draw(); return (fixture.Canvas.DrawnStationOutline.Count, fixture.Canvas.DrawnCamberLine.Count); }
            if (Lines() is not (2, > 100)) throw new Exception($"at rest: {Lines()}");
            var before = fixture.Canvas.DrawnCamberLine.ToArray();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var from = fixture.Local(point);
            var pointer = fixture.Press(from);
            if (Lines() is not (2, > 100)) throw new Exception($"the press that selects hid them: {Lines()}");
            fixture.Move(pointer, from + new Vector(0, -20));
            if (Lines() is not (0, 0)) throw new Exception($"while the point moves: {Lines()}");
            fixture.Release(pointer, from + new Vector(0, -20));
            WaitUntil(() => fixture.Controller.Section is { Draft.StepCount: 1, Assessment: not null } && !fixture.Controller.SectionStepPending);
            if (Lines() is not (2, > 100)) throw new Exception($"after the release: {Lines()}");
            // CamberLine_AfterPointDrag_IsTheNewStepsSamples: raising the upper surface moved the line, to Core's samples of the new step.
            var draft = fixture.Controller.Section!.Draft;
            var sample = Placement.Sections(draft.Bytes, [0], Enumerable.Range(0, 201).Select(index => (1 - Math.Cos(Math.PI * index / 200)) / 2).ToArray(), CancellationToken.None)[0];
            var after = fixture.Canvas.DrawnCamberLine;
            for (int index = 0; index < after.Count; index++)
                if (!(Point.Distance(after[index], fixture.Canvas.ModelToScreen(sample.X[index], sample.Camber[index])) <= 1e-6)) throw new Exception($"point {index} is not the new step's sample");
            if (!(before.Zip(after).Select(pair => Math.Abs(pair.First.Y - pair.Second.Y)).Aggregate(Math.Max) >= 1)) throw new Exception("the drag did not move the camber line");
        });
        DesktopChecks.Check("SectionEditor_StripThumbnail_WholeOutlineLiesInsideItsBox", () =>
        {
            fixture.Reset();
            fixture.Window.UpdateLayout();
            var box = fixture.View.GetVisualDescendants().OfType<SectionThumb>().First().Bounds.Size;
            if (!(box.Width > 16) || !(box.Height > 0)) throw new Exception($"no box: {box}");
            foreach (double thickness in new[] { 0.09, 0.20 })
                foreach (double camber in new[] { 0, 0.02, 0.06, -0.04 })
                {
                    double Half(double x) => thickness * 5 * (0.2969 * Math.Sqrt(x) - 0.1260 * x - 0.3516 * x * x + 0.2843 * x * x * x - 0.1036 * x * x * x * x);
                    var xs = Enumerable.Range(0, 101).Select(index => (1 - Math.Cos(Math.PI * index / 100)) / 2).ToArray();
                    ProfilePoint[] Side(double sign) => xs.Select(x => new ProfilePoint(x, 4 * camber * x * (1 - x) + sign * Half(x))).ToArray();
                    var profile = new CfdWorkbench.Core.ProfileView("t", "t", [], [], Side(1), Side(-1), "closed");
                    var points = SectionThumb.Outline(profile, box).SelectMany(curve => curve).ToArray();
                    // The stroke is 1.5 px wide, so its middle stays that far inside.
                    if (points.Any(point => !(point.X >= 0.75) || !(point.X <= box.Width - 0.75) || !(point.Y >= 0.75) || !(point.Y <= box.Height - 0.75)))
                        throw new Exception($"t/c {thickness:P0}, camber {camber:P0}: y {points.Min(point => point.Y):F1} to {points.Max(point => point.Y):F1} in a box {box.Height:F1} high");
                }
        });
        DesktopChecks.Check("SectionEditor_StripThumbnails_OnePerStationCurrentMarked", () =>
        {
            fixture.Reset();
            int count = fixture.Controller.Inspection!.Authored.Assignments.Count;
            var strip = fixture.View.FindControl<StackPanel>("StationStrip")!;
            if (strip.Children.Count != count) throw new Exception("Station strip count differs from authored assignments");
            var first = (Button)strip.Children[0];
            string help = Avalonia.Automation.AutomationProperties.GetHelpText(first) ?? "";
            if (!help.Contains("chord") || !help.Contains("t/c") || first.GetVisualDescendants().OfType<SectionThumb>().SingleOrDefault()?.Profile is null ||
                Avalonia.Automation.AutomationProperties.GetItemStatus(first) != "current")
                throw new Exception("Current station thumbnail lacks chord, t/c, or current state");
        });
        DesktopChecks.Check("SectionEditor_PlateAndProbe_SayDisplay", () =>
        {
            fixture.Reset();
            if (!fixture.Text("ModePlate").Text!.Contains("display") ||
                !fixture.Text("ModeProbe").Text!.Contains("display", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Plate and probe do not state display provenance");
        });
        DesktopChecks.Check("SectionEditor_FocusedPoint_AccessibleNameSurfaceIndexTypeXY", () =>
        {
            fixture.Reset();
            var names = fixture.Canvas.AccessibleTexts;
            if (!names.Any(name => name.Contains("upper surface · point 1 · Anchor · x") && name.Contains("% c · y") && name.EndsWith("% c")))
                throw new Exception("Focused section point has no surface/index/type/x/y accessible name");
        });
        DesktopChecks.Check("SectionEditor_ArrowRun_OneStepOnKeyUp", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            fixture.Select(point);
            int cursor = fixture.Controller.Section!.Draft.Cursor;
            for (int i = 0; i < 3; i++) fixture.Key(Key.Right);
            if (fixture.Controller.Section!.Draft.Cursor != cursor) throw new Exception("Arrow run committed before KeyUp");
            fixture.KeyUp(Key.Right);
            WaitUntil(() => fixture.Controller.Section!.Draft.Cursor == cursor + 1);
            var moved = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            if (!(Math.Abs(moved.SpanMeters - point.SpanMeters - .003) <= 1e-8))
                throw new Exception("Arrow run did not accumulate three nudges into one step");
        });
        // release-freeze: after the key that begins the run (one refresh, as a press), a nudge only records its target. Each
        // key used to refresh the whole shell (~209 ms a key under load). The run still accumulates (D-7) into one step.
        DesktopChecks.Check("SectionEditor_NudgeRun_NoShellRefreshPerKey", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            fixture.Select(point);
            Dispatcher.UIThread.RunJobs();
            int cursor = fixture.Controller.Section!.Draft.Cursor;
            fixture.Key(Key.Up);
            Dispatcher.UIThread.RunJobs();
            fixture.SettleSurface();
            string? notified = null;
            using (var probe = new NotifyProbe(fixture.Controller))
            {
                for (int i = 0; i < 4; i++)
                {
                    fixture.Key(Key.Up);
                    Dispatcher.UIThread.RunJobs();
                }
                if (probe.Count != 0) notified = $"Four nudge keys raised {probe.Count} controller changes; the shell refreshed per key: {probe.Describe()}";
            }
            if (notified is not null) throw new Exception(notified);
            if (fixture.Controller.Section!.Draft.Cursor != cursor) throw new Exception("The nudge run committed before KeyUp");
            fixture.KeyUp(Key.Up);
            WaitUntil(() => fixture.Controller.Section!.Draft.Cursor == cursor + 1 && fixture.Controller.Section.Assessment is not null);
            var moved = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            if (!(Math.Abs(moved.Ordinate - point.Ordinate - .005) <= 1e-8))
                throw new Exception($"Five nudges moved y by {moved.Ordinate - point.Ordinate:G6}, not 0.005 in one step");
        });
        DesktopChecks.Check("SectionEditor_BracketKeys_WalkInOrder", () =>
        {
            fixture.Reset();
            var points = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points;
            fixture.Select(points[0]);
            fixture.Key(Key.OemCloseBrackets);
            if (fixture.Canvas.SelectedVertex != ("upper", points[1].Id)) throw new Exception("] did not select next section point");
            fixture.Key(Key.OemOpenBrackets);
            if (fixture.Canvas.SelectedVertex != ("upper", points[0].Id)) throw new Exception("[ did not select prior section point");
        });
        DesktopChecks.Check("SectionEditor_ThicknessX2_DrawingOnlyValuesUnchanged", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var before = fixture.Canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
            var bytes = fixture.Controller.Section!.Draft.Bytes.ToArray();
            fixture.View.FindControl<ToggleButton>("ThicknessToggle")!.IsChecked = true;
            fixture.Canvas.ThicknessDoubled = true;
            var after = fixture.Canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
            if (!(Math.Abs(after.Y - fixture.Canvas.Bounds.Height / 2) > Math.Abs(before.Y - fixture.Canvas.Bounds.Height / 2) * 1.9) ||
                !fixture.Controller.Section!.Draft.Bytes.SequenceEqual(bytes))
                throw new Exception("Thickness ×2 changed values or failed to double drawing height");
            fixture.View.FindControl<ToggleButton>("ThicknessToggle")!.IsChecked = false;
            fixture.Canvas.ThicknessDoubled = false;
        });
        DesktopChecks.Check("SectionEditor_CombAutoScale_ClippedTeethMarked", () =>
        {
            fixture.Reset();
            using var pixels = PropertiesCellsTests.Render(fixture.Window, 1);
            if (!(fixture.Canvas.CombScale > 0) || fixture.Canvas.CombClippedCount < 0)
                throw new Exception("The rendered comb did not compute its automatic scale");
        });
        // UXR (marine-CAD re-review): §11.2 "teeth point outward" — on the convex 20–60 % chord span of the Example section,
        // every upper tooth rises off the curve and every lower tooth drops off it, away from the chord line.
        DesktopChecks.Check("SectionEditor_Comb_TeethPointOutward", () =>
        {
            fixture.Reset();
            fixture.Canvas.Fit();
            using var pixels = PropertiesCellsTests.Render(fixture.Window, 1);
            double from = fixture.Canvas.ModelToScreen(.2, 0).X, to = fixture.Canvas.ModelToScreen(.6, 0).X;
            double chord = fixture.Canvas.ModelToScreen(0, 0).Y;
            var span = fixture.Canvas.CombTeeth.Where(tooth => tooth.Start.X >= from && tooth.Start.X <= to &&
                Point.Distance(tooth.Start, tooth.Tip) > 1).ToArray();
            var inward = span.Where(tooth => tooth.Start.Y < chord ? tooth.Tip.Y > tooth.Start.Y : tooth.Tip.Y < tooth.Start.Y).ToArray();
            if (span.Length < 10 || inward.Length > 0)
                throw new Exception($"Comb teeth point into the foil: {inward.Length} of {span.Length} on 20–60 % chord");
        });
        DesktopChecks.Check("SectionEditor_ProbeFollowsPointer_PlacedMmAtStation", () =>
        {
            fixture.Reset();
            using var pointer = fixture.NewPointer();
            fixture.Move(pointer, fixture.Canvas.ModelToScreen(.42, 0));
            string text = fixture.Text("ModeProbe").Text ?? "";
            if (!text.StartsWith("Display · pointer x 42.00 %", StringComparison.Ordinal) || !text.Contains(" · at Root ") ||
                !text.Contains(" mm (") || !text.EndsWith("% t/c)", StringComparison.Ordinal))
                throw new Exception("Pointer probe did not report x, placed millimetres at Root, and display provenance: " + text);
        });
        DesktopChecks.Check("SectionCanvas_DragUpperPoint_StepAppliedInController", () =>
        {
            fixture.Reset();
            var upper = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points;
            var point = upper[3];
            var from = fixture.Canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
            var to = fixture.Canvas.ModelToScreen(point.SpanMeters + .01, point.Ordinate);
            int cursor = fixture.Controller.Section!.Draft.Cursor;
            var pointer = fixture.Press(from);
            fixture.Move(pointer, to);
            fixture.Release(pointer, to);
            WaitUntil(() => fixture.Controller.Section!.Draft.Cursor == cursor + 1);
            var changedUpper = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var changedLower = fixture.Controller.SectionCurve(SurfaceSide.Lower)!.Points[3];
            if (!(Math.Abs(changedUpper.SpanMeters - point.SpanMeters - .01) <= 1e-8) ||
                !(Math.Abs(changedLower.SpanMeters - changedUpper.SpanMeters) <= 1e-10))
                throw new Exception("Drag did not append a paired controller step");
        });
        DesktopChecks.Check("SectionEditor_DragUnderPointer_WithinTwoPixels", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var from = fixture.Canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
            var to = fixture.Canvas.ModelToScreen(point.SpanMeters + .015, point.Ordinate + .01);
            var pointer = fixture.Press(from);
            fixture.Move(pointer, to);
            using (var pixels = PropertiesCellsTests.Render(fixture.Window, 1))
            {
                var centre = fixture.Canvas.TranslatePoint(to, fixture.Window)!.Value;
                int coloured = 0;
                for (int y = (int)centre.Y - 2; y <= (int)centre.Y + 2; y++)
                    for (int x = (int)centre.X - 2; x <= (int)centre.X + 2; x++)
                    {
                        var colour = pixels.At(x, y);
                        if (colour.R + colour.G + colour.B > 200) coloured++;
                    }
                if (coloured < 2) throw new Exception("Dragged glyph did not render under the pointer");
            }
            fixture.Release(pointer, to);
        });
        // §3.7 and §7 Concurrency: a drag frame draws from the gesture's display state. It raises no controller change (the
        // shell refresh that cost 552-896 ms per move under load before this fix) and applies no Core step, and the very
        // next render draws the curve through the moved point. Wall time lives in Readiness_SectionDragMove_Under16Ms.
        DesktopChecks.Check("SectionEditor_DragMove_DrawsWithinOneFrame", () =>
        {
            fixture.Reset();
            var canvas = fixture.Canvas;
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var from = fixture.Local(point);
            var size = new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height);
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
            var rest = canvas.DrawnCurves[0];
            fixture.SettleSurface();
            var pointer = fixture.Press(from);
            long generation = fixture.Controller.Section!.Draft.Generation;
            bool dragMeasured = false;
            // SECTION-EDITOR-LOAD-FLAKE control: a notification names its event, generation, thread and stack in the FAIL line.
            using var probe = new NotifyProbe(fixture.Controller);
            try
            {
                var previous = rest;
                for (int i = 1; i <= 6; i++)
                {
                    var to = from + new Vector(i * 4, -i * 6);
                    fixture.Move(pointer, to);
                    using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
                    var drawn = canvas.DrawnCurves[0];
                    if (probe.Count != 0)
                        throw new Exception($"Move {i} notified the shell {probe.Count} times: {probe.Describe()}");
                    if (fixture.Controller.Section!.Draft.Generation != generation)
                        throw new Exception($"Move {i} applied a step (generation {fixture.Controller.Section!.Draft.Generation} vs {generation})");
                    if (!(MaxOffset(drawn, previous) >= .5))
                        throw new Exception($"Move {i}: the drawn upper curve did not follow the point (largest offset {MaxOffset(drawn, previous):F2} px)");
                    previous = drawn;
                }
                if (!(MaxOffset(previous, rest) >= 4)) throw new Exception($"The drawn curve moved only {MaxOffset(previous, rest):F2} px over a 36 px drag");
                dragMeasured = true;
            }
            finally
            {
                // SECTION-EDITOR-LOAD-FLAKE: a failed drag must not leave the gesture pressed and the draft owned,
                // or every later check on this shared fixture fails DSL-DRAFT-OWNED.
                if (!dragMeasured) fixture.Release(pointer, from);
            }
            int cursor = fixture.Controller.Section!.Draft.Cursor;
            fixture.Release(pointer, from + new Vector(24, -36));
            WaitUntil(() => fixture.Controller.Section!.Draft.Cursor == cursor + 1);
        });
        // SECTION-EDITOR-LOAD-FLAKE, deterministic: Reset's section entry leaves a mesh job in flight (held here), and its
        // completion notifies the shell. The drain settles it before the window opens, so no drag move can see it.
        DesktopChecks.Check("SectionEditor_DragMove_HeldSurfaceDrainedBeforeThePress", () =>
        {
            using var held = new Fixture(holdSurfaces: true);
            held.Reset();
            if (held.Held!.Pending == 0 || !held.Controller.SurfaceUpdating)
                throw new Exception("Reset left no mesh job in flight; the origin of the drag-time notification is not the section entry");
            var point = held.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var from = held.Local(point);
            held.SettleSurface();
            var pointer = held.Press(from);
            using var probe = new NotifyProbe(held.Controller);
            try
            {
                for (int i = 1; i <= 2; i++)
                {
                    if (i == 2) held.Held!.ReleaseAll();   // the job's pool thread finishes between the moves; a no-op once drained
                    held.Move(pointer, from + new Vector(i * 4, -i * 6));
                    if (probe.Count != 0) throw new Exception($"Move {i} notified the shell {probe.Count} times: {probe.Describe()}");
                }
            }
            finally { held.Release(pointer, from); }
        });
        // The certificate gates only Finish: with the assessment held open, the step still lands on release, Finish waits
        // on "Checking…", and the next drag's point and curve still follow the pointer.
        DesktopChecks.Check("SectionEditor_SlowAssessment_DrawFollowsPointer", () =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var slow = new Fixture(_ => gate.Task);
            var canvas = slow.Canvas;
            var size = new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height);
            var point = slow.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var from = slow.Local(point);
            int cursor = slow.Controller.Section!.Draft.Cursor;
            var pointer = slow.Press(from);
            slow.Move(pointer, from + new Vector(8, -12));
            slow.Release(pointer, from + new Vector(8, -12));
            WaitUntil(() => slow.Controller.Section!.Draft.Cursor == cursor + 1);
            var mode = slow.Controller.Section!;
            if (mode.Assessment is not null || mode.CanFinish || mode.FinishReason != "Checking…" || slow.Button("ModeFinishButton").IsEnabled)
                throw new Exception($"The released step did not wait on the certificate: assessed {mode.Assessment is not null}, reason '{mode.FinishReason}'");
            var moved = slow.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var start = slow.Local(moved);
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
            var rest = canvas.DrawnCurves[0];
            var second = slow.Press(start);
            var to = start + new Vector(10, -16);
            slow.Move(second, to);
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
            if (gate.Task.IsCompleted || slow.Controller.Section!.Assessment is not null)
                throw new Exception("The assessment finished before the draw was checked");
            if (!(MaxOffset(canvas.DrawnCurves[0], rest) >= 2))
                throw new Exception($"With the check pending the curve did not follow the pointer ({MaxOffset(canvas.DrawnCurves[0], rest):F2} px)");
            slow.Release(second, to);
            WaitUntil(() => slow.Controller.Section!.Draft.Cursor == cursor + 2);
            gate.SetResult();
            WaitUntil(() => slow.Controller.Section!.Assessment is not null);
            if (!slow.Controller.Section!.CanFinish || !slow.Button("ModeFinishButton").IsEnabled)
                throw new Exception("Finish did not follow the certificate once it answered");
        });
        // release-freeze (§7 Concurrency): a release applies its step on the thread pool. With the step held where it applies,
        // the release returns, the UI thread runs a posted job, the drawn drag result stays on screen, the cursor has not
        // moved and Finish is off; once the hold lifts the step lands once and Finish follows the certificate.
        DesktopChecks.Check("SectionEditor_Release_StepAppliesOffUiThread", () =>
        {
            using var hold = new ManualResetEventSlim(false);
            bool? onUiThread = null;
            using var held = new Fixture(stepGate: _ => { onUiThread = Dispatcher.UIThread.CheckAccess(); hold.Wait(TimeSpan.FromSeconds(5)); });
            var canvas = held.Canvas;
            var size = new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height);
            var point = held.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var from = held.Local(point);
            int cursor = held.Controller.Section!.Draft.Cursor;
            var pointer = held.Press(from);
            var to = from + new Vector(10, -16);
            held.Move(pointer, to);
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
            var dragged = canvas.DrawnCurves[0];
            held.Release(pointer, to);
            WaitUntil(() => onUiThread is not null);
            try
            {
                if (onUiThread == true) throw new Exception("The released step applied on the UI thread");
                bool posted = false;
                Dispatcher.UIThread.Post(() => posted = true);
                Dispatcher.UIThread.RunJobs();
                if (!posted) throw new Exception("The UI thread did not run a posted job while the step applied");
                var mode = held.Controller.Section!;
                if (mode.Draft.Cursor != cursor || mode.CanFinish || held.Button("ModeFinishButton").IsEnabled)
                    throw new Exception($"While the step applied: cursor {mode.Draft.Cursor} (was {cursor}), Finish enabled {held.Button("ModeFinishButton").IsEnabled}");
                using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
                if (!(MaxOffset(canvas.DrawnCurves[0], dragged) <= .5))
                    throw new Exception($"The drawn drag result did not stay while the step applied ({MaxOffset(canvas.DrawnCurves[0], dragged):F2} px)");
            }
            finally { hold.Set(); }
            WaitUntil(() => held.Controller.Section!.Draft.Cursor == cursor + 1 && held.Controller.Section.Assessment is not null);
            if (!held.Controller.Section!.CanFinish || !held.Button("ModeFinishButton").IsEnabled)
                throw new Exception("Finish did not follow the certificate once the step landed");
        });
        // release-freeze: in the section mode a controller change rebinds the Properties pane (~100 ms a bind under load) only
        // when an input it reads changed. A step rebinds it once; the assessment landing changes none of its inputs, so it
        // rebinds the other panes and the mode bar (Finish follows the certificate) and leaves Properties as it is.
        DesktopChecks.Check("ShellHost_SectionStep_RefreshesOnlyChangedPanes", () =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var shell = new ShellFixture(1280, 800, generation => generation == 1 ? gate.Task : Task.CompletedTask);
            shell.Enter();
            var host = shell.Host;
            long properties = host.PropertiesBinds;
            var point = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
            var step = host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + .005));
            WaitUntil(() => shell.Controller.Section!.Draft.Cursor == 1);
            shell.Settle();
            long stepped = host.PropertiesBinds, refreshes = host.PaneRefreshes;
            if (stepped - properties != 1) throw new Exception($"One step bound Properties {stepped - properties} times");
            var finish = shell.View.FindControl<Button>("ModeFinishButton")!;
            if (finish.IsEnabled) throw new Exception("Finish was on before the certificate answered");
            gate.SetResult();
            Wait(step);
            shell.Settle();
            if (host.PropertiesBinds != stepped)
                throw new Exception($"The assessment landing bound Properties {host.PropertiesBinds - stepped} times; none of its inputs changed");
            if (host.PaneRefreshes == refreshes || !finish.IsEnabled)
                throw new Exception($"The assessment landing did not refresh the other panes ({host.PaneRefreshes - refreshes}) or turn Finish on");
        });
        // Ruling 307 (track AC): the landing turn writes the Checking state and runs no pane refresh for it; the broadcast runs
        // in a later dispatcher job. From the release to idle the count is unchanged: 2 (AA §2.3).
        DesktopChecks.Check("SectionStep_CheckingBroadcast_LeavesTheLandingTurn", () =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var shell = new ShellFixture(1280, 800, generation => generation == 1 ? gate.Task : Task.CompletedTask);
            shell.Enter();
            shell.Settle();
            var host = shell.Host;
            var reason = shell.View.FindControl<TextBlock>("ModeReason")!;
            var point = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
            var step = host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + .005));
            long released = host.PaneRefreshes;
            LandAboveInput(shell.Controller);
            long landing = host.PaneRefreshes - released;
            var mode = shell.Controller.Section!;
            if (mode.Draft.Cursor != 1 || mode.FinishReason != "Checking…" || mode.Assessment is not null || reason.Text != "Checking…")
                throw new Exception($"The landing turn did not write and show the Checking state: cursor {mode.Draft.Cursor}, reason '{mode.FinishReason}', mode bar '{reason.Text}'");
            if (landing != 0)
                throw new Exception($"The landing turn ran {landing} pane refreshes; the Checking broadcast belongs to a later turn (expected 0)");
            shell.Settle();
            if (host.PaneRefreshes - released != 1)
                throw new Exception($"The deferred Checking broadcast ran {host.PaneRefreshes - released} pane refreshes before the assessment (expected 1)");
            gate.SetResult();
            Wait(step);
            shell.Settle();
            if (host.PaneRefreshes - released != 2)
                throw new Exception($"From the release to idle the panes refreshed {host.PaneRefreshes - released} times (expected 2, AA §2.3)");
        });
        // Ruling 307 ordering (a), (c) and fidelity (G4): the assessment landing before the job drops it; two landings before
        // the jobs publish once, the latest state; after idle every surface equals a fresh build and the step changed it.
        DesktopChecks.Check("SectionStep_CheckingBroadcast_DroppedOnceAPublishedState", () =>
        {
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool hold = false;
            using var shell = new ShellFixture(1280, 800, _ => hold ? held.Task : Task.CompletedTask);
            shell.Enter();
            shell.Settle();
            var c = shell.Controller;
            var host = shell.Host;
            var published = new Published(c);
            var reason = shell.View.FindControl<TextBlock>("ModeReason")!;
            string entered = ShellDump(host);
            var point = c.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
            // (a) The assessment lands before the job runs: the job is dropped, and Checking is never shown again.
            int posted = c.CheckingPosted, ran = c.CheckingRan, dropped = c.CheckingDropped;
            var first = host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + .005));
            PumpAboveInput(() => c.Section!.Assessment is not null);
            var assessed = c.Section!;
            long panes = host.PaneRefreshes;
            shell.Settle();
            Wait(first);
            if (c.CheckingPosted - posted != 1 || c.CheckingDropped - dropped != 1 || c.CheckingRan != ran)
                throw new Exception($"(a) posted {c.CheckingPosted - posted}, ran {c.CheckingRan - ran}, dropped {c.CheckingDropped - dropped} (expected 1, 0, 1)");
            if (host.PaneRefreshes != panes || !ReferenceEquals(c.Section, assessed) || reason.Text == "Checking…" || c.Section!.FinishReason == "Checking…")
                throw new Exception($"(a) after the assessment the job refreshed {host.PaneRefreshes - panes} panes; mode bar '{reason.Text}'");
            string stepped = published.Require(shell, "(a) idle");
            if (stepped == entered || published.Section!.Draft.Cursor != 1)
                throw new Exception("(a) the step changed no surface: the fidelity comparison is vacuous");
            // (c) Two steps land before their jobs run: one broadcast, the latest state.
            hold = true;
            posted = c.CheckingPosted; ran = c.CheckingRan; dropped = c.CheckingDropped;
            _ = host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + .010));
            var third = host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, point.Ordinate + .015));
            LandAboveInput(c);
            panes = host.PaneRefreshes;
            var latest = c.Section!;
            if (latest.Draft.Cursor != 3 || c.CheckingPosted - posted != 2 || c.CheckingRan != ran)
                throw new Exception($"(c) landed cursor {latest.Draft.Cursor}, posted {c.CheckingPosted - posted}, ran {c.CheckingRan - ran} (expected 3, 2, 0)");
            shell.Settle();
            if (c.CheckingRan - ran != 1 || c.CheckingDropped - dropped != 1 || host.PaneRefreshes - panes != 1)
                throw new Exception($"(c) ran {c.CheckingRan - ran}, dropped {c.CheckingDropped - dropped}, pane refreshes {host.PaneRefreshes - panes} (expected 1, 1, 1)");
            if (!ReferenceEquals(c.Section, latest) || reason.Text != "Checking…")
                throw new Exception($"(c) the broadcast showed cursor {c.Section!.Draft.Cursor} '{reason.Text}', not the latest step's Checking");
            published.Require(shell, "(c) idle, assessment held");
            held.SetResult();
            Wait(third);
            WaitUntil(() => c.Section!.Assessment is not null && !c.SectionStepPending);
            shell.Settle();
            published.Require(shell, "(c) idle");
        });
        // Ruling 307 ordering (b) and (d): a refused step posts nothing and never shows Checking; an undo and a redo defer the
        // broadcast as a step does; a no-op cursor move says so at once.
        DesktopChecks.Check("SectionStep_CheckingBroadcast_RefusedUndoRedoNoOp", () =>
        {
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool hold = false;
            using var shell = new ShellFixture(1280, 800, _ => hold ? held.Task : Task.CompletedTask);
            shell.Enter();
            var c = shell.Controller;
            var host = shell.Host;
            var published = new Published(c);
            var reason = shell.View.FindControl<TextBlock>("ModeReason")!;
            // A unique Root first, so the undo and redo below cross two steps.
            Wait(host.ApplySectionStepAsync(new SectionStep.MakeUnique()));
            WaitUntil(() => c.Section!.Assessment is not null);
            var point = c.SectionCurve(SurfaceSide.Upper)!.Points[3];
            Wait(host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, point.Id, point.SpanMeters, point.Ordinate + .002)));
            WaitUntil(() => c.Section!.Assessment is not null);
            shell.Settle();
            int top = c.Section!.Draft.Cursor;
            // (b) A refused step: the draft is unchanged, nothing is posted, and Checking is never shown after it lands.
            var before = c.Section!;
            int posted = c.CheckingPosted;
            var refused = c.ApplySectionStepAsync(new SectionStep.Delete(SurfaceSide.Upper, "cv-no-such-point"));
            LandAboveInput(c);
            var seen = new List<string?>();
            c.Changed += () => seen.Add(c.Section?.FinishReason);
            if (refused is not { IsFaulted: true } || refused.Exception!.InnerException is not ContractError)
                throw new Exception($"(b) the step was not refused: {refused.Status} {refused.Exception?.InnerException?.GetType().Name}");
            if (c.CheckingPosted != posted || c.Section!.FinishReason == "Checking…" || reason.Text == "Checking…" || c.Section.Draft.Cursor != before.Draft.Cursor)
                throw new Exception($"(b) after the refusal: posted {c.CheckingPosted - posted}, reason '{c.Section!.FinishReason}', mode bar '{reason.Text}'");
            // The re-check's landing is a new assessment object (the refusal restored the old one). Wait on that, not on a
            // broadcast count read here: the re-check can land inside LandAboveInput, and a count read after it never moves.
            WaitUntil(() => !ReferenceEquals(c.Section!.Assessment, before.Assessment));
            shell.Settle();
            if (seen.Contains("Checking…") || reason.Text == "Checking…")
                throw new Exception($"(b) Checking was shown after the refusal: {string.Join(" | ", seen)}");
            published.Require(shell, "(b) idle");
            // (d) Undo and redo: the state lands with no pane refresh; one later job publishes it.
            foreach (var (move, cursor) in new (Func<Task> Move, int Cursor)[] { (c.UndoSectionStepAsync, top - 1), (c.RedoSectionStepAsync, top) })
            {
                hold = true;
                held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                posted = c.CheckingPosted;
                int ran = c.CheckingRan;
                long panes = host.PaneRefreshes;
                var task = move();
                LandAboveInput(c);
                if (c.Section!.Draft.Cursor != cursor || c.Section.FinishReason != "Checking…" || host.PaneRefreshes != panes || c.CheckingPosted - posted != 1)
                    throw new Exception($"(d) cursor move to {cursor}: landed at {c.Section!.Draft.Cursor} '{c.Section.FinishReason}', pane refreshes {host.PaneRefreshes - panes}, posted {c.CheckingPosted - posted} (expected Checking, 0, 1)");
                shell.Settle();
                if (c.CheckingRan - ran != 1 || host.PaneRefreshes - panes != 1 || reason.Text != "Checking…")
                    throw new Exception($"(d) cursor move to {cursor}: ran {c.CheckingRan - ran}, pane refreshes {host.PaneRefreshes - panes}, mode bar '{reason.Text}' (expected 1, 1, Checking)");
                published.Require(shell, $"(d) cursor {cursor}, assessment held");
                hold = false;
                held.SetResult();
                Wait(task);
                WaitUntil(() => c.Section!.Assessment is not null);
                shell.Settle();
                published.Require(shell, $"(d) cursor {cursor} idle");
            }
            // (d) A no-op redo at the last step: it notifies in its landing turn and posts nothing.
            posted = c.CheckingPosted;
            long noOpPanes = host.PaneRefreshes;
            var noOp = c.RedoSectionStepAsync();
            LandAboveInput(c);
            if (c.Section!.FinishReason != "No later step." || host.PaneRefreshes - noOpPanes != 1 || c.CheckingPosted != posted)
                throw new Exception($"(d) no-op: '{c.Section!.FinishReason}', pane refreshes {host.PaneRefreshes - noOpPanes}, posted {c.CheckingPosted - posted} (expected 1, 0)");
            Wait(noOp);
            shell.Settle();
            published.Require(shell, "(d) no-op idle");
        });
        DesktopChecks.Check("SectionEditor_StripSwitchWithEdits_RefusedByClick", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            Wait(fixture.Controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, point.Id, point.SpanMeters + .001, point.Ordinate)));
            var strip = fixture.View.FindControl<StackPanel>("StationStrip")!;
            ((Button)strip.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: a dirty station switch is refused before any await (EnterSectionAsync throws DSL-DRAFT-OWNED)
            Dispatcher.UIThread.RunJobs();
            if (fixture.Controller.Section!.Draft.Assignment != 0 ||
                !fixture.Text("ModeReason").Text!.Contains("Finish or cancel"))
                throw new Exception("Dirty station switch was not refused by its strip button");
        });
        DesktopChecks.Check("SectionEditor_EscapeWithEdits_FocusCancelNothingDiscarded", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            Wait(fixture.Controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, point.Id, point.SpanMeters + .001, point.Ordinate)));
            byte[] bytes = fixture.Controller.Section!.Draft.Bytes.ToArray();
            fixture.Canvas.SelectedVertex = null;
            fixture.Key(Key.Escape);
            if (fixture.Controller.Section is null || !fixture.Controller.Section.Draft.Bytes.SequenceEqual(bytes) ||
                !fixture.Button("ModeCancelButton").IsFocused ||
                !fixture.Text("ModeReason").Text!.Contains("unsaved changes"))
                throw new Exception("Escape with edits did not preserve bytes and focus Cancel with COPY-119");
        });
        DesktopChecks.Check("SectionEditor_EscapeCascade_DragPointSelectionThenLeave", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            fixture.Select(point);
            Dispatcher.UIThread.RunJobs();
            int cursor = fixture.Controller.Section!.Draft.Cursor;
            var from = fixture.Canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
            var pointer = fixture.Press(from);
            fixture.Move(pointer, from + new Vector(30, -20));
            if (fixture.Controller.Gesture == GestureState.Idle) throw new Exception("The drag did not start a gesture");
            fixture.Key(Key.Escape);
            WaitUntil(() => fixture.Controller.Gesture == GestureState.Idle);
            fixture.Release(pointer, from + new Vector(30, -20));
            if (fixture.Controller.Section?.Draft.Cursor != cursor || fixture.Canvas.SelectedVertex != ("upper", point.Id))
                throw new Exception("Escape during a drag did not cancel only the drag");
            fixture.Key(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            if (fixture.Canvas.SelectedVertex is not null || fixture.Controller.Selection is not Selection.Station)
                throw new Exception("Escape on a point did not step back to the station selection");
            fixture.Key(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            if (fixture.Controller.Section is not null || fixture.Area.Mode != ModelAreaMode.Views || !fixture.Area.PlanCanvas.IsEffectivelyVisible)
                throw new Exception("Escape with no edits and nothing selected did not leave to the views");

            // The handle rung: a handle steps back to its anchor (paired anchor, Ruling 60), then to nothing, then (edits) to Cancel.
            fixture.Reset();
            var target = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            Wait(fixture.Controller.ApplySectionStepAsync(new SectionStep.SetType(SurfaceSide.Upper, target.Id, true)));
            Dispatcher.UIThread.RunJobs();
            var handle = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points.First(item => item.Role == PointRole.AnchorHandle);
            fixture.Select(handle);
            Dispatcher.UIThread.RunJobs();
            fixture.Key(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            if (fixture.Canvas.SelectedVertex != ("upper", handle.AnchorId!)) throw new Exception("Escape on a handle did not select its anchor");
            fixture.Key(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            fixture.Key(Key.Escape);
            Dispatcher.UIThread.RunJobs();
            if (fixture.Controller.Section is null || !fixture.Button("ModeCancelButton").IsFocused)
                throw new Exception("Escape with edits left the mode instead of focusing Cancel");
        });
        DesktopChecks.Check("SectionEditor_Rendered_AnchorSquareControlCircleNamedDiamond", () =>
        {
            var (anchor, control, nose) = fixture.ResetWithAnchor();
            using var pixels = PropertiesCellsTests.Render(fixture.Window, 1);
            var (background, foil) = (fixture.Colour("ViewportBrush"), fixture.Colour("FoilBrush"));
            // Anchor: a hollow 12 px square — background inside, outline at the edge midpoint and at the corner.
            var a = fixture.Centre(anchor);
            Expect(pixels, a, 0, 0, background, "anchor centre is hollow");
            Expect(pixels, a, 6, 0, foil, "anchor square edge");
            Expect(pixels, a, 6, 6, foil, "anchor square corner (a circle has none)");
            // Control: an 11 px filled circle — foil at the centre, nothing at the bounding-box corner.
            var c = fixture.Centre(control);
            Expect(pixels, c, 0, 0, foil, "control circle is filled");
            NotNear(pixels, c, 5, 5, foil, "control circle has no corner");
            // Named point: a 14 px diamond — outline on the 45° edge, nothing at the square corner.
            var n = fixture.Centre(nose);
            Expect(pixels, n, 3.5, -3.5, foil, "nose diamond edge");
            NotNear(pixels, n, 6, -6, foil, "nose diamond has no square corner");
        });
        DesktopChecks.Check("SectionEditor_SelectedVsUnselected_ShapeNotColourOnly", () =>
        {
            var (anchor, control, _) = fixture.ResetWithAnchor();
            var (background, foil, station) = (fixture.Colour("ViewportBrush"), fixture.Colour("FoilBrush"), fixture.Colour("StationBrush"));
            using (var unselected = PropertiesCellsTests.Render(fixture.Window, 1))
            {
                Expect(unselected, fixture.Centre(anchor), 0, 0, background, "unselected anchor is hollow");
                Expect(unselected, fixture.Centre(control), 3, 0, foil, "unselected control is a solid disc");
            }
            fixture.Select(anchor);
            Dispatcher.UIThread.RunJobs();
            using (var selected = PropertiesCellsTests.Render(fixture.Window, 1))
                Expect(selected, fixture.Centre(anchor), 0, 0, station, "selected anchor is filled");
            fixture.Select(control);
            Dispatcher.UIThread.RunJobs();
            using (var selected = PropertiesCellsTests.Render(fixture.Window, 1))
            {
                Expect(selected, fixture.Centre(control), 3, 0, background, "selected control is a ring (hollow between dot and rim)");
                Expect(selected, fixture.Centre(control), 0, 0, station, "selected control has its centre dot");
            }
        });
        DesktopChecks.Check("SectionEditor_FitSelectionOnAnchor_HandlesAtLeast24PxApart", () =>
        {
            var (anchor, _, _) = fixture.ResetWithAnchor();
            fixture.Select(anchor);
            Dispatcher.UIThread.RunJobs();
            fixture.Key(Key.F);
            var points = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points;
            var centre = fixture.Centre(anchor);
            foreach (var neighbour in new[] { points[anchor.Index - 1], points[anchor.Index + 1] })
            {
                double gap = Point.Distance(centre, fixture.Centre(neighbour));
                if (!(gap >= 24)) throw new Exception($"Fit Selection left {neighbour.Role} {neighbour.Id} {gap:F1} px from the anchor");
            }
            fixture.Canvas.Fit();
        });
        DesktopChecks.Check("SectionEditor_DoubleClickInserts_BackspaceDeletesNotNamed", () =>
        {
            fixture.Reset();
            var mode = fixture.Controller.Section!;
            var before = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points;
            // A spot on the upper curve with no point within the 14 px hit radius.
            var spot = Enumerable.Range(30, 41).Select(step => step / 100.0)
                .Select(x => fixture.Canvas.ModelToScreen(x, Sections.Probe(mode.Draft.Bytes, 0, x).UpperY))
                .First(at => before.All(point => Point.Distance(fixture.Local(point), at) > 16));
            fixture.Release(fixture.Press(spot, 1), spot);
            fixture.Release(fixture.Press(spot, 2), spot);
            TryWaitUntil(() => fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points.Count == before.Count + 1);
            if (fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points.Count != before.Count + 1)
                throw new Exception($"Double-click did not insert: {before.Count} points, reason '{fixture.Text("ModeReason").Text}', steps {fixture.Controller.Section!.Draft.Cursor}, status '{fixture.Controller.Status}', spot {spot}, selection {fixture.Controller.Selection}, sel {fixture.Canvas.SelectedVertex}");
            var after = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points;
            var inserted = after.First(point => before.All(old => old.Id != point.Id));
            fixture.Select(after[0]);
            fixture.Key(Key.Back);
            Dispatcher.UIThread.RunJobs();
            if (fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points.Count != after.Count ||
                fixture.Text("ModeReason").Text != SectionCanvas.NoseNotDeleted || !fixture.View.FindControl<Border>("ModeReasonBox")!.IsEffectivelyVisible)
                throw new Exception("⌫ on the nose was not refused with its reason: " + fixture.Text("ModeReason").Text);
            fixture.Select(inserted);
            fixture.Key(Key.Back);
            WaitUntil(() => fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points.Count == before.Count);
        });
        DesktopChecks.Check("SectionEditor_FinishWhileBlocked_FocusesReason", () =>
        {
            fixture.Reset();
            fixture.Cross();
            fixture.Canvas.Focus();
            fixture.Key(Key.Return, KeyModifiers.Meta);   // settle-only: Finish is blocked, so the shortcut focuses the reason on the UI thread and starts no step
            Dispatcher.UIThread.RunJobs();
            var reason = fixture.Text("ModeReason");
            if (fixture.Controller.Section is null || fixture.Button("ModeFinishButton").IsEnabled ||
                !reason.IsFocused || !reason.IsEffectivelyVisible || !reason.Text!.Contains("cross", StringComparison.Ordinal))
                throw new Exception($"⌘↩ while blocked did not focus the reason: focused {reason.IsFocused}, '{reason.Text}'");
        });
        // UXR: "Checking…" is a state reason; once the check of the same step finishes with Finish on, the box goes.
        DesktopChecks.Check("SectionEditor_CheckFinished_CheckingReasonHidden", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var step = fixture.Controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, point.Id, point.SpanMeters, point.Ordinate + 0.001));
            Dispatcher.UIThread.RunJobs();
            Wait(step);
            WaitUntil(() => fixture.Controller.Section!.Assessment is not null);
            Dispatcher.UIThread.RunJobs();
            var box = fixture.View.FindControl<Border>("ModeReasonBox")!;
            if (!fixture.Controller.Section!.CanFinish || box.IsVisible)
                throw new Exception($"The reason box outlived the check: can finish {fixture.Controller.Section.CanFinish}, box '{fixture.Text("ModeReason").Text}'");
        });

        using (var shell = new ShellFixture())
        {
            DesktopChecks.Check("SectionEditor_ReturnToX_TabToType", () =>
            {
                shell.Enter();
                var point = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
                shell.Controller.Select(new Selection.Points([new PointRef("upper", point.Id, shell.Controller.Section!.Draft.Profile)]));
                shell.Settle();
                shell.Canvas.Focus();
                shell.Key(shell.Canvas, Key.Return);   // settle-only: Return on a section point moves focus to its x field; it starts no commit
                var focused = shell.Window.FocusManager?.GetFocusedElement();
                if (focused is not TextBox { Name: "PointSpanInput" }) throw new Exception("Return on a section point did not focus its x: " + focused);
                shell.Canvas.Focus();
                shell.Key(shell.Canvas, Key.Tab);
                focused = shell.Window.FocusManager?.GetFocusedElement();
                if (focused is not ComboBox) throw new Exception("Tab from a section point did not land on its Type: " + focused);
            });
            // Ruling 73 / Ruling 269 (XPAU tests 18-21): compatible fit lifts the Ruling 71 early-refusal stopgap.
            // ScopeChip (COPY-C1 / COPY-686) names the blend's shared spacing; admitted mixed-spacing steps append
            // COPY-C3 (COPY-688) from BlendMatch; over-limit steps refuse in the strip with COPY-C5 (COPY-690) and
            // leave draft/Finish unchanged; Properties Section block shows COPY-C2 (COPY-687) live and after reopen.
            DesktopChecks.Check("ScopeChip_UniqueSection_NamesSharedSpacing", () =>
            {
                shell.Enter();
                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.MakeUnique()));
                WaitUntil(() => shell.Controller.Section is { Assessment: not null });
                shell.Settle();
                string chip = shell.View.FindControl<TextBlock>("ScopeChip")!.Text ?? "";
                const string expectedChip = "Only Root uses this section · the wing blends on Root's spacing";
                if (chip != expectedChip)
                    throw new Exception($"Unique Root scope chip mismatch: '{chip}' (expected '{expectedChip}')");
                var target = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.SetType(SurfaceSide.Upper, target.Id, true)));
                WaitUntil(() => shell.Controller.Section is { Assessment.Status: GeometryStatus.Certified });
                shell.Settle();
                chip = shell.View.FindControl<TextBlock>("ScopeChip")!.Text ?? "";
                if (chip != expectedChip)
                    throw new Exception($"Unique Root scope chip after anchor mismatch: '{chip}' (expected '{expectedChip}')");
                shell.Controller.CancelSection();
            });
            DesktopChecks.Check("SectionStrip_MatchClause_FromReport", () =>
            {
                shell.Enter();
                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.MakeUnique()));
                WaitUntil(() => shell.Controller.Section is { Assessment: not null });
                shell.Settle();
                var target = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, target.Id, target.SpanMeters + 0.005, target.Ordinate)));
                WaitUntil(() => shell.Controller.Section is { Assessment.Status: GeometryStatus.Certified });
                shell.Settle();
                var matches = shell.Controller.Section!.LastReport?.Matches;
                if (matches is null || matches.Count == 0)
                    throw new Exception("SectionStepReport.Matches was empty after a mixed-spacing step.");
                var tipMatch = matches.FirstOrDefault(m => !m.Basis);
                if (tipMatch is null || tipMatch.Kind == "identity")
                    throw new Exception($"Expected non-identity Tip match, got {tipMatch?.Kind ?? "null"}");
                string expectedClause = CfdWorkbench.Analysis.Labels.CompatibleStripClause("Tip", tipMatch.SurfaceDeviationMeters);
                string strip = shell.Host.StatusStrip.Text ?? "";
                if (!strip.Contains(expectedClause, StringComparison.Ordinal))
                    throw new Exception($"Strip did not carry COPY-C3 clause '{expectedClause}': '{strip}'");
                shell.Controller.CancelSection();
            });
            DesktopChecks.Check("Controller_MatchRefusal_StripNamesSectionAndNumbers", () =>
            {
                shell.Enter();
                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.MakeUnique()));
                WaitUntil(() => shell.Controller.Section is { Assessment: not null });
                shell.Settle();
                var before = shell.Controller.Section!;
                var finish = shell.View.FindControl<Button>("ModeFinishButton")!;
                bool finishBefore = finish.IsEnabled;
                var target = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
                // Large x move on unique Root pushes Tip's compatible fit well past 10 um.
                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, target.Id, target.SpanMeters + 0.08, target.Ordinate)));
                WaitUntil(() => shell.Controller.Section?.Assessment is not null);
                shell.Settle();
                var after = shell.Controller.Section!;
                string strip = shell.Host.StatusStrip.Text ?? "";
                if (shell.Controller.SectionMatchRefusal is not { } refusal)
                    throw new Exception($"Expected SectionMatchRefusal to be populated, strip: '{strip}'");
                string expected = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"Can't keep this change: Tip would be {refusal.DeviationMeters * 1e3:0.0000} mm from its drawn shape on the blend (limit {refusal.LimitMeters * 1e3:0.000} mm). Nothing changed.");
                if (strip != expected)
                    throw new Exception($"COPY-C5 refusal mismatch in strip: '{strip}' (expected '{expected}')");
                if (after.Draft.Cursor != before.Draft.Cursor || after.Draft.Generation != before.Draft.Generation ||
                    !after.CanFinish || after.CanFinish != before.CanFinish || after.FinishReason != before.FinishReason ||
                    !finish.IsEnabled || finish.IsEnabled != finishBefore)
                    throw new Exception($"Refused CF step mutated draft or Finish: cursor {before.Draft.Cursor} -> {after.Draft.Cursor}");
                shell.Controller.CancelSection();
            });
            DesktopChecks.Check("Properties_SectionBlock_ShowsMatchOrIdentical", () =>
            {
                shell.Enter();
                var equalModel = PropertiesView.Build(shell.Controller.Selection, shell.Controller.CurrentProjection,
                    shell.Controller.Estimates, ShellMode.SectionEditor, new PropertiesContext(Section: SectionContext.Of(shell.Controller)));
                var equalBlend = equalModel.Groups.SelectMany(g => g.Rows).Single(r => r.Key == "sec:blend");
                if (equalBlend.Value != CfdWorkbench.Analysis.Labels.CompatibleBlendIdenticalValue)
                    throw new Exception($"Equal-spacing Blend row mismatch: '{equalBlend.Value}'");

                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.MakeUnique()));
                WaitUntil(() => shell.Controller.Section is { Assessment: not null });
                var target = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
                Wait(shell.Host.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, target.Id, target.SpanMeters + 0.005, target.Ordinate)));
                WaitUntil(() => shell.Controller.Section is { CanFinish: true });
                Wait(shell.Controller.FinishSectionAsync());
                shell.Settle();

                // Save and reopen through a real project file to verify COPY-C2 survives reopen without being stored.
                string tempDir = TestTemp.NewDirectory("cf-props-reopen-");
                try
                {
                    string path = Path.Combine(tempDir, "mixed.cfdw.json");
                    Wait(shell.Controller.SaveAsync(path));
                    Wait(shell.Controller.OpenAsync(path));
                    int tipIndex = shell.Controller.Inspection!.Authored.Assignments.Count - 1;
                    Wait(shell.Controller.EnterSectionAsync(tipIndex, EntryOrigin.Side));
                    shell.Settle();
                    var tipCtx = SectionContext.Of(shell.Controller)!;
                    var tipModel = PropertiesView.Build(shell.Controller.Selection, shell.Controller.CurrentProjection,
                        shell.Controller.Estimates, ShellMode.SectionEditor, new PropertiesContext(Section: tipCtx));
                    var tipBlend = tipModel.Groups.SelectMany(g => g.Rows).Single(r => r.Key == "sec:blend");
                    var tipMatch = tipCtx.Matches!.First(m => m.Assignments.Contains(tipIndex));
                    string expectedTipBlend = CfdWorkbench.Analysis.Labels.CompatibleBlendDeviationValue(
                        tipMatch.SurfaceDeviationMeters, tipMatch.LimitMeters, "Root");
                    if (tipBlend.Value != expectedTipBlend)
                        throw new Exception($"Reopened Tip Blend row mismatch: '{tipBlend.Value}' (expected '{expectedTipBlend}')");
                    string tipChip = shell.View.FindControl<TextBlock>("ScopeChip")!.Text ?? "";
                    const string expectedTipChip = "Only Tip uses this section · the wing blends on Root's spacing";
                    if (tipChip != expectedTipChip)
                        throw new Exception($"Reopened Tip ScopeChip mismatch: '{tipChip}' (expected '{expectedTipChip}')");
                    shell.Controller.CancelSection();
                }
                finally
                {
                    Wait(shell.Controller.OpenExampleAsync());
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
                }
            });
            DesktopChecks.Check("SectionEditor_Crossing_MarkerAndReasonRendered", () =>
            {
                shell.Enter();
                var crossing = shell.Cross();
                var view = shell.View;
                var finish = view.FindControl<Button>("ModeFinishButton")!;
                var reason = view.FindControl<TextBlock>("ModeReason")!;
                if (finish.IsEnabled || !reason.IsEffectivelyVisible || reason.Text != shell.Controller.Section!.FinishReason ||
                    !reason.Text!.Contains("cross", StringComparison.Ordinal) || AutomationProperties.GetHelpText(finish) != reason.Text)
                    throw new Exception($"Crossing: Finish {finish.IsEnabled}, reason '{reason.Text}' visible {reason.IsEffectivelyVisible}");
                // Show (the strip's action): the canvas frames the crossing, which then fills a good part of the width.
                shell.Host.ShowBlocker(null, crossing);
                shell.Settle();
                var canvas = shell.Canvas;
                double width = canvas.ModelToScreen(crossing.X1, 0).X - canvas.ModelToScreen(crossing.X0, 0).X;
                if (!(width >= canvas.Bounds.Width / 4)) throw new Exception($"Show did not frame the crossing: {width:F0} px of {canvas.Bounds.Width:F0}");
                double x = (crossing.X0 + crossing.X1) / 2;
                var probe = Sections.Probe(shell.Controller.Section!.Draft.Bytes, 0, x);
                var at = canvas.TranslatePoint(canvas.ModelToScreen(x, probe.UpperY), shell.Window)!.Value;
                var danger = shell.Colour("PlanDangerBrush");   // §11.2: the crossing marker is danger-viewport on the canvas
                using var pixels = PropertiesCellsTests.Render(shell.Window, 1);
                int red = 0;
                for (int dy = -14; dy <= 14; dy++)
                    for (int dx = -14; dx <= 14; dx++)
                        if (Distance(pixels.At((int)at.X + dx, (int)at.Y + dy), danger) < 60) red++;
                if (red < 12) throw new Exception($"No crossing marker rendered at the crossing: {red} danger pixels");
                shell.Controller.CancelSection();
            });
            DesktopChecks.Check("SectionEditor_EnterFromSideDoubleClick_ModeShown", () =>
            {
                shell.Leave();
                var root = shell.Side.SideSections().First(item => item.Index == 0);
                var spot = root.Outline.Skip(root.Outline.Length / 4).First(at => shell.Side.SectionsAt(at) is [{ Index: 0 }]);
                shell.Click(shell.Side, spot, 1);
                shell.Click(shell.Side, spot, 2);
                WaitUntil(() => { shell.Settle(); return shell.Controller.Section is not null; });
                var canvas = shell.Canvas;
                var nose = shell.Controller.SectionCurve(SurfaceSide.Upper)?.Points[0];
                if (shell.Controller.Section?.Draft.Assignment != 0 || shell.Host.ModelView.Mode != ModelAreaMode.Section)
                    throw new Exception("Double-click on the Root section in Side did not open the section editor: " + $"status '{shell.Controller.Status}', selection {shell.Controller.Selection}, spot {spot}, at {string.Join(";", shell.Side.SectionsAt(spot))}, gesture {shell.Controller.Gesture}");
                if (!canvas.IsFocused || canvas.SelectedVertex != ("upper", nose!.Id) || shell.Host.ModelView.PlanCanvas.IsEffectivelyVisible)
                    throw new Exception($"Mode shown without focus on the first point (focused {canvas.IsFocused}, {canvas.SelectedVertex}) or with the Plan visible");
                using var pixels = PropertiesCellsTests.Render(shell.Window, 1);
                var foil = shell.Colour("FoilBrush");
                var sample = canvas.Profile!.UpperCurve[canvas.Profile.UpperCurve.Count / 2];
                var at = canvas.TranslatePoint(canvas.ModelToScreen(sample.X, sample.Y), shell.Window)!.Value;
                if (!Near(pixels, at, 1, foil)) throw new Exception("No curve pixels at the projected upper curve");
            });
            // The Side view names a section by its station, not its profile: the Example's Root and Tip share one profile.
            DesktopChecks.Check("SectionEditor_SideDoubleClickOnTip_OpensTip", () =>
            {
                shell.Leave();
                int tip = shell.Controller.Inspection!.Authored.Assignments.Count - 1;
                var listed = shell.Side.SideSections().Select(item => item.Index).ToArray();
                if (!listed.Contains(tip) || listed.Distinct().Count() != listed.Length)
                    throw new Exception("The Side view does not list each station once: " + string.Join(", ", listed));
                var outline = shell.Side.SideSections().First(item => item.Index == tip).Outline;
                // The Example's Root and Tip overlap in Side: a spot where the Tip is the nearest, so the first click picks it.
                var spot = outline.First(at => shell.Side.SectionsAt(at) is [var nearest, ..] && nearest.Index == tip);
                shell.Click(shell.Side, spot, 1);
                shell.Click(shell.Side, spot, 2);
                WaitUntil(() => { shell.Settle(); return shell.Controller.Section is not null; });
                if (shell.Controller.Section!.Draft.Assignment != tip || shell.View.FindControl<TextBlock>("ModeTitle")!.Text != "Editing Tip section")
                    throw new Exception($"Double-click on the Tip opened station {shell.Controller.Section.Draft.Assignment} ('{shell.View.FindControl<TextBlock>("ModeTitle")!.Text}')");
            });
            DesktopChecks.Check("SectionEditor_SideOverlap_ClickCyclesSections", () =>
            {
                shell.Leave();
                var spot = shell.Side.SideSections().SelectMany(item => item.Outline)
                    .FirstOrDefault(at => shell.Side.SectionsAt(at).Count >= 2);
                var candidates = shell.Side.SectionsAt(spot);
                if (candidates.Count < 2) throw new Exception("The Side view has no spot where two sections overlap: " + string.Join(" ", shell.Side.SideSections().Select(item => $"{item.Index}:{item.Outline.Length}:{item.Outline.First()}-{item.Outline.Max(p => p.X):F0}")));
                var picked = new List<int>();
                for (int click = 0; click < 3; click++)
                {
                    shell.Click(shell.Side, spot, 1);
                    picked.Add(shell.Controller.Selection is Selection.Station station ? station.Index : -1);
                }
                if (picked[0] != candidates[0].Index || picked[1] != candidates[1].Index || picked[2] != (candidates.Count == 2 ? picked[0] : candidates[2].Index))
                    throw new Exception("Clicks at one spot did not cycle the overlapping sections: " + string.Join(", ", picked));
            });
        }

        // Last: it accepts a revision into the shared fixture's document.
        DesktopChecks.Check("SectionEditor_FinishThenReenter_ViewsAndCanvasRedrawn", () =>
        {
            fixture.Reset();
            var point = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            double raised = point.Ordinate + .01;
            Wait(fixture.Controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, point.Id, point.SpanMeters, raised)));
            WaitUntil(() => fixture.Controller.Section!.CanFinish);
            fixture.Canvas.Focus();
            fixture.Key(Key.Return, KeyModifiers.Meta);   // settle-only: Section is null only after the steps and assessment are awaited; they set no Gesture
            WaitUntil(() => fixture.Controller.Section is null);
            Dispatcher.UIThread.RunJobs();
            if (fixture.Area.Mode != ModelAreaMode.Views || !fixture.Area.PlanCanvas.IsEffectivelyVisible || fixture.View.IsEffectivelyVisible)
                throw new Exception("Finish did not return to the views");
            fixture.Reset();
            var moved = fixture.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            if (!(Math.Abs(moved.Ordinate - raised) <= 1e-12)) throw new Exception("Re-entry did not read the finished section");
            fixture.Controller.Select(new Selection.Station(0, 0));
            Dispatcher.UIThread.RunJobs();
            using var pixels = PropertiesCellsTests.Render(fixture.Window, 1);
            Expect(pixels, fixture.Centre(moved), 0, 0, fixture.Colour("FoilBrush"), "the finished point's glyph at its new place");
        });
        PlanformAndBroadcastChecks();
        ChannelCacheChecks();
        SectionCacheChecks();
    }

    // Track Z2 (docs/proof/track-z2-section-views): the section cache behind SectionView, by track Z's pattern (Ruling 305).
    private static void SectionCacheChecks()
    {
        // Step 3 (F3; E1's rule: the check raises no broadcast): track W's add-station commit window. The field entry's accepted
        // sampling is held; the add-station commit is held after its action (CommitLandingHold), so the session has moved and
        // Inspection has not; then the sampling lands through the production Notify. Inside that broadcast every cached section
        // equals a fresh ProfileAt.
        DesktopChecks.Check("Sections_LandingInsideACommitWindow_CacheEqualsFreshBuild", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            var sampling = new TaskCompletionSource();
            var landing = new TaskCompletionSource();
            bool held = false;
            int samplings = 0, stations = 0;
            var reads = new List<string>();
            var before = new List<string>();
            string moved = "";
            void InBroadcast()
            {
                if (reads.Count > 0) return;
                bool window = c.Inspection?.Authored.Binding.SourceHash != c.ActiveSession.InspectAccepted().Authored.Binding.SourceHash;
                var rows = new List<string>();
                for (int index = 0; index < stations; index++)
                {
                    int at = index;
                    string cached = CurveRead(() => c.SectionView(at)), fresh = CurveRead(() => c.ActiveSession.ProfileAt(at));
                    if (moved.Length == 0 && fresh != before[at]) moved = $"station {at}: fresh before the commit {Digest(before[at])}, inside {Digest(fresh)}";
                    rows.Add($"station {at} cache {Digest(cached)} {(cached == fresh ? "==" : "!=")} fresh {Digest(fresh)}");
                }
                reads.Add($"{(window ? "inside" : "outside")} the window: " + string.Join(", ", rows));
            }
            Task promote = Task.CompletedTask;
            try
            {
                c.AcceptedSamplingHold = () => { samplings++; return sampling.Task; };
                Wait(c.ApplySpanAsync("1400"));
                WaitUntil(() => { shell.Settle(); return !c.SurfaceUpdating; });
                stations = c.Inspection!.Authored.Assignments.Count;
                for (int index = 0; index < stations; index++)
                {
                    _ = c.SectionView(index);   // the cache holds every station's view under the key before the commit
                    int at = index;
                    before.Add(CurveRead(() => c.ActiveSession.ProfileAt(at)));
                }
                c.CommitLandingHold = () => { held = true; return landing.Task; };
                c.BeginAddStation();
                promote = c.PromoteSliceAsync();
                WaitUntil(() => held);
                c.Changed += InBroadcast;
                try
                {
                    sampling.SetResult();
                    WaitUntil(() => reads.Count > 0);
                }
                finally { c.Changed -= InBroadcast; }
            }
            finally
            {
                c.CommitLandingHold = null;
                c.AcceptedSamplingHold = null;
                sampling.TrySetResult();
                landing.TrySetResult();
            }
            Wait(promote);
            shell.Settle();
            Console.WriteLine($"MEASURE section commit window ({samplings} held samplings, {stations} stations): F3 " +
                (moved.Length > 0 ? moved : "no station moved") + "; " + string.Join("; ", reads));
            if (moved.Length == 0) throw new Exception("fixture (F3): the commit did not move any station's section, so the check tests nothing");
            if (!reads[0].StartsWith("inside", StringComparison.Ordinal))
                throw new Exception("fixture: the sampling landed outside the commit window: " + reads[0]);
            if (reads.Any(read => read.Contains("!=", StringComparison.Ordinal)))
                throw new Exception("the section cache differs from a fresh build inside a commit window: " + string.Join("; ", reads));
        });

        // F4: a commit between the cache's key read and its build (the SectionKeyRead seam) moves the session: an added station
        // takes index 1. The view built from the moved source is returned and not stored, so when an undo brings the old id
        // back the cache does not answer station 1 with the added station's section.
        DesktopChecks.Check("Sections_CommitBetweenKeyAndBuild_NotStored", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            shell.Settle();
            var cache = (System.Collections.IDictionary)typeof(WorkbenchController).GetField("sectionViews",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(c)!;
            cache.Clear();   // the next read misses under the same key and reaches the seam
            string? before = c.ActiveSession.CurrentAcceptedId, moved = null;
            c.SectionKeyRead = () =>
            {
                c.SectionKeyRead = null;
                c.ActiveSession.AddStation(Guid.NewGuid().ToString("D"), 0.5, "50 %", false);
                moved = c.ActiveSession.CurrentAcceptedId;
            };
            string built;
            try { built = CurveRead(() => c.SectionView(1)); }
            finally { c.SectionKeyRead = null; }
            c.Undo();
            shell.Settle();
            string? undone = c.ActiveSession.CurrentAcceptedId;
            string cached = CurveRead(() => c.SectionView(1)), fresh = CurveRead(() => c.ActiveSession.ProfileAt(1));
            Console.WriteLine($"MEASURE section key-read commit: accepted id before {before}, moved {moved}, after the undo {undone}; " +
                $"built across the commit {Digest(built)}; cache {Digest(cached)} {(cached == fresh ? "==" : "!=")} fresh {Digest(fresh)}");
            if (moved is null || moved == before) throw new Exception("fixture: the seam's commit did not move the session");
            if (undone != before) throw new Exception("fixture: the undo did not bring the old accepted id back, so a stored view is not observable");
            if (built == fresh) throw new Exception("fixture: the commit did not change station 1's section, so a stored view is not observable");
            if (cached != fresh) throw new Exception($"a view built across a commit was stored under the old key: cache {Digest(cached)} != fresh {Digest(fresh)}");
        });

        // F6: one build per station and key per UI turn, so a disabled cache fails here.
        DesktopChecks.Check("Sections_OneBuildPerKeyPerTurn", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            shell.Settle();
            var turns = new List<(string Name, Dictionary<string, int> Builds)>();
            var current = new Dictionary<string, int>(StringComparer.Ordinal);
            c.SectionBuilt = key => current[key] = current.GetValueOrDefault(key) + 1;
            void Turn(string name)
            {
                int stations = c.Inspection!.Authored.Assignments.Count;
                for (int index = 0; index < stations; index++)
                    for (int read = 0; read < 3; read++) _ = c.SectionView(index);
                Dispatcher.UIThread.RunJobs();
                turns.Add((name, current));
                current = new Dictionary<string, int>(StringComparer.Ordinal);
            }
            try
            {
                Turn("settled");
                c.BeginAddStation();
                Wait(c.PromoteSliceAsync());
                shell.Settle();
                Turn("add station");
                c.Undo();
                shell.Settle();
                Turn("undo");
            }
            finally { c.SectionBuilt = null; }
            Console.WriteLine("MEASURE sections builds per turn: " + string.Join(", ", turns.Select(turn => $"{turn.Name} {turn.Builds.Values.Sum()}")));
            if (turns.Sum(turn => turn.Builds.Count) == 0) throw new Exception("no build was counted: the SectionBuilt seam is not wired");
            var over = turns.SelectMany(turn => turn.Builds.Where(pair => pair.Value > 1).Select(pair => $"{turn.Name}: {pair.Value} builds of {pair.Key}")).ToList();
            if (over.Count > 0) throw new Exception("one section build per key per turn: " + string.Join("; ", over.Take(3)));
        });

        // F8: every station's cached section equals a fresh ProfileAt by content, settled and inside every broadcast, over every
        // commit path, the section draft's entry, steps and finish included.
        DesktopChecks.Check("Sections_CacheEqualsFreshBuild_ByContent", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            string row = "file open";
            var broken = new List<string>();
            int compared = 0;
            void Compare(string where)
            {
                int stations = c.Inspection?.Authored.Assignments.Count ?? 0;
                for (int index = 0; index < stations; index++)
                {
                    int at = index;
                    compared++;
                    string cached = CurveRead(() => c.SectionView(at)), fresh = CurveRead(() => c.ActiveSession.ProfileAt(at));
                    if (cached != fresh) broken.Add($"{row}{where} station {at}: cache {Digest(cached)} != fresh {Digest(fresh)}");
                }
            }
            void Row(string name, Action act)
            {
                row = name;
                act();
                shell.Settle();
                Compare("");
            }
            Action inBroadcast = () => Compare(" (in broadcast)");
            c.Changed += inBroadcast;
            c.SectionChanged += inBroadcast;
            try
            {
                Row("file open", () => { });
                Row("field entry", () => Wait(c.ApplySpanAsync("1400")));
                Row("add station", () => { c.BeginAddStation(); Wait(c.PromoteSliceAsync()); });
                Row("twist add point", () => Wait(c.ApplyPointCommandAsync(new PointCommand.AddPoint("twist", 0.45))));
                var leading = c.Planform!.Leading.Points;
                var interior = leading[leading.Count / 2];
                var grab = new PointRef(interior.Curve, interior.Id);
                c.Select(new Selection.Points([grab]));
                shell.Settle();
                Row("drag frame", () =>
                {
                    if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
                    c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.0005, 20);
                    c.FlushGestureFrame();
                });
                Row("release", () => Wait(c.EndGestureAsync(GestureEnd.Release)));
                Row("undo", c.Undo);
                Row("redo", c.Redo);
                Row("analysis toggle on", c.ToggleAnalysis);
                Row("analysis toggle off", c.ToggleAnalysis);
                Row("section entry", shell.Enter);
                Row("section step landing", () => ReleaseSectionDrag(shell, 1, () => Dispatcher.UIThread.RunJobs()));
                Row("section step 2 landing", () => ReleaseSectionDrag(shell, 2, () => Dispatcher.UIThread.RunJobs()));
                Row("analysis toggle on (section)", c.ToggleAnalysis);
                Row("analysis toggle off (section)", c.ToggleAnalysis);
                Row("section leave", shell.Leave);
                Row("file open (reopen)", () => Wait(c.OpenFoilAsync(CfdWorkbench.Cli.Cli.ExampleBytes(), "Embedded Example")));
            }
            finally
            {
                c.Changed -= inBroadcast;
                c.SectionChanged -= inBroadcast;
            }
            Console.WriteLine($"MEASURE sections comparisons {compared}, mismatches {broken.Count}");
            if (broken.Count > 0) throw new Exception("the section cache differs from a fresh build: " + string.Join("; ", broken.Take(4)));
        });
    }

    // Track Z (docs/proof/track-z-channel-cache): the channel cache behind CurveFor, by Ruling 303's and Ruling 305's pattern.
    private static void ChannelCacheChecks()
    {
        // F1: a pool reader of CurveFor builds fresh and never touches the cache, so the cache's thread check does not fire, and
        // the read equals a fresh build.
        DesktopChecks.Check("Channels_ReadOffTheUiThread_BuildsFreshNotTheCache", () =>
        {
            // The inventoried pool reader (proof section 1.2): a direct command awaited with no UI context resumes on the pool, and
            // its Notify reconciles the selected twist point through CurveFor (ChannelPointExists).
            using var c = new WorkbenchController();
            Wait(c.NewFoilAsync());
            var broken = new List<string>();
            try
            {
                // Started from the pool (as ComparePaneTests.cs:68 does); the UI thread pumps while it waits, since the command's
                // Notify may marshal to it.
                var added = Task.Run(() => c.ApplyPointCommandAsync(new PointCommand.AddPoint("twist", 0.45)));
                Wait(added);
                if (added.GetAwaiter().GetResult() is not CommitOutcome.Committed)
                    throw new Exception("fixture: the twist add-point was refused");
            }
            catch (InvalidOperationException error) { broken.Add($"twist add-point continuation: {error.Message}"); }
            foreach (string curve in ChannelCurves())
            {
                string off;
                try { off = Task.Run(() => CurveRead(() => c.CurveFor(curve))).GetAwaiter().GetResult(); }
                catch (InvalidOperationException error) { broken.Add($"{curve}: {error.Message}"); continue; }
                string fresh = CurveRead(() => c.BuildChannel(curve)), cached = CurveRead(() => c.CurveFor(curve));
                if (off != fresh) broken.Add($"{curve}: off-thread {Digest(off)} != fresh {Digest(fresh)}");
                if (cached != fresh) broken.Add($"{curve}: cache {Digest(cached)} != fresh {Digest(fresh)}");
            }
            if (broken.Count > 0) throw new Exception("an off-thread channel read: " + string.Join("; ", broken.Take(3)));
        });

        // F2: a stress guard, not the red. Eight pool readers and the UI thread meet at a barrier each phase; the UI thread moves
        // the draft only between phases, so every read is compared with a fresh build of that phase's snapshot.
        DesktopChecks.Check("Channels_BarrierReads_EqualThePhaseSnapshot", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            var leading = c.Planform!.Leading.Points;
            var interior = leading[leading.Count / 2];
            var grab = new PointRef(interior.Curve, interior.Id);
            c.Select(new Selection.Points([grab]));
            shell.Settle();
            if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
            const int Readers = 8, Phases = 50;
            string[] curves = ChannelCurves();
            var draftField = typeof(WorkbenchController).GetField("draft",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var expected = new string[Phases][];
            var generations = new long[Phases];
            var broken = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using var barrier = new Barrier(Readers + 1);
            void Meet(string where)
            {
                if (!barrier.SignalAndWait(TimeSpan.FromSeconds(20))) throw new TimeoutException("the barrier timed out: " + where);
            }
            void Compare(int phase, string who)
            {
                for (int i = 0; i < curves.Length; i++)
                {
                    string curve = curves[i], read;
                    try { read = CurveRead(() => c.CurveFor(curve)); }
                    catch (Exception error) { broken.Enqueue($"phase {phase} {who} {curve}: {error.GetType().Name}: {error.Message}"); continue; }
                    if (read != expected[phase][i])
                        broken.Enqueue($"phase {phase} (generation {generations[phase]}) {who} {curve}: {Digest(read)} != fresh {Digest(expected[phase][i])}");
                }
            }
            var readers = Enumerable.Range(0, Readers).Select(reader => Task.Factory.StartNew(() =>
            {
                for (int phase = 0; phase < Phases; phase++)
                {
                    Meet($"reader {reader} opens phase {phase}");
                    Compare(phase, $"reader {reader}");
                    Meet($"reader {reader} closes phase {phase}");
                }
            }, TaskCreationOptions.LongRunning)).ToArray();
            try
            {
                for (int phase = 0; phase < Phases; phase++)
                {
                    expected[phase] = curves.Select(curve => CurveRead(() => c.BuildChannel(curve))).ToArray();
                    generations[phase] = ((SessionDraft?)draftField.GetValue(c))?.Generation ?? -1;
                    Meet($"the UI thread opens phase {phase}");
                    Compare(phase, "UI");
                    Meet($"the UI thread closes phase {phase}");
                    c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.00002 * (phase + 1), 20 + phase);
                    c.FlushGestureFrame();
                }
                if (!Task.WaitAll(readers, TimeSpan.FromSeconds(30))) throw new TimeoutException("the pool readers did not finish");
            }
            finally { Wait(c.EndGestureAsync(GestureEnd.Escape)); }
            Console.WriteLine($"MEASURE channels barrier: {Readers} pool readers and the UI thread, {Phases} phases, draft generations " +
                $"{generations[0]}..{generations[^1]} ({generations.Distinct().Count()} distinct), mismatches {broken.Count}");
            if (!broken.IsEmpty) throw new Exception("a phase-locked channel read differs from its phase's fresh build: " + string.Join("; ", broken.Take(3)));
        });

        // Step 3 (F3; E1's rule: the check raises no broadcast): track W's commit window. The field entry's accepted sampling is
        // held; the twist add-point commit is held after its action (CommitLandingHold), so the session has moved and Inspection
        // has not; then the sampling lands (RefreshAcceptedAsync -> NotifyLanding -> Notify). Inside that production broadcast
        // the cached twist channel equals a fresh build.
        DesktopChecks.Check("Channels_LandingInsideACommitWindow_CacheEqualsFreshBuild", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            var sampling = new TaskCompletionSource();
            var landing = new TaskCompletionSource();
            bool held = false;
            int samplings = 0;
            var reads = new List<string>();
            string before = "", inside = "";
            void InBroadcast()
            {
                string cached = CurveRead(() => c.CurveFor("twist")), fresh = CurveRead(() => c.BuildChannel("twist"));
                if (inside.Length == 0) inside = fresh;
                bool moved = c.Inspection?.Authored.Binding.SourceHash != c.ActiveSession.InspectAccepted().Authored.Binding.SourceHash;
                reads.Add($"{(moved ? "inside" : "outside")} the window: cache {Digest(cached)} {(cached == fresh ? "==" : "!=")} fresh {Digest(fresh)}");
            }
            Task commit = Task.CompletedTask;
            try
            {
                c.AcceptedSamplingHold = () => { samplings++; return sampling.Task; };
                Wait(c.ApplySpanAsync("1400"));
                WaitUntil(() => { shell.Settle(); return !c.SurfaceUpdating; });
                _ = c.CurveFor("twist");   // the cache holds the twist view under the key before the commit
                before = CurveRead(() => c.BuildChannel("twist"));
                c.CommitLandingHold = () => { held = true; return landing.Task; };
                commit = c.ApplyPointCommandAsync(new PointCommand.AddPoint("twist", 0.45));
                WaitUntil(() => held);
                c.Changed += InBroadcast;
                try
                {
                    sampling.SetResult();
                    WaitUntil(() => reads.Count > 0);
                }
                finally { c.Changed -= InBroadcast; }
            }
            finally
            {
                c.CommitLandingHold = null;
                c.AcceptedSamplingHold = null;
                sampling.TrySetResult();
                landing.TrySetResult();
            }
            Wait(commit);
            shell.Settle();
            Console.WriteLine($"MEASURE channel commit window ({samplings} held samplings): F3 fresh before the commit {Digest(before)}, " +
                $"inside {Digest(inside)}; " + string.Join("; ", reads));
            if (before == inside) throw new Exception("fixture (F3): the commit did not move the twist channel, so the check tests nothing");
            if (!reads[0].StartsWith("inside", StringComparison.Ordinal))
                throw new Exception("fixture: the sampling landed outside the commit window: " + reads[0]);
            if (reads.Any(read => read.Contains("!=", StringComparison.Ordinal)))
                throw new Exception("the channel cache differs from a fresh build inside a commit window: " + string.Join("; ", reads));
        });

        // F4: a commit between the cache's key read and its build (the ChannelKeyRead seam) moves the session. The view built from
        // the moved source is returned and not stored, so when an undo brings the old id back the cache does not answer it with
        // the moved bytes.
        DesktopChecks.Check("Channels_CommitBetweenKeyAndBuild_NotStored", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            shell.Settle();
            var cache = (System.Collections.IDictionary)typeof(WorkbenchController).GetField("channelViews",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(c)!;
            cache.Clear();   // the next read misses under the same key and reaches the seam
            string? before = c.ActiveSession.CurrentAcceptedId, moved = null;
            c.ChannelKeyRead = () =>
            {
                c.ChannelKeyRead = null;
                c.ActiveSession.ApplyPointCommand(Guid.NewGuid().ToString("D"), new PointCommand.AddPoint("twist", 0.45));
                moved = c.ActiveSession.CurrentAcceptedId;
            };
            try { _ = c.CurveFor("twist"); }
            finally { c.ChannelKeyRead = null; }
            c.Undo();
            shell.Settle();
            string? undone = c.ActiveSession.CurrentAcceptedId;
            string cached = CurveRead(() => c.CurveFor("twist")), fresh = CurveRead(() => c.BuildChannel("twist"));
            Console.WriteLine($"MEASURE key-read commit: accepted id before {before}, moved {moved}, after the undo {undone}; " +
                $"cache {Digest(cached)} {(cached == fresh ? "==" : "!=")} fresh {Digest(fresh)}");
            if (moved is null || moved == before) throw new Exception("fixture: the seam's commit did not move the session");
            if (undone != before) throw new Exception("fixture: the undo did not bring the old accepted id back, so a stored view is not observable");
            if (cached != fresh) throw new Exception($"a view built across a commit was stored under the old key: cache {Digest(cached)} != fresh {Digest(fresh)}");
        });

        // F6: one build per channel and key per UI turn, so a disabled cache fails here.
        DesktopChecks.Check("Channels_OneBuildPerKeyPerTurn", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            shell.Settle();
            var turns = new List<(string Name, Dictionary<string, int> Builds)>();
            var current = new Dictionary<string, int>(StringComparer.Ordinal);
            c.ChannelBuilt = key => current[key] = current.GetValueOrDefault(key) + 1;
            void Turn(string name)
            {
                foreach (string curve in ChannelCurves())
                    for (int read = 0; read < 3; read++) _ = c.CurveFor(curve);
                Dispatcher.UIThread.RunJobs();
                turns.Add((name, current));
                current = new Dictionary<string, int>(StringComparer.Ordinal);
            }
            try
            {
                Turn("settled");
                Wait(c.ApplyPointCommandAsync(new PointCommand.AddPoint("twist", 0.45)));
                Turn("twist add point");
                c.Undo();
                Turn("undo");
            }
            finally { c.ChannelBuilt = null; }
            Console.WriteLine("MEASURE channels builds per turn: " + string.Join(", ", turns.Select(turn => $"{turn.Name} {turn.Builds.Values.Sum()}")));
            if (turns.Sum(turn => turn.Builds.Count) == 0) throw new Exception("no build was counted: the ChannelBuilt seam is not wired");
            var over = turns.SelectMany(turn => turn.Builds.Where(pair => pair.Value > 1).Select(pair => $"{turn.Name}: {pair.Value} builds of {pair.Key}")).ToList();
            if (over.Count > 0) throw new Exception("one channel build per key per turn: " + string.Join("; ", over.Take(3)));
        });

        // F8: the cached channels equal a fresh build by content, settled and inside every broadcast, over every commit path.
        DesktopChecks.Check("Channels_CacheEqualsFreshBuild_ByContent", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            string[] curves = ChannelCurves();
            string row = "file open";
            var broken = new List<string>();
            int compared = 0;
            void Compare(string where)
            {
                foreach (string curve in curves)
                {
                    compared++;
                    string cached = CurveRead(() => c.CurveFor(curve)), fresh = CurveRead(() => c.BuildChannel(curve));
                    if (cached != fresh) broken.Add($"{row}{where} {curve}: cache {Digest(cached)} != fresh {Digest(fresh)}");
                }
            }
            void Row(string name, Action act)
            {
                row = name;
                act();
                shell.Settle();
                Compare("");
            }
            Action inBroadcast = () => Compare(" (in broadcast)");
            c.Changed += inBroadcast;
            c.SectionChanged += inBroadcast;
            try
            {
                Row("file open", () => { });
                Row("field entry", () => Wait(c.ApplySpanAsync("1400")));
                Row("add station", () => { c.BeginAddStation(); Wait(c.PromoteSliceAsync()); });
                Row("twist add point", () => Wait(c.ApplyPointCommandAsync(new PointCommand.AddPoint("twist", 0.45))));
                var leading = c.Planform!.Leading.Points;
                var interior = leading[leading.Count / 2];
                var grab = new PointRef(interior.Curve, interior.Id);
                c.Select(new Selection.Points([grab]));
                shell.Settle();
                Row("drag frame 1", () =>
                {
                    if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
                    c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.0005, 20);
                    c.FlushGestureFrame();
                });
                Row("drag frame 2", () => { c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.001, 21); c.FlushGestureFrame(); });
                Row("draft cancel (Esc)", () => Wait(c.EndGestureAsync(GestureEnd.Escape)));
                Row("drag frame 3", () =>
                {
                    if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
                    c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.0008, 20);
                    c.FlushGestureFrame();
                });
                Row("release", () => Wait(c.EndGestureAsync(GestureEnd.Release)));
                // A twist point free in value, dragged through the controller's gesture path: one draft id whose generations move the twist
                // content (frames 1 and 2 differ), so a key without the draft generation answers frame 1 in frame 2 (M4, track Z3).
                var twist = c.CurveFor("twist")!.Points;
                var bend = twist.Skip(1).Take(twist.Count - 2).First(point => point.Freedom is PointFreedom.ValueOnly or PointFreedom.Free);
                var bent = new PointRef(bend.Curve, bend.Id);
                c.Select(new Selection.Points([bent]));
                shell.Settle();
                Row("twist drag frame 1", () =>
                {
                    if (!c.BeginGesture(bent, GestureInput.Pointer)) throw new Exception("the twist drag did not begin");
                    c.UpdateGesture(bend.SpanMeters, bend.Ordinate + 0.05, 20);
                    c.FlushGestureFrame();
                });
                string frame1 = CurveRead(() => c.BuildChannel("twist"));
                Row("twist drag frame 2", () => { c.UpdateGesture(bend.SpanMeters, bend.Ordinate + 0.1, 21); c.FlushGestureFrame(); });
                Console.WriteLine($"MEASURE channels twist drag: frame 1 {Digest(frame1)}, frame 2 {Digest(CurveRead(() => c.BuildChannel("twist")))}, draft generation {c.Draft?.Generation}, ordinate {bend.Ordinate}");
                Row("twist drag cancel (Esc)", () => Wait(c.EndGestureAsync(GestureEnd.Escape)));
                Row("undo", c.Undo);
                Row("redo", c.Redo);
                Row("analysis toggle on", c.ToggleAnalysis);
                Row("analysis toggle off", c.ToggleAnalysis);
                Row("section entry", shell.Enter);
                Row("section step landing", () => ReleaseSectionDrag(shell, 1, () => Dispatcher.UIThread.RunJobs()));
                Row("analysis toggle on (section)", c.ToggleAnalysis);
                Row("analysis toggle off (section)", c.ToggleAnalysis);
                shell.Leave();
                Row("file open (reopen)", () => Wait(c.OpenFoilAsync(CfdWorkbench.Cli.Cli.ExampleBytes(), "Embedded Example")));
            }
            finally
            {
                c.Changed -= inBroadcast;
                c.SectionChanged -= inBroadcast;
            }
            Console.WriteLine($"MEASURE channels comparisons {compared}, mismatches {broken.Count}");
            if (broken.Count > 0) throw new Exception("the channel cache differs from a fresh build: " + string.Join("; ", broken.Take(4)));
        });
    }

    /// <summary>The channels CurveFor caches: every editable curve but the rails, which it reads from the Planform.</summary>
    private static string[] ChannelCurves() => PointModel.EditableCurves.Where(curve => curve is not ("leading" or "trailing")).ToArray();

    /// <summary>A read as its canonical text (D5's comparator), or "throws CODE" for a contract error.</summary>
    private static string CurveRead(Func<object?> read)
    {
        try { return PlanformCanon(read()); }
        catch (ContractError error) { return "throws " + error.Code; }
    }

    // Track S (Ruling 302, docs/proof/track-s-planform-broadcast): the Planform memo, and one model-area refresh per landing.
    private static void PlanformAndBroadcastChecks()
    {
        // D5: one build per distinct key per UI turn, over a section drag, its release and the assessment landing.
        DesktopChecks.Check("Planform_SectionReleaseTurns_OneBuildPerKey", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            shell.Enter();
            var turns = new List<Dictionary<string, int>>();
            var current = new Dictionary<string, int>(StringComparer.Ordinal);
            shell.Controller.PlanformBuilt = key => current[key] = current.GetValueOrDefault(key) + 1;
            void Turn()
            {
                Dispatcher.UIThread.RunJobs();
                turns.Add(current);
                current = new Dictionary<string, int>(StringComparer.Ordinal);
            }
            try
            {
                ReleaseSectionDrag(shell, 0, Turn);
                // Item 3: whole-view readers after the landing (a Side elevation key, the plan's chips) build nothing new.
                shell.Side.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = shell.Side, Key = Avalonia.Input.Key.Q });
                _ = shell.Host.ModelView.PlanCanvas.SliceChipName;
                Turn();
            }
            finally { shell.Controller.PlanformBuilt = null; }
            Console.WriteLine("MEASURE planform builds per turn (turns that built): " + string.Join(" ", turns.Select(turn => turn.Values.Sum()).Where(sum => sum > 0)));
            if (turns.Sum(turn => turn.Count) == 0) throw new Exception("no build was counted: the PlanformBuilt seam is not wired");
            var over = turns.SelectMany((turn, index) => turn.Where(pair => pair.Value > 1)
                .Select(pair => $"turn {index} built key {pair.Key} {pair.Value} times")).ToList();
            if (over.Count > 0)
                throw new Exception($"one Planform build per key per turn (main: 33 in the release turn, track R2); {string.Join("; ", over.Take(4))}");
        });

        // D5: the memoised view equals a fresh build by content, at every event and inside every broadcast.
        DesktopChecks.Check("Planform_MemoEqualsFreshBuild_ByContent", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            PlanformComparatorControl(c.BuildPlanform()!);
            if (c.BuildPlanform() == c.BuildPlanform())
                throw new Exception("two builds compared equal by record ==; the lists compare by reference, so == is not a content check");
            string row = "file open";
            var broken = new List<string>();
            int compared = 0;
            void Compare(string where)
            {
                compared++;
                string memo = PlanformRead(() => c.Planform), fresh = PlanformRead(c.BuildPlanform);
                if (memo != fresh) broken.Add($"{row}{where}: memo {Digest(memo)} != fresh {Digest(fresh)}");
            }
            void Row(string name, Action act)
            {
                row = name;
                string before = PlanformRead(c.BuildPlanform);
                act();
                shell.Settle();
                Compare("");
                string after = PlanformRead(c.BuildPlanform);
                Console.WriteLine($"MEASURE memo-row {name}: view {(before == after ? "unchanged" : "changed")} {Digest(after)}");
            }
            Action inBroadcast = () => Compare(" (in broadcast)");
            c.Changed += inBroadcast;
            c.SectionChanged += inBroadcast;
            try
            {
                Row("file open", () => { });
                Row("field entry", () => Wait(c.ApplySpanAsync("1400")));
                Row("add station", () => { c.BeginAddStation(); Wait(c.PromoteSliceAsync()); });
                var leading = c.Planform!.Leading.Points;
                var interior = leading[leading.Count / 2];
                var grab = new PointRef(interior.Curve, interior.Id);
                c.Select(new Selection.Points([grab]));
                shell.Settle();
                Row("drag frame 1", () =>
                {
                    if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
                    c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.0005, 20);
                    c.FlushGestureFrame();
                });
                Row("drag frame 2", () => { c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.001, 21); c.FlushGestureFrame(); });
                Row("draft cancel (Esc)", () => Wait(c.EndGestureAsync(GestureEnd.Escape)));
                Row("drag frame 3", () =>
                {
                    if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
                    c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.0008, 20);
                    c.FlushGestureFrame();
                });
                Row("release", () => Wait(c.EndGestureAsync(GestureEnd.Release)));
                Row("undo", c.Undo);
                Row("redo", c.Redo);
                Row("analysis toggle on", c.ToggleAnalysis);
                Row("analysis toggle off", c.ToggleAnalysis);
                Row("section entry", shell.Enter);
                Row("section step landing", () => ReleaseSectionDrag(shell, 1, () => Dispatcher.UIThread.RunJobs()));
                Row("analysis toggle on (section)", c.ToggleAnalysis);
                Row("analysis toggle off (section)", c.ToggleAnalysis);
                row = "failed parse";
                var draftField = typeof(WorkbenchController).GetField("draft",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                var held = draftField.GetValue(c);
                draftField.SetValue(c, ((SessionDraft)held!) with { Bytes = "not a foil source"u8.ToArray(), Generation = 99 });
                try
                {
                    var reads = Enumerable.Range(0, 3).Select(_ => PlanformRead(() => c.Planform)).Append(PlanformRead(c.BuildPlanform)).ToList();
                    Console.WriteLine($"MEASURE memo-row failed parse: {string.Join(", ", reads)}");
                    if (reads.Distinct().Count() != 1 || !reads[0].StartsWith("throws ", StringComparison.Ordinal))
                        broken.Add($"failed parse: reads {string.Join(", ", reads)}");
                }
                finally { draftField.SetValue(c, held); }
                Compare(" (restored)");
                shell.Leave();
                Row("file open (reopen)", () => Wait(c.OpenFoilAsync(CfdWorkbench.Cli.Cli.ExampleBytes(), "Embedded Example")));
            }
            finally
            {
                c.Changed -= inBroadcast;
                c.SectionChanged -= inBroadcast;
            }
            Console.WriteLine($"MEASURE memo comparisons {compared}, mismatches {broken.Count}");
            if (broken.Count > 0) throw new Exception("the memo differs from a fresh build: " + string.Join("; ", broken.Take(4)));
        });

        // Track W (docs/proof/track-w-memo-consistency, E1): a production broadcast inside a commit window, where a pool commit
        // has moved the session and Inspection has not followed. A field entry's accepted sampling is held; the add-station
        // commit is held after its action (CommitLandingHold); then the sampling lands (RefreshAcceptedAsync -> NotifyLanding ->
        // Notify) inside that window. Inside that broadcast the memo equals a fresh build.
        DesktopChecks.Check("Planform_LandingInsideACommitWindow_MemoEqualsFreshBuild", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            var sampling = new TaskCompletionSource();
            var landing = new TaskCompletionSource();
            bool held = false;
            int samplings = 0;
            var reads = new List<string>();
            void InBroadcast()
            {
                string memo = PlanformRead(() => c.Planform), fresh = PlanformRead(c.BuildPlanform);
                bool moved = c.Inspection?.Authored.Binding.SourceHash != c.ActiveSession.InspectAccepted().Authored.Binding.SourceHash;
                reads.Add($"{(moved ? "inside" : "outside")} the window: memo {Digest(memo)} {(memo == fresh ? "==" : "!=")} fresh {Digest(fresh)}");
            }
            void Until(string stage, Func<bool> condition)
            {
                try { WaitUntil(condition); }
                catch (TimeoutException)
                {
                    throw new Exception($"fixture: {stage} did not happen (status '{c.Status}', provenance '{c.Provenance}', selection {c.Selection}, gesture {c.Gesture})");
                }
            }
            Task promote = Task.CompletedTask;
            try
            {
                c.AcceptedSamplingHold = () => { samplings++; return sampling.Task; };
                Wait(c.ApplySpanAsync("1400"));
                // No surface build stays outstanding, so the surface timer cannot broadcast in the window.
                WaitUntil(() => { shell.Settle(); return !c.SurfaceUpdating; });
                c.CommitLandingHold = () => { held = true; return landing.Task; };
                // Placing the slice moves the interior η, so it starts a new accepted sampling: the held one that lands below.
                c.BeginAddStation();
                promote = c.PromoteSliceAsync();
                Until("the add-station commit reaching its hold", () => held);
                c.Changed += InBroadcast;
                try
                {
                    sampling.SetResult();
                    Until("the held sampling's landing broadcast", () => reads.Count > 0);
                }
                finally { c.Changed -= InBroadcast; }
            }
            finally
            {
                c.CommitLandingHold = null;
                c.AcceptedSamplingHold = null;
                sampling.TrySetResult();
                landing.TrySetResult();
            }
            Wait(promote);
            shell.Settle();
            Console.WriteLine($"MEASURE commit-window landing ({samplings} held samplings): " + string.Join("; ", reads));
            if (!reads[0].StartsWith("inside", StringComparison.Ordinal))
                throw new Exception("fixture: the sampling landed outside the commit window: " + reads[0]);
            if (reads.Any(read => read.Contains("!=", StringComparison.Ordinal)))
                throw new Exception("the memo differs from a fresh build inside a commit window: " + string.Join("; ", reads));
        });

        // Track W (E2): after each commit path settles, Inspection names the session's accepted source, and the first broadcast
        // after a pool commit lands already carries it.
        DesktopChecks.Check("Inspection_FollowsTheSession_OnEveryCommitPath", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            var broken = new List<string>();
            static string Short(string? hash) => hash is null ? "null" : hash[..Math.Min(12, hash.Length)];
            string SessionHash() => c.ActiveSession.InspectAccepted().Authored.Binding.SourceHash;
            void Quiet(string path)
            {
                WaitUntil(() =>
                {
                    shell.Settle();
                    return !c.SurfaceUpdating && c.Gesture == GestureState.Idle && !c.Provenance.Contains("sampling", StringComparison.Ordinal);
                });
                string? shown = c.Inspection?.Authored.Binding.SourceHash;
                string accepted = SessionHash();
                Console.WriteLine($"MEASURE inspection-path {path}: inspection {Short(shown)} session {Short(accepted)}");
                if (shown != accepted) broken.Add($"{path}: after quiescence Inspection names {Short(shown)}, the session {Short(accepted)}");
            }
            // Holds the pool commit after it moved the session, runs `during`, releases it, and reads the first broadcast after.
            void Held(string path, Func<Task> start, Action? during = null)
            {
                var release = new TaskCompletionSource();
                bool held = false;
                Task task = Task.CompletedTask;
                c.CommitLandingHold = () => { held = true; return release.Task; };
                try
                {
                    task = start();
                    WaitUntil(() => { shell.Settle(); return held && !c.SurfaceUpdating; });
                    during?.Invoke();
                }
                finally { c.CommitLandingHold = null; }
                string? first = null;
                void First() => first ??= c.Inspection?.Authored.Binding.SourceHash == SessionHash()
                    ? "matches" : $"Inspection {Short(c.Inspection?.Authored.Binding.SourceHash)} != session {Short(SessionHash())}";
                c.Changed += First;
                try
                {
                    release.SetResult();
                    Wait(task);
                }
                finally { c.Changed -= First; }
                if (first != "matches") broken.Add($"{path}: the first broadcast after the commit landed: {first ?? "none"}");
                Quiet(path);
            }
            Quiet("file open");
            Held("direct command, add station (:4243)", () => { c.BeginAddStation(); return c.PromoteSliceAsync(); });
            Held("direct command superseded during its await (:4242)", () => { c.BeginAddStation(); return c.PromoteSliceAsync(); }, () =>
            {
                var version = typeof(WorkbenchController).GetField("stateVersion",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                version.SetValue(c, (long)version.GetValue(c)! + 1);
            });
            var leading = c.Planform!.Leading.Points;
            var interior = leading[leading.Count / 2];
            var grab = new PointRef(interior.Curve, interior.Id);
            c.Select(new Selection.Points([grab]));
            shell.Settle();
            Held("point gesture Apply (:3806)", () =>
            {
                if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
                c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.0008, 20);
                c.FlushGestureFrame();
                return c.EndGestureAsync(GestureEnd.Release);
            });
            c.Undo();
            Quiet("undo, RefreshAcceptedAsync (:5068)");
            c.CloseFoil();
            shell.Settle();
            Console.WriteLine($"MEASURE inspection-path close (:5015): inspection {(c.Inspection is null ? "null" : "set")} planform {(c.Planform is null ? "null" : "set")}");
            if (c.Inspection is not null || c.Planform is not null) broken.Add("close (:5015): Inspection or Planform survives the close");
            if (broken.Count > 0) throw new Exception("Inspection does not follow the session: " + string.Join("; ", broken));
        });

        // Ruling 303 (track S2): CurveFor and ApplyPointCommandAsync read Planform from pool threads. A read off the UI thread
        // builds fresh and never touches the memo, so the memo's thread check does not fire, and every read equals a fresh build.
        DesktopChecks.Check("Planform_ReadOffTheUiThread_BuildsFreshNotTheMemo", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            var c = shell.Controller;
            var leading = c.Planform!.Leading.Points;
            var interior = leading[leading.Count / 2];
            var grab = new PointRef(interior.Curve, interior.Id);
            c.Select(new Selection.Points([grab]));
            shell.Settle();
            if (!c.BeginGesture(grab, GestureInput.Pointer)) throw new Exception("the plan drag did not begin");
            var broken = new List<string>();
            string OffThread(string what)
            {
                try { return Task.Run(() => PlanformRead(() => c.Planform)).GetAwaiter().GetResult(); }
                catch (InvalidOperationException error) { broken.Add($"{what}: {error.Message}"); return "memo touched"; }
            }
            try
            {
                for (int frame = 1; frame <= 6 && broken.Count == 0; frame++)
                {
                    // A pool thread reads while the UI thread moves the draft; then, with the UI thread still, a pool read, the
                    // memo and a fresh build agree by content.
                    var racing = Task.Run(() => OffThread($"frame {frame} (racing)"));
                    c.UpdateGesture(interior.SpanMeters, interior.Ordinate + 0.0002 * frame, 20 + frame);
                    c.FlushGestureFrame();
                    racing.GetAwaiter().GetResult();
                    string off = OffThread($"frame {frame}"), fresh = PlanformRead(c.BuildPlanform), memo = PlanformRead(() => c.Planform);
                    if (off != fresh) broken.Add($"frame {frame}: off-thread {Digest(off)} != fresh {Digest(fresh)}");
                    if (memo != fresh) broken.Add($"frame {frame}: memo {Digest(memo)} != fresh {Digest(fresh)}");
                }
            }
            finally { Wait(c.EndGestureAsync(GestureEnd.Escape)); }
            if (broken.Count > 0) throw new Exception("an off-thread Planform read: " + string.Join("; ", broken.Take(3)));
        });

        // D7: per SectionChanged site, the model area refreshes once, and right after each broadcast the shell already shows
        // what one more model-area refresh would show.
        DesktopChecks.Check("Section_EachLanding_RefreshesModelAreaOnce", () =>
        {
            var rows = new List<(string Site, long Refreshes, string Capture)>();
            var inconsistent = new List<string>();
            ShellFixture? shell = null;
            long started = 0, pending = 0;
            string Site() => SectionSite(Environment.StackTrace);
            void First() => started = shell?.Host.ModelView.ViewRefreshes ?? 0;
            void Captured(string site, long since)
            {
                var host = shell!.Host;
                long refreshes = host.ModelView.ViewRefreshes - since;
                string capture = ShellDump(host);
                typeof(ModelArea).GetMethod("Refresh", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .Invoke(host.ModelView, null);
                string again = ShellDump(host);
                if (capture != again) inconsistent.Add($"{site}: {FirstDifference(capture, again)}");
                rows.Add((site, refreshes, Digest(capture)));
            }
            void LastSection()
            {
                if (shell is null) return;
                if (Environment.StackTrace.Contains("WorkbenchController.NotifySection(", StringComparison.Ordinal)) pending = started;
                else Captured("SectionChanged:" + Site(), started);
            }
            void LastChanged()
            {
                if (shell is null || !Environment.StackTrace.Contains("WorkbenchController.NotifySection(", StringComparison.Ordinal)) return;
                Captured("NotifySection:" + Site(), pending);
            }
            using var fixture = shell = new ShellFixture(1280, 800, beforeHost: controller => controller.SectionChanged += First);
            var c = fixture.Controller;
            c.SectionChanged += LastSection;
            c.Changed += LastChanged;
            fixture.Enter();
            ReleaseSectionDrag(fixture, 0, () => Dispatcher.UIThread.RunJobs());
            Wait(c.UndoSectionStepAsync());
            WaitUntil(() => c.Section!.Assessment is not null);
            Wait(c.UndoSectionStepAsync());
            Wait(c.RedoSectionStepAsync());
            WaitUntil(() => c.Section!.Assessment is not null);
            c.CancelSection();
            fixture.Enter();
            try { Wait(c.FinishSectionAsync()); } catch (ContractError error) when (error.Code == "DSL-NOT-ASSESSED") { }
            ReleaseSectionDrag(fixture, 1, () => Dispatcher.UIThread.RunJobs());
            Wait(c.FinishSectionAsync());
            fixture.Settle();
            fixture.Enter();
            c.CloseFoil();
            c.SectionChanged -= LastSection;
            c.Changed -= LastChanged;
            for (int i = 0; i < rows.Count; i++)
                Console.WriteLine($"MEASURE section-site {i} {rows[i].Site} model_area_refreshes={rows[i].Refreshes} capture={rows[i].Capture}");
            if (inconsistent.Count > 0)
                throw new Exception("a broadcast left the shell behind a model-area refresh: " + string.Join("; ", inconsistent.Take(3)));
            var twice = rows.Where(item => item.Refreshes != 1).Select(item => $"{item.Site} refreshed the model area {item.Refreshes} times").ToList();
            if (twice.Count > 0) throw new Exception("one model-area refresh per section broadcast: " + string.Join("; ", twice.Take(4)));
        });
    }

    /// <summary>One section drag on the canvas, released, then turns until the released step is assessed.</summary>
    private static void ReleaseSectionDrag(ShellFixture shell, int run, Action turn)
    {
        var canvas = shell.Canvas;
        Point At(Point local) => canvas.TranslatePoint(local, shell.Window)!.Value;
        var point = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
        var from = canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        canvas.RaiseEvent(new PointerPressedEventArgs(canvas, pointer, shell.Window, At(from), 1,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        turn();
        var to = from + new Vector(6, run % 2 == 0 ? -6 : 6);
        canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, shell.Window, At(to), 2,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
        turn();
        int cursor = shell.Controller.Section!.Draft.Cursor;
        canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, shell.Window, At(to), 3,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        do
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("The released step was not assessed");
            turn();
            Thread.Yield();
        } while (shell.Controller.Section!.Assessment is null || shell.Controller.Section.Draft.Cursor != cursor + 1);
    }

    /// <summary>The controller method that raised the broadcast, from the stack (async and lambda frames named by their method).</summary>
    private static string SectionSite(string stack)
    {
        foreach (var line in stack.Split('\n'))
        {
            int at = line.IndexOf("WorkbenchController.", StringComparison.Ordinal);
            if (at < 0) continue;
            string frame = line[(at + "WorkbenchController.".Length)..];
            int open = frame.IndexOf('(');
            string name = open < 0 ? frame.Trim() : frame[..open];
            if (System.Text.RegularExpressions.Regex.Match(name, @"<([A-Za-z_]\w*)>") is { Success: true } inner) name = inner.Groups[1].Value;
            if (name is "RaiseSectionChanged" or "NotifySection" or "Notify" or "add_SectionChanged") continue;
            return name;
        }
        return "?";
    }

    /// <summary>The panes, status strip and mode bar as text: each named or text-bearing control, its visibility and state.</summary>
    internal static string ShellDump(Control root)
    {
        var text = new System.Text.StringBuilder();
        foreach (var control in root.GetVisualDescendants().OfType<Control>())
        {
            string? value = control switch { TextBlock block => block.Text, TextBox box => box.Text, _ => null };
            if (value is null && control is not Button && string.IsNullOrEmpty(control.Name)) continue;
            text.Append(control.GetType().Name).Append('#').Append(control.Name)
                .Append(control.IsEffectivelyVisible ? " visible" : " hidden").Append(control.IsEffectivelyEnabled ? " enabled " : " disabled ")
                .Append(value).Append('\n');
        }
        return text.ToString();
    }

    private static string FirstDifference(string left, string right)
    {
        var a = left.Split('\n');
        var b = right.Split('\n');
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            string x = i < a.Length ? a[i] : "<none>", y = i < b.Length ? b[i] : "<none>";
            if (x != y) return $"line {i}: '{x}' then '{y}'";
        }
        return "same lines";
    }

    private static string Digest(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..12];

    /// <summary>A read as its canonical text, or "throws CODE" for a contract error.</summary>
    private static string PlanformRead(Func<PlanformView?> read)
    {
        try { return PlanformCanon(read()); }
        catch (ContractError error) { return "throws " + error.Code; }
    }

    /// <summary>
    /// D5's comparator: a canonical serialization of every public property, nested records and lists included (RoundTip and
    /// the derived Degree too), doubles in round-trip form. Record == compares the lists by reference, so it cannot serve.
    /// </summary>
    private static string PlanformCanon(object? value)
    {
        var text = new System.Text.StringBuilder();
        void Write(object? item, int depth)
        {
            if (depth > 24) throw new Exception("PlanformCanon: the view nests deeper than 24 levels");
            switch (item)
            {
                case null: text.Append("null"); return;
                case string s: text.Append('"').Append(s).Append('"'); return;
                case double d: text.Append(d.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); return;
                case IFormattable f when item.GetType().IsPrimitive || item is Enum or decimal:
                    text.Append(f.ToString(null, System.Globalization.CultureInfo.InvariantCulture)); return;
                case bool b: text.Append(b ? "true" : "false"); return;
                case System.Collections.IEnumerable items:
                    text.Append('[');
                    foreach (var element in items) { Write(element, depth + 1); text.Append(','); }
                    text.Append(']');
                    return;
            }
            var type = item.GetType();
            text.Append(type.Name).Append('{');
            foreach (var property in type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                         .Where(property => property.GetIndexParameters().Length == 0).OrderBy(property => property.Name, StringComparer.Ordinal))
            {
                text.Append(property.Name).Append('=');
                Write(property.GetValue(item), depth + 1);
                text.Append(';');
            }
            text.Append('}');
        }
        Write(value, 0);
        return text.ToString();
    }

    /// <summary>D5's negative control: a copy compares equal, and a change to each field (and to nested lists) is reported.</summary>
    private static void PlanformComparatorControl(PlanformView view)
    {
        string original = PlanformCanon(view);
        if (PlanformCanon(view with { }) != original) throw new Exception("comparator control: a copy compared different");
        var changed = new (string Field, PlanformView View)[]
        {
            ("SourceHash", view with { SourceHash = view.SourceHash + "x" }),
            ("Basis", view with { Basis = view.Basis + "x" }),
            ("Generation", view with { Generation = view.Generation + 1 }),
            ("Version", view with { Version = view.Version + "x" }),
            ("HalfSpanMeters", view with { HalfSpanMeters = Math.BitIncrement(view.HalfSpanMeters) }),
            ("Leading", view with { Leading = view.Leading with { Ceiling = view.Leading.Ceiling + 1 } }),
            ("Leading.Points", view with { Leading = view.Leading with { Points = view.Leading.Points.Skip(1).ToList() } }),
            ("Trailing", view with { Trailing = view.Trailing with { Samples = view.Trailing.Samples.Skip(1).ToList() } }),
            ("Stations", view with { Stations = view.Stations.Skip(1).ToList() }),
            ("RoundTip", view with { RoundTip = !view.RoundTip }),
        };
        var missed = changed.Where(item => PlanformCanon(item.View) == original).Select(item => item.Field).ToList();
        if (missed.Count > 0) throw new Exception("comparator control: no difference reported for " + string.Join(", ", missed));
        Console.WriteLine($"MEASURE planform comparator control: {changed.Length} of {changed.Length} field changes reported");
    }

    // Readiness tier (wall time; load-sensitive, so never in the fast ring): one section drag through the whole shell.
    // A move is the move handler, its dispatcher jobs and one render of the canvas; the target is one 60 Hz frame (16 ms).
    // Measured before the fix (load 20-34): 552-896 ms median per move, 1.27-2.18 s from release to the first frame.
    internal static void RunReadiness()
    {
        DesktopChecks.Check("Readiness_SectionDragMove_Under16Ms", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            shell.Enter();
            var canvas = shell.Canvas;
            var point = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            var from = canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
            var size = new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height);
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            Point At(Point local) => canvas.TranslatePoint(local, shell.Window)!.Value;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            canvas.RaiseEvent(new PointerPressedEventArgs(canvas, pointer, shell.Window, At(from), 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
            Dispatcher.UIThread.RunJobs();
            double press = watch.Elapsed.TotalMilliseconds;
            var moves = new List<double>();
            for (int i = 1; i <= 20; i++)
            {
                watch.Restart();
                canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, shell.Window, At(from + new Vector(i * 2, -i)),
                    (ulong)(1 + i), new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
                Dispatcher.UIThread.RunJobs();
                using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
                moves.Add(watch.Elapsed.TotalMilliseconds);
            }
            int cursor = shell.Controller.Section!.Draft.Cursor;
            watch.Restart();
            canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, shell.Window, At(from + new Vector(40, -20)), 30,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            WaitUntil(() => shell.Controller.Section!.Draft.Cursor == cursor + 1);
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size)) bitmap.Render(canvas);
            double released = watch.Elapsed.TotalMilliseconds;
            WaitUntil(() => shell.Controller.Section!.Assessment is not null);
            double assessed = watch.Elapsed.TotalMilliseconds;
            double p95 = moves.Order().ElementAt((int)Math.Ceiling(.95 * moves.Count) - 1);
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"READINESS SectionDragMove value_ms={p95:F3} target_ms=16 median_ms={moves.Order().ElementAt(moves.Count / 2):F3} press_ms={press:F3} release_to_drawn_ms={released:F3} release_to_assessed_ms={assessed:F3} samples={moves.Count}"));
            if (p95 >= 16) Console.WriteLine("READINESS-MISS SectionDragMove p95 over one 60 Hz frame; read with the load average");
        });
        // The UI thread's longest block from a release (or a nudge run's key-up) until the certificate answers: the release
        // handler itself, then each dispatcher turn. landing_ms is the turn in which the assessment result was applied.
        // Measured before release-freeze (load 34): ~660 ms on release (step apply 173-219 ms + one RefreshPanes 240-300 ms),
        // ~300-400 ms on the assessment landing.
        DesktopChecks.Check("Readiness_SectionReleaseFreeze_Under50Ms", () =>
        {
            using var shell = new ShellFixture(1280, 800);
            shell.Enter();
            var loadMark = DesktopChecks.MarkLoad();
            var canvas = shell.Canvas;
            Point At(Point local) => canvas.TranslatePoint(local, shell.Window)!.Value;
            var handlers = new List<double>();
            var blocks = new List<double>();
            var landings = new List<double>();
            (double Block, double Landing) Settle(int cursor)
            {
                double block = 0, landing = 0;
                var turn = System.Diagnostics.Stopwatch.StartNew();
                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
                while (DateTime.UtcNow < deadline)
                {
                    bool assessed = shell.Controller.Section!.Assessment is not null;
                    if (assessed && shell.Controller.Section.Draft.Cursor == cursor) return (block, landing);
                    turn.Restart();
                    Dispatcher.UIThread.RunJobs();
                    double ms = turn.Elapsed.TotalMilliseconds;
                    block = Math.Max(block, ms);
                    if (!assessed && shell.Controller.Section!.Assessment is not null) landing = ms;
                    Thread.Yield();
                }
                throw new TimeoutException("The released step was not assessed");
            }
            for (int run = 0; run < 3; run++)
            {
                var point = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
                var from = canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
                using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
                canvas.RaiseEvent(new PointerPressedEventArgs(canvas, pointer, shell.Window, At(from), 1,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
                Dispatcher.UIThread.RunJobs();
                var to = from + new Vector(6, run % 2 == 0 ? -6 : 6);
                canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, shell.Window, At(to), 2,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
                Dispatcher.UIThread.RunJobs();
                int cursor = shell.Controller.Section!.Draft.Cursor;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, shell.Window, At(to), 3,
                    new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
                double handler = watch.Elapsed.TotalMilliseconds;
                var (block, landing) = Settle(cursor + 1);
                handlers.Add(handler);
                blocks.Add(Math.Max(handler, block));
                landings.Add(landing);
            }
            // A nudge run: ten plain arrow presses, then the key-up that makes it one step.
            var nudged = shell.Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            canvas.SelectedVertex = (nudged.Curve, nudged.Id);
            shell.Controller.Select(new Selection.Points([new PointRef(nudged.Curve, nudged.Id, shell.Controller.Section!.Draft.Profile)]));
            Dispatcher.UIThread.RunJobs();
            int before = shell.Controller.Section!.Draft.Cursor;
            var keys = new List<double>();
            var key = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 10; i++)
            {
                key.Restart();
                canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = canvas, Key = Key.Up });
                Dispatcher.UIThread.RunJobs();
                keys.Add(key.Elapsed.TotalMilliseconds);
            }
            key.Restart();
            canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Source = canvas, Key = Key.Up });
            double keyUp = key.Elapsed.TotalMilliseconds;
            var (nudgeBlock, nudgeLanding) = Settle(before + 1);
            static double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
            double worst = blocks.Max();
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"READINESS SectionReleaseFreeze value_ms={worst:F3} target_ms=50 release_handler_median_ms={Median(handlers):F3} release_block_median_ms={Median(blocks):F3} landing_median_ms={Median(landings):F3} nudge_key_median_ms={Median(keys):F3} nudge_key_max_ms={keys.Max():F3} nudge_keyup_ms={keyUp:F3} nudge_block_ms={Math.Max(keyUp, nudgeBlock):F3} nudge_landing_ms={nudgeLanding:F3} samples={blocks.Count}"));
            // Ruling 81 (track N2, C1): the shared verdict and load source, so the freeze fails at a quiet load and prints
            // READINESS-MISS (no PASS) above the gate.
            DesktopChecks.RequireFrameBudget("Readiness_SectionReleaseFreeze_Under50Ms", worst, 50, loadMark);
        });
    }

    /// <summary>The drawn curves' screen polylines, for "did the curve follow" checks.</summary>
    private static double MaxOffset(IReadOnlyList<Point> moved, IReadOnlyList<Point> rest) =>
        moved.Select(point => rest.Min(other => Point.Distance(point, other))).Aggregate(Math.Max);

    /// <summary>
    /// Review captures of the built app (CFDW_EDT_CAPTURE=&lt;dir&gt;): the approved mockup's paired screens 2, 2b, 2c and 3
    /// in the Precision workspace in a window opened at 1280 × 800 (the app's launch size, so the side bars open at their
    /// 260 px), light and dark. Off by default; never part of the gate.
    /// </summary>
    public static void Capture()
    {
        if (Environment.GetEnvironmentVariable("CFDW_EDT_CAPTURE") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        foreach (var (variant, theme) in new[] { (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark") })
            CaptureTheme(directory, variant, theme);
    }

    private static void CaptureTheme(string directory, Avalonia.Styling.ThemeVariant variant, string theme)
    {
        using var shell = new ShellFixture(1280, 800);
        var controller = shell.Controller;
        shell.Window.RequestedThemeVariant = variant;
        shell.Host.ApplyWorkspace(WorkspaceId.Precision);
        shell.Enter();
        void Step(SectionStep step) { Wait(shell.Host.ApplySectionStepAsync(step)); Assessed(); }
        void Assessed()
        {
            WaitUntil(() => controller.Section is not { Draft.StepCount: > 0, Assessment: null });
            shell.Settle();
        }
        void Pick(string curve, string id)
        {
            controller.Select(new Selection.Points([new PointRef(curve, id, controller.Section!.Draft.Profile)]));
            shell.Settle();
        }
        void Show()
        {
            if (shell.Host.StatusStrip.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == "StatusTryAgainButton") is
                { IsEffectivelyVisible: true } action)
                action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            shell.Settle();
        }
        void Save(string name)
        {
            shell.Settle();
            name = name.Replace("-light.png", $"-{theme}.png", StringComparison.Ordinal);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(
                new PixelSize((int)shell.Window.ClientSize.Width, (int)shell.Window.ClientSize.Height));
            bitmap.Render(shell.Window);
            bitmap.Save(Path.Combine(directory, name));
            Console.WriteLine($"CAPTURE {name} strip '{shell.Host.StatusStrip.Text}' refusal {controller.SectionRefitRefusal} reason-box {shell.View.FindControl<Border>("ModeReasonBox")!.IsVisible} '{shell.View.FindControl<TextBlock>("ModeReason")!.Text}' finish-reason '{controller.Section?.FinishReason}'");
        }

        // 2: upper point 4 made an anchor (paired), Horizontal, selected, after Fit Selection.
        string id = controller.SectionCurve(SurfaceSide.Upper)!.Points[3].Id;
        Step(new SectionStep.SetType(SurfaceSide.Upper, id, true));
        Step(new SectionStep.SetTangent(SurfaceSide.Upper, id, TangentKind.Horizontal, null, null));
        var upper = controller.SectionCurve(SurfaceSide.Upper)!.Points;
        int anchor = upper.ToList().FindIndex(point => point.Role == PointRole.Anchor);
        Pick("upper", upper[anchor].Id);
        shell.Canvas.FitSelection();
        Save("edt-s2-light.png");

        // 2b: the control after the anchor's tail handle typed to x 60 % (the mockup's XM); its lower partner moves too.
        var moved = upper[anchor + 3];
        Step(new SectionStep.Move(SurfaceSide.Upper, moved.Id, 0.60, moved.Ordinate));
        Pick("upper", moved.Id);
        shell.Canvas.Fit();
        Save("edt-s2b-light.png");
        Wait(controller.UndoSectionStepAsync());
        Assessed();

        // 2c: Anchor → Control on the anchor; refused when the lower refit is over the limit, with its marker.
        Pick("upper", upper[anchor].Id);
        Step(new SectionStep.SetType(SurfaceSide.Upper, upper[anchor].Id, false));
        Show();
        Save("edt-s2c-light.png");

        // 3: a lower point dragged up through the upper surface: Finish off with its reason tied to it, the strip warning
        // with Show; the full chord view (Fit), as the mockup draws it, so the crossing shows on the whole section.
        var lower = controller.SectionCurve(SurfaceSide.Lower)!.Points;
        var low = lower[lower.Count - 3];
        Step(new SectionStep.Move(SurfaceSide.Lower, low.Id, low.SpanMeters, 0.10));
        Pick("lower", low.Id);
        shell.Canvas.Fit();
        Save("edt-s3-light.png");
        controller.CancelSection();
    }

    private static int Distance(Color colour, Color target) =>
        Math.Abs(colour.R - target.R) + Math.Abs(colour.G - target.G) + Math.Abs(colour.B - target.B);

    private static void Expect(PropertiesCellsTests.Pixels pixels, Point centre, double dx, double dy, Color target, string what)
    {
        if (!Near(pixels, centre + new Vector(dx, dy), 0.5, target))
            throw new Exception($"{what}: {pixels.At((int)Math.Round(centre.X + dx), (int)Math.Round(centre.Y + dy))} is not {target}");
    }

    private static void NotNear(PropertiesCellsTests.Pixels pixels, Point centre, double dx, double dy, Color target, string what)
    {
        var colour = pixels.At((int)Math.Round(centre.X + dx), (int)Math.Round(centre.Y + dy));
        if (Distance(colour, target) < 60) throw new Exception($"{what}: {colour} is {target}");
    }

    // A pixel within radius (in whole pixels, rounding the centre) that is close to the target colour.
    private static bool Near(PropertiesCellsTests.Pixels pixels, Point at, double radius, Color target)
    {
        int r = (int)Math.Ceiling(radius);
        for (int y = (int)Math.Round(at.Y) - r; y <= (int)Math.Round(at.Y) + r; y++)
            for (int x = (int)Math.Round(at.X) - r; x <= (int)Math.Round(at.X) + r; x++)
                if (Distance(pixels.At(x, y), target) < 60) return true;
        return false;
    }

    private static Color ColourOf(StyledElement scope, string key) =>
        scope.TryFindResource(key, scope.ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? brush.Color : throw new Exception("No theme brush " + key);

    // A deadline, not a turn count: a section step now applies on the thread pool (§7 Concurrency), and under load a
    // fixed number of dispatcher turns can pass before it lands.
    // Ruling 307: pumps only the jobs at or above Input (a landing continuation, layout, render), never a Background job.
    private static void PumpAboveInput(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("The section state did not land above Input");
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Input);
            Thread.Yield();
        }
    }

    private static void LandAboveInput(WorkbenchController controller) => PumpAboveInput(() => !controller.SectionStepPending);

    // G4 (track AC): after idle, the last Changed broadcast carried the current section and status, so every Changed
    // subscriber (panes, model area, plan, elevation, the Undo menu, the title) read the current state; and the shell shows
    // what a fresh pane and model-area build shows.
    private sealed class Published
    {
        private readonly WorkbenchController controller;
        internal SectionMode? Section;
        internal string? Status;
        internal int Broadcasts;
        internal Published(WorkbenchController controller)
        {
            this.controller = controller;
            controller.Changed += () => { Section = controller.Section; Status = controller.Status; Broadcasts++; };
        }

        internal string Require(ShellFixture shell, string when)
        {
            if (!ReferenceEquals(Section, controller.Section) || Status != controller.Status)
                throw new Exception($"{when}: the last broadcast published cursor {Section?.Draft.Cursor} '{Section?.FinishReason}' status '{Status}', " +
                    $"the state is cursor {controller.Section?.Draft.Cursor} '{controller.Section?.FinishReason}' status '{controller.Status}'");
            string shown = ShellDump(shell.Host);
            shell.Host.RefreshPanes();
            typeof(ModelArea).GetMethod("Refresh", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(shell.Host.ModelView, null);
            shell.Window.UpdateLayout();
            string fresh = ShellDump(shell.Host);
            if (shown != fresh) throw new Exception($"{when}: the shell differs from a fresh build: {FirstDifference(shown, fresh)}");
            return shown;
        }
    }

    private static void WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("Section editor state did not settle");
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
    }

    private static bool TryWaitUntil(Func<bool> condition)
    {
        for (int i = 0; i < 2000; i++)
        {
            if (condition()) return true;
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        return false;
    }

    /// <summary>
    /// SECTION-EDITOR-LOAD-FLAKE control: counts Changed, SectionChanged and SelectionChanged and keeps, for each, the event,
    /// the draft generation, CheckAccess() and the handler's stack, so a failure line names its notifier.
    /// </summary>
    private sealed class NotifyProbe : IDisposable
    {
        private readonly WorkbenchController controller;
        private readonly List<string> seen = [];
        private readonly Action changed, sectionChanged, selectionChanged;
        internal int Count => seen.Count;

        internal NotifyProbe(WorkbenchController controller)
        {
            this.controller = controller;
            changed = () => Record("Changed");
            sectionChanged = () => Record("SectionChanged");
            selectionChanged = () => Record("SelectionChanged");
            controller.Changed += changed;
            controller.SectionChanged += sectionChanged;
            controller.SelectionChanged += selectionChanged;
        }

        private void Record(string name) => seen.Add(
            $"[{name} generation={controller.Section?.Draft.Generation} ui={Dispatcher.UIThread.CheckAccess()} stack={Compact(Environment.StackTrace)}]");

        private static string Compact(string stack) => string.Join(" <- ", stack.Split('\n')
            .Select(line => line.Trim()).Where(line => line.StartsWith("at CfdWorkbench", StringComparison.Ordinal))
            .Where(line => !line.Contains("NotifyProbe", StringComparison.Ordinal))
            .Select(line => line[3..]).Select(ShortFrame).Take(10));

        // "Ns.Type.Method(args) in /long/path/File.cs:line 12" becomes "Type.Method File.cs:12".
        private static string ShortFrame(string frame)
        {
            int open = frame.IndexOf('(');
            string method = string.Join('.', (open < 0 ? frame : frame[..open]).Split('.').TakeLast(2));
            int at = frame.LastIndexOf(" in ", StringComparison.Ordinal);
            return at < 0 ? method : method + " " + Path.GetFileName(frame[(at + 4)..].Split(":line ")[0]) + ":" + frame[(frame.LastIndexOf(":line ", StringComparison.Ordinal) + 6)..];
        }

        /// <summary>The first notifications with their data, on one line (a FAIL line is one line).</summary>
        internal string Describe() => string.Join(" ", seen.Take(3));

        public void Dispose()
        {
            controller.Changed -= changed;
            controller.SectionChanged -= sectionChanged;
            controller.SelectionChanged -= selectionChanged;
        }
    }

    /// <summary>A mesh seam that holds each job until <see cref="ReleaseAll"/>, then computes the real mesh.</summary>
    private sealed class HeldSurfaces
    {
        private readonly List<(byte[] Bytes, string Basis, long Generation, TaskCompletionSource<SurfaceView> Gate)> calls = [];
        private int released;

        internal int Pending { get { lock (calls) return calls.Count - released; } }

        internal Task<SurfaceView> Compute(byte[] source, string basis, long generation, CancellationToken cancellation)
        {
            var gate = new TaskCompletionSource<SurfaceView>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (calls) calls.Add((source, basis, generation, gate));
            return gate.Task;
        }

        internal void ReleaseAll()
        {
            lock (calls)
                while (released < calls.Count)
                {
                    var (bytes, basis, generation, gate) = calls[released++];
                    gate.SetResult(Placement.Surface(bytes, basis, generation, CancellationToken.None));
                }
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal WorkbenchController Controller { get; }
        internal ModelArea Area { get; } = new();
        internal Window Window { get; }
        internal SectionEditorView View => Area.FindControl<SectionEditorView>("SectionModeEditor")!;
        internal SectionCanvas Canvas => View.FindControl<SectionCanvas>("ModeCanvas")!;
        internal TextBlock Text(string name) => View.FindControl<TextBlock>(name)!;
        internal Button Button(string name) => View.FindControl<Button>(name)!;

        /// <param name="assessmentGate">The controller's CTL seam: it delays the real <c>AssessSection</c>, never replaces it.</param>
        /// <param name="stepGate">The controller's CTL seam: it runs where a step applies, before Core's patch, never replacing it.</param>
        /// <summary>Set by <c>holdSurfaces</c>: the mesh jobs the controller asked for, each finishing only when released.</summary>
        internal HeldSurfaces? Held { get; }

        /// <param name="holdSurfaces">The controller's mesh seam: no surface job completes until the test releases it.</param>
        internal Fixture(Func<long, Task>? assessmentGate = null, Action<long>? stepGate = null, bool holdSurfaces = false)
        {
            if (holdSurfaces) Held = new HeldSurfaces();
            Controller = new WorkbenchController(surfaceCompute: Held is null ? null : Held.Compute,
                sectionAssessmentGate: assessmentGate, sectionStepGate: stepGate);
            Wait(Controller.OpenExampleAsync());
            Area.PlanCanvas.Controller = Controller;
            Window = new Window { Content = Area, Width = 1280, Height = 800 };
            Window.Show();
            Area.ShowFoilOpen(true);
            Reset();
        }

        internal void Reset()
        {
            if (Controller.Section is not null) Controller.CancelSection();
            var station = Controller.Inspection!.Authored.Assignments[0];
            Controller.Select(new Selection.Station(0, station.Eta));
            Wait(Controller.EnterSectionAsync(0, EntryOrigin.Side));
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>
        /// SECTION-EDITOR-LOAD-FLAKE control: Reset's section entry queues a mesh job that finishes on a pool thread and
        /// notifies the shell when its continuation next runs. A check that counts notifications over a window drains it first.
        /// </summary>
        internal void SettleSurface() => WaitUntil(() =>
        {
            Held?.ReleaseAll();
            return Controller.WhenSurfaceSettledAsync().IsCompleted;
        });

        internal void Select(PointView point)
        {
            Canvas.SelectedVertex = (point.Curve, point.Id);
            Controller.Select(new Selection.Points([new PointRef(point.Curve, point.Id, Controller.Section!.Draft.Profile)]));
        }

        internal void Key(Key key, KeyModifiers modifiers = KeyModifiers.None) => Canvas.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Source = Canvas, Key = key, KeyModifiers = modifiers
        });

        internal Point Local(PointView point) => Canvas.ModelToScreen(point.SpanMeters, point.Ordinate);
        internal Point Centre(PointView point) => Canvas.TranslatePoint(Local(point), Window)!.Value;
        internal Color Colour(string key) => ColourOf(Canvas, key);

        /// <summary>Screen 2: upper point 4 made a (paired) anchor; nothing selected. Returns an anchor, a control and the nose.</summary>
        internal (PointView Anchor, PointView Control, PointView Nose) ResetWithAnchor()
        {
            Reset();
            var target = Controller.SectionCurve(SurfaceSide.Upper)!.Points[3];
            Wait(Controller.ApplySectionStepAsync(new SectionStep.SetType(SurfaceSide.Upper, target.Id, true)));
            Controller.Select(new Selection.Station(0, Controller.Inspection!.Authored.Assignments[0].Eta));
            Dispatcher.UIThread.RunJobs();
            var points = Controller.SectionCurve(SurfaceSide.Upper)!.Points;
            return (points.First(point => point.Role == PointRole.Anchor), points.First(point => point.Role == PointRole.Control), points[0]);
        }

        /// <summary>Screen 3: upper cv-3 pulled through the lower surface; returns the crossing once it is assessed.</summary>
        internal (double X0, double X1) Cross() => CrossSection(Controller);

        internal void KeyUp(Key key) => Canvas.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyUpEvent, Source = Canvas, Key = key
        });

        internal Pointer NewPointer() => new(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        private Point WindowPoint(Point local) => Canvas.TranslatePoint(local, Window)!.Value;
        internal Pointer Press(Point local, int clicks = 1)
        {
            var pointer = NewPointer();
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, pointer, Window, WindowPoint(local), 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, clicks));
            Dispatcher.UIThread.RunJobs();
            return pointer;
        }

        internal void Move(Pointer pointer, Point local)
        {
            Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, pointer, Window, WindowPoint(local), 2,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
            Dispatcher.UIThread.RunJobs();
        }

        internal void Release(Pointer pointer, Point local)
        {
            Canvas.RaiseEvent(new PointerReleasedEventArgs(Canvas, pointer, Window, WindowPoint(local), 3,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            pointer.Dispose();
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose() { Window.Close(); Controller.Dispose(); }
    }

    private static (double X0, double X1) CrossSection(WorkbenchController controller)
    {
        var point = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
        Wait(controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, "cv-3", point.SpanMeters, -0.3)));
        WaitUntil(() => controller.Section!.Assessment is not null);
        Dispatcher.UIThread.RunJobs();
        var mode = controller.Section!;
        return Sections.DisplayCrossing(mode.Draft.Bytes, mode.Draft.Assignment) ?? throw new Exception("The pulled point does not cross");
    }

    /// <summary>The whole shell (Side view, Properties, Show), for the Return/Tab and Show checks.</summary>
    private sealed class ShellFixture : IDisposable
    {
        internal WorkbenchController Controller { get; }
        internal ShellHost Host { get; }
        internal Window Window { get; }
        internal ElevationView Side => Host.ModelView.FindControl<ElevationView>("SideElevation")!;
        internal SectionEditorView View => Host.ModelView.FindControl<SectionEditorView>("SectionModeEditor")!;
        internal SectionCanvas Canvas => View.FindControl<SectionCanvas>("ModeCanvas")!;
        internal Color Colour(string key) => ColourOf(Canvas, key);

        // beforeHost runs before the shell subscribes, so a handler it adds runs first in each broadcast.
        internal ShellFixture(double width = 1400, double height = 1000, Func<long, Task>? assessmentGate = null,
            Action<WorkbenchController>? beforeHost = null)
        {
            Controller = new WorkbenchController(sectionAssessmentGate: assessmentGate);
            beforeHost?.Invoke(Controller);
            Wait(Controller.OpenExampleAsync());
            Host = new ShellHost(Controller);
            Window = new Window { Content = Host, Width = width, Height = height };
            Window.Show();
            Host.RefreshPanes();
            Controller.Layout = ViewLayout.Four;
            WaitUntil(() => { Settle(); return Controller.Surface is not null && !Controller.SurfaceUpdating && Side.Camera is not null; });
        }

        internal void Settle()
        {
            for (int i = 0; i < 4; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Window.UpdateLayout();
            }
        }

        internal void Enter()
        {
            if (Controller.Section is not null) Controller.CancelSection();
            Controller.Select(new Selection.Station(0, Controller.Inspection!.Authored.Assignments[0].Eta));
            Wait(Controller.EnterSectionAsync(0, EntryOrigin.Side));
            Settle();
        }

        internal (double X0, double X1) Cross()
        {
            var crossing = CrossSection(Controller);
            Settle();
            return crossing;
        }

        internal void Leave()
        {
            if (Controller.Section is not null) Controller.CancelSection();
            Controller.Select(new Selection.Foil());
            Settle();
            WaitUntil(() => { Settle(); return Controller.Surface is not null && !Controller.SurfaceUpdating && Side.Camera is not null; });
        }

        // A left click with its click count (the trailing clickCount argument; the timestamp is not the count).
        internal void Click(Control target, Point local, int clicks)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var at = target.TranslatePoint(local, Window)!.Value;
            target.RaiseEvent(new PointerPressedEventArgs(target, pointer, Window, at, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, clicks));
            target.RaiseEvent(new PointerReleasedEventArgs(target, pointer, Window, at, 2,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            Settle();
        }

        internal void Key(Control target, Key key)
        {
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = target, Key = key });
            Settle();
        }

        public void Dispose() { Window.Close(); Controller.Dispose(); }
    }
}
