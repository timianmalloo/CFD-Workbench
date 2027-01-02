using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The mesher for wings whose tip closes (FR-376, docs/design/closing-tip-mesher.md): hexahedra alone, with wall layers that run round the rim of the
/// wing and over the flat tip face, and a wake turned to the flow. The drawn outline is kept; the edges are rounded by <see cref="EdgeRadiusMm"/>.
/// Pure; no I/O. <see cref="StructuredWingMesh.Write"/> writes the result, and the mesh gate measures the written mesh as for every other route.
/// The arithmetic is that of docs/proof/closing-tip-mesh/mesher, which made the mesh that was solved first; a check holds its five files by hash.
/// </summary>
public static class ClosingTipMesh
{
    /// <summary>The revision of the nodes: it goes up with every change that moves one.</summary>
    public const int Revision = 1;

    /// <summary>The radius (mm) with which the mesh rounds the trailing edge and the edges of the flat tip face, at the most: where the face runs out it takes less. The foil itself is not changed.</summary>
    public const double EdgeRadiusMm = 0.04;

    /// <summary>The smallest wing that it takes: the outer 60 mm of each side are the tip's, and the face of the tip carries the core's corners.</summary>
    private const double LeastHalfSpanMm = 60, LeastTipChordMm = 1;

    /// <summary>The longest list of a mesh of hexahedra holds four nodes for each face, and a cell has three faces of its own.</summary>
    internal const double NodesACell = 12;

    /// <summary>
    /// Whether anybody may choose this mesher. Nobody may, also not as an experiment, until its last slice (docs/design/closing-tip-mesher-slices.md):
    /// it is no setting, and every entry that learns to name the mesher asks here first. Below it a case of this mesher can be made and run, as the checks do.
    /// </summary>
    public static bool Offered => false;

    /// <summary>The corners of a hexahedron's six faces, each seen from outside.</summary>
    private static readonly int[] FaceCorners = [3, 2, 1, 0, 4, 5, 6, 7, 0, 1, 5, 4, 1, 2, 6, 5, 2, 3, 7, 6, 3, 0, 4, 7];

    /// <summary>What lies beyond a face that no second cell has; the patches stand in the order in which the mesh files hold them.</summary>
    private const int Wall = -1, Symmetry = -2, FarField = -3, Unmatched = int.MinValue;

    private static readonly (string Name, string Type, int Tag)[] PatchTags = [("wing", "wall", Wall), ("symmetry", "symmetryPlane", Symmetry), ("farfield", "patch", FarField)];

    /// <summary>
    /// Meshes the wing, or refuses it with <c>CFD-MESH-TIP</c> where the tip gives no mesh without a folded cell. <paramref name="wakeAngleDegrees"/>:
    /// the angle of attack, by which the wake's cells are turned. Seven seconds and 1.7 GB for the solved wing on 20 processors.
    /// </summary>
    public static StructuredWingMeshData Build(byte[] source, double firstLayerHeightMeters, DomainExtents domain, double wakeAngleDegrees, CancellationToken cancellation = default) =>
        Make(source, firstLayerHeightMeters, domain, wakeAngleDegrees, new ClosingTipWork(cancellation));

    internal static StructuredWingMeshData Make(byte[] source, double firstLayerHeightMeters, DomainExtents domain, double wakeAngleDegrees, ClosingTipWork work)
    {
        ArgumentNullException.ThrowIfNull(domain);
        double[] sizes = [domain.UpstreamChords, domain.DownstreamChords, domain.LateralHalfSpans, domain.VerticalChords];
        Guard.Require(sizes.All(v => double.IsFinite(v) && v > 0) && double.IsFinite(wakeAngleDegrees), "CFD-CASE-NONFINITE");
        var (wing, surface) = WallOf(source, firstLayerHeightMeters, work);
        double firstCell = FirstCell(firstLayerHeightMeters);
        var fronts = ClosingTipLayers.March(surface, firstCell, work);
        var volume = ClosingTipVolume.Build(wing, surface, fronts, domain, wakeAngleDegrees, firstCell, work);
        RequireNoInvertedCell(volume.Points, volume.Cells, wing.Half, work);
        int[] beyond = Neighbours(volume, work);
        ClosingTipFaces.Require(volume.Points, volume.Cells, beyond, work);
        return Assemble(volume, beyond, surface, wing.Chord(wing.Half), firstCell, work);
    }

    /// <summary>The height of the first cell (mm); the product asks by the height of its centre (m).</summary>
    private static double FirstCell(double firstLayerHeightMeters) => 2e3 * firstLayerHeightMeters;

    /// <summary>The wall alone: the drawing with its rounded edges and the quads on it, or the refusal of a wing that gives none.</summary>
    internal static (ClosingTipWing Wing, ClosingTipSurface Surface) WallOf(byte[] source, double firstLayerHeightMeters, ClosingTipWork work)
    {
        ArgumentNullException.ThrowIfNull(source);
        Guard.Require(double.IsFinite(firstLayerHeightMeters) && firstLayerHeightMeters > 0, "CFD-CASE-NONFINITE");
        double firstCell = FirstCell(firstLayerHeightMeters);
        if (!(ClosingTipLayers.Levels(firstCell) > 1)) throw Refused("its first cell is thicker than its wall layers");
        var wing = new ClosingTipWing(source, work.Cancellation);
        double tipChord = wing.Chord(wing.Half);
        if (!(wing.Half >= LeastHalfSpanMm)) throw Refused(string.Create(CultureInfo.InvariantCulture, $"it needs a half span of at least {LeastHalfSpanMm} mm"));
        if (!(tipChord >= LeastTipChordMm)) throw Refused(string.Create(CultureInfo.InvariantCulture, $"it needs a tip chord of at least {LeastTipChordMm} mm"));
        var surface = ClosingTipSurface.Build(wing, firstCell, work);
        if (surface.FoldedQuads() is > 0 and int folded) throw Refused(string.Create(CultureInfo.InvariantCulture, $"{folded} cells of its surface mesh fold"));
        return (wing, surface);
    }

    /// <summary>The one refusal of this mesher: the tip, and why.</summary>
    internal static ContractError Refused(string why) => new("CFD-MESH-TIP", $"The closing-tip mesher makes no mesh of this wing: {why}.");

    /// <summary>A cell is whole when each of its eight corners opens outward and its volume is positive. A coordinate that is no number fails both.</summary>
    internal static void RequireNoInvertedCell(MeshVector[] points, int[] cells, double half, ClosingTipWork work)
    {
        int inverted = 0;
        double from = double.MaxValue;      // the nearest one to the tip, mm inboard
        var gate = new Lock();
        work.Each(cells.Length / 8, c =>
        {
            ReadOnlySpan<int> cell = cells.AsSpan(8 * c, 8);
            if (LeastCorner(points, cell) > 0 && VolumeOf(points, cell) > 0) return;
            lock (gate)
            {
                inverted++;
                from = Math.Min(from, Math.Abs(half - points[cell[0]].Y));
            }
        });
        if (inverted > 0) throw Refused(string.Create(CultureInfo.InvariantCulture, $"{inverted} cells are folded, the nearest {from:0.0} mm from the plane of the tip"));
    }

    /// <summary>The least of the eight corners' volumes, of edges of length 1: 1 at a square corner, 0 where three edges lie in one plane.</summary>
    private static double LeastCorner(MeshVector[] points, ReadOnlySpan<int> cell)
    {
        double least = 1;
        for (int e = 0; e < 4; e++)
        {
            MeshVector rise = (points[cell[4 + e]] - points[cell[e]]).Unit();
            for (int layer = 0; layer < 8; layer += 4)
            {
                MeshVector corner = points[cell[layer + e]];
                MeshVector a = (points[cell[layer + (e + 1) % 4]] - corner).Unit(), b = (points[cell[layer + (e + 3) % 4]] - corner).Unit();
                least = Math.Min(least, a.Cross(b).Dot(rise));
            }
        }
        return least;
    }

    /// <summary>The volume by the cell's faces, each cut into four triangles at the mean of its corners, as OpenFOAM cuts them.</summary>
    private static double VolumeOf(MeshVector[] points, ReadOnlySpan<int> cell)
    {
        MeshVector origin = points[cell[0]];      // near the cell, so that no digit is lost far from the wing's root
        double six = 0;
        for (int face = 0; face < 24; face += 4)
        {
            MeshVector mean = default;
            for (int k = 0; k < 4; k++) mean += 0.25 * (points[cell[FaceCorners[face + k]]] - origin);
            for (int k = 0; k < 4; k++)
                six += (points[cell[FaceCorners[face + k]]] - origin).Cross(points[cell[FaceCorners[face + (k + 1) % 4]]] - origin).Dot(mean);
        }
        return six / 6;
    }

    /// <summary>
    /// For each of the six faces of every cell, the cell beyond it or its patch. Two cells share a face when they have the same four nodes; the faces
    /// are looked up by their lowest node. A face with a third cell, or one inside the mesh without a second, is a fault of the mesher.
    /// </summary>
    internal static int[] Neighbours(ClosingTipVolume volume, ClosingTipWork work)
    {
        int[] cells = volume.Cells;
        int faces = cells.Length / 8 * 6, third = 0;
        var start = new int[volume.Points.Length + 1];
        for (int f = 0; f < faces; f++)
        {
            work.LookAt(f);
            start[LowestNode(cells, f) + 1]++;
        }
        for (int k = 1; k < start.Length; k++) start[k] += start[k - 1];
        var byNode = new int[faces];
        var filled = start[..^1];
        for (int f = 0; f < faces; f++)
        {
            work.LookAt(f);
            byNode[filled[LowestNode(cells, f)]++] = f;
        }
        var beyond = new int[faces];
        Array.Fill(beyond, Unmatched);
        work.Each(volume.Points.Length, k =>
        {
            for (int x = start[k]; x < start[k + 1]; x++)
            {
                int one = byNode[x];
                if (beyond[one] != Unmatched) continue;
                var nodes = SortedNodes(cells, one);
                for (int y = x + 1; y < start[k + 1]; y++)
                {
                    int other = byNode[y];
                    if (SortedNodes(cells, other) != nodes) continue;
                    if (beyond[one] != Unmatched || beyond[other] != Unmatched) Interlocked.Increment(ref third);
                    beyond[one] = other / 6;
                    beyond[other] = one / 6;
                }
            }
        });
        int far = 0;
        for (int f = 0; f < faces; f++)
        {
            work.LookAt(f);
            if (beyond[f] != Unmatched) continue;
            var (a, b, c, d) = Nodes(cells, f);
            double off = Math.Abs(volume.Points[a].Y) + Math.Abs(volume.Points[b].Y) + Math.Abs(volume.Points[c].Y) + Math.Abs(volume.Points[d].Y);
            beyond[f] = off < 1e-9 ? Symmetry : f % 6 == 0 && f / 6 < volume.WallQuads ? Wall : FarField;
            if (beyond[f] == FarField) far++;
        }
        if (third > 0 || far != volume.FarFaces)
            throw new ContractError("CFD-MESH-OPEN", string.Create(CultureInfo.InvariantCulture, $"The closing-tip mesh does not close: {third} faces have a third cell, and {far} lie on the far field where {volume.FarFaces} belong (mesh bug)."));
        return beyond;
    }

    internal static (int, int, int, int) Nodes(int[] cells, int face)
    {
        int cell = 8 * (face / 6), at = 4 * (face % 6);
        return (cells[cell + FaceCorners[at]], cells[cell + FaceCorners[at + 1]], cells[cell + FaceCorners[at + 2]], cells[cell + FaceCorners[at + 3]]);
    }

    private static int LowestNode(int[] cells, int face)
    {
        var (a, b, c, d) = Nodes(cells, face);
        return Math.Min(Math.Min(a, b), Math.Min(c, d));
    }

    private static (int, int, int, int) SortedNodes(int[] cells, int face)
    {
        var (a, b, c, d) = Nodes(cells, face);
        if (a > b) (a, b) = (b, a);
        if (c > d) (c, d) = (d, c);
        if (a > c) (a, c) = (c, a);
        if (b > d) (b, d) = (d, b);
        if (b > c) (b, c) = (c, b);
        return (a, b, c, d);
    }

    /// <summary>The mesh as the product holds one, in metres: the inner faces first, by owner and then by neighbour, then the patches.</summary>
    internal static StructuredWingMeshData Assemble(ClosingTipVolume volume, int[] beyond, ClosingTipSurface surface, double tipChord, double firstCell, ClosingTipWork work)
    {
        int[] cells = volume.Cells;
        int count = cells.Length / 8, inner = beyond.Count(o => o >= 0) / 2, faces = beyond.Length - inner, at = 0;
        ClosingTipWork.RequireRoom(4.0 * faces, firstCell);      // a little more than the count before, by the faces on the boundary
        var (owner, neighbour, nodes) = (new int[faces], new int[inner], new int[4 * faces]);
        void Add(int face)
        {
            owner[at] = face / 6;
            (nodes[4 * at], nodes[4 * at + 1], nodes[4 * at + 2], nodes[4 * at + 3]) = Nodes(cells, face);
            at++;
        }
        Span<(int Cell, int Face)> higher = stackalloc (int, int)[6];
        for (int c = 0; c < count; c++)
        {
            work.LookAt(c);
            int n = 0;
            for (int f = 6 * c; f < 6 * c + 6; f++)
                if (beyond[f] > c) higher[n++] = (beyond[f], f);
            higher[..n].Sort();
            foreach (var (cell, face) in higher[..n])
            {
                neighbour[at] = cell;
                Add(face);
            }
        }
        var patches = new List<(string Name, string Type, int Start, int Count)>();
        foreach (var (name, type, tag) in PatchTags)
        {
            int start = at;
            for (int f = 0; f < beyond.Length; f++)
            {
                work.LookAt(f);
                if (beyond[f] == tag) Add(f);
            }
            patches.Add((name, type, start, at - start));
        }
        work.Look();
        return new StructuredWingMeshData
        {
            X = Array.ConvertAll(volume.Points, p => p.X * 1e-3),
            Y = Array.ConvertAll(volume.Points, p => p.Y * 1e-3),
            Z = Array.ConvertAll(volume.Points, p => p.Z * 1e-3),
            FaceStart = [.. Enumerable.Range(0, faces + 1).Select(k => 4 * k)],
            FaceNodes = nodes,
            Owner = owner,
            Neighbour = neighbour,
            Patches = patches,
            Cells = count,
            // This mesh has cuts round the rim where the C-grid has stations along the span, and no columns of cells.
            WingStations = surface.Cuts + 1,
            Stations = surface.Cuts + 1,
            WallNodesPerSection = ClosingTipSurface.AcrossRim + 1,
            TipChordMeters = tipChord * 1e-3,
            CellColumn = [],
            RadialCells = 0,
            CoreColumnStart = 0,
            CoreCells = 0
        };
    }
}
