using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Ruling 317: the 2D-section valid case. One station section of the open design (the product's own .dat), extruded one
/// cell deep with empty front and back patches, meshed as a structured C-grid whose wall columns are the prism layers;
/// the gate's R3 and R5 as they apply to 2D. Pure; zero I/O.
/// </summary>
internal static class SectionCaseTests
{
    internal static void Run()
    {
        Check("SectionCase_RootDat_ChordDepthPerimeterAndRibbonSurface_BluntTrailingEdgeRefused", FromDat);
        Check("OpenFoamEmitter_Section2D_CGridBlockMesh_EmptyFrontAndBack_ArefChordTimesDepth", Emitter);
        Check("SectionCase_CGrid_NormalCellsAndGrading_FirstCellAndRatioBound", Grading);
        Check("TypedCaseModel_Section_HashesNameTheSection_SectionAndMesherMustAgree", Hashes);
        Check("PolyMeshProbe_TwoDimensional_InPlaneLayerCriterion_LeadingAndTrailingEdgeRegionsOnly", Probe2D);
        Check("PolyMeshProbe_Read_SevenCharacterChunksAndComments_SameMeshLayersAndArea", ChunkedRead);
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{what}: expected {expected}; actual {actual}");
    }

    private static void Near(double expected, double actual, double tolerance, string what)
    {
        if (!(Math.Abs(expected - actual) <= tolerance))
            throw new InvalidOperationException($"{what}: expected {expected:R} within {tolerance:R}; actual {actual:R}");
    }

    private static void Throws(string code, Action act)
    {
        try { act(); }
        catch (ContractError e) when (e.Code == code) { return; }
        catch (Exception e) { throw new InvalidOperationException($"expected {code}; actual {e.GetType().Name}: {e.Message}"); }
        throw new InvalidOperationException($"expected {code}; nothing thrown");
    }

    internal static DatExportResult RootDat() =>
        DatExport.Build(FoilSourceTests.Example, "Basic foil", 0, "Root", DatShape.AtStation, DatOrder.Selig, 201, 1);

    /// <summary>The 2D case of the sample model: the root section, its own reference (Aref = c x depth, lRef = c).</summary>
    internal static TypedCaseModel SectionModel()
    {
        var s = SectionCase.FromDat(RootDat(), "Root", 0.0, 0.0);
        var sample = CfdRunModelTests.SampleCase(speed: 7.0);
        return sample with
        {
            Section = s,
            Reference = new RunReference(s.ChordMeters * s.DepthMeters, s.DepthMeters, s.ChordMeters, "frame origin", "body"),
            Bounds = new WingBounds(0.0, s.ChordMeters, 0.0, s.DepthMeters, -0.01, 0.01),
            Mesh = sample.EffectiveMesh with { Mesher = MeshGenerator.SectionCGrid, FirstLayerHeightMeters = 2.5e-6 }
        };
    }

    private static void FromDat()
    {
        var dat = RootDat();
        var s = SectionCase.FromDat(dat, "Root", 0.0, 0.0);
        Near(0.12, s.ChordMeters, 1e-12, "the root chord of the example");
        Near(0.1 * 0.12, s.DepthMeters, 1e-12, "depth is a tenth of the chord");
        Equal(Identity.Blake3(dat.Bytes), s.DatBlake3, "the section names the .dat it came from");
        Equal(201, s.Upper.Count, "201 points per surface");

        // The ribbon (the section extruded across the depth, no caps) read back by the STL reader the 3D gate uses.
        var g = CfMeshSurface.Geometry(SectionCase.BuildRibbonStl(s));
        Near(s.PerimeterMeters * s.DepthMeters, g.HalfWettedAreaSquareMeters, 1e-9, "ribbon area = perimeter x depth");
        Near(2.0 * 0.12, s.PerimeterMeters, 0.12 * 0.1, "a 12 % section's perimeter is a little over two chords");
        Near(0.0, g.MinX, 1e-9, "box min x at the nose");
        Near(0.12, g.MaxX, 1e-9, "box max x at the trailing edge");
        Near(0.0, g.MinY, 1e-12, "box min y");
        Near(s.DepthMeters, g.MaxY, 1e-9, "box max y = depth");
        Near(dat.Upper.Select(p => p.Y).Aggregate(Math.Max) * 0.12, g.MaxZ, 1e-9, "box max z = the upper crest");

        // A blunt trailing edge has no single C-grid vertex: refused, typed.
        var lower = dat.Lower.ToArray();
        lower[^1] = lower[^1] with { Y = lower[^1].Y - 0.002 };
        Throws("CFD-SECTION-TE", () => SectionCase.FromDat(dat with { Lower = lower }, "Root", 0.0, 0.0));
    }

    private static void Emitter()
    {
        var model = SectionModel();
        var s = model.Section!;
        var files = OpenFoamCaseEmitter.EmitCaseFiles(model);
        Equal(true, files.ContainsKey("system/blockMeshDict"), "the C-grid blockMeshDict is emitted");
        Equal(false, files.ContainsKey("system/snappyHexMeshDict") || files.ContainsKey("system/meshDict") || files.ContainsKey(GmshCase.GeoPath),
            "no 3D mesher's dictionary");
        string dict = files["system/blockMeshDict"];
        Equal(6, CountOf(dict, "hex ("), "six blocks: the C front in two, upper and lower aft, two wake blocks");
        Equal(true, dict.Contains("frontAndBack", StringComparison.Ordinal) && dict.Contains("type empty;", StringComparison.Ordinal),
            "front and back are empty");
        Equal(true, dict.Contains("type wall;", StringComparison.Ordinal) && dict.Contains("farfield", StringComparison.Ordinal), "wing wall and far field");
        Equal(false, dict.Contains("symmetry", StringComparison.Ordinal), "no symmetry plane in 2D");
        foreach (string field in files.Keys.Where(k => k.StartsWith("0/", StringComparison.Ordinal)))
        {
            Equal(true, files[field].Contains("frontAndBack\n    {\n        type            empty;", StringComparison.Ordinal), $"{field}: frontAndBack empty");
            Equal(false, files[field].Contains("symmetry", StringComparison.Ordinal), $"{field}: no symmetry patch");
        }
        string control = files["system/controlDict"];
        Equal(true, control.Contains("Aref            " + (s.ChordMeters * s.DepthMeters).ToString("G17", CultureInfo.InvariantCulture) + ";", StringComparison.Ordinal),
            "Aref = chord x depth");
        Equal(true, control.Contains("lRef            " + s.ChordMeters.ToString("G17", CultureInfo.InvariantCulture) + ";", StringComparison.Ordinal),
            "lRef = chord");
    }

    private static void Grading()
    {
        int n = SectionCase.NormalCells(1.5, 5e-6, 1.1);
        double ratio = SectionCase.GradingRatio(1.5, 5e-6, n);
        double r = Math.Pow(ratio, 1.0 / (n - 1));
        Equal(true, r <= 1.1 && r > 1.0, $"per-cell growth {r:R} within the bound");
        double sum = 0, h = 5e-6;
        for (int k = 0; k < n; k++) { sum += h; h *= r; }
        Near(1.5, sum, 1e-6, "the cells fill the edge with a first cell of 5 um");
        double rLess = Math.Pow(SectionCase.GradingRatio(1.5, 5e-6, n - 1), 1.0 / (n - 2));
        Equal(true, rLess > 1.1, "one cell fewer would exceed the growth bound");
    }

    private static void Hashes()
    {
        var model = SectionModel();
        var other = model with { Section = model.Section! with { DatBlake3 = new string('f', 64) } };
        Equal(false, model.ComputeMeshHash() == other.ComputeMeshHash(), "the mesh hash names the section's .dat");
        Equal(false, model.ComputeCaseModelHash() == other.ComputeCaseModelHash(), "the case model hash names the section's .dat");
        Throws("CFD-CASE-SECTION", () => (model with { Mesh = model.EffectiveMesh with { Mesher = MeshGenerator.Gmsh } }).ValidateInputs());
        var threeD = CfdRunModelTests.SampleCase(speed: 7.0);
        Throws("CFD-CASE-SECTION", () => (threeD with { Mesh = threeD.EffectiveMesh with { Mesher = MeshGenerator.SectionCGrid } }).ValidateInputs());
        Near(model.Section!.ChordMeters * model.Section.DepthMeters, model.ForceReferenceArea, 1e-15, "2D Aref");
        Near(threeD.Reference.SRef * 0.5, threeD.ForceReferenceArea, 1e-15, "3D Aref stays the half-model area");
    }

    /// <summary>
    /// A 2D plate mesh: 10 wall faces of 2 mm along x, one cell deep in y (10 mm, empty), 40 cells up in z from 10 um at
    /// 1.15. In-plane, a layer cell is below half its 2 mm wall edge: 33 layers. The 3D criterion (half the square root of
    /// the 2 mm x 10 mm cap) would count 39, so the depth would set the count.
    /// </summary>
    private static void Probe2D()
    {
        var mesh = Plate(nx: 10, nz: 40, dx: 0.002, depth: 0.01, h1: 1e-5, r: 1.15);
        var report = PolyMeshProbe.MeasureWallLayers(mesh) ?? throw new InvalidOperationException("no report");
        Equal(10, report.Faces, "ten wall faces");
        Equal(33, report.MinLayers, "in-plane layer criterion");
        Equal("leading-edge,trailing-edge", string.Join(",", report.Regions.Select(x => x.Region)), "2D regions: no tip and no root");
        Equal(true, report.Regions.All(x => x.Faces > 0), "each 2D region measures faces");
        Near(1.15, report.ExpansionRatioMax, 1e-9, "growth measured from the mesh");
    }

    /// <summary>
    /// FR-074: the gate read each polyMesh file whole into a string, and an 11.6 M-cell faces file (1.23 GB) passed .NET's
    /// string limit; the parser now streams. A reader that hands over 7 characters at a time puts a chunk edge inside nearly
    /// every token, and comments that hold a count and a '(' sit where the header ends: the plate reads to the same arrays,
    /// layer report and area as from whole strings.
    /// </summary>
    private static void ChunkedRead()
    {
        var mesh = Plate(nx: 10, nz: 40, dx: 0.002, depth: 0.01, h1: 1e-5, r: 1.15);
        static string Commented(string text) => text.Insert(text.IndexOf('}') + 1, "\n/* a block comment, 12 ( */\n// a line 3 (\n");
        var chunked = PolyMeshProbe.Read(new Trickle(Commented(mesh.Points)), new Trickle(Commented(mesh.Faces)),
            new Trickle(Commented(mesh.Owner)), new Trickle(Commented(mesh.Neighbour)), mesh.Boundary) ?? throw new InvalidOperationException("no mesh");
        var whole = PolyMeshProbe.Read(mesh) ?? throw new InvalidOperationException("the text did not read");
        Equal(true, chunked.Points.SequenceEqual(whole.Points), "points");
        Equal(true, chunked.Faces.Length == whole.Faces.Length && chunked.Faces.Zip(whole.Faces).All(f => f.First.SequenceEqual(f.Second)), "faces");
        Equal(true, chunked.Owner.SequenceEqual(whole.Owner) && chunked.Neighbour.SequenceEqual(whole.Neighbour), "owner and neighbour");
        var report = PolyMeshProbe.MeasureWallLayers(chunked) ?? throw new InvalidOperationException("no report");
        Equal(10, report.Faces, "ten wall faces");
        Equal(33, report.MinLayers, "the in-plane layer count Probe2D measures from the whole text");
        Near(0.002 * 10 * 0.01, OpenFoamMeshLog.PatchArea(chunked) ?? double.NaN, 1e-15, "the wall's area, 20 mm x 10 mm");
        Equal(true, PolyMeshProbe.Read(new Trickle(mesh.Points), new Trickle(mesh.Faces), new Trickle(mesh.Owner),
            new Trickle(mesh.Neighbour[..(mesh.Neighbour.Length / 2)]), mesh.Boundary) is null, "a cut file reads as null, never a partial mesh");
    }

    /// <summary>A reader that returns at most 7 characters a call.</summary>
    private sealed class Trickle(string text) : TextReader
    {
        private int at;

        public override int Read(char[] buffer, int index, int count)
        {
            int n = Math.Min(Math.Min(count, 7), text.Length - at);
            text.CopyTo(at, buffer, index, n);
            at += n;
            return n;
        }
    }

    private static int CountOf(string text, string what)
    {
        int n = 0, at = 0;
        while ((at = text.IndexOf(what, at, StringComparison.Ordinal)) >= 0) { n++; at += what.Length; }
        return n;
    }

    internal static PolyMeshText Plate(int nx, int nz, double dx, double depth, double h1, double r)
    {
        var zs = new double[nz + 1];
        for (int k = 1; k <= nz; k++) zs[k] = zs[k - 1] + h1 * Math.Pow(r, k - 1);
        int P(int i, int j, int k) => (k * 2 + j) * (nx + 1) + i;
        int C(int i, int k) => k * nx + i;
        var points = new StringBuilder();
        int nPoints = (nx + 1) * 2 * (nz + 1);
        for (int k = 0; k <= nz; k++)
            for (int j = 0; j < 2; j++)
                for (int i = 0; i <= nx; i++)
                    points.Append('(').Append(F(i * dx)).Append(' ').Append(F(j * depth)).Append(' ').Append(F(zs[k])).Append(")\n");
        var faces = new List<int[]>();
        var owner = new List<int>();
        var neighbour = new List<int>();
        // Internal faces: x-normal between (i-1,k) and (i,k); z-normal between (i,k-1) and (i,k).
        for (int k = 0; k < nz; k++)
            for (int i = 1; i < nx; i++) { faces.Add([P(i, 0, k), P(i, 1, k), P(i, 1, k + 1), P(i, 0, k + 1)]); owner.Add(C(i - 1, k)); neighbour.Add(C(i, k)); }
        for (int k = 1; k < nz; k++)
            for (int i = 0; i < nx; i++) { faces.Add([P(i, 0, k), P(i + 1, 0, k), P(i + 1, 1, k), P(i, 1, k)]); owner.Add(C(i, k - 1)); neighbour.Add(C(i, k)); }
        int nInternal = faces.Count;
        int wingStart = faces.Count;
        for (int i = 0; i < nx; i++) { faces.Add([P(i, 0, 0), P(i, 1, 0), P(i + 1, 1, 0), P(i + 1, 0, 0)]); owner.Add(C(i, 0)); }
        int farStart = faces.Count;
        for (int i = 0; i < nx; i++) { faces.Add([P(i, 0, nz), P(i + 1, 0, nz), P(i + 1, 1, nz), P(i, 1, nz)]); owner.Add(C(i, nz - 1)); }
        for (int k = 0; k < nz; k++)
        {
            faces.Add([P(0, 0, k), P(0, 0, k + 1), P(0, 1, k + 1), P(0, 1, k)]); owner.Add(C(0, k));
            faces.Add([P(nx, 0, k), P(nx, 1, k), P(nx, 1, k + 1), P(nx, 0, k + 1)]); owner.Add(C(nx - 1, k));
        }
        int emptyStart = faces.Count;
        for (int k = 0; k < nz; k++)
            for (int i = 0; i < nx; i++)
            {
                faces.Add([P(i, 0, k), P(i, 0, k + 1), P(i + 1, 0, k + 1), P(i + 1, 0, k)]); owner.Add(C(i, k));
                faces.Add([P(i, 1, k), P(i + 1, 1, k), P(i + 1, 1, k + 1), P(i, 1, k + 1)]); owner.Add(C(i, k));
            }
        const string head = "FoamFile\n{\n    version     2.0;\n    format      ascii;\n}\n\n";
        string List(IEnumerable<string> items, int count) => head + count.ToString(CultureInfo.InvariantCulture) + "\n(\n" + string.Join("\n", items) + "\n)\n";
        string boundary = head + "3\n(\n" +
            Patch("wing", "wall", nx, wingStart) +
            Patch("farfield", "patch", emptyStart - farStart, farStart) +
            Patch("frontAndBack", "empty", faces.Count - emptyStart, emptyStart) + ")\n";
        _ = nInternal;
        return new PolyMeshText(
            head + nPoints.ToString(CultureInfo.InvariantCulture) + "\n(\n" + points + ")\n",
            List(faces.Select(f => "4(" + string.Join(' ', f) + ")"), faces.Count),
            List(owner.Select(o => o.ToString(CultureInfo.InvariantCulture)), owner.Count),
            List(neighbour.Select(o => o.ToString(CultureInfo.InvariantCulture)), neighbour.Count),
            boundary);
    }

    private static string Patch(string name, string type, int n, int start) =>
        $"    {name}\n    {{\n        type            {type};\n        nFaces          {n};\n        startFace       {start};\n    }}\n";

    private static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
