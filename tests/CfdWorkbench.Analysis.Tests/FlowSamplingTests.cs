using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// The velocity sample a converged 3D wing run takes after it is recorded (Ruling 334, Ruling 335, Ruling 336 item 4): the pipeline
/// writes the sampling dictionary from the run's wall sample and runs the step; the bundle writer reduces the sample into the flow
/// bundle; the raw sample stays out of the flow folder and is a heavy directory for retention; a failed step keeps the run's label,
/// is named, and leaves the flow view's reason.
/// </summary>
internal static class FlowSamplingTests
{
    private const string Time = "500";

    internal static void Run()
    {
        Check("Pipeline_FlowSample_ConvergedWing_ReducedIntoTheBundle_RawSampleHeavyNotInFlow", ConvergedWingSampled);
        Check("Pipeline_FlowSample_Failed_LabelKept_FailureNamed_FlowSaysWhy", FailedSampleKeepsLabel);
        Check("Pipeline_FlowSample_StoppedAtItsTimeLimit_IsKilled", TimedOutSampleIsKilled);
        Check("Pipeline_FlowSample_NotTakenForASectionOrAStoppedSolve", NotTaken);
        LiveMeasure8c31();
    }

    /// <summary>
    /// Item 2 (Ruling 334): the product's own sampling step on a copy of the converged 30-knot run 8c31ebd5 (reconstructed time 936,
    /// its processor folders beside it), in the solver distro: wall time, the largest process's memory, the case folder's peak growth,
    /// the raw sample's size and the reduced bundle's size. Set CFDW_FLOW_SAMPLE_CASE_8C31 to the copy (never the run's own folder: the
    /// step writes into it). docs/proof/flow-sampling-measure runs it alone, under the machine lease.
    /// </summary>
    private static void LiveMeasure8c31()
    {
        string? dir = Environment.GetEnvironmentVariable("CFDW_FLOW_SAMPLE_CASE_8C31");
        if (string.IsNullOrWhiteSpace(dir))
        {
            Console.WriteLine("SKIP FlowSample_Live_Run8c31ebd5_TimeDiskAndReducedBundle needs a copy of the run's case (set CFDW_FLOW_SAMPLE_CASE_8C31)");
            return;
        }
        Check("FlowSample_Live_Run8c31ebd5_TimeDiskAndReducedBundle", () =>
        {
            static string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
            string[] logs = Directory.GetFiles(dir, "log.*").Order(StringComparer.Ordinal).ToArray();
            var logsBefore = logs.ToDictionary(f => f, Hash);
            var outputsBefore = Directory.GetDirectories(Path.Combine(dir, "postProcessing")).SelectMany(Directory.GetDirectories)
                .Select(d => Path.GetRelativePath(dir, d)).Order(StringComparer.Ordinal).ToArray();
            long baseline = Bytes(dir);

            var clock = System.Diagnostics.Stopwatch.StartNew();
            string time = FlowFieldSampling.WriteDictionary(dir);
            long peak = baseline;
            using var done = new CancellationTokenSource();
            var poll = Task.Run(async () =>
            {
                while (!done.IsCancellationRequested)
                {
                    peak = Math.Max(peak, Bytes(dir));
                    try { await Task.Delay(1000, done.Token); } catch (OperationCanceledException) { }
                }
            });
            var substrate = new LocalCfdRunSubstrate(Path.Combine(dir, "..", "appdata"));
            var step = substrate.ExecuteStepAsync(new SubstrateStepRequest(new string('8', 64), dir, Path.Combine(dir, ".home"), CfdBackendKind.OpenFoamEsi,
                SubstrateStepKind.SampleFlow), CancellationToken.None).GetAwaiter().GetResult();
            double sampleSeconds = clock.Elapsed.TotalSeconds;
            done.Cancel();
            poll.GetAwaiter().GetResult();
            peak = Math.Max(peak, Bytes(dir));
            var sample = FlowFieldSampling.Judge(dir, time, step);
            Must(sample.Succeeded, "the sampling step: " + sample.Failure + "\n" + step.StandardError[^Math.Min(2000, step.StandardError.Length)..]);

            string sampleDir = Path.Combine(dir, "postProcessing", FlowFieldSampling.SampleObject);
            long sampleBytes = Bytes(sampleDir);
            const double halfSpan = 0.45, speed = 15.433332999999999, alpha = 3.0;
            var request = new FlowExtractionRequest(dir, "8c31ebd5", "r1", new string('a', 64), new string('b', 64), halfSpan, speed, alpha, 1026.021, 1705.0,
                null, 2.0, [new FlowProfileStation(0.0, "root-section"), new FlowProfileStation(1.0, "tip-section")], "v2512", "Spalart-Allmaras");
            clock.Restart();
            var (flow, path) = StudioFlowStore.ExtractAndWrite(request);
            double reduceSeconds = clock.Elapsed.TotalSeconds;
            long bundleBytes = new FileInfo(path).Length;

            Must(flow.FlowFieldSource == $"postProcessing/flowField/{time}: near, tip" && flow.Streamlines.Count >= FlowArtifactExtractor.MinStreamlines,
                "the bundle is traced from the new sample: " + flow.FlowFieldSource + ", " + flow.Streamlines.Count + " streamlines");
            Must(bundleBytes <= FlowArtifactExtractor.MaxBundleBytes, "the bundle stays under 35 MB");
            Must(logs.All(f => Hash(f) == logsBefore[f]), "the solve's own logs are unchanged");
            var outputsAfter = Directory.GetDirectories(Path.Combine(dir, "postProcessing")).SelectMany(Directory.GetDirectories)
                .Select(d => Path.GetRelativePath(dir, d)).Where(d => !d.StartsWith(Path.Combine("postProcessing", FlowFieldSampling.SampleObject), StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).ToArray();
            Must(outputsAfter.SequenceEqual(outputsBefore), "no other function object wrote a time: " + string.Join(", ", outputsAfter.Except(outputsBefore)));
            Must(CfdRunRetention.HeavyDirectories(dir).Contains(sampleDir), "the raw sample is heavy for retention");

            static string Mb(long b) => (b / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"MEASURE FlowSample_Run8c31ebd5 time {time} ranks {step.Ranks} wall {sampleSeconds / 60:0.00} min (step {step.DurationMs / 60000.0:0.00} min) "
                + $"peak-rss {(step.PeakRssBytes is { } rss ? Mb(rss) + " MB" : "not recorded")} case {Mb(baseline)} MB peak {Mb(peak)} MB growth {Mb(peak - baseline)} MB "
                + $"raw-sample {Mb(sampleBytes)} MB bundle {bundleBytes / 1048576.0:0.00} MB reduce {reduceSeconds:0.0} s streamlines {flow.Streamlines.Count} cores {flow.VortexRibbons.Count}"));
        });
    }

    private static long Bytes(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Sum(f => { try { return f.Length; } catch (IOException) { return 0L; } });

    private static void ConvergedWingSampled()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var substrate = new SamplingSubstrate(root, dir =>
            {
                StudioAnalysisTests.WriteFieldSample(dir, Time);
                return new SubstrateProcessResult(0, "", "", false, false, 1234, Ranks: 16, PeakRssBytes: 4_000_000_000L);
            });
            var outcome = new CfdCasePipelineService(session, substrate)
                .ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            string caseDir = substrate.CaseDirectory!;

            Must(outcome.ConvergedLabel is not null && outcome.Run.CurrentState == CfdRunState.Completed, "the stub run converges: " + Describe(outcome));
            Must(substrate.SampleRequest is { } r && r.CaseDirectory == caseDir && r.RunKey == outcome.Run.RunKey,
                "the pipeline runs the sampling step on the run's own case");
            string dict = File.ReadAllText(Path.Combine(caseDir, "system", "flowFieldSample"));
            Must(dict.Contains("type sets;", StringComparison.Ordinal) && dict.Contains("near", StringComparison.Ordinal)
                 && dict.Contains("tip", StringComparison.Ordinal) && dict.Contains("fields (U);", StringComparison.Ordinal),
                "the sampling dictionary is written from the wall sample before the step runs");
            Must(outcome.FlowSample is { Succeeded: true, TimeName: Time, DurationMs: 1234 }, "the sample is reported taken: " + outcome.FlowSample);

            var (flow, path) = StudioFlowStore.ExtractAndWrite(StudioAnalysisTests.Request(caseDir));
            Must(flow.FlowFieldSource == $"postProcessing/flowField/{Time}: near, tip" && flow.FlowFieldNote is null,
                "the bundle is traced from the run's sample, got " + flow.FlowFieldSource + " / " + flow.FlowFieldNote);
            Must(flow.Streamlines.Count >= FlowArtifactExtractor.MinStreamlines && flow.VortexRibbons.Count > 0, "streamlines and a core");

            string flowDir = Path.Combine(caseDir, StudioFlowStore.FolderName);
            var inFlow = Directory.GetFiles(flowDir, "*", SearchOption.AllDirectories);
            Must(inFlow.Length == 1 && inFlow[0] == path && path.EndsWith(FlowArtifactExtractor.BundleExtension, StringComparison.Ordinal),
                "the flow folder holds the bundle alone, never the raw sample (Ruling 336 item 4): " + string.Join(", ", inFlow.Select(Path.GetFileName)));
            string sampleDir = Path.Combine(caseDir, "postProcessing", FlowFieldSampling.SampleObject);
            long sampleBytes = Directory.GetFiles(sampleDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            Must(new FileInfo(path).Length < sampleBytes, $"the bundle is a reduction of the sample: {new FileInfo(path).Length} of {sampleBytes} bytes");
            Must(CfdRunRetention.HeavyDirectories(caseDir).Contains(sampleDir), "the raw sample is a heavy directory for retention (D6)");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void FailedSampleKeepsLabel()
    {
        foreach (var (exitCode, expect) in new[] { (1, "exited with code 1"), (0, "wrote no sample at time " + Time) })
        {
            string root = NewRoot();
            try
            {
                using var session = CfdRunPipelineTests.OpenDefault();
                var substrate = new SamplingSubstrate(root, _ => new SubstrateProcessResult(exitCode, "", "", false, false, 50));
                var outcome = new CfdCasePipelineService(session, substrate)
                    .ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();

                Must(substrate.SampleRequest is not null, $"exit {exitCode}: the step ran");
                Must(!substrate.CancelCalled, $"exit {exitCode}: a step that ended by itself needs no kill");
                Must(outcome.ConvergedLabel is { } label
                     && label == CfdRunStateMachine.FormatConvergedLabel(outcome.Run.ResidualSummary, true, outcome.Run.MeshGate)
                     && outcome.Run.CurrentState == CfdRunState.Completed, $"exit {exitCode}: the run keeps its state and its converged label");
                var stored = session.ReadCfdLedger().Runs.Single(s => s.Run.RunId == outcome.Run.RunId).Run;
                Must(stored.CurrentState == CfdRunState.Completed && stored.Events.Count == outcome.Run.Events.Count, $"exit {exitCode}: the recorded run is unchanged");
                Must(outcome.FlowSample is { Succeeded: false } sample && sample.FailureCode == FlowFieldSampling.FailedCode
                     && sample.Failure!.StartsWith("The velocity sampling", StringComparison.Ordinal) && sample.Failure.Contains(expect, StringComparison.Ordinal),
                    $"exit {exitCode}: the failure is named: " + outcome.FlowSample);

                var (flow, _) = StudioFlowStore.ExtractAndWrite(StudioAnalysisTests.Request(substrate.CaseDirectory!));
                Must(flow.FlowFieldSource is null && flow.Streamlines.Count == 0 && flow.FlowFieldNote == FlowArtifactExtractor.NoVelocitySampleNote,
                    $"exit {exitCode}: the flow view keeps its reason: " + flow.FlowFieldNote);
            }
            finally { Directory.Delete(root, recursive: true); }
        }
    }

    /// <summary>G-05: a sampling step stopped at its time limit is ended inside the distro too; the runner's limit ends wsl.exe only.</summary>
    private static void TimedOutSampleIsKilled()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var substrate = new SamplingSubstrate(root, _ => new SubstrateProcessResult(-1, "", "", Cancelled: false, TimedOut: true, 50));
            var outcome = new CfdCasePipelineService(session, substrate)
                .ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Must(outcome.FlowSample is { Succeeded: false } && outcome.ConvergedLabel is not null, "the sample failed and the run keeps its label: " + outcome.FlowSample);
            Must(substrate.CancelCalled, "the sampling kill was issued");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void NotTaken()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
            var section = CfdCaseRun.Model(session, CfdCaseKind.Section, OperatingPoints.Custom(6.0, 2.0, 0.5), water);
            var sectionRun = new SamplingSubstrate(Path.Combine(root, "section"), Fails);
            var sectionOutcome = new CfdCasePipelineService(session, sectionRun).ExecuteAsync(section, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Must(sectionOutcome.ConvergedLabel is not null && sectionRun.SampleRequest is null && sectionOutcome.FlowSample is null,
                "a converged 2D section run takes no velocity sample: " + Describe(sectionOutcome) + ", step " + (sectionRun.SampleRequest is not null));

            var stopped = new SamplingSubstrate(Path.Combine(root, "stopped"), Fails, solveTimesOut: true);
            var stoppedOutcome = new CfdCasePipelineService(session, stopped)
                .ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Must(stoppedOutcome.ConvergedLabel is null && stopped.SampleRequest is null && stoppedOutcome.FlowSample is null,
                "a solve stopped at its time limit takes no velocity sample");
        }
        finally { Directory.Delete(root, recursive: true); }

        static SubstrateProcessResult Fails(string _) => throw new InvalidOperationException("the sampling step must not run");
    }

    private static string Describe(CfdPipelineOutcome o) =>
        $"{o.Run.CurrentState}, label {o.ConvergedLabel ?? "none"}, last event {o.Run.Events[^1].Code} {o.Run.Events[^1].Reason}";

    private static void Must(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static string NewRoot() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-flowsample-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>
    /// The converged stub run, with the Studio fixture wing's wall sample as the solve's own (time 500), and a sampling step that
    /// <paramref name="sample"/> answers in place of the solver.
    /// </summary>
    private sealed class SamplingSubstrate(string root, Func<string, SubstrateProcessResult> sample, bool solveTimesOut = false) : ICfdRunSubstrate
    {
        public string? DistroName => "fake-distro";
        private readonly FakeCfdRunSubstrate inner = new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { OnSolveOutputs = UseFixtureWallSample, SolveTimesOut = solveTimesOut, DistroCores = 16 };

        public string? CaseDirectory => inner.LastCaseDirectory;
        public bool CancelCalled => inner.CancelCalled;
        public SubstrateStepRequest? SampleRequest { get; private set; }

        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
            inner.StageCaseAsync(model, files, ct);

        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
            IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct) => inner.StageCaseAsync(model, files, binaryFiles, ct);

        public Task<int?> ReadCoreCountAsync(CancellationToken ct) => inner.ReadCoreCountAsync(ct);

        public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
        {
            if (request.Step != SubstrateStepKind.SampleFlow) return inner.ExecuteStepAsync(request, ct);
            SampleRequest = request;
            return Task.FromResult(sample(request.CaseDirectory));
        }

        public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) => inner.CancelRunAsync(runKey, boundedWait, ct);
        public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => inner.ScanOrphansAsync(runKey, ct);

        /// <summary>Replaces the stub's two-point wall sample with the Studio fixture wing's, so the boxes and the bundle have a wing.</summary>
        private static void UseFixtureWallSample(string caseDir)
        {
            string fixture = StudioAnalysisTests.WriteFixtureCase();
            try
            {
                foreach (string obj in new[] { "wingSurface" })
                {
                    string to = Path.Combine(caseDir, "postProcessing", obj, Time);
                    if (Directory.Exists(to)) Directory.Delete(to, recursive: true);
                    Directory.CreateDirectory(to);
                    foreach (string file in Directory.GetFiles(Path.Combine(fixture, "postProcessing", obj, Time)))
                        File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
                }
            }
            finally { Directory.Delete(fixture, recursive: true); }
        }
    }
}
