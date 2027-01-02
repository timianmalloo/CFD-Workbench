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

internal static class CasePreparer
{
    public static readonly string[] RowIds = ["S1", "S2", "S3"];
    public static readonly string[] Trial2RowIds = ["T1"];

    public static string[] RowIdsForTrial(int trial) => trial switch
    {
        1 => RowIds,
        2 => Trial2RowIds,
        _ => throw new ArgumentOutOfRangeException(nameof(trial), $"Unsupported trial {trial}; expected 1 or 2.")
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

        // Open an AuthoringSession with family wing 'base' and emit the base snappyHexMesh case via the product's emitter.
        using var session = new AuthoringSession();
        session.Open(blunt.BaseFoilSource, Guid.NewGuid().ToString("D"), true);

        var op = OperatingPoints.Custom(7.0, 3.0, hRef: 0.5);
        var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);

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

    internal static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    internal static void EnsureNoNonFiniteJson(string json)
    {
        if (Regex.IsMatch(json, @"(?<![A-Za-z0-9_])(?:NaN|Infinity|-Infinity)(?![A-Za-z0-9_])", RegexOptions.CultureInvariant))
            throw new InvalidOperationException("Non-finite number token detected in JSON output.");
    }
}
