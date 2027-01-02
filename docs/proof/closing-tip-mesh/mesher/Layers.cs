/// <summary>
/// The wall layers: fronts marched along the normals of the front before. Where neighbouring cells across the rim differ by more than
/// <see cref="Ratio"/>, a node slides along the front toward the larger one, by at most <see cref="Lean"/> times the step.
/// </summary>
static class Layers
{
    const double Ratio = 1.25;
    const int Passes = 6;

    public static V[][] March(Surface s, double h1, double growth, double stack, double lean)
    {
        int nodes = s.P.Length;
        int levels = (int)Math.Ceiling(Math.Log(1 + stack * (growth - 1) / h1) / Math.Log(growth));
        var around = new List<(int Quad, int Corner)>[nodes];
        for (int k = 0; k < nodes; k++) around[k] = [];
        for (int q = 0; q < s.Quads.Length; q++) for (int e = 0; e < 4; e++) around[s.Quads[q][e]].Add((q, e));
        var beside = new HashSet<int>[nodes];
        for (int k = 0; k < nodes; k++) beside[k] = [];
        foreach (int[] q in s.Quads) for (int e = 0; e < 4; e++) { beside[q[e]].Add(q[(e + 1) % 4]); beside[q[(e + 1) % 4]].Add(q[e]); }
        var fronts = new V[levels + 1][];
        fronts[0] = s.P;
        double h = h1, height = 0;
        for (int w = 1; w <= levels; w++, height += h, h *= growth)
        {
            var from = fronts[w - 1];
            var to = new V[nodes];
            var step = new V[nodes];
            Parallel.For(0, nodes, k => step[k] = Normal(s, from, around, k));
            // Directions are averaged with a neighbour's where that neighbour is nearer than the front is high: a front keeps no detail
            // smaller than its height.
            for (int pass = 0; pass < Passes; pass++)
            {
                var old = (V[])step.Clone();
                Parallel.For(0, nodes, k =>
                {
                    V sum = old[k];
                    double all = 1;
                    foreach (int b in beside[k])
                    {
                        double near = Math.Min(1, height / (from[b] - from[k]).Length), g = 0.25 * near * near;
                        sum += g * old[b]; all += g;
                    }
                    step[k] = 1 / all * sum;
                    if (s.Root[k]) step[k] = step[k] with { Y = 0 };
                });
            }
            Parallel.For(0, nodes, k => to[k] = from[k] + h * step[k]);
            Slide(s, from, to, lean * h);
            fronts[w] = to;
        }
        return fronts;
    }

    /// <summary>The node's normal, long enough that the step is a full height over each face beside it (at most 1.6 times it).</summary>
    public static V Normal(Surface s, V[] p, List<(int Quad, int Corner)>[] around, int k)
    {
        var sum = new V(0, 0, 0);
        var units = new V[around[k].Count];
        for (int a = 0; a < units.Length; a++)
        {
            var (q, e) = around[k][a];
            int[] f = s.Quads[q];
            V u = (p[f[(e + 1) % 4]] - p[k]).Unit(), v = (p[f[(e + 3) % 4]] - p[k]).Unit(), x = u.Cross(v);
            units[a] = x.Unit();
            sum += Math.Atan2(x.Length, u.Dot(v)) * units[a];
        }
        if (s.Root[k]) sum = sum with { Y = 0 };
        V n = sum.Unit();
        double least = 1;
        foreach (V u in units) least = Math.Min(least, n.Dot(u));
        return 1 / Math.Max(least, 1 / 1.6) * n;
    }

    static void Slide(Surface s, V[] from, V[] to, double most)
    {
        if (most <= 0) return;
        Parallel.For(0, s.I + 1, i =>
        {
            int n = s.N;
            var line = new V[n + 1];
            for (int k = 0; k <= n; k++) line[k] = to[s.Band(i, k)];
            var start = (V[])line.Clone();
            for (int pass = 0; pass < 30; pass++)
            {
                var next = (V[])line.Clone();
                for (int k = 1; k < n; k++)
                {
                    V back = line[k] - line[k - 1], ahead = line[k + 1] - line[k];
                    double a = back.Length, b = ahead.Length;
                    double move = b > Ratio * a ? 0.2 * (b - Ratio * a) : a > Ratio * b ? -0.2 * (a - Ratio * b) : 0;
                    next[k] = line[k] + move * (move > 0 ? ahead : back).Unit();
                }
                for (int k = 1; k < n; k++)
                {
                    V slid = next[k] - start[k];
                    if (slid.Length > most) next[k] = start[k] + most / slid.Length * slid;
                }
                line = next;
            }
            for (int k = 1; k < n; k++) to[s.Band(i, k)] = i == 0 || i == s.I ? line[k] with { Y = 0 } : line[k];
        });
    }
}
