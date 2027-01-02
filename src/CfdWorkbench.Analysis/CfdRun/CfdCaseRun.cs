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
    /// given conditions; a Retry (<paramref name="priorRun"/>) keeps the prior run's case, station, operating point, water and given settings, and
    /// is refused when the foil, the mesh or the stop limits have changed, so that the case's key is no longer the prior run's.
    /// </summary>
    public static TypedCaseModel Model(AuthoringSession session, CfdCaseKind kind, OperatingPoint op, WaterRecord water, CfdRunRecord? priorRun = null, CfdRunSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (priorRun is null) return CfdCaseModels.With(kind == CfdCaseKind.Wing ? CfdCaseModels.WingRun(session, op, water) : CfdCaseModels.Section(session, 0, op, water), settings);
        var etas = session.InspectAccepted().Authored.Assignments.Select(a => a.Eta).ToArray();
        var model = priorRun.Section is { } prior
            ? CfdCaseModels.Section(session, StationNames.Resolve(prior.Station, etas) ?? 0, priorRun.Op, priorRun.Water)
            : CfdCaseModels.WingRun(session, priorRun.Op, priorRun.Water);
        model = CfdCaseModels.With(model, priorRun.Settings);
        if (model.ComputeCaseKey() == priorRun.RunKey) return model;
        if (priorRun.Section is null)
        {
            string? recordedMesher = priorRun.Mesher ?? priorRun.ShapeDeviation?.Mesher;
            if (recordedMesher is null)
                throw new ContractError(RetryChanged, UnknownMesherRetryRefused); // COPY-2094
            if (UnstructuredWingMesher(recordedMesher) is { } oldMesher)
                throw new ContractError(RetryChanged,
                    $"This run was meshed with {CfdCaseModels.WingMesherDisplayName(oldMesher)}, and the Run area solves a 3D wing on the structured mesh only. Press Run to solve on the structured mesh, or run cfd-run run --experiment --mesher {CfdCaseModels.WingMesherFlag(oldMesher)} on the command line."); // COPY-2093
        }
        throw new ContractError(RetryChanged,
            "This run cannot be retried as it was: the foil, the mesh or the stop limits have changed since. Press Run to start a new one."); // COPY-1070
    }

    private const string UnknownMesherRetryRefused =
        "This run does not record which mesher it used, so its mesher is not known and it cannot be retried as it was. Press Run to solve on the structured mesh, or run cfd-run run --experiment --mesher gmsh (or cfmesh or snappy) on the command line."; // COPY-2094

    private static MeshGenerator? UnstructuredWingMesher(string recordedMesher) => recordedMesher switch
    {
        "gmsh" => MeshGenerator.Gmsh,
        "cfmesh" => MeshGenerator.CfMesh,
        "snappy" => MeshGenerator.SnappyHexMesh,
        _ => null
    };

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
