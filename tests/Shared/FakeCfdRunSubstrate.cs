using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Tests.Shared;

/// <summary>A solver that stages the case, then writes the files of a converged run (or is cancelled, or times out) without solving.</summary>
internal sealed class FakeCfdRunSubstrate : ICfdRunSubstrate
{
    private readonly LocalCfdRunSubstrate stager;
    private readonly bool cancelDuringSolve;
    private readonly bool writeValidOutputsOnSolve;
    private readonly MeshMetrics? meshMetrics;

    public FakeCfdRunSubstrate(string rootDir, bool cancelDuringSolve, bool writeValidOutputsOnSolve, MeshMetrics? meshMetrics = null, bool omitMeshMetrics = false)
    {
        RootDir = rootDir;
        stager = new LocalCfdRunSubstrate(rootDir);
        this.cancelDuringSolve = cancelDuringSolve;
        this.writeValidOutputsOnSolve = writeValidOutputsOnSolve;
        this.meshMetrics = omitMeshMetrics ? null : (meshMetrics ?? CfdRunFakes.GoodMeshMetrics());
    }

    public string RootDir { get; }
    public string? LastCaseDirectory { get; private set; }
    public bool MeshStepExecuted { get; private set; }
    public double? MeshRootChordMeters { get; private set; }
    public bool SolveStepExecuted { get; private set; }
    public bool LastSolveStartFromLatestTime { get; private set; }
    public bool CancelCalled { get; private set; }
    public bool OrphanScanCalled { get; private set; }
    public Action? OnSolveStarted { get; set; }
    /// <summary>Called with the case folder when a mesh step exits 0: a check writes constant/polyMesh when proving made-mesh behaviour.</summary>
    public Action<string>? OnMeshOutputs { get; init; }
    /// <summary>Called with the case folder once a solve has written its files: a check adds or replaces some.</summary>
    public Action<string>? OnSolveOutputs { get; init; }
    /// <summary>Set: the solve goes on after its first files until this completes, as a solver that is being watched.</summary>
    public TaskCompletionSource? HoldSolve { get; init; }
    /// <summary>When set, the check controls the post-solve velocity sample independently of the solver.</summary>
    public Func<SubstrateStepRequest, CancellationToken, Task<SubstrateProcessResult>>? SampleFlowAsync { get; init; }
    /// <summary>The mesh step's checkMesh summary, as the WSL substrate returns it; null keeps the older stub shape.</summary>
    public CheckMeshSummary? CheckMesh { get; init; }
    /// <summary>False: the steps report no CPU time, as the WSL substrate does today.</summary>
    public bool StepsRecordCpu { get; init; } = true;
    /// <summary>True: the solve is stopped at its time limit, as the launcher reports it (code -1, TimedOut).</summary>
    public bool SolveTimesOut { get; init; }
    /// <summary>Set: the solve step ends with code 1 and this reason, as the WSL substrate names a failed step after the solver (FR-114).</summary>
    public string? SolveFailureReason { get; init; }
    /// <summary>What the solve step captured from the solver; empty is an output that was lost (FR-210).</summary>
    public string SolveOutput { get; init; } = SolverLog(500) + "End\n";

    /// <summary>A v2512 solver log read up to an iteration: the banner, then each iteration's opening and closing line.</summary>
    internal static string SolverLog(int iterations) =>
        "Build  : _bd2b6720-20260127\nDisallowing user-supplied system call operations\n" + string.Concat(Enumerable.Range(1, iterations)
            .Select(i => string.Create(CultureInfo.InvariantCulture, $"Time = {i}\n\nExecutionTime = {i} s  ClockTime = {i} s\n\n")));

    /// <summary>What the mesh step captured; every mesh route ends in checkMesh, which prints the solver's build (FR-213).</summary>
    public string MeshOutput { get; init; } = "Build  : _bd2b6720-20260127\nDisallowing user-supplied system call operations\n";
    /// <summary>What a check changes of the mesh step's answer: its lean, its places, the code of its refusal.</summary>
    public Func<SubstrateProcessResult, SubstrateProcessResult> OnMesh { get; init; } = r => r;
    /// <summary>The largest y+ that the solver writes of the wall.</summary>
    public double WallYPlusMax { get; init; } = 0.95;
    /// <summary>The mesh step's exit code.</summary>
    public int MeshExitCode { get; init; }
    /// <summary>The solve step's exit code.</summary>
    public int SolveExitCode { get; init; }
    /// <summary>What <c>nproc</c> would print in the distro; null is a count that could not be read.</summary>
    public int? DistroCores { get; init; }

    public Task<int?> ReadCoreCountAsync(CancellationToken ct) => Task.FromResult(DistroCores);
    public string? DistroName => "fake-distro";
    public string? RunsRoot { get; init; }

    public async Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct)
    {
        var res = await stager.StageCaseAsync(model, files, ct);
        LastCaseDirectory = res.CaseDirectory;
        return res;
    }

    public async Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct)
    {
        var res = await stager.StageCaseAsync(model, files, binaryFiles, ct);
        LastCaseDirectory = res.CaseDirectory;
        return res;
    }

    public async Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        if (request.Step == SubstrateStepKind.SampleFlow && SampleFlowAsync is { } sample) return await sample(request, ct);
        var result = await StepAsync(request);
        if (request.Step == SubstrateStepKind.Solve && HoldSolve is { } hold) await hold.Task.WaitAsync(ct);
        return result;
    }

    private Task<SubstrateProcessResult> StepAsync(SubstrateStepRequest request)
    {
        if (request.Step == SubstrateStepKind.Mesh)
        {
            MeshStepExecuted = true;
            MeshRootChordMeters = request.RootChordMeters;
            if (MeshExitCode == 0) OnMeshOutputs?.Invoke(request.CaseDirectory);
            return Task.FromResult(OnMesh(new SubstrateProcessResult(MeshExitCode, MeshOutput, "",
                false, false, 40, Ranks: 2, PeakRssBytes: 128_000_000L, ObservedMeshMetrics: meshMetrics, CheckMesh: CheckMesh)
                { CpuSeconds = StepsRecordCpu ? 0.08 : null, CellLean = new(new(5, 900), new(5, 90)) }));
        }
        if (request.Step == SubstrateStepKind.Solve)
        {
            SolveStepExecuted = true;
            LastSolveStartFromLatestTime = request.StartFromLatestTime;
            if (cancelDuringSolve)
            {
                File.WriteAllText(Path.Combine(request.CaseDirectory, "partial.log"), "partial solver log\n", Encoding.UTF8);
                OnSolveStarted?.Invoke();
                return Task.FromResult(new SubstrateProcessResult(-1, "Build  : _bd2b6720-20260127\nDisallowing\n", "",
                    Cancelled: true, TimedOut: false, DurationMs: 25, Ranks: 2));
            }
            if (SolveFailureReason is not null)
            {
                return Task.FromResult(new SubstrateProcessResult(1, "Build  : _bd2b6720-20260127\nDisallowing\nEnd\n", "",
                    Cancelled: false, TimedOut: false, DurationMs: 120, Ranks: 4, FailureReason: SolveFailureReason));
            }
            if (SolveTimesOut)
            {
                return Task.FromResult(new SubstrateProcessResult(-1, SolveOutput, "",
                    Cancelled: false, TimedOut: true, DurationMs: 28_800_000, Ranks: 16));
            }
            if (writeValidOutputsOnSolve)
            {
                CfdRunFakes.WriteValidOpenFoamOutputs(request.CaseDirectory, "500", wallYPlusMax: WallYPlusMax);
                OnSolveOutputs?.Invoke(request.CaseDirectory);
            }
            return Task.FromResult(new SubstrateProcessResult(SolveExitCode, SolveOutput, "",
                false, false, 120, Ranks: 4, PeakRssBytes: 512_000_000L) { CpuSeconds = StepsRecordCpu ? 0.45 : null });
        }
        return Task.FromResult(new SubstrateProcessResult(0, "Disallowing\n", "", false, false, 10, ObservedMeshMetrics: meshMetrics));
    }

    public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct)
    {
        CancelCalled = true;
        OrphanScanCalled = true;
        return Task.FromResult(new SubstrateCancelResult(
            SubstrateKillSent: true,
            TreeKillEscalated: true,
            WaitDurationMs: 12,
            OrphanScan: new OrphanScanResult(runKey, [])));
    }

    public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct)
    {
        OrphanScanCalled = true;
        return Task.FromResult(new OrphanScanResult(runKey, []));
    }
}

/// <summary>What a solve that passes the mesh gate and converges leaves in its case folder.</summary>
internal static class CfdRunFakes
{
    // A sealed pre-M3 run. Both passes are historical facts, even on a backend with no approved rule.
    internal static CfdRunRecord LegacyCompleted(TypedCaseModel model, double cl = 0.5, double cd = 0.01)
    {
        var now = DateTimeOffset.UtcNow;
        string id = Guid.NewGuid().ToString("D");
        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(id, now)];
        foreach (var state in new[] { CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.MeshGate,
            CfdRunState.Solving, CfdRunState.Harvesting, CfdRunState.Completed })
            events = CfdRunStateMachine.AppendEvent(events, state, now);
        var gate = new MeshGateResult(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1, 1, [], 0.92, 0.92, false, []);
        return CfdRunRecords.Seal(new CfdRunRecord(id, null, null, 0, model.ComputeCaseKey(), "",
            model.ComputeCaseModelHash(), model.ComputeMeshHash(), model.BackendPin, model.Inputs, model.Water,
            model.Op, model.Reference, gate, new ResidualSummary(1e-4, cl, cd, -0.125, 0, 0, 1e-3, 2e-4, 200, 0,
                RanToIterationLimit: false, CriterionMet: true),
            new CfdRunResources(1000, 1, 500, null, null), null, events));
    }

    internal static MeshMetrics GoodMeshMetrics() => new(
        MinCellVolume: 1.2e-11, InvalidFaces: 0, ZeroAreaFaces: 0, OpenCells: 0, FailedCheckMeshCount: 0,
        MaxNonOrthogonalityDeg: 42.3, MaxInternalSkewness: 1.8, MaxBoundarySkewness: 3.4,
        MinCellDeterminantLayer: 0.042, MinCellDeterminantCore: 0.68,
        MinStructuredDeterminant: null, MeanStructuredDeterminant: null,
        UpstreamChords: 12.0, DownstreamChords: 24.0, LayerExpansionRatio: 1.18,
        LayerCoverage20PlusFraction: 0.985, LayerCoverage10PlusFraction: 1.0,
        RegionCoverage:
        [
            new RegionLayerCoverage("leading-edge", 20, 0.99, 1.0, 1200),
            new RegionLayerCoverage("trailing-edge", 16, 0.95, 1.0, 1100),
            new RegionLayerCoverage("tip", 15, 0.96, 1.0, 600),
            new RegionLayerCoverage("root", 20, 0.99, 1.0, 500)
        ],
        YPlusMin: null, YPlusP95: null, YPlusMax: null, WallFunctionLayerPoints: null,
        MinFaceWeight: 0.2, DeterminantSplitComputed: true,
        Geometry: new WingGeometryDeviation(0.1109, 0.1110, -0.0009, 0.0001));

    /// <summary>The line v2512 ends every field file with.</summary>
    internal const string FoamFooter = "// ************************************************************************* //";

    internal static void WriteValidOpenFoamCheckpoint(string caseDir, string timeDir)
    {
        string tPath = Path.Combine(caseDir, timeDir);
        Directory.CreateDirectory(tPath);
        foreach (string field in new[] { "U", "p", "nuTilda" })
        {
            File.WriteAllText(Path.Combine(tPath, field),
                $"FoamFile\n{{\n    version 2.0;\n    format ascii;\n    class volScalarField;\n    object {field};\n}}\ninternalField uniform 0;\n\n{FoamFooter}\n",
                Encoding.UTF8);
        }
    }

    internal static void WriteValidOpenFoamOutputs(string caseDir, string timeDir, bool includeWallShearStress = true, double wallYPlusMax = 0.95)
    {
        WriteValidOpenFoamCheckpoint(caseDir, timeDir);
        if (!File.Exists(Path.Combine(caseDir, "cfdw-manifest.json")))
            File.WriteAllText(Path.Combine(caseDir, "cfdw-manifest.json"), "[\"system/controlDict\"]\n", Encoding.UTF8);

        // forceCoeffs
        string fcDir = Path.Combine(caseDir, "postProcessing", "forceCoeffs", "0");
        Directory.CreateDirectory(fcDir);
        var fc = new StringBuilder();
        fc.AppendLine("# Force coefficients");
        fc.AppendLine("# Time\tCd\tCs\tCl\tCmRoll\tCmPitch\tCmYaw");
        for (int i = 1; i <= 840; i++)   // the drift check reads four 200-iteration windows
        {
            double cl = 0.412 + (i % 2 == 0 ? 1.0e-4 : -1.0e-4);
            double cd = 0.0184 + (i % 2 == 0 ? 2.0e-5 : -2.0e-5);
            fc.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{i * double.Parse(timeDir, CultureInfo.InvariantCulture) / 840:0.#####}\t{cd:G17}\t0.0\t{cl:G17}\t0.0\t-0.041\t0.0"));
        }
        File.WriteAllText(Path.Combine(fcDir, "coefficient.dat"), fc.ToString(), Encoding.UTF8);

        // solverInfo
        string siDir = Path.Combine(caseDir, "postProcessing", "solverInfo", "0");
        Directory.CreateDirectory(siDir);
        var si = new StringBuilder();
        si.AppendLine("# Solver information");
        si.AppendLine("# Time\tU_solver\tUx_initial\tUx_final\tUx_iters\tUy_initial\tUy_final\tUy_iters\tUz_initial\tUz_final\tUz_iters\tU_converged\tp_solver\tp_initial\tp_final\tp_iters\tp_converged\tnuTilda_solver\tnuTilda_initial\tnuTilda_final\tnuTilda_iters\tnuTilda_converged");
        si.AppendLine("1\tsmoothSolver\t0.8\t0.4\t5\t0.5\t0.2\t5\t0.6\t0.3\t5\tfalse\tGAMG\t0.5\t0.2\t10\tfalse\tsmoothSolver\t0.2\t0.1\t5\tfalse");
        si.AppendLine(timeDir + "\tsmoothSolver\t2.0e-4\t1.0e-4\t2\t1.0e-4\t5.0e-5\t2\t1.5e-4\t7.0e-5\t2\ttrue\tGAMG\t2.0e-4\t1.0e-4\t3\ttrue\tsmoothSolver\t4.0e-5\t2.0e-5\t2\ttrue");
        File.WriteAllText(Path.Combine(siDir, "solverInfo.dat"), si.ToString(), Encoding.UTF8);

        // yPlus
        string ypDir = Path.Combine(caseDir, "postProcessing", "yPlus", "0");
        Directory.CreateDirectory(ypDir);
        File.WriteAllText(Path.Combine(ypDir, "yPlus.dat"),
            // The header as OpenFOAM v2512 writes it (run ee51b577, the 2D-section valid case): no p95 column.
            "# y+ ()         \n# Time          \tpatch           \tmin             \tmax             \taverage         \n" + timeDir + "\twing\t0.12\t" + wallYPlusMax.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t0.45\n",  // max 0.95: the harvester takes p95 from the max when no p95 column exists
            Encoding.UTF8);

        // wallShearStress
        if (includeWallShearStress)
        {
            string wssDir = Path.Combine(caseDir, "postProcessing", "wallShearStress", "0");
            Directory.CreateDirectory(wssDir);
            File.WriteAllText(Path.Combine(wssDir, "wallShearStress.dat"),
                // The header as OpenFOAM v2512 writes it (run ee51b577): min and max only, no integral column.
                "# Wall shear stress\n# Time          \tpatch           \tmin             \tmax             \n" + timeDir + "\twing\t(-5 0 0)\t(20 0 0)\n",
                Encoding.UTF8);
        }

        // wingSurface sample
        string surfDir = Path.Combine(caseDir, "postProcessing", "wingSurface", timeDir);
        Directory.CreateDirectory(surfDir);
        string surfHeader = includeWallShearStress
            ? "# x y z p Cp wallShearStress\n0.01 0.1 0.005 -1200.0 -1.84 14.2\n0.05 0.2 0.002 650.0 1.00 8.5\n"
            : "# x y z p Cp\n0.01 0.1 0.005 -1200.0 -1.84\n0.05 0.2 0.002 650.0 1.00\n";
        File.WriteAllText(Path.Combine(surfDir, "wing.raw"), surfHeader, Encoding.UTF8);
    }
}
