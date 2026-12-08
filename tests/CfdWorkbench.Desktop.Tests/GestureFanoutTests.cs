using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Core;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// GESTURE-FRAME-BROADCAST-FANOUT (docs/investigations/held-drag-frame-cost.md §6): a gesture frame updates only what it
/// changed. These checks hold the selection identity (F1) and the surface event (F3) to what the shell shows.
/// </summary>
public static class GestureFanoutTests
{
    public static void Run()
    {
        Pane("Fanout_ReselectingTheSamePointsRaisesSelectionChanged", CheckReselect);
        Pane("Fanout_UndoingASelectedPointsDeletionShowsTheSelection", CheckUndoDeletion);
        DesktopChecks.Check("Fanout_SurfaceCompletionRefreshesNoPaneAndShowsTheSurface", CheckSurfaceCompletion);
        DesktopChecks.Check("Fanout_SurfaceRequestsCoalesceDuringAGesture", CheckSurfaceCoalescing);
        Pane("Fanout_EveryGestureFrameFansOutOnce", CheckEveryGesture);
        DesktopChecks.Check("Fanout_AGestureFrameSlowerThanTheSurfaceTimerFansOutOnce", CheckSlowFrame);
        DesktopChecks.Check("Fanout_AnAcceptedSamplingLandingInsideADragFrameFansOutOnce", CheckLandingInAFrame);
        DesktopChecks.Check("Fanout_ALandingDeferredByASectionDragShowsAfterItsEscape", CheckLandingBeforeEscape);
    }

    // Ruling 303 (track S2): a landing deferred by a gesture waits for the next frame's Notify or the gesture's end. A section
    // drag flushes no frame and its Escape raises no Notify of its own, so the end posts one; without it the landed frame and
    // its status stay off the panes until some later broadcast.
    private static void CheckLandingBeforeEscape()
    {
        var gate = new GatedSurfaces();
        using var controller = new WorkbenchController(surfaceCompute: gate.Compute, time: new TimersNeverFire());
        var host = new ShellHost(controller);
        var window = new Avalonia.Controls.Window { Content = host, Width = 1280, Height = 800 };
        var held = new TaskCompletionSource();
        int holds = 0;
        try
        {
            window.Show();
            Settle(window);
            Pump(host.OpenExampleAsync());
            controller.Layout = ViewLayout.Four;
            Settle(window);
            gate.ReleaseUntilSettled(controller);
            Settle(window);
            // A sampling lands only at the η it started at; entering and leaving the section first sets that η to the section's.
            Pump(controller.EnterSectionAsync(0, EntryOrigin.Side));
            Settle(window);
            controller.CancelSection();
            gate.ReleaseUntilSettled(controller);
            Settle(window);
            var twist = controller.CurveFor("twist")!.Points;
            var lane = twist[twist.Count / 2];
            controller.Select(new Selection.Points([Ref(lane)]));
            Settle(window);
            Require(controller.BeginGesture(Ref(lane), GestureInput.Pointer), "fixture: the drag did not begin");
            controller.UpdateGesture(lane.SpanMeters, lane.Ordinate + 0.05, 20);
            controller.FlushGestureFrame();
            Settle(window);
            Require(Pumped(controller.EndGestureAsync(GestureEnd.Release)) is GestureOutcome.Committed, "fixture: the drag did not commit");
            gate.ReleaseUntilSettled(controller);
            Settle(window);
            // An undo starts the accepted sampling (RefreshAcceptedAsync); the seam holds it until the section drag is open.
            controller.AcceptedSamplingHold = () => { holds++; return held.Task; };
            controller.Undo();
            gate.ReleaseUntilSettled(controller);
            PumpUntil(() => holds > 0, "the undo's accepted sampling at the hold");
            Pump(controller.EnterSectionAsync(0, EntryOrigin.Side));
            Settle(window);
            Require(controller.Provenance.Contains("sampling"), $"fixture: the sampling landed before the section drag ('{controller.Provenance}')");
            var upper = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
            var point = new PointRef("upper", upper.Id, controller.Section!.Draft.Profile);
            Require(controller.BeginGesture(point, GestureInput.Pointer), "fixture: the section drag did not begin");
            controller.UpdateGesture(upper.SpanMeters, upper.Ordinate + 0.001, 20);
            int notifies = 0;
            void Notified() => notifies++;
            controller.Changed += Notified;
            try
            {
                held.SetResult();
                PumpUntil(() => !controller.Provenance.Contains("sampling"), "the held sampling's landing");
                Settle(window);
                Require(notifies == 0, $"fixture: the landing inside the section drag raised {notifies} Notify, expected 0 (deferred)");
                Pump(controller.EndGestureAsync(GestureEnd.Escape));
                Settle(window);
                Require(notifies == 1, $"a landing deferred by a section drag raised {notifies} Notify after its Escape, expected 1");
            }
            finally { controller.Changed -= Notified; }
        }
        finally
        {
            controller.AcceptedSamplingHold = null;
            held.TrySetResult();
            window.Close();
        }
    }

    // Ruling 303 (track S2): the accepted sampling a commit starts can land inside the next drag's frame, and its continuation
    // raised a second full Notify there (TIMER-BROADCAST-INSIDE-A-GESTURE-FRAME). The seam holds the sampling until the drag
    // has started, so the landing falls inside a frame on every run. The captures after the next frame and after release are
    // printed for comparison with main.
    private static GestureOutcome Pumped(Task<GestureOutcome> end)
    {
        Pump(end);
        return end.Result;
    }

    private static void CheckLandingInAFrame()
    {
        var gate = new GatedSurfaces();
        using var controller = new WorkbenchController(surfaceCompute: gate.Compute, time: new TimersNeverFire());
        var host = new ShellHost(controller);
        var window = new Avalonia.Controls.Window { Content = host, Width = 1280, Height = 800 };
        var held = new TaskCompletionSource();
        int holds = 0;
        string Capture() => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            System.Text.RegularExpressions.Regex.Replace(SectionEditorTests.ShellDump(host), @"\d+ ms", "N ms"))))[..12];
        try
        {
            window.Show();
            Settle(window);
            Pump(host.OpenExampleAsync());
            controller.Layout = ViewLayout.Four;
            Settle(window);
            gate.ReleaseUntilSettled(controller);
            Settle(window);
            var twist = controller.CurveFor("twist")!.Points;
            var lane = twist[twist.Count / 2];
            controller.Select(new Selection.Points([Ref(lane)]));
            Settle(window);
            Require(controller.BeginGesture(Ref(lane), GestureInput.Pointer), "fixture: the first drag did not begin");
            controller.UpdateGesture(lane.SpanMeters, lane.Ordinate + 0.05, 20);
            controller.FlushGestureFrame();
            Settle(window);
            Require(Pumped(controller.EndGestureAsync(GestureEnd.Release)) is GestureOutcome.Committed, "fixture: the first drag did not commit");
            gate.ReleaseUntilSettled(controller);
            Settle(window);
            // An undo starts the accepted sampling (RefreshAcceptedAsync), as a commit command does; the seam holds it.
            controller.AcceptedSamplingHold = () => { holds++; return held.Task; };
            controller.Undo();
            gate.ReleaseUntilSettled(controller);
            PumpUntil(() => holds > 0, "the undo's accepted sampling at the hold");
            Settle(window);
            var moved = controller.CurveFor("twist")!.Points.First(point => point.Id == lane.Id);
            Require(controller.BeginGesture(Ref(moved), GestureInput.Pointer), "fixture: the second drag did not begin");
            controller.UpdateGesture(moved.SpanMeters, moved.Ordinate + 0.05, 20);   // opens the draft
            controller.FlushGestureFrame();
            Settle(window);
            Require(controller.Frame is null, "fixture: the accepted sampling landed before the second drag");
            int notifies = 0;
            string? fanout = null;
            void Notified() => notifies++;
            controller.Changed += Notified;
            long panes = host.PaneRefreshes;
            try
            {
                controller.UpdateGesture(moved.SpanMeters, moved.Ordinate + 0.10, 21);
                controller.FlushGestureFrame();
                held.SetResult();   // the sampling lands inside this frame
                PumpUntil(() => controller.Frame is not null, "the held sampling's landing");
                Settle(window);
                if (notifies > 1 || host.PaneRefreshes - panes > 1) fanout =
                    $"an accepted sampling landing inside a drag frame: {notifies} Notify, {host.PaneRefreshes - panes} pane refreshes (limit 1/1)";
            }
            finally { controller.Changed -= Notified; }
            controller.UpdateGesture(moved.SpanMeters, moved.Ordinate + 0.12, 22);
            controller.FlushGestureFrame();
            Settle(window);
            Console.WriteLine($"MEASURE landing-capture next-frame {Capture()} provenance '{controller.Provenance}'");
            Pump(controller.EndGestureAsync(GestureEnd.Release));
            Settle(window);
            Console.WriteLine($"MEASURE landing-capture release {Capture()}");
            gate.ReleaseUntilSettled(controller);
            PumpUntil(() => controller.Frame is not null, "an accepted frame after release");
            Settle(window);
            Console.WriteLine($"MEASURE landing-capture settled {Capture()}");
            Require(fanout is null, fanout ?? "");
        }
        finally
        {
            controller.AcceptedSamplingHold = null;
            held.TrySetResult();
            window.Close();
        }
    }

    private readonly record struct FrameCost(int Notifies, long Panes, int Selections, long ModelArea)
    {
        public override string ToString() => $"{Notifies}/{Panes}/{Selections}/{ModelArea}";
    }

    // The class control for GESTURE-FRAME-BROADCAST-FANOUT (report §6 siblings). Each gesture is driven through the
    // controller entry its view calls; a frame is one entry call plus the UI work it posts. Per frame after the first (which
    // opens the draft): at most one Notify, one pane refresh and one model-area refresh, and no SelectionChanged on an
    // unchanged selection. A section-mode move changes no state, so it refreshes no pane and no model area.
    private static void CheckEveryGesture(WorkbenchController controller, ShellHost host, Avalonia.Controls.Window window)
    {
        var failures = new List<string>();
        void Expect(string gesture, IReadOnlyList<FrameCost> frames, int notify, int panes, int modelArea)
        {
            var worst = new FrameCost(frames.Max(f => f.Notifies), frames.Max(f => f.Panes), frames.Max(f => f.Selections),
                frames.Max(f => f.ModelArea));
            Console.WriteLine($"MEASURE fan-out per frame (Notify/panes/SelectionChanged/model area), worst of {frames.Count}: {gesture} {worst}");
            if (worst.Notifies > notify || worst.Panes > panes || worst.Selections > 0 || worst.ModelArea > modelArea)
                failures.Add($"{gesture} {worst} (limit {notify}/{panes}/0/{modelArea})");
        }
        List<FrameCost> Frames(int count, Action<int> frame)
        {
            int notifies = 0, selections = 0;
            void Notified() => notifies++;
            void Selected() => selections++;
            controller.Changed += Notified;
            controller.SelectionChanged += Selected;
            var costs = new List<FrameCost>();
            try
            {
                for (int i = 0; i <= count; i++)
                {
                    int n = notifies, s = selections;
                    long panes = host.PaneRefreshes, area = host.ModelView.ViewRefreshes;
                    frame(i);
                    Settle(window);
                    if (i > 0) costs.Add(new(notifies - n, host.PaneRefreshes - panes, selections - s, host.ModelView.ViewRefreshes - area));
                }
            }
            finally
            {
                controller.Changed -= Notified;
                controller.SelectionChanged -= Selected;
            }
            return costs;
        }
        void Drag(string gesture, PointRef point, PointView at, double dSpan, double dValue, int notify = 1, int panes = 1, int modelArea = 1,
            bool flush = true)
        {
            Require(controller.BeginGesture(point, GestureInput.Pointer), $"{gesture}: the gesture did not begin");
            var frames = Frames(6, i =>
            {
                controller.UpdateGesture(at.SpanMeters + dSpan * (i + 1), at.Ordinate + dValue * (i + 1), 20 + i);
                if (flush) controller.FlushGestureFrame();
            });
            Pump(controller.EndGestureAsync(GestureEnd.Escape));
            Settle(window);
            Expect(gesture, frames, notify, panes, modelArea);
        }

        var leading = controller.Planform!.Leading.Points;
        var interior = leading[leading.Count / 2];
        controller.Select(new Selection.Points([Ref(interior)]));
        Settle(window);
        Drag("plan point", Ref(interior), interior, 0, 0.0005);

        var trailing = controller.Planform!.Trailing.Points;
        controller.Select(new Selection.Points([Ref(trailing[2]), Ref(trailing[3]), Ref(trailing[4])]));
        Settle(window);
        Drag("plan group", Ref(trailing[3]), trailing[3], 0, 0.0005);

        var twist = controller.CurveFor("twist")!.Points;
        var lane = twist[twist.Count / 2];
        controller.Select(new Selection.Points([Ref(lane)]));
        Settle(window);
        Drag("elevation lane (twist)", Ref(lane), lane, 0, 0.05);

        controller.Select(new Selection.Points([Ref(interior)]));
        Settle(window);
        Require(controller.BeginGesture(Ref(interior), GestureInput.Keyboard), "nudge: the gesture did not begin");
        var keys = Frames(6, _ => controller.Nudge(0, 1, NudgeModifier.Plain));
        Pump(controller.EndGestureAsync(GestureEnd.KeyUp));
        Settle(window);
        Expect("keyboard nudge", keys, 1, 1, 1);

        Pump(controller.EnterSectionAsync(0, EntryOrigin.Side));
        Settle(window);
        var upper = controller.SectionCurve(SurfaceSide.Upper)!.Points.Single(item => item.Id == "cv-3");
        var section = new PointRef("upper", upper.Id, controller.Section!.Draft.Profile);
        // The section mode records the target only; its step lands on release, so no frame is flushed (UpdateSectionGesture).
        Drag("plan drag in the section mode", section, upper, 0, 0.001, notify: 0, panes: 0, modelArea: 0, flush: false);

        if (failures.Count > 0) throw new InvalidOperationException("Per gesture frame: " + string.Join("; ", failures));
    }

    // GESTURE-FRAME-BROADCAST-FANOUT sibling (track M2): a drag frame that stalls past SurfaceBehindAfter with its build still
    // running let the 250 ms timer call Notify inside that frame, a second pane broadcast (the full gate's red: one frame stalled
    // about 540 ms under load). During a gesture the flip to "· Updating…" is mesh state: it reaches the surface readers
    // (SurfaceChanged) and no pane. The clock is manual, so the stall is exact rather than a load accident.
    private static void CheckSlowFrame()
    {
        var gate = new GatedSurfaces();
        var time = new ManualClock();
        using var controller = new WorkbenchController(surfaceCompute: gate.Compute, time: time);
        var host = new ShellHost(controller);
        var window = new Avalonia.Controls.Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            Pump(host.OpenExampleAsync());
            controller.Layout = ViewLayout.Four;
            Settle(window);
            PumpUntil(() => gate.Calls.Count > 0, "the first surface build");
            gate.ReleaseUntilSettled(controller);
            Settle(window);
            var twist = controller.CurveFor("twist")!.Points;
            var lane = twist[twist.Count / 2];
            controller.Select(new Selection.Points([Ref(lane)]));
            Settle(window);
            Require(controller.BeginGesture(Ref(lane), GestureInput.Pointer), "fixture: the gesture did not begin");
            int notifies = 0, surfaces = 0;
            void Notified() => notifies++;
            void SurfaceShown() => surfaces++;
            controller.Changed += Notified;
            controller.SurfaceChanged += SurfaceShown;
            try
            {
                int calls = gate.Calls.Count;
                controller.UpdateGesture(lane.SpanMeters, lane.Ordinate + 0.05, 20);   // opens the draft; its build is held
                controller.FlushGestureFrame();
                Settle(window);
                PumpUntil(() => gate.Calls.Count > calls, "the drag's surface build");
                int n = notifies, s = surfaces;
                long panes = host.PaneRefreshes;
                controller.UpdateGesture(lane.SpanMeters, lane.Ordinate + 0.10, 21);
                controller.FlushGestureFrame();
                time.Advance(WorkbenchController.SurfaceBehindAfter);   // the frame stalls past the timer with its build running
                Settle(window);
                Require(controller.SurfaceBehind, "fixture: the frame's build is not behind after the stall");
                Require(notifies - n <= 1 && host.PaneRefreshes - panes <= 1,
                    $"a frame slower than the surface timer: {notifies - n} Notify, {host.PaneRefreshes - panes} pane refreshes (limit 1/1)");
                Require(surfaces > s, "the Updating… flip reached no surface reader (SurfaceChanged)");
            }
            finally
            {
                controller.Changed -= Notified;
                controller.SurfaceChanged -= SurfaceShown;
            }
            Pump(controller.EndGestureAsync(GestureEnd.Escape));
            gate.ReleaseUntilSettled(controller);
            Settle(window);
        }
        finally { window.Close(); }
    }

    /// <summary>A clock the check advances: timestamps move only on <see cref="Advance"/>, which fires each timer then due.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long now;
        private readonly List<ManualTimer> timers = [];

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state, now + dueTime.Ticks);
            timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            now += by.Ticks;
            foreach (var timer in timers.Where(timer => !timer.Disposed && timer.Due <= now).ToList())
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

            // The controller replaces its surface timer rather than re-arming it (IssueSurface).
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException("the surface timer is never re-armed");

            public void Dispose() => Disposed = true;
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>Holds every surface build until it is released with the real mesh (Placement.Surface).</summary>
    private sealed class GatedSurfaces
    {
        public List<(byte[] Bytes, string Basis, long Generation, CancellationToken Token, TaskCompletionSource<SurfaceView> Gate)> Calls { get; } = [];

        public Task<SurfaceView> Compute(byte[] source, string basis, long generation, CancellationToken cancellation)
        {
            var gate = new TaskCompletionSource<SurfaceView>(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls.Add((source, basis, generation, cancellation, gate));
            return gate.Task;
        }

        public SurfaceView Release(int index)
        {
            var call = Calls[index];
            var view = Placement.Surface(call.Bytes, call.Basis, call.Generation, CancellationToken.None);
            call.Gate.SetResult(view);
            return view;
        }

        /// <summary>Releases each build not yet released, as it starts, until the controller's surface has settled.</summary>
        public void ReleaseUntilSettled(WorkbenchController controller)
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            for (int released = 0; !controller.WhenSurfaceSettledAsync().IsCompleted; )
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("the surface did not settle");
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                while (released < Calls.Count && Calls[released].Gate.Task.IsCompleted) released++;
                if (released < Calls.Count) Release(released++);
                else Thread.Sleep(2);
            }
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
    }

    private sealed class TimersNeverFire : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Idle();

        private sealed class Idle : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static void PumpUntil(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("timed out waiting for " + what);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(2);
        }
    }

    // F3: a surface completion is not a broadcast. The shell's panes do not rebuild, and every reader of Surface still updates:
    // the elevation draws it, the view commands enable, the 3D placeholder and note follow it, and the settled wait resolves.
    private static void CheckSurfaceCompletion()
    {
        var gate = new GatedSurfaces();
        // The 250 ms surface-behind timer calls Notify (left for P6); a held gate would trip it, so its timers never fire here.
        using var controller = new WorkbenchController(surfaceCompute: gate.Compute, time: new TimersNeverFire());
        var host = new ShellHost(controller);
        var window = new Avalonia.Controls.Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            Pump(host.OpenExampleAsync());
            controller.Layout = ViewLayout.Four;
            controller.TargetView = CfdWorkbench.Persistence.SingleView.Side;   // Fit acts on the side elevation, which waits for the mesh
            Settle(window);
            PumpUntil(() => gate.Calls.Count > 0, "the first surface build");
            Settle(window);
            Require(controller.Surface is null && !controller.WhenSurfaceSettledAsync().IsCompleted, "fixture: the first build is held");
            var area = host.ModelView;
            var side = Need<ElevationView>(area, "SideElevation");
            var fit = Need<Avalonia.Controls.Button>(area, "NavFitButton");
            var drawing = Need<Avalonia.Controls.Control>(area, "ThreeDDrawing");
            Require(!fit.IsEnabled && drawing.IsVisible && ViewCommands.DisabledReason("view.fit", controller) is not null &&
                ViewCommands.DisabledReason("view.camera-iso", controller) is not null,
                "fixture: Fit and the 3D placeholder wait for the first mesh");
            var size = new Avalonia.PixelSize((int)side.Bounds.Width, (int)side.Bounds.Height);
            byte[] before = Pixels(side, size);
            long panes = host.PaneRefreshes;

            gate.ReleaseUntilSettled(controller);
            Settle(window);

            Require(host.PaneRefreshes == panes, $"a surface completion refreshed the panes {host.PaneRefreshes - panes} times, expected 0");
            Require(controller.Surface is not null, "the completed mesh is not shown");
            Require(fit.IsEnabled && ViewCommands.CanRun("view.fit", controller), "Fit stays disabled after the mesh landed");
            Require(ViewCommands.DisabledReason("view.camera-iso", controller) is null,
                "the 3D camera commands stay disabled after the mesh landed");
            Require(!drawing.IsVisible, "the 3D placeholder still shows after the mesh landed");
            Require(!Need<Avalonia.Controls.TextBlock>(area, "ThreeDNote").IsVisible, "the 3D note shows after a clean mesh");
            Require(!Pixels(side, size).AsSpan().SequenceEqual(before), "the side elevation does not draw the new mesh");
        }
        finally { window.Close(); }
    }

    private static byte[] Pixels(Avalonia.Controls.Control control, Avalonia.PixelSize size)
    {
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
        bitmap.Render(control);
        byte[] pixels = new byte[size.Width * size.Height * 4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { bitmap.CopyPixels(new Avalonia.PixelRect(0, 0, size.Width, size.Height), handle.AddrOfPinnedObject(), pixels.Length, size.Width * 4); }
        finally { handle.Free(); }
        return pixels;
    }

    // F3 follow-on: during a gesture a running build is not cancelled. The newest request waits (an older waiting one is
    // dropped unrun), and a build that completes is shown, so the 3D view follows a drag at the build rate.
    private static void CheckSurfaceCoalescing()
    {
        var gate = new GatedSurfaces();
        using var controller = new WorkbenchController(surfaceCompute: gate.Compute);
        Task.Run(() => controller.OpenExampleAsync()).GetAwaiter().GetResult();
        controller.SurfaceWanted = true;
        gate.ReleaseUntilSettled(controller);
        int settledCalls = gate.Calls.Count;
        var point = controller.Planform!.Leading.Points[3];
        var reference = new PointRef("leading", point.Id);
        controller.Select(new Selection.Points([reference]));
        Require(controller.BeginGesture(reference, GestureInput.Pointer), "fixture: the gesture did not start");
        for (int frame = 1; frame <= 3; frame++)
        {
            controller.UpdateGesture(point.SpanMeters, point.Ordinate + 0.002 * frame);
            controller.FlushGestureFrame();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        Require(gate.Calls.Count == settledCalls + 1, $"{gate.Calls.Count - settledCalls} builds started for three frames, expected 1 in flight");
        var running = gate.Calls[^1];
        Require(!running.Token.IsCancellationRequested, "a newer frame cancelled the build in flight");
        var shown = gate.Release(gate.Calls.Count - 1);
        PumpUntil(() => gate.Calls.Count == settledCalls + 2, "the newest request to start");
        Require(ReferenceEquals(controller.Surface, shown), "the completed build in flight is not shown");
        Require(gate.Calls[^1].Generation == controller.Draft!.Generation, "the build that started is not the newest frame's");
        Require(!controller.WhenSurfaceSettledAsync().IsCompleted, "the surface settled before the newest frame's mesh");
        gate.Release(gate.Calls.Count - 1);
        PumpUntil(() => controller.WhenSurfaceSettledAsync().IsCompleted, "the newest mesh");
        controller.EndGestureAsync(GestureEnd.Escape).GetAwaiter().GetResult();
    }

    // A new list of the same points is a new selection (a click on the selected point), so it still raises SelectionChanged.
    private static void CheckReselect(WorkbenchController controller, ShellHost host, Avalonia.Controls.Window window)
    {
        var point = controller.Planform!.Leading.Points[1];
        Select(controller, window, point);
        int raised = 0;
        controller.SelectionChanged += () => raised++;
        controller.Select(new Selection.Points([Ref(point)]));
        Settle(window);
        Require(raised == 1, $"re-selecting the same point raised SelectionChanged {raised} times, expected 1");
    }

    private static void CheckUndoDeletion(WorkbenchController controller, ShellHost host, Avalonia.Controls.Window window)
    {
        var points = controller.Planform!.Leading.Points;
        var deleted = points[points.Count / 2];
        Select(controller, window, deleted);
        var removal = controller.ApplyPointCommandAsync(new PointCommand.RemovePoint("leading", deleted.Id));
        Pump(removal);
        Settle(window);
        Require(removal.Result is CommitOutcome.Committed && controller.Planform!.Leading.Points.Count == points.Count - 1,
            $"fixture: the point was not removed: {removal.Result}, {controller.Planform!.Leading.Points.Count} of {points.Count}");
        // The removal selects a neighbour, which the undo keeps (Undo restores the curve, not the selection).
        if (controller.Selection is not Selection.Points { Items: [{ Curve: "leading" } neighbour] })
            throw new InvalidOperationException($"fixture: the removal selected {controller.Selection}, expected one leading point");
        long panes = host.PaneRefreshes;
        controller.Undo();
        Settle(window);
        // Owner decision (track G, P1): the old code raised SelectionChanged here only because reconcile rebuilt an equal list,
        // so the event is not asserted; what the shell shows is, and the panes refresh through Changed.
        var restored = controller.Planform!.Leading.Points;
        Require(restored.Count == points.Count && restored.Any(point => point.Id == deleted.Id), "undo did not restore the point");
        Require(controller.Selection is Selection.Points { Items: [var kept] } && kept == neighbour,
            $"after the undo the selection is {controller.Selection}, expected {neighbour}");
        Require(host.PaneRefreshes > panes, "the undo refreshed no pane");
        int index = restored.Single(point => point.Id == neighbour.VertexId).Index;
        string strip = Text(StatusStripTests.Strip(host), "SelectionItemText");
        Require(strip == $"LE · pt {index + 1} of {points.Count}", $"the strip shows '{strip}' after the undo");
        Require(Need<Avalonia.Controls.Border>(host.Points, $"PointRow_leading_{neighbour.VertexId}").Classes.Contains("on"),
            "the Points pane does not mark the selected point after the undo");
    }
}
