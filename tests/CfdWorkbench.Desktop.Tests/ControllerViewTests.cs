using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// VW1 (M1.2b2 §12.4): the controller's surface channel, layouts, telemetry, and the rendered 3D, Side and Front views.
/// Async ordering is driven by gates (<see cref="GatedSurfaces"/>) and a manual clock (<see cref="ManualTime"/>), never by
/// timing. Rendered checks read pixels of the realized window at projected model points (UI-RENDERED-STATE).
/// </summary>
public static class ControllerViewTests
{
    public static void Run()
    {
        ControllerChecks();
        TelemetryChecks();
        RenderedChecks();
    }

    private static void ControllerChecks()
    {
        DesktopChecks.Check("Controller_CameraOnlyChange_RaisesCameraChangedNotChanged", () =>
        {
            using var controller = new WorkbenchController();
            Open(controller);
            int changed = 0;
            var moved = new List<SingleView>();
            controller.Changed += () => changed++;
            controller.CameraChanged += moved.Add;
            var camera = ViewCamera.Named(NamedCamera.Iso, new Point3(0, -1, -.1), new Point3(.3, 1, .1), new Size(400, 300));
            controller.Camera3d = camera;
            controller.SetCameraFor(SingleView.Side, camera.Pan(10, 0, new Size(400, 300)));
            controller.SetCameraFor(SingleView.Front, camera);
            controller.PlanCamera = new PlanCamera(PixelsPerMeter: 1500);
            Equal(0, changed, "a camera-only change rebuilds no pane (Changed drives ShellHost.RefreshPanes)");
            Equal("ThreeD,Side,Front,Plan", string.Join(",", moved), "each camera write names the view whose camera moved");
            controller.Camera3d = camera;
            controller.PlanCamera = new PlanCamera(PixelsPerMeter: 1500);
            Equal(4, moved.Count, "an unchanged camera raises nothing");
            // UI-LIFETIME: a disposed controller notifies no view, on either event.
            controller.Dispose();
            controller.Camera3d = camera.Pan(5, 0, new Size(400, 300));
            controller.SetCameraFor(SingleView.Front, camera.Pan(5, 0, new Size(400, 300)));
            controller.PlanCamera = new PlanCamera(PixelsPerMeter: 2000);
            Equal(4, moved.Count, "a disposed controller raises no CameraChanged");
            Equal(0, changed, "a disposed controller raises no Changed");
        });
        DesktopChecks.Check("Controller_SurfaceAsync_StaleTicketDropped", () =>
        {
            ShellEvents.Clear();
            var gate = new GatedSurfaces();
            using var controller = new WorkbenchController(surfaceCompute: gate.Compute);
            Open(controller);
            controller.SurfaceWanted = true;
            Equal(1, gate.Calls.Count, "the first request runs");
            controller.RefreshSurface();
            controller.RefreshSurface();
            Equal(1, gate.Calls.Count, "single flight: one runs and one waits");
            if (!gate.Calls[0].Token.IsCancellationRequested) throw new Exception("A newer request did not cancel the running one");
            gate.Release(0, "first");
            Pump(() => gate.Calls.Count == 2, "the newest waiting request starts");
            if (controller.Surface is not null) throw new Exception("A stale mesh was shown");
            gate.Release(1, "newest");
            Await(controller.WhenSurfaceSettledAsync());
            Equal("newest", controller.Surface?.SourceHash, "the newest ticket's mesh");
            Equal("stale-dropped,stale-dropped,ok", Outcomes(), "replaced waiting request, dropped running result, shown newest");
        });

        DesktopChecks.Check("Controller_SurfaceRequest_NeverStalesCommit", () =>
        {
            using var controller = new WorkbenchController();
            Open(controller);
            controller.SurfaceWanted = true;
            Await(controller.WhenSurfaceSettledAsync());
            var point = controller.Planform!.Trailing.Points[4];
            if (!controller.BeginGesture(new PointRef("trailing", point.Id), GestureInput.Keyboard))
                throw new Exception("Keyboard gesture did not begin");
            controller.Nudge(0, 1, NudgeModifier.Shift);
            var commit = controller.EndGestureAsync(GestureEnd.KeyUp);
            if (commit.IsCompleted) throw new Exception("The commit finished before a mesh request could race it");
            controller.RefreshSurface();
            controller.RefreshSurface();
            Await(commit);
            if (commit.Result is not GestureOutcome.Committed)
                throw new Exception("A mesh request made the commit stale: " + commit.Result);
            Await(controller.WhenSurfaceSettledAsync());
            Equal(controller.Inspection!.Authored.Binding.SourceHash, controller.Surface?.SourceHash, "mesh of the committed revision");
        });

        DesktopChecks.Check("Controller_DuringChannelDrag_SurfaceFromDraftGeneration", () =>
        {
            using var controller = new WorkbenchController();
            Open(controller);
            controller.SurfaceWanted = true;
            Await(controller.WhenSurfaceSettledAsync());
            double acceptedTop = controller.Surface!.MaximumZ;
            var point = controller.CurveFor("dihedral")!.Points.Single(item => item.Id == "cv-3");
            if (!controller.BeginGesture(new PointRef("dihedral", "cv-3"), GestureInput.Pointer))
                throw new Exception("Dihedral gesture did not begin");
            controller.UpdateGesture(point.SpanMeters, point.Ordinate + 0.02);
            controller.FlushGestureFrame();
            if (controller.Gesture != GestureState.Dragging || controller.Draft is null)
                throw new Exception("Dihedral drag did not open a draft");
            Await(controller.WhenSurfaceSettledAsync());
            Equal("preview", controller.Surface!.Basis, "basis during the drag");
            Equal(controller.Draft.Generation, controller.Surface.Generation, "draft generation");
            if (!(controller.Surface.MaximumZ > acceptedTop + 0.005))
                throw new Exception($"The mesh does not show the raised dihedral: {controller.Surface.MaximumZ} vs {acceptedTop}");
            var cancelled = controller.EndGestureAsync(GestureEnd.Escape);
            Await(cancelled);
            Await(controller.WhenSurfaceSettledAsync());
            Equal("accepted", controller.Surface!.Basis, "basis after Escape");
            Near(acceptedTop, controller.Surface.MaximumZ, 0, "accepted mesh after Escape");
        });

        DesktopChecks.Check("Controller_UndoDuringSurfaceCompute_ShowsUndoneShape", () =>
        {
            var gate = new GatedSurfaces();
            using var controller = new WorkbenchController(surfaceCompute: gate.Compute);
            Open(controller);
            controller.SurfaceWanted = true;
            gate.Release(0);
            Await(controller.WhenSurfaceSettledAsync());
            string original = controller.Surface!.SourceHash;
            var applied = controller.ApplySpanAsync("1350");
            Await(applied);
            if (applied.Result is not CommitOutcome.Committed) throw new Exception("Span change was refused");
            Pump(() => gate.Calls.Count == 2, "the changed shape's request");
            controller.Undo();
            gate.Release(1);   // the slow pre-Undo mesh finishes after Undo
            Pump(() => gate.Calls.Count == 3, "the post-Undo request runs after the dropped one");
            Equal(original, controller.Surface?.SourceHash, "the pre-Undo mesh never replaces the shown one");
            gate.Release(2);
            Await(controller.WhenSurfaceSettledAsync());
            Equal(original, controller.Surface?.SourceHash, "undone shape");
            Equal(controller.Inspection!.Authored.Binding.SourceHash, controller.Surface?.SourceHash, "accepted after Undo");
        });

        DesktopChecks.Check("Controller_SlowSurface_UpdatingShownAfter250Ms", () =>
        {
            var time = new ManualTime();
            var gate = new GatedSurfaces();
            using var controller = new WorkbenchController(surfaceCompute: gate.Compute, time: time);
            Open(controller);
            controller.SurfaceWanted = true;
            if (!controller.SurfaceUpdating || controller.SurfaceBehind) throw new Exception("A fresh request already shows Updating…");
            int changed = 0;
            controller.Changed += () => changed++;
            time.Advance(TimeSpan.FromMilliseconds(249));
            Drain();
            if (controller.SurfaceBehind || changed != 0) throw new Exception("Updating… before 250 ms");
            time.Advance(TimeSpan.FromMilliseconds(1));
            Pump(() => changed > 0, "the 250 ms timer notifies the views");
            if (!controller.SurfaceBehind) throw new Exception("Updating… not shown at 250 ms");
            gate.Release(0);
            Await(controller.WhenSurfaceSettledAsync());
            if (controller.SurfaceBehind || controller.SurfaceUpdating) throw new Exception("Updating… outlived the mesh");
        });

        // LIFE-A: the 250 ms timer fires on a pool thread and queues Notify on the UI thread; a window closed before the
        // queue drains disposed the controller, and the queued Notify read the closed session (DOC-CLOSED).
        DesktopChecks.Check("Controller_DisposedWithQueuedSurfaceNotify_NotifiesNoView", () =>
        {
            var time = new ManualTime();
            var gate = new GatedSurfaces();
            var controller = new WorkbenchController(surfaceCompute: gate.Compute, time: time);
            Open(controller);
            controller.SurfaceWanted = true;
            int raised = 0;
            controller.Changed += () => { raised++; _ = controller.Planform; };
            controller.SelectionChanged += () => { raised++; _ = controller.Planform; };
            Task.Run(() => time.Advance(TimeSpan.FromMilliseconds(250))).GetAwaiter().GetResult();
            controller.Dispose();
            Drain();
            Equal(0, raised, "views notified by a disposed controller");
        });

        // UI-LIFETIME (DOC-CLOSED sibling): an open whose read completes after Dispose adopts nothing — no event reaches a
        // view, and no session or store is made for a disposed controller. The store may finish the read (a fake) or refuse
        // it as closed (ProjectStore's DOC-CLOSED); either way Dispose superseded the open.
        DesktopChecks.Check("Controller_OpenCompletesAfterDispose_SupersededNoEventsNoLeak", () =>
        {
            CheckLateOpen(closedStoreRefuses: false);
            CheckLateOpen(closedStoreRefuses: true);
        });

        DesktopChecks.Check("Controller_SurfaceComputeFails_KeepsLastMeshNoteErrorEvent", () =>
        {
            ShellEvents.Clear();
            var gate = new GatedSurfaces();
            using var controller = new WorkbenchController(surfaceCompute: gate.Compute);
            Open(controller);
            controller.SurfaceWanted = true;
            gate.Release(0);
            Await(controller.WhenSurfaceSettledAsync());
            var kept = controller.Surface ?? throw new Exception("No first mesh");
            controller.RefreshSurface();
            gate.Fail(1, new ContractError("DSL-PATCH"));
            Await(controller.WhenSurfaceSettledAsync());
            if (!ReferenceEquals(kept, controller.Surface)) throw new Exception("A failed mesh replaced the last good one");
            Equal(WorkbenchController.SurfaceKeptNote, controller.SurfaceNote, "note");
            if (controller.SurfaceUpdating) throw new Exception("A failed request still reads as updating");
            controller.RefreshSurface();
            gate.Fail(2, new InvalidOperationException("projection bug"));
            Await(controller.WhenSurfaceSettledAsync());
            if (!ReferenceEquals(kept, controller.Surface)) throw new Exception("A projection bug replaced the last good mesh");
            var errors = ShellEvents.Read().Where(item => item.Name == "view.surface" && item.Outcome == "error").Select(item => item.Code);
            Equal("DSL-PATCH,InvalidOperationException", string.Join(",", errors), "error codes");
            controller.RefreshSurface();
            gate.Release(3);
            Await(controller.WhenSurfaceSettledAsync());
            if (controller.SurfaceNote is not null) throw new Exception("The note outlived a good mesh");
        });

        DesktopChecks.Check("Controller_ChannelGesture_SameTransitionTableAsRails", () =>
        {
            using var controller = new WorkbenchController();
            Open(controller);
            string? railTrace = null;
            foreach (string curve in Channels.Names)
            {
                var reference = new PointRef(curve, "cv-3");
                var origin = controller.CurveFor(curve)!.Points.Single(item => item.Id == "cv-3");
                var trace = new List<string>
                {
                    "begin-pointer " + controller.BeginGesture(reference, GestureInput.Pointer) + " " + controller.Gesture
                };
                controller.UpdateGesture(origin.SpanMeters, origin.Ordinate + 1e-4);
                controller.FlushGestureFrame();
                trace.Add("below-threshold " + controller.Gesture);
                controller.UpdateGesture(origin.SpanMeters, origin.Ordinate + 0.004);
                controller.FlushGestureFrame();
                trace.Add("drag " + controller.Gesture + " draft=" + (controller.Draft is not null));
                var escape = controller.EndGestureAsync(GestureEnd.Escape);
                Await(escape);
                trace.Add("escape " + escape.Result.GetType().Name + " " + controller.Gesture + " draft=" + (controller.Draft is not null));
                trace.Add("begin-keyboard " + controller.BeginGesture(reference, GestureInput.Keyboard) + " " + controller.Gesture);
                controller.Nudge(0, 1, NudgeModifier.Plain);
                trace.Add("nudge " + controller.Gesture + " draft=" + (controller.Draft is not null));
                var release = controller.EndGestureAsync(GestureEnd.Release);
                trace.Add("release " + release.Result.GetType().Name + " " + controller.Gesture);
                var keyUp = controller.EndGestureAsync(GestureEnd.KeyUp);
                trace.Add("key-up " + controller.Gesture);
                Await(keyUp);
                trace.Add("done " + keyUp.Result.GetType().Name + " " + controller.Gesture);
                var moved = controller.CurveFor(curve)!.Points.Single(item => item.Id == "cv-3");
                Near(origin.Ordinate + Channels.Unit(curve).NudgePlain, moved.Ordinate, Channels.Unit(curve).Quantum / 2,
                    curve + " moved by its own plain nudge");
                controller.Undo();
                Near(origin.Ordinate, controller.CurveFor(curve)!.Points.Single(item => item.Id == "cv-3").Ordinate, 0, curve + " undo");
                string joined = string.Join(" | ", trace);
                if (railTrace is null) railTrace = joined;
                else Equal(railTrace, joined, curve + " transitions");
            }
        });

        // D-7 (§0.1 step 5, §6.2): each press or key repeat in one run adds a step; release is one undo row, Esc none.
        DesktopChecks.Check("Nudge_HeldKeyRun_AccumulatesStepsOneUndoRow", () => CheckNudgeRun("trailing"));
        DesktopChecks.Check("Nudge_ChannelLaneRun_Accumulates", () => CheckNudgeRun("twist"));

        DesktopChecks.Check("Controller_GestureEnd_CurveFamilyAndThreeDVisible", () =>
        {
            ShellEvents.Clear();
            var gate = new GatedSurfaces();
            using var controller = new WorkbenchController(surfaceCompute: gate.Compute);
            Open(controller);
            controller.SurfaceWanted = true;
            foreach (var (curve, layout, family, threeD) in new (string, ViewLayout, string, bool)[]
            {
                ("twist", ViewLayout.Plan3d, "twist", true), ("leading", ViewLayout.One(SingleView.Plan), "rail", false),
                ("thickness", ViewLayout.Four, "thickness", true), ("dihedral", ViewLayout.One(SingleView.ThreeD), "dihedral", true),
                ("trailing", ViewLayout.One(SingleView.Front), "rail", false)
            })
            {
                controller.Layout = layout;
                if (!controller.BeginGesture(new PointRef(curve, "cv-3"), GestureInput.Pointer)) throw new Exception(curve + " did not begin");
                Await(controller.EndGestureAsync(GestureEnd.Escape));
                var end = ShellEvents.Read().Last(item => item.Name == "gesture.end");
                Equal(family, end.CurveFamily, curve + " family");
                Equal(threeD, end.ThreeDVisible, curve + " 3D visible in " + layout);
            }
            controller.Layout = ViewLayout.Plan3d;
            controller.SurfaceWanted = false;
            controller.BeginGesture(new PointRef("twist", "cv-3"), GestureInput.Pointer);
            Await(controller.EndGestureAsync(GestureEnd.Escape));
            Equal(false, ShellEvents.Read().Last(item => item.Name == "gesture.end").ThreeDVisible, "no model views on screen");
        });

        DesktopChecks.Check("Controller_Layout_SessionValueNotPersisted", () =>
        {
            using var controller = new WorkbenchController();
            Open(controller);
            bool dirty = controller.IsDirty;
            controller.Layout = ViewLayout.Four;
            controller.SetDisplay(SingleView.ThreeD, DisplayMode.Wireframe);
            controller.TargetView = SingleView.Side;
            controller.Camera3d = ViewCamera.Named(NamedCamera.Front, new Point3(0, -1, -1), new Point3(1, 1, 1), new Size(400, 300));
            if (controller.IsDirty != dirty) throw new Exception("A view change dirtied the document");
            using var fresh = new WorkbenchController();
            if (fresh.Layout != ViewLayout.Plan3d || fresh.DisplayFor(SingleView.ThreeD) != DisplayMode.Shaded ||
                fresh.Camera3d is not null || fresh.TargetView != SingleView.Plan)
                throw new Exception("A new session inherited view state");
            // A new document keeps the session's layout and display modes and refits its cameras.
            Open(controller);
            if (controller.Layout != ViewLayout.Four || controller.DisplayFor(SingleView.ThreeD) != DisplayMode.Wireframe ||
                controller.Camera3d is not null)
                throw new Exception("Opening a document reset the layout or kept the old camera");
        });
    }

    private static void TelemetryChecks()
    {
        DesktopChecks.Check("ViewEvents_SurfaceCompute_EmittedWithDuration", () =>
        {
            ShellEvents.Clear();
            using var controller = new WorkbenchController();
            Open(controller);
            controller.SurfaceWanted = true;
            Await(controller.WhenSurfaceSettledAsync());
            var surface = ShellEvents.Read().Single(item => item.Name == "view.surface");
            Equal("ok", surface.Outcome, "outcome");
            if (!(surface.DurationMilliseconds > 0)) throw new Exception("No duration: " + surface.DurationMilliseconds);
            Equal(41, surface.Stations, "stations");
            Equal(101, surface.ChordSamples, "chord samples");
            Equal("accepted", surface.Basis, "basis");
            if (surface.TraceId.Length != 32 || surface.Code is not null) throw new Exception("Trace id or code: " + surface);
            Console.WriteLine(FormattableString.Invariant($"MEASURE view_surface_41x101_fast_ring_ms={surface.DurationMilliseconds:F1}"));
        });

        DesktopChecks.Check("ViewEvents_SurfaceOutcome_StaleDroppedAndError", () =>
        {
            ShellEvents.Clear();
            var gate = new GatedSurfaces();
            using var controller = new WorkbenchController(surfaceCompute: gate.Compute);
            Open(controller);
            controller.SurfaceWanted = true;
            controller.RefreshSurface();
            controller.RefreshSurface();
            gate.Release(0);
            Pump(() => gate.Calls.Count == 2, "the newest request starts");
            gate.Fail(1, new ContractError("DSL-PATCH"));
            Await(controller.WhenSurfaceSettledAsync());
            var events = ShellEvents.Read().Where(item => item.Name == "view.surface").ToArray();
            Equal("stale-dropped,stale-dropped,error", string.Join(",", events.Select(item => item.Outcome)), "outcomes");
            Equal(0d, events[0].DurationMilliseconds, "a replaced request never ran");
            Equal("DSL-PATCH", events[2].Code, "error code");
            if (events.Any(item => item.Basis != "accepted")) throw new Exception("Basis missing on a surface event");
        });
    }

    private static void RenderedChecks()
    {
        DesktopChecks.Check("SurfaceRenderer_RenderTargetBitmap_CapturesShadedPixels", () =>
        {
            using var fixture = new AreaFixture();
            fixture.Shoot();
            var renderer = fixture.Area.ThreeDRenderer;
            var surface = fixture.Controller.Surface!;
            var face = fixture.RgbAt(renderer, UpperFace(surface, 20, 40));
            var (grazing, lit) = fixture.Ramp();
            if (!Between(face, grazing, lit))
                throw new Exception($"Upper face pixel {face} is not on the shading ramp {grazing} → {lit}");
            if (face == fixture.Background()) throw new Exception("The shaded face is background");
        });

        DesktopChecks.Check("SurfaceRenderer_ShadedPainterOrder_TopShowsUpperSurface", () =>
        {
            using var fixture = new AreaFixture();
            fixture.SetCamera3d(NamedCamera.Top);
            fixture.Shoot();
            var surface = fixture.Controller.Surface!;
            var (_, lit) = fixture.Ramp();
            // From Top the upper surface faces the headlight: its faces reach the lit end of the ramp.
            foreach (int row in new[] { 8, 20, 32 })
            {
                var pixel = fixture.RgbAt(fixture.Area.ThreeDRenderer, UpperFace(surface, row, 40));
                if (Distance(pixel, lit) > 12) throw new Exception($"Top at row {row} shows {pixel}, not the upper surface {lit}");
            }
        });

        DesktopChecks.Check("SurfaceRenderer_Silhouette_RenderedFoilStrokeThreeToOne", () =>
        {
            using var fixture = new AreaFixture();
            fixture.Shoot();
            var renderer = fixture.Area.ThreeDRenderer;
            var surface = fixture.Controller.Surface!;
            var foil = fixture.Brush("PlanFoilBrush");
            foreach (int row in new[] { 10, 20, 30 })
            {
                var edge = fixture.NearestTo(renderer, surface.Sections[row].Upper[0], foil, 1);
                var face = fixture.RgbAt(renderer, UpperFace(surface, row, 30));
                if (Distance(edge, foil) > 30) throw new Exception($"Leading edge at row {row} is {edge}, not foil {foil}");
                if (!(Contrast(edge, face) >= 3)) throw new Exception($"Leading edge {edge} on face {face}: {Contrast(edge, face):F2}:1");
            }
        });

        DesktopChecks.Check("SurfaceRenderer_ShadingRamp_NeverBrighterThanFoilShadeLit", () =>
        {
            using var fixture = new AreaFixture();
            var (_, lit) = fixture.Ramp();
            // Cameras that see the upper surface with area (the Front and Side bands are a few pixels of outline).
            foreach (var camera in new[] { "Iso", "Top", "Free" })
            {
                fixture.SetCamera3d(camera == "Top" ? NamedCamera.Top : NamedCamera.Iso);
                if (camera == "Free") fixture.Controller.Camera3d = fixture.Controller.Camera3d!.Value.Orbit(-70, 25);
                fixture.Shoot();
                var surface = fixture.Controller.Surface!;
                int brightest = 0;
                for (int row = 2; row < 39; row += 3)
                    for (int sample = 20; sample < 90; sample += 10)
                    {
                        var pixel = fixture.RgbAt(fixture.Area.ThreeDRenderer, UpperFace(surface, row, sample));
                        if (pixel == fixture.Background()) continue;
                        if (pixel.R > lit.R + 1 || pixel.G > lit.G + 1 || pixel.B > lit.B + 1)
                            throw new Exception($"{camera}: face pixel {pixel} is brighter than foil-shade-lit {lit}");
                        brightest = Math.Max(brightest, pixel.G);
                    }
                if (camera == "Top" && brightest < lit.G - 2) throw new Exception("Top never reaches the lit end of the ramp");
            }
        });

        DesktopChecks.Check("SurfaceRenderer_PortHalf_LitSameAsStarboard", () =>
        {
            using var fixture = new AreaFixture();
            fixture.SetCamera3d(NamedCamera.Top);
            fixture.Shoot();
            var surface = fixture.Controller.Surface!;
            var renderer = fixture.Area.ThreeDRenderer;
            foreach (int row in new[] { 6, 18, 30 })
                foreach (int sample in new[] { 25, 50, 75 })
                {
                    var point = UpperFace(surface, row, sample);
                    var starboard = fixture.RgbAt(renderer, point);
                    var port = fixture.RgbAt(renderer, point.Port());
                    if (Distance(starboard, port) > 3 || port == fixture.Background())
                        throw new Exception($"Row {row} sample {sample}: port {port} vs starboard {starboard}");
                }
        });

        DesktopChecks.Check("SurfaceRenderer_Wireframe_InteriorViewportColourTenThinRows", () =>
        {
            using var fixture = new AreaFixture();
            fixture.Controller.SetDisplay(SingleView.ThreeD, DisplayMode.Wireframe);
            fixture.SetCamera3d(NamedCamera.Top);
            fixture.Shoot();
            var surface = fixture.Controller.Surface!;
            var renderer = fixture.Area.ThreeDRenderer;
            var background = fixture.Background();
            // Between two mesh rows, mid-chord, the wireframe has no fill.
            Equal(background, fixture.RgbAt(renderer, UpperFace(surface, 22, 50)), "interior pixel");
            // Scan the starboard half at mid-chord from root to tip: one thin viewport-mute row per η = i/10 that is not
            // an authored station (Example: root and tip are authored, so nine), plus the authored tip in foil-edge.
            var mute = fixture.Brush("PlanMuteBrush");
            var from = fixture.WindowPoint(renderer, surface.Sections[0].Upper[50]);
            var to = fixture.WindowPoint(renderer, surface.Sections[^1].Upper[50]);
            int rows = 0;
            bool inRow = false;
            for (int x = (int)Math.Ceiling(from.X) + 2; x <= (int)Math.Floor(to.X) - 3; x++)
            {
                bool muted = Distance(fixture.Rgb(x, (int)Math.Round(from.Y)), mute) < 60;
                if (muted && !inRow) rows++;
                inRow = muted;
            }
            Equal(9, rows, "thin intermediate rows between the authored root and tip");
        });

        DesktopChecks.Check("SurfaceRenderer_Brushes_AllFromThemeResources", () =>
        {
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, NativeReviewThemes.HighContrast })
            {
                using var fixture = new AreaFixture(theme: theme);
                fixture.Shoot();
                var renderer = fixture.Area.ThreeDRenderer;
                var surface = fixture.Controller.Surface!;
                foreach (var (property, key) in new (AvaloniaProperty<IBrush?>, string)[]
                {
                    (SurfaceRenderer.BackgroundBrushProperty, "ViewportBrush"), (SurfaceRenderer.ShadeGrazingBrushProperty, "PlanSoftBrush"),
                    (SurfaceRenderer.ShadeLitBrushProperty, "FoilShadeLitBrush"), (SurfaceRenderer.FoilBrushProperty, "PlanFoilBrush"),
                    (SurfaceRenderer.FoilEdgeBrushProperty, "FoilEdgeBrush"), (SurfaceRenderer.StationBrushProperty, "PlanSelectionBrush"),
                    (SurfaceRenderer.MuteBrushProperty, "PlanMuteBrush")
                })
                    if (renderer.GetValue(property) is not ISolidColorBrush brush || brush.Color != fixture.ResourceColor(key))
                        throw new Exception($"{theme}: {property.Name} is not the {key} resource");
                Equal(fixture.Brush("ViewportBrush"), fixture.RgbAt(renderer, new Point3(0.06, 0, 0.5)), theme + " background pixel");
                var edge = fixture.NearestTo(renderer, surface.Sections[20].Upper[0], fixture.Brush("PlanFoilBrush"), 1);
                if (Distance(edge, fixture.Brush("PlanFoilBrush")) > 30) throw new Exception($"{theme}: outline pixel {edge}");
                var (grazing, lit) = fixture.Ramp();
                if (!Between(fixture.RgbAt(renderer, UpperFace(surface, 20, 40)), grazing, lit))
                    throw new Exception(theme + ": face pixel is off the token ramp");
            }
        });

        DesktopChecks.Check("Workspace_NewFoil_WindowPixelsShow3dSurface", () =>
        {
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                Await(controller.NewFoilAsync());
                host.RefreshPanes();
                Pump(() => controller.Surface is not null && !controller.SurfaceUpdating, "the new foil's first mesh");
                Settle(window);
                var renderer = host.ModelView.ThreeDRenderer;
                if (!renderer.IsEffectivelyVisible || !(renderer.Bounds.Width >= 200) || !(renderer.Bounds.Height >= 200))
                    throw new Exception("The 3D view is not realized in the window: " + renderer.Bounds);
                using var shot = Shot.Of(window);
                var foil = ResourceRgb(window, "PlanFoilBrush");
                var background = ResourceRgb(window, "ViewportBrush");
                var surface = controller.Surface!;
                foreach (int row in new[] { 0, surface.Sections.Count / 2, surface.Sections.Count - 1 })
                {
                    var at = renderer.TranslatePoint(renderer.Camera!.Value.Project(surface.Sections[row].Upper[0], renderer.Bounds.Size), window)
                        ?? throw new Exception("No window coordinate");
                    var nearest = shot.Nearest(at, foil, 1);
                    if (Distance(nearest, foil) > 30 || !(Contrast(nearest, background) >= 3))
                        throw new Exception($"Row {row} leading edge at {at} shows {nearest}, not the foil outline");
                }
            }
            finally { window.Close(); }
        });

        DesktopChecks.Check("ModelArea_Plan3d_PlanTwoThirds3dOneThird", () =>
        {
            using var fixture = new AreaFixture(width: 1200, height: 700);
            var area = fixture.Area;
            if (!area.PlanSlot.IsEffectivelyVisible || !area.ThreeDSlot.IsEffectivelyVisible ||
                area.SideSlot.IsEffectivelyVisible || area.FrontSlot.IsEffectivelyVisible)
                throw new Exception("Plan + 3D shows the wrong views");
            // Frames split the width left after the 4 px gutter 2 : 1; each slot is its frame less 1 px a side.
            Near(2, (area.PlanSlot.Bounds.Width + 2) / (area.ThreeDSlot.Bounds.Width + 2), 0.01, "Plan : 3D frame width");
            Near(area.PlanSlot.Bounds.Height, area.ThreeDSlot.Bounds.Height, 0, "same height");
            if (!(FrameOf(area.ThreeDSlot).Bounds.X > FrameOf(area.PlanSlot).Bounds.X)) throw new Exception("3D is not right of the Plan");
        });

        DesktopChecks.Check("ModelArea_FourViews_PlanThreeDSideFront", () =>
        {
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            fixture.Controller.Layout = ViewLayout.Four;
            fixture.Shoot();
            var area = fixture.Area;
            var slots = new[] { area.PlanSlot, area.ThreeDSlot, area.SideSlot, area.FrontSlot };
            if (slots.Any(slot => !slot.IsEffectivelyVisible)) throw new Exception("Four views hides a view");
            var (plan, threeD, side, front) = (FrameOf(area.PlanSlot).Bounds, FrameOf(area.ThreeDSlot).Bounds, FrameOf(area.SideSlot).Bounds, FrameOf(area.FrontSlot).Bounds);
            if (!(plan.X < threeD.X && plan.Y == threeD.Y && side.X == plan.X && side.Y > plan.Y && front.X == threeD.X && front.Y == side.Y))
                throw new Exception($"Quad order: plan {plan}, 3D {threeD}, side {side}, front {front}");
            foreach (var (renderer, title) in new[] { (area.SideRenderer, "Side"), (area.FrontRenderer, "Front") })
            {
                var edge = fixture.NearestTo(renderer, fixture.Controller.Surface!.Sections[^1].Upper[0], fixture.Brush("PlanFoilBrush"), 3);
                if (!(Contrast(edge, fixture.Background()) >= 3)) throw new Exception(title + " draws no foil outline");
            }
            Equal("Side · from starboard", area.SideLabel.Content?.ToString(), "Side label");
            Equal("Front · looking aft", area.FrontLabel.Content?.ToString(), "Front label");
        });

        DesktopChecks.Check("ModelArea_ViewLabelDoubleClickOrReturn_OneViewAndBack", () =>
        {
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            var area = fixture.Area;
            area.ThreeDLabel.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            fixture.Settle();
            // Ruling 182 (instrumentation over inference): the P3 clause's inputs, printed on pass as well as fail.
            Console.WriteLine(FormattableString.Invariant($"P3 layout={fixture.Controller.Layout} PlanVisible={area.PlanSlot.IsEffectivelyVisible} ThreeDVisible={area.ThreeDSlot.IsEffectivelyVisible} ThreeDWidth={area.ThreeDSlot.Bounds.Width:R} PlanContentWidth={area.PlanContent.Bounds.Width:R} RoundedFrame={DevicePixel.Rounded(area.ThreeDSlot, 1):R} WindowBounds={fixture.Window.Bounds} ClientSize={fixture.Window.ClientSize} RenderScaling={fixture.Window.RenderScaling:R}"));
            if (fixture.Controller.Layout != ViewLayout.One(SingleView.ThreeD) || area.PlanSlot.IsEffectivelyVisible ||
                !area.ThreeDSlot.IsEffectivelyVisible || !(area.ThreeDSlot.Bounds.Width >= area.PlanContent.Bounds.Width - 2 * DevicePixel.Rounded(area.ThreeDSlot, 1 /* ModelArea.FrameThickness (private) */)))
                throw new Exception("Double-click on the 3D label did not show 3D alone");
            area.ThreeDLabel.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            fixture.Settle();
            if (fixture.Controller.Layout != ViewLayout.Plan3d || !area.PlanSlot.IsEffectivelyVisible)
                throw new Exception("A second double-click did not return to Plan + 3D");
            fixture.Controller.Layout = ViewLayout.Four;
            fixture.Settle();
            area.SideLabel.Focus();
            area.SideLabel.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Return, Source = area.SideLabel });   // settle-only: a view-layout control (plate label, picker, Try again) changes layout on the UI thread
            fixture.Settle();
            if (fixture.Controller.Layout != ViewLayout.One(SingleView.Side) || !area.SideSlot.IsEffectivelyVisible || area.PlanSlot.IsEffectivelyVisible)
                throw new Exception("Return on the Side label did not show Side alone");
            // Changed by DR-VIEW-10/11: in One view Return opens the plate's picker, and the way back is its first item,
            // "↩ Back to <layout>" (ModelArea_OneView_PickerBack_RestoresPreviousLayout), for pointer and keyboard alike.
            area.SideLabel.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Return, Source = area.SideLabel });   // settle-only: a view-layout control (plate label, picker, Try again) changes layout on the UI thread
            fixture.Settle();
            var back = (area.SideLabel.Flyout as MenuFlyout) is { IsOpen: true } picker ? picker.Items.OfType<MenuItem>().First()
                : throw new Exception("Return on the Side label in One view did not open its picker");
            Equal("↩ Back to Four views", back.Header as string, "the picker's way back");
            back.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));   // settle-only: the Back item restores the layout synchronously; it starts no commit
            fixture.Settle();
            if (fixture.Controller.Layout != ViewLayout.Four) throw new Exception("Back to Four views did not return to Four views");
            area.FrontLabel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: a view-layout control (plate label, picker, Try again) changes layout on the UI thread
            Equal(SingleView.Front, fixture.Controller.TargetView, "a click makes the view the command target");
        });

        DesktopChecks.Check("DevicePixel_RoundedAndDeviceSampler_MatchTheLoggedWindowsRun", () =>
        {
            // DPI-A, Ruling 178: pure arithmetic on the numbers logged at 150 % (docs/proof/wri-probe/instrumented.stdout.txt:4, :13-14).
            Near(1.3333333333333333, DevicePixel.Rounded(1, 1.5), 1e-12, "1 DIP at 1.5");
            Near(2.6666666666666665, DevicePixel.Rounded(3, 1.5), 1e-12, "3 DIP at 1.5");
            Near(1, DevicePixel.Rounded(1, 1), 0, "1 DIP at 1");
            Near(2, DevicePixel.Rounded(1, 2) * 2, 0, "2 border edges at 2");
            Near(1130.6666666666667, 1133.3333333333333 - 2 * DevicePixel.Rounded(1, 1.5), 1e-9, "the expected ThreeDSlot width at 1.5 is the logged actual");
            var station = (R: (byte)0x66, G: (byte)0xdd, B: (byte)0xc8);
            // The View3d chip top border, 5 x 5 around device pixel (1404, 646) at 1.5: row 646 is exactly StationColor.
            var device = new (byte R, byte G, byte B)[][]
            {
                [(23, 39, 44)], [(23, 39, 44)], [(102, 221, 200)], [(69, 140, 132)], [(36, 58, 64)],
            };
            var found = DevicePixel.NearestAtDevice((x, y) => device[y - 644][0], new Point(936, 430.6666666666667), 1.5, station, 2);
            Equal(station, found, "the device-resolution sampler finds StationColor");
            // The scale-1 shot of the same border: the 1 DIP line is a blend over a 2/3-DIP seam, 123 from StationColor.
            var seam = new (byte R, byte G, byte B)[][] { [(23, 39, 44)], [(52, 105, 100)], [(80, 166, 154)], [(36, 58, 64)], [(36, 58, 64)] };
            var blend = DevicePixel.NearestAtDevice((x, y) => seam[y - 429][0], new Point(936, 430.6666666666667), 1, station, 0);
            Equal(123, Distance(blend, station), "the scale-1 sampler's blend is far from StationColor");
        });

        DesktopChecks.Check("ModelArea_FourViewsMinimumWindow_EachAtLeast320x240OrOneView", () =>
        {
            // The app's minimum window (WindowMinWidth × WindowMinHeight, 1024 × 700) with the side panes open.
            using var fixture = new AreaFixture(width: 1024, height: 700);
            fixture.Controller.Layout = ViewLayout.Four;
            fixture.Settle();
            var area = fixture.Area;
            var grid = area.ViewArrangementGrid;
            AssertFourOrOne(area, grid.Bounds.Width >= 648 && grid.Bounds.Height >= 488, "minimum window " + grid.Bounds.Size);
            // The boundary itself: each view is at least 320 × 240 inside its 1 px frame, past the 4 px gutter, so the arrangement
            // is exactly 2 × (320 + 2) + 4 = 648 wide and 2 × (240 + 2) + 4 = 488 high; one pixel less in either axis shows one view.
            foreach (var (width, height, four) in new[] { (648d, 488d, true), (647d, 488d, false), (648d, 487d, false) })
            {
                area.PlanContent.Width = width;
                area.PlanContent.Height = height;
                fixture.Settle();
                // DPI-A: 647 DIP is 970.5 device px at 150 %, laid out as 971 (647.333); 487 is 730.5, laid out as 730 (486.667). The two
                // axes round in different directions, so Rounded() cannot state one expectation; one device pixel is the bound (0 at 1 and 2).
                Near(width, grid.Bounds.Width, DevicePixel.Tolerance(area, 0), "arrangement width");
                Near(height, grid.Bounds.Height, DevicePixel.Tolerance(area, 0), "arrangement height");
                AssertFourOrOne(area, four, $"{width} × {height}");
            }
            if (fixture.Controller.Layout != ViewLayout.Four) throw new Exception("The fallback changed the chosen layout");

            static void AssertFourOrOne(ModelArea area, bool four, string label)
            {
                var visible = new Control[] { area.PlanSlot, area.ThreeDSlot, area.SideSlot, area.FrontSlot }.Where(slot => slot.IsEffectivelyVisible).ToArray();
                // DPI-A: the 1 px frame renders as a whole device pixel (1.333 DIP at 150 %), so the inside may fall one device pixel short.
                double pixel = DevicePixel.Tolerance(area, 0);
                if (four && (visible.Length != 4 || visible.Any(slot => !(slot.Bounds.Width >= 320 - pixel - 1e-6) || !(slot.Bounds.Height >= 240 - pixel - 1e-6))))
                    throw new Exception($"{label}: Four views with a view under 320 × 240: {string.Join(", ", visible.Select(slot => slot.Bounds.Size))}");
                if (!four && visible.Length != 1) throw new Exception($"{label}: {visible.Length} views below the Four-view minimum");
            }
        });

        PlateAndNavbarChecks();

        DesktopChecks.Check("ModelArea_LayoutRoundTripAndTabReentry_AllViewsRenderPixels", () =>
        {
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1600, Height = 1000 };
            try
            {
                window.Show();
                Settle(window);
                Await(controller.OpenExampleAsync());
                host.RefreshPanes();
                controller.Layout = ViewLayout.Four;
                Pump(() => controller.Surface is not null && !controller.SurfaceUpdating, "first mesh");
                Settle(window);
                AssertViewsDrawn(window, host.ModelView, controller, "Four views");
                foreach (var layout in new[] { ViewLayout.One(SingleView.Plan), ViewLayout.Plan3d, ViewLayout.One(SingleView.Front), ViewLayout.Four })
                {
                    controller.Layout = layout;
                    Settle(window);
                }
                AssertViewsDrawn(window, host.ModelView, controller, "after the layout round trip");
                // Leave the Plan tab, change the foil while away, come back: the views draw the new shape.
                host.LayoutFactory.MainDocumentDock.ActiveDockable = host.LayoutFactory.FoilSourceDocument;
                Settle(window);
                var applied = controller.ApplySpanAsync("1350");
                Await(applied);
                if (applied.Result is not CommitOutcome.Committed) throw new Exception("Span change was refused");
                Settle(window);
                host.LayoutFactory.MainDocumentDock.ActiveDockable = host.LayoutFactory.ModelDocument;
                Settle(window);
                Pump(() => controller.Surface?.SourceHash == controller.Inspection!.Authored.Binding.SourceHash && !controller.SurfaceUpdating,
                    "the changed shape's mesh after tab re-entry", seconds: 5);
                Settle(window);
                AssertViewsDrawn(window, host.ModelView, controller, "after tab re-entry");
            }
            finally { window.Close(); }
        });

        DesktopChecks.Check("ModelArea_NotCertifiedFoil_ViewsDimmedWithCaption", () =>
        {
            using var fixture = new AreaFixture();
            fixture.Shoot();
            var renderer = fixture.Area.ThreeDRenderer;
            var surface = fixture.Controller.Surface!;
            var foil = fixture.Brush("PlanFoilBrush");
            var before = fixture.NearestTo(renderer, surface.Sections[20].Upper[0], foil, 1);
            var uncertified = CfdWorkbench.Core.Geometry.Assess(FoilSource.Parse(System.Text.Encoding.UTF8.GetBytes(fixture.Controller.AcceptedSource.Replace("points [(0, 0)", "points [(0, 1)", StringComparison.Ordinal))));
            if (uncertified.Status == GeometryStatus.Certified) throw new Exception("Fixture did not force an uncertified assessment");
            typeof(WorkbenchController).GetProperty("Inspection")!.SetValue(fixture.Controller,
                new AcceptedInspection(fixture.Controller.Inspection!.Authored, uncertified));
            fixture.Controller.Select(new Selection.Foil());
            fixture.Controller.Layout = ViewLayout.Four;
            fixture.Window.Width = 1400;
            fixture.Window.Height = 1000;
            fixture.Shoot();
            foreach (var label in new[] { fixture.Area.ThreeDLabel, fixture.Area.SideLabel, fixture.Area.FrontLabel, fixture.Area.PlanLabel })
                if (label.Content?.ToString()?.EndsWith(" · not checked", StringComparison.Ordinal) != true)
                    throw new Exception("Caption without \"· not checked\": " + label.Content);
            var after = fixture.NearestTo(renderer, surface.Sections[20].Upper[0], foil, 1);
            if (!(Contrast(after, fixture.Background()) < Contrast(before, fixture.Background()) - 1) || after == fixture.Background())
                throw new Exception($"Outline not dimmed: before {before}, after {after}");
        });

        DesktopChecks.Check("ModelArea_FirstMesh_DrawingStateThenSurface", () =>
        {
            var gate = new GatedSurfaces();
            using var fixture = new AreaFixture(gate: gate);
            var area = fixture.Area;
            if (!area.ThreeDDrawing.IsEffectivelyVisible || area.ThreeDDrawing.Text != "Drawing…")
                throw new Exception("No Drawing… state before the first mesh");
            var renderer = area.ThreeDRenderer;
            fixture.Shoot();
            var centre = renderer.TranslatePoint(new Point(renderer.Bounds.Width / 2, renderer.Bounds.Height * 0.8), fixture.Window)!.Value;
            Equal(fixture.Background(), fixture.Rgb((int)centre.X, (int)centre.Y), "no surface before the first mesh");
            gate.Release(0);
            Await(fixture.Controller.WhenSurfaceSettledAsync());
            fixture.Shoot();
            if (area.ThreeDDrawing.IsEffectivelyVisible) throw new Exception("Drawing… outlived the first mesh");
            var edge = fixture.NearestTo(renderer, fixture.Controller.Surface!.Sections[20].Upper[0], fixture.Brush("PlanFoilBrush"), 1);
            if (!(Contrast(edge, fixture.Background()) >= 3)) throw new Exception("The first mesh did not draw");
        });

        DesktopChecks.Check("View_RenderThrows_CopyTryAgainAndEvent", () =>
        {
            using var fixture = new AreaFixture();
            ShellEvents.Clear();
            var area = fixture.Area;
            area.ThreeDRenderer.RenderGuard = () => throw new InvalidOperationException("render probe");
            area.ThreeDRenderer.InvalidateVisual();
            fixture.Shoot();
            fixture.Settle();
            if (!area.ThreeDRenderErrorBand.IsEffectivelyVisible || area.ThreeDRenderErrorText.Text != "3D view couldn't be drawn. Your foil hasn't changed." ||
                area.ThreeDRenderTryAgainButton.Content?.ToString() != "Try again")
                throw new Exception("Render failure shows no copy or Try again");
            if (!ShellEvents.Read().Any(item => item.Name == "shell.pane.render" && item.Outcome == "error" && item.Pane == "3d" &&
                    item.ExceptionType == nameof(InvalidOperationException)))
                throw new Exception("No shell.pane.render event for the 3D view");
            area.ThreeDRenderer.RenderGuard = null;
            area.ThreeDRenderTryAgainButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: a view-layout control (plate label, picker, Try again) changes layout on the UI thread
            fixture.Shoot();
            if (area.ThreeDRenderErrorBand.IsEffectivelyVisible) throw new Exception("Try again did not restore the 3D view");
        });
    }

    /// <summary>DR-VIEW-7 label plates and the model-area navbar, as the approved mockup draws them (docs/mockups/m12b2-views.html).</summary>
    private static void PlateAndNavbarChecks()
    {
        DesktopChecks.Check("ModelArea_ViewLabels_AreTopLeftPlates_NotStrips", () =>
        {
            // .vlabel: a viewport-soft plate 6 px in from the view's top-left, at least 24 × 24, over a view that fills its
            // whole slot (the drawing gains the old strip's height); the target view's plate has a 2 px station underline.
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            fixture.Controller.Layout = ViewLayout.Four;
            fixture.Shoot();
            var area = fixture.Area;
            var plate = fixture.Brush("PlanSoftBrush");
            var station = fixture.Brush("PlanSelectionBrush");
            foreach (var (slot, label, view, drawing) in new (Grid, Button, SingleView, Control)[]
            {
                (area.PlanSlot, area.PlanLabel, SingleView.Plan, area.PlanCanvas), (area.ThreeDSlot, area.ThreeDLabel, SingleView.ThreeD, area.ThreeDRenderer),
                (area.SideSlot, area.SideLabel, SingleView.Side, area.SideElevation), (area.FrontSlot, area.FrontLabel, SingleView.Front, area.FrontElevation)
            })
            {
                var inSlot = label.TranslatePoint(new Point(0, 0), slot) ?? throw new Exception("No slot point");
                Near(6, inSlot.X, 0, $"{view} plate left inset");
                Near(6, inSlot.Y, 0, $"{view} plate top inset");
                if (!(label.Bounds.Width >= 24) || !(label.Bounds.Height >= 24)) throw new Exception($"{view} label is under 24 × 24: {label.Bounds.Size}");
                if (!(label.Bounds.Width <= slot.Bounds.Width / 2))
                    throw new Exception($"{view} label is a strip: {label.Bounds.Width} of the view's {slot.Bounds.Width}");
                var drawn = drawing.TranslatePoint(new Point(0, 0), slot) ?? throw new Exception("No slot point");
                Near(0, drawn.Y, 0, $"{view} drawing starts at the slot's top");
                // The Plan's Tracing strip (CAD-08) is the slot's last row, so the Plan drawing fills the slot above it.
                double strip = view == SingleView.Plan && area.TracingStrip.Parent is Control stripRow ? stripRow.Bounds.Height + stripRow.Margin.Bottom : 0;
                Near(slot.Bounds.Height - strip, drawing.Bounds.Height, 0, $"{view} drawing fills the slot's height");
                var origin = label.TranslatePoint(new Point(0, 0), fixture.Window) ?? throw new Exception("No window point");
                var onPlate = fixture.Rgb((int)origin.X + 2, (int)(origin.Y + label.Bounds.Height / 2));
                if (Distance(onPlate, plate) > 6) throw new Exception($"{view}: no viewport-soft plate under its label ({onPlate})");
                var beside = fixture.Rgb((int)(origin.X + label.Bounds.Width) + 8, (int)origin.Y + 3);
                if (Distance(beside, plate) <= 6) throw new Exception($"{view}: the label row continues past its plate ({beside}) — a strip");
                var underline = fixture.Rgb((int)(origin.X + label.Bounds.Width / 2), (int)(origin.Y + label.Bounds.Height) - 1);
                bool target = fixture.Controller.TargetView == view;
                if (target != Distance(underline, station) <= 6)
                    throw new Exception($"{view}: target {target} but the plate's bottom edge is {underline}");
            }
            Console.WriteLine($"  view-plates: 4 plates at (6, 6), the views fill their slots; Plan {area.PlanLabel.Bounds.Size}, Side {area.SideLabel.Bounds.Size}");
        });

        DesktopChecks.Check("ModelArea_OneView_PickerBack_RestoresPreviousLayout", () =>
        {
            // DR-VIEW-11: the picker's first item, set apart from the views by a separator, is "↩ Back to <layout>" and
            // restores the layout chosen before One view. It is the pointer way back and the keyboard way back (Return on
            // the plate opens the picker; ↑/↓ move; Return picks).
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            var (area, controller) = (fixture.Area, fixture.Controller);
            foreach (var (before, name) in new[] { (ViewLayout.Plan3d, "Plan + 3D"), (ViewLayout.Four, "Four views") })
                foreach (bool keyboard in new[] { false, true })
                {
                    string how = $"{name}, {(keyboard ? "keyboard" : "pointer")}";
                    controller.Layout = before;
                    fixture.Settle();
                    controller.ToggleOneView(SingleView.Side);   // the plate's double-click
                    fixture.Settle();
                    var label = area.SideLabel;
                    if (keyboard)
                    {
                        if (!label.Focus(NavigationMethod.Tab)) throw new Exception($"{how}: the plate takes no focus");
                        label.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Return, Source = label });   // settle-only: a view-layout control (plate label, picker, Try again) changes layout on the UI thread
                    }
                    else if (Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(label) is Avalonia.Automation.Provider.IInvokeProvider invoke)
                        invoke.Invoke();   // the Button's own click (see ModelArea_OneView_PlatePicker_SwitchesView)
                    fixture.Settle();
                    var menu = (label.Flyout as MenuFlyout) is { IsOpen: true } open ? open : throw new Exception($"{how}: the picker did not open");
                    var items = menu.Items.ToArray();
                    if (items.Length != 6 || items[0] is not MenuItem back || items[1] is not Separator)
                        throw new Exception($"{how}: the picker is not Back, a separator and the four views: {string.Join(", ", items.Select(item => (item as MenuItem)?.Header ?? item?.GetType().Name))}");
                    Equal("↩ Back to " + name, back.Header as string, $"{how}: Back names the layout before One view");
                    if (!items.Skip(2).OfType<MenuItem>().Select(item => item.Header as string).SequenceEqual(new[] { "Plan", "3D", "Side", "Front" }))
                        throw new Exception($"{how}: the views after the separator are not Plan, 3D, Side, Front");
                    if (keyboard)
                    {
                        // ↓ from the open picker, then ↑ back to the top: the item the keys land on is the one Return picks.
                        var root = TopLevel.GetTopLevel(back) ?? throw new Exception($"{how}: the picker has no window");
                        Press(root, Key.Down);
                        Press(root, Key.Up);
                        if (!ReferenceEquals(root.FocusManager?.GetFocusedElement(), back))
                            throw new Exception($"{how}: ↓ ↑ land on {(root.FocusManager?.GetFocusedElement() as MenuItem)?.Header ?? root.FocusManager?.GetFocusedElement()}, not Back");
                        Press(root, Key.Return);   // settle-only: a view-layout control (plate label, picker, Try again) changes layout on the UI thread
                    }
                    else back.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));   // settle-only: the Back item restores the layout synchronously; it starts no commit
                    fixture.Settle();
                    Equal(before, controller.Layout, $"{how}: Back restores the layout");
                    if (menu.IsOpen) throw new Exception($"{how}: the picker stays open after Back");
                    if (!area.PlanSlot.IsEffectivelyVisible || !area.ThreeDSlot.IsEffectivelyVisible) throw new Exception($"{how}: the layout's views are not shown");
                }

            void Press(TopLevel root, Key key)
            {
                var target = root.FocusManager?.GetFocusedElement() as Interactive ?? root;
                target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = target });
                fixture.Settle();
            }
        });

        DesktopChecks.Check("ModelArea_ThreeDCaption_ClearOfNavbar", () =>
        {
            // The 3D caption (right of the axis triad) and the navbar (bottom centre, over the views) never overlap: the
            // caption stops short of the navbar or rises above it (One view cut the caption at the navbar, 2026-10-03).
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            var (area, controller) = (fixture.Area, fixture.Controller);
            var caption = area.ThreeDCaptionStack;
            foreach (var layout in new[] { ViewLayout.One(SingleView.ThreeD), ViewLayout.Plan3d, ViewLayout.Four })
                foreach (var width in new[] { double.NaN, 760d })
                {
                    controller.Layout = layout;
                    area.PlanContent.Width = width;
                    fixture.Settle();
                    fixture.Settle();
                    var at = caption.TranslatePoint(default, fixture.Window) ?? throw new Exception("No caption point");
                    var bar = area.Navbar.TranslatePoint(default, fixture.Window) ?? throw new Exception("No navbar point");
                    var captionBox = new Rect(at, caption.Bounds.Size);
                    var navbarBox = new Rect(bar, area.Navbar.Bounds.Size);
                    string where = $"{layout.Arrangement} at {(double.IsNaN(width) ? "full" : width.ToString(System.Globalization.CultureInfo.InvariantCulture))} width";
                    if (captionBox.Intersects(navbarBox)) throw new Exception($"{where}: the caption {captionBox} runs under the navbar {navbarBox}");
                    var inSlot = caption.TranslatePoint(default, area.ThreeDSlot) ?? throw new Exception("No slot point");
                    Near(View3d.CaptionMargin.Left, inSlot.X, 0.5, $"{where}: the caption starts right of the triad");
                    if (!(inSlot.X + caption.Bounds.Width <= area.ThreeDSlot.Bounds.Width + 0.5) || !(inSlot.Y >= 0))
                        throw new Exception($"{where}: the caption leaves its view");
                }
            area.PlanContent.Width = double.NaN;
        });

        DesktopChecks.Check("ModelArea_OneView_PlatePicker_SwitchesView", () =>
        {
            // DR-VIEW-10 (NS-7): in One view the label plate is a ▾ picker of Plan / 3D / Side / Front, opened by a click or by
            // Return, Space or ↓; elsewhere the plate keeps DR-VIEW-7's behaviour and shows no ▾.
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            var (area, controller) = (fixture.Area, fixture.Controller);
            var labels = new (Button Label, SingleView View, string Title)[]
            {
                (area.PlanLabel, SingleView.Plan, "Plan"), (area.ThreeDLabel, SingleView.ThreeD, "3D"),
                (area.SideLabel, SingleView.Side, "Side"), (area.FrontLabel, SingleView.Front, "Front")
            };
            foreach (var layout in new[] { ViewLayout.Plan3d, ViewLayout.Four })
            {
                controller.Layout = layout;
                fixture.Settle();
                foreach (var (label, view, _) in labels)
                    if (label.Flyout is not null || label.Content?.ToString()?.Contains('▾', StringComparison.Ordinal) == true)
                        throw new Exception($"{layout.Arrangement}: the {view} plate is a picker ({label.Content})");
            }

            // Pointer: a click on the plate opens the picker; choosing 3D shows 3D alone.
            controller.Layout = ViewLayout.One(SingleView.Plan);
            fixture.Settle();
            AssertPicker(SingleView.Plan);
            Click(area.PlanLabel);
            Choose(Opened(area.PlanLabel, "a click"), "3D");
            AssertOne(SingleView.ThreeD, "pointer");

            // Keyboard: Return, Space and ↓ on the focused plate each open it.
            foreach (var (key, next) in new[] { (Key.Return, SingleView.Side), (Key.Space, SingleView.Front), (Key.Down, SingleView.Plan) })   // settle-only: a key table; the press is in the loop body, and it changes view state on the UI thread
            {
                var shown = controller.Layout.Single;
                var label = AssertPicker(shown);
                if (!label.Focus(NavigationMethod.Tab)) throw new Exception($"The {shown} plate takes no keyboard focus");
                label.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = label });
                label.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, Source = label });
                fixture.Settle();
                Choose(Opened(label, key.ToString()), labels.Single(item => item.View == next).Title);
                AssertOne(next, key.ToString());
            }

            // One layout implementation: picking writes the controller's layout, so double-click still returns to the
            // arrangement chosen before One view.
            area.PlanLabel.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
            fixture.Settle();
            Equal(ViewLayout.Four, controller.Layout, "double-click after picking returns to Four views, chosen before One view");

            // Four views with no room for four: the area shows One view, so the plate is a picker, and a pick changes the
            // view shown (the target view) while Four views stays the chosen layout.
            controller.Layout = ViewLayout.Four;
            area.PlanContent.Width = 647;
            area.PlanContent.Height = 488;
            fixture.Settle();
            var fallback = labels.Single(item => item.Label.IsEffectivelyVisible);
            AssertPicker(fallback.View);
            fallback.Label.Focus(NavigationMethod.Tab);
            fallback.Label.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, Source = fallback.Label });
            fixture.Settle();
            Choose(Opened(fallback.Label, "↓ in the fallback"), "Front");
            if (!area.FrontSlot.IsEffectivelyVisible || labels.Count(item => item.Label.IsEffectivelyVisible) != 1)
                throw new Exception("The fallback pick did not show Front alone");
            Equal(ViewLayout.Four, controller.Layout, "the fallback keeps Four views chosen");
            Equal(SingleView.Front, controller.TargetView, "the fallback pick is the target view");

            Button AssertPicker(SingleView view)
            {
                var label = labels.Single(item => item.View == view).Label;
                if (!label.IsEffectivelyVisible) throw new Exception($"The {view} plate is not shown in One view");
                if (label.Content?.ToString()?.StartsWith("▾ ", StringComparison.Ordinal) != true)
                    throw new Exception($"The {view} plate shows no ▾ in One view: {label.Content}");
                // The views (the Back item ahead of them is DR-VIEW-11's, checked by ModelArea_OneView_PickerBack_RestoresPreviousLayout).
                var items = (label.Flyout as MenuFlyout ?? throw new Exception($"The {view} plate has no picker")).Items.OfType<MenuItem>()
                    .Where(item => (item.Header as string)?.StartsWith("↩", StringComparison.Ordinal) != true).ToArray();
                if (!items.Select(item => item.Header as string).SequenceEqual(labels.Select(item => item.Title)))
                    throw new Exception($"Picker items {string.Join(", ", items.Select(item => item.Header))}");
                foreach (var item in items)
                    Equal((string)item.Header! == labels.Single(row => row.View == view).Title, item.IsChecked, $"{item.Header} checked");
                return label;
            }

            MenuFlyout Opened(Button label, string how) =>
                (label.Flyout as MenuFlyout) is { IsOpen: true } menu ? menu : throw new Exception($"{how} on the plate did not open the picker");

            void Choose(MenuFlyout menu, string title)
            {
                menu.Items.OfType<MenuItem>().Single(item => (string)item.Header! == title).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));   // settle-only: a picker item sets the layout on the UI thread; it starts no commit
                fixture.Settle();
                if (menu.IsOpen) throw new Exception($"The picker stays open after {title}");
            }

            void AssertOne(SingleView view, string how)
            {
                Equal(ViewLayout.One(view), controller.Layout, $"{how}: the layout");
                foreach (var (label, other, _) in labels)
                    if (label.IsEffectivelyVisible != (other == view)) throw new Exception($"{how}: the {other} view is shown {label.IsEffectivelyVisible}");
            }

            void Click(Button label)
            {
                // The Button's own click (pointer release or AT Invoke both end in Button.OnClick). This harness commits no
                // rendered frame, so the window cannot hit-test a synthetic pointer onto the plate; the native capture
                // (docs/proof/m12b2-cube/one-view-picker-open.png) and the operator's run cover the pointer itself.
                if (Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(label) is not Avalonia.Automation.Provider.IInvokeProvider invoke)
                    throw new Exception("The plate has no Invoke pattern");
                invoke.Invoke();
                fixture.Settle();
            }
        });

        DesktopChecks.Check("ModelArea_Navbar_NotApplicable_DisabledWithReason", () =>
        {
            var gate = new GatedSurfaces();
            using var fixture = new AreaFixture(gate: gate);
            var area = fixture.Area;
            fixture.Controller.TargetView = SingleView.ThreeD;
            fixture.Settle();
            foreach (var button in new[] { area.NavFitButton, area.NavFitSelectionButton })
            {
                if (button.IsEnabled) throw new Exception($"{button.Content} is enabled while the 3D view is still being drawn");
                Equal("The 3D view is still being drawn.", ToolTip.GetTip(button) as string, $"{button.Content} reason");
                if (!ToolTip.GetShowOnDisabled(button)) throw new Exception($"{button.Content} hides its reason while disabled");
            }
            if (!area.NavViewsButton.IsEnabled || !area.NavDisplayButton.IsEnabled) throw new Exception("Views ▾ or Display ▾ is disabled with a foil open");
            gate.Release(0);
            Await(fixture.Controller.WhenSurfaceSettledAsync());
            fixture.Settle();
            foreach (var button in new[] { area.NavFitButton, area.NavFitSelectionButton })
            {
                if (!button.IsEnabled) throw new Exception($"{button.Content} stays disabled after the first mesh");
                string? tip = ToolTip.GetTip(button) as string;
                if (string.IsNullOrWhiteSpace(tip) || tip == "The 3D view is still being drawn.")
                    throw new Exception($"{button.Content} keeps a stale or empty tooltip: '{tip}'");
            }
        });

        DesktopChecks.Check("ModelArea_Navbar_KeyboardPath_TabAfterTheViews", () =>
        {
            // §11.3 & Ruling 277: every pointer verb has a keyboard path. The viewport-only navbar follows the views in Tab order:
            // Views ▾ → Display ▾ → Fit → Fit Selection (4 duplicate area toggles retired in favour of ActivityRail).
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            var area = fixture.Area;
            if (area.FindControl<Avalonia.Controls.Primitives.ToggleButton>("NavSetupButton") is not null ||
                area.FindControl<Avalonia.Controls.Primitives.ToggleButton>("NavCadButton") is not null ||
                area.FindControl<Avalonia.Controls.Primitives.ToggleButton>("NavAnalysisButton") is not null ||
                area.FindControl<Avalonia.Controls.Primitives.ToggleButton>("NavSweepsButton") is not null)
                throw new Exception("Ruling 277 violated: duplicate area toggle still present in ModelArea.Navbar");
            Button[] buttons = [area.NavViewsButton, area.NavDisplayButton, area.NavFitButton, area.NavFitSelectionButton];
            for (int k = 0; k + 1 < buttons.Length; k++)
                if (!ReferenceEquals(KeyboardNavigationHandler.GetNext(buttons[k], NavigationDirection.Next), buttons[k + 1]))
                    throw new Exception($"Tab from {buttons[k].Content} does not reach {buttons[k + 1].Content}");
            if (KeyboardNavigationHandler.GetNext(buttons[0], NavigationDirection.Previous) is not { } before ||
                before is not Visual visual || !Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(area.ViewArrangementGrid, visual))
                throw new Exception("Shift+Tab from Views ▾ does not return into the views");
            if (KeyboardNavigationHandler.GetNext(before, NavigationDirection.Next) != buttons[0])
                throw new Exception("Tab from the last view stop does not reach Views ▾");
            if (buttons.Any(button => !button.Focus(NavigationMethod.Tab))) throw new Exception("A navbar button takes no keyboard focus");
            area.NavViewsButton.Focus(NavigationMethod.Tab);
            area.NavViewsButton.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space, Source = area.NavViewsButton });
            area.NavViewsButton.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.Space, Source = area.NavViewsButton });
            fixture.Settle();
            if (area.NavViewsButton.Flyout is not { IsOpen: true } flyout) throw new Exception("Space on Views ▾ does not open its menu");
            flyout.Hide();
        });
    }

    internal static void RunReadiness()
    {
        GroupDragTests.RunReadiness();   // the group-move window checks: Properties, canvas, elevation, keyboard (design group-move §9)
        UnitsSwitchTests.RunReadiness(); // the Units switch: menu items, status item, keyboard (Ruling 115)
        // Wall-clock measurements (TEST-RING): the mesh on its own and a channel drag with the 3D view on screen.
        DesktopChecks.Check("Readiness_ViewSurface41x101_Measured", () =>
        {
            ShellEvents.Clear();
            using var controller = new WorkbenchController();
            Open(controller);
            controller.SurfaceWanted = true;
            var durations = new List<double>();
            for (int run = 0; run < 12; run++)
            {
                controller.RefreshSurface();
                Await(controller.WhenSurfaceSettledAsync());
            }
            durations.AddRange(ShellEvents.Read().Where(item => item.Name == "view.surface" && item.Outcome == "ok").Skip(2)
                .Select(item => item.DurationMilliseconds));
            durations.Sort();
            Console.WriteLine(FormattableString.Invariant(
                $"MEASURE view_surface_41x101_ms median={durations[durations.Count / 2]:F1} max={durations[^1]:F1} n={durations.Count}"));
        });
        DesktopChecks.Check("Readiness_ThreeDFrame_Measured", () =>
        {
            // One 3D frame at 1440 × 900 (mesh to screen, painter's sort, one Skia draw), as orbit will redraw it.
            using var fixture = new AreaFixture(width: 1440, height: 900);
            var renderer = fixture.Area.ThreeDRenderer;
            var size = new PixelSize((int)renderer.Bounds.Width, (int)renderer.Bounds.Height);
            var times = new List<double>();
            for (int frame = 0; frame < 12; frame++)
            {
                fixture.Controller.Camera3d = fixture.Controller.Camera3d!.Value.Orbit(5, 0);
                fixture.Settle();
                using var bitmap = new RenderTargetBitmap(size);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                bitmap.Render(renderer);
                times.Add(watch.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            Console.WriteLine(FormattableString.Invariant(
                $"MEASURE three_d_frame_ms median={times[times.Count / 2]:F1} max={times[^1]:F1} size={size.Width}x{size.Height}"));
        });
        DesktopChecks.Check("Readiness_ChannelDragWith3dVisible_GestureEndP95", () =>
        {
            ShellEvents.Clear();
            using var controller = new WorkbenchController();
            Open(controller);
            controller.SurfaceWanted = true;
            Await(controller.WhenSurfaceSettledAsync());
            var point = controller.CurveFor("dihedral")!.Points.Single(item => item.Id == "cv-3");
            controller.BeginGesture(new PointRef("dihedral", "cv-3"), GestureInput.Pointer);
            for (int frame = 1; frame <= 60; frame++)
            {
                controller.UpdateGesture(point.SpanMeters, point.Ordinate + frame * 0.0005);
                controller.FlushGestureFrame();
                Drain();
            }
            var end = controller.EndGestureAsync(GestureEnd.Release);
            Await(end);
            var gesture = ShellEvents.Read().Last(item => item.Name == "gesture.end");
            int meshes = ShellEvents.Read().Count(item => item.Name == "view.surface");
            Console.WriteLine(FormattableString.Invariant(
                $"MEASURE gesture_end_3d_visible update_p95_ms={gesture.UpdateP95Ms:F1} estimates_p95_ms={gesture.EstimatesP95Ms:F1} frames={gesture.Frames} three_d_visible={gesture.ThreeDVisible} outcome={gesture.Outcome} surface_events={meshes}"));
            Equal(true, gesture.ThreeDVisible, "3D visible during the drag");
        });
        DesktopChecks.Check("ModelArea_Views_SeparatedByGutterAndFramed", () =>
        {
            // DR-VIEW-1: a 4 px gutter in the window background colour between views, a 1 px line-colour frame on each view.
            // Measured on pixels of the window at the screen's own resolution, in DIPs (a device pixel is 1 / scale DIP).
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
                foreach (var (layout, name) in new[] { (ViewLayout.Plan3d, "Plan + 3D"), (ViewLayout.Four, "Four views"), (ViewLayout.One(SingleView.ThreeD), "One view") })
                {
                    using var fixture = new AreaFixture(width: 1400, height: 1000, theme: theme);
                    fixture.Controller.Layout = layout;
                    fixture.ShootAtDeviceResolution();
                    double scale = fixture.ShotScale;
                    if (theme == Avalonia.Styling.ThemeVariant.Light && layout == ViewLayout.Plan3d &&
                        Environment.GetEnvironmentVariable("CFD_PROOF_PNG") is { Length: > 0 } png)
                    {
                        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Round(fixture.Window.Bounds.Width * scale), (int)Math.Round(fixture.Window.Bounds.Height * scale)),
                            new Vector(96 * scale, 96 * scale));
                        bitmap.Render(fixture.Window);
                        bitmap.Save(png);
                    }
                    var line = fixture.Brush("LineBrush");
                    var canvas = fixture.Brush("CanvasBrush");
                    string where = $"{theme} {name}";
                    var area = fixture.Area;
                    var rects = new[] { area.PlanSlot, area.ThreeDSlot, area.SideSlot, area.FrontSlot }.Where(slot => slot.IsEffectivelyVisible).Select(slot =>
                    {
                        var origin = slot.TranslatePoint(new Point(0, 0), fixture.Window) ?? throw new Exception("No window point");
                        return new Rect(origin, slot.Bounds.Size);
                    }).ToArray();
                    int Device(double dip) => (int)Math.Round(dip * scale);
                    // A 1 DIP border is Round(1 * scale) device pixels (2 at 150 %, where a DIP is 1.5 px) and the 4 DIP gutter is Round(4 * scale)
                    // (6): the layout rounds each to whole device pixels, so every probe is a device pixel, never a DIP offset (FR-137).
                    int framePx = Device(1.0), gutterPx = Device(4.0);
                    bool Is((int X, int Y) at, (byte R, byte G, byte B) colour) => Distance(fixture.Rgb(at.X, at.Y), colour) <= 2;
                    // Device pixels of one colour from a start device pixel, stepping one pixel.
                    int Run(int x, int y, int dx, int dy, (byte R, byte G, byte B) colour)
                    {
                        int n = 0;
                        while (Is((x + n * dx, y + n * dy), colour)) n++;
                        return n;
                    }
                    // The framePx device pixels just outside each slot edge are the line colour; the first device pixel inside it is not (a thicker frame would show).
                    foreach (var r in rects)
                    {
                        int x0 = Device(r.X), x1 = Device(r.Right), y0 = Device(r.Y), y1 = Device(r.Bottom), midX = Device(r.Center.X), midY = Device(r.Center.Y);
                        foreach (var (edge, outside, inside) in new[]
                        {
                            ("left", (X: x0 - 1, Y: midY, DX: -1, DY: 0), (X: x0, Y: midY)), ("right", (X: x1, Y: midY, DX: 1, DY: 0), (X: x1 - 1, Y: midY)),
                            ("top", (X: midX, Y: y0 - 1, DX: 0, DY: -1), (X: midX, Y: y0)), ("bottom", (X: midX, Y: y1, DX: 0, DY: 1), (X: midX, Y: y1 - 1))
                        })
                        {
                            for (int k = 0; k < framePx; k++)
                                if (!Is((outside.X + k * outside.DX, outside.Y + k * outside.DY), line))
                                    throw new Exception($"{where}: the view {r} has no {framePx} device px (1 DIP) line-colour frame on its {edge} edge (scale {scale})");
                            if (Is(inside, line))
                                throw new Exception($"{where}: the view {r} has a frame thicker than 1 DIP on its {edge} edge (scale {scale})");
                        }
                    }
                    if (rects.Length == 1)
                    {
                        var host = area.PlanContent;
                        Near(host.Bounds.Width, rects[0].Width + 2.0 * framePx / scale, 0.001, where + " one view fills the area, frame only (width)");
                        Near(host.Bounds.Height, rects[0].Height + 2.0 * framePx / scale, 0.001, where + " one view fills the area, frame only (height)");
                        Console.WriteLine($"  view-gutter {where}: no gutter; {framePx} device px (1 DIP) frame on all four edges, frame fills the area ({host.Bounds.Width} x {host.Bounds.Height})");
                        continue;
                    }
                    // The canvas colour between the frames is exactly the gutter, and the next frame starts where it ends.
                    var (left, right) = (rects[0], rects[1]);
                    int columns = Run(Device(left.Right) + framePx, Device(left.Center.Y), 1, 0, canvas);
                    if (columns != gutterPx || Device(right.X) - framePx != Device(left.Right) + framePx + columns)
                        throw new Exception($"{where}: {columns} device px of canvas colour between the side-by-side views, not a {gutterPx} px (4 DIP) gutter ending at the next frame (scale {scale})");
                    int rows = 0;
                    if (rects.Length == 4)
                    {
                        rows = Run(Device(left.Center.X), Device(left.Bottom) + framePx, 0, 1, canvas);
                        if (rows != gutterPx || Device(rects[2].Y) - framePx != Device(left.Bottom) + framePx + rows)
                            throw new Exception($"{where}: {rows} device px of canvas colour between the upper and lower views, not a {gutterPx} px (4 DIP) gutter (scale {scale})");
                    }
                    Console.WriteLine($"  view-gutter {where}: scale {scale}, column gutter {columns} device px" + (rows > 0 ? $", row gutter {rows} device px" : "") + $", {framePx} device px frame on every edge of {rects.Length} views");
                }
        });

        DesktopChecks.Check("ModelArea_Navbar_ViewsDisplayFitFitSelection_SameActionsAsMenus", () =>
        {
            using var fixture = new AreaFixture(width: 1400, height: 1000);
            var (area, controller, host) = (fixture.Area, fixture.Controller, fixture.Host);
            // .navbar: centred at the bottom of the model area, 10 px above its bottom edge, over the views.
            var navbar = area.Navbar;
            var at = navbar.TranslatePoint(new Point(0, 0), area.PlanContent) ?? throw new Exception("No navbar point");
            Near(area.PlanContent.Bounds.Width / 2, at.X + navbar.Bounds.Width / 2, 0.5, "navbar centre");
            Near(area.PlanContent.Bounds.Height - 10, at.Y + navbar.Bounds.Height, 0.5, "navbar bottom");
            Equal("Views ▾ Plan + 3D", area.NavViewsButton.Content as string, "Views ▾ names the layout");
            Equal("Display ▾ Shaded", area.NavDisplayButton.Content as string, "Display ▾ names the target view's display");
            Equal("Fit", area.NavFitButton.Content as string, "Fit");
            Equal("Fit Selection", area.NavFitSelectionButton.Content as string, "Fit Selection");
            foreach (var button in new[] { area.NavViewsButton, area.NavDisplayButton, area.NavFitButton, area.NavFitSelectionButton })
                if (!(button.Bounds.Height >= 24) || !(button.Bounds.Width >= 24)) throw new Exception($"{button.Content} is under 24 × 24");
            // The radio items are the menu rows (CommandTable, Views and Display), checked as the menu checks them.
            foreach (var (button, menu) in new[] { (area.NavViewsButton, ViewCommands.ViewsMenu), (area.NavDisplayButton, ViewCommands.DisplayMenu) })
            {
                var rows = CommandTable.Rows.Where(row => row.Menu == menu).Select(row => row.Title).ToArray();
                var items = NavItems(button);
                if (!items.Select(item => item.Header as string).SequenceEqual(rows))
                    throw new Exception($"{menu} ▾ items {string.Join(", ", items.Select(item => item.Header))}, not the menu's {string.Join(", ", rows)}");
                foreach (var item in items)
                {
                    var id = CommandTable.Rows.Single(row => row.Menu == menu && row.Title == (string)item.Header!).Id;
                    Equal(ViewCommands.IsChecked(id, controller), item.IsChecked, $"{item.Header} checked as the menu");
                }
            }

            var plan = controller.Planform!;
            int tip = Enumerable.Range(0, plan.Stations.Count).Single(i => plan.Stations[i].Eta == 1);
            controller.Select(new Selection.Station(tip, 1));
            fixture.Settle();
            var home = controller.Camera3d ?? throw new Exception("No 3D camera");
            var size = area.ThreeDRenderer.Bounds.Size;
            Action Item(Button button, string header) => () =>
                NavItems(button).Single(item => (string)item.Header! == header).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Action Click(Button button) => () => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (var (id, act) in new (string, Action)[]
            {
                ("view.layout-four", Item(area.NavViewsButton, "Four views")), ("view.layout-one", Item(area.NavViewsButton, "One view")),
                ("view.layout-plan3d", Item(area.NavViewsButton, "Plan + 3D")), ("view.display-wireframe", Item(area.NavDisplayButton, "Wireframe")),
                ("view.display-shaded", Item(area.NavDisplayButton, "Shaded")), ("view.fit", Click(area.NavFitButton)),
                ("view.fit-selection", Click(area.NavFitSelectionButton))
            })
            {
                var start = Start(id);
                act();
                fixture.Settle();
                var viaNavbar = State();
                Start(id);
                Await(host.RunCommand(id));
                fixture.Settle();
                var viaMenu = State();
                if (viaNavbar != viaMenu) throw new Exception($"{id}: the navbar gave {viaNavbar}, the menu row {viaMenu}");
                if (viaNavbar == start || viaNavbar.Strip == "·") throw new Exception($"{id}: the navbar changed nothing ({viaNavbar})");
                Console.WriteLine($"  navbar {id}: same as the menu row — {viaNavbar.Strip}");
            }

            (ViewLayout Layout, DisplayMode Display, ViewCamera? Camera, string Strip) Start(string id)
            {
                controller.Layout = id == "view.layout-four" ? ViewLayout.Plan3d : ViewLayout.Four;
                controller.TargetView = SingleView.ThreeD;
                controller.SetDisplay(SingleView.ThreeD, id == "view.display-shaded" ? DisplayMode.Wireframe : DisplayMode.Shaded);
                fixture.Settle();
                controller.Camera3d = home.ZoomAbout(new Point(size.Width / 3, size.Height / 3), 2, size);
                host.Report(new StatusReport("·"));
                fixture.Settle();
                return State();
            }

            (ViewLayout Layout, DisplayMode Display, ViewCamera? Camera, string Strip) State() =>
                (controller.Layout, controller.DisplayFor(SingleView.ThreeD), controller.Camera3d, host.StatusStrip.Text);
        });

        static MenuItem[] NavItems(Button button) =>
            (button.Flyout as MenuFlyout ?? throw new Exception($"{button.Content} has no menu")).Items.OfType<MenuItem>().ToArray();
    }

    // ---- fixtures -------------------------------------------------------------------------------------------------

    /// <summary>The shell in a realized window, so the model area is hosted exactly as the app hosts it.</summary>
    private sealed class AreaFixture : IDisposable
    {
        private Shot? shot;
        public WorkbenchController Controller { get; }
        public ShellHost Host { get; }
        public ModelArea Area { get; }
        public Window Window { get; }

        public AreaFixture(int width = 1200, int height = 700, GatedSurfaces? gate = null, Avalonia.Styling.ThemeVariant? theme = null)
        {
            Controller = new WorkbenchController(surfaceCompute: gate is null ? null : gate.Compute);
            Open(Controller);
            Host = new ShellHost(Controller);
            Area = Host.ModelView;
            Window = new Window { Content = Host, Width = width, Height = height };
            if (theme is not null) Window.RequestedThemeVariant = theme;
            Window.Show();
            Host.RefreshPanes();
            Settle();
            if (gate is null) Pump(() => Controller.Surface is not null && !Controller.SurfaceUpdating, "first mesh");
            Settle();
        }

        public void Settle()
        {
            ControllerViewTests.Settle(Window);
            shot?.Dispose();
            shot = null;
        }

        public void SetCamera3d(NamedCamera name)
        {
            var surface = Controller.Surface!;
            Controller.Camera3d = ViewCamera.Named(name, new Point3(surface.MinimumX, -surface.MaximumY, surface.MinimumZ),
                new Point3(surface.MaximumX, surface.MaximumY, surface.MaximumZ), Area.ThreeDRenderer.Bounds.Size);
            Settle();
        }

        public void ShootAtDeviceResolution()
        {
            Settle();
            shot = Shot.AtDeviceResolution(Window);
        }

        public double ShotScale => Current.Scale;

        public void Shoot()
        {
            Settle();
            shot = Shot.Of(Window);
        }

        private Shot Current => shot ?? throw new InvalidOperationException("Shoot() first");
        public (byte R, byte G, byte B) Rgb(int x, int y) => Current.Rgb(x, y);
        public Point WindowPoint(SurfaceRenderer renderer, Point3 point) =>
            renderer.TranslatePoint(renderer.Camera!.Value.Project(point, renderer.Bounds.Size), Window) ?? throw new Exception("No window point");
        public (byte R, byte G, byte B) RgbAt(SurfaceRenderer renderer, Point3 point)
        {
            var at = WindowPoint(renderer, point);
            return Rgb((int)Math.Round(at.X), (int)Math.Round(at.Y));
        }
        public (byte R, byte G, byte B) NearestTo(SurfaceRenderer renderer, Point3 point, (byte R, byte G, byte B) target, int radius) =>
            Current.Nearest(WindowPoint(renderer, point), target, radius);
        public Color ResourceColor(string key) =>
            Window.TryFindResource(key, Window.ActualThemeVariant, out var value) && value is ISolidColorBrush brush
                ? brush.Color : throw new Exception("Theme resource " + key + " is missing (Styles.axaml)");
        public (byte R, byte G, byte B) Brush(string key) { var color = ResourceColor(key); return (color.R, color.G, color.B); }
        public (byte R, byte G, byte B) Background() => Brush("ViewportBrush");
        public ((byte R, byte G, byte B) Grazing, (byte R, byte G, byte B) Lit) Ramp() => (Brush("PlanSoftBrush"), Brush("FoilShadeLitBrush"));

        public void Dispose()
        {
            shot?.Dispose();
            Window.Close();
            Controller.Dispose();
        }
    }

    /// <summary>One RenderTargetBitmap of the whole realized window, read as unpremultiplied BGRA.</summary>
    private sealed class Shot : IDisposable
    {
        private readonly WriteableBitmap pixels;
        private readonly ILockedFramebuffer frame;

        private Shot(Window window, double scale)
        {
            Scale = scale;
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Round(window.Bounds.Width * scale), (int)Math.Round(window.Bounds.Height * scale)),
                new Vector(96 * scale, 96 * scale));
            bitmap.Render(window);
            pixels = new WriteableBitmap(bitmap.PixelSize, new Vector(96, 96), PixelFormats.Bgra8888, AlphaFormat.Unpremul);
            frame = pixels.Lock();
            bitmap.CopyPixels(frame, AlphaFormat.Unpremul);
        }

        /// <summary>Device pixels per DIP: 1 for <see cref="Of"/>; the window's render scaling for <see cref="AtDeviceResolution"/>.</summary>
        public double Scale { get; }

        public static Shot Of(Window window) => new(window, 1);

        /// <summary>The window as the screen shows it: a half-DIP layout position stays on a device pixel instead of blurring.</summary>
        public static Shot AtDeviceResolution(Window window) => new(window, window.RenderScaling);

        public (byte R, byte G, byte B) Rgb(int x, int y)
        {
            if (x < 0 || y < 0 || x >= frame.Size.Width || y >= frame.Size.Height) throw new Exception($"Pixel {x},{y} is outside the window");
            int offset = y * frame.RowBytes + x * 4;
            return (Marshal.ReadByte(frame.Address, offset + 2), Marshal.ReadByte(frame.Address, offset + 1), Marshal.ReadByte(frame.Address, offset));
        }

        public (byte R, byte G, byte B) Nearest(Point at, (byte R, byte G, byte B) target, int radius)
        {
            var best = Rgb((int)Math.Round(at.X), (int)Math.Round(at.Y));
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    var candidate = Rgb((int)Math.Round(at.X) + dx, (int)Math.Round(at.Y) + dy);
                    if (Distance(candidate, target) < Distance(best, target)) best = candidate;
                }
            return best;
        }

        public void Dispose()
        {
            frame.Dispose();
            pixels.Dispose();
        }
    }

    /// <summary>A surface compute the test releases or fails by hand, in request order.</summary>
    private sealed class GatedSurfaces
    {
        public List<(byte[] Bytes, string Basis, long Generation, CancellationToken Token, TaskCompletionSource<SurfaceView> Gate)> Calls { get; } = [];

        public Task<SurfaceView> Compute(byte[] source, string basis, long generation, CancellationToken cancellation)
        {
            var gate = new TaskCompletionSource<SurfaceView>(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls.Add((source, basis, generation, cancellation, gate));
            return gate.Task;
        }

        public void Release(int call, string? marker = null)
        {
            var (bytes, basis, generation, _, gate) = Calls[call];
            var view = Placement.Surface(bytes, basis, generation, CancellationToken.None);
            gate.SetResult(marker is null ? view : view with { SourceHash = marker });
        }

        public void Fail(int call, Exception error) => Calls[call].Gate.SetException(error);
    }

    /// <summary>A clock the test advances; timers fire synchronously inside <see cref="Advance"/>.</summary>
    private sealed class ManualTime : TimeProvider
    {
        private long ticks;
        private readonly List<ManualTimer> timers = [];
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state, ticks + dueTime.Ticks);
            timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            ticks += by.Ticks;
            foreach (var timer in timers.Where(timer => !timer.Disposed && timer.Due <= ticks).ToArray())
            {
                timer.Disposed = true;
                timer.Callback(timer.State);
            }
        }

        private sealed class ManualTimer(TimerCallback callback, object? state, long due) : ITimer
        {
            public TimerCallback Callback { get; } = callback;
            public object? State { get; } = state;
            public long Due { get; } = due;
            public bool Disposed { get; set; }
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
            public void Dispose() => Disposed = true;
            public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
        }
    }

    // ---- helpers --------------------------------------------------------------------------------------------------

    private static void AssertViewsDrawn(Window window, ModelArea area, WorkbenchController controller, string label)
    {
        using var shot = Shot.Of(window);
        var foil = ResourceRgb(window, "PlanFoilBrush");
        var background = ResourceRgb(window, "ViewportBrush");
        var surface = controller.Surface!;
        foreach (var renderer in new[] { area.ThreeDRenderer, area.SideRenderer, area.FrontRenderer })
        {
            if (!renderer.IsEffectivelyVisible || renderer.Camera is null) throw new Exception($"{label}: {renderer.Pane} is not shown");
            // An inboard leading-edge point: on the outline in every view, and inside a camera kept across an edit that
            // lengthened the span (the views keep the user's framing; they never refit on a change).
            var at = renderer.TranslatePoint(renderer.Camera.Value.Project(surface.Sections[10].Upper[0], renderer.Bounds.Size), window)
                ?? throw new Exception("No window point");
            var nearest = shot.Nearest(at, foil, 3);
            if (!(Contrast(nearest, background) >= 3)) throw new Exception($"{label}: {renderer.Pane} shows no foil pixels near {at}");
        }
    }

    /// <summary>A point on the starboard upper surface at mesh row and chord sample, nudged off the stroke rows.</summary>
    private static Point3 UpperFace(SurfaceView surface, int row, int sample)
    {
        var a = surface.Sections[row].Upper[sample];
        var b = surface.Sections[row + 1].Upper[sample + 1];
        return new Point3((a.X + b.X) / 2, (a.Y + b.Y) / 2, (a.Z + b.Z) / 2);
    }

    /// <summary>Three presses on each ladder add three steps; a reversal takes one back; KeyUp is one row, Esc restores.</summary>
    private static void CheckNudgeRun(string curve)
    {
        using var controller = new WorkbenchController();
        Open(controller);
        var reference = new PointRef(curve, "cv-3");
        double Ordinate() => controller.CurveFor(curve)!.Points.Single(item => item.Id == "cv-3").Ordinate;
        var unit = Channels.Unit(curve);
        double origin = Ordinate();
        foreach (var (modifier, step) in new[]
            { (NudgeModifier.Command, unit.NudgeFine), (NudgeModifier.Plain, unit.NudgePlain), (NudgeModifier.Shift, unit.NudgeCoarse) })
        {
            Equal(true, controller.BeginGesture(reference, GestureInput.Keyboard), curve + " " + modifier + " begin");
            for (int press = 1; press <= 3; press++)
            {
                controller.Nudge(0, 1, modifier);
                Near(origin + press * step, Ordinate(), unit.Quantum / 2, $"{curve} {modifier} press {press}");
            }
            controller.Nudge(0, -1, modifier);
            Near(origin + 2 * step, Ordinate(), unit.Quantum / 2, $"{curve} {modifier} reversal");
            Await(controller.EndGestureAsync(GestureEnd.Escape));
            Near(origin, Ordinate(), 0, $"{curve} {modifier} Esc restores the origin");
            Equal(false, controller.CanUndo, $"{curve} {modifier} Esc left an undo row");

            Equal(true, controller.BeginGesture(reference, GestureInput.Keyboard), curve + " " + modifier + " second run");
            foreach (var _ in Enumerable.Range(0, 3)) controller.Nudge(0, 1, modifier);
            var release = controller.EndGestureAsync(GestureEnd.KeyUp);
            Await(release);
            Equal("Committed", release.Result.GetType().Name, $"{curve} {modifier} KeyUp outcome");
            Near(origin + 3 * step, Ordinate(), unit.Quantum / 2, $"{curve} {modifier} committed run");
            controller.Undo();
            Near(origin, Ordinate(), 0, $"{curve} {modifier} undo");
            Equal(false, controller.CanUndo, $"{curve} {modifier} run was more than one undo row");
        }
    }

    private static void Open(WorkbenchController controller) => Await(controller.OpenExampleAsync());

    private static void CheckLateOpen(bool closedStoreRefuses)
    {
        string label = closedStoreRefuses ? "closed store: " : "finished read: ";
        var stores = new List<GatedReadStore>();
        var controller = new WorkbenchController(_ =>
        {
            var made = new GatedReadStore(closedStoreRefuses);
            stores.Add(made);
            return made;
        });
        Open(controller);
        Equal("OK", Run(controller.SaveAsync("late-open.cfdw.json")).Code, label + "save");
        var reading = stores[^1];
        int raised = 0;
        controller.Changed += () => raised++;
        controller.SelectionChanged += () => raised++;
        var open = controller.OpenAsync("late-open.cfdw.json");
        Pump(() => reading.Started.Task.IsCompleted, "the read to start");
        controller.Dispose();
        int made = stores.Count;
        reading.Release();
        Pump(() => open.IsCompleted, "the late open");
        Equal("Superseded", open.Result.GetType().Name, label + "late open outcome");
        Drain();
        Equal(0, raised, label + "events raised by a disposed controller");
        Equal(made, stores.Count, label + "stores made after Dispose");
        Equal(true, stores.All(store => store.Disposed), label + "every store disposed");
    }

    private static T Run<T>(Task<T> task)
    {
        Await(task);
        return task.Result;
    }

    /// <summary>
    /// Keeps the saved image in memory and holds every read until <see cref="Release"/>; with
    /// <paramref name="closedRefuses"/> a read released after Dispose fails DOC-CLOSED as <see cref="ProjectStore"/> does.
    /// </summary>
    private sealed class GatedReadStore(bool closedRefuses) : IProjectStore
    {
        private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private byte[]? image;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Disposed { get; private set; }
        public void Release() => gate.SetResult();
        public void Dispose() => Disposed = true;

        public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
        {
            image = request.Image;
            return Task.FromResult(new SaveResult("OK", Identity.Sha256(image), true, true));
        }

        public async Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default)
        {
            Started.TrySetResult();
            await gate.Task.WaitAsync(cancellation);
            if (closedRefuses && Disposed) throw new ContractError("DOC-CLOSED");
            byte[] bytes = image ?? throw new InvalidOperationException("nothing saved");
            return new ReadResult(bytes, Identity.Sha256(bytes));
        }
    }

    private static string Outcomes() =>
        string.Join(",", ShellEvents.Read().Where(item => item.Name == "view.surface").Select(item => item.Outcome));

    private static (byte R, byte G, byte B) ResourceRgb(Window window, string key) =>
        window.TryFindResource(key, window.ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? (brush.Color.R, brush.Color.G, brush.Color.B) : throw new Exception("Theme resource " + key + " is missing");

    /// <summary>The 1 px frame that wraps a view slot (DR-VIEW-1); its bounds are the view's place in the arrangement.</summary>
    private static Control FrameOf(Control slot) => (Control)slot.Parent!;

    internal static void Settle(Window window)
    {
        for (int i = 0; i < 10; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static void Drain() => Dispatcher.UIThread.RunJobs();

    /// <summary>Runs the UI dispatcher until the condition holds; background completions post their results to it.</summary>
    private static void Pump(Func<bool> condition, string what, double seconds = 30)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (deadline.Elapsed.TotalSeconds > seconds) throw new TimeoutException("Timed out waiting for " + what);
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
    }

    private static void Await(Task task)
    {
        Pump(() => task.IsCompleted, "a task");
        task.GetAwaiter().GetResult();
    }

    private static bool Between((byte R, byte G, byte B) pixel, (byte R, byte G, byte B) low, (byte R, byte G, byte B) high)
    {
        static bool Within(byte value, byte a, byte b) => value >= Math.Min(a, b) - 1 && value <= Math.Max(a, b) + 1;
        return Within(pixel.R, low.R, high.R) && Within(pixel.G, low.G, high.G) && Within(pixel.B, low.B, high.B);
    }

    private static int Distance((byte R, byte G, byte B) a, (byte R, byte G, byte B) b) =>
        Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    private static double Contrast((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        static double Linear(byte channel)
        {
            double value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        static double Luminance((byte R, byte G, byte B) c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{label}: expected {expected}, actual {actual}");
    }

    private static void Near(double expected, double actual, double tolerance, string label) =>
        ViewCameraTests.Near(expected, actual, tolerance, label);
}

/// <summary>The model area's named parts, found by name as the other Desktop suites find theirs.</summary>
internal static class ModelAreaParts
{
    extension(ModelArea area)
    {
        public PlanCanvas PlanCanvas => area.Part<PlanCanvas>("PlanCanvas");
        public Grid ViewArrangementGrid => area.Part<Grid>("ViewArrangementGrid");
        public Border PlanContent => area.Part<Border>("PlanContent");
        public Grid PlanSlot => area.Part<Grid>("PlanSlot");
        public Grid ThreeDSlot => area.Part<Grid>("ThreeDSlot");
        public Grid SideSlot => area.Part<Grid>("SideSlot");
        public Grid FrontSlot => area.Part<Grid>("FrontSlot");
        public Button PlanLabel => area.Part<Button>("PlanLabel");
        public Button ThreeDLabel => area.Part<Button>("ThreeDLabel");
        public Button SideLabel => area.Part<Button>("SideLabel");
        public Button FrontLabel => area.Part<Button>("FrontLabel");
        public ElevationView SideElevation => area.Part<ElevationView>("SideElevation");
        public ElevationView FrontElevation => area.Part<ElevationView>("FrontElevation");
        public Border Navbar => area.Part<Border>("Navbar");
        public Button NavViewsButton => area.Part<Button>("NavViewsButton");
        public Button NavDisplayButton => area.Part<Button>("NavDisplayButton");
        public Button NavFitButton => area.Part<Button>("NavFitButton");
        public Button NavFitSelectionButton => area.Part<Button>("NavFitSelectionButton");
        public SurfaceRenderer ThreeDRenderer => area.Part<SurfaceRenderer>("ThreeDRenderer");
        public SurfaceRenderer SideRenderer => area.Part<SurfaceRenderer>("SideRenderer");
        public SurfaceRenderer FrontRenderer => area.Part<SurfaceRenderer>("FrontRenderer");
        public StackPanel ThreeDCaptionStack => area.Part<StackPanel>("ThreeDCaptionStack");
        public TextBlock ThreeDDrawing => area.Part<TextBlock>("ThreeDDrawing");
        public Border ThreeDRenderErrorBand => area.Part<Border>("ThreeDRenderErrorBand");
        public TextBlock ThreeDRenderErrorText => area.Part<TextBlock>("ThreeDRenderErrorText");
        public Button ThreeDRenderTryAgainButton => area.Part<Button>("ThreeDRenderTryAgainButton");
    }

    private static T Part<T>(this ModelArea area, string name) where T : Control =>
        area.FindControl<T>(name) ?? throw new InvalidOperationException("ModelArea has no " + name);
}
