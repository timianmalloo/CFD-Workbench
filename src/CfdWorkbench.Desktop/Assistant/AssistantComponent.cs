using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;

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
}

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

    private readonly IAssistantHost host;

    public AssistantComponent(IAssistantHost host, ICredentialStore? credentialStore = null, IAssistantSettingsStore? settingsStore = null)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        Hub = new AssistantRuntimeHub(credentialStore, settingsStore);
        Hub.StateChanged += OnHubStateChanged;
        host.AssistantAvailabilityChanged(Hub.HasApiKey);
    }

    public AssistantRuntimeHub Hub { get; }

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

        var context = new AssistantValidationInput(AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CurrentAcceptedId: currentAcceptedId);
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
        Hub.Dispose();
    }
}
