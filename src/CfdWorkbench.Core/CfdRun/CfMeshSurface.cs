using System.Globalization;
using System.Text;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>The half-wing reference geometry read from the staged STL (millimetres in, metres out).</summary>
public sealed record WingStlGeometry(
    double HalfWettedAreaSquareMeters,
    double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ);

/// <summary>
/// The closed fluid-domain surface cfMesh's cartesianMesh meshes (Ruling 315 route e): the half wing without its root cap,
/// the symmetry plane y = 0 with the root section cut out, and the five far-field faces, as one ASCII STL in metres with
/// one solid per patch (wing, symmetry, farfield). Every triangle is oriented out of the fluid. Pure; no I/O.
/// </summary>
public static class CfMeshSurface
{
    private const double MmToM = 0.001;

    /// <summary>The wing's half wetted area (every triangle except the root cap on y = 0) and its bounding box, in metres.</summary>
    public static WingStlGeometry Geometry(byte[] stlMm)
    {
        var tris = ReadBinary(stlMm);
        double area = 0;
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        foreach (var t in tris)
        {
            foreach (var v in new[] { t.A, t.B, t.C })
            {
                minX = Math.Min(minX, v.X); minY = Math.Min(minY, v.Y); minZ = Math.Min(minZ, v.Z);
                maxX = Math.Max(maxX, v.X); maxY = Math.Max(maxY, v.Y); maxZ = Math.Max(maxZ, v.Z);
            }
            if (!IsRootCap(t)) area += TriangleArea(t);
        }
        return new WingStlGeometry(area * MmToM * MmToM,
            minX * MmToM, minY * MmToM, minZ * MmToM, maxX * MmToM, maxY * MmToM, maxZ * MmToM);
    }

    /// <summary>Builds the domain surface. Refuses (CFD-SURFACE-ROOT) a wing whose root cap is not one closed loop on y = 0.</summary>
    public static string Build(byte[] stlMm, double xMin, double xMax, double yMax, double zMin, double zMax)
    {
        var tris = ReadBinary(stlMm);
        var wing = tris.Where(t => !IsRootCap(t)).ToList();
        var loop = RootLoop(tris.Where(IsRootCap).ToList());

        var sb = new StringBuilder();
        // The wing: flipped, so its normals point into the wing (out of the fluid).
        Solid(sb, "wing", wing.Select(t => (S(t.A), S(t.C), S(t.B))));

        // The symmetry plane y = 0: the rectangle minus the root section, triangulated in (x, z).
        var hole = loop.Select(p => (p.X * MmToM, p.Z * MmToM)).ToList();
        var sym = TriangulateRectangleWithHole(xMin, xMax, zMin, zMax, hole);
        Solid(sb, "symmetry", sym.Select(t => (Y0(t.A), Y0(t.B), Y0(t.C))));

        // Far field: x = xMin, x = xMax, y = yMax, z = zMin, z = zMax, each outward.
        var c = new (double X, double Y, double Z)[]
        {
            (xMin, 0, zMin), (xMax, 0, zMin), (xMax, yMax, zMin), (xMin, yMax, zMin),
            (xMin, 0, zMax), (xMax, 0, zMax), (xMax, yMax, zMax), (xMin, yMax, zMax)
        };
        int[][] quads = [[0, 4, 7, 3], [1, 2, 6, 5], [3, 7, 6, 2], [0, 3, 2, 1], [4, 5, 6, 7]];
        Solid(sb, "farfield", quads.SelectMany(q => new[] { (c[q[0]], c[q[1]], c[q[2]]), (c[q[0]], c[q[2]], c[q[3]]) }));
        return sb.ToString();
    }

    /// <summary>Ear clipping of a rectangle with one hole, bridged from the hole's largest-x vertex to the (xMax, zMin) corner.</summary>
    internal static List<((double X, double Z) A, (double X, double Z) B, (double X, double Z) C)> TriangulateRectangleWithHole(
        double xMin, double xMax, double zMin, double zMax, List<(double X, double Z)> hole)
    {
        // The hole runs clockwise in (x, z) so the bridged polygon is counter-clockwise.
        if (SignedArea(hole) > 0) hole.Reverse();
        int h = 0;
        for (int i = 1; i < hole.Count; i++) if (hole[i].X > hole[h].X) h = i;
        var poly = new List<(double X, double Z)> { (xMin, zMin), (xMax, zMin) };
        for (int k = 0; k <= hole.Count; k++) poly.Add(hole[(h + k) % hole.Count]);
        poly.Add((xMax, zMin));
        poly.Add((xMax, zMax));
        poly.Add((xMin, zMax));

        var result = new List<((double, double), (double, double), (double, double))>();
        var idx = Enumerable.Range(0, poly.Count).ToList();
        int guard = 0;
        while (idx.Count > 3)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                var a = poly[idx[(i + idx.Count - 1) % idx.Count]];
                var b = poly[idx[i]];
                var cc = poly[idx[(i + 1) % idx.Count]];
                if (Cross(a, b, cc) <= 1e-18) continue;
                bool empty = true;
                foreach (int j in idx)
                {
                    var p = poly[j];
                    if (p == a || p == b || p == cc) continue;
                    if (InTriangle(p, a, b, cc)) { empty = false; break; }
                }
                if (!empty) continue;
                result.Add((a, b, cc));
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped || ++guard > 100_000)
                throw new ContractError("CFD-SURFACE-ROOT", "The symmetry plane around the root section could not be triangulated.");
        }
        result.Add((poly[idx[0]], poly[idx[1]], poly[idx[2]]));
        return result;
    }

    private static List<(double X, double Y, double Z)> RootLoop(List<Tri> cap)
    {
        var count = new Dictionary<(V, V), int>();
        foreach (var t in cap)
            foreach (var (p, q) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
            {
                var key = Key(p, q);
                count[key] = count.GetValueOrDefault(key) + 1;
            }
        var next = new Dictionary<V, V>();
        foreach (var t in cap)
            foreach (var (p, q) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
                if (count[Key(p, q)] == 1 && !next.TryAdd(p, q))
                    throw new ContractError("CFD-SURFACE-ROOT", "The root cap boundary is not a single loop.");
        if (next.Count < 3) throw new ContractError("CFD-SURFACE-ROOT", "The wing has no root cap on y = 0.");
        var start = next.Keys.First();
        var loop = new List<(double, double, double)>();
        var v = start;
        do
        {
            loop.Add((v.X, v.Y, v.Z));
            if (!next.TryGetValue(v, out v) || loop.Count > next.Count)
                throw new ContractError("CFD-SURFACE-ROOT", "The root cap boundary is not a single loop.");
        } while (v != start);
        if (loop.Count != next.Count) throw new ContractError("CFD-SURFACE-ROOT", "The root cap boundary is not a single loop.");
        return loop;
    }

    internal readonly record struct V(float X, float Y, float Z);
    internal readonly record struct Tri(V A, V B, V C);

    private static (V, V) Key(V p, V q) => Compare(p, q) <= 0 ? (p, q) : (q, p);

    private static int Compare(V p, V q) =>
        p.X != q.X ? p.X.CompareTo(q.X) : p.Y != q.Y ? p.Y.CompareTo(q.Y) : p.Z.CompareTo(q.Z);

    private static bool IsRootCap(Tri t) => t.A.Y == 0f && t.B.Y == 0f && t.C.Y == 0f;

    internal static List<Tri> ReadBinary(byte[] stl)
    {
        ArgumentNullException.ThrowIfNull(stl);
        if (stl.Length < 84) throw new ContractError("CFD-SURFACE-STL", "The wing STL is not a binary STL.");
        int n = BitConverter.ToInt32(stl, 80);
        if (n <= 0 || stl.Length < 84 + 50L * n) throw new ContractError("CFD-SURFACE-STL", "The wing STL is truncated.");
        var list = new List<Tri>(n);
        for (int t = 0; t < n; t++)
        {
            int o = 84 + t * 50 + 12;
            V P(int k) => new(BitConverter.ToSingle(stl, o + 12 * k), BitConverter.ToSingle(stl, o + 12 * k + 4), BitConverter.ToSingle(stl, o + 12 * k + 8));
            list.Add(new Tri(P(0), P(1), P(2)));
        }
        return list;
    }

    private static double TriangleArea(Tri t)
    {
        double ux = t.B.X - t.A.X, uy = t.B.Y - t.A.Y, uz = t.B.Z - t.A.Z;
        double wx = t.C.X - t.A.X, wy = t.C.Y - t.A.Y, wz = t.C.Z - t.A.Z;
        double cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
        return 0.5 * Math.Sqrt(cx * cx + cy * cy + cz * cz);
    }

    private static (double X, double Y, double Z) S(V v) => (v.X * MmToM, v.Y * MmToM, v.Z * MmToM);
    private static (double X, double Y, double Z) Y0((double X, double Z) p) => (p.X, 0.0, p.Z);

    private static double SignedArea(List<(double X, double Z)> p)
    {
        double a = 0;
        for (int i = 0; i < p.Count; i++) { var u = p[i]; var w = p[(i + 1) % p.Count]; a += u.X * w.Z - w.X * u.Z; }
        return 0.5 * a;
    }

    private static double Cross((double X, double Z) a, (double X, double Z) b, (double X, double Z) c) =>
        (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);

    private static bool InTriangle((double X, double Z) p, (double X, double Z) a, (double X, double Z) b, (double X, double Z) c) =>
        Cross(a, b, p) >= 0 && Cross(b, c, p) >= 0 && Cross(c, a, p) >= 0;

    private static void Solid(StringBuilder sb, string name, IEnumerable<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)> tris)
    {
        sb.Append("solid ").Append(name).Append('\n');
        foreach (var (a, b, c) in tris)
        {
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, wx = c.X - a.X, wy = c.Y - a.Y, wz = c.Z - a.Z;
            double nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
            double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len > 0) { nx /= len; ny /= len; nz /= len; }
            sb.Append("  facet normal ").Append(F(nx)).Append(' ').Append(F(ny)).Append(' ').Append(F(nz)).Append("\n    outer loop\n");
            foreach (var p in new[] { a, b, c })
                sb.Append("      vertex ").Append(F(p.X)).Append(' ').Append(F(p.Y)).Append(' ').Append(F(p.Z)).Append('\n');
            sb.Append("    endloop\n  endfacet\n");
        }
        sb.Append("endsolid ").Append(name).Append('\n');
    }

    private static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
