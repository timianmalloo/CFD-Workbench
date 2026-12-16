using System.Globalization;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Desktop.Sweeps;
using CfdWorkbench.Tests.Shared;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// W2-S S-b in the window, over stub solves: the plotted values with exact parity and P5 held when they differ (item 16), the CFD-backed
/// revision compare (item 28), one-line receipts, a revisable answer that leaves earlier results out of date, and the run's lineage in a
/// tooltip (item 30). The rules themselves are checked pure in the Analysis harness (StudioCompareGateTests).
/// </summary>
internal static partial class StudioSolveTests
{
    internal static void RunSbStudio()
    {
        DesktopChecks.Check("StudioTable_PlottedValues_ExactParityWithThePressurePlot_P5HeldWhenTheTableDiffers", CheckPlottedParity);
        DesktopChecks.Check("StudioCompare_TwoRevisions_ConvergedCfdOnOneChart_UnsolvedRevisionAGapWithItsReason", CheckRevisionCompare);
        DesktopChecks.Check("StudioReceipts_OneLineUnder36Px_EnterShowsWhole_AnswerRevisable_EarlierResultsOutOfDate_LineageInTooltip", CheckReceiptsAndRevise);
        DesktopChecks.Check("StudioSidePane_OneChartAtATime_AfterRunSweepAndFlowResult_EachOptionItsOwnEmptyNote", CheckSidePaneOneChart);
        DesktopChecks.Check("StudioSidePane_DesignerPick_NeverTakenByArrivingData_UntilTheNextRunStarts", CheckSidePanePick);
    }

    /// <summary>The example foil solved once over a stub, its flow shown and the pressure plot drawn.</summary>
    private static string SolveOnce(WorkbenchController controller, StudioWorkspaceView studio, Action<Func<bool>> pump, string root)
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) };
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Confirm(studio, Answer).Succeeded, "the solve starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        var plot = studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!;
        pump(() => plot.Model is not null);
        return controller.ReadCfdLedger().Runs[^1].Run.RunId;
    }

    private static void CheckPlottedParity() => With((controller, studio, pump, root) =>
    {
        SolveOnce(controller, studio, pump, root);
        var plot = studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!;
        void Parity(string when)
        {
            var drawn = StudioTableTwin.Of(plot.Model!);
            var shown = studio.ShownPlottedRows();
            Require(shown.TryGetValue(drawn.Id, out var rows), $"{when}: the table holds the pressure plot ({string.Join(", ", shown.Keys)})");
            var differ = StudioTableTwin.Mismatches(drawn, rows!);
            Require(differ.Count == 0 && rows!.Count == drawn.Rows.Count && rows.Count > 0, $"{when}: exact parity: {string.Join("; ", differ.Take(3))}");
            Require(studio.PlotParityMismatches().Count == 0, $"{when}: the window's own check agrees");
            Console.WriteLine($"OBSERVED parity {when}: {rows!.Count} table rows = {drawn.Rows.Count} plotted values; first '{rows[0].Series} {rows[0].X} {rows[0].Y}', last '{rows[^1].Series} {rows[^1].X} {rows[^1].Y}'");
        }
        Parity("as the plot first shows");
        // The local section arrives later and the slice moves: the table follows the plot each time.
        pump(() => plot.LegendText.Length > 0);
        Parity("after the local section");
        studio.Viewport.SliceEta = 0.5;
        pump(() => true);
        Parity("after the slice moved");
        Require(Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Met, "with parity and a grounded verdict, P5 is met: " + Summary(studio, StudioProofGateIds.P5));

        // A table that differs from its plot by one digit holds P5, and says why.
        var block = studio.FindControl<StackPanel>("TablePlottedRows")!.Children.OfType<SelectableTextBlock>().Single(t => (string?)t.Tag == plot.Model!.Id);
        string text = block.Text!;
        int tab = text.IndexOf('\t', text.IndexOf('\t') + 1);
        block.Text = text[..(tab + 1)] + "9" + text[(tab + 1)..];
        Require(studio.PlotParityMismatches().Count > 0, "the changed digit is found");
        Require(Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Clarifying && Summary(studio, StudioProofGateIds.P5) == StudioGateCopy.P5TableDiffers,
            "P5 is held while the table differs: " + Summary(studio, StudioProofGateIds.P5));
    });

    private static void CheckRevisionCompare() => With((controller, studio, pump, root) =>
    {
        string labelA = $"r{controller.CurrentRevisionOrdinal}";
        string runA = SolveOnce(controller, studio, pump, root);
        Require(Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg")).Succeeded, "the foil is edited");
        string labelB = $"r{controller.CurrentRevisionOrdinal}";
        Require(labelA != labelB, $"two revisions ({labelA}, {labelB})");

        var compared = Wait(studio.ExecuteCommandAsync($"/compare {labelA} {labelB}"));
        Require(compared.Succeeded && compared.RequestedLens == "Table", "the compare opens the table: " + compared.ReceiptLine);
        pump(() => true);
        Require(studio.FindControl<Border>("TableRevisionCompareCard")!.IsVisible, "the CFD compare is shown");
        var chart = studio.FindControl<PerformanceCurveChart>("RevisionCompareChart")!.ChartData!;
        Require(chart.Series.Count == 2 && chart.Series[0].Label == labelA && chart.Series[1].Label == labelB, "both revisions on one chart, one scale");
        var drawnA = chart.Series[0].PrimarySegments.SelectMany(s => s.Points).ToArray();
        var run = controller.ReadCfdLedger().Runs.Single(r => r.Run.RunId == runA).Run;
        Require(drawnA.Length == 1 && Math.Abs(drawnA[0].X - 15) < 1e-9 && Math.Abs(drawnA[0].Y - run.ResidualSummary!.ClWindowMean / run.ResidualSummary.CdWindowMean) < 1e-12,
            $"{labelA} draws its converged run's L/D at 15 kn");
        Require(chart.Series[1].PrimarySegments.Count == 0 && chart.Series[1].Gaps.Single().Reason == StudioStudyCopy.GapNotRun,
            $"{labelB}, never solved, is a gap with its reason and no number");
        var rows = studio.FindControl<StackPanel>("TableRevisionCompareRows")!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
        Require(rows.Any(t => t.StartsWith("Cl ", StringComparison.Ordinal)) && rows.Any(t => t == StudioTableTwin.NoResult + StudioStudyCopy.GapNotRun),
            "the rows give the values and the gap: " + string.Join(" | ", rows));
        Require(studio.ShownPlottedRows().ContainsKey("revision-compare") && studio.PlotParityMismatches().Count == 0, "the compare's plotted values are in the table, exactly");
        Require(rows.All(t => StudioNarrativeBuilder.IsCopyClean(t, out _)), "the copy is clean");
    });

    private static void CheckReceiptsAndRevise() => With((controller, studio, pump, root) =>
    {
        string runId = SolveOnce(controller, studio, pump, root);
        foreach (string id in new[] { StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
            Require(Gate(studio, id) == StudioProofStatus.Met, $"{id} met after the solve: {Summary(studio, id)}");

        // UX-STU-4: the proof indicator is focusable and its tooltip carries the run's nine-field lineage.
        var proof = studio.FindControl<TextBlock>("ProofSummaryText")!;
        string tip = ToolTip.GetTip(proof) as string ?? "";
        Require(proof.Focusable && tip.Contains("Run " + runId[..8], StringComparison.Ordinal) && tip.Contains("Turbulence model ", StringComparison.Ordinal),
            "the lineage is in the indicator's tooltip: " + tip);
        Require(AutomationProperties.GetHelpText(proof) == tip, "and read by assistive technology");

        // UX-STU-1: every receipt is one line, at most 36 px, until opened.
        var stream = studio.FindControl<StackPanel>("StreamItemsPanel")!;
        studio.UpdateLayout();
        var receiptRows = stream.GetLogicalDescendants().OfType<Grid>().Where(g => g.Classes.Contains("studio-receipt-row")).ToArray();
        Require(receiptRows.Length > 0 && receiptRows.All(g => g.Bounds.Height is > 0 and <= 36),
            "receipts are one line: " + string.Join(", ", receiptRows.Select(g => g.Bounds.Height.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))));
        var first = stream.GetLogicalDescendants().OfType<Border>().First(b => b.Classes.Contains("studio-receipt"));
        string entryId = (string)first.Tag!;
        first.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });   // settle-only: Enter toggles the receipt open in the handler, no commit
        var opened = stream.GetLogicalDescendants().OfType<Border>().First(b => (string?)b.Tag == entryId);
        Require(opened.GetLogicalDescendants().OfType<TextBlock>().First().TextWrapping == TextWrapping.Wrap, "Enter shows the receipt whole");

        // UX-STU-3: an answered question's row can be revised; the results before the revision read out of date.
        Require(Wait(studio.ExecuteCommandAsync("/grill")).Succeeded && studio.UxState == StudioUxState.Grilling && studio.Stage1OptionCount > 0,
            $"a brief question is open ({studio.UxState}, {studio.Stage1OptionCount} options)");
        Wait(studio.ExecuteCommandAsync("1"));
        var answered = studio.StreamEntries.Last(e => e.AnsweredQuestionId is not null);
        var revise = stream.GetLogicalDescendants().OfType<Button>().Last(b => (b.Content as string) == StudioCopy.ReviseAction);
        revise.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: the revise is synchronous in the handler
        pump(() => true);
        Require(studio.StreamEntries[^1].Kind == StudioGateRules.RevisedAnswerTurnKind && studio.UxState == StudioUxState.Grilling,
            $"the question is open again ({studio.StreamEntries[^1].Kind}, {studio.UxState})");
        Require(studio.StreamEntries[^1].CommandOrPrompt == StudioCopy.ReviseCommand(answered.CommandOrPrompt), "the stream names the answer revised");
        foreach (string id in new[] { StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
            Require(Gate(studio, id) == StudioProofStatus.OutOfDate, $"{id} is out of date after the revision: {Summary(studio, id)}");
        Require(controller.ActiveSession.ReadStudioSession()!.Turns[^1].Kind == StudioGateRules.RevisedAnswerTurnKind, "the revision is recorded as a turn");
    });

    private static string Summary(StudioWorkspaceView studio, string id) => studio.LatestProofState?.Gates.Single(g => g.GateId == id).Summary ?? "";

    // ---------------------------------------------------------------- Ruling 350 B: the side pane shows one chart at a time

    /// <summary>The side pane's three charts.</summary>
    private static Control[] SidePaneCharts(StudioWorkspaceView studio) =>
        [studio.FindControl<StudioLiveCurvesView>("LiveCurves")!, studio.FindControl<PerformanceCurveChart>("SweepCurveChart")!,
            studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!];

    /// <summary>A designer's pick in the side pane's selector: the handler shows the chart before it returns, no commit.</summary>
    private static void Pick(StudioWorkspaceView studio, string button) => studio.FindControl<ToggleButton>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>The selector reads back the chart shown, and exactly that chart's group is shown.</summary>
    private static void RequireOneGroup(StudioWorkspaceView studio, string when)
    {
        (string Group, string Button, SidePaneChart Chart)[] parts =
        [
            ("SidePaneRunCurvesGroup", "SidePaneRunCurvesButton", SidePaneChart.RunCurves),
            ("SidePaneSpeedCurveGroup", "SidePaneSpeedCurveButton", SidePaneChart.SpeedCurve),
            ("SidePanePressureGroup", "SidePanePressureButton", SidePaneChart.Pressure),
        ];
        foreach (var (group, button, chart) in parts)
        {
            bool shown = studio.ShownSidePaneChart == chart;
            Require(studio.FindControl<StackPanel>(group)!.IsVisible == shown && studio.FindControl<ToggleButton>(button)!.IsChecked == shown,
                $"{when}: {group} {(shown ? "shown and checked" : "hidden and unchecked")} ({studio.ShownSidePaneChart})");
        }
    }

    private static void CheckSidePaneOneChart() => With((controller, studio, pump, root) =>
    {
        // Before any run each option shows its own empty note.
        Pick(studio, "SidePaneSpeedCurveButton");
        var speedNone = studio.FindControl<TextBlock>("SweepCurveEmptyText")!;
        Require(speedNone.IsEffectivelyVisible && speedNone.Text == StudioCopy.SpeedCurveNone, $"the speed curve says it has none yet: '{speedNone.Text}'");
        Pick(studio, "SidePanePressureButton");
        var cpState = studio.FindControl<TextBlock>("SectionCpStateText")!;
        Require(cpState.IsEffectivelyVisible && cpState.Text == StudioWorkspaceView.SectionCpNoFlow, $"the pressure chart says it waits for a flow: '{cpState.Text}'");
        Pick(studio, "SidePaneRunCurvesButton");
        var runNone = studio.FindControl<TextBlock>("LiveCurvesEmptyText")!;
        Require(runNone.IsEffectivelyVisible && runNone.Text == StudioWorkspaceView.LiveCurvesNoRun, $"the run curves say no run yet: '{runNone.Text}'");
        RequireOneGroup(studio, "before a run");
        foreach (string line in new[] { StudioCopy.SidePaneRunCurves, StudioCopy.SidePaneSpeedCurve, StudioCopy.SidePanePressure, StudioCopy.SpeedCurveNone, StudioCopy.PlottedScope })
            Require(StudioNarrativeBuilder.IsCopyClean(line, out string? bad), $"the copy is clean ({bad}): {line}");

        // A sweep, then a run with its flow result: the pane still shows at most one chart.
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.FlowRunsRoot = root;
        controller.CfdSubstrateFactory = new FolderPerRunFactory(root, halfSpan);
        Require(Confirm(studio, Answer, "/solve sweep --speeds 15,20 --angle 3deg").Succeeded, "the sweep starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        SolveOnce(controller, studio, pump, root);
        Require(studio.FindControl<PerformanceCurveChart>("SweepCurveChart")!.ChartData is not null && studio.FindControl<StudioLiveCurvesView>("LiveCurves")!.IsVisible
            && studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!.Model is not null, "a run, a sweep and a flow result each gave the pane a chart");
        int shown = SidePaneCharts(studio).Count(c => c.IsEffectivelyVisible);
        Require(shown <= 1, $"one chart at a time: {shown} charts shown ({studio.ShownSidePaneChart})");
        RequireOneGroup(studio, "after a run, a sweep and a flow result");

        // The three options fit the pane's token width, side by side, each label whole.
        var pane = studio.FindControl<Border>("FlowSidePane")!;
        pump(() => pane.Bounds.Width > 0);
        foreach (string name in new[] { "SidePaneRunCurvesButton", "SidePaneSpeedCurveButton", "SidePanePressureButton" })
        {
            var button = studio.FindControl<ToggleButton>(name)!;
            var label = (TextBlock)button.Content!;
            Require(button.Bounds.Width > 0 && button.Bounds.Width <= pane.Bounds.Width / 3 && label.Bounds.Width <= button.Bounds.Width
                && label.TextLayout.TextLines.All(l => l.WidthIncludingTrailingWhitespace <= label.Bounds.Width + 0.5),
                $"{label.Text} fits its third of the {pane.Bounds.Width:0} px pane ({button.Bounds.Width:0.0} px)");
        }
    });

    private static void CheckSidePanePick() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.FlowRunsRoot = root;
        var factory = new FolderPerRunFactory(root, halfSpan) { HoldFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        controller.CfdSubstrateFactory = factory;
        var store = new StudioStudyStore(root);
        Require(Confirm(studio, Answer, "/solve sweep --speeds 15,20 --angle 3deg").Succeeded, "the sweep starts");
        pump(() => store.ReadAll() is [var s] && StudioStudyView.Of(s).Cases[0].Selected?.RunFolder is not null);
        Require(studio.ShownSidePaneChart == SidePaneChart.RunCurves, $"the first point's run curves show ({studio.ShownSidePaneChart})");

        // The designer picks the pressure chart while the first point solves; the speed curve and the next point's curves arrive after.
        Pick(studio, "SidePanePressureButton");
        Require(studio.ShownSidePaneChart == SidePaneChart.Pressure, "the designer's pick shows at once");
        factory.HoldFirst!.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(studio.FindControl<PerformanceCurveChart>("SweepCurveChart")!.ChartData is { } curve && curve.Series[0].PrimarySegments.Count > 0 && factory.CreateCalls == 2,
            $"the speed curve and the second point arrived after the pick ({factory.CreateCalls} runs)");
        Require(studio.ShownSidePaneChart == SidePaneChart.Pressure, $"arriving data never takes the view from the designer's pick ({studio.ShownSidePaneChart})");
        RequireOneGroup(studio, "after data arrived over a pick");

        // The next run starts: the pick no longer holds, and the run's curves select their chart.
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { OnSolveOutputs = dir => WriteFlow(dir, halfSpan), HoldSolve = hold });
        Require(Confirm(studio, Answer).Succeeded, "the next run starts");
        var curves = studio.FindControl<StudioLiveCurvesView>("LiveCurves")!;
        pump(() => curves.Series.Cl is not null);
        Require(studio.ShownSidePaneChart == SidePaneChart.RunCurves, $"a new run's curves select their chart ({studio.ShownSidePaneChart})");
        hold.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);
    });
}
