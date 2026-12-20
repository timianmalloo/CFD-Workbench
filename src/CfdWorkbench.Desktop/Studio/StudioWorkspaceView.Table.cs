using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// W2-S S-b: the CFD-backed revision compare (item 28), the plotted values with exact parity (item 16), the gates as shown (items 16 and
/// 29), and the revisable answers (item 30). Everything here is worked out from what is drawn and recorded; nothing is stored.
/// </summary>
public partial class StudioWorkspaceView
{
    private const string PlottedRowsClass = "studio-plotted-rows";

    /// <summary>The plotted values last written, so a refresh that changes nothing rebuilds nothing.</summary>
    private string? plottedText;

    // ---------------------------------------------------------------- item 28

    /// <summary>The two revisions by their converged 3D CFD runs: one chart for both, then each point's values or its gap.</summary>
    private void ShowRevisionCompare()
    {
        TableRevisionCompareRows.Children.Clear();
        if (activeRevisionComparison is not { } pair || controller is null)
        {
            TableRevisionCompareCard.IsVisible = false;
            RevisionCompareChart.Update(null, -1);
            ShowPlottedValues();
            return;
        }
        var compare = StudioRevisionCompare.Of(controller.ReadCfdLedger(), pair.LabelA, pair.SurfaceHashA, pair.LabelB, pair.SurfaceHashB,
            StudioStatedTrim.FromStudies(SweepStore().ReadAll()));
        var chart = compare.Chart();
        TableRevisionCompareCard.IsVisible = true;
        TableRevisionCompareTitle.Text = chart.Title;
        TableRevisionCompareNote.Text = chart.UnavailableReason ?? chart.Subtitle;
        RevisionCompareChart.Update(chart, -1);
        foreach (var point in compare.Points)
        {
            AddKeyValueRow(TableRevisionCompareRows, $"{point.Label}, {pair.LabelA}", StudioCompareCopy.Value(point.A));
            AddKeyValueRow(TableRevisionCompareRows, $"{point.Label}, {pair.LabelB}", StudioCompareCopy.Value(point.B));
            if (point.Flag is { } flag) AddKeyValueRow(TableRevisionCompareRows, point.Label, flag);
        }
        ShowPlottedValues();
    }

    // ---------------------------------------------------------------- item 16

    /// <summary>The plots shown now, as drawn: the pressure at the slice, the speed curve, the revision compare.</summary>
    private IReadOnlyList<StudioTwin> DrawnTwins()
    {
        var twins = new List<StudioTwin>();
        if (SectionCpPlot.Model is { } cp) twins.Add(StudioTableTwin.Of(cp));
        if (SweepCurveChart.ChartData is { } sweep) twins.Add(StudioTableTwin.Of("speed-curve", sweep));
        if (activeRevisionComparison is not null && RevisionCompareChart.ChartData is { } compare) twins.Add(StudioTableTwin.Of("revision-compare", compare));
        return twins;
    }

    /// <summary>
    /// Writes each shown plot's values into the Table view: a heading, then one line per drawn point in the plot's order (series, x, y).
    /// Called wherever a plot changes, so the table never lags the plot.
    /// </summary>
    // simplify: the live run curves (residuals, Cl, Cd by iteration) are not tabled, and the table says so (COPY-1357): thousands of rows
    // while solving, and P5 reads only the flow's plots (docs/notes/decision-studio-plotted-values-scope.md, Ruling 350 A c). Ceiling: plots
    // of the flow, the speed curve and the compare. Upgrade trigger: a request to table a run's history.
    private void ShowPlottedValues()
    {
        var twins = DrawnTwins();
        string text = string.Join("\u0001", twins.Select(t => t.Id + "\u0002" + RowsText(t.Rows)));
        if (text == plottedText) return;
        plottedText = text;
        TablePlottedRows.Children.Clear();
        if (twins.Count == 0)
        {
            TablePlottedRows.Children.Add(new TextBlock { Text = StudioCopy.NoPlotShown, Classes = { "pnl-note" }, TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var twin in twins)
        {
            TablePlottedRows.Children.Add(new TextBlock { Text = StudioCopy.PlottedHead(twin.Title, twin.XTitle, twin.YTitle), Classes = { "pnl-head" }, TextWrapping = TextWrapping.Wrap });
            var rows = new SelectableTextBlock { Text = RowsText(twin.Rows), Tag = twin.Id, Classes = { "pnl-cell", PlottedRowsClass } };
            rows.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
            AutomationProperties.SetName(rows, StudioCopy.PlottedHead(twin.Title, twin.XTitle, twin.YTitle));
            TablePlottedRows.Children.Add(rows);
        }
    }

    private static string RowsText(IReadOnlyList<StudioTwinRow> rows) => string.Join("\n", rows.Select(r => $"{r.Series}\t{r.X}\t{r.Y}"));

    /// <summary>The rows the Table view shows for each plot, read back from its text: what a reader sees, not what was meant.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<StudioTwinRow>> ShownPlottedRows() =>
        TablePlottedRows.Children.OfType<TextBlock>()
            .Where(t => t.Classes.Contains(PlottedRowsClass) && t.Tag is string)
            .ToDictionary(t => (string)t.Tag!, t => (IReadOnlyList<StudioTwinRow>)(t.Text ?? "")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('\t'))
                .Select(cells => new StudioTwinRow(cells[0], cells.Length > 1 ? cells[1] : "", cells.Length > 2 ? cells[2] : ""))
                .ToArray(), StringComparer.Ordinal);

    /// <summary>The parity check (P5): every way the Table view's rows differ from the plots as drawn; empty when they agree.</summary>
    public IReadOnlyList<string> PlotParityMismatches()
    {
        var shown = ShownPlottedRows();
        var drawn = DrawnTwins();
        var found = new List<string>();
        foreach (var twin in drawn)
            found.AddRange(StudioTableTwin.Mismatches(twin, shown.TryGetValue(twin.Id, out var rows) ? rows : []));
        foreach (string id in shown.Keys.Where(id => drawn.All(t => t.Id != id)))
            found.Add($"{id}: the table shows a plot that is not drawn");
        return found;
    }

    /// <summary>The verdict's numerals that neither the results' ledger nor the table holds (AI-03), for the fresh flow only.</summary>
    private IReadOnlyList<string> UngroundedVerdictNumerals(StudioProofState raw)
    {
        if (latestNarrative is not { } narrative || ActiveFreshFlowBundle() is not { } flow) return [];
        var ledger = StudioOrchestrator.BuildLedger(latestLocalEval, flow, raw);
        string grounded = StudioTableTwin.Text(DrawnTwins()) + "\n" + string.Join("\n", narrative.GoalEvaluations.Select(GoalRowText));
        return StudioOrchestrator.FindUngroundedNumerals(narrative.QualitativeAndQuantitativeSummary, ledger, grounded);
    }

    /// <summary>A goal row as the table writes it: target, local, 3D CFD, the discrepancy, and its status.</summary>
    private static string GoalRowText(StudioGoalEvaluationRow row) =>
        $"Target: {row.TargetDisplay}" +
        (row.LocalValueDisplay is not null ? $" | Local: {row.LocalValueDisplay}" : "") +
        (row.CfdValueDisplay is not null ? $" | 3D CFD: {row.CfdValueDisplay}" : "") +
        (row.DiscrepancyDisplay is not null ? $" | δ: {row.DiscrepancyDisplay}" : "") +
        $" [{row.Status}]";

    // ---------------------------------------------------------------- gates as shown (items 16, 29, 30)

    /// <summary>
    /// The gates as every surface shows them, derived from the stored facts on each read: P3 to P5 out of date after a revised answer,
    /// P2 by the sizing of the open revision, and a met P5 only while the table agrees with its plots and the verdict is grounded.
    /// </summary>
    private StudioProofState? ShownProof()
    {
        if (latestProofState is not { } raw) return null;
        StudioSessionRecord? record = null;
        try { record = controller?.Inspection is null ? null : controller.ActiveSession.ReadStudioSession(); }
        catch (ContractError) { }   // a record that cannot be read revises nothing
        var state = StudioGateRules.WithRevisedAnswers(raw, record);
        if (controller?.Inspection is { } inspection)
        {
            bool sized = latestLocalEval is { Stiffness: not null } local && local.SurfaceHash == state.CurrentSurfaceHash;
            state = StudioGateRules.WithP2(state, inspection.Geometry.Status == GeometryStatus.Certified, sized);
        }
        return StudioGateRules.WithP5Check(state, PlotParityMismatches(), UngroundedVerdictNumerals(raw));
    }

    /// <summary>The proof indicator's tooltip (UX-STU-4): each gate and its state, then the shown run's lineage.</summary>
    private void ShowProofTip(StudioProofState? shown)
    {
        var lines = (shown?.Gates ?? []).Select(g => $"{g.Label}: {g.Summary}").ToList();
        if (ActiveFreshFlowBundle() is { } flow)
        {
            lines.Add("");
            lines.AddRange(StudioProvenanceText.Lines(flow.Provenance));
        }
        string tip = string.Join("\n", lines);
        ToolTip.SetTip(ProofSummaryText, tip.Length == 0 ? null : tip);
        AutomationProperties.SetHelpText(ProofSummaryText, tip);
        ProofSummaryText.Focusable = true;
    }

    // ---------------------------------------------------------------- item 30 (receipts are shown whole since Ruling 359)

    /// <summary>
    /// UX-STU-3: opens an answered brief question again. The brief gets a new version with the question open, the question card comes
    /// back, and the revise turn is recorded; the results before it then read out of date (derived from that turn).
    /// </summary>
    private void ReviseAnswer(string questionId, string answered)
    {
        activeFoilReq ??= DefaultFoilReq2.Value;
        activeFoilReq = StudioOrchestrator.ReopenFoilReqQuestion(activeFoilReq, questionId);
        stage1History.Add(new GrillResolution(questionId, "reopen", null, null, FoilReq2Serializer.ComputeContentHash(activeFoilReq), DateTimeOffset.UtcNow));
        PersistFoilReqVersion(activeFoilReq);
        string command = StudioCopy.ReviseCommand(answered);
        AppendStreamEntry(StudioGateRules.RevisedAnswerTurnKind, command, StudioCopy.ReviseReceipt);
        PersistTurnToEnvelope(StudioGateRules.RevisedAnswerTurnKind, command, StudioCopy.ReviseReceipt, 0.0, mutatedGeometry: false);
        SetUxState(StudioUxState.Grilling);
        RefreshStage1GrillCard();
        RefreshAllSurfaces();
    }

    /// <summary>
    /// FR-132 (Ruling 350 A(d)): opens an answered simulation-setup question again. Only the slots populated by that answer are
    /// cleared so unrelated answers remain intact; the <c>sim-revise</c> turn is recorded, and downstream gates fed by sim-setup
    /// (<c>P3..P5</c>) derive <see cref="StudioProofStatus.OutOfDate"/> from that turn without storing a separate stale flag (DM7).
    /// </summary>
    private void ReviseSimAnswer(IReadOnlyList<string> slots, string answered)
    {
        if (IsSolveRunning || confirmingSolve)
        {
            OnStatusReported?.Invoke(new StatusReport(StudioCopy.SolveAlreadyRunning, ReportKind.Warning));
            return;
        }

        string rev = $"r{Math.Max(1, controller?.CurrentRevisionOrdinal ?? 1)}";
        string hash = controller?.Inspection?.Authored.Binding.SurfaceHash ?? new string('0', 64);
        StudioSimReqDraft draft;
        if (activeSimReqStep is { } current && (controller?.Inspection is null || current.Draft.SurfaceHash == hash))
        {
            draft = current.Draft;
        }
        else
        {
            SimReqDocument? persistedDoc = null;
            try
            {
                var latestSim = controller?.Inspection is null
                    ? null
                    : controller.ActiveSession.ReadStudioSession()?.SimReqs.LastOrDefault(s => s.TargetSurfaceHash == hash);
                if (latestSim is not null)
                {
                    var parsed = SimReqParser.Parse(StudioRecords.JoinChunks(latestSim.DslLines));
                    if (parsed.IsValid) persistedDoc = parsed.Document;
                }
            }
            catch (ContractError) { }
            draft = persistedDoc is not null
                ? StudioOrchestrator.DraftFromSimReq(persistedDoc)
                : StudioOrchestrator.StartSimReqGrill(rev, hash).Draft;
        }

        activeSimReqStep = StudioOrchestrator.ReopenSimReqSlots(draft, slots);
        string command = StudioCopy.ReviseCommand(answered);
        AppendStreamEntry(StudioGateRules.RevisedSimAnswerTurnKind, command, StudioCopy.ReviseSimReceipt);
        PersistTurnToEnvelope(StudioGateRules.RevisedSimAnswerTurnKind, command, StudioCopy.ReviseSimReceipt, 0.0, mutatedGeometry: false);
        SetUxState(StudioUxState.CfdGrilling);
        RefreshStage2GrillCard();
        StageSimReqCommand(activeSimReqStep);
        RefreshAllSurfaces();
    }
}
