using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Results;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Results;

/// <summary>
/// Area 6 Results, Replay, Difference Flood, Candidate Ladder &amp; ParaView handoff workspace (rail slot 6,
/// docs/design/results-and-candidates.md §2–§7).
/// Enforces tau_w-gated separation, 9-field ProvenanceStrip + linked TableTwin, Replay failed-sample pause &amp; clear,
/// DifferenceFlood "Unavailable — mesh differs", COMMIT-01 Accept as draft CAD handoff &amp; Rebase guard,
/// and process-only ParaView handoff with honest absence copy.
/// </summary>
public partial class ResultsWorkspaceView : UserControl
{
    private WorkbenchController? controller;
    private ResultsWorkspaceModel? workspace;
    private IReadOnlyList<StoredCandidate> storedCandidates = [];
    private IReadOnlyList<StoredCfdRun> storedCfdRuns = [];
    private string? selectedSampleId;
    private string? selectedCandidateId;
    private string activeVariable = "Cp";
    private string? replayUnavailableReason;
    private string? userSelectedChartTier;
    private string activeChartTier = ResultsPerformanceChartBuilder.TierLocal;
    private double? selectedChartAlphaDeg;
    private string? lastChartAcceptedId;
    private FlowVisualizationPreset activePreset = FlowVisualizationPreset.Custom;
    private FlowArtifactBundle? activeFlowBundle;
    private double sliceEta = 0.38;
    private string? cachedSynthKey;
    private FlowArtifactBundle? cachedSynthBundle;
    private readonly CfdRunShapeWork shapeWork = new();
    private bool syncing;

    public event Action<StatusReport>? StatusReported;
    public event Action<string>? RetrySampleRequested;
    public event Action? ConfigureKeyRequested;

    /// <summary>Optional injectable ParaView locator/starter seams for deterministic tests.</summary>
    public IParaViewLocator? ParaViewLocatorOverride { get; set; }
    public IParaViewProcessStarter? ParaViewStarterOverride { get; set; }
    public string? CaseRootDirectory { get; set; }
    public FlowArtifactBundle? FlowBundleOverride { get; set; }

    public ReplaySeries? ActiveReplay { get; private set; }
    public DifferenceFloodResult? ActiveDifference { get; private set; }
    public SweepChartData? ActiveLiftDragChart { get; private set; }
    public string ActiveChartTier => activeChartTier;
    public double? SelectedChartAlphaDeg => selectedChartAlphaDeg;
    public FlowVisualizationPreset ActiveVisualizationPreset => activePreset;
    public FlowArtifactBundle? ActiveFlowBundle => activeFlowBundle;
    public double SliceEta => sliceEta;

    internal bool IsMeasuringTipShapes => shapeWork.IsWorking;
    internal TipShapeWorkHandle TipShapeWork => shapeWork.WorkTask;
    internal void StopPendingShapeWork() => shapeWork.Forget();

    public ResultsWorkspaceView()
    {
        InitializeComponent();
        ReplayHoldAxisPicker.ItemsSource = new[] { "Hold speed", "Hold angle" };
        ReplayHoldAxisPicker.SelectedIndex = 0;
        ReplayHoldAxisPicker.SelectionChanged += (_, _) =>
        {
            if (syncing) return;
            var sample = SelectedSample();
            if (sample is not null)
                BuildReplayForSample(sample.SampleId, OsAccessibility.IsReducedMotion());
        };

        SamplePicker.SelectionChanged += (_, _) =>
        {
            if (syncing || workspace is null) return;
            if (SamplePicker.SelectedIndex is >= 0 and int idx && idx < workspace.Samples.Count)
            {
                selectedSampleId = workspace.Samples[idx].SampleId;
                RenderSelectedSample();
            }
        };

        TableTwinToggle.IsCheckedChanged += (_, _) =>
        {
            TableTwinContainer.IsVisible = TableTwinToggle.IsChecked == true;
        };

        LayerSurfaceCpToggle.Click += (_, _) =>
        {
            if (!LayerSurfaceCpToggle.IsEnabled) return;
            activePreset = FlowVisualizationPreset.Custom;
            LayerSurfaceCpToggle.IsChecked = true;
            LayerSurfaceCfToggle.IsChecked = false;
            activeVariable = "Cp";
            RenderSelectedSample();
        };
        LayerSurfaceCfToggle.Click += (_, _) =>
        {
            if (!LayerSurfaceCfToggle.IsEnabled) return;
            activePreset = FlowVisualizationPreset.Custom;
            LayerSurfaceCfToggle.IsChecked = true;
            LayerSurfaceCpToggle.IsChecked = false;
            activeVariable = "Cf";
            RenderSelectedSample();
        };
        LayerSeparationToggle.Click += (_, _) =>
        {
            activePreset = FlowVisualizationPreset.Custom;
            RenderSelectedSample();
        };
        LayerVortexCoreToggle.Click += (_, _) =>
        {
            activePreset = FlowVisualizationPreset.Custom;
            RenderSelectedSample();
        };

        ResultsPresetSurfacePressureButton.Click += (_, _) => SelectVisualizationPreset(FlowVisualizationPreset.SurfacePressureAndSeparation);
        ResultsPresetVelocityForcesButton.Click += (_, _) => SelectVisualizationPreset(FlowVisualizationPreset.VelocityVectorsAndForces);
        ResultsPresetStreamlinesSliceButton.Click += (_, _) => SelectVisualizationPreset(FlowVisualizationPreset.StreamlinesAndSpanwiseSlices);
        ResultsPresetWingtipVorticesButton.Click += (_, _) => SelectVisualizationPreset(FlowVisualizationPreset.WingtipVortices);
        ResultsPresetCavitationButton.Click += (_, _) => SelectVisualizationPreset(FlowVisualizationPreset.Cavitation);
        ResultsSliceEtaSlider.PropertyChanged += (_, args) =>
        {
            if (syncing || args.Property != Slider.ValueProperty) return;
            SetSliceEta(ResultsSliceEtaSlider.Value);
        };

        ReplayPlayButton.Click += (_, _) =>
        {
            if (ActiveReplay is null) return;
            ActiveReplay = ReplaySequence.Play(ActiveReplay);
            RenderReplayState();
        };
        ReplayHoldButton.Click += (_, _) =>
        {
            if (ActiveReplay is null) return;
            ActiveReplay = ReplaySequence.Hold(ActiveReplay);
            RenderReplayState();
        };
        ReplayStepBackButton.Click += (_, _) =>
        {
            if (ActiveReplay is null) return;
            ActiveReplay = ReplaySequence.StepBackward(ActiveReplay);
            RenderReplayState();
        };
        ReplayStepForwardButton.Click += (_, _) =>
        {
            if (ActiveReplay is null) return;
            ActiveReplay = ReplaySequence.AdvanceStep(ActiveReplay);
            RenderReplayState();
        };
        ReplayLockRangeToggle.Click += (_, _) =>
        {
            if (ActiveReplay is null) return;
            ActiveReplay = ReplaySequence.ToggleRangeLock(ActiveReplay);
            RenderReplayState();
        };
        ReplayScrubSlider.PropertyChanged += (_, args) =>
        {
            if (syncing || ActiveReplay is null || args.Property != Slider.ValueProperty) return;
            int idx = Math.Clamp((int)Math.Round(ReplayScrubSlider.Value), 0, ActiveReplay.Frames.Count - 1);
            if (idx != ActiveReplay.CurrentIndex)
            {
                ActiveReplay = ReplaySequence.ScrubTo(ActiveReplay, idx);
                RenderReplayState();
            }
        };
        ReplayRetrySampleButton.Click += (_, _) =>
        {
            if (ActiveReplay?.ActiveRetrySampleRunId is { } runId)
                RetrySampleRequested?.Invoke(runId);
        };

        ComputeDiffButton.Click += (_, _) =>
        {
            if (workspace is null) return;
            int b = DiffBasePicker.SelectedIndex;
            int t = DiffTargetPicker.SelectedIndex;
            if (b >= 0 && b < workspace.Samples.Count && t >= 0 && t < workspace.Samples.Count)
            {
                ComputeDifferenceBetween(workspace.Samples[b].SampleId, workspace.Samples[t].SampleId, activeVariable);
            }
        };

        CandidateList.SelectionChanged += (_, _) =>
        {
            if (syncing || workspace is null) return;
            int idx = CandidateList.SelectedIndex;
            if (idx >= 0 && idx < workspace.CandidateLadder.Candidates.Count)
            {
                selectedCandidateId = workspace.CandidateLadder.Candidates[idx].CandidateId;
                RenderCandidateActions();
            }
        };

        AcceptAsDraftButton.Click += (_, _) => HandleAcceptCandidateDraft(rebase: false);
        RebaseDraftButton.Click += (_, _) => HandleAcceptCandidateDraft(rebase: true);
        OpenParaViewButton.Click += (_, _) => HandleOpenParaView();
        ResultsOpenCadButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Cad);
        ResultsOpenStudioButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio();
        ResultsUnitsToggleButton.Click += (_, _) => ToggleDisplayUnits();
        ResultsChartSourceCfdButton.Click += (_, _) => SelectChartTier(ResultsPerformanceChartBuilder.TierCfd3d);
        ResultsChartSourceLocalButton.Click += (_, _) => SelectChartTier(ResultsPerformanceChartBuilder.TierLocal);
        AskResultButton.Click += async (_, _) => await HandleAskAboutResultAsync();
        AskResultConfigureKeyButton.Content = Assistant.AssistantCopy.ConfigureKeyButton;
        AskResultConfigureKeyButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        WireExplainButtons();
    }

    public void RefreshAssistantStatus()
    {
        var hub = controller?.Assistant;
        bool hasKey = hub?.HasApiKey == true;
        bool ready = hub?.IsReadyForProposals == true;
        AskResultConfigureKeyButton.IsVisible = !hasKey || !ready;
        AskResultConfigureKeyButton.Content = !hasKey
            ? Assistant.AssistantCopy.ConfigureKeyButton
            : Assistant.AssistantCopy.OpenSettingsButton;

        if (hub is not null)
        {
            AskResultUsageChipText.Text = Assistant.AssistantCopy.DailyUsageChip(
                hub.DailyRequestsUsedUtc,
                hub.CurrentSettings.DailyRequestCap);
            AskResultUsageChip.IsVisible = true;
        }
        else
        {
            AskResultUsageChip.IsVisible = false;
        }

        if (ready)
        {
            AskResultHeadingText.Text = "Ask about this result (BYOK)";
            AskResultStatusText.Text = $"BYOK ready ({hub!.CurrentSettings.ModelId}) · tau_w separation gate active.";
            AskResultStatusText.IsVisible = true;
        }
        else if (hasKey)
        {
            AskResultHeadingText.Text = "Ask about this result (offline · eval needed)";
            AskResultStatusText.Text = Assistant.AssistantCopy.UnevaluatedOnThisModel;
            AskResultStatusText.IsVisible = true;
            if (!ResultsAiNextActionsBar.IsVisible)
                UpdateResultsNextActions(Assistant.AssistantCopy.UnevaluatedOnThisModel);
        }
        else
        {
            AskResultHeadingText.Text = "Ask about this result (offline)";
            AskResultStatusText.IsVisible = false;
            if (!ResultsAiNextActionsBar.IsVisible)
                UpdateResultsNextActions("Offline field evidence Q&A is active without an API key.");
        }
    }

    private void WireExplainButtons()
    {
        foreach (var btn in new[]
        {
            ResultsExplainWallYPlusButton,
            ResultsExplainProvenanceButton,
            ResultsExplainDiffFloodButton,
            ResultsExplainSurfaceCpButton,
            ResultsExplainWallShearButton,
            ResultsExplainVortexCoreButton
        })
        {
            btn.Click += (_, _) => { };
            btn.OnAskAiDeeper = topic =>
            {
                AskResultInput.Text = $"Explain {topic.Title} for the selected sample.";
                AskResultInput.Focus();
            };
        }

        ResultsExplainWallYPlusButton.LiveContextProvider = () => ProvEvidenceLabelText.Text;
        ResultsExplainProvenanceButton.LiveContextProvider = () =>
            $"{ProvVariableText.Text} · {ProvMethodText.Text} · {ProvSourceRunText.Text}";
        ResultsExplainDiffFloodButton.LiveContextProvider = () =>
            string.IsNullOrWhiteSpace(DiffStatusText.Text) ? "Select Base and Target samples to compute Delta Cp or Delta Cf." : DiffStatusText.Text;
        ResultsExplainSurfaceCpButton.LiveContextProvider = () => LayerSurfaceCpBasisText.Text;
        ResultsExplainWallShearButton.LiveContextProvider = () => LayerSurfaceCfBasisText.Text;
        ResultsExplainVortexCoreButton.LiveContextProvider = () => LayerVortexCoreBasisText.Text;
    }

    private void UpdateResultsNextActions(string? diagnosis)
    {
        var actions = new List<AiNextActionItem>
        {
            new AiNextActionItem(
                "Toggle Table Twin",
                "Show or hide the accessible numeric table twin paired with the surface field plot",
                () => { TableTwinToggle.IsChecked = !(TableTwinToggle.IsChecked == true); }),
            new AiNextActionItem(
                "Sculpt Section in CAD",
                "Open 4-view CAD and enter the 2D Section Editor on the active foil",
                () => { _ = this.FindAncestorOfType<ShellHost>()?.OpenCadAtStationAsync(eta: 0.0, enterSectionEditor: true); },
                IsPrimary: true),
            new AiNextActionItem(
                "Compare in Studio",
                "Switch to CFD Studio to inspect 3D flow overlays or compare revisions (Ctrl+\\)",
                () => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio()),
            new AiNextActionItem(
                "Queue Follow-up 3D Run",
                "Open Area 5 CFD Run Pipeline to queue a follow-up simulation",
                () => this.FindAncestorOfType<ShellHost>()?.OpenRunForSample(SelectedSample()?.RunId))
        };

        ResultsAiNextActionsBar.BindActions(actions, diagnosis);
    }

    public void Bind(WorkbenchController workbenchController)
    {
        ArgumentNullException.ThrowIfNull(workbenchController);
        if (!ReferenceEquals(controller, workbenchController))
        {
            if (controller is not null)
                controller.UnitsChanged -= OnControllerUnitsChanged;
            controller = workbenchController;
            controller.UnitsChanged += OnControllerUnitsChanged;
        }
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
        controller.AnalysisUnits = controller.AnalysisUnits == Units.Metric ? Units.Imperial : Units.Metric;
    }

    private static string FormatUnitsToggleLabel(UnitPreferences prefs)
    {
        string sys = prefs.System == Units.Imperial ? "Imperial" : "Metric";
        return $"{sys} ({Labels.ForceUnit(prefs)}, {Labels.SpeedUnit(prefs)})";
    }

    public void SelectChartTier(string sourceKind)
    {
        string normalized = string.Equals(sourceKind, ResultsPerformanceChartBuilder.TierCfd3d, StringComparison.OrdinalIgnoreCase)
            ? ResultsPerformanceChartBuilder.TierCfd3d
            : ResultsPerformanceChartBuilder.TierLocal;
        userSelectedChartTier = normalized;
        selectedChartAlphaDeg = null;
        RenderLiftDragChart();
        controller?.RecordAudit(
            area: "results",
            action: "chart.tier_selected",
            outcome: "ok",
            summary: $"Switched Results Lift & Drag chart tier to {(normalized == ResultsPerformanceChartBuilder.TierCfd3d ? ResultsCopy.TierCfd3dLabel : ResultsCopy.TierLocalLabel)}.",
            persistInProjectSession: false);
    }

    public void SelectChartAlpha(double alphaDeg)
    {
        if (!double.IsFinite(alphaDeg)) return;
        selectedChartAlphaDeg = alphaDeg;
        RenderLiftDragChart();
        ResultsAlphaSwitcherBar.Children.OfType<Avalonia.Controls.Primitives.ToggleButton>().FirstOrDefault(b => b.IsChecked == true)?.Focus();
        controller?.RecordAudit(
            area: "results",
            action: "chart.alpha_selected",
            outcome: "ok",
            summary: string.Create(CultureInfo.InvariantCulture, $"Selected angle of attack α {alphaDeg:0.#}° on Results Lift & Drag chart."),
            persistInProjectSession: false);
    }

    public void RefreshFromController()
    {
        if (controller is null) return;
        var prefs = controller.UnitPreferences;
        ResultsUnitsToggleButton.Content = FormatUnitsToggleLabel(prefs);

        if (controller.Inspection is null)
        {
            shapeWork.Forget();
            storedCfdRuns = [];
            workspace = null;
            storedCandidates = [];
            ActiveReplay = null;
            ActiveDifference = null;
            ActiveLiftDragChart = null;
            activeFlowBundle = null;
            activePreset = FlowVisualizationPreset.Custom;
            lastChartAcceptedId = null;
            userSelectedChartTier = null;
            selectedChartAlphaDeg = null;
            replayUnavailableReason = ResultsCopy.ReplayNoSampleNote;
            SamplePicker.ItemsSource = Array.Empty<string>();
            DiffBasePicker.ItemsSource = Array.Empty<string>();
            DiffTargetPicker.ItemsSource = Array.Empty<string>();
            NoCrossTierNoteText.Text = ResultsCopy.EmptySamplesNote;
            ParaViewStatusText.Text = Labels.ParaViewNotFound;
            OpenParaViewButton.IsEnabled = false;
            FieldCanvas.UpdateField(null, showSeparation: false, showVortexCore: false);
            UpdatePresetButtonsVisualState();
            RenderLiftDragChart();
            RenderProvenance(null);
            TableTwinList.ItemsSource = Array.Empty<string>();
            RenderReplayState();
            RenderCandidateLadder();
            return;
        }

        string? effectiveCaseRoot = !string.IsNullOrWhiteSpace(CaseRootDirectory) ? CaseRootDirectory : controller.FlowRunsRoot;
        var session = controller.ActiveSession;
        var cfdLedger = controller.ReadCfdLedger();
        storedCfdRuns = cfdLedger.Runs;
        var question = shapeWork.Prepare(session, storedCfdRuns);
        workspace = ResultsService.ProjectWorkspace(
            session,
            caseRootDirectory: effectiveCaseRoot,
            paraViewLocator: ParaViewLocatorOverride,
            unitPreferences: prefs,
            shapeLookup: r => shapeWork.Lookup(r, session));
        storedCandidates = cfdLedger.Candidates;

        if (!string.Equals(lastChartAcceptedId, workspace.CurrentAcceptedId, StringComparison.Ordinal))
        {
            lastChartAcceptedId = workspace.CurrentAcceptedId;
            userSelectedChartTier = null;
            selectedChartAlphaDeg = null;
        }

        NoCrossTierNoteText.Text = workspace.NoCrossTierAveragingNote;
        ParaViewStatusText.Text = workspace.ParaView.Message;
        OpenParaViewButton.IsEnabled = workspace.ParaView.Available;

        syncing = true;
        try
        {
            var sampleLabels = BuildSampleLabels(prefs, session);
            SamplePicker.ItemsSource = sampleLabels;
            DiffBasePicker.ItemsSource = sampleLabels;
            DiffTargetPicker.ItemsSource = sampleLabels;

            if (workspace.Samples.Count == 0)
            {
                selectedSampleId = null;
                SamplePicker.SelectedIndex = -1;
            }
            else
            {
                int idx = selectedSampleId is null
                    ? 0
                    : workspace.Samples.ToList().FindIndex(s => string.Equals(s.SampleId, selectedSampleId, StringComparison.Ordinal));
                if (idx < 0) idx = 0;
                selectedSampleId = workspace.Samples[idx].SampleId;
                SamplePicker.SelectedIndex = idx;
                if (DiffBasePicker.SelectedIndex < 0) DiffBasePicker.SelectedIndex = 0;
                if (DiffTargetPicker.SelectedIndex < 0) DiffTargetPicker.SelectedIndex = Math.Min(1, workspace.Samples.Count - 1);
            }
        }
        finally
        {
            syncing = false;
        }

        RenderLiftDragChart();
        RenderSelectedSample();
        RenderCandidateLadder();
        RefreshAssistantStatus();
        shapeWork.StartFor(this, controller, "results", question, storedCfdRuns, selectedSampleId, OnShapeItemReady);
    }

    private string[] BuildSampleLabels(UnitPreferences prefs, AuthoringSession? session) =>
        workspace!.Samples.Select(s =>
        {
            string row = string.Create(CultureInfo.InvariantCulture,
                $"{s.Tier} · α {s.AlphaDeg:0.#}° · V {Labels.Speed(s.SpeedMs, prefs):0.##} {Labels.SpeedUnit(prefs)} · {(s.Admitted ? "Admitted" : s.StatusLabel)}");
            return StoredCfdRunOf(s.RunId) is { } stored ? CfdRunShape.WithShapeStatus(row, stored.Run, shapeWork.Lookup(stored.Run, session)) : row;
        }).ToArray();

    private StoredCfdRun? StoredCfdRunOf(string? runId) =>
        runId is null ? null : storedCfdRuns.FirstOrDefault(r => string.Equals(r.Run.RunId, runId, StringComparison.Ordinal));

    private void OnShapeItemReady(CfdRunShapeKey key)
    {
        if (controller?.Inspection is null || workspace is null) return;
        var session = controller.ActiveSession;
        var updatedSamples = workspace.Samples.ToArray();
        UnifiedResultSample? shownUpdated = null;
        bool diffUpdated = false;
        bool anyChanged = false;
        string? shownRunId = ActiveReplay is { } r && r.CurrentIndex < r.Frames.Count ? r.Frames[r.CurrentIndex].RunId : selectedSampleId;
        for (int i = 0; i < updatedSamples.Length; i++)
        {
            var existing = updatedSamples[i];
            if (!string.Equals(existing.SourceKind, "cfd", StringComparison.Ordinal) || StoredCfdRunOf(existing.RunId) is not { } stored || CfdRunShape.KeyOf(stored.Run) != key) continue;
            updatedSamples[i] = ResultsService.WithShape(existing, stored, shapeWork.Lookup(stored.Run, session));
            anyChanged = true;
            if (string.Equals(existing.RunId, shownRunId, StringComparison.Ordinal)) shownUpdated = updatedSamples[i];
            diffUpdated |= ActiveDifference is { Available: true } shown && (existing.RunId == shown.BaseRunId || existing.RunId == shown.TargetRunId);
        }
        if (!anyChanged) return;
        workspace = workspace with { Samples = updatedSamples };
        syncing = true;
        try
        {
            int sel = SamplePicker.SelectedIndex, db = DiffBasePicker.SelectedIndex, dt = DiffTargetPicker.SelectedIndex;
            var sampleLabels = BuildSampleLabels(controller.UnitPreferences, session);
            SamplePicker.ItemsSource = DiffBasePicker.ItemsSource = DiffTargetPicker.ItemsSource = sampleLabels;
            SamplePicker.SelectedIndex = sel; DiffBasePicker.SelectedIndex = db; DiffTargetPicker.SelectedIndex = dt;
        }
        finally { syncing = false; }
        // Both sides of a difference have their own label, so a word for either one makes the pair again.
        if (diffUpdated && ActiveDifference is { Provenance: { } diffProv } diff
            && updatedSamples.FirstOrDefault(s => s.RunId == diff.BaseRunId) is { } diffBase && updatedSamples.FirstOrDefault(s => s.RunId == diff.TargetRunId) is { } diffTarget)
            ActiveDifference = diff with { Provenance = diffProv with { EvidenceLabel = DifferenceFlood.EvidenceOf(diffBase.EvidenceLabel, diffTarget.EvidenceLabel) } };
        if (FieldCanvas.HasDifferenceOverlay && ActiveDifference is { Available: true, Provenance: { } shownDiffProv })
        {
            if (diffUpdated)
                ProvEvidenceLabelText.Text = $"Evidence: {shownDiffProv.EvidenceLabel}";
        }
        else if (shownUpdated is not null)
        {
            ProvEvidenceLabelText.Text = activePreset != FlowVisualizationPreset.Custom && activeFlowBundle is not null
                ? $"Evidence: {PresetEvidenceLabel(activeFlowBundle, shownUpdated.RunId, session)}"
                : $"Evidence: {shownUpdated.EvidenceLabel}";
        }
    }

    private void RenderLiftDragChart()
    {
        ResultsAlphaSwitcherBar.Children.Clear();
        if (controller is null || controller.Inspection is null)
        {
            activeChartTier = ResultsPerformanceChartBuilder.TierLocal;
            ActiveLiftDragChart = null;
            ResultsLiftDragChart.Update(null, selectedCaseIndex: -1);
            ResultsChartTierBadgeText.Text = ResultsCopy.TierLocalLabel;
            ResultsChartSourceCfdButton.Classes.Set("primary", false);
            ResultsChartSourceLocalButton.Classes.Set("primary", true);
            ResultsChartGuidanceText.Text = ResultsCopy.ChartEmptyNoFoilNote;
            ResultsChartGuidanceText.IsVisible = true;
            return;
        }

        bool hasCfd3dRuns = controller.ReadCfdLedger().Runs.Any(r => r.Run.Section is null);
        activeChartTier = userSelectedChartTier ?? (hasCfd3dRuns
            ? ResultsPerformanceChartBuilder.TierCfd3d
            : ResultsPerformanceChartBuilder.TierLocal);

        bool isCfd = string.Equals(activeChartTier, ResultsPerformanceChartBuilder.TierCfd3d, StringComparison.Ordinal);
        ResultsChartSourceCfdButton.Classes.Set("primary", isCfd);
        ResultsChartSourceLocalButton.Classes.Set("primary", !isCfd);

        var chartData = ResultsPerformanceChartBuilder.BuildForSession(
            controller.ActiveSession,
            activeChartTier,
            controller.UnitPreferences,
            selectedAlphaDeg: selectedChartAlphaDeg);

        ActiveLiftDragChart = chartData;
        selectedChartAlphaDeg = chartData.SelectedAlphaDeg;

        string tierPrefix = isCfd ? ResultsCopy.TierCfd3dLabel : ResultsCopy.TierLocalLabel;
        ResultsChartTierBadgeText.Text = !string.IsNullOrWhiteSpace(chartData.SourceTierBadge) &&
                                         !chartData.SourceTierBadge.Contains(tierPrefix, StringComparison.OrdinalIgnoreCase)
            ? $"{tierPrefix} · {chartData.SourceTierBadge}"
            : chartData.SourceTierBadge ?? tierPrefix;

        for (int i = 0; i < chartData.AvailableAlphasDeg.Count; i++)
        {
            double alphaVal = chartData.AvailableAlphasDeg[i];
            string alphaText = alphaVal.ToString("0.#", CultureInfo.InvariantCulture);
            bool isSelected = chartData.SelectedAlphaDeg is { } sel && Math.Abs(sel - alphaVal) <= 1e-4;
            var pill = new Avalonia.Controls.Primitives.ToggleButton
            {
                Name = $"ResultsAlphaPill_{i}",
                Content = $"α {alphaText}°",
                IsChecked = isSelected
            };
            pill.Bind(MinHeightProperty, pill.GetResourceObservable("CompactTargetSize"));
            pill.Bind(PaddingProperty, pill.GetResourceObservable("ChipPadding"));
            pill.Classes.Set("primary", isSelected);
            AutomationProperties.SetName(pill, $"Angle of attack {alphaText} degrees");
            ToolTip.SetTip(pill, $"Show Speed vs Total Lift and Drag curves at angle of attack {alphaText} degrees");
            double capturedAlpha = alphaVal;
            pill.Click += (_, _) => SelectChartAlpha(capturedAlpha);
            ResultsAlphaSwitcherBar.Children.Add(pill);
        }

        ResultsLiftDragChart.Update(chartData, selectedCaseIndex: -1);

        int plottedSpeedPoints = chartData.Series.Sum(s => s.PrimarySegments.Sum(seg => seg.Points.Count));
        if (chartData.UnavailableReason is not null)
        {
            ResultsChartGuidanceText.Text = chartData.UnavailableReason;
            ResultsChartGuidanceText.IsVisible = true;
        }
        else if (plottedSpeedPoints < 1)
        {
            ResultsChartGuidanceText.Text = isCfd ? ResultsCopy.ChartEmptyCfdNote : ResultsCopy.ChartEmptyLocalNote;
            ResultsChartGuidanceText.IsVisible = true;
        }
        else
        {
            ResultsChartGuidanceText.Text = chartData.DragNote ?? "";
            ResultsChartGuidanceText.IsVisible = chartData.DragNote is not null;
        }
    }

    public void SelectSample(string sampleId)
    {
        selectedSampleId = sampleId;
        if (workspace is not null)
        {
            int idx = workspace.Samples.ToList().FindIndex(s => string.Equals(s.SampleId, sampleId, StringComparison.Ordinal));
            if (idx >= 0)
            {
                syncing = true;
                try { SamplePicker.SelectedIndex = idx; }
                finally { syncing = false; }
            }
        }
        RenderSelectedSample();
    }

    public void SelectCandidate(string candidateId)
    {
        selectedCandidateId = candidateId;
        if (workspace is not null)
        {
            int idx = workspace.CandidateLadder.Candidates.ToList()
                .FindIndex(c => string.Equals(c.CandidateId, candidateId, StringComparison.Ordinal));
            if (idx >= 0)
            {
                syncing = true;
                try { CandidateList.SelectedIndex = idx; }
                finally { syncing = false; }
            }
        }
        RenderCandidateActions();
    }

    /// <summary>Builds a compatible ReplaySeries centered on the named sample's mesh hash &amp; held axis.</summary>
    public void BuildReplayForSample(string anchorSampleId, bool reducedMotion = false)
    {
        if (workspace is null || controller is null) return;
        var anchor = workspace.Samples.FirstOrDefault(s => string.Equals(s.SampleId, anchorSampleId, StringComparison.Ordinal));
        if (anchor is null)
        {
            ActiveReplay = null;
            replayUnavailableReason = ResultsCopy.ReplayNoSampleNote;
            RenderReplayState();
            return;
        }
        if (string.IsNullOrWhiteSpace(anchor.MeshHash))
        {
            ActiveReplay = null;
            replayUnavailableReason = ResultsCopy.ReplayMissingMeshNote;
            RenderReplayState();
            return;
        }

        var axis = ReplayHoldAxisPicker.SelectedIndex == 1 ? ReplayHeldAxis.HeldAlpha : ReplayHeldAxis.HeldSpeed;
        double heldVal = axis == ReplayHeldAxis.HeldSpeed ? anchor.SpeedMs : anchor.AlphaDeg;
        var water = controller.AnalysisWater;

        var compatible = workspace.Samples
            .Where(s =>
                string.Equals(s.MeshHash, anchor.MeshHash, StringComparison.Ordinal) &&
                string.Equals(s.SurfaceHash, anchor.SurfaceHash, StringComparison.Ordinal) &&
                string.Equals(s.Tier, anchor.Tier, StringComparison.Ordinal) &&
                string.Equals(s.MethodTierAndVersion, anchor.MethodTierAndVersion, StringComparison.Ordinal) &&
                Math.Abs((axis == ReplayHeldAxis.HeldSpeed ? s.SpeedMs : s.AlphaDeg) - heldVal) <= 1e-9)
            .ToArray();

        if (compatible.Length < 2)
        {
            ActiveReplay = null;
            replayUnavailableReason = ResultsCopy.ReplayNeedsTwoSamplesNote(
                compatible.Length,
                axis == ReplayHeldAxis.HeldSpeed ? "speed" : "angle");
            RenderReplayState();
            return;
        }

        // Normalize FieldInventoryHash across slots of one compatible series so failed slots (whose manifest is empty)
        // sit in their true discrete gap position in the series.
        string seriesInventory = string.Join(",", anchor.Manifest.Layers.Where(l => l.Available).Select(l => l.Kind.ToString()));
        if (string.IsNullOrEmpty(seriesInventory)) seriesInventory = "none";

        var slots = new List<ReplaySampleSlot>(compatible.Length);
        for (int i = 0; i < compatible.Length; i++)
        {
            var s = compatible[i];
            var field = string.Equals(activeVariable, "Cf", StringComparison.Ordinal) ? s.SurfaceCfData : s.SurfaceCpData;
            IReadOnlyList<double?>? fieldValues = s.Admitted && field is not null
                ? field.Values.Select(v => (double?)v).ToArray()
                : null;
            IReadOnlyDictionary<string, double?>? metrics = s.Admitted
                ? new Dictionary<string, double?> { ["CL"] = s.Cl, ["CD"] = s.Cd, ["CM"] = s.Cm }
                : null;

            slots.Add(new ReplaySampleSlot(
                CaseIndex: i,
                RunId: s.RunId,
                SurfaceHash: s.SurfaceHash,
                MeshHash: s.MeshHash,
                MethodId: s.Tier,
                MethodVersion: s.MethodTierAndVersion,
                Water: water,
                FieldInventoryHash: seriesInventory,
                SpeedMs: s.SpeedMs,
                AlphaDeg: s.AlphaDeg,
                Admitted: s.Admitted,
                FailureReason: s.Admitted ? null : s.StatusLabel,
                RetrySampleRunId: s.Admitted ? null : s.RunId,
                FieldValues: fieldValues,
                Metrics: metrics,
                Provenance: s.Provenance));
        }

        var series = ReplaySequence.CreateSeries(slots, axis, reducedMotion: reducedMotion);
        int anchorFrameIndex = -1;
        for (int i = 0; i < series.Frames.Count; i++)
        {
            if (string.Equals(series.Frames[i].RunId, anchor.RunId, StringComparison.Ordinal))
            {
                anchorFrameIndex = i;
                break;
            }
        }
        if (anchorFrameIndex > 0)
            series = ReplaySequence.SelectFrame(series, anchorFrameIndex);

        ActiveReplay = series;
        replayUnavailableReason = null;
        RenderReplayState();
    }

    public void ComputeDifferenceBetween(string baseSampleId, string targetSampleId, string variable)
    {
        if (workspace is null || controller is null) return;
        var baseSample = workspace.Samples.FirstOrDefault(s => string.Equals(s.SampleId, baseSampleId, StringComparison.Ordinal));
        var targetSample = workspace.Samples.FirstOrDefault(s => string.Equals(s.SampleId, targetSampleId, StringComparison.Ordinal));
        if (baseSample is null || targetSample is null) return;

        var diff = ResultsService.ComputeDifferenceFlood(baseSample, targetSample, variable);
        ActiveDifference = diff;
        activePreset = FlowVisualizationPreset.Custom;
        UpdatePresetButtonsVisualState();

        if (!diff.Available)
        {
            DiffStatusText.Text = diff.UnavailableReason ?? DifferenceFlood.MeshDiffersReason;
            DiffRangeText.Text = "";
            FieldCanvas.ShowDifference(null, diff);
            return;
        }

        DiffStatusText.Text = string.Create(CultureInfo.InvariantCulture,
            $"{diff.Variable} computed over {diff.DeltaValues.Count} values (zero-pinned vik).");
        DiffRangeText.Text = diff.Provenance?.RangeWithBasis ?? "";

        var surfaceProj = controller.ProjectSurfaceField(baseSample, variable);
        FieldCanvas.ShowDifference(surfaceProj, diff);
        if (diff.Provenance is not null) RenderProvenance(diff.Provenance);
        if (diff.TableTwin is not null) RenderTableTwin(diff.TableTwin);
    }

    public void SelectVisualizationPreset(FlowVisualizationPreset preset)
    {
        activePreset = preset;
        if (preset == FlowVisualizationPreset.Custom)
        {
            activeFlowBundle = null;
            UpdatePresetButtonsVisualState();
            RenderSelectedSample();
            return;
        }

        ApplyActivePresetToCanvas();
        controller?.RecordAudit(
            area: "results",
            action: "flow_preset.selected",
            outcome: "ok",
            summary: $"Selected 3D flow visualization preset {preset} in Results.",
            persistInProjectSession: false);
    }

    public void SetSliceEta(double eta)
    {
        double clamped = double.IsFinite(eta) ? Math.Clamp(eta, -0.96, 0.96) : 0.38;
        sliceEta = clamped;
        syncing = true;
        try
        {
            if (Math.Abs(ResultsSliceEtaSlider.Value - clamped) > 1e-4)
                ResultsSliceEtaSlider.Value = clamped;
            ResultsSliceEtaValueText.Text = string.Create(CultureInfo.InvariantCulture, $"{clamped:+0.00;-0.00;+0.00}");
        }
        finally
        {
            syncing = false;
        }

        if (activePreset != FlowVisualizationPreset.Custom && activeFlowBundle is not null)
        {
            ApplyFlowBundleToFieldCanvas(activePreset, activeFlowBundle);
        }
    }

    private LiveGpuFlowFrame? TryResolveFreshLiveGpuFrame(string? targetSurfaceHash)
    {
        if (string.IsNullOrEmpty(targetSurfaceHash) || controller?.LatestLiveGpuFrame is not { } frame)
            return null;
        return string.Equals(frame.Bundle.Provenance.SurfaceHash, targetSurfaceHash, StringComparison.Ordinal)
            ? frame
            : null;
    }

    private FlowArtifactBundle? TryLoadPersistedOpenFoamFlowBundle(UnifiedResultSample? sample, string targetSurfaceHash)
    {
        if (!string.IsNullOrWhiteSpace(CaseRootDirectory) && Directory.Exists(CaseRootDirectory))
        {
            string directFlowDir = Path.Combine(CaseRootDirectory, StudioFlowStore.FolderName);
            if (Directory.Exists(directFlowDir))
            {
                FlowArtifactBundle? surfaceMatched = null;
                FlowArtifactBundle? fallbackBundle = null;
                foreach (string file in Directory.EnumerateFiles(directFlowDir, "*" + FlowArtifactExtractor.BundleExtension))
                {
                    try
                    {
                        var loaded = FlowArtifactExtractor.ReadBundle(file);
                        if (sample is not null && string.Equals(loaded.Provenance.RunId, sample.RunId, StringComparison.Ordinal))
                            return LocalFlowBundleSynthesizer.EnrichForPresets(loaded);
                        if (string.Equals(loaded.Provenance.SurfaceHash, targetSurfaceHash, StringComparison.Ordinal))
                            surfaceMatched ??= loaded;
                        fallbackBundle ??= loaded;
                    }
                    catch (Exception ex) when (ex is ContractError or IOException or UnauthorizedAccessException)
                    {
                    }
                }
                var chosen = surfaceMatched ?? fallbackBundle;
                if (chosen is not null)
                    return LocalFlowBundleSynthesizer.EnrichForPresets(chosen);
            }
        }

        string? effectiveCaseRoot = !string.IsNullOrWhiteSpace(CaseRootDirectory) ? CaseRootDirectory : controller?.FlowRunsRoot;
        if (controller is not null && !string.IsNullOrWhiteSpace(effectiveCaseRoot) && Directory.Exists(effectiveCaseRoot))
        {
            var fromStore = StudioFlowStore.Newest(controller.ReadCfdLedger(), targetSurfaceHash, effectiveCaseRoot);
            if (fromStore is not null)
                return LocalFlowBundleSynthesizer.EnrichForPresets(fromStore);
        }

        return null;
    }

    private void ApplyFlowBundleToFieldCanvas(FlowVisualizationPreset preset, FlowArtifactBundle? bundle)
    {
        if (bundle is { IsLiveGpuSimulation: true } &&
            TryResolveFreshLiveGpuFrame(bundle.Provenance.SurfaceHash) is { } liveFrame)
        {
            FieldCanvas.SetLiveGpuFrame(liveFrame, preset, sliceEta);
        }
        else
        {
            FieldCanvas.SetVisualizationPreset(preset, bundle, sliceEta);
        }
    }

    private void UpdatePresetButtonsVisualState()
    {
        void SyncButton(Button btn, FlowVisualizationPreset target)
        {
            bool isSelected = activePreset == target;
            btn.Classes.Set("primary", isSelected);
            AutomationProperties.SetItemStatus(btn, isSelected ? "active" : null);
        }

        SyncButton(ResultsPresetSurfacePressureButton, FlowVisualizationPreset.SurfacePressureAndSeparation);
        SyncButton(ResultsPresetVelocityForcesButton, FlowVisualizationPreset.VelocityVectorsAndForces);
        SyncButton(ResultsPresetStreamlinesSliceButton, FlowVisualizationPreset.StreamlinesAndSpanwiseSlices);
        SyncButton(ResultsPresetWingtipVorticesButton, FlowVisualizationPreset.WingtipVortices);
        SyncButton(ResultsPresetCavitationButton, FlowVisualizationPreset.Cavitation);

        ResultsSliceEtaPanel.IsVisible = activePreset == FlowVisualizationPreset.StreamlinesAndSpanwiseSlices;
        ResultsSliceEtaValueText.Text = string.Create(CultureInfo.InvariantCulture, $"{sliceEta:+0.00;-0.00;+0.00}");

        bool showingLiveGpu = activePreset != FlowVisualizationPreset.Custom && activeFlowBundle is { IsLiveGpuSimulation: true };
        ResultsLiveGpuSnapshotNoteText.IsVisible = showingLiveGpu;
        ResultsLiveGpuSnapshotNoteText.Text = showingLiveGpu
            ? "Live GPU LBM Explorer snapshot from CFD Studio (qualitative preview — run 3D OpenFOAM to verify)."
            : "";

        if (activePreset == FlowVisualizationPreset.Custom || activeFlowBundle is null)
        {
            ResultsPresetTierBadgeText.Text = "Surface projection";
        }
        else
        {
            ResultsPresetTierBadgeText.Text = ResultsFieldCanvas.ResolveTierBadge(activeFlowBundle);
        }
    }

    private FlowArtifactBundle? ResolveOrSynthesizeFlowBundle(UnifiedResultSample? sample)
    {
        if (FlowBundleOverride is not null)
        {
            var enrichedOverride = LocalFlowBundleSynthesizer.EnrichForPresets(FlowBundleOverride);
            return FlowBundleOverride.IsLiveGpuSimulation && !enrichedOverride.IsLiveGpuSimulation
                ? enrichedOverride with { IsLiveGpuSimulation = true }
                : enrichedOverride;
        }

        if (controller is null || controller.Inspection is null)
            return null;

        var snap = controller.ActiveSession.Snapshot();
        string targetSurfaceHash = sample?.SurfaceHash ?? snap.SurfaceHash;

        // 1. Prefer a persisted 3D OpenFOAM .cfdflow.json bundle when present in CaseRootDirectory / StudioFlowStore.
        if (TryLoadPersistedOpenFoamFlowBundle(sample, targetSurfaceHash) is { } persistedOpenFoam)
            return persistedOpenFoam;

        // 2. When no solved 3D OpenFOAM bundle overrides it, preserve CFD Studio's captured Live GPU snapshot for the matching revision.
        bool isCfd3dSample = sample is not null &&
            (string.Equals(sample.SourceKind, "cfd", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(sample.Tier, ResultsPerformanceChartBuilder.TierCfd3d, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(sample.Tier, "cfd-3d", StringComparison.OrdinalIgnoreCase));
        if (!isCfd3dSample && TryResolveFreshLiveGpuFrame(targetSurfaceHash) is { } liveGpuFrame)
        {
            var enrichedLive = LocalFlowBundleSynthesizer.EnrichForPresets(liveGpuFrame.Bundle);
            return enrichedLive.IsLiveGpuSimulation
                ? enrichedLive
                : enrichedLive with { IsLiveGpuSimulation = true };
        }

        // 3. Synthesize a clearly badged local 3D VLM + 2D Panel FlowArtifactBundle from ActiveSession.
        const double knotsToMps = 0.5144444444444445;
        double speedKnots = sample is not null && double.IsFinite(sample.SpeedMs) && sample.SpeedMs > 0.5
            ? sample.SpeedMs / knotsToMps
            : 16.0;
        double alphaDeg = sample is not null && double.IsFinite(sample.AlphaDeg)
            ? sample.AlphaDeg
            : 3.5;
        var water = controller.AnalysisWater;
        double? depth = sample is not null ? sample.HRefMeters : controller.AnalysisOperatingPoint.HRef;
        string cacheKey = string.Create(
            CultureInfo.InvariantCulture,
            $"{snap.SurfaceHash}:{speedKnots:0.00}:{alphaDeg:0.00}:{water.Rho:0.00}:{depth:0.000}");

        if (!string.Equals(cachedSynthKey, cacheKey, StringComparison.Ordinal) || cachedSynthBundle is null)
        {
            cachedSynthBundle = LocalFlowBundleSynthesizer.Synthesize(
                foilDslBytes: snap.Source,
                acceptedId: snap.AcceptedId,
                surfaceHash: snap.SurfaceHash,
                speedKnots: speedKnots,
                alphaDeg: alphaDeg,
                depthRefMeters: depth,
                water: water);
            cachedSynthKey = cacheKey;
        }
        return cachedSynthBundle;
    }

    private void ApplyActivePresetToCanvas()
    {
        var sample = SelectedSample();
        if (sample is { Admitted: false })
        {
            activeFlowBundle = null;
            FieldCanvas.ClearForFailedSample(sample.StatusLabel);
            UpdatePresetButtonsVisualState();
            RenderProvenance(sample.Provenance);
            return;
        }

        activeFlowBundle = ResolveOrSynthesizeFlowBundle(sample);
        UpdatePresetButtonsVisualState();
        ApplyFlowBundleToFieldCanvas(activePreset, activeFlowBundle);
        if (activeFlowBundle is not null)
            RenderPresetProvenance(activePreset, activeFlowBundle);
    }

    private void RenderPresetProvenance(FlowVisualizationPreset preset, FlowArtifactBundle bundle)
    {
        var prefs = controller?.UnitPreferences ?? UnitPreferences.RiderDefault(Units.Metric);
        var prov = bundle.Provenance;
        bool live = bundle.IsLiveGpuSimulation, screened = LiveGpuEstimate.Screens(bundle);
        static string Recorded(double? value, string format) => value?.ToString(format, CultureInfo.InvariantCulture) ?? "not recorded";
        var (varName, unit, colormap, rangeText) = preset switch
        {
            FlowVisualizationPreset.VelocityVectorsAndForces => (
                "Velocity & Spanwise Forces",
                "m/s & N/m",
                ProvenanceStrip.BatlowCrameri,
                live ? LiveGpuEstimate.LiftVectors : $"CL {Recorded(bundle.Cl, "+0.000;-0.000;0.000")} · CD {Recorded(bundle.Cd, "0.0000")}{(bundle.IsLocalSynthesis ? $" · {LocalFlowBundleSynthesizer.DragNcrit}" : "")}"),
            FlowVisualizationPreset.SurfacePressureAndSeparation => (
                bundle.IsLocalSynthesis ? "Cp" : "Cp & Cf,x separation",
                "dimensionless",
                ProvenanceStrip.VikCrameri,
                live ? LiveGpuEstimate.MinCp(screened, bundle.MinCp) + (screened ? " · " + LiveGpuEstimate.Reversal(true, bundle.HasShearReversal) : "")
                    : $"min Cp {Recorded(bundle.MinCp, "0.00")} · {(bundle.IsLocalSynthesis ? LocalFlowBundleSynthesizer.SeparationNotAssessed : bundle.HasShearReversal ? "Cf,x <= 0 present" : "Cf,x > 0 attached")}"),
            FlowVisualizationPreset.StreamlinesAndSpanwiseSlices => (
                "Cp & 3D streamlines",
                "dimensionless",
                ProvenanceStrip.VikCrameri,
                string.Create(CultureInfo.InvariantCulture, $"Slice η = {sliceEta:+0.00;-0.00;+0.00} · {bundle.Streamlines.Count} streamlines")),
            FlowVisualizationPreset.WingtipVortices => (
                "|Γ_core| tip vortex",
                "m²/s",
                ProvenanceStrip.VikCrameri,
                bundle.VortexRibbons.Count > 0
                    ? live ? LiveGpuEstimate.Ribbons : string.Create(CultureInfo.InvariantCulture, $"|Γ_core| = {bundle.VortexRibbons.Max(r => Math.Abs(r.CoreStrength)):0.0000} m²/s (core circulation)")
                    : "No solved velocity sample"),
            FlowVisualizationPreset.Cavitation => (
                "V_crit & cavitation margin",
                "kn",
                ProvenanceStrip.BatlowCrameri,
                live ? LiveGpuEstimate.CriticalSpeed(screened, bundle.MinVCritKnots, prov.DepthRefMeters)
                    : LocalFlowBundleSynthesizer.CriticalSpeedNotAssessed(prov.DepthRefMeters) is { } why ? why
                    : $"min V_crit {(bundle.MinVCritKnots is null ? "not recorded" : Recorded(bundle.MinVCritKnots, "0.0") + " kn")} · {bundle.CavitationPockets?.Count ?? 0} pocket(s)"),
            _ => ("Cp", "dimensionless", ProvenanceStrip.VikCrameri, "Sample range")
        };

        string methodText = bundle.IsLiveGpuSimulation
            ? $"{prov.SolverVersion} ({prov.TurbulenceModel})"
            : bundle.IsLocalSynthesis
                ? LocalFlowBundleSynthesizer.LocalSolverLabel
                : $"3D OpenFOAM {prov.SolverVersion} ({prov.TurbulenceModel})";
        string? shownRunId = ActiveReplay is { } r && r.CurrentIndex < r.Frames.Count ? r.Frames[r.CurrentIndex].RunId : selectedSampleId;
        string evidenceText = PresetEvidenceLabel(bundle, shownRunId, controller?.Inspection is not null ? controller.ActiveSession : null);
        string sampleLabel = ResultsProjection.FormatRunSampleLabel(prov.RunId, prov.AlphaDeg, prov.SpeedMps, prefs);
        if (bundle.IsLiveGpuSimulation)
            sampleLabel += " · live GPU, qualitative preview";
        else if (bundle.IsLocalSynthesis)
            sampleLabel += " · local synthesis";

        ProvVariableText.Text = $"Variable: {varName}";
        ProvUnitText.Text = $"Unit: {unit}";
        ProvRangeText.Text = $"Range: {rangeText}";
        ProvMethodText.Text = $"Method: {methodText}";
        ProvSourceRunText.Text = $"Sample: {sampleLabel}";
        ProvDepthBasisText.Text = $"Depth: {ResultsProjection.FormatDepthBasis(prov.DepthRefMeters, "root LE", prefs)}";
        ProvEvidenceLabelText.Text = $"Evidence: {evidenceText}";
        ProvColormapText.Text = $"Colormap: {colormap}";
        ProvAssociationText.Text = bundle.IsLiveGpuSimulation
            ? $"Basis: GPU D3Q19 LBM explorer, qualitative preview ({prov.TimeDirectory})"
            : bundle.IsLocalSynthesis
                ? "Basis: steady local synthesis (3D VLM + 2D panel)"
                : $"Basis: steady 3D RANS ({prov.TimeDirectory})";
    }

    private string PresetEvidenceLabel(FlowArtifactBundle bundle, string? runId, AuthoringSession? session)
    {
        string text = bundle.IsLiveGpuSimulation
            ? LiveGpuProvenance.TierBadgeLabel
            : bundle.IsLocalSynthesis
                ? "Local synthesis preview (3D VLM + 2D panel; not 3D OpenFOAM RANS)"
                : $"3D OpenFOAM field bundle ({bundle.Provenance.TimeDirectory})" + (StoredCfdRunOf(bundle.Provenance.RunId) is { } own ? MeshCardCopy.Clause(own.Run) : "");
        return StoredCfdRunOf(runId) is { } stored
            ? CfdRunShape.WithShapeStatus(text, stored.Run, shapeWork.Lookup(stored.Run, session))
            : text;
    }

    private void RenderSelectedSample()
    {
        var sample = SelectedSample();
        if (sample is null || controller is null)
        {
            ActiveReplay = null;
            replayUnavailableReason = ResultsCopy.ReplayNoSampleNote;
            if (controller?.Inspection is not null && activePreset == FlowVisualizationPreset.Custom)
            {
                string currentHash = controller.ActiveSession.Snapshot().SurfaceHash;
                if (FlowBundleOverride is not { IsLiveGpuSimulation: false } &&
                    TryLoadPersistedOpenFoamFlowBundle(null, currentHash) is null &&
                    TryResolveFreshLiveGpuFrame(currentHash) is not null)
                {
                    activePreset = FlowVisualizationPreset.StreamlinesAndSpanwiseSlices;
                }
            }

            if (activePreset != FlowVisualizationPreset.Custom && controller?.Inspection is not null)
            {
                ApplyActivePresetToCanvas();
            }
            else
            {
                activeFlowBundle = null;
                FieldCanvas.UpdateField(null, showSeparation: false, showVortexCore: false);
                UpdatePresetButtonsVisualState();
                RenderProvenance(null);
            }
            TableTwinList.ItemsSource = Array.Empty<string>();
            RenderReplayState();
            return;
        }

        ApplyManifestToLayerToggles(sample.Manifest);

        bool sepAllowed = sample.Manifest.ResolveLayer(FieldLayerKind.Separation).Available;
        bool vortexAllowed = sample.Manifest.ResolveLayer(FieldLayerKind.VortexCoreCandidates).Available;

        if (!sample.Admitted)
        {
            activeFlowBundle = null;
            FieldCanvas.ClearForFailedSample(sample.StatusLabel);
            UpdatePresetButtonsVisualState();
            RenderProvenance(sample.Provenance);
            RenderTableTwin(sample.TableTwin);
            BuildReplayForSample(sample.SampleId, OsAccessibility.IsReducedMotion());
            return;
        }

        string effectiveVar = activeVariable == "Cf" && sample.SurfaceCfData is not null ? "Cf" : "Cp";
        var surfaceProj = controller.ProjectSurfaceField(sample, effectiveVar);
        RenderTableTwin(surfaceProj.TableTwin);
        BuildReplayForSample(sample.SampleId, OsAccessibility.IsReducedMotion());

        if (activePreset != FlowVisualizationPreset.Custom)
        {
            ApplyActivePresetToCanvas();
            return;
        }

        activeFlowBundle = null;
        UpdatePresetButtonsVisualState();
        FieldCanvas.UpdateField(
            surfaceProj,
            showSeparation: sepAllowed && LayerSeparationToggle.IsChecked == true,
            showVortexCore: vortexAllowed && LayerVortexCoreToggle.IsChecked == true);
        RenderProvenance(surfaceProj.Provenance);
    }

    private void ApplyManifestToLayerToggles(FieldEvidenceManifest manifest)
    {
        void BindInteractiveLayer(FieldLayerKind kind, Avalonia.Controls.Primitives.ToggleButton toggle, TextBlock basisText)
        {
            var desc = manifest.ResolveLayer(kind);
            toggle.IsEnabled = desc.Available;
            if (!desc.Available) toggle.IsChecked = false;
            basisText.Text = desc.Available
                ? (desc.MovingDashLabel is not null ? $"{desc.BasisLabel} · {desc.MovingDashLabel}" : desc.BasisLabel)
                : (desc.UnavailableReason ?? ResultsCopy.ManifestUnavailable);
        }

        void BindManifestRow(FieldLayerKind kind, TextBlock statusText, TextBlock basisText)
        {
            var desc = manifest.ResolveLayer(kind);
            statusText.Text = desc.Available ? ResultsCopy.ManifestAvailableParaView : ResultsCopy.ManifestUnavailable;
            statusText.Classes.Set("available", desc.Available);
            basisText.Text = desc.Available
                ? (desc.MovingDashLabel is not null ? $"{desc.BasisLabel} · {desc.MovingDashLabel}" : desc.BasisLabel)
                : (desc.UnavailableReason ?? ResultsCopy.ManifestUnavailable);
        }

        BindInteractiveLayer(FieldLayerKind.SurfaceCp, LayerSurfaceCpToggle, LayerSurfaceCpBasisText);
        BindInteractiveLayer(FieldLayerKind.SurfaceCf, LayerSurfaceCfToggle, LayerSurfaceCfBasisText);
        BindInteractiveLayer(FieldLayerKind.VortexCoreCandidates, LayerVortexCoreToggle, LayerVortexCoreBasisText);
        BindInteractiveLayer(FieldLayerKind.Separation, LayerSeparationToggle, LayerSeparationBasisText);

        BindManifestRow(FieldLayerKind.SliceVelocity, LayerSliceVelocityStatusText, LayerSliceVelocityBasisText);
        BindManifestRow(FieldLayerKind.Streamlines3D, LayerStreamlinesStatusText, LayerStreamlinesBasisText);
        BindManifestRow(FieldLayerKind.TurbulentKineticEnergy, LayerTkeStatusText, LayerTkeBasisText);
        BindManifestRow(FieldLayerKind.ForceVectors, LayerForceVectorsStatusText, LayerForceVectorsBasisText);
        BindManifestRow(FieldLayerKind.SpanwiseLoading, LayerSpanwiseLoadingStatusText, LayerSpanwiseLoadingBasisText);
        BindManifestRow(FieldLayerKind.Pathlines, LayerPathlinesStatusText, LayerPathlinesBasisText);
    }

    private void RenderProvenance(ProvenanceStrip? strip)
    {
        if (strip is null)
        {
            ProvVariableText.Text = "Variable: Not recorded";
            ProvUnitText.Text = "Unit: Not recorded";
            ProvRangeText.Text = "Range: Not recorded";
            ProvMethodText.Text = "Method: Not recorded";
            ProvSourceRunText.Text = "Sample: Not recorded";
            ProvDepthBasisText.Text = "Depth: Not recorded";
            ProvEvidenceLabelText.Text = "Evidence: Not recorded";
            ProvColormapText.Text = "Colormap: Not recorded";
            ProvAssociationText.Text = "Basis: Not recorded";
            return;
        }

        ProvVariableText.Text = $"Variable: {strip.Variable}";
        ProvUnitText.Text = $"Unit: {strip.Unit}";
        ProvRangeText.Text = $"Range: {strip.RangeWithBasis}";
        ProvMethodText.Text = $"Method: {strip.MethodTierAndVersion}";
        ProvSourceRunText.Text = $"Sample: {strip.SourceRunAndSample}";
        ProvDepthBasisText.Text = $"Depth: {strip.DepthBasis}";
        ProvEvidenceLabelText.Text = $"Evidence: {strip.EvidenceLabel}";
        ProvColormapText.Text = $"Colormap: {strip.ColormapNameAndVersion}";
        ProvAssociationText.Text = $"Basis: {strip.AssociationAndTimeBasis}";
    }

    private void RenderTableTwin(TableTwin twin)
    {
        TableTwinHeadingText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Linked table twin — {twin.Variable} ({twin.Unit}) · {twin.Rows.Count} rows");
        TableTwinList.ItemsSource = twin.Rows
            .Select(r => string.Create(CultureInfo.InvariantCulture,
                $"#{r.Index} · {r.Location} · {r.Variable} = {r.DisplayValue} ({r.StatusFlag})"))
            .ToArray();
    }

    private void RenderReplayState()
    {
        if (ActiveReplay is null)
        {
            ReplayBannerText.Text = ReplaySequence.SeriesBanner;
            ReplayRangeLabelText.Text = ReplaySequence.RangeLockedLabel;
            ReplayFrameStatusText.Text = replayUnavailableReason ?? ResultsCopy.ReplayNoSampleNote;
            ReplayFailureBanner.IsVisible = false;
            ReplayPlayButton.IsEnabled = false;
            ReplayHoldButton.IsEnabled = false;
            ReplayStepBackButton.IsEnabled = false;
            ReplayStepForwardButton.IsEnabled = false;
            ReplayLockRangeToggle.IsEnabled = false;
            syncing = true;
            try
            {
                ReplayScrubSlider.Minimum = 0;
                ReplayScrubSlider.Maximum = 0;
                ReplayScrubSlider.Value = 0;
                ReplayScrubSlider.IsEnabled = false;
            }
            finally
            {
                syncing = false;
            }
            return;
        }

        var series = ActiveReplay;
        ReplayBannerText.Text = series.Banner;
        ReplayRangeLabelText.Text = series.RangeScaleLabel;
        ReplayLockRangeToggle.IsEnabled = true;

        syncing = true;
        try
        {
            ReplayLockRangeToggle.IsChecked = series.RangeLocked;
            ReplayScrubSlider.Minimum = 0;
            ReplayScrubSlider.Maximum = Math.Max(0, series.Frames.Count - 1);
            ReplayScrubSlider.Value = series.CurrentIndex;
            ReplayScrubSlider.IsEnabled = series.Frames.Count > 1;
        }
        finally
        {
            syncing = false;
        }

        ReplayPlayButton.IsEnabled = !series.ReducedMotion && !series.IsPlaying && series.Frames[series.CurrentIndex].Admitted;
        ReplayHoldButton.IsEnabled = series.IsPlaying;
        ReplayStepBackButton.IsEnabled = series.CurrentIndex > 0;
        ReplayStepForwardButton.IsEnabled = series.CurrentIndex + 1 < series.Frames.Count;

        var frame = series.Frames[series.CurrentIndex];
        var prefs = controller?.UnitPreferences ?? UnitPreferences.RiderDefault(Units.Metric);
        ReplayFrameStatusText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Frame {series.CurrentIndex + 1} of {series.Frames.Count} · α {frame.AlphaDeg:0.#}° · V {Labels.Speed(frame.SpeedMs, prefs):0.##} {Labels.SpeedUnit(prefs)} · {(series.IsPlaying ? "Playing" : "Held")}");

        if (!frame.Admitted || series.ActiveFailureReason is not null)
        {
            // Failed-sample pause & clear invariant: clear canvas and metrics BEFORE showing banner.
            activeFlowBundle = null;
            FieldCanvas.ClearForFailedSample(series.ActiveFailureReason ?? "Sample failed");
            UpdatePresetButtonsVisualState();
            ReplayFailureText.Text = $"Playback paused — {series.ActiveFailureReason ?? "Sample failed"}";
            ReplayFailureBanner.IsVisible = true;
            return;
        }

        ReplayFailureBanner.IsVisible = false;
        if (workspace is not null && controller is not null)
        {
            var matched = workspace.Samples.FirstOrDefault(s => string.Equals(s.RunId, frame.RunId, StringComparison.Ordinal));
            if (matched is not null)
            {
                var proj = controller.ProjectSurfaceField(matched, activeVariable == "Cf" && matched.SurfaceCfData is not null ? "Cf" : "Cp");
                RenderTableTwin(proj.TableTwin);
                if (activePreset != FlowVisualizationPreset.Custom)
                {
                    activeFlowBundle = ResolveOrSynthesizeFlowBundle(matched);
                    UpdatePresetButtonsVisualState();
                    ApplyFlowBundleToFieldCanvas(activePreset, activeFlowBundle);
                    if (activeFlowBundle is not null)
                        RenderPresetProvenance(activePreset, activeFlowBundle);
                }
                else
                {
                    FieldCanvas.UpdateField(
                        proj,
                        showSeparation: matched.Manifest.ResolveLayer(FieldLayerKind.Separation).Available && LayerSeparationToggle.IsChecked == true,
                        showVortexCore: matched.Manifest.ResolveLayer(FieldLayerKind.VortexCoreCandidates).Available && LayerVortexCoreToggle.IsChecked == true,
                        rangeMin: series.RangeLocked ? series.LockedScalarMin : null,
                        rangeMax: series.RangeLocked ? series.LockedScalarMax : null);
                    RenderProvenance(proj.Provenance);
                }
            }
        }
    }

    private void RenderCandidateLadder()
    {
        if (workspace is null)
        {
            CandidateList.ItemsSource = Array.Empty<string>();
            CandidateParetoSummaryText.Text = "";
            CandidateEmptyReasonText.IsVisible = false;
            AcceptAsDraftButton.IsEnabled = false;
            RebaseDraftButton.IsEnabled = false;
            return;
        }

        var ladder = workspace.CandidateLadder;
        CandidateParetoSummaryText.Text = string.Create(CultureInfo.InvariantCulture,
            $"{ladder.Candidates.Count} candidate(s) · {ladder.ParetoCandidateIds.Count} Pareto-optimal");

        CandidateEmptyReasonText.IsVisible = !string.IsNullOrWhiteSpace(ladder.EmptyReason);
        CandidateEmptyReasonText.Text = ladder.EmptyReason ?? "";

        syncing = true;
        try
        {
            CandidateList.ItemsSource = ladder.Candidates.Select(c =>
            {
                string tierSummary = string.Join(" | ", c.TierGroups.Select(tg =>
                    $"{tg.Tier}: " + string.Join(", ", tg.Objectives.Select(o =>
                        string.Create(CultureInfo.InvariantCulture, $"{o.Name}={o.Value:G4}")))));
                return $"{c.CandidateId[..Math.Min(8, c.CandidateId.Length)]} · {c.Status}{(c.IsParetoOptimal ? " · Pareto" : "")} · {tierSummary}";
            }).ToArray();

            if (ladder.Candidates.Count == 0)
            {
                selectedCandidateId = null;
                CandidateList.SelectedIndex = -1;
            }
            else
            {
                int idx = selectedCandidateId is null
                    ? 0
                    : ladder.Candidates.ToList().FindIndex(c => string.Equals(c.CandidateId, selectedCandidateId, StringComparison.Ordinal));
                if (idx < 0) idx = 0;
                selectedCandidateId = ladder.Candidates[idx].CandidateId;
                CandidateList.SelectedIndex = idx;
            }
        }
        finally
        {
            syncing = false;
        }

        RenderCandidateActions();
    }

    private void RenderCandidateActions()
    {
        if (workspace is null || selectedCandidateId is null)
        {
            AcceptAsDraftButton.IsEnabled = false;
            RebaseDraftButton.IsEnabled = false;
            CandidateDraftStatusText.Text = "";
            return;
        }

        var row = workspace.CandidateLadder.Candidates
            .FirstOrDefault(c => string.Equals(c.CandidateId, selectedCandidateId, StringComparison.Ordinal));
        if (row is null)
        {
            AcceptAsDraftButton.IsEnabled = false;
            RebaseDraftButton.IsEnabled = false;
            return;
        }

        AcceptAsDraftButton.IsEnabled = row.AcceptEnabled;
        RebaseDraftButton.IsEnabled = !row.AcceptEnabled;
        CandidateDraftStatusText.Text = row.AcceptEnabled
            ? "Ready to open as a previewed CAD draft (accepted geometry stays unchanged until Apply)."
            : (row.AcceptDisabledReason ?? "");
    }

    private void HandleAcceptCandidateDraft(bool rebase)
    {
        if (controller is null || workspace is null || selectedCandidateId is null) return;
        var stored = storedCandidates.FirstOrDefault(s =>
            s.Integrity == CfdRecordIntegrity.Intact &&
            string.Equals(s.Candidate.CandidateId, selectedCandidateId, StringComparison.Ordinal));
        if (stored is null) return;

        CandidateGeometryDraft draft = rebase
            ? CandidateLadder.BuildRebasedDraft(
                stored.Candidate,
                workspace.CurrentAcceptedId,
                workspace.CurrentSurfaceHash,
                measuredDeviationMeters: 0.0)
            : CandidateLadder.BuildGeometryDraft(
                stored.Candidate,
                workspace.CurrentAcceptedId,
                workspace.CurrentSurfaceHash);

        if (!draft.AcceptEnabled)
        {
            CandidateDraftStatusText.Text = draft.RefusalReason ?? "Accept disabled — base revision moved.";
            StatusReported?.Invoke(new StatusReport(CandidateDraftStatusText.Text, ReportKind.Warning));
            return;
        }

        controller.AcceptCandidateAsDraft(draft);
        CandidateDraftStatusText.Text = draft.IsRebased
            ? $"Rebased candidate {draft.CandidateId[..Math.Min(8, draft.CandidateId.Length)]} opened as CAD draft."
            : $"Candidate {draft.CandidateId[..Math.Min(8, draft.CandidateId.Length)]} opened as CAD draft.";
        controller.RecordAudit(
            area: "results",
            action: draft.IsRebased ? "candidate.rebase_draft" : "candidate.accept_draft",
            outcome: "ok",
            summary: CandidateDraftStatusText.Text,
            persistInProjectSession: false);
        StatusReported?.Invoke(new StatusReport(CandidateDraftStatusText.Text));
    }

    private void HandleOpenParaView()
    {
        if (string.IsNullOrWhiteSpace(CaseRootDirectory))
        {
            var avail = ParaViewHandoff.Prepare(ParaViewLocatorOverride);
            ParaViewStatusText.Text = avail.Message;
            StatusReported?.Invoke(new StatusReport(avail.Message, ReportKind.Warning));
            return;
        }

        try
        {
            var result = ParaViewHandoff.Launch(CaseRootDirectory, ParaViewLocatorOverride, starter: ParaViewStarterOverride);
            ParaViewStatusText.Text = result.Message;
            StatusReported?.Invoke(new StatusReport(result.Message, result.Launched ? ReportKind.Info : ReportKind.Warning));
        }
        catch (ContractError err)
        {
            ParaViewStatusText.Text = err.Reason ?? err.Code;
            StatusReported?.Invoke(new StatusReport(ParaViewStatusText.Text, ReportKind.Warning));
        }
    }

    internal static CfdWorkbench.Core.Assistant.AssistantValidationInput BuildResultsValidationInput(
        UnifiedResultSample sample,
        string question)
    {
        ArgumentNullException.ThrowIfNull(sample);
        var sepLayer = sample.Manifest.ResolveLayer(FieldLayerKind.Separation);
        var availableLayers = sample.Manifest.Layers
            .Where(l => l.Available)
            .Select(l => l.Kind.ToString())
            .ToHashSet(StringComparer.Ordinal);
        return new CfdWorkbench.Core.Assistant.AssistantValidationInput(
            CfdWorkbench.Core.Assistant.AssistantArea.Results,
            CfdWorkbench.Core.Assistant.AssistantProposalKind.ResultsExplanation,
            UserPrompt: question,
            SampleRunId: sample.RunId,
            SeparationLayerAvailable: sepLayer.Available,
            SeparationCriterion: sepLayer.Available ? sepLayer.SeparationCriterion : null,
            AvailableLayerIds: availableLayers,
            AllowedRunIds: new HashSet<string>(StringComparer.Ordinal) { sample.RunId },
            SharedContextText: $"{sample.RunId} {sample.Tier} alpha={sample.AlphaDeg} speed={sample.SpeedMs}");
    }

    internal CfdWorkbench.Core.Assistant.AssistantValidationInput? BuildCurrentSampleValidationInput(string question) =>
        SelectedSample() is { } sample ? BuildResultsValidationInput(sample, question) : null;

    private async Task HandleAskAboutResultAsync()
    {
        var sample = SelectedSample();
        if (sample is null) return;
        string question = AskResultInput.Text ?? "";

        if (controller is not null && controller.Assistant.IsReadyForProposals && TopLevel.GetTopLevel(this) is Window owner)
        {
            var valInput = BuildResultsValidationInput(sample, question);
            var preview = await controller.Assistant.PreparePreviewAsync(
                new CfdWorkbench.Analysis.Assistant.AssistantPreviewRequest(
                    CfdWorkbench.Core.Assistant.AssistantArea.Results,
                    CfdWorkbench.Core.Assistant.AssistantProposalKind.ResultsExplanation,
                    "Explain the selected CFD result sample using only supported field evidence. Never diagnose separation without wall tau_w.",
                    question,
                    ValidationContext: valInput));
            if (preview.Allowed && preview.Prepared is not null)
            {
                var dlg = new Assistant.AssistantConsentPreviewDialog(controller.Assistant, preview.Prepared, valInput)
                {
                    RequestedThemeVariant = owner.ActualThemeVariant
                };
                await dlg.ShowDialog(owner);
                if (dlg.EditPromptRequested)
                {
                    AskResultInput.Focus();
                    UpdateResultsNextActions("Prompt returned for editing. Offline evidence tools remain ready.");
                    return;
                }
                if (dlg.ExecutionResult?.Validation is { } val)
                {
                    AskResultAnswerText.Text = val.DisplayText;
                    AskResultAnswerText.IsVisible = true;
                    UpdateResultsNextActions(val.DisplayText);
                }
                else
                {
                    string terminalNote = dlg.ExecutionResult?.ErrorMessage
                        ?? "Assistant Q&A ended without a response. Offline evidence tools remain ready.";
                    UpdateResultsNextActions(terminalNote);
                }
                return;
            }
        }

        var answer = ResultsService.AskAboutResult(sample, question);
        AskResultAnswerText.Text = answer.Answer;
        AskResultAnswerText.IsVisible = true;
        UpdateResultsNextActions(answer.Answer);
    }

    private UnifiedResultSample? SelectedSample()
    {
        if (workspace is null || selectedSampleId is null) return null;
        return workspace.Samples.FirstOrDefault(s => string.Equals(s.SampleId, selectedSampleId, StringComparison.Ordinal));
    }
}
