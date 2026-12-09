using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.CfdRun;

public enum SubstrateStepKind { Mesh, CheckMesh, Solve }

public sealed record SubstrateStageResult(
    bool Succeeded,
    string CaseDirectory,
    string HomeDirectory,
    string ControlDictPath,
    string ManifestHash,
    string? ErrorCode = null,
    string? ErrorReason = null);

public sealed record SubstrateStepRequest(
    string RunKey,
    string CaseDirectory,
    string HomeDirectory,
    CfdBackendKind Backend,
    SubstrateStepKind Step,
    IReadOnlyList<string>? TypedArgs = null,
    bool StartFromLatestTime = false,
    TimeSpan? Timeout = null);

/// <summary>
/// One substrate step. <paramref name="PeakRssBytes"/> is read inside the distro (GNU time's ru_maxrss) and is null when
/// it was not recorded, never 0. The mesh fields come from the checkMesh log, the layer field and the polyMesh.
/// </summary>
public sealed record SubstrateProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool Cancelled,
    bool TimedOut,
    long DurationMs,
    int Ranks = 1,
    double CpuSeconds = 0.0,
    long? PeakRssBytes = null,
    MeshMetrics? ObservedMeshMetrics = null,
    CheckMeshSummary? CheckMesh = null,
    LayerCoverage? WingLayers = null,
    double? WingPatchAreaSquareMeters = null);

/// <summary>Processes still alive for a run key. <paramref name="ScanFailed"/>: the scan could not look, so it is never Clean.</summary>
public sealed record OrphanScanResult(string RunKey, IReadOnlyList<int> SurvivingPids, bool ScanFailed = false)
{
    public bool Clean => !ScanFailed && SurvivingPids.Count == 0;
}

public sealed record SubstrateCancelResult(
    bool SubstrateKillSent,
    bool TreeKillEscalated,
    long WaitDurationMs,
    OrphanScanResult OrphanScan);

/// <summary>
/// Execution substrate contract for Area 5 CFD runs (docs/design/cfd-run-pipeline.md §7.2).
/// Real host runs execute through <see cref="LocalCfdRunSubstrate"/> + <see cref="SolverLauncher"/> (M1-M8);
/// tests inject a deterministic substrate without claiming live solver receipts.
/// </summary>
public interface ICfdRunSubstrate
{
    Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct);

    /// <summary>
    /// Stages the text files and the binary geometry (the wing STL). The default stages the text files, then writes each
    /// binary file beneath the staged case directory; a substrate that stages elsewhere overrides it.
    /// </summary>
    async Task<SubstrateStageResult> StageCaseAsync(
        TypedCaseModel model,
        IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, byte[]> binaryFiles,
        CancellationToken ct)
    {
        var stage = await StageCaseAsync(model, files, ct).ConfigureAwait(false);
        if (!stage.Succeeded) return stage;
        foreach (var (rel, bytes) in binaryFiles)
        {
            string full = LocalCfdRunSubstrate.SafeCasePath(stage.CaseDirectory, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllBytesAsync(full, bytes, ct).ConfigureAwait(false);
        }
        return stage;
    }

    Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct);
    Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct);
    Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct);
}

/// <summary>
/// Local filesystem staging and M1-M8 launcher substrate backed by <see cref="SolverLauncher"/> and the qualified WSL2
/// distro (ADR-0014). Stages strictly under <c>runs/&lt;runKey&gt;/</c> (M5, never user text) and writes M1 HOME <c>controlDict</c>.
/// Every child runs with the run directory as its working directory and an absolute <c>-case</c>.
/// </summary>
public sealed class LocalCfdRunSubstrate : ICfdRunSubstrate
{
    /// <summary>The qualified distro (Ruling 310 D6, docs/proof/wsl-area5-build).</summary>
    public const string DefaultDistro = RouteCatalogue.DefaultWslDistroName;

    private static readonly Regex ExpansionRatioRe = new(@"expansionRatio\s+([-+0-9.eE]+);", RegexOptions.CultureInvariant);
    private readonly SolverLauncher launcher;
    private readonly IProcessRunner processRunner;
    private readonly SetupOs hostOs;
    private readonly string appDataRoot;
    private readonly string activationPathOrDistro;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> activeRuns = new(StringComparer.Ordinal);

    public LocalCfdRunSubstrate(
        string appDataRoot,
        IProcessRunner? processRunner = null,
        SetupOs? hostOs = null,
        string? activationPathOrDistro = null)
    {
        this.appDataRoot = appDataRoot;
        this.processRunner = processRunner ?? new SystemProcessRunner();
        launcher = new SolverLauncher(appDataRoot, this.processRunner);
        this.hostOs = hostOs ?? (OperatingSystem.IsWindows() ? SetupOs.Windows : SetupOs.Other);
        this.activationPathOrDistro = activationPathOrDistro ?? DefaultDistro;
    }

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
        StageCaseAsync(model, files, new Dictionary<string, byte[]>(StringComparer.Ordinal), ct);

    public Task<SubstrateStageResult> StageCaseAsync(
        TypedCaseModel model,
        IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, byte[]> binaryFiles,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string runKey = model.ComputeCaseKey();
        SolverLauncherPolicy.ValidateRunKey(runKey);

        var prepared = launcher.PrepareExclusiveRunDirectory(runKey);
        foreach (var (relPath, content) in files)
            WriteExclusive(SafeCasePath(prepared.RunDirectory, relPath), Encoding.UTF8.GetBytes(content));
        foreach (var (relPath, bytes) in binaryFiles)
            WriteExclusive(SafeCasePath(prepared.RunDirectory, relPath), bytes);

        string manifestPath = Path.Combine(prepared.RunDirectory, "cfdw-manifest.json");
        string manifestHash = CfdOutputHarvester.ComputeFileBlake3(manifestPath);
        return Task.FromResult(new SubstrateStageResult(
            Succeeded: true,
            CaseDirectory: prepared.RunDirectory,
            HomeDirectory: prepared.HomeDirectory,
            ControlDictPath: prepared.ControlDictPath,
            ManifestHash: manifestHash));
    }

    public async Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        SolverLauncherPolicy.ValidateRunKey(request.RunKey);
        if (request.Backend != CfdBackendKind.OpenFoamEsi)
            throw new ContractError("CFD-BACKEND-UNSUPPORTED",
                $"Backend {request.Backend} is not supported; the only backend is OpenFOAM ESI v2512 in WSL2 (ADR-0014).");

        using var runCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        activeRuns[request.RunKey] = runCts;
        try
        {
            return request.Step switch
            {
                SubstrateStepKind.Mesh => await MeshAsync(request, runCts.Token).ConfigureAwait(false),
                SubstrateStepKind.CheckMesh => await CheckMeshAsync(request, [], runCts.Token).ConfigureAwait(false),
                _ => await RunAppAsync(request, OpenFoamApp.SimpleFoam, request.TypedArgs, runCts.Token).ConfigureAwait(false)
            };
        }
        finally
        {
            activeRuns.TryRemove(request.RunKey, out _);
        }
    }

    /// <summary>blockMesh, then snappyHexMesh -overwrite with the staged STL, then checkMesh; stops at the first failure.</summary>
    private async Task<SubstrateProcessResult> MeshAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        var done = new List<SubstrateProcessResult>();
        foreach (var (app, args) in new (OpenFoamApp, IReadOnlyList<string>?)[] { (OpenFoamApp.BlockMesh, null), (OpenFoamApp.SnappyHexMesh, ["-overwrite"]) })
        {
            var step = await RunAppAsync(request, app, args, ct).ConfigureAwait(false);
            done.Add(step);
            if (step.ExitCode != 0 || step.Cancelled || step.TimedOut) return Combine(done, step);
        }
        var check = await CheckMeshAsync(request, done, ct).ConfigureAwait(false);
        return check;
    }

    private async Task<SubstrateProcessResult> CheckMeshAsync(SubstrateStepRequest request, List<SubstrateProcessResult> before, CancellationToken ct)
    {
        var step = await RunAppAsync(request, OpenFoamApp.CheckMesh, ["-allGeometry", "-allTopology"], ct).ConfigureAwait(false);
        before.Add(step);
        var combined = Combine(before, step);
        if (step.ExitCode != 0 || step.Cancelled || step.TimedOut) return combined;

        CheckMeshSummary summary;
        try { summary = OpenFoamMeshLog.ParseCheckMesh(step.StandardOutput); }
        catch (ContractError) { return combined; }   // no parse -> no metrics -> the pipeline fails closed (MESH-GATE-FAIL)

        LayerCoverage? layers = ReadIfExists(request.CaseDirectory, "0", "nSurfaceLayers") is { } field
            ? OpenFoamMeshLog.ParseLayerField(field)
            : null;
        double? area = ReadIfExists(request.CaseDirectory, "constant", "polyMesh", "boundary") is { } boundary &&
                       ReadIfExists(request.CaseDirectory, "constant", "polyMesh", "faces") is { } faces &&
                       ReadIfExists(request.CaseDirectory, "constant", "polyMesh", "points") is { } points
            ? OpenFoamMeshLog.PatchArea(boundary, faces, points)
            : null;
        double expansion = ReadIfExists(request.CaseDirectory, "system", "snappyHexMeshDict") is { } shm &&
                           ExpansionRatioRe.Match(shm) is { Success: true } er
            ? double.Parse(er.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture)
            : double.NaN;
        return combined with
        {
            ObservedMeshMetrics = BuildMetrics(summary, layers, expansion),
            CheckMesh = summary,
            WingLayers = layers,
            WingPatchAreaSquareMeters = area
        };
    }

    /// <summary>
    /// The gate's view of the mesh. Where checkMesh reports one value for two gate measures, both get the reported value,
    /// which bounds each from the safe side: max skewness over all faces for internal and boundary skewness, and the
    /// minimum cell determinant over all cells for the layer and core determinants. Domain extents are measured from the
    /// mesh (domain box vs the wing patch box, in wing-patch chords). The layer expansion ratio is the configured one.
    /// A missing measure is NaN, which the gate refuses.
    /// </summary>
    internal static MeshMetrics BuildMetrics(CheckMeshSummary s, LayerCoverage? layers, double configuredExpansionRatio)
    {
        double upstream = double.NaN, downstream = double.NaN;
        if (s.WingBounds is { } w && w.MaxX - w.MinX > 0)
        {
            double chord = w.MaxX - w.MinX;
            upstream = (w.MinX - s.DomainBounds.MinX) / chord;
            downstream = (s.DomainBounds.MaxX - w.MaxX) / chord;
        }
        return new MeshMetrics(
            MinCellVolume: s.MinCellVolume,
            InvalidFaces: s.InvalidFaces,
            ZeroAreaFaces: s.ZeroAreaFaces,
            OpenCells: s.OpenCells,
            FailedCheckMeshCount: s.FailedChecks,
            MaxNonOrthogonalityDeg: s.MaxNonOrthogonalityDeg,
            MaxInternalSkewness: s.MaxSkewness,
            MaxBoundarySkewness: s.MaxSkewness,
            MinCellDeterminantLayer: s.MinCellDeterminant,
            MinCellDeterminantCore: s.MinCellDeterminant,
            MinStructuredDeterminant: null,
            MeanStructuredDeterminant: null,
            UpstreamChords: upstream,
            DownstreamChords: downstream,
            LayerExpansionRatio: configuredExpansionRatio,
            LayerCoverage20PlusFraction: layers?.AtLeast20Fraction ?? double.NaN,
            LayerCoverage10PlusFraction: layers?.AtLeast10Fraction ?? double.NaN,
            RegionCoverage: [],
            YPlusMin: null,
            YPlusP95: null,
            YPlusMax: null,
            WallFunctionLayerPoints: null);
    }

    private async Task<SubstrateProcessResult> RunAppAsync(SubstrateStepRequest request, OpenFoamApp app, IReadOnlyList<string>? typedArgs, CancellationToken ct)
    {
        string? wslHome = hostOs == SetupOs.Windows ? SolverLauncherPolicy.ToWslPath(request.HomeDirectory) : null;
        var stepArgs = new List<string>(typedArgs ?? []);
        if (hostOs == SetupOs.Windows && !stepArgs.Contains("-case", StringComparer.Ordinal))
        {
            stepArgs.Add("-case");
            stepArgs.Add(SolverLauncherPolicy.ToWslPath(request.CaseDirectory));
        }
        var cmd = SolverLauncherPolicy.BuildArgv(hostOs, activationPathOrDistro, app, stepArgs, wslHome, measurePeakRss: true);
        var res = await processRunner.RunAsync(new ProcessRunRequest(
            cmd.Executable, cmd.Arguments, request.CaseDirectory, CleanEnvironment(request.HomeDirectory),
            request.Timeout ?? TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(2)), ct).ConfigureAwait(false);
        TryWriteLog(request.CaseDirectory, SolverLauncherPolicy.BinaryName(app), res.StandardOutput + res.StandardError);
        return new SubstrateProcessResult(res.ExitCode, res.StandardOutput, res.StandardError, res.Cancelled, res.TimedOut, res.DurationMs,
            PeakRssBytes: OpenFoamMeshLog.ParsePeakRssBytes(res.StandardError));
    }

    private static SubstrateProcessResult Combine(List<SubstrateProcessResult> steps, SubstrateProcessResult last)
    {
        long? peak = steps.Any(s => s.PeakRssBytes is null) ? null : steps.Max(s => s.PeakRssBytes);
        return last with
        {
            StandardOutput = string.Concat(steps.Select(s => s.StandardOutput)),
            StandardError = string.Concat(steps.Select(s => s.StandardError)),
            DurationMs = steps.Sum(s => s.DurationMs),
            PeakRssBytes = peak
        };
    }

    /// <summary>
    /// Cancel inside the distro: SIGTERM to every process whose command line holds the run key, a bounded wait, then
    /// SIGKILL to any survivor (<see cref="SubstrateCancelResult.TreeKillEscalated"/> is true only then), then a scan.
    /// </summary>
    public async Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct)
    {
        SolverLauncherPolicy.ValidateRunKey(runKey);
        var sw = Stopwatch.StartNew();
        bool killSent = false;
        if (activeRuns.TryGetValue(runKey, out var cts))
        {
            killSent = true;
            try { await cts.CancelAsync().ConfigureAwait(false); }
            catch (ObjectDisposedException) { }
        }

        if (hostOs != SetupOs.Windows)
            return new SubstrateCancelResult(killSent, false, sw.ElapsedMilliseconds, new OrphanScanResult(runKey, [], ScanFailed: true));

        var term = await DistroAsync(["/usr/bin/pkill", "-TERM", "-f", "--", runKey], ct).ConfigureAwait(false);
        killSent |= term.ExitCode == 0;   // pkill: 0 = signalled at least one process, 1 = none matched

        var scan = await WaitForCleanAsync(runKey, boundedWait, ct).ConfigureAwait(false);
        bool escalated = false;
        if (!scan.Clean && !scan.ScanFailed)
        {
            var kill = await DistroAsync(["/usr/bin/pkill", "-KILL", "-f", "--", runKey], ct).ConfigureAwait(false);
            escalated = kill.ExitCode == 0;
            scan = await WaitForCleanAsync(runKey, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
        }
        sw.Stop();
        return new SubstrateCancelResult(killSent, escalated, sw.ElapsedMilliseconds, scan);
    }

    /// <summary>Every process in the distro whose command line holds the run key (<c>ps -eo pid,args</c>).</summary>
    public async Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct)
    {
        SolverLauncherPolicy.ValidateRunKey(runKey);
        ct.ThrowIfCancellationRequested();
        if (hostOs != SetupOs.Windows) return new OrphanScanResult(runKey, [], ScanFailed: true);
        var ps = await DistroAsync(["/usr/bin/ps", "-eo", "pid,args"], ct).ConfigureAwait(false);
        if (ps.ExitCode != 0) return new OrphanScanResult(runKey, [], ScanFailed: true);
        var pids = new List<int>();
        foreach (string line in ps.StandardOutput.Split('\n'))
        {
            if (!line.Contains(runKey, StringComparison.Ordinal) || line.Contains("pkill", StringComparison.Ordinal)) continue;
            string first = line.TrimStart().Split(' ', 2)[0];
            if (int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out int pid)) pids.Add(pid);
        }
        return new OrphanScanResult(runKey, pids);
    }

    private async Task<OrphanScanResult> WaitForCleanAsync(string runKey, TimeSpan wait, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var scan = await ScanOrphansAsync(runKey, ct).ConfigureAwait(false);
            if (scan.Clean || scan.ScanFailed || sw.Elapsed >= wait) return scan;
            await Task.Delay(250, ct).ConfigureAwait(false);
        }
    }

    private Task<ProcessRunResult> DistroAsync(IReadOnlyList<string> argv, CancellationToken ct)
    {
        var args = new List<string> { "-d", activationPathOrDistro, "-u", "root", "-e" };
        args.AddRange(argv);
        Directory.CreateDirectory(appDataRoot);
        return processRunner.RunAsync(new ProcessRunRequest("wsl.exe", args, appDataRoot, CleanEnvironment(appDataRoot),
            TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(2)), ct);
    }

    private IReadOnlyDictionary<string, string> CleanEnvironment(string home)
    {
        string defaultPath = hostOs == SetupOs.Windows ? @"C:\Windows\System32;C:\Windows" : "/usr/bin:/bin:/usr/sbin:/sbin";
        string? winSystemRoot = hostOs == SetupOs.Windows ? SolverLauncher.ResolveWindowsSystemRoot() : null;
        return SolverLauncherPolicy.BuildCleanEnvironment(home, defaultPath, windowsSystemRoot: winSystemRoot);
    }

    /// <summary>A case-relative path under <paramref name="caseDirectory"/>; refuses traversal and rooted paths (M5).</summary>
    internal static string SafeCasePath(string caseDirectory, string relPath)
    {
        if (relPath.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(relPath))
            throw new ContractError("CFD-STAGE-PATH", $"Unsafe relative case path '{relPath}'.");
        return Path.Combine(caseDirectory, relPath.Replace('/', Path.DirectorySeparatorChar));
    }

    private static string? ReadIfExists(string caseDirectory, params string[] parts)
    {
        string path = Path.Combine([caseDirectory, .. parts]);
        if (!File.Exists(path))
            return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void TryWriteLog(string caseDirectory, string app, string text)
    {
        try { File.WriteAllText(Path.Combine(caseDirectory, "log." + app), text); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void WriteExclusive(string path, byte[] bytes)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush(flushToDisk: true);
    }
}
