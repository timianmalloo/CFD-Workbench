using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;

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

    private readonly AssistantService assistant = assistant ?? throw new ArgumentNullException(nameof(assistant));
    private readonly GuidedPhysicsProbe? probe = physics;

    /// <summary>Raised once per guided call or local step (zero PII).</summary>
#pragma warning disable CS0067 // red stub: raised by the implementation
    public event Action<GuidedActionTelemetry>? ActionRecorded;
#pragma warning restore CS0067

    public static GuidedRequest CadEdit(string prompt, string currentAcceptedId, IReadOnlySet<string>? admittedMySectionIds = null) =>
        throw new NotImplementedException();

    public static GuidedRequest Ask(string question, string liveAnalysisContext, IReadOnlySet<string>? knowledgeIds = null) =>
        throw new NotImplementedException();

    public static GuidedRequest Explain(string prompt, IReadOnlySet<string> runIds, string liveAnalysisContext, IReadOnlySet<string>? knowledgeIds = null) =>
        throw new NotImplementedException();

    public static GuidedRequest Goal(string prompt) => throw new NotImplementedException();

    public static GuidedRequest Candidate(string prompt) => throw new NotImplementedException();

    public static GuidedRequest OptimizeSeed(string prompt) => throw new NotImplementedException();

    public Task<AssistantReceiptKind> ReceiptKindAsync(CancellationToken ct = default) => throw new NotImplementedException();

    public Task<GuidedPrepared> PrepareAsync(GuidedRequest request, RedactionContext? redaction = null, CancellationToken ct = default) =>
        throw new NotImplementedException();

    public Task<GuidedCallOutcome> SendAsync(GuidedPrepared prepared, string consentedPayloadSha256, CancellationToken ct = default) =>
        throw new NotImplementedException();

    public Task<GuidedCadEdit> SendCadEditAsync(GuidedPrepared prepared, string consentedPayloadSha256, byte[] acceptedBytes,
        string currentAcceptedId, CancellationToken ct = default) => throw new NotImplementedException();

    public CadEditPreview Preview(byte[] acceptedBytes, string currentAcceptedId, GeometryEditDraftSpec draft) =>
        throw new NotImplementedException();

    public GuidedReanalysis Reanalyze(byte[] committedBytes, string acceptedId, string? runKey) => throw new NotImplementedException();
}
