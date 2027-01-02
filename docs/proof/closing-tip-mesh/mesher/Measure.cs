using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

/// <summary>The measures. The cell measures follow the formulas of OpenFoamQuality in StructuredWingMeshTests.cs (checkMesh's own).</summary>
static class Measure
{
    // ---- the surface -------------------------------------------------------------------------------------------------------------

    /// <summary>The drawn wing as triangles straight from the product's placement, with the flat tip face: independent of <see cref="Wing"/>.</summary>
    public static (V[] Points, List<int> Triangles) Drawn(byte[] source, double half, int stations, int across)
    {
        double[] etas = [.. Enumerable.Range(0, stations + 1).Select(i => { double t = i / (double)stations; return 1 - t * t; })];
        double[] xs = [.. Enumerable.Range(0, across + 1).Select(j => { double u = j / (double)across; return u * u; })];
        var placed = Placement.PlacedSections(source, etas, xs);
        int row = across + 1, sheet = row * (stations + 1);
        var points = new V[2 * sheet];
        for (int i = 0; i <= stations; i++)
            for (int j = 0; j <= across; j++)
            {
                var (u, l) = (placed[i].Upper[j], placed[i].Lower[j]);
                points[i * row + j] = new(u.X * 1e3, etas[i] * half, u.Z * 1e3);
                points[sheet + i * row + j] = new(l.X * 1e3, etas[i] * half, l.Z * 1e3);
            }
        var t = new List<int>(12 * stations * across);
        void Quad(int a, int b, int c, int d) { t.AddRange([a, b, c]); t.AddRange([a, c, d]); }
        foreach (int o in new[] { 0, sheet })
            for (int i = 0; i < stations; i++)
                for (int j = 0; j < across; j++) Quad(o + i * row + j, o + i * row + j + 1, o + (i + 1) * row + j + 1, o + (i + 1) * row + j);
        for (int j = 0; j < across; j++) Quad(j, j + 1, sheet + j + 1, sheet + j);
        return (points, t);
    }

    public static readonly string[] Regions = ["tip (outer 3 mm)", "trailing edge (5 mm)", "leading edge (5 mm)", "rest"];
    static int Region(Wing w, V p) =>
        p.Y > w.Half - 3 ? 0 : w.Te(p.Y) - p.X < 5 ? 1 : p.X - w.Le(p.Y) < 5 ? 2 : 3;

    /// <summary>The largest distance in each region: mesh to drawn (25 points a quad) and drawn to mesh (every drawn vertex).</summary>
    public static (double[] MeshToDrawn, double[] DrawnToMesh, V Worst) Distances(Wing w, Surface s, (V[] Points, List<int> Triangles) drawn, Nearest drawnTree)
    {
        var mesh = new List<int>();
        foreach (int[] q in s.Quads) { mesh.AddRange([q[0], q[1], q[2]]); mesh.AddRange([q[0], q[2], q[3]]); }
        var meshTree = new Nearest(s.P, mesh);
        double[] a = new double[4], b = new double[4];
        var gate = new Lock();
        double top = 0; V worst = default;
        void Take(double[] into, V p, double d)
        {
            int r = Region(w, p);
            if (d <= into[r]) return;
            lock (gate) { into[r] = Math.Max(into[r], d); if (d > top) { top = d; worst = p; } }
        }
        Parallel.For(0, mesh.Count / 3, t =>
        {
            V p = s.P[mesh[3 * t]], q = s.P[mesh[3 * t + 1]], r = s.P[mesh[3 * t + 2]];
            for (int i = 0; i <= 4; i++)
                for (int j = 0; j <= 4 - i; j++)
                {
                    V x = p + i / 4.0 * (q - p) + j / 4.0 * (r - p);
                    Take(a, x, drawnTree.Distance(x));
                }
        });
        Parallel.For(0, drawn.Points.Length, k => Take(b, drawn.Points[k], meshTree.Distance(drawn.Points[k])));
        return (a, b, worst);
    }

    /// <summary>Faults of the quads: an edge not shared once each way (outside the root), a folded quad, one that faces into the wing.</summary>
    public static (int Edges, int Folded, int Inward, double WorstCornerDegrees, V WorstCornerAt) Quads(Wing w, Surface s)
    {
        var edges = new Dictionary<(int, int), int>();
        int folded = 0, inward = 0;
        double corner = 0; V cornerAt = default;
        foreach (int[] q in s.Quads)
        {
            V diagonal = (s.P[q[2]] - s.P[q[0]]).Cross(s.P[q[3]] - s.P[q[1]]);
            bool bad = false;
            for (int e = 0; e < 4; e++)
            {
                V u = s.P[q[(e + 1) % 4]] - s.P[q[e]], v = s.P[q[(e + 3) % 4]] - s.P[q[e]];
                bad |= u.Cross(v).Dot(diagonal) <= 0;
                double off = Math.Abs(90 - Math.Acos(Math.Clamp(u.Unit().Dot(v.Unit()), -1, 1)) * 180 / Math.PI);
                if (off > corner) { corner = off; cornerAt = s.P[q[e]]; }
                edges[(q[e], q[(e + 1) % 4])] = edges.GetValueOrDefault((q[e], q[(e + 1) % 4])) + 1;
            }
            if (bad) folded++;
            V c = 0.25 * (s.P[q[0]] + s.P[q[1]] + s.P[q[2]] + s.P[q[3]]);
            var (up, lo) = w.At(Math.Clamp(c.X, w.Le(c.Y), w.Te(c.Y)), c.Y);
            double thick = up.Z - lo.Z;
            // Only where the side is plain: off the rim, where the face looks clearly up or down.
            if (thick > 0.2 && Math.Abs(diagonal.Unit().Z) > 0.5 && diagonal.Z > 0 != c.Z > 0.5 * (up.Z + lo.Z)) inward++;
        }
        int open = edges.Count(e => e.Value != 1 || (!edges.ContainsKey((e.Key.Item2, e.Key.Item1)) && !(s.Root[e.Key.Item1] && s.Root[e.Key.Item2])));
        return (open, folded, inward, corner, cornerAt);
    }

    /// <summary>The largest step in size between two neighbouring wall quads, square to their edge, and which two they are.</summary>
    public static (double Ratio, V At, string Which) WallStep(Surface s)
    {
        var beyond = new Dictionary<(int, int), int>();
        for (int q = 0; q < s.Quads.Length; q++) for (int e = 0; e < 4; e++) beyond[(s.Quads[q][e], s.Quads[q][(e + 1) % 4])] = q;
        V Middle(int q) => 0.25 * (s.P[s.Quads[q][0]] + s.P[s.Quads[q][1]] + s.P[s.Quads[q][2]] + s.P[s.Quads[q][3]]);
        string Name(int q) => q < s.I * s.N ? $"band cut {q / s.N} line {q % s.N}" : $"core {(((q - s.I * s.N) & 1) == 0 ? "upper" : "lower")} a {(q - s.I * s.N) / 2 / s.S} b {(q - s.I * s.N) / 2 % s.S}";
        (double, V, string) worst = (1, default, "");
        foreach (var ((a, b), q) in beyond)
        {
            if (!beyond.TryGetValue((b, a), out int o) || o < q) continue;
            V along = (s.P[b] - s.P[a]).Unit(), mid = 0.5 * (s.P[a] + s.P[b]);
            double Off(int k) { V v = Middle(k) - mid; return (v - v.Dot(along) * along).Length; }
            double r = Math.Max(Off(q) / Off(o), Off(o) / Off(q));
            if (r > worst.Item1) worst = (r, mid, $"{Name(q)} / {Name(o)}");
        }
        return worst;
    }

    // ---- the layers --------------------------------------------------------------------------------------------------------------

    public sealed record Shell(int Cells, int Inverted, double LeastJacobian, double NonOrthogonality, V NonOrthogonalityAt, double Aspect, V AspectAt,
        double Weight, V WeightAt, double Skewness, double WallAngle, V WallAngleAt, double Lean, V LeanAt, double Reach, V ReachAt, WallLayerReport? Gate, string Over,
        double LeanOver20, double LeanOver30, string LeanWhere, string Few);

    public static Shell Volume(Surface s, V[][] fronts, bool gate = true)
    {
        int nodes = s.P.Length, quads = s.Quads.Length, levels = fronts.Length - 1, cells = quads * levels;
        V P(int id) => fronts[id / nodes][id % nodes];
        var faces = new List<int[]>(); var owner = new List<int>(); var neighbour = new List<int>();
        var side = new Dictionary<(int, int), int>();
        for (int q = 0; q < quads; q++) for (int e = 0; e < 4; e++) side[(s.Quads[q][e], s.Quads[q][(e + 1) % 4])] = q;
        // Internal faces: between levels, and between columns. Every face points from its owner to its neighbour (or out).
        for (int w = 1; w < levels; w++)
            for (int q = 0; q < quads; q++) { faces.Add([.. s.Quads[q].Select(k => w * nodes + k)]); owner.Add((w - 1) * quads + q); neighbour.Add(w * quads + q); }
        var outer = new List<(int[] Face, int Cell)>();
        foreach (var ((a, b), q) in side)
        {
            bool shared = side.TryGetValue((b, a), out int other);
            if (shared && other < q) continue;
            for (int w = 0; w < levels; w++)
            {
                int[] f = [w * nodes + a, w * nodes + b, (w + 1) * nodes + b, (w + 1) * nodes + a];
                if (shared) { faces.Add(f); owner.Add(w * quads + q); neighbour.Add(w * quads + other); }
                else outer.Add((f, w * quads + q));
            }
        }
        int start = faces.Count;
        for (int q = 0; q < quads; q++) { faces.Add([.. s.Quads[q].Reverse()]); owner.Add(q); }
        for (int q = 0; q < quads; q++) { faces.Add([.. s.Quads[q].Select(k => levels * nodes + k)]); owner.Add((levels - 1) * quads + q); }
        foreach (var (f, c) in outer) { faces.Add(f); owner.Add(c); }

        int nf = faces.Count, ni = neighbour.Count;
        var fc = new V[nf]; var fa = new V[nf];
        Parallel.For(0, nf, f =>
        {
            int[] v = faces[f];
            V mean = 0.25 * (P(v[0]) + P(v[1]) + P(v[2]) + P(v[3])), sum = new(0, 0, 0), at = new(0, 0, 0);
            double area = 0;
            for (int i = 0; i < 4; i++)
            {
                V p = P(v[i]), q = P(v[(i + 1) % 4]), n = (q - p).Cross(mean - p);
                double l = n.Length;
                sum += n; area += l; at += l * (p + q + mean);
            }
            fc[f] = area > 0 ? 1 / (3 * area) * at : mean; fa[f] = 0.5 * sum;
        });
        var est = new V[cells]; var closed = new V[cells]; var cc = new V[cells]; var vol = new double[cells];
        void Add(int c, int f) { est[c] += 1 / 6.0 * fc[f]; closed[c] += new V(Math.Abs(fa[f].X), Math.Abs(fa[f].Y), Math.Abs(fa[f].Z)); }
        for (int f = 0; f < nf; f++) { Add(owner[f], f); if (f < ni) Add(neighbour[f], f); }
        void Pyramid(int c, int f, double sign) { double v = sign * fa[f].Dot(fc[f] - est[c]); cc[c] += v * (0.75 * fc[f] + 0.25 * est[c]); vol[c] += v; }
        for (int f = 0; f < nf; f++) { Pyramid(owner[f], f, 1); if (f < ni) Pyramid(neighbour[f], f, -1); }
        int inverted = 0; double leastJacobian = 1, aspect = 0; V aspectAt = default;
        for (int c = 0; c < cells; c++)
        {
            cc[c] = 1 / vol[c] * cc[c];
            int[] q = s.Quads[c % quads]; int w = c / quads;
            double least = 1;
            for (int e = 0; e < 4; e++)
                for (int up = 0; up < 2; up++)
                {
                    V p = fronts[w + up][q[e]];
                    V a = (fronts[w + up][q[(e + 1) % 4]] - p).Unit(), b = (fronts[w + up][q[(e + 3) % 4]] - p).Unit(), d = (fronts[w + 1][q[e]] - fronts[w][q[e]]).Unit();
                    least = Math.Min(least, a.Cross(b).Dot(d));
                }
            leastJacobian = Math.Min(leastJacobian, least);
            if (least <= 0 || vol[c] <= 0) inverted++;
            V k = closed[c];
            double ar = Math.Max(Math.Max(Math.Max(k.X, k.Y), k.Z) / Math.Min(Math.Min(k.X, k.Y), k.Z), (k.X + k.Y + k.Z) / 6 / Math.Pow(Math.Max(vol[c] / 3, 1e-300), 2.0 / 3));
            if (ar > aspect) { aspect = ar; aspectAt = cc[c]; }
        }
        var over = new List<(V At, int Level, double Angle)>();
        double no = 0, weight = 1, skew = 0; V noAt = default, weightAt = default;
        for (int f = 0; f < ni; f++)
        {
            V o = cc[owner[f]], n = cc[neighbour[f]], d = n - o, u = fa[f].Unit();
            double angle = Math.Acos(Math.Clamp(d.Unit().Dot(u), -1, 1)) * 180 / Math.PI;
            if (angle > no) { no = angle; noAt = fc[f]; }
            if (angle > 65) over.Add((fc[f], owner[f] / quads + 1, angle));
            double dO = Math.Abs((fc[f] - o).Dot(u)), dN = Math.Abs((n - fc[f]).Dot(u)), wt = Math.Min(dO, dN) / (dO + dN);
            if (wt < weight) { weight = wt; weightAt = fc[f]; }
            V cpf = fc[f] - o, sv = cpf - fa[f].Dot(cpf) / (fa[f].Dot(d) + 1e-300) * d, dir = sv.Unit();
            double fd = 0.2 * d.Length;
            foreach (int v in faces[f]) fd = Math.Max(fd, Math.Abs(dir.Dot(P(v) - fc[f])));
            skew = Math.Max(skew, sv.Length / fd);
        }
        // The first cell's centre over its wall face against that face's normal, and the largest lean of a whole line against its wall normal.
        var leans = new double[quads];
        double wall = 0, lean = 0, reach = double.MaxValue; V wallAt = default, leanAt = default, reachAt = default;
        for (int q = 0; q < quads; q++)
        {
            int f = start + q;
            double a = Math.Acos(Math.Clamp((cc[q] - fc[f]).Unit().Dot(-1 * fa[f].Unit()), -1, 1)) * 180 / Math.PI;
            if (a > wall) { wall = a; wallAt = fc[f]; }
            leans[q] = a;
        }
        var normal = new V[nodes];
        for (int q = 0; q < quads; q++) foreach (int k in s.Quads[q]) normal[k] += -1 * fa[start + q].Unit();
        var triangles = new List<int>();
        foreach (int[] q in s.Quads) { triangles.AddRange([q[0], q[1], q[2]]); triangles.AddRange([q[0], q[2], q[3]]); }
        var tree = new Nearest(s.P, triangles);
        double height = 0;
        for (int w = 1; w <= levels; w++) height += (fronts[w][s.Core(true, s.C / 2, s.S / 2)] - fronts[w - 1][s.Core(true, s.C / 2, s.S / 2)]).Length;
        var far = new double[nodes];
        Parallel.For(0, nodes, k => far[k] = tree.Distance(fronts[levels][k]) / height);
        for (int k = 0; k < nodes; k++)
        {
            double a = Math.Acos(Math.Clamp((fronts[levels][k] - s.P[k]).Unit().Dot(normal[k].Unit()), -1, 1)) * 180 / Math.PI;
            if (a > lean) { lean = a; leanAt = s.P[k]; }
            if (far[k] < reach) { reach = far[k]; reachAt = s.P[k]; }
        }
        WallLayerReport? report = null;
        if (gate)
        {
            var points = new (double, double, double)[nodes * (levels + 1)];
            for (int id = 0; id < points.Length; id++) { V p = P(id); points[id] = (p.X * 1e-3, p.Y * 1e-3, p.Z * 1e-3); }
            report = PolyMeshProbe.MeasureWallLayers(points, [.. faces], [.. owner], [.. neighbour], start, quads);
        }
        string Box(List<int> of) => of.Count == 0 ? "none" : FormattableString.Invariant($"{of.Count} faces, x {of.Min(q => fc[start + q].X):0.0} to {of.Max(q => fc[start + q].X):0.0}, y {of.Min(q => fc[start + q].Y):0.0} to {of.Max(q => fc[start + q].Y):0.0}");
        // The gate's rule for a layer: lower than half the square root of its cap's area, counted from the wall.
        var few = new List<(int Quad, int Layers)>();
        for (int q = 0; q < quads; q++)
        {
            int count = 0;
            for (int w = 0; w < levels; w++)
            {
                V c0 = default, c1 = default;
                foreach (int k in s.Quads[q]) { c0 += 0.25 * fronts[w][k]; c1 += 0.25 * fronts[w + 1][k]; }
                V area = (fronts[w][s.Quads[q][2]] - fronts[w][s.Quads[q][0]]).Cross(fronts[w][s.Quads[q][3]] - fronts[w][s.Quads[q][1]]);
                if ((c1 - c0).Length >= 0.5 * Math.Sqrt(0.5 * area.Length)) break;
                count++;
            }
            if (count < 15) few.Add((q, count));
        }
        string fewer = string.Join("; ", few.GroupBy(f => f.Layers).OrderBy(g => g.Key).Take(4).Select(g => $"{g.Key} layers: {Box([.. g.Select(f => f.Quad)])}"));
        return new Shell(cells, inverted, leastJacobian, no, noAt, aspect, aspectAt, weight, weightAt, skew, wall, wallAt, lean, leanAt, reach, reachAt, report,
            over.Count == 0 ? "none" : FormattableString.Invariant($"{over.Count}, x {over.Min(o => o.At.X):0.00} to {over.Max(o => o.At.X):0.00}, y {over.Min(o => o.At.Y):0.00} to {over.Max(o => o.At.Y):0.00}, levels {over.Min(o => o.Level)} to {over.Max(o => o.Level)}, ")
                + "by level " + string.Join(" ", over.GroupBy(o => o.Level).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")),
            leans.Count(a => a > 20) / (double)quads, leans.Count(a => a > 30) / (double)quads,
            $"over 20: {Box([.. Enumerable.Range(0, quads).Where(q => leans[q] > 20)])}; over 30: {Box([.. Enumerable.Range(0, quads).Where(q => leans[q] > 30)])}", fewer);
    }

    /// <summary>The largest ratio of neighbouring cells across the rim on one front, over the cuts from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static (double Ratio, int I) AcrossRim(Surface s, V[] front, int from, int to)
    {
        double most = 1; int at = from;
        for (int i = from; i <= to; i++)
            for (int k = 1; k < s.N; k++)
            {
                double a = (front[s.Band(i, k)] - front[s.Band(i, k - 1)]).Length, b = (front[s.Band(i, k + 1)] - front[s.Band(i, k)]).Length, r = Math.Max(a / b, b / a);
                if (r > most) { most = r; at = i; }
            }
        return (most, at);
    }
}
