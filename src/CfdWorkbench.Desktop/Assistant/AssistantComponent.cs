using System.Diagnostics;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// What the assistant needs from the workbench (W4, E row item 1): the open revision, the bytes of an accepted revision, the one
/// command path that commits, and the change notification. The controller implements it; the assistant reads nothing else.
/// </summary>
public interface IAssistantHost
{
    /// <summary>The accepted id of the open revision, or null when no foil is open.</summary>
    string? CurrentAcceptedId { get; }

    /// <summary>The bytes of an accepted revision in this session, or null when it is not in the session.</summary>
    byte[]? AcceptedSourceOf(string acceptedId);

    /// <summary>Runs <paramref name="command"/> on the controller's direct-command path (refusals, undo step, status report).</summary>
    Task<CommitOutcome> RunCommandAsync(Func<CommitOutcome> command);

    /// <summary>Commits <paramref name="candidate"/> over <paramref name="baseAcceptedId"/> as one undo step; returns the new accepted id.</summary>
    string CommitAssistantEdit(string operationId, string baseAcceptedId, byte[] candidate);

    /// <summary>The key or the eval receipt changed (the Setup area enables its prompt from this).</summary>
    void AssistantAvailabilityChanged(bool hasApiKey);

    /// <summary>The document changed outside a command's own notification.</summary>
    void NotifyChanged();

    /// <summary>The Analysis area's freshness for the open revision (GAI-01b): read from its projection, never inferred.</summary>
    GuidedAnalysisFreshness AnalysisFreshness { get; }

    /// <summary>The Analysis area's live readouts as text ("Group: Label = Value unit; ..."), or empty without a result.</summary>
    string AnalysisReadoutsText { get; }

    /// <summary>Shows the area that holds <paramref name="controlId"/> (CAD: the foil's Properties rows; Analysis: the Analysis
    /// view). The caller focuses the control once it is laid out.</summary>
    void RevealControl(string targetArea, string controlId);

    /// <summary>Undoes the last command when it committed <paramref name="committedAcceptedId"/>; false when another change came after.</summary>
    bool UndoAssistantEdit(string committedAcceptedId);

    /// <summary>The workbench's one CFD substrate factory, the one the Run area builds its substrate with (FR-009).</summary>
    ICfdRunSubstrateFactory CfdSubstrateFactory { get; }

    /// <summary>Runs the root 2D-section case of the open revision at the Analysis conditions on <paramref name="substrate"/>, by the
    /// Run area's path (<see cref="CfdCaseRun"/>), and returns the sealed record the run left in the ledger.</summary>
    Task<CfdRunRecord> RunSectionCaseAsync(ICfdRunSubstrate substrate, CancellationToken ct);
}

/// <summary>The Analysis area's state for the Tier-0 next-action engine: fresh means its latest run is of the open revision.</summary>
public sealed record GuidedAnalysisFreshness(bool HasFreshAnalysis, bool HasTakeoffEvaluation, string? LatestRunKey);

/// <summary>FR-038's CFD check: the run it recorded, or why the factory refused to build a substrate (no run is recorded then).</summary>
public sealed record GuidedCfdCheck(CfdSubstrateRefusal? Refusal, CfdRunRecord? Run);

/// <summary>The CAD preview a prompt produced: the gate's result, and the validation input to send with consent (null when blocked).</summary>
public sealed record CadPreviewPreparation(AssistantPreviewResult Preview, AssistantValidationInput? ValidationInput)
{
    public bool Allowed => Preview.Allowed && Preview.Prepared is not null && ValidationInput is not null;
}

/// <summary>
/// The assistant as one component (W4, Ruling 311 Q6): it owns the runtime hub, the CAD geometry-edit preview and apply path
/// (FR-002), and their disposal. The controller holds one and lends it an <see cref="IAssistantHost"/>; views reach the assistant
/// through it, so no assistant state lives in <c>WorkbenchController</c> or <c>ModelArea</c>.
/// </summary>
public sealed class AssistantComponent : IDisposable
{
    private const string CadSystemPrompt =
        "Propose typed geometry edits on the current accepted revision. Never emit raw coordinates or meshes.";

    /// <summary>The guided actions the Desktop keeps for its telemetry readout (bounded; zero PII, Ruling 311).</summary>
    public const int GuidedActionCapacity = 64;

    private readonly IAssistantHost host;
    private readonly Queue<GuidedActionTelemetry> guidedActions = new();
    private readonly Lock guidedActionsLock = new();

    public AssistantComponent(IAssistantHost host, ICredentialStore? credentialStore = null, IAssistantSettingsStore? settingsStore = null)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        Hub = new AssistantRuntimeHub(credentialStore, settingsStore);
        Hub.StateChanged += OnHubStateChanged;
        // simplify: the Desktop passes no physics probe, so a guided preview reads "Not evaluated" and points at Analysis. Ceiling: no
        // takeoff delta in the preview. Upgrade trigger: a synchronous local physics tier the host can run on candidate bytes.
        Guided = new GuidedAssistantService(Hub.Service);
        Guided.ActionRecorded += OnGuidedAction;
        host.AssistantAvailabilityChanged(Hub.HasApiKey);
    }

    public AssistantRuntimeHub Hub { get; }

    /// <summary>The guided assistant (W4, Ruling 311): the v3 receipt gate, one request per consented call, the compiled CAD preview.</summary>
    public GuidedAssistantService Guided { get; }

    /// <summary>The most recent guided actions, oldest first, as <see cref="GuidedAssistantService.ActionRecorded"/> raised them.</summary>
    public IReadOnlyList<GuidedActionTelemetry> RecentGuidedActions
    {
        get
        {
            lock (guidedActionsLock) return guidedActions.ToArray();
        }
    }

    /// <summary>The Tier-0 snapshot of the open revision with the host's analysis freshness, or null when no foil is open.</summary>
    public GuideContextSnapshot? GuideSnapshot()
    {
        if (host.CurrentAcceptedId is not { } id || host.AcceptedSourceOf(id) is not { } bytes) return null;
        var freshness = host.AnalysisFreshness;
        try
        {
            return GuidedNextActions.Snapshot(bytes, id, freshness.HasFreshAnalysis, freshness.HasTakeoffEvaluation, freshness.LatestRunKey);
        }
        catch (ContractError)
        {
            return null;   // a revision the engine cannot read ranks no step; the CAD views show its own error
        }
    }

    /// <summary>The live context the Ask tab quotes to the model (GAI-03): the wing's planform numbers and the Analysis readouts.</summary>
    public static string LiveContext(GuideContextSnapshot snapshot, string analysisReadouts)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        string wing = string.Create(invariant,
            $"Wing: S = {snapshot.AreaSquareMeters * 1e4:0.0} cm2, span b = {snapshot.SpanMeters * 1e3:0.0} mm, AR = {snapshot.AspectRatio:0.00}, " +
            $"root chord = {snapshot.RootChordMeters * 1e3:0.0} mm, flat tip edge = {snapshot.TipFlatEdgeMeters * 1e3:0.0} mm.");
        return string.IsNullOrWhiteSpace(analysisReadouts) ? wing + " Analysis: no current result." : wing + " Analysis: " + analysisReadouts;
    }

    /// <summary>The Analysis area's freshness for the open revision, as the host reads it now.</summary>
    public GuidedAnalysisFreshness AnalysisFreshnessNow => host.AnalysisFreshness;

    /// <summary>The Analysis readouts of the open revision (for <see cref="LiveContext"/>).</summary>
    public string AnalysisReadouts => host.AnalysisReadoutsText;

    /// <summary>The bytes of an accepted revision in this session.</summary>
    public byte[]? AcceptedSourceOf(string acceptedId) => host.AcceptedSourceOf(acceptedId);

    /// <summary>Recompiles <paramref name="draft"/> over the open revision (hold policy, repair, refresh after drift). No request.</summary>
    public CadEditPreview? RecompileOverCurrent(GeometryEditDraftSpec draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (host.CurrentAcceptedId is not { } id || host.AcceptedSourceOf(id) is not { } bytes) return null;
        return Guided.Preview(bytes, id, draft with { BaseAcceptedId = id, BaseDriftDetected = false, AcceptAllowed = true, DriftReason = null });
    }

    /// <summary>
    /// Applies a compiled guided preview (GAI-04a..07a): commits exactly <see cref="CadEditPreview.CandidateSourceBytes"/> over its base as
    /// one undo step, after checking the open revision is still that base (GAI-08a). Then re-reads the committed wing (FR-038 re-analysis).
    /// </summary>
    public async Task<CommitOutcome> ApplyCadPreviewAsync(CadEditPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (!preview.Succeeded || !preview.AcceptAllowed || preview.CandidateSourceBytes is not { } candidate)
            return new CommitOutcome.Refused(preview.ErrorCode ?? "AI-PREVIEW-REFUSED", preview.ErrorMessage ?? GuidedCopy.GuidedPreviewNotAdmitted);
        if (!string.Equals(host.CurrentAcceptedId, preview.BaseAcceptedId, StringComparison.Ordinal))
            return new CommitOutcome.Refused("AI-BASE-DRIFT", AssistantCopy.BaseRevisionDriftNotice);
        var outcome = await host.RunCommandAsync(() =>
        {
            string id = host.CommitAssistantEdit(Guid.NewGuid().ToString("D"), preview.BaseAcceptedId, candidate);
            return new CommitOutcome.Committed(id, GuidedCopy.Applied(preview.Operations.Count));
        });
        if (outcome is CommitOutcome.Committed committed)
        {
            LastGuidedCommitId = committed.AcceptedId;
            host.NotifyChanged();
        }
        return outcome;
    }

    /// <summary>The accepted id the last guided apply committed, for Undo Last AI Edit (GAI-08c).</summary>
    public string? LastGuidedCommitId { get; private set; }

    /// <summary>Undo Last AI Edit: one undo step when the last change is still the guided apply.</summary>
    public bool UndoLastGuidedEdit()
    {
        if (LastGuidedCommitId is not { } id || !host.UndoAssistantEdit(id)) return false;
        LastGuidedCommitId = null;
        return true;
    }

    /// <summary>FR-038 re-analysis of the open revision (no request): the next steps for the wing as committed.</summary>
    public GuidedReanalysis? Reanalyze()
    {
        if (host.CurrentAcceptedId is not { } id || host.AcceptedSourceOf(id) is not { } bytes) return null;
        return Guided.Reanalyze(bytes, id, host.AnalysisFreshness.LatestRunKey);
    }

    /// <summary>
    /// FR-038's CFD step (W6 round 3; Ruling 311 Q9 lifted for it): the root 2D-section case of the open revision at the Analysis
    /// conditions, through the Run area's factory, builder and pipeline. It sends no model request. A refusal records no run; the
    /// step's outcome and duration join the guided actions (<c>cfd-check</c>). <paramref name="trimmed"/> hears the retention line
    /// (Ruling 333 D6) when this start trimmed earlier runs, before the run starts.
    /// </summary>
    public async Task<GuidedCfdCheck> RunCfdCheckAsync(CancellationToken ct = default, Action<string>? trimmed = null)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            // FR-118: Create refuses a runs folder the solver cannot read with a ContractError, so it is measured with the run.
            var choice = host.CfdSubstrateFactory.Create();
            if (choice.RetentionNote is { Length: > 0 } freed) trimmed?.Invoke(freed);
            if (!choice.Qualified)
            {
                RecordCfdCheck("refused", choice.Refusal?.ToString(), start);
                return new GuidedCfdCheck(choice.Refusal, null);
            }
            var run = await host.RunSectionCaseAsync(choice.Substrate!, ct);
            RecordCfdCheck(run.CurrentState.ToString(), run.Events[^1].Code, start);
            host.NotifyChanged();
            return new GuidedCfdCheck(null, run);
        }
        catch (OperationCanceledException)
        {
            RecordCfdCheck("cancelled", null, start);
            throw;
        }
        catch (ContractError error)
        {
            RecordCfdCheck("failed", error.Code, start);
            throw;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // FR-123: the runs root could not be made or read. The event carries a code, never the message or path; the sidebar's own
            // catch shows the failure, so it is rethrown as it was.
            RecordCfdCheck("failed", "CFD-RUNS-ROOT-IO", start);
            throw;
        }
    }

    private void RecordCfdCheck(string outcome, string? code, long start) =>
        OnGuidedAction(new GuidedActionTelemetry("cfd-check", outcome, code, Stopwatch.GetElapsedTime(start).TotalMilliseconds, 0));

    /// <summary>Shows the area that holds a hint's control (Open manually, Spotlight, Open control).</summary>
    public void RevealControl(NextActionHint hint)
    {
        ArgumentNullException.ThrowIfNull(hint);
        host.RevealControl(hint.TargetArea, hint.TargetControlId);
    }

    private void OnGuidedAction(GuidedActionTelemetry action)
    {
        lock (guidedActionsLock)
        {
            guidedActions.Enqueue(action);
            while (guidedActions.Count > GuidedActionCapacity) guidedActions.Dequeue();
        }
    }

    /// <summary>The last geometry edit that committed, for the one-step undo story (GAI-08c).</summary>
    public GeometryEditDraftSpec? LastGeometryEdit { get; private set; }

    public bool IsDisposed { get; private set; }

    /// <summary>The open revision's accepted id; the consent dialog compares a proposal's base to it (base drift, C5).</summary>
    public string? CurrentAcceptedId => host.CurrentAcceptedId;

    /// <summary>
    /// What applying <paramref name="draftSpec"/> would commit (FR-002, G7): the bytes <see cref="AssistantEditPlanner"/> computes from
    /// the proposal's base revision, or null when that revision is not in this session. Pure; nothing is committed.
    /// </summary>
    public AssistantEditPlan? PreviewGeometryEdit(GeometryEditDraftSpec draftSpec)
    {
        ArgumentNullException.ThrowIfNull(draftSpec);
        return host.AcceptedSourceOf(draftSpec.BaseAcceptedId) is { } baseBytes ? AssistantEditPlanner.Plan(baseBytes, draftSpec) : null;
    }

    /// <summary>
    /// Applies a deterministically validated <see cref="GeometryEditDraftSpec"/> (AI-07, FR-002): every operation or none. The
    /// committed bytes are exactly <see cref="PreviewGeometryEdit"/>'s, as one undo step, after checking that the open revision still
    /// matches <c>BaseAcceptedId</c>. A refused operation refuses the proposal with its typed code.
    /// </summary>
    public async Task<CommitOutcome> ApplyGeometryEditAsync(GeometryEditDraftSpec draftSpec)
    {
        ArgumentNullException.ThrowIfNull(draftSpec);
        string? currentAccepted = host.CurrentAcceptedId;
        if (currentAccepted is null)
            return new CommitOutcome.Refused("DOC-EMPTY", "Open a foil before applying an assistant geometry edit.");
        if (draftSpec.BaseDriftDetected || !draftSpec.AcceptAllowed ||
            !string.Equals(currentAccepted, draftSpec.BaseAcceptedId, StringComparison.Ordinal))
        {
            return new CommitOutcome.Refused("AI-BASE-DRIFT", AssistantCopy.BaseRevisionDriftNotice);
        }

        var outcome = await host.RunCommandAsync(() =>
        {
            var plan = PreviewGeometryEdit(draftSpec)
                ?? throw new ContractError("AI-BASE-DRIFT", AssistantCopy.BaseRevisionDriftNotice);
            if (plan.Refused is { } refused)
            {
                string which = refused.Index < 0 ? "" : $"Edit {refused.Index + 1} of {draftSpec.Operations.Count} ({refused.Kind}): ";
                throw new ContractError(refused.RefusalCode!, which + refused.Detail);
            }
            string id = host.CommitAssistantEdit(Guid.NewGuid().ToString("D"), draftSpec.BaseAcceptedId, plan.Bytes);
            return new CommitOutcome.Committed(id,
                $"Applied assistant geometry edit ({draftSpec.ProposalId}): {plan.Ops.Count} of {draftSpec.Operations.Count} changes.");
        });

        if (outcome is CommitOutcome.Committed)
        {
            LastGeometryEdit = draftSpec;
            host.NotifyChanged();
        }
        return outcome;
    }

    /// <summary>
    /// Builds the redacted, consentable CAD request for <paramref name="prompt"/> over the open revision (AI-07). Nothing is sent:
    /// the consent dialog sends it. A closed document or a blocked gate returns the block with no validation input.
    /// </summary>
    public async Task<CadPreviewPreparation> PrepareCadPreviewAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        string? currentAcceptedId = host.CurrentAcceptedId;
        if (currentAcceptedId is null)
        {
            return new CadPreviewPreparation(new AssistantPreviewResult(
                Allowed: false,
                BlockKind: AssistantGateBlockKind.SettingsError,
                BlockCode: "DOC-CLOSED",
                Message: "Open or seed a foil first.",
                Prepared: null,
                Eligibility: null,
                DailyUsedUtc: 0,
                DailyCap: 0), null);
        }

        byte[]? baseBytes = host.AcceptedSourceOf(currentAcceptedId);
        var stationEtas = baseBytes is null ? null : AssistantEditPlanner.StationEtas(baseBytes);
        var movableEtas = baseBytes is null ? null : AssistantEditPlanner.MovableChannelEtas(baseBytes);
        var context = new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            CurrentAcceptedId: currentAcceptedId,
            ExistingStationEtas: stationEtas is { Count: > 0 } ? stationEtas : null,
            MovableChannelEtas: movableEtas is { Count: > 0 } ? movableEtas : null);
        var preview = await Hub.PreparePreviewAsync(
            new AssistantPreviewRequest(AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CadSystemPrompt, prompt, ValidationContext: context),
            ct: cancellationToken);
        return preview.Allowed && preview.Prepared is { } prepared
            ? new CadPreviewPreparation(preview, context with { ProposalId = prepared.RequestId })
            : new CadPreviewPreparation(preview, null);
    }

    /// <summary>The sidebar's line after Accept (FR-002): the report, or the refusal's copy with its typed code.</summary>
    public static string ApplyFeedback(CommitOutcome commit) => commit switch
    {
        CommitOutcome.Committed committed => committed.Report,
        CommitOutcome.Refused refused => $"{refused.Copy} ({refused.Code})",
        _ => "Geometry edit not applied."
    };

    private void OnHubStateChanged()
    {
        if (IsDisposed) return;
        host.AssistantAvailabilityChanged(Hub.HasApiKey);
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        Hub.StateChanged -= OnHubStateChanged;
        Guided.ActionRecorded -= OnGuidedAction;
        Hub.Dispose();
    }
}
