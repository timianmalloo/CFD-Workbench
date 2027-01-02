using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

public sealed record HarvestResult(
    ResidualSummary ResidualSummary,
    double? YPlusP95,
    double? YPlusMax,
    double? YPlusMin,
    bool HasWallShearStress,
    IReadOnlyList<FieldEvidenceRecord> FieldEvidence,
    string FinalTimeDirectory,
    int FilesParsed,
    string? YPlusP95Basis = null,
    // The last iteration the solver log was read to, when it stops there; null when the log covers the run, was not there, or only lacks its End line.
    int? SolverLogReadTo = null);

public sealed record CheckpointValidationResult(
    bool Valid,
    string? TimeDirectory,
    string? ManifestHash,
    string? FailureCode,
    string? FailureReason);

/// <summary>
/// Fail-closed Area 5 file harvester &amp; checkpoint validator (docs/design/cfd-run-pipeline.md §7.1, §7.2).
/// Every file read uses explicit <c>FileShare.Read | FileShare.Delete</c> (READER-SHARE compliant).
/// Never falls back to positional column indices; any missing or unknown header fails closed with CFD-HARVEST-COLUMNS.
/// </summary>
public static class CfdOutputHarvester
{
    private static readonly Regex BoundingRegex = new(
        @"\bbounding\s+(?:nuTilda|k|omega)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // simpleFoam prints "Time = N", solves (a bounded variable prints here), then "ExecutionTime = ...", then runs its function objects.
    private static readonly Regex IterationRegex = new(
        @"^(?:Time = (?<n>\d+)\s*$|ExecutionTime = )",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    // simpleFoam's own last line, also when its runTimeControl stop rule ended it (seven stored v2512 logs). mpirun and GNU time write after it.
    private static readonly Regex EndRegex = new(@"^End\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    /// <summary>The code of a case whose newest written time is not the time its tables end at (T-03c).</summary>
    public const string StaleTimeCode = "CFD-HARVEST-STALE-TIME";

    /// <summary>The newest written time, then what ends at another time, and that time.</summary>
    public const string StaleTimeFormat =
        "The newest written time is {0}, but the {1} end at {2}, so the files are not one result. Run the case again."; // COPY-2010

    /// <summary>The field, by its path in the case.</summary>
    public const string FinalFieldFormat =
        "The solver's last written field {0} is missing or cut short, so there is no whole result. Run the case again."; // COPY-2040

    public static string ComputeFileBlake3(string path) => Identity.Blake3(ReadAllBytesShared(path));

    /// <summary>Harvests OpenFOAM postProcessing outputs and verifies final time directory exists.</summary>
    public static HarvestResult HarvestOpenFoam(
        string caseDir,
        string runId,
        string meshHash,
        TypedCaseModel model,
        string? solverLog = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        NativeProject.Uuid(runId);

        if (!Directory.Exists(caseDir))
            throw new ContractError("CFD-NO-OUTPUTS", Labels.CfdNoOutputs);

        string? finalTimeDir = FindLatestPositiveTimeDir(caseDir);
        if (finalTimeDir is null)
            throw new ContractError("CFD-NO-OUTPUTS", Labels.CfdNoOutputs);

        int filesParsed = 0;
        // A solve that ends by itself writes its last iteration, and every table ends there (47 whole stored v2512 cases, read 2026-12-30).
        double finalTime = double.Parse(finalTimeDir, NumberStyles.Float, CultureInfo.InvariantCulture);
        void EndsAtFinalTime(string what, double time)
        {
            if (time != finalTime) throw new ContractError(StaleTimeCode, string.Format(CultureInfo.InvariantCulture, StaleTimeFormat, finalTimeDir, what, time));
        }

        // 1. forceCoeffs
        string coeffPath = FindLatestPostProcessingFile(caseDir, "forceCoeffs", "coefficient.dat")
            ?? throw new ContractError("CFD-NO-OUTPUTS", "Missing postProcessing/forceCoeffs/<t>/coefficient.dat.");
        var (clSeries, cdSeries, cmSeries, lastForceTime) = ParseForceCoeffs(coeffPath);
        filesParsed++;
        EndsAtFinalTime("forces", lastForceTime);
        foreach (string field in model.TurbulenceModel == TurbulenceModelKind.KOmegaSst ? new[] { "U", "p", "k", "omega" } : ["U", "p", "nuTilda"])
            if (Path.Combine(caseDir, finalTimeDir, field) is var written && !(HasValidFoamHeader(written) && CfdResumeGate.EndsAsWritten(written)))
                throw new ContractError("CFD-NO-OUTPUTS", string.Format(CultureInfo.InvariantCulture, FinalFieldFormat, finalTimeDir + "/" + field));

        // 2. solverInfo
        string solverInfoPath = FindLatestPostProcessingFile(caseDir, "solverInfo", "solverInfo.dat")
            ?? throw new ContractError("CFD-NO-OUTPUTS", "Missing postProcessing/solverInfo/<t>/solverInfo.dat.");
        var (eqResiduals, lastResidualTime) = ParseSolverInfo(solverInfoPath);
        EndsAtFinalTime("residuals", lastResidualTime);
        filesParsed++;

        // 3. yPlus
        string yPlusPath = FindLatestPostProcessingFile(caseDir, "yPlus", "yPlus.dat")
            ?? throw new ContractError("CFD-NO-OUTPUTS", "Missing postProcessing/yPlus/<t>/yPlus.dat.");
        var (yMin, yMax, yMean, yP95, yTime) = ParseYPlus(yPlusPath);
        EndsAtFinalTime("y+ values", yTime);
        string yP95Basis = yP95 is null ? YPlusP95Bases.Max : YPlusP95Bases.Table;
        filesParsed++;
        if (yP95 is null && FindSurfaceSampleAt(caseDir, "wingYPlus", yTime) is { } yPlusFaces)
        {
            yP95 = AreaWeightedYPlusP95(yPlusFaces, yMax, yMean);
            yP95Basis = YPlusP95Bases.AreaWeighted;
            filesParsed++;
        }

        // 4. wallShearStress (optional; if absent hasWallShearStress = false; if present MUST match header contract)
        string? wssPath = FindLatestPostProcessingFile(caseDir, "wallShearStress", "wallShearStress.dat");
        bool hasWallShearStress = false;
        if (wssPath is not null)
        {
            EndsAtFinalTime("wall shear stresses", ParseWallShearStressTime(wssPath));
            hasWallShearStress = true;
            filesParsed++;
        }

        // 5. Evaluate the DR-F2-1 residual criterion over the whole force history
        var (boundingCount, logReadTo) = CountTurbulenceBounding(solverLog, finalTime);

        var summary = CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(
            EquationInitialResiduals: eqResiduals,
            ClSeries: clSeries,
            CdSeries: cdSeries,
            CmSeries: cmSeries,
            AveragingWindowIterations: model.AveragingWindowIterations,
            ResidualDropTarget: model.ResidualDropTarget,
            ClHalfBandCap: model.ClHalfBandCap,
            CdHalfBandCap: model.CdHalfBandCap,
            TurbulenceBoundingCountInWindow: boundingCount,
            // Steady SIMPLE: time is the iteration. The last time, not the row count, says whether the solve hit endTime (lens F2).
            RanToIterationLimit: clSeries.Count >= model.MaxIterations ||
                                 finalTime >= model.MaxIterations));

        // 6. Harvest wingSurface .raw evidence if present: one record per file at the latest time, because v2512 writes one
        // file per field (p_wing.raw, wallShearStress_wing.raw) (CFD lens F4).
        var evidence = new List<FieldEvidenceRecord>();
        foreach (string surfaceFile in FindLatestSurfaceSamples(caseDir, "wingSurface"))
        {
            EndsAtFinalTime("surface samples", double.Parse(Path.GetFileName(Path.GetDirectoryName(surfaceFile))!, NumberStyles.Float, CultureInfo.InvariantCulture));
            evidence.Add(ParseSurfaceSample(caseDir, surfaceFile, runId, meshHash, hasWallShearStress, model.TurbulenceModel == TurbulenceModelKind.KOmegaSst));
            filesParsed++;
        }

        // A run without the face sample keeps the max as its p95: it can only fail the gate (FR-069).
        return new HarvestResult(summary, yP95 ?? yMax, yMax, yMin, hasWallShearStress, evidence, finalTimeDir, filesParsed, yP95Basis, logReadTo);
    }

    private const int Su2HistoryLimit = 16 * 1024 * 1024;

    // Count the bytes actually delivered, including a BOM. Length alone misses a concurrent append.
    // The same snapshot supplies both the CSV and its evidence digest.
    internal static byte[] ReadSu2History(Stream stream)
    {
        static ContractError TooLarge() => new("CFD-HARVEST-SIZE", "SU2 history.csv exceeds 16 MiB."); // COPY-2082
        long length = stream.Length;
        if (length > Su2HistoryLimit) throw TooLarge();
        using var data = new MemoryStream((int)length);
        byte[] buffer = new byte[64 * 1024];
        while (true)
        {
            int remaining = Su2HistoryLimit - (int)data.Length;
            int count = stream.Read(buffer, 0, Math.Min(buffer.Length, remaining + 1));
            if (count == 0) return data.ToArray();
            if (count > remaining) throw TooLarge();
            data.Write(buffer, 0, count);
        }
    }

    /// <summary>Read wing forces and diagnostics. No SU2 convergence rule has been approved.</summary>
    public static HarvestResult HarvestSu2(
        string caseDir,
        string runId,
        string meshHash,
        TypedCaseModel model,
        string? solverLog = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        Su2CaseEmitter.RequireWing(model);
        NativeProject.Uuid(runId);

        string historyPath = Path.Combine(caseDir, "history.csv");
        if (!File.Exists(historyPath))
            throw new ContractError("CFD-NO-OUTPUTS", "Missing SU2 history.csv.");

        byte[] history;
        using (var file = new FileStream(historyPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            history = ReadSu2History(file);
        using var reader = new StreamReader(new MemoryStream(history, writable: false), Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
        string[] headers = SplitCsvLine(reader.ReadLine() ?? "");
        var col = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < headers.Length; i++)
            if (!col.TryAdd(headers[i], i))
                throw new ContractError("CFD-HARVEST-COLUMNS", "SU2 history.csv repeats a column."); // COPY-2083

        if (!col.ContainsKey("Inner_Iter") && !col.ContainsKey("Time_Iter"))
            throw new ContractError("CFD-HARVEST-COLUMNS", "history.csv missing required column 'Inner_Iter' or 'Time_Iter'.");
        RequireColumn(col, "rms[P]", "history.csv");
        int clIdx = RequireColumn(col, "CL", "history.csv");
        int cdIdx = RequireColumn(col, "CD", "history.csv");
        int cmIdx = RequireColumn(col, "CMy", "history.csv");

        var rmsCols = col.Where(kv => kv.Key.StartsWith("rms[", StringComparison.Ordinal) && kv.Key.EndsWith(']')).ToArray();
        var firstRms = new Dictionary<string, double>(StringComparer.Ordinal);
        var finalRms = new Dictionary<string, double>(StringComparer.Ordinal);
        var clList = new List<double>();
        var cdList = new List<double>();
        var cmList = new List<double>();
        var values = new double[headers.Length];

        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] parts = SplitCsvLine(line);
            if (parts.Length != headers.Length)
                throw new ContractError("CFD-HARVEST-COLUMNS", string.Create(CultureInfo.InvariantCulture, $"history.csv: data row {clList.Count + 1} is cut short."));
            for (int i = 0; i < parts.Length; i++)
                values[i] = ParseDouble(parts[i], "history.csv", headers[i]);
            clList.Add(values[clIdx]);
            cdList.Add(values[cdIdx]);
            cmList.Add(values[cmIdx]);

            foreach (var (name, idx) in rmsCols)
            {
                firstRms.TryAdd(name, values[idx]);
                finalRms[name] = values[idx];
            }
        }

        if (clList.Count == 0)
            throw new ContractError("CFD-HARVEST-COLUMNS", "history.csv has no data rows.");

        // SU2 records log10(rms). The difference is the log of the ratio, even for positive logs.
        var eqResiduals = new Dictionary<string, (double First, double Final)>(StringComparer.Ordinal);
        foreach (var (name, firstVal) in firstRms)
        {
            double change = finalRms[name] - firstVal;
            if (!double.IsFinite(change))
                throw new ContractError("CFD-RESIDUAL-INVALID", "The change in residuals is not finite."); // COPY-2085
            eqResiduals[name] = (1.0, Math.Pow(10.0, change));
        }

        // OpenFOAM log lines cannot establish a clean SU2 solve. Keep the numbers for inspection only.
        var summary = CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(
            EquationInitialResiduals: eqResiduals,
            ClSeries: clList,
            CdSeries: cdList,
            CmSeries: cmList,
            AveragingWindowIterations: model.AveragingWindowIterations,
            ResidualDropTarget: model.ResidualDropTarget,
            ClHalfBandCap: model.ClHalfBandCap,
            CdHalfBandCap: model.CdHalfBandCap,
            TurbulenceBoundingCountInWindow: null,
            RanToIterationLimit: clList.Count >= model.MaxIterations)) with { Su2Unjudged = true, CriterionMet = false };

        string histHash = Identity.Blake3(history);
        var histEvidence = CfdRunRecords.Seal(new FieldEvidenceRecord(
            EvidenceId: Guid.NewGuid().ToString("D"),
            RunId: runId,
            ContentHash: "",
            Kind: "history",
            RelativePath: "history.csv",
            ArtifactHash: histHash,
            MeshHash: meshHash,
            Fields: ["CL", "CD", "CMy"],
            Association: "strip",
            Ranges:
            [
                new FieldRangeRecord("CL", "dimensionless", clList.Min(), clList.Max(), "sample-range"),
                new FieldRangeRecord("CD", "dimensionless", cdList.Min(), cdList.Max(), "sample-range"),
                new FieldRangeRecord("CMy", "dimensionless", cmList.Min(), cmList.Max(), "sample-range")
            ],
            ColormapPolicyVersion: "crameri-8.0",
            ReductionTool: "cfdw-harvester",
            ReductionToolVersion: "1.0.0",
            HasWallShearStress: false,
            SeparationCriterion: null,
            HasTurbulentKineticEnergy: false,
            IsTransient: false,
            Timesteps: []));

        return new HarvestResult(summary, null, null, null, false, [histEvidence], clList.Count.ToString(CultureInfo.InvariantCulture), 1);
    }

    /// <summary>
    /// Harvester-validated checkpoint check (RUN-04, docs/design/cfd-run-pipeline.md §7.2):
    /// validates cfdw-manifest.json hash and non-empty header-valid latest time directory fields.
    /// </summary>
    public static CheckpointValidationResult ValidateCheckpoint(string caseDir, string expectedManifestHash, CfdBackendKind backend)
    {
        if (string.IsNullOrWhiteSpace(caseDir) || !Directory.Exists(caseDir))
            return Invalid("Case directory does not exist.");

        string manifestPath = Path.Combine(caseDir, "cfdw-manifest.json");
        if (!File.Exists(manifestPath))
            return Invalid("cfdw-manifest.json is missing.");

        string observedHash = ComputeFileBlake3(manifestPath);
        if (!string.Equals(observedHash, expectedManifestHash, StringComparison.Ordinal))
            return Invalid("cfdw-manifest.json hash does not match the recorded case manifest.");

        if (backend == CfdBackendKind.Su2)
        {
            string restartPath = Path.Combine(caseDir, Su2CaseEmitter.RestartFileName);
            if (!File.Exists(restartPath) || new FileInfo(restartPath).Length == 0)
                return Invalid($"SU2 {Su2CaseEmitter.RestartFileName} is missing or empty.");
            return new CheckpointValidationResult(true, "restart", observedHash, null, null);
        }

        string? latestTime = FindLatestPositiveTimeDir(caseDir);
        if (latestTime is null)
            return Invalid("No positive numeric time directory found.");

        string timePath = Path.Combine(caseDir, latestTime);
        string[] requiredBase = ["U", "p"];
        foreach (string field in requiredBase)
        {
            if (!HasValidFoamHeader(Path.Combine(timePath, field)))
                return Invalid($"Checkpoint time directory '{latestTime}' missing valid field '{field}'.");
        }

        bool hasSa = HasValidFoamHeader(Path.Combine(timePath, "nuTilda"));
        bool hasSst = HasValidFoamHeader(Path.Combine(timePath, "k")) && HasValidFoamHeader(Path.Combine(timePath, "omega"));
        if (!hasSa && !hasSst)
            return Invalid($"Checkpoint time directory '{latestTime}' missing valid turbulence field(s).");

        return new CheckpointValidationResult(true, latestTime, observedHash, null, null);

        static CheckpointValidationResult Invalid(string reason) =>
            new(false, null, null, "CFD-CHECKPOINT-INVALID", reason);
    }

    private static (List<double> Cl, List<double> Cd, List<double> Cm, double LastTime) ParseForceCoeffs(string path)
    {
        var (headers, rows) = ParseWhitespaceTable(path, "coefficient.dat");
        int timeIdx = RequireColumn(headers, "Time", "coefficient.dat");
        int cdIdx = RequireColumn(headers, "Cd", "coefficient.dat");
        int clIdx = RequireColumn(headers, "Cl", "coefficient.dat");
        int cmIdx = headers.TryGetValue("CmPitch", out int cmp) ? cmp
            : headers.TryGetValue("Cm", out int cmCol) ? cmCol
            : throw new ContractError("CFD-HARVEST-COLUMNS", "coefficient.dat missing required column 'CmPitch' or 'Cm'.");
        double lastTime = 0;

        var cl = new List<double>(rows.Count);
        var cd = new List<double>(rows.Count);
        var cm = new List<double>(rows.Count);
        foreach (var row in rows)
        {
            cd.Add(ParseDouble(row[cdIdx], "coefficient.dat", "Cd"));
            cl.Add(ParseDouble(row[clIdx], "coefficient.dat", "Cl"));
            cm.Add(ParseDouble(row[cmIdx], "coefficient.dat", "CmPitch"));
            lastTime = ParseDouble(row[timeIdx], "coefficient.dat", "Time");
        }
        if (cl.Count == 0)
            throw new ContractError("CFD-NO-OUTPUTS", "coefficient.dat contains no numeric rows.");
        return (cl, cd, cm, lastTime);
    }

    private static (Dictionary<string, (double First, double Final)> Residuals, double LastTime) ParseSolverInfo(string path)
    {
        var (headers, rows) = ParseWhitespaceTable(path, "solverInfo.dat");
        int timeIdx = RequireColumn(headers, "Time", "solverInfo.dat");

        // Require p_initial, p_final, p_converged and at least one velocity + turbulence initial/final pair.
        RequireColumn(headers, "p_initial", "solverInfo.dat");
        RequireColumn(headers, "p_final", "solverInfo.dat");
        RequireColumn(headers, "p_converged", "solverInfo.dat");

        bool hasU = (headers.ContainsKey("Ux_initial") && headers.ContainsKey("Ux_final")) ||
                    (headers.ContainsKey("U_initial") && headers.ContainsKey("U_final"));
        bool hasUConv = headers.ContainsKey("U_converged") || headers.ContainsKey("Ux_converged");
        if (!hasU || !hasUConv)
            throw new ContractError("CFD-HARVEST-COLUMNS", "solverInfo.dat missing required U initial/final/converged columns.");

        var eqCols = new List<(string Eq, int InitialIdx, int FinalIdx)>();
        foreach (var (name, idx) in headers)
        {
            if (name.EndsWith("_initial", StringComparison.Ordinal))
            {
                string eq = name[..^"_initial".Length];
                if (!headers.TryGetValue(eq + "_final", out int finalIdx))
                    throw new ContractError("CFD-HARVEST-COLUMNS", $"solverInfo.dat missing '{eq}_final' column.");
                eqCols.Add((eq, idx, finalIdx));
            }
        }

        if (rows.Count == 0 || eqCols.Count == 0)
            throw new ContractError("CFD-NO-OUTPUTS", "solverInfo.dat contains no data rows.");

        var result = new Dictionary<string, (double First, double Final)>(StringComparer.Ordinal);
        var firstRow = rows[0];
        var lastRow = rows[^1];
        foreach (var (eq, initIdx, _) in eqCols)
        {
            double firstInit = ParseDouble(firstRow[initIdx], "solverInfo.dat", eq + "_initial");
            double finalInit = ParseDouble(lastRow[initIdx], "solverInfo.dat", eq + "_initial");
            result[eq] = (firstInit, finalInit);
        }
        return (result, ParseDouble(lastRow[timeIdx], "solverInfo.dat", "Time"));
    }

    private static (double Min, double Max, double Mean, double? P95, double Time) ParseYPlus(string path)
    {
        var (headers, rows) = ParseWhitespaceTable(path, "yPlus.dat");
        int timeIdx = RequireColumn(headers, "Time", "yPlus.dat");
        RequireColumn(headers, "patch", "yPlus.dat");
        int minIdx = RequireColumn(headers, "min", "yPlus.dat");
        int maxIdx = RequireColumn(headers, "max", "yPlus.dat");
        int avgIdx = RequireColumn(headers, "average", "yPlus.dat");
        bool hasP95 = headers.TryGetValue("p95", out int p95Idx);

        if (rows.Count == 0)
            throw new ContractError("CFD-NO-OUTPUTS", "yPlus.dat contains no data rows.");

        var last = rows[^1];
        double min = ParseDouble(last[minIdx], "yPlus.dat", "min");
        double max = ParseDouble(last[maxIdx], "yPlus.dat", "max");
        double? p95 = hasP95 ? ParseDouble(last[p95Idx], "yPlus.dat", "p95") : null;
        return (min, max, ParseDouble(last[avgIdx], "yPlus.dat", "average"), p95, ParseDouble(last[timeIdx], "yPlus.dat", "Time"));
    }

    /// <summary>
    /// The design's y+ p95 (docs/design/cfd-run-pipeline.md §5): the smallest y+ with at least 95 % of the wing's wall area at or
    /// below it, from the face values and area vectors the case samples (raw, <c>normal yes</c>). The sample's max and
    /// face mean must be yPlus.dat's for the same time: a sample that misses faces could understate the p95.
    /// </summary>
    private static double AreaWeightedYPlusP95(string path, double yPlusMax, double yPlusMean)
    {
        string name = Path.GetFileName(path);
        var (headers, rows) = ParseWhitespaceTable(path, name);
        int[] cols = [.. new[] { "yPlus", "area_x", "area_y", "area_z" }.Select(c => RequireColumn(headers, c, name))];
        var faces = new List<(double YPlus, double Area)>(rows.Count);
        foreach (var row in rows)
        {
            double ax = ParseDouble(row[cols[1]], name, "area_x"), ay = ParseDouble(row[cols[2]], name, "area_y"), az = ParseDouble(row[cols[3]], name, "area_z");
            faces.Add((ParseDouble(row[cols[0]], name, "yPlus"), Math.Sqrt(ax * ax + ay * ay + az * az)));
        }
        double total = faces.Sum(f => f.Area);
        if (!(total > 0)) throw new ContractError("CFD-HARVEST-COLUMNS", $"{name} has no wall area.");
        faces.Sort((a, b) => a.YPlus.CompareTo(b.YPlus));
        double mean = faces.Average(f => f.YPlus);
        if (Math.Abs(faces[^1].YPlus - yPlusMax) > 1e-4 * Math.Abs(yPlusMax) || Math.Abs(mean - yPlusMean) > 1e-4 * Math.Abs(yPlusMean))
            throw new ContractError("CFD-HARVEST-COLUMNS", string.Create(CultureInfo.InvariantCulture,
                $"{name} y+ max {faces[^1].YPlus:G6} and mean {mean:G6} are not yPlus.dat's {yPlusMax:G6} and {yPlusMean:G6}: not the same wall field."));
        double below = 0;
        foreach (var (yPlus, area) in faces)
        {
            below += area;
            if (below >= 0.95 * total) return yPlus;
        }
        return faces[^1].YPlus;
    }

    private static double ParseWallShearStressTime(string path)
    {
        var (headers, rows) = ParseWhitespaceTable(path, "wallShearStress.dat");
        int timeIdx = RequireColumn(headers, "Time", "wallShearStress.dat");
        RequireColumn(headers, "patch", "wallShearStress.dat");
        int[] vectors = [RequireColumn(headers, "min", "wallShearStress.dat"), RequireColumn(headers, "max", "wallShearStress.dat")];
        if (rows.Count == 0)
            throw new ContractError("CFD-NO-OUTPUTS", "wallShearStress.dat contains no data rows.");
        if (rows.Any(row => vectors.Any(i => row[i][0] != '(')))
            throw new ContractError("CFD-HARVEST-COLUMNS", "wallShearStress.dat has a row whose min or max is not a vector.");
        return ParseDouble(rows[^1][timeIdx], "wallShearStress.dat", "Time");
    }

    private static FieldEvidenceRecord ParseSurfaceSample(
        string caseDir,
        string fullPath,
        string runId,
        string meshHash,
        bool hasWssFile,
        bool hasTke)
    {
        var (headers, rows) = ParseWhitespaceTable(fullPath, Path.GetFileName(fullPath));
        RequireColumn(headers, "x", Path.GetFileName(fullPath));
        RequireColumn(headers, "y", Path.GetFileName(fullPath));
        RequireColumn(headers, "z", Path.GetFileName(fullPath));

        var fieldCols = headers.Where(kv => kv.Key is not ("x" or "y" or "z")).OrderBy(kv => kv.Value).ToArray();
        if (fieldCols.Length == 0 || rows.Count == 0)
            throw new ContractError("CFD-HARVEST-COLUMNS", $"{Path.GetFileName(fullPath)} missing field columns or sample rows.");

        var ranges = new List<FieldRangeRecord>();
        var fields = new List<string>();
        bool sampleHasWss = false;

        foreach (var (fieldName, idx) in fieldCols)
        {
            fields.Add(fieldName);
            // A scalar column, or the vector components v2512 writes (wallShearStress_x, _y, _z).
            if (string.Equals(fieldName, "wallShearStress", StringComparison.Ordinal) ||
                fieldName.StartsWith("wallShearStress_", StringComparison.Ordinal))
                sampleHasWss = true;

            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            foreach (var row in rows)
            {
                double v = ParseDouble(row[idx], Path.GetFileName(fullPath), fieldName);
                if (v < min) min = v;
                if (v > max) max = v;
            }
            string unit = fieldName is "Cp" or "Cf" ? "dimensionless" : fieldName is "p" or "wallShearStress" ? "Pa" : "SI";
            ranges.Add(new FieldRangeRecord(fieldName, unit, min, max, "sample-range"));
        }

        bool hasWallShearStress = hasWssFile && sampleHasWss;
        string relPath = Path.GetRelativePath(caseDir, fullPath).Replace('\\', '/');
        return CfdRunRecords.Seal(new FieldEvidenceRecord(
            EvidenceId: Guid.NewGuid().ToString("D"),
            RunId: runId,
            ContentHash: "",
            Kind: "surface",
            RelativePath: relPath,
            ArtifactHash: ComputeFileBlake3(fullPath),
            MeshHash: meshHash,
            Fields: fields,
            Association: "face",
            Ranges: ranges,
            ColormapPolicyVersion: "crameri-8.0",
            ReductionTool: "cfdw-harvester",
            ReductionToolVersion: "1.0.0",
            HasWallShearStress: hasWallShearStress,
            SeparationCriterion: null, // nothing here computes one from the wall shear
            HasTurbulentKineticEnergy: hasTke,
            IsTransient: false,
            Timesteps: []));
    }

    // A cell is a word or a vector in brackets.
    private static readonly Regex Cell = new(@"\([^()]*\)|[^\s()]+|[()]", RegexOptions.CultureInvariant);

    /// <summary>
    /// The header and the whole rows. Each row has one cell for each column, and each cell is finite, but for the columns that hold a name (a patch,
    /// a solver, a flag): a row that is cut short is refused, wherever it stands. The rows of 47 stored v2512 cases are so (read 2026-12-30).
    /// </summary>
    private static (Dictionary<string, int> Headers, List<string[]> Rows) ParseWhitespaceTable(string path, string fileName)
    {
        string text = ReadAllTextShared(path);
        var lines = text.Split('\n');
        string? headerLine = null;
        var rows = new List<string[]>();

        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('#'))
            {
                string candidate = line.TrimStart('#').Trim();
                if (candidate.Length > 0) headerLine = candidate;
                continue;
            }
            rows.Add([.. Cell.Matches(line).Select(m => m.Value)]);
        }

        if (headerLine is null)
            throw new ContractError("CFD-HARVEST-COLUMNS", $"{fileName} missing column header line.");

        string[] colNames = headerLine.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var headers = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < colNames.Length; i++)
            headers[colNames[i]] = i;

        bool[] names = [.. colNames.Select(c => c == "patch" || c.EndsWith("_solver", StringComparison.Ordinal) || c.EndsWith("_converged", StringComparison.Ordinal))];
        static bool Finite(string cell) => double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v);
        static bool Whole(string cell) => cell is not ['(', .., ')'] ? Finite(cell)
            : cell[1..^1].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is { Length: 3 } xyz && xyz.All(Finite);
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            if (row.Length != colNames.Length || Enumerable.Range(0, row.Length).Any(i => !names[i] && !Whole(row[i])))
                throw new ContractError("CFD-HARVEST-COLUMNS", string.Create(CultureInfo.InvariantCulture, $"{fileName}: data row {r + 1} is cut short or holds a value that is not a number."));
        }
        return (headers, rows);
    }

    private static int RequireColumn(Dictionary<string, int> headers, string name, string fileName)
    {
        if (!headers.TryGetValue(name, out int idx))
            throw new ContractError("CFD-HARVEST-COLUMNS", $"{fileName} missing required column '{name}'.");
        return idx;
    }

    private static double ParseDouble(string token, string fileName, string col)
    {
        if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
            throw new ContractError("CFD-HARVEST-COLUMNS", $"{fileName} column '{col}' contains non-numeric value '{token}'.");
        return v;
    }

    private static string[] SplitCsvLine(string line) =>
        line.Split(',').Select(part => part.Trim().Trim('"').Trim()).ToArray();

    /// <summary>
    /// The bounding events of a solver log, or null: a scan that did not cover the run cannot say that nothing was bounded (Ruling 383, G-02).
    /// Null comes with the last iteration read when the log stops short of the run's last iteration in the files, and alone when there is no
    /// log or when the solver's End line does not follow the last iteration: that line, not the exit code, says that the solver finished. An
    /// iteration counts as read when its ExecutionTime line is there, because a bounding message comes before that line.
    /// </summary>
    internal static (int? Count, int? ReadTo) CountTurbulenceBounding(string? solverLog, double lastIteration)
    {
        if (solverLog is null) return (null, null);
        int started = 0, finished = 0, readTo = 0;
        foreach (Match m in IterationRegex.Matches(solverLog))
        {
            if (!m.Groups["n"].Success) (finished, readTo) = (started, m.Index);
            else if (!int.TryParse(m.Groups["n"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out started)) break;
        }
        if (finished == 0 || started != finished || finished != lastIteration) return (null, finished);
        return EndRegex.IsMatch(solverLog, readTo) ? (BoundingRegex.Matches(solverLog).Count, null) : (null, null);
    }

    internal static string? FindLatestPositiveTimeDir(string caseDir)
    {
        double bestTime = 0.0;
        string? bestName = null;
        foreach (string dir in Directory.GetDirectories(caseDir))
        {
            string name = Path.GetFileName(dir);
            if (double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && double.IsFinite(t) && t > bestTime)
            {
                bestTime = t;
                bestName = name;
            }
        }
        return bestName;
    }

    internal static string? FindLatestPostProcessingFile(string caseDir, string objectName, string fileName)
    {
        string objDir = Path.Combine(caseDir, "postProcessing", objectName);
        if (!Directory.Exists(objDir)) return null;
        double bestTime = double.NegativeInfinity;
        string? bestPath = null;
        foreach (string tDir in Directory.GetDirectories(objDir))
        {
            string name = Path.GetFileName(tDir);
            if (!double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) || !double.IsFinite(t))
                continue;
            string candidate = Path.Combine(tDir, fileName);
            if (File.Exists(candidate) && t >= bestTime)
            {
                bestTime = t;
                bestPath = candidate;
            }
        }
        return bestPath;
    }

    /// <summary>Every <c>*.raw</c> file of the latest time directory that has one, in ordinal order; empty when none.</summary>
    private static string[] FindLatestSurfaceSamples(string caseDir, string objectName)
    {
        string objDir = Path.Combine(caseDir, "postProcessing", objectName);
        if (!Directory.Exists(objDir)) return [];
        double bestTime = double.NegativeInfinity;
        string[] bestFiles = [];
        foreach (string tDir in Directory.GetDirectories(objDir))
        {
            string name = Path.GetFileName(tDir);
            if (!double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) || !double.IsFinite(t))
                continue;
            string[] raws = Directory.GetFiles(tDir, "*.raw");
            if (raws.Length > 0 && t >= bestTime)
            {
                bestTime = t;
                bestFiles = raws;
            }
        }
        Array.Sort(bestFiles, StringComparer.Ordinal);
        return bestFiles;
    }

    /// <summary>The object's one <c>*.raw</c> file at exactly this time, or null (none, or not exactly one).</summary>
    private static string? FindSurfaceSampleAt(string caseDir, string objectName, double time)
    {
        string objDir = Path.Combine(caseDir, "postProcessing", objectName);
        if (!Directory.Exists(objDir)) return null;
        foreach (string tDir in Directory.GetDirectories(objDir))
            if (double.TryParse(Path.GetFileName(tDir), NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && t == time)
                return Directory.GetFiles(tDir, "*.raw") is [var only] ? only : null;
        return null;
    }

    /// <summary>
    /// The file opens with a FoamFile header: its first 4 K characters are read, not the field (U at 11.6 M cells is about
    /// 0.5 G characters, and a string ends at 1.07 G, FR-074).
    /// </summary>
    private static bool HasValidFoamHeader(string path)
    {
        if (!File.Exists(path)) return false;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        var head = new char[4096];
        int n = reader.ReadBlock(head, 0, head.Length);
        return n > 0 && head.AsSpan(0, n).IndexOf("FoamFile", StringComparison.Ordinal) >= 0;
    }

    /// <summary>READER-SHARE compliant text reader using explicit FileShare.Read | FileShare.Delete.</summary>
    internal static string ReadAllTextShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>READER-SHARE compliant byte reader using explicit FileShare.Read | FileShare.Delete.</summary>
    internal static byte[] ReadAllBytesShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }
}
