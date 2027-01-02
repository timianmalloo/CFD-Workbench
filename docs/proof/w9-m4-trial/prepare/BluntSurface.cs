using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace W9M4Trial;

internal sealed record StationGap(double Eta, double TargetYMm, double GapMm, double TrailingEdgeXMm);

internal sealed record BluntSurfaceArtifact(
    byte[] BaseFoilSource,
    double RootChordMeters,
    int Stations,
    int ChordPoints,
    byte[] StlMmBytes,
    byte[] StlMetreBytes,
    string GmshWingStlAsciiMm,
    StlCheck CheckMm,
    StlCheck CheckMetre,
    WingStlGeometry GeometryMetres,
    IReadOnlyList<StationGap> StationGaps,
    IReadOnlyList<Tri3D> WettedTrianglesMetres,
    IReadOnlyList<Tri3D> TrailingEdgeBaseTrianglesMetres);

internal readonly record struct Vec3D(double X, double Y, double Z)
{
    public static Vec3D operator -(Vec3D a, Vec3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3D operator +(Vec3D a, Vec3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3D operator *(double s, Vec3D a) => new(s * a.X, s * a.Y, s * a.Z);
    public double Dot(Vec3D b) => X * b.X + Y * b.Y + Z * b.Z;
    public double Along(int axis) => axis == 0 ? X : axis == 1 ? Y : Z;
    public double Length => Math.Sqrt(Dot(this));
}

internal readonly record struct Tri3D(Vec3D A, Vec3D B, Vec3D C);

/// <summary>
/// Builds the blunt trailing-edge half-wing surface for the W9 M4 protocol from family wing <c>base</c>:
/// constant 0.40 mm trailing-edge cut closed by a straight base, flat tip cap, root cap at y = 0,
/// checked with <see cref="StlExport.Check"/> and ten spanwise gap measurements on the written STL bytes.
/// </summary>
internal static class BluntSurface
{
    public const double TargetGapMm = 0.40;
    public const double GapToleranceMm = StlExport.PrintMm; // 0.02 mm
    public const double HalfSpanMm = 450.0;
    public static readonly double[] CheckEtas = [0.05, 0.15, 0.25, 0.35, 0.45, 0.55, 0.65, 0.75, 0.85, 0.95];

    private static readonly double[] Even = [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1];

    /// <summary>
    /// Draws the family wing <c>base</c> (WingFamily.cs:19-37,61,142-181) from <c>src/CfdWorkbench.Desktop/Assets/example.foil</c>.
    /// Half span 450 mm, root 120 mm, tip 72 mm, sweep 40 mm, droop 2 % of half span, twist -2 deg, thickness 12 %, flat tip.
    /// </summary>
    public static byte[] DrawBaseWing(string repoRoot)
    {
        string examplePath = Path.Combine(repoRoot, "src", "CfdWorkbench.Desktop", "Assets", "example.foil");
        if (!File.Exists(examplePath))
            throw new InvalidOperationException($"Missing example.foil at '{examplePath}'.");

        string text = ReadAllTextShared(examplePath);
        static double Share(double e) => Math.Max(0.0, (e - 0.1) / 0.9);
        const double halfSpan = 450.0, root = 120.0, tip = 72.0, sweep = 40.0, droop = 2.0, thickness = 0.12;
        double percent = halfSpan / 100.0;

        text = ReplaceCurve(text, "leading cv", Even, e => sweep * Share(e));
        text = ReplaceCurve(text, "trailing cv", Even, e => root + (sweep + tip - root) * Share(e));
        text = ReplaceCurve(text, "thickness cv", Even, _ => thickness);
        text = ReplaceCurve(text, "dihedral cv", Even, e => -droop * percent * Share(e));

        byte[] source = Encoding.UTF8.GetBytes(text);
        var assessment = Geometry.Assess(FoilSource.Parse(source));
        if (assessment.Status != GeometryStatus.Certified)
            throw new InvalidOperationException($"Family wing 'base' failed certification: {assessment.Status}.");

        double largestChord = StructuredWingMesh.LargestChordMeters(source);
        if (Math.Abs(largestChord - 0.120) > 1e-6)
            throw new InvalidOperationException($"Expected root chord 0.120 m, got {largestChord:G17} m.");

        return source;
    }

    public static BluntSurfaceArtifact Build(string repoRoot)
    {
        byte[] source = DrawBaseWing(repoRoot);
        double rootChord = StructuredWingMesh.LargestChordMeters(source);

        // Select the product's PrintMm ladder rung using StlExport.Build on the sharp base wing.
        var sharpStl = StlExport.Build(source, "base-sharp", 1, StlScope.Half, StlExport.PrintMm);
        int stations = sharpStl.Stations;
        int chordPoints = sharpStl.ChordPoints;

        // Read the exact spanwise station etas from Placement.Surface at that rung.
        var sharpSurface = Placement.Surface(source, "accepted", 0, CancellationToken.None, stations, chordPoints);
        double[] etas = [.. sharpSurface.Sections.Select(s => s.Eta)];
        if (etas.Length < 2 || Math.Abs(etas[0]) > 1e-12 || Math.Abs(etas[^1] - 1.0) > 1e-12)
            throw new InvalidOperationException($"Unexpected station eta range [{etas.FirstOrDefault()}, {etas.LastOrDefault()}].");

        // Locate the aftmost chord fraction at each station where upper and lower are exactly 0.40 mm apart.
        double targetGapMeters = TargetGapMm * 0.001;
        double[] coarseXs = [.. Placement.ChordGrid(401)];
        var coarseSections = Placement.PlacedSections(source, etas, coarseXs, CancellationToken.None);
        var bluntSections = new PlacedSection[etas.Length];
        double[] baseGrid = [.. Placement.ChordGrid(chordPoints)];

        for (int i = 0; i < etas.Length; i++)
        {
            double xCut = FindAftmostCutAbscissa(source, etas[i], coarseSections[i], coarseXs, targetGapMeters);
            double[] xs = new double[chordPoints];
            for (int j = 0; j < chordPoints; j++) xs[j] = xCut * baseGrid[j];
            xs[0] = 0.0;
            xs[^1] = xCut;
            var placed = Placement.PlacedSections(source, [etas[i]], xs, CancellationToken.None)[0];
            double gapCheckMm = Dist(placed.Upper[^1], placed.Lower[^1]) * 1000.0;
            if (!double.IsFinite(gapCheckMm) || Math.Abs(gapCheckMm - TargetGapMm) > 1e-3)
                throw new InvalidOperationException($"Cut station eta={etas[i]:G6} produced gap {gapCheckMm:G9} mm, expected {TargetGapMm:0.00} mm.");
            bluntSections[i] = placed;
        }

        var (stlMmBytes, stlMetreBytes, gmshWingStlAsciiMm, wettedTris, baseTris) = BuildClosedHalfStl(bluntSections);

        var checkMm = StlExport.Check(stlMmBytes);
        var checkMetre = StlExport.Check(stlMetreBytes);
        VerifyStlCheck("wing.stl (mm)", checkMm);
        VerifyStlCheck("wing_m.stl (m)", checkMetre);

        var geomMetres = CfMeshSurface.Geometry(stlMmBytes);
        if (!double.IsFinite(geomMetres.HalfWettedAreaSquareMeters) || geomMetres.HalfWettedAreaSquareMeters <= 0)
            throw new InvalidOperationException("Blunt STL half-wetted area is non-positive or non-finite.");

        var gaps = MeasureGapsFromStlBytes(stlMmBytes, CheckEtas);
        foreach (var g in gaps)
        {
            if (!double.IsFinite(g.GapMm) || Math.Abs(g.GapMm - TargetGapMm) > GapToleranceMm)
                throw new InvalidOperationException(
                    $"Trailing-edge gap at eta={g.Eta:0.00} (y={g.TargetYMm:0.00} mm) is {g.GapMm:0.0000} mm, outside {TargetGapMm:0.00} +/- {GapToleranceMm:0.00} mm.");
        }

        return new BluntSurfaceArtifact(
            source, rootChord, stations, chordPoints,
            stlMmBytes, stlMetreBytes, gmshWingStlAsciiMm, checkMm, checkMetre, geomMetres, gaps, wettedTris, baseTris);
    }

    private static void VerifyStlCheck(string label, StlCheck c)
    {
        if (!c.Closed)
            throw new InvalidOperationException($"{label}: StlExport.Check reported Closed=false (unpaired={c.UnpairedEdges}, zeroArea={c.ZeroAreaTriangles}).");
        if (c.ZeroAreaTriangles != 0 || c.UnpairedEdges != 0)
            throw new InvalidOperationException($"{label}: expected 0 zero-area and 0 unpaired edges, got {c.ZeroAreaTriangles} and {c.UnpairedEdges}.");
        if (c.Euler != 2)
            throw new InvalidOperationException($"{label}: expected Euler=2 for closed genus-0 solid, got {c.Euler}.");
        if (!double.IsFinite(c.VolumeMm3) || c.VolumeMm3 <= 0)
            throw new InvalidOperationException($"{label}: expected positive finite signed volume, got {c.VolumeMm3}.");
    }

    private static double FindAftmostCutAbscissa(byte[] source, double eta, PlacedSection coarse, double[] coarseXs, double targetGapMeters)
    {
        // Walk backwards from trailing edge to find the aftmost bracket where gap >= targetGapMeters on left and < targetGapMeters on right.
        int hiIdx = -1;
        for (int j = coarseXs.Length - 1; j >= 1; j--)
        {
            double gHi = Dist(coarse.Upper[j], coarse.Lower[j]);
            double gLo = Dist(coarse.Upper[j - 1], coarse.Lower[j - 1]);
            if (gHi < targetGapMeters && gLo >= targetGapMeters)
            {
                hiIdx = j;
                break;
            }
        }
        if (hiIdx < 0)
            throw new InvalidOperationException($"Could not bracket {targetGapMeters * 1000:0.00} mm trailing-edge gap at eta={eta:G6}.");

        double lo = coarseXs[hiIdx - 1];
        double hi = coarseXs[hiIdx];

        // Three 65-point refinement passes shrink bracket by 64^3 = 262,144 (< 1e-8 chord fraction).
        for (int pass = 0; pass < 3; pass++)
        {
            const int samples = 65;
            var grid = new double[samples];
            for (int k = 0; k < samples; k++) grid[k] = lo + (hi - lo) * k / (samples - 1);
            var sec = Placement.PlacedSections(source, [eta], grid, CancellationToken.None)[0];
            bool found = false;
            for (int k = samples - 1; k >= 1; k--)
            {
                double gR = Dist(sec.Upper[k], sec.Lower[k]);
                double gL = Dist(sec.Upper[k - 1], sec.Lower[k - 1]);
                if (gR < targetGapMeters && gL >= targetGapMeters)
                {
                    lo = grid[k - 1];
                    hi = grid[k];
                    found = true;
                    break;
                }
            }
            if (!found)
                throw new InvalidOperationException($"Refinement pass {pass} lost TE bracket at eta={eta:G6}.");
        }
        return 0.5 * (lo + hi);
    }

    /// <summary>
    /// Welds binary32 millimetre vertices (same rule as StlExport.Close: -0.0f normalized to +0.0f) and builds
    /// outward-oriented binary STL in mm and its exact 0.001x metre copy. Also collects the non-root-cap wetted
    /// triangles and TE base triangles in metres for Hausdorff distance evaluation.
    /// </summary>
    private static (byte[] Mm, byte[] Metre, string GmshAsciiMm, List<Tri3D> Wetted, List<Tri3D> BaseTris) BuildClosedHalfStl(PlacedSection[] sections)
    {
        var index = new Dictionary<(uint, uint, uint), int>();
        var verticesMm = new List<float>();
        var triangles = new List<int>();
        var isRootCap = new List<bool>();
        var isTeBase = new List<bool>();
        var solidRole = new List<string>();

        static float ToMmFloat(double metres)
        {
            float v = (float)(metres * 1000.0);
            return v == 0f ? 0f : v;
        }

        int V(Point3 p)
        {
            float x = ToMmFloat(p.X), y = ToMmFloat(p.Y), z = ToMmFloat(p.Z);
            var key = (BitConverter.SingleToUInt32Bits(x), BitConverter.SingleToUInt32Bits(y), BitConverter.SingleToUInt32Bits(z));
            if (index.TryGetValue(key, out int found)) return found;
            int id = verticesMm.Count / 3;
            index[key] = id;
            verticesMm.Add(x); verticesMm.Add(y); verticesMm.Add(z);
            return id;
        }

        void T(int a, int b, int c, string role, bool rootCap = false, bool teBase = false)
        {
            if (a == b || b == c || a == c) return;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            solidRole.Add(role);
            isRootCap.Add(rootCap);
            isTeBase.Add(teBase);
        }

        int n = sections[0].Upper.Count;
        // Upper skin, lower skin, and straight trailing-edge base strip.
        for (int i = 0; i < sections.Length - 1; i++)
        {
            for (int j = 0; j < n - 1; j++)
            {
                int ua = V(sections[i].Upper[j]), ub = V(sections[i].Upper[j + 1]),
                    uc = V(sections[i + 1].Upper[j + 1]), ud = V(sections[i + 1].Upper[j]);
                T(ua, ub, uc, "upper"); T(ua, uc, ud, "upper");

                int la = V(sections[i].Lower[j]), lb = V(sections[i].Lower[j + 1]),
                    lc = V(sections[i + 1].Lower[j + 1]), ld = V(sections[i + 1].Lower[j]);
                T(la, lc, lb, "lower"); T(la, ld, lc, "lower");
            }
            int u0 = V(sections[i].Upper[n - 1]), u1 = V(sections[i + 1].Upper[n - 1]);
            int l0 = V(sections[i].Lower[n - 1]), l1 = V(sections[i + 1].Lower[n - 1]);
            T(u0, l0, l1, "tebase", teBase: true);
            T(u0, l1, u1, "tebase", teBase: true);
        }

        // Flat tip cap (starboard, +y outward).
        var tip = sections[^1];
        for (int j = 0; j < n - 1; j++)
        {
            int a = V(tip.Upper[j]), b = V(tip.Upper[j + 1]), c = V(tip.Lower[j + 1]), d = V(tip.Lower[j]);
            T(a, c, d, "tip"); T(a, b, c, "tip");
        }

        // Flat root cap at y = 0 (-y outward, excluded from wetted area and from Gmsh surface).
        var root = sections[0];
        for (int j = 0; j < n - 1; j++)
        {
            int a = V(root.Upper[j]), b = V(root.Upper[j + 1]), c = V(root.Lower[j + 1]), d = V(root.Lower[j]);
            T(a, d, c, "root", rootCap: true);
            T(a, c, b, "root", rootCap: true);
        }

        int[] triArr = [.. triangles];
        float[] vertMm = [.. verticesMm];
        float[] vertM = new float[vertMm.Length];
        for (int i = 0; i < vertMm.Length; i++)
        {
            float m = vertMm[i] * 0.001f;
            vertM[i] = m == 0f ? 0f : m;
        }

        byte[] bytesMm = WriteBinaryStl(vertMm, triArr, "CFD Workbench w9-m4-base-blunt-0p40mm mm");
        byte[] bytesM = WriteBinaryStl(vertM, triArr, "CFD Workbench w9-m4-base-blunt-0p40mm m");
        string gmshAsciiMm = WriteGmshAsciiStl(vertMm, triArr, solidRole);

        var wetted = new List<Tri3D>(isRootCap.Count);
        var baseTris = new List<Tri3D>();
        Vec3D PtM(int vId) => new(vertMm[3 * vId] * 0.001, vertMm[3 * vId + 1] * 0.001, vertMm[3 * vId + 2] * 0.001);
        for (int t = 0; t < isRootCap.Count; t++)
        {
            var tri = new Tri3D(PtM(triArr[3 * t]), PtM(triArr[3 * t + 1]), PtM(triArr[3 * t + 2]));
            if (!isRootCap[t]) wetted.Add(tri);
            if (isTeBase[t]) baseTris.Add(tri);
        }

        return (bytesMm, bytesM, gmshAsciiMm, wetted, baseTris);
    }

    private static string WriteGmshAsciiStl(float[] vertMm, int[] triArr, List<string> solidRole)
    {
        var sb = new StringBuilder(solidRole.Count * 140);
        foreach (string solid in new[] { "upper", "lower", "tebase", "tip" })
        {
            sb.Append("solid ").Append(solid).Append('\n');
            for (int t = 0; t < solidRole.Count; t++)
            {
                if (!string.Equals(solidRole[t], solid, StringComparison.Ordinal)) continue;
                sb.Append("facet normal 0 0 0\nouter loop\n");
                for (int corner = 0; corner < 3; corner++)
                {
                    int vid = triArr[3 * t + corner] * 3;
                    sb.Append("vertex ")
                      .Append(((double)vertMm[vid]).ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                      .Append(((double)vertMm[vid + 1]).ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                      .Append(((double)vertMm[vid + 2]).ToString("R", CultureInfo.InvariantCulture)).Append('\n');
                }
                sb.Append("endloop\nendfacet\n");
            }
            sb.Append("endsolid ").Append(solid).Append('\n');
        }
        return sb.ToString();
    }

    private static byte[] WriteBinaryStl(float[] v, int[] triangles, string header)
    {
        int count = triangles.Length / 3;
        var bytes = new byte[84 + 50 * count];
        Encoding.ASCII.GetBytes(header.AsSpan(0, Math.Min(header.Length, 80)), bytes.AsSpan(0, 80));
        BitConverter.TryWriteBytes(bytes.AsSpan(80, 4), count);
        for (int t = 0; t < count; t++)
        {
            int a = triangles[3 * t] * 3, b = triangles[3 * t + 1] * 3, c = triangles[3 * t + 2] * 3;
            double ux = (double)v[b] - v[a], uy = (double)v[b + 1] - v[a + 1], uz = (double)v[b + 2] - v[a + 2];
            double wx = (double)v[c] - v[a], wy = (double)v[c + 1] - v[a + 1], wz = (double)v[c + 2] - v[a + 2];
            double nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
            double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len > 0) { nx /= len; ny /= len; nz /= len; }
            int at = 84 + 50 * t;
            Put(bytes, at, PosZero((float)nx));
            Put(bytes, at + 4, PosZero((float)ny));
            Put(bytes, at + 8, PosZero((float)nz));
            for (int corner = 0; corner < 3; corner++)
            {
                int vid = triangles[3 * t + corner] * 3;
                Put(bytes, at + 12 + 12 * corner, v[vid]);
                Put(bytes, at + 16 + 12 * corner, v[vid + 1]);
                Put(bytes, at + 20 + 12 * corner, v[vid + 2]);
            }
        }
        return bytes;

        static float PosZero(float x) => x == 0f ? 0f : x;
        static void Put(byte[] dst, int offset, float val) => BitConverter.TryWriteBytes(dst.AsSpan(offset, 4), val);
    }

    /// <summary>
    /// Reads the written binary STL bytes back and slices the surface at each target spanwise station y = eta * 450 mm.
    /// Finds the aftmost segment of the cross-section (the straight blunt base) and returns its Euclidean length in mm.
    /// </summary>
    public static List<StationGap> MeasureGapsFromStlBytes(byte[] stlMmBytes, double[] etas)
    {
        var tris = ReadBinaryStl(stlMmBytes);
        var result = new List<StationGap>(etas.Length);
        foreach (double eta in etas)
        {
            double targetY = eta * HalfSpanMm;
            // Nudge by 1e-5 mm if any vertex lies right on targetY so every crossing is clean and non-degenerate.
            double sliceY = targetY;
            foreach (var tri in tris)
            {
                if (Math.Abs(tri.A.Y - sliceY) < 1e-6 || Math.Abs(tri.B.Y - sliceY) < 1e-6 || Math.Abs(tri.C.Y - sliceY) < 1e-6)
                {
                    sliceY = targetY + 1e-5;
                    break;
                }
            }

            var segments = new List<(Vec3D P, Vec3D Q, Vec3D Normal)>();
            foreach (var tri in tris)
            {
                if (IntersectTriangleWithYPlane(tri, sliceY) is { } seg)
                {
                    var u = tri.B - tri.A;
                    var w = tri.C - tri.A;
                    var n = new Vec3D(u.Y * w.Z - u.Z * w.Y, u.Z * w.X - u.X * w.Z, u.X * w.Y - u.Y * w.X);
                    double len = n.Length;
                    if (len > 0) n = (1.0 / len) * n;
                    segments.Add((seg.P, seg.Q, n));
                }
            }
            if (segments.Count < 10)
                throw new InvalidOperationException($"Slice at eta={eta:0.00} (y={targetY:0.00} mm) produced only {segments.Count} segments.");

            // Aftmost segment(s) whose face normal points aft (+x): the blunt trailing-edge base at this spanwise cut.
            double maxMidX = segments.Max(s => 0.5 * (s.P.X + s.Q.X));
            var baseSegs = segments.Where(s => s.Normal.X > 0.85 && 0.5 * (s.P.X + s.Q.X) >= maxMidX - 0.1).ToList();
            if (baseSegs.Count == 0)
                throw new InvalidOperationException($"No aft-facing trailing-edge base segment found at eta={eta:0.00}.");

            // Collect endpoints of the aft-facing base segments (1 segment if straight quad split cleanly, or 2 collinear pieces).
            var pts = baseSegs.SelectMany(s => new[] { s.P, s.Q }).ToList();
            var top = pts.MaxBy(p => p.Z);
            var bot = pts.MinBy(p => p.Z);
            double gapMm = (top - bot).Length;
            double teXMm = 0.5 * (top.X + bot.X);
            result.Add(new StationGap(eta, targetY, gapMm, teXMm));
        }
        return result;
    }

    public static List<Tri3D> ReadBinaryStl(byte[] stl)
    {
        if (stl.Length < 84) throw new InvalidOperationException("STL shorter than 84-byte header.");
        int count = BitConverter.ToInt32(stl, 80);
        if (count <= 0 || stl.Length != 84 + 50L * count)
            throw new InvalidOperationException($"STL length {stl.Length} does not match count {count}.");
        var list = new List<Tri3D>(count);
        for (int t = 0; t < count; t++)
        {
            int o = 84 + t * 50 + 12;
            Vec3D P(int k) => new(
                BitConverter.ToSingle(stl, o + 12 * k),
                BitConverter.ToSingle(stl, o + 12 * k + 4),
                BitConverter.ToSingle(stl, o + 12 * k + 8));
            list.Add(new Tri3D(P(0), P(1), P(2)));
        }
        return list;
    }

    private static (Vec3D P, Vec3D Q)? IntersectTriangleWithYPlane(Tri3D tri, double y)
    {
        Vec3D[] v = [tri.A, tri.B, tri.C];
        Span<Vec3D> hits = stackalloc Vec3D[3];
        int count = 0;
        for (int k = 0; k < 3; k++)
        {
            var a = v[k];
            var b = v[(k + 1) % 3];
            double da = a.Y - y, db = b.Y - y;
            if ((da < 0 && db > 0) || (da > 0 && db < 0))
            {
                double t = da / (da - db);
                hits[count++] = a + t * (b - a);
            }
        }
        return count == 2 ? (hits[0], hits[1]) : null;
    }

    private static double Dist(Point3 a, Point3 b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    private static string ReplaceCurve(string text, string name, double[] etas, Func<double, double> value)
    {
        string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        string points = "points [" + string.Join(", ", etas.Select(e => $"({N(e)}, {N(value(e))})")) + "]";
        var curve = new Regex(Regex.Escape(name) + @" \{ degree 3 knots \[(?<knots>[^\]]*)\] points \[[^\]]*\] ids \[(?<ids>[^\]]*)\]");
        var held = curve.Match(text);
        if (!held.Success) throw new InvalidOperationException($"example.foil has no '{name}'.");
        string knots = held.Groups["knots"].Value, ids = held.Groups["ids"].Value;
        return text[..held.Index] + $"{name} {{ degree 3 knots [{knots}] {points} ids [{ids}]" + text[(held.Index + held.Length)..];
    }

    internal static string ReadAllTextShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    internal static byte[] ReadAllBytesShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
