using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.Assistant;

/// <summary>The guided steps the service sends: the CAD edit, contextual Q&amp;A, the explanation step, and the FR-038 loop steps
/// (goal, candidate, optimize seed). Re-analysis is local and sends nothing.</summary>
public enum GuidedStep
{
    CadEdit,
    Ask,
    Explain,
    Goal,
    Candidate,
    OptimizeSeed
}

/// <summary>The typed state of one guided call. Every state but <see cref="Shown"/> leaves the accepted revision untouched.</summary>
public enum GuidedCallState
{
    Shown,
    Withheld,
    Refused,
    Locked,
    NoKey,
    DailyCap,
    Blocked,
    Timeout,
    RateLimited,
    Failed
}

/// <summary>One guided request: the step, the user's words, and the facts the reply is validated against (which the model also
/// sees, quoted as data).</summary>
public sealed record GuidedRequest(GuidedStep Step, string UserPrompt, AssistantValidationInput Validation,
    IReadOnlyList<UntrustedExcerpt>? Excerpts = null);

/// <summary>A prepared guided call for the AI-04 consent preview, or the gate state that stopped it before any request.</summary>
public sealed record GuidedPrepared(GuidedRequest Request, PreparedAssistantCall? Call, GuidedCallOutcome? Blocked);

/// <summary>The outcome of one guided call. <see cref="RetryAfterSeconds"/> is the provider's <c>retry-after</c> on a rate limit.</summary>
public sealed record GuidedCallOutcome(
    GuidedStep Step,
    GuidedCallState State,
    string? Code,
    string? Message,
    int? RetryAfterSeconds,
    AssistantResponseValidation? Validation,
    AssistantAuditEntry? Audit);

/// <summary>A local physics reading of one foil; null values are "not evaluated".</summary>
public sealed record GuidedPhysicsReading(double? TakeoffSpeedKn, double? ClMax);

/// <summary>The host's local physics tier, read for the preview's before and after (the service never runs a solver itself).</summary>
public delegate GuidedPhysicsReading GuidedPhysicsProbe(byte[] foilBytes);

/// <summary>A guided CAD edit: the call's outcome and, when it was shown, the compiled preview.</summary>
public sealed record GuidedCadEdit(GuidedCallOutcome Outcome, CadEditPreview? Preview);

/// <summary>The FR-038 re-analysis step: the committed wing's estimates, the local physics reading, and the next steps for it.</summary>
public sealed record GuidedReanalysis(WingEstimates Estimates, GuidedPhysicsReading? Physics, GuideContextSnapshot Snapshot,
    IReadOnlyList<NextActionHint> Hints);

/// <summary>
/// The guided assistant's service surface for the Desktop (track E): the receipt gate (a v3 receipt, Ruling 311 Q8), one request
/// per consented call through the configured endpoint (<see cref="AssistantService"/>), validation by <see cref="AssistantValidators"/>,
/// and for a CAD edit the compiled <see cref="CadEditPreview"/> (<see cref="GuidedAssistantCompiler"/>) with its physics preview.
/// It reads eval receipts and never mints one (H6).
/// </summary>
public sealed class GuidedAssistantService(AssistantService assistant, GuidedPhysicsProbe? physics = null)
{
    public const string PhysicsDisclosure = "Local estimate from the analysis tier; not a CFD result.";
    public const string PhysicsNotEvaluated = "Not evaluated. Run Analysis to see the effect on takeoff speed.";
    public const string TimeoutMessage = "The model did not answer in time. Nothing changed. Retry, or raise the timeout in Assistant settings.";

    private const string SystemPrompt =
        "CFD-Workbench guided assistant. Answer only with the response contract below. Quote only numerals present in the quoted data. " +
        "Never send coordinates; geometry changes are typed edits that the app compiles and checks.";

    private readonly AssistantService assistant = assistant ?? throw new ArgumentNullException(nameof(assistant));
    private readonly GuidedPhysicsProbe? probe = physics;

    /// <summary>Raised once per guided call or local step (zero PII).</summary>
    public event Action<GuidedActionTelemetry>? ActionRecorded;

    public static GuidedRequest CadEdit(
        string prompt,
        string currentAcceptedId,
        IReadOnlySet<string>? admittedMySectionIds = null,
        string? sharedContextText = null,
        IReadOnlyList<double>? existingStationEtas = null,
        IReadOnlyDictionary<string, IReadOnlyList<double>>? movableChannelEtas = null) =>
        new(GuidedStep.CadEdit, prompt, new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            CurrentAcceptedId: currentAcceptedId,
            AdmittedMySectionIds: admittedMySectionIds,
            ExistingStationEtas: existingStationEtas,
            SharedContextText: sharedContextText,
            UserPrompt: prompt,
            MovableChannelEtas: movableChannelEtas));

    /// <summary>Contextual Q&amp;A (GAI-03): <paramref name="liveAnalysisContext"/> is the live readouts' text; the model sees it as
    /// data and the reply may quote only its numerals.</summary>
    public static GuidedRequest Ask(string question, string liveAnalysisContext, IReadOnlySet<string>? knowledgeIds = null,
        IReadOnlyList<UntrustedExcerpt>? excerpts = null) =>
        new(GuidedStep.Ask, question, new AssistantValidationInput(AssistantArea.Cad, AssistantProposalKind.ContextualQa,
            KnownKnowledgeIds: knowledgeIds, SharedContextText: liveAnalysisContext, UserPrompt: question),
            Excerpts: excerpts);

    /// <summary>The explanation step: a grounded explanation of the runs in <paramref name="runIds"/>.</summary>
    public static GuidedRequest Explain(string prompt, IReadOnlySet<string> runIds, string liveAnalysisContext, IReadOnlySet<string>? knowledgeIds = null) =>
        new(GuidedStep.Explain, prompt, new AssistantValidationInput(AssistantArea.Analysis, AssistantProposalKind.AnalysisExplanation,
            AllowedRunIds: runIds, KnownKnowledgeIds: knowledgeIds, SharedContextText: liveAnalysisContext, UserPrompt: prompt));

    /// <summary>FR-038 goal: the brief as a FoilReq document.</summary>
    public static GuidedRequest Goal(string prompt) =>
        new(GuidedStep.Goal, prompt, new AssistantValidationInput(AssistantArea.Notebook, AssistantProposalKind.RequirementDecomp, UserPrompt: prompt));

    /// <summary>FR-038 candidate: a candidate intent delta checked against the FoilReq bounds.</summary>
    public static GuidedRequest Candidate(string prompt) =>
        new(GuidedStep.Candidate, prompt, new AssistantValidationInput(AssistantArea.Notebook, AssistantProposalKind.CandidateIntentDelta, UserPrompt: prompt));

    /// <summary>FR-038 optimize seed: an optimize experiment-config whose fields seed Area 4 (Ruling 311 Q9).</summary>
    public static GuidedRequest OptimizeSeed(string prompt) =>
        new(GuidedStep.OptimizeSeed, prompt, new AssistantValidationInput(AssistantArea.Experiment, AssistantProposalKind.ExperimentConfig, UserPrompt: prompt));

    /// <summary>The kind of the receipt that decides for the configured model (no request).</summary>
    public async Task<AssistantReceiptKind> ReceiptKindAsync(CancellationToken ct = default) =>
        GuidedReceiptGate.KindFor((await assistant.GetStatusAsync(ct).ConfigureAwait(false)).Settings);

    /// <summary>The gate and the byte-exact payload for the AI-04 consent preview. Sends nothing.</summary>
    public async Task<GuidedPrepared> PrepareAsync(GuidedRequest request, RedactionContext? redaction = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var preview = await assistant.PreparePreviewAsync(new AssistantPreviewRequest(request.Validation.Area, request.Validation.ProposalKind,
            SystemPrompt, request.UserPrompt, request.Excerpts, ValidationContext: request.Validation, Features: AssistantFeatureSet.Guided),
            redaction, ct).ConfigureAwait(false);
        if (preview.Allowed) return new GuidedPrepared(request, preview.Prepared, null);
        var state = preview.BlockKind switch
        {
            AssistantGateBlockKind.UnevaluatedModel => GuidedCallState.Locked,
            AssistantGateBlockKind.NoApiKey => GuidedCallState.NoKey,
            AssistantGateBlockKind.DailyCapReached => GuidedCallState.DailyCap,
            _ => GuidedCallState.Blocked
        };
        var blocked = new GuidedCallOutcome(request.Step, state, preview.BlockCode, preview.Message, null, null, null);
        Record(blocked, 0, 0);
        return new GuidedPrepared(request, null, blocked);
    }

    /// <summary>Sends one consented call (exactly one request) and reads the reply through the validators.</summary>
    public async Task<GuidedCallOutcome> SendAsync(GuidedPrepared prepared, string consentedPayloadSha256, CancellationToken ct = default,
        Action<LlmStreamProgress>? onStreamProgress = null)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (prepared.Blocked is { } blocked) return blocked;
        var call = prepared.Call ?? throw new ArgumentException("A prepared call has a call or a blocked state.", nameof(prepared));
        var result = await assistant.ExecuteConsentedAsync(call, consentedPayloadSha256, prepared.Request.Validation, ct, onStreamProgress).ConfigureAwait(false);
        var outcome = Outcome(prepared.Request.Step, result);
        Record(outcome, result.Transport?.DurationMs ?? 0, result.Validation?.GeometryEdit?.Operations.Count ?? 0);
        return outcome;
    }

    /// <summary>A guided CAD edit: one request, then, when the reply is shown, the compiled preview over the accepted bytes.</summary>
    public async Task<GuidedCadEdit> SendCadEditAsync(GuidedPrepared prepared, string consentedPayloadSha256, byte[] acceptedBytes,
        string currentAcceptedId, CancellationToken ct = default, Action<LlmStreamProgress>? onStreamProgress = null)
    {
        ArgumentNullException.ThrowIfNull(acceptedBytes);
        var outcome = await SendAsync(prepared, consentedPayloadSha256, ct, onStreamProgress).ConfigureAwait(false);
        return outcome is { State: GuidedCallState.Shown, Validation.GeometryEdit: { } draft }
            ? new GuidedCadEdit(outcome, Preview(acceptedBytes, currentAcceptedId, draft))
            : new GuidedCadEdit(outcome, null);
    }

    /// <summary>Compiles <paramref name="draft"/> locally (no request) and adds the physics preview of the admitted candidate. Switching
    /// the hold policy calls this again with the edited draft.</summary>
    public CadEditPreview Preview(byte[] acceptedBytes, string currentAcceptedId, GeometryEditDraftSpec draft)
    {
        var preview = GuidedAssistantCompiler.Preview(acceptedBytes, currentAcceptedId, draft);
        if (!preview.Succeeded) return preview;
        if (probe is null)
            return preview with { PhysicsPreview = new GuidedPhysicsPreview(null, null, null, null, [PhysicsNotEvaluated], EvaluatedLocally: false) };
        var before = probe(acceptedBytes);
        var after = probe(preview.CandidateSourceBytes!);
        return preview with
        {
            PhysicsPreview = new GuidedPhysicsPreview(before.TakeoffSpeedKn, after.TakeoffSpeedKn, before.ClMax, after.ClMax, [PhysicsDisclosure], EvaluatedLocally: true)
        };
    }

    /// <summary>FR-038 re-analysis of the committed wing (no request): its estimates, the local physics reading, and the next steps.
    /// The analysis is fresh only when the physics tier ran.</summary>
    public GuidedReanalysis Reanalyze(byte[] committedBytes, string acceptedId, string? runKey)
    {
        ArgumentNullException.ThrowIfNull(committedBytes);
        var reading = probe?.Invoke(committedBytes);
        var snapshot = GuidedNextActions.Snapshot(committedBytes, acceptedId, hasFreshAnalysis: reading is not null,
            hasTakeoffEvaluation: reading?.TakeoffSpeedKn is not null, latestRunKey: reading is null ? null : runKey);
        var hints = GuidedNextActions.Rank(snapshot);
        ActionRecorded?.Invoke(new GuidedActionTelemetry("reanalysis", reading is null ? "not-evaluated" : "evaluated", null, 0, 0));
        return new GuidedReanalysis(WingEstimates.From(committedBytes, "guided", 0), reading, snapshot, hints);
    }

    private static GuidedCallOutcome Outcome(GuidedStep step, AssistantExecutionResult result)
    {
        if (result.Validation is { } validation)
        {
            var state = validation.Verdict switch
            {
                AssistantVerdict.Shown => GuidedCallState.Shown,
                AssistantVerdict.Withheld => GuidedCallState.Withheld,
                _ => GuidedCallState.Refused
            };
            return new GuidedCallOutcome(step, state, result.ErrorCode, result.ErrorMessage, null, validation, result.AuditEntry);
        }
        if (result.Transport is { } transport)
        {
            return transport.ErrorKind switch
            {
                AssistantTransportErrorKind.Timeout =>
                    new GuidedCallOutcome(step, GuidedCallState.Timeout, transport.ErrorCode, TimeoutMessage, null, null, result.AuditEntry),
                AssistantTransportErrorKind.RateLimitedOrQuota =>
                    new GuidedCallOutcome(step, GuidedCallState.RateLimited, transport.ErrorCode, RateLimitMessage(transport.RetryAfterSeconds),
                        transport.RetryAfterSeconds, null, result.AuditEntry),
                _ => new GuidedCallOutcome(step, GuidedCallState.Failed, result.ErrorCode, result.ErrorMessage, null, null, result.AuditEntry)
            };
        }
        // Blocked before the transport (consent hash, key removed, cap, receipt): no request was sent.
        var blocked = result.ErrorCode switch
        {
            GuidedRefusalCodes.GuidedLocked => GuidedCallState.Locked,
            "ASSISTANT-NO-KEY" => GuidedCallState.NoKey,
            "ASSISTANT-DAILY-CAP" => GuidedCallState.DailyCap,
            _ => GuidedCallState.Blocked
        };
        return new GuidedCallOutcome(step, blocked, result.ErrorCode, result.ErrorMessage, null, null, result.AuditEntry);
    }

    /// <summary>The rate-limit copy: the provider's wait when it sent one.</summary>
    public static string RateLimitMessage(int? retryAfterSeconds) => retryAfterSeconds is { } seconds
        ? $"The provider is limiting requests. Nothing changed. Retry in {seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} s."
        : "The provider is limiting requests. Nothing changed. Retry in a minute.";

    private void Record(GuidedCallOutcome outcome, double durationMs, int operations) =>
        ActionRecorded?.Invoke(new GuidedActionTelemetry(outcome.Step.ToString(), outcome.State.ToString(), outcome.Code, durationMs, operations));
}
