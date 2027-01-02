using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// A run as the pipeline ended it. <paramref name="FlowSample"/> is the velocity sample a converged 3D wing run takes after it is
/// recorded (null when the run did not take one); its failure is named there and changes nothing in <paramref name="Run"/>.
/// </summary>
public sealed record CfdPipelineOutcome(
    CfdRunRecord Run,
    IReadOnlyList<FieldEvidenceRecord> HarvestedEvidence,
    string? ConvergedLabel,
    SubstrateCancelResult? CancelResult = null,
    SubstrateProcessResult? MeshStep = null,
    CfdFlowSample? FlowSample = null);

/// <summary>
/// Orchestrates Area 5 CFD runs through all 11 states: Readiness -> Meshing -> MeshGate -> Solving -> Harvesting ->
/// append-only RecordCfdRun/RecordFieldEvidence, with substrate Cancel escalation, orphan scan, completion oracle,
/// and harvester-validated checkpoint Resume (docs/design/cfd-run-pipeline.md §6-§8).
/// </summary>
public sealed class CfdCasePipelineService
{
    private readonly AuthoringSession session;
    private readonly ICfdRunSubstrate substrate;
    private readonly TimeProvider clock;
    private readonly IProgress<CfdRunProgress>? progress;
    private SubstrateProcessResult? lastMeshStep;

    /// <summary>The meshed wall's distance from the drawn wing, for the record of the run in hand; null for a 2D section and a mesher that is not the product's own.</summary>
    private CfdShapeDeviation? shapeDeviation;

    /// <summary>The class of the wing in hand, the choice of its mesher, and the lean of its cells, for the record (FR-374); null for a 2D section.</summary>
    private CfdFoilClass? foilClass;
    private CfdMeshChoice? meshChoice;
    private CfdCellLean? cellLean;

    /// <summary>Ruling 459 D3: one leaning winglet is solved, watched, outside the app, to lift or confirm the hold. Nothing of the app sets it; the tool of the campaign in Azure does.</summary>
    internal bool SolvesHeldWinglet { get; init; }

    /// <summary>The person named the mesher of this run themselves, as with <c>--mesher</c>; the record then says so.</summary>
    public bool MesherNamed { get; init; }

    /// <summary>The rule that classifies a wing; a check puts one in that fails.</summary>
    internal Func<byte[], CancellationToken, CfdFoilClass> Classify { get; init; } = FoilClassRule.Of;

    /// <summary>
    /// Judges the wing before anything is meshed. The answer is null, or why the wing gave no class: then the run is refused, because a winglet without
    /// a class would pass its hold. A cancel is no such reason: the run goes on to its own cancel.
    /// </summary>
    private async Task<string?> ClassifyAsync(TypedCaseModel model, byte[] foil, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        string outcome;
        string? refusal = null;
        try
        {
            foilClass = await Task.Run(() => Classify(foil, ct), CancellationToken.None);
            outcome = foilClass.Class;
        }
        catch (OperationCanceledException) { (foilClass, outcome) = (null, "cancelled"); }
        catch (ContractError e) { (foilClass, outcome, refusal) = (null, e.Code, e.Code == FoilClassRule.RefusalCode ? e.Reason ?? NotClassified : $"{NotClassified} ({e.Code})"); }
        catch (Exception e) { (foilClass, outcome, refusal) = (null, e.GetType().Name, $"{NotClassified} ({e.GetType().Name})"); }
        string mesher = CfdCaseIdentity.RouteLabel(model.EffectiveMesh.Mesher);   // the name that the record and the case folder give it
        bool proven = foilClass is not null && FoilClassRule.ProvenMesher(foilClass) == mesher;
        // No route but a person's own words leads to another mesher than the app's.
        string chosenBy = MesherNamed || model.EffectiveMesh.Mesher != MeshGenerator.Structured ? CfdMeshChoice.ByPerson : proven ? CfdMeshChoice.ByClass : CfdMeshChoice.ByDefault;
        meshChoice = new CfdMeshChoice(mesher, chosenBy, proven, model.EffectiveMesh.FirstLayerHeightMeters);
        session.RecordCfdEvent("cfd.foil-class", outcome, watch.Elapsed.TotalMilliseconds, new CfdTelemetry
        {
            RunKey12 = model.ComputeCaseKey()[..12],
            DurationMs = watch.Elapsed.TotalMilliseconds,
            Outcome = outcome
        });
        return refusal;
    }

    private const string NotClassified = "The foil could not be classified, so nobody knows which mesher fits it."; // COPY-2932

    private static readonly CfdRunStartNote SquaredTipAccepted = new(WingShapeRule.AcceptedCode, WingShapeRule.AcceptedReason);

    /// <summary>The measure at the case's own settings; null when the mesher cannot make the wall, which the mesh step then says by name.</summary>
    private static CfdShapeDeviation? MeasureShape(TypedCaseModel model, byte[] foil, CancellationToken ct)
    {
        try
        {
            var (firstLayer, _, options) = StructuredCase.ParseDict(StructuredCase.BuildDict(model));
            return model.EffectiveMesh.Mesher == MeshGenerator.ClosingTip
                ? WingShapeDeviation.MeasureClosingTip(foil, firstLayer, ct)
                : WingShapeDeviation.Measure(foil, firstLayer, options, ct);
        }
        catch (ContractError) { return null; }
        catch (OperationCanceledException) { return null; }   // the run goes on to its own cancel
    }
    private string? caseDirectoryNow;
    /// <summary>The run's own hold on its log, from before its start line until its last line is written.</summary>
    private CfdRunLogHold? runLog;
    /// <summary>The record of this run once it is sealed; the last line of the log copies its state.</summary>
    private CfdRunRecord? sealedRun;
    /// <summary>The step that ran last, and the scan made after it; null when none was made yet.</summary>
    private string lastStep = "";
    private OrphanScanResult? scanAfterLastStep;

    /// <summary>Held from the look for another run until this run owns its log (FR-212).</summary>
    private CfdStartGate? startGate;

    /// <summary>How the gate looks for the processes of an interrupted run; a check replaces it.</summary>
    internal CfdDistroScan? GateScan { get; init; }

    /// <summary>How a line of the run log is written; a check replaces it to make the write or the flush fail.</summary>
    internal Action<FileStream, byte[]>? RunLogWrite { get; init; }

    /// <summary>How often a running solve's force file is read for <see cref="CfdRunProgress"/>.</summary>
    internal TimeSpan ProgressInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// What says, before anything is staged and before any process starts, that the product's own mesh of this case cannot pass (FR-083): the
    /// code and reason the run fails with, or null to go on. It is asked off the caller's thread. MS r3 supplies it; until then no wing is refused here.
    /// </summary>
    internal Func<TypedCaseModel, byte[], CancellationToken, (string Code, string Reason)?> WingMeshPreCheck { get; init; } = (_, _, _) => null;

    public CfdCasePipelineService(AuthoringSession session, ICfdRunSubstrate substrate, TimeProvider? clock = null, IProgress<CfdRunProgress>? progress = null)
    {
        this.progress = progress;
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        this.substrate = substrate ?? throw new ArgumentNullException(nameof(substrate));
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>FR-210: the solver ended cleanly, but its output (the build banner and the bounding messages) was not captured.</summary>
    public const string SolverOutputLost =
        "The solver's output was not captured, so its build and its turbulence limits could not be checked. There is no result; the case files are kept."; // COPY-2000

    /// <summary>The code of a run whose solver output was lost (G-04): not a setup fault, so not smoke.banner.</summary>
    public const string OutputLostCode = "CFD-OUTPUT-LOST";

    /// <summary>A mesh step stopped at its time limit; the argument is minutes.</summary>
    public const string MeshTimeLimitFormat =
        "The mesh was stopped at its time limit after {0:0.0} min, so nothing was solved; the case files are kept."; // COPY-2005

    /// <summary>A mesh step that ended with a code and no reason of its own.</summary>
    public const string MeshExitFormat =
        "The mesh could not be built (mesher code {0}), so nothing was solved. Open the Run area and choose Explain this failure."; // COPY-2001

    /// <summary>A solve step that ended with a code and no reason of its own.</summary>
    public const string SolveExitFormat =
        "The solver stopped before it finished (solver code {0}), so there is no result. Open the Run area and choose Explain this failure."; // COPY-2002

    /// <summary>Added to the reason of a run whose processes could not be seen to end (G-06).</summary>
    public const string KillNotConfirmed =
        " The kill inside the solver's Linux system was not confirmed, so the solver may still be running."; // COPY-2004

    /// <summary>The start line could not be written; the argument is the cause.</summary>
    public const string StartRecordFailedFormat =
        "The run was not started, because its start record could not be written in the case folder ({0}). Nothing was solved. Check the disk, then choose Run again."; // COPY-2014

    /// <summary>The project does not hold the revision that the case was made of.</summary>
    public const string WingNotHeld = "The project no longer holds the wing this case was made for, so it was not solved. Choose Run again."; // COPY-2076

    /// <summary>Where the staged case carries the wing surface that system/snappyHexMeshDict refers to.</summary>
    public const string WingStlPath = "constant/triSurface/wing.stl";

    /// <summary>
    /// The wing surface the case meshes: the product's own half-wing STL of the accepted revision (StlExport, Print
    /// tolerance, millimetres; the snappy geometry entry scales it to metres). It is the same builder Export uses, so the
    /// bytes equal an Export of the same revision with scope Half and tolerance Print.
    /// </summary>
    public static StlExportResult BuildWingStl(AuthoringSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var snapshot = session.Snapshot();
        return WingStl(session, snapshot.AcceptedId, snapshot.Source, flatTip: false);
    }

    /// <summary>The half-wing STL of one revision's own bytes, so that whoever holds them gets the surface of that revision, whatever is open by now.</summary>
    internal static StlExportResult WingStl(AuthoringSession session, string acceptedId, byte[] source, bool flatTip) =>
        StlExport.Build(flatTip ? StructuredWingMesh.FlatTipLoftSource(source) : source, FoilSource.Parse(source).Authored().Name ?? "foil",
            session.RevisionOf(acceptedId).Ordinal, StlScope.Half, StlExport.PrintMm);

    /// <summary>
    /// Builds the half-wing reference STL matched to <see cref="StructuredWingMesh"/> (which closes the wing loft at
    /// <c>y = halfSpan</c> with a flat hex cap). For <c>tip open</c> wings, bytes are identical to <see cref="BuildWingStl"/>;
    /// for <c>tip rounded</c> wings, omits the geometric fairing cap so <see cref="MeshGateEvaluator"/> R5 compares against the meshed loft.
    /// </summary>
    public static StlExportResult BuildStructuredReferenceWingStl(AuthoringSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var snapshot = session.Snapshot();
        return WingStl(session, snapshot.AcceptedId, snapshot.Source, flatTip: true);
    }

    /// <summary>
    /// The 2D-section case's section (Ruling 317): the product's own .dat of authored station <paramref name="station"/> of the
    /// accepted revision, at station, Selig, 201 points per surface, named as Export names it, so the bytes equal
    /// <c>cfd-workbench export --format dat --station &lt;name&gt; --points 201</c> of the same revision.
    /// </summary>
    public static (SectionCase Section, byte[] Dat) BuildSection(AuthoringSession session, int station)
    {
        ArgumentNullException.ThrowIfNull(session);
        var snapshot = session.Snapshot();
        var inspection = session.InspectAccepted();
        var assignments = inspection.Authored.Assignments;
        if (station < 0 || station >= assignments.Count)
            throw new ContractError("CFD-CASE-SECTION", $"Station {station} is not a station of this foil.");
        double eta = assignments[station].Eta;
        string name = StationNames.Of(station, eta);
        var dat = DatExport.Build(snapshot.Source, inspection.Authored.Name ?? "foil", station, name, DatShape.AtStation, DatOrder.Selig,
            DatExport.PointChoices.Max(), session.RevisionOf(snapshot.AcceptedId).Ordinal);
        var frame = Placement.Frame(snapshot.Source, eta);
        return (SectionCase.FromDat(dat, name, eta, frame.TwistDegrees), dat.Bytes);
    }

    public Task<CfdPipelineOutcome> ExecuteAsync(
        TypedCaseModel model,
        BackendCapability capability,
        string? experimentId = null,
        int caseIndex = 0,
        string? priorRunId = null,
        MeshGateOptions? meshGateOptions = null,
        TimeSpan? cancelBoundedWait = null,
        CfdRunStartNote? startNote = null,
        CancellationToken ct = default,
        SquaredTipConsent? squaredTip = null,
        string? runId = null) =>
        LoggedAsync(() => ExecuteRunAsync(model, capability, experimentId, caseIndex, priorRunId, meshGateOptions, cancelBoundedWait, startNote, squaredTip, runId ?? Guid.NewGuid().ToString("D"), ct));

    /// <summary>
    /// Runs <paramref name="run"/>, then writes the last line of its log and lets the log go. A run that ended without a sealed record was cut
    /// off by a fault, so it gets no line and reads as interrupted. The line is written also when the project refused the record.
    /// </summary>
    private async Task<CfdPipelineOutcome> LoggedAsync(Func<Task<CfdPipelineOutcome>> run)
    {
        sealedRun = null;
        try { return await run(); }
        finally
        {
            LeaveGate();
            if (runLog is { } hold)
            {
                runLog = null;
                if (sealedRun is { } record) await EndRunLogAsync(hold, record);
                hold.Dispose();
            }
        }
    }

    /// <summary>Goes through the gate of the runs root, where the substrate has one. Throws <see cref="CfdStartGate.BusyCode"/> when a run is in the way.</summary>
    private async Task EnterGateAsync(CancellationToken ct)
    {
        if (substrate.RunsRoot is not { } root) return;
        startGate = await Task.Run(() => CfdStartGate.EnterAsync(root, GateScan ?? CfdRunRecovery.DistroScan(root), ct), CancellationToken.None);
    }

    private void LeaveGate()
    {
        startGate?.Dispose();
        startGate = null;
    }

    /// <summary>
    /// The last line: <c>ended</c> only after a complete, clean scan for the run key, made after the last step, also after exit code 0;
    /// else <c>unconfirmed</c> with the step, and the run stays interrupted. A write that fails is reported, and the result stands.
    /// </summary>
    private async Task EndRunLogAsync(CfdRunLogHold hold, CfdRunRecord record)
    {
        var watch = Stopwatch.StartNew();
        OrphanScanResult scan;
        try { scan = scanAfterLastStep ?? await substrate.ScanEndedRunAsync(record.RunKey, CancellationToken.None); }
        catch (Exception) { scan = new OrphanScanResult(record.RunKey, [], ScanFailed: true); }
        string outcome = scan.Clean ? "ended" : "unconfirmed";
        try
        {
            await Task.Run(() =>
            {
                if (scan.Clean) hold.Ended(record.RunId, clock.GetUtcNow(), record.CurrentState.ToString(), record.Events[^1].Code);
                else hold.Unconfirmed(record.RunId, clock.GetUtcNow(), lastStep);
            }, CancellationToken.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ContractError) { outcome += "-not-written"; }
        session.RecordCfdEvent("cfd.run-log", outcome, watch.Elapsed.TotalMilliseconds, new CfdTelemetry
        {
            RunKey12 = record.RunKey[..12],
            DurationMs = watch.Elapsed.TotalMilliseconds,
            OrphansFound = scan.SurvivingPids.Count,
            Outcome = outcome
        });
    }

    /// <summary>Writes the start line under <paramref name="held"/>, or under a hold on a new log. Returns why it could not, or null.</summary>
    private async Task<string?> StartRunLogAsync(string caseDirectory, CfdRunLogHold? held, string runId, TypedCaseModel model)
    {
        string? name = session.InspectAccepted().Authored.Name;
        try
        {
            await Task.Run(() =>
            {
                var hold = held ?? CfdRunLogHold.Create(caseDirectory, RunLogWrite);
                try
                {
                    hold.Started(runId, clock.GetUtcNow(), model.ComputeCaseKey(), model.ComputeCaseModelHash(), model.ComputeMeshHash(),
                        model.Inputs.AcceptedId, model.Inputs.SurfaceHash, substrate.DistroName, name);
                }
                catch
                {
                    // A line whose flush failed can still be whole in the file. No step will start, so the log says that too, and agrees with the ledger.
                    try { hold.Ended(runId, clock.GetUtcNow(), nameof(CfdRunState.Failed), CfdRunLog.StartRecordCode); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ContractError) { }
                    hold.Dispose();
                    throw;
                }
                runLog = hold;
            }, CancellationToken.None);
            LeaveGate();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ContractError)
        {
            return string.Format(CultureInfo.InvariantCulture, StartRecordFailedFormat, e is ContractError refused ? refused.Reason : e.GetType().Name);
        }
    }

    /// <summary>The time of a step: by this computer's clock, or, for a step that ran elsewhere, as it was measured there.</summary>
    private double WallMs(Stopwatch watch, SubstrateProcessResult step) => substrate.Execution is null ? watch.Elapsed.TotalMilliseconds : step.DurationMs;

    private Task<SubstrateProcessResult> StepAsync(string name, SubstrateStepRequest request, CancellationToken ct)
    {
        (lastStep, scanAfterLastStep) = (name, null);
        return substrate.ExecuteStepAsync(request, ct);
    }

    private async Task<CfdPipelineOutcome> ExecuteRunAsync(
        TypedCaseModel model,
        BackendCapability capability,
        string? experimentId,
        int caseIndex,
        string? priorRunId,
        MeshGateOptions? meshGateOptions,
        TimeSpan? cancelBoundedWait,
        CfdRunStartNote? startNote,
        SquaredTipConsent? squaredTip,
        string runId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(capability);
        model.ValidateInputs();

        using var awake = StayAwake.Hold("A CFD run is in progress");
        string caseModelHash = model.ComputeCaseModelHash();
        string runKey = model.ComputeCaseKey();
        string meshHash = model.ComputeMeshHash();
        TimeSpan waitCap = cancelBoundedWait ?? LocalCfdRunSubstrate.StopWait;
        using var stop = new StopRequest(ct);

        // A run started past a setup refusal says so in its first event, so the record carries it (Ruling 345 item 2). That a person asked for the
        // solve of a squared tip stands there too; where both apply the setup note keeps the first event and this takes the second (Ruling 436).
        (shapeDeviation, foilClass, meshChoice, cellLean) = (null, null, null, null);
        if (squaredTip is not null && startNote is null) startNote = SquaredTipAccepted;
        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(runId, clock.GetUtcNow()) with { Code = startNote?.Code, Reason = startNote?.Reason }];

        // 1. Capability pre-check before leaving Pending (SU2 + free surface/cavitation -> Unsupported).
        var cap = model.CheckCapability(capability);
        if (!cap.Supported)
        {
            events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Unsupported, clock.GetUtcNow(), "CFD-UNSUPPORTED-PHYSICS", cap.Reason);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }

        // 1b. The only backend is OpenFOAM ESI in WSL2 (ADR-0014): any other backend is refused with a typed code.
        if (capability.Backend != CfdBackendKind.OpenFoamEsi)
        {
            events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Unsupported, clock.GetUtcNow(), "CFD-BACKEND-UNSUPPORTED",
                $"Backend {capability.Backend} is not supported; the only backend is OpenFOAM ESI v2512 in WSL2 (ADR-0014).");
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }

        // 2. Readiness: emit deterministic files, run pure M4 pre-flight lint, stage into runs/<runKey>/ with the
        // product's own half-wing STL as constant/triSurface/wing.stl (G1: snappyHexMeshDict refers to it).
        string? coreNote = null;   // set when the wing case's core check could not be made (FR-079); every report from then on carries it
        events = squaredTip is not null && startNote != SquaredTipAccepted
            ? CfdRunStateMachine.AppendEvent(events, CfdRunState.Readiness, clock.GetUtcNow(), SquaredTipAccepted.Code, SquaredTipAccepted.Reason)
            : CfdRunStateMachine.AppendEvent(events, CfdRunState.Readiness, clock.GetUtcNow());
        Report(CfdRunState.Readiness);
        void Report(CfdRunState state) => progress?.Report(new CfdRunProgress(runId, runKey, state, caseDirectoryNow, model.MaxIterations, Note: coreNote));
        var files = OpenFoamCaseEmitter.EmitCaseFiles(model);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);
        var geometry = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        byte[] wingStl = [];
        double gateChord;
        bool ownMesh = StructuredCase.Meshes(model.EffectiveMesh.Mesher);   // never a 2D section: its mesher is the C-grid
        // The wing of the whole run: the bytes of the revision that the model was made of, taken once. An edit meanwhile is another revision (FR-200).
        if (session.AcceptedSourceOf(model.Inputs.AcceptedId) is not { } wing)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), "CFD-WING-NOT-HELD", WingNotHeld);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }
        if (model.Section is null && await ClassifyAsync(model, wing, ct) is { } notClassified)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), FoilClassRule.RefusalCode, notClassified);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }
        if (model.Section is { } section)
        {
            // The 2D-section case (Ruling 317): the section is rebuilt from the accepted revision and must be the model's; the
            // R5 reference is its ribbon, staged where the 3D route stages the wing.
            int index = session.InspectAccepted().Authored.Assignments.Select(a => a.Eta).ToList().IndexOf(section.Eta);
            (SectionCase Section, byte[] Dat)? fresh = index < 0 ? null : BuildSection(session, index);
            if (fresh is not { } built || built.Section.DatBlake3 != section.DatBlake3)
            {
                events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), "CFD-SECTION-MISMATCH",
                    "The 2D section is not the accepted revision's section at its station.");
                return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                    null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
            }
            geometry[WingStlPath] = SectionCase.BuildRibbonStl(section);
            geometry[SectionCase.DatPath] = built.Dat;
            gateChord = section.ChordMeters;
        }
        else
        {
            wingStl = await Task.Run(
                () => WingStl(session, model.Inputs.AcceptedId, wing, flatTip: ownMesh).Bytes,
                CancellationToken.None);   // off the app's window thread
            geometry[WingStlPath] = wingStl;
            gateChord = StructuredWingMesh.LargestChordMeters(wing);
        }
        if (model.EffectiveMesh.Mesher == MeshGenerator.Gmsh)
        {
            // Gmsh meshes the wing as three named solids without the root cap (Ruling 315 route b).
            geometry[GmshCase.SurfacePath] = Encoding.UTF8.GetBytes(GmshCase.BuildSurface(wingStl));
        }
        else if (ownMesh)
        {
            // The product's own wing mesh (FR-057, FR-376) is built in the mesh step from the revision's own source.
            geometry[StructuredCase.FoilPath] = wing;
        }
        else if (model.EffectiveMesh.Mesher == MeshGenerator.CfMesh)
        {
            // cfMesh meshes one closed surface: the wing, the symmetry plane with the root cut out, and the far field (Ruling 315).
            var (xMin, xMax, yMax, zMin, zMax) = OpenFoamCaseEmitter.DomainBox(model);
            geometry[OpenFoamCaseEmitter.CfMeshSurfacePath] = Encoding.UTF8.GetBytes(CfMeshSurface.Build(wingStl, xMin, xMax, yMax, zMin, zMax));
        }

        // How far the wall that will be meshed is from the drawn wing (FR-200). A tip squared off by more than the rule's size is not solved unless a
        // person asked for it; the mesh gate judges the mesh either way.
        if (ownMesh)
        {
            shapeDeviation = await Task.Run(() => MeasureShape(model, wing, ct), CancellationToken.None);
            if (WingShapeRule.SolveRefusal(model.Inputs.SurfaceHash, shapeDeviation, squaredTip) is { } unasked)
            {
                events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), WingShapeRule.RefusalCode, unasked);
                return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                    null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
            }
        }

        if (ownMesh && await Task.Run(() => WingMeshPreCheck(model, geometry[StructuredCase.FoilPath], ct), CancellationToken.None) is { } hopeless)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), hopeless.Code, hopeless.Reason);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }

        // FR-079: the wing case's rank count is part of the case, so a distro with fewer cores is refused before anything is staged.
        // A count that cannot be read lets the run go on, and the run says so (Ruling 335).
        if (ownMesh)
        {
            int? cores = await substrate.ReadCoreCountAsync(ct).ConfigureAwait(false);
            if (StructuredCase.CoreRefusal(cores) is { } tooFewCores)
            {
                events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), "CFD-CORES-SHORT", tooFewCores);
                return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                    null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
            }
            if (cores is null)
            {
                coreNote = StructuredCase.CoreCountUnreadNote;
                Report(CfdRunState.Readiness);
            }
        }

        // FR-212: one solve at a time under one runs root, whatever program starts it.
        try { await EnterGateAsync(ct); }
        catch (ContractError busy)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), busy.Code, busy.Reason!);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }

        var stage = await Task.Run(() => substrate.StageCaseAsync(model, files, geometry, ct), CancellationToken.None);   // it flushes every file to disk
        if (!stage.Succeeded)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), stage.ErrorCode ?? "CFD-STAGE-FAILED", stage.ErrorReason ?? "Case staging failed.");
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }

        // The start line is on disk before the first step starts (Ruling 377; Ruling 414 exempts the core count above).
        if (substrate.DistroName is not null && await StartRunLogAsync(stage.CaseDirectory, held: null, runId, model) is { } notStarted)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), CfdRunLog.StartRecordCode, notStarted);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(null, 0, 0, null, null), null, events, [], null);
        }

        // 3. Meshing
        caseDirectoryNow = stage.CaseDirectory;
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Meshing, clock.GetUtcNow());
        Report(CfdRunState.Meshing);
        var meshWatch = Stopwatch.StartNew();
        var meshStep = await StepAsync("mesh",
            new SubstrateStepRequest(runKey, stage.CaseDirectory, stage.HomeDirectory, capability.Backend, SubstrateStepKind.Mesh, RootChordMeters: gateChord),
            ct);
        meshWatch.Stop();
        double meshMs = WallMs(meshWatch, meshStep);
        lastMeshStep = meshStep;
        cellLean = meshStep.CellLean;

        if (meshStep.Cancelled || ct.IsCancellationRequested)
        {
            var cancelRes = await ExecuteCancelEscalationAsync(runKey, waitCap, stop);
            events = CfdRunStateMachine.TransitionToCancelled(events, clock.GetUtcNow(), "Cancelled during meshing." + Unconfirmed(cancelRes));
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(meshStep.CheckMesh?.Cells, meshStep.Ranks, meshMs, meshStep.CpuSeconds, meshStep.PeakRssBytes),
                null, events, [], cancelRes);
        }
        if (meshStep.ExitCode != 0 || meshStep.FailureReason is not null)
        {
            var killed = meshStep.TimedOut ? await ExecuteCancelEscalationAsync(runKey, waitCap, stop) : null;
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), meshStep.FailureCode ?? "CFD-MESH-FAILED",
                (meshStep.FailureReason ?? (meshStep.TimedOut
                    ? string.Format(CultureInfo.InvariantCulture, MeshTimeLimitFormat, meshStep.DurationMs / 6e4)
                    : string.Format(CultureInfo.InvariantCulture, MeshExitFormat, meshStep.ExitCode))) + Unconfirmed(killed));
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(meshStep.CheckMesh?.Cells, meshStep.Ranks, meshMs, meshStep.CpuSeconds, meshStep.PeakRssBytes),
                null, events, [], killed);
        }

        string caseRecordPath = Path.Combine(stage.CaseDirectory, CfdCaseIdentity.FileName);
        if (LocalCfdRunSubstrate.HasMadePolyMesh(stage.CaseDirectory) && !File.Exists(caseRecordPath))
        {
            await File.WriteAllTextAsync(caseRecordPath,
                CfdCaseIdentity.Of(capability.Backend, model, CfdCaseIdentity.RouteLabel(model.EffectiveMesh.Mesher)).Text(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), CancellationToken.None);
        }

        // 3b. Every mesh route ends in checkMesh, which prints the banner the solver prints: a changed build stops here, not after the solve
        // (FR-213). The check after the solve stays.
        var meshBanner = SolverLauncherPolicy.ParseMasterBanner(meshStep.StandardOutput, model.BackendPin.BuildId, !model.BackendPin.VerifiedInstall);
        if (!meshBanner.Passed)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), meshBanner.CauseCode ?? "smoke.banner", meshBanner.Reason);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(meshStep.CheckMesh?.Cells, meshStep.Ranks, meshMs, meshStep.CpuSeconds, meshStep.PeakRssBytes),
                null, events, [], null);
        }

        // 4. MeshGate (DR-F3-1 A / DR-F2-3 / DR-F2-6) — strictly fail-closed before Solving!
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.MeshGate, clock.GetUtcNow());
        Report(CfdRunState.MeshGate);
        if (meshStep.ObservedMeshMetrics is not { } observedMetrics)
        {
            session.RecordCfdEvent("mesh.generate", "failed", meshMs, new CfdTelemetry
            {
                RunKey12 = runKey[..12],
                Backend = model.BackendPin.Backend,
                DurationMs = meshMs,
                GateOutcome = "failed"
            });
            events = CfdRunStateMachine.TransitionToFailed(
                events,
                clock.GetUtcNow(),
                "MESH-GATE-FAIL",
                "Mesh quality metrics were not observed; cannot proceed to Solving.");
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                null, null, new CfdRunResources(meshStep.CheckMesh?.Cells, meshStep.Ranks, meshMs, meshStep.CpuSeconds, meshStep.PeakRssBytes),
                null, events, [], null);
        }

        var preSolveOpts = (meshGateOptions ?? new MeshGateOptions(model.WallTreatment)) with { FieldIsStationary = false };
        var meshGate = MeshGateEvaluator.WithPlaces(MeshGateEvaluator.EvaluateMeshGate(observedMetrics, preSolveOpts), meshStep.MeshPlaces);

        session.RecordCfdEvent("mesh.generate", meshGate.Passed ? "passed" : "failed", meshMs, new CfdTelemetry
        {
            RunKey12 = runKey[..12],
            Backend = model.BackendPin.Backend,
            DurationMs = meshMs,
            GateOutcome = meshGate.Passed ? (meshGate.IsScreenOnly ? "screen-only" : "passed") : "failed",
            MaxNonOrthoDeg = meshGate.MaxNonOrthogonalityDeg,
            LayerCoverage20Pct = meshGate.LayerCoverage20PlusFraction * 100.0
        });

        if (!meshGate.Passed)
        {
            string summaryMsg = string.Join("; ", meshGate.Failures.Select(f => f.Message));
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), "MESH-GATE-FAIL", summaryMsg);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                meshGate, null, new CfdRunResources(meshStep.CheckMesh?.Cells, meshStep.Ranks, meshMs, meshStep.CpuSeconds, meshStep.PeakRssBytes),
                null, events, [], null);
        }

        // 4b. A winglet whose cells lean past the warning, or whose lean was not read, is not solved (Ruling 457 D5). The app has no way round it.
        bool held = model.Section is null && CellLeanRule.Holds(foilClass, cellLean);
        if (held && SolvesHeldWinglet)   // the mesh gate of the record says that its hold was waived, and by how much its cells lean
            events = [.. events.SkipLast(1), events[^1] with { Code = CellLeanRule.WaivedCode, Reason = MeshCardCopy.Waived + " " + (CellLeanRule.Past(cellLean) ? MeshCardCopy.Lean(cellLean!) : MeshCardCopy.LeanNotMeasured) }];
        else if (held)
        {
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), CellLeanRule.HeldCode, MeshCardCopy.HeldReason);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                meshGate, null, new CfdRunResources(meshStep.CheckMesh?.Cells, meshStep.Ranks, meshWatch.Elapsed.TotalMilliseconds, meshStep.CpuSeconds, meshStep.PeakRssBytes),
                null, events, [], null);
        }

        // 5. Solving -> Harvesting -> Terminal
        return await ExecuteSolveAndHarvestAsync(
            model, capability, runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash,
            stage.CaseDirectory, stage.HomeDirectory, stage.ManifestHash, meshGate, meshStep.ObservedMeshMetrics, meshStep.CheckMesh?.Cells,
            meshGateOptions, events, startFromLatestTime: false, waitCap, stop, ct);
    }

    /// <summary>
    /// Resumes from a harvester-validated checkpoint (RUN-04): skips Meshing/MeshGate and goes Readiness -> Solving.
    /// Fails closed with CFD-CHECKPOINT-INVALID on any missing, tampered, or corrupt checkpoint.
    /// </summary>
    public async Task<CfdPipelineOutcome> ResumeFromCheckpointAsync(
        TypedCaseModel model,
        CfdRunRecord priorRun,
        string caseDirectory,
        CancellationToken ct = default,
        SquaredTipConsent? squaredTip = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(priorRun);
        // The gate of the runs root, then the folder's log, so that of two resumes one goes on: then every check, then the start line, then the solver.
        return await LoggedAsync(async () =>
        {
            await EnterGateAsync(ct);
            using var held = await Task.Run(() => TakeForResume(caseDirectory), CancellationToken.None);
            try { return await ResumeRunAsync(model, priorRun, caseDirectory, held, squaredTip, ct); }
            finally { if (runLog is { } kept && sealedRun is { } record) { runLog = null; await EndRunLogAsync(kept, record); } }
        });
    }

    /// <summary>The hold on a folder's log for a resume; null when the folder has no log yet. Refuses a folder whose runs are not all over, or whose log takes no line.</summary>
    private CfdRunLogHold? TakeForResume(string caseDirectory)
    {
        if (CfdRunLog.Read(caseDirectory).State == CfdRunLogState.NoRecord) return null;
        var hold = CfdRunLogHold.TryTake(caseDirectory, RunLogWrite)
            ?? throw new ContractError(CfdRunLog.InUseCode, "This case folder is in use by another run or program. Wait until it has ended, then try again.");
        if (hold.Judge() is { Free: true, Torn: false }) return hold;
        hold.Dispose();
        throw new ContractError(CfdRunLog.UnusableCode, "An earlier run in this case folder was cut off, or its run log cannot take another line. Run the case again.");
    }

    private async Task<CfdPipelineOutcome> ResumeRunAsync(TypedCaseModel model, CfdRunRecord priorRun, string caseDirectory, CfdRunLogHold? held, SquaredTipConsent? squaredTip, CancellationToken ct)
    {

        var backend = string.Equals(model.BackendPin.Backend, "su2", StringComparison.Ordinal)
            ? CfdBackendKind.Su2
            : CfdBackendKind.OpenFoamEsi;
        var capability = backend == CfdBackendKind.Su2 ? BackendCapability.Su2V850 : BackendCapability.OpenFoamEsiV2512;

        string expectedManifestHash = priorRun.Checkpoint?.ManifestHash ?? "";
        var validation = CfdOutputHarvester.ValidateCheckpoint(caseDirectory, expectedManifestHash, backend);
        string runKey = model.ComputeCaseKey();

        if (!validation.Valid)
        {
            session.RecordCfdEvent("cfd.resume", "CFD-CHECKPOINT-INVALID", 0, new CfdTelemetry
            {
                RunKey12 = runKey[..12],
                CheckpointValidated = false,
                Outcome = "CFD-CHECKPOINT-INVALID"
            });
            throw new ContractError("CFD-CHECKPOINT-INVALID", validation.FailureReason ?? Labels.CfdCheckpointInvalid);
        }
        // The resumed run is recorded under the current model's mesh hash, so the checkpoint must be of that mesh.
        if (!string.Equals(priorRun.MeshHash, model.ComputeMeshHash(), StringComparison.Ordinal))
            throw new ContractError("CFD-CHECKPOINT-INVALID", "The checkpoint was solved on a different mesh; run the case again.");
        // The mesh hash leaves out the iteration cap, the residual target, the half-band caps and the turbulence setup. The solver would
        // go on with the prior controlDict while the harvester judged with this model, so a resume is of the case that was solved only.
        if (!string.Equals(priorRun.CaseModelHash, model.ComputeCaseModelHash(), StringComparison.Ordinal))
            throw new ContractError("CFD-CHECKPOINT-INVALID", "The checkpoint was solved with other case settings; run the case again.");

        // The same mesh, so the lean that the prior run read from it; the class is judged by the rules of now, as the new attempt that this is.
        (foilClass, meshChoice, cellLean) = (null, null, priorRun.CellLean);
        byte[] foil = [];
        if (model.Section is null)
        {
            foil = session.AcceptedSourceOf(model.Inputs.AcceptedId)
                ?? throw new ContractError("CFD-CHECKPOINT-INVALID", "The project does not hold the checkpoint's wing, so its mesh cannot be compared with the design; run the case again.");
            if (await ClassifyAsync(model, foil, ct) is { } notClassified) throw new ContractError(FoilClassRule.RefusalCode, notClassified);
            ct.ThrowIfCancellationRequested();   // a cancel gives no class either, and it is no winglet's hold
            if (CellLeanRule.Holds(foilClass, cellLean)) throw new ContractError(CellLeanRule.HeldCode, MeshCardCopy.HeldReason);
        }

        // The checkpoint is of this model's mesh (checked above), so its wall is measured as a new run's is, and asked about in the same way.
        if (StructuredCase.Meshes(model.EffectiveMesh.Mesher))
        {
            shapeDeviation = await Task.Run(() => MeasureShape(model, foil, ct), CancellationToken.None);
            if (WingShapeRule.SolveRefusal(model.Inputs.SurfaceHash, shapeDeviation, squaredTip) is { } unasked) throw new ContractError(WingShapeRule.RefusalCode, unasked);
        }
        else shapeDeviation = null;

        // FR-122: verify prior MeshGateEvaluator version and constant/polyMesh on disk before resuming.
        var prereq = await Task.Run(() => CfdResumeGate.VerifyResumePrerequisites(priorRun, caseDirectory, backend), CancellationToken.None);
        // Before a process starts: the time the ranks go on from is the validated one, whole on each of them (Ruling 402, F6).
        if (prereq.Valid && backend == CfdBackendKind.OpenFoamEsi
            && await Task.Run(() => CfdResumeGate.RanksRefusal(caseDirectory, validation.TimeDirectory!), CancellationToken.None) is { } cut)
            prereq = (false, cut.Code, cut.Reason);
        if (!prereq.Valid)
        {
            session.RecordCfdEvent("cfd.resume", prereq.FailureCode!, 0, new CfdTelemetry
            {
                RunKey12 = runKey[..12],
                CheckpointValidated = false,
                Outcome = prereq.FailureCode
            });
            throw new ContractError(prereq.FailureCode!, prereq.FailureReason!);
        }

        string runId = Guid.NewGuid().ToString("D");
        if (await StartRunLogAsync(caseDirectory, held, runId, model) is { } notStarted) throw new ContractError(CfdRunLog.StartRecordCode, notStarted);

        session.RecordCfdEvent("cfd.resume", "resumed", 0, new CfdTelemetry
        {
            RunKey12 = runKey[..12],
            CheckpointValidated = true,
            TimeDirectory = validation.TimeDirectory,
            Outcome = "resumed"
        });

        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(runId, clock.GetUtcNow()) with { Code = squaredTip is null ? null : SquaredTipAccepted.Code, Reason = squaredTip is null ? null : SquaredTipAccepted.Reason }];
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Readiness, clock.GetUtcNow());

        using var awake = StayAwake.Hold("A CFD run is in progress");
        using var stop = new StopRequest(ct);
        caseDirectoryNow = caseDirectory;
        string homeDir = Path.Combine(caseDirectory, ".home");
        return await ExecuteSolveAndHarvestAsync(
            model, capability, runId, priorRun.RunId, priorRun.ExperimentId, priorRun.CaseIndex,
            runKey, model.ComputeCaseModelHash(), model.ComputeMeshHash(),
            caseDirectory, homeDir, validation.ManifestHash!, priorRun.MeshGate, null, priorRun.Resources.Cells, null,
            events, startFromLatestTime: true, LocalCfdRunSubstrate.StopWait, stop, ct);
    }

    private async Task<CfdPipelineOutcome> ExecuteSolveAndHarvestAsync(
        TypedCaseModel model,
        BackendCapability capability,
        string runId,
        string? priorRunId,
        string? experimentId,
        int caseIndex,
        string runKey,
        string caseModelHash,
        string meshHash,
        string caseDirectory,
        string homeDirectory,
        string manifestHash,
        MeshGateResult? preSolveMeshGate,
        MeshMetrics? observedMetrics,
        long? cells,
        MeshGateOptions? meshGateOptions,
        IReadOnlyList<CfdRunStateEvent> events,
        bool startFromLatestTime,
        TimeSpan cancelBoundedWait,
        StopRequest stop,
        CancellationToken ct)
    {
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Solving, clock.GetUtcNow());
        var now = new CfdRunProgress(runId, runKey, CfdRunState.Solving, caseDirectory, model.MaxIterations);
        progress?.Report(now);
        var solveWatch = Stopwatch.StartNew();
        var solving = StepAsync("solve",
            new SubstrateStepRequest(runKey, caseDirectory, homeDirectory, capability.Backend, SubstrateStepKind.Solve, StartFromLatestTime: startFromLatestTime),
            ct);
        if (progress is not null) await FollowAsync(solving, now);
        var solveStep = await solving;
        solveWatch.Stop();

        var resources = new CfdRunResources(cells, solveStep.Ranks, WallMs(solveWatch, solveStep), solveStep.CpuSeconds, solveStep.PeakRssBytes);

        if (solveStep.Cancelled || ct.IsCancellationRequested)
        {
            var cancelRes = await ExecuteCancelEscalationAsync(runKey, cancelBoundedWait, stop);
            events = CfdRunStateMachine.TransitionToCancelled(events, clock.GetUtcNow(), "Cancelled by user request; partial outputs retained." + Unconfirmed(cancelRes));
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                preSolveMeshGate, null, resources, null, events, [], cancelRes);
        }

        // FR-211: the runner's time limit ends wsl.exe only; the run's processes are ended inside the distro.
        var killed = solveStep.TimedOut ? await ExecuteCancelEscalationAsync(runKey, cancelBoundedWait, stop) : null;

        // FR-210: a clean exit without the solver's output has no evaluated banner and no evaluated bounding, so it fails here. A step that
        // failed keeps its own reason (the time limit, a named step): a killed solver often leaves no output.
        bool outputLost = string.IsNullOrWhiteSpace(solveStep.StandardOutput);
        if (capability.Backend == CfdBackendKind.OpenFoamEsi && outputLost && solveStep.ExitCode == 0)
        {
            session.RecordCfdEvent("solver.process", "output-lost", solveWatch.Elapsed.TotalMilliseconds, new CfdTelemetry
            {
                RunKey12 = runKey[..12],
                Backend = model.BackendPin.Backend,
                Ranks = resources.Ranks,
                DurationMs = resources.WallMs,
                Outcome = "output-lost"
            });
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), OutputLostCode, SolverOutputLost);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                preSolveMeshGate, null, resources, null, events, [], null);
        }
        if (capability.Backend == CfdBackendKind.OpenFoamEsi && !outputLost)
        {
            var banner = SolverLauncherPolicy.ParseMasterBanner(solveStep.StandardOutput, model.BackendPin.BuildId, !model.BackendPin.VerifiedInstall);
            if (!banner.Passed)
            {
                events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), banner.CauseCode ?? "smoke.banner", banner.Reason);
                return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                    preSolveMeshGate, null, resources, null, events, [], killed);
            }
        }

        if (solveStep.ExitCode != 0)
        {
            string reason = solveStep.TimedOut
                ? string.Create(CultureInfo.InvariantCulture, $"The solve was stopped at its time limit after {solveStep.DurationMs / 3.6e6:0.0} h; its partial outputs are kept.") + (solveStep.FailureReason is { Length: > 0 } more ? " " + more : "") + Unconfirmed(killed)
                : solveStep.FailureReason is { Length: > 0 } named ? named : string.Format(CultureInfo.InvariantCulture, SolveExitFormat, solveStep.ExitCode);
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), "CFD-SOLVE-FAILED", reason);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                preSolveMeshGate, null, resources, null, events, [], killed);
        }

        // Harvesting & completion oracle (COMMIT-05, RUN-03): exit 0 alone NEVER promotes to Completed!
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Harvesting, clock.GetUtcNow());
        progress?.Report(now with { State = CfdRunState.Harvesting });
        var harvestWatch = Stopwatch.StartNew();
        HarvestResult harvested;
        try
        {
            // Off the caller's thread: the app calls this from its window, and a 3D case's files take a while to read.
            harvested = await Task.Run(() => capability.Backend == CfdBackendKind.OpenFoamEsi
                ? CfdOutputHarvester.HarvestOpenFoam(caseDirectory, runId, meshHash, model, solveStep.StandardOutput)
                : CfdOutputHarvester.HarvestSu2(caseDirectory, runId, meshHash, model, solveStep.StandardOutput), CancellationToken.None);
        }
        catch (ContractError err)
        {
            harvestWatch.Stop();
            session.RecordCfdEvent("cfd.harvest", err.Code, harvestWatch.Elapsed.TotalMilliseconds, new CfdTelemetry
            {
                RunKey12 = runKey[..12],
                DurationMs = harvestWatch.Elapsed.TotalMilliseconds,
                Outcome = err.Code
            });
            events = CfdRunStateMachine.TransitionToFailed(events, clock.GetUtcNow(), err.Code, err.Reason ?? Labels.CfdNoOutputs);
            return PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
                preSolveMeshGate, null, resources, null, events, [], null);
        }
        harvestWatch.Stop();

        MeshGateResult? finalMeshGate = preSolveMeshGate;
        if (observedMetrics is not null && harvested.YPlusP95 is not null && harvested.YPlusMax is not null)
        {
            var postOpts = (meshGateOptions ?? new MeshGateOptions(model.WallTreatment)) with
            {
                FieldIsStationary = harvested.ResidualSummary.CriterionMet
            };
            finalMeshGate = MeshGateEvaluator.EvaluateMeshGate(
                observedMetrics with { YPlusMin = harvested.YPlusMin, YPlusP95 = harvested.YPlusP95, YPlusMax = harvested.YPlusMax, YPlusP95Basis = harvested.YPlusP95Basis },
                postOpts);
        }
        else if (observedMetrics is null && preSolveMeshGate is not null && harvested.YPlusP95 is { } resumedP95 && harvested.YPlusMax is { } resumedMax)
        {
            // FR-071: a resumed run has no mesh metrics, so only its y+ is judged again, on the prior run's mesh result.
            var resumeOpts = (meshGateOptions ?? new MeshGateOptions(model.WallTreatment)) with { FieldIsStationary = harvested.ResidualSummary.CriterionMet };
            finalMeshGate = CfdResumeGate.Rejudge(preSolveMeshGate, resumeOpts, resumedP95, resumedMax, harvested.YPlusP95Basis);
        }

        var cpCheck = await Task.Run(() => CfdOutputHarvester.ValidateCheckpoint(caseDirectory, manifestHash, capability.Backend), CancellationToken.None);
        string? polyMeshHash = capability.Backend == CfdBackendKind.OpenFoamEsi
            ? await Task.Run(() => CfdResumeGate.ComputePolyMeshHash(caseDirectory), CancellationToken.None)
            : null;
        CfdCheckpointRecord? checkpoint = cpCheck.Valid && cpCheck.TimeDirectory is not null
            ? new CfdCheckpointRecord(cpCheck.TimeDirectory, cpCheck.ManifestHash!, HarvesterValidated: true, PolyMeshHash: polyMeshHash)
            : null;

        var terminalState = harvested.ResidualSummary.CriterionMet
            ? CfdRunState.Completed
            : CfdRunState.CompletedResidualNotMet;
        events = CfdRunStateMachine.AppendEvent(events, terminalState, clock.GetUtcNow(),
            reason: CfdRunStateMachine.CriterionShortfall(harvested.ResidualSummary, harvested.SolverLogReadTo));

        session.RecordCfdEvent("solver.process", terminalState == CfdRunState.Completed ? "completed" : "residual-not-met",
            solveWatch.Elapsed.TotalMilliseconds, new CfdTelemetry
            {
                RunKey12 = runKey[..12],
                Backend = model.BackendPin.Backend,
                Ranks = resources.Ranks,
                DurationMs = resources.WallMs,
                CpuSeconds = resources.CpuSeconds,
                PeakRssBytes = resources.PeakRssBytes,
                YPlusP95 = harvested.YPlusP95,
                OracleOutcome = "outputs-complete",
                CriterionMet = harvested.ResidualSummary.CriterionMet
            });

        session.RecordCfdEvent("cfd.harvest", "ok", harvestWatch.Elapsed.TotalMilliseconds, new CfdTelemetry
        {
            RunKey12 = runKey[..12],
            FilesParsed = harvested.FilesParsed,
            EvidenceRows = harvested.FieldEvidence.Count,
            DurationMs = harvestWatch.Elapsed.TotalMilliseconds,
            Outcome = "ok"
        });

        var outcome = PersistTerminal(runId, priorRunId, experimentId, caseIndex, runKey, caseModelHash, meshHash, model,
            finalMeshGate, harvested.ResidualSummary, resources, checkpoint, events, harvested.FieldEvidence, null);
        // 6. The velocity sample (Ruling 334): only a converged 3D wing run takes one, after it is recorded, so the sample can never
        // change the run's record or its label.
        if (outcome.ConvergedLabel is null || model.Section is not null || capability.Backend != CfdBackendKind.OpenFoamEsi) return outcome;
        // FR-171: the solver has ended, so a client would look frozen while the sample runs; say the phase, then how long it has taken.
        var sampling = now with { State = outcome.Run.CurrentState, Iteration = null, Cl = null, Cd = null, SamplingElapsed = TimeSpan.Zero };
        progress?.Report(sampling);
        var sampleWatch = Stopwatch.StartNew();
        var sampled = SampleFlowAsync(runKey, caseDirectory, homeDirectory, capability.Backend, cancelBoundedWait, stop, ct);
        if (progress is not null)
            while (await Task.WhenAny(sampled, Task.Delay(ProgressInterval, CancellationToken.None)) != sampled)
                progress.Report(sampling with { SamplingElapsed = sampleWatch.Elapsed });
        return outcome with { FlowSample = await sampled };
    }

    /// <summary>
    /// Writes the sampling dictionary from the run's wall sample and runs the sampling step (<see cref="FlowFieldSampling"/>). A failure
    /// is returned by name (<see cref="FlowFieldSampling.FailedCode"/>, words that name the velocity sampling) and recorded as the
    /// <c>cfd.flow-sample</c> event; the flow view then keeps its reason that the run did not sample the velocity.
    /// </summary>
    private async Task<CfdFlowSample> SampleFlowAsync(string runKey, string caseDirectory, string homeDirectory, CfdBackendKind backend, TimeSpan boundedWait, StopRequest stop, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        CfdFlowSample sample;
        try
        {
            string time = await Task.Run(() => FlowFieldSampling.WriteDictionary(caseDirectory), CancellationToken.None);
            var step = await StepAsync("sample", new SubstrateStepRequest(runKey, caseDirectory, homeDirectory, backend, SubstrateStepKind.SampleFlow), ct);
            var ended = step.TimedOut || step.Cancelled ? await ExecuteCancelEscalationAsync(runKey, boundedWait, stop) : null;
            sample = FlowFieldSampling.Judge(caseDirectory, time, step);
            // The run's record is sealed already, so the run log keeps the warning (its unconfirmed line) and the outcome says it.
            if (Unconfirmed(ended) is { Length: > 0 } warning) sample = sample with { Failure = sample.Failure + warning };
        }
        catch (ContractError e)
        {
            sample = new CfdFlowSample(null, watch.ElapsedMilliseconds, null, FlowFieldSampling.FailedCode, e.Reason ?? e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            sample = new CfdFlowSample(null, watch.ElapsedMilliseconds, null, FlowFieldSampling.FailedCode,
                "The velocity sampling could not write its dictionary: " + e.Message);
        }
        session.RecordCfdEvent("cfd.flow-sample", sample.Succeeded ? "ok" : sample.FailureCode!, sample.DurationMs, new CfdTelemetry
        {
            RunKey12 = runKey[..12],
            DurationMs = sample.DurationMs,
            PeakRssBytes = sample.PeakRssBytes,
            TimeDirectory = sample.TimeName,
            Outcome = sample.Succeeded ? "ok" : sample.Failure
        });
        return sample;
    }

    /// <summary>Reports the solver's last finished iteration whenever it has moved, until <paramref name="solving"/> ends.</summary>
    private async Task FollowAsync(Task solving, CfdRunProgress now)
    {
        while (await Task.WhenAny(solving, Task.Delay(ProgressInterval)) != solving)
        {
            if (await Task.Run(() => CfdForceTail.Read(now.CaseDirectory!)) is not { } last || last.Iteration == now.Iteration) continue;
            now = now with { Iteration = last.Iteration, Cl = last.Cl, Cd = last.Cd };
            progress!.Report(now);
        }
    }

    /// <summary>
    /// Ends the run's processes in the distro. A substrate that throws counts as a kill that was not confirmed: the run still ends with its
    /// record (G-06). The event's duration is the time from the user's request to the clean scan; without a request (a time limit) or a
    /// clean scan it is null, Not recorded.
    /// </summary>
    private async Task<SubstrateCancelResult> ExecuteCancelEscalationAsync(string runKey, TimeSpan boundedWait, StopRequest stop)
    {
        SubstrateCancelResult cancelRes;
        try { cancelRes = await substrate.CancelRunAsync(runKey, boundedWait, CancellationToken.None); }
        catch (Exception) { cancelRes = new SubstrateCancelResult(false, false, 0, new OrphanScanResult(runKey, [], ScanFailed: true)); }
        scanAfterLastStep = cancelRes.OrphanScan;
        double? toClean = cancelRes.OrphanScan.Clean ? stop.ElapsedMs : null;
        session.RecordCfdEvent("cfd.cancel", cancelRes.OrphanScan.Clean ? "cancelled" : "orphans-remaining",
            toClean, new CfdTelemetry
            {
                RunKey12 = runKey[..12],
                DurationMs = toClean,
                OrphansFound = cancelRes.OrphanScan.SurvivingPids.Count,
                Outcome = cancelRes.OrphanScan.Clean ? "cancelled" : "orphans-remaining"
            });
        return cancelRes;
    }

    private static string Unconfirmed(SubstrateCancelResult? killed) => killed is { OrphanScan.Clean: false } ? KillNotConfirmed : "";

    /// <summary>When the user asked for the Stop: the moment the run's token was cancelled.</summary>
    private sealed class StopRequest : IDisposable
    {
        private readonly CancellationTokenRegistration registration;
        private long requestedAt;

        public StopRequest(CancellationToken ct) => registration = ct.Register(() => Volatile.Write(ref requestedAt, Stopwatch.GetTimestamp()));

        /// <summary>Milliseconds since the request; null when there was none.</summary>
        public double? ElapsedMs => Volatile.Read(ref requestedAt) is var at and not 0 ? Stopwatch.GetElapsedTime(at).TotalMilliseconds : null;

        public void Dispose() => registration.Dispose();
    }

    private CfdPipelineOutcome PersistTerminal(
        string runId,
        string? priorRunId,
        string? experimentId,
        int caseIndex,
        string runKey,
        string caseModelHash,
        string meshHash,
        TypedCaseModel model,
        MeshGateResult? meshGate,
        ResidualSummary? residualSummary,
        CfdRunResources resources,
        CfdCheckpointRecord? checkpoint,
        IReadOnlyList<CfdRunStateEvent> events,
        IReadOnlyList<FieldEvidenceRecord> evidence,
        SubstrateCancelResult? cancelResult)
    {
        var record = CfdRunRecords.Seal(new CfdRunRecord(
            runId, priorRunId, experimentId, caseIndex, runKey, "", caseModelHash, meshHash,
            model.BackendPin, model.Inputs, model.Water, model.Op, model.Reference,
            meshGate, residualSummary, resources, checkpoint, events, model.Section?.Summary, shapeDeviation,
            CfdCaseIdentity.RouteLabel(model.EffectiveMesh.Mesher), foilClass, meshChoice, cellLean, Execution: substrate.Execution, Settings: CfdCaseModels.SettingsOf(model)));

        sealedRun = record;
        session.RecordCfdRun(record);
        foreach (var ev in evidence)
            session.RecordFieldEvidence(ev);

        progress?.Report(new CfdRunProgress(runId, runKey, record.CurrentState, caseDirectoryNow, model.MaxIterations));

        bool outputsComplete = record.CurrentState is CfdRunState.Completed or CfdRunState.CompletedResidualNotMet;
        string? convergedLabel = CfdRunProjection.ConvergedLabel(record, intact: true);
        return new CfdPipelineOutcome(record, evidence, convergedLabel, cancelResult, lastMeshStep);
    }
}
