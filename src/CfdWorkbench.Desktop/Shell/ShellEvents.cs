namespace CfdWorkbench.Desktop.Shell;

public sealed record ShellEvent(
    long Sequence,
    string Name,
    string Outcome,
    double DurationMilliseconds,
    string TraceId,
    string? Code = null,
    int? Bytes = null,
    int? DroppedCount = null,
    int? ClampedCount = null,
    string? Trigger = null,
    string? Pane = null,
    string? From = null,
    string? To = null,
    string? Corner = null,
    string? ExceptionType = null,
    bool? PublicationKnown = null,
    bool? DurabilityConfirmed = null,
    bool? Retried = null,
    int? Frames = null,
    double? UpdateP95Ms = null,
    double? EstimatesP95Ms = null,
    double? RenderP95Ms = null,
    double? CommitMs = null,
    string? EditKind = null,
    string? OperationId = null,
    string? Basis = null,
    int? Stations = null,
    int? ChordSamples = null,
    string? CurveFamily = null,
    bool? ThreeDVisible = null,
    int? PointsAfter = null,
    string? ExceptionMessage = null,
    string? ClampReason = null,
    GestureFanout? Fanout = null,
    string? EstimateErrors = null);

public static class ShellEvents
{
    private static readonly object sync = new();
    private static readonly Queue<ShellEvent> ring = new(256);
    private static long sequence;
    private static string? lastName;

    /// <summary>The newest event's name, read without the lock: a crash can come from a thread that holds it.</summary>
    public static string? LastName => Volatile.Read(ref lastName);

    public static void Record(ShellEvent ev)
    {
        lock (sync)
        {
            if (ring.Count >= 256) ring.Dequeue();
            ring.Enqueue(ev);
            Volatile.Write(ref lastName, ev.Name);
        }
    }

    public static void Record(
        string name,
        string outcome,
        double durationMs,
        string traceId,
        string? code = null,
        int? bytes = null,
        int? droppedCount = null,
        int? clampedCount = null,
        string? trigger = null,
        string? pane = null,
        string? from = null,
        string? to = null,
        string? corner = null,
        string? exceptionType = null,
        bool? publicationKnown = null,
        bool? durabilityConfirmed = null,
        bool? retried = null,
        int? frames = null,
        double? updateP95Ms = null,
        double? estimatesP95Ms = null,
        double? renderP95Ms = null,
        double? commitMs = null,
        string? editKind = null,
        string? operationId = null,
        string? basis = null,
        int? stations = null,
        int? chordSamples = null,
        string? curveFamily = null,
        bool? threeDVisible = null,
        int? pointsAfter = null,
        string? exceptionMessage = null,
        string? clampReason = null,
        GestureFanout? fanout = null,
        string? estimateErrors = null)
    {
        lock (sync)
        {
            long seq = sequence++;
            Record(new ShellEvent(
                seq, name, outcome, durationMs, traceId, code, bytes, droppedCount, clampedCount,
                trigger, pane, from, to, corner, exceptionType, publicationKnown, durabilityConfirmed, retried,
                frames, updateP95Ms, estimatesP95Ms, renderP95Ms, commitMs, editKind, operationId,
                basis, stations, chordSamples, curveFamily, threeDVisible, pointsAfter, exceptionMessage, clampReason, fanout, estimateErrors));
        }
    }

    public static IReadOnlyList<ShellEvent> Read()
    {
        lock (sync)
        {
            return ring.ToArray();
        }
    }

    public static void Clear()
    {
        lock (sync)
        {
            ring.Clear();
            sequence = 0;
        }
    }
}
