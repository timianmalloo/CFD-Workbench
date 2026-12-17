namespace CfdWorkbench.Core.Assistant;

public enum AssistantArea
{
    Setup,
    Cad,
    Analysis,
    Experiment,
    Run,
    SolverSetup,
    Results,
    Export,
    Notebook
}

public enum AssistantProposalKind
{
    None,
    SetupSeed,
    GeometryEdit,
    AnalysisExplanation,
    ExperimentConfig,
    EnvironmentStep,
    RunFailureExplanation,
    CaseDiff,
    ResultsExplanation,
    RequirementDecomp,
    CandidateIntentDelta,
    ContextualQa,
    WingStrategy
}

/// <summary>
/// The closed union of typed geometry edits (COMMIT-04: no coordinates from a model). The FoilDSL 4.3 tip is rounded with the corner
/// verbs; the 4.2 tip verbs (<c>SetTipTangent</c>, <c>SetTipRadius</c>) are not members and a reply carrying one is refused with
/// <see cref="GuidedRefusalCodes.LegacyTipOp"/> (Ruling 311 Q2).
/// </summary>
public enum GeometryEditOpKind
{
    ChannelDelta,
    AddStation,
    RemoveStation,
    AssignProfile,
    LockChange,
    /// <summary>One tip corner's radius (<see cref="GeometryEditOp.Rail"/>, <see cref="GeometryEditOp.RadiusMm"/>); 0 is sharp.</summary>
    SetTipCornerRadius,
    /// <summary>The tip corner shape (<see cref="GeometryEditOp.CornerShape"/>: <c>sharp</c>, <c>radius</c> or <c>round</c>).</summary>
    SetTipCornerShape,
    /// <summary>The 3D tip closure (<see cref="GeometryEditOp.TipMode"/>: <c>open</c> or <c>rounded</c>, optional cap ratio).</summary>
    SetTipCap,
    /// <summary>Aspect ratio, span or area with an explicit hold policy (<see cref="GeometryEditOp.Dimension"/>).</summary>
    SetDrivingDimension,
    /// <summary>A catalog section over an eta range (<see cref="GeometryEditOp.ProfileId"/>, <see cref="GeometryEditOp.EtaStart"/>..<see cref="GeometryEditOp.EtaEnd"/>).</summary>
    TuneSectionProfile,
    /// <summary>A rail's sweep and straightness (<see cref="GeometryEditOp.Rail"/>, <see cref="GeometryEditOp.SweepDeltaDeg"/>).</summary>
    AdjustRailSweep,
    /// <summary>Root chord or flat tip chord (<see cref="GeometryEditOp.ChordKind"/>: <c>root-chord</c> or <c>tip-chord</c>, <see cref="GeometryEditOp.TargetValue"/> in metres).</summary>
    SetChordDimension
}

/// <summary>One typed geometry edit. Each kind reads only its own fields; the rest stay null. Lengths are in the unit the field
/// names (mm), angles in degrees.</summary>
public sealed record GeometryEditOp(
    GeometryEditOpKind Kind,
    string? Channel,
    double? Eta,
    double? DeltaValue,
    string? Unit,
    string? ProfileId,
    int? VertexIndex,
    bool? Locked,
    string? LockSource,
    string? Rail = null,
    double? RadiusMm = null,
    string? CornerShape = null,
    string? TipMode = null,
    double? CapRatio = null,
    DrivingDimension? Dimension = null,
    double? TargetValue = null,
    ArHoldPolicy? HoldPolicy = null,
    double? EtaStart = null,
    double? EtaEnd = null,
    bool? HoldSpanAndAr = null,
    double? SweepDeltaDeg = null,
    double? StraightenFactor = null,
    string? ChordKind = null);

public sealed record GeometryEditDraftSpec(
    string ProposalId,
    string BaseAcceptedId,
    IReadOnlyList<GeometryEditOp> Operations,
    IReadOnlyList<AssistantFieldProvenance> Provenance,
    bool BaseDriftDetected,
    bool AcceptAllowed,
    string? DriftReason);

public enum AssistantProviderKind
{
    Anthropic,
    OpenAiCompatible
}

public enum ProvenanceTag
{
    Stated,
    Inferred,
    Defaulted
}

public enum ProposalDisposition
{
    Pending,
    Accepted,
    Discarded,
    Refused,
    Withheld
}

public sealed record AssistantFieldProvenance(
    string FieldName,
    ProvenanceTag Tag,
    string ValueDisplay,
    string Reason);

/// <summary>
/// Closed-DTO installation-local settings (cfdw-assistant v1).
/// INVARIANT: Contains ZERO API key, secret, or token property.
/// </summary>
public sealed record AssistantSettings(
    string Format,
    int Version,
    AssistantProviderKind ProviderKind,
    string EndpointUrl,
    string ModelId,
    int PerRequestMaxTokens,
    int DailyRequestCap,
    int TimeoutSeconds,
    IReadOnlyList<AssistantModelEvalReceipt> EvalReceipts,
    string? OptionalFastModelId = null,
    bool ShowContextualTooltips = true)
{
    public const string FormatId = "cfdw-assistant";
    public const int CurrentVersion = 1;
    public const int MinPerRequestMaxTokens = 128;
    public const int MaxPerRequestMaxTokens = 16_384;
    // A validated live RequirementDecomp reply measured 2,543 output tokens (docs/proof/assistant-live-eval); 2,048 cut it off.
    public const int DefaultPerRequestMaxTokens = 8_192;
    public const int MinDailyRequestCap = 1;
    public const int MaxDailyRequestCap = 500;
    public const int DefaultDailyRequestCap = 50;
    public const int MinTimeoutSeconds = 5;
    public const int MaxTimeoutSeconds = 120;
    // The default model's slowest measured call, the claude-fable-5-2 decomp brief, took 40.7 s (docs/proof/assistant-live-eval).
    public const int DefaultTimeoutSeconds = 90;
    public const string DefaultAnthropicEndpoint = "https://api.anthropic.com";
    public const string DefaultOpenAiEndpoint = "https://api.openai.com";
    // Operator decision 2026-11-30, live-confirmed (docs/proof/assistant-live-eval runs 6-7). claude-sonnet-4-5 returned HTTP 404.
    public const string DefaultModelId = "claude-fable-5-2";

    public static AssistantSettings CreateDefault() => new(
        Format: FormatId,
        Version: CurrentVersion,
        ProviderKind: AssistantProviderKind.Anthropic,
        EndpointUrl: DefaultAnthropicEndpoint,
        ModelId: DefaultModelId,
        PerRequestMaxTokens: DefaultPerRequestMaxTokens,
        DailyRequestCap: DefaultDailyRequestCap,
        TimeoutSeconds: DefaultTimeoutSeconds,
        EvalReceipts: []);
}

public sealed record AssistantEvalItemResult(
    string ItemId,
    string Title,
    int PassedCases,
    int TotalCases,
    double PassRate,
    double Threshold,
    bool Reserved,
    bool MetThreshold);

/// <summary>
/// How an eval run obtained its replies. <c>Offline</c> scores the suite's own fixtures (a validator self-test); only a
/// <c>Live</c> run asks the model and can enable proposals (EVAL-GATE-SCORES-OWN-FIXTURES).
/// </summary>
public enum AssistantEvalMode
{
    Offline,
    Live
}

/// <summary>
/// Per-case outcome classification inside an evaluation receipt (docs/design/byok-assistants.md §7).
/// Separates transport/infrastructure errors (HTTP 404, timeout, auth, truncation, refusal) from model/validator failures.
/// </summary>
public enum AssistantEvalCaseOutcomeKind
{
    Passed,
    ModelFailure,
    TransportError
}

/// <summary>
/// Diagnostic outcome for one evaluation case inside <see cref="AssistantModelEvalReceipt.CaseResults"/>, covered by
/// the receipt's SHA-256 <c>ContentHash</c>. Contains zero secrets or raw user paths.
/// </summary>
public sealed record AssistantEvalCaseResult(
    string CaseId,
    string ItemId,
    bool SentToModel,
    AssistantEvalCaseOutcomeKind OutcomeKind,
    bool Passed,
    string? ErrorCode,
    string Reason,
    long? DurationMs = null);

/// <summary>An eval receipt. <c>Mode</c> defaults to Offline so a receipt written before modes existed never enables proposals.</summary>
public sealed record AssistantModelEvalReceipt(
    string ReceiptId,
    AssistantProviderKind ProviderKind,
    string EndpointOrigin,
    string ModelId,
    string EvalThresholdsVersion,
    DateTimeOffset EvaluatedAtUtc,
    bool AllActiveItemsMetThreshold,
    IReadOnlyList<AssistantEvalItemResult> Items,
    string ContentHash,
    AssistantEvalMode Mode = AssistantEvalMode.Offline,
    IReadOnlyList<AssistantEvalCaseResult>? CaseResults = null);

public sealed record AssistantAuditEntry(
    string RequestId,
    DateTimeOffset TimestampUtc,
    AssistantArea Area,
    AssistantProposalKind ProposalKind,
    AssistantProviderKind ProviderKind,
    string EndpointOrigin,
    string ModelId,
    string PayloadSha256,
    int PromptUtf8Bytes,
    string ConsentAction,
    string Verdict,
    int? UsageInputTokens,
    int? UsageOutputTokens,
    long? DurationMs,
    string? ErrorCode);

public sealed record CredentialStoreResult(
    bool Succeeded,
    string? Secret,
    string? ErrorCode,
    string? Message);

public interface ICredentialStore
{
    bool IsSupported { get; }
    bool HasKey(AssistantProviderKind providerKind);
    CredentialStoreResult ReadKey(AssistantProviderKind providerKind);
    CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey);
    CredentialStoreResult DeleteKey(AssistantProviderKind providerKind);
}

public sealed record AssistantSettingsLoadResult(
    AssistantSettings Settings,
    string Outcome,
    IReadOnlyList<string> Codes,
    bool NeverWrite,
    bool SessionOnly);

public sealed record AssistantSettingsSaveResult(
    bool Succeeded,
    string Outcome,
    string? Code,
    string? Message);

public interface IAssistantSettingsStore
{
    Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default);
    Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default);
    Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default);
    Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default);
}
