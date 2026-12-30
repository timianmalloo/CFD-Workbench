namespace CfdWorkbench.Core.CfdRun;

/// <summary>What a cell of a structured mesh is, read from its faces.</summary>
public enum StructuredCellKind : byte
{
    /// <summary>Six quads on eight points.</summary>
    Hexahedron,
    /// <summary>Two triangles and three quads on six points: a hexahedron with one edge collapsed.</summary>
    Wedge,
    /// <summary>A hexahedron beside a finer column: its sides are cut by the finer side's points. Measured on its eight corners.</summary>
    CutHexahedron,
    /// <summary>A wedge beside finer columns, or the core's first cell, whose far side they cut. Measured on its six corners.</summary>
    CutWedge,
    /// <summary>No two caps were found: not measured, both values NaN.</summary>
    Other
}

/// <summary>One value per cell: the relative determinant, the scaled Jacobian, and what the cell is.</summary>
public sealed record StructuredDeterminants(StructuredCellKind[] Kind, double[] Relative, double[] Scaled);

/// <summary>
/// The determinant of a structured cell (docs/proof/structured-determinant/README.md holds the source and the choice of formula).
/// <list type="bullet">
/// <item><b>Relative determinant</b>, the "3x3x3 stencil": the Jacobian determinant of the cell's own map at the 27 positions
/// r, s, t = -1, 0, 1, the smallest over the largest in size. 1 for every parallelepiped, at any size, aspect ratio or shear.</item>
/// <item><b>Scaled Jacobian</b>: at each corner, the determinant of the three unit edge vectors; the smallest. 1 only where the edges are
/// square to each other. A wedge's is divided by sin 60 degrees, so an equilateral prism gives 1.</item>
/// </list>
/// Positive is the orientation the mesh's own face normals give, so an inverted cell is negative. Pure; no I/O.
/// </summary>
public static class StructuredDeterminant
{
    private readonly record struct Vec(double X, double Y, double Z)
    {
        public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec operator *(double k, Vec a) => new(k * a.X, k * a.Y, k * a.Z);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public static double Dot(Vec a, Vec b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static double Triple(Vec a, Vec b, Vec c) =>
            a.X * (b.Y * c.Z - b.Z * c.Y) + a.Y * (b.Z * c.X - b.X * c.Z) + a.Z * (b.X * c.Y - b.Y * c.X);
    }

    /// <summary>A point between two cap corners is on the way up while the edge turns less than 60 degrees there.</summary>
    private const double StraightCosine = 0.5;

    /// <summary>A point of a cap of more than four points is on a side, not a corner, while the outline turns less than 45 degrees there.</summary>
    private static readonly double FlatCosine = Math.Cos(Math.PI / 4);

    /// <summary>
    /// Every cell of the mesh, from the points and the connectivity the solver reads. A cut hexahedron with a collapsed corner reads as a cut
    /// wedge, near 1, and only its column tells the two apart: a cut wedge outside the core's first column is refused
    /// (<c>CFD-MESH-DETERMINANT</c>), and so is every cut wedge where the caller gives no columns.
    /// </summary>
    /// <param name="mesh">The points, faces, owners and neighbours.</param>
    /// <param name="columns">Each cell's column and the core's first (<see cref="StructuredWingMeshData.CellColumn"/>, <see cref="StructuredWingMeshData.CoreColumnStart"/>).</param>
    /// <param name="cancellation">Stops the measurement.</param>
    public static StructuredDeterminants Measure(PolyMeshData mesh, (int[] OfCell, int CoreStart)? columns = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var (points, faces, owner, neighbour) = (mesh.Points, mesh.Faces, mesh.Owner, mesh.Neighbour);
        Guard.Require(owner.Length == faces.Length && neighbour.Length <= faces.Length, "CFD-CASE-NONFINITE");
        int cells = 0;
        foreach (int c in owner) cells = Math.Max(cells, c + 1);
        var start = new int[cells + 1];
        foreach (int c in owner) start[c + 1]++;
        foreach (int c in neighbour) if (c >= 0) start[c + 1]++;
        Guard.Require(columns is null || columns.Value.OfCell.Length == cells, "CFD-MESH-DETERMINANT");
        for (int c = 0; c < cells; c++) start[c + 1] += start[c];
        var cellFaces = new int[start[cells]];
        var fill = start[..cells];
        for (int f = 0; f < owner.Length; f++) cellFaces[fill[owner[f]]++] = f;
        for (int f = 0; f < neighbour.Length; f++) if (neighbour[f] >= 0) cellFaces[fill[neighbour[f]]++] = f;

        var result = new StructuredDeterminants(new StructuredCellKind[cells], new double[cells], new double[cells]);
        Parallel.For(0, cells, new ParallelOptions { CancellationToken = cancellation }, c =>
        {
            var own = new int[start[c + 1] - start[c]][];
            for (int k = 0; k < own.Length; k++)
            {
                // Every face as seen from inside the cell: a face's normal points out of its owner.
                int f = cellFaces[start[c] + k];
                own[k] = faces[f];
                if (owner[f] == c) { own[k] = [.. own[k]]; Array.Reverse(own[k]); }
            }
            var (kind, corners) = Corners(own, points);
            result.Kind[c] = kind;
            (result.Relative[c], result.Scaled[c]) = corners is null ? (double.NaN, double.NaN) : Values([.. corners.Select(i => At(points, i))]);
        });
        for (int c = 0; c < cells; c++)
        {
            if (result.Kind[c] != StructuredCellKind.CutWedge || columns is var (ofCell, core) && ofCell[c] == core) continue;
            string where = columns is { } at ? $"in column {at.OfCell[c]}, outside the core's first column {at.CoreStart}" : "and the mesh's columns were not given";
            throw new ContractError("CFD-MESH-DETERMINANT", $"Cell {c} reads as a cut wedge {where}: a cut hexahedron with a collapsed corner reads the same.");
        }
        return result;
    }

    private static Vec At((double X, double Y, double Z)[] points, int i) => new(points[i].X, points[i].Y, points[i].Z);

    /// <summary>
    /// The corners of a cell: its two caps (disjoint faces of three or four points), each corner of one followed along the cell's edges to the
    /// other. In a cut cell several pairs can be followed; the caps are the pair whose edges run straightest.
    /// </summary>
    private static (StructuredCellKind Kind, int[]? Corners) Corners(int[][] faces, (double X, double Y, double Z)[] points)
    {
        var edges = new Dictionary<int, List<int>>();
        void Edge(int a, int b)
        {
            if (!edges.TryGetValue(a, out var to)) edges[a] = to = [];
            if (!to.Contains(b)) to.Add(b);
        }
        foreach (int[] face in faces)
            for (int i = 0; i < face.Length; i++)
            {
                Edge(face[i], face[(i + 1) % face.Length]);
                Edge(face[(i + 1) % face.Length], face[i]);
            }

        if (CutTriangle(faces, edges, points) is { } fan) return (StructuredCellKind.CutWedge, fan);
        int[]? best = null;
        double straightest = StraightCosine;
        for (int a = 0; a < faces.Length; a++)
            for (int b = a + 1; b < faces.Length; b++)
            {
                if (faces[a].Length is not (3 or 4) || faces[b].Length != faces[a].Length || faces[a].Any(faces[b].Contains)) continue;
                var (top, cosine) = Follow(faces[a], faces[b], edges, points);
                if (top is null || !(cosine > straightest)) continue;
                (best, straightest) = ([.. faces[a], .. top], cosine);
            }
        if (best is null) return (StructuredCellKind.Other, null);
        bool whole = edges.Count == best.Length, wedge = best.Length == 6;
        return (whole ? wedge ? StructuredCellKind.Wedge : StructuredCellKind.Hexahedron
            : wedge ? StructuredCellKind.CutWedge : StructuredCellKind.CutHexahedron, best);
    }

    /// <summary>
    /// The six corners of a cell whose two caps are triangles with cut sides: the only two faces of more than four points, disjoint, three
    /// corners each. Null for every other cell. A four-sided cap with a corner within 45 degrees of straight would read as a triangle here;
    /// <see cref="Measure"/> refuses one of these cells outside the core's first column.
    /// </summary>
    private static int[]? CutTriangle(int[][] faces, Dictionary<int, List<int>> edges, (double X, double Y, double Z)[] points)
    {
        int[][] caps = [.. faces.Where(f => f.Length > 4)];
        if (caps.Length != 2 || caps[0].Length != caps[1].Length || caps[0].Any(caps[1].Contains)) return null;
        int[] Turning(int[] cap) => [.. cap.Where((at, i) =>
        {
            Vec back = At(points, at) - At(points, cap[(i + cap.Length - 1) % cap.Length]), on = At(points, cap[(i + 1) % cap.Length]) - At(points, at);
            return Vec.Dot(back, on) < FlatCosine * back.Length * on.Length;
        })];
        int[] bottom = Turning(caps[0]), top = Turning(caps[1]);
        if (bottom.Length != 3 || top.Length != 3) return null;
        int[] above = [.. bottom.Select(at => edges[at].Find(to => top.Contains(to)))];
        return bottom.Select((at, i) => edges[at].Contains(above[i])).All(met => met) && above.Distinct().Count() == 3 ? [.. bottom, .. above] : null;
    }

    /// <summary>The corner of <paramref name="top"/> above each corner of <paramref name="bottom"/>, and the least cosine between two steps of one edge; null when a point is missed or met twice.</summary>
    private static (int[]? Above, double Cosine) Follow(int[] bottom, int[] top, Dictionary<int, List<int>> edges, (double X, double Y, double Z)[] points)
    {
        var above = new int[bottom.Length];
        var met = new HashSet<int>(bottom);
        double least = 1;
        for (int i = 0; i < bottom.Length; i++)
        {
            int previous = -1, at = bottom[i];
            while (!top.Contains(at))
            {
                int next = -1;
                double straight = double.NegativeInfinity;
                foreach (int to in edges[at])
                {
                    if (met.Contains(to)) continue;
                    double cosine = 1;
                    if (previous >= 0)
                    {
                        Vec back = At(points, at) - At(points, previous), on = At(points, to) - At(points, at);
                        cosine = Vec.Dot(back, on) / (back.Length * on.Length);
                    }
                    else if (next >= 0) return (null, 0);
                    if (cosine > straight) (next, straight) = (to, cosine);
                }
                if (next < 0) return (null, 0);
                least = Math.Min(least, straight);
                met.Add(next);
                (previous, at) = (at, next);
            }
            above[i] = at;
        }
        bool ordered = true;
        for (int i = 0; i < above.Length; i++) ordered &= edges[above[i]].Contains(above[(i + 1) % above.Length]);
        return ordered && above.Distinct().Count() == above.Length && met.Count == edges.Count ? (above, least) : (null, 0);
    }

    /// <summary>Both values of a hexahedron (eight corners) or a wedge (six): the lower cap counter-clockwise seen from above, then the corner above each.</summary>
    private static (double Relative, double Scaled) Values(Vec[] p)
    {
        int n = p.Length / 2;
        double least = double.PositiveInfinity, largest = 0;
        // The positions in the cap: a square's corners, edge middles and centre; a triangle's corners and edge middles.
        (double R, double S)[] cap = n == 4
            ? [(-1, -1), (0, -1), (1, -1), (-1, 0), (0, 0), (1, 0), (-1, 1), (0, 1), (1, 1)]
            : [(0, 0), (0.5, 0), (1, 0), (0, 0.5), (0.5, 0.5), (0, 1)];
        foreach (var (r, s) in cap)
            foreach (double t in (double[])[-1, 0, 1])
            {
                double low = 0.5 * (1 - t), high = 0.5 * (1 + t);
                Vec Mean(int i) => low * p[i] + high * p[i + n];
                Vec Rise(int i) => 0.5 * (p[i + n] - p[i]);
                Vec dr, ds, dt;
                if (n == 4)
                {
                    dr = 0.25 * ((1 - s) * (Mean(1) - Mean(0)) + (1 + s) * (Mean(2) - Mean(3)));
                    ds = 0.25 * ((1 - r) * (Mean(3) - Mean(0)) + (1 + r) * (Mean(2) - Mean(1)));
                    dt = 0.25 * ((1 - r) * (1 - s) * Rise(0) + (1 + r) * (1 - s) * Rise(1) + (1 + r) * (1 + s) * Rise(2) + (1 - r) * (1 + s) * Rise(3));
                }
                else
                {
                    dr = Mean(1) - Mean(0);
                    ds = Mean(2) - Mean(0);
                    dt = (1 - r - s) * Rise(0) + r * Rise(1) + s * Rise(2);
                }
                double det = Vec.Triple(dr, ds, dt);
                least = Math.Min(least, det);
                largest = Math.Max(largest, Math.Abs(det));
            }

        double scaled = double.PositiveInfinity;
        for (int i = 0; i < p.Length; i++)
        {
            int layer = i < n ? 0 : n, k = i - layer, other = i < n ? i + n : i - n;
            Vec on = p[layer + (k + 1) % n] - p[i], back = p[layer + (k + n - 1) % n] - p[i], up = p[other] - p[i];
            double size = on.Length * back.Length * up.Length;
            scaled = Math.Min(scaled, size > 0 ? (i < n ? 1 : -1) * Vec.Triple(on, back, up) / size : 0);
        }
        if (n == 3) scaled /= Math.Sin(Math.PI / 3);
        return (largest > 0 ? least / largest : 0, scaled);
    }
}
