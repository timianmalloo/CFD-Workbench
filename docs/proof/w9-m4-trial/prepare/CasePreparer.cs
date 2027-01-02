using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace W9M4Trial;

internal sealed record PreparedRowSummary(
    string Id,
    string CaseDir,
    string CaseModelHash,
    string MeshHash,
    IReadOnlyDictionary<string, string> Sha256ByRelPath);

internal sealed record TeBoxSpec(
    string Name,
    int AdditionalRefinementLevels,
    double CellSizeMeters,
    double CentreX,
    double CentreY,
    double CentreZ,
    double LengthX,
    double LengthY,
    double LengthZ);

internal static class CasePreparer
{
    public const int CfMeshTrial = 3;
    public const int GmshTrial = 4;
    public static readonly string[] RowIds = ["S1", "S2", "S3"];
    public static readonly string[] Trial2RowIds = ["T1"];
    public static readonly string[] CfMeshRowIds = ["C1", "C2"];
    public static readonly string[] GmshRowIds = ["G1", "G2"];

    public static string[] RowIdsForTrial(int trial) => trial switch
    {
        1 => RowIds,
        2 => Trial2RowIds,
        CfMeshTrial => CfMeshRowIds,
        GmshTrial => GmshRowIds,
        _ => throw new ArgumentOutOfRangeException(nameof(trial), $"Unsupported trial {trial}; expected 1, 2, 3 (cfmesh), or 4 (gmsh).")
    };

    private const string FeaturesEmptyLine = "    features ();";
    private const string FeaturesLevel10Line = "    features ( { file \"wing_m.eMesh\"; level 10; } );";
    private const string MedialRatioDefaultLine = "    maxThicknessToMedialRatio 0.3;";
    private const string MedialRatioS3Line = "    maxThicknessToMedialRatio 1.0;";

    // T1 starts from S2 and changes only: surface level (7 8), minVol 1e-16, minDeterminant 0, relaxed maxNonOrtho 70.
    private const string SurfaceLevelS2Line = "            level (5 6);";
    private const string SurfaceLevelT1Line = "            level (7 8);";
    private const string MinVolS2Line = "    minVol              1e-13;";
    private const string MinVolT1Line = "    minVol              1e-16;";
    private const string MinDetS2Line = "    minDeterminant      0.001;";
    private const string MinDetT1Line = "    minDeterminant      0;";
    private const string RelaxedNonOrthoS2Line = "        maxNonOrtho     75;";
    private const string RelaxedNonOrthoT1Line = "        maxNonOrtho     70;";

    private static readonly (string From, string To)[] ExpectedS2ToT1SnappyLines =
    [
        (SurfaceLevelS2Line, SurfaceLevelT1Line),
        (MinVolS2Line, MinVolT1Line),
        (MinDetS2Line, MinDetT1Line),
        (RelaxedNonOrthoS2Line, RelaxedNonOrthoT1Line)
    ];

    private const string SurfaceFeatureExtractDict =
        "FoamFile\n{\n    version     2.0;\n    format      ascii;\n    class       dictionary;\n    object      surfaceFeatureExtractDict;\n}\n\n" +
        "wing_m.stl\n{\n" +
        "    extractionMethod    extractFromSurface;\n" +
        "    includedAngle       150;\n" +
        "    subsetFeatures\n    {\n" +
        "        nonManifoldEdges    no;\n" +
        "        openEdges           yes;\n" +
        "    }\n" +
        "    writeObj            no;\n" +
        "}\n";

    public static void Run(string repoRoot, string outDir, int trial = 1)
    {
        string[] activeRowIds = RowIdsForTrial(trial);
        var blunt = BluntSurface.Build(repoRoot);

        // Print surface check numbers required by protocol.
        Console.WriteLine("=== Blunt Surface Check ===");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"wing.stl (mm): Closed={blunt.CheckMm.Closed}, Triangles={blunt.CheckMm.Triangles}, Vertices={blunt.CheckMm.Vertices}, Euler={blunt.CheckMm.Euler}, ZeroArea={blunt.CheckMm.ZeroAreaTriangles}, Unpaired={blunt.CheckMm.UnpairedEdges}, VolumeMm3={blunt.CheckMm.VolumeMm3:0.###}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"wing.stl bounds (mm): X=[{blunt.CheckMm.MinXMm:0.###}, {blunt.CheckMm.MaxXMm:0.###}], Y=[{blunt.CheckMm.MinYMm:0.###}, {blunt.CheckMm.MaxYMm:0.###}], Z=[{blunt.CheckMm.MinZMm:0.###}, {blunt.CheckMm.MaxZMm:0.###}]"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"wing_m.stl (m): Closed={blunt.CheckMetre.Closed}, Triangles={blunt.CheckMetre.Triangles}, Vertices={blunt.CheckMetre.Vertices}, ZeroArea={blunt.CheckMetre.ZeroAreaTriangles}, Unpaired={blunt.CheckMetre.UnpairedEdges}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Ladder rung: stations={blunt.Stations}, chordPoints={blunt.ChordPoints}; halfWettedArea={blunt.GeometryMetres.HalfWettedAreaSquareMeters:0.000000} m^2; rootChord={blunt.RootChordMeters:0.000} m"));
        Console.WriteLine("Ten station trailing-edge gaps (protocol: 0.40 +/- 0.02 mm):");
        foreach (var g in blunt.StationGaps)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  eta={g.Eta:0.00} (y={g.TargetYMm:0.00} mm): gap={g.GapMm:0.0000} mm (delta={g.GapMm - BluntSurface.TargetGapMm:+0.0000;-0.0000;0.0000} mm, x_te={g.TrailingEdgeXMm:0.000} mm)"));
        }

        // Open an AuthoringSession with family wing 'base' and emit the base case via the product's emitter.
        using var session = new AuthoringSession();
        session.Open(blunt.BaseFoilSource, Guid.NewGuid().ToString("D"), true);

        var op = OperatingPoints.Custom(7.0, 3.0, hRef: 0.5);
        var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);

        if (trial == CfMeshTrial)
        {
            RunCfMesh(session, op, water, blunt, outDir);
            return;
        }
        if (trial == GmshTrial)
        {
            GmshPreparer.RunGmsh(session, op, water, blunt, outDir);
            return;
        }

        // Reader condition (GPT-6.3 Astra): ValidCaseMesh.Mesher selects Gmsh today; set SnappyHexMesh explicitly.
        var snappyMesh = new MeshSettings(
            SurfaceLayers: 20,
            ExpansionRatio: 1.18,
            FirstLayerHeightMeters: 2.5e-6,
            BaseCellSizeMeters: 0.05,
            RefinementLevel: 5,
            Mesher: MeshGenerator.SnappyHexMesh);

        var model = CfdCaseModels.WingRun(session, op, water, snappyMesh);
        var bluntBounds = new WingBounds(
            blunt.CheckMm.MinXMm / 1000.0, blunt.CheckMm.MaxXMm / 1000.0,
            blunt.CheckMm.MinYMm / 1000.0, blunt.CheckMm.MaxYMm / 1000.0,
            blunt.CheckMm.MinZMm / 1000.0, blunt.CheckMm.MaxZMm / 1000.0);

        // Root-chord override: box built on 120 mm root chord instead of mean chord so domain extents pass gate R (10c / 20c).
        model = model with
        {
            Bounds = bluntBounds,
            Reference = model.Reference with { CRef = blunt.RootChordMeters }
        };

        if (model.EffectiveMesh.Mesher != MeshGenerator.SnappyHexMesh)
            throw new InvalidOperationException($"Expected SnappyHexMesh, got {model.EffectiveMesh.Mesher}.");

        var s1Files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in OpenFoamCaseEmitter.EmitCaseFiles(model)) s1Files[k] = v;
        VerifyProtocolBaseCase(s1Files, model, bluntBounds, blunt.RootChordMeters);

        var s2Files = DeriveS2(s1Files);
        var s3Files = DeriveS3(s2Files);
        var t1Files = DeriveT1(s2Files);

        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(s1Files);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(s2Files);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(s3Files);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(t1Files);

        Directory.CreateDirectory(outDir);

        var rows = new Dictionary<string, (SortedDictionary<string, string> Text, Dictionary<string, byte[]> Bin)>(StringComparer.Ordinal);
        List<string> diffs;

        if (trial == 1)
        {
            rows["S1"] = (s1Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes
            });
            rows["S2"] = (s2Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes,
                ["constant/triSurface/wing_m.stl"] = blunt.StlMetreBytes
            });
            rows["S3"] = (s3Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes,
                ["constant/triSurface/wing_m.stl"] = blunt.StlMetreBytes
            });

            Console.WriteLine();
            Console.WriteLine("=== Dictionary Differences (S1 vs S2 vs S3) ===");
            diffs = VerifyAndCollectDiffs(s1Files, s2Files, s3Files);
            foreach (string line in diffs) Console.WriteLine(line);
        }
        else
        {
            rows["T1"] = (t1Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes,
                ["constant/triSurface/wing_m.stl"] = blunt.StlMetreBytes
            });

            Console.WriteLine();
            Console.WriteLine("=== Dictionary Differences (S2 vs T1) ===");
            diffs = VerifyAndCollectS2T1Diff(s2Files, t1Files);
            foreach (string line in diffs) Console.WriteLine(line);
        }

        var summaries = new List<PreparedRowSummary>(activeRowIds.Length);
        string caseModelHash = model.ComputeCaseModelHash();
        string meshHash = model.ComputeMeshHash();

        foreach (string id in activeRowIds)
        {
            string caseDir = Path.Combine(outDir, id);
            if (Directory.Exists(caseDir)) Directory.Delete(caseDir, recursive: true);
            Directory.CreateDirectory(caseDir);

            var (textFiles, binFiles) = rows[id];
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);

            foreach (var (rel, content) in textFiles)
            {
                string full = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                byte[] bytes = Encoding.UTF8.GetBytes(content);
                File.WriteAllBytes(full, bytes);
                hashes[rel] = Sha256Hex(bytes);
            }
            foreach (var (rel, bytes) in binFiles)
            {
                string full = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, bytes);
                hashes[rel] = Sha256Hex(bytes);
            }

            var hashLines = new StringBuilder();
            foreach (var (rel, sha) in hashes)
                hashLines.Append(sha).Append("  ").Append(rel).Append('\n');
            File.WriteAllBytes(Path.Combine(caseDir, "hashes.sha256"), Encoding.UTF8.GetBytes(hashLines.ToString()));

            summaries.Add(new PreparedRowSummary(id, caseDir, caseModelHash, meshHash, hashes));
        }

        // Write trial metadata (finite numbers only) for judge and artifacts.
        var meta = new
        {
            schemaVersion = 1,
            trial,
            rowIds = activeRowIds,
            evaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion,
            rootChordMeters = blunt.RootChordMeters,
            targetGapMm = BluntSurface.TargetGapMm,
            gapToleranceMm = BluntSurface.GapToleranceMm,
            ladder = new { stations = blunt.Stations, chordPoints = blunt.ChordPoints },
            surfaceCheckMm = new
            {
                closed = blunt.CheckMm.Closed,
                triangles = blunt.CheckMm.Triangles,
                vertices = blunt.CheckMm.Vertices,
                euler = blunt.CheckMm.Euler,
                zeroAreaTriangles = blunt.CheckMm.ZeroAreaTriangles,
                unpairedEdges = blunt.CheckMm.UnpairedEdges,
                volumeMm3 = blunt.CheckMm.VolumeMm3,
                minXMm = blunt.CheckMm.MinXMm,
                maxXMm = blunt.CheckMm.MaxXMm,
                minYMm = blunt.CheckMm.MinYMm,
                maxYMm = blunt.CheckMm.MaxYMm,
                minZMm = blunt.CheckMm.MinZMm,
                maxZMm = blunt.CheckMm.MaxZMm
            },
            surfaceCheckMetre = new
            {
                closed = blunt.CheckMetre.Closed,
                triangles = blunt.CheckMetre.Triangles,
                vertices = blunt.CheckMetre.Vertices,
                zeroAreaTriangles = blunt.CheckMetre.ZeroAreaTriangles,
                unpairedEdges = blunt.CheckMetre.UnpairedEdges
            },
            halfWettedAreaSquareMeters = blunt.GeometryMetres.HalfWettedAreaSquareMeters,
            stationGaps = blunt.StationGaps.Select(g => new
            {
                eta = g.Eta,
                targetYMm = g.TargetYMm,
                gapMm = g.GapMm,
                deltaMm = g.GapMm - BluntSurface.TargetGapMm,
                trailingEdgeXMm = g.TrailingEdgeXMm
            }).ToArray(),
            domainBoxMeters = new
            {
                xMin = OpenFoamCaseEmitter.DomainBox(model).XMin,
                xMax = OpenFoamCaseEmitter.DomainBox(model).XMax,
                yMin = 0.0,
                yMax = OpenFoamCaseEmitter.DomainBox(model).YMax,
                zMin = OpenFoamCaseEmitter.DomainBox(model).ZMin,
                zMax = OpenFoamCaseEmitter.DomainBox(model).ZMax
            },
            dictionaryDiffs = diffs,
            rows = summaries.Select(r => new
            {
                id = r.Id,
                caseModelHash = r.CaseModelHash,
                meshHash = r.MeshHash,
                fileCount = r.Sha256ByRelPath.Count,
                snappyHexMeshDictSha256 = r.Sha256ByRelPath["system/snappyHexMeshDict"],
                blockMeshDictSha256 = r.Sha256ByRelPath["system/blockMeshDict"],
                wingStlSha256 = r.Sha256ByRelPath["constant/triSurface/wing.stl"],
                wingMetreStlSha256 = r.Sha256ByRelPath.GetValueOrDefault("constant/triSurface/wing_m.stl")
            }).ToArray()
        };

        string metaJson = JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true });
        EnsureNoNonFiniteJson(metaJson);
        File.WriteAllBytes(Path.Combine(outDir, "trial-meta.json"), Encoding.UTF8.GetBytes(metaJson + "\n"));

        Console.WriteLine();
        Console.WriteLine($"Prepared {string.Join(", ", activeRowIds)} (trial {trial}) in '{outDir}' with hashes.sha256 and trial-meta.json.");
    }

    private const int CfMeshTeBoxAdditionalRefinementLevels = 8; // 0.05 / 2^8 = 0.0001953125 m = 0.1953 mm (avoids objectRefinement::calculateAdditionalRefLevels +1 level quirk)
    private const double CfMeshTeBoxCellSizeMeters = 0.05 / 256.0; // 0.0001953125 m = 0.1953 mm (2.05 cells across 0.40 mm base)
    private const double CfMeshC2WingCellSizeMeters = 0.05 / 64.0; // 0.00078125 m = 0.78125 mm
    private const double CfMeshC2RefinementThicknessMeters = 0.002; // 2.0 mm (2 parent rings at 1.5625 mm = 3.125 mm shell)
    private const int CfMeshTeBoxCount = 5;

    // Keywords actually read by OpenFOAM v2512 cfMesh (plugins/cfmesh @ 66409e8686), by sub-dictionary.
    private static readonly HashSet<string> AllowedMeshDictRootKeys = new(StringComparer.Ordinal)
    {
        "FoamFile", "surfaceFile", "maxCellSize",
        "localRefinement", "objectRefinements", "boundaryLayers", "renameBoundary"
    };
    private static readonly HashSet<string> AllowedFoamFileKeys = new(StringComparer.Ordinal)
    {
        "version", "format", "class", "object"
    };
    private static readonly HashSet<string> AllowedLocalRefinementPatchKeys = new(StringComparer.Ordinal)
    {
        "cellSize", "additionalRefinementLevels", "refinementThickness"
    };
    private static readonly HashSet<string> AllowedBoxObjectRefinementKeys = new(StringComparer.Ordinal)
    {
        "type", "cellSize", "additionalRefinementLevels",
        "centre", "lengthX", "lengthY", "lengthZ"
    };
    private static readonly HashSet<string> AllowedBoundaryLayersKeys = new(StringComparer.Ordinal)
    {
        "patchBoundaryLayers", "optimiseLayer", "untangleLayers", "optimisationParameters"
    };
    private static readonly HashSet<string> AllowedPatchBoundaryLayerKeys = new(StringComparer.Ordinal)
    {
        "nLayers", "thicknessRatio", "maxFirstLayerThickness", "allowDiscontinuity"
    };
    // boundaryLayerOptimisation.C:198 reads "recalculateNormals" (lowercase c), not "reCalculateNormals".
    // Only keywords listed in cfmesh-protocol.md and read by v2512 source are admitted (no unlisted relFlatnessTol).
    private static readonly HashSet<string> AllowedOptimisationParameterKeys = new(StringComparer.Ordinal)
    {
        "recalculateNormals", "nSmoothNormals", "featureSizeFactor",
        "relThicknessTol", "maxNumIterations"
    };
    private static readonly HashSet<string> AllowedRenameBoundaryKeys = new(StringComparer.Ordinal)
    {
        "newPatchNames"
    };
    private static readonly HashSet<string> AllowedRenamePatchKeys = new(StringComparer.Ordinal)
    {
        "newName", "type"
    };

    private static void RunCfMesh(
        AuthoringSession session,
        OperatingPoint op,
        WaterRecord water,
        BluntSurfaceArtifact blunt,
        string outDir)
    {
        var cfMesh = new MeshSettings(
            SurfaceLayers: 20,
            ExpansionRatio: 1.18,
            FirstLayerHeightMeters: 2.5e-6,
            BaseCellSizeMeters: 0.05,
            RefinementLevel: 5,
            Mesher: MeshGenerator.CfMesh);

        var model = CfdCaseModels.WingRun(session, op, water, cfMesh);
        var bluntBounds = new WingBounds(
            blunt.CheckMm.MinXMm / 1000.0, blunt.CheckMm.MaxXMm / 1000.0,
            blunt.CheckMm.MinYMm / 1000.0, blunt.CheckMm.MaxYMm / 1000.0,
            blunt.CheckMm.MinZMm / 1000.0, blunt.CheckMm.MaxZMm / 1000.0);

        // Root-chord override: same 120 mm root chord as Trials 1 & 2 so domain extents pass gate R (10c / 20c).
        model = model with
        {
            Bounds = bluntBounds,
            Reference = model.Reference with { CRef = blunt.RootChordMeters }
        };

        if (model.EffectiveMesh.Mesher != MeshGenerator.CfMesh)
            throw new InvalidOperationException($"Expected CfMesh, got {model.EffectiveMesh.Mesher}.");

        var box = OpenFoamCaseEmitter.DomainBox(model);
        string domainStlText = CfMeshSurface.Build(blunt.StlMmBytes, box.XMin, box.XMax, box.YMax, box.ZMin, box.ZMax);
        double expectedFluidVolM3 =
            (box.XMax - box.XMin) * box.YMax * (box.ZMax - box.ZMin) - blunt.CheckMm.VolumeMm3 * 1e-9;
        VerifyCfMeshDomainSurface(domainStlText, expectedFluidVolM3);
        byte[] domainStlBytes = Encoding.UTF8.GetBytes(domainStlText);

        var c1Files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in OpenFoamCaseEmitter.EmitCaseFiles(model)) c1Files[k] = v;
        // Source correction (OpenFOAM v2512 boundaryLayerOptimisation.C:198): optimiser reads "recalculateNormals" (lowercase c),
        // whereas product emitter OpenFoamCaseEmitter.cs:238 emits "reCalculateNormals" (ignored by optimiser).
        c1Files[OpenFoamCaseEmitter.CfMeshDictPath] = ReplaceExactlyOnce(
            c1Files[OpenFoamCaseEmitter.CfMeshDictPath],
            "reCalculateNormals 1;",
            "recalculateNormals 1;",
            "C1 reCalculateNormals -> recalculateNormals");
        VerifyCfMeshBaseCase(c1Files, model, bluntBounds, blunt.RootChordMeters);

        var teBoxes = BuildTrailingEdgeBoxes(blunt.TrailingEdgeBaseTrianglesMetres);
        var c2Files = DeriveC2(c1Files, teBoxes);

        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(c1Files);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(c2Files);

        Console.WriteLine();
        Console.WriteLine("=== Dictionary Differences (C1 vs C2) ===");
        var diffs = VerifyAndCollectC1C2Diff(c1Files, c2Files);
        foreach (string line in diffs) Console.WriteLine(line);

        Directory.CreateDirectory(outDir);
        var rows = new Dictionary<string, (SortedDictionary<string, string> Text, Dictionary<string, byte[]> Bin)>(StringComparer.Ordinal)
        {
            ["C1"] = (c1Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [OpenFoamCaseEmitter.CfMeshSurfacePath] = domainStlBytes,
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes
            }),
            ["C2"] = (c2Files, new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [OpenFoamCaseEmitter.CfMeshSurfacePath] = domainStlBytes,
                ["constant/triSurface/wing.stl"] = blunt.StlMmBytes
            })
        };

        string caseModelHash = model.ComputeCaseModelHash();
        string meshHash = model.ComputeMeshHash();
        var summaries = new List<PreparedRowSummary>(CfMeshRowIds.Length);

        foreach (string id in CfMeshRowIds)
        {
            string caseDir = Path.Combine(outDir, id);
            if (Directory.Exists(caseDir)) Directory.Delete(caseDir, recursive: true);
            Directory.CreateDirectory(caseDir);

            var (textFiles, binFiles) = rows[id];
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);

            foreach (var (rel, content) in textFiles)
            {
                string full = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                byte[] bytes = Encoding.UTF8.GetBytes(content);
                File.WriteAllBytes(full, bytes);
                hashes[rel] = Sha256Hex(bytes);
            }
            foreach (var (rel, bytes) in binFiles)
            {
                string full = Path.Combine(caseDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, bytes);
                hashes[rel] = Sha256Hex(bytes);
            }

            var hashLines = new StringBuilder();
            foreach (var (rel, sha) in hashes)
                hashLines.Append(sha).Append("  ").Append(rel).Append('\n');
            File.WriteAllBytes(Path.Combine(caseDir, "hashes.sha256"), Encoding.UTF8.GetBytes(hashLines.ToString()));

            summaries.Add(new PreparedRowSummary(id, caseDir, caseModelHash, meshHash, hashes));
        }

        var meta = new
        {
            schemaVersion = 1,
            trial = CfMeshTrial,
            trialName = "cfmesh",
            rowIds = CfMeshRowIds,
            evaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion,
            rootChordMeters = blunt.RootChordMeters,
            targetGapMm = BluntSurface.TargetGapMm,
            gapToleranceMm = BluntSurface.GapToleranceMm,
            ladder = new { stations = blunt.Stations, chordPoints = blunt.ChordPoints },
            surfaceCheckMm = new
            {
                closed = blunt.CheckMm.Closed,
                triangles = blunt.CheckMm.Triangles,
                vertices = blunt.CheckMm.Vertices,
                euler = blunt.CheckMm.Euler,
                zeroAreaTriangles = blunt.CheckMm.ZeroAreaTriangles,
                unpairedEdges = blunt.CheckMm.UnpairedEdges,
                volumeMm3 = blunt.CheckMm.VolumeMm3,
                minXMm = blunt.CheckMm.MinXMm,
                maxXMm = blunt.CheckMm.MaxXMm,
                minYMm = blunt.CheckMm.MinYMm,
                maxYMm = blunt.CheckMm.MaxYMm,
                minZMm = blunt.CheckMm.MinZMm,
                maxZMm = blunt.CheckMm.MaxZMm
            },
            halfWettedAreaSquareMeters = blunt.GeometryMetres.HalfWettedAreaSquareMeters,
            stationGaps = blunt.StationGaps.Select(g => new
            {
                eta = g.Eta,
                targetYMm = g.TargetYMm,
                gapMm = g.GapMm,
                deltaMm = g.GapMm - BluntSurface.TargetGapMm,
                trailingEdgeXMm = g.TrailingEdgeXMm
            }).ToArray(),
            domainBoxMeters = new
            {
                xMin = box.XMin,
                xMax = box.XMax,
                yMin = 0.0,
                yMax = box.YMax,
                zMin = box.ZMin,
                zMax = box.ZMax
            },
            teBoxes = teBoxes.Select(b => new
            {
                name = b.Name,
                additionalRefinementLevels = b.AdditionalRefinementLevels,
                cellSizeMeters = b.CellSizeMeters,
                centre = new[] { b.CentreX, b.CentreY, b.CentreZ },
                lengthX = b.LengthX,
                lengthY = b.LengthY,
                lengthZ = b.LengthZ
            }).ToArray(),
            dictionaryDiffs = diffs,
            rows = summaries.Select(r => new
            {
                id = r.Id,
                caseModelHash = r.CaseModelHash,
                meshHash = r.MeshHash,
                fileCount = r.Sha256ByRelPath.Count,
                meshDictSha256 = r.Sha256ByRelPath[OpenFoamCaseEmitter.CfMeshDictPath],
                domainStlSha256 = r.Sha256ByRelPath[OpenFoamCaseEmitter.CfMeshSurfacePath],
                wingStlSha256 = r.Sha256ByRelPath["constant/triSurface/wing.stl"]
            }).ToArray()
        };

        string metaJson = JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true });
        EnsureNoNonFiniteJson(metaJson);
        File.WriteAllBytes(Path.Combine(outDir, "trial-meta.json"), Encoding.UTF8.GetBytes(metaJson + "\n"));

        Console.WriteLine();
        Console.WriteLine($"Prepared {string.Join(", ", CfMeshRowIds)} (trial cfmesh) in '{outDir}' with hashes.sha256 and trial-meta.json.");
    }

    private static void VerifyCfMeshDomainSurface(string domainStlText, double expectedFluidVolumeM3)
    {
        foreach (string patch in new[] { "wing", "symmetry", "farfield" })
        {
            if (!domainStlText.Contains($"solid {patch}\n", StringComparison.Ordinal) ||
                !domainStlText.Contains($"endsolid {patch}\n", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"domain.stl missing named patch solid '{patch}'.");
            }
        }
        VerifyDomainStlClosureAndWinding(domainStlText, expectedFluidVolumeM3);
    }

    internal static (int Triangles, double SignedVolumeM3) VerifyDomainStlClosureAndWinding(
        string domainStlText, double expectedFluidVolumeM3)
    {
        var solidCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var directedEdges = new Dictionary<((double, double, double) A, (double, double, double) B), int>();
        var undirectedEdges = new Dictionary<((double, double, double) Lo, (double, double, double) Hi), int>();

        static double NormZero(double x) => x == 0.0 ? 0.0 : x;
        static int CmpPt((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        {
            int c = a.X.CompareTo(b.X);
            if (c != 0) return c;
            c = a.Y.CompareTo(b.Y);
            return c != 0 ? c : a.Z.CompareTo(b.Z);
        }

        string? currentSolid = null;
        var verts = new (double X, double Y, double Z)[3];
        int vIdx = 0;
        int totalTris = 0;
        double signedVol6 = 0.0;

        foreach (string raw in domainStlText.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("solid ", StringComparison.Ordinal))
            {
                currentSolid = line["solid ".Length..].Trim();
                solidCounts.TryAdd(currentSolid, 0);
            }
            else if (line.StartsWith("endsolid ", StringComparison.Ordinal))
            {
                currentSolid = null;
            }
            else if (line.StartsWith("vertex ", StringComparison.Ordinal))
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 4)
                    throw new InvalidOperationException($"Malformed vertex line in domain.stl: '{line}'.");
                double x = NormZero(double.Parse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture));
                double y = NormZero(double.Parse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture));
                double z = NormZero(double.Parse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture));
                if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                    throw new InvalidOperationException($"Non-finite vertex in domain.stl: '{line}'.");
                verts[vIdx++] = (x, y, z);
                if (vIdx == 3)
                {
                    vIdx = 0;
                    var a = verts[0];
                    var b = verts[1];
                    var c = verts[2];
                    double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
                    double wx = c.X - a.X, wy = c.Y - a.Y, wz = c.Z - a.Z;
                    double cx = uy * wz - uz * wy, cy = uz * wx - ux * wz, cz = ux * wy - uy * wx;
                    double area2 = Math.Sqrt(cx * cx + cy * cy + cz * cz);
                    if (!(area2 > 0.0))
                        throw new InvalidOperationException("Degenerate zero-area triangle in domain.stl.");

                    signedVol6 += a.X * (b.Y * c.Z - b.Z * c.Y)
                                + a.Y * (b.Z * c.X - b.X * c.Z)
                                + a.Z * (b.X * c.Y - b.Y * c.X);

                    foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) })
                    {
                        directedEdges[(p, q)] = directedEdges.GetValueOrDefault((p, q)) + 1;
                        var key = CmpPt(p, q) <= 0 ? (p, q) : (q, p);
                        undirectedEdges[key] = undirectedEdges.GetValueOrDefault(key) + 1;
                    }

                    totalTris++;
                    if (currentSolid is not null) solidCounts[currentSolid]++;
                }
            }
        }

        if (vIdx != 0 || totalTris == 0)
            throw new InvalidOperationException($"domain.stl triangle stream incomplete (triangles={totalTris}, trailingVerts={vIdx}).");
        foreach (string patch in new[] { "wing", "symmetry", "farfield" })
        {
            if (solidCounts.GetValueOrDefault(patch) <= 0)
                throw new InvalidOperationException($"domain.stl solid '{patch}' has no triangles.");
        }

        int openEdges = 0, nonManifoldEdges = 0, inconsistentWindingEdges = 0;
        foreach (var ((lo, hi), count) in undirectedEdges)
        {
            if (count == 1) { openEdges++; continue; }
            if (count != 2) { nonManifoldEdges++; continue; }
            int fwd = directedEdges.GetValueOrDefault((lo, hi));
            int rev = directedEdges.GetValueOrDefault((hi, lo));
            if (fwd != 1 || rev != 1) inconsistentWindingEdges++;
        }

        if (openEdges != 0 || nonManifoldEdges != 0 || inconsistentWindingEdges != 0)
            throw new InvalidOperationException(
                $"domain.stl is not a closed consistently-wound manifold (openEdges={openEdges}, nonManifold={nonManifoldEdges}, inconsistentWinding={inconsistentWindingEdges}).");

        double signedVolumeM3 = signedVol6 / 6.0;
        if (!double.IsFinite(signedVolumeM3) || signedVolumeM3 <= 0.0)
            throw new InvalidOperationException(
                $"domain.stl signed volume is {signedVolumeM3:G12} m^3; expected positive outward-from-fluid volume {expectedFluidVolumeM3:G12} m^3.");

        double relErr = Math.Abs(signedVolumeM3 - expectedFluidVolumeM3) / expectedFluidVolumeM3;
        if (relErr > 1e-6)
            throw new InvalidOperationException(
                $"domain.stl signed volume {signedVolumeM3:G12} m^3 differs from expected fluid volume {expectedFluidVolumeM3:G12} m^3 (relErr={relErr:G6}).");

        return (totalTris, signedVolumeM3);
    }

    internal static void ValidateCfMeshDictKeywords(string meshDict, string label) =>
        _ = ValidateAndParseCfMeshDict(meshDict, label);

    private static Dictionary<string, FoamDictEntry> ValidateAndParseCfMeshDict(string meshDict, string label)
    {
        var tokens = TokenizeFoamDict(meshDict);
        int pos = 0;
        var root = ParseFoamDictEntries(tokens, ref pos, isRoot: true, label);
        if (pos != tokens.Count)
            throw new InvalidOperationException($"{label}: unexpected trailing token '{tokens[pos]}'.");

        foreach (var (key, entry) in root)
        {
            if (!AllowedMeshDictRootKeys.Contains(key))
                throw new InvalidOperationException($"{label}: unknown root keyword '{key}' (not in v2512 cfMesh allow-list).");
        }

        ValidateSubDictKeys(root, "FoamFile", AllowedFoamFileKeys, label, required: true);
        RequireScalarOrValue(root, "surfaceFile", label);
        RequireScalarOrValue(root, "maxCellSize", label);

        if (root.TryGetValue("localRefinement", out var localRef))
        {
            var localDict = RequireDict(localRef, "localRefinement", label);
            foreach (var (patchName, patchEntry) in localDict)
            {
                string path = $"localRefinement.{patchName}";
                var pDict = RequireDict(patchEntry, path, label);
                CheckAllowedKeys(pDict, AllowedLocalRefinementPatchKeys, path, label);
                bool hasCellSize = pDict.ContainsKey("cellSize");
                bool hasLevels = pDict.ContainsKey("additionalRefinementLevels");
                if (hasCellSize && hasLevels)
                    throw new InvalidOperationException($"{label}: {path} sets both cellSize and additionalRefinementLevels (additionalRefinementLevels silently overrides cellSize).");
                if (!hasCellSize && !hasLevels)
                    throw new InvalidOperationException($"{label}: {path} must set cellSize or additionalRefinementLevels.");
            }
        }

        if (root.TryGetValue("objectRefinements", out var objRef))
        {
            var objDict = RequireDict(objRef, "objectRefinements", label);
            foreach (var (objName, objEntry) in objDict)
            {
                string path = $"objectRefinements.{objName}";
                var oDict = RequireDict(objEntry, path, label);
                CheckAllowedKeys(oDict, AllowedBoxObjectRefinementKeys, path, label);
                string? typeVal = GetSingleValueToken(oDict, "type");
                if (!string.Equals(typeVal, "box", StringComparison.Ordinal))
                    throw new InvalidOperationException($"{label}: {path}.type must be 'box', got '{typeVal ?? "<missing>"}'.");
                foreach (string req in new[] { "centre", "lengthX", "lengthY", "lengthZ" })
                {
                    if (!oDict.ContainsKey(req))
                        throw new InvalidOperationException($"{label}: {path} missing required boxRefinement keyword '{req}'.");
                }
                bool hasCellSize = oDict.ContainsKey("cellSize");
                bool hasLevels = oDict.ContainsKey("additionalRefinementLevels");
                if (hasCellSize && hasLevels)
                    throw new InvalidOperationException($"{label}: {path} sets both cellSize and additionalRefinementLevels (cellSize silently overrides additionalRefinementLevels in objectRefinement.C:68-80).");
                if (!hasCellSize && !hasLevels)
                    throw new InvalidOperationException($"{label}: {path} must set cellSize or additionalRefinementLevels.");
            }
        }

        if (root.TryGetValue("boundaryLayers", out var blEntry))
        {
            var blDict = RequireDict(blEntry, "boundaryLayers", label);
            CheckAllowedKeys(blDict, AllowedBoundaryLayersKeys, "boundaryLayers", label);
            if (blDict.TryGetValue("patchBoundaryLayers", out var pblEntry))
            {
                var pblDict = RequireDict(pblEntry, "boundaryLayers.patchBoundaryLayers", label);
                foreach (var (patchName, pEntry) in pblDict)
                {
                    var pDict = RequireDict(pEntry, $"boundaryLayers.patchBoundaryLayers.{patchName}", label);
                    CheckAllowedKeys(pDict, AllowedPatchBoundaryLayerKeys, $"boundaryLayers.patchBoundaryLayers.{patchName}", label);
                }
            }
            if (blDict.TryGetValue("optimisationParameters", out var optEntry))
            {
                var optDict = RequireDict(optEntry, "boundaryLayers.optimisationParameters", label);
                CheckAllowedKeys(optDict, AllowedOptimisationParameterKeys, "boundaryLayers.optimisationParameters", label);
            }
        }

        if (root.TryGetValue("renameBoundary", out var rbEntry))
        {
            var rbDict = RequireDict(rbEntry, "renameBoundary", label);
            CheckAllowedKeys(rbDict, AllowedRenameBoundaryKeys, "renameBoundary", label);
            if (rbDict.TryGetValue("newPatchNames", out var npnEntry))
            {
                var npnDict = RequireDict(npnEntry, "renameBoundary.newPatchNames", label);
                foreach (var (patchName, pEntry) in npnDict)
                {
                    var pDict = RequireDict(pEntry, $"renameBoundary.newPatchNames.{patchName}", label);
                    CheckAllowedKeys(pDict, AllowedRenamePatchKeys, $"renameBoundary.newPatchNames.{patchName}", label);
                    if (!pDict.ContainsKey("newName"))
                        throw new InvalidOperationException($"{label}: renameBoundary.newPatchNames.{patchName} missing required keyword 'newName'.");
                }
            }
        }

        return root;

        static void ValidateSubDictKeys(
            Dictionary<string, FoamDictEntry> parent, string name, HashSet<string> allowed, string lbl, bool required)
        {
            if (!parent.TryGetValue(name, out var e))
            {
                if (required) throw new InvalidOperationException($"{lbl}: missing required sub-dictionary '{name}'.");
                return;
            }
            CheckAllowedKeys(RequireDict(e, name, lbl), allowed, name, lbl);
        }

        static void RequireScalarOrValue(Dictionary<string, FoamDictEntry> parent, string name, string lbl)
        {
            if (!parent.TryGetValue(name, out var e) || e.SubDict is not null || e.ValueTokens is not { Count: > 0 })
                throw new InvalidOperationException($"{lbl}: missing required value entry '{name}'.");
        }

        static Dictionary<string, FoamDictEntry> RequireDict(FoamDictEntry entry, string path, string lbl) =>
            entry.SubDict ?? throw new InvalidOperationException($"{lbl}: '{path}' must be a sub-dictionary.");

        static void CheckAllowedKeys(
            Dictionary<string, FoamDictEntry> dict, HashSet<string> allowed, string path, string lbl)
        {
            foreach (var (k, v) in dict)
            {
                if (!allowed.Contains(k))
                    throw new InvalidOperationException($"{lbl}: unknown keyword '{k}' in '{path}' (not read by OpenFOAM v2512 cfMesh).");
                if (v.SubDict is not null && k is not ("patchBoundaryLayers" or "optimisationParameters" or "newPatchNames"))
                    throw new InvalidOperationException($"{lbl}: unexpected sub-dictionary '{k}' in '{path}'.");
            }
        }

        static string? GetSingleValueToken(Dictionary<string, FoamDictEntry> dict, string key) =>
            dict.TryGetValue(key, out var e) && e.SubDict is null && e.ValueTokens is { Count: 1 } ? e.ValueTokens[0] : null;
    }

    private sealed record FoamDictEntry(Dictionary<string, FoamDictEntry>? SubDict, List<string>? ValueTokens);

    private static List<string> TokenizeFoamDict(string text)
    {
        var tokens = new List<string>();
        int i = 0, n = text.Length;
        while (i < n)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < n && text[i + 1] == '/')
            {
                i += 2;
                while (i < n && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < n && text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < n && !(text[i] == '*' && text[i + 1] == '/')) i++;
                i = Math.Min(n, i + 2);
                continue;
            }
            if (c is '{' or '}' or ';' or '(' or ')')
            {
                tokens.Add(c.ToString());
                i++;
                continue;
            }
            if (c == '"')
            {
                int start = i++;
                while (i < n && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < n) i += 2;
                    else i++;
                }
                if (i >= n) throw new InvalidOperationException("Unterminated string literal in meshDict.");
                i++;
                tokens.Add(text[start..i]);
                continue;
            }
            int tokStart = i;
            while (i < n && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}' or ';' or '(' or ')' or '"'))
            {
                if (text[i] == '/' && i + 1 < n && (text[i + 1] == '/' || text[i + 1] == '*')) break;
                i++;
            }
            tokens.Add(text[tokStart..i]);
        }
        return tokens;
    }

    private static Dictionary<string, FoamDictEntry> ParseFoamDictEntries(
        List<string> tokens, ref int pos, bool isRoot, string label)
    {
        var map = new Dictionary<string, FoamDictEntry>(StringComparer.Ordinal);
        while (pos < tokens.Count)
        {
            string tok = tokens[pos];
            if (tok == "}")
            {
                if (isRoot) throw new InvalidOperationException($"{label}: unexpected '}}' at root.");
                pos++;
                return map;
            }
            if (tok is "{" or ";" or "(" or ")")
                throw new InvalidOperationException($"{label}: unexpected delimiter '{tok}' where keyword was expected.");

            string key = tok;
            pos++;
            if (pos >= tokens.Count)
                throw new InvalidOperationException($"{label}: unexpected EOF after keyword '{key}'.");

            if (tokens[pos] == "{")
            {
                pos++;
                var sub = ParseFoamDictEntries(tokens, ref pos, isRoot: false, label);
                if (!map.TryAdd(key, new FoamDictEntry(sub, null)))
                    throw new InvalidOperationException($"{label}: duplicate sub-dictionary '{key}'.");
            }
            else
            {
                var vals = new List<string>();
                int parenDepth = 0;
                while (pos < tokens.Count)
                {
                    string v = tokens[pos++];
                    if (v == "(") parenDepth++;
                    else if (v == ")")
                    {
                        parenDepth--;
                        if (parenDepth < 0) throw new InvalidOperationException($"{label}: unmatched ')' in entry '{key}'.");
                    }
                    else if (v == ";" && parenDepth == 0)
                    {
                        break;
                    }
                    else if (v is "{" or "}" && parenDepth == 0)
                    {
                        throw new InvalidOperationException($"{label}: missing ';' before '{v}' in entry '{key}'.");
                    }
                    vals.Add(v);
                }
                if (parenDepth != 0 || vals.Count == 0)
                    throw new InvalidOperationException($"{label}: malformed value for keyword '{key}'.");
                if (!map.TryAdd(key, new FoamDictEntry(null, vals)))
                    throw new InvalidOperationException($"{label}: duplicate keyword '{key}'.");
            }
        }
        if (!isRoot)
            throw new InvalidOperationException($"{label}: unclosed '{{' in meshDict.");
        return map;
    }

    private static void VerifyCfMeshBaseCase(
        SortedDictionary<string, string> files, TypedCaseModel model, WingBounds bounds, double rootChord)
    {
        if (!files.ContainsKey(OpenFoamCaseEmitter.CfMeshDictPath))
            throw new InvalidOperationException("Emitter did not produce system/meshDict (CfMesh not selected).");
        if (files.ContainsKey("system/snappyHexMeshDict") || files.ContainsKey("system/blockMeshDict") || files.ContainsKey(GmshCase.GeoPath))
            throw new InvalidOperationException("Unexpected snappy, blockMesh, or Gmsh file emitted in cfMesh case.");

        var box = OpenFoamCaseEmitter.DomainBox(model);
        double upstreamChords = (bounds.MinX - box.XMin) / rootChord;
        double downstreamChords = (box.XMax - bounds.MaxX) / rootChord;
        if (upstreamChords < MeshGateEvaluator.MinUpstreamChordsLimit || downstreamChords < MeshGateEvaluator.MinDownstreamChordsLimit)
            throw new InvalidOperationException($"Domain box chords ({upstreamChords:0.##}, {downstreamChords:0.##}) below gate floor (10, 20).");

        string meshDict = files[OpenFoamCaseEmitter.CfMeshDictPath];
        var root = ValidateAndParseCfMeshDict(meshDict, "C1 system/meshDict");
        VerifyCfMeshRowStructure(root, isC2: false, "C1 system/meshDict");
    }

    internal static List<TeBoxSpec> BuildTrailingEdgeBoxes(IReadOnlyList<Tri3D> baseTris)
    {
        if (baseTris.Count == 0)
            throw new InvalidOperationException("No trailing-edge base triangles available to build refinement boxes.");

        double yMinAll = baseTris.Min(t => Math.Min(t.A.Y, Math.Min(t.B.Y, t.C.Y)));
        double yMaxAll = baseTris.Max(t => Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y)));
        double span = yMaxAll - yMinAll;
        if (!(span > 0.0) || !double.IsFinite(span))
            throw new InvalidOperationException($"Invalid trailing-edge span {span}.");

        const double padXZ = 0.0008; // 0.8 mm around base in x and z
        const double padY = 0.0010;  // 1.0 mm spanwise overlap between adjacent boxes

        var boxes = new List<TeBoxSpec>(CfMeshTeBoxCount);
        for (int k = 0; k < CfMeshTeBoxCount; k++)
        {
            double lo = yMinAll + span * k / CfMeshTeBoxCount;
            double hi = yMinAll + span * (k + 1) / CfMeshTeBoxCount;

            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
            int hits = 0;
            foreach (var tri in baseTris)
            {
                double cy = (tri.A.Y + tri.B.Y + tri.C.Y) / 3.0;
                bool inSlice = k == CfMeshTeBoxCount - 1 ? (cy >= lo && cy <= hi + 1e-9) : (cy >= lo && cy < hi);
                if (!inSlice) continue;
                hits++;
                foreach (var p in (ReadOnlySpan<Vec3D>)[tri.A, tri.B, tri.C])
                {
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                    minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z);
                }
            }
            if (hits == 0)
                throw new InvalidOperationException($"Trailing-edge slice {k} [{lo:G6}, {hi:G6}] matched 0 base triangles.");

            double bx0 = minX - padXZ, bx1 = maxX + padXZ;
            double by0 = Math.Max(0.0, minY - padY), by1 = maxY + padY;
            double bz0 = minZ - padXZ, bz1 = maxZ + padXZ;
            boxes.Add(new TeBoxSpec(
                Name: $"te_{k}",
                AdditionalRefinementLevels: CfMeshTeBoxAdditionalRefinementLevels,
                CellSizeMeters: CfMeshTeBoxCellSizeMeters,
                CentreX: 0.5 * (bx0 + bx1),
                CentreY: 0.5 * (by0 + by1),
                CentreZ: 0.5 * (bz0 + bz1),
                LengthX: bx1 - bx0,
                LengthY: by1 - by0,
                LengthZ: bz1 - bz0));
        }
        return boxes;
    }

    internal static SortedDictionary<string, string> DeriveC2(
        SortedDictionary<string, string> c1,
        IReadOnlyList<TeBoxSpec> teBoxes)
    {
        var c2 = new SortedDictionary<string, string>(c1, StringComparer.Ordinal);
        string dict = c2[OpenFoamCaseEmitter.CfMeshDictPath];

        string F(double v) => v.ToString("G17", CultureInfo.InvariantCulture);

        string oldLocalWing = $"    wing\n    {{\n        cellSize {F(0.05 / 32.0)};\n    }}";
        string newLocalWing =
            $"    wing\n    {{\n        cellSize {F(CfMeshC2WingCellSizeMeters)};\n" +
            $"        refinementThickness {F(CfMeshC2RefinementThicknessMeters)};\n    }}";
        dict = ReplaceExactlyOnce(dict, oldLocalWing, newLocalWing, "C1 localRefinement wing");

        // Append the 5 stepped TE boxes inside objectRefinements right before its closing brace.
        // Use additionalRefinementLevels 8 (exact 0.05 / 2^8 = 0.1953 mm) rather than cellSize 0.0001953125,
        // because objectRefinement::calculateAdditionalRefLevels (objectRefinement.C:123) over-refines exact powers of 2 by +1 level.
        const string objectRefEndAnchor = "\n}\n\nboundaryLayers\n";
        var teSb = new StringBuilder();
        foreach (var b in teBoxes)
        {
            teSb.Append("\n    ").Append(b.Name).Append("\n    {\n")
                .Append("        type box;\n")
                .Append("        additionalRefinementLevels ").Append(b.AdditionalRefinementLevels.ToString(CultureInfo.InvariantCulture)).Append(";\n")
                .Append("        centre (").Append(F(b.CentreX)).Append(' ').Append(F(b.CentreY)).Append(' ').Append(F(b.CentreZ)).Append(");\n")
                .Append("        lengthX ").Append(F(b.LengthX)).Append(";\n")
                .Append("        lengthY ").Append(F(b.LengthY)).Append(";\n")
                .Append("        lengthZ ").Append(F(b.LengthZ)).Append(";\n")
                .Append("    }");
        }
        dict = ReplaceExactlyOnce(dict, objectRefEndAnchor, teSb.ToString() + objectRefEndAnchor, "C1 objectRefinements close");

        dict = ReplaceExactlyOnce(dict, "allowDiscontinuity 0;", "allowDiscontinuity 1;", "C1 allowDiscontinuity");
        dict = ReplaceExactlyOnce(dict, "maxNumIterations 10;", "maxNumIterations 15;", "C1 maxNumIterations");
        dict = ReplaceExactlyOnce(dict, "featureSizeFactor 0.3;", "featureSizeFactor 0.8;", "C1 featureSizeFactor");
        dict = ReplaceExactlyOnce(dict, "relThicknessTol 0.1;", "relThicknessTol 0.25;", "C1 relThicknessTol");

        ValidateCfMeshDictKeywords(dict, "C2 system/meshDict");
        c2[OpenFoamCaseEmitter.CfMeshDictPath] = dict;
        return c2;
    }

    internal static List<string> VerifyAndCollectC1C2Diff(
        SortedDictionary<string, string> c1,
        SortedDictionary<string, string> c2)
    {
        var diff = DiffCase("C1", c1, "C2", c2);
        if (diff.ChangedFiles.Count != 1 || diff.ChangedFiles[0] != OpenFoamCaseEmitter.CfMeshDictPath)
            throw new InvalidOperationException(
                $"Expected only {OpenFoamCaseEmitter.CfMeshDictPath} to differ between C1 and C2, got: {string.Join(", ", diff.ChangedFiles)}.");

        string d1 = c1[OpenFoamCaseEmitter.CfMeshDictPath];
        string d2 = c2[OpenFoamCaseEmitter.CfMeshDictPath];
        var r1 = ValidateAndParseCfMeshDict(d1, "C1 system/meshDict");
        var r2 = ValidateAndParseCfMeshDict(d2, "C2 system/meshDict");

        VerifyCfMeshRowStructure(r1, isC2: false, "C1 system/meshDict");
        VerifyCfMeshRowStructure(r2, isC2: true, "C2 system/meshDict");

        // Verify wake box is identical between C1 and C2.
        var wake1 = GetRequiredSubDict(GetRequiredSubDict(r1, "objectRefinements", "C1 system/meshDict"), "wake", "C1 system/meshDict");
        var wake2 = GetRequiredSubDict(GetRequiredSubDict(r2, "objectRefinements", "C2 system/meshDict"), "wake", "C2 system/meshDict");
        foreach (string key in new[] { "type", "cellSize", "centre", "lengthX", "lengthY", "lengthZ" })
        {
            if (!wake1[key].ValueTokens!.SequenceEqual(wake2[key].ValueTokens!, StringComparer.Ordinal))
                throw new InvalidOperationException($"C2 system/meshDict unexpectedly altered objectRefinements.wake.{key}.");
        }

        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(c1);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(c2);
        return diff.ReportLines;
    }

    private static void VerifyCfMeshRowStructure(Dictionary<string, FoamDictEntry> root, bool isC2, string label)
    {
        RequireExactKeys(root, ["FoamFile", "surfaceFile", "maxCellSize", "localRefinement", "objectRefinements", "boundaryLayers", "renameBoundary"], label);
        RequireExactToken(root, "surfaceFile", $"\"{OpenFoamCaseEmitter.CfMeshFeatureSurfacePath}\"", label);
        RequireExactDouble(root, "maxCellSize", 0.05, 1e-12, label);

        var local = GetRequiredSubDict(root, "localRefinement", label);
        RequireExactKeys(local, ["wing"], $"{label}.localRefinement");
        var localWing = GetRequiredSubDict(local, "wing", $"{label}.localRefinement");
        if (isC2)
        {
            RequireExactKeys(localWing, ["cellSize", "refinementThickness"], $"{label}.localRefinement.wing");
            RequireExactDouble(localWing, "cellSize", CfMeshC2WingCellSizeMeters, 1e-12, $"{label}.localRefinement.wing");
            RequireExactDouble(localWing, "refinementThickness", CfMeshC2RefinementThicknessMeters, 1e-12, $"{label}.localRefinement.wing");
        }
        else
        {
            RequireExactKeys(localWing, ["cellSize"], $"{label}.localRefinement.wing");
            RequireExactDouble(localWing, "cellSize", 0.05 / 32.0, 1e-12, $"{label}.localRefinement.wing");
        }

        var objRef = GetRequiredSubDict(root, "objectRefinements", label);
        string[] expectedObjs = isC2 ? ["wake", "te_0", "te_1", "te_2", "te_3", "te_4"] : ["wake"];
        RequireExactKeys(objRef, expectedObjs, $"{label}.objectRefinements");

        var wake = GetRequiredSubDict(objRef, "wake", $"{label}.objectRefinements");
        RequireExactKeys(wake, ["type", "cellSize", "centre", "lengthX", "lengthY", "lengthZ"], $"{label}.objectRefinements.wake");
        RequireExactToken(wake, "type", "box", $"{label}.objectRefinements.wake");
        RequireExactDouble(wake, "cellSize", 0.0125, 1e-12, $"{label}.objectRefinements.wake");

        if (isC2)
        {
            for (int k = 0; k < CfMeshTeBoxCount; k++)
            {
                string teName = $"te_{k}";
                string tePath = $"{label}.objectRefinements.{teName}";
                var te = GetRequiredSubDict(objRef, teName, $"{label}.objectRefinements");
                RequireExactKeys(te, ["type", "additionalRefinementLevels", "centre", "lengthX", "lengthY", "lengthZ"], tePath);
                RequireExactToken(te, "type", "box", tePath);
                RequireExactDouble(te, "additionalRefinementLevels", CfMeshTeBoxAdditionalRefinementLevels, 1e-12, tePath);
            }
        }

        var bl = GetRequiredSubDict(root, "boundaryLayers", label);
        RequireExactKeys(bl, ["patchBoundaryLayers", "untangleLayers", "optimiseLayer", "optimisationParameters"], $"{label}.boundaryLayers");
        RequireExactDouble(bl, "untangleLayers", 1.0, 1e-12, $"{label}.boundaryLayers");
        RequireExactDouble(bl, "optimiseLayer", 1.0, 1e-12, $"{label}.boundaryLayers");

        var pbl = GetRequiredSubDict(bl, "patchBoundaryLayers", $"{label}.boundaryLayers");
        RequireExactKeys(pbl, ["wing"], $"{label}.boundaryLayers.patchBoundaryLayers");
        var pblWing = GetRequiredSubDict(pbl, "wing", $"{label}.boundaryLayers.patchBoundaryLayers");
        RequireExactKeys(pblWing, ["nLayers", "thicknessRatio", "maxFirstLayerThickness", "allowDiscontinuity"], $"{label}.boundaryLayers.patchBoundaryLayers.wing");
        RequireExactDouble(pblWing, "nLayers", 20.0, 1e-12, $"{label}.boundaryLayers.patchBoundaryLayers.wing");
        RequireExactDouble(pblWing, "thicknessRatio", 1.18, 1e-12, $"{label}.boundaryLayers.patchBoundaryLayers.wing");
        RequireExactDouble(pblWing, "maxFirstLayerThickness", 5.0e-6, 1e-15, $"{label}.boundaryLayers.patchBoundaryLayers.wing");
        RequireExactDouble(pblWing, "allowDiscontinuity", isC2 ? 1.0 : 0.0, 1e-12, $"{label}.boundaryLayers.patchBoundaryLayers.wing");

        var opt = GetRequiredSubDict(bl, "optimisationParameters", $"{label}.boundaryLayers");
        RequireExactKeys(opt, ["nSmoothNormals", "maxNumIterations", "featureSizeFactor", "recalculateNormals", "relThicknessTol"], $"{label}.boundaryLayers.optimisationParameters");
        RequireExactDouble(opt, "nSmoothNormals", 5.0, 1e-12, $"{label}.boundaryLayers.optimisationParameters");
        RequireExactDouble(opt, "maxNumIterations", isC2 ? 15.0 : 10.0, 1e-12, $"{label}.boundaryLayers.optimisationParameters");
        RequireExactDouble(opt, "featureSizeFactor", isC2 ? 0.8 : 0.3, 1e-12, $"{label}.boundaryLayers.optimisationParameters");
        RequireExactDouble(opt, "recalculateNormals", 1.0, 1e-12, $"{label}.boundaryLayers.optimisationParameters");
        RequireExactDouble(opt, "relThicknessTol", isC2 ? 0.25 : 0.1, 1e-12, $"{label}.boundaryLayers.optimisationParameters");

        var rb = GetRequiredSubDict(root, "renameBoundary", label);
        RequireExactKeys(rb, ["newPatchNames"], $"{label}.renameBoundary");
        var npn = GetRequiredSubDict(rb, "newPatchNames", $"{label}.renameBoundary");
        RequireExactKeys(npn, ["wing", "symmetry", "farfield"], $"{label}.renameBoundary.newPatchNames");
        foreach (var (patch, patchType) in new[] { ("wing", "wall"), ("symmetry", "symmetry"), ("farfield", "patch") })
        {
            var pDict = GetRequiredSubDict(npn, patch, $"{label}.renameBoundary.newPatchNames");
            RequireExactKeys(pDict, ["newName", "type"], $"{label}.renameBoundary.newPatchNames.{patch}");
            RequireExactToken(pDict, "newName", patch, $"{label}.renameBoundary.newPatchNames.{patch}");
            RequireExactToken(pDict, "type", patchType, $"{label}.renameBoundary.newPatchNames.{patch}");
        }
    }

    private static Dictionary<string, FoamDictEntry> GetRequiredSubDict(
        Dictionary<string, FoamDictEntry> parent, string key, string label)
    {
        if (!parent.TryGetValue(key, out var e) || e.SubDict is null)
            throw new InvalidOperationException($"{label} missing required sub-dictionary '{key}'.");
        return e.SubDict;
    }

    private static void RequireExactKeys(Dictionary<string, FoamDictEntry> dict, string[] expectedKeys, string label)
    {
        var expectedSet = new HashSet<string>(expectedKeys, StringComparer.Ordinal);
        foreach (string k in expectedKeys)
        {
            if (!dict.ContainsKey(k))
                throw new InvalidOperationException($"{label} missing required key '{k}'.");
        }
        foreach (string k in dict.Keys)
        {
            if (!expectedSet.Contains(k))
                throw new InvalidOperationException($"{label} contains unexpected key '{k}'.");
        }
    }

    private static void RequireExactToken(Dictionary<string, FoamDictEntry> dict, string key, string expected, string label)
    {
        if (!dict.TryGetValue(key, out var e) || e.SubDict is not null || e.ValueTokens is not { Count: 1 } ||
            !string.Equals(e.ValueTokens[0], expected, StringComparison.Ordinal))
        {
            string actual = e?.ValueTokens is { } v ? string.Join(' ', v) : "<missing>";
            throw new InvalidOperationException($"{label} '{key}' is '{actual}', expected '{expected}'.");
        }
    }

    private static void RequireExactDouble(Dictionary<string, FoamDictEntry> dict, string key, double expected, double tol, string label)
    {
        if (!dict.TryGetValue(key, out var e) || e.SubDict is not null || e.ValueTokens is not { Count: 1 } ||
            !double.TryParse(e.ValueTokens[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double actual) ||
            !double.IsFinite(actual))
        {
            throw new InvalidOperationException($"{label} missing numeric entry '{key}'.");
        }
        if (Math.Abs(actual - expected) > tol)
            throw new InvalidOperationException($"{label} '{key}' is {actual:G17}, expected {expected:G17}.");
    }

    private static string ReplaceExactlyOnce(string text, string from, string to, string label)
    {
        int count = CountOccurrences(text, from);
        if (count != 1)
            throw new InvalidOperationException($"Expected exactly one '{label}' match, found {count}.");
        return text.Replace(from, to, StringComparison.Ordinal);
    }

    private static void VerifyProtocolBaseCase(
        SortedDictionary<string, string> files, TypedCaseModel model, WingBounds bounds, double rootChord)
    {
        if (!files.ContainsKey("system/snappyHexMeshDict") || !files.ContainsKey("system/blockMeshDict"))
            throw new InvalidOperationException("Emitter did not produce snappyHexMeshDict and blockMeshDict (SnappyHexMesh not selected).");
        if (files.ContainsKey("system/meshDict") || files.ContainsKey(GmshCase.GeoPath))
            throw new InvalidOperationException("Unexpected cfMesh or Gmsh file emitted.");

        string block = files["system/blockMeshDict"];
        var divMatch = Regex.Match(block, @"hex \(0 1 2 3 4 5 6 7\) \((\d+) (\d+) (\d+)\)", RegexOptions.CultureInvariant);
        if (!divMatch.Success)
            throw new InvalidOperationException("blockMeshDict missing hex divisions.");
        int nx = int.Parse(divMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        int ny = int.Parse(divMatch.Groups[2].Value, CultureInfo.InvariantCulture);
        int nz = int.Parse(divMatch.Groups[3].Value, CultureInfo.InvariantCulture);
        if (nx != 22 || ny != 16 || nz != 14)
            throw new InvalidOperationException($"Protocol specifies block divisions 22 x 16 x 14 (4,928), got {nx} x {ny} x {nz} ({nx * ny * nz}).");

        var box = OpenFoamCaseEmitter.DomainBox(model);
        double upstreamChords = (bounds.MinX - box.XMin) / rootChord;
        double downstreamChords = (box.XMax - bounds.MaxX) / rootChord;
        if (upstreamChords < MeshGateEvaluator.MinUpstreamChordsLimit || downstreamChords < MeshGateEvaluator.MinDownstreamChordsLimit)
            throw new InvalidOperationException($"Domain box chords ({upstreamChords:0.##}, {downstreamChords:0.##}) below gate floor (10, 20).");

        string snappy = files["system/snappyHexMeshDict"];
        string[] requiredSnappyLines =
        [
            "scale 0.001;",
            "maxGlobalCells      8000000;",
            "nCellsBetweenLevels 3;",
            FeaturesEmptyLine,
            "level (5 6);",
            "resolveFeatureAngle 30;",
            "nSurfaceLayers 20;",
            "featureAngle    130;",
            MedialRatioDefaultLine,
            "maxNonOrtho         65;",
            "maxNonOrtho     75;"
        ];
        foreach (string expected in requiredSnappyLines)
        {
            if (!snappy.Contains(expected, StringComparison.Ordinal))
                throw new InvalidOperationException($"S1 snappyHexMeshDict missing protocol line '{expected}'.");
        }
        VerifySnappyDouble(snappy, "expansionRatio", 1.18, 1e-12);
        VerifySnappyDouble(snappy, "firstLayerThickness", 5.0e-6, 1e-15);
        VerifySnappyDouble(snappy, "minThickness", 5.0e-7, 1e-16);
    }

    private static void VerifySnappyDouble(string snappy, string key, double expected, double tol)
    {
        var m = Regex.Match(snappy, @"\b" + Regex.Escape(key) + @"\s+([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)\s*;", RegexOptions.CultureInvariant);
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double actual) || !double.IsFinite(actual))
            throw new InvalidOperationException($"S1 snappyHexMeshDict missing numeric entry '{key}'.");
        if (Math.Abs(actual - expected) > tol)
            throw new InvalidOperationException($"S1 snappyHexMeshDict '{key}' is {actual:G17}, expected {expected:G17}.");
    }

    private static SortedDictionary<string, string> DeriveS2(SortedDictionary<string, string> s1)
    {
        var s2 = new SortedDictionary<string, string>(s1, StringComparer.Ordinal);
        string snappy = s2["system/snappyHexMeshDict"];
        int count = CountOccurrences(snappy, FeaturesEmptyLine);
        if (count != 1)
            throw new InvalidOperationException($"Expected exactly one '{FeaturesEmptyLine}' in S1 snappyHexMeshDict, found {count}.");
        s2["system/snappyHexMeshDict"] = snappy.Replace(FeaturesEmptyLine, FeaturesLevel10Line, StringComparison.Ordinal);
        s2["system/surfaceFeatureExtractDict"] = SurfaceFeatureExtractDict;
        s2["cfdw-manifest.json"] = BuildManifest(s2.Keys);
        return s2;
    }

    private static SortedDictionary<string, string> DeriveS3(SortedDictionary<string, string> s2)
    {
        var s3 = new SortedDictionary<string, string>(s2, StringComparer.Ordinal);
        string snappy = s3["system/snappyHexMeshDict"];
        int count = CountOccurrences(snappy, MedialRatioDefaultLine);
        if (count != 1)
            throw new InvalidOperationException($"Expected exactly one '{MedialRatioDefaultLine}' in S2 snappyHexMeshDict, found {count}.");
        s3["system/snappyHexMeshDict"] = snappy.Replace(MedialRatioDefaultLine, MedialRatioS3Line, StringComparison.Ordinal);
        s3["cfdw-manifest.json"] = BuildManifest(s3.Keys);
        return s3;
    }

    internal static SortedDictionary<string, string> DeriveT1(SortedDictionary<string, string> s2)
    {
        var t1 = new SortedDictionary<string, string>(s2, StringComparer.Ordinal);
        string snappy = t1["system/snappyHexMeshDict"];
        foreach (var (from, to) in ExpectedS2ToT1SnappyLines)
        {
            int count = CountOccurrences(snappy, from);
            if (count != 1)
                throw new InvalidOperationException($"Expected exactly one '{from}' in S2 snappyHexMeshDict, found {count}.");
            snappy = snappy.Replace(from, to, StringComparison.Ordinal);
        }
        t1["system/snappyHexMeshDict"] = snappy;
        return t1;
    }

    internal static List<string> VerifyAndCollectS2T1Diff(
        SortedDictionary<string, string> s2,
        SortedDictionary<string, string> t1)
    {
        var diff = DiffCase("S2", s2, "T1", t1);
        if (diff.ChangedFiles.Count != 1 || diff.ChangedFiles[0] != "system/snappyHexMeshDict")
            throw new InvalidOperationException(
                $"Expected only system/snappyHexMeshDict to differ between S2 and T1, got: {string.Join(", ", diff.ChangedFiles)}.");

        if (diff.SnappyDiffs.Count != ExpectedS2ToT1SnappyLines.Length)
            throw new InvalidOperationException(
                $"Expected exactly {ExpectedS2ToT1SnappyLines.Length} snappyHexMeshDict line diffs between S2 and T1, got {diff.SnappyDiffs.Count}.");

        for (int i = 0; i < ExpectedS2ToT1SnappyLines.Length; i++)
        {
            var (expA, expB) = ExpectedS2ToT1SnappyLines[i];
            var (lineNo, actA, actB) = diff.SnappyDiffs[i];
            if (!string.Equals(actA, expA, StringComparison.Ordinal) || !string.Equals(actB, expB, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"Unexpected S2 vs T1 diff at L{lineNo}: got '{actA}' -> '{actB}', expected '{expA}' -> '{expB}'.");
        }

        string t1Snappy = t1["system/snappyHexMeshDict"];
        string[] mustStay =
        [
            "maxGlobalCells      8000000;",
            FeaturesLevel10Line,
            "levels ((1e15 2));",
            "featureAngle    130;",
            MedialRatioDefaultLine,
            "maxNonOrtho         65;",
            "minFaceWeight       0.05;",
            "minVolRatio         0.01;",
            "minTetQuality       1e-15;"
        ];
        foreach (string stay in mustStay)
        {
            if (!t1Snappy.Contains(stay, StringComparison.Ordinal))
                throw new InvalidOperationException($"T1 snappyHexMeshDict unexpectedly altered or dropped '{stay}'.");
        }

        return diff.ReportLines;
    }

    private static string BuildManifest(IEnumerable<string> keys)
    {
        var sorted = keys.Where(k => k != "cfdw-manifest.json").OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var sb = new StringBuilder("[\n");
        for (int i = 0; i < sorted.Length; i++)
        {
            sb.Append("  \"").Append(sorted[i]).Append('"');
            if (i + 1 < sorted.Length) sb.Append(',');
            sb.Append('\n');
        }
        sb.Append("]\n");
        return sb.ToString();
    }

    private static List<string> VerifyAndCollectDiffs(
        SortedDictionary<string, string> s1,
        SortedDictionary<string, string> s2,
        SortedDictionary<string, string> s3)
    {
        var outLines = new List<string>();
        var s1VsS2 = DiffCase("S1", s1, "S2", s2);
        var s2VsS3 = DiffCase("S2", s2, "S3", s3);

        // Enforce that ONLY the protocol-named differences exist.
        var allowedS1S2Files = new HashSet<string>(StringComparer.Ordinal)
        {
            "system/snappyHexMeshDict", "system/surfaceFeatureExtractDict", "cfdw-manifest.json"
        };
        foreach (string f in s1VsS2.ChangedFiles)
        {
            if (!allowedS1S2Files.Contains(f))
                throw new InvalidOperationException($"Unexpected file difference between S1 and S2: '{f}'.");
        }
        if (s1VsS2.SnappyDiffs.Count != 1)
            throw new InvalidOperationException($"Expected exactly 1 snappyHexMeshDict line diff between S1 and S2, got {s1VsS2.SnappyDiffs.Count}.");

        if (s2VsS3.ChangedFiles.Count != 1 || s2VsS3.ChangedFiles[0] != "system/snappyHexMeshDict")
            throw new InvalidOperationException($"Expected only system/snappyHexMeshDict to differ between S2 and S3, got: {string.Join(", ", s2VsS3.ChangedFiles)}.");
        if (s2VsS3.SnappyDiffs.Count != 1)
            throw new InvalidOperationException($"Expected exactly 1 snappyHexMeshDict line diff between S2 and S3, got {s2VsS3.SnappyDiffs.Count}.");

        outLines.AddRange(s1VsS2.ReportLines);
        outLines.AddRange(s2VsS3.ReportLines);
        return outLines;
    }

    private static (List<string> ChangedFiles, List<(int LineNumber, string LineA, string LineB)> SnappyDiffs, List<string> ReportLines) DiffCase(
        string nameA, SortedDictionary<string, string> a, string nameB, SortedDictionary<string, string> b)
    {
        var changed = new List<string>();
        var lines = new List<string> { $"--- {nameA} vs {nameB} ---" };
        var snappyDiffs = new List<(int LineNumber, string LineA, string LineB)>();

        foreach (string key in a.Keys.Union(b.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal))
        {
            bool hasA = a.TryGetValue(key, out string? va);
            bool hasB = b.TryGetValue(key, out string? vb);
            if (hasA && hasB && string.Equals(va, vb, StringComparison.Ordinal)) continue;
            changed.Add(key);
            if (!hasA)
            {
                lines.Add($"  + {key} (added in {nameB})");
                continue;
            }
            if (!hasB)
            {
                lines.Add($"  - {key} (removed in {nameB})");
                continue;
            }
            lines.Add($"  ~ {key}:");
            string[] la = va!.Split('\n'), lb = vb!.Split('\n');
            int max = Math.Max(la.Length, lb.Length);
            for (int i = 0; i < max; i++)
            {
                string xa = i < la.Length ? la[i] : "<EOF>";
                string xb = i < lb.Length ? lb[i] : "<EOF>";
                if (!string.Equals(xa, xb, StringComparison.Ordinal))
                {
                    if (key == "system/snappyHexMeshDict") snappyDiffs.Add((i + 1, xa, xb));
                    lines.Add($"    L{i + 1} {nameA}: {xa}");
                    lines.Add($"    L{i + 1} {nameB}: {xb}");
                }
            }
        }
        return (changed, snappyDiffs, lines);
    }

    private static int CountOccurrences(string text, string needle)
    {
        int count = 0, pos = 0;
        while ((pos = text.IndexOf(needle, pos, StringComparison.Ordinal)) >= 0)
        {
            count++;
            pos += needle.Length;
        }
        return count;
    }

    public static void RunGmshDryReplay(string outDir) => GmshPreparer.RunGmshDryReplay(outDir);
    public static void FixAndVerifyGmshBoundary(string caseDir) => GmshPreparer.FixAndVerifyGmshBoundary(caseDir);
    public static void VerifyOpenFoamBoundaryFile(string caseDir, bool requireTypedGmshPatches) =>
        _ = GmshPreparer.VerifyOpenFoamBoundaryFile(caseDir, requireTypedGmshPatches);

    internal static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    internal static void EnsureNoNonFiniteJson(string json)
    {
        if (Regex.IsMatch(json, @"(?<![A-Za-z0-9_])(?:NaN|Infinity|-Infinity)(?![A-Za-z0-9_])", RegexOptions.CultureInvariant))
            throw new InvalidOperationException("Non-finite number token detected in JSON output.");
    }
}
