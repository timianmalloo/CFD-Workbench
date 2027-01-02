using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.CfdRun;

/// <summary>
/// Area 5 CFD Run Pipeline workspace (rail slot 5, docs/design/cfd-run-pipeline.md §6–§7).
/// Displays the 11-state run queue &amp; live status, DR-F3-1 A / DR-F2-3 MeshGate breakdown,
/// DR-F2-1 residuals/forces table with LAB-01 three-part Converged label, Run/Cancel/Retry/Set up a solver
/// controls, and deterministic offline key-free Explain this failure / Preview case diff (AI-01/AI-11).
/// </summary>
public partial class RunWorkspaceView : UserControl
{
    private static readonly CfdRunState[] HappyPathStates =
    [
        CfdRunState.Pending,
        CfdRunState.Readiness,
        CfdRunState.Meshing,
        CfdRunState.MeshGate,
        CfdRunState.Solving,
        CfdRunState.Harvesting,
        CfdRunState.Completed
    ];

    private WorkbenchController? controller;
    private IReadOnlyList<StoredCfdRun> storedRuns = [];
    private IReadOnlyList<CfdRunSummaryView> summaries = [];
    private string? selectedRunId;
    private bool solverReady;
    private string? activeLogExcerpt;
    private CancellationTokenSource? activeRunCts;
    private readonly CfdRunShapeWork shapeWork = new();
    private bool syncingSelection;
    /// <summary>The runs-folder refusal the banner shows, if that is what it shows: a new folder answers it.</summary>
    private string? folderRefused;
    /// <summary>The unreadable Analysis water temperature refusal the banner shows, if that is what it shows: a valid temperature answers it.</summary>
    private string? waterRefused;

    public event Action? SolverSetupRequested;
    public event Action? ConfigureKeyRequested;
    public event Action? OpenRepairedDraftRequested;
    public event Action<StatusReport>? StatusReported;

    /// <summary>
    /// Builds the substrate each Run and Retry uses (FR-009): the workbench's one factory (<see cref="WorkbenchController.CfdSubstrateFactory"/>),
    /// which the guided CFD check uses too. The product default reads Solver setup's facts and builds the production
    /// <see cref="LocalCfdRunSubstrate"/> in the qualified distro; checks inject a stub factory here. Needs a bound workbench.
    /// </summary>
    public ICfdRunSubstrateFactory SubstrateFactory
    {
        get => Bound.CfdSubstrateFactory;
        set => Bound.CfdSubstrateFactory = value;
    }

    private WorkbenchController Bound => controller ?? throw new InvalidOperationException("The Run area is not bound to a workbench.");

    public int DisplayedStateCount => ElevenStatePanel.Children.Count;
    public string? SelectedRunId => selectedRunId;

    internal bool IsMeasuringTipShapes => shapeWork.IsWorking;
    internal TipShapeWorkHandle TipShapeWork => shapeWork.WorkTask;
    internal void StopPendingShapeWork() => shapeWork.Forget();

    /// <summary>The case Run starts; a Retry keeps the selected run's own.</summary>
    private CfdCaseKind SelectedCaseKind => CaseKindBox.SelectedIndex == 1 ? CfdCaseKind.Wing : CfdCaseKind.Section;

    public RunWorkspaceView()
    {
        InitializeComponent();
        ExecutionRouteText.Text = RunCopy.ExecutionRoute;
        SolverTimeAdviceText.Text = RunCopy.SolverTimeAdvice;
        UpdatePipelineStepper(null);

        RunQueueList.SelectionChanged += (_, _) =>
        {
            if (syncingSelection) return;
            if (RunQueueList.SelectedIndex is >= 0 and int idx && idx < summaries.Count)
            {
                selectedRunId = summaries[idx].RunId;
                RenderSelectedRun();
            }
        };

        CaseKindBox.ItemsSource = new[] { RunCopy.SectionCaseChoice, RunCopy.WingCaseChoice };
        CaseKindBox.SelectionChanged += (_, _) => CaseKindNoteText.Text = SelectedCaseKind == CfdCaseKind.Wing ? RunCopy.WingCaseNote : RunCopy.SectionCaseNote;
        CaseKindBox.SelectionChanged += (_, _) => NameRunButton();
        CaseKindBox.SelectedIndex = 0;
        SetUpSolverButton.Click += (_, _) => SolverSetupRequested?.Invoke();
        InspectFieldResultsButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.OpenResultsForRun(selectedRunId);
        RunStudioReturnButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio();
        RunUnitsToggleButton.Click += (_, _) => ToggleDisplayUnits();
        RunButton.Click += async (_, _) => await HandleRunActionAsync(isRetry: false);
        RetrySampleButton.Click += async (_, _) => await HandleRunActionAsync(isRetry: true);
        CancelButton.Click += (_, _) => HandleCancelAction();
        ExplainFailureButton.Click += (_, _) => HandleExplainFailure();
        PreviewCaseDiffButton.Click += (_, _) => HandlePreviewCaseDiff();
        ExplainFailureLiveButton.Click += async (_, _) => await HandleExplainFailureLiveAsync();
        ConfigureKeyButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        OpenRepairedDraftButton.Click += (_, _) => OpenRepairedDraftRequested?.Invoke();
        WireExplainButtons();
        // FR-117: a new runs folder answers a folder refusal, so the refusal it answers goes; the next Run checks the folder again.
        RunsFolderRow.FolderChanged += folder =>
        {
            if (folderRefused is not null && RunRefusalText.Text == folderRefused)
            {
                RunRefusalBanner.IsVisible = false;
                RunRefusalText.Text = "";
            }
            folderRefused = null;
            StatusReported?.Invoke(new StatusReport(RunsFolderRow.ShownFolderText));
        };
        ExplainFailureLiveButton.Content = Assistant.AssistantCopy.RunExplainLiveButton;
        ConfigureKeyButton.Content = Assistant.AssistantCopy.ConfigureKeyButton;
        OpenRepairedDraftButton.Content = Assistant.AssistantCopy.OpenRepairedDraftChip;
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    public void RefreshAssistantStatus()
    {
        var hub = controller?.Assistant;
        bool hasKey = hub?.HasApiKey == true;
        bool ready = hub?.IsReadyForProposals == true;
        ConfigureKeyButton.IsVisible = !hasKey;
        ExplainFailureLiveButton.IsEnabled = ready && SelectedStoredRun() is not null;
        if (hub is not null)
        {
            RunAssistantUsageChipText.Text = Assistant.AssistantCopy.DailyUsageChip(
                hub.DailyRequestsUsedUtc,
                hub.CurrentSettings.DailyRequestCap);
            RunAssistantUsageChip.IsVisible = true;
        }
        else
        {
            RunAssistantUsageChip.IsVisible = false;
        }
        if (!hasKey)
        {
            OfflineNoKeyNoticeText.Text = RunCopy.OfflineNoKeyNotice;
            if (!RunAiNextActionsBar.IsVisible)
                UpdateRunNextActions(RunCopy.OfflineNoKeyNotice, hasRepairedDraft: OpenRepairedDraftButton.IsVisible);
        }
        else if (!ready)
        {
            OfflineNoKeyNoticeText.Text = Assistant.AssistantCopy.UnevaluatedOnThisModel;
            if (!RunAiNextActionsBar.IsVisible)
                UpdateRunNextActions(Assistant.AssistantCopy.UnevaluatedOnThisModel, hasRepairedDraft: OpenRepairedDraftButton.IsVisible);
        }
        else
        {
            OfflineNoKeyNoticeText.Text = $"BYOK assistant ready ({hub!.CurrentSettings.ModelId}). Offline diagnostics remain available.";
        }
    }

    private void WireExplainButtons()
    {
        foreach (var btn in new[] { RunExplainOpenFoamButton, RunExplainMeshGateButton, RunExplainResidualSettlingButton, RunExplainKOmegaSstButton })
            btn.Click += (_, _) => { };

        RunExplainOpenFoamButton.LiveContextProvider = () => SolverReadinessText.Text;
        RunExplainMeshGateButton.LiveContextProvider = () =>
            SelectedStoredRun()?.Run.MeshGate is not null
                ? $"{MeshGateStatusText.Text} · {MeshGateNonOrthoText.Text} · {MeshGateYPlusText.Text}"
                : MeshGateStatusText.Text;
        RunExplainResidualSettlingButton.LiveContextProvider = () =>
            SelectedStoredRun()?.Run.ResidualSummary is not null
                ? $"{ResidualsDropText.Text} · {ForcesClText.Text} · {ForcesCdText.Text}"
                : "No solved residual history recorded on the selected run yet.";
        RunExplainKOmegaSstButton.LiveContextProvider = () => TurbulenceBoundingText.Text;
    }

    private void UpdateRunNextActions(string? diagnosis, bool hasRepairedDraft = false)
    {
        var actions = new List<AiNextActionItem>();
        if (hasRepairedDraft || OpenRepairedDraftButton.IsVisible)
        {
            actions.Add(new AiNextActionItem(
                "Open Repaired Sweep Draft",
                "Switch to Area 4 Experiment Setup to review the newly created repaired draft sweep",
                () => OpenRepairedDraftRequested?.Invoke(),
                IsPrimary: true));
        }

        actions.Add(new AiNextActionItem(
            "Check Solver Setup",
            "Open Guided Solver Setup to verify WSL 2 and OpenFOAM readiness",
            () => SolverSetupRequested?.Invoke(),
            IsPrimary: actions.Count == 0));

        actions.Add(new AiNextActionItem(
            "Edit Geometry in CAD",
            "Switch to 4-view CAD to refine foil planform or section geometry before re-meshing",
            () => this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Cad)));

        if (controller?.Assistant.HasApiKey != true)
        {
            actions.Add(new AiNextActionItem(
                "Configure AI Key",
                "Open Assistant settings to configure a provider API key for live case-diff assistance",
                () => ConfigureKeyRequested?.Invoke()));
        }

        RunAiNextActionsBar.BindActions(actions, diagnosis);
    }

    /// <summary>
    /// Applies a checked <see cref="CfdWorkbench.Core.Assistant.CaseDiffProposal"/> (AI-05) by creating a new Draft
    /// Experiment version (never mutating a Queued experiment) and exposing the "Open repaired draft" jump chip.
    /// </summary>
    public void ApplyCaseDiffProposal(CfdWorkbench.Core.Assistant.CaseDiffProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (controller is not null)
        {
            if (controller.Sweeps.SelectedExperiment is not null)
                controller.Sweeps.NewVersionFromSelected();
            else
                controller.Sweeps.NewSweep();
        }
        CaseDiffResultText.Text = $"New Draft experiment version created for run {proposal.FailedRunId}. Queued experiments unchanged.";
        CaseDiffResultText.IsVisible = true;
        // FR-003 (Ruling 311 Q9): changes[] is consumed as a structured diff, one row per field, not folded into the summary.
        CaseDiffChangesList.ItemsSource = proposal.Changes.Select(change => $"{change.Field} → {change.ValueDisplay}").ToArray();
        CaseDiffChangesList.IsVisible = proposal.Changes.Count > 0;
        OpenRepairedDraftButton.IsVisible = true;
        controller?.RecordAudit(
            area: "run",
            action: "cfd.case_diff_applied",
            outcome: "ok",
            summary: CaseDiffResultText.Text,
            persistInProjectSession: false);
        UpdateRunNextActions(CaseDiffResultText.Text, hasRepairedDraft: true);
    }

    internal static CfdWorkbench.Core.Assistant.AssistantValidationInput BuildCaseDiffValidationInput(
        string failedRunId,
        string? selectedExperimentId,
        bool? selectedExperimentIsQueued) =>
        new(
            CfdWorkbench.Core.Assistant.AssistantArea.Run,
            CfdWorkbench.Core.Assistant.AssistantProposalKind.CaseDiff,
            TargetExperimentIsQueued: selectedExperimentIsQueued ?? true,
            FailedRunId: failedRunId,
            TargetExperimentId: string.IsNullOrWhiteSpace(selectedExperimentId) ? "exp-draft" : selectedExperimentId.Trim());

    private async Task HandleExplainFailureLiveAsync()
    {
        var run = SelectedStoredRun()?.Run;
        if (run is null || controller is null) return;
        var excerpts = string.IsNullOrWhiteSpace(activeLogExcerpt)
            ? Array.Empty<CfdWorkbench.Core.Assistant.UntrustedExcerpt>()
            : [new CfdWorkbench.Core.Assistant.UntrustedExcerpt("solver-log", "lines:1-50", activeLogExcerpt)];
        var selectedExperiment = controller.Sweeps.SelectedExperiment?.Experiment;
        var valInput = BuildCaseDiffValidationInput(
            failedRunId: run.RunId,
            selectedExperimentId: selectedExperiment?.Id,
            selectedExperimentIsQueued: selectedExperiment?.IsQueued);
        var preview = await controller.Assistant.PreparePreviewAsync(
            new CfdWorkbench.Analysis.Assistant.AssistantPreviewRequest(
                CfdWorkbench.Core.Assistant.AssistantArea.Run,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.CaseDiff,
                "Analyze the failed CFD run and propose a typed case-diff creating a Draft experiment version.",
                $"Propose repair for failed run {run.RunId}.",
                Excerpts: excerpts,
                ValidationContext: valInput));
        if (!preview.Allowed || preview.Prepared is null)
        {
            CaseDiffResultText.Text = preview.Message ?? Assistant.AssistantCopy.NoKeyNotice;
            CaseDiffResultText.IsVisible = true;
            UpdateRunNextActions(CaseDiffResultText.Text);
            return;
        }

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            var dlg = new Assistant.AssistantConsentPreviewDialog(
                controller.Assistant,
                preview.Prepared,
                valInput)
            {
                RequestedThemeVariant = owner.ActualThemeVariant
            };
            await dlg.ShowDialog(owner);
            if (dlg.Accepted && dlg.ExecutionResult?.Validation?.CaseDiff is { } diff)
            {
                ApplyCaseDiffProposal(diff);
            }
            else
            {
                string terminalNote = dlg.ExecutionResult?.Validation?.DisplayText
                    ?? dlg.ExecutionResult?.ErrorMessage
                    ?? "Assistant failure check ended without applying a case diff. Offline diagnostics remain available.";
                UpdateRunNextActions(terminalNote);
            }
        }
    }

    public void Bind(WorkbenchController workbenchController, bool isSolverReady)
    {
        ArgumentNullException.ThrowIfNull(workbenchController);
        if (!ReferenceEquals(controller, workbenchController))
        {
            if (controller is not null)
                controller.UnitsChanged -= OnControllerUnitsChanged;
            controller = workbenchController;
            controller.UnitsChanged += OnControllerUnitsChanged;
        }
        solverReady = isSolverReady;
        RefreshFromController();
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (controller is not null)
        {
            controller.UnitsChanged -= OnControllerUnitsChanged;
            controller.UnitsChanged += OnControllerUnitsChanged;
        }
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (controller is not null)
            controller.UnitsChanged -= OnControllerUnitsChanged;
        shapeWork.Forget();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && !IsVisible)
            shapeWork.Forget();
    }

    private void OnControllerUnitsChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            RefreshFromController();
        else
            Dispatcher.UIThread.Post(RefreshFromController);
    }

    private void ToggleDisplayUnits()
    {
        if (controller is null) return;
        controller.AnalysisUnits = controller.AnalysisUnits == CfdWorkbench.Analysis.Units.Metric
            ? CfdWorkbench.Analysis.Units.Imperial
            : CfdWorkbench.Analysis.Units.Metric;
    }

    private static string FormatUnitsToggleLabel(UnitPreferences prefs)
    {
        string sys = prefs.System == CfdWorkbench.Analysis.Units.Imperial ? "Imperial" : "Metric";
        return $"{sys} ({CfdWorkbench.Analysis.Labels.ForceUnit(prefs)}, {CfdWorkbench.Analysis.Labels.SpeedUnit(prefs)})";
    }

    public void RefreshFromController()
    {
        if (controller is null) return;

        controller.SyncProjectWaterIfNotUserEdited();
        var waterSelection = controller.AnalysisWaterSelection;
        if (controller.AnalysisUnreadableWaterTempText is { } badTemp)
        {
            RunWaterText.Text = $"Water: {CfdWorkbench.Analysis.Labels.WaterKindLabel(waterSelection.Water.SalinityGPerKg)} ({CfdWorkbench.Analysis.Labels.WaterFieldSourceLabel(waterSelection.SalinitySource)}). {RunCopy.UnreadableWaterTemperature(badTemp)}";
        }
        else
        {
            RunWaterText.Text = "Water: " + CfdWorkbench.Analysis.Labels.WaterSource(waterSelection);
            if (waterRefused is not null && RunRefusalText.Text == waterRefused)
            {
                RunRefusalBanner.IsVisible = false;
                RunRefusalText.Text = "";
            }
            waterRefused = null;
        }

        var prefs = controller.UnitPreferences;
        RunUnitsToggleButton.Content = FormatUnitsToggleLabel(prefs);

        SolverReadinessText.Text = solverReady
            ? RunCopy.SolverReadyBadge
            : SubstrateFactory.Qualify() is null ? RunCopy.SolverFoundBadge : RunCopy.SolverNotReadyBadge;
        bool hasFoil = controller.Inspection is not null;
        RunButton.IsEnabled = hasFoil && activeRunCts is null;
        CancelButton.IsEnabled = activeRunCts is not null;

        CfdLedger ledger = hasFoil ? controller.ReadCfdLedger() : new CfdLedger([], [], []);
        storedRuns = ledger.Runs;
        var session = hasFoil ? controller.ActiveSession : null;
        var question = shapeWork.Prepare(session, storedRuns);
        summaries = CfdRunProjection.ProjectLedger(ledger, session, r => shapeWork.Lookup(r, session));
        NameRunButton();

        QueueSummaryText.Text = string.Create(CultureInfo.InvariantCulture,
            $"{summaries.Count} {(summaries.Count == 1 ? "run" : "runs")} recorded");
        EmptyQueueText.IsVisible = summaries.Count == 0;

        syncingSelection = true;
        try
        {
            RunQueueList.ItemsSource = BuildQueueRows(prefs, session);

            if (summaries.Count == 0)
            {
                selectedRunId = null;
                RunQueueList.SelectedIndex = -1;
            }
            else
            {
                int idx = selectedRunId is null
                    ? summaries.Count - 1
                    : summaries.ToList().FindIndex(s => string.Equals(s.RunId, selectedRunId, StringComparison.Ordinal));
                if (idx < 0) idx = summaries.Count - 1;
                selectedRunId = summaries[idx].RunId;
                RunQueueList.SelectedIndex = idx;
            }
        }
        finally
        {
            syncingSelection = false;
        }

        RenderSelectedRun();
        shapeWork.StartFor(this, controller, "run", question, storedRuns, selectedRunId, OnShapeItemReady);
    }

    private string[] BuildQueueRows(UnitPreferences prefs, AuthoringSession? session) =>
        summaries.Select((s, i) => CfdRunShape.WithShapeStatus(
            string.Create(CultureInfo.InvariantCulture,
                $"{s.RunKey12} · {(storedRuns[i].Run.Section is null ? "3D wing" : "2D section")} · α {s.AlphaDeg:0.#}° · V {CfdWorkbench.Analysis.Labels.Speed(s.SpeedMs, prefs):0.##} {CfdWorkbench.Analysis.Labels.SpeedUnit(prefs)} · {s.StateDisplay}"),
            storedRuns[i].Run,
            shapeWork.Lookup(storedRuns[i].Run, session))).ToArray();

    private void OnShapeItemReady(CfdRunShapeKey key)
    {
        if (controller?.Inspection is null) return;
        var session = controller.ActiveSession;
        var updated = summaries.ToArray();
        int selectedIdx = -1;
        bool anyChanged = false;
        for (int i = 0; i < storedRuns.Count && i < updated.Length; i++)
        {
            var run = storedRuns[i].Run;
            if (CfdRunShape.KeyOf(run) != key) continue;
            var lookup = shapeWork.Lookup(run, session);
            updated[i] = updated[i] with
            {
                ConvergedLabel = CfdRunProjection.ConvergedLabel(run, storedRuns[i].Integrity == CfdRecordIntegrity.Intact, lookup.Shape),
                ShapeLine = CfdRunShape.ShapeLabel(run, lookup)
            };
            anyChanged = true;
            if (string.Equals(run.RunId, selectedRunId, StringComparison.Ordinal)) selectedIdx = i;
        }
        if (!anyChanged) return;
        summaries = updated;
        syncingSelection = true;
        try { int idx = RunQueueList.SelectedIndex; RunQueueList.ItemsSource = BuildQueueRows(controller.UnitPreferences, session); RunQueueList.SelectedIndex = idx; }
        finally { syncingSelection = false; }
        if (selectedIdx < 0) return;
        ConvergedBanner.IsVisible = !string.IsNullOrWhiteSpace(summaries[selectedIdx].ConvergedLabel);
        ConvergedLabelText.Text = summaries[selectedIdx].ConvergedLabel ?? "";
        ShapeLineText.IsVisible = summaries[selectedIdx].ShapeLine is not null;
        ShapeLineText.Text = summaries[selectedIdx].ShapeLine ?? "";
        _ = RenderClassAsync(storedRuns[selectedIdx].Run, arrived: true);   // its card names the distance, too
    }

    public void SelectRun(string runId)
    {
        selectedRunId = runId;
        int idx = summaries.ToList().FindIndex(s => string.Equals(s.RunId, runId, StringComparison.Ordinal));
        if (idx >= 0)
        {
            syncingSelection = true;
            try { RunQueueList.SelectedIndex = idx; }
            finally { syncingSelection = false; }
        }
        RenderSelectedRun();
    }

    public void SetLogExcerptForInspection(string? redactedLogExcerpt) => activeLogExcerpt = redactedLogExcerpt;

    private void RenderSelectedRun()
    {
        int idx = selectedRunId is null
            ? -1
            : summaries.ToList().FindIndex(s => string.Equals(s.RunId, selectedRunId, StringComparison.Ordinal));

        if (idx < 0 || idx >= storedRuns.Count)
        {
            SelectedRunStateText.Text = RunCopy.NoRunSelectedNote;
            BackendPinText.Text = "";
            IntegrityWarningBanner.IsVisible = false;
            ConvergedBanner.IsVisible = false;
            RetrySampleButton.IsEnabled = false;
            ExplainFailureButton.IsEnabled = false;
            PreviewCaseDiffButton.IsEnabled = false;
            UpdatePipelineStepper(null);
            ShapeLineText.IsVisible = false;
            ShowClass(null);
            RenderMeshGate(null, "Not evaluated");
            RenderResiduals(null, null);
            RenderCase(null, intact: false);
            RefreshAssistantStatus();
            return;
        }

        var summary = summaries[idx];
        var stored = storedRuns[idx];
        var run = stored.Run;

        SelectedRunStateText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Run {summary.RunKey12} — {summary.StateDisplay}");
        BackendPinText.Text = summary.BackendLabel;

        UpdatePipelineStepper(run);

        IntegrityWarningBanner.IsVisible = summary.IntegrityWarning is not null;
        IntegrityWarningText.Text = summary.IntegrityWarning ?? "";

        ConvergedBanner.IsVisible = !string.IsNullOrWhiteSpace(summary.ConvergedLabel);
        ConvergedLabelText.Text = summary.ConvergedLabel ?? "";
        ShapeLineText.IsVisible = summary.ShapeLine is not null;
        ShapeLineText.Text = summary.ShapeLine ?? "";
        _ = RenderClassAsync(run);

        RetrySampleButton.IsEnabled = activeRunCts is null && CfdRunStateMachine.IsTerminal(summary.State);
        ExplainFailureButton.IsEnabled = true;
        PreviewCaseDiffButton.IsEnabled = true;

        RenderMeshGate(run.MeshGate, summary.MeshGateLabel);
        RenderResiduals(summary.ResidualSummary, run.Resources, isSection: run.Section is not null, run: run);
        RenderCase(run, stored.Integrity == CfdRecordIntegrity.Intact);
        RefreshAssistantStatus();
    }

    /// <summary>
    /// The run's class, the sentences beside its result, and the card of its mesh. Of a run saved before the class it is worked out off this thread. Its tip
    /// is never measured here: that is <see cref="shapeWork"/>'s, and its word comes with <paramref name="arrived"/>.
    /// </summary>
    private async Task RenderClassAsync(CfdRunRecord run, bool arrived = false)
    {
        var open = controller?.ActiveSession;
        if (CfdRunClass.IsRecorded(run)) { ShowClass(CfdRunClass.Of(run, open, shapeWork.Lookup(run, open))); return; }
        if (!arrived) ShowClass(null);
        await Task.Run(() => CfdRunClass.Of(run, open, default(CfdRunShapeLookup)));   // the class is known from here on
        if (selectedRunId == run.RunId && ReferenceEquals(controller?.ActiveSession, open)) ShowClass(CfdRunClass.Of(run, open, shapeWork.Lookup(run, open)));
    }

    private void ShowClass(CfdRunClassView? known)
    {
        FoilClassText.IsVisible = known?.ClassLine is not null;
        FoilClassText.Text = known?.ClassLine is { } line ? $"{MeshCardCopy.FoilClassTitle}: {line}" : "";
        ClassNotesText.IsVisible = known is { Notes.Count: > 0 };
        ClassNotesText.Text = string.Join(" ", known?.Notes ?? []);
        MeshCardPanel.IsVisible = known?.Card is not null;
        MeshCardParts.Children.Clear();
        foreach (var (title, text) in known?.Card?.Parts ?? [])
        {
            MeshCardParts.Children.Add(new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            MeshCardParts.Children.Add(new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }
    }

    /// <summary>What the run's case is and, for a 2D-section run (Ruling 317), its Cl and Cd against the independent reference, when one matches.</summary>
    private void RenderCase(CfdRunRecord? run, bool intact)
    {
        var readout = run is null ? null : RunCopy.CaseReadoutOf(run, intact);
        CaseLabelText.IsVisible = readout is not null;
        CaseLabelText.Text = readout?.CaseLabel ?? "";
        ReferenceClText.IsVisible = readout?.ClLine is not null;
        ReferenceClText.Text = readout?.ClLine ?? "";
        ReferenceCdText.IsVisible = readout?.CdLine is not null;
        ReferenceCdText.Text = readout?.CdLine ?? "";
    }

    private readonly Dictionary<CfdRunState, Border> statePills = new();

    private void UpdatePipelineStepper(CfdRunRecord? run)
    {
        var active = run?.CurrentState;
        var events = run?.Events;
        if (statePills.Count == 0)
        {
            foreach (var state in HappyPathStates)
            {
                string label = state == CfdRunState.MeshGate ? "Mesh gate" : state.ToString();
                var text = new TextBlock { Text = label };
                var pill = new Border
                {
                    Classes = { "run-step-pill" },
                    Child = text
                };
                statePills[state] = pill;
                ElevenStatePanel.Children.Add(pill);
            }
        }

        HashSet<CfdRunState>? reached = events is null
            ? null
            : new HashSet<CfdRunState>(events.Select(e => e.State));

        foreach (var state in HappyPathStates)
        {
            bool isCurrent = active == state;
            bool isReached = !isCurrent && reached is not null && reached.Contains(state);
            var pill = statePills[state];
            pill.Classes.Set("active", isCurrent);
            pill.Classes.Set("reached", isReached);
        }

        bool failed = active == CfdRunState.Failed;
        bool warning = active is CfdRunState.CompletedResidualNotMet or CfdRunState.Cancelled or CfdRunState.Unsupported;
        TerminalStatusBadgeText.Text = run is not null && (failed || warning) ? CfdRunProjection.StateDisplay(run, compact: true) : "";
        TerminalStatusBadge.Classes.Set("danger", failed);
        TerminalStatusBadge.Classes.Set("warning", warning);
        TerminalStatusBadge.IsVisible = failed || warning;
    }

    /// <summary>How a run's y+ p95 was measured (FR-072, plan item 24), in the words shown beside the value; a record older than the field says so.</summary>
    internal static string YPlusP95BasisWords(string? basis) => basis switch
    {
        YPlusP95Bases.AreaWeighted => "p95 area-weighted over the wall", // COPY-1127
        YPlusP95Bases.Max => "p95 is the maximum: no wall sample was written", // COPY-1128
        YPlusP95Bases.Table => "p95 from the solver's y+ table", // COPY-1129
        _ => "how p95 was measured was not recorded", // COPY-1130
    };

    private static string Shown(double? value, string format, string unit = "") => value is { } v ? v.ToString(format, CultureInfo.InvariantCulture) + unit : "Not recorded";

    private void RenderMeshGate(MeshGateResult? gate, string label)
    {
        MeshGateStatusText.Text = label;
        if (gate is null)
        {
            MeshGateScreenOnlyBanner.IsVisible = false;
            MeshGateNonOrthoText.Text = "Non-orthogonality: Not recorded";
            MeshGateInternalSkewText.Text = "Internal skewness: Not recorded";
            MeshGateBoundarySkewText.Text = "Boundary skewness: Not recorded";
            MeshGateDeterminantText.Text = "Cell determinant: Not recorded";
            MeshGateLayerCoverageText.Text = "Layer coverage: Not recorded";
            MeshGateYPlusText.Text = "y+ (p95 / max): Not recorded";
            MeshGateFailuresList.IsVisible = false;
            MeshGateFailuresList.ItemsSource = Array.Empty<string>();
            return;
        }

        MeshGateScreenOnlyBanner.IsVisible = gate.IsScreenOnly;
        MeshGateScreenOnlyText.Text = gate.IsScreenOnly ? RunCopy.ScreenOnlyNotice : "";

        MeshGateNonOrthoText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Non-orthogonality: {Shown(gate.MaxNonOrthogonalityDeg, "0.0", "°")} (limit <= 70°)");
        MeshGateInternalSkewText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Internal skewness: {Shown(gate.MaxInternalSkewness, "0.00")} (limit <= 4.0)");
        MeshGateBoundarySkewText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Boundary skewness: {Shown(gate.MaxBoundarySkewness, "0.00")} (limit <= 20.0)");
        MeshGateDeterminantText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Cell determinant: layer {gate.MinCellDeterminantLayer:0.0e+00} / core {gate.MinCellDeterminantCore:0.0e+00} (reported only, not a limit)");
        MeshGateLayerCoverageText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Layer coverage: >=20 on {gate.LayerCoverage20PlusFraction * 100:0.0}% / >=10 on {gate.LayerCoverage10PlusFraction * 100:0.0}%");
        MeshGateYPlusText.Text = gate.YPlusP95 is { } p95 && gate.YPlusMax is { } max
            ? string.Create(CultureInfo.InvariantCulture, $"y+ (p95 / max): {p95:0.00} / {max:0.00} ({YPlusP95BasisWords(gate.YPlusP95Basis)}) · {WallTreatmentText.OfBranch(gate.Branch)}")
            : "y+ (p95 / max): Not recorded";

        if (gate.Failures.Count > 0)
        {
            MeshGateFailuresList.ItemsSource = gate.Failures
                .Select(f => string.Create(CultureInfo.InvariantCulture, $"{f.Measure}: {(MeshFailureState.WasMeasured(f) ? f.Observed.ToString("G4", CultureInfo.InvariantCulture) : "not measured")} vs {f.Threshold:G4} — {f.Message}"))
                .ToArray();
            MeshGateFailuresList.IsVisible = true;
        }
        else
        {
            MeshGateFailuresList.ItemsSource = Array.Empty<string>();
            MeshGateFailuresList.IsVisible = false;
        }
    }

    /// <summary>The FR-075 line: how far the forces still are from their settled values, or why that is not known.</summary>
    private static string DriftToCome(ResidualSummary summary, bool isSection)
    {
        if (summary.ClDriftToCome is { } cl && summary.CdDriftToCome is { } cd)
            return string.Create(CultureInfo.InvariantCulture,
                $"Drift to come: {(isSection ? "Cl" : "CL")} {cl:0.0e+00} / {(isSection ? "Cd" : "CD")} {cd:0.0e+00} (limits {summary.ClHalfBandCap:0.0e+00} / {summary.CdHalfBandCap:0.0e+00})");
        return summary.CriterionMet
            ? "Drift to come: Not checked (run saved before this check)"
            : "Drift to come: Not known (the forces are not settling, or the run is too short to tell)";
    }

    private void RenderResiduals(ResidualSummary? summary, CfdRunResources? resources, bool isSection = false, CfdRunRecord? run = null)
    {
        // A 2D-section run's coefficients are section coefficients (Aref = chord x depth), and its moment is about the leading
        // edge, the section's origin (CFD lens F4); a wing run keeps CL, CD and CM, its moment about the frame's origin.
        var (cl, cd, cm) = isSection
            ? ("Cl (window mean)", "Cd (window mean)", "Cm about the leading edge (window mean)")
            : ("CL (window)", "CD (window)", "CM about the frame origin (window)");
        if (summary is null)
        {
            ResidualsDropText.Text = "Residual drop: Not recorded";
            ForcesClText.Text = $"{cl}: Not recorded";
            ForcesCdText.Text = $"{cd}: Not recorded";
            ForcesCmText.Text = $"{cm}: Not recorded";
            WindowUiText.Text = "Half-bands U_I: Not recorded";
            DriftToComeText.Text = "Drift to come: Not recorded";
            TurbulenceBoundingText.Text = "Turbulence bounding: Not recorded";
            ForcesDimensionalText.Text = "";
            ForcesDimensionalText.IsVisible = false;
        }
        else
        {
            ResidualsDropText.Text = string.Create(CultureInfo.InvariantCulture,
                $"Residual drop: {summary.MaxInitialResidualRatio:0.0e+00} (target <= 1.0e-03)");
            ForcesClText.Text = string.Create(CultureInfo.InvariantCulture, $"{cl}: {summary.ClWindowMean:0.000}");
            ForcesCdText.Text = string.Create(CultureInfo.InvariantCulture, $"{cd}: {summary.CdWindowMean:0.0000}");
            ForcesCmText.Text = string.Create(CultureInfo.InvariantCulture, $"{cm}: {summary.CmWindowMean:0.000}");
            WindowUiText.Text = string.Create(CultureInfo.InvariantCulture,
                $"Half-bands U_I: {(isSection ? "Cl" : "CL")} {summary.ClHalfBandUi:0.0e+00} / {(isSection ? "Cd" : "CD")} {summary.CdHalfBandUi:0.0e+00} (W={summary.AveragingWindowIterations})");
            DriftToComeText.Text = DriftToCome(summary, isSection);
            TurbulenceBoundingText.Text = summary.TurbulenceBoundingCountInWindow is { } bounded
                ? string.Create(CultureInfo.InvariantCulture, $"Turbulence bounding: {bounded} event(s)")
                : "Turbulence bounding: Not recorded";

            if (!isSection && run is not null && run.Reference.SRef > 0 && double.IsFinite(run.Op.Speed) && run.Op.Speed > 0)
            {
                var prefs = controller?.UnitPreferences ?? UnitPreferences.RiderDefault(CfdWorkbench.Analysis.Units.Metric);
                double qS = 0.5 * run.Water.Rho * run.Op.Speed * run.Op.Speed * run.Reference.SRef;
                double liftShown = CfdWorkbench.Analysis.Labels.Force(summary.ClWindowMean * qS, prefs);
                double dragShown = CfdWorkbench.Analysis.Labels.Force(summary.CdWindowMean * qS, prefs);
                string forceUnit = CfdWorkbench.Analysis.Labels.ForceUnit(prefs);
                double speedShown = CfdWorkbench.Analysis.Labels.Speed(run.Op.Speed, prefs);
                string speedUnit = CfdWorkbench.Analysis.Labels.SpeedUnit(prefs);
                ForcesDimensionalText.Text = string.Create(CultureInfo.InvariantCulture,
                    $"Total forces at V {speedShown:0.##} {speedUnit}: Lift {liftShown:0.#} {forceUnit} · Drag {dragShown:0.##} {forceUnit}");
                ForcesDimensionalText.IsVisible = true;
            }
            else
            {
                ForcesDimensionalText.Text = "";
                ForcesDimensionalText.IsVisible = false;
            }
        }

        ResourcesText.Text = resources is null ? RunCopy.RunResourcesUnavailable : RunCopy.RunResources(resources);
    }

    /// <summary>
    /// The run button of a wing whose tip the mesh would square off names that, in place of the plain start (Ruling 436). The measure takes a
    /// second or two and is made off this thread once a wing; a run asked for before it is known waits for it.
    /// </summary>
    private void NameRunButton()
    {
        var squared = SelectedCaseKind == CfdCaseKind.Wing ? controller?.SquaredTip : null;
        SetupClassText.Text = SelectedCaseKind == CfdCaseKind.Wing ? controller?.FoilClassLine : null;
        SetupClassText.IsVisible = !string.IsNullOrEmpty(SetupClassText.Text);
        runOffer = squared is null ? null : controller!.SquaredTipOffer;
        RunButton.Content = squared is null ? "Run" : WingShapeCopy.SolveSquared(squared);
        Avalonia.Automation.AutomationProperties.SetName(RunButton, squared is null ? "Run CFD case" : WingShapeCopy.SolveSquared(squared));
        if (squared is null && SelectedCaseKind == CfdCaseKind.Wing && controller is { } open) _ = MeasureAsync(open);

        async Task MeasureAsync(WorkbenchController measured)
        {
            bool changed = await ShownAsync(measured.MeasureTipAsync());
            if (changed && ReferenceEquals(controller, measured)) NameRunButton();
        }
    }

    /// <summary>The line under the buttons says that the tip is being compared while it is; a run's own progress keeps the line.</summary>
    private async Task<bool> ShownAsync(Task<bool> measure)
    {
        if (measure.IsCompleted || activeRunCts is not null) return await measure;
        RunProgressText.Text = WingShapeCopy.Measuring;
        RunProgressText.IsVisible = true;
        try { return await measure; }
        finally { if (activeRunCts is null) RunProgressText.IsVisible = false; }
    }

    /// <summary>What the run button says now; pressed, that is what the person agreed to.</summary>
    private SquaredTipConsent? runOffer;

    private async Task HandleRunActionAsync(bool isRetry)
    {
        // What the button said when it was pressed is what the person asked for; a Retry asks for what its run was solved with.
        var squaredTip = isRetry ? SelectedStoredRun() is { } retried ? SquaredTipConsent.Of(retried) : null : runOffer;
        if (controller is null || controller.Inspection is null)
        {
            StatusReported?.Invoke(new StatusReport("Open a foil before starting a CFD run.", ReportKind.Warning));
            return;
        }
        if (activeRunCts is not null)
        {
            return;
        }
        // Each solve uses 16 cores, and one Studio started is stopped in Studio.
        if (controller.CfdRunInProgress)
        {
            RunRefusalBanner.IsVisible = true;
            RunRefusalText.Text = RunCopy.AlreadyRunning;
            StatusReported?.Invoke(new StatusReport(RunCopy.AlreadyRunning, ReportKind.Warning));
            return;
        }
        var priorRun = isRetry ? SelectedStoredRun()?.Run : null;
        if (priorRun is null) controller.SyncProjectWaterIfNotUserEdited();
        if (priorRun is null && controller.AnalysisUnreadableWaterTempText is { } badTemp)
        {
            string badTempRefusal = RunCopy.UnreadableWaterTemperature(badTemp);
            waterRefused = badTempRefusal;
            RunRefusalBanner.IsVisible = true;
            RunRefusalText.Text = badTempRefusal;
            controller.RecordAudit(
                area: "run",
                action: "cfd.start",
                outcome: "refused",
                summary: badTempRefusal,
                errorCode: "ANA-INPUT-WATER",
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport(badTempRefusal, ReportKind.Warning));
            return;
        }
        // Ruling 342: the 3D wing at a speed too fast for its mesh in this water is refused before anything is staged, a Retry of one too.
        bool wing = priorRun is null ? SelectedCaseKind == CfdCaseKind.Wing : priorRun.Section is null;
        var (op, water) = priorRun is null ? (controller.AnalysisOperatingPoint, controller.AnalysisWater) : (priorRun.Op, priorRun.Water);
        var prefs = controller.UnitPreferences;
        var unit = (prefs.SpeedMode == SpeedUnitMode.Knots || prefs.System == CfdWorkbench.Analysis.Units.Imperial)
            ? SpeedUnit.Knots
            : SpeedUnit.MetresPerSecond;
        string? refused = wing ? RunSetupRefusals.SpeedRefusal(op.Speed, water, unit, op.AlphaDeg) : null;
        CfdSubstrateChoice? choice = null;
        if (refused is null && wing && !isRetry && squaredTip is null)
        {
            RunButton.IsEnabled = false;
            try { await ShownAsync(controller.MeasureTipAsync()); }
            finally { RunButton.IsEnabled = true; }
            NameRunButton();
            if (controller.SquaredTip is { } squared) refused = WingShapeCopy.Refusal(squared);
        }
        if (refused is null)
        {
            try { choice = SubstrateFactory.Create(); }
            catch (ContractError folder) when (RunSetupRefusals.IsRunsFolderCode(folder.Code)) { refused = folder.Reason; folderRefused = refused; }
        }
        if (refused is not null)
        {
            RunRefusalBanner.IsVisible = true;
            RunRefusalText.Text = refused;
            controller.RecordAudit(
                area: "run",
                action: isRetry ? "cfd.retry" : "cfd.start",
                outcome: "refused",
                summary: refused,
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport(refused, ReportKind.Warning));
            return;
        }
        RunRefusalBanner.IsVisible = !choice!.Qualified;
        RunRefusalText.Text = choice.Refusal is { } refusal ? RunCopy.Refusal(refusal) : "";
        if (!choice.Qualified)
        {
            controller.RecordAudit(
                area: "run",
                action: isRetry ? "cfd.retry" : "cfd.start",
                outcome: "refused",
                summary: RunRefusalText.Text,
                errorCode: choice.Refusal?.ToString(),
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport(RunRefusalText.Text, ReportKind.Warning));
            return;
        }

        // Ruling 333 D6: every surface that starts a run states what its start trimmed; a start that trimmed nothing clears the last line.
        RetentionNoteText.Text = choice.RetentionNote ?? "";
        RetentionNoteText.IsVisible = choice.RetentionNote is { Length: > 0 };

        var cts = new CancellationTokenSource();
        activeRunCts = cts;
        RunButton.IsEnabled = false;
        RetrySampleButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        CaseKindBox.IsEnabled = false;
        StatusReported?.Invoke(new StatusReport(isRetry ? "Retrying CFD sample…" : "Starting CFD run…"));
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        // Posted to this thread; a late report of a finished run is dropped, so the line never outlives its run.
        var progress = new Progress<CfdRunProgress>(now =>
        {
            if (!ReferenceEquals(activeRunCts, cts)) return;
            RunProgressText.Text = RunCopy.Progress(now, elapsed.Elapsed);
            RunProgressText.IsVisible = true;
        });

        try
        {
            var outcome = await controller.RunCfdCaseAsync(choice.Substrate!, SelectedCaseKind, priorRun, progress, cts.Token, squaredTip);

            selectedRunId = outcome.Run.RunId;
            var lastEvent = outcome.Run.Events[^1];
            string display = CfdRunProjection.StateDisplay(outcome.Run);
            ReportKind kind = outcome.Run.CurrentState switch
            {
                CfdRunState.Completed => ReportKind.Info,
                CfdRunState.Failed => ReportKind.Error,
                _ => ReportKind.Warning
            };
            string finishedSummary = $"CFD run {outcome.Run.RunKey[..12]} finished: {display}";
            controller.RecordAudit(
                area: "run",
                action: isRetry ? "cfd.retry" : "cfd.complete",
                outcome: outcome.Run.CurrentState == CfdRunState.Completed ? "ok" : outcome.Run.CurrentState.ToString().ToLowerInvariant(),
                summary: finishedSummary,
                errorCode: outcome.Run.CurrentState == CfdRunState.Completed ? null : lastEvent.Code,
                durationMs: elapsed.Elapsed.TotalMilliseconds,
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport(finishedSummary, kind));
        }
        catch (OperationCanceledException)
        {
            controller.RecordAudit(
                area: "run",
                action: "cfd.cancel",
                outcome: "cancelled",
                summary: "CFD run cancelled.",
                durationMs: elapsed.Elapsed.TotalMilliseconds,
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport("CFD run cancelled.", ReportKind.Warning));
        }
        catch (ContractError err) when (err.Code == CfdCaseRun.RetryChanged)
        {
            RunRefusalBanner.IsVisible = true;
            RunRefusalText.Text = err.Reason;
            controller.RecordAudit(
                area: "run",
                action: "cfd.retry",
                outcome: "refused",
                summary: err.Reason ?? err.Code,
                errorCode: err.Code,
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport(err.Reason!, ReportKind.Warning));
        }
        catch (ContractError err)
        {
            controller.RecordAudit(
                area: "run",
                action: "cfd.error",
                outcome: "failed",
                summary: err.Reason ?? err.Code,
                errorCode: err.Code,
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport($"CFD run failed: {err.Reason ?? err.Code}", ReportKind.Error));
        }
        catch (Exception ex)
        {
            controller.RecordAudit(
                area: "run",
                action: "cfd.error",
                outcome: "failed",
                summary: ex.Message,
                persistInProjectSession: false);
            StatusReported?.Invoke(new StatusReport($"CFD run failed: {ex.Message}", ReportKind.Error));
        }
        finally
        {
            if (ReferenceEquals(activeRunCts, cts))
                activeRunCts = null;
            cts.Dispose();
            RunProgressText.IsVisible = false;
            CaseKindBox.IsEnabled = true;
            CancelButton.IsEnabled = false;
            RunButton.IsEnabled = controller?.Inspection is not null;
            RefreshFromController();
        }
    }

    private void HandleCancelAction()
    {
        var cts = activeRunCts;
        if (cts is null) return;
        CancelButton.IsEnabled = false;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
        StatusReported?.Invoke(new StatusReport("CFD run cancellation requested."));
    }

    private void HandleExplainFailure()
    {
        var run = SelectedStoredRun()?.Run;
        if (run is null) return;

        var explanation = CfdRunProjection.ExplainFailure(run, activeLogExcerpt);
        FailureExplanationSummaryText.Text = explanation.Summary;
        FailureExplanationSummaryText.IsVisible = true;
        FailureNextStepText.Text = $"Next step: {explanation.SuggestedNextStep}";
        FailureNextStepText.IsVisible = true;
        FailureCitedLinesText.Text = explanation.CitedLineNumbers.Count > 0
            ? "Cited log lines: " + string.Join(", ", explanation.CitedLineNumbers)
            : "Cited log lines: None (no log excerpt lines flagged)";
        FailureCitedLinesText.IsVisible = true;
        controller?.RecordAudit(
            area: "run",
            action: "cfd.explain_failure",
            outcome: "ok",
            summary: explanation.Summary,
            persistInProjectSession: false);
        UpdateRunNextActions(explanation.Summary);
    }

    private void HandlePreviewCaseDiff()
    {
        var run = SelectedStoredRun()?.Run;
        if (run is null) return;

        try
        {
            var proposal = new CaseDiffProposal(
                SourceRunId: run.RunId,
                MaxIterations: 2500,
                SurfaceLayers: 24,
                ExpansionRatio: 1.15,
                LogNote: activeLogExcerpt);
            var result = CfdRunProjection.ValidateCaseDiffProposal(proposal, experimentIsQueued: false);
            CaseDiffResultText.Text = result.Summary;
            CaseDiffResultText.IsVisible = true;
            UpdateRunNextActions(result.Summary);
        }
        catch (ContractError err)
        {
            CaseDiffResultText.Text = err.Reason ?? err.Code;
            CaseDiffResultText.IsVisible = true;
            UpdateRunNextActions(CaseDiffResultText.Text);
        }
    }

    private StoredCfdRun? SelectedStoredRun()
    {
        if (selectedRunId is null) return null;
        for (int i = 0; i < storedRuns.Count; i++)
        {
            if (string.Equals(storedRuns[i].Run.RunId, selectedRunId, StringComparison.Ordinal))
                return storedRuns[i];
        }
        return null;
    }
}
