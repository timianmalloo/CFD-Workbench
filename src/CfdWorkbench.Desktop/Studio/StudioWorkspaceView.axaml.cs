using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Persistence;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>The 9 explicit UX states of CFD Studio v2.</summary>
public enum StudioUxState
{
    Empty,
    Grilling,
    Candidate,
    CfdGrilling,
    Running,
    Complete,
    Stale,
    Error,
    Offline
}

/// <summary>The 3 single-focus visual surfaces in the right pane of CFD Studio.</summary>
public enum StudioRightSurface
{
    Flow3D,
    Table,
    Verdict
}

/// <summary>One chronological entry shown in the left CLI stream.</summary>
public sealed record StudioStreamEntry(
    string EntryId,
    string Kind,
    string CommandOrPrompt,
    string Summary,
    string? HashOrDelta = null,
    bool CanUndo = false,
    string? RepairCommand = null,
    string? RepairLabel = null,
    bool ShowConfigureAssistant = false,
    StudioEditExecutionPlan? OfflineEditPlan = null,
    string? AnsweredQuestionId = null,
    IReadOnlyList<string>? AnsweredSimSlots = null);

/// <summary>One slash-command autocomplete entry shown in the live `/` palette.</summary>
public sealed record StudioSlashPaletteItem(string Verb, string Usage, string Summary);

/// <summary>
/// CFD Studio v2 primary workspace view (Wave 3).
/// Implements the sparse industrial-design split layout (38% CLI stream, 62% single-focus visual canvas)
/// over existing <c>Styles.axaml</c> tokens, zero C# <c>event</c> declarations, zero new live regions,
/// shared <see cref="WorkbenchController"/> / <see cref="AuthoringSession"/> state, and full Ruling 329 D1 disclosures.
/// </summary>
public sealed partial class StudioWorkspaceView : UserControl
{
    private static readonly IReadOnlyList<StudioSlashPaletteItem> SlashCatalog =
    [
        new("/seed", "/seed wingfoil-race", "Seed a starting hydrofoil from a discipline preset"),
        new("/edit", "/edit washout -0.6deg", "Edit washout, thickness, tip, tip-chord, taper, sweep, straighten, ar, area, or span"),
        new("/edit washout", "/edit washout -0.6deg", "Adjust tip twist washout in degrees"),
        new("/edit tc", "/edit tc 11.4%", "Set or delta root thickness ratio"),
        new("/edit tip", "/edit tip 12mm --rail both", "Set tip corner radius or shape (sharp, radius, round)"),
        new("/edit tip-chord", "/edit tip-chord 35mm", "Set or delta flat tip chord"),
        new("/edit root-chord", "/edit root-chord 115mm", "Set or delta root chord"),
        new("/edit taper", "/edit taper 0.30", "Set planform taper ratio"),
        new("/edit sweep", "/edit sweep +3deg --rail leading", "Adjust leading or trailing edge sweep angle"),
        new("/edit straighten", "/edit straighten 85% --rail trailing", "Straighten leading or trailing rail toward linear taper"),
        new("/edit ar", "/edit ar 8.8", "Rescale aspect ratio"),
        new("/edit dihedral", "/edit dihedral moustache", "Raise the inner wing and droop the tips"),
        new("/edit area", "/edit area 830cm2", "Rescale projected wing area"),
        new("/edit span", "/edit span 920mm", "Rescale wing span"),
        new("/tweak", "/tweak sweep +2deg --rail leading", "Quick delta adjustment to a geometry parameter"),
        new("/grill", "/grill", "Review parameter tradeoffs"),
        new("/analyze", "/analyze", "Check the candidate against this brief"),
        new("/visualize", "/visualize", "Run real-time GPU 3D Lattice Boltzmann fluid exploration (/live)"),
        new("/visualize 2d", "/visualize 2d", "Inspect live 2D fluid flow and force vectors at the active spanwise slice"),
        new("/visualize pause", "/visualize pause", "Pause live GPU 3D fluid stepping on the current frame"),
        new("/visualize resume", "/visualize resume", "Resume live GPU 3D fluid stepping"),
        new("/visualize reset", "/visualize reset", "Reset live GPU 3D wake to uniform freestream equilibrium"),
        new("/visualize stop", "/visualize stop", "Stop live GPU 3D fluid exploration and restore static preview"),
        new("/session", "/session status", "Review, rename or start a Studio session"),
        new("/history", "/history", "Review the current session and its audit trail"),
        new("/audit", "/audit tail 20", "Filter the audit log by area or outcome"),
        new("/solve", "/solve", "Configure and run a 3D OpenFOAM verification solve"),
        new("/slice", "/slice 0.38", "Move the 3D spanwise section plane to a normalized span"),
        new("/flow", "/flow shear", "Switch 3D flow field (cp, vcrit, shear, wake, yplus)"),
        new("/compare", "/compare", "Inspect side-by-side local, 3D CFD, or revision comparison rows"),
        new("/explain", "/explain the foil section choice", "Explain active section, planform, twist, tip, stiffness, or hydro choices"),
        new("/verdict", "/verdict", "Open the 3-part assessment verdict and proposed actions"),
        new("/manual", "/manual", "Switch to the full Manual Workbench"),
        new("/undo", "/undo", "Undo the previous geometry change"),
        new("/eval", "/eval", StudioCopy.EvalSlashSummary),
        new("/layout", "/layout docked", StudioCopy.LayoutSlashSummary),
        new("/wing", "/wing brief", StudioCopy.WingSlashSummary),
        new("/wing brief", "/wing brief --discipline downwind --mass-kg 85 --speeds-kn 9.5,14,19.5", StudioCopy.WingBriefSlashSummary),
        new("/wing strategize", "/wing strategize", StudioCopy.WingStrategizeSlashSummary),
        new("/wing council", "/wing council", StudioCopy.WingCouncilSlashSummary),
        new("/wing council stop", "/wing council stop", StudioCopy.WingCouncilStopSlashSummary),
        new("/wing goal-seek", "/wing goal-seek --budget 6", StudioCopy.WingGoalSeekSlashSummary),
        new("/wing promote", "/wing promote ", StudioCopy.WingPromoteSlashSummary),
        new("/wing help", "/wing help", StudioCopy.WingHelpSlashSummary)
    ];

    private const string DefaultFoilReq2Template =
        """
        foilreq "2.0" {
          brief {
            discipline: wingfoil-race;
            skill: advanced;
          }
          rider {
            mass: 85 kg @defaulted("Standard 85 kg rider baseline");
          }
          water {
            kind: salt @defaulted("Standard coastal seawater assumption");
            temp: 15 C @defaulted("Standard 15 C water temperature");
          }
          envelope {
            max_span: <= 1050 mm soft(0.8) @defaulted("Default span envelope");
          }
          stiffness {
            construction: skin_over_core @defaulted("Standard carbon skin over foam core");
            laminate: ud-hm-carbon-175 @defaulted("High-modulus carbon sizing baseline");
            fiber_bias_deg: 15 deg @defaulted("Default spanwise-plus-bias layup");
            skin_thickness: 1.2 mm @defaulted("Default 1.2 mm carbon skin thickness");
            max_tip_deflection: <= 2.0 % soft(0.8) @defaulted("Preliminary 1g deflection target");
            scope: "sizing-only-not-structural-signoff";
          }
          objectives {
            cavitation_ceiling: >= 28 kn high @stated;
            takeoff_speed: <= 10 kn medium @defaulted("Low-end pumping lift target");
          }
        }
        """;

    private static readonly Lazy<FoilReq2Document> DefaultFoilReq2 = new(LoadDefaultFoilReq2);

    private static FoilReq2Document LoadDefaultFoilReq2()
    {
        var parsed = FoilReq2Parser.Parse(DefaultFoilReq2Template);
        if (!parsed.IsValid || parsed.Document is null)
            throw new InvalidOperationException($"Default FoilReq 2.0 template failed to parse: {parsed.ErrorMessage}");
        var validation = FoilReq2Validator.Validate(parsed.Document);
        if (validation.HasBlockingError)
        {
            var first = validation.Findings.FirstOrDefault(f => f.Severity == "error");
            throw new InvalidOperationException($"Default FoilReq 2.0 template failed validation: {first?.Message ?? "blocking error"}");
        }
        return parsed.Document;
    }

    private readonly List<StudioStreamEntry> streamEntries = [];
    private readonly List<GrillResolution> stage1History = [];
    private readonly Dictionary<string, StudioLocalEvaluation> localEvalCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SurfaceView> candidateSurfaceCache = new(StringComparer.Ordinal);
    private StudioTerminalHistory terminalHistory = new();
    private long localEvalGeneration;

    private IReadOnlyList<StudioSlashPaletteItem> activePaletteMatches = [];
    private int selectedPaletteIndex;
    private bool paletteNavigatedByUser;
    private bool applyingHistoryNavigation;
    private bool executingStudioMutation;
    private bool isSubmittingCommand;
    private bool showingEmptyPromptNotice;
    private KeyModifiers lastObservedKeyModifiers;
    private WorkbenchController? controller;
    private FoilReq2Document? activeFoilReq;
    private StudioSimReqGrillStep? activeSimReqStep;
    private StudioEditGrillSession? activeEditGrill;
    private PendingStudioByokConsent? pendingByokConsent;
    private (string SurfaceHash, string Summary)? assistantVerdictOverride;
    private (string LabelA, byte[] BytesA, string SurfaceHashA, string LabelB, byte[] BytesB, string SurfaceHashB)? activeRevisionComparison;
    private StudioLocalEvaluation? latestLocalEval;
    private FlowArtifactBundle? latestFlowBundle;
    private string? suppressedLocalPreviewSurfaceHash;
    private bool restoreFlowInFlight;

    // The side pane's states (plan items 14 and 15): what each part waits for when it has nothing to show.
    internal const string LiveCurvesNoRun = "No run yet. The residuals, lift and drag show here while a solve runs."; // COPY-1121
    internal const string SectionCpNoFlow = "No flow result yet. The pressure at the slice shows here when a solve has a result."; // COPY-1122
    internal const string SectionCpWhileSolving = "The pressure at the slice shows when the run has a result."; // COPY-1123
    internal const string SectionCpStale = "The flow result is of an earlier version of this wing, so the pressure at the slice is not shown."; // COPY-1124
    internal const string SectionCpNoSection = "This flow result has no section at this span."; // COPY-1125
    internal const string SectionCpLocalWorking = "The local curve is still being worked out."; // COPY-1126

    /// <summary>Builds the local section solver for a flow result, off the window's thread; a check swaps in one it holds or refuses.</summary>
    internal Func<byte[], FlowArtifactProvenance, Task<(StudioFlowCharts.LocalSectionSolver? Solver, string? Unavailable)>> SectionSolverFactory { get; set; } =
        (foil, at) => StudioSectionCpPlotView.CreateLocalSolver(foil, at);
    private StudioAssessmentNarrative? latestNarrative;
    private StudioProofState? latestProofState;
    private CancellationTokenSource? liveStreamCts;
    private bool samplingVelocity;
    private readonly DispatcherTimer busyHeartbeatTimer;
    private ActiveStudioBusyOperation? activeBusyOp;
    private readonly Queue<string> studioBusyConsoleLines = new();
    private CancellationTokenSource? activeBusyCts;
    private bool syncingControls;
    private bool offlineDismissed;
    private string? lastObservedSurfaceHash;
    private string? lastStudioCommittedHash;
    private string? activeNotebookReqVersionId;
    private string? pendingAiInitialBriefPrompt;
    private string? pendingAiOfflineSeedCommand;
    private bool pendingAiCandidateAfterStage1;

    /// <summary>Parameterless constructor required by Avalonia XAML loader (zero AVLN3001 warnings).</summary>
    public StudioWorkspaceView()
    {
        InitializeComponent();
        busyHeartbeatTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        busyHeartbeatTimer.Tick += (_, _) => RefreshStudioBusyTick();
        BindStaticDisclosures();
        WireInteractions();
        WireWorkflow();
        WireLiveGpu();
        WireSessionControls();
        var baseGrillCommit = StudioInfeasibleGrillCard.OnAdjustmentCommitted;
        StudioInfeasibleGrillCard.OnAdjustmentCommitted = adjustment => HandleInfeasibleGrillAdjustment(adjustment, baseGrillCommit);
        LiveCurvesEmptyText.Text = LiveCurvesNoRun;
        ShowSectionCp(null);
        activeFoilReq = DefaultFoilReq2.Value;
        SetUxState(StudioUxState.Empty);
        SetRightSurface(StudioRightSurface.Flow3D);
        WireStudioLayout();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SubscribeHub();
        RefreshEvalGate();
        OnLiveGpuAttached();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            OnStudioVisibilityChanged();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnsubscribeHub();
        CancelActiveStudioBusyOperation();
        busyHeartbeatTimer.Stop();
        StopLiveStream();
        StopLiveGpuFlow(restoreStaticPreview: false);
        base.OnDetachedFromVisualTree(e);
    }

    public TextBox CommandInput => CommandInputBox;
    public ScrollViewer StreamScrollViewer => CliScrollViewer;
    public Border TailRail => LiveTailRail;
    public StudioTerminalHistory TerminalHistory => terminalHistory;
    public StudioFlowViewportControl Viewport => FlowViewport;
    public StudioSlice2DViewportControl Slice2DCanvas => Slice2DViewport;
    public Slider SliceSlider => SliceEtaSlider;
    public string PromptPrefix => PromptPrefixText.Text ?? "";
    public string TerminalStatus => TerminalStatusText.Text ?? "";
    public bool IsJumpTailVisible => JumpTailButton.IsVisible;

    // Callback properties (zero C# event declarations — check-event-subscribers.py compliant).
    public Action<StatusReport>? OnStatusReported { get; set; }
    public Action? OnToggleManualWorkbench { get; set; }
    public Action? OnConfigureAssistant { get; set; }
    public Action<StudioUxState>? OnUxStateChanged { get; set; }
    public Action<StudioCommandOutcome>? OnCommandExecuted { get; set; }

    public StudioUxState UxState { get; private set; } = StudioUxState.Empty;
    public StudioRightSurface ActiveRightSurface { get; private set; } = StudioRightSurface.Flow3D;
    public FlowVisualizationPreset ActiveFlowVisualizationPreset { get; private set; } = FlowVisualizationPreset.Custom;
    public IReadOnlyList<StudioStreamEntry> StreamEntries => streamEntries;
    public StudioLocalEvaluation? LatestLocalEvaluation => latestLocalEval;
    public FlowArtifactBundle? LatestFlowBundle => latestFlowBundle;
    public StudioAssessmentNarrative? LatestNarrative => latestNarrative;
    /// <summary>The gates as shown: derived from the stored facts on every read (<see cref="ShownProof"/>).</summary>
    public StudioProofState? LatestProofState => ShownProof();
    public FoilReq2Document? ActiveFoilReq => activeFoilReq;
    public StudioSimReqGrillStep? ActiveSimReqStep => activeSimReqStep;
    public StudioEditGrillSession? ActiveEditGrill => activeEditGrill;
    public bool IsSlashPaletteOpen => SlashPalettePopup.IsVisible;
    public bool IsSubmittingCommand => isSubmittingCommand;
    public bool IsLiveRunActive => liveStreamCts is not null && !liveStreamCts.IsCancellationRequested;
    public string ActiveSliceMetricsText => SliceMetricsText.Text ?? "";
    public string ActiveStatusIndicator => StatusIndicatorText.Text ?? "";
    public int Stage1ProvenanceCount => Stage1ProvenancePanel.Children.Count;
    public int Stage1OptionCount => Stage1OptionsPanel.Children.Count(c => c.Name != "Stage1OtherOptionButton");
    public bool IsWallShearSelected => LayerWallShearToggle.IsChecked == true;

    public void BindController(
        WorkbenchController targetController,
        Action<StatusReport>? reportStatus = null,
        Action? toggleManualWorkbench = null)
    {
        controller = targetController ?? throw new ArgumentNullException(nameof(targetController));
        if (reportStatus is not null) OnStatusReported = reportStatus;
        if (toggleManualWorkbench is not null) OnToggleManualWorkbench = toggleManualWorkbench;
        if (VisualRoot is not null) SubscribeHub();
        SyncFromController();
        RefreshEvalGate();
    }

    /// <summary>Synchronizes Studio state, receipts, proof gates, local evaluation, and persisted <c>Envelope.Studio</c> with the shared controller.</summary>
    public void SyncFromController()
    {
        if (controller is null)
        {
            RefreshAllSurfaces();
            return;
        }

        curveUnits = null;
        StudioSessionRecord? persisted;
        try { persisted = controller.ActiveSession.ReadStudioSession(); }
        catch (ContractError) { persisted = null; }
        if (!executingStudioMutation) RestoreSession(controller, persisted);
        var inspection = controller.Inspection;
        if (inspection is null)
        {
            if (IsLiveGpuActive)
                StopLiveGpuFlow(restoreStaticPreview: false);
            ProjectTitleText.Text = "CFD Studio";
            RevisionChipText.Text = "No wing";
            latestLocalEval = null;
            latestNarrative = null;
            lastObservedSurfaceHash = null;
            FlowViewport.CandidateSurface = reviewSurface;
            latestProofState = StudioProofLedger.EvaluateGates(null, null, false);
            if (UxState is not (StudioUxState.Grilling or StudioUxState.Error or StudioUxState.Offline))
                SetUxState(StudioUxState.Empty);
            RefreshAllSurfaces();
            return;
        }

        string displayName = ShellHost.DocumentDisplayName(controller) ?? "Untitled foil";
        ProjectTitleText.Text = displayName;
        int ord = Math.Max(1, controller.CurrentRevisionOrdinal);
        string surfaceHash = inspection.Authored.Binding.SurfaceHash ?? "";
        string shortHash = surfaceHash.Length >= 8 ? surfaceHash[..8] : surfaceHash;
        RevisionChipText.Text = $"r{ord} · {shortHash}";

        // FR-090: another foil (or the same one, reopened) shows its own solved flow, not the last foil's points.
        if (!ReferenceEquals(flowRestoredFor, controller.ActiveSession))
        {
            if (IsLiveGpuActive)
                StopLiveGpuFlow(restoreStaticPreview: false);
            flowRestoredFor = controller.ActiveSession;
            suppressedLocalPreviewSurfaceHash = null;
            restoreFlowInFlight = false;
            if (latestFlowBundle is null && FlowViewport.Bundle is { IsLocalSynthesis: true })
                FlowViewport.Bundle = null;
            solvedPoints = [];
            shownPointNote = null;
            ShowSolvedPoints();
            if (!IsSolveRunning) ClearLiveCurves();
            _ = RestoreFlowAsync(controller.ActiveSession, surfaceHash);
        }

        bool hadPreviousHash = lastObservedSurfaceHash is not null;
        bool geometryChanged = !string.Equals(lastObservedSurfaceHash, surfaceHash, StringComparison.Ordinal);
        if (geometryChanged)
        {
            suppressedLocalPreviewSurfaceHash = null;
            EndCandidateReview();
        }
        lastObservedSurfaceHash = surfaceHash;

        // UX-STU-2: when Manual Workbench mutates the foil while outside Studio, append a 1-line CLI receipt.
        if (!executingStudioMutation && hadPreviousHash && geometryChanged &&
            !string.Equals(surfaceHash, lastStudioCommittedHash, StringComparison.Ordinal) &&
            !streamEntries.Any(e => !string.IsNullOrEmpty(shortHash) && (e.HashOrDelta?.Contains(shortHash, StringComparison.Ordinal) ?? false)))
        {
            string manualSummary = controller.Estimates is { } est
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Manual Workbench update on revision r{ord} ({est.SpanMeters * 1000.0:0} mm span, {est.AreaSquareMeters * 1e4:0} cm2, AR {est.AspectRatio:0.00}).")
                : $"Manual Workbench update on revision r{ord}.";
            AppendStreamEntry("manual-edit", "Manual Workbench", manualSummary, $"r{ord} · {shortHash}", canUndo: controller.CanUndo);
            PersistTurnToEnvelope("manual-edit", "Manual Workbench", manualSummary, 0.0, mutatedGeometry: true);
        }

        bool hasCertified = inspection.Geometry.Status == GeometryStatus.Certified;
        latestProofState = StudioProofLedger.EvaluateGates(persisted, surfaceHash, hasCertified);

        if (IsLiveGpuActive)
            SyncLiveGpuWithActiveGeometry(surfaceHash);

        // Mark flow bundle stale if active geometry moved past the flow bundle's surface hash
        bool bundleStale = !IsLiveGpuActive &&
                           ((latestFlowBundle is not null &&
                             !string.Equals(latestFlowBundle.Provenance.SurfaceHash, surfaceHash, StringComparison.Ordinal)) ||
                            (FlowViewport.Bundle is { IsLiveGpuSimulation: true } shownGpu &&
                             !string.Equals(shownGpu.Provenance.SurfaceHash, surfaceHash, StringComparison.Ordinal)));
        FlowViewport.IsFlowStale = bundleStale;
        FlowViewport.CandidateSurface = reviewSurface ?? ResolveCandidateSurface(inspection.Authored.Binding.SourceHash, surfaceHash, ord);

        if (geometryChanged || latestLocalEval is null || !string.Equals(latestLocalEval.SurfaceHash, surfaceHash, StringComparison.Ordinal))
        {
            if (localEvalCache.TryGetValue(surfaceHash, out var cachedEval))
            {
                latestLocalEval = cachedEval;
                if (cachedEval.Stiffness is not null)
                    FlowViewport.StiffnessGhost = cachedEval.Stiffness;
                RebuildNarrative();
            }
            else
            {
                latestLocalEval = null;
                latestNarrative = null;
                FlowViewport.StiffnessGhost = null;
                bool studioActive = IsVisible || this.FindAncestorOfType<ShellHost>()?.IsStudioActive == true;
                if (studioActive && !executingStudioMutation)
                    ScheduleLocalEvaluation(surfaceHash);
            }
        }

        if (bundleStale && UxState is StudioUxState.Complete or StudioUxState.Candidate)
        {
            SetUxState(StudioUxState.Stale);
        }
        else if (UxState == StudioUxState.Empty)
        {
            bool offline = !controller.Assistant.HasApiKey && !offlineDismissed;
            SetUxState(offline ? StudioUxState.Offline : StudioUxState.Candidate);
        }

        RefreshAllSurfaces();
    }

    public void SetUxState(StudioUxState state, string? detail = null)
    {
        UxState = state;
        bool hasWing = controller?.Inspection is not null;

        StaleBanner.IsVisible = state == StudioUxState.Stale;
        ErrorBanner.IsVisible = state == StudioUxState.Error;
        OfflineBanner.IsVisible = state == StudioUxState.Offline;
        LiveRunStrip.IsVisible = state == StudioUxState.Running || IsSolveRunning;   // a run goes on for hours beside other work

        if (state == StudioUxState.Error && !string.IsNullOrWhiteSpace(detail))
            ErrorBannerText.Text = SanitizeUserText(detail);
        else if (state == StudioUxState.Stale)
            StaleBannerText.Text = detail is { Length: > 0 } ? SanitizeUserText(detail) : StudioCopy.StaleFlowCaption;

        EmptyWelcomeCard.IsVisible = state == StudioUxState.Empty && streamEntries.Count == 0 && !hasWing;
        Stage1GrillCard.IsVisible = state == StudioUxState.Grilling;
        Stage2GrillCard.IsVisible = state == StudioUxState.CfdGrilling;
        EditGrillCard.IsVisible = activeEditGrill is not null && state is not (StudioUxState.Grilling or StudioUxState.CfdGrilling);

        FlowViewport.IsLoading = state == StudioUxState.Running;
        FlowViewport.IsFlowStale = !IsLiveGpuActive && (state == StudioUxState.Stale ||
            (latestFlowBundle is not null &&
             controller?.Inspection is { } insp &&
             !string.Equals(latestFlowBundle.Provenance.SurfaceHash, insp.Authored.Binding.SurfaceHash, StringComparison.Ordinal)));

        StatusIndicatorText.Text = state switch
        {
            StudioUxState.Empty => "Empty",
            StudioUxState.Grilling => "Brief setup",
            StudioUxState.Candidate => "Candidate",
            StudioUxState.CfdGrilling => "Sim setup",
            StudioUxState.Running => "Solving",
            StudioUxState.Complete => "Complete",
            StudioUxState.Stale => "Out of date",
            StudioUxState.Error => "Error",
            StudioUxState.Offline => "Offline",
            _ => "Ready"
        };
        if (IsEvalRequired() && state is not (StudioUxState.Running or StudioUxState.Error))
            StatusIndicatorText.Text = StudioCopy.EvalRequiredStatus;

        if (state == StudioUxState.Grilling)
        {
            RefreshStage1GrillCard();
            Dispatcher.UIThread.Post(CliScrollViewer.ScrollToEnd, DispatcherPriority.Background);
        }
        else if (state == StudioUxState.CfdGrilling)
        {
            RefreshStage2GrillCard();
            Dispatcher.UIThread.Post(CliScrollViewer.ScrollToEnd, DispatcherPriority.Background);
        }

        UpdatePromptChrome();
        OnUxStateChanged?.Invoke(state);
    }

    public void SetRightSurface(StudioRightSurface surface)
    {
        ActiveRightSurface = surface;
        Flow3DSurface.IsVisible = surface == StudioRightSurface.Flow3D;
        TableSurface.IsVisible = surface == StudioRightSurface.Table;
        VerdictSurface.IsVisible = surface == StudioRightSurface.Verdict;

        syncingControls = true;
        try
        {
            ModeFlow3DButton.IsChecked = surface == StudioRightSurface.Flow3D;
            ModeTableButton.IsChecked = surface == StudioRightSurface.Table;
            ModeVerdictButton.IsChecked = surface == StudioRightSurface.Verdict;
        }
        finally
        {
            syncingControls = false;
        }

        if (surface == StudioRightSurface.Table) RefreshTableSurface();
        else if (surface == StudioRightSurface.Verdict) RefreshVerdictSurface();
    }

    public void SetCameraPreset(StudioCameraPreset preset)
    {
        FlowViewport.SetCameraPreset(preset);
        UpdateCameraPresetButtons(preset);
    }

    public void SetSliceEta(double eta)
    {
        double clamped = Math.Clamp(eta, StudioCamera3D.MinSliceEta, StudioCamera3D.MaxSliceEta);
        syncingControls = true;
        try
        {
            SliceEtaSlider.Value = clamped;
            FlowViewport.SetSliceEta(clamped, notify: false);
        }
        finally
        {
            syncingControls = false;
        }
        UpdateSliceCardReadout(clamped);
        if (ActiveRightSurface == StudioRightSurface.Table)
            RefreshTableSurface();
    }

    /// <summary>Loads a 3D flow diagnostic bundle and optional stiffness sizing overlay into the viewport, table, and verdict.</summary>
    public void LoadFlowBundle(FlowArtifactBundle bundle, StiffnessSizingResult? stiffness = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        if (IsLiveGpuActive && !bundle.IsLiveGpuSimulation)
            StopLiveGpuFlow(restoreStaticPreview: false);
        latestFlowBundle = bundle;
        EndCandidateReview();
        FlowViewport.Bundle = bundle;
        if (stiffness is not null)
            FlowViewport.StiffnessGhost = stiffness;
        else if (latestLocalEval?.Stiffness is { } localStiff)
            FlowViewport.StiffnessGhost = localStiff;

        bool stale = controller?.Inspection is { } insp &&
                     !string.Equals(bundle.Provenance.SurfaceHash, insp.Authored.Binding.SurfaceHash, StringComparison.Ordinal);
        FlowViewport.IsFlowStale = stale;
        RebuildNarrative();
        SetUxState(stale ? StudioUxState.Stale : StudioUxState.Complete);
        RefreshAllSurfaces();
    }

    /// <summary>Applies one live monitor frame from <see cref="StudioInSituStreamer"/> to the Run strip and viewport.</summary>
    public void ApplyStreamFrame(StudioStreamFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (samplingVelocity) return; // A poll posted before cancellation can arrive after the last iteration.
        var tel = frame.Telemetry;
        LiveCurves.ApplyFrame(frame);
        ShowLiveCurves();
        RunIterationText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Iteration {tel.Iteration} · {(frame.ElapsedSeconds < 120 ? $"{frame.ElapsedSeconds:0.0} s" : $"{frame.ElapsedSeconds / 60:0} min")}");
        RunResidualsText.Text = tel.ResidualDropOrders.Count > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Residuals down {tel.ResidualDropOrders.Values.Min():0.0} orders")
            : "Residuals pending";
        RunAeroTrendText.Text = (tel.Cl, tel.Cd) switch
        {
            ({ } cl, { } cd) => string.Create(CultureInfo.InvariantCulture, $"Cl {cl:0.0000} · Cd {cd:0.00000}"),
            ({ } cl, null) => string.Create(CultureInfo.InvariantCulture, $"Cl {cl:0.0000}"),
            _ => "Cl / Cd pending"
        };
        RunYPlusText.Text = tel.YPlusMax is { } yMax
            ? string.Create(CultureInfo.InvariantCulture, $"y+ max {yMax:0.00} ({WallTreatmentText.Of(frame.WallTreatment)})")
            : StudioCopy.YPlusPending;

        if (frame.Snapshot is { } snap)
        {
            latestFlowBundle = snap;
            EndCandidateReview();
            FlowViewport.Bundle = snap;
            bool staleSnap = controller?.Inspection is { } insp &&
                             !string.Equals(snap.Provenance.SurfaceHash, insp.Authored.Binding.SurfaceHash, StringComparison.Ordinal);
            FlowViewport.IsFlowStale = staleSnap;
            UpdateSliceCardReadout(FlowViewport.SliceEta);
            RebuildNarrative();
        }

        if (UxState != StudioUxState.Running && !IsSolveRunning)
            SetUxState(StudioUxState.Running);
    }

    /// <summary>Starts a live 1 Hz monitor over an active OpenFOAM case directory using <see cref="StudioInSituStreamer"/>.</summary>
    public async Task<StudioStreamResult> StartLiveStreamAsync(StudioStreamOptions options, CancellationToken externalCancellation = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (IsLiveGpuActive)
            StopLiveGpuFlow(restoreStaticPreview: false);
        StopLiveStream();
        liveStreamCts = CancellationTokenSource.CreateLinkedTokenSource(externalCancellation);
        if (!IsSolveRunning) SetUxState(StudioUxState.Running);
        var streamer = new StudioInSituStreamer(options);
        IProgress<StudioStreamFrame> progress = new Progress<StudioStreamFrame>(frame =>
        {
            if (Dispatcher.UIThread.CheckAccess()) ApplyStreamFrame(frame);
            else Dispatcher.UIThread.Post(() => ApplyStreamFrame(frame));
        });

        try
        {
            var result = await streamer.RunAsync(progress, liveStreamCts.Token).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (UxState == StudioUxState.Running && !IsSolveRunning)
                    SetUxState(StateAfterRun());
            });
            return result;
        }
        finally
        {
            liveStreamCts?.Dispose();
            liveStreamCts = null;
        }
    }

    public void StopLiveStream()
    {
        if (liveStreamCts is not null && !liveStreamCts.IsCancellationRequested)
        {
            liveStreamCts.Cancel();
            OnStatusReported?.Invoke(new StatusReport("Simulation monitor stopped."));
        }
        if (UxState == StudioUxState.Running)
            SetUxState(StateAfterRun());
    }

    /// <summary>What Studio shows when nothing runs: the flow it holds, which an edit may have put out of date, or the wing.</summary>
    private StudioUxState StateAfterRun() =>
        latestFlowBundle is not { } flow ? StudioUxState.Candidate
        : controller?.Inspection is { } open && open.Authored.Binding.SurfaceHash != flow.Provenance.SurfaceHash ? StudioUxState.Stale
        : StudioUxState.Complete;

    private bool TryRejectWhileStudioBusy(out string busyStatus)
    {
        if (activeBusyOp is not { } busy)
        {
            busyStatus = "";
            return false;
        }

        busyStatus = StudioCopy.FormatTerminalStatusBusy(
            busy.PhaseText,
            busy.ModelId,
            busy.Clock.Elapsed.TotalSeconds,
            busy.TimeoutSeconds);
        TerminalStatusText.Text = busyStatus;
        OnStatusReported?.Invoke(new StatusReport(busyStatus));
        return true;
    }

    private async Task<StudioCommandOutcome> ExecuteUiSecondaryCommandAsync(string command)
    {
        if (TryRejectWhileStudioBusy(out string busyMsg))
            return new StudioCommandOutcome(false, false, "busy", busyMsg, RefusalCode: "STUDIO-BUSY");
        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();
        return await ExecuteCommandAsync(command);
    }

    /// <summary>Executes one slash command, multi-line fail-fast slash batch, or cohesive plain-English brief.</summary>
    public async Task<StudioCommandOutcome> ExecuteCommandAsync(string? rawInput)
    {
        // FR-195: /wing council stop must execute even while StudioBusyCard is active.
        if (!string.IsNullOrWhiteSpace(rawInput) &&
            StudioSlashCommandParser.Parse(rawInput.Trim()) is { IsValid: true, Command: StudioSlashCommand.Wing { Subcommand: "council-stop" } })
        {
            HideSlashPalette();
            return ExecuteWingCouncilStop(rawInput.Trim(), Stopwatch.StartNew());
        }

        if (TryRejectWhileStudioBusy(out string busyMsg))
            return new StudioCommandOutcome(false, false, "busy", busyMsg, RefusalCode: "STUDIO-BUSY");

        string normalized = (rawInput ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        HideSlashPalette();
        var batchCommands = StudioSlashCommandParser.SplitBatchCommands(normalized);
        if (batchCommands.Count == 0)
            return new StudioCommandOutcome(false, false, "empty", "Enter a command or plain-English instruction.");

        EndCandidateReview();
        var sw = Stopwatch.StartNew();

        // Cohesive plain-English brief, comparative edit grilling reply, or Stage 1 / Stage 2 inline reply.
        if (batchCommands.Count == 1 && !batchCommands[0].StartsWith('/'))
        {
            string briefText = batchCommands[0];
            if (WithWaterAnswer(briefText) is { } answered)
                return ExecuteWingBrief(new StudioSlashCommand.Wing(briefText, "brief", Brief: new StudioWingBriefArgs(NaturalBriefText: answered)), briefText, sw);
            if (StudioExplainBuilder.ClassifyFocus(briefText) == StudioExplainFocus.LastDecision &&
                !StudioBriefExtractor.RequestsExplicitNewWingReset(briefText))
                return SessionReply(briefText, "explain", LastDecisionText(), sw);
            if (Regex.IsMatch(briefText, @"(?i)^(?:please\s+)?(?:analy[sz]e\b|grill me\b)"))
                return AnalyzeCandidate(new StudioSlashCommand.Analyze(briefText, briefText), sw);
            if (UxState == StudioUxState.CfdGrilling)
                return await HandleStage2AnswerAsync(briefText, sw);
            if (UxState == StudioUxState.Grilling)
                return await HandleStage1CustomAnswerAsync(briefText, sw);
            if (activeEditGrill is not null)
                return await HandleEditGrillAnswerAsync(briefText, sw);

            // Open-wing free-text refinement or design question (S11): route explanatory questions to /explain,
            // otherwise grill comparative ambiguity first (Ruling #2), then route AI-first!
            if (controller?.Inspection is not null && !StudioBriefExtractor.RequestsExplicitNewWingReset(briefText))
            {
                if (StudioExplainBuilder.LooksLikeDesignQuestion(briefText))
                {
                    string qTopic = StripNaturalExplainPrefix(briefText);
                    return await ExecuteExplainSlashCommandAsync(
                        new StudioSlashCommand.Explain(briefText, qTopic, ForceOffline: false),
                        briefText,
                        sw);
                }

                byte[] activeBytes = controller.ActiveSession.Snapshot().Source;
                var editAnalysis = StudioEditIntentExtractor.AnalyzePrompt(briefText, activeBytes);

                if (editAnalysis.Kind == StudioEditAnalysisKind.NeedsGrilling && editAnalysis.GrillSession is not null)
                {
                    activeEditGrill = editAnalysis.GrillSession;
                    EditGrillCard.IsVisible = true;
                    RefreshEditGrillCard();
                    UpdatePromptChrome();
                    int totalQ = activeEditGrill.TotalComparativeQuestions;
                    string grillIntro = string.Create(
                        CultureInfo.InvariantCulture,
                        $"Clarify {totalQ} comparative target(s) below (question 1 of {totalQ}) to run this refinement.");
                    var grillOutcome = new StudioCommandOutcome(true, false, "edit-grill", grillIntro);
                    AppendStreamEntry("edit-grill", briefText, grillIntro);
                    PersistTurnToEnvelope("edit-grill", briefText, grillIntro, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
                    OnStatusReported?.Invoke(new StatusReport(grillIntro));
                    OnCommandExecuted?.Invoke(grillOutcome);
                    return grillOutcome;
                }

                if (editAnalysis.Kind == StudioEditAnalysisKind.ReadyToExecute && editAnalysis.ReadyPlan is not null)
                {
                    if (editAnalysis.ReadyPlan.CommandBatchText == "/edit dihedral moustache")
                        return await ExecuteSingleSlashCommandAsync(editAnalysis.ReadyPlan.CommandBatchText);
                    if (IsGuidedByokReady())
                    {
                        return await PrepareOpenWingAiCadEditOrFailAsync(
                            briefText,
                            offlineEditCommand: editAnalysis.ReadyPlan.CommandBatchText,
                            offlineEditPlan: editAnalysis.ReadyPlan);
                    }

                    return FailNaturalLanguageTurn(
                        briefText,
                        OfflineGateCode(),
                        OfflineEditGateMessage(),
                        showCfg: true,
                        repairCommand: editAnalysis.ReadyPlan.CommandBatchText,
                        repairLabel: "Run offline edit",
                        offlineEditPlan: editAnalysis.ReadyPlan);
                }

                if (editAnalysis.Kind == StudioEditAnalysisKind.UnresolvedClause ||
                    StudioBriefExtractor.LooksLikeOpenWingEditAttempt(briefText) ||
                    IsGuidedByokReady())
                {
                    return await HandleUnresolvedNaturalLanguageTurnAsync(
                        briefText,
                        editAnalysis.ErrorCode ?? "STU-NL-UNRESOLVED",
                        editAnalysis.ErrorMessage ?? "Could not map prompt to a deterministic wing parameter. Use /edit commands or configure an assistant model.");
                }
            }

            // Greenfield / explicit new-wing free-text brief (RC-5):
            // When >= 2 evaluated council seats are ready, enter the full end-to-end Multi-Model Design Council +
            // local screening + auto-promote loop by default instead of forcing manual step-by-step commands!
            var unread = StudioBriefExtractor.ExtractFromPlainText(briefText, activeFoilReq);
            bool requestsCreation = unread.RequestsImmediateSeed || StudioBriefExtractor.RequestsExplicitNewWingReset(briefText);
            var check = CheckBrief(briefText, activeFoilReq, isBrief: requestsCreation);
            if (check.Refusal is { } refusal)
            {
                RememberRefusedBrief(briefText);
                return RefuseBrief(briefText, refusal);
            }
            var extracted = check.Words ?? unread;
            if ((extracted.MatchedAnyField || requestsCreation) && await HasReadyCouncilQuorumAsync())
            {
                return await ExecuteWingEndToEndLoopAsync(
                    new StudioSlashCommand.Wing(
                        rawInput!,
                        "run",
                        Brief: new StudioWingBriefArgs(NaturalBriefText: rawInput)),
                    rawInput!,
                    sw);
            }

            string offlineSeedCommand = StudioBriefExtractor.BuildSeedCommand(
                extracted.MatchedAnyField ? extracted.Document : (activeFoilReq ?? DefaultFoilReq2.Value),
                acknowledgeFlagged: true);

            if (extracted.MatchedAnyField)
            {
                SetBriefWords(rawInput);
                AdoptRidingBrief(extracted.Document);
            }
            else if (requestsCreation)
            {
                SetBriefWords(rawInput);
            }

            if (IsGuidedByokReady())
                return await StartAiInitialBriefDecompAsync(briefText, offlineSeedCommand);

            if (requestsCreation)
            {
                return FailNaturalLanguageTurn(
                    briefText,
                    OfflineGateCode(),
                    OfflineInitialBriefGateMessage(),
                    showCfg: true,
                    repairCommand: offlineSeedCommand,
                    repairLabel: "Run offline preset");
            }

            if (extracted.MatchedAnyField && activeFoilReq is not null)
            {
                string summaryJoin = extracted.SummaryParts.Count > 0
                    ? string.Join(", ", extracted.SummaryParts)
                    : activeFoilReq.Brief.Discipline;
                // A word of the person in the summary is no copy of ours. When the lint stops at one, the reading below still names every value.
                if (!StudioNarrativeBuilder.IsCopyClean(summaryJoin, out _)) summaryJoin = "as read below";
                string briefReceipt = SanitizeUserText(
                    $"Recorded local brief targets ({summaryJoin}). Configure assistant for synthesis, or use /grill or Run offline preset.");
                var briefOutcome = new StudioCommandOutcome(true, false, "prompt", briefReceipt);
                AppendStreamEntry(
                    "prompt",
                    briefText,
                    briefOutcome.ReceiptLine,
                    repairCommand: offlineSeedCommand,
                    repairLabel: "Run offline preset",
                    showConfigureAssistant: true);
                PersistTurnToEnvelope("prompt", rawInput!, briefOutcome.ReceiptLine, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
                RefreshAllSurfaces();
                OnStatusReported?.Invoke(new StatusReport(briefOutcome.ReceiptLine));
                OnCommandExecuted?.Invoke(briefOutcome);
                return briefOutcome;
            }

            return await HandleUnresolvedNaturalLanguageTurnAsync(
                briefText,
                "STU-NL-UNRESOLVED",
                controller?.Inspection is not null
                    ? "Could not resolve plain-English edit offline. Use /edit (tip-chord, tip, sweep, straighten, washout, tc, span, area, ar, taper) or configure an assistant model."
                    : "Could not extract riding brief parameters. State a discipline, rider mass, span, or speed target, or use /seed or /grill.");
        }

        // Single slash command or multi-line slash batch: execute sequentially, fail-fast on first refusal.
        StudioCommandOutcome lastOutcome = new(false, false, "empty", "Enter a command or plain-English instruction.");
        for (int i = 0; i < batchCommands.Count; i++)
        {
            lastOutcome = await ExecuteSingleSlashCommandAsync(batchCommands[i]);
            if (!lastOutcome.Succeeded)
                break;
        }

        return lastOutcome;
    }

    private async Task<StudioCommandOutcome> ExecuteSingleSlashCommandAsync(string text)
    {
        var sw = Stopwatch.StartNew();
        string lowerVerb = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
        if (lowerVerb == "/manual")
        {
            var outcome = new StudioCommandOutcome(true, false, "manual", "Switched to Manual Workbench.");
            AppendStreamEntry("slash-command", text, outcome.ReceiptLine);
            OnToggleManualWorkbench?.Invoke();
            OnCommandExecuted?.Invoke(outcome);
            return outcome;
        }

        if (lowerVerb == "/eval")
            return await RunInlineEvaluationAsync(text);

        if (lowerVerb == "/layout")
            return ExecuteLayoutCommand(text);

        if (lowerVerb == "/verdict")
        {
            EvaluateCurrentWingLocally();
            RebuildNarrative();
            SetRightSurface(StudioRightSurface.Verdict);
            bool forceOffline = text.Contains("--offline", StringComparison.OrdinalIgnoreCase);
            bool forceAssistant = text.Contains("--assistant", StringComparison.OrdinalIgnoreCase);
            if (!forceOffline && (forceAssistant || IsGuidedByokReady()))
                return await StartVerdictAssistantRewriteAsync(text);

            var outcome = new StudioCommandOutcome(true, false, "verdict", "Updated 3-part assessment verdict.", RequestedLens: "Verdict");
            AppendStreamEntry("slash-command", text, outcome.ReceiptLine);
            PersistTurnToEnvelope("slash-command", text, outcome.ReceiptLine, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            OnCommandExecuted?.Invoke(outcome);
            return outcome;
        }

        if (lowerVerb == "/seed" && text.Trim().Equals("/seed", StringComparison.OrdinalIgnoreCase))
        {
            text = StudioBriefExtractor.BuildSeedCommand(activeFoilReq ?? DefaultFoilReq2.Value, acknowledgeFlagged: true);
        }

        var parsed = StudioSlashCommandParser.Parse(text);
        if (!parsed.IsValid || parsed.Command is null)
        {
            string msg = SanitizeUserText(parsed.ErrorMessage ?? "Invalid slash command.");
            var failOutcome = new StudioCommandOutcome(false, false, "syntax", msg, RefusalCode: parsed.ErrorCode);
            AppendStreamEntry("refusal", text, msg);
            OnStatusReported?.Invoke(new StatusReport(msg, ReportKind.Warning));
            OnCommandExecuted?.Invoke(failOutcome);
            return failOutcome;
        }

        if (parsed.Command is StudioSlashCommand.Session sessionCommand)
            return ManageSession(sessionCommand, sw);
        if (parsed.Command is StudioSlashCommand.Audit audit)
            return ReadAudit(audit, sw);
        if (parsed.Command is StudioSlashCommand.Analyze analysis)
            return AnalyzeCandidate(analysis, sw);
        if (parsed.Command is StudioSlashCommand.Grill)
        {
            if (activeWingBrief == null) SetUxState(StudioUxState.Grilling);
            return AnalyzeCandidate(new StudioSlashCommand.Analyze(text), sw);
        }
        if (parsed.Command is StudioSlashCommand.Explain last && StudioExplainBuilder.ClassifyFocus(last.Topic) == StudioExplainFocus.LastDecision)
            return SessionReply(text, "explain", LastDecisionText(), sw);
        if (parsed.Command is StudioSlashCommand.Explain explainCmd)
            return await ExecuteExplainSlashCommandAsync(explainCmd, text, sw);

        if (parsed.Command is StudioSlashCommand.Wing wingCmd)
            return await ExecuteWingSlashCommandAsync(wingCmd, text, sw);

        if (parsed.Command is StudioSlashCommand.Solve { Action: "confirm" } confirming)
        {
            ApplyStatedWater(confirming);   // FR-172: /solve confirm --water fresh answers the setup, then confirms it
            var confirmed = await ConfirmSimReqSetupAsync(confirming.SquaredTipMillimetres is { } mm && controller?.Inspection?.Authored.Binding.SurfaceHash is { } wing ? new SquaredTipConsent(wing, mm / 1000) : null);
            if (!confirmed.Succeeded) RecordDecision("solve.confirm", "refused", text, confirmed.ReceiptLine, sw.Elapsed.TotalMilliseconds);
            return confirmed;
        }

        StudioCommandOutcome result = parsed.Command switch
        {
            StudioSlashCommand.Seed seed => ExecuteSeedCommand(seed),
            StudioSlashCommand.Edit edit => await ExecuteGeometryEditCommandAsync(edit),
            StudioSlashCommand.Tweak tweak => await ExecuteGeometryEditCommandAsync(tweak),
            StudioSlashCommand.Revert => ExecuteUndoCommand(),
            StudioSlashCommand.Slice slice => ExecuteSliceCommand(slice),
            StudioSlashCommand.Solve solve => ExecuteSolveCommand(solve),
            StudioSlashCommand.Flow flow => ExecuteFlowCommand(flow),
            StudioSlashCommand.Visualize vis => await ExecuteVisualizeCommandAsync(vis),
            StudioSlashCommand.Compare cmp => ExecuteCompareCommand(cmp),
            _ => new StudioCommandOutcome(false, false, "unknown", "Unsupported command.")
        };

        sw.Stop();
        string? hashTag = result.SurfaceHash is { Length: >= 8 } sh
            ? $"r{Math.Max(1, controller?.CurrentRevisionOrdinal ?? 1)} · {sh[..8]}"
            : null;
        AppendStreamEntry(
            result.Succeeded ? "slash-command" : "refusal",
            text,
            SanitizeUserText(result.ReceiptLine),
            hashTag,
            canUndo: result.Succeeded && result.MutatedGeometry && (controller?.CanUndo ?? false),
            repairCommand: result.RepairCommand,
            repairLabel: result.RepairLabel);

        if (result.Succeeded)
        {
            if (result.MutatedGeometry)
                lastStudioCommittedHash = result.SurfaceHash ?? controller?.Inspection?.Authored.Binding.SurfaceHash;
            PersistTurnToEnvelope("slash-command", text, result.ReceiptLine, sw.Elapsed.TotalMilliseconds, result.MutatedGeometry);
            if (result.MutatedGeometry)
                SyncFromController();
            else
                RefreshAllSurfaces();
        }

        if (parsed.Command is StudioSlashCommand.Edit or StudioSlashCommand.Tweak or StudioSlashCommand.Solve)
            RecordDecision(lowerVerb[1..], result.Succeeded ? "completed" : "refused", text, result.ReceiptLine, sw.Elapsed.TotalMilliseconds);
        else if (parsed.Command is StudioSlashCommand.Visualize visRecorded)
            RecordDecision(
                "visualize",
                result.Succeeded ? (string.Equals(visRecorded.Action, "stop", StringComparison.OrdinalIgnoreCase) ? "stopped" : "completed") : "refused",
                text,
                result.ReceiptLine,
                sw.Elapsed.TotalMilliseconds);
        OnStatusReported?.Invoke(new StatusReport(
            SanitizeUserText(result.ReceiptLine),
            result.Succeeded ? ReportKind.Info : ReportKind.Warning));
        OnCommandExecuted?.Invoke(result);
        return result;
    }

    public bool ExecuteUndo()
    {
        if (TryRejectWhileStudioBusy(out _))
            return false;
        if (controller is null || !controller.CanUndo)
        {
            OnStatusReported?.Invoke(new StatusReport("Nothing to undo on the active foil."));
            return false;
        }
        executingStudioMutation = true;
        try
        {
            controller.Undo();
            lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash;
        }
        finally
        {
            executingStudioMutation = false;
        }
        SyncFromController();
        OnStatusReported?.Invoke(new StatusReport("Reverted the previous geometry change."));
        return true;
    }

    /// <summary>Collects all currently visible user-facing text in Studio for automated hygiene assertions.</summary>
    public IReadOnlyList<string> CollectRenderedCopy()
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var texts = new List<string>();
        void Inspect(object node)
        {
            if (!seen.Add(node)) return;
            if (node is TextBlock tb && !string.IsNullOrWhiteSpace(tb.Text))
                texts.Add(tb.Text);
            else if (node is TextBox tbox)
            {
                // Skip raw canonical JSON wire preview boxes only; live console copy remains checked for LAB-01 / FR-020 hygiene.
                if (ReferenceEquals(tbox, ByokPayloadPreviewBox) ||
                    string.Equals(tbox.Name, "CouncilPacketPreviewBox", StringComparison.Ordinal))
                    return;
                if (!string.IsNullOrWhiteSpace(tbox.Watermark))
                    texts.Add(tbox.Watermark);
                if (!string.IsNullOrWhiteSpace(tbox.Text))
                    texts.Add(tbox.Text);
            }
            else if (node is Button btn && btn.Content is string bs && !string.IsNullOrWhiteSpace(bs))
                texts.Add(bs);
            else if (node is ToggleButton tbtn && tbtn.Content is string ts && !string.IsNullOrWhiteSpace(ts))
                texts.Add(ts);
        }

        foreach (var node in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(this))
            Inspect(node);
        foreach (var node in this.GetVisualDescendants())
            Inspect(node);
        if (latestNarrative is not null)
            texts.Add(latestNarrative.FullPlainText);
        return texts;
    }

    // ---------------------------------------------------------------- command execution helpers

    private StudioCommandOutcome ExecuteSeedCommand(StudioSlashCommand.Seed seed)
    {
        if (controller is null)
            return new StudioCommandOutcome(false, false, "seed", "No active workbench session.");

        var setup = controller.Setup;
        setup.SelectPurpose(seed.PresetOrPurpose);
        if (seed.MaxSpanMeters is { } maxSpan)
        {
            setup.MaxSpanMeters = maxSpan;
            setup.WeightSpan = 8.0;
        }
        if (seed.TargetAreaSquareMeters is { } area) setup.TargetAreaCm2 = area * 1e4;
        if (seed.TargetAspectRatio is { } ar) setup.TargetAspectRatio = ar;
        if (seed.Taper is { } taper) setup.Taper = taper;
        if (seed.RootThicknessRatio is { } tc) setup.RootThicknessPercent = tc * 100.0;
        if (seed.RiderMassKg is { } kg) setup.RiderMassKg = kg;
        setup.SetFlaggedAcknowledged(seed.AcknowledgeFlagged || setup.RequiredFlagged.Count > 0);
        setup.RecomputePreview(notify: false);

        SetupSeedOutcome? seedOutcome;
        executingStudioMutation = true;
        try
        {
            seedOutcome = setup.SeedDesign();
            if (seedOutcome is not null)
                lastStudioCommittedHash = seedOutcome.SurfaceHash;
        }
        finally
        {
            executingStudioMutation = false;
        }
        if (seedOutcome is null)
        {
            return new StudioCommandOutcome(
                false, false, "seed",
                SanitizeUserText(setup.ValidationError ?? "Could not seed wing from the requested preset."),
                RefusalCode: "STU-SEED-REFUSED");
        }

        var est = controller.Estimates;
        string receipt = est is not null
            ? string.Create(CultureInfo.InvariantCulture,
                $"Seeded {seedOutcome.Brief.DisciplinePresetId} revision r{seedOutcome.RevisionOrdinal} ({est.SpanMeters * 1000.0:0} mm span, {est.AreaSquareMeters * 1e4:0} cm2, AR {est.AspectRatio:0.00}).")
            : $"Seeded {seedOutcome.Brief.DisciplinePresetId} revision r{seedOutcome.RevisionOrdinal}.";

        if (activeFoilReq is not null)
        {
            StudioSessionRecord? existingStudio = null;
            try { existingStudio = controller.ActiveSession.ReadStudioSession(); }
            catch (ContractError) { existingStudio = null; }
            if (existingStudio is null || existingStudio.FoilReqs.Count == 0)
                PersistFoilReqVersion(activeFoilReq);
        }

        EvaluateCurrentWingLocally();
        SetUxState(StudioUxState.Candidate);
        return new StudioCommandOutcome(
            true, true, "seed", receipt,
            AcceptedId: seedOutcome.AcceptedId,
            SurfaceHash: seedOutcome.SurfaceHash,
            RequestedLens: "Foil");
    }

    private async Task<StudioCommandOutcome> ExecuteGeometryEditCommandAsync(StudioSlashCommand command)
    {
        if (controller is null || controller.Inspection is null)
            return new StudioCommandOutcome(false, false, "edit", "Open or seed a foil before editing.", RefusalCode: "DOC-EMPTY");

        // Studio edits geometry directly even if Manual Workbench left Analysis toggle on.
        if (controller.IsAnalysis)
            controller.ToggleAnalysis();

        string baseAcceptedId = controller.Inspection.Authored.Binding.AcceptedId
            ?? controller.ActiveSession.CurrentAcceptedId
            ?? throw new InvalidOperationException("Accepted revision ID is unavailable.");
        byte[] baseBytes = controller.ActiveSession.Snapshot().Source;
        string opId = Guid.NewGuid().ToString("D");

        // Run StudioEditExecutor on a transient staging session for exact parser/refusal/repair fidelity,
        // then commit candidate bytes through WorkbenchController.AssistantComponent so Inspection,
        // Estimates, CanUndo, Changed, and Manual Workbench views update atomically in one Undo step.
        StudioCommandOutcome stagedOutcome;
        byte[]? candidateBytes = null;
        string? candidateHash = null;
        using (var staging = new AuthoringSession())
        {
            staging.Open(baseBytes, Guid.NewGuid().ToString("D"), false);
            stagedOutcome = StudioEditExecutor.ExecuteCommand(staging, command, opId);
            if (stagedOutcome.Succeeded && stagedOutcome.MutatedGeometry)
            {
                var snap = staging.Snapshot();
                candidateBytes = snap.Source;
                candidateHash = snap.SurfaceHash;
            }
        }

        if (!stagedOutcome.Succeeded || !stagedOutcome.MutatedGeometry || candidateBytes is null)
            return stagedOutcome;

        var preview = new CadEditPreview(
            ProposalId: opId,
            BaseAcceptedId: baseAcceptedId,
            Succeeded: true,
            BaseDriftDetected: false,
            AcceptAllowed: true,
            ErrorCode: null,
            ErrorMessage: null,
            MaxFeasibleLimitMm: null,
            RepairDraft: null,
            CandidateSourceBytes: candidateBytes,
            CandidateSurfaceHash: candidateHash,
            CandidateFoilDslVersion: null,
            BeforeEstimates: controller.Estimates,
            AfterEstimates: null,
            ActiveHoldPolicy: null,
            HoldPolicyOptions: [],
            DiffRows: [],
            Disclosures: [],
            Operations: []);

        CommitOutcome commit;
        executingStudioMutation = true;
        try
        {
            commit = await controller.AssistantComponent.ApplyCadPreviewAsync(preview);
            if (commit is not CommitOutcome.Refused)
                lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? candidateHash;
        }
        finally
        {
            executingStudioMutation = false;
        }
        if (commit is CommitOutcome.Refused refused)
        {
            return new StudioCommandOutcome(
                false, false, stagedOutcome.CommandKind,
                SanitizeUserText(refused.Copy),
                RefusalCode: refused.Code,
                RepairCommand: stagedOutcome.RepairCommand,
                RepairLabel: stagedOutcome.RepairLabel);
        }

        string committedId = commit is CommitOutcome.Committed c
            ? c.AcceptedId
            : (controller.Inspection.Authored.Binding.AcceptedId ?? baseAcceptedId);
        string nextHash = controller.Inspection.Authored.Binding.SurfaceHash ?? candidateHash ?? "";
        if (latestFlowBundle is not null)
            SetUxState(StudioUxState.Stale);
        else
            SetUxState(StudioUxState.Candidate);

        return stagedOutcome with { AcceptedId = committedId, SurfaceHash = nextHash };
    }

    private StudioCommandOutcome ExecuteUndoCommand()
    {
        if (controller is null || !controller.CanUndo)
            return new StudioCommandOutcome(false, false, "undo", "Nothing to undo on the active foil.", RefusalCode: "DOC-UNDO-EMPTY");

        executingStudioMutation = true;
        try
        {
            controller.Undo();
            lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash;
        }
        finally
        {
            executingStudioMutation = false;
        }
        string? acceptedId = controller.Inspection?.Authored.Binding.AcceptedId;
        string? hash = controller.Inspection?.Authored.Binding.SurfaceHash;
        return new StudioCommandOutcome(true, true, "undo", "Reverted the previous geometry change.", AcceptedId: acceptedId, SurfaceHash: hash);
    }

    private StudioCommandOutcome ExecuteSliceCommand(StudioSlashCommand.Slice slice)
    {
        SetSliceEta(slice.Eta);
        SetRightSurface(StudioRightSurface.Flow3D);
        return new StudioCommandOutcome(
            true, false, "slice",
            string.Create(CultureInfo.InvariantCulture, $"Section slice moved to span {slice.Eta:0.00}."),
            RequestedSliceEta: slice.Eta,
            RequestedLens: "Flow");
    }

    private StudioCommandOutcome ExecuteSolveCommand(StudioSlashCommand.Solve solve)
    {
        if (ExecuteSweepCommand(solve) is { } swept) return swept;
        // A sweep asks its first speed's setup; the confirm runs every speed (StudioWorkspaceView.Sweep.cs).
        if (solve.Action == "sweep") solve = solve with { Points = [solve.Points![0]], PointCount = 1 };
        if (solve.Action == "stop")
        {
            if (StopSolve()) return new StudioCommandOutcome(true, false, "solve", StudioCopy.SolveStopping);
            bool monitored = IsLiveRunActive;
            StopLiveStream();
            return new StudioCommandOutcome(true, false, "solve", monitored ? "Stopped active simulation monitor." : StudioCopy.SolveNothingToStop);
        }

        if (solve.Action == "status")
        {
            if (IsSolveRunning || IsLiveRunActive)
                return new StudioCommandOutcome(true, false, "solve", $"Simulation is running ({RunIterationText.Text}).");
            if (activeSimReqStep is { Ready: true, Document: { } readyDoc })
            {
                string statusMsg = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Simulation setup is ready to confirm ({readyDoc.Scenarios.Count} point(s), {readyDoc.Execution.PressureArm}).");
                return new StudioCommandOutcome(true, false, "solve", statusMsg, RequestedLens: "Sim");
            }
            if (activeSimReqStep is not null)
            {
                return new StudioCommandOutcome(
                    true,
                    false,
                    "solve",
                    $"Simulation setup awaiting {activeSimReqStep.MissingSlot ?? "details"}: {activeSimReqStep.NextQuestion}",
                    RequestedLens: "Sim");
            }
            string headline = ShownProof()?.Headline ?? "No simulation configured yet.";
            return new StudioCommandOutcome(true, false, "solve", $"Simulation status: {headline}.", RequestedLens: "Sim");
        }

        if (IsSolveRunning)
            return new StudioCommandOutcome(false, false, "solve", StudioCopy.SolveAlreadyRunning, RefusalCode: "STU-SOLVE-BUSY");
        if (controller?.Inspection is null)
            return new StudioCommandOutcome(false, false, "solve", "Open or seed a foil before configuring a simulation.", RefusalCode: "DOC-EMPTY");

        activeEditGrill = null;
        EditGrillCard.IsVisible = false;
        if (IsLiveGpuActive)
        {
            double handoffSpeedKn = liveGpuSpeedKnots;
            double handoffAlphaDeg = liveGpuAlphaDeg;
            StopLiveGpuFlow(restoreStaticPreview: true);
            stage2QuickAnswerOverride = BuildLiveGpuStage2QuickAnswer(handoffSpeedKn, handoffAlphaDeg);
        }
        else
        {
            stage2QuickAnswerOverride = null;
        }
        string rev = $"r{Math.Max(1, controller.CurrentRevisionOrdinal)}";
        string hash = controller.Inspection.Authored.Binding.SurfaceHash ?? new string('0', 64);
        // The staged /solve --experiment keeps the answers given so far: only the flag is new.
        activeSimReqStep = solve is { Experiment: true, PointCount: null, PressureArm: null } && activeSimReqStep is { } asked && asked.Draft.SurfaceHash == hash
            ? StudioOrchestrator.WithExperiment(asked.Draft)
            : StudioOrchestrator.StartSimReqGrill(rev, hash, solve.PointCount, solve.PressureArm, solve.Experiment, solve.Points);
        ApplyStatedWater(solve);
        SetUxState(StudioUxState.CfdGrilling);
        RefreshStage2GrillCard();
        StageSimReqCommand(activeSimReqStep);
        string receipt = (Stage2SolverNotice.Reason is { } notReady ? notReady + " " : "") + SimReqReceipt(activeSimReqStep);
        if (StudioSolvePlan.WaterEcho(solve.Fresh, solve.WaterTempC, solve.DepthMeters) is { } echo) receipt += " " + echo;
        return new StudioCommandOutcome(true, false, "solve", receipt, RequestedLens: "Sim");
    }

    /// <summary>FR-172: the <c>--water</c>, <c>--water-temp</c> and <c>--depth</c> flags answer the setup in the words the console gives it
    /// (<see cref="StudioSolvePlan.WaterAnswer"/>), so both clients confirm the same water and depth. The plan's speed and trim refusals
    /// still read the answered water.</summary>
    private void ApplyStatedWater(StudioSlashCommand.Solve solve)
    {
        if (activeSimReqStep is { } step && StudioSolvePlan.WaterAnswer(solve.Fresh, solve.WaterTempC, solve.DepthMeters) is { } answer)
            activeSimReqStep = StudioOrchestrator.AnswerSimReq(step.Draft, answer);
    }

    private StudioCommandOutcome ExecuteFlowCommand(StudioSlashCommand.Flow flow)
    {
        if (flow.Field == "wake")
        {
            FlowViewport.ShowStreamlines = true;
            FlowViewport.ShowTipVortex = true;
            syncingControls = true;
            try
            {
                LayerStreamlinesToggle.IsChecked = true;
                LayerTipVortexToggle.IsChecked = true;
            }
            finally
            {
                syncingControls = false;
            }
        }
        else
        {
            var mode = flow.Field switch
            {
                "shear" => StudioFlowFieldMode.WallShear,
                "vcrit" => StudioFlowFieldMode.CavitationVCrit,
                "yplus" => StudioFlowFieldMode.YPlusWall,
                _ => StudioFlowFieldMode.SurfaceCp
            };
            ApplyFieldModeSelection(mode, showSurface: true);
        }

        if (flow.SliceEta is { } eta)
            SetSliceEta(eta);
        SetRightSurface(flow.TableView ? StudioRightSurface.Table : StudioRightSurface.Flow3D);
        return new StudioCommandOutcome(
            true, false, "flow",
            $"Flow view switched to {flow.Field}.",
            RequestedSliceEta: flow.SliceEta,
            RequestedLens: flow.TableView ? "Table" : "Flow",
            RequestedFlowField: flow.Field);
    }

    private void ApplyFieldModeSelection(StudioFlowFieldMode mode, bool showSurface)
    {
        FlowViewport.ShowSurfaceField = showSurface;
        if (showSurface)
            FlowViewport.FieldMode = mode;

        syncingControls = true;
        try
        {
            LayerSurfaceCpToggle.IsChecked = showSurface && mode == StudioFlowFieldMode.SurfaceCp;
            LayerWallShearToggle.IsChecked = showSurface && mode == StudioFlowFieldMode.WallShear;
            LayerYPlusWallToggle.IsChecked = showSurface && mode == StudioFlowFieldMode.YPlusWall;
        }
        finally
        {
            syncingControls = false;
        }
    }

    private StudioCommandOutcome ExecuteCompareCommand(StudioSlashCommand.Compare cmp)
    {
        if (cmp.BaseRevision is not null && cmp.ComparedRevision is not null)
        {
            if (controller?.Inspection is null)
                return new StudioCommandOutcome(false, false, "compare", "Open or seed a foil before comparing revisions.", RefusalCode: "DOC-EMPTY");

            var revA = controller.ActiveSession.AcceptedByLabel(cmp.BaseRevision);
            if (revA is null)
                return new StudioCommandOutcome(false, false, "compare", $"Revision '{cmp.BaseRevision}' was not found in this session.", RefusalCode: "DOC-REFERENCE");
            var revB = controller.ActiveSession.AcceptedByLabel(cmp.ComparedRevision);
            if (revB is null)
                return new StudioCommandOutcome(false, false, "compare", $"Revision '{cmp.ComparedRevision}' was not found in this session.", RefusalCode: "DOC-REFERENCE");

            activeRevisionComparison = ($"r{revA.Value.Ordinal}", revA.Value.Source, revA.Value.SurfaceHash,
                $"r{revB.Value.Ordinal}", revB.Value.Source, revB.Value.SurfaceHash);
        }
        else
        {
            activeRevisionComparison = null;
        }

        EvaluateCurrentWingLocally();
        RebuildNarrative();
        SetRightSurface(StudioRightSurface.Table);
        return new StudioCommandOutcome(
            true, false, "compare",
            activeRevisionComparison is { } pair
                ? $"Comparing {pair.LabelA} against {pair.LabelB}."
                : "Opened local vs 3D CFD comparison table.",
            RequestedLens: "Table");
    }

    private async Task<StudioCommandOutcome> ExecuteEditPlanAsync(StudioEditExecutionPlan plan)
    {
        if (controller is null || controller.Inspection is null)
            return new StudioCommandOutcome(false, false, "edit", "Open or seed a foil before editing.", RefusalCode: "DOC-EMPTY");

        if (controller.IsAnalysis)
            controller.ToggleAnalysis();

        string baseAcceptedId = controller.Inspection.Authored.Binding.AcceptedId
            ?? controller.ActiveSession.CurrentAcceptedId
            ?? throw new InvalidOperationException("Accepted revision ID is unavailable.");
        byte[] baseBytes = controller.ActiveSession.Snapshot().Source;
        string opId = Guid.NewGuid().ToString("D");

        StudioCommandOutcome stagedOutcome;
        byte[]? candidateBytes = null;
        string? candidateHash = null;
        using (var staging = new AuthoringSession())
        {
            staging.Open(baseBytes, Guid.NewGuid().ToString("D"), false);
            stagedOutcome = StudioEditIntentExtractor.ExecutePlan(staging, plan, opId);
            if (stagedOutcome.Succeeded && stagedOutcome.MutatedGeometry)
            {
                var snap = staging.Snapshot();
                candidateBytes = snap.Source;
                candidateHash = snap.SurfaceHash;
            }
        }

        if (!stagedOutcome.Succeeded || !stagedOutcome.MutatedGeometry || candidateBytes is null)
            return stagedOutcome;

        var preview = new CadEditPreview(
            ProposalId: opId,
            BaseAcceptedId: baseAcceptedId,
            Succeeded: true,
            BaseDriftDetected: false,
            AcceptAllowed: true,
            ErrorCode: null,
            ErrorMessage: null,
            MaxFeasibleLimitMm: null,
            RepairDraft: null,
            CandidateSourceBytes: candidateBytes,
            CandidateSurfaceHash: candidateHash,
            CandidateFoilDslVersion: null,
            BeforeEstimates: controller.Estimates,
            AfterEstimates: null,
            ActiveHoldPolicy: null,
            HoldPolicyOptions: [],
            DiffRows: [],
            Disclosures: [],
            Operations: []);

        CommitOutcome commit;
        executingStudioMutation = true;
        try
        {
            commit = await controller.AssistantComponent.ApplyCadPreviewAsync(preview);
            if (commit is not CommitOutcome.Refused)
                lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? candidateHash;
        }
        finally
        {
            executingStudioMutation = false;
        }

        if (commit is CommitOutcome.Refused refused)
        {
            return new StudioCommandOutcome(
                false,
                false,
                "edit",
                SanitizeUserText(refused.Copy),
                RefusalCode: refused.Code,
                RepairCommand: stagedOutcome.RepairCommand,
                RepairLabel: stagedOutcome.RepairLabel);
        }

        string committedId = commit is CommitOutcome.Committed c
            ? c.AcceptedId
            : (controller.Inspection.Authored.Binding.AcceptedId ?? baseAcceptedId);
        string nextHash = controller.Inspection.Authored.Binding.SurfaceHash ?? candidateHash ?? "";
        SetUxState(latestFlowBundle is not null ? StudioUxState.Stale : StudioUxState.Candidate);
        return stagedOutcome with { AcceptedId = committedId, SurfaceHash = nextHash };
    }

    private async Task<StudioCommandOutcome> HandleEditGrillAnswerAsync(string answerText, Stopwatch sw)
    {
        if (activeEditGrill is null)
            return new StudioCommandOutcome(false, false, "edit-grill", "No comparative refinement question is active.");

        string trimmed = answerText.Trim();
        if (trimmed.Equals("cancel", StringComparison.OrdinalIgnoreCase))
        {
            activeEditGrill = null;
            EditGrillCard.IsVisible = false;
            UpdatePromptChrome();
            const string cancelReceipt = "Cancelled comparative refinement.";
            AppendStreamEntry("edit-grill", answerText, cancelReceipt);
            PersistTurnToEnvelope("edit-grill", answerText, cancelReceipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            OnStatusReported?.Invoke(new StatusReport(cancelReceipt));
            var cancelOut = new StudioCommandOutcome(true, false, "edit-grill", cancelReceipt);
            OnCommandExecuted?.Invoke(cancelOut);
            return cancelOut;
        }

        if (WaterRefusal(answerText) is { } refusal)
            return RefuseBrief(answerText, refusal);

        // A text with a water temperature that is not understood is a brief, and no size for the open question.
        var step = StudioEditIntentExtractor.ResolveGrillStep(activeEditGrill, WaterQuestion(answerText) is null ? answerText : "");
        if (!step.Succeeded)
        {
            string withEdit = WithOtherGoal(activeUserRawBriefPrompt, answerText);
            var check = CheckBrief(answerText, activeFoilReq ?? DefaultFoilReq2.Value, combined: withEdit);
            if (check.Refusal is { } limits)
                return RefuseBrief(answerText, limits);
            if (check.Words is { } briefOverride)
            {
                SetBriefWords(withEdit);
                AdoptRidingBrief(briefOverride.Document);
                string briefReceipt = $"Updated design brief criteria ({string.Join(", ", briefOverride.SummaryParts)}).";
                AppendStreamEntry("brief", answerText, briefReceipt);
                PersistTurnToEnvelope("brief", answerText, briefReceipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
                OnStatusReported?.Invoke(new StatusReport(briefReceipt));
                var briefOut = new StudioCommandOutcome(true, false, "edit-grill", briefReceipt);
                OnCommandExecuted?.Invoke(briefOut);
                return briefOut;
            }

            string err = SanitizeUserText(step.ReceiptLine);
            AppendStreamEntry("refusal", answerText, err);
            OnStatusReported?.Invoke(new StatusReport(err, ReportKind.Warning));
            var fail = new StudioCommandOutcome(false, false, "edit-grill", err, RefusalCode: step.ErrorCode);
            OnCommandExecuted?.Invoke(fail);
            return fail;
        }

        activeEditGrill = step.Session.IsComplete ? null : step.Session;
        EditGrillCard.IsVisible = activeEditGrill is not null;
        if (activeEditGrill is not null)
        {
            RefreshEditGrillCard();
            UpdatePromptChrome();
            string nextReceipt = SanitizeUserText(step.ReceiptLine);
            AppendStreamEntry("edit-grill", answerText, nextReceipt);
            PersistTurnToEnvelope("edit-grill", answerText, nextReceipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            OnStatusReported?.Invoke(new StatusReport(nextReceipt));
            var nextOut = new StudioCommandOutcome(true, false, "edit-grill", nextReceipt);
            OnCommandExecuted?.Invoke(nextOut);
            return nextOut;
        }

        UpdatePromptChrome();
        if (step.ReadyPlan is not null)
        {
            if (IsGuidedByokReady())
            {
                string clarifiedPrompt = $"{step.Session.OriginalPrompt} (clarified targets: {string.Join("; ", step.ReadyPlan.OrderedClauses.Select(c => c.ClauseSummary))})";
                return await PrepareOpenWingAiCadEditOrFailAsync(
                    clarifiedPrompt,
                    offlineEditCommand: step.ReadyPlan.CommandBatchText,
                    streamPromptDisplay: answerText,
                    offlineEditPlan: step.ReadyPlan);
            }

            return FailNaturalLanguageTurn(
                answerText,
                OfflineGateCode(),
                OfflineEditGateMessage(),
                showCfg: true,
                repairCommand: step.ReadyPlan.CommandBatchText,
                repairLabel: "Run offline edit",
                offlineEditPlan: step.ReadyPlan);
        }

        var doneOut = new StudioCommandOutcome(true, false, "edit-grill", SanitizeUserText(step.ReceiptLine));
        OnCommandExecuted?.Invoke(doneOut);
        return doneOut;
    }

    private bool IsGuidedByokReady() =>
        controller is not null && controller.Assistant.IsReadyForGuided;

    private string OfflineGateCode() =>
        !(controller?.Assistant.HasApiKey ?? false) ? "ASSISTANT-NO-KEY" : "ASSISTANT-EVAL-REQUIRED";

    private string OfflineInitialBriefGateMessage() =>
        !(controller?.Assistant.HasApiKey ?? false)
            ? "Assistant key is not configured — initial wing synthesis is assistant-first. Configure an assistant key, or click Run offline preset."
            : "Assistant model needs a passing eval v3.0 evaluation before initial wing synthesis. Open Settings to run evaluation, or click Run offline preset.";

    private string OfflineEditGateMessage() =>
        !(controller?.Assistant.HasApiKey ?? false)
            ? "Assistant key is not configured — free-text refinements are assistant-first. Configure an assistant key, or click Run offline edit."
            : "Assistant model needs a passing eval v3.0 evaluation before assistant-driven refinements. Open Settings to run evaluation, or click Run offline edit.";

    private CfdWorkbench.Analysis.Notebook.NotebookOrchestrator CreateStudioNotebookOrchestrator() =>
        new(
            controller!.Assistant.Service,
            new CfdWorkbench.Analysis.Notebook.NotebookCandidateRunner(geometryCertificationOnly: true));

    private async Task<StudioCommandOutcome> StartAiInitialBriefDecompAsync(string briefText, string? offlineSeedCommand)
    {
        if (controller is null)
            return FailNaturalLanguageTurn(briefText, "STU-NO-SESSION", "No active workbench session.", showCfg: false);

        var notebookOrchestrator = CreateStudioNotebookOrchestrator();
        var existingNb = controller.ActiveSession.ReadNotebookSession();
        AssistantPreviewResult prep;
        StartStudioBusy(
            StudioCopy.BusyHeaderPreparingPreview,
            "Preparing and redacting design-brief request preview\u2026",
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: null);
        try
        {
            prep = await notebookOrchestrator.PrepareDecompPreviewAsync(
                briefText,
                existingSession: existingNb,
                redaction: BuildStudioRedactionContext());
        }
        finally
        {
            StopStudioBusy();
        }

        if (!prep.Allowed || prep.Prepared is not { } call)
        {
            return FailNaturalLanguageTurn(
                briefText,
                prep.BlockCode ?? OfflineGateCode(),
                prep.Message ?? OfflineInitialBriefGateMessage(),
                showCfg: true,
                repairCommand: offlineSeedCommand,
                repairLabel: "Run offline preset");
        }

        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();

        ShowByokConsentCard(
            new PendingStudioByokConsent.InitialDecomp(briefText, call, offlineSeedCommand),
            "Step 1 of 2: Review redacted design-brief decomposition request before sending once.");
        const string consentReceipt = "Prepared redacted design-brief request. Review byte count and hash below, then confirm Send.";
        AppendStreamEntry("assistant-consent", briefText, consentReceipt);
        OnStatusReported?.Invoke(new StatusReport(consentReceipt));
        var outcome = new StudioCommandOutcome(true, false, "assistant-consent", consentReceipt);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private async Task<StudioCommandOutcome> StartAiCandidateSynthesisFromActiveBriefAsync(string triggerLabel)
    {
        if (TryRejectWhileStudioBusy(out string busyMsg))
            return new StudioCommandOutcome(false, false, "busy", busyMsg, RefusalCode: "STUDIO-BUSY");
        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();
        if (controller is null)
            return FailNaturalLanguageTurn(triggerLabel, "STU-NO-SESSION", "No active workbench session.", showCfg: false);

        activeFoilReq ??= DefaultFoilReq2.Value;
        var req1 = activeFoilReq.ToFoilReq1Document();
        string offlineSeedCommand = StudioBriefExtractor.BuildSeedCommand(activeFoilReq, acknowledgeFlagged: true);
        string effectiveBriefPrompt = !string.IsNullOrWhiteSpace(pendingAiInitialBriefPrompt)
            ? pendingAiInitialBriefPrompt
            : (!string.IsNullOrWhiteSpace(activeUserRawBriefPrompt) ? activeUserRawBriefPrompt : triggerLabel);

        // Ensure Envelope.Notebook / in-memory session carries the active requirement version so HandoffNotebookCandidate resolves it!
        string reqVerId = EnsureNotebookRequirementVersionRecorded(req1);
        return await PrepareInitialCandidateConsentAsync(effectiveBriefPrompt, req1, reqVerId, offlineSeedCommand);
    }

    private string EnsureNotebookRequirementVersionRecorded(CfdWorkbench.Core.Notebook.FoilReqDocument req1)
    {
        if (controller is null)
            throw new InvalidOperationException("No active controller.");

        var existing = controller.ActiveSession.ReadNotebookSession();
        if (!string.IsNullOrWhiteSpace(activeNotebookReqVersionId) &&
            existing?.Requirements.Any(r => string.Equals(r.ReqVersionId, activeNotebookReqVersionId, StringComparison.Ordinal)) == true)
        {
            // Keep latest resolved FoilReq synced if Stage-1 grilling modified it!
            var latestReqVer = CfdWorkbench.Core.Notebook.NotebookRecords.CreateRequirementVersion(
                req1,
                $"v1.{existing.Requirements.Count}",
                activeNotebookReqVersionId,
                createdUtc: DateTimeOffset.UtcNow);
            if (!string.Equals(latestReqVer.ContentHash, existing.Requirements[^1].ContentHash, StringComparison.Ordinal))
            {
                var updated = CfdWorkbench.Core.Notebook.NotebookRecords.FinalizeSession(existing with
                {
                    Requirements = [.. existing.Requirements, latestReqVer]
                });
                controller.ActiveSession.RecordNotebookSession(updated);
                activeNotebookReqVersionId = latestReqVer.ReqVersionId;
            }
            return activeNotebookReqVersionId!;
        }

        int nextOrd = (existing?.Requirements.Count ?? 0) + 1;
        string? parentId = existing?.Requirements.Count > 0 ? existing.Requirements[^1].ReqVersionId : null;
        var createdVer = CfdWorkbench.Core.Notebook.NotebookRecords.CreateRequirementVersion(
            req1,
            $"v1.{nextOrd - 1}",
            parentId,
            createdUtc: DateTimeOffset.UtcNow);
        var nextSession = CfdWorkbench.Core.Notebook.NotebookRecords.FinalizeSession(existing is null
            ? new CfdWorkbench.Core.Notebook.NotebookSessionRecord(
                Guid.NewGuid().ToString("D"),
                CfdWorkbench.Core.Notebook.NotebookRecords.DeterministicSessionTitle(req1),
                DateTimeOffset.UtcNow,
                [createdVer],
                [],
                [],
                [],
                "")
            : existing with { Requirements = [.. existing.Requirements, createdVer] });
        controller.ActiveSession.RecordNotebookSession(nextSession);
        activeNotebookReqVersionId = createdVer.ReqVersionId;
        return createdVer.ReqVersionId;
    }

    private async Task<StudioCommandOutcome> PrepareInitialCandidateConsentAsync(
        string briefLabel,
        CfdWorkbench.Core.Notebook.FoilReqDocument req1,
        string reqVersionId,
        string? offlineSeedCommand)
    {
        if (controller is null)
            return FailNaturalLanguageTurn(briefLabel, "STU-NO-SESSION", "No active workbench session.", showCfg: false);

        var notebookOrchestrator = CreateStudioNotebookOrchestrator();
        var mySections = controller.AdmittedMySectionIds();
        AssistantPreviewResult prep;
        StartStudioBusy(
            StudioCopy.BusyHeaderPreparingPreview,
            "Preparing and redacting wing synthesis request preview\u2026",
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: null);
        try
        {
            prep = await notebookOrchestrator.PrepareCandidateDeltaPreviewAsync(
                req1,
                refinementPrompt: briefLabel,
                existingSession: controller.ActiveSession.ReadNotebookSession(),
                redaction: BuildStudioRedactionContext(),
                admittedMySectionIds: mySections.Count > 0 ? mySections : null);
        }
        finally
        {
            StopStudioBusy();
        }

        if (!prep.Allowed || prep.Prepared is not { } call)
        {
            return FailNaturalLanguageTurn(
                briefLabel,
                prep.BlockCode ?? OfflineGateCode(),
                prep.Message ?? OfflineInitialBriefGateMessage(),
                showCfg: true,
                repairCommand: offlineSeedCommand,
                repairLabel: "Run offline preset");
        }

        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();

        ShowByokConsentCard(
            new PendingStudioByokConsent.InitialCandidate(briefLabel, req1, reqVersionId, 0, call, offlineSeedCommand),
            "Step 2 of 2: Review redacted candidate wing synthesis request before sending once.");
        const string consentReceipt = "Prepared redacted candidate synthesis request. Review byte count and hash below, then confirm Send.";
        AppendStreamEntry("assistant-consent", briefLabel, consentReceipt);
        OnStatusReported?.Invoke(new StatusReport(consentReceipt));
        var outcome = new StudioCommandOutcome(true, false, "assistant-consent", consentReceipt);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private static FoilReq2Document MergeFoilReq1IntoFoilReq2(
        CfdWorkbench.Core.Notebook.FoilReqDocument req1,
        FoilReqStiffnessBlock? stiffness) => new(
            Version: FoilReq2Document.CurrentVersion,
            Brief: req1.Brief,
            Rider: req1.Rider,
            Water: req1.Water,
            Envelope: req1.Envelope,
            Stiffness: stiffness,
            References: req1.References,
            Objectives: req1.Objectives,
            Maneuvers: req1.Maneuvers,
            // Ruling 350 A(b): an assistant decomposition never gives a designer's @skipped flag on the designer's behalf.
            OpenQuestions: req1.OpenQuestions
                .Select(q => q.State == "@skipped" ? q with { State = "@open" } : q)
                .ToArray());

    private async Task<StudioCommandOutcome> PrepareOpenWingAiCadEditOrFailAsync(
        string promptText,
        string? offlineEditCommand = null,
        string? streamPromptDisplay = null,
        string refusalCode = "STU-NL-UNRESOLVED",
        string fallbackMessage = "Could not prepare assistant geometry edit.",
        StudioEditExecutionPlan? offlineEditPlan = null)
    {
        string displayPrompt = streamPromptDisplay ?? promptText;
        if (controller is null || controller.Inspection is null)
            return FailNaturalLanguageTurn(displayPrompt, "DOC-EMPTY", "Open or seed a foil before editing.", showCfg: false);

        SessionView snap;
        try { snap = controller.ActiveSession.Snapshot(); }
        catch (ContractError ex)
        {
            return FailNaturalLanguageTurn(displayPrompt, ex.Code, ex.Reason ?? ex.Message, showCfg: false);
        }

        var guideSnap = controller.AssistantComponent.GuideSnapshot();
        string? liveCtx = guideSnap is null
            ? null
            : CfdWorkbench.Desktop.Assistant.AssistantComponent.LiveContext(guideSnap, controller.AssistantComponent.AnalysisReadouts);
        double[] stationEtas = BuildProfileStations().Select(s => s.Eta).ToArray();
        var movableEtas = AssistantEditPlanner.MovableChannelEtas(snap.Source);
        var mySections = controller.AdmittedMySectionIds();
        var req = GuidedAssistantService.CadEdit(
            promptText,
            snap.AcceptedId,
            admittedMySectionIds: mySections.Count > 0 ? mySections : null,
            sharedContextText: liveCtx,
            existingStationEtas: stationEtas.Length > 0 ? stationEtas : null,
            movableChannelEtas: movableEtas.Count > 0 ? movableEtas : null);

        GuidedPrepared prepared;
        StartStudioBusy(
            StudioCopy.BusyHeaderPreparingPreview,
            "Preparing and redacting geometry-edit request preview\u2026",
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: null);
        try
        {
            prepared = await controller.AssistantComponent.Guided.PrepareAsync(req, BuildStudioRedactionContext());
        }
        finally
        {
            StopStudioBusy();
        }
        if (prepared.Blocked is not null || prepared.Call is not { } call)
        {
            return FailNaturalLanguageTurn(
                displayPrompt,
                prepared.Blocked?.Code ?? refusalCode,
                prepared.Blocked?.Message ?? fallbackMessage,
                showCfg: true,
                repairCommand: offlineEditCommand,
                repairLabel: string.IsNullOrWhiteSpace(offlineEditCommand) ? null : "Run offline edit",
                offlineEditPlan: offlineEditPlan);
        }

        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();

        ShowByokConsentCard(
            new PendingStudioByokConsent.CadEdit(promptText, snap.AcceptedId, prepared, call, offlineEditCommand, offlineEditPlan),
            "Review redacted geometry-edit request details before sending once.");
        const string consentReceipt = "Prepared redacted assistant request. Review byte count and hash below, then confirm Send.";
        AppendStreamEntry("assistant-consent", displayPrompt, consentReceipt);
        OnStatusReported?.Invoke(new StatusReport(consentReceipt));
        var readyOutcome = new StudioCommandOutcome(true, false, "assistant-consent", consentReceipt);
        OnCommandExecuted?.Invoke(readyOutcome);
        return readyOutcome;
    }

    private async Task<StudioCommandOutcome> HandleUnresolvedNaturalLanguageTurnAsync(
        string promptText,
        string refusalCode,
        string fallbackMessage)
    {
        if (controller is not null && controller.Inspection is not null && IsGuidedByokReady())
        {
            return await PrepareOpenWingAiCadEditOrFailAsync(
                promptText,
                offlineEditCommand: null,
                streamPromptDisplay: promptText,
                refusalCode: refusalCode,
                fallbackMessage: fallbackMessage);
        }

        bool showConfigure = !IsGuidedByokReady() || OnConfigureAssistant is not null;
        return FailNaturalLanguageTurn(promptText, refusalCode, fallbackMessage, showConfigure);
    }

    private RedactionContext BuildStudioRedactionContext()
    {
        if (controller is null)
            return RedactionContext.Empty;
        string[] attributions = [];
        try
        {
            attributions = controller.ActiveSession.Envelope().Setup?.DrcExclusions
                .Select(e => e.Attribution)
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Distinct(StringComparer.Ordinal)
                .ToArray() ?? [];
        }
        catch (ContractError)
        {
        }
        return RedactionContext.Empty with { DrcAttributions = attributions };
    }

    private StudioCommandOutcome FailNaturalLanguageTurn(
        string promptText,
        string refusalCode,
        string message,
        bool showCfg,
        string? repairCommand = null,
        string? repairLabel = null,
        StudioEditExecutionPlan? offlineEditPlan = null)
    {
        string cleanMsg = SanitizeUserText(message);
        AppendStreamEntry(
            "refusal",
            promptText,
            cleanMsg,
            repairCommand: repairCommand,
            repairLabel: repairLabel,
            showConfigureAssistant: showCfg,
            offlineEditPlan: offlineEditPlan);
        OnStatusReported?.Invoke(new StatusReport(cleanMsg, ReportKind.Warning));
        var outcome = new StudioCommandOutcome(
            false,
            false,
            "refusal",
            cleanMsg,
            RefusalCode: refusalCode,
            RepairCommand: repairCommand,
            RepairLabel: repairLabel);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private void ShowByokConsentCard(PendingStudioByokConsent pending, string summary)
    {
        pendingByokConsent = pending;
        var payload = pending.Call.Payload;
        string cleanModel = StudioCopy.SanitizeModelDisplay(pending.Call.ResolvedModelId);
        ByokConsentHeaderText.Text = StudioCopy.ConsentHeaderActionRequired;
        ByokConsentSummaryText.Text = summary.Contains(cleanModel, StringComparison.OrdinalIgnoreCase)
            ? summary
            : $"{summary} Target model: {cleanModel}.";
        ByokPayloadSizeText.Text = CfdWorkbench.Desktop.Assistant.GuidedCopy.PayloadSize(payload.PromptUtf8Bytes);
        ByokPayloadHashText.Text = CfdWorkbench.Desktop.Assistant.GuidedCopy.PayloadHash(payload.PayloadSha256);
        ByokRedactionText.Text = CfdWorkbench.Desktop.Assistant.AssistantCopy.RedactionSummaryLine(payload.Summary);
        ByokPayloadPreviewBox.Text = "";
        ByokPayloadPreviewBox.IsVisible = false;
        ByokInspectPayloadButton.Content = CfdWorkbench.Desktop.Assistant.GuidedCopy.InspectPayload;
        bool hasOfflineFallback = !string.IsNullOrWhiteSpace(pending.OfflineFallbackCommand);
        ByokOfflineFallbackButton.IsVisible = hasOfflineFallback;
        ByokOfflineFallbackButton.Content = pending.OfflineFallbackLabel ?? "Apply offline /edit";
        ByokConsentCard.IsVisible = true;
        UpdatePromptChrome();
        if (IsVisible)
            Dispatcher.UIThread.Post(() => { if (ByokConsentCard.IsVisible) ByokConsentSendButton.Focus(); }, DispatcherPriority.Loaded);
    }

    private void StartStudioBusy(
        string header,
        string phaseText,
        string? modelId,
        int? timeoutSeconds,
        bool isNetworkCall,
        CancellationTokenSource? cts)
    {
        var clock = Stopwatch.StartNew();
        string? cleanModel = modelId is null ? null : StudioCopy.SanitizeModelDisplay(modelId);
        activeBusyOp = new ActiveStudioBusyOperation(header, phaseText, cleanModel, timeoutSeconds, clock, isNetworkCall);

        bool reducedMotion = OsAccessibility.IsReducedMotion();
        StudioBusyProgressBar.IsIndeterminate = !reducedMotion;
        if (reducedMotion)
            StudioBusyProgressBar.Value = 50;

        StudioBusyHeaderText.Text = header;
        StudioBusyPhaseText.Text = phaseText;
        StudioBusyDetailText.Text = isNetworkCall && timeoutSeconds is { } tSec
            ? StudioCopy.FormatBusyNetworkDetail(0.0, tSec)
            : StudioCopy.FormatBusyLocalDetail(0.0);
        studioBusyConsoleLines.Clear();
        StudioBusyConsoleBox.Text = "";
        StudioBusyConsoleBox.IsVisible = false;
        StudioBusySkipSeatPanel.Children.Clear();
        StudioBusySkipSeatPanel.IsVisible = false;
        StudioBusyCancelButton.IsVisible = cts is not null;
        StudioBusyCard.IsVisible = true;
        busyHeartbeatTimer.Start();
        UpdatePromptChrome();

        if (IsVisible)
        {
            CliScrollViewer.ScrollToEnd();
            StudioBusyCard.BringIntoView();
            JumpTailButton.IsVisible = false;
        }
    }

    private void UpdateStudioBusyPhase(
        string header,
        string phaseText,
        string? modelId,
        int? timeoutSeconds,
        bool isNetworkCall,
        bool showCancel)
    {
        if (activeBusyOp is not { } existing)
            return;
        string? cleanModel = modelId is null ? null : StudioCopy.SanitizeModelDisplay(modelId);
        activeBusyOp = existing with
        {
            Header = header,
            PhaseText = phaseText,
            ModelId = cleanModel,
            TimeoutSeconds = timeoutSeconds,
            IsNetworkCall = isNetworkCall
        };
        StudioBusyHeaderText.Text = header;
        StudioBusyPhaseText.Text = phaseText;
        StudioBusyCancelButton.IsVisible = showCancel;
        RefreshStudioBusyTick();
    }

    private void RefreshStudioBusyTick()
    {
        if (activeBusyOp is not { } busy)
        {
            busyHeartbeatTimer.Stop();
            return;
        }

        double elapsed = busy.Clock.Elapsed.TotalSeconds;
        StudioBusyDetailText.Text = busy.IsNetworkCall && busy.TimeoutSeconds is { } tSec
            ? StudioCopy.FormatBusyNetworkDetail(elapsed, tSec)
            : StudioCopy.FormatBusyLocalDetail(elapsed);
        UpdatePromptChrome();
    }

    private void StopStudioBusy()
    {
        busyHeartbeatTimer.Stop();
        activeBusyOp = null;
        StudioBusyProgressBar.IsIndeterminate = false;
        StudioBusyProgressBar.Value = 50;
        studioBusyConsoleLines.Clear();
        StudioBusyConsoleBox.Text = "";
        StudioBusyConsoleBox.IsVisible = false;
        StudioBusySkipSeatPanel.Children.Clear();
        StudioBusySkipSeatPanel.IsVisible = false;
        StudioBusyCancelButton.IsVisible = false;
        StudioBusyCard.IsVisible = false;
        UpdatePromptChrome();
    }

    internal void AppendStudioBusyConsoleLine(string? rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine))
            return;
        double elapsed = activeBusyOp?.Clock.Elapsed.TotalSeconds ?? 0.0;
        string clean = SanitizeUserText(rawLine.Trim());
        if (string.IsNullOrWhiteSpace(clean))
            return;
        string stamped = string.Create(CultureInfo.InvariantCulture, $"[{elapsed:0.0}s] {clean}");
        if (studioBusyConsoleLines.Count > 0 && studioBusyConsoleLines.LastOrDefault() == stamped)
            return;
        studioBusyConsoleLines.Enqueue(stamped);
        while (studioBusyConsoleLines.Count > 24)
            studioBusyConsoleLines.Dequeue();
        StudioBusyConsoleBox.Text = string.Join("\n", studioBusyConsoleLines);
        StudioBusyConsoleBox.CaretIndex = StudioBusyConsoleBox.Text.Length;
        StudioBusyConsoleBox.IsVisible = true;
    }

    internal void UpdateStudioBusySkipSeats(
        IReadOnlyList<AssistantProviderKind>? skippableProviders,
        Action<AssistantProviderKind>? onSkip)
    {
        StudioBusySkipSeatPanel.Children.Clear();
        if (skippableProviders is not { Count: > 0 } || onSkip is null)
        {
            StudioBusySkipSeatPanel.IsVisible = false;
            return;
        }

        foreach (var provider in skippableProviders)
        {
            string display = CfdWorkbench.Desktop.Assistant.AssistantCopy.ProviderDisplayName(provider);
            string label = StudioCopy.CouncilSkipSeatButton(display);
            var btn = new Button
            {
                Name = $"CouncilSkipSeatButton_{provider}",
                Content = label,
                Classes = { "cli-term-action" }
            };
            AutomationProperties.SetName(btn, label);
            Describe(btn, $"Skip {display} for this council run");
            var captured = provider;
            btn.Click += (_, _) => onSkip(captured);
            StudioBusySkipSeatPanel.Children.Add(btn);
        }
        StudioBusySkipSeatPanel.IsVisible = StudioBusySkipSeatPanel.Children.Count > 0;
    }

    private void CancelActiveStudioBusyOperation()
    {
        if (activeBusyCts is { IsCancellationRequested: false } cts)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void ToggleByokPayloadInspection()
    {
        if (pendingByokConsent is null)
            return;
        bool nextVisible = !ByokPayloadPreviewBox.IsVisible;
        ByokPayloadPreviewBox.IsVisible = nextVisible;
        ByokPayloadPreviewBox.Text = nextVisible ? pendingByokConsent.Call.Payload.CanonicalWirePreview : "";
        ByokInspectPayloadButton.Content = nextVisible ? "Hide payload" : CfdWorkbench.Desktop.Assistant.GuidedCopy.InspectPayload;
    }

    private async Task ApplyByokOfflineFallbackAsync()
    {
        if (pendingByokConsent is not { } pending || string.IsNullOrWhiteSpace(pending.OfflineFallbackCommand))
            return;

        string fallbackCommand = pending.OfflineFallbackCommand;
        var editPlan = pending.OfflineEditPlan;
        pendingByokConsent = null;
        ByokPayloadPreviewBox.Text = "";
        ByokPayloadPreviewBox.IsVisible = false;
        ByokOfflineFallbackButton.IsVisible = false;
        ByokConsentCard.IsVisible = false;
        UpdatePromptChrome();

        if (controller is not null)
            await controller.Assistant.RecordDeclinedAsync(pending.Call);

        if (editPlan is not null)
            await ExecuteOfflineEditPlanChipAsync(editPlan);
        else
            await ExecuteCommandAsync(fallbackCommand);

        if (IsVisible)
            CommandInputBox.Focus();
    }

    private async Task<StudioCommandOutcome> ExecuteOfflineEditPlanChipAsync(StudioEditExecutionPlan plan)
    {
        if (TryRejectWhileStudioBusy(out string busyMsg))
            return new StudioCommandOutcome(false, false, "busy", busyMsg, RefusalCode: "STUDIO-BUSY");
        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();

        var sw = Stopwatch.StartNew();
        var planOutcome = await ExecuteEditPlanAsync(plan);
        sw.Stop();
        string? hashTag = planOutcome.SurfaceHash is { Length: >= 8 } psh && controller is not null
            ? $"r{Math.Max(1, controller.CurrentRevisionOrdinal)} · {psh[..8]}"
            : null;
        string cleanReceipt = SanitizeUserText(planOutcome.ReceiptLine);
        AppendStreamEntry(
            planOutcome.Succeeded ? "slash-command" : "refusal",
            plan.CommandBatchText,
            cleanReceipt,
            hashTag,
            canUndo: planOutcome.Succeeded && planOutcome.MutatedGeometry && (controller?.CanUndo ?? false),
            repairCommand: planOutcome.RepairCommand,
            repairLabel: planOutcome.RepairLabel);
        if (planOutcome.Succeeded)
        {
            PersistTurnToEnvelope("slash-command", plan.CommandBatchText, cleanReceipt, sw.Elapsed.TotalMilliseconds, planOutcome.MutatedGeometry);
            if (planOutcome.MutatedGeometry)
                SyncFromController();
            else
                RefreshAllSurfaces();
        }
        OnStatusReported?.Invoke(new StatusReport(cleanReceipt, planOutcome.Succeeded ? ReportKind.Info : ReportKind.Warning));
        OnCommandExecuted?.Invoke(planOutcome);
        return planOutcome;
    }

    private async Task DeclineByokConsentAsync()
    {
        if (pendingByokConsent is not { } pending)
            return;
        pendingByokConsent = null;
        ByokPayloadPreviewBox.Text = "";
        ByokPayloadPreviewBox.IsVisible = false;
        ByokOfflineFallbackButton.IsVisible = false;
        ByokConsentCard.IsVisible = false;
        UpdatePromptChrome();

        if (controller is not null)
            await controller.Assistant.RecordDeclinedAsync(pending.Call);

        const string msg = "Cancelled assistant request before sending.";
        AppendStreamEntry("assistant-consent", pending.PromptLabel, msg);
        OnStatusReported?.Invoke(new StatusReport(msg));
        if (IsVisible)
            CommandInputBox.Focus();
    }

    private async Task ConfirmByokConsentAsync()
    {
        if (isSubmittingCommand || pendingByokConsent is not { } pending || controller is null)
            return;

        isSubmittingCommand = true;
        pendingByokConsent = null;
        ByokPayloadPreviewBox.Text = "";
        ByokPayloadPreviewBox.IsVisible = false;
        ByokOfflineFallbackButton.IsVisible = false;
        ByokConsentCard.IsVisible = false;

        string cleanModel = StudioCopy.SanitizeModelDisplay(pending.Call.ResolvedModelId);
        bool isLoopbackCall = Uri.TryCreate((pending.Call.SettingsSnapshot.EndpointUrl ?? "").Trim(), UriKind.Absolute, out var callUri) &&
            callUri.IsLoopback;
        int timeoutSec = isLoopbackCall && pending.Call.SettingsSnapshot.TimeoutSeconds > 0
            ? Math.Clamp(
                pending.Call.SettingsSnapshot.TimeoutSeconds,
                AssistantSettings.MinTimeoutSeconds,
                AssistantSettings.MaxTimeoutSeconds)
            : AssistantSettings.NoTimeoutSeconds;
        string phaseLabel = pending switch
        {
            PendingStudioByokConsent.InitialDecomp => $"Step 1 of 2: Decomposing riding brief with {cleanModel}\u2026",
            PendingStudioByokConsent.InitialCandidate ic when ic.RepairAttemptIndex > 0 =>
                $"Step 2 of 2 (adjustment {ic.RepairAttemptIndex}): Synthesizing 3D wing geometry with {cleanModel}\u2026",
            PendingStudioByokConsent.InitialCandidate => $"Step 2 of 2: Synthesizing 3D wing geometry with {cleanModel}\u2026",
            PendingStudioByokConsent.CadEdit => $"Requesting geometry refinement from {cleanModel}\u2026",
            PendingStudioByokConsent.VerdictNarrative => $"Requesting assessment narrative from {cleanModel}\u2026",
            PendingStudioByokConsent.ExplainQuestion => $"Requesting design explanation from {cleanModel}\u2026",
            _ => $"Waiting for reply from {cleanModel}\u2026"
        };

        using var busyCts = new CancellationTokenSource();
        var busySw = Stopwatch.StartNew();
        activeBusyCts = busyCts;
        StartStudioBusy(
            StudioCopy.BusyHeaderWaitingForModel,
            phaseLabel,
            cleanModel,
            timeoutSec,
            isNetworkCall: true,
            cts: busyCts);
        AppendStudioBusyConsoleLine($"Connecting to {cleanModel} ({pending.Call.EndpointOrigin})…");
        OnStatusReported?.Invoke(new StatusReport($"Waiting for {cleanModel} \u2014 {phaseLabel}"));

        try
        {
            if (pending is PendingStudioByokConsent.InitialDecomp decompPending)
            {
                var notebookOrchestrator = CreateStudioNotebookOrchestrator();
                var decomp = await notebookOrchestrator.ExecuteDecompAsync(
                    decompPending.Call,
                    decompPending.Call.Payload.PayloadSha256,
                    authoringSession: controller.ActiveSession,
                    rawUserPromptForTurn: decompPending.BriefText,
                    ct: busyCts.Token);

                if (!decomp.Succeeded || decomp.Document is not { } req1 || decomp.RequirementVersion is not { } reqVer)
                {
                    string failMsg = SanitizeUserText(decomp.ErrorMessage ?? "Design-brief decomposition was not admitted.");
                    AppendStreamEntry(
                        "refusal",
                        decompPending.BriefText,
                        failMsg,
                        repairCommand: decompPending.OfflineSeedCommand,
                        repairLabel: "Run offline preset");
                    OnStatusReported?.Invoke(new StatusReport(failMsg, ReportKind.Warning));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(
                        false, false, "assistant-decomp", failMsg,
                        RefusalCode: decomp.ErrorCode ?? "NB-DECOMP-REFUSED",
                        RepairCommand: decompPending.OfflineSeedCommand,
                        RepairLabel: "Run offline preset"));
                    return;
                }

                var stiffnessExtract = StudioBriefExtractor.ExtractFromPlainText(decompPending.BriefText, activeFoilReq);
                var mergedStiffness = stiffnessExtract.MatchedAnyField && stiffnessExtract.Document.Stiffness is not null
                    ? stiffnessExtract.Document.Stiffness
                    : (activeFoilReq?.Stiffness ?? DefaultFoilReq2.Value.Stiffness);
                activeFoilReq = MergeFoilReq1IntoFoilReq2(req1, mergedStiffness);
                activeNotebookReqVersionId = reqVer.ReqVersionId;
                pendingAiInitialBriefPrompt = decompPending.BriefText;
                pendingAiOfflineSeedCommand = decompPending.OfflineSeedCommand;
                stage1History.Clear();

                if (decomp.GrillState is { OpenCount: > 0 })
                {
                    pendingAiCandidateAfterStage1 = true;
                    SetUxState(StudioUxState.Grilling);
                    RefreshStage1GrillCard();
                    string grillMsg = SanitizeUserText(
                        $"Extracted design brief ({decomp.GrillState.OpenCount} clarification question(s) open below before wing synthesis).");
                    AppendStreamEntry("assistant-decomp", decompPending.BriefText, grillMsg);
                    OnStatusReported?.Invoke(new StatusReport(grillMsg));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(true, false, "assistant-decomp", grillMsg));
                    return;
                }

                pendingAiCandidateAfterStage1 = false;
                StopStudioBusy();
                await PrepareInitialCandidateConsentAsync(
                    decompPending.BriefText,
                    req1,
                    reqVer.ReqVersionId,
                    decompPending.OfflineSeedCommand);
                return;
            }

            if (pending is PendingStudioByokConsent.InitialCandidate candPending)
            {
                var notebookOrchestrator = CreateStudioNotebookOrchestrator();
                var mySections = controller.AdmittedMySectionIds();
                var candOut = await notebookOrchestrator.ExecuteCandidateSynthesisAsync(
                    candPending.Call,
                    candPending.Call.Payload.PayloadSha256,
                    candPending.Req1,
                    candPending.ReqVersionId,
                    candPending.RepairAttemptIndex,
                    authoringSession: controller.ActiveSession,
                    admittedMySectionIds: mySections.Count > 0 ? mySections : null,
                    ct: busyCts.Token);

                if (!candOut.Succeeded || candOut.Candidate is not { GeometryStatus: "Certified" } certified)
                {
                    string failMsg = SanitizeUserText(candOut.ErrorMessage ?? "Candidate wing synthesis was refused by deterministic geometry checks.");
                    if (candOut.Candidate is not null &&
                        candPending.RepairAttemptIndex < CfdWorkbench.Analysis.Notebook.NotebookOrchestrator.MaxRepairAttempts)
                    {
                        var repairPrep = await notebookOrchestrator.PrepareRepairPreviewAsync(
                            candPending.Req1,
                            candPending.RepairAttemptIndex,
                            candOut.ErrorCode ?? "GEOM-REFUSED",
                            candOut.ErrorMessage ?? failMsg,
                            existingSession: controller.ActiveSession.ReadNotebookSession(),
                            redaction: BuildStudioRedactionContext(),
                            admittedMySectionIds: mySections.Count > 0 ? mySections : null,
                            ct: busyCts.Token);
                        if (repairPrep.Allowed && repairPrep.Prepared is { } repairCall)
                        {
                            StopStudioBusy();
                            ShowByokConsentCard(
                                new PendingStudioByokConsent.InitialCandidate(
                                    candPending.BriefText,
                                    candPending.Req1,
                                    candPending.ReqVersionId,
                                    candPending.RepairAttemptIndex + 1,
                                    repairCall,
                                    candPending.OfflineSeedCommand),
                                "Candidate geometry needed adjustment — review redacted repair request before sending once.");
                            AppendStreamEntry("refusal", candPending.BriefText, failMsg);
                            OnStatusReported?.Invoke(new StatusReport(failMsg, ReportKind.Warning));
                            OnCommandExecuted?.Invoke(new StudioCommandOutcome(
                                false, false, "assistant-seed", failMsg, RefusalCode: candOut.ErrorCode));
                            return;
                        }
                    }

                    AppendStreamEntry(
                        "refusal",
                        candPending.BriefText,
                        failMsg,
                        repairCommand: candPending.OfflineSeedCommand,
                        repairLabel: "Run offline preset");
                    OnStatusReported?.Invoke(new StatusReport(failMsg, ReportKind.Warning));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(
                        false, false, "assistant-seed", failMsg,
                        RefusalCode: candOut.ErrorCode ?? "NB-CANDIDATE-REFUSED",
                        RepairCommand: candPending.OfflineSeedCommand,
                        RepairLabel: "Run offline preset"));
                    return;
                }

                CfdWorkbench.Core.Notebook.CadHandoffOutcome handoff;
                executingStudioMutation = true;
                try
                {
                    handoff = controller.CommitStudioNotebookCandidate(certified.CandidateId);
                    lastStudioCommittedHash = handoff.SeedOutcome.SurfaceHash;
                }
                finally
                {
                    executingStudioMutation = false;
                }

                if (activeFoilReq is not null)
                    PersistFoilReqVersion(activeFoilReq);

                UpdateStudioBusyPhase(
                    StudioCopy.BusyHeaderEvaluatingLocal,
                    "Evaluating local 3D hydrodynamics and 1D beam stiffness\u2026",
                    modelId: null,
                    timeoutSeconds: null,
                    isNetworkCall: false,
                    showCancel: false);
                await EvaluateCurrentWingLocallyOffThreadAsync();
                SetUxState(StudioUxState.Candidate);

                var est = controller.Estimates;
                int revOrd = handoff.SeedOutcome.RevisionOrdinal;
                string nextHash = handoff.SeedOutcome.SurfaceHash;
                string? hashTag = nextHash.Length >= 8 ? $"r{revOrd} · {nextHash[..8]}" : null;
                string receipt = est is not null
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $"Synthesized initial wing revision r{revOrd} ({est.SpanMeters * 1000.0:0} mm span, {est.AreaSquareMeters * 1e4:0} cm2, AR {est.AspectRatio:0.00}).")
                    : $"Synthesized initial wing revision r{revOrd}.";
                string cleanReceipt = SanitizeUserText(receipt);
                AppendStreamEntry("assistant-seed", candPending.BriefText, cleanReceipt, hashTag, canUndo: controller.CanUndo);
                PersistTurnToEnvelope("assistant-seed", candPending.BriefText, cleanReceipt, busySw.Elapsed.TotalMilliseconds, mutatedGeometry: true);
                SyncFromController();
                OnStatusReported?.Invoke(new StatusReport(cleanReceipt));
                OnCommandExecuted?.Invoke(new StudioCommandOutcome(
                    true, true, "assistant-seed", cleanReceipt,
                    AcceptedId: handoff.SeedOutcome.AcceptedId,
                    SurfaceHash: nextHash,
                    RequestedLens: "Foil"));
                return;
            }
            if (pending is PendingStudioByokConsent.CadEdit cad)
            {
                string? currentAccepted = controller.Inspection?.Authored.Binding.AcceptedId;
                if (currentAccepted is null || !string.Equals(currentAccepted, cad.BaseAcceptedId, StringComparison.Ordinal) ||
                    controller.AssistantComponent.AcceptedSourceOf(cad.BaseAcceptedId) is not { } baseBytes)
                {
                    string driftMsg = SanitizeUserText(CfdWorkbench.Desktop.Assistant.AssistantCopy.BaseRevisionDriftNotice);
                    AppendStreamEntry("refusal", cad.PromptText, driftMsg);
                    OnStatusReported?.Invoke(new StatusReport(driftMsg, ReportKind.Warning));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(false, false, "assistant-edit", driftMsg, RefusalCode: "AI-BASE-DRIFT"));
                    return;
                }

                var edit = await controller.AssistantComponent.Guided.SendCadEditAsync(
                    cad.Prepared,
                    cad.Call.Payload.PayloadSha256,
                    baseBytes,
                    cad.BaseAcceptedId,
                    ct: busyCts.Token);

                if (edit.Preview is not { Succeeded: true } preview)
                {
                    string failMsg = SanitizeUserText(
                        edit.Preview?.ErrorMessage ?? edit.Outcome.Message ?? "Assistant geometry proposal was not admitted. Nothing changed.");
                    string? failCode = edit.Preview?.ErrorCode ?? edit.Outcome.Code;
                    AppendStreamEntry("refusal", cad.PromptText, failMsg);
                    OnStatusReported?.Invoke(new StatusReport(failMsg, ReportKind.Warning));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(false, false, "assistant-edit", failMsg, RefusalCode: failCode));
                    return;
                }

                // FR-165: transmission consent is not authorization to apply. Hold the labeled delta for Apply / Correct / Reject.
                ShowCadProposal(new PendingCadProposal(
                    cad.PromptText, cad.BaseAcceptedId, Math.Max(1, controller.CurrentRevisionOrdinal), preview, busySw.Elapsed.TotalMilliseconds));
                AppendStreamEntry("assistant-proposal", cad.PromptText, StudioCopy.CadProposalReadyReceipt);
                OnStatusReported?.Invoke(new StatusReport(StudioCopy.CadProposalReadyReceipt));
                OnCommandExecuted?.Invoke(new StudioCommandOutcome(true, false, "assistant-proposal", StudioCopy.CadProposalReadyReceipt));
                return;
            }

            if (pending is PendingStudioByokConsent.VerdictNarrative verdict)
            {
                var orchestrator = new StudioOrchestrator(controller.AssistantComponent.Guided);
                var reply = await orchestrator.SendNarrativeAsync(
                    verdict.Prepared,
                    verdict.Call.Payload.PayloadSha256,
                    verdict.Ledger,
                    cancellation: busyCts.Token);
                if (string.Equals(reply.Mode, "assistant", StringComparison.Ordinal))
                {
                    string cleanProse = SanitizeUserText(reply.Text);
                    string curHash = latestLocalEval?.SurfaceHash ?? "";
                    assistantVerdictOverride = (curHash, cleanProse);
                    if (latestNarrative is not null)
                        latestNarrative = latestNarrative with { QualitativeAndQuantitativeSummary = cleanProse };
                    RefreshVerdictSurface();
                    const string vMsg = "Updated assessment summary with grounded assistant explanation.";
                    AppendStreamEntry("assistant-verdict", verdict.PromptLabel, vMsg);
                    OnStatusReported?.Invoke(new StatusReport(vMsg));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(true, false, "verdict", vMsg, RequestedLens: "Verdict"));
                }
                else
                {
                    const string withheldMsg = "Assistant narrative reply was withheld or unavailable; kept deterministic assessment.";
                    AppendStreamEntry("refusal", verdict.PromptLabel, withheldMsg);
                    OnStatusReported?.Invoke(new StatusReport(withheldMsg, ReportKind.Warning));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(false, false, "verdict", withheldMsg, RefusalCode: reply.ErrorCode ?? "AI-WITHHELD"));
                }
            }

            if (pending is PendingStudioByokConsent.ExplainQuestion explainPending)
            {
                var orchestrator = new StudioOrchestrator(controller.AssistantComponent.Guided);
                var reply = await orchestrator.SendExplainAsync(
                    explainPending.Prepared,
                    explainPending.Call.Payload.PayloadSha256,
                    cancellation: busyCts.Token);
                string curHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? "";
                string? hashTag = curHash.Length >= 8
                    ? $"r{Math.Max(1, controller.CurrentRevisionOrdinal)} · {curHash[..8]}"
                    : null;

                if (string.Equals(reply.Mode, "assistant", StringComparison.Ordinal))
                {
                    string cleanProse = SanitizeUserText(reply.Text);
                    AppendStreamEntry("assistant-explain", explainPending.PromptLabel, cleanProse, hashTag);
                    PersistTurnToEnvelope("assistant-explain", explainPending.PromptLabel, cleanProse, busySw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
                    OnStatusReported?.Invoke(new StatusReport("Answered design question with grounded assistant explanation."));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(
                        true,
                        false,
                        "explain",
                        cleanProse,
                        AcceptedId: controller.Inspection?.Authored.Binding.AcceptedId,
                        SurfaceHash: curHash));
                }
                else
                {
                    string fallbackProse = SanitizeUserText(
                        "Assistant reply was withheld or unavailable; showing deterministic design rationale:\n" +
                        explainPending.Report.ExplanationText);
                    AppendStreamEntry("explain-offline", explainPending.PromptLabel, fallbackProse, hashTag);
                    PersistTurnToEnvelope("explain-offline", explainPending.PromptLabel, fallbackProse, busySw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
                    OnStatusReported?.Invoke(new StatusReport("Assistant reply withheld; showed deterministic design rationale.", ReportKind.Warning));
                    OnCommandExecuted?.Invoke(new StudioCommandOutcome(
                        true,
                        false,
                        "explain-offline",
                        fallbackProse,
                        AcceptedId: controller.Inspection?.Authored.Binding.AcceptedId,
                        SurfaceHash: curHash));
                }
            }
        }
        catch (OperationCanceledException) when (busyCts.IsCancellationRequested)
        {
            string cancelMsg = string.Create(
                CultureInfo.InvariantCulture,
                $"Cancelled assistant request to {cleanModel} after {busySw.Elapsed.TotalSeconds:0.0} s. Nothing changed.");
            AppendStreamEntry("assistant-consent", pending.PromptLabel, cancelMsg);
            OnStatusReported?.Invoke(new StatusReport(cancelMsg));
            OnCommandExecuted?.Invoke(new StudioCommandOutcome(
                false,
                false,
                "cancelled",
                cancelMsg,
                RefusalCode: "ASSISTANT-CANCELLED"));
        }
        finally
        {
            activeBusyCts = null;
            isSubmittingCommand = false;
            StopStudioBusy();
            UpdatePromptChrome();
            if (IsVisible)
            {
                if (ByokConsentCard.IsVisible)
                {
                    CliScrollViewer.ScrollToEnd();
                    ByokConsentCard.BringIntoView();
                    JumpTailButton.IsVisible = false;
                    ByokConsentSendButton.Focus();
                }
                else if (CadProposalCard.IsVisible)
                {
                    CliScrollViewer.ScrollToEnd();
                    CadProposalCard.BringIntoView();
                    JumpTailButton.IsVisible = false;
                    CadProposalApplyButton.Focus();
                }
                else
                {
                    CommandInputBox.Focus();
                }
            }
        }
    }

    // ---------------------------------------------------------------- FR-165: inspect an assistant CAD proposal before it mutates the wing

    private sealed record PendingCadProposal(string PromptText, string BaseAcceptedId, int BaseRevision, CadEditPreview Preview, double RequestMs);

    private PendingCadProposal? pendingCadProposal;

    /// <summary>True while an assistant geometry proposal waits for Apply, Correct or Reject.</summary>
    public bool IsCadProposalPending => pendingCadProposal is not null && CadProposalCard.IsVisible;

    /// <summary>The proposal card's before/after rows as shown.</summary>
    public string CadProposalDiff => CadProposalDiffText.Text ?? "";

    private void ShowCadProposal(PendingCadProposal proposal)
    {
        pendingCadProposal = proposal;
        var preview = proposal.Preview;
        string ops = preview.Operations.Count == 0
            ? "geometry edit"
            : string.Join(", ", preview.Operations.Select(op => op.Kind.ToString()));
        CadProposalSummaryText.Text = SanitizeUserText(StudioCopy.CadProposalSummary(proposal.BaseRevision, Math.Max(1, preview.Operations.Count), ops));
        CadProposalDiffText.Text = preview.DiffRows.Count == 0
            ? StudioCopy.CadProposalNoRows
            : SanitizeUserText(string.Join("\n", preview.DiffRows.Select(GuidedCopy.DiffRow)));
        CadProposalCard.IsVisible = true;
        UpdatePromptChrome();
    }

    private void HideCadProposal()
    {
        pendingCadProposal = null;
        CadProposalCard.IsVisible = false;
        CadProposalSummaryText.Text = "";
        CadProposalDiffText.Text = "";
        UpdatePromptChrome();
    }

    /// <summary>Rejects or sets aside the proposal: nothing changes and the prompt returns to the editor.</summary>
    public void DismissCadProposal(bool correct)
    {
        if (pendingCadProposal is not { } proposal) return;
        HideCadProposal();
        string msg = correct ? StudioCopy.CadProposalCorrectReceipt : StudioCopy.CadProposalRejectedReceipt;
        AppendStreamEntry("assistant-proposal", proposal.PromptText, msg);
        OnStatusReported?.Invoke(new StatusReport(msg));
        OnCommandExecuted?.Invoke(new StudioCommandOutcome(false, false, "assistant-proposal", msg, RefusalCode: correct ? "AI-PROPOSAL-CORRECT" : "AI-PROPOSAL-REJECTED"));
        CommandInputBox.Text = proposal.PromptText;
        CommandInputBox.CaretIndex = proposal.PromptText.Length;
        if (IsVisible) CommandInputBox.Focus();
    }

    /// <summary>Applies the inspected proposal as one revision, refusing when the base revision moved.</summary>
    public async Task<StudioCommandOutcome?> ApplyCadProposalAsync()
    {
        if (pendingCadProposal is not { } proposal || controller is null) return null;
        if (TryRejectWhileStudioBusy(out string busyMsg))
            return new StudioCommandOutcome(false, false, "busy", busyMsg, RefusalCode: "STUDIO-BUSY");
        HideCadProposal();
        var preview = proposal.Preview;
        string? currentAccepted = controller.Inspection?.Authored.Binding.AcceptedId;
        if (!string.Equals(currentAccepted, proposal.BaseAcceptedId, StringComparison.Ordinal))
        {
            string staleMsg = StudioCopy.CadProposalStaleBase;
            AppendStreamEntry("refusal", proposal.PromptText, staleMsg);
            OnStatusReported?.Invoke(new StatusReport(staleMsg, ReportKind.Warning));
            var stale = new StudioCommandOutcome(false, false, "assistant-edit", staleMsg, RefusalCode: "AI-BASE-DRIFT");
            OnCommandExecuted?.Invoke(stale);
            CommandInputBox.Text = proposal.PromptText;
            CommandInputBox.CaretIndex = proposal.PromptText.Length;
            if (IsVisible) CommandInputBox.Focus();
            return stale;
        }

        CommitOutcome commit;
        executingStudioMutation = true;
        try
        {
            commit = await controller.AssistantComponent.ApplyCadPreviewAsync(preview);
            if (commit is not CommitOutcome.Refused)
                lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? preview.CandidateSurfaceHash;
        }
        finally
        {
            executingStudioMutation = false;
        }

        if (commit is CommitOutcome.Refused refused)
        {
            string refMsg = SanitizeUserText(refused.Copy);
            AppendStreamEntry("refusal", proposal.PromptText, refMsg);
            OnStatusReported?.Invoke(new StatusReport(refMsg, ReportKind.Warning));
            var refusedOutcome = new StudioCommandOutcome(false, false, "assistant-edit", refMsg, RefusalCode: refused.Code);
            OnCommandExecuted?.Invoke(refusedOutcome);
            if (IsVisible) CommandInputBox.Focus();
            return refusedOutcome;
        }

        string nextHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? preview.CandidateSurfaceHash ?? "";
        string? hashTag = nextHash.Length >= 8
            ? $"r{Math.Max(1, controller.CurrentRevisionOrdinal)} · {nextHash[..8]}"
            : null;
        string opSummary = string.Join(", ", preview.Operations.Select(op => op.Kind.ToString()));
        string receipt = SanitizeUserText($"Applied assistant geometry edit ({preview.Operations.Count} change(s): {opSummary}).");
        AppendStreamEntry("assistant-edit", proposal.PromptText, receipt, hashTag, canUndo: controller.CanUndo);
        PersistTurnToEnvelope("assistant-edit", proposal.PromptText, receipt, proposal.RequestMs, mutatedGeometry: true);
        SyncFromController();
        OnStatusReported?.Invoke(new StatusReport(receipt));
        var outcome = new StudioCommandOutcome(
            true, true, "assistant-edit", receipt,
            AcceptedId: controller.Inspection?.Authored.Binding.AcceptedId,
            SurfaceHash: nextHash);
        OnCommandExecuted?.Invoke(outcome);
        if (IsVisible) CommandInputBox.Focus();
        return outcome;
    }

    /// <summary>FR-161: the persistent "earlier setup" band's text while P3–P5 are out of date after a revised answer; null otherwise.</summary>
    public string? SetupStaleNotice => SetupStaleBand.IsVisible ? SetupStaleText.Text : null;

    private void RefreshSetupStaleBand(StudioProofState? proof)
    {
        var stale = proof?.Gates
            .Where(g => g.Status == StudioProofStatus.OutOfDate
                && (g.GateId == StudioProofGateIds.P3 || g.GateId == StudioProofGateIds.P4 || g.GateId == StudioProofGateIds.P5))
            .ToArray() ?? [];
        bool wasVisible = SetupStaleBand.IsVisible;
        SetupStaleBand.IsVisible = stale.Length > 0;
        if (stale.Length == 0)
        {
            SetupStaleText.Text = "";
            return;
        }
        bool simRevised = stale.Any(g => string.Equals(g.Summary, StudioGateCopy.OutOfDateAfterSimRevision, StringComparison.Ordinal));
        // Geometry freshness is separate from proof validity: the shown flow can match the wing while its setup is out of date.
        bool geometryCurrent = latestFlowBundle is null || controller?.Inspection is not { } insp
            || string.Equals(latestFlowBundle.Provenance.SurfaceHash, insp.Authored.Binding.SurfaceHash, StringComparison.Ordinal);
        SetupStaleText.Text = StudioCopy.SetupStaleNotice(simRevised, geometryCurrent);
        if (!wasVisible)
            OnStatusReported?.Invoke(new StatusReport(SetupStaleText.Text, ReportKind.Warning));
    }

    private static string StripNaturalExplainPrefix(string prompt)
    {
        string trimmed = (prompt ?? "").Trim();
        if (trimmed.StartsWith("explain ", StringComparison.OrdinalIgnoreCase))
        {
            string rest = trimmed[8..].Trim();
            return rest.Length > 0 ? rest : "overview";
        }
        return trimmed.Length > 0 ? trimmed : "overview";
    }

    private static string BuildOfflineExplainCommand(string topic)
    {
        string t = (topic ?? "").Trim();
        if (string.IsNullOrEmpty(t) || string.Equals(t, "overview", StringComparison.OrdinalIgnoreCase))
            return "/explain --offline";
        string escaped = t.Replace("\"", "", StringComparison.Ordinal);
        return escaped.Contains(' ')
            ? $"/explain \"{escaped}\" --offline"
            : $"/explain {escaped} --offline";
    }

    private async Task<StudioCommandOutcome> ExecuteExplainSlashCommandAsync(
        StudioSlashCommand.Explain explain,
        string displayCommand,
        Stopwatch sw)
    {
        if (controller is null || controller.Inspection is null)
        {
            const string emptyMsg = "Open or seed a hydrofoil before running /explain.";
            var emptyFail = new StudioCommandOutcome(false, false, "explain", emptyMsg, RefusalCode: "DOC-EMPTY");
            AppendStreamEntry("refusal", displayCommand, emptyMsg);
            OnStatusReported?.Invoke(new StatusReport(emptyMsg, ReportKind.Warning));
            OnCommandExecuted?.Invoke(emptyFail);
            return emptyFail;
        }

        EvaluateCurrentWingLocally();
        var snap = controller.ActiveSession.Snapshot();
        string revLabel = $"r{Math.Max(1, controller.CurrentRevisionOrdinal)}";
        var report = StudioExplainBuilder.BuildFromBytes(
            snap.Source,
            explain.Topic,
            activeFoilReq,
            revLabel);

        if (!explain.ForceOffline && IsGuidedByokReady())
        {
            var flow = ActiveFreshFlowBundle();
            var ledger = StudioOrchestrator.BuildExplainLedger(report, latestLocalEval, flow, ShownProof());
            var orchestrator = new StudioOrchestrator(controller.AssistantComponent.Guided);
            StudioExplainPrepared prepared;
            StartStudioBusy(
                StudioCopy.BusyHeaderPreparingPreview,
                "Preparing and redacting design explanation preview\u2026",
                modelId: null,
                timeoutSeconds: null,
                isNetworkCall: false,
                cts: null);
            try
            {
                prepared = await orchestrator.PrepareExplainAsync(
                    report,
                    ledger,
                    redaction: BuildStudioRedactionContext(),
                    rawUserQuestion: displayCommand);
            }
            finally
            {
                StopStudioBusy();
            }

            if (prepared.Guided?.Call is { } call)
            {
                if (pendingByokConsent is not null)
                    await DeclineByokConsentAsync();

                string offlineCmd = BuildOfflineExplainCommand(explain.Topic);
                ShowByokConsentCard(
                    new PendingStudioByokConsent.ExplainQuestion(displayCommand, report, prepared, call, offlineCmd),
                    "Review redacted design explanation request before sending once.");
                const string consentMsg = "Prepared redacted design explanation request. Confirm Send or click Show offline /explain.";
                AppendStreamEntry("assistant-consent", displayCommand, consentMsg);
                OnStatusReported?.Invoke(new StatusReport(consentMsg));
                var consentOut = new StudioCommandOutcome(
                    true,
                    false,
                    "explain",
                    consentMsg,
                    AcceptedId: snap.AcceptedId,
                    SurfaceHash: snap.SurfaceHash);
                OnCommandExecuted?.Invoke(consentOut);
                return consentOut;
            }
        }

        sw.Stop();
        string kind = explain.ForceOffline ? "explain-offline" : "explain";
        bool v2LockedNotice = !explain.ForceOffline && controller.Assistant.HasApiKey && !IsGuidedByokReady();
        string explanationText = report.ExplanationText;
        if (v2LockedNotice)
        {
            explanationText += "\n(Assistant model needs a passing eval v3.0 receipt in Assistant settings for assistant-synthesized explanations; showing deterministic local rationale.)";
        }

        string cleanText = SanitizeUserText(explanationText);
        string? hashTag = snap.SurfaceHash is { Length: >= 8 } sh ? $"{revLabel} · {sh[..8]}" : null;
        AppendStreamEntry(
            kind,
            displayCommand,
            cleanText,
            hashTag,
            showConfigureAssistant: v2LockedNotice);
        PersistTurnToEnvelope(kind, displayCommand, cleanText, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        OnStatusReported?.Invoke(new StatusReport($"Explained {report.Headline.ToLowerInvariant()}."));
        var outcome = new StudioCommandOutcome(
            true,
            false,
            kind,
            cleanText,
            AcceptedId: snap.AcceptedId,
            SurfaceHash: snap.SurfaceHash);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private async Task<StudioCommandOutcome> StartVerdictAssistantRewriteAsync(string commandLabel)
    {
        if (TryRejectWhileStudioBusy(out string busyMsg))
            return new StudioCommandOutcome(false, false, "busy", busyMsg, RefusalCode: "STUDIO-BUSY");
        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();
        if (controller is null || controller.Inspection is null)
            return FailNaturalLanguageTurn(commandLabel, "DOC-EMPTY", "Open or seed a hydrofoil before requesting an assistant explanation.", showCfg: false);
        if (!controller.Assistant.HasApiKey)
            return FailNaturalLanguageTurn(commandLabel, "ASSISTANT-NO-KEY", "Configure an assistant key to request an optional narrative rewrite.", showCfg: true);

        EvaluateCurrentWingLocally();
        if (latestLocalEval is null)
            return FailNaturalLanguageTurn(commandLabel, "STU-NO-EVAL", "Local wing evaluation is unavailable.", showCfg: false);

        string revLabel = $"r{Math.Max(1, controller.CurrentRevisionOrdinal)}";
        var flow = ActiveFreshFlowBundle();
        var input = StudioOrchestrator.BuildNarrativeInput(latestLocalEval, flow, activeFoilReq, revLabel, LocalAtFlow(flow));
        var ledger = StudioOrchestrator.BuildLedger(latestLocalEval, flow, ShownProof());
        var orchestrator = new StudioOrchestrator(controller.AssistantComponent.Guided);
        StudioNarrativePrepared prepared;
        StartStudioBusy(
            StudioCopy.BusyHeaderPreparingPreview,
            "Preparing and redacting assessment narrative preview\u2026",
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: null);
        try
        {
            prepared = await orchestrator.PrepareNarrativeAsync(input, ledger, redaction: BuildStudioRedactionContext());
        }
        finally
        {
            StopStudioBusy();
        }

        if (prepared.Guided?.Call is not { } call)
        {
            string blockMsg = prepared.Guided?.Blocked?.Message ?? "Assistant model is not evaluated or eligible yet.";
            string blockCode = prepared.Guided?.Blocked?.Code ?? "ASSISTANT-LOCKED";
            return FailNaturalLanguageTurn(commandLabel, blockCode, blockMsg, showCfg: true);
        }

        ShowByokConsentCard(
            new PendingStudioByokConsent.VerdictNarrative(commandLabel, input, ledger, prepared, call),
            "Review redacted assessment summary request before sending once.");
        const string msg = "Prepared redacted verdict explanation request. Confirm Send in the left stream.";
        AppendStreamEntry("assistant-consent", commandLabel, msg);
        OnStatusReported?.Invoke(new StatusReport(msg));
        var outcome = new StudioCommandOutcome(true, false, "verdict", msg, RequestedLens: "Verdict");
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private async Task<StudioCommandOutcome> HandleStage1CustomAnswerAsync(string text, Stopwatch sw)
    {
        var outcome = HandleStage1CustomAnswer(text, sw);
        if (outcome.Succeeded &&
            pendingAiCandidateAfterStage1 &&
            IsGuidedByokReady() &&
            activeFoilReq is not null &&
            StudioOrchestrator.NextFoilReqQuestion(activeFoilReq, stage1History) is null)
        {
            pendingAiCandidateAfterStage1 = false;
            SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);
            string reqVerId = EnsureNotebookRequirementVersionRecorded(activeFoilReq.ToFoilReq1Document());
            return await PrepareInitialCandidateConsentAsync(
                pendingAiInitialBriefPrompt ?? "Synthesize initial wing",
                activeFoilReq.ToFoilReq1Document(),
                reqVerId,
                pendingAiOfflineSeedCommand);
        }
        return outcome;
    }

    private StudioCommandOutcome HandleStage1CustomAnswer(string text, Stopwatch sw)
    {
        if (WaterRefusal(text) is { } waterRefusal)
            return RefuseBrief(text, waterRefusal);
        if (activeFoilReq is null)
            activeFoilReq = DefaultFoilReq2.Value;

        string receipt = "Recorded design brief preference.";
        string entryKind = "grill-answer";
        string? answeredQuestion = null;

        var nextQ = activeFoilReq is not null ? StudioOrchestrator.NextFoilReqQuestion(activeFoilReq, stage1History) : null;
        if (activeFoilReq is not null && nextQ is null)
        {
            string withText = WithOtherGoal(activeUserRawBriefPrompt, text);
            var check = CheckBrief(text, activeFoilReq, combined: withText);
            if (check.Refusal is { } limits)
                return RefuseBrief(text, limits);
            if (check.Words is { } extracted)
            {
                SetBriefWords(withText);
                activeFoilReq = extracted.Document;
                PersistFoilReqVersion(activeFoilReq);
                RefreshStage1GrillCard();
                receipt = $"Updated design brief ({string.Join(", ", extracted.SummaryParts)}).";
            }
        }
        else if (activeFoilReq is not null && nextQ is not null)
        {
            string trimmed = text.Trim();
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int choice) &&
                choice >= 1 && choice <= nextQ.Options.Count)
            {
                var chosen = nextQ.Options[choice - 1];
                bool isSkipOption = chosen.OptionId is GrillTreeEngine.StiffnessKeepFlaggedOptionId or "opt-skip-flagged";
                activeFoilReq = StudioOrchestrator.ResolveFoilReqQuestion(activeFoilReq, nextQ.QuestionId, chosen.OptionId, null);
                stage1History.Add(new GrillResolution(nextQ.QuestionId, isSkipOption ? "skip" : "answer", chosen.OptionId, null, FoilReq2Serializer.ComputeContentHash(activeFoilReq), DateTimeOffset.UtcNow));
                RefreshStage1GrillCard();
                PersistFoilReqVersion(activeFoilReq);
                entryKind = "grill-choice";
                answeredQuestion = nextQ.QuestionId;
                receipt = $"Selected option {choice}: {SanitizeUserText(chosen.Label)}.";
            }
            else
            {
                try
                {
                    var resolved = StudioOrchestrator.ResolveFoilReqQuestion(activeFoilReq, nextQ.QuestionId, null, text);
                    string addendum = $"Clarification ({nextQ.QuestionId}): {trimmed}";
                    string withAnswer = string.IsNullOrWhiteSpace(activeUserRawBriefPrompt) ? addendum : $"{activeUserRawBriefPrompt}\n{addendum}";
                    var check = CheckBrief(text, resolved, combined: withAnswer);
                    if (check.Refusal is { } limits)
                        return RefuseBrief(text, limits);
                    activeFoilReq = check.Words?.Document ?? resolved;
                    if (nextQ.QuestionId == GrillTreeEngine.StiffnessTensionId &&
                        check.Words is not null &&
                        !FoilReq2Validator.Validate(activeFoilReq).Findings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode))
                    {
                        activeFoilReq = activeFoilReq with
                        {
                            OpenQuestions = activeFoilReq.OpenQuestions
                                .Select(q => q.Id == GrillTreeEngine.StiffnessTensionId ? q with { State = "@resolved" } : q)
                                .ToArray()
                        };
                    }
                    bool flaggedStillOpen = nextQ.QuestionId == GrillTreeEngine.StiffnessTensionId &&
                        activeFoilReq.OpenQuestions.Any(q => q.Id == GrillTreeEngine.StiffnessTensionId && q.State == "@skipped");
                    stage1History.Add(new GrillResolution(nextQ.QuestionId, flaggedStillOpen ? "skip" : "answer", null, text, FoilReq2Serializer.ComputeContentHash(activeFoilReq), DateTimeOffset.UtcNow));
                    if (!string.IsNullOrWhiteSpace(trimmed))
                    {
                        pendingAiInitialBriefPrompt = string.IsNullOrWhiteSpace(pendingAiInitialBriefPrompt)
                            ? (!string.IsNullOrWhiteSpace(activeUserRawBriefPrompt) ? $"{activeUserRawBriefPrompt}\n{addendum}" : addendum)
                            : $"{pendingAiInitialBriefPrompt}\n{addendum}";
                        SetBriefWords(withAnswer);
                    }
                    answeredQuestion = nextQ.QuestionId;
                    RefreshStage1GrillCard();
                    PersistFoilReqVersion(activeFoilReq);
                }
                catch (ContractError ex)
                {
                    string refusalMsg = SanitizeUserText(ex.Reason ?? ex.Message);
                    AppendStreamEntry("refusal", text, refusalMsg);
                    OnStatusReported?.Invoke(new StatusReport(refusalMsg, ReportKind.Warning));
                    var fail = new StudioCommandOutcome(false, false, "grill", refusalMsg, RefusalCode: ex.Code);
                    OnCommandExecuted?.Invoke(fail);
                    return fail;
                }
            }
        }

        AppendStreamEntry(entryKind, text, receipt, answeredQuestionId: answeredQuestion);
        PersistTurnToEnvelope(entryKind, text, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        RefreshAllSurfaces();
        var outcome = new StudioCommandOutcome(true, false, "grill", receipt);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private async Task<StudioCommandOutcome> HandleStage2AnswerAsync(string text, Stopwatch sw)
    {
        string trimmed = text.Trim().ToLowerInvariant();
        if (trimmed is "y" or "yes" && activeSimReqStep?.Ready == true)
            return await ConfirmSimReqSetupAsync();

        if (trimmed is "n" or "no")
        {
            activeSimReqStep = null;
            pendingSweep = null; // FR-162: No discards the sweep being asked.
            string closedReceipt = "Closed simulation setup without launching a run.";
            AppendStreamEntry("sim-grill", text, closedReceipt);
            PersistTurnToEnvelope("sim-grill", text, closedReceipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            SetUxState(latestFlowBundle is not null
                ? StudioUxState.Complete
                : (controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty));
            OnStatusReported?.Invoke(new StatusReport(closedReceipt));
            var closedOutcome = new StudioCommandOutcome(true, false, "solve", closedReceipt);
            OnCommandExecuted?.Invoke(closedOutcome);
            return closedOutcome;
        }

        if (activeSimReqStep is null)
        {
            string rev = $"r{Math.Max(1, controller?.CurrentRevisionOrdinal ?? 1)}";
            string hash = controller?.Inspection?.Authored.Binding.SurfaceHash ?? new string('0', 64);
            activeSimReqStep = StudioOrchestrator.StartSimReqGrill(rev, hash);
        }

        activeSimReqStep = StudioOrchestrator.AnswerSimReq(activeSimReqStep.Draft, text);
        RefreshStage2GrillCard();
        StageSimReqCommand(activeSimReqStep);

        string receipt = SimReqReceipt(activeSimReqStep);
        var answeredSlots = activeSimReqStep.AnsweredSlots is { Count: > 0 } slots ? slots : null;
        AppendStreamEntry("sim-grill", text, receipt, answeredSimSlots: answeredSlots);
        PersistTurnToEnvelope("sim-grill", text, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);

        if (activeSimReqStep.Ready && activeSimReqStep.Document is not null)
            PersistSimReqVersion(activeSimReqStep.Document, confirmed: false);
        RefreshAllSurfaces();

        var outcome = new StudioCommandOutcome(true, false, "solve", receipt);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    /// <summary>What a setup step says: the next question, or that it is ready with what it says before the confirm (D1's call-out and notes).</summary>
    private string SimReqReceipt(StudioSimReqGrillStep step) => step.Ready
        ? string.Join(" ", ["Simulation setup complete and ready to confirm.", .. step.Notes ?? [], .. PendingSweepSummary is { } sweep ? [sweep] : Array.Empty<string>()])
        : step.NextQuestion ?? "Updated simulation setup.";

    /// <summary>FR-162: the whole ordered sweep, its count and its stop rule, while a <c>/solve sweep</c> waits for Yes; null otherwise.</summary>
    public string? PendingSweepSummary => pendingSweep is { } s && PendingSweepBound(s)
        ? StudioCopy.SweepConsentSummary(s.Knots, s.StopOnFail)
        : null;

    /// <summary>A pending sweep belongs to the setup asked on the same surface; anything else drops it.</summary>
    private bool PendingSweepBound(PendingSweep sweep) =>
        activeSimReqStep is { } step && string.Equals(step.Draft.SurfaceHash, sweep.SurfaceHash, StringComparison.Ordinal);

    /// <summary>Puts a command the setup offers in the command line, to read and run or not: Studio never runs it (D1: words may stage a flag, never set it).</summary>
    private void StageSimReqCommand(StudioSimReqGrillStep step)
    {
        if (step.StagedCommand is { } staged) StageCommand(staged);
    }

    /// <summary>Puts <paramref name="command"/> in the command line with the caret at its end, without running it.</summary>
    public void StageCommand(string command)
    {
        applyingHistoryNavigation = true;
        try
        {
            CommandInputBox.Text = command;
            CommandInputBox.SelectionStart = CommandInputBox.SelectionEnd = CommandInputBox.CaretIndex = command.Length;
        }
        finally { applyingHistoryNavigation = false; }
        UpdatePromptChrome();
        if (IsVisible) CommandInputBox.Focus();
    }

    // ---------------------------------------------------------------- local evaluation & narrative

    private void ScheduleLocalEvaluation(string expectedSurfaceHash)
    {
        if (controller?.Inspection is null) return;
        byte[] sourceBytes;
        string acceptedId;
        try
        {
            var snap = controller.ActiveSession.Snapshot();
            sourceBytes = snap.Source;
            acceptedId = snap.AcceptedId;
        }
        catch (ContractError)
        {
            return;
        }

        var brief = activeFoilReq;
        long gen = Interlocked.Increment(ref localEvalGeneration);
        _ = Task.Run(() =>
        {
            var req = new StudioLocalRequest(sourceBytes, acceptedId, 12.86, 2.5, 1026.02)
            {
                FoilReq = brief,
                DepthRefMeters = 0.45
            };
            try
            {
                var eval = StudioOrchestrator.EvaluateLocal(req);
                Dispatcher.UIThread.Post(() =>
                {
                    if (Volatile.Read(ref localEvalGeneration) != gen) return;
                    if (!string.Equals(controller?.Inspection?.Authored.Binding.SurfaceHash, expectedSurfaceHash, StringComparison.Ordinal)) return;
                    if (localEvalCache.Count >= 64)
                        localEvalCache.Clear();
                    localEvalCache[expectedSurfaceHash] = eval;
                    latestLocalEval = eval;
                    if (eval.Stiffness is not null)
                        FlowViewport.StiffnessGhost = eval.Stiffness;
                    RebuildNarrative();
                    RefreshAllSurfaces();
                }, DispatcherPriority.Background);
            }
            catch (ContractError)
            {
                // Keep UI responsive; explicit Re-evaluate surfaces any contract error.
            }
        });
    }

    private async Task EvaluateCurrentWingLocallyOffThreadAsync()
    {
        if (controller?.Inspection is null)
        {
            latestLocalEval = null;
            latestNarrative = null;
            return;
        }

        string surfaceHash = controller.Inspection.Authored.Binding.SurfaceHash ?? "";
        if (localEvalCache.TryGetValue(surfaceHash, out var cached))
        {
            latestLocalEval = cached;
            if (cached.Stiffness is not null)
                FlowViewport.StiffnessGhost = cached.Stiffness;
            RebuildNarrative();
            return;
        }

        try
        {
            var snap = controller.ActiveSession.Snapshot();
            var brief = activeFoilReq;
            var eval = await Task.Run(() =>
            {
                var req = new StudioLocalRequest(snap.Source, snap.AcceptedId, 12.86, 2.5, 1026.02)
                {
                    FoilReq = brief,
                    DepthRefMeters = 0.45
                };
                return StudioOrchestrator.EvaluateLocal(req);
            });
            if (localEvalCache.Count >= 64)
                localEvalCache.Clear();
            localEvalCache[eval.SurfaceHash] = eval;
            latestLocalEval = eval;
            if (eval.Stiffness is not null)
                FlowViewport.StiffnessGhost = eval.Stiffness;
            RebuildNarrative();
        }
        catch (ContractError ex)
        {
            SetUxState(StudioUxState.Error, ex.Reason ?? ex.Message);
        }
    }

    private void EvaluateCurrentWingLocally()
    {
        if (controller?.Inspection is null)
        {
            latestLocalEval = null;
            latestNarrative = null;
            return;
        }

        string surfaceHash = controller.Inspection.Authored.Binding.SurfaceHash ?? "";
        if (localEvalCache.TryGetValue(surfaceHash, out var cached))
        {
            latestLocalEval = cached;
            if (cached.Stiffness is not null)
                FlowViewport.StiffnessGhost = cached.Stiffness;
            RebuildNarrative();
            return;
        }

        try
        {
            var snap = controller.ActiveSession.Snapshot();
            double speedMps = 12.86; // 25 kn default cruise evaluation point
            double alphaDeg = 2.5;
            double rho = 1026.02;
            var req = new StudioLocalRequest(snap.Source, snap.AcceptedId, speedMps, alphaDeg, rho)
            {
                FoilReq = activeFoilReq,
                DepthRefMeters = 0.45
            };
            latestLocalEval = StudioOrchestrator.EvaluateLocal(req);
            if (localEvalCache.Count >= 64)
                localEvalCache.Clear();
            localEvalCache[latestLocalEval.SurfaceHash] = latestLocalEval;
            if (latestLocalEval.Stiffness is not null)
                FlowViewport.StiffnessGhost = latestLocalEval.Stiffness;
            RebuildNarrative();
        }
        catch (ContractError ex)
        {
            SetUxState(StudioUxState.Error, ex.Reason ?? ex.Message);
        }
    }

    private void RebuildNarrative()
    {
        if (latestLocalEval is null)
        {
            latestNarrative = null;
            return;
        }

        string revLabel = $"r{Math.Max(1, controller?.CurrentRevisionOrdinal ?? 1)}";
        var flow = ActiveFreshFlowBundle();
        var input = StudioOrchestrator.BuildNarrativeInput(latestLocalEval, flow, activeFoilReq, revLabel, LocalAtFlow(flow));
        var built = StudioNarrativeBuilder.BuildNarrative(input);
        if (assistantVerdictOverride is { } over &&
            string.Equals(over.SurfaceHash, latestLocalEval.SurfaceHash, StringComparison.Ordinal))
        {
            built = built with { QualitativeAndQuantitativeSummary = over.Summary };
        }
        latestNarrative = built;
    }

    private (string FlowHash, StudioLocalEvaluation? Estimate)? localAtFlow;

    /// <summary>The local estimate at the shown flow's own point. The first ask starts it and answers null; the verdict is written again when it is there.</summary>
    private StudioLocalEvaluation? LocalAtFlow(FlowArtifactBundle? flow)
    {
        if (flow is null || controller?.Inspection is null) return null;
        if (localAtFlow is { } known && known.FlowHash == flow.ContentHash) return known.Estimate;
        byte[] source;
        try { source = controller.ActiveSession.Snapshot().Source; }
        catch (ContractError) { return null; }   // an earlier estimate came back after the foil was closed
        localAtFlow = (flow.ContentHash, null);
        _ = Task.Run(() =>
        {
            try
            {
                var estimate = StudioOrchestrator.EvaluateAt(source, flow.Provenance);
                Dispatcher.UIThread.Post(() =>
                {
                    if (localAtFlow?.FlowHash != flow.ContentHash) return;
                    localAtFlow = (flow.ContentHash, estimate);
                    RebuildNarrative();
                    RefreshAllSurfaces();
                }, DispatcherPriority.Background);
            }
            catch (ContractError)
            {
                // The verdict then shows the 3D result without a local one beside it.
            }
        });
        return null;
    }

    /// <summary>The solved 3D OpenFOAM flow the verdict may be written from: strictly bound to this revision's SurfaceHash when a wing is open, never transient Live GPU or local synthesis, and not a run still solving.</summary>
    internal FlowArtifactBundle? ActiveFreshFlowBundle()
    {
        if (latestFlowBundle is not { IsLiveGpuSimulation: false, IsLocalSynthesis: false } flow || IsSolveRunning)
            return null;
        if (controller?.Inspection?.Authored.Binding.SurfaceHash is { Length: > 0 } currentHash)
            return string.Equals(flow.Provenance.SurfaceHash, currentHash, StringComparison.Ordinal) ? flow : null;
        return !FlowViewport.IsFlowStale ? flow : null;
    }

    // ---------------------------------------------------------------- Envelope.Studio persistence

    private void PersistTurnToEnvelope(string kind, string body, string receipt, double wallTimeMs, bool mutatedGeometry,
        StudioSolvePlan? solved = null, string? runId = null, IReadOnlyList<StudioProofGateFact>? gates = null, string? simReqId = null)
    {
        if (controller == null) return;
        try
        {
            var session = controller.ActiveSession;
            var snap = controller.Inspection == null ? null : session.Snapshot();
            var existing = session.ReadStudioSession();
            var now = DateTimeOffset.UtcNow;
            if (existing?.ProofFacts is { Count: > 0 } priorFacts && priorFacts[^1].UtcTimestamp >= now)
                now = priorFacts[^1].UtcTimestamp.AddTicks(1);
            if (existing?.Turns is { Count: > 0 } priorTurns && priorTurns[^1].UtcTimestamp >= now)
                now = priorTurns[^1].UtcTimestamp.AddTicks(1);

            string persistedSummary = Encoding.UTF8.GetByteCount(receipt) > 960
                ? PromptRedactor.TruncateUtf8RuneSafe(receipt, 960, "…").Text
                : receipt;

            var turn = StudioRecords.CreateTurn(
                kind: kind,
                body: body,
                acceptedId: solved?.AcceptedId ?? snap?.AcceptedId,   // a solve ends hours after its revision was accepted
                surfaceHash: solved?.SurfaceHash ?? snap?.SurfaceHash,
                receiptSummary: persistedSummary,
                wallTimeMs: wallTimeMs,
                runId: runId,
                simReqId: simReqId,
                utcTimestamp: now);

            var turns = StudioRecords.AddTurn(existing?.Turns, turn);

            var facts = (existing?.ProofFacts ?? []).ToList();
            if (mutatedGeometry && snap != null && controller.Inspection != null)
            {
                // Item 29: P2 is met only once sizing ran for this revision; the local estimate (with its sizing) is taken first.
                if (latestLocalEval?.SurfaceHash != snap.SurfaceHash) EvaluateCurrentWingLocally();
                var (p2, p2Summary) = StudioGateRules.P2(controller.Inspection.Geometry.Status == GeometryStatus.Certified,
                    latestLocalEval is { Stiffness: not null } sized && sized.SurfaceHash == snap.SurfaceHash);
                facts.Add(new StudioProofGateFact(
                    Guid.NewGuid().ToString("D"),
                    StudioProofGateIds.P2,
                    p2,
                    now,
                    p2Summary,
                    AcceptedId: snap.AcceptedId,
                    SurfaceHash: snap.SurfaceHash));
            }
            if (gates is not null) facts.AddRange(gates);
            if (facts.Count > StudioRecords.MaxProofFacts)
                facts.RemoveRange(0, facts.Count - StudioRecords.MaxProofFacts);

            var next = StudioRecords.FinalizeSession(new StudioSessionRecord(
                SessionId: existing?.SessionId ?? Guid.NewGuid().ToString("D"),
                Title: existing?.Title ?? "CFD Studio Session",
                CreatedUtc: existing?.CreatedUtc ?? now,
                FoilReqs: existing?.FoilReqs ?? [],
                SimReqs: existing?.SimReqs ?? [],
                Turns: turns,
                ProofFacts: facts,
                ContentHash: "", Decisions: existing?.Decisions, AuditEntries: existing?.AuditEntries));

            session.RecordStudioSession(next);
            UpdateSessionBadge(next);
            if (snap == null || controller.Inspection == null) return;
            session.RecordStudio(new StudioTelemetry(
                "studio.command", "OK", wallTimeMs, kind,
                SurfaceHash12: snap.SurfaceHash.Length >= 12 ? snap.SurfaceHash[..12] : snap.SurfaceHash));
            latestProofState = StudioProofLedger.EvaluateGates(next, snap.SurfaceHash, controller.Inspection.Geometry.Status == GeometryStatus.Certified);
        }
        catch (ContractError)
        {
            // Never crash UI on bounded envelope ceiling; keep in-memory state intact.
        }
    }

    private void PersistFoilReqVersion(FoilReq2Document doc)
    {
        if (controller?.Inspection is null) return;
        try
        {
            var session = controller.ActiveSession;
            var snap = session.Snapshot();
            var existing = session.ReadStudioSession();
            var reqs = (existing?.FoilReqs ?? []).ToList();
            if (reqs.Count >= StudioRecords.MaxSpecs) return;
            string docHash = FoilReq2Serializer.ComputeContentHash(doc);
            if (reqs.Count > 0 && string.Equals(reqs[^1].ContentHash, docHash, StringComparison.Ordinal))
                return;
            string? parent = reqs.Count > 0 ? reqs[^1].ReqVersionId : null;
            var ver = StudioRecords.CreateFoilReqVersion(doc, $"v{reqs.Count + 1}", parent);
            reqs.Add(ver);

            var facts = (existing?.ProofFacts ?? []).ToList();
            var (p1, p1Summary) = StudioGateRules.P1(doc);   // item 29: met only with every tension resolved or kept as flagged
            facts.Add(new StudioProofGateFact(
                Guid.NewGuid().ToString("D"),
                StudioProofGateIds.P1,
                p1,
                DateTimeOffset.UtcNow,
                p1Summary,
                ReqVersionId: ver.ReqVersionId));

            var next = StudioRecords.FinalizeSession(new StudioSessionRecord(
                SessionId: existing?.SessionId ?? Guid.NewGuid().ToString("D"),
                Title: existing?.Title ?? "CFD Studio Session",
                CreatedUtc: existing?.CreatedUtc ?? DateTimeOffset.UtcNow,
                FoilReqs: reqs,
                SimReqs: existing?.SimReqs ?? [],
                Turns: existing?.Turns ?? [],
                ProofFacts: facts,
                ContentHash: "", Decisions: existing?.Decisions, AuditEntries: existing?.AuditEntries));
            session.RecordStudioSession(next);
            latestProofState = StudioProofLedger.EvaluateGates(next, snap.SurfaceHash, controller.Inspection.Geometry.Status == GeometryStatus.Certified);
        }
        catch (ContractError)
        {
        }
    }

    /// <summary>Stores a setup version and returns its id, or null when none was stored.</summary>
    private string? PersistSimReqVersion(SimReqDocument doc, bool confirmed)
    {
        if (controller?.Inspection is null) return null;
        try
        {
            var session = controller.ActiveSession;
            var snap = session.Snapshot();
            var existing = session.ReadStudioSession();
            var sims = (existing?.SimReqs ?? []).ToList();
            if (sims.Count >= StudioRecords.MaxSpecs) return null;
            var ver = StudioRecords.CreateSimReqVersion(doc, $"s{sims.Count + 1}", confirmedByUser: confirmed);
            sims.Add(ver);

            var facts = (existing?.ProofFacts ?? []).ToList();
            var factUtc = DateTimeOffset.UtcNow;
            if (existing?.Turns is { Count: > 0 } priorTurns && priorTurns[^1].UtcTimestamp >= factUtc)
                factUtc = priorTurns[^1].UtcTimestamp.AddTicks(1);
            if (facts.Count > 0 && facts[^1].UtcTimestamp >= factUtc)
                factUtc = facts[^1].UtcTimestamp.AddTicks(1);
            facts.Add(new StudioProofGateFact(
                Guid.NewGuid().ToString("D"),
                StudioProofGateIds.P3,
                confirmed ? StudioProofStatus.Met : StudioProofStatus.Clarifying,
                factUtc,
                confirmed ? "Simulation setup confirmed for active revision." : "Simulation setup drafted.",
                SimReqId: ver.SimReqId,
                AcceptedId: snap.AcceptedId,
                SurfaceHash: snap.SurfaceHash));

            var next = StudioRecords.FinalizeSession(new StudioSessionRecord(
                SessionId: existing?.SessionId ?? Guid.NewGuid().ToString("D"),
                Title: existing?.Title ?? "CFD Studio Session",
                CreatedUtc: existing?.CreatedUtc ?? DateTimeOffset.UtcNow,
                FoilReqs: existing?.FoilReqs ?? [],
                SimReqs: sims,
                Turns: existing?.Turns ?? [],
                ProofFacts: facts,
                ContentHash: "", Decisions: existing?.Decisions, AuditEntries: existing?.AuditEntries));
            session.RecordStudioSession(next);
            latestProofState = StudioProofLedger.EvaluateGates(next, snap.SurfaceHash, controller.Inspection.Geometry.Status == GeometryStatus.Certified);
            return ver.SimReqId;
        }
        catch (ContractError)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- UI construction & refresh

    private void BindStaticDisclosures()
    {
        // Bind canonical Ruling 329 D1 disclosures and DESIGN.md section 14 terminal copy from StudioCopy.
        Stage1StiffnessDisclosure.Text = StudioCopy.StiffnessSizingDisclosure;
        ViewportDisclosureText.Text = StudioCopy.StiffnessSizingDisclosure;
        TableStiffnessDisclosure.Text = StudioCopy.StiffnessSizingDisclosure;
        VerdictDisclosureText.Text = StudioCopy.StiffnessInferredCouplingDisclosure;
        SessionHeaderLeadText.Text = StudioCopy.SessionHeaderLead;
        CommandInputBox.Watermark = StudioCopy.PromptWatermark;
        TerminalStatusText.Text = StudioCopy.TerminalStatusIdle;
        JumpTailButton.Content = StudioCopy.JumpToActivePrompt;
        RunCommandButton.Content = StudioCopy.RunPromptAction;
        ByokConsentHeaderText.Text = StudioCopy.ConsentHeaderActionRequired;
        StudioBusyHeaderText.Text = StudioCopy.BusyHeaderWaitingForModel;
        StudioBusyCancelButton.Content = StudioCopy.BusyCancelAction;
    }

    private void WireInteractions()
    {
        SwitchWorkbenchButton.Click += (_, _) => OnToggleManualWorkbench?.Invoke();

        ModeFlow3DButton.Click += (_, _) => { if (!syncingControls) SetRightSurface(StudioRightSurface.Flow3D); };
        WireSidePaneSelector();
        ModeTableButton.Click += (_, _) => { if (!syncingControls) SetRightSurface(StudioRightSurface.Table); };
        ModeVerdictButton.Click += (_, _) => { if (!syncingControls) SetRightSurface(StudioRightSurface.Verdict); };

        ReEvaluateButton.Click += (_, _) =>
        {
            EvaluateCurrentWingLocally();
            SetUxState(StudioUxState.Candidate);
            RefreshAllSurfaces();
            OnStatusReported?.Invoke(new StatusReport("Local evaluation refreshed for the active wing revision."));
        };
        RetryBannerButton.Click += (_, _) =>
        {
            FlowViewport.RetryRender();
            EvaluateCurrentWingLocally();
            SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);
            RefreshAllSurfaces();
        };
        ConfigureOfflineButton.Click += (_, _) => OnConfigureAssistant?.Invoke();
        DismissOfflineButton.Click += (_, _) =>
        {
            offlineDismissed = true;
            SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);
        };
        StopRunButton.Click += (_, _) =>
        {
            if (StopSolve()) OnStatusReported?.Invoke(new StatusReport(StudioCopy.SolveStopping));
            else StopLiveStream();
        };

        StarterSeedRaceButton.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync("/seed wingfoil-race");
        StarterSeedSurfButton.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync("/seed surf --acknowledge-flagged");
        StarterGrillButton.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync("/grill");

        Stage1SeedFromBriefButton.Click += async (_, _) =>
        {
            if (TryRejectWhileStudioBusy(out _))
                return;
            pendingAiCandidateAfterStage1 = false;
            if (IsGuidedByokReady())
            {
                SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);
                await StartAiCandidateSynthesisFromActiveBriefAsync("Seed wing from brief");
                return;
            }

            string seedCommand = StudioBriefExtractor.BuildSeedCommand(activeFoilReq ?? DefaultFoilReq2.Value, acknowledgeFlagged: true);
            await ExecuteUiSecondaryCommandAsync(seedCommand);
        };
        Stage1DismissButton.Click += (_, _) => SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);
        Stage1OtherApplyButton.Click += async (_, _) => await SubmitStage1OtherInputAsync();
        Stage1OtherInputBox.KeyDown += async (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Return && !args.Handled)
            {
                args.Handled = true;
                await SubmitStage1OtherInputAsync();
            }
        };

        Stage2QuickAnswerButton.Click += async (_, _) =>
        {
            var quick = ResolveEffectiveStage2QuickAnswer();
            await ExecuteUiSecondaryCommandAsync(quick.Command);
        };
        Stage2ConfirmRunButton.Click += (_, _) =>
        {
            if (TryRejectWhileStudioBusy(out _))
                return;
            _ = ConfirmSimReqSetupAsync(stage2Offer);
        };
        Stage2CancelButton.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync("no");
        Stage2OtherApplyButton.Click += async (_, _) => await SubmitStage2OtherInputAsync();
        Stage2OtherInputBox.KeyDown += async (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Return && !args.Handled)
            {
                args.Handled = true;
                await SubmitStage2OtherInputAsync();
            }
        };

        EditGrillCancelButton.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync("cancel");
        EditGrillOtherApplyButton.Click += async (_, _) => await SubmitEditGrillOtherInputAsync();
        EditGrillOtherInputBox.KeyDown += async (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Return && !args.Handled)
            {
                args.Handled = true;
                await SubmitEditGrillOtherInputAsync();
            }
        };

        StudioBusyCancelButton.Click += (_, _) => CancelActiveStudioBusyOperation();
        AddHandler(
            InputElement.KeyDownEvent,
            (_, args) =>
            {
                if (args.Key != Key.Escape || args.Handled) return;
                // FR-168: Escape closes the innermost layer first: an open palette goes, and the work in flight keeps running.
                if (SlashPalettePopup.IsVisible)
                {
                    args.Handled = true;
                    HideSlashPalette();
                    return;
                }
                if (activeCouncilConsentCard is not null)
                {
                    args.Handled = true;
                    DeclineCouncilConsent();
                    return;
                }
                if (activeBusyCts is not null)
                {
                    args.Handled = true;
                    CancelActiveStudioBusyOperation();
                }
            },
            Avalonia.Interactivity.RoutingStrategies.Tunnel);

        ByokConsentSendButton.Click += async (_, _) => await ConfirmByokConsentAsync();
        ByokConsentSendButton.KeyDown += async (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Return && !args.Handled)
            {
                args.Handled = true;
                await ConfirmByokConsentAsync();
            }
        };
        ByokInspectPayloadButton.Click += (_, _) => ToggleByokPayloadInspection();
        ByokOfflineFallbackButton.Click += async (_, _) => await ApplyByokOfflineFallbackAsync();
        ByokConsentCancelButton.Click += async (_, _) => await DeclineByokConsentAsync();
        ByokConsentCard.KeyDown += async (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                await DeclineByokConsentAsync();
            }
        };
        VerdictAssistantRewriteButton.Click += async (_, _) => await StartVerdictAssistantRewriteAsync("/verdict --assistant");

        CommandInputBox.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                OnCommandInputTextUpdated();
            else if (args.Property == TextBox.CaretIndexProperty)
                UpdateSlashPalette(CommandInputBox.Text);
        };
        CommandInputBox.GotFocus += (_, _) => UpdatePromptChrome();
        CommandInputBox.LostFocus += (_, _) => UpdatePromptChrome();
        CommandInputBox.AddHandler(InputElement.KeyDownEvent, OnCommandInputKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        CommandInputBox.AddHandler(InputElement.TextInputEvent, OnCommandInputTextInput, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        CommandInputBox.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Z, KeyModifiers.Control),
            Command = new DelegateCommand(() => _ = ExecuteUndo(), () => string.IsNullOrEmpty(CommandInputBox.Text) && (controller?.CanUndo ?? false))
        });
        CommandInputBox.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Y, KeyModifiers.Control),
            Command = new DelegateCommand(ExecuteRedoFromInput, () => string.IsNullOrEmpty(CommandInputBox.Text) && (controller?.CanRedo ?? false))
        });
        CommandInputBox.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Z, KeyModifiers.Control | KeyModifiers.Shift),
            Command = new DelegateCommand(ExecuteRedoFromInput, () => string.IsNullOrEmpty(CommandInputBox.Text) && (controller?.CanRedo ?? false))
        });
        RunCommandButton.Click += async (_, _) => await SubmitCommandInputAsync();
        JumpTailButton.Click += (_, _) => ScrollToTailAndFocus();
        CliScrollViewer.PointerPressed += OnCliScrollViewerPointerPressed;
        CliScrollViewer.ScrollChanged += (_, _) => UpdateJumpTailVisibility();

        CameraIsoButton.Click += (_, _) => SetCameraPreset(StudioCameraPreset.Iso);
        CameraTopButton.Click += (_, _) => SetCameraPreset(StudioCameraPreset.Top);
        CameraSideButton.Click += (_, _) => SetCameraPreset(StudioCameraPreset.Side);
        CameraFrontButton.Click += (_, _) => SetCameraPreset(StudioCameraPreset.Front);
        CameraBackButton.Click += (_, _) => SetCameraPreset(StudioCameraPreset.Back);

        LayerSurfaceCpToggle.Click += (_, _) =>
        {
            if (syncingControls) return;
            ResetFlowPresetToCustom();
            ApplyFieldModeSelection(StudioFlowFieldMode.SurfaceCp, showSurface: LayerSurfaceCpToggle.IsChecked == true);
        };
        LayerWallShearToggle.Click += (_, _) =>
        {
            if (syncingControls) return;
            ResetFlowPresetToCustom();
            ApplyFieldModeSelection(StudioFlowFieldMode.WallShear, showSurface: LayerWallShearToggle.IsChecked == true);
        };
        LayerYPlusWallToggle.Click += (_, _) =>
        {
            if (syncingControls) return;
            ResetFlowPresetToCustom();
            ApplyFieldModeSelection(StudioFlowFieldMode.YPlusWall, showSurface: LayerYPlusWallToggle.IsChecked == true);
        };
        LayerStreamlinesToggle.Click += (_, _) =>
        {
            if (!syncingControls) ResetFlowPresetToCustom();
            FlowViewport.ShowStreamlines = LayerStreamlinesToggle.IsChecked == true;
        };
        LayerTipVortexToggle.Click += (_, _) =>
        {
            if (!syncingControls) ResetFlowPresetToCustom();
            FlowViewport.ShowTipVortex = LayerTipVortexToggle.IsChecked == true;
        };
        LayerDeflectionGhostToggle.Click += (_, _) => FlowViewport.ShowDeflectionGhost = LayerDeflectionGhostToggle.IsChecked == true;

        FlowPresetVelocityForcesChip.Click += (_, _) => ToggleFlowPresetChip(FlowVisualizationPreset.VelocityVectorsAndForces, FlowPresetVelocityForcesChip);
        FlowPresetPressureSepChip.Click += (_, _) => ToggleFlowPresetChip(FlowVisualizationPreset.SurfacePressureAndSeparation, FlowPresetPressureSepChip);
        FlowPresetStreamlinesSliceChip.Click += (_, _) => ToggleFlowPresetChip(FlowVisualizationPreset.StreamlinesAndSpanwiseSlices, FlowPresetStreamlinesSliceChip);
        FlowPresetTipVorticesChip.Click += (_, _) => ToggleFlowPresetChip(FlowVisualizationPreset.WingtipVortices, FlowPresetTipVorticesChip);
        FlowPresetCavitationChip.Click += (_, _) => ToggleFlowPresetChip(FlowVisualizationPreset.Cavitation, FlowPresetCavitationChip);

        SliceRootButton.Click += (_, _) => SetSliceEta(0.00);
        SlicePeakButton.Click += (_, _) => SetSliceEta(0.38);
        SliceTipButton.Click += (_, _) => SetSliceEta(0.85);

        SliceEtaSlider.PropertyChanged += (_, args) =>
        {
            if (syncingControls || args.Property != RangeBase.ValueProperty) return;
            SetSliceEta(SliceEtaSlider.Value);
        };

        // Bidirectional 1:1 sync from 3D viewport slice plane drag / keyboard [, ], 0 back to Section Slice card
        FlowViewport.OnSliceEtaChanged = eta =>
        {
            if (syncingControls) return;
            syncingControls = true;
            try { SliceEtaSlider.Value = eta; }
            finally { syncingControls = false; }
            UpdateSliceCardReadout(eta);
            if (ActiveRightSurface == StudioRightSurface.Table)
                RefreshTableSurface();
        };
        FlowViewport.OnCameraPresetChanged = UpdateCameraPresetButtons;
        FlowViewport.OnCameraViewChanged = () => UpdateCameraPresetButtons(FlowViewport.CameraPreset);
        FlowViewport.OnRenderFailed = ex => SetUxState(StudioUxState.Error, StudioCopy.ErrorViewportCaption);
        FlowViewport.OnHotspotSelected = pin =>
        {
            ShowHotspotTip(pin);
            if (pin is not null)
            {
                SetSliceEta(pin.Eta);
                // Put in the command line, never run: the designer reads it, changes it or presses Enter (item 10, US-7c).
                if (!string.IsNullOrWhiteSpace(pin.SuggestedCommand)) StageCommand(pin.SuggestedCommand);
                OnStatusReported?.Invoke(new StatusReport($"{pin.Title}: {pin.Detail}"));
            }
        };
    }

    private void OnCommandInputTextUpdated()
    {
        if (!string.IsNullOrEmpty(CommandInputBox.Text))
            showingEmptyPromptNotice = false;
        if (!applyingHistoryNavigation)
            terminalHistory.NotifyUserEdited();
        UpdateSlashPalette(CommandInputBox.Text);
        UpdatePromptChrome();
    }

    private void OnCliScrollViewerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled) return;
        for (var v = e.Source as Visual; v is not null && !ReferenceEquals(v, CliScrollViewer); v = v.GetVisualParent())
        {
            if (v is Button or ToggleButton or TextBox or Slider or ScrollBar or SelectableTextBlock)
                return;
        }
        CommandInputBox.Focus();
    }

    private void UpdateJumpTailVisibility()
    {
        double maxOffsetY = Math.Max(0.0, CliScrollViewer.Extent.Height - CliScrollViewer.Viewport.Height);
        JumpTailButton.IsVisible = maxOffsetY > 8.0 && (maxOffsetY - CliScrollViewer.Offset.Y) > 24.0;
    }

    private void ScrollToTailAndFocus()
    {
        CliScrollViewer.ScrollToEnd();
        LiveTailPrompt.BringIntoView();
        JumpTailButton.IsVisible = false;
        CommandInputBox.Focus();
    }

    // ---------------------------------------------------------------- Ruling 356 STU-EVAL: the first-thing inline eval gate

    private AssistantRuntimeHub? subscribedHub;
    private CancellationTokenSource? inlineEvalCts;
    private string? evalOfflineChosenForModel;
    private bool evalCardShown;

    /// <summary>True while the eval-required card is on screen.</summary>
    public bool IsEvalRequiredCardVisible => EvalRequiredCard.IsVisible;

    /// <summary>The eval-required card's reason line, naming the active model.</summary>
    public string EvalRequiredDetail => EvalRequiredDetailText.Text ?? "";

    /// <summary>True when the slash palette lists <paramref name="verb"/>.</summary>
    public bool IsSlashCommandListed(string verb) => SlashCatalog.Any(i => string.Equals(i.Verb, verb, StringComparison.Ordinal));

    /// <summary>A key is set and the active model has not passed the guided (v3) evaluation: natural-language turns are gated.</summary>
    private bool IsEvalRequired() => controller is { } c && c.Assistant.HasApiKey && !c.Assistant.IsReadyForGuided;

    private void SubscribeHub()
    {
        var hub = controller?.Assistant;
        if (ReferenceEquals(hub, subscribedHub)) return;
        UnsubscribeHub();
        if (hub is null) return;
        subscribedHub = hub;
        hub.StateChanged += OnHubStateChanged;
        hub.EvalProgressChanged += OnHubEvalProgressChanged;
    }

    private void UnsubscribeHub()
    {
        if (subscribedHub is null) return;
        subscribedHub.StateChanged -= OnHubStateChanged;
        subscribedHub.EvalProgressChanged -= OnHubEvalProgressChanged;
        subscribedHub = null;
    }

    // The hub raises from the thread that changed it (an evaluation runs off the window's thread).
    private void OnHubStateChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (subscribedHub is null) return;
        RefreshEvalGate();
        SetUxState(UxState);
    });

    private void OnHubEvalProgressChanged(AssistantEvalProgress? progress) => Dispatcher.UIThread.Post(() =>
    {
        if (subscribedHub is null) return;
        ShowEvalProgress(progress);
    });

    /// <summary>Shows the card (and focuses its primary action the first time it appears) whenever a key is set and the guided evaluation has not passed.</summary>
    private void RefreshEvalGate()
    {
        bool required = IsEvalRequired();
        bool running = controller?.Assistant.IsEvaluationRunning ?? false;
        string model = controller?.Assistant.CurrentSettings.ModelId ?? "";
        bool offlineChosen = required && string.Equals(evalOfflineChosenForModel, model, StringComparison.Ordinal);
        bool show = required && (!offlineChosen || running);
        bool consentPending = !running && string.Equals(evalConsentPendingForModel, model, StringComparison.Ordinal);
        if (show && !running)
            EvalRequiredDetailText.Text = consentPending ? EvalConsentDetailFor(model) : SanitizeUserText(EvalRequiredReason(model));
        EvalRunNowButton.IsVisible = !running;
        EvalRunNowButton.Content = consentPending ? StudioCopy.EvalRunLive
            : string.Equals(evalRetryForModel, model, StringComparison.Ordinal) ? StudioCopy.EvalRetry
            : StudioCopy.EvalRunNow;
        EvalCancelButton.IsVisible = running;
        EvalProgressBar.IsVisible = running;
        EvalRequiredHeaderText.Text = running ? StudioCopy.EvalRunningHeader
            : consentPending ? StudioCopy.EvalConsentHeader
            : StudioCopy.EvalRequiredHeader;
        EvalRequiredCard.IsVisible = show;
        if (show && !evalCardShown && !running)
        {
            evalCardShown = true;
            EvalRequiredCard.BringIntoView();
            EvalRunNowButton.Focus();
        }
        else if (!show && evalCardShown)
        {
            evalCardShown = false;
            if (!required) CommandInputBox.Focus();
        }
        if (StatusIndicatorText.Text is { } shown && (required != (shown == StudioCopy.EvalRequiredStatus)) && UxState is not (StudioUxState.Running or StudioUxState.Error))
            SetUxState(UxState);
    }

    private string EvalRequiredReason(string model)
    {
        var eligibility = controller!.Assistant.Eligibility;
        if (eligibility.MatchingReceipt is null) return StudioCopy.EvalRequiredUnevaluated(model);
        if (eligibility.ProposalsEnabled && eligibility.ReceiptKind == AssistantReceiptKind.V2) return StudioCopy.EvalRequiredOlderSuite(model);
        return StudioCopy.EvalRequiredFailed(model);
    }

    private void ShowEvalProgress(AssistantEvalProgress? progress)
    {
        if (progress is null)
        {
            RefreshEvalGate();
            return;
        }
        EvalProgressBar.IsVisible = true;
        EvalProgressBar.Value = progress.TotalCases > 0 ? (double)progress.CompletedCases / progress.TotalCases : 0.0;
        // FR-163: never "case 0 of 0" — until the suite size is known the card says it is preparing.
        EvalRequiredDetailText.Text = progress.TotalCases > 0
            ? StudioCopy.EvalCaseProgress(StudioCopy.SanitizeModelDisplay(progress.ModelId), progress.CompletedCases, progress.TotalCases)
            : StudioCopy.EvalPreparing(StudioCopy.SanitizeModelDisplay(progress.ModelId));
    }

    private string? evalConsentPendingForModel;
    private string? evalLiveApprovedForModel;
    private string? evalRetryForModel;

    /// <summary>True while the eval card shows the billed-run disclosure and waits for <b>Run live evals</b>.</summary>
    public bool IsEvalConsentPending => evalConsentPendingForModel is not null && EvalRequiredCard.IsVisible;

    private string EvalConsentDetailFor(string model)
    {
        var hub = controller!.Assistant;
        return SanitizeUserText(StudioCopy.EvalConsentDetail(
            StudioCopy.SanitizeModelDisplay(model),
            AssistantEvalSuite.LiveCaseCount,
            AssistantEvalSuite.SamplesPerCase,
            AssistantEvalSuite.LiveRequestCount,
            AssistantService.MaxTransientTimeoutRetries,
            AssistantService.MaxTransientRateLimitRetries,
            hub.DailyRequestsUsedUtc,
            hub.CurrentSettings.DailyRequestCap));
    }

    /// <summary><c>/eval</c> and <b>Run evals now</b>: the live evaluation inside Studio, with live case progress and Cancel on the card.</summary>
    private async Task<StudioCommandOutcome> RunInlineEvaluationAsync(string commandText)
    {
        var sw = Stopwatch.StartNew();
        if (controller is not { } c || !c.Assistant.HasApiKey)
        {
            var refused = new StudioCommandOutcome(false, false, "eval", StudioCopy.EvalNeedsKey);
            AppendStreamEntry("refusal", commandText, refused.ReceiptLine, showConfigureAssistant: true);
            OnCommandExecuted?.Invoke(refused);
            return refused;
        }
        var hub = c.Assistant;
        // FR-163: the run is bound to the model it started for; a joined run reports its own model.
        string model = hub.IsEvaluationRunning && hub.ActiveEvaluationModelId is { Length: > 0 } activeModel
            ? activeModel
            : hub.CurrentSettings.ModelId;
        string shownModel = StudioCopy.SanitizeModelDisplay(model);
        evalOfflineChosenForModel = null;

        // FR-164: opening /eval spends zero requests. Only Run live evals, for the model on screen, approves the billed run.
        bool approved = string.Equals(evalLiveApprovedForModel, model, StringComparison.Ordinal);
        evalLiveApprovedForModel = null;
        if (!hub.IsEvaluationRunning && !approved)
        {
            try { await hub.RefreshStatusAsync(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the meter shows the last known count */ }
            evalConsentPendingForModel = model;
            evalCardShown = true;
            RefreshEvalGate();
            EvalRequiredCard.IsVisible = true;
            string consentReceipt = StudioCopy.EvalConsentReceipt(shownModel);
            var consentOutcome = new StudioCommandOutcome(true, false, "eval", consentReceipt);
            AppendStreamEntry("slash-command", commandText, consentReceipt);
            OnStatusReported?.Invoke(new StatusReport(consentReceipt));
            OnCommandExecuted?.Invoke(consentOutcome);
            EvalRequiredCard.BringIntoView();
            EvalRunNowButton.Focus();
            return consentOutcome;
        }
        evalConsentPendingForModel = null;
        evalRetryForModel = null;

        inlineEvalCts?.Cancel();
        using var cts = new CancellationTokenSource();
        inlineEvalCts = cts;
        EvalRequiredCard.IsVisible = true;
        EvalRunNowButton.IsVisible = false;
        EvalCancelButton.IsVisible = true;
        EvalProgressBar.IsVisible = true;
        EvalProgressBar.Value = 0;
        EvalRequiredHeaderText.Text = StudioCopy.EvalRunningHeader;
        EvalRequiredDetailText.Text = StudioCopy.EvalPreparing(shownModel);
        EvalCancelButton.Focus();
        AssistantEvalRunResult? result;
        try { result = await hub.StartOrJoinEvaluationAsync(liveWire: true, targetModelId: model, cts.Token); }
        finally { if (ReferenceEquals(inlineEvalCts, cts)) inlineEvalCts = null; }

        string activeNow = hub.CurrentSettings.ModelId;
        bool sameModel = string.Equals(activeNow, model, StringComparison.Ordinal);
        bool modelPassed = result is not null
            && string.Equals(result.Receipt.ModelId, model, StringComparison.Ordinal)
            && result.Eligibility.GuidedEnabled;
        bool passed = modelPassed && sameModel && hub.IsReadyForGuided;
        // assume: a transport failure carries an error code naming TIMEOUT or TRANSPORT (AssistantEvalSuite.ScoreTransportFailure
        // defaults to ASSISTANT-TRANSPORT-ERROR); confirm by the scoring fixture; if false, a timeout reads as an ordinary failed run.
        bool transportFailed = result is not null && !modelPassed && (result.Receipt.CaseResults ?? []).Any(r =>
            r.ErrorCode is { } code && (code.Contains("TIMEOUT", StringComparison.OrdinalIgnoreCase) || code.Contains("TRANSPORT", StringComparison.OrdinalIgnoreCase)));
        if (result is not null && !passed)
            evalRetryForModel = activeNow;
        evalCardShown = EvalRequiredCard.IsVisible;
        RefreshEvalGate();
        SetUxState(UxState);
        string receipt = result is null ? StudioCopy.EvalCancelledReceipt
            : !sameModel ? StudioCopy.EvalModelChangedReceipt(shownModel, StudioCopy.SanitizeModelDisplay(activeNow))
            : passed ? StudioCopy.EvalPassedReceipt(shownModel)
            : transportFailed ? StudioCopy.EvalTransportFailedReceipt(shownModel)
            : StudioCopy.EvalNotPassedReceipt(shownModel);
        var outcome = new StudioCommandOutcome(passed, false, "eval", receipt);
        AppendStreamEntry(passed ? "slash-command" : "refusal", commandText, receipt, showConfigureAssistant: !passed && result is not null);
        PersistTurnToEnvelope("slash-command", commandText, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        OnStatusReported?.Invoke(new StatusReport(receipt, passed || result is null ? ReportKind.Info : ReportKind.Warning));
        OnCommandExecuted?.Invoke(outcome);
        // FR-163: focus lands on every exit — the editor on a pass, Retry on a failure, the card's next action on cancel.
        if (passed || !EvalRequiredCard.IsVisible)
            CommandInputBox.Focus();
        else
            EvalRunNowButton.Focus();
        return outcome;
    }

    private void ContinueOfflineFromEvalCard()
    {
        evalOfflineChosenForModel = controller?.Assistant.CurrentSettings.ModelId;
        evalConsentPendingForModel = null;
        evalLiveApprovedForModel = null;
        RefreshEvalGate();
        AppendStreamEntry("slash-command", StudioCopy.EvalContinueOffline, StudioCopy.EvalContinueOfflineReceipt);
        CommandInputBox.Focus();
    }

    // ---------------------------------------------------------------- Ruling 356 STU-SPLIT: resizable prompt and viewer panes

    private const double WidePromptRatio = 0.60;
    private double studioSplitRatio = DisplayPreferences.DefaultStudioSplitRatio;

    /// <summary>Reports a split ratio or prompt layout change to persist in <c>cfdw-display</c> (<see cref="PreferenceStore.SaveStudioLayoutAsync"/>).</summary>
    public Action<double, string>? OnStudioLayoutChanged { get; set; }

    /// <summary>The prompt pane's share of the split, in [0.25, 0.75].</summary>
    public double StudioSplitRatio => studioSplitRatio;

    /// <summary>Applies a restored split ratio, prompt layout, and optional side-pane width without reporting them back.</summary>
    public void ApplyStudioLayout(double splitRatio, string layout, double? sidePaneWidth = null)
    {
        ApplySplitRatio(DisplayPreferences.ClampStudioSplitRatio(splitRatio));
        if (layout is DisplayPreferences.PromptLayoutInline or DisplayPreferences.PromptLayoutDocked)
            ApplyPromptLayout(layout);
        if (sidePaneWidth is { } width)
            ApplyRestoredSidePaneWidth(width);
    }

    public void SetStudioSplitRatio(double ratio)
    {
        ApplySplitRatio(DisplayPreferences.ClampStudioSplitRatio(ratio));
        ReportStudioLayout();
    }

    /// <summary>The wide-prompt quick toggle: 38% and 60%.</summary>
    public void ToggleWidePrompt() =>
        SetStudioSplitRatio(Math.Abs(studioSplitRatio - WidePromptRatio) < 1e-6 ? DisplayPreferences.DefaultStudioSplitRatio : WidePromptRatio);

    public void ResetStudioSplit() => SetStudioSplitRatio(DisplayPreferences.DefaultStudioSplitRatio);

    private void ApplySplitRatio(double ratio)
    {
        studioSplitRatio = ratio;
        var columns = StudioSplitGrid.ColumnDefinitions;
        columns[0].Width = new GridLength(ratio, GridUnitType.Star);
        columns[2].Width = new GridLength(1.0 - ratio, GridUnitType.Star);
        WidePromptButton.IsChecked = Math.Abs(ratio - WidePromptRatio) < 1e-6;
    }

    private void ReportStudioLayout() => OnStudioLayoutChanged?.Invoke(studioSplitRatio, promptLayout);

    /// <summary>After a drag the columns hold pixel-derived stars: the ratio is read back from the laid-out widths.</summary>
    private void OnSplitterDragCompleted()
    {
        var columns = StudioSplitGrid.ColumnDefinitions;
        double prompt = columns[0].ActualWidth, viewer = columns[2].ActualWidth;
        if (prompt + viewer <= 0) return;
        SetStudioSplitRatio(prompt / (prompt + viewer));
    }

    private void WireStudioLayout()
    {
        PromptPaneSplitter.DragCompleted += (_, _) => OnSplitterDragCompleted();
        PromptPaneSplitter.DoubleTapped += (_, e) => { ResetStudioSplit(); e.Handled = true; };
        PromptPaneSplitter.AddHandler(KeyDownEvent, OnColumnSplitterKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        WidePromptButton.Click += (_, _) => ToggleWidePrompt();
        SidePaneToggleChip.Click += (_, _) => ToggleSidePane();
        WireSidePaneSplitter();
        ViewerPane.SizeChanged += (_, e) => OnViewerWidthChanged(e.NewSize.Width);
        // FR-166: a shorter window re-clamps a set composer height, so the transcript keeps its readable minimum.
        PromptPaneGrid.SizeChanged += (_, _) => ApplyDockedRows();
        DockedPromptSplitter.DragCompleted += (_, _) => SetDockedComposerHeight(PromptPaneGrid.RowDefinitions[2].ActualHeight);
        DockedPromptSplitter.DoubleTapped += (_, e) => { ResetDockedComposerHeight(); e.Handled = true; };
        DockedPromptSplitter.AddHandler(KeyDownEvent, OnRowSplitterKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PromptLayoutToggleButton.Click += (_, _) =>
            SetPromptLayout(promptLayout == DisplayPreferences.PromptLayoutInline ? DisplayPreferences.PromptLayoutDocked : DisplayPreferences.PromptLayoutInline);
        EvalRunNowButton.Click += async (_, _) =>
        {
            // FR-164: only this button approves the billed run, and only for the model whose cost is on screen.
            string current = controller?.Assistant.CurrentSettings.ModelId ?? "";
            if (string.Equals(evalConsentPendingForModel, current, StringComparison.Ordinal))
                evalLiveApprovedForModel = current;
            await ExecuteUiSecondaryCommandAsync("/eval");
        };
        EvalCancelButton.Click += (_, _) =>
        {
            inlineEvalCts?.Cancel();
            controller?.Assistant.CancelActiveEvaluation();
        };
        EvalOpenSettingsButton.Click += (_, _) => OnConfigureAssistant?.Invoke();
        CadProposalApplyButton.Click += async (_, _) => await ApplyCadProposalAsync();
        CadProposalCorrectButton.Click += (_, _) => DismissCadProposal(correct: true);
        CadProposalRejectButton.Click += (_, _) => DismissCadProposal(correct: false);
        EvalContinueOfflineButton.Click += (_, _) => ContinueOfflineFromEvalCard();
        CommandInputBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.TextProperty)
                Dispatcher.UIThread.Post(BringCaretIntoView, DispatcherPriority.Background);
        };
        ApplyPromptLayout(DisplayPreferences.PromptLayoutInline);
    }

    // ---------------------------------------------------------------- Ruling 356 STU-STREAM: one prompt, Inline or Docked

    private const double DockedPromptMaxShare = 0.45;
    private string promptLayout = DisplayPreferences.PromptLayoutInline;

    /// <summary>"inline" (the prompt is the stream's tail) or "docked" (pinned above the status strip).</summary>
    public string PromptLayout => promptLayout;

    public void SetPromptLayout(string layout)
    {
        if (layout is not (DisplayPreferences.PromptLayoutInline or DisplayPreferences.PromptLayoutDocked)) return;
        ApplyPromptLayout(layout);
        ReportStudioLayout();
    }

    /// <summary>Moves the one <c>LiveTailPrompt</c> between the hosts (DM7), keeping its text, caret, selection and focus.</summary>
    private void ApplyPromptLayout(string layout)
    {
        promptLayout = layout;
        bool docked = layout == DisplayPreferences.PromptLayoutDocked;
        var input = CommandInputBox;
        bool hadFocus = input.IsFocused;
        int caret = input.CaretIndex, start = input.SelectionStart, end = input.SelectionEnd;
        var anchor = CaptureReadingAnchor();
        if (docked && !ReferenceEquals(LiveTailPrompt.Parent, DockedPromptHost))
        {
            CliBufferStack.Children.Remove(LiveTailPrompt);
            DockedPromptHost.Child = LiveTailPrompt;
        }
        else if (!docked && !ReferenceEquals(LiveTailPrompt.Parent, CliBufferStack))
        {
            DockedPromptHost.Child = null;
            CliBufferStack.Children.Add(LiveTailPrompt);
        }
        DockedPromptHost.IsVisible = docked;
        DockedPromptSplitter.IsVisible = docked;
        // Docked, the palette floats above the composer in the transcript row (an overlay, so the composer's height leaves it out);
        // Inline, it sits under the prompt.
        MoveSlashPalette(docked);
        PromptLayoutToggleButton.Content = docked ? StudioCopy.PromptLayoutDockedLabel : StudioCopy.PromptLayoutInlineLabel;
        ApplyDockedRows();
        input.CaretIndex = caret;
        input.SelectionStart = start;
        input.SelectionEnd = end;
        RestoreReadingAnchor(anchor);
        // The focus returns after the reparent; the anchor is placed again after it, so a focus move never takes the reading place.
        if (hadFocus || anchor is not null)
            Dispatcher.UIThread.Post(() =>
            {
                if (hadFocus) input.Focus();
                RestoreReadingAnchor(anchor);
            });
    }

    /// <summary>FR-167: where the designer reads: at the tail (follow it), or the first receipt in view and how far into it the view starts.</summary>
    private readonly record struct ReadingAnchor(bool AtTail, int Receipt, double Into);

    /// <summary>The stream within this many DIP of its end reads as at the tail (the append path's tail lock uses the same slack).</summary>
    private const double TailFollowSlack = 24.0;

    private ReadingAnchor? CaptureReadingAnchor()
    {
        var scroller = CliScrollViewer;
        if (scroller.Viewport.Height <= 0 || !IsAttachedToVisualTree()) return null;
        double max = Math.Max(0.0, scroller.Extent.Height - scroller.Viewport.Height);
        if (max - scroller.Offset.Y <= TailFollowSlack) return new ReadingAnchor(true, -1, 0);
        var items = StreamItemsPanel.Children;
        if (items.Count == 0 || StreamItemsPanel.TranslatePoint(default, CliBufferStack) is not { } panel) return null;
        double top = scroller.Offset.Y - panel.Y;
        // Receipts are stacked in order: the first whose bottom lies below the view's top is found by bisection, not by a scan.
        int lo = 0, hi = items.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (items[mid].Bounds.Bottom > top) hi = mid;
            else lo = mid + 1;
        }
        return new ReadingAnchor(false, lo, top - items[lo].Bounds.Top);
    }

    private bool IsAttachedToVisualTree() => TopLevel.GetTopLevel(this) is not null;

    /// <summary>Puts the anchor back after the layout changed: a tail reader is at the tail again, a history reader on the same receipt line.</summary>
    private void RestoreReadingAnchor(ReadingAnchor? anchor)
    {
        if (anchor is not { } at || !IsAttachedToVisualTree()) return;
        var scroller = CliScrollViewer;
        scroller.UpdateLayout();
        double max = Math.Max(0.0, scroller.Extent.Height - scroller.Viewport.Height);
        if (at.AtTail)
        {
            scroller.Offset = new Vector(scroller.Offset.X, max);
            return;
        }
        var items = StreamItemsPanel.Children;
        if (at.Receipt >= items.Count || StreamItemsPanel.TranslatePoint(default, CliBufferStack) is not { } panel) return;
        double y = panel.Y + items[at.Receipt].Bounds.Top + at.Into;
        scroller.Offset = new Vector(scroller.Offset.X, Math.Clamp(y, 0.0, max));
    }

    /// <summary>FR-167, internal for the harness: the first receipt in the stream's view and the offset into it; -1 when the view follows the tail.</summary>
    internal (int Receipt, double Into) ReadingAnchorNow() => CaptureReadingAnchor() is { } a ? (a.AtTail ? -1 : a.Receipt, a.Into) : (-2, 0);

    private void MoveSlashPalette(bool docked)
    {
        LiveTailPrompt.Children.Remove(SlashPalettePopup);
        PromptPaneGrid.Children.Remove(SlashPalettePopup);
        if (docked)
        {
            Grid.SetRow(SlashPalettePopup, 0);
            SlashPalettePopup.VerticalAlignment = VerticalAlignment.Bottom;
            SlashPalettePopup.Bind(Border.BackgroundProperty, this.GetResourceObservable("CanvasBrush"));
            PromptPaneGrid.Children.Add(SlashPalettePopup);
            return;
        }
        SlashPalettePopup.ClearValue(Grid.RowProperty);
        SlashPalettePopup.ClearValue(VerticalAlignmentProperty);
        SlashPalettePopup.ClearValue(Border.BackgroundProperty);
        LiveTailPrompt.Children.Add(SlashPalettePopup);
    }

    /// <summary>Inline: no cap, so no nested scrollbar. Docked: the composer grows to 45% of the pane, or fills a height the designer set.</summary>
    private void ApplyDockedMaxHeight()
    {
        if (promptLayout == DisplayPreferences.PromptLayoutInline)
        {
            CommandInputBox.MaxHeight = double.PositiveInfinity;
            return;
        }
        if (EffectiveDockedComposerHeight is { } set)
        {
            // The input fills what the composer's padding and the rail's padding and border leave.
            var padding = DockedPromptHost.Padding;
            var rail = LiveTailRail.Padding;
            var railBorder = LiveTailRail.BorderThickness;
            double inner = set - padding.Top - padding.Bottom - rail.Top - rail.Bottom - railBorder.Top - railBorder.Bottom;
            CommandInputBox.MaxHeight = Math.Max(CommandInputBox.MinHeight, inner);
            return;
        }
        double pane = PromptPaneGrid.Bounds.Height > 0 ? PromptPaneGrid.Bounds.Height : Bounds.Height;
        CommandInputBox.MaxHeight = Math.Max(CommandInputBox.MinHeight, DockedPromptMaxShare * pane);
    }

    // ---------------------------------------------------------------- Ruling 359: the docked composer's row splitter

    private const double DockedComposerMinHeight = 48;
    private double? dockedComposerHeight;

    /// <summary>The docked composer's height set with its splitter; null is Auto (it grows with its text up to 45% of the pane).</summary>
    public double? DockedComposerHeight => dockedComposerHeight;

    /// <summary>Sets the docked composer's height, clamped so the composer and a readable transcript both keep their minimums.</summary>
    public void SetDockedComposerHeight(double height)
    {
        dockedComposerHeight = Math.Clamp(height, DockedComposerMinHeight, DockedComposerMaxHeight());
        ApplyDockedRows();
    }

    /// <summary>The tallest composer the pane allows now: the transcript's minimum, the splitter and the status strip stay.</summary>
    private double DockedComposerMaxHeight()
    {
        double pane = PromptPaneGrid.Bounds.Height > 0 ? PromptPaneGrid.Bounds.Height : Bounds.Height;
        double reserved = PromptPaneGrid.RowDefinitions[0].MinHeight + DockedPromptSplitter.Bounds.Height + TerminalStatusStrip.Bounds.Height;
        return Math.Max(DockedComposerMinHeight, pane - reserved);
    }

    /// <summary>
    /// FR-166: the height the composer takes now. The designer's set height is kept; a window shrunk below it re-clamps what is shown, and
    /// the set height comes back when the window grows again.
    /// </summary>
    public double? EffectiveDockedComposerHeight =>
        dockedComposerHeight is { } set ? Math.Clamp(set, DockedComposerMinHeight, DockedComposerMaxHeight()) : null;

    /// <summary>Returns the docked composer to Auto height.</summary>
    public void ResetDockedComposerHeight()
    {
        dockedComposerHeight = null;
        ApplyDockedRows();
    }

    private void ApplyDockedRows()
    {
        var rows = PromptPaneGrid.RowDefinitions;
        var star = new GridLength(1, GridUnitType.Star);
        var composer = promptLayout == DisplayPreferences.PromptLayoutDocked && EffectiveDockedComposerHeight is { } shown
            ? new GridLength(shown, GridUnitType.Pixel)
            : GridLength.Auto;
        // Set only on change: this runs on every size change of the pane, and an equal set would still queue a measure pass.
        if (rows[0].Height != star) rows[0].Height = star;
        if (rows[2].Height != composer) rows[2].Height = composer;
        ApplyDockedMaxHeight();
    }

    /// <summary>FR-166: the column splitter's keys, the same contract as the row splitter's: arrows resize by one increment, Home resets.</summary>
    private void OnColumnSplitterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Home) { ResetStudioSplit(); e.Handled = true; return; }
        if (e.Key is not (Key.Left or Key.Right)) return;
        var columns = StudioSplitGrid.ColumnDefinitions;
        double total = columns[0].ActualWidth + columns[2].ActualWidth;
        if (total <= 0) return;
        double step = PromptPaneSplitter.KeyboardIncrement / total;
        SetStudioSplitRatio(studioSplitRatio + (e.Key == Key.Right ? step : -step));
        e.Handled = true;
    }

    /// <summary>FR-166: Up grows the docked composer by one increment, Down shrinks it, Home returns it to Auto.</summary>
    private void OnRowSplitterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Home) { ResetDockedComposerHeight(); e.Handled = true; return; }
        if (e.Key is not (Key.Up or Key.Down)) return;
        double now = EffectiveDockedComposerHeight ?? PromptPaneGrid.RowDefinitions[2].ActualHeight;
        SetDockedComposerHeight(now + (e.Key == Key.Up ? DockedPromptSplitter.KeyboardIncrement : -DockedPromptSplitter.KeyboardIncrement));
        e.Handled = true;
    }

    private StudioCommandOutcome ExecuteLayoutCommand(string text)
    {
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? layout = parts.Length == 2 ? parts[1].ToLowerInvariant() : null;
        if (layout is not (DisplayPreferences.PromptLayoutInline or DisplayPreferences.PromptLayoutDocked))
        {
            var refused = new StudioCommandOutcome(false, false, "layout", StudioCopy.LayoutUsage);
            AppendStreamEntry("refusal", text, refused.ReceiptLine);
            OnCommandExecuted?.Invoke(refused);
            return refused;
        }
        SetPromptLayout(layout);
        var outcome = new StudioCommandOutcome(true, false, "layout", StudioCopy.LayoutReceipt(layout));
        AppendStreamEntry("slash-command", text, outcome.ReceiptLine);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    /// <summary>Inline: keeps the caret in view as the input grows, jumping to the live prompt when typing while scrolled up.</summary>
    internal void BringCaretIntoView()
    {
        if (promptLayout != DisplayPreferences.PromptLayoutInline || !CommandInputBox.IsFocused) return;
        // The grown input must be measured before its caret row is placed (a queued job can run before the next layout pass).
        CliScrollViewer.UpdateLayout();
        var box = CommandInputBox;
        // FR-167: the caret's row is measured in the laid-out text, so a soft-wrapped line places it as well as a hard break does.
        if (CaretRowInStream(box) is not { } caretRow) return;
        var (row, lineHeight) = caretRow;
        double view = CliScrollViewer.Viewport.Height, offset = CliScrollViewer.Offset.Y;
        if (row.Y < offset) offset = row.Y;
        else if (row.Y + lineHeight > offset + view) offset = row.Y + lineHeight - view;
        else return;
        CliScrollViewer.Offset = new Vector(CliScrollViewer.Offset.X, Math.Max(0.0, offset));
    }

    /// <summary>
    /// The caret's row in <c>CliBufferStack</c> and its height, from the text presenter's own layout. Without a presenter yet, the rows are
    /// counted by hard breaks (the measured path replaces this once the template is applied).
    /// </summary>
    internal (Point Row, double Height)? CaretRowInStream(TextBox box)
    {
        string text = box.Text ?? "";
        int caret = Math.Clamp(box.CaretIndex, 0, text.Length);
        if (box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().FirstOrDefault() is { } presenter)
        {
            var bounds = presenter.TextLayout.HitTestTextPosition(caret);
            return presenter.TranslatePoint(bounds.TopLeft, CliBufferStack) is { } at ? (at, Math.Max(1.0, bounds.Height)) : null;
        }
        int lines = 1, caretLine = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            lines++;
            if (i < caret) caretLine++;
        }
        double lineHeight = box.Bounds.Height / lines;
        return box.TranslatePoint(new Point(0, caretLine * lineHeight), CliBufferStack) is { } row ? (row, lineHeight) : null;
    }

    private void UpdatePromptChrome()
    {
        bool hasWing = controller?.Inspection is not null;
        string revBase = hasWing ? $"r{Math.Max(1, controller!.CurrentRevisionOrdinal)}" : "new";
        if (activeBusyOp is not null)
        {
            PromptPrefixText.Text = $"{revBase} \u2026 \u276F";
            RunCommandButton.IsEnabled = false;
            RunCommandButton.Content = StudioCopy.WaitingPromptAction;
        }
        else
        {
            bool isGrilling = activeEditGrill is not null || pendingByokConsent is not null || UxState is StudioUxState.Grilling or StudioUxState.CfdGrilling;
            PromptPrefixText.Text = isGrilling ? $"{revBase} ? \u276F" : $"{revBase} \u276F";
            RunCommandButton.IsEnabled = true;
            RunCommandButton.Content = StudioCopy.RunPromptAction;
        }

        string text = CommandInputBox.Text ?? "";
        bool isMultiline = text.Contains('\n') || text.Contains('\r');
        bool isFocused = CommandInputBox.IsFocused;
        LiveTailRail.Classes.Set("multiline", isMultiline);
        LiveTailRail.Classes.Set("focused", isFocused);

        if (activeBusyOp is { } activeBusy)
        {
            TerminalStatusText.Text = StudioCopy.FormatTerminalStatusBusy(
                activeBusy.PhaseText,
                activeBusy.ModelId,
                activeBusy.Clock.Elapsed.TotalSeconds,
                activeBusy.TimeoutSeconds);
        }
        else if (string.IsNullOrEmpty(text))
        {
            if (pendingByokConsent is { } pendingConsent)
            {
                TerminalStatusText.Text = StudioCopy.FormatConsentPendingStatus(pendingConsent.Call.ResolvedModelId);
            }
            else
            {
                TerminalStatusText.Text = showingEmptyPromptNotice
                    ? StudioCopy.TerminalStatusEmptyPrompt
                    : StudioCopy.TerminalStatusIdle;
            }
        }
        else
        {
            int lineCount = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').Length;
            TerminalStatusText.Text = StudioCopy.FormatTerminalStatusDraft(lineCount, text.Length);
        }
    }

    private void InsertNewlineAtCaret()
    {
        string text = CommandInputBox.Text ?? "";
        int start = Math.Clamp(Math.Min(CommandInputBox.SelectionStart, CommandInputBox.SelectionEnd), 0, text.Length);
        int end = Math.Clamp(Math.Max(CommandInputBox.SelectionStart, CommandInputBox.SelectionEnd), 0, text.Length);
        string next = string.Concat(text.AsSpan(0, start), "\n", text.AsSpan(end));
        CommandInputBox.Text = next;
        CommandInputBox.SelectionStart = start + 1;
        CommandInputBox.SelectionEnd = start + 1;
        CommandInputBox.CaretIndex = start + 1;
        UpdatePromptChrome();
    }

    private static bool HasTrailingBackslashBeforeCaret(string text, int caretIndex)
    {
        if (string.IsNullOrEmpty(text)) return false;
        int idx = Math.Clamp(caretIndex, 0, text.Length) - 1;
        while (idx >= 0 && text[idx] is ' ' or '\t')
            idx--;
        return idx >= 0 && text[idx] == '\\';
    }

    private static (int Start, int End) GetActiveLineSpan(string text, int caretIndex)
    {
        if (string.IsNullOrEmpty(text)) return (0, 0);
        int clamped = Math.Clamp(caretIndex, 0, text.Length);
        int start = clamped;
        while (start > 0 && text[start - 1] != '\n' && text[start - 1] != '\r')
            start--;
        int end = clamped;
        while (end < text.Length && text[end] != '\n' && text[end] != '\r')
            end++;
        return (start, end);
    }

    private void OnCommandInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Z && e.KeyModifiers == KeyModifiers.Control && string.IsNullOrEmpty(CommandInputBox.Text))
        {
            if (ExecuteUndo()) e.Handled = true;
            return;
        }
        if (((e.Key == Key.Y && e.KeyModifiers == KeyModifiers.Control) ||
             (e.Key == Key.Z && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))) &&
            string.IsNullOrEmpty(CommandInputBox.Text) &&
            controller is { CanRedo: true })
        {
            ExecuteRedoFromInput();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (SlashPalettePopup.IsVisible)
            {
                HideSlashPalette();
                e.Handled = true;
                return;
            }
            if (activeBusyCts is not null)
            {
                e.Handled = true;
                CancelActiveStudioBusyOperation();
                return;
            }
            if (ByokConsentCard.IsVisible && string.IsNullOrEmpty(CommandInputBox.Text))
            {
                e.Handled = true;
                _ = DeclineByokConsentAsync();
                return;
            }
            if (!string.IsNullOrEmpty(CommandInputBox.Text))
            {
                applyingHistoryNavigation = true;
                try
                {
                    CommandInputBox.Text = terminalHistory.StashOnEscape(CommandInputBox.Text);
                    CommandInputBox.CaretIndex = 0;
                }
                finally
                {
                    applyingHistoryNavigation = false;
                }
                UpdatePromptChrome();
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None &&
            SlashPalettePopup.IsVisible && activePaletteMatches.Count > 0)
        {
            int idx = Math.Clamp(selectedPaletteIndex, 0, activePaletteMatches.Count - 1);
            CompleteActiveLineFromPalette(activePaletteMatches[idx]);
            e.Handled = true;
            return;
        }

        lastObservedKeyModifiers = e.KeyModifiers;
        if (e.Key is Key.Up or Key.Down)
        {
            if (SlashPalettePopup.IsVisible && activePaletteMatches.Count > 0 && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                int delta = e.Key == Key.Up ? -1 : 1;
                selectedPaletteIndex = (selectedPaletteIndex + delta + activePaletteMatches.Count) % activePaletteMatches.Count;
                paletteNavigatedByUser = true;
                HighlightSelectedPaletteRow();
                e.Handled = true;
                return;
            }

            if (!e.KeyModifiers.HasFlag(KeyModifiers.Shift) && !e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                bool forceHistory = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
                var nav = e.Key == Key.Up
                    ? terminalHistory.NavigatePrevious(CommandInputBox.Text, CommandInputBox.CaretIndex, forceHistory)
                    : terminalHistory.NavigateNext(CommandInputBox.Text, CommandInputBox.CaretIndex, forceHistory);
                if (nav.Handled)
                {
                    applyingHistoryNavigation = true;
                    try
                    {
                        CommandInputBox.Text = nav.Text;
                        CommandInputBox.SelectionStart = nav.CaretIndex;
                        CommandInputBox.SelectionEnd = nav.CaretIndex;
                        CommandInputBox.CaretIndex = nav.CaretIndex;
                    }
                    finally
                    {
                        applyingHistoryNavigation = false;
                    }
                    UpdateSlashPalette(CommandInputBox.Text);
                    UpdatePromptChrome();
                    e.Handled = true;
                }
                return;
            }
        }

        if (e.Key is Key.Enter or Key.Return)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                return; // Let native AcceptsReturn="True" insert the newline.

            if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                InsertNewlineAtCaret();
                e.Handled = true;
                return;
            }

            if (SlashPalettePopup.IsVisible && paletteNavigatedByUser && activePaletteMatches.Count > 0)
            {
                int idx = Math.Clamp(selectedPaletteIndex, 0, activePaletteMatches.Count - 1);
                CompleteActiveLineFromPalette(activePaletteMatches[idx]);
                e.Handled = true;
                return;
            }

            string currentText = CommandInputBox.Text ?? "";
            if (HasTrailingBackslashBeforeCaret(currentText, CommandInputBox.CaretIndex))
            {
                InsertNewlineAtCaret();
                e.Handled = true;
                return;
            }

            e.Handled = true;
            _ = SubmitCommandInputAsync();
        }
    }

    private void OnCommandInputTextInput(object? sender, TextInputEventArgs e)
    {
        if (e.Handled || e.Text is not ("\r" or "\n" or "\r\n"))
            return;
        if (lastObservedKeyModifiers.HasFlag(KeyModifiers.Shift) || lastObservedKeyModifiers.HasFlag(KeyModifiers.Alt))
            return;
        string currentText = CommandInputBox.Text ?? "";
        if (HasTrailingBackslashBeforeCaret(currentText, CommandInputBox.CaretIndex))
            return;

        e.Handled = true;
        _ = SubmitCommandInputAsync();
    }

    private async Task SubmitCommandInputAsync()
    {
        if (isSubmittingCommand)
        {
            if (activeBusyOp is { } busy)
            {
                string busyNotice = StudioCopy.FormatTerminalStatusBusy(
                    busy.PhaseText,
                    busy.ModelId,
                    busy.Clock.Elapsed.TotalSeconds,
                    busy.TimeoutSeconds);
                TerminalStatusText.Text = busyNotice;
                OnStatusReported?.Invoke(new StatusReport(busyNotice));
            }
            return;
        }

        string text = CommandInputBox.Text ?? "";
        if (string.IsNullOrWhiteSpace(text))
        {
            if (pendingByokConsent is { } pendingConsent && ByokConsentCard.IsVisible)
            {
                showingEmptyPromptNotice = false;
                string nudge = StudioCopy.FormatConsentRunNudgeStatus(pendingConsent.Call.ResolvedModelId);
                TerminalStatusText.Text = nudge;
                OnStatusReported?.Invoke(new StatusReport(nudge));
                if (IsVisible)
                {
                    CliScrollViewer.ScrollToEnd();
                    ByokConsentCard.BringIntoView();
                    JumpTailButton.IsVisible = false;
                    ByokConsentSendButton.Focus();
                }
                return;
            }

            showingEmptyPromptNotice = true;
            TerminalStatusText.Text = StudioCopy.TerminalStatusEmptyPrompt;
            OnStatusReported?.Invoke(new StatusReport(StudioCopy.TerminalStatusEmptyPrompt));
            if (IsVisible)
                CommandInputBox.Focus();
            return;
        }

        if (pendingByokConsent is not null)
            await DeclineByokConsentAsync();

        showingEmptyPromptNotice = false;
        isSubmittingCommand = true;
        try
        {
            terminalHistory.RecordSubmitted(text);
            applyingHistoryNavigation = true;
            try
            {
                CommandInputBox.Text = "";
                CommandInputBox.CaretIndex = 0;
            }
            finally
            {
                applyingHistoryNavigation = false;
            }
            HideSlashPalette();
            UpdatePromptChrome();

            var outcome = await ExecuteCommandAsync(text);
            if (!outcome.Succeeded && string.IsNullOrEmpty(CommandInputBox.Text))
            {
                applyingHistoryNavigation = true;
                try
                {
                    CommandInputBox.Text = text;
                    CommandInputBox.SelectionStart = text.Length;
                    CommandInputBox.SelectionEnd = text.Length;
                    CommandInputBox.CaretIndex = text.Length;
                }
                finally
                {
                    applyingHistoryNavigation = false;
                }
                UpdatePromptChrome();
            }

            if (IsVisible)
            {
                if (ByokConsentCard.IsVisible)
                {
                    CliScrollViewer.ScrollToEnd();
                    ByokConsentCard.BringIntoView();
                    JumpTailButton.IsVisible = false;
                    ByokConsentSendButton.Focus();
                }
                else
                {
                    ScrollToTailAndFocus();
                }
            }
        }
        finally
        {
            isSubmittingCommand = false;
        }
    }

    private void UpdateSlashPalette(string? input)
    {
        string fullText = input ?? "";
        var (lineStart, lineEnd) = GetActiveLineSpan(fullText, CommandInputBox.CaretIndex);
        string activeLine = fullText[lineStart..lineEnd];
        string trimmedStart = activeLine.TrimStart();
        if (!trimmedStart.StartsWith('/'))
        {
            HideSlashPalette();
            return;
        }

        bool hasSpace = trimmedStart.Contains(' ');
        StudioSlashPaletteItem[] matches = hasSpace
            ? SlashCatalog
                .Where(item => item.Verb.Contains(' ') &&
                               item.Verb.StartsWith(trimmedStart, StringComparison.OrdinalIgnoreCase))
                .ToArray()
            : SlashCatalog
                .Where(item => !item.Verb.Contains(' ') &&
                               item.Verb.StartsWith(trimmedStart, StringComparison.OrdinalIgnoreCase))
                .ToArray();

        if (matches.Length == 0)
        {
            HideSlashPalette();
            return;
        }

        activePaletteMatches = matches;
        selectedPaletteIndex = 0;
        paletteNavigatedByUser = false;

        SlashPaletteItems.Children.Clear();
        for (int i = 0; i < matches.Length; i++)
        {
            var item = matches[i];
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var verb = new TextBlock { Text = item.Verb, Classes = { "pnl-head", "cli-palette-verb" } };
            Grid.SetColumn(verb, 0);

            var desc = new TextBlock { Text = "  " + item.Summary, Classes = { "pnl-note" }, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(desc, 1);

            row.Children.Add(verb);
            row.Children.Add(desc);

            var btn = new Button
            {
                Content = row,
                Classes = { "cli-term-action" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            if (i == 0) btn.Classes.Add("selected");
            Describe(btn, $"{item.Verb} · {item.Summary} (Enter after selecting)");
            var captured = item;
            btn.Click += (_, _) => CompleteActiveLineFromPalette(captured);
            SlashPaletteItems.Children.Add(btn);
        }

        SlashPalettePopup.IsVisible = true;
        SlashPalettePopup.BringIntoView();
    }

    private void HighlightSelectedPaletteRow()
    {
        for (int i = 0; i < SlashPaletteItems.Children.Count; i++)
        {
            if (SlashPaletteItems.Children[i] is Button btn)
                btn.Classes.Set("selected", i == selectedPaletteIndex);
        }
        // FR-168: the active option is scrolled into the palette's own view; focus stays in the editor.
        if (selectedPaletteIndex >= 0 && selectedPaletteIndex < SlashPaletteItems.Children.Count)
            SlashPaletteItems.Children[selectedPaletteIndex].BringIntoView();
    }

    /// <summary>FR-168, internal for the harness: the palette option the keyboard has highlighted.</summary>
    internal int SelectedPaletteIndex => selectedPaletteIndex;

    private void CompleteActiveLineFromPalette(StudioSlashPaletteItem item)
    {
        string fullText = CommandInputBox.Text ?? "";
        var (lineStart, lineEnd) = GetActiveLineSpan(fullText, CommandInputBox.CaretIndex);
        string updated = string.Concat(fullText.AsSpan(0, lineStart), item.Usage, fullText.AsSpan(lineEnd));
        int nextCaret = lineStart + item.Usage.Length;
        CommandInputBox.Text = updated;
        CommandInputBox.SelectionStart = nextCaret;
        CommandInputBox.SelectionEnd = nextCaret;
        CommandInputBox.CaretIndex = nextCaret;
        HideSlashPalette();
        UpdatePromptChrome();
        CommandInputBox.Focus();
    }

    private void HideSlashPalette()
    {
        SlashPalettePopup.IsVisible = false;
        activePaletteMatches = [];
        selectedPaletteIndex = 0;
        paletteNavigatedByUser = false;
    }

    internal void AppendStreamEntry(
        string kind,
        string commandOrPrompt,
        string summary,
        string? hashOrDelta = null,
        bool canUndo = false,
        string? repairCommand = null,
        string? repairLabel = null,
        bool showConfigureAssistant = false,
        StudioEditExecutionPlan? offlineEditPlan = null,
        string? answeredQuestionId = null,
        IReadOnlyList<string>? answeredSimSlots = null)
    {
        var entry = new StudioStreamEntry(
            Guid.NewGuid().ToString("D"),
            kind,
            commandOrPrompt,
            readingIsDue ? summary + ReadingInReply() : summary,
            hashOrDelta,
            canUndo,
            repairCommand,
            repairLabel,
            showConfigureAssistant,
            offlineEditPlan,
            answeredQuestionId,
            answeredSimSlots);
        streamEntries.Add(entry);
        EmptyWelcomeCard.IsVisible = false;
        RebuildStreamLog(appendedOne: true);
    }

    /// <summary>Entries rendered in <c>StreamItemsPanel</c>, in order: the stream appends (STU-STREAM) and rebuilds only when an earlier entry changed.</summary>
    private readonly List<StudioStreamEntry> renderedEntries = [];

    /// <summary>FR-169, measured: entry-identity checks the render made, so a known append is proved to check O(1), not the whole prefix.</summary>
    internal long StreamPrefixChecks { get; private set; }

    /// <summary>FR-169: the one Undo shown, on the newest undoable turn; an older turn's Undo would run the same global step.</summary>
    private Button? activeUndoButton;

    /// <summary>
    /// Renders what is new in the stream. <paramref name="appendedOne"/> says the caller added exactly one entry at the end, so only the
    /// previous tail is checked; any other caller checks the whole prefix and rebuilds when an earlier entry changed.
    /// </summary>
    private void RebuildStreamLog(bool appendedOne = false)
    {
        int rendered = renderedEntries.Count;
        bool prefix = rendered <= streamEntries.Count && StreamItemsPanel.Children.Count == rendered;
        if (prefix && appendedOne && rendered == streamEntries.Count - 1)
        {
            StreamPrefixChecks++;
            prefix = rendered == 0 || ReferenceEquals(renderedEntries[rendered - 1], streamEntries[rendered - 1]);
        }
        else
        {
            for (int i = 0; prefix && i < rendered; i++)
            {
                StreamPrefixChecks++;
                prefix = ReferenceEquals(renderedEntries[i], streamEntries[i]);
            }
        }
        if (!prefix)
        {
            StreamItemsPanel.Children.Clear();
            renderedEntries.Clear();
            activeUndoButton = null;
        }
        // Tail lock: a stream read at its tail follows new entries; a designer who scrolled up keeps the place (Jump to active prompt shows).
        double maxOffset = Math.Max(0.0, CliScrollViewer.Extent.Height - CliScrollViewer.Viewport.Height);
        bool atTail = maxOffset - CliScrollViewer.Offset.Y <= TailFollowSlack;
        bool appended = renderedEntries.Count < streamEntries.Count;
        // Only the entries being rendered can take the Undo from the one already shown, so the search stops at the rendered tail.
        int newestUndoable = -1;
        for (int i = streamEntries.Count - 1; i >= renderedEntries.Count && newestUndoable < 0; i--)
            if (streamEntries[i].CanUndo) newestUndoable = i;
        for (int i = renderedEntries.Count; i < streamEntries.Count; i++)
        {
            StreamItemsPanel.Children.Add(BuildStreamBlock(streamEntries[i], i == newestUndoable));
            renderedEntries.Add(streamEntries[i]);
        }
        if (appended && atTail && IsVisible)
            Dispatcher.UIThread.Post(CliScrollViewer.ScrollToEnd, DispatcherPriority.Background);
    }

    /// <summary>FR-169, internal for the harness: how many Undo buttons the stream shows, and the entry the one shown belongs to.</summary>
    internal (int Count, string? EntryId) StreamUndoButtons()
    {
        int count = 0;
        foreach (var block in StreamItemsPanel.Children)
            count += Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(block).OfType<Button>().Count(b => b.Classes.Contains("stream-undo"));
        return (count, activeUndoButton?.Tag as string);
    }

    private StackPanel BuildStreamBlock(StudioStreamEntry entry, bool newestUndoable)
    {
        {
            var block = new StackPanel();
            block.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

            // User prompt / command line with rN ❯ prefix and preserved multi-line newlines.
            var promptGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            string revTag = entry.HashOrDelta is { Length: > 0 } hd && hd.StartsWith('r')
                ? hd.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]
                : (controller?.Inspection is not null ? $"r{Math.Max(1, controller.CurrentRevisionOrdinal)}" : "new");
            var glyph = new TextBlock { Text = $"{revTag} \u276F", Classes = { "cli-prompt-prefix" } };
            glyph.Bind(TextBlock.MarginProperty, this.GetResourceObservable("GlyphGap"));
            Grid.SetColumn(glyph, 0);

            var cmdText = new SelectableTextBlock { Text = entry.CommandOrPrompt, Classes = { "pnl-head", "studio-transcript" }, TextWrapping = TextWrapping.Wrap };
            cmdText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
            Grid.SetColumn(cmdText, 1);

            promptGrid.Children.Add(glyph);
            promptGrid.Children.Add(cmdText);
            block.Children.Add(promptGrid);

            // 1-line deterministic receipt + hash/delta + quiet inline Undo / Repair actions (0 horizontal rules).
            var receiptGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var receiptStack = new StackPanel();
            receiptStack.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

            var summaryText = new SelectableTextBlock
            {
                Text = "\u25B8 " + entry.Summary,
                Classes = { "pnl-note", "studio-transcript", "studio-receipt-summary" },
                TextWrapping = TextWrapping.Wrap
            };
            if (entry.Kind == "refusal")
                summaryText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("WarningBrush"));
            receiptStack.Children.Add(summaryText);

            if (!string.IsNullOrWhiteSpace(entry.HashOrDelta))
            {
                var hashText = new SelectableTextBlock { Text = entry.HashOrDelta, Classes = { "caption", "studio-transcript" } };
                hashText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
                receiptStack.Children.Add(hashText);
            }

            // Ruling 359: the receipt is shown whole and selectable; nothing over it takes the pointer.
            var receipt = new Border { Child = receiptStack, Classes = { "studio-receipt" }, Tag = entry.EntryId };
            AutomationProperties.SetName(receipt, entry.Summary);
            Grid.SetColumn(receipt, 0);
            receiptGrid.Children.Add(receipt);
            receiptGrid.Classes.Add("studio-receipt-row");

            var actionStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            actionStack.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

            if (entry.CanUndo && newestUndoable)
            {
                // FR-169: the newest undoable turn takes the one Undo; the turn that had it keeps its receipt and loses the button.
                if (activeUndoButton?.Parent is Panel previous) previous.Children.Remove(activeUndoButton);
                var undoBtn = new Button { Content = "Undo", Classes = { "cli-term-action", "stream-undo" }, Tag = entry.EntryId };
                Describe(undoBtn, "Revert the latest geometry change (Ctrl+Z)");
                AutomationProperties.SetName(undoBtn, "Undo geometry change");
                undoBtn.Click += (_, _) => ExecuteUndo();
                actionStack.Children.Add(undoBtn);
                activeUndoButton = undoBtn;
            }

            if (!string.IsNullOrWhiteSpace(entry.RepairCommand))
            {
                var repairBtn = new Button { Content = entry.RepairLabel ?? "Apply repair", Classes = { "cli-term-action" } };
                Describe(repairBtn, "Apply the suggested repair to this request");
                string repairCommand = entry.RepairCommand;
                var editPlan = entry.OfflineEditPlan;
                repairBtn.Click += async (_, _) =>
                {
                    if (editPlan is not null)
                        await ExecuteOfflineEditPlanChipAsync(editPlan);
                    else
                        await ExecuteUiSecondaryCommandAsync(repairCommand);
                };
                actionStack.Children.Add(repairBtn);
            }

            if (entry.AnsweredQuestionId is { } answeredId)
            {
                var reviseBtn = new Button { Content = StudioCopy.ReviseAction, Classes = { "cli-term-action" } };
                Describe(reviseBtn, "Return to this answer and revise it");
                AutomationProperties.SetName(reviseBtn, StudioCopy.ReviseCommand(entry.CommandOrPrompt));
                string answered = entry.CommandOrPrompt;
                reviseBtn.Click += (_, _) => ReviseAnswer(answeredId, answered);
                actionStack.Children.Add(reviseBtn);
            }
            else if (entry.AnsweredSimSlots is { Count: > 0 } simSlots)
            {
                var reviseBtn = new Button { Content = StudioCopy.ReviseAction, Classes = { "cli-term-action" } };
                Describe(reviseBtn, "Return to this answer and revise it");
                AutomationProperties.SetName(reviseBtn, StudioCopy.ReviseCommand(entry.CommandOrPrompt));
                string answered = entry.CommandOrPrompt;
                reviseBtn.Click += (_, _) => ReviseSimAnswer(simSlots, answered);
                actionStack.Children.Add(reviseBtn);
            }

            if (entry.ShowConfigureAssistant)
            {
                var cfgBtn = new Button { Content = "Configure assistant", Classes = { "cli-term-action" } };
                Describe(cfgBtn, "Choose an assistant provider and model");
                AutomationProperties.SetName(cfgBtn, "Configure assistant model and key");
                cfgBtn.Click += (_, _) => OnConfigureAssistant?.Invoke();
                actionStack.Children.Add(cfgBtn);
            }

            Grid.SetColumn(actionStack, 1);
            receiptGrid.Children.Add(actionStack);
            block.Children.Add(receiptGrid);
            AppendFollowUps(block, entry);

            return block;
        }
    }

    private async Task SubmitStage1OtherInputAsync()
    {
        string raw = (Stage1OtherInputBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;
        var outcome = await ExecuteUiSecondaryCommandAsync(raw);
        if (outcome.Succeeded)
            Stage1OtherInputBox.Text = "";
    }

    private async Task SubmitEditGrillOtherInputAsync()
    {
        string raw = (EditGrillOtherInputBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;
        var outcome = await ExecuteUiSecondaryCommandAsync(raw);
        if (outcome.Succeeded)
            EditGrillOtherInputBox.Text = "";
    }

    private void ResetFlowPresetToCustom()
    {
        ActiveFlowVisualizationPreset = FlowVisualizationPreset.Custom;
        SyncFlowPresetChips();
    }

    private void SyncFlowPresetChips()
    {
        syncingControls = true;
        try
        {
            FlowPresetVelocityForcesChip.IsChecked = ActiveFlowVisualizationPreset == FlowVisualizationPreset.VelocityVectorsAndForces;
            FlowPresetPressureSepChip.IsChecked = ActiveFlowVisualizationPreset == FlowVisualizationPreset.SurfacePressureAndSeparation;
            FlowPresetStreamlinesSliceChip.IsChecked = ActiveFlowVisualizationPreset == FlowVisualizationPreset.StreamlinesAndSpanwiseSlices;
            FlowPresetTipVorticesChip.IsChecked = ActiveFlowVisualizationPreset == FlowVisualizationPreset.WingtipVortices;
            FlowPresetCavitationChip.IsChecked = ActiveFlowVisualizationPreset == FlowVisualizationPreset.Cavitation;
        }
        finally
        {
            syncingControls = false;
        }
    }

    private void ToggleFlowPresetChip(FlowVisualizationPreset preset, ToggleButton chip)
    {
        if (syncingControls) return;
        bool activate = chip.IsChecked == true && ActiveFlowVisualizationPreset != preset;
        if (!activate && ActiveFlowVisualizationPreset == preset)
        {
            ApplyFlowVisualizationPreset(FlowVisualizationPreset.Custom);
            return;
        }
        ApplyFlowVisualizationPreset(preset);
    }

    public void ApplyFlowVisualizationPreset(FlowVisualizationPreset preset)
    {
        ActiveFlowVisualizationPreset = preset;
        SyncFlowPresetChips();

        switch (preset)
        {
            case FlowVisualizationPreset.VelocityVectorsAndForces:
                ApplyFieldModeSelection(StudioFlowFieldMode.SurfaceCp, showSurface: true);
                SetFlowOverlayStates(streamlines: false, tipVortex: false, slicePlane: false);
                break;
            case FlowVisualizationPreset.SurfacePressureAndSeparation:
                ApplyFieldModeSelection(StudioFlowFieldMode.SurfaceCp, showSurface: true);
                SetFlowOverlayStates(streamlines: false, tipVortex: false, slicePlane: false);
                break;
            case FlowVisualizationPreset.StreamlinesAndSpanwiseSlices:
                ApplyFieldModeSelection(StudioFlowFieldMode.SurfaceCp, showSurface: true);
                SetFlowOverlayStates(streamlines: true, tipVortex: false, slicePlane: true);
                break;
            case FlowVisualizationPreset.WingtipVortices:
                ApplyFieldModeSelection(StudioFlowFieldMode.SurfaceCp, showSurface: true);
                SetFlowOverlayStates(streamlines: false, tipVortex: true, slicePlane: false);
                break;
            case FlowVisualizationPreset.Cavitation:
                ApplyFieldModeSelection(StudioFlowFieldMode.CavitationVCrit, showSurface: true);
                SetFlowOverlayStates(streamlines: false, tipVortex: false, slicePlane: false);
                break;
            default:
                ApplyFieldModeSelection(StudioFlowFieldMode.SurfaceCp, showSurface: true);
                SetFlowOverlayStates(streamlines: true, tipVortex: true, slicePlane: true);
                break;
        }

        FlowViewport.SelectVisualizationPreset(preset);
        SyncSlice2DModeFromPreset(preset);
        RefreshSlice2DIfVisible(FlowViewport.SliceEta);

        if (preset != FlowVisualizationPreset.Custom)
        {
            suppressedLocalPreviewSurfaceHash = null;
            RefreshLocalFlowPreview();
        }
    }

    private void SetFlowOverlayStates(bool streamlines, bool tipVortex, bool slicePlane)
    {
        syncingControls = true;
        try
        {
            LayerStreamlinesToggle.IsChecked = streamlines;
            LayerTipVortexToggle.IsChecked = tipVortex;
        }
        finally
        {
            syncingControls = false;
        }
        FlowViewport.ShowStreamlines = streamlines;
        FlowViewport.ShowTipVortex = tipVortex;
        FlowViewport.ShowSlicePlane = slicePlane;
    }

    private void RefreshLocalFlowPreview()
    {
        if (controller?.Inspection is not { } inspection)
        {
            if (FlowViewport.Bundle is { IsLocalSynthesis: true })
            {
                FlowViewport.Bundle = null;
                FlowViewport.IsFlowStale = false;
            }
            return;
        }

        if (IsSolveRunning || confirmingSolve || IsLiveRunActive || IsLiveGpuActive || restoreFlowInFlight || reviewSurface is not null)
            return;

        if (latestFlowBundle is not null || FlowViewport.Bundle is { IsLocalSynthesis: false })
            return;

        string currentSurfaceHash = inspection.Authored.Binding.SurfaceHash ?? "";
        if (string.IsNullOrEmpty(currentSurfaceHash))
            return;

        if (string.Equals(suppressedLocalPreviewSurfaceHash, currentSurfaceHash, StringComparison.Ordinal))
            return;

        if (FlowViewport.Bundle is { IsLocalSynthesis: true } existing &&
            string.Equals(existing.Provenance.SurfaceHash, currentSurfaceHash, StringComparison.Ordinal))
            return;

        try
        {
            var snapshot = controller.ActiveSession.Snapshot();
            if (snapshot.Source is not { Length: > 0 } || string.IsNullOrEmpty(snapshot.SurfaceHash))
                return;

            double speedKn = 16.0;
            double alphaDeg = 3.5;
            double? loadN = null;
            double depthM = 0.45;

            if (StandingWingBrief is { } wb)
            {
                if (wb.OperatingTargets.Count > 0)
                    speedKn = wb.OperatingTargets[wb.OperatingTargets.Count / 2].SpeedKn;
                loadN = wb.LoadN;
                depthM = wb.DepthM;
            }
            else if (latestLocalEval is { } local &&
                     string.Equals(local.SurfaceHash, snapshot.SurfaceHash, StringComparison.Ordinal))
            {
                speedKn = local.SpeedMps / DisciplinePresets.KnotsToMps;
                alphaDeg = local.AlphaDeg;
            }

            FlowViewport.Bundle = LocalFlowBundleSynthesizer.Synthesize(
                snapshot.Source,
                snapshot.AcceptedId,
                snapshot.SurfaceHash,
                speedKnots: speedKn,
                alphaDeg: alphaDeg,
                targetLoadNewtons: loadN,
                depthRefMeters: depthM);
            FlowViewport.IsFlowStale = false;
        }
        catch (Exception ex) when (ex is ContractError or ArgumentException or InvalidOperationException)
        {
            // Keep CandidateSurface 3D mesh fallback when transient geometry cannot be synthesized.
        }
    }

    private void RefreshAllSurfaces()
    {
        RefreshLocalFlowPreview();
        RefreshPerformanceCurve();
        var shownProof = ShownProof();
        ProofSummaryText.Text = shownProof?.Headline ?? "0 of 5 proof gates settled";
        ShowProofTip(shownProof);
        RefreshSetupStaleBand(shownProof);
        UpdatePromptChrome();
        UpdateCameraPresetButtons(FlowViewport.CameraPreset);
        UpdateSliceCardReadout(FlowViewport.SliceEta);
        if (Stage1GrillCard.IsVisible) RefreshStage1GrillCard();
        if (Stage2GrillCard.IsVisible) RefreshStage2GrillCard();
        if (EditGrillCard.IsVisible) RefreshEditGrillCard();
        if (ActiveRightSurface == StudioRightSurface.Table) RefreshTableSurface();
        if (ActiveRightSurface == StudioRightSurface.Verdict) RefreshVerdictSurface();
    }

    private void RefreshEditGrillCard()
    {
        if (activeEditGrill?.ActiveQuestion is not { } q)
        {
            EditGrillCard.IsVisible = false;
            return;
        }

        EditGrillHeaderText.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"REFINEMENT CLARIFICATION · QUESTION {q.QuestionOrdinal} OF {q.TotalQuestions}");
        EditGrillQuestionText.Text = SanitizeUserText(q.Prompt);
        EditGrillHintText.Text = SanitizeUserText(q.CustomHint);

        EditGrillOptionsPanel.Children.Clear();
        foreach (var opt in q.Options)
        {
            int num = opt.Number;
            var btn = new Button
            {
                Content = $"[{num}] {SanitizeUserText(opt.Label)}",
                Classes = { "cli-term-action" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            Describe(btn, $"Enter {num} to choose {SanitizeUserText(opt.Label)}");
            btn.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync(num.ToString(CultureInfo.InvariantCulture));
            EditGrillOptionsPanel.Children.Add(btn);
        }

        var otherBtn = new Button
        {
            Name = "EditGrillOtherOptionButton",
            Content = "[Other] Enter custom geometry or target change…",
            Classes = { "cli-term-action" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left
        };
        Describe(otherBtn, "Reveal input to enter a custom geometry value or target change");
        otherBtn.Click += (_, _) =>
        {
            EditGrillOtherInputRow.IsVisible = true;
            Dispatcher.UIThread.Post(() => EditGrillOtherInputBox.Focus(), DispatcherPriority.Input);
        };
        EditGrillOptionsPanel.Children.Add(otherBtn);
    }

    private void UpdateCameraPresetButtons(StudioCameraPreset active)
    {
        (Button Btn, StudioCameraPreset Preset)[] pairs =
        [
            (CameraIsoButton, StudioCameraPreset.Iso),
            (CameraTopButton, StudioCameraPreset.Top),
            (CameraSideButton, StudioCameraPreset.Side),
            (CameraFrontButton, StudioCameraPreset.Front),
            (CameraBackButton, StudioCameraPreset.Back)
        ];
        bool isFreeOrbit = FlowViewport.Camera.IsFreeOrbit;
        foreach (var (btn, preset) in pairs)
        {
            btn.Classes.Set("primary", !isFreeOrbit && preset == active);
        }
    }

    /// <summary>
    /// Confirms the active setup and starts its run: the plan is made and refused before anything is recorded, the setup is stamped
    /// confirmed (P3), and the points then solve one after another (<see cref="SolvePlanAsync"/>). Without a solver the setup stays
    /// confirmed and the answer says what to do; nothing here claims a run that did not start.
    /// </summary>
    /// <param name="squaredTip">What the person agreed to: the wing and the distance that the button named, or by <c>/solve confirm --squared-tip</c> (Ruling 436).</param>
    public async Task<StudioCommandOutcome> ConfirmSimReqSetupAsync(SquaredTipConsent? squaredTip = null)
    {
        if (IsSolveRunning || confirmingSolve || controller is { CfdRunInProgress: true })
            return FailSimReqConfirm(IsSolveRunning || confirmingSolve ? StudioCopy.SolveAlreadyRunning : StudioCopy.SolveRunningElsewhere, "STU-SOLVE-BUSY");
        if (controller?.Inspection is null)
            return FailSimReqConfirm("Open or seed a foil before confirming simulation setup.", "DOC-EMPTY");
        if (activeSimReqStep?.Document is not { } doc)
            return FailSimReqConfirm("Complete simulation setup questions before confirming.", "STU-SIMREQ-INCOMPLETE");
        confirmingSolve = true;
        try
        {
            var measure = controller.MeasureTipAsync();
            if (!measure.IsCompleted) OnStatusReported?.Invoke(new StatusReport(WingShapeCopy.Measuring));
            await measure;
        }
        finally { confirmingSolve = false; }
        if (controller.Inspection?.Authored.Binding.SurfaceHash is { } surface && WingShapeRule.SolveRefusal(surface, controller.TipShape, squaredTip) is { } unasked)
        {
            NameStage2Confirm();
            return FailSimReqConfirm(unasked, WingShapeRule.RefusalCode);
        }
        if (pendingSweep is { } sweep && PendingSweepBound(sweep)) return await ConfirmSweepAsync(doc, sweep, squaredTip);
        pendingSweep = null; // FR-162: a sweep asked on another surface or setup never rides on this confirm.

        var sw = Stopwatch.StartNew();
        var open = controller.ActiveSession;
        bool experiment = activeSimReqStep.Draft.Experiment;
        StudioSolvePlan plan;
        CfdSubstrateChoice choice;
        string? simReqId = null;
        confirmingSolve = true;
        try
        {
            // FR-089: a held load finds its angle with the lattice, about a second per point, so the plan is made off the window's thread.
            plan = await Task.Run(() => StudioSolvePlan.From(open, doc, experiment));
            if (!ReferenceEquals(open, controller.ActiveSession))
                return FailSimReqConfirm(StudioCopy.SolveFoilChanged, StudioSolvePlan.ChangedCode);
            simReqId = PersistSimReqVersion(doc, confirmed: true);
            choice = controller.CfdSubstrateFactory.Create();
        }
        catch (ContractError ex) { return FailSimReqConfirm(ex.Reason ?? ex.Message, ex.Code); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return FailSimReqConfirm(ex.Message, "STU-SOLVE-START"); }
        finally { confirmingSolve = false; }
        if (!choice.Qualified)
        {
            SetUxState(StateAfterRun());
            return FailSimReqConfirm(RunCopy.Refusal(choice.Refusal!.Value), "STU-SOLVER-UNAVAILABLE");
        }

        string receipt = StudioCopy.SolveStarted(plan, DateTime.Now);
        // Ruling 333 D6: the start of a run trimmed earlier runs, and the stream states it (the size freed, and what stays).
        if (choice.RetentionNote is { Length: > 0 } freed) AppendStreamEntry("retention", "/solve confirm", freed);
        AppendStreamEntry("sim-confirm", "/solve confirm", receipt);
        // The proof of an earlier setup's run does not carry over to this one.
        PersistTurnToEnvelope("sim-confirm", "/solve confirm", receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false, plan, null,
            [SolveGate(plan, StudioProofGateIds.P4, StudioProofStatus.Unstarted, StudioCopy.SolveGatePending), SolveGate(plan, StudioProofGateIds.P5, StudioProofStatus.Unstarted, StudioCopy.SolveGatePending)]);
        RecordDecision("solve.confirm", "started", "/solve confirm", receipt, sw.Elapsed.TotalMilliseconds);
        if (IsLiveGpuActive)
            StopLiveGpuFlow(restoreStaticPreview: false);
        BeginSidePaneRun();
        ActiveSolve = SolvePlanAsync(plan, choice.Substrate!, simReqId, squaredTip);
        RefreshAllSurfaces();
        OnStatusReported?.Invoke(new StatusReport(receipt));
        var outcome = new StudioCommandOutcome(true, false, "solve-confirm", receipt, AcceptedId: plan.AcceptedId, SurfaceHash: plan.SurfaceHash);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private CancellationTokenSource? solveCts;

    /// <summary>A confirm is making its plan off the window's thread: a second confirm meanwhile is refused as busy.</summary>
    private bool confirmingSolve;

    /// <summary>The foil whose stored flow was looked for when it opened.</summary>
    private AuthoringSession? flowRestoredFor;

    /// <summary>A run this Studio started has not ended.</summary>
    public bool IsSolveRunning => solveCts is not null;

    /// <summary>The started run's points, done when the last one has ended and its result is shown. It never faults.</summary>
    public Task ActiveSolve { get; private set; } = Task.CompletedTask;

    /// <summary>Cancels the run itself, not only its monitor; the run records that it was cancelled. False: nothing runs.</summary>
    private bool StopSolve()
    {
        if (solveCts is null) return false;
        solveCts.Cancel();
        return true;
    }

    /// <summary>One point of a solved plan: its run, whether it converged, and its flow (null when none was read).</summary>
    private sealed record SolvedPoint(int Index, string Label, string RunId, bool Converged, FlowArtifactBundle? Flow);

    /// <summary>Ruling 336 (7): on reopening, which point is shown and how many others of its setup have results not shown.</summary>
    private string? shownPointNote;

    /// <summary>The ended points of this foil's last plan, in order: the point picker shows each (item 7).</summary>
    private IReadOnlyList<SolvedPoint> solvedPoints = [];

    /// <summary>A point while it solves: what its strip says, its live monitor, and the flow shown before it.</summary>
    private sealed class PointRun(string label, FlowArtifactBundle? flowBefore)
    {
        public string Label { get; } = label;
        public FlowArtifactBundle? FlowBefore { get; } = flowBefore;
        public Stopwatch Clock { get; } = Stopwatch.StartNew();
        public Task Monitor { get; set; } = Task.CompletedTask;
        public string? CaseDirectory { get; set; }
        public bool Ended { get; set; }
        public IProgress<StudioPointProgress>? Progress { get; set; }
    }

    /// <summary>Solves the plan's points in order on this computer's solver, through the runner the command line uses too, and shows each
    /// while it solves. A stop, another foil or a point that could not start ends the plan.</summary>
    private async Task SolvePlanAsync(StudioSolvePlan plan, ICfdRunSubstrate substrate, string? simReqId, SquaredTipConsent? squaredTip)
    {
        using var stop = new CancellationTokenSource();
        solveCts = stop;
        var solved = new List<SolvedPoint>();
        var open = controller!.ActiveSession;
        int stops = controller.CfdRunStops;
        PointRun? current = null;
        solvedPoints = [];
        shownPointNote = null;
        ShowSolvedPoints();
        try
        {
            await StudioPlanRunner.RunAsync(plan,
                (build, progress, ct) => controller.RunCfdCaseAsync(substrate, build, null, progress, ct, squaredTip: squaredTip),
                index => (current = StartPoint(plan, index, stop.Token)).Progress,
                async result => await EndPointAsync(plan, result, current!, open, solved, simReqId) && !stop.IsCancellationRequested && stops == controller.CfdRunStops,
                stop.Token);
        }
        finally
        {
            solveCts = null;
            SetUxState(UxState == StudioUxState.Running ? StateAfterRun() : UxState);
            RebuildNarrative();
            RefreshAllSurfaces();
        }
    }

    private PointRun StartPoint(StudioSolvePlan plan, int index, CancellationToken stopped)
    {
        var point = new PointRun(StudioCopy.SolvePoint(plan, index), latestFlowBundle);
        if (FlowViewport.Bundle is { IsLocalSynthesis: true })
            FlowViewport.Bundle = latestFlowBundle;
        RunIterationText.Text = point.Label;
        RunResidualsText.Text = RunAeroTrendText.Text = RunYPlusText.Text = "";
        LiveCurves.Reset();
        LiveCurvesPointText.Text = point.Label;
        LiveCurvesPointText.IsVisible = true;
        ShowLiveCurves();
        // A later point does not take the screen from what is being typed.
        if (index == 0 || UxState == StudioUxState.Complete) SetUxState(StudioUxState.Running);
        // Posted to this thread. The monitor starts with the first iteration, so the strip says what the run does before there is one.
        point.Progress = new Progress<StudioPointProgress>(heard =>
        {
            if (point.Ended) return;
            var now = heard.Now;
            point.CaseDirectory = now.CaseDirectory ?? point.CaseDirectory;
            // FR-171: solver iterations have ended. Keep the last curves and let only sampling advance the strip.
            if (now.SamplingText is { } sampling)
            {
                samplingVelocity = true;
                liveStreamCts?.Cancel();
                RunIterationText.Text = point.Label + " · " + sampling;
                return;
            }
            if (samplingVelocity) return;
            if (now.Iteration is null && !IsLiveRunActive)
                RunIterationText.Text = point.Label + " · " + RunCopy.Progress(now, point.Clock.Elapsed);
            else if (point.Monitor.IsCompleted && point.CaseDirectory is { } dir && heard.Model is { } model)
                point.Monitor = StartLiveStreamAsync(new StudioStreamOptions(dir) { SnapshotRequest = plan.FlowRequest(model, now.RunId, dir) }, stopped);
        });
        return point;
    }

    /// <summary>Says how a point ended, shows its flow, and records it; true when the next point may start.</summary>
    private async Task<bool> EndPointAsync(StudioSolvePlan plan, StudioPointResult result, PointRun point, AuthoringSession open, List<SolvedPoint> solved,
        string? simReqId)
    {
        point.Ended = true;
        liveStreamCts?.Cancel();
        await point.Monitor.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        samplingVelocity = false;
        // The curves stay live until the run's converged label exists (the mesh gate and the convergence check both passed).
        LiveCurves.Complete(result.Outcome?.ConvergedLabel);

        string receipt, kind = "refusal";
        var report = ReportKind.Error;
        if (result.Outcome is { } outcome)
        {
            receipt = StudioCopy.SolveEnded(point.Label, outcome);
            report = outcome.Run.CurrentState switch { CfdRunState.Completed => ReportKind.Info, CfdRunState.Failed => ReportKind.Error, _ => ReportKind.Warning };
            if (result.Converged)
            {
                kind = "sim-result";
                // FR-171: the forces stand; a failed velocity sample is said once, with its repair, before any flow read error.
                if (outcome.FlowSample is { Succeeded: false } sample) receipt += " " + StudioCopy.SolveSampleFailed(sample.Failure!);
                else if (result.FlowError is { } why) receipt += " " + StudioCopy.SolveFlowNotRead(why);
            }
        }
        else if (result.Stopped) (receipt, report) = (StudioCopy.SolveCancelled(point.Label), ReportKind.Warning);
        else receipt = StudioCopy.SolveFailed(point.Label, result.Error ?? StudioCopy.SolveSeeRunArea);

        // Another foil is open: the run is recorded in its own foil, and nothing of it belongs in this one.
        if (!ReferenceEquals(open, controller!.ActiveSession))
        {
            solved.Clear();
            solveCts?.Cancel();
            return false;
        }
        if (result.Outcome is { } ran && !result.Cancelled)
            solved.Add(new(result.Index, point.Label, ran.Run.RunId, result.Converged, result.Flow));
        if (result.Flow is { } flow)
        {
            suppressedLocalPreviewSurfaceHash = null;
            var typing = UxState is StudioUxState.Grilling or StudioUxState.CfdGrilling ? UxState : (StudioUxState?)null;
            LoadFlowBundle(flow);
            SetRightSurface(StudioRightSurface.Flow3D);
            if (typing is { } asked) SetUxState(asked);
        }
        else
        {
            // The pictures of a run without a result go with it; the flow shown before it is back.
            latestFlowBundle = point.FlowBefore;
            FlowViewport.Bundle = point.FlowBefore;
            FlowViewport.IsFlowStale = StateAfterRun() == StudioUxState.Stale;
            if (point.FlowBefore is null)
                suppressedLocalPreviewSurfaceHash = plan.SurfaceHash;
        }
        solvedPoints = solved.ToArray();
        ShowSolvedPoints();
        // A reason from the solver may hold an internal id; the sentence stays, the reason is in the Run area.
        if (!StudioNarrativeBuilder.IsCopyClean(receipt, out _)) receipt = StudioCopy.SolveFailed(point.Label, StudioCopy.SolveSeeRunArea);
        // Ruling 336: the run's turn keeps the command it ran under, so an experiment stays labelled one wherever the run is read.
        string command = plan.Experiment ? StudioSolvePlan.ExperimentCommand : "/solve";
        AppendStreamEntry(kind, command, receipt, result.RunId?[..8]);
        PersistTurnToEnvelope(kind, command, receipt, point.Clock.Elapsed.TotalMilliseconds, mutatedGeometry: false, plan, result.RunId, SolveGates(plan, solved, WingShapeRule.Flagged(result.Outcome?.Run.ShapeDeviation)), simReqId);
        RecordDecision("solve", kind, command, receipt, point.Clock.Elapsed.TotalMilliseconds, solvedPlan: plan);
        RefreshAllSurfaces();
        OnStatusReported?.Invoke(new StatusReport(receipt, report));
        return solved.Count == result.Index + 1;
    }

    /// <summary>
    /// P4 and P5 once every point has ended: the solve is met only when all of them converged on a mesh that passed, the flow only with it.
    /// One fact per point, so each gate keeps every point's run and flow; they say the same, and the last decides the gate's state.
    /// </summary>
    private static IReadOnlyList<StudioProofGateFact> SolveGates(StudioSolvePlan plan, List<SolvedPoint> solved, bool offTheDesign)
    {
        if (solved.Count != plan.Points.Count) return [];
        bool converged = solved.TrueForAll(p => p.Converged), read = converged && solved.TrueForAll(p => p.Flow is not null);
        return
        [
            .. solved.Select(p => SolveGate(plan, StudioProofGateIds.P4, converged ? StudioProofStatus.Met : StudioProofStatus.Refused, StudioCopy.SolveGate(converged, offTheDesign), p)),
            .. solved.Select(p => SolveGate(plan, StudioProofGateIds.P5, read ? StudioProofStatus.Met : StudioProofStatus.Refused, StudioCopy.FlowGate(read), p)),
        ];
    }

    private static StudioProofGateFact SolveGate(StudioSolvePlan plan, string id, StudioProofStatus status, string summary, SolvedPoint? run = null) =>
        new(Guid.NewGuid().ToString("D"), id, status, DateTimeOffset.UtcNow, summary,
            AcceptedId: plan.AcceptedId, SurfaceHash: plan.SurfaceHash, RunId: run?.RunId, BundleHash: run?.Flow?.ContentHash);

    /// <summary>The point picker: one chip per solved point of a plan of two or more, each showing that point's flow (item 7).</summary>
    private void ShowSolvedPoints()
    {
        ShownPointText.Text = shownPointNote ?? "";
        ShownPointText.IsVisible = shownPointNote is not null;
        SolvedPointsPanel.Children.Clear();
        SolvedPointsPanel.IsVisible = solvedPoints.Count > 1;
        if (solvedPoints.Count < 2) return;
        foreach (var point in solvedPoints)
        {
            var flow = point.Flow;
            var chip = new ToggleButton
            {
                Content = flow is null ? StudioCopy.SolvedPointGapChip(point.Index) : StudioCopy.SolvedPointChip(point.Index),
                Classes = { "viewport-chip" },
                IsEnabled = flow is not null,
                IsChecked = flow is not null && ReferenceEquals(flow, latestFlowBundle),
            };
            string tip = flow is null ? StudioCopy.SolvedPointNoFlow(point.Label) : point.Label + "\n" + StudioProvenanceText.Text(flow.Provenance);
            ToolTip.SetTip(chip, tip);
            AutomationProperties.SetName(chip, point.Label);
            AutomationProperties.SetHelpText(chip, tip);
            chip.Click += (_, _) =>
            {
                if (flow is null) return;
                LoadFlowBundle(flow);
                SetRightSurface(StudioRightSurface.Flow3D);
                ShowSolvedPoints();
            };
            SolvedPointsPanel.Children.Add(chip);
        }
    }

    /// <summary>Opens the clicked hotspot's tip beside its pin, or closes it when the pin is let go.</summary>
    private void ShowHotspotTip(FlowHotspotPin? pin)
    {
        HotspotTipCard.IsVisible = pin is not null;
        if (pin is null) return;
        HotspotTipTitle.Text = pin.Title;
        HotspotTipDetail.Text = pin.Detail;
        HotspotTipStation.Text = StudioCopy.HotspotStation(HotspotStation(pin.Eta));
        HotspotTipCommand.Text = string.IsNullOrWhiteSpace(pin.SuggestedCommand) ? "" : StudioCopy.HotspotStaged(pin.SuggestedCommand);
        HotspotTipCommand.IsVisible = HotspotTipCommand.Text.Length > 0;
        AutomationProperties.SetName(HotspotTipCard, pin.Title);
        var size = FlowViewport.Bounds.Size;
        if (FlowViewport.GetProjectedHotspotCenter(pin.PinId, size) is { } at)
            HotspotTipCard.Margin = new Thickness(Math.Clamp(at.X + 12, 0, Math.Max(0, size.Width - 280)), Math.Clamp(at.Y + 12, 0, Math.Max(0, size.Height - 160)), 0, 0);
    }

    /// <summary>The pin's station as the foil file writes one: <c>at root</c>, <c>at tip</c>, or <c>at &lt;n&gt; %</c> of the half span (<c>FoilSource</c> station grammar).</summary>
    private static string HotspotStation(double eta)
    {
        double at = Math.Abs(eta);
        return at < 5e-4 ? "at root" : at > 1 - 5e-4 ? "at tip" : string.Create(CultureInfo.InvariantCulture, $"at {at * 100:0.#} %");
    }

    /// <summary>The run each picker chip shows, in point order: the solved points of this foil's last plan.</summary>
    public IReadOnlyList<string> SolvedPointRunIds => solvedPoints.Select(p => p.RunId).ToArray();

    /// <summary>
    /// FR-090: a foil that opens shows the flow of its newest converged wing run, read from beside the run, off the window's thread. Nothing
    /// is replaced that is this wing's already, and a run or setup under way keeps the screen.
    /// </summary>
    private async Task RestoreFlowAsync(AuthoringSession open, string surfaceHash)
    {
        var ledger = controller!.ReadCfdLedger();
        if (ledger.Runs.Count == 0) return;
        restoreFlowInFlight = true;
        string runsRoot = controller.FlowRunsRoot;
        FlowArtifactBundle? flow = null;
        IReadOnlyList<SolvedPoint>? studyPoints = null;
        try
        {
            (flow, studyPoints) = await Task.Run(() =>
            {
                var newest = StudioFlowStore.Newest(ledger, surfaceHash, runsRoot);
                return (newest, newest is null ? null : StudyPoints(runsRoot, surfaceHash, newest));
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // the runs folder cannot be read: no flow to show
        finally
        {
            if (ReferenceEquals(open, controller?.ActiveSession))
                restoreFlowInFlight = false;
        }
        if (!ReferenceEquals(open, controller?.ActiveSession) || IsSolveRunning) return;
        if (flow is null || latestFlowBundle?.Provenance.SurfaceHash == surfaceHash)
        {
            if (latestFlowBundle is null) RefreshLocalFlowPreview();
            return;
        }
        var typing = UxState is StudioUxState.Grilling or StudioUxState.CfdGrilling ? UxState : (StudioUxState?)null;
        shownPointNote = ShownPoint(ledger, flow.Provenance.RunId);
        LoadFlowBundle(flow);
        // FR-170: the shown run's study brings its point chips back, gaps kept where they are.
        solvedPoints = studyPoints ?? [];
        ShowSolvedPoints();
        if (typing is { } asked) SetUxState(asked);
    }

    /// <summary>
    /// Names the run shown (speed, trim, run) and counts the other points of its setup whose runs have results: the setup is the one the
    /// shown run's turn names. The chips themselves come back with the study record (Wave 2, item 25).
    /// </summary>
    private string? ShownPoint(CfdLedger ledger, string runId)
    {
        var run = ledger.Runs.Select(s => s.Run).LastOrDefault(r => r.RunId == runId);
        if (run is null) return null;
        var turns = controller!.ActiveSession.ReadStudioSession()?.Turns ?? [];
        var shown = turns.LastOrDefault(t => t.RunId == runId);
        int others = shown?.SimReqId is { } setup
            ? turns.Where(t => t.SimReqId == setup && t.Kind == "sim-result" && t.RunId is not null && t.RunId != runId).Select(t => t.RunId).Distinct().Count()
            : 0;
        bool experiment = shown is not null && StudioRecords.JoinChunks(shown.BodyLines) == StudioSolvePlan.ExperimentCommand;
        return StudioCopy.ShownPoint(run.Op.Speed / DisciplinePresets.KnotsToMps, run.Op.AlphaDeg, runId, others, experiment);
    }

    private StudioCommandOutcome FailSimReqConfirm(string message, string code)
    {
        string clean = SanitizeUserText(message);
        AppendStreamEntry("refusal", "/solve confirm", clean);
        OnStatusReported?.Invoke(new StatusReport(clean, ReportKind.Warning));
        var outcome = new StudioCommandOutcome(false, false, "solve-confirm", clean, RefusalCode: code);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private void ExecuteRedoFromInput()
    {
        if (controller is not { CanRedo: true }) return;
        executingStudioMutation = true;
        try
        {
            controller.Redo();
            lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash;
        }
        finally
        {
            executingStudioMutation = false;
        }
        SyncFromController();
    }

    private void UpdateSliceCardReadout(double eta)
    {
        string sign = eta >= -0.004 ? "+" : "\u2212";
        SliceEtaValueText.Text = string.Create(CultureInfo.InvariantCulture, $"η {sign}{Math.Abs(eta):0.00}");
        RefreshSlice2DIfVisible(eta);

        var slice = ResolveSlice(eta);
        ShowSectionCp(slice);
        if (slice is null)
        {
            if (TryDescribeCandidateStation(eta, out double chordMm, out string profileId, out double? tcPct))
            {
                string tcPart = tcPct is { } tc ? string.Create(CultureInfo.InvariantCulture, $" · t/c {tc:0.0}%") : "";
                SliceMetricsText.Text = latestLocalEval is { } loc
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"Station η {eta:+0.00;-0.00;0.00} · chord {chordMm:0.0} mm{tcPart} · {profileId} · span {loc.SpanMeters * 1000.0:0} mm · Cl {loc.Cl:0.00} · AR {loc.AspectRatio:0.00}")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"Station η {eta:+0.00;-0.00;0.00} · chord {chordMm:0.0} mm{tcPart} · {profileId}");
                return;
            }

            SliceMetricsText.Text = latestLocalEval is { } local
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Local wing: span {local.SpanMeters * 1000.0:0} mm · Cl {local.Cl:0.00} ({StudioOrchestrator.LocalPoint(local)}) · AR {local.AspectRatio:0.00}")
                : "No section slice data loaded.";
            return;
        }

        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Station η {slice.Eta:+0.00;-0.00;0.00} · chord {slice.ChordMeters * 1000.0:0.0} mm · {slice.ProfileId}");
        if (ActiveLiveGpuDisplayBundle() is { } live)
        {
            bool screened = LiveGpuEstimate.Screens(live);
            sb.Append(" · ").Append(LiveGpuEstimate.Screen(screened, slice.MinCp, slice.MinVCritKnots, live.Provenance.DepthRefMeters));
            if (screened) sb.Append(" · ").Append(LiveGpuEstimate.Reversal(true, slice.HasShearReversal));
            SliceMetricsText.Text = sb.ToString();
            return;
        }
        if (slice.MinCp is { } minCp) sb.Append(CultureInfo.InvariantCulture, $" · min Cp {minCp:0.00}");
        if (slice.MinVCritKnots is { } vCrit) sb.Append(CultureInfo.InvariantCulture, $" · Vcrit {KnotText(vCrit)}");
        if (slice.MinCfX is { } cfx) sb.Append(CultureInfo.InvariantCulture, $" · min Cf,x {cfx:0.0000}");
        if (slice.HasShearReversal) sb.Append(" · shear reversal");
        SliceMetricsText.Text = sb.ToString();
    }

    private FlowSectionSlice? ResolveSlice(double eta)
    {
        var activeBundle = ActiveLiveGpuDisplayBundle() ?? ActiveFreshFlowBundle();
        return ResolveSliceFromBundle(activeBundle, eta);
    }

    private FlowSectionSlice? ResolveSliceFromBundle(FlowArtifactBundle? activeBundle, double eta)
    {
        if (activeBundle is null) return null;
        if (activeBundle.SectionSlices.Count > 0)
        {
            var preset = activeBundle.SectionSlices.MinBy(s => Math.Abs(s.Eta - eta));
            if (preset is not null && Math.Abs(preset.Eta - eta) <= 1e-3)
                return preset;
        }
        if (activeBundle.SurfaceSamples.Count > 0)
        {
            try
            {
                return FlowArtifactExtractor.SliceAt(activeBundle, eta, BuildProfileStations());
            }
            catch (ContractError)
            {
                // Fall back to nearest pre-baked slice when samples lack off-root coordinates.
            }
        }
        return activeBundle.SectionSlices.Count > 0
            ? activeBundle.SectionSlices.MinBy(s => Math.Abs(s.Eta - eta))
            : null;
    }

    /// <summary>The live curves take the pane's run part from its empty line once a run has started.</summary>
    private void ShowLiveCurves()
    {
        LiveCurves.IsVisible = true;
        LiveCurvesEmptyText.IsVisible = false;
        ShowSidePaneChartOnArrival(SidePaneChart.RunCurves);
    }

    /// <summary>Another foil: the last foil's run curves go, and the pane says what shows there again.</summary>
    private void ClearLiveCurves()
    {
        ClearSweepCurve();
        LiveCurves.Reset();
        LiveCurves.IsVisible = false;
        LiveCurvesPointText.IsVisible = false;
        LiveCurvesEmptyText.IsVisible = true;
    }

    /// <summary>The local section solver of the flow shown: its flow, and once built, the solver or why there is none.</summary>
    private (string FlowHash, StudioFlowCharts.LocalSectionSolver? Solver, string? Unavailable, bool Built)? sectionSolver;

    /// <summary>The last local curve taken from it, so a refresh at the same slice does not solve the section again.</summary>
    private (string FlowHash, double Eta, PanelResult? Local, string? Unavailable)? sectionLocal;

    /// <summary>
    /// The pressure at the slice beside the flow view (plan item 14, US-7a): the CFD lines of the shown slice and the local lines at the
    /// same station, or the line that says what the plot waits for. It follows every slice change through <see cref="UpdateSliceCardReadout"/>.
    /// </summary>
    private void ShowSectionCp(FlowSectionSlice? slice)
    {
        if (!IsSolveRunning && ActiveLiveGpuDisplayBundle() is { } liveFlow)
        {
            ShowLiveGpuSectionCp(liveFlow, slice);
            return;
        }
        var flow = ActiveFreshFlowBundle();
        string? waiting = latestFlowBundle is null ? SectionCpNoFlow
            : IsSolveRunning ? SectionCpWhileSolving
            : flow is null ? SectionCpStale
            : slice is null ? SectionCpNoSection
            : null;
        SectionCpStateText.Text = waiting ?? "";
        SectionCpStateText.IsVisible = waiting is not null;
        string? fieldNote = StudioFlowViewportControl.FlowFieldCaption(latestFlowBundle);
        FlowFieldNoteText.Text = fieldNote ?? "";
        FlowFieldNoteText.IsVisible = fieldNote is not null;
        if (waiting is not null || flow is null || slice is null)
        {
            SectionCpPlot.Clear();
            ShowPlottedValues();
            return;
        }
        var (local, unavailable) = LocalSectionAt(flow, slice.Eta);
        SectionCpPlot.Show(slice, local, unavailable);
        ShowSidePaneChartOnArrival(SidePaneChart.Pressure);
        ShowPlottedValues();
    }

    /// <summary>The local curve at <paramref name="eta"/> for <paramref name="flow"/>: the first ask starts the solver off the window's thread and says so.</summary>
    private (PanelResult? Local, string? Unavailable) LocalSectionAt(FlowArtifactBundle flow, double eta)
    {
        if (sectionSolver is not { } known || known.FlowHash != flow.ContentHash)
        {
            if (controller is null) return (null, null);   // a flow shown with no foil open: the plot keeps its CFD lines
            byte[] source;
            try { source = controller.ActiveSession.Snapshot().Source; }
            catch (ContractError) { return (null, null); }   // the foil was closed: the plot keeps its CFD lines
            sectionSolver = (flow.ContentHash, null, null, false);
            sectionLocal = null;
            _ = BuildSectionSolverAsync(flow, source);
            return (null, SectionCpLocalWorking);
        }
        if (!known.Built) return (null, SectionCpLocalWorking);
        if (known.Solver is not { } solver) return (null, known.Unavailable);
        if (sectionLocal is { } last && last.FlowHash == flow.ContentHash && last.Eta == eta) return (last.Local, last.Unavailable);
        // A section solve takes about 56 ms alone (measured, StudioMount_SectionCp), over a 33 ms frame: it runs off the window's
        // thread, one at a time, and a slice that moves meanwhile is solved next.
        sectionLocalAsked = (flow.ContentHash, eta);
        if (sectionLocalSolve.IsCompleted) sectionLocalSolve = SolveAskedSectionAsync(solver);
        return (null, SectionCpLocalWorking);
    }

    /// <summary>The station the plot last asked for: the one the running section solve takes next when it differs from the one solved.</summary>
    private (string FlowHash, double Eta)? sectionLocalAsked;

    private Task sectionLocalSolve = Task.CompletedTask;

    /// <summary>
    /// Solves the asked station off the window's thread until the solved one is the asked one, then shows the slice again. Ends when the
    /// slice stops moving (each pass solves the station asked when it started) or another flow's solver replaces this one.
    /// </summary>
    private async Task SolveAskedSectionAsync(StudioFlowCharts.LocalSectionSolver solver)
    {
        while (sectionLocalAsked is { } next && ReferenceEquals(sectionSolver?.Solver, solver) &&
               (sectionLocal is not { } solved || solved.FlowHash != next.FlowHash || solved.Eta != next.Eta))
        {
            var (local, why) = await Task.Run(() => StudioSectionCpPlotView.LocalAt(solver, next.Eta));
            sectionLocal = (next.FlowHash, next.Eta, local, CleanReason(why));
        }
        // Posted, so this solve has ended when the slice is shown again: a station asked by then starts its own.
        Dispatcher.UIThread.Post(() => UpdateSliceCardReadout(FlowViewport.SliceEta));
    }

    /// <summary>Builds the solver for <paramref name="flow"/> and shows the slice again when it is there, unless another flow is shown by then.</summary>
    private async Task BuildSectionSolverAsync(FlowArtifactBundle flow, byte[] source)
    {
        (StudioFlowCharts.LocalSectionSolver? Solver, string? Unavailable) built;
        // Any failure ends in the plot's own "could not be computed" line: the plot never stays on "being worked out".
        try { built = await SectionSolverFactory(source, flow.Provenance); }
        catch (Exception ex) when (ex is ContractError or ArgumentException or InvalidOperationException) { built = (null, null); }
        if (sectionSolver?.FlowHash != flow.ContentHash) return;
        sectionSolver = (flow.ContentHash, built.Solver, CleanReason(built.Unavailable), true);
        UpdateSliceCardReadout(FlowViewport.SliceEta);
    }

    /// <summary>A solver's reason as UI copy, or null (the plot then says the curve could not be computed) when it holds an internal id.</summary>
    private static string? CleanReason(string? reason) =>
        reason is not null && StudioNarrativeBuilder.IsCopyClean(reason, out _) ? reason : null;

    private IReadOnlyList<FlowProfileStation> BuildProfileStations()
    {
        if (controller?.Inspection?.Authored.Assignments is { Count: > 0 } assignments)
            return assignments.Select(a => new FlowProfileStation(Math.Abs(a.Eta), a.ProfileName)).ToArray();
        if (latestFlowBundle is { SectionSlices.Count: > 0 })
            return latestFlowBundle.SectionSlices
                .GroupBy(s => Math.Round(Math.Abs(s.Eta), 4))
                .Select(g => new FlowProfileStation(Math.Abs(g.First().Eta), g.First().ProfileId))
                .ToArray();
        return [new FlowProfileStation(0.0, "root")];
    }

    private SurfaceView? ResolveCandidateSurface(string? sourceHash, string surfaceHash, int ordinal)
    {
        if (controller is null)
            return null;

        if (controller.Surface is { } ctrlSurface &&
            !string.IsNullOrEmpty(sourceHash) &&
            string.Equals(ctrlSurface.SourceHash, sourceHash, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(surfaceHash))
            {
                if (candidateSurfaceCache.Count >= 64) candidateSurfaceCache.Clear();
                candidateSurfaceCache[surfaceHash] = ctrlSurface;
            }
            return ctrlSurface;
        }

        if (!string.IsNullOrEmpty(surfaceHash) && candidateSurfaceCache.TryGetValue(surfaceHash, out var cached))
            return cached;

        try
        {
            var snap = controller.ActiveSession.Snapshot();
            var built = Placement.Surface(snap.Source, string.IsNullOrEmpty(surfaceHash) ? "accepted" : surfaceHash, ordinal, CancellationToken.None, stations: 57, chordSamples: 81);
            if (!string.IsNullOrEmpty(surfaceHash))
            {
                if (candidateSurfaceCache.Count >= 64) candidateSurfaceCache.Clear();
                candidateSurfaceCache[surfaceHash] = built;
            }
            return built;
        }
        catch (ContractError)
        {
            return null;
        }
    }

    private bool TryDescribeCandidateStation(double eta, out double chordMm, out string profileId, out double? thicknessPercent)
    {
        chordMm = 0.0;
        profileId = "root";
        thicknessPercent = null;
        if (FlowViewport.CandidateSurface is not { Sections.Count: >= 2 } surface)
            return false;

        double absEta = Math.Clamp(Math.Abs(eta), 0.0, 1.0);
        try
        {
            if (controller?.Inspection is not null)
            {
                var frame = Placement.Frame(controller.ActiveSession.Snapshot().Source, absEta);
                thicknessPercent = frame.ThicknessRatio * 100.0;
            }
        }
        catch (ContractError)
        {
        }
        int lo = 0;
        while (lo + 1 < surface.Sections.Count && surface.Sections[lo + 1].Eta <= absEta)
            lo++;
        int hi = Math.Min(surface.Sections.Count - 1, lo + 1);

        var secLo = surface.Sections[lo];
        var secHi = surface.Sections[hi];
        if (secLo.Upper.Count < 2 || secHi.Upper.Count < 2)
            return false;

        double denom = secHi.Eta - secLo.Eta;
        double frac = denom > 1e-9 ? Math.Clamp((absEta - secLo.Eta) / denom, 0.0, 1.0) : 0.0;
        double chordLo = Math.Abs(secLo.Upper[^1].X - secLo.Upper[0].X);
        double chordHi = Math.Abs(secHi.Upper[^1].X - secHi.Upper[0].X);
        chordMm = (chordLo + (chordHi - chordLo) * frac) * 1000.0;

        var stations = BuildProfileStations();
        if (stations.Count > 0)
        {
            var nearest = stations.MinBy(s => Math.Abs(s.Eta - absEta));
            if (nearest is not null)
                profileId = nearest.ProfileId;
        }
        return chordMm > 0.0;
    }

    private void RefreshStage1GrillCard()
    {
        activeFoilReq ??= DefaultFoilReq2.Value;
        if (activeFoilReq is null) return;

        var question = StudioOrchestrator.NextFoilReqQuestion(activeFoilReq, stage1History);
        Stage1QuestionText.Text = question is not null
            ? SanitizeUserText(question.Prompt)
            : "Design brief targets are settled. Seed the wing or adjust any target.";

        Stage1ProvenancePanel.Children.Clear();
        AddProvenanceLine(Stage1ProvenancePanel, "Discipline", activeFoilReq.Brief.Discipline.Replace('_', ' '), "Stated");
        if (activeFoilReq.Rider.Find("mass") is { } mass)
            AddProvenanceLine(Stage1ProvenancePanel, "Rider mass", mass.Quantity.Format(), TagLabel(mass.Tag));
        if (activeFoilReq.FindConstraint("max_span") is { Quantity: { } spanQ } spanC)
            AddProvenanceLine(Stage1ProvenancePanel, "Span bound", $"{spanC.Comparator} {spanQ.Format()}", TagLabel(spanC.Tag));
        if (activeFoilReq.Stiffness is { } stiff)
        {
            AddProvenanceLine(Stage1ProvenancePanel, "Stiffness layup", $"{stiff.Laminate} ({stiff.Construction.Replace('_', ' ')})", TagLabel(stiff.LaminateTag));
            if (stiff.MaxTipDeflection?.Quantity is { } defQ)
                AddProvenanceLine(Stage1ProvenancePanel, "Tip deflection sizing", $"{stiff.MaxTipDeflection.Comparator} {defQ.Format()}", TagLabel(stiff.MaxTipDeflection.Tag));
        }

        Stage1OptionsPanel.Children.Clear();
        if (question is not null)
        {
            for (int i = 0; i < question.Options.Count; i++)
            {
                var opt = question.Options[i];
                int displayNum = i + 1;
                string label = SanitizeUserText(opt.Label);
                var optBtn = new Button
                {
                    Content = $"[{displayNum}] {label}",
                    Classes = { "cli-term-action" },
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left
                };
                Describe(optBtn, $"Enter {displayNum} to choose {label}");
                string qId = question.QuestionId;
                string oId = opt.OptionId;
                optBtn.Click += async (_, _) =>
                {
                    bool isSkipOption = oId is GrillTreeEngine.StiffnessKeepFlaggedOptionId or "opt-skip-flagged";
                    activeFoilReq = StudioOrchestrator.ResolveFoilReqQuestion(activeFoilReq, qId, oId);
                    stage1History.Add(new GrillResolution(qId, isSkipOption ? "skip" : "answer", oId, null, FoilReq2Serializer.ComputeContentHash(activeFoilReq), DateTimeOffset.UtcNow));
                    PersistFoilReqVersion(activeFoilReq);
                    AppendStreamEntry("grill-choice", label, "Updated design brief.", answeredQuestionId: qId);
                    PersistTurnToEnvelope("grill-choice", label, "Updated design brief.", 0.0, mutatedGeometry: false);
                    RefreshStage1GrillCard();
                    RefreshAllSurfaces();
                    if (pendingAiCandidateAfterStage1 &&
                        IsGuidedByokReady() &&
                        StudioOrchestrator.NextFoilReqQuestion(activeFoilReq, stage1History) is null)
                    {
                        pendingAiCandidateAfterStage1 = false;
                        SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);
                        string reqVerId = EnsureNotebookRequirementVersionRecorded(activeFoilReq.ToFoilReq1Document());
                        await PrepareInitialCandidateConsentAsync(
                            pendingAiInitialBriefPrompt ?? "Synthesize initial wing",
                            activeFoilReq.ToFoilReq1Document(),
                            reqVerId,
                            pendingAiOfflineSeedCommand);
                    }
                };
                Stage1OptionsPanel.Children.Add(optBtn);
            }
        }

        var otherBtn = new Button
        {
            Name = "Stage1OtherOptionButton",
            Content = "[Other] Specify custom goal or criterion change…",
            Classes = { "cli-term-action" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left
        };
        Describe(otherBtn, "Reveal input to specify a custom riding goal, outline, or design criterion change");
        otherBtn.Click += (_, _) =>
        {
            Stage1OtherInputRow.IsVisible = true;
            Dispatcher.UIThread.Post(() => Stage1OtherInputBox.Focus(), DispatcherPriority.Input);
        };
        Stage1OptionsPanel.Children.Add(otherBtn);
    }

    private (string Label, string Command) ResolveEffectiveStage2QuickAnswer()
    {
        if (stage2QuickAnswerOverride is { } ov)
            return ov;

        if (StandingWingBrief is { } wb)
        {
            double cruiseKn = wb.OperatingTargets.Count > 0
                ? Math.Round(Math.Clamp(wb.OperatingTargets[wb.OperatingTargets.Count / 2].SpeedKn, StudioSolvePlan.MinTargetKnots, StudioSolvePlan.MaxPlainKnots), 1)
                : 16.0;
            double massKg = Math.Round(Math.Clamp(wb.LoadN / 9.80665, 25.0, 220.0), 1);
            double depthCm = Math.Round(Math.Clamp(wb.DepthM * 100.0, 10.0, 200.0), 0);
            bool salt = wb.Water.SalinityGPerKg > 1.0;
            string temperature = StudioCopy.WingTemperature(wb.Water);
            string waterWord = salt ? "salt" : "fresh";
            string answerText = string.Create(
                CultureInfo.InvariantCulture,
                $"{cruiseKn:0.#} kn, {massKg:0.#} kg, {depthCm:0} cm deep, {waterWord} water at {temperature}");
            string label = string.Create(
                CultureInfo.InvariantCulture,
                $"Use brief: {cruiseKn:0.#} kn · {massKg:0.#} kg{(activeWingBrief is null && WeightIsAssumed() ? " (assumed)" : "")} · {depthCm:0} cm · {waterWord} {temperature}");
            return (label, answerText);
        }

        return (DefaultStage2QuickAnswerButtonLabel, DefaultStage2QuickAnswerCommand);
    }

    private async Task SubmitStage2OtherInputAsync()
    {
        string custom = (Stage2OtherInputBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(custom))
            return;

        Stage2OtherInputBox.Text = "";
        Stage2OtherInputRow.IsVisible = false;
        await ExecuteUiSecondaryCommandAsync(custom);
    }

    private void ReopenStage2Slot(string slot)
    {
        if (TryRejectWhileStudioBusy(out _))
            return;
        if (activeSimReqStep is null)
            return;

        activeSimReqStep = StudioOrchestrator.ReopenSimReqSlots(activeSimReqStep.Draft, [slot]);
        Stage2OtherInputRow.IsVisible = false;
        RefreshStage2GrillCard();
        Dispatcher.UIThread.Post(CliScrollViewer.ScrollToEnd, DispatcherPriority.Background);
    }

    /// <summary>What the confirm button says now; pressed, that is what the person agreed to.</summary>
    private SquaredTipConsent? stage2Offer;

    /// <summary>The confirm of a wing whose tip the mesh would square off names that, in place of the plain start (Ruling 436); the measure is made once a wing.</summary>
    private void NameStage2Confirm()
    {
        var squared = controller?.SquaredTip;
        stage2Offer = controller?.SquaredTipOffer;
        Stage2ConfirmRunButton.Content = squared is null ? "Confirm & start solve" : WingShapeCopy.SolveSquared(squared);
        if (activeSimReqStep is not { Ready: true }) return;
        if (squared is not null) Stage2QuestionText.Text = WingShapeCopy.SetupSquared(squared);
        else if (controller is { } open) _ = MeasureAsync(open);

        async Task MeasureAsync(WorkbenchController measured)
        {
            var measure = measured.MeasureTipAsync();
            string? ready = Stage2QuestionText.Text;
            if (!measure.IsCompleted) Stage2QuestionText.Text = WingShapeCopy.Measuring;
            bool changed = await measure;
            if (Stage2QuestionText.Text == WingShapeCopy.Measuring) Stage2QuestionText.Text = ready;
            if (changed && ReferenceEquals(controller, measured)) NameStage2Confirm();
        }
    }

    private void RefreshStage2GrillCard()
    {
        if (activeSimReqStep is null)
        {
            string rev = $"r{Math.Max(1, controller?.CurrentRevisionOrdinal ?? 1)}";
            string hash = controller?.Inspection?.Authored.Binding.SurfaceHash ?? new string('0', 64);
            activeSimReqStep = StudioOrchestrator.StartSimReqGrill(rev, hash);
        }

        // FR-213: Qualify only reads the last survey. Create would trim earlier runs.
        Stage2SolverNotice.Show(controller?.CfdSubstrateFactory.Qualify());
        Stage2QuestionText.Text = activeSimReqStep.Ready
            ? "Simulation setup is complete. Click Confirm & start solve below, click any slot chip to adjust, or type y to run."
            : SanitizeUserText(activeSimReqStep.NextQuestion ?? "Choose or enter simulation speed, trim, depth, and water temperature.");

        var d = activeSimReqStep.Draft;
        string speedChipVal = d.Speeds.Count > 0 ? string.Join(", ", d.Speeds.Select(v => v.Format())) : "pending";
        string trimChipVal = d.Trims.Count > 0
            ? string.Join(", ", d.Trims.Select(t => t.Kind == "hold_load" ? $"hold {t.Value.Format()}" : $"AoA {t.Value.Format()}"))
            : "pending";
        string depthChipVal = d.DepthUnknown ? "unknown" : d.Depth?.Format() ?? "pending";
        string waterChipVal = d.WaterKind is null
            ? "pending"
            : $"{(d.WaterKind == "ittc_seawater" ? "salt" : "fresh")}{(d.WaterTemp is { } wt ? " " + WaterTemperatureText.Of(wt) : "")}";

        Stage2DraftSummaryText.Text =
            $"Speed: {speedChipVal} · Trim: {trimChipVal} · Depth: {depthChipVal} · Water: {waterChipVal}";

        // 1. Clickable 4-slot status pills so the designer can inspect or re-open any slot with 1 click
        Stage2SlotChipsPanel.Children.Clear();
        (string Key, string Title, string Value)[] slots =
        [
            ("speed", "1. Speed", speedChipVal),
            ("trim", "2. Trim", trimChipVal),
            ("depth", "3. Depth", depthChipVal),
            ("water", "4. Water", waterChipVal)
        ];
        foreach (var (slotKey, slotTitle, slotVal) in slots)
        {
            bool isCurrent = string.Equals(activeSimReqStep.MissingSlot, slotKey, StringComparison.Ordinal);
            var chip = new Button
            {
                Name = "Stage2SlotChip_" + slotKey,
                Classes = { "cli-term-action" },
                Content = $"{slotTitle}: {slotVal}" + (isCurrent ? " ◀" : ""),
                FontWeight = isCurrent ? FontWeight.SemiBold : FontWeight.Normal
            };
            Describe(chip, $"Select or revise the {slotKey} simulation slot ({slotVal})");
            string capturedSlot = slotKey;
            chip.Click += (_, _) => ReopenStage2Slot(capturedSlot);
            Stage2SlotChipsPanel.Children.Add(chip);
        }

        // 2. Interactive grilling choice buttons + "Other…" custom input for the active question
        PopulateStage2InteractiveOptions(activeSimReqStep);

        Stage2DefaultsPanel.Children.Clear();
        foreach (string note in activeSimReqStep.Notes ?? [])
            Stage2DefaultsPanel.Children.Add(new TextBlock { Text = SanitizeUserText(note), Classes = { "pnl-note" }, TextWrapping = TextWrapping.Wrap });
        foreach (string defLine in activeSimReqStep.Defaulted)
        {
            Stage2DefaultsPanel.Children.Add(new TextBlock { Text = "• " + SanitizeUserText(defLine), Classes = { "pnl-note" } });
        }

        var quick = ResolveEffectiveStage2QuickAnswer();
        Stage2QuickAnswerButton.Content = quick.Label;
        Stage2QuickAnswerButton.IsVisible = !activeSimReqStep.Ready;
        Stage2ConfirmRunButton.IsEnabled = activeSimReqStep.Ready;
        NameStage2Confirm();
    }

    private void PopulateStage2InteractiveOptions(StudioSimReqGrillStep step)
    {
        Stage2OptionsPanel.Children.Clear();

        void AddChoice(string idSuffix, string label, string answerText, string tip)
        {
            var btn = new Button
            {
                Name = "Stage2Choice_" + idSuffix,
                Classes = { "cli-term-action" },
                Content = label,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            Describe(btn, tip);
            btn.Click += async (_, _) =>
            {
                Stage2OtherInputRow.IsVisible = false;
                await ExecuteUiSecondaryCommandAsync(answerText);
            };
            Stage2OptionsPanel.Children.Add(btn);
        }

        string? slot = step.MissingSlot;
        var wb = StandingWingBrief;

        if (slot == "speed")
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (wb is { OperatingTargets.Count: > 0 })
            {
                double cruiseKn = Math.Round(Math.Clamp(wb.OperatingTargets[wb.OperatingTargets.Count / 2].SpeedKn, StudioSolvePlan.MinTargetKnots, StudioSolvePlan.MaxPlainKnots), 1);
                string cruiseAnswer = string.Create(CultureInfo.InvariantCulture, $"{cruiseKn:0.#} kn");
                if (seen.Add(cruiseAnswer))
                {
                    AddChoice(
                        "speed_brief_cruise",
                        string.Create(CultureInfo.InvariantCulture, $"From brief cruise · {cruiseKn:0.#} kn (1 point)"),
                        cruiseAnswer,
                        "Run a single 3D OpenFOAM steady simulation at the active wing brief cruise speed");
                }

                var sweepKn = wb.OperatingTargets
                    .Select(t => Math.Round(Math.Clamp(t.SpeedKn, StudioSolvePlan.MinTargetKnots, StudioSolvePlan.MaxPlainKnots), 1))
                    .Distinct()
                    .Take(StudioOrchestrator.MaxPoints)
                    .ToArray();
                if (sweepKn.Length >= 2)
                {
                    string sweepList = string.Join(", ", sweepKn.Select(v => v.ToString("0.#", CultureInfo.InvariantCulture))) + " kn";
                    if (seen.Add(sweepList))
                    {
                        AddChoice(
                            "speed_brief_sweep",
                            $"From brief envelope · {sweepList} ({sweepKn.Length}-point sweep)",
                            sweepList,
                            "Run a multi-speed 3D OpenFOAM polar across your wing brief speed targets");
                    }
                }
            }

            if (seen.Add("16 kn"))
                AddChoice("speed_16", "Mid-speed cruise check · 16 kn (1 point)", "16 kn", "Run a single 3D OpenFOAM point at 16 knots");
            if (seen.Add("12, 16, 20 kn"))
                AddChoice("speed_sweep_3pt", "3-point wingfoil polar · 12, 16, 20 kn", "12, 16, 20 kn", "Solve low, cruise, and high-speed points in one setup");
            if (seen.Add("22 kn"))
                AddChoice("speed_22", "High-speed cavitation check · 22 kn (1 point)", "22 kn", "Run a high-speed 22-knot check for suction and cavitation margin");

            Stage2OtherInputBox.Watermark = "Enter 1–3 speeds in knots (6–25 kn), e.g. 14.5 kn or 11, 15, 19 kn…";
        }
        else if (slot == "trim")
        {
            double? briefKg = wb is not null ? Math.Round(Math.Clamp(wb.LoadN / 9.80665, 25.0, 220.0), 1) : null;
            bool useLbs = DisplayUnits.System == Units.Imperial;
            if (briefKg is { } bKg)
            {
                string unitHint = useLbs
                    ? string.Create(CultureInfo.InvariantCulture, $"{bKg * 2.20462:0} lb / {bKg:0.#} kg")
                    : string.Create(CultureInfo.InvariantCulture, $"{bKg:0.#} kg");
                string loadAnswer = string.Create(CultureInfo.InvariantCulture, $"{bKg:0.#} kg");
                AddChoice(
                    "trim_brief_load",
                    $"Hold brief rider + kit load · {unitHint} (auto-solves steady 1g trim angle)",
                    loadAnswer,
                    "Trim the wing automatically to support the active brief's rider and equipment weight at each speed");
            }

            if (briefKg is null || Math.Abs(briefKg.Value - 90.0) >= 1.5)
            {
                string label90 = useLbs ? "Hold 198 lb / 90 kg riding weight (steady 1g trim)" : "Hold 90 kg riding weight (steady 1g trim)";
                AddChoice("trim_90kg", label90, "90 kg", "Trim the wing automatically to support a 90 kg load");
            }

            double curAlpha = Math.Round(Math.Clamp(liveGpuAlphaDeg, -4.0, 10.0), 1);
            string curAlphaAnswer = string.Create(CultureInfo.InvariantCulture, $"{curAlpha:0.#} degrees");
            AddChoice(
                "trim_live_aoa",
                string.Create(CultureInfo.InvariantCulture, $"Fixed angle of attack · {curAlpha:+0.#;-0.#;0.0}°"),
                curAlphaAnswer,
                "Run at the fixed geometric angle of attack currently set on the Studio explorer");
            if (Math.Abs(curAlpha - 4.0) >= 0.4)
                AddChoice("trim_4deg", "Fixed loaded carve / climb angle · +4.0°", "4.0 degrees", "Run at a fixed +4.0 degree angle of attack");
            if (Math.Abs(curAlpha) >= 0.4)
                AddChoice("trim_0deg", "Fixed zero-degree reference · 0.0°", "0.0 degrees", "Run at 0.0 degrees geometric angle of attack");

            Stage2OtherInputBox.Watermark = "Enter load or angle, e.g. 95 kg or 3.2 deg…";
        }
        else if (slot == "depth")
        {
            double? briefCm = wb is not null ? Math.Round(Math.Clamp(wb.DepthM * 100.0, 10.0, 200.0), 0) : null;
            if (briefCm is { } bCm && Math.Abs(bCm - 45.0) >= 2.0)
            {
                string depthAnswer = string.Create(CultureInfo.InvariantCulture, $"{bCm:0} cm deep");
                AddChoice("depth_brief", string.Create(CultureInfo.InvariantCulture, $"From brief submergence · {bCm:0} cm deep"), depthAnswer, "Use the riding submergence depth from your active wing brief");
            }

            AddChoice("depth_45cm", "Mid-mast cruise submergence · 45 cm deep", "45 cm deep", "Standard mid-mast riding depth for cavitation pressure reference");
            AddChoice("depth_25cm", "Shallow near-surface carve · 25 cm deep", "25 cm deep", "Shallow submergence check closer to the water surface");
            AddChoice("depth_65cm", "Deep mast submersion · 65 cm deep", "65 cm deep", "Deeper submergence reference for swell riding");
            AddChoice("depth_unknown", "Depth is unknown (skip depth-referenced cavitation)", "the depth is unknown", "Proceed without a free-surface depth reference");

            Stage2OtherInputBox.Watermark = "Enter riding depth below surface, e.g. 35 cm or 0.5 m…";
        }
        else if (slot == "water")
        {
            AddChoice("water_salt_22", "Warm ocean seawater · salt water at 22 °C", "salt water at 22 °C", "ITTC seawater properties at 22 degrees Celsius");
            AddChoice("water_salt_18", "Mild ocean seawater · salt water at 18 °C", "salt water at 18 °C", "ITTC seawater properties at 18 degrees Celsius");
            AddChoice("water_salt_15", "Temperate ocean seawater · salt water at 15 °C", "salt water at 15 °C", "ITTC seawater properties at 15 degrees Celsius");
            AddChoice("water_fresh_18", "Freshwater lake or river · fresh water at 18 °C", "fresh water at 18 °C", "ITTC freshwater properties at 18 degrees Celsius");

            Stage2OtherInputBox.Watermark = "Enter salt or fresh water and temperature (0–24.5 °C), e.g. salt water at 20 °C…";
        }
        else
        {
            Stage2OtherInputBox.Watermark = "Revise any parameter in plain text, e.g. 18 kn, 95 kg, 40 cm deep, salt water at 22 °C…";
        }

        var otherBtn = new Button
        {
            Name = "Stage2Choice_Other",
            Classes = { "cli-term-action" },
            Content = step.Ready ? "Other… (type a custom adjustment)" : "Other… (enter custom value)",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left
        };
        Describe(otherBtn, "Open text box to enter a custom value for this simulation setup parameter");
        otherBtn.Click += (_, _) =>
        {
            Stage2OtherInputRow.IsVisible = true;
            Dispatcher.UIThread.Post(() => Stage2OtherInputBox.Focus(), DispatcherPriority.Input);
        };
        Stage2OptionsPanel.Children.Add(otherBtn);
    }

    private void RefreshTableSurface()
    {
        TableBriefGoals.Text = StudioExplainBuilder.DescribeBriefContext(activeFoilReq);
        // 1. Active Slice Station Readings (prefer solved 3D OpenFOAM RANS when fresh on active revision; otherwise badge Live GPU preview explicitly per E10)
        TableSliceRows.Children.Clear();
        var freshOpenFoam = ActiveFreshFlowBundle();
        var tableFlowBundle = freshOpenFoam ?? ActiveLiveGpuDisplayBundle();
        var slice = ResolveSliceFromBundle(tableFlowBundle, FlowViewport.SliceEta);
        if (slice is null)
        {
            if (TryDescribeCandidateStation(FlowViewport.SliceEta, out double candChordMm, out string candProfile, out double? candTcPct))
            {
                double halfSpanM = latestLocalEval?.HalfSpanMeters ?? (controller?.Estimates?.SpanMeters ?? 0.0) * 0.5;
                AddKeyValueRow(TableSliceRows, "Normalized span η", string.Create(CultureInfo.InvariantCulture, $"{FlowViewport.SliceEta:+0.00;-0.00;0.00}"));
                AddKeyValueRow(TableSliceRows, "Span coordinate", string.Create(CultureInfo.InvariantCulture, $"{FlowViewport.SliceEta * halfSpanM * 1000.0:0.0} mm"));
                AddKeyValueRow(TableSliceRows, "Local chord", string.Create(CultureInfo.InvariantCulture, $"{candChordMm:0.0} mm"));
                if (candTcPct is { } tcVal)
                    AddKeyValueRow(TableSliceRows, "Local thickness", string.Create(CultureInfo.InvariantCulture, $"{tcVal:0.00} % c"));
                AddKeyValueRow(TableSliceRows, "Governing profile", candProfile);
                AddKeyValueRow(TableSliceRows, "3D CFD surface fields", FlowViewport.IsFlowStale ? "Out of date for active revision" : "Not run yet");
            }
            else
            {
                TableSliceRows.Children.Add(new TextBlock { Text = "No 3D section slice loaded yet.", Classes = { "pnl-note" } });
            }
        }
        else
        {
            string sourceTierLabel = tableFlowBundle is { IsLiveGpuSimulation: true }
                ? CfdWorkbench.Analysis.LiveGpu.LiveGpuProvenance.CompactBadgeLabel
                : "3D OpenFOAM RANS";
            AddKeyValueRow(TableSliceRows, "Source tier", sourceTierLabel);
            AddKeyValueRow(TableSliceRows, "Normalized span η", string.Create(CultureInfo.InvariantCulture, $"{slice.Eta:+0.00;-0.00;0.00}"));
            AddKeyValueRow(TableSliceRows, "Span coordinate", string.Create(CultureInfo.InvariantCulture, $"{slice.SpanMeters * 1000.0:0.0} mm"));
            AddKeyValueRow(TableSliceRows, "Local chord", string.Create(CultureInfo.InvariantCulture, $"{slice.ChordMeters * 1000.0:0.0} mm"));
            AddKeyValueRow(TableSliceRows, "Governing profile", slice.ProfileId);
            if (tableFlowBundle is { IsLiveGpuSimulation: true })
            {
                bool screened = LiveGpuEstimate.Screens(tableFlowBundle);
                AddKeyValueRow(TableSliceRows, "Minimum Cp", LiveGpuEstimate.MinCp(screened, slice.MinCp));
                AddKeyValueRow(TableSliceRows, "Inception speed", LiveGpuEstimate.CriticalSpeed(screened, slice.MinVCritKnots, tableFlowBundle.Provenance.DepthRefMeters));
                AddKeyValueRow(TableSliceRows, "Pressure recovery", LiveGpuEstimate.Reversal(screened, slice.HasShearReversal));
            }
            else
            {
                AddKeyValueRow(TableSliceRows, "Minimum Cp", slice.MinCp is { } cp ? string.Create(CultureInfo.InvariantCulture, $"{cp:0.000}") : "No data");
                AddKeyValueRow(TableSliceRows, "Inception speed", slice.MinVCritKnots is { } vc ? KnotText(vc) : "No data");
                AddKeyValueRow(TableSliceRows, "Minimum wall shear Cf,x", slice.MinCfX is { } cf ? string.Create(CultureInfo.InvariantCulture, $"{cf:0.0000}") : "No data");
                AddKeyValueRow(TableSliceRows, "Shear reversal", slice.HasShearReversal ? "Detected" : "None behind the nose");
            }
        }

        // 2. Causality Hotspot Pins
        TableHotspotRows.Children.Clear();
        var freshBundle = ActiveFreshFlowBundle();
        if (freshBundle is not { HotspotPins.Count: > 0 })
        {
            string hotspotNote = FlowViewport.IsFlowStale && latestFlowBundle is not null
                ? StudioCopy.StaleFlowCaption
                : "No 3D flow causality hotspots loaded.";
            TableHotspotRows.Children.Add(new TextBlock { Text = hotspotNote, Classes = { "pnl-note" } });
        }
        else
        {
            foreach (var pin in freshBundle.HotspotPins)
            {
                string metric = string.Create(CultureInfo.InvariantCulture, $"{pin.Value:0.00} {pin.Unit} at η {pin.Eta:+0.00;-0.00;0.00}, x/c {pin.XOverC * 100.0:0}%");
                AddKeyValueRow(TableHotspotRows, SanitizeUserText(pin.Title), $"{metric} · {pin.SuggestedCommand}");
            }
        }

        // 3. Local vs 3D CFD Comparison (and optional /compare rA rB revision planform diff)
        TableComparisonRows.Children.Clear();
        if (activeRevisionComparison is { } revPair)
        {
            var gA = GuidedNextActions.Snapshot(revPair.BytesA, revPair.LabelA, false, false, null);
            var gB = GuidedNextActions.Snapshot(revPair.BytesB, revPair.LabelB, false, false, null);
            AddKeyValueRow(TableComparisonRows, $"Revision span ({revPair.LabelA} vs {revPair.LabelB})",
                string.Create(CultureInfo.InvariantCulture, $"{revPair.LabelA}: {gA.SpanMeters * 1000.0:0} mm | {revPair.LabelB}: {gB.SpanMeters * 1000.0:0} mm (\u0394 {(gB.SpanMeters - gA.SpanMeters) * 1000.0:+0.0;-0.0;0.0} mm)"));
            AddKeyValueRow(TableComparisonRows, $"Projected area ({revPair.LabelA} vs {revPair.LabelB})",
                string.Create(CultureInfo.InvariantCulture, $"{revPair.LabelA}: {gA.AreaSquareMeters * 1e4:0.0} cm2 | {revPair.LabelB}: {gB.AreaSquareMeters * 1e4:0.0} cm2 (\u0394 {(gB.AreaSquareMeters - gA.AreaSquareMeters) * 1e4:+0.0;-0.0;0.0} cm2)"));
            AddKeyValueRow(TableComparisonRows, $"Aspect ratio ({revPair.LabelA} vs {revPair.LabelB})",
                string.Create(CultureInfo.InvariantCulture, $"{revPair.LabelA}: {gA.AspectRatio:0.00} | {revPair.LabelB}: {gB.AspectRatio:0.00} (\u0394 {gB.AspectRatio - gA.AspectRatio:+0.00;-0.00;0.00})"));
            AddKeyValueRow(TableComparisonRows, $"Tip chord ({revPair.LabelA} vs {revPair.LabelB})",
                string.Create(CultureInfo.InvariantCulture, $"{revPair.LabelA}: {gA.TipFlatEdgeMeters * 1000.0:0.0} mm ({gA.TipCornerShape}) | {revPair.LabelB}: {gB.TipFlatEdgeMeters * 1000.0:0.0} mm ({gB.TipCornerShape})"));
        }

        if (latestNarrative is { GoalEvaluations.Count: > 0 })
        {
            foreach (var row in latestNarrative.GoalEvaluations)
            {
                AddKeyValueRow(TableComparisonRows, row.GoalName, GoalRowText(row));
            }
        }
        else if (latestLocalEval is { } loc)
        {
            AddKeyValueRow(TableComparisonRows, "Local lift coefficient Cl", string.Create(CultureInfo.InvariantCulture, $"{loc.Cl:0.000} ({StudioOrchestrator.LocalPoint(loc)})"));
            AddKeyValueRow(TableComparisonRows, "Local glide ratio L/D", (loc.GlideLd is { } ld ? string.Create(CultureInfo.InvariantCulture, $"{ld:0.0}") : loc.DragNotAssessed ?? "Pending") + $" ({StudioOrchestrator.LocalPoint(loc)})");
            AddKeyValueRow(TableComparisonRows, "3D CFD result", "Not run yet");
        }
        else
        {
            TableComparisonRows.Children.Add(new TextBlock { Text = "Open or seed a hydrofoil to compare local and 3D CFD estimates.", Classes = { "pnl-note" } });
        }

        // 4. Stiffness Sizing Rows (Ruling 329 D1 disclosure always shown above)
        TableStiffnessRows.Children.Clear();
        if (latestLocalEval?.Stiffness is { } st)
        {
            AddKeyValueRow(TableStiffnessRows, "1g tip deflection (sizing estimate)", string.Create(CultureInfo.InvariantCulture,
                $"{st.OneG.TipDeflectionMeters * 1000.0:0.0} mm ({st.OneG.TipDeflectionPercentSemispan:0.00}% semispan)"));
            AddKeyValueRow(TableStiffnessRows, "1g bend-twist washout (inferred)", string.Create(CultureInfo.InvariantCulture,
                $"{st.OneG.TipTwistDeg:+0.00;-0.00;0.00} deg"));
            AddKeyValueRow(TableStiffnessRows, "2g tip deflection (sizing estimate)", string.Create(CultureInfo.InvariantCulture,
                $"{st.TwoG.TipDeflectionMeters * 1000.0:0.0} mm ({st.TwoG.TipDeflectionPercentSemispan:0.00}% semispan)"));
            AddKeyValueRow(TableStiffnessRows, "2g bend-twist washout (inferred)", string.Create(CultureInfo.InvariantCulture,
                $"{st.TwoG.TipTwistDeg:+0.00;-0.00;0.00} deg"));
        }
        else
        {
            TableStiffnessRows.Children.Add(new TextBlock { Text = "No stiffness sizing result calculated yet.", Classes = { "pnl-note" } });
        }

        // 5. Item 28's revision compare, then item 16's plotted values (the compare is one of the plots).
        ShowRevisionCompare();
    }

    private void RefreshVerdictSurface()
    {
        RefreshRevisionScorecard();
        if (latestNarrative is null)
        {
            VerdictIntentText.Text = "Open or seed a hydrofoil to generate an assessment.";
            VerdictSummaryText.Text = "No evaluation data available yet.";
            VerdictGoalRows.Children.Clear();
            VerdictActionsPanel.Children.Clear();
            return;
        }

        VerdictIntentText.Text = latestNarrative.DesignIntentRecap;
        VerdictSummaryText.Text = latestNarrative.QualitativeAndQuantitativeSummary;
        VerdictDisclosureText.Text = StudioCopy.StiffnessInferredCouplingDisclosure;

        VerdictGoalRows.Children.Clear();
        foreach (var row in latestNarrative.GoalEvaluations)
        {
            var card = new Border { Classes = { "eval-banner" } };
            if (row.Status == "Met") card.Classes.Add("eval-pass");
            else if (row.Status == "Gap") card.Classes.Add("eval-fail");
            card.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfaceSoftBrush"));
            card.Bind(Border.BorderThicknessProperty, this.GetResourceObservable("WarningBandBorder"));
            card.Bind(Border.PaddingProperty, this.GetResourceObservable("ToastPadding"));

            var stack = new StackPanel();
            stack.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

            var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var nameText = new TextBlock { Text = row.GoalName, Classes = { "pnl-head" } };
            var statusChip = new Border { Classes = { "prop-chip" } };
            statusChip.Child = new TextBlock { Text = row.Status };
            Grid.SetColumn(nameText, 0);
            Grid.SetColumn(statusChip, 1);
            headerGrid.Children.Add(nameText);
            headerGrid.Children.Add(statusChip);
            stack.Children.Add(headerGrid);

            var metrics = new StringBuilder();
            metrics.Append("Target: ").Append(row.TargetDisplay);
            if (row.LocalValueDisplay is not null) metrics.Append(" · Local: ").Append(row.LocalValueDisplay);
            if (row.CfdValueDisplay is not null) metrics.Append(" · 3D CFD: ").Append(row.CfdValueDisplay);
            if (row.DiscrepancyDisplay is not null) metrics.Append(" · δ = f_CFD − f_local: ").Append(row.DiscrepancyDisplay);
            var metricsText = new TextBlock { Text = metrics.ToString(), Classes = { "pnl-cell" } };
            metricsText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
            stack.Children.Add(metricsText);

            stack.Children.Add(new TextBlock { Text = row.QualitativeAssessment, Classes = { "pnl-note" } });
            card.Child = stack;
            VerdictGoalRows.Children.Add(card);
        }

        VerdictActionsPanel.Children.Clear();
        foreach (var action in latestNarrative.ProposedNextActions)
        {
            var rowCard = new Border();
            rowCard.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfaceSoftBrush"));
            rowCard.Bind(Border.BorderBrushProperty, this.GetResourceObservable("LineBrush"));
            rowCard.Bind(Border.BorderThicknessProperty, this.GetResourceObservable("HairlineThickness"));
            rowCard.Bind(Border.CornerRadiusProperty, this.GetResourceObservable("RoundedSm"));
            rowCard.Bind(Border.PaddingProperty, this.GetResourceObservable("ToastPadding"));

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var details = new StackPanel();
            details.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));
            details.Children.Add(new TextBlock { Text = $"{action.Rank}. {action.Title}", Classes = { "pnl-head" }, TextWrapping = TextWrapping.Wrap });
            var cmdLine = new TextBlock { Text = action.Command, Classes = { "caption" } };
            cmdLine.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
            cmdLine.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("PrimaryBrush"));
            details.Children.Add(cmdLine);
            details.Children.Add(new TextBlock { Text = $"{action.ExpectedGain} Trade-off: {action.TradeOff}", Classes = { "pnl-note" } });
            Grid.SetColumn(details, 0);
            grid.Children.Add(details);

            // US-8a: a next action is staged in the command line to read, change and run; the verdict runs nothing itself.
            var applyBtn = new Button
            {
                Content = StudioCopy.VerdictActionStage,
                Classes = { "primary" },
                VerticalAlignment = VerticalAlignment.Center
            };
            ToolTip.SetTip(applyBtn, StudioCopy.VerdictActionStageTip);
            applyBtn.Bind(Button.MinHeightProperty, this.GetResourceObservable("CompactTargetSize"));
            applyBtn.Bind(Button.PaddingProperty, this.GetResourceObservable("ModeBarButtonPadding"));
            applyBtn.Bind(Button.MarginProperty, this.GetResourceObservable("StatusActionGap"));
            AutomationProperties.SetName(applyBtn, StudioCopy.VerdictActionStageName(action.Command));
            string cmd = action.Command;
            applyBtn.Click += (_, _) => StageCommand(cmd);
            Grid.SetColumn(applyBtn, 1);
            grid.Children.Add(applyBtn);

            rowCard.Child = grid;
            VerdictActionsPanel.Children.Add(rowCard);
        }
    }

    private void AddProvenanceLine(StackPanel panel, string label, string value, string provenance)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var left = new TextBlock { Text = $"{label}: {value}", Classes = { "pnl-cell" }, VerticalAlignment = VerticalAlignment.Center };
        var tag = new TextBlock { Text = $"[{provenance}]", Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
        tag.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        Grid.SetColumn(left, 0);
        Grid.SetColumn(tag, 1);
        grid.Children.Add(left);
        grid.Children.Add(tag);
        panel.Children.Add(grid);
    }

    private void AddKeyValueRow(StackPanel panel, string key, string value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var k = new TextBlock { Text = key, Classes = { "pnl-head" }, VerticalAlignment = VerticalAlignment.Center };
        var v = new TextBlock { Text = value, Classes = { "pnl-cell" }, VerticalAlignment = VerticalAlignment.Center };
        v.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        Grid.SetColumn(k, 0);
        Grid.SetColumn(v, 1);
        grid.Children.Add(k);
        grid.Children.Add(v);
        panel.Children.Add(grid);
    }

    private static string TagLabel(FoilReqTag tag) => tag.Kind switch
    {
        "@stated" => "Stated",
        "@inferred" => "Inferred",
        "@defaulted" => "Defaulted",
        "@unknown" => "Unknown",
        _ => "Defaulted"
    };

    private static string SanitizeUserText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        return StudioNarrativeBuilder.IsCopyClean(text, out _) ? text : "Updated Studio state.";
    }

    private sealed record ActiveStudioBusyOperation(
        string Header,
        string PhaseText,
        string? ModelId,
        int? TimeoutSeconds,
        Stopwatch Clock,
        bool IsNetworkCall);

    private abstract record PendingStudioByokConsent(
        string PromptLabel,
        PreparedAssistantCall Call,
        string? OfflineFallbackCommand = null,
        string? OfflineFallbackLabel = null,
        StudioEditExecutionPlan? OfflineEditPlan = null)
    {
        public sealed record InitialDecomp(
            string BriefText,
            PreparedAssistantCall Call,
            string? OfflineSeedCommand)
            : PendingStudioByokConsent(BriefText, Call, OfflineSeedCommand, "Run offline preset");

        public sealed record InitialCandidate(
            string BriefText,
            CfdWorkbench.Core.Notebook.FoilReqDocument Req1,
            string ReqVersionId,
            int RepairAttemptIndex,
            PreparedAssistantCall Call,
            string? OfflineSeedCommand)
            : PendingStudioByokConsent(BriefText, Call, OfflineSeedCommand, "Run offline preset");

        public sealed record CadEdit(
            string PromptText,
            string BaseAcceptedId,
            CfdWorkbench.Analysis.Assistant.GuidedPrepared Prepared,
            PreparedAssistantCall Call,
            string? OfflineEditCommand = null,
            StudioEditExecutionPlan? EditPlan = null)
            : PendingStudioByokConsent(PromptText, Call, OfflineEditCommand, "Apply offline /edit", EditPlan);

        public sealed record VerdictNarrative(
            string CommandLabel,
            StudioNarrativeInput Input,
            IReadOnlyList<StudioGroundedFact> Ledger,
            StudioNarrativePrepared Prepared,
            PreparedAssistantCall Call)
            : PendingStudioByokConsent(CommandLabel, Call);

        public sealed record ExplainQuestion(
            string CommandLabel,
            StudioExplainReport Report,
            StudioExplainPrepared Prepared,
            PreparedAssistantCall Call,
            string OfflineExplainCommand)
            : PendingStudioByokConsent(CommandLabel, Call, OfflineExplainCommand, "Show offline /explain");
    }
}
