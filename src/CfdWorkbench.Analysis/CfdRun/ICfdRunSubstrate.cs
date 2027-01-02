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

/// <summary>The steps a substrate runs. <see cref="SampleFlow"/> samples a converged wing run's velocity (<see cref="FlowFieldSampling"/>).</summary>
/// <summary><c>Rebuild</c> puts the last written time of a parallel solve that was stopped together again (reconstructPar); only the node in Azure asks for it, after its deadline.</summary>
public enum SubstrateStepKind { Mesh, CheckMesh, Solve, SampleFlow, Rebuild }

public sealed record SubstrateStageResult(
    bool Succeeded,
    string CaseDirectory,
    string HomeDirectory,
    string ControlDictPath,
    string ManifestHash,
    string? ErrorCode = null,
    string? ErrorReason = null);

/// <summary>One step to run. <paramref name="RootChordMeters"/> is the chord a mesh step reports the domain extents in: the wing's largest section chord (Ruling 383, G-09; the name is older), or a section case's own; without
/// it they are not measured and the gate refuses the mesh.</summary>
public sealed record SubstrateStepRequest(
    string RunKey,
    string CaseDirectory,
    string HomeDirectory,
    CfdBackendKind Backend,
    SubstrateStepKind Step,
    IReadOnlyList<string>? TypedArgs = null,
    bool StartFromLatestTime = false,
    TimeSpan? Timeout = null,
    double? RootChordMeters = null);

/// <summary>
/// One substrate step. <paramref name="PeakRssBytes"/> is read inside the distro (GNU time's ru_maxrss) and, like <paramref name="CpuSeconds"/>, is null when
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
    double? CpuSeconds = null,
    long? PeakRssBytes = null,
    MeshMetrics? ObservedMeshMetrics = null,
    CheckMeshSummary? CheckMesh = null,
    WallLayerReport? WingLayers = null,
    double? WingPatchAreaSquareMeters = null,
    string? FailureReason = null,
    // The code of the refusal that FailureReason words; the lean and the worst places of a mesh that was still in memory (FR-374).
    string? FailureCode = null,
    CfdCellLean? CellLean = null,
    IReadOnlyList<MeshMeasurePlace>? MeshPlaces = null);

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

    /// <summary>
    /// The processor cores the solver's distro has (<c>nproc</c>), or null when they could not be read. The default is null, so a
    /// substrate that does not run a solver (a stub) is never refused for its core count (FR-079).
    /// </summary>
    Task<int?> ReadCoreCountAsync(CancellationToken ct) => Task.FromResult<int?>(null);

    Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct);
    Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct);
    Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct);

    /// <summary>The scan after a run's last step, before its log says that it ended. The distro is warm then, so a product substrate gives it the limit of a Stop's call.</summary>
    Task<OrphanScanResult> ScanEndedRunAsync(string runKey, CancellationToken ct) => ScanOrphansAsync(runKey, ct);

    /// <summary>The distro the steps run in, which the start line of a run records; null for a substrate that has none.</summary>
    string? DistroName { get; }

    /// <summary>The folder under which only one run may go on (FR-212); null for a substrate that solves nothing.</summary>
    string? RunsRoot => null;

    /// <summary>Where the steps ran, when that was not this computer; the row keeps it, and the steps' own times count. Null for a local run.</summary>
    CfdExecution? Execution => null;
}

/// <summary>
/// Local filesystem staging and M1-M8 launcher substrate backed by <see cref="SolverLauncher"/> and the qualified WSL2
/// distro (ADR-0014). Stages strictly under <c>runs/&lt;runKey&gt;/</c> (M5, never user text) and writes M1 HOME <c>controlDict</c>.
/// Every child runs with the run directory as its working directory and an absolute <c>-case</c>.
/// </summary>
public sealed class LocalCfdRunSubstrate : ICfdRunSubstrate
{
    /// <summary>The bounded wait of a Stop: for the host process to end after the kills, then for the run's processes before KILL (Ruling 385 D7).</summary>
    public static readonly TimeSpan StopWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The longest one distro call of a Stop (TERM, KILL, a scan) may hold up the step after it: a distro that does not answer must not keep
    /// the run alive. The sum for a distro that answers none of them is in docs/design/cfd-run-pipeline.md, section 7.2.
    /// </summary>
    private static readonly TimeSpan StopCallLimit = TimeSpan.FromSeconds(2);

    private readonly SolverLauncher launcher;
    private readonly IProcessRunner processRunner;
    private readonly SetupOs hostOs;
    private readonly string appDataRoot;
    private readonly string activationPathOrDistro;
    private readonly string runsRoot;
    private readonly bool insideLinux;
    /// <summary>The runs whose stopped step already took a TERM, so the cancel that follows goes on to the wait and the scan.</summary>
    private readonly ConcurrentDictionary<string, bool> termTaken = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, StagedCase> staged = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the files of a case folder must be. <paramref name="Dictionary"/> is there only for one of the product's own meshers; <paramref name="Model"/> is missing for a wing that another computer built.</summary>
    private sealed record StagedCase(TypedCaseModel? Model, string? Dictionary, string? FoilHash);

    public LocalCfdRunSubstrate(
        string appDataRoot,
        IProcessRunner? processRunner = null,
        SetupOs? hostOs = null,
        string? activationPathOrDistro = null,
        string? runsRoot = null,
        bool insideLinux = false)
    {
        this.appDataRoot = appDataRoot;
        this.insideLinux = insideLinux;   // the computer of a burst run: the steps start with no distro around them
        this.runsRoot = runsRoot ?? appDataRoot;
        // In an armed test harness with no live opt-in, the real runner refuses every process (RealSolverGuard, Ruling 345 item 6).
        this.processRunner = processRunner ?? RealSolverGuard.Runner();
        launcher = new SolverLauncher(appDataRoot, this.processRunner);
        this.hostOs = hostOs ?? (OperatingSystem.IsWindows() ? SetupOs.Windows : SetupOs.Other);
        // A caller on a real host names the distro it resolved (the factory, cfd-run); unnamed, it is the one the setup imports.
        this.activationPathOrDistro = activationPathOrDistro ?? RouteCatalogue.WslDistroName;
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
        staged[Path.GetFullPath(prepared.RunDirectory)] = new StagedCase(model, StructuredCase.Meshes(model.EffectiveMesh.Mesher) ? StructuredCase.BuildDict(model) : null,
            binaryFiles.TryGetValue(StructuredCase.FoilPath, out byte[]? wing) ? Identity.Blake3(wing) : null);

        string manifestPath = Path.Combine(prepared.RunDirectory, "cfdw-manifest.json");
        string manifestHash = CfdOutputHarvester.ComputeFileBlake3(manifestPath);
        return Task.FromResult(new SubstrateStageResult(
            Succeeded: true,
            CaseDirectory: prepared.RunDirectory,
            HomeDirectory: prepared.HomeDirectory,
            ControlDictPath: prepared.ControlDictPath,
            ManifestHash: manifestHash));
    }

    /// <summary>
    /// For the computer of a burst run alone, which gets its case as files: the wing of <paramref name="caseDirectory"/> is this dictionary and this foil. The
    /// caller read both, and compared every file of the case with its size and SHA-256 in the sealed request, before it calls this. The mesh step still holds
    /// the files of the folder against them. A folder that is there is no reason to call it, and no other program may.
    /// </summary>
    internal void TakeVerifiedWing(string caseDirectory, byte[] dictionary, byte[] foil)
    {
        if (!insideLinux || !staged.TryAdd(Path.GetFullPath(caseDirectory), new StagedCase(null, Encoding.UTF8.GetString(dictionary), Identity.Blake3(foil))))
            throw new InvalidOperationException("A verified wing is taken once, and on the computer of a burst run alone.");
    }

    public async Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        SolverLauncherPolicy.ValidateRunKey(request.RunKey);
        if (request.Backend != CfdBackendKind.OpenFoamEsi)
            throw new ContractError("CFD-BACKEND-UNSUPPORTED",
                $"Backend {request.Backend} is not supported; the only backend is OpenFOAM ESI v2512 in WSL2 (ADR-0014).");

        var watch = Stopwatch.StartNew();
        try
        {
            return request.Step switch
            {
                SubstrateStepKind.Mesh => await MeshAsync(request, ct).ConfigureAwait(false),
                SubstrateStepKind.CheckMesh => await CheckMeshAsync(request, [], ct).ConfigureAwait(false),
                SubstrateStepKind.SampleFlow => await SampleFlowAsync(request, ct).ConfigureAwait(false),
                SubstrateStepKind.Rebuild => await RunAppAsync(request, OpenFoamApp.ReconstructPar, ["-latestTime"], ct).ConfigureAwait(false),
                _ => File.Exists(Path.Combine(request.CaseDirectory, StructuredCase.DecomposeParDictPath))
                    ? await ParallelSolveAsync(request, ct).ConfigureAwait(false)
                    : await RunAppAsync(request, OpenFoamApp.SimpleFoam, request.TypedArgs, ct).ConfigureAwait(false)
            };
        }
        catch (OperationCanceledException)
        {
            // Cancelled while this process built or read the mesh: the step ends as it does when the solver's process is killed.
            return new SubstrateProcessResult(-1, "", "", Cancelled: true, TimedOut: false, watch.ElapsedMilliseconds);
        }
    }

    /// <summary>
    /// The mesh step. A case with system/meshDict is meshed by cfMesh (Ruling 315): surfaceFeatureEdges writes the .fms
    /// surface with its feature edges, then cartesianMesh. Otherwise blockMesh, then snappyHexMesh -overwrite. Both end in
    /// checkMesh; the step stops at the first failure.
    /// </summary>
    private const string CfMeshTerminated = "Meshing process terminated!";

    /// <summary>cartesianMesh ended with code 0 and no output to look for <see cref="CfMeshTerminated"/> in.</summary>
    private const string CfMeshOutputLost = "The output of cartesianMesh was not captured, so nothing says that its mesh is whole."; // COPY-2013

    private async Task<SubstrateProcessResult> MeshAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        // Whether one of the product's own meshers runs is the staged case's word, never the folder's: a file put there would name another mesher under this run's key.
        if (staged.TryGetValue(Path.GetFullPath(request.CaseDirectory), out var known) && known.Dictionary is { } dictionary)
            return await StructuredMeshAsync(request, dictionary, known.FoilHash, ct).ConfigureAwait(false);
        if (File.Exists(Path.Combine(request.CaseDirectory, StructuredCase.DictPath)))
            return new SubstrateProcessResult(1, "", FileChanged(StructuredCase.DictPath), false, false, 0, FailureReason: FileChanged(StructuredCase.DictPath), FailureCode: FileChangedCode);
        if (File.Exists(Path.Combine(request.CaseDirectory, GmshCase.GeoPath)))
            return await GmshMeshAsync(request, ct).ConfigureAwait(false);
        bool cfMesh = File.Exists(Path.Combine(request.CaseDirectory, "system", "meshDict"));
        (OpenFoamApp, IReadOnlyList<string>?)[] apps = cfMesh
            ?
            [
                (OpenFoamApp.SurfaceFeatureEdges,
                    ["-angle", "30", OpenFoamCaseEmitter.CfMeshSurfacePath, OpenFoamCaseEmitter.CfMeshFeatureSurfacePath]),
                (OpenFoamApp.CartesianMesh, null)
            ]
            : File.Exists(Path.Combine(request.CaseDirectory, "system", "snappyHexMeshDict"))
                ? [(OpenFoamApp.BlockMesh, null), (OpenFoamApp.SnappyHexMesh, ["-overwrite"])]
                // The 2D-section case (Ruling 317): the C-grid is the whole mesh.
                : [(OpenFoamApp.BlockMesh, null)];
        var done = new List<SubstrateProcessResult>();
        foreach (var (app, args) in apps)
        {
            var step = await RunAppAsync(request, app, args, ct).ConfigureAwait(false);
            done.Add(step);
            if (step.ExitCode != 0 || step.Cancelled || step.TimedOut) return Combine(done, step);
            // cartesianMesh can stop early, write an intermediate mesh and still exit 0 (run 43f3fa05).
            if (app == OpenFoamApp.CartesianMesh && string.IsNullOrWhiteSpace(step.StandardOutput)) return Combine(done, step) with { FailureReason = CfMeshOutputLost };
            if (app == OpenFoamApp.CartesianMesh && step.StandardOutput.Contains(CfMeshTerminated, StringComparison.Ordinal))
                return Combine(done, step) with { FailureReason = "cartesianMesh stopped early (\"" + CfMeshTerminated + "\") and wrote an intermediate mesh." };
        }
        WriteMadeRoute(request.CaseDirectory, request.Backend,
            cfMesh ? "cfmesh" : File.Exists(Path.Combine(request.CaseDirectory, "system", "snappyHexMeshDict")) ? "snappy" : "section-cgrid");
        var check = await CheckMeshAsync(request, done, ct).ConfigureAwait(false);
        return check;
    }

    /// <summary>
    /// The Gmsh route (Ruling 315 route b): gmsh meshes the staged .geo (prisms on the wing, tetrahedral core) to MSH 2.2,
    /// gmshToFoam converts it, the patch types are set (gmshToFoam writes every patch as "patch"), then checkMesh. Gmsh
    /// exits non-zero after any error it logs, even when it wrote a mesh, so a non-zero exit stops the step.
    /// </summary>
    private async Task<SubstrateProcessResult> GmshMeshAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        string dir = request.CaseDirectory;
        string msh = Path.Combine(dir, GmshCase.MeshPath);
        string Wsl(string p) => hostOs == SetupOs.Windows ? SolverLauncherPolicy.ToWslPath(p) : p;
        var done = new List<SubstrateProcessResult>();
        var gmsh = await RunAppAsync(request, OpenFoamApp.Gmsh,
            [Wsl(Path.Combine(dir, GmshCase.GeoPath)), "-3", "-format", "msh22", "-o", Wsl(msh)], ct).ConfigureAwait(false);
        done.Add(gmsh);
        if (gmsh.ExitCode != 0 || gmsh.Cancelled || gmsh.TimedOut) return Combine(done, gmsh);
        var convert = await RunAppAsync(request, OpenFoamApp.GmshToFoam, [Wsl(msh)], ct).ConfigureAwait(false);
        done.Add(convert);
        if (convert.ExitCode != 0 || convert.Cancelled || convert.TimedOut) return Combine(done, convert);
        string boundaryPath = Path.Combine(dir, "constant", "polyMesh", "boundary");
        try
        {
            string boundary = ReadIfExists(dir, "constant", "polyMesh", "boundary")
                ?? throw new ContractError("CFD-MESH-PATCHES", "gmshToFoam wrote no constant/polyMesh/boundary.");
            File.WriteAllText(boundaryPath, GmshCase.SetPatchTypes(boundary));
        }
        catch (ContractError e)
        {
            return Combine(done, convert) with { FailureReason = e.Message, FailureCode = e.Code };
        }
        WriteMadeRoute(dir, request.Backend, "gmsh");
        return await CheckMeshAsync(request, done, ct).ConfigureAwait(false);
    }

    private const string FileChangedCode = "CFD-MESH-DICT";

    private static string FileChanged(string path) =>
        $"No mesh was made: {path} in the run's folder is not the file this run wrote. It was changed, replaced or deleted after the start. Start the run again and leave its folder alone."; // COPY-3040

    private const string NoMemory = "No mesh was made: this computer had too little free memory for it. Close other programs, then start the run again."; // COPY-3041

    /// <summary>How long one step may take when its request does not say: an app's, and a mesh that is made inside this program.</summary>
    private static readonly TimeSpan StepTimeout = TimeSpan.FromMinutes(30);

    private static byte[]? ReadStaged(string directory, string path)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(directory, path), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// The product's own routes (FR-057, FR-376): it builds the wing mesh from the staged .foil and the dictionary of the staged case, and writes
    /// constant/polyMesh itself (no mesher app), then checkMesh. A wing the mesh cannot close (CFD-MESH-TIP) fails the step. Both files are first held
    /// against what was staged: the key, the measured wall and the record belong to that case, so no mesh of another is made. The clock's limit is that of
    /// an app. Memory has no limit, since the mesh is made inside this program and .NET sets none for a part of one; the apps have none either. A lack of it is told in words.
    /// </summary>
    private async Task<SubstrateProcessResult> StructuredMeshAsync(SubstrateStepRequest request, string dictionary, string? foilHash, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(request.Timeout ?? StepTimeout);
        var ct = limit.Token;
        string dir = request.CaseDirectory;
        var watch = Stopwatch.StartNew();
        string summary, route;
        MeshReading read;
        try
        {
            if (ReadStaged(dir, StructuredCase.DictPath) is not { } written || !written.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(dictionary)))
                throw new ContractError(FileChangedCode, FileChanged(StructuredCase.DictPath));
            if (ReadStaged(dir, StructuredCase.FoilPath) is not { } source || Identity.Blake3(source) != foilHash)
                throw new ContractError(FileChangedCode, FileChanged(StructuredCase.FoilPath));
            var (mesher, mesh) = await Task.Run(() => StructuredCase.BuildMesh(dictionary, source, ct), ct).ConfigureAwait(false);
            route = CfdCaseIdentity.RouteLabel(mesher);
            read = await Task.Run(() => WingShapeDeviation.InTurn(() => ReadQuality(() => StructuredMeshQuality.Measure(mesh, ct), source), ct), ct).ConfigureAwait(false);
            string poly = Path.Combine(dir, "constant", "polyMesh");
            Directory.CreateDirectory(poly);
            await Task.Run(() => StructuredWingMesh.Write(mesh, name =>
                new StreamWriter(Path.Combine(poly, name), false, new UTF8Encoding(false), 1 << 20) { NewLine = "\n" }, ct), ct).ConfigureAwait(false);
            summary = string.Create(CultureInfo.InvariantCulture,
                $"{route} wing mesh: cells {mesh.Cells} points {mesh.Points} faces {mesh.Faces} stations {mesh.Stations} (wing {mesh.WingStations})\n{read.Log}");
        }
        catch (ContractError e)
        {
            watch.Stop();
            return new SubstrateProcessResult(1, "", e.Message, false, false, watch.ElapsedMilliseconds, FailureReason: e.Message, FailureCode: e.Code);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return new SubstrateProcessResult(-1, "", "", Cancelled: false, TimedOut: true, watch.ElapsedMilliseconds);
        }
        catch (Exception e) when (e is OutOfMemoryException or AggregateException { InnerException: OutOfMemoryException })
        {
            return new SubstrateProcessResult(1, "", NoMemory, false, false, watch.ElapsedMilliseconds, FailureReason: NoMemory);
        }
        watch.Stop();
        WriteMadeRoute(dir, request.Backend, route);
        TryWriteLog(dir, "log.structuredMesh", summary);
        var built = new SubstrateProcessResult(0, summary, "", false, false, watch.ElapsedMilliseconds);
        return await CheckMeshAsync(request, [built], stop).ConfigureAwait(false) with { CellLean = read.Lean, MeshPlaces = read.Places };
    }

    internal readonly record struct MeshReading(CfdCellLean? Lean, IReadOnlyList<MeshMeasurePlace>? Places, string Log);

    /// <summary>
    /// What the mesh in memory says of its own cells. It only adds to the record, so its failure, a lack of memory too, ends no run: the lean is then
    /// "not measured", which stops a winglet and lets another wing go on with that line. A cancel is passed on.
    /// </summary>
    internal static MeshReading ReadQuality(Func<StructuredMeshQuality> measure, byte[] source)
    {
        CfdCellLean? lean = null;
        try
        {
            var quality = measure();
            lean = quality.Lean;
            return new MeshReading(lean, quality.Places(source), "");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new MeshReading(lean, null, $"{(lean is null ? "the lean of the cells was" : "the places of the worst cells were")} not measured: {e.GetType().Name}\n");
        }
    }

    /// <summary>
    /// The parallel solve (a case with system/decomposeParDict, FR-057): decomposePar -force (kept on a restart that already has
    /// processor0), mpirun -np <see cref="StructuredCase.Ranks"/> simpleFoam -parallel (the distro runs as root), then
    /// reconstructPar -latestTime so the harvester and the checkpoint read one case. The result carries simpleFoam's output (the
    /// banner and the residuals), every step's duration, and the rank count.
    /// </summary>
    private async Task<SubstrateProcessResult> ParallelSolveAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        var done = new List<SubstrateProcessResult>();
        static bool Failed(SubstrateProcessResult r) => r.ExitCode != 0 || r.Cancelled || r.TimedOut;
        if (!(request.StartFromLatestTime && Directory.Exists(Path.Combine(request.CaseDirectory, "processor0"))))
        {
            var decompose = await RunAppAsync(request, OpenFoamApp.DecomposePar, ["-force"], ct).ConfigureAwait(false);
            done.Add(decompose);
            if (Failed(decompose)) return Combine(done, decompose);
        }
        string ranks = StructuredCase.Ranks.ToString(CultureInfo.InvariantCulture);
        var solve = await RunAppAsync(request with { Timeout = request.Timeout ?? StructuredCase.SolveTimeout }, OpenFoamApp.MpiRun,
            ["--allow-run-as-root", "-np", ranks, SolverLauncherPolicy.BinaryName(OpenFoamApp.SimpleFoam), "-parallel", .. request.TypedArgs ?? []],
            ct).ConfigureAwait(false);
        done.Add(solve);
        if (!Failed(solve))
        {
            var reconstruct = await RunAppAsync(request, OpenFoamApp.ReconstructPar, ["-latestTime"], ct).ConfigureAwait(false);
            done.Add(reconstruct);
            if (Failed(reconstruct))
                return Combine(done, reconstruct) with { Ranks = StructuredCase.Ranks, FailureReason = ReconstructFailed(reconstruct) };
        }
        long? peak = done.Any(s => s.PeakRssBytes is null) ? null : done.Max(s => s.PeakRssBytes);
        return solve with { DurationMs = done.Sum(s => s.DurationMs), PeakRssBytes = peak, Ranks = StructuredCase.Ranks };
    }

    /// <summary>
    /// Runs one process of a step. A Stop ends it in the order of Ruling 385 D7: TERM in the distro to the run key, then the host process
    /// tree, which the runner kills and waits for. It asks for no write: a stopped run keeps its last complete periodic one.
    /// </summary>
    private async Task<ProcessRunResult> RunStoppableAsync(string runKey, ProcessRunRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var endHost = new CancellationTokenSource();
        var running = processRunner.RunAsync(request, endHost.Token);
        try { return await running.WaitAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (await SignalAsync(runKey, "TERM").ConfigureAwait(false)) termTaken[runKey] = true;
            await endHost.CancelAsync().ConfigureAwait(false);
            return await running.ConfigureAwait(false) with { Cancelled = true };
        }
    }

    /// <summary>
    /// Signals every process in the distro whose command line holds the run key; true when at least one took it. A call that throws is a
    /// signal not sent: the steps after it (the host kill, the scan) still run (G-06).
    /// </summary>
    private async Task<bool> SignalAsync(string runKey, string signal)
    {
        if (hostOs != SetupOs.Windows) return false;
        try
        {
            // pkill: 0 = signalled at least one process, 1 = none matched
            return (await DistroAsync(SignalCall(runKey, signal), CancellationToken.None, StopCallLimit).ConfigureAwait(false)).ExitCode == 0;
        }
        catch (Exception) { return false; }
    }

    private static string[] SignalCall(string runKey, string signal) => ["/usr/bin/pkill", "-" + signal, "-f", "--", runKey];

    /// <summary>FR-114: the solver ended cleanly and reconstructPar did not, so the record names reconstructPar, not the solver.</summary>
    public const string ReconstructFailedFormat = "The solver finished, but rebuilding its result (reconstructPar) failed with code {0}."; // COPY-1310

    private static string ReconstructFailed(SubstrateProcessResult step) =>
        string.Format(CultureInfo.InvariantCulture, ReconstructFailedFormat, step.ExitCode);

    /// <summary>
    /// The velocity sample of a converged wing run (Ruling 334): the solver runs its function objects only (<c>-postProcess</c>) from
    /// <see cref="FlowFieldSampling.DictPath"/> at the latest time, on the decomposed case with the solve's ranks when it has one. Its
    /// log is <c>log.flowFieldSample</c>, so the solve's own log stays as it was.
    /// </summary>
    private async Task<SubstrateProcessResult> SampleFlowAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        string[] sample = ["-postProcess", "-dict", FlowFieldSampling.DictPath, "-latestTime"];
        var bounded = request with { Timeout = request.Timeout ?? FlowFieldSampling.Timeout };
        bool decomposed = File.Exists(Path.Combine(request.CaseDirectory, StructuredCase.DecomposeParDictPath))
                          && Directory.Exists(Path.Combine(request.CaseDirectory, "processor0"));
        if (!decomposed) return await RunAppAsync(bounded, OpenFoamApp.SimpleFoam, sample, ct, "flowFieldSample").ConfigureAwait(false);
        var step = await RunAppAsync(bounded, OpenFoamApp.MpiRun,
            ["--allow-run-as-root", "-np", StructuredCase.Ranks.ToString(CultureInfo.InvariantCulture), SolverLauncherPolicy.BinaryName(OpenFoamApp.SimpleFoam), "-parallel", .. sample],
            ct, "flowFieldSample").ConfigureAwait(false);
        return step with { Ranks = StructuredCase.Ranks };
    }

    private async Task<SubstrateProcessResult> CheckMeshAsync(SubstrateStepRequest request, List<SubstrateProcessResult> before, CancellationToken ct)
    {
        // -writeFields (cellDeterminant) writes 0/cellDeterminant, which splits the determinant by layer and core cells (R2).
        var step = await RunAppAsync(request, OpenFoamApp.CheckMesh,
            ["-allGeometry", "-allTopology", "-writeFields", "(cellDeterminant)"], ct).ConfigureAwait(false);
        before.Add(step);
        var combined = Combine(before, step);
        if (step.ExitCode != 0 || step.Cancelled || step.TimedOut) return combined;

        CheckMeshSummary summary;
        try { summary = OpenFoamMeshLog.ParseCheckMesh(step.StandardOutput); }
        catch (ContractError) { return combined; }   // no parse -> no metrics -> the pipeline fails closed (MESH-GATE-FAIL)

        // Reading the mesh back only reads, so a cancel does not wait for it.
        return await Task.Run(() => Measure(request.CaseDirectory, combined, summary, request.RootChordMeters), ct).WaitAsync(ct).ConfigureAwait(false);
    }

    internal static SubstrateProcessResult Measure(string dir, SubstrateProcessResult combined, CheckMeshSummary summary, double? rootChord)
    {
        // Streamed from disk: read whole into strings, the 11.6 M-cell faces file (1.23 GB) threw an OverflowException (FR-074).
        PolyMeshData? poly = ReadPolyMesh(Path.Combine(dir, "constant", "polyMesh"));
        WallLayerReport? layers = poly is null ? null : PolyMeshProbe.MeasureWallLayers(poly, ReadIfExists(dir, "0", "cellDeterminant"));
        double? area = poly is null ? null : OpenFoamMeshLog.PatchArea(poly);
        string stlPath = Path.Combine(dir, "constant", "triSurface", "wing.stl");
        WingGeometryDeviation? geometry = File.Exists(stlPath) && area is { } a && summary.WingBounds is { } w
            ? Deviation(CfMeshSurface.Geometry(ReadAllBytesShared(stlPath)), a, w)
            : null;
        return combined with
        {
            ObservedMeshMetrics = BuildMetrics(summary, layers, geometry, rootChord),
            CheckMesh = summary,
            WingLayers = layers,
            WingPatchAreaSquareMeters = area
        };
    }

    /// <summary>R5: the meshed wing patch (area, checkMesh bounding box) against the staged STL.</summary>
    internal static WingGeometryDeviation? Deviation(WingStlGeometry stl,
        double patchArea, (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) box)
    {
        double[] gaps =
        [
            Math.Abs(box.MinX - stl.MinX), Math.Abs(box.MinY - stl.MinY), Math.Abs(box.MinZ - stl.MinZ),
            Math.Abs(box.MaxX - stl.MaxX), Math.Abs(box.MaxY - stl.MaxY), Math.Abs(box.MaxZ - stl.MaxZ)
        ];
        if (!double.IsFinite(patchArea) || !gaps.All(double.IsFinite)) return null;
        return new WingGeometryDeviation(patchArea, stl.HalfWettedAreaSquareMeters,
            (patchArea - stl.HalfWettedAreaSquareMeters) / stl.HalfWettedAreaSquareMeters, gaps.Max());
    }

    /// <summary>
    /// The gate's view of the mesh (Ruling 315). checkMesh gives validity, non-orthogonality, skewness (one value bounds
    /// internal and boundary from the safe side), face weight and the failed checks by name. The mesh itself gives the
    /// layers, the measured expansion ratio (p95 over the wing's columns), the regions and the determinant split by layer
    /// and core cells (PolyMeshProbe); without the per-cell field the split is "not computed" and both stay NaN, never
    /// the same global minimum. Domain extents are the X gaps from the wing patch box to the domain
    /// box, in the wing's largest section chord (Rulings 375 and 383): the patch box's X extent grows with sweep and is no chord. A missing
    /// measure is NaN or null, which the gate refuses.
    /// </summary>
    internal static MeshMetrics BuildMetrics(CheckMeshSummary s, WallLayerReport? layers, WingGeometryDeviation? geometry, double? rootChord)
    {
        double upstream = double.NaN, downstream = double.NaN;
        if (s.WingBounds is { } w && rootChord is { } chord && double.IsFinite(chord) && chord > 0)
        {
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
            MinFaceWeight: s.MinFaceWeight,
            FailedCheckNames: s.FailedCheckNames,
            DeterminantSplitComputed: layers?.DeterminantSplitComputed ?? false,
            Geometry: geometry);
    }

    private async Task<SubstrateProcessResult> RunAppAsync(SubstrateStepRequest request, OpenFoamApp app, IReadOnlyList<string>? typedArgs, CancellationToken ct,
        string? logName = null)
    {
        string? wslHome = hostOs == SetupOs.Windows ? SolverLauncherPolicy.ToWslPath(request.HomeDirectory) : null;
        var stepArgs = new List<string>(typedArgs ?? []);
        // Gmsh is not an OpenFOAM app and has no -case; its paths are absolute WSL paths.
        if (hostOs == SetupOs.Windows && app != OpenFoamApp.Gmsh && !stepArgs.Contains("-case", StringComparer.Ordinal))
        {
            stepArgs.Add("-case");
            stepArgs.Add(SolverLauncherPolicy.ToWslPath(request.CaseDirectory));
        }
        var cmd = insideLinux
            ? SolverLauncherPolicy.InsideLinux(SolverLauncherPolicy.BuildArgv(SetupOs.Windows, activationPathOrDistro, app, stepArgs, wslHome ?? request.HomeDirectory, measurePeakRss: true))
            : SolverLauncherPolicy.BuildArgv(hostOs, activationPathOrDistro, app, stepArgs, wslHome, measurePeakRss: true);
        string log = "log." + (logName ?? SolverLauncherPolicy.BinaryName(app));
        var res = await RunStoppableAsync(request.RunKey, new ProcessRunRequest(
            cmd.Executable, cmd.Arguments, request.CaseDirectory, CleanEnvironment(request.HomeDirectory),
            request.Timeout ?? StepTimeout, StopWait, Path.Combine(request.CaseDirectory, log)), ct).ConfigureAwait(false);
        // The log arrived line by line; now it is written whole, with the error output. A lost output keeps what arrived, and the errors follow it.
        TryWriteLog(request.CaseDirectory, log, res.StandardOutput + res.StandardError, append: res.StandardOutput.Length == 0);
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
    /// The end of a Stop or a time limit, after the step has ended: TERM in the distro unless the stopped step's own was taken, scans until
    /// nothing holds the run key or the bounded wait is over, then KILL to any survivor (<see cref="SubstrateCancelResult.TreeKillEscalated"/>
    /// is true only then) and scans again.
    /// </summary>
    public async Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct)
    {
        SolverLauncherPolicy.ValidateRunKey(runKey);
        var sw = Stopwatch.StartNew();
        bool killSent = termTaken.TryRemove(runKey, out _) || await SignalAsync(runKey, "TERM").ConfigureAwait(false);
        var scan = await WaitForCleanAsync(runKey, boundedWait, ct).ConfigureAwait(false);
        bool escalated = false;
        if (!scan.Clean)
        {
            escalated = await SignalAsync(runKey, "KILL").ConfigureAwait(false);
            scan = await WaitForCleanAsync(runKey, boundedWait, ct).ConfigureAwait(false);
        }
        sw.Stop();
        return new SubstrateCancelResult(killSent, escalated, sw.ElapsedMilliseconds, scan);
    }

    /// <summary>The distro's processor count, read with <c>nproc</c> (what WSL's processor limit leaves it); null when it cannot be read.</summary>
    public async Task<int?> ReadCoreCountAsync(CancellationToken ct)
    {
        if (hostOs != SetupOs.Windows) return null;
        try
        {
            var result = await DistroAsync(["/usr/bin/nproc"], ct).ConfigureAwait(false);
            return result.ExitCode == 0 && int.TryParse(result.StandardOutput.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int cores) && cores > 0
                ? cores
                : null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;   // assume: an unreadable count lets the solver decide, as before this check; a wrong refusal is worse than none
        }
    }

    /// <summary>
    /// Every process in the distro whose command line holds the run key (<c>ps -ww -eo pid,args --sort=-pid</c>: -ww keeps a long command line
    /// whole, so the key is not cut off). The list goes down to process 1, which every distro has, so its line at the end says that the whole
    /// list arrived; an output that is lost or cut is a failed scan, never "no process".
    /// </summary>
    public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => ScanOrphansAsync(runKey, limit: null, ct);

    public Task<OrphanScanResult> ScanEndedRunAsync(string runKey, CancellationToken ct) => ScanOrphansAsync(runKey, StopCallLimit, ct);

    public string? DistroName => activationPathOrDistro;

    public string? RunsRoot => runsRoot;

    /// <summary>The scan with a call limit of its own. Only a Stop has one: a recovery scan may meet a distro that is starting cold.</summary>
    private async Task<OrphanScanResult> ScanOrphansAsync(string runKey, TimeSpan? limit, CancellationToken ct)
    {
        SolverLauncherPolicy.ValidateRunKey(runKey);
        ct.ThrowIfCancellationRequested();
        if (hostOs != SetupOs.Windows) return new OrphanScanResult(runKey, [], ScanFailed: true);
        ProcessRunResult ps;
        try { ps = await DistroAsync(["/usr/bin/ps", "-ww", "-eo", "pid,args", "--sort=-pid"], ct, limit).ConfigureAwait(false); }
        catch (Exception) when (!ct.IsCancellationRequested) { return new OrphanScanResult(runKey, [], ScanFailed: true); }
        // A signal call of ours that has not ended holds the key too. It is known by its whole command line: the case path may hold any word.
        string[] ours = [string.Join(' ', SignalCall(runKey, "TERM")), string.Join(' ', SignalCall(runKey, "KILL"))];
        var pids = new List<int>();
        int last = 0;
        if (ps.StandardOutput.Split('\n')[0].Trim() != "PID COMMAND") return new OrphanScanResult(runKey, [], ScanFailed: true);
        foreach (string line in ps.StandardOutput.Split('\n').SkipLast(1).Skip(1))   // the header; and what follows the last line's end
        {
            string[] row = line.Trim().Split(' ', 2);
            if (row.Length != 2 || !int.TryParse(row[0], NumberStyles.None, CultureInfo.InvariantCulture, out last)) return new OrphanScanResult(runKey, [], ScanFailed: true);
            if (row[1].Contains(runKey, StringComparison.Ordinal) && !ours.Contains(row[1], StringComparer.Ordinal)) pids.Add(last);
        }
        return new OrphanScanResult(runKey, pids, ScanFailed: ps.ExitCode != 0 || last != 1);
    }

    private async Task<OrphanScanResult> WaitForCleanAsync(string runKey, TimeSpan wait, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var scan = await ScanOrphansAsync(runKey, StopCallLimit, ct).ConfigureAwait(false);
            if (scan.Clean || scan.ScanFailed || sw.Elapsed >= wait) return scan;
            await Task.Delay(250, ct).ConfigureAwait(false);
        }
    }

    private Task<ProcessRunResult> DistroAsync(IReadOnlyList<string> argv, CancellationToken ct, TimeSpan? limit = null)
    {
        var args = new List<string> { "-d", activationPathOrDistro, "-u", "root", "-e" };
        args.AddRange(argv);
        Directory.CreateDirectory(appDataRoot);
        return processRunner.RunAsync(new ProcessRunRequest("wsl.exe", args, appDataRoot, CleanEnvironment(appDataRoot),
            limit ?? TimeSpan.FromSeconds(60), StopWait), ct);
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

    private static byte[] ReadAllBytesShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static readonly string[] PolyMeshFiles = ["points", "faces", "owner", "neighbour", "boundary"];

    /// <summary>True when <c>constant/polyMesh</c> holds <c>points</c>, <c>faces</c>, <c>owner</c>, <c>neighbour</c>, and <c>boundary</c>, and none is empty.</summary>
    internal static bool HasMadePolyMesh(string caseDirectory)
    {
        if (string.IsNullOrWhiteSpace(caseDirectory)) return false;
        string polyMeshDirectory = Path.Combine(caseDirectory, "constant", "polyMesh");
        if (!Directory.Exists(polyMeshDirectory)) return false;
        Span<byte> buffer = stackalloc byte[256];
        try
        {
            foreach (string name in PolyMeshFiles)
            {
                string path = Path.Combine(polyMeshDirectory, name);
                if (!File.Exists(path)) return false;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (stream.Length <= 0) return false;
                bool hasContent = false;
                int read;
                while (!hasContent && (read = stream.Read(buffer)) > 0)
                {
                    for (int i = 0; i < read; i++)
                    {
                        if (buffer[i] is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')) { hasContent = true; break; }
                    }
                }
                if (!hasContent) return false;
            }
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>A case's constant/polyMesh, each file streamed through the probe's parser; null when one is absent or unreadable.</summary>
    private static PolyMeshData? ReadPolyMesh(string polyMeshDirectory)
    {
        if (PolyMeshFiles.Any(n => !File.Exists(Path.Combine(polyMeshDirectory, n)))) return null;
        StreamReader Open(string name) => new(new FileStream(Path.Combine(polyMeshDirectory, name), FileMode.Open, FileAccess.Read,
            FileShare.Read | FileShare.Delete, 1 << 16), Encoding.UTF8);
        using var points = Open("points");
        using var faces = Open("faces");
        using var owner = Open("owner");
        using var neighbour = Open("neighbour");
        using var boundary = Open("boundary");
        return PolyMeshProbe.Read(points, faces, owner, neighbour, boundary.ReadToEnd());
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

    private void WriteMadeRoute(string caseDirectory, CfdBackendKind backend, string routeMade)
    {
        if (!HasMadePolyMesh(caseDirectory)) return;
        string recordPath = Path.Combine(caseDirectory, CfdCaseIdentity.FileName);
        CfdCaseIdentity? identity = staged.TryGetValue(Path.GetFullPath(caseDirectory), out var known) && known.Model is { } model
            ? CfdCaseIdentity.Of(backend, model, routeMade)
            : CfdCaseIdentity.Parse(ReadIfExists(caseDirectory, CfdCaseIdentity.FileName) ?? "") is { } prior
                ? prior with { Route = routeMade }
                : null;
        if (identity is null) return;
        try { File.WriteAllText(recordPath, identity.Text(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryWriteLog(string caseDirectory, string name, string text, bool append = false)
    {
        string path = Path.Combine(caseDirectory, name);
        try { if (append) File.AppendAllText(path, text); else File.WriteAllText(path, text); }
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
