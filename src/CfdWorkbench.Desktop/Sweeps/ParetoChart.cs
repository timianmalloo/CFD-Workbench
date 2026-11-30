using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CfdWorkbench.Analysis.Optimization;

namespace CfdWorkbench.Desktop.Sweeps;

/// <summary>
/// RES-05 two-objective Pareto frontier chart (Σ w_k D_k/D_k(x0) vs -V_cav,min) for Area 4 Optimization.
/// Strictly theme-aware using Styles.axaml brushes and CanvasTypography (zero raw colors/fonts).
/// </summary>
public sealed class ParetoChart : Control
{
    private readonly List<(Point Pos, int EvalIndex)> hitTargets = [];

    public ParetoChart()
    {
        Focusable = true;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public event Action<int>? EvaluationSelected;

    public ParetoProjection? Projection { get; private set; }
    public int SelectedEvaluationIndex { get; private set; } = -1;
    public int RenderedPointCount { get; private set; }
    public int RenderedFrontierCount { get; private set; }

    public void Update(ParetoProjection? projection, int selectedEvalIndex = -1)
    {
        Projection = projection;
        SelectedEvaluationIndex = selectedEvalIndex;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point pos = e.GetPosition(this);
        int nearest = -1;
        double bestDist = 18.0;
        foreach (var (pt, idx) in hitTargets)
        {
            double dx = pt.X - pos.X;
            double dy = pt.Y - pos.Y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d < bestDist)
            {
                bestDist = d;
                nearest = idx;
            }
        }
        if (nearest >= 0)
        {
            SelectedEvaluationIndex = nearest;
            EvaluationSelected?.Invoke(nearest);
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        hitTargets.Clear();
        RenderedPointCount = 0;
        RenderedFrontierCount = 0;

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 40 || h < 40) return;

        IBrush surface = Brush("SurfaceBrush", Brushes.White);
        IBrush ink = Brush("InkBrush", Brushes.Black);
        IBrush muted = Brush("MutedBrush", Brushes.Gray);
        IBrush line = Brush("LineBrush", Brushes.LightGray);
        IBrush primary = Brush("PrimaryBrush", Brushes.Teal);
        IBrush warning = Brush("WarningBrush", Brushes.DarkOrange);
        IBrush selection = Brush("FocusRingBrush", primary);

        context.DrawRectangle(surface, new Pen(line, 1), new Rect(0, 0, w, h));

        if (Projection is null || Projection.Points.Count == 0)
        {
            DrawText(context, OptimizationCopy.NoCandidatesText, 12, FontWeight.Normal, muted, new Point(16, Math.Max(16, h / 2 - 10)));
            return;
        }

        double left = 64, right = w - 24, top = 28, bottom = h - 42;
        if (right <= left + 20 || bottom <= top + 20) return;

        double minX = Projection.Points.Min(p => p.ObjectiveX);
        double maxX = Projection.Points.Max(p => p.ObjectiveX);
        if (Math.Abs(maxX - minX) < 1e-9) { minX -= 0.05; maxX += 0.05; }
        else { double pad = (maxX - minX) * 0.1; minX -= pad; maxX += pad; }

        double minY = Projection.Points.Min(p => p.NegCriticalSpeedY);
        double maxY = Projection.Points.Max(p => p.NegCriticalSpeedY);
        if (Math.Abs(maxY - minY) < 1e-9) { minY -= 1.0; maxY += 1.0; }
        else { double pad = (maxY - minY) * 0.1; minY -= pad; maxY += pad; }

        Point Map(double x, double y) => new(
            left + (x - minX) / (maxX - minX) * (right - left),
            bottom - (y - minY) / (maxY - minY) * (bottom - top));

        // Gridlines & axes.
        var gridPen = new Pen(line, 1);
        for (int g = 0; g <= 4; g++)
        {
            double gy = top + (bottom - top) * g / 4.0;
            context.DrawLine(gridPen, new Point(left, gy), new Point(right, gy));
            double yVal = maxY - (maxY - minY) * g / 4.0;
            DrawText(context, yVal.ToString("0.##", CultureInfo.InvariantCulture), 11, FontWeight.Normal, muted, new Point(6, gy - 7));

            double gx = left + (right - left) * g / 4.0;
            context.DrawLine(gridPen, new Point(gx, top), new Point(gx, bottom));
            double xVal = minX + (maxX - minX) * g / 4.0;
            DrawText(context, xVal.ToString("0.###", CultureInfo.InvariantCulture), 11, FontWeight.Normal, muted, new Point(gx - 16, bottom + 4));
        }

        // Axis labels.
        DrawText(context, Projection.XAxisLabel, 11, FontWeight.SemiBold, ink, new Point(left, bottom + 20));
        DrawText(context, Projection.YAxisLabel, 11, FontWeight.SemiBold, ink, new Point(left, 6));

        // Pareto frontier polyline.
        if (Projection.Frontier.Count >= 2)
        {
            var frontierPen = new Pen(primary, 2.0);
            for (int i = 0; i + 1 < Projection.Frontier.Count; i++)
            {
                var p0 = Map(Projection.Frontier[i].ObjectiveX, Projection.Frontier[i].NegCriticalSpeedY);
                var p1 = Map(Projection.Frontier[i + 1].ObjectiveX, Projection.Frontier[i + 1].NegCriticalSpeedY);
                context.DrawLine(frontierPen, p0, p1);
            }
        }
        RenderedFrontierCount = Projection.Frontier.Count;

        // Points: feasible (muted), baseline (warning diamond), Pareto (primary filled circle).
        foreach (var pt in Projection.Points)
        {
            var pos = Map(pt.ObjectiveX, pt.NegCriticalSpeedY);
            hitTargets.Add((pos, pt.EvaluationIndex));
            RenderedPointCount++;

            if (pt.IsBaseline)
            {
                var diamond = new StreamGeometry();
                using (var g = diamond.Open())
                {
                    g.BeginFigure(new Point(pos.X, pos.Y - 6), true);
                    g.LineTo(new Point(pos.X + 6, pos.Y));
                    g.LineTo(new Point(pos.X, pos.Y + 6));
                    g.LineTo(new Point(pos.X - 6, pos.Y));
                    g.EndFigure(true);
                }
                context.DrawGeometry(warning, new Pen(ink, 1), diamond);
            }
            else if (pt.IsPareto)
            {
                context.DrawEllipse(primary, new Pen(ink, 1), pos, 5.5, 5.5);
            }
            else
            {
                context.DrawEllipse(muted, null, pos, 3.5, 3.5);
            }

            if (pt.EvaluationIndex == SelectedEvaluationIndex)
            {
                context.DrawEllipse(null, new Pen(selection, 2.0), pos, 9.0, 9.0);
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
