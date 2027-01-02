using CfdWorkbench.Desktop.Analysis;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Studio;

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
    private string? reviewExperiment;

    public OptimizeWorkspaceView()
    {
        InitializeComponent();
        OptimizeOpenGrillButton.Click += (_, _) => OpenTradeoffs(true);
        OptimizeInfeasibleGrillCard.OnStatusReported = report => this.FindAncestorOfType<ShellHost>()?.Report(report);
        OptimizeInfeasibleGrillCard.OnAdjustmentCommitted = adjustment => ActiveScreening = ScreenAdjustmentAsync(adjustment);
        OptimizeInfeasibleGrillCard.OnDismissed = () =>
        {
            controller?.Workbench?.RecordAudit("optimize", "tradeoffs.dismissed", "dismissed",
                "Closed parameter walkthrough.", persistInProjectSession: false);
            Refresh();
            OptimizeOpenGrillButton.Focus();
        };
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
        OptTipDeflectionLimitBox.TextChanged += (_, _) => OnDraftToggleChanged();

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
            Refresh();
            AcceptOutcomeText.Text = accepted is not null
                ? $"Accepted into CAD as revision {accepted[..8]} (single Undo step)."
                : (controller.OptimizationLastBanner ?? "Could not accept candidate.");
        };
    }

    public OptimizePanelMode ActiveMode => panelMode;
    public Task ActiveScreening { get; private set; } = Task.CompletedTask;

    private int shownSession = -1;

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
        if (OptimizeInfeasibleGrillCard.IsBusy) return;
        OptimizeInfeasibleGrillCard.Clear();
        panelMode = mode;
        Refresh();
    }

    private void OpenTradeoffs(bool requested)
    {
        if (controller is null || OptimizeInfeasibleGrillCard.IsBusy) return;
        var exp = controller.SelectedOptimization?.Experiment;
        var points = controller.ReviewPoints.OrderBy(p => p.SpeedMetersPerSecond).ToArray();
        var wing = controller.Workbench?.Estimates;
        var takeoff = points.FirstOrDefault();
        var request = new WingBriefRequest("wingfoil-surf", takeoff?.RequiredLoadN, null, null,
            points.Select(p => p.SpeedMetersPerSecond * Labels.KnotsPerMeterSecond).ToArray(),
            takeoff?.HRefMeters, wing?.OverallSpanMeters, wing?.AreaSquareMeters,
            Taper: wing is { RootChordMeters: > 0 } ? wing.TipChordMeters / wing.RootChordMeters : null,
            Water: exp?.Definition.Water ?? controller.OptPreview?.Definition?.Water);
        var failures = exp?.Evaluations.Where(e => !e.Feasible).Select(e => e.RefusalCode)
            .OfType<string>().Distinct().ToArray();
        var input = InfeasibleParameterGriller.FromWingBrief(request, failures: failures,
            preferImperialDisplay: controller.DisplayUnits == Units.Imperial);
        var plan = InfeasibleParameterGriller.BuildPlan(input);
        // WingBriefRequest carries taper, span, area and speeds. It cannot pin washout in a new design.
        string scope = "Apply screens a new surf wing locally in Studio. This study and the accepted foil stay unchanged. "
            + StudioCopy.TradeoffWater(request.Water);
        if (plan.Questions.Any(q => q.Parameter == InfeasibleParameterKind.WashoutDeg))
            scope += " Washout is advisory. Studio chooses twist for each candidate.";
        reviewExperiment = controller.SelectedOptimizationId;
        OptimizeInfeasibleGrillCard.BindSession(input, plan with { DiagnosisSummary = $"{plan.DiagnosisSummary} {scope}" },
            focusFirstOption: requested);
        controller.Workbench?.RecordAudit("optimize", "tradeoffs.opened", requested ? "requested" : "infeasible",
            $"Reviewing {points.Length} operating points.", persistInProjectSession: false);
        ShowPanel();
        TradeoffScroll.ScrollToHome();
    }

    private async Task ScreenAdjustmentAsync(InfeasibleGrillAdjustment adjustment)
    {
        var card = OptimizeInfeasibleGrillCard;
        if (this.FindAncestorOfType<ShellHost>() is not { } host || host.StudioView.IsSubmittingCommand)
        {
            card.ShowResidualOutcome("Open the workbench and finish any active Studio command before trying again.");
            return;
        }
        // The local screening path reviews candidates without promoting geometry or calling external providers.
        card.SetBusy(true, "Screening the revised brief locally.");
        ShowPanel();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        host.Controller.RecordAudit("optimize", "tradeoffs.applied", "started", adjustment.SummaryLine,
            persistInProjectSession: false);
        try
        {
            var studio = host.StudioView;
            string brief = adjustment.WingSlashCommand.Replace("/wing council", "/wing brief", StringComparison.Ordinal)
                .Replace("--area-m2", "--area", StringComparison.Ordinal);
            var outcome = await studio.ExecuteCommandAsync(brief);
            if (outcome.Succeeded) outcome = await studio.ExecuteCommandAsync("/wing strategize");
            if (outcome.Succeeded) outcome = await studio.ExecuteCommandAsync("/wing goal-seek");
            bool feasible = outcome.Succeeded && studio.ActiveWingGoalSeek is { FeasibleCount: > 0 };
            host.Controller.RecordAudit("optimize", "tradeoffs.screened", feasible ? "feasible" : "unresolved",
                outcome.ReceiptLine, errorCode: outcome.RefusalCode, durationMs: timer.Elapsed.TotalMilliseconds,
                persistInProjectSession: false);
            if (feasible)
            {
                card.Clear();
                host.SwitchToStudio();
            }
            else card.ShowResidualOutcome(outcome.Succeeded
                ? "No feasible designs yet. Review the remaining tradeoffs." : outcome.ReceiptLine);
        }
        catch (ContractError error)
        {
            card.ShowResidualOutcome(error.Reason ?? error.Message);
            host.Controller.RecordAudit("optimize", "tradeoffs.screened", "failed", error.Message,
                errorCode: error.Code, durationMs: timer.Elapsed.TotalMilliseconds, persistInProjectSession: false);
        }
        finally
        {
            card.SetBusy(false);
            ShowPanel();
        }
    }

    private void ShowPanel()
    {
        bool review = OptimizeInfeasibleGrillCard.IsVisible;
        TradeoffScroll.IsVisible = review;
        SetupPanel.IsVisible = panelMode == OptimizePanelMode.Setup;
        RunPanel.IsVisible = panelMode == OptimizePanelMode.Run;
        ResultsPanel.IsVisible = panelMode == OptimizePanelMode.Results;
        OptimizeOpenGrillButton.IsEnabled = !review && controller?.IsOptimizationRunning == false;
        ModeSetupButton.IsEnabled = ModeRunButton.IsEnabled = ModeResultsButton.IsEnabled = !OptimizeInfeasibleGrillCard.IsBusy;
        OptimizationPicker.IsEnabled = OptimizationPicker.Items.Count > 0 && !OptimizeInfeasibleGrillCard.IsBusy;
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
        ApplyTipDeflectionBox();
    }

    /// <summary>An empty box states no limit. Text that is no number is refused here, and a number out of range by the preview, with the same
    /// words; nothing is put in its place.</summary>
    private void ApplyTipDeflectionBox()
    {
        if (controller is null) return;
        string text = (OptTipDeflectionLimitBox.Text ?? "").Trim();
        bool number = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value);
        controller.OptTipDeflectionLimit = number ? value : null;
        controller.OptTipDeflectionInputError = number || text.Length == 0 ? null : OptimizationCopy.StiffnessLimitRangeRefusal;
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

        if (reviewExperiment != controller.SelectedOptimizationId) OptimizeInfeasibleGrillCard.Clear();
        if (controller.PendingTradeoffReview is { } pending && pending == controller.SelectedOptimizationId)
        {
            controller.PendingTradeoffReview = null;
            OpenTradeoffs(false);
        }
        ShowPanel();

        syncingControls = true;
        try
        {
            var list = controller.Optimizations;
            OptimizationPicker.SelectedIndex = FillPicker(OptimizationPicker,
                [.. list.Select(o => ($"{o.Experiment.Name} (v{o.Experiment.Version})", o.Experiment.Id))], controller.SelectedOptimization?.Experiment.Id);
            OptimizationPicker.IsEnabled = list.Count > 0 && !OptimizeInfeasibleGrillCard.IsBusy;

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
            // A field with the focus is the person's; only a new project empties it, or the next draft would read the last wing's limit again.
            bool newProject = shownSession != controller.SessionsBound;
            shownSession = controller.SessionsBound;
            if (newProject || (controller.OptTipDeflectionInputError is null && !OptTipDeflectionLimitBox.IsFocused))
                OptTipDeflectionLimitBox.Text = controller.OptTipDeflectionLimit?.ToString("R", CultureInfo.InvariantCulture) ?? "";
        }
        finally { syncingControls = false; }

        RefreshSetup();
        RefreshRun();
        RefreshResults();
    }

    /// <summary>Shows the rows and returns the index of <paramref name="selected"/>, or -1. Rows that did not change stay: a choice in the
    /// picker comes back here while the picker is still raising it, and a list that is emptied then throws.</summary>
    internal static int FillPicker(ComboBox picker, IReadOnlyList<(string Text, string Id)> rows, string? selected)
    {
        if (!picker.Items.OfType<ComboBoxItem>().Select(i => ((string)i.Content!, (string)i.Tag!)).SequenceEqual(rows))
        {
            picker.Items.Clear();
            foreach (var (text, id) in rows) picker.Items.Add(new ComboBoxItem { Content = text, Tag = id });
        }
        return rows.ToList().FindIndex(row => row.Id == selected);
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
            foreach (var point in preview.Definition?.OperatingPoints ?? [])
                OptPreviewRowsHost.Children.Add(PointRow(point, controller.UnitPreferences));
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

    private static string Speed(double mps, UnitPreferences prefs) =>
        FormattableString.Invariant($"{Labels.Speed(mps, prefs):0.##} {Labels.SpeedUnit(prefs)}");

    private static TextBlock PointRow(OptimizationOperatingPoint point, UnitPreferences prefs, OptimizationEvaluation? evaluation = null)
    {
        string Force(double n) => FormattableString.Invariant($"{Labels.Force(n, prefs):0.##} {Labels.ForceUnit(prefs)}");
        string text = $"{Speed(point.SpeedMetersPerSecond, prefs)} · Target load {Force(point.RequiredLoadN)}";
        if (evaluation is not null)
        {
            double? drag = evaluation.PointMetrics.FirstOrDefault(m => m.PointId == point.Id)?.DragN;
            text += " · Drag " + (drag is { } n ? Force(n) : "—");
        }
        return new TextBlock { Text = text, Classes = { "pnl-cell" }, TextWrapping = TextWrapping.Wrap };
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
            OptRunStatusText.Text = controller.RunningOptimizationId == exp.Id
                ? (controller.OptLiveProgress is { } progress && progress.ExperimentId == exp.Id ? progress.Message : "Running…")
                : (controller.OptimizationLastBanner ?? $"{done} evaluations · {exp.Evaluations.Count(e => e.Feasible)} feasible · {exp.Candidates.Count} Pareto candidates" +
                    (OptimizationCopy.NotJudgedStatement(exp) is { } notJudged ? $". {notJudged}" : ""));
        }

        OptEvalRowsHost.Children.Clear();
        if (exp is not null)
        {
            foreach (var ev in exp.Evaluations)
            {
                string status = ev.Feasible
                    ? $"Feasible · J={ev.ObjectiveScalar?.ToString("0.0000", CultureInfo.InvariantCulture) ?? "—"} · V_cav,min={(ev.MinCriticalSpeedMps is { } vc ? Speed(vc, controller.UnitPreferences) : "Unavailable")}"
                    : "Infeasible";
                OptEvalRowsHost.Children.Add(new TextBlock
                {
                    Text = $"#{ev.EvaluationIndex} · {status} · {ev.WallMs.ToString("0.0", CultureInfo.InvariantCulture)} ms",
                    Classes = { "pnl-cell" },
                    TextWrapping = TextWrapping.Wrap
                });
                foreach (var point in exp.Definition.OperatingPoints)
                    OptEvalRowsHost.Children.Add(PointRow(point, controller.UnitPreferences, ev));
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
            OptStiffnessCountText.IsVisible = false;
            AcceptCandidateButton.IsEnabled = false;
            return;
        }

        var prefs = controller.UnitPreferences;
        var pareto = OptimizationProjection.BuildPareto(exp, prefs, id => controller.Workbench?.ActiveSession.AcceptedSourceOf(id));
        string? stiffnessCount = OptimizationCopy.StiffnessRefusalStatement(exp);
        OptStiffnessCountText.Text = stiffnessCount;
        OptStiffnessCountText.IsVisible = stiffnessCount is not null;
        var parallel = OptimizationProjection.BuildParallelCoords(exp, prefs);
        ParetoPlot.Update(pareto, selectedEvalIndex);
        ParallelPlot.Update(parallel, selectedEvalIndex);

        OptTableTwinRowsHost.Children.Clear();
        var twinRows = showParallel ? parallel.TableTwinRows : pareto.TableTwinRows;
        if (showParallel)
            OptTableTwinRowsHost.Children.Add(new TextBlock
            {
                Text = $"Drag ({Labels.ForceUnit(prefs)}) · Critical speed ({Labels.SpeedUnit(prefs)})",
                Classes = { "pnl-head" }
            });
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
            int selIdx = FillPicker(CandidatePicker,
                [.. exp.Candidates.Select(c => ($"Eval #{c.EvaluationIndex} · J={c.ObjectiveScalar.ToString("0.0000", CultureInfo.InvariantCulture)}", c.CandidateId))], selectedCandidateId);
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
                $"{OptimizationProjection.FormatCandidateProvenance(selected, prefs)}{deltaStr}\n" +
                $"Evaluations used: {selected.EvaluationsUsed} · Termination: {OptimizationCopy.TerminationLabel(selected.TerminationReason)}";
            CandidateBasisText.Text = pareto.BasisNote;
            AcceptCandidateButton.IsEnabled = !controller.IsOptimizationRunning;
            // What the selected wing misses of the brief stands beside the button before it is pressed (FR-357).
            if (controller.Workbench is { } bench)
                AcceptOutcomeText.Text = string.Join("\n", Studio.StudioWorkspaceView.MissesOf(CfdWorkbench.Analysis.WingDesign.StatedBrief.Of(bench.ActiveSession), OptimizationRecords.DecodeChunks(selected.FoilDslBase64Chunks))?.Missed ?? []);
        }
    }
}
