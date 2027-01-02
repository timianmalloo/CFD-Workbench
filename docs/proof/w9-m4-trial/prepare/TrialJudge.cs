using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace W9M4Trial;

internal sealed record SurfaceDistanceSummary(
    double HausdorffMaxMm,
    double WallToDrawnMaxMm,
    double WallToDrawnP95Mm,
    double DrawnToWallMaxMm,
    double DrawnToWallP95Mm,
    double TrailingEdgeBaseMaxMm,
    int WingPatchVertices,
    int WingPatchFaces);

internal sealed record RegionDeficitSummary(
    string Region,
    int RegionFaces,
    int Count,
    double FractionOfRegion,
    double FractionOfDeficit,
    int? MinLayers);

internal sealed record HistogramBin(
    string Range,
    double Low,
    double High,
    double? LowMm,
    double? HighMm,
    int Count,
    int TotalFaces,
    double FractionOfBin);

internal sealed record WorstLayerPlaceMm(
    double XMm,
    double YMm,
    double ZMm,
    double ChordFraction,
    double SpanFraction,
    int Layers,
    string[] Regions,
    int FaceIndex);

internal sealed record LayerThresholdDeficit(
    int Threshold,
    int TotalWingFaces,
    int Count,
    double Fraction,
    IReadOnlyList<RegionDeficitSummary> ByRegion,
    IReadOnlyList<HistogramBin> ChordHistogram,
    IReadOnlyList<HistogramBin> SpanHistogram,
    IReadOnlyList<WorstLayerPlaceMm> WorstPlacesMm);

internal sealed record LayerDeficitReport(
    LayerThresholdDeficit Under20,
    LayerThresholdDeficit Under10);

internal sealed record RowEvaluation(
    string Id,
    string Word,
    string? Processor,
    string? Arch,
    string CasePath,
    bool MeshPresent,
    string? MeshPath,
    IReadOnlyDictionary<string, string>? MeshHashes,
    IReadOnlyDictionary<string, string>? DictionaryHashes,
    IReadOnlyDictionary<string, int?> ExitStatus,
    string? CapKilled,
    IReadOnlyDictionary<string, double?> WallSeconds,
    IReadOnlyDictionary<string, long?> PeakRssBytes,
    string? CheckMeshLogPath,
    object? CheckMesh,
    object? Layers,
    LayerDeficitReport? LayerDeficit,
    WingGeometryDeviation? Geometry,
    SurfaceDistanceSummary? SurfaceDistanceMm,
    MeshGateResult? Gate,
    string? Detail);

internal static class TrialJudge
{
    public static readonly HashSet<string> ValidRowWords = new(StringComparer.Ordinal)
    {
        "unmeshed", "unchecked", "ungated", "crashed", "unreadable", "unmeasured", "failed", "passed"
    };

    private static readonly string[] SnappyStepNames = ["blockMesh", "surfaceFeatureExtract", "snappyHexMesh", "checkMesh"];
    private static readonly string[] CfMeshStepNames = ["surfaceFeatureEdges", "cartesianMesh", "checkMesh"];
    private static readonly string[] GmshStepNames = ["gmsh", "gmshToFoam", "checkMesh"];
    private const string CfMeshTerminated = "Meshing process terminated!";
    private static readonly string[] PolyMeshFiles = ["points", "faces", "owner", "neighbour", "boundary"];

    private static string[] StepNamesForTrial(int trial) => trial switch
    {
        CasePreparer.CfMeshTrial => CfMeshStepNames,
        CasePreparer.GmshTrial => GmshStepNames,
        _ => SnappyStepNames
    };

    private static string TrialNameFor(int trial) => trial switch
    {
        CasePreparer.CfMeshTrial => "cfmesh",
        CasePreparer.GmshTrial => "gmsh",
        _ => trial.ToString(CultureInfo.InvariantCulture)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static (string TrialWord, IReadOnlyList<RowEvaluation> Rows) Judge(
        string repoRoot, string workDir, int? trial = null, string? rowFilter = null)
    {
        int resolvedTrial = trial ?? DetectTrial(workDir);
        string[] allRowIds = CasePreparer.RowIdsForTrial(resolvedTrial);
        string[] rowIds;
        if (rowFilter is not null)
        {
            if (!allRowIds.Contains(rowFilter, StringComparer.Ordinal))
                throw new ArgumentException($"Unknown row '{rowFilter}' for trial {resolvedTrial}; expected one of: {string.Join(", ", allRowIds)}.");
            rowIds = [rowFilter];
        }
        else
        {
            rowIds = allRowIds;
        }

        var blunt = BluntSurface.Build(repoRoot);
        var drawnTree = new TriangleBvh(blunt.WettedTrianglesMetres);

        // Sample points on the drawn blunt surface (triangle vertices + centroids) for drawn -> wall distance.
        var drawnSamples = SampleTriangles(blunt.WettedTrianglesMetres);
        var baseSamples = SampleTriangles(blunt.TrailingEdgeBaseTrianglesMetres);

        var rows = new List<RowEvaluation>(rowIds.Length);
        foreach (string id in rowIds)
        {
            string caseDir = Path.Combine(workDir, id);
            var eval = EvaluateRow(id, caseDir, resolvedTrial, blunt, drawnTree, drawnSamples, baseSamples);
            rows.Add(eval);

            if (Directory.Exists(caseDir))
            {
                string rowJson = JsonSerializer.Serialize(eval, JsonOptions);
                CasePreparer.EnsureNoNonFiniteJson(rowJson);
                File.WriteAllBytes(Path.Combine(caseDir, "row-eval.json"), Encoding.UTF8.GetBytes(rowJson + "\n"));
            }
        }

        var (trialWord, trialNote) = ComputeTrialOutcome(rows);

        var payload = new
        {
            schemaVersion = 1,
            trial = resolvedTrial,
            trialName = TrialNameFor(resolvedTrial),
            evaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion,
            rowFilter,
            trialWord,
            trialNote,
            rows
        };

        string json = JsonSerializer.Serialize(payload, JsonOptions);
        CasePreparer.EnsureNoNonFiniteJson(json);
        File.WriteAllBytes(Path.Combine(workDir, "rows.json"), Encoding.UTF8.GetBytes(json + "\n"));

        string table = BuildMarkdownTable(resolvedTrial, trialWord, trialNote, rows);
        File.WriteAllBytes(Path.Combine(workDir, "table.md"), Encoding.UTF8.GetBytes(table));

        Console.WriteLine(table);
        return (trialWord, rows);
    }

    public static (string TrialWord, string? TrialNote, IReadOnlyList<RowEvaluation> Rows) CombineRowVerdicts(
        string workDir, int trial = CasePreparer.CfMeshTrial)
    {
        string[] rowIds = CasePreparer.RowIdsForTrial(trial);
        var rows = new List<RowEvaluation>(rowIds.Length);

        string? expectedCommit = ReadTrimmedOrNull(Path.Combine(workDir, "commit.txt"));
        string? expectedPrepHashes = ReadTextOrNull(Path.Combine(workDir, "preparer-hashes.sha256"))?.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

        string? seenCommit = expectedCommit;
        string? seenPrepHashes = expectedPrepHashes;

        foreach (string id in rowIds)
        {
            string rowDir = Path.Combine(workDir, id);
            string rowCommit = ReadTrimmedOrNull(Path.Combine(rowDir, "commit.txt"))
                ?? throw new InvalidOperationException($"Split row artifact '{id}' is missing commit.txt.");
            string rowPrepHashes = ReadTextOrNull(Path.Combine(rowDir, "preparer-hashes.sha256"))?.Replace("\r\n", "\n", StringComparison.Ordinal).Trim()
                ?? throw new InvalidOperationException($"Split row artifact '{id}' is missing preparer-hashes.sha256.");

            if (seenCommit is null) seenCommit = rowCommit;
            else if (!string.Equals(seenCommit, rowCommit, StringComparison.Ordinal))
                throw new InvalidOperationException($"Commit mismatch in joint verdict: expected '{seenCommit}', row '{id}' has '{rowCommit}'.");

            if (seenPrepHashes is null) seenPrepHashes = rowPrepHashes;
            else if (!string.Equals(seenPrepHashes, rowPrepHashes, StringComparison.Ordinal))
                throw new InvalidOperationException($"Preparer hash mismatch in joint verdict: row '{id}' preparer-hashes.sha256 differs from peer/expected.");

            string evalPath = Path.Combine(rowDir, "row-eval.json");
            if (!File.Exists(evalPath))
                throw new InvalidOperationException($"Split row artifact '{id}' is missing row-eval.json.");

            var eval = JsonSerializer.Deserialize<RowEvaluation>(BluntSurface.ReadAllTextShared(evalPath), JsonOptions)
                ?? throw new InvalidOperationException($"Could not deserialize '{evalPath}'.");
            if (!string.Equals(eval.Id, id, StringComparison.Ordinal))
                throw new InvalidOperationException($"Row artifact '{evalPath}' has id '{eval.Id}', expected '{id}'.");
            if (!ValidRowWords.Contains(eval.Word))
                throw new InvalidOperationException($"Row artifact '{evalPath}' has illegal word '{eval.Word}'.");
            rows.Add(eval);
        }

        var (trialWord, trialNote) = ComputeTrialOutcome(rows);
        string prepHashesDigest = CasePreparer.Sha256Hex(Encoding.UTF8.GetBytes((seenPrepHashes ?? "") + "\n"));

        var payload = new
        {
            schemaVersion = 1,
            trial,
            trialName = TrialNameFor(trial),
            evaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion,
            commit = seenCommit,
            preparerHashesSha256 = prepHashesDigest,
            trialWord,
            trialNote,
            rows
        };

        string json = JsonSerializer.Serialize(payload, JsonOptions);
        CasePreparer.EnsureNoNonFiniteJson(json);
        File.WriteAllBytes(Path.Combine(workDir, "rows.json"), Encoding.UTF8.GetBytes(json + "\n"));

        string table = BuildMarkdownTable(trial, trialWord, trialNote, rows);
        File.WriteAllBytes(Path.Combine(workDir, "table.md"), Encoding.UTF8.GetBytes(table));

        Console.WriteLine(table);
        return (trialWord, trialNote, rows);
    }

    internal static (string TrialWord, string? TrialNote) ComputeTrialOutcome(IReadOnlyList<RowEvaluation> rows)
    {
        if (rows.Any(r => r.Word == "passed"))
        {
            var nonPass = rows.Where(r => r.Word != "passed").ToList();
            string? note = nonPass.Count == 0
                ? null
                : $"Trial word 'passed' reflects passing row(s) {string.Join(", ", rows.Where(r => r.Word == "passed").Select(r => r.Id))}; other row(s): {string.Join(", ", nonPass.Select(r => $"{r.Id}={r.Word}"))}.";
            return ("passed", note);
        }

        if (rows.Any(r => r.Word == "failed"))
        {
            var failedIds = rows.Where(r => r.Word == "failed").Select(r => r.Id).ToList();
            var otherRows = rows.Where(r => r.Word != "failed").ToList();
            string? note = otherRows.Count == 0
                ? null
                : $"Trial word 'failed' says only what the measured failed row(s) ({string.Join(", ", failedIds)}) show; non-judged row(s): {string.Join(", ", otherRows.Select(r => $"{r.Id} ({r.Word})"))}.";
            return ("failed", note);
        }

        string incompleteNote = $"No row produced a judged pass or failure ({string.Join(", ", rows.Select(r => $"{r.Id}={r.Word}"))}).";
        return ("incomplete", incompleteNote);
    }

    private static int DetectTrial(string workDir)
    {
        string metaPath = Path.Combine(workDir, "trial-meta.json");
        if (File.Exists(metaPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(BluntSurface.ReadAllTextShared(metaPath));
                if (doc.RootElement.TryGetProperty("trialName", out var nameProp))
                {
                    string? tn = nameProp.GetString();
                    if (string.Equals(tn, "cfmesh", StringComparison.OrdinalIgnoreCase)) return CasePreparer.CfMeshTrial;
                    if (string.Equals(tn, "gmsh", StringComparison.OrdinalIgnoreCase)) return CasePreparer.GmshTrial;
                }
                if (doc.RootElement.TryGetProperty("trial", out var tProp) && tProp.TryGetInt32(out int t) && t is 1 or 2 or CasePreparer.CfMeshTrial or CasePreparer.GmshTrial)
                    return t;
            }
            catch (JsonException)
            {
                // Fall back to directory presence if trial-meta.json is unreadable.
            }
        }
        if (Directory.Exists(Path.Combine(workDir, "G1")) && !Directory.Exists(Path.Combine(workDir, "C1")) && !Directory.Exists(Path.Combine(workDir, "S1")) && !Directory.Exists(Path.Combine(workDir, "T1")))
            return CasePreparer.GmshTrial;
        if (Directory.Exists(Path.Combine(workDir, "C1")) && !Directory.Exists(Path.Combine(workDir, "S1")) && !Directory.Exists(Path.Combine(workDir, "T1")))
            return CasePreparer.CfMeshTrial;
        return Directory.Exists(Path.Combine(workDir, "T1")) && !Directory.Exists(Path.Combine(workDir, "S1")) ? 2 : 1;
    }

    private static RowEvaluation EvaluateRow(
        string id,
        string caseDir,
        int trial,
        BluntSurfaceArtifact blunt,
        TriangleBvh drawnTree,
        Vec3D[] drawnSamples,
        Vec3D[] baseSamples)
    {
        bool isCfMesh = trial == CasePreparer.CfMeshTrial;
        bool isGmsh = trial == CasePreparer.GmshTrial;
        string[] stepNames = StepNamesForTrial(trial);
        string metaDir = Path.Combine(caseDir, "meta");
        string? processor = ReadTrimmedOrNull(Path.Combine(metaDir, "processor.txt"));
        string? arch = ReadTrimmedOrNull(Path.Combine(metaDir, "uname-m.txt"));

        var exits = new Dictionary<string, int?>(StringComparer.Ordinal);
        var walls = new Dictionary<string, double?>(StringComparer.Ordinal);
        var peakRss = new Dictionary<string, long?>(StringComparer.Ordinal);
        var caps = new Dictionary<string, string?>(StringComparer.Ordinal);

        double totalWall = 0.0;
        bool hasAnyWall = false;
        long? maxRss = null;

        foreach (string step in stepNames)
        {
            exits[step] = ReadIntOrNull(Path.Combine(metaDir, "exit." + step));
            double? w = ReadFiniteDoubleOrNull(Path.Combine(metaDir, "wall_s." + step));
            walls[step] = w;
            if (w is { } wv) { totalWall += wv; hasAnyWall = true; }

            string? timeText = ReadTextOrNull(Path.Combine(metaDir, "time." + step));
            long? rss = OpenFoamMeshLog.ParsePeakRssBytes(timeText);
            peakRss[step] = rss;
            if (rss is { } rv) maxRss = maxRss is { } cur ? Math.Max(cur, rv) : rv;

            caps[step] = ReadCapReason(Path.Combine(metaDir, "cap." + step));
        }
        walls["total"] = hasAnyWall && double.IsFinite(totalWall) ? totalWall : null;
        peakRss["max"] = maxRss;

        var dictHashes = ReadHashFile(Path.Combine(caseDir, "hashes.sha256"));
        var meshHashes = ReadHashFile(Path.Combine(metaDir, "mesh-hashes.sha256"));

        string polyDir = Path.Combine(caseDir, "constant", "polyMesh");
        bool meshWrittenFlag = ReadTrimmedOrNull(Path.Combine(metaDir, "mesh_written.txt")) == "1";
        bool polyExistsOnDisk = PolyMeshFiles.All(f => File.Exists(Path.Combine(polyDir, f)));
        bool meshPresent = meshWrittenFlag && polyExistsOnDisk;
        if (meshPresent && meshHashes is null)
            meshHashes = ComputePolyMeshHashes(polyDir);

        string checkLogPath = Path.Combine(caseDir, "log.checkMesh");
        string? checkLogRel = File.Exists(checkLogPath) ? $"{id}/log.checkMesh" : null;
        string? meshRel = meshPresent ? $"{id}/constant/polyMesh" : null;

        string? capBeforeMesh = isCfMesh
            ? caps["surfaceFeatureEdges"] ?? caps["cartesianMesh"]
            : isGmsh
                ? caps["gmsh"] ?? caps["gmshToFoam"] ?? ReadCapReason(Path.Combine(metaDir, "cap.fixPatches"))
                : caps["blockMesh"] ?? caps["surfaceFeatureExtract"] ?? caps["snappyHexMesh"];
        string? capCheckMesh = caps["checkMesh"];
        string? capBeforeGate = ReadCapReason(Path.Combine(metaDir, "cap.gate"));
        string? capKilled = capBeforeMesh ?? capCheckMesh ?? capBeforeGate;

        RowEvaluation Result(
            string word,
            object? checkMesh = null,
            object? layers = null,
            LayerDeficitReport? layerDeficit = null,
            WingGeometryDeviation? geometry = null,
            SurfaceDistanceSummary? surfaceDist = null,
            MeshGateResult? gate = null,
            string? detail = null)
        {
            if (!ValidRowWords.Contains(word))
                throw new InvalidOperationException($"Illegal row word '{word}'.");
            return new RowEvaluation(
                Id: id,
                Word: word,
                Processor: processor,
                Arch: arch,
                CasePath: id,
                MeshPresent: meshPresent,
                MeshPath: meshRel,
                MeshHashes: meshPresent ? meshHashes : null,
                DictionaryHashes: dictHashes,
                ExitStatus: exits,
                CapKilled: capKilled,
                WallSeconds: walls,
                PeakRssBytes: peakRss,
                CheckMeshLogPath: checkLogRel,
                CheckMesh: checkMesh,
                Layers: layers,
                LayerDeficit: layerDeficit,
                Geometry: geometry,
                SurfaceDistanceMm: surfaceDist,
                Gate: gate,
                Detail: detail);
        }

        // 1. Cap killed before a mesh exists.
        if (capBeforeMesh is not null && !meshPresent)
            return Result("unmeshed", detail: $"Cap ({capBeforeMesh}) ended run before {(isCfMesh ? "cartesianMesh" : isGmsh ? "gmsh/gmshToFoam" : "snappyHexMesh")} produced a mesh.");

        // 2. Process crash (or missing mesher exit metadata) in meshing steps.
        if (isCfMesh)
        {
            if (exits["surfaceFeatureEdges"] is null)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: "surfaceFeatureEdges exit metadata is missing; cannot verify meshing completed.");
            if (exits["surfaceFeatureEdges"] is { } sfeExit && sfeExit != 0)
                return Result("crashed", detail: $"surfaceFeatureEdges exited {sfeExit}.");
            if (exits["cartesianMesh"] is null)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: "cartesianMesh exit metadata is missing; cannot verify meshing completed.");
            if (exits["cartesianMesh"] is { } cmExit && cmExit != 0)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: $"cartesianMesh exited {cmExit}.");

            // exits["cartesianMesh"] == 0 here: cartesianMesh can stop early, write an intermediate mesh and still exit 0 (ICfdRunSubstrate.cs:255-258).
            string? cmLog = ReadTextOrNull(Path.Combine(caseDir, "log.cartesianMesh"));
            if (string.IsNullOrWhiteSpace(cmLog))
                return Result("crashed", detail: "cartesianMesh exited 0 with missing or empty log.cartesianMesh; cannot verify mesh completed.");
            if (cmLog.Contains(CfMeshTerminated, StringComparison.Ordinal))
                return Result("crashed", detail: $"cartesianMesh stopped early (\"{CfMeshTerminated}\") at exit 0 and wrote an intermediate mesh.");
            if (!meshPresent)
                return Result("unmeshed", detail: "No completed cartesianMesh polyMesh present.");
        }
        else if (isGmsh)
        {
            if (exits["gmsh"] is null)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: "gmsh exit metadata is missing; cannot verify meshing completed.");
            if (exits["gmsh"] is { } gmshExit && gmshExit != 0)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: $"gmsh exited {gmshExit}.");
            string? gmshLog = ReadTextOrNull(Path.Combine(caseDir, "log.gmsh"));
            if (string.IsNullOrWhiteSpace(gmshLog))
                return Result("crashed", detail: "gmsh exited 0 with missing or empty log.gmsh; cannot verify mesh completed.");
            if (exits["gmshToFoam"] is null)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: "gmshToFoam exit metadata is missing; cannot verify conversion completed.");
            if (exits["gmshToFoam"] is { } gtfExit && gtfExit != 0)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: $"gmshToFoam exited {gtfExit}.");
            if (ReadIntOrNull(Path.Combine(metaDir, "exit.fixPatches")) is { } fpExit && fpExit != 0)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: $"fix-gmsh-patches exited {fpExit}.");
            if (!meshPresent)
                return Result("unmeshed", detail: "No completed gmshToFoam polyMesh present.");
        }
        else
        {
            if (exits["blockMesh"] is { } bmExit && bmExit != 0)
                return Result("crashed", detail: $"blockMesh exited {bmExit}.");
            if (exits["surfaceFeatureExtract"] is { } sfeExit && sfeExit != 0)
                return Result("crashed", detail: $"surfaceFeatureExtract exited {sfeExit}.");
            if (exits["snappyHexMesh"] is { } shmExit && shmExit != 0)
                return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: $"snappyHexMesh exited {shmExit}.");
            if (!meshPresent)
                return Result("unmeshed", detail: "No completed snappyHexMesh polyMesh present.");
        }

        // 3. Cap killed after mesh exists and before checkMesh finishes.
        if (capCheckMesh is not null)
            return Result("unchecked", detail: $"Cap ({capCheckMesh}) ended checkMesh.");
        if (exits["checkMesh"] is null)
            return Result("unchecked", detail: "checkMesh did not run after meshing.");
        if (exits["checkMesh"] != 0)
            return Result("crashed", detail: $"checkMesh exited {exits["checkMesh"]}.");

        // 4. Cap killed after checkMesh and before the gate.
        if (capBeforeGate is not null)
            return Result("ungated", detail: $"Cap ({capBeforeGate}) ended run after checkMesh and before gate.");

        // 5. Read checkMesh log with the product's OpenFoamMeshLog.ParseCheckMesh.
        string? checkLogText = ReadTextOrNull(checkLogPath);
        if (string.IsNullOrWhiteSpace(checkLogText))
            return Result("unreadable", detail: "log.checkMesh is missing or empty.");

        CheckMeshSummary summary;
        try { summary = OpenFoamMeshLog.ParseCheckMesh(checkLogText); }
        catch (ContractError ex)
        {
            return Result("unreadable", detail: $"checkMesh log unreadable: {ex.Message}");
        }

        // 6. Read polyMesh with the product's PolyMeshProbe.Read.
        PolyMeshData? poly = ReadPolyMesh(polyDir);
        if (poly is null)
            return Result("unreadable", detail: "constant/polyMesh files could not be parsed by PolyMeshProbe.");

        // Always keep boundary.txt and checkMesh defect-set worst places in meta/ even if the mesh tarball is omitted.
        Directory.CreateDirectory(metaDir);
        File.WriteAllBytes(Path.Combine(metaDir, "boundary.txt"), Encoding.UTF8.GetBytes(poly.Boundary));
        WriteDefectSetWorstPlaces(polyDir, metaDir, poly);

        string? cellDetText = ReadTextOrNull(Path.Combine(caseDir, "0", "cellDeterminant"));
        WallLayerReport? layers = PolyMeshProbe.MeasureWallLayers(poly, cellDetText, "wing");
        LayerDeficitReport? layerDeficit = layers is not null ? ComputeLayerDeficit(poly, layers, "wing") : null;
        double? patchArea = OpenFoamMeshLog.PatchArea(poly, "wing");

        string stlPath = Path.Combine(caseDir, "constant", "triSurface", "wing.stl");
        WingStlGeometry? stlGeom = File.Exists(stlPath) ? CfMeshSurface.Geometry(BluntSurface.ReadAllBytesShared(stlPath)) : null;
        WingGeometryDeviation? geometry = stlGeom is not null && patchArea is { } area && summary.WingBounds is { } wb
            ? ComputeGeometryDeviation(stlGeom, area, wb)
            : null;

        SurfaceDistanceSummary? surfaceDist = ComputeSurfaceDistance(poly, drawnTree, drawnSamples, baseSamples);

        var checkSummaryObj = new
        {
            cells = summary.Cells,
            minCellVolume = Finite(summary.MinCellVolume),
            maxNonOrthogonalityDeg = Finite(summary.MaxNonOrthogonalityDeg),
            maxSkewness = Finite(summary.MaxSkewness),
            minCellDeterminant = Finite(summary.MinCellDeterminant),
            minFaceWeight = Finite(summary.MinFaceWeight),
            failedChecks = summary.FailedChecks,
            failedCheckNames = summary.FailedCheckNames ?? [],
            zeroAreaFaces = summary.ZeroAreaFaces,
            openCells = summary.OpenCells,
            invalidFaces = summary.InvalidFaces
        };

        object? layersObj = layers is null ? null : new
        {
            faces = layers.Faces,
            atLeast20Fraction = Finite(layers.AtLeast20Fraction),
            atLeast10Fraction = Finite(layers.AtLeast10Fraction),
            meanLayers = Finite(layers.MeanLayers),
            minLayers = layers.MinLayers,
            expansionRatioP95 = Finite(layers.ExpansionRatioP95),
            expansionRatioMax = Finite(layers.ExpansionRatioMax),
            firstLayerHeightMedianMeters = Finite(layers.FirstLayerHeightMedian),
            firstLayerHeightMaxMeters = Finite(layers.FirstLayerHeightMax),
            determinantSplitComputed = layers.DeterminantSplitComputed,
            minDeterminantLayer = Finite(layers.MinDeterminantLayer),
            minDeterminantCore = Finite(layers.MinDeterminantCore),
            layerFractionBelowDeterminantLimit = Finite(layers.LayerFractionBelowDeterminantLimit),
            coreFractionBelowDeterminantLimit = Finite(layers.CoreFractionBelowDeterminantLimit),
            regions = layers.Regions
        };

        // Build MeshMetrics identically to LocalCfdRunSubstrate.BuildMetrics (root chord = 0.120 m).
        double upstream = double.NaN, downstream = double.NaN;
        if (summary.WingBounds is { } wBox)
        {
            upstream = (wBox.MinX - summary.DomainBounds.MinX) / blunt.RootChordMeters;
            downstream = (summary.DomainBounds.MaxX - wBox.MaxX) / blunt.RootChordMeters;
        }

        var metrics = new MeshMetrics(
            MinCellVolume: summary.MinCellVolume,
            InvalidFaces: summary.InvalidFaces,
            ZeroAreaFaces: summary.ZeroAreaFaces,
            OpenCells: summary.OpenCells,
            FailedCheckMeshCount: summary.FailedChecks,
            MaxNonOrthogonalityDeg: summary.MaxNonOrthogonalityDeg,
            MaxInternalSkewness: summary.MaxSkewness,
            MaxBoundarySkewness: summary.MaxSkewness,
            MinCellDeterminantLayer: layers is { DeterminantSplitComputed: true } ? layers.MinDeterminantLayer : double.NaN,
            MinCellDeterminantCore: layers is { DeterminantSplitComputed: true } ? layers.MinDeterminantCore : double.NaN,
            MinStructuredDeterminant: null,
            MeanStructuredDeterminant: null,
            UpstreamChords: upstream,
            DownstreamChords: downstream,
            LayerExpansionRatio: layers?.ExpansionRatioP95 ?? double.NaN,
            LayerCoverage20PlusFraction: layers?.AtLeast20Fraction ?? double.NaN,
            LayerCoverage10PlusFraction: layers?.AtLeast10Fraction ?? double.NaN,
            RegionCoverage: layers?.Regions ?? [],
            YPlusMin: null,
            YPlusP95: null,
            YPlusMax: null,
            WallFunctionLayerPoints: null,
            MinFaceWeight: summary.MinFaceWeight,
            FailedCheckNames: summary.FailedCheckNames,
            DeterminantSplitComputed: layers?.DeterminantSplitComputed ?? false,
            Geometry: geometry);

        var gateOptions = new MeshGateOptions(
            WallTreatment: WallTreatmentKind.WallResolved,
            MeshKind: MeshKind.UnstructuredOpenFoam,
            FieldIsStationary: false);

        var gate = MeshGateEvaluator.EvaluateMeshGate(metrics, gateOptions);

        // Determine whether any required measure is missing (unmeasured, not a shown failure).
        var missingReasons = FindMissingMeasures(metrics, layers, geometry, surfaceDist);
        if (missingReasons.Count > 0)
        {
            return Result(
                "unmeasured",
                checkMesh: checkSummaryObj,
                layers: layersObj,
                layerDeficit: layerDeficit,
                geometry: geometry,
                surfaceDist: surfaceDist,
                gate: SanitizeGate(gate),
                detail: "Missing measure(s): " + string.Join("; ", missingReasons));
        }

        string word = gate.Passed ? "passed" : "failed";
        string detail = gate.Passed
            ? "All MeshGateEvaluator v5 checks passed (screen-only, y+ not required)."
            : string.Join("; ", gate.Failures.Select(f => $"{f.Measure}: {f.Message}"));

        return Result(word, checkSummaryObj, layersObj, layerDeficit, geometry, surfaceDist, SanitizeGate(gate), detail);
    }

    private static List<string> FindMissingMeasures(
        MeshMetrics m, WallLayerReport? layers, WingGeometryDeviation? geometry, SurfaceDistanceSummary? surfaceDist)
    {
        var missing = new List<string>();
        if (!double.IsFinite(m.MinCellVolume)) missing.Add("MinCellVolume");
        if (!double.IsFinite(m.MinFaceWeight)) missing.Add("MinFaceWeight");
        if (!double.IsFinite(m.MaxNonOrthogonalityDeg)) missing.Add("MaxNonOrthogonalityDeg");
        if (!double.IsFinite(m.MaxInternalSkewness)) missing.Add("MaxInternalSkewness");
        if (!double.IsFinite(m.MaxBoundarySkewness)) missing.Add("MaxBoundarySkewness");
        if (!double.IsFinite(m.UpstreamChords)) missing.Add("UpstreamChords");
        if (!double.IsFinite(m.DownstreamChords)) missing.Add("DownstreamChords");
        if (layers is null)
        {
            missing.Add("WallLayers (wing patch absent or unreadable)");
        }
        else
        {
            if (!double.IsFinite(m.LayerCoverage20PlusFraction)) missing.Add("LayerCoverage20PlusFraction");
            if (!double.IsFinite(m.LayerCoverage10PlusFraction)) missing.Add("LayerCoverage10PlusFraction");
            if (m.RegionCoverage.Count == 0) missing.Add("RegionCoverage");
            if (!layers.DeterminantSplitComputed) missing.Add("DeterminantSplit (0/cellDeterminant missing or mismatched)");
            // ExpansionRatioP95 is NaN only if no column grew >= 2 layers; if at least 10% grew >= 10 layers it must be finite.
            if (!double.IsFinite(m.LayerExpansionRatio) && layers.AtLeast10Fraction > 0.0)
                missing.Add("LayerExpansionRatio");
        }
        if (geometry is null || !double.IsFinite(geometry.AreaDeviationFraction) || !double.IsFinite(geometry.MaxAxisDeviationMeters))
            missing.Add("WingGeometryDeviation");
        if (surfaceDist is null || !double.IsFinite(surfaceDist.HausdorffMaxMm))
            missing.Add("SurfaceDistanceMm");
        return missing;
    }

    private static MeshGateResult SanitizeGate(MeshGateResult g) => g with
    {
        MaxNonOrthogonalityDeg = double.IsFinite(g.MaxNonOrthogonalityDeg) ? g.MaxNonOrthogonalityDeg : -1.0,
        MaxInternalSkewness = double.IsFinite(g.MaxInternalSkewness) ? g.MaxInternalSkewness : -1.0,
        MaxBoundarySkewness = double.IsFinite(g.MaxBoundarySkewness) ? g.MaxBoundarySkewness : -1.0,
        MinCellVolume = double.IsFinite(g.MinCellVolume) ? g.MinCellVolume : -1.0,
        Failures = [.. g.Failures.Select(f => f with
        {
            Observed = double.IsFinite(f.Observed) ? f.Observed : -1.0,
            Threshold = double.IsFinite(f.Threshold) ? f.Threshold : -1.0
        })]
    };

    private static WingGeometryDeviation? ComputeGeometryDeviation(
        WingStlGeometry stl, double patchArea,
        (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) box)
    {
        double[] gaps =
        [
            Math.Abs(box.MinX - stl.MinX), Math.Abs(box.MinY - stl.MinY), Math.Abs(box.MinZ - stl.MinZ),
            Math.Abs(box.MaxX - stl.MaxX), Math.Abs(box.MaxY - stl.MaxY), Math.Abs(box.MaxZ - stl.MaxZ)
        ];
        if (!double.IsFinite(patchArea) || !gaps.All(double.IsFinite) || stl.HalfWettedAreaSquareMeters <= 0)
            return null;
        return new WingGeometryDeviation(
            patchArea,
            stl.HalfWettedAreaSquareMeters,
            (patchArea - stl.HalfWettedAreaSquareMeters) / stl.HalfWettedAreaSquareMeters,
            gaps.Max());
    }

    private static SurfaceDistanceSummary? ComputeSurfaceDistance(
        PolyMeshData poly, TriangleBvh drawnTree, Vec3D[] drawnSamples, Vec3D[] baseSamples)
    {
        if (PolyMeshProbe.PatchRange(poly.Boundary, "wing") is not var (start, count) || count <= 0 || start + count > poly.Faces.Length)
            return null;

        var uniqueVerts = new HashSet<int>();
        var meshTris = new List<Tri3D>(count * 2);

        for (int f = start; f < start + count; f++)
        {
            int[] face = poly.Faces[f];
            if (face.Length < 3) continue;
            foreach (int vid in face) uniqueVerts.Add(vid);
            var v0 = ToVec(poly.Points[face[0]]);
            for (int k = 1; k < face.Length - 1; k++)
                meshTris.Add(new Tri3D(v0, ToVec(poly.Points[face[k]]), ToVec(poly.Points[face[k + 1]])));
        }
        if (uniqueVerts.Count == 0 || meshTris.Count == 0) return null;

        var meshTree = new TriangleBvh(meshTris);
        var vertIds = uniqueVerts.ToArray();

        var wallToDrawn = new double[vertIds.Length];
        Parallel.For(0, vertIds.Length, i => wallToDrawn[i] = drawnTree.Distance(ToVec(poly.Points[vertIds[i]])) * 1000.0);

        var drawnToWall = new double[drawnSamples.Length];
        Parallel.For(0, drawnSamples.Length, i => drawnToWall[i] = meshTree.Distance(drawnSamples[i]) * 1000.0);

        var baseToWall = new double[baseSamples.Length];
        Parallel.For(0, baseSamples.Length, i => baseToWall[i] = meshTree.Distance(baseSamples[i]) * 1000.0);

        Array.Sort(wallToDrawn);
        Array.Sort(drawnToWall);
        Array.Sort(baseToWall);

        double wMax = wallToDrawn[^1], wP95 = Percentile(wallToDrawn, 0.95);
        double dMax = drawnToWall[^1], dP95 = Percentile(drawnToWall, 0.95);
        double bMax = baseToWall.Length > 0 ? baseToWall[^1] : double.NaN;
        double hMax = Math.Max(wMax, dMax);

        if (!double.IsFinite(hMax) || !double.IsFinite(bMax)) return null;

        return new SurfaceDistanceSummary(hMax, wMax, wP95, dMax, dP95, bMax, vertIds.Length, count);

        static Vec3D ToVec((double X, double Y, double Z) p) => new(p.X, p.Y, p.Z);
    }

    private static Vec3D[] SampleTriangles(IReadOnlyList<Tri3D> tris)
    {
        var pts = new List<Vec3D>(tris.Count * 2);
        var seen = new HashSet<(long, long, long)>();
        static (long, long, long) Key(Vec3D p) => ((long)Math.Round(p.X * 1e7), (long)Math.Round(p.Y * 1e7), (long)Math.Round(p.Z * 1e7));

        foreach (var t in tris)
        {
            if (seen.Add(Key(t.A))) pts.Add(t.A);
            if (seen.Add(Key(t.B))) pts.Add(t.B);
            if (seen.Add(Key(t.C))) pts.Add(t.C);
            pts.Add((1.0 / 3.0) * (t.A + t.B + t.C));
        }
        return [.. pts];
    }

    private static double Percentile(double[] sorted, double q) =>
        sorted[Math.Clamp((int)Math.Ceiling(q * sorted.Length) - 1, 0, sorted.Length - 1)];

    private static LayerDeficitReport? ComputeLayerDeficit(PolyMeshData poly, WallLayerReport expected, string patch = "wing")
    {
        if (PolyMeshProbe.PatchRange(poly.Boundary, patch) is not var (start, count) || count <= 0 || start + count > poly.Faces.Length)
            return null;

        var (points, faces, owner, neighbour) = (poly.Points, poly.Faces, poly.Owner, poly.Neighbour);
        int nCells = 0;
        foreach (int c in owner) nCells = Math.Max(nCells, c + 1);
        foreach (int c in neighbour) nCells = Math.Max(nCells, c + 1);
        var cellStart = new int[nCells + 1];
        foreach (int c in owner) cellStart[c + 1]++;
        foreach (int c in neighbour) if (c >= 0) cellStart[c + 1]++;
        for (int i = 0; i < nCells; i++) cellStart[i + 1] += cellStart[i];
        var cellFaces = new int[cellStart[nCells]];
        var fill = (int[])cellStart.Clone();
        for (int f = 0; f < owner.Length; f++) cellFaces[fill[owner[f]]++] = f;
        for (int f = 0; f < neighbour.Length; f++) if (neighbour[f] >= 0) cellFaces[fill[neighbour[f]]++] = f;

        var centres = new (double X, double Y, double Z)[count];
        var areas = new double[count];
        var layers = new int[count];
        int atLeast20 = 0, atLeast10 = 0, minLayers = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            int wall = start + i;
            centres[i] = FaceCentroid(faces[wall], points);
            areas[i] = FaceArea(faces[wall], points);
            int l = CountColumnLayers(wall, faces, points, owner, neighbour, cellStart, cellFaces);
            layers[i] = l;
            if (l >= 20) atLeast20++;
            if (l >= 10) atLeast10++;
            if (l < minLayers) minLayers = l;
        }

        // Cross-check parity with PolyMeshProbe.MeasureWallLayers so diagnostics never drift from the gate.
        if (count != expected.Faces
            || minLayers != expected.MinLayers
            || Math.Abs(atLeast20 / (double)count - expected.AtLeast20Fraction) > 1e-12
            || Math.Abs(atLeast10 / (double)count - expected.AtLeast10Fraction) > 1e-12)
        {
            throw new InvalidOperationException(
                $"Layer deficit probe diverged from PolyMeshProbe (faces {count}/{expected.Faces}, min {minLayers}/{expected.MinLayers}).");
        }

        // Same spanwise strip chord/span normalization and region boundaries as PolyMeshProbe.Regions.
        const int spanStrips = 50;
        double minY = centres.Min(c => c.Y), maxY = centres.Max(c => c.Y);
        double span = maxY - minY;
        var stripMin = Enumerable.Repeat(double.PositiveInfinity, spanStrips).ToArray();
        var stripMax = Enumerable.Repeat(double.NegativeInfinity, spanStrips).ToArray();
        int Strip(double y) => span > 0 ? Math.Clamp((int)((y - minY) / span * spanStrips), 0, spanStrips - 1) : 0;
        foreach (var c in centres)
        {
            int s = Strip(c.Y);
            stripMin[s] = Math.Min(stripMin[s], c.X);
            stripMax[s] = Math.Max(stripMax[s], c.X);
        }

        var xi = new double[count];
        var eta = new double[count];
        var regionFlags = new byte[count]; // bit 0=LE, 1=TE, 2=tip, 3=root, 4=interior
        for (int i = 0; i < count; i++)
        {
            var c = centres[i];
            int s = Strip(c.Y);
            double chord = stripMax[s] - stripMin[s];
            xi[i] = chord > 0 ? Math.Clamp((c.X - stripMin[s]) / chord, 0.0, 1.0) : 0.5;
            eta[i] = span > 0 ? Math.Clamp((c.Y - minY) / span, 0.0, 1.0) : 0.0;
            byte flags = 0;
            if (xi[i] <= PolyMeshProbe.EdgeRegionFraction) flags |= 1;
            if (xi[i] >= 1.0 - PolyMeshProbe.EdgeRegionFraction) flags |= 2;
            if (c.Y >= maxY - PolyMeshProbe.EndRegionFraction * span) flags |= 4;
            if (c.Y <= minY + PolyMeshProbe.EndRegionFraction * span) flags |= 8;
            if (flags == 0) flags |= 16;
            regionFlags[i] = flags;
        }

        return new LayerDeficitReport(
            Under20: BuildThresholdDeficit(20, start, centres, areas, layers, xi, eta, regionFlags, minY, span),
            Under10: BuildThresholdDeficit(10, start, centres, areas, layers, xi, eta, regionFlags, minY, span));
    }

    private static LayerThresholdDeficit BuildThresholdDeficit(
        int threshold,
        int patchStartFace,
        (double X, double Y, double Z)[] centres,
        double[] areas,
        int[] layers,
        double[] xi,
        double[] eta,
        byte[] regionFlags,
        double minY,
        double span)
    {
        const int binCount = 10;
        int total = layers.Length;
        var deficitIndices = new List<int>();
        var chordTotal = new int[binCount];
        var chordDeficit = new int[binCount];
        var spanTotal = new int[binCount];
        var spanDeficit = new int[binCount];

        string[] regionNames = ["leading-edge", "trailing-edge", "tip", "root", "interior"];
        byte[] regionBits = [1, 2, 4, 8, 16];
        var regionTotal = new int[regionNames.Length];
        var regionDeficit = new int[regionNames.Length];
        var regionMin = Enumerable.Repeat(int.MaxValue, regionNames.Length).ToArray();

        for (int i = 0; i < total; i++)
        {
            int cb = Math.Clamp((int)(xi[i] * binCount), 0, binCount - 1);
            int sb = Math.Clamp((int)(eta[i] * binCount), 0, binCount - 1);
            chordTotal[cb]++;
            spanTotal[sb]++;

            bool below = layers[i] < threshold;
            if (below)
            {
                deficitIndices.Add(i);
                chordDeficit[cb]++;
                spanDeficit[sb]++;
            }

            byte rf = regionFlags[i];
            for (int r = 0; r < regionNames.Length; r++)
            {
                if ((rf & regionBits[r]) == 0) continue;
                regionTotal[r]++;
                if (below)
                {
                    regionDeficit[r]++;
                    if (layers[i] < regionMin[r]) regionMin[r] = layers[i];
                }
            }
        }

        int deficitCount = deficitIndices.Count;
        var byRegion = new RegionDeficitSummary[regionNames.Length];
        for (int r = 0; r < regionNames.Length; r++)
        {
            byRegion[r] = new RegionDeficitSummary(
                Region: regionNames[r],
                RegionFaces: regionTotal[r],
                Count: regionDeficit[r],
                FractionOfRegion: regionTotal[r] > 0 ? regionDeficit[r] / (double)regionTotal[r] : 0.0,
                FractionOfDeficit: deficitCount > 0 ? regionDeficit[r] / (double)deficitCount : 0.0,
                MinLayers: regionDeficit[r] > 0 ? regionMin[r] : null);
        }

        var chordHist = new HistogramBin[binCount];
        var spanHist = new HistogramBin[binCount];
        for (int b = 0; b < binCount; b++)
        {
            double lo = b / (double)binCount;
            double hi = (b + 1) / (double)binCount;
            chordHist[b] = new HistogramBin(
                Range: $"{b * 10}-{(b + 1) * 10}%",
                Low: lo,
                High: hi,
                LowMm: null,
                HighMm: null,
                Count: chordDeficit[b],
                TotalFaces: chordTotal[b],
                FractionOfBin: chordTotal[b] > 0 ? chordDeficit[b] / (double)chordTotal[b] : 0.0);

            double loMm = (minY + lo * span) * 1000.0;
            double hiMm = (minY + hi * span) * 1000.0;
            spanHist[b] = new HistogramBin(
                Range: string.Create(CultureInfo.InvariantCulture, $"{loMm:0.0}-{hiMm:0.0} mm"),
                Low: lo,
                High: hi,
                LowMm: loMm,
                HighMm: hiMm,
                Count: spanDeficit[b],
                TotalFaces: spanTotal[b],
                FractionOfBin: spanTotal[b] > 0 ? spanDeficit[b] / (double)spanTotal[b] : 0.0);
        }

        var worst = PickTenWorstPlaces(deficitIndices, patchStartFace, centres, areas, layers, xi, eta, regionFlags);

        return new LayerThresholdDeficit(
            Threshold: threshold,
            TotalWingFaces: total,
            Count: deficitCount,
            Fraction: total > 0 ? deficitCount / (double)total : 0.0,
            ByRegion: byRegion,
            ChordHistogram: chordHist,
            SpanHistogram: spanHist,
            WorstPlacesMm: worst);
    }

    private static WorstLayerPlaceMm[] PickTenWorstPlaces(
        List<int> deficitIndices,
        int patchStartFace,
        (double X, double Y, double Z)[] centres,
        double[] areas,
        int[] layers,
        double[] xi,
        double[] eta,
        byte[] regionFlags)
    {
        const int maxWorst = 10;
        if (deficitIndices.Count == 0) return [];

        // Group strictly by ascending layer count so worse (fewer-layer) faces always precede higher-layer faces.
        // Within a tied layer bucket larger than the remaining slots, use deterministic farthest-point sampling
        // so the ten reported places span the full failure footprint instead of ten adjacent faces.
        var byLayer = new SortedDictionary<int, List<int>>();
        foreach (int idx in deficitIndices)
        {
            if (!byLayer.TryGetValue(layers[idx], out var bucket))
            {
                bucket = [];
                byLayer[layers[idx]] = bucket;
            }
            bucket.Add(idx);
        }

        var selected = new List<int>(Math.Min(maxWorst, deficitIndices.Count));
        foreach (var (_, bucket) in byLayer)
        {
            int need = maxWorst - selected.Count;
            if (need <= 0) break;

            if (bucket.Count <= need)
            {
                bucket.Sort((a, b) => CompareCoord(centres[a], centres[b], a, b));
                selected.AddRange(bucket);
                continue;
            }

            var chosen = new bool[bucket.Count];
            var minDistSq = new double[bucket.Count];
            if (selected.Count == 0)
            {
                int firstK = 0;
                for (int k = 1; k < bucket.Count; k++)
                {
                    int cur = bucket[k], best = bucket[firstK];
                    if (areas[cur] > areas[best] || (areas[cur] == areas[best] && CompareCoord(centres[cur], centres[best], cur, best) < 0))
                        firstK = k;
                }
                chosen[firstK] = true;
                selected.Add(bucket[firstK]);
                var p0 = centres[bucket[firstK]];
                for (int k = 0; k < bucket.Count; k++)
                    minDistSq[k] = chosen[k] ? -1.0 : DistSq(centres[bucket[k]], p0);
            }
            else
            {
                for (int k = 0; k < bucket.Count; k++)
                {
                    double bestD = double.PositiveInfinity;
                    var pk = centres[bucket[k]];
                    foreach (int s in selected)
                    {
                        double d = DistSq(pk, centres[s]);
                        if (d < bestD) bestD = d;
                    }
                    minDistSq[k] = bestD;
                }
            }

            while (selected.Count < maxWorst)
            {
                int pickK = -1;
                double bestD = -1.0;
                for (int k = 0; k < bucket.Count; k++)
                {
                    if (chosen[k]) continue;
                    double d = minDistSq[k];
                    if (pickK < 0
                        || d > bestD
                        || (d == bestD && areas[bucket[k]] > areas[bucket[pickK]])
                        || (d == bestD && areas[bucket[k]] == areas[bucket[pickK]]
                            && CompareCoord(centres[bucket[k]], centres[bucket[pickK]], bucket[k], bucket[pickK]) < 0))
                    {
                        pickK = k;
                        bestD = d;
                    }
                }
                if (pickK < 0) break;
                chosen[pickK] = true;
                selected.Add(bucket[pickK]);
                var pNew = centres[bucket[pickK]];
                for (int k = 0; k < bucket.Count; k++)
                {
                    if (chosen[k]) continue;
                    double d = DistSq(centres[bucket[k]], pNew);
                    if (d < minDistSq[k]) minDistSq[k] = d;
                }
            }
        }

        selected.Sort((a, b) =>
        {
            int cmp = layers[a].CompareTo(layers[b]);
            return cmp != 0 ? cmp : CompareCoord(centres[a], centres[b], a, b);
        });

        var result = new WorstLayerPlaceMm[selected.Count];
        for (int i = 0; i < selected.Count; i++)
        {
            int idx = selected[i];
            var c = centres[idx];
            result[i] = new WorstLayerPlaceMm(
                XMm: c.X * 1000.0,
                YMm: c.Y * 1000.0,
                ZMm: c.Z * 1000.0,
                ChordFraction: xi[idx],
                SpanFraction: eta[idx],
                Layers: layers[idx],
                Regions: DecodeRegions(regionFlags[idx]),
                FaceIndex: patchStartFace + idx);
        }
        return result;

        static double DistSq((double X, double Y, double Z) a, (double X, double Y, double Z) b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return dx * dx + dy * dy + dz * dz;
        }

        static int CompareCoord((double X, double Y, double Z) a, (double X, double Y, double Z) b, int ia, int ib)
        {
            int c = a.Y.CompareTo(b.Y);
            if (c != 0) return c;
            c = a.X.CompareTo(b.X);
            if (c != 0) return c;
            c = a.Z.CompareTo(b.Z);
            return c != 0 ? c : ia.CompareTo(ib);
        }

        static string[] DecodeRegions(byte flags)
        {
            var list = new List<string>(4);
            if ((flags & 1) != 0) list.Add("leading-edge");
            if ((flags & 2) != 0) list.Add("trailing-edge");
            if ((flags & 4) != 0) list.Add("tip");
            if ((flags & 8) != 0) list.Add("root");
            if ((flags & 16) != 0) list.Add("interior");
            return [.. list];
        }
    }

    private static int CountColumnLayers(
        int wall,
        int[][] faces,
        (double X, double Y, double Z)[] points,
        int[] owner,
        int[] neighbour,
        int[] cellStart,
        int[] cellFaces)
    {
        const int maxColumnCells = 400;
        int count = 0;
        int current = wall;
        int cell = owner[wall];
        for (int step = 0; step < maxColumnCells; step++)
        {
            int[] cap = faces[current];
            int n = cap.Length;
            int from = cellStart[cell], to = cellStart[cell + 1];
            if (to - from != n + 2) break;
            int opposite = -1;
            bool prism = true;
            for (int k = from; k < to; k++)
            {
                int f = cellFaces[k];
                if (f == current) continue;
                if (faces[f].Length == n && FacesDisjoint(faces[f], cap))
                {
                    if (opposite >= 0) { prism = false; break; }
                    opposite = f;
                }
                else if (faces[f].Length != 4)
                {
                    prism = false;
                    break;
                }
            }
            if (!prism || opposite < 0) break;
            var a = FaceCentroid(cap, points);
            var b = FaceCentroid(faces[opposite], points);
            double h = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y) + (b.Z - a.Z) * (b.Z - a.Z));
            double size = Math.Sqrt(FaceArea(cap, points));
            if (!(h < PolyMeshProbe.LayerAspectLimit * size)) break;
            count++;
            if (opposite >= neighbour.Length || neighbour[opposite] < 0) break;
            cell = owner[opposite] == cell ? neighbour[opposite] : owner[opposite];
            current = opposite;
        }
        return count;
    }

    private static bool FacesDisjoint(int[] a, int[] b)
    {
        foreach (int x in a) foreach (int y in b) if (x == y) return false;
        return true;
    }

    private static (double X, double Y, double Z) FaceCentroid(int[] face, (double X, double Y, double Z)[] points)
    {
        double x = 0, y = 0, z = 0;
        foreach (int v in face) { x += points[v].X; y += points[v].Y; z += points[v].Z; }
        return (x / face.Length, y / face.Length, z / face.Length);
    }

    private static double FaceArea(int[] face, (double X, double Y, double Z)[] points)
    {
        var c = FaceCentroid(face, points);
        double ax = 0, ay = 0, az = 0;
        for (int k = 0; k < face.Length; k++)
        {
            var p = points[face[k]];
            var q = points[face[(k + 1) % face.Length]];
            double ux = p.X - c.X, uy = p.Y - c.Y, uz = p.Z - c.Z;
            double wx = q.X - c.X, wy = q.Y - c.Y, wz = q.Z - c.Z;
            ax += uy * wz - uz * wy; ay += uz * wx - ux * wz; az += ux * wy - uy * wx;
        }
        return 0.5 * Math.Sqrt(ax * ax + ay * ay + az * az);
    }

    private static string BuildMarkdownTable(int trial, string trialWord, string? trialNote, IReadOnlyList<RowEvaluation> rows)
    {
        var sb = new StringBuilder();
        string heading = trial switch
        {
            CasePreparer.CfMeshTrial => $"# W9 M4 cfMesh Trial Results — `{trialWord}`\n\n",
            CasePreparer.GmshTrial => $"# W9 M4 Gmsh Trial Results — `{trialWord}`\n\n",
            _ => $"# W9 M4 Trial {trial} Results — `{trialWord}`\n\n"
        };
        sb.Append(heading);
        if (!string.IsNullOrWhiteSpace(trialNote))
            sb.Append(trialNote).Append("\n\n");
        sb.Append("| Row | Word | Cells | MaxNonOrtho | MaxSkew | MinFaceWt | Cov20+ | Cov10+ | ExpP95 | AreaDev% | DistMax(mm) | BaseDist(mm) | Wall(s) | PeakRSS(GB) | CPU / Arch |\n");
        sb.Append("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|\n");
        foreach (var r in rows)
        {
            string cells = GetProp(r.CheckMesh, "cells") ?? "-";
            string no = Fmt(GetDouble(r.CheckMesh, "maxNonOrthogonalityDeg"), "0.0");
            string sk = Fmt(GetDouble(r.CheckMesh, "maxSkewness"), "0.00");
            string fw = Fmt(GetDouble(r.CheckMesh, "minFaceWeight"), "0.000");
            string c20 = FmtPct(GetDouble(r.Layers, "atLeast20Fraction"));
            string c10 = FmtPct(GetDouble(r.Layers, "atLeast10Fraction"));
            string ep = Fmt(GetDouble(r.Layers, "expansionRatioP95"), "0.000");
            string ad = r.Geometry is { } g ? (g.AreaDeviationFraction * 100.0).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : "-";
            string dm = r.SurfaceDistanceMm is { } d ? d.HausdorffMaxMm.ToString("0.000", CultureInfo.InvariantCulture) : "-";
            string bm = r.SurfaceDistanceMm is { } db ? db.TrailingEdgeBaseMaxMm.ToString("0.000", CultureInfo.InvariantCulture) : "-";
            string ws = r.WallSeconds.GetValueOrDefault("total") is { } wt ? wt.ToString("0.0", CultureInfo.InvariantCulture) : "-";
            string rss = r.PeakRssBytes.GetValueOrDefault("max") is { } rb ? (rb / 1e9).ToString("0.00", CultureInfo.InvariantCulture) : "-";
            string cpu = $"{r.Processor ?? "-"} / {r.Arch ?? "-"}";
            sb.Append($"| {r.Id} | {r.Word} | {cells} | {no} | {sk} | {fw} | {c20} | {c10} | {ep} | {ad} | {dm} | {bm} | {ws} | {rss} | {cpu} |\n");
        }

        foreach (var r in rows)
        {
            if (r.LayerDeficit is not { } def) continue;
            sb.Append($"\n## Layer deficit — {r.Id}\n");
            AppendThresholdMarkdown(sb, def.Under20);
            AppendThresholdMarkdown(sb, def.Under10);
        }

        return sb.ToString();

        static void AppendThresholdMarkdown(StringBuilder sb, LayerThresholdDeficit d)
        {
            sb.Append(string.Create(CultureInfo.InvariantCulture,
                $"\n### Under {d.Threshold} layers: {d.Count} / {d.TotalWingFaces} ({d.Fraction * 100.0:0.00}%)\n\n"));
            sb.Append("| Region | Deficit | Region faces | % of region | % of deficit | Min layers |\n");
            sb.Append("|---|---:|---:|---:|---:|---:|\n");
            foreach (var reg in d.ByRegion)
            {
                string minStr = reg.MinLayers is { } ml ? ml.ToString(CultureInfo.InvariantCulture) : "-";
                sb.Append(string.Create(CultureInfo.InvariantCulture,
                    $"| {reg.Region} | {reg.Count} | {reg.RegionFaces} | {reg.FractionOfRegion * 100.0:0.0}% | {reg.FractionOfDeficit * 100.0:0.0}% | {minStr} |\n"));
            }

            sb.Append("\nChord histogram (10 bins, LE -> TE): ");
            sb.Append(string.Join(", ", d.ChordHistogram.Select(b =>
                string.Create(CultureInfo.InvariantCulture, $"{b.Range}: {b.Count}/{b.TotalFaces}"))));
            sb.Append('\n');

            sb.Append("Span histogram (10 bins, root -> tip): ");
            sb.Append(string.Join(", ", d.SpanHistogram.Select(b =>
                string.Create(CultureInfo.InvariantCulture, $"{b.Range}: {b.Count}/{b.TotalFaces}"))));
            sb.Append('\n');

            if (d.WorstPlacesMm.Count > 0)
            {
                sb.Append("\nTen worst places (mm):\n\n");
                sb.Append("| # | Layers | X (mm) | Y (mm) | Z (mm) | Chord% | Span% | Regions |\n");
                sb.Append("|---:|---:|---:|---:|---:|---:|---:|---|\n");
                for (int i = 0; i < d.WorstPlacesMm.Count; i++)
                {
                    var p = d.WorstPlacesMm[i];
                    sb.Append(string.Create(CultureInfo.InvariantCulture,
                        $"| {i + 1} | {p.Layers} | {p.XMm:0.00} | {p.YMm:0.00} | {p.ZMm:0.00} | {p.ChordFraction * 100.0:0.0}% | {p.SpanFraction * 100.0:0.0}% | {string.Join(", ", p.Regions)} |\n"));
                }
            }
        }

        static string? GetProp(object? obj, string name)
        {
            if (obj is JsonElement je && je.ValueKind == JsonValueKind.Object && je.TryGetProperty(name, out var prop))
                return prop.ValueKind == JsonValueKind.Null ? null : prop.ToString();
            return obj?.GetType().GetProperty(name)?.GetValue(obj)?.ToString();
        }
        static double? GetDouble(object? obj, string name)
        {
            if (obj is JsonElement je && je.ValueKind == JsonValueKind.Object && je.TryGetProperty(name, out var prop))
                return prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out double d) ? d : null;
            return obj?.GetType().GetProperty(name)?.GetValue(obj) as double?;
        }
        static string Fmt(double? v, string fmt) => v is { } x && double.IsFinite(x) ? x.ToString(fmt, CultureInfo.InvariantCulture) : "-";
        static string FmtPct(double? v) => v is { } x && double.IsFinite(x) ? x.ToString("0.0%", CultureInfo.InvariantCulture) : "-";
    }

    private static void WriteDefectSetWorstPlaces(string polyDir, string metaDir, PolyMeshData poly)
    {
        string setsDir = Path.Combine(polyDir, "sets");
        string[] setNames = ["wrongOrientedFaces", "skewFaces", "lowWeightFaces", "nonOrthoFaces", "invalidFaces"];
        var parsedPatches = TryParseBoundaryPatches(poly.Boundary);
        int nInternal = parsedPatches.Count > 0 ? parsedPatches.Min(p => p.StartFace) : poly.Neighbour.Length;

        var reportEntries = new List<object>();
        var txt = new StringBuilder();
        txt.Append("=== checkMesh defect-set worst places (mm) ===\n");

        foreach (string name in setNames)
        {
            string setPath = Path.Combine(setsDir, name);
            if (!File.Exists(setPath)) continue;
            var ids = ReadFoamIntSet(BluntSurface.ReadAllTextShared(setPath));
            if (ids.Count == 0) continue;

            var byPatch = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var byRegion = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var samples = new List<(double YMm, double XMm, double ZMm, double ChordPct, double SpanPct, string Patch, string Region, int FaceId)>(ids.Count);
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;

            foreach (int fi in ids)
            {
                if (fi < 0 || fi >= poly.Faces.Length) continue;
                var c = FaceCentroid(poly.Faces[fi], poly.Points);
                double xmm = c.X * 1000.0, ymm = c.Y * 1000.0, zmm = c.Z * 1000.0;
                minX = Math.Min(minX, xmm); maxX = Math.Max(maxX, xmm);
                minY = Math.Min(minY, ymm); maxY = Math.Max(maxY, ymm);
                minZ = Math.Min(minZ, zmm); maxZ = Math.Max(maxZ, zmm);

                string patch = PatchOfFace(fi, nInternal, parsedPatches);
                byPatch[patch] = byPatch.GetValueOrDefault(patch) + 1;

                var (chordPct, spanPct, region) = ClassifyBaseWingMm(xmm, ymm);
                byRegion[region] = byRegion.GetValueOrDefault(region) + 1;
                samples.Add((ymm, xmm, zmm, chordPct, spanPct, patch, region, fi));
            }

            if (samples.Count == 0) continue;
            samples.Sort((a, b) =>
            {
                int cmp = a.YMm.CompareTo(b.YMm);
                if (cmp != 0) return cmp;
                cmp = a.XMm.CompareTo(b.XMm);
                return cmp != 0 ? cmp : a.FaceId.CompareTo(b.FaceId);
            });

            int step = Math.Max(1, samples.Count / 10);
            var picked = new List<(double YMm, double XMm, double ZMm, double ChordPct, double SpanPct, string Patch, string Region, int FaceId)>(10);
            for (int i = 0; i < samples.Count && picked.Count < 10; i += step)
                picked.Add(samples[i]);

            reportEntries.Add(new
            {
                set = name,
                count = samples.Count,
                byPatch,
                byRegion,
                boundsMm = new { minX, maxX, minY, maxY, minZ, maxZ },
                samples = picked.Select(s => new
                {
                    faceIndex = s.FaceId,
                    xMm = s.XMm,
                    yMm = s.YMm,
                    zMm = s.ZMm,
                    chordPercent = s.ChordPct,
                    spanPercent = s.SpanPct,
                    patch = s.Patch,
                    region = s.Region
                }).ToArray()
            });

            txt.Append(string.Create(CultureInfo.InvariantCulture,
                $"\n{name}: {samples.Count} faces\n" +
                $"  byPatch: {string.Join(", ", byPatch.Select(kv => $"{kv.Key}={kv.Value}"))}\n" +
                $"  byRegion: {string.Join(", ", byRegion.Select(kv => $"{kv.Key}={kv.Value}"))}\n" +
                $"  bounds (mm): X=[{minX:0.00}, {maxX:0.00}], Y=[{minY:0.00}, {maxY:0.00}], Z=[{minZ:0.00}, {maxZ:0.00}]\n"));
            foreach (var s in picked)
            {
                txt.Append(string.Create(CultureInfo.InvariantCulture,
                    $"    face {s.FaceId}: X={s.XMm:0.00} Y={s.YMm:0.00} Z={s.ZMm:0.00} mm | chord={s.ChordPct:0.1}% span={s.SpanPct:0.1}% | {s.Patch} | {s.Region}\n"));
            }
        }

        if (reportEntries.Count == 0)
            txt.Append("No non-empty checkMesh defect sets found under constant/polyMesh/sets.\n");

        string json = JsonSerializer.Serialize(new { schemaVersion = 1, sets = reportEntries }, JsonOptions);
        CasePreparer.EnsureNoNonFiniteJson(json);
        File.WriteAllBytes(Path.Combine(metaDir, "worst-places.json"), Encoding.UTF8.GetBytes(json + "\n"));
        File.WriteAllBytes(Path.Combine(metaDir, "worst-places.txt"), Encoding.UTF8.GetBytes(txt.ToString()));

        static IReadOnlyList<OpenFoamBoundaryPatch> TryParseBoundaryPatches(string boundary)
        {
            try { return GmshPreparer.ParseOpenFoamBoundary(boundary, "boundary"); }
            catch { return []; }
        }

        static string PatchOfFace(int fi, int nInt, IReadOnlyList<OpenFoamBoundaryPatch> patches)
        {
            if (fi < nInt) return "internal";
            foreach (var p in patches)
                if (fi >= p.StartFace && fi < p.StartFace + p.NFaces) return p.Name;
            return "unknown";
        }

        static (double ChordPct, double SpanPct, string Region) ClassifyBaseWingMm(double xmm, double ymm)
        {
            double e = Math.Clamp(ymm / BluntSurface.HalfSpanMm, 0.0, 1.0);
            double share = Math.Max(0.0, (e - 0.1) / 0.9);
            double xLe = 40.0 * share;
            double xTe = 120.0 + (40.0 + 72.0 - 120.0) * share;
            double xi = (xmm - xLe) / Math.Max(1e-6, xTe - xLe);
            double eta = ymm / BluntSurface.HalfSpanMm;
            var regs = new List<string>(4);
            if (xi <= 0.05) regs.Add("LE");
            if (xi >= 0.95) regs.Add("TE");
            if (eta >= 0.95) regs.Add("tip");
            if (eta <= 0.05) regs.Add("root");
            if (regs.Count == 0) regs.Add("interior");
            return (xi * 100.0, eta * 100.0, string.Join("+", regs));
        }

        static List<int> ReadFoamIntSet(string text)
        {
            var res = new List<int>();
            int i = 0, n = text.Length;
            // Skip comments and FoamFile { ... } header, then read N ( id0 id1 ... ).
            bool inParen = false;
            int braceDepth = 0;
            while (i < n)
            {
                char c = text[i];
                if (c == '/' && i + 1 < n && text[i + 1] == '/') { i += 2; while (i < n && text[i] != '\n') i++; continue; }
                if (c == '/' && i + 1 < n && text[i + 1] == '*') { i += 2; while (i + 1 < n && !(text[i] == '*' && text[i + 1] == '/')) i++; i = Math.Min(n, i + 2); continue; }
                if (!inParen)
                {
                    if (c == '{') braceDepth++;
                    else if (c == '}' && braceDepth > 0) braceDepth--;
                    else if (c == '(' && braceDepth == 0) inParen = true;
                    i++;
                    continue;
                }
                if (c == ')') break;
                if (char.IsDigit(c))
                {
                    int st = i;
                    while (i < n && char.IsDigit(text[i])) i++;
                    if (int.TryParse(text.AsSpan(st, i - st), NumberStyles.None, CultureInfo.InvariantCulture, out int v))
                        res.Add(v);
                    continue;
                }
                i++;
            }
            return res;
        }
    }

    private static PolyMeshData? ReadPolyMesh(string polyDir)
    {
        if (PolyMeshFiles.Any(f => !File.Exists(Path.Combine(polyDir, f)))) return null;
        StreamReader Open(string name) => new(new FileStream(Path.Combine(polyDir, name), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 1 << 16), Encoding.UTF8);
        using var points = Open("points");
        using var faces = Open("faces");
        using var owner = Open("owner");
        using var neighbour = Open("neighbour");
        using var boundary = Open("boundary");
        return PolyMeshProbe.Read(points, faces, owner, neighbour, boundary.ReadToEnd());
    }

    private static SortedDictionary<string, string> ComputePolyMeshHashes(string polyDir)
    {
        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in PolyMeshFiles)
            map["constant/polyMesh/" + name] = CasePreparer.Sha256Hex(BluntSurface.ReadAllBytesShared(Path.Combine(polyDir, name)));
        return map;
    }

    private static SortedDictionary<string, string>? ReadHashFile(string path)
    {
        string? text = ReadTextOrNull(path);
        if (string.IsNullOrWhiteSpace(text)) return null;
        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            int sp = line.IndexOf(' ');
            if (sp <= 0) continue;
            string hash = line[..sp].Trim();
            string file = line[sp..].Trim();
            if (hash.Length > 0 && file.Length > 0) map[file] = hash;
        }
        return map.Count > 0 ? map : null;
    }

    private static string? ReadTextOrNull(string path) => File.Exists(path) ? BluntSurface.ReadAllTextShared(path) : null;
    private static string? ReadTrimmedOrNull(string path) => ReadTextOrNull(path)?.Trim() is { Length: > 0 } s ? s : null;
    private static string? ReadCapReason(string path) => ReadTrimmedOrNull(path) is { } s && !string.Equals(s, "none", StringComparison.OrdinalIgnoreCase) ? s : null;
    private static int? ReadIntOrNull(string path) => int.TryParse(ReadTrimmedOrNull(path), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : null;
    private static double? ReadFiniteDoubleOrNull(string path) => double.TryParse(ReadTrimmedOrNull(path), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
    private static double? Finite(double v) => double.IsFinite(v) ? v : null;

    /// <summary>
    /// Self-test: plants one bad mesh (failed), one unreadable log (unreadable), one cap-killed before mesh (unmeshed),
    /// one cap-killed before checkMesh (unchecked), and one missing-measure mesh (unmeasured), proving every red word.
    /// </summary>
    public static void SelfTest(string repoRoot)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "w9-m4-judge-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            // Case A: S1 = planted bad mesh (failed), S2 = planted unreadable log (unreadable), S3 = cap-killed before mesh (unmeshed).
            string runA = Path.Combine(tempRoot, "runA");
            CasePreparer.Run(repoRoot, runA);

            // Prepare Trial 2 (row T1 alone) while runA/S2 is still clean and verify the S2-vs-T1 diff guard.
            string runC = Path.Combine(tempRoot, "runC");
            CasePreparer.Run(repoRoot, runC, trial: 2);
            if (!Directory.Exists(Path.Combine(runC, "T1")) || Directory.Exists(Path.Combine(runC, "S1")))
                throw new InvalidOperationException("Trial 2 prepare must emit T1 alone.");
            VerifyS2T1DiffGuardRejectsDrift(runA, runC);

            PlantSingleHexMesh(Path.Combine(runA, "S1"), includeCellDeterminant: true, validCheckMeshLog: true, includeFaceWeight: true);
            PlantSingleHexMesh(Path.Combine(runA, "S2"), includeCellDeterminant: true, validCheckMeshLog: false, includeFaceWeight: true);
            PlantCapKilledUnmeshed(Path.Combine(runA, "S3"), "memory");

            var (trialA, rowsA) = Judge(repoRoot, runA);
            AssertEq("CaseA.S1", "failed", rowsA[0].Word);
            AssertEq("CaseA.S2", "unreadable", rowsA[1].Word);
            AssertEq("CaseA.S3", "unmeshed", rowsA[2].Word);
            AssertEq("CaseA.trialWord", "failed", trialA);
            if (rowsA[0].Gate is null || rowsA[0].Gate!.Passed || rowsA[0].Gate!.Failures.Count == 0)
                throw new InvalidOperationException("Planted bad mesh S1 did not produce failing MeshGateResult.");
            if (rowsA[0].SurfaceDistanceMm is null || !double.IsFinite(rowsA[0].SurfaceDistanceMm!.HausdorffMaxMm))
                throw new InvalidOperationException("Planted bad mesh S1 missing finite SurfaceDistanceMm.");
            if (rowsA[2].MeshPresent || rowsA[2].MeshPath is not null)
                throw new InvalidOperationException("Unmeshed row S3 must record absent mesh as null.");

            // Case B: S1 = unreadable, S2 = unmeasured (missing 0/cellDeterminant), S3 = unchecked (cap killed checkMesh) -> trialWord = incomplete.
            string runB = Path.Combine(tempRoot, "runB");
            CasePreparer.Run(repoRoot, runB);

            PlantSingleHexMesh(Path.Combine(runB, "S1"), includeCellDeterminant: true, validCheckMeshLog: false, includeFaceWeight: true);
            PlantSingleHexMesh(Path.Combine(runB, "S2"), includeCellDeterminant: false, validCheckMeshLog: true, includeFaceWeight: true);
            PlantCapKilledUnchecked(Path.Combine(runB, "S3"), "time");

            var (trialB, rowsB) = Judge(repoRoot, runB, trial: 1);
            AssertEq("CaseB.S1", "unreadable", rowsB[0].Word);
            AssertEq("CaseB.S2", "unmeasured", rowsB[1].Word);
            AssertEq("CaseB.S3", "unchecked", rowsB[2].Word);
            AssertEq("CaseB.trialWord", "incomplete", trialB);

            // Case C: Trial 2 (row T1 alone): verify low-layer diagnostics (<20 and <10 counts, regions,
            // chord/span histograms, 10 worst places in mm) on a multi-column mesh.
            PlantMultiColumnLayerMesh(Path.Combine(runC, "T1"));
            var (trialC, rowsC) = Judge(repoRoot, runC); // auto-detects trial 2 from trial-meta.json
            if (rowsC.Count != 1) throw new InvalidOperationException($"Trial 2 expected 1 row, got {rowsC.Count}.");
            AssertEq("CaseC.T1.Id", "T1", rowsC[0].Id);
            AssertEq("CaseC.T1.Word", "failed", rowsC[0].Word);
            AssertEq("CaseC.trialWord", "failed", trialC);

            var def = rowsC[0].LayerDeficit ?? throw new InvalidOperationException("CaseC.T1 missing LayerDeficit.");
            if (def.Under20.TotalWingFaces != 20 || def.Under20.Count != 13)
                throw new InvalidOperationException($"Expected Under20=13/20, got {def.Under20.Count}/{def.Under20.TotalWingFaces}.");
            if (def.Under10.TotalWingFaces != 20 || def.Under10.Count != 7)
                throw new InvalidOperationException($"Expected Under10=7/20, got {def.Under10.Count}/{def.Under10.TotalWingFaces}.");
            if (def.Under20.ChordHistogram.Sum(b => b.Count) != 13 || def.Under20.SpanHistogram.Sum(b => b.Count) != 13)
                throw new InvalidOperationException("Under20 histogram counts do not sum to 13.");
            if (def.Under10.ChordHistogram.Sum(b => b.Count) != 7 || def.Under10.SpanHistogram.Sum(b => b.Count) != 7)
                throw new InvalidOperationException("Under10 histogram counts do not sum to 7.");
            if (def.Under10.WorstPlacesMm.Count != 7 || def.Under20.WorstPlacesMm.Count != 10)
                throw new InvalidOperationException($"Unexpected worst places counts: under10={def.Under10.WorstPlacesMm.Count}, under20={def.Under20.WorstPlacesMm.Count}.");
            if (def.Under10.WorstPlacesMm.Take(4).Any(p => p.Layers != 0) || def.Under10.WorstPlacesMm.Skip(4).Any(p => p.Layers != 5))
                throw new InvalidOperationException("Under10 worst places are not ordered strictly by ascending layer count (4x0 then 3x5).");
            if (def.Under20.WorstPlacesMm.Take(4).Any(p => p.Layers != 0) || def.Under20.WorstPlacesMm.Skip(4).Take(3).Any(p => p.Layers != 5) || def.Under20.WorstPlacesMm.Skip(7).Any(p => p.Layers != 15))
                throw new InvalidOperationException("Under20 worst places are not ordered strictly by ascending layer count (4x0, 3x5, 3x15).");

            var u10Regions = def.Under10.ByRegion.ToDictionary(r => r.Region, r => r.Count, StringComparer.Ordinal);
            if (u10Regions["leading-edge"] != 3 || u10Regions["trailing-edge"] != 3 || u10Regions["root"] != 3 || u10Regions["tip"] != 2 || u10Regions["interior"] != 0)
                throw new InvalidOperationException($"Unexpected Under10 region counts: {string.Join(", ", u10Regions.Select(kv => $"{kv.Key}={kv.Value}"))}.");
            var u20Regions = def.Under20.ByRegion.ToDictionary(r => r.Region, r => r.Count, StringComparer.Ordinal);
            if (u20Regions["interior"] != 2)
                throw new InvalidOperationException($"Expected Under20 interior count 2, got {u20Regions["interior"]}.");

            // Case D: Trial 2 cap-killed before mesh -> T1 unmeshed, trialWord incomplete.
            string runD = Path.Combine(tempRoot, "runD");
            CasePreparer.Run(repoRoot, runD, trial: 2);
            PlantCapKilledUnmeshed(Path.Combine(runD, "T1"), "time");
            var (trialD, rowsD) = Judge(repoRoot, runD, trial: 2);
            AssertEq("CaseD.T1", "unmeshed", rowsD[0].Word);
            AssertEq("CaseD.trialWord", "incomplete", trialD);

            Console.WriteLine("SELF-TEST PASSED: trial 1 (S1/S2/S3) and trial 2 (T1 diff guard + under-20/under-10 region, chord/span histograms & 10 worst places in mm + word rules) verified.");
            CfMeshSelfTests.Run(repoRoot);
            GmshSelfTests.Run(repoRoot);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static void VerifyS2T1DiffGuardRejectsDrift(string runA, string runC)
    {
        var s2Text = ReadCaseTextFiles(Path.Combine(runA, "S2"));
        var t1Text = ReadCaseTextFiles(Path.Combine(runC, "T1"));
        // Valid pair must pass.
        _ = CasePreparer.VerifyAndCollectS2T1Diff(s2Text, t1Text);

        // 1. Extra setting drift (medial ratio changed) must throw.
        var badMedial = new SortedDictionary<string, string>(t1Text, StringComparer.Ordinal);
        badMedial["system/snappyHexMeshDict"] = badMedial["system/snappyHexMeshDict"]
            .Replace("maxThicknessToMedialRatio 0.3;", "maxThicknessToMedialRatio 1.0;", StringComparison.Ordinal);
        AssertThrows("extra medial-ratio change", () => CasePreparer.VerifyAndCollectS2T1Diff(s2Text, badMedial));

        // 2. Missing one required change (minVol left at 1e-13) must throw.
        var badMinVol = new SortedDictionary<string, string>(t1Text, StringComparer.Ordinal);
        badMinVol["system/snappyHexMeshDict"] = badMinVol["system/snappyHexMeshDict"]
            .Replace("minVol              1e-16;", "minVol              1e-13;", StringComparison.Ordinal);
        AssertThrows("missing minVol change", () => CasePreparer.VerifyAndCollectS2T1Diff(s2Text, badMinVol));

        // 3. Extra file difference must throw.
        var badExtraFile = new SortedDictionary<string, string>(t1Text, StringComparer.Ordinal)
        {
            ["system/extraDict"] = "// unexpected\n"
        };
        AssertThrows("extra file difference", () => CasePreparer.VerifyAndCollectS2T1Diff(s2Text, badExtraFile));

        static SortedDictionary<string, string> ReadCaseTextFiles(string dir)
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

        static void AssertThrows(string label, Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"S2 vs T1 diff guard failed to reject {label}.");
        }
    }

    private static void PlantMultiColumnLayerMesh(string caseDir)
    {
        string meta = Path.Combine(caseDir, "meta");
        string poly = Path.Combine(caseDir, "constant", "polyMesh");
        Directory.CreateDirectory(meta);
        Directory.CreateDirectory(poly);

        File.WriteAllText(Path.Combine(meta, "processor.txt"), "Synthetic Test CPU\n");
        File.WriteAllText(Path.Combine(meta, "uname-m.txt"), "x86_64\n");
        File.WriteAllText(Path.Combine(meta, "exit.blockMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.surfaceFeatureExtract"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.snappyHexMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.checkMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "cap.blockMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.surfaceFeatureExtract"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.snappyHexMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.checkMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.snappyHexMesh"), "42.0\n");
        File.WriteAllText(Path.Combine(meta, "time.snappyHexMesh"), "\tMaximum resident set size (kbytes): 204800\n");
        File.WriteAllText(Path.Combine(meta, "mesh_written.txt"), "1\n");

        // 20 disjoint columns (5 chord x 4 span) with known layer counts:
        // 4 x 0 layers, 3 x 5 layers, 6 x 15 layers, 7 x 20 layers => 7 under 10, 13 under 20, 249 total cells.
        double[] xs = [0.000, 0.030, 0.060, 0.090, 0.120];
        double[] ys = [0.000, 0.150, 0.300, 0.450];
        int[,] colLayers =
        {
            { 0,  5, 15, 20,  0 }, // iy=0 (root)
            { 5, 15, 20, 20, 15 }, // iy=1
            { 15, 20, 20, 15, 5 }, // iy=2
            { 0, 15, 20, 20,  0 }  // iy=3 (tip)
        };
        const double dx = 0.010, dy = 0.010, hLayer = 0.0001, hTall = 0.010;

        var points = new List<(double X, double Y, double Z)>();
        var internalFaces = new List<(int[] Verts, int Owner, int Neighbour)>();
        var farfieldFaces = new List<(int[] Verts, int Owner)>();
        var wingFaces = new List<(int[] Verts, int Owner)>();
        int nextCell = 0;

        for (int iy = 0; iy < ys.Length; iy++)
        {
            for (int ix = 0; ix < xs.Length; ix++)
            {
                int nLayers = colLayers[iy, ix];
                int nCellsCol = Math.Max(1, nLayers);
                double stepZ = nLayers > 0 ? hLayer : hTall;
                double x0 = xs[ix], y0 = ys[iy];

                var layerPtBase = new int[nCellsCol + 1];
                for (int k = 0; k <= nCellsCol; k++)
                {
                    layerPtBase[k] = points.Count;
                    double z = k * stepZ;
                    points.Add((x0, y0, z));
                    points.Add((x0 + dx, y0, z));
                    points.Add((x0 + dx, y0 + dy, z));
                    points.Add((x0, y0 + dy, z));
                }

                int firstCell = nextCell;
                for (int k = 0; k < nCellsCol; k++)
                {
                    int c = nextCell++;
                    int b = layerPtBase[k], t = layerPtBase[k + 1];
                    // 4 side faces on farfield
                    farfieldFaces.Add(([b + 0, b + 1, t + 1, t + 0], c));
                    farfieldFaces.Add(([b + 1, b + 2, t + 2, t + 1], c));
                    farfieldFaces.Add(([b + 2, b + 3, t + 3, t + 2], c));
                    farfieldFaces.Add(([b + 3, b + 0, t + 0, t + 3], c));
                    if (k + 1 < nCellsCol)
                        internalFaces.Add(([t + 0, t + 1, t + 2, t + 3], c, c + 1));
                    else
                        farfieldFaces.Add(([t + 0, t + 1, t + 2, t + 3], c));
                }
                int b0 = layerPtBase[0];
                wingFaces.Add(([b0 + 0, b0 + 3, b0 + 2, b0 + 1], firstCell));
            }
        }

        int totalFaces = internalFaces.Count + farfieldFaces.Count + wingFaces.Count;

        var ptsSb = new StringBuilder();
        ptsSb.Append("FoamFile { version 2.0; format ascii; class vectorField; object points; }\n");
        ptsSb.Append(points.Count).Append("\n(\n");
        foreach (var p in points)
            ptsSb.Append(string.Create(CultureInfo.InvariantCulture, $"({p.X:G12} {p.Y:G12} {p.Z:G12})\n"));
        ptsSb.Append(")\n");
        File.WriteAllText(Path.Combine(poly, "points"), ptsSb.ToString());

        var facesSb = new StringBuilder();
        var ownerSb = new StringBuilder();
        var neighSb = new StringBuilder();
        facesSb.Append("FoamFile { version 2.0; format ascii; class faceList; object faces; }\n").Append(totalFaces).Append("\n(\n");
        ownerSb.Append("FoamFile { version 2.0; format ascii; class labelList; object owner; }\n").Append(totalFaces).Append("\n(\n");
        neighSb.Append("FoamFile { version 2.0; format ascii; class labelList; object neighbour; }\n").Append(internalFaces.Count).Append("\n(\n");
        foreach (var (v, o, n) in internalFaces)
        {
            facesSb.Append($"4({v[0]} {v[1]} {v[2]} {v[3]})\n");
            ownerSb.Append(o).Append('\n');
            neighSb.Append(n).Append('\n');
        }
        foreach (var (v, o) in farfieldFaces)
        {
            facesSb.Append($"4({v[0]} {v[1]} {v[2]} {v[3]})\n");
            ownerSb.Append(o).Append('\n');
        }
        foreach (var (v, o) in wingFaces)
        {
            facesSb.Append($"4({v[0]} {v[1]} {v[2]} {v[3]})\n");
            ownerSb.Append(o).Append('\n');
        }
        facesSb.Append(")\n");
        ownerSb.Append(")\n");
        neighSb.Append(")\n");
        File.WriteAllText(Path.Combine(poly, "faces"), facesSb.ToString());
        File.WriteAllText(Path.Combine(poly, "owner"), ownerSb.ToString());
        File.WriteAllText(Path.Combine(poly, "neighbour"), neighSb.ToString());

        int farStart = internalFaces.Count;
        int wingStart = internalFaces.Count + farfieldFaces.Count;
        File.WriteAllText(Path.Combine(poly, "boundary"),
            "FoamFile { version 2.0; format ascii; class polyBoundaryMesh; object boundary; }\n" +
            $"2\n(\n    farfield\n    {{\n        type patch;\n        nFaces {farfieldFaces.Count};\n        startFace {farStart};\n    }}\n" +
            $"    wing\n    {{\n        type wall;\n        nFaces {wingFaces.Count};\n        startFace {wingStart};\n    }}\n)\n");

        Directory.CreateDirectory(Path.Combine(caseDir, "0"));
        var detSb = new StringBuilder();
        detSb.Append("FoamFile { version 2.0; format ascii; class volScalarField; object cellDeterminant; }\n");
        detSb.Append("internalField   nonuniform List<scalar>\n").Append(nextCell).Append("\n(\n");
        for (int c = 0; c < nextCell; c++) detSb.Append("0.95\n");
        detSb.Append(");\n");
        File.WriteAllText(Path.Combine(caseDir, "0", "cellDeterminant"), detSb.ToString());

        File.WriteAllText(Path.Combine(caseDir, "log.checkMesh"),
            $"    cells:            {nextCell}\n" +
            "    Overall domain bounding box (-1.44 0 -1.45) (3.00 3.15 1.45)\n" +
            "    Min volume = 1e-08. Max volume = 1e-06.\n" +
            "    Mesh non-orthogonality Max: 42.0 average: 5.0\n" +
            "    Max skewness = 1.2 OK.\n" +
            "    Face interpolation weight : minimum: 0.45\n" +
            "    Cell determinant (wellposedness) : minimum: 0.95\n" +
            "    wing                 20       80     ok (non-closed singly connected)  (0 0 0) (0.13 0.46 0)\n" +
            "Mesh OK.\n");
    }

    private static void AssertEq(string label, string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
            throw new InvalidOperationException($"Self-test assertion failed for {label}: expected '{expected}', got '{actual}'.");
    }

    private static void PlantSingleHexMesh(string caseDir, bool includeCellDeterminant, bool validCheckMeshLog, bool includeFaceWeight)
    {
        string meta = Path.Combine(caseDir, "meta");
        string poly = Path.Combine(caseDir, "constant", "polyMesh");
        Directory.CreateDirectory(meta);
        Directory.CreateDirectory(poly);

        File.WriteAllText(Path.Combine(meta, "processor.txt"), "Synthetic Test CPU\n");
        File.WriteAllText(Path.Combine(meta, "uname-m.txt"), "x86_64\n");
        File.WriteAllText(Path.Combine(meta, "exit.blockMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.snappyHexMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.checkMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "cap.blockMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.snappyHexMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.checkMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.snappyHexMesh"), "12.5\n");
        File.WriteAllText(Path.Combine(meta, "time.snappyHexMesh"), "\tMaximum resident set size (kbytes): 102400\n");
        File.WriteAllText(Path.Combine(meta, "mesh_written.txt"), "1\n");

        // Minimal 1-cell hex mesh whose 6th face is patch 'wing' (clearly bad: 0 layers, wrong area, high non-ortho).
        File.WriteAllText(Path.Combine(poly, "points"),
            "FoamFile { version 2.0; format ascii; class vectorField; object points; }\n" +
            "8\n(\n(0 0 0)\n(0.1 0 0)\n(0.1 0.1 0)\n(0 0.1 0)\n(0 0 0.1)\n(0.1 0 0.1)\n(0.1 0.1 0.1)\n(0 0.1 0.1)\n)\n");
        File.WriteAllText(Path.Combine(poly, "faces"),
            "FoamFile { version 2.0; format ascii; class faceList; object faces; }\n" +
            "6\n(\n4(0 4 7 3)\n4(1 2 6 5)\n4(0 1 5 4)\n4(3 7 6 2)\n4(0 3 2 1)\n4(4 5 6 7)\n)\n");
        File.WriteAllText(Path.Combine(poly, "owner"),
            "FoamFile { version 2.0; format ascii; class labelList; object owner; }\n6\n(\n0\n0\n0\n0\n0\n0\n)\n");
        File.WriteAllText(Path.Combine(poly, "neighbour"),
            "FoamFile { version 2.0; format ascii; class labelList; object neighbour; }\n0\n(\n)\n");
        File.WriteAllText(Path.Combine(poly, "boundary"),
            "FoamFile { version 2.0; format ascii; class polyBoundaryMesh; object boundary; }\n" +
            "2\n(\n    farfield\n    {\n        type patch;\n        nFaces 5;\n        startFace 0;\n    }\n" +
            "    wing\n    {\n        type wall;\n        nFaces 1;\n        startFace 5;\n    }\n)\n");

        if (includeCellDeterminant)
        {
            Directory.CreateDirectory(Path.Combine(caseDir, "0"));
            File.WriteAllText(Path.Combine(caseDir, "0", "cellDeterminant"),
                "FoamFile { version 2.0; format ascii; class volScalarField; object cellDeterminant; }\n" +
                "internalField   nonuniform List<scalar>\n1\n(\n0.95\n);\n");
        }

        string checkLog = validCheckMeshLog
            ? "    cells:            1\n" +
              "    Overall domain bounding box (-1.44 0 -1.45) (3.00 3.15 1.45)\n" +
              "    Min volume = 0.001. Max volume = 0.001.\n" +
              "    Mesh non-orthogonality Max: 78.5 average: 12.0\n" +
              "    Max skewness = 2.5 OK.\n" +
              (includeFaceWeight ? "    Face interpolation weight : minimum: 0.45\n" : "") +
              "    Cell determinant (wellposedness) : minimum: 0.95\n" +
              "    wing                 1        4      ok (non-closed singly connected)  (0 0 0.1) (0.1 0.1 0.1)\n" +
              " ***Mesh non-orthogonality > 70 found\n" +
              "Failed 1 mesh checks.\n"
            : "truncated checkMesh output with no geometry block and no verdict\n";
        File.WriteAllText(Path.Combine(caseDir, "log.checkMesh"), checkLog);
    }

    private static void PlantCapKilledUnmeshed(string caseDir, string reason)
    {
        string meta = Path.Combine(caseDir, "meta");
        Directory.CreateDirectory(meta);
        File.WriteAllText(Path.Combine(meta, "processor.txt"), "Synthetic Test CPU\n");
        File.WriteAllText(Path.Combine(meta, "uname-m.txt"), "x86_64\n");
        File.WriteAllText(Path.Combine(meta, "exit.blockMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.snappyHexMesh"), "137\n");
        File.WriteAllText(Path.Combine(meta, "cap.blockMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.snappyHexMesh"), reason + "\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.snappyHexMesh"), "420.0\n");
        File.WriteAllText(Path.Combine(meta, "time.snappyHexMesh"), "\tMaximum resident set size (kbytes): 14050000\n");
        File.WriteAllText(Path.Combine(meta, "mesh_written.txt"), "0\n");
    }

    private static void PlantCapKilledUnchecked(string caseDir, string reason)
    {
        PlantSingleHexMesh(caseDir, includeCellDeterminant: false, validCheckMeshLog: false, includeFaceWeight: false);
        string meta = Path.Combine(caseDir, "meta");
        File.WriteAllText(Path.Combine(meta, "exit.checkMesh"), "137\n");
        File.WriteAllText(Path.Combine(meta, "cap.checkMesh"), reason + "\n");
        File.Delete(Path.Combine(caseDir, "log.checkMesh"));
    }

    /// <summary>AABB BVH over 3D triangles for exact nearest-point-to-triangle distance (mirrors WingShapeDeviation.Tree).</summary>
    private sealed class TriangleBvh
    {
        private readonly IReadOnlyList<Tri3D> triangles;
        private readonly int[] order;
        private readonly List<(Vec3D Low, Vec3D High, int From, int To, int Left, int Right)> nodes = [];

        public TriangleBvh(IReadOnlyList<Tri3D> triangles)
        {
            this.triangles = triangles;
            order = [.. Enumerable.Range(0, triangles.Count)];
            if (order.Length > 0) Split(0, order.Length);
        }

        private int Split(int from, int to)
        {
            Vec3D low = new(double.MaxValue, double.MaxValue, double.MaxValue);
            Vec3D high = new(double.MinValue, double.MinValue, double.MinValue);
            for (int i = from; i < to; i++)
            {
                var t = triangles[order[i]];
                foreach (var p in (ReadOnlySpan<Vec3D>)[t.A, t.B, t.C])
                {
                    low = new(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y), Math.Min(low.Z, p.Z));
                    high = new(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y), Math.Max(high.Z, p.Z));
                }
            }
            int at = nodes.Count;
            nodes.Add((low, high, from, to, -1, -1));
            if (to - from <= 8) return at;
            var size = high - low;
            int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
            var keys = new double[to - from];
            for (int i = from; i < to; i++)
            {
                var t = triangles[order[i]];
                keys[i - from] = t.A.Along(axis) + t.B.Along(axis) + t.C.Along(axis);
            }
            var part = order[from..to];
            Array.Sort(keys, part);
            part.CopyTo(order, from);
            int mid = (from + to) / 2;
            int left = Split(from, mid), right = Split(mid, to);
            nodes[at] = (low, high, from, to, left, right);
            return at;
        }

        public double Distance(Vec3D p)
        {
            if (nodes.Count == 0) return double.NaN;
            double best = double.MaxValue;
            Span<int> stack = stackalloc int[96];
            int depth = 0;
            stack[depth++] = 0;
            while (depth > 0)
            {
                var node = nodes[stack[--depth]];
                if (ToBox(p, node.Low, node.High) >= best) continue;
                if (node.Left < 0)
                {
                    for (int i = node.From; i < node.To; i++)
                        best = Math.Min(best, ToTriangle(p, triangles[order[i]]));
                    continue;
                }
                bool leftFirst = ToBox(p, nodes[node.Left].Low, nodes[node.Left].High) <= ToBox(p, nodes[node.Right].Low, nodes[node.Right].High);
                stack[depth++] = leftFirst ? node.Right : node.Left;
                stack[depth++] = leftFirst ? node.Left : node.Right;
            }
            return Math.Sqrt(best);
        }

        private static double ToBox(Vec3D p, Vec3D low, Vec3D high)
        {
            double x = Math.Max(0.0, Math.Max(low.X - p.X, p.X - high.X));
            double y = Math.Max(0.0, Math.Max(low.Y - p.Y, p.Y - high.Y));
            double z = Math.Max(0.0, Math.Max(low.Z - p.Z, p.Z - high.Z));
            return x * x + y * y + z * z;
        }

        private static double ToTriangle(Vec3D p, Tri3D t)
        {
            Vec3D ab = t.B - t.A, ac = t.C - t.A, ap = p - t.A;
            double d00 = ab.Dot(ab), d01 = ab.Dot(ac), d11 = ac.Dot(ac), d20 = ap.Dot(ab), d21 = ap.Dot(ac);
            double area = d00 * d11 - d01 * d01;
            if (area > 0.0)
            {
                double v = (d11 * d20 - d01 * d21) / area;
                double w = (d00 * d21 - d01 * d20) / area;
                if (v >= 0.0 && w >= 0.0 && v + w <= 1.0)
                {
                    var off = ap - v * ab - w * ac;
                    return off.Dot(off);
                }
            }
            return Math.Min(ToEdge(p, t.A, t.B), Math.Min(ToEdge(p, t.B, t.C), ToEdge(p, t.C, t.A)));
        }

        private static double ToEdge(Vec3D p, Vec3D a, Vec3D b)
        {
            Vec3D e = b - a, q = p - a;
            double len = e.Dot(e), s = len > 0.0 ? Math.Clamp(q.Dot(e) / len, 0.0, 1.0) : 0.0;
            var off = q - s * e;
            return off.Dot(off);
        }
    }
}
