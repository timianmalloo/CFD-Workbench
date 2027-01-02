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
/// are kept in memory by <see cref="CfdRunShapeKey"/> so each mesh is measured once.
/// </summary>
public static class CfdRunShape
{
    private static readonly ConcurrentDictionary<CfdRunShapeKey, CfdShapeDeviation?> computed = new();
    private static int computeCount;

    /// <summary>How many times tip deviation computation ran in this process, for tests.</summary>
    internal static int ComputeCount => Volatile.Read(ref computeCount);

    /// <summary>Optional test observer invoked on the thread performing a tip-deviation computation.</summary>
    internal static Action<CfdRunShapeKey>? OnComputeStarted { get; set; }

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

    /// <summary>
    /// Computes the deviation for an old 3D run off the UI thread and caches it under its mesh-and-surface identity.
    /// Cancelled calls leave nothing in the cache; errors propagate so the caller can isolate failure to that run.
    /// </summary>
    public static CfdShapeDeviation? MeasureAndCache(CfdRunRecord run, byte[] source, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(source);
        if (run.ShapeDeviation is { } recorded) return recorded;
        if (run.MeshHash is not { } meshHash || !Applies(run)) return null;
        var key = new CfdRunShapeKey(meshHash, run.Inputs.SurfaceHash);
        if (computed.TryGetValue(key, out var known)) return known;
        cancellation.ThrowIfCancellationRequested();
        var shape = ComputeCore(run, source, key, cancellation);
        cancellation.ThrowIfCancellationRequested();
        return computed.GetOrAdd(key, shape);
    }

    /// <summary>Stores a completed off-thread measurement under its mesh-and-surface identity.</summary>
    public static void Remember(CfdRunShapeKey key, CfdShapeDeviation? shape) => computed[key] = shape;

    private static CfdShapeDeviation? ComputeCore(CfdRunRecord run, byte[] source, CfdRunShapeKey key, CancellationToken cancellation)
    {
        Interlocked.Increment(ref computeCount);
        OnComputeStarted?.Invoke(key);
        var model = CfdCaseModels.WingOf(run, source, cancellation);
        cancellation.ThrowIfCancellationRequested();
        // A study's settings, another mesher and an older one give another hash, and then the wall is not known.
        int revision = Enumerable.Range(1, StructuredWingMesh.Revision).LastOrDefault(r => model.MeshHashAt(r) == run.MeshHash);
        if (revision == 0) return null;
        var shape = WingShapeDeviation.Measure(source, model.EffectiveMesh.FirstLayerHeightMeters, cancellation: cancellation);
        return StructuredWingMesh.WallStandsFor(revision, shape.TipAdapted) ? shape with { MesherRevision = revision } : null;
    }
}
