using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// The post-solve y+ gate of a resumed run (FR-071). A resume skips the mesh step, so it has no <see cref="MeshMetrics"/>; the mesh is
/// the prior run's (the hash is checked), so its quality failures stand and only the y+ failures are judged again, by the gate's own
/// thresholds, on the y+ the resumed solve harvested.
/// </summary>
internal static class CfdResumeGate
{
    // The measures MeshGateEvaluator's stationary y+ block can fail; every other failure belongs to the mesh.
    private static readonly HashSet<string> YPlusMeasures = new(StringComparer.Ordinal) { "YPlusP95", "YPlusMax" };

    /// <summary>
    /// The prior run's gate with its y+ part judged again on <paramref name="yPlusP95"/> and <paramref name="yPlusMax"/>. A branch that
    /// cannot be judged from a record (wall-function needs the layer-point count the record does not hold) returns the prior gate marked
    /// <see cref="MeshGateResult.IsScreenOnly"/>, so it never earns the Converged label.
    /// </summary>
    // simplify: wall-resolved only, as the 3D wing and section cases are; upgrade trigger: a wall-function resume path, which needs the
    // mesh metrics persisted with the record (FR-071's first proposal).
    public static MeshGateResult Rejudge(MeshGateResult prior, MeshGateOptions options, double yPlusP95, double yPlusMax, string? basis)
    {
        if (options.WallTreatment != WallTreatmentKind.WallResolved) return prior with { IsScreenOnly = true };
        // Only the y+ failures are read from this probe; its other fields are never used.
        var probe = new MeshMetrics(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, null, null, 0, 0, 0, 0, 0, [], null, yPlusP95, yPlusMax, null,
            YPlusP95Basis: basis);
        var judged = MeshGateEvaluator.EvaluateMeshGate(probe, options);
        var yPlusFailures = judged.Failures.Where(f => YPlusMeasures.Contains(f.Measure)).ToList();
        var failures = prior.Failures.Where(f => !YPlusMeasures.Contains(f.Measure)).Concat(yPlusFailures).ToList();
        return prior with
        {
            Passed = failures.Count == 0,
            YPlusP95 = yPlusP95,
            YPlusMax = yPlusMax,
            YPlusP95Basis = basis,
            IsScreenOnly = judged.IsScreenOnly,
            Failures = failures
        };
    }
}
