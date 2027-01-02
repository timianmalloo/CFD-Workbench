using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.Assistant;

public enum AssistantGateBlockKind
{
    None,
    ExportUnsupported,
    NoApiKey,
    UnevaluatedModel,
    DailyCapReached,
    InvalidEndpoint,
    SettingsError
}

public sealed record AssistantTelemetryEvent(
    string EventName,
    string RequestId,
    AssistantArea Area,
    AssistantProposalKind ProposalKind,
    AssistantProviderKind ProviderKind,
    string ModelId,
    int? UsageInputTokens,
    int? UsageOutputTokens,
    long? DurationMs,
    string Verdict,
    string? ErrorCode);

public sealed record AssistantPreviewRequest(
    AssistantArea Area,
    AssistantProposalKind ProposalKind,
    string SystemPrompt,
    string UserPrompt,
    IReadOnlyList<UntrustedExcerpt>? Excerpts = null,
    string? KnowledgeQuery = null,
    string? ModelIdOverride = null,
    AssistantValidationInput? ValidationContext = null,
    AssistantFeatureSet Features = AssistantFeatureSet.Proposals,
    CouncilSeatSpec? CouncilSeat = null)
{
    internal string? SourceChallenge { get; init; }
}

public sealed record PreparedAssistantCall(
    string RequestId,
    AssistantArea Area,
    AssistantProposalKind ProposalKind,
    AssistantSettings SettingsSnapshot,
    string EndpointOrigin,
    RedactedPromptPayload Payload,
    IReadOnlyList<string> KnowledgeIds,
    bool KnowledgeAvailable,
    string? KnowledgeUnavailableReason,
    string? EffectiveModelId = null,
    AssistantFeatureSet Features = AssistantFeatureSet.Proposals,
    FrontierModelId? Frontier = null,
    CouncilSeatSpec? CouncilSeat = null)
{
    public string ResolvedModelId =>
        string.IsNullOrWhiteSpace(EffectiveModelId) ? SettingsSnapshot.ModelId : EffectiveModelId.Trim();
    internal string? SourceChallenge { get; init; }
    /// <summary>A larger output allowance for the one repeat of a cut council reply; null keeps the consented one.</summary>
    internal int? MoreRoom { get; init; }
    /// <summary>The most that this request can cost; it goes into the audit row that is on disk before the request leaves.</summary>
    internal decimal? ReservedDollars { get; init; }
    internal string? CouncilRun { get; init; }

    /// <summary>The quotations of the person that the request does not hold. The consent names them.</summary>
    public IReadOnlyList<string> LeftOut { get; init; } = [];
}

public sealed record AssistantPreviewResult(
    bool Allowed,
    AssistantGateBlockKind BlockKind,
    string? BlockCode,
    string? Message,
    PreparedAssistantCall? Prepared,
    ModelEligibilityStatus? Eligibility,
    int DailyUsedUtc,
    int DailyCap);

public sealed record AssistantExecutionResult(
    bool Succeeded,
    AssistantResponseValidation? Validation,
    LlmTransportResponse? Transport,
    AssistantAuditEntry AuditEntry,
    string? ErrorCode,
    string? ErrorMessage,
    string? FallbackText)
{
    internal CouncilSourceReply? SourceReply { get; init; }
    /// <summary>What the request cost, as its row on the disk says it; null when nobody knows, or when that row could not be written.</summary>
    internal CouncilSettlement? Settlement { get; init; }
    /// <summary>The cost was known, and the disk refused its row: the whole reservation stands, there and here.</summary>
    internal bool CostNotWritten { get; init; }
}

public sealed record AssistantStatusSnapshot(
    bool CredentialStoreSupported,
    bool HasApiKey,
    AssistantSettings Settings,
    string SettingsOutcome,
    IReadOnlyList<string> SettingsCodes,
    bool NeverWrite,
    ModelEligibilityStatus Eligibility,
    int DailyRequestsUsedUtc,
    bool KnowledgeAvailable,
    string? KnowledgeUnavailableReason,
    int KnowledgeEntryCount,
    string KnowledgeSha256,
    string EvalThresholdsVersion);

/// <summary>A scored evaluation that mints no receipt: the pinned-reply replay (H6).</summary>
public sealed record AssistantEvalScore(
    IReadOnlyList<AssistantEvalItemResult> Items,
    IReadOnlyList<AssistantEvalCaseResult> CaseResults,
    bool AllActiveItemsMetThreshold);

/// <summary>The measured cost of one assistant request on a model: mean token usage from the audit log (FR-043 part 1).</summary>
public sealed record AssistantCostPerTask(string ModelId, int MeasuredRequests, double? MeanInputTokens, double? MeanOutputTokens)
{
    public string Describe() => MeasuredRequests == 0 || MeanInputTokens is null || MeanOutputTokens is null
        ? $"Cost per task: not recorded yet for {ModelId}."
        : string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Cost per task: about {MeanInputTokens.Value:0} input and {MeanOutputTokens.Value:0} output tokens per request (mean of {MeasuredRequests} measured requests on {ModelId}).");
}

public sealed record AssistantEvalRunResult(
    AssistantModelEvalReceipt Receipt,
    ModelEligibilityStatus Eligibility,
    AssistantSettingsSaveResult SaveResult,
    bool LiveWire);

/// <summary>Live streaming evaluation telemetry snapshot emitted per sample and per completed item/case (Phase 3, RC-4).</summary>
public sealed record AssistantEvalProgress(
    string ModelId,
    string ItemId,
    string CaseId,
    int CompletedLiveRequests,
    int TotalLiveRequests,
    int CompletedCases,
    int TotalCases,
    int SampleIndex,
    int TotalSamples,
    IReadOnlyList<AssistantEvalItemResult> CompletedItems,
    IReadOnlyList<AssistantEvalCaseResult> CompletedCaseResults,
    long ElapsedMs,
    string? ConsoleLine = null);

public sealed record InFlightPaidCallSnapshot(
    int ActiveCalls,
    bool IsLiveEvaluation,
    IReadOnlyList<(AssistantProviderKind ProviderKind, string ModelId)> ActiveModels,
    decimal InFlightReservedDollars,
    int UnpricedInFlightCalls,
    decimal BurstSettledDollars,
    bool BurstSettledIsAtMost);

/// <summary>
/// Cross-area BYOK assistant orchestrator (docs/design/byok-assistants.md §3.4, C3).
/// Enforces Area 7 Export refusal, live OS key presence (<c>AI-01</c>), <c>AI-06</c> model evaluation gate,
/// UTC daily request cap, byte-exact <see cref="PromptRedactor"/> preview bound by recomputed wire UTF-8
/// SHA-256 (Advisory #3), BM25 <see cref="KnowledgeRetriever"/> grounding, <see cref="ByokLlmTransport"/>,
/// deterministic T0 <see cref="AssistantValidators"/>, local audit append, and <c>assistant.request</c> telemetry.
/// Zero reference to <c>CfdWorkbench.Persistence</c> and zero banned Core edit verbs (<c>ArchitectureTests</c>).
/// </summary>
public sealed class AssistantService
{
    public const string TelemetryEventName = "assistant.request";
    public const string ValidationContextExcerptKind = "validation-context";
    public const string EvalSystemPrompt = "CFD-Workbench assistant evaluation. Reply with a single JSON object using the response contract below.";
    /// <summary>Maximum bounded retries for a transient transport timeout during live evaluation (first-use schema compilation).</summary>
    public const int MaxTransientTimeoutRetries = 1;
    /// <summary>Maximum bounded retries for HTTP 429 rate limits during live evaluation (GO6 termination variant).</summary>
    public const int MaxTransientRateLimitRetries = 2;
    /// <summary>Maximum bounded retries for transient HTTP 408/5xx/529 or socket-reset network errors during live evaluation (GO6).</summary>
    public const int MaxTransientServerOrNetworkRetries = 2;
    /// <summary>Maximum bounded retries for a stochastic thinking-token truncation (`ASSISTANT-RESPONSE-TRUNCATED`), escalating to `MaxPerRequestMaxTokens`.</summary>
    public const int MaxTransientTruncationRetries = 1;
    /// <summary>Default bounded concurrent live evaluation sample requests on remote HTTPS endpoints (`1` on loopback/replay).</summary>
    public const int DefaultLiveEvalConcurrentCases = 8;
    /// <summary>Target upper bound on serialized receipt JSON bytes (`< 65,536 B` `AssistantSettingsStore.MaxSettingsBytes`).</summary>
    public const int MaxRetainedSettingsBytes = 48_000;

    private static readonly System.Text.Json.JsonSerializerOptions IndentedSizeJsonOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    private readonly ICredentialStore credentials;
    private readonly IAssistantSettingsStore settingsStore;
    private readonly ByokLlmTransport transport;
    private readonly KnowledgeRetriever knowledge;
    private readonly Func<DateTimeOffset> clock;
    private readonly SemaphoreSlim evalSaveLock = new(1, 1);
    private readonly object inFlightGate = new();
    private readonly Dictionary<long, ActivePaidCall> inFlightCalls = [];
    private long nextPaidCallId;
    private decimal burstSettledDollars;
    private bool burstSettledIsAtMost;

    private sealed record ActivePaidCall(
        AssistantProviderKind ProviderKind,
        string ModelId,
        bool IsLiveEval,
        decimal? ReservedDollars,
        CancellationTokenSource Cts,
        Task Completion);

    public bool HasActivePaidCalls
    {
        get { lock (inFlightGate) return inFlightCalls.Count > 0; }
    }

    public InFlightPaidCallSnapshot GetInFlightPaidSnapshot()
    {
        lock (inFlightGate)
        {
            if (inFlightCalls.Count == 0)
                return new InFlightPaidCallSnapshot(0, false, [], 0m, 0, 0m, false);
            decimal reserved = 0m;
            int unpriced = 0;
            bool liveEval = false;
            var models = new List<(AssistantProviderKind, string)>(inFlightCalls.Count);
            foreach (var c in inFlightCalls.Values)
            {
                liveEval |= c.IsLiveEval;
                models.Add((c.ProviderKind, c.ModelId));
                if (c.ReservedDollars is { } r) reserved += r;
                else unpriced++;
            }
            return new InFlightPaidCallSnapshot(
                inFlightCalls.Count,
                liveEval,
                models,
                reserved,
                unpriced,
                burstSettledDollars,
                burstSettledIsAtMost);
        }
    }

    public async Task StopActivePaidCallsAsync()
    {
        ActivePaidCall[] active;
        lock (inFlightGate)
            active = [.. inFlightCalls.Values];
        foreach (var call in active)
        {
            try { call.Cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        if (active.Length > 0)
        {
            try { await Task.WhenAll(active.Select(c => c.Completion)).ConfigureAwait(false); }
            catch (Exception) { }
        }
    }

    public void CancelActivePaidCalls()
    {
        ActivePaidCall[] active;
        lock (inFlightGate)
            active = [.. inFlightCalls.Values];
        foreach (var call in active)
        {
            try { call.Cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    public AssistantService(
        ICredentialStore credentials,
        IAssistantSettingsStore settingsStore,
        ByokLlmTransport transport,
        KnowledgeRetriever? knowledge = null,
        Func<DateTimeOffset>? clock = null)
    {
        this.credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
        this.settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
        this.knowledge = knowledge ?? KnowledgeRetriever.LoadEmbedded();
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public event Action<AssistantTelemetryEvent>? TelemetryEmitted;

    private static string? ProviderProblem(AssistantSettingsLoadResult loaded)
    {
        var settings = loaded.Settings;
        if (loaded.NeverWrite) return loaded.Codes.FirstOrDefault() ?? "ASSISTANT-SETTINGS";
        if (!settings.HasActiveProfile) return "ASSISTANT-PROVIDER-DISABLED";
        return settings.ProviderKind switch
        {
            AssistantProviderKind.Anthropic or AssistantProviderKind.OpenAiCompatible or AssistantProviderKind.XaiGrok => null,
            AssistantProviderKind.GoogleGemini => FrontierModelId.ValidGeminiSegment(settings.ModelId)
                ? null : "ASSISTANT-MODEL-ID-INVALID",
            _ => AssistantSettings.UnknownProviderCode
        };
    }

    private static bool IsFoil(AssistantProposalKind kind) =>
        kind is AssistantProposalKind.WingStrategy or AssistantProposalKind.WingCouncilReview;

    private static string? ResolveDispatch(AssistantSettingsLoadResult loaded, AssistantProposalKind kind,
        CouncilSeatSpec? seat, out AssistantSettings settings)
    {
        settings = loaded.Settings;
        if (seat == null) return ProviderProblem(loaded);
        if (!IsFoil(kind)) return "WING-COUNCIL-STAGE";
        if (loaded.NeverWrite) return loaded.Codes.FirstOrDefault() ?? "ASSISTANT-SETTINGS";
        try
        {
            // Match the consent terms including receipt identity and limits. Usage is checked live per request.
            var resolved = CouncilSeatSpec.Resolve(loaded.Settings, seat.ProviderKind, seat.DailyUsedUtc, out settings);
            return resolved == seat ? null : "ASSISTANT-CONSENT-HASH-MISMATCH";
        }
        catch (ContractError e) { return e.Code; }
    }

    public async Task<AssistantStatusSnapshot> GetStatusAsync(CancellationToken ct = default)
    {
        var loaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
        var settings = loaded.Settings;
        bool available = ProviderProblem(loaded) == null;
        bool hasKey = available && credentials.HasKey(settings.ProviderKind);
        var eligibility = AssistantEvalSuite.CheckModelEligibility(settings, settings.EvalReceipts);
        DateOnly todayUtc = DateOnly.FromDateTime(clock().UtcDateTime);
        int dailyUsed = available ? await settingsStore.CountDailyRequestsUtcAsync(settings.ProviderKind, todayUtc, ct).ConfigureAwait(false) : 0;

        return new AssistantStatusSnapshot(
            CredentialStoreSupported: credentials.IsSupported,
            HasApiKey: hasKey,
            Settings: settings,
            SettingsOutcome: loaded.Outcome,
            SettingsCodes: loaded.Codes,
            NeverWrite: loaded.NeverWrite,
            Eligibility: eligibility,
            DailyRequestsUsedUtc: dailyUsed,
            KnowledgeAvailable: knowledge.Available,
            KnowledgeUnavailableReason: knowledge.UnavailableReason,
            KnowledgeEntryCount: knowledge.Entries.Count,
            KnowledgeSha256: knowledge.ActualSha256,
            EvalThresholdsVersion: AssistantEvalSuite.EvalThresholdsVersion);
    }

    public async Task<AssistantPreviewResult> PreparePreviewAsync(
        AssistantPreviewRequest request,
        RedactionContext? redaction = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Area == AssistantArea.Export || request.ProposalKind == AssistantProposalKind.None)
        {
            return new AssistantPreviewResult(
                Allowed: false,
                BlockKind: AssistantGateBlockKind.ExportUnsupported,
                BlockCode: "ASSISTANT-EXPORT-NONE",
                Message: AssistantValidators.ExportNoAssistantMessage,
                Prepared: null,
                Eligibility: null,
                DailyUsedUtc: 0,
                DailyCap: 0);
        }

        var loaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
        var problem = ResolveDispatch(loaded, request.ProposalKind, request.CouncilSeat, out var settings);
        AssistantPreviewResult Block(string code) =>
            new(false, AssistantGateBlockKind.SettingsError, code, "Assistant model unavailable.", null, null, 0,
                request.CouncilSeat?.DailyRequestCap ?? settings.DailyRequestCap);
        if (problem != null) return Block(problem);
        FrontierModelId? frontier = null;
        if (IsFoil(request.ProposalKind))
        {
            if (request.ModelIdOverride != null) return Block(FrontierModelId.Refusal);
            try
            {
                frontier = request.CouncilSeat?.ModelId ??
                    FrontierModelId.Resolve(settings, request.ProposalKind == AssistantProposalKind.WingCouncilReview);
            }
            catch (ContractError e) { return Block(e.Code); }
        }
        string effectiveModelId = frontier?.Value ?? (string.IsNullOrWhiteSpace(request.ModelIdOverride)
            ? settings.ModelId : request.ModelIdOverride.Trim());
        if (settings.ProviderKind == AssistantProviderKind.GoogleGemini &&
            !FrontierModelId.ValidGeminiSegment(request.ModelIdOverride ?? effectiveModelId))
            return Block("ASSISTANT-MODEL-ID-INVALID");
        DateOnly todayUtc = DateOnly.FromDateTime(clock().UtcDateTime);
        int dailyUsed;
        try { dailyUsed = await settingsStore.CountOrRefuseAsync(settings.ProviderKind, todayUtc, ct).ConfigureAwait(false); }
        catch (ContractError e) { return Block(e.Code) with { Message = e.Reason }; }
        var eligibility = AssistantEvalSuite.CheckModelEligibility(settings, settings.EvalReceipts, effectiveModelId);

        var endpointCheck = ByokLlmTransport.ValidateEndpointUri(settings.EndpointUrl);
        if (!endpointCheck.IsValid)
        {
            return new AssistantPreviewResult(
                Allowed: false,
                BlockKind: AssistantGateBlockKind.InvalidEndpoint,
                BlockCode: endpointCheck.ErrorCode,
                Message: endpointCheck.Message,
                Prepared: null,
                Eligibility: eligibility,
                DailyUsedUtc: dailyUsed,
                DailyCap: settings.DailyRequestCap);
        }

        if (!credentials.HasKey(settings.ProviderKind))
        {
            return new AssistantPreviewResult(
                Allowed: false,
                BlockKind: AssistantGateBlockKind.NoApiKey,
                BlockCode: "ASSISTANT-NO-KEY",
                Message: AssistantValidators.FormatNoKeyStatus(request.Area),
                Prepared: null,
                Eligibility: eligibility,
                DailyUsedUtc: dailyUsed,
                DailyCap: settings.DailyRequestCap);
        }

        if (Locked(settings, eligibility, effectiveModelId, request.Features) is { } locked)
        {
            return new AssistantPreviewResult(
                Allowed: false,
                BlockKind: AssistantGateBlockKind.UnevaluatedModel,
                BlockCode: locked.Code,
                Message: locked.Message,
                Prepared: null,
                Eligibility: eligibility,
                DailyUsedUtc: dailyUsed,
                DailyCap: settings.DailyRequestCap);
        }

        if (dailyUsed >= settings.DailyRequestCap)
        {
            return new AssistantPreviewResult(
                Allowed: false,
                BlockKind: AssistantGateBlockKind.DailyCapReached,
                BlockCode: "ASSISTANT-DAILY-CAP",
                Message: Labels.AssistantDailyCapReached(dailyUsed, settings.DailyRequestCap),
                Prepared: null,
                Eligibility: eligibility,
                DailyUsedUtc: dailyUsed,
                DailyCap: settings.DailyRequestCap);
        }

        var effectiveRedaction = BuildEffectiveRedactionContext(settings.ProviderKind, redaction);
        var prepared = BuildOfflinePreview(request, settings, effectiveRedaction) with { Frontier = frontier };

        return new AssistantPreviewResult(
            Allowed: true,
            BlockKind: AssistantGateBlockKind.None,
            BlockCode: null,
            Message: null,
            Prepared: prepared,
            Eligibility: eligibility,
            DailyUsedUtc: dailyUsed,
            DailyCap: settings.DailyRequestCap);
    }

    /// <summary>The excerpts that are not cleaned: the requirement document, whose free text is read without quotations when Workbench writes it, a snippet of the product, a log, and a note that was given to be read. All go out marked as quoted data.</summary>
    internal static readonly string[] NoPersonsWords = ["foilreq", "knowledge-snippet", "solver-log", "project-note"];

    /// <summary>
    /// Builds every request to a provider. A quotation is left out here (<see cref="WingRequestReader.ForCouncil"/>), for every seat
    /// and every model, so that no caller has to. The packet of a council is cleaned when it is built, and its parts are data.
    /// </summary>
    public PreparedAssistantCall BuildOfflinePreview(
        AssistantPreviewRequest request,
        AssistantSettings settings,
        RedactionContext? redaction = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(settings);

        var combinedExcerpts = new List<UntrustedExcerpt>();
        if (request.Excerpts is { Count: > 0 })
            combinedExcerpts.AddRange(request.Excerpts);

        // The model sees what the validator checks: the reply contract (trusted, system) and the facts a reply is checked
        // against (app state, quoted as data). Investigation notebook-schema-refusal, P1/P2.
        bool sourceMode = request.CouncilSeat != null && request.SourceChallenge != null;
        string systemPrompt = !sourceMode && AssistantResponseContracts.TryGet(request.ProposalKind, out var contract)
            ? request.SystemPrompt + "\n\n" + contract!.RenderPromptText()
            : request.SystemPrompt;
        if (!sourceMode && request.ValidationContext is { } validationContext &&
            AssistantResponseContracts.RenderValidationContext(validationContext) is { } renderedContext)
        {
            combinedExcerpts.Add(new UntrustedExcerpt(ValidationContextExcerptKind, ValidationContextExcerptKind, renderedContext));
        }

        var knowledgeIds = new List<string>();
        if (knowledge.Available)
        {
            string query = string.IsNullOrWhiteSpace(request.KnowledgeQuery)
                ? request.UserPrompt
                : request.KnowledgeQuery;
            var hits = knowledge.Search(query, maxResults: 3, preferredArea: request.Area);
            foreach (var hit in hits)
            {
                knowledgeIds.Add(hit.Entry.Id);
                combinedExcerpts.Add(new UntrustedExcerpt(
                    Kind: "knowledge-snippet",
                    Id: hit.Entry.Id,
                    RawText: $"{hit.Entry.Title}: {hit.Entry.Body}"));
            }
        }

        string userPrompt = request.UserPrompt;
        string[] leftOut = [];
        if (request.CouncilSeat is null)
        {
            leftOut = [.. combinedExcerpts.Where(e => !NoPersonsWords.Contains(e.Kind)).Select(e => e.RawText).Prepend(userPrompt).SelectMany(WingRequestReader.QuotationsOf).Distinct()];
            userPrompt = WingRequestReader.ForCouncil(userPrompt);
            combinedExcerpts = [.. combinedExcerpts.Select(e => NoPersonsWords.Contains(e.Kind) ? e : e with { RawText = WingRequestReader.ForCouncil(e.RawText) })];
        }

        var payload = sourceMode ? PromptRedactor.RedactCouncilPayload(
            systemPrompt, userPrompt, combinedExcerpts, redaction ?? RedactionContext.Empty)
            : PromptRedactor.RedactPayload(
            systemPrompt,
            userPrompt,
            combinedExcerpts,
            redaction ?? RedactionContext.Empty);

        string origin = AssistantEvalSuite.CanonicalizeEndpointOrigin(settings.EndpointUrl);
        string effectiveModelId = string.IsNullOrWhiteSpace(request.ModelIdOverride)
            ? settings.ModelId
            : request.ModelIdOverride.Trim();

        return new PreparedAssistantCall(
            RequestId: Guid.NewGuid().ToString("D"),
            Area: request.Area,
            ProposalKind: request.ProposalKind,
            SettingsSnapshot: settings,
            EndpointOrigin: origin,
            Payload: payload,
            KnowledgeIds: knowledgeIds,
            KnowledgeAvailable: knowledge.Available,
            KnowledgeUnavailableReason: knowledge.UnavailableReason,
            EffectiveModelId: effectiveModelId,
            Features: request.Features,
            CouncilSeat: request.CouncilSeat) { SourceChallenge = request.SourceChallenge, LeftOut = leftOut };
    }

    public async Task<AssistantExecutionResult> ExecuteConsentedAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        AssistantValidationInput validationInput,
        CancellationToken ct = default,
        Action<LlmStreamProgress>? onStreamProgress = null)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(validationInput);

        if (!Enum.IsDefined(prepared.SettingsSnapshot.ProviderKind))
            throw new ContractError(AssistantSettings.UnknownProviderCode);
        if (prepared.Area == AssistantArea.Export || prepared.ProposalKind == AssistantProposalKind.None)
        {
            return await RecordBlockedAsync(
                prepared,
                consentAction: "blocked-export",
                errorCode: "ASSISTANT-EXPORT-NONE",
                errorMessage: AssistantValidators.ExportNoAssistantMessage,
                fallbackText: validationInput.FallbackText,
                ct: ct).ConfigureAwait(false);
        }

        // Advisory #3 + C3: ALWAYS recompute SHA-256 directly over the actual wire UTF-8 bytes
        // and bind every native text part to the same preview.
        string expectedCanonical = PromptRedactor.CanonicalPreview(prepared.Payload.SystemPrompt,
            prepared.Payload.UserPrompt, prepared.Payload.QuotedContext);
        string recomputedWireHash = PromptRedactor.ComputeUtf8Sha256Hex(prepared.Payload.CanonicalWirePreview);
        bool hashValid =
            (prepared.Payload.QuotedContext != null) == (prepared.CouncilSeat != null && prepared.SourceChallenge != null) &&
            string.Equals(prepared.Payload.CanonicalWirePreview, expectedCanonical, StringComparison.Ordinal) &&
            string.Equals(recomputedWireHash, consentedPayloadSha256, StringComparison.Ordinal) &&
            string.Equals(prepared.Payload.PayloadSha256, recomputedWireHash, StringComparison.Ordinal);

        if (!hashValid)
        {
            return await RecordBlockedAsync(
                prepared,
                consentAction: "blocked-consent-mismatch",
                errorCode: "ASSISTANT-CONSENT-HASH-MISMATCH",
                errorMessage: "Consented payload hash does not match the exact wire payload. Re-preview before sending.",
                fallbackText: validationInput.FallbackText,
                ct: ct).ConfigureAwait(false);
        }

        var loaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
        string? refusal = ResolveDispatch(loaded, prepared.ProposalKind, prepared.CouncilSeat, out var current);
        string effectiveModelId = prepared.ResolvedModelId;
        if (refusal == null && prepared.CouncilSeat != null && prepared.ProposalKind == AssistantProposalKind.WingStrategy)
        {
            if (string.IsNullOrWhiteSpace(validationInput.PacketBlake3)) refusal = "WING-COUNCIL-STALE-PACKET";
            else if (validationInput.CouncilStage is not ("open" or "collaborate")) refusal = "WING-COUNCIL-STAGE";
        }
        if (refusal == null && (current.ProviderKind != prepared.SettingsSnapshot.ProviderKind ||
            current.EndpointUrl != prepared.SettingsSnapshot.EndpointUrl || current.ModelId != prepared.SettingsSnapshot.ModelId ||
            current.OptionalFastModelId != prepared.SettingsSnapshot.OptionalFastModelId ||
            current.PerRequestMaxTokens != prepared.SettingsSnapshot.PerRequestMaxTokens))
            refusal = "ASSISTANT-CONSENT-HASH-MISMATCH";
        if (refusal == null && (IsFoil(prepared.ProposalKind) || IsFoil(validationInput.ProposalKind)))
        {
            try
            {
                var frontier = prepared.CouncilSeat?.ModelId ??
                    FrontierModelId.Resolve(current, prepared.ProposalKind == AssistantProposalKind.WingCouncilReview);
                if (prepared.ProposalKind != validationInput.ProposalKind || prepared.Frontier != frontier ||
                    effectiveModelId != frontier.Value) refusal = FrontierModelId.Refusal;
            }
            catch (ContractError e) { refusal = e.Code; }
        }
        if (refusal != null)
            return await RecordBlockedAsync(prepared, "blocked-settings", refusal,
                "Assistant settings changed or are unavailable. Preview again.", validationInput.FallbackText, ct).ConfigureAwait(false);
        var keyResult = credentials.ReadKey(current.ProviderKind);
        if (!keyResult.Succeeded || string.IsNullOrWhiteSpace(keyResult.Secret))
        {
            return await RecordBlockedAsync(
                prepared,
                consentAction: "blocked-no-key",
                errorCode: "ASSISTANT-NO-KEY",
                errorMessage: AssistantValidators.FormatNoKeyStatus(prepared.Area),
                fallbackText: validationInput.FallbackText,
                ct: ct).ConfigureAwait(false);
        }

        // AI-06 defense in depth: verify model eligibility for EffectiveModelId on settings snapshot.
        var eligibility = AssistantEvalSuite.CheckModelEligibility(current, current.EvalReceipts, effectiveModelId);
        if (Locked(current, eligibility, effectiveModelId, prepared.Features) is { } locked)
        {
            return await RecordBlockedAsync(
                prepared,
                consentAction: "blocked-unevaluated",
                errorCode: locked.Code,
                errorMessage: locked.Message,
                fallbackText: validationInput.FallbackText,
                ct: ct).ConfigureAwait(false);
        }

        // Bind the durable debit to the exact HTTP entity, after validation and before dispatch.
        Task<bool> Reserve(string hash, int bytes, CancellationToken token)
        {
            var attempt = BuildAuditEntry(prepared, hash, "consented", "reserved", null, null, null, null);
            return settingsStore.ReserveRequestCreditAsync(attempt, current.DailyRequestCap, token);
        }

        bool remoteHttps = !IsLoopbackEndpoint(prepared.SettingsSnapshot.EndpointUrl);
        int effectiveCallTimeout = remoteHttps || prepared.CouncilSeat != null
            ? AssistantSettings.NoTimeoutSeconds
            : prepared.SettingsSnapshot.TimeoutSeconds;

        int allowanceTokens = prepared.MoreRoom ?? prepared.CouncilSeat?.PerRequestMaxTokens ?? prepared.SettingsSnapshot.PerRequestMaxTokens;
        int wireBytes = Encoding.UTF8.GetByteCount(prepared.Payload.CanonicalWirePreview);
        decimal? callReserved = prepared.ReservedDollars ?? CouncilModelTable.HighestRequest(effectiveModelId, wireBytes, allowanceTokens);
        using var callCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var callDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long callId;
        lock (inFlightGate)
        {
            if (inFlightCalls.Count == 0)
            {
                burstSettledDollars = 0m;
                burstSettledIsAtMost = false;
            }
            callId = ++nextPaidCallId;
            inFlightCalls[callId] = new ActivePaidCall(
                prepared.SettingsSnapshot.ProviderKind,
                effectiveModelId,
                IsLiveEval: false,
                ReservedDollars: callReserved,
                Cts: callCts,
                Completion: callDone.Task);
        }

        LlmTransportResponse transportResponse;
        try
        {
            transportResponse = await transport.SendAsync(
                new LlmTransportRequest(
                    ProviderKind: prepared.SettingsSnapshot.ProviderKind,
                    EndpointUrl: prepared.SettingsSnapshot.EndpointUrl,
                    ModelId: effectiveModelId,
                    ApiKey: keyResult.Secret,
                    Payload: prepared.Payload,
                    PerRequestMaxTokens: allowanceTokens,
                    TimeoutSeconds: effectiveCallTimeout,
                    ResponseJsonSchema: prepared.SourceChallenge != null ? CouncilSourceReply.Schema : ResponseSchemaFor(prepared.ProposalKind),
                    OnStreamProgress: onStreamProgress),
                Reserve, callCts.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (inFlightGate)
            {
                inFlightCalls.Remove(callId);
                if (inFlightCalls.Count == 0)
                {
                    burstSettledDollars = 0m;
                    burstSettledIsAtMost = false;
                }
            }
            callDone.TrySetResult();
        }
        if (transportResponse.PayloadSha256 == null)
            return await RecordBlockedAsync(prepared, "blocked-admission", transportResponse.ErrorCode ?? "ASSISTANT-SETTINGS",
                transportResponse.ErrorMessage ?? "Request refused.", validationInput.FallbackText, ct).ConfigureAwait(false);
        string auditHash = remoteHttps ||
            current.ProviderKind is AssistantProviderKind.GoogleGemini or AssistantProviderKind.XaiGrok ||
            current.ProviderKind == AssistantProviderKind.OpenAiCompatible && ByokLlmTransport.UsesOpenAiResponsesApi(current.EndpointUrl) ||
            prepared.CouncilSeat != null ||
            prepared.ProposalKind == AssistantProposalKind.WingCouncilReview
            ? transportResponse.PayloadSha256 : recomputedWireHash;

        // From here on the request is paid for. Its cost and its answer are written down also when the person cancels now.
        var settlement = CouncilSettlement.Of(prepared.ResolvedModelId, transportResponse.Usage, wireBytes, prepared.ReservedDollars);
        if (settlement is not null)
        {
            lock (inFlightGate)
            {
                if (inFlightCalls.Count > 0)
                {
                    burstSettledDollars += settlement.Dollars;
                    burstSettledIsAtMost |= settlement.IsAtMost;
                }
            }
        }
        if (!transportResponse.Succeeded)
        {
            string safeErrorMsg = ByokLlmTransport.ScrubSecrets(transportResponse.ErrorMessage, keyResult.Secret);
            var errEntry = BuildAuditEntry(
                prepared,
                auditHash,
                consentAction: "consented",
                verdict: "error",
                usageIn: transportResponse.UsageInputTokens,
                usageOut: transportResponse.UsageOutputTokens,
                durationMs: transportResponse.DurationMs,
                errorCode: transportResponse.ErrorCode) with
                { UsageThoughtsTokens = transportResponse.UsageThoughtsTokens };
            (errEntry, settlement, bool notWritten) = await WriteOutcomeAsync(errEntry, settlement).ConfigureAwait(false);
            EmitTelemetry(errEntry);

            return new AssistantExecutionResult(
                Succeeded: false,
                Validation: null,
                Transport: transportResponse with { ErrorMessage = safeErrorMsg },
                AuditEntry: errEntry,
                ErrorCode: transportResponse.ErrorCode,
                ErrorMessage: safeErrorMsg,
                FallbackText: validationInput.FallbackText) { Settlement = settlement, CostNotWritten = notWritten };
        }

        // T0 deterministic validation authority — raw LLM text is never trusted directly.
        var effectiveValidationInput = validationInput.KnownKnowledgeIds is null && knowledge.Available
            ? validationInput with { KnownKnowledgeIds = knowledge.KnownIds }
            : validationInput;

        CouncilSourceReply? sourceReply = null;
        AssistantResponseValidation validation;
        if (prepared.CouncilSeat != null && prepared.SourceChallenge is { } challenge)
        {
            sourceReply = CouncilSourceReply.Read(transportResponse.RawText ?? "", effectiveValidationInput, challenge, keyResult.Secret);
            validation = sourceReply == null
                ? new(AssistantVerdict.Refused, ProposalDisposition.Refused, "WING-COUNCIL-INVALID-ANSWER",
                    "The answer did not match this council request.", "", [])
                : new(AssistantVerdict.Shown, ProposalDisposition.Pending, "model-answer", "", sourceReply.Answer, []);
        }
        else validation = AssistantValidators.ValidateResponse(transportResponse.RawText ?? "", effectiveValidationInput);
        string verdictLabel = validation.Verdict switch
        {
            AssistantVerdict.Shown => "shown",
            AssistantVerdict.Withheld => "withheld",
            _ => "refused"
        };

        string? valErrCode = validation.Verdict == AssistantVerdict.Shown ? null : validation.Reason;
        var entry = BuildAuditEntry(
            prepared,
            auditHash,
            consentAction: "consented",
            verdict: verdictLabel,
            usageIn: transportResponse.UsageInputTokens,
            usageOut: transportResponse.UsageOutputTokens,
            durationMs: transportResponse.DurationMs,
            errorCode: valErrCode) with
            { UsageThoughtsTokens = transportResponse.UsageThoughtsTokens };
        (entry, settlement, bool costNotWritten) = await WriteOutcomeAsync(entry, settlement).ConfigureAwait(false);
        EmitTelemetry(entry);

        return new AssistantExecutionResult(
            Succeeded: validation.Verdict == AssistantVerdict.Shown,
            Validation: validation,
            Transport: transportResponse,
            AuditEntry: entry,
            ErrorCode: valErrCode,
            ErrorMessage: validation.Verdict == AssistantVerdict.Shown
                ? null
                : ByokLlmTransport.ScrubSecrets(validation.Message, keyResult.Secret),
            FallbackText: validationInput.FallbackText) { SourceReply = sourceReply, Settlement = settlement, CostNotWritten = costNotWritten };
    }

    /// <summary>The one way to a settlement: its row is on the disk with the counts that prove it. Without that row nothing is settled.</summary>
    private async Task<(AssistantAuditEntry Row, CouncilSettlement? Settlement, bool CostNotWritten)> WriteOutcomeAsync(AssistantAuditEntry row, CouncilSettlement? settlement)
    {
        if (settlement != null)
            row = row with { UsageInputTokens = settlement.Input, SettledDollars = settlement.Dollars, SettledIsAtMost = settlement.IsAtMost };
        bool written = await settingsStore.AppendAuditEntryAsync(row, CancellationToken.None).ConfigureAwait(false);
        return written ? (row, settlement, false) : (row with { SettledDollars = null, SettledIsAtMost = false }, null, settlement != null);
    }

    // The receipt gate per feature set (Ruling 311 Q8): guided requests need a v3 receipt (GuidedReceiptGate); the v2 proposal
    // features keep the eval suite's eligibility. Null when the request may go.
    private static (string Code, string Message)? Locked(AssistantSettings settings, ModelEligibilityStatus eligibility, string modelId,
        AssistantFeatureSet features) => features switch
    {
        AssistantFeatureSet.Guided => GuidedReceiptGate.Unlocks(settings, AssistantFeatureSet.Guided, modelId)
            ? null : (GuidedRefusalCodes.GuidedLocked, GuidedReceiptGate.LockedMessage),
        _ => eligibility.ProposalsEnabled ? null : ("ASSISTANT-UNEVALUATED", eligibility.StatusLabel)
    };

    public async Task<AssistantAuditEntry> RecordDeclinedAsync(
        PreparedAssistantCall prepared,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        string wireHash = PromptRedactor.ComputeUtf8Sha256Hex(prepared.Payload.CanonicalWirePreview);
        var entry = BuildAuditEntry(
            prepared,
            wireHash,
            consentAction: "declined",
            verdict: "declined",
            usageIn: null,
            usageOut: null,
            durationMs: null,
            errorCode: null);

        await settingsStore.AppendAuditEntryAsync(entry, ct).ConfigureAwait(false);
        EmitTelemetry(entry);
        return entry;
    }

    public Task<AssistantEvalRunResult> RunEvaluationAsync(
        bool liveWire = false,
        CancellationToken ct = default) =>
        RunEvaluationAsync(liveWire, targetModelId: null, ct: ct);

    public Task<AssistantEvalRunResult> RunEvaluationAsync(
        bool liveWire,
        string? targetModelId,
        CancellationToken ct = default) =>
        RunEvaluationAsync(liveWire, targetModelId, progress: null, maxConcurrentCases: null, ct: ct);

    public async Task<AssistantEvalRunResult> RunEvaluationAsync(
        bool liveWire,
        string? targetModelId,
        IProgress<AssistantEvalProgress>? progress,
        int? maxConcurrentCases = null,
        CancellationToken ct = default,
        AssistantProviderKind? targetProvider = null)
    {
        var loaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
        var evalSettings = targetProvider is { } tp
            ? loaded.Settings with { ActiveProvider = tp }
            : loaded.Settings;
        if (ProviderProblem(loaded with { Settings = evalSettings }) is { } problem) throw new ContractError(problem);
        CheckEvalModel(evalSettings, targetModelId);
        string effectiveModelId = string.IsNullOrWhiteSpace(targetModelId)
            ? evalSettings.ModelId
            : targetModelId.Trim();

        int concurrency = maxConcurrentCases is { } explicitConcurrency
            ? Math.Clamp(explicitConcurrency, 1, 16)
            : DefaultEvalConcurrency(liveWire, evalSettings.EndpointUrl);

        string? liveApiKey = liveWire ? ReadLiveKey(evalSettings) : null;
        using var evalCallCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var evalCallDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long? evalCallId = null;
        if (liveWire)
        {
            lock (inFlightGate)
            {
                if (inFlightCalls.Count == 0)
                {
                    burstSettledDollars = 0m;
                    burstSettledIsAtMost = false;
                }
                long id = ++nextPaidCallId;
                evalCallId = id;
                inFlightCalls[id] = new ActivePaidCall(
                    evalSettings.ProviderKind,
                    effectiveModelId,
                    IsLiveEval: true,
                    ReservedDollars: CouncilModelTable.HighestRequest(effectiveModelId, 4_000, evalSettings.PerRequestMaxTokens),
                    Cts: evalCallCts,
                    Completion: evalCallDone.Task);
            }
        }

        (IReadOnlyList<AssistantEvalItemResult> itemResults, IReadOnlyList<AssistantEvalCaseResult> caseResults) scored;
        try
        {
            scored = await ScoreSuiteAsync(
                evalSettings, effectiveModelId, liveApiKey, concurrency, progress, liveWire ? evalCallCts.Token : ct).ConfigureAwait(false);
        }
        finally
        {
            if (evalCallId is { } eid)
            {
                lock (inFlightGate)
                {
                    inFlightCalls.Remove(eid);
                    if (inFlightCalls.Count == 0)
                    {
                        burstSettledDollars = 0m;
                        burstSettledIsAtMost = false;
                    }
                }
                evalCallDone.TrySetResult();
            }
        }
        var (itemResults, caseResults) = scored;

        var receipt = AssistantEvalSuite.BuildReceipt(
            providerKind: evalSettings.ProviderKind,
            endpointOrigin: evalSettings.EndpointUrl,
            modelId: effectiveModelId,
            evaluatedAtUtc: clock(),
            items: itemResults,
            mode: liveWire ? AssistantEvalMode.Live : AssistantEvalMode.Offline,
            caseResults: caseResults);

        await evalSaveLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // HOLD-4: reload fresh settings after ScoreSuiteAsync so background eval runs never clobber mid-run settings edits or ActiveProvider.
            var latestLoaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
            if (latestLoaded.NeverWrite) throw new ContractError(latestLoaded.Codes.FirstOrDefault() ?? "ASSISTANT-SETTINGS");
            var latestSettings = latestLoaded.Settings;
            var mergedReceipts = new List<AssistantModelEvalReceipt>(latestSettings.EvalReceipts ?? []) { receipt };
            var prunedReceipts = PruneEvalReceipts(latestSettings, mergedReceipts, receipt);
            var updatedSettings = latestSettings with { EvalReceipts = prunedReceipts };
            var saveResult = await settingsStore.SaveSettingsAsync(updatedSettings, ct).ConfigureAwait(false);
            var viewForElig = targetProvider is { } p
                ? updatedSettings with { ActiveProvider = p }
                : updatedSettings;
            var eligibility = AssistantEvalSuite.CheckModelEligibility(viewForElig, updatedSettings.EvalReceipts, effectiveModelId);
            return new AssistantEvalRunResult(receipt, eligibility, saveResult, liveWire);
        }
        finally
        {
            evalSaveLock.Release();
        }
    }

    /// <summary>
    /// Scores the suite over the wire, exactly as a live run does (same payloads, five samples per case, the same retry), and mints
    /// no receipt and saves nothing. This is the pinned-reply replay (H6): the endpoint is a loopback provider serving committed
    /// replies, so its score certifies the scoring path, never a model.
    /// </summary>
    public async Task<AssistantEvalScore> ScoreEvaluationAsync(
        string? targetModelId = null,
        CancellationToken ct = default)
    {
        var loaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
        if (ProviderProblem(loaded) is { } problem) throw new ContractError(problem);
        var settings = loaded.Settings;
        CheckEvalModel(settings, targetModelId);
        string effectiveModelId = string.IsNullOrWhiteSpace(targetModelId) ? settings.ModelId : targetModelId.Trim();
        var (items, cases) = await ScoreSuiteAsync(
            settings, effectiveModelId, ReadLiveKey(settings), concurrency: 1, progress: null, ct).ConfigureAwait(false);
        return new AssistantEvalScore(items, cases, items.All(i => i.Reserved || i.MetThreshold));
    }

    private static int DefaultEvalConcurrency(bool liveWire, string? endpointUrl)
    {
        if (!liveWire)
            return 1;
        if (Uri.TryCreate((endpointUrl ?? "").Trim(), UriKind.Absolute, out var uri) && uri.IsLoopback)
            return 1;
        return DefaultLiveEvalConcurrentCases;
    }

    /// <summary>
    /// Two-stage receipt retention (`HOLD-4`):
    /// 1. Keeps at most 1 newest receipt per `(ProviderKind, CanonicalOrigin, ModelId, ReceiptKind, Mode)` — NEVER dropping a newer
    ///    failing receipt while retaining an older passing receipt of that tuple (`AI-06` non-resurrection).
    /// 2. Enforces `< 48,000 B` serialized budget by evicting `Offline` receipts first, redundant `V2` receipts superseded by a newer
    ///    passing `V3` receipt second, and oldest inactive `(ProviderKind, CanonicalOrigin, ModelId)` tuples atomically third.
    /// </summary>
    public static IReadOnlyList<AssistantModelEvalReceipt> PruneEvalReceipts(
        AssistantSettings latestSettings,
        IReadOnlyList<AssistantModelEvalReceipt> candidates,
        AssistantModelEvalReceipt? preserveNewestForModel = null)
    {
        ArgumentNullException.ThrowIfNull(latestSettings);
        ArgumentNullException.ThrowIfNull(candidates);

        var deduplicated = candidates
            .Where(r => r is not null)
            .Select((r, idx) => (Receipt: r, Index: idx))
            .GroupBy(x => (
                x.Receipt.ProviderKind,
                Origin: AssistantEvalSuite.CanonicalizeEndpointOrigin(x.Receipt.EndpointOrigin),
                ModelId: (x.Receipt.ModelId ?? "").Trim(),
                Kind: AssistantEvalThresholds.KindOf(x.Receipt.EvalThresholdsVersion),
                x.Receipt.Mode))
            .Select(g => g.OrderBy(x => x.Receipt.EvaluatedAtUtc).ThenBy(x => x.Index).Last())
            .OrderBy(x => x.Receipt.EvaluatedAtUtc)
            .ThenBy(x => x.Index)
            .Select(x => x.Receipt)
            .ToList();

        int EstimateBytes(IReadOnlyList<AssistantModelEvalReceipt> list) =>
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(latestSettings with { EvalReceipts = list }, IndentedSizeJsonOptions).Length + 1_024;

        string? pinnedOrigin = preserveNewestForModel is null
            ? null
            : AssistantEvalSuite.CanonicalizeEndpointOrigin(preserveNewestForModel.EndpointOrigin);
        string? pinnedModel = preserveNewestForModel?.ModelId.Trim();

        bool IsProtectedTuple(AssistantProviderKind provider, string origin, string model)
        {
            if (latestSettings.Providers.Any(p => provider == p.ProviderKind &&
                string.Equals(origin, AssistantEvalSuite.CanonicalizeEndpointOrigin(p.EndpointUrl), StringComparison.OrdinalIgnoreCase) &&
                (model == p.FrontierModelId || model == p.OptionalFastModelId)))
            {
                return true;
            }
            if (preserveNewestForModel is not null &&
                provider == preserveNewestForModel.ProviderKind &&
                string.Equals(origin, pinnedOrigin, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(model, pinnedModel, StringComparison.Ordinal))
            {
                return true;
            }
            return false;
        }

        int protectedTupleCount = deduplicated
            .Select(r => (
                r.ProviderKind,
                Origin: AssistantEvalSuite.CanonicalizeEndpointOrigin(r.EndpointOrigin),
                ModelId: (r.ModelId ?? "").Trim()))
            .Distinct()
            .Count(t => IsProtectedTuple(t.ProviderKind, t.Origin, t.ModelId));
        int targetBudgetBytes = Math.Min(220_000, Math.Max(MaxRetainedSettingsBytes, protectedTupleCount * 24_000));

        while (EstimateBytes(deduplicated) > targetBudgetBytes)
        {
            // Rung 1: evict oldest Offline self-test receipt.
            int offlineIdx = deduplicated.FindIndex(r => r.Mode == AssistantEvalMode.Offline);
            if (offlineIdx >= 0)
            {
                deduplicated.RemoveAt(offlineIdx);
                continue;
            }

            // Rung 2: evict oldest V2 Live receipt whose (Provider, Origin, Model) already has a newer passing V3 Live receipt.
            int redundantV2Idx = deduplicated.FindIndex(r =>
            {
                if (AssistantEvalThresholds.KindOf(r.EvalThresholdsVersion) != AssistantReceiptKind.V2)
                    return false;
                string rOrigin = AssistantEvalSuite.CanonicalizeEndpointOrigin(r.EndpointOrigin);
                return deduplicated.Any(other =>
                    other.Mode == AssistantEvalMode.Live &&
                    other.ProviderKind == r.ProviderKind &&
                    string.Equals(AssistantEvalSuite.CanonicalizeEndpointOrigin(other.EndpointOrigin), rOrigin, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(other.ModelId, r.ModelId, StringComparison.Ordinal) &&
                    AssistantEvalThresholds.KindOf(other.EvalThresholdsVersion) == AssistantReceiptKind.V3 &&
                    other.AllActiveItemsMetThreshold &&
                    other.EvaluatedAtUtc >= r.EvaluatedAtUtc &&
                    other.CaseResults?.Any(c => c.OutcomeKind == AssistantEvalCaseOutcomeKind.TransportError) != true);
            });
            if (redundantV2Idx >= 0)
            {
                deduplicated.RemoveAt(redundantV2Idx);
                continue;
            }

            // Rung 3: evict oldest inactive (Provider, Origin, ModelId) tuple atomically so inactive models reset cleanly to Unevaluated.
            var oldestInactiveTuple = deduplicated
                .GroupBy(r => (
                    r.ProviderKind,
                    Origin: AssistantEvalSuite.CanonicalizeEndpointOrigin(r.EndpointOrigin),
                    ModelId: (r.ModelId ?? "").Trim()))
                .Where(g => !IsProtectedTuple(g.Key.ProviderKind, g.Key.Origin, g.Key.ModelId))
                .OrderBy(g => g.Max(r => r.EvaluatedAtUtc))
                .FirstOrDefault();

            if (oldestInactiveTuple is not null)
            {
                deduplicated.RemoveAll(r =>
                    r.ProviderKind == oldestInactiveTuple.Key.ProviderKind &&
                    string.Equals(AssistantEvalSuite.CanonicalizeEndpointOrigin(r.EndpointOrigin), oldestInactiveTuple.Key.Origin, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((r.ModelId ?? "").Trim(), oldestInactiveTuple.Key.ModelId, StringComparison.Ordinal));
                continue;
            }

            break;
        }

        return deduplicated;
    }

    /// <summary>The measured cost per task on the settings' model: the mean token usage of its audited requests that recorded usage.
    /// With none it says "not recorded", never a modelled number (FR-043 part 1; prices are the provider's, so tokens are shown).</summary>
    public static AssistantCostPerTask CostPerTask(IReadOnlyList<AssistantAuditEntry> entries, AssistantSettings settings)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(settings);
        string origin = AssistantEvalSuite.CanonicalizeEndpointOrigin(settings.EndpointUrl);
        var measured = entries.Where(e =>
                e.ProviderKind == settings.ProviderKind &&
                string.Equals(e.ModelId, settings.ModelId, StringComparison.Ordinal) &&
                string.Equals(AssistantEvalSuite.CanonicalizeEndpointOrigin(e.EndpointOrigin), origin, StringComparison.OrdinalIgnoreCase) &&
                e.UsageInputTokens is not null && e.UsageOutputTokens is not null)
            .ToArray();
        return measured.Length == 0
            ? new AssistantCostPerTask(settings.ModelId, 0, null, null)
            : new AssistantCostPerTask(settings.ModelId, measured.Length,
                measured.Average(e => (double)e.UsageInputTokens!.Value), measured.Average(e => (double)e.UsageOutputTokens!.Value));
    }

    private static void CheckEvalModel(AssistantSettings settings, string? model)
    {
        if (settings.ProviderKind == AssistantProviderKind.GoogleGemini &&
            !FrontierModelId.ValidGeminiSegment(model ?? settings.ModelId))
            throw new ContractError("ASSISTANT-MODEL-ID-INVALID");
    }

    private string ReadLiveKey(AssistantSettings settings)
    {
        var keyRes = credentials.ReadKey(settings.ProviderKind);
        if (!keyRes.Succeeded || string.IsNullOrWhiteSpace(keyRes.Secret))
            throw new InvalidOperationException("Live model evaluation requires a configured API key in the OS credential store.");
        return keyRes.Secret;
    }

    /// <summary>Scores every active item into pre-allocated deterministic indexed arrays (`HOLD-3`). With <paramref name="liveApiKey"/>
    /// each case a correct model passes is sent <see cref="AssistantEvalSuite.SamplesPerCase"/> times and folded by
    /// <see cref="AssistantEvalSuite.ScoreSampledCase"/>; without it every case is scored on its fixture (the offline self-test).</summary>
    private async Task<(List<AssistantEvalItemResult> Items, List<AssistantEvalCaseResult> Cases)> ScoreSuiteAsync(
        AssistantSettings settings,
        string effectiveModelId,
        string? liveApiKey,
        int concurrency,
        IProgress<AssistantEvalProgress>? progress,
        CancellationToken ct)
    {
        bool liveWire = liveApiKey is not null;
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var itemResultsArray = new AssistantEvalItemResult?[suite.Count];
        var casePlan = new List<(int ItemIndex, int FlatCaseIndex, int ItemCaseOffset, int ItemCaseCount, AssistantEvalItemDefinition Item, AssistantEvalCase Case)>();
        var itemStartOffsets = new int[suite.Count];

        int flatIdx = 0;
        for (int i = 0; i < suite.Count; i++)
        {
            var item = suite[i];
            itemStartOffsets[i] = flatIdx;
            if (item.Reserved)
            {
                itemResultsArray[i] = new AssistantEvalItemResult(
                    ItemId: item.ItemId,
                    Title: item.Title,
                    PassedCases: 0,
                    TotalCases: 0,
                    PassRate: 0.0,
                    Threshold: item.Threshold,
                    Reserved: true,
                    MetThreshold: false);
                continue;
            }

            for (int c = 0; c < item.Cases.Count; c++)
            {
                casePlan.Add((i, flatIdx, c, item.Cases.Count, item, item.Cases[c]));
                flatIdx++;
            }
        }

        var caseResultsArray = new AssistantEvalCaseResult?[flatIdx];
        int totalCases = flatIdx;
        int totalLiveRequests = liveWire ? AssistantEvalSuite.LiveRequestCount : 0;
        int completedLiveRequests = 0;
        int completedCases = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var sync = new object();
        var cooldown = new RateLimitCooldownGate();
        LlmTransportResponse? terminalAccountError = null;

        var evalRedaction = new RedactionContext(
            ActiveApiKey: liveApiKey,
            AdditionalSecrets: [],
            DrcAttributions: [],
            KnownUserNames: BuildNonEmptyToken(Environment.UserName),
            KnownHostNames: BuildNonEmptyToken(Environment.MachineName));

        void EmitProgress(string itemId, string caseId, int sampleIndex, int totalSamples, string? consoleLine = null)
        {
            if (progress is null)
                return;
            AssistantEvalItemResult[] snapItems;
            AssistantEvalCaseResult[] snapCases;
            int snapReqs, snapCompletedCases;
            lock (sync)
            {
                snapItems = itemResultsArray.Where(x => x is not null).Select(x => x!).ToArray();
                snapCases = caseResultsArray.Where(x => x is not null).Select(x => x!).ToArray();
                snapReqs = Volatile.Read(ref completedLiveRequests);
                snapCompletedCases = Volatile.Read(ref completedCases);
            }
            progress.Report(new AssistantEvalProgress(
                ModelId: effectiveModelId,
                ItemId: itemId,
                CaseId: caseId,
                CompletedLiveRequests: snapReqs,
                TotalLiveRequests: totalLiveRequests,
                CompletedCases: snapCompletedCases,
                TotalCases: totalCases,
                SampleIndex: sampleIndex,
                TotalSamples: totalSamples,
                CompletedItems: snapItems,
                CompletedCaseResults: snapCases,
                ElapsedMs: sw.ElapsedMilliseconds,
                ConsoleLine: consoleLine));
        }

        SemaphoreSlim? requestGate = concurrency > 1 ? new SemaphoreSlim(concurrency, concurrency) : null;
        try
        {
            async Task RunEntryAsync(
                (int ItemIndex, int FlatCaseIndex, int ItemCaseOffset, int ItemCaseCount, AssistantEvalItemDefinition Item, AssistantEvalCase Case) entry)
            {
                ct.ThrowIfCancellationRequested();
                bool sendLive = liveWire && AssistantEvalSuite.SentToModelWhenLive(entry.Case);
                AssistantEvalCaseResult caseResult;
                if (!sendLive)
                {
                    caseResult = AssistantEvalSuite.ScoreCaseWithResult(entry.Case, entry.Case.ExpectedRawResponse, sentToModel: false, durationMs: null, redaction: evalRedaction);
                }
                else if (Volatile.Read(ref terminalAccountError) is { } abortedByAccountErr)
                {
                    string scrubbedMsg = ByokLlmTransport.ScrubSecrets(abortedByAccountErr.ErrorMessage, liveApiKey);
                    caseResult = AssistantEvalSuite.ScoreTransportFailure(entry.Case, abortedByAccountErr.ErrorCode, scrubbedMsg, 0, evalRedaction);
                    Interlocked.Increment(ref completedLiveRequests);
                    EmitProgress(entry.Item.ItemId, entry.Case.CaseId, 1, AssistantEvalSuite.SamplesPerCase);
                }
                else
                {
                    caseResult = await ScoreSampledLiveCaseAsync(
                        entry.Case,
                        settings,
                        effectiveModelId,
                        liveApiKey!,
                        evalRedaction,
                        cooldown,
                        requestGate,
                        readTerminalAccountError: () => Volatile.Read(ref terminalAccountError),
                        onTerminalAccountError: resp => Interlocked.CompareExchange(ref terminalAccountError, resp, null),
                        sampleCompleted: sampleNumber =>
                        {
                            int done = Interlocked.Increment(ref completedLiveRequests);
                            EmitProgress(
                                entry.Item.ItemId,
                                entry.Case.CaseId,
                                sampleNumber,
                                AssistantEvalSuite.SamplesPerCase,
                                $"{done}/{totalLiveRequests} · {entry.Case.CaseId} sample {sampleNumber}/{AssistantEvalSuite.SamplesPerCase} received");
                        },
                        onStreamActivity: line => EmitProgress(entry.Item.ItemId, entry.Case.CaseId, 0, AssistantEvalSuite.SamplesPerCase, line),
                        ct: ct).ConfigureAwait(false);
                }

                lock (sync)
                {
                    caseResultsArray[entry.FlatCaseIndex] = caseResult;
                    completedCases++;
                    int start = itemStartOffsets[entry.ItemIndex];
                    bool allItemCasesDone = true;
                    int passed = 0;
                    for (int k = 0; k < entry.ItemCaseCount; k++)
                    {
                        if (caseResultsArray[start + k] is not { } doneCase)
                        {
                            allItemCasesDone = false;
                            break;
                        }
                        if (doneCase.Passed)
                            passed++;
                    }

                    if (allItemCasesDone && itemResultsArray[entry.ItemIndex] is null)
                    {
                        int total = entry.ItemCaseCount;
                        double rate = total > 0 ? (double)passed / total : 0.0;
                        bool met = total > 0 && rate + 1e-12 >= entry.Item.Threshold;
                        itemResultsArray[entry.ItemIndex] = new AssistantEvalItemResult(
                            ItemId: entry.Item.ItemId,
                            Title: entry.Item.Title,
                            PassedCases: passed,
                            TotalCases: total,
                            PassRate: rate,
                            Threshold: entry.Item.Threshold,
                            Reserved: false,
                            MetThreshold: met);
                    }
                }

                if (!sendLive)
                    EmitProgress(entry.Item.ItemId, entry.Case.CaseId, 1, 1);
                else
                    EmitProgress(
                        entry.Item.ItemId,
                        entry.Case.CaseId,
                        AssistantEvalSuite.SamplesPerCase,
                        AssistantEvalSuite.SamplesPerCase,
                        $"{entry.Case.CaseId} · {(caseResult.Passed ? "PASS" : "FAIL")}");
            }

            if (requestGate is null)
            {
                foreach (var entry in casePlan)
                    await RunEntryAsync(entry).ConfigureAwait(false);
            }
            else
            {
                await Task.WhenAll(casePlan.Select(RunEntryAsync)).ConfigureAwait(false);
            }
        }
        finally
        {
            requestGate?.Dispose();
        }

        var orderedItems = itemResultsArray.Select(i => i ?? throw new InvalidOperationException("Unscored evaluation item slot.")).ToList();
        var orderedCases = caseResultsArray.Select(c => c ?? throw new InvalidOperationException("Unscored evaluation case slot.")).ToList();
        return (orderedItems, orderedCases);
    }

    private static bool IsLoopbackEndpoint(string? endpointUrl) =>
        Uri.TryCreate((endpointUrl ?? "").Trim(), UriKind.Absolute, out var uri) && uri.IsLoopback;

    private static bool IsRetryableServerOrNetworkFailure(LlmTransportResponse resp) =>
        resp.ErrorKind == AssistantTransportErrorKind.NetworkUnavailable ||
        (resp.ErrorKind == AssistantTransportErrorKind.ProviderError && resp.HttpStatusCode is 408 or >= 500);

    /// <summary>Sends one case <see cref="AssistantEvalSuite.SamplesPerCase"/> times, each its own request. A transport error ends
    /// the sampling (the case fails closed as a transport error; sending more would bill for a verdict already decided).</summary>
    private async Task<AssistantEvalCaseResult> ScoreSampledLiveCaseAsync(
        AssistantEvalCase evalCase,
        AssistantSettings settings,
        string effectiveModelId,
        string liveApiKey,
        RedactionContext evalRedaction,
        RateLimitCooldownGate cooldown,
        SemaphoreSlim? requestGate,
        Func<LlmTransportResponse?> readTerminalAccountError,
        Action<LlmTransportResponse>? onTerminalAccountError,
        Action<int>? sampleCompleted,
        Action<string>? onStreamActivity = null,
        CancellationToken ct = default)
    {
        var prepared = BuildOfflinePreview(
            new AssistantPreviewRequest(
                evalCase.Area,
                evalCase.ProposalKind,
                EvalSystemPrompt,
                evalCase.Prompt,
                ModelIdOverride: effectiveModelId,
                ValidationContext: evalCase.ValidationInput),
            settings,
            evalRedaction);

        bool isLoopback = IsLoopbackEndpoint(settings.EndpointUrl);
        int baseEvalTimeout = isLoopback
            ? settings.TimeoutSeconds
            : AssistantSettings.NoTimeoutSeconds;
        int evalMaxTokens = isLoopback
            ? settings.PerRequestMaxTokens
            : Math.Max(settings.PerRequestMaxTokens, AssistantSettings.DefaultPerRequestMaxTokens);
        string? schema = ResponseSchemaFor(evalCase.ProposalKind);
        long lastStreamEmitTick = 0;

        var sampleSlots = new AssistantEvalCaseResult?[AssistantEvalSuite.SamplesPerCase];
        int completedCount = 0;
        using var caseAbortCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        async Task ExecuteSampleSlotAsync(int sampleIdx)
        {
            if (caseAbortCts.IsCancellationRequested || readTerminalAccountError() is not null)
                return;

            if (requestGate is not null)
            {
                try
                {
                    await requestGate.WaitAsync(caseAbortCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    return;
                }
            }

            try
            {
                if (caseAbortCts.IsCancellationRequested || readTerminalAccountError() is not null)
                    return;

                // Explicit termination variants (GO6):
                // - timeoutRetriesRemaining starts at MaxTransientTimeoutRetries (1) and decrements strictly on timeout.
                // - rateLimitRetriesRemaining starts at MaxTransientRateLimitRetries (2) and decrements strictly on HTTP 429.
                // - serverOrNetRetriesRemaining starts at MaxTransientServerOrNetworkRetries (2) and decrements strictly on 408/5xx/529/socket-reset.
                LlmTransportResponse resp;
                int timeoutRetriesRemaining = MaxTransientTimeoutRetries;
                int rateLimitRetriesRemaining = MaxTransientRateLimitRetries;
                int serverOrNetRetriesRemaining = MaxTransientServerOrNetworkRetries;
                int truncationRetriesRemaining = MaxTransientTruncationRetries;
                int attemptTimeoutSeconds = baseEvalTimeout;
                int attemptMaxTokens = evalMaxTokens;
                bool escalatedTokens = false;
                long totalDurationMs = 0;

                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    if (caseAbortCts.IsCancellationRequested || readTerminalAccountError() is not null)
                        return;

                    try
                    {
                        await cooldown.WaitIfCoolingDownAsync(caseAbortCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        return;
                    }

                    var fresh = credentials.ReadKey(settings.ProviderKind);
                    if (!fresh.Succeeded || !string.Equals((fresh.Secret ?? "").Trim(), liveApiKey.Trim(), StringComparison.Ordinal))
                    {
                        resp = new(false, null, 0, null, AssistantTransportErrorKind.AuthenticationFailed,
                            "ASSISTANT-NO-KEY", "The evaluation key was removed or replaced.");
                        break;
                    }

                    try
                    {
                        resp = await transport.SendAsync(
                            new LlmTransportRequest(
                                ProviderKind: settings.ProviderKind,
                                EndpointUrl: settings.EndpointUrl,
                                ModelId: effectiveModelId,
                                ApiKey: liveApiKey,
                                Payload: prepared.Payload,
                                PerRequestMaxTokens: attemptMaxTokens,
                                TimeoutSeconds: attemptTimeoutSeconds,
                                ResponseJsonSchema: schema,
                                OnStreamProgress: onStreamActivity is null ? null : sp =>
                                {
                                    if (sp.Phase is not (LlmStreamPhase.Thinking or LlmStreamPhase.ReceivingJson))
                                        return;
                                    long now = Environment.TickCount64;
                                    long prev = Volatile.Read(ref lastStreamEmitTick);
                                    if (now - prev < 1200 || Interlocked.CompareExchange(ref lastStreamEmitTick, now, prev) != prev)
                                        return;
                                    string status = sp.Phase == LlmStreamPhase.Thinking
                                        ? $"thinking ({sp.ReasoningChars} chars)"
                                        : $"streaming JSON ({sp.OutputChars} chars)";
                                    onStreamActivity($"{evalCase.CaseId} #{sampleIdx + 1} · {status}");
                                }),
                            caseAbortCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        return;
                    }

                    totalDurationMs += Math.Max(0, resp.DurationMs);

                    if (resp.Succeeded)
                        break;

                    if (escalatedTokens && resp.HttpStatusCode == 400)
                    {
                        escalatedTokens = false;
                        attemptMaxTokens = evalMaxTokens;
                        continue;
                    }

                    if (resp.ErrorKind == AssistantTransportErrorKind.IncompleteResponse &&
                        string.Equals(resp.ErrorCode, "ASSISTANT-RESPONSE-TRUNCATED", StringComparison.Ordinal) &&
                        truncationRetriesRemaining > 0)
                    {
                        truncationRetriesRemaining--;
                        if (!isLoopback && attemptMaxTokens < AssistantSettings.MaxPerRequestMaxTokens)
                        {
                            attemptMaxTokens = AssistantSettings.MaxPerRequestMaxTokens;
                            escalatedTokens = true;
                        }
                        continue;
                    }

                    if (resp.ErrorKind == AssistantTransportErrorKind.Timeout && timeoutRetriesRemaining > 0)
                    {
                        timeoutRetriesRemaining--;
                        if (!isLoopback)
                            attemptTimeoutSeconds = Math.Max(attemptTimeoutSeconds, AssistantSettings.MaxTimeoutSeconds);
                        continue;
                    }

                    if (resp.ErrorKind == AssistantTransportErrorKind.RateLimitedOrQuota && rateLimitRetriesRemaining > 0)
                    {
                        rateLimitRetriesRemaining--;
                        int waitSeconds = Math.Clamp(resp.RetryAfterSeconds ?? 5, 1, 60);
                        cooldown.ExtendCooldown(TimeSpan.FromSeconds(waitSeconds));
                        try
                        {
                            await cooldown.WaitIfCoolingDownAsync(caseAbortCts.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                        {
                            return;
                        }
                        continue;
                    }

                    if (IsRetryableServerOrNetworkFailure(resp) && serverOrNetRetriesRemaining > 0)
                    {
                        int retryAttempt = MaxTransientServerOrNetworkRetries - serverOrNetRetriesRemaining + 1;
                        serverOrNetRetriesRemaining--;
                        int waitSeconds = Math.Clamp(resp.RetryAfterSeconds ?? (retryAttempt == 1 ? 1 : 3), 1, 30);
                        if (resp.HttpStatusCode is 503 or 529)
                            cooldown.ExtendCooldown(TimeSpan.FromSeconds(waitSeconds));
                        try
                        {
                            await Task.Delay(TimeSpan.FromSeconds(waitSeconds), caseAbortCts.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                        {
                            return;
                        }
                        continue;
                    }

                    break;
                }

                if (!resp.Succeeded)
                {
                    if (IsTerminalEvalRunFailure(resp))
                        onTerminalAccountError?.Invoke(resp);
                    string scrubbedMsg = ByokLlmTransport.ScrubSecrets(resp.ErrorMessage, liveApiKey);
                    sampleSlots[sampleIdx] = AssistantEvalSuite.ScoreTransportFailure(evalCase, resp.ErrorCode, scrubbedMsg, totalDurationMs, evalRedaction);
                    int doneErr = Interlocked.Increment(ref completedCount);
                    sampleCompleted?.Invoke(doneErr);
                    try { caseAbortCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                    return;
                }

                sampleSlots[sampleIdx] = AssistantEvalSuite.ScoreCaseWithResult(evalCase, resp.RawText ?? "", sentToModel: true, totalDurationMs, evalRedaction);
                int doneOk = Interlocked.Increment(ref completedCount);
                sampleCompleted?.Invoke(doneOk);
            }
            finally
            {
                requestGate?.Release();
            }
        }

        if (requestGate is null)
        {
            for (int sample = 0; sample < AssistantEvalSuite.SamplesPerCase; sample++)
            {
                await ExecuteSampleSlotAsync(sample).ConfigureAwait(false);
                if (caseAbortCts.IsCancellationRequested || readTerminalAccountError() is not null)
                    break;
            }
        }
        else
        {
            var sampleTasks = new Task[AssistantEvalSuite.SamplesPerCase];
            for (int sample = 0; sample < AssistantEvalSuite.SamplesPerCase; sample++)
                sampleTasks[sample] = ExecuteSampleSlotAsync(sample);
            await Task.WhenAll(sampleTasks).ConfigureAwait(false);
        }

        var collected = sampleSlots.Where(s => s is not null).Select(s => s!).ToList();
        if (collected.Any(s => s.OutcomeKind == AssistantEvalCaseOutcomeKind.TransportError))
            return AssistantEvalSuite.ScoreSampledCase(evalCase, collected);

        if (collected.Count < AssistantEvalSuite.SamplesPerCase && readTerminalAccountError() is { } termErr)
        {
            string scrubbedMsg = ByokLlmTransport.ScrubSecrets(termErr.ErrorMessage, liveApiKey);
            long dur = collected.Sum(s => s.DurationMs ?? 0);
            return AssistantEvalSuite.ScoreTransportFailure(evalCase, termErr.ErrorCode, scrubbedMsg, dur, evalRedaction);
        }

        return AssistantEvalSuite.ScoreSampledCase(evalCase, collected);
    }

    private static bool IsTerminalEvalRunFailure(LlmTransportResponse resp)
    {
        if (resp.ErrorKind is AssistantTransportErrorKind.QuotaExhausted
            or AssistantTransportErrorKind.AuthenticationFailed
            or AssistantTransportErrorKind.InvalidEndpoint
            or AssistantTransportErrorKind.RedirectRefused)
        {
            return true;
        }

        if (resp.HttpStatusCode == 404)
            return true;

        if (resp.HttpStatusCode == 400 && resp.ErrorMessage is { } msg && resp.ErrorKind != AssistantTransportErrorKind.RequestTooLarge &&
            (msg.Contains("model_not_found", StringComparison.OrdinalIgnoreCase) ||
             msg.Contains("does not exist", StringComparison.OrdinalIgnoreCase) ||
             msg.Contains("text.format", StringComparison.OrdinalIgnoreCase) ||
             msg.Contains("response_format", StringComparison.OrdinalIgnoreCase) ||
             msg.Contains("Unsupported parameter", StringComparison.OrdinalIgnoreCase) ||
             msg.Contains("Unrecognized request argument", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }

    private sealed class RateLimitCooldownGate
    {
        private long cooldownUntilUtcTicks;

        public void ExtendCooldown(TimeSpan duration)
        {
            long target = DateTimeOffset.UtcNow.Add(duration).UtcTicks;
            long current;
            while (target > (current = Volatile.Read(ref cooldownUntilUtcTicks)))
                Interlocked.CompareExchange(ref cooldownUntilUtcTicks, target, current);
        }

        public async Task WaitIfCoolingDownAsync(CancellationToken ct)
        {
            while (true)
            {
                long until = Volatile.Read(ref cooldownUntilUtcTicks);
                long now = DateTimeOffset.UtcNow.UtcTicks;
                if (until <= now)
                    return;
                await Task.Delay(TimeSpan.FromTicks(until - now), ct).ConfigureAwait(false);
            }
        }
    }

    private static string? ResponseSchemaFor(AssistantProposalKind kind) =>
        AssistantResponseContracts.TryGet(kind, out var contract) ? contract!.RenderJsonSchema() : null;

    private static IReadOnlyList<string> BuildNonEmptyToken(string? raw) =>
        string.IsNullOrWhiteSpace(raw) || raw.Trim().Length < 2 ? [] : [raw.Trim()];

    /// <summary>What every council text is redacted with, on the card and on the wire: the account, the machine name and the
    /// saved key of every provider, because the words of one seat's request reach the others.</summary>
    internal RedactionContext CouncilRedaction() => BuildEffectiveRedactionContext(AssistantProviderKind.Anthropic,
        RedactionContext.Empty with
        {
            AdditionalSecrets = Enum.GetValues<AssistantProviderKind>().Where(credentials.HasKey).Select(credentials.ReadKey)
                .Where(k => k.Succeeded && !string.IsNullOrWhiteSpace(k.Secret)).Select(k => k.Secret!).ToArray()
        });

    private RedactionContext BuildEffectiveRedactionContext(AssistantProviderKind providerKind, RedactionContext? callerContext)
    {
        var baseCtx = callerContext ?? RedactionContext.Empty;
        string? activeKey = baseCtx.ActiveApiKey;
        if (string.IsNullOrEmpty(activeKey))
        {
            var keyRes = credentials.ReadKey(providerKind);
            if (keyRes.Succeeded && !string.IsNullOrWhiteSpace(keyRes.Secret))
                activeKey = keyRes.Secret;
        }

        var userNames = MergeTokens(baseCtx.KnownUserNames, BuildNonEmptyToken(Environment.UserName));
        var hostNames = MergeTokens(baseCtx.KnownHostNames, BuildNonEmptyToken(Environment.MachineName));
        return new RedactionContext(
            ActiveApiKey: activeKey,
            AdditionalSecrets: baseCtx.AdditionalSecrets ?? [],
            DrcAttributions: baseCtx.DrcAttributions ?? [],
            KnownUserNames: userNames,
            KnownHostNames: hostNames);
    }

    private static IReadOnlyList<string> MergeTokens(IReadOnlyList<string>? primary, IReadOnlyList<string> extra)
    {
        if (primary is not { Count: > 0 }) return extra;
        if (extra.Count == 0) return primary;
        var merged = new List<string>(primary.Count + extra.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string token in primary.Concat(extra))
        {
            if (!string.IsNullOrWhiteSpace(token) && seen.Add(token.Trim()))
                merged.Add(token.Trim());
        }
        return merged;
    }

    private async Task<AssistantExecutionResult> RecordBlockedAsync(
        PreparedAssistantCall prepared,
        string consentAction,
        string errorCode,
        string errorMessage,
        string? fallbackText,
        CancellationToken ct)
    {
        string wireHash = PromptRedactor.ComputeUtf8Sha256Hex(prepared.Payload.CanonicalWirePreview);
        var entry = BuildAuditEntry(
            prepared,
            wireHash,
            consentAction: consentAction,
            verdict: "blocked",
            usageIn: null,
            usageOut: null,
            durationMs: null,
            errorCode: errorCode);

        await settingsStore.AppendAuditEntryAsync(entry, ct).ConfigureAwait(false);
        EmitTelemetry(entry);

        return new AssistantExecutionResult(
            Succeeded: false,
            Validation: null,
            Transport: null,
            AuditEntry: entry,
            ErrorCode: errorCode,
            ErrorMessage: errorMessage,
            FallbackText: fallbackText);
    }

    private AssistantAuditEntry BuildAuditEntry(
        PreparedAssistantCall prepared,
        string wireHash,
        string consentAction,
        string verdict,
        int? usageIn,
        int? usageOut,
        long? durationMs,
        string? errorCode) => new(
            RequestId: prepared.RequestId,
            TimestampUtc: clock().ToUniversalTime(),
            Area: prepared.Area,
            ProposalKind: prepared.ProposalKind,
            ProviderKind: prepared.SettingsSnapshot.ProviderKind,
            EndpointOrigin: prepared.EndpointOrigin,
            ModelId: prepared.ResolvedModelId,
            PayloadSha256: wireHash,
            PromptUtf8Bytes: prepared.Payload.PromptUtf8Bytes,
            ConsentAction: consentAction,
            Verdict: verdict,
            UsageInputTokens: usageIn,
            UsageOutputTokens: usageOut,
            DurationMs: durationMs,
            ErrorCode: errorCode) { ReservedDollars = prepared.ReservedDollars, CouncilRun = prepared.CouncilRun };

    private void EmitTelemetry(AssistantAuditEntry entry)
    {
        TelemetryEmitted?.Invoke(new AssistantTelemetryEvent(
            EventName: TelemetryEventName,
            RequestId: entry.RequestId,
            Area: entry.Area,
            ProposalKind: entry.ProposalKind,
            ProviderKind: entry.ProviderKind,
            ModelId: entry.ModelId,
            UsageInputTokens: entry.UsageInputTokens,
            UsageOutputTokens: entry.UsageOutputTokens,
            DurationMs: entry.DurationMs,
            Verdict: entry.Verdict,
            ErrorCode: entry.ErrorCode));
    }
}
