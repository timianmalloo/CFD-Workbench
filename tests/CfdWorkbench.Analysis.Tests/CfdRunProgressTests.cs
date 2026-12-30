using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>The wing case the app runs, what a running case reports, and the request that keeps the laptop awake.</summary>
internal static class CfdRunProgressTests
{
    private static readonly OperatingPoint Op = OperatingPoints.Custom(6.0, 2.0, 0.5);
    private static readonly WaterRecord Water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);

    internal static void Run()
    {
        Check("CfdCaseRun_Wing_StructuredMesh_BoundsFromTheStagedStl_RetryKeepsItsCase", WingModel);
        Check("Pipeline_ShortDistro_WingRefusedInWordsBeforeStaging_SectionAndUnreadCountRun", ShortDistro_RefusedBeforeStaging);
        Check("Pipeline_Progress_EveryState_AndTheSolversLastFinishedIteration", ProgressStatesAndIterations);
        Check("ForceTail_HalfWrittenRow_MissingFile_HeaderOnly", ForceTail);
        if (!OperatingSystem.IsWindows()) Console.WriteLine("SKIP StayAwake_DisplayRequired_WhileARunIsGoing_ReleasedAfter windows-only");
        else Check("StayAwake_DisplayRequired_WhileARunIsGoing_ReleasedAfter", HeldAwakeDuringARun);
        if (OperatingSystem.IsWindows()) Check("StayAwake_Dispose_ClearsImmediately_AndIsIdempotent", RepeatedHoldAndRelease);
        else Console.WriteLine("SKIP StayAwake_Dispose_ClearsImmediately_AndIsIdempotent windows-only");
    }

    private static void RepeatedHoldAndRelease()
    {
        bool observeDisplay = !DisplayRequired();
        for (int cycle = 1; cycle <= 20; cycle++)
        {
            using var hold = StayAwake.Hold("Testing display request release") ?? throw new InvalidOperationException("Windows refused the display request");
            // Keep the kernel handle alive past Dispose. A second clear can succeed only if our request
            // was still outstanding, even when a foreign request masks the machine-wide bit.
            SafeFileHandle handle = Request(hold);
            bool retained = false;
            try
            {
                handle.DangerousAddRef(ref retained);
                // Machine-wide SystemExecutionState is aggregated asynchronously by umpo and can lag
                // tight back-to-back cycles on loaded headless VMs; observe it once with a bounded
                // settle while proving synchronous per-handle release on every cycle below.
                if (cycle == 1 && observeDisplay) Equal(true, WaitDisplayRequired(true), "cycle 1 held");
                if (cycle == 2) Equal(true, PowerClearRequest(handle.DangerousGetHandle(), 0), "cycle 2 held no display request");
                hold.Dispose();
                Equal(false, PowerClearRequest(handle.DangerousGetHandle(), 0), $"cycle {cycle} still had a display request");
                if (cycle == 1 && observeDisplay) NoteIfStillRequired("StayAwake_Dispose_ClearsImmediately_AndIsIdempotent");
                hold.Dispose();
            }
            finally
            {
                if (retained) handle.DangerousRelease();
            }
            Equal(true, handle.IsClosed, $"cycle {cycle} handle closed");
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "request")]
    private static extern ref SafeFileHandle Request(StayAwake hold);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PowerClearRequest(IntPtr request, int type);

    private static void WingModel()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var wing = CfdCaseRun.Model(session, CfdCaseKind.Wing, Op, Water);
            var stl = StlExport.Check(CfdCasePipelineService.BuildWingStl(session).Bytes);
            Equal(MeshGenerator.Structured, wing.EffectiveMesh.Mesher, "the mesh that passes the gate");
            Equal<SectionCase?>(null, wing.Section, "not a section case");
            Equal((stl.MinXMm / 1000.0, stl.MaxXMm / 1000.0, stl.MinYMm / 1000.0, stl.MaxYMm / 1000.0, stl.MinZMm / 1000.0, stl.MaxZMm / 1000.0),
                (wing.Bounds.MinX, wing.Bounds.MaxX, wing.Bounds.MinY, wing.Bounds.MaxY, wing.Bounds.MinZ, wing.Bounds.MaxZ), "the staged wing's own bounds, in metres");

            var section = CfdCaseRun.Model(session, CfdCaseKind.Section, Op, Water);
            Equal("Root", section.Section?.Station, "the section case is the root station");

            // A Retry is the same case again, whatever the box and the Analysis conditions say now.
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
            var otherOp = OperatingPoints.Custom(4.0, 1.0, 0.5);
            foreach (var (model, otherKind) in new[] { (wing, CfdCaseKind.Section), (section, CfdCaseKind.Wing) })
            {
                var prior = new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
                var retry = CfdCaseRun.Model(session, otherKind, otherOp, Water, prior);
                Equal(model.ComputeCaseKey(), retry.ComputeCaseKey(), $"a Retry of the {(model.Section is null ? "wing" : "section")} case");
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>FR-079: a distro with fewer cores than the wing case's ranks is refused before anything is staged; a section case and an unread count are not.</summary>
    private static void ShortDistro_RefusedBeforeStaging()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var wing = CfdCaseRun.Model(session, CfdCaseKind.Wing, Op, Water);
            var section = CfdCaseRun.Model(session, CfdCaseKind.Section, Op, Water);

            var short8 = new FakeCfdRunSubstrate(NewRoot(), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { DistroCores = 8 };
            var refused = new CfdCasePipelineService(session, short8).ExecuteAsync(wing, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal(CfdRunState.Failed, refused.CurrentState, "8 cores: refused");
            Equal("CFD-CORES-SHORT", refused.Events[^1].Code, "the typed code");
            string reason = refused.Events[^1].Reason ?? "";
            Equal(true, reason.Contains("16", StringComparison.Ordinal) && reason.Contains('8'), "the words name both counts: " + reason);
            Equal<string?>(null, short8.LastCaseDirectory, "nothing staged");
            Equal(false, short8.MeshStepExecuted, "nothing meshed");

            var sectionOn8 = new FakeCfdRunSubstrate(NewRoot(), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { DistroCores = 8 };
            new CfdCasePipelineService(session, sectionOn8).ExecuteAsync(section, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            Equal(true, sectionOn8.MeshStepExecuted, "the 2D section needs one rank, so 8 cores run it");

            foreach (int? cores in new int?[] { 16, 20, null })
            {
                var enough = new FakeCfdRunSubstrate(NewRoot(), cancelDuringSolve: false, writeValidOutputsOnSolve: true) { DistroCores = cores };
                var seen = new Recorder();
                new CfdCasePipelineService(session, enough, progress: seen).ExecuteAsync(wing, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
                Equal(true, enough.MeshStepExecuted, $"{cores?.ToString() ?? "unread"} cores: the wing is meshed");
                // Ruling 335: an unreadable count lets the run go on, and the run's reports say it could not be read.
                Equal(cores is null, seen.All.Any(p => p.Note == StructuredCase.CoreCountUnreadNote), $"{cores?.ToString() ?? "unread"} cores: the stream's note");
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void ProgressStatesAndIterations()
    {
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session);
            var seen = new Recorder();
            var solver = new SolvingSubstrate(root, seen);
            var run = new CfdCasePipelineService(session, solver, progress: seen) { ProgressInterval = TimeSpan.FromMilliseconds(5) }
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;

            var all = seen.All;
            string states = string.Join(",", all.Select(p => p.State).Aggregate(new List<CfdRunState>(), (l, s) => { if (l.Count == 0 || l[^1] != s) l.Add(s); return l; }));
            Equal($"Readiness,Meshing,MeshGate,Solving,Harvesting,{run.CurrentState}", states, "each state once, in order");
            Equal(true, all.All(p => p.RunId == run.RunId && p.RunKey == run.RunKey && p.MaxIterations == model.MaxIterations), "every report names the run");
            Equal<string?>(null, all[0].CaseDirectory, "no case folder before it is staged");
            Equal(true, all.Skip(1).All(p => p.CaseDirectory == solver.CaseDirectory), "then the folder the solver writes in");
            var iterations = all.Where(p => p.Iteration is not null).ToArray();
            // The stub then writes the finished run's files, which a last poll may or may not see.
            Equal("1,2", string.Join(",", iterations.Take(2).Select(p => p.Iteration)), "a report per finished iteration, in order");
            Equal(iterations.Length, iterations.Select(p => p.Iteration).Distinct().Count(), "none repeated");
            Equal((0.5, 0.02), (iterations[1].Cl!.Value, iterations[1].Cd!.Value), "the last iteration's coefficients, read by column name");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void ForceTail()
    {
        string root = NewRoot();
        try
        {
            Equal(null, CfdForceTail.Read(root), "no file yet");
            string path = ForceFile(root);
            File.WriteAllText(path, "# Force coefficients\n# Time\tCd\tCl\tCmPitch\n");
            Equal(null, CfdForceTail.Read(root), "a header alone is not an iteration");
            string[] history = File.ReadAllLines(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "CfdWorkbench.Analysis.Tests",
                "Fixtures", "cfd", "forceCoeffs-fr074-medium-v2512.dat"));
            string whole = string.Join('\n', history) + "\n";
            using var solver = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);   // the solver holds it open for writing
            solver.Write(System.Text.Encoding.ASCII.GetBytes(whole + "2051\t9.9e-0"));
            solver.Flush();
            string[] last = history[^1].Split('\t');
            var read = CfdForceTail.Read(root);
            Equal((int.Parse(last[0]), double.Parse(last[2], System.Globalization.CultureInfo.InvariantCulture), double.Parse(last[1], System.Globalization.CultureInfo.InvariantCulture)),
                read!.Value, "the last finished row, not the one being written");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A run holds one request of ours while it solves, Windows then reports the display as required, and the run holds none after it.
    /// The release is proved on our own count: the machine's bit also carries the requests of other programs. The harness runs its checks
    /// one after the other, so one count is enough.</summary>
    private static void HeldAwakeDuringARun()
    {
        Equal(0, StayAwake.Held, "requests of ours left open before the run");
        string root = NewRoot();
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            (int Held, bool Display)? during = null;
            var substrate = new FakeCfdRunSubstrate(root, cancelDuringSolve: true, writeValidOutputsOnSolve: false)
                { OnSolveStarted = () => during = (StayAwake.Held, WaitDisplayRequired(true)) };
            new CfdCasePipelineService(session, substrate).ExecuteAsync(CfdRunPipelineTests.BuildSampleModel(session), BackendCapability.OpenFoamEsiV2512)
                .GetAwaiter().GetResult();
            Equal(1, during?.Held, "requests of ours while the run solves");
            Equal(0, StayAwake.Held, "requests of ours once the run has ended");
            Equal(true, during?.Display, "the display is required while the run solves");
            NoteIfStillRequired("StayAwake_DisplayRequired_WhileARunIsGoing_ReleasedAfter");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string NewRoot() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-progress-" + Guid.NewGuid().ToString("N"))).FullName;

    private static string ForceFile(string caseDirectory) =>
        Path.Combine(Directory.CreateDirectory(Path.Combine(caseDirectory, "postProcessing", "forceCoeffs", "0")).FullName, "coefficient.dat");

    /// <summary>The machine's bit after our own release is a note and never a failure: another program can hold it.</summary>
    private static void NoteIfStillRequired(string check)
    {
        if (WaitDisplayRequired(false))
            Console.WriteLine($"NOTE {check} the display is still required 250 ms after our own request was released: another program holds it, or Windows is late");
    }

    /// <summary>Polls machine-wide ES_DISPLAY_REQUIRED with a 0 ms fast path to absorb umpo aggregation lag on headless VMs.</summary>
    private static bool WaitDisplayRequired(bool expected, int timeoutMs = 250)
    {
        bool current = DisplayRequired();
        if (current == expected) return current;
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            Thread.SpinWait(64);
            current = DisplayRequired();
            if (current == expected) return current;
            Thread.Sleep(5);
            current = DisplayRequired();
            if (current == expected) return current;
        }
        return DisplayRequired();
    }

    private static bool DisplayRequired()
    {
        Equal(0, CallNtPowerInformation(SystemExecutionState, IntPtr.Zero, 0, out uint state, sizeof(uint)), "CallNtPowerInformation");
        return (state & 0x2) != 0;
    }

    private const int SystemExecutionState = 16;

    [DllImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CallNtPowerInformation(int level, IntPtr input, uint inputSize, out uint output, uint outputSize);

    private sealed class Recorder : IProgress<CfdRunProgress>
    {
        private readonly List<CfdRunProgress> all = [];
        public CfdRunProgress[] All { get { lock (all) return [.. all]; } }
        public void Report(CfdRunProgress value) { lock (all) all.Add(value); }
    }

    /// <summary>A solve that writes an iteration and waits until it has been reported before it writes the next.</summary>
    private sealed class SolvingSubstrate(string root, Recorder seen) : ICfdRunSubstrate
    {
        public string? DistroName => "fake-distro";
        private readonly FakeCfdRunSubstrate inner = new(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
        public string? CaseDirectory => inner.LastCaseDirectory;

        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
            inner.StageCaseAsync(model, files, ct);

        public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
            IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct) => inner.StageCaseAsync(model, files, binaryFiles, ct);

        public async Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
        {
            if (request.Step == SubstrateStepKind.Solve)
            {
                string path = ForceFile(request.CaseDirectory);
                File.WriteAllText(path, "# Time\tCd\tCl\tCmPitch\n");
                foreach (var (iteration, row) in new[] { (1, "1\t0.03\t0.4\t0\n"), (2, "2\t0.02\t0.5\t0\n") })
                {
                    await AppendAsync(path, row);
                    var deadline = DateTime.UtcNow.AddSeconds(20);
                    while (seen.All.All(p => p.Iteration != iteration) && DateTime.UtcNow < deadline) await Task.Delay(5, ct);
                }
            }
            return await inner.ExecuteStepAsync(request, ct);
        }

        private static async Task AppendAsync(string path, string row)
        {
            await using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(row));
        }

        public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) => inner.CancelRunAsync(runKey, boundedWait, ct);
        public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => inner.ScanOrphansAsync(runKey, ct);
    }
}
