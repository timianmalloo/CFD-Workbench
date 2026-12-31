using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Results;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.Results;

/// <summary>
/// Surface Cp/Cf scalar field + isoline &amp; 1-click ParaView-grade 3D flow preset canvas for Area 6 ResultsWorkspaceView
/// (docs/design/results-and-candidates.md §7.3).
/// Honors ADR-0010 §Decision (4): receives placed starboard nodes from <c>Placement.Surface</c> and applies only a
/// projection camera and <see cref="Point3.Port"/> symmetry (x, y, z) -&gt; (x, -y, z).
/// Resolves every brush exclusively from existing theme/root resource keys (ZERO Color.Parse calls, PlanDangerBrush and
/// PlanWarningBrush on graphite viewport) and renders all text using <c>PropFontFamily</c> / <c>PropFontSize</c> (&gt;= 11 px; UI-CS-TOKEN 0 findings).
/// </summary>
public sealed class ResultsFieldCanvas : Control
{
    public const string LocalSynthesisBadgeLabel = "Local 3D VLM + 2D Panel preview";
    public const string OpenFoamRansBadgeLabel = "3D OpenFOAM RANS";
    public const string LiveGpuBadgeLabel = LiveGpuProvenance.CompactBadgeLabel;

    public static string ResolveTierBadge(FlowArtifactBundle bundle) =>
        bundle.IsLiveGpuSimulation
            ? LiveGpuBadgeLabel
            : bundle.IsLocalSynthesis
                ? LocalSynthesisBadgeLabel
                : OpenFoamRansBadgeLabel;

    private static readonly string[] VikBrushKeys =
    [
        "VikNeg2Brush",
        "VikNeg1Brush",
        "VikZeroBrush",
        "VikPos1Brush",
        "VikPos2Brush"
    ];

    private static readonly string[] BatlowBrushKeys =
    [
        "Batlow0Brush",
        "Batlow1Brush",
        "Batlow2Brush",
        "Batlow3Brush",
        "Batlow4Brush"
    ];

    private SurfaceFieldProjection? projection;
    private DifferenceFloodResult? differenceOverlay;
    private FlowArtifactBundle? presetBundle;
    private bool showSeparationOverlay;
    private bool showVortexCoreOverlay;
    private string? clearedFailureReason;
    private double? lockedMin;
    private double? lockedMax;

    public ResultsFieldCanvas()
    {
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public int RenderedNodeCount { get; private set; }
    public int RenderedIsolineCount { get; private set; }
    public bool IsClearedForFailedSample => clearedFailureReason is not null;
    public FlowVisualizationPreset ActivePreset { get; private set; } = FlowVisualizationPreset.Custom;
    public double SliceEta { get; private set; } = 0.38;

    public int RenderedVelocityVectorCount { get; private set; }
    public int RenderedForceVectorCount { get; private set; }
    public int RenderedSeparationSegmentCount { get; private set; }
    public int RenderedStreamlineCount { get; private set; }
    public bool RenderedSlicePlane { get; private set; }
    public int RenderedVortexRibbonCount { get; private set; }
    public int RenderedSwirlRingSegmentCount { get; private set; }
    public int RenderedCavitationPocketCount { get; private set; }
    public int RenderedLiveParticleTrailCount { get; private set; }
    public int RenderedLiveIsoCloudSplatCount { get; private set; }
    public LiveGpuFlowFrame? LiveGpuFrame { get; private set; }
    public string? LastProvenanceBadge { get; private set; }

    /// <summary>The header line of the last flow preset drawn, for a check of what it says.</summary>
    internal string? LastPresetHeader { get; private set; }

    /// <summary>Why the last surface field was drawn without its colours, or not at all; null when nothing was missing.</summary>
    internal string? LastFieldNote { get; private set; }

    public string ActiveVariable =>
        ActivePreset switch
        {
            FlowVisualizationPreset.SurfacePressureAndSeparation => "Cp",
            FlowVisualizationPreset.VelocityVectorsAndForces => "|U|/U_inf & L'/D'",
            FlowVisualizationPreset.StreamlinesAndSpanwiseSlices => "Cp",
            FlowVisualizationPreset.WingtipVortices => "|Γ_core|",
            FlowVisualizationPreset.Cavitation => "V_crit",
            _ => differenceOverlay is { Available: true } ? differenceOverlay.Variable : projection?.Variable ?? ""
        };

    public double LastRenderedFontSize { get; private set; } = CanvasTypography.MinimumFontSize;
    public string? LastLegendMaxLabel { get; private set; }
    public string? LastLegendMidLabel { get; private set; }
    public string? LastLegendMinLabel { get; private set; }
    public bool LastRenderedZeroTick { get; private set; }

    /// <summary>
    /// Maps a scalar value to normalized colormap position [0, 1] and discrete palette bin.
    /// Diverging <c>vik</c> fields normalize symmetrically around physical 0.0 so 0.0 always lands on <c>VikZeroBrush</c> (t = 0.5).
    /// </summary>
    public static (double NormalizedT, int BinIndex) MapScalarToColormap(
        double value,
        double valMin,
        double valMax,
        bool isDiverging,
        int paletteLength = 5)
    {
        int count = Math.Max(1, paletteLength);
        double t;
        if (!double.IsFinite(value))
        {
            t = 0.5;
        }
        else if (isDiverging)
        {
            double maxAbs = Math.Max(Math.Abs(valMin), Math.Abs(valMax));
            t = double.IsFinite(maxAbs) && maxAbs > 0.0
                ? Math.Clamp(0.5 + 0.5 * (value / maxAbs), 0.0, 1.0)
                : 0.5;
        }
        else
        {
            double span = valMax - valMin;
            t = double.IsFinite(span) && span > 1e-12
                ? Math.Clamp((value - valMin) / span, 0.0, 1.0)
                : 0.5;
        }
        int bin = Math.Clamp((int)(t * count), 0, count - 1);
        return (t, bin);
    }

    /// <summary>
    /// Adaptive legend label formatter (R2-30): switches to scientific notation (<c>0.00e+0</c>) when
    /// <paramref name="scaleMagnitude"/> &lt; 0.05 so small <c>Cf</c> values (e.g., 0.003) never collapse to "0.00".
    /// </summary>
    public static string FormatLegendValue(double value, double scaleMagnitude)
    {
        if (!double.IsFinite(value)) return "—";
        if (Math.Abs(value) < 1e-12) return "0";
        double mag = double.IsFinite(scaleMagnitude) ? Math.Abs(scaleMagnitude) : Math.Abs(value);
        if (mag < 0.05) return value.ToString("0.00e+0", CultureInfo.InvariantCulture);
        if (mag < 1.0) return value.ToString("0.###", CultureInfo.InvariantCulture);
        return value.ToString("G3", CultureInfo.InvariantCulture);
    }

    public void UpdateField(
        SurfaceFieldProjection? surfaceProjection,
        bool showSeparation,
        bool showVortexCore,
        double? rangeMin = null,
        double? rangeMax = null)
    {
        ActivePreset = FlowVisualizationPreset.Custom;
        presetBundle = null;
        LiveGpuFrame = null;
        ResetPresetCounts();
        projection = surfaceProjection;
        differenceOverlay = null;
        showSeparationOverlay = showSeparation;
        showVortexCoreOverlay = showVortexCore;
        clearedFailureReason = null;
        lockedMin = rangeMin;
        lockedMax = rangeMax;
        RecomputeCounts();
        InvalidateVisual();
    }

    public void ShowDifference(SurfaceFieldProjection? baseProjection, DifferenceFloodResult diff)
    {
        ActivePreset = FlowVisualizationPreset.Custom;
        presetBundle = null;
        LiveGpuFrame = null;
        ResetPresetCounts();
        projection = baseProjection;
        differenceOverlay = diff;
        clearedFailureReason = diff.Available ? null : diff.UnavailableReason;
        lockedMin = diff.ScaleMin;
        lockedMax = diff.ScaleMax;
        RecomputeCounts();
        InvalidateVisual();
    }

    /// <summary>
    /// Binds a captured <see cref="LiveGpuFlowFrame"/> snapshot from CFD Studio into Area 6 Results,
    /// rendering its 3D particle comet trails, volumetric iso-cloud splats, and <c>E10</c> tier provenance badge.
    /// </summary>
    public void SetLiveGpuFrame(
        LiveGpuFlowFrame? frame,
        FlowVisualizationPreset preset = FlowVisualizationPreset.StreamlinesAndSpanwiseSlices,
        double sliceEta = 0.38)
    {
        LiveGpuFrame = frame;
        if (frame is null)
        {
            SetVisualizationPreset(FlowVisualizationPreset.Custom, null, sliceEta);
            return;
        }

        var effectivePreset = preset == FlowVisualizationPreset.Custom
            ? FlowVisualizationPreset.StreamlinesAndSpanwiseSlices
            : preset;
        SetVisualizationPreset(effectivePreset, frame.Bundle, sliceEta);
    }

    /// <summary>
    /// Switches the Area 6 canvas into a 1-click ParaView-grade 3D flow visualization preset.
    /// Enriches <paramref name="flowBundle"/> in memory and honors Ruling 333 D5 (<c>FlowFieldSource == null</c>).
    /// </summary>
    public void SetVisualizationPreset(
        FlowVisualizationPreset preset,
        FlowArtifactBundle? flowBundle,
        double sliceEta = 0.38)
    {
        ActivePreset = preset;
        SliceEta = double.IsFinite(sliceEta) ? Math.Clamp(sliceEta, -0.96, 0.96) : 0.38;
        clearedFailureReason = null;
        differenceOverlay = null;

        if (preset == FlowVisualizationPreset.Custom || flowBundle is null)
        {
            presetBundle = null;
            LiveGpuFrame = null;
            ResetPresetCounts();
            RecomputeCounts();
            InvalidateVisual();
            return;
        }

        if (!flowBundle.IsLiveGpuSimulation ||
            (LiveGpuFrame is { } cur &&
             !string.Equals(cur.Bundle.Provenance.SurfaceHash, flowBundle.Provenance.SurfaceHash, StringComparison.Ordinal)))
        {
            LiveGpuFrame = null;
        }

        var enriched = LocalFlowBundleSynthesizer.EnrichForPresets(flowBundle);
        presetBundle = flowBundle.IsLiveGpuSimulation && !enriched.IsLiveGpuSimulation
            ? enriched with { IsLiveGpuSimulation = true }
            : enriched;
        ComputePresetTelemetry(preset, presetBundle);
        InvalidateVisual();
    }

    /// <summary>Failed-sample pause &amp; clear invariant: clears displayed fields immediately before showing the failure banner.</summary>
    public void ClearForFailedSample(string failureReason)
    {
        projection = null;
        differenceOverlay = null;
        presetBundle = null;
        LiveGpuFrame = null;
        ActivePreset = FlowVisualizationPreset.Custom;
        ResetPresetCounts();
        showSeparationOverlay = false;
        showVortexCoreOverlay = false;
        clearedFailureReason = string.IsNullOrWhiteSpace(failureReason) ? "Sample failed" : failureReason;
        RenderedNodeCount = 0;
        RenderedIsolineCount = 0;
        InvalidateVisual();
    }

    private void ResetPresetCounts()
    {
        RenderedVelocityVectorCount = 0;
        RenderedForceVectorCount = 0;
        RenderedSeparationSegmentCount = 0;
        RenderedStreamlineCount = 0;
        RenderedSlicePlane = false;
        RenderedVortexRibbonCount = 0;
        RenderedSwirlRingSegmentCount = 0;
        RenderedCavitationPocketCount = 0;
        RenderedLiveParticleTrailCount = 0;
        RenderedLiveIsoCloudSplatCount = 0;
        LastProvenanceBadge = null;
    }

    private static bool ShouldRenderLiveSplat(LiveIsoCloudSplat3D splat, FlowVisualizationPreset preset) =>
        splat.IsCavitationPocket
            ? preset is FlowVisualizationPreset.Custom or FlowVisualizationPreset.Cavitation or FlowVisualizationPreset.SurfacePressureAndSeparation
            : preset is FlowVisualizationPreset.Custom or FlowVisualizationPreset.WingtipVortices or FlowVisualizationPreset.StreamlinesAndSpanwiseSlices;

    private void ComputePresetTelemetry(FlowVisualizationPreset preset, FlowArtifactBundle bundle)
    {
        ResetPresetCounts();
        bool hasPort = bundle.SurfaceSamples.Any(s => s.Eta < -1e-4 || s.Y < -1e-5);
        RenderedNodeCount = hasPort ? bundle.SurfaceSamples.Count : bundle.SurfaceSamples.Count * 2;
        RenderedIsolineCount = 5;
        LastProvenanceBadge = ResolveTierBadge(bundle);
        if (bundle.IsLiveGpuSimulation &&
            LiveGpuFrame is { } lgf &&
            string.Equals(lgf.Bundle.Provenance.SurfaceHash, bundle.Provenance.SurfaceHash, StringComparison.Ordinal))
        {
            RenderedLiveParticleTrailCount = lgf.ParticleTrails.Count(t => t.Points.Count >= 2);
            RenderedLiveIsoCloudSplatCount = lgf.IsoCloudSplats.Count(s => ShouldRenderLiveSplat(s, preset));
        }
        bool fieldTraced = bundle.FlowFieldSource is not null;

        switch (preset)
        {
            case FlowVisualizationPreset.VelocityVectorsAndForces:
                RenderedVelocityVectorCount = fieldTraced && bundle.VelocityVectors is not null
                    ? bundle.VelocityVectors.Count(v => double.IsFinite(v.Ux) && double.IsFinite(v.Uy) && double.IsFinite(v.Uz))
                    : 0;
                RenderedForceVectorCount = bundle.SpanForceVectors is { } arrows
                    ? arrows.Count(f => double.IsFinite(f.LiftPerMeterN)) + arrows.Count(f => double.IsFinite(f.DragPerMeterN))
                    : 0;
                break;

            case FlowVisualizationPreset.SurfacePressureAndSeparation:
                int sepSamples = bundle.SurfaceSamples.Count(IsSeparatedSample);
                RenderedSeparationSegmentCount = sepSamples * (hasPort ? 2 : 4);
                break;

            case FlowVisualizationPreset.StreamlinesAndSpanwiseSlices:
                RenderedStreamlineCount = fieldTraced
                    ? bundle.Streamlines.Count(sl => sl.Points.Count >= 2)
                    : 0;
                RenderedSlicePlane = bundle.SurfaceSamples.Count >= 4;
                break;

            case FlowVisualizationPreset.WingtipVortices:
                if (fieldTraced)
                {
                    RenderedVortexRibbonCount = bundle.VortexRibbons.Count(r => r.CenterlinePoints.Count >= 2);
                    RenderedSwirlRingSegmentCount = RenderedVortexRibbonCount * 4 * 16;
                }
                break;

            case FlowVisualizationPreset.Cavitation:
                RenderedCavitationPocketCount = bundle.CavitationPockets?.Count(p => p.Polygon3D.Count >= 3) ?? 0;
                break;
        }
    }

    private static bool IsSeparatedSample(FlowSurfaceSample s) =>
        double.IsFinite(s.CfX) && s.CfX <= 0.0 && s.XOverC >= 0.10 && Math.Abs(s.Eta) <= 0.98;

    private void RecomputeCounts()
    {
        if (clearedFailureReason is not null || projection is null || projection.Nodes.Count == 0)
        {
            RenderedNodeCount = 0;
            RenderedIsolineCount = 0;
            return;
        }
        // Starboard + symmetric port nodes via Point3.Port().
        RenderedNodeCount = projection.Nodes.Count * 2;
        RenderedIsolineCount = 5;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 4 || h <= 4) return;

        var bg = ResolveBrush("ViewportBrush", Brushes.Black);
        var gridBrush = ResolveBrush("ViewportGridBrush", Brushes.Gray);
        var ink = ResolveBrush("ViewportInkBrush", Brushes.White);
        var mute = ResolveBrush("PlanMuteBrush", ink);
        var soft = ResolveBrush("PlanSoftBrush", bg);
        var danger = ResolveBrush("PlanDangerBrush", ink);
        var warning = ResolveBrush("PlanWarningBrush", ink);
        var station = ResolveBrush("StationBrush", ink);
        var foil = ResolveBrush("FoilBrush", ink);
        var foilEdge = ResolveBrush("FoilEdgeBrush", ink);
        var guided = ResolveBrush("GuidedPreviewBrush", station);
        var line = ResolveBrush("LineBrush", gridBrush);

        double fontSize = Math.Max(CanvasTypography.MinimumFontSize, CanvasTypography.ResolveFontSize(this));
        LastRenderedFontSize = fontSize;
        var typeface = CanvasTypography.ResolveTypeface(this);
        var boldTypeface = CanvasTypography.ResolveTypeface(this, FontWeight.SemiBold);

        context.FillRectangle(bg, new Rect(0, 0, w, h));

        if (clearedFailureReason is not null)
        {
            DrawBanner(context, clearedFailureReason, warning, boldTypeface, fontSize, w, h);
            return;
        }

        if (ActivePreset != FlowVisualizationPreset.Custom && presetBundle is not null && presetBundle.SurfaceSamples.Count >= 4)
        {
            Render3DPresetScene(
                context,
                presetBundle,
                ActivePreset,
                w,
                h,
                fontSize,
                typeface,
                boldTypeface,
                gridBrush,
                ink,
                mute,
                soft,
                danger,
                warning,
                station,
                foil,
                foilEdge,
                guided,
                line);
            return;
        }

        LastFieldNote = projection?.NoValuesReason;
        if (projection is null || projection.Nodes.Count == 0 || projection.MinValue is null)
        {
            DrawBanner(context, LastFieldNote ?? "No surface field projected for this sample.", ink, typeface, fontSize, w, h);
            return;
        }

        // Compute world bounds across starboard and Point3.Port() mirror (ADR-0010 §Decision (4)).
        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        foreach (var node in projection.Nodes)
        {
            var stbd = new Point3(node.X, node.Y, node.Z);
            var port = stbd.Port();
            minX = Math.Min(minX, Math.Min(stbd.X, port.X));
            maxX = Math.Max(maxX, Math.Max(stbd.X, port.X));
            minY = Math.Min(minY, Math.Min(stbd.Y, port.Y));
            maxY = Math.Max(maxY, Math.Max(stbd.Y, port.Y));
        }
        if (!double.IsFinite(minX) || !double.IsFinite(maxX) || maxX - minX < 1e-9)
        {
            minX = 0; maxX = 1;
        }
        if (!double.IsFinite(minY) || !double.IsFinite(maxY) || maxY - minY < 1e-9)
        {
            minY = -0.5; maxY = 0.5;
        }

        double padLeft = 18;
        double padRight = 92;
        double padTop = 30;
        double padBottom = 26;
        double plotW = Math.Max(20, w - padLeft - padRight);
        double plotH = Math.Max(20, h - padTop - padBottom);
        double spanY = maxY - minY;
        double spanX = maxX - minX;
        double scale = Math.Min(plotW / spanY, plotH / spanX);
        double cx = padLeft + plotW * 0.5;
        double cy = padTop + plotH * 0.5;
        double midY = 0.5 * (minY + maxY);
        double midX = 0.5 * (minX + maxX);

        Point Project(Point3 p) => new(cx + (p.Y - midY) * scale, cy + (p.X - midX) * scale);

        // Subtle centreline & reference grid.
        var gridPen = new Pen(gridBrush, 1);
        context.DrawLine(gridPen, new Point(cx, padTop), new Point(cx, padTop + plotH));
        context.DrawRectangle(null, new Pen(line, 1), new Rect(padLeft, padTop, plotW, plotH));

        bool isDiverging = differenceOverlay is { Available: true } || string.Equals(projection.Variable, "Cp", StringComparison.Ordinal);
        string[] paletteKeys = isDiverging ? VikBrushKeys : BatlowBrushKeys;
        IBrush[] palette = paletteKeys.Select(k => ResolveBrush(k, ink)).ToArray();

        double valMin = lockedMin ?? projection.MinValue ?? -1.0;
        double valMax = lockedMax ?? projection.MaxValue ?? 1.0;
        if (Math.Abs(valMax - valMin) < 1e-9) { valMin -= 0.5; valMax += 0.5; }
        double maxAbs = Math.Max(Math.Abs(valMin), Math.Abs(valMax));
        if (!double.IsFinite(maxAbs) || maxAbs < 1e-12) maxAbs = 1.0;

        // Render surface scalar field over starboard & port halves + isoline markers.
        var isoPen = new Pen(ink, 1);
        var sepPen = new Pen(danger, 2);
        var vortexPen = new Pen(warning, 1.5);
        double dotRadius = Math.Clamp(scale * 0.012, 2.0, 5.0);

        for (int i = 0; i < projection.Nodes.Count; i++)
        {
            var node = projection.Nodes[i];
            var stbdPt = Project(new Point3(node.X, node.Y, node.Z));
            var portPt = Project(new Point3(node.X, node.Y, node.Z).Port());
            if (node.Value is not { } value) // no colour, and no mark that a colour would carry
            {
                context.DrawEllipse(mute, null, stbdPt, dotRadius, dotRadius);
                context.DrawEllipse(mute, null, portPt, dotRadius, dotRadius);
                continue;
            }

            var (t, bin) = MapScalarToColormap(value, valMin, valMax, isDiverging, palette.Length);
            var fill = palette[bin];

            context.DrawEllipse(fill, null, stbdPt, dotRadius, dotRadius);
            context.DrawEllipse(fill, null, portPt, dotRadius, dotRadius);

            // Isoline contour ticks near quantized levels (0.2, 0.4, 0.6, 0.8).
            if (Math.Abs((t * 5.0) - Math.Round(t * 5.0)) < 0.08)
            {
                context.DrawEllipse(null, isoPen, stbdPt, dotRadius + 1.0, dotRadius + 1.0);
                context.DrawEllipse(null, isoPen, portPt, dotRadius + 1.0, dotRadius + 1.0);
            }

            if (showSeparationOverlay && t < 0.2)
            {
                context.DrawLine(sepPen, new Point(stbdPt.X - 3, stbdPt.Y), new Point(stbdPt.X + 3, stbdPt.Y));
                context.DrawLine(sepPen, new Point(portPt.X - 3, portPt.Y), new Point(portPt.X + 3, portPt.Y));
            }

            if (showVortexCoreOverlay && node.Eta >= 0.85)
            {
                context.DrawEllipse(null, vortexPen, stbdPt, dotRadius + 2.5, dotRadius + 2.5);
                context.DrawEllipse(null, vortexPen, portPt, dotRadius + 2.5, dotRadius + 2.5);
            }
        }

        // Header title & colormap legend bar on right edge.
        string header = string.Create(CultureInfo.InvariantCulture,
            $"{ActiveVariable} ({projection.Unit}) · {(isDiverging ? ProvenanceStrip.VikCrameri : ProvenanceStrip.BatlowCrameri)}");
        DrawText(context, header, boldTypeface, fontSize, ink, new Point(padLeft, 6));

        DrawColorbar(context, palette, line, ink, typeface, boldTypeface, fontSize, w, padRight, padTop, plotH, isDiverging, valMin, valMax, maxAbs);
        DrawText(context, "Port (-y) · Starboard (+y)", typeface, fontSize, ink, new Point(padLeft, h - fontSize - 6));
        if (LastFieldNote is not null) DrawText(context, LastFieldNote, typeface, fontSize, warning, new Point(padLeft + 8, padTop + plotH - fontSize - 8));
    }

    private void Render3DPresetScene(
        DrawingContext context,
        FlowArtifactBundle bundle,
        FlowVisualizationPreset preset,
        double w,
        double h,
        double fontSize,
        Typeface typeface,
        Typeface boldTypeface,
        IBrush gridBrush,
        IBrush ink,
        IBrush mute,
        IBrush soft,
        IBrush danger,
        IBrush warning,
        IBrush station,
        IBrush foil,
        IBrush foilEdge,
        IBrush guided,
        IBrush line)
    {
        bool hasPort = bundle.SurfaceSamples.Any(s => s.Eta < -1e-4 || s.Y < -1e-5);
        var samples = new List<FlowSurfaceSample>(hasPort ? bundle.SurfaceSamples.Count : bundle.SurfaceSamples.Count * 2);
        samples.AddRange(bundle.SurfaceSamples);
        if (!hasPort)
        {
            foreach (var s in bundle.SurfaceSamples)
            {
                if (Math.Abs(s.Eta) < 1e-5 && Math.Abs(s.Y) < 1e-6) continue;
                samples.Add(s with { Eta = -s.Eta, Y = -s.Y });
            }
        }

        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
        double maxAbsCp = 0.5;
        double minVCrit = double.PositiveInfinity, maxVCrit = double.NegativeInfinity;

        foreach (var s in samples)
        {
            if (s.X < minX) minX = s.X;
            if (s.X > maxX) maxX = s.X;
            if (s.Y < minY) minY = s.Y;
            if (s.Y > maxY) maxY = s.Y;
            if (s.Z < minZ) minZ = s.Z;
            if (s.Z > maxZ) maxZ = s.Z;
            if (double.IsFinite(s.Cp)) maxAbsCp = Math.Max(maxAbsCp, Math.Abs(s.Cp));
            if (s.VCritKnots is { } vc && double.IsFinite(vc))
            {
                if (vc < minVCrit) minVCrit = vc;
                if (vc > maxVCrit) maxVCrit = vc;
            }
        }
        if (!double.IsFinite(minX)) { minX = -0.1; maxX = 0.1; minY = -0.5; maxY = 0.5; minZ = -0.05; maxZ = 0.05; }
        if (!double.IsFinite(minVCrit)) { minVCrit = 14.0; maxVCrit = 34.0; }
        double halfSpan = Math.Max(0.10, Math.Max(Math.Abs(minY), Math.Abs(maxY)));
        double midX = 0.5 * (minX + maxX);
        double midY = 0.5 * (minY + maxY);
        double midZ = 0.5 * (minZ + maxZ);

        // Isometric 3D camera basis (forward-starboard-elevated view so X, Y, and vertical Z forces/swirl/slices separate cleanly).
        const double yawRad = -0.62;
        const double pitchRad = 0.46;
        double cosY = Math.Cos(yawRad), sinY = Math.Sin(yawRad);
        double cosP = Math.Cos(pitchRad), sinP = Math.Sin(pitchRad);

        double padLeft = 18;
        double padRight = 92;
        double padTop = 34;
        double padBottom = 28;
        double plotW = Math.Max(40, w - padLeft - padRight);
        double plotH = Math.Max(40, h - padTop - padBottom);
        double worldSpan = Math.Max(0.25, Math.Max(maxY - minY, (maxX - minX) * 2.1));
        double scale = Math.Min(plotW / (worldSpan * 1.18), plotH / (worldSpan * 0.62));
        double cx = padLeft + plotW * 0.50;
        double cy = padTop + plotH * 0.56;

        (Point Screen, double Depth) Project3D(double x, double y, double z)
        {
            double dx = x - midX;
            double dy = y - midY;
            double dz = z - midZ;
            // Screen horizontal follows spanwise Y + oblique X; vertical follows Z - oblique depth.
            double rx = dy * cosY - dx * sinY;
            double ry = dy * sinY + dx * cosY;
            double sy = dz * cosP - ry * sinP;
            double depth = ry * cosP + dz * sinP;
            return (new Point(cx + rx * scale, cy - sy * scale), depth);
        }

        context.DrawRectangle(null, new Pen(line, 1), new Rect(padLeft, padTop, plotW, plotH));

        // 3D reference floor grid
        var gridPen = new Pen(gridBrush, 1);
        double floorZ = minZ - 0.14 * halfSpan;
        for (int g = -2; g <= 2; g++)
        {
            double gy = g * 0.5 * halfSpan;
            var a = Project3D(minX - 0.12 * halfSpan, gy, floorZ).Screen;
            var b = Project3D(maxX + 0.35 * halfSpan, gy, floorZ).Screen;
            context.DrawLine(gridPen, a, b);
        }

        IBrush[] vik = VikBrushKeys.Select(k => ResolveBrush(k, ink)).ToArray();
        IBrush[] batlow = BatlowBrushKeys.Select(k => ResolveBrush(k, ink)).ToArray();
        bool useCavRamp = preset == FlowVisualizationPreset.Cavitation;
        IBrush[] surfPalette = useCavRamp ? batlow : vik;
        double valMin = useCavRamp ? minVCrit : -maxAbsCp;
        double valMax = useCavRamp ? maxVCrit : maxAbsCp;

        // Build and painter-sort 3D surface quads across spanwise rows
        var quads = new List<(double Depth, Point P0, Point P1, Point P2, Point P3, IBrush Fill, bool Separated)>();
        int sepSegCount = 0;
        foreach (bool isUpper in new[] { false, true })
        {
            var rows = samples
                .Where(s => s.IsUpper == isUpper)
                .GroupBy(s => Math.Round(s.Eta, 3))
                .OrderBy(g => g.Key)
                .Select(g => g.OrderBy(s => s.XOverC).ToArray())
                .Where(r => r.Length >= 2)
                .ToArray();

            for (int r = 0; r + 1 < rows.Length; r++)
            {
                var rA = rows[r];
                var rB = rows[r + 1];
                int n = Math.Min(rA.Length, rB.Length);
                for (int c = 0; c + 1 < n; c++)
                {
                    var s00 = rA[c];
                    var s01 = rA[c + 1];
                    var s11 = rB[c + 1];
                    var s10 = rB[c];
                    var p0 = Project3D(s00.X, s00.Y, s00.Z);
                    var p1 = Project3D(s01.X, s01.Y, s01.Z);
                    var p2 = Project3D(s11.X, s11.Y, s11.Z);
                    var p3 = Project3D(s10.X, s10.Y, s10.Z);
                    double depth = 0.25 * (p0.Depth + p1.Depth + p2.Depth + p3.Depth);

                    double? scalar = useCavRamp
                        ? s00.VCritKnots ?? s11.VCritKnots
                        : 0.25 * (s00.Cp + s01.Cp + s11.Cp + s10.Cp);
                    IBrush fill = scalar is { } sv && double.IsFinite(sv)
                        ? surfPalette[MapScalarToColormap(sv, valMin, valMax, !useCavRamp, surfPalette.Length).BinIndex]
                        : mute;
                    bool sep = IsSeparatedSample(s00) || IsSeparatedSample(s01) || IsSeparatedSample(s11) || IsSeparatedSample(s10);
                    quads.Add((depth, p0.Screen, p1.Screen, p2.Screen, p3.Screen, fill, sep));
                }
            }
        }

        quads.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        var edgePen = new Pen(foilEdge, 0.6);
        var sepHatchPen = new Pen(danger, 1.8);
        var sepBorderPen = new Pen(danger, 2.2);

        foreach (var q in quads)
        {
            var geom = new StreamGeometry();
            using (var gctx = geom.Open())
            {
                gctx.BeginFigure(q.P0, isFilled: true);
                gctx.LineTo(q.P1);
                gctx.LineTo(q.P2);
                gctx.LineTo(q.P3);
                gctx.EndFigure(isClosed: true);
            }
            context.DrawGeometry(q.Fill, edgePen, geom);

            if (preset == FlowVisualizationPreset.SurfacePressureAndSeparation && q.Separated)
            {
                context.DrawLine(sepHatchPen, q.P0, q.P2);
                context.DrawLine(sepBorderPen, LerpPt(q.P0, q.P1, 0.5), LerpPt(q.P3, q.P2, 0.5));
                sepSegCount += 2;
            }
        }

        if (preset == FlowVisualizationPreset.SurfacePressureAndSeparation)
            RenderedSeparationSegmentCount = Math.Max(RenderedSeparationSegmentCount, sepSegCount);

        // Live GPU volumetric iso-cloud splats & 3D tapered particle comet trails (pure theme brushes + PushOpacity, zero Color.Parse)
        if (bundle.IsLiveGpuSimulation &&
            LiveGpuFrame is { } liveFrame &&
            string.Equals(liveFrame.Bundle.Provenance.SurfaceHash, bundle.Provenance.SurfaceHash, StringComparison.Ordinal))
        {
            var sortedSplats = liveFrame.IsoCloudSplats
                .Where(s => ShouldRenderLiveSplat(s, preset))
                .Select(s =>
                {
                    var proj = Project3D(s.X, s.Y, s.Z);
                    return (proj.Depth, proj.Screen, Splat: s);
                })
                .OrderBy(item => item.Depth)
                .ToArray();

            foreach (var item in sortedSplats)
            {
                double radPx = Math.Clamp(Math.Max(0.006, item.Splat.RadiusMeters) * scale, 4.5, 36.0);
                double intensity = Math.Clamp(double.IsFinite(item.Splat.Intensity) ? item.Splat.Intensity : 0.65, 0.25, 1.0);
                IBrush splatBrush = item.Splat.IsCavitationPocket
                    ? (intensity >= 0.72 ? danger : warning)
                    : guided;

                using (context.PushOpacity(0.12 * intensity))
                    context.DrawEllipse(splatBrush, null, item.Screen, radPx, radPx);
                using (context.PushOpacity(0.18 * intensity))
                    context.DrawEllipse(splatBrush, null, item.Screen, radPx * 0.62, radPx * 0.62);
            }
            RenderedLiveIsoCloudSplatCount = sortedSplats.Length;

            int trailDrawn = 0;
            foreach (var trail in liveFrame.ParticleTrails)
            {
                if (trail.Points.Count < 2)
                    continue;
                int bin = MapScalarToColormap(trail.SpeedRatio, 0.35, 1.65, isDiverging: false, batlow.Length).BinIndex;
                var trailBrush = batlow[bin];
                var pts = trail.Points.Select(p => Project3D(p.X, p.Y, p.Z).Screen).ToArray();
                int segCount = pts.Length - 1;
                for (int s = 0; s < segCount; s++)
                {
                    double frac = segCount == 1 ? 1.0 : (s + 1) / (double)segCount;
                    double width = 1.0 + 1.5 * frac;
                    using (context.PushOpacity(0.32 + 0.62 * frac))
                        context.DrawLine(new Pen(trailBrush, width), pts[s], pts[s + 1]);
                }
                context.DrawEllipse(ink, new Pen(trailBrush, 1.2), pts[^1], 2.2, 2.2);
                trailDrawn++;
            }
            RenderedLiveParticleTrailCount = trailDrawn;
        }

        bool fieldTraced = bundle.FlowFieldSource is not null;
        string hudSummary = "";

        if (preset == FlowVisualizationPreset.VelocityVectorsAndForces)
        {
            int velDrawn = 0;
            if (fieldTraced && bundle.VelocityVectors is { Count: > 0 } velVecs)
            {
                double baseLen = Math.Clamp(0.14 * halfSpan, 0.020, 0.085);
                foreach (var v in velVecs)
                {
                    double mag = Math.Sqrt(v.Ux * v.Ux + v.Uy * v.Uy + v.Uz * v.Uz);
                    if (!double.IsFinite(mag) || mag < 1e-6) continue;
                    double len = baseLen * Math.Clamp(0.45 + 0.55 * v.SpeedRatio, 0.35, 1.55);
                    var tail = Project3D(v.X, v.Y, v.Z).Screen;
                    var tip = Project3D(v.X + (v.Ux / mag) * len, v.Y + (v.Uy / mag) * len, v.Z + (v.Uz / mag) * len).Screen;
                    int bin = MapScalarToColormap(v.SpeedRatio, 0.35, 1.65, isDiverging: false, batlow.Length).BinIndex;
                    DrawArrow2D(context, tail, tip, batlow[bin], 1.7, 6.0);
                    velDrawn++;
                }
            }
            RenderedVelocityVectorCount = velDrawn;

            int forceDrawn = 0;
            if (bundle.SpanForceVectors is { Count: > 0 } rawForces)
            {
                var forces = rawForces.Where(f =>
                    double.IsFinite(f.X) && double.IsFinite(f.Y) && double.IsFinite(f.Z) &&
                    double.IsFinite(f.LiftPerMeterN)).ToArray();
                if (forces.Length > 0)
                {
                    double maxLift = Math.Max(1.0, forces.Max(f => Math.Abs(f.LiftPerMeterN)));
                    double maxDrag = forces.Where(f => double.IsFinite(f.DragPerMeterN)).Select(f => Math.Abs(f.DragPerMeterN)).Append(0.1).Max();
                    double liftScale = 0.32 * halfSpan / maxLift;
                    double dragScale = 0.16 * halfSpan / maxDrag;

                    Point? prevAnchor = null;
                    Point? prevLiftTip = null;
                    foreach (var f in forces.OrderBy(x => x.Eta))
                    {
                        var anchor = Project3D(f.X, f.Y, f.Z).Screen;
                        var liftTip = Project3D(f.X + f.LiftFx * liftScale, f.Y + f.LiftFy * liftScale, f.Z + f.LiftFz * liftScale).Screen;
                        var dragTip = Project3D(f.X + f.DragFx * dragScale, f.Y + f.DragFy * dragScale, f.Z + f.DragFz * dragScale).Screen;

                        if (prevAnchor is { } pa && prevLiftTip is { } pl && Math.Abs(f.Eta) > 0.02)
                            context.DrawLine(new Pen(station, 1.1), pl, liftTip);
                        prevAnchor = anchor;
                        prevLiftTip = liftTip;

                        DrawArrow2D(context, anchor, liftTip, station, 2.3, 7.5);
                        forceDrawn++;
                        if (!double.IsFinite(f.DragPerMeterN)) continue;
                        DrawArrow2D(context, anchor, dragTip, warning, 2.0, 6.5);
                        forceDrawn++;
                    }
                }
            }
            RenderedForceVectorCount = forceDrawn;
            hudSummary = bundle.IsLiveGpuSimulation ? LiveGpuEstimate.LiftVectors
                : $"CL {Recorded(bundle.Cl, "+0.000;-0.000;0.000")} · CD {Recorded(bundle.Cd, "0.0000")} · {(bundle.IsLocalSynthesis ? $"{LocalFlowBundleSynthesizer.DragNcrit} · L' & D' vectors" : "L' vectors")}"; // COPY-1954, COPY-2384
        }
        else if (preset == FlowVisualizationPreset.SurfacePressureAndSeparation)
        {
            hudSummary = bundle.IsLiveGpuSimulation ? LiveGpuEstimate.Reversal(LiveGpuEstimate.Screens(bundle), RenderedSeparationSegmentCount > 0)
                : bundle.IsLocalSynthesis ? $"Cp flood · {LocalFlowBundleSynthesizer.SeparationNotAssessed}"
                : RenderedSeparationSegmentCount > 0
                ? string.Create(CultureInfo.InvariantCulture, $"Cp flood + {RenderedSeparationSegmentCount} separation segments (Cf,x <= 0)")
                : "Cp flood · Cf,x > 0 attached across surface";
        }
        else if (preset == FlowVisualizationPreset.StreamlinesAndSpanwiseSlices)
        {
            int slDrawn = 0;
            if (fieldTraced)
            {
                var glowPen = new Pen(foil, 3.2);
                var corePen = new Pen(station, 1.6);
                foreach (var sl in bundle.Streamlines)
                {
                    if (sl.Points.Count < 2) continue;
                    var pts = sl.Points.Select(p => Project3D(p.X, p.Y, p.Z).Screen).ToArray();
                    for (int i = 1; i < pts.Length; i++)
                    {
                        context.DrawLine(glowPen, pts[i - 1], pts[i]);
                        context.DrawLine(corePen, pts[i - 1], pts[i]);
                    }
                    int arrowIdx = Math.Clamp((pts.Length * 2) / 3, 1, pts.Length - 1);
                    DrawArrow2D(context, pts[arrowIdx - 1], pts[arrowIdx], station, 1.8, 6.5);
                    slDrawn++;
                }
            }
            RenderedStreamlineCount = slDrawn;

            // Contoured spanwise η slice plane
            double yCut = SliceEta * halfSpan;
            double zBot = minZ - 0.14 * halfSpan;
            double zTop = maxZ + 0.18 * halfSpan;
            double xFront = minX - 0.08 * halfSpan;
            double xAft = maxX + 0.10 * halfSpan;
            var q0 = Project3D(xFront, yCut, zBot).Screen;
            var q1 = Project3D(xAft, yCut, zBot).Screen;
            var q2 = Project3D(xAft, yCut, zTop).Screen;
            var q3 = Project3D(xFront, yCut, zTop).Screen;

            var planeGeom = new StreamGeometry();
            using (var gctx = planeGeom.Open())
            {
                gctx.BeginFigure(q0, isFilled: true);
                gctx.LineTo(q1);
                gctx.LineTo(q2);
                gctx.LineTo(q3);
                gctx.EndFigure(isClosed: true);
            }
            context.DrawGeometry( null, new Pen(station, 1.8), planeGeom);

            // Off-body contoured field bands around nearest section row on the slice plane
            double nearestEta = samples.MinBy(s => Math.Abs(s.Eta - SliceEta))?.Eta ?? 0.0;
            var sliceSamples = samples.Where(s => Math.Abs(s.Eta - nearestEta) < 0.03).ToArray();
            var upSlice = sliceSamples.Where(s => s.IsUpper).OrderBy(s => s.XOverC).ToArray();
            var loSlice = sliceSamples.Where(s => !s.IsUpper).OrderByDescending(s => s.XOverC).ToArray();
            var ring = upSlice.Concat(loSlice).ToArray();
            if (ring.Length >= 4)
            {
                double sliceChord = Math.Max(0.02, ring.Max(s => s.X) - ring.Min(s => s.X));
                double cX = ring.Average(s => s.X);
                double cZ = ring.Average(s => s.Z);
                double[] bandOffsets = [0.42 * sliceChord, 0.24 * sliceChord, 0.10 * sliceChord];
                foreach (double offset in bandOffsets)
                {
                    for (int i = 0; i < ring.Length; i++)
                    {
                        var sA = ring[i];
                        var sB = ring[(i + 1) % ring.Length];
                        double nxA = sA.X - cX, nzA = sA.Z - cZ;
                        double nLenA = Math.Max(1e-5, double.Hypot(nxA, nzA));
                        double nxB = sB.X - cX, nzB = sB.Z - cZ;
                        double nLenB = Math.Max(1e-5, double.Hypot(nxB, nzB));
                        double cpBand = 0.5 * (sA.Cp + sB.Cp) * Math.Exp(-offset / (0.25 * sliceChord));
                        int bin = MapScalarToColormap(cpBand, -maxAbsCp, maxAbsCp, isDiverging: true, vik.Length).BinIndex;
                        var bA = Project3D(sA.X + (nxA / nLenA) * offset, yCut, sA.Z + (nzA / nLenA) * offset).Screen;
                        var bB = Project3D(sB.X + (nxB / nLenB) * offset, yCut, sB.Z + (nzB / nLenB) * offset).Screen;
                        var wA = Project3D(sA.X, yCut, sA.Z).Screen;
                        var wB = Project3D(sB.X, yCut, sB.Z).Screen;
                        var bandQuad = new StreamGeometry();
                        using (var bctx = bandQuad.Open())
                        {
                            bctx.BeginFigure(wA, isFilled: true);
                            bctx.LineTo(wB);
                            bctx.LineTo(bB);
                            bctx.LineTo(bA);
                            bctx.EndFigure(isClosed: true);
                        }
                        context.DrawGeometry(vik[bin], null, bandQuad);
                    }
                }

                var loopGeom = new StreamGeometry();
                using (var lctx = loopGeom.Open())
                {
                    lctx.BeginFigure(Project3D(ring[0].X, yCut, ring[0].Z).Screen, isFilled: true);
                    for (int i = 1; i < ring.Length; i++)
                        lctx.LineTo(Project3D(ring[i].X, yCut, ring[i].Z).Screen);
                    lctx.EndFigure(isClosed: true);
                }
                context.DrawGeometry(soft, new Pen(station, 2.2), loopGeom);
            }

            RenderedSlicePlane = true;
            hudSummary = string.Create(CultureInfo.InvariantCulture, $"Streamlines + contoured slice η = {SliceEta:+0.00;-0.00;0.00}");
        }
        else if (preset == FlowVisualizationPreset.WingtipVortices)
        {
            int ribDrawn = 0;
            int swirlSegs = 0;
            double peakGamma = 0.0;
            if (fieldTraced)
            {
                var tubePen = new Pen(guided, 5.2);
                var innerPen = new Pen(ink, 1.5);
                var swirlPen = new Pen(station, 1.6);
                foreach (var rib in bundle.VortexRibbons)
                {
                    if (rib.CenterlinePoints.Count < 2) continue;
                    peakGamma = Math.Max(peakGamma, Math.Abs(rib.CoreStrength));
                    var corePts = rib.CenterlinePoints.Select(p => Project3D(p.X, p.Y, p.Z).Screen).ToArray();
                    for (int i = 1; i < corePts.Length; i++)
                    {
                        context.DrawLine(tubePen, corePts[i - 1], corePts[i]);
                        context.DrawLine(innerPen, corePts[i - 1], corePts[i]);
                    }

                    double baseR = Math.Clamp(Math.Max(0.012, rib.RadiusMeters * 1.6), 0.014, 0.12 * halfSpan);
                    double rotSign = rib.CoreStrength >= 0 ? 1.0 : -1.0;
                    foreach (double u in new[] { 0.18, 0.42, 0.66, 0.88 })
                    {
                        int idx = Math.Clamp((int)Math.Round(u * (rib.CenterlinePoints.Count - 1)), 0, rib.CenterlinePoints.Count - 1);
                        var c = rib.CenterlinePoints[idx];
                        double rLocal = baseR * (0.85 + 0.45 * Math.Sqrt(u));
                        const int steps = 16;
                        Point prev = default;
                        for (int k = 0; k <= steps; k++)
                        {
                            double ang = (2.0 * Math.PI * k) / steps;
                            var pt = Project3D(c.X, c.Y + rLocal * Math.Cos(ang), c.Z + rLocal * Math.Sin(ang)).Screen;
                            if (k > 0)
                            {
                                context.DrawLine(swirlPen, prev, pt);
                                swirlSegs++;
                            }
                            if (k == 4 || k == 12)
                            {
                                double nextAng = ang + rotSign * 0.32;
                                var arrowTip = Project3D(c.X, c.Y + rLocal * Math.Cos(nextAng), c.Z + rLocal * Math.Sin(nextAng)).Screen;
                                DrawArrow2D(context, pt, arrowTip, warning, 1.6, 5.5);
                            }
                            prev = pt;
                        }
                    }
                    ribDrawn++;
                }
            }
            RenderedVortexRibbonCount = ribDrawn;
            RenderedSwirlRingSegmentCount = swirlSegs;
            string gammaFmt = peakGamma >= 100.0
                ? peakGamma.ToString("0.00e+0", CultureInfo.InvariantCulture)
                : peakGamma.ToString("0.0000", CultureInfo.InvariantCulture);
            hudSummary = ribDrawn > 0
                ? bundle.IsLiveGpuSimulation ? LiveGpuEstimate.Ribbons : $"|Γ_core| = {gammaFmt} m²/s (core circulation)"
                : "No solved off-body velocity sample for vortex cores";
        }
        else if (preset == FlowVisualizationPreset.Cavitation)
        {
            int pocketsDrawn = 0;
            FlowCavitationPocket3D? gov = null;
            if (bundle.CavitationPockets is { Count: > 0 } pockets)
            {
                double liftZ = Math.Clamp(0.024 * halfSpan, 0.005, 0.016);
                foreach (var pocket in pockets)
                {
                    if (pocket.Polygon3D.Count < 3) continue;
                    if (gov is null || pocket.MinMarginRatio < gov.MinMarginRatio)
                        gov = pocket;

                    double dz = pocket.IsUpper ? liftZ : -liftZ;
                    var capPts = pocket.Polygon3D.Select(p => Project3D(p.X, p.Y, p.Z + dz).Screen).ToArray();
                    var basePts = pocket.Polygon3D.Select(p => Project3D(p.X, p.Y, p.Z).Screen).ToArray();
                    var accent = pocket.MinMarginRatio < 1.0 ? danger : (pocket.MinMarginRatio < 1.25 ? warning : station);

                    var capGeom = new StreamGeometry();
                    using (var cctx = capGeom.Open())
                    {
                        cctx.BeginFigure(capPts[0], isFilled: true);
                        for (int i = 1; i < capPts.Length; i++)
                            cctx.LineTo(capPts[i]);
                        cctx.EndFigure(isClosed: true);
                    }
                    context.DrawGeometry(soft, new Pen(accent, 2.4), capGeom);
                    for (int i = 0; i < capPts.Length; i++)
                        context.DrawLine(new Pen(accent, 1.3), basePts[i], capPts[i]);

                    pocketsDrawn++;
                }
            }
            RenderedCavitationPocketCount = pocketsDrawn;
            string Speed(double? knots) => knots is null ? Recorded(null, "") : Recorded(knots, "0.0") + " kn";
            hudSummary = bundle.IsLiveGpuSimulation
                ? LiveGpuEstimate.CriticalSpeed(LiveGpuEstimate.Screens(bundle), bundle.MinVCritKnots, bundle.Provenance.DepthRefMeters)
                : gov is not null
                ? string.Create(CultureInfo.InvariantCulture,
                    $"σ/(-Cp) = {gov.MinMarginRatio:0.00} · V_crit = {Speed(gov.MinVCritKnots ?? bundle.MinVCritKnots)}")
                : $"V_crit min = {Speed(bundle.MinVCritKnots)}";
        }

        // Header, provenance tier badge, and colorbar
        string presetLabel = preset switch
        {
            FlowVisualizationPreset.VelocityVectorsAndForces => "Velocity & Forces",
            FlowVisualizationPreset.SurfacePressureAndSeparation => "Pressure & Separation",
            FlowVisualizationPreset.StreamlinesAndSpanwiseSlices => "Streamlines & Slices",
            FlowVisualizationPreset.WingtipVortices => "Wingtip Vortices",
            FlowVisualizationPreset.Cavitation => "Cavitation (V_crit kn)",
            _ => ActiveVariable
        };
        LastPresetHeader = $"{presetLabel} · {hudSummary}";
        DrawText(context, LastPresetHeader, boldTypeface, fontSize, ink, new Point(padLeft, 6));

        string tierBadge = ResolveTierBadge(bundle);
        LastProvenanceBadge = tierBadge;
        var badgeAccent = bundle.IsLiveGpuSimulation ? guided : bundle.IsLocalSynthesis ? warning : station;
        var badgeFt = new FormattedText(tierBadge, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, boldTypeface, fontSize, badgeAccent);
        double badgeW = badgeFt.Width + 14;
        double badgeH = badgeFt.Height + 6;
        var badgeRect = new Rect(Math.Max(padLeft, padLeft + plotW - badgeW - 6), padTop + 6, badgeW, badgeH);
        context.FillRectangle(soft, badgeRect, 4f);
        context.DrawRectangle(null, new Pen(badgeAccent, 1.2), badgeRect, 4f);
        context.DrawText(badgeFt, new Point(badgeRect.X + 7, badgeRect.Y + 3));

        if (!fieldTraced && preset is FlowVisualizationPreset.VelocityVectorsAndForces or FlowVisualizationPreset.StreamlinesAndSpanwiseSlices or FlowVisualizationPreset.WingtipVortices)
        {
            string note = bundle.FlowFieldNote ?? "No solved off-body velocity sample in this run; solve again to draw 3D off-body vectors and streamlines.";
            DrawText(context, note, typeface, fontSize, warning, new Point(padLeft + 8, padTop + plotH - fontSize - 8));
        }

        double maxAbsScale = useCavRamp ? Math.Max(Math.Abs(valMin), Math.Abs(valMax)) : maxAbsCp;
        DrawColorbar(context, surfPalette, line, ink, typeface, boldTypeface, fontSize, w, padRight, padTop, plotH, !useCavRamp, valMin, valMax, maxAbsScale);
        DrawText(context, "3D Iso · Port (-y) · Starboard (+y)", typeface, fontSize, mute, new Point(padLeft, h - fontSize - 6));
    }

    private void DrawColorbar(
        DrawingContext context,
        IBrush[] palette,
        IBrush line,
        IBrush ink,
        Typeface typeface,
        Typeface boldTypeface,
        double fontSize,
        double w,
        double padRight,
        double padTop,
        double plotH,
        bool isDiverging,
        double valMin,
        double valMax,
        double maxAbs)
    {
        double barX = w - padRight + 12;
        double barW = 14;
        double segH = plotH / palette.Length;
        for (int i = 0; i < palette.Length; i++)
        {
            int idx = palette.Length - 1 - i;
            context.FillRectangle(palette[idx], new Rect(barX, padTop + i * segH, barW, segH + 0.5));
        }
        context.DrawRectangle(null, new Pen(line, 1), new Rect(barX, padTop, barW, plotH));

        double legendMax = isDiverging ? maxAbs : valMax;
        double legendMin = isDiverging ? -maxAbs : valMin;
        bool coloursOnly = presetBundle is { IsLiveGpuSimulation: true };
        string maxLabel = coloursOnly ? "high" : FormatLegendValue(legendMax, maxAbs);
        string minLabel = coloursOnly ? "low" : FormatLegendValue(legendMin, maxAbs);
        LastLegendMaxLabel = maxLabel;
        LastLegendMinLabel = minLabel;

        DrawText(context, maxLabel, typeface, fontSize, ink, new Point(barX + barW + 4, padTop));
        if (isDiverging)
        {
            double zeroY = padTop + plotH * 0.5;
            context.DrawLine(new Pen(ink, 1.5), new Point(barX - 3, zeroY), new Point(barX + barW + 3, zeroY));
            DrawText(context, "0", boldTypeface, fontSize, ink, new Point(barX + barW + 5, zeroY - fontSize * 0.6));
            LastLegendMidLabel = "0";
            LastRenderedZeroTick = true;
        }
        else
        {
            LastLegendMidLabel = null;
            LastRenderedZeroTick = false;
        }
        DrawText(context, minLabel, typeface, fontSize, ink, new Point(barX + barW + 4, Math.Max(padTop + 14, padTop + plotH - fontSize - 2)));
    }

    private static string Recorded(double? value, string format) => value?.ToString(format, CultureInfo.InvariantCulture) ?? "not recorded";

    private static Point LerpPt(Point a, Point b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static void DrawArrow2D(DrawingContext ctx, Point tail, Point tip, IBrush brush, double strokeWidth, double headLength)
    {
        double dx = tip.X - tail.X;
        double dy = tip.Y - tail.Y;
        double len = double.Hypot(dx, dy);
        if (len < 1.5) return;
        double ux = dx / len;
        double uy = dy / len;
        double hl = Math.Min(headLength, len * 0.55);
        double hw = hl * 0.52;

        ctx.DrawLine(new Pen(brush, strokeWidth), tail, tip);
        var b1 = new Point(tip.X - ux * hl - uy * hw, tip.Y - uy * hl + ux * hw);
        var b2 = new Point(tip.X - ux * hl + uy * hw, tip.Y - uy * hl - ux * hw);
        var head = new StreamGeometry();
        using (var gctx = head.Open())
        {
            gctx.BeginFigure(tip, isFilled: true);
            gctx.LineTo(b1);
            gctx.LineTo(b2);
            gctx.EndFigure(isClosed: true);
        }
        ctx.DrawGeometry(brush, null, head);
    }

    private static void DrawBanner(DrawingContext ctx, string text, IBrush brush, Typeface typeface, double fontSize, double w, double h)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, brush)
        {
            MaxTextWidth = Math.Max(40, w - 32)
        };
        ctx.DrawText(ft, new Point(Math.Max(16, (w - ft.Width) * 0.5), Math.Max(16, (h - ft.Height) * 0.5)));
    }

    private static void DrawText(DrawingContext ctx, string text, Typeface typeface, double fontSize, IBrush brush, Point origin)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, brush);
        ctx.DrawText(ft, origin);
    }

    private IBrush ResolveBrush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var val) && val is IBrush b ? b : fallback;
}
