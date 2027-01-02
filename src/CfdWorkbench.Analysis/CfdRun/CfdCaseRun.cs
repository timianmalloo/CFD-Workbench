using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>The cases the app runs: one station's 2D section (Ruling 317), or the half wing on the structured mesh (FR-057).</summary>
public enum CfdCaseKind { Section, Wing }

/// <summary>
/// The one path a run from the app takes: the Run area's Run and Retry (FR-009) and the guided loop's CFD check (FR-038, the 2D
/// section only) build the case with <see cref="CfdCaseModels"/>, the builders <c>cfd-run run</c> calls, and run it with
/// <see cref="CfdCasePipelineService.ExecuteAsync"/> on a substrate an <see cref="ICfdRunSubstrateFactory"/> built.
/// </summary>
public static class CfdCaseRun
{
    /// <summary>The code of a Retry refused because its case can no longer be built as it was.</summary>
    public const string RetryChanged = "CFD-RETRY-CHANGED";

    /// <summary>
    /// The case of the accepted revision: a new run takes <paramref name="kind"/> (the section case is the root station) and the
    /// given conditions; a Retry (<paramref name="priorRun"/>) keeps the prior run's case, station, operating point and water, and
    /// is refused when the foil, the mesh or the stop limits have changed, so that the case's key is no longer the prior run's.
    /// </summary>
    public static TypedCaseModel Model(AuthoringSession session, CfdCaseKind kind, OperatingPoint op, WaterRecord water, CfdRunRecord? priorRun = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (priorRun is null) return kind == CfdCaseKind.Wing ? CfdCaseModels.WingRun(session, op, water) : CfdCaseModels.Section(session, 0, op, water);
        var etas = session.InspectAccepted().Authored.Assignments.Select(a => a.Eta).ToArray();
        var model = priorRun.Section is { } prior
            ? CfdCaseModels.Section(session, StationNames.Resolve(prior.Station, etas) ?? 0, priorRun.Op, priorRun.Water)
            : CfdCaseModels.WingRun(session, priorRun.Op, priorRun.Water);
        if (model.ComputeCaseKey() == priorRun.RunKey) return model;
        if (priorRun.Section is null && UnstructuredMesherOf(session, priorRun) is { } oldMesher)
            throw new ContractError(RetryChanged,
                $"This run was meshed with {CfdCaseModels.WingMesherDisplayName(oldMesher)}, and the Run area solves a 3D wing on the structured mesh only. Press Run to solve on the structured mesh, or run cfd-run run --experiment --mesher {CfdCaseModels.WingMesherFlag(oldMesher)} on the command line."); // COPY-2082
        throw new ContractError(RetryChanged,
            "This run cannot be retried as it was: the foil, the mesh or the stop limits have changed since. Press Run to start a new one."); // COPY-1070
    }

    private static MeshGenerator? UnstructuredMesherOf(AuthoringSession session, CfdRunRecord priorRun)
    {
        if (priorRun.Inputs.SurfaceHash != session.Snapshot().SurfaceHash) return null;
        foreach (var candidate in new[] { MeshGenerator.Gmsh, MeshGenerator.CfMesh, MeshGenerator.SnappyHexMesh })
        {
            var unstructured = CfdCaseModels.WingRun(session, priorRun.Op, priorRun.Water, CfdCaseModels.UnstructuredWingMesh(candidate));
            if (unstructured.ComputeCaseKey() == priorRun.RunKey || (priorRun.MeshHash is not null && unstructured.ComputeMeshHash() == priorRun.MeshHash))
                return candidate;
        }
        var legacyDefault = CfdCaseModels.Wing(session, CfdBackendKind.OpenFoamEsi, priorRun.Op, priorRun.Water);
        return legacyDefault.ComputeCaseKey() == priorRun.RunKey || (priorRun.MeshHash is not null && legacyDefault.ComputeMeshHash() == priorRun.MeshHash)
            ? MeshGenerator.SnappyHexMesh
            : null;
    }

    /// <summary>
    /// How far the mesh of the accepted wing, or of the named revision, would be from it, at the standard first cell; null when it lies on the drawing or cannot be made. The
    /// run measures again at its own settings, and that measure decides.
    /// </summary>
    public static CfdShapeDeviation? TipShape(AuthoringSession session, string? acceptedId = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if ((acceptedId is null ? session.Snapshot().Source : session.AcceptedSourceOf(acceptedId)) is not { } source) return null;
        try { return WingShapeDeviation.CanBeOff(source) ? WingShapeDeviation.Measure(source, CfdCaseModels.StructuredMesh.FirstLayerHeightMeters) : null; }
        catch (ContractError) { return null; }
    }

    /// <summary>Runs <paramref name="model"/> on <paramref name="substrate"/> against the qualified OpenFOAM build; the record is sealed
    /// in the session's ledger. A Retry carries the prior run's experiment, case index and id; a case of a Studio sweep carries its study's id
    /// and its case index (<paramref name="experimentId"/>, <paramref name="caseIndex"/>). <paramref name="progress"/> hears every
    /// state change and the solver's iterations. <paramref name="squaredTip"/> is what a person agreed to who asked for the solve of a squared tip (Ruling 436).</summary>
    public static Task<CfdPipelineOutcome> ExecuteAsync(AuthoringSession session, ICfdRunSubstrate substrate, TypedCaseModel model,
        CfdRunRecord? priorRun = null, IProgress<CfdRunProgress>? progress = null, CancellationToken ct = default, string? experimentId = null, int? caseIndex = null, SquaredTipConsent? squaredTip = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(substrate);
        return new CfdCasePipelineService(session, substrate, progress: progress).ExecuteAsync(
            model,
            BackendCapability.OpenFoamEsiV2512,
            experimentId: experimentId ?? priorRun?.ExperimentId,
            caseIndex: caseIndex ?? priorRun?.CaseIndex ?? 0,
            priorRunId: priorRun?.RunId,
            ct: ct,
            squaredTip: squaredTip);
    }
}
