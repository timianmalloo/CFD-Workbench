using System.Diagnostics;
using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Red-first Analysis I/O tests for Area 5 CFD Run Pipeline (docs/design/cfd-run-pipeline.md §9):
/// M4 real cases/tools/foam-dict-lint.py oracle (exit 0 clean / exit 3 hostile), Cancel escalation + orphan scan,
/// harvester-validated checkpoint Resume, completion oracle (exit 0 + missing outputs -> Failed("CFD-NO-OUTPUTS")),
/// mesh-gate stop before solving, and offline AI-01/AI-11 failure explanation &amp; immutable case-diff guard.
/// </summary>
internal static class CfdRunPipelineTests
{
    /// <summary>
    /// FR-171: a converged wing run whose sampler is held reports "Solve complete · sampling velocity" with a growing elapsed time while the
    /// run has not ended, and no report after it says the run ended; a sampler that then fails returns only the sample failure, and the
    /// run keeps its state, its converged label and its forces.
    /// </summary>
    private static void HeldSamplerSaysPhase_FailureKeepsForces()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-heldsample-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using var session = OpenDefault();
            var substrate = new HeldSampler(root);
            var heard = new Heard();
            var service = new CfdCasePipelineService(session, substrate, progress: heard) { ProgressInterval = TimeSpan.FromMilliseconds(20) };
            var running = service.ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512);
            Require(substrate.Started.Task.Wait(TimeSpan.FromSeconds(30)), "the sampler started");
            var until = Stopwatch.StartNew();
            while (heard.Sampling().Count(p => p.SamplingElapsed > TimeSpan.Zero) < 2 && until.Elapsed < TimeSpan.FromSeconds(10)) Thread.Sleep(10);
            var sampling = heard.Sampling();
            Require(!running.IsCompleted, "the run has not ended while the sampler is held");
            Require(sampling.Count >= 3 && sampling.All(p => p.SamplingText!.StartsWith(CfdRunProgress.SamplingPhase + " · ", StringComparison.Ordinal))
                && sampling[^1].SamplingElapsed >= sampling[1].SamplingElapsed && sampling[0].Iteration is null,
                $"the sampling phase is said, then its elapsed time ({sampling.Count}): {string.Join(" | ", sampling.Select(p => p.SamplingText))}");
            var all = heard.All();
            Require(all.SkipWhile(p => !p.Sampling).All(p => p.Sampling), "nothing after the phase starts reads as the run's end");

            substrate.Release.SetResult(new SubstrateProcessResult(1, "", "", false, false, 40));
            var outcome = running.GetAwaiter().GetResult();
            Require(outcome.ConvergedLabel is not null && outcome.Run.CurrentState == CfdRunState.Completed && outcome.Run.ResidualSummary is not null,
                "the force result stands: " + outcome.Run.CurrentState);
            Require(outcome.FlowSample is { Succeeded: false } s && s.FailureCode == FlowFieldSampling.FailedCode
                && s.Failure!.StartsWith("The velocity sampling", StringComparison.Ordinal), "only the sample failed, by name: " + outcome.FlowSample);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>W9 M3 slice 1 (4): CfdCasePipelineService.cs:323 refuses SU2 before staging files or starting any substrate step.</summary>
    private static void Pipeline_RefusesSu2BeforeStagingOrStarting()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-su2-pipe-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using var session = OpenDefault();
            var op = OperatingPoints.Custom(7.0, 3.0, 0.5);
            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
            var model = CfdCaseModels.WingRun(session, op, water, backend: CfdBackendKind.Su2);
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            var outcome = new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.Su2V850).GetAwaiter().GetResult();
            Equal(CfdRunState.Unsupported, outcome.Run.CurrentState, "SU2 pipeline terminal state");
            Equal("CFD-BACKEND-UNSUPPORTED", outcome.Run.Events[^1].Code, "SU2 pipeline refusal code");
            Equal<string?>(null, substrate.LastCaseDirectory, "no case directory may be staged for SU2");
            Equal(false, substrate.MeshStepExecuted, "no mesh step may run for SU2");
            Equal(false, substrate.SolveStepExecuted, "no solve step may run for SU2");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>W9 M3 slice 1 (Point 1): Route in cfdw-case.json is written only when constant/polyMesh has non-empty points, faces, owner, neighbour, boundary, by one check for every route.</summary>
    private static void Pipeline_RouteLabel_WrittenOnlyWhenMeshWasMade()
    {
        const string boundary =
            "3\n(\n    farfield\n    {\n        type            patch;\n        nFaces          1;\n        startFace       0;\n    }\n" +
            "    symmetry\n    {\n        type            patch;\n        nFaces          1;\n        startFace       1;\n    }\n" +
            "    wing\n    {\n        type            patch;\n        nFaces          1;\n        startFace       2;\n    }\n)\n";
        static void WritePolyMesh(string caseDir, string? omit = null, string? empty = null)
        {
            string poly = Path.Combine(caseDir, "constant", "polyMesh");
            Directory.CreateDirectory(poly);
            foreach (var (name, body) in new[]
            {
                ("points", "FoamFile { object points; }\n1\n(\n(0 0 0)\n)\n"),
                ("faces", "FoamFile { object faces; }\n3\n(\n3(0 0 0)\n3(0 0 0)\n3(0 0 0)\n)\n"),
                ("owner", "FoamFile { object owner; }\n3\n(\n0\n0\n0\n)\n"),
                ("neighbour", "FoamFile { object neighbour; }\n0\n(\n)\n"),
                ("boundary", boundary),
            })
            {
                if (name == omit) continue;
                File.WriteAllText(Path.Combine(poly, name), name == empty ? "" : body, new UTF8Encoding(false));
            }
        }
        static void RequireNoRoute(string recordPath, string context) =>
            Require(!File.Exists(recordPath) || !System.Text.Json.JsonDocument.Parse(File.ReadAllText(recordPath)).RootElement.TryGetProperty("Route", out _),
                context + " must write no Route label");
        static void RequireRoute(string recordPath, string expectedRoute, string context)
        {
            Require(File.Exists(recordPath), context + " wrote cfdw-case.json");
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(recordPath));
            Equal(expectedRoute, doc.RootElement.GetProperty("Route").GetString(), context + " Route label");
        }

        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-route-made-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using var session = OpenDefault();
            var op = OperatingPoints.Custom(7.0, 3.0, 0.5);
            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);

            // 1. Pipeline runs on FakeCfdRunSubstrate: exit 0 with no polyMesh writes no Route; exit 0 with whole polyMesh writes Route; failed mesh writes no Route.
            foreach (var (tag, model, expectedRoute) in new (string, TypedCaseModel, string)[]
            {
                ("pipe-wing", CfdCaseModels.WingRun(session, op, water), "structured"),
                ("pipe-sec", CfdCaseModels.Section(session, 0, op, water), "section-cgrid"),
            })
            {
                var noMeshSub = new FakeCfdRunSubstrate(Path.Combine(root, tag + "-nomesh"), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { DistroCores = 16 };
                var noMeshOut = new CfdCasePipelineService(session, noMeshSub).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(CfdRunState.Completed, noMeshOut.Run.CurrentState, tag + " no-mesh completed");
                RequireNoRoute(Path.Combine(noMeshSub.LastCaseDirectory!, "cfdw-case.json"), tag + " without constant/polyMesh");

                var okSub = new FakeCfdRunSubstrate(Path.Combine(root, tag + "-ok"), cancelDuringSolve: false, writeValidOutputsOnSolve: true)
                    { DistroCores = 16, OnMeshOutputs = dir => WritePolyMesh(dir) };
                var okOut = new CfdCasePipelineService(session, okSub).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(CfdRunState.Completed, okOut.Run.CurrentState, tag + " with-mesh completed");
                RequireRoute(Path.Combine(okSub.LastCaseDirectory!, "cfdw-case.json"), expectedRoute, tag);

                var failSub = new FakeCfdRunSubstrate(Path.Combine(root, tag + "-fail"), cancelDuringSolve: false, writeValidOutputsOnSolve: false) { DistroCores = 16, MeshExitCode = 1 };
                var failOut = new CfdCasePipelineService(session, failSub).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(CfdRunState.Failed, failOut.Run.CurrentState, tag + " failed mesh");
                RequireNoRoute(Path.Combine(failSub.LastCaseDirectory!, "cfdw-case.json"), tag + " failed mesh");
            }

            // 2. LocalCfdRunSubstrate across every process-meshed route: exit 0 without polyMesh writes no Route, and a second run with whole polyMesh writes Route.
            string[] known = ["gmshToFoam", "gmsh", "surfaceFeatureEdges", "cartesianMesh", "snappyHexMesh", "blockMesh", "checkMesh"];
            foreach (var (tag, routeModel, writerApp, expectedApps, appCount, expectedRoute) in new (string, TypedCaseModel, string, string, int, string)[]
            {
                ("gmsh", CfdCaseModels.WingRun(session, op, water, CfdCaseModels.UnstructuredWingMesh(MeshGenerator.Gmsh)), "gmshToFoam", "gmsh,gmshToFoam,checkMesh", 3, "gmsh"),
                ("cfmesh", CfdCaseModels.WingRun(session, op, water, CfdCaseModels.UnstructuredWingMesh(MeshGenerator.CfMesh)), "cartesianMesh", "surfaceFeatureEdges,cartesianMesh,checkMesh", 3, "cfmesh"),
                ("snappy", CfdCaseModels.WingRun(session, op, water, CfdCaseModels.UnstructuredWingMesh(MeshGenerator.SnappyHexMesh)), "snappyHexMesh", "blockMesh,snappyHexMesh,checkMesh", 3, "snappy"),
                ("section", CfdCaseModels.Section(session, 0, op, water), "blockMesh", "blockMesh,checkMesh", 2, "section-cgrid"),
            })
            {
                // First check: mesher exits 0 without writing polyMesh (or only boundary for gmshToFoam) -> expects NO Route label.
                var noMeshSeen = new List<string>();
                var noMeshRunner = new ScriptedProcessRunner(req =>
                {
                    string hit = known.FirstOrDefault(k => req.Arguments.Any(a => a == k || a.EndsWith("/" + k, StringComparison.Ordinal))) ?? "?";
                    noMeshSeen.Add(hit);
                    if (hit == "gmshToFoam")
                    {
                        Directory.CreateDirectory(Path.Combine(req.WorkingDirectory, "constant", "polyMesh"));
                        File.WriteAllText(Path.Combine(req.WorkingDirectory, "constant", "polyMesh", "boundary"), boundary);
                    }
                    return new ProcessRunResult(0, "Build  : _bd2b6720-20260127\nDisallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
                });
                var noMeshLocal = new LocalCfdRunSubstrate(Path.Combine(root, $"local-nomesh-{tag}"), noMeshRunner, SetupOs.Windows, "cfdw-openfoam2512-arm64");
                new CfdCasePipelineService(session, noMeshLocal).ExecuteAsync(routeModel, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(expectedApps, string.Join(",", noMeshSeen.Take(appCount)), $"{tag} no-mesh ran exact mesher programs");
                RequireNoRoute(Path.Combine(root, $"local-nomesh-{tag}", "runs", routeModel.ComputeCaseKey(), "cfdw-case.json"), $"{tag} exit-0 without polyMesh");

                // Second check: mesher writes constant/polyMesh with non-empty points, faces, owner, neighbour, boundary -> expects Route label.
                var okSeen = new List<string>();
                var okRunner = new ScriptedProcessRunner(req =>
                {
                    string hit = known.FirstOrDefault(k => req.Arguments.Any(a => a == k || a.EndsWith("/" + k, StringComparison.Ordinal))) ?? "?";
                    okSeen.Add(hit);
                    if (hit == writerApp) WritePolyMesh(req.WorkingDirectory);
                    return new ProcessRunResult(0, "Build  : _bd2b6720-20260127\nDisallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
                });
                var okLocal = new LocalCfdRunSubstrate(Path.Combine(root, $"local-ok-{tag}"), okRunner, SetupOs.Windows, "cfdw-openfoam2512-arm64");
                new CfdCasePipelineService(session, okLocal).ExecuteAsync(routeModel, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(expectedApps, string.Join(",", okSeen.Take(appCount)), $"{tag} with-mesh ran exact mesher programs");
                RequireRoute(Path.Combine(root, $"local-ok-{tag}", "runs", routeModel.ComputeCaseKey(), "cfdw-case.json"), expectedRoute, $"{tag} with whole polyMesh");

                // Failed mesher process makes no mesh -> no Route label.
                var failRunner = new ScriptedProcessRunner(_ => new ProcessRunResult(1, "", "mesher failed\n", false, false, 5));
                var failLocal = new LocalCfdRunSubstrate(Path.Combine(root, $"local-fail-{tag}"), failRunner, SetupOs.Windows, "cfdw-openfoam2512-arm64");
                new CfdCasePipelineService(session, failLocal).ExecuteAsync(routeModel, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                RequireNoRoute(Path.Combine(root, $"local-fail-{tag}", "runs", routeModel.ComputeCaseKey(), "cfdw-case.json"), $"{tag} failed mesher");
            }

            // 3. Missing or empty any single required polyMesh file (points, faces, owner, neighbour, boundary) writes no Route label.
            var cfModel = CfdCaseModels.WingRun(session, op, water, CfdCaseModels.UnstructuredWingMesh(MeshGenerator.CfMesh));
            foreach (string requiredFile in new[] { "points", "faces", "owner", "neighbour", "boundary" })
            {
                foreach (bool makeEmpty in new[] { false, true })
                {
                    string mode = makeEmpty ? "empty" : "missing";
                    var partialRunner = new ScriptedProcessRunner(req =>
                    {
                        if (req.Arguments.Any(a => a == "cartesianMesh" || a.EndsWith("/cartesianMesh", StringComparison.Ordinal)))
                            WritePolyMesh(req.WorkingDirectory, omit: makeEmpty ? null : requiredFile, empty: makeEmpty ? requiredFile : null);
                        return new ProcessRunResult(0, "Build  : _bd2b6720-20260127\nDisallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
                    });
                    var partialLocal = new LocalCfdRunSubstrate(Path.Combine(root, $"local-{mode}-{requiredFile}"), partialRunner, SetupOs.Windows, "cfdw-openfoam2512-arm64");
                    new CfdCasePipelineService(session, partialLocal).ExecuteAsync(cfModel, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                    RequireNoRoute(Path.Combine(root, $"local-{mode}-{requiredFile}", "runs", cfModel.ComputeCaseKey(), "cfdw-case.json"),
                        $"cfmesh with {mode} {requiredFile}");
                }
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>W9 M3 slice 1 (Point 2): Retry recognises a prior wing run's mesher from the record alone (default and --first-cell override), says it is not known when the record lacks the field, and keeps COPY-1070 for changed structured runs.</summary>
    private static void CfdCaseRun_RetryOldUnstructuredWingRun_ExplainsWhyAndWhatToDo()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-retry-mesher-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using var session = OpenDefault();
            var op = OperatingPoints.Custom(7.0, 3.0, 0.5);
            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
            foreach (var (mesher, displayName, flag) in new[]
            {
                (MeshGenerator.Gmsh, "Gmsh", "gmsh"),
                (MeshGenerator.CfMesh, "cfMesh", "cfmesh"),
                (MeshGenerator.SnappyHexMesh, "snappyHexMesh", "snappy"),
            })
            {
                // Case 1 (default) and Case 2 (--first-cell override): both recognised from the recorded mesher on CfdRunRecord, never by default hashes.
                foreach (var (label, meshSettings) in new[]
                {
                    ("default", CfdCaseModels.UnstructuredWingMesh(mesher)),
                    ("first-cell-override", CfdCaseModels.UnstructuredWingMesh(mesher) with { FirstLayerHeightMeters = 1.15e-6 }),
                })
                {
                    var oldModel = CfdCaseModels.WingRun(session, op, water, meshSettings);
                    var sub = new FakeCfdRunSubstrate(Path.Combine(root, $"{flag}-{label}"), cancelDuringSolve: false, writeValidOutputsOnSolve: false) { MeshExitCode = 1 };
                    var recordedRun = new CfdCasePipelineService(session, sub).ExecuteAsync(oldModel, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
                    Equal(flag, recordedRun.Mesher, $"{mesher} ({label}) persisted Mesher on CfdRunRecord");
                    ContractError? caught = null;
                    try { CfdCaseRun.Model(session, CfdCaseKind.Wing, op, water, priorRun: recordedRun); }
                    catch (ContractError err) { caught = err; }
                    Require(caught is not null && caught.Code == CfdCaseRun.RetryChanged, $"expected {CfdCaseRun.RetryChanged} for {mesher} ({label})");
                    Require(caught!.Reason is { } reason
                        && reason.Contains(displayName, StringComparison.Ordinal)
                        && reason.Contains("structured mesh", StringComparison.Ordinal)
                        && reason.Contains("Press Run", StringComparison.Ordinal)
                        && reason.Contains($"--experiment --mesher {flag}", StringComparison.Ordinal)
                        && CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(reason, out _),
                        $"{mesher} ({label}) Retry refusal must name mesher and what to do: {caught.Reason}");
                }
            }

            // Case 3 (a record without the field): both default Gmsh hashes and override hashes without recorded mesher state that the mesher is not known and what to do (never hash-guessed).
            foreach (var (label, unrecordedModel) in new[]
            {
                ("unrecorded-default-gmsh-hash", CfdCaseModels.WingRun(session, op, water, CfdCaseModels.UnstructuredWingMesh(MeshGenerator.Gmsh))),
                ("unrecorded-override-gmsh-hash", CfdCaseModels.WingRun(session, op, water, CfdCaseModels.UnstructuredWingMesh(MeshGenerator.Gmsh) with { FirstLayerHeightMeters = 1.15e-6 })),
            })
            {
                string runId = Guid.NewGuid().ToString("D");
                var events = CfdRunStateMachine.TransitionToFailed([CfdRunStateMachine.CreatePending(runId, DateTimeOffset.UtcNow)], DateTimeOffset.UtcNow, "CFD-SOLVE-FAILED", "stopped");
                var unrecorded = CfdRunRecords.Seal(new CfdRunRecord(
                    runId, null, null, 0, unrecordedModel.ComputeCaseKey(), "", unrecordedModel.ComputeCaseModelHash(), unrecordedModel.ComputeMeshHash(),
                    CfdCaseModels.OpenFoamPin, unrecordedModel.Inputs, unrecordedModel.Water, unrecordedModel.Op, unrecordedModel.Reference,
                    null, null, new CfdRunResources(null, 0, 0, null, null), null, events));
                ContractError? unknown = null;
                try { CfdCaseRun.Model(session, CfdCaseKind.Wing, op, water, priorRun: unrecorded); }
                catch (ContractError err) { unknown = err; }
                Require(unknown is not null && unknown.Code == CfdCaseRun.RetryChanged, $"expected {CfdCaseRun.RetryChanged} for {label}");
                Require(unknown!.Reason is { } unknownReason
                    && unknownReason.Contains("not known", StringComparison.Ordinal)
                    && !unknownReason.Contains("was meshed with Gmsh", StringComparison.Ordinal)
                    && unknownReason.Contains("Press Run", StringComparison.Ordinal)
                    && unknownReason.Contains("cfd-run run --experiment --mesher", StringComparison.Ordinal)
                    && CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(unknownReason, out _),
                    $"{label} must state mesher is not known and what to do (without guessing from hashes): {unknown.Reason}");
            }

            // Changed structured wing run (whose record states structured, with or without ShapeDeviation) keeps COPY-1070.
            var changedStructuredModel = CfdCaseModels.WingRun(session, op, water) with { MaxIterations = 1500 };
            var structSub = new FakeCfdRunSubstrate(Path.Combine(root, "struct-changed"), cancelDuringSolve: false, writeValidOutputsOnSolve: false) { DistroCores = 16, MeshExitCode = 1 };
            var changedStructuredRun = new CfdCasePipelineService(session, structSub).ExecuteAsync(changedStructuredModel, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal("structured", changedStructuredRun.Mesher, "structured run persisted Mesher on CfdRunRecord");
            foreach (var candidate in new[] { changedStructuredRun, CfdRunRecords.Seal(changedStructuredRun with { ShapeDeviation = null }) })
            {
                ContractError? generic = null;
                try { CfdCaseRun.Model(session, CfdCaseKind.Wing, op, water, priorRun: candidate); }
                catch (ContractError err) { generic = err; }
                Equal("This run cannot be retried as it was: the foil, the mesh or the stop limits have changed since. Press Run to start a new one.", generic?.Reason, "changed structured run keeps COPY-1070");
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private sealed class ScriptedProcessRunner(Func<ProcessRunRequest, ProcessRunResult> handler) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken) => Task.FromResult(handler(request));
    }

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private sealed class Heard : IProgress<CfdRunProgress>
    {
        private readonly List<CfdRunProgress> seen = [];
        public void Report(CfdRunProgress value) { lock (seen) seen.Add(value); }
        public List<CfdRunProgress> All() { lock (seen) return [.. seen]; }
        public List<CfdRunProgress> Sampling() => All().Where(p => p.Sampling).ToList();
    }

    /// <summary>The converged stub run with the Studio fixture's wall sample, and a sampling step held until <see cref="Release"/>.</summary>
    private sealed class HeldSampler(string root) : ICfdRunSubstrate
    {
        public string? DistroName => "fake-distro";
        private readonly FakeCfdRunSubstrate inner = new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { OnSolveOutputs = UseFixtureWallSample, DistroCores = 16 };
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<SubstrateProcessResult> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
            inner.StageCaseAsync(model, files, ct);
        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
            IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct) => inner.StageCaseAsync(model, files, binaryFiles, ct);
        public Task<int?> ReadCoreCountAsync(CancellationToken ct) => inner.ReadCoreCountAsync(ct);
        public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
        {
            if (request.Step != SubstrateStepKind.SampleFlow) return inner.ExecuteStepAsync(request, ct);
            Started.TrySetResult();
            return Release.Task;
        }
        public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) => inner.CancelRunAsync(runKey, boundedWait, ct);
        public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => inner.ScanOrphansAsync(runKey, ct);

        private static void UseFixtureWallSample(string caseDir)
        {
            string fixture = StudioAnalysisTests.WriteFixtureCase();
            try
            {
                string to = Path.Combine(caseDir, "postProcessing", "wingSurface", "500");
                if (Directory.Exists(to)) Directory.Delete(to, recursive: true);
                Directory.CreateDirectory(to);
                foreach (string file in Directory.GetFiles(Path.Combine(fixture, "postProcessing", "wingSurface", "500")))
                    File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            }
            finally { Directory.Delete(fixture, recursive: true); }
        }
    }

    internal static void Run()
    {
        Check("OpenFoamEmitter_RealFoamDictLint_CleanExit0_HostileExit3", RealFoamDictLint_CleanAndHostile);
        Check("Pipeline_CancelEscalation_OrphanScan_And_ValidatedCheckpointResume", CancelEscalation_And_CheckpointResume);
        Check("Pipeline_ResumeRefusesAlteredPolyMesh_And_OlderMeshGateEvaluatorVersion", ResumeRefusesAlteredPolyMesh_And_OlderGateVersion);
        Check("Pipeline_ResumeRefusesATimeDirectoryCutOnOneRank_StartsNothing", ResumeRefusesACutRank);
        Check("Pipeline_WingMeshPreCheck_RefusesBeforeStagingAndAnyProcess", WingMeshPreCheck_RefusesBeforeStaging);
        Check("Projection_CanResume_FollowsTheResumeGate", Projection_CanResumeFollowsTheGate);
        Check("Pipeline_ExitZeroMissingOutputs_FailedNoOutputs", ExitZeroMissingOutputs_FailedNoOutputs);
        Check("Pipeline_SolveReachesItsTimeLimit_FailedNamingTheLimit", SolveTimedOut_NamesTheLimit);
        Check("Pipeline_LostSolverOutput_CompleteFiles_NotConverged", LostSolverOutput_NotConverged);
        Check("Pipeline_TimedOutSolver_IsKilledInTheDistro", TimedOutSolver_IsKilledInTheDistro);
        Check("Pipeline_UserCancel_TermThenHostKillThenScan_NoWriteNow", UserCancel_TermThenHostKillThenScan);
        Check("Pipeline_CancelWithAFailingDistro_StillEndsAndRecords", CancelWithAFailingDistro_StillEndsAndRecords);
        Check("Pipeline_SilentDistro_EachCallAtTheEndOfAStopHasALimit", SilentDistro_EachEndCallHasALimit);
        Check("Pipeline_SilentDistro_TheStopEndsWithinItsStatedSum_AndIsNotConfirmed", SilentDistro_StopEndsWithinItsSum);
        Check("Pipeline_EndOfARun_LooksInTheDistroBeforeTheEndedLine", EndOfARun_LooksInTheDistro);
        Check("Pipeline_TimedOutMesh_IsKilledInTheDistro_NamesTheLimit", TimedOutMesh_IsKilledInTheDistro);
        Check("Pipeline_ChangedBuild_FailsBeforeTheSolve", ChangedBuild_FailsBeforeTheSolve);
        Check("Pipeline_ExitCodeCopy_SaysWhatDidNotHappen", ExitCodeCopy_SaysWhatDidNotHappen);
        Check("Pipeline_MeshGateFail_StopsBeforeSolving", MeshGateFail_StopsBeforeSolving);
        Check("Pipeline_Resources_CellsMeasured_CpuNotRecorded", Resources_CellsMeasured_CpuNotRecorded);
        Check("Pipeline_MissingMeshMetrics_FailsClosedBeforeSolving", MissingMeshMetrics_FailsClosedBeforeSolving);
        Check("Projection_ExplainFailure_And_CaseDiffImmutableGuard", Projection_ExplainAndCaseDiff);
        Check("Pipeline_HeldSampler_SaysSamplingPhaseWithElapsed_FailedSampleKeepsForces", HeldSamplerSaysPhase_FailureKeepsForces);
        Check("Pipeline_Su2Backend_RefusedBeforeStagingOrStarting", Pipeline_RefusesSu2BeforeStagingOrStarting);
        Check("Pipeline_RouteLabel_WrittenOnlyWhenMeshWasMade", Pipeline_RouteLabel_WrittenOnlyWhenMeshWasMade);
        Check("Pipeline_ClosingTip_RunsAsTheProductsOwnMesherDoes", ClosingTipRuns);
        Check("Pipeline_ClosingTip_ItsRefusalIsTheEndOfTheRun", ClosingTipRefused);
        Check("Pipeline_TheFilesForTheMesh_AreTheStagedOnes_OrThereIsNoMesh", ChangedMeshFilesAreRefused);
        Check("CfdCaseRun_RetryOldUnstructuredWingRun_ExplainsWhyAndWhatToDo", CfdCaseRun_RetryOldUnstructuredWingRun_ExplainsWhyAndWhatToDo);
        CfdSubstrateHonestyTests.Run();
        CfdSubstrateFactoryTests.Run();
        CfdRunPathTests.Run();
        CfdRunRetentionTests.Run();
        CfdRunLogTests.Run();
        CfdRunProgressTests.Run();
        FlowSamplingTests.Run();
    }

    private static void RealFoamDictLint_CleanAndHostile()
    {
        string lintScript = Path.Combine(StripFixtureTests.RepoRoot(), "cases", "tools", "foam-dict-lint.py");
        Equal(true, File.Exists(lintScript), "cases/tools/foam-dict-lint.py must exist");

        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-m4-" + Guid.NewGuid().ToString("N"));
        string hostileDir = Path.Combine(Path.GetTempPath(), "cfdw-cfd-m4-bad-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            var files = OpenFoamCaseEmitter.EmitCaseFiles(model);
            var substrate = new LocalCfdRunSubstrate(root);
            var staged = substrate.StageCaseAsync(model, files, CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, staged.Succeeded);
            Equal(true, Directory.Exists(staged.CaseDirectory));
            Equal(true, File.Exists(staged.ControlDictPath)); // M1 HOME controlDict written outside case!

            // Real cases/tools/foam-dict-lint.py on emitted full OpenFOAM case tree -> MUST exit 0!
            var (cleanExit, cleanOut) = RunPython(lintScript, staged.CaseDirectory);
            Equal(0, cleanExit, "foam-dict-lint.py failed on emitted OpenFOAM case: " + cleanOut);
            Equal(true, cleanOut.Contains("lint: clean", StringComparison.Ordinal), "expected lint: clean, got: " + cleanOut);

            // Also verify k-omega SST case passes real foam-dict-lint.py!
            var sstModel = model with { TurbulenceModel = TurbulenceModelKind.KOmegaSst };
            var sstFiles = OpenFoamCaseEmitter.EmitCaseFiles(sstModel);
            var sstStaged = substrate.StageCaseAsync(sstModel, sstFiles, CancellationToken.None).GetAwaiter().GetResult();
            var (sstExit, sstOut) = RunPython(lintScript, sstStaged.CaseDirectory);
            Equal(0, sstExit, "foam-dict-lint.py failed on SST OpenFOAM case: " + sstOut);

            // Negative control 1: hostile #codeStream -> exit 3!
            Directory.CreateDirectory(Path.Combine(hostileDir, "system"));
            File.WriteAllText(Path.Combine(hostileDir, "cfdw-manifest.json"), "[\"system/controlDict\"]");
            File.WriteAllText(Path.Combine(hostileDir, "system", "controlDict"),
                "FoamFile { version 2.0; format ascii; class dictionary; object controlDict; }\n" +
                "runTimeModifiable false;\n" +
                "#codeStream { code #{ system(\"id\"); #}; };\n");
            var (badExit, badOut) = RunPython(lintScript, hostileDir);
            Equal(3, badExit, "expected exit 3 on #codeStream: " + badOut);
            Equal(true, badOut.Contains("lint: REFUSED", StringComparison.Ordinal));

            // Negative control 2: unlisted `type forces;` -> exit 3!
            File.WriteAllText(Path.Combine(hostileDir, "system", "controlDict"),
                "FoamFile { version 2.0; format ascii; class dictionary; object controlDict; }\n" +
                "runTimeModifiable false;\n" +
                "functions { f { type forces; libs (forces); } }\n");
            var (forcesExit, forcesOut) = RunPython(lintScript, hostileDir);
            Equal(3, forcesExit, "expected exit 3 on unlisted type forces: " + forcesOut);
            Equal(true, forcesOut.Contains("lint: REFUSED", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (Directory.Exists(hostileDir)) Directory.Delete(hostileDir, recursive: true);
        }
    }

    private static void CancelEscalation_And_CheckpointResume()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-cancel-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);

            // 1. Cancel during Solving: substrate kill -> tree kill -> bounded wait -> orphan scan -> Cancelled retaining partial outputs.
            var cancelSubstrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: true, writeValidOutputsOnSolve: false);
            var pipeline = new CfdCasePipelineService(session, cancelSubstrate);
            using var cts = new CancellationTokenSource();
            cancelSubstrate.OnSolveStarted = () => cts.Cancel();

            var cancelOutcome = pipeline.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: cts.Token).GetAwaiter().GetResult();
            Equal(CfdRunState.Cancelled, cancelOutcome.Run.CurrentState);
            Equal(true, cancelSubstrate.CancelCalled);
            Equal(true, cancelSubstrate.OrphanScanCalled);
            Equal(true, cancelOutcome.CancelResult is not null);
            Equal(true, cancelOutcome.CancelResult!.SubstrateKillSent);
            Equal(true, cancelOutcome.CancelResult.OrphanScan.Clean);
            // Partial outputs and logs retained on disk!
            Equal(true, Directory.Exists(cancelSubstrate.LastCaseDirectory!));
            Equal(true, File.Exists(Path.Combine(cancelSubstrate.LastCaseDirectory!, "partial.log")));

            // 2. Corrupt/missing checkpoint fails closed with CFD-CHECKPOINT-INVALID.
            AssertContractError("CFD-CHECKPOINT-INVALID", () =>
                pipeline.ResumeFromCheckpointAsync(model, cancelOutcome.Run, cancelSubstrate.LastCaseDirectory!, CancellationToken.None)
                    .GetAwaiter().GetResult());

            // 3. Harvester-validated checkpoint Resume skips Meshing/MeshGate and goes Readiness -> Solving -> Completed!
            string caseDir = cancelSubstrate.LastCaseDirectory!;
            CfdRunFakes.WriteValidOpenFoamCheckpoint(caseDir, "500");
            WriteSamplePolyMesh(caseDir);
            string manifestHash = CfdOutputHarvester.ComputeFileBlake3(Path.Combine(caseDir, "cfdw-manifest.json"));
            string polyMeshHash = CfdResumeGate.ComputePolyMeshHash(caseDir)!;
            Equal(64, polyMeshHash.Length, "polyMesh hash must be a 64-hex BLAKE3 digest");
            var resumableRun = cancelOutcome.Run with { Checkpoint = new CfdCheckpointRecord("500", manifestHash, true, polyMeshHash) };

            var resumeSubstrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            var resumePipeline = new CfdCasePipelineService(session, resumeSubstrate);
            var resumed = resumePipeline.ResumeFromCheckpointAsync(model, resumableRun, caseDir, CancellationToken.None).GetAwaiter().GetResult();
            Equal(CfdRunState.Completed, resumed.Run.CurrentState);
            Equal(resumableRun.RunId, resumed.Run.PriorRunId);
            Equal(false, resumeSubstrate.MeshStepExecuted); // Skipped Meshing!
            Equal(true, resumeSubstrate.SolveStepExecuted);
            Equal(true, resumeSubstrate.LastSolveStartFromLatestTime);
            // FR-071: the resumed solve's y+ is judged again on the prior run's mesh result. The fake writes y+ max 0.95: inside the
            // wall-resolved limits, so the resumed run is gated after its solve and earns the label.
            Equal(true, resumed.Run.MeshGate is { Passed: true, IsScreenOnly: false, YPlusMax: 0.95 }, "a resumed run is re-gated after its solve");
            Equal(true, resumed.ConvergedLabel is not null, "a resumed run with y+ inside the limits earns the Converged label");

            // ... and one whose y+ is outside the limits does not: the gate fails on y+ and the label is withheld.
            var highYPlusSubstrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            {
                OnSolveOutputs = dir => File.WriteAllText(Path.Combine(dir, "postProcessing", "yPlus", "0", "yPlus.dat"),
                    "# y+ ()         \n# Time          \tpatch           \tmin             \tmax             \taverage         \n500\twing\t0.12\t3.50\t0.45\n")
            };
            var highResumed = new CfdCasePipelineService(session, highYPlusSubstrate)
                .ResumeFromCheckpointAsync(model, resumableRun, caseDir, CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, highResumed.Run.MeshGate is { Passed: false } gate && gate.Failures.Any(f => f.Measure == "YPlusMax"), "y+ outside the limits fails the resumed gate");
            Equal<string?>(null, highResumed.ConvergedLabel, "no Converged label when the resumed y+ is outside the limits");

            // A resume whose residual criterion is not met has no stationary field to judge y+ on: it stays screen-only, no label.
            var unsettled = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            {
                OnSolveOutputs = dir =>
                {
                    string info = Path.Combine(dir, "postProcessing", "solverInfo", "0", "solverInfo.dat");
                    string[] rows = File.ReadAllLines(info);
                    // The last row repeats the first residuals: no drop, so the criterion is not met.
                    File.WriteAllLines(info, [.. rows.Where(r => r.StartsWith('#')), rows.First(r => !r.StartsWith('#')),
                        "500" + rows.First(r => !r.StartsWith('#'))[(rows.First(r => !r.StartsWith('#')).IndexOf('\t'))..]]);
                }
            };
            var unsettledResumed = new CfdCasePipelineService(session, unsettled)
                .ResumeFromCheckpointAsync(model, resumableRun, caseDir, CancellationToken.None).GetAwaiter().GetResult();
            Equal(CfdRunState.CompletedResidualNotMet, unsettledResumed.Run.CurrentState, "the residual criterion is not met");
            Equal(true, unsettledResumed.Run.MeshGate is { IsScreenOnly: true }, "a resume with the criterion unmet stays screen-only");
            Equal<string?>(null, unsettledResumed.ConvergedLabel, "no Converged label without a stationary field");

            // FR-114: a step named by the substrate (reconstructPar) reaches the run record, not "Solver exited with code N".
            var rebuildFails = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { SolveFailureReason = "The solver finished, but rebuilding its result (reconstructPar) failed with code 1." };
            var failedResume = new CfdCasePipelineService(session, rebuildFails)
                .ResumeFromCheckpointAsync(model, resumableRun, caseDir, CancellationToken.None).GetAwaiter().GetResult();
            Equal(CfdRunState.Failed, failedResume.Run.CurrentState);
            Equal(true, failedResume.Run.Events[^1].Reason?.Contains("reconstructPar", StringComparison.Ordinal) == true, "the record names reconstructPar");
            string blamesSolver = CfdCasePipelineService.SolveExitFormat[..CfdCasePipelineService.SolveExitFormat.IndexOf(" (", StringComparison.Ordinal)];
            Equal(false, failedResume.Run.Events[^1].Reason!.Contains(blamesSolver, StringComparison.Ordinal), "and does not blame the solver");

            // FR-071: a checkpoint solved with other case settings is refused. The mesh hash leaves these out, so the solver would go on
            // with the prior controlDict while the harvester judged by the new model.
            foreach (var changed in new[] { model with { MaxIterations = model.MaxIterations - 1 }, model with { ResidualDropTarget = model.ResidualDropTarget / 2 } })
            {
                Equal(model.ComputeMeshHash(), changed.ComputeMeshHash(), "the changed setting is not in the mesh hash");
                AssertContractError("CFD-CHECKPOINT-INVALID", () =>
                    resumePipeline.ResumeFromCheckpointAsync(changed, resumableRun, caseDir, CancellationToken.None).GetAwaiter().GetResult());
            }

            // The re-gate keeps what the mesh failed before and judges y+ anew; a wall-function resume is screen-only, never labelled.
            var priorGate = resumed.Run.MeshGate! with
            {
                IsScreenOnly = false,
                Failures = [new MeshGateFailure("MaxNonOrthogonalityDeg", 80, 70, "non-orthogonality"), new MeshGateFailure("YPlusMax", 9, 2, "old y+")]
            };
            var rejudged = CfdResumeGate.Rejudge(priorGate, new MeshGateOptions(WallTreatmentKind.WallResolved), 0.5, 1.5, "area-weighted");
            Equal(true, rejudged.Failures.Select(f => f.Measure).SequenceEqual(["MaxNonOrthogonalityDeg"]), "a prior mesh failure survives and the old y+ failure goes");
            Equal(false, rejudged.Passed, "the surviving mesh failure fails the gate");
            var wallFunction = CfdResumeGate.Rejudge(priorGate with { IsScreenOnly = false, Failures = [] }, new MeshGateOptions(WallTreatmentKind.WallFunction), 0.5, 1.5, null);
            Equal(true, wallFunction.IsScreenOnly, "a wall-function resume stays screen-only");

            // A checkpoint of another mesh is refused: its run would be recorded under the current mesh's hash.
            AssertContractError("CFD-CHECKPOINT-INVALID", () =>
                resumePipeline.ResumeFromCheckpointAsync(model, resumableRun with { MeshHash = new string('0', 64) }, caseDir, CancellationToken.None)
                    .GetAwaiter().GetResult());

            // The same run with a failed mesh gate (the post-solve y+ check) carries no Converged label on any surface: the
            // label was formatted from the residuals alone (CFD lens review of FR-057, 2026-12-10).
            var gated = resumed.Run with { MeshGate = resumed.Run.MeshGate! with { IsScreenOnly = false } };
            Equal(true, CfdRunProjection.ConvergedLabel(gated, intact: true)?.Contains("grid uncertainty not quantified (single mesh)", StringComparison.Ordinal) ?? false,
                "the label over a passed post-solve gate");
            var gateFailed = gated with { MeshGate = gated.MeshGate! with { Passed = false } };
            Equal<string?>(null, CfdRunProjection.ConvergedLabel(gateFailed, intact: true), "no Converged label over a failed mesh gate");
            Equal<string?>(null, CfdRunProjection.ConvergedLabel(resumed.Run with { MeshGate = null }, intact: true), "no Converged label without a mesh gate");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void ResumeRefusesAlteredPolyMesh_And_OlderGateVersion()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-fr122-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);

            // Fresh run writes constant/polyMesh and a valid checkpoint with PolyMeshHash + EvaluatorVersion.
            var freshSubstrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            {
                OnSolveOutputs = dir => WriteSamplePolyMesh(dir)
            };
            var freshOutcome = new CfdCasePipelineService(session, freshSubstrate)
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult();
            Equal(CfdRunState.Completed, freshOutcome.Run.CurrentState);
            Equal(MeshGateEvaluator.CurrentEvaluatorVersion, freshOutcome.Run.MeshGate?.EvaluatorVersion ?? -1);
            Equal(true, freshOutcome.Run.Checkpoint?.PolyMeshHash is { Length: 64 }, "fresh run checkpoint must record 64-hex polyMesh hash");
            string caseDir = freshSubstrate.LastCaseDirectory!;
            string originalHash = CfdResumeGate.ComputePolyMeshHash(caseDir)!;
            Equal(freshOutcome.Run.Checkpoint!.PolyMeshHash, originalHash, "deterministic polyMesh hash matches disk");

            var resumePipeline = new CfdCasePipelineService(session, new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true));

            // 1. Altering a file in constant/polyMesh on disk MUST be refused on resume!
            string pointsPath = Path.Combine(caseDir, "constant", "polyMesh", "points");
            string originalPoints = File.ReadAllText(pointsPath, Encoding.UTF8);
            File.WriteAllText(pointsPath, originalPoints + "\n// tampered\n", Encoding.UTF8);
            AssertContractError(CfdResumeGate.PolyMeshMismatchCode, () =>
                resumePipeline.ResumeFromCheckpointAsync(model, freshOutcome.Run, caseDir, CancellationToken.None).GetAwaiter().GetResult());
            File.WriteAllText(pointsPath, originalPoints, Encoding.UTF8);

            // 2. Adding an unexpected file under constant/polyMesh MUST be refused on resume!
            string extraFile = Path.Combine(caseDir, "constant", "polyMesh", "extra");
            File.WriteAllText(extraFile, "extra\n", Encoding.UTF8);
            AssertContractError(CfdResumeGate.PolyMeshMismatchCode, () =>
                resumePipeline.ResumeFromCheckpointAsync(model, freshOutcome.Run, caseDir, CancellationToken.None).GetAwaiter().GetResult());
            File.Delete(extraFile);

            // 3. Missing constant/polyMesh directory MUST be refused on resume!
            string polyMeshDir = Path.Combine(caseDir, "constant", "polyMesh");
            string backupDir = Path.Combine(caseDir, "constant", "polyMesh.bak");
            Directory.Move(polyMeshDir, backupDir);
            AssertContractError(CfdResumeGate.PolyMeshMismatchCode, () =>
                resumePipeline.ResumeFromCheckpointAsync(model, freshOutcome.Run, caseDir, CancellationToken.None).GetAwaiter().GetResult());
            Directory.Move(backupDir, polyMeshDir);

            // 4. Legacy checkpoint without PolyMeshHash MUST be refused on resume!
            var legacyCpRun = freshOutcome.Run with { Checkpoint = freshOutcome.Run.Checkpoint! with { PolyMeshHash = null } };
            AssertContractError(CfdResumeGate.PolyMeshMismatchCode, () =>
                resumePipeline.ResumeFromCheckpointAsync(model, legacyCpRun, caseDir, CancellationToken.None).GetAwaiter().GetResult());

            // 5. Legacy/older MeshGateEvaluator version (0 or CurrentEvaluatorVersion - 1) or missing MeshGate MUST be refused!
            var legacyGateRun = freshOutcome.Run with { MeshGate = freshOutcome.Run.MeshGate! with { EvaluatorVersion = 0 } };
            AssertContractError(CfdResumeGate.GateVersionMismatchCode, () =>
                resumePipeline.ResumeFromCheckpointAsync(model, legacyGateRun, caseDir, CancellationToken.None).GetAwaiter().GetResult());

            var olderGateRun = freshOutcome.Run with { MeshGate = freshOutcome.Run.MeshGate! with { EvaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion - 1 } };
            AssertContractError(CfdResumeGate.GateVersionMismatchCode, () =>
                resumePipeline.ResumeFromCheckpointAsync(model, olderGateRun, caseDir, CancellationToken.None).GetAwaiter().GetResult());

            var missingGateRun = freshOutcome.Run with { MeshGate = null };
            AssertContractError(CfdResumeGate.GateVersionMismatchCode, () =>
                resumePipeline.ResumeFromCheckpointAsync(model, missingGateRun, caseDir, CancellationToken.None).GetAwaiter().GetResult());

            AssertContractError(CfdResumeGate.GateVersionMismatchCode, () =>
                CfdResumeGate.Rejudge(legacyGateRun.MeshGate!, new MeshGateOptions(WallTreatmentKind.WallResolved), 0.5, 1.2, "area-weighted"));

            // 6. Unmodified matching checkpoint + current evaluator version resumes cleanly and carries both forward!
            var okResumed = resumePipeline.ResumeFromCheckpointAsync(model, freshOutcome.Run, caseDir, CancellationToken.None).GetAwaiter().GetResult();
            Equal(CfdRunState.Completed, okResumed.Run.CurrentState);
            Equal(MeshGateEvaluator.CurrentEvaluatorVersion, okResumed.Run.MeshGate?.EvaluatorVersion ?? -1);
            Equal(originalHash, okResumed.Run.Checkpoint?.PolyMeshHash);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// F6 (Ruling 402): the solver goes on from the newest time of its own ranks, so that time must be the validated one and whole on each
    /// rank. A refusal starts no process and removes nothing.
    /// </summary>
    private static void ResumeRefusesACutRank()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-rank-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            var fresh = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = WriteSamplePolyMesh };
            var run = new CfdCasePipelineService(session, fresh).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            string caseDir = fresh.LastCaseDirectory!, rank0 = Path.Combine(caseDir, "processor0"), rank1 = Path.Combine(caseDir, "processor1"), last = Path.Combine(caseDir, "processor" + (StructuredCase.Ranks - 1));
            string[] ranks = [.. Enumerable.Range(0, StructuredCase.Ranks).Select(i => Path.Combine(caseDir, "processor" + i))];

            void Whole()
            {
                foreach (string extra in Directory.GetDirectories(caseDir, "processor*").Except(ranks)) Directory.Delete(extra, recursive: true);
                foreach (string rank in ranks)
                {
                    if (Directory.Exists(rank)) Directory.Delete(rank, recursive: true);
                    CfdRunFakes.WriteValidOpenFoamCheckpoint(rank, "500");
                    Directory.CreateDirectory(Path.Combine(rank, "500", "uniform"));
                    File.WriteAllText(Path.Combine(rank, "500", "uniform", "time"), "FoamFile { object time; }\nindex 500;\n" + CfdRunFakes.FoamFooter + "\n");
                }
            }
            static void Cut(string field) => File.WriteAllText(field, File.ReadAllText(field)[..^40]);
            void Refused(string what, string names, Action damage)
            {
                Whole();
                damage();
                int files = Directory.GetFiles(caseDir, "*", SearchOption.AllDirectories).Length;
                var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
                string answer;
                try
                {
                    new CfdCasePipelineService(session, substrate).ResumeFromCheckpointAsync(model, run, caseDir).GetAwaiter().GetResult();
                    answer = "resumed";
                }
                catch (ContractError e) { answer = e.Code + ": " + e.Reason; }
                Equal(true, answer.StartsWith("CFD-RESUME-RANKS: ", StringComparison.Ordinal) && answer.Contains(names, StringComparison.Ordinal), $"{what}: expected a refusal naming '{names}', got {answer}");
                Equal(false, substrate.SolveStepExecuted, what + ": no process started");
                Equal(files, Directory.GetFiles(caseDir, "*", SearchOption.AllDirectories).Length, what + ": nothing removed");
            }

            Refused("a newer time on rank 1 with a field cut short", "processor1", () =>
            {
                CfdRunFakes.WriteValidOpenFoamCheckpoint(rank1, "600");
                Cut(Path.Combine(rank1, "600", "p"));
            });
            Refused("the validated time with a field cut short on rank 1", "processor1/500/p", () => Cut(Path.Combine(rank1, "500", "p")));
            Refused("a cut file below the time directory", "processor0/500/uniform/time", () => Cut(Path.Combine(rank0, "500", "uniform", "time")));
            Refused("a field that one rank does not have", "processor1/500", () => File.Delete(Path.Combine(rank1, "500", "nuTilda")));
            Refused("a time that one rank does not have", "processor1", () => Directory.Delete(Path.Combine(rank1, "500"), recursive: true));
            Refused("a newer whole time on every rank", "processor0", () => { foreach (string rank in ranks) CfdRunFakes.WriteValidOpenFoamCheckpoint(rank, "600"); });
            Refused("a rank that is gone", "processor1", () => Directory.Delete(rank1, recursive: true));
            // The solver starts on the ranks the case was cut for, so the folders are counted against that and not against each other.
            Refused("the last rank is gone", "16", () => Directory.Delete(last, recursive: true));
            Refused("one rank too many", "16", () => CfdRunFakes.WriteValidOpenFoamCheckpoint(Path.Combine(caseDir, "processor16"), "500"));
            Refused("the ranks in one folder", "16", () =>
            {
                foreach (string rank in ranks) Directory.Delete(rank, recursive: true);
                Directory.CreateDirectory(Path.Combine(caseDir, "processors16"));
            });

            Whole();
            var whole = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            new CfdCasePipelineService(session, whole).ResumeFromCheckpointAsync(model, run, caseDir).GetAwaiter().GetResult();
            Equal(true, whole.SolveStepExecuted, "whole ranks resume");

            // A case solved on one rank has no processor folders: the solver goes on from the case's own time directory.
            foreach (string rank in ranks) Directory.Delete(rank, recursive: true);
            string p = Path.Combine(caseDir, "500", "p"), kept = File.ReadAllText(p);
            Cut(p);
            AssertContractError("CFD-RESUME-RANKS", () => new CfdCasePipelineService(session, whole).ResumeFromCheckpointAsync(model, run, caseDir).GetAwaiter().GetResult());
            File.WriteAllText(p, kept);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The call site for FR-083 (MS r3): a wing that the pre-check refuses is recorded with its reason, and nothing is staged or started.</summary>
    private static void WingMeshPreCheck_RefusesBeforeStaging()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-precheck-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var distro = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("no solve here"));
            var wing = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg));
            byte[]? asked = null;
            var refusing = new CfdCasePipelineService(session, new LocalCfdRunSubstrate(root, distro, SetupOs.Windows, RouteCatalogue.WslDistroName))
                { WingMeshPreCheck = (_, foil, _) => { asked = foil; return ("CFD-MESH-HOPELESS", "the reason"); } };
            var run = refusing.ExecuteAsync(wing, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal(CfdRunState.Failed, run.CurrentState);
            Equal("CFD-MESH-HOPELESS: the reason", run.Events[^1].Code + ": " + run.Events[^1].Reason);
            Equal(true, asked is not null && asked.AsSpan().SequenceEqual(session.Snapshot().Source), "it is asked about the accepted revision");
            Equal(0, distro.Commands.Count, "no process, not even the core count: " + string.Join(" | ", distro.Commands));
            Equal(false, Directory.Exists(root), "nothing was staged");

            // It is a wing question: a case of another mesher is not asked.
            var other = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            var kept = new CfdCasePipelineService(session, other) { WingMeshPreCheck = (_, _, _) => ("CFD-MESH-HOPELESS", "the reason") };
            Equal(CfdRunState.Completed, kept.ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run.CurrentState);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A session with a wing of the family, and its case on the closing-tip mesher, which no entry makes yet (FR-376).</summary>
    internal static (AuthoringSession Session, TypedCaseModel Model) ClosingTip(byte[] foil, double alphaDeg = 3, double speed = 7)
    {
        var session = new AuthoringSession();
        session.Open(foil, Guid.NewGuid().ToString("D"), true);
        var (op, water) = (OperatingPoints.Custom(speed, alphaDeg, 0.5), WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg));
        return (session, CfdCaseModels.WingRun(session, op, water, CfdCaseModels.WingMesh(MeshGenerator.ClosingTip, op, water)));
    }

    internal static byte[] FamilyWing(string name) => File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "WingFamily", name + ".foil"));

    /// <summary>
    /// FR-376, slice 3: a case of the closing-tip mesher goes the way of today's: the foil is staged, the distance of its own wall is recorded with the
    /// rounding of the edges, the cores are counted, and the wall law and the first cell are those of the point. Its name is one in every field.
    /// </summary>
    private static void ClosingTipRuns()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-closing-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (session, model) = ClosingTip(FamilyWing("closing-sheared-ellipse"));
            using var _ = session;
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            {
                DistroCores = 16,
                OnMeshOutputs = made =>
                {
                    string poly = Directory.CreateDirectory(Path.Combine(made, "constant", "polyMesh")).FullName;
                    foreach (string name in new[] { "points", "faces", "owner", "neighbour", "boundary" }) File.WriteAllText(Path.Combine(poly, name), "1");
                }
            };
            var run = new CfdCasePipelineService(session, substrate) { MesherNamed = true }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal((true, true), (substrate.MeshStepExecuted, substrate.SolveStepExecuted), "meshed and solved: " + run.Events[^1].Reason);
            string dir = substrate.LastCaseDirectory!;
            Equal(true, File.ReadAllBytes(Path.Combine(dir, StructuredCase.FoilPath)).AsSpan().SequenceEqual(session.Snapshot().Source), "the foil is staged");
            Equal(3.0, StructuredCase.WakeAngleOf(File.ReadAllText(Path.Combine(dir, StructuredCase.DictPath))), "the angle of the wake is staged");
            Equal(true, File.Exists(Path.Combine(dir, StructuredCase.DecomposeParDictPath)), "the solve is parallel");
            var shape = run.ShapeDeviation ?? throw new InvalidOperationException("no distance from the drawing");
            Equal((WingShapeDeviation.ClosingTipMesher, ClosingTipMesh.Revision, (double?)4e-5), (shape.Mesher, shape.MesherRevision, shape.EdgeRadiusMeters), "its own wall is measured");
            Equal(true, Math.Abs(WingShapeRule.Worst(shape)!.MaxMeters - 3.86e-5) < 5e-6, "the rounding and no more: " + WingShapeRule.Worst(shape)!.MaxMeters);
            Equal(("closing-tip", "closing-tip", CfdMeshChoice.ByPerson), (run.Mesher, run.MeshChoice!.Mesher, run.MeshChoice.ChosenBy), "one name, and a person gave it");
            Equal("closing-tip", CfdCaseIdentity.Parse(File.ReadAllText(Path.Combine(dir, CfdCaseIdentity.FileName)))!.Route, "the folder's route");
            var stored = session.ReadCfdLedger().Runs.Single();
            Equal((CfdRecordIntegrity.Intact, model.ComputeMeshHash()), (stored.Integrity, stored.Run.MeshHash), "stored");

            // Too few cores: refused before anything is staged, as for today's mesher.
            var small = new FakeCfdRunSubstrate(root + "-small", cancelDuringSolve: false, writeValidOutputsOnSolve: true) { DistroCores = 8 };
            var refused = new CfdCasePipelineService(session, small).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal(("CFD-CORES-SHORT", false, null), (refused.Events[^1].Code, small.MeshStepExecuted, small.LastCaseDirectory), "eight cores");

            // The wall law and the first cell of every point are today's, and nothing else of the settings differs.
            var water = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);
            foreach (var (speed, angle) in new[] { (7.0, 3.0), (13.0, 3.0), (15.4, 3.0), (15.4, 6.0), (16.5, 8.0) })
            {
                var op = OperatingPoints.Custom(speed, angle, 0.5);
                var (today, closing) = (CfdCaseModels.WingRun(session, op, water), CfdCaseModels.WingRun(session, op, water, CfdCaseModels.WingMesh(MeshGenerator.ClosingTip, op, water)));
                Equal((today.WallTreatment, today.Bounds, today.EffectiveMesh with { Mesher = MeshGenerator.ClosingTip }), (closing.WallTreatment, closing.Bounds, closing.EffectiveMesh), $"{speed} m/s at {angle} degrees");
            }
            Equal(WallTreatmentKind.SpaldingAllYPlus, ClosingTipAt(16.5, 8).WallTreatment, "one of them asks for the other wall law");
            TypedCaseModel ClosingTipAt(double speed, double angle) => CfdCaseModels.WingRun(session, OperatingPoints.Custom(speed, angle, 0.5), water, CfdCaseModels.WingMesh(MeshGenerator.ClosingTip, OperatingPoints.Custom(speed, angle, 0.5), water));
        }
        finally { foreach (string dir in new[] { root, root + "-small" }) if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    /// <summary>
    /// The real mesh step on a wing that this mesher folds: the dictionary names the mesher, its own words and code end the run, no app is started, no
    /// other mesher takes over, and one record is written. The wall could not be made, so the record has no distance and claims none.
    /// </summary>
    private static void ClosingTipRefused()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-closing-no-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (session, model) = ClosingTip(FamilyWing("recipe-Tapered"));
            using var _ = session;
            var distro = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("no solve here"));
            var run = new CfdCasePipelineService(session, new LocalCfdRunSubstrate(root, distro, SetupOs.Windows, RouteCatalogue.WslDistroName)) { MesherNamed = true }
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal((CfdRunState.Failed, "CFD-MESH-TIP"), (run.CurrentState, run.Events[^1].Code));
            Equal(true, run.Events[^1].Reason!.StartsWith("The closing-tip mesher makes no mesh of this wing: ", StringComparison.Ordinal) && run.Events[^1].Reason!.Contains("cells of its surface mesh fold", StringComparison.Ordinal), run.Events[^1].Reason!);
            Equal((null, "closing-tip", 1), (run.ShapeDeviation, run.MeshChoice!.Mesher, session.ReadCfdLedger().Runs.Count), "no distance, its own mesher, one run");
            Equal(false, distro.Commands.Any(c => c.Contains("checkMesh", StringComparison.Ordinal) || c.Contains("Foam", StringComparison.Ordinal)), "no app: " + string.Join(" | ", distro.Commands));
            Equal(0, Directory.EnumerateFiles(root, "points", SearchOption.AllDirectories).Count(), "no mesh on the disk");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>
    /// The mesh step makes the mesh of the staged case or none: a dictionary or a foil that somebody changed, replaced or deleted after the staging is refused
    /// in words, before any mesher, for both of our meshers; so is our dictionary in the folder of another mesher. Files left alone go on to the mesher, which the time limit ends.
    /// </summary>
    private static void ChangedMeshFilesAreRefused()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-changed-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (session, closing) = ClosingTip(FamilyWing("recipe-Tapered"));
            using var _ = session;
            byte[] foil = session.Snapshot().Source;
            var today = CfdCaseModels.WingRun(session, closing.Op, closing.Water);
            var gmsh = CfdCaseModels.WingRun(session, closing.Op, closing.Water, CfdCaseModels.UnstructuredWingMesh(MeshGenerator.Gmsh));
            string named = StructuredCase.BuildDict(closing), plain = StructuredCase.BuildDict(today);
            int cases = 0;
            SubstrateProcessResult After(TypedCaseModel model, Action<string, string> change, TimeSpan? timeout = null)
            {
                var distro = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("no solve here"));
                var local = new LocalCfdRunSubstrate(Path.Combine(root, $"{++cases}"), distro, SetupOs.Windows, RouteCatalogue.WslDistroName);
                var stage = local.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), new Dictionary<string, byte[]> { [StructuredCase.FoilPath] = foil }, CancellationToken.None).GetAwaiter().GetResult();
                change(Path.Combine(stage.CaseDirectory, StructuredCase.DictPath), Path.Combine(stage.CaseDirectory, StructuredCase.FoilPath));
                var step = local.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory, CfdBackendKind.OpenFoamEsi, SubstrateStepKind.Mesh, Timeout: timeout), CancellationToken.None).GetAwaiter().GetResult();
                Equal(0, distro.Commands.Count, "no app: " + string.Join(" | ", distro.Commands));
                return step;
            }
            void Refused(string what, TypedCaseModel model, Action<string, string> change)
            {
                var step = After(model, change);
                Equal((1, "CFD-MESH-DICT", true), (step.ExitCode, step.FailureCode, step.FailureReason?.StartsWith($"No mesh was made: {(what.EndsWith("foil", StringComparison.Ordinal) ? StructuredCase.FoilPath : StructuredCase.DictPath)} in the run's folder is not the file this run wrote.", StringComparison.Ordinal) ?? false), what + ": " + step.FailureReason);
            }
            Refused("today's, with the other mesher and an angle added by hand", today, (dict, _) => File.AppendAllText(dict, "mesher closingTip;\nwakeAngleDegrees 3;\n"));
            foreach (var (model, other) in new[] { (closing, plain), (today, named) })
            {
                string mesher = model.EffectiveMesh.Mesher.ToString();
                Refused(mesher + ", edited", model, (dict, _) => File.WriteAllText(dict, File.ReadAllText(dict).Replace("lateralHalfSpans ", "lateralHalfSpans 1", StringComparison.Ordinal)));
                Refused(mesher + ", replaced by the other's", model, (dict, _) => File.WriteAllText(dict, other));
                Refused(mesher + ", a space more", model, (dict, _) => File.AppendAllText(dict, " "));
                Refused(mesher + ", deleted", model, (dict, _) => File.Delete(dict));
                Refused(mesher + ", another foil", model, (_, wing) => File.WriteAllBytes(wing, FamilyWing("closing-sheared-ellipse")));
                Refused(mesher + ", no foil", model, (_, wing) => File.Delete(wing));
            }
            Refused("another angle of the wake", closing, (dict, _) => File.WriteAllText(dict, StructuredCase.BuildDict(closing with { Op = closing.Op with { AlphaDeg = -3 } })));
            Refused("our dictionary in a case of Gmsh", gmsh, (dict, _) => File.WriteAllText(dict, named));
            foreach (var model in new[] { closing, today })
            {
                var late = After(model, (_, _) => { }, TimeSpan.FromMilliseconds(1));
                Equal((true, false, null), (late.TimedOut, late.Cancelled, late.FailureReason), model.EffectiveMesh.Mesher + ", left alone: goes to the mesher, and the clock ends it");
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>G-13, P7: what the list says can be resumed is what the gate reads in the record; the folder is judged at the resume.</summary>
    private static void Projection_CanResumeFollowsTheGate()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-canresume-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var good = new CfdCasePipelineService(session, new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
                { OnSolveOutputs = WriteSamplePolyMesh, SolveOutput = FakeCfdRunSubstrate.SolverLog(500) })
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal(CfdRunState.CompletedResidualNotMet, good.CurrentState);
            bool CanResume(Func<CfdRunRecord, CfdRunRecord> change)
            {
                using var other = new AuthoringSession();
                other.Reopen(session.SaveImage());
                string id = Guid.NewGuid().ToString("D");
                other.RecordCfdRun(CfdRunRecords.Seal(change(good) with { RunId = id }));
                return CfdRunProjection.ProjectLedger(other.ReadCfdLedger()).Single(v => v.RunId == id).CanResume;
            }
            Equal(true, CanResume(r => r), "a valid checkpoint under the current gate");
            Equal(false, CanResume(r => r with { MeshGate = r.MeshGate! with { EvaluatorVersion = MeshGateEvaluator.CurrentEvaluatorVersion - 1 } }), "an older gate version");
            Equal(false, CanResume(r => r with { MeshGate = null }), "no gate");
            Equal(false, CanResume(r => r with { Checkpoint = r.Checkpoint! with { PolyMeshHash = null } }), "no mesh digest");
            Equal(false, CanResume(r => r with { Checkpoint = r.Checkpoint! with { HarvesterValidated = false } }), "a checkpoint nobody validated");
            Equal(false, CanResume(r => r with { Checkpoint = null }), "no checkpoint");

            var lost = RunFake(at => new(at, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveOutput = "" }, out _);
            Equal("The solver's output did not reach the app. Choose Retry sample. If it happens again, open Solver setup and check the solver.",
                CfdRunProjection.ExplainFailure(lost.Run).SuggestedNextStep, "the advice for a lost output");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void WriteSamplePolyMesh(string caseDir)
    {
        string polyMeshDir = Path.Combine(caseDir, "constant", "polyMesh");
        Directory.CreateDirectory(polyMeshDir);
        File.WriteAllText(Path.Combine(polyMeshDir, "points"), "FoamFile { object points; }\n(\n(0 0 0)\n)\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(polyMeshDir, "faces"), "FoamFile { object faces; }\n(\n4(0 1 2 3)\n)\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(polyMeshDir, "boundary"), "FoamFile { object boundary; }\n(\nwing { type wall; }\n)\n", Encoding.UTF8);
    }

    private static void ExitZeroMissingOutputs_FailedNoOutputs()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-noout-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            // Substrate returns exit 0 on Solve, but writes NO final time directory or postProcessing files!
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: false);
            var pipeline = new CfdCasePipelineService(session, substrate);
            var outcome = pipeline.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult();

            Equal(CfdRunState.Failed, outcome.Run.CurrentState);
            Equal("CFD-NO-OUTPUTS", outcome.Run.Events[^1].Code);
            Equal<string?>(null, outcome.ConvergedLabel);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    // FR-074: the 11.6 M-cell run met its stop rule and was then stopped by the solve's time limit; its record said only
    // "Solver exited with code -1.", which reads as a solver crash.
    private static void SolveTimedOut_NamesTheLimit()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-limit-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveTimesOut = true };
            var outcome = new CfdCasePipelineService(session, substrate)
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult();

            Equal(CfdRunState.Failed, outcome.Run.CurrentState);
            Equal("CFD-SOLVE-FAILED", outcome.Run.Events[^1].Code);
            Equal("The solve was stopped at its time limit after 8.0 h; its partial outputs are kept.", outcome.Run.Events[^1].Reason);
            Equal<string?>(null, outcome.ConvergedLabel);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static CfdPipelineOutcome RunFake(Func<string, FakeCfdRunSubstrate> fake, out FakeCfdRunSubstrate substrate)
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-closed-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            substrate = fake(root);
            return new CfdCasePipelineService(session, substrate)
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>FR-210: with the solver's output lost, its build and its turbulence bounding were not evaluated, so complete files do not
    /// make a converged run. A step that failed for its own reason still names that reason.</summary>
    private static void LostSolverOutput_NotConverged()
    {
        var good = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true), out _);
        Equal(true, good.ConvergedLabel is not null, "control: the same files with the solver's output carry Converged");

        foreach (string lost in new[] { "", " \n" })
        {
            var outcome = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveOutput = lost }, out _);
            Equal<string?>(null, outcome.ConvergedLabel, "no Converged label without the solver's output");
            Equal(CfdRunState.Failed, outcome.Run.CurrentState);
            Equal("CFD-OUTPUT-LOST", outcome.Run.Events[^1].Code, "a lost output has its own code: it is not a setup fault");
            Equal(CfdCasePipelineService.SolverOutputLost, outcome.Run.Events[^1].Reason, "the record says what was not checked");
        }

        // G-04: the loss is counted by default, under its own outcome.
        string eventsRoot = Path.Combine(Path.GetTempPath(), "cfdw-cfd-lost-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            new CfdCasePipelineService(session, new FakeCfdRunSubstrate(eventsRoot, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveOutput = "" })
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal(1, session.ReadLocalEvents().Count(e => e.Operation == "solver.process" && e.Outcome == "output-lost"), "one output-lost event");
        }
        finally
        {
            if (Directory.Exists(eventsRoot)) Directory.Delete(eventsRoot, recursive: true);
        }

        // G-02: the files hold 500 iterations. A log with the banner and no iteration, one cut at 300, and one cut inside iteration 500
        // were not read to the end, so what was bounded is not known: the run completes without the criterion and says why. Nor is one that
        // began iteration 501: what it bounded there is not in the log.
        foreach (var (cut, last) in new[] { (FakeCfdRunSubstrate.SolverLog(0), 0), (FakeCfdRunSubstrate.SolverLog(300), 300),
                     (FakeCfdRunSubstrate.SolverLog(499) + "Time = 500\n", 499),
                     (FakeCfdRunSubstrate.SolverLog(500) + "Time = 501\n", 500) })
        {
            var partial = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveOutput = cut }, out _);
            Equal<string?>(null, partial.ConvergedLabel, $"no Converged label for a log read to {last} of 500");
            Equal(false, partial.Run.ResidualSummary?.CriterionMet, $"the criterion is not met for a log read to {last}");
            Equal<int?>(null, partial.Run.ResidualSummary?.TurbulenceBoundingCountInWindow, "the bounding count is not recorded");
            Equal(CfdRunState.CompletedResidualNotMet, partial.Run.CurrentState);
            Equal(true, partial.Run.Events[^1].Reason?.Contains($"the solver log was not read past iteration {last}", StringComparison.Ordinal) == true,
                "the reason names the iteration: " + partial.Run.Events[^1].Reason);
        }

        // The solver's End line is the completion oracle: every iteration is there, the exit code is 0, and the run is still not complete.
        var noEnd = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveOutput = FakeCfdRunSubstrate.SolverLog(500) }, out _);
        Equal<string?>(null, noEnd.ConvergedLabel, "no Converged label for a log without the End line");
        Equal(CfdRunState.CompletedResidualNotMet, noEnd.Run.CurrentState);
        Equal("the solver log was not read to its end", noEnd.Run.Events[^1].Reason);

        var limit = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveTimesOut = true, SolveOutput = "" }, out _);
        Equal(true, limit.Run.Events[^1].Reason?.Contains("time limit", StringComparison.Ordinal) == true, "a killed solve with no output still names its limit");
    }

    /// <summary>FR-213: checkMesh prints the solver's build, so a changed build ends the run before the solve.</summary>
    private static void ChangedBuild_FailsBeforeTheSolve()
    {
        var outcome = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { MeshOutput = "Build  : _other-20260301\nDisallowing user-supplied system call operations\n" }, out var substrate);
        Equal(true, substrate.MeshStepExecuted, "the mesh step ran");
        Equal(false, substrate.SolveStepExecuted, "the solve did not start");
        Equal(CfdRunState.Failed, outcome.Run.CurrentState);
        Equal("smoke.build-mismatch", outcome.Run.Events[^1].Code);

        // The check after the solve stays: a build that changed in between is still refused.
        var after = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { SolveOutput = "Build  : _other-20260301\nDisallowing user-supplied system call operations\nEnd\n" }, out _);
        Equal("smoke.build-mismatch", after.Run.Events[^1].Code, "the check after the solve");
    }

    /// <summary>Punchlist 15: a message that gives an exit code says what did not happen.</summary>
    private static void ExitCodeCopy_SaysWhatDidNotHappen()
    {
        var mesh = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { MeshExitCode = 7 }, out _);
        Equal("The mesh could not be built (mesher code 7), so nothing was solved. Open the Run area and choose Explain this failure.",
            mesh.Run.Events[^1].Reason);
        var solve = RunFake(root => new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { SolveExitCode = 9 }, out _);
        Equal("The solver stopped before it finished (solver code 9), so there is no result. Open the Run area and choose Explain this failure.",
            solve.Run.Events[^1].Reason);

        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-copy-" + Guid.NewGuid().ToString("N"));
        try
        {
            var launcher = new SolverLauncher(root, new SolverLauncherSecurityTests.FakeProcessRunner(5, "Build  : b\nDisallowing\n", ""));
            var test = launcher.RunOpenFoamSmokeAsync(SetupOs.Windows, RouteCatalogue.WslDistroName, "copy-smoke", "b").GetAwaiter().GetResult();
            Equal("The test run stopped before it finished (solver code 5), so the solver is not verified.", test.Reason);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>FR-211: the runner's timeout kills only wsl.exe, so the run's processes are ended inside the distro.</summary>
    private static void TimedOutSolver_IsKilledInTheDistro()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-kill-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            var distro = new FakeDistro(solve: (_, _) => Task.FromResult(new ProcessRunResult(-1, "", "", Cancelled: false, TimedOut: true, DurationMs: 28_800_000)));
            var outcome = new CfdCasePipelineService(session, new LocalSolve(root, distro))
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();

            Equal("CFD-SOLVE-FAILED", outcome.Run.Events[^1].Code);
            Equal(true, outcome.Run.Events[^1].Reason?.Contains("time limit", StringComparison.Ordinal) == true, "the record names the limit");
            string kill = $"wsl.exe -d {RouteCatalogue.WslDistroName} -u root -e /usr/bin/pkill -TERM -f -- {model.ComputeCaseKey()}";
            Console.WriteLine("KILL_COMMAND " + (distro.Commands.FirstOrDefault(c => c.Contains("-TERM", StringComparison.Ordinal)) ?? "(none)"));
            Equal(true, distro.Commands.Contains(kill), "the in-distro kill reached the runner: " + string.Join(" | ", distro.Commands));
            Equal(true, outcome.CancelResult is { SubstrateKillSent: true, OrphanScan.Clean: true }, "the outcome carries the kill and the scan");

            // A timed-out solver whose output fails the banner check is ended too.
            var wrong = new FakeDistro(solve: (_, _) => Task.FromResult(new ProcessRunResult(-1, "Build  : _other-20260301\n", "", Cancelled: false, TimedOut: true, DurationMs: 5)));
            new CfdCasePipelineService(session, new LocalSolve(root + "-wrong", wrong))
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal(true, wrong.Commands.Contains(kill), "the kill does not depend on the banner: " + string.Join(" | ", wrong.Commands));
        }
        finally
        {
            foreach (string dir in new[] { root, root + "-wrong" })
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// Ruling 385 D7: a Stop sends TERM in the distro, then kills the host tree, then scans; it asks for no write. The order is asserted,
    /// never a clock. The event carries the time from the request to the clean scan; a time limit has no request, so it carries none.
    /// </summary>
    private static void UserCancel_TermThenHostKillThenScan()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-stop-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            using var cancel = new CancellationTokenSource();
            var distro = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("replaced"));
            distro.Solve = distro.UntilHostKill(cancel);
            var outcome = new CfdCasePipelineService(session, new LocalSolve(root, distro))
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512, ct: cancel.Token).GetAwaiter().GetResult();

            Equal(CfdRunState.Cancelled, outcome.Run.CurrentState);
            string order = string.Join(" | ", distro.Commands.Select(FakeDistro.Name));
            Console.WriteLine("STOP_COMMANDS " + order);
            Equal("solve | TERM | host kill | scan", order, "the order of a Stop");
            Equal(false, distro.Commands.Any(c => c.Contains("pkill -30", StringComparison.Ordinal)), "no write-now signal");
            Equal(true, outcome.CancelResult is { SubstrateKillSent: true, TreeKillEscalated: false, OrphanScan.Clean: true }, "TERM was enough");
            Equal(TimeSpan.FromSeconds(2), distro.TermLimit, "the longest a silent distro may hold up the host kill");
            var stopped = session.ReadLocalEvents().Last(e => e.Operation == "cfd.cancel");
            Equal(true, stopped.DurationMilliseconds > 0, "the time from the request to the clean scan");

            // A process that outlives TERM: the scan finds it, KILL ends it, and a second scan is clean.
            using var cancelTough = new CancellationTokenSource();
            var tough = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("replaced")) { SurvivesTerm = true };
            tough.Solve = tough.UntilHostKill(cancelTough);
            var killed = new CfdCasePipelineService(session, new LocalSolve(root + "-tough", tough))
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512, cancelBoundedWait: TimeSpan.FromMilliseconds(1), ct: cancelTough.Token).GetAwaiter().GetResult();
            Equal(true, string.Join(" | ", tough.Commands.Select(FakeDistro.Name)).EndsWith("scan | KILL | scan", StringComparison.Ordinal),
                "KILL only after a scan that is not clean: " + string.Join(" | ", tough.Commands.Select(FakeDistro.Name)));
            Equal(true, killed.CancelResult is { TreeKillEscalated: true, OrphanScan.Clean: true }, "KILL is recorded");

            // The time limit: the host process is gone when TERM is sent, and no user asked for a Stop.
            var limit = new FakeDistro(solve: (_, _) => Task.FromResult(new ProcessRunResult(-1, "", "", Cancelled: false, TimedOut: true, DurationMs: 5)));
            new CfdCasePipelineService(session, new LocalSolve(root + "-limit", limit))
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal(true, string.Join(" | ", limit.Commands.Select(FakeDistro.Name)).EndsWith("solve | TERM | scan", StringComparison.Ordinal), "a time limit: TERM, then the scan");
            Equal<double?>(null, session.ReadLocalEvents().Last(e => e.Operation == "cfd.cancel").DurationMilliseconds, "no request time: Not recorded");
        }
        finally
        {
            foreach (string dir in new[] { root, root + "-tough", root + "-limit" })
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// G-06: when TERM, KILL, the scan, or the substrate's whole cancel throws, a cancelled solve still ends its host process and writes a
    /// Cancelled record that says the kill inside the distro was not confirmed.
    /// </summary>
    private static void CancelWithAFailingDistro_StillEndsAndRecords()
    {
        foreach (string fails in new[] { "TERM", "KILL", "scan", "all", "cancel" })
        {
            string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-fail-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var session = OpenDefault();
                using var cancel = new CancellationTokenSource();
                var distro = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("replaced")) { Fails = fails, SurvivesTerm = fails == "KILL" };
                distro.Solve = distro.UntilHostKill(cancel);
                var outcome = new CfdCasePipelineService(session, new LocalSolve(root, distro) { CancelThrows = fails == "cancel" })
                    .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512, cancelBoundedWait: TimeSpan.FromMilliseconds(1), ct: cancel.Token).GetAwaiter().GetResult();

                Equal(CfdRunState.Cancelled, outcome.Run.CurrentState, fails + " throws: the run is recorded as cancelled");
                Equal(true, distro.Commands.Contains("host kill"), fails + " throws: the host process was still ended");
                if (fails == "scan")
                    Equal("solve | TERM | host kill | scan | KILL | scan", string.Join(" | ", distro.Commands.Select(FakeDistro.Name)),
                        "a scan that failed is not clean, so KILL is sent");
                // A TERM that throws with a clean scan after it is a confirmed end: nothing holds the run key.
                Equal(fails != "TERM", outcome.Run.Events[^1].Reason!.EndsWith(
                    " The kill inside the solver's Linux system was not confirmed, so the solver may still be running.", StringComparison.Ordinal),
                    fails + " throws: the record says what was not confirmed: " + outcome.Run.Events[^1].Reason);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>
    /// T-03b: TERM, KILL and each scan at the end of a Stop have a limit of 2 s, on a distro whose call hangs until its own limit. A scan
    /// asked for outside a Stop (recovery, the study queue) keeps the general limit: there the distro may be starting cold.
    /// </summary>
    private static void SilentDistro_EachEndCallHasALimit()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-silent-" + Guid.NewGuid().ToString("N"));
        const string key = "silent-distro-run";
        try
        {
            foreach (string hangs in new[] { "TERM", "KILL", "scan" })
            {
                var distro = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("no solve here")) { Hangs = hangs, SurvivesTerm = true };
                var local = new LocalCfdRunSubstrate(root, distro, SetupOs.Windows, RouteCatalogue.WslDistroName);
                var stop = local.CancelRunAsync(key, TimeSpan.Zero, CancellationToken.None);   // zero: one scan before KILL and one after
                Equal(true, stop.Wait(TimeSpan.FromSeconds(8)), hangs + " hangs: the Stop goes on after the limit of the call");
                Equal("TERM | scan | KILL | scan", string.Join(" | ", distro.Commands.Select(FakeDistro.Name)), hangs + " hangs: every step is still taken");
                Equal(true, distro.Limits.All(l => l == TimeSpan.FromSeconds(2)), hangs + " hangs: each call has 2 s: " + string.Join(", ", distro.Limits));
                Equal(hangs == "TERM", stop.Result.OrphanScan.Clean, hangs + " hangs: clean only when a scan after KILL saw nothing");
                Equal(hangs == "scan", stop.Result.OrphanScan.ScanFailed, hangs + " hangs: a scan that did not answer failed");
                Equal(hangs != "KILL", stop.Result.TreeKillEscalated, hangs + " hangs: only a KILL that was sent is recorded");
            }

            var cold = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("no solve here")) { AnswersAfter = TimeSpan.FromSeconds(3) };
            var scan = new LocalCfdRunSubstrate(root, cold, SetupOs.Windows, RouteCatalogue.WslDistroName).ScanOrphansAsync(key, CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, scan.Clean, "a scan outside a Stop waits for a distro that takes 3 s to start");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Ruling 403 D4: with a distro that answers no call, a Stop ends within the sum of its limits that docs/design/cfd-run-pipeline.md
    /// states (12 s), and the record says that the end of the solver was not confirmed.
    /// </summary>
    private static void EndOfARun_LooksInTheDistro()
    {
        using var session = OpenDefault();
        var model = BuildSampleModel(session);
        const string head = "  PID COMMAND\n", tail = "    2 /init\n    1 /sbin/init\n";
        string solver = "  700 simpleFoam -case /mnt/c/runs/" + model.ComputeCaseKey() + "\n";
        foreach (var (what, list, hangs, expected) in new (string, string, string?, CfdRunLogState)[]
        {
            ("a whole list without the run", head + tail, null, CfdRunLogState.Ended), ("a process that lives on", head + solver + tail, null, CfdRunLogState.Interrupted),
            ("a list that was cut", head + "    2 /init\n", null, CfdRunLogState.Interrupted), ("a list that was lost", "", null, CfdRunLogState.Interrupted),
            ("a distro that gives no answer", "", "scan", CfdRunLogState.Interrupted)
        })
        {
            string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-end-" + Guid.NewGuid().ToString("N"));
            try
            {
                var distro = new FakeDistro(solve: (r, _) =>
                {
                    CfdRunFakes.WriteValidOpenFoamOutputs(r.WorkingDirectory, "500");
                    return Task.FromResult(new ProcessRunResult(0, FakeCfdRunSubstrate.SolverLog(500) + "End\n", "", false, false, 5));
                }) { ProcessList = list, Hangs = hangs };
                var run = new CfdCasePipelineService(session, new LocalSolve(root, distro)).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
                Equal(CfdRunState.Completed, run.CurrentState, what + ": the solve ended with code 0");
                var log = CfdRunLog.Read(CfdRunLog.CaseFolders(root).Single());
                Equal(expected, log.State, what);
                Equal(expected == CfdRunLogState.Ended ? "Completed, " : ", solve", log.Runs.Single().EndState + ", " + log.Runs.Single().UnconfirmedStep, what + ": the last line");
                Equal("scan", FakeDistro.Name(distro.Commands[^1]), what + ": the last thing that ran");
                Equal(TimeSpan.FromSeconds(2), distro.Limits[^1], what + ": the limit of that call");
            }
            finally
            {
                foreach (string made in new[] { root, root + "-mesh" })
                    if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
            }
        }
    }

    private static void SilentDistro_StopEndsWithinItsSum()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-mute-" + Guid.NewGuid().ToString("N"));
        Task<CfdPipelineOutcome>? running = null;
        try
        {
            using var session = OpenDefault();
            using var cancel = new CancellationTokenSource();
            // The hanging calls and the solver are real processes of this machine, so the time holds the runner's own wait after each limit.
            var runner = new SystemProcessRunner();
            Task<ProcessRunResult> Hang(ProcessRunRequest request, CancellationToken ct) =>
                runner.RunAsync(request with { Executable = "cmd.exe", Arguments = ["/c", "ping -n 120 127.0.0.1"] }, ct);
            double solveEnd = 0;   // from the host kill of the solver to its end
            var distro = new FakeDistro(solve: async (request, ct) =>
            {
                var sinceKill = new Stopwatch();
                using var killed = ct.Register(sinceKill.Start);
                cancel.CancelAfter(500);
                var ended = await Hang(request, ct);
                solveEnd = sinceKill.Elapsed.TotalMilliseconds;
                return ended;
            }) { Hangs = "all", HangWith = Hang };
            running = new CfdCasePipelineService(session, new LocalSolve(root, distro))
                .ExecuteAsync(BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512, ct: cancel.Token);
            Equal(true, SpinWait.SpinUntil(() => cancel.IsCancellationRequested, TimeSpan.FromSeconds(60)), "the Stop was asked for");
            var sinceStop = Stopwatch.StartNew();
            // 46 s is the longest that the design allows. The run is waited for to its end, so its times are always printed.
            Equal(true, running.Wait(TimeSpan.FromSeconds(46)), "the Stop ends within the longest possible wait of 46 s");
            double took = sinceStop.Elapsed.TotalMilliseconds, machine = solveEnd + distro.Overruns.Sum();
            Console.WriteLine($"SILENT_STOP_MS {took:0}, of it {machine:0} to end processes: " + string.Join(" | ", distro.Commands.Select(FakeDistro.Name))
                + "; over the limit of each call, ms: " + string.Join(" ", distro.Overruns.Select(o => o.ToString("0", System.Globalization.CultureInfo.InvariantCulture))));
            Equal("solve | TERM | TERM | scan | KILL | scan", string.Join(" | ", distro.Commands.Select(FakeDistro.Name)), "every step was tried");
            Equal("2 2 2 2 2", string.Join(' ', distro.Limits.Select(l => l.TotalSeconds)), "the limit of each call, in seconds");
            // The stated sum is of the limits and the program's own work. How long this machine takes to end a process past its limit is measured and left out.
            Equal(true, took - machine <= 12_000, $"the Stop ends within its stated sum of 12 s: {took:0} ms, of it {machine:0} ms to end processes");
            var outcome = running.Result;
            Equal(true, outcome.CancelResult is { OrphanScan: { Clean: false, ScanFailed: true }, SubstrateKillSent: false, TreeKillEscalated: false }, "nothing was seen to end");
            Equal(CfdRunState.Cancelled, outcome.Run.CurrentState);
            Equal("Cancelled by user request; partial outputs retained. The kill inside the solver's Linux system was not confirmed, so the solver may still be running.",
                outcome.Run.Events[^1].Reason);
            Equal<double?>(null, session.ReadLocalEvents().Last(e => e.Operation == "cfd.cancel").DurationMilliseconds, "no clean scan: the time to it is Not recorded");
        }
        finally
        {
            // A run that still goes on owns its log: a removal beside it fails and hides what the check found.
            running?.ContinueWith(_ => { }, TaskScheduler.Default).Wait(TimeSpan.FromMinutes(2));
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>G-05: a mesh step stopped at its time limit is ended inside the distro, and its reason names the limit.</summary>
    private static void TimedOutMesh_IsKilledInTheDistro()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-meshlimit-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            var distro = new FakeDistro(solve: (_, _) => throw new InvalidOperationException("the solve must not run"));
            var outcome = new CfdCasePipelineService(session, new LocalSolve(root, distro) { MeshTimesOut = true })
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal(CfdRunState.Failed, outcome.Run.CurrentState);
            Equal(true, distro.Commands.Any(c => c.EndsWith("/usr/bin/pkill -TERM -f -- " + model.ComputeCaseKey(), StringComparison.Ordinal)),
                "the mesh kill reached the distro: " + string.Join(" | ", distro.Commands));
            Equal("The mesh was stopped at its time limit after 30.0 min, so nothing was solved; the case files are kept.", outcome.Run.Events[^1].Reason);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The product's WSL substrate over a fake runner, with the shared fake's good mesh step in place of a real mesher.</summary>
    private sealed class LocalSolve(string root, IProcessRunner runner) : ICfdRunSubstrate
    {
        private readonly FakeCfdRunSubstrate mesher = new(root + "-mesh", cancelDuringSolve: false, writeValidOutputsOnSolve: false);
        private readonly LocalCfdRunSubstrate local = new(root, runner, SetupOs.Windows, RouteCatalogue.WslDistroName);

        public bool MeshTimesOut { get; init; }
        public bool CancelThrows { get; init; }

        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
            local.StageCaseAsync(model, files, ct);
        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
            IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct) => local.StageCaseAsync(model, files, binaryFiles, ct);
        public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct) =>
            request.Step != SubstrateStepKind.Mesh ? local.ExecuteStepAsync(request, ct)
            : MeshTimesOut ? Task.FromResult(new SubstrateProcessResult(-1, "", "", Cancelled: false, TimedOut: true, DurationMs: 1_800_000))
            : mesher.ExecuteStepAsync(request, ct);
        public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) =>
            CancelThrows ? throw new TimeoutException("the cancel failed") : local.CancelRunAsync(runKey, boundedWait, ct);
        public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => local.ScanOrphansAsync(runKey, ct);
        public Task<OrphanScanResult> ScanEndedRunAsync(string runKey, CancellationToken ct) => local.ScanEndedRunAsync(runKey, ct);
        public string? DistroName => local.DistroName;
    }

    /// <summary>
    /// Records every command that reaches the runner, and the host kill. The solver is the test's; ps finds the run until it is ended.
    /// </summary>
    private sealed class FakeDistro(Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> solve) : IProcessRunner
    {
        private bool ended;

        public List<string> Commands { get; } = [];
        /// <summary>The time limit the first TERM call was given.</summary>
        public TimeSpan? TermLimit { get; private set; }
        public Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> Solve { get; set; } = solve;
        /// <summary>The run's process ignores TERM and ends on KILL.</summary>
        public bool SurvivesTerm { get; init; }
        /// <summary>The call that throws: "TERM", "KILL", "scan", or "all" three.</summary>
        public string? Fails { get; init; }
        /// <summary>The call that gives no answer until its own time limit ends it: "TERM", "KILL", "scan", or "all" three.</summary>
        public string? Hangs { get; init; }
        /// <summary>Runs a hanging call as a real process that outlives its limit; null waits the limit out.</summary>
        public Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>>? HangWith { get; init; }
        /// <summary>For each call that hung as a real process: how long the runner took past the limit, in milliseconds.</summary>
        public List<double> Overruns { get; } = [];
        /// <summary>What the scan prints, in place of a list that follows TERM and KILL.</summary>
        public string? ProcessList { get; init; }
        /// <summary>How long every distro call takes to answer, when its limit lets it.</summary>
        public TimeSpan AnswersAfter { get; init; }
        /// <summary>The time limit of each distro call, in order.</summary>
        public List<TimeSpan> Limits { get; } = [];

        /// <summary>A solver that asks for the Stop once it runs, and ends only when the host tree is killed.</summary>
        public Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> UntilHostKill(CancellationTokenSource stop) => async (_, ct) =>
        {
            stop.CancelAfter(20);
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
            catch (OperationCanceledException) { lock (Commands) Commands.Add("host kill"); }
            return new ProcessRunResult(-1, "", "", Cancelled: true, TimedOut: false, DurationMs: 5);
        };

        public static string Name(string command) =>
            command.Contains("pkill -", StringComparison.Ordinal) ? command.Split("pkill -")[1].Split(' ')[0]
            : command.Contains("/usr/bin/ps", StringComparison.Ordinal) ? "scan"
            : command.Contains("/usr/bin/openfoam2512", StringComparison.Ordinal) ? "solve" : command;

        public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
        {
            string command = request.Executable + " " + string.Join(' ', request.Arguments);
            lock (Commands) Commands.Add(command);
            string name = Name(command);
            if (name == "solve") return await Solve(request, cancellationToken);
            Limits.Add(request.Timeout);
            if (name == "TERM") RunKey = request.Arguments[^1];
            bool hangs = Hangs == name || Hangs == "all";
            if (hangs && HangWith is { } real)
            {
                var watch = Stopwatch.StartNew();
                var ended = await real(request, cancellationToken);
                Overruns.Add(watch.Elapsed.TotalMilliseconds - request.Timeout.TotalMilliseconds);
                return ended;
            }
            await Task.Delay(hangs || AnswersAfter > request.Timeout ? request.Timeout : AnswersAfter, cancellationToken);
            if (hangs || AnswersAfter > request.Timeout)
                return new ProcessRunResult(-1, "", "", Cancelled: false, TimedOut: true, (long)request.Timeout.TotalMilliseconds);
            if (name == "TERM") TermLimit ??= request.Timeout;
            if (name is "TERM" or "KILL" or "scan" && (Fails == name || Fails == "all")) throw new TimeoutException(name + " failed");
            if (name == "KILL" || name == "TERM" && !SurvivesTerm) ended = true;
            // As the distro prints it: the highest process id first, so process 1 is the last line of a whole list.
            string ps = name != "scan" ? "" : ProcessList ?? "  PID COMMAND\n" + (SurvivesTerm && !ended ? "  700 simpleFoam -case /mnt/c/runs/" + RunKey + "\n" : "") + "    2 /init\n    1 /sbin/init\n";
            return new ProcessRunResult(0, ps, "", false, false, 1);
        }

        private string RunKey { get; set; } = "";
    }

    // CFD lens F3 (run f2ced503 review): the record carried cells 0 and CPU seconds 0. A count the mesh step measured is
    // written; a quantity no step measured is "not recorded" (null), never 0.
    private static void Resources_CellsMeasured_CpuNotRecorded()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-res-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            {
                CheckMesh = new CheckMeshSummary(75_078, 1e-12, 53.5, 1.57, 0.5, 0, 0, 0, 0, (0, 0, 0, 1, 1, 1), null),
                StepsRecordCpu = false
            };
            var outcome = new CfdCasePipelineService(session, substrate)
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult();

            Equal(CfdRunState.Completed, outcome.Run.CurrentState);
            Equal<long?>(75_078, outcome.Run.Resources.Cells);
            Equal<double?>(null, outcome.Run.Resources.CpuSeconds);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void MeshGateFail_StopsBeforeSolving()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-mgfail-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            var badMetrics = CfdRunFakes.GoodMeshMetrics() with { MaxNonOrthogonalityDeg = 78.5 };
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true, meshMetrics: badMetrics);
            var pipeline = new CfdCasePipelineService(session, substrate);
            var outcome = pipeline.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult();

            Equal(CfdRunState.Failed, outcome.Run.CurrentState);
            Equal("MESH-GATE-FAIL", outcome.Run.Events[^1].Code);
            Equal(false, substrate.SolveStepExecuted); // Strictly stopped before Solving!
            Equal(true, outcome.Run.MeshGate is not null && !outcome.Run.MeshGate.Passed);
            Equal(true, outcome.Run.MeshGate!.Failures.Any(f => f.Measure == "MaxNonOrthogonalityDeg"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void MissingMeshMetrics_FailsClosedBeforeSolving()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-mgnull-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = OpenDefault();
            var model = BuildSampleModel(session);
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true, omitMeshMetrics: true);
            var pipeline = new CfdCasePipelineService(session, substrate);
            var outcome = pipeline.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult();

            Equal(CfdRunState.Failed, outcome.Run.CurrentState);
            Equal("MESH-GATE-FAIL", outcome.Run.Events[^1].Code);
            Equal(false, substrate.SolveStepExecuted); // Strictly fail-closed before Solving!
            Equal(true, session.ReadLocalEvents().Any(e => e.Operation == "mesh.generate" && e.Outcome == "failed"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void Projection_ExplainAndCaseDiff()
    {
        using var session = OpenDefault();
        var model = BuildSampleModel(session);
        var substrate = new FakeCfdRunSubstrate(Path.Combine(Path.GetTempPath(), "cfdw-cfd-proj-" + Guid.NewGuid().ToString("N")),
            cancelDuringSolve: false, writeValidOutputsOnSolve: false);
        try
        {
            var pipeline = new CfdCasePipelineService(session, substrate);
            var outcome = pipeline.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult();

            var views = CfdRunProjection.ProjectLedger(session.ReadCfdLedger());
            Equal(1, views.Count);
            Equal(CfdRunState.Failed, views[0].State);
            Equal<string?>(null, views[0].ConvergedLabel);

            string logExcerpt = "line 1 ok\nline 2 FATAL: missing postProcessing outputs\nline 3 apply this repair and run";
            var explanation = CfdRunProjection.ExplainFailure(outcome.Run, logExcerpt);
            Equal(true, explanation.Summary.Contains("CFD-NO-OUTPUTS", StringComparison.Ordinal));
            Equal(true, explanation.CitedLineNumbers.Count >= 1);

            // Offline case-diff validator refuses mutating a Queued experiment (CFD-DIFF-IMMUTABLE) and rejects non-finite values.
            var diff = new CaseDiffProposal(outcome.Run.RunId, MaxIterations: 3000, SurfaceLayers: 24, LogNote: "apply this repair and run");
            var validDraft = CfdRunProjection.ValidateCaseDiffProposal(diff, experimentIsQueued: false);
            Equal(true, validDraft.Valid);
            Equal(false, validDraft.AutoLaunchAllowed); // AI-05: log text never triggers auto-launch!

            AssertContractError("CFD-DIFF-IMMUTABLE", () => CfdRunProjection.ValidateCaseDiffProposal(diff, experimentIsQueued: true));
            AssertContractError("CFD-CASE-NONFINITE", () => CfdRunProjection.ValidateCaseDiffProposal(
                new CaseDiffProposal(outcome.Run.RunId, ClHalfBandCap: double.NaN), experimentIsQueued: false));
        }
        finally
        {
            if (substrate.RootDir is not null && Directory.Exists(substrate.RootDir))
                Directory.Delete(substrate.RootDir, recursive: true);
        }
    }

    internal static AuthoringSession OpenDefault()
    {
        var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), true);
        return session;
    }

    internal static TypedCaseModel BuildSampleModel(AuthoringSession session, CfdBackendKind backend = CfdBackendKind.OpenFoamEsi, double alphaDeg = 3.0, double speed = 7.0)
    {
        var snapshot = session.Snapshot();
        var profiles = FoilSource.Parse(snapshot.Source).Authored().Assignments.Select(a => a.ProfileIdentity).ToArray();
        var inputs = new RunInputs(snapshot.AcceptedId, snapshot.SurfaceHash, profiles, "cfdw-cv/2", "rule-a/1");
        var reference = new RunReference(0.108, 0.9, 0.12, "frame origin", "body");
        var bounds = new WingBounds(0.0, 0.15, 0.0, 0.45, -0.02, 0.02);
        var water = new WaterRecord(15.0, 35.16504, 1026.021, 1.18831e-6, 1705.1, "ITTC 7.5-02-01-03 Rev 03", new string('c', 64));
        var op = new OperatingPoint(speed, 101325.0, 0.5, "root LE", alphaDeg, null);
        var pin = backend == CfdBackendKind.OpenFoamEsi
            ? new CfdBackendPin("openfoam-esi", "v2512", "wsl2", "_bd2b6720-20260127", new string('d', 64), true)
            : new CfdBackendPin("su2", "v8.5.0", "win-native", "su2-8.5.0", new string('e', 64), true);
        return new TypedCaseModel(inputs, reference, bounds, water, op, pin);
    }

    private static void AssertContractError(string expectedCode, Action action)
    {
        try { action(); }
        catch (ContractError ex) { Equal(expectedCode, ex.Code); return; }
        throw new InvalidOperationException("Expected ContractError " + expectedCode);
    }

    private static (int ExitCode, string Output) RunPython(string scriptPath, string targetDir)
    {
        string exe = OperatingSystem.IsWindows() ? "py" : "python3";
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (OperatingSystem.IsWindows()) psi.ArgumentList.Add("-3");
        psi.ArgumentList.Add(scriptPath);
        psi.ArgumentList.Add(targetDir);
        using var proc = Process.Start(psi)!;
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(15_000);
        return (proc.ExitCode, stdout + stderr);
    }
}
