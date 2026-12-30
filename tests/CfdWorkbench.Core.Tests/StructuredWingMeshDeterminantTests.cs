using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>The determinant of a structured cell against values worked by hand (docs/proof/structured-determinant).</summary>
internal static class StructuredWingMeshDeterminantTests
{
    internal static void Run()
    {
        Check("StructuredDeterminant_Cube_IsOneAtEverySizeAndAspect", Cube);
        Check("StructuredDeterminant_ShearedTaperedTwistedInverted_HandValues", HandValues);
        Check("StructuredDeterminant_WedgeCutAndUnknownCells_CountedAndNamed", Kinds);
        if (Asked) Check("StructuredDeterminant_PublishedMeshes_OptIn", Published);
        else Console.WriteLine("SKIP StructuredDeterminant_PublishedMeshes_OptIn set CFDW_MESH_SURVEY=determinant (docs/proof/structured-determinant/measure.sh)");
    }

    /// <summary>Opt-in: every pinned mesh, and the published meshes no pin holds, print their determinants. It measures; it asserts no floor.</summary>
    internal static bool Asked => MeshSurvey.Cells == "determinant";

    /// <summary>Opt-in, with <see cref="Asked"/>: a folder (out of git) where every measured mesh is also written, for OpenFOAM's own checkMesh (cells.sh).</summary>
    private static readonly string? s_cases = Environment.GetEnvironmentVariable("CFDW_MESH_CASES");

    /// <summary>
    /// The published runs' meshes: the example's are pins, and the tapered wing's (docs/proof/fr077-speed-range/tapered.foil) are measured
    /// here. The example's is measured from its written polyMesh too, and must read the same in every cell.
    /// </summary>
    private static void Published()
    {
        string root = PlacementTests.RepoRoot();
        byte[] tapered = File.ReadAllBytes(Path.Combine(root, "docs", "proof", "fr077-speed-range", "tapered.foil"));
        foreach (double um in new[] { 1.4, 1.25, 1.15, 1.0 })
            Report(FormattableString.Invariant($"tapered.foil {um:0.00} um"), StructuredWingMesh.Build(tapered, um * 1e-6, new DomainExtents()));

        byte[] example = File.ReadAllBytes(Path.Combine(root, "src", "CfdWorkbench.Desktop", "Assets", "example.foil"));
        var mesh = StructuredWingMesh.Build(example, 1.4e-6, new DomainExtents());
        var files = new Dictionary<string, MemoryStream>();
        StructuredWingMesh.Write(mesh, name => new StreamWriter(files[name] = new MemoryStream()));
        StreamReader Open(string name) => new(new MemoryStream(files[name].ToArray()));
        using var points = Open("points");
        using var faces = Open("faces");
        using var owner = Open("owner");
        using var neighbour = Open("neighbour");
        var written = PolyMeshProbe.Read(points, faces, owner, neighbour, "") ?? throw new InvalidOperationException("the written polyMesh was not read");
        StructuredDeterminants a = StructuredDeterminant.Measure(Data(mesh), Columns(mesh)), b = StructuredDeterminant.Measure(written, Columns(mesh));
        if (!a.Kind.SequenceEqual(b.Kind) || !a.Relative.SequenceEqual(b.Relative) || !a.Scaled.SequenceEqual(b.Scaled))
            throw new InvalidOperationException("the written polyMesh reads otherwise than the mesh in memory");
        Console.WriteLine($"DET-WRITTEN example: {a.Kind.Length} cells, the same kind and the same two values from the written polyMesh");
    }

    private static (int[] OfCell, int CoreStart) Columns(StructuredWingMeshData mesh) => (mesh.CellColumn, mesh.CoreColumnStart);

    private static PolyMeshData Data(StructuredWingMeshData mesh)
    {
        var points = new (double, double, double)[mesh.Points];
        for (int i = 0; i < points.Length; i++) points[i] = (mesh.X[i], mesh.Y[i], mesh.Z[i]);
        var faces = new int[mesh.Faces][];
        for (int f = 0; f < faces.Length; f++) faces[f] = mesh.FaceNodes[mesh.FaceStart[f]..mesh.FaceStart[f + 1]];
        return new PolyMeshData(points, faces, mesh.Owner, mesh.Neighbour, "");
    }

    /// <summary>The measurement of one mesh as Markdown table rows: DET-MESH the whole mesh under 0.30 and 0.15, DET-KIND by kind of cell, DET-WHERE by place, DET-LEAST the lowest cell of each kind.</summary>
    internal static void Report(string name, StructuredWingMeshData mesh)
    {
        if (!Asked) return;
        var data = Data(mesh);
        var m = StructuredDeterminant.Measure(data, Columns(mesh));
        var (volume, centre) = Cells(data, m.Kind.Length);
        double all = volume.Sum();
        static string I(FormattableString f) => FormattableString.Invariant(f);
        string Share(IEnumerable<int> of) { int[] c = [.. of]; return I($"{c.Length} | {100 * c.Sum(i => volume[i]) / all:0.00E0} %"); }
        string Under(double limit)
        {
            int[] c = [.. Enumerable.Range(0, m.Kind.Length).Where(i => m.Relative[i] < limit)];
            return I($"{c.Length} | {100.0 * c.Length / m.Kind.Length:0.00E0} % | {100 * c.Sum(i => volume[i]) / all:0.00E0} %");
        }
        Console.WriteLine(I($"DET-MESH | {name} | {m.Kind.Length} | {Under(0.30)} | {Under(0.15)} |"));
        if (s_cases is { Length: > 0 }) WriteCase(Path.Combine(s_cases, name.Replace(' ', '-')), mesh, data, m, volume, centre);
        foreach (var kind in Enum.GetValues<StructuredCellKind>())
        {
            int[] cells = [.. Enumerable.Range(0, m.Kind.Length).Where(c => m.Kind[c] == kind)];
            if (cells.Length == 0) { if (kind == StructuredCellKind.Other) Console.WriteLine(I($"DET-KIND | {name} | not measured (Other) | 0 |")); continue; }
            if (kind == StructuredCellKind.Other) { Console.WriteLine(I($"DET-KIND | {name} | not measured (Other) | {cells.Length} |")); continue; }
            int least = cells.MinBy(c => m.Relative[c]);
            Console.WriteLine(I($"DET-KIND | {name} | {kind} | {cells.Length} | {m.Relative[least]:0.0000} | {cells.Average(c => m.Relative[c]):0.0000} | {Share(cells.Where(c => m.Relative[c] < 0.15))} | {Share(cells.Where(c => m.Relative[c] <= 0.30))} | {cells.Min(c => m.Scaled[c]):0.0000} | {cells.Average(c => m.Scaled[c]):0.0000} |"));
            if (kind == StructuredCellKind.CutWedge) Console.WriteLine($"DET-FAN | {name} | columns {string.Join(' ', cells.Select(c => mesh.CellColumn[c]).Distinct())} (the core starts at {mesh.CoreColumnStart}) |");
            Console.WriteLine(I($"DET-LEAST | {name} | {kind} | {m.Relative[least]:0.0000} | {Place(mesh, centre[least], mesh.CellColumn[least])} | x {centre[least].X * 1e3:0.###}, y {centre[least].Y * 1e3:0.###}, z {centre[least].Z * 1e3:0.###} mm |"));
        }
        foreach (var at in Enumerable.Range(0, m.Kind.Length).Where(c => m.Relative[c] <= 0.30)
            .GroupBy(c => (Kind: m.Kind[c], Place: Place(mesh, centre[c], mesh.CellColumn[c]))).OrderBy(g => g.Key.Kind).ThenByDescending(g => g.Count()))
            Console.WriteLine(I($"DET-WHERE | {name} | {at.Key.Kind} | {at.Key.Place} | {at.Count()} | {at.Count(c => m.Relative[c] < 0.15)} | {at.Min(c => m.Relative[c]):0.0000} |"));
    }

    /// <summary>
    /// The mesh as a polyMesh, and low-cells.txt: one row for every cell under 0.30, with its determinant, volume, number of faces on the wing,
    /// centre, place and internal faces. The faces index the face fields that checkMesh writes.
    /// </summary>
    private static void WriteCase(string folder, StructuredWingMeshData mesh, PolyMeshData data, StructuredDeterminants m, double[] volume, (double X, double Y, double Z)[] centre)
    {
        string poly = Path.Combine(folder, "constant", "polyMesh");
        Directory.CreateDirectory(poly);
        StructuredWingMesh.Write(mesh, file => new StreamWriter(Path.Combine(poly, file)));
        var wall = mesh.Patches.Single(p => p.Name == "wing");
        var low = Enumerable.Range(0, m.Kind.Length).Where(c => m.Relative[c] < 0.30).ToDictionary(c => c, _ => (Inner: new List<int>(), Wall: 0));
        for (int f = 0; f < data.Faces.Length; f++)
        {
            bool inner = f < data.Neighbour.Length;
            if (low.TryGetValue(data.Owner[f], out var own))
            {
                if (inner) own.Inner.Add(f);
                else if (f >= wall.Start && f < wall.Start + wall.Count) low[data.Owner[f]] = own with { Wall = own.Wall + 1 };
            }
            if (inner && low.TryGetValue(data.Neighbour[f], out var other)) other.Inner.Add(f);
        }
        using var rows = new StreamWriter(Path.Combine(folder, "low-cells.txt")) { NewLine = "\n" };
        rows.WriteLine("cell|D|volume m3|faces on the wing|x m|y m|z m|place|internal faces");
        foreach (var (c, (inner, onWall)) in low.OrderBy(e => e.Key))
            rows.WriteLine(FormattableString.Invariant($"{c}|{m.Relative[c]:R}|{volume[c]:R}|{onWall}|{centre[c].X:R}|{centre[c].Y:R}|{centre[c].Z:R}|{Place(mesh, centre[c], mesh.CellColumn[c])}|{string.Join(' ', inner)}"));
    }

    /// <summary>Each cell's volume, by fans over its faces, and the mean of its face centres.</summary>
    private static (double[] Volume, (double X, double Y, double Z)[] Centre) Cells(PolyMeshData mesh, int cells)
    {
        var p = mesh.Points;
        var (volume, sum, count, origin) = (new double[cells], new (double X, double Y, double Z)[cells], new int[cells], new int[cells]);
        Array.Fill(origin, -1);
        for (int f = 0; f < mesh.Faces.Length; f++)
        {
            int[] face = mesh.Faces[f];
            (double X, double Y, double Z) mid = (face.Average(i => p[i].X), face.Average(i => p[i].Y), face.Average(i => p[i].Z));
            void Add(int c, double sign)
            {
                if (origin[c] < 0) origin[c] = face[0];
                sum[c] = (sum[c].X + mid.X, sum[c].Y + mid.Y, sum[c].Z + mid.Z);
                count[c]++;
                var o = p[origin[c]];
                for (int k = 1; k + 1 < face.Length; k++)
                {
                    var (a, b, d) = (p[face[0]], p[face[k]], p[face[k + 1]]);
                    double ax = a.X - o.X, ay = a.Y - o.Y, az = a.Z - o.Z, bx = b.X - o.X, by = b.Y - o.Y, bz = b.Z - o.Z, dx = d.X - o.X, dy = d.Y - o.Y, dz = d.Z - o.Z;
                    volume[c] += sign * (ax * (by * dz - bz * dy) + ay * (bz * dx - bx * dz) + az * (bx * dy - by * dx)) / 6;
                }
            }
            Add(mesh.Owner[f], 1);
            if (f < mesh.Neighbour.Length && mesh.Neighbour[f] >= 0) Add(mesh.Neighbour[f], -1);
        }
        return (volume, [.. sum.Select((s, c) => (s.X / count[c], s.Y / count[c], s.Z / count[c]))]);
    }

    /// <summary>Where a cell sits. The first that holds: far field (over 0.1 m from the wing's box), wake, the tip's leading-edge corner, the core past the tip, and the leading edge, trailing edge or middle of the C-grid.</summary>
    private static string Place(StructuredWingMeshData mesh, (double X, double Y, double Z) at, int column)
    {
        var w = WingOf(mesh);
        if (at.X < w.MinX - 0.1 || at.X > w.MaxX + 0.1 || at.Y > w.Tip + 0.1 || at.Z < w.MinZ - 0.1 || at.Z > w.MaxZ + 0.1) return "far field";
        int k = Array.BinarySearch(w.Y, Math.Min(at.Y, w.Tip));
        if (k < 0) k = Math.Min(~k, w.Y.Length - 1);
        double chord = w.Trailing[k] - w.Leading[k], along = (at.X - w.Leading[k]) / chord;
        string side = at.Y > w.Tip ? "past the tip" : "on the span";
        double corner = Math.Sqrt(Math.Pow(at.X - w.Leading[^1], 2) + Math.Pow(at.Z - w.TipLeadingZ, 2));
        if (Math.Abs(at.Y - w.Tip) <= 5e-4 && corner <= 0.06 * (w.Trailing[^1] - w.Leading[^1])) return "tip leading-edge corner, " + side;
        if (column >= mesh.CoreColumnStart) return along > 0.9 ? "tip core, aft tenth" : along < 0.1 ? "tip core, front tenth" : "tip core, middle";
        int tangential = column / mesh.RadialCells, around = mesh.CoreColumnStart / mesh.RadialCells, wake = (around - (mesh.WallNodesPerSection - 1)) / 2;
        if (tangential < wake || tangential >= around - wake) return "wake, " + side;
        return (along > 0.95 ? "trailing edge, " : along < 0.05 ? "leading edge, " : "mid-chord, ") + side;
    }

    private sealed record WingBox(double MinX, double MaxX, double MinZ, double MaxZ, double Tip, double[] Y, double[] Leading, double[] Trailing, double TipLeadingZ);

    private static (StructuredWingMeshData Mesh, WingBox Box)? s_wing;

    /// <summary>The wing's box and its leading and trailing edge at each station, from the wall nodes; kept for the mesh last asked.</summary>
    private static WingBox WingOf(StructuredWingMeshData mesh)
    {
        if (s_wing is { } held && ReferenceEquals(held.Mesh, mesh)) return held.Box;
        var wall = mesh.Patches.Single(p => p.Name == "wing");
        int[] nodes = [.. mesh.FaceNodes[mesh.FaceStart[wall.Start]..mesh.FaceStart[wall.Start + wall.Count]].Distinct()];
        var stations = nodes.GroupBy(n => mesh.Y[n]).OrderBy(g => g.Key).ToArray();
        int tipLeading = stations[^1].MinBy(n => mesh.X[n]);
        var box = new WingBox(nodes.Min(n => mesh.X[n]), nodes.Max(n => mesh.X[n]), nodes.Min(n => mesh.Z[n]), nodes.Max(n => mesh.Z[n]), stations[^1].Key,
            [.. stations.Select(s => s.Key)], [.. stations.Select(s => s.Min(n => mesh.X[n]))], [.. stations.Select(s => s.Max(n => mesh.X[n]))], mesh.Z[tipLeading]);
        s_wing = (mesh, box);
        return box;
    }

    private static readonly (double X, double Y)[] Square = [(0, 0), (1, 0), (1, 1), (0, 1)];

    /// <summary>One prism cell: a cap at z = 0, the same cap at z = <paramref name="height"/> after <paramref name="move"/>. Every face points out of the cell, which owns it.</summary>
    private static PolyMeshData Prism((double X, double Y)[] cap, double height = 1, Func<double, double, (double X, double Y)>? move = null, bool mirrored = false)
    {
        int n = cap.Length;
        var top = cap.Select(p => move?.Invoke(p.X, p.Y) ?? p);
        double sign = mirrored ? -1 : 1;
        (double, double, double)[] points = [.. cap.Select(p => (sign * p.X, p.Y, 0.0)), .. top.Select(p => (sign * p.X, p.Y, height))];
        int[][] faces =
        [
            [.. Enumerable.Range(0, n).Reverse()], [.. Enumerable.Range(n, n)],
            .. Enumerable.Range(0, n).Select(i => new[] { i, (i + 1) % n, n + (i + 1) % n, n + i })
        ];
        return new PolyMeshData(points, faces, new int[faces.Length], [], "");
    }

    private static void Expect(string what, PolyMeshData mesh, StructuredCellKind kind, double relative, double scaled)
    {
        var m = StructuredDeterminant.Measure(mesh, ([0], 0));
        if (m.Kind[0] != kind || !(Math.Abs(m.Relative[0] - relative) <= 1e-12) || !(Math.Abs(m.Scaled[0] - scaled) <= 1e-12))
            throw new InvalidOperationException(FormattableString.Invariant(
                $"{what}: expected {kind}, relative {relative}, scaled {scaled}; actual {m.Kind[0]}, {m.Relative[0]:R}, {m.Scaled[0]:R}"));
    }

    private static void Cube()
    {
        Expect("a unit cube", Prism(Square), StructuredCellKind.Hexahedron, 1, 1);
        Expect("a cube of side 2", Prism([(0, 0), (2, 0), (2, 2), (0, 2)], 2), StructuredCellKind.Hexahedron, 1, 1);
        // The layer cell OpenFOAM's own cell determinant refuses for its aspect ratio alone (ADR-0012, DR-F3-1).
        Expect("a slab 1000 times as wide as it is high", Prism(Square, 1e-3), StructuredCellKind.Hexahedron, 1, 1);
    }

    private static void HandValues()
    {
        // The top slides by its own height: a parallelepiped, one determinant everywhere, so the relative value is 1. The upright edge is
        // (1, 0, 1), of length sqrt 2, so every corner's unit edges span 1 / sqrt 2.
        Expect("sheared by 45 degrees", Prism(Square, move: (x, y) => (x + 1, y)), StructuredCellKind.Hexahedron, 1, 1 / Math.Sqrt(2));

        // A cap whose far side is half as long: the determinant follows the width, 1 at y = 0 and 0.5 at y = 1. The slant edge is (-0.5, 1), of
        // length sqrt 1.25, and spans 1 / sqrt 1.25 with either side it meets.
        Expect("tapered to half", Prism([(0, 0), (1, 0), (0.5, 1), (0, 1)]), StructuredCellKind.Hexahedron, 0.5, 1 / Math.Sqrt(1.25));

        // The top turned by 90 degrees about the axis. At every corner the cap is a unit square and the rise is 1: determinant 1 at all eight.
        // Half way up the cap has shrunk by cos 45 degrees in both directions: 0.5. Only the middle positions see it. A corner's upright edge
        // runs one side along and 1 up, so sqrt 2 long: 1 / sqrt 2.
        Expect("top turned by 90 degrees", Prism([(-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)], move: (x, y) => (-y, x)),
            StructuredCellKind.Hexahedron, 0.5, 1 / Math.Sqrt(2));

        // The corner (1, 1) pushed in to (0.25, 0.25), past the diagonal. The determinant at the four corners is 1 at (0, 0), 0.25 at both
        // neighbours, and at the pushed corner (0.25, -0.75) x (-0.75, 0.25) = 0.0625 - 0.5625 = -0.5. Its unit edges: -0.5 / 0.625 = -0.8.
        Expect("one corner pushed through", Prism([(0, 0), (1, 0), (0.25, 0.25), (0, 1)]), StructuredCellKind.Hexahedron, -0.5, -0.8);

        // A mirrored cube with the faces' order kept: every determinant is the cube's, negative.
        Expect("inside out", Prism(Square, mirrored: true), StructuredCellKind.Hexahedron, -1, -1);
    }

    private static void Kinds()
    {
        // A right triangle's corners span sin 90, sin 45, sin 45; over sin 60.
        Expect("a wedge", Prism([(0, 0), (1, 0), (0, 1)]), StructuredCellKind.Wedge, 1, Math.Sqrt(0.5) / Math.Sqrt(0.75));

        // The unit cube beside a column twice as fine: the side x = 1 is two faces, and the sides that meet it carry its middle points 8 and 9.
        var cube = Prism(Square);
        (double, double, double)[] points = [.. cube.Points, (1, 0, 0.5), (1, 1, 0.5)];
        int[][] faces = [[3, 2, 1, 0], [4, 5, 6, 7], [0, 1, 8, 5, 4], [1, 2, 9, 8], [8, 9, 6, 5], [2, 3, 7, 6, 9], [3, 0, 4, 7]];
        Expect("a cube beside a finer column", new PolyMeshData(points, faces, new int[7], [], ""), StructuredCellKind.CutHexahedron, 1, 1);

        // The core's first cell: a triangle whose far side is cut by the columns along the blunt trailing edge. It is the wedge above, not a
        // four-sided cell with a straight corner, which would read near 0.
        Expect("a wedge beside three finer columns", Prism([(0, 0), (1, 0), (2 / 3.0, 1 / 3.0), (1 / 3.0, 2 / 3.0), (0, 1)]),
            StructuredCellKind.CutWedge, 1, Math.Sqrt(0.5) / Math.Sqrt(0.75));
        // The same with the far side of an equilateral one bent outward by 34 degrees in its middle (the meshes have up to 32): still three corners.
        double h = Math.Sqrt(0.75), out1 = (h + 1.02) / 2;
        Expect("a wedge whose far side bends", Prism([(0, 0), (h, -0.5), (out1, -0.25), (1.02, 0), (out1, 0.25), (h, 0.5)]), StructuredCellKind.CutWedge, 1, 1);

        // A pyramid has no second cap: it is named, not skipped and not given a number.
        var pyramid = StructuredDeterminant.Measure(new PolyMeshData([(0, 0, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0), (0.5, 0.5, 1)],
            [[3, 2, 1, 0], [0, 1, 4], [1, 2, 4], [2, 3, 4], [3, 0, 4]], new int[5], [], ""));
        if (pyramid.Kind[0] != StructuredCellKind.Other || !double.IsNaN(pyramid.Relative[0]) || !double.IsNaN(pyramid.Scaled[0]))
            throw new InvalidOperationException($"a pyramid reads {pyramid.Kind[0]}, {pyramid.Relative[0]}");

        // Two cubes that share a face: the second one sees the face from its other side and is not inside out.
        var two = StructuredDeterminant.Measure(new PolyMeshData(
            [.. cube.Points, (0, 0, 2), (1, 0, 2), (1, 1, 2), (0, 1, 2)],
            [[4, 5, 6, 7], [3, 2, 1, 0], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7],
                [8, 9, 10, 11], [4, 5, 9, 8], [5, 6, 10, 9], [6, 7, 11, 10], [7, 4, 8, 11]],
            [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1], [1], ""));
        if (two.Relative is not [1, 1]) throw new InvalidOperationException($"two cubes read {string.Join(", ", two.Relative)}");

        // A cut cube with the corner (0, 1) pushed in onto the line between its neighbours reads as a wedge, 1. Only its column tells it apart.
        var collapsedMesh = Prism([(0, 0), (1, 0), (1, 0.5), (1, 1), (0.5, 0.5)]);
        void Refused(string what, (int[] OfCell, int CoreStart)? columns)
        {
            string read;
            try { read = FormattableString.Invariant($"a determinant of {StructuredDeterminant.Measure(collapsedMesh, columns).Relative[0]}"); }
            catch (ContractError e) when (e.Code == "CFD-MESH-DETERMINANT") { read = "refused"; }
            if (read != "refused") throw new InvalidOperationException($"{what}: expected refused; actual {read}");
        }
        Refused("a cut wedge measured by a caller that gives no columns", null);
        Refused("a cut wedge outside the core's first column", ([3], 7));
        Refused("a cut wedge with the columns of another mesh", ([7, 7], 7));
        var collapsed = StructuredDeterminant.Measure(collapsedMesh, ([7], 7));
        if (collapsed.Kind[0] != StructuredCellKind.CutWedge) throw new InvalidOperationException($"a cut cube with a collapsed corner reads {collapsed.Kind[0]}");
    }
}
