using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.CfdRun;

/// <summary>
/// The whole question that off-UI old-run tip measurement answers (FR-366, following <c>StudioVerdictQuestion</c>):
/// the open project session and the ordered identity of its CFD runs. Each result carries the question it was worked out for,
/// and a surface applies a result only while that question still stands and the area is still effectively visible.
/// </summary>
internal sealed record CfdRunShapeQuestion(AuthoringSession Session, string RunsFingerprint)
{
    public static CfdRunShapeQuestion Of(AuthoringSession session, IReadOnlyList<StoredCfdRun> runs)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(runs);
        string fingerprint = string.Join('|', runs.Select(r => $"{r.Run.RunId}:{r.Run.MeshHash ?? ""}:{r.Run.Inputs.SurfaceHash}"));
        return new(session, fingerprint);
    }
}

/// <summary>
/// Handle to a <see cref="CfdRunShapeWork"/> batch: supports polling <see cref="IsCompleted"/> and <c>await</c>,
/// while guarding against a synchronous wait on <see cref="Dispatcher.UIThread"/> that would deadlock because completion posts back to the dispatcher.
/// </summary>
internal readonly struct TipShapeWorkHandle(Task task)
{
    private Task Pending => task ?? Task.CompletedTask;

    public bool IsCompleted => Pending.IsCompleted;

    public void Wait()
    {
        GuardNotBlockingUiThread(Pending);
        Pending.GetAwaiter().GetResult();
    }

    public Awaiter GetAwaiter() => new(Pending);

    private static void GuardNotBlockingUiThread(Task pending)
    {
        if (!pending.IsCompleted && Dispatcher.UIThread.CheckAccess())
            throw new InvalidOperationException("Cannot synchronously wait on TipShapeWork from the UI thread; batch completion posts to Dispatcher.UIThread.");
    }

    internal readonly struct Awaiter(Task task) : ICriticalNotifyCompletion
    {
        public bool IsCompleted => task.IsCompleted;
        public void OnCompleted(Action continuation) => task.GetAwaiter().OnCompleted(continuation);
        public void UnsafeOnCompleted(Action continuation) => task.GetAwaiter().UnsafeOnCompleted(continuation);
        public void GetResult()
        {
            GuardNotBlockingUiThread(task);
            task.GetAwaiter().GetResult();
        }
    }
}

/// <summary>
/// Coordinates off-UI tip-deviation updates for one view (Run or Results) through <see cref="CfdRunShape.MeasureAsync"/>'s
/// shared process-wide single-flight queue, dropping stale results and logging failures only after verifying the question still stands.
/// </summary>
internal sealed class CfdRunShapeWork
{
    private sealed record PendingItem(CfdRunShapeKey Key, CfdRunRecord Run, byte[] Source);

    private sealed record ShapeRun(CfdRunShapeQuestion Question, CancellationTokenSource Stop)
    {
        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private ShapeRun? activeRun;
    private CfdRunShapeQuestion? questionNow;
    private readonly Dictionary<CfdRunShapeKey, string> failed = new();

    internal bool IsWorking => activeRun is not null;
    internal TipShapeWorkHandle WorkTask => new(activeRun?.Ended.Task ?? Task.CompletedTask);

    public CfdRunShapeQuestion? Prepare(AuthoringSession? session, IReadOnlyList<StoredCfdRun> runs)
    {
        var question = session is not null ? CfdRunShapeQuestion.Of(session, runs) : null;
        if (question is null)
        {
            Forget();
            return null;
        }
        if (questionNow != question)
        {
            Stop();
            failed.Clear();
            questionNow = question;
        }
        return question;
    }

    public CfdRunShapeLookup Lookup(CfdRunRecord run, AuthoringSession? session)
    {
        var known = CfdRunShape.KnownOf(run, session);
        if (known.State != CfdRunShapeState.Pending) return known;
        if (CfdRunShape.KeyOf(run) is { } key && failed.TryGetValue(key, out var reason))
            return new(null, ComputedAfter: false, CfdRunShapeState.Failed, reason);
        return known;
    }

    public void StartFor(
        Control view,
        WorkbenchController controller,
        string auditArea,
        CfdRunShapeQuestion? question,
        IReadOnlyList<StoredCfdRun> runs,
        string? preferredRunId,
        Action<CfdRunShapeKey> onItemReady)
    {
        if (question is null || !view.IsEffectivelyVisible)
        {
            Forget();
            return;
        }

        if (questionNow != question)
        {
            Stop();
            failed.Clear();
            questionNow = question;
        }

        var items = CollectPending(question.Session, runs, preferredRunId);
        if (items.Count == 0)
        {
            Stop();
            return;
        }

        if (activeRun is { } running && running.Question == question)
            return;

        Stop();
        var session = question.Session;
        var run = activeRun = new ShapeRun(question, new CancellationTokenSource());
        _ = RunAsync(
            run,
            items,
            isStillOpen: () => view.IsEffectivelyVisible && controller.Inspection is not null && ReferenceEquals(controller.ActiveSession, session),
            onItemReady,
            recordAudit: detail => controller.RecordAudit(auditArea, "cfd.tip_shape", "failed", WorkbenchAuditLogStore.ScrubSensitiveText(detail), persistInProjectSession: false));
    }

    public void Stop()
    {
        if (activeRun is not { } run) return;
        activeRun = null;
        try { run.Stop.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public void Forget()
    {
        Stop();
        questionNow = null;
        failed.Clear();
    }

    private List<PendingItem> CollectPending(AuthoringSession session, IReadOnlyList<StoredCfdRun> runs, string? preferredRunId)
    {
        var seen = new HashSet<CfdRunShapeKey>();
        var items = new List<PendingItem>();

        void TryAdd(StoredCfdRun stored)
        {
            var run = stored.Run;
            if (CfdRunShape.KeyOf(run) is not { } key) return;
            if (seen.Contains(key) || failed.ContainsKey(key)) return;
            if (CfdRunShape.KnownOf(run, session).State != CfdRunShapeState.Pending) return;
            if (session.AcceptedSourceOf(run.Inputs.AcceptedId) is not { } source) return;
            seen.Add(key);
            items.Add(new PendingItem(key, run, source));
        }

        if (!string.IsNullOrEmpty(preferredRunId))
        {
            for (int i = 0; i < runs.Count; i++)
            {
                if (string.Equals(runs[i].Run.RunId, preferredRunId, StringComparison.Ordinal))
                {
                    TryAdd(runs[i]);
                    break;
                }
            }
        }

        for (int i = 0; i < runs.Count; i++)
            TryAdd(runs[i]);

        return items;
    }

    private async Task RunAsync(
        ShapeRun run,
        IReadOnlyList<PendingItem> items,
        Func<bool> isStillOpen,
        Action<CfdRunShapeKey> onItemReady,
        Action<string>? recordAudit)
    {
        var stop = run.Stop.Token;
        try
        {
            foreach (var item in items)
            {
                if (stop.IsCancellationRequested) return;

                string? failureReason = null;
                string? auditDetail = null;
                try
                {
                    await CfdRunShape.MeasureAsync(item.Run, item.Source, stop).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception error)
                {
                    auditDetail = $"{error.GetType().Name}: {error.Message}";
                    failureReason = WingShapeCopy.ComparisonFailed((error as ContractError)?.Reason);
                }

                bool keepGoing = await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (stop.IsCancellationRequested || !ReferenceEquals(activeRun, run) || questionNow != run.Question || !isStillOpen())
                        return false;

                    if (failureReason is null)
                    {
                        failed.Remove(item.Key);
                    }
                    else
                    {
                        recordAudit?.Invoke(auditDetail!);
                        failed[item.Key] = failureReason;
                    }

                    onItemReady(item.Key);
                    return true;
                }, DispatcherPriority.Normal);

                if (!keepGoing) return;
            }
        }
        finally
        {
            void Finish()
            {
                if (ReferenceEquals(activeRun, run))
                    activeRun = null;
                run.Ended.TrySetResult();
                run.Stop.Dispose();
            }

            if (Dispatcher.UIThread.CheckAccess())
                Finish();
            else
                Dispatcher.UIThread.Post(Finish, DispatcherPriority.Normal);
        }
    }
}
