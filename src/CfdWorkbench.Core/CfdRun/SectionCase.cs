using System.Globalization;
using System.Text;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// What a run record says about a 2D-section case (Ruling 317): the station, its chord and depth, the .dat it came from, and the
/// case recipe id (mesh, domain, turbulence model, wall treatment, schemes) a reference must match. Older records have no recipe;
/// it is omitted when null, so their seals still verify.
/// </summary>
public sealed record CfdSectionSummary(string Station, double Eta, double ChordMeters, double DepthMeters, double TwistDegrees, string DatBlake3,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Recipe = null);

/// <summary>
/// The 2D-section valid case (Ruling 317; Ruling 315 fallback d). The section is the product's own .dat of one station of
/// the accepted revision (DatExport, at station, Selig, 201 points per surface): chord fractions in the section's own chord
/// frame, nose at the origin. The station's twist is recorded, not applied: the flow angle is the case's alpha. The case
/// extrudes the section one cell deep in y (front and back patches <c>empty</c>) and meshes it as a structured C-grid with
/// blockMesh: five blocks (the C around the nose, the upper and lower aft blocks, two wake blocks on the cut from the sharp
/// trailing edge). The wall-normal columns are the prism layers: first layer twice the first-cell-centre height, growth at
/// most <see cref="NormalGrowth"/> per cell to the far field. Mesh points lie on the .dat polyline. Pure; no I/O.
/// </summary>
public sealed record SectionCase(string Station, double Eta, double ChordMeters, double TwistDegrees, double DepthMeters,
    IReadOnlyList<ProfilePoint> Upper, IReadOnlyList<ProfilePoint> Lower, string DatBlake3)
{
    public const string DatPath = "constant/section.dat";
    public const string Label = "2D section case";

    /// <summary>The extrusion depth in chords. Any depth gives the same 2D solution; Aref is chord x depth.</summary>
    public const double DepthChords = 0.1;

    /// <summary>
    /// Wall spacings in chords (Flagged: engineering choices). The nose spacing keeps the in-plane layer count of all but a few
    /// nose faces at 20 or more (a layer cell is below half its wall edge, PolyMeshProbe; 20 layers from 5 um at 1.1 need an
    /// edge above about 0.07 mm, at 1.18 about 0.23 mm), the trailing-edge spacing the same at the TE, the largest spacing
    /// about 120 cells per surface.
    /// </summary>
    public const double NoseSpacingChords = 0.0017, SplitSpacingChords = 0.0034, TrailingEdgeSpacingChords = 0.0025, MaxSpacingChords = 0.008;

    /// <summary>Where the C block meets the aft blocks (x/c): the nose only, so the C's grid lines leave the nose near its normals.</summary>
    public const double SplitChord = 0.05;

    /// <summary>The cell growth along the wall normal and along the wake (Flagged: below the 1.2 gate limit, and coarse enough far out that checkMesh's aspect ratio stays below 1000).</summary>
    public const double NormalGrowth = 1.1;

    /// <summary>The first cell across the wake cut at the outlet, in chords (the cut's first cell grows from the wall's at the TE).</summary>
    public const double WakeEndFirstCellChords = 0.02;

    /// <summary>The far-field cell over and under the trailing edge, in chords (Flagged).</summary>
    public const double FarTrailingEdgeCellChords = 0.02;

    /// <summary>The case recipe id the run record carries (the builder sets it); not part of the case hash.</summary>
    public string? Recipe { get; init; }

    public CfdSectionSummary Summary => new(Station, Eta, ChordMeters, DepthMeters, TwistDegrees, DatBlake3, Recipe);

    /// <summary>The closed polyline in metres (x, z): the trailing edge, over the top to the nose, back under to the trailing edge.</summary>
    public IReadOnlyList<(double X, double Z)> Loop()
    {
        var loop = new List<(double X, double Z)>(Upper.Count + Lower.Count - 1);
        for (int i = Upper.Count - 1; i >= 0; i--) loop.Add((Upper[i].X * ChordMeters, Upper[i].Y * ChordMeters));
        for (int i = 1; i < Lower.Count; i++) loop.Add((Lower[i].X * ChordMeters, Lower[i].Y * ChordMeters));
        return loop;
    }

    /// <summary>The section's perimeter (the R5 reference with the bounding box).</summary>
    public double PerimeterMeters
    {
        get
        {
            var loop = Loop();
            double p = 0;
            for (int i = 1; i < loop.Count; i++) p += Math.Sqrt(Sq(loop[i].X - loop[i - 1].X) + Sq(loop[i].Z - loop[i - 1].Z));
            return p;
        }
    }

    /// <summary>The case's section from the product's .dat. Refuses (CFD-SECTION-TE) a section whose trailing edge is not one point.</summary>
    public static SectionCase FromDat(DatExportResult dat, string station, double eta, double twistDegrees)
    {
        ArgumentNullException.ThrowIfNull(dat);
        ArgumentException.ThrowIfNullOrWhiteSpace(station);
        Guard.Require(dat.Upper.Count >= 3 && dat.Upper.Count == dat.Lower.Count && double.IsFinite(dat.ChordMeters) && dat.ChordMeters > 0,
            "CFD-CASE-SECTION");
        var (u, l) = (dat.Upper[^1], dat.Lower[^1]);
        double gapMm = Math.Sqrt(Sq(u.X - l.X) + Sq(u.Y - l.Y)) * dat.ChordMeters * 1000;
        if (gapMm > 1e-9)
            throw new ContractError("CFD-SECTION-TE",
                string.Create(CultureInfo.InvariantCulture, $"The 2D C-grid needs a sharp trailing edge (one point); this section's is {gapMm:0.###} mm open."));
        return new SectionCase(station, eta, dat.ChordMeters, twistDegrees, DepthChords * dat.ChordMeters, dat.Upper, dat.Lower,
            Identity.Blake3(dat.Bytes));
    }

    /// <summary>
    /// The R5 reference surface: the section polyline extruded from y = 0 to the depth, two triangles per segment, no caps, as a
    /// binary STL in millimetres (the 3D route's wing.stl convention), so the same reader gives perimeter x depth and the box.
    /// </summary>
    public static byte[] BuildRibbonStl(SectionCase section)
    {
        ArgumentNullException.ThrowIfNull(section);
        var loop = section.Loop();
        float d = (float)(section.DepthMeters * 1000);
        int count = 2 * (loop.Count - 1);
        using var stream = new MemoryStream(84 + 50 * count);
        using var w = new BinaryWriter(stream);
        w.Write(new byte[80]);
        w.Write((uint)count);
        for (int i = 1; i < loop.Count; i++)
        {
            float ax = (float)(loop[i - 1].X * 1000), az = (float)(loop[i - 1].Z * 1000);
            float bx = (float)(loop[i].X * 1000), bz = (float)(loop[i].Z * 1000);
            Triangle(w, (ax, 0, az), (bx, 0, bz), (bx, d, bz));
            Triangle(w, (ax, 0, az), (bx, d, bz), (ax, d, az));
        }
        w.Flush();
        return stream.ToArray();
    }

    /// <summary>The fewest cells that fill <paramref name="length"/> from <paramref name="firstCell"/> with growth at most <paramref name="maxRatio"/>.</summary>
    public static int NormalCells(double length, double firstCell, double maxRatio)
    {
        Guard.Require(length > firstCell && firstCell > 0 && maxRatio > 1, "CFD-CASE-NONFINITE");
        return (int)Math.Ceiling(Math.Log(1 + length * (maxRatio - 1) / firstCell) / Math.Log(maxRatio));
    }

    /// <summary>blockMesh's expansion (last cell / first cell) for <paramref name="cells"/> geometric cells from <paramref name="firstCell"/> filling <paramref name="length"/>.</summary>
    public static double GradingRatio(double length, double firstCell, int cells)
    {
        Guard.Require(length > 0 && firstCell > 0 && cells >= 1, "CFD-CASE-NONFINITE");
        if (cells == 1) return 1.0;
        if (length <= cells * firstCell) return 1.0;
        double lo = 1.0 + 1e-15, hi = 2.0;
        while (Sum(hi, firstCell, cells) < length) hi *= 2;
        for (int i = 0; i < 200; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (Sum(mid, firstCell, cells) < length) lo = mid; else hi = mid;
        }
        return Math.Pow(0.5 * (lo + hi), cells - 1);
    }

    /// <summary>The C-grid blockMeshDict for <paramref name="model"/> (its Section, MeshSettings and DomainExtents).</summary>
    public static string BuildBlockMeshDict(TypedCaseModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var s = model.Section ?? throw new ContractError("CFD-CASE-SECTION", "The C-grid needs a 2D section case.");
        var mesh = model.EffectiveMesh;
        var dom = model.EffectiveDomain;
        double c = s.ChordMeters, depth = s.DepthMeters;
        double h1 = 2.0 * mesh.FirstLayerHeightMeters;
        int n = s.Upper.Count;
        int k = Enumerable.Range(1, n - 2).MinBy(i => Math.Abs(s.Upper[i].X - SplitChord));
        (double X, double Z) U(int i) => (s.Upper[i].X * c, s.Upper[i].Y * c);
        (double X, double Z) L(int i) => (s.Lower[i].X * c, s.Lower[i].Y * c);
        var te = U(n - 1);
        double xs = U(k).X;
        double radius = Math.Max(dom.UpstreamChords * c + xs, dom.VerticalChords * c);
        double xw = te.X + dom.DownstreamChords * c;
        // A far-field point by the cosine and sine of its angle about the split station (no degree conversion: the placement
        // rule keeps that in one site). The arc meets the aft blocks at 120 deg, ahead of the split, so the split line leaves
        // the wall near its normal; the arc midpoints are at +-150 deg.
        (double X, double Z) Far(double cos, double sin) => (xs + radius * cos, radius * sin);
        double h3 = Math.Sqrt(3) / 2;
        // Vertices in the y = 0 plane (the y = depth plane repeats them at +PlanePoints): 0 TE, 1 and 2 the upper and lower
        // split, 3 and 4 the far field above and below the split, 5 and 6 above and below the TE, 7-9 the outlet (on the cut,
        // top, bottom), 10 the nose, 11 the far field upstream of it. The C front is two blocks split on the line 10-11, so
        // no block has its four vertices on one line (one block from split to split did: blockMesh refused it inward).
        (double X, double Z)[] v =
        [
            te, U(k), L(k), Far(-0.5, h3), Far(-0.5, -h3), (te.X, radius), (te.X, -radius), (xw, te.Z), (xw, radius), (xw, -radius),
            U(0), (xs - radius, U(0).Z)
        ];

        // Tangential cells (x1). A1: split (upper) -> nose; A2: nose -> split (lower). B: TE -> split along the upper surface.
        // C: split -> TE along the lower surface. Wake: TE -> outlet.
        double dsNose = NoseSpacingChords * c, dsSplit = SplitSpacingChords * c, dsTe = TrailingEdgeSpacingChords * c, dsMax = MaxSpacingChords * c;
        double aUpper = Length(Enumerable.Range(0, k + 1).Select(U)), aLower = Length(Enumerable.Range(0, k + 1).Select(L));
        double bLength = Length(Enumerable.Range(k, n - k).Select(U)), cLength = Length(Enumerable.Range(k, n - k).Select(L));
        var (na1, ga1) = Segment(aUpper, dsSplit, dsNose);
        var (na2, ga2) = Segment(aLower, dsNose, dsSplit);
        var (nb1, gb1) = Segment(0.6 * bLength, dsTe, dsMax);
        var (nb2, gb2) = Segment(0.4 * bLength, dsMax, dsSplit);
        var (nc1, gc1) = Segment(0.4 * cLength, dsSplit, dsMax);
        var (nc2, gc2) = Segment(0.6 * cLength, dsMax, dsTe);
        double wake = xw - te.X;
        int nw = NormalCells(wake, dsTe, NormalGrowth);
        double gw = GradingRatio(wake, dsTe, nw);
        string gA1 = F(ga1), gA2 = F(ga2);
        string gB = Multi((0.6 * bLength, nb1, gb1), (0.4 * bLength, nb2, gb2));
        string gC = Multi((0.4 * cLength, nc1, gc1), (0.6 * cLength, nc2, gc2));

        // Normal cells (x2): one count for every block, each edge graded from its own first cell over its own length.
        double Dist(int a, int b) => Math.Sqrt(Sq(v[b].X - v[a].X) + Sq(v[b].Z - v[a].Z));
        double hWake = WakeEndFirstCellChords * c, farTe = FarTrailingEdgeCellChords * c;
        int nn = NormalCells(new[] { Dist(1, 3), Dist(2, 4), Dist(0, 5), Dist(0, 6), Dist(10, 11) }.Max(), h1, NormalGrowth);
        string N(int a, int b, double first) => F(GradingRatio(Dist(a, b), first, nn));

        var sb = new StringBuilder();
        sb.Append("FoamFile\n{\n    version     2.0;\n    format      ascii;\n    class       dictionary;\n    object      blockMeshDict;\n}\n\n");
        sb.Append("// CFD Workbench 2D-section case (Ruling 317): a C-grid around the product's .dat section, one cell deep in y.\n");
        sb.Append("scale   1;\n\nvertices\n(\n");
        foreach (double y in new[] { 0.0, depth })
            foreach (var p in v) sb.Append("    (").Append(F(p.X)).Append(' ').Append(F(y)).Append(' ').Append(F(p.Z)).Append(")\n");
        sb.Append(");\n\nblocks\n(\n");
        Hex(sb, [1, 10, 11, 3], na1, nn, gA1, gA1, N(1, 3, h1), N(10, 11, h1));
        Hex(sb, [10, 2, 4, 11], na2, nn, gA2, gA2, N(10, 11, h1), N(2, 4, h1));
        // The far edges above and below the TE start at a far cell of FarTrailingEdgeCellChords and grow toward the C and the
        // outlet: the cells either
        // side of the lines 1-3 and 2-4 far out are of one size (a wall-like grading there left face weights of 0.0035), and
        // the far cells over the TE are not 0.3 mm wide under 150 mm (that aspect turned a 0.5 mm offset into 79 deg).
        Hex(sb, [0, 1, 3, 5], nb1 + nb2, nn, gB, F(GradingRatio(Dist(5, 3), farTe, nb1 + nb2)), N(0, 5, h1), N(1, 3, h1));
        Hex(sb, [2, 0, 6, 4], nc1 + nc2, nn, gC, F(1 / GradingRatio(Dist(4, 6), farTe, nc1 + nc2)), N(2, 4, h1), N(0, 6, h1));
        Hex(sb, [7, 0, 5, 8], nw, nn, F(1 / gw), F(1 / GradingRatio(wake, farTe, nw)), N(7, 8, hWake), N(0, 5, h1));
        Hex(sb, [0, 7, 9, 6], nw, nn, F(gw), F(GradingRatio(wake, farTe, nw)), N(0, 6, h1), N(7, 9, hWake));
        sb.Append(");\n\nedges\n(\n");
        foreach (int o in new[] { 0, PlanePoints })
        {
            double y = o == 0 ? 0 : depth;
            PolyLine(sb, 0 + o, 1 + o, Enumerable.Range(k + 1, n - k - 2).Reverse().Select(U), y);
            PolyLine(sb, 1 + o, 10 + o, Enumerable.Range(1, k - 1).Reverse().Select(U), y);
            PolyLine(sb, 10 + o, 2 + o, Enumerable.Range(1, k - 1).Select(L), y);
            PolyLine(sb, 2 + o, 0 + o, Enumerable.Range(k + 1, n - k - 2).Select(L), y);
            Arc(sb, 3 + o, 11 + o, Far(-h3, 0.5), y);
            Arc(sb, 11 + o, 4 + o, Far(-h3, -0.5), y);
        }
        sb.Append(");\n\nboundary\n(\n");
        static int[] Side(int a, int b) => [a, b, b + PlanePoints, a + PlanePoints];
        Patch(sb, "wing", "wall", [Side(1, 10), Side(10, 2), Side(0, 1), Side(2, 0)]);
        Patch(sb, "farfield", "patch", [Side(3, 11), Side(11, 4), Side(5, 3), Side(4, 6), Side(5, 8), Side(7, 8), Side(9, 6), Side(7, 9)]);
        int[][] blocks = [[1, 10, 11, 3], [10, 2, 4, 11], [0, 1, 3, 5], [2, 0, 6, 4], [7, 0, 5, 8], [0, 7, 9, 6]];
        Patch(sb, "frontAndBack", "empty", [.. blocks, .. blocks.Select(b => b.Select(i => i + PlanePoints).ToArray())]);
        sb.Append(");\n");
        return sb.ToString();
    }

    private static void Hex(StringBuilder sb, int[] q, int n1, int n2, string g1Inner, string g1Outer, string g2A, string g2B)
    {
        // Edge order: x1 (v0v1, v3v2, v7v6, v4v5), x2 (v0v3, v1v2, v5v6, v4v7), x3 (one cell deep).
        sb.Append("    hex (").Append(string.Join(' ', q)).Append(' ').Append(string.Join(' ', q.Select(i => i + PlanePoints)))
          .Append(") (").Append(n1).Append(' ').Append(n2).Append(" 1) edgeGrading (")
          .Append(g1Inner).Append(' ').Append(g1Outer).Append(' ').Append(g1Outer).Append(' ').Append(g1Inner).Append(' ')
          .Append(g2A).Append(' ').Append(g2B).Append(' ').Append(g2B).Append(' ').Append(g2A).Append(" 1 1 1 1)\n");
    }

    /// <summary>Vertices per plane of the C-grid (the y = depth plane repeats the y = 0 plane at this offset).</summary>
    private const int PlanePoints = 12;

    private static void Arc(StringBuilder sb, int a, int b, (double X, double Z) mid, double y) =>
        sb.Append("    arc ").Append(a).Append(' ').Append(b).Append(" (").Append(F(mid.X)).Append(' ').Append(F(y)).Append(' ').Append(F(mid.Z)).Append(")\n");

    private static void PolyLine(StringBuilder sb, int a, int b, IEnumerable<(double X, double Z)> points, double y)
    {
        sb.Append("    polyLine ").Append(a).Append(' ').Append(b).Append("\n    (\n");
        foreach (var p in points) sb.Append("        (").Append(F(p.X)).Append(' ').Append(F(y)).Append(' ').Append(F(p.Z)).Append(")\n");
        sb.Append("    )\n");
    }

    private static void Patch(StringBuilder sb, string name, string type, int[][] faces)
    {
        sb.Append("    ").Append(name).Append("\n    {\n        type ").Append(type).Append(";\n        faces\n        (\n");
        foreach (var f in faces) sb.Append("            (").Append(string.Join(' ', f)).Append(")\n");
        sb.Append("        );\n    }\n");
    }

    /// <summary>Cells and expansion (last / first) of a geometric run from <paramref name="first"/> to about <paramref name="last"/> over <paramref name="length"/>.</summary>
    private static (int Cells, double Expansion) Segment(double length, double first, double last)
    {
        double r = (length - first) / (length - last);
        int cells = Math.Abs(r - 1) < 1e-9 ? (int)Math.Round(length / first) : (int)Math.Round(1 + Math.Log(last / first) / Math.Log(r));
        return (Math.Max(1, cells), last / first);
    }

    private static string Multi(params (double Length, int Cells, double Expansion)[] parts) =>
        "(" + string.Concat(parts.Select(p => "(" + F(p.Length) + " " + p.Cells.ToString(CultureInfo.InvariantCulture) + " " + F(p.Expansion) + ")")) + ")";

    private static double Length(IEnumerable<(double X, double Z)> points)
    {
        double total = 0;
        (double X, double Z)? last = null;
        foreach (var p in points)
        {
            if (last is { } q) total += Math.Sqrt(Sq(p.X - q.X) + Sq(p.Z - q.Z));
            last = p;
        }
        return total;
    }

    private static double Sum(double r, double first, int cells) => first * (Math.Pow(r, cells) - 1) / (r - 1);

    private static void Triangle(BinaryWriter w, (float X, float Y, float Z) a, (float X, float Y, float Z) b, (float X, float Y, float Z) c)
    {
        w.Write(0f); w.Write(0f); w.Write(0f);
        foreach (var p in new[] { a, b, c }) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
        w.Write((ushort)0);
    }

    private static double Sq(double x) => x * x;

    private static string F(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}
