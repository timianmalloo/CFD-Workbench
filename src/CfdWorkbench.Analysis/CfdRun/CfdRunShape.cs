using System.Collections.Concurrent;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>Whether an old 3D run's tip deviation is already known, waiting on off-thread measurement, or failed for that run.</summary>
public enum CfdRunShapeState { Known, Pending, Failed }

/// <summary>Non-blocking tip-deviation lookup for a run.</summary>
public readonly record struct CfdRunShapeLookup(
    CfdShapeDeviation? Shape,
    bool ComputedAfter,
    CfdRunShapeState State = CfdRunShapeState.Known,
    string? FailureReason = null);

/// <summary>Mesh-and-surface identity under which an old 3D run's computed tip deviation is kept once per mesh.</summary>
public readonly record struct CfdRunShapeKey(string MeshHash, string SurfaceHash);

/// <summary>
/// The deviation of a run's meshed wall from the drawn wing (FR-200): the recorded one, or for a run saved before the field the one computed now,
/// where the run's mesh hash names a mesh whose wall today's mesher still makes. Nothing computed is stored in the project file; computed values
/// are kept in memory by <see cref="CfdRunShapeKey"/> so each mesh is measured once, one measurement at a time across the whole program.
/// </summary>
public static class CfdRunShape
{
    private sealed class InFlightMeasurement
    {
        public CancellationTokenSource Stop { get; } = new();
        public TaskCompletionSource<CfdShapeDeviation?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Waiters = 1;
        public bool Done;
    }

    private static readonly ConcurrentDictionary<CfdRunShapeKey, CfdShapeDeviation?> computed = new();
    private static readonly SemaphoreSlim measureGate = new(1, 1);
    private static readonly object inFlightSync = new();
    private static readonly Dictionary<CfdRunShapeKey, InFlightMeasurement> inFlight = new();
    private static int computeCount;

    /// <summary>How many times tip deviation computation ran in this process, for tests.</summary>
    internal static int ComputeCount => Volatile.Read(ref computeCount);

    /// <summary>Optional test observer invoked on the thread performing a tip-deviation computation.</summary>
    internal static Action<CfdRunShapeKey>? OnComputeStarted { get; set; }

    /// <summary>Optional test seam replacing the computation inside the shared single-flight queue.</summary>
    internal static Func<CfdRunRecord, byte[], CancellationToken, CfdShapeDeviation?>? ComputeOverride { get; set; }

    /// <summary>Clears cached computed values between tests.</summary>
    internal static void ForgetComputed() => computed.Clear();

    /// <summary>A 3D wing run that was solved, wholly or in part: a 2D section has no tip, and of a run that ended at its mesh nothing is said that begins with Solved.</summary>
    public static bool Applies(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Section is null && run.Events.Any(e => e.State == CfdRunState.Solving);
    }

    /// <summary>The cache key for a run's mesh and surface identity, or null when the run has no mesh hash.</summary>
    public static CfdRunShapeKey? KeyOf(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.MeshHash is { } meshHash ? new CfdRunShapeKey(meshHash, run.Inputs.SurfaceHash) : null;
    }

    /// <summary>The one tip-shape label for a run across Run details, queue rows, Results picker rows, and provenance.</summary>
    public static string? ShapeLabel(CfdRunRecord run, CfdRunShapeLookup lookup, bool includeKnown = true) =>
        !Applies(run) ? null : lookup.State switch
        {
            CfdRunShapeState.Pending => WingShapeCopy.Measuring,
            CfdRunShapeState.Failed => lookup.FailureReason ?? WingShapeCopy.ComparisonFailed(),
            _ => includeKnown ? WingShapeCopy.Line(lookup.Shape, lookup.ComputedAfter) : null
        };

    /// <summary>Appends the pending or failed tip-shape label to a status, row, or provenance line.</summary>
    public static string WithShapeStatus(string text, CfdRunRecord run, CfdRunShapeLookup lookup) =>
        ShapeLabel(run, lookup, includeKnown: false) is { } status ? $"{text} · {status}" : text;

    /// <summary>
    /// Non-blocking lookup safe on the UI thread: returns the recorded deviation, the cached computed deviation,
    /// <see cref="CfdRunShapeState.Pending"/> when measurement is still needed off-thread, or known-null when not applicable or the revision is absent.
    /// </summary>
    public static CfdRunShapeLookup KnownOf(CfdRunRecord run, AuthoringSession? session)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.ShapeDeviation is { } recorded) return new(recorded, ComputedAfter: false, CfdRunShapeState.Known);
        if (session is null || run.MeshHash is not { } meshHash || !Applies(run)) return new(null, ComputedAfter: false, CfdRunShapeState.Known);
        // The revision first: a project that does not hold it says so, whatever another open project gave.
        if (session.AcceptedSourceOf(run.Inputs.AcceptedId) is null) return new(null, ComputedAfter: false, CfdRunShapeState.Known);
        if (computed.TryGetValue(new CfdRunShapeKey(meshHash, run.Inputs.SurfaceHash), out var known))
            return new(known, ComputedAfter: known is not null, CfdRunShapeState.Known);
        return new(null, ComputedAfter: false, CfdRunShapeState.Pending);
    }

    internal static CfdRunShapeLookup LookupOf(CfdRunRecord run, AuthoringSession? session)
    {
        var (shape, computedAfter) = Of(run, session);
        return new(shape, computedAfter, CfdRunShapeState.Known);
    }

    /// <summary>The deviation, null when it is not recorded and cannot be computed, and whether it was computed after the run.</summary>
    public static (CfdShapeDeviation? Shape, bool ComputedAfter) Of(CfdRunRecord run, AuthoringSession? session)
    {
        ArgumentNullException.ThrowIfNull(run);
        var known = KnownOf(run, session);
        if (known.State == CfdRunShapeState.Known) return (known.Shape, known.ComputedAfter);
        if (session?.AcceptedSourceOf(run.Inputs.AcceptedId) is not { } source) return (null, false);
        try
        {
            var shape = MeasureAndCache(run, source);
            return (shape, shape is not null);
        }
        catch (ContractError) { return (null, false); }
    }

    /// <summary>Synchronous single-flight measurement through the shared process-wide queue.</summary>
    public static CfdShapeDeviation? MeasureAndCache(CfdRunRecord run, byte[] source, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(source);
        if (TryShortCircuit(run, out var immediate, out var key)) return immediate;
        cancellation.ThrowIfCancellationRequested();
        var (entry, owner, hit, known) = JoinOrCreate(key);
        if (hit) return known;
        if (owner) RunInFlight(key, run, source, entry, asyncGate: false);
        return WaitForEntryAsync(entry, cancellation).GetAwaiter().GetResult();
    }

    /// <summary>Async single-flight measurement through the shared process-wide queue: one measurement at a time, waited for if already in flight.</summary>
    public static Task<CfdShapeDeviation?> MeasureAsync(CfdRunRecord run, byte[] source, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(source);
        if (TryShortCircuit(run, out var immediate, out var key)) return Task.FromResult(immediate);
        cancellation.ThrowIfCancellationRequested();
        var (entry, owner, hit, known) = JoinOrCreate(key);
        if (hit) return Task.FromResult(known);
        if (owner) _ = Task.Run(() => RunInFlightAsync(key, run, source, entry));
        return WaitForEntryAsync(entry, cancellation);
    }

    private static bool TryShortCircuit(CfdRunRecord run, out CfdShapeDeviation? result, out CfdRunShapeKey key)
    {
        if (run.ShapeDeviation is { } recorded) { result = recorded; key = default; return true; }
        if (run.MeshHash is not { } meshHash || !Applies(run)) { result = null; key = default; return true; }
        key = new CfdRunShapeKey(meshHash, run.Inputs.SurfaceHash);
        return computed.TryGetValue(key, out result);
    }

    private static (InFlightMeasurement Entry, bool Owner, bool Hit, CfdShapeDeviation? Known) JoinOrCreate(CfdRunShapeKey key)
    {
        lock (inFlightSync)
        {
            if (computed.TryGetValue(key, out var known))
                return (null!, false, true, known);
            if (inFlight.TryGetValue(key, out var existing) && !existing.Stop.IsCancellationRequested)
            {
                existing.Waiters++;
                return (existing, false, false, null);
            }
            var created = new InFlightMeasurement();
            inFlight[key] = created;
            return (created, true, false, null);
        }
    }

    private static async Task<CfdShapeDeviation?> WaitForEntryAsync(InFlightMeasurement entry, CancellationToken cancellation)
    {
        int released = 0;
        void ReleaseWaiter()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            lock (inFlightSync)
            {
                if (!entry.Done && --entry.Waiters == 0)
                    entry.Stop.Cancel();
            }
        }

        using var reg = cancellation.Register(ReleaseWaiter);
        try
        {
            return await entry.Completion.Task.WaitAsync(cancellation).ConfigureAwait(false);
        }
        finally
        {
            ReleaseWaiter();
        }
    }

    private static async Task RunInFlightAsync(CfdRunShapeKey key, CfdRunRecord run, byte[] source, InFlightMeasurement entry)
    {
        bool acquired = false;
        try
        {
            await measureGate.WaitAsync(entry.Stop.Token).ConfigureAwait(false);
            acquired = true;
            ExecuteUnderGate(key, run, source, entry);
        }
        catch (OperationCanceledException) when (entry.Stop.IsCancellationRequested)
        {
            entry.Completion.TrySetCanceled();
        }
        catch (Exception error)
        {
            entry.Completion.TrySetException(error);
        }
        finally
        {
            FinishEntry(key, entry, acquired);
        }
    }

    private static void RunInFlight(CfdRunShapeKey key, CfdRunRecord run, byte[] source, InFlightMeasurement entry, bool asyncGate)
    {
        bool acquired = false;
        try
        {
            measureGate.Wait(entry.Stop.Token);
            acquired = true;
            ExecuteUnderGate(key, run, source, entry);
        }
        catch (OperationCanceledException) when (entry.Stop.IsCancellationRequested)
        {
            entry.Completion.TrySetCanceled();
        }
        catch (Exception error)
        {
            entry.Completion.TrySetException(error);
        }
        finally
        {
            FinishEntry(key, entry, acquired);
        }
    }

    private static void ExecuteUnderGate(CfdRunShapeKey key, CfdRunRecord run, byte[] source, InFlightMeasurement entry)
    {
        if (computed.TryGetValue(key, out var known))
        {
            entry.Completion.TrySetResult(known);
            return;
        }
        entry.Stop.Token.ThrowIfCancellationRequested();
        var shape = ComputeCore(run, source, key, entry.Stop.Token);
        entry.Stop.Token.ThrowIfCancellationRequested();
        entry.Completion.TrySetResult(computed.GetOrAdd(key, shape));
    }

    private static void FinishEntry(CfdRunShapeKey key, InFlightMeasurement entry, bool acquired)
    {
        lock (inFlightSync)
        {
            entry.Done = true;
            if (inFlight.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
                inFlight.Remove(key);
            entry.Stop.Dispose();
        }
        if (acquired) measureGate.Release();
    }

    private static CfdShapeDeviation? ComputeCore(CfdRunRecord run, byte[] source, CfdRunShapeKey key, CancellationToken cancellation)
    {
        Interlocked.Increment(ref computeCount);
        OnComputeStarted?.Invoke(key);
        if (ComputeOverride is { } stub) return stub(run, source, cancellation);
        var model = CfdCaseModels.WingOf(run, source, cancellation);
        cancellation.ThrowIfCancellationRequested();
        // A study's settings, another mesher and an older one give another hash, and then the wall is not known.
        int revision = Enumerable.Range(1, StructuredWingMesh.Revision).LastOrDefault(r => model.MeshHashAt(r) == run.MeshHash);
        if (revision == 0) return null;
        var shape = WingShapeDeviation.Measure(source, model.EffectiveMesh.FirstLayerHeightMeters, cancellation: cancellation);
        return StructuredWingMesh.WallStandsFor(revision, shape.TipAdapted) ? shape with { MesherRevision = revision } : null;
    }
}
