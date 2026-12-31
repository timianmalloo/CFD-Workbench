/// <summary>The nearest point on a set of triangles, by a box tree.</summary>
sealed class Nearest
{
    readonly V[] p;
    readonly int[] tri, order;
    readonly double[] box;    // 6 per tree node
    readonly int count;

    public Nearest(V[] points, List<int> triangles)
    {
        p = points; tri = [.. triangles]; count = tri.Length / 3;
        order = [.. Enumerable.Range(0, count)];
        box = new double[6 * 4 * Math.Max(1, count / 4 + 1)];
        var centre = new V[count];
        for (int t = 0; t < count; t++) centre[t] = 1 / 3.0 * (p[tri[3 * t]] + p[tri[3 * t + 1]] + p[tri[3 * t + 2]]);
        Split(0, 0, count, centre);
    }

    const int Leaf = 8;

    void Split(int node, int from, int to, V[] centre)
    {
        var lo = new V(1e300, 1e300, 1e300); var hi = new V(-1e300, -1e300, -1e300);
        for (int k = from; k < to; k++)
            for (int e = 0; e < 3; e++)
            {
                V q = p[tri[3 * order[k] + e]];
                lo = new(Math.Min(lo.X, q.X), Math.Min(lo.Y, q.Y), Math.Min(lo.Z, q.Z));
                hi = new(Math.Max(hi.X, q.X), Math.Max(hi.Y, q.Y), Math.Max(hi.Z, q.Z));
            }
        (box[6 * node], box[6 * node + 1], box[6 * node + 2], box[6 * node + 3], box[6 * node + 4], box[6 * node + 5]) = (lo.X, lo.Y, lo.Z, hi.X, hi.Y, hi.Z);
        if (to - from <= Leaf) return;
        V d = hi - lo;
        Func<int, double> key = d.X >= d.Y && d.X >= d.Z ? t => centre[t].X : d.Y >= d.Z ? t => centre[t].Y : t => centre[t].Z;
        var keys = new double[to - from];
        for (int k = from; k < to; k++) keys[k - from] = key(order[k]);
        var part = order[from..to];
        Array.Sort(keys, part);
        part.CopyTo(order, from);
        int mid = (from + to) / 2;
        Split(2 * node + 1, from, mid, centre);
        Split(2 * node + 2, mid, to, centre);
    }

    double Outside(int node, V q)
    {
        double x = Math.Max(0, Math.Max(box[6 * node] - q.X, q.X - box[6 * node + 3]));
        double y = Math.Max(0, Math.Max(box[6 * node + 1] - q.Y, q.Y - box[6 * node + 4]));
        double z = Math.Max(0, Math.Max(box[6 * node + 2] - q.Z, q.Z - box[6 * node + 5]));
        return x * x + y * y + z * z;
    }

    public double Distance(V q)
    {
        double best = double.MaxValue;
        Walk(0, 0, count, q, ref best);
        return Math.Sqrt(best);
    }

    void Walk(int node, int from, int to, V q, ref double best)
    {
        if (Outside(node, q) >= best) return;
        if (to - from <= Leaf)
        {
            for (int k = from; k < to; k++)
            {
                int t = 3 * order[k];
                V d = q - Closest(q, p[tri[t]], p[tri[t + 1]], p[tri[t + 2]]);
                best = Math.Min(best, d.Dot(d));
            }
            return;
        }
        int mid = (from + to) / 2;
        if (Outside(2 * node + 1, q) <= Outside(2 * node + 2, q)) { Walk(2 * node + 1, from, mid, q, ref best); Walk(2 * node + 2, mid, to, q, ref best); }
        else { Walk(2 * node + 2, mid, to, q, ref best); Walk(2 * node + 1, from, mid, q, ref best); }
    }

    static V Closest(V q, V a, V b, V c)
    {
        V ab = b - a, ac = c - a, n = ab.Cross(ac);
        double nn = n.Dot(n);
        if (nn > 1e-40)
        {
            V aq = q - a;
            double v = aq.Cross(ac).Dot(n) / nn, w = ab.Cross(aq).Dot(n) / nn;
            if (v >= 0 && w >= 0 && v + w <= 1) return a + v * ab + w * ac;
        }
        V best = OnEdge(q, a, b), e = OnEdge(q, b, c), f = OnEdge(q, c, a);
        if ((q - e).Length < (q - best).Length) best = e;
        return (q - f).Length < (q - best).Length ? f : best;
    }

    static V OnEdge(V q, V a, V b)
    {
        V d = b - a; double l = d.Dot(d);
        return l > 0 ? a + Math.Clamp((q - a).Dot(d) / l, 0, 1) * d : a;
    }
}
