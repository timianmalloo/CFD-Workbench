using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

/// <summary>One picture for a reader who is no programmer: the tip as this mesher and as today's mesher see it, with the drawn outline over both.</summary>
static class Compare
{
    const double Scale = 28, Inboard = 28, Column = 890, Margin = 24;       // pixels a millimetre; millimetres of span shown; pixels

    /// <summary>The wing patch of the product's mesher (StructuredWingMesh, unchanged) in millimetres.</summary>
    public static (V[] Points, int[][] Faces, int Cells) Today(byte[] source, double cellUm) => Patch(StructuredWingMesh.Build(source, cellUm * 1e-6, new DomainExtents()));

    public static (V[] Points, int[][] Faces, int Cells) Patch(StructuredWingMeshData m)
    {
        var wing = m.Patches.Single(p => p.Name == "wing");
        var points = new V[m.Points];
        for (int k = 0; k < points.Length; k++) points[k] = new(m.X[k] * 1e3, m.Y[k] * 1e3, m.Z[k] * 1e3);
        var faces = new int[wing.Count][];
        // A face of the mesh points out of the fluid, so into the wing: turned, it looks at the reader.
        for (int f = 0; f < wing.Count; f++) faces[f] = [.. m.FaceNodes[m.FaceStart[wing.Start + f]..m.FaceStart[wing.Start + f + 1]].Reverse()];
        return (points, faces, m.Cells);
    }

    /// <summary>Largest distance both ways between a patch and the drawn wing over the outer part of the span, and where.</summary>
    public static (double Largest, V At) Distance(V[] points, IEnumerable<int[]> faces, (V[] Points, List<int> Triangles) drawn, Nearest drawnTree, double from)
    {
        var triangles = new List<int>();
        foreach (int[] f in faces) for (int e = 1; e + 1 < f.Length; e++) triangles.AddRange([f[0], f[e], f[e + 1]]);
        var tree = new Nearest(points, triangles);
        var used = triangles.Distinct().Select(k => points[k]).Where(p => p.Y > from).Select(p => (P: p, D: drawnTree.Distance(p)));
        var other = drawn.Points.Where((p, k) => p.Y > from && k % 5 == 0).AsParallel().Select(p => (P: p, D: tree.Distance(p)));
        var worst = used.Concat(other).MaxBy(q => q.D);
        return (worst.D, worst.P);
    }

    /// <summary>The part of a polygon outboard of a station.</summary>
    static V[] Outboard(V[] f, double y)
    {
        var kept = new List<V>();
        for (int k = 0; k < f.Length; k++)
        {
            V a = f[k], b = f[(k + 1) % f.Length];
            if (a.Y >= y) kept.Add(a);
            if (a.Y >= y != b.Y >= y) kept.Add(a + (y - a.Y) / (b.Y - a.Y) * (b - a));
        }
        return [.. kept];
    }

    public static void Save(string path, Wing bare, IReadOnlyList<(string Title, string Note, V[] Points, IEnumerable<int[]> Faces)> meshes)
    {
        double y0 = bare.Half - Inboard;
        // Each view: right, up and toward the reader, in the wing's axes (x aft, y outboard, z up).
        V Dir(double x, double y, double z) => new V(x, y, z).Unit();
        V eye = Dir(-0.75, 0.75, 0.62), right = Dir(eye.Y, -eye.X, 0); right = right.Y < 0 ? -1 * right : right;
        var views = new (string Name, V Right, V Up, V Eye)[]
        {
            ("From above (the water comes from the top)", new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1)),
            ("From the front", new(0, 1, 0), new(0, 0, 1), new(-1, 0, 0)),
            ("From the front, above and outside", right, eye.Cross(right).Z < 0 ? -1 * eye.Cross(right) : eye.Cross(right), eye),
        };
        var rails = new List<V[]>();
        double[] ys = [.. Enumerable.Range(0, 401).Select(k => bare.Half - Inboard * Surface.Sq(k / 400.0))];
        rails.Add([.. ys.Select(y => bare.At(bare.Le(y), y).Upper)]);
        rails.Add([.. ys.Select(y => bare.At(bare.Te(y), y).Upper)]);
        double a = bare.Le(bare.Half), b = bare.Te(bare.Half);
        double[] xs = [.. Enumerable.Range(0, 101).Select(k => a + (b - a) * k / 100)];
        rails.Add([.. xs.Select(x => bare.At(x, bare.Half).Upper), .. xs.Reverse().Select(x => bare.At(x, bare.Half).Lower)]);
        // The silhouette from the front: the highest and the lowest point of every section.
        V Extreme(double y, bool top)
        {
            var at = Enumerable.Range(0, 201).Select(k => bare.At(bare.Le(y) + (bare.Te(y) - bare.Le(y)) * k / 200, y));
            return top ? at.MaxBy(p => p.Upper.Z).Upper : at.MinBy(p => p.Lower.Z).Lower;
        }
        V[] roof = [.. ys.Select(y => Extreme(y, true))], floor = [.. ys.Select(y => Extreme(y, false))];

        var svg = new StringBuilder();
        double top = 74;
        string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        foreach (var (name, r, u, e) in views)
        {
            // Everything that either mesh shows fits, so that nothing is cut off at an edge of the picture.
            var shown = rails.SelectMany(q => q).Concat(roof).Concat(floor).Concat(meshes.SelectMany(m => m.Faces.SelectMany(f => f).Distinct().Select(k => m.Points[k]))).Where(p => p.Y >= y0).ToList();
            double left = shown.Min(p => p.Dot(r)) - 0.4, low = shown.Min(p => p.Dot(u)) - 0.6, high = shown.Max(p => p.Dot(u)) + 0.6, wide = shown.Max(p => p.Dot(r)) + 0.8 - left;
            double height = Scale * (high - low), scale = Math.Min(Scale, (Column - 2 * Margin) / wide);
            height = scale * (high - low);
            svg.Append(CultureInfo.InvariantCulture, $"<text x='{N(Margin)}' y='{N(top + 18)}' font-size='17' fill='#444'>{name}</text>\n");
            top += 30;
            for (int m = 0; m < meshes.Count; m++)
            {
                var (_, _, p, faces) = meshes[m];
                double x0 = m * Column + Margin;
                string X(V q) => N(x0 + scale * (q.Dot(r) - left)); string Y(V q) => N(top + scale * (high - q.Dot(u)));
                svg.Append(CultureInfo.InvariantCulture, $"<svg x='0' y='0' width='1800' height='4000'><clipPath id='c{m}{N(top)}'><rect x='{N(x0 - 4)}' y='{N(top - 4)}' width='{N(scale * wide + 8)}' height='{N(height + 8)}'/></clipPath><g clip-path='url(#c{m}{N(top)})'>\n");
                var draw = new List<(double Depth, double Light, V[] F)>();
                foreach (int[] f in faces)
                {
                    V c = default; foreach (int k in f) c += 1.0 / f.Length * p[k];
                    V normal = default; for (int k = 0; k < f.Length; k++) normal += p[f[k]].Cross(p[f[(k + 1) % f.Length]]);
                    double facing = normal.Unit().Dot(e);
                    if (facing <= 0) continue;
                    V[] cut = Outboard([.. f.Select(k => p[k])], y0);
                    if (cut.Length > 2) draw.Add((c.Dot(e), facing, cut));
                }
                foreach (var (_, light, f) in draw.OrderBy(q => q.Depth))
                {
                    int g = (int)(196 + 54 * light);
                    svg.Append("<path d='M").AppendJoin('L', f.Select(q => X(q) + " " + Y(q))).Append(CultureInfo.InvariantCulture, $"Z' fill='rgb({g - 14},{g - 4},{g})' stroke='#1d4e6b' stroke-width='0.35'/>\n");
                }
                void Red(IEnumerable<V> line) => svg.Append("<polyline fill='none' stroke='#d11' stroke-width='2.4' points='").AppendJoin(' ', line.Where(q => q.Y >= y0).Select(q => X(q) + "," + Y(q))).Append("'/>\n");
                if (name == "From the front") { Red(roof); Red(floor); Red(rails[2]); }
                else foreach (V[] line in rails) Red(line);
                svg.Append("</g></svg>\n");
            }
            top += height + 14;
        }
        double bar = 10 * Scale;
        var head = new StringBuilder();
        head.Append(CultureInfo.InvariantCulture, $"<svg xmlns='http://www.w3.org/2000/svg' width='1800' height='{top + 40:0}' font-family='Segoe UI, sans-serif'><rect width='100%' height='100%' fill='white'/>\n");
        for (int m = 0; m < meshes.Count; m++)
            head.Append(CultureInfo.InvariantCulture, $"<text x='{N(m * Column + Margin)}' y='32' font-size='26' font-weight='600'>{meshes[m].Title}</text><text x='{N(m * Column + Margin)}' y='58' font-size='18' fill='#444'>{meshes[m].Note}</text>\n");
        head.Append(svg);
        head.Append(CultureInfo.InvariantCulture, $"<line x1='{N(Margin)}' x2='{N(Margin + bar)}' y1='{N(top + 14)}' y2='{N(top + 14)}' stroke='black' stroke-width='2'/><text x='{N(Margin + bar + 10)}' y='{N(top + 20)}' font-size='17'>10 mm (first two rows)</text><line x1='560' x2='620' y1='{N(top + 14)}' y2='{N(top + 14)}' stroke='#d11' stroke-width='2.4'/><text x='632' y='{N(top + 20)}' font-size='17'>the wing as drawn</text>\n</svg>\n");
        File.WriteAllText(path, head.ToString());
    }
}
