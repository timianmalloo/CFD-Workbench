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
        DesktopChecks.Check("StudioTable_PlottedValues_KeepsQualificationOnEveryRow_AndWallFailureNamesYPlus", CheckQualificationAndWallFailure);
        DesktopChecks.Check("SbStudio_FR181_ActiveChartLeadsPlottedTable_SecondaryStaysInParity", CheckChartLeadsPlottedTable);
        DesktopChecks.Check("StudioCompare_TwoRevisions_ConvergedCfdOnOneChart_UnsolvedRevisionAGapWithItsReason", CheckRevisionCompare);
        DesktopChecks.Check("StudioReceipts_OneLineUnder36Px_EnterShowsWhole_AnswerRevisable_EarlierResultsOutOfDate_LineageInTooltip", CheckReceiptsAndRevise);
        DesktopChecks.Check("StudioSidePane_OneChartAtATime_AfterRunSweepAndFlowResult_EachOptionItsOwnEmptyNote", CheckSidePaneOneChart);
        DesktopChecks.Check("StudioSidePane_DesignerPick_NeverTakenByArrivingData_UntilTheNextRunStarts", CheckSidePanePick);
        DesktopChecks.Check("StudioGrill_FR131_StiffnessTension_UnansweredKeepsP1Unmet_AnsweredFlagsOrResolvesP1_AndReviseReopens", CheckStiffnessTensionGrillAndP1);
        DesktopChecks.Check("StudioSimSetup_FR132_ReviseAnswer_ReopensSlotAndDerivesDownstreamGatesOutOfDate", CheckSimSetupReviseAndGates);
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

    /// <summary>Wave 9 M1 gaps 1 and 2: Studio names y+ like the card on a post-solve wall failure, and Plotted values keeps each row's qualification.</summary>
    private static void CheckQualificationAndWallFailure() => With((controller, studio, pump, root) =>
    {
        // Gap 1: y+ fails after the solve -> StudioCopy.SolveEnded says what the card says, naming y+, and passes copy hygiene.
        var wallSolver = new FakeCfdRunSubstrate(Path.Combine(root, "wall"), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { WallYPlusMax = 6 };
        var model = CfdCaseModels.WingRun(controller.ActiveSession, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg));
        var outcome = Wait(new CfdCasePipelineService(controller.ActiveSession, wallSolver).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512));
        string cardText = CfdRunClass.Of(outcome.Run, null).Card!.WhatHappened;
        string ended = StudioCopy.SolveEnded("15 knots at 3.0°", outcome);
        Require(ended.Contains(cardText, StringComparison.Ordinal) && ended.Contains("y+", StringComparison.Ordinal) && ended.EndsWith("There is no result to use.", StringComparison.Ordinal),
            "Studio SolveEnded says what the card says and names y+: " + ended);
        Require(StudioNarrativeBuilder.IsCopyClean(ended, out string? bad), "SolveEnded copy is clean: " + bad + " / " + ended);

        // Gap 2: Studio's Plotted values table carries each point's qualification ('not proven for this class', lean + stalled sentence) on every row.
        byte[] drawn = FoilSource.NewDefault();
        byte[] thin = FoilSource.PatchControlValues(drawn, [.. FoilSource.MasterCurveControls(drawn).Where(c => c.Channel == "thickness").Select(c => (c.Channel, c.VertexId, 0.07))]);
        Wait(controller.OpenFoilAsync(thin, "thin"));
        string labelA = $"r{controller.CurrentRevisionOrdinal}";
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var solver = new FakeCfdRunSubstrate(Path.Combine(root, "thin"), cancelDuringSolve: false, writeValidOutputsOnSolve: true)
        {
            OnMesh = r => r with { CellLean = new(new(46.9, 900), new(62.8, 90)) },
            OnSolveOutputs = dir => WriteFlow(dir, halfSpan)
        };
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Confirm(studio, Answer).Succeeded, "solve thin wing");
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg")).Succeeded, "second revision");
        string labelB = $"r{controller.CurrentRevisionOrdinal}";
        Require(Wait(studio.ExecuteCommandAsync($"/compare {labelA} {labelB}")).Succeeded, "open compare");
        pump(() => true);

        var table = studio.FindControl<StackPanel>("TablePlottedRows")!;
        var compareBlock = table.Children.OfType<SelectableTextBlock>().Single(t => (string?)t.Tag == "revision-compare");
        string compareText = compareBlock.Text ?? "";
        foreach (string expected in new[] { MeshCardCopy.NotProvenClause, "47 degrees", "63 degrees", "58 degrees once stalled" })
            Require(compareText.Contains(expected, StringComparison.Ordinal), $"Plotted values drops '{expected}': {compareText}");
        var shownRow = studio.ShownPlottedRows()["revision-compare"].Single(r => r.Series == labelA);
        foreach (string expected in new[] { MeshCardCopy.NotProvenClause, "47 degrees", "63 degrees", "58 degrees once stalled" })
            Require(shownRow.Qualification.Contains(expected, StringComparison.Ordinal), $"ShownPlottedRows drops '{expected}': {shownRow}");
        Require(studio.PlotParityMismatches().Count == 0, "parity holds with qualification on the row: " + string.Join("; ", studio.PlotParityMismatches()));
        // Dropping the qualification column from the shown text breaks parity.
        string saved = compareBlock.Text!;
        compareBlock.Text = string.Join("\n", saved.Split('\n').Select(line => string.Join('\t', line.Split('\t').Take(3))));
        Require(studio.PlotParityMismatches().Count > 0, "dropping a row's qualification fails parity");
        compareBlock.Text = saved;
    });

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

    /// <summary>The chart on the side pane leads the table. The other series stay in the copy, collapsed, and still hold P5.</summary>
    private static void CheckChartLeadsPlottedTable() => With((controller, studio, pump, root) =>
    {
        // A flow result gives the pressure plot a model, so two charts are drawn: the pressure and the compare.
        controller.FlowRunsRoot = root;
        controller.CfdSubstrateFactory = new FolderPerRunFactory(root, Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters);
        SolveOnce(controller, studio, pump, root);
        string labelA = $"r{controller.CurrentRevisionOrdinal}";
        Require(Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg")).Succeeded, "a second revision");
        string labelB = $"r{controller.CurrentRevisionOrdinal}";
        SolveOnce(controller, studio, pump, root);
        Require(Wait(studio.ExecuteCommandAsync($"/compare {labelA} {labelB}")).Succeeded, "the compare opens");
        pump(() => true);
        var compareRows = studio.FindControl<StackPanel>("TableRevisionCompareRows")!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
        Require(compareRows.Any(t => t.Contains("salt", StringComparison.Ordinal)) && compareRows.Any(t => t.Contains("not used by the half wing solve", StringComparison.Ordinal)),
            "the compare names the water and that depth is unused: " + string.Join(" | ", compareRows.Take(4)));
        Require(compareRows.All(t => StudioNarrativeBuilder.IsCopyClean(t, out _)), "the compare copy is clean");

        var table = studio.FindControl<StackPanel>("TablePlottedRows")!;
        var pressure = studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!;
        studio.FindControl<ToggleButton>("SidePanePressureButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        StudioDesktopTests.WaitIdle(controller, studio);
        var grids = table.Children.OfType<Grid>().ToArray();
        Require(grids.Length == 1 && grids[0].Focusable, "the chart in view is the one expanded grid");
        var headings = table.Children.OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.StartsWith("Shown.", StringComparison.Ordinal) || t.StartsWith("Available.", StringComparison.Ordinal)).ToArray();
        Require(headings.Any(t => t.StartsWith("Shown.", StringComparison.Ordinal)) && headings.Any(t => t.StartsWith("Available.", StringComparison.Ordinal)),
            "the lead is marked shown and the other series available: " + string.Join(" | ", headings));
        var numbers = grids[0].Children.OfType<TextBlock>().Where(t => Grid.GetColumn(t) == 2).ToArray();
        Require(numbers.Length >= 2 && numbers.All(t => t.TextAlignment == TextAlignment.Right), "numeric columns are right aligned");
        studio.UpdateLayout();
        if (numbers[0].Bounds.Width > 0)
        {
            double right = numbers[0].Bounds.Right;
            Require(numbers.All(t => Math.Abs(t.Bounds.Right - right) < 0.5), "the numeric column shares one right edge");
        }
        var shown = table.Children.OfType<SelectableTextBlock>().Single(t => (string?)t.Tag == pressure.Model!.Id);
        var hidden = table.Children.OfType<SelectableTextBlock>().Single(t => (string?)t.Tag == "revision-compare");
        Require(shown.IsVisible && shown.Text!.Contains('\t'), "the lead chart keeps its tab-separated copy");
        string hiddenText = hidden.Text ?? "";
        Require(!hidden.IsVisible && hiddenText.Contains('\t'), "the other series stays collapsed and still holds every row");
        Require(studio.PlotParityMismatches().Count == 0, "both series still match before a change");
        int tab = hiddenText.IndexOf('\t');
        hidden.Text = hiddenText[..(tab + 1)] + "9" + hiddenText[(tab + 1)..];
        Require(studio.PlotParityMismatches().Count > 0, "changing a collapsed series is still a parity miss");
        Require(Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Clarifying && Summary(studio, StudioProofGateIds.P5) == StudioGateCopy.P5TableDiffers,
            "P5 is held while a secondary series differs");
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

        // Ruling 359 (supersedes UX-STU-1's one-line collapse): every receipt shows its whole summary, wrapped and selectable, with no
        // hand-cursor toggle over it.
        var stream = studio.FindControl<StackPanel>("StreamItemsPanel")!;
        studio.UpdateLayout();
        var summaries = stream.GetLogicalDescendants().OfType<SelectableTextBlock>().Where(t => t.Classes.Contains("studio-receipt-summary")).ToArray();
        Require(summaries.Length == studio.StreamEntries.Count && summaries.Length > 0, $"one selectable summary per receipt ({summaries.Length} of {studio.StreamEntries.Count})");
        Require(summaries.All(t => t.TextWrapping == TextWrapping.Wrap && t.TextTrimming == TextTrimming.None && t.Bounds.Height > 0),
            "every receipt is wrapped whole, never trimmed");
        Require(summaries.Select(t => t.Text).SequenceEqual(studio.StreamEntries.Select(e => "\u25B8 " + e.Summary)), "each summary is the receipt's full text");
        var rowsWithToggle = stream.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("studio-receipt") && b.Cursor is not null).ToArray();
        Require(rowsWithToggle.Length == 0, "no receipt row takes the pointer from text selection");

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

    private static string Summary(StudioWorkspaceView studio, string id) => SettledProof(studio)?.Gates.Single(g => g.GateId == id).Summary ?? "";

    // ---------------------------------------------------------------- Ruling 350 B: the side pane shows one chart at a time

    /// <summary>The side pane's three charts.</summary>
    private static Control[] SidePaneCharts(StudioWorkspaceView studio) =>
        [studio.FindControl<StudioLiveCurvesView>("LiveCurves")!, studio.FindControl<PerformanceCurveChart>("SweepCurveChart")!,
            studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!];

    /// <summary>A designer's pick in the side pane's selector: the handler shows the chart before it returns, no commit.</summary>
    private static void ClickSidePane(StudioWorkspaceView studio, string button) => studio.FindControl<ToggleButton>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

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
        // Before any run the speed curve holds the local estimate of the wing, and the other two show their own empty note.
        ClickSidePane(studio, "SidePaneSpeedCurveButton");
        StudioDesktopTests.WaitIdle(controller, studio);
        var speedNone = studio.FindControl<TextBlock>("SweepCurveEmptyText")!;
        Require(!speedNone.IsVisible && studio.FindControl<PerformanceCurveChart>("StudioLiftDragChart")!.IsEffectivelyVisible && studio.LatestLocalEvaluation is { TotalDragNewtons: > 0 }, $"the speed curve holds the local estimate: '{speedNone.Text}'");
        ClickSidePane(studio, "SidePanePressureButton");
        StudioDesktopTests.WaitIdle(controller, studio);
        var cpState = studio.FindControl<TextBlock>("SectionCpStateText")!;
        Require(cpState.IsEffectivelyVisible && cpState.Text == StudioWorkspaceView.SectionCpNoFlow, $"the pressure chart says it waits for a flow: '{cpState.Text}'");
        ClickSidePane(studio, "SidePaneRunCurvesButton");
        StudioDesktopTests.WaitIdle(controller, studio);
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
                && label.TextLayout.TextLines.All(l => l.Width <= label.Bounds.Width + 0.5),
                $"{label.Text} fits its third of the {pane.Bounds.Width:0} px pane (button {button.Bounds.Width:0.0} px, label {label.Bounds.Width:0.0} px, lines {string.Join(" ", label.TextLayout.TextLines.Select(l => l.Width.ToString("0.0", CultureInfo.InvariantCulture)))})");
        }
    });

    private static void CheckSidePanePick() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var curves = studio.FindControl<StudioLiveCurvesView>("LiveCurves")!;
        var plot = studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!;
        TaskCompletionSource HeldRun()
        {
            var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
                { OnSolveOutputs = dir => WriteFlow(dir, halfSpan), HoldSolve = hold });
            Require(Confirm(studio, Answer).Succeeded, "a run starts");
            return hold;
        }

        // While a run solves only its curves have arrived; the designer picks the speed curve.
        var first = HeldRun();
        pump(() => curves.Series.Cl is not null);
        Require(studio.ShownSidePaneChart == SidePaneChart.RunCurves, $"the run's curves show ({studio.ShownSidePaneChart})");
        ClickSidePane(studio, "SidePaneSpeedCurveButton");   // settle-only: the handler shows the chart before it returns, and "at once" is the assertion
        Require(studio.ShownSidePaneChart == SidePaneChart.SpeedCurve, "the designer's pick shows at once");

        // The flow result arrives after the pick, the first pressure plot of this run: it does not take the view.
        first.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted && plot.Model is not null);
        Require(studio.ShownSidePaneChart == SidePaneChart.SpeedCurve, $"arriving data never takes the view from the designer's pick ({studio.ShownSidePaneChart})");
        RequireOneGroup(studio, "after data arrived over a pick");

        // The next run starts: the pick no longer holds, and the run's curves select their chart.
        var second = HeldRun();
        pump(() => studio.ShownSidePaneChart == SidePaneChart.RunCurves);
        RequireOneGroup(studio, "a new run's curves select their chart");
        second.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);
    });

    /// <summary>Synchronous UI button trigger for Studio stream actions (no off-thread commit).</summary>
    private static void TriggerButton(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private const string StiffnessTensionBriefDsl = """
        foilreq "2.0" {
          brief { discipline: wingfoil-surf; skill: advanced; }
          rider { mass: 90 kg @stated; }
          water { kind: salt @defaulted; temp: 15 C @defaulted; depth_ref: 0.45 m @stated; }
          envelope {
            max_span: <= 920 mm hard @stated;
            target_area: ~ 830 cm2 soft(0.8) @stated;
            target_ar: ~ 10.2 soft(0.85) @stated;
            root_tc: ~ 8.5 % soft(0.7) @stated;
          }
          stiffness {
            construction: monolithic_spar @stated;
            laminate: woven-carbon-70 @stated;
            fiber_bias_deg: 0 deg @stated;
            max_tip_deflection: <= 2.0 % hard @stated;
            load_factor: 1.0 @stated;
            scope: "sizing-only-not-structural-signoff";
          }
          objectives {
            takeoff_speed: <= 10.8 kn high @stated;
            cavitation_ceiling: >= 25 kn hard @stated;
            drop_speed: >= 24 kn high @stated;
          }
        }
        """;

    private static void CheckStiffnessTensionGrillAndP1() => With((controller, studio, pump, _) =>
    {
        var parsed = FoilReq2Parser.Parse(StiffnessTensionBriefDsl);
        Require(parsed.IsValid && parsed.Document is not null, "fixture FoilReq 2.0 parses");
        var brief = parsed.Document!;
        var (initialStatus, initialSummary) = StudioGateRules.P1(brief);
        Require(initialStatus == StudioProofStatus.Clarifying && initialSummary == StudioGateCopy.P1TensionOpen("stiffness"),
            $"unanswered stiffness tension starts P1 unmet ({initialStatus}: {initialSummary})");

        // Persist the stiffness-tension brief into the session and sync Studio.
        var reqVer = StudioRecords.CreateFoilReqVersion(brief, "v1");
        var p1Fact = new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P1, initialStatus, DateTimeOffset.UtcNow, initialSummary, ReqVersionId: reqVer.ReqVersionId);
        var sessionRec = StudioRecords.FinalizeSession(new StudioSessionRecord(
            Guid.NewGuid().ToString("D"), "Stiffness tension check", DateTimeOffset.UtcNow, [reqVer], [], [], [p1Fact], ""));
        controller.ActiveSession.RecordStudioSession(sessionRec);
        studio.SyncFromController();
        pump(() => true);

        Require(Gate(studio, StudioProofGateIds.P1) == StudioProofStatus.Clarifying,
            "without a designer answer, P1 stays unmet: " + Summary(studio, StudioProofGateIds.P1));

        // Open the grill: stiffness_tension is offered with 3 options and clean copy.
        Require(Wait(studio.ExecuteCommandAsync("/grill")).Succeeded && studio.UxState == StudioUxState.Grilling, "grill opens");
        Require(studio.Stage1OptionCount == 3, $"stiffness_tension offers 3 options, got {studio.Stage1OptionCount}");
        var qText = studio.FindControl<TextBlock>("Stage1QuestionText")!.Text ?? "";
        Require(qText.Contains("Stiffness tension", StringComparison.Ordinal) && StudioNarrativeBuilder.IsCopyClean(qText, out string? _),
            "question names the stiffness tension cleanly: " + qText);

        // Answer option 3 (keep current layup and flag tension): P1 becomes Met (1 tension kept as flagged).
        Require(Wait(studio.ExecuteCommandAsync("3")).Succeeded, "option 3 answers stiffness_tension");
        pump(() => true);
        Require(studio.ActiveFoilReq!.OpenQuestions.Any(q => q.Id == CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId && q.State == "@skipped"),
            "designer's flag is recorded on stiffness_tension");
        Require(Gate(studio, StudioProofGateIds.P1) == StudioProofStatus.Met && Summary(studio, StudioProofGateIds.P1) == StudioGateCopy.P1MetFlagged(1),
            $"answering in grill flags tension and meets P1 ({Gate(studio, StudioProofGateIds.P1)}: {Summary(studio, StudioProofGateIds.P1)})");

        // Revise reopens stiffness_tension and returns P1 to unmet.
        var stream = studio.FindControl<StackPanel>("StreamItemsPanel")!;
        var reviseBtn = stream.GetLogicalDescendants().OfType<Button>().Last(b => (b.Content as string) == StudioCopy.ReviseAction);
        TriggerButton(reviseBtn);
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(studio.UxState == StudioUxState.Grilling && studio.Stage1OptionCount == 3, "Revise reopens stiffness_tension in the grill");
        Require(Gate(studio, StudioProofGateIds.P1) == StudioProofStatus.Clarifying,
            $"reopened stiffness_tension leaves P1 unmet again ({Gate(studio, StudioProofGateIds.P1)}: {Summary(studio, StudioProofGateIds.P1)})");

        // Answer option 1 (upgrade layup & root thickness): resolves stiffness tension so P1 is Met with zero flags.
        Require(Wait(studio.ExecuteCommandAsync("1")).Succeeded, "option 1 resolves stiffness_tension");
        pump(() => true);
        Require(!FoilReq2Validator.Validate(studio.ActiveFoilReq!).Findings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode),
            "upgraded brief clears stiffness tension");
        Require(Gate(studio, StudioProofGateIds.P1) == StudioProofStatus.Met && Summary(studio, StudioProofGateIds.P1) == StudioGateCopy.P1Met,
            $"resolved tension meets P1 cleanly ({Gate(studio, StudioProofGateIds.P1)}: {Summary(studio, StudioProofGateIds.P1)})");
    });

    private static void CheckSimSetupReviseAndGates() => With((controller, studio, pump, root) =>
    {
        // Settle P1 first so we can verify P1 & P2 stay Met when sim-setup is revised.
        Require(Wait(studio.ExecuteCommandAsync("/grill")).Succeeded, "open brief");
        Require(Wait(studio.ExecuteCommandAsync("1")).Succeeded, "settle brief P1");
        Require(Gate(studio, StudioProofGateIds.P1) == StudioProofStatus.Met, "P1 met before sim-setup");

        // Configure sim-setup slot-by-slot so each answer gets its own Revise button.
        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded && studio.UxState == StudioUxState.CfdGrilling, "open sim-setup");
        Require(Wait(studio.ExecuteCommandAsync("15 kn")).Succeeded, "answer speed");
        Require(Wait(studio.ExecuteCommandAsync("at 3 degrees")).Succeeded, "answer trim");
        Require(Wait(studio.ExecuteCommandAsync("45 cm deep")).Succeeded, "answer depth");
        Require(Wait(studio.ExecuteCommandAsync("salt water at 15 C")).Succeeded, "answer water");
        Require(studio.ActiveSimReqStep is { Ready: true }, "sim-setup ready");

        // Confirm and run stub solve so P1..P5 are all Met (wait for local sizing so P2 is Met too).
        pump(() => studio.LatestLocalEvaluation is { Stiffness: not null });
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) };
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Wait(studio.ExecuteCommandAsync("/solve confirm")).Succeeded, "confirm and start solve");
        pump(() => studio.ActiveSolve.IsCompleted);
        var plot = studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!;
        pump(() => plot.Model is not null);
        foreach (string id in new[] { StudioProofGateIds.P1, StudioProofGateIds.P2, StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
            Require(Gate(studio, id) == StudioProofStatus.Met, $"{id} met after solve ({Summary(studio, id)})");

        // Click Revise on the "15 kn" sim-setup answer row.
        var stream = studio.FindControl<StackPanel>("StreamItemsPanel")!;
        var speedRevise = stream.GetLogicalDescendants().OfType<Button>()
            .Last(b => (b.Content as string) == StudioCopy.ReviseAction && AutomationProperties.GetName(b) == StudioCopy.ReviseCommand("15 kn"));
        TriggerButton(speedRevise);
        StudioDesktopTests.WaitIdle(controller, studio);

        Require(studio.UxState == StudioUxState.CfdGrilling, $"Revise reopens sim-setup ({studio.UxState})");
        Require(studio.ActiveSimReqStep is { Ready: false, MissingSlot: "speed" } && studio.ActiveSimReqStep.Draft.Trims.Count == 1
            && studio.ActiveSimReqStep.Draft.Depth is not null && studio.ActiveSimReqStep.Draft.WaterKind is not null,
            "only speed is cleared; trim, depth, and water stay intact");
        Require(!studio.FindControl<Button>("Stage2ConfirmRunButton")!.IsEnabled, "confirm disabled while revised slot is unanswered");
        Require(studio.StreamEntries[^1].Kind == StudioGateRules.RevisedSimAnswerTurnKind
            && studio.StreamEntries[^1].CommandOrPrompt == StudioCopy.ReviseCommand("15 kn")
            && studio.StreamEntries[^1].Summary == StudioCopy.ReviseSimReceipt,
            "stream records sim-revise turn with clean copy");
        Require(controller.ActiveSession.ReadStudioSession()!.Turns[^1].Kind == StudioGateRules.RevisedSimAnswerTurnKind,
            "sim-revise turn persisted in Envelope.Studio");
        Require(StudioNarrativeBuilder.IsCopyClean(StudioCopy.ReviseSimReceipt, out string? _), "ReviseSimReceipt passes copy lint");

        // Downstream gates P3..P5 derive OutOfDate while P1 and P2 stay Met.
        foreach (string id in new[] { StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
            Require(Gate(studio, id) == StudioProofStatus.OutOfDate && Summary(studio, id) == StudioGateCopy.OutOfDateAfterSimRevision,
                $"{id} derived OutOfDate after sim-revise ({Gate(studio, id)}: {Summary(studio, id)})");
        Require(Gate(studio, StudioProofGateIds.P1) == StudioProofStatus.Met && Gate(studio, StudioProofGateIds.P2) == StudioProofStatus.Met,
            "P1 and P2 stay Met when sim-setup is revised");

        // Answer only the revised speed: setup becomes ready immediately without re-asking other slots.
        Require(Wait(studio.ExecuteCommandAsync("20 kn")).Succeeded, "answer revised speed");
        pump(() => true);
        Require(studio.ActiveSimReqStep is { Ready: true } && Math.Abs(studio.ActiveSimReqStep.Document!.Scenarios[0].Speed.Value - 20.0) < 1e-9,
            "revised speed makes setup ready with 20 kn");
        Require(studio.FindControl<Button>("Stage2ConfirmRunButton")!.IsEnabled, "confirm re-enabled once revised slot is answered");

        // Confirm and re-solve: P3, P4, P5 return to Met.
        Require(Wait(studio.ExecuteCommandAsync("/solve confirm")).Succeeded, "confirm revised solve");
        pump(() => studio.ActiveSolve.IsCompleted);
        foreach (string id in new[] { StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
            Require(Gate(studio, id) == StudioProofStatus.Met, $"{id} returns to Met after revised solve ({Summary(studio, id)})");
    });
}
