using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CfdWorkbench.Analysis.Optimization;

namespace CfdWorkbench.Desktop.Sweeps;

/// <summary>
/// RES-05 parallel coordinates chart carrying every free variable and operating-point metric.
/// Theme-aware via Styles.axaml brushes and CanvasTypography (zero raw colors/fonts).
/// </summary>
public sealed class ParallelCoordsChart : Control
{
    public ParallelCoordsChart()
    {
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public ParallelCoordsProjection? Projection { get; private set; }
    public int SelectedEvaluationIndex { get; private set; } = -1;
    public int RenderedAxisCount { get; private set; }
    public int RenderedRowCount { get; private set; }

    public void Update(ParallelCoordsProjection? projection, int selectedEvalIndex = -1)
    {
        Projection = projection;
        SelectedEvaluationIndex = selectedEvalIndex;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        RenderedAxisCount = 0;
        RenderedRowCount = 0;

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 40 || h < 40) return;

        IBrush surface = Brush("SurfaceBrush", Brushes.White);
        IBrush ink = Brush("InkBrush", Brushes.Black);
        IBrush muted = Brush("MutedBrush", Brushes.Gray);
        IBrush line = Brush("LineBrush", Brushes.LightGray);
        IBrush primary = Brush("PrimaryBrush", Brushes.Teal);
        IBrush warning = Brush("WarningBrush", Brushes.DarkOrange);

        context.DrawRectangle(surface, new Pen(line, 1), new Rect(0, 0, w, h));

        if (Projection is null || Projection.Axes.Count < 2 || Projection.Rows.Count == 0)
        {
            DrawText(context, OptimizationCopy.NoCandidatesText, 12, FontWeight.Normal, muted, new Point(16, Math.Max(16, h / 2 - 10)));
            return;
        }

        double left = 40, right = w - 40, top = 34, bottom = h - 34;
        if (right <= left + 20 || bottom <= top + 20) return;

        int axes = Projection.Axes.Count;
        RenderedAxisCount = axes;
        var axisX = new double[axes];
        for (int a = 0; a < axes; a++)
        {
            axisX[a] = left + (right - left) * a / (axes - 1);
            context.DrawLine(new Pen(line, 1.5), new Point(axisX[a], top), new Point(axisX[a], bottom));
            var ax = Projection.Axes[a];
            DrawText(context, ax.Label, 11, FontWeight.SemiBold, ink, new Point(axisX[a] - 24, 6));
            DrawText(context, ax.Max.ToString("G3", CultureInfo.InvariantCulture), 11, FontWeight.Normal, muted, new Point(axisX[a] - 18, top - 14));
            DrawText(context, ax.Min.ToString("G3", CultureInfo.InvariantCulture), 11, FontWeight.Normal, muted, new Point(axisX[a] - 18, bottom + 4));
        }

        // Draw non-selected rows first, then Pareto/baseline, then selected on top.
        var ordered = Projection.Rows
            .OrderBy(r => r.EvaluationIndex == SelectedEvaluationIndex ? 2 : (r.IsPareto || r.IsBaseline ? 1 : 0))
            .ToArray();

        foreach (var row in ordered)
        {
            RenderedRowCount++;
            Pen pen = row.EvaluationIndex == SelectedEvaluationIndex
                ? new Pen(ink, 2.5)
                : row.IsBaseline
                    ? new Pen(warning, 2.0, DashStyle.Dash)
                    : row.IsPareto
                        ? new Pen(primary, 1.8)
                        : new Pen(muted, 0.9);

            Point? prev = null;
            for (int a = 0; a < axes && a < row.Normalized.Count; a++)
            {
                if (row.Normalized[a] is not double norm)
                {
                    prev = null;
                    continue;
                }
                double y = bottom - Math.Clamp(norm, 0.0, 1.0) * (bottom - top);
                var pt = new Point(axisX[a], y);
                if (prev is { } p0) context.DrawLine(pen, p0, pt);
                prev = pt;
            }
        }
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var val) && val is IBrush b ? b : fallback;

    private void DrawText(DrawingContext ctx, string text, double size, FontWeight weight, IBrush brush, Point at)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            CanvasTypography.ResolveTypeface(this, weight), Math.Max(CanvasTypography.MinimumFontSize, size), brush);
        ctx.DrawText(ft, at);
    }
}
