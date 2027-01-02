namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The wall layers of the closing-tip mesher: fronts marched along the normals of the front before. Where neighbouring cells across the rim differ
/// by more than <see cref="Ratio"/>, a node slides along the front toward the larger one, by at most <see cref="Lean"/> times the step.
/// </summary>
internal static class ClosingTipLayers
{
    private const double Growth = 1.18, Stack = 3, Lean = 0.5, Ratio = 1.25;
    private const int SmoothingPasses = 6, SlidingPasses = 30;

    /// <summary>How many layers a first cell of this height (mm) gives, as it is asked: it may be more than a mesh can hold, and none when the cell is too thick.</summary>
    public static double Levels(double firstCell) => Math.Ceiling(Math.Log(1 + Stack * (Growth - 1) / firstCell) / Math.Log(Growth));

    /// <summary>The fronts from the wall out; the first is the wall itself. <paramref name="firstCell"/>: the height of the first cell (mm).</summary>
    public static MeshVector[][] March(ClosingTipSurface surface, double firstCell, ClosingTipWork work)
    {
        int nodes = surface.Points.Length, levels = (int)Levels(firstCell);
        var around = new List<(int Quad, int Corner)>[nodes];
        for (int k = 0; k < nodes; k++) around[k] = new(4);
        for (int q = 0; q < surface.Quads.Length; q++)
            for (int e = 0; e < 4; e++) around[surface.Quads[q][e]].Add((q, e));
        var beside = ClosingTipSurface.Neighbours(surface.Quads, nodes);
        var fronts = new MeshVector[levels + 1][];
        fronts[0] = surface.Points;
        double step = firstCell, height = 0;
        for (int level = 1; level <= levels; level++, height += step, step *= Growth)
        {
            work.Look();
            var from = fronts[level - 1];
            var directions = new MeshVector[nodes];
            work.Each(nodes, k => directions[k] = Normal(surface, from, around[k], k));
            for (int pass = 0; pass < SmoothingPasses; pass++) directions = Smoothed(surface, from, directions, beside, height, work);
            var to = new MeshVector[nodes];
            for (int k = 0; k < nodes; k++) to[k] = from[k] + step * directions[k];
            Slide(surface, to, Lean * step, work);
            fronts[level] = to;
        }
        return fronts;
    }

    /// <summary>
    /// Directions averaged with a neighbour's where that neighbour is nearer than the front is high: a front keeps no detail smaller than its height.
    /// </summary>
    private static MeshVector[] Smoothed(ClosingTipSurface surface, MeshVector[] front, MeshVector[] directions, List<int>[] beside, double height, ClosingTipWork work)
    {
        var smoothed = new MeshVector[directions.Length];
        work.Each(directions.Length, k =>
        {
            MeshVector sum = directions[k];
            double all = 1;
            foreach (int b in beside[k])
            {
                double near = Math.Min(1, height / (front[b] - front[k]).Length), weight = 0.25 * near * near;
                sum += weight * directions[b];
                all += weight;
            }
            MeshVector mean = 1 / all * sum;
            smoothed[k] = surface.Root[k] ? mean with { Y = 0 } : mean;
        });
        return smoothed;
    }

    /// <summary>The node's normal, long enough that the step is a full height over each face beside it (at most 1.6 times it).</summary>
    private static MeshVector Normal(ClosingTipSurface surface, MeshVector[] front, List<(int Quad, int Corner)> around, int k)
    {
        MeshVector sum = default;
        Span<MeshVector> units = stackalloc MeshVector[around.Count];
        for (int a = 0; a < units.Length; a++)
        {
            var (q, e) = around[a];
            int[] face = surface.Quads[q];
            MeshVector u = (front[face[(e + 1) % 4]] - front[k]).Unit(), v = (front[face[(e + 3) % 4]] - front[k]).Unit(), across = u.Cross(v);
            units[a] = across.Unit();
            sum += Math.Atan2(across.Length, u.Dot(v)) * units[a];
        }
        if (surface.Root[k]) sum = sum with { Y = 0 };
        MeshVector normal = sum.Unit();
        double least = 1;
        foreach (MeshVector u in units) least = Math.Min(least, normal.Dot(u));
        return 1 / Math.Max(least, 1 / 1.6) * normal;
    }

    private static void Slide(ClosingTipSurface surface, MeshVector[] front, double most, ClosingTipWork work) =>
        work.Each(surface.Cuts + 1, i =>
        {
            const int N = ClosingTipSurface.AcrossRim;
            var line = new MeshVector[N + 1];
            for (int k = 0; k <= N; k++) line[k] = front[surface.Band(i, k)];
            var start = (MeshVector[])line.Clone();
            for (int pass = 0; pass < SlidingPasses; pass++)
            {
                var next = (MeshVector[])line.Clone();
                for (int k = 1; k < N; k++)
                {
                    MeshVector back = line[k] - line[k - 1], ahead = line[k + 1] - line[k];
                    double a = back.Length, b = ahead.Length;
                    double move = b > Ratio * a ? 0.2 * (b - Ratio * a) : a > Ratio * b ? -0.2 * (a - Ratio * b) : 0;
                    next[k] = line[k] + move * (move > 0 ? ahead : back).Unit();
                }
                for (int k = 1; k < N; k++)
                {
                    MeshVector slid = next[k] - start[k];
                    if (slid.Length > most) next[k] = start[k] + most / slid.Length * slid;
                }
                line = next;
            }
            for (int k = 1; k < N; k++) front[surface.Band(i, k)] = i == 0 || i == surface.Cuts ? line[k] with { Y = 0 } : line[k];
        }, ClosingTipWork.Cuts);
}
