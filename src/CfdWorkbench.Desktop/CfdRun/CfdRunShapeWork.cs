using Avalonia.Threading;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Desktop.CfdRun;

/// <summary>
/// The whole question that off-UI old-run tip measurement answers (FR-366, following <c>StudioVerdictQuestion</c>):
/// the open project session and the ordered identity of its CFD runs. Each result carries the question it was worked out for,
/// and a surface applies a result only while that question still stands and the area is still open.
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
/// Runs old-3D-run tip-deviation measurements off the UI thread for one view (Run or Results), following the question/cancellation
/// pattern of <c>StudioWorkspaceView.Verdict.cs</c>:
/// - Same question already running keeps going (two openings in a row do not restart or duplicate work).
/// - Newer question, another project, deleted run, or closed area cancels the older run and drops any late result.
/// - Each distinct pending mesh is measured once and remembered in <see cref="CfdRunShape"/> under its mesh-and-surface identity.
/// - A failure of one run is recorded at that run's mesh for the current question and never stops measuring other runs.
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

    /// <summary>The measurement function; checks replace it with a gated or failing stub, as with <c>StudioWorkspaceView.WorkVerdict</c>.</summary>
    internal Func<CfdRunRecord, byte[], CancellationToken, CfdShapeDeviation?> WorkShape { get; set; } = CfdRunShape.MeasureAndCache;

    /// <summary>True while off-UI tip measurement is running for the current question.</summary>
    internal bool IsWorking => activeRun is not null;

    /// <summary>Ends when the current off-UI run finishes or is cancelled; completed when idle.</summary>
    internal Task WorkTask => activeRun?.Ended.Task ?? Task.CompletedTask;

    /// <summary>Sets the current question before synchronous projection so failures from an older question never bleed through.</summary>
    public void PrepareQuestion(CfdRunShapeQuestion? question)
    {
        if (question is null)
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
    }

    /// <summary>Non-blocking lookup for the current question: known now, failed for this question, or pending off-UI measurement.</summary>
    public CfdRunShapeLookup Lookup(CfdRunRecord run, AuthoringSession? session)
    {
        var known = CfdRunShape.KnownOf(run, session);
        if (known.State != CfdRunShapeState.Pending) return known;
        if (CfdRunShape.KeyOf(run) is { } key && failed.TryGetValue(key, out var reason))
            return new(null, ComputedAfter: false, CfdRunShapeState.Failed, reason);
        return known;
    }

    /// <summary>
    /// Starts or keeps off-UI tip measurement for <paramref name="question"/> when <paramref name="areaOpen"/> is true.
    /// Measures each distinct pending mesh once (prioritizing <paramref name="preferredRunId"/> first) and invokes
    /// <paramref name="onItemReady"/> on the UI thread for each finished or failed mesh while the question still stands.
    /// </summary>
    public void StartIfPending(
        CfdRunShapeQuestion? question,
        IReadOnlyList<StoredCfdRun> runs,
        string? preferredRunId,
        bool areaOpen,
        Func<bool> isStillOpen,
        Action<CfdRunShapeKey> onItemReady,
        Action<string>? recordAudit = null)
    {
        if (question is null || !areaOpen)
        {
            Forget();
            return;
        }

        PrepareQuestion(question);

        var items = CollectPending(question.Session, runs, preferredRunId);
        if (items.Count == 0)
        {
            Stop();
            return;
        }

        if (activeRun is { } running && running.Question == question)
            return;

        Stop();
        var run = activeRun = new ShapeRun(question, new CancellationTokenSource());
        _ = RunAsync(run, items, isStillOpen, onItemReady, recordAudit);
    }

    /// <summary>Cancels any in-flight run without forgetting the current question.</summary>
    public void Stop()
    {
        if (activeRun is not { } run) return;
        activeRun = null;
        try { run.Stop.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>Cancels any in-flight run and clears the current question and per-question failures (closed area or switched project).</summary>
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
        var measure = WorkShape;
        try
        {
            foreach (var item in items)
            {
                if (stop.IsCancellationRequested) return;

                CfdShapeDeviation? shape = null;
                string? failureReason = null;
                bool succeeded = false;
                try
                {
                    shape = await Task.Run(() => measure(item.Run, item.Source, stop), stop).ConfigureAwait(false);
                    succeeded = true;
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception error)
                {
                    recordAudit?.Invoke($"{error.GetType().Name}: {error.Message}");
                    failureReason = WingShapeCopy.ComparisonFailed((error as ContractError)?.Reason);
                }

                bool keepGoing = await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (stop.IsCancellationRequested || !ReferenceEquals(activeRun, run) || questionNow != run.Question || !isStillOpen())
                        return false;

                    if (succeeded)
                    {
                        CfdRunShape.Remember(item.Key, shape);
                        failed.Remove(item.Key);
                    }
                    else
                    {
                        failed[item.Key] = failureReason!;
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
