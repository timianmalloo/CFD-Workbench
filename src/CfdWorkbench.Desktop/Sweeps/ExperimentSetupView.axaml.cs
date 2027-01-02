using CfdWorkbench.Desktop.Analysis;
using System.Globalization;
using Avalonia.Controls;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Sweeps;

public partial class ExperimentSetupView : UserControl
{
    private SweepController? controller;
    private Assistant.AssistantRuntimeHub? assistantHub;
    private bool syncing;

    public event Action? ConfigureKeyRequested;

    public ExperimentSetupView()
    {
        InitializeComponent();
        EngineeringHelp.Add(MethodHelp, "Polar", "hydro.polar-sweep");
        EngineeringHelp.Add(MethodHelp, "Ncrit", "section.boundary-layer-ncrit");
        EmptyStateText.Text = Labels.SweepEmpty;
        FooterNoteText.Text = Labels.SweepSetupFooterNote;
        GoalSourceNote.Text = Labels.SweepNoGoalState;

        EngineeringHelp.Describe(ExperimentAssistantBar);
        ExperimentAssistantBar.Configure(
            Assistant.AssistantCopy.ExperimentEntryTitle,
            "Draft sweep",
            "Describe speeds, angles, water, and depth…",
            "Draft experiment configuration");
        ExperimentAssistantBar.ConfigureKeyRequested += () => ConfigureKeyRequested?.Invoke();
        ExperimentAssistantBar.PromptSubmitted += prompt => _ = HandleExperimentAssistantSubmitAsync(prompt);

        NewSweepButton.Click += (_, _) => controller?.NewSweep();
        EmptyNewSweepButton.Click += (_, _) => controller?.NewSweep();
        NewVersionButton.Click += (_, _) => controller?.NewVersionFromSelected();
        RefreshPreviewButton.Click += (_, _) => { PushInputs(); controller?.RefreshPreview(); };
        QueueButton.Click += (_, _) => { PushInputs(); controller?.Queue(); };
        OpenInRunButton.Click += (_, _) => controller?.SetSubTab(SweepSubTab.LocalRun);

        SweepNameBox.PropertyChanged += (_, a) => { if (a.Property == TextBox.TextProperty) OnInputEdited(); };
        SpeedsBox.PropertyChanged += (_, a) => { if (a.Property == TextBox.TextProperty) OnInputEdited(); };
        AnglesBox.PropertyChanged += (_, a) => { if (a.Property == TextBox.TextProperty) OnInputEdited(); };
        WaterTempBox.PropertyChanged += (_, a) => { if (a.Property == TextBox.TextProperty) OnInputEdited(); };
        DepthBox.PropertyChanged += (_, a) => { if (a.Property == TextBox.TextProperty) OnInputEdited(); };
        SpeedUnitBox.SelectionChanged += (_, _) => OnInputEdited();
        SaltWaterCheck.IsCheckedChanged += (_, _) => OnInputEdited(saltWaterEdited: true);
        DepthSetCheck.IsCheckedChanged += (_, _) => { DepthBox.IsEnabled = DepthSetCheck.IsChecked == true; OnInputEdited(); };
        SourceCartesianRadio.IsCheckedChanged += (_, _) => OnInputEdited();
        SourceGoalRadio.IsCheckedChanged += (_, _) => OnInputEdited();
        TierVlmRadio.IsCheckedChanged += (_, _) => OnInputEdited();
        TierEstimatorRadio.IsCheckedChanged += (_, _) => OnInputEdited();
    }

    public void Bind(SweepController? sweepController)
    {
        controller = sweepController;
        Refresh();
    }

    public void RefreshAssistantStatus(Assistant.AssistantRuntimeHub? hub)
    {
        assistantHub = hub ?? assistantHub;
        ExperimentAssistantBar.RefreshStatus(assistantHub);
        if (assistantHub?.HasApiKey != true || ExperimentActions.IsVisible) ShowNextActions();
    }

    /// <summary>
    /// Populates the Experiment sweep draft from a deterministically checked
    /// <see cref="CfdWorkbench.Core.Assistant.ExperimentConfigProposal"/> (AI-09). Strictly preview-only:
    /// never sets Queued or triggers Run (XS-03 / UX-17).
    /// </summary>
    public void ApplyExperimentConfigProposal(CfdWorkbench.Core.Assistant.ExperimentConfigProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (controller is null) return;
        if (string.Equals(proposal.Mode, "optimize", StringComparison.Ordinal))
        {
            SeedOptimization(controller, proposal);
            return;
        }

        if (!controller.HasDraft) controller.NewSweep();
        if (proposal.Speeds is { Count: > 0 })
            controller.SpeedsText = string.Join(", ", proposal.Speeds.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)));
        if (proposal.SpeedUnit is not null)
            controller.SpeedUnit = string.Equals(proposal.SpeedUnit, "m/s", StringComparison.OrdinalIgnoreCase)
                ? SweepSpeedUnit.MetersPerSecond
                : SweepSpeedUnit.Knots;
        if (proposal.AnglesDeg is { Count: > 0 })
            controller.AnglesText = string.Join(", ", proposal.AnglesDeg.Select(a => a.ToString("0.###", CultureInfo.InvariantCulture)));
        if (proposal.WaterTemperatureC is { } temp)
            controller.WaterTempText = temp.ToString("0.##", CultureInfo.InvariantCulture);
        if (proposal.IsSaltWater is { } salt)
            controller.SaltWater = salt;
        if (proposal.HRefMeters is { } href)
        {
            controller.DepthSet = true;
            controller.DepthText = href.ToString("0.###", CultureInfo.InvariantCulture);
        }
        if (string.Equals(proposal.Tier, SweepRecords.TierEstimator, StringComparison.OrdinalIgnoreCase))
            controller.Tier = SweepRecords.TierEstimator;
        else if (string.Equals(proposal.Tier, SweepRecords.TierVlmStrip, StringComparison.OrdinalIgnoreCase))
            controller.Tier = SweepRecords.TierVlmStrip;

        controller.RefreshPreview();
        Refresh();
    }

    /// <summary>
    /// Seeds Area 4's optimize draft from an optimize proposal (FR-003, Ruling 311 Q9; FR-038's optimize-seed step). The budget,
    /// seed, thickness freedom and structural proxy row are consumed; it opens the Optimize tab and never queues or runs.
    /// simplify: the proposal's operating point ids and objective weights are not consumed: the optimize draft builds its points
    /// and objectives from the session (OptimizationValidator), and SweepController has no setter for them (ceiling: two-point
    /// default objectives; upgrade trigger: an Area 4 objective editor or a SweepController objectives API).
    /// </summary>
    private static void SeedOptimization(SweepController sweeps, CfdWorkbench.Core.Assistant.ExperimentConfigProposal proposal)
    {
        sweeps.NewOptimizationDraft();
        if (proposal.MaxEvaluations is { } evaluations) sweeps.OptMaxEvaluations = evaluations;
        if (proposal.MaxWallMinutes is { } minutes) sweeps.OptWallBudgetSeconds = minutes * 60.0;
        if (proposal.Seed is { } seed) sweeps.OptSeed = seed;
        sweeps.OptIncludeRootBendingProxy = proposal.HasStructuralProxyRow;
        sweeps.OptUnfreezeThickness = proposal.UnfreezeThickness && proposal.HasStructuralProxyRow;
        sweeps.OptSinglePointMode = proposal.OperatingPointIds is { Count: < 2 };
        sweeps.RefreshOptimizationPreview();
        sweeps.SetSubTab(SweepSubTab.Optimize);
    }

    private bool actionsHaveKey;

    private void ShowNextActions()
    {
        bool hasKey = assistantHub?.HasApiKey == true;
        if (ExperimentActions.IsVisible && actionsHaveKey == hasKey) return;
        actionsHaveKey = hasKey;
        var actions = new List<Common.AiNextActionItem>();
        if (!hasKey)
            actions.Add(new("Configure API key", "Open assistant settings", () => ConfigureKeyRequested?.Invoke()));
        actions.Add(new("Review sweep", "Refresh the sample preview without queuing a run", () =>
        {
            if (controller is null) return;
            if (!controller.HasDraft) controller.NewSweep();
            else { PushInputs(); controller.RefreshPreview(); }
        }));
        actions.Add(new("Multi-point goal seeker", "Review search settings and candidate tradeoffs",
            () => controller?.SetSubTab(SweepSubTab.Optimize)));
        ExperimentActions.BindActions(actions);
    }

    private async Task HandleExperimentAssistantSubmitAsync(string prompt)
    {
        if (assistantHub is null || controller is null) return;
        var valInput = new CfdWorkbench.Core.Assistant.AssistantValidationInput(
            CfdWorkbench.Core.Assistant.AssistantArea.Experiment,
            CfdWorkbench.Core.Assistant.AssistantProposalKind.ExperimentConfig);
        var preview = await assistantHub.PreparePreviewAsync(
            new CfdWorkbench.Analysis.Assistant.AssistantPreviewRequest(
                CfdWorkbench.Core.Assistant.AssistantArea.Experiment,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.ExperimentConfig,
                "Propose an experiment (a sweep or a multipoint optimization). Preview only; never queue or execute.",
                prompt,
                ValidationContext: valInput));
        if (!preview.Allowed || preview.Prepared is null)
        {
            ShowNextActions();
            ExperimentAssistantBar.ShowFeedback(preview.Message ?? Assistant.AssistantCopy.NoKeyNotice);
            return;
        }

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            var dlg = new Assistant.AssistantConsentPreviewDialog(
                assistantHub,
                preview.Prepared,
                valInput)
            {
                RequestedThemeVariant = owner.ActualThemeVariant
            };
            await dlg.ShowDialog(owner);
            ShowNextActions();
            if (dlg.EditPromptRequested)
            {
                ExperimentAssistantBar.FocusPrompt();
                return;
            }
            if (dlg.Accepted && dlg.ExecutionResult?.Validation?.ExperimentConfig is { } cfg)
            {
                ApplyExperimentConfigProposal(cfg);
                ExperimentAssistantBar.ShowFeedback("Draft preview updated. Review and Queue when ready.");
            }
        }
    }

    public void Refresh()
    {
        if (controller is null) return;
        syncing = true;
        try
        {
            EmptyStatePanel.IsVisible = !controller.HasDraft;
            EditorGrid.IsVisible = controller.HasDraft;
            NewVersionButton.IsEnabled = controller.SelectedExperiment is not null;

            bool hasGoal = controller.GoalSnapshot is not null;
            SourceGoalRadio.IsEnabled = hasGoal;
            GoalSourceNote.IsVisible = !hasGoal;

            if (SweepNameBox.Text != controller.SweepName) SweepNameBox.Text = controller.SweepName;
            if (SpeedsBox.Text != controller.SpeedsText) SpeedsBox.Text = controller.SpeedsText;
            if (AnglesBox.Text != controller.AnglesText) AnglesBox.Text = controller.AnglesText;
            if (WaterTempBox.Text != controller.WaterTempText) WaterTempBox.Text = controller.WaterTempText;
            if (DepthBox.Text != controller.DepthText) DepthBox.Text = controller.DepthText;
            SpeedUnitBox.SelectedIndex = controller.SpeedUnit == SweepSpeedUnit.Knots ? 0 : 1;
            SaltWaterCheck.IsChecked = controller.WaterSelection.IsIntermediateSalinity ? null : controller.SaltWater;
            WaterSourceNote.Text = controller.WaterSourceText;
            DepthSetCheck.IsChecked = controller.DepthSet;
            DepthBox.IsEnabled = controller.DepthSet;
            SourceCartesianRadio.IsChecked = controller.SourceKind == SweepRecords.SourceCartesian;
            SourceGoalRadio.IsChecked = controller.SourceKind == SweepRecords.SourceGoalState;
            TierVlmRadio.IsChecked = controller.Tier == SweepRecords.TierVlmStrip;
            TierEstimatorRadio.IsChecked = controller.Tier == SweepRecords.TierEstimator;

            StaleBanner.IsVisible = controller.StalePreviewBanner is not null;
            StaleBannerText.Text = controller.StalePreviewBanner ?? "";
            ValidationBanner.IsVisible = controller.ValidationError is not null;
            ValidationBannerText.Text = controller.ValidationError ?? "";

            QueueButton.IsEnabled = controller.CanQueue;
            bool hasQueued = controller.SelectedExperiment?.Experiment.IsQueued == true;
            OpenInRunButton.IsEnabled = hasQueued;
            QueuedStatusText.Text = controller.SelectedExperiment is { } sel
                ? $"Selected: {sel.Experiment.Name} · {SweepProjection.StatusOf(sel.Experiment, controller.ActiveRunningCaseIndex).BadgeText}"
                : "No queued sweep yet";

            RenderPreview(controller.Preview);
        }
        finally { syncing = false; }
    }

    private void OnInputEdited(bool saltWaterEdited = false)
    {
        if (syncing || controller is null || !controller.HasDraft) return;
        PushInputs(saltWaterEdited);
        controller.RefreshPreview();
    }

    private void PushInputs(bool saltWaterEdited = false)
    {
        if (controller is null) return;
        controller.SweepName = SweepNameBox.Text ?? "";
        controller.SpeedsText = SpeedsBox.Text ?? "";
        controller.AnglesText = AnglesBox.Text ?? "";
        controller.WaterTempText = WaterTempBox.Text ?? "";
        controller.DepthText = DepthBox.Text ?? "";
        controller.SpeedUnit = SpeedUnitBox.SelectedIndex == 0 ? SweepSpeedUnit.Knots : SweepSpeedUnit.MetersPerSecond;
        if (saltWaterEdited && SaltWaterCheck.IsChecked is bool salt)
            controller.SaltWater = salt;
        controller.DepthSet = DepthSetCheck.IsChecked == true;
        controller.SourceKind = SourceGoalRadio.IsChecked == true ? SweepRecords.SourceGoalState : SweepRecords.SourceCartesian;
        controller.Tier = TierEstimatorRadio.IsChecked == true ? SweepRecords.TierEstimator : SweepRecords.TierVlmStrip;
    }

    private void RenderPreview(SweepPreview? preview)
    {
        PreviewRowsHost.Children.Clear();
        if (preview is null)
        {
            PreviewCountText.Text = "Preview blocked — fix highlighted inputs above.";
            EstimateWallText.Text = Labels.SweepEstimatedWallNotRecorded;
            EstimateStorageText.Text = "";
            BasisPreviewText.Text = "";
            return;
        }

        PreviewCountText.Text = $"{preview.Cases.Count} cases · Panels/run: {(preview.PanelsPerRun == 0 ? "0 (closed form)" : preview.PanelsPerRun.ToString(CultureInfo.InvariantCulture))} · {preview.CacheHits} of {preview.Cases.Count} already computed — reused by run key";
        EstimateWallText.Text = preview.EstimatedWallMs is double estMs
            ? string.Create(CultureInfo.InvariantCulture, $"Estimated wall time: ≈ {estMs / 1000.0:0.0} s (from {preview.MeasuredRunSamples} local runs, Inferred)")
            : Labels.SweepEstimatedWallNotRecorded;
        EstimateStorageText.Text = Labels.SweepEstimatedStorage(FormatBytes(preview.EstimatedStorageBytes), FormatBytes(preview.DocumentBytes));
        BasisPreviewText.Text = $"Basis: {preview.BasisLabel} · {preview.NotModelledLabel}";

        var units = controller?.UnitPreferences ?? UnitPreferences.RiderDefault(Units.Metric);
        string speedUnit = Labels.SpeedUnit(units);
        const string cols = "32,88,118,76,92,66,58,58,54";
        PreviewRowsHost.Children.Add(BuildPreviewRow(
            cols,
            isHeader: true,
            "#", $"Speed ({speedUnit})", "α (°) / Load", "q (Pa)", "Re_ref", "h/c", "Fr_h", "σ", "Cache"));

        foreach (var row in preview.Rows)
        {
            string alphaOrLoad = row.AlphaDeg is double a
                ? string.Create(CultureInfo.InvariantCulture, $"{a:0.##}°")
                : row.TargetLoadN is { } load
                    ? FormattableString.Invariant($"Solve ({Labels.Force(load, units):0.#} {Labels.ForceUnit(units)})")
                    : "—";
            string hc = row.Conditions.DepthOverChord.Value is double vHc ? vHc.ToString("0.00", CultureInfo.InvariantCulture) : "Unavail";
            string fr = row.Conditions.FroudeDepth.Value is double vFr ? vFr.ToString("0.00", CultureInfo.InvariantCulture) : "—";
            string sig = row.Conditions.Sigma.Value is double vSig ? vSig.ToString("0.00", CultureInfo.InvariantCulture) : "—";
            PreviewRowsHost.Children.Add(BuildPreviewRow(
                cols,
                isHeader: false,
                (row.CaseIndex + 1).ToString(CultureInfo.InvariantCulture),
                Labels.Speed(row.SpeedMetersPerSecond, units).ToString("0.###", CultureInfo.InvariantCulture),
                alphaOrLoad,
                (row.Conditions.Q.Value ?? 0).ToString("0.0", CultureInfo.InvariantCulture),
                (row.Conditions.ReRef.Value ?? 0).ToString("0.00E+0", CultureInfo.InvariantCulture),
                hc,
                fr,
                sig,
                row.CacheHit ? "Hit" : "New"));
        }
    }

    private static Grid BuildPreviewRow(string colSpec, bool isHeader, params string[] values)
    {
        var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse(colSpec), ColumnSpacing = 8 };
        string cls = isHeader ? "pnl-head" : "pnl-cell";
        for (int i = 0; i < values.Length; i++)
        {
            bool numeric = i is 0 or 1 or 3 or 4 or 5 or 6 or 7;
            var cell = new TextBlock
            {
                Text = values[i],
                Classes = { cls },
                TextAlignment = numeric ? Avalonia.Media.TextAlignment.Right : Avalonia.Media.TextAlignment.Left,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static string FormatBytes(int bytes) =>
        bytes >= 1_000_000
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000_000.0:0.00} MB")
            : string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000.0:0.0} kB");
}
