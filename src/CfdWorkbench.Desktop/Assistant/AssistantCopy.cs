using System.Globalization;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// Single source of truth for Wave 11 BYOK Assistant UI strings (COPY-866..915,
/// docs/design/byok-assistants.md §5). Zero raw hex colors, zero LAB-01 forbidden claims,
/// and zero SETUP-04 shell commands.
/// </summary>
public static class AssistantCopy
{
    // COPY-866
    public const string SettingsTitle = "Settings";
    public const string SettingsCommandTitle = "Settings…";

    // COPY-867
    public const string BadgeKeySet = "Key set";
    public const string BadgeNoKey = "No key";
    public const string BadgeEvalNeeded = "Eval needed";
    public const string BadgeGuidedEvalNeeded = "Eval v3 needed";

    // COPY-868
    public const string SettingsDialogTitle = "Assistant settings (BYOK)";

    // COPY-869
    public const string CredentialSectionHeading = "API key (OS credential store)";

    // COPY-870
    public const string KeySavedNotice =
        "Key saved in OS credential store (Windows Credential Manager DPAPI). Never written to files, logs, exports, or environment variables.";

    // COPY-871
    public const string NoKeyNotice =
        "No API key configured — every design, analysis, solver setup, run, results, and export tool works without it.";

    // COPY-872
    public const string ConfigureKeyButton = "Configure key";

    // COPY-873
    public const string SaveKeyButton = "Save key";
    public const string RemoveKeyButton = "Remove key";

    // COPY-874
    public const string KeyRemovedReceipt =
        "Key removed. New assistant calls are stopped immediately without restarting.";

    // COPY-875
    public const string KeyEmptyError = "Enter an API key before saving.";
    public const string KeyTooLargeError = "API key exceeds the 2560-byte OS credential store limit.";

    // COPY-876
    public const string CredentialStoreUnsupported =
        "OS credential store is unavailable on this platform. Keys are never stored in files or environment variables.";

    // COPY-877
    public const string ProviderSectionHeading = "Provider & endpoint";

    // COPY-878 & COPY-1810
    public const string ProviderAnthropic = "Anthropic (/v1/messages)";
    public const string ProviderOpenAiCompatible = "OpenAI-compatible (/v1/chat/completions)";
    public const string ProviderGoogleGemini = "Google Gemini (/v1beta/models)";
    public const string ProviderXaiGrok = "xAI Grok (/v1/chat/completions)";
    public const string ProviderAnthropicShort = "Anthropic";
    public const string ProviderOpenAiShort = "OpenAI-compatible";
    public const string ProviderGoogleGeminiShort = "Google Gemini"; // COPY-1810
    public const string ProviderXaiGrokShort = "xAI Grok";

    public static string ProviderDisplayName(AssistantProviderKind kind) => kind switch
    {
        AssistantProviderKind.Anthropic => ProviderAnthropicShort,
        AssistantProviderKind.OpenAiCompatible => ProviderOpenAiShort,
        AssistantProviderKind.GoogleGemini => ProviderGoogleGeminiShort,
        AssistantProviderKind.XaiGrok => ProviderXaiGrokShort,
        _ => "Unknown provider"
    };

    // Wave-4 Multi-Model Rigor Council settings copy (COPY-1793..1794, COPY-1804..1812)
    public const string UnevaluatedCouncilReason =
        "Unevaluated on this model \u2014 run its evaluation to add it to the council"; // COPY-1793

    public static string NonFrontierModelRefusal(string model) =>
        $"{model} is set as a fast model, so it cannot design a foil. Choose the provider's frontier model."; // COPY-1794

    public const string CouncilSectionHeading = "Council"; // COPY-1804
    public const string CouncilRosterHelp =
        "Choose 2 to 4 evaluated providers. Each designs, then reviews the others' designs."; // COPY-1805
    public const string CoordinatorModelLabel = "Coordinator model"; // COPY-1806
    public const string CoordinatorModelHelp =
        "Decides between findings. It cannot clear a blocking issue on its own design without a recomputed result."; // COPY-1807

    public static string CouncilBoundLine(int calls, int pct, string provider) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Full run: up to {calls} model calls \u00B7 {pct} % of {provider}'s daily cap"); // COPY-1808

    public static string KeyStoreFailure(string reason) =>
        $"The key was not stored: {reason}. Nothing else changed."; // COPY-1809

    public const string CustomFrontierModelItem = "Custom frontier model\u2026"; // COPY-1811
    public const string CustomModelUnevaluatedNotice =
        "This model has no passing evaluation yet. Run its evaluation before the council can use it."; // COPY-1812
    public const string FutureVersionReadOnlyNotice =
        "This version cannot save these newer settings. You can inspect them read-only.";
    public const string CouncilBusyProviderNotice = "A council run is using this provider";
    public const string EnableProviderHint = "Enable a provider to use the assistant";
    public const string ActiveProviderLabel = "Active provider";
    public const string ActiveProviderHelp = "Used by every assistant feature except the council.";
    public const string InvalidGeminiModelIdNotice =
        "Model identifier must be 1 to 128 letters, digits, dots, underscores, or hyphens.";
    public const string CouncilRosterCountError =
        "Choose 2 to 4 evaluated providers for the council roster, or clear the roster.";

    // COPY-879
    public const string EndpointUrlLabel =
        "Endpoint URL (single HTTPS endpoint; HTTP allowed for exact localhost / 127.0.0.1 / ::1 only)";
    public const string EndpointUrlShortLabel = "Endpoint URL";
    public const string EndpointUrlHelperText =
        "Single HTTPS endpoint; HTTP allowed for exact localhost / 127.0.0.1 / ::1 only.";

    // COPY-880
    public const string EndpointInvalidError =
        "Endpoint refused: use HTTPS (or exact localhost / 127.0.0.1 / ::1) with no userinfo or lookalike host.";

    // COPY-881
    public const string ModelIdLabel = "Model identifier";
    public const string OptionalFastModelIdLabel = "Fast model";
    public const string OptionalFastModelHelperText =
        "Optional same-endpoint fast model pin for translation/condensation; requires its own evaluation receipt. Leave blank to use primary model.";
    public const string FastModelSecretError =
        "Model identifier appears to contain an API key or secret. Store API keys only in the OS credential store above.";

    // COPY-882
    public const string CapsSectionHeading = "Caps & timeout";

    // COPY-883
    public const string PerRequestCapLabel = "Max output tokens per request (128–32768)";
    public const string DailyCapLabel = "Daily UTC request cap (1–500)";
    public const string TimeoutLabel = "Request timeout in seconds (0 = no time limit, or 5–360)";
    public const string NoTimeoutCheckLabel = "No wall-clock timeout (stream live and cancel manually)";

    // COPY-884
    public static string DailyUsageSummary(int used, int cap) =>
        string.Create(CultureInfo.InvariantCulture, $"Used today (UTC): {used} of {cap} requests");

    public static string DailyUsageChip(int used, int cap) =>
        string.Create(CultureInfo.InvariantCulture, $"Used {used}/{cap} today");

    // COPY-885
    public static string DailyCapReached(int used, int cap) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Daily UTC request cap reached ({used} of {cap}). Raise the cap in Settings or wait for the next UTC day.");

    /// <summary>Dynamic count of active (non-reserved) evaluation items from <see cref="AssistantEvalSuite.GetSuiteDefinition"/>.</summary>
    public static int ActiveEvalItemCount => AssistantEvalSuite.GetSuiteDefinition().Count(i => !i.Reserved);

    /// <summary>Dynamic total count of evaluation items (active + reserved) from <see cref="AssistantEvalSuite.GetSuiteDefinition"/>.</summary>
    public static int TotalEvalItemCount => AssistantEvalSuite.GetSuiteDefinition().Count;

    // COPY-886 (dynamic count synced with AssistantEvalSuite.GetSuiteDefinition())
    public static string EvalSectionHeading =>
        string.Create(CultureInfo.InvariantCulture,
            $"Model evaluation ({ActiveEvalItemCount} active items; physical-fidelity reserved in v1)");

    // COPY-887
    public const string UnevaluatedOnThisModel = AssistantEvalSuite.UnevaluatedStatusLabel;

    // COPY-888
    public static string UnevaluatedDetail(string thresholdsVersion) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Proposals are disabled until the {ActiveEvalItemCount}-item evaluation suite passes on this provider, endpoint, model, and threshold version ({thresholdsVersion}). Saved geometry identities are unchanged.");

    // COPY-889
    public static string EvalPassedStatus(string modelId, DateTimeOffset evaluatedAtUtc, string thresholdsVersion) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Evaluation passed on {modelId} ({evaluatedAtUtc.ToUniversalTime():yyyy-MM-dd}, thresholds v{thresholdsVersion}). Proposals enabled.");

    // COPY-890
    public static string EvalFailedStatus(
        IReadOnlyList<string> failingItemIds,
        IReadOnlyList<AssistantEvalCaseResult>? failingCases = null)
    {
        string headline = $"Evaluation failed — below threshold on: {string.Join(", ", failingItemIds)}. Proposals remain disabled.";
        string caseSummary = FormatFailingCasesSummary(failingCases);
        return string.IsNullOrEmpty(caseSummary) ? headline : $"{headline} {EvalCaseFailureHeading}: {caseSummary}";
    }

    // COPY-961..965 (proposed: eval-gate-hardening, 2026-11-30; LAB-01 clean)
    public const string EvalTransportErrorHeading = AssistantEvalSuite.TransportErrorStatusLabel;
    public const string EvalQuotaExhaustedHeading = "Evaluation stopped — API billing credits exhausted";
    public const string EvalAuthFailedHeading = "Evaluation stopped — API key rejected";

    public static string EvalTransportBannerHeading(IReadOnlyList<string> transportErrorCodes, string fallbackStatusLabel)
    {
        if (transportErrorCodes is { Count: > 0 })
        {
            if (transportErrorCodes.Contains("ASSISTANT-QUOTA-EXHAUSTED", StringComparer.Ordinal))
                return EvalQuotaExhaustedHeading;
            if (transportErrorCodes.Contains("ASSISTANT-AUTH-FAILED", StringComparer.Ordinal) ||
                transportErrorCodes.Contains("ASSISTANT-NO-KEY", StringComparer.Ordinal))
                return EvalAuthFailedHeading;
        }
        return fallbackStatusLabel;
    }

    public static string EvalTransportErrorDetail(IReadOnlyList<string> transportErrorCodes)
    {
        if (transportErrorCodes is { Count: > 0 } &&
            transportErrorCodes.Contains("ASSISTANT-QUOTA-EXHAUSTED", StringComparer.Ordinal))
        {
            return "Evaluation stopped because this API key's provider billing account has no remaining API credits or reached its spend limit (API billing is separate from web or CLI subscriptions). Add API credits or raise the spend limit in your provider account, then run evaluation again. Proposals remain disabled.";
        }
        if (transportErrorCodes is { Count: > 0 } &&
            (transportErrorCodes.Contains("ASSISTANT-AUTH-FAILED", StringComparer.Ordinal) ||
             transportErrorCodes.Contains("ASSISTANT-NO-KEY", StringComparer.Ordinal)))
        {
            return "Evaluation stopped because the provider rejected the configured API key. Save a valid API key for this provider and endpoint, then run evaluation again. Proposals remain disabled.";
        }

        string codes = transportErrorCodes is { Count: > 0 }
            ? string.Join(", ", transportErrorCodes)
            : "ASSISTANT-TRANSPORT-ERROR";
        return $"Evaluation did not finish due to a transport error ({codes}). Check your model identifier, endpoint, API key, token limit, or timeout, then retry. Proposals remain disabled.";
    }

    public const string EvalTimeoutRetryHint =
        "First-use structured-output schema compilation can exceed short timeouts. Retry or raise the request timeout in Caps & timeout above.";

    public const string EvalCaseFailureHeading = "Failed cases";

    public const string EvalItemTransportErrorStatus = "Transport error";
    public const string EvalItemNeedsV3Status = "Needs eval v3.0";
    public const string EvalItemRunningStatus = "Running…";
    public const string EvalItemQueuedStatus = "Queued";
    public const string EvalUpgradeNeededBadge = "Proposals enabled (eval v2.0) — run eval v3.0 for guided assistant";
    public const string EvalV3FailedKeepV2ProposalsNote =
        "Prior eval v2.0 proposals remain enabled; guided assistant stays locked until eval v3.0 passes.";

    public static string EvalUpgradeNeededDetail(string modelId, DateTimeOffset evaluatedAtUtc) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Proposals remain enabled on {modelId} from an earlier eval v2.0 receipt ({evaluatedAtUtc.ToUniversalTime():yyyy-MM-dd}). Run the {ActiveEvalItemCount}-item eval v3.0 suite to unlock guided assistant and design notebook workflows.");

    public static string InspectPrimaryModelTab(string modelId) => $"Primary ({modelId})";

    public static string InspectFastModelTab(string fastModelId) => $"Fast ({fastModelId})";

    public static string FormatLiveEvalProgress(AssistantEvalProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (progress.TotalLiveRequests > 0)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Running evaluation on {progress.ModelId}: {progress.CompletedLiveRequests}/{progress.TotalLiveRequests} requests ({progress.ItemId} · {progress.CaseId} sample {progress.SampleIndex}/{progress.TotalSamples})…");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"Running offline self-test on {progress.ModelId}: {progress.CompletedCases}/{progress.TotalCases} cases ({progress.ItemId})…");
    }

    public static string FormatFastModelStatus(string fastModelId, ModelEligibilityStatus fastElig)
    {
        ArgumentNullException.ThrowIfNull(fastElig);
        if (fastElig.ProposalsEnabled && fastElig.GuidedEnabled && fastElig.MatchingReceipt is { } fr)
            return $"Fast model ({fr.ModelId}): evaluation passed (thresholds v{fr.EvalThresholdsVersion}).";

        if (fastElig.ProposalsEnabled && !fastElig.GuidedEnabled && !fastElig.HasTransportError && fastElig.FailingItemIds.Count == 0)
            return $"Fast model ({fastModelId}): proposals enabled (eval v2.0); run eval v3.0 to unlock guided fast-model turns.";

        if (fastElig.HasTransportError)
        {
            string caseSummary = FormatFailingCasesSummary(fastElig.FailingCases);
            return string.IsNullOrEmpty(caseSummary)
                ? $"Fast model ({fastModelId}): {fastElig.StatusLabel}."
                : $"Fast model ({fastModelId}): {fastElig.StatusLabel} — {caseSummary}";
        }

        if (fastElig.FailingItemIds.Count > 0)
        {
            string items = string.Join(", ", fastElig.FailingItemIds);
            string caseSummary = FormatFailingCasesSummary(fastElig.FailingCases);
            return string.IsNullOrEmpty(caseSummary)
                ? $"Fast model ({fastModelId}): {fastElig.StatusLabel} on {items}."
                : $"Fast model ({fastModelId}): {fastElig.StatusLabel} on {items} — {caseSummary}";
        }

        return $"Fast model ({fastModelId}): {fastElig.StatusLabel} (run fast-model evaluation to enable).";
    }

    public static string FormatFailingCasesSummary(IReadOnlyList<AssistantEvalCaseResult>? failingCases)
    {
        if (failingCases is not { Count: > 0 })
            return "";
        if (failingCases.Count <= 2)
            return string.Join("; ", failingCases.Select(FormatSingleCaseDiagnostic));

        var parts = new List<string>();
        foreach (var group in failingCases.GroupBy(c => (
                     Code: string.IsNullOrWhiteSpace(c.ErrorCode) ? c.OutcomeKind.ToString() : c.ErrorCode,
                     Reason: c.Reason ?? "")))
        {
            var list = group.ToList();
            if (list.Count >= 3)
            {
                var first = list[0];
                parts.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{first.CaseId} (+{list.Count - 1} other cases) [{group.Key.Code}]: {first.Reason}"));
            }
            else
            {
                parts.AddRange(list.Select(FormatSingleCaseDiagnostic));
            }
        }
        return string.Join("; ", parts);
    }

    public static string FormatSingleCaseDiagnostic(AssistantEvalCaseResult caseResult)
    {
        string codeTag = string.IsNullOrWhiteSpace(caseResult.ErrorCode)
            ? caseResult.OutcomeKind.ToString()
            : caseResult.ErrorCode;
        return $"{caseResult.CaseId} [{codeTag}]: {caseResult.Reason}";
    }

    // COPY-891 (dynamic count synced with AssistantEvalSuite.GetSuiteDefinition())
    public static string RunEvalButton =>
        string.Create(CultureInfo.InvariantCulture, $"Run {ActiveEvalItemCount}-item evaluation");
    public static string RunFastEvalButton =>
        string.Create(CultureInfo.InvariantCulture, $"Evaluate fast model ({ActiveEvalItemCount} items)");
    public const string OpenSettingsButton = "Open Settings";

    // COPY-892
    public const string EvalItemReserved = "Reserved (v1)";

    // COPY-893
    public const string AuditSectionHeading = "Local assistant audit log";

    // COPY-894
    public const string AuditEmptyNotice = "No assistant requests recorded yet.";

    // COPY-895
    public const string NotRecorded = "Not recorded";

    // COPY-896
    public const string ConsentStepHeading = "Review redacted payload before sending";

    // COPY-897
    public static string ConsentWireSummary(string origin, string modelId, int bytes, string sha256)
    {
        string shortHash = sha256.Length >= 12 ? sha256[..12] : sha256;
        return string.Create(CultureInfo.InvariantCulture,
            $"Endpoint: {origin} · Model: {modelId} · Payload: {bytes:N0} UTF-8 B · SHA-256: {shortHash}");
    }

    // COPY-898
    public static string RedactionSummaryLine(RedactionSummary summary) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Redacted: {summary.PathsRedacted} paths · {summary.UserNamesRedacted} user names · {summary.HostNamesRedacted} hostnames · {summary.DrcAttributionsRedacted} DRC attributions · {summary.SecretsRedacted} secrets");

    // COPY-899
    public const string TruncationNotice =
        "One or more excerpts exceeded an explicit byte budget and were truncated with a visible marker.";

    // COPY-900
    public const string SendToModelButton = "Send to model";
    public const string CancelConsentButton = "Cancel";

    // COPY-901
    public const string ProposalStepHeading = "Review checked proposal";

    // COPY-902
    public const string ProvenanceStated = "Stated";
    public const string ProvenanceInferred = "Inferred";
    public const string ProvenanceDefaulted = "Defaulted";

    // COPY-903
    public const string AcceptProposalButton = "Accept";
    public const string DiscardProposalButton = "Discard";
    public const string RefreshBaseButton = "Refresh over current revision";

    // COPY-904
    public const string BaseRevisionDriftNotice =
        "Accept disabled — base design revision moved since preview. Refresh over the current revision before accepting.";

    // COPY-905
    public static string ProposalRefusedBanner(string reason) =>
        $"Proposal refused by deterministic validator: {reason}";

    // COPY-906
    public static string ResponseWithheldBanner(string reason) =>
        $"Response withheld: {reason}";

    // COPY-907
    public const string CadEntryTitle = "Describe a change to the shape";

    // The CAD sidebar's submit label, its accessible name and the prompt's watermark (moved verbatim from ModelArea's retired
    // prompt bar, Ruling 311 Q6; no new copy).
    public const string CadSubmitLabel = "Preview change";
    public const string CadSubmitAutomationName = "Preview CAD geometry change";
    public const string CadPromptWatermark = "Describe a shape change (e.g., narrow tip chord by 2 mm)…";

    // COPY-908
    public const string AnalysisEntryTitle = "Ask about this calculation";

    // COPY-909
    public const string WhatIfRecomputeButton = "Run deterministic recomputation";

    // COPY-910
    public const string ExperimentEntryTitle = "Describe the experiment";

    // COPY-911
    public const string OpenRepairedDraftChip = "Open repaired draft";

    // COPY-912
    public const string RunExplainLiveButton = "Explain with assistant (BYOK)";

    // COPY-913
    public const string ExportNoAssistantNote = "No assistant action here.";

    // COPY-914
    public static string TransportErrorNotice(string errorKind, string detail) =>
        $"Assistant request failed ({errorKind}): {detail}. Manual workflow is unaffected.";

    // COPY-915
    public const string KnowledgeUnavailableNotice =
        "Bundled knowledge corpus unavailable (integrity check failed).";

    // The consent preview's per-edit marks (W4 track E item 7): what the apply will do with each edit, before Accept.
    // COPY-988 (provisional id: track D renumbers the spec's COPY-943..964 to COPY-966..987, so track E starts at 988).
    public const string ConsentOpsHeading = "What Accept will do";
    // COPY-989
    public const string ConsentOpWillApply = "Will apply";
    // COPY-990
    public const string ConsentOpWillBeRefused = "Will be refused";
    // COPY-991
    public const string ConsentOpNotChecked = "Not checked";
    public static string ConsentLeftOut(IReadOnlyList<string> quoted) => $"Left out of this request, because it is a quotation: {string.Join("; ", quoted.Select(q => "\"" + q + "\""))}. Type it without quotation marks to send it."; // COPY-2457
    // COPY-992
    public static string ConsentOpsRefusedSummary(int editNumber, int editCount) =>
        $"Edit {editNumber} of {editCount} will be refused, so Accept would change nothing. Edit the prompt or discard it.";
    // COPY-993 (the CAD sidebar's busy line while the redacted request is prepared; ux-accessibility review, U9)
    public const string CadPreparingPreviewStatus = "Preparing preview…";

    // Wave 12B operational status & error-recovery copy (R2-03, R2-11; LAB-01 & SETUP-04 clean).
    public const string SendingToModelStatus = "Sending to model…";
    public const string RunningEvaluationStatus = "Running evaluation…";
    public const string RequestCancelledNotice = "Request cancelled. You can retry or edit your prompt.";
    public const string EvaluationCancelledNotice = "Evaluation cancelled.";
    // COPY-943..945 (proposed: investigation notebook-schema-refusal P3, 2026-11-30)
    public const string OfflineSelfTestNotice =
        "Offline self-test only: the validators passed their own fixtures. Run the live evaluation to enable proposals.";
    public const string LiveEvaluationNeedsKeyNotice = "Save an API key before running the live evaluation.";
    public static string LiveEvaluationCostNote =>
        string.Create(CultureInfo.InvariantCulture,
            $"The evaluation sends {AssistantEvalSuite.LiveRequestCount} requests to your model, billed to your API key. Only a passing live evaluation enables proposals.");
    public const string RetryButton = "Retry";
    public const string EditPromptButton = "Edit prompt";
    public const string RefreshBaseFailedNotice =
        "Could not prepare a refreshed preview over the current revision. Check your API key, model evaluation, and daily cap.";
}

/// <summary>Structured wrapped provenance row for <see cref="AssistantConsentPreviewDialog"/> (R2-11, C6).</summary>
/// <summary>
/// One edit in the consent preview, marked with what Apply will do with it (W4 item 7). <see cref="From"/> reads the planner's
/// outcomes: it stops at the first refusal, so the edits after it are "not checked", never "will apply".
/// </summary>
public sealed record ConsentOpRowItem(string Mark, string Edit, string Detail)
{
    public static IReadOnlyList<ConsentOpRowItem> From(GeometryEditDraftSpec edit, AssistantEditPlan plan)
    {
        var rows = new List<ConsentOpRowItem>(edit.Operations.Count);
        for (int index = 0; index < edit.Operations.Count; index++)
        {
            string label = $"Edit {index + 1} of {edit.Operations.Count} ({edit.Operations[index].Kind})";
            var outcome = plan.Ops.FirstOrDefault(op => op.Index == index);
            rows.Add(outcome switch
            {
                null => new(AssistantCopy.ConsentOpNotChecked, label, ""),
                { Applied: true } => new(AssistantCopy.ConsentOpWillApply, label, outcome.Detail),
                _ => new(AssistantCopy.ConsentOpWillBeRefused, label, $"{outcome.Detail} ({outcome.RefusalCode})")
            });
        }
        return rows;
    }

    public override string ToString() => Detail.Length == 0 ? $"[{Mark}] {Edit}" : $"[{Mark}] {Edit}: {Detail}";
}

public sealed record ProvenanceRowItem(
    string Tag,
    string FieldName,
    string ChangeDisplay,
    string Reason)
{
    public override string ToString() => $"[{Tag}] {FieldName}: {ChangeDisplay} — {Reason}";
}

/// <summary>Structured wrapped evaluation item row for <see cref="AssistantSettingsDialog"/> (R2-10, C6).</summary>
public sealed record EvalRowItem(
    string ItemId,
    string Title,
    string ScoreText,
    string StatusText,
    bool IsReserved,
    bool HasRun,
    string? DiagnosticText = null)
{
    public bool HasDiagnostic => !string.IsNullOrWhiteSpace(DiagnosticText);

    public override string ToString()
    {
        string core = IsReserved ? $"{ItemId} · {Title} · {StatusText}"
            : HasRun ? $"{ItemId} · {ScoreText} · {StatusText}"
            : $"{ItemId} · {Title} · {ScoreText} · {StatusText}";
        return HasDiagnostic ? $"{core} · {DiagnosticText}" : core;
    }
}

/// <summary>Structured wrapped audit log entry row for <see cref="AssistantSettingsDialog"/> (R2-10).</summary>
public sealed record AuditRowItem(
    string HeaderLine,
    string MetricsLine,
    string OutcomeText,
    string SummaryLine)
{
    public override string ToString() => SummaryLine;
}

/// <summary>
/// Isolated in-memory <see cref="ICredentialStore"/> used as the default in headless/test construction so existing
/// Desktop tests remain 100% deterministic even on developer PCs that hold a saved OS BYOK key (C5).
/// </summary>
public sealed class InMemoryCredentialStore : ICredentialStore
{
    private const int MaxCredentialBlobBytes = 2_560;
    private readonly Dictionary<AssistantProviderKind, string> keys = new();
    private readonly object gate = new();

    public bool IsSupported => true;

    public bool HasKey(AssistantProviderKind providerKind)
    {
        lock (gate) return keys.TryGetValue(providerKind, out var s) && !string.IsNullOrWhiteSpace(s);
    }

    public CredentialStoreResult ReadKey(AssistantProviderKind providerKind)
    {
        lock (gate)
        {
            return keys.TryGetValue(providerKind, out var secret) && !string.IsNullOrWhiteSpace(secret)
                ? new CredentialStoreResult(true, secret, null, null)
                : new CredentialStoreResult(false, null, "CRED-NOT-FOUND", "No API key configured.");
        }
    }

    public CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return new CredentialStoreResult(false, null, "CRED-EMPTY", AssistantCopy.KeyEmptyError);
        if (System.Text.Encoding.UTF8.GetByteCount(apiKey) > MaxCredentialBlobBytes)
            return new CredentialStoreResult(false, null, "CRED-TOO-LARGE", AssistantCopy.KeyTooLargeError);

        lock (gate) keys[providerKind] = apiKey;
        return new CredentialStoreResult(true, null, null, null);
    }

    public CredentialStoreResult DeleteKey(AssistantProviderKind providerKind)
    {
        lock (gate) keys.Remove(providerKind);
        return new CredentialStoreResult(true, null, null, null);
    }
}

/// <summary>
/// Isolated in-memory <see cref="IAssistantSettingsStore"/> paired with <see cref="InMemoryCredentialStore"/>
/// for deterministic Desktop tests.
/// </summary>
public sealed class InMemoryAssistantSettingsStore : IAssistantSettingsStore
{
    private AssistantSettings current = AssistantSettings.CreateDefault();
    private readonly List<AssistantAuditEntry> audit = [];
    private readonly object gate = new();

    public Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default)
    {
        lock (gate)
        {
            return Task.FromResult(new AssistantSettingsLoadResult(current, "restored", [], false, false));
        }
    }

    public Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (gate) current = settings;
        return Task.FromResult(new AssistantSettingsSaveResult(true, "saved", null, null));
    }

    public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (gate) audit.Add(entry);
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default)
    {
        lock (gate)
        {
            if (maxEntries <= 0 || audit.Count == 0)
                return Task.FromResult<IReadOnlyList<AssistantAuditEntry>>([]);
            if (audit.Count <= maxEntries)
                return Task.FromResult<IReadOnlyList<AssistantAuditEntry>>(audit.ToArray());
            return Task.FromResult<IReadOnlyList<AssistantAuditEntry>>(audit.GetRange(audit.Count - maxEntries, maxEntries).ToArray());
        }
    }

    public Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default)
    {
        lock (gate)
        {
            int count = 0;
            foreach (var entry in audit)
            {
                if (DateOnly.FromDateTime(entry.TimestampUtc.UtcDateTime) == utcDate &&
                    string.Equals(entry.ConsentAction, "consented", StringComparison.Ordinal))
                    count++;
            }
            return Task.FromResult(count);
        }
    }

    public Task<int> CountDailyRequestsUtcAsync(AssistantProviderKind provider, DateOnly utcDate, CancellationToken ct = default)
    {
        lock (gate)
        {
            int count = 0;
            foreach (var entry in audit)
            {
                if (entry.ProviderKind == provider &&
                    DateOnly.FromDateTime(entry.TimestampUtc.UtcDateTime) == utcDate &&
                    string.Equals(entry.ConsentAction, "consented", StringComparison.Ordinal))
                    count++;
            }
            return Task.FromResult(count);
        }
    }
}

public sealed record PaidRequestSummary(
    string WhatRunsLine,
    string CostSoFarLine);

/// <summary>
/// Desktop runtime coordinator over <see cref="ICredentialStore"/>, <see cref="IAssistantSettingsStore"/>,
/// <see cref="ByokLlmTransport"/>, and <see cref="AssistantService"/>. Never caches API keys across key removal
/// (<c>AI-01</c>) and immediately notifies subscribers on key, settings, or evaluation changes without restart.
/// </summary>
public sealed class AssistantRuntimeHub : IDisposable
{
    private readonly ByokLlmTransport transport;
    private readonly object evalStateGate = new();
    private readonly Dictionary<AssistantProviderKind, int> dailyUsedByProvider = new();
    private HashSet<AssistantProviderKind> activeCouncilProviders = [];
    private ActiveCouncilOperation? activeCouncilOp;
    private CancellationTokenSource? activeEvalCts;
    private Task<AssistantEvalRunResult?>? activeEvalTask;
    private bool activeEvalIsLiveWire;
    private volatile bool initialLoadCompleted;
    private bool disposed;

    private sealed record ActiveCouncilOperation(
        int SeatCount,
        CancellationTokenSource Cts,
        Func<Task?> GetTask,
        HashSet<(AssistantProviderKind ProviderKind, string RequestId)> BaselineRequests);

    public AssistantRuntimeHub(
        ICredentialStore? credentials = null,
        IAssistantSettingsStore? settingsStore = null)
    {
        Credentials = credentials ?? new InMemoryCredentialStore();
        SettingsStore = settingsStore ?? new InMemoryAssistantSettingsStore();
        transport = new ByokLlmTransport();
        Service = new AssistantService(Credentials, SettingsStore, transport);
        Service.TelemetryEmitted += OnTelemetryEmitted;

        CurrentSettings = AssistantSettings.CreateDefault();
        Eligibility = AssistantEvalSuite.CheckModelEligibility(CurrentSettings, CurrentSettings.EvalReceipts);
        FastModelEligibility = ComputeFastModelEligibility(CurrentSettings);
    }

    public ICredentialStore Credentials { get; }
    public IAssistantSettingsStore SettingsStore { get; }
    public AssistantService Service { get; }

    public AssistantSettings CurrentSettings { get; private set; }
    public ModelEligibilityStatus Eligibility { get; private set; }
    public ModelEligibilityStatus? FastModelEligibility { get; private set; }
    public int DailyRequestsUsedUtc { get; private set; }
    public AssistantTelemetryEvent? LastTelemetry { get; private set; }

    public bool IsCouncilRunning
    {
        get { lock (evalStateGate) return activeCouncilProviders.Count > 0; }
    }

    public bool PaidRequestInProgress
    {
        get
        {
            if (Service.HasActivePaidCalls) return true;
            lock (evalStateGate)
                return activeCouncilOp is not null || activeCouncilProviders.Count > 0 || (activeEvalCts is not null && activeEvalIsLiveWire);
        }
    }

    public async Task<IDisposable> BeginCouncilOperationAsync(
        CfdWorkbench.Core.WingDesign.CouncilBatchConsent consent,
        CancellationTokenSource cts,
        Func<Task?> getTask)
    {
        ArgumentNullException.ThrowIfNull(consent);
        ArgumentNullException.ThrowIfNull(cts);
        ArgumentNullException.ThrowIfNull(getTask);

        var baseline = new HashSet<(AssistantProviderKind, string)>();
        try
        {
            var prior = await SettingsStore.ReadAuditEntriesAsync(int.MaxValue, CancellationToken.None).ConfigureAwait(false);
            foreach (var row in prior)
                baseline.Add((row.ProviderKind, row.RequestId));
        }
        catch (Exception)
        {
        }

        var op = new ActiveCouncilOperation(consent.Seats.Count, cts, getTask, baseline);
        lock (evalStateGate)
            activeCouncilOp = op;
        return new CouncilOperationScope(this, op);
    }

    private sealed class CouncilOperationScope(AssistantRuntimeHub hub, ActiveCouncilOperation op) : IDisposable
    {
        public void Dispose()
        {
            lock (hub.evalStateGate)
            {
                if (ReferenceEquals(hub.activeCouncilOp, op))
                    hub.activeCouncilOp = null;
            }
        }
    }

    public async Task<PaidRequestSummary?> DescribePaidRequestsAsync()
    {
        ActiveCouncilOperation? councilOp;
        bool liveEval;
        string? evalModel;
        AssistantProviderKind evalProvider;
        lock (evalStateGate)
        {
            councilOp = activeCouncilOp;
            liveEval = activeEvalCts is not null && activeEvalIsLiveWire;
            evalModel = ActiveEvaluationModelId;
            evalProvider = CurrentSettings.ProviderKind;
        }
        var inFlight = Service.GetInFlightPaidSnapshot();
        int councilSeats = councilOp?.SeatCount ?? 0;
        if (councilSeats == 0)
        {
            lock (evalStateGate) councilSeats = activeCouncilProviders.Count;
        }

        if (councilSeats == 0 && !liveEval && inFlight.ActiveCalls == 0)
            return null;

        decimal settled = inFlight.BurstSettledDollars;
        bool settledIsAtMost = inFlight.BurstSettledIsAtMost;
        decimal inFlightReserved = inFlight.InFlightReservedDollars;
        int unpriced = inFlight.UnpricedInFlightCalls;

        if (councilOp is not null)
        {
            try
            {
                var allRows = await SettingsStore.ReadAuditEntriesAsync(int.MaxValue, CancellationToken.None).ConfigureAwait(false);
                var runRows = allRows.Where(r => r.ConsentAction == "consented" && !councilOp.BaselineRequests.Contains((r.ProviderKind, r.RequestId))).ToList();
                var completedKeys = runRows.Where(r => r.Verdict != "reserved").Select(r => (r.ProviderKind, r.RequestId)).ToHashSet();
                decimal ledgerSettled = 0m;
                bool ledgerAtMost = false;
                decimal ledgerOpenReserved = 0m;
                foreach (var row in runRows)
                {
                    if (row.Verdict == "reserved")
                    {
                        if (!completedKeys.Contains((row.ProviderKind, row.RequestId)) && row.ReservedDollars is { } res)
                            ledgerOpenReserved += res;
                    }
                    else if (row.SettledDollars is { } s)
                    {
                        ledgerSettled += s;
                        ledgerAtMost |= row.SettledIsAtMost;
                    }
                    else if (CouncilLedger.Of([row]).Measured is > 0m and var computed)
                    {
                        ledgerSettled += computed;
                    }
                }
                if (ledgerSettled > settled)
                {
                    settled = ledgerSettled;
                    settledIsAtMost |= ledgerAtMost;
                }
                if (ledgerOpenReserved > inFlightReserved)
                    inFlightReserved = ledgerOpenReserved;
            }
            catch (Exception)
            {
            }
        }

        string whatRuns;
        if (councilSeats > 0)
        {
            whatRuns = CfdWorkbench.Desktop.Studio.StudioCopy.PaidCouncilRunningLine(councilSeats);
        }
        else if (liveEval || inFlight.IsLiveEvaluation)
        {
            var (prov, mod) = inFlight.ActiveModels.FirstOrDefault((evalProvider, evalModel ?? CurrentSettings.ModelId));
            whatRuns = CfdWorkbench.Desktop.Studio.StudioCopy.PaidEvaluationRunningLine(AssistantCopy.ProviderDisplayName(prov), mod);
        }
        else
        {
            var (prov, mod) = inFlight.ActiveModels.FirstOrDefault((CurrentSettings.ProviderKind, CurrentSettings.ModelId));
            whatRuns = CfdWorkbench.Desktop.Studio.StudioCopy.PaidSingleRequestRunningLine(AssistantCopy.ProviderDisplayName(prov), mod);
        }

        string costLine = CfdWorkbench.Desktop.Studio.StudioCopy.PaidRequestsCostSoFarLine(
            settled, settledIsAtMost, inFlightReserved, unpriced > 0);
        return new PaidRequestSummary(whatRuns, costLine);
    }

    public async Task StopPaidRequestsAsync()
    {
        ActiveCouncilOperation? councilOp;
        CancellationTokenSource? evalCts;
        Task? evalTask;
        lock (evalStateGate)
        {
            councilOp = activeCouncilOp;
            evalCts = activeEvalIsLiveWire ? activeEvalCts : null;
            evalTask = activeEvalIsLiveWire ? activeEvalTask : null;
        }

        if (councilOp is not null)
        {
            try { councilOp.Cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        if (evalCts is not null)
        {
            try { evalCts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        await Service.StopActivePaidCallsAsync().ConfigureAwait(false);
        if (councilOp?.GetTask() is { } councilTask)
        {
            try { await councilTask.ConfigureAwait(false); }
            catch (Exception) { }
        }
        if (evalTask is not null)
        {
            try { await evalTask.ConfigureAwait(false); }
            catch (Exception) { }
        }
    }

    public void CancelAllPaidRequests()
    {
        ActiveCouncilOperation? councilOp;
        lock (evalStateGate)
            councilOp = activeCouncilOp;
        if (councilOp is not null)
        {
            try { councilOp.Cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        CancelActiveEvaluation();
        Service.CancelActivePaidCalls();
    }

    public bool IsProviderBusyInCouncil(AssistantProviderKind provider)
    {
        lock (evalStateGate) return activeCouncilProviders.Contains(provider);
    }

    public void SetCouncilBusy(IReadOnlyCollection<AssistantProviderKind>? providers)
    {
        lock (evalStateGate)
        {
            activeCouncilProviders = providers is { Count: > 0 } ? [.. providers] : [];
        }
        StateChanged?.Invoke();
    }

    public int GetDailyRequestsUsedUtc(AssistantProviderKind provider)
    {
        lock (evalStateGate)
        {
            if (dailyUsedByProvider.TryGetValue(provider, out int count))
                return count;
            return provider == CurrentSettings.ProviderKind ? DailyRequestsUsedUtc : 0;
        }
    }

    public async Task<int> CountDailyRequestsUtcAsync(AssistantProviderKind provider, CancellationToken ct = default)
    {
        int count = await SettingsStore.CountDailyRequestsUtcAsync(
            provider, DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime), ct).ConfigureAwait(false);
        lock (evalStateGate) dailyUsedByProvider[provider] = count;
        return count;
    }

    /// <summary>Derived live from OS credential store on every read (DM7, AI-01), across active or enabled configured providers.</summary>
    public bool HasApiKey =>
        (CurrentSettings.HasActiveProfile && Credentials.HasKey(CurrentSettings.ProviderKind)) ||
        CurrentSettings.Providers.Any(p => p.Enabled && Credentials.HasKey(p.ProviderKind)) ||
        (!initialLoadCompleted && Enum.GetValues<AssistantProviderKind>().Any(Credentials.HasKey));

    private AssistantSettings ResolveEffectiveSettings(AssistantSettings settings)
    {
        if (settings.FutureVersionReadOnly)
            return settings;
        if (settings.HasActiveProfile && Credentials.HasKey(settings.ProviderKind))
            return settings;

        var enabledWithKeys = settings.Providers
            .Where(p => p.Enabled && Credentials.HasKey(p.ProviderKind))
            .ToArray();
        if (enabledWithKeys.Length == 0)
            return settings;

        // Prefer CoordinatorProvider if enabled & keyed, else one with a passing eval receipt, else the first enabled & keyed profile.
        ProviderProfile? picked = settings.CoordinatorProvider is { } coord
            ? enabledWithKeys.FirstOrDefault(p => p.ProviderKind == coord)
            : null;
        picked ??= enabledWithKeys.FirstOrDefault(p =>
            AssistantEvalSuite.CheckModelEligibility(settings with { ActiveProvider = p.ProviderKind }, settings.EvalReceipts).ProposalsEnabled);
        picked ??= enabledWithKeys[0];
        return settings with { ActiveProvider = picked.ProviderKind };
    }

    /// <summary>True only when a live key is present AND the current provider/endpoint/model/thresholds passed the active eval suite.</summary>
    public bool IsReadyForProposals => HasApiKey && Eligibility.ProposalsEnabled;

    /// <summary>True only when a live key is present AND the current model passed eval v3.0 (unlocking Guided &amp; Notebook).</summary>
    public bool IsReadyForGuided => HasApiKey && Eligibility.GuidedEnabled;

    public bool IsEvaluationRunning
    {
        get
        {
            lock (evalStateGate)
                return activeEvalCts is not null;
        }
    }

    public Task<AssistantEvalRunResult?>? ActiveEvaluationTask
    {
        get
        {
            lock (evalStateGate)
                return activeEvalTask;
        }
    }

    public string? ActiveEvaluationModelId { get; private set; }
    public AssistantEvalProgress? LatestEvalProgress { get; private set; }
    public string? LastEvalSaveError { get; private set; }
    public string? LastEvalOutcomeNotice { get; private set; }

    public string RailSettingsBadge =>
        !HasApiKey ? AssistantCopy.BadgeNoKey
        : !Eligibility.ProposalsEnabled ? AssistantCopy.BadgeEvalNeeded
        : !Eligibility.GuidedEnabled ? AssistantCopy.BadgeGuidedEvalNeeded
        : AssistantCopy.BadgeKeySet;

    public event Action? StateChanged;
    public event Action<AssistantEvalProgress?>? EvalProgressChanged;

    public void CancelActiveEvaluation()
    {
        CancellationTokenSource? cts;
        lock (evalStateGate)
            cts = activeEvalCts;
        try { cts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public async Task RefreshStatusSafeAsync(CancellationToken ct = default)
    {
        try
        {
            if (!disposed)
                await RefreshStatusAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException)
        {
            // Non-fatal startup load failure degrades to last known settings without crashing UI initialization.
        }
    }

    public async Task<AssistantStatusSnapshot> RefreshStatusAsync(CancellationToken ct = default)
    {
        var snapshot = await Service.GetStatusAsync(ct).ConfigureAwait(false);
        var effective = ResolveEffectiveSettings(snapshot.Settings);
        if (!snapshot.NeverWrite && effective.ActiveProvider != snapshot.Settings.ActiveProvider)
        {
            var saveRes = await SettingsStore.SaveSettingsAsync(effective, ct).ConfigureAwait(false);
            if (saveRes.Succeeded)
            {
                snapshot = await Service.GetStatusAsync(ct).ConfigureAwait(false);
                effective = snapshot.Settings;
            }
        }
        CurrentSettings = effective;
        Eligibility = AssistantEvalSuite.CheckModelEligibility(CurrentSettings, CurrentSettings.EvalReceipts);
        FastModelEligibility = ComputeFastModelEligibility(CurrentSettings);
        DailyRequestsUsedUtc = snapshot.DailyRequestsUsedUtc;
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        foreach (var kind in Enum.GetValues<AssistantProviderKind>())
        {
            int count = await SettingsStore.CountDailyRequestsUtcAsync(kind, today, ct).ConfigureAwait(false);
            lock (evalStateGate) dailyUsedByProvider[kind] = count;
        }
        initialLoadCompleted = true;
        StateChanged?.Invoke();
        return snapshot;
    }

    public CredentialStoreResult SaveKey(AssistantProviderKind providerKind, string apiKey)
    {
        var res = Credentials.WriteKey(providerKind, apiKey);
        if (res.Succeeded)
            StateChanged?.Invoke();
        return res;
    }

    public CredentialStoreResult RemoveKey(AssistantProviderKind providerKind)
    {
        var res = Credentials.DeleteKey(providerKind);
        if (res.Succeeded)
            StateChanged?.Invoke();
        return res;
    }

    public async Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings updated, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(updated);
        if (updated.FutureVersionReadOnly)
            return new AssistantSettingsSaveResult(false, "never-write", AssistantSettings.FutureVersionCode, AssistantCopy.FutureVersionReadOnlyNotice);

        foreach (var profile in updated.Providers)
        {
            var endpoint = ByokLlmTransport.ValidateEndpointUri(profile.EndpointUrl);
            if (!endpoint.IsValid)
                return new AssistantSettingsSaveResult(false, "rejected", endpoint.ErrorCode, endpoint.Message);
            if (ContainsSecret(profile.EndpointUrl) || ContainsSecret(profile.FrontierModelId) || ContainsSecret(profile.OptionalFastModelId))
                return new AssistantSettingsSaveResult(false, "rejected", "ASSISTANT-SECRET-FORBIDDEN", AssistantCopy.FastModelSecretError);
        }

        var res = await SettingsStore.SaveSettingsAsync(updated, ct).ConfigureAwait(false);
        if (res.Succeeded)
        {
            CurrentSettings = updated;
            Eligibility = AssistantEvalSuite.CheckModelEligibility(CurrentSettings, CurrentSettings.EvalReceipts);
            FastModelEligibility = ComputeFastModelEligibility(CurrentSettings);
            StateChanged?.Invoke();
        }
        return res;
    }

    public Task<AssistantEvalRunResult> RunEvaluationAsync(bool liveWire = false, CancellationToken ct = default) =>
        RunEvaluationAsync(liveWire, targetModelId: null, ct: ct);

    public async Task<AssistantEvalRunResult> RunEvaluationAsync(
        bool liveWire,
        string? targetModelId,
        CancellationToken ct = default,
        AssistantProviderKind? targetProvider = null)
    {
        var sourceSettings = targetProvider is { } tp
            ? CurrentSettings with { ActiveProvider = tp }
            : CurrentSettings;
        string effectiveModel = string.IsNullOrWhiteSpace(targetModelId)
            ? sourceSettings.ModelId
            : targetModelId.Trim();
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (evalStateGate)
        {
            activeEvalCts = linkedCts;
            activeEvalIsLiveWire = liveWire;
            ActiveEvaluationModelId = effectiveModel;
            LatestEvalProgress = null;
            LastEvalSaveError = null;
            LastEvalOutcomeNotice = null;
        }

        var progressReporter = new DirectEvalProgress(p =>
        {
            LatestEvalProgress = p;
            EvalProgressChanged?.Invoke(p);
        });

        try
        {
            var res = await Service.RunEvaluationAsync(
                liveWire,
                targetModelId,
                progress: progressReporter,
                maxConcurrentCases: null,
                ct: linkedCts.Token,
                targetProvider: targetProvider).ConfigureAwait(false);

            if (res.SaveResult.Succeeded)
            {
                var loaded = await SettingsStore.LoadSettingsAsync(linkedCts.Token).ConfigureAwait(false);
                CurrentSettings = loaded.Settings;
                LastEvalSaveError = null;
            }
            else
            {
                var retained = AssistantService.PruneEvalReceipts(
                    CurrentSettings,
                    [.. CurrentSettings.EvalReceipts, res.Receipt],
                    preserveNewestForModel: res.Receipt);
                CurrentSettings = CurrentSettings with { EvalReceipts = retained };
                LastEvalSaveError = res.SaveResult.Message
                    ?? $"Could not persist evaluation receipt ({res.SaveResult.Code ?? res.SaveResult.Outcome}).";
            }

            if (!res.LiveWire)
                LastEvalOutcomeNotice = AssistantCopy.OfflineSelfTestNotice;

            Eligibility = AssistantEvalSuite.CheckModelEligibility(CurrentSettings, CurrentSettings.EvalReceipts);
            FastModelEligibility = ComputeFastModelEligibility(CurrentSettings);
            StateChanged?.Invoke();
            return res;
        }
        catch (OperationCanceledException)
        {
            LastEvalOutcomeNotice = AssistantCopy.EvaluationCancelledNotice;
            throw;
        }
        finally
        {
            lock (evalStateGate)
            {
                if (ReferenceEquals(activeEvalCts, linkedCts))
                {
                    activeEvalCts = null;
                    activeEvalIsLiveWire = false;
                    ActiveEvaluationModelId = null;
                    LatestEvalProgress = null;
                }
            }
            EvalProgressChanged?.Invoke(null);
        }
    }

    /// <summary>
    /// Starts a hub-owned background evaluation that survives modal close, or joins the already-running evaluation task.
    /// Returns <c>null</c> if cancelled via <see cref="CancelActiveEvaluation"/> or <paramref name="ct"/>.
    /// </summary>
    public Task<AssistantEvalRunResult?> StartOrJoinEvaluationAsync(
        bool liveWire,
        string? targetModelId,
        CancellationToken ct = default,
        AssistantProviderKind? targetProvider = null)
    {
        lock (evalStateGate)
        {
            if (activeEvalTask is { IsCompleted: false } existing)
                return existing;

            activeEvalTask = RunManagedAsync();
            return activeEvalTask;
        }

        async Task<AssistantEvalRunResult?> RunManagedAsync()
        {
            try
            {
                return await RunEvaluationAsync(liveWire, targetModelId, ct, targetProvider: targetProvider).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                LastEvalOutcomeNotice = AssistantCopy.EvaluationCancelledNotice;
                StateChanged?.Invoke();
                return null;
            }
            finally
            {
                lock (evalStateGate)
                    activeEvalTask = null;
            }
        }
    }

    private sealed class DirectEvalProgress(Action<AssistantEvalProgress> handler) : IProgress<AssistantEvalProgress>
    {
        public void Report(AssistantEvalProgress value) => handler(value);
    }

    private static ModelEligibilityStatus? ComputeFastModelEligibility(AssistantSettings settings) =>
        string.IsNullOrWhiteSpace(settings.OptionalFastModelId)
            ? null
            : AssistantEvalSuite.CheckModelEligibility(settings, settings.EvalReceipts, settings.OptionalFastModelId);

    private static bool ContainsSecret(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        PromptRedactor.ScrubSecrets(value, RedactionContext.Empty).SecretsRedacted > 0;

    public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default) =>
        SettingsStore.ReadAuditEntriesAsync(maxEntries, ct);

    public Task<AssistantPreviewResult> PreparePreviewAsync(
        AssistantPreviewRequest request,
        RedactionContext? redaction = null,
        CancellationToken ct = default) =>
        Service.PreparePreviewAsync(request, redaction, ct);

    public async Task<AssistantExecutionResult> ExecuteConsentedAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        AssistantValidationInput validationInput,
        CancellationToken ct = default,
        Action<LlmStreamProgress>? onStreamProgress = null)
    {
        var result = await Service.ExecuteConsentedAsync(prepared, consentedPayloadSha256, validationInput, ct, onStreamProgress).ConfigureAwait(false);
        DailyRequestsUsedUtc = await SettingsStore.CountDailyRequestsUtcAsync(DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime), ct).ConfigureAwait(false);
        StateChanged?.Invoke();
        return result;
    }

    public async Task<AssistantAuditEntry> RecordDeclinedAsync(PreparedAssistantCall prepared, CancellationToken ct = default)
    {
        var entry = await Service.RecordDeclinedAsync(prepared, ct).ConfigureAwait(false);
        StateChanged?.Invoke();
        return entry;
    }

    private void OnTelemetryEmitted(AssistantTelemetryEvent evt)
    {
        LastTelemetry = evt;
        CfdWorkbench.Desktop.Shell.ShellEvents.Record(
            evt.EventName,
            evt.Verdict,
            evt.DurationMs ?? 0,
            evt.RequestId,
            code: evt.ErrorCode);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        CancelAllPaidRequests();
        Service.TelemetryEmitted -= OnTelemetryEmitted;
        transport.Dispose();
    }
}
