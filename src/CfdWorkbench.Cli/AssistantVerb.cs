using System.Text;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Persistence;
using CfdWorkbench.Persistence.Assistant;

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>cfd-workbench assistant status|eval|preview|audit|profile|council [options] [--store &lt;dir&gt;] [--json]</c>
/// Offline-capable BYOK assistant CLI (docs/design/byok-assistants.md §3.4, MRC-04). Never prints API keys.
/// </summary>
public static class AssistantVerb
{
    public const string Usage =
        "Usage: cfd-workbench assistant status|eval|preview|audit|profile|council [options] [--store <dir>] [--json]\n" +
        "  profile --provider <kind> [--enable|--disable] [--active] [--endpoint <url>]\n" +
        "          [--frontier-model <id>] [--fast-model <id>] [--daily-cap <n>]\n" +
        "  council [--roster <kind,kind[,kind[,kind]]>] [--coordinator <kind>]\n" +
        "  eval [--provider <kind>] [--model <id>] [--live]\n" +
        "  Providers: anthropic, openai-compatible, google-gemini, xai-grok. Store keys in the OS credential manager.";

    public const string KeyArgvCode = "ASSISTANT-KEY-ARGV";

    private const int MaxInputExcerptBytes = 65_536;

    public static Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellation) =>
        RunAsync(args, output, new OsCredentialStore(), cancellation);

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        ICredentialStore credentials,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(credentials);

        if (ContainsApiKeyArg(args))
        {
            await WriteCodeAsync(output, args.Contains("--json"), KeyArgvCode,
                "API keys are refused on the command line. Store a key in the OS credential manager.").ConfigureAwait(false);
            return 2;
        }

        if (args.Length < 2)
        {
            await output.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        string sub = args[1];
        if (sub is not ("status" or "eval" or "preview" or "audit" or "profile" or "council"))
        {
            await output.WriteLineAsync($"Error ASSISTANT-USAGE: unknown subcommand '{sub}'.").ConfigureAwait(false);
            await output.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        string? storeDir = null;
        bool json = args.Contains("--json");
        bool live = false;
        string? modelArg = null;
        string? providerArg = null;
        string? areaArg = null;
        string? promptArg = null;
        string? inputPath = null;
        int limit = 50;
        bool enable = false;
        bool disable = false;
        bool makeActive = false;
        string? endpointArg = null;
        string? frontierArg = null;
        string? fastArg = null;
        int? dailyCapArg = null;
        string? rosterArg = null;
        string? coordinatorArg = null;

        for (int i = 2; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "--json") continue;
            if (arg == "--live" && sub == "eval") { live = true; continue; }
            if (arg == "--model" && sub == "eval" && i + 1 < args.Length) { modelArg = args[++i]; continue; }
            if (arg == "--provider" && sub is "eval" or "profile" && i + 1 < args.Length) { providerArg = args[++i]; continue; }
            if (arg == "--enable" && sub == "profile") { enable = true; continue; }
            if (arg == "--disable" && sub == "profile") { disable = true; continue; }
            if (arg == "--active" && sub == "profile") { makeActive = true; continue; }
            if (arg == "--endpoint" && sub == "profile" && i + 1 < args.Length) { endpointArg = args[++i]; continue; }
            if (arg == "--frontier-model" && sub == "profile" && i + 1 < args.Length) { frontierArg = args[++i]; continue; }
            if (arg == "--fast-model" && sub == "profile" && i + 1 < args.Length) { fastArg = args[++i]; continue; }
            if (arg == "--daily-cap" && sub == "profile" && i + 1 < args.Length)
            {
                if (!int.TryParse(args[++i], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int cap) ||
                    cap < AssistantSettings.MinDailyRequestCap || cap > AssistantSettings.MaxDailyRequestCap)
                {
                    await WriteCodeAsync(output, json, "ASSISTANT-CAP", $"--daily-cap must be an integer in [{AssistantSettings.MinDailyRequestCap}, {AssistantSettings.MaxDailyRequestCap}].").ConfigureAwait(false);
                    return 2;
                }
                dailyCapArg = cap;
                continue;
            }
            if (arg == "--roster" && sub == "council" && i + 1 < args.Length) { rosterArg = args[++i]; continue; }
            if (arg == "--coordinator" && sub == "council" && i + 1 < args.Length) { coordinatorArg = args[++i]; continue; }
            if (arg == "--store" && i + 1 < args.Length) { storeDir = args[++i]; continue; }
            if (arg == "--area" && sub == "preview" && i + 1 < args.Length) { areaArg = args[++i]; continue; }
            if (arg == "--prompt" && sub == "preview" && i + 1 < args.Length) { promptArg = args[++i]; continue; }
            if (arg == "--input" && sub == "preview" && i + 1 < args.Length) { inputPath = args[++i]; continue; }
            if (arg == "--limit" && sub == "audit" && i + 1 < args.Length)
            {
                if (!int.TryParse(args[++i], out limit) || limit < 1 || limit > 1000)
                {
                    await output.WriteLineAsync("Error ASSISTANT-USAGE: --limit must be an integer between 1 and 1000.").ConfigureAwait(false);
                    return 2;
                }
                continue;
            }

            await WriteCodeAsync(output, json, "ASSISTANT-USAGE", "Unknown or incomplete option.");
            if (!json) await output.WriteLineAsync(Usage);
            return 2;
        }

        string resolvedStore = string.IsNullOrWhiteSpace(storeDir) ? DefaultStoreDirectory() : storeDir;
        var settingsStore = new AssistantSettingsStore(resolvedStore);
        using var transport = new ByokLlmTransport();
        IAssistantSettingsStore serviceStore = settingsStore;
        if (sub == "eval" && providerArg != null)
        {
            if (!TryParseProviderSlug(providerArg, out var target))
            {
                await WriteCodeAsync(output, json, AssistantSettings.UnknownProviderCode, "Unknown assistant provider.");
                return 2;
            }
            serviceStore = new EvaluationStore(settingsStore, target);
        }
        var service = new AssistantService(credentials, serviceStore, transport, KnowledgeRetriever.LoadEmbedded());

        // Production telemetry subscriber (satisfies check-event-subscribers.py and records session-local counts).
        int telemetryCount = 0;
        service.TelemetryEmitted += _ => Interlocked.Increment(ref telemetryCount);

        try
        {
            cancellation.ThrowIfCancellationRequested();

            if (sub is "profile" or "council")
            {
                var loaded = await settingsStore.LoadSettingsAsync(cancellation);
                if (loaded.NeverWrite) throw new ContractError(loaded.Codes.FirstOrDefault() ?? "ASSISTANT-SETTINGS");
                var updated = sub == "profile"
                    ? ApplyProfile(loaded.Settings, providerArg, enable, disable, makeActive, endpointArg, frontierArg, fastArg, dailyCapArg)
                    : ApplyCouncil(loaded.Settings, rosterArg, coordinatorArg);
                var save = await settingsStore.SaveSettingsAsync(updated, cancellation);
                if (!save.Succeeded)
                    throw new ContractError(save.Code ?? "ASSISTANT-SCHEMA", save.Message ?? "Settings were not saved.");
            }

            if (sub is "status" or "profile" or "council")
            {
                var status = await service.GetStatusAsync(cancellation).ConfigureAwait(false);
                var cost = AssistantService.CostPerTask(
                    await settingsStore.ReadAuditEntriesAsync(200, cancellation).ConfigureAwait(false), status.Settings);
                var providerRows = await ProviderRowsAsync(status.Settings, settingsStore, credentials, cancellation).ConfigureAwait(false);
                var payload = new
                {
                    schemaVersion = 1,
                    saved = sub != "status",
                    credentialStoreSupported = status.CredentialStoreSupported,
                    hasApiKey = status.HasApiKey,
                    futureVersionReadOnly = status.Settings.FutureVersionReadOnly,
                    activeProvider = status.Settings.ActiveProvider?.ToString(),
                    councilRoster = status.Settings.CouncilRoster.Select(kind => kind.ToString()).ToArray(),
                    coordinatorProvider = status.Settings.CoordinatorProvider?.ToString(),
                    providers = providerRows,
                    settingsOutcome = status.SettingsOutcome,
                    settingsCodes = status.SettingsCodes,
                    neverWrite = status.NeverWrite,
                    providerKind = status.Settings.ProviderKind.ToString(),
                    endpointOrigin = AssistantEvalSuite.CanonicalizeEndpointOrigin(status.Settings.EndpointUrl),
                    modelId = status.Settings.ModelId,
                    optionalFastModelId = status.Settings.OptionalFastModelId,
                    perRequestMaxTokens = status.Settings.PerRequestMaxTokens,
                    dailyRequestCap = status.Settings.DailyRequestCap,
                    dailyRequestsUsedUtc = status.DailyRequestsUsedUtc,
                    timeoutSeconds = status.Settings.TimeoutSeconds,
                    evalThresholdsVersion = status.EvalThresholdsVersion,
                    costPerTask = new
                    {
                        measuredRequests = cost.MeasuredRequests,
                        meanInputTokens = cost.MeanInputTokens,
                        meanOutputTokens = cost.MeanOutputTokens
                    },
                    eligibility = new
                    {
                        proposalsEnabled = status.Eligibility.ProposalsEnabled,
                        guidedEnabled = status.Eligibility.GuidedEnabled,
                        receiptKind = status.Eligibility.ReceiptKind.ToString(),
                        statusLabel = status.Eligibility.StatusLabel,
                        hasTransportError = status.Eligibility.HasTransportError,
                        transportErrorCodes = status.Eligibility.TransportErrorCodes ?? [],
                        failingItemIds = status.Eligibility.FailingItemIds,
                        failingCases = (status.Eligibility.FailingCases ?? []).Select(c => new
                        {
                            caseId = c.CaseId,
                            itemId = c.ItemId,
                            outcomeKind = c.OutcomeKind.ToString(),
                            errorCode = c.ErrorCode,
                            reason = c.Reason
                        }).ToArray(),
                        receiptId = status.Eligibility.MatchingReceipt?.ReceiptId,
                        evaluatedAtUtc = status.Eligibility.MatchingReceipt?.EvaluatedAtUtc
                    },
                    knowledge = new
                    {
                        available = status.KnowledgeAvailable,
                        reason = status.KnowledgeUnavailableReason,
                        entryCount = status.KnowledgeEntryCount,
                        sha256 = status.KnowledgeSha256
                    }
                };

                if (json) await Cli.WriteAsync(output, payload).ConfigureAwait(false);
                else
                {
                    if (sub != "status") await output.WriteLineAsync($"Saved assistant {sub}.");
                    await output.WriteLineAsync($"Assistant: key={(status.HasApiKey ? "set" : "none")} · model={status.Settings.ModelId} · {status.Eligibility.StatusLabel} · today={status.DailyRequestsUsedUtc}/{status.Settings.DailyRequestCap}").ConfigureAwait(false);
                    await output.WriteLineAsync($"Active provider: {status.Settings.ActiveProvider?.ToString() ?? "none"} · futureVersionReadOnly={(status.Settings.FutureVersionReadOnly ? "yes" : "no")}").ConfigureAwait(false);
                    await output.WriteLineAsync($"Council roster: {(status.Settings.CouncilRoster.Count == 0 ? "none" : string.Join(", ", status.Settings.CouncilRoster))} · coordinator: {status.Settings.CoordinatorProvider?.ToString() ?? "none"}").ConfigureAwait(false);
                    foreach (var row in providerRows)
                    {
                        string used = row.DailyRequestsUsedUtc?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "not recorded";
                        await output.WriteLineAsync($"{row.ProviderKind}: configured={(row.Configured ? "yes" : "no")} enabled={(row.Enabled ? "yes" : "no")} credential={(row.HasCredential ? "set" : "none")} frontier={row.FrontierModelId ?? "none"} eval v{row.EvalV3.EvalThresholdsVersion}={row.EvalV3.StatusLabel} {row.EvalV3.EvaluatedAtUtc:O} today={used}/{row.DailyRequestCap.ToString(System.Globalization.CultureInfo.InvariantCulture)}").ConfigureAwait(false);
                    }
                    if (status.NeverWrite) await output.WriteLineAsync(string.Join(", ", status.SettingsCodes));
                    await output.WriteLineAsync(cost.Describe()).ConfigureAwait(false);
                }
                return status.SettingsCodes.Contains("ASSISTANT-IO") ? 5 : status.NeverWrite ? 2 : 0;
            }

            if (sub == "eval")
            {
                var loaded = await serviceStore.LoadSettingsAsync(cancellation);
                if (loaded.NeverWrite) throw new ContractError(loaded.Codes.FirstOrDefault() ?? "ASSISTANT-SETTINGS");
                if (!loaded.Settings.HasActiveProfile) throw new ContractError("ASSISTANT-PROVIDER-DISABLED");
                if (live && !credentials.HasKey(loaded.Settings.ProviderKind))
                {
                    var blocked = new { schemaVersion = 1, code = "ASSISTANT-NO-KEY", message = Labels.AssistantNoKey };
                    if (json) await Cli.WriteAsync(output, blocked).ConfigureAwait(false);
                    else await output.WriteLineAsync(Labels.AssistantNoKey).ConfigureAwait(false);
                    return providerArg == null ? 3 : 2;
                }

                if (live && !json)
                    await output.WriteLineAsync($"Live evaluation: {AssistantEvalSuite.LiveRequestCount} requests ({AssistantEvalSuite.LiveCaseCount} cases x {AssistantEvalSuite.SamplesPerCase} samples), billed to your API key.").ConfigureAwait(false);
                var evalRes = await service.RunEvaluationAsync(liveWire: live, targetModelId: modelArg, ct: cancellation).ConfigureAwait(false);
                var payload = new
                {
                    schemaVersion = 1,
                    liveWire = evalRes.LiveWire,
                    liveRequestCount = evalRes.LiveWire ? AssistantEvalSuite.LiveRequestCount : 0,
                    saveOutcome = evalRes.SaveResult.Outcome,
                    saveSucceeded = evalRes.SaveResult.Succeeded,
                    eligibility = new
                    {
                        proposalsEnabled = evalRes.Eligibility.ProposalsEnabled,
                        guidedEnabled = evalRes.Eligibility.GuidedEnabled,
                        receiptKind = evalRes.Eligibility.ReceiptKind.ToString(),
                        statusLabel = evalRes.Eligibility.StatusLabel,
                        hasTransportError = evalRes.Eligibility.HasTransportError,
                        transportErrorCodes = evalRes.Eligibility.TransportErrorCodes ?? [],
                        failingItemIds = evalRes.Eligibility.FailingItemIds,
                        failingCases = (evalRes.Eligibility.FailingCases ?? []).Select(c => new
                        {
                            caseId = c.CaseId,
                            itemId = c.ItemId,
                            outcomeKind = c.OutcomeKind.ToString(),
                            errorCode = c.ErrorCode,
                            reason = c.Reason
                        }).ToArray()
                    },
                    receipt = new
                    {
                        receiptId = evalRes.Receipt.ReceiptId,
                        providerKind = evalRes.Receipt.ProviderKind.ToString(),
                        endpointOrigin = evalRes.Receipt.EndpointOrigin,
                        modelId = evalRes.Receipt.ModelId,
                        evalThresholdsVersion = evalRes.Receipt.EvalThresholdsVersion,
                        evaluatedAtUtc = evalRes.Receipt.EvaluatedAtUtc,
                        mode = evalRes.Receipt.Mode.ToString(),
                        allActiveItemsMetThreshold = evalRes.Receipt.AllActiveItemsMetThreshold,
                        contentHash = evalRes.Receipt.ContentHash,
                        items = evalRes.Receipt.Items.Select(i => new
                        {
                            itemId = i.ItemId,
                            title = i.Title,
                            passedCases = i.PassedCases,
                            totalCases = i.TotalCases,
                            passRate = i.PassRate,
                            threshold = i.Threshold,
                            reserved = i.Reserved,
                            metThreshold = i.MetThreshold
                        }).ToArray(),
                        caseResults = (evalRes.Receipt.CaseResults ?? []).Select(c => new
                        {
                            caseId = c.CaseId,
                            itemId = c.ItemId,
                            sentToModel = c.SentToModel,
                            outcomeKind = c.OutcomeKind.ToString(),
                            passed = c.Passed,
                            errorCode = c.ErrorCode,
                            reason = c.Reason,
                            durationMs = c.DurationMs
                        }).ToArray()
                    }
                };

                int activeCount = evalRes.Receipt.Items.Count(i => !i.Reserved);
                int activeMet = evalRes.Receipt.Items.Count(i => !i.Reserved && i.MetThreshold);
                if (json) await Cli.WriteAsync(output, payload).ConfigureAwait(false);
                else
                {
                    await output.WriteLineAsync($"Eval ({evalRes.Receipt.ModelId}, v{evalRes.Receipt.EvalThresholdsVersion}, {evalRes.Receipt.Mode}): {evalRes.Eligibility.StatusLabel} ({activeMet}/{activeCount} active met)").ConfigureAwait(false);
                    if (evalRes.Eligibility.HasTransportError && evalRes.Eligibility.TransportErrorCodes is { Count: > 0 } codes)
                        await output.WriteLineAsync($"Transport error codes: {string.Join(", ", codes)}. Check model identifier, endpoint, key, token limit, or timeout, then retry.").ConfigureAwait(false);
                    if (evalRes.Eligibility.FailingCases is { Count: > 0 } fails)
                    {
                        foreach (var c in fails)
                        {
                            string tag = string.IsNullOrWhiteSpace(c.ErrorCode) ? c.OutcomeKind.ToString() : $"{c.OutcomeKind} {c.ErrorCode}";
                            await output.WriteLineAsync($"  FAIL {c.CaseId} [{tag}]: {c.Reason}").ConfigureAwait(false);
                        }
                    }
                    // EVAL-GATE-SCORES-OWN-FIXTURES: an offline run scores the suite's own fixtures and never enables proposals.
                    if (!evalRes.LiveWire)
                        await output.WriteLineAsync($"Offline self-test only. Run 'assistant eval --live' ({AssistantEvalSuite.LiveRequestCount} requests, billed to your API key) to enable proposals.").ConfigureAwait(false);
                }
                return evalRes.SaveResult.Succeeded ? 0 : evalRes.SaveResult.Code == "ASSISTANT-IO" ? 5 : 2;
            }

            if (sub == "preview")
            {
                if (string.IsNullOrWhiteSpace(areaArg) || !TryParseArea(areaArg, out var area, out var defaultKind))
                {
                    await output.WriteLineAsync("Error ASSISTANT-USAGE: --area must be one of setup|cad|analysis|experiment|run|solver-setup|results|export|notebook.").ConfigureAwait(false);
                    return 2;
                }

                if (area == AssistantArea.Export)
                {
                    var refused = new { schemaVersion = 1, area = "Export", code = "ASSISTANT-EXPORT-NONE", message = AssistantValidators.ExportNoAssistantMessage };
                    if (json) await Cli.WriteAsync(output, refused).ConfigureAwait(false);
                    else await output.WriteLineAsync(AssistantValidators.ExportNoAssistantMessage).ConfigureAwait(false);
                    return 3;
                }

                if (string.IsNullOrWhiteSpace(promptArg))
                {
                    await output.WriteLineAsync("Error ASSISTANT-USAGE: --prompt <text> is required for assistant preview.").ConfigureAwait(false);
                    return 2;
                }

                var excerpts = new List<UntrustedExcerpt>();
                if (!string.IsNullOrWhiteSpace(inputPath))
                {
                    string excerptText = await ReadBoundedExcerptTextAsync(inputPath, cancellation).ConfigureAwait(false);
                    excerpts.Add(new UntrustedExcerpt("project-note", "input:1", excerptText));
                }

                var status = await service.GetStatusAsync(cancellation).ConfigureAwait(false);
                var keyRes = credentials.ReadKey(status.Settings.ProviderKind);
                var redaction = new RedactionContext(
                    ActiveApiKey: keyRes.Succeeded ? keyRes.Secret : null,
                    AdditionalSecrets: [],
                    DrcAttributions: [],
                    KnownUserNames: BuildKnownTokens(Environment.UserName),
                    KnownHostNames: BuildKnownTokens(Environment.MachineName));

                var previewReq = new AssistantPreviewRequest(
                    Area: area,
                    ProposalKind: defaultKind,
                    SystemPrompt: $"CFD-Workbench {area} assistant. Reply following the response contract below.",
                    UserPrompt: promptArg,
                    Excerpts: excerpts,
                    KnowledgeQuery: promptArg,
                    // The CLI preview has no open project state: the context is the kind's defaults (e.g. admitted profiles).
                    ValidationContext: new AssistantValidationInput(area, defaultKind));

                var prepared = service.BuildOfflinePreview(previewReq, status.Settings, redaction);
                var payload = new
                {
                    schemaVersion = 1,
                    requestId = prepared.RequestId,
                    area = prepared.Area.ToString(),
                    proposalKind = prepared.ProposalKind.ToString(),
                    endpointOrigin = prepared.EndpointOrigin,
                    modelId = prepared.SettingsSnapshot.ModelId,
                    hasApiKey = status.HasApiKey,
                    proposalsEnabled = status.Eligibility.ProposalsEnabled,
                    eligibilityStatus = status.Eligibility.StatusLabel,
                    promptUtf8Bytes = prepared.Payload.PromptUtf8Bytes,
                    payloadSha256 = prepared.Payload.PayloadSha256,
                    canonicalWirePreview = prepared.Payload.CanonicalWirePreview,
                    knowledgeAvailable = prepared.KnowledgeAvailable,
                    knowledgeIds = prepared.KnowledgeIds,
                    summary = new
                    {
                        pathsRedacted = prepared.Payload.Summary.PathsRedacted,
                        userNamesRedacted = prepared.Payload.Summary.UserNamesRedacted,
                        hostNamesRedacted = prepared.Payload.Summary.HostNamesRedacted,
                        drcAttributionsRedacted = prepared.Payload.Summary.DrcAttributionsRedacted,
                        secretsRedacted = prepared.Payload.Summary.SecretsRedacted,
                        delimitersNeutralized = prepared.Payload.Summary.DelimitersNeutralized,
                        truncatedExcerptIds = prepared.Payload.Summary.TruncatedExcerptIds,
                        promptTruncated = prepared.Payload.Summary.PromptTruncated
                    }
                };

                if (json) await Cli.WriteAsync(output, payload).ConfigureAwait(false);
                else await output.WriteLineAsync($"Preview {prepared.Area} ({prepared.Payload.PromptUtf8Bytes} B, sha256={prepared.Payload.PayloadSha256[..12]}): {prepared.Payload.Summary.PathsRedacted} paths, {prepared.Payload.Summary.SecretsRedacted} secrets redacted").ConfigureAwait(false);
                return 0;
            }

            // sub == "audit"
            var auditEntries = await settingsStore.ReadAuditEntriesAsync(limit, cancellation).ConfigureAwait(false);
            var auditPayload = new
            {
                schemaVersion = 1,
                count = auditEntries.Count,
                telemetryEventsInSession = Volatile.Read(ref telemetryCount),
                entries = auditEntries.Select(e => new
                {
                    requestId = e.RequestId,
                    timestampUtc = e.TimestampUtc,
                    area = e.Area.ToString(),
                    proposalKind = e.ProposalKind.ToString(),
                    providerKind = e.ProviderKind.ToString(),
                    endpointOrigin = e.EndpointOrigin,
                    modelId = e.ModelId,
                    payloadSha256 = e.PayloadSha256,
                    promptUtf8Bytes = e.PromptUtf8Bytes,
                    consentAction = e.ConsentAction,
                    verdict = e.Verdict,
                    usageInputTokens = e.UsageInputTokens,
                    usageInputTokensDisplay = e.UsageInputTokens?.ToString() ?? Labels.AssistantNotRecorded,
                    usageOutputTokens = e.UsageOutputTokens,
                    usageOutputTokensDisplay = e.UsageOutputTokens?.ToString() ?? Labels.AssistantNotRecorded,
                    durationMs = e.DurationMs,
                    durationMsDisplay = e.DurationMs?.ToString() ?? Labels.AssistantNotRecorded,
                    errorCode = e.ErrorCode
                }).ToArray()
            };

            if (json) await Cli.WriteAsync(output, auditPayload).ConfigureAwait(false);
            else await output.WriteLineAsync($"Audit entries: {auditEntries.Count}").ConfigureAwait(false);
            return 0;
        }
        catch (ContractError error)
        {
            await WriteCodeAsync(output, json, error.Code, error.Reason ?? error.Code);
            return error.Code == "ASSISTANT-IO" ? 5 : Cli.ExitForCode(error.Code);
        }
        catch (OperationCanceledException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}").ConfigureAwait(false);
            return 130;
        }
        catch (IOException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false);
            return 5;
        }
        catch (UnauthorizedAccessException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-IO\"}").ConfigureAwait(false);
            return 5;
        }
    }

    public static string DefaultStoreDirectory(string? localAppDataOverride = null)
    {
        string local = string.IsNullOrWhiteSpace(localAppDataOverride)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : localAppDataOverride;
        string canonical = Path.Combine(local, "CFD Workbench");
        if (Directory.Exists(Path.Combine(canonical, "assistant")))
            return canonical;
        string legacy = Path.Combine(local, "CfdWorkbench");
        if (Directory.Exists(Path.Combine(legacy, "assistant")))
            return legacy;
        return canonical;
    }

    private static IReadOnlyList<string> BuildKnownTokens(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length < 2)
            return [];
        return [raw.Trim()];
    }

    private static async Task<string> ReadBoundedExcerptTextAsync(string path, CancellationToken ct)
    {
        await using var stream = UserFile.OpenRead(path, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[MaxInputExcerptBytes];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0)
                break;
            total += read;
        }
        return Encoding.UTF8.GetString(buffer, 0, total);
    }

    private sealed record ProviderStatusRow(
        string ProviderKind,
        bool Configured,
        bool Enabled,
        string? EndpointOrigin,
        bool HasCredential,
        string? FrontierModelId,
        string? OptionalFastModelId,
        int DailyRequestCap,
        int? DailyRequestsUsedUtc,
        int? DailyHeadroom,
        EvalStatus EvalV3);

    private sealed record EvalStatus(string EvalThresholdsVersion, string StatusLabel, bool ProposalsEnabled,
        string? ReceiptId, DateTimeOffset? EvaluatedAtUtc);

    private static async Task<IReadOnlyList<ProviderStatusRow>> ProviderRowsAsync(
        AssistantSettings settings,
        AssistantSettingsStore settingsStore,
        ICredentialStore credentials,
        CancellationToken cancellation)
    {
        DateOnly today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var rows = new List<ProviderStatusRow>(4);
        var v3 = settings.EvalReceipts.Where(r => r.EvalThresholdsVersion == AssistantEvalSuite.EvalThresholdsVersion).ToArray();
        foreach (var kind in Enum.GetValues<AssistantProviderKind>())
        {
            var profile = settings.Providers.FirstOrDefault(p => p.ProviderKind == kind);
            bool configured = profile is not null;
            bool enabled = profile is { Enabled: true };
            int cap = profile?.DailyRequestCap ?? 0;
            int? used = null;
            int? headroom = null;
            if (configured)
            {
                int count = await settingsStore.CountDailyRequestsUtcAsync(kind, today, cancellation).ConfigureAwait(false);
                if (count != int.MaxValue)
                {
                    used = count;
                    headroom = Math.Max(0, cap - count);
                }
            }

            ModelEligibilityStatus? eligibility = null;
            if (profile is not null)
            {
                var view = settings with { ActiveProvider = kind };
                eligibility = AssistantEvalSuite.CheckModelEligibility(view, v3, profile.FrontierModelId);
            }

            rows.Add(new ProviderStatusRow(
                kind.ToString(),
                configured,
                enabled,
                configured ? AssistantEvalSuite.CanonicalizeEndpointOrigin(profile!.EndpointUrl) : null,
                credentials.HasKey(kind),
                profile?.FrontierModelId,
                profile?.OptionalFastModelId,
                cap,
                used,
                headroom,
                new EvalStatus(AssistantEvalSuite.EvalThresholdsVersion,
                    eligibility?.StatusLabel ?? AssistantEvalSuite.UnevaluatedStatusLabel,
                    eligibility?.ProposalsEnabled ?? false, eligibility?.MatchingReceipt?.ReceiptId,
                    eligibility?.MatchingReceipt?.EvaluatedAtUtc)));
        }
        return rows;
    }

    private static AssistantSettings ApplyProfile(AssistantSettings settings, string? provider, bool enable, bool disable,
        bool makeActive, string? endpoint, string? frontier, string? fast, int? dailyCap)
    {
        if (provider == null) throw new ContractError("ASSISTANT-USAGE", "Option --provider is required.");
        if (!TryParseProviderSlug(provider, out var kind)) throw new ContractError(AssistantSettings.UnknownProviderCode);
        if (enable && disable) throw new ContractError("ASSISTANT-USAGE", "Pass only one of --enable or --disable.");

        var profiles = settings.Providers.ToList();
        int index = profiles.FindIndex(p => p.ProviderKind == kind);
        var original = index >= 0 ? profiles[index] : DefaultProfile(kind, enabled: false);
        var profile = original with
        {
            Enabled = enable || (original.Enabled && !disable),
            EndpointUrl = endpoint?.Trim() ?? original.EndpointUrl,
            FrontierModelId = frontier?.Trim() ?? original.FrontierModelId,
            OptionalFastModelId = fast == null ? original.OptionalFastModelId : string.IsNullOrWhiteSpace(fast) ? null : fast.Trim(),
            DailyRequestCap = dailyCap ?? original.DailyRequestCap
        };
        if (index >= 0) profiles[index] = profile;
        else profiles.Add(profile);

        var active = makeActive ? kind : settings.ActiveProvider;
        if (makeActive && !profile.Enabled)
            throw new ContractError("ASSISTANT-PROVIDER-DISABLED", "Select an enabled provider.");
        if (disable && active == kind)
        {
            if (profiles.Any(p => p.Enabled))
                throw new ContractError("ASSISTANT-USAGE", "Select another active provider first.");
            active = null;
        }
        if (active == null && profile.Enabled) active = kind;

        var updated = settings with { Providers = profiles, ActiveProvider = active };
        if (frontier != null || fast != null || enable)
        {
            // Check the foil model before storing it. Custom ids still need an eval before seating.
            var view = updated with
            {
                Providers = profiles.Select(p => p.ProviderKind == kind ? p with { Enabled = true } : p).ToArray(),
                ActiveProvider = kind
            };
            try { _ = FrontierModelId.Resolve(view); }
            catch (ContractError ex) when (ex.Code == "ASSISTANT-UNEVALUATED") { }
            if (fast != null && profiles.Any(p => p.ProviderKind != kind &&
                string.Equals(p.FrontierModelId, profile.OptionalFastModelId, StringComparison.OrdinalIgnoreCase)))
                throw new ContractError(FrontierModelId.Refusal);
        }
        return updated;
    }

    private static AssistantSettings ApplyCouncil(AssistantSettings settings, string? rosterArg, string? coordinatorArg)
    {
        if (rosterArg == null && coordinatorArg == null)
            throw new ContractError("ASSISTANT-USAGE", "Pass --roster or --coordinator.");
        var roster = rosterArg?.Split(',').Select(ParseProvider).ToArray() ?? settings.CouncilRoster;
        var coordinator = coordinatorArg == null ? settings.CoordinatorProvider : ParseProvider(coordinatorArg);
        if (roster.Count is < 2 or > 4 || roster.Distinct().Count() != roster.Count ||
            coordinator == null || !roster.Contains(coordinator.Value))
            throw new ContractError("ASSISTANT-SCHEMA", "Choose two to four distinct providers and a coordinator among them.");
        if (roster.Any(kind => !settings.Providers.Any(p => p.ProviderKind == kind && p.Enabled)))
            throw new ContractError("ASSISTANT-PROVIDER-DISABLED", "Every roster provider must be enabled.");
        return settings with { CouncilRoster = roster, CoordinatorProvider = coordinator };
    }

    internal static AssistantProviderKind ParseProvider(string slug) => TryParseProviderSlug(slug, out var kind)
        ? kind : throw new ContractError(AssistantSettings.UnknownProviderCode);

    private static ProviderProfile DefaultProfile(AssistantProviderKind kind, bool enabled) => kind switch
    {
        AssistantProviderKind.Anthropic => new(kind, enabled, AssistantSettings.DefaultAnthropicEndpoint, AssistantSettings.DefaultModelId),
        AssistantProviderKind.OpenAiCompatible => new(kind, enabled, AssistantSettings.DefaultOpenAiEndpoint, FrontierModelId.DefaultFor(kind)),
        AssistantProviderKind.GoogleGemini => new(kind, enabled, AssistantSettings.DefaultGeminiEndpoint, FrontierModelId.DefaultFor(kind)),
        AssistantProviderKind.XaiGrok => new(kind, enabled, AssistantSettings.DefaultXaiEndpoint, FrontierModelId.DefaultFor(kind)),
        _ => throw new ContractError(AssistantSettings.UnknownProviderCode)
    };

    // Evaluation reloads settings before merging receipts. Keep the selection local to this
    // command and persist the latest user's selection even when it changed during scoring.
    private sealed class EvaluationStore(AssistantSettingsStore store, AssistantProviderKind provider) : IAssistantSettingsStore
    {
        private AssistantProviderKind? active;

        public async Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct)
        {
            var loaded = await store.LoadSettingsAsync(ct);
            active = loaded.Settings.ActiveProvider;
            return loaded with { Settings = loaded.Settings with { ActiveProvider = provider } };
        }

        public Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct) =>
            store.SaveSettingsAsync(settings with { ActiveProvider = active }, ct);

        public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct) =>
            store.AppendAuditEntryAsync(entry, ct);
        public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries, CancellationToken ct) =>
            store.ReadAuditEntriesAsync(maxEntries, ct);
        public Task<AssistantLedgerRows> ReadLedgerRowsAsync(CancellationToken ct) => store.ReadLedgerRowsAsync(ct);
        public Task<int> CountDailyRequestsUtcAsync(DateOnly date, CancellationToken ct) =>
            store.CountDailyRequestsUtcAsync(provider, date, ct);
        public Task<int> CountDailyRequestsUtcAsync(AssistantProviderKind kind, DateOnly date, CancellationToken ct) =>
            store.CountDailyRequestsUtcAsync(kind, date, ct);
        public Task<bool> ReserveRequestCreditAsync(AssistantAuditEntry attempt, int cap, CancellationToken ct) =>
            store.ReserveRequestCreditAsync(attempt, cap, ct);
    }

    private static bool TryParseProviderSlug(string? raw, out AssistantProviderKind kind)
    {
        kind = raw?.Trim().ToLowerInvariant() switch
        {
            "anthropic" => AssistantProviderKind.Anthropic,
            "openai-compatible" or "openai" => AssistantProviderKind.OpenAiCompatible,
            "google-gemini" or "gemini" => AssistantProviderKind.GoogleGemini,
            "xai-grok" or "grok" or "xai" => AssistantProviderKind.XaiGrok,
            _ => (AssistantProviderKind)(-1)
        };
        return Enum.IsDefined(kind);
    }

    internal static bool ContainsApiKeyArg(string[] args) =>
        args.Any(arg => arg.Equals("--api-key", StringComparison.OrdinalIgnoreCase) ||
            arg.StartsWith("--api-key=", StringComparison.OrdinalIgnoreCase));

    private static Task WriteCodeAsync(TextWriter output, bool json, string code, string reason) =>
        json
            ? Cli.WriteAsync(output, new { schemaVersion = 1, code, reason })
            : output.WriteLineAsync($"Error {code}: {reason}");

    private static bool TryParseArea(string raw, out AssistantArea area, out AssistantProposalKind defaultKind)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "setup":
                area = AssistantArea.Setup;
                defaultKind = AssistantProposalKind.SetupSeed;
                return true;
            case "cad":
                area = AssistantArea.Cad;
                defaultKind = AssistantProposalKind.GeometryEdit;
                return true;
            case "analysis":
                area = AssistantArea.Analysis;
                defaultKind = AssistantProposalKind.AnalysisExplanation;
                return true;
            case "experiment":
                area = AssistantArea.Experiment;
                defaultKind = AssistantProposalKind.ExperimentConfig;
                return true;
            case "run":
                area = AssistantArea.Run;
                defaultKind = AssistantProposalKind.RunFailureExplanation;
                return true;
            case "solver-setup":
                area = AssistantArea.SolverSetup;
                defaultKind = AssistantProposalKind.EnvironmentStep;
                return true;
            case "results":
                area = AssistantArea.Results;
                defaultKind = AssistantProposalKind.ResultsExplanation;
                return true;
            case "export":
                area = AssistantArea.Export;
                defaultKind = AssistantProposalKind.None;
                return true;
            case "notebook":
                area = AssistantArea.Notebook;
                defaultKind = AssistantProposalKind.RequirementDecomp;
                return true;
            default:
                area = default;
                defaultKind = default;
                return false;
        }
    }
}
