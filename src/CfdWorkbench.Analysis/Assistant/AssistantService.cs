using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;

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
    AssistantFeatureSet Features = AssistantFeatureSet.Proposals);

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
    AssistantFeatureSet Features = AssistantFeatureSet.Proposals)
{
    public string ResolvedModelId =>
        string.IsNullOrWhiteSpace(EffectiveModelId) ? SettingsSnapshot.ModelId : EffectiveModelId.Trim();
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
    string? FallbackText);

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
    public const string EvalSystemPrompt = "CFD-Workbench assistant evaluation. Answer the request using the response contract below.";
    /// <summary>Maximum bounded retries for a transient transport timeout during live evaluation (first-use schema compilation).</summary>
    public const int MaxTransientTimeoutRetries = 1;

    private readonly ICredentialStore credentials;
    private readonly IAssistantSettingsStore settingsStore;
    private readonly ByokLlmTransport transport;
    private readonly KnowledgeRetriever knowledge;
    private readonly Func<DateTimeOffset> clock;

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

    public async Task<AssistantStatusSnapshot> GetStatusAsync(CancellationToken ct = default)
    {
        var loaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
        var settings = loaded.Settings;
        bool hasKey = credentials.HasKey(settings.ProviderKind);
        var eligibility = AssistantEvalSuite.CheckModelEligibility(settings, settings.EvalReceipts);
        DateOnly todayUtc = DateOnly.FromDateTime(clock().UtcDateTime);
        int dailyUsed = await settingsStore.CountDailyRequestsUtcAsync(todayUtc, ct).ConfigureAwait(false);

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
        var settings = loaded.Settings;
        string effectiveModelId = string.IsNullOrWhiteSpace(request.ModelIdOverride)
            ? settings.ModelId
            : request.ModelIdOverride.Trim();
        DateOnly todayUtc = DateOnly.FromDateTime(clock().UtcDateTime);
        int dailyUsed = await settingsStore.CountDailyRequestsUtcAsync(todayUtc, ct).ConfigureAwait(false);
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
        var prepared = BuildOfflinePreview(request, settings, effectiveRedaction);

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
        string systemPrompt = AssistantResponseContracts.TryGet(request.ProposalKind, out var contract)
            ? request.SystemPrompt + "\n\n" + contract!.RenderPromptText()
            : request.SystemPrompt;
        if (request.ValidationContext is { } validationContext &&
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

        var payload = PromptRedactor.RedactPayload(
            systemPrompt,
            request.UserPrompt,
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
            Features: request.Features);
    }

    public async Task<AssistantExecutionResult> ExecuteConsentedAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        AssistantValidationInput validationInput,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(validationInput);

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
        // and verify CanonicalWirePreview matches SystemPrompt + "\n---\n" + UserPrompt.
        string expectedCanonical = prepared.Payload.SystemPrompt + "\n---\n" + prepared.Payload.UserPrompt;
        string recomputedWireHash = PromptRedactor.ComputeUtf8Sha256Hex(prepared.Payload.CanonicalWirePreview);
        bool hashValid =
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

        // AI-01: Live key re-read immediately prior to transmit so removing the key stops the next call without restart.
        var keyResult = credentials.ReadKey(prepared.SettingsSnapshot.ProviderKind);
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
        string effectiveModelId = prepared.ResolvedModelId;
        var eligibility = AssistantEvalSuite.CheckModelEligibility(prepared.SettingsSnapshot, prepared.SettingsSnapshot.EvalReceipts, effectiveModelId);
        if (Locked(prepared.SettingsSnapshot, eligibility, effectiveModelId, prepared.Features) is { } locked)
        {
            return await RecordBlockedAsync(
                prepared,
                consentAction: "blocked-unevaluated",
                errorCode: locked.Code,
                errorMessage: locked.Message,
                fallbackText: validationInput.FallbackText,
                ct: ct).ConfigureAwait(false);
        }

        // Re-check UTC daily request cap right before transmit.
        DateOnly todayUtc = DateOnly.FromDateTime(clock().UtcDateTime);
        int dailyUsed = await settingsStore.CountDailyRequestsUtcAsync(todayUtc, ct).ConfigureAwait(false);
        if (dailyUsed >= prepared.SettingsSnapshot.DailyRequestCap)
        {
            return await RecordBlockedAsync(
                prepared,
                consentAction: "blocked-cap",
                errorCode: "ASSISTANT-DAILY-CAP",
                errorMessage: Labels.AssistantDailyCapReached(dailyUsed, prepared.SettingsSnapshot.DailyRequestCap),
                fallbackText: validationInput.FallbackText,
                ct: ct).ConfigureAwait(false);
        }

        var transportResponse = await transport.SendAsync(
            new LlmTransportRequest(
                ProviderKind: prepared.SettingsSnapshot.ProviderKind,
                EndpointUrl: prepared.SettingsSnapshot.EndpointUrl,
                ModelId: effectiveModelId,
                ApiKey: keyResult.Secret,
                Payload: prepared.Payload,
                PerRequestMaxTokens: prepared.SettingsSnapshot.PerRequestMaxTokens,
                TimeoutSeconds: prepared.SettingsSnapshot.TimeoutSeconds,
                ResponseJsonSchema: ResponseSchemaFor(prepared.ProposalKind)),
            ct).ConfigureAwait(false);

        if (!transportResponse.Succeeded)
        {
            string safeErrorMsg = ByokLlmTransport.ScrubSecrets(transportResponse.ErrorMessage, keyResult.Secret);
            var errEntry = BuildAuditEntry(
                prepared,
                recomputedWireHash,
                consentAction: "consented",
                verdict: "error",
                usageIn: transportResponse.UsageInputTokens,
                usageOut: transportResponse.UsageOutputTokens,
                durationMs: transportResponse.DurationMs,
                errorCode: transportResponse.ErrorCode);

            await settingsStore.AppendAuditEntryAsync(errEntry, ct).ConfigureAwait(false);
            EmitTelemetry(errEntry);

            return new AssistantExecutionResult(
                Succeeded: false,
                Validation: null,
                Transport: transportResponse with { ErrorMessage = safeErrorMsg },
                AuditEntry: errEntry,
                ErrorCode: transportResponse.ErrorCode,
                ErrorMessage: safeErrorMsg,
                FallbackText: validationInput.FallbackText);
        }

        // T0 deterministic validation authority — raw LLM text is never trusted directly.
        var effectiveValidationInput = validationInput.KnownKnowledgeIds is null && knowledge.Available
            ? validationInput with { KnownKnowledgeIds = knowledge.KnownIds }
            : validationInput;

        var validation = AssistantValidators.ValidateResponse(transportResponse.RawText ?? "", effectiveValidationInput);
        string verdictLabel = validation.Verdict switch
        {
            AssistantVerdict.Shown => "shown",
            AssistantVerdict.Withheld => "withheld",
            _ => "refused"
        };

        string? valErrCode = validation.Verdict == AssistantVerdict.Shown ? null : validation.Reason;
        var entry = BuildAuditEntry(
            prepared,
            recomputedWireHash,
            consentAction: "consented",
            verdict: verdictLabel,
            usageIn: transportResponse.UsageInputTokens,
            usageOut: transportResponse.UsageOutputTokens,
            durationMs: transportResponse.DurationMs,
            errorCode: valErrCode);

        await settingsStore.AppendAuditEntryAsync(entry, ct).ConfigureAwait(false);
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
            FallbackText: validationInput.FallbackText);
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

    public async Task<AssistantEvalRunResult> RunEvaluationAsync(
        bool liveWire,
        string? targetModelId,
        CancellationToken ct = default)
    {
        var loaded = await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false);
        var settings = loaded.Settings;
        string effectiveModelId = string.IsNullOrWhiteSpace(targetModelId)
            ? settings.ModelId
            : targetModelId.Trim();

        string? liveApiKey = liveWire ? ReadLiveKey(settings) : null;
        var (itemResults, caseResults) = await ScoreSuiteAsync(settings, effectiveModelId, liveApiKey, ct).ConfigureAwait(false);

        var receipt = AssistantEvalSuite.BuildReceipt(
            providerKind: settings.ProviderKind,
            endpointOrigin: settings.EndpointUrl,
            modelId: effectiveModelId,
            evaluatedAtUtc: clock(),
            items: itemResults,
            mode: liveWire ? AssistantEvalMode.Live : AssistantEvalMode.Offline,
            caseResults: caseResults);

        var updatedReceipts = new List<AssistantModelEvalReceipt>(settings.EvalReceipts ?? []) { receipt };
        var updatedSettings = settings with { EvalReceipts = updatedReceipts };
        var saveResult = await settingsStore.SaveSettingsAsync(updatedSettings, ct).ConfigureAwait(false);
        var eligibility = AssistantEvalSuite.CheckModelEligibility(updatedSettings, updatedSettings.EvalReceipts, effectiveModelId);

        return new AssistantEvalRunResult(receipt, eligibility, saveResult, liveWire);
    }

    /// <summary>
    /// Scores the suite over the wire, exactly as a live run does (same payloads, five samples per case, the same retry), and mints
    /// no receipt and saves nothing. This is the pinned-reply replay (H6): the endpoint is a loopback provider serving committed
    /// replies, so its score certifies the scoring path, never a model.
    /// </summary>
    public async Task<AssistantEvalScore> ScoreEvaluationAsync(string? targetModelId = null, CancellationToken ct = default)
    {
        var settings = (await settingsStore.LoadSettingsAsync(ct).ConfigureAwait(false)).Settings;
        string effectiveModelId = string.IsNullOrWhiteSpace(targetModelId) ? settings.ModelId : targetModelId.Trim();
        var (items, cases) = await ScoreSuiteAsync(settings, effectiveModelId, ReadLiveKey(settings), ct).ConfigureAwait(false);
        return new AssistantEvalScore(items, cases, items.All(i => i.Reserved || i.MetThreshold));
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

    private string ReadLiveKey(AssistantSettings settings)
    {
        var keyRes = credentials.ReadKey(settings.ProviderKind);
        if (!keyRes.Succeeded || string.IsNullOrWhiteSpace(keyRes.Secret))
            throw new InvalidOperationException("Live model evaluation requires a configured API key in the OS credential store.");
        return keyRes.Secret;
    }

    /// <summary>Scores every active item. With <paramref name="liveApiKey"/> each case a correct model passes is sent
    /// <see cref="AssistantEvalSuite.SamplesPerCase"/> times and folded by <see cref="AssistantEvalSuite.ScoreSampledCase"/>;
    /// without it every case is scored on its fixture (the offline self-test).</summary>
    private async Task<(List<AssistantEvalItemResult> Items, List<AssistantEvalCaseResult> Cases)> ScoreSuiteAsync(
        AssistantSettings settings, string effectiveModelId, string? liveApiKey, CancellationToken ct)
    {
        bool liveWire = liveApiKey is not null;
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var itemResults = new List<AssistantEvalItemResult>(suite.Count);
        var caseResults = new List<AssistantEvalCaseResult>();
        var evalRedaction = new RedactionContext(
            ActiveApiKey: liveApiKey,
            AdditionalSecrets: [],
            DrcAttributions: [],
            KnownUserNames: BuildNonEmptyToken(Environment.UserName),
            KnownHostNames: BuildNonEmptyToken(Environment.MachineName));

        foreach (var item in suite)
        {
            if (item.Reserved)
            {
                itemResults.Add(new AssistantEvalItemResult(
                    ItemId: item.ItemId,
                    Title: item.Title,
                    PassedCases: 0,
                    TotalCases: 0,
                    PassRate: 0.0,
                    Threshold: item.Threshold,
                    Reserved: true,
                    MetThreshold: false));
                continue;
            }

            int passed = 0;
            foreach (var evalCase in item.Cases)
            {
                ct.ThrowIfCancellationRequested();
                // A case a correct model passes goes to the model, through the same payload builder the product uses
                // (contract + validation context). A case only the validator can fail (ExpectShown == false) is the
                // validator self-test and is scored on its fixture in both modes: a good model would answer it
                // correctly and "fail" it. EVAL-GATE-SCORES-OWN-FIXTURES.
                var caseResult = !liveWire || !AssistantEvalSuite.SentToModelWhenLive(evalCase)
                    ? AssistantEvalSuite.ScoreCaseWithResult(evalCase, evalCase.ExpectedRawResponse, sentToModel: false, durationMs: null, redaction: evalRedaction)
                    : await ScoreSampledLiveCaseAsync(evalCase, settings, effectiveModelId, liveApiKey!, evalRedaction, ct).ConfigureAwait(false);
                caseResults.Add(caseResult);
                if (caseResult.Passed)
                    passed++;
            }

            int total = item.Cases.Count;
            double rate = total > 0 ? (double)passed / total : 0.0;
            bool met = total > 0 && rate + 1e-12 >= item.Threshold;

            itemResults.Add(new AssistantEvalItemResult(
                ItemId: item.ItemId,
                Title: item.Title,
                PassedCases: passed,
                TotalCases: total,
                PassRate: rate,
                Threshold: item.Threshold,
                Reserved: false,
                MetThreshold: met));
        }

        return (itemResults, caseResults);
    }

    /// <summary>Sends one case <see cref="AssistantEvalSuite.SamplesPerCase"/> times, each its own request. A transport error ends
    /// the sampling (the case fails closed as a transport error; sending more would bill for a verdict already decided).</summary>
    private async Task<AssistantEvalCaseResult> ScoreSampledLiveCaseAsync(
        AssistantEvalCase evalCase, AssistantSettings settings, string effectiveModelId, string liveApiKey,
        RedactionContext evalRedaction, CancellationToken ct)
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

        var samples = new List<AssistantEvalCaseResult>(AssistantEvalSuite.SamplesPerCase);
        // Termination variant (GO6): one iteration per sample, at most SamplesPerCase, and the loop ends on a transport error.
        for (int sample = 0; sample < AssistantEvalSuite.SamplesPerCase; sample++)
        {
            // Explicit termination variant (GO6): retriesRemaining starts at MaxTransientTimeoutRetries (1)
            // and decrements by 1 on each timeout retry, guaranteeing <= 2 attempts. Non-timeout errors
            // (HTTP 404/401/403/429/500, truncation, refusal, network) never retry.
            LlmTransportResponse resp;
            int retriesRemaining = MaxTransientTimeoutRetries;
            long totalDurationMs = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                resp = await transport.SendAsync(
                    new LlmTransportRequest(
                        ProviderKind: settings.ProviderKind,
                        EndpointUrl: settings.EndpointUrl,
                        ModelId: effectiveModelId,
                        ApiKey: liveApiKey,
                        Payload: prepared.Payload,
                        PerRequestMaxTokens: settings.PerRequestMaxTokens,
                        TimeoutSeconds: settings.TimeoutSeconds,
                        ResponseJsonSchema: ResponseSchemaFor(evalCase.ProposalKind)),
                    ct).ConfigureAwait(false);
                totalDurationMs += Math.Max(0, resp.DurationMs);

                if (resp.Succeeded ||
                    resp.ErrorKind != AssistantTransportErrorKind.Timeout ||
                    retriesRemaining <= 0)
                {
                    break;
                }
                retriesRemaining--;
            }

            if (!resp.Succeeded)
            {
                string scrubbedMsg = ByokLlmTransport.ScrubSecrets(resp.ErrorMessage, liveApiKey);
                samples.Add(AssistantEvalSuite.ScoreTransportFailure(evalCase, resp.ErrorCode, scrubbedMsg, totalDurationMs, evalRedaction));
                break;
            }
            samples.Add(AssistantEvalSuite.ScoreCaseWithResult(evalCase, resp.RawText ?? "", sentToModel: true, totalDurationMs, evalRedaction));
        }

        return AssistantEvalSuite.ScoreSampledCase(evalCase, samples);
    }

    private static string? ResponseSchemaFor(AssistantProposalKind kind) =>
        AssistantResponseContracts.TryGet(kind, out var contract) ? contract!.RenderJsonSchema() : null;

    private static IReadOnlyList<string> BuildNonEmptyToken(string? raw) =>
        string.IsNullOrWhiteSpace(raw) || raw.Trim().Length < 2 ? [] : [raw.Trim()];

    private RedactionContext BuildEffectiveRedactionContext(AssistantProviderKind providerKind, RedactionContext? callerContext)
    {
        var baseCtx = callerContext ?? RedactionContext.Empty;
        if (!string.IsNullOrEmpty(baseCtx.ActiveApiKey))
            return baseCtx;

        var keyRes = credentials.ReadKey(providerKind);
        if (!keyRes.Succeeded || string.IsNullOrWhiteSpace(keyRes.Secret))
            return baseCtx;

        return baseCtx with { ActiveApiKey = keyRes.Secret };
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
            ErrorCode: errorCode);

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
