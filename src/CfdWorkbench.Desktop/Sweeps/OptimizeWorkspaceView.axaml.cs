using CfdWorkbench.Desktop.Analysis;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Sweeps;

public enum OptimizePanelMode { Setup = 0, Run = 1, Results = 2 }

public partial class OptimizeWorkspaceView : UserControl
{
    private SweepController? controller;
    private OptimizePanelMode panelMode = OptimizePanelMode.Setup;
    private bool showParallel;
    private bool showTableTwin;
    private bool syncingControls;
    private int selectedEvalIndex = -1;
    private string? selectedCandidateId;

    public OptimizeWorkspaceView()
    {
        InitializeComponent();
        EngineeringHelp.Add(MethodHelp, "Multi-point goal seeker", "hydro.multi-point-optimizer");
        EngineeringHelp.Add(ParetoHelp, "Pareto", "hydro.pareto-front");
        // Per-instance RadioButton GroupNames prevent cross-window ping-pong through Avalonia's static RadioButtonGroupManager.Default.
        string groupSuffix = Guid.NewGuid().ToString("N");
        OptMultipointRadio.GroupName = $"OptPointMode-{groupSuffix}";
        OptSinglePointRadio.GroupName = $"OptPointMode-{groupSuffix}";
        OptMultipointRadio.IsChecked = true;
        OptTierVlmRadio.GroupName = $"OptTier-{groupSuffix}";
        OptTierEstimatorRadio.GroupName = $"OptTier-{groupSuffix}";
        OptTierVlmRadio.IsChecked = true;

        OptFooterText.Text = OptimizationCopy.FooterNote;

        ModeSetupButton.Click += (_, _) => SetPanelMode(OptimizePanelMode.Setup);
        ModeRunButton.Click += (_, _) => SetPanelMode(OptimizePanelMode.Run);
        ModeResultsButton.Click += (_, _) => SetPanelMode(OptimizePanelMode.Results);

        NewOptimizeButton.Click += (_, _) => { controller?.NewOptimizationDraft(); Refresh(); };
        RefreshOptimizePreviewButton.Click += (_, _) => { PushDraftInputs(); controller?.RefreshOptimizationPreview(); Refresh(); };
        QueueOptimizeButton.Click += (_, _) =>
        {
            PushDraftInputs();
            if (controller?.QueueOptimization() == true)
                SetPanelMode(OptimizePanelMode.Run);
            else
                Refresh();
        };
        OpenOptimizeRunButton.Click += (_, _) => SetPanelMode(OptimizePanelMode.Run);

        RunOptimizeButton.Click += async (_, _) =>
        {
            if (controller is null) return;
            await controller.RunSelectedOptimizationAsync();
            Refresh();
        };
        CancelOptimizeButton.Click += (_, _) => { controller?.CancelOptimization(); Refresh(); };
        OpenOptimizeResultsButton.Click += (_, _) => SetPanelMode(OptimizePanelMode.Results);
        ArchiveOptimizeButton.Click += (_, _) => { controller?.ArchiveSelectedOptimization(); Refresh(); };

        OptMultipointRadio.IsCheckedChanged += (_, _) => OnDraftToggleChanged();
        OptSinglePointRadio.IsCheckedChanged += (_, _) => OnDraftToggleChanged();
        OptTierVlmRadio.IsCheckedChanged += (_, _) => OnDraftToggleChanged();
        OptTierEstimatorRadio.IsCheckedChanged += (_, _) => OnDraftToggleChanged();
        OptStructuralProxyCheck.IsCheckedChanged += (_, _) => OnDraftToggleChanged();
        OptUnfreezeThicknessCheck.IsCheckedChanged += (_, _) => OnDraftToggleChanged();
        OptRootBendingLimitBox.TextChanged += (_, _) => OnDraftToggleChanged();

        OptimizationPicker.SelectionChanged += (_, _) =>
        {
            if (syncingControls || controller is null) return;
            if (OptimizationPicker.SelectedItem is ComboBoxItem { Tag: string id })
            {
                controller.SelectOptimization(id);
                selectedCandidateId = null;
                selectedEvalIndex = -1;
                Refresh();
            }
        };

        ChartParetoButton.Click += (_, _) => { showParallel = false; RefreshResults(); };
        ChartParallelButton.Click += (_, _) => { showParallel = true; RefreshResults(); };
        OptTableTwinButton.Click += (_, _) => { showTableTwin = OptTableTwinButton.IsChecked == true; RefreshResults(); };

        ParetoPlot.EvaluationSelected += evalIdx =>
        {
            selectedEvalIndex = evalIdx;
            var exp = controller?.SelectedOptimization?.Experiment;
            var cand = exp?.Candidates.FirstOrDefault(c => c.EvaluationIndex == evalIdx);
            if (cand is not null) selectedCandidateId = cand.CandidateId;
            RefreshResults();
        };

        CandidatePicker.SelectionChanged += (_, _) =>
        {
            if (syncingControls) return;
            if (CandidatePicker.SelectedItem is ComboBoxItem { Tag: string cid })
            {
                selectedCandidateId = cid;
                var exp = controller?.SelectedOptimization?.Experiment;
                var cand = exp?.Candidates.FirstOrDefault(c => c.CandidateId == cid);
                if (cand is not null) selectedEvalIndex = cand.EvaluationIndex;
                RefreshResults();
            }
        };

        AcceptCandidateButton.Click += (_, _) =>
        {
            if (controller is null || selectedCandidateId is null) return;
            string? accepted = controller.AcceptOptimizationCandidate(selectedCandidateId);
            AcceptOutcomeText.Text = accepted is not null
                ? $"Accepted into CAD as revision {accepted[..8]} (single Undo step)."
                : (controller.OptimizationLastBanner ?? "Could not accept candidate.");
            Refresh();
        };
    }

    public OptimizePanelMode ActiveMode => panelMode;

    public void Bind(SweepController? next)
    {
        controller = next;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        controller = null;
        base.OnDetachedFromVisualTree(e);
    }

    public void SetPanelMode(OptimizePanelMode mode)
    {
        panelMode = mode;
        Refresh();
    }

    private void OnDraftToggleChanged()
    {
        if (syncingControls || controller is null || !IsVisible) return;
        PushDraftInputs();
        controller.RefreshOptimizationPreview();
        Refresh();
    }

    private void PushDraftInputs()
    {
        if (controller is null) return;
        controller.OptName = OptNameBox.Text ?? "Multipoint local optimization";
        controller.OptSinglePointMode = OptSinglePointRadio.IsChecked == true;
        controller.OptTier = OptTierEstimatorRadio.IsChecked == true ? SweepRecords.TierEstimator : SweepRecords.TierVlmStrip;
        if (int.TryParse(OptBudgetBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int budget))
            controller.OptMaxEvaluations = budget;
        if (int.TryParse(OptSeedBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
            controller.OptSeed = seed;
        controller.OptIncludeRootBendingProxy = OptStructuralProxyCheck.IsChecked == true;
        controller.OptUnfreezeThickness = OptUnfreezeThicknessCheck.IsChecked == true;
        ApplyRootBendingBox();
    }

    /// <summary>An empty box keeps the default limit. A finite number above zero is the designer's stated ratio. Anything else refuses the launch.</summary>
    private void ApplyRootBendingBox()
    {
        if (controller is null) return;
        string text = (OptRootBendingLimitBox.Text ?? "").Trim();
        if (text.Length == 0)
        {
            controller.OptRootBendingLimitStated = false;
            controller.OptRootBendingLimit = null;
            controller.OptRootBendingInputError = null;
            return;
        }
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value) || value <= 0)
        {
            controller.OptRootBendingLimitStated = false;
            controller.OptRootBendingLimit = null;
            controller.OptRootBendingInputError = SweepController.RootBendingInputRefusal;
            return;
        }
        controller.OptRootBendingLimitStated = true;
        controller.OptRootBendingLimit = value;
        controller.OptRootBendingInputError = null;
    }

    public void Refresh()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(Refresh, DispatcherPriority.Background);
            return;
        }
        if (controller is null) return;

        ModeSetupButton.IsChecked = panelMode == OptimizePanelMode.Setup;
        ModeRunButton.IsChecked = panelMode == OptimizePanelMode.Run;
        ModeResultsButton.IsChecked = panelMode == OptimizePanelMode.Results;

        SetupPanel.IsVisible = panelMode == OptimizePanelMode.Setup;
        RunPanel.IsVisible = panelMode == OptimizePanelMode.Run;
        ResultsPanel.IsVisible = panelMode == OptimizePanelMode.Results;

        syncingControls = true;
        try
        {
            var list = controller.Optimizations;
            OptimizationPicker.Items.Clear();
            string? selectedId = controller.SelectedOptimization?.Experiment.Id;
            int selIdx = -1;
            for (int i = 0; i < list.Count; i++)
            {
                var exp = list[i].Experiment;
                OptimizationPicker.Items.Add(new ComboBoxItem { Content = $"{exp.Name} (v{exp.Version})", Tag = exp.Id });
                if (exp.Id == selectedId) selIdx = i;
            }
            OptimizationPicker.SelectedIndex = selIdx;
            OptimizationPicker.IsEnabled = list.Count > 0;

            OptNameBox.Text = controller.OptName;
            OptMultipointRadio.IsChecked = !controller.OptSinglePointMode;
            OptSinglePointRadio.IsChecked = controller.OptSinglePointMode;
            OptTierVlmRadio.IsChecked = controller.OptTier == SweepRecords.TierVlmStrip;
            OptTierEstimatorRadio.IsChecked = controller.OptTier == SweepRecords.TierEstimator;
            OptBudgetBox.Text = controller.OptMaxEvaluations.ToString(CultureInfo.InvariantCulture);
            OptSeedBox.Text = controller.OptSeed.ToString(CultureInfo.InvariantCulture);
            OptStructuralProxyCheck.IsChecked = controller.OptIncludeRootBendingProxy;
            OptUnfreezeThicknessCheck.IsChecked = controller.OptUnfreezeThickness;
            if (controller.OptRootBendingInputError is null && !OptRootBendingLimitBox.IsFocused)
                OptRootBendingLimitBox.Text = controller.OptRootBendingLimitStated && controller.OptRootBendingLimit is { } statedLimit
                    ? statedLimit.ToString("0.00", CultureInfo.InvariantCulture)
                    : "";
        }
        finally { syncingControls = false; }

        RefreshSetup();
        RefreshRun();
        RefreshResults();
    }

    private void RefreshSetup()
    {
        if (controller is null) return;
        var preview = controller.OptPreview;
        OptRefusalBanner.IsVisible = preview is { CanQueue: false, RefusalMessage: not null };
        OptRefusalText.Text = preview?.RefusalMessage ?? "";

        OptAdvisoryBanner.IsVisible = preview is { AdvisoryMessage: not null };
        OptAdvisoryText.Text = preview?.AdvisoryMessage ?? "";

        QueueOptimizeButton.IsEnabled = preview is { CanQueue: true } && !controller.IsOptimizationRunning;
        OpenOptimizeRunButton.IsEnabled = controller.SelectedOptimization is not null;

        if (preview is null)
        {
            OptPreviewSummaryText.Text = OptimizationCopy.EmptyStateText;
            OptTierEnvelopeText.Text = "";
            OptCavitationNoteText.Text = "";
        }
        else
        {
            OptPreviewSummaryText.Text =
                $"{preview.OperatingPointCount} operating points · {preview.FreeVariableCount} free variables " +
                $"({preview.PointsPerFreeVariable.ToString("0.00", CultureInfo.InvariantCulture)} pts/var) · Budget {preview.MaxEvaluations} evals";
            OptTierEnvelopeText.Text = preview.TierEnvelopeNote;
            OptCavitationNoteText.Text = preview.CavitationNote;
        }

        OptVariablesHost.Children.Clear();
        foreach (var v in controller.OptDraftVariables)
        {
            string tag = v.Frozen ? "frozen" : "free";
            OptVariablesHost.Children.Add(new TextBlock
            {
                Text = $"{v.Id} [{tag}] {v.LowerBound.ToString("G4", CultureInfo.InvariantCulture)} .. {v.UpperBound.ToString("G4", CultureInfo.InvariantCulture)}",
                Classes = { "pnl-cell" },
                TextWrapping = TextWrapping.Wrap
            });
        }

        OptPreviewRowsHost.Children.Clear();
        if (preview is not null)
        {
            foreach (string row in preview.ConstraintSummaryRows)
            {
                OptPreviewRowsHost.Children.Add(new TextBlock
                {
                    Text = row,
                    Classes = { "pnl-cell" },
                    TextWrapping = TextWrapping.Wrap
                });
            }
        }
    }

    private void RefreshRun()
    {
        if (controller is null) return;
        var stored = controller.SelectedOptimization;
        var exp = stored?.Experiment;

        bool running = controller.IsOptimizationRunning;
        RunOptimizeButton.IsEnabled = exp is not null && exp.IsQueued && !exp.IsArchived && exp.Evaluations.Count == 0 && !running;
        CancelOptimizeButton.IsEnabled = running;
        OpenOptimizeResultsButton.IsEnabled = exp is not null && exp.Evaluations.Count > 0;
        ArchiveOptimizeButton.IsEnabled = exp is not null && !exp.IsArchived && !running;

        if (exp is null)
        {
            OptRunPinText.Text = "No optimization queued yet. Define and Queue one in Optimize setup.";
            OptRunStatusText.Text = "Idle";
            OptRunProgressBar.Value = 0;
        }
        else
        {
            OptRunPinText.Text = $"Pin: {exp.BackendPin?.Id ?? "none"} · {exp.BackendPin?.Substrate ?? "none"} · {exp.Definition.Tier} · seed {exp.Definition.Seed} · budget {exp.Definition.MaxEvaluations}";
            int done = exp.Evaluations.Count;
            int max = Math.Max(1, exp.Definition.MaxEvaluations);
            OptRunProgressBar.Value = Math.Clamp(100.0 * done / max, 0.0, 100.0);
            OptRunStatusText.Text = running
                ? (controller.OptLiveProgress?.Message ?? "Running…")
                : (controller.OptimizationLastBanner ?? $"{done} evaluations · {exp.Evaluations.Count(e => e.Feasible)} feasible · {exp.Candidates.Count} Pareto candidates" +
                    (OptimizationCopy.NotJudgedStatement(exp.Definition.Tier, exp.Definition.Constraints, exp.Definition.Variables) is { } notJudged ? $". {notJudged}" : ""));
        }

        OptEvalRowsHost.Children.Clear();
        if (exp is not null)
        {
            foreach (var ev in exp.Evaluations)
            {
                string status = ev.Feasible
                    ? $"Feasible · J={ev.ObjectiveScalar?.ToString("0.0000", CultureInfo.InvariantCulture) ?? "—"} · V_cav,min={ev.MinCriticalSpeedMps?.ToString("0.00", CultureInfo.InvariantCulture) ?? "Unavailable"} m/s"
                    : $"Infeasible ({ev.RefusalCode ?? "refused"})";
                OptEvalRowsHost.Children.Add(new TextBlock
                {
                    Text = $"#{ev.EvaluationIndex} · {status} · {ev.WallMs.ToString("0.0", CultureInfo.InvariantCulture)} ms",
                    Classes = { "pnl-cell" },
                    TextWrapping = TextWrapping.Wrap
                });
            }
        }
    }

    private void RefreshResults()
    {
        if (controller is null) return;
        ChartParetoButton.IsChecked = !showParallel;
        ChartParallelButton.IsChecked = showParallel;
        OptTableTwinButton.IsChecked = showTableTwin;
        ParetoPlot.IsVisible = !showParallel;
        ParallelPlot.IsVisible = showParallel;
        OptTableTwinPanel.IsVisible = showTableTwin;

        var exp = controller.SelectedOptimization?.Experiment;
        if (exp is null)
        {
            ParetoPlot.Update(null);
            ParallelPlot.Update(null);
            CandidatePicker.Items.Clear();
            CandidateRungText.Text = "";
            CandidateSummaryText.Text = OptimizationCopy.NoCandidatesText;
            CandidateBasisText.Text = OptimizationCopy.AcceptHintText;
            AcceptCandidateButton.IsEnabled = false;
            return;
        }

        var pareto = OptimizationProjection.BuildPareto(exp);
        var parallel = OptimizationProjection.BuildParallelCoords(exp);
        ParetoPlot.Update(pareto, selectedEvalIndex);
        ParallelPlot.Update(parallel, selectedEvalIndex);

        OptTableTwinRowsHost.Children.Clear();
        var twinRows = showParallel ? parallel.TableTwinRows : pareto.TableTwinRows;
        foreach (string row in twinRows)
        {
            OptTableTwinRowsHost.Children.Add(new TextBlock
            {
                Text = row,
                Classes = { "pnl-cell" },
                TextWrapping = TextWrapping.Wrap
            });
        }

        syncingControls = true;
        try
        {
            CandidatePicker.Items.Clear();
            int selIdx = -1;
            for (int i = 0; i < exp.Candidates.Count; i++)
            {
                var c = exp.Candidates[i];
                CandidatePicker.Items.Add(new ComboBoxItem
                {
                    Content = $"Eval #{c.EvaluationIndex} · J={c.ObjectiveScalar.ToString("0.0000", CultureInfo.InvariantCulture)}",
                    Tag = c.CandidateId
                });
                if (c.CandidateId == selectedCandidateId) selIdx = i;
            }
            if (selIdx < 0 && exp.Candidates.Count > 0)
            {
                selIdx = 0;
                selectedCandidateId = exp.Candidates[0].CandidateId;
                selectedEvalIndex = exp.Candidates[0].EvaluationIndex;
            }
            CandidatePicker.SelectedIndex = selIdx;
            CandidatePicker.IsEnabled = exp.Candidates.Count > 0;
        }
        finally { syncingControls = false; }

        var selected = exp.Candidates.FirstOrDefault(c => c.CandidateId == selectedCandidateId);
        if (selected is null)
        {
            CandidateRungText.Text = "";
            CandidateSummaryText.Text = OptimizationCopy.NoCandidatesText;
            CandidateBasisText.Text = pareto.BasisNote;
            AcceptCandidateButton.IsEnabled = false;
        }
        else
        {
            CandidateRungText.Text = OptimizationCopy.LadderRungLabel(selected.LadderRung);
            string deltaStr = selected.BaselineObjectiveDeltaPercent.HasValue
                ? $" ({selected.BaselineObjectiveDeltaPercent.Value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)}% vs baseline)"
                : "";
            CandidateSummaryText.Text =
                $"{selected.ProvenanceSummary}{deltaStr}\n" +
                $"Evaluations used: {selected.EvaluationsUsed} · Termination: {OptimizationCopy.TerminationLabel(selected.TerminationReason)}";
            CandidateBasisText.Text = pareto.BasisNote;
            AcceptCandidateButton.IsEnabled = !controller.IsOptimizationRunning;
        }
    }
}
