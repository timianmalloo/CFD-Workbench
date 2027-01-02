using CfdWorkbench.Analysis.Export;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Cli;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Results;
using CfdWorkbench.Persistence;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Threading;

namespace CfdWorkbench.Desktop;

public sealed record DisplayPoint(double Eta, double NormalizedX, bool Upper, PlacedPointEnclosure Enclosure)
{
    public double X => (Enclosure.X.Lower + Enclosure.X.Upper) / 2;
    public double Y => (Enclosure.Y.Lower + Enclosure.Y.Upper) / 2;
    public double Z => (Enclosure.Z.Lower + Enclosure.Z.Upper) / 2;
}

public sealed record DisplayFrame(IReadOnlyList<DisplayPoint> Points, SectionEnclosure CenterSection,
    double InteriorEta, double ElapsedMilliseconds, string SourceHash, string Provenance);

public sealed record SectionReportLine(string Label, string Value);

/// <summary>One catalog row or one My-sections entry. DLG passes it to preview and Replace; this track draws no dialog.</summary>
public abstract record CatalogChoice
{
    public sealed record Catalog(CatalogEntry Entry) : CatalogChoice;
    public sealed record Mine(LibraryEntry Entry) : CatalogChoice;
    public sealed record Damaged(string File, string Reason) : CatalogChoice;
}

/// <summary>What <see cref="WorkbenchController.OpenCatalog"/> last read. Choosable rows have coordinates and no disabled reason.</summary>
public sealed record CatalogSnapshot(
    IReadOnlyList<CatalogEntry> Entries,
    IReadOnlyList<LibraryEntry> Mine,
    int Choosable,
    int Disabled,
    int Problems,
    string Outcome)
{
    public string? FailureCause { get; init; }
    public IReadOnlyList<(string File, string Reason)> ProblemRows { get; init; } = [];
}

public enum GestureState { Idle, Pressed, Dragging, Nudging, Busy }
public enum GestureInput { Pointer, Keyboard, Typed }
public enum GestureEnd { Release, KeyUp, Escape, CaptureLost, FocusLost, Deactivated, Save, Close, Open, New }
public enum NudgeModifier { Command, Plain, Shift }

/// <summary>A view whose full rebuild a gesture frame pays: the shell's panes, or the model area's views.</summary>
public enum ViewRefresh { Panes, ModelArea }

/// <summary>The fewest and the most of one thing a held frame did, over the gesture's complete held frames.</summary>
public readonly record struct FrameCount(int Min, int Max)
{
    public override string ToString() => Min == Max ? Min.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{Min}-{Max}");
}

/// <summary>
/// What each steady held frame of a gesture (a held frame after a held frame) fanned out to (GESTURE-FRAME-BROADCAST-FANOUT):
/// broadcasts, selection changes, pane and model-area rebuilds and surface requests, and the p95 of a frame's summed
/// <c>Notify</c> time. A frame runs from its flush to the next flush; the last frame is open at the end, so it is not counted.
/// </summary>
public sealed record GestureFanout(int HeldFrames, FrameCount Notifies, FrameCount SelectionChanges, FrameCount PaneRefreshes,
    FrameCount ModelAreaRefreshes, FrameCount SurfaceRequests, double NotifyP95Ms)
{
    internal static GestureFanout? Of(IReadOnlyList<FanoutWindow> frames)
    {
        if (frames.Count == 0) return null;
        FrameCount Range(Func<FanoutWindow, int> part) => new(frames.Min(part), frames.Max(part));
        var notifyMs = frames.Select(frame => frame.NotifyMilliseconds).Order().ToArray();
        return new(frames.Count, Range(frame => frame.Notifies), Range(frame => frame.SelectionChanges),
            Range(frame => frame.PaneRefreshes), Range(frame => frame.ModelAreaRefreshes), Range(frame => frame.SurfaceRequests),
            notifyMs[(int)Math.Ceiling(notifyMs.Length * 0.95) - 1]);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"held {HeldFrames}: notify {Notifies}, selection {SelectionChanges}, panes {PaneRefreshes}, model area {ModelAreaRefreshes}, surface {SurfaceRequests}, notify p95 {NotifyP95Ms:F2} ms");
}

/// <summary>One gesture frame's counts while it is open.</summary>
internal sealed class FanoutWindow
{
    public bool Held { get; set; }
    public bool AfterHeld { get; init; }
    public int Notifies { get; set; }
    public int SelectionChanges { get; set; }
    public int PaneRefreshes { get; set; }
    public int ModelAreaRefreshes { get; set; }
    public int SurfaceRequests { get; set; }
    public double NotifyMilliseconds { get; set; }
}

/// <summary>The member that stops a group move: <see cref="Kind"/> is a <see cref="GestureLimitKind"/> name, "Neighbour" or "Domain".</summary>
public sealed record GroupBinding(PointRef Point, string Kind);
public enum EntryOrigin { Properties, Plan, Side, Browser, Palette, Recovery }

/// <summary>One section visit. The draft's cursor bytes are the only preview source.</summary>
public sealed record SectionMode(SectionDraftView Draft, byte[] BaseBytes, EntryOrigin Origin,
    SessionAssessment? Assessment = null, string? FinishReason = null)
{
    public bool IsDirty => !Draft.Bytes.AsSpan().SequenceEqual(BaseBytes);
    public bool CanFinish => IsDirty && Assessment?.Status == GeometryStatus.Certified;
    public SectionStepReport? LastReport => Draft.Last;
}

/// <summary>Plan coordinates are metres; screen distance is used only for gesture activation.</summary>
public sealed record PlanCamera(double PixelsPerMeter = 1000, double PanSpanPixels = 0, double PanAftPixels = 0);

public abstract record GestureOutcome
{
    public sealed record Committed(string AcceptedId, string Report) : GestureOutcome;
    public sealed record Refused(string Code, string Copy) : GestureOutcome;
    public sealed record Cancelled(string Copy) : GestureOutcome;
    public sealed record NoChange : GestureOutcome;
}

public abstract record CommitOutcome
{
    public sealed record Committed(string AcceptedId, string Report) : CommitOutcome
    {
        public PointRef? SelectPoint { get; init; }
        public bool ClearPointSelection { get; init; }
        /// <summary>A selection the command leaves behind that is not a point: the promoted station, the left neighbour of a removal (S1).</summary>
        public Selection? SelectItem { get; init; }
        /// <summary>Structured max deviation text for point commands (F-42: avoids regex parsing of English report copy).</summary>
        public string? MaxDeviationText { get; init; }
    }
    public sealed record Refused(string Code, string Copy) : CommitOutcome
    {
        /// <summary>Structured maximum legal move magnitude in the field's display unit (F-42: avoids regex parsing in PropertiesPane).</summary>
        public double? MaxMoveAmount { get; init; }
        /// <summary>Structured limiting bound in metres (e.g. max feasible tip radius on <c>DSL-TIP-RADIUS-BOUNDS</c>).</summary>
        public double? LimitMeters { get; init; }
    }
}

/// <summary>Label/value view of the open draft's construction, import, and thickness reports.</summary>
public sealed record SectionReport(string Kind, IReadOnlyList<SectionReportLine> Lines, bool Certified)
{
    public static SectionReport? Create(SessionAssessment assessment)
    {
        var lines = new List<SectionReportLine>();
        var kinds = new List<string>();
        if (assessment.Construction is { } construction)
        {
            kinds.Add("construction");
            lines.Add(new("Max deviation", FormatNumber(construction.MaxDeviation)));
            lines.Add(new("Tolerance", FormatTolerance(construction.Tolerance)));
            lines.Add(new("Vertex count", construction.VertexCount.ToString(CultureInfo.InvariantCulture)));
        }
        if (assessment.ImportReport is { } import)
        {
            kinds.Add("import");
            lines.Add(new("Max residual", FormatNumber(import.MaxResidual)));
            lines.Add(new("Vertex count", import.VertexCount.ToString(CultureInfo.InvariantCulture)));
            lines.Add(new("Accepted", import.Accepted ? "yes" : "no"));
            lines.Add(new("Provenance", import.Provenance));
        }
        if (assessment.Thickness is { } thickness)
        {
            kinds.Add("thickness");
            lines.Add(new("Target η", JoinNumbers(thickness.TargetEta)));
            lines.Add(new("Target t/c", JoinNumbers(thickness.TargetThickness)));
            lines.Add(new("Residuals", JoinNumbers(thickness.Residuals)));
            lines.Add(new("Affected η",
                thickness.AffectedEtaStart.ToString("G6", CultureInfo.InvariantCulture) + "–" +
                thickness.AffectedEtaEnd.ToString("G6", CultureInfo.InvariantCulture)));
        }
        if (assessment.Status != GeometryStatus.Certified)
        {
            if (kinds.Count == 0) kinds.Add("refused");
            string reason = assessment.Diagnostics.Count == 0
                ? assessment.Code
                : string.Join(" ", assessment.Diagnostics.Select(item =>
                    string.IsNullOrWhiteSpace(item.Reason) ? item.Code : item.Reason));
            lines.Add(new("Refusal", reason));
        }
        return lines.Count == 0 ? null : new(string.Join('+', kinds), lines, assessment.Status == GeometryStatus.Certified);
    }

    private static string FormatNumber(double value) => value.ToString("G17", CultureInfo.InvariantCulture);

    private static string FormatTolerance(double? tolerance) =>
        tolerance is not double value ? "not set" :
        value == 1e-4 ? "1e-4" :
        value.ToString("G17", CultureInfo.InvariantCulture);

    private static string JoinNumbers(IReadOnlyList<double> values) =>
        values.Count == 0 ? "none" : string.Join(", ", values.Select(value => value.ToString("G6", CultureInfo.InvariantCulture)));
}

/// <summary>One adapter over the core session, certificate and store. The viewport owns no source model.</summary>
public sealed class WorkbenchController : IDisposable
{
    private AuthoringSession session = new();
    private IProjectStore store;
    private readonly Func<AuthoringSession, IProjectStore> storeFactory;
    private readonly Func<long, Task>? sectionAssessmentGate;
    // Test seam (CTL): runs on the thread a section step applies on, before Core's patch; it may hold the step, never replace it.
    private readonly Action<long>? sectionStepGate;
    private readonly SectionLibrary? sections;
    private readonly Action<int>? previewGate;
    private readonly Action? libraryGate;
    private int previewTicket;
    private int previewBusy;
    private CatalogChoice? previewWaiting;
    private ReplaceScope previewWaitingScope;
    private int previewWaitingTicket;
    private string? previewDraftId;
    private long previewGeneration;
    private readonly Dictionary<string, string> replaceNames = new(StringComparer.Ordinal);
    private IReadOnlyList<CatalogEntry>? catalogRows;
    private SessionDraft? draft;
    private AuthoredProjection? draftProjection;
    private string? projectedDraftId;
    private long projectedDraftGeneration;
    private SessionAssessment? currentAssessment;
    private CancellationTokenSource? activeSampling;
    private long stateVersion;
    private double interiorEta = .5;
    private string? expectedDiskSha;
    private byte[]? uncertainImage;
    private string? uncertainPath;
    private string? uncertainDraftId, uncertainAcceptedId;
    private long uncertainDraftGeneration;
    private string? savedDraftId, savedAcceptedId;
    private long savedDraftGeneration;
    private int saving;
    private DisplayFrame? acceptedFrame;
    private bool disposed;
    private bool draftInputValid = true;
    private readonly Dictionary<int, (SectionKey Key, ProfileView View)> sectionViews = new();
    private CancellationTokenSource? sectionAssessmentCancellation;
    private long sectionAssessmentTicket;
    // §7 Concurrency (release-freeze, 2026-10-04): a step's Core patch took 173-219 ms on the UI thread at load 34, and
    // Readiness_SectionStepApply_Under5Ms missed (55.7 ms), so steps, undo and redo apply on the thread pool. They queue:
    // each runs after the one before it has landed, so none is dropped and each names the generation current when it runs.
    private Task sectionStepTail = Task.CompletedTask;
    private Task sectionAssessmentCall = Task.CompletedTask;
    private int sectionStepsPending;
    private const string SectionChecking = "Checking…";
    // Certificate Finish showed before a step published "Checking…". A refusal leaves the bytes
    // unchanged, so Finish keeps it until the re-check returns. A later queued step must not
    // overwrite this with the placeholder. Cleared when a step lands and when the editor exits.
    private SectionMode? sectionBeforeChecking;

    private long openRequestGeneration;
    private bool isNotifying;
    private Selection? queuedSelection;
    private PointRef? gesturePoint;
    private PointView? gestureOrigin;
    private GestureInput? gestureInput;
    private (double Span, double Aft)? pendingGestureTarget;
    private bool gestureFrameScheduled;
    private readonly List<double> gestureUpdateTimes = new();
    private readonly List<double> gestureEstimateTimes = new();
    private readonly List<string> gestureEstimateErrors = new();
    /// <summary>The estimate a gesture frame computes; a check replaces it to fail one frame.</summary>
    internal Func<byte[], string, long, WingEstimates> EstimateOf { get; set; } = WingEstimates.From;
    private long gestureStarted;
    private int gestureFrames;
    private int gestureClamped;
    private string? gestureClampReason;
    // GESTURE-FRAME-BROADCAST-FANOUT: what each gesture frame fanned out to, counted on the normal path. A frame window opens
    // at its flush and closes at the next flush, so a surface completion posted back by frame N counts in frame N's window.
    private FanoutWindow? fanoutWindow;
    private readonly List<FanoutWindow> heldFanout = new();
    private string? announcedLimit;
    // Design group-move §3: the members of a group gesture (null for a point), what stops it at its threshold, the members
    // the last frame moved, and the selection a click without a drag collapsed (a double-click restores it, Ruling 111).
    private IReadOnlyList<PointRef>? gestureGroup;
    private string? groupRefusal;
    private IReadOnlyList<string> gestureMoved = [];
    private (IReadOnlyList<PointRef> Group, long At)? collapsedGroup;
    private (string Text, ReportKind Kind, long Version)? stripBeforeHold;
    private Task<GestureOutcome>? pendingCommit;
    private Task<CommitOutcome>? pendingDirectCommand;
    private string? gestureOperationId;

    // The surface channel (M1.2b2 §7): latest-wins, single-flight, keyed by a monotonic ticket. It has its own
    // cancellation source and counter and never touches stateVersion, activeSampling or the commit path.
    private readonly SurfaceCompute surfaceCompute;
    private readonly TimeProvider time;
    private long surfaceTicket;
    private long surfaceSettledTicket;
    private long surfaceRequestedAt;
    private string? surfaceKey;
    private SurfaceRequest? surfaceWaiting;
    private CancellationTokenSource? surfaceRunning;
    private bool surfaceBusy;
    private ITimer? surfaceBehindTimer;
    private TaskCompletionSource surfaceSettled = SettledSource();
    private bool surfaceWanted;
    private ViewLayout layout = ViewLayout.Plan3d;
    private ViewArrangement arrangementBeforeOne = ViewArrangement.Plan3d;
    private ViewCamera? camera3d;
    private readonly Dictionary<SingleView, ViewCamera> elevationCameras = new();
    private readonly Dictionary<SingleView, DisplayMode> displayModes = new();
    private readonly Dictionary<string, CurveView> channelViews = new(StringComparer.Ordinal);
    private ChannelKey? channelViewsKey;
    private ShellMode areaMode = ShellMode.Workspace;
    private ShellMode returnToCadMode = ShellMode.Workspace;
    private bool isSweeps;
    private bool isSetup;
    private bool isRun;
    private bool isResults;
    private bool isNotebook;
    private readonly IWingMethod analysisMethod;
    private readonly IEvaluationBarrier? analysisBarrier;
    private AnalysisService analysisService;
    public Sweeps.SweepController Sweeps { get; }
    public Setup.SetupController Setup { get; }
    /// <summary>The assistant (W4): hub, CAD apply path and disposal live in the component, not here.</summary>
    public Assistant.AssistantComponent AssistantComponent { get; }
    public Assistant.AssistantRuntimeHub Assistant => AssistantComponent.Hub;
    private CancellationTokenSource? analysisCancellation;
    private OperatingPoint analysisOp = OperatingPoints.Custom(5.14, 2, null);
    private bool pendingUnreadable;   // a band input is blank, malformed or refused: the pending point cannot match any run
    private string? unreadableWaterTempText;   // non-null while Analysis WaterTempInput holds text that cannot be read as a valid temperature
    private const string UnreadableDatum = "band input unreadable";   // never a run's datum, so the key differs
    private static readonly WaterSelection DefaultWaterSelection = new(
        WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg),
        WaterFieldSource.Default,
        WaterFieldSource.Default);
    private WaterSelection analysisWater = DefaultWaterSelection;
    private int analysisWaterSyncVersion;
    private AnalysisViewModel? analysisView;
    private string? analysisProjectionKey;
    private string? projectionFeedKey;
    private RunFeed projectionFeed = NoFeed;
    private readonly HashSet<string> hiddenLayers = new(StringComparer.Ordinal);

    /// <summary>The model area's CAD or Analysis state; a section draft remains open while hidden.</summary>
    public ShellMode AreaMode => areaMode == ShellMode.Analysis ? areaMode : Section is null ? ShellMode.Workspace : ShellMode.SectionEditor;
    public bool IsAnalysis => !isSweeps && !isSetup && !isRun && !isResults && !isNotebook && AreaMode == ShellMode.Analysis;
    /// <summary>True when the Sweeps navbar segment (Ruling 271 DR-SWP-6) is active.</summary>
    public bool IsSweeps => isSweeps && !isSetup && !isRun && !isResults && !isNotebook;
    /// <summary>True when the Setup navbar segment (Ruling 272 DR-SET-5) is active.</summary>
    public bool IsSetup => isSetup;
    /// <summary>True when Area 5 Run (rail slot 5) is active.</summary>
    public bool IsRun => isRun;
    /// <summary>True when Area 6 Results (rail slot 6) is active.</summary>
    public bool IsResults => isResults;
    /// <summary>True when the Wave 13B AI-Guided Hydrofoil Design Notebook is active.</summary>
    public bool IsNotebook => isNotebook;
    /// <summary>True when a notebook session is currently active or attached to the open project.</summary>
    public bool HasNotebookSession => !disposed && (isNotebook || ReadNotebookSession() is not null);
    /// <summary>Active document workspace aligned with the Left Activity Rail.</summary>
    public WorkbenchArea ActiveArea =>
        isNotebook ? WorkbenchArea.Notebook
        : isSetup ? WorkbenchArea.Setup
        : isSweeps ? WorkbenchArea.Experiment
        : isRun ? WorkbenchArea.Run
        : isResults ? WorkbenchArea.Results
        : AreaMode == ShellMode.Analysis ? WorkbenchArea.Analysis
        : WorkbenchArea.Cad;
    /// <summary>Current open session for read-only Area 5/6 projections and append-only CFD records.</summary>
    public AuthoringSession ActiveSession => session;

    private readonly Dictionary<CancellationTokenSource, Task> cfdRuns = [];

    /// <summary>A CFD run started from this workbench has not ended. Its record goes into <see cref="ActiveSession"/>, so replacing
    /// or closing the foil would lose it.</summary>
    public bool CfdRunInProgress => cfdRuns.Count > 0;

    /// <summary>How often every run was told to stop: a caller with more points to solve starts none after it.</summary>
    public int CfdRunStops { get; private set; }

    /// <summary>A wing is open, or a Studio conversation that has no wing yet.</summary>
    public bool HasOpenProject => !disposed && (Inspection is not null || session.HasStudioSession);

    public bool PaidRequestInProgress => !disposed && Assistant.Service.PaidWorkInProgress.Count > 0;

    /// <summary>A finished council did not fit into the project: only this window has it.</summary>
    public bool CouncilRunNotKept { get; private set; }

    /// <summary>Stores what a council gave into the open project. False when the project is full.</summary>
    public bool KeepCouncilRun(CfdWorkbench.Core.WingDesign.WingCouncilReport report)
    {
        bool kept;
        try
        {
            session.AppendStudioCouncilRun(CfdWorkbench.Core.Studio.StudioRecords.CreateCouncilRun(report));
            kept = true;
        }
        catch (ContractError) { kept = false; }
        CouncilRunNotKept |= !kept;
        Notify();
        return kept;
    }

    public void NotifyProjectStateChanged()
    {
        if (!disposed) Notify();
    }

    /// <summary>The open project has something a close would lose: unsaved changes, a CFD run, paid requests, or a council run it could not keep.</summary>
    public bool HasWorkToLose => IsDirty || CfdRunInProgress || PaidRequestInProgress || CouncilRunNotKept;

    private (int Runs, bool NotKept) CouncilRuns => (session.CouncilRunCount, CouncilRunNotKept);

    /// <summary>A council can start and end while a file loads. Then the person is asked again, before its project goes; without somebody to ask it stays.</summary>
    private async Task<bool> MayStillReplaceAsync((int, bool) before, Func<Task<bool>>? ask)
    {
        while (PaidRequestInProgress || CouncilRuns != before)
        {
            if (ask is null || !await ask()) return false;
            before = CouncilRuns;
        }
        return true;
    }

    /// <summary>CFD runs recorded in the open foil, and how many of them the last save holds.</summary>
    private int cfdRecords, savedCfdRecords, uncertainCfdRecords;

    /// <summary>A run of the case of the open foil at the Analysis conditions, or <paramref name="priorRun"/>'s again (the Run area, the guided check).</summary>
    public Task<CfdWorkbench.Analysis.CfdRun.CfdPipelineOutcome> RunCfdCaseAsync(
        CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrate substrate,
        CfdWorkbench.Analysis.CfdRun.CfdCaseKind kind,
        CfdRunRecord? priorRun = null,
        IProgress<CfdWorkbench.Analysis.CfdRun.CfdRunProgress>? progress = null,
        CancellationToken ct = default,
        SquaredTipConsent? squaredTip = null)
    {
        if (priorRun is null)
        {
            SyncProjectWaterIfNotUserEdited();
            if (unreadableWaterTempText is { } badTemp)
                return Task.FromException<CfdWorkbench.Analysis.CfdRun.CfdPipelineOutcome>(
                    new ContractError("ANA-INPUT-WATER", CfdRun.RunCopy.UnreadableWaterTemperature(badTemp)));
        }
        var (op, water) = (AnalysisOperatingPoint, AnalysisWater);
        return RunCfdCaseAsync(substrate, open => CfdWorkbench.Analysis.CfdRun.CfdCaseRun.Model(open, kind, op, water, priorRun), priorRun, progress, ct, squaredTip: squaredTip);
    }

    private (string Surface, CfdShapeDeviation? Shape)? tipShape;
    private (AuthoringSession Session, string Surface, Task<(CfdShapeDeviation? Shape, string Line)> Work)? tipMeasure;

    /// <summary>The open wing's meshed shape once it is measured; null before, and for a tip that lies on its drawing by the way it is made.</summary>
    public CfdShapeDeviation? TipShape => tipShape is { } known && known.Surface == Inspection?.Authored.Binding.SurfaceHash ? known.Shape : null;

    private (string Surface, string Line)? foilClass;

    /// <summary>The open wing's class before a run (FR-374), known with <see cref="TipShape"/>; null before.</summary>
    public string? FoilClassLine => foilClass is { } known && known.Surface == Inspection?.Authored.Binding.SurfaceHash ? known.Line : null;

    /// <summary>The open wing's squared tip when its solve needs asking (Ruling 436); null when it does not, or is not measured yet.</summary>
    public CfdShapeDeviation? SquaredTip => TipShape is { } known && WingShapeRule.NeedsAsking(known) ? known : null;

    /// <summary>What a start of the open wing asks a person to agree to; null when it asks nothing, or nothing is measured yet.</summary>
    public SquaredTipConsent? SquaredTipOffer => SquaredTip is { } squared ? SquaredTipConsent.Offer(tipShape!.Value.Surface, squared) : null;

    /// <summary>Measures the open wing's meshed tip off this thread, once a surface. True when <see cref="SquaredTip"/> may have changed.</summary>
    public async Task<bool> MeasureTipAsync()
    {
        if (Inspection?.Authored.Binding.SurfaceHash is not { } surface || tipShape?.Surface == surface && foilClass?.Surface == surface) return false;
        var (open, revision) = (session, Inspection.Authored.Binding.AcceptedId);   // of this wing, also when another is open before the measure starts
        if (tipMeasure is not { Work.IsFaulted: false } running || !ReferenceEquals(running.Session, open) || running.Surface != surface)
            tipMeasure = running = (open, surface, Task.Run(() => (CfdWorkbench.Analysis.CfdRun.CfdCaseRun.TipShape(open, revision), CfdWorkbench.Analysis.CfdRun.CfdRunClass.SetupLine(open, revision))));
        var work = running.Work;
        var (shape, line) = await work;
        if (ReferenceEquals(tipMeasure?.Work, work)) tipMeasure = null;
        if (!ReferenceEquals(open, session) || Inspection?.Authored.Binding.SurfaceHash != surface) return false;
        (tipShape, foilClass) = ((surface, shape), (surface, line));
        return true;
    }

    /// <summary>The one way the app starts a CFD run: the case <paramref name="build"/> makes of the open foil, off this thread. The run is known
    /// here until it ends, and its record goes into the foil that was open when it started. A case of a Studio sweep passes its study's id
    /// and its case index, which the run record keeps.</summary>
    public async Task<CfdWorkbench.Analysis.CfdRun.CfdPipelineOutcome> RunCfdCaseAsync(
        CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrate substrate,
        Func<AuthoringSession, CfdWorkbench.Core.CfdRun.TypedCaseModel> build,
        CfdRunRecord? priorRun = null,
        IProgress<CfdWorkbench.Analysis.CfdRun.CfdRunProgress>? progress = null,
        CancellationToken ct = default,
        string? experimentId = null,
        int? caseIndex = null,
        SquaredTipConsent? squaredTip = null)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = ExecuteAsync(stop.Token);
        cfdRuns.Add(stop, run);
        try { return await run; }
        finally { cfdRuns.Remove(stop); }

        async Task<CfdWorkbench.Analysis.CfdRun.CfdPipelineOutcome> ExecuteAsync(CancellationToken stopped)
        {
            var open = session;
            var model = await Task.Run(() => build(open), CancellationToken.None);
            var outcome = await CfdWorkbench.Analysis.CfdRun.CfdCaseRun.ExecuteAsync(open, substrate, model, priorRun, progress, stopped, experimentId, caseIndex,
                squaredTip);
            // The run's own measure decides, so a wing it refused is asked about by name the next time.
            if (ReferenceEquals(session, open) && outcome.Run.Events[^1].Code == WingShapeRule.RefusalCode) tipShape = (outcome.Run.Inputs.SurfaceHash, outcome.Run.ShapeDeviation);
            if (ReferenceEquals(session, open)) cfdRecords++;
            return outcome;
        }
    }

    /// <summary>Looks in a distro for the processes of a run that was cut off (FR-197); null takes the product's. A check sets its own.</summary>
    public CfdWorkbench.Analysis.CfdRun.CfdDistroScan? RunLogScan { get; set; }

    /// <summary>The start-up line about CFD runs under the runs folder whose end nothing confirms, or null. It says nothing about saving: no project is asked.</summary>
    public async Task<string?> InterruptedRunsLineAsync()
    {
        string root = FlowRunsRoot;
        var scan = RunLogScan ?? CfdWorkbench.Analysis.CfdRun.CfdRunRecovery.DistroScan(root);
        var found = await Task.Run(() => CfdWorkbench.Analysis.CfdRun.CfdRunRecovery.RecoverInterruptedRunsAsync(root, scan));
        return CfdWorkbench.Analysis.CfdRun.CfdRunRecovery.Line(found, root);
    }

    /// <summary>Adds to the status line the finished runs of this project's designs that the project does not hold (Ruling 414 D2). The runs folder is read off this thread.</summary>
    private async Task ReportAbsentRunsAsync()
    {
        var open = session;
        string root = FlowRunsRoot;
        var held = open.ReadCfdLedger().Runs.Select(r => r.Run.RunId).ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<CfdWorkbench.Analysis.CfdRun.CfdRunFinding> absent;
        try { absent = await Task.Run(() => CfdWorkbench.Analysis.CfdRun.CfdRunRecovery.FindAbsent(root, id => open.AcceptedByLabel(id) is not null, held.Contains)); }
        // Best effort: a runs folder that cannot be listed, or a project closed meanwhile, leaves nothing to say here.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ContractError or ObjectDisposedException) { return; }
        if (disposed || !ReferenceEquals(open, session) || CfdWorkbench.Analysis.CfdRun.CfdRunRecovery.Line(absent, root) is not { } line) return;
        Status += " " + line;
        Notify();
    }

    /// <summary>Stops every CFD run and waits until each has ended: the solver's processes are gone and the cancelled run is recorded.</summary>
    public async Task StopCfdRunsAsync()
    {
        CfdRunStops++;
        var ending = cfdRuns.Values.ToArray();
        CancelCfdRuns();
        // Each run's own caller reports how it ended; here only its end matters.
        await Task.WhenAll(ending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
    }

    /// <summary>Also the backstop where the session goes without the question: a run that can no longer be recorded must not solve on.</summary>
    private void CancelCfdRuns()
    {
        foreach (var stop in cfdRuns.Keys.ToArray()) stop.Cancel();
    }

    /// <summary>Typed CAD draft opened from Area 6 Candidate Ladder Accept as draft / Rebase (COMMIT-01; never mutates accepted geometry directly).</summary>
    public CandidateGeometryDraft? ActiveCandidateDraft { get; private set; }

    /// <summary>Latest transient 3D frame emitted by CFD Studio's Live GPU D3Q19 LBM fluid explorer for cross-workspace continuity.</summary>
    public CfdWorkbench.Core.Studio.LiveGpuFlowFrame? LatestLiveGpuFrame { get; private set; }

    /// <summary>True when <see cref="LatestLiveGpuFrame"/> predates the active accepted geometry's surface hash.</summary>
    public bool IsLatestLiveGpuFrameStale =>
        LatestLiveGpuFrame is { } frame &&
        Inspection?.Authored.Binding.SurfaceHash is { } currentHash &&
        !string.Equals(frame.Bundle.Provenance.SurfaceHash, currentHash, StringComparison.Ordinal);

    /// <summary>Records or clears the latest live GPU fluid frame for the active project session.</summary>
    public void SetLatestLiveGpuFrame(CfdWorkbench.Core.Studio.LiveGpuFlowFrame? frame)
    {
        if (disposed && frame is not null) return;
        LatestLiveGpuFrame = frame;
    }
    /// <summary>Current accepted revision ordinal (1-based) when a foil is open, else 0.</summary>
    // One gesture frame's broadcast reads each kind of accepted state once (track Q); outside a frame these read the session.
    private readonly FrameReads frameReads = new();
    private SessionView ReadView() => frameReads.Read("snapshot", session.Snapshot);
    private RunLedger ReadRuns() => frameReads.Read("read-runs", session.ReadRuns);
    /// <summary>The open project's notebook session record, read once per gesture frame (track Q).</summary>
    public CfdWorkbench.Core.Notebook.NotebookSessionRecord? ReadNotebookSession() => frameReads.Read("read-notebook-session", session.ReadNotebookSession);
    public int CurrentRevisionOrdinal
    {
        get
        {
            if (disposed || Inspection?.Authored.Binding.AcceptedId is not { } acceptedId) return 0;
            try { return frameReads.Read("revision-of:" + acceptedId, () => session.RevisionOf(acceptedId)).Ordinal; }
            catch (ContractError err) when (err.Code is "DOC-CLOSED" or "DOC-EMPTY" or "DOC-REFERENCE") { return 0; }
        }
    }
    /// <summary>The selected run's visible layers, empty before the first result.</summary>
    public IReadOnlyList<LayerData> LayerSet { get; private set; } = [];
    /// <summary>Layers pane visibility (§18.5 row 30). The flag is controller state; the projection reads it, so it survives a re-projection.</summary>
    public bool IsLayerVisible(string layerId) => !hiddenLayers.Contains(layerId);

    /// <summary>A layer's visibility changed.</summary>
    public event Action? LayersChanged;

    public void SetLayerVisible(string layerId, bool visible)
    {
        ArgumentException.ThrowIfNullOrEmpty(layerId);
        if (visible ? !hiddenLayers.Remove(layerId) : !hiddenLayers.Add(layerId)) return;
        analysisProjectionKey = null;
        LayersChanged?.Invoke();
    }

    private Units analysisUnits = Units.Metric;
    private UnitPreferences unitPreferences = UnitPreferences.RiderDefault(Units.Metric);
    private readonly string fallbackAuditSessionId = Guid.NewGuid().ToString("D");

    /// <summary>Append-only zero-PII disk audit log store (<c>workbench-audit.jsonl</c>) for human audit and AI coding-agent <c>/investigate</c> &amp; UAT workflows (Wave 6 #6).</summary>
    public WorkbenchAuditLogStore AuditLog { get; } = new();

    /// <summary>
    /// Records one structured, secret/PII-scrubbed <see cref="CfdWorkbench.Core.Studio.WorkbenchAuditEntry"/> to
    /// <see cref="AuditLog"/> (<c>workbench-audit.jsonl</c>) and optionally into <c>Envelope.Studio.AuditEntries</c>
    /// inside the open <c>.cfdw</c> session when <paramref name="persistInProjectSession"/> is <see langword="true"/>.
    /// Keep <paramref name="persistInProjectSession"/> <see langword="false"/> for read-only/view actions so unmodified documents stay clean.
    /// </summary>
    public CfdWorkbench.Core.Studio.WorkbenchAuditEntry RecordAudit(
        string area,
        string action,
        string outcome,
        string summary,
        string? errorCode = null,
        double? durationMs = null,
        string? promptOrCommand = null,
        IReadOnlyList<string>? findings = null,
        IReadOnlyList<CfdWorkbench.Core.Studio.StudioExplainScalarFact>? metrics = null,
        bool persistInProjectSession = false)
    {
        string sessionId = fallbackAuditSessionId;
        string? projectId = null;
        string? acceptedId = null;
        string? surfaceHash = null;
        string? revisionLabel = null;

        if (!disposed)
        {
            try
            {
                projectId = session.TryReadProjectId();
                if (session.ReadStudioSession() is { } studioRec && !string.IsNullOrWhiteSpace(studioRec.SessionId))
                    sessionId = studioRec.SessionId;
                if (Inspection is not null)
                {
                    var snap = session.Snapshot();
                    acceptedId = snap.AcceptedId;
                    surfaceHash = snap.SurfaceHash;
                    int revOrd = CurrentRevisionOrdinal;
                    if (revOrd > 0)
                        revisionLabel = string.Create(CultureInfo.InvariantCulture, $"r{revOrd}");
                }
            }
            catch (ContractError)
            {
                // Empty or closed session: emit disk audit entry without document bindings.
            }
        }

        var rawEntry = CfdWorkbench.Core.Studio.StudioRecords.CreateAuditEntry(
            sessionId: sessionId,
            sequence: AuditLog.NextSequence(),
            area: area,
            action: action,
            outcome: outcome,
            summary: summary,
            projectId: projectId,
            revisionLabel: revisionLabel,
            acceptedId: acceptedId,
            surfaceHash: surfaceHash,
            errorCode: errorCode,
            durationMs: durationMs,
            promptOrCommand: promptOrCommand,
            findings: findings,
            metrics: metrics);
        var cleanEntry = WorkbenchAuditLogStore.ScrubEntry(rawEntry);
        _ = AuditLog.TryAppend(cleanEntry);

        if (persistInProjectSession && !disposed && Inspection is not null)
        {
            try
            {
                session.AppendStudioAuditEntry(cleanEntry);
            }
            catch (ContractError)
            {
                // Envelope preflight or closed-document refusal degrades without interrupting the user workflow.
            }
        }

        return cleanEntry;
    }

    /// <summary>Full display-unit preference triple (Wave 6 #1): defaults to <c>kg</c>/<c>lb</c> forces and universal <c>kn</c> speeds.</summary>
    public UnitPreferences UnitPreferences
    {
        get => unitPreferences;
        set
        {
            if (unitPreferences == value) return;
            unitPreferences = value;
            analysisUnits = value.System;
            analysisProjectionKey = null;
            Sweeps.SetDisplayUnits(analysisUnits);
            LayersChanged?.Invoke();
            UnitsChanged?.Invoke();
            RecordAudit(
                area: "shell",
                action: "units.changed",
                outcome: "applied",
                summary: $"Display units set to {value.System} ({Labels.ForceUnit(value)}, {Labels.SpeedUnit(value)}).",
                persistInProjectSession: false);
        }
    }

    /// <summary>The display units of the Analysis results and the conditions band (Ruling 101 3d), coupled to <see cref="UnitPreferences"/>.</summary>
    public Units AnalysisUnits
    {
        get => analysisUnits;
        set => UnitPreferences = unitPreferences.WithSystem(value);
    }

    /// <summary>
    /// The unit of the station-thickness field and of one Thicken or Thin (m12c §11.4.1): % of the station's chord, or mm. Kept until
    /// the app closes and never stored; the field's switch, the menus and the palette read this one value.
    /// </summary>
    public bool SectionThicknessInMillimetres
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            SectionThicknessChoiceChanged?.Invoke();
        }
    }

    /// <summary>Whether that field and those steps move every station by the same amount (Ruling 420). Kept and never stored, as the unit is.</summary>
    public bool SectionThicknessAllStations
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            SectionThicknessChoiceChanged?.Invoke();
        }
    } = SectionThickness.AllStationsAtStart;

    public event Action? SectionThicknessChoiceChanged;

    /// <summary>
    /// The camber lines (m12c §11.4.1; Rulings 391, 395): in the section view, of the selected station in the side view, and of every authored
    /// station in the side view (the body plan of a lines plan). Each keeps the person's last choice until the app closes; none is stored.
    /// </summary>
    public bool SectionCamberShown { get; set => SetCamberLine(ref field, value); } = true;
    public bool SideCamberShown { get; set => SetCamberLine(ref field, value); }
    public bool ShipLinesShown { get; set => SetCamberLine(ref field, value); }
    public event Action? CamberLinesChanged;

    private void SetCamberLine(ref bool shown, bool value)
    {
        if (shown == value) return;
        shown = value;
        CamberLinesChanged?.Invoke();
    }

    /// <summary>The accepted source as one array instance for each revision, for a reader that keeps what it derives from it.</summary>
    internal byte[]? AcceptedSourceBytes => AcceptedBytes()?.Source;

    /// <summary>The display units changed (Ruling 115): the View ▸ Units items and the status-bar item follow it.</summary>
    public event Action? UnitsChanged;

    public OperatingPoint AnalysisOperatingPoint => analysisOp;
    /// <summary>The point freshness compares: the pending point, or one no run can hold while a band input is unreadable.</summary>
    private OperatingPoint ComparedOp => pendingUnreadable ? analysisOp with { Datum = UnreadableDatum } : analysisOp;
    public WaterRecord AnalysisWater => analysisWater.Water;
    public WaterSelection AnalysisWaterSelection => analysisWater;
    /// <summary>The exact text typed in Analysis's water temperature box when it cannot be read as a valid ITTC temperature; null when valid.</summary>
    public string? AnalysisUnreadableWaterTempText => unreadableWaterTempText;
    /// <summary>Increments whenever the controller changes <see cref="AnalysisWaterSelection"/> from project/external state so the band syncs once.</summary>
    internal int AnalysisWaterSyncVersion => analysisWaterSyncVersion;

    internal void SyncProjectWaterIfNotUserEdited() => SyncProjectWaterFromSession(force: false);

    private void SyncProjectWaterFromSession(bool force)
    {
        if (disposed) return;
        WaterSelection resolved;
        if (force)
        {
            resolved = OperatingPoints.ResolveProjectWater(session);
            pendingUnreadable = false;
            unreadableWaterTempText = null;
        }
        else
        {
            double? tempOverride = analysisWater.TemperatureSource == WaterFieldSource.Typed ? analysisWater.Water.TemperatureC : null;
            double? salinityOverride = analysisWater.SalinitySource == WaterFieldSource.Typed ? analysisWater.Water.SalinityGPerKg : null;
            resolved = OperatingPoints.ResolveProjectWater(session, tempOverride, salinityOverride);
        }
        bool changed = resolved != analysisWater;
        analysisWater = resolved;
        if (force || changed)
        {
            analysisProjectionKey = null;
            analysisWaterSyncVersion++;
        }
    }

    /// <summary>The one factory every Desktop CFD run builds its substrate with: the Run area (FR-009) and the guided CFD check (FR-038).
    /// The product default reads Solver setup's facts; checks inject a stub through the Run area.</summary>
    public CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrateFactory CfdSubstrateFactory { get; set; } = NewCfdSubstrateFactory();

    /// <summary>Where a reopened foil's flow is looked for (FR-090): the folder the Run area and Studio stage their runs in, read at each
    /// use so a folder chosen in the app (FR-117) counts at once; a check sets its own.</summary>
    public string FlowRunsRoot
    {
        get => flowRunsRoot ?? CfdWorkbench.Analysis.CfdRun.LocalCfdRunSubstrateFactory.ProductRunsRoot();
        set => flowRunsRoot = value;
    }
    private string? flowRunsRoot;

    /// <summary>Builds each new controller's factory: the production one. The Desktop test harness replaces it, so a check that forgets
    /// its stub cannot start a solve on this computer (CFD-TEST-REAL-SOLVER).</summary>
    internal static Func<CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrateFactory> NewCfdSubstrateFactory { get; set; } =
        () => new CfdWorkbench.Analysis.CfdRun.LocalCfdRunSubstrateFactory();
    public bool AnalysisRunning => analysisCancellation is not null;
    public RunState AnalysisState => AnalysisRunning ? RunState.Running : AnalysisView.State;

    /// <summary>The selected run is projected against the current accepted source and pending conditions on read.</summary>
    public AnalysisViewModel AnalysisView
    {
        get
        {
            if (Inspection is null)
                return new AnalysisViewModel(RunState.NoResult, "Analysis: no result", null, null, [], [], null);
            long started = time.GetTimestamp();
            var snapshot = ReadView();
            var current = Freshness.Current(snapshot, analysisWater.Water, ComparedOp, analysisMethod.Method, analysisMethod.Settings);
            // The Analysis panel reads VLM + strip runs only: an estimator run (Compare) is shown in the Compare tab, never here as a VLM result.
            var vlmRuns = ReadRuns().Runs.Where(row => row.Run.Tier == "vlm-strip").ToArray();
            var selected = vlmRuns.LastOrDefault();
            string key = Freshness.CurrentKey(current) + ":" + selected?.Run.RunId + ":" + selected?.Integrity + ":" + AnalysisRunning + ":" + unitPreferences;
            if (analysisProjectionKey == key && analysisView is not null) return analysisView;
            var previous = selected?.Run.Outcome is RunOutcome.Failed
                ? vlmRuns.Reverse().Skip(1).FirstOrDefault(row =>
                    row.Integrity == RunIntegrity.Intact && row.Run.Outcome is RunOutcome.Completed)?.Run : null;
            // The feed is a function of the run and its own revision only, so a layer toggle or a new operating point does not
            // re-derive it (measured 0.9 s on the default lattice). A Failed latest attempt shows the previous Completed run
            // (AnalysisProjection.Build, "Historical — previous result"), so that run is the one fed.
            var feedRun = selected is { Integrity: RunIntegrity.Intact } ? selected.Run.Outcome is RunOutcome.Failed ? previous : selected.Run : null;
            string feedKey = feedRun?.RunId ?? "";
            if (feedKey != projectionFeedKey)
            {
                projectionFeed = feedRun is null ? NoFeed : DeriveFeed(feedRun, snapshot, session.AcceptedSourceOf);
                projectionFeedKey = feedKey;
            }
            var view = AnalysisProjection.Build(selected?.Run, current, analysisUnits,
                new ProjectionContext(projectionFeed.Verdicts, projectionFeed.Stations, projectionFeed.RootThicknessRatio, Integrity: selected?.Integrity ?? RunIntegrity.Intact,
                    PreviousCompleted: previous, HiddenLayers: hiddenLayers.ToHashSet(StringComparer.Ordinal),
                    StripNormals: projectionFeed.StripNormals, FeedUnavailable: projectionFeed.Unavailable,
                    SectionTier: projectionFeed.SectionTier, SectionFailureCode: projectionFeed.SectionFailureCode,
                    Revision: feedRun is null ? null : session.RevisionOf(feedRun.Inputs.AcceptedId),
                    HistoricalText: selected is { Integrity: RunIntegrity.Intact } &&
                        selected.Run.Outcome is RunOutcome.Completed && RunRecord.RecomputedKey(selected.Run) != Freshness.CurrentKey(current)
                        ? HistoricalBanner(selected.Run, current) : null,
                    RoundedTipCap: projectionFeed.RoundedTipCap, TipBlends: projectionFeed.TipBlends,
                    UnitPreferences: unitPreferences, ArchTurn: projectionFeed.ArchTurn));
            if (AnalysisRunning)
                view = view with { State = RunState.Running, StatusText = "Analysis: Running", ErrorCard = null };   // a failed attempt's card is not shown while the next one runs
            LayerSet = view.Layers;
            analysisProjectionKey = key;
            analysisView = view;
            session.RecordAnalysisEvent("analysis.project", "OK", time.GetElapsedTime(started).TotalMilliseconds,
                new AnalysisEvent { Tier = "vlm-strip", RunKey12 = view.RunKey is { Length: >= 12 } runKey ? runKey[..12] : view.RunKey,
                    Freshness = view.State.ToString(), WhatChanged = selected is null ? null :
                        string.Join(",", Freshness.WhatChanged(selected.Run, current)), LayersDrawn = LayerSet.Count });
            return view;
        }
    }

    /// <summary>
    /// What the projection reads that the durable run does not hold, derived on read (design §3: stored facts only; DM7).
    /// <paramref name="Unavailable"/> carries the reason when the run's revision is not held (never another revision's data).
    /// </summary>
    public sealed record RunFeed(IReadOnlyList<StripVerdict>? Verdicts, IReadOnlyList<StationFrame>? Stations, double? RootThicknessRatio,
        IReadOnlyList<Loads.Vec>? StripNormals, string? Unavailable, SectionTierResult? SectionTier, string? SectionFailureCode = null,
        bool RoundedTipCap = false, IReadOnlyList<TipBlendSpan>? TipBlends = null, CfdWorkbench.Analysis.WingDesign.WingShapeStep? ArchTurn = null);

    private static readonly RunFeed NoFeed = new(null, null, null, null, null, null);

    /// <summary>
    /// The feed of <paramref name="run"/> from the accepted source of its own revision (<c>run.Inputs.AcceptedId</c>): the current
    /// source when that is the run's revision, else the revision <paramref name="sourceOf"/> holds. A revision not held yields
    /// the Unavailable reason and nothing else. A missing input stays missing; the projection prints Unavailable, never a guess.
    /// </summary>
    public static RunFeed DeriveFeed(AnalysisRun run, SessionView current, Func<string, byte[]?> sourceOf)
    {
        if (run.Outcome is not RunOutcome.Completed) return NoFeed;
        byte[]? source = run.Inputs.AcceptedId == current.AcceptedId ? current.Source : sourceOf(run.Inputs.AcceptedId);
        if (source is null) return NoFeed with { Unavailable = Labels.FeedRevisionNotHeld };
        bool roundedTipCap = false;
        IReadOnlyList<TipBlendSpan>? tipBlends = null;   // the run's own corner blends: strips inside them are "Not judged — tip blend" (RTIP2-COPY-13)
        CfdWorkbench.Analysis.WingDesign.WingShapeStep? archTurn = null;
        try
        {
            archTurn = CfdWorkbench.Analysis.WingDesign.WingShapeSteps.ArchTurn(source);
            var parsed = FoilSource.Parse(source);
            roundedTipCap = parsed.IsParsed && parsed.Authored().Tip == "rounded";
            tipBlends = CfdWorkbench.Core.Planform.TipBlends(source);
            var verdicts = MethodRecord.DeriveVerdicts(run, source);
            var normals = MethodRecord.DeriveNormals(run, source);
            SectionTierResult sectionTier = SectionTier.Derive(run, source);
            if (run.Settings.SectionEtas is not { Count: > 0 } etas) return new(verdicts, null, null, normals, null, sectionTier, RoundedTipCap: roundedTipCap, TipBlends: tipBlends, ArchTurn: archTurn);
            double[] all = etas.Append(0).Distinct().Order().ToArray();
            var frames = Placement.Sections(source, all, [0d, 1d], CancellationToken.None).Select(section => section.Frame).ToArray();
            return new(verdicts, frames.Where((_, i) => etas.Contains(all[i])).ToArray(), frames[0].ThicknessRatio, normals, null, sectionTier, RoundedTipCap: roundedTipCap, TipBlends: tipBlends, ArchTurn: archTurn);
        }
        catch (ContractError error) { return NoFeed with { SectionFailureCode = error.Code, RoundedTipCap = roundedTipCap, TipBlends = tipBlends, ArchTurn = archTurn }; }   // Row 10: the projection tells a failed solve (COPY-358) from no profile (COPY-357)
    }

    private string HistoricalBanner(AnalysisRun run, CurrentInputs current)
    {
        var changed = Freshness.WhatChanged(run, current);
        if (pendingUnreadable && !changed.Contains("surface")) return "Historical — operating point changed";
        if (changed.Contains("surface"))
        {
            var was = session.RevisionOf(run.Inputs.AcceptedId);
            var now = session.RevisionOf(current.Inputs.AcceptedId);
            return $"Historical — geometry changed (r{was.Ordinal} → r{now.Ordinal})";
        }
        if (changed.All(field => field == "water" || field.StartsWith("op.", StringComparison.Ordinal)))
        {
            // α keeps its approved arrow form; any other edited band input is named, never shown as a key field.
            var parts = changed.Select(field => field switch
            {
                "op.alphaDeg" => string.Create(CultureInfo.InvariantCulture, $"α {run.Op.AlphaDeg:0.00}° → {analysisOp.AlphaDeg:0.00}°"),
                "op.speed" => "speed",
                "op.hRef" => "depth",
                "water" => "water",
                _ => field["op.".Length..]
            });
            return $"Historical — operating point changed ({string.Join(", ", parts)})";
        }
        return "Historical — " + string.Join(", ", changed);
    }

    /// <summary>Changes the pending Custom point. A prior run remains Historical until Evaluate is pressed.</summary>
    public void SetAnalysisConditions(OperatingPoint op, WaterRecord water)
    {
        OperatingPoints.Validate(op);
        OperatingPoints.Validate(water);
        bool wasUnreadable = pendingUnreadable;
        bool waterChanged = water != analysisWater.Water;
        analysisOp = op;
        if (waterChanged)
        {
            var salinitySource = Math.Abs(water.SalinityGPerKg - analysisWater.Water.SalinityGPerKg) > 1e-9
                ? WaterFieldSource.Typed : analysisWater.SalinitySource;
            var tempSource = Math.Abs(water.TemperatureC - analysisWater.Water.TemperatureC) > 1e-9
                ? WaterFieldSource.Typed : analysisWater.TemperatureSource;
            analysisWater = new WaterSelection(water, salinitySource, tempSource);
        }
        pendingUnreadable = false;
        unreadableWaterTempText = null;
        if (waterChanged || wasUnreadable) analysisWaterSyncVersion++;
        analysisProjectionKey = null;
        Notify();
    }

    /// <summary>
    /// A live edit of the conditions band (Ruling 140): the pending point moves with the boxes, so the shown result reads
    /// Historical as soon as it differs from the run's point and Current again when it matches. It records no run;
    /// <paramref name="op"/> or <paramref name="water"/> null means a band input is blank, malformed or refused, which reads as changed.
    /// </summary>
    public void SetPendingConditions(
        OperatingPoint? op,
        WaterRecord? water,
        bool waterKindEdited = false,
        bool waterTempEdited = false,
        string? unreadableWaterTempText = null,
        double? salinityGPerKg = null)
    {
        var salinitySource = waterKindEdited ? WaterFieldSource.Typed : analysisWater.SalinitySource;
        var tempSource = waterTempEdited ? WaterFieldSource.Typed : analysisWater.TemperatureSource;
        if (water is null)
        {
            var keptWater = waterKindEdited && salinityGPerKg is { } sal
                ? WaterTable.At(analysisWater.Water.TemperatureC, sal)
                : analysisWater.Water;
            analysisWater = new WaterSelection(keptWater, salinitySource, tempSource);
            this.unreadableWaterTempText = unreadableWaterTempText ?? "";
            pendingUnreadable = true;
            analysisProjectionKey = null;
            Notify();
            return;
        }
        this.unreadableWaterTempText = null;
        OperatingPoints.Validate(water);
        if (water != analysisWater.Water)
        {
            if (!waterKindEdited && !waterTempEdited)
            {
                if (Math.Abs(water.SalinityGPerKg - analysisWater.Water.SalinityGPerKg) > 1e-9) salinitySource = WaterFieldSource.Typed;
                if (Math.Abs(water.TemperatureC - analysisWater.Water.TemperatureC) > 1e-9) tempSource = WaterFieldSource.Typed;
            }
            analysisWater = new WaterSelection(water, salinitySource, tempSource);
        }
        else if (waterKindEdited || waterTempEdited)
        {
            analysisWater = analysisWater with { SalinitySource = salinitySource, TemperatureSource = tempSource };
        }
        if (op is { } point)
        {
            OperatingPoints.Validate(point);
            analysisOp = point;
            pendingUnreadable = false;
        }
        else
        {
            pendingUnreadable = true;
        }
        analysisProjectionKey = null;
        Notify();
    }

    /// <summary>
    /// Find operating α (ANA-05, DR-DXM-6): re-solves the lattice for the accepted source at the pending conditions, off the UI thread.
    /// It records no run and changes no condition; Apply is <see cref="ApplyFoundAlpha"/> and Evaluate stays explicit.
    /// </summary>
    public Task<FindAlphaOutcome> FindAlphaAsync(double targetCl, double lowerDeg, double upperDeg, CancellationToken cancellation = default)
    {
        var op = analysisOp;
        var water = analysisWater.Water;
        byte[] source = session.Snapshot().Source;
        double? hOverC = op.HRef is { } depth && Estimates?.MeanChordMeters is > 0 ? depth / Estimates.MeanChordMeters : null;
        return Task.Run(() => FindAlpha.Run(FindAlpha.ClAt(analysisMethod, source, op, water, cancellation), targetCl, lowerDeg, upperDeg,
            hOverC, cancellation: cancellation), cancellation);
    }

    /// <summary>Apply of the Find α dialog: writes α into the pending conditions only. A prior run stays Historical until Evaluate.</summary>
    public void ApplyFoundAlpha(double alphaDeg) => SetAnalysisConditions(analysisOp with { AlphaDeg = alphaDeg }, analysisWater.Water);

    /// <summary>The only compute entry in the desktop: Cancel records no run, and a failure keeps prior evidence.</summary>
    public async Task<AnalysisRun?> EvaluateAnalysisAsync(OperatingPoint op, WaterRecord water, CancellationToken cancellation = default)
    {
        if (analysisCancellation is not null) return null;
        SetAnalysisConditions(op, water);
        var running = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        analysisCancellation = running;
        analysisProjectionKey = null;
        SetStatus($"Evaluating — VLM + strip · {2 * analysisMethod.Settings.NSpanPerHalf * analysisMethod.Settings.NChord} panels…", ReportKind.Info);
        Notify();
        try
        {
            var run = await analysisService.EvaluateAsync(op, water, Tier.VlmStrip, new Scope.Wing(), running.Token);
            if (run.Outcome is RunOutcome.Failed failed)
            {
                SetStatus($"Analysis failed — {failed.Reason} ({failed.Code}). The previous result is kept as Historical.", ReportKind.Error);
                RecordAudit("analysis", "evaluate.vlm-strip", "failed", $"VLM + strip failed: {failed.Reason}", errorCode: failed.Code, durationMs: run.WallMs, persistInProjectSession: false);
            }
            else
            {
                SetStatus(string.Create(CultureInfo.InvariantCulture, $"Analysis complete — VLM + strip · {run.WallMs / 1000:0.###} s"), ReportKind.Info);
                RecordAudit("analysis", "evaluate.vlm-strip", "completed", $"Evaluated VLM + strip at {Labels.Speed(op.Speed, unitPreferences)} {Labels.SpeedUnit(unitPreferences)}, alpha {op.AlphaDeg.ToString("0.##", CultureInfo.InvariantCulture)} deg.", durationMs: run.WallMs, persistInProjectSession: false);
            }
            return run;
        }
        catch (OperationCanceledException) { SetStatus("Analysis cancelled.", ReportKind.Info); return null; }
        catch (ContractError error) { SetStatus(error.Code + ": " + (error.Reason ?? error.Message), ReportKind.Warning); return null; }
        finally
        {
            if (ReferenceEquals(analysisCancellation, running)) analysisCancellation = null;
            running.Dispose();
            analysisProjectionKey = null;
            if (!disposed && Inspection is not null) _ = AnalysisView;
            Notify();
        }
    }

    public void CancelAnalysis() => analysisCancellation?.Cancel();

    // ---- Compare (A3d-2; design a3d-compare.md 5): one contiguous block. The pair is recorded or read when it changes, never when
    // the view is read, so the pane's pure projection does not write. ----
    private string? compareBaseId, compareComparedId, compareErrorReason, compareErrorCode;
    private Compare.CompareResult? compareResult;
    private DiscrepancyIntegrity? compareIntegrity;
    private bool compareEvaluating;
    private readonly Dictionary<string, string?> envelopeVerdicts = new(StringComparer.Ordinal);

    /// <summary>One run offered by a Compare picker; a Failed run or one that failed its check is listed disabled with its reason.</summary>
    public sealed record CompareOption(string RunId, string Label, bool Enabled, string? Reason);

    /// <summary>True while the estimator is evaluated for "Compare with estimator" (the pane shows the loading copy).</summary>
    public bool CompareEvaluating => compareEvaluating;
    /// <summary>Set by the Compare commands; the Analysis panel selects its Compare tab and focuses the Base picker, then clears it.</summary>
    public bool CompareTabRequested { get; private set; }
    public void ConsumeCompareRequest() => CompareTabRequested = false;
    public string? CompareBaseId => compareBaseId;
    public string? CompareComparedId => compareComparedId;
    /// <summary>The stored runs, every tier, in document order (the Compare pane's source).</summary>
    public RunLedger CompareRuns => ReadRuns();

    /// <summary>Enabled in Analysis with a selected Completed VLM + strip run (design 5.1).</summary>
    public bool CanCompare => IsAnalysis && Inspection is not null && !compareEvaluating &&
        ReadRuns().Runs.LastOrDefault(row => row.Run.Tier == "vlm-strip") is { Integrity: RunIntegrity.Intact, Run.Outcome: RunOutcome.Completed };

    /// <summary>Compare runs…: opens the tab with the defaults (the selected run against the latest earlier run of its tier with another key).</summary>
    public void OpenCompare()
    {
        compareBaseId = null; compareComparedId = null;
        RefreshCompare();
        CompareTabRequested = true;
        Notify();
    }

    public void SetCompareRuns(string? baseRunId, string? comparedRunId)
    {
        compareBaseId = baseRunId; compareComparedId = comparedRunId;
        RefreshCompare();
        Notify();
    }

    /// <summary>
    /// Compare with estimator: evaluates the wing estimator at the base run's operating point and water (idempotent by run key:
    /// an existing run is returned), then shows the pair. The estimator reads the current accepted revision.
    /// </summary>
    public async Task CompareWithEstimatorAsync(CancellationToken cancellation = default)
    {
        var basis = DefaultCompareBase();
        if (basis is null || compareEvaluating) return;
        // The estimator is evaluated at the base run's accepted revision, so the pair differs by tier only. A revision this
        // session does not hold refuses before any evaluation and stores nothing (A3D-COPY-23 with the feed's revision-not-held reason).
        if (session.AcceptedSourceOf(basis.Inputs.AcceptedId) is null)
        {
            SetStatus(Labels.NotRecorded("this run's geometry revision is not held by this session", "DOC-REFERENCE"), ReportKind.Warning);
            return;
        }
        compareEvaluating = true;
        CompareTabRequested = true;
        Notify();
        AnalysisRun? estimator = null;
        try { estimator = await analysisService.EvaluateAsync(basis.Op, basis.Water, Tier.Estimator, new Scope.Wing(), cancellation, basis); }
        catch (OperationCanceledException) { SetStatus("Estimator evaluation cancelled.", ReportKind.Info); }
        catch (ContractError error) { SetStatus(error.Code + ": " + (error.Reason ?? error.Message), ReportKind.Warning); }
        finally { compareEvaluating = false; }
        if (estimator is not null) { compareBaseId = basis.RunId; compareComparedId = estimator.RunId; }
        RefreshCompare();
        Notify();
    }

    public IReadOnlyList<CompareOption> CompareOptions
    {
        get
        {
            var current = Inspection is null ? null : Freshness.Current(ReadView(), analysisWater.Water, ComparedOp, analysisMethod.Method, analysisMethod.Settings);
            var ordinal = Compare.AcceptedOrdinal(session);
            return [.. ReadRuns().Runs.Select(stored =>
            {
                var run = stored.Run;
                if (run.Outcome is RunOutcome.Failed) return new CompareOption(run.RunId, $"r{ordinal(run.Inputs.AcceptedId)} · failed", false, Labels.FailedRunCompare);
                if (stored.Integrity != RunIntegrity.Intact) return new CompareOption(run.RunId, $"r{ordinal(run.Inputs.AcceptedId)} · {run.Tier}", false, Labels.RunFailedCheck);
                bool isCurrent = current is not null && (run.Tier == WingEstimator.TierId
                    ? RunRecord.RecomputedKey(run) == EstimatorCurrentKey(current)
                    : RunRecord.RecomputedKey(run) == Freshness.CurrentKey(current));
                string tier = run.Tier == WingEstimator.TierId ? "estimator" : "VLM + strip";
                return new CompareOption(run.RunId, Labels.PickerOption(ordinal(run.Inputs.AcceptedId) ?? 0, tier, run.Op.AlphaDeg,
                    Labels.Speed(run.Op.Speed, unitPreferences),
                    Labels.SpeedUnit(unitPreferences), isCurrent), true, null);
            })];
        }
    }

    /// <summary>The Compare pane's view of the shown pair (pure: the pair was recorded or read by the command that set it).</summary>
    public CompareViewModel CompareView
    {
        get
        {
            var runs = ReadRuns().Runs;
            var first = FindCompareRun(runs, compareBaseId ?? DefaultCompareBase()?.RunId);
            var second = FindCompareRun(runs, compareComparedId ?? DefaultCompareCompared(first?.Run)?.RunId);
            return CompareProjection.Build(first?.Run, second?.Run, CompareContextFor() with
            {
                Result = compareResult, Integrity = compareIntegrity, ErrorReason = compareErrorReason, ErrorCode = compareErrorCode,
                BaseIntegrity = first?.Integrity ?? RunIntegrity.Intact, ComparedIntegrity = second?.Integrity ?? RunIntegrity.Intact
            });
        }
    }

    /// <summary>What the Compare projection reads besides the two runs: freshness, units, the coefficient source and ordinals.</summary>
    public CompareContext CompareContextFor()
    {
        var current = Freshness.Current(ReadView(), analysisWater.Water, ComparedOp, analysisMethod.Method, analysisMethod.Settings);
        return new CompareContext(current, analysisUnits, Compare.Derivation(session.AcceptedSourceOf), Compare.AcceptedOrdinal(session))
        {
            EnvelopeVerdict = EnvelopeVerdictOf,
            EstimatorCurrentKey = EstimatorCurrentKey(current),
            UnitPreferences = unitPreferences
        };
    }

    private string EstimatorCurrentKey(CurrentInputs current) => RunRecord.Key(current.Inputs, current.Water, current.Op, WingEstimator.Method,
        RunRecord.SettingsHash(WingEstimator.Settings(analysisMethod.Settings)));

    // The envelope verdict is a function of the run and its own revision, derived once per run (the feed costs about a second).
    private string? EnvelopeVerdictOf(AnalysisRun run)
    {
        if (run.Tier != "vlm-strip") return null;
        if (envelopeVerdicts.TryGetValue(run.RunId, out var known)) return known;
        string? verdict = session.AcceptedSourceOf(run.Inputs.AcceptedId) is { } source && MethodRecord.DeriveVerdicts(run, source) is { } verdicts
            ? MethodRecord.JudgeRun(verdicts) : null;
        return envelopeVerdicts[run.RunId] = verdict;
    }

    private static StoredRun? FindCompareRun(IReadOnlyList<StoredRun> runs, string? runId) =>
        runId is null ? null : runs.FirstOrDefault(stored => stored.Run.RunId == runId);

    private AnalysisRun? DefaultCompareBase() =>
        ReadRuns().Runs.LastOrDefault(stored => stored.Run.Tier == "vlm-strip" && stored.Integrity == RunIntegrity.Intact &&
            stored.Run.Outcome is RunOutcome.Completed)?.Run;

    // Revisions: the latest earlier Completed run of the same tier with a different key, in document order.
    private AnalysisRun? DefaultCompareCompared(AnalysisRun? basis)
    {
        if (basis is null) return null;
        var runs = ReadRuns().Runs;
        int at = runs.ToList().FindIndex(stored => stored.Run.RunId == basis.RunId);
        return runs.Take(Math.Max(at, 0)).LastOrDefault(stored => stored.Run.Tier == basis.Tier && stored.Integrity == RunIntegrity.Intact &&
            stored.Run.Outcome is RunOutcome.Completed && stored.Run.RunKey != basis.RunKey)?.Run;
    }

    // Records (or reads) the shown pair: a blocked pair stores nothing, a refused record shows its error and no delta.
    private void RefreshCompare()
    {
        compareResult = null; compareIntegrity = null; compareErrorReason = null; compareErrorCode = null;
        var runs = ReadRuns().Runs;
        var first = FindCompareRun(runs, compareBaseId ?? DefaultCompareBase()?.RunId);
        var second = FindCompareRun(runs, compareComparedId ?? DefaultCompareCompared(first?.Run)?.RunId);
        if (first is null || second is null || first.Run.RunId == second.Run.RunId) return;
        if (first.Integrity != RunIntegrity.Intact || second.Integrity != RunIntegrity.Intact ||
            first.Run.Outcome is not RunOutcome.Completed || second.Run.Outcome is not RunOutcome.Completed) return;
        try
        {
            compareResult = Compare.Record(session, first.Run, second.Run);
            if (compareResult.Record is { } record)
                compareIntegrity = Compare.Verify(record, FindCompareRun(runs, record.BaseRunId)?.Run, FindCompareRun(runs, record.ComparedRunId)?.Run,
                    Compare.Derivation(session.AcceptedSourceOf));
        }
        catch (ContractError error) when (error.Code == Compare.ValueUnavailable) { }
        catch (ContractError error)
        {
            compareErrorReason = error.Code == "DOC-SIZE" ? "the document is at its size limit" : error.Reason ?? error.Message;
            compareErrorCode = error.Code;
        }
    }
    // ---- Stations (S1; design add-station.md 5): the inspection slice, Promote, and Remove. One contiguous block, beside Compare.
    // The slice is a selection (not a mode): derived, not saved, not undoable. Promote and Remove always preview first, off the UI thread
    // ("Checking…"), and Apply reuses the plan Core stored for that preview, so no second measurement and no session lock held for one.
    public enum StationFlyoutKind { Promote, Remove, Match }

    /// <summary>The flyout of an approximate promotion or a Remove: the measured line, and whether Apply is allowed.</summary>
    public sealed record StationFlyout(StationFlyoutKind Kind, string Title, string Line, bool Checking, bool ApplyEnabled,
        string? ApplyReason, int Index, bool MatchOffered = false, bool Measured = true);

    public const string MatchLabel = "Match the blend…";                                              // SF2-COPY-1 (COPY-621)
    public const string MatchNeedsFoil = "Open a checked foil in the views to match a station.";      // COPY-630
    public const string MeasuredLabel = "Measured";                                                   // COPY-632: the Match flyout's result row (Match has no limit to be within)
    private bool matchFromRemove;

    /// <summary>The label of the control that opened the open flyout; Escape returns focus to it (the Match flyout opened from the Remove flyout returns to Remove, which it closes).</summary>
    public string FlyoutInvoker => flyout?.Kind switch
    {
        StationFlyoutKind.Promote => PropertiesView.PromoteLabel,
        StationFlyoutKind.Match when !matchFromRemove => MatchLabel,
        _ => PropertiesView.RemoveLabel
    };

    public const string ApplyAboveLimit ="Apply is disabled: the change is above the 10 µm limit.";   // S1-COPY-15 / -23
    public const string StationEndpointRefusal = "Root and tip stations cannot be removed.";          // S1-COPY-12
    public const string SliceOutOfRange = "A station must lie strictly between root and tip (0 % < η < 100 %).";   // S1-COPY-7
    public const string CheckingCopy = "Checking…";                                                   // S1-COPY-20
    public const string AddStationHeading = "Add station · from root";                                // COPY-577
    public const string AddStationEntryName = "Add station · from root. Return promotes, Escape clears.";   // COPY-578 (WCAG 2.5.3: contains the visible heading)
    public const string ClearSliceLabel = "Clear slice";                                              // COPY-579
    public const string CheckLabel = "Check";                                                         // COPY-581
    public const string WithinLimit = "Within the limit";                                             // COPY-582
    public const string AboveLimit = "Above the limit";                                               // COPY-583
    public const string AddNeedsFoil = "Open a checked foil in the views to add a station.";          // COPY-584
    public const string RemoveNeedsFoil = "Open a checked foil in the views to remove a station.";    // COPY-585
    public const string SelectStationFirst = "Select a station first.";                               // COPY-586
    public const string FinishChangeFirst = "Finish the current change first.";                       // COPY-587
    public static string ShiftedCopy(int number) => $"Station {number} is now Station {number + 1}";   // COPY-588

    private StationFlyout? flyout;
    private bool sliceChecking;
    private string sliceText = "";
    private double flyoutEta;
    private string flyoutText = "";

    public StationFlyout? Flyout => flyout;
    public bool SliceChecking => sliceChecking;
    /// <summary>The slice's position as the η entry shows it ("35.0 %" or "175.0 mm", in the document unit).</summary>
    public string SliceEntryText => sliceText;
    /// <summary>What the Properties pane shows for the slice and the station verbs.</summary>
    public StationPanelState StationPanel => new(AddStationReason, Selection is Selection.Station station ? RemoveStationReason(station.Index) : null, sliceChecking, flyout,
        Selection is Selection.Station matching ? MatchBlendReason(matching.Index) : null);

    /// <summary>"Slice · η 35.0 % · 175.0 mm" (S1-COPY-2).</summary>
    public static string SliceChipText(double eta, double distanceMillimetres) =>
        string.Create(CultureInfo.InvariantCulture, $"Slice · η {eta * 100:F1} % · {distanceMillimetres:F1} mm");

    /// <summary>The slice chip's accessible name (design 5.6).</summary>
    /// <summary>A change relative to the chord as the mockup shows it: "0.0009 %" down to 0.0001 %, below that "2.2 × 10⁻¹⁶", and "0" for none (COPY-574, -576).</summary>
    public static string RelativeText(double relative)
    {
        if (relative <= 0) return "0";
        if (relative * 100 >= 0.0001) return string.Create(CultureInfo.InvariantCulture, $"{relative * 100:F4} %");
        int exponent = (int)Math.Floor(Math.Log10(relative));
        double mantissa = Math.Round(relative / Math.Pow(10, exponent), 1);
        if (mantissa >= 10) { mantissa /= 10; exponent++; }
        const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        string power = string.Concat(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture).Select(digit => digits[digit - '0']));
        return string.Create(CultureInfo.InvariantCulture, $"{mantissa:F1} × 10{(exponent < 0 ? "⁻" : "")}{power}");
    }

    public static string SliceChipName(double eta, double distanceMillimetres) =>
        string.Create(CultureInfo.InvariantCulture, $"Inspection slice, η {eta * 100:F1} percent, {distanceMillimetres:F1} millimetres");

    private double HalfSpanMetres => Inspection?.Authored.HalfSpanMeters ?? 0;

    /// <summary>The unit the document writes its interior stations in (DR-S1-4), else "%".</summary>
    private string SliceUnit()
    {
        var sections = System.Text.RegularExpressions.Regex.Match(AcceptedSource, @"\bsections\s*\{([^}]*)\}");
        var first = System.Text.RegularExpressions.Regex.Match(sections.Groups[1].Value, @"\bat\s+[0-9][0-9.eE+\-]*\s*(%|mm|cm|m)(?![A-Za-z])");
        return first.Success ? first.Groups[1].Value : "%";
    }

    /// <summary>The eta that the document's parser maps <paramref name="number"/> + unit to (decimal-exact, then one division by the half span for a length).</summary>
    private double? EtaOf(string number, string unit)
    {
        double half = HalfSpanMetres;
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out _) || half <= 0) return null;
        double Si(string exponent) => double.Parse(number + "e" + exponent, NumberStyles.Float, CultureInfo.InvariantCulture);
        return unit switch { "%" => Si("-2"), "mm" => Si("-3") / half, "cm" => Si("-2") / half, "m" => Si("0") / half, _ => null };
    }

    private string NumberIn(double rawEta, string unit, int decimals)
    {
        double half = HalfSpanMetres;
        double value = unit switch { "%" => rawEta * 100, "mm" => rawEta * half * 1000, "cm" => rawEta * half * 100, _ => rawEta * half };
        return Math.Round(value, decimals).ToString("R", CultureInfo.InvariantCulture);
    }

    private void PlaceSliceNumber(string number, string unit)
    {
        if (Inspection is null) return;
        if (EtaOf(number, unit) is not { } eta || !(eta > 0 && eta < 1))
        {
            SetStatus(SliceOutOfRange, ReportKind.Warning);
            Notify();
            return;
        }
        var assignments = Inspection.Authored.Assignments;
        double half = HalfSpanMetres;
        for (int i = 0; i < assignments.Count; i++)
        {
            if (Math.Abs(assignments[i].Eta * half - eta * half) > 10e-6) continue;
            SetStatus(CoincidentCopy(i, assignments[i].Eta), ReportKind.Info);
            Select(new Selection.Station(i, assignments[i].Eta));
            return;
        }
        sliceText = number + " " + unit;
        double distance = eta * half * 1000;
        SetStatus(string.Create(CultureInfo.InvariantCulture, $"Inspection slice at η {eta * 100:F1} % · {distance:F1} mm. Not saved. Promote makes it a station."), ReportKind.Info);
        Select(new Selection.Slice(eta));
    }

    private string CoincidentCopy(int index, double eta) => string.Create(CultureInfo.InvariantCulture,
        $"{StationNames.Of(index, eta)} is already at {eta * HalfSpanMetres * 1000:F1} mm (within the 10 µm join tolerance). Selected it.");   // S1-COPY-6

    /// <summary>Places the slice at <paramref name="eta"/>, snapped to the document unit's grid (0.1 % or 0.1 mm); within 10 µm of a station it selects that station.</summary>
    public void PlaceSlice(double eta)
    {
        string unit = SliceUnit();
        PlaceSliceNumber(NumberIn(eta, unit, unit switch { "cm" => 2, "m" => 4, _ => 1 }), unit);   // 0.1 % in a percent document, 0.1 mm of distance in a length one
    }

    /// <summary>Places the slice at a typed position in the document unit (or with its own unit): "60", "35.5 %", "270 mm".</summary>
    public void PlaceSliceTyped(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text ?? "", @"^\s*([0-9]*\.?[0-9]+)\s*(%|mm|cm|m)?\s*$");
        if (!match.Success)
        {
            SetStatus(SliceOutOfRange, ReportKind.Warning);
            Notify();
            return;
        }
        PlaceSliceNumber(match.Groups[1].Value, match.Groups[2].Success ? match.Groups[2].Value : SliceUnit());
    }

    public void ClearSlice()
    {
        if (Selection is Selection.Slice) Select(new Selection.Foil());
    }

    /// <summary>Moves the slice by 0.01 · 0.1 · 1 mm (Command · plain · Shift), the shell's three steps (DESIGN.md nudge convention).</summary>
    public void NudgeSlice(int direction, NudgeModifier modifier)
    {
        if (Selection is not Selection.Slice slice || HalfSpanMetres <= 0) return;
        double step = modifier switch { NudgeModifier.Command => 0.00001, NudgeModifier.Shift => 0.001, _ => 0.0001 };
        string unit = SliceUnit();
        PlaceSliceNumber(NumberIn(slice.Eta + direction * step / HalfSpanMetres, unit, unit switch { "%" => 6, "cm" => 5, "m" => 7, _ => 4 }), unit);   // finer than 0.001 mm in every unit
    }

    /// <summary>Why Add station is unavailable right now, or null.</summary>
    public string? AddStationReason => StationDraftReason() ?? (Inspection is null ? AddNeedsFoil : null);

    /// <summary>Why Remove station is unavailable for <paramref name="index"/>, or null.</summary>
    public string? RemoveStationReason(int index)
    {
        if (Inspection is null) return RemoveNeedsFoil;
        var assignments = Inspection.Authored.Assignments;
        if (index < 0 || index >= assignments.Count) return SelectStationFirst;
        if (index == 0 || index == assignments.Count - 1) return StationEndpointRefusal;
        return StationDraftReason();
    }

    /// <summary>Why Match the blend is unavailable for <paramref name="index"/>, or null (the preconditions of Remove, in Match's words where they name the verb).</summary>
    public string? MatchBlendReason(int index)
    {
        if (Inspection is null) return MatchNeedsFoil;
        var assignments = Inspection.Authored.Assignments;
        if (index < 0 || index >= assignments.Count) return SelectStationFirst;
        if (index == 0 || index == assignments.Count - 1) return StationEndpointRefusal;
        return StationDraftReason();
    }

    private string? StationDraftReason()
    {
        if (IsAnalysis) return AnalysisPointRefusal;
        if (Section is { } mode)
        {
            var assignments = Inspection!.Authored.Assignments;
            int target = mode.Draft.Assignment;
            return target >= 0 && target < assignments.Count
                ? $"Apply or cancel the open draft on {StationNames.Of(target, assignments[target].Eta)} first."   // S1-COPY-13
                : FinishChangeFirst;
        }
        return draft is not null || Gesture != GestureState.Idle ? FinishChangeFirst : null;
    }

    /// <summary>
    /// Promote: preview off the UI thread ("Checking…"), then R0 and R1 apply in one press on the stored plan, and R2 opens the approximate-promotion
    /// flyout (Ruling 252). A refusal leaves the slice and says why.
    /// </summary>
    public async Task PromoteSliceAsync()
    {
        if (Selection is not Selection.Slice slice || sliceChecking) return;
        if (AddStationReason is { } reason)
        {
            SetStatus(reason, ReportKind.Warning);
            Notify();
            return;
        }
        string text = sliceText;
        double eta = slice.Eta;
        var captured = session;
        long version = stateVersion;
        flyout = null;
        sliceChecking = true;
        SetStatus(CheckingCopy, ReportKind.Info);
        Notify();
        PromotionPreview preview;
        try { preview = await Task.Run(() => captured.PreviewPromote(eta, text)); }
        catch (ContractError error)
        {
            sliceChecking = false;
            SetStatus(error.Reason ?? Labels.Refusal(error.Code), ReportKind.Warning);
            Notify();
            return;
        }
        sliceChecking = false;
        if (!ReferenceEquals(session, captured) || stateVersion != version || Selection is not Selection.Slice { } still || still.Eta != eta)
        {
            Notify();
            return;
        }
        if (preview.RefusalCode == "STATION-COINCIDENT" && preview.ExistingIndex is { } existing)
        {
            SetStatus(CoincidentCopy(existing, Inspection!.Authored.Assignments[existing].Eta), ReportKind.Info);
            Select(new Selection.Station(existing, Inspection.Authored.Assignments[existing].Eta));
            return;
        }
        if (preview.Regime == "R2")
        {
            flyoutEta = eta;
            flyoutText = text;
            double distance = eta * HalfSpanMetres * 1000;
            string sampled = SampledText(preview.Grid);
            flyout = new StationFlyout(StationFlyoutKind.Promote,
                string.Create(CultureInfo.InvariantCulture, $"Approximate promotion at η {eta * 100:F1} % · {distance:F1} mm"),   // S1-COPY-21
                string.Create(CultureInfo.InvariantCulture, $"A station here changes the loft. Largest change {preview.DeviationMeters * 1e6:F2} µm " +
                    $"({RelativeText(preview.DeviationRelative)} of chord) at η {preview.AtEta * 100:F1} %, {sampled}. Limit 10 µm at the local chord."),   // S1-COPY-22
                false, preview.Admitted, preview.Admitted ? null : ApplyAboveLimit, -1);
            SetStatus(flyout.Line, preview.Admitted ? ReportKind.Info : ReportKind.Warning);
            Notify();
            return;
        }
        if (preview.RefusalCode is not null)
        {
            SetStatus(preview.Reason ?? Labels.Refusal(preview.RefusalCode), ReportKind.Warning);
            Notify();
            return;
        }
        await AddAsync(eta, text, approximate: false);
    }

    private Task<CommitOutcome> AddAsync(double eta, string text, bool approximate) => RunDirectCommandAsync(() =>
    {
        var result = session.AddStation(Guid.NewGuid().ToString("D"), eta, text, approximate);
        var report = result.Report;
        string name = StationNames.Of(result.Index, eta);
        string at = string.Create(CultureInfo.InvariantCulture, $"{eta * 100:F1}");
        string receipt = approximate
            ? string.Create(CultureInfo.InvariantCulture, $"Added {name} at η {at} % as an approximate promotion. Largest change {report.DeviationMeters * 1e6:F2} µm ({RelativeText(report.DeviationRelative)} of chord) at η {report.AtEta * 100:F1} %. Thickness: keep current.")   // S1-COPY-24
            : report.Regime == "R0"
                ? $"Added {name} at η {at} %. Shape unchanged: deviation 0. Thickness: keep current."                                                                  // S1-COPY-3
                : string.Create(CultureInfo.InvariantCulture, $"Added {name} at η {at} %. Largest change {RelativeText(report.DeviationRelative)} of chord ({report.DeviationMeters * 1e6:F4} µm) at η {report.AtEta * 100:F1} %, sampled; limit 10⁻¹². Thickness: keep current.");   // S1-COPY-4
        // The interior stations after the new one take the next number (the tip keeps its name): "Station 2 is now Station 3".
        int lastInterior = session.InspectAccepted().Authored.Assignments.Count - 2;
        var shifted = Enumerable.Range(result.Index + 1, Math.Max(0, lastInterior - result.Index)).Select(number => ShiftedCopy(number)).ToArray();
        if (shifted.Length > 0) receipt += " Stations after it are renumbered: " + string.Join(", ", shifted) + ".";   // S1-COPY-5
        return new CommitOutcome.Committed(result.AcceptedId, receipt) { SelectItem = new Selection.Station(result.Index, eta) };
    }, warningOnRefusal: true, preserveStatusAfterCommit: true);

    private Func<AuthoringSession, int, MatchPreview> previewMatch = static (owner, index) => owner.PreviewMatchBlend(index);   // a field so a check can make the Match preview fail

    /// <summary>Remove: the flyout opens at once in its Checking state; the preview runs off the UI thread and fills it in.</summary>
    public async Task BeginRemoveStationAsync(int index)
    {
        if (RemoveStationReason(index) is { } reason)
        {
            SetStatus(reason, ReportKind.Warning);
            Notify();
            return;
        }
        var assignments = Inspection!.Authored.Assignments;
        string title = "Remove " + StationNames.Of(index, assignments[index].Eta);
        string left = StationNames.Of(index - 1, assignments[index - 1].Eta), right = StationNames.Of(index + 1, assignments[index + 1].Eta);
        var captured = session;
        long version = stateVersion;
        flyout = new StationFlyout(StationFlyoutKind.Remove, title, CheckingCopy, true, false, null, index);
        SetStatus(CheckingCopy, ReportKind.Info);
        Notify();
        RemovalPreview preview;
        try { preview = await Task.Run(() => captured.PreviewRemove(index)); }
        catch (ContractError error)
        {
            flyout = null;
            SetStatus(error.Reason ?? Labels.Refusal(error.Code), ReportKind.Warning);
            Notify();
            return;
        }
        if (!ReferenceEquals(session, captured) || stateVersion != version || flyout is not { Kind: StationFlyoutKind.Remove } open || open.Index != index)
        {
            Notify();
            return;
        }
        flyout = open with
        {
            Line = string.Create(CultureInfo.InvariantCulture, $"The shape between {left} and {right} is re-blended. Largest change {preview.DeviationMeters * 1e6:F2} µm " +
                $"({RelativeText(preview.DeviationRelative)} of chord) at η {preview.AtEta * 100:F1} %, sampled. Limit 10 µm."),   // S1-COPY-14
            Checking = false, ApplyEnabled = preview.Admitted, ApplyReason = preview.Admitted ? null : ApplyAboveLimit
        };
        SetStatus(flyout.Line, preview.Admitted ? ReportKind.Info : ReportKind.Warning);
        Notify();
        // The result is on screen; whether Match is offered follows (SF2 repair 2, F1). A Remove that is not exact can be made exact by matching first (design §13.5),
        // but not a station that already matches (SF2 repair B1). A failed Match preview only leaves Match unoffered: the Remove preview stays.
        if (preview.DeviationRelative <= 1e-12) return;
        bool offered;
        try { offered = await Task.Run(() => previewMatch(captured, index).RefusalCode != "STATION-MATCHED"); }
        catch (ContractError) { return; }
        if (ReferenceEquals(session, captured) && stateVersion == version && flyout is { Kind: StationFlyoutKind.Remove, Checking: false } shown && shown.Index == index)
        {
            flyout = shown with { MatchOffered = offered };
            Notify();
        }
    }

    /// <summary>"Sampled on 129 η × 2001 x, not a bound" from the Core grid label.</summary>
    private static string SampledText(string grid)
    {
        var match = System.Text.RegularExpressions.Regex.Match(grid, @"(\d+) eta per interval x (\d+) x");
        return match.Success ? $"sampled on {match.Groups[1].Value} η × {match.Groups[2].Value} x, not a bound" : "sampled, not a bound";
    }

    /// <summary>
    /// Match the blend (design add-station §13.5): the flyout opens at once in Checking; the preview, off the UI thread, fills in the change Match makes now
    /// and what a later Remove would still change. Apply is available whenever the measure ran: Match has no limit of its own (Ruling 262 DF-Q2).
    /// </summary>
    public async Task BeginMatchBlendAsync(int index)
    {
        if (MatchBlendReason(index) is { } reason)
        {
            SetStatus(reason, ReportKind.Warning);
            Notify();
            return;
        }
        var assignments = Inspection!.Authored.Assignments;
        string name = StationNames.Of(index, assignments[index].Eta);
        string left = StationNames.Of(index - 1, assignments[index - 1].Eta), right = StationNames.Of(index + 1, assignments[index + 1].Eta);
        var captured = session;
        long version = stateVersion;
        matchFromRemove = flyout is { Kind: StationFlyoutKind.Remove };
        flyout = new StationFlyout(StationFlyoutKind.Match, "Match " + name + " to the blend", CheckingCopy, true, false, null, index);   // COPY-631
        SetStatus(CheckingCopy, ReportKind.Info);
        Notify();
        MatchPreview preview;
        try { preview = await Task.Run(() => captured.PreviewMatchBlend(index)); }
        catch (ContractError error)
        {
            flyout = null;
            SetStatus(error.Reason ?? Labels.Refusal(error.Code), ReportKind.Warning);
            Notify();
            return;
        }
        if (!ReferenceEquals(session, captured) || stateVersion != version || flyout is not { Kind: StationFlyoutKind.Match } open || open.Index != index)
        {
            Notify();
            return;
        }
        string line;
        if (preview.RefusalCode is not null) line = preview.Reason ?? Labels.Refusal(preview.RefusalCode);
        else
        {
            string at(double eta) => (eta * 100).ToString("F1", CultureInfo.InvariantCulture);
            var parts = new List<string>
            {
                string.Create(CultureInfo.InvariantCulture, $"Replace {name}'s profile with the blend of {left} and {right} at η {assignments[index].Eta * 100:F1} %. " +   // SF2-COPY-2 (COPY-622)
                    $"Largest change {preview.ChangeMeters * 1e6:F2} µm ({RelativeText(preview.ChangeRelative)} of chord) at η {at(preview.ChangeAtEta)} %, {SampledText(preview.Grid)}.")
            };
            string residual = string.Create(CultureInfo.InvariantCulture, $"{preview.ResidualMeters * 1e6:F2} µm ({RelativeText(preview.ResidualRelative)} of chord) at η {at(preview.ResidualAtEta)} %");
            parts.Add(preview.ResidualRegime is "R0" or "R1"
                ? $"Then Remove {name} is exact."                                                                                                             // SF2-COPY-3 (COPY-623)
                : preview.RemoveAdmittedAfter
                    ? $"Then Remove {name} still changes the loft by {residual}: {left} and {right} have their thickest point at different chord positions. Remove's limit is 10 µm."   // SF2-COPY-4 (COPY-624)
                    : $"Then Remove {name} still changes the loft by {residual}, above the 10 µm limit: Remove stays unavailable after this match.");           // SF2-COPY-4b (COPY-625)
            if (preview.SharedWith.Count > 0)
                parts.Add($"{assignments[index].ProfileName} is shared with {string.Join(", ", preview.SharedWith.Select(i => StationNames.Of(i, assignments[i].Eta)))}. Only {name} gets the new profile.");   // SF2-COPY-5 (COPY-626)
            if (preview.TangentsDropped > 0) parts.Add($"{preview.TangentsDropped} tangent constraints on {name} are removed.");                           // SF2-COPY-6 (COPY-627)
            line = string.Join(" ", parts);
        }
        flyout = open with { Line = line, Checking = false, ApplyEnabled = preview.Admitted, ApplyReason = preview.Admitted ? null : line, Measured = preview.RefusalCode != "STATION-SPACING" };
        SetStatus(line, preview.Admitted ? ReportKind.Info : ReportKind.Warning);
        Notify();
    }

    private async Task ApplyMatchAsync(int index)
    {
        var assignments = Inspection!.Authored.Assignments;
        double eta = assignments[index].Eta;
        string name = StationNames.Of(index, eta);
        string left = StationNames.Of(index - 1, assignments[index - 1].Eta), right = StationNames.Of(index + 1, assignments[index + 1].Eta);
        bool reopenRemove = matchFromRemove;
        matchFromRemove = false;
        var outcome = await RunDirectCommandAsync(() =>
        {
            var result = session.MatchBlend(Guid.NewGuid().ToString("D"), index);
            return new CommitOutcome.Committed(result.AcceptedId, Labels.MatchReceipt(name, left, right, result.Report.ChangeMeters, result.Report.ChangeAtEta))   // SF2-COPY-7 (COPY-628)
            { SelectItem = new Selection.Station(index, eta) };
        }, warningOnRefusal: true, preserveStatusAfterCommit: true);
        if (reopenRemove && outcome is CommitOutcome.Committed) await BeginRemoveStationAsync(index);
    }

    /// <summary>Apply in the open flyout: the approximate promotion, the removal or the match, on the plan the preview stored.</summary>
    public async Task ApplyFlyoutAsync()
    {
        if (flyout is not { Checking: false } open) return;
        if (!open.ApplyEnabled)
        {
            SetStatus(open.ApplyReason ?? ApplyAboveLimit, ReportKind.Warning);
            Notify();
            return;
        }
        flyout = null;
        if (open.Kind == StationFlyoutKind.Promote)
        {
            await AddAsync(flyoutEta, flyoutText, approximate: true);
            return;
        }
        if (open.Kind == StationFlyoutKind.Match)
        {
            await ApplyMatchAsync(open.Index);
            return;
        }
        var assignments = Inspection!.Authored.Assignments;
        int index = open.Index;
        string name = StationNames.Of(index, assignments[index].Eta);
        var left = new Selection.Station(index - 1, assignments[index - 1].Eta);
        await RunDirectCommandAsync(() =>
        {
            var result = session.RemoveStation(Guid.NewGuid().ToString("D"), index);
            return new CommitOutcome.Committed(result.AcceptedId, string.Create(CultureInfo.InvariantCulture,
                $"Removed {name}. Largest change {result.Report.DeviationMeters * 1e6:F2} µm at η {result.Report.AtEta * 100:F1} %. Thickness: keep current."))   // S1-COPY-16
            { SelectItem = left };
        }, warningOnRefusal: true, preserveStatusAfterCommit: true);
    }

    public void CancelFlyout()
    {
        if (flyout is null) return;
        flyout = null;
        matchFromRemove = false;
        Notify();
    }

    /// <summary>Runs a Properties action row's key (the pane calls this; the controller owns what each does).</summary>
    public void RunStationAction(string key)
    {
        switch (key)
        {
            case "sl:promote": _ = PromoteSliceAsync(); break;
            case "sl:clear": ClearSlice(); break;
            case "stn:remove" when Selection is Selection.Station station: _ = BeginRemoveStationAsync(station.Index); break;
            case "stn:match" when Selection is Selection.Station station: _ = BeginMatchBlendAsync(station.Index); break;
            case "fly:match" when flyout is { Kind: StationFlyoutKind.Remove } open: _ = BeginMatchBlendAsync(open.Index); break;
            case "fly:apply": _ = ApplyFlyoutAsync(); break;
            case "fly:cancel": CancelFlyout(); break;
        }
    }

    /// <summary><c>station.add</c>: with no slice, places one in the middle of the widest interval (typed positions go through <see cref="PlaceSliceTyped"/>).</summary>
    public void BeginAddStation()
    {
        if (AddStationReason is { } reason)
        {
            SetStatus(reason, ReportKind.Warning);
            Notify();
            return;
        }
        if (Selection is not Selection.Slice)
        {
            var etas = Inspection!.Authored.Assignments.Select(item => item.Eta).ToArray();
            int widest = Enumerable.Range(0, etas.Length - 1).MaxBy(i => etas[i + 1] - etas[i]);
            PlaceSlice((etas[widest] + etas[widest + 1]) / 2);
        }
    }

    public const string AnalysisPointRefusal = "Points are edited in CAD. Switch with the CAD | Analysis toggle.";

    /// <summary>A shared refusal at every controller edit boundary, including the Points pane's typed gesture.</summary>
    private bool RefuseAnalysisEdit()
    {
        if (!IsAnalysis) return false;
        SetStatus(AnalysisPointRefusal, ReportKind.Info);
        Notify();
        return true;
    }

    /// <summary>Switches the area over the same selection, cameras, layout and document. Evaluation is explicit.</summary>
    public void ToggleAnalysis()
    {
        long started = time.GetTimestamp();
        ShellMode from = AreaMode;
        bool wasOther = isSweeps || isSetup || isRun || isResults || isNotebook;
        isSweeps = false;
        isSetup = false;
        isRun = false;
        isResults = false;
        isNotebook = false;
        if (wasOther)
        {
            areaMode = ShellMode.Analysis;
        }
        else if (AreaMode == ShellMode.Analysis)
            areaMode = returnToCadMode == ShellMode.SectionEditor && Section is null ? ShellMode.Workspace : returnToCadMode;
        else
        {
            returnToCadMode = from;
            areaMode = ShellMode.Analysis;
        }
        if (Inspection is not null)
        {
            SyncProjectWaterIfNotUserEdited();
            _ = AnalysisView;
        }
        session.RecordAnalysisEvent("analysis.toggle", "OK", time.GetElapsedTime(started).TotalMilliseconds,
            new AnalysisEvent { From = from.ToString(), To = AreaMode.ToString(), LayersDrawn = LayerSet.Count });
        Notify();
    }

    public void EnterCad()
    {
        if (!IsAnalysis && !isSweeps && !isSetup && !isRun && !isResults && !isNotebook) return;
        isSweeps = false;
        isSetup = false;
        isRun = false;
        isResults = false;
        isNotebook = false;
        if (areaMode == ShellMode.Analysis)
            areaMode = returnToCadMode == ShellMode.SectionEditor && Section is null ? ShellMode.Workspace : returnToCadMode;
        Notify();
    }

    public void EnterNotebook()
    {
        if (isNotebook) return;
        if (areaMode != ShellMode.Analysis) returnToCadMode = AreaMode;
        isSweeps = false;
        isSetup = false;
        isRun = false;
        isResults = false;
        isNotebook = true;
        Notify();
    }

    public void EnterSetup()
    {
        if (isSetup) return;
        if (areaMode != ShellMode.Analysis) returnToCadMode = AreaMode;
        isSweeps = false;
        isRun = false;
        isResults = false;
        isNotebook = false;
        isSetup = true;
        Setup.RefreshFromSession(notify: false);
        Setup.RecomputePreview(notify: false);
        Notify();
    }

    public void ToggleSetup()
    {
        if (isSetup) EnterCad();
        else EnterSetup();
    }

    public void EnterSweeps()
    {
        if (isSweeps && !isSetup && !isRun && !isResults && !isNotebook) return;
        if (areaMode != ShellMode.Analysis) returnToCadMode = AreaMode;
        isSetup = false;
        isRun = false;
        isResults = false;
        isNotebook = false;
        isSweeps = true;
        Sweeps.SyncProjectWaterIfNotUserEdited();
        Sweeps.SetDisplayUnits(analysisUnits);
        Sweeps.CheckPreviewFreshness();
        Notify();
    }

    public void ToggleSweeps()
    {
        if (isSweeps && !isSetup && !isRun && !isResults && !isNotebook) EnterCad();
        else EnterSweeps();
    }

    public void EnterRun()
    {
        if (isRun) return;
        if (areaMode != ShellMode.Analysis) returnToCadMode = AreaMode;
        isSetup = false;
        isSweeps = false;
        isResults = false;
        isNotebook = false;
        isRun = true;
        SyncProjectWaterIfNotUserEdited();
        Notify();
    }

    public void ToggleRun()
    {
        if (isRun) EnterCad();
        else EnterRun();
    }

    public void EnterResults()
    {
        if (isResults) return;
        if (areaMode != ShellMode.Analysis) returnToCadMode = AreaMode;
        isSetup = false;
        isSweeps = false;
        isRun = false;
        isNotebook = false;
        isResults = true;
        Notify();
    }

    public void ToggleResults()
    {
        if (isResults) EnterCad();
        else EnterResults();
    }

    public void EnterArea(WorkbenchArea area)
    {
        switch (area)
        {
            case WorkbenchArea.Notebook: EnterNotebook(); break;
            case WorkbenchArea.Setup: EnterSetup(); break;
            case WorkbenchArea.Cad: EnterCad(); break;
            case WorkbenchArea.Analysis:
                if (!IsAnalysis) ToggleAnalysis();
                break;
            case WorkbenchArea.Experiment: EnterSweeps(); break;
            case WorkbenchArea.Run: EnterRun(); break;
            case WorkbenchArea.Results: EnterResults(); break;
        }
    }

    /// <summary>
    /// Non-destructively hands a <see cref="GeometryStatus.Certified"/> notebook candidate into Area 2 CAD,
    /// appending <c>rN</c> via <see cref="AuthoringSession.HandoffNotebookCandidate"/> and switching cleanly to CAD.
    /// </summary>
    public CfdWorkbench.Core.Notebook.CadHandoffOutcome HandoffNotebookCandidate(string candidateId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateId);
        var outcome = session.HandoffNotebookCandidate(candidateId, Guid.NewGuid().ToString("D"));
        OnSetupSeeded(outcome.SeedOutcome);
        isNotebook = false;
        isSetup = false;
        isSweeps = false;
        isRun = false;
        isResults = false;
        areaMode = ShellMode.Workspace;
        returnToCadMode = ShellMode.Workspace;
        Status = $"Opened notebook candidate {candidateId} as Design revision r{outcome.SeedOutcome.RevisionOrdinal} in Area 2 CAD.";
        Notify();
        return outcome;
    }

    /// <summary>
    /// Commits a <see cref="GeometryStatus.Certified"/> AI-synthesized notebook candidate directly inside Studio
    /// via <see cref="AuthoringSession.HandoffNotebookCandidate"/> without switching out of Studio mode.
    /// </summary>
    public CfdWorkbench.Core.Notebook.CadHandoffOutcome CommitStudioNotebookCandidate(string candidateId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateId);
        var outcome = session.HandoffNotebookCandidate(candidateId, Guid.NewGuid().ToString("D"));
        OnSetupSeeded(outcome.SeedOutcome);
        Status = $"Synthesized candidate {candidateId} as Design revision r{outcome.SeedOutcome.RevisionOrdinal} in Studio.";
        Notify();
        return outcome;
    }

    public CfdLedger ReadCfdLedger()
    {
        if (disposed || Inspection is null) return new CfdLedger([], [], []);
        try { return frameReads.Read("read-cfd-ledger", session.ReadCfdLedger); }
        catch (ContractError err) when (err.Code is "DOC-CLOSED" or "DOC-EMPTY") { return new CfdLedger([], [], []); }
    }

    public void RecordCfdRun(CfdRunRecord run)
    {
        session.RecordCfdRun(run);
        Notify();
    }

    public void RecordFieldEvidence(FieldEvidenceRecord evidence)
    {
        session.RecordFieldEvidence(evidence);
        Notify();
    }

    public void RecordCandidate(CandidateRecord candidate)
    {
        session.RecordCandidate(candidate);
        Notify();
    }

    public ResultsWorkspaceModel ProjectResults(
        string? caseRootDirectory = null,
        IParaViewLocator? paraViewLocator = null,
        string? paraViewOverridePath = null,
        string? experimentTerminalReason = null) =>
        ResultsService.ProjectWorkspace(session, caseRootDirectory, paraViewLocator, paraViewOverridePath, experimentTerminalReason);

    public SurfaceFieldProjection ProjectSurfaceField(
        UnifiedResultSample sample,
        string variable,
        CancellationToken cancellation = default) =>
        ResultsService.ProjectSurfaceField(session, sample, variable, cancellation);

    /// <summary>
    /// Opens a typed CandidateGeometryDraft in CAD without mutating accepted geometry directly (COMMIT-01, spec B1:1440).
    /// </summary>
    public void AcceptCandidateAsDraft(CandidateGeometryDraft candidateDraft)
    {
        ArgumentNullException.ThrowIfNull(candidateDraft);
        if (!candidateDraft.AcceptEnabled)
            throw new ContractError("RES-DRAFT-REV", candidateDraft.RefusalReason ?? "Accept disabled — base revision moved.");

        ActiveCandidateDraft = candidateDraft;
        if (candidateDraft.ParameterDeltas.Count > 0)
        {
            var first = candidateDraft.ParameterDeltas[0];
            var curve = CurveFor(first.Channel);
            var matched = curve?.Points.FirstOrDefault(p => string.Equals(p.Id, first.VertexId, StringComparison.Ordinal));
            if (matched is not null)
                Select(new Selection.Points([new PointRef(first.Channel, matched.Id)]));
        }

        string shortId = candidateDraft.CandidateId[..Math.Min(8, candidateDraft.CandidateId.Length)];
        Status = candidateDraft.IsRebased
            ? $"Rebased candidate {shortId} opened as CAD draft. Accepted geometry unchanged."
            : $"Candidate {shortId} opened as CAD draft. Accepted geometry unchanged.";
        EnterCad();
    }

    public void ClearCandidateDraft()
    {
        ActiveCandidateDraft = null;
        Notify();
    }

    /// <summary>Computes one display mesh off the UI thread; the default is <see cref="Placement.Surface"/>.</summary>
    public delegate Task<SurfaceView> SurfaceCompute(byte[] source, string basis, long generation, CancellationToken cancellation);

    private sealed record SurfaceRequest(long Ticket, byte[] Bytes, string Basis, long Generation);

    /// <summary>A mesh request older than this shows "· Updating…" (TQ reactive recompute).</summary>
    public static readonly TimeSpan SurfaceBehindAfter = TimeSpan.FromMilliseconds(250);

    public const string SurfaceKeptNote = "Showing the last shape that could be drawn.";

    public WorkbenchController(Func<AuthoringSession, IProjectStore>? storeFactory = null,
        SurfaceCompute? surfaceCompute = null, TimeProvider? time = null, Func<long, Task>? sectionAssessmentGate = null,
        Action<long>? sectionStepGate = null, SectionLibrary? sections = null, Action<int>? previewGate = null,
        Action? libraryGate = null, IWingMethod? analysisMethod = null, IEvaluationBarrier? analysisBarrier = null,
        Func<string, bool>? fileExistsProbe = null,
        CfdWorkbench.Core.Assistant.ICredentialStore? credentialStore = null,
        CfdWorkbench.Core.Assistant.IAssistantSettingsStore? assistantSettingsStore = null)
    {
        this.storeFactory = storeFactory ?? (active => new ProjectStore(active));
        this.fileExistsProbe = fileExistsProbe;
        store = this.storeFactory(session);
        this.surfaceCompute = surfaceCompute ?? ((source, basis, generation, cancellation) =>
            Task.Run(() => Placement.Surface(source, basis, generation, cancellation), cancellation));
        this.time = time ?? TimeProvider.System;
        this.analysisMethod = analysisMethod ?? new ProductWingMethod();
        this.analysisBarrier = analysisBarrier;
        analysisService = new AnalysisService(session, this.analysisMethod, analysisBarrier, this.time);
        Sweeps = new Sweeps.SweepController(session, this.analysisMethod, analysisBarrier, this.time, OnOptimizationCandidateAccepted, frameReads);
        Sweeps.Changed += OnSweepsChanged;
        Setup = new Setup.SetupController(session, OnSetupSeeded);
        Setup.Changed += OnSetupChanged;
        AssistantComponent = new Assistant.AssistantComponent(new AssistantHost(this), credentialStore, assistantSettingsStore);
        this.sectionAssessmentGate = sectionAssessmentGate;
        this.sectionStepGate = sectionStepGate;
        this.sections = sections ?? App.Sections;
        this.previewGate = previewGate;
        this.libraryGate = libraryGate;
    }

    /// <summary>Document, selection, status, estimate and layout changes; the shell rebuilds its panes on each (≈ 25 ms).</summary>
    public event Action? Changed;

    /// <summary>The 3D mesh (<see cref="Surface"/>, <see cref="SurfaceNote"/>, <see cref="SurfaceBehind"/>) changed, and nothing else: the
    /// model area's views, the elevations and the View menu redraw; the panes do not.</summary>
    public event Action? SurfaceChanged;

    /// <summary>
    /// One view's camera alone moved (<see cref="PlanCamera"/>, <see cref="Camera3d"/>, an elevation camera); the argument
    /// names that view. The model-area views subscribe, each acting on its own camera only, so a wheel step, key step or
    /// pinch redraws that view alone and never rebuilds the shell's panes.
    /// </summary>
    public event Action<SingleView>? CameraChanged;

    public Selection Selection { get; private set; } = new Selection.None();
    public event Action? SelectionChanged;
    public event Action? SectionChanged;
    public SectionMode? Section { get; private set; }
    public (SurfaceSide Side, double ChordX, double DeviationMeters, double LimitMeters)? SectionRefitRefusal { get; private set; }
    public (string Profile, double DeviationMeters, double LimitMeters, double Eta)? SectionMatchRefusal { get; private set; }
    public WingEstimates? Estimates { get; private set; }
    /// <summary>
    /// The plan view, memoised per <see cref="PlanformKey"/> on the UI thread (track S, Ruling 302): a release turn read it 33
    /// times, each a parse and a whole-view build. A failed parse is not stored, so every read throws the same code.
    /// </summary>
    public PlanformView? Planform
    {
        get
        {
            if (Inspection is not { } inspection) return null;
            // CurveFor and ApplyPointCommandAsync read this from pool threads (Ruling 303): off the UI thread, build fresh and
            // leave the memo alone.
            return Environment.CurrentManagedThreadId == memoThread ? MemoisedPlanform(inspection) : BuildPlanform();
        }
    }

    private PlanformView MemoisedPlanform(AcceptedInspection inspection)
    {
        // The memo fields are UI-thread state; a read from any other thread races them.
        if (Environment.CurrentManagedThreadId != memoThread)
            throw new InvalidOperationException($"the Planform memo was touched on thread {Environment.CurrentManagedThreadId}, not the UI thread {memoThread}");
        var key = PlanformKeyOf(inspection);
        if (planformMemo is { } held && planformMemoKey == key) return held;
        var view = BuildPlanform()!;
        // An accepted view whose bytes the inspection's hash does not name (the session moved before Inspection followed)
        // is returned and not kept, so a stored view always matches its key.
        bool preview = !key.IsAnalysis && key.DraftBytes is not null;
        if (preview || view.SourceHash == key.AcceptedHash) (planformMemoKey, planformMemo) = (key, view);
        return view;
    }

    private PlanformKey planformMemoKey;
    private PlanformView? planformMemo;
    private readonly int memoThread = Environment.CurrentManagedThreadId;

    /// <summary>
    /// Every input <see cref="BuildPlanform"/> reads (track S, docs/proof/track-s-planform-broadcast §1.5). The draft's bytes
    /// compare by reference: the session hands out a fresh array per draft record and nothing writes one in place. The
    /// accepted source compares by its session (an open swaps it before Inspection follows) and its hash, because each
    /// snapshot decodes a new array. The session's current accepted id is in the key too: a pool commit moves the session
    /// before Inspection follows (track W), and a read in that window must miss and build fresh, not return the stored view.
    /// </summary>
    private readonly record struct PlanformKey(AuthoringSession Session, string? SessionAcceptedId, string AcceptedHash, byte[]? DraftBytes,
        long DraftGeneration, bool IsAnalysis)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{AcceptedHash[..Math.Min(12, AcceptedHash.Length)]}/{(DraftBytes is null ? "-" : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(DraftBytes).ToString("x", CultureInfo.InvariantCulture))}/{DraftGeneration}/{(IsAnalysis ? "analysis" : "cad")}");
    }

    private PlanformKey PlanformKeyOf(AcceptedInspection inspection) =>
        new(session, session.CurrentAcceptedId, inspection.Authored.Binding.SourceHash, draft?.Bytes, draft?.Generation ?? 0, IsAnalysis);

    /// <summary>Test seam: called with the key of each <see cref="PlanformView"/> built, so a check counts builds per key.</summary>
    internal Action<string>? PlanformBuilt { get; set; }

    /// <summary>Parses the source and builds the plan view from scratch, every call.</summary>
    internal PlanformView? BuildPlanform()
    {
        if (Inspection is not { } inspection) return null;
        PlanformBuilt?.Invoke(PlanformKeyOf(inspection).ToString());
        return CfdWorkbench.Core.Planform.View(
            !IsAnalysis ? draft?.Bytes ?? ReadView().Source : ReadView().Source,
            draft is null || IsAnalysis ? "accepted" : "preview", IsAnalysis ? 0 : draft?.Generation ?? 0);
    }
    public GestureState Gesture
    {
        get;
        private set
        {
            field = value;
            // The preview belongs to a live drag: release, Escape, a refusal or a new gesture clear it.
            if (value != GestureState.Dragging) GestureCrossing = null;
            if (value is GestureState.Idle or GestureState.Busy && landingDeferred)
                Dispatcher.UIThread.Post(() => { if (landingDeferred) Notify(); });
            if (value is not (GestureState.Dragging or GestureState.Nudging))
            {
                GestureLimit = null; announcedLimit = null; stripBeforeHold = null;
                GestureBinding = null; GestureApplied = null; GestureRequested = null; GroupHold = null;
            }
        }
    }

    /// <summary>The members of the group gesture in progress, or null for a point gesture or none.</summary>
    public IReadOnlyList<PointRef>? GestureGroup => Gesture == GestureState.Idle ? null : gestureGroup;

    /// <summary>True when a plain press on <paramref name="point"/> would drag the whole selection (design §3.2, DR-GM-4 A).</summary>
    public bool IsGroupMember(PointRef point) =>
        Selection is Selection.Points { Items.Count: > 1 } picked && picked.Items.Contains(point);

    /// <summary>Design §3.3: the member that stops the group (the end vertex at its chord limit, or the unselected neighbour), or null.</summary>
    public GroupBinding? GestureBinding { get; private set; }

    /// <summary>Design §3.3: where the grabbed point is now (the applied position, not the pointer's), or null.</summary>
    public (double SpanMeters, double Ordinate)? GestureApplied { get; private set; }

    /// <summary>Design §3.3: where the pointer asked the grabbed point to go; only the tether shows it.</summary>
    public (double SpanMeters, double Ordinate)? GestureRequested { get; private set; }

    /// <summary>Where the grabbed point was at the press (the gesture's origin, which the live curve no longer holds), or null.</summary>
    public (double SpanMeters, double Ordinate)? GestureOrigin => Gesture != GestureState.Idle && gestureOrigin is { } origin ? (origin.SpanMeters, origin.Ordinate) : null;

    /// <summary>The applied move and binding point of a group drag, for the inspector; null when none.</summary>
    public string? GroupHold { get; private set; }

    /// <summary>
    /// Ruling 111 (10): a double-click is two presses and a collapsing click between them. When the second press lands on a
    /// member of the group the first click collapsed, the group is selected again. Returns true when it was restored.
    /// </summary>
    public bool RestoreCollapsedGroup(PointRef point)
    {
        if (collapsedGroup is not { } collapsed || !collapsed.Group.Contains(point) ||
            Stopwatch.GetElapsedTime(collapsed.At).TotalMilliseconds > 700 ||
            Selection is not Selection.Points { Items: [var only] } || only != point) return false;
        collapsedGroup = null;
        Select(new Selection.Points(collapsed.Group));
        return true;
    }

    /// <summary>
    /// Ruling 96: the planform limit holding the drag or nudge run in progress (the tip at its minimum, the root at its maximum,
    /// a legacy tip that can't go lower), or null. Core decides it from <see cref="TipChord"/>; the Desktop only shows it.
    /// </summary>
    public GestureLimit? GestureLimit { get; private set; }

    /// <summary>The one sentence for the held limit, shared by the status strip, the marker and the point's accessible name; null when none holds.</summary>
    public string? GestureLimitText => GestureLimit is { } limit ? TipChord.HoldText(limit) : null;

    /// <summary>The point the held limit belongs to, or null.</summary>
    public PointRef? GestureLimitPoint => GestureLimit is null ? null : GestureBinding?.Point ?? gesturePoint;

    /// <summary>
    /// The advisory edge-crossing preview for the drag in progress (§0.1 step 6): where the release would be refused
    /// because the rails' Bernstein hulls overlap, or null. Binary64 mirror of the certificate's
    /// <c>trailingLower &gt; leadingUpper</c> rule in <c>Geometry.Assess</c>; advisory only — the certificate decides.
    /// </summary>
    public (double SpanMeters, double Ordinate)? GestureCrossing { get; private set; }

    public PlanCamera PlanCamera
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            NotifyCamera(SingleView.Plan);
        }
    } = new();
    // The rail comb's view settings (docs/design/rail-comb.md section 3): never part of the foil, never an undo step, and kept
    // here beside the Curvature toggle so they last the session and carry across files.
    public bool CombVisible
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            CombChanged?.Invoke();
        }
    }

    /// <summary>
    /// Restores the persisted comb view at startup (Rulings 205-207): scale (null is Auto), density and on/off. It makes no
    /// announcement and raises <see cref="CombChanged"/> once, so the canvas and the plate redraw. A value outside the ladders is ignored.
    /// </summary>
    public void ApplyCombView(double? gain, int density, bool visible)
    {
        if ((gain is { } scale && !RailComb.Gains.Contains(scale)) || !RailComb.Densities.Contains(density)) return;
        CombGain = gain;
        CombDensity = density;
        if (CombVisible == visible) CombChanged?.Invoke();
        else CombVisible = visible;
    }

    /// <summary>The fixed gain "30 px = N per metre", or null for Auto.</summary>
    public double? CombGain { get; private set; }
    public int CombDensity { get; private set; } = RailComb.DefaultDensity;

    /// <summary>The Auto gain as last fitted: at press and at release of an edit, never between (Ruling 194).</summary>
    public double CombAuto { get; private set; }
    public double CombPerMetre => CombGain ?? CombAuto;

    /// <summary>Both rails' teeth and piece counts for the planform last given to <see cref="RefreshComb"/>; null while the comb is off or in Analysis.</summary>
    public RailCombFrame? Comb { get; private set; }

    /// <summary>A degenerate tangent made the comb unavailable (Core throws rather than read it as straight).</summary>
    public bool CombUnavailable { get; private set; }

    /// <summary>The last live-region sentence (COPY-470) and how many have been written, so a repeat still counts.</summary>
    public string? CombAnnouncement { get; private set; }
    public int CombAnnouncements { get; private set; }
    public int CombRefitFlashes { get; private set; }
    public bool CombRefitEmphasis { get; private set; }

    /// <summary>The system asked for reduced motion: the refit emphasis stays static instead of flashing once.</summary>
    public bool ReducedMotion { get; set; }

    /// <summary>A rebuild preview is open: Auto keeps the gain it had when the preview opened.</summary>
    public bool CombPreviewOpen { get; set; }
    public event Action? CombChanged;

    public void RefreshComb(PlanformView? plan)
    {
        if (plan is null || IsAnalysis || !CombVisible)
        {
            Comb = null;
            return;
        }
        try
        {
            if (Comb is null || Comb.SourceHash != plan.SourceHash || Comb.Density != CombDensity)
                Comb = RailComb.Build(plan, CombDensity);
            CombUnavailable = false;
        }
        catch (InvalidOperationException)
        {
            Comb = null;
            CombUnavailable = true;
            return;
        }
        if ((Gesture != GestureState.Idle || CombPreviewOpen) && CombAuto > 0) return;
        double next = Comb.AutoPerMetre;
        bool refit = CombGain is null && CombAuto > 0 && (next > 2 * CombAuto || next < CombAuto / 2);
        if (!refit && CombRefitEmphasis && next != CombAuto) CombRefitEmphasis = false;
        CombAuto = next;
        if (!refit) return;
        CombRefitFlashes++;
        CombRefitEmphasis = true;
        Announce(RailComb.ScaleStatus(next));   // after CombAuto is set: the announcement re-enters this method through the canvas
    }

    public bool CanStepScale(bool larger) => larger
        ? RailComb.Gains.Any(gain => gain < CombPerMetre - 1e-9)
        : RailComb.Gains.Any(gain => gain > CombPerMetre + 1e-9);

    public bool CanStepDensity(bool denser) => denser ? CombDensity < RailComb.Densities[^1] : CombDensity > RailComb.Densities[0];

    /// <summary>Larger teeth means a smaller N in "30 px = N per metre". At the end of the ladder nothing changes and the limit is announced.</summary>
    public bool StepCombScale(bool larger)
    {
        if (!CanStepScale(larger))
        {
            Announce(RailComb.LimitStatus(larger ? "larger" : "smaller"));
            return false;
        }
        CombGain = larger ? RailComb.Gains.Where(gain => gain < CombPerMetre - 1e-9).Max() : RailComb.Gains.Where(gain => gain > CombPerMetre + 1e-9).Min();
        CombRefitEmphasis = false;
        Announce(RailComb.ScaleStatus(CombGain.Value));
        return true;
    }

    public void SetCombAuto()
    {
        CombGain = null;
        Announce(RailComb.ScaleStatus(CombAuto));
    }

    public bool StepCombDensity(bool denser)
    {
        if (!CanStepDensity(denser))
        {
            Announce(RailComb.LimitStatus(denser ? "denser" : "sparser"));
            return false;
        }
        int at = RailComb.Densities.ToList().IndexOf(CombDensity);
        CombDensity = RailComb.Densities[at + (denser ? 1 : -1)];
        Announce(RailComb.DensityStatus(CombDensity));
        return true;
    }

    /// <summary>The refit emphasis ran its one flash.</summary>
    public void EndCombEmphasis()
    {
        if (!CombRefitEmphasis) return;
        CombRefitEmphasis = false;
        CombChanged?.Invoke();
    }

    private void Announce(string text)
    {
        CombAnnouncement = text;
        CombAnnouncements++;
        CombChanged?.Invoke();
    }
    public int LastGestureFrames { get; private set; }

    /// <summary>The last ended gesture had a frame Core clamped (a twist or t/c past the domain, MC-19); read by Properties' echo.</summary>
    public bool LastGestureClamped { get; private set; }

    /// <summary>The newest completed display mesh: the accepted revision's, or the draft's during a gesture.</summary>
    public SurfaceView? Surface { get; private set; }

    /// <summary>"Showing the last shape that could be drawn." after a mesh failed and an earlier one is kept; else null.</summary>
    public string? SurfaceNote { get; private set; }

    /// <summary>Derived from tickets: the newest issued request has not settled yet.</summary>
    public bool SurfaceUpdating => Interlocked.Read(ref surfaceTicket) != Interlocked.Read(ref surfaceSettledTicket);

    /// <summary>The views show "· Updating…": a request has been outstanding for <see cref="SurfaceBehindAfter"/> or more.</summary>
    public bool SurfaceBehind => SurfaceUpdating && time.GetElapsedTime(surfaceRequestedAt) >= SurfaceBehindAfter;

    /// <summary>Completes when the newest issued mesh request has settled (shown, failed or replaced by none).</summary>
    public Task WhenSurfaceSettledAsync() => surfaceSettled.Task;

    /// <summary>
    /// Set by the model area while a view that draws the mesh (3D, Side, Front) is on screen. Meshes are computed only
    /// then, so a controller with no such view (the Plan alone, a headless test) never spends the 13–24 ms per change.
    /// </summary>
    public bool SurfaceWanted
    {
        get => surfaceWanted;
        set
        {
            if (surfaceWanted == value) return;
            surfaceWanted = value;
            if (!value) surfaceKey = null;
            Notify();
        }
    }

    /// <summary>Session value (Type-1, not persisted; M1.2e persists layouts).</summary>
    public ViewLayout Layout
    {
        get => layout;
        set
        {
            if (layout == value) return;
            if (value.Arrangement == ViewArrangement.One && layout.Arrangement != ViewArrangement.One)
                arrangementBeforeOne = layout.Arrangement;
            layout = value;
            Notify();
        }
    }

    /// <summary>The arrangement One view returns to; the One-view picker names it ("↩ Back to …", DR-VIEW-11).</summary>
    public ViewArrangement ArrangementBeforeOne => arrangementBeforeOne;

    /// <summary>Double-click or Return on a view label: that view alone, and again back to the layout before it.</summary>
    public void ToggleOneView(SingleView view) =>
        Layout = layout.Arrangement == ViewArrangement.One && layout.Single == view
            ? new ViewLayout(arrangementBeforeOne, SingleView.Plan)
            : ViewLayout.One(view);

    /// <summary>The view that Display ▾, zoom and fit commands act on (its label was clicked last).</summary>
    public SingleView TargetView
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Notify();
        }
    } = SingleView.Plan;

    /// <summary>The 3D view's one camera; null until the view first fits the Iso camera to a mesh.</summary>
    public ViewCamera? Camera3d
    {
        get => camera3d;
        set
        {
            if (camera3d == value) return;
            camera3d = value;
            NotifyCamera(SingleView.ThreeD);
        }
    }

    /// <summary>Front and Side keep their own pan and zoom; their direction is fixed.</summary>
    public ViewCamera? CameraFor(SingleView elevation) =>
        elevationCameras.TryGetValue(elevation, out var camera) ? camera : null;

    public void SetCameraFor(SingleView elevation, ViewCamera camera)
    {
        if (elevation is not (SingleView.Front or SingleView.Side))
            throw new ArgumentOutOfRangeException(nameof(elevation), elevation, "Only Front and Side keep an elevation camera.");
        if (elevationCameras.TryGetValue(elevation, out var current) && current == camera) return;
        elevationCameras[elevation] = camera;
        NotifyCamera(elevation);
    }

    public DisplayMode DisplayFor(SingleView view) => displayModes.GetValueOrDefault(view, DisplayMode.Shaded);

    public void SetDisplay(SingleView view, DisplayMode mode)
    {
        if (DisplayFor(view) == mode) return;
        displayModes[view] = mode;
        Notify();
    }

    /// <summary>The 3D view is on screen (the <c>gesture.end</c> field that reads the drag budget with 3D open).</summary>
    public bool ThreeDVisible => surfaceWanted && layout.Shows(SingleView.ThreeD);

    /// <summary>Try again after a failed mesh: a new request for the current source.</summary>
    public void RefreshSurface()
    {
        surfaceKey = null;
        RequestSurfaceIfChanged();
    }

    /// <summary>The selected station's starboard section, or the whole surface with its port half; null with no mesh.</summary>
    public (Point3 Minimum, Point3 Maximum)? FitBounds()
    {
        if (Surface is not { } surface) return null;
        if (Selection is Selection.Station station &&
            surface.Sections.FirstOrDefault(section => section.Eta == station.Eta) is { } placed)
            return SectionBounds(placed);
        return (new Point3(surface.MinimumX, -surface.MaximumY, surface.MinimumZ),
            new Point3(surface.MaximumX, surface.MaximumY, surface.MaximumZ));
    }

    public static (Point3 Minimum, Point3 Maximum) SectionBounds(PlacedSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        foreach (var point in section.Upper.Concat(section.Lower))
        {
            minX = Math.Min(minX, point.X); minY = Math.Min(minY, point.Y); minZ = Math.Min(minZ, point.Z);
            maxX = Math.Max(maxX, point.X); maxY = Math.Max(maxY, point.Y); maxZ = Math.Max(maxZ, point.Z);
        }
        return (new Point3(minX, minY, minZ), new Point3(maxX, maxY, maxZ));
    }

    /// <summary>The points of any of the five channels in the shown revision or draft generation (rails via the Planform).</summary>
    public CurveView? CurveFor(string curve)
    {
        if (curve == "leading") return Planform?.Leading;
        if (curve == "trailing") return Planform?.Trailing;
        if (Inspection is null || !PointModel.EditableCurves.Contains(curve)) return null;
        // A direct command awaited off the UI context reconciles its selection from the pool (docs/proof/track-z-channel-cache
        // §1.2): off the UI thread, build fresh and leave the cache alone (Ruling 303's pattern).
        return Environment.CurrentManagedThreadId == memoThread ? CachedChannel(curve) : BuildChannel(curve);
    }

    private CurveView? CachedChannel(string curve)
    {
        // The cache fields are UI-thread state; a read from any other thread races them.
        if (Environment.CurrentManagedThreadId != memoThread)
            throw new InvalidOperationException($"the channel cache was touched on thread {Environment.CurrentManagedThreadId}, not the UI thread {memoThread}");
        var key = ChannelKeyOf();
        if (channelViewsKey != key)
        {
            channelViews.Clear();
            channelViewsKey = key;
        }
        if (channelViews.TryGetValue(curve, out var cached)) return cached;
        ChannelKeyRead?.Invoke();
        if (BuildChannel(curve) is not { } view) return null;
        // A commit between the key read and the build moved the session: the view is returned and not kept, so a stored view
        // always matches its key.
        if (session.CurrentAcceptedId == key.AcceptedId) channelViews[curve] = view;
        return view;
    }

    /// <summary>
    /// Every input <see cref="BuildChannel"/> reads (docs/proof/track-z-channel-cache §1.1): the session and its current accepted
    /// id, which names the live accepted source (Ruling 305; Inspection's hash lags a pool commit), the draft and its generation,
    /// and the analysis toggle. <see cref="SourceKey"/> keeps its other reader, the surface request.
    /// </summary>
    private readonly record struct ChannelKey(AuthoringSession Session, string? AcceptedId, string? DraftId, long DraftGeneration, bool IsAnalysis);

    private ChannelKey ChannelKeyOf() => !IsAnalysis && draft is { } active
        ? new(session, session.CurrentAcceptedId, active.Id, active.Generation, false)
        : new(session, session.CurrentAcceptedId, null, 0, IsAnalysis);

    /// <summary>Test seam: called with the curve and key of each channel built, so a check counts builds per key.</summary>
    internal Action<string>? ChannelBuilt { get; set; }

    /// <summary>Test seam: called between the cache's key read and its build, so a check can commit in that gap.</summary>
    internal Action? ChannelKeyRead { get; set; }

    /// <summary>Builds one channel's view from scratch, every call; null for a source that does not parse.</summary>
    internal CurveView? BuildChannel(string curve)
    {
        // Off the UI thread the source comes straight from the session: ReadView's frame scope is UI-thread state too.
        byte[] Accepted() => Environment.CurrentManagedThreadId == memoThread ? ReadView().Source : session.Snapshot().Source;
        ChannelBuilt?.Invoke(curve + "@" + ChannelKeyOf());
        try
        {
            return Channels.View(!IsAnalysis ? draft?.Bytes ?? Accepted() : Accepted(),
                curve, draft is null || IsAnalysis ? "accepted" : "preview", IsAnalysis ? 0 : draft?.Generation ?? 0);
        }
        catch (ContractError) { return null; }
    }

    private string SourceKey() => !IsAnalysis && draft is { } active
        ? "d:" + active.Id + ":" + active.Generation.ToString(CultureInfo.InvariantCulture)
        : "a:" + Inspection?.Authored.Binding.SourceHash;

    private void RequestSurfaceIfChanged()
    {
        if (disposed || !surfaceWanted || Inspection is null) return;
        string key = SourceKey();
        if (key == surfaceKey) return;
        surfaceKey = key;
        if (draft is { } active) IssueSurface(active.Bytes, "preview", active.Generation);
        else IssueSurface(session.Snapshot().Source, "accepted", 0);
    }

    private void IssueSurface(byte[] bytes, string basis, long generation)
    {
        long ticket = Interlocked.Increment(ref surfaceTicket);
        if (fanoutWindow is { } window) window.SurfaceRequests++;
        surfaceRequestedAt = time.GetTimestamp();
        if (surfaceSettled.Task.IsCompleted) surfaceSettled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        // A newer request replaces the waiting one (it never runs). Outside a gesture it also cancels the running one; during a
        // gesture the running build finishes and is shown, so the 3D view follows a drag at the build rate (F3 coalescing).
        // Builds run one at a time in request order, so a completed build is never older than the mesh on screen.
        if (surfaceWaiting is { } replaced) RecordSurface(replaced.Basis, "stale-dropped", 0, null, null);
        surfaceWaiting = new SurfaceRequest(ticket, bytes, basis, generation);
        if (Gesture is GestureState.Idle or GestureState.Busy) surfaceRunning?.Cancel();
        surfaceBehindTimer?.Dispose();
        surfaceBehindTimer = time.CreateTimer(_ => OnUiThread(ShowSurfaceBehind), null, SurfaceBehindAfter, Timeout.InfiniteTimeSpan);
        if (!surfaceBusy) StartSurface();
    }

    // The flip to "· Updating…" is mesh state. During a gesture each frame's own Notify is its one pane broadcast (P6): a frame
    // that stalled past SurfaceBehindAfter let this timer broadcast a second time inside it (TIMER-BROADCAST-INSIDE-A-GESTURE-FRAME),
    // so the flip reaches only the surface readers then. Outside a gesture the views still learn it through Notify.
    private void ShowSurfaceBehind()
    {
        if (disposed) return;
        if (Gesture is GestureState.Idle or GestureState.Busy) Notify();
        else SurfaceChanged?.Invoke();
    }

    private void StartSurface()
    {
        if (surfaceWaiting is not { } next) return;
        surfaceWaiting = null;
        surfaceBusy = true;
        var cancellation = new CancellationTokenSource();
        surfaceRunning = cancellation;
        _ = RunSurfaceAsync(next, cancellation);
    }

    private async Task RunSurfaceAsync(SurfaceRequest request, CancellationTokenSource cancellation)
    {
        long started = Stopwatch.GetTimestamp();
        SurfaceView? view = null;
        string outcome;
        string? code = null;
        try
        {
            view = await surfaceCompute(request.Bytes, request.Basis, request.Generation, cancellation.Token);
            outcome = "ok";
        }
        catch (OperationCanceledException) { outcome = "stale-dropped"; }
        catch (ContractError error) { outcome = "error"; code = error.Code; }
        // Background boundary: a bug in the projection must not vanish unobserved; it is reported like a refusal.
        catch (Exception error) when (error is not OutOfMemoryException) { outcome = "error"; code = error.GetType().Name; }
        double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        OnUiThread(() => CompleteSurface(request, cancellation, view, outcome, code, milliseconds));
    }

    private void CompleteSurface(SurfaceRequest request, CancellationTokenSource cancellation, SurfaceView? view,
        string outcome, string? code, double milliseconds)
    {
        if (ReferenceEquals(surfaceRunning, cancellation)) surfaceRunning = null;
        bool superseded = cancellation.IsCancellationRequested;
        cancellation.Dispose();
        surfaceBusy = false;
        if (disposed) return;
        bool newest = request.Ticket == Interlocked.Read(ref surfaceTicket);
        // An older build that was not cancelled ran during a gesture (IssueSurface): its mesh is newer than the one shown.
        if (outcome == "ok" && (newest || !superseded))
        {
            Surface = view;
            SurfaceNote = null;
        }
        else if (!newest) outcome = "stale-dropped";
        else if (outcome == "error") SurfaceNote = Surface is null ? null : SurfaceKeptNote;
        if (newest) Interlocked.Exchange(ref surfaceSettledTicket, request.Ticket);
        RecordSurface(request.Basis, outcome, milliseconds, code, outcome == "ok" ? view : null);
        StartSurface();
        if (newest)
        {
            surfaceBehindTimer?.Dispose();
            surfaceBehindTimer = null;
            surfaceSettled.TrySetResult();
        }
        // F3 (GESTURE-FRAME-BROADCAST-FANOUT): a mesh landing is not a broadcast. Only the readers of Surface redraw; a Notify
        // here rebuilt every pane a second time per drag frame.
        SurfaceChanged?.Invoke();
    }

    private static void RecordSurface(string basis, string outcome, double milliseconds, string? code, SurfaceView? view) =>
        CfdWorkbench.Desktop.Shell.ShellEvents.Record("view.surface", outcome, milliseconds, Guid.NewGuid().ToString("N"),
            code: code, basis: basis, stations: view?.Sections.Count, chordSamples: view?.Sections[0].Upper.Count);

    private static void OnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    private static TaskCompletionSource SettledSource()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }

    public AuthoredProjection? CurrentProjection => DraftProjection ?? Inspection?.Authored ?? PendingProjection;

    // Changed is raised after each accepted edit and cursor move; menu commands requery these values.
    public bool CanUndo => !IsAnalysis && HistoryAvailability().Undo;
    public bool CanRedo => !IsAnalysis && HistoryAvailability().Redo;

    private (bool Undo, bool Redo) HistoryAvailability()
    {
        if (Section is { } mode) return (mode.Draft.Cursor > 0, mode.Draft.Cursor < mode.Draft.StepCount);
        if (Inspection is null || draft is not null || Gesture != GestureState.Idle) return (false, false);
        var history = session.Envelope();
        var (current, redo) = NativeProject.Replay(history);
        return (history.Accepted.Single(item => item.Id == current).Parent is not null, redo.Length != 0);
    }

    /// <summary>The point whose Remove was just refused (§11 state table: a dashed warning ring while it stays the
    /// selection). Cleared by the next point command and by any other selection.</summary>
    public PointRef? RefusedPoint { get; private set; }

    public void Select(Selection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (selection is not Selection.Points { Items: [var only] } || only != RefusedPoint) RefusedPoint = null;
        // A flyout belongs to its slice or to its station's panel; selecting anything else closes it (F-24: keep Match on re-select).
        if (flyout is { } open && !(open.Kind == StationFlyoutKind.Promote && selection is Selection.Slice ||
                                    open.Kind is StationFlyoutKind.Remove or StationFlyoutKind.Match && selection is Selection.Station { } at && at.Index == open.Index))
            flyout = null;
        if (isNotifying)
        {
            queuedSelection = selection;
            return;
        }
        queuedSelection = selection;
        Notify();
    }

    public static Selection Reconcile(Selection current, AuthoredProjection? projection) =>
        Reconcile(current, projection, null);

    private bool ChannelPointExists(PointRef item) =>
        CurveFor(item.Curve)?.Points.Any(point => point.Id == item.VertexId) == true;

    /// <summary>As <see cref="Reconcile(Selection, AuthoredProjection?)"/>; a point on a channel (dihedral, twist,
    /// thickness) is kept while <paramref name="channelPointExists"/> finds it.</summary>
    public static Selection Reconcile(Selection current, AuthoredProjection? projection, Func<PointRef, bool>? channelPointExists)
    {
        if (projection is null) return new Selection.None();
        if (current is Selection.None) return new Selection.Foil();
        if (current is Selection.Foil or Selection.Slice) return current;

        if (current is Selection.Station station)
        {
            if (station.Index >= 0 && station.Index < projection.Assignments.Count &&
                projection.Assignments[station.Index].Eta == station.Eta)
            {
                return station;
            }

            for (int i = 0; i < projection.Assignments.Count; i++)
            {
                if (projection.Assignments[i].Eta == station.Eta)
                    return new Selection.Station(i, station.Eta);
            }

            return new Selection.Foil();
        }

        if (current is Selection.Points points)
        {
            var kept = new List<PointRef>();
            foreach (var item in points.Items)
            {
                if (PointExists(item, projection) || item.Curve is not ("leading" or "trailing") &&
                    channelPointExists?.Invoke(item) == true)
                    kept.Add(item);
            }
            if (kept.Count > 0)
                return Kept(points, kept);
            return new Selection.Foil();
        }

        return new Selection.Foil();
    }

    // All kept is the same selection: a rebuilt list compares unequal (Points holds its list by reference), so every Notify
    // would raise SelectionChanged and refresh the shell a second time (release-freeze; GESTURE-FRAME-BROADCAST-FANOUT F1).
    // Both reconcile paths, the plan's and the section mode's, keep their points through this one rule.
    private static Selection Kept(Selection.Points current, IReadOnlyList<PointRef> kept) =>
        kept.Count == current.Items.Count ? current : new Selection.Points(kept);

    private static bool PointExists(PointRef item, AuthoredProjection projection)
    {
        var rail = projection.Rails.FirstOrDefault(r => r.Name == item.Curve);
        if (rail is not null && rail.Controls.Any(c => c.Id == item.VertexId))
            return true;

        return false;
    }

    /// <summary>The section's display curve, derived from the current draft bytes.</summary>
    public CurveView? SectionCurve(SurfaceSide side) => Section is { } mode
        ? Sections.View(mode.Draft.Bytes, mode.Draft.Assignment, side, "preview", mode.Draft.Generation)
        : null;

    public Task EnterSectionAsync(int assignment, EntryOrigin origin)
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        if (disposed) throw new ContractError("DOC-CLOSED");
        ClearReplacePreview();
        if (Section is { } open)
        {
            // A step still applying counts as an edit: switching now would drop it.
            if (open.IsDirty || SectionStepPending) throw new ContractError("DSL-DRAFT-OWNED", "Finish or cancel this section before editing another.");
            CancelSectionAssessment();
            session.Cancel(open.Draft.DraftId);
            Section = null;
            sectionBeforeChecking = null;
            draft = null;
        }
        if (draft is not null || Gesture != GestureState.Idle)
            throw new ContractError("DSL-DRAFT-OWNED");
        if (Inspection?.Geometry.Status != GeometryStatus.Certified)
            throw new ContractError("DSL-NOT-ASSESSED");
        var baseBytes = session.Snapshot().Source;
        var view = session.BeginSectionDraft(Guid.NewGuid().ToString("D"), assignment);
        draft = session.Snapshot().Draft;
        Section = new SectionMode(view, baseBytes, origin);
        SectionRefitRefusal = null;
        SectionMatchRefusal = null;
        interiorEta = Inspection.Authored.Assignments[assignment].Eta;
        var first = SectionCurve(SurfaceSide.Upper)!.Points[0];
        Select(new Selection.Points([new PointRef("upper", first.Id, view.Profile)]));
        CfdWorkbench.Desktop.Shell.ShellEvents.Record("section.mode.enter", "OK", 0,
            Guid.NewGuid().ToString("N"), trigger: origin.ToString().ToLowerInvariant(), editKind: "section");
        SectionChanged?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>True while a section step, undo or redo is applying or queued. Finish waits for it; a strip switch is refused.</summary>
    public bool SectionStepPending => sectionStepsPending > 0;

    /// <summary>
    /// Appends one structural step, then checks its bytes with the real Core certificate. The step applies on the thread
    /// pool, after any step still applying (§7 Concurrency); the task completes when its certificate answers or a newer
    /// step supersedes it. A refused step throws its <see cref="ContractError"/>; a step whose section was cancelled,
    /// finished or disposed before it landed completes without effect (UI-LIFETIME).
    /// </summary>
    public async Task ApplySectionStepAsync(SectionStep step, CancellationToken cancellation = default)
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        Task assessed = Task.CompletedTask;
        await QueueSectionStep(async mode =>
        {
            SectionDraftView next;
            SessionDraft? landed;
            try
            {
                (next, landed) = await ApplyOffUiThread(mode, () => session.ApplySectionStep(mode.Draft.DraftId, mode.Draft.Generation, step));
            }
            catch (ContractError error) when (!SectionStale(mode))
            {
                SectionRefitRefusal = error.Data["RefitMaximumChordX"] is double x &&
                    error.Data["RefitAffectedSide"] is SurfaceSide side &&
                    error.Data["RefitDeviationMeters"] is double deviation &&
                    error.Data["RefitLimitMeters"] is double limit ? (side, x, deviation, limit) : null;
                SectionMatchRefusal = error.Data["MatchProfile"] is string matchProfile &&
                    error.Data["MatchDeviationMeters"] is double matchDeviation &&
                    error.Data["MatchLimitMeters"] is double matchLimit &&
                    error.Data["MatchEta"] is double matchEta ? (matchProfile, matchDeviation, matchLimit, matchEta) : null;
                Status = error.Message;
                // The refused step left the draft unchanged. Keep the certificate this step cleared:
                // "Checking…" is for bytes that moved, and a refused step must not show it while the re-check runs.
                // DraftId is one id per draft. EnterSectionAsync mints it with Guid.NewGuid, and
                // BeginSectionDraftCore rejects an id this session already retired. A resumed draft keeps
                // that id. Generation distinguishes its steps, so the pair is the identity this guard needs.
                if (Section is { } current && sectionBeforeChecking is { } prior &&
                    current.Draft.DraftId == prior.Draft.DraftId &&
                    current.Draft.Generation == prior.Draft.Generation)
                    Section = current with { Assessment = prior.Assessment, FinishReason = prior.FinishReason };
                assessed = AssessCurrentSectionAsync();
                NotifySection();
                throw;
            }
            catch (ContractError) { return; }
            if (SectionStale(mode)) return;
            draft = landed;
            SectionRefitRefusal = null;
            SectionMatchRefusal = null;
            if (step is SectionStep.Replace replace)
                replaceNames[next.Profile] = replace.Source.DisplayName;
            sectionBeforeChecking = null;
            Section = Section! with { Draft = next, Assessment = null, FinishReason = SectionChecking };
            EstimateSection(next);
            if (step is SectionStep.Replace) ClearReplacePreview();
            // One shell refresh per step: the assessment's "Checking…" write notifies in a later dispatcher job (Ruling 307),
            // after the strip has the step report.
            RaiseSectionChanged();
            assessed = AssessCurrentSectionAsync(cancellation, deferBroadcast: true);
        });
        await assessed;
    }

    /// <summary>Moves the section cursor back one step, after any step still applying. Never document undo.</summary>
    public Task UndoSectionStepAsync() => RefuseAnalysisEdit() ? Task.CompletedTask : MoveSectionCursorAsync(-1);

    /// <summary>Moves the section cursor forward one step, after any step still applying.</summary>
    public Task RedoSectionStepAsync() => RefuseAnalysisEdit() ? Task.CompletedTask : MoveSectionCursorAsync(1);

    private Task MoveSectionCursorAsync(int delta) => QueueSectionStep(async mode =>
    {
        SectionDraftView next;
        SessionDraft? landed;
        try
        {
            (next, landed) = await ApplyOffUiThread(mode, () => delta < 0
                ? session.UndoSectionStep(mode.Draft.DraftId)
                : session.RedoSectionStep(mode.Draft.DraftId));
        }
        catch (ContractError) when (SectionStale(mode)) { return; }
        if (SectionStale(mode)) return;
        draft = landed;
        SectionRefitRefusal = null;
        SectionMatchRefusal = null;
        bool moved = next.Cursor != mode.Draft.Cursor;
        if (moved) sectionBeforeChecking = null;
        Section = Section! with
        {
            Draft = next, Assessment = null,
            FinishReason = moved ? SectionChecking : delta < 0 ? "No earlier step." : "No later step."
        };
        if (moved) EstimateSection(next);
        // A moved cursor refreshes the shell once, through the assessment's "Checking…" write in a later dispatcher job
        // (Ruling 307); a no-op says so at once.
        if (!moved) { NotifySection(); return; }
        RaiseSectionChanged();
        _ = AssessCurrentSectionAsync(deferBroadcast: true);
    });

    /// <summary>
    /// Queues one step, undo or redo behind the one applying. Finish goes off now, until the certificate of the landed
    /// bytes answers. <paramref name="land"/> runs on the UI thread with the section as it is once the queue reaches it.
    /// </summary>
    private Task QueueSectionStep(Func<SectionMode, Task> land)
    {
        if (Section is not { } mode) return Task.FromException(new ContractError("DSL-DRAFT-OWNED"));
        Interlocked.Increment(ref previewTicket);
        CancelSectionAssessment();
        // Drop the painted preview. Keep the choice so a later Replace still refuses DSL-STALE.
        ClearReplacePreview(keepApplyTarget: true);
        if (mode.Assessment is not null || mode.FinishReason != SectionChecking)
        {
            if (mode.FinishReason != SectionChecking)
                sectionBeforeChecking = mode;
            Section = mode with { Assessment = null, FinishReason = SectionChecking };
            // The mode bar's Finish and reason follow at once; the panes' inputs are unchanged, so no shell refresh.
            RaiseSectionChanged();
        }
        sectionStepsPending++;
        var run = RunQueuedAsync(sectionStepTail, mode.Draft.DraftId, land);
        sectionStepTail = run;
        return run;
    }

    private async Task RunQueuedAsync(Task previous, string draftId, Func<SectionMode, Task> land)
    {
        try
        {
            // The step before reports its own outcome to its caller; this one runs whatever it was.
            await previous.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            // UI-LIFETIME: Cancel, Finish, a rebind or Dispose before the queue reached this step ends it unapplied.
            if (disposed || Section is not { } mode || mode.Draft.DraftId != draftId) return;
            CancelSectionAssessment();
            await land(mode);
        }
        finally { sectionStepsPending--; }
    }

    /// <summary>
    /// Runs one Core cursor or patch call on the thread pool and returns its view with the session's draft. It also fills
    /// the facts memo for the new bytes at every station: the landing's strip report, station strip and Properties read
    /// them, and computed there they cost ~33 ms each on the UI thread under load.
    /// </summary>
    private Task<(SectionDraftView View, SessionDraft? Draft)> ApplyOffUiThread(SectionMode mode, Func<SectionDraftView> apply)
    {
        int stations = Inspection?.Authored.Assignments.Count ?? 0;
        return Task.Run(() =>
        {
            sectionStepGate?.Invoke(mode.Draft.Generation);
            var view = apply();
            try
            {
                for (int station = 0; station < stations; station++) _ = Sections.Facts(view.Bytes, station);
                _ = StationSamples.Of(view.Bytes, view.Assignment);
            }
            catch (ContractError) { }   // the UI-thread reader meets the same refusal and reports it as it always has
            return (view, session.Snapshot().Draft);
        });
    }

    // A result belongs to the section it was asked of: Cancel, Finish, a rebind or Dispose since then discards it.
    private bool SectionStale(SectionMode asked) =>
        disposed || Section is not { } now || now.Draft.DraftId != asked.Draft.DraftId;

    /// <summary>
    /// A section pointer-drag frame (§3.7): records where the release will move the point, and nothing else. The canvas
    /// draws the frame from its own display state; a shell refresh here cost 0.55–0.9 s per move (edit-lag, 2026-10-04).
    /// </summary>
    public void UpdateSectionGesture(double x, double y, double pixelsFromPress)
    {
        if (IsAnalysis) return;
        if (Section is null || gestureInput != GestureInput.Pointer || gestureOrigin is null ||
            Gesture is not (GestureState.Pressed or GestureState.Dragging) || !double.IsFinite(x) || !double.IsFinite(y))
            return;
        if (Gesture == GestureState.Pressed)
        {
            if (pixelsFromPress < 3) return;   // the drag threshold UpdateGestureTarget applies
            Gesture = GestureState.Dragging;
        }
        pendingGestureTarget = (x, y);
    }

    private async Task AssessCurrentSectionAsync(CancellationToken cancellation = default, bool deferBroadcast = false)
    {
        if (Section is not { } mode) return;
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        sectionAssessmentCancellation = linked;
        long ticket = ++sectionAssessmentTicket;
        long placeholder = statusSlot.Write("Checking section geometry…");
        if (deferBroadcast) PostCheckingBroadcast();
        else Notify();
        try
        {
            // Test seam: a gate may delay the call, but the assessment itself always runs in Core.
            if (sectionAssessmentGate is not null) await sectionAssessmentGate(mode.Draft.Generation);
            // Core runs one validation at a time (DSL-VALIDATION-BUSY, swallowed below), so the calls form a chain: each starts
            // after the one before has returned, and a superseded one returns at once on its cancelled token. Raced, a quick
            // run of queued steps could leave the last one unassessed and Finish off for good.
            var call = AfterPrevious(sectionAssessmentCall, () => session.AssessSection(mode.Draft.DraftId, mode.Draft.Generation, linked.Token));
            sectionAssessmentCall = call;
            var result = await call;
            if (disposed || ticket != sectionAssessmentTicket || Section?.Draft.Generation != mode.Draft.Generation) return;
            string? reason = result.Status switch
            {
                GeometryStatus.Certified when !mode.IsDirty => "No section changes to Finish.",
                GeometryStatus.Certified => null,
                _ when result.Code == "DSL-PROFILE-CROSS" => "Upper and lower surfaces cross. Move the point back to finish.",
                GeometryStatus.NotAssessed => "This section could not be checked. Finish is unavailable.",
                _ => result.Diagnostics.FirstOrDefault()?.Reason ?? result.Code
            };
            Section = mode with { Assessment = result, FinishReason = reason };
            statusSlot.TryReplace(placeholder, reason ?? "Surfaces no longer cross. Finish is available.",
                reason is null ? ReportKind.Info : ReportKind.Warning);
            NotifySection();
        }
        catch (ContractError error) when (error.Code is "DSL-CONFLICT" or "DSL-VALIDATION-BUSY") { }
        finally
        {
            if (ReferenceEquals(sectionAssessmentCancellation, linked)) sectionAssessmentCancellation = null;
            linked.Dispose();
        }
    }

    private static async Task<SessionAssessment> AfterPrevious(Task previous, Func<SessionAssessment> assess)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return await Task.Run(assess).ConfigureAwait(false);
    }

    private void CancelSectionAssessment()
    {
        ++sectionAssessmentTicket;
        sectionAssessmentCancellation?.Cancel();
        sectionAssessmentCancellation = null;
    }

    public int PreviewLandings { get; private set; }

    public int PreviewDrops { get; private set; }

    public string? PreviewSourceName { get; private set; }

    public ReplacePreview? CurrentPreview { get; private set; }

    /// <summary>A candidate shown for diagnosis only; RefusalCode is set and it is never an Apply target.</summary>
    public ReplacePreview? RefusedPreview { get; private set; }

    public bool PreviewPending => Volatile.Read(ref previewBusy) != 0;

    public CatalogChoice? PreviewChoice { get; private set; }

    public string? LastReplaceName =>
        Section?.Draft.Profile is { } profile && replaceNames.TryGetValue(profile, out string? name) ? name : null;

    /// <summary>The contract error of the latest preview when it refused; null when a preview is showing or none was asked.</summary>
    public ContractError? PreviewFault { get; private set; }

    // The ticket of the fit in flight, and that ticket again when a section step made its fit stale (UI thread only).
    private int previewRunningTicket;
    private int previewStaleTicket;
    // The last catalog.select key recorded, so the sheet's auto-select on every keystroke records a row once (UI thread only).
    private string? lastSelectKey;

    public CatalogSnapshot? OpenedCatalog { get; private set; }

    /// <summary>Returns the currently saved user section IDs in My Sections without mutating catalog telemetry.</summary>
    public IReadOnlySet<string> AdmittedMySectionIds()
    {
        var entries = OpenedCatalog?.Mine ?? (sections?.Scan().Entries ?? []);
        return entries
            .Select(e => e.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>DLG repaints the dashed preview. The shell subscribes and does not rebuild panes.</summary>
    public event Action? PreviewChanged;

    public string? SourceChip
    {
        get
        {
            if (Section is not { } mode) return null;
            var parsed = ProvenanceFor(mode.Draft.Bytes, mode.Draft.Profile);
            return parsed.ChipText(parsed.SourceName(CatalogRows));
        }
    }

    /// <summary>The station card's Source value, read from the profile provenance in the current foil bytes.</summary>
    public string StationSource(int station)
    {
        var projection = CurrentProjection ?? throw new ContractError("DSL-PROFILE-TARGET");
        if ((uint)station >= (uint)projection.Assignments.Count) throw new ContractError("DSL-PROFILE-TARGET");
        string profile = projection.Assignments[station].ProfileName;
        byte[] foil = Section?.Draft.Bytes ?? session.Snapshot().Source;
        var source = ProvenanceFor(foil, profile);
        string display = source.ChipText(source.SourceName(CatalogRows));
        return source.Rights == RightsClass.NotRecorded ? display : display + " (" + source.Rights.ToString().ToUpperInvariant() + ")";
    }

    public CatalogSnapshot OpenCatalog()
    {
        lastSelectKey = null;
        var clock = Stopwatch.StartNew();
        IReadOnlyList<CatalogEntry> entries;
        string outcome;
        string? failureCause = null;
        try
        {
            entries = CfdWorkbench.Core.Catalog.Load();
            outcome = "ok";
        }
        catch (ContractError error) when (error.Code == "CAT-UNAVAILABLE")
        {
            entries = [];
            outcome = error.Code;
            failureCause = error.Reason;
        }
        if (outcome == "ok") catalogRows = entries;
        int choosable = entries.Count(entry => entry.Coordinates is not null && entry.DisabledReason is null);
        int disabled = entries.Count - choosable;
        int naca = entries.Count(entry => entry.Family == CatalogFamily.Naca);
        int eppler = entries.Count(entry => entry.Family == CatalogFamily.Eppler);
        int speer = entries.Count(entry => entry.Family == CatalogFamily.Speer);
        var scanClock = Stopwatch.StartNew();
        LibraryScan scan = sections is null ? new([], []) : sections.Scan();
        scanClock.Stop();
        session.RecordCatalog(new("library.scan", scan.Problems.Count == 0 ? "ok" : "problems",
            scanClock.Elapsed.TotalMilliseconds, null, null, null, scan.Entries.Count, null, scan.Problems.Count, scan.Entries.Count));
        clock.Stop();
        session.RecordCatalog(new("catalog.open", outcome, clock.Elapsed.TotalMilliseconds,
            naca, eppler, speer, scan.Entries.Count, disabled, scan.Problems.Count, entries.Count));
        return OpenedCatalog = new CatalogSnapshot(entries, scan.Entries, choosable, disabled, scan.Problems.Count, outcome)
        { FailureCause = failureCause, ProblemRows = scan.Problems };
    }

    public void ClearCatalogPreview() => ClearReplacePreview();

    /// <summary>Records <c>catalog.select</c> for the row the sheet made active: choosable, disabled or damaged.</summary>
    /// A selection equal to the last one recorded is not recorded again.
    public void RecordCatalogSelect(CatalogChoice choice)
    {
        string key = choice switch
        {
            CatalogChoice.Catalog catalog => "catalog:" + catalog.Entry.Id,
            CatalogChoice.Mine mine => "mine:" + mine.Entry.Name + ":" + mine.Entry.Hash,
            CatalogChoice.Damaged damaged => "damaged:" + damaged.File,
            _ => throw new ArgumentOutOfRangeException(nameof(choice))
        };
        if (key == lastSelectKey) return;
        lastSelectKey = key;
        RecordCatalogSheet("catalog.select", choice switch
        {
            CatalogChoice.Damaged => "damaged",
            CatalogChoice.Catalog { Entry.DisabledReason: not null } => "disabled",
            _ => "choosable"
        });
    }

    /// <summary>The sheet's Replace: applies the landed preview and records <c>catalog.apply</c> applied or refused.</summary>
    public async Task ApplyCatalogAsync(ReplaceScope scope)
    {
        try { await ApplyReplaceAsync(scope); }
        catch (ContractError)
        {
            RecordCatalogSheet("catalog.apply", "refused");
            throw;
        }
        RecordCatalogSheet("catalog.apply", "applied");
    }

    /// <summary>Records <c>catalog.apply</c> dropped-fitting: an Enter armed during the fit was cleared before the preview landed.</summary>
    public void RecordCatalogApplyDropped() => RecordCatalogSheet("catalog.apply", "dropped-fitting");

    private void RecordCatalogSheet(string operation, string outcome) =>
        session.RecordCatalog(new(operation, outcome, null, null, null, null, null, null, null, null));

    /// <summary>
    /// One preview at a time, off the UI thread. A newer choice replaces the one waiting; the in-flight result is dropped
    /// when it is no longer the latest. The compute is the 140–240 ms catalog fit, so it never runs on the dispatcher.
    /// </summary>
    public void PreviewReplace(CatalogChoice choice, ReplaceScope scope = ReplaceScope.Draft)
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        if (Section is null) throw new ContractError("DSL-DRAFT-OWNED");
        int ticket = Interlocked.Increment(ref previewTicket);
        previewStaleTicket = 0;
        CurrentPreview = null;
        RefusedPreview = null;
        PreviewChoice = null;
        PreviewSourceName = null;
        PreviewFault = null;
        previewDraftId = null;
        previewGeneration = 0;
        PreviewChanged?.Invoke();
        if (Interlocked.CompareExchange(ref previewBusy, 1, 0) != 0)
        {
            previewWaiting = choice;
            previewWaitingScope = scope;
            previewWaitingTicket = ticket;
            return;
        }
        StartPreview(ticket, choice, scope);
    }

    public Task ApplyReplaceAsync(ReplaceScope scope)
    {
        if (RefuseAnalysisEdit()) return Task.FromException(new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal));
        if (PreviewChoice is not { } choice || previewDraftId is null)
            return Task.FromException(new ContractError("CAT-NOT-ADMITTED",
                "This section has no coordinates in this build. Nothing changed."));
        if (Section is not { } mode || mode.Draft.DraftId != previewDraftId || mode.Draft.Generation != previewGeneration)
            return Task.FromException(new ContractError("DSL-STALE",
                "The section changed after this preview. Nothing changed."));
        ReplaceSource source;
        try { source = SourceOf(choice); }
        catch (ContractError error) { return Task.FromException(error); }
        return ApplySectionStepAsync(new SectionStep.Replace(source, scope));
    }

    public Task SaveToMySectionsAsync(string name, CancellationToken cancellation = default)
    {
        if (RefuseAnalysisEdit()) return Task.FromException(new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal));
        if (Section is not { } mode)
            return Task.FromException(new ContractError("DSL-DRAFT-OWNED"));
        if (sections is null)
            return Task.FromException(new ContractError("LIB-IO", "Couldn't save to My sections: no library root. Nothing was saved."));
        if (cancellation.IsCancellationRequested)
            return Task.FromCanceled(cancellation);
        byte[] bytes = mode.Draft.Bytes.ToArray();
        string profile = mode.Draft.Profile;
        var library = sections;
        var saved = Task.Run(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            libraryGate?.Invoke();
            cancellation.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            try
            {
                byte[] block = ProfileBlock(bytes, profile);
                var provenance = ProvenanceFor(bytes, profile);
                // Save takes no token and returns only after the claim publish, so a cancel that
                // arrives once Save has started still reports success: the write completed.
                var entry = library.Save(name, block, provenance);
                clock.Stop();
                session.RecordCatalog(new CatalogTelemetry("library.save", "saved", clock.Elapsed.TotalMilliseconds,
                    null, null, null, null, null, null, null));
                return entry.Name;
            }
            catch (ContractError error)
            {
                clock.Stop();
                session.RecordCatalog(new CatalogTelemetry("library.save", error.Code, clock.Elapsed.TotalMilliseconds,
                    null, null, null, null, null, null, null));
                throw;
            }
        }, cancellation);
        return saved.ContinueWith(task =>
        {
            if (task.IsCanceled) return Task.FromCanceled(cancellation);
            if (task.IsFaulted) return Task.FromException(task.Exception!.GetBaseException());
            string savedName = task.Result;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            OnUiThread(() =>
            {
                try
                {
                    Status = "Saved " + savedName + " to My sections.";
                    Notify();
                    done.TrySetResult();
                }
                catch (Exception error) { done.TrySetException(error); }
            });
            return done.Task;
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
    }

    private const int MaxDatImportBytes = 1024 * 1024; // 1 MiB safety cap on user .dat imports

    /// <summary>
    /// Imports a user-supplied .dat coordinate file directly into the local My sections library (dat:sha256 provenance),
    /// fitting it through the standard 10 µm SectionReplace pipeline and deduplicating the display name if needed.
    /// </summary>
    public async Task<LibraryEntry> ImportDatToMySectionsAsync(string path, string? suggestedName = null,
        CancellationToken cancellation = default)
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        if (sections is null)
            throw new ContractError("LIB-IO", "Couldn't save to My sections: no library root. Nothing was saved.");
        cancellation.ThrowIfCancellationRequested();
        byte[] datBytes;
        try
        {
            await using var stream = UserFile.OpenRead(path, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.CanSeek && stream.Length > MaxDatImportBytes)
                throw new ContractError("DSL-IMPORT", Labels.CatalogImportInvalidDat);
            using var memory = new MemoryStream();
            byte[] chunk = new byte[16384];
            int total = 0;
            while (true)
            {
                int read = await stream.ReadAsync(chunk, cancellation);
                if (read == 0) break;
                total += read;
                if (total > MaxDatImportBytes)
                    throw new ContractError("DSL-IMPORT", Labels.CatalogImportInvalidDat);
                memory.Write(chunk, 0, read);
            }
            datBytes = memory.ToArray();
        }
        catch (ContractError) { throw; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new ContractError("LIB-IO", Labels.CatalogImportReadError);
        }
        var library = sections;
        string rawName = !string.IsNullOrWhiteSpace(suggestedName)
            ? suggestedName.Trim()
            : Path.GetFileNameWithoutExtension(path).Trim();
        if (rawName.Length == 0) rawName = "Imported section";
        LibraryEntry entry = await Task.Run(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            try
            {
                var provenance = new Provenance("dat:sha256:" + Identity.Sha256(datBytes), false);
                byte[] seed = FoilSource.MaterializeIds(FoilSource.Parse(FoilSource.NewDefault()));
                var preview = SectionReplace.Preview(seed, 0, SectionScope.Shared,
                    new ReplaceSource.Coordinates(rawName, provenance, datBytes), ReplaceScope.Draft);
                if (preview.RefusalCode is string refusalCode)
                    throw new ContractError(refusalCode, preview.RefusalReason ?? refusalCode);
                string profileName = FoilSource.Parse(preview.Bytes!).Authored().Assignments[0].ProfileName;
                byte[] block = ProfileBlock(preview.Bytes!, profileName);
                var existing = library.Scan().Entries
                    .Select(item => item.Name.Normalize(NormalizationForm.FormC))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                string chosen = rawName.Normalize(NormalizationForm.FormC);
                if (existing.Contains(chosen))
                {
                    int suffix = 2;
                    while (existing.Contains($"{chosen} ({suffix})")) suffix++;
                    chosen = $"{chosen} ({suffix})";
                }
                LibraryEntry saved = library.Save(chosen, block, provenance);
                clock.Stop();
                session.RecordCatalog(new CatalogTelemetry("library.save", "saved", clock.Elapsed.TotalMilliseconds,
                    null, null, null, null, null, null, null));
                return saved;
            }
            catch (ContractError error)
            {
                clock.Stop();
                session.RecordCatalog(new CatalogTelemetry("library.save", error.Code, clock.Elapsed.TotalMilliseconds,
                    null, null, null, null, null, null, null));
                throw;
            }
        }, cancellation);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        OnUiThread(() =>
        {
            try
            {
                Status = "Saved " + entry.Name + " to My sections.";
                Notify();
                done.TrySetResult();
            }
            catch (Exception error) { done.TrySetException(error); }
        });
        await done.Task;
        return entry;
    }

    private void StartPreview(int ticket, CatalogChoice choice, ReplaceScope scope)
    {
        previewRunningTicket = ticket;
        var mode = Section;
        if (mode is null)
        {
            FinishPreview(ticket, null, null, choice, null, 0, new ContractError("DSL-DRAFT-OWNED"));
            return;
        }
        string draftId = mode.Draft.DraftId;
        long generation = mode.Draft.Generation;
        ReplaceSource source;
        try { source = SourceOf(choice); }
        catch (ContractError error)
        {
            FinishPreview(ticket, null, null, choice, draftId, generation, error);
            return;
        }
        _ = Task.Run(() =>
        {
            if (ticket != Volatile.Read(ref previewTicket)) return ((ReplacePreview?)null, (Exception?)null);
            try
            {
                ReplacePreview computed = session.PreviewReplace(draftId, generation, source, scope);
                previewGate?.Invoke(ticket);
                return (computed, (Exception?)null);
            }
            catch (Exception error) { return ((ReplacePreview?)null, error); }
        }).ContinueWith(task =>
        {
            ReplacePreview? preview = null;
            Exception? fault = null;
            if (task.IsFaulted) fault = task.Exception!.GetBaseException();
            else
            {
                preview = task.Result.Item1;
                fault = task.Result.Item2;
            }
            if (fault is not null && fault is not ContractError)
                session.RecordPreviewFault("INTERNAL-ERROR");
            OnUiThread(() => FinishPreview(ticket, preview, source.DisplayName, choice, draftId, generation, fault));
        }, TaskScheduler.Default);
    }

    private void FinishPreview(int ticket, ReplacePreview? preview, string? name, CatalogChoice choice,
        string? draftId, long generation, Exception? fault)
    {
        CatalogChoice? next = null;
        ReplaceScope nextScope = default;
        int nextTicket = 0;
        if (previewWaiting is { } waiting && previewWaitingTicket == Volatile.Read(ref previewTicket))
        {
            next = waiting;
            nextScope = previewWaitingScope;
            nextTicket = previewWaitingTicket;
        }
        previewWaiting = null;
        try
        {
            bool ticketLatest = ticket == Volatile.Read(ref previewTicket) && !disposed && Section is not null;
            bool sameDraft = ticketLatest && draftId is not null
                && Section!.Draft.DraftId == draftId && Section.Draft.Generation == generation;
            // A section step during the fit superseded this ticket without a newer request: report it, never drop it silently.
            bool staleByStep = !ticketLatest && ticket == previewStaleTicket && !disposed && Section is not null;
            bool refused = fault is not null || preview?.RefusalCode is not null;
            if (sameDraft && preview is not null && !refused)
            {
                CurrentPreview = preview;
                RefusedPreview = null;
                PreviewSourceName = name;
                PreviewChoice = choice;
                PreviewFault = null;
                previewDraftId = draftId;
                previewGeneration = generation;
                PreviewLandings++;
                PreviewChanged?.Invoke();
            }
            else if (ticketLatest || staleByStep)
            {
                CurrentPreview = null;
                RefusedPreview = sameDraft && preview?.RefusalCode is not null && preview.RefusedBytes is not null ? preview : null;
                PreviewChoice = null;
                PreviewSourceName = null;
                PreviewFault = FitFault(fault, preview, sameDraft);
                previewDraftId = null;
                previewGeneration = 0;
                PreviewDrops++;
                PreviewChanged?.Invoke();
            }
            else PreviewDrops++;
        }
        finally
        {
            if (next is not null) StartPreview(nextTicket, next, nextScope);
            else Interlocked.Exchange(ref previewBusy, 0);
        }
    }

    /// <summary>Every fit that does not land names its reason: the contract error, a fault, a stale draft, or the refusal.</summary>
    private static ContractError? FitFault(Exception? fault, ReplacePreview? preview, bool sameDraft) => fault switch
    {
        ContractError contract => contract,
        not null => new ContractError("CAT-PREVIEW-FAULT", Labels.CatalogPreviewFault),
        null when !sameDraft => new ContractError("DSL-STALE", Labels.Refusal("DSL-STALE")),
        _ => preview?.RefusalCode is { } code ? new ContractError(code, preview.RefusalReason ?? code) : null
    };

    private static ReplaceSource SourceOf(CatalogChoice choice) => choice switch
    {
        CatalogChoice.Catalog row when row.Entry.Coordinates is { } bytes =>
            new ReplaceSource.Coordinates(row.Entry.Designation, new Provenance("gen:" + row.Entry.Id, false), bytes),
        CatalogChoice.Mine row => new ReplaceSource.Record(row.Entry.Name, row.Entry.Provenance, row.Entry.Bytes),
        _ => throw new ContractError("CAT-NOT-ADMITTED", "This section has no coordinates in this build. Nothing changed.")
    };

    private IReadOnlyList<CatalogEntry> CatalogRows()
    {
        if (catalogRows is { } rows) return rows;
        try
        {
            catalogRows = Catalog.Load();
            return catalogRows;
        }
        catch (ContractError) { return []; }
    }

    private static byte[] ProfileBlock(byte[] foil, string profile) =>
        FoilSource.ProfileBlock(ProfileOf(foil, profile));

    private static Provenance ProvenanceFor(byte[] foil, string profile)
    {
        string? raw = ProfileOf(foil, profile).Provenance;
        var parsed = CfdWorkbench.Core.Provenance.Parse(raw);
        if (parsed.Origin is null && !string.IsNullOrEmpty(raw))
            return new CfdWorkbench.Core.Provenance(raw, false);
        return parsed;
    }

    private static ProfileDefinition ProfileOf(byte[] foil, string profile) =>
        FoilSource.Parse(foil).Profile(profile) ?? throw new ContractError("LIB-SECTION-INVALID");

    private void ClearReplacePreview(bool keepApplyTarget = false)
    {
        Interlocked.Increment(ref previewTicket);
        previewWaiting = null;
        // keepApplyTarget is the section-step clear: the fit in flight is now stale and FinishPreview says so,
        // also when a queued choice was dropped here (the in-flight ticket, not the dropped one, lands).
        previewStaleTicket = keepApplyTarget && PreviewPending ? previewRunningTicket : 0;
        bool had = CurrentPreview is not null || RefusedPreview is not null || PreviewSourceName is not null || PreviewFault is not null
            || (!keepApplyTarget && PreviewChoice is not null);
        CurrentPreview = null;
        RefusedPreview = null;
        PreviewSourceName = null;
        PreviewFault = null;
        if (!keepApplyTarget)
        {
            PreviewChoice = null;
            previewDraftId = null;
            previewGeneration = 0;
        }
        if (had && !disposed) PreviewChanged?.Invoke();
    }

    /// <summary>
    /// True while <see cref="NotifySection"/> raises <see cref="SectionChanged"/> with <see cref="Changed"/> to follow in the same
    /// call, so a view that refreshes on both skips this one (track S, Ruling 302). False when SectionChanged is raised alone,
    /// and when a Notify already running means Changed will not follow.
    /// </summary>
    internal bool ChangedFollows { get; private set; }

    private void NotifySection()
    {
        ChangedFollows = !isNotifying;
        try { RaiseSectionChanged(); }
        finally { ChangedFollows = false; }
        Notify();
    }

    private void RaiseSectionChanged()
    {
        if (!disposed) SectionChanged?.Invoke();
    }

    public async Task FinishSectionAsync()
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        if (Section is null) throw new ContractError("DSL-DRAFT-OWNED");
        // Finish follows the certificate of the landed bytes: a step still applying lands (or is refused) first.
        await sectionStepTail.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        var mode = Section ?? throw new ContractError("DSL-CONFLICT");
        if (mode.Assessment is null) await AssessCurrentSectionAsync();
        mode = Section ?? throw new ContractError("DSL-CONFLICT");
        if (!mode.CanFinish || mode.Assessment is null)
        {
            Status = mode.FinishReason ?? "This section cannot Finish yet.";
            NotifySection();
            throw new ContractError("DSL-NOT-ASSESSED");
        }
        CancelSectionAssessment();
        ClearReplacePreview();
        session.FinishSection(Guid.NewGuid().ToString("D"), mode.Assessment);
        Section = null;
        sectionBeforeChecking = null;
        SectionRefitRefusal = null;
        SectionMatchRefusal = null;
        draft = null;
        Inspection = session.InspectAccepted();
        sectionViews.Clear();
        UpdateEstimates();
        Status = "Section finished as one accepted source revision. Save to persist it.";
        Select(new Selection.Station(mode.Draft.Assignment, Inspection.Authored.Assignments[mode.Draft.Assignment].Eta));
        NotifySection();
    }

    public void CancelSection()
    {
        if (RefuseAnalysisEdit()) return;
        if (Section is not { } mode) return;
        CancelSectionAssessment();
        ClearReplacePreview();
        session.Cancel(mode.Draft.DraftId);
        Section = null;
        sectionBeforeChecking = null;
        SectionRefitRefusal = null;
        SectionMatchRefusal = null;
        draft = null;
        UpdateEstimates();
        Status = "Section cancelled. Accepted source and history are unchanged.";
        Select(new Selection.Station(mode.Draft.Assignment, Inspection!.Authored.Assignments[mode.Draft.Assignment].Eta));
        NotifySection();
    }

    // A section step can change one wing estimate, Max t/c, through the Thickness curve; the Wing block shows the draft's (CAD-17).
    private void EstimateSection(SectionDraftView view)
    {
        try
        {
            var estimates = EstimateOf(view.Bytes, "preview", view.Generation);
            if (estimates.MaxThicknessRatio != Estimates?.MaxThicknessRatio) Estimates = estimates;
        }
        catch (ContractError) { Estimates = null; }
    }

    private void UpdateEstimates()
    {
        acceptedBytes = null;
        if (Inspection is null)
        {
            Estimates = null;
            return;
        }
        try
        {
            byte[] source = session.Snapshot().Source;
            acceptedBytes = (Inspection.Authored.Binding.SourceHash, source);
            Estimates = WingEstimates.From(source, "accepted", 0);
        }
        catch
        {
            Estimates = null;
        }
    }

    public void ApplySpan(string text)
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        if (Section is not null)
        {
            Status = PropertyCopy.SetInWorkspace;
            Notify();
            throw new ContractError("DSL-DRAFT-OWNED");
        }
        // The existing pane still calls this entry point until its owner ports that call to ApplySpanAsync.
        RequireCertifiedFoil();
        if (draft is not null) throw new ContractError("DSL-DRAFT-OWNED");
        session.ApplyDimension(Guid.NewGuid().ToString("D"), new("span", text));
        Inspection = session.InspectAccepted();
        UpdateEstimates();
        Status = "Span applied as one accepted source revision. Save to persist it.";
        Notify();
        _ = RefreshAcceptedAsync();
    }

    public Task<CommitOutcome> ApplySpanAsync(string text) => RunDirectCommandImmediate(() =>
    {
        string id = session.ApplyDimension(Guid.NewGuid().ToString("D"), new("span", text));
        return new CommitOutcome.Committed(id, "Span applied as one accepted source revision. Save to persist it.");
    });

    public bool BeginGesture(PointRef point, GestureInput input)
    {
        if (RefuseAnalysisEdit()) return false;
        if (Section is { } mode)
        {
            if (Gesture != GestureState.Idle || point.Profile != mode.Draft.Profile || point.Curve is not ("upper" or "lower")) return false;
            var side = point.Curve == "upper" ? SurfaceSide.Upper : SurfaceSide.Lower;
            var sectionPoint = SectionCurve(side)?.Points.FirstOrDefault(item => item.Id == point.VertexId);
            if (sectionPoint is null || sectionPoint.Freedom == PointFreedom.Fixed) return false;
            gesturePoint = point;
            gestureOrigin = sectionPoint;
            gestureInput = input;
            pendingGestureTarget = null;
            gestureStarted = Stopwatch.GetTimestamp();
            Gesture = input == GestureInput.Pointer ? GestureState.Pressed : GestureState.Nudging;
            Select(new Selection.Points([point]));
            return true;
        }
        var view = CurveFor(point.Curve)?.Points.FirstOrDefault(candidate => candidate.Id == point.VertexId);
        if (view is null) return false;
        if (Gesture == GestureState.Busy)
        {
            if (input == GestureInput.Pointer) Select(new Selection.Points([point]));
            Status = "Checking the last change…";
            Notify();
            return false;
        }
        if (Gesture == GestureState.Nudging && input == GestureInput.Pointer)
        {
            _ = EndGestureAsync(GestureEnd.KeyUp);
            Select(new Selection.Points([point]));
            return false;
        }
        if (Gesture != GestureState.Idle || draft is not null || Inspection?.Geometry.Status != GeometryStatus.Certified)
            return false;
        gestureGroup = null;
        groupRefusal = null;
        gestureMoved = [];
        // Design §3.2: a press on a member of several selected points keeps the selection and drags all of it. What stops a
        // group is said when the drag starts (a click without a drag collapses the selection on release instead).
        if (input != GestureInput.Typed && IsGroupMember(point))
        {
            gestureGroup = ((Selection.Points)Selection).Items;
            groupRefusal = GroupRefusal(gestureGroup, point);
            if (input == GestureInput.Keyboard && groupRefusal is not null)
            {
                SetStatus(groupRefusal, ReportKind.Error);
                Notify();
                return false;
            }
        }
        else Select(new Selection.Points([point]));
        if (gestureGroup is null && view.Freedom == PointFreedom.Fixed)
        {
            SetStatus(view is { Curve: "dihedral", Role: PointRole.RootEnd } ? DihedralRootLocked
                : $"This {view.Role} point is fixed by the foil definition.", ReportKind.Error);
            Notify();
            return false;
        }
        gesturePoint = point;
        gestureOrigin = view;
        gestureInput = input;
        pendingGestureTarget = null;
        gestureFrames = gestureClamped = 0;
        gestureClampReason = null;
        gestureUpdateTimes.Clear();
        gestureEstimateTimes.Clear();
        gestureEstimateErrors.Clear();
        fanoutWindow = null;
        heldFanout.Clear();
        gestureStarted = Stopwatch.GetTimestamp();
        Gesture = input == GestureInput.Pointer ? GestureState.Pressed : GestureState.Nudging;
        Notify();
        return true;
    }

    /// <summary>§11.4: pressing the dihedral root end (it stays on the centre line, FoilDSL :298).</summary>
    public const string DihedralRootLocked = "The dihedral root is at the centre line. It can't be moved.";

    public void UpdateGesture(double spanMeters, double aftMeters) => UpdateGesture(spanMeters, aftMeters, null);

    /// <summary>
    /// A pointer drag frame. <paramref name="pixelsFromPress"/> is the pointer's screen distance from the press, measured by
    /// the view that knows its own axis mapping (an elevation lane's ordinate is degrees or a chord fraction, not metres);
    /// null measures it on the Plan's metre scale.
    /// </summary>
    public void UpdateGesture(double spanMeters, double aftMeters, double? pixelsFromPress)
    {
        if (IsAnalysis) return;
        if (Gesture == GestureState.Nudging && gestureInput == GestureInput.Keyboard) return;
        UpdateGestureTarget(spanMeters, aftMeters, pixelsFromPress);
    }

    private void UpdateGestureTarget(double spanMeters, double aftMeters, double? pixelsFromPress = null)
    {
        if (Gesture is not (GestureState.Pressed or GestureState.Dragging or GestureState.Nudging) || gestureOrigin is null)
            return;
        if (!double.IsFinite(spanMeters) || !double.IsFinite(aftMeters)) return;
        if (Gesture == GestureState.Pressed)
        {
            double px = pixelsFromPress ?? Math.Sqrt(Math.Pow(spanMeters - gestureOrigin.SpanMeters, 2) +
                Math.Pow(aftMeters - gestureOrigin.Ordinate, 2)) * PlanCamera.PixelsPerMeter;
            if (px < 3) return;
            if (gestureGroup is not null && groupRefusal is { } refusal)
            {
                // Design §4: a refused group never opens a draft; the selection stays and the strip says why.
                Gesture = GestureState.Idle;
                SetStatus(refusal, ReportKind.Error);
                Notify();
                return;
            }
            Gesture = GestureState.Dragging;
        }
        if (Section is not null)
        {
            // GESTURE-FRAME-BROADCAST-FANOUT: a move records the target and nothing else, as UpdateSectionGesture and the section
            // nudge do; the step lands on release. A Notify here rebuilt the shell on every pointer move with no state change.
            pendingGestureTarget = (spanMeters, aftMeters);
            return;
        }
        bool opening = draft is null;
        EnsurePointDraft();
        if (opening && gestureGroup is not null) AnnounceGroupStart();
        pendingGestureTarget = (spanMeters, aftMeters);
        ScheduleGestureFrame();
    }

    public void Nudge(int spanDirection, int aftDirection, NudgeModifier modifier)
    {
        if (RefuseAnalysisEdit()) return;
        if (Gesture != GestureState.Nudging || gestureOrigin is null || gesturePoint is null) return;
        if (Section is not null)
        {
            // D-7: the run accumulates from its own pending target and lands as one step on key-up. A key records the target
            // and nothing else, as a drag frame does (UpdateSectionGesture): a shell refresh per key cost ~209 ms under load.
            double sectionStep = modifier switch { NudgeModifier.Command => .0001, NudgeModifier.Shift => .01, _ => .001 };
            var sectionAt = pendingGestureTarget ?? (gestureOrigin.SpanMeters, gestureOrigin.Ordinate);
            (double Span, double Aft) next = (sectionAt.Item1 + spanDirection * sectionStep, sectionAt.Item2 + aftDirection * sectionStep);
            if (double.IsFinite(next.Span) && double.IsFinite(next.Aft)) pendingGestureTarget = next;
            return;
        }
        // The channel's own ladder (§3.6): 0.01 · 0.1 · 1 mm on lengths, ° on twist, % on t/c. The span step stays in metres.
        var unit = Channels.Unit(gesturePoint.Curve);
        double spanStep = modifier switch { NudgeModifier.Command => 0.00001, NudgeModifier.Shift => 0.001, _ => 0.0001 };
        double step = modifier switch { NudgeModifier.Command => unit.NudgeFine, NudgeModifier.Shift => unit.NudgeCoarse, _ => unit.NudgePlain };
        // D-7: a run steps from where the draft has the point now (FlushGestureFrame clears the pending target), so N
        // presses or repeats add N quantized steps (§3.7) and a clamp holds without banking steps past it.
        var at = draft is null ? gestureOrigin
            : CurveFor(gesturePoint.Curve)?.Points.FirstOrDefault(item => item.Id == gesturePoint.VertexId) ?? gestureOrigin;
        var current = pendingGestureTarget ?? (at.SpanMeters, at.Ordinate);
        UpdateGestureTarget(current.Item1 + spanDirection * spanStep, current.Item2 + aftDirection * step);
        FlushGestureFrame();
    }

    private void EnsurePointDraft()
    {
        if (draft is not null) return;
        if (gesturePoint is null) throw new ContractError("DSL-TARGET");
        draft = gestureGroup is { } group
            ? session.BeginGroupGesture(Guid.NewGuid().ToString("D"), gesturePoint.Curve, group.Select(member => member.VertexId).ToArray())
            : session.BeginPointGesture(Guid.NewGuid().ToString("D"), gesturePoint.Curve, gesturePoint.VertexId);
        gestureOperationId = draft.Id;
        draftProjection = null;
    }

    /// <summary>
    /// Why a group can't move, in the order of design §3.1 and §4: two curves (COPY-G7), a handle without its anchor (G5), a
    /// fully locked member (G3). Null when it can. Core refuses the same cases again at Begin.
    /// </summary>
    private string? GroupRefusal(IReadOnlyList<PointRef> members, PointRef grabbed)
    {
        if (members.Select(member => member.Curve).Distinct().Count() > 1 || CurveFor(grabbed.Curve) is not { } curve)
            return GroupCopy.Text("G7");
        var views = members.Select(member => curve.Points.FirstOrDefault(point => point.Id == member.VertexId)).ToList();
        if (views.Any(view => view is null)) return GroupCopy.Text("G7");
        if (views.Any(view => view!.Role == PointRole.AnchorHandle && members.All(member => member.VertexId != view.AnchorId)))
            return GroupCopy.Text("G5");
        return Seeded(curve, views!).FirstOrDefault(view => view.Freedom == PointFreedom.Fixed) is { } locked
            ? GroupCopy.Text("G3", ("point", $"Point {locked.Index + 1}")) : null;
    }

    /// <summary>Ruling 111 (5): point 1 without the root brings the root into the group (the root-mirror coupling), as Core seeds it.</summary>
    private static List<PointView> Seeded(CurveView curve, IReadOnlyList<PointView> members)
    {
        var all = members.ToList();
        if (all.Any(point => point.Index == 1 && point.Locks.Contains("root_mirror")) && all.All(point => point.Index != 0))
            all.Insert(0, curve.Points[0]);
        return all;
    }

    /// <summary>The strip line when a group draft opens: the note of a held axis (COPY-G4), else "Moving n points." (COPY-G1).</summary>
    private void AnnounceGroupStart()
    {
        if (gestureGroup is not { } group || CurveFor(group[0].Curve) is not { } curve) return;
        string noun = GroupCopy.Curve(group[0].Curve);
        var held = Seeded(curve, group.Select(member => curve.Points.First(point => point.Id == member.VertexId)).ToList())
            .FirstOrDefault(view => view.Freedom is PointFreedom.ValueOnly or PointFreedom.SpanOnly &&
                !(view.Index == 1 && view.Locks.Contains("root_mirror")));
        string text = held is null ? GroupCopy.Text("G1", ("n", group.Count.ToString(CultureInfo.InvariantCulture)), ("curve", noun))
            : held.Freedom == PointFreedom.ValueOnly
                ? GroupCopy.Text("G4", ("point", PointNoun(held, curve)), ("axis", GroupCopy.Axis(held.Curve)))
                : GroupCopy.Text("G4.none", ("point", PointNoun(held, curve)));
        SetStatus(text, ReportKind.Info);
    }

    private static string PointNoun(PointView point, CurveView curve) =>
        point.Role == PointRole.RootEnd ? "root end" : point.Role == PointRole.TipEnd ? "tip end" : $"point {point.Index + 1}";

    // The frame's state lands before its render pass (Normal runs ahead of the Render-priority pass the pointer move
    // queued first): at Render the pass drew the stale frame and the flush queued a second (Ruling 291, one draw per move).
    private void ScheduleGestureFrame()
    {
        if (gestureFrameScheduled || Application.Current is null) return;
        gestureFrameScheduled = true;
        Dispatcher.UIThread.Post(() =>
        {
            gestureFrameScheduled = false;
            FlushGestureFrame();
        }, DispatcherPriority.Normal);
    }

    public void FlushGestureFrame()
    {
        if (IsAnalysis) return;
        if (draft is null || pendingGestureTarget is not { } target || Gesture is GestureState.Idle or GestureState.Busy)
            return;
        pendingGestureTarget = null;
        // Only a held frame after a held frame is counted: the frame that enters the hold moves the point and is a free frame's cost.
        var previous = fanoutWindow;
        if (previous is { Held: true, AfterHeld: true }) heldFanout.Add(previous);
        var window = fanoutWindow = new FanoutWindow { AfterHeld = previous?.Held == true };
        var timer = Stopwatch.StartNew();
        var frame = gestureGroup is not null
            ? session.UpdateGroupGesture(draft.Id, draft.Generation, gesturePoint!.VertexId, target.Span, target.Aft)
            : session.UpdatePointGesture(draft.Id, draft.Generation, target.Span, target.Aft);
        gestureUpdateTimes.Add(timer.Elapsed.TotalMilliseconds);
        window.Held = frame.Limit is not null;
        // F4b (Ruling 290): a held frame after the first returns the same draft generation at the same limit, so it changes
        // nothing a view shows. It skips the estimates, the crossing and the broadcast (and so the surface); the plan canvas
        // draws the pointer's tether itself, on its own pointer move.
        bool unchanged = frame.Limit is not null && frame.Draft.Generation == draft.Generation && Equals(frame.Limit, GestureLimit);
        draft = frame.Draft;
        if (!unchanged) draftProjection = null;
        gestureFrames++;
        if (frame.Clamped) gestureClamped++;
        if (frame.Limit is { } held) gestureClampReason = held.Kind.ToString();
        GestureLimit = frame.Limit;
        if (gestureGroup is null) AnnounceLimit(frame.Limit);
        else RecordGroupFrame(frame, target);
        if (unchanged) return;
        timer.Restart();
        // A frame whose estimate fails shows none, never the last good one; its code goes into the gesture summary (Q-9).
        try { Estimates = EstimateOf(draft.Bytes, "preview", draft.Generation); }
        catch (Exception error)
        {
            Estimates = null;
            gestureEstimateErrors.Add(error is ContractError contract ? contract.Code : error.GetType().Name);
        }
        gestureEstimateTimes.Add(timer.Elapsed.TotalMilliseconds);
        using var reads = frameReads.Begin();
        GestureCrossing = Gesture == GestureState.Dragging && gesturePoint is { Curve: "leading" or "trailing" } dragged &&
            Planform is { } plan ? EdgeHullCrossing(plan, dragged.Curve) : null;
        Notify();
    }

    // One announcement per hold: the strip is a live region, so a frame that stays held writes nothing. A new limit value, or
    // a frame that frees the hold and a later one that re-holds, announces again.
    private void AnnounceLimit(GestureLimit? limit) =>
        AnnounceHold(limit is null ? null : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{limit.Kind}:{limit.LimitMeters:F6}"),
            limit is null ? null : TipChord.HoldText(limit));

    /// <summary>
    /// A group frame (design §3.3, §3.4): where the grabbed point is (applied), where the pointer asked (requested), the member
    /// that binds, and the one hold sentence: Core's tip or root limit, or "held by point n" (COPY-G6). A domain hold (twist, t/c)
    /// says its channel's clamp reason on the strip, with the hold icon.
    /// </summary>
    private void RecordGroupFrame(GestureFrame frame, (double Span, double Aft) target)
    {
        GestureRequested = target;
        GestureApplied = (frame.SpanMeters, frame.Ordinate);
        gestureMoved = frame.MovedIds;
        GestureBinding = BindingOf(frame, target);
        if (GestureBinding is { } binding && frame.Clamped)
            gestureClampReason = $"{binding.Kind}:{GroupCopy.Curve(binding.Point.Curve)} {PointNumber(binding.Point)}";
        string? text = frame.Limit is { } limit ? TipChord.HoldText(limit)
            : GestureBinding is { Kind: "Neighbour" } neighbour
                ? GroupCopy.Text("G6", ("n", PointNumber(neighbour.Point).ToString(CultureInfo.InvariantCulture)))
            // A domain hold (twist, t/c) is a hold like the rest: the strip carries the channel's existing reason with the hold icon.
            : GestureBinding is { Kind: "Domain" } ? (gesturePoint?.Curve == "twist" ? ElevationView.TwistClampReason : ElevationView.ThicknessClampReason) : null;
        AnnounceHold(text is null ? null : text + "|" + GestureBinding?.Point.VertexId, text);
        if (gestureOrigin is { } origin)
        {
            var rows = PropertiesView.Curves[origin.Curve];
            double dValue = (frame.Ordinate - origin.Ordinate) * PropertiesView.FieldScale[rows.ValueFamily];
            double dSpan = (frame.SpanMeters - origin.SpanMeters) * 1000;
            string value = Quantity.WithUnit((dValue >= 0 ? "+" : "") + Quantity.Typed(dValue), rows.ValueUnit);
            string applied = Math.Abs(dSpan) < 0.005 ? value
                : $"{Quantity.WithUnit((dSpan >= 0 ? "+" : "") + Quantity.Typed(dSpan), "mm")} from root · {value} {GroupCopy.Axis(origin.Curve)}";
            GroupHold = $"Applied {applied}" +
                (GestureBinding is { } held ? $" · held by point {PointNumber(held.Point)}" : "");
        }
    }

    private int PointNumber(PointRef point) => (CurveFor(point.Curve)?.Points.FirstOrDefault(item => item.Id == point.VertexId)?.Index ?? -1) + 1;

    private GroupBinding? BindingOf(GestureFrame frame, (double Span, double Aft) target)
    {
        if (gesturePoint is null || gestureOrigin is null || CurveFor(gesturePoint.Curve) is not { } curve) return null;
        PointRef At(int index) => new(gesturePoint.Curve, curve.Points[index].Id);
        if (frame.Limit is { } limit) return new(At(limit.Kind == GestureLimitKind.RootMaximum ? 0 : curve.Points.Count - 1), limit.Kind.ToString());
        var moved = frame.MovedIds.Select(id => curve.Points.ToList().FindIndex(point => point.Id == id)).Where(index => index >= 0).ToList();
        if (!frame.Clamped || moved.Count == 0) return null;
        double wanted = target.Span - gestureOrigin.SpanMeters, got = frame.SpanMeters - gestureOrigin.SpanMeters;
        if (Math.Abs(wanted) - Math.Abs(got) > 1e-6)
        {
            int next = wanted > 0 ? moved.Max() + 1 : moved.Min() - 1;
            if (next >= 0 && next < curve.Points.Count && !moved.Contains(next)) return new(At(next), "Neighbour");
        }
        // A domain hold (twist, t/c): the moved member that sits on its channel's lower or upper bound binds the group.
        var unit = Channels.Unit(gesturePoint.Curve);
        if (unit.DomainLower is double lower && unit.DomainUpper is double upper)
            foreach (int index in moved)
                if (Math.Abs(curve.Points[index].Ordinate - lower) < 1e-9 || Math.Abs(curve.Points[index].Ordinate - upper) < 1e-9)
                    return new(At(index), "Domain");
        return null;
    }

    private void AnnounceHold(string? key, string? text)
    {
        if (key == announcedLimit) return;
        bool wasHeld = announcedLimit is not null;
        announcedLimit = key;
        if (text is not null)
        {
            if (!wasHeld) stripBeforeHold = statusSlot.Snapshot();
            SetStatus(text, ReportKind.Warning);
        }
        else if (stripBeforeHold is { } before)
        {
            // The hold freed mid-drag: put back the line it replaced, so the strip never keeps a hold that no longer holds.
            stripBeforeHold = null;
            SetStatus(before.Text, before.Kind);
        }
    }

    /// <summary>
    /// Spanwise-local positive-chord advisory check (Wave 13A: mirrors <c>Bernstein.CertifyPositiveChord</c> over
    /// overlapping <c>η</c>-spans so swept vertical-tangent rounded tips never trigger false alarms). Returns null
    /// when <c>trailing(η) &gt; leading(η)</c> everywhere, else an offending point in plan metres.
    /// </summary>
    public static (double SpanMeters, double Ordinate)? EdgeHullCrossing(PlanformView plan, string draggedCurve)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var leadingSpans = BernsteinSpans(plan.Leading);
        var trailingSpans = BernsteinSpans(plan.Trailing);
        if (leadingSpans.Count == 0 || trailingSpans.Count == 0) return null;

        // Fast path 1: endpoint crossing witness.
        if (trailingSpans[0].Aft[0] <= leadingSpans[0].Aft[0])
        {
            double aft = draggedCurve == "leading" ? leadingSpans[0].Aft[0] : trailingSpans[0].Aft[0];
            return (0.0, aft);
        }
        if (trailingSpans[^1].Aft[^1] <= leadingSpans[^1].Aft[^1])
        {
            double aft = draggedCurve == "leading" ? leadingSpans[^1].Aft[^1] : trailingSpans[^1].Aft[^1];
            return (plan.HalfSpanMeters, aft);
        }

        // Fast path 2: global hull separation (unswept wings certified in O(N)).
        double minTrailing = trailingSpans.Min(s => s.MinAft);
        double maxLeading = leadingSpans.Max(s => s.MaxAft);
        if (minTrailing > maxLeading) return null;

        // BFS subdivision over overlapping eta-spans.
        const int maxNodes = 512;
        const int maxDepth = 16;
        var queue = new Queue<(BezierSpan L, BezierSpan T, int Depth)>();
        foreach (var l in leadingSpans)
            foreach (var t in trailingSpans)
                if (Math.Max(l.Eta[0], t.Eta[0]) < Math.Min(l.Eta[^1], t.Eta[^1]))
                    queue.Enqueue((l, t, 0));

        int splits = 0;
        while (queue.Count > 0)
        {
            var (l, t, depth) = queue.Dequeue();
            if (t.MinAft > l.MaxAft) continue;
            bool crossing = t.MaxAft <= l.MinAft
                || (Math.Abs(l.Eta[0] - t.Eta[0]) <= 1e-12 && t.Aft[0] <= l.Aft[0])
                || (Math.Abs(l.Eta[^1] - t.Eta[^1]) <= 1e-12 && t.Aft[^1] <= l.Aft[^1]);
            if (crossing)
            {
                double midEta = 0.5 * (Math.Max(l.Eta[0], t.Eta[0]) + Math.Min(l.Eta[^1], t.Eta[^1]));
                double aft = draggedCurve == "leading" ? l.MaxAft : t.MinAft;
                return (midEta * plan.HalfSpanMeters, aft);
            }
            if (splits >= maxNodes || depth >= maxDepth)
            {
                double midEta = 0.5 * (Math.Max(l.Eta[0], t.Eta[0]) + Math.Min(l.Eta[^1], t.Eta[^1]));
                var probe = CfdWorkbench.Core.Planform.Probe(plan, Math.Clamp(midEta, 0.0, 1.0));
                if (probe.ChordMeters <= 0.0)
                    return (probe.SpanMeters, draggedCurve == "leading" ? probe.LeadingAftMeters : probe.TrailingAftMeters);
                continue;
            }
            splits++;
            double lWidth = l.Eta[^1] - l.Eta[0];
            double tWidth = t.Eta[^1] - t.Eta[0];
            if (lWidth >= tWidth)
            {
                var (l0, l1) = SplitBezier(l);
                if (Math.Max(l0.Eta[0], t.Eta[0]) < Math.Min(l0.Eta[^1], t.Eta[^1])) queue.Enqueue((l0, t, depth + 1));
                if (Math.Max(l1.Eta[0], t.Eta[0]) < Math.Min(l1.Eta[^1], t.Eta[^1])) queue.Enqueue((l1, t, depth + 1));
            }
            else
            {
                var (t0, t1) = SplitBezier(t);
                if (Math.Max(l.Eta[0], t0.Eta[0]) < Math.Min(l.Eta[^1], t0.Eta[^1])) queue.Enqueue((l, t0, depth + 1));
                if (Math.Max(l.Eta[0], t1.Eta[0]) < Math.Min(l.Eta[^1], t1.Eta[^1])) queue.Enqueue((l, t1, depth + 1));
            }
        }
        return null;
    }

    private sealed record BezierSpan(double[] Eta, double[] Aft, double MinAft, double MaxAft)
    {
        public static BezierSpan Create(double[] eta, double[] aft)
        {
            double min = aft[0], max = aft[0];
            for (int i = 1; i < aft.Length; i++)
            {
                if (aft[i] < min) min = aft[i];
                if (aft[i] > max) max = aft[i];
            }
            return new(eta, aft, min, max);
        }
    }

    private static (BezierSpan Left, BezierSpan Right) SplitBezier(BezierSpan span)
    {
        int n = span.Eta.Length;
        var etaWork = (double[])span.Eta.Clone();
        var aftWork = (double[])span.Aft.Clone();
        var leftEta = new double[n];
        var leftAft = new double[n];
        var rightEta = new double[n];
        var rightAft = new double[n];
        leftEta[0] = etaWork[0];
        leftAft[0] = aftWork[0];
        rightEta[n - 1] = etaWork[n - 1];
        rightAft[n - 1] = aftWork[n - 1];
        for (int r = 1; r < n; r++)
        {
            for (int i = 0; i < n - r; i++)
            {
                etaWork[i] = 0.5 * (etaWork[i] + etaWork[i + 1]);
                aftWork[i] = 0.5 * (aftWork[i] + aftWork[i + 1]);
            }
            leftEta[r] = etaWork[0];
            leftAft[r] = aftWork[0];
            rightEta[n - 1 - r] = etaWork[n - 1 - r];
            rightAft[n - 1 - r] = aftWork[n - 1 - r];
        }
        return (BezierSpan.Create(leftEta, leftAft), BezierSpan.Create(rightEta, rightAft));
    }

    // Boehm knot insertion to multiplicity p at every interior knot, returning one BezierSpan per non-empty knot span.
    private static List<BezierSpan> BernsteinSpans(CurveView curve)
    {
        var knots = curve.Knots.ToList();
        var points = curve.Points.Select(point => (point.Eta, Aft: point.Ordinate)).ToList();
        int degree = knots.Count - points.Count - 1;
        if (degree <= 0 || points.Count < degree + 1) return [];
        foreach (double knot in curve.Knots.Where(value => value > knots[0] && value < knots[^1]).Distinct().ToArray())
        {
            while (knots.Count(value => value == knot) < degree)
            {
                int span = knots.FindLastIndex(value => value <= knot);
                var refined = new List<(double Eta, double Aft)>(points.Count + 1);
                for (int index = 0; index <= points.Count; index++)
                {
                    if (index <= span - degree) refined.Add(points[index]);
                    else if (index > span) refined.Add(points[index - 1]);
                    else
                    {
                        double alpha = (knot - knots[index]) / (knots[index + degree] - knots[index]);
                        refined.Add(((1 - alpha) * points[index - 1].Eta + alpha * points[index].Eta,
                            (1 - alpha) * points[index - 1].Aft + alpha * points[index].Aft));
                    }
                }
                points = refined;
                knots.Insert(span + 1, knot);
            }
        }
        var spans = new List<BezierSpan>();
        int start = 0;
        while (start + degree < points.Count)
        {
            var eta = new double[degree + 1];
            var aft = new double[degree + 1];
            for (int i = 0; i <= degree; i++)
            {
                eta[i] = points[start + i].Eta;
                aft[i] = points[start + i].Aft;
            }
            if (eta[^1] > eta[0]) spans.Add(BezierSpan.Create(eta, aft));
            start += degree;
        }
        return spans;
    }

    public Task<GestureOutcome> EndGestureAsync(GestureEnd reason, CancellationToken cancellation = default)
    {
        if (RefuseAnalysisEdit()) return Task.FromResult<GestureOutcome>(new GestureOutcome.Refused("ANA-EDIT-INERT", AnalysisPointRefusal));
        if (Section is not null) return EndSectionGestureAsync(reason, cancellation);
        if (Gesture == GestureState.Busy) return Task.FromResult<GestureOutcome>(new GestureOutcome.NoChange());
        if (Gesture == GestureState.Idle)
        {
            if (reason == GestureEnd.Escape && Selection is Selection.Points selected)
            {
                var chosen = selected.Items.FirstOrDefault();
                var handle = chosen is null ? null : CurveFor(chosen.Curve)?.Points.FirstOrDefault(item => item.Id == chosen.VertexId);
                Select(handle?.AnchorId is { } anchorId
                    ? new Selection.Points([new PointRef(chosen!.Curve, anchorId)])
                    : new Selection.Foil());
            }
            return Task.FromResult<GestureOutcome>(new GestureOutcome.NoChange());
        }
        if (reason == GestureEnd.KeyUp && Gesture != GestureState.Nudging ||
            Gesture == GestureState.Nudging && gestureInput == GestureInput.Keyboard &&
            reason is (GestureEnd.Release or GestureEnd.CaptureLost))
            return Task.FromResult<GestureOutcome>(new GestureOutcome.NoChange());
        if (Gesture == GestureState.Pressed && gestureGroup is { } pressedGroup && gesturePoint is { } clicked &&
            reason == GestureEnd.Release)
        {
            // Design §3.2: a click on a member that never became a drag collapses the selection to that point, on release.
            collapsedGroup = (pressedGroup, Stopwatch.GetTimestamp());
            Select(new Selection.Points([clicked]));
        }
        if (reason is GestureEnd.Escape or GestureEnd.CaptureLost ||
            Gesture == GestureState.Pressed || Gesture == GestureState.Dragging && reason is GestureEnd.FocusLost or GestureEnd.Deactivated)
            return Task.FromResult(CancelPointGesture(reason, Gesture == GestureState.Pressed));

        FlushGestureFrame();
        if (draft is null || gestureOrigin is null)
            return Task.FromResult(CancelPointGesture(reason, true));
        var point = CurveFor(gesturePoint!.Curve)!.Points.First(candidate => candidate.Id == gesturePoint.VertexId);
        // Half the channel's quantum of Δ (1 µm on lengths, 10⁻⁵ ° on twist, 10⁻⁷ on t/c) is "no change".
        if (Math.Abs(point.SpanMeters - gestureOrigin.SpanMeters) < 0.00000005 &&
            Math.Abs(point.Ordinate - gestureOrigin.Ordinate) < Channels.Unit(gesturePoint.Curve).Quantum / 2)
            return Task.FromResult(CancelPointGesture(reason, true));

        Gesture = GestureState.Busy;
        Notify();
        var capture = draft;
        long version = stateVersion;
        pendingCommit = CommitPointGestureAsync(capture, reason, version, cancellation);
        return pendingCommit;
    }

    private async Task<GestureOutcome> EndSectionGestureAsync(GestureEnd reason, CancellationToken cancellation)
    {
        if (Gesture == GestureState.Idle) return new GestureOutcome.NoChange();
        if (reason == GestureEnd.KeyUp && Gesture != GestureState.Nudging) return new GestureOutcome.NoChange();
        var target = pendingGestureTarget;
        var origin = gestureOrigin;
        var point = gesturePoint;
        pendingGestureTarget = null;
        gestureOrigin = null;
        gesturePoint = null;
        gestureInput = null;
        Gesture = GestureState.Idle;
        if (reason is GestureEnd.Escape or GestureEnd.CaptureLost || target is null || origin is null || point is null)
            return new GestureOutcome.NoChange();
        if (Math.Abs(target.Value.Span - origin.SpanMeters) < 1e-12 && Math.Abs(target.Value.Aft - origin.Ordinate) < 1e-12)
            return new GestureOutcome.NoChange();
        var side = point.Curve == "upper" ? SurfaceSide.Upper : SurfaceSide.Lower;
        await ApplySectionStepAsync(new SectionStep.Move(side, point.VertexId, target.Value.Span, target.Value.Aft), cancellation);
        // UI-LIFETIME: a section cancelled or finished while the step applied leaves nothing committed.
        return Section is { } landed ? new GestureOutcome.Committed(landed.Draft.DraftId, "Section step added.") : new GestureOutcome.NoChange();
    }

    private async Task<GestureOutcome> CommitPointGestureAsync(SessionDraft capture, GestureEnd reason, long version,
        CancellationToken cancellation)
    {
        GestureOutcome outcome;
        try
        {
            SessionAssessment assessment = await Task.Run(() => session.Validate(capture.Id, capture.Generation, cancellation));
            if (version != stateVersion || draft?.Id != capture.Id || draft.Generation != capture.Generation)
                return new GestureOutcome.Cancelled("The change was superseded.");
            if (assessment.Status != GeometryStatus.Certified)
            {
                string copy = assessment.Status == GeometryStatus.NotAssessed
                    ? "This change couldn't be checked, so it wasn't applied. Nothing changed."
                    : Labels.Refusal(assessment.Code);
                outcome = new GestureOutcome.Refused(assessment.Code, copy);
            }
            else
            {
                string id = await Task.Run(() => session.Apply(Guid.NewGuid().ToString("D"), assessment));
                if (CommitLandingHold is { } hold) await hold();
                Inspection = session.InspectAccepted();
                outcome = new GestureOutcome.Committed(id, "Point change applied as one accepted source revision.");
            }
        }
        catch (OperationCanceledException)
        {
            outcome = new GestureOutcome.Refused("DSL-NOT-ASSESSED", "This change couldn't be checked, so it wasn't applied. Nothing changed.");
        }
        catch (ContractError error)
        {
            outcome = new GestureOutcome.Refused(error.Code, Labels.Refusal(error.Code));
        }
        finally
        {
            if (draft?.Id == capture.Id)
            {
                try { session.Cancel(capture.Id); } catch (ContractError) { }
            }
            draft = null;
            draftProjection = null;
            pendingGestureTarget = null;
            pendingCommit = null;
            gestureInput = null;
            LastGestureFrames = gestureFrames;
            LastGestureClamped = gestureClamped > 0;
            Gesture = GestureState.Idle;
            UpdateEstimates();
            Notify();
        }
        // §11.4 "Committed move": one report for the Plan, the elevations and Properties, from the accepted point.
        if (outcome is GestureOutcome.Committed groupAccepted && gestureGroup is { } movedGroup)
            outcome = groupAccepted with { Report = GroupMovedReport(movedGroup) };
        else if (outcome is GestureOutcome.Committed accepted && gestureOrigin is { } origin && CurveFor(origin.Curve) is { } curve &&
            curve.Points.FirstOrDefault(point => point.Id == origin.Id) is { } moved)
            outcome = accepted with
            {
                Report = PropertyCopy.CommittedMove(origin, moved, curve, Estimates?.MacMeters, Estimates?.MaxThicknessRatio)
            };
        SetStatus(outcome switch
        {
            GestureOutcome.Committed committed => committed.Report,
            GestureOutcome.Refused refused => refused.Copy,
            _ => "Point change cancelled."
        }, outcome is GestureOutcome.Refused ? ReportKind.Error : ReportKind.Info);
        EmitGestureEnd(outcome, reason);
        gestureOperationId = null;
        Notify();
        return outcome;
    }

    /// <summary>COPY-G2 with the end-chord clauses of Ruling 116: "Moved 3 trailing edge points. Tip chord 5.00 mm." Rails only, and only for an end vertex that moved.</summary>
    private string GroupMovedReport(IReadOnlyList<PointRef> members)
    {
        string curveName = members[0].Curve;
        string text = GroupCopy.Text("G2", ("n", members.Count.ToString(CultureInfo.InvariantCulture)), ("curve", GroupCopy.Curve(curveName)));
        if (curveName is not ("leading" or "trailing") || CurveFor(curveName) is not { } curve || Estimates is not { } wing) return text;
        if (gestureMoved.Contains(curve.Points[^1].Id))
            text += GroupCopy.Text("G2.end", ("end-chord", "Tip chord"), ("value", Quantity.TypedLength(wing.TipChordMeters)));
        if (gestureMoved.Contains(curve.Points[0].Id))
            text += GroupCopy.Text("G2.end", ("end-chord", "Root chord"), ("value", Quantity.TypedLength(wing.RootChordMeters)));
        return text;
    }

    private GestureOutcome CancelPointGesture(GestureEnd reason, bool noChange)
    {
        if (draft is not null) session.Cancel(draft.Id);
        draft = null;
        draftProjection = null;
        pendingGestureTarget = null;
        gestureInput = null;
        LastGestureFrames = gestureFrames;
        LastGestureClamped = gestureClamped > 0;
        Gesture = GestureState.Idle;
        UpdateEstimates();
        GestureOutcome outcome = noChange ? new GestureOutcome.NoChange() :
            new GestureOutcome.Cancelled("Drag cancelled. The point is back where it was.");
        // DR-STATUS-4: a gesture that changed nothing reports nothing; the strip stays as it was.
        if (outcome is GestureOutcome.Cancelled cancelled) Status = cancelled.Copy;
        EmitGestureEnd(outcome, reason);
        gestureOperationId = null;
        Notify();
        return outcome;
    }

    private void EmitGestureEnd(GestureOutcome outcome, GestureEnd reason)
    {
        string result = outcome switch
        {
            GestureOutcome.Committed => "committed",
            GestureOutcome.Refused => "refused",
            GestureOutcome.Cancelled => "cancelled",
            _ => "no-change"
        };
        // The last frame's window is still open (its surface completion may not have landed), so it is not counted.
        fanoutWindow = null;
        LastGestureFanout = GestureFanout.Of(heldFanout);
        CfdWorkbench.Desktop.Shell.ShellEvents.Record("gesture.end", result,
            Stopwatch.GetElapsedTime(gestureStarted).TotalMilliseconds, Guid.NewGuid().ToString("N"),
            code: (outcome as GestureOutcome.Refused)?.Code, clampedCount: gestureClamped, clampReason: gestureClampReason,
            trigger: reason.ToString().ToLowerInvariant(), frames: gestureFrames,
            updateP95Ms: Percentile95(gestureUpdateTimes), estimatesP95Ms: Percentile95(gestureEstimateTimes),
            editKind: "gesture", operationId: gestureOperationId,
            curveFamily: gesturePoint is null ? null : Channels.Family(gesturePoint.Curve), threeDVisible: ThreeDVisible,
            fanout: LastGestureFanout,
            estimateErrors: gestureEstimateErrors.Count == 0 ? null
                : string.Join(",", gestureEstimateErrors.GroupBy(code => code).Select(group => $"{group.Key} x{group.Count()}")));
    }

    /// <summary>What each held frame of the last gesture fanned out to (the <c>gesture.end</c> <c>fanout</c> field); null
    /// before the first gesture ends, and null when no held frame was complete.</summary>
    public GestureFanout? LastGestureFanout { get; private set; }

    /// <summary>A view reports one full rebuild, so a gesture frame's fan-out is counted where it is paid.</summary>
    public void CountViewRefresh(ViewRefresh view)
    {
        if (fanoutWindow is not { } window) return;
        if (view == ViewRefresh.Panes) window.PaneRefreshes++;
        else window.ModelAreaRefreshes++;
    }

    private void RaiseSelectionChanged()
    {
        if (fanoutWindow is { } window) window.SelectionChanges++;
        SelectionChanged?.Invoke();
    }

    private static double? Percentile95(List<double> values)
    {
        if (values.Count == 0) return null;
        var sorted = values.OrderBy(value => value).ToArray();
        return sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1];
    }

    /// <summary>
    /// Design group-move §3.6, Ruling 111 (9): a typed Set to or Move by for the selected points of one curve, as one undo step.
    /// <paramref name="amount"/> is in Core's unit (metres on the rails and dihedral, the channel's own otherwise). Core refuses
    /// atomically and names the cause (COPY-A, G8, G9, G10); the selection is kept.
    /// </summary>
    public Task<CommitOutcome> ApplyGroupValueAsync(GroupValueMode mode, GroupValueAxis axis, double amount)
    {
        if (Selection is not Selection.Points { Items.Count: > 1 } picked || picked.Items.Select(item => item.Curve).Distinct().Count() != 1)
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused("DSL-TARGET", GroupCopy.Text("G7")));
        string curve = picked.Items[0].Curve;
        string[] ids = picked.Items.Select(item => item.VertexId).ToArray();
        var rows = PropertiesView.Curves[curve];
        return RunDirectCommandAsync(() =>
        {
            GroupValueOutcome result;
            try { result = session.ApplyGroupValue(Guid.NewGuid().ToString("D"), new GroupValueCommand(curve, ids, mode, axis, amount)); }
            catch (ContractError range) when (range.Code == "DSL-GROUP-RANGE")
            {
                // Core reports the point and the range as data; the words are GroupCopy G13 (Rulings 119, 120), one data change away.
                var fields = range.Message.Split(';').Select(part => part.Split('=', 2)).ToDictionary(pair => pair[0], pair => pair[1]);
                string Shown(string key) => Quantity.WithUnit(Quantity.Typed(double.Parse(fields[key], CultureInfo.InvariantCulture)), fields["unit"]);
                throw new ContractError(range.Code, GroupCopy.Text("G13", ("n", fields["point"]), ("min", Shown("min")), ("max", Shown("max"))));
            }
            double scale = axis == GroupValueAxis.Span ? 1000 : PropertiesView.FieldScale[rows.ValueFamily];
            string unit = axis == GroupValueAxis.Span ? "mm" : rows.ValueUnit;
            string n = ids.Length.ToString(CultureInfo.InvariantCulture);
            string word = axis == GroupValueAxis.Span ? "span" : GroupCopy.Axis(curve);
            string value = Quantity.Typed(amount * scale);
            string report = mode == GroupValueMode.SetTo
                ? GroupCopy.Text("G11", ("axis", word), ("n", n), ("value", Quantity.WithUnit(value, unit)))
                : GroupCopy.Text("G12", ("axis", word), ("n", n), ("value", Quantity.WithUnit((amount >= 0 ? "+" : "") + value, unit)));
            return new CommitOutcome.Committed(result.AcceptedId, report);
        }, preserveStatusAfterCommit: true);
    }

    public Task<CommitOutcome> ApplyPointCommandAsync(PointCommand command)
    {
        int removedNumber = command is PointCommand.RemovePoint remove
            ? CurveFor(command.Curve)?.Points.FirstOrDefault(point => point.Id == remove.VertexId)?.Index + 1 ?? 0 : 0;
        double halfSpan = Planform?.HalfSpanMeters ?? 0;
        RefusedPoint = null;
        return RunDirectCommandAsync(() =>
        {
            PointOutcome result;
            try { result = session.ApplyPointCommand(Guid.NewGuid().ToString("D"), command); }
            catch (ContractError) when (command is PointCommand.RemovePoint refused)
            {
                RefusedPoint = new PointRef(refused.Curve, refused.VertexId);   // read after the refusal's Notify
                throw;
            }
            var rows = PropertiesView.Curves[command.Curve];
            string change = Quantity.Typed(result.MaxDeviationMeters * PropertiesView.FieldScale[rows.ValueFamily]) + " " + rows.ValueUnit;
            string where = Quantity.TypedLength(result.AtEta * halfSpan) + " mm from root";
            string name = rows.Name.ToLowerInvariant();   // running text: "trailing edge", as COPY-190/191/200 write it
            string report;
            if (command is PointCommand.AddPoint)
            {
                var curve = Channels.View(session.Snapshot().Source, command.Curve, "accepted", 0);
                int number = curve.Points.First(point => point.Id == result.SelectId).Index + 1;
                report = $"Added {name} point {number} of {result.PointsAfter}. Shape unchanged: largest change {change}. " +
                    $"Points {number - 1} and {number + 1} moved to keep it.";
            }
            else if (command is PointCommand.RemovePoint)
                report = $"Removed {name} point {removedNumber}. Now {result.PointsAfter} points. Largest change {change} at {where}.";
            else if (command is PointCommand.RebuildCurve)
                report = $"Rebuilt the {name} with {result.PointsAfter} points. Largest change {change} at {where}. Ctrl+Z undoes it.";
            else
                report = $"Point change applied. Max deviation {change}.";
            if (!string.IsNullOrWhiteSpace(result.Notice)) report += " " + result.Notice;
            return new CommitOutcome.Committed(result.AcceptedId, report)
            {
                SelectPoint = result.SelectId is { Length: > 0 } ? new PointRef(command.Curve, result.SelectId) : null,
                ClearPointSelection = command is PointCommand.RebuildCurve,
                MaxDeviationText = change
            };
        }, warningOnRefusal: command is PointCommand.AddPoint or PointCommand.RemovePoint or PointCommand.RebuildCurve,
            preserveStatusAfterCommit: command is PointCommand.AddPoint or PointCommand.RemovePoint or PointCommand.RebuildCurve);
    }

    /// <summary>Read-only seven-count preview from the accepted source; one Core event measures the open.</summary>
    public IReadOnlyList<RebuildPreview> PreviewRebuilds(string curve) => session.PreviewRebuilds(curve);

    public Task<CommitOutcome> ApplyChordAsync(string dimension, string text) => RunDirectCommandImmediate(() =>
    {
        var result = session.ApplyChord(Guid.NewGuid().ToString("D"), new(dimension, text));
        var report = result.Report;
        string warning = report.FitAboveLimit
            ? $" — above the limit ({report.FitResidualMeters * 1e6:F2} µm; limit {report.ToleranceMeters * 1e6:F0} µm)."
            : ".";
        return new CommitOutcome.Committed(result.AcceptedId,
            $"{dimension} {report.TypedMeters * 1e3:F2} mm. Fit {report.FitResidualMeters * 1e6:F2} µm{warning} " +
            $"{report.DeviationFromLinearMeters * 1e3:F2} mm from a straight taper. " +
            $"Planform moved {report.PlanformShiftMeters * 1e3:F2} mm.");
    });

    /// <summary>Sets the FoilDSL 4.2 tip tangent mode (<c>Free</c> or <c>Vertical (G1)</c>) on <paramref name="rail"/>.</summary>
    public Task<CommitOutcome> ApplyTipTangentAsync(string rail, bool vertical) => RunDirectCommandImmediate(() =>
    {
        var result = session.SetTipTangent(Guid.NewGuid().ToString("D"), rail, vertical);
        if (!result.Committed)
        {
            string code = result.Code ?? "DSL-LOCK";
            string copy = code == "DSL-LOCK" ? TipCopy.VerticalHandleRequired : (result.Reason ?? Labels.Refusal(code));
            return new CommitOutcome.Refused(code, copy) { LimitMeters = result.LimitMeters };
        }
        string railLabel = rail == "leading" ? "Leading edge" : "Trailing edge";
        string modeLabel = vertical ? TipCopy.TangentVertical : TipCopy.TangentFree;
        return new CommitOutcome.Committed(result.AcceptedId!, $"{railLabel} tip tangent set to {modeLabel}.");
    });

    /// <summary>Sets the exact planform tip radius on <paramref name="rail"/> and maps Core <see cref="TipEditOutcome.LimitMeters"/> onto <see cref="CommitOutcome.Refused"/>.</summary>
    public Task<CommitOutcome> ApplyTipRadiusAsync(string rail, double targetRadiusMeters) => RunDirectCommandImmediate(() =>
    {
        var result = session.SetTipRadius(Guid.NewGuid().ToString("D"), rail, targetRadiusMeters);
        if (!result.Committed)
        {
            string code = result.Code ?? "DSL-TIP-RADIUS-BOUNDS";
            string copy = code == "DSL-TIP-RADIUS-BOUNDS" && result.LimitMeters is { } limit
                ? TipCopy.RadiusOutOfBounds(targetRadiusMeters * 1000.0, limit * 1000.0)
                : code == "DSL-LOCK" ? TipCopy.VerticalHandleRequired
                : (result.Reason ?? Labels.Refusal(code));
            return new CommitOutcome.Refused(code, copy) { LimitMeters = result.LimitMeters };
        }
        string railLabel = rail == "leading" ? "Leading edge" : "Trailing edge";
        string radiusText = Quantity.TypedLength(result.RadiusMeters ?? targetRadiusMeters);
        return new CommitOutcome.Committed(result.AcceptedId!, $"{railLabel} tip radius {radiusText} mm.");
    });

    /// <summary>Sets the FoilDSL 4.2 3D tip closure mode (<c>open</c> or <c>rounded</c>) and optional cap ratio.</summary>
    public Task<CommitOutcome> ApplyTipCapAsync(string tipMode, double? capRatio = null) => RunDirectCommandImmediate(() =>
    {
        var result = session.SetTipCap(Guid.NewGuid().ToString("D"), tipMode, capRatio);
        if (!result.Committed)
        {
            string code = result.Code ?? "DSL-UNIT";
            return new CommitOutcome.Refused(code, result.Reason ?? Labels.Refusal(code)) { LimitMeters = result.LimitMeters };
        }
        string report = string.Equals(tipMode, "rounded", StringComparison.Ordinal)
            ? string.Create(CultureInfo.InvariantCulture, $"{TipCopy.CapLabel} set to {TipCopy.CapRounded} (ratio {(capRatio ?? TipCapMath.DefaultCapRatio):0.00}).")
            : $"{TipCopy.CapLabel} set to {TipCopy.CapFlat}.";
        return new CommitOutcome.Committed(result.AcceptedId!, report);
    });

    /// <summary>
    /// Sets the FoilDSL 4.3 corner radius of <paramref name="rail"/> (0 = sharp): one commit, one undo step. A refusal carries
    /// Core's copy (RTIP2-COPY-04/05/06/08) and, on <c>DSL-TIP-CORNER-BOUNDS</c>, the largest radius that fits as
    /// <see cref="CommitOutcome.Refused.LimitMeters"/>.
    /// </summary>
    public Task<CommitOutcome> ApplyTipCornerRadiusAsync(string rail, double radiusMeters) => RunDirectCommandImmediate(() =>
    {
        var result = session.SetTipCornerRadius(Guid.NewGuid().ToString("D"), rail, radiusMeters);
        if (!result.Committed)
        {
            string code = result.Code ?? TipCornerBoundsCode;
            return new CommitOutcome.Refused(code, result.Reason ?? Labels.Refusal(code)) { LimitMeters = result.LimitMeters };
        }
        string label = rail == "leading" ? TipCopy.LeCornerLabel : TipCopy.TeCornerLabel;
        return new CommitOutcome.Committed(result.AcceptedId!, $"{label} {Quantity.TypedLength(result.RadiusMeters ?? radiusMeters)} mm.");
    });

    /// <summary>Sets the corner shape: <c>sharp</c>, <c>radius</c> (Rounded corners) or <c>round</c> (Round tip). One commit, one undo step.</summary>
    public Task<CommitOutcome> ApplyTipCornerShapeAsync(string shape) => RunDirectCommandImmediate(() =>
    {
        var result = session.SetTipCornerShape(Guid.NewGuid().ToString("D"), shape);
        if (!result.Committed)
        {
            string code = result.Code ?? "DSL-TARGET";
            return new CommitOutcome.Refused(code, result.Reason ?? Labels.Refusal(code)) { LimitMeters = result.LimitMeters };
        }
        string text = shape switch { "sharp" => TipCopy.ShapeSharp, "round" => TipCopy.ShapeRound, _ => TipCopy.ShapeRounded };
        return new CommitOutcome.Committed(result.AcceptedId!, $"{TipCopy.CornerShapeLabel} set to {text}.");
    });

    public const string TipCornerBoundsCode = "DSL-TIP-CORNER-BOUNDS";

    /// <summary>
    /// A plan-view radius drag or nudge run on the accepted revision (spec B1), or null when the radius is not editable here:
    /// Analysis, Round tip, or a 4.2 vertical tip tangent on this edge. The run previews only; the caller commits once with
    /// <see cref="ApplyTipCornerRadiusAsync"/>.
    /// </summary>
    public TipCornerDrag? BeginTipCornerDrag(string rail)
    {
        if (IsAnalysis || AcceptedBytes() is not { } accepted) return null;
        var facts = TipCorners;
        double? max = rail == "leading" ? facts?.LeadingMaxRadiusMeters : facts?.TrailingMaxRadiusMeters;
        try { return TipCornerDrag.Begin(accepted.Source, rail, max); }
        catch (ContractError) { return null; }
    }

    // The accepted bytes UpdateEstimates already read for this revision. Reading them again through session.Snapshot() would
    // record a document.snapshot event each time the pane or the plan asks, after the edit that made the revision.
    private (string Hash, byte[] Source)? acceptedBytes;

    private (string Hash, byte[] Source)? AcceptedBytes() =>
        Inspection is { } inspection && acceptedBytes is { } held && held.Hash == inspection.Authored.Binding.SourceHash ? held : null;

    private (string Hash, Task<TipCornerState?> Facts)? tipCorners;

    /// <summary>
    /// The accepted revision's tip-corner facts (spec B1 rows), or null while they are computed or when there is no foil.
    /// The largest-radius searches cost 35-70 ms (Release), so they run once per accepted revision off the UI thread and the
    /// controller notifies when they land; a drag frame never asks for them.
    /// </summary>
    public TipCornerState? TipCorners => TipCornersTask() is { IsCompletedSuccessfully: true } task ? task.Result : null;

    /// <summary>
    /// Raised on the UI thread when <see cref="TipCorners"/> lands for the current revision. Narrower than <see cref="Changed"/>:
    /// only the views that show the facts refresh, so a late landing re-reads nothing else (no document.snapshot after an edit).
    /// </summary>
    public event Action? TipCornersChanged;

    /// <summary>Completes when <see cref="TipCorners"/> holds the current accepted revision's facts.</summary>
    public Task TipCornersReady => TipCornersTask() ?? Task.CompletedTask;

    private Task<TipCornerState?>? TipCornersTask()
    {
        if (AcceptedBytes() is not { } accepted) return null;
        if (tipCorners is { } cached && cached.Hash == accepted.Hash) return cached.Facts;
        byte[] source = accepted.Source;
        string hash = accepted.Hash;
        var facts = Task.Run(() => TipCornerState.Of(source));
        tipCorners = (hash, facts);
        facts.ContinueWith(_ => OnUiThread(() => { if (tipCorners is { } now && ReferenceEquals(now.Facts, facts) && !disposed) TipCornersChanged?.Invoke(); }),
            CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        return facts;
    }

    /// <summary>
    /// Fast in-memory wing-dimension commit: applies the B-spline algebra directly and dispatches the slow
    /// geometry refresh asynchronously via <see cref="RefreshAcceptedAsync"/>, avoiding UI-thread spin loops (F-21).
    /// </summary>
    private Task<CommitOutcome> RunDirectCommandImmediate(Func<CommitOutcome> action, bool warningOnRefusal = false,
        bool preserveStatusAfterCommit = false)
    {
        if (RefuseAnalysisEdit())
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused("ANA-EDIT-INERT", AnalysisPointRefusal));
        if (Gesture != GestureState.Idle || draft is not null)
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused("DSL-DRAFT-OWNED", "Finish the current change first."));
        if (Inspection?.Geometry.Status != GeometryStatus.Certified)
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused("DSL-NOT-ASSESSED", "This foil couldn't be checked. Nothing changed."));
        try
        {
            var outcome = action();
            if (outcome is CommitOutcome.Refused refused)
            {
                SetStatus(refused.Copy, warningOnRefusal ? ReportKind.Warning : ReportKind.Error);
                Notify();
                return Task.FromResult(outcome);
            }
            Inspection = session.InspectAccepted();
            UpdateEstimates();
            var committed = (CommitOutcome.Committed)outcome;
            Status = committed.Report;
            if (committed.ClearPointSelection) queuedSelection = new Selection.Foil();
            else if (committed.SelectPoint is { } point) queuedSelection = new Selection.Points([point]);
            else if (committed.SelectItem is { } item) queuedSelection = item;
            Notify();
            _ = RefreshAcceptedAsync(preserveStatus: preserveStatusAfterCommit);
            return Task.FromResult(outcome);
        }
        catch (ContractError error)
        {
            string reason = error.Reason ?? Labels.Refusal(error.Code);
            SetStatus(reason, warningOnRefusal ? ReportKind.Warning : ReportKind.Error);
            Notify();
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused(error.Code, reason) { MaxMoveAmount = ReadMaxMoveAmount(reason) });
        }
    }

    public void ReportPointWarning(string copy)
    {
        SetStatus(copy, ReportKind.Warning);
        Notify();
    }

    public void ReportPointInfo(string copy)
    {
        SetStatus(copy, ReportKind.Info);
        Notify();
    }

    private Task<CommitOutcome> RunDirectCommandAsync(Func<CommitOutcome> action, bool warningOnRefusal = false,
        bool preserveStatusAfterCommit = false)
    {
        if (RefuseAnalysisEdit())
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused("ANA-EDIT-INERT", AnalysisPointRefusal));
        if (Gesture != GestureState.Idle || draft is not null)
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused("DSL-DRAFT-OWNED", "Finish the current change first."));
        if (Inspection?.Geometry.Status != GeometryStatus.Certified)
            return Task.FromResult<CommitOutcome>(new CommitOutcome.Refused("DSL-NOT-ASSESSED", "This foil couldn't be checked. Nothing changed."));
        Gesture = GestureState.Busy;
        Notify();
        var completion = CompleteDirectCommandAsync(action, session, stateVersion, warningOnRefusal, preserveStatusAfterCommit);
        pendingDirectCommand = completion;
        return completion;
    }

    private async Task<CommitOutcome> CompleteDirectCommandAsync(Func<CommitOutcome> action, AuthoringSession captured, long version,
        bool warningOnRefusal, bool preserveStatusAfterCommit)
    {
        try
        {
            var outcome = await Task.Run(action);
            if (CommitLandingHold is { } hold) await hold();
            if (!ReferenceEquals(session, captured)) return outcome;
            // The action committed on the pool, so the session moved even when newer state superseded this command (stateVersion
            // moved during the await). Inspection follows it before the finally's Notify, and the accepted sampling restarts for
            // the moved source; the newer state keeps its status and selection.
            Inspection = session.InspectAccepted();
            UpdateEstimates();
            if (stateVersion != version)
            {
                _ = RefreshAcceptedAsync(preserveStatus: true);
                return outcome;
            }
            var committed = (CommitOutcome.Committed)outcome;
            Status = committed.Report;
            if (committed.ClearPointSelection) queuedSelection = new Selection.Foil();
            else if (committed.SelectPoint is { } point) queuedSelection = new Selection.Points([point]);
            else if (committed.SelectItem is { } item) queuedSelection = item;
            Notify();
            _ = RefreshAcceptedAsync(preserveStatus: preserveStatusAfterCommit);
            return outcome;
        }
        catch (ContractError error)
        {
            string reason = error.Reason ?? Labels.Refusal(error.Code);
            SetStatus(reason, warningOnRefusal ? ReportKind.Warning : ReportKind.Error);
            Notify();
            return new CommitOutcome.Refused(error.Code, reason) { MaxMoveAmount = ReadMaxMoveAmount(reason) };
        }
        finally
        {
            Gesture = GestureState.Idle;
            pendingDirectCommand = null;
            Notify();
        }
    }

    private static double? ReadMaxMoveAmount(string reason)
    {
        const string marker = "The most they can move that way is ";
        int start = reason.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return null;
        start += marker.Length;
        int end = start;
        while (end < reason.Length && (char.IsAsciiDigit(reason[end]) || reason[end] == '.')) end++;
        if (end <= start) return null;
        return double.TryParse(reason.AsSpan(start, end - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double amount)
            ? amount : null;
    }

    private async Task CompleteGestureBeforeDocumentActionAsync(GestureEnd reason)
    {
        if (Gesture == GestureState.Busy)
        {
            if (pendingCommit is not null) await pendingCommit;
            else if (pendingDirectCommand is not null) await pendingDirectCommand;
            return;
        }
        if (Gesture != GestureState.Idle) await EndGestureAsync(reason);
    }

    public AcceptedInspection? Inspection { get; private set; }
    public AuthoredProjection? PendingProjection { get; private set; }
    public byte[]? PendingOriginal { get; private set; }
    public byte[]? PendingCandidate { get; private set; }
    public string? NativePath { get; private set; }
    /// <summary>
    /// Where the open document lives (design windows-store-recovery 2.1, 2.7): set at Open from the store's answer, back to Local only after a
    /// successful Save As, never persisted. A OneDriveReadOnly document is never saved over its own path (I-13).
    /// </summary>
    public DocumentOrigin Origin { get; private set; }
    public string? OpenedPath { get; private set; }
    // STATUS-CLOBBER: every write counts, so a background report replaces only the placeholder it wrote, never a newer message.
    public string Status { get => statusSlot.Text; private set => statusSlot.Write(value); }
    private readonly StatusSlot statusSlot = new("Open Example or a .foil / .cfdw file.");

    private void SetStatus(string text, ReportKind kind) => statusSlot.Write(text, kind);

    /// <summary>How the status strip draws <see cref="Status"/>: Info unless the write that set it named Warning or Error.</summary>
    public ReportKind StatusKind => statusSlot.Kind;

    /// <summary>The status write counter: the shell reports <see cref="Status"/> only when this moved (docs/reviews/ui-status-bar.md §2.3).</summary>
    public long StatusVersion => statusSlot.Version;

    /// <summary>Status, kind and version read together (STATUS-CLOBBER across threads).</summary>
    public (string Text, ReportKind Kind, long Version) StatusSnapshot() => statusSlot.Snapshot();

    /// <summary>
    /// STATUS-CLOBBER at the strip: a report shown from outside the controller (a Properties report, a shell message) is
    /// newer than every status written so far, so it counts as a write and a background completion no longer replaces it.
    /// Returns the version it took, so the caller records exactly that one.
    /// </summary>
    public long SupersedeStatus() => statusSlot.Supersede();
    public string Provenance { get; private set; } = "empty";
    public DisplayFrame? Frame { get; private set; }
    public IReadOnlyList<DisplayPoint> Points => Frame?.Points ?? [];
    public SessionDraft? Draft => draft;
    public AuthoredProjection? DraftProjection
    {
        get
        {
            if (draft is null) return null;
            if (draftProjection is null || projectedDraftId != draft.Id || projectedDraftGeneration != draft.Generation)
            {
                try { draftProjection = session.InspectDraft(); }
                catch (ContractError) { draftProjection = null; }
                projectedDraftId = draft.Id;
                projectedDraftGeneration = draft.Generation;
            }
            return draftProjection;
        }
    }
    public bool DraftInputValid => draftInputValid;
    public SectionReport? SectionReport { get; private set; }
    public bool HasRecovery => Inspection is not null && ReadView().Recovery is not null;
    public bool IsDirty
    {
        get
        {
            if (Inspection is null) return uncertainImage is not null || session.IsWinglessDirty();
            // A drag frame stores the session's draft (each gesture update returns it), so a draft other than the saved one is
            // dirty without a session read: the frame's one accepted-state read stays its broadcast's (track Q).
            if (Gesture == GestureState.Dragging && draft is { } moving && (savedDraftId != moving.Id || savedDraftGeneration != moving.Generation))
                return true;
            var view = ReadView();
            if (uncertainImage is not null || !draftInputValid) return true;
            return view.Draft is { } active
                ? savedDraftId != active.Id || savedDraftGeneration != active.Generation || savedAcceptedId != view.AcceptedId || savedCfdRecords != cfdRecords || view.ImageDirty
                : view.Dirty;
        }
    }
    public bool SaveUncertain => uncertainImage is not null;
    public string? UncertainPath => uncertainPath;
    public string AcceptedSource => Inspection is null ? "" : Encoding.UTF8.GetString(ReadView().Source);

    /// <summary>Appends an export event to the open session's ring (the dialog's sink; the CLI records on its own session).</summary>
    public void RecordExport(ExportTelemetry entry) => session.RecordExport(entry);

    /// <summary>The Windows default save folder, named "CFD Workbench" (Ruling 146 (3)). Null when it cannot be created: the picker then uses its own default.</summary>
    public static string? EnsureDefaultSaveFolder()
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "CFD Workbench");
            Directory.CreateDirectory(folder); // no-op when the folder exists
            return folder;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>
    /// What Export reads (Export design D3): the accepted revision's source, its geometry status and its stations, never an open
    /// draft; null with no foil open. The default station is the selected one, else Root.
    /// </summary>
    public ExportSource? ExportSnapshot()
    {
        if (Inspection is not { } inspection) return null;
        var view = session.Snapshot();
        var stations = new List<ExportStation>();
        for (int index = 0; index < inspection.Authored.Assignments.Count; index++)
        {
            var frame = Placement.Frame(view.Source, inspection.Authored.Assignments[index].Eta);
            stations.Add(new(SectionPoints.StationName(inspection.Authored, index), frame.ChordMeters * 1000, frame.ThicknessRatio * 100));
        }
        // A read-only OneDrive document starts the panel where Save As starts for it (Ruling 259), not in the folder a save would refuse.
        string? folder = NativePath is null ? null : Origin == DocumentOrigin.OneDriveReadOnly ? EnsureDefaultSaveFolder() : Path.GetDirectoryName(NativePath);
        return new(view.Source, inspection.Authored.Name ?? "foil", session.RevisionOf(view.AcceptedId).Ordinal, inspection.Geometry.Status,
            Draft is not null || Section is not null, IsAnalysis, stations, Selection is Selection.Station station ? station.Index : 0, folder);
    }
    public string RecoverySource
    {
        get
        {
            var recovery = session.Snapshot().Recovery;
            return recovery is null ? "" : Encoding.UTF8.GetString(recovery.Utf8Base64Chunks
                .SelectMany(Convert.FromBase64String).ToArray());
        }
    }
    public IReadOnlyList<SessionEvent> LocalEvents => session.ReadLocalEvents();

    public async Task OpenExampleAsync() => await OpenFoilAsync(CfdWorkbench.Cli.Cli.ExampleBytes(), "Embedded Example");

    /// <param name="ask">Asks the person about paid work that began while the file loaded.</param>
    public async Task<OpenOutcome> NewFoilAsync(CancellationToken cancellation = default, Func<Task<bool>>? ask = null)
    {
        var before = CouncilRuns;
        await CompleteGestureBeforeDocumentActionAsync(GestureEnd.New);
        long requestGen = Interlocked.Increment(ref openRequestGeneration);
        if (cancellation.IsCancellationRequested)
            return new OpenOutcome.Cancelled();

        byte[] bytes;
        try
        {
            bytes = await Task.Run(FoilSource.NewDefault, cancellation);
        }
        catch (OperationCanceledException)
        {
            return new OpenOutcome.Cancelled();
        }
        catch (Exception ex)
        {
            return new OpenOutcome.Failed(OpenFailure.Classify(ex, ""));
        }

        if (!await MayStillReplaceAsync(before, ask)) return new OpenOutcome.Cancelled();
        return CommitPreparedFoil(requestGen, bytes, null, cancellation);
    }

    private readonly Func<string, bool>? fileExistsProbe;

    /// <param name="ask">Asks the person about paid work that began while the file loaded.</param>
    public async Task<OpenOutcome> OpenAsync(string path, CancellationToken cancellation = default, Func<Task<bool>>? ask = null)
    {
        var before = CouncilRuns;
        await CompleteGestureBeforeDocumentActionAsync(GestureEnd.Open);
        long requestGen = Interlocked.Increment(ref openRequestGeneration);

        if (cancellation.IsCancellationRequested)
            return new OpenOutcome.Cancelled();

        bool isNative = NativeProject.IsProjectPath(path);
        bool isFoil = path.EndsWith(".foil", StringComparison.OrdinalIgnoreCase);

        if (!isNative && !isFoil)
            return new OpenOutcome.Failed(new OpenFailure.NotRecognised("DOC-TYPE", path));

        byte[] bytes;
        ReadResult? nativeRead = null;
        try
        {
            if (isFoil)
            {
                bytes = await Task.Run(() => CfdWorkbench.Cli.Cli.ReadFoilBoundedAsync(path, cancellation), cancellation);
            }
            else
            {
                nativeRead = await Task.Run(() => store.ReadAsync(path, cancellation), cancellation);
                bytes = nativeRead.Image;
            }
        }
        catch (OperationCanceledException)
        {
            return new OpenOutcome.Cancelled();
        }
        catch (Exception) when (disposed)
        {
            // The store was closed under the read (DOC-CLOSED): Dispose superseded this open; it did not fail.
            return new OpenOutcome.Superseded();
        }
        catch (Exception ex)
        {
            // Classification may probe a refused DOC-CONFLICT path. Keep that disk access off the dispatcher too.
            return new OpenOutcome.Failed(await Task.Run(() => OpenFailure.Classify(ex, path, fileExistsProbe)));
        }

        if (cancellation.IsCancellationRequested)
            return new OpenOutcome.Cancelled();

        if (requestGen != Volatile.Read(ref openRequestGeneration))
            return new OpenOutcome.Superseded();

        if (isFoil)
        {
            if (!await MayStillReplaceAsync(before, ask)) return new OpenOutcome.Cancelled();
            return CommitPreparedFoil(requestGen, bytes, path, cancellation);
        }

        var preparedSession = new AuthoringSession();
        try
        {
            preparedSession.Reopen(bytes);
        }
        catch (OperationCanceledException)
        {
            preparedSession.Dispose();
            return new OpenOutcome.Cancelled();
        }
        catch (Exception ex)
        {
            preparedSession.Dispose();
            return new OpenOutcome.Failed(OpenFailure.Classify(ex, path));
        }

        if (!await MayStillReplaceAsync(before, ask) || cancellation.IsCancellationRequested)
        {
            preparedSession.Dispose();
            return new OpenOutcome.Cancelled();
        }

        if (requestGen != Volatile.Read(ref openRequestGeneration))
        {
            preparedSession.Dispose();
            return new OpenOutcome.Superseded();
        }

        if (!Adopt(preparedSession))
            return new OpenOutcome.Superseded();
        expectedDiskSha = nativeRead?.DiskSha256;
        NativePath = path;
        Origin = nativeRead?.Origin ?? DocumentOrigin.Local;
        OpenedPath = path;
        UpdateEstimates();

        if (preparedSession.CurrentAcceptedId is not null)
            _ = RefreshAcceptedAsync(CancellationToken.None);

        Status = HasRecovery
            ? "Accepted project reopened. A separate recovery draft is available."
            : "Accepted project reopened.";
        RecordAudit("project", "open", "opened", $"Opened project '{Path.GetFileName(path)}'.", persistInProjectSession: false);
        Notify();
        if (preparedSession.CurrentAcceptedId is not null)
            _ = ReportAbsentRunsAsync();

        return new OpenOutcome.Opened(path);
    }

    private OpenOutcome CommitPreparedFoil(long requestGen, byte[] bytes, string? openedPath, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested)
            return new OpenOutcome.Cancelled();

        if (requestGen != Volatile.Read(ref openRequestGeneration))
            return new OpenOutcome.Superseded();

        var preparedSession = new AuthoringSession();
        try
        {
            var parsed = FoilSource.Parse(bytes);
            if (!parsed.IsParsed)
            {
                preparedSession.Dispose();
                string code = parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-SYNTAX";
                ClearPendingImport();
                PendingOriginal = bytes.ToArray();
                PendingProjection = parsed.Authored();
                SetStatus(Labels.Refusal(code), ReportKind.Error);
                Provenance = Inspection is null ? "unavailable geometry" : "accepted — import refused";
                Notify();
                return new OpenOutcome.Refused(code, bytes);
            }

            var candidate = FoilSource.MaterializeIds(parsed);
            if (!candidate.AsSpan().SequenceEqual(bytes))
            {
                preparedSession.Dispose();
                ClearPendingImport();
                PendingOriginal = bytes.ToArray();
                PendingCandidate = candidate;
                PendingProjection = parsed.Authored();
                Status = "Source has no explicit control IDs. Compare the retained original with the candidate, then accept IDs.";
                Provenance = Inspection is null ? "ID candidate — not accepted" : "accepted — ID candidate pending";
                Notify();
                return new OpenOutcome.NeedsIds(candidate, bytes);
            }

            var assessment = Geometry.Assess(parsed);
            if (assessment.Status != GeometryStatus.Certified)
            {
                preparedSession.Dispose();
                ClearPendingImport();
                PendingOriginal = bytes.ToArray();
                PendingProjection = parsed.Authored();
                SetStatus(Labels.Refusal(assessment.Code), ReportKind.Error);
                Provenance = Inspection is null ? "unavailable geometry" : "accepted — import refused";
                Notify();
                return new OpenOutcome.Refused(assessment.Code, bytes);
            }

            preparedSession.Open(bytes, Guid.NewGuid().ToString("D"), false);
        }
        catch (OperationCanceledException)
        {
            preparedSession.Dispose();
            return new OpenOutcome.Cancelled();
        }
        catch (Exception ex)
        {
            preparedSession.Dispose();
            return new OpenOutcome.Failed(OpenFailure.Classify(ex, openedPath ?? ""));
        }

        if (cancellation.IsCancellationRequested)
        {
            preparedSession.Dispose();
            return new OpenOutcome.Cancelled();
        }

        if (requestGen != Volatile.Read(ref openRequestGeneration))
        {
            preparedSession.Dispose();
            return new OpenOutcome.Superseded();
        }

        if (!Adopt(preparedSession))
            return new OpenOutcome.Superseded();
        if (openedPath is not null)
            OpenedPath = openedPath;
        UpdateEstimates();
        _ = RefreshAcceptedAsync(CancellationToken.None);
        Status = openedPath is null ? "New foil." : "Opened.";
        Notify();
        return new OpenOutcome.Opened(openedPath ?? "");
    }

    public async Task OpenPathAsync(string path, CancellationToken cancellation = default)
    {
        var outcome = await OpenAsync(path, cancellation);
        if (outcome is OpenOutcome.Failed failed)
            throw new ContractError(failed.Failure.Code);
    }

    public Task OpenFoilAsync(byte[] bytes, string label, CancellationToken cancellation = default) => OpenFoilAsync(bytes, label, () => new AuthoringSession(), cancellation);

    /// <summary>The first wing of the open project, which keeps its identity, its conversation and its file.</summary>
    public async Task OpenFirstWingAsync(byte[] bytes, string label, CancellationToken cancellation = default)
    {
        var (path, origin, disk, notKept) = (NativePath, Origin, expectedDiskSha, CouncilRunNotKept);
        await OpenFoilAsync(bytes, label, session.ForFirstWing, cancellation);
        CouncilRunNotKept |= notKept;
        if (path is not null && Inspection is not null) (NativePath, Origin, expectedDiskSha, OpenedPath) = (path, origin, disk, path);
        Notify();
    }

    private async Task OpenFoilAsync(byte[] bytes, string label, Func<AuthoringSession> begin, CancellationToken cancellation)
    {
        var parsed = FoilSource.Parse(bytes);
        if (!parsed.IsParsed)
        {
            ClearPendingImport();
            PendingOriginal = bytes.ToArray();
            PendingProjection = parsed.Authored();
            Status = parsed.Diagnostics.FirstOrDefault() is { } diagnostic
                ? $"{Labels.Refusal(diagnostic.Code)} {diagnostic.Reason} {diagnostic.Recovery}"
                : "Source rejected. Accepted geometry is unavailable.";
            Provenance = Inspection is null ? "invalid source" : "accepted — import refused";
            Notify();
            return;
        }
        var candidate = FoilSource.MaterializeIds(parsed);
        if (!candidate.AsSpan().SequenceEqual(bytes))
        {
            ClearPendingImport();
            PendingOriginal = bytes.ToArray();
            PendingCandidate = candidate;
            PendingProjection = parsed.Authored();
            Status = "Source has no explicit control IDs. Compare the retained original with the candidate, then accept IDs.";
            Provenance = Inspection is null ? "ID candidate — not accepted" : "accepted — ID candidate pending";
            Notify();
            return;
        }
        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified)
        {
            ClearPendingImport();
            PendingOriginal = bytes.ToArray();
            PendingProjection = parsed.Authored();
            Status = $"{assessment.Status}: {assessment.Reason} Original source retained read-only.";
            Provenance = Inspection is null ? "unavailable geometry" : "accepted — import refused";
            Notify();
            return;
        }
        var next = begin();
        try { next.Open(bytes, Guid.NewGuid().ToString("D"), false); }
        catch { next.Dispose(); throw; }
        if (!Adopt(next)) return;
        OpenedPath = label;
        UpdateEstimates();
        await RefreshAcceptedAsync(cancellation);
    }

    public async Task AcceptCandidateAsync(CancellationToken cancellation = default)
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        if (PendingOriginal is null || PendingCandidate is null) throw new ContractError("DSL-IDS-REQUIRED");
        var next = new AuthoringSession();
        try { next.Open(PendingOriginal, Guid.NewGuid().ToString("D"), true); }
        catch { next.Dispose(); throw; }
        if (!Adopt(next)) return;
        await RefreshAcceptedAsync(cancellation);
    }

    public ScopeImpact DescribeScope(int assignmentIndex, SectionScope scope)
    {
        if (Inspection is null) throw new ContractError("DOC-EMPTY");
        if ((uint)assignmentIndex >= (uint)Inspection.Authored.Assignments.Count) throw new ContractError("DSL-PROFILE-TARGET");
        string profile = Inspection.Authored.Assignments[assignmentIndex].ProfileName;
        return session.DescribeScope(profile, assignmentIndex, scope);
    }

    public ProfileView SectionView(int assignmentIndex)
    {
        // The cache fields are UI-thread state; every reader is a UI-thread view (docs/proof/track-z2-section-views §1.3, §2).
        if (Environment.CurrentManagedThreadId != memoThread)
            throw new InvalidOperationException($"the section cache was touched on thread {Environment.CurrentManagedThreadId}, not the UI thread {memoThread}");
        var key = SectionKeyOf(assignmentIndex);
        if (sectionViews.TryGetValue(assignmentIndex, out var cached) && cached.Key == key) return cached.View;
        SectionKeyRead?.Invoke();
        var view = BuildSection(assignmentIndex);
        // A commit between the key read and the build moved the session: the view is returned and not kept, so a stored view
        // always matches its key.
        if (session.CurrentAcceptedId == key.AcceptedId) sectionViews[assignmentIndex] = (key, view);
        return view;
    }

    /// <summary>
    /// The inputs <see cref="AuthoringSession.ProfileAt"/> reads (docs/proof/track-z2-section-views §1.2): the session and its
    /// current accepted id, which names the live accepted source (Ruling 305; Inspection's id and hash lag a pool commit), and the
    /// section draft of that station with its generation.
    /// </summary>
    private readonly record struct SectionKey(AuthoringSession Session, string? AcceptedId, string? DraftId, long DraftGeneration);

    private SectionKey SectionKeyOf(int assignmentIndex) => draft is { Profile: not null } active && active.Assignment == assignmentIndex
        ? new(session, session.CurrentAcceptedId, active.Id, active.Generation)
        : new(session, session.CurrentAcceptedId, null, 0);

    /// <summary>Test seam: called with the station and key of each section built, so a check counts builds per key.</summary>
    internal Action<string>? SectionBuilt { get; set; }

    /// <summary>Test seam: called between the section cache's key read and its build, so a check can commit in that gap.</summary>
    internal Action? SectionKeyRead { get; set; }

    /// <summary>Builds one station's section view from the session, every call.</summary>
    internal ProfileView BuildSection(int assignmentIndex)
    {
        SectionBuilt?.Invoke(assignmentIndex.ToString(CultureInfo.InvariantCulture) + "@" + SectionKeyOf(assignmentIndex));
        return session.ProfileAt(assignmentIndex);
    }

    public void InvalidateDraftInput(string? reason = null)
    {
        if (RefuseAnalysisEdit()) return;
        if (draft is null) return;
        CancelSampling();
        draftInputValid = false;
        currentAssessment = null;
        SectionReport = null;
        Frame = acceptedFrame;
        Provenance = "draft — invalid numeric input";
        Status = reason ?? "Enter a finite numeric aft position. Preview and Save are blocked until corrected.";
        Notify();
    }

    public async Task PreviewAsync(CancellationToken cancellation = default)
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        if (draft is null) throw new ContractError("DSL-DRAFT-OWNED");
        if (!draftInputValid) throw new ContractError("DSL-INVALID-NUMERIC");
        CancelSampling();
        long version = stateVersion;
        var capture = draft;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        activeSampling = linked;
        SectionReport = null;
        Status = $"{SectionDraftPrefix()}Assessing draft geometry…";
        Notify();
        try
        {
            var assessment = await Task.Run(() => session.Validate(capture.Id, capture.Generation, linked.Token), linked.Token);
            if (version != stateVersion || draft?.Id != capture.Id || draft.Generation != capture.Generation) return;
            Remember(assessment);
            if (assessment.Status != GeometryStatus.Certified || assessment.Certificate is null)
            {
                Frame = acceptedFrame;
                Provenance = "draft — unavailable geometry";
                Status = DraftUnavailableStatus(assessment);
                Notify();
                return;
            }
            double eta = interiorEta;
            var frame = await Task.Run(() => Sample(assessment.Certificate, assessment.Key!.SourceHash, "preview", eta, linked.Token), linked.Token);
            if (version != stateVersion || draft?.Id != capture.Id || draft.Generation != capture.Generation) return;
            Frame = frame;
            Provenance = "preview";
            Status = $"{SectionDraftPrefix()}Preview of {capture.Rail} {capture.VertexId}; 15 measured display points in {frame.ElapsedMilliseconds:F0} ms. Segment interpolation error is Not assessed.";
            Notify();
        }
        catch (OperationCanceledException) { }
        catch (ContractError error) when (error.Code == "GEOMETRY-CANCELLED") { }
        finally { if (ReferenceEquals(activeSampling, linked)) activeSampling = null; }
    }

    public void Apply()
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        // A resumed rail recovery has a draft but no latched preview: ResumeRecovery samples the
        // accepted frame, and that refresh can finish the version check inside PreviewAsync before
        // Remember runs. Certify the open draft here, then commit it.
        if (draft is not null && draftInputValid &&
            (currentAssessment is null || currentAssessment.Status != GeometryStatus.Certified || Frame?.Provenance != "preview"))
            AssessDraftNow();
        if (draft is null || !draftInputValid || currentAssessment is null || currentAssessment.Status != GeometryStatus.Certified || Frame?.Provenance != "preview")
            throw new ContractError("DSL-NOT-ASSESSED");
        CancelSampling();
        session.Apply(Guid.NewGuid().ToString("D"), currentAssessment);
        draft = null;
        draftInputValid = true;
        currentAssessment = null;
        SectionReport = null;
        Inspection = session.InspectAccepted();
        acceptedFrame = Frame with { Provenance = "accepted", SourceHash = Inspection.Authored.Binding.SourceHash };
        Frame = acceptedFrame;
        Provenance = "accepted";
        Status = "Draft applied as one accepted source revision. Save to persist it.";
        UpdateEstimates();
        Notify();
    }

    public void Cancel()
    {
        if (RefuseAnalysisEdit()) return;
        if (draft is null) return;
        CancelSampling();
        session.Cancel(draft.Id);
        draft = null;
        draftInputValid = true;
        currentAssessment = null;
        SectionReport = null;
        Frame = acceptedFrame;
        Provenance = "accepted";
        Status = "Draft cancelled. Accepted source and history are unchanged.";
        Notify();
        if (Frame is null) _ = RefreshAcceptedAsync();
    }

    public void Undo()
    {
        if (RefuseAnalysisEdit()) return;
        if (Section is not null) { _ = UndoSectionStepAsync(); return; }
        if (Gesture != GestureState.Idle || draft is not null) throw new ContractError("DSL-DRAFT-OWNED");
        CancelSampling();
        session.Undo(Guid.NewGuid().ToString("D"));
        Inspection = session.InspectAccepted();
        UpdateEstimates();
        Frame = acceptedFrame = null;
        Provenance = "accepted";
        flyout = null;
        Status = "Undo selected the preceding accepted source revision.";
        Notify();
        _ = RefreshAcceptedAsync(preserveStatus: true);
    }

    public void Redo()
    {
        if (RefuseAnalysisEdit()) return;
        if (Section is not null) { _ = RedoSectionStepAsync(); return; }
        if (Gesture != GestureState.Idle || draft is not null) throw new ContractError("DSL-DRAFT-OWNED");
        CancelSampling();
        session.Redo(Guid.NewGuid().ToString("D"));
        Inspection = session.InspectAccepted();
        UpdateEstimates();
        Frame = acceptedFrame = null;
        Provenance = "accepted";
        flyout = null;
        Status = "Redo selected the next accepted source revision.";
        Notify();
        _ = RefreshAcceptedAsync(preserveStatus: true);
    }

    public async Task<SaveResult> SaveAsync(string path, CancellationToken cancellation = default)
    {
        await CompleteGestureBeforeDocumentActionAsync(GestureEnd.Save);
        if (Section is not null)
        {
            Status = "Finish or Cancel the section before saving.";
            Notify();
            throw new ContractError("DSL-DRAFT-OWNED");
        }
        if (!NativeProject.IsProjectPath(path)) throw new ContractError("DOC-TYPE");
        if (!draftInputValid) throw new ContractError("DSL-INVALID-NUMERIC");
        if (uncertainImage is not null) throw new ContractError("DOC-SAVE-UNCERTAIN");
        if (Interlocked.CompareExchange(ref saving, 1, 0) != 0) throw new ContractError("DOC-SAVE-PENDING");
        try
        {
            if (Origin == DocumentOrigin.OneDriveReadOnly && string.Equals(path, NativePath, StringComparison.OrdinalIgnoreCase))
            {
                // I-13 (defence in depth: the window refuses first, with the OneDrive dialog): no store call over the OneDrive file.
                SetStatus(Labels.SaveRefusal("DOC-UNSUPPORTED-PERSISTENCE"), ReportKind.Warning);
                Notify();
                return new SaveResult("DOC-UNSUPPORTED-PERSISTENCE", null, false, false);
            }
            var capturedSession = session;
            var capturedStore = store;
            SessionView? capturedView = null;
            if (capturedSession.CurrentAcceptedId is not null)
            {
                if (capturedSession.Snapshot().Draft is not null) capturedSession.CaptureRecovery();
                capturedView = capturedSession.Snapshot();
            }
            else if (!capturedSession.HasStudioSession)
            {
                throw new ContractError("DOC-EMPTY");
            }
            byte[] image = capturedSession.SaveImage();
            int capturedCfdRecords = cfdRecords;
            var result = await capturedStore.SaveAsync(path, new SaveRequest(image, path == NativePath ? expectedDiskSha : null,
                Guid.NewGuid().ToString("D")), cancellation);
            if (!ReferenceEquals(session, capturedSession)) return result;
            string hash = Identity.Sha256(image);
            if (result.Code == "OK" && result.PublicationKnown && result.DurabilityConfirmed && result.PublishedSha256 == hash)
            {
                capturedSession.AcknowledgeSaved(image);
                NativePath = path;
                Origin = DocumentOrigin.Local; // a successful Save As to a local folder makes the document an ordinary local one
                expectedDiskSha = hash;
                if (capturedView is { } view) MarkSavedDraft(view);
                else { savedDraftId = null; savedDraftGeneration = 0; savedAcceptedId = null; }
                savedCfdRecords = capturedCfdRecords;
                Status = "Saved and durability confirmed.";
                RecordAudit("project", "save", "saved", $"Saved project '{Path.GetFileName(path)}'.", persistInProjectSession: false);
            }
            else
            {
                if (result.Code == "DOC-SAVE-UNCERTAIN" || result.PublicationKnown && !result.DurabilityConfirmed)
                {
                    uncertainImage = image;
                    uncertainPath = path;
                    uncertainDraftId = capturedView?.Draft?.Id;
                    uncertainDraftGeneration = capturedView?.Draft?.Generation ?? 0;
                    uncertainAcceptedId = capturedView?.AcceptedId;
                    uncertainCfdRecords = capturedCfdRecords;
                }
                SetStatus(uncertainImage is null ? Labels.SaveRefusal(result.Code, path, result.UnsupportedReason)
                    : Labels.SaveUncertain, // COPY-421
                    MainWindow.SaveFailureKind(result.Code));
                RecordAudit("project", "save", "failed", $"Save failed for '{Path.GetFileName(path)}' ({result.Code}).", errorCode: result.Code, persistInProjectSession: false);
            }
            Notify();
            return result;
        }
        finally { Volatile.Write(ref saving, 0); }
    }

    /// <summary>Clear unfinished save beside <paramref name="path"/> (Ruling 259): a pass-through to the store. The document stays dirty and its expected-disk hash is untouched.</summary>
    public Task<ClearResult> ClearUnfinishedSaveAsync(string path, CancellationToken cancellation = default) =>
        store.ClearUnfinishedSaveAsync(path, cancellation);

    public async Task<bool> ResolveUncertainSaveAsync(CancellationToken cancellation = default)
    {
        if (uncertainImage is null || uncertainPath is null) throw new ContractError("DOC-SAVE-UNCERTAIN");
        if (Interlocked.CompareExchange(ref saving, 1, 0) != 0) throw new ContractError("DOC-SAVE-PENDING");
        try
        {
        var capturedSession = session;
        var capturedStore = store;
        var capturedImage = uncertainImage;
        var capturedPath = uncertainPath;
        ReadResult read;
        try { read = await capturedStore.ReadAsync(capturedPath, cancellation); }
        catch (ContractError error)
        {
            if (!ReferenceEquals(session, capturedSession)) return false;
            Status = Labels.ReadBackFailed(error.Code);
            Notify();
            return false;
        }
        if (!ReferenceEquals(session, capturedSession)) return false;
        if (read.DiskSha256 != Identity.Sha256(capturedImage))
        {
            Status = Labels.DiskChangedAfterSave;
            Notify();
            return false;
        }
        var retry = await capturedStore.SaveAsync(capturedPath,
            new SaveRequest(capturedImage, read.DiskSha256, Guid.NewGuid().ToString("D")), cancellation);
        if (!ReferenceEquals(session, capturedSession)) return false;
        if (retry.Code != "OK" || !retry.PublicationKnown || !retry.DurabilityConfirmed ||
            retry.PublishedSha256 != read.DiskSha256)
        {
            Status = Labels.RetryNotConfirmed(retry.Code);
            Notify();
            return false;
        }
        capturedSession.AcknowledgeSaved(capturedImage);
        NativePath = capturedPath;
        expectedDiskSha = retry.PublishedSha256;
        savedDraftId = uncertainDraftId;
        savedDraftGeneration = uncertainDraftGeneration;
        savedAcceptedId = uncertainAcceptedId;
        savedCfdRecords = uncertainCfdRecords;
        uncertainImage = null;
        uncertainPath = null;
        uncertainDraftId = uncertainAcceptedId = null;
        Status = "Matching disk image was published again and durability confirmed; save acknowledged.";
        Notify();
        return true;
        }
        finally { Volatile.Write(ref saving, 0); }
    }

    public void ResumeRecovery()
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        session.ResumeRecovery();
        draft = session.Snapshot().Draft;
        draftInputValid = true;
        MarkSavedDraft(session.Snapshot());
        if (session.CurrentSectionDraft() is { } sectionView)
        {
            sectionBeforeChecking = null;
            Section = new SectionMode(sectionView, session.Snapshot().Source, EntryOrigin.Recovery);
            interiorEta = Inspection!.Authored.Assignments[sectionView.Assignment].Eta;
            Frame = acceptedFrame;
            Provenance = "recovery section — accepted geometry shown";
            Status = "Section recovery resumed. Inner undo starts here.";
            var first = SectionCurve(SurfaceSide.Upper)!.Points[0];
            Select(new Selection.Points([new PointRef("upper", first.Id, sectionView.Profile)]));
            NotifySection();
            return;
        }
        interiorEta = Inspection?.Authored.Rails.Single(r => r.Name == draft!.Rail).Controls
            .Single(c => c.Id == draft!.VertexId).Eta ?? .5;
        Frame = acceptedFrame = null;
        Status = $"Recovery draft resumed separately at η {interiorEta:G3}; Preview to assess it.";
        Provenance = "recovery draft — accepted sampling";
        Notify();
        _ = RefreshAcceptedAsync();
    }

    public void DiscardRecovery()
    {
        if (RefuseAnalysisEdit()) throw new ContractError("ANA-EDIT-INERT", AnalysisPointRefusal);
        session.DiscardRecovery();
        Status = "Recovery draft discarded. Accepted project retained.";
        Notify();
    }

    /// <summary>Closes the open foil or wingless Studio project and returns the controller to the empty Start state (F-19, seam #82).</summary>
    public void CloseFoil()
    {
        if (disposed || !HasOpenProject) return;
        CancelCfdRuns();
        foreach (var work in Assistant.Service.PaidWorkInProgress) work.Stop();
        savedCfdRecords = cfdRecords;
        bool hadSection = Section is not null;
        CancelSectionAssessment();
        ClearReplacePreview();
        Section = null;
        sectionBeforeChecking = null;
        SectionRefitRefusal = null;
        SectionMatchRefusal = null;
        CancelSampling();
        CancelAnalysis();
        analysisCancellation = null;
        store.Dispose();
        session.Dispose();
        session = new AuthoringSession();
        CouncilRunNotKept = false;
        analysisService = new AnalysisService(session, analysisMethod, analysisBarrier, time);
        SyncProjectWaterFromSession(force: true);
        isSweeps = false;
        isSetup = false;
        isRun = false;
        isResults = false;
        isNotebook = false;
        ActiveCandidateDraft = null;
        LatestLiveGpuFrame = null;
        Inspection = null;
        try { Setup.BindSession(session); }
        catch (ContractError err) when (err.Code == "DOC-EMPTY") { }
        Sweeps.BindSession(session);
        Sweeps.SetDisplayUnits(analysisUnits);
        analysisProjectionKey = null;
        analysisView = null;
        LayerSet = [];
        areaMode = ShellMode.Workspace;
        returnToCadMode = ShellMode.Workspace;
        store = storeFactory(session);
        ClearPendingImport();
        NativePath = null;
        Origin = DocumentOrigin.Local;
        OpenedPath = null;
        expectedDiskSha = null;
        uncertainImage = null;
        uncertainPath = null;
        uncertainDraftId = uncertainAcceptedId = null;
        savedDraftId = savedAcceptedId = null;
        interiorEta = .5;
        acceptedFrame = null;
        Frame = null;
        Surface = null;
        SurfaceNote = null;
        surfaceKey = null;
        camera3d = null;
        elevationCameras.Clear();
        draft = null;
        Gesture = GestureState.Idle;
        gesturePoint = null;
        gestureOrigin = null;
        pendingGestureTarget = null;
        draftInputValid = true;
        currentAssessment = null;
        SectionReport = null;
        sectionViews.Clear();
        replaceNames.Clear();
        Estimates = null;
        flyout = null;
        var prevSelection = Selection;
        Selection = new Selection.None();
        Provenance = "empty";
        Status = "Closed foil.";
        if (hadSection) RaiseSectionChanged();
        if (!Equals(prevSelection, Selection)) RaiseSelectionChanged();
        Notify();
    }

    private async Task RefreshAcceptedAsync(CancellationToken cancellation = default, bool preserveStatus = false)
    {
        CancelSampling();
        var inspected = session.InspectAccepted();
        Inspection = inspected;
        if (Frame?.SourceHash != inspected.Authored.Binding.SourceHash || Frame?.InteriorEta != interiorEta)
            Frame = acceptedFrame = null;
        double eta = interiorEta;
        long version = stateVersion;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        activeSampling = linked;
        Provenance = draft is null ? "accepted — sampling" : "draft — accepted sampling";
        long placeholder = preserveStatus ? statusSlot.Version :
            statusSlot.Write($"{SectionDraftPrefix()}Sampling accepted geometry at η {eta:G3}…");
        Notify();
        try
        {
            if (inspected.Geometry.Certificate is null)
            {
                Frame = null;
                Status = $"{SectionDraftPrefix()}{inspected.Geometry.Status}: {inspected.Geometry.Reason}";
                Notify();
                return;
            }
            var frame = await Task.Run(() => Sample(inspected.Geometry.Certificate, inspected.Authored.Binding.SourceHash,
                "accepted", eta, linked.Token), linked.Token);
            if (AcceptedSamplingHold is { } hold) await hold();
            if (version != stateVersion || Inspection?.Authored.Binding.SourceHash != frame.SourceHash || interiorEta != frame.InteriorEta) return;
            Frame = acceptedFrame = frame;
            Provenance = draft is null ? "accepted" : "draft — accepted geometry shown";
            // A message written since the placeholder (a lock refusal, an open's recovery notice, a report the strip shows)
            // is newer than this report; the compare and the write are one step on any thread (StatusSlot).
            if (!preserveStatus)
                statusSlot.TryReplace(placeholder,
                    $"{SectionDraftPrefix()}Accepted η {eta:G3} slice; 15 measured display points in {frame.ElapsedMilliseconds:F0} ms. Segment interpolation error is Not assessed.");
            NotifyLanding();
        }
        catch (OperationCanceledException) { }
        catch (ContractError error) when (error.Code == "GEOMETRY-CANCELLED") { }
        catch (ContractError error) { Status = Labels.DrawFailed(DraftStationName(), error.Code); NotifyLanding(); }
        finally { if (ReferenceEquals(activeSampling, linked)) activeSampling = null; }
    }

    // A sampling that lands during a gesture raised a second full broadcast inside the gesture's frame
    // (TIMER-BROADCAST-INSIDE-A-GESTURE-FRAME, Ruling 303, as Ruling 296 for the surface timer). Then its state waits for
    // the next frame's Notify, or for the gesture's end: an end that raises no Notify of its own gets one posted.
    private void NotifyLanding()
    {
        if (Gesture is GestureState.Idle or GestureState.Busy) Notify();
        else landingDeferred = true;
    }

    private bool landingDeferred;

    // Ruling 307 (track AC): a landed step or a moved cursor writes its Checking state in the landing turn and publishes it
    // in a later dispatcher job, so the landing turn runs no shell refresh for it. Background is below Input, so input and
    // the landing's layout and render run first. The job reads the state when it runs. Any Notify before it publishes
    // that state and clears the flag, so the job is dropped: the assessment landed first, or a newer step's job ran.
    private void PostCheckingBroadcast()
    {
        checkingDeferred = true;
        CheckingPosted++;
        Dispatcher.UIThread.Post(() =>
        {
            if (!checkingDeferred || disposed) { CheckingDropped++; return; }
            CheckingRan++;
            Notify();
        }, DispatcherPriority.Background);
    }

    private bool checkingDeferred;

    /// <summary>Deferred Checking broadcasts (Ruling 307): posted, run, and dropped because a Notify had published the state.</summary>
    internal int CheckingPosted { get; private set; }

    internal int CheckingRan { get; private set; }

    internal int CheckingDropped { get; private set; }

    /// <summary>Test seam: awaited after the accepted sampling, before it lands, so a check can land it inside a gesture.</summary>
    internal Func<Task>? AcceptedSamplingHold { get; set; }

    /// <summary>
    /// Test seam: awaited after a pool commit has moved the session (a direct command's action, a point gesture's Apply) and
    /// before Inspection follows, so a check can hold that window open.
    /// </summary>
    internal Func<Task>? CommitLandingHold { get; set; }

    private static DisplayFrame Sample(GeometryCertificate certificate, string sourceHash, string provenance, double interiorEta, CancellationToken cancellation)
    {
        var watch = Stopwatch.StartNew();
        var points = new List<DisplayPoint>(15);
        foreach (double eta in new[] { 0d, interiorEta, 1d })
            foreach (var sample in new (double X, bool Upper)[] { (0, true), (.5, true), (1, true), (.5, false), (1, false) })
                points.Add(new(eta, sample.X, sample.Upper,
                    Geometry.PointAt(certificate, eta, sample.X, sample.Upper, cancellationToken: cancellation)));
        var section = Geometry.SectionAt(certificate, interiorEta, .5, cancellationToken: cancellation);
        return new(points.AsReadOnly(), section, interiorEta, watch.Elapsed.TotalMilliseconds, sourceHash, provenance);
    }

    private void CancelSampling()
    {
        Interlocked.Increment(ref stateVersion);
        activeSampling?.Cancel();
        activeSampling = null;
    }

    private void ClearPendingImport()
    {
        PendingProjection = null;
        PendingOriginal = null;
        PendingCandidate = null;
    }

    private void MarkSavedDraft(SessionView view)
    {
        savedDraftId = view.Draft?.Id;
        savedDraftGeneration = view.Draft?.Generation ?? 0;
        savedAcceptedId = view.AcceptedId;
    }

    /// <summary>
    /// Makes <paramref name="next"/> the document. False on a disposed controller: an open that completes after Dispose
    /// is superseded, so its session is disposed here, no store is made and no view hears of it (UI-LIFETIME).
    /// </summary>
    private bool Adopt(AuthoringSession next)
    {
        if (disposed)
        {
            next.Dispose();
            return false;
        }
        CancelCfdRuns();
        savedCfdRecords = cfdRecords;
        CancelSampling();
        CancelAnalysis();
        analysisCancellation = null;
        store.Dispose();
        session.Dispose();
        session = next;
        CouncilRunNotKept = false;
        analysisService = new AnalysisService(session, analysisMethod, analysisBarrier, time);
        SyncProjectWaterFromSession(force: true);
        isSweeps = false;
        isSetup = false;
        isRun = false;
        isResults = false;
        isNotebook = false;
        ActiveCandidateDraft = null;
        LatestLiveGpuFrame = null;
        bool hasWing = session.CurrentAcceptedId is not null;
        try { Setup.BindSession(session); }
        catch (ContractError err) when (!hasWing && err.Code == "DOC-EMPTY") { }
        Sweeps.BindSession(session);
        Sweeps.SetDisplayUnits(analysisUnits);
        analysisProjectionKey = null;
        analysisView = null;
        LayerSet = [];
        areaMode = ShellMode.Workspace;
        returnToCadMode = ShellMode.Workspace;
        store = storeFactory(session);
        Inspection = hasWing ? session.InspectAccepted() : null;
        ClearPendingImport();
        NativePath = null;
        Origin = DocumentOrigin.Local;
        OpenedPath = null;
        expectedDiskSha = null;
        uncertainImage = null;
        uncertainPath = null;
        uncertainDraftId = uncertainAcceptedId = null;
        savedDraftId = savedAcceptedId = null;
        interiorEta = .5;
        acceptedFrame = null;
        Frame = null;
        // A new document draws "Drawing…" until its first mesh; the cameras refit to it. Layout and display modes stay.
        Surface = null;
        SurfaceNote = null;
        surfaceKey = null;
        camera3d = null;
        elevationCameras.Clear();
        draft = null;
        Gesture = GestureState.Idle;
        gesturePoint = null;
        gestureOrigin = null;
        pendingGestureTarget = null;
        draftInputValid = true;
        currentAssessment = null;
        SectionReport = null;
        sectionViews.Clear();
        replaceNames.Clear();
        UpdateEstimates();
        var prevSelection = Selection;
        Selection = hasWing ? new Selection.Foil() : new Selection.None();
        flyout = null;   // a flyout belongs to the revision it measured
        Provenance = "empty";
        Status = "Opening…";
        if (!Equals(prevSelection, Selection))
        {
            RaiseSelectionChanged();
        }
        Notify();
        return true;
    }

    private void RequireCertifiedFoil()
    {
        if (Inspection?.Geometry.Status != GeometryStatus.Certified) throw new ContractError("DSL-NOT-ASSESSED");
    }

    private void AssessDraftNow()
    {
        if (draft is null) throw new ContractError("DSL-DRAFT-OWNED");
        if (!draftInputValid) throw new ContractError("DSL-INVALID-NUMERIC");
        CancelSampling();
        var capture = draft;
        SectionReport = null;
        Status = $"{SectionDraftPrefix()}Assessing draft geometry…";
        Notify();
        var assessment = session.Validate(capture.Id, capture.Generation);
        if (draft?.Id != capture.Id || draft.Generation != capture.Generation) return;
        Remember(assessment);
        sectionViews.Clear();
        if (assessment.Status != GeometryStatus.Certified || assessment.Certificate is null || assessment.Key is null)
        {
            Frame = acceptedFrame;
            Provenance = "draft — unavailable geometry";
            Status = DraftUnavailableStatus(assessment);
            Notify();
            return;
        }
        var frame = Sample(assessment.Certificate, assessment.Key.SourceHash, "preview", interiorEta, CancellationToken.None);
        if (draft?.Id != capture.Id || draft.Generation != capture.Generation) return;
        Frame = frame;
        Provenance = "preview";
        Status = $"{SectionDraftPrefix()}Preview of {capture.Rail} {capture.VertexId}; 15 measured display points in {frame.ElapsedMilliseconds:F0} ms. Segment interpolation error is Not assessed.";
        Notify();
    }

    private void Remember(SessionAssessment assessment)
    {
        currentAssessment = assessment;
        SectionReport = CfdWorkbench.Desktop.SectionReport.Create(assessment);
    }

    /// <summary>COPY-436 to 438 (Ruling 158): the plain status for a draft that is not certified, named by the station's display name when the draft is a section.</summary>
    private string DraftUnavailableStatus(SessionAssessment assessment) =>
        Labels.DraftUnavailable(assessment.Status, DraftStationName(), assessment.Code, string.Join(" ", assessment.Diagnostics.Select(item => item.Reason)));

    /// <summary>The display name of the section draft's station, or null when the draft is not a section (Ruling 159).</summary>
    private string? DraftStationName() =>
        draft is { Profile: not null, Assignment: >= 0 } section && Inspection is { } inspection && section.Assignment < inspection.Authored.Assignments.Count
            ? ElevationView.StationName(section.Assignment, inspection.Authored.Assignments[section.Assignment].Eta)
            : null;

    private string SectionDraftPrefix() =>
        draft is { Profile: not null, Assignment: >= 0 } section ? $"Draft {section.Id} owns station {section.Assignment}. " : "";

    private void Notify()
    {
        // UI-LIFETIME: a callback queued before Dispose (the 250 ms surface timer, a command's finally) still runs after
        // it; a disposed controller notifies no view, because every view read would hit the closed session (DOC-CLOSED).
        if (disposed || isNotifying) return;
        landingDeferred = false;
        checkingDeferred = false;
        isNotifying = true;
        var window = fanoutWindow;
        long started = window is null ? 0 : Stopwatch.GetTimestamp();
        if (window is not null) window.Notifies++;
        try
        {
            while (true)
            {
                if (queuedSelection is not null)
                {
                    var next = queuedSelection;
                    queuedSelection = null;
                    var reconciled = ReconcileCurrent(next);
                    if (Equals(Selection, reconciled))
                    {
                        if (queuedSelection is null)
                            break;
                        continue;
                    }
                    Selection = reconciled;
                    RaiseSelectionChanged();
                }
                else
                {
                    var reconciled = ReconcileCurrent(Selection);
                    if (!Equals(Selection, reconciled))
                    {
                        Selection = reconciled;
                        RaiseSelectionChanged();
                    }
                }

                RequestSurfaceIfChanged();
                Changed?.Invoke();

                if (queuedSelection is null)
                    break;
            }
        }
        finally
        {
            isNotifying = false;
            if (window is not null) window.NotifyMilliseconds += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }

    private Selection ReconcileCurrent(Selection current)
    {
        if (Section is { } mode && current is Selection.Points points)
        {
            var kept = points.Items.Where(item => item.Profile == mode.Draft.Profile &&
                item.Curve is "upper" or "lower" &&
                SectionCurve(item.Curve == "upper" ? SurfaceSide.Upper : SurfaceSide.Lower)!.Points.Any(p => p.Id == item.VertexId)).ToArray();
            if (kept.Length > 0) return Kept(points, kept);
        }
        return Reconcile(current, CurrentProjection, ChannelPointExists);
    }

    private void NotifyCamera(SingleView view)
    {
        // UI-LIFETIME, as Notify: a disposed controller notifies no view.
        if (disposed) return;
        CameraChanged?.Invoke(view);
    }

    private void OnSweepsChanged() => Notify();
    private void OnSetupChanged() => Notify();

    private void OnOptimizationCandidateAccepted(string acceptedId)
    {
        if (disposed) return;
        CancelSampling();
        CancelAnalysis();
        analysisProjectionKey = null;
        analysisView = null;
        sectionViews.Clear();
        Inspection = session.InspectAccepted();
        Surface = null;
        SurfaceNote = null;
        surfaceKey = null;
        UpdateEstimates();
        Status = $"Accepted optimization candidate as Design revision {acceptedId[..Math.Min(8, acceptedId.Length)]}.";
        Notify();
    }

    private void OnSetupSeeded(SetupSeedOutcome outcome)
    {
        if (disposed) return;
        CancelSampling();
        CancelAnalysis();
        analysisProjectionKey = null;
        analysisView = null;
        sectionViews.Clear();
        Inspection = session.InspectAccepted();
        Surface = null;
        SurfaceNote = null;
        surfaceKey = null;
        UpdateEstimates();
        if (Selection is Selection.None)
        {
            Selection = new Selection.Foil();
            RaiseSelectionChanged();
        }
        SyncProjectWaterIfNotUserEdited();
        Sweeps.BindSession(session);
        Sweeps.SetDisplayUnits(analysisUnits);
        Status = Setup.LastReceipt ?? Labels.SetupSeedReceipt(outcome.RevisionOrdinal, Setup.SelectedPresetName, Setup.BriefHistory.Count, Setup.CurrentGoalVersion);
        Notify();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Sweeps.Changed -= OnSweepsChanged;
        Setup.Changed -= OnSetupChanged;
        CancelCfdRuns();
        AssistantComponent.Dispose();
        Sweeps.CancelRun();
        Sweeps.CancelOptimization();
        sectionBeforeChecking = null;
        Gesture = GestureState.Idle;
        CancelSampling();
        CancelAnalysis();
        surfaceRunning?.Cancel();
        surfaceBehindTimer?.Dispose();
        surfaceSettled.TrySetResult();
        store.Dispose();
        session.Dispose();
        Selection = new Selection.None();
        Estimates = null;
        LatestLiveGpuFrame = null;
    }

    /// <summary>What the assistant component may reach in the controller (W4, E row item 1), and nothing more.</summary>
    private sealed class AssistantHost(WorkbenchController owner) : Assistant.IAssistantHost
    {
        public string? CurrentAcceptedId => owner.Inspection?.Authored.Binding.AcceptedId;
        public byte[]? AcceptedSourceOf(string acceptedId) => owner.session.AcceptedSourceOf(acceptedId);
        public Task<CommitOutcome> RunCommandAsync(Func<CommitOutcome> command) =>
            owner.RunDirectCommandAsync(command, preserveStatusAfterCommit: true);
        public string CommitAssistantEdit(string operationId, string baseAcceptedId, byte[] candidate) =>
            owner.session.CommitAssistantEdit(operationId, baseAcceptedId, candidate);
        public void AssistantAvailabilityChanged(bool hasApiKey)
        {
            if (!owner.disposed) owner.Setup.SetApiKeyAvailable(hasApiKey);
        }
        public void NotifyChanged() => owner.Notify();

        public Assistant.GuidedAnalysisFreshness AnalysisFreshness
        {
            get
            {
                if (owner.Inspection is null) return new(false, false, null);
                var view = owner.AnalysisView;
                bool takeoff = view.Groups.SelectMany(group => group.Rows)
                    .Any(row => row.Label.Contains("takeoff", StringComparison.OrdinalIgnoreCase));
                return new(view.State == RunState.Current, view.State == RunState.Current && takeoff, view.RunKey);
            }
        }

        public string AnalysisReadoutsText
        {
            get
            {
                if (owner.Inspection is null) return "";
                var view = owner.AnalysisView;
                if (view.State is not (RunState.Current or RunState.Historical)) return "";
                var rows = view.Groups.SelectMany(group => group.Rows.Select(row =>
                    $"{group.Title}: {row.Label} = {row.Value}{(string.IsNullOrEmpty(row.Unit) ? "" : " " + row.Unit)}"));
                string state = view.State == RunState.Current ? "current" : "of an earlier revision";
                return $"({state}) " + string.Join("; ", rows) + ".";
            }
        }

        public void RevealControl(string targetArea, string controlId)
        {
            if (string.Equals(targetArea, "Analysis", StringComparison.Ordinal))
            {
                if (!owner.IsAnalysis) owner.ToggleAnalysis();
                return;
            }
            if (owner.IsAnalysis) owner.ToggleAnalysis();
            owner.EnterCad();
            owner.Select(new Selection.Foil());
        }

        public bool UndoAssistantEdit(string committedAcceptedId)
        {
            if (!string.Equals(CurrentAcceptedId, committedAcceptedId, StringComparison.Ordinal) || !owner.CanUndo) return false;
            owner.Undo();
            return true;
        }

        public CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrateFactory CfdSubstrateFactory => owner.CfdSubstrateFactory;

        public async Task<CfdWorkbench.Core.CfdRun.CfdRunRecord> RunSectionCaseAsync(CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrate substrate, CancellationToken ct) =>
            (await owner.RunCfdCaseAsync(substrate, CfdWorkbench.Analysis.CfdRun.CfdCaseKind.Section, ct: ct)).Run;
    }
}
