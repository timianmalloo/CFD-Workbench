using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

/// <summary>
/// The command line's member for a wing drag above the checked Reynolds range (Ruling 425). It stands beside the checked members,
/// which stay empty, and holds its code and its words, so the pair is never printed alone.
/// </summary>
internal static class FlaggedDragOutput
{
    /// <summary>One lookup for all points of a document. Null for a run inside the checked range, without strips, or without its source.</summary>
    internal static Func<string?, object?> For(AuthoringSession session)
    {
        var runs = session.ReadRuns().Runs.Where(stored => stored.Integrity == RunIntegrity.Intact)
            .GroupBy(stored => stored.Run.RunId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Last().Run, StringComparer.Ordinal);
        return runId => runId is not null && runs.TryGetValue(runId, out AnalysisRun? run) && session.AcceptedSourceOf(run.Inputs.AcceptedId) is { } source
            ? Member(run.Op.Speed / DisciplinePresets.KnotsToMps, WingSpeedDrag.Of(run, source)) : null;
    }

    /// <summary>The words for a run on a wing whose arch turns between two strips. Null for every other run.</summary>
    internal static Func<string?, string?> ShapeOf(AuthoringSession session)
    {
        var runs = session.ReadRuns().Runs.Where(stored => stored.Integrity == RunIntegrity.Intact)
            .GroupBy(stored => stored.Run.RunId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Last().Run, StringComparer.Ordinal);
        return runId => runId is not null && runs.TryGetValue(runId, out AnalysisRun? run) && run.Strips.Count > 0 && session.AcceptedSourceOf(run.Inputs.AcceptedId) is { } source &&
            CfdWorkbench.Analysis.WingDesign.WingShapeSteps.ArchTurn(source, run.Settings.SpanSpacing, run.Settings.NSpanPerHalf) is { } bend ? Labels.LatticeStep(bend.Channel, bend.SpanMm) : null;
    }

    private static object? Member(double knots, WingSpeedDrag drag) => drag switch
    {
        WingSpeedDrag.Flagged { Drag: var flagged } => new
        {
            code = flagged.FlagCodes, dragNcrit2N = (double?)flagged.DragNcrit2N, dragNcrit4N = (double?)flagged.DragNcrit4N,
            highestReynolds = flagged.HighestReynolds, stripsAboveLimit = (int?)flagged.StripsAboveLimit,
            text = Labels.FlaggedWingDrag(knots, flagged), basis = (string?)Labels.FlaggedDragBasis
        },
        WingSpeedDrag.None { Reason: WingSpeedDrag.AboveBoundCode } none => new
        {
            code = none.Reason, dragNcrit2N = (double?)null, dragNcrit4N = (double?)null,
            highestReynolds = none.HighestReynolds, stripsAboveLimit = (int?)null,
            text = Labels.NoDragAboveBound(knots, none.HighestReynolds), basis = (string?)null
        },
        _ => null
    };
}
