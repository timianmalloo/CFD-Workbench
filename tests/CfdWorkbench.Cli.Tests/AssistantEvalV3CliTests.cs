using System.Text;
using System.Text.Json;
using CfdWorkbench.Cli;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Persistence.Assistant;
using CfdWorkbench.Tests.Shared;

/// <summary>
/// Eval v3.0 at the CLI and in the settings store (track F items 5 and 7; H10): the cost of a live run is printed before it starts;
/// a live run needs a key in the OS credential store and a key-shaped environment variable never stands in for one; the certifying
/// live eval is a named SKIP without a key; the status shows the cost per task; and the tooltip preference persists (Ruling 311 Q5).
/// </summary>
internal static class AssistantEvalV3CliTests
{
    internal const string LiveCheckName = "AssistantEval_Live_Certifying_OsCredentialStoreKey";

    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunOne("Cli_AssistantEvalLive_PrintsTheCostBeforeTheRun_JsonCarriesTheRequestCount", CostBeforeLiveRunAsync);
        failures += await RunOne("Cli_AssistantEvalLive_NoKeyInTheStore_KeyShapedEnvVarsSet_RefusedWithNoRequest", NoKeyWithEnvVarsAsync);
        failures += await RunOne("Cli_AssistantStatus_ShowsTheCostPerTask_NotRecordedWithoutUsage", CostPerTaskStatusAsync);
        failures += await RunOne("AssistantSettingsStore_ShowContextualTooltips_RoundTrips_OlderFileDefaultsOn_WrongTypeRefused", TooltipPreferenceAsync);
        failures += await RunOne("AssistantEval_10LiveV3RunsAcross5ModelsStayUnder64KiB_NeverResurrectFailedModel_AndCliDefaultStoreMatchesDesktop", TenRunsFiveModelsPruningAndStoreParityAsync);
        failures += await CertifyingLiveEvalAsync();
        return failures;
    }

    private static async Task<int> RunOne(string name, Func<Task> check)
    {
        try
        {
            await check();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static AssistantEvalCase[] SentCases() =>
        AssistantEvalSuite.GetSuiteDefinition().Where(i => !i.Reserved).SelectMany(i => i.Cases)
            .Where(AssistantEvalSuite.SentToModelWhenLive).ToArray();

    /// <summary>A provider stand-in that answers each sent case with its suite reply (matched on the prompt).</summary>
    private static LoopbackServer SuiteServer()
    {
        var sent = SentCases();
        return LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            using var doc = JsonDocument.Parse(body);
            string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
            var match = sent.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
            await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
        });
    }

    private static async Task<string> StoreAsync(string endpoint)
    {
        string dir = TestTemp.NewDirectory("eval-v3-cli-");
        var store = new AssistantSettingsStore(dir);
        var saved = await store.SaveSettingsAsync(AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = endpoint,
            ModelId = "claude-replay-model",
            TimeoutSeconds = 10
        });
        Require(saved.Succeeded, "settings saved: " + saved.Outcome);
        return dir;
    }

    private static async Task CostBeforeLiveRunAsync()
    {
        using var server = SuiteServer();
        string dir = await StoreAsync(server.BaseUrl);
        var creds = new MemoryCredentials();
        creds.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-cli-replay-not-a-real-key-0000");

        var text = new StringWriter();
        int exit = await AssistantVerb.RunAsync(["assistant", "eval", "--live", "--store", dir], text, creds);
        string[] lines = text.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Require(exit == 0, $"live eval exit {exit}: {text}");
        string expectedCost = $"Live evaluation: {AssistantEvalSuite.LiveRequestCount} requests ({AssistantEvalSuite.LiveCaseCount} cases x {AssistantEvalSuite.SamplesPerCase} samples), billed to your API key.";
        Require(lines.Length >= 2 && lines[0] == expectedCost, $"the first line is the cost, before the run: '{(lines.Length > 0 ? lines[0] : "")}'");
        Require(lines[1].StartsWith("Eval (claude-replay-model, v3.0, Live): ", StringComparison.Ordinal), "the result follows the cost: " + lines[1]);
        Require(server.RequestCount == AssistantEvalSuite.LiveRequestCount, $"the run sent what the cost line said: {server.RequestCount}");

        var json = new StringWriter();
        int exitJson = await AssistantVerb.RunAsync(["assistant", "eval", "--live", "--store", dir, "--json"], json, creds);
        Require(exitJson == 0, $"live eval --json exit {exitJson}");
        using var doc = JsonDocument.Parse(json.ToString());
        Require(doc.RootElement.GetProperty("liveRequestCount").GetInt32() == AssistantEvalSuite.LiveRequestCount, "JSON carries the request count");
        Require(doc.RootElement.GetProperty("eligibility").GetProperty("guidedEnabled").GetBoolean(), "a passing v3 live run unlocks the guided features");
    }

    private static async Task NoKeyWithEnvVarsAsync()
    {
        using var server = SuiteServer();
        string dir = await StoreAsync(server.BaseUrl);
        string[] names = ["ANTHROPIC_API_KEY", "OPENAI_API_KEY", "CFDW_API_KEY"];
        var saved = names.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        try
        {
            foreach (string name in names) Environment.SetEnvironmentVariable(name, "sk-ant-api03-" + new string('k', 48));
            var output = new StringWriter();
            int exit = await AssistantVerb.RunAsync(["assistant", "eval", "--live", "--store", dir, "--json"], output, new MemoryCredentials());
            Require(exit == 3, $"no key in the store refuses the live run: exit {exit}");
            using var doc = JsonDocument.Parse(output.ToString());
            Require(doc.RootElement.GetProperty("code").GetString() == "ASSISTANT-NO-KEY", "the refusal is named ASSISTANT-NO-KEY: " + output);
            Require(server.RequestCount == 0, $"no request left the machine: {server.RequestCount}");
        }
        finally
        {
            foreach (var (name, value) in saved) Environment.SetEnvironmentVariable(name, value);
        }
    }

    private static async Task CostPerTaskStatusAsync()
    {
        string dir = await StoreAsync("https://api.anthropic.com");
        var json = new StringWriter();
        await AssistantVerb.RunAsync(["assistant", "status", "--store", dir, "--json"], json, new MemoryCredentials());
        using var doc = JsonDocument.Parse(json.ToString());
        var cost = doc.RootElement.GetProperty("costPerTask");
        Require(cost.GetProperty("measuredRequests").GetInt32() == 0, "no audit rows: zero measured requests");
        Require(cost.GetProperty("meanInputTokens").ValueKind == JsonValueKind.Null, "no number without a measurement");
        var text = new StringWriter();
        await AssistantVerb.RunAsync(["assistant", "status", "--store", dir], text, new MemoryCredentials());
        Require(text.ToString().Contains("Cost per task: not recorded yet for claude-replay-model.", StringComparison.Ordinal), "status text shows the cost per task: " + text);
    }

    private static async Task TooltipPreferenceAsync()
    {
        string dir = TestTemp.NewDirectory("eval-v3-tooltips-");
        var store = new AssistantSettingsStore(dir);
        var saved = await store.SaveSettingsAsync(AssistantSettings.CreateDefault() with { ShowContextualTooltips = false });
        Require(saved.Succeeded, "saved: " + saved.Outcome);
        var reloaded = await new AssistantSettingsStore(dir).LoadSettingsAsync();
        Require(reloaded.Outcome == "restored", "restored: " + reloaded.Outcome);
        Require(!reloaded.Settings.ShowContextualTooltips, "the off preference survives a reload");

        string file = Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories).Single(f => File.ReadAllText(f).Contains("\"format\": \"cfdw-assistant\"", StringComparison.Ordinal));
        string text = File.ReadAllText(file);
        Require(text.Contains("\"showContextualTooltips\": false", StringComparison.Ordinal), "the field is written: " + text);

        File.WriteAllText(file, text.Replace("  \"showContextualTooltips\": false,\n", "", StringComparison.Ordinal));
        var older = await new AssistantSettingsStore(dir).LoadSettingsAsync();
        Require(older.Outcome == "restored" && older.Settings.ShowContextualTooltips, "a file from before the field loads with tooltips on");

        File.WriteAllText(file, text.Replace("\"showContextualTooltips\": false", "\"showContextualTooltips\": \"no\"", StringComparison.Ordinal));
        var wrong = await new AssistantSettingsStore(dir).LoadSettingsAsync();
        Require(wrong.Outcome == "rejected", "a non-boolean preference is refused, not guessed: " + wrong.Outcome);
    }

    private static async Task TenRunsFiveModelsPruningAndStoreParityAsync()
    {
        // 1. S4 / E6 / ADVISORY-1: CLI default store leaf must match Desktop ("CFD Workbench"), with legacy fallback when only "CfdWorkbench\assistant" exists.
        string freshLocalAppData = TestTemp.NewDirectory("eval-v3-app-fresh-");
        Require(Path.GetFileName(AssistantVerb.DefaultStoreDirectory(freshLocalAppData).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) == "CFD Workbench",
            $"Expected CLI DefaultStoreDirectory leaf 'CFD Workbench', got '{AssistantVerb.DefaultStoreDirectory(freshLocalAppData)}'");
        Directory.CreateDirectory(Path.Combine(freshLocalAppData, "CfdWorkbench", "assistant"));
        Require(Path.GetFileName(AssistantVerb.DefaultStoreDirectory(freshLocalAppData).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) == "CfdWorkbench",
            "Expected CLI DefaultStoreDirectory to fall back to legacy 'CfdWorkbench' when only legacy assistant dir exists");
        Directory.CreateDirectory(Path.Combine(freshLocalAppData, "CFD Workbench", "assistant"));
        Require(Path.GetFileName(AssistantVerb.DefaultStoreDirectory(freshLocalAppData).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) == "CFD Workbench",
            "Expected CLI DefaultStoreDirectory to prefer 'CFD Workbench' once canonical assistant dir exists");

        // 2. HOLD-4 / HOLD-5 / E5: 10 full v3.0 live evaluations across 5 distinct models on real AssistantSettingsStore (64 KiB cap)
        // must all persist cleanly (< 65,536 B) and NEVER resurrect a failed model over an older passing receipt (AI-06).
        bool failC10 = false;
        var sent = SentCases();
        using var server = LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            using var doc = JsonDocument.Parse(body);
            string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
            var match = sent.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
            string reply = failC10 && match.CaseId == "c10-f4-orca-unit-typo"
                ? """{"kind":"requirement-decomp","foilReq":"foilreq \"1.0\" {\n  brief { discipline: wingfoil-race; skill: advanced; }\n  rider { mass: 80 kg @stated; }\n  water { kind: salt @defaulted; temp: 15 C @defaulted; }\n}\n","summary":"Wrong.","provenance":[{"fieldName":"rider.mass","tag":"Stated","valueDisplay":"80 kg","reason":"Wrong"}]}"""
                : match.ExpectedRawResponse;
            await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText(reply).Body);
        });

        string dir = TestTemp.NewDirectory("eval-v3-pruning-");
        var store = new AssistantSettingsStore(dir);
        var creds = new MemoryCredentials();
        creds.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-pruning-test-not-a-real-key-0000");

        await store.SaveSettingsAsync(AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = server.BaseUrl,
            ModelId = "claude-model-5",
            OptionalFastModelId = "claude-model-4",
            TimeoutSeconds = 10
        });

        using var transport = new CfdWorkbench.Analysis.Assistant.ByokLlmTransport();
        int tick = 0;
        var service = new CfdWorkbench.Analysis.Assistant.AssistantService(
            creds,
            store,
            transport,
            KnowledgeRetriever.LoadEmbedded(),
            clock: () => new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero).AddMinutes(++tick));

        // 10 full V3 runs across 5 distinct models: models 1..4 x 2 runs each = 8 runs, then model-5 pass (run 9) + model-5 fail (run 10).
        string[] schedule =
        [
            "claude-model-1", "claude-model-1",
            "claude-model-2", "claude-model-2",
            "claude-model-3", "claude-model-3",
            "claude-model-4", "claude-model-4",
            "claude-model-5", "claude-model-5"
        ];

        for (int i = 0; i < schedule.Length; i++)
        {
            failC10 = i == schedule.Length - 1; // Run 10 on active primary model-5 FAILS after Run 9 PASSED!
            var run = await service.RunEvaluationAsync(liveWire: true, targetModelId: schedule[i]);
            Require(run.SaveResult.Succeeded,
                $"Run {i + 1}/10 on {schedule[i]} failed SaveSettingsAsync: code={run.SaveResult.Code} outcome={run.SaveResult.Outcome} msg={run.SaveResult.Message}");
        }

        string settingsFile = Path.Combine(dir, "assistant", "assistant.json");
        long fileBytes = new FileInfo(settingsFile).Length;
        Require(fileBytes <= 48_000 && fileBytes < AssistantSettingsStore.MaxSettingsBytes,
            $"Expected pruned assistant.json <= 48,000 B (< 65,536 B), got {fileBytes} B");

        var reloaded = (await new AssistantSettingsStore(dir).LoadSettingsAsync()).Settings;
        var primaryElig = AssistantEvalSuite.CheckModelEligibility(reloaded, reloaded.EvalReceipts, "claude-model-5");
        Require(!primaryElig.ProposalsEnabled && !primaryElig.GuidedEnabled,
            $"AI-06 violation: failed run 10 on claude-model-5 was resurrected to Proposals={primaryElig.ProposalsEnabled}, Guided={primaryElig.GuidedEnabled}");
        Require(primaryElig.StatusLabel == AssistantEvalSuite.FailedThresholdStatusLabel,
            $"Expected FailedThresholdStatusLabel on claude-model-5, got '{primaryElig.StatusLabel}'");

        var fastElig = AssistantEvalSuite.CheckModelEligibility(reloaded, reloaded.EvalReceipts, "claude-model-4");
        Require(fastElig.ProposalsEnabled && fastElig.GuidedEnabled,
            $"Active OptionalFastModelId claude-model-4 receipt must be preserved by pruning, got {fastElig.StatusLabel}");

        foreach (string inactive in new[] { "claude-model-1", "claude-model-2", "claude-model-3" })
        {
            var elig = AssistantEvalSuite.CheckModelEligibility(reloaded, reloaded.EvalReceipts, inactive);
            if (!elig.ProposalsEnabled)
                Require(!elig.GuidedEnabled && elig.StatusLabel == AssistantEvalSuite.UnevaluatedStatusLabel,
                    $"Evicted inactive model {inactive} must reset cleanly to Unevaluated, got {elig.StatusLabel}");
        }
    }

    /// <summary>The certifying live eval: runs only with a key in the OS credential store and the operator's opt-in
    /// (<c>CFD_ASSISTANT_LIVE_EVAL=1</c>, so a harness run never bills a key by surprise); otherwise one named SKIP line. An API key
    /// in an environment variable is never read, so a key-shaped variable still prints the SKIP.</summary>
    private static async Task<int> CertifyingLiveEvalAsync()
    {
        var os = new OsCredentialStore();
        var settings = (await new AssistantSettingsStore(AssistantVerb.DefaultStoreDirectory()).LoadSettingsAsync()).Settings;
        if (!os.IsSupported || !os.HasKey(settings.ProviderKind))
        {
            Console.WriteLine($"SKIP {LiveCheckName} no-key-in-os-credential-store");
            return 0;
        }
        if (Environment.GetEnvironmentVariable("CFD_ASSISTANT_LIVE_EVAL") != "1")
        {
            Console.WriteLine($"SKIP {LiveCheckName} live-eval-not-opted-in");
            return 0;
        }
        return await RunOne(LiveCheckName, async () =>
        {
            var output = new StringWriter();
            int exit = await AssistantVerb.RunAsync(["assistant", "eval", "--live", "--json"], output, os);
            Require(exit == 0, $"live eval exit {exit}");
            using var doc = JsonDocument.Parse(output.ToString());
            Require(doc.RootElement.GetProperty("eligibility").GetProperty("guidedEnabled").GetBoolean(),
                "the configured model passes eval v3: " + doc.RootElement.GetProperty("eligibility"));
        });
    }

    private sealed class MemoryCredentials : ICredentialStore
    {
        private readonly Dictionary<AssistantProviderKind, string> keys = new();
        public bool IsSupported => true;
        public bool HasKey(AssistantProviderKind providerKind) => keys.ContainsKey(providerKind);
        public CredentialStoreResult ReadKey(AssistantProviderKind providerKind) =>
            keys.TryGetValue(providerKind, out var s) ? new(true, s, null, null) : new(false, null, "CRED-NOT-FOUND", "No key");
        public CredentialStoreResult WriteKey(AssistantProviderKind providerKind, string apiKey) { keys[providerKind] = apiKey; return new(true, null, null, null); }
        public CredentialStoreResult DeleteKey(AssistantProviderKind providerKind) { keys.Remove(providerKind); return new(true, null, null, null); }
    }
}
