using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>The FoilDSL profile that governs the section nearest <paramref name="Eta"/> (|η|, root 0 to tip 1).</summary>
public sealed record FlowProfileStation(double Eta, string ProfileId);

/// <summary>
/// One extraction of an OpenFOAM case into a <see cref="FlowArtifactBundle"/>. Every physical input is explicit (no silent
/// defaults): the accepted revision identity, the half span the mesh was built from, the operating point, the ITTC water
/// properties, the reference depth (null when the brief leaves it unknown, which leaves inception speed unknown too), the
/// y+ target of the SimReq, and the profile stations that name the governing section of every pin and slice.
/// </summary>
public sealed record FlowExtractionRequest(
    string CaseDirectory,
    string RunId,
    string AcceptedId,
    string SurfaceHash,
    string MeshHash,
    double HalfSpanMeters,
    double SpeedMps,
    double AlphaDeg,
    double WaterRhoKgPerM3,
    double WaterPvPa,
    double? DepthRefMeters,
    double YPlusLimit,
    IReadOnlyList<FlowProfileStation> ProfileStations,
    string SolverVersion,
    string TurbulenceModel)
{
    public bool IsInSituCheckpoint { get; init; }

    /// <summary>The case's wall treatment; null when the caller does not know it.</summary>
    public WallTreatmentKind? WallTreatment { get; init; }

    /// <summary>The refusal size; it may be lowered (a tighter budget) but never raised above <see cref="FlowArtifactExtractor.MaxBundleBytes"/>.</summary>
    public long MaxBundleBytes { get; init; } = FlowArtifactExtractor.MaxBundleBytes;

    public int StreamlineCount { get; init; } = FlowArtifactExtractor.MinStreamlines;
}

/// <summary>
/// The run-monitor view of an OpenFOAM postProcessing tree: last iteration, residual drop per equation in orders of
/// magnitude (log10 first/last initial residual), the force-coefficient window, and the wall y+ statistics. Every field is
/// null (or empty) when its file is not written yet; nothing is estimated.
/// </summary>
public sealed record FlowRunTelemetry(
    string? LatestSurfaceTime,
    int Iteration,
    IReadOnlyDictionary<string, double> ResidualDropOrders,
    IReadOnlyDictionary<string, double> LatestInitialResiduals,
    double? Cl,
    double? Cd,
    double? ClHalfBand,
    double? CdHalfBand,
    double? ClSlopePerIteration,
    double? YPlusMin,
    double? YPlusMax,
    double? YPlusMean)
{
    /// <summary>The history behind the live curves: the residuals and Cl, Cd by iteration, as written so far.</summary>
    public FlowRunSeries Series { get; init; } = FlowRunSeries.Empty;
}

/// <summary>One curve of the run monitor: a value by iteration, thinned to at most <see cref="FlowRunSeries.MaxPoints"/> points (the last row is always kept).</summary>
public sealed record FlowSeriesLine(string Name, IReadOnlyList<double> Iterations, IReadOnlyList<double> Values);

/// <summary>
/// The live curves' data, read from the files the solver is writing: the initial residual of each equation (the three velocity
/// components as one line, their largest) and the force coefficients. Empty, never estimated, while a file is not written yet.
/// </summary>
public sealed record FlowRunSeries(IReadOnlyList<FlowSeriesLine> Residuals, FlowSeriesLine? Cl, FlowSeriesLine? Cd)
{
    public const int MaxPoints = 400;

    public static readonly FlowRunSeries Empty = new([], null, null);
}

/// <summary>
/// ParaView-free OpenFOAM output extractor (ADR-0016): reads <c>postProcessing/wingSurface</c>, <c>wingYPlus</c>,
/// <c>forceCoeffs</c>, <c>solverInfo</c> and <c>yPlus</c> with delete sharing (READER-SHARE), maps the wall samples onto
/// span/chord coordinates, derives Cp, Cf,x, τ_w and local inception speed, pins the causal hotspots with their exact sample
/// coordinates, cuts spanwise slices, traces RK4 streamlines and finds the Q-criterion tip-vortex cores in the solved velocity
/// sampled near the wing (<see cref="FlowVelocityField"/>; none, with the reason, when the run did not sample it), and seals the
/// result into a content-hashed bundle of at most 35 MB.
/// </summary>
public static class FlowArtifactExtractor
{
    public const long MaxBundleBytes = 35L * 1024 * 1024;
    public const int MinStreamlines = 24;
    public const string BundleExtension = ".cfdflow.json";
    public static readonly IReadOnlyList<double> PresetSliceEtas = [0.00, 0.38, 0.85];
    public const double MaxSliceEta = 0.96;

    private const double StandardAtmospherePa = 101_325.0;
    private const double Gravity = 9.80665;
    private const double BinWidth = 0.02;
    private const int SignedBins = 100;
    private const int ChordSubBins = 10;
    private const double SliceBandHalfWidth = 0.005;
    private const int MaxPinsPerKind = 5;

    /// <summary>
    /// Forward wall flow is a separation only aft of the nose and inboard of the tip edge. On an attached wing the water also runs
    /// forward from the attachment line round the nose and round the tip edge: both 25-knot wing runs of FR-077 had those two regions
    /// and no other (under 2 % of the chord at 3 degrees), and were reported as separated. The attachment line lies on the pressure
    /// side and moves aft with the angle, so that side is let off further back; a reversal behind the nose of the suction side is one.
    /// </summary>
    private const double PressureSideNose = 0.10, SuctionSideNose = 0.02, TipEdgeEta = 0.98;

    /// <inheritdoc cref="PressureSideNose"/>
    internal static bool IsReversed(FlowSurfaceSample s, double? cl) =>
        s.CfX <= 0 && s.XOverC >= (s.IsUpper == cl is not < 0 ? SuctionSideNose : PressureSideNose) && Math.Abs(s.Eta) <= TipEdgeEta;

    // OpenFOAM's wallShearStress function object writes the stress the wall exerts on the fluid, so it points against the near-wall
    // flow; attached flow running aft (+x) therefore has a negative x component and Cf,x = -τx / q. Confirmed on the two attached
    // v2512 wing runs of FR-077: Cf,x > 0 everywhere but the nose and the tip edge.
    private const double WallShearToFlowSign = -1.0;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    // ---------------------------------------------------------------- public surface

    /// <summary>Extracts and seals a bundle; refuses (STU-FLOW-*) on missing inputs or a bundle over the cap.</summary>
    public static FlowArtifactBundle Extract(FlowExtractionRequest request, CancellationToken cancellation = default)
    {
        Validate(request);
        cancellation.ThrowIfCancellationRequested();
        string surfaceDir = LatestTimeDirectoryWith(request.CaseDirectory, "wingSurface", "*.raw")
            ?? throw new ContractError("STU-FLOW-INPUT", "No wing surface sample was found under postProcessing/wingSurface.");
        string timeName = Path.GetFileName(surfaceDir);
        var tables = Directory.GetFiles(surfaceDir, "*.raw").OrderBy(f => f, StringComparer.Ordinal).Select(ReadRaw).ToList();
        var pressure = tables.FirstOrDefault(t => t.Has("Cp") || t.Has("p"))
            ?? throw new ContractError("STU-FLOW-INPUT", "The wing surface sample has no pressure field.");
        var shear = tables.FirstOrDefault(t => t.Has("wallShearStress_x") && t.Has("wallShearStress_y") && t.Has("wallShearStress_z"))
            ?? throw new ContractError("STU-FLOW-INPUT", "The wing surface sample has no wall shear stress; add wallShearStress to the surface sampling.");
        RawTable? yPlusTable = null;
        if (TimeDirectoryMatching(request.CaseDirectory, "wingYPlus", timeName, "*.raw") is { } yDir)
            yPlusTable = Directory.GetFiles(yDir, "*.raw").OrderBy(f => f, StringComparer.Ordinal).Select(ReadRaw).FirstOrDefault(t => t.Has("yPlus"));

        cancellation.ThrowIfCancellationRequested();
        var rawSamples = BuildSamples(request, pressure, shear, yPlusTable);
        var telemetry = ReadTelemetry(request.CaseDirectory, 1);
        var planform = Planform.From(rawSamples, request.HalfSpanMeters);
        double? cl = telemetry.Cl;

        // ADR-0016:54 — preserve exact unsmoothed raw extrema in hotspots and bundle scalars before projecting unstructured
        // gmsh/snappy point clouds onto a regular (eta, x/c) display grid for the 3D viewport and section slicer.
        var pins = Hotspots(request, rawSamples, cl);
        double rawMinCp = rawSamples.Min(s => s.Cp);
        double? rawMinVcrit = rawSamples.Select(s => s.VCritKnots).Min();
        bool rawHasShearReversal = rawSamples.Any(s => IsReversed(s, cl));
        var displaySamples = IsRegularDisplayGrid(rawSamples)
            ? rawSamples
            : ResampleToDisplayGrid(rawSamples, request);
        var slices = PresetSliceEtas.Select(eta => Slice(displaySamples, cl, request.HalfSpanMeters, eta, request.ProfileStations)).ToList();
        cancellation.ThrowIfCancellationRequested();
        var (streamlines, ribbons, fieldSource, fieldNote) =
            TraceField(request, timeName, planform, Math.Max(MinStreamlines, request.StreamlineCount), cancellation);

        var provenance = new FlowArtifactProvenance(request.RunId, request.AcceptedId, request.SurfaceHash, request.MeshHash, timeName,
            request.SolverVersion, request.TurbulenceModel, request.SpeedMps, request.AlphaDeg, request.WaterRhoKgPerM3, request.WaterPvPa,
            request.DepthRefMeters, request.IsInSituCheckpoint);
        var draft = new FlowArtifactBundle("", "", provenance, 0, displaySamples, pins, slices, streamlines, ribbons, cl, telemetry.Cd,
            YPlusP95(yPlusTable), rawMinCp, rawMinVcrit, rawHasShearReversal) { FlowFieldSource = fieldSource, FlowFieldNote = fieldNote, WallTreatment = request.WallTreatment };
        return Seal(draft, request.MaxBundleBytes);
    }

    /// <summary>The spanwise cut at <paramref name="eta"/> in [-0.96, +0.96] from the bundle's own samples (a mirror image when only one side was solved).</summary>
    public static FlowSectionSlice SliceAt(FlowArtifactBundle bundle, double eta, IReadOnlyList<FlowProfileStation> stations)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        var reference = bundle.SurfaceSamples.Where(s => Math.Abs(s.Eta) > 0.05 && Math.Abs(s.Eta) < 0.999).MaxBy(s => Math.Abs(s.Eta))
            ?? throw new ContractError("STU-FLOW-INPUT", "The flow result has no samples away from the root to place a slice.");
        return Slice(bundle.SurfaceSamples, bundle.Cl, Math.Abs(reference.Y / reference.Eta), eta, stations);
    }

    /// <summary>The bundle's canonical UTF-8 JSON (the bytes that are hashed, measured against the cap and written).</summary>
    public static byte[] Serialize(FlowArtifactBundle bundle) => JsonSerializer.SerializeToUtf8Bytes(bundle, JsonOptions);

    /// <summary>
    /// Writes the bundle into <paramref name="directory"/> (beside the project, never inside .cfdw.json) as the immutable,
    /// content-addressed file <c>&lt;BundleId&gt;.cfdflow.json</c>, and returns its path. A new result is a new file, so a write
    /// never replaces a file a reader holds open; writing a bundle that is already there and intact is a no-op. The bytes go to
    /// a temporary file, are flushed to disk, then moved into place.
    /// </summary>
    public static string WriteBundle(FlowArtifactBundle bundle, string directory)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Verify(bundle, null);
        string dir = Path.GetFullPath(directory);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, bundle.BundleId + BundleExtension);
        if (File.Exists(path) && IsIntactCopy(path, bundle.ContentHash)) return path;
        byte[] bytes = Serialize(bundle);
        string temp = Path.Combine(dir, "." + bundle.BundleId + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81_920, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            // A damaged file under the content name is the only replace; an intact one was returned above.
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        return path;
    }

    private static bool IsIntactCopy(string path, string contentHash)
    {
        try { return string.Equals(ReadBundle(path).ContentHash, contentHash, StringComparison.Ordinal); }
        catch (ContractError) { return false; }
    }

    /// <summary>Reads a bundle with delete sharing and refuses one that is over the cap or whose content hash does not match.</summary>
    public static FlowArtifactBundle ReadBundle(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > MaxBundleBytes)
            throw new ContractError("STU-FLOW-BUNDLE-CAP", "The flow result file is larger than the 35 MB limit.");
        long length = stream.Length;
        FlowArtifactBundle? bundle;
        try { bundle = JsonSerializer.Deserialize<FlowArtifactBundle>(stream, JsonOptions); }
        catch (JsonException) { bundle = null; }
        if (bundle is null) throw new ContractError("STU-FLOW-BUNDLE-HASH", "The flow result file is not a readable flow result.");
        Verify(bundle, length);
        return bundle;
    }

    /// <summary>
    /// The live-tolerant monitor read of the case: a trailing row without its newline (mid-write) is ignored, a file not written
    /// yet leaves its fields null, and the Cl/Cd window is the last <paramref name="windowIterations"/> rows.
    /// </summary>
    public static FlowRunTelemetry ReadTelemetry(string caseDirectory, int windowIterations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caseDirectory);
        int window = Math.Max(1, windowIterations);
        int iteration = 0;
        double? cl = null, cd = null, clBand = null, cdBand = null, clSlope = null;
        FlowSeriesLine? clLine = null, cdLine = null;
        var residualLines = new List<FlowSeriesLine>();
        string? coeffPath = LatestFile(caseDirectory, "forceCoeffs", "coefficient.dat") ?? LatestFile(caseDirectory, "forceCoeffs", "forceCoeffs.dat");
        if (coeffPath is not null)
        {
            var table = ReadLiveTable(coeffPath);
            var time = table.Column("Time");
            var clColumn = table.Column("Cl");
            var cdColumn = table.Column("Cd");
            if (time.Count > 0 && clColumn.Count == time.Count && cdColumn.Count == time.Count)
            {
                iteration = (int)Math.Round(time[^1]);
                cl = clColumn[^1];
                cd = cdColumn[^1];
                int from = Math.Max(0, time.Count - window);
                var clWindow = clColumn.Skip(from).ToArray();
                var cdWindow = cdColumn.Skip(from).ToArray();
                clBand = (clWindow.Max() - clWindow.Min()) / 2;
                cdBand = (cdWindow.Max() - cdWindow.Min()) / 2;
                clSlope = Slope(time.Skip(from).ToArray(), clWindow);
                clLine = Thinned("Cl", time, clColumn);
                cdLine = Thinned("Cd", time, cdColumn);
            }
        }

        var drops = new SortedDictionary<string, double>(StringComparer.Ordinal);
        var latest = new SortedDictionary<string, double>(StringComparer.Ordinal);
        if (LatestFile(caseDirectory, "solverInfo", "solverInfo.dat") is { } infoPath)
        {
            var table = ReadLiveTable(infoPath);
            foreach (string name in table.Columns.Where(c => c.EndsWith("_initial", StringComparison.Ordinal)))
            {
                var values = table.Column(name);
                if (values.Count == 0) continue;
                string equation = name[..^"_initial".Length];
                latest[equation] = values[^1];
                if (values[0] > 0 && values[^1] > 0) drops[equation] = Math.Log10(values[0] / values[^1]);
            }
            residualLines = ResidualLines(table);
        }

        double? yMin = null, yMax = null, yMean = null;
        if (LatestFile(caseDirectory, "yPlus", "yPlus.dat") is { } yPath)
        {
            var table = ReadLiveTable(yPath);
            var min = table.Column("min");
            var max = table.Column("max");
            var mean = table.Column("average");
            if (min.Count > 0 && max.Count > 0 && mean.Count > 0) (yMin, yMax, yMean) = (min[^1], max[^1], mean[^1]);
        }

        string? surfaceTime = LatestTimeDirectoryWith(caseDirectory, "wingSurface", "*.raw") is { } dir ? Path.GetFileName(dir) : null;
        return new FlowRunTelemetry(surfaceTime, iteration, drops, latest, cl, cd, clBand, cdBand, clSlope, yMin, yMax, yMean)
        {
            Series = new FlowRunSeries(residualLines, clLine, cdLine),
        };
    }

    /// <summary>One residual line per equation; a vector's components (Ux, Uy, Uz) are one line, their largest at each iteration.</summary>
    private static List<FlowSeriesLine> ResidualLines(RawTable table)
    {
        var time = table.Column("Time");
        var lines = new List<FlowSeriesLine>();
        if (time.Count == 0) return lines;
        var equations = table.Columns.Where(c => c.EndsWith("_initial", StringComparison.Ordinal)).Select(c => c[..^"_initial".Length]).ToList();
        bool IsComponent(string name) => name.Length > 1 && "xyz".Contains(name[^1]) && equations.Contains(name[..^1] + "x") && equations.Contains(name[..^1] + "y");
        foreach (var group in equations.GroupBy(e => IsComponent(e) ? e[..^1] : e))
        {
            var columns = group.Select(e => table.Column(e + "_initial")).Where(c => c.Count == time.Count).ToList();
            if (columns.Count == 0) continue;
            var values = new List<double>(time.Count);
            for (int i = 0; i < time.Count; i++) values.Add(columns.Max(c => c[i]));
            lines.Add(Thinned(group.Key, time, values));
        }
        return lines;
    }

    /// <summary>Every k-th row so a line has at most <see cref="FlowRunSeries.MaxPoints"/> points, and always the last row.</summary>
    private static FlowSeriesLine Thinned(string name, IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        int stride = Math.Max(1, (int)Math.Ceiling(x.Count / (double)FlowRunSeries.MaxPoints));
        var xs = new List<double>();
        var ys = new List<double>();
        for (int i = 0; i < x.Count; i += stride) { xs.Add(x[i]); ys.Add(y[i]); }
        if (xs[^1] != x[^1]) { xs.Add(x[^1]); ys.Add(y[^1]); }
        return new FlowSeriesLine(name, xs, ys);
    }

    // ---------------------------------------------------------------- sealing

    private static string Hash(FlowArtifactBundle bundle) =>
        Identity.Blake3(Serialize(bundle with { BundleId = "", ContentHash = "", EstimatedDiskBytes = 0 }));

    private static FlowArtifactBundle Seal(FlowArtifactBundle draft, long cap)
    {
        string hash = Hash(draft);
        var bundle = draft with { BundleId = "flow-" + hash[..24], ContentHash = hash };
        long size = Serialize(bundle).LongLength;
        // EstimatedDiskBytes is part of the bytes it measures: iterate to the fixed point (at most a digit-count change or two).
        for (int pass = 0; pass < 4 && bundle.EstimatedDiskBytes != size; pass++)
        {
            bundle = bundle with { EstimatedDiskBytes = size };
            size = Serialize(bundle).LongLength;
        }
        if (bundle.EstimatedDiskBytes != size) throw new InvalidOperationException("bundle size did not settle");
        if (size > cap)
            throw new ContractError("STU-FLOW-BUNDLE-CAP", string.Create(CultureInfo.InvariantCulture,
                $"The flow result would be {size / 1048576.0:0.0} MB, over the {cap / 1048576.0:0.##} MB limit; sample the wing surface more coarsely."));
        return bundle;
    }

    private static void Verify(FlowArtifactBundle bundle, long? fileLength)
    {
        string hash = Hash(bundle);
        bool ok = string.Equals(hash, bundle.ContentHash, StringComparison.Ordinal)
                  && string.Equals(bundle.BundleId, "flow-" + hash[..24], StringComparison.Ordinal)
                  && (fileLength is null || fileLength == bundle.EstimatedDiskBytes);
        if (!ok) throw new ContractError("STU-FLOW-BUNDLE-HASH", "The flow result does not match its content hash; it was changed after it was written.");
    }

    private static void Validate(FlowExtractionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CaseDirectory);
        if (!Directory.Exists(request.CaseDirectory))
            throw new ContractError("STU-FLOW-INPUT", "The simulation folder does not exist.");
        bool finite = double.IsFinite(request.HalfSpanMeters) && request.HalfSpanMeters > 0 && double.IsFinite(request.SpeedMps) && request.SpeedMps > 0
                      && double.IsFinite(request.AlphaDeg) && double.IsFinite(request.WaterRhoKgPerM3) && request.WaterRhoKgPerM3 > 0
                      && double.IsFinite(request.WaterPvPa) && request.WaterPvPa >= 0 && double.IsFinite(request.YPlusLimit) && request.YPlusLimit > 0
                      && (request.DepthRefMeters is null || (double.IsFinite(request.DepthRefMeters.Value) && request.DepthRefMeters.Value > 0));
        if (!finite) throw new ContractError("STU-FLOW-INPUT", "The flow extraction needs a positive span, speed, density, y+ target and depth.");
        if (request.ProfileStations is not { Count: > 0 })
            throw new ContractError("STU-FLOW-INPUT", "The flow extraction needs the profile stations of the accepted revision.");
        if (request.MaxBundleBytes <= 0 || request.MaxBundleBytes > MaxBundleBytes)
            throw new ContractError("STU-FLOW-BUNDLE-CAP", "The flow result limit cannot exceed 35 MB.");
    }

    // ---------------------------------------------------------------- samples

    private static List<FlowSurfaceSample> BuildSamples(FlowExtractionRequest request, RawTable pressure, RawTable shear, RawTable? yPlusTable)
    {
        double q = 0.5 * request.SpeedMps * request.SpeedMps;
        int n = pressure.Rows.Count;
        if (n == 0) throw new ContractError("STU-FLOW-INPUT", "The wing surface sample has no rows.");
        var x = pressure.Column("x");
        var y = pressure.Column("y");
        var z = pressure.Column("z");
        // assume: a `p` column is simpleFoam's kinematic pressure (p/ρ, m²/s²) relative to a far-field reference of 0, so Cp = p / (U²/2).
        // Confirm against the case's freestreamPressure boundary; a nonzero reference shifts every Cp and every inception speed.
        var cp = pressure.Has("Cp") ? pressure.Column("Cp") : pressure.Column("p").Select(p => p / q).ToList();

        var shearX = ReadMapped(pressure, shear, "wallShearStress_x");
        var shearY = ReadMapped(pressure, shear, "wallShearStress_y");
        var shearZ = ReadMapped(pressure, shear, "wallShearStress_z");
        double?[] yPlus = new double?[n];
        if (yPlusTable is not null)
        {
            var values = ReadMapped(pressure, yPlusTable, "yPlus");
            for (int i = 0; i < n; i++) yPlus[i] = values[i];
        }

        var eta = new double[n];
        for (int i = 0; i < n; i++) eta[i] = Math.Clamp(y[i] / request.HalfSpanMeters, -1.0, 1.0);
        var bin = eta.Select(SignedBin).ToArray();
        // The edges at a point's own span, not its strip's foremost point: across one strip of a swept wing the nose moves by 5 % of a chord.
        var le = new (double Eta, double X)?[SignedBins];
        var te = new (double Eta, double X)?[SignedBins];
        for (int i = 0; i < n; i++)
        {
            if (le[bin[i]] is not { } fore || x[i] < fore.X) le[bin[i]] = (eta[i], x[i]);
            if (te[bin[i]] is not { } aft || x[i] > aft.X) te[bin[i]] = (eta[i], x[i]);
        }
        var xc = new double[n];
        for (int i = 0; i < n; i++)
        {
            double nose = EdgeAt(le, bin[i], eta[i]), chord = EdgeAt(te, bin[i], eta[i]) - nose;
            xc[i] = chord > 0 ? Math.Clamp((x[i] - nose) / chord, 0, 1) : 0;
        }
        // Upper or lower: above or below the mid-height of the strip's chord sub-bin (the local mean line).
        var zMin = new Dictionary<int, double>();
        var zMax = new Dictionary<int, double>();
        int Key(int i) => bin[i] * ChordSubBins + Math.Min(ChordSubBins - 1, (int)(xc[i] * ChordSubBins));
        for (int i = 0; i < n; i++)
        {
            int key = Key(i);
            zMin[key] = zMin.TryGetValue(key, out double lo) ? Math.Min(lo, z[i]) : z[i];
            zMax[key] = zMax.TryGetValue(key, out double hi) ? Math.Max(hi, z[i]) : z[i];
        }

        double? headroom = request.DepthRefMeters is { } depth
            ? StandardAtmospherePa + request.WaterRhoKgPerM3 * Gravity * depth - request.WaterPvPa
            : null;
        var samples = new List<FlowSurfaceSample>(n);
        for (int i = 0; i < n; i++)
        {
            int key = Key(i);
            bool upper = z[i] >= (zMin[key] + zMax[key]) / 2;
            double cfx = WallShearToFlowSign * shearX[i] / q;
            double magnitude = Math.Sqrt(shearX[i] * shearX[i] + shearY[i] * shearY[i] + shearZ[i] * shearZ[i]);
            double tau = Math.Sign(cfx) * request.WaterRhoKgPerM3 * magnitude;
            double? vcrit = headroom is { } h && h > 0 && cp[i] < 0
                ? Math.Sqrt(2 * h / (request.WaterRhoKgPerM3 * -cp[i])) / DisciplinePresets.KnotsToMps
                : null;
            samples.Add(new FlowSurfaceSample(eta[i], xc[i], upper, x[i], y[i], z[i], cp[i], cfx, tau, yPlus[i], vcrit));
        }
        return samples;
    }

    /// <summary>An edge at <paramref name="eta"/>, on the line from its strip's extreme point to the next strip's on that side, on the same half.</summary>
    private static double EdgeAt((double Eta, double X)?[] edge, int strip, double eta)
    {
        var own = edge[strip]!.Value;
        int next = strip + Math.Sign(eta - own.Eta);
        if (next == strip || next < 0 || next >= SignedBins || next < SignedBins / 2 != strip < SignedBins / 2 || edge[next] is not { } other) return own.X;
        return own.X + (eta - own.Eta) * (other.X - own.X) / (other.Eta - own.Eta);
    }

    private static int SignedBin(double eta) => Math.Clamp((int)Math.Floor((eta + 1) / BinWidth), 0, SignedBins - 1);

    /// <summary>The column of <paramref name="source"/> at every point of <paramref name="target"/>: the same row when the tables are one file, otherwise the nearest sample point.</summary>
    private static List<double> ReadMapped(RawTable target, RawTable source, string column)
    {
        if (!source.Has(column)) throw new ContractError("STU-FLOW-INPUT", "A surface sample file has no " + column + " column.");
        var values = source.Column(column);
        if (ReferenceEquals(target, source)) return values;
        var index = new PointIndex(source.Column("x"), source.Column("y"), source.Column("z"));
        var tx = target.Column("x");
        var ty = target.Column("y");
        var tz = target.Column("z");
        var mapped = new List<double>(target.Rows.Count);
        for (int i = 0; i < target.Rows.Count; i++) mapped.Add(values[index.Nearest(tx[i], ty[i], tz[i])]);
        return mapped;
    }

    private static double? YPlusP95(RawTable? yPlusTable)
    {
        if (yPlusTable is null) return null;
        var values = yPlusTable.Column("yPlus");
        if (values.Count == 0) return null;
        List<(double YPlus, double Weight)> faces;
        if (yPlusTable.Has("area_x") && yPlusTable.Has("area_y") && yPlusTable.Has("area_z"))
        {
            var ax = yPlusTable.Column("area_x");
            var ay = yPlusTable.Column("area_y");
            var az = yPlusTable.Column("area_z");
            faces = values.Select((v, i) => (v, Math.Sqrt(ax[i] * ax[i] + ay[i] * ay[i] + az[i] * az[i]))).ToList();
        }
        else
        {
            faces = values.Select(v => (v, 1.0)).ToList();
        }
        faces.Sort((a, b) => a.YPlus.CompareTo(b.YPlus));
        double total = faces.Sum(f => f.Weight);
        double below = 0;
        foreach (var (yPlus, weight) in faces)
        {
            below += weight;
            if (below >= 0.95 * total) return yPlus;
        }
        return faces[^1].YPlus;
    }

    // ---------------------------------------------------------------- hotspots and slices

    private static FlowProfileStation Governing(IReadOnlyList<FlowProfileStation> stations, double eta) =>
        stations.MinBy(s => Math.Abs(s.Eta - Math.Abs(eta)))!;

    private static string SliceCommand(double eta) =>
        string.Create(CultureInfo.InvariantCulture, $"/slice {Math.Clamp(eta, -MaxSliceEta, MaxSliceEta):0.00}");

    /// <summary>Outboard of this |η| a pin's cause is the outer load, which more washout lowers; inboard it is the section shape.</summary>
    internal const double OutboardEta = 0.6;

    /// <summary>Why a y+ pin stages no edit: the wall resolution belongs to the mesh (Ruling 334 T4-1).</summary>
    internal const string MeshNotFoil =
        "This is the mesh's, not a fault in the foil: the near-wall mesh needs refining there."; // COPY-1196

    /// <summary>Behind this x/c an inboard suction peak is the section's thickness, not its nose (Ruling 334 T4-2).</summary>
    // assume: provisional split (Ruling 334 T4-2), staged never run: ahead of 10 % chord a suction peak is the nose's curvature, behind it
    // the thickness's. Confirmed by the hydrofoil lens at the join or by a CFD peak that moves with tc; if wrong, an aft peak stages the
    // wrong thickness edit.
    internal const double NoseRegionXOverC = 0.10;

    internal const string MoreWashout = "/edit washout -0.6deg";
    internal const string ThickerSection = "/edit tc +0.5%";
    internal const string ThinnerSection = "/edit tc -0.5%";

    /// <summary>
    /// The geometry edit a designer would stage for a hotspot, in the slash grammar, and the reason in plain words. The grammar edits
    /// the whole wing (washout moves the tip's twist, tc the root's thickness), so the rule picks by where the hotspot sits:
    /// outboard, its cause is the outer load and more washout lowers it; inboard, a low pressure or a reversal near the nose eases
    /// with a rounder (thicker) nose, a suction peak behind the nose region is the thickness's and eases with a thinner section, and a
    /// reversal near the trailing edge eases with a gentler (thinner) pressure recovery. Steps and splits are provisional (Ruling 334).
    /// </summary>
    internal static (string Command, string Reason) SuggestedEdit(double eta, double xOverC, bool reversal)
    {
        if (Math.Abs(eta) >= OutboardEta)
            return (MoreWashout, "More washout may lower the load on the outer wing. At the same lift, the inner wing carries more."); // COPY-1180
        if (reversal && xOverC >= 0.5)
            return (ThinnerSection, "A thinner section eases the pressure rise toward the trailing edge."); // COPY-1181
        if (reversal)
            return (ThickerSection, ForwardReversalReason);
        if (xOverC > NoseRegionXOverC)
            return (ThinnerSection, "A suction peak this far back comes mostly from thickness, so a thinner root section may ease it. The peak at the nose can rise."); // COPY-1197
        return (ThickerSection, "A thicker root section has a rounder nose, which can ease the suction peak there."); // COPY-1182
    }

    /// <summary>
    /// The reason line of an inboard wall-shear reversal ahead of mid-chord, its own (the hydrofoil lens's review of Ruling 334 T4-2):
    /// the reversal follows the steep pressure rise behind a sharp suction peak, which a rounder nose softens.
    /// </summary>
    internal const string ForwardReversalReason =
        "A reversal this far forward follows a sharp suction peak. A thicker root section has a rounder nose, which may soften that peak and ease the pressure rise behind it."; // COPY-1198

    /// <summary>
    /// The cavitation pin's title. A negative margin is -Cp_min above the cavitation number on a steady solve: a screen, not a
    /// predicted onset (the hydrofoil lens's review of Ruling 334).
    /// </summary>
    internal static string CavitationTitle(double margin) =>
        margin <= 0 ? "Suction above the cavitation number (screen)" /* COPY-1199 */ : "Lowest cavitation margin";

    private static FlowHotspotPin Pin(string id, string kind, string title, string detail, FlowSurfaceSample at, double value, string unit,
        FlowProfileStation station, string command) =>
        new(id, kind, title, detail, at.Eta, at.XOverC, at.X, at.Y, at.Z, value, unit, station.ProfileId, command) { StationEta = station.Eta };

    /// <summary>
    /// Samples the suction peak may sit on. Positive lift sucks the upper side, negative lift the lower side.
    /// A missing or zero load has no suction side, so every sample stays. A side with no samples falls back to all of them.
    /// </summary>
    private static IReadOnlyList<FlowSurfaceSample> SuctionCandidates(IReadOnlyList<FlowSurfaceSample> samples, double? cl)
    {
        bool? suctionUpper = cl switch
        {
            > 0.0 => true,
            < 0.0 => false,
            _ => null,
        };
        if (suctionUpper is not { } upper) return samples;
        var side = samples.Where(s => s.IsUpper == upper).ToList();
        return side.Count > 0 ? side : samples;
    }

    private static List<FlowHotspotPin> Hotspots(FlowExtractionRequest request, IReadOnlyList<FlowSurfaceSample> samples, double? cl)
    {
        var pins = new List<FlowHotspotPin>();
        var peak = SuctionCandidates(samples, cl).MinBy(s => s.Cp)!;
        var station = Governing(request.ProfileStations, peak.Eta);
        var (peakEdit, peakReason) = SuggestedEdit(peak.Eta, peak.XOverC, reversal: false);
        if (request.DepthRefMeters is { } depth)
        {
            double sigma = (StandardAtmospherePa + request.WaterRhoKgPerM3 * Gravity * depth - request.WaterPvPa)
                           / (0.5 * request.WaterRhoKgPerM3 * request.SpeedMps * request.SpeedMps);
            double margin = sigma - (-peak.Cp);
            string inception = peak.VCritKnots is { } v ? string.Create(CultureInfo.InvariantCulture, $"; inception near {v:0.0} kn") : "";
            pins.Add(Pin("pin-cavitation-1", "cavitation", CavitationTitle(margin),
                string.Create(CultureInfo.InvariantCulture,
                    $"Peak suction -Cp {-peak.Cp:0.000} at span {peak.Eta:0.00}, {peak.XOverC * 100:0}% chord; cavitation number {sigma:0.000} leaves margin {margin:+0.000;-0.000;0.000}{inception}. {peakReason}"),
                peak, margin, "margin", station, peakEdit));
        }
        else
        {
            pins.Add(Pin("pin-suction-peak-1", "suction-peak", "Peak suction",
                string.Create(CultureInfo.InvariantCulture,
                    $"Peak suction -Cp {-peak.Cp:0.000} at span {peak.Eta:0.00}, {peak.XOverC * 100:0}% chord; set a riding depth to screen cavitation. {peakReason}"),
                peak, peak.Cp, "Cp", station, peakEdit));
        }

        // Wall-shear reversal pockets: reversed samples grouped by adjacent span strips, one pin per pocket at its lowest τ_w.
        var reversed = samples.Where(s => IsReversed(s, cl)).OrderBy(s => SignedBin(s.Eta)).ToList();
        var zones = new List<List<FlowSurfaceSample>>();
        foreach (var sample in reversed)
        {
            if (zones.Count > 0 && SignedBin(sample.Eta) - SignedBin(zones[^1][^1].Eta) <= 2) zones[^1].Add(sample);
            else zones.Add([sample]);
        }
        int shearIndex = 0;
        foreach (var zone in zones.OrderBy(z => z.Min(s => s.TauW)).Take(MaxPinsPerKind))
        {
            var worst = zone.MinBy(s => s.TauW)!;
            double e0 = zone.Min(s => s.Eta), e1 = zone.Max(s => s.Eta);
            string where = worst.XOverC >= 0.5 ? "near the trailing edge" : "ahead of mid-chord";
            var (command, reason) = SuggestedEdit(worst.Eta, worst.XOverC, reversal: true);
            pins.Add(Pin($"pin-shear-reversal-{++shearIndex}", "shear-reversal", "Wall-shear reversal",
                string.Create(CultureInfo.InvariantCulture,
                    $"Near-wall flow reverses {where} between span {e0:0.00} and {e1:0.00}; lowest wall shear {worst.TauW:0.00} Pa at {worst.XOverC * 100:0}% chord. {reason}"),
                worst, worst.TauW, "Pa", Governing(request.ProfileStations, worst.Eta), command));
        }

        // Ruling 334 T4-1: a y+ excursion is the mesh's, not the foil's, so no geometry edit addresses it; the pin keeps /slice and says so.
        var wall = samples.Where(s => s.YPlus is { } v && v > request.YPlusLimit).MaxBy(s => s.YPlus!.Value);
        if (wall is not null)
        {
            pins.Add(Pin("pin-yplus-excursion-1", "yplus-excursion", "Wall resolution above target",
                string.Create(CultureInfo.InvariantCulture,
                    $"y+ reaches {wall.YPlus!.Value:0.00} ({WallTreatmentText.Of(request.WallTreatment)}) at span {wall.Eta:0.00}, {wall.XOverC * 100:0}% chord, above the {request.YPlusLimit:0.0} target. {MeshNotFoil}"),
                wall, wall.YPlus.Value, "y+", Governing(request.ProfileStations, wall.Eta), SliceCommand(wall.Eta)));
        }
        return pins;
    }

    private static FlowSectionSlice Slice(IReadOnlyList<FlowSurfaceSample> samples, double? cl, double halfSpan, double eta, IReadOnlyList<FlowProfileStation> stations)
    {
        if (!double.IsFinite(eta) || Math.Abs(eta) > MaxSliceEta)
            throw new ContractError("STU-SLICE-RANGE", "Slice span position must lie within -0.96 to +0.96.");
        if (stations is not { Count: > 0 }) throw new ContractError("STU-FLOW-INPUT", "A slice needs the profile stations of the accepted revision.");
        bool hasPort = samples.Any(s => s.Eta < -1e-9);
        bool mirror = eta < 0 && !hasPort;
        double target = mirror ? -eta : eta;
        var pool = samples.Where(s => target >= 0 ? s.Eta >= -1e-12 : s.Eta <= 1e-12).ToList();
        if (pool.Count == 0) throw new ContractError("STU-FLOW-INPUT", "The flow result has no samples on that side of the wing.");
        double nearest = pool.MinBy(s => Math.Abs(s.Eta - target))!.Eta;
        var band = pool.Where(s => Math.Abs(s.Eta - nearest) <= SliceBandHalfWidth).ToList();
        if (mirror) band = band.Select(s => s with { Y = -s.Y, Eta = -s.Eta }).ToList();
        var upper = band.Where(s => s.IsUpper).OrderBy(s => s.XOverC).ThenBy(s => s.X).ToList();
        var lower = band.Where(s => !s.IsUpper).OrderBy(s => s.XOverC).ThenBy(s => s.X).ToList();
        double chord = band.Max(s => s.X) - band.Min(s => s.X);
        double? minVcrit = band.Where(s => s.VCritKnots is not null).Select(s => (double?)s.VCritKnots!.Value).Min();
        return new FlowSectionSlice(eta, eta * halfSpan, chord, Governing(stations, eta).ProfileId, upper, lower, band.Min(s => s.Cp), minVcrit,
            band.Min(s => s.CfX), band.Any(s => IsReversed(s, cl)));
    }

    // ---------------------------------------------------------------- planform and the solved velocity field

    /// <summary>Leading edge, trailing edge and mean height per |η| strip, read from the wall samples themselves.</summary>
    // simplify: span/chord coordinates come from the sampled faces, not the certified SurfaceView grid; ceiling: planar, unswept-to-moderately-swept
    // wings whose faces fill every 0.02 η strip; upgrade trigger: a swept or strongly anhedral foil where a strip mixes root and tip faces.
    private sealed class Planform
    {
        public required double[] AbsEta { get; init; }
        public required double[] Leading { get; init; }
        public required double[] Trailing { get; init; }
        public required double[] Height { get; init; }
        public required double HalfSpan { get; init; }

        public static Planform From(IReadOnlyList<FlowSurfaceSample> samples, double halfSpan)
        {
            var groups = samples.GroupBy(s => Math.Min(49, (int)Math.Floor(Math.Abs(s.Eta) / BinWidth))).OrderBy(g => g.Key).ToList();
            return new Planform
            {
                AbsEta = groups.Select(g => g.Average(s => Math.Abs(s.Eta))).ToArray(),
                Leading = groups.Select(g => g.Min(s => s.X)).ToArray(),
                Trailing = groups.Select(g => g.Max(s => s.X)).ToArray(),
                Height = groups.Select(g => g.Average(s => s.Z)).ToArray(),
                HalfSpan = halfSpan,
            };
        }

        public double At(double[] values, double absEta)
        {
            if (absEta <= AbsEta[0]) return values[0];
            for (int i = 1; i < AbsEta.Length; i++)
                if (absEta <= AbsEta[i])
                {
                    double t = (absEta - AbsEta[i - 1]) / (AbsEta[i] - AbsEta[i - 1]);
                    return values[i - 1] + t * (values[i] - values[i - 1]);
                }
            return values[^1];
        }

        public double Chord(double absEta) => At(Trailing, absEta) - At(Leading, absEta);
    }

    /// <summary>The run did not sample the velocity near the wing, so there is nothing to trace (Ruling 333 D5).</summary>
    internal const string NoVelocitySampleNote =
        "This run did not sample the water velocity around the wing, so no streamlines or tip vortex are drawn."; // COPY-1193

    internal const string NoCoreNote = "No tip-vortex core was found in the sampled velocity near the tip, so none is drawn."; // COPY-1194

    /// <summary>
    /// Streamlines and tip cores from the solved velocity of the same time as the wall sample (<see cref="FlowVelocityField"/>), or
    /// none, with the reason, when the run did not sample it. Seeds: two rows of <paramref name="count"/>/2 across η -1.1 to +1.1,
    /// 0.15 root chord above and below the local mean height, 0.4 root chord ahead of the foremost leading edge; a seed outside the
    /// sampled boxes draws no line.
    /// </summary>
    private static (List<FlowStreamline3D> Lines, List<FlowVortexRibbon3D> Cores, string? Source, string? Note) TraceField(
        FlowExtractionRequest request, string timeName, Planform planform, int count, CancellationToken cancellation)
    {
        var field = FlowVelocityField.Read(request.CaseDirectory, timeName);
        if (field is null) return ([], [], null, NoVelocitySampleNote);
        double s = planform.HalfSpan, rootChord = planform.Chord(0);
        double x0 = planform.Leading.Min() - 0.4 * rootChord;
        int perRow = (count + 1) / 2;
        var lines = new List<FlowStreamline3D>(count);
        for (int k = 0; k < count; k++)
        {
            int column = k % perRow;
            double seedEta = -1.1 + 2.2 * (column + 0.5) / perRow;
            double z = planform.At(planform.Height, Math.Min(1, Math.Abs(seedEta))) + (k < perRow ? 0.15 : -0.15) * rootChord;
            if (!field.TryVelocity(x0, seedEta * s, z, out _)) continue;
            string id = string.Create(CultureInfo.InvariantCulture, $"streamline-{k + 1:00}");
            lines.Add(field.Trace(id, seedEta, new FlowPoint3D(x0, seedEta * s, z), request.SpeedMps, field.OutletX, cancellation));
        }
        var tip = new FlowPoint3D(planform.At(planform.Trailing, 1), s, planform.At(planform.Height, 1));
        var cores = field.TipCores(tip, cancellation).ToList();
        return (lines, cores, field.Source, cores.Count == 0 ? NoCoreNote : null);
    }

    /// <summary>Uniform-grid nearest-point lookup for mapping one surface sample file onto another's points.</summary>
    private sealed class PointIndex
    {
        private readonly IReadOnlyList<double> xs, ys, zs;
        private readonly double minX, minY, minZ, cell;
        private readonly int reach;
        private readonly Dictionary<(int, int, int), List<int>> cells = [];

        public PointIndex(IReadOnlyList<double> x, IReadOnlyList<double> y, IReadOnlyList<double> z)
        {
            if (x.Count == 0) throw new ContractError("STU-FLOW-INPUT", "A surface sample file has no rows.");
            (xs, ys, zs) = (x, y, z);
            (minX, minY, minZ) = (x.Min(), y.Min(), z.Min());
            double extent = Math.Max(x.Max() - minX, Math.Max(y.Max() - minY, z.Max() - minZ));
            cell = Math.Max(extent / Math.Max(1, Math.Cbrt(x.Count)), 1e-9);
            reach = (int)Math.Ceiling(extent / cell) + 1;
            for (int i = 0; i < x.Count; i++)
            {
                var key = Key(x[i], y[i], z[i]);
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
                list.Add(i);
            }
        }

        private (int, int, int) Key(double x, double y, double z) =>
            ((int)Math.Floor((x - minX) / cell), (int)Math.Floor((y - minY) / cell), (int)Math.Floor((z - minZ) / cell));

        public int Nearest(double x, double y, double z)
        {
            var (cx, cy, cz) = Key(x, y, z);
            int best = -1;
            double bestDistance = double.PositiveInfinity;
            for (int r = 0; r <= reach; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dz = -r; dz <= r; dz++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz))) != r) continue;
                            if (!cells.TryGetValue((cx + dx, cy + dy, cz + dz), out var list)) continue;
                            foreach (int i in list)
                            {
                                double d = (xs[i] - x) * (xs[i] - x) + (ys[i] - y) * (ys[i] - y) + (zs[i] - z) * (zs[i] - z);
                                if (d < bestDistance) (best, bestDistance) = (i, d);
                            }
                        }
                if (best >= 0 && bestDistance <= (r * cell) * (r * cell)) break;
            }
            return best;
        }
    }

    // ---------------------------------------------------------------- files

    private sealed class RawTable
    {
        public required string[] Columns { get; init; }
        public required List<double[]> Rows { get; init; }
        private readonly Dictionary<string, List<double>> cache = new(StringComparer.Ordinal);

        public bool Has(string column) => Array.IndexOf(Columns, column) >= 0;

        /// <summary>The finite values of a column, in row order (a non-numeric cell, such as a solver name, is skipped).</summary>
        public List<double> Column(string column)
        {
            if (cache.TryGetValue(column, out var cached)) return cached;
            int index = Array.IndexOf(Columns, column);
            var values = index < 0 ? [] : Rows.Where(r => index < r.Length && double.IsFinite(r[index])).Select(r => r[index]).ToList();
            cache[column] = values;
            return values;
        }
    }

    private static RawTable ReadRaw(string path)
    {
        var table = ParseTable(path);
        foreach (string axis in new[] { "x", "y", "z" })
            if (!table.Has(axis)) throw new ContractError("STU-FLOW-INPUT", Path.GetFileName(path) + " has no " + axis + " column.");
        int width = table.Columns.Length;
        if (table.Rows.Any(r => r.Length < width || r.Take(width).Any(v => !double.IsFinite(v))))
            throw new ContractError("STU-FLOW-INPUT", Path.GetFileName(path) + " has a row that is not all numbers.");
        return table;
    }

    private static RawTable ReadLiveTable(string path) => ParseTable(path);

    private static RawTable ParseTable(string path)
    {
        string text = ReadShared(path);
        var lines = text.Split('\n');
        // A live file's last line without its newline is a row being written: never parse half a number.
        int count = lines.Length;
        if (count > 0 && !text.EndsWith('\n')) count--;
        string[] header = [];
        var rows = new List<double[]>();
        for (int i = 0; i < count; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('#'))
            {
                string candidate = line.TrimStart('#').Trim();
                if (candidate.Length > 0) header = candidate.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                continue;
            }
            rows.Add(line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(token => double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN).ToArray());
        }
        return new RawTable { Columns = header, Rows = rows };
    }

    /// <summary>
    /// READER-SHARE run-output reader. It shares writes as well as delete because simpleFoam keeps its postProcessing files open for
    /// writing while the run streams; a FileShare.Read|Delete reader is refused by Windows while such a writer holds the file.
    /// </summary>
    internal static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string? TimeDirectoryMatching(string caseDirectory, string objectName, string timeName, string pattern)
    {
        string root = Path.Combine(caseDirectory, "postProcessing", objectName);
        if (!Directory.Exists(root)) return null;
        string exact = Path.Combine(root, timeName);
        if (Directory.Exists(exact) && Directory.GetFiles(exact, pattern).Length > 0) return exact;
        if (!double.TryParse(timeName, NumberStyles.Float, CultureInfo.InvariantCulture, out double target) || !double.IsFinite(target))
            return null;
        foreach (string dir in Directory.GetDirectories(root))
        {
            if (double.TryParse(Path.GetFileName(dir), NumberStyles.Float, CultureInfo.InvariantCulture, out double t)
                && t == target && Directory.GetFiles(dir, pattern).Length > 0)
                return dir;
        }
        return null;
    }

    /// <summary>
    /// Checks whether the raw wall samples already form uniform <c>Math.Round(Eta, 3)</c> chord rows per sheet as required by
    /// the 3D viewport's quad topology stitcher. Structured grids pass unchanged; unstructured gmsh/snappy point clouds are
    /// projected onto a regular <c>(eta, x/c)</c> display grid.
    /// </summary>
    private static bool IsRegularDisplayGrid(IReadOnlyList<FlowSurfaceSample> samples)
    {
        foreach (bool upper in new[] { true, false })
        {
            var rows = samples.Where(s => s.IsUpper == upper).GroupBy(s => Math.Round(s.Eta, 3)).ToList();
            if (rows.Count < 2) return false;
            int minCount = int.MaxValue, maxCount = 0, sparseRows = 0;
            foreach (var row in rows)
            {
                int c = row.Count();
                if (c < 4) sparseRows++;
                if (c < minCount) minCount = c;
                if (c > maxCount) maxCount = c;
            }
            if (minCount < 4 || sparseRows > 0 || maxCount - minCount > 2) return false;
        }
        return true;
    }

    /// <summary>
    /// Projects an unstructured wall point cloud onto a regular <c>(eta, x/c)</c> display grid per sheet (<c>IsUpper</c> / lower)
    /// using local inverse-distance weighting in normalized <c>(eta, x/c)</c> space, so every <c>Math.Round(Eta, 3)</c> row carries
    /// an identical sorted chord grid for the 3D viewport and section slicer.
    /// </summary>
    private static List<FlowSurfaceSample> ResampleToDisplayGrid(IReadOnlyList<FlowSurfaceSample> raw, FlowExtractionRequest request)
    {
        const int halfSpanRows = 25;
        const int chordCols = 24;
        const int neighbors = 6;

        double etaMin = Math.Clamp(raw.Min(s => s.Eta), -1.0, 1.0);
        double etaMax = Math.Clamp(raw.Max(s => s.Eta), -1.0, 1.0);
        if (etaMax - etaMin < 1e-6) return raw.ToList();
        int nEta = etaMin < -0.05 && etaMax > 0.05 ? 2 * halfSpanRows - 1 : halfSpanRows;
        var targetEtas = new double[nEta];
        for (int s = 0; s < nEta; s++)
            targetEtas[s] = Math.Round(etaMin + (etaMax - etaMin) * s / (nEta - 1), 3);
        var targetXcs = new double[chordCols];
        for (int c = 0; c < chordCols; c++)
            targetXcs[c] = 0.5 * (1.0 - Math.Cos(Math.PI * (c + 0.5) / chordCols));

        double etaScale = Math.Max(0.04, (etaMax - etaMin) / (nEta - 1));
        double xcScale = 1.0 / chordCols;
        double? headroom = request.DepthRefMeters is { } depth
            ? StandardAtmospherePa + request.WaterRhoKgPerM3 * Gravity * depth - request.WaterPvPa
            : null;
        var grid = new List<FlowSurfaceSample>(nEta * chordCols * 2);

        foreach (bool upper in new[] { true, false })
        {
            var sheet = raw.Where(s => s.IsUpper == upper).ToList();
            if (sheet.Count == 0) continue;
            // Bucket sheet points into a 2D (eta, xc) grid for fast local neighborhood queries.
            const int gEta = 20, gXc = 12;
            var buckets = new List<int>[gEta, gXc];
            int EtaCell(double e) => Math.Clamp((int)Math.Floor((e - etaMin) / (etaMax - etaMin) * gEta), 0, gEta - 1);
            int XcCell(double x) => Math.Clamp((int)Math.Floor(x * gXc), 0, gXc - 1);
            for (int i = 0; i < sheet.Count; i++)
            {
                int be = EtaCell(sheet[i].Eta), bx = XcCell(sheet[i].XOverC);
                (buckets[be, bx] ??= []).Add(i);
            }

            var topIdx = new int[neighbors];
            var topDist = new double[neighbors];

            for (int s = 0; s < nEta; s++)
            {
                double te = targetEtas[s];
                int ce = EtaCell(te);
                for (int c = 0; c < chordCols; c++)
                {
                    double tx = targetXcs[c];
                    int cx = XcCell(tx);
                    int found = 0;
                    Array.Fill(topDist, double.PositiveInfinity);

                    void Consider(int idx)
                    {
                        var p = sheet[idx];
                        double de = (p.Eta - te) / etaScale;
                        double dx = (p.XOverC - tx) / xcScale;
                        double d2 = de * de + dx * dx;
                        if (found < neighbors)
                        {
                            topIdx[found] = idx;
                            topDist[found] = d2;
                            found++;
                            if (found == neighbors)
                            {
                                // Keep worst at index 0 for quick replacement.
                                int worst = 0;
                                for (int k = 1; k < neighbors; k++) if (topDist[k] > topDist[worst]) worst = k;
                                (topIdx[0], topIdx[worst]) = (topIdx[worst], topIdx[0]);
                                (topDist[0], topDist[worst]) = (topDist[worst], topDist[0]);
                            }
                        }
                        else if (d2 < topDist[0])
                        {
                            topIdx[0] = idx;
                            topDist[0] = d2;
                            int worst = 0;
                            for (int k = 1; k < neighbors; k++) if (topDist[k] > topDist[worst]) worst = k;
                            (topIdx[0], topIdx[worst]) = (topIdx[worst], topIdx[0]);
                            (topDist[0], topDist[worst]) = (topDist[worst], topDist[0]);
                        }
                    }

                    for (int r = 0; r <= Math.Max(gEta, gXc); r++)
                    {
                        int e0 = Math.Max(0, ce - r), e1 = Math.Min(gEta - 1, ce + r);
                        int x0 = Math.Max(0, cx - r), x1 = Math.Min(gXc - 1, cx + r);
                        for (int be = e0; be <= e1; be++)
                            for (int bx = x0; bx <= x1; bx++)
                            {
                                if (r > 0 && be > ce - r && be < ce + r && bx > cx - r && bx < cx + r) continue;
                                if (buckets[be, bx] is not { } list) continue;
                                foreach (int idx in list) Consider(idx);
                            }
                        if (found == neighbors && r >= 1) break;
                    }

                    double wSum = 0, xSum = 0, zSum = 0, cpSum = 0, cfSum = 0, tauSum = 0, ySum = 0, yWSum = 0;
                    for (int k = 0; k < found; k++)
                    {
                        var p = sheet[topIdx[k]];
                        double w = 1.0 / (topDist[k] + 1e-10);
                        wSum += w;
                        xSum += w * p.X;
                        zSum += w * p.Z;
                        cpSum += w * p.Cp;
                        cfSum += w * p.CfX;
                        tauSum += w * p.TauW;
                        if (p.YPlus is { } yp) { ySum += w * yp; yWSum += w; }
                    }
                    double cp = cpSum / wSum;
                    double? vcrit = headroom is { } h && h > 0 && cp < 0
                        ? Math.Sqrt(2 * h / (request.WaterRhoKgPerM3 * -cp)) / DisciplinePresets.KnotsToMps
                        : null;
                    grid.Add(new FlowSurfaceSample(te, tx, upper, xSum / wSum, te * request.HalfSpanMeters, zSum / wSum,
                        cp, cfSum / wSum, tauSum / wSum, yWSum > 0 ? ySum / yWSum : null, vcrit));
                }
            }
        }
        return grid;
    }

    private static string? LatestTimeDirectoryWith(string caseDirectory, string objectName, string pattern)
    {
        string root = Path.Combine(caseDirectory, "postProcessing", objectName);
        if (!Directory.Exists(root)) return null;
        string? best = null;
        double bestTime = double.NegativeInfinity;
        foreach (string dir in Directory.GetDirectories(root))
        {
            if (!double.TryParse(Path.GetFileName(dir), NumberStyles.Float, CultureInfo.InvariantCulture, out double t) || !double.IsFinite(t)) continue;
            if (t >= bestTime && Directory.GetFiles(dir, pattern).Length > 0) (best, bestTime) = (dir, t);
        }
        return best;
    }

    private static string? LatestFile(string caseDirectory, string objectName, string fileName) =>
        LatestTimeDirectoryWith(caseDirectory, objectName, fileName) is { } dir ? Path.Combine(dir, fileName) : null;

    private static double? Slope(double[] x, double[] y)
    {
        if (x.Length < 2) return null;
        double mx = x.Average(), my = y.Average(), sxx = 0, sxy = 0;
        for (int i = 0; i < x.Length; i++)
        {
            sxx += (x[i] - mx) * (x[i] - mx);
            sxy += (x[i] - mx) * (y[i] - my);
        }
        return sxx > 0 ? sxy / sxx : null;
    }
}
