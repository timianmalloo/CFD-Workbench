using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using SkiaSharp;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>Deterministic frame telemetry &amp; vector summary for <see cref="StudioSlice2DViewportControl"/>.</summary>
public sealed record StudioSlice2DRenderStats(
    double Eta,
    Slice2DVisualizationMode Mode,
    int FieldTriangleCount,
    int VelocityVectorCount,
    int StreamlineCount,
    int CometTrailCount,
    int ForceVectorCount,
    int WallPressureArrowCount,
    int SeparationSegmentCount,
    int CavitationCellCount,
    double LiftPerMeterN,
    double DragPerMeterN,
    double ResultantPerMeterN,
    double EffectiveAlphaDeg,
    double PitchDeg,
    double YawDeg,
    string ProvenanceBadge,
    double BuildDurationMs);

/// <summary>
/// Hardware-accelerated SkiaSharp 2D spanwise slice fluid &amp; hydrodynamic force-vector canvas
/// (<c>ICustomDrawOperation</c> + <c>ISkiaSharpApiLeaseFeature</c> + <c>SKCanvas.DrawVertices</c>).
/// Renders the live GPU (or solved/local) 2D fluid field around the exact spanwise section at <c>η</c>
/// across five 1-click fluid modes (Velocity &amp; Force Vectors, Pressure &amp; Separation, Streamlines &amp; Comets,
/// Vorticity &amp; Wake Shear, Cavitation Margin) alongside quarter-chord Lift, Drag, Resultant, and wall normal pressure vectors.
/// Declares zero C# <c>event</c> keywords; uses <c>Action&lt;...&gt;?</c> callbacks only.
/// </summary>
public sealed class StudioSlice2DViewportControl : Control
{
    public static readonly StyledProperty<LiveSlice2DFluidSnapshot?> SnapshotProperty =
        AvaloniaProperty.Register<StudioSlice2DViewportControl, LiveSlice2DFluidSnapshot?>(nameof(Snapshot));

    public static readonly StyledProperty<Slice2DVisualizationMode> VisualizationModeProperty =
        AvaloniaProperty.Register<StudioSlice2DViewportControl, Slice2DVisualizationMode>(
            nameof(VisualizationMode),
            defaultValue: Slice2DVisualizationMode.VelocityAndForces);

    public static readonly StyledProperty<bool> ShowForceVectorsProperty =
        AvaloniaProperty.Register<StudioSlice2DViewportControl, bool>(nameof(ShowForceVectors), defaultValue: true);

    public static readonly StyledProperty<bool> ShowWallPressureArrowsProperty =
        AvaloniaProperty.Register<StudioSlice2DViewportControl, bool>(nameof(ShowWallPressureArrows), defaultValue: true);

    public static readonly StyledProperty<bool> PreferImperialUnitsProperty =
        AvaloniaProperty.Register<StudioSlice2DViewportControl, bool>(nameof(PreferImperialUnits), defaultValue: false);

    public static readonly StyledProperty<bool> ReducedMotionProperty =
        AvaloniaProperty.Register<StudioSlice2DViewportControl, bool>(nameof(ReducedMotion), defaultValue: false);

    private static readonly SKColor[] BatlowStops =
    [
        new(0x01, 0x19, 0x59),
        new(0x11, 0x45, 0x6B),
        new(0x2D, 0x6B, 0x61),
        new(0x6D, 0x8A, 0x3D),
        new(0xC6, 0x9B, 0x3B),
        new(0xF6, 0xA8, 0x7A),
        new(0xFD, 0xCC, 0xB8)
    ];

    private static readonly SKColor[] VikStops =
    [
        new(0x00, 0x2E, 0x63),
        new(0x1D, 0x6E, 0x9C),
        new(0x80, 0xB7, 0xCF),
        new(0xE8, 0xEC, 0xEC),
        new(0xDB, 0x9D, 0x74),
        new(0xB3, 0x4D, 0x26),
        new(0x63, 0x0B, 0x05)
    ];

    private double zoom = 1.0;
    private Vector panPx;
    private bool panning;
    private Point lastPointer;
    private volatile bool leaseMissing;

    static StudioSlice2DViewportControl()
    {
        AffectsRender<StudioSlice2DViewportControl>(
            SnapshotProperty,
            VisualizationModeProperty,
            ShowForceVectorsProperty,
            ShowWallPressureArrowsProperty,
            PreferImperialUnitsProperty,
            ReducedMotionProperty);
    }

    public StudioSlice2DViewportControl()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    public LiveSlice2DFluidSnapshot? Snapshot
    {
        get => GetValue(SnapshotProperty);
        set => SetValue(SnapshotProperty, value);
    }

    public Slice2DVisualizationMode VisualizationMode
    {
        get => GetValue(VisualizationModeProperty);
        set => SetValue(VisualizationModeProperty, value);
    }

    public bool ShowForceVectors
    {
        get => GetValue(ShowForceVectorsProperty);
        set => SetValue(ShowForceVectorsProperty, value);
    }

    public bool ShowWallPressureArrows
    {
        get => GetValue(ShowWallPressureArrowsProperty);
        set => SetValue(ShowWallPressureArrowsProperty, value);
    }

    public bool PreferImperialUnits
    {
        get => GetValue(PreferImperialUnitsProperty);
        set => SetValue(PreferImperialUnitsProperty, value);
    }

    public bool ReducedMotion
    {
        get => GetValue(ReducedMotionProperty);
        set => SetValue(ReducedMotionProperty, value);
    }

    public StudioSlice2DRenderStats? LastRenderStats { get; private set; }

    /// <summary>The banner, legend and arrow labels of the last frame, for a check of what it says.</summary>
    internal IReadOnlyList<string> LastDrawnText { get; private set; } = [];
    public string? RenderError { get; private set; }
    public Action<StudioSlice2DRenderStats>? OnFrameRendered { get; set; }

    public void ResetView()
    {
        zoom = 1.0;
        panPx = default;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double factor = e.Delta.Y > 0 ? 1.14 : (1.0 / 1.14);
        zoom = Math.Clamp(zoom * factor, 0.55, 5.5);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ClickCount >= 2)
        {
            ResetView();
            e.Handled = true;
            return;
        }
        panning = true;
        lastPointer = e.GetPosition(this);
        try { e.Pointer.Capture(this); } catch (InvalidOperationException) { }
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!panning) return;
        var pos = e.GetPosition(this);
        panPx += pos - lastPointer;
        lastPointer = pos;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!panning) return;
        panning = false;
        try { e.Pointer.Capture(null); } catch (InvalidOperationException) { }
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var size = Bounds.Width > 0 && Bounds.Height > 0
            ? Bounds.Size
            : new Size(double.IsFinite(Width) && Width > 0 ? Width : 720, double.IsFinite(Height) && Height > 0 ? Height : 480);
        if (size.Width < 16 || size.Height < 16)
            return;

        try
        {
            var sw = Stopwatch.StartNew();
            var palette = ResolvePalette();
            var drawData = BuildDrawData(size, palette, sw);
            RenderError = null;
            if (!leaseMissing)
            {
                context.Custom(new Slice2DDrawOperation(new Rect(0, 0, size.Width, size.Height), drawData, this));
            }
            LastRenderStats = drawData.Stats;
            LastDrawnText = new[] { drawData.HudHeadline, drawData.HudSubline, drawData.HudScreenLine, drawData.HudForcesLine, $"{drawData.ColorbarTitle}: {drawData.ColorbarLow} .. {drawData.ColorbarHigh}", drawData.InflowArrow?.Label }
                .Concat(drawData.ForceVectors.Select(a => a.Label)).OfType<string>().Where(t => t.Length > 0).ToArray();
            OnFrameRendered?.Invoke(drawData.Stats);
        }
        catch (Exception ex)
        {
            RenderError = ex.Message;
        }
    }

    private sealed record Palette2D(
        SKColor Background,
        SKColor Grid,
        SKColor Ink,
        SKColor Muted,
        SKColor SurfaceCard,
        SKColor FoilFill,
        SKColor FoilStroke,
        SKColor Primary,
        SKColor Station,
        SKColor Warning,
        SKColor Danger);

    private readonly record struct Arrow2D(
        SKPoint Tail,
        SKPoint Tip,
        SKPoint LeftWing,
        SKPoint RightWing,
        SKColor Color,
        float StrokeWidth,
        string? Label);

    private sealed record DrawData2D(
        Palette2D Palette,
        string MonoFont,
        SKPoint[] GridLines,
        SKPoint[] FieldTriPoints,
        SKColor[] FieldTriColors,
        SKPoint[]? FoilPolygon,
        SKPoint ChordLe,
        SKPoint ChordTe,
        SKPoint AcPoint,
        IReadOnlyList<SKPoint[]> Streamlines,
        IReadOnlyList<(SKPoint[] Points, SKColor HeadColor)> Comets,
        IReadOnlyList<Arrow2D> VelocityVectors,
        IReadOnlyList<Arrow2D> WallCpArrows,
        SKPoint[] SeparationSegments,
        IReadOnlyList<Arrow2D> ForceVectors,
        SKPoint[]? ForceParallelogramLines,
        Arrow2D? InflowArrow,
        string HudHeadline,
        string HudSubline,
        string HudScreenLine,
        string HudForcesLine,
        string ColorbarTitle,
        string ColorbarLow,
        string ColorbarHigh,
        SKColor[] ColorbarStops,
        string? EmptyMessage,
        StudioSlice2DRenderStats Stats);

    private DrawData2D BuildDrawData(Size size, Palette2D pal, Stopwatch sw)
    {
        string monoFont = ResolveFontName("MonoFontFamily") ?? "Consolas";
        var snap = Snapshot;
        if (snap is null || snap.UpperContour.Count < 2 || snap.LowerContour.Count < 2)
        {
            sw.Stop();
            var emptyStats = new StudioSlice2DRenderStats(
                0.0, VisualizationMode, 0, 0, 0, 0, 0, 0, 0, 0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, "No slice loaded", sw.Elapsed.TotalMilliseconds);
            return new DrawData2D(
                pal, monoFont, [], [], [], null, default, default, default,
                [], [], [], [], [], [], null, null,
                "2D Section Slice Explorer",
                "Open or seed a hydrofoil and drag the spanwise slicer to inspect live 2D fluid flow and force vectors.",
                "", "", "", "", "", BatlowStops,
                "Open or seed a hydrofoil to inspect live 2D section flow and force vectors.",
                emptyStats);
        }

        var mode = VisualizationMode;
        double domW = Math.Max(1e-4, snap.DomainMaxX - snap.DomainMinX);
        double domH = Math.Max(1e-4, snap.DomainMaxZ - snap.DomainMinZ);

        double padX = 56.0;
        double padTop = 78.0;
        double padBottom = 52.0;
        double availW = Math.Max(80.0, size.Width - 2.0 * padX);
        double availH = Math.Max(80.0, size.Height - padTop - padBottom);
        double scale = Math.Min(availW / domW, availH / domH) * zoom;

        double cxWorld = 0.5 * (snap.DomainMinX + snap.DomainMaxX);
        double czWorld = 0.5 * (snap.DomainMinZ + snap.DomainMaxZ);
        double cxScreen = 0.5 * size.Width + panPx.X;
        double czScreen = padTop + 0.5 * availH + panPx.Y;

        SKPoint ToScreen(double wx, double wz) => new(
            (float)(cxScreen + (wx - cxWorld) * scale),
            (float)(czScreen - (wz - czWorld) * scale));

        // 1. Background coordinate grid (every 25% chord)
        var gridLines = new List<SKPoint>(32);
        double gridStep = Math.Max(0.01, 0.25 * snap.ChordMeters);
        for (double gx = Math.Floor(snap.DomainMinX / gridStep) * gridStep; gx <= snap.DomainMaxX; gx += gridStep)
        {
            gridLines.Add(ToScreen(gx, snap.DomainMinZ));
            gridLines.Add(ToScreen(gx, snap.DomainMaxZ));
        }
        for (double gz = Math.Floor(snap.DomainMinZ / gridStep) * gridStep; gz <= snap.DomainMaxZ; gz += gridStep)
        {
            gridLines.Add(ToScreen(snap.DomainMinX, gz));
            gridLines.Add(ToScreen(snap.DomainMaxX, gz));
        }

        // 2. Continuous 2D Fluid Field Triangle Mesh
        int nx = snap.GridNx;
        int nz = snap.GridNz;
        var triPts = new List<SKPoint>((nx - 1) * (nz - 1) * 6);
        var triCols = new List<SKColor>((nx - 1) * (nz - 1) * 6);
        int cavCells = 0;

        SKColor CellColor(LiveSlice2DCell c)
        {
            byte alpha = mode == Slice2DVisualizationMode.StreamlinesAndComets ? (byte)115 : (byte)188;
            switch (mode)
            {
                case Slice2DVisualizationMode.PressureAndSeparation:
                {
                    // Suction (negative Cp) -> deep blue; stagnation (+1 Cp) -> warm red
                    double t = Math.Clamp((c.Cp - (-2.4)) / 3.4, 0.0, 1.0);
                    return SampleRamp(VikStops, t).WithAlpha(alpha);
                }
                case Slice2DVisualizationMode.VorticityAndWakeShear:
                {
                    double swirl = Math.Clamp(c.VorticityNorm + 0.35 * Math.Abs(c.UyCrossflowRatio), 0.0, 1.0);
                    return SampleRamp(BatlowStops, swirl).WithAlpha(alpha);
                }
                case Slice2DVisualizationMode.CavitationMargin:
                {
                    if (c.CavitationMargin <= 0.0)
                        return pal.Danger.WithAlpha(220);
                    double t = Math.Clamp(1.0 - (c.CavitationMargin / Math.Max(0.4, snap.SigmaRef * 1.35)), 0.0, 1.0);
                    return SampleRamp(BatlowStops, t).WithAlpha(alpha);
                }
                default:
                {
                    double t = Math.Clamp((c.SpeedRatio - 0.35) / 1.45, 0.0, 1.0);
                    return SampleRamp(BatlowStops, t).WithAlpha(alpha);
                }
            }
        }

        for (int i = 0; i < snap.GridCells.Count; i++)
        {
            if (!snap.GridCells[i].IsInsideFoil && snap.GridCells[i].CavitationMargin <= 0.15)
                cavCells++;
        }

        for (int iz = 0; iz < nz - 1; iz++)
        {
            for (int ix = 0; ix < nx - 1; ix++)
            {
                var c00 = snap.GridCells[iz * nx + ix];
                var c10 = snap.GridCells[iz * nx + ix + 1];
                var c01 = snap.GridCells[(iz + 1) * nx + ix];
                var c11 = snap.GridCells[(iz + 1) * nx + ix + 1];
                if (c00.IsInsideFoil && c10.IsInsideFoil && c01.IsInsideFoil && c11.IsInsideFoil)
                    continue;

                var p00 = ToScreen(c00.X, c00.Z);
                var p10 = ToScreen(c10.X, c10.Z);
                var p01 = ToScreen(c01.X, c01.Z);
                var p11 = ToScreen(c11.X, c11.Z);

                var col00 = CellColor(c00);
                var col10 = CellColor(c10);
                var col01 = CellColor(c01);
                var col11 = CellColor(c11);

                triPts.Add(p00); triPts.Add(p10); triPts.Add(p11);
                triCols.Add(col00); triCols.Add(col10); triCols.Add(col11);

                triPts.Add(p00); triPts.Add(p11); triPts.Add(p01);
                triCols.Add(col00); triCols.Add(col11); triCols.Add(col01);
            }
        }

        // 3. 2D Velocity Vector Glyphs (shown prominently in VelocityAndForces and Vorticity modes)
        var velArrows = new List<Arrow2D>(160);
        if (mode is Slice2DVisualizationMode.VelocityAndForces or Slice2DVisualizationMode.VorticityAndWakeShear)
        {
            for (int iz = 1; iz < nz - 1; iz += 2)
            {
                for (int ix = 1; ix < nx - 1; ix += 3)
                {
                    var cell = snap.GridCells[iz * nx + ix];
                    if (cell.IsInsideFoil || cell.SpeedRatio < 0.08)
                        continue;

                    var tail = ToScreen(cell.X, cell.Z);
                    double lenPx = Math.Clamp(11.0 + 13.0 * cell.SpeedRatio, 8.0, 32.0);
                    double mag2D = Math.Sqrt(cell.UxRatio * cell.UxRatio + cell.UzRatio * cell.UzRatio);
                    if (mag2D < 1e-4) continue;
                    double dx = (cell.UxRatio / mag2D) * lenPx;
                    double dy = -(cell.UzRatio / mag2D) * lenPx;
                    var tip = new SKPoint((float)(tail.X + dx), (float)(tail.Y + dy));
                    var col = SampleRamp(BatlowStops, Math.Clamp((cell.SpeedRatio - 0.35) / 1.45, 0.0, 1.0)).WithAlpha(225);
                    velArrows.Add(MakeArrow(tail, tip, col, 1.55f, headSize: 5.2f));
                }
            }
        }

        // 4. 2D Streamlines & Animated Live GPU Comet Trails
        var streamlines = new List<SKPoint[]>(snap.Streamlines2D.Count);
        if (mode is Slice2DVisualizationMode.StreamlinesAndComets or Slice2DVisualizationMode.PressureAndSeparation or Slice2DVisualizationMode.CavitationMargin)
        {
            foreach (var sl in snap.Streamlines2D)
            {
                if (sl.Points.Count < 3) continue;
                var pts = new SKPoint[sl.Points.Count];
                for (int i = 0; i < sl.Points.Count; i++)
                    pts[i] = ToScreen(sl.Points[i].X, sl.Points[i].Z);
                streamlines.Add(pts);
            }
        }

        var comets = new List<(SKPoint[] Points, SKColor HeadColor)>(snap.CometTrails2D.Count);
        foreach (var tr in snap.CometTrails2D)
        {
            if (tr.Points.Count < 2) continue;
            var pts = new SKPoint[tr.Points.Count];
            for (int i = 0; i < tr.Points.Count; i++)
                pts[i] = ToScreen(tr.Points[i].X, tr.Points[i].Z);
            var headCol = SampleRamp(BatlowStops, Math.Clamp((tr.SpeedRatio - 0.35) / 1.45, 0.15, 1.0));
            comets.Add((pts, headCol));
        }

        // 5. Wall Normal Pressure Curtain (-Cp * n) & Separation Segments
        var wallArrows = new List<Arrow2D>(snap.WallPressureGlyphs.Count);
        var sepSegments = new List<SKPoint>(32);
        bool drawWallCp = ShowWallPressureArrows && mode is Slice2DVisualizationMode.VelocityAndForces or Slice2DVisualizationMode.PressureAndSeparation or Slice2DVisualizationMode.CavitationMargin;
        foreach (var g in snap.WallPressureGlyphs)
        {
            var wallPt = ToScreen(g.X, g.Z);
            if (g.CfX <= 0.0 && g.XOverC >= 0.12)
            {
                var outPt = new SKPoint((float)(wallPt.X + g.Nx * 14.0), (float)(wallPt.Y - g.Nz * 14.0));
                sepSegments.Add(wallPt);
                sepSegments.Add(outPt);
            }

            if (drawWallCp && Math.Abs(g.Cp) >= 0.08)
            {
                double lenPx = Math.Clamp(Math.Abs(g.Cp) * 18.0, 6.0, 44.0);
                // Suction (Cp < 0) pulls outward along +n; positive pressure (Cp > 0) pushes inward toward wall
                if (g.Cp < 0)
                {
                    var tip = new SKPoint((float)(wallPt.X + g.Nx * lenPx), (float)(wallPt.Y - g.Nz * lenPx));
                    wallArrows.Add(MakeArrow(wallPt, tip, pal.Station.WithAlpha(215), 1.4f, headSize: 4.5f));
                }
                else
                {
                    var tail = new SKPoint((float)(wallPt.X + g.Nx * lenPx), (float)(wallPt.Y - g.Nz * lenPx));
                    wallArrows.Add(MakeArrow(tail, wallPt, pal.Warning.WithAlpha(215), 1.4f, headSize: 4.5f));
                }
            }
        }

        // 6. Exact 2D Hydrofoil Cross-Section Polygon (Upper LE->TE, then Lower TE->LE)
        var foilPoly = new SKPoint[snap.UpperContour.Count + snap.LowerContour.Count];
        for (int i = 0; i < snap.UpperContour.Count; i++)
            foilPoly[i] = ToScreen(snap.UpperContour[i].X, snap.UpperContour[i].Z);
        for (int i = 0; i < snap.LowerContour.Count; i++)
        {
            var lp = snap.LowerContour[snap.LowerContour.Count - 1 - i];
            foilPoly[snap.UpperContour.Count + i] = ToScreen(lp.X, lp.Z);
        }

        var chordLe = ToScreen(snap.UpperContour[0].X, 0.5 * (snap.UpperContour[0].Z + snap.LowerContour[0].Z));
        var chordTe = ToScreen(snap.UpperContour[^1].X, 0.5 * (snap.UpperContour[^1].Z + snap.LowerContour[^1].Z));
        var acScreen = ToScreen(snap.Forces.AnchorX, snap.Forces.AnchorZ);

        // 7. Incoming Freestream Inflow Vector Indicator (top-left upstream corner of fluid window)
        var inflowAnchor = new SKPoint(34f, (float)(size.Height - 76.0));
        double inDx = snap.Forces.DragDirX * 52.0;
        double inDy = -snap.Forces.DragDirZ * 52.0;
        var inflowArrow = MakeArrow(
            inflowAnchor,
            new SKPoint((float)(inflowAnchor.X + inDx), (float)(inflowAnchor.Y + inDy)),
            pal.Ink,
            2.2f,
            headSize: 7.0f,
            label: InflowLabel(snap));

        // 8. Quarter-Chord Sectional Hydrodynamic Force Vectors (Lift L', Drag D', Resultant R')
        var forceArrows = new List<Arrow2D>(3);
        SKPoint[]? parallelogram = null;
        var f = snap.Forces;
        if (ShowForceVectors)
        {
            double maxForce = Math.Max(25.0, f.ResultantPerMeterN);
            double maxArrowPx = Math.Clamp(Math.Min(availW, availH) * 0.34, 65.0, 148.0);
            double pxPerNewtonPerM = maxArrowPx / maxForce;

            double liftPx = Math.Clamp(Math.Abs(f.LiftPerMeterN) * pxPerNewtonPerM, 14.0, maxArrowPx);
            double liftSign = f.LiftPerMeterN >= 0 ? 1.0 : -1.0;
            var liftTip = new SKPoint(
                (float)(acScreen.X + f.LiftDirX * liftPx * liftSign),
                (float)(acScreen.Y - f.LiftDirZ * liftPx * liftSign));

            // Exaggerate small profile-drag arrow floor slightly (min 24 px) so drag direction & magnitude are always readable alongside high L/D lift!
            double dragPx = Math.Clamp(f.DragPerMeterN * pxPerNewtonPerM * 2.5, 24.0, maxArrowPx * 0.75);
            var dragTip = new SKPoint(
                (float)(acScreen.X + f.DragDirX * dragPx),
                (float)(acScreen.Y - f.DragDirZ * dragPx));

            var resTip = new SKPoint(
                liftTip.X + (dragTip.X - acScreen.X),
                liftTip.Y + (dragTip.Y - acScreen.Y));

            // A Live GPU slice draws its forces as a picture: arrows without a number (Ruling 385 D3).
            string liftText = snap.IsLiveGpu ? "" : " " + FormatLinearForce(f.LiftPerMeterN, PreferImperialUnits);
            string dragText = snap.IsLiveGpu ? "" : " " + FormatLinearForce(f.DragPerMeterN, PreferImperialUnits);
            string resText = snap.IsLiveGpu ? "" : string.Create(CultureInfo.InvariantCulture, $" {FormatLinearForce(f.ResultantPerMeterN, PreferImperialUnits)} (L/D {f.GlideLd:0.0})");

            forceArrows.Add(MakeArrow(acScreen, liftTip, pal.Primary, 3.2f, headSize: 9.5f, label: "Lift" + liftText));
            forceArrows.Add(MakeArrow(acScreen, dragTip, pal.Warning, 2.8f, headSize: 8.5f, label: "Drag" + dragText));
            forceArrows.Add(MakeArrow(acScreen, resTip, pal.Station, 2.6f, headSize: 8.5f, label: "Resultant" + resText));
            parallelogram = [liftTip, resTip, dragTip, resTip];
        }

        // 9. HUD & Colorbar Captions
        string modeTitle = mode switch
        {
            Slice2DVisualizationMode.PressureAndSeparation => "Pressure & Separation",
            Slice2DVisualizationMode.StreamlinesAndComets => "Streamlines & Live Comets",
            Slice2DVisualizationMode.VorticityAndWakeShear => "Vorticity & Wake Shear",
            Slice2DVisualizationMode.CavitationMargin => "Cavitation Margin",
            _ => "Velocity & Force Vectors"
        };

        string hudHeadline = string.Create(
            CultureInfo.InvariantCulture,
            $"2D Slice η {snap.Eta:+0.00;-0.00;0.00} ({snap.SpanMeters * 1000.0:+0;-0;0} mm) · {modeTitle} · {snap.ProvenanceBadge}");

        bool screened = LiveGpuEstimate.Covers(snap.AlphaDeg + snap.PitchDeg, snap.YawDeg);
        string reversalPart = screened ? " · " + LiveGpuEstimate.Reversal(true, snap.HasSeparation) : "";

        string hudSubline = string.Create(
            CultureInfo.InvariantCulture,
            $"Chord {snap.ChordMeters * 1000.0:0.0} mm · t/c {snap.ThicknessRatio * 100.0:0.0}% · {snap.ProfileId} · Speed {snap.SpeedKnots:0.0} kn · AoA {snap.AlphaDeg:+0.0;-0.0;0.0}° · Pitch {snap.PitchDeg:+0.0;-0.0;0.0}° · Yaw {snap.YawDeg:+0.0;-0.0;0.0}°{reversalPart}");

        string hudScreenLine = LiveGpuEstimate.Screen(screened, snap.MinCp, snap.MinVCritKnots, snap.DepthRefMeters)
            + (Math.Abs(snap.YawDeg) > 1e-9 ? " · " + LiveGpuEstimate.YawNotInPressure : "");
        string hudForcesLine = snap.IsLiveGpu ? "" : string.Create(
            CultureInfo.InvariantCulture,
            $"Sectional Forces: Lift {FormatLinearForce(f.LiftPerMeterN, PreferImperialUnits)} (Cl {f.LocalCl:+0.000;-0.000;0.000}) · Drag {FormatLinearForce(f.DragPerMeterN, PreferImperialUnits)} (Cd {f.LocalCd:0.0000}) · L/D {f.GlideLd:0.0} · Crossflow {FormatLinearForce(f.CrossflowSidePerMeterN, PreferImperialUnits)}");

        (string cbTitle, string cbLow, string cbHigh, SKColor[] cbStops) = mode switch
        {
            Slice2DVisualizationMode.PressureAndSeparation => ("Pressure coeff Cp", "suction", "stagnation", VikStops),
            Slice2DVisualizationMode.VorticityAndWakeShear => ("Shear & crossflow swirl", snap.IsLiveGpu ? "calm" : "0.0 calm", snap.IsLiveGpu ? "core" : "1.0 core", BatlowStops),
            Slice2DVisualizationMode.CavitationMargin => ("Cavitation screen, " + LiveGpuEstimate.ColoursOnly, "low margin", "high margin", BatlowStops),
            _ when snap.IsLiveGpu => ("Local speed, " + LiveGpuEstimate.ColoursOnly, "slow", "fast", BatlowStops),
            _ => ("Local speed |U| / U_inf", "0.35x", "1.80x", BatlowStops)
        };

        sw.Stop();
        var stats = new StudioSlice2DRenderStats(
            Eta: snap.Eta,
            Mode: mode,
            FieldTriangleCount: triPts.Count / 3,
            VelocityVectorCount: velArrows.Count,
            StreamlineCount: streamlines.Count,
            CometTrailCount: comets.Count,
            ForceVectorCount: forceArrows.Count,
            WallPressureArrowCount: wallArrows.Count,
            SeparationSegmentCount: sepSegments.Count / 2,
            CavitationCellCount: cavCells,
            LiftPerMeterN: f.LiftPerMeterN,
            DragPerMeterN: f.DragPerMeterN,
            ResultantPerMeterN: f.ResultantPerMeterN,
            EffectiveAlphaDeg: f.EffectiveAlphaDeg,
            PitchDeg: snap.PitchDeg,
            YawDeg: snap.YawDeg,
            ProvenanceBadge: snap.ProvenanceBadge,
            BuildDurationMs: sw.Elapsed.TotalMilliseconds);

        return new DrawData2D(
            pal,
            monoFont,
            gridLines.ToArray(),
            triPts.ToArray(),
            triCols.ToArray(),
            foilPoly,
            chordLe,
            chordTe,
            acScreen,
            streamlines,
            comets,
            velArrows,
            wallArrows,
            sepSegments.ToArray(),
            forceArrows,
            parallelogram,
            inflowArrow,
            hudHeadline,
            hudSubline,
            hudScreenLine,
            hudForcesLine,
            cbTitle,
            cbLow,
            cbHigh,
            cbStops,
            null,
            stats);
    }

    /// <summary>The inflow's speed and angles. The effective angle is the station's own, and is left out where none is recorded.</summary>
    private static string InflowLabel(LiveSlice2DFluidSnapshot snap)
    {
        string angle = double.IsFinite(snap.Forces.EffectiveAlphaDeg)
            ? string.Create(CultureInfo.InvariantCulture, $"eff α {snap.Forces.EffectiveAlphaDeg:+0.0;-0.0;0.0}°") // COPY-1945
            : string.Create(CultureInfo.InvariantCulture, $"α {snap.AlphaDeg + snap.PitchDeg:+0.0;-0.0;0.0}°, angle at the section not recorded"); // COPY-1946
        return string.Create(CultureInfo.InvariantCulture, $"Inflow {snap.SpeedKnots:0.0} kn · {angle} · yaw {snap.YawDeg:+0.0;-0.0;0.0}°");
    }

    private static string FormatLinearForce(double newtonsPerMeter, bool imperial)
    {
        if (imperial)
        {
            // 1 N/m = 0.068521766 lb/ft
            double lbPerFt = newtonsPerMeter * 0.068521766;
            return string.Create(CultureInfo.InvariantCulture, $"{lbPerFt:0.0} lb/ft ({newtonsPerMeter:0} N/m)");
        }
        double kgPerM = newtonsPerMeter / 9.80665;
        return string.Create(CultureInfo.InvariantCulture, $"{kgPerM:0.0} kg/m ({newtonsPerMeter:0} N/m)");
    }

    private static Arrow2D MakeArrow(SKPoint tail, SKPoint tip, SKColor color, float strokeWidth, float headSize, string? label = null)
    {
        double dx = tip.X - tail.X;
        double dy = tip.Y - tail.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-3)
            return new Arrow2D(tail, tip, tip, tip, color, strokeWidth, label);

        double ux = dx / len;
        double uy = dy / len;
        double px = -uy;
        double py = ux;
        var left = new SKPoint((float)(tip.X - ux * headSize + px * headSize * 0.52), (float)(tip.Y - uy * headSize + py * headSize * 0.52));
        var right = new SKPoint((float)(tip.X - ux * headSize - px * headSize * 0.52), (float)(tip.Y - uy * headSize - py * headSize * 0.52));
        return new Arrow2D(tail, tip, left, right, color, strokeWidth, label);
    }

    private static SKColor SampleRamp(SKColor[] stops, double t)
    {
        double clamped = Math.Clamp(double.IsFinite(t) ? t : 0.0, 0.0, 1.0);
        double scaled = clamped * (stops.Length - 1);
        int i0 = Math.Min(stops.Length - 2, (int)scaled);
        int i1 = i0 + 1;
        double f = scaled - i0;
        var c0 = stops[i0];
        var c1 = stops[i1];
        return new SKColor(
            (byte)Math.Round(c0.Red + f * (c1.Red - c0.Red)),
            (byte)Math.Round(c0.Green + f * (c1.Green - c0.Green)),
            (byte)Math.Round(c0.Blue + f * (c1.Blue - c0.Blue)),
            255);
    }

    private Palette2D ResolvePalette()
    {
        var theme = ActualThemeVariant ?? ThemeVariant.Dark;
        SKColor Lookup(string key, SKColor fallback)
        {
            if (this.TryFindResource(key, theme, out object? local) && local is ISolidColorBrush lb)
                return new SKColor(lb.Color.R, lb.Color.G, lb.Color.B, lb.Color.A);
            if (Application.Current is not null && Application.Current.TryFindResource(key, theme, out object? app) && app is ISolidColorBrush ab)
                return new SKColor(ab.Color.R, ab.Color.G, ab.Color.B, ab.Color.A);
            return fallback;
        }

        return new Palette2D(
            Background: Lookup("ViewportBrush", new SKColor(0x17, 0x27, 0x2C)),
            Grid: Lookup("ViewportGridBrush", new SKColor(0x34, 0x4B, 0x50)),
            Ink: Lookup("ViewportInkBrush", new SKColor(0xED, 0xF4, 0xF2)),
            Muted: Lookup("MutedBrush", new SKColor(0xB2, 0xC4, 0xBF)),
            SurfaceCard: Lookup("PlanSoftBrush", new SKColor(0x1E, 0x2D, 0x31)),
            FoilFill: Lookup("SurfaceSoftBrush", new SKColor(0x2A, 0x3D, 0x40)),
            FoilStroke: Lookup("FoilBrush", new SKColor(0x85, 0xC9, 0xC4)),
            Primary: Lookup("PrimaryBrush", new SKColor(0x88, 0xD8, 0xC6)),
            Station: Lookup("StationBrush", new SKColor(0x66, 0xDD, 0xC8)),
            Warning: Lookup("WarningBrush", new SKColor(0xF2, 0xB8, 0x4B)),
            Danger: Lookup("DangerBrush", new SKColor(0xFF, 0xAE, 0xB5)));
    }

    private string? ResolveFontName(string key)
    {
        var theme = ActualThemeVariant ?? ThemeVariant.Dark;
        if (this.TryFindResource(key, theme, out object? local) && local is FontFamily lf)
            return lf.Name;
        if (Application.Current is not null && Application.Current.TryFindResource(key, theme, out object? app) && app is FontFamily af)
            return af.Name;
        return null;
    }

    private sealed class Slice2DDrawOperation(Rect bounds, DrawData2D d, StudioSlice2DViewportControl owner) : ICustomDrawOperation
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
            Draw(lease.SkCanvas, bounds, d);
        }

        private static void Draw(SKCanvas canvas, Rect rect, DrawData2D d)
        {
            var pal = d.Palette;
            using (var bg = new SKPaint { Style = SKPaintStyle.Fill, Color = pal.Background })
            {
                canvas.DrawRect(new SKRect(0, 0, (float)rect.Width, (float)rect.Height), bg);
            }

            using var tfReg = SKTypeface.FromFamilyName(d.MonoFont, SKFontStyle.Normal) ?? SKTypeface.Default;
            using var tfBold = SKTypeface.FromFamilyName(d.MonoFont, SKFontStyle.Bold) ?? SKTypeface.Default;

            if (d.EmptyMessage is not null)
            {
                using var emptyPaint = new SKPaint { IsAntialias = true, Color = pal.Ink, TextSize = 12.0f, Typeface = tfBold };
                canvas.DrawText(d.EmptyMessage, 24f, (float)(rect.Height * 0.5), emptyPaint);
                return;
            }

            // 1. Shaded 2D fluid field triangles
            if (d.FieldTriPoints.Length >= 3 && d.FieldTriColors.Length == d.FieldTriPoints.Length)
            {
                using var vertPaint = new SKPaint { IsAntialias = true, Color = SKColors.White };
                using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, d.FieldTriPoints, null, d.FieldTriColors);
                canvas.DrawVertices(vertices, SKBlendMode.Modulate, vertPaint);
                GC.KeepAlive(vertices);
            }

            // 2. Coordinate grid
            if (d.GridLines.Length >= 2)
            {
                using var gridPaint = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 0.85f, Color = pal.Grid.WithAlpha(110) };
                canvas.DrawPoints(SKPointMode.Lines, d.GridLines, gridPaint);
            }

            // 3. 2D Streamlines
            if (d.Streamlines.Count > 0)
            {
                using var slPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.25f, Color = pal.Ink.WithAlpha(135) };
                foreach (var sl in d.Streamlines)
                {
                    using var path = new SKPath();
                    path.MoveTo(sl[0]);
                    for (int i = 1; i < sl.Length; i++) path.LineTo(sl[i]);
                    canvas.DrawPath(path, slPaint);
                }
            }

            // 4. Live GPU 2D Comet Trails
            if (d.Comets.Count > 0)
            {
                using var cometStroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
                using var cometHead = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
                foreach (var (pts, headCol) in d.Comets)
                {
                    for (int i = 1; i < pts.Length; i++)
                    {
                        float frac = (float)i / (pts.Length - 1);
                        cometStroke.StrokeWidth = 1.1f + 1.8f * frac;
                        cometStroke.Color = headCol.WithAlpha((byte)Math.Round(55 + 185 * frac));
                        canvas.DrawLine(pts[i - 1], pts[i], cometStroke);
                    }
                    cometHead.Color = pal.Ink.WithAlpha(235);
                    canvas.DrawCircle(pts[^1], 2.4f, cometHead);
                }
            }

            // 5. 2D Velocity Vectors
            foreach (var v in d.VelocityVectors)
                DrawArrow(canvas, v, tfReg, 11.5f, pal.SurfaceCard);

            // 6. Wall Normal Pressure Arrows (-Cp * n) & Separation Reversal Markers
            foreach (var wa in d.WallCpArrows)
                DrawArrow(canvas, wa, tfReg, 11.5f, pal.SurfaceCard);

            if (d.SeparationSegments.Length >= 2)
            {
                using var sepPaint = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 2.2f, Color = pal.Danger };
                canvas.DrawPoints(SKPointMode.Lines, d.SeparationSegments, sepPaint);
            }

            // 7. 2D Hydrofoil Section Body + Chord Line + Quarter-Chord Aerodynamic Center
            if (d.FoilPolygon is { Length: >= 4 } poly)
            {
                using var foilPath = new SKPath();
                foilPath.MoveTo(poly[0]);
                for (int i = 1; i < poly.Length; i++) foilPath.LineTo(poly[i]);
                foilPath.Close();

                using (var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = pal.FoilFill.WithAlpha(245) })
                    canvas.DrawPath(foilPath, fill);
                using (var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, Color = pal.FoilStroke })
                    canvas.DrawPath(foilPath, stroke);

                using var chordDash = SKPathEffect.CreateDash([4f, 4f], 0f);
                using var chordPaint = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 1.1f, Color = pal.Ink.WithAlpha(140), PathEffect = chordDash };
                canvas.DrawLine(d.ChordLe, d.ChordTe, chordPaint);

                using var acPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = pal.Station };
                canvas.DrawCircle(d.AcPoint, 4.2f, acPaint);
            }

            // 8. Hydrodynamic Force Vectors (Lift, Drag, Resultant) & Parallelogram
            if (d.ForceParallelogramLines is { Length: 4 } para)
            {
                using var dash = SKPathEffect.CreateDash([4f, 4f], 0f);
                using var paraPaint = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 1.15f, Color = pal.Ink.WithAlpha(145), PathEffect = dash };
                canvas.DrawPoints(SKPointMode.Lines, para, paraPaint);
            }

            foreach (var fa in d.ForceVectors)
                DrawArrow(canvas, fa, tfBold, 12.0f, pal.SurfaceCard);

            if (d.InflowArrow is { } inf)
                DrawArrow(canvas, inf, tfReg, 11.5f, pal.SurfaceCard);

            // 9. Top HUD Overlay Banner
            var hudRect = new SKRect(10f, 8f, (float)Math.Max(220.0, rect.Width - 10.0), d.HudForcesLine.Length > 0 ? 85f : 68f);
            using (var hudBg = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = pal.SurfaceCard.WithAlpha(224) })
                canvas.DrawRoundRect(hudRect, 6f, 6f, hudBg);
            using (var hudBorder = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = pal.Grid })
                canvas.DrawRoundRect(hudRect, 6f, 6f, hudBorder);

            using var inkPaint = new SKPaint { IsAntialias = true, Color = pal.Ink, TextSize = 11.5f, Typeface = tfReg };
            using var stationPaint = new SKPaint { IsAntialias = true, Color = pal.Station, TextSize = 12.0f, Typeface = tfBold };
            canvas.DrawText(d.HudHeadline, 18f, 25f, stationPaint);
            canvas.DrawText(d.HudSubline, 18f, 43f, inkPaint);
            canvas.DrawText(d.HudScreenLine, 18f, 60f, inkPaint);
            canvas.DrawText(d.HudForcesLine, 18f, 77f, inkPaint);

            // 10. Bottom-Left Colorbar Legend
            float cbX = 16f;
            float cbY = (float)(rect.Height - 30.0);
            float cbW = 156f;
            float cbH = 10f;
            var cbBgRect = new SKRect(cbX - 6f, cbY - 18f, cbX + cbW + 110f, cbY + cbH + 8f);
            using (var cbCard = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = pal.SurfaceCard.WithAlpha(215) })
                canvas.DrawRoundRect(cbBgRect, 5f, 5f, cbCard);

            int segs = 24;
            using (var swPaint = new SKPaint { Style = SKPaintStyle.Fill })
            {
                float swW = cbW / segs;
                for (int s = 0; s < segs; s++)
                {
                    swPaint.Color = SampleRamp(d.ColorbarStops, (s + 0.5) / segs);
                    canvas.DrawRect(new SKRect(cbX + s * swW, cbY, cbX + (s + 1) * swW + 0.5f, cbY + cbH), swPaint);
                }
            }
            canvas.DrawText($"{d.ColorbarTitle}: {d.ColorbarLow} .. {d.ColorbarHigh}", cbX, cbY - 4f, inkPaint);
        }

        private static void DrawArrow(SKCanvas canvas, Arrow2D a, SKTypeface typeface, float textSize, SKColor pillBg)
        {
            using var shaft = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = a.StrokeWidth,
                StrokeCap = SKStrokeCap.Round,
                Color = a.Color
            };
            canvas.DrawLine(a.Tail, a.Tip, shaft);

            using var headPath = new SKPath();
            headPath.MoveTo(a.Tip);
            headPath.LineTo(a.LeftWing);
            headPath.LineTo(a.RightWing);
            headPath.Close();
            using var headPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = a.Color };
            canvas.DrawPath(headPath, headPaint);

            if (!string.IsNullOrEmpty(a.Label))
            {
                using var tp = new SKPaint { IsAntialias = true, Color = a.Color, TextSize = textSize, Typeface = typeface };
                float tx = a.Tip.X + (a.Tip.X >= a.Tail.X ? 6f : -6f);
                float ty = a.Tip.Y + (a.Tip.Y <= a.Tail.Y ? -5f : 13f);
                float w = tp.MeasureText(a.Label);
                float left = a.Tip.X >= a.Tail.X ? tx - 3f : tx - w - 3f;
                using var bg = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = pillBg.WithAlpha(215) };
                canvas.DrawRoundRect(new SKRect(left, ty - 11.5f, left + w + 6f, ty + 3.5f), 4f, 4f, bg);
                canvas.DrawText(a.Label, left + 3f, ty, tp);
            }
        }
    }
}
