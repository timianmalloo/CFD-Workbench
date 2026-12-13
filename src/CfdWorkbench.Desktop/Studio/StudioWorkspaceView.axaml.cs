using System.Diagnostics;
using System.Globalization;
using System.Text;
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
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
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
    string? RepairLabel = null);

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
        new("/edit", "/edit washout -0.6deg", "Edit washout, root thickness, tip corner, area, or span"),
        new("/edit washout", "/edit washout -0.6deg", "Adjust tip twist washout in degrees"),
        new("/edit tc", "/edit tc 11.4%", "Set or delta root thickness ratio"),
        new("/edit tip", "/edit tip 24mm", "Set leading or trailing tip corner radius"),
        new("/edit area", "/edit area 830cm2", "Rescale projected wing area"),
        new("/edit span", "/edit span 920mm", "Rescale wing span"),
        new("/grill", "/grill", "Open plain-English design brief questions"),
        new("/solve", "/solve", "Configure and run a 3D OpenFOAM verification solve"),
        new("/slice", "/slice 0.38", "Move the 3D spanwise section plane to a normalized span"),
        new("/flow", "/flow shear", "Switch 3D flow field (cp, vcrit, shear, wake)"),
        new("/compare", "/compare", "Inspect side-by-side local and 3D CFD comparison rows"),
        new("/verdict", "/verdict", "Open the 3-part assessment verdict and proposed actions"),
        new("/manual", "/manual", "Switch to the full Manual Workbench"),
        new("/undo", "/undo", "Undo the previous geometry change")
    ];

    private const string DefaultFoilReq2Template =
        """
        foilreq "2.0" {
          brief {
            discipline: wingfoil-race;
            skill: advanced;
          }
          rider {
            mass: 85 kg @stated;
          }
          water {
            kind: salt @defaulted("Standard coastal seawater assumption");
            temp: 15 C @defaulted("Standard 15 C water temperature");
            depth_ref: 0.45 m @stated;
          }
          envelope {
            max_span: <= 1050 mm hard @stated;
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
    private readonly StudioTerminalHistory terminalHistory = new();
    private long localEvalGeneration;

    private IReadOnlyList<StudioSlashPaletteItem> activePaletteMatches = [];
    private int selectedPaletteIndex;
    private bool applyingHistoryNavigation;
    private bool executingStudioMutation;
    private WorkbenchController? controller;
    private FoilReq2Document? activeFoilReq;
    private StudioSimReqGrillStep? activeSimReqStep;
    private StudioLocalEvaluation? latestLocalEval;
    private FlowArtifactBundle? latestFlowBundle;
    private StudioAssessmentNarrative? latestNarrative;
    private StudioProofState? latestProofState;
    private CancellationTokenSource? liveStreamCts;
    private bool syncingControls;
    private bool offlineDismissed;
    private string? lastObservedSurfaceHash;
    private string? lastStudioCommittedHash;

    /// <summary>Parameterless constructor required by Avalonia XAML loader (zero AVLN3001 warnings).</summary>
    public StudioWorkspaceView()
    {
        InitializeComponent();
        BindStaticDisclosures();
        WireInteractions();
        activeFoilReq = DefaultFoilReq2.Value;
        SetUxState(StudioUxState.Empty);
        SetRightSurface(StudioRightSurface.Flow3D);
    }

    public TextBox CommandInput => CommandInputBox;
    public ScrollViewer StreamScrollViewer => CliScrollViewer;
    public Border TailRail => LiveTailRail;
    public StudioTerminalHistory TerminalHistory => terminalHistory;
    public StudioFlowViewportControl Viewport => FlowViewport;
    public Slider SliceSlider => SliceEtaSlider;
    public string PromptPrefix => PromptPrefixText.Text ?? "";
    public string TerminalStatus => TerminalStatusText.Text ?? "";
    public bool IsJumpTailVisible => JumpTailButton.IsVisible;

    // Callback properties (zero C# event declarations — check-event-subscribers.py compliant).
    public Action<StatusReport>? OnStatusReported { get; set; }
    public Action? OnToggleManualWorkbench { get; set; }
    public Action<StudioUxState>? OnUxStateChanged { get; set; }
    public Action<StudioCommandOutcome>? OnCommandExecuted { get; set; }

    public StudioUxState UxState { get; private set; } = StudioUxState.Empty;
    public StudioRightSurface ActiveRightSurface { get; private set; } = StudioRightSurface.Flow3D;
    public IReadOnlyList<StudioStreamEntry> StreamEntries => streamEntries;
    public StudioLocalEvaluation? LatestLocalEvaluation => latestLocalEval;
    public FlowArtifactBundle? LatestFlowBundle => latestFlowBundle;
    public StudioAssessmentNarrative? LatestNarrative => latestNarrative;
    public StudioProofState? LatestProofState => latestProofState;
    public FoilReq2Document? ActiveFoilReq => activeFoilReq;
    public StudioSimReqGrillStep? ActiveSimReqStep => activeSimReqStep;
    public bool IsSlashPaletteOpen => SlashPalettePopup.IsVisible;
    public bool IsLiveRunActive => liveStreamCts is not null && !liveStreamCts.IsCancellationRequested;
    public string ActiveSliceMetricsText => SliceMetricsText.Text ?? "";
    public string ActiveStatusIndicator => StatusIndicatorText.Text ?? "";
    public int Stage1ProvenanceCount => Stage1ProvenancePanel.Children.Count;
    public int Stage1OptionCount => Stage1OptionsPanel.Children.Count;
    public bool IsWallShearSelected => LayerWallShearToggle.IsChecked == true;

    public void BindController(
        WorkbenchController targetController,
        Action<StatusReport>? reportStatus = null,
        Action? toggleManualWorkbench = null)
    {
        controller = targetController ?? throw new ArgumentNullException(nameof(targetController));
        if (reportStatus is not null) OnStatusReported = reportStatus;
        if (toggleManualWorkbench is not null) OnToggleManualWorkbench = toggleManualWorkbench;
        SyncFromController();
    }

    /// <summary>Synchronizes Studio state, receipts, proof gates, local evaluation, and persisted <c>Envelope.Studio</c> with the shared controller.</summary>
    public void SyncFromController()
    {
        if (controller is null)
        {
            RefreshAllSurfaces();
            return;
        }

        var inspection = controller.Inspection;
        if (inspection is null)
        {
            ProjectTitleText.Text = "CFD Studio";
            RevisionChipText.Text = "No wing";
            latestLocalEval = null;
            latestNarrative = null;
            lastObservedSurfaceHash = null;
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

        // Restore persisted Studio session if present in Envelope.Studio
        StudioSessionRecord? persisted = null;
        try { persisted = controller.ActiveSession.ReadStudioSession(); }
        catch (ContractError) { persisted = null; }

        if (persisted is not null)
        {
            if (persisted.FoilReqs.Count > 0)
            {
                var parsedReq = FoilReq2Parser.Parse(StudioRecords.JoinChunks(persisted.FoilReqs[^1].DslLines));
                if (parsedReq.IsValid && parsedReq.Document is not null)
                    activeFoilReq = parsedReq.Document;
            }
            if (streamEntries.Count == 0 && persisted.Turns.Count > 0)
            {
                foreach (var turn in persisted.Turns)
                {
                    string cmd = StudioRecords.JoinChunks(turn.BodyLines);
                    streamEntries.Add(new StudioStreamEntry(
                        turn.TurnId,
                        turn.Kind,
                        cmd,
                        turn.ReceiptSummary ?? cmd,
                        turn.SurfaceHash is { Length: >= 8 } h ? h[..8] : null,
                        CanUndo: controller.CanUndo));
                }
            }
        }

        bool hadPreviousHash = lastObservedSurfaceHash is not null;
        bool geometryChanged = !string.Equals(lastObservedSurfaceHash, surfaceHash, StringComparison.Ordinal);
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

        // Mark flow bundle stale if active geometry moved past the flow bundle's surface hash
        bool bundleStale = latestFlowBundle is not null &&
                           !string.Equals(latestFlowBundle.Provenance.SurfaceHash, surfaceHash, StringComparison.Ordinal);
        FlowViewport.IsFlowStale = bundleStale;

        if (geometryChanged || latestLocalEval is null || !string.Equals(latestLocalEval.SurfaceHash, surfaceHash, StringComparison.Ordinal))
        {
            if (localEvalCache.TryGetValue(surfaceHash, out var cachedEval))
            {
                latestLocalEval = cachedEval;
                if (cachedEval.Stiffness is not null)
                    FlowViewport.StiffnessGhost = cachedEval.Stiffness;
                RebuildNarrative();
            }
            else if (IsVisible)
            {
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
        LiveRunStrip.IsVisible = state == StudioUxState.Running;

        if (state == StudioUxState.Error && !string.IsNullOrWhiteSpace(detail))
            ErrorBannerText.Text = SanitizeUserText(detail);
        else if (state == StudioUxState.Stale)
            StaleBannerText.Text = detail is { Length: > 0 } ? SanitizeUserText(detail) : StudioCopy.StaleFlowCaption;

        EmptyWelcomeCard.IsVisible = state == StudioUxState.Empty && streamEntries.Count == 0 && !hasWing;
        Stage1GrillCard.IsVisible = state == StudioUxState.Grilling;
        Stage2GrillCard.IsVisible = state == StudioUxState.CfdGrilling;

        FlowViewport.IsLoading = state == StudioUxState.Running;
        FlowViewport.IsFlowStale = state == StudioUxState.Stale ||
            (latestFlowBundle is not null &&
             controller?.Inspection is { } insp &&
             !string.Equals(latestFlowBundle.Provenance.SurfaceHash, insp.Authored.Binding.SurfaceHash, StringComparison.Ordinal));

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

        if (state == StudioUxState.Grilling)
            RefreshStage1GrillCard();
        else if (state == StudioUxState.CfdGrilling)
            RefreshStage2GrillCard();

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
        latestFlowBundle = bundle;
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
        var tel = frame.Telemetry;
        RunIterationText.Text = string.Create(CultureInfo.InvariantCulture,
            $"Iteration {tel.Iteration} · {frame.ElapsedSeconds:0.0} s");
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
            ? string.Create(CultureInfo.InvariantCulture, $"y+ max {yMax:0.00}")
            : "y+ p95 pending";

        if (frame.Snapshot is { } snap)
        {
            latestFlowBundle = snap;
            FlowViewport.Bundle = snap;
            UpdateSliceCardReadout(FlowViewport.SliceEta);
            RebuildNarrative();
        }

        if (UxState != StudioUxState.Running)
            SetUxState(StudioUxState.Running);
    }

    /// <summary>Starts a live 1 Hz monitor over an active OpenFOAM case directory using <see cref="StudioInSituStreamer"/>.</summary>
    public async Task<StudioStreamResult> StartLiveStreamAsync(StudioStreamOptions options, CancellationToken externalCancellation = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        StopLiveStream();
        liveStreamCts = CancellationTokenSource.CreateLinkedTokenSource(externalCancellation);
        SetUxState(StudioUxState.Running);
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
                if (UxState == StudioUxState.Running)
                    SetUxState(latestFlowBundle is not null ? StudioUxState.Complete : StudioUxState.Candidate);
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
            SetUxState(latestFlowBundle is not null ? StudioUxState.Complete : StudioUxState.Candidate);
    }

    /// <summary>Executes one slash command, multi-line fail-fast slash batch, or cohesive plain-English brief.</summary>
    public async Task<StudioCommandOutcome> ExecuteCommandAsync(string? rawInput)
    {
        string normalized = (rawInput ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        HideSlashPalette();
        var batchCommands = StudioSlashCommandParser.SplitBatchCommands(normalized);
        if (batchCommands.Count == 0)
            return new StudioCommandOutcome(false, false, "empty", "Enter a command or plain-English instruction.");

        var sw = Stopwatch.StartNew();

        // Cohesive plain-English brief or Stage 1 / Stage 2 inline reply (single or multi-line).
        if (batchCommands.Count == 1 && !batchCommands[0].StartsWith('/'))
        {
            string briefText = batchCommands[0];
            if (UxState == StudioUxState.CfdGrilling)
                return HandleStage2Answer(briefText, sw);
            if (UxState == StudioUxState.Grilling)
                return HandleStage1CustomAnswer(briefText, sw);

            var plainOutcome = new StudioCommandOutcome(
                true, false, "prompt",
                "Recorded design note. Use /seed, /edit, /grill, /solve, /slice, /compare, or /verdict for deterministic actions.");
            AppendStreamEntry("prompt", briefText, plainOutcome.ReceiptLine);
            PersistTurnToEnvelope("prompt", briefText, plainOutcome.ReceiptLine, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            OnCommandExecuted?.Invoke(plainOutcome);
            return plainOutcome;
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

        if (lowerVerb == "/grill")
        {
            SetUxState(StudioUxState.Grilling);
            var outcome = new StudioCommandOutcome(true, false, "grill", "Opened Stage 1 design brief setup.");
            AppendStreamEntry("slash-command", text, outcome.ReceiptLine);
            PersistTurnToEnvelope("slash-command", text, outcome.ReceiptLine, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            OnCommandExecuted?.Invoke(outcome);
            return outcome;
        }

        if (lowerVerb == "/verdict")
        {
            EvaluateCurrentWingLocally();
            RebuildNarrative();
            SetRightSurface(StudioRightSurface.Verdict);
            var outcome = new StudioCommandOutcome(true, false, "verdict", "Updated 3-part assessment verdict.", RequestedLens: "Verdict");
            AppendStreamEntry("slash-command", text, outcome.ReceiptLine);
            PersistTurnToEnvelope("slash-command", text, outcome.ReceiptLine, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            OnCommandExecuted?.Invoke(outcome);
            return outcome;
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

        StudioCommandOutcome result = parsed.Command switch
        {
            StudioSlashCommand.Seed seed => ExecuteSeedCommand(seed),
            StudioSlashCommand.Edit edit => await ExecuteGeometryEditCommandAsync(edit),
            StudioSlashCommand.Tweak tweak => await ExecuteGeometryEditCommandAsync(tweak),
            StudioSlashCommand.Revert => ExecuteUndoCommand(),
            StudioSlashCommand.Slice slice => ExecuteSliceCommand(slice),
            StudioSlashCommand.Solve solve => ExecuteSolveCommand(solve),
            StudioSlashCommand.Flow flow => ExecuteFlowCommand(flow),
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

        OnStatusReported?.Invoke(new StatusReport(
            SanitizeUserText(result.ReceiptLine),
            result.Succeeded ? ReportKind.Info : ReportKind.Warning));
        OnCommandExecuted?.Invoke(result);
        return result;
    }

    public bool ExecuteUndo()
    {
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
        if (seed.MaxSpanMeters is { } maxSpan) setup.MaxSpanMeters = maxSpan;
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
        if (solve.Action == "stop")
        {
            StopLiveStream();
            return new StudioCommandOutcome(true, false, "solve", "Stopped active simulation monitor.");
        }

        if (solve.Action == "confirm")
            return ConfirmSimReqSetup();

        if (controller?.Inspection is null)
            return new StudioCommandOutcome(false, false, "solve", "Open or seed a foil before configuring a simulation.", RefusalCode: "DOC-EMPTY");

        string rev = $"r{Math.Max(1, controller.CurrentRevisionOrdinal)}";
        string hash = controller.Inspection.Authored.Binding.SurfaceHash ?? new string('0', 64);
        activeSimReqStep = StudioOrchestrator.StartSimReqGrill(rev, hash);
        SetUxState(StudioUxState.CfdGrilling);
        return new StudioCommandOutcome(true, false, "solve", activeSimReqStep.NextQuestion ?? "Simulation setup ready for review.", RequestedLens: "Sim");
    }

    private StudioCommandOutcome ExecuteFlowCommand(StudioSlashCommand.Flow flow)
    {
        var mode = flow.Field switch
        {
            "shear" => StudioFlowFieldMode.WallShear,
            "vcrit" => StudioFlowFieldMode.SurfaceCp,
            _ => StudioFlowFieldMode.SurfaceCp
        };
        ApplyFieldModeSelection(mode, showSurface: true);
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
        EvaluateCurrentWingLocally();
        RebuildNarrative();
        SetRightSurface(StudioRightSurface.Table);
        return new StudioCommandOutcome(
            true, false, "compare",
            cmp.BaseRevision is not null && cmp.ComparedRevision is not null
                ? $"Comparing {cmp.BaseRevision} against {cmp.ComparedRevision}."
                : "Opened local vs 3D CFD comparison table.",
            RequestedLens: "Table");
    }

    private StudioCommandOutcome HandleStage1CustomAnswer(string text, Stopwatch sw)
    {
        if (activeFoilReq is null)
            activeFoilReq = DefaultFoilReq2.Value;

        string receipt = "Recorded design brief preference.";
        string entryKind = "grill-answer";

        var nextQ = activeFoilReq is not null ? StudioOrchestrator.NextFoilReqQuestion(activeFoilReq, stage1History) : null;
        if (activeFoilReq is not null && nextQ is not null)
        {
            string trimmed = text.Trim();
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int choice) &&
                choice >= 1 && choice <= nextQ.Options.Count)
            {
                var chosen = nextQ.Options[choice - 1];
                activeFoilReq = StudioOrchestrator.ResolveFoilReqQuestion(activeFoilReq, nextQ.QuestionId, chosen.OptionId, null);
                stage1History.Add(new GrillResolution(nextQ.QuestionId, "answer", chosen.OptionId, null, FoilReq2Serializer.ComputeContentHash(activeFoilReq), DateTimeOffset.UtcNow));
                RefreshStage1GrillCard();
                PersistFoilReqVersion(activeFoilReq);
                entryKind = "grill-choice";
                receipt = $"Selected option {choice}: {SanitizeUserText(chosen.Label)}.";
            }
            else
            {
                activeFoilReq = StudioOrchestrator.ResolveFoilReqQuestion(activeFoilReq, nextQ.QuestionId, null, text);
                stage1History.Add(new GrillResolution(nextQ.QuestionId, "answer", null, text, FoilReq2Serializer.ComputeContentHash(activeFoilReq), DateTimeOffset.UtcNow));
                RefreshStage1GrillCard();
                PersistFoilReqVersion(activeFoilReq);
            }
        }

        AppendStreamEntry(entryKind, text, receipt);
        PersistTurnToEnvelope(entryKind, text, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        var outcome = new StudioCommandOutcome(true, false, "grill", receipt);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private StudioCommandOutcome HandleStage2Answer(string text, Stopwatch sw)
    {
        string trimmed = text.Trim().ToLowerInvariant();
        if (trimmed is "y" or "yes" && activeSimReqStep?.Ready == true)
            return ConfirmSimReqSetup();

        if (trimmed is "n" or "no")
        {
            activeSimReqStep = null;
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

        string receipt = activeSimReqStep.Ready
            ? "Simulation setup complete and ready to confirm."
            : activeSimReqStep.NextQuestion ?? "Updated simulation setup.";
        AppendStreamEntry("sim-grill", text, receipt);
        PersistTurnToEnvelope("sim-grill", text, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);

        if (activeSimReqStep.Ready && activeSimReqStep.Document is not null)
            PersistSimReqVersion(activeSimReqStep.Document, confirmed: false);

        var outcome = new StudioCommandOutcome(true, false, "solve", receipt);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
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
                DepthRefMeters = 0.45,
                WaterTempC = 15.0
            };
            try
            {
                var eval = StudioOrchestrator.EvaluateLocal(req);
                Dispatcher.UIThread.Post(() =>
                {
                    if (Volatile.Read(ref localEvalGeneration) != gen) return;
                    if (!string.Equals(controller?.Inspection?.Authored.Binding.SurfaceHash, expectedSurfaceHash, StringComparison.Ordinal)) return;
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
                DepthRefMeters = 0.45,
                WaterTempC = 15.0
            };
            latestLocalEval = StudioOrchestrator.EvaluateLocal(req);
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
        var input = StudioOrchestrator.BuildNarrativeInput(latestLocalEval, latestFlowBundle, activeFoilReq, revLabel);
        latestNarrative = StudioNarrativeBuilder.BuildNarrative(input);
    }

    // ---------------------------------------------------------------- Envelope.Studio persistence

    private void PersistTurnToEnvelope(string kind, string body, string receipt, double wallTimeMs, bool mutatedGeometry)
    {
        if (controller?.Inspection is null) return;
        try
        {
            var session = controller.ActiveSession;
            var snap = session.Snapshot();
            var existing = session.ReadStudioSession();
            var now = DateTimeOffset.UtcNow;

            var turn = StudioRecords.CreateTurn(
                kind: kind,
                body: body,
                acceptedId: snap.AcceptedId,
                surfaceHash: snap.SurfaceHash,
                receiptSummary: receipt,
                wallTimeMs: wallTimeMs);

            var turns = (existing?.Turns ?? []).ToList();
            turns.Add(turn);
            if (turns.Count > StudioRecords.MaxTurns)
                turns.RemoveRange(0, turns.Count - StudioRecords.MaxTurns);

            var facts = (existing?.ProofFacts ?? []).ToList();
            if (mutatedGeometry)
            {
                facts.Add(new StudioProofGateFact(
                    Guid.NewGuid().ToString("D"),
                    StudioProofGateIds.P2,
                    StudioProofStatus.Met,
                    now,
                    "Geometry passed shape checks for the active revision.",
                    AcceptedId: snap.AcceptedId,
                    SurfaceHash: snap.SurfaceHash));
            }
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
                ContentHash: ""));

            session.RecordStudioSession(next);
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
            string? parent = reqs.Count > 0 ? reqs[^1].ReqVersionId : null;
            var ver = StudioRecords.CreateFoilReqVersion(doc, $"v{reqs.Count + 1}", parent);
            reqs.Add(ver);

            var facts = (existing?.ProofFacts ?? []).ToList();
            facts.Add(new StudioProofGateFact(
                Guid.NewGuid().ToString("D"),
                StudioProofGateIds.P1,
                StudioProofStatus.Met,
                DateTimeOffset.UtcNow,
                "Design brief recorded.",
                ReqVersionId: ver.ReqVersionId));

            var next = StudioRecords.FinalizeSession(new StudioSessionRecord(
                SessionId: existing?.SessionId ?? Guid.NewGuid().ToString("D"),
                Title: existing?.Title ?? "CFD Studio Session",
                CreatedUtc: existing?.CreatedUtc ?? DateTimeOffset.UtcNow,
                FoilReqs: reqs,
                SimReqs: existing?.SimReqs ?? [],
                Turns: existing?.Turns ?? [],
                ProofFacts: facts,
                ContentHash: ""));
            session.RecordStudioSession(next);
            latestProofState = StudioProofLedger.EvaluateGates(next, snap.SurfaceHash, controller.Inspection.Geometry.Status == GeometryStatus.Certified);
        }
        catch (ContractError)
        {
        }
    }

    private void PersistSimReqVersion(SimReqDocument doc, bool confirmed)
    {
        if (controller?.Inspection is null) return;
        try
        {
            var session = controller.ActiveSession;
            var snap = session.Snapshot();
            var existing = session.ReadStudioSession();
            var sims = (existing?.SimReqs ?? []).ToList();
            if (sims.Count >= StudioRecords.MaxSpecs) return;
            var ver = StudioRecords.CreateSimReqVersion(doc, $"s{sims.Count + 1}", confirmedByUser: confirmed);
            sims.Add(ver);

            var facts = (existing?.ProofFacts ?? []).ToList();
            facts.Add(new StudioProofGateFact(
                Guid.NewGuid().ToString("D"),
                StudioProofGateIds.P3,
                confirmed ? StudioProofStatus.Met : StudioProofStatus.Clarifying,
                DateTimeOffset.UtcNow,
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
                ContentHash: ""));
            session.RecordStudioSession(next);
            latestProofState = StudioProofLedger.EvaluateGates(next, snap.SurfaceHash, controller.Inspection.Geometry.Status == GeometryStatus.Certified);
        }
        catch (ContractError)
        {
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
    }

    private void WireInteractions()
    {
        SwitchWorkbenchButton.Click += (_, _) => OnToggleManualWorkbench?.Invoke();

        ModeFlow3DButton.Click += (_, _) => { if (!syncingControls) SetRightSurface(StudioRightSurface.Flow3D); };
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
        DismissOfflineButton.Click += (_, _) =>
        {
            offlineDismissed = true;
            SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);
        };
        StopRunButton.Click += (_, _) => StopLiveStream();

        StarterSeedRaceButton.Click += async (_, _) => await ExecuteCommandAsync("/seed wingfoil-race");
        StarterSeedSurfButton.Click += async (_, _) => await ExecuteCommandAsync("/seed surf");
        StarterGrillButton.Click += async (_, _) => await ExecuteCommandAsync("/grill");

        Stage1SeedFromBriefButton.Click += async (_, _) =>
        {
            string purpose = activeFoilReq?.Brief.Discipline.Replace('_', '-') ?? "wingfoil-race";
            await ExecuteCommandAsync($"/seed {purpose}");
        };
        Stage1DismissButton.Click += (_, _) => SetUxState(controller?.Inspection is not null ? StudioUxState.Candidate : StudioUxState.Empty);

        Stage2QuickAnswerButton.Click += async (_, _) =>
            await ExecuteCommandAsync("25 kn holding 90 kg at 45 cm depth in salt water at 15 C");
        Stage2ConfirmRunButton.Click += (_, _) => _ = ConfirmSimReqSetup();

        CommandInputBox.TextChanged += (_, _) => OnCommandInputTextUpdated();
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
            ApplyFieldModeSelection(StudioFlowFieldMode.SurfaceCp, showSurface: LayerSurfaceCpToggle.IsChecked == true);
        };
        LayerWallShearToggle.Click += (_, _) =>
        {
            if (syncingControls) return;
            ApplyFieldModeSelection(StudioFlowFieldMode.WallShear, showSurface: LayerWallShearToggle.IsChecked == true);
        };
        LayerYPlusWallToggle.Click += (_, _) =>
        {
            if (syncingControls) return;
            ApplyFieldModeSelection(StudioFlowFieldMode.YPlusWall, showSurface: LayerYPlusWallToggle.IsChecked == true);
        };
        LayerStreamlinesToggle.Click += (_, _) => FlowViewport.ShowStreamlines = LayerStreamlinesToggle.IsChecked == true;
        LayerTipVortexToggle.Click += (_, _) => FlowViewport.ShowTipVortex = LayerTipVortexToggle.IsChecked == true;
        LayerDeflectionGhostToggle.Click += (_, _) => FlowViewport.ShowDeflectionGhost = LayerDeflectionGhostToggle.IsChecked == true;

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
        FlowViewport.OnRenderFailed = ex => SetUxState(StudioUxState.Error, StudioCopy.ErrorViewportCaption);
        FlowViewport.OnHotspotSelected = pin =>
        {
            if (pin is not null)
            {
                SetSliceEta(pin.Eta);
                OnStatusReported?.Invoke(new StatusReport($"{pin.Title}: {pin.Detail}"));
            }
        };
    }

    private void OnCommandInputTextUpdated()
    {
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
            if (v is Button or ToggleButton or TextBox or Slider or ScrollBar)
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

    private void UpdatePromptChrome()
    {
        bool hasWing = controller?.Inspection is not null;
        string revBase = hasWing ? $"r{Math.Max(1, controller!.CurrentRevisionOrdinal)}" : "new";
        bool isGrilling = UxState is StudioUxState.Grilling or StudioUxState.CfdGrilling;
        PromptPrefixText.Text = isGrilling ? $"{revBase} ? \u276F" : $"{revBase} \u276F";

        string text = CommandInputBox.Text ?? "";
        bool isMultiline = text.Contains('\n') || text.Contains('\r');
        bool isFocused = CommandInputBox.IsFocused;
        LiveTailRail.Classes.Set("multiline", isMultiline);
        LiveTailRail.Classes.Set("focused", isFocused);

        if (string.IsNullOrEmpty(text))
        {
            TerminalStatusText.Text = StudioCopy.TerminalStatusIdle;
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

        if (e.Key is Key.Up or Key.Down)
        {
            if (SlashPalettePopup.IsVisible && activePaletteMatches.Count > 0 && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                int delta = e.Key == Key.Up ? -1 : 1;
                selectedPaletteIndex = (selectedPaletteIndex + delta + activePaletteMatches.Count) % activePaletteMatches.Count;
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

        if (e.Key == Key.Enter)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                return; // Let native AcceptsReturn="True" insert the newline.

            if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                InsertNewlineAtCaret();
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

    private async Task SubmitCommandInputAsync()
    {
        string text = CommandInputBox.Text ?? "";
        if (!string.IsNullOrWhiteSpace(text))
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
        await ExecuteCommandAsync(text);
        ScrollToTailAndFocus();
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

        SlashPaletteItems.Children.Clear();
        for (int i = 0; i < matches.Length; i++)
        {
            var item = matches[i];
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var verb = new TextBlock { Text = item.Verb, Classes = { "pnl-head" } };
            verb.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
            verb.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("PrimaryBrush"));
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
    }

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
    }

    private void AppendStreamEntry(
        string kind,
        string commandOrPrompt,
        string summary,
        string? hashOrDelta = null,
        bool canUndo = false,
        string? repairCommand = null,
        string? repairLabel = null)
    {
        var entry = new StudioStreamEntry(
            Guid.NewGuid().ToString("D"),
            kind,
            commandOrPrompt,
            summary,
            hashOrDelta,
            canUndo,
            repairCommand,
            repairLabel);
        streamEntries.Add(entry);
        EmptyWelcomeCard.IsVisible = false;
        RebuildStreamLog();
    }

    private void RebuildStreamLog()
    {
        StreamItemsPanel.Children.Clear();
        foreach (var entry in streamEntries)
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

            var cmdText = new TextBlock { Text = entry.CommandOrPrompt, Classes = { "pnl-head" }, TextWrapping = TextWrapping.Wrap };
            cmdText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
            Grid.SetColumn(cmdText, 1);

            promptGrid.Children.Add(glyph);
            promptGrid.Children.Add(cmdText);
            block.Children.Add(promptGrid);

            // 1-line deterministic receipt + hash/delta + quiet inline Undo / Repair actions (0 horizontal rules).
            var receiptGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var receiptStack = new StackPanel();
            receiptStack.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

            var summaryText = new TextBlock { Text = "\u25B8 " + entry.Summary, Classes = { "pnl-note" }, TextWrapping = TextWrapping.Wrap };
            if (entry.Kind == "refusal")
                summaryText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("WarningBrush"));
            receiptStack.Children.Add(summaryText);

            if (!string.IsNullOrWhiteSpace(entry.HashOrDelta))
            {
                var hashText = new TextBlock { Text = entry.HashOrDelta, Classes = { "caption" } };
                hashText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
                receiptStack.Children.Add(hashText);
            }

            Grid.SetColumn(receiptStack, 0);
            receiptGrid.Children.Add(receiptStack);

            var actionStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            actionStack.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

            if (entry.CanUndo)
            {
                var undoBtn = new Button { Content = "Undo", Classes = { "cli-term-action" } };
                AutomationProperties.SetName(undoBtn, "Undo geometry change");
                undoBtn.Click += (_, _) => ExecuteUndo();
                actionStack.Children.Add(undoBtn);
            }

            if (!string.IsNullOrWhiteSpace(entry.RepairCommand))
            {
                var repairBtn = new Button { Content = entry.RepairLabel ?? "Apply repair", Classes = { "cli-term-action" } };
                string repairCmd = entry.RepairCommand;
                repairBtn.Click += async (_, _) => await ExecuteCommandAsync(repairCmd);
                actionStack.Children.Add(repairBtn);
            }

            Grid.SetColumn(actionStack, 1);
            receiptGrid.Children.Add(actionStack);
            block.Children.Add(receiptGrid);

            StreamItemsPanel.Children.Add(block);
        }
    }

    private void RefreshAllSurfaces()
    {
        ProofSummaryText.Text = latestProofState?.Headline ?? "0 of 5 proof gates settled";
        UpdatePromptChrome();
        UpdateCameraPresetButtons(FlowViewport.CameraPreset);
        UpdateSliceCardReadout(FlowViewport.SliceEta);
        if (Stage1GrillCard.IsVisible) RefreshStage1GrillCard();
        if (Stage2GrillCard.IsVisible) RefreshStage2GrillCard();
        if (ActiveRightSurface == StudioRightSurface.Table) RefreshTableSurface();
        if (ActiveRightSurface == StudioRightSurface.Verdict) RefreshVerdictSurface();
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
        foreach (var (btn, preset) in pairs)
        {
            if (preset == active) btn.Classes.Add("primary");
            else btn.Classes.Remove("primary");
        }
    }

    /// <summary>
    /// Compiles and M4-lints the active <see cref="SimReqDocument"/> against the current accepted revision before
    /// stamping P3 as Met. Refuses cleanly without stamping P3 when stale or unsafe, and keeps UX state honest
    /// (does not fake a Running state until a live stream starts).
    /// </summary>
    public StudioCommandOutcome ConfirmSimReqSetup()
    {
        if (controller?.Inspection is null)
            return FailSimReqConfirm("Open or seed a foil before confirming simulation setup.", "DOC-EMPTY");
        if (activeSimReqStep?.Document is not { } doc)
            return FailSimReqConfirm("Complete simulation setup questions before confirming.", "STU-SIMREQ-INCOMPLETE");

        var sw = Stopwatch.StartNew();
        SessionView snap;
        try { snap = controller.ActiveSession.Snapshot(); }
        catch (ContractError ex) { return FailSimReqConfirm(SanitizeUserText(ex.Reason ?? ex.Message), ex.Code); }

        var compiled = SimReqCompiler.Compile(doc, snap.Source, snap.AcceptedId);
        if (!compiled.Succeeded)
            return FailSimReqConfirm(SanitizeUserText(compiled.ErrorMessage ?? "Simulation setup could not be compiled for the active revision."), compiled.ErrorCode ?? "STU-SIMREQ-COMPILE");

        try
        {
            foreach (var c in compiled.Cases)
            {
                var files = OpenFoamCaseEmitter.EmitCaseFiles(c);
                OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);
            }
        }
        catch (ContractError ex)
        {
            return FailSimReqConfirm(SanitizeUserText(ex.Reason ?? ex.Message), ex.Code);
        }

        PersistSimReqVersion(doc, confirmed: true);
        string receipt = string.Create(
            CultureInfo.InvariantCulture,
            $"Simulation setup confirmed: compiled {compiled.Cases.Count} OpenFOAM case(s) and passed safety checks.");
        AppendStreamEntry("sim-confirm", "/solve confirm", receipt);
        PersistTurnToEnvelope("sim-confirm", "/solve confirm", receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        SetUxState(latestFlowBundle is not null ? StudioUxState.Complete : StudioUxState.Candidate);
        RefreshAllSurfaces();
        OnStatusReported?.Invoke(new StatusReport(receipt));
        var outcome = new StudioCommandOutcome(true, false, "solve-confirm", receipt, AcceptedId: snap.AcceptedId, SurfaceHash: snap.SurfaceHash);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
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

        var slice = ResolveSlice(eta);
        if (slice is null)
        {
            SliceMetricsText.Text = latestLocalEval is { } local
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Local wing: span {local.SpanMeters * 1000.0:0} mm · Cl {local.Cl:0.00} · AR {local.AspectRatio:0.00}")
                : "No section slice data loaded.";
            return;
        }

        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Station η {slice.Eta:+0.00;-0.00;0.00} · chord {slice.ChordMeters * 1000.0:0.0} mm · {slice.ProfileId}");
        if (slice.MinCp is { } minCp) sb.Append(CultureInfo.InvariantCulture, $" · min Cp {minCp:0.00}");
        if (slice.MinVCritKnots is { } vCrit) sb.Append(CultureInfo.InvariantCulture, $" · Vcrit {vCrit:0.0} kn");
        if (slice.MinCfX is { } cfx) sb.Append(CultureInfo.InvariantCulture, $" · min Cf,x {cfx:0.0000}");
        if (slice.HasShearReversal) sb.Append(" · shear reversal");
        SliceMetricsText.Text = sb.ToString();
    }

    private FlowSectionSlice? ResolveSlice(double eta)
    {
        if (latestFlowBundle is null) return null;
        if (latestFlowBundle.SectionSlices.Count > 0)
        {
            var preset = latestFlowBundle.SectionSlices.MinBy(s => Math.Abs(s.Eta - eta));
            if (preset is not null && Math.Abs(preset.Eta - eta) <= 1e-3)
                return preset;
        }
        if (latestFlowBundle.SurfaceSamples.Count > 0)
        {
            try
            {
                return FlowArtifactExtractor.SliceAt(latestFlowBundle, eta, BuildProfileStations());
            }
            catch (ContractError)
            {
                // Fall back to nearest pre-baked slice when samples lack off-root coordinates.
            }
        }
        return latestFlowBundle.SectionSlices.Count > 0
            ? latestFlowBundle.SectionSlices.MinBy(s => Math.Abs(s.Eta - eta))
            : null;
    }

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
                string qId = question.QuestionId;
                string oId = opt.OptionId;
                optBtn.Click += (_, _) =>
                {
                    activeFoilReq = StudioOrchestrator.ResolveFoilReqQuestion(activeFoilReq, qId, oId);
                    stage1History.Add(new GrillResolution(qId, "answer", oId, null, FoilReq2Serializer.ComputeContentHash(activeFoilReq), DateTimeOffset.UtcNow));
                    PersistFoilReqVersion(activeFoilReq);
                    AppendStreamEntry("grill-choice", label, "Updated design brief.");
                    RefreshStage1GrillCard();
                };
                Stage1OptionsPanel.Children.Add(optBtn);
            }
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

        Stage2QuestionText.Text = activeSimReqStep.Ready
            ? "Simulation setup is ready to confirm. Type y to confirm or n to close."
            : SanitizeUserText(activeSimReqStep.NextQuestion ?? "Enter simulation speed, trim, depth, and water temperature.");

        var d = activeSimReqStep.Draft;
        Stage2DraftSummaryText.Text =
            $"Speed: {d.Speed?.Format() ?? "pending"} · " +
            $"Trim: {(d.Trim is not null ? $"{d.TrimKind}({d.Trim.Format()})" : "pending")} · " +
            $"Depth: {(d.DepthUnknown ? "unknown" : d.Depth?.Format() ?? "pending")} · " +
            $"Water: {d.WaterKind ?? "pending"} {d.WaterTemp?.Format() ?? ""}".Trim();

        Stage2DefaultsPanel.Children.Clear();
        foreach (string defLine in activeSimReqStep.Defaulted)
        {
            Stage2DefaultsPanel.Children.Add(new TextBlock { Text = "• " + SanitizeUserText(defLine), Classes = { "pnl-note" } });
        }

        Stage2ConfirmRunButton.IsEnabled = activeSimReqStep.Ready;
    }

    private void RefreshTableSurface()
    {
        // 1. Active Slice Station Readings
        TableSliceRows.Children.Clear();
        var slice = ResolveSlice(FlowViewport.SliceEta);
        if (slice is null)
        {
            TableSliceRows.Children.Add(new TextBlock { Text = "No 3D section slice loaded yet.", Classes = { "pnl-note" } });
        }
        else
        {
            AddKeyValueRow(TableSliceRows, "Normalized span η", string.Create(CultureInfo.InvariantCulture, $"{slice.Eta:+0.00;-0.00;0.00}"));
            AddKeyValueRow(TableSliceRows, "Span coordinate", string.Create(CultureInfo.InvariantCulture, $"{slice.SpanMeters * 1000.0:0.0} mm"));
            AddKeyValueRow(TableSliceRows, "Local chord", string.Create(CultureInfo.InvariantCulture, $"{slice.ChordMeters * 1000.0:0.0} mm"));
            AddKeyValueRow(TableSliceRows, "Governing profile", slice.ProfileId);
            AddKeyValueRow(TableSliceRows, "Minimum Cp", slice.MinCp is { } cp ? string.Create(CultureInfo.InvariantCulture, $"{cp:0.000}") : "No data");
            AddKeyValueRow(TableSliceRows, "Inception speed", slice.MinVCritKnots is { } vc ? string.Create(CultureInfo.InvariantCulture, $"{vc:0.0} kn") : "No data");
            AddKeyValueRow(TableSliceRows, "Minimum wall shear Cf,x", slice.MinCfX is { } cf ? string.Create(CultureInfo.InvariantCulture, $"{cf:0.0000}") : "No data");
            AddKeyValueRow(TableSliceRows, "Shear reversal", slice.HasShearReversal ? "Detected" : "None");
        }

        // 2. Causality Hotspot Pins
        TableHotspotRows.Children.Clear();
        if (latestFlowBundle is not { HotspotPins.Count: > 0 })
        {
            TableHotspotRows.Children.Add(new TextBlock { Text = "No 3D flow causality hotspots loaded.", Classes = { "pnl-note" } });
        }
        else
        {
            foreach (var pin in latestFlowBundle.HotspotPins)
            {
                string metric = string.Create(CultureInfo.InvariantCulture, $"{pin.Value:0.00} {pin.Unit} at η {pin.Eta:+0.00;-0.00;0.00}, x/c {pin.XOverC * 100.0:0}%");
                AddKeyValueRow(TableHotspotRows, SanitizeUserText(pin.Title), $"{metric} · {pin.SuggestedCommand}");
            }
        }

        // 3. Local vs 3D CFD Comparison (explicit delta = f_CFD - f_local, never averaged)
        TableComparisonRows.Children.Clear();
        if (latestNarrative is { GoalEvaluations.Count: > 0 })
        {
            foreach (var row in latestNarrative.GoalEvaluations)
            {
                string right = $"Target: {row.TargetDisplay}" +
                               (row.LocalValueDisplay is not null ? $" | Local: {row.LocalValueDisplay}" : "") +
                               (row.CfdValueDisplay is not null ? $" | 3D CFD: {row.CfdValueDisplay}" : "") +
                               (row.DiscrepancyDisplay is not null ? $" | δ: {row.DiscrepancyDisplay}" : "") +
                               $" [{row.Status}]";
                AddKeyValueRow(TableComparisonRows, row.GoalName, right);
            }
        }
        else if (latestLocalEval is { } loc)
        {
            AddKeyValueRow(TableComparisonRows, "Local lift coefficient Cl", string.Create(CultureInfo.InvariantCulture, $"{loc.Cl:0.000}"));
            AddKeyValueRow(TableComparisonRows, "Local glide ratio L/D", loc.GlideLd is { } ld ? string.Create(CultureInfo.InvariantCulture, $"{ld:0.0}") : "Pending");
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
    }

    private void RefreshVerdictSurface()
    {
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

            var applyBtn = new Button
            {
                Content = "Apply",
                Classes = { "primary" },
                VerticalAlignment = VerticalAlignment.Center
            };
            applyBtn.Bind(Button.MinHeightProperty, this.GetResourceObservable("CompactTargetSize"));
            applyBtn.Bind(Button.PaddingProperty, this.GetResourceObservable("ModeBarButtonPadding"));
            applyBtn.Bind(Button.MarginProperty, this.GetResourceObservable("StatusActionGap"));
            AutomationProperties.SetName(applyBtn, $"Apply {action.Command}");
            string cmd = action.Command;
            applyBtn.Click += async (_, _) => await ExecuteCommandAsync(cmd);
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
}
