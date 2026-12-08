"""Track P: plant the C6 stall probe in a scratch tree's GestureFanoutTests.cs (never committed).

usage: probe.py <tree>
Each frame of Fanout_EveryGestureFrameFansOutOnce (one controller entry call plus Settle) records its wall time, the
entry call's time, UI-thread CPU (GetThreadTimes), the GC pause and collection-count deltas, the thread-pool queue and
thread count, and the Avalonia dispatcher queue depth at its start and end. Expect prints one PROBE stall line per frame
over 250 ms (with the median wall and CPU of the gesture's other frames) and one PROBE frames line per gesture.
"""
import pathlib
import sys

path = pathlib.Path(sys.argv[1]) / "tests/CfdWorkbench.Desktop.Tests/GestureFanoutTests.cs"
text = path.read_text(encoding="utf-8")


def swap(old: str, new: str) -> None:
    global text
    assert text.count(old) == 1, f"anchor not found exactly once: {old[:60]!r}"
    text = text.replace(old, new)


swap("public static class GestureFanoutTests\n{\n", """public static class GestureFanoutTests
{
    private readonly record struct ProbeFrame(int Index, double Wall, double Entry, double Cpu, double GcPause, int Gen0, int Gen1,
        int Gen2, long TpPending0, long TpPending1, int TpThreads0, int TpThreads1, int Dq0, int Dq1);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);
    private static double ProbeCpuMs() => GetThreadTimes(GetCurrentThread(), out _, out _, out long k, out long u) ? (k + u) / 1e4 : double.NaN;
    private static System.Reflection.FieldInfo? probeQueueField;
    private static System.Reflection.PropertyInfo? probeQueueCount;
    private static System.Reflection.FieldInfo? probeQueueCountField;
    private static bool probeQueueReported;
    private static int ProbeQueueDepth()
    {
        var dispatcher = Avalonia.Threading.Dispatcher.UIThread;
        probeQueueField ??= dispatcher.GetType().GetField("_queue", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var queue = probeQueueField?.GetValue(dispatcher);
        if (queue is null) return -1;
        probeQueueCount ??= queue.GetType().GetProperty("Count", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (probeQueueCount is not null) return Convert.ToInt32(probeQueueCount.GetValue(queue));
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        probeQueueCountField ??= queue.GetType().GetFields(flags).FirstOrDefault(f => f.FieldType == typeof(int) && f.Name.Contains("count", StringComparison.OrdinalIgnoreCase));
        if (probeQueueCountField is not null) return (int)probeQueueCountField.GetValue(queue)!;
        // Avalonia 11.3's DispatcherPriorityQueue keeps every queued operation on one sequential chain from _head.
        var head = queue.GetType().GetField("_head", flags)?.GetValue(queue);
        var nextMember = typeof(Avalonia.Threading.DispatcherOperation).GetMember("SequentialNext", flags | System.Reflection.BindingFlags.Public).FirstOrDefault();
        if (nextMember is not null)
        {
            int depth = 0;
            for (var item = head; item is not null && depth < 100000; depth++)
                item = nextMember is System.Reflection.PropertyInfo prop ? prop.GetValue(item) : ((System.Reflection.FieldInfo)nextMember).GetValue(item);
            return depth;
        }
        if (!probeQueueReported) Console.WriteLine("PROBE dq-op-members " + string.Join(",", typeof(Avalonia.Threading.DispatcherOperation).GetMembers(flags | System.Reflection.BindingFlags.Public).Select(m => m.Name)));
        probeQueueReported = true;
        return -2;
    }

""")
swap("""        var failures = new List<string>();
        void Expect(string gesture, IReadOnlyList<FrameCost> frames, int notify, int panes, int modelArea)
        {
""", """        var failures = new List<string>();
        var probe = new List<ProbeFrame>();
        void Expect(string gesture, IReadOnlyList<FrameCost> frames, int notify, int panes, int modelArea)
        {
            static double Median(IEnumerable<double> values) { var a = values.Order().ToArray(); return a.Length == 0 ? double.NaN : a[a.Length / 2]; }
            Console.WriteLine(FormattableString.Invariant($"PROBE frames gesture=\\"{gesture}\\" n={probe.Count} median_wall={Median(probe.Select(p => p.Wall)):F1} max_wall={(probe.Count == 0 ? double.NaN : probe.Max(p => p.Wall)):F1}"));
            double probeMs = double.TryParse(Environment.GetEnvironmentVariable("CFD_PROBE_MS"), System.Globalization.CultureInfo.InvariantCulture, out var ms) ? ms : 250;
            foreach (var p in probe.Where(p => p.Wall > probeMs))
            {
                var others = probe.Where(o => o.Index != p.Index).ToList();
                Console.WriteLine(FormattableString.Invariant(
                    $"PROBE stall gesture=\\"{gesture}\\" frame={p.Index} wall={p.Wall:F1} entry={p.Entry:F1} base_wall={Median(others.Select(o => o.Wall)):F1} cpu={p.Cpu:F1} base_cpu={Median(others.Select(o => o.Cpu)):F1} gc_pause={p.GcPause:F1} gen0={p.Gen0} gen1={p.Gen1} gen2={p.Gen2} tp_pending={p.TpPending0}->{p.TpPending1} tp_threads={p.TpThreads0}->{p.TpThreads1} dq={p.Dq0}->{p.Dq1}"));
            }
""")
swap("""                    long panes = host.PaneRefreshes, area = host.ModelView.ViewRefreshes;
                    frame(i);
                    Settle(window);
""", """                    long panes = host.PaneRefreshes, area = host.ModelView.ViewRefreshes;
                    if (i == 0) probe.Clear();
                    int dq0 = ProbeQueueDepth(); long tp0 = ThreadPool.PendingWorkItemCount; int tt0 = ThreadPool.ThreadCount;
                    var gc0 = GC.GetTotalPauseDuration(); int c0 = GC.CollectionCount(0), c1 = GC.CollectionCount(1), c2 = GC.CollectionCount(2);
                    double cpu0 = ProbeCpuMs();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    frame(i);
                    double entry = clock.Elapsed.TotalMilliseconds;
                    Settle(window);
                    double wall = clock.Elapsed.TotalMilliseconds, cpu = ProbeCpuMs() - cpu0;
                    if (i > 0)
                        probe.Add(new(i, wall, entry, cpu, (GC.GetTotalPauseDuration() - gc0).TotalMilliseconds, GC.CollectionCount(0) - c0,
                            GC.CollectionCount(1) - c1, GC.CollectionCount(2) - c2, tp0, ThreadPool.PendingWorkItemCount, tt0, ThreadPool.ThreadCount,
                            dq0, ProbeQueueDepth()));
""")
path.write_text(text, encoding="utf-8", newline="\n")
print("probe planted in", path)
