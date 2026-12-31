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
        return model.ComputeCaseKey() == priorRun.RunKey
            ? model
            : throw new ContractError(RetryChanged,
                "This run cannot be retried as it was: the foil, the mesh or the stop limits have changed since. Press Run to start a new one."); // COPY-1070
    }

    /// <summary>
    /// How far the mesh of the accepted wing would be from it, at the standard first cell; null when it lies on the drawing or cannot be made. The
    /// run measures again at its own settings, and that measure decides.
    /// </summary>
    public static CfdShapeDeviation? TipShape(AuthoringSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        byte[] source = session.Snapshot().Source;
        try { return WingShapeDeviation.CanBeOff(source) ? WingShapeDeviation.Measure(source, CfdCaseModels.StructuredMesh.FirstLayerHeightMeters) : null; }
        catch (ContractError) { return null; }
    }

    /// <summary>Whether a person already asked for the squared tip in a case of this study: a sweep that goes on keeps the consent it was started with.</summary>
    public static bool StudyAccepted(AuthoringSession session, string? studyId)
    {
        ArgumentNullException.ThrowIfNull(session);
        return studyId is not null && session.ReadCfdLedger().Runs.Any(r => r.Run.ExperimentId == studyId && WingShapeRule.Accepted(r.Run));
    }

    /// <summary>Runs <paramref name="model"/> on <paramref name="substrate"/> against the qualified OpenFOAM build; the record is sealed
    /// in the session's ledger. A Retry carries the prior run's experiment, case index and id; a case of a Studio sweep carries its study's id
    /// and its case index (<paramref name="experimentId"/>, <paramref name="caseIndex"/>). <paramref name="progress"/> hears every
    /// state change and the solver's iterations. <paramref name="acceptSquaredTip"/> only when a person asked for the solve of a squared tip (Ruling 436).</summary>
    public static Task<CfdPipelineOutcome> ExecuteAsync(AuthoringSession session, ICfdRunSubstrate substrate, TypedCaseModel model,
        CfdRunRecord? priorRun = null, IProgress<CfdRunProgress>? progress = null, CancellationToken ct = default, string? experimentId = null, int? caseIndex = null, bool acceptSquaredTip = false)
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
            acceptSquaredTip: acceptSquaredTip);
    }
}
