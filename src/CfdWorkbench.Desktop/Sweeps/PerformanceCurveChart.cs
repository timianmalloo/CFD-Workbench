using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CfdWorkbench.Analysis;

namespace CfdWorkbench.Desktop.Sweeps;

/// <summary>
/// Theme-aware native Avalonia performance curve chart for Area 4 local sweeps (ANA-16, RES-04, UI-17).
/// Draws non-bridged segments only (zero line across failed/pruned/pending gaps), distinct stroke dash +
/// marker shape + direct end label per series (WCAG 1.4.1), explicit gap × markers, and pointer/keyboard
/// linked case selection.
/// </summary>
public sealed class PerformanceCurveChart : Control
{
    private static readonly double[][] DashPatterns =
    [
        [],
        [6, 3],
        [2, 2],
        [8, 3, 2, 3]
    ];

    // R2-16: High-contrast Light-theme stops (all >= 4.5:1 on white SurfaceBrush #fbfcfb; never Batlow3/Batlow4 on white).
    private static readonly string[] LightSeriesKeys =
    [
        "PrimaryBrush",
        "Batlow0Brush",
        "Batlow1Brush",
        "WarningBrush",
        "DangerBrush",
        "InkBrush"
    ];

    private static readonly string[] DarkAndHcSeriesKeys =
    [
        "PrimaryBrush",
        "WarningBrush",
        "DangerBrush",
        "InkBrush"
    ];

    private readonly List<(Point Pos, int CaseIndex)> hitTargets = [];

    public PerformanceCurveChart()
    {
        Focusable = true;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public event Action<int>? CaseSelected;

    public SweepChartData? ChartData { get; private set; }
    public int SelectedCaseIndex { get; private set; } = -1;

    /// <summary>Observable counts for headless/native tests (non-bridged segment and gap verification).</summary>
    public int RenderedSegmentCount { get; private set; }
    public int RenderedGapCount { get; private set; }
    public IReadOnlyList<(string Label, double Y)> LastEndLabelPositions { get; private set; } = [];

    public string ResolveSeriesBrushKey(int idx)
    {
        int safeIdx = Math.Abs(idx);
        if (ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark || ActualThemeVariant == NativeReviewThemes.HighContrast)
            return DarkAndHcSeriesKeys[safeIdx % DarkAndHcSeriesKeys.Length];
        return LightSeriesKeys[safeIdx % LightSeriesKeys.Length];
    }

    /// <summary>
    /// Greedy vertical Y-collision separation for direct curve end labels (R2-16): guarantees at least
    /// <paramref name="minGap"/> pixels between consecutive labels while staying within [<paramref name="minY"/>, <paramref name="maxY"/>].
    /// </summary>
    public static IReadOnlyList<double> SeparateEndLabelY(IReadOnlyList<double> rawYs, double minGap, double minY, double maxY)
    {
        int n = rawYs.Count;
        if (n == 0) return [];
        if (n == 1) return [Math.Clamp(rawYs[0], minY, maxY)];

        double effectiveGap = Math.Max(0.0, minGap);
        double available = Math.Max(0.0, maxY - minY);
        if (effectiveGap * (n - 1) > available && n > 1)
            effectiveGap = available / (n - 1);

        var order = Enumerable.Range(0, n)
            .OrderBy(i => rawYs[i])
            .ThenBy(i => i)
            .ToArray();

        var placed = new double[n];
        for (int k = 0; k < n; k++)
        {
            double target = Math.Clamp(rawYs[order[k]], minY, maxY);
            placed[k] = k == 0 ? target : Math.Max(target, placed[k - 1] + effectiveGap);
        }

        if (placed[n - 1] > maxY)
        {
            placed[n - 1] = maxY;
            for (int k = n - 2; k >= 0; k--)
                placed[k] = Math.Min(placed[k], placed[k + 1] - effectiveGap);
        }

        if (placed[0] < minY)
        {
            placed[0] = minY;
            for (int k = 1; k < n; k++)
                placed[k] = Math.Max(placed[k], placed[k - 1] + effectiveGap);
        }

        var result = new double[n];
        for (int k = 0; k < n; k++)
            result[order[k]] = placed[k];
        return result;
    }

    public void Update(SweepChartData? data, int selectedCaseIndex)
    {
        ChartData = data;
        SelectedCaseIndex = selectedCaseIndex;
        AutomationProperties.SetName(this, data is null ? "Performance curve chart (empty)" : $"{data.Title} vs {data.XAxisLabel}");
        Recount();
        InvalidateVisual();
    }

    private void Recount()
    {
        if (ChartData is null || ChartData.UnavailableReason is not null)
        {
            RenderedSegmentCount = 0;
            RenderedGapCount = ChartData?.Series.Sum(s => s.Gaps.Count) ?? 0;
            return;
        }
        RenderedSegmentCount = ChartData.Series.Sum(s => s.PrimarySegments.Count);
        RenderedGapCount = ChartData.Series.Sum(s => s.Gaps.Count);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var pos = e.GetPosition(this);
        int bestCase = -1;
        double bestDist = 18.0;
        foreach (var (pt, idx) in hitTargets)
        {
            double d = double.Hypot(pt.X - pos.X, pt.Y - pos.Y);
            if (d < bestDist) { bestDist = d; bestCase = idx; }
        }
        if (bestCase >= 0)
        {
            CaseSelected?.Invoke(bestCase);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (ChartData is null || ChartData.TableRows.Count == 0) return;
        int count = ChartData.TableRows.Count;
        if (e.Key is Key.Right or Key.Down)
        {
            int next = SelectedCaseIndex < 0 ? 0 : (SelectedCaseIndex + 1) % count;
            CaseSelected?.Invoke(next);
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Up)
        {
            int prev = SelectedCaseIndex <= 0 ? count - 1 : SelectedCaseIndex - 1;
            CaseSelected?.Invoke(prev);
            e.Handled = true;
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        hitTargets.Clear();
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 40 || h < 40) return;

        var surface = Brush("SurfaceBrush", Brushes.White);
        var ink = Brush("InkBrush", Brushes.Black);
        var muted = Brush("MutedBrush", Brushes.Gray);
        var line = Brush("LineBrush", Brushes.LightGray);
        var danger = Brush("DangerBrush", Brushes.Red);
        var focus = Brush("FocusRingBrush", Brush("PrimaryBrush", Brushes.Teal));

        context.FillRectangle(surface, new Rect(0, 0, w, h));
        context.DrawRectangle(null, new Pen(line, 1), new Rect(0.5, 0.5, w - 1, h - 1));

        if (ChartData is null)
        {
            DrawCenteredText(context, "No sweep results to plot.", ink, w, h);
            return;
        }

        // Title & subtitle
        double tickSize = CanvasTypography.ResolveFontSize(this);
        DrawText(context, ChartData.Title, Math.Max(13, tickSize + 2), FontWeight.SemiBold, ink, new Point(12, 8));
        DrawText(context, ChartData.Subtitle, tickSize, FontWeight.Normal, muted, new Point(12, 26));

        if (ChartData.UnavailableReason is not null)
        {
            DrawCenteredText(context, ChartData.UnavailableReason, muted, w, h);
            return;
        }

        bool hasSecondaryAxis = ChartData.Series.Any(s => s.UseSecondaryYAxis) &&
                                !string.IsNullOrWhiteSpace(ChartData.SecondaryYAxisLabel);
        double left = 62;
        double right = hasSecondaryAxis
            ? Math.Max(left + 60, w - 132)
            : Math.Max(left + 40, w - 88);
        double top = 56, bottom = Math.Max(top + 40, h - 38);
        var plot = new Rect(left, top, right - left, bottom - top);

        // Compute bounds over all valid points & gaps (separating primary vs secondary Y-axis scales when dual-axis is active)
        var allX = new List<double>();
        var leftY = new List<double>();
        var rightY = new List<double>();
        foreach (var s in ChartData.Series)
        {
            var targetY = hasSecondaryAxis && s.UseSecondaryYAxis ? rightY : leftY;
            foreach (var seg in s.PrimarySegments) foreach (var p in seg.Points) { allX.Add(p.X); targetY.Add(p.Y); }
            foreach (var seg in s.BandUpperSegments) foreach (var p in seg.Points) { allX.Add(p.X); targetY.Add(p.Y); }
            foreach (var seg in s.SecondarySegments) foreach (var p in seg.Points) { allX.Add(p.X); targetY.Add(p.Y); }
            foreach (var g in s.Gaps) allX.Add(g.X);
        }

        if (allX.Count == 0 || (leftY.Count == 0 && rightY.Count == 0))
        {
            DrawCenteredText(context, "No completed cases available for this curve.", muted, w, h);
            return;
        }

        if (leftY.Count == 0) leftY.AddRange(rightY);
        if (hasSecondaryAxis && rightY.Count == 0) rightY.AddRange(leftY);

        double xMin = allX.Min(), xMax = allX.Max();
        if (Math.Abs(xMax - xMin) < 1e-9) { xMin -= 1; xMax += 1; }

        double yMinLeft = leftY.Min(), yMaxLeft = leftY.Max();
        double yPadLeft = Math.Max(0.02, (yMaxLeft - yMinLeft) * 0.12);
        yMinLeft -= yPadLeft;
        yMaxLeft += yPadLeft;

        double yMinRight = hasSecondaryAxis ? rightY.Min() : yMinLeft;
        double yMaxRight = hasSecondaryAxis ? rightY.Max() : yMaxLeft;
        if (hasSecondaryAxis)
        {
            double yPadRight = Math.Max(0.02, (yMaxRight - yMinRight) * 0.12);
            yMinRight -= yPadRight;
            yMaxRight += yPadRight;
        }

        double MapX(double x) => plot.Left + (x - xMin) / (xMax - xMin) * plot.Width;
        double MapYLeft(double y) => plot.Bottom - (y - yMinLeft) / (yMaxLeft - yMinLeft) * plot.Height;
        double MapYRight(double y) => plot.Bottom - (y - yMinRight) / (yMaxRight - yMinRight) * plot.Height;

        // Render Y-axis unit titles above the vertical axes
        if (!string.IsNullOrWhiteSpace(ChartData.YAxisLabel))
            DrawText(context, ChartData.YAxisLabel, tickSize, FontWeight.SemiBold, ink, new Point(6, plot.Top - tickSize - 4));
        if (hasSecondaryAxis && !string.IsNullOrWhiteSpace(ChartData.SecondaryYAxisLabel))
            DrawText(context, ChartData.SecondaryYAxisLabel!, tickSize, FontWeight.SemiBold, SeriesBrush(1, ink), new Point(plot.Right + 6, plot.Top - tickSize - 4));

        // Grid and axes
        var gridPen = new Pen(line, 1);
        for (int t = 0; t <= 4; t++)
        {
            double frac = t / 4.0;
            double gy = plot.Bottom - frac * plot.Height;
            context.DrawLine(gridPen, new Point(plot.Left, gy), new Point(plot.Right, gy));
            double yValLeft = yMinLeft + frac * (yMaxLeft - yMinLeft);
            DrawText(context, yValLeft.ToString("0.###", CultureInfo.InvariantCulture), tickSize, FontWeight.Normal, muted, new Point(6, gy - 6));

            if (hasSecondaryAxis)
            {
                double yValRight = yMinRight + frac * (yMaxRight - yMinRight);
                DrawText(context, yValRight.ToString("0.##", CultureInfo.InvariantCulture), tickSize, FontWeight.Normal, muted, new Point(plot.Right + 6, gy - 6));
            }

            double gx = plot.Left + frac * plot.Width;
            double xVal = xMin + frac * (xMax - xMin);
            DrawText(context, xVal.ToString("0.##", CultureInfo.InvariantCulture), tickSize, FontWeight.Normal, muted, new Point(gx - 12, plot.Bottom + 4));
        }

        var axisPen = new Pen(ink, 1);
        context.DrawLine(axisPen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
        if (hasSecondaryAxis)
            context.DrawLine(axisPen, new Point(plot.Right, plot.Top), new Point(plot.Right, plot.Bottom));
        context.DrawLine(axisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));
        DrawText(context, ChartData.XAxisLabel, tickSize, FontWeight.SemiBold, ink, new Point(plot.Left + plot.Width / 2 - 28, h - 18));

        // Plot each series: strictly intra-segment lines only (NEVER bridge across gaps!).
        var pendingLabels = new List<(string Label, IBrush Brush, double AnchorY)>();
        foreach (var s in ChartData.Series)
        {
            Func<double, double> mapY = hasSecondaryAxis && s.UseSecondaryYAxis ? MapYRight : MapYLeft;
            var seriesBrush = SeriesBrush(s.StrokePatternIndex, ink);
            double[] dash = DashPatterns[s.StrokePatternIndex % DashPatterns.Length];
            var pen = dash.Length == 0 ? new Pen(seriesBrush, 2) : new Pen(seriesBrush, 2, new DashStyle(dash, 0));
            var bandPen = new Pen(seriesBrush, 1.25, new DashStyle([3, 3], 0));
            var secondaryPen = new Pen(muted, 1.25, new DashStyle([4, 2], 0));

            Point? lastPoint = null;
            foreach (var seg in s.PrimarySegments)
            {
                for (int i = 0; i < seg.Points.Count; i++)
                {
                    var p = seg.Points[i];
                    var pt = new Point(MapX(p.X), mapY(p.Y));
                    if (i > 0)
                    {
                        var prev = seg.Points[i - 1];
                        context.DrawLine(pen, new Point(MapX(prev.X), mapY(prev.Y)), pt);
                    }
                    DrawMarker(context, pt, s.StrokePatternIndex, seriesBrush, p.CaseIndex == SelectedCaseIndex ? focus : null);
                    hitTargets.Add((pt, p.CaseIndex));
                    lastPoint = pt;
                }
            }

            foreach (var seg in s.BandUpperSegments)
            {
                for (int i = 1; i < seg.Points.Count; i++)
                    context.DrawLine(bandPen, new Point(MapX(seg.Points[i - 1].X), mapY(seg.Points[i - 1].Y)),
                        new Point(MapX(seg.Points[i].X), mapY(seg.Points[i].Y)));
            }

            foreach (var seg in s.SecondarySegments)
            {
                for (int i = 1; i < seg.Points.Count; i++)
                    context.DrawLine(secondaryPen, new Point(MapX(seg.Points[i - 1].X), mapY(seg.Points[i - 1].Y)),
                        new Point(MapX(seg.Points[i].X), mapY(seg.Points[i].Y)));
            }

            if (lastPoint is { } lp)
                pendingLabels.Add((s.Label, seriesBrush, lp.Y));

            // Explicit gap × markers on x-axis
            var gapPen = new Pen(danger, 2);
            foreach (var gap in s.Gaps)
            {
                var gp = new Point(MapX(gap.X), plot.Bottom - 8);
                context.DrawLine(gapPen, new Point(gp.X - 4, gp.Y - 4), new Point(gp.X + 4, gp.Y + 4));
                context.DrawLine(gapPen, new Point(gp.X + 4, gp.Y - 4), new Point(gp.X - 4, gp.Y + 4));
                if (gap.CaseIndex == SelectedCaseIndex)
                    context.DrawEllipse(null, new Pen(focus, 2), gp, 8, 8);
                hitTargets.Add((gp, gap.CaseIndex));
            }
        }

        // Direct end labels with greedy vertical Y-collision separation (never colour alone; never overlapping text).
        double minLabelGap = Math.Max(14.0, tickSize + 3.0);
        var separatedYs = SeparateEndLabelY(
            pendingLabels.Select(l => l.AnchorY).ToArray(),
            minLabelGap,
            plot.Top + 6.0,
            plot.Bottom - 6.0);
        double labelOffset = hasSecondaryAxis ? 46.0 : 5.0;
        var labelX = Math.Min(plot.Right + labelOffset, Math.Max(plot.Left + 8, w - 84));
        var recordedPositions = new List<(string Label, double Y)>(pendingLabels.Count);
        for (int i = 0; i < pendingLabels.Count; i++)
        {
            var (label, brush, anchorY) = pendingLabels[i];
            double y = separatedYs[i];
            if (!hasSecondaryAxis && Math.Abs(y - anchorY) > 2.0)
                context.DrawLine(new Pen(brush, 1), new Point(plot.Right, anchorY), new Point(labelX - 2, y));
            DrawText(context, label, tickSize, FontWeight.SemiBold, brush, new Point(labelX, y - tickSize * 0.55));
            recordedPositions.Add((label, y));
        }
        LastEndLabelPositions = recordedPositions;
    }

    private static void DrawMarker(DrawingContext context, Point center, int patternIndex, IBrush fill, IBrush? selectionRing)
    {
        const double r = 4.0;
        switch (patternIndex % 4)
        {
            case 0:
                context.DrawEllipse(fill, null, center, r, r);
                break;
            case 1:
                context.DrawRectangle(fill, null, new Rect(center.X - r, center.Y - r, 2 * r, 2 * r));
                break;
            case 2:
                var diamond = new StreamGeometry();
                using (var g = diamond.Open())
                {
                    g.BeginFigure(new Point(center.X, center.Y - r), true);
                    g.LineTo(new Point(center.X + r, center.Y));
                    g.LineTo(new Point(center.X, center.Y + r));
                    g.LineTo(new Point(center.X - r, center.Y));
                    g.EndFigure(true);
                }
                context.DrawGeometry(fill, null, diamond);
                break;
            default:
                var tri = new StreamGeometry();
                using (var g = tri.Open())
                {
                    g.BeginFigure(new Point(center.X, center.Y - r), true);
                    g.LineTo(new Point(center.X + r, center.Y + r));
                    g.LineTo(new Point(center.X - r, center.Y + r));
                    g.EndFigure(true);
                }
                context.DrawGeometry(fill, null, tri);
                break;
        }
        if (selectionRing is not null)
            context.DrawEllipse(null, new Pen(selectionRing, 2), center, r + 3.5, r + 3.5);
    }

    private IBrush SeriesBrush(int idx, IBrush fallback) =>
        Brush(ResolveSeriesBrushKey(idx), fallback);

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var val) && val is IBrush b ? b : fallback;

    private void DrawCenteredText(DrawingContext ctx, string text, IBrush brush, double w, double h)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            CanvasTypography.ResolveTypeface(this), Math.Max(12, CanvasTypography.ResolveFontSize(this)), brush);
        ctx.DrawText(ft, new Point(Math.Max(12, (w - ft.Width) / 2), Math.Max(48, (h - ft.Height) / 2)));
    }

    private void DrawText(DrawingContext ctx, string text, double size, FontWeight weight, IBrush brush, Point at)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            CanvasTypography.ResolveTypeface(this, weight), Math.Max(CanvasTypography.MinimumFontSize, size), brush);
        ctx.DrawText(ft, at);
    }
}
