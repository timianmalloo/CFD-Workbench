using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace W9M4Trial;

/// <summary>
/// Red-first tests for W9 M4 cfMesh preparation (C1/C2, named patches, TE boxes, diff guard)
/// and judging (cfMesh step names, -1-padded neighbour list, exit-0 early termination, empty log, red words).
/// </summary>
internal static class CfMeshSelfTests
{
    public static void Run(string repoRoot)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "w9-m4-cfmesh-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            VerifyPrepareAndDiffGuard(repoRoot, Path.Combine(tempRoot, "prep"));
            VerifyJudgeNormalAndEarlyStop(repoRoot, Path.Combine(tempRoot, "judgeA"));
            VerifyJudgeIncompleteAndEmptyLog(repoRoot, Path.Combine(tempRoot, "judgeB"));
            Console.WriteLine("CFMESH SELF-TEST PASSED: C1/C2 prepare, domain.stl named patches, TE boxes, diff guard, -1-padded neighbour, exit-0 termination, and red words verified.");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static void VerifyPrepareAndDiffGuard(string repoRoot, string dir)
    {
        CasePreparer.Run(repoRoot, dir, trial: CasePreparer.CfMeshTrial);

        if (!Directory.Exists(Path.Combine(dir, "C1")) || !Directory.Exists(Path.Combine(dir, "C2")))
            throw new InvalidOperationException("cfMesh prepare must emit C1 and C2.");
        if (Directory.Exists(Path.Combine(dir, "S1")) || Directory.Exists(Path.Combine(dir, "T1")))
            throw new InvalidOperationException("cfMesh prepare must not emit snappy rows S1 or T1.");

        foreach (string id in new[] { "C1", "C2" })
        {
            string rowDir = Path.Combine(dir, id);
            string meshDictPath = Path.Combine(rowDir, "system", "meshDict");
            string domainStlPath = Path.Combine(rowDir, "constant", "triSurface", "domain.stl");
            string wingStlPath = Path.Combine(rowDir, "constant", "triSurface", "wing.stl");

            if (!File.Exists(meshDictPath))
                throw new InvalidOperationException($"{id} missing system/meshDict.");
            if (File.Exists(Path.Combine(rowDir, "system", "snappyHexMeshDict")) || File.Exists(Path.Combine(rowDir, "system", "blockMeshDict")))
                throw new InvalidOperationException($"{id} must not emit snappyHexMeshDict or blockMeshDict.");
            if (!File.Exists(domainStlPath) || !File.Exists(wingStlPath))
                throw new InvalidOperationException($"{id} missing domain.stl or wing.stl.");

            string stlText = BluntSurface.ReadAllTextShared(domainStlPath);
            foreach (string solid in new[] { "wing", "symmetry", "farfield" })
            {
                if (!stlText.Contains($"solid {solid}\n", StringComparison.Ordinal) ||
                    !stlText.Contains($"endsolid {solid}\n", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"{id} domain.stl missing named patch '{solid}'.");
                }
            }
        }

        // Verify trial-meta.json records cfmesh trial and TE boxes.
        string metaPath = Path.Combine(dir, "trial-meta.json");
        using (var doc = JsonDocument.Parse(BluntSurface.ReadAllTextShared(metaPath)))
        {
            var root = doc.RootElement;
            if (root.GetProperty("trialName").GetString() != "cfmesh")
                throw new InvalidOperationException("trial-meta.json missing trialName='cfmesh'.");
            if (root.GetProperty("teBoxes").GetArrayLength() != 5)
                throw new InvalidOperationException("trial-meta.json expected 5 trailing-edge refinement boxes.");
        }

        // Verify C1 vs C2 diff guard accepts valid pair and rejects unauthorized drift.
        var c1Text = ReadCaseTextFiles(Path.Combine(dir, "C1"));
        var c2Text = ReadCaseTextFiles(Path.Combine(dir, "C2"));
        _ = CasePreparer.VerifyAndCollectC1C2Diff(c1Text, c2Text);

        var badLayers = new SortedDictionary<string, string>(c2Text, StringComparer.Ordinal);
        badLayers["system/meshDict"] = badLayers["system/meshDict"].Replace("nLayers 20;", "nLayers 15;", StringComparison.Ordinal);
        AssertThrows("nLayers drift", () => CasePreparer.VerifyAndCollectC1C2Diff(c1Text, badLayers));

        var badFirstLayer = new SortedDictionary<string, string>(c2Text, StringComparer.Ordinal);
        badFirstLayer["system/meshDict"] = Regex.Replace(badFirstLayer["system/meshDict"], @"maxFirstLayerThickness\s+[^;]+;", "maxFirstLayerThickness 1e-05;", RegexOptions.CultureInvariant);
        AssertThrows("maxFirstLayerThickness drift", () => CasePreparer.VerifyAndCollectC1C2Diff(c1Text, badFirstLayer));

        var badRatio = new SortedDictionary<string, string>(c2Text, StringComparer.Ordinal);
        badRatio["system/meshDict"] = Regex.Replace(badRatio["system/meshDict"], @"thicknessRatio\s+[^;]+;", "thicknessRatio 1.2;", RegexOptions.CultureInvariant);
        AssertThrows("thicknessRatio drift", () => CasePreparer.VerifyAndCollectC1C2Diff(c1Text, badRatio));

        var badDiscont = new SortedDictionary<string, string>(c2Text, StringComparer.Ordinal);
        badDiscont["system/meshDict"] = badDiscont["system/meshDict"].Replace("allowDiscontinuity 1;", "allowDiscontinuity 0;", StringComparison.Ordinal);
        AssertThrows("missing allowDiscontinuity change", () => CasePreparer.VerifyAndCollectC1C2Diff(c1Text, badDiscont));

        var badExtraFile = new SortedDictionary<string, string>(c2Text, StringComparer.Ordinal)
        {
            ["system/extraDict"] = "// unexpected\n"
        };
        AssertThrows("extra file difference", () => CasePreparer.VerifyAndCollectC1C2Diff(c1Text, badExtraFile));
    }

    private static void VerifyJudgeNormalAndEarlyStop(string repoRoot, string dir)
    {
        CasePreparer.Run(repoRoot, dir, trial: CasePreparer.CfMeshTrial);

        // C1: valid cartesianMesh log, -1-padded neighbour list (cfMesh format), valid checkMesh log -> failed (bad 1-cell mesh).
        PlantCfMeshRow(Path.Combine(dir, "C1"), cartesianLog: "Finished generating mesh\nEnd\n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);

        // C2: cartesianMesh exited 0 AND polyMesh is on disk, BUT log contains "Meshing process terminated!" -> crashed (never judged).
        PlantCfMeshRow(Path.Combine(dir, "C2"), cartesianLog: "Warning: cannot untangle\nMeshing process terminated!\n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);

        var (trialWord, rows) = TrialJudge.Judge(repoRoot, dir); // auto-detects cfmesh trial
        if (rows.Count != 2) throw new InvalidOperationException($"Expected 2 cfMesh rows, got {rows.Count}.");
        AssertEq("CfMeshA.C1.Id", "C1", rows[0].Id);
        AssertEq("CfMeshA.C1.Word", "failed", rows[0].Word);
        AssertEq("CfMeshA.C2.Id", "C2", rows[1].Id);
        AssertEq("CfMeshA.C2.Word", "crashed", rows[1].Word);
        AssertEq("CfMeshA.trialWord", "failed", trialWord);

        if (rows[0].Gate is null || rows[0].Gate!.Passed || rows[0].Gate!.Failures.Count == 0)
            throw new InvalidOperationException("C1 planted bad cfMesh must produce failing MeshGateResult.");
        if (rows[0].SurfaceDistanceMm is null || !double.IsFinite(rows[0].SurfaceDistanceMm!.HausdorffMaxMm))
            throw new InvalidOperationException("C1 planted bad cfMesh missing finite SurfaceDistanceMm.");
        if (rows[1].Gate is not null)
            throw new InvalidOperationException("C2 early-terminated cartesianMesh must not be gated.");
    }

    private static void VerifyJudgeIncompleteAndEmptyLog(string repoRoot, string dir)
    {
        CasePreparer.Run(repoRoot, dir, trial: CasePreparer.CfMeshTrial);

        // C1: cartesianMesh exited 0 with empty log -> crashed (cannot prove mesh completed).
        PlantCfMeshRow(Path.Combine(dir, "C1"), cartesianLog: "   \n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);

        // C2: cap-killed during cartesianMesh -> unmeshed.
        string c2 = Path.Combine(dir, "C2");
        string meta = Path.Combine(c2, "meta");
        Directory.CreateDirectory(meta);
        File.WriteAllText(Path.Combine(meta, "processor.txt"), "Synthetic Test CPU\n");
        File.WriteAllText(Path.Combine(meta, "uname-m.txt"), "x86_64\n");
        File.WriteAllText(Path.Combine(meta, "exit.surfaceFeatureEdges"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.cartesianMesh"), "137\n");
        File.WriteAllText(Path.Combine(meta, "cap.surfaceFeatureEdges"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.cartesianMesh"), "memory\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.cartesianMesh"), "120.0\n");
        File.WriteAllText(Path.Combine(meta, "time.cartesianMesh"), "\tMaximum resident set size (kbytes): 14050000\n");
        File.WriteAllText(Path.Combine(meta, "mesh_written.txt"), "0\n");

        var (trialWord, rows) = TrialJudge.Judge(repoRoot, dir, trial: CasePreparer.CfMeshTrial);
        AssertEq("CfMeshB.C1.Word", "crashed", rows[0].Word);
        AssertEq("CfMeshB.C2.Word", "unmeshed", rows[1].Word);
        AssertEq("CfMeshB.trialWord", "incomplete", trialWord);
    }

    private static void PlantCfMeshRow(
        string caseDir,
        string cartesianLog,
        bool padNeighbourWithMinusOne,
        bool includeCellDeterminant,
        bool meshWritten)
    {
        string meta = Path.Combine(caseDir, "meta");
        string poly = Path.Combine(caseDir, "constant", "polyMesh");
        Directory.CreateDirectory(meta);
        Directory.CreateDirectory(poly);

        File.WriteAllText(Path.Combine(meta, "processor.txt"), "Synthetic Test CPU\n");
        File.WriteAllText(Path.Combine(meta, "uname-m.txt"), "x86_64\n");
        File.WriteAllText(Path.Combine(meta, "exit.surfaceFeatureEdges"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.cartesianMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.checkMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "cap.surfaceFeatureEdges"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.cartesianMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.checkMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.surfaceFeatureEdges"), "1.0\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.cartesianMesh"), "18.5\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.checkMesh"), "2.0\n");
        File.WriteAllText(Path.Combine(meta, "time.cartesianMesh"), "\tMaximum resident set size (kbytes): 204800\n");
        File.WriteAllText(Path.Combine(meta, "mesh_written.txt"), meshWritten ? "1\n" : "0\n");
        File.WriteAllText(Path.Combine(caseDir, "log.cartesianMesh"), cartesianLog);

        File.WriteAllText(Path.Combine(poly, "points"),
            "FoamFile { version 2.0; format ascii; class vectorField; object points; }\n" +
            "8\n(\n(0 0 0)\n(0.1 0 0)\n(0.1 0.1 0)\n(0 0.1 0)\n(0 0 0.1)\n(0.1 0 0.1)\n(0.1 0.1 0.1)\n(0 0.1 0.1)\n)\n");
        File.WriteAllText(Path.Combine(poly, "faces"),
            "FoamFile { version 2.0; format ascii; class faceList; object faces; }\n" +
            "6\n(\n4(0 4 7 3)\n4(1 2 6 5)\n4(0 1 5 4)\n4(3 7 6 2)\n4(0 3 2 1)\n4(4 5 6 7)\n)\n");
        File.WriteAllText(Path.Combine(poly, "owner"),
            "FoamFile { version 2.0; format ascii; class labelList; object owner; }\n6\n(\n0\n0\n0\n0\n0\n0\n)\n");
        File.WriteAllText(Path.Combine(poly, "neighbour"),
            padNeighbourWithMinusOne
                ? "FoamFile { version 2.0; format ascii; class labelList; object neighbour; }\n6\n(\n-1\n-1\n-1\n-1\n-1\n-1\n)\n"
                : "FoamFile { version 2.0; format ascii; class labelList; object neighbour; }\n0\n(\n)\n");
        File.WriteAllText(Path.Combine(poly, "boundary"),
            "FoamFile { version 2.0; format ascii; class polyBoundaryMesh; object boundary; }\n" +
            "3\n(\n    farfield\n    {\n        type patch;\n        nFaces 4;\n        startFace 0;\n    }\n" +
            "    symmetry\n    {\n        type symmetry;\n        nFaces 1;\n        startFace 4;\n    }\n" +
            "    wing\n    {\n        type wall;\n        nFaces 1;\n        startFace 5;\n    }\n)\n");

        if (includeCellDeterminant)
        {
            Directory.CreateDirectory(Path.Combine(caseDir, "0"));
            File.WriteAllText(Path.Combine(caseDir, "0", "cellDeterminant"),
                "FoamFile { version 2.0; format ascii; class volScalarField; object cellDeterminant; }\n" +
                "internalField   nonuniform List<scalar>\n1\n(\n0.95\n);\n");
        }

        File.WriteAllText(Path.Combine(caseDir, "log.checkMesh"),
            "    cells:            1\n" +
            "    Overall domain bounding box (-1.44 0 -1.45) (3.00 3.15 1.45)\n" +
            "    Min volume = 0.001. Max volume = 0.001.\n" +
            "    Mesh non-orthogonality Max: 78.5 average: 12.0\n" +
            "    Max skewness = 2.5 OK.\n" +
            "    Face interpolation weight : minimum: 0.45\n" +
            "    Cell determinant (wellposedness) : minimum: 0.95\n" +
            "    wing                 1        4      ok (non-closed singly connected)  (0 0 0.1) (0.1 0.1 0.1)\n" +
            " ***Mesh non-orthogonality > 70 found\n" +
            "Failed 1 mesh checks.\n");
    }

    private static SortedDictionary<string, string> ReadCaseTextFiles(string dir)
    {
        var dict = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string full in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(dir, full).Replace('\\', '/');
            if (rel == "hashes.sha256" || rel.StartsWith("constant/triSurface/", StringComparison.Ordinal)) continue;
            dict[rel] = BluntSurface.ReadAllTextShared(full);
        }
        return dict;
    }

    private static void AssertEq(string label, string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
            throw new InvalidOperationException($"cfMesh self-test failed for {label}: expected '{expected}', got '{actual}'.");
    }

    private static void AssertThrows(string label, Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException($"C1 vs C2 diff guard failed to reject {label}.");
    }
}
