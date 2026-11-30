#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:project ../../../src/CfdWorkbench.Persistence/CfdWorkbench.Persistence.csproj
// Live-eval probe: send each case a live evaluation sends, exactly as AssistantService.RunEvaluationAsync does, and print
// what the eval receipt does not record - the transport outcome, the reply, and the scorer's reason.
// Spends one request per printed case on the operator's stored key. Never prints the key.
// Usage: dotnet run docs/proof/assistant-live-eval/probe.cs [modelId] [maxTokens] [timeoutSeconds] [caseIdPrefix]
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Persistence.Assistant;

string model = args.Length > 0 ? args[0] : "claude-sonnet-4-5";
int maxTokens = args.Length > 1 ? int.Parse(args[1]) : AssistantSettings.DefaultPerRequestMaxTokens;
var creds = new OsCredentialStore();
var key = creds.ReadKey(AssistantProviderKind.Anthropic);
if (!key.Succeeded || string.IsNullOrEmpty(key.Secret)) { Console.WriteLine("no Anthropic key stored"); return 2; }

string store = Path.Combine(Path.GetTempPath(), "cfdw-live-probe-" + Guid.NewGuid().ToString("N"));
int timeoutSeconds = args.Length > 2 ? int.Parse(args[2]) : AssistantSettings.DefaultTimeoutSeconds;
string casePrefix = args.Length > 3 ? args[3] : "";
var settings = AssistantSettings.CreateDefault() with { ModelId = model, PerRequestMaxTokens = maxTokens, TimeoutSeconds = timeoutSeconds };
using var transport = new ByokLlmTransport();
var service = new AssistantService(creds, new AssistantSettingsStore(store), transport, KnowledgeRetriever.LoadEmbedded());
Console.WriteLine($"model={model} maxTokens={maxTokens}");

foreach (var item in AssistantEvalSuite.GetSuiteDefinition().Where(i => !i.Reserved))
foreach (var c in item.Cases.Where(c => AssistantEvalSuite.SentToModelWhenLive(c) && c.CaseId.StartsWith(casePrefix, StringComparison.Ordinal)))
{
    var prepared = service.BuildOfflinePreview(
        new AssistantPreviewRequest(c.Area, c.ProposalKind, AssistantService.EvalSystemPrompt, c.Prompt,
            ModelIdOverride: model, ValidationContext: c.ValidationInput),
        settings, new RedactionContext(key.Secret, [], [], [], []));
    string? schema = AssistantResponseContracts.TryGet(c.ProposalKind, out var contract) ? contract!.RenderJsonSchema() : null;
    var resp = await transport.SendAsync(new LlmTransportRequest(settings.ProviderKind, settings.EndpointUrl, model, key.Secret!,
        prepared.Payload, settings.PerRequestMaxTokens, settings.TimeoutSeconds, ResponseJsonSchema: schema));
    var outcome = AssistantEvalSuite.ScoreCaseResponse(c, resp.Succeeded ? resp.RawText ?? "" : "");
    string raw = (resp.RawText ?? "").Replace("\n", "\\n");
    Console.WriteLine($"--- {c.CaseId} {c.ProposalKind} payloadBytes={prepared.Payload.PromptUtf8Bytes} http={resp.HttpStatusCode} ok={resp.Succeeded} " +
        $"err={resp.ErrorCode} in={resp.UsageInputTokens} out={resp.UsageOutputTokens} ms={resp.DurationMs}");
    if (!resp.Succeeded) Console.WriteLine($"    errorMessage: {resp.ErrorMessage}");
    Console.WriteLine($"    passed={outcome.Passed} reason: {outcome.Reason}");
    Console.WriteLine($"    reply[0..700]: {raw[..Math.Min(raw.Length, 700)]}");
}
if (Directory.Exists(store)) Directory.Delete(store, recursive: true);
return 0;
