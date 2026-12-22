using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using SkiaSharp;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>Active surface scalar field rendered on the 3D wing mesh.</summary>
public enum StudioFlowFieldMode
{
    SurfaceCp,
    WallShear,
    YPlusWall,
    CavitationVCrit
}

/// <summary>Deterministic frame telemetry &amp; hit-target summary for <see cref="StudioFlowViewportControl"/>.</summary>
public sealed record StudioViewportRenderStats(
    int MeshTriangleCount,
    int MeshVertexCount,
    int StreamlineCount,
    int StreamlineSegmentCount,
    int VortexRibbonCount,
    int DeflectionGhostSegmentCount,
    int HotspotPinCount,
    bool SlicePlaneRendered,
    bool HasSliceHandleHitTarget,
    Rect SliceHandleBounds,
    double BuildDurationMs,
    StudioCameraPreset CameraPreset,
    bool IsFreeOrbit,
    double SliceEta,
    StudioFlowFieldMode FieldMode,
    string? DeflectionDisclosureCaption,
    int NoDataTriangleCount = 0,
    string? ColorbarLabel = null,
    string? FlowFieldCaption = null);

/// <summary>
/// Hardware-accelerated SkiaSharp 2.88 3D flow &amp; structural sizing viewport (<c>ICustomDrawOperation</c> +
/// <c>ISkiaSharpApiLeaseFeature</c> + <c>SKCanvas.DrawVertices</c>, ADR-0016).
/// Renders <see cref="FlowArtifactBundle"/> surface fields on Crameri <c>vik</c> / <c>batlow</c> ramps,
/// steady/animated 3D streamlines, helical tip-vortex ribbons, the <c>2g</c> deflected beam ghost overlay
/// with mandatory Ruling 329 D1 disclosures, clickable causality <see cref="FlowHotspotPin"/> callouts,
/// and a directly draggable 3D spanwise cutting plane (<c>⇄ Slice η</c>).
/// Declares zero C# <c>event</c> members; all notifications use <c>Action&lt;...&gt;?</c> callbacks.
/// </summary>
public sealed class StudioFlowViewportControl : Control
{
    public static readonly StyledProperty<FlowArtifactBundle?> BundleProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, FlowArtifactBundle?>(nameof(Bundle));

    public static readonly StyledProperty<SurfaceView?> CandidateSurfaceProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, SurfaceView?>(nameof(CandidateSurface));

    public static readonly StyledProperty<StiffnessSizingResult?> StiffnessGhostProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, StiffnessSizingResult?>(nameof(StiffnessGhost));

    public static readonly StyledProperty<double> SliceEtaProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, double>(
            nameof(SliceEta),
            defaultValue: 0.28,
            coerce: (_, value) => ClampEta(value));

    public static readonly StyledProperty<StudioCameraPreset> CameraPresetProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, StudioCameraPreset>(
            nameof(CameraPreset),
            defaultValue: StudioCameraPreset.Iso);

    public static readonly StyledProperty<StudioFlowFieldMode> FieldModeProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, StudioFlowFieldMode>(
            nameof(FieldMode),
            defaultValue: StudioFlowFieldMode.SurfaceCp);

    public static readonly StyledProperty<bool> ShowSurfaceFieldProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(ShowSurfaceField), defaultValue: true);

    public static readonly StyledProperty<bool> ShowStreamlinesProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(ShowStreamlines), defaultValue: true);

    public static readonly StyledProperty<bool> ShowTipVortexProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(ShowTipVortex), defaultValue: true);

    public static readonly StyledProperty<bool> ShowDeflectionGhostProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(ShowDeflectionGhost), defaultValue: true);

    public static readonly StyledProperty<bool> ShowHotspotsProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(ShowHotspots), defaultValue: true);

    public static readonly StyledProperty<bool> ShowSlicePlaneProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(ShowSlicePlane), defaultValue: true);

    public static readonly StyledProperty<bool> ReducedMotionProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(ReducedMotion), defaultValue: false);

    public static readonly StyledProperty<bool> StreamlineAnimationActiveProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(StreamlineAnimationActive), defaultValue: false);

    public static readonly StyledProperty<string?> SelectedHotspotPinIdProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, string?>(nameof(SelectedHotspotPinId));

    public static readonly StyledProperty<bool> IsLoadingProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(IsLoading), defaultValue: false);

    public static readonly StyledProperty<bool> IsFlowStaleProperty =
        AvaloniaProperty.Register<StudioFlowViewportControl, bool>(nameof(IsFlowStale), defaultValue: false);

    private const double SliceNudgeStep = 0.04;
    private const double HotspotHitRadiusPx = 15.0;
    private const double SliceEdgeHitTolerancePx = 9.0;

    private enum DragMode
    {
        None,
        Slice,
        Orbit,
        Pan
    }

    private sealed record SliceHitGeometry(
        Rect PillBounds,
        Point TopA,
        Point TopB,
        Point FrontA,
        Point FrontB,
        double HalfSpanMeters,
        double AnchorX,
        double AnchorZ);

    private sealed record ProjectedHotspot(FlowHotspotPin Pin, Point Center, int Ordinal);

    private sealed record ViewportBounds3D(
        double MinX,
        double MaxX,
        double MinY,
        double MaxY,
        double MinZ,
        double MaxZ)
    {
        public double HalfSpanMeters => Math.Max(0.10, Math.Max(Math.Abs(MinY), Math.Abs(MaxY)));
        public double MidX => 0.5 * (MinX + MaxX);
        public double SliceTopZ => MaxZ + Math.Max(0.18 * HalfSpanMeters, 0.45 * (MaxZ - MinZ));
        public double SliceBottomZ => MinZ - Math.Max(0.16 * HalfSpanMeters, 0.45 * (MaxZ - MinZ));
        public double SliceFrontX => MinX - Math.Max(0.04, 0.25 * (MaxX - MinX));
        public double SliceAftX => MaxX + Math.Max(0.04, 0.25 * (MaxX - MinX));
    }

    private sealed record SurfaceMeshTopology(
        IReadOnlyList<FlowSurfaceSample> Samples,
        IReadOnlyList<(int A, int B, int C)> Triangles,
        IReadOnlyList<int> LeadingEdgeIndices,
        IReadOnlyList<int> TrailingEdgeIndices,
        ViewportBounds3D Bounds3D,
        double MaxAbsCp,
        double MinCfX,
        double MaxCfX,
        double MaxYPlus,
        double MinVCrit,
        double MaxVCrit);

    private sealed record CandidateMeshTopology(
        IReadOnlyList<Point3> Vertices,
        IReadOnlyList<(int A, int B, int C)> Triangles,
        IReadOnlyList<(int A, int B)> EdgePairs,
        ViewportBounds3D Bounds3D);

    private sealed record ViewportPalette(
        SKColor? Viewport,
        SKColor? Grid,
        SKColor? Ink,
        SKColor? Soft,
        SKColor? Mute,
        SKColor? Foil,
        SKColor? FoilShadeLit,
        SKColor? FoilEdge,
        SKColor? Station,
        SKColor? OnPrimary,
        SKColor? Guided,
        SKColor? Warning,
        SKColor? Danger,
        SKColor?[] VikStops,
        SKColor?[] BatlowStops);

    private sealed record BuiltFrame(
        StudioViewportRenderStats Stats,
        SliceHitGeometry? SliceHit,
        IReadOnlyList<ProjectedHotspot> Hotspots,
        SKColor[] UnshadedFillColors,
        ViewportFrameDrawData DrawData);

    private sealed record ViewportFrameDrawData(
        ViewportPalette Palette,
        float FontSize,
        string? MonoFontName,
        string? PropFontName,
        SKPoint[] GridSegments,
        SKPoint[] TrianglePoints,
        SKColor[] TriangleColors,
        SKPoint[] EdgeSegments,
        IReadOnlyList<SKPoint[]> Streamlines,
        IReadOnlyList<SKPoint[]> VortexCores,
        IReadOnlyList<SKPoint[]> VortexHelices,
        SKPoint[] DeflectionGhostSegments,
        SKPoint[]? SliceQuad,
        SKPoint[]? SliceRailSegments,
        SKPoint[]? SliceTicks,
        SKPoint[]? SliceLoop,
        Rect? SlicePillBounds,
        string? SlicePillLabel,
        bool SliceActive,
        IReadOnlyList<(Point Center, int Ordinal, bool Selected)> HotspotMarkers,
        SKPoint[] TriadOriginAndEnds,
        string CameraHudTitle,
        string CameraHudSubtitle,
        string? DeflectionCaption,
        string? ColorbarCaption,
        string? StreamlineCaption,
        string? FlowFieldCaption,
        string? StatusBanner,
        string? EmptyTitle,
        string? EmptyDetail,
        double AnimationPhase,
        bool AnimateMotion,
        bool IsCpField,
        StudioFlowFieldMode FieldMode);

    private readonly DispatcherTimer animationTimer;
    private DragMode activeDrag;
    private Point lastPointerPos;
    private bool sliceHovered;
    private bool sliceDragging;
    private double animationPhase;
    private bool syncingPresetProperty;
    private bool renderFailureNotified;
    private volatile bool leaseMissing;
    private long nextFrameSequence;
    private StudioViewportRenderStats? lastRenderStats;
    private SKColor[] lastUnshadedFillColors = [];
    private VersionedLegendSnapshot lastLegend = new(0, LegendRenderSnapshot.Empty);

    private FlowArtifactBundle? cachedBundle;
    private SurfaceMeshTopology? cachedTopology;
    private SurfaceView? cachedCandidateSurface;
    private CandidateMeshTopology? cachedCandidateTopology;
    private SliceHitGeometry? lastSliceHit;
    private IReadOnlyList<ProjectedHotspot> lastHotspots = [];
    private ViewportBounds3D lastBounds3D = new(-0.08, 0.14, -0.46, 0.46, -0.05, 0.05);

    static StudioFlowViewportControl()
    {
        AffectsRender<StudioFlowViewportControl>(
            BundleProperty,
            CandidateSurfaceProperty,
            StiffnessGhostProperty,
            SliceEtaProperty,
            CameraPresetProperty,
            FieldModeProperty,
            ShowSurfaceFieldProperty,
            ShowStreamlinesProperty,
            ShowTipVortexProperty,
            ShowDeflectionGhostProperty,
            ShowHotspotsProperty,
            ShowSlicePlaneProperty,
            ReducedMotionProperty,
            StreamlineAnimationActiveProperty,
            SelectedHotspotPinIdProperty,
            IsLoadingProperty,
            IsFlowStaleProperty);
    }

    public StudioFlowViewportControl()
    {
        Focusable = true;
        ClipToBounds = true;
        IsTabStop = true;
        AutomationProperties.SetName(this, StudioCopy.ViewportAccessibleName);
        AutomationProperties.SetHelpText(this, StudioCopy.ViewportAccessibleHelp);

        animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        animationTimer.Tick += (_, _) =>
        {
            if (StreamlineAnimationActive && !ReducedMotion)
            {
                AdvanceStreamlineAnimation(0.8);
            }
            else
            {
                animationTimer.Stop();
            }
        };
    }

    public FlowArtifactBundle? Bundle { get => GetValue(BundleProperty); set => SetValue(BundleProperty, value); }
    public SurfaceView? CandidateSurface { get => GetValue(CandidateSurfaceProperty); set => SetValue(CandidateSurfaceProperty, value); }
    public StiffnessSizingResult? StiffnessGhost { get => GetValue(StiffnessGhostProperty); set => SetValue(StiffnessGhostProperty, value); }
    public double SliceEta { get => GetValue(SliceEtaProperty); set => SetValue(SliceEtaProperty, value); }
    public StudioCameraPreset CameraPreset { get => GetValue(CameraPresetProperty); set => SetValue(CameraPresetProperty, value); }
    public StudioFlowFieldMode FieldMode { get => GetValue(FieldModeProperty); set => SetValue(FieldModeProperty, value); }
    public bool ShowSurfaceField { get => GetValue(ShowSurfaceFieldProperty); set => SetValue(ShowSurfaceFieldProperty, value); }
    public bool ShowStreamlines { get => GetValue(ShowStreamlinesProperty); set => SetValue(ShowStreamlinesProperty, value); }
    public bool ShowTipVortex { get => GetValue(ShowTipVortexProperty); set => SetValue(ShowTipVortexProperty, value); }
    public bool ShowDeflectionGhost { get => GetValue(ShowDeflectionGhostProperty); set => SetValue(ShowDeflectionGhostProperty, value); }
    public bool ShowHotspots { get => GetValue(ShowHotspotsProperty); set => SetValue(ShowHotspotsProperty, value); }
    public bool ShowSlicePlane { get => GetValue(ShowSlicePlaneProperty); set => SetValue(ShowSlicePlaneProperty, value); }
    public bool ReducedMotion { get => GetValue(ReducedMotionProperty); set => SetValue(ReducedMotionProperty, value); }
    public bool StreamlineAnimationActive { get => GetValue(StreamlineAnimationActiveProperty); set => SetValue(StreamlineAnimationActiveProperty, value); }
    public string? SelectedHotspotPinId { get => GetValue(SelectedHotspotPinIdProperty); set => SetValue(SelectedHotspotPinIdProperty, value); }
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public bool IsFlowStale { get => GetValue(IsFlowStaleProperty); set => SetValue(IsFlowStaleProperty, value); }

    public StudioCamera3D Camera { get; private set; } = StudioCamera3D.FromPreset(StudioCameraPreset.Iso);
    public StudioViewportRenderStats? LastRenderStats => Volatile.Read(ref lastRenderStats);

    /// <summary>Unshaded fill colors from the last frame, one per surface sample, so a test can read the mapper without the lighting shade.</summary>
    public SKColor[] LastUnshadedFillColors => Volatile.Read(ref lastUnshadedFillColors);

    /// <summary>Atomic snapshot of the legend drawn by the last Skia frame so composition-thread renders never tear mode, swatches, and thresholds.</summary>
    public LegendRenderSnapshot LastLegendSnapshot => Volatile.Read(ref lastLegend).Snapshot;

    /// <summary>vik, yplus, or batlow: which legend the last frame drew.</summary>
    public string LastLegendMode => LastLegendSnapshot.Mode;

    /// <summary>The legend marks the last frame drew. y+ is five flat swatches. A signed field is one bar.</summary>
    public LegendSwatch[] LastLegendSwatches => LastLegendSnapshot.Swatches;

    /// <summary>Threshold words drawn on a y+ legend (1, 5, 30, 300). Empty for a continuous bar.</summary>
    public string[] LastLegendThresholds => LastLegendSnapshot.Thresholds;

    public static readonly string[] YPlusThresholdLabels = ["1", "5", "30", "300"];

    public readonly record struct LegendSwatch(float X, float Y, float Width, float Height, byte R, byte G, byte B);

    /// <summary>Immutable legend geometry and mode published atomically once per Skia draw operation.</summary>
    public sealed record LegendRenderSnapshot(string Mode, LegendSwatch[] Swatches, string[] Thresholds)
    {
        public static readonly LegendRenderSnapshot Empty = new("", [], []);
    }

    private sealed record VersionedLegendSnapshot(long FrameSequence, LegendRenderSnapshot Snapshot);

    public long RenderSerial { get; private set; }
    public string? RenderError { get; private set; }
    public Action? RenderGuard { get; set; }

    // Callback properties (zero C# event declarations — check-event-subscribers.py compliant).
    public Action<double>? OnSliceEtaChanged { get; set; }
    public Action<StudioCameraPreset>? OnCameraPresetChanged { get; set; }
    public Action? OnCameraViewChanged { get; set; }
    public Action<FlowHotspotPin?>? OnHotspotSelected { get; set; }
    public Action<StudioViewportRenderStats>? OnFrameRendered { get; set; }
    public Action<Exception>? OnRenderFailed { get; set; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == BundleProperty)
        {
            cachedBundle = null;
            cachedTopology = null;
            var bounds = EnsureTopology()?.Bounds3D ?? EnsureCandidateTopology()?.Bounds3D;
            if (bounds is not null)
            {
                lastBounds3D = bounds;
                Camera = Camera.FitToBounds(
                    new FlowPoint3D(bounds.MinX, bounds.MinY, bounds.MinZ),
                    new FlowPoint3D(bounds.MaxX, bounds.MaxY, bounds.MaxZ));
            }
        }
        else if (change.Property == CandidateSurfaceProperty)
        {
            cachedCandidateSurface = null;
            cachedCandidateTopology = null;
            if (!UseFlowBundleTopology())
            {
                var candTopo = EnsureCandidateTopology();
                if (candTopo is not null)
                {
                    lastBounds3D = candTopo.Bounds3D;
                    Camera = Camera.FitToBounds(
                        new FlowPoint3D(candTopo.Bounds3D.MinX, candTopo.Bounds3D.MinY, candTopo.Bounds3D.MinZ),
                        new FlowPoint3D(candTopo.Bounds3D.MaxX, candTopo.Bounds3D.MaxY, candTopo.Bounds3D.MaxZ));
                }
            }
        }
        else if (change.Property == CameraPresetProperty && !syncingPresetProperty)
        {
            Camera = Camera.WithPreset(CameraPreset);
        }
        else if (change.Property == ReducedMotionProperty && ReducedMotion)
        {
            if (StreamlineAnimationActive)
                SetCurrentValue(StreamlineAnimationActiveProperty, false);
            animationTimer.Stop();
        }
        else if (change.Property == StreamlineAnimationActiveProperty)
        {
            UpdateAnimationTimerState();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateAnimationTimerState();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        animationTimer.Stop();
    }

    public void SetCameraPreset(StudioCameraPreset preset)
    {
        Camera = Camera.WithPreset(preset);
        syncingPresetProperty = true;
        try
        {
            SetCurrentValue(CameraPresetProperty, preset);
        }
        finally
        {
            syncingPresetProperty = false;
        }
        OnCameraPresetChanged?.Invoke(preset);
        OnCameraViewChanged?.Invoke();
        InvalidateVisual();
    }

    public void ResetCamera() => SetCameraPreset(StudioCameraPreset.Iso);

    public void OrbitCamera(double deltaYawDeg, double deltaPitchDeg)
    {
        Camera = Camera.Orbit(deltaYawDeg, deltaPitchDeg);
        OnCameraViewChanged?.Invoke();
        InvalidateVisual();
    }

    public void ZoomCamera(double factor)
    {
        Camera = Camera.ZoomByFactor(factor);
        InvalidateVisual();
    }

    public void PanCamera(double deltaPx, double deltaPy)
    {
        var sz = EffectiveViewportSize();
        Camera = Camera.PanByPointerDelta(deltaPx, deltaPy, sz.Width, sz.Height);
        OnCameraViewChanged?.Invoke();
        InvalidateVisual();
    }

    public void SetSliceEta(double eta, bool notify = true)
    {
        double clamped = ClampEta(eta);
        bool changed = Math.Abs(clamped - SliceEta) > 1e-6;
        SetCurrentValue(SliceEtaProperty, clamped);
        if (changed && notify)
            OnSliceEtaChanged?.Invoke(clamped);
        InvalidateVisual();
    }

    public void AdvanceStreamlineAnimation(double deltaPhase)
    {
        if (!StreamlineAnimationActive || ReducedMotion || !double.IsFinite(deltaPhase))
            return;
        animationPhase = (animationPhase + deltaPhase) % 1000.0;
        InvalidateVisual();
    }

    public void RetryRender()
    {
        RenderError = null;
        renderFailureNotified = false;
        leaseMissing = false;
        InvalidateVisual();
    }

    public bool HitTestSlicePlane(Point screenPoint) =>
        HitTestSlicePlane(screenPoint, EffectiveViewportSize());

    private bool HitTestSlicePill(Point screenPoint, Size viewportSize)
    {
        if (!ShowSlicePlane)
            return false;
        var hit = lastSliceHit ?? BuildFrame(viewportSize).SliceHit;
        return hit is not null && hit.PillBounds.Inflate(4.0).Contains(screenPoint);
    }

    public bool HitTestSlicePlane(Point screenPoint, Size viewportSize)
    {
        if (!ShowSlicePlane)
            return false;
        var hit = lastSliceHit ?? BuildFrame(viewportSize).SliceHit;
        if (hit is null)
            return false;

        if (hit.PillBounds.Inflate(4.0).Contains(screenPoint))
            return true;
        if (PointToSegmentDistance(screenPoint, hit.TopA, hit.TopB) <= SliceEdgeHitTolerancePx)
            return true;
        if (PointToSegmentDistance(screenPoint, hit.FrontA, hit.FrontB) <= SliceEdgeHitTolerancePx)
            return true;
        return false;
    }

    public FlowHotspotPin? HitTestHotspot(Point screenPoint) =>
        HitTestHotspot(screenPoint, EffectiveViewportSize());

    public FlowHotspotPin? HitTestHotspot(Point screenPoint, Size viewportSize)
    {
        if (!ShowHotspots)
            return null;
        var hotspots = lastHotspots.Count > 0 ? lastHotspots : BuildFrame(viewportSize).Hotspots;
        FlowHotspotPin? best = null;
        double bestDist = HotspotHitRadiusPx;
        foreach (var item in hotspots)
        {
            double dist = double.Hypot(screenPoint.X - item.Center.X, screenPoint.Y - item.Center.Y);
            if (dist <= bestDist)
            {
                bestDist = dist;
                best = item.Pin;
            }
        }
        return best;
    }

    public double ProjectScreenToSliceEta(Point screenPoint, Size viewportSize)
    {
        var bounds = ActiveBounds3D();
        return Camera.ScreenToSpanEta(
            screenPoint.X,
            screenPoint.Y,
            viewportSize.Width,
            viewportSize.Height,
            bounds.HalfSpanMeters,
            bounds.MidX,
            bounds.SliceTopZ);
    }

    public Point GetProjectedSliceAnchor(double eta, Size viewportSize)
    {
        var bounds = ActiveBounds3D();
        double y = ClampEta(eta) * bounds.HalfSpanMeters;
        var projected = Camera.Project(bounds.MidX, y, bounds.SliceTopZ, viewportSize.Width, viewportSize.Height);
        return new Point(projected.ScreenX, projected.ScreenY);
    }

    public Point? GetProjectedHotspotCenter(string pinId, Size viewportSize)
    {
        if (string.IsNullOrWhiteSpace(pinId))
            return null;
        var built = BuildFrame(viewportSize);
        foreach (var h in built.Hotspots)
        {
            if (string.Equals(h.Pin.PinId, pinId, StringComparison.Ordinal))
                return h.Center;
        }
        return null;
    }

    public StudioViewportRenderStats BuildRenderStats(Size viewportSize)
    {
        var built = BuildFrame(viewportSize);
        lastSliceHit = built.SliceHit;
        lastHotspots = built.Hotspots;
        Volatile.Write(ref lastUnshadedFillColors, built.UnshadedFillColors);
        Volatile.Write(ref lastRenderStats, built.Stats);
        return built.Stats;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var size = EffectiveViewportSize();
        var bgBrush = ResolveBrush("ViewportBrush");
        if (bgBrush is not null)
            context.FillRectangle(bgBrush, new Rect(size));

        try
        {
            if (leaseMissing)
                throw new InvalidOperationException("The Skia drawing lease is unavailable.");
            RenderGuard?.Invoke();

            var built = BuildFrame(size);
            lastSliceHit = built.SliceHit;
            lastHotspots = built.Hotspots;
            Volatile.Write(ref lastUnshadedFillColors, built.UnshadedFillColors);
            Volatile.Write(ref lastRenderStats, built.Stats);

            if (size.Width > 0 && size.Height > 0)
            {
                long frameSequence = Interlocked.Increment(ref nextFrameSequence);
                context.Custom(new StudioViewportDrawOperation(new Rect(size), built.DrawData, this, frameSequence));
            }

            RenderSerial++;
            OnFrameRendered?.Invoke(built.Stats);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            RenderError = error.GetType().Name;
            RenderSerial++;
            DrawErrorFallback(context, size);
            if (!renderFailureNotified)
            {
                renderFailureNotified = true;
                OnRenderFailed?.Invoke(error);
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var size = EffectiveViewportSize();
        var pos = e.GetPosition(this);
        lastPointerPos = pos;
        var props = e.GetCurrentPoint(this).Properties;

        if (props.IsRightButtonPressed || props.IsMiddleButtonPressed)
        {
            activeDrag = DragMode.Pan;
            TryCapturePointer(e.Pointer, this);
            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed)
            return;

        if (HitTestSlicePill(pos, size))
        {
            activeDrag = DragMode.Slice;
            sliceDragging = true;
            Cursor = new Cursor(StandardCursorType.SizeWestEast);
            TryCapturePointer(e.Pointer, this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        var hitPin = HitTestHotspot(pos, size);
        if (hitPin is not null)
        {
            string? nextId = string.Equals(SelectedHotspotPinId, hitPin.PinId, StringComparison.Ordinal)
                ? null
                : hitPin.PinId;
            SetCurrentValue(SelectedHotspotPinIdProperty, nextId);
            OnHotspotSelected?.Invoke(nextId is null ? null : hitPin);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (HitTestSlicePlane(pos, size))
        {
            activeDrag = DragMode.Slice;
            sliceDragging = true;
            Cursor = new Cursor(StandardCursorType.SizeWestEast);
            TryCapturePointer(e.Pointer, this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        activeDrag = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? DragMode.Pan : DragMode.Orbit;
        TryCapturePointer(e.Pointer, this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var size = EffectiveViewportSize();
        var pos = e.GetPosition(this);

        if (activeDrag == DragMode.None)
        {
            bool hov = HitTestSlicePlane(pos, size);
            if (hov != sliceHovered)
            {
                sliceHovered = hov;
                Cursor = hov ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
                InvalidateVisual();
            }
            return;
        }

        double dx = pos.X - lastPointerPos.X;
        double dy = pos.Y - lastPointerPos.Y;
        lastPointerPos = pos;

        if (activeDrag == DragMode.Slice)
        {
            double nextEta = ProjectScreenToSliceEta(pos, size);
            SetSliceEta(nextEta, notify: true);
            e.Handled = true;
            return;
        }

        if (Math.Abs(dx) < 0.1 && Math.Abs(dy) < 0.1)
            return;

        if (activeDrag == DragMode.Pan)
        {
            Camera = Camera.PanByPointerDelta(dx, dy, size.Width, size.Height);
            OnCameraViewChanged?.Invoke();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (activeDrag == DragMode.Orbit)
        {
            Camera = Camera.OrbitByPointerDelta(dx, dy);
            OnCameraViewChanged?.Invoke();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (activeDrag == DragMode.None)
            return;
        activeDrag = DragMode.None;
        sliceDragging = false;
        Cursor = sliceHovered ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
        TryCapturePointer(e.Pointer, null);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        activeDrag = DragMode.None;
        sliceDragging = false;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (activeDrag == DragMode.None && sliceHovered)
        {
            sliceHovered = false;
            Cursor = Cursor.Default;
            InvalidateVisual();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double factor = e.Delta.Y > 0 ? 1.10 : 1.0 / 1.10;
        ZoomCamera(factor);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            return;

        int? presetDigit = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 1,
            Key.D2 or Key.NumPad2 => 2,
            Key.D3 or Key.NumPad3 => 3,
            Key.D4 or Key.NumPad4 => 4,
            Key.D5 or Key.NumPad5 => 5,
            _ => null
        };
        if (presetDigit is { } d && StudioCamera3D.PresetFromKey(d) is { } preset)
        {
            SetCameraPreset(preset);
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.OemOpenBrackets:
                SetSliceEta(SliceEta - SliceNudgeStep, notify: true);
                e.Handled = true;
                return;
            case Key.OemCloseBrackets:
                SetSliceEta(SliceEta + SliceNudgeStep, notify: true);
                e.Handled = true;
                return;
            case Key.D0 or Key.NumPad0:
                SetSliceEta(0.0, notify: true);
                e.Handled = true;
                return;
            case Key.R:
                ResetCamera();
                e.Handled = true;
                return;
            case Key.OemPlus or Key.Add:
                ZoomCamera(1.08);
                e.Handled = true;
                return;
            case Key.OemMinus or Key.Subtract:
                ZoomCamera(1.0 / 1.08);
                e.Handled = true;
                return;
            case Key.Space:
                if (!ReducedMotion)
                    SetCurrentValue(StreamlineAnimationActiveProperty, !StreamlineAnimationActive);
                else
                    SetCurrentValue(StreamlineAnimationActiveProperty, false);
                e.Handled = true;
                return;
            case Key.Left or Key.Right or Key.Up or Key.Down:
                HandleArrowKey(e.Key, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                e.Handled = true;
                return;
        }
    }

    private void HandleArrowKey(Key key, bool shiftPan)
    {
        if (shiftPan)
        {
            double px = key == Key.Left ? -18.0 : key == Key.Right ? 18.0 : 0.0;
            double py = key == Key.Up ? -18.0 : key == Key.Down ? 18.0 : 0.0;
            PanCamera(px, py);
            return;
        }

        double dYaw = key == Key.Left ? StudioCamera3D.KeyboardYawStepDeg : key == Key.Right ? -StudioCamera3D.KeyboardYawStepDeg : 0.0;
        double dPitch = key == Key.Up ? StudioCamera3D.KeyboardPitchStepDeg : key == Key.Down ? -StudioCamera3D.KeyboardPitchStepDeg : 0.0;
        OrbitCamera(dYaw, dPitch);
    }

    private BuiltFrame BuildFrame(Size size)
    {
        long started = Stopwatch.GetTimestamp();
        double w = Math.Max(1.0, size.Width);
        double h = Math.Max(1.0, size.Height);
        var palette = ResolvePalette();
        float fontSize = (float)Math.Max(CanvasTypography.MinimumFontSize, CanvasTypography.ResolveFontSize(this));
        string? propFont = CanvasTypography.ResolveFontFamily(this).Name;
        string? monoFont = ResolveFontFamilyName("MonoFontFamily") ?? propFont;

        bool useFlowBundle = UseFlowBundleTopology();
        var topo = useFlowBundle ? EnsureTopology() : null;
        var candTopo = !useFlowBundle || !ShowSurfaceField ? EnsureCandidateTopology() : null;
        var bounds3d = topo?.Bounds3D ?? candTopo?.Bounds3D ?? DeriveBoundsFromStiffness(StiffnessGhost) ?? lastBounds3D;
        lastBounds3D = bounds3d;

        bool hasContent = topo is not null || candTopo is not null || StiffnessGhost is not null;

        // 1. Reference horizon grid
        var gridSegs = BuildHorizonGrid(bounds3d, w, h);

        // 2. Painter-sorted Crameri vik/batlow wing surface triangles (or neutral CAD-shaded candidate SurfaceView before OpenFOAM)
        SKPoint[] triPts = [];
        SKColor[] triCols = [];
        var edgeSegs = new List<SKPoint>();
        int triangleCount = 0;
        int noDataTriangleCount = 0;
        string? colorbarCaption = null;
        var noDataColor = palette.Mute ?? palette.Grid ?? SKColors.Transparent;

        SKColor[] unshadedFillColors = [];
        if (topo is not null && ShowSurfaceField)
        {
            var vikStops = ExtractValidStops(palette.VikStops);
            var batlowStops = ExtractValidStops(palette.BatlowStops);
            var fallbackColor = palette.Foil ?? SKColors.Transparent;

            int sampleCount = topo.Samples.Count;
            var projected = new StudioProjectedPoint[sampleCount];
            var vertexColors = new SKColor[sampleCount];
            var vertexMissing = new bool[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                var s = topo.Samples[i];
                projected[i] = Camera.Project(s.X, s.Y, s.Z, w, h);
                if (TrySampleFieldColor(s, topo, vikStops, batlowStops, fallbackColor, out var resolved))
                {
                    vertexColors[i] = resolved;
                    vertexMissing[i] = false;
                }
                else
                {
                    vertexColors[i] = noDataColor;
                    vertexMissing[i] = true;
                }
            }
            // A full wing is tens of thousands of samples. Keeping that array would add GC to the frame budget, so only a small mesh publishes it.
            unshadedFillColors = sampleCount <= 64 ? vertexColors : [];

            int totalTris = topo.Triangles.Count;
            var triDepths = new double[totalTris];
            var triIndices = new int[totalTris];
            var triShades = new float[totalTris];
            var triMissing = new bool[totalTris];
            int visibleCount = 0;

            for (int t = 0; t < totalTris; t++)
            {
                var (a, b, c) = topo.Triangles[t];
                if (!projected[a].IsInFront || !projected[b].IsInFront || !projected[c].IsInFront)
                    continue;
                bool missing = vertexMissing[a] || vertexMissing[b] || vertexMissing[c];
                triDepths[visibleCount] = (projected[a].EyeDepth + projected[b].EyeDepth + projected[c].EyeDepth) * (1.0 / 3.0);
                triIndices[visibleCount] = t;
                triShades[t] = missing ? 1.0f : ComputeTriangleShade(topo.Samples[a], topo.Samples[b], topo.Samples[c], Camera.EyeDirection);
                triMissing[t] = missing;
                visibleCount++;
            }

            // Painter's order: farthest (smallest EyeDepth) first, nearest last.
            Array.Sort(triDepths, triIndices, 0, visibleCount);

            triangleCount = visibleCount;
            triPts = new SKPoint[visibleCount * 3];
            triCols = new SKColor[visibleCount * 3];

            int outIdx = 0;
            for (int k = 0; k < visibleCount; k++)
            {
                int tIdx = triIndices[k];
                var (a, b, c) = topo.Triangles[tIdx];
                triPts[outIdx] = new SKPoint((float)projected[a].ScreenX, (float)projected[a].ScreenY);
                triPts[outIdx + 1] = new SKPoint((float)projected[b].ScreenX, (float)projected[b].ScreenY);
                triPts[outIdx + 2] = new SKPoint((float)projected[c].ScreenX, (float)projected[c].ScreenY);
                if (triMissing[tIdx])
                {
                    // Never degrade missing/non-finite data to a plausible scalar color; render flat no-data token.
                    noDataTriangleCount++;
                    triCols[outIdx] = noDataColor;
                    triCols[outIdx + 1] = noDataColor;
                    triCols[outIdx + 2] = noDataColor;
                }
                else
                {
                    float shade = triShades[tIdx];
                    triCols[outIdx] = ApplyShade(vertexColors[a], shade);
                    triCols[outIdx + 1] = ApplyShade(vertexColors[b], shade);
                    triCols[outIdx + 2] = ApplyShade(vertexColors[c], shade);
                }
                outIdx += 3;
            }

            AppendPolylineSegments(edgeSegs, topo.LeadingEdgeIndices, projected);
            AppendPolylineSegments(edgeSegs, topo.TrailingEdgeIndices, projected);

            colorbarCaption = FieldMode switch
            {
                StudioFlowFieldMode.SurfaceCp => StudioCopy.FormatColorbarRange(-topo.MaxAbsCp, topo.MaxAbsCp, "Cp"),
                StudioFlowFieldMode.WallShear => StudioCopy.FormatColorbarRange(-ShearScale(topo.MinCfX, topo.MaxCfX), ShearScale(topo.MinCfX, topo.MaxCfX), "Cf,x"),
                StudioFlowFieldMode.YPlusWall => StudioCopy.YPlusBandsLegend,
                StudioFlowFieldMode.CavitationVCrit => StudioCopy.FormatColorbarRange(topo.MinVCrit, topo.MaxVCrit, "Vcrit kn"),
                _ => null
            };
        }
        else if (candTopo is not null)
        {
            var litCol = palette.Foil ?? SKColors.Transparent;
            bool isHighContrast = palette.Viewport == SKColors.Black;
            var grazingCol = !isHighContrast && palette.FoilShadeLit is { } shadeLit
                ? shadeLit
                : ApplyShade(litCol, 0.56f);

            int vertCount = candTopo.Vertices.Count;
            var projected = new StudioProjectedPoint[vertCount];
            for (int i = 0; i < vertCount; i++)
            {
                var v = candTopo.Vertices[i];
                projected[i] = Camera.Project(v.X, v.Y, v.Z, w, h);
            }

            int totalTris = candTopo.Triangles.Count;
            var triDepths = new double[totalTris];
            var triIndices = new int[totalTris];
            var triColors = new SKColor[totalTris];
            int visibleCount = 0;

            for (int t = 0; t < totalTris; t++)
            {
                var (a, b, c) = candTopo.Triangles[t];
                if (!projected[a].IsInFront || !projected[b].IsInFront || !projected[c].IsInFront)
                    continue;
                triDepths[visibleCount] = (projected[a].EyeDepth + projected[b].EyeDepth + projected[c].EyeDepth) * (1.0 / 3.0);
                triIndices[visibleCount] = t;
                float ndot = ComputePoint3NormalDot(candTopo.Vertices[a], candTopo.Vertices[b], candTopo.Vertices[c], Camera.EyeDirection);
                triColors[t] = BlendColors(grazingCol, litCol, 0.22f + 0.78f * ndot);
                visibleCount++;
            }

            Array.Sort(triDepths, triIndices, 0, visibleCount);

            triangleCount = visibleCount;
            triPts = new SKPoint[visibleCount * 3];
            triCols = new SKColor[visibleCount * 3];

            int outIdx = 0;
            for (int k = 0; k < visibleCount; k++)
            {
                int tIdx = triIndices[k];
                var (a, b, c) = candTopo.Triangles[tIdx];
                var col = triColors[tIdx];
                triPts[outIdx] = new SKPoint((float)projected[a].ScreenX, (float)projected[a].ScreenY);
                triPts[outIdx + 1] = new SKPoint((float)projected[b].ScreenX, (float)projected[b].ScreenY);
                triPts[outIdx + 2] = new SKPoint((float)projected[c].ScreenX, (float)projected[c].ScreenY);
                triCols[outIdx] = col;
                triCols[outIdx + 1] = col;
                triCols[outIdx + 2] = col;
                outIdx += 3;
            }

            foreach (var (ea, eb) in candTopo.EdgePairs)
            {
                if (!projected[ea].IsInFront || !projected[eb].IsInFront)
                    continue;
                edgeSegs.Add(new SKPoint((float)projected[ea].ScreenX, (float)projected[ea].ScreenY));
                edgeSegs.Add(new SKPoint((float)projected[eb].ScreenX, (float)projected[eb].ScreenY));
            }
        }

        // 3. 3D Streamlines
        var streamlines = new List<SKPoint[]>();
        int streamlineSegCount = 0;
        // Ruling 333 D5: only lines traced through the solved flow are drawn; a bundle that names no velocity sample draws none.
        bool fieldTraced = Bundle?.FlowFieldSource is not null;
        if (useFlowBundle && fieldTraced && ShowStreamlines && Bundle?.Streamlines is { Count: > 0 } rawLines)
        {
            foreach (var line in rawLines)
            {
                if (line.Points.Count < 2)
                    continue;
                var pts = new List<SKPoint>(line.Points.Count);
                foreach (var p in line.Points)
                {
                    var pr = Camera.Project(p, w, h);
                    if (pr.IsInFront)
                        pts.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
                }
                if (pts.Count >= 2)
                {
                    streamlines.Add(pts.ToArray());
                    streamlineSegCount += pts.Count - 1;
                }
            }
        }

        // 4. Helical tip-vortex ribbons
        var vortexCores = new List<SKPoint[]>();
        var vortexHelices = new List<SKPoint[]>();
        if (useFlowBundle && fieldTraced && ShowTipVortex && Bundle?.VortexRibbons is { Count: > 0 } ribbons)
        {
            double phaseRad = (StreamlineAnimationActive && !ReducedMotion) ? animationPhase * 0.25 : 0.0;
            foreach (var ribbon in ribbons)
            {
                if (ribbon.CenterlinePoints.Count < 2)
                    continue;

                var core = new List<SKPoint>(ribbon.CenterlinePoints.Count);
                foreach (var p in ribbon.CenterlinePoints)
                {
                    var pr = Camera.Project(p, w, h);
                    if (pr.IsInFront)
                        core.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
                }
                if (core.Count >= 2)
                    vortexCores.Add(core.ToArray());

                double radius = Math.Max(0.008, ribbon.RadiusMeters);
                double tipSign = ribbon.CenterlinePoints[0].Y >= 0.0 ? 1.0 : -1.0;
                const int helixSteps = 28;
                var helix = new List<SKPoint>(helixSteps + 1);
                for (int k = 0; k <= helixSteps; k++)
                {
                    double u = k / (double)helixSteps;
                    var center = SamplePolyline(ribbon.CenterlinePoints, u);
                    double localRad = radius * (0.65 + 0.85 * Math.Sqrt(u));
                    double angle = tipSign * (k * 0.65 - phaseRad);
                    var pr = Camera.Project(
                        center.X,
                        center.Y + localRad * Math.Cos(angle),
                        center.Z + localRad * Math.Sin(angle),
                        w,
                        h);
                    if (pr.IsInFront)
                        helix.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
                }
                if (helix.Count >= 2)
                    vortexHelices.Add(helix.ToArray());
            }
        }

        // 5. 2g Deflected beam ghost overlay + Ruling 329 D1 disclosure caption
        SKPoint[] ghostSegments = [];
        string? deflectionCaption = null;
        if (ShowDeflectionGhost && StiffnessGhost is { } stiff && stiff.TwoG.Spine.Count >= 2)
        {
            ghostSegments = BuildDeflectionGhostSegments(stiff, bounds3d, w, h);
            deflectionCaption = StudioCopy.FormatDeflectionGhostCaption(
                stiff.TwoG.TipDeflectionPercentSemispan,
                stiff.TwoG.TipTwistDeg);
        }

        // 6. Interactive 3D spanwise cutting plane (⇄ Slice η) + grip handle
        SliceHitGeometry? sliceHit = null;
        SKPoint[]? sliceQuad = null;
        SKPoint[]? sliceRailSegments = null;
        SKPoint[]? sliceTicks = null;
        SKPoint[]? sliceLoop = null;
        Rect? slicePillBounds = null;
        string? slicePillLabel = null;
        bool sliceActive = sliceHovered || sliceDragging;

        if (ShowSlicePlane && hasContent)
        {
            double eta = ClampEta(SliceEta);
            double yCut = eta * bounds3d.HalfSpanMeters;

            var p0 = Camera.Project(bounds3d.SliceFrontX, yCut, bounds3d.SliceBottomZ, w, h);
            var p1 = Camera.Project(bounds3d.SliceAftX, yCut, bounds3d.SliceBottomZ, w, h);
            var p2 = Camera.Project(bounds3d.SliceAftX, yCut, bounds3d.SliceTopZ, w, h);
            var p3 = Camera.Project(bounds3d.SliceFrontX, yCut, bounds3d.SliceTopZ, w, h);

            sliceQuad =
            [
                new SKPoint((float)p0.ScreenX, (float)p0.ScreenY),
                new SKPoint((float)p1.ScreenX, (float)p1.ScreenY),
                new SKPoint((float)p2.ScreenX, (float)p2.ScreenY),
                new SKPoint((float)p3.ScreenX, (float)p3.ScreenY)
            ];

            var handleProj = Camera.Project(bounds3d.MidX, yCut, bounds3d.SliceTopZ, w, h);
            slicePillLabel = StudioCopy.FormatSliceHandleLabel(eta);
            double pillW = Math.Max(108.0, slicePillLabel.Length * (fontSize * 0.62) + 18.0);
            double pillH = Math.Max(24.0, fontSize + 12.0);
            double hx = Math.Clamp(handleProj.ScreenX, pillW * 0.5 + 8.0, Math.Max(pillW * 0.5 + 8.0, w - pillW * 0.5 - 8.0));
            double hy = Math.Clamp(handleProj.ScreenY, pillH * 0.5 + 8.0, Math.Max(pillH * 0.5 + 8.0, h - pillH * 0.5 - 8.0));
            slicePillBounds = new Rect(hx - pillW * 0.5, hy - pillH * 0.5, pillW, pillH);

            sliceHit = new SliceHitGeometry(
                slicePillBounds.Value,
                new Point(p3.ScreenX, p3.ScreenY),
                new Point(p2.ScreenX, p2.ScreenY),
                new Point(p0.ScreenX, p0.ScreenY),
                new Point(p3.ScreenX, p3.ScreenY),
                bounds3d.HalfSpanMeters,
                bounds3d.MidX,
                bounds3d.SliceTopZ);

            if (sliceActive)
            {
                var rPort = Camera.Project(bounds3d.MidX, StudioCamera3D.MinSliceEta * bounds3d.HalfSpanMeters, bounds3d.SliceTopZ, w, h);
                var rStbd = Camera.Project(bounds3d.MidX, StudioCamera3D.MaxSliceEta * bounds3d.HalfSpanMeters, bounds3d.SliceTopZ, w, h);
                sliceRailSegments =
                [
                    new SKPoint((float)rPort.ScreenX, (float)rPort.ScreenY),
                    new SKPoint((float)rStbd.ScreenX, (float)rStbd.ScreenY)
                ];
                double[] tickEtas = [-0.91, 0.0, 0.28, 0.91];
                sliceTicks = new SKPoint[tickEtas.Length];
                for (int t = 0; t < tickEtas.Length; t++)
                {
                    var tp = Camera.Project(bounds3d.MidX, tickEtas[t] * bounds3d.HalfSpanMeters, bounds3d.SliceTopZ, w, h);
                    sliceTicks[t] = new SKPoint((float)tp.ScreenX, (float)tp.ScreenY);
                }
            }

            if (useFlowBundle && Bundle is not null)
                sliceLoop = BuildSliceContourLoop(Bundle, eta, w, h);
            else if (CandidateSurface is { } candSurface)
                sliceLoop = BuildCandidateSliceContourLoop(candSurface, eta, w, h);
        }

        // 7. Clickable causality hotspot pins
        var hotspots = new List<ProjectedHotspot>();
        var hotspotMarkers = new List<(Point Center, int Ordinal, bool Selected)>();
        if (useFlowBundle && ShowHotspots && Bundle?.HotspotPins is { Count: > 0 } pins)
        {
            for (int i = 0; i < pins.Count; i++)
            {
                var pin = pins[i];
                var pr = Camera.Project(pin.X, pin.Y, pin.Z + 0.008, w, h);
                if (!pr.IsInFront)
                    continue;
                double cx = Math.Clamp(pr.ScreenX, 18.0, Math.Max(18.0, w - 18.0));
                double cy = Math.Clamp(pr.ScreenY, 18.0, Math.Max(18.0, h - 24.0));
                var center = new Point(cx, cy);
                hotspots.Add(new ProjectedHotspot(pin, center, i + 1));
                hotspotMarkers.Add((center, i + 1, string.Equals(SelectedHotspotPinId, pin.PinId, StringComparison.Ordinal)));
            }
        }

        // 8. Compact 3D orientation triad + camera HUD
        var triad = BuildOrientationTriad();
        string hudTitle = StudioCopy.CameraHudLabel(CameraPreset, Camera.IsFreeOrbit);
        string hudSub = string.Create(
            CultureInfo.InvariantCulture,
            $"az {Math.Round(Camera.YawDeg):0}\u00B0 \u00B7 el {Math.Round(Camera.PitchDeg):0}\u00B0");

        string? statusBanner = IsLoading
            ? StudioCopy.LoadingViewportCaption
            : IsFlowStale
                ? StudioCopy.StaleFlowCaption
                : null;
        string? emptyTitle = !hasContent && !IsLoading ? StudioCopy.EmptyViewportTitle : null;
        string? emptyDetail = !hasContent && !IsLoading ? StudioCopy.EmptyViewportDetail : null;

        string? streamlineCaption = streamlines.Count > 0
            ? (StreamlineAnimationActive && !ReducedMotion
                ? StudioCopy.StreamlinesSteadyCaption
                : $"{StudioCopy.StreamlinesSteadyCaption} \u00B7 {StudioCopy.StreamlinesPausedCaption}")
            : null;

        string? flowFieldCaption = FlowFieldCaption(useFlowBundle ? Bundle : null);

        double buildMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var stats = new StudioViewportRenderStats(
            MeshTriangleCount: triangleCount,
            MeshVertexCount: triPts.Length,
            StreamlineCount: streamlines.Count,
            StreamlineSegmentCount: streamlineSegCount,
            VortexRibbonCount: vortexCores.Count,
            DeflectionGhostSegmentCount: ghostSegments.Length / 2,
            HotspotPinCount: hotspots.Count,
            SlicePlaneRendered: sliceQuad is not null,
            HasSliceHandleHitTarget: sliceHit is not null,
            SliceHandleBounds: slicePillBounds ?? default,
            BuildDurationMs: buildMs,
            CameraPreset: CameraPreset,
            IsFreeOrbit: Camera.IsFreeOrbit,
            SliceEta: SliceEta,
            FieldMode: FieldMode,
            DeflectionDisclosureCaption: deflectionCaption,
            NoDataTriangleCount: noDataTriangleCount,
            ColorbarLabel: colorbarCaption,
            FlowFieldCaption: flowFieldCaption);

        var drawData = new ViewportFrameDrawData(
            Palette: palette,
            FontSize: fontSize,
            MonoFontName: monoFont,
            PropFontName: propFont,
            GridSegments: gridSegs,
            TrianglePoints: triPts,
            TriangleColors: triCols,
            EdgeSegments: edgeSegs.ToArray(),
            Streamlines: streamlines,
            VortexCores: vortexCores,
            VortexHelices: vortexHelices,
            DeflectionGhostSegments: ghostSegments,
            SliceQuad: sliceQuad,
            SliceRailSegments: sliceRailSegments,
            SliceTicks: sliceTicks,
            SliceLoop: sliceLoop,
            SlicePillBounds: slicePillBounds,
            SlicePillLabel: slicePillLabel,
            SliceActive: sliceActive,
            HotspotMarkers: hotspotMarkers,
            TriadOriginAndEnds: triad,
            CameraHudTitle: hudTitle,
            CameraHudSubtitle: hudSub,
            DeflectionCaption: deflectionCaption,
            ColorbarCaption: colorbarCaption,
            StreamlineCaption: streamlineCaption,
            FlowFieldCaption: flowFieldCaption,
            StatusBanner: statusBanner,
            EmptyTitle: emptyTitle,
            EmptyDetail: emptyDetail,
            AnimationPhase: animationPhase,
            AnimateMotion: StreamlineAnimationActive && !ReducedMotion,
            IsCpField: FieldMode == StudioFlowFieldMode.SurfaceCp,
            FieldMode: FieldMode);

        return new BuiltFrame(stats, sliceHit, hotspots, unshadedFillColors, drawData);
    }

    private bool UseFlowBundleTopology() =>
        Bundle is { SurfaceSamples.Count: >= 4 } && (!IsFlowStale || CandidateSurface is null);

    private ViewportBounds3D ActiveBounds3D() =>
        (UseFlowBundleTopology() ? EnsureTopology()?.Bounds3D : null)
        ?? EnsureCandidateTopology()?.Bounds3D
        ?? EnsureTopology()?.Bounds3D
        ?? DeriveBoundsFromStiffness(StiffnessGhost)
        ?? lastBounds3D;

    private SurfaceMeshTopology? EnsureTopology()
    {
        var bundle = Bundle;
        if (bundle is null || bundle.SurfaceSamples.Count < 4)
            return null;
        if (ReferenceEquals(cachedBundle, bundle) && cachedTopology is not null)
            return cachedTopology;

        cachedBundle = bundle;
        cachedTopology = BuildTopology(bundle.SurfaceSamples);
        return cachedTopology;
    }

    private CandidateMeshTopology? EnsureCandidateTopology()
    {
        var surface = CandidateSurface;
        if (surface is null || surface.Sections.Count < 2)
            return null;
        if (ReferenceEquals(cachedCandidateSurface, surface) && cachedCandidateTopology is not null)
            return cachedCandidateTopology;

        cachedCandidateSurface = surface;
        cachedCandidateTopology = BuildCandidateTopology(surface);
        return cachedCandidateTopology;
    }

    private static CandidateMeshTopology? BuildCandidateTopology(SurfaceView surface)
    {
        int rowCount = surface.Sections.Count;
        if (rowCount < 2)
            return null;

        int chordCount = surface.Sections[0].Upper.Count;
        for (int r = 0; r < rowCount; r++)
        {
            chordCount = Math.Min(chordCount, Math.Min(surface.Sections[r].Upper.Count, surface.Sections[r].Lower.Count));
        }
        if (chordCount < 2)
            return null;

        var vertices = new List<Point3>(rowCount * chordCount * 4);
        var triangles = new List<(int A, int B, int C)>(rowCount * chordCount * 8);
        var edges = new List<(int A, int B)>(rowCount * 16);

        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;

        int AddVertex(Point3 p)
        {
            if (p.X < minX) minX = p.X;
            if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.Y > maxY) maxY = p.Y;
            if (p.Z < minZ) minZ = p.Z;
            if (p.Z > maxZ) maxZ = p.Z;
            int idx = vertices.Count;
            vertices.Add(p);
            return idx;
        }

        foreach (bool mirrorPort in new[] { false, true })
        {
            var upperIdx = new int[rowCount, chordCount];
            var lowerIdx = new int[rowCount, chordCount];

            for (int r = 0; r < rowCount; r++)
            {
                var sec = surface.Sections[r];
                for (int c = 0; c < chordCount; c++)
                {
                    var pu = mirrorPort ? sec.Upper[c].Port() : sec.Upper[c];
                    var pl = mirrorPort ? sec.Lower[c].Port() : sec.Lower[c];
                    upperIdx[r, c] = AddVertex(pu);
                    lowerIdx[r, c] = AddVertex(pl);
                }
            }

            for (int r = 0; r + 1 < rowCount; r++)
            {
                for (int c = 0; c + 1 < chordCount; c++)
                {
                    int u00 = upperIdx[r, c];
                    int u01 = upperIdx[r, c + 1];
                    int u10 = upperIdx[r + 1, c];
                    int u11 = upperIdx[r + 1, c + 1];
                    triangles.Add((u00, u10, u01));
                    triangles.Add((u01, u10, u11));

                    int l00 = lowerIdx[r, c];
                    int l01 = lowerIdx[r, c + 1];
                    int l10 = lowerIdx[r + 1, c];
                    int l11 = lowerIdx[r + 1, c + 1];
                    triangles.Add((l00, l01, l10));
                    triangles.Add((l01, l11, l10));
                }

                // Spanwise leading & trailing edge silhouettes
                edges.Add((upperIdx[r, 0], upperIdx[r + 1, 0]));
                edges.Add((upperIdx[r, chordCount - 1], upperIdx[r + 1, chordCount - 1]));
            }

            // Close wingtip end-cap triangles between upper and lower tip curves
            int tipRow = rowCount - 1;
            for (int c = 0; c + 1 < chordCount; c++)
            {
                triangles.Add((upperIdx[tipRow, c], lowerIdx[tipRow, c], upperIdx[tipRow, c + 1]));
                triangles.Add((upperIdx[tipRow, c + 1], lowerIdx[tipRow, c], lowerIdx[tipRow, c + 1]));
            }

            // Authored station ribs & wingtip outline loops
            for (int r = 0; r < rowCount; r++)
            {
                if (mirrorPort && r == 0)
                    continue;
                bool isAuthoredOrTip = surface.Sections[r].Assignment is not null || r == tipRow;
                if (!isAuthoredOrTip)
                    continue;

                for (int c = 0; c + 1 < chordCount; c++)
                {
                    edges.Add((upperIdx[r, c], upperIdx[r, c + 1]));
                    edges.Add((lowerIdx[r, c], lowerIdx[r, c + 1]));
                }
                edges.Add((upperIdx[r, chordCount - 1], lowerIdx[r, chordCount - 1]));
            }
        }

        if (!double.IsFinite(minX))
            return null;

        var bounds = new ViewportBounds3D(minX, maxX, minY, maxY, minZ, maxZ);
        return new CandidateMeshTopology(vertices, triangles, edges, bounds);
    }

    private static SurfaceMeshTopology? BuildTopology(IReadOnlyList<FlowSurfaceSample> rawSamples)
    {
        bool hasPort = false;
        foreach (var s in rawSamples)
        {
            if (s.Eta < -1e-4 || s.Y < -1e-5)
            {
                hasPort = true;
                break;
            }
        }

        // If the bundle supplied starboard-only samples, mirror the port half cleanly so a full wing renders.
        var samples = new List<FlowSurfaceSample>(hasPort ? rawSamples.Count : rawSamples.Count * 2);
        samples.AddRange(rawSamples);
        if (!hasPort)
        {
            foreach (var s in rawSamples)
            {
                if (Math.Abs(s.Eta) < 1e-5 && Math.Abs(s.Y) < 1e-6)
                    continue;
                samples.Add(s with { Eta = -s.Eta, Y = -s.Y });
            }
        }

        var triangles = new List<(int A, int B, int C)>();
        var leIndices = new List<int>();
        var teIndices = new List<int>();

        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
        double maxAbsCp = 1.0;
        double minCfX = 0.0, maxCfX = 0.004;
        double maxYPlus = 1.0;
        double minVCrit = double.PositiveInfinity, maxVCrit = double.NegativeInfinity;

        for (int i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            if (s.X < minX) minX = s.X;
            if (s.X > maxX) maxX = s.X;
            if (s.Y < minY) minY = s.Y;
            if (s.Y > maxY) maxY = s.Y;
            if (s.Z < minZ) minZ = s.Z;
            if (s.Z > maxZ) maxZ = s.Z;
            if (double.IsFinite(s.Cp)) maxAbsCp = Math.Max(maxAbsCp, Math.Abs(s.Cp));
            if (double.IsFinite(s.CfX))
            {
                minCfX = Math.Min(minCfX, s.CfX);
                maxCfX = Math.Max(maxCfX, s.CfX);
            }
            if (s.YPlus is { } yp && double.IsFinite(yp))
                maxYPlus = Math.Max(maxYPlus, yp);
            if (s.VCritKnots is { } vc && double.IsFinite(vc))
            {
                minVCrit = Math.Min(minVCrit, vc);
                maxVCrit = Math.Max(maxVCrit, vc);
            }
        }
        if (!double.IsFinite(minVCrit)) { minVCrit = 15.0; maxVCrit = 35.0; }

        foreach (bool isUpper in new[] { false, true })
        {
            var rows = samples
                .Select((sample, index) => (Sample: sample, Index: index))
                .Where(item => item.Sample.IsUpper == isUpper)
                .GroupBy(item => Math.Round(item.Sample.Eta, 3))
                .OrderBy(group => group.Key)
                .Select(group => group.OrderBy(item => item.Sample.XOverC).ToList())
                .Where(row => row.Count >= 2)
                .ToList();

            if (isUpper)
            {
                foreach (var row in rows)
                {
                    leIndices.Add(row[0].Index);
                    teIndices.Add(row[^1].Index);
                }
            }

            for (int r = 0; r + 1 < rows.Count; r++)
            {
                var rowA = rows[r];
                var rowB = rows[r + 1];
                int n = Math.Min(rowA.Count, rowB.Count);
                for (int c = 0; c + 1 < n; c++)
                {
                    int i00 = rowA[c].Index;
                    int i01 = rowA[c + 1].Index;
                    int i10 = rowB[c].Index;
                    int i11 = rowB[c + 1].Index;
                    if (isUpper)
                    {
                        triangles.Add((i00, i10, i01));
                        triangles.Add((i01, i10, i11));
                    }
                    else
                    {
                        triangles.Add((i00, i01, i10));
                        triangles.Add((i01, i11, i10));
                    }
                }
            }
        }

        if (!double.IsFinite(minX))
            return null;

        var bounds = new ViewportBounds3D(minX, maxX, minY, maxY, minZ, maxZ);
        return new SurfaceMeshTopology(samples, triangles, leIndices, teIndices, bounds, maxAbsCp, minCfX, maxCfX, maxYPlus, minVCrit, maxVCrit);
    }

    private SKPoint[] BuildHorizonGrid(ViewportBounds3D bounds, double w, double h)
    {
        double z = bounds.SliceBottomZ;
        double halfY = bounds.HalfSpanMeters * 1.15;
        double x0 = bounds.SliceFrontX - 0.12;
        double x1 = bounds.SliceAftX + 0.22;
        var pts = new List<SKPoint>(48);

        for (int i = -2; i <= 2; i++)
        {
            double y = (i / 2.0) * halfY;
            var a = Camera.Project(x0, y, z, w, h);
            var b = Camera.Project(x1, y, z, w, h);
            if (a.IsInFront && b.IsInFront)
            {
                pts.Add(new SKPoint((float)a.ScreenX, (float)a.ScreenY));
                pts.Add(new SKPoint((float)b.ScreenX, (float)b.ScreenY));
            }
        }

        for (int k = 0; k <= 4; k++)
        {
            double x = x0 + (x1 - x0) * (k / 4.0);
            var a = Camera.Project(x, -halfY, z, w, h);
            var b = Camera.Project(x, halfY, z, w, h);
            if (a.IsInFront && b.IsInFront)
            {
                pts.Add(new SKPoint((float)a.ScreenX, (float)a.ScreenY));
                pts.Add(new SKPoint((float)b.ScreenX, (float)b.ScreenY));
            }
        }

        return pts.ToArray();
    }

    private SKPoint[] BuildDeflectionGhostSegments(StiffnessSizingResult stiff, ViewportBounds3D bounds, double w, double h)
    {
        var spine = stiff.TwoG.Spine;
        double chordBase = Math.Max(0.06, bounds.MaxX - bounds.MinX);
        var segments = new List<SKPoint>(spine.Count * 12);

        foreach (double sign in new[] { -1.0, 1.0 })
        {
            SKPoint? prevLe = null;
            SKPoint? prevTe = null;
            for (int i = 0; i < spine.Count; i++)
            {
                var st = spine[i];
                double absEta = Math.Clamp(Math.Abs(st.Eta), 0.0, 1.0);
                double localChord = chordBase * Math.Max(0.25, 1.0 - 0.55 * absEta * absEta);
                var (sinTwist, cosTwist) = double.SinCosPi(st.TwistDegrees / 180.0);
                double y = sign * st.SpanY;
                double xCenter = bounds.MidX + 0.03 * absEta * absEta;
                double zCenter = bounds.MinZ + 0.5 * (bounds.MaxZ - bounds.MinZ) + st.DeflectionMeters;

                double dxHalf = 0.5 * localChord * cosTwist;
                double dzHalf = 0.5 * localChord * sinTwist;

                // Nose-up positive twist raises LE (+dzHalf) and lowers TE (-dzHalf).
                var pLe = Camera.Project(xCenter - dxHalf, y, zCenter + dzHalf, w, h);
                var pTe = Camera.Project(xCenter + dxHalf, y, zCenter - dzHalf, w, h);
                if (!pLe.IsInFront || !pTe.IsInFront)
                    continue;

                var skLe = new SKPoint((float)pLe.ScreenX, (float)pLe.ScreenY);
                var skTe = new SKPoint((float)pTe.ScreenX, (float)pTe.ScreenY);

                if (prevLe is { } a)
                {
                    segments.Add(a);
                    segments.Add(skLe);
                }
                if (prevTe is { } b)
                {
                    segments.Add(b);
                    segments.Add(skTe);
                }
                if (i == 0 || i == spine.Count / 2 || i == spine.Count - 1)
                {
                    segments.Add(skLe);
                    segments.Add(skTe);
                }

                prevLe = skLe;
                prevTe = skTe;
            }
        }

        return segments.ToArray();
    }

    private SKPoint[]? BuildSliceContourLoop(FlowArtifactBundle bundle, double eta, double w, double h)
    {
        // Prefer nearest FlowSectionSlice if available; otherwise extract closest spanwise row from SurfaceSamples.
        if (bundle.SectionSlices.Count > 0)
        {
            FlowSectionSlice? nearest = null;
            double bestDelta = double.PositiveInfinity;
            foreach (var sl in bundle.SectionSlices)
            {
                double delta = Math.Abs(sl.Eta - eta);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    nearest = sl;
                }
            }

            if (nearest is not null && (nearest.UpperSamples.Count >= 2 || nearest.LowerSamples.Count >= 2))
            {
                double targetY = eta * lastBounds3D.HalfSpanMeters;
                var loop = new List<SKPoint>(nearest.UpperSamples.Count + nearest.LowerSamples.Count + 1);
                foreach (var s in nearest.UpperSamples.OrderBy(p => p.XOverC))
                {
                    var pr = Camera.Project(s.X, targetY, s.Z + 0.001, w, h);
                    if (pr.IsInFront) loop.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
                }
                foreach (var s in nearest.LowerSamples.OrderByDescending(p => p.XOverC))
                {
                    var pr = Camera.Project(s.X, targetY, s.Z - 0.001, w, h);
                    if (pr.IsInFront) loop.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
                }
                if (loop.Count >= 3)
                    return loop.ToArray();
            }
        }

        var topo = EnsureTopology();
        if (topo is null)
            return null;

        double targetRowEta = 0.0;
        double bestEtaDiff = double.PositiveInfinity;
        for (int i = 0; i < topo.Samples.Count; i++)
        {
            double diff = Math.Abs(topo.Samples[i].Eta - eta);
            if (diff < bestEtaDiff)
            {
                bestEtaDiff = diff;
                targetRowEta = topo.Samples[i].Eta;
            }
        }

        double yShift = eta * topo.Bounds3D.HalfSpanMeters;
        var upper = new List<FlowSurfaceSample>();
        var lower = new List<FlowSurfaceSample>();
        for (int i = 0; i < topo.Samples.Count; i++)
        {
            var s = topo.Samples[i];
            if (Math.Abs(s.Eta - targetRowEta) < 0.015)
            {
                if (s.IsUpper) upper.Add(s);
                else lower.Add(s);
            }
        }
        upper.Sort((a, b) => a.XOverC.CompareTo(b.XOverC));
        lower.Sort((a, b) => b.XOverC.CompareTo(a.XOverC));
        var pts = new List<SKPoint>(upper.Count + lower.Count);
        foreach (var s in upper)
        {
            var pr = Camera.Project(s.X, yShift, s.Z + 0.001, w, h);
            if (pr.IsInFront) pts.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
        }
        foreach (var s in lower)
        {
            var pr = Camera.Project(s.X, yShift, s.Z - 0.001, w, h);
            if (pr.IsInFront) pts.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
        }
        return pts.Count >= 3 ? pts.ToArray() : null;
    }

    private SKPoint[]? BuildCandidateSliceContourLoop(SurfaceView surface, double eta, double w, double h)
    {
        if (surface.Sections.Count == 0)
            return null;

        double absEta = Math.Clamp(Math.Abs(eta), 0.0, 1.0);
        double signY = eta < 0.0 ? -1.0 : 1.0;

        int lo = 0;
        while (lo + 1 < surface.Sections.Count && surface.Sections[lo + 1].Eta <= absEta)
            lo++;
        int hi = Math.Min(surface.Sections.Count - 1, lo + 1);

        var secLo = surface.Sections[lo];
        var secHi = surface.Sections[hi];
        double denom = secHi.Eta - secLo.Eta;
        double frac = denom > 1e-9 ? Math.Clamp((absEta - secLo.Eta) / denom, 0.0, 1.0) : 0.0;

        int n = Math.Min(Math.Min(secLo.Upper.Count, secHi.Upper.Count), Math.Min(secLo.Lower.Count, secHi.Lower.Count));
        if (n < 2)
            return null;

        var pts = new List<SKPoint>(n * 2);
        for (int c = 0; c < n; c++)
        {
            var a = secLo.Upper[c];
            var b = secHi.Upper[c];
            double x = a.X + (b.X - a.X) * frac;
            double y = signY * (a.Y + (b.Y - a.Y) * frac);
            double z = a.Z + (b.Z - a.Z) * frac + 0.0005;
            var pr = Camera.Project(x, y, z, w, h);
            if (pr.IsInFront)
                pts.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
        }
        for (int c = n - 1; c >= 0; c--)
        {
            var a = secLo.Lower[c];
            var b = secHi.Lower[c];
            double x = a.X + (b.X - a.X) * frac;
            double y = signY * (a.Y + (b.Y - a.Y) * frac);
            double z = a.Z + (b.Z - a.Z) * frac - 0.0005;
            var pr = Camera.Project(x, y, z, w, h);
            if (pr.IsInFront)
                pts.Add(new SKPoint((float)pr.ScreenX, (float)pr.ScreenY));
        }

        return pts.Count >= 3 ? pts.ToArray() : null;
    }

    private SKPoint[] BuildOrientationTriad()
    {
        const float ox = 32f;
        const float oy = 28f;
        const float len = 17f;

        SKPoint AxisEnd(double ax, double ay, double az)
        {
            double sx = ax * Camera.Right.X + ay * Camera.Right.Y + az * Camera.Right.Z;
            double sy = ax * Camera.Up.X + ay * Camera.Up.Y + az * Camera.Up.Z;
            return new SKPoint(ox + (float)(sx * len), oy - (float)(sy * len));
        }

        return [new SKPoint(ox, oy), AxisEnd(1, 0, 0), AxisEnd(0, 1, 0), AxisEnd(0, 0, 1)];
    }

    private bool TrySampleFieldColor(
        FlowSurfaceSample sample,
        SurfaceMeshTopology topo,
        SKColor[] vikStops,
        SKColor[] batlowStops,
        SKColor fallback,
        out SKColor color)
    {
        if (FieldMode == StudioFlowFieldMode.SurfaceCp)
        {
            if (!double.IsFinite(sample.Cp))
            {
                color = default;
                return false;
            }
            double maxAbs = Math.Max(1.0, topo.MaxAbsCp);
            double t = Math.Clamp(0.5 + 0.5 * (sample.Cp / maxAbs), 0.0, 1.0);
            color = SampleRamp(vikStops, t, fallback);
            return true;
        }

        if (FieldMode == StudioFlowFieldMode.YPlusWall)
        {
            if (sample.YPlus is not { } yp || !double.IsFinite(yp) || yp < 0.0)
            {
                color = default;
                return false;
            }
            // Spec C5.1 discrete wall-treatment bands (<1, 1-5, 5-30, 30-300, >300) mapped onto Crameri batlow stops.
            int band = YPlusBandIndex(yp);
            color = batlowStops.Length > 0
                ? batlowStops[Math.Clamp(band, 0, batlowStops.Length - 1)]
                : fallback;
            return true;
        }

        if (FieldMode == StudioFlowFieldMode.CavitationVCrit)
        {
            if (sample.VCritKnots is not { } vc || !double.IsFinite(vc))
            {
                color = default;
                return false;
            }
            double vcSpan = Math.Max(0.5, topo.MaxVCrit - topo.MinVCrit);
            double tVc = Math.Clamp((vc - topo.MinVCrit) / vcSpan, 0.0, 1.0);
            color = SampleRamp(batlowStops, tVc, fallback);
            return true;
        }

        // Signed Cf,x shares Cp's zero-centered vik ramp. Cf,x = 0 is the neutral stop, so reversal stays distinct from attached shear.
        if (!double.IsFinite(sample.CfX))
        {
            color = default;
            return false;
        }
        color = SampleZeroCentered(vikStops, sample.CfX, ShearScale(topo.MinCfX, topo.MaxCfX), fallback);
        return true;
    }

    /// <summary>Half a unit of <paramref name="scale"/> on each side of zero. Zero maps to the middle of the ramp.</summary>
    public static double ZeroCenteredT(double value, double scale)
    {
        double span = Math.Abs(scale) < 1e-12 ? 1.0 : Math.Abs(scale);
        return Math.Clamp(0.5 + 0.5 * (value / span), 0.0, 1.0);
    }

    /// <summary>The larger absolute Cf,x on the surface, so the legend and the fill pin zero at the same place.</summary>
    public static double ShearScale(double minCfX, double maxCfX)
    {
        double scale = Math.Max(Math.Abs(minCfX), Math.Abs(maxCfX));
        return scale < 1e-12 ? 1e-4 : scale;
    }

    public static SKColor SampleZeroCentered(SKColor[] stops, double value, double scale, SKColor fallback) =>
        SampleRamp(stops, ZeroCenteredT(value, scale), fallback);

    internal static int YPlusBandIndex(double yPlus) =>
        yPlus < 1.0 ? 0
        : yPlus < 5.0 ? 1
        : yPlus < 30.0 ? 2
        : yPlus <= 300.0 ? 3
        : 4;

    private static SKColor[] ExtractValidStops(SKColor?[] stops)
    {
        int count = 0;
        for (int i = 0; i < stops.Length; i++)
            if (stops[i].HasValue) count++;
        if (count == 0) return [];
        var valid = new SKColor[count];
        int idx = 0;
        for (int i = 0; i < stops.Length; i++)
            if (stops[i] is { } c) valid[idx++] = c;
        return valid;
    }

    private static SKColor SampleRamp(SKColor[] valid, double t, SKColor fallback)
    {
        if (valid.Length == 0)
            return fallback;
        if (valid.Length == 1)
            return valid[0];

        double scaled = Math.Clamp(t, 0.0, 1.0) * (valid.Length - 1);
        int idx = Math.Min(valid.Length - 2, (int)Math.Floor(scaled));
        double frac = scaled - idx;
        var a = valid[idx];
        var b = valid[idx + 1];
        byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * frac);
        return new SKColor(Mix(a.Red, b.Red), Mix(a.Green, b.Green), Mix(a.Blue, b.Blue), Mix(a.Alpha, b.Alpha));
    }

    private static float ComputeTriangleShade(FlowSurfaceSample a, FlowSurfaceSample b, FlowSurfaceSample c, FlowPoint3D eyeDir)
    {
        double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
        double vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        double nx = uy * vz - uz * vy;
        double ny = uz * vx - ux * vz;
        double nz = ux * vy - uy * vx;
        double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (len < 1e-12)
            return 0.90f;
        double ndot = Math.Abs((nx * eyeDir.X + ny * eyeDir.Y + nz * eyeDir.Z) / len);
        return (float)(0.74 + 0.26 * Math.Clamp(ndot, 0.0, 1.0));
    }

    private static float ComputePoint3NormalDot(Point3 a, Point3 b, Point3 c, FlowPoint3D eyeDir)
    {
        double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
        double vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        double nx = uy * vz - uz * vy;
        double ny = uz * vx - ux * vz;
        double nz = ux * vy - uy * vx;
        double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (len < 1e-12)
            return 0.65f;
        return (float)Math.Clamp(Math.Abs((nx * eyeDir.X + ny * eyeDir.Y + nz * eyeDir.Z) / len), 0.0, 1.0);
    }

    private static SKColor BlendColors(SKColor a, SKColor b, float t)
    {
        float f = Math.Clamp(t, 0f, 1f);
        byte Mix(byte x, byte y) => (byte)Math.Clamp((int)Math.Round(x + (y - x) * f), 0, 255);
        return new SKColor(Mix(a.Red, b.Red), Mix(a.Green, b.Green), Mix(a.Blue, b.Blue), Mix(a.Alpha, b.Alpha));
    }

    private static SKColor ApplyShade(SKColor color, float shade)
    {
        byte Scale(byte ch) => (byte)Math.Clamp((int)Math.Round(ch * shade), 0, 255);
        return new SKColor(Scale(color.Red), Scale(color.Green), Scale(color.Blue), color.Alpha);
    }

    private static void AppendPolylineSegments(List<SKPoint> target, IReadOnlyList<int> indices, StudioProjectedPoint[] projected)
    {
        for (int i = 0; i + 1 < indices.Count; i++)
        {
            var a = projected[indices[i]];
            var b = projected[indices[i + 1]];
            if (!a.IsInFront || !b.IsInFront)
                continue;
            target.Add(new SKPoint((float)a.ScreenX, (float)a.ScreenY));
            target.Add(new SKPoint((float)b.ScreenX, (float)b.ScreenY));
        }
    }

    private static FlowPoint3D SamplePolyline(IReadOnlyList<FlowPoint3D> pts, double u)
    {
        double scaled = Math.Clamp(u, 0.0, 1.0) * (pts.Count - 1);
        int idx = Math.Min(pts.Count - 2, (int)Math.Floor(scaled));
        double f = scaled - idx;
        var a = pts[idx];
        var b = pts[idx + 1];
        return new FlowPoint3D(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f, a.Z + (b.Z - a.Z) * f);
    }

    private static ViewportBounds3D? DeriveBoundsFromStiffness(StiffnessSizingResult? stiff)
    {
        if (stiff is null || stiff.TwoG.Spine.Count < 2)
            return null;
        double half = Math.Max(0.10, stiff.HalfSpanMeters);
        double maxDef = Math.Max(0.04, Math.Abs(stiff.TwoG.TipDeflectionMeters) * 1.3);
        return new ViewportBounds3D(-0.08, 0.14, -half, half, -0.05, maxDef);
    }

    /// <summary>A bundle written before streamlines were read from the solved flow names no velocity sample and no reason.</summary>
    public const string OlderFlowResultNote =
        "This flow result was saved before streamlines were read from the solved flow, so none are drawn. Solve again to see them."; // COPY-1195

    /// <summary>Why the streamlines or the tip vortex are not drawn for <paramref name="bundle"/> (Ruling 333 D5); null when both are.</summary>
    public static string? FlowFieldCaption(FlowArtifactBundle? bundle) =>
        bundle is null ? null : bundle.FlowFieldNote ?? (bundle.FlowFieldSource is null ? OlderFlowResultNote : null);

    private ViewportPalette ResolvePalette() =>
        new(
            Viewport: ToSkColor(ResolveBrush("ViewportBrush")),
            Grid: ToSkColor(ResolveBrush("ViewportGridBrush")),
            Ink: ToSkColor(ResolveBrush("ViewportInkBrush")),
            Soft: ToSkColor(ResolveBrush("PlanSoftBrush")),
            Mute: ToSkColor(ResolveBrush("PlanMuteBrush")),
            Foil: ToSkColor(ResolveBrush("FoilBrush")),
            FoilShadeLit: ToSkColor(ResolveBrush("FoilShadeLitBrush")),
            FoilEdge: ToSkColor(ResolveBrush("FoilEdgeBrush")),
            Station: ToSkColor(ResolveBrush("StationBrush")),
            OnPrimary: ToSkColor(ResolveBrush("OnPrimaryBrush")),
            Guided: ToSkColor(ResolveBrush("GuidedPreviewBrush")),
            Warning: ToSkColor(ResolveBrush("PlanWarningBrush")),
            Danger: ToSkColor(ResolveBrush("PlanDangerBrush")),
            VikStops:
            [
                ToSkColor(ResolveBrush("VikNeg2Brush")),
                ToSkColor(ResolveBrush("VikNeg1Brush")),
                ToSkColor(ResolveBrush("VikZeroBrush")),
                ToSkColor(ResolveBrush("VikPos1Brush")),
                ToSkColor(ResolveBrush("VikPos2Brush"))
            ],
            BatlowStops:
            [
                ToSkColor(ResolveBrush("Batlow0Brush")),
                ToSkColor(ResolveBrush("Batlow1Brush")),
                ToSkColor(ResolveBrush("Batlow2Brush")),
                ToSkColor(ResolveBrush("Batlow3Brush")),
                ToSkColor(ResolveBrush("Batlow4Brush"))
            ]);

    private Avalonia.Styling.ThemeVariant EffectiveThemeVariant()
    {
        var local = ActualThemeVariant;
        if (local is not null && local != Avalonia.Styling.ThemeVariant.Default)
            return local;
        var appTheme = Application.Current?.ActualThemeVariant;
        return appTheme is not null && appTheme != Avalonia.Styling.ThemeVariant.Default
            ? appTheme
            : Avalonia.Styling.ThemeVariant.Dark;
    }

    private IBrush? ResolveBrush(string key)
    {
        var theme = EffectiveThemeVariant();
        if (this.TryFindResource(key, theme, out object? local) && local is IBrush localBrush)
            return localBrush;
        if (Application.Current is not null &&
            Application.Current.TryFindResource(key, theme, out object? appVal) && appVal is IBrush appBrush)
            return appBrush;
        return null;
    }

    private string? ResolveFontFamilyName(string key)
    {
        var theme = EffectiveThemeVariant();
        if (this.TryFindResource(key, theme, out object? local) && local is FontFamily localFont)
            return localFont.Name;
        if (Application.Current is not null &&
            Application.Current.TryFindResource(key, theme, out object? appVal) && appVal is FontFamily appFont)
            return appFont.Name;
        return null;
    }

    private void DrawErrorFallback(DrawingContext context, Size size)
    {
        var brush = ResolveBrush("ViewportInkBrush") ?? ResolveBrush("InkBrush");
        if (brush is null)
            return;
        double fontSize = CanvasTypography.ResolveFontSize(this);
        var ft = new FormattedText(
            StudioCopy.ErrorViewportCaption,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            CanvasTypography.ResolveTypeface(this),
            fontSize,
            brush)
        {
            MaxTextWidth = Math.Max(120.0, size.Width - 32.0)
        };
        context.DrawText(ft, new Point(16.0, Math.Max(16.0, (size.Height - ft.Height) * 0.5)));
    }

    private static SKColor? ToSkColor(IBrush? brush) =>
        brush is ISolidColorBrush solid
            ? new SKColor(
                solid.Color.R,
                solid.Color.G,
                solid.Color.B,
                (byte)Math.Round(solid.Color.A * Math.Clamp(solid.Opacity, 0.0, 1.0)))
            : null;

    private Size EffectiveViewportSize()
    {
        if (Bounds.Width > 0 && Bounds.Height > 0)
            return Bounds.Size;
        double w = double.IsFinite(Width) && Width > 0 ? Width : 720.0;
        double h = double.IsFinite(Height) && Height > 0 ? Height : 480.0;
        return new Size(w, h);
    }

    private void UpdateAnimationTimerState()
    {
        if (StreamlineAnimationActive && !ReducedMotion && VisualRoot is not null)
        {
            if (!animationTimer.IsEnabled)
                animationTimer.Start();
        }
        else if (animationTimer.IsEnabled)
        {
            animationTimer.Stop();
        }
    }

    private static double ClampEta(double value) =>
        double.IsFinite(value)
            ? Math.Clamp(value, StudioCamera3D.MinSliceEta, StudioCamera3D.MaxSliceEta)
            : 0.0;

    private static double PointToSegmentDistance(Point p, Point a, Point b)
    {
        double vx = b.X - a.X;
        double vy = b.Y - a.Y;
        double len2 = vx * vx + vy * vy;
        if (len2 < 1e-6)
            return double.Hypot(p.X - a.X, p.Y - a.Y);
        double t = Math.Clamp(((p.X - a.X) * vx + (p.Y - a.Y) * vy) / len2, 0.0, 1.0);
        return double.Hypot(p.X - (a.X + t * vx), p.Y - (a.Y + t * vy));
    }

    private static void TryCapturePointer(IPointer? pointer, IInputElement? target)
    {
        try
        {
            pointer?.Capture(target);
        }
        catch (InvalidOperationException)
        {
            // Headless synthetic pointer in unit tests has no attached root; drag state still tracks cleanly.
        }
    }

    private void PublishLegendSnapshot(long frameSequence, LegendRenderSnapshot snapshot)
    {
        while (true)
        {
            var current = Volatile.Read(ref lastLegend);
            if (frameSequence < current.FrameSequence)
                return;
            var next = new VersionedLegendSnapshot(frameSequence, snapshot);
            if (ReferenceEquals(Interlocked.CompareExchange(ref lastLegend, next, current), current))
                return;
        }
    }

    private sealed class StudioViewportDrawOperation(
        Rect bounds,
        ViewportFrameDrawData data,
        StudioFlowViewportControl owner,
        long frameSequence) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature feature)
            {
                owner.leaseMissing = true;
                Dispatcher.UIThread.Post(owner.InvalidateVisual);
                return;
            }
            using var lease = feature.Lease();
            DrawScene(lease.SkCanvas, bounds, data);
        }

        private void DrawScene(SKCanvas canvas, Rect rect, ViewportFrameDrawData d)
        {
            var pal = d.Palette;
            if (pal.Viewport is { } bg)
            {
                using var bgPaint = new SKPaint { IsAntialias = false, Style = SKPaintStyle.Fill, Color = bg };
                canvas.DrawRect(new SKRect(0f, 0f, (float)rect.Width, (float)rect.Height), bgPaint);
            }

            // 1. 3D horizon reference grid
            if (d.GridSegments.Length >= 2 && pal.Grid is { } gridCol)
            {
                using var gridPaint = new SKPaint
                {
                    IsAntialias = true,
                    IsStroke = true,
                    StrokeWidth = 1.0f,
                    Color = gridCol.WithAlpha(115)
                };
                canvas.DrawPoints(SKPointMode.Lines, d.GridSegments, gridPaint);
            }

            // 2. Wing surface triangles via SKCanvas.DrawVertices (NATIVE-TEMPORARY-FINALIZED-MID-CALL safe)
            if (d.TrianglePoints.Length >= 3 && d.TriangleColors.Length == d.TrianglePoints.Length)
            {
                using var fill = new SKPaint { IsAntialias = false, Color = SKColors.White };
                using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, d.TrianglePoints, null, d.TriangleColors);
                canvas.DrawVertices(vertices, SKBlendMode.Modulate, fill);
                GC.KeepAlive(vertices);
            }

            // 3. Leading & trailing edge silhouette curves
            if (d.EdgeSegments.Length >= 2 && pal.FoilEdge is { } edgeCol)
            {
                using var edgePaint = new SKPaint
                {
                    IsAntialias = true,
                    IsStroke = true,
                    StrokeWidth = 1.5f,
                    StrokeCap = SKStrokeCap.Round,
                    Color = edgeCol.WithAlpha(215)
                };
                canvas.DrawPoints(SKPointMode.Lines, d.EdgeSegments, edgePaint);
            }

            // 4. 3D Streamlines
            if (d.Streamlines.Count > 0 && pal.Foil is { } foilCol)
            {
                float dashPhase = d.AnimateMotion ? -(float)d.AnimationPhase : 0f;
                using var dashEffect = SKPathEffect.CreateDash([12f, 7f], dashPhase);
                using var slPaint = new SKPaint
                {
                    IsAntialias = true,
                    IsStroke = true,
                    StrokeWidth = 1.3f,
                    StrokeCap = SKStrokeCap.Round,
                    Color = foilCol.WithAlpha(210),
                    PathEffect = dashEffect
                };
                foreach (var poly in d.Streamlines)
                    DrawPolyline(canvas, poly, slPaint);
            }

            // 5. Helical tip-vortex cores & filaments
            if (d.VortexCores.Count > 0 && pal.Guided is { } guidedCol)
            {
                using var corePaint = new SKPaint
                {
                    IsAntialias = true,
                    IsStroke = true,
                    StrokeWidth = 6.0f,
                    StrokeCap = SKStrokeCap.Round,
                    Color = guidedCol.WithAlpha(96)
                };
                foreach (var core in d.VortexCores)
                    DrawPolyline(canvas, core, corePaint);

                using var helixPaint = new SKPaint
                {
                    IsAntialias = true,
                    IsStroke = true,
                    StrokeWidth = 1.5f,
                    StrokeCap = SKStrokeCap.Round,
                    Color = guidedCol.WithAlpha(235)
                };
                foreach (var helix in d.VortexHelices)
                    DrawPolyline(canvas, helix, helixPaint);
            }

            // 6. 2g Deflected beam ghost overlay
            if (d.DeflectionGhostSegments.Length >= 2 && pal.Station is { } ghostCol)
            {
                using var ghostDash = SKPathEffect.CreateDash([6f, 4f], 0f);
                using var ghostPaint = new SKPaint
                {
                    IsAntialias = true,
                    IsStroke = true,
                    StrokeWidth = 1.8f,
                    Color = ghostCol.WithAlpha(220),
                    PathEffect = ghostDash
                };
                canvas.DrawPoints(SKPointMode.Lines, d.DeflectionGhostSegments, ghostPaint);
            }

            // 7. Translucent 3D spanwise cutting plane (⇄ Slice η) + grip handle pill
            if (d.SliceQuad is { Length: 4 } quad && pal.Station is { } stCol)
            {
                using var quadPath = new SKPath();
                quadPath.MoveTo(quad[0]);
                quadPath.LineTo(quad[1]);
                quadPath.LineTo(quad[2]);
                quadPath.LineTo(quad[3]);
                quadPath.Close();

                using var quadFill = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill,
                    Color = stCol.WithAlpha(d.SliceActive ? (byte)52 : (byte)28)
                };
                canvas.DrawPath(quadPath, quadFill);

                using var sliceDash = SKPathEffect.CreateDash([5f, 4f], 0f);
                using var quadStroke = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = d.SliceActive ? 1.8f : 1.25f,
                    Color = stCol.WithAlpha(d.SliceActive ? (byte)245 : (byte)200),
                    PathEffect = sliceDash
                };
                canvas.DrawPath(quadPath, quadStroke);

                if (d.SliceRailSegments is { Length: 2 } rail)
                {
                    using var railDash = SKPathEffect.CreateDash([3f, 3f], 0f);
                    using var railPaint = new SKPaint
                    {
                        IsAntialias = true,
                        IsStroke = true,
                        StrokeWidth = 1.2f,
                        Color = stCol.WithAlpha(165),
                        PathEffect = railDash
                    };
                    canvas.DrawPoints(SKPointMode.Lines, rail, railPaint);
                }

                if (d.SliceTicks is { Length: > 0 } ticks)
                {
                    using var tickPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = stCol };
                    foreach (var tick in ticks)
                        canvas.DrawCircle(tick, 2.5f, tickPaint);
                }

                if (d.SliceLoop is { Length: >= 3 } loop)
                {
                    using var loopPath = new SKPath();
                    loopPath.MoveTo(loop[0]);
                    for (int i = 1; i < loop.Length; i++)
                        loopPath.LineTo(loop[i]);
                    loopPath.Close();

                    using var loopPaint = new SKPaint
                    {
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = d.SliceActive ? 2.5f : 2.0f,
                        Color = stCol
                    };
                    canvas.DrawPath(loopPath, loopPaint);
                }

                if (d.SlicePillBounds is { } pill && d.SlicePillLabel is not null)
                {
                    var skRect = new SKRect((float)pill.Left, (float)pill.Top, (float)pill.Right, (float)pill.Bottom);
                    float radius = (float)(pill.Height * 0.5);
                    var pillBg = d.SliceActive ? stCol : (pal.Soft ?? stCol.WithAlpha(40));
                    var pillFg = d.SliceActive ? (pal.OnPrimary ?? pal.Viewport ?? stCol) : stCol;

                    using var bgPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = pillBg };
                    using var borderPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, Color = stCol };
                    canvas.DrawRoundRect(skRect, radius, radius, bgPaint);
                    canvas.DrawRoundRect(skRect, radius, radius, borderPaint);

                    using var tf = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Bold);
                    using var textPaint = new SKPaint
                    {
                        IsAntialias = true,
                        Color = pillFg,
                        TextSize = Math.Max(11f, d.FontSize),
                        TextAlign = SKTextAlign.Center,
                        Typeface = tf
                    };
                    float textY = (float)(pill.Center.Y + textPaint.TextSize * 0.35f);
                    canvas.DrawText(d.SlicePillLabel, (float)pill.Center.X, textY, textPaint);
                }
            }

            // 8. Clickable causality hotspot pins
            if (d.HotspotMarkers.Count > 0 && pal.Station is { } pinCol)
            {
                using var tfPin = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Bold);
                foreach (var (center, ordinal, selected) in d.HotspotMarkers)
                {
                    var fillCol = selected ? pinCol : (pal.Soft ?? pinCol.WithAlpha(40));
                    var textCol = selected ? (pal.OnPrimary ?? pal.Viewport ?? pinCol) : pinCol;
                    using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = fillCol };
                    using var ringPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, Color = pinCol };
                    using var labelPaint = new SKPaint
                    {
                        IsAntialias = true,
                        Color = textCol,
                        TextSize = Math.Max(11f, d.FontSize),
                        TextAlign = SKTextAlign.Center,
                        Typeface = tfPin
                    };
                    var c = new SKPoint((float)center.X, (float)center.Y);
                    canvas.DrawCircle(c, 13f, fillPaint);
                    canvas.DrawCircle(c, 13f, ringPaint);
                    canvas.DrawText(ordinal.ToString(CultureInfo.InvariantCulture), c.X, c.Y + labelPaint.TextSize * 0.35f, labelPaint);
                }
            }

            // 9. Compact orientation triad + Camera HUD (top-left)
            if (d.TriadOriginAndEnds.Length == 4)
            {
                var o = d.TriadOriginAndEnds[0];
                SKColor?[] axisColors = [pal.Warning, pal.Station, pal.Guided];
                string[] axisLabels = ["X", "Y", "Z"];
                using var tfAxis = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Normal);
                for (int a = 0; a < 3; a++)
                {
                    if (axisColors[a] is not { } col)
                        continue;
                    var end = d.TriadOriginAndEnds[a + 1];
                    using var axPaint = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 1.6f, Color = col };
                    using var lblPaint = new SKPaint { IsAntialias = true, Color = col, TextSize = Math.Max(11f, d.FontSize), Typeface = tfAxis };
                    canvas.DrawLine(o, end, axPaint);
                    float lx = end.X + (end.X >= o.X ? 3f : -9f);
                    float ly = end.Y + (end.Y >= o.Y ? 9f : -3f);
                    canvas.DrawText(axisLabels[a], lx, ly, lblPaint);
                }
            }

            if (pal.Station is { } hudCol && pal.Mute is { } muteCol)
            {
                using var tfBold = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Bold);
                using var tfReg = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Normal);
                using var titlePaint = new SKPaint { IsAntialias = true, Color = hudCol, TextSize = Math.Max(11f, d.FontSize), Typeface = tfBold };
                using var subPaint = new SKPaint { IsAntialias = true, Color = muteCol, TextSize = Math.Max(11f, d.FontSize), Typeface = tfReg };
                canvas.DrawText(d.CameraHudTitle, 62f, 22f, titlePaint);
                canvas.DrawText(d.CameraHudSubtitle, 62f, 36f, subPaint);
            }

            // 10. Dynamic unit-bearing colorbar strip & Ruling 329 D1 deflection ghost caption (bottom-left)
            var nextLegend = LegendRenderSnapshot.Empty;
            float bottomCursorY = (float)(rect.Height - 12.0);
            if (d.FlowFieldCaption is not null && pal.Mute is { } noteCol)
            {
                using var tfNote = SKTypeface.FromFamilyName(d.PropFontName, SKFontStyle.Normal);
                using var notePaint = new SKPaint { IsAntialias = true, Color = noteCol, TextSize = Math.Max(11f, d.FontSize), Typeface = tfNote };
                canvas.DrawText(d.FlowFieldCaption, 14f, bottomCursorY, notePaint);
                bottomCursorY -= Math.Max(18f, d.FontSize + 7f);
            }
            if (d.DeflectionCaption is not null && pal.Mute is { } capCol)
            {
                using var tfCap = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Normal);
                using var capPaint = new SKPaint { IsAntialias = true, Color = capCol, TextSize = Math.Max(11f, d.FontSize), Typeface = tfCap };
                canvas.DrawText(d.DeflectionCaption, 14f, bottomCursorY, capPaint);
                bottomCursorY -= Math.Max(18f, d.FontSize + 7f);
            }

            if (d.ColorbarCaption is not null && pal.Mute is { } barTxtCol)
            {
                bool signedField = d.FieldMode is StudioFlowFieldMode.SurfaceCp or StudioFlowFieldMode.WallShear;
                bool yPlusBands = d.FieldMode == StudioFlowFieldMode.YPlusWall;
                var stops = signedField ? pal.VikStops : pal.BatlowStops;
                var validStops = new List<SKColor>(stops.Length);
                foreach (var sc in stops)
                    if (sc is { } c) validStops.Add(c);

                const float barX = 14f;
                const float barW = 84f;
                const float barH = 7f;
                float barY = bottomCursorY - 8f;
                if (yPlusBands && validStops.Count >= 5)
                {
                    float bandW = barW / 5f;
                    var swatches = new LegendSwatch[5];
                    for (int i = 0; i < 5; i++)
                    {
                        float x = barX + i * bandW;
                        var band = validStops[i];
                        using var bandPaint = new SKPaint { IsAntialias = false, Style = SKPaintStyle.Fill, Color = band };
                        canvas.DrawRect(SKRect.Create(x, barY, bandW, barH), bandPaint);
                        swatches[i] = new LegendSwatch(x, barY, bandW, barH, band.Red, band.Green, band.Blue);
                    }
                    nextLegend = new LegendRenderSnapshot("yplus", swatches, YPlusThresholdLabels);
                    using var tfTick = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Normal);
                    using var tickPaint = new SKPaint
                    {
                        IsAntialias = true,
                        Color = barTxtCol,
                        TextSize = Math.Max(11f, d.FontSize),
                        Typeface = tfTick,
                        TextAlign = SKTextAlign.Center
                    };
                    for (int i = 0; i < YPlusThresholdLabels.Length; i++)
                        canvas.DrawText(YPlusThresholdLabels[i], barX + (i + 1) * bandW, barY - 3f, tickPaint);
                }
                else if (validStops.Count >= 2)
                {
                    using var shader = SKShader.CreateLinearGradient(
                        new SKPoint(barX, barY),
                        new SKPoint(barX + barW, barY),
                        validStops.ToArray(),
                        SKShaderTileMode.Clamp);
                    using var barPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Shader = shader };
                    canvas.DrawRoundRect(new SKRect(barX, barY, barX + barW, barY + barH), 3f, 3f, barPaint);
                    var mid = validStops[validStops.Count / 2];
                    nextLegend = new LegendRenderSnapshot(
                        signedField ? "vik" : "batlow",
                        [new LegendSwatch(barX, barY, barW, barH, mid.Red, mid.Green, mid.Blue)],
                        []);
                }
                using var tfBar = SKTypeface.FromFamilyName(d.MonoFontName ?? d.PropFontName, SKFontStyle.Normal);
                using var lblBar = new SKPaint { IsAntialias = true, Color = barTxtCol, TextSize = Math.Max(11f, d.FontSize), Typeface = tfBar };
                string legendText = d.StreamlineCaption is not null
                    ? $"{d.ColorbarCaption}  \u00B7  {d.StreamlineCaption}"
                    : d.ColorbarCaption;
                canvas.DrawText(legendText, barX + barW + 8f, bottomCursorY, lblBar);
            }
            owner.PublishLegendSnapshot(frameSequence, nextLegend);

            // 11. Empty / Loading / Stale overlay text
            if (d.EmptyTitle is not null && pal.Ink is { } inkCol && pal.Mute is { } detailCol)
            {
                using var tfTitle = SKTypeface.FromFamilyName(d.PropFontName, SKFontStyle.Bold);
                using var tfDetail = SKTypeface.FromFamilyName(d.PropFontName, SKFontStyle.Normal);
                using var pTitle = new SKPaint { IsAntialias = true, Color = inkCol, TextSize = Math.Max(13f, d.FontSize + 2f), TextAlign = SKTextAlign.Center, Typeface = tfTitle };
                using var pDetail = new SKPaint { IsAntialias = true, Color = detailCol, TextSize = Math.Max(11f, d.FontSize), TextAlign = SKTextAlign.Center, Typeface = tfDetail };
                float cx = (float)(rect.Width * 0.5);
                float cy = (float)(rect.Height * 0.5);
                canvas.DrawText(d.EmptyTitle, cx, cy - 6f, pTitle);
                if (d.EmptyDetail is not null)
                    canvas.DrawText(d.EmptyDetail, cx, cy + 14f, pDetail);
            }
            else if (d.StatusBanner is not null && pal.Warning is { } warnCol)
            {
                using var tfWarn = SKTypeface.FromFamilyName(d.PropFontName, SKFontStyle.Normal);
                using var pWarn = new SKPaint { IsAntialias = true, Color = warnCol, TextSize = Math.Max(11f, d.FontSize), TextAlign = SKTextAlign.Center, Typeface = tfWarn };
                canvas.DrawText(d.StatusBanner, (float)(rect.Width * 0.5), 22f, pWarn);
            }
        }

        private static void DrawPolyline(SKCanvas canvas, SKPoint[] points, SKPaint paint)
        {
            if (points.Length < 2)
                return;
            using var path = new SKPath();
            path.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++)
                path.LineTo(points[i]);
            canvas.DrawPath(path, paint);
        }
    }
}
