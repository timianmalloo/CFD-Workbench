"""Track U: add the D10 wait-state sampler, the lock and render regions and the D11 controls to a scratch tree that already
carries track P's probe (docs/proof/track-p-stall-held/probe.py). Never committed.

usage: uprobe.py <tree>
- AuthoringSession.cs: every `lock (sync)` becomes a timed Monitor.Enter (UProbeLock), summed per thread.
- PlanCanvas.cs: UProbeRender.Armed makes the next Render sleep 400 ms (the render control).
- GestureFanoutTests.cs: a Highest-priority sampler reads the UI thread's ThreadState/WaitReason every 5 ms while a frame
  is past 250 ms; Settle's RunJobs time is the render region; CFD_U_CONTROL=lock|sleep|spin|gc|render plants one stall in
  frame 3 of the first gesture. Each PROBE stall line gains the U fields.
"""
import pathlib
import sys

tree = pathlib.Path(sys.argv[1])


def edit(rel: str, swaps: list[tuple[str, str]], count_ok: bool = False) -> None:
    path = tree / rel
    text = path.read_text(encoding="utf-8")
    for old, new in swaps:
        n = text.count(old)
        assert n >= 1 if count_ok else n == 1, f"{rel}: anchor count {n}: {old[:60]!r}"
        text = text.replace(old, new)
    path.write_text(text, encoding="utf-8", newline="\n")
    print("planted", rel)


session = "src/CfdWorkbench.Core/AuthoringSession.cs"
text = (tree / session).read_text(encoding="utf-8")
lock_sites = text.count("lock (sync)")
edit(session, [("lock (sync)", "using (UProbeLock.Acquire(sync))")], count_ok=True)
with open(tree / session, "a", encoding="utf-8", newline="\n") as handle:
    handle.write("""
public static class UProbeLock
{
    [ThreadStatic] public static double WaitMs;
    public static volatile object? LastSync;
    public readonly struct Held(object gate) : IDisposable { public void Dispose() => System.Threading.Monitor.Exit(gate); }
    public static Held Acquire(object gate)
    {
        LastSync = gate;
        if (!System.Threading.Monitor.TryEnter(gate))
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            System.Threading.Monitor.Enter(gate);
            WaitMs += System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }
        return new Held(gate);
    }
}
""")
print("lock sites", lock_sites)

edit("src/CfdWorkbench.Desktop/PlanCanvas.cs", [("""    public override void Render(DrawingContext context)
    {
        base.Render(context);
        RenderBannerBounds = null;""", """    public override void Render(DrawingContext context)
    {
        if (UProbeRender.Armed) { UProbeRender.Armed = false; UProbeRender.Fired++; System.Threading.Thread.Sleep(400); }
        base.Render(context);
        RenderBannerBounds = null;""")])
with open(tree / "src/CfdWorkbench.Desktop/PlanCanvas.cs", "a", encoding="utf-8", newline="\n") as handle:
    handle.write("\npublic static class UProbeRender { public static volatile bool Armed; public static int Fired; }\n")

edit("tests/CfdWorkbench.Desktop.Tests/GestureFanoutTests.cs", [
    ("public static class GestureFanoutTests\n{\n", """public static class GestureFanoutTests
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private static readonly string? uControl = Environment.GetEnvironmentVariable("CFD_U_CONTROL");
    private static int uUiTid, uGestureNo;
    private static long uFrameStart;
    private static double uRunJobsMs, uLayoutMs;
    private static Thread? uSampler;
    private static readonly System.Collections.Concurrent.ConcurrentQueue<(long Start, double At, string State)> uSamples = new();
    private static readonly Dictionary<int, string> uExtra = new();
    private static void USettle(Avalonia.Controls.Window window)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            window.UpdateLayout();
            uRunJobsMs += System.Diagnostics.Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
            uLayoutMs += System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
        }
    }
    private static string USampleState()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        foreach (System.Diagnostics.ProcessThread thread in process.Threads)
            if (thread.Id == uUiTid)
                return thread.ThreadState == System.Diagnostics.ThreadState.Wait ? "Wait." + thread.WaitReason : thread.ThreadState.ToString();
        return "missing";
    }
    private static void USample()
    {
        while (true)
        {
            long start = Volatile.Read(ref uFrameStart);
            if (start == 0 || System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds < 250) { Thread.Sleep(1); continue; }
            double at = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            string state = USampleState();
            if (Volatile.Read(ref uFrameStart) == start) uSamples.Enqueue((start, at, state));
            long next = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 200;
            while (System.Diagnostics.Stopwatch.GetTimestamp() < next && Volatile.Read(ref uFrameStart) == start) Thread.SpinWait(50);
        }
    }
    private static string UExtraLine(long start, double lockMs, long contention)
    {
        var mine = new List<(double At, string State)>();
        int n = uSamples.Count;
        for (int k = 0; k < n && uSamples.TryDequeue(out var s); k++) if (s.Start == start) mine.Add((s.At, s.State));
        string states = mine.Count == 0 ? "none" : string.Join(",", mine.GroupBy(s => s.State).OrderByDescending(g => g.Count()).Select(g => $"{g.Key}:{g.Count()}"));
        string span = mine.Count == 0 ? "na" : FormattableString.Invariant($"{mine[0].At:F0}-{mine[^1].At:F0}");
        return FormattableString.Invariant($"lock_wait={lockMs:F1} lock_cont={contention} runjobs={uRunJobsMs:F1} layout={uLayoutMs:F1} samples={mine.Count} span={span} states={states} control={uControl ?? "none"} render_fired={CfdWorkbench.Desktop.UProbeRender.Fired}");
    }
    private static void UControlBefore(int i)
    {
        if (uGestureNo != 1 || i != 3) return;
        if (uControl == "lock")
        {
            var gate = CfdWorkbench.Core.UProbeLock.LastSync ?? throw new InvalidOperationException("UCONTROL lock: no sync seen yet");
            using var held = new ManualResetEventSlim();
            new Thread(() => { lock (gate) { held.Set(); Thread.Sleep(400); } }) { IsBackground = true }.Start();
            held.Wait();
            Console.WriteLine("UCONTROL lock held");
        }
        else if (uControl == "spin")
        {
            long until = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency * 3 / 5;
            for (int c = 0; c < Environment.ProcessorCount; c++)
                new Thread(() => { while (System.Diagnostics.Stopwatch.GetTimestamp() < until) Thread.SpinWait(100); })
                    { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
            Console.WriteLine("UCONTROL spin started " + Environment.ProcessorCount);
        }
    }
    private static void UControlInside(int i)
    {
        if (uGestureNo != 1) return;
        if (uControl == "render" && i >= 3 && CfdWorkbench.Desktop.UProbeRender.Fired == 0) CfdWorkbench.Desktop.UProbeRender.Armed = true;
        if (i != 3) return;
        if (uControl == "sleep") Thread.Sleep(400);
        else if (uControl == "gc")
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 400) GC.Collect(2, GCCollectionMode.Forced, blocking: true);
        }
    }
"""),
    ("""                    double cpu0 = ProbeCpuMs();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    frame(i);
                    double entry = clock.Elapsed.TotalMilliseconds;
                    Settle(window);
                    double wall = clock.Elapsed.TotalMilliseconds, cpu = ProbeCpuMs() - cpu0;
""", """                    if (i == 0)
                    {
                        uGestureNo++;
                        uExtra.Clear();
                        uUiTid = (int)GetCurrentThreadId();
                        if (uSampler is null) { uSampler = new Thread(USample) { IsBackground = true, Priority = ThreadPriority.Highest }; uSampler.Start(); }
                    }
                    UControlBefore(i);
                    double ulock0 = CfdWorkbench.Core.UProbeLock.WaitMs; long ucont0 = Monitor.LockContentionCount;
                    uRunJobsMs = 0; uLayoutMs = 0;
                    double cpu0 = ProbeCpuMs();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    long ustart = System.Diagnostics.Stopwatch.GetTimestamp();
                    Volatile.Write(ref uFrameStart, ustart);
                    UControlInside(i);
                    frame(i);
                    double entry = clock.Elapsed.TotalMilliseconds;
                    USettle(window);
                    double wall = clock.Elapsed.TotalMilliseconds, cpu = ProbeCpuMs() - cpu0;
                    Volatile.Write(ref uFrameStart, 0L);
                    uExtra[i] = UExtraLine(ustart, CfdWorkbench.Core.UProbeLock.WaitMs - ulock0, Monitor.LockContentionCount - ucont0);
"""),
    ("dq={p.Dq0}->{p.Dq1}\"));", "dq={p.Dq0}->{p.Dq1} {UX(p.Index)}\"));"),
    ("    private static void UControlBefore(int i)\n",
     "    private static string UX(int index) => uExtra.TryGetValue(index, out var line) ? line : \"u=none\";\n"
     "    private static void UControlBefore(int i)\n"),
])
