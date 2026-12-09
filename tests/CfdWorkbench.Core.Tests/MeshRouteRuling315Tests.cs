using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Ruling 315: the mesh gate rules R1-R5 the CFD lens wrote, the wall-layer probe that measures layers, expansion ratio,
/// regions and the determinant split from the mesh itself, and cfMesh's closed domain surface. Pure; zero I/O.
/// </summary>
internal static class MeshRouteRuling315Tests
{
    private static readonly MeshGateOptions Stationary = new(WallTreatmentKind.WallResolved, MeshKind.UnstructuredOpenFoam, FieldIsStationary: true);

    internal static void Run()
    {
        Check("MeshGate_R1_ValiditySet_FaceWeightGated_FailedCheckCountRecordedNotGated", R1);
        Check("MeshGate_R2_DeterminantReportedBySplit_NotGated", R2);
        Check("MeshGate_R3_RegionCoverageMustMeasureSomething", R3);
        Check("MeshGate_R5_WingAreaAndBoundingBoxAgainstStl", R5);
        Check("PolyMeshProbe_ColumnWalk_CountsLayersRatioFirstHeightAndDeterminantSplit", ProbeColumn);
        Check("CfMeshSurface_ClosedOrientedDomain_RootSectionCutFromSymmetryPlane", SurfaceClosed);
        Check("OpenFoamEmitter_CfMesh_MeshDictReplacesBlockAndSnappy_SnappyBytesUnchanged", EmitterCfMesh);
        Check("CheckMeshLog_NegativeVolume_IsMeasuredNotUnreadable", NegativeVolumeLog);
    }

    // The Core harness's Equal has no message; these keep the rule named in the FAIL line.
    private static void Equal<T>(T expected, T actual) => IdentityTests.Equal(expected, actual);

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{what}: expected {expected}; actual {actual}");
    }

    private static MeshGateResult Gate(MeshMetrics m) => MeshGateEvaluator.EvaluateMeshGate(m, Stationary);

    private static void R1()
    {
        var good = CfdRunModelTests.GoodMetrics();
        Equal(true, Gate(good).Passed, "the good fixture passes");
        string[] reportOnly = ["Concave cells (using face planes)", "Cells with small determinant (< 0.001)"];
        var counted = Gate(good with { FailedCheckMeshCount = 2, FailedCheckNames = reportOnly });
        Equal(true, counted.Passed, "R1: the report-only failures are recorded, not gated");
        Equal(false, Gate(good with { FailedCheckMeshCount = 3, FailedCheckNames = reportOnly }).Passed,
            "R1 (lens F1): a failed check that is not report-only fails, named or not");
        Equal(false, Gate(good with { FailedCheckMeshCount = 1, FailedCheckNames = ["Error in face tets"] }).Passed,
            "R1 (lens F1): a named failure outside the report-only set fails");
        Equal(2, counted.FailedCheckNames?.Count ?? -1, "R1: the failed checks are recorded by name");
        Equal(false, Gate(good with { MinFaceWeight = 0.049 }).Passed, "R1: face weight below 0.05 fails");
        Equal(true, Gate(good with { MinFaceWeight = 0.05 }).Passed, "R1: face weight 0.05 passes");
        Equal(false, Gate(good with { MinFaceWeight = double.NaN }).Passed, "R1: an unmeasured face weight fails closed");
        Equal(0.2, Gate(good).MinFaceWeight, "R1: the face weight is reported");
        Equal(false, Gate(good with { InvalidFaces = 1 }).Passed, "R1: face pyramids stay gated");
        Equal(false, Gate(good with { OpenCells = 1 }).Passed, "R1: open cells stay gated");
    }

    private static void R2()
    {
        var good = CfdRunModelTests.GoodMetrics();
        var r = Gate(good with { MinCellDeterminantLayer = 2.8e-4, MinCellDeterminantCore = 0.0009 });
        Equal(true, r.Passed, "R2: the determinant is reported, not gated");
        Equal(2.8e-4, r.MinCellDeterminantLayer, "R2: the layer minimum is reported");
        Equal(0.0009, r.MinCellDeterminantCore, "R2: the core minimum is reported");
        Equal(true, r.DeterminantSplitComputed, "R2: the split is marked computed");
        var unsplit = Gate(good with { DeterminantSplitComputed = false, MinCellDeterminantLayer = double.NaN, MinCellDeterminantCore = double.NaN,
            MinFaceWeight = double.NaN, LayerCoverage20PlusFraction = double.NaN, LayerCoverage10PlusFraction = double.NaN });
        Equal(false, unsplit.DeterminantSplitComputed, "R2: a missing split reads 'not computed'");
        // Lens F4: an unmeasured value is written as null, never NaN (NaN cannot be written as JSON or persisted).
        string json = System.Text.Json.JsonSerializer.Serialize(unsplit);
        Equal(false, json.Contains("NaN", StringComparison.Ordinal), "F4: no NaN in the serialised gate result");
    }

    private static void R3()
    {
        var good = CfdRunModelTests.GoodMetrics();
        Equal(false, Gate(good with { RegionCoverage = [] }).Passed, "R3: no region measured fails");
        Equal(false, Gate(good with { RegionCoverage = [.. good.RegionCoverage, new RegionLayerCoverage("root", 0, 0.0, 0.0, 0)] }).Passed,
            "R3: a region with no faces fails");
        Equal(false, Gate(good with { RegionCoverage = [.. good.RegionCoverage, new RegionLayerCoverage("tip", 9, 0.0, 0.99, 120)] }).Passed,
            "R3: a region with a face below 10 layers fails");
        Equal(false, Gate(good with { LayerCoverage20PlusFraction = 0.0 }).Passed, "R3: layer coverage stays gated");
    }

    private static void R5()
    {
        var good = CfdRunModelTests.GoodMetrics();
        var g = good.Geometry!;
        Equal(false, Gate(good with { Geometry = null }).Passed, "R5: unmeasured geometry fails closed");
        Equal(false, Gate(good with { Geometry = g with { AreaDeviationFraction = -0.0128 } }).Passed, "R5: area -1.28 % fails");
        Equal(true, Gate(good with { Geometry = g with { AreaDeviationFraction = -0.01 } }).Passed, "R5: area -1.00 % passes");
        Equal(false, Gate(good with { Geometry = g with { MaxAxisDeviationMeters = 0.00123 } }).Passed, "R5: a 1.23 mm TE cut fails");
        Equal(true, Gate(good with { Geometry = g with { MaxAxisDeviationMeters = 0.0003 } }).Passed, "R5: 0.3 mm passes");
        Equal(g, Gate(good).Geometry, "R5: the geometry deviation is reported");
    }

    /// <summary>
    /// One wall face (1 m x 1 m at z = 0) under 22 hex layers of height 0.001 * 1.15^k, then a 1 m cube (a core cell).
    /// Expected: 22 layers, ratio 1.15, first height 0.001; the determinant split puts the cube's value in the core.
    /// </summary>
    private static void ProbeColumn()
    {
        // Configuration 3 (cfMesh): polyMesh/neighbour padded to nFaces with -1 for boundary faces measures like the plain list.
        var plainZ = new List<double> { 0.0 };
        for (int k = 0; k < 22; k++) plainZ.Add(plainZ[^1] + 0.001 * Math.Pow(1.15, k));
        plainZ.Add(plainZ[^1] + 1.0);
        var plain = Column(plainZ);
        int nFaces = PolyMeshProbe.ParseFaces(plain.Faces)!.Length;
        var inner = PolyMeshProbe.ParseLabelList(plain.Neighbour)!;
        int[] padList = [.. inner, .. Enumerable.Repeat(-1, nFaces - inner.Length)];
        var padded = plain with { Neighbour = $"{padList.Length}\n(\n{string.Join("\n", padList)}\n)\n" };
        var pr = PolyMeshProbe.MeasureWallLayers(padded, null, "wing");
        var qr = PolyMeshProbe.MeasureWallLayers(plain, null, "wing")!;
        Equal(true, pr is not null && pr.MinLayers == qr.MinLayers && pr.ExpansionRatioMax == qr.ExpansionRatioMax,
            $"padded neighbour list: {pr?.MinLayers} layers vs {qr.MinLayers}");

        // Lens F2: 19 equal layers and then one 3x jump. The per-column maximum adjacent ratio is 3, never the 1.06 average.
        var jump = new List<double> { 0.0 };
        for (int k = 0; k < 19; k++) jump.Add(jump[^1] + 0.001);
        jump.Add(jump[^1] + 0.003);
        jump.Add(jump[^1] + 1.0);
        var j = PolyMeshProbe.MeasureWallLayers(Column(jump), null, "wing")!;
        Equal(20, j.MinLayers, "F2: the jump column has 20 layers");
        Equal(true, Math.Abs(j.ExpansionRatioMax - 3.0) < 1e-9, $"F2: the largest adjacent ratio is measured: {j.ExpansionRatioMax}");
        Equal(true, j.ExpansionRatioP95 > MeshGateEvaluator.MaxLayerExpansionRatioLimit, "F2: the jump fails the 1.2 expansion limit");

        const int nLayers = 22;
        var z = new List<double> { 0.0 };
        for (int k = 0; k < nLayers; k++) z.Add(z[^1] + 0.001 * Math.Pow(1.15, k));
        z.Add(z[^1] + 1.0);
        var mesh = Column(z);
        var det = new StringBuilder("FoamFile\n{\n    class volScalarField;\n}\ninternalField nonuniform List<scalar> ")
            .Append(nLayers + 1).Append("\n(\n");
        for (int c = 0; c < nLayers; c++) det.Append("0.0004\n");
        det.Append("0.9\n)\n;\n");

        var r = PolyMeshProbe.MeasureWallLayers(mesh, det.ToString(), "wing")
            ?? throw new InvalidOperationException("probe returned null");
        Equal(1, r.Faces);
        Equal(nLayers, r.MinLayers, "layers counted from the mesh");
        Equal(1.0, r.AtLeast20Fraction);
        Equal(true, Math.Abs(r.ExpansionRatioP95 - 1.15) < 1e-9, $"expansion ratio measured: {r.ExpansionRatioP95}");
        Equal(true, Math.Abs(r.FirstLayerHeightMedian - 0.001) < 1e-12, $"first layer height: {r.FirstLayerHeightMedian}");
        Equal(true, r.DeterminantSplitComputed);
        Equal(0.0004, r.MinDeterminantLayer, "layer cells' minimum");
        Equal(0.9, r.MinDeterminantCore, "the core cell's minimum is not the layer minimum");
        Equal(1.0, r.LayerFractionBelowDeterminantLimit);
        Equal(4, r.Regions.Count, "leading edge, trailing edge, tip and root");
        Equal("leading-edge:0,trailing-edge:0,tip:1,root:1", string.Join(",", r.Regions.Select(g => g.Region + ":" + g.Faces)),
            "a one-face patch has no chord, so no edge region; it is both span ends");

        var noField = PolyMeshProbe.MeasureWallLayers(mesh, null, "wing")!;
        Equal(false, noField.DeterminantSplitComputed, "no field: split not computed");
        Equal(true, double.IsNaN(noField.MinDeterminantLayer) && double.IsNaN(noField.MinDeterminantCore), "no field: both NaN, never one shared minimum");
        Equal(true, PolyMeshProbe.MeasureWallLayers(mesh, null, "absent") is null, "an absent patch is null, never zero layers");
    }

    /// <summary>A stack of hex cells over one quad; cell k spans z[k]..z[k+1]. Patch "wing" is the bottom face.</summary>
    private static PolyMeshText Column(List<double> z)
    {
        int nCells = z.Count - 1;
        var pts = new StringBuilder();
        pts.Append(Header("vectorField", "points")).Append(4 * z.Count).Append("\n(\n");
        foreach (double h in z)
            foreach (var (x, y) in new[] { (0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0) })
                pts.Append('(').Append(F(x)).Append(' ').Append(F(y)).Append(' ').Append(F(h)).Append(")\n");
        pts.Append(")\n");

        // Internal faces first (between cell k and k+1 at level k+1), then the wing (level 0), then the sides and the top.
        var faces = new List<int[]>();
        var owner = new List<int>();
        var neighbour = new List<int>();
        int P(int level, int corner) => 4 * level + corner;
        for (int k = 0; k < nCells - 1; k++)
        {
            faces.Add([P(k + 1, 0), P(k + 1, 1), P(k + 1, 2), P(k + 1, 3)]);
            owner.Add(k);
            neighbour.Add(k + 1);
        }
        int wingStart = faces.Count;
        faces.Add([P(0, 0), P(0, 3), P(0, 2), P(0, 1)]);
        owner.Add(0);
        int sideStart = faces.Count;
        for (int k = 0; k < nCells; k++)
            for (int s = 0; s < 4; s++)
            {
                faces.Add([P(k, s), P(k, (s + 1) % 4), P(k + 1, (s + 1) % 4), P(k + 1, s)]);
                owner.Add(k);
            }
        faces.Add([P(nCells, 0), P(nCells, 1), P(nCells, 2), P(nCells, 3)]);
        owner.Add(nCells - 1);

        string List(IEnumerable<int> v, string obj, string cls) =>
            Header(cls, obj) + v.Count().ToString(CultureInfo.InvariantCulture) + "\n(\n" + string.Join("\n", v) + "\n)\n";
        string faceText = Header("faceList", "faces") + faces.Count.ToString(CultureInfo.InvariantCulture) + "\n(\n" +
                          string.Concat(faces.Select(f => "4(" + string.Join(" ", f) + ")\n")) + ")\n";
        string boundary = Header("polyBoundaryMesh", "boundary") + "2\n(\n" +
                          $"    wing\n    {{\n        type wall;\n        nFaces 1;\n        startFace {wingStart};\n    }}\n" +
                          $"    farfield\n    {{\n        type patch;\n        nFaces {faces.Count - sideStart};\n        startFace {sideStart};\n    }}\n)\n";
        return new PolyMeshText(pts.ToString(), faceText, List(owner, "owner", "labelList"), List(neighbour, "neighbour", "labelList"), boundary);
    }

    private static string Header(string cls, string obj) =>
        $"FoamFile\n{{\n    format ascii;\n    class {cls};\n    note \"nPoints:1 nCells:1\";\n    object {obj};\n}}\n// * * //\n\n";

    /// <summary>
    /// A closed diamond-section wing, 100 mm chord, 10 mm thick, 300 mm span, root cap on y = 0 and a tip cap, as a
    /// binary STL in mm with outward normals; the built domain must be closed and consistently oriented.
    /// </summary>
    private static void SurfaceClosed()
    {
        var section = new (double X, double Z)[] { (0, 0), (50, -5), (100, 0), (50, 5) };   // counter-clockwise seen from +y
        var tris = new List<((double, double, double), (double, double, double), (double, double, double))>();
        for (int i = 0; i < 4; i++)
        {
            var a = section[i];
            var b = section[(i + 1) % 4];
            var a0 = (a.X, 0.0, a.Z); var b0 = (b.X, 0.0, b.Z); var a1 = (a.X, 300.0, a.Z); var b1 = (b.X, 300.0, b.Z);
            tris.Add((a0, a1, b1)); tris.Add((a0, b1, b0));
        }
        var s = section.Select(p => (p.X, 0.0, p.Z)).ToArray();
        var t = section.Select(p => (p.X, 300.0, p.Z)).ToArray();
        tris.Add((s[0], s[1], s[2])); tris.Add((s[0], s[2], s[3]));   // root cap (normal -y)
        tris.Add((t[0], t[2], t[1])); tris.Add((t[0], t[3], t[2]));   // tip cap (normal +y)
        byte[] stl = Binary(tris);

        var geo = CfMeshSurface.Geometry(stl);
        double sideArea = 4 * Math.Sqrt(50 * 50 + 5 * 5) * 300 * 1e-6;
        double capArea = 0.5 * 100 * 10 * 1e-6;
        Equal(true, Math.Abs(geo.HalfWettedAreaSquareMeters - (sideArea + capArea)) < 1e-12, $"half wetted area: {geo.HalfWettedAreaSquareMeters}");
        Equal(true, Math.Abs(geo.MaxX - 0.1) < 1e-15, "box in metres");

        string text = CfMeshSurface.Build(stl, -1.2, 2.5, 1.0, -1.0, 1.0);
        var solids = new Dictionary<string, List<double[][]>>(StringComparer.Ordinal);
        string current = "";
        var verts = new List<double[]>();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("solid ", StringComparison.Ordinal)) { current = line[6..]; solids[current] = []; }
            else if (line.StartsWith("vertex ", StringComparison.Ordinal))
            {
                verts.Add([.. line[7..].Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture))]);
                if (verts.Count == 3) { solids[current].Add([.. verts]); verts.Clear(); }
            }
        }
        Equal("wing,symmetry,farfield", string.Join(",", solids.Keys), "one solid per patch");
        Equal(10, solids["wing"].Count, "the wing without its two root-cap triangles");
        Equal(10, solids["farfield"].Count, "five far-field faces");

        // Closed and consistently oriented: every directed edge's reverse occurs exactly once.
        var directed = new Dictionary<string, int>(StringComparer.Ordinal);
        string K(double[] p) => string.Join(",", p.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
        foreach (var tri in solids.Values.SelectMany(x => x))
            for (int i = 0; i < 3; i++)
            {
                string key = K(tri[i]) + ">" + K(tri[(i + 1) % 3]);
                directed[key] = directed.GetValueOrDefault(key) + 1;
            }
        Equal(true, directed.Values.All(v => v == 1), "no directed edge repeats");
        Equal(true, directed.Keys.All(k => { var p = k.Split('>'); return directed.ContainsKey(p[1] + ">" + p[0]); }), "every edge is shared by two triangles");

        double symArea = solids["symmetry"].Sum(tri => 0.5 * Math.Abs((tri[1][0] - tri[0][0]) * (tri[2][2] - tri[0][2]) - (tri[1][2] - tri[0][2]) * (tri[2][0] - tri[0][0])));
        Equal(true, Math.Abs(symArea - (3.7 * 2.0 - capArea)) < 1e-9, $"symmetry plane = rectangle - root section: {symArea}");
        Equal(true, solids["symmetry"].All(tri => tri.All(p => p[1] == 0.0)), "the symmetry plane is y = 0");
    }

    private static void NegativeVolumeLog()
    {
        // The lines of run b3698f67's log.checkMesh (cfMesh configuration 1) that carry the gate's inputs. checkMesh
        // prints "Minimum negative volume" instead of "Min volume" when a cell is inverted; that is the mesh to report.
        const string log = """
                cells:            2327908
            Checking geometry...
                Overall domain bounding box (-1.44 -4.5887455e-11 -1.4472) (3 3.15 1.44874)
             ***Zero or negative cell volume detected.  Minimum negative volume: -2.2952864e-10, Number of negative volume cells: 1497
                Mesh non-orthogonality Max: 175.09131 average: 9.3674444
             ***Error in face pyramids: 11414 faces are incorrectly oriented.
             ***Max skewness = 5726.7758, 3724 highly skew faces detected which may impair the quality of the results
                Cell determinant (wellposedness) : minimum: 1.1814176e-11 average: 0.63172513
                Face interpolation weight : minimum: 1.0058194e-05 average: 0.48170712
            Failed 10 mesh checks.
            """;
        var s = OpenFoamMeshLog.ParseCheckMesh(log);
        Equal(-2.2952864e-10, s.MinCellVolume, "the negative minimum volume is the measured minimum");
        Equal(11414, s.InvalidFaces, "inverted face pyramids");
        Equal(10, s.FailedChecks, "failed checks");
    }

    private static void EmitterCfMesh()
    {
        var snappy = CfdRunModelTests.SampleCase(speed: 7.0);
        var cf = snappy with { Mesh = snappy.EffectiveMesh with { Mesher = MeshGenerator.CfMesh } };
        var a = OpenFoamCaseEmitter.EmitCaseFiles(snappy);
        var b = OpenFoamCaseEmitter.EmitCaseFiles(cf);
        Equal(true, a.ContainsKey("system/snappyHexMeshDict") && a.ContainsKey("system/blockMeshDict") && !a.ContainsKey("system/meshDict"));
        Equal(true, b.ContainsKey("system/meshDict") && !b.ContainsKey("system/snappyHexMeshDict") && !b.ContainsKey("system/blockMeshDict"));
        Equal(true, b["system/meshDict"].Contains("maxFirstLayerThickness", StringComparison.Ordinal), "boundary layers on the wing");
        Equal(true, b["system/meshDict"].Contains("surfaceFile \"constant/triSurface/domain.fms\";", StringComparison.Ordinal), "the feature-edge surface");
        Equal(snappy.ComputeMeshHash(), (snappy with { Mesh = snappy.EffectiveMesh with { Mesher = MeshGenerator.SnappyHexMesh } }).ComputeMeshHash(),
            "the default mesher keeps the mesh hash");
        Equal(false, snappy.ComputeMeshHash() == cf.ComputeMeshHash(), "cfMesh is a different mesh");
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(b);
        // Run ba021284 (cfMesh configuration 1): checkMesh refused "Symmetry plane 'symmetry' is not planar" for a face
        // normal 1e-7 off the average. A cfMesh case uses the generic symmetry constraint in the mesh and every field;
        // a snappy case keeps symmetryPlane and its bytes.
        Equal(true, b["system/meshDict"].Contains("type symmetry;", StringComparison.Ordinal), "cfMesh: symmetry patch type");
        // Configuration 2 (run b3698f67 inverted 1497 cells while refining the layers): untangle and optimise the layers
        // and keep the cells on the surface geometry; every keyword is in v2512's libmeshLibrary.so.
        Equal(false, b["system/meshDict"].Contains("enforceGeometryConstraints", StringComparison.Ordinal), "configuration 3: run 43f3fa05 stopped meshing under it");
        foreach (string key in (string[])["untangleLayers 1;", "optimiseLayer 1;", "nSmoothNormals 5;",
                     "maxNumIterations 10;", "featureSizeFactor 0.3;", "reCalculateNormals 1;", "relThicknessTol 0.1;"])
            Equal(true, b["system/meshDict"].Contains(key, StringComparison.Ordinal), "configuration 2: " + key);
        string[] fields = [.. b.Keys.Where(k => k.StartsWith("0/", StringComparison.Ordinal))];
        Equal(true, fields.Length > 0 && fields.All(k => !b[k].Contains("symmetryPlane", StringComparison.Ordinal)
            && b[k].Contains("type            symmetry;", StringComparison.Ordinal)), "cfMesh: every field uses symmetry");
        Equal(true, a.Keys.Where(k => k.StartsWith("0/", StringComparison.Ordinal)).All(k => a[k].Contains("symmetryPlane", StringComparison.Ordinal)),
            "snappy keeps symmetryPlane");
    }

    private static byte[] Binary(List<((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C)> tris)
    {
        var bytes = new byte[84 + 50 * tris.Count];
        BitConverter.GetBytes(tris.Count).CopyTo(bytes, 80);
        for (int t = 0; t < tris.Count; t++)
        {
            int o = 84 + 50 * t + 12;
            var (a, b, c) = tris[t];
            float[] v = [(float)a.X, (float)a.Y, (float)a.Z, (float)b.X, (float)b.Y, (float)b.Z, (float)c.X, (float)c.Y, (float)c.Z];
            for (int k = 0; k < 9; k++) BitConverter.GetBytes(v[k]).CopyTo(bytes, o + 4 * k);
        }
        return bytes;
    }

    private static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
