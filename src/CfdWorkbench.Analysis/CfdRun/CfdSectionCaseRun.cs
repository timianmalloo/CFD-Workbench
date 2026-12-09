using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// The one path a Desktop 2D-section run takes (Ruling 317): the Run area's Run and Retry (FR-009) and the guided loop's CFD check
/// (FR-038, W6 round 3) both build the case with <see cref="CfdCaseModels.Section"/>, the builder <c>cfd-run run --section</c>
/// calls, and run it with <see cref="CfdCasePipelineService.ExecuteAsync"/> on a substrate an <see cref="ICfdRunSubstrateFactory"/>
/// built. The 3D wing case does not pass the mesh gate yet (Ruling 317), so neither caller offers it.
/// </summary>
public static class CfdSectionCaseRun
{
    /// <summary>
    /// The case of the accepted revision: a new run takes the root station and the given conditions; a Retry
    /// (<paramref name="priorRun"/>) keeps the prior run's station, operating point and water.
    /// </summary>
    public static TypedCaseModel Model(AuthoringSession session, OperatingPoint op, WaterRecord water, CfdRunRecord? priorRun = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var etas = session.InspectAccepted().Authored.Assignments.Select(a => a.Eta).ToArray();
        int station = priorRun?.Section is { } prior ? StationNames.Resolve(prior.Station, etas) ?? 0 : 0;
        return CfdCaseModels.Section(session, station, priorRun?.Op ?? op, priorRun?.Water ?? water);
    }

    /// <summary>Runs <paramref name="model"/> on <paramref name="substrate"/> against the qualified OpenFOAM build; the record is sealed
    /// in the session's ledger. A Retry carries the prior run's experiment, case index and id.</summary>
    public static Task<CfdPipelineOutcome> ExecuteAsync(AuthoringSession session, ICfdRunSubstrate substrate, TypedCaseModel model,
        CfdRunRecord? priorRun = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(substrate);
        return new CfdCasePipelineService(session, substrate).ExecuteAsync(
            model,
            BackendCapability.OpenFoamEsiV2512,
            experimentId: priorRun?.ExperimentId,
            caseIndex: priorRun?.CaseIndex ?? 0,
            priorRunId: priorRun?.RunId,
            ct: ct);
    }
}
