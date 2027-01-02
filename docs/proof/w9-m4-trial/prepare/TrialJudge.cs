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

    private static readonly string[] StepNames = ["blockMesh", "surfaceFeatureExtract", "snappyHexMesh", "checkMesh"];
    private static readonly string[] PolyMeshFiles = ["points", "faces", "owner", "neighbour", "boundary"];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static (string TrialWord, IReadOnlyList<RowEvaluation> Rows) Judge(string repoRoot, string workDir)
    {
        var blunt = BluntSurface.Build(repoRoot);
        var drawnTree = new TriangleBvh(blunt.WettedTrianglesMetres);

        // Sample points on the drawn blunt surface (triangle vertices + centroids) for drawn -> wall distance.
        var drawnSamples = SampleTriangles(blunt.WettedTrianglesMetres);
        var baseSamples = SampleTriangles(blunt.TrailingEdgeBaseTrianglesMetres);

        var rows = new List<RowEvaluation>(CasePreparer.RowIds.Length);
        foreach (string id in CasePreparer.RowIds)
        {
            string caseDir = Path.Combine(workDir, id);
            rows.Add(EvaluateRow(id, caseDir, blunt, drawnTree, drawnSamples, baseSamples));
        }

        string trialWord = rows.Any(r => r.Word == "passed")
            ? "passed"
            : rows.Any(r => r.Word == "failed")
                ? "failed"
                : "incomplete";

        var payload = new
        {
            schemaVersion = 1,
            evaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion,
            trialWord,
            rows
        };

        string json = JsonSerializer.Serialize(payload, JsonOptions);
        CasePreparer.EnsureNoNonFiniteJson(json);
        File.WriteAllBytes(Path.Combine(workDir, "rows.json"), Encoding.UTF8.GetBytes(json + "\n"));

        string table = BuildMarkdownTable(trialWord, rows);
        File.WriteAllBytes(Path.Combine(workDir, "table.md"), Encoding.UTF8.GetBytes(table));

        Console.WriteLine(table);
        return (trialWord, rows);
    }

    private static RowEvaluation EvaluateRow(
        string id,
        string caseDir,
        BluntSurfaceArtifact blunt,
        TriangleBvh drawnTree,
        Vec3D[] drawnSamples,
        Vec3D[] baseSamples)
    {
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

        foreach (string step in StepNames)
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

        string? capBeforeMesh = caps["blockMesh"] ?? caps["surfaceFeatureExtract"] ?? caps["snappyHexMesh"];
        string? capCheckMesh = caps["checkMesh"];
        string? capBeforeGate = ReadCapReason(Path.Combine(metaDir, "cap.gate"));
        string? capKilled = capBeforeMesh ?? capCheckMesh ?? capBeforeGate;

        RowEvaluation Result(
            string word,
            object? checkMesh = null,
            object? layers = null,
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
                Geometry: geometry,
                SurfaceDistanceMm: surfaceDist,
                Gate: gate,
                Detail: detail);
        }

        // 1. Cap killed before a mesh exists.
        if (capBeforeMesh is not null && !meshPresent)
            return Result("unmeshed", detail: $"Cap ({capBeforeMesh}) ended run before snappyHexMesh produced a mesh.");

        // 2. Process crash in blockMesh, surfaceFeatureExtract, or snappyHexMesh.
        if (exits["blockMesh"] is { } bmExit && bmExit != 0)
            return Result("crashed", detail: $"blockMesh exited {bmExit}.");
        if (exits["surfaceFeatureExtract"] is { } sfeExit && sfeExit != 0)
            return Result("crashed", detail: $"surfaceFeatureExtract exited {sfeExit}.");
        if (exits["snappyHexMesh"] is { } shmExit && shmExit != 0)
            return Result(capBeforeMesh is not null ? "unmeshed" : "crashed", detail: $"snappyHexMesh exited {shmExit}.");

        if (!meshPresent)
            return Result("unmeshed", detail: "No completed snappyHexMesh polyMesh present.");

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

        string? cellDetText = ReadTextOrNull(Path.Combine(caseDir, "0", "cellDeterminant"));
        WallLayerReport? layers = PolyMeshProbe.MeasureWallLayers(poly, cellDetText, "wing");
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
                geometry: geometry,
                surfaceDist: surfaceDist,
                gate: SanitizeGate(gate),
                detail: "Missing measure(s): " + string.Join("; ", missingReasons));
        }

        string word = gate.Passed ? "passed" : "failed";
        string detail = gate.Passed
            ? "All MeshGateEvaluator v5 checks passed (screen-only, y+ not required)."
            : string.Join("; ", gate.Failures.Select(f => $"{f.Measure}: {f.Message}"));

        return Result(word, checkSummaryObj, layersObj, geometry, surfaceDist, SanitizeGate(gate), detail);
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

    private static string BuildMarkdownTable(string trialWord, IReadOnlyList<RowEvaluation> rows)
    {
        var sb = new StringBuilder();
        sb.Append($"# W9 M4 Trial Results — `{trialWord}`\n\n");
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
        return sb.ToString();

        static string? GetProp(object? obj, string name) => obj?.GetType().GetProperty(name)?.GetValue(obj)?.ToString();
        static double? GetDouble(object? obj, string name) => obj?.GetType().GetProperty(name)?.GetValue(obj) as double?;
        static string Fmt(double? v, string fmt) => v is { } x && double.IsFinite(x) ? x.ToString(fmt, CultureInfo.InvariantCulture) : "-";
        static string FmtPct(double? v) => v is { } x && double.IsFinite(x) ? (x * 100.0).ToString("0.0%", CultureInfo.InvariantCulture) : "-";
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

            var (trialB, rowsB) = Judge(repoRoot, runB);
            AssertEq("CaseB.S1", "unreadable", rowsB[0].Word);
            AssertEq("CaseB.S2", "unmeasured", rowsB[1].Word);
            AssertEq("CaseB.S3", "unchecked", rowsB[2].Word);
            AssertEq("CaseB.trialWord", "incomplete", trialB);

            Console.WriteLine("SELF-TEST PASSED: planted bad mesh -> failed, unreadable log -> unreadable, missing determinant -> unmeasured, caps -> unmeshed/unchecked, trial words -> failed/incomplete.");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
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
