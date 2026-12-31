using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Core;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>CN r3e: where the section drag is missing, no drag, no L/D and no chart point is made from the induced drag alone.</summary>
internal static class ResultsDragTests
{
    internal static void Run() => Check("ResultsDrag_MissingSectionDrag_IsNotAssessedAndNeverTheInducedPart", NotAssessed);

    private static void NotAssessed()
    {
        using AuthoringSession session = FlaggedDragTests.Opened();
        var method = new ProductWingMethod(Settings.Default with { NSpanPerHalf = 8, NChord = 2 });
        var water = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
        var preview = SweepSchedule.BuildCartesian(session, method, SweepRecords.TierVlmStrip, SweepSchedule.ParseSpeeds("12, 16, 20", SweepSpeedUnit.Knots),
            SweepSchedule.ParseAngles("2"), water, 0.5);
        var service = new SweepService(session, method);
        service.RunAsync(service.Queue(preview, "drag").Id, CancellationToken.None).GetAwaiter().GetResult();
        AnalysisRun fast = session.ReadRuns().Runs.Select(r => r.Run).MaxBy(r => r.Op.Speed)!;
        Equal(true, Loads.InducedDrag(fast).Value is > 0 && Loads.WingDrag(fast, 4).Value is null, "20 kn has an induced drag and no section drag");

        ResultsWorkspaceModel model = ResultsService.ProjectWorkspace(session);
        UnifiedResultSample[] samples = [.. model.Samples.OrderBy(s => s.SpeedMs)];
        Equal(true, samples[1] is { Cd: > 0, DragNotAssessed: null }, "16 kn has a drag");
        Equal(null, samples[2].Cd, "20 kn: no cd");
        Equal("Not assessed: a part of the wing has no section drag, because Re is outside the polar's range", samples[2].DragNotAssessed, "20 kn: the reason");
        Equal(null, model.SmallMultiples.MaxBy(t => t.SpeedMs)!.Cd, "20 kn: no cd in the tile");

        var units = UnitPreferences.ScientificLegacy(Units.Metric);
        var fromLedger = ResultsPerformanceChartBuilder.BuildForSession(session, ResultsPerformanceChartBuilder.TierLocal, units);
        var fromSamples = ResultsPerformanceChartBuilder.BuildFromUnifiedSamples(samples, ResultsPerformanceChartBuilder.TierLocal, fast.Reference.SRef, water, units);
        var fromSweep = SweepProjection.Project(session, session.ReadExperiments().Single(), method).Chart(SweepCurveMetric.LiftAndDrag, SweepXAxis.Speed, units);
        foreach ((string name, SweepChartData chart) in new[] { ("Results, ledger", fromLedger), ("Results, samples", fromSamples), ("sweep", fromSweep) })
        {
            SweepCurveSeries lift = chart.Series[0], drag = chart.Series[1];
            Equal(3, lift.PrimarySegments.Sum(s => s.Points.Count), name + ": three lifts");
            Equal(2, drag.PrimarySegments.Sum(s => s.Points.Count), name + ": two drags, none made from the induced part");
            Equal(1, drag.Gaps.Count, name + ": the missing drag is a gap of the drag");
            SweepGapMarker gap = drag.Gaps[0];
            Equal(true, gap.CaseIndex == 2 && gap.Reason.Length > 0, name + ": the third point is a named gap");
            Equal(true, chart.DragNote?.EndsWith(gap.Reason, StringComparison.Ordinal), name + ": the chart's note gives the reason");
            Equal(null, chart.TableRows.MaxBy(r => r.SpeedMetersPerSecond)!.LdWingNcrit4, name + ": no L/D");
        }
        // The gap in the middle: the drag line stops before it and starts again after it.
        UnifiedResultSample[] middle = [samples[0], samples[1] with { Cd = null, DragNotAssessed = samples[2].DragNotAssessed }, samples[2] with { Cd = samples[0].Cd, DragNotAssessed = null }];
        var broken = ResultsPerformanceChartBuilder.BuildFromUnifiedSamples(middle, ResultsPerformanceChartBuilder.TierLocal, fast.Reference.SRef, water, units);
        Equal("3", string.Join(",", broken.Series[0].PrimarySegments.Select(s => s.Points.Count)), "the lift is one line of three points");
        Equal("1,1", string.Join(",", broken.Series[1].PrimarySegments.Select(s => s.Points.Count)), "the drag is two pieces, and no line goes through the missing one");

        Equal(samples[2].DragNotAssessed, fromLedger.Series[1].Gaps.Single().Reason, "the Results chart says Not assessed, with the reason");
        Equal(samples[2].DragNotAssessed, fromSamples.Series[1].Gaps.Single().Reason, "and so does the one made from samples");
    }
}
