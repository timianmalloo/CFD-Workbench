using System.Text;
using CfdWorkbench.Core.CfdRun;

/// <summary>
/// The faces of a hexahedral mesh, its measures by block and by join, and the polyMesh files. The measures follow the formulas of
/// OpenFoamQuality in StructuredWingMeshTests.cs. Faces are computed where they are needed: held in memory, those of seven million cells are too many.
/// </summary>
sealed class Mesh
{
    readonly V[] p;
    readonly int[] hex;
    readonly int[] other;      // 6 a cell: the cell beyond the face, or -1 wall, -2 symmetry, -3 far field
    readonly Volume.Block[] of;
    public int Cells => of.Length;
    public int WrongPairs { get; }
    static readonly int[][] Face = [[3, 2, 1, 0], [4, 5, 6, 7], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]];

    public Mesh(Volume v)
    {
        p = v.P; hex = v.Hex; of = v.Of;
        // A block whose sheet is wound the other way is turned as a whole, by its first cell.
        var turned = new Dictionary<Volume.Block, bool>();
        for (int c = 0; c < Cells; c++)
        {
            if (!turned.TryGetValue(of[c], out bool turn)) turned[of[c]] = turn = Corner(c) < 0;
            if (turn) { (hex[8 * c + 1], hex[8 * c + 3]) = (hex[8 * c + 3], hex[8 * c + 1]); (hex[8 * c + 5], hex[8 * c + 7]) = (hex[8 * c + 7], hex[8 * c + 5]); }
        }
        int halves = 6 * Cells;
        var least = new int[halves];
        var start = new int[p.Length + 1];
        for (int h = 0; h < halves; h++) { var (a, b, c, d) = Nodes(h); least[h] = Math.Min(Math.Min(a, b), Math.Min(c, d)); start[least[h] + 1]++; }
        for (int k = 0; k < p.Length; k++) start[k + 1] += start[k];
        var at = (int[])start.Clone(); var list = new int[halves];
        for (int h = 0; h < halves; h++) list[at[least[h]]++] = h;
        other = new int[halves];
        Array.Fill(other, int.MinValue);
        int wrong = 0;
        Parallel.For(0, p.Length, k =>
        {
            for (int x = start[k]; x < start[k + 1]; x++)
            {
                if (other[list[x]] != int.MinValue) continue;
                var one = Sorted(list[x]);
                for (int y = x + 1; y < start[k + 1]; y++)
                    if (Sorted(list[y]) == one)
                    {
                        if (other[list[y]] != int.MinValue) Interlocked.Increment(ref wrong);
                        other[list[x]] = list[y] / 6; other[list[y]] = list[x] / 6;
                    }
            }
        });
        for (int h = 0; h < halves; h++)
        {
            if (other[h] != int.MinValue) continue;
            var (a, b, c, d) = Nodes(h);
            bool plane = Math.Abs(p[a].Y) + Math.Abs(p[b].Y) + Math.Abs(p[c].Y) + Math.Abs(p[d].Y) < 1e-9;
            other[h] = plane ? -2 : h / 6 < v.WallQuads && h % 6 == 0 ? -1 : -3;
            if (other[h] == -3)
            {
                V m = 0.25 * (p[a] + p[b] + p[c] + p[d]);
                bool edge = m.Z > v.FarZ1 - 1 || m.Z < v.FarZ0 + 1 || m.X < v.FarX0 + 910 || m.X > v.FarX1 - 910 || m.Y > v.FarY - 910;
                if (!edge) wrong++;     // a face inside the mesh that found no partner
            }
        }
        WrongPairs = wrong;
    }

    (int, int, int, int) Nodes(int h) { int c = 8 * (h / 6); int[] f = Face[h % 6]; return (hex[c + f[0]], hex[c + f[1]], hex[c + f[2]], hex[c + f[3]]); }

    (int, int, int, int) Sorted(int h)
    {
        var (a, b, c, d) = Nodes(h);
        if (a > b) (a, b) = (b, a);
        if (c > d) (c, d) = (d, c);
        if (a > c) (a, c) = (c, a);
        if (b > d) (b, d) = (d, b);
        if (b > c) (b, c) = (c, b);
        return (a, b, c, d);
    }

    double Corner(int c)
    {
        double least = 1;
        for (int e = 0; e < 4; e++)
            for (int up = 0; up < 2; up++)
            {
                V o = p[hex[8 * c + 4 * up + e]];
                V a = (p[hex[8 * c + 4 * up + (e + 1) % 4]] - o).Unit(), b = (p[hex[8 * c + 4 * up + (e + 3) % 4]] - o).Unit(), d = (p[hex[8 * c + 4 + e]] - p[hex[8 * c + e]]).Unit();
                least = Math.Min(least, a.Cross(b).Dot(d));
            }
        return least;
    }

    (V Centre, V Area) FaceOf(int h)
    {
        var (a, b, c, d) = Nodes(h);
        V A = p[a], B = p[b], C = p[c], D = p[d], m = 0.25 * (A + B + C + D), sum = default, at = default;
        double all = 0;
        void Part(V x, V y) { V n = (y - x).Cross(m - x); double l = n.Length; sum += n; all += l; at += l * (x + y + m); }
        Part(A, B); Part(B, C); Part(C, D); Part(D, A);
        return (all > 0 ? 1 / (3 * all) * at : m, 0.5 * sum);
    }

    public sealed class Worst
    {
        public int Cells, Faces, Inverted, Over65, BadTets;
        public double Corner = 1, Aspect, Angle, Weight = 1, Skew;
        public V BadLow = new(1e9, 1e9, 1e9), BadHigh = new(-1e9, -1e9, -1e9);
        public void Bad(V q)
        {
            BadTets++;
            BadLow = new(Math.Min(BadLow.X, q.X), Math.Min(BadLow.Y, q.Y), Math.Min(BadLow.Z, q.Z));
            BadHigh = new(Math.Max(BadHigh.X, q.X), Math.Max(BadHigh.Y, q.Y), Math.Max(BadHigh.Z, q.Z));
        }
        public V CornerAt, AspectAt, AngleAt, WeightAt, SkewAt;
        public void Take(Worst o)
        {
            Cells += o.Cells; Faces += o.Faces; Inverted += o.Inverted; Over65 += o.Over65; BadTets += o.BadTets;
            if (o.BadTets > 0)
            {
                int had = BadTets; Bad(o.BadLow); Bad(o.BadHigh); BadTets = had;
            }
            if (o.Corner < Corner) (Corner, CornerAt) = (o.Corner, o.CornerAt);
            if (o.Aspect > Aspect) (Aspect, AspectAt) = (o.Aspect, o.AspectAt);
            if (o.Angle > Angle) (Angle, AngleAt) = (o.Angle, o.AngleAt);
            if (o.Weight < Weight) (Weight, WeightAt) = (o.Weight, o.WeightAt);
            if (o.Skew > Skew) (Skew, SkewAt) = (o.Skew, o.SkewAt);
        }
    }

    /// <summary>The worst values inside each block (key "S") and on each join between blocks (key "S-T").</summary>
    public (Dictionary<string, Worst> By, Worst All, double MeanAngle) Measure()
    {
        var centre = new V[Cells];
        var by = new Dictionary<string, Worst>();
        var gate = new Lock();
        static string Name(Volume.Block b) => b switch { Volume.Block.Shell => "S", Volume.Block.Slab => "B", Volume.Block.TopUp or Volume.Block.TopLow => "T", _ => "V" };
        void Merge(Dictionary<string, Worst> own) { lock (gate) foreach (var (k, v) in own) { if (!by.TryGetValue(k, out var w)) by[k] = w = new Worst(); w.Take(v); } }
        static Worst In(Dictionary<string, Worst> own, string key) { if (!own.TryGetValue(key, out var w)) own[key] = w = new Worst(); return w; }
        Parallel.For(0, Cells, () => new Dictionary<string, Worst>(), (c, _, own) =>
        {
            Span<(V C, V A)> f = stackalloc (V, V)[6];
            V est = default, closed = default, cc = default; double vol = 0;
            for (int e = 0; e < 6; e++) { f[e] = FaceOf(6 * c + e); est += 1 / 6.0 * f[e].C; closed += new V(Math.Abs(f[e].A.X), Math.Abs(f[e].A.Y), Math.Abs(f[e].A.Z)); }
            for (int e = 0; e < 6; e++) { double v = f[e].A.Dot(f[e].C - est); cc += v * (0.75 * f[e].C + 0.25 * est); vol += v; }
            centre[c] = Math.Abs(vol) > 1e-300 ? 1 / vol * cc : est;
            var w = In(own, Name(of[c]));
            w.Cells++;
            double corner = Corner(c);
            if (corner <= 0 || vol <= 0) w.Inverted++;
            if (corner < w.Corner) (w.Corner, w.CornerAt) = (corner, centre[c]);
            double ar = Math.Max(Math.Max(Math.Max(closed.X, closed.Y), closed.Z) / Math.Min(Math.Min(closed.X, closed.Y), closed.Z),
                (closed.X + closed.Y + closed.Z) / 6 / Math.Pow(Math.Max(vol / 3, 1e-300), 2.0 / 3));
            if (ar > w.Aspect) (w.Aspect, w.AspectAt) = (ar, centre[c]);
            return own;
        }, Merge);
        double sum = 0; long faces = 0;
        Parallel.For(0, Cells, () => (Own: new Dictionary<string, Worst>(), Sum: 0.0, N: 0L), (c, _, own) =>
        {
            for (int e = 0; e < 6; e++)
            {
                int o = other[6 * c + e];
                if (o < 0 && BadTets(6 * c + e, centre[c], null)) { var w0 = In(own.Own, Name(of[c])); w0.Bad(FaceOf(6 * c + e).Centre); }
                if (o <= c) continue;
                string a = Name(of[c]), b = Name(of[o]);
                var w = In(own.Own, a == b ? a : string.CompareOrdinal(a, b) < 0 ? a + "-" + b : b + "-" + a);
                var (fc, fa) = FaceOf(6 * c + e);
                V d = centre[o] - centre[c], u = fa.Unit();
                double angle = Math.Acos(Math.Clamp(d.Unit().Dot(u), -1, 1)) * 180 / Math.PI;
                double dO = Math.Abs((fc - centre[c]).Dot(u)), dN = Math.Abs((centre[o] - fc).Dot(u)), weight = Math.Min(dO, dN) / (dO + dN);
                V cpf = fc - centre[c], sv = cpf - fa.Dot(cpf) / (fa.Dot(d) + 1e-300) * d, dir = sv.Unit();
                double fd = 0.2 * d.Length;
                var (n0, n1, n2, n3) = Nodes(6 * c + e);
                fd = Math.Max(fd, Math.Max(Math.Max(Math.Abs(dir.Dot(p[n0] - fc)), Math.Abs(dir.Dot(p[n1] - fc))), Math.Max(Math.Abs(dir.Dot(p[n2] - fc)), Math.Abs(dir.Dot(p[n3] - fc)))));
                double skew = sv.Length / fd;
                w.Faces++;
                if (angle > 65) w.Over65++;
                if (BadTets(6 * c + e, centre[c], centre[o])) w.Bad(fc);
                if (angle > w.Angle) (w.Angle, w.AngleAt) = (angle, fc);
                if (weight < w.Weight) (w.Weight, w.WeightAt) = (weight, fc);
                if (skew > w.Skew) (w.Skew, w.SkewAt) = (skew, fc);
                own.Sum += angle; own.N++;
            }
            return own;
        }, own => { Merge(own.Own); lock (gate) { sum += own.Sum; faces += own.N; } });
        var all = new Worst();
        foreach (var w in by.Values) all.Take(w);
        return (by, all, sum / faces);
    }

    /// <summary>
    /// checkMesh's face tets (polyMeshTetDecomposition::checkFaceTets), as in StructuredWingMeshTests.cs: the tets on the face's centre, then a
    /// base point that serves both cells.
    /// </summary>
    bool BadTets(int h, V owner, V? neighbour)
    {
        const double Least = 1e-15;
        var (n0, n1, n2, n3) = Nodes(h);
        Span<V> f = [p[n0], p[n1], p[n2], p[n3]];
        V fc = FaceOf(h).Centre;
        for (int i = 0; i < 4; i++)
        {
            if (Quality(f[i], f[(i + 1) % 4], fc, owner) > -Least) return true;
            if (neighbour is { } n && Quality(f[i], f[(i + 1) % 4], fc, n) < Least) return true;
        }
        for (int b = 0; b < 4; b++)
        {
            double worst = double.MaxValue;
            for (int i = 1; i < 3; i++)
            {
                worst = Math.Min(worst, Quality(owner, f[b], f[(b + i) % 4], f[(b + i + 1) % 4]));
                if (neighbour is { } n) worst = Math.Min(worst, Quality(n, f[b], f[(b + i + 1) % 4], f[(b + i) % 4]));
            }
            if (worst > Least) return false;
        }
        return true;
    }

    /// <summary>The faces that fail it, with the reason: the split on the face's centre, or no base point that serves both cells.</summary>
    public IEnumerable<(int Cell, int Side, string Why)> BadTetFaces()
    {
        V Centre(int c)
        {
            V est = default, cc = default; double vol = 0;
            for (int e = 0; e < 6; e++) est += 1 / 6.0 * FaceOf(6 * c + e).Centre;
            for (int e = 0; e < 6; e++) { var (f, a) = FaceOf(6 * c + e); double v = a.Dot(f - est); cc += v * (0.75 * f + 0.25 * est); vol += v; }
            return 1 / vol * cc;
        }
        for (int h = 0; h < other.Length; h++)
        {
            int c = h / 6, o = other[h];
            if (o >= 0 && o < c || (h % 6 == 1 && of[c] != Volume.Block.Shell)) continue;
            V a = Centre(c); V? b = o >= 0 ? Centre(o) : null;
            if (!BadTets(h, a, b)) continue;
            var (n0, n1, n2, n3) = Nodes(h);
            V[] f = [p[n0], p[n1], p[n2], p[n3]];
            V fc = FaceOf(h).Centre, u = FaceOf(h).Area.Unit();
            bool split = Enumerable.Range(0, 4).Any(i => Quality(f[i], f[(i + 1) % 4], fc, a) > -1e-15 || (b is { } n && Quality(f[i], f[(i + 1) % 4], fc, n) < 1e-15));
            yield return (c, h % 6, FormattableString.Invariant($"{(split ? "centre split" : "base point")}, edges {(f[1] - f[0]).Length * 1e3:0.0} {(f[2] - f[1]).Length * 1e3:0.0} {(f[3] - f[2]).Length * 1e3:0.0} {(f[0] - f[3]).Length * 1e3:0.0} um, centres off the face {(a - fc).Dot(u) * 1e3:0.00} {(b is { } m ? (m - fc).Dot(u) * 1e3 : 0):0.00} um, corners off its plane {string.Join(" ", f.Select(q => FormattableString.Invariant($"{(q - fc).Dot(u) * 1e3:0.00}")))}"));
        }
    }

    // Signed volume over that of the regular tetrahedron in the same sphere.
    static double Quality(V a, V b, V c, V d)
    {
        V u = b - a, v = c - a, w = d - a;
        double volume = u.Cross(v).Dot(w) / 6;
        V o = u.Dot(u) * v.Cross(w) + v.Dot(v) * w.Cross(u) + w.Dot(w) * u.Cross(v);
        double r = Math.Abs(volume) < 1e-300 ? 1e300 : Math.Min(o.Length / Math.Abs(12 * volume), 1e15);
        return volume / (8 / (9 * Math.Sqrt(3)) * r * r * r + 1e-150);
    }

    /// <summary>
    /// The mesh as the product holds one: faces inside first, in upper-triangular order, then the patches wing, symmetry and farfield; metres.
    /// The product's own writer (StructuredWingMesh.Write) then makes the polyMesh, so names, types, order and text form are the product's.
    /// </summary>
    public StructuredWingMeshData Product(Surface s, double tipChordMm)
    {
        var faces = new List<int>(4 * Cells); var neighbour = new List<int>(3 * Cells);
        Span<(int Other, int Half)> beyond = stackalloc (int, int)[6];
        for (int c = 0; c < Cells; c++)
        {
            int n = 0;
            for (int e = 0; e < 6; e++) if (other[6 * c + e] > c) beyond[n++] = (other[6 * c + e], 6 * c + e);
            beyond[..n].Sort((a, b) => a.Other.CompareTo(b.Other));
            foreach (var (o, h) in beyond[..n]) { faces.Add(h); neighbour.Add(o); }
        }
        var patches = new List<(string Name, string Type, int Start, int Count)>();
        foreach (var (name, type, tag) in PatchTags)
        {
            int start = faces.Count;
            for (int h = 0; h < other.Length; h++) if (other[h] == tag) faces.Add(h);
            patches.Add((name, type, start, faces.Count - start));
        }
        var nodes = new int[4 * faces.Count];
        for (int k = 0; k < faces.Count; k++) (nodes[4 * k], nodes[4 * k + 1], nodes[4 * k + 2], nodes[4 * k + 3]) = Nodes(faces[k]);
        return new StructuredWingMeshData
        {
            X = [.. p.Select(q => q.X * 1e-3)], Y = [.. p.Select(q => q.Y * 1e-3)], Z = [.. p.Select(q => q.Z * 1e-3)],
            FaceStart = [.. Enumerable.Range(0, faces.Count + 1).Select(k => 4 * k)], FaceNodes = nodes,
            Owner = [.. faces.Select(h => h / 6)], Neighbour = [.. neighbour], Patches = patches, Cells = Cells,
            // The counts below describe the C-grid of the present mesher; here they are this mesh's nearest equals and nothing is written of them.
            WingStations = s.I + 1, Stations = s.I + 1, WallNodesPerSection = s.N + 1, TipChordMeters = tipChordMm * 1e-3,
            CellColumn = new int[Cells], RadialCells = 0, CoreColumnStart = 0, CoreCells = 0
        };
    }

    static readonly (string Name, string Type, int Tag)[] PatchTags = [("wing", "wall", -1), ("symmetry", "symmetryPlane", -2), ("farfield", "patch", -3)];

    /// <summary>
    /// The mesh for SU2 (.su2, text, metres): type 12 hexahedra in the polyMesh's cell order, the same point numbers, and the markers wing,
    /// symmetry and farfield with type 9 quads, each pointing out of the fluid.
    /// </summary>
    public void WriteSu2(string path)
    {
        using var f = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20) { NewLine = "\n" };
        f.WriteLine("NDIME= 3");
        f.WriteLine($"NELEM= {Cells}");
        for (int c = 0; c < Cells; c++)
        {
            f.Write("12");
            for (int k = 0; k < 8; k++) { f.Write(' '); f.Write(hex[8 * c + k]); }
            f.Write('\n');
        }
        f.WriteLine($"NPOIN= {p.Length}");
        for (int k = 0; k < p.Length; k++) f.WriteLine(FormattableString.Invariant($"{p[k].X * 1e-3:R} {p[k].Y * 1e-3:R} {p[k].Z * 1e-3:R} {k}"));
        f.WriteLine($"NMARK= {PatchTags.Length}");
        foreach (var (name, _, tag) in PatchTags)
        {
            f.WriteLine($"MARKER_TAG= {name}");
            f.WriteLine($"MARKER_ELEMS= {other.Count(o => o == tag)}");
            for (int h = 0; h < other.Length; h++)
                if (other[h] == tag) { var (n0, n1, n2, n3) = Nodes(h); f.WriteLine($"9 {n0} {n1} {n2} {n3}"); }
        }
    }

    /// <summary>The largest ratio of two neighbours' sizes across their face, over the faces in a region.</summary>
    public (double Ratio, V At) LargestStep(Func<V, bool> region)
    {
        V Middle(int c) { V m = default; for (int k = 0; k < 8; k++) m += 0.125 * p[hex[8 * c + k]]; return m; }
        var gate = new Lock(); double most = 1; V at = default;
        Parallel.For(0, Cells, c =>
        {
            for (int e = 0; e < 6; e++)
            {
                int o = other[6 * c + e];
                if (o <= c) continue;
                var (fc, fa) = FaceOf(6 * c + e);
                if (!region(fc)) continue;
                V u = fa.Unit(); double a = Math.Abs((fc - Middle(c)).Dot(u)), b = Math.Abs((Middle(o) - fc).Dot(u)), r = Math.Max(a / b, b / a);
                if (r > most) lock (gate) if (r > most) (most, at) = (r, fc);
            }
        });
        return (most, at);
    }

    /// <summary>The area of the wing patch in square millimetres.</summary>
    public double WingArea() => Enumerable.Range(0, other.Length).Where(h => other[h] == -1).Sum(h => FaceOf(h).Area.Length);
}
