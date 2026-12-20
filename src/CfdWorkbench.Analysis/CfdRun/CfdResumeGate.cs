using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// Resume integrity gate and post-solve y+ re-judging for a resumed run (FR-071, FR-122).
/// Verifies <see cref="MeshGateEvaluator.CurrentEvaluatorVersion"/> and the deterministic BLAKE3 digest of
/// <c>constant/polyMesh</c> on disk before resuming, so a resumed run can never inherit a stale gate or an altered mesh.
/// </summary>
internal static class CfdResumeGate
{
    /// <summary>Refusal code when <c>constant/polyMesh</c> is missing, unreadable, unrecorded, or altered on disk (FR-122).</summary>
    public const string PolyMeshMismatchCode = "CFD-RESUME-POLYMESH-MISMATCH";

    /// <summary>Refusal code when the prior run's mesh gate is missing or from a different <see cref="MeshGateEvaluator"/> version (FR-122).</summary>
    public const string GateVersionMismatchCode = "CFD-RESUME-GATE-VERSION";

    // The measures MeshGateEvaluator's stationary y+ block can fail; every other failure belongs to the mesh.
    private static readonly HashSet<string> YPlusMeasures = new(StringComparer.Ordinal) { "YPlusP95", "YPlusMax" };

    /// <summary>
    /// Computes a deterministic 64-hex BLAKE3 digest over every file under <c>constant/polyMesh</c> (sorted by
    /// forward-slash relative path, folding each relative path and per-file BLAKE3 digest). Returns <c>null</c> when
    /// <c>constant/polyMesh</c> is absent, empty, or unreadable. Uses <c>FileShare.Read | FileShare.Delete</c> (READER-SHARE).
    /// </summary>
    public static string? ComputePolyMeshHash(string caseDirectory)
    {
        if (string.IsNullOrWhiteSpace(caseDirectory)) return null;
        string polyMeshDir = Path.Combine(caseDirectory, "constant", "polyMesh");
        if (!Directory.Exists(polyMeshDir)) return null;

        try
        {
            var entries = Directory.EnumerateFiles(polyMeshDir, "*", SearchOption.AllDirectories)
                .Select(fullPath => (Relative: Path.GetRelativePath(polyMeshDir, fullPath).Replace('\\', '/'), FullPath: fullPath))
                .OrderBy(e => e.Relative, StringComparer.Ordinal)
                .ToList();

            if (entries.Count == 0) return null;

            using var manifest = global::Blake3.Hasher.New();
            var buffer = new byte[65_536];
            foreach (var (relative, fullPath) in entries)
            {
                string fileDigest = ComputeFileBlake3Streaming(fullPath, buffer);
                manifest.Update(Encoding.UTF8.GetBytes(relative));
                manifest.Update("\0"u8);
                manifest.Update(Encoding.ASCII.GetBytes(fileDigest));
                manifest.Update("\n"u8);
            }
            return manifest.Finalize().ToString();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Verifies FR-122 resume prerequisites: the prior run's mesh gate matches <see cref="MeshGateEvaluator.CurrentEvaluatorVersion"/>
    /// and (for OpenFOAM) <c>constant/polyMesh</c> on disk matches the checkpoint's recorded digest.
    /// </summary>
    public static (bool Valid, string? FailureCode, string? FailureReason) VerifyResumePrerequisites(
        CfdRunRecord priorRun,
        string caseDirectory,
        CfdBackendKind backend)
    {
        ArgumentNullException.ThrowIfNull(priorRun);

        if (priorRun.MeshGate is not { } gate)
        {
            return (false, GateVersionMismatchCode,
                "The prior run has no mesh gate record; run the case again.");
        }
        if (gate.EvaluatorVersion != MeshGateEvaluator.CurrentEvaluatorVersion)
        {
            return (false, GateVersionMismatchCode,
                $"The prior run's mesh gate was judged by MeshGateEvaluator version {gate.EvaluatorVersion}, which does not match current version {MeshGateEvaluator.CurrentEvaluatorVersion}; run the case again.");
        }

        if (backend == CfdBackendKind.OpenFoamEsi)
        {
            string? expectedPolyMeshHash = priorRun.Checkpoint?.PolyMeshHash;
            if (string.IsNullOrWhiteSpace(expectedPolyMeshHash))
            {
                return (false, PolyMeshMismatchCode,
                    "The checkpoint does not record a constant/polyMesh digest; run the case again.");
            }
            string? observedPolyMeshHash = ComputePolyMeshHash(caseDirectory);
            if (observedPolyMeshHash is null)
            {
                return (false, PolyMeshMismatchCode,
                    "constant/polyMesh is missing, empty, or unreadable on disk; run the case again.");
            }
            if (!string.Equals(observedPolyMeshHash, expectedPolyMeshHash, StringComparison.Ordinal))
            {
                return (false, PolyMeshMismatchCode,
                    "constant/polyMesh on disk does not match the checkpoint digest; run the case again.");
            }
        }

        return (true, null, null);
    }

    /// <summary>
    /// The prior run's gate with its y+ part judged again on <paramref name="yPlusP95"/> and <paramref name="yPlusMax"/>. A branch that
    /// cannot be judged from a record (wall-function needs the layer-point count the record does not hold) returns the prior gate marked
    /// <see cref="MeshGateResult.IsScreenOnly"/>, so it never earns the Converged label.
    /// </summary>
    // simplify: WallResolved and SpaldingAllYPlus both rejudge on (YPlusP95, YPlusMax); upgrade trigger: a high-Re log-layer WallFunction
    // resume path, which needs WallFunctionLayerPoints persisted with the record (FR-071's first proposal).
    public static MeshGateResult Rejudge(MeshGateResult prior, MeshGateOptions options, double yPlusP95, double yPlusMax, string? basis)
    {
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(options);
        if (prior.EvaluatorVersion != MeshGateEvaluator.CurrentEvaluatorVersion)
        {
            throw new ContractError(
                GateVersionMismatchCode,
                $"Cannot rejudge mesh gate from evaluator version {prior.EvaluatorVersion}; current version is {MeshGateEvaluator.CurrentEvaluatorVersion}.");
        }
        if (options.WallTreatment is not (WallTreatmentKind.WallResolved or WallTreatmentKind.SpaldingAllYPlus)) return prior with { IsScreenOnly = true };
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
            Failures = failures,
            EvaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion
        };
    }

    private static string ComputeFileBlake3Streaming(string path, byte[] buffer)
    {
        using var hasher = global::Blake3.Hasher.New();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            hasher.Update(buffer.AsSpan(0, read));
        return hasher.Finalize().ToString();
    }
}
