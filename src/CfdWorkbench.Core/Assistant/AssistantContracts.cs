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
    WingStrategy,
    WingCouncilReview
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
    OpenAiCompatible,
    GoogleGemini,
    XaiGrok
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

public sealed record ProviderProfile(
    AssistantProviderKind ProviderKind, bool Enabled, string EndpointUrl, string FrontierModelId,
    string? OptionalFastModelId = null, int DailyRequestCap = AssistantSettings.DefaultDailyRequestCap,
    int PerRequestMaxTokens = AssistantSettings.DefaultPerRequestMaxTokens,
    int TimeoutSeconds = AssistantSettings.DefaultTimeoutSeconds);

/// <summary>Secret-free profile set. Legacy init accessors replace only the selected profile.</summary>
public sealed record AssistantSettings(
    string Format, int Version, IReadOnlyList<ProviderProfile> Providers, AssistantProviderKind? ActiveProvider,
    IReadOnlyList<AssistantProviderKind> CouncilRoster, AssistantProviderKind? CoordinatorProvider,
    IReadOnlyList<AssistantModelEvalReceipt> EvalReceipts, bool ShowContextualTooltips = true)
{
    public AssistantSettings(string Format, int Version, AssistantProviderKind ProviderKind,
        string EndpointUrl, string ModelId, int PerRequestMaxTokens, int DailyRequestCap, int TimeoutSeconds,
        IReadOnlyList<AssistantModelEvalReceipt> EvalReceipts, string? OptionalFastModelId = null,
        bool ShowContextualTooltips = true)
        : this(Format, Version, [new(ProviderKind, true, EndpointUrl, ModelId, OptionalFastModelId,
            DailyRequestCap, PerRequestMaxTokens, TimeoutSeconds)], ProviderKind, [], null, EvalReceipts, ShowContextualTooltips) { }

    public const string FormatId = "cfdw-assistant";
    public const int CurrentVersion = 2;
    public const string DefaultGeminiEndpoint = "https://generativelanguage.googleapis.com";
    public const string DefaultXaiEndpoint = "https://api.x.ai";
    public const string FutureVersionCode = "ASSISTANT-SETTINGS-FUTURE-VERSION";
    public const string UnknownProviderCode = "ASSISTANT-PROVIDER-UNKNOWN";
    public int LoadedSchemaVersion { get; init; } = Version;
    public bool FutureVersionReadOnly => LoadedSchemaVersion > CurrentVersion;
    public bool HasActiveProfile => Providers.Any(p => p.ProviderKind == ActiveProvider && p.Enabled);
    private ProviderProfile Selected => Providers.FirstOrDefault(p => p.ProviderKind == ActiveProvider)
        ?? new(ProviderKind, false, "", "");

    private IReadOnlyList<ProviderProfile> Replace(ProviderProfile profile) =>
        Providers.Select(p => p.ProviderKind == ActiveProvider ? profile : p).ToArray();

    public AssistantProviderKind ProviderKind
    {
        get => ActiveProvider ?? AssistantProviderKind.Anthropic;
        init
        {
            if (!Providers.Any(p => p.ProviderKind == value))
                Providers = HasActiveProfile ? Replace(Selected with { ProviderKind = value })
                    : [.. Providers, new(value, true, "", "")];
            ActiveProvider = value;
        }
    }
    public string EndpointUrl { get => Selected.EndpointUrl; init => Providers = Replace(Selected with { EndpointUrl = value }); }
    public string ModelId { get => Selected.FrontierModelId; init => Providers = Replace(Selected with { FrontierModelId = value }); }
    public string? OptionalFastModelId { get => Selected.OptionalFastModelId; init => Providers = Replace(Selected with { OptionalFastModelId = value }); }
    public int DailyRequestCap { get => Selected.DailyRequestCap; init => Providers = Replace(Selected with { DailyRequestCap = value }); }
    public int PerRequestMaxTokens { get => Selected.PerRequestMaxTokens; init => Providers = Replace(Selected with { PerRequestMaxTokens = value }); }
    public int TimeoutSeconds { get => Selected.TimeoutSeconds; init => Providers = Replace(Selected with { TimeoutSeconds = value }); }
    public const int MinPerRequestMaxTokens = 128;
    public const int MaxPerRequestMaxTokens = 32_768;
    // Measured live frontier reasoning + output usage reached 7,550 tokens on grok-4.7 c11 (7,108 reasoning + 442 output; 2x headroom = 16,384).
    public const int DefaultPerRequestMaxTokens = 16_384;
    /// <summary>One length for both: a shorter key is not stored, and each stored key is taken out of every record.</summary>
    public const int MinKeyLength = 8;
    public const int MinDailyRequestCap = 1;
    public const int MaxDailyRequestCap = 500;
    public const int DefaultDailyRequestCap = 50;
    /// <summary>Zero disables the per-request wall-clock cutoff while the socket/SSE stream remains alive (user cancels manually).</summary>
    public const int NoTimeoutSeconds = 0;
    public const int MinTimeoutSeconds = 5;
    public const int MaxTimeoutSeconds = 360;
    // Measured live frontier reasoning call on grok-4.7 c11 took 124.9 s (2x headroom = 250 s).
    public const int DefaultTimeoutSeconds = 250;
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
    string? ErrorCode,
    int? UsageThoughtsTokens = null)
{
    /// <summary>The most that this request can cost, written before it goes out. Null for a request outside a council.</summary>
    public decimal? ReservedDollars { get; init; }
    /// <summary>The cost with which the reservation ended; null when it is not known, so the reservation stands.</summary>
    public decimal? SettledDollars { get; init; }
    /// <summary>That cost holds a bound in place of the input count: it is "at most" that sum.</summary>
    public bool SettledIsAtMost { get; init; }
    /// <summary>The run whose allowance this request is part of.</summary>
    public string? CouncilRun { get; init; }
}

/// <summary>The amount that one run holds for itself until it is disposed; null dollars: it has no limit.</summary>
public sealed class CouncilAllowance(decimal? dollars, IDisposable? held = null) : IDisposable
{
    public decimal? Dollars { get; } = dollars;
    public void Dispose() => held?.Dispose();
}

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

/// <summary>Every row for a sum of money, or why there is no such sum. No rows is an empty list, and never the answer to a fault.</summary>
/// <param name="SetAside">Where a half-written last line was put; only the first reading after that says it.</param>
public sealed record AssistantLedgerRows(IReadOnlyList<AssistantAuditEntry> Rows, ContractError? Problem = null, string? SetAside = null)
{
    public IReadOnlyList<AssistantAuditEntry> OrRefuse() => Problem == null ? Rows : throw Problem;
}

public interface IAssistantSettingsStore
{
    Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default);
    Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default);
    Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default);
    // Adapter for in-memory harness stores, whose rows can always be read.
    async Task<AssistantLedgerRows> ReadLedgerRowsAsync(CancellationToken ct = default) =>
        new(await ReadAuditEntriesAsync(int.MaxValue, ct).ConfigureAwait(false));
    Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default);
    Task<int> CountDailyRequestsUtcAsync(AssistantProviderKind provider, DateOnly utcDate, CancellationToken ct = default)
        => CountDailyRequestsUtcAsync(utcDate, ct);

    /// <summary>Takes the allowance of one run: its own stop, or what earlier and running councils leave of a total for all runs, whichever is less.</summary>
    // Adapter for in-memory harness stores, which hold one run at a time. The durable implementation decides under the lock of the store.
    async Task<CouncilAllowance> TakeAllowanceAsync(string run, decimal? stop, decimal? total, CancellationToken ct = default) =>
        new(total == null ? stop : CouncilLedger.Lesser(stop,
            total - CouncilLedger.Of((await ReadLedgerRowsAsync(ct).ConfigureAwait(false)).OrRefuse()).Total));

    // Adapter for in-memory harness stores. The durable implementation locks, checks and flushes before dispatch.
    async Task<bool> ReserveRequestCreditAsync(AssistantAuditEntry attempt, int cap, CancellationToken ct = default)
        => await CountDailyRequestsUtcAsync(attempt.ProviderKind, DateOnly.FromDateTime(attempt.TimestampUtc.UtcDateTime), ct)
            .ConfigureAwait(false) < cap;
}

public enum LlmStreamPhase
{
    Connecting,
    Connected,
    Thinking,
    ReceivingJson,
    Completed
}

public sealed record LlmStreamProgress(
    AssistantProviderKind ProviderKind,
    string ModelId,
    LlmStreamPhase Phase,
    long ElapsedMs,
    int EventsReceived,
    int ReasoningChars,
    int OutputChars,
    int? UsageInputTokens = null,
    int? UsageOutputTokens = null,
    int? UsageThoughtsTokens = null);
