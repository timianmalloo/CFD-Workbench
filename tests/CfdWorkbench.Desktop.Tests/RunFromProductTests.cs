using System.Globalization;
using Avalonia.Controls;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-009 (track R, Ruling 310 D7): the Run area runs the 2D-section valid case (Ruling 317) through a substrate the
/// <see cref="ICfdRunSubstrateFactory"/> builds, with no test hook on the product path. A stub factory covers both branches;
/// the live check launches the real Run button against the qualified distro (CFDW_LIVE_WSL_SMOKE=1, FR-056). Registered from
/// <c>--wave10-ui</c>; select with <c>CFD_TEST_ONLY=RunFromProduct_</c> or <c>CFD_TEST_ONLY=RunArea_</c>.
/// </summary>
public static class RunFromProductTests
{
    public static void Run()
    {
        DesktopChecks.Check("RunFromProduct_Refused_SaysWhyAndWhatToDo_NoRunRecorded", CheckRefused);
        DesktopChecks.Check("RunFromProduct_Qualified_FactoryBuildsSubstrate_SealedSectionRecord", CheckQualified);
        DesktopChecks.Check("RunArea_SectionRun_ShowsLensLabel_ClCdDeviationFromReference", CheckSectionLabels);
        DesktopChecks.Check("RunArea_ResourcesLine_SecondsShowOneDecimal", CheckResourcesLine);
        if (!string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_SMOKE"), "1", StringComparison.Ordinal) || !OperatingSystem.IsWindows())
            Console.WriteLine("SKIP RunFromProduct_LiveWsl_RunButton_SectionCaseConverges live-wsl-only (set CFDW_LIVE_WSL_SMOKE=1)");
        else
            DesktopChecks.Check("RunFromProduct_LiveWsl_RunButton_SectionCaseConverges", CheckLive);
    }

    private static (WorkbenchController Controller, ShellHost Host, Window Window, RunWorkspaceView View) Open()
    {
        var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        window.Show();
        Settle(window);
        Pump(controller.OpenExampleAsync());
        controller.EnterRun();
        Settle(window);
        return (controller, host, window, host.ModelView.RunView);
    }

    private static void CheckRefused()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var factory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
            view.SubstrateFactory = factory;
            view.RefreshFromController();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            StatusReport? report = null;
            view.StatusReported += r => report = r;

            Click(Need<Button>(view, "RunButton"));   // settle-only: a run control, outside the direct-command surfaces (entrypoints.py)
            Settle(window);

            var refusal = Need<Border>(view, "RunRefusalBanner");
            Require(refusal.IsVisible, "the refusal banner must show in the Run area, not only in the status strip");
            Require(Text(view, "RunRefusalText") == RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing),
                $"refusal text: '{Text(view, "RunRefusalText")}'");
            Require(report is { Kind: ReportKind.Warning } && report.Text == RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing),
                $"status report: '{report?.Text}'");
            Require(Text(view, "SolverReadinessText") == RunCopy.SolverNotReadyBadge, $"badge: '{Text(view, "SolverReadinessText")}'");
            Require(controller.ReadCfdLedger().Runs.Count == before, "a refused Run must record no run");
            Require(Need<Button>(view, "RunButton").IsEnabled, "Run stays enabled after a refusal");
            Require(factory.CreateCalls == 1, $"Run asks the factory once per click (asked {factory.CreateCalls})");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckQualified()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var substrate = new StagingStubSubstrate();
            var factory = new StubSubstrateFactory(substrate);
            view.SubstrateFactory = factory;
            view.RefreshFromController();
            Settle(window);
            Require(Text(view, "SolverReadinessText") == RunCopy.SolverFoundBadge, $"badge: '{Text(view, "SolverReadinessText")}'");
            int before = controller.ReadCfdLedger().Runs.Count;
            var runButton = Need<Button>(view, "RunButton");

            Click(runButton);   // settle-only: waits in a bounded loop on the result; the assertion re-reads it
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline && (!substrate.MeshCalled || !runButton.IsEnabled))
            {
                Settle(window);
                Thread.Sleep(10);
            }
            Settle(window);

            Require(factory.CreateCalls == 1, $"Run builds its substrate through the factory once (asked {factory.CreateCalls})");
            Require(substrate.StagedBinary.Contains(SectionCase.DatPath, StringComparer.Ordinal),
                "Run stages the 2D-section case: constant/section.dat must be staged");
            Require(!Need<Border>(view, "RunRefusalBanner").IsVisible, "no refusal banner on a qualified host");
            var runs = controller.ReadCfdLedger().Runs;
            Require(runs.Count == before + 1, $"one sealed run record (expected {before + 1}, got {runs.Count})");
            var record = runs[^1].Run;
            Require(CfdRunRecords.VerifyRun(record), "the run record must be sealed (content hash verifies)");
            Require(record.Section is { Station: "Root" }, $"the record is the root 2D-section case (section: {record.Section?.Station ?? "none"})");
            Require(record.BackendPin == CfdCaseModels.OpenFoamPin, "the record pins the qualified OpenFOAM build");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckSectionLabels()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var reference = CfdSectionReferences.ExampleRootXfoil;
            var record = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 260_912);
            controller.RecordCfdRun(record);
            view.RefreshFromController();
            view.SelectRun(record.RunId);
            Settle(window);

            Require(Text(view, "CaseLabelText") == RunCopy.SectionCaseLabel("Root"), $"lens label: '{Text(view, "CaseLabelText")}'");
            Require(Text(view, "CaseLabelText") == "2D section case - root station, one cell deep, one mesh. Not the wing.",
                $"lens label words: '{Text(view, "CaseLabelText")}'");
            string cl = Text(view, "ReferenceClText"), cd = Text(view, "ReferenceCdText");
            Require(cl == "Cl 0.32081 · reference 0.3211 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · -0.09 % · inside the ±5 % band",
                $"Cl line: '{cl}'");
            Require(cd == "Cd 0.0123210 · reference 0.01216 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · +1.32 % · inside the ±10 % band",
                $"Cd line: '{cd}'");
            // CFD lens F4: a section run's coefficients are lower-case section coefficients; the moment is about the leading edge.
            Require(Text(view, "ForcesClText").StartsWith("Cl (window mean): ", StringComparison.Ordinal), $"Cl cell: '{Text(view, "ForcesClText")}'");
            Require(Text(view, "ForcesCmText").StartsWith("Cm about the leading edge (window mean): ", StringComparison.Ordinal), $"Cm cell: '{Text(view, "ForcesCmText")}'");

            // CFD lens C1: a run that did not converge is never compared with the reference.
            var notMet = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 1000, converged: false);
            controller.RecordCfdRun(notMet);
            view.RefreshFromController();
            view.SelectRun(notMet.RunId);
            Settle(window);
            Require(Text(view, "ReferenceClText") == RunCopy.NotComparedWithReference, $"not-compared line: '{Text(view, "ReferenceClText")}'");
            Require(!Need<TextBlock>(view, "ReferenceCdText").IsVisible, "no Cd deviation line on a run that did not converge");

            // CFD lens F5: a twisted station says the twist is not applied.
            var twisted = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 1000, twistDeg: 2.0);
            controller.RecordCfdRun(twisted);
            view.RefreshFromController();
            view.SelectRun(twisted.RunId);
            Settle(window);
            Require(Text(view, "CaseLabelText") == "2D section case - root station, one cell deep, one mesh. Not the wing. Flow angle is the case alpha; the station's 2° twist is not applied.",
                $"twisted label: '{Text(view, "CaseLabelText")}'");

            var other = SectionRecord(controller, new string('9', 64), cl: 0.3, cd: 0.012, wallMs: 1000);
            controller.RecordCfdRun(other);
            view.RefreshFromController();
            view.SelectRun(other.RunId);
            Settle(window);
            Require(Text(view, "ReferenceClText") == RunCopy.NoSectionReference, $"no-reference line: '{Text(view, "ReferenceClText")}'");
            Require(!Need<TextBlock>(view, "ReferenceCdText").IsVisible, "no Cd deviation line without a reference");
            Require(Text(view, "CaseLabelText") == RunCopy.SectionCaseLabel("Root"), "the lens label shows on every 2D-section run");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckResourcesLine()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var record = SectionRecord(controller, new string('8', 64), cl: 0.3, cd: 0.012, wallMs: 260_912, cpuSeconds: 1234.56);
            controller.RecordCfdRun(record);
            view.RefreshFromController();
            view.SelectRun(record.RunId);
            Settle(window);
            string line = Text(view, "ResourcesText");
            Require(line.Contains("· 260.9 s wall ·", StringComparison.Ordinal), $"wall seconds with one decimal: '{line}'");
            Require(line.Contains("· 1234.6 cpu-s", StringComparison.Ordinal), $"cpu seconds with one decimal: '{line}'");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>
    /// The live product path: the production factory (Solver setup's facts on this machine), the real Run button, the root
    /// 2D-section case at 7 m/s and 3 degrees in sea water at 15 C (the receipt case of run f2ced503). Prints the run's values.
    /// </summary>
    private static void CheckLive()
    {
        var (controller, _, window, view) = Open();
        try
        {
            Require(view.SubstrateFactory is LocalCfdRunSubstrateFactory, "the product default factory must be the production factory");
            // The same production factory, staged under CFDW_LIVE_RUNS_ROOT when set, so solver output stays out of the user's app data.
            if (Environment.GetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT") is { Length: > 0 } runsRoot)
                view.SubstrateFactory = new LocalCfdRunSubstrateFactory(runsRoot: runsRoot);
            controller.SetAnalysisConditions(OperatingPoints.Custom(7.0, 3.0, 0.5),
                WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
            view.RefreshFromController();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            var runButton = Need<Button>(view, "RunButton");
            Click(runButton);   // settle-only: waits in a bounded loop on the result; the assertion re-reads it
            var deadline = DateTime.UtcNow.AddMinutes(40);
            while (DateTime.UtcNow < deadline && controller.ReadCfdLedger().Runs.Count == before)
            {
                Settle(window);
                Thread.Sleep(200);
            }
            Settle(window);
            var runs = controller.ReadCfdLedger().Runs;
            Require(runs.Count == before + 1, "the live Run recorded no run within 40 minutes");
            var run = runs[^1].Run;
            view.SelectRun(run.RunId);
            Settle(window);
            var r = run.ResidualSummary;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"LIVE-RUN runId={run.RunId} runKey={run.RunKey} state={run.CurrentState} lastCode={run.Events[^1].Code} gate={run.MeshGate?.Passed} cells={run.Resources.Cells} wallMs={run.Resources.WallMs:0} clWindow={r?.ClWindowMean:0.######} cdWindow={r?.CdWindowMean:0.########} maxResidualRatio={r?.MaxInitialResidualRatio:0.###e+00} ranToLimit={r?.RanToIterationLimit} sealed={CfdRunRecords.VerifyRun(run)} datBlake3={run.Section?.DatBlake3}"));
            Console.WriteLine("LIVE-RUN converged-label: " + Text(view, "ConvergedLabelText"));
            Console.WriteLine("LIVE-RUN case-label: " + Text(view, "CaseLabelText"));
            Console.WriteLine("LIVE-RUN cl-line: " + Text(view, "ReferenceClText"));
            Console.WriteLine("LIVE-RUN cd-line: " + Text(view, "ReferenceCdText"));
            Console.WriteLine("LIVE-RUN gate-failures: " + string.Join("; ", run.MeshGate?.Failures.Select(f => f.Message) ?? []));
            Require(run.CurrentState == CfdRunState.Completed, $"the live run must complete (state {run.CurrentState}, {run.Events[^1].Code}: {run.Events[^1].Reason})");
            Require(run.MeshGate is { Passed: true }, "the live run must pass R1-R5");
            Require(r is { CriterionMet: true, RanToIterationLimit: false }, "the live run must converge before its iteration limit");
            Require(CfdRunRecords.VerifyRun(run), "the live record must be sealed");
            Require(Text(view, "CaseLabelText") == RunCopy.SectionCaseLabel("Root"), "the lens label must show");
            Require(CfdSectionReferences.Compare(run) is { ClInBand: true, CdInBand: true }, "Cl and Cd must sit inside the band fixed before the run");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>A sealed, completed root 2D-section run at the receipt case's conditions with the given section bytes and coefficients.</summary>
    private static CfdRunRecord SectionRecord(WorkbenchController controller, string datBlake3, double cl, double cd, double wallMs,
        double? cpuSeconds = null, bool converged = true, double twistDeg = 0.0)
    {
        var snap = controller.ActiveSession.Snapshot();
        string runId = Guid.NewGuid().ToString("D");
        var t = DateTimeOffset.UtcNow;
        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(runId, t)];
        foreach (var state in new[] { CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.MeshGate, CfdRunState.Solving, CfdRunState.Harvesting,
                     converged ? CfdRunState.Completed : CfdRunState.CompletedResidualNotMet })
            events = CfdRunStateMachine.AppendEvent(events, state, t);
        var residuals = new ResidualSummary(9.94e-6, cl, cd, 0.0, 1.21e-4, 2.77e-6, 1e-3, 2e-4, 200, 0, RanToIterationLimit: false, CriterionMet: converged);
        var gate = new MeshGateResult(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1.0, 1.0, [], 0.92, 0.92, false, []);
        var inputs = new RunInputs(snap.AcceptedId, snap.SurfaceHash, [new string('a', 64)], "cfdw-cv/2", "rule-a/1");
        var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
        var op = OperatingPoints.Custom(7.0, 3.0, 0.5);
        string caseModelHash = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(runId));
        string key = CfdRunRecords.ComputeRunKey(inputs, water, op, CfdCaseModels.OpenFoamPin, caseModelHash);
        return CfdRunRecords.Seal(new CfdRunRecord(
            runId, null, null, 0, key, "", caseModelHash, new string('c', 64),
            CfdCaseModels.OpenFoamPin, inputs, water, op,
            new RunReference(0.12 * 0.012, 0.012, 0.12, "root-le", "x-aft,y-stbd,z-up"),
            gate, residuals, new CfdRunResources(75_078, 1, wallMs, cpuSeconds, null), null, events,
            new CfdSectionSummary("Root", 0.0, 0.12, 0.012, twistDeg, datBlake3, CfdCaseModels.SectionRecipe)));
    }

    private static void Click(Button button) =>
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

/// <summary>A factory that refuses with a fixed reason, or hands out one stub substrate. Counts its calls.</summary>
internal sealed class StubSubstrateFactory : ICfdRunSubstrateFactory
{
    private readonly ICfdRunSubstrate? substrate;
    private readonly CfdSubstrateRefusal? refusal;

    public StubSubstrateFactory(CfdSubstrateRefusal refusal) => this.refusal = refusal;
    public StubSubstrateFactory(ICfdRunSubstrate substrate) => this.substrate = substrate;

    public int CreateCalls { get; private set; }

    public CfdSubstrateRefusal? Qualify() => refusal;

    public CfdSubstrateChoice Create()
    {
        CreateCalls++;
        return new CfdSubstrateChoice(substrate, "stub-distro", refusal);
    }
}

/// <summary>Records what the pipeline stages, then fails the mesh step: the run ends sealed and Failed without a solver.</summary>
internal sealed class StagingStubSubstrate : ICfdRunSubstrate
{
    public List<string> StagedBinary { get; } = [];
    public bool MeshCalled { get; private set; }

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
        Task.FromResult(new SubstrateStageResult(true, TestTemp.Root, TestTemp.Root, "controlDict", new string('a', 64)));

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct)
    {
        StagedBinary.AddRange(binaryFiles.Keys);
        return StageCaseAsync(model, files, ct);
    }

    public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        if (request.Step == SubstrateStepKind.Mesh) MeshCalled = true;
        return Task.FromResult(new SubstrateProcessResult(ExitCode: 1, "", "stub: no solver", false, false, 15));
    }

    public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) =>
        Task.FromResult(new SubstrateCancelResult(true, false, 1, new OrphanScanResult(runKey, [])));

    public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) =>
        Task.FromResult(new OrphanScanResult(runKey, []));
}
