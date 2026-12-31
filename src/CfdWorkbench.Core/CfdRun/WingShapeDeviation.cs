namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The distance between the drawn wing, its cap included, and the wall that <see cref="StructuredWingMesh"/> makes of it (FR-200), taken both
/// ways: every wall node to the drawn surface, and dense points of the drawn surface to the faces of the wall. The gate's R5 compares area and
/// extents only, so a tip squared off by millimetres inside the wing's box passes it.
/// </summary>
public static class WingShapeDeviation
{
    public const string Nose = "nose", Surface = "surface", TrailingEdge = "trailing-edge", Cap = "cap", Inboard = "inboard";

    /// <summary>The regions a record may name; the store refuses another.</summary>
    public static readonly IReadOnlyList<string> Regions = [Nose, Surface, TrailingEdge, Cap, Inboard];

    /// <summary>
    /// What <see cref="CfdShapeDeviation.MeasureVersion"/> 1 names: the largest nearest-surface distance both ways, wall nodes to the drawn
    /// surface and 731 x 161 points a side of it (25 round the cap) to the wall's faces, in the five regions; the cap is one only where the drawing has a rounded cap. Another way to measure is another number.
    /// </summary>
    public const int MeasureVersion = 1;

    /// <summary>The mesher's id on a record: runs of two meshers are not compared.</summary>
    public const string StructuredMesher = "structured";

    /// <summary>The part of the chord at each end that is the nose and the trailing edge, and the outer part of the span that a tip change can reach.</summary>
    private const double EdgeShare = 0.05, OuterShare = 0.08;

    private readonly record struct Vec(double X, double Y, double Z)
    {
        internal static Vec Of(Point3 p) => new(p.X, p.Y, p.Z);
        public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec operator *(double s, Vec a) => new(s * a.X, s * a.Y, s * a.Z);
        internal double Dot(Vec b) => X * b.X + Y * b.Y + Z * b.Z;
        internal double Along(int axis) => axis == 0 ? X : axis == 1 ? Y : Z;
    }

    /// <summary>A surface as a net of points: rows across the span, or round the cap.</summary>
    private sealed record Net(Vec[][] Rows, double[] Eta, double[] Chord, bool IsCap);

    public static CfdShapeDeviation Measure(byte[] source, double firstLayerHeightMeters, StructuredWingMesh.Options? options = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (y, sections, adapted) = StructuredWingMesh.Wall(source, firstLayerHeightMeters, options, cancellation);
        return Between(source, y, sections, adapted, cancellation);
    }

    /// <summary>The measure for a wall given as sections at spanwise stations, closed by a flat cap at the last one.</summary>
    internal static CfdShapeDeviation Between(byte[] source, IReadOnlyList<double> wallY, IReadOnlyList<PlacedSection> wall, bool adapted, CancellationToken cancellation = default)
    {
        var (_, half) = Placement.TipOf(source);
        // Even steps over the span, and steps that shrink to the tip, where a closing outline turns within a millimetre.
        double[] etas = [.. Enumerable.Range(0, 230).Select(i => i / 250.0), .. Enumerable.Range(0, 501).Select(i => 1 - 0.08 * Math.Pow(1 - i / 500.0, 3))];
        double[] chord = [.. Enumerable.Range(0, 161).Select(i => 0.5 * (1 - Math.Cos(Math.PI * i / 160)))];
        double? capRatio = CapRatio(source);
        var drawn = Placement.PlacedSections(source, etas, chord, cancellation);
        var thickness = drawn.Select(s => Enumerable.Range(0, chord.Length).Max(i => s.Upper[i].Z - s.Lower[i].Z)).ToArray();

        Net[] drawnNets = [.. Skins(drawn, etas), CapNet(drawn[^1], chord, capRatio)];
        double[] wallEta = [.. wallY.Select(v => v / half)];
        Net[] wallNets = [.. Skins(wall, wallEta), CapNet(wall[^1], Fractions(wall[^1]), null)];

        var worst = new Dictionary<string, CfdShapeRegion>(StringComparer.Ordinal);
        Farthest(drawnNets, new Tree(wallNets));
        // The face that closes the wall belongs to the part of the chord it closes. Under a drawn cap it is left out: the cap's own points measure that gap.
        Farthest(capRatio is null ? wallNets : wallNets[..2], new Tree(drawnNets));
        return new CfdShapeDeviation(StructuredMesher, StructuredWingMesh.Revision, adapted, capRatio, [.. worst.Values.OrderByDescending(r => r.MaxMeters).ThenBy(r => r.Region, StringComparer.Ordinal)], MeasureVersion);

        void Farthest(Net[] from, Tree to)
        {
            foreach (var net in from)
            {
                var row = new (double Distance, int At)[net.Rows.Length][];
                Parallel.For(0, net.Rows.Length, new ParallelOptions { CancellationToken = cancellation }, r => row[r] = [.. net.Rows[r].Select((p, i) => (to.Distance(p), i))]);
                for (int r = 0; r < row.Length; r++)
                    foreach (var (distance, at) in row[r])
                    {
                        double eta = net.Eta[r], u = net.Chord[at];
                        string region = net.IsCap && capRatio is not null ? Cap : eta < 1 - OuterShare ? Inboard : u < EdgeShare ? Nose : u > 1 - EdgeShare ? TrailingEdge : Surface;
                        if (worst.TryGetValue(region, out var held) && held.MaxMeters >= distance) continue;
                        int near = Array.BinarySearch(etas, eta);
                        double local = thickness[Math.Clamp(near < 0 ? ~near : near, 0, etas.Length - 1)];
                        worst[region] = new CfdShapeRegion(region, distance, local > 0 ? distance / local : null, eta, u);
                    }
            }
        }
    }

    /// <summary>The ratio of the drawn wing's rounded cap; null for an open tip.</summary>
    private static double? CapRatio(byte[] source) => FoilSource.Parse(source).Definition is { Tip: "rounded" } drawn ? drawn.TipCapRatio : null;

    private static double[] Fractions(PlacedSection s) => [.. s.Upper.Select(p => (p.X - s.Upper[0].X) / (s.Upper[^1].X - s.Upper[0].X))];

    private static IEnumerable<Net> Skins(IReadOnlyList<PlacedSection> sections, double[] etas)
    {
        double[] chord = Fractions(sections[0]);
        yield return new Net([.. sections.Select(s => s.Upper.Select(Vec.Of).ToArray())], etas, chord, false);
        yield return new Net([.. sections.Select(s => s.Lower.Select(Vec.Of).ToArray())], etas, chord, false);
    }

    /// <summary>The tip's closure: flat between the two edges, or the drawn cap of the given ratio.</summary>
    private static Net CapNet(PlacedSection tip, double[] chord, double? ratio)
    {
        const int Turns = 24;
        var rows = Enumerable.Range(0, Turns + 1).Select(k => k / (double)Turns)
            .Select(t => tip.Upper.Select((u, i) => ratio is { } k ? Vec.Of(TipCapMath.EvaluateCapPoint(u, tip.Lower[i], t, k)) : Vec.Of(u) + t * (Vec.Of(tip.Lower[i]) - Vec.Of(u))).ToArray()).ToArray();
        return new Net(rows, [.. Enumerable.Repeat(1.0, Turns + 1)], chord, true);
    }

    /// <summary>The triangles of some nets in a box tree, for the nearest distance from a point.</summary>
    private sealed class Tree
    {
        private readonly List<(Vec A, Vec B, Vec C)> triangles = [];
        private readonly int[] order;
        private readonly List<(Vec Low, Vec High, int From, int To, int Left, int Right)> nodes = [];

        internal Tree(Net[] nets)
        {
            foreach (var net in nets)
                for (int r = 1; r < net.Rows.Length; r++)
                    for (int i = 1; i < net.Rows[r].Length; i++)
                    {
                        var (a, b, c, d) = (net.Rows[r - 1][i - 1], net.Rows[r - 1][i], net.Rows[r][i], net.Rows[r][i - 1]);
                        triangles.Add((a, b, c));
                        triangles.Add((a, c, d));
                    }
            order = [.. Enumerable.Range(0, triangles.Count)];
            Split(0, order.Length);
        }

        private int Split(int from, int to)
        {
            Vec low = new(double.MaxValue, double.MaxValue, double.MaxValue), high = new(double.MinValue, double.MinValue, double.MinValue);
            for (int i = from; i < to; i++)
            {
                var (a, b, c) = triangles[order[i]];
                foreach (var p in (ReadOnlySpan<Vec>)[a, b, c])
                {
                    low = new(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y), Math.Min(low.Z, p.Z));
                    high = new(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y), Math.Max(high.Z, p.Z));
                }
            }
            int at = nodes.Count;
            nodes.Add((low, high, from, to, -1, -1));
            if (to - from <= 8) return at;
            var size = high - low;
            int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
            var keys = new double[to - from];
            for (int i = from; i < to; i++) { var (a, b, c) = triangles[order[i]]; keys[i - from] = a.Along(axis) + b.Along(axis) + c.Along(axis); }
            var part = order[from..to];
            Array.Sort(keys, part);
            part.CopyTo(order, from);
            int middle = (from + to) / 2;
            int left = Split(from, middle), right = Split(middle, to);
            nodes[at] = (low, high, from, to, left, right);
            return at;
        }

        internal double Distance(Vec p)
        {
            double best = double.MaxValue;
            Span<int> stack = stackalloc int[64];
            int depth = 0;
            stack[depth++] = 0;
            while (depth > 0)
            {
                var node = nodes[stack[--depth]];
                if (ToBox(p, node.Low, node.High) >= best) continue;
                if (node.Left < 0)
                {
                    for (int i = node.From; i < node.To; i++) best = Math.Min(best, ToTriangle(p, triangles[order[i]]));
                    continue;
                }
                bool leftFirst = ToBox(p, nodes[node.Left].Low, nodes[node.Left].High) <= ToBox(p, nodes[node.Right].Low, nodes[node.Right].High);
                stack[depth++] = leftFirst ? node.Right : node.Left;
                stack[depth++] = leftFirst ? node.Left : node.Right;
            }
            return Math.Sqrt(best);
        }

        private static double ToBox(Vec p, Vec low, Vec high)
        {
            double x = Math.Max(0, Math.Max(low.X - p.X, p.X - high.X)), y = Math.Max(0, Math.Max(low.Y - p.Y, p.Y - high.Y)), z = Math.Max(0, Math.Max(low.Z - p.Z, p.Z - high.Z));
            return x * x + y * y + z * z;
        }

        /// <summary>The squared distance to a triangle: to its plane where the foot lies inside, else to its nearest edge.</summary>
        private static double ToTriangle(Vec p, (Vec A, Vec B, Vec C) t)
        {
            Vec ab = t.B - t.A, ac = t.C - t.A, ap = p - t.A;
            double d00 = ab.Dot(ab), d01 = ab.Dot(ac), d11 = ac.Dot(ac), d20 = ap.Dot(ab), d21 = ap.Dot(ac), area = d00 * d11 - d01 * d01;
            if (area > 0)
            {
                double v = (d11 * d20 - d01 * d21) / area, w = (d00 * d21 - d01 * d20) / area;
                if (v >= 0 && w >= 0 && v + w <= 1) { var off = ap - v * ab - w * ac; return off.Dot(off); }
            }
            return Math.Min(ToEdge(p, t.A, t.B), Math.Min(ToEdge(p, t.B, t.C), ToEdge(p, t.C, t.A)));
        }

        private static double ToEdge(Vec p, Vec a, Vec b)
        {
            Vec e = b - a, q = p - a;
            double length = e.Dot(e), s = length > 0 ? Math.Clamp(q.Dot(e) / length, 0, 1) : 0;
            var off = q - s * e;
            return off.Dot(off);
        }
    }
}
