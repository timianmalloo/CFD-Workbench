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
