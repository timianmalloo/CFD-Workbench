using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace W9M4Trial;

/// <summary>
/// Red-first tests for W9 M4 cfMesh preparation (v5 gate limit snapshot, domain.stl closure &amp; winding,
/// v2512 keyword allow-list guard, C1/C2 diff guard, TE boxes), judging (cfMesh step names, -1-padded neighbour list,
/// missing exit metadata -> crashed, exit-0 early termination, empty log, red words, trial note naming crashes),
/// and split-job joint verdict provenance checks (commit + preparer hashes).
/// </summary>
internal static class CfMeshSelfTests
{
    public static void Run(string repoRoot)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "w9-m4-cfmesh-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            VerifyGateLimitSnapshot();
            VerifyPrepareClosureWindingAndKeywordGuard(repoRoot, Path.Combine(tempRoot, "prep"));
            VerifyJudgeNormalAndEarlyStop(repoRoot, Path.Combine(tempRoot, "judgeA"));
            VerifyJudgeIncompleteMissingExitAndEmptyLog(repoRoot, Path.Combine(tempRoot, "judgeB"));
            VerifySplitRowJointVerdict(repoRoot, Path.Combine(tempRoot, "split"));
            Console.WriteLine("CFMESH SELF-TEST PASSED: v5 gate snapshot, domain.stl closure/winding, v2512 keyword guard, C1/C2 diff guard, missing-exit -> crashed, trial crash note, and split-job joint verdict verified.");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    /// <summary>
    /// Row 1: independent snapshot of MeshGateEvaluator v5 limits (prevents silent drift) and proof that passing
    /// checkMesh's single MaxSkewness to both internal and boundary checks yields an effective skewness ceiling of 4.0.
    /// </summary>
    private static void VerifyGateLimitSnapshot()
    {
        AssertEqInt("EvaluatorVersion", 5, MeshGateEvaluator.CurrentEvaluatorVersion);
        AssertEqDouble("MaxNonOrthogonalityLimitDeg", 70.0, MeshGateEvaluator.MaxNonOrthogonalityLimitDeg);
        AssertEqDouble("MaxInternalSkewnessLimit", 4.0, MeshGateEvaluator.MaxInternalSkewnessLimit);
        AssertEqDouble("MaxBoundarySkewnessLimit", 20.0, MeshGateEvaluator.MaxBoundarySkewnessLimit);
        AssertEqDouble("MinFaceWeightLimit", 0.05, MeshGateEvaluator.MinFaceWeightLimit);
        AssertEqDouble("MinUpstreamChordsLimit", 10.0, MeshGateEvaluator.MinUpstreamChordsLimit);
        AssertEqDouble("MinDownstreamChordsLimit", 20.0, MeshGateEvaluator.MinDownstreamChordsLimit);
        AssertEqDouble("MaxLayerExpansionRatioLimit", 1.2, MeshGateEvaluator.MaxLayerExpansionRatioLimit);
        AssertEqDouble("MinLayer20CoverageFraction", 0.95, MeshGateEvaluator.MinLayer20CoverageFraction);
        AssertEqDouble("MinLayer10CoverageFraction", 1.0, MeshGateEvaluator.MinLayer10CoverageFraction);
        AssertEqDouble("MaxWingAreaDeviationFraction", 0.01, MeshGateEvaluator.MaxWingAreaDeviationFraction);
        AssertEqDouble("MaxWingBoxAxisDeviationMeters", 0.0003, MeshGateEvaluator.MaxWingBoxAxisDeviationMeters);

        // Both skewness checks consume the single checkMesh MaxSkewness -> skewness 4.5 fails MaxInternalSkewness (<= 4) even though <= 20.
        var regions = new RegionLayerCoverage[]
        {
            new("leading-edge", MinLayers: 20, FractionAtLeast20: 1.0, FractionAtLeast10: 1.0, Faces: 10),
            new("trailing-edge", MinLayers: 20, FractionAtLeast20: 1.0, FractionAtLeast10: 1.0, Faces: 10),
            new("tip", MinLayers: 20, FractionAtLeast20: 1.0, FractionAtLeast10: 1.0, Faces: 10),
            new("root", MinLayers: 20, FractionAtLeast20: 1.0, FractionAtLeast10: 1.0, Faces: 10)
        };
        var metrics = new MeshMetrics(
            MinCellVolume: 1e-9,
            InvalidFaces: 0,
            ZeroAreaFaces: 0,
            OpenCells: 0,
            FailedCheckMeshCount: 0,
            MaxNonOrthogonalityDeg: 50.0,
            MaxInternalSkewness: 4.5,
            MaxBoundarySkewness: 4.5,
            MinCellDeterminantLayer: 0.5,
            MinCellDeterminantCore: 0.5,
            MinStructuredDeterminant: null,
            MeanStructuredDeterminant: null,
            UpstreamChords: 12.0,
            DownstreamChords: 24.0,
            LayerExpansionRatio: 1.18,
            LayerCoverage20PlusFraction: 1.0,
            LayerCoverage10PlusFraction: 1.0,
            RegionCoverage: regions,
            YPlusMin: null,
            YPlusP95: null,
            YPlusMax: null,
            WallFunctionLayerPoints: null,
            MinFaceWeight: 0.25,
            FailedCheckNames: [],
            DeterminantSplitComputed: true,
            Geometry: new WingGeometryDeviation(0.089, 0.089, 0.0, 0.0001));
        var gate = MeshGateEvaluator.EvaluateMeshGate(metrics, new MeshGateOptions(
            WallTreatmentKind.WallResolved, MeshKind.UnstructuredOpenFoam, FieldIsStationary: false));
        if (gate.Passed || gate.Failures.Count != 1 || gate.Failures[0].Measure != "MaxInternalSkewness")
            throw new InvalidOperationException($"Expected single MaxInternalSkewness failure at skew=4.5, got Passed={gate.Passed}, failures=[{string.Join(", ", gate.Failures.Select(f => f.Measure))}].");
    }

    private static void VerifyPrepareClosureWindingAndKeywordGuard(string repoRoot, string dir)
    {
        CasePreparer.Run(repoRoot, dir, trial: CasePreparer.CfMeshTrial);

        if (!Directory.Exists(Path.Combine(dir, "C1")) || !Directory.Exists(Path.Combine(dir, "C2")))
            throw new InvalidOperationException("cfMesh prepare must emit C1 and C2.");
        if (Directory.Exists(Path.Combine(dir, "S1")) || Directory.Exists(Path.Combine(dir, "T1")))
            throw new InvalidOperationException("cfMesh prepare must not emit snappy rows S1 or T1.");

        // Read expected fluid volume = domainBoxVolume - wingVolume from trial-meta.json (Row 2).
        double expectedFluidVolM3;
        string metaPath = Path.Combine(dir, "trial-meta.json");
        using (var doc = JsonDocument.Parse(BluntSurface.ReadAllTextShared(metaPath)))
        {
            var root = doc.RootElement;
            if (root.GetProperty("trialName").GetString() != "cfmesh")
                throw new InvalidOperationException("trial-meta.json missing trialName='cfmesh'.");
            if (root.GetProperty("teBoxes").GetArrayLength() != 5)
                throw new InvalidOperationException("trial-meta.json expected 5 trailing-edge refinement boxes.");
            var box = root.GetProperty("domainBoxMeters");
            double boxVol = (box.GetProperty("xMax").GetDouble() - box.GetProperty("xMin").GetDouble())
                          * (box.GetProperty("yMax").GetDouble() - box.GetProperty("yMin").GetDouble())
                          * (box.GetProperty("zMax").GetDouble() - box.GetProperty("zMin").GetDouble());
            double wingVol = root.GetProperty("surfaceCheckMm").GetProperty("volumeMm3").GetDouble() * 1e-9;
            expectedFluidVolM3 = boxVol - wingVol;
        }

        string? domainStlSample = null;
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
            domainStlSample ??= stlText;
            // Row 2: prove closure (zero open / non-manifold edges, opposing half-edges) and outward winding (positive signed volume = V_box - V_wing).
            var (triCount, signedVol) = CasePreparer.VerifyDomainStlClosureAndWinding(stlText, expectedFluidVolM3);
            if (triCount < 60_000 || signedVol <= 0.0)
                throw new InvalidOperationException($"{id} domain.stl unexpected geometry (tris={triCount}, vol={signedVol}).");
        }

        // Row 2 negative tests: dropping one facet creates an open edge; reversing all facets flips signed volume negative.
        int firstFacetStart = domainStlSample!.IndexOf("  facet normal ", StringComparison.Ordinal);
        int firstFacetEnd = domainStlSample.IndexOf("  endfacet\n", firstFacetStart, StringComparison.Ordinal) + "  endfacet\n".Length;
        string openStl = domainStlSample.Remove(firstFacetStart, firstFacetEnd - firstFacetStart);
        AssertThrows("open-edge domain.stl", () => CasePreparer.VerifyDomainStlClosureAndWinding(openStl, expectedFluidVolM3));

        string flippedStl = FlipAllStlFacets(domainStlSample);
        AssertThrows("inverted-winding domain.stl", () => CasePreparer.VerifyDomainStlClosureAndWinding(flippedStl, expectedFluidVolM3));

        // Verify C1 vs C2 diff guard + v2512 keyword allow-list guard accept valid pair and reject drift / unknown keywords.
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

        // Block 3 red-first: mistyped box length keyword in objectRefinements must be refused.
        var badBoxLength = new SortedDictionary<string, string>(c2Text, StringComparer.Ordinal);
        badBoxLength["system/meshDict"] = ReplaceFirst(badBoxLength["system/meshDict"], "lengthX ", "lenghX ");
        AssertThrows("mistyped box length (lenghX)", () => CasePreparer.VerifyAndCollectC1C2Diff(c1Text, badBoxLength));

        // Block 3: unconsumed capital-C reCalculateNormals (boundaryLayerOptimisation.C:198 reads lowercase recalculateNormals) must be refused.
        string badRecalcCase = c1Text["system/meshDict"].Replace("recalculateNormals 1;", "reCalculateNormals 1;", StringComparison.Ordinal);
        AssertThrows("unconsumed reCalculateNormals spelling", () => CasePreparer.ValidateCfMeshDictKeywords(badRecalcCase, "badRecalc"));

        // Block 3: unknown keywords in localRefinement, patchBoundaryLayers, renameBoundary, and root must be refused.
        string badLocalKey = c2Text["system/meshDict"].Replace("refinementThickness ", "refinementDepth ", StringComparison.Ordinal);
        AssertThrows("unknown localRefinement keyword", () => CasePreparer.ValidateCfMeshDictKeywords(badLocalKey, "badLocal"));

        string badPatchBlKey = c2Text["system/meshDict"].Replace("allowDiscontinuity 1;", "allowDiscontinuity 1;\n            bogusLayerKey 1;", StringComparison.Ordinal);
        AssertThrows("unknown patchBoundaryLayers keyword", () => CasePreparer.ValidateCfMeshDictKeywords(badPatchBlKey, "badPatchBl"));

        string badRenameKey = c1Text["system/meshDict"].Replace("newName wing;", "newName wing;\n            patchAlias wing;", StringComparison.Ordinal);
        AssertThrows("unknown renameBoundary keyword", () => CasePreparer.ValidateCfMeshDictKeywords(badRenameKey, "badRename"));

        string badRootKey = c1Text["system/meshDict"] + "\nunknownRootSetting 1;\n";
        AssertThrows("unknown root keyword", () => CasePreparer.ValidateCfMeshDictKeywords(badRootKey, "badRoot"));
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

        // Row 6: when one row failed and one crashed, 'failed' says only what the failed row shows, and the crash is named.
        using (var doc = JsonDocument.Parse(BluntSurface.ReadAllTextShared(Path.Combine(dir, "rows.json"))))
        {
            string note = doc.RootElement.GetProperty("trialNote").GetString() ?? "";
            if (!note.Contains("C1", StringComparison.Ordinal) || !note.Contains("C2 (crashed)", StringComparison.Ordinal))
                throw new InvalidOperationException($"rows.json trialNote must name failed row C1 and crashed row C2, got: '{note}'.");
        }
        string tableMd = BluntSurface.ReadAllTextShared(Path.Combine(dir, "table.md"));
        if (!tableMd.Contains("C1", StringComparison.Ordinal) || !tableMd.Contains("C2 (crashed)", StringComparison.Ordinal))
            throw new InvalidOperationException("table.md must name C2 (crashed) alongside trial word 'failed'.");

        if (rows[0].Gate is null || rows[0].Gate!.Passed || rows[0].Gate!.Failures.Count == 0)
            throw new InvalidOperationException("C1 planted bad cfMesh must produce failing MeshGateResult.");
        if (rows[0].SurfaceDistanceMm is null || !double.IsFinite(rows[0].SurfaceDistanceMm!.HausdorffMaxMm))
            throw new InvalidOperationException("C1 planted bad cfMesh missing finite SurfaceDistanceMm.");
        if (rows[1].Gate is not null)
            throw new InvalidOperationException("C2 early-terminated cartesianMesh must not be gated.");
    }

    private static void VerifyJudgeIncompleteMissingExitAndEmptyLog(string repoRoot, string dir)
    {
        CasePreparer.Run(repoRoot, dir, trial: CasePreparer.CfMeshTrial);

        // Row 6: missing exit.cartesianMesh (even with polyMesh, valid logs, and mesh_written=1 on disk!) MUST be crashed, never gated.
        PlantCfMeshRow(Path.Combine(dir, "C1"), cartesianLog: "Finished generating mesh\nEnd\n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);
        File.Delete(Path.Combine(dir, "C1", "meta", "exit.cartesianMesh"));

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
        File.WriteAllText(Path.Combine(meta, "time.cartesianMesh"), "\tMaximum resident set size (kbytes): 12600000\n");
        File.WriteAllText(Path.Combine(meta, "mesh_written.txt"), "0\n");

        var (trialWord, rows) = TrialJudge.Judge(repoRoot, dir, trial: CasePreparer.CfMeshTrial);
        AssertEq("CfMeshB.C1.MissingCartesianExit", "crashed", rows[0].Word);
        if (rows[0].Gate is not null)
            throw new InvalidOperationException("Missing exit.cartesianMesh must not be gated.");
        AssertEq("CfMeshB.C2.Word", "unmeshed", rows[1].Word);
        AssertEq("CfMeshB.trialWord", "incomplete", trialWord);

        // Also verify empty log.cartesianMesh and missing exit.surfaceFeatureEdges both produce crashed.
        PlantCfMeshRow(Path.Combine(dir, "C1"), cartesianLog: "   \n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);
        PlantCfMeshRow(Path.Combine(dir, "C2"), cartesianLog: "Finished generating mesh\nEnd\n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);
        File.Delete(Path.Combine(dir, "C2", "meta", "exit.surfaceFeatureEdges"));

        var (trialWord2, rows2) = TrialJudge.Judge(repoRoot, dir, trial: CasePreparer.CfMeshTrial);
        AssertEq("CfMeshB2.C1.EmptyLog", "crashed", rows2[0].Word);
        AssertEq("CfMeshB2.C2.MissingSfeExit", "crashed", rows2[1].Word);
        AssertEq("CfMeshB2.trialWord", "incomplete", trialWord2);
    }

    private static void VerifySplitRowJointVerdict(string repoRoot, string dir)
    {
        string jobC1 = Path.Combine(dir, "job-c1");
        string jobC2 = Path.Combine(dir, "job-c2");
        string joint = Path.Combine(dir, "joint");
        Directory.CreateDirectory(joint);

        CasePreparer.Run(repoRoot, jobC1, trial: CasePreparer.CfMeshTrial);
        CasePreparer.Run(repoRoot, jobC2, trial: CasePreparer.CfMeshTrial);

        PlantCfMeshRow(Path.Combine(jobC1, "C1"), cartesianLog: "Finished generating mesh\nEnd\n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);
        PlantCfMeshRow(Path.Combine(jobC2, "C2"), cartesianLog: "Meshing process terminated!\n", padNeighbourWithMinusOne: true, includeCellDeterminant: true, meshWritten: true);

        var (w1, r1) = TrialJudge.Judge(repoRoot, jobC1, trial: CasePreparer.CfMeshTrial, rowFilter: "C1");
        var (w2, r2) = TrialJudge.Judge(repoRoot, jobC2, trial: CasePreparer.CfMeshTrial, rowFilter: "C2");
        AssertEq("Split.C1.TrialWord", "failed", w1);
        AssertEq("Split.C1.RowWord", "failed", r1[0].Word);
        AssertEq("Split.C2.TrialWord", "incomplete", w2);
        AssertEq("Split.C2.RowWord", "crashed", r2[0].Word);
        AssertEqInt("Split.C1.Count", 1, r1.Count);
        AssertEqInt("Split.C2.Count", 1, r2.Count);

        string prepHashes =
            CasePreparer.Sha256Hex(BluntSurface.ReadAllBytesShared(Path.Combine(jobC1, "trial-meta.json"))) + "  trial-meta.json\n" +
            CasePreparer.Sha256Hex(BluntSurface.ReadAllBytesShared(Path.Combine(jobC1, "C1", "hashes.sha256"))) + "  C1/hashes.sha256\n" +
            CasePreparer.Sha256Hex(BluntSurface.ReadAllBytesShared(Path.Combine(jobC1, "C2", "hashes.sha256"))) + "  C2/hashes.sha256\n";
        const string sha = "0123456789abcdef0123456789abcdef01234567";

        Directory.CreateDirectory(Path.Combine(joint, "C1"));
        Directory.CreateDirectory(Path.Combine(joint, "C2"));
        File.WriteAllText(Path.Combine(joint, "commit.txt"), sha + "\n");
        File.WriteAllText(Path.Combine(joint, "preparer-hashes.sha256"), prepHashes);
        foreach (var (id, src) in new[] { ("C1", jobC1), ("C2", jobC2) })
        {
            File.Copy(Path.Combine(src, id, "row-eval.json"), Path.Combine(joint, id, "row-eval.json"), overwrite: true);
            File.WriteAllText(Path.Combine(joint, id, "commit.txt"), sha + "\n");
            File.WriteAllText(Path.Combine(joint, id, "preparer-hashes.sha256"), prepHashes);
        }

        var (jointWord, jointNote, jointRows) = TrialJudge.CombineRowVerdicts(joint, CasePreparer.CfMeshTrial);
        AssertEq("Joint.trialWord", "failed", jointWord);
        AssertEqInt("Joint.rowCount", 2, jointRows.Count);
        if (string.IsNullOrWhiteSpace(jointNote) || !jointNote.Contains("C2 (crashed)", StringComparison.Ordinal))
            throw new InvalidOperationException($"Joint verdict note must name crashed row C2, got '{jointNote}'.");

        // Mismatched commit or preparer hashes must be refused by CombineRowVerdicts.
        File.WriteAllText(Path.Combine(joint, "C2", "commit.txt"), "deadbeefdeadbeefdeadbeefdeadbeefdeadbeef\n");
        AssertThrows("mismatched commit in joint verdict", () => TrialJudge.CombineRowVerdicts(joint, CasePreparer.CfMeshTrial));
        File.WriteAllText(Path.Combine(joint, "C2", "commit.txt"), sha + "\n");

        File.WriteAllText(Path.Combine(joint, "C2", "preparer-hashes.sha256"), prepHashes + "drift\n");
        AssertThrows("mismatched preparer hashes in joint verdict", () => TrialJudge.CombineRowVerdicts(joint, CasePreparer.CfMeshTrial));
    }

    private static string FlipAllStlFacets(string stlText)
    {
        var lines = stlText.Split('\n');
        var sb = new StringBuilder(stlText.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("outer loop", StringComparison.Ordinal) && i + 3 < lines.Length)
            {
                sb.Append(lines[i]).Append('\n');
                sb.Append(lines[i + 1]).Append('\n');
                sb.Append(lines[i + 3]).Append('\n');
                sb.Append(lines[i + 2]).Append('\n');
                i += 3;
            }
            else
            {
                sb.Append(lines[i]);
                if (i + 1 < lines.Length) sb.Append('\n');
            }
        }
        return sb.ToString();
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

    private static void AssertEqInt(string label, int expected, int actual)
    {
        if (expected != actual)
            throw new InvalidOperationException($"cfMesh self-test failed for {label}: expected {expected}, got {actual}.");
    }

    private static void AssertEqDouble(string label, double expected, double actual)
    {
        if (Math.Abs(expected - actual) > 1e-15)
            throw new InvalidOperationException($"cfMesh self-test failed for {label}: expected {expected:G17}, got {actual:G17}.");
    }

    private static string ReplaceFirst(string text, string from, string to)
    {
        int idx = text.IndexOf(from, StringComparison.Ordinal);
        if (idx < 0) throw new InvalidOperationException($"Self-test setup could not find '{from}'.");
        return string.Concat(text.AsSpan(0, idx), to, text.AsSpan(idx + from.Length));
    }

    private static void AssertThrows(string label, Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException($"cfMesh guard failed to reject {label}.");
    }
}
