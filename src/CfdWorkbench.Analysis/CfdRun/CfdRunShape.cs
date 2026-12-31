using System.Collections.Concurrent;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// The deviation of a run's meshed wall from the drawn wing (FR-200): the recorded one, or for a run saved before the field the one computed now,
/// where the run's mesh hash names a mesh whose wall today's mesher still makes. Nothing computed is stored.
/// </summary>
public static class CfdRunShape
{
    private static readonly ConcurrentDictionary<(string MeshHash, string SurfaceHash), CfdShapeDeviation?> computed = new();

    /// <summary>A 3D wing run that got as far as a mesh: a 2D section has no tip, and a run that ended before its mesh solved nothing.</summary>
    public static bool Applies(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Section is null && run.Events.Any(e => e.State == CfdRunState.MeshGate || e.State == CfdRunState.Solving);
    }

    /// <summary>The deviation, null when it is not recorded and cannot be computed, and whether it was computed after the run.</summary>
    public static (CfdShapeDeviation? Shape, bool ComputedAfter) Of(CfdRunRecord run, AuthoringSession? session)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.ShapeDeviation is { } recorded) return (recorded, false);
        if (session is null || run.MeshHash is not { } meshHash || !Applies(run)) return (null, false);
        if (!computed.TryGetValue((meshHash, run.Inputs.SurfaceHash), out var shape))
        {
            // A session that no longer holds the revision answers null and is asked again: another project may hold it.
            if (session.AcceptedSourceOf(run.Inputs.AcceptedId) is not { } source) return (null, false);
            shape = computed.GetOrAdd((meshHash, run.Inputs.SurfaceHash), Compute(run, source));
        }
        return (shape, shape is not null);
    }

    private static CfdShapeDeviation? Compute(CfdRunRecord run, byte[] source)
    {
        try
        {
            using var own = new AuthoringSession();
            own.Open(source, Guid.NewGuid().ToString("D"), true);
            var model = CfdCaseModels.WingRun(own, run.Op, run.Water);
            // A study's settings, another mesher and an older one give another hash, and then the wall is not known.
            int revision = Enumerable.Range(1, StructuredWingMesh.Revision).LastOrDefault(r => model.MeshHashAt(r) == run.MeshHash);
            if (revision == 0) return null;
            var shape = WingShapeDeviation.Measure(source, model.EffectiveMesh.FirstLayerHeightMeters);
            return StructuredWingMesh.WallStandsFor(revision, shape.TipAdapted) ? shape with { MesherRevision = revision } : null;
        }
        catch (ContractError) { return null; }
    }
}
