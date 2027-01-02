using System.Text.Json;
using System.Text.Json.Nodes;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Persistence;
using CfdWorkbench.Persistence.Assistant;

internal static class WingCouncilCliTests
{
    private static readonly string Hash = new('a', 64);
    private const string Canary = "cli-secret-must-never-appear";

    public static async Task<int> RunAsync(string[]? only = null)
    {
        int failures = 0, ran = 0;
        async Task Check(string name, Func<string, Task> test)
        {
            if (only != null && !only.Any(p => name.StartsWith(p, StringComparison.Ordinal))) return;
            ran++;
            string dir = TestTemp.NewDirectory("council-cli-");
            try { await test(dir); Console.WriteLine($"PASS {name}"); }
            catch (Exception ex) { failures++; Console.WriteLine($"FAIL {name} {ex}"); }
            finally { Directory.Delete(dir, true); }
        }
        await Check("AssistantMultiProvider_ProfileRosterEval", ProfileAsync);
        await Check("AssistantMultiProvider_RefusalsAndFutureSettings", RefusalsAsync);
        await Check("WingCouncilCli_ConsentAndExplain", ConsentAsync);
        await Check("WingCouncilCli_Water_BriefAndFiles", WaterFilesAsync);
        await Check("WingCouncilCli_Water_PromptAndDefault", WaterPromptAsync);
        await Check("WingCouncilCli_AMissedLimitIsSaidAsTyped", MissedLimitAsTypedAsync);
        await Check("WingCouncilCli_Water_Preview", WaterPreviewAsync);
        await Check("WingCouncilCli_Water_Preset", async dir =>
        {
            var result = await CouncilAsync(dir, new Replay(), 2, "--water-temp", "51", "--json");
            Require(result.Contains("WING-BRIEF-INVALID"), result);
        });
        await Check("WingCouncilCli_Water_Notebook", NotebookCliTests.CheckHandoffWaterAsync);
        await Check("WingCouncilCli_Water_NotebookDefault", NotebookCliTests.CheckDefaultHandoffAsync);
        await Check("WingCouncilCli_Water_Tip", dir =>
        {
            // 350 cm², span 1.6 m, taper 0.14, 10.5 kn. Fresh 22 C has nu = 9.5653e-7 m²/s.
            var input = new InfeasibleGrillInput(MaxSpanMm: 1600, TargetAreaCm2: 350,
                TakeoffSpeedKnots: 10.5, TipTaperRatio: 0.14, Water: WaterTable.At(22, 0));
            var plan = InfeasibleParameterGriller.BuildPlan(input);
            string reason = plan.Questions.Single(q => q.QuestionId == "q-tip-taper").WhyItConflicts;
            var warnings = InfeasibleParameterGriller.CompileAdjustment(input, []).RemainingConflictWarnings;
            Require(reason.Contains("Reynolds to 30341 ") && warnings.Any(w => w.Contains("Reynolds at takeoff is 30341 ")),
                reason + " " + string.Join(" ", warnings));
            return Task.CompletedTask;
        });
        await Check("WingCouncilCli_Water_SizingDensity", dir =>
        {
            var prior = WingfoilOutlineCatalog.ComputeBenchmarkSizingPrior("wingfoil-surf", 90, 8, 12, water: WaterTable.At(22, 0));
            // Invert CL = 0.82 W / qS. The recommendation rounds S to whole cm² and CL to three decimals.
            double velocity = 12 * 1852.0 / 3600;
            double expected = 0.82 * 98 * 9.80665 / (0.5 * 997.7735 * velocity * velocity * prior.RecommendedAreaTargetCm2 / 10000);
            Require(Math.Abs(prior.EffectivePumpedReleaseCl - expected) < 0.002,
                $"Fresh 22 C release CL expected {expected:F3}, got {prior.EffectivePumpedReleaseCl}");
            return Task.CompletedTask;
        });
        await Check("WingCouncilCli_Water_Vapour", dir =>
        {
            var plan = InfeasibleParameterGriller.BuildPlan(new InfeasibleGrillInput(
                TopSpeedKnots: 22, SubmergenceMeters: 0.45, FailureSummaries: ["cavitation"], Water: WaterTable.At(22, 0)));
            // (101325 + 997.7735 g h - 2645.3) / q = 1.6131. The old 2338 Pa gives 1.6179.
            Require(plan.DiagnosisSummary.Contains("σ = 1.61 at 22 kn"), plan.DiagnosisSummary);
            return Task.CompletedTask;
        });
        await Check("WingCouncilCli_Water_Fahrenheit", dir => ConvertedAsync(dir, "water at 72 F, salt", "72 F", 200.0 / 9));
        await Check("WingCouncilCli_Water_Kelvin", dir => ConvertedAsync(dir, "water at 295 K", "295 K", 21.85));
        foreach (var (name, prompt, expected) in new (string, string, double?)[]
        {
            ("Wing", "front wing 80 F", null),
            ("Depth", "water 0.45 m deep", null),
            ("Speed", "lifts out of the water at 10 kn", null),
            ("Rider", "rider 90 k", null),
            ("Product", "a 1100 F front wing", null),
            ("Mast", "mast 85 C", null),
            ("Air", "air 25 C", null),
            ("AirWater", "20 C air, 16 C water", 16),
            ("Maui", "22 degree Celsius sea water (maui)", 22)
        })
            await Check("WingCouncilCli_Water_Owner" + name, _ => CheckPromptAsync(prompt, expected));
        await Check("WingCouncilCli_Water_OwnerTable", OwnerTableAsync);
        await Check("WingCouncilCli_Water_OwnerNotice", OwnerNoticeAsync);
        await Check("WingCouncilCli_Water_Riders", RiderWaterAsync);
        await Check("WingCouncilCli_Water_Fixtures", FixtureWaterAsync);
        await Check("WingCouncilCli_Water_Brackish", dir => RefusedWaterAsync("brackish water at 18 C", "brackish", "fresh", "salt"));
        await Check("WingCouncilCli_Water_Contradiction", dir => RefusedWaterAsync("water at 18 C, water at 22 C", "temperatures", "one", "18 C"));
        await Check("WingCouncilCli_Water_MixedUnits", async dir =>
        {
            await RefusedWaterAsync("salt water at 68 F and 22 C", "temperatures", "one");
            await RefusedWaterAsync("fresh water at 272 K", "0 to 50 °C");
            await RefusedWaterAsync("fresh water at 123 °F", "0 to 50 °C");
            await RefusedWaterAsync("water at 18 or 22 C", "temperatures", "one");
            await RefusedWaterAsync("water at 21", "temperature", "18 °C");
            await RefusedWaterAsync("fresh water or salt water", "fresh", "salt");
            string repeat = await InvokeAsync(2, null, ["wing", "brief", .. BriefFlags, "--water-temp", "18", "--water-temp", "22"]);
            Require(repeat.Contains("temperatures"), repeat);
            string air = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt", "air 10 C, water 18 C"]);
            Require(air.Contains("water at 18 C"), air.Split('\n')[0]);
        });
        await Check("WingCouncilCli_Water_Legacy", dir => LegacyWaterAsync(dir, null));
        await Check("WingCouncilCli_Water_FreshTake", async dir =>
        {
            string text = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt", FreshTake]);
            Require(text.Contains("salt water at 15 C (default temperature)"), text.Split('\n')[0]);
            Require(StudioBriefExtractor.ReadWaterKind("a fresh take") == null, "Adjective used as salinity");
            foreach (string words in new[] { "fresh water", "freshwater", "fresh lake", "fresh river", "water: fresh" })
                Require(StudioBriefExtractor.ReadWaterKind(words) == "fresh", words);
        });
        await Check("WingCouncilCli_Water_LegacyPrompt", dir => LegacyWaterAsync(dir, FreshTake));
        await Check("WingCouncilCli_Water_StoredWords", dir => LegacyWaterAsync(dir, "fresh water at 22 C"));
        await Check("WingCouncilCli_Water_CaseSources", dir => SeedSourcesAsync(dir, emit: true));
        await Check("WingCouncilCli_Water_OptimizeSources", dir => SeedSourcesAsync(dir, emit: false));
        await Check("WingCouncilCli_Water_Sweep", dir => InheritedAsync(dir, sweep: true));
        await Check("WingCouncilCli_Water_Analyse", dir => InheritedAsync(dir, sweep: false));
        await Check("WingCouncilCli_Water_Validation", WaterValidationAsync);
        await Check("WingCouncilCli_Water_Optimization", WaterOptimizationAsync);
        await Check("WingCouncilCli_Water_Case", WaterCaseAsync);
        await Check("WingCouncilCli_Water_Solve", WaterSolveAsync);
        await Check("WingCouncilCli_Water_Studio", WaterStudioAsync);
        await Check("WingCouncilCli_Water_Walkthrough", WaterWalkthroughAsync);
        await Check("WingCouncilCli_Water_Assistant", WaterAssistantAsync);
        await Check("WingCouncilCli_Water_Stored", WaterStoredAsync);
        await Check("WingCouncilCli_Water_Seed", async dir =>
        {
            var seed = JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(0, null, "seed", "--preset", "wingfoil-surf", "--acknowledge-flagged", "--water", "fresh"));
            Require(ReadWater(seed) == WaterTable.At(15, 0) && seed.GetProperty("waterTemperatureDefaulted").GetBoolean(), "Missing default temperature");
        });
        await Check("WingCouncilCli_KeylessSeat", dir => ExclusionAsync(dir, hasKey: false));
        await Check("WingCouncilCli_UnevaluatedSeat", dir => ExclusionAsync(dir, hasKey: true));
        await Check("WingCouncilCli_ChangedTermsAndCancellation", ChangedTermsAsync);
        await Check("WingCouncilCli_AmbiguousPreview", AmbiguousAsync);
        await Check("WingCouncilCli_BoundsAndReparse", BoundsAsync);
        await Check("WingCouncilCli_DefaultComposition", CompositionAsync);
        await Check("WingCouncilCli_Live_CostAndNoTimeLimitInThePreview", LivePreviewAsync);
        await Check("WingCouncilCli_Live_ProgressSkipAndStageFiles", LiveProgressAsync);
        await Check("WingCouncilCli_Water_NoticeOnTheCouncil", CouncilNoticeAsync);
        await Check("WingCouncilCli_Live_MoneyStopIsATermOfTheConsent", LiveMoneyStopAsync);
        await Check("WingCouncilCli_Live_ACutOffCouncilIsSaidAndCountsTowardTheTotal", LiveCutOffAsync);
        await Check("WingCouncilCli_Live_AnUnwritableStageFileDoesNotEndTheRun", LiveUnwritableAsync);
        await Check("WingCouncilCli_SpeedListTable", SpeedListTableAsync);
        if (ran == 0) throw new InvalidOperationException("No matching council CLI tests.");
        return failures;
    }

    private static void Require(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    private sealed class Credentials(bool hasOpenAiKey = false) : ICredentialStore
    {
        public bool IsSupported => true;
        public bool HasKey(AssistantProviderKind kind) => kind != AssistantProviderKind.OpenAiCompatible || hasOpenAiKey;
        public CredentialStoreResult ReadKey(AssistantProviderKind kind) => throw new InvalidOperationException("Unexpected key read");
        public CredentialStoreResult WriteKey(AssistantProviderKind kind, string key) => throw new NotSupportedException();
        public CredentialStoreResult DeleteKey(AssistantProviderKind kind) => throw new NotSupportedException();
    }

    private static Task<string> InvokeAsync(int expected, Replay? engine, params string[] args) =>
        InvokeAsync(expected, engine, engine == null ? null : new Credentials(), args);

    private static async Task<string> InvokeAsync(int expected, Replay? engine, Credentials? credentials, params string[] args)
    {
        var writer = new StringWriter();
        int exit = args[0] == "assistant"
            ? await AssistantVerb.RunAsync(args, writer, new Credentials(), default)
            : credentials == null ? await Cli.RunAsync(args, writer)
            : await WingGoalSeekVerb.RunAsync(args, writer, council: engine, credentials: credentials);
        string text = writer.ToString();
        Require(!text.Contains(Canary) && !text.Contains("Recommended", StringComparison.OrdinalIgnoreCase), "Unsafe CLI copy");
        if (!args.Contains("--json"))
            Require(Lab01CopyLint.CheckText(text).Passed, $"LAB-01 violation in {args[0]} {args[1]}");
        Require(exit == expected, $"Expected {expected}, got {exit}: {text[..Math.Min(text.Length, 400)]}");
        return text;
    }

    private static async Task<JsonElement> AssistantAsync(string dir, int expected, params string[] args) =>
        JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(expected, null, ["assistant", args[0],
            .. args[1..], "--store", dir, "--json"]));

    private static async Task ProfileAsync(string dir)
    {
        await AssistantAsync(dir, 0, "profile", "--provider", "google-gemini", "--enable", "--daily-cap", "80",
            "--endpoint", AssistantSettings.DefaultGeminiEndpoint, "--fast-model", "gemini-flash");
        await AssistantAsync(dir, 0, "profile", "--provider", "xai-grok", "--enable", "--daily-cap", "90",
            "--endpoint", AssistantSettings.DefaultXaiEndpoint);
        await AssistantAsync(dir, 0, "profile", "--provider", "openai-compatible", "--enable", "--active");
        await AssistantAsync(dir, 0, "council", "--roster", "anthropic,openai-compatible,google-gemini,grok", "--coordinator", "grok");
        var status = await AssistantAsync(dir, 0, "status");
        var rows = status.GetProperty("providers");
        Require(rows.GetArrayLength() == 4 && rows[2].GetProperty("hasCredential").GetBoolean() &&
            rows[3].GetProperty("hasCredential").GetBoolean() &&
            !rows[1].GetProperty("hasCredential").GetBoolean() && rows[2].GetProperty("dailyHeadroom").GetInt32() == 80 &&
            rows[3].GetProperty("dailyHeadroom").GetInt32() == 90 &&
            rows[3].GetProperty("frontierModelId").GetString() == "grok-4.7" &&
            rows[2].GetProperty("evalV3").GetProperty("evalThresholdsVersion").GetString() == AssistantEvalSuite.EvalThresholdsVersion &&
            status.GetProperty("coordinatorProvider").GetString() == "XaiGrok" &&
            status.GetProperty("councilRoster").GetArrayLength() == 4, "Incorrect status");
        var eval = await AssistantAsync(dir, 0, "eval", "--provider", "google-gemini");
        Require(eval.GetProperty("receipt").GetProperty("providerKind").GetString() == "GoogleGemini", "Wrong eval provider");
        var evalGrok = await AssistantAsync(dir, 0, "eval", "--provider", "grok");
        Require(evalGrok.GetProperty("receipt").GetProperty("providerKind").GetString() == "XaiGrok", "Wrong Grok eval provider");
        var loaded = await new AssistantSettingsStore(dir).LoadSettingsAsync();
        Require(loaded.Settings.ActiveProvider == AssistantProviderKind.OpenAiCompatible &&
            loaded.Settings.EvalReceipts.Count == 2 &&
            loaded.Settings.EvalReceipts.Any(r => r.ProviderKind == AssistantProviderKind.GoogleGemini) &&
            loaded.Settings.EvalReceipts.Any(r => r.ProviderKind == AssistantProviderKind.XaiGrok), "Eval changed active provider or lost receipt");
        string text = await InvokeAsync(0, null, "assistant", "status", "--store", dir);
        Require(text.Contains("GoogleGemini") && text.Contains("XaiGrok") && text.Contains("eval") && text.Contains("0/80") && text.Contains("0/90"), "Missing human status");
    }

    private static async Task RefusalsAsync(string dir)
    {
        var store = new AssistantSettingsStore(dir);
        foreach (var args in new[] { new[] { "profile", "--api-key", Canary }, new[] { "eval", "--api-key=" + Canary } })
            Require((await AssistantAsync(dir, 2, args)).GetProperty("code").GetString() == AssistantVerb.KeyArgvCode, "Key on argv");
        var blocked = await AssistantAsync(dir, 2, "profile", "--provider", "anthropic", "--frontier-model", "claude-haiku");
        Require(blocked.GetProperty("code").GetString() == FrontierModelId.Refusal, "Fast model accepted");
        Directory.CreateDirectory(store.AssistantDirectory);
        const string future = """{"format":"cfdw-assistant","version":99,"unknown":true}""";
        File.WriteAllText(store.SettingsPath, future);
        var status = await AssistantAsync(dir, 2, "status");
        Require(status.GetProperty("futureVersionReadOnly").GetBoolean() && status.GetProperty("neverWrite").GetBoolean(), "Future version writable");
        foreach (string command in new[] { "profile", "council", "eval" })
            Require((await AssistantAsync(dir, 2, command)).GetProperty("code").GetString() == AssistantSettings.FutureVersionCode, "Wrong refusal");
        Require(File.ReadAllText(store.SettingsPath) == future, "Future settings overwritten");
    }

    private static async Task SeedAsync(string dir, string endpoint = AssistantSettings.DefaultGeminiEndpoint,
        bool evaluateOpenAi = false)
    {
        var settings = AssistantSettings.CreateDefault();
        var google = AssistantProviderKind.GoogleGemini;
        var openAi = AssistantProviderKind.OpenAiCompatible;
        ProviderProfile[] profiles = [.. settings.Providers,
            new(openAi, true, AssistantSettings.DefaultOpenAiEndpoint, FrontierModelId.DefaultFor(openAi)),
            new(google, true, endpoint, FrontierModelId.DefaultFor(google))];
        var save = await new AssistantSettingsStore(dir).SaveSettingsAsync(settings with
        {
            Providers = profiles, CouncilRoster = [AssistantProviderKind.Anthropic, google], CoordinatorProvider = google,
            EvalReceipts = profiles.Where(p => p.ProviderKind != openAi || evaluateOpenAi)
                .Select(p => AssistantPersistenceAndCliTests.BuildPassingReceipt(p.ProviderKind, p.EndpointUrl, p.FrontierModelId)).ToArray()
        });
        Require(save.Succeeded, save.Code ?? "Failed to seed");
    }

    private static Task<string> CouncilAsync(string dir, Replay engine, int exit, params string[] flags) =>
        InvokeAsync(exit, engine, ["wing", "council", "--preset", "downwind", "--seed", "42", "--store", dir, .. flags]);

    private static async Task ExclusionAsync(string dir, bool hasKey)
    {
        // Give OpenAI exactly one of the two prerequisites so each exclusion is independent.
        await SeedAsync(dir, evaluateOpenAi: !hasKey);
        var engine = new Replay();
        var credentials = new Credentials(hasKey);
        Task<string> Preview(int exit, string roster) => InvokeAsync(exit, engine, credentials,
            "wing", "council", "--preset", "downwind", "--store", dir, "--seats", roster,
            "--coordinator", "openai-compatible", "--json");

        var preview = JsonSerializer.Deserialize<JsonElement>(await Preview(0, "anthropic,openai-compatible,google-gemini"));
        var providers = preview.GetProperty("seats").EnumerateArray().Select(s => s.GetProperty("providerKind").GetString());
        Require(providers.SequenceEqual(["Anthropic", "GoogleGemini"]) &&
            preview.GetProperty("coordinatorProvider").GetString() == "Anthropic" &&
            preview.GetProperty("maxLogicalCalls").GetInt32() == 7 && preview.GetProperty("maxPhysicalRequests").GetInt32() == 14,
            "Preview did not exclude the ineligible coordinator or recalculate bounds");
        var refusal = JsonSerializer.Deserialize<JsonElement>(await Preview(2, "anthropic,openai-compatible"));
        Require(refusal.GetProperty("code").GetString() == "WING-COUNCIL-BELOW-QUORUM" && engine.Calls == 0,
            "Expected a quorum refusal without dispatch");
    }

    private static async Task SpeedListTableAsync(string dir)
    {
        // CLI wing brief reads water from --prompt and keeps --speeds-kn unchanged for every speed-list sentence.
        foreach (string sentence in new[]
        {
            "1 foil, cruise 14 kn",
            "1 board, cruise 14 kn",
            "1 wing, cruise 14 kn",
            "1 rider, cruise 14 kn",
            "1 strut, cruise 14 kn",
            "10, 14, 22 kn",
            "cruise 14, top 22 kn",
            "takeoff 10, cruise 14, top 22 kn"
        })
        {
            var brief = await CheckPromptAsync(sentence, null);
            string speeds = string.Join(',', brief.OperatingTargets.Select(t => t.SpeedKn.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
            Require(speeds == "9.5,14,19.5", $"{sentence}: {speeds}");
        }
    }

    private static readonly string[] BriefFlags = ["--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "9.5,14,19.5"];
    private const string FreshTake = "a fresh take on a downwind wing for the open sea";

    private static async Task<WingDesignBrief> CheckPromptAsync(string prompt, double? expected, params string[] unused)
    {
        // The serial harness can read the same stderr notice as a JSON caller.
        using var error = new StringWriter();
        var previous = Console.Error;
        string text;
        try
        {
            Console.SetError(error);
            text = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt", prompt, "--json"]);
        }
        finally { Console.SetError(previous); }
        var brief = JsonSerializer.Deserialize<WingDesignBrief>(text, JsonSerializerOptions.Web)!;
        Require(brief.Water.TemperatureC == (expected ?? 15) && brief.WaterTemperatureDefaulted == (expected is null) &&
            (expected != null || brief.WaterTemperatureConvertedFrom == null),
            $"{prompt} gave {brief.Water.TemperatureC:R} C, defaulted={brief.WaterTemperatureDefaulted}");
        foreach (string words in unused)
            Require(error.ToString().Split('\n').Any(line => line.Contains($"'{words}'") && line.Contains("not used for water")),
                $"Missing notice for '{words}' in '{prompt}'. Received '{error}'");
        return brief;
    }

    private static async Task OwnerTableAsync(string dir)
    {
        // The oracle is by construction. Every foreign value would give 20 C if stolen.
        string[] owners = ["air", "wind", "front wing", "mast", "rider", "board", "foil", "tail", "fuselage", "Glider Pro"];
        string[] values = ["20°", "20 degrees", "20 deg", "20 C", "68 F", "293.15 K", "20 Celsius",
            "68 Fahrenheit", "293.15 Kelvin", "20 °C", "68 °F"];
        int count = 0;
        foreach (string owner in owners)
        foreach (string value in values)
        foreach (string foreign in new[] { $"{owner} {value}", $"{value} {owner}" })
        {
            await CheckPromptAsync(foreign, null);
            await CheckPromptAsync($"{foreign}, 16 C water", 16, value);
            await CheckPromptAsync($"water 16 C and {foreign}", 16, value);
            count += 3;
        }
        foreach (string owner in new[] { "water", "sea", "lake", "river", "salt water", "fresh water" })
        foreach (string value in values)
        {
            await CheckPromptAsync($"{owner} {value}", 20);
            await CheckPromptAsync($"{value} {owner}", 20);
            count += 2;
        }
        Require(count == 792, $"Checked {count} sentences");
        Console.WriteLine($"Water temperature ownership checked {count} sentences");
    }

    private static async Task RiderWaterAsync(string dir)
    {
        await CheckPromptAsync("It's 30 degrees out but the water's only 16 C.", 16, "30 degrees");
        await RefusedWaterAsync("Water is usually 18 to 22 C in summer.", "18 to 22 C", "one water temperature");
        var florida = await CheckPromptAsync("Water's about 72 F here in Florida, air 85 F.", 22.22222222222222, "85 F");
        Require(florida.WaterTemperatureConvertedFrom == "72 F", "Missing Fahrenheit source");
        await CheckPromptAsync("North Sea, water 14c, air 12c, 90 kg.", 14, "12c");
        await RefusedWaterAsync("Cold water, 8 C in winter and 19 C in summer.", "8 C in winter and 19 C", "one water temperature");
        const string fresh = "fresh water around 20 degrees";
        var brief = await CheckPromptAsync(fresh, 20);
        Require(brief.Water.SalinityGPerKg == 0 && brief.WaterKindDefaulted == false, fresh);
        string receipt = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt", fresh]);
        Require(receipt.Contains("20 degrees") && receipt.Contains("Celsius"), receipt);
        await CheckPromptAsync("water's about 72", null, "72");
        await CheckPromptAsync("water 20", null, "20");
        await CheckPromptAsync("water 18c", 18);
        await CheckPromptAsync("the water here is 18 C", 18);
        await CheckPromptAsync("lake’s 68f", 20);
        await CheckPromptAsync("water 16 C, air 16 C", 16, "16 C");
        await CheckPromptAsync("sea 16 C. Ocean’s maybe 19, then 23.", 16, "19", "23");
        await CheckPromptAsync("river 20, 90 kg", null, "20");
        await CheckPromptAsync("ocean 20 C", null, "20 C");
        await CheckPromptAsync("water 0 degrees", 0);
        await CheckPromptAsync("water 40 degrees", 40);
        await CheckPromptAsync("water 41 degrees", null, "41 degrees");
        string other = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt",
            "Water 0.45 m deep, 90 kg, 85L, 10 to 22 kn, 12 kts, 700 cm2, 11%, 950mm, 12 cm, 3 years. Air 25 C. I am 30."]);
        Require(!other.Contains("not used for water"), other);
    }

    private static async Task FixtureWaterAsync(string dir)
    {
        string folder = Path.Combine("tests", "fixtures", "wing-brief");
        await CheckPromptAsync(File.ReadAllText(Path.Combine(folder, "human-prompt-2026-12-30.txt")), 22);
        await CheckPromptAsync(File.ReadAllText(Path.Combine(folder, "human-prompt-2-structured.txt")), null);
        var cases = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(folder, "brief-styles.json"))).GetProperty("briefs");
        Require(cases.GetArrayLength() >= 37, "Incomplete brief-style corpus");
        foreach (var item in cases.EnumerateArray())
        {
            string prompt = string.Join("\n\n", item.GetProperty("messages").EnumerateArray().Select(message =>
                string.Join("\n", message.EnumerateArray().Select(line => line.GetString()))));
            var water = item.GetProperty("readings").EnumerateArray().FirstOrDefault(r => r.GetProperty("quantity").GetString() == "waterTempC");
            // The fixture supplies the temperature. Name the numeric readings left for a question independently.
            switch (item.GetProperty("name").GetString()!.Split('-')[0])
            {
                case "a03": case "a13": case "n03c": await CheckPromptAsync(prompt, null); break; // typo or words only
                case "a05": case "a06": case "a15": await CheckPromptAsync(prompt, null, "18"); break;
                case "a08": await CheckPromptAsync(prompt, null, "18 °C"); break;
                case "p03": await CheckPromptAsync(prompt, null, "12C", "20C"); break; // a range is asked about, never one end of it
                case "n03e": await CheckPromptAsync(prompt, null, "16-degree", "25-degree"); break;
                case "n03g": await CheckPromptAsync(prompt, null, "14 to 18 °C", "25 °C"); break;
                case "n03a": await CheckPromptAsync(prompt, 16, "25 °C"); break;
                case "n03b": await CheckPromptAsync(prompt, 16, "25C"); break;
                case "n03d": await CheckPromptAsync(prompt, 16, "77 °F"); break;
                case "n03f": await CheckPromptAsync(prompt, 16, "60.8 °F", "25 °C"); break;
                default: await CheckPromptAsync(prompt, water.ValueKind == JsonValueKind.Undefined ? null : water.GetProperty("min").GetDouble()); break;
            }
        }
        Console.WriteLine($"Checked two human prompts and {cases.GetArrayLength()} brief styles");
    }

    private static async Task OwnerNoticeAsync(string dir)
    {
        foreach (string prompt in new[] { "22 degrees", "295 K", "22 °C", "68 Fahrenheit" })
        {
            string text = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt", prompt]);
            Require(text.Contains("water at 15 C (default)") && text.Split('\n').Count(line =>
                line.Contains(prompt) && line.Contains("temperature") && line.Contains("not used") &&
                line.Contains("water at 18 C")) == 1, text);
        }
        foreach (string prompt in new[] { "water 20 c", "water 68 f", "water 293 k", "ocean 20 C",
            "water near Glider Pro 68 F", "air 20 °C over water", "water nearby, 20 degrees", "water 0.45 m deep at 10 kn" })
            await CheckPromptAsync(prompt, null);
        await CheckPromptAsync("ocean 68 °F", 20);
        await CheckPromptAsync("air 68 F water 16 C", 16);
        await CheckPromptAsync("20 °C air 16 °C water", 16);
        await CheckPromptAsync("water at 16 C and 20 C air", 16);
        await CheckPromptAsync("water at 16 C and air 20 C", 16);
        await CheckPromptAsync("90kg rider in 22 degree Celsius sea water (maui)", 22);
        await CheckPromptAsync("water at 16 C, 20 °C air and 68 F", 16, "20 °C", "68 F");
        await CheckPromptAsync("salt water at 68 F and water 20 C", 20);
        await CheckPromptAsync("fresh water at 21,5 °C", 21.5);
        await CheckPromptAsync("20 degrees in the ocean", 20);
        await CheckPromptAsync("air 65 °C, water temperature is 16 C", 16);
        await CheckPromptAsync("water at 16 C. Glider Pro 128 Fahrenheit", 16);
        await CheckPromptAsync("water at 16 C and Glider Pro 128 °F", 16);
        await CheckPromptAsync("water at 16 C in Maui", 16);
        await CheckPromptAsync("water at 16 C today", 16);
        await RefusedWaterAsync("river 128 °F", "128 °F", "0 to 50 °C");
        await RefusedWaterAsync("water 17 C, sea 73 F", "17 C", "73 F");
        await RefusedWaterAsync("water at 18 C to 22 C", "18 C to 22 C");
        await RefusedWaterAsync("water at 18 C or 22", "18 C or 22");
        await RefusedWaterAsync("water at minus 2 C", "minus 2 C");
        await RefusedWaterAsync("water at 18 C below zero", "18 C below zero");
        await RefusedWaterAsync("water at 18..5 °C", "18..5 °C");
        string conflict = await InvokeAsync(2, null, ["wing", "brief", .. BriefFlags, "--water-temp", "18",
            "--prompt", "air 25 C, water 68 F"]);
        Require(conflict.Contains("water 68 F") && !conflict.Contains("air 25 C"), conflict);
    }

    private static async Task ConvertedAsync(string dir, string prompt, string original, double celsius)
    {
        string file = Path.Combine(dir, "converted.json");
        string text = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt", prompt, "--out", file]);
        var brief = JsonSerializer.Deserialize<WingDesignBrief>(await File.ReadAllTextAsync(file), JsonSerializerOptions.Web)!;
        Require(Math.Abs(brief.Water.TemperatureC - celsius) < 1e-10 &&
            brief.Water == WaterTable.At(brief.Water.TemperatureC, OperatingPoints.SaltSalinityGPerKg) &&
            text.Contains($"converted from {original}"), text.Split('\n')[0]);
        string reopened = await InvokeAsync(0, null, "wing", "strategize", "--brief", file);
        Require(reopened.Contains($"converted from {original}"), reopened.Split('\n')[0]);
    }

    private static async Task RefusedWaterAsync(string words, params string[] required)
    {
        string error = await InvokeAsync(2, null, ["wing", "brief", .. BriefFlags, "--prompt", words, "--json"]);
        string reason = JsonSerializer.Deserialize<JsonElement>(error).GetProperty("reason").GetString()!;
        Require(required.All(s => reason.Contains(s, StringComparison.OrdinalIgnoreCase)), reason);
    }

    private static async Task LegacyWaterAsync(string dir, string? prompt)
    {
        string path = Path.Combine(dir, "legacy.json");
        var brief = JsonNode.Parse(await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--json"]))!.AsObject();
        brief.Remove("waterKindDefaulted");
        brief.Remove("waterTemperatureDefaulted");
        brief["rawUserPrompt"] = prompt;
        await File.WriteAllTextAsync(path, brief.ToJsonString());
        string result = await InvokeAsync(0, null, "wing", "strategize", "--brief", path);
        Require(result.Contains("salt water at 15 C (not recorded whether you stated it)"), result.Split('\n')[0]);
    }

    private static async Task SeedSourcesAsync(string dir, bool emit)
    {
        foreach (var (name, flags, kind, temp) in new (string, string[], string, string)[]
        {
            ("default", [], "default", "default"),
            ("kind", ["--water", "salt"], "project", "default"),
            ("temp", ["--temp-c", "15"], "default", "project"),
            ("both", ["--water", "salt", "--temp-c", "15"], "project", "project")
        })
        {
            string path = Path.Combine(dir, name + ".cfdw.json");
            var seed = JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(0, null,
                ["seed", "--preset", "wingfoil-surf", "--acknowledge-flagged", "--out", path, .. flags]));
            string[] args = emit
                ? ["cfd-run", "emit", path, "--backend", "openfoam", "--out", Path.Combine(dir, name), "--speed", "7", "--json"]
                : ["optimize", "preview", path, "--spec", "{}"];
            var output = new StringWriter();
            int exit = await Cli.RunAsync(args, output, default, new AnalysisHost(new ProductWingMethod(), WaterTable.At));
            Require(exit == 0, output.ToString());
            var result = JsonSerializer.Deserialize<JsonElement>(output.ToString());
            var source = emit ? result : result.GetProperty("waterSource");
            string? salinity = source.GetProperty(emit ? "salinitySource" : "salinity").GetString();
            string? temperature = source.GetProperty(emit ? "temperatureSource" : "temperature").GetString();
            Require(salinity == kind && temperature == temp && ReadWater(result) == ReadWater(seed),
                $"{name} seed: salinitySource={salinity}, temperatureSource={temperature}");
        }
    }

    private static async Task InheritedAsync(string dir, bool sweep)
    {
        string path = await SaveWarmProjectAsync(dir);
        WaterRecord? selected = null;
        var host = new AnalysisHost(new ProductWingMethod(), (t, s) => selected = WaterTable.At(t, s));
        foreach (var (water, temp, salt) in new[]
        {
            ("{}", 22, 0.0), ("""{"temperatureC":18}""", 18, 0.0),
            ("""{"salinityGPerKg":35.16504}""", 22, OperatingPoints.SaltSalinityGPerKg)
        })
        {
            var spec = JsonNode.Parse(sweep ? """{"speedsMs":[7],"anglesDeg":[3]}""" : """{"speed":7,"alphaDeg":3}""")!;
            if (water != "{}") spec["water"] = JsonNode.Parse(water);
            string[] args = sweep ? ["sweep", "preview", path, "--grid", spec.ToJsonString()] : ["analyse", path, "--op", spec.ToJsonString()];
            var output = new StringWriter();
            int exit = await Cli.RunAsync(args, output, default, host);
            Require(exit == 0, output.ToString());
            Require(selected == WaterTable.At(temp, salt), $"Selected {selected?.TemperatureC} C, salinity {selected?.SalinityGPerKg}");
            var result = JsonSerializer.Deserialize<JsonElement>(output.ToString());
            if (sweep)
                Require(result.GetProperty("cases")[0].GetProperty("q").GetDouble() == 0.5 * selected!.Rho * 7 * 7, "Wrong sweep q");
            else
                Require(ReadWater(result.GetProperty("run")) == selected, "Wrong run water");
        }
    }

    private static WaterRecord ReadWater(JsonElement receipt) =>
        receipt.GetProperty("water").Deserialize<WaterRecord>(JsonSerializerOptions.Web)!;

    private static async Task WaterFilesAsync(string dir)
    {
        string file = Path.Combine(dir, "brief.json"), strategy = Path.Combine(dir, "strategy.json");
        foreach (string kind in new[] { "salt", "fresh" })
        {
            var expected = WaterTable.At(22, kind == "fresh" ? 0 : OperatingPoints.SaltSalinityGPerKg);
            string[] flags = [.. BriefFlags, "--water", kind, "--water-temp", "22"];
            string text = await InvokeAsync(0, null, ["wing", "brief", .. flags, "--out", file]);
            Require(text.Contains($"{kind} water at 22 C"), text);
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file));
            var brief = doc.RootElement.Deserialize<WingDesignBrief>(JsonSerializerOptions.Web)!;
            Require(brief.Water == expected, $"Wrong ITTC row for {kind}");
            var point = brief.OperatingTargets[0];
            double q = 0.5 * expected.Rho * point.SpeedMps * point.SpeedMps;
            double sigma = (DisciplinePresets.StandardAtmospherePa + expected.Rho * GoalStateVersion.StandardGravity * brief.DepthM - expected.Pv) / q;
            Require(point.DynamicPressurePa == q && Math.Abs(point.CavitationNumberSigma - sigma) < 1e-10 &&
                point.EstimatedReRoot == point.SpeedMps * brief.EstimatedRootChordM / expected.Nu, "Water lost in q, sigma or Re");
            string heading = await InvokeAsync(0, null, "wing", "strategize", "--brief", file, "--out", strategy, "--candidates", "2");
            Require(heading.Contains($"{kind} water at 22 C") && !heading.Contains("not recorded whether"), heading);
            Require((await InvokeAsync(0, null, "wing", "explain", strategy)).Contains($"{kind} water at 22 C"), "Explanation lost water");
            string report = await InvokeAsync(0, null, "wing", "goal-seek", "--strategy", strategy, "--max-evals", "2");
            Require(report.Contains($"{kind} water at 22 C"), report);
            await InvokeAsync(2, null, "wing", "strategize", "--brief", file, "--water", kind);
        }
    }

    private static async Task MissedLimitAsTypedAsync(string dir)
    {
        string report = await InvokeAsync(0, null, "wing", "goal-seek", "--discipline", "surf", "--load-n", "980", "--speeds-kn", "15,20", "--prompt", "span under 950 mm, root chord under 60.125 mm", "--max-evals", "2", "--out-dir", dir);
        Require(report.Contains("Outside your constraints: root chord ", StringComparison.Ordinal) && report.Contains("you asked for under 60.125 mm.", StringComparison.Ordinal), report);
    }

    private static async Task WaterStoredAsync(string dir)
    {
        string file = Path.Combine(dir, "stored.json");
        var brief = JsonNode.Parse(await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--json"]))!;
        await File.WriteAllTextAsync(file, brief.ToJsonString());
        await InvokeAsync(2, null, "wing", "strategize", "--brief", file, "--prompt", "fresh water at 22 °C");
        brief["water"]!["temperatureC"] = 22;
        await File.WriteAllTextAsync(file, brief.ToJsonString());
        await InvokeAsync(2, null, "wing", "strategize", "--brief", file);
    }

    private static async Task WaterPromptAsync(string dir)
    {
        foreach (string words in new[] { "22 degrees salt water", "fresh water at 22 °C" })
        {
            var expected = WaterTable.At(22, words.StartsWith("fresh") ? 0 : OperatingPoints.SaltSalinityGPerKg);
            var brief = JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags, "--prompt", words, "--json"]));
            Require(ReadWater(brief) == expected, words);
            Require(StudioBriefExtractor.ExtractFromPlainText(words).Document.Water.Temp.Value == 22, "Studio: " + words);
        }
        string text = await InvokeAsync(0, null, ["wing", "brief", .. BriefFlags]);
        Require(text.Contains("default") && text.Contains("salt water at 15 C"), text);
        await InvokeAsync(2, null, ["wing", "brief", .. BriefFlags, "--water-temp", "51"]);
        await InvokeAsync(2, null, ["wing", "brief", .. BriefFlags, "--water", "brine"]);
    }

    private static async Task WaterPreviewAsync(string dir)
    {
        await SeedAsync(dir);
        var engine = new Replay();
        var preview = JsonSerializer.Deserialize<JsonElement>(await CouncilAsync(dir, engine, 0, "--water", "fresh", "--water-temp", "22", "--json"));
        Require(engine.Brief?.Water == WaterTable.At(22, 0) && ReadWater(preview) == engine.Brief.Water, "Preview and council disagree");
    }

    private static async Task<string> SaveWarmProjectAsync(string dir)
    {
        string path = Path.Combine(dir, "water.cfdw.json");
        using (var session = new AuthoringSession())
        {
            session.Seed(new SetupSeedRequest("wingfoil-surf", Water: WaterTable.At(22, 0), AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
            using var store = new ProjectStore(session);
            var save = await store.SaveAsync(path, new SaveRequest(session.SaveImage(), null, Guid.NewGuid().ToString("D")));
            Require(save.Code == "OK", save.Code);
        }
        return path;
    }

    private static async Task WaterCaseAsync(string dir)
    {
        string path = await SaveWarmProjectAsync(dir);
        async Task<JsonElement> Emit(string name, params string[] flags) =>
            JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(0, null, ["cfd-run", "emit", path, "--backend", "openfoam",
                "--out", Path.Combine(dir, name), "--speed", "7", .. flags, "--json"]));
        var inherited = await Emit("inherited");
        var explicitCase = await Emit("explicit", "--water", "fresh", "--water-temp", "22");
        Require(inherited.GetProperty("runKey").GetString() == explicitCase.GetProperty("runKey").GetString(), "Different case for project water");
        Require(ReadWater(inherited) == WaterTable.At(22, 0), "Wrong water in case receipt");
    }

    private static async Task WaterSolveAsync(string dir)
    {
        using var session = new AuthoringSession();
        session.Seed(new SetupSeedRequest("wingfoil-surf", Water: WaterTable.At(22, 0), AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
        var parsed = StudioSolveConsole.Parse("/solve --points 15kn@3deg", out var options);
        var result = await new StudioSolveConsole().RunAsync(session, (StudioSlashCommand.Solve)parsed.Command!, options, TextWriter.Null, false, default);
        Require(result.Outcome.Succeeded && result.Outcome.ReceiptLine.Contains("fresh water at 22"), result.Outcome.ReceiptLine);
    }

    private static async Task WaterStudioAsync(string dir)
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var brief = StudioBriefExtractor.ExtractFromPlainText("90 kg rider in salt water at 22 °C").Document;
        session.RecordStudioSession(StudioRecords.FinalizeSession(new StudioSessionRecord(
            Guid.NewGuid().ToString("D"), "Water", DateTimeOffset.UtcNow,
            [StudioRecords.CreateFoilReqVersion(brief, "v1")], [], [], [], "")));
        var parsed = StudioSolveConsole.Parse("/solve --points 15kn@3deg --water fresh", out var options);
        var result = await new StudioSolveConsole().RunAsync(session, (StudioSlashCommand.Solve)parsed.Command!, options, TextWriter.Null, false, default);
        Require(result.Outcome.Succeeded && result.Outcome.ReceiptLine.Contains("fresh water at 22"), result.Outcome.ReceiptLine);
        var points = CfdWorkbench.Analysis.Optimization.OptimizationValidator.BuildDefaultOperatingPoints(session);
        Require(points.Water == WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg), "Study lost Studio water");
    }

    private static async Task WaterOptimizationAsync(string dir)
    {
        string path = await SaveWarmProjectAsync(dir);
        WaterRecord? selected = null;
        var host = new AnalysisHost(new ProductWingMethod(), (t, s) => selected = WaterTable.At(t, s));
        foreach (var (spec, temp) in new[] { ("{}", 22), ("{\"temperatureC\":18}", 18) })
        {
            var output = new StringWriter();
            int exit = await Cli.RunAsync(["optimize", "preview", path, "--spec", spec], output, default, host);
            Require(exit == 0, output.ToString());
            Require(selected == WaterTable.At(temp, 0), $"Selected {selected?.TemperatureC} C, salinity {selected?.SalinityGPerKg}");
            Require(ReadWater(JsonSerializer.Deserialize<JsonElement>(output.ToString())) == WaterTable.At(temp, 0), "Lost project water");
        }
    }

    private static Task WaterValidationAsync(string dir)
    {
        var doc = StudioBriefExtractor.ExtractFromPlainText("salt water at 22 °C").Document;
        var water = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
        var validation = FoilReq2Validator.Validate(doc);
        doc.FindObjective("cavitation_ceiling")!.Quantity!.TryToMps(out double speed);
        double expected = (DisciplinePresets.StandardAtmospherePa + water.Rho * GoalStateVersion.StandardGravity * 0.45 - water.Pv)
            / (0.5 * water.Rho * speed * speed);
        Require(validation.CavitationSigmaAtCeiling is double sigma && Math.Abs(sigma - expected) < 1e-10, "Wrong ceiling sigma");
        return Task.CompletedTask;
    }

    private static Task WaterWalkthroughAsync(string dir)
    {
        var doc = StudioBriefExtractor.ExtractFromPlainText("90 kg rider in fresh water at 22 °C, top speed 20 kn").Document;
        var input = InfeasibleParameterGriller.FromFoilReq2(doc, []);
        var plan = InfeasibleParameterGriller.BuildPlan(input);
        Require(InfeasibleParameterGriller.CompileAdjustment(input, []).RevisedRequest.Water == WaterTable.At(22, 0), "Lost revised water");
        Require(plan.ResidualNotes[0].Contains("fresh water at 22"), plan.ResidualNotes[0]);
        Require(FoilReq2Validator.Validate(doc).BaseValidation.WaterDensityKgPerM3 == WaterTable.At(22, 0).Rho, "Wrong density");
        return Task.CompletedTask;
    }

    private static Task WaterAssistantAsync(string dir)
    {
        foreach (bool? salt in new bool?[] { true, false, null })
        {
            var proposal = new SetupSeedProposal("wingfoil-surf", null, null, null, null, null, null, salt, 22, null, null, null, []);
            Require(AssistantValidators.BuildSetupSeedRequest(proposal).Water == WaterTable.At(22, salt == false ? 0 : OperatingPoints.SaltSalinityGPerKg), "Wrong seed water");
        }
        return Task.CompletedTask;
    }

    private static async Task LivePreviewAsync(string dir)
    {
        await SeedAsync(dir);
        string text = await CouncilAsync(dir, new Replay(), 0);
        Require(!text.Contains("timeout", StringComparison.OrdinalIgnoreCase) && text.Contains("No time limit is set"), "The preview promises a time limit: " + text);
        Require(text.StartsWith("Likely cost: $") && text.ReplaceLineEndings("\n").Split('\n')[1].StartsWith("At most $"), "The likely figure is not the first line: " + text);
        foreach (string needed in new[] { "No money stop is set.", "--stop-at-dollars <n>", "up to 128,000 output tokens a reply, thinking included", "up to 65,536 output tokens", "likely $", "at most $", CouncilModelTable.ReadOn })
            Require(text.Contains(needed), $"The preview does not say {needed}: {text}");
        string json = await CouncilAsync(dir, new Replay(), 0, "--json");
        var seat = JsonSerializer.Deserialize<JsonElement>(json).GetProperty("seats")[0];
        Require(!json.Contains("timeout", StringComparison.OrdinalIgnoreCase) && seat.GetProperty("outputTokensPerReply").GetInt32() == 128_000 &&
            seat.GetProperty("cost").GetProperty("highest").GetDecimal() > seat.GetProperty("cost").GetProperty("likelyHigh").GetDecimal(), json);
    }

    /// <summary>One slow stage: the engine waits until its first seat is dropped, and looks for the stage file before it goes on.</summary>
    private sealed class LiveEngine(string stageFile, bool expectFile = true) : ISkippableRigorCouncil
    {
        private readonly Replay inner = new();
        private readonly TaskCompletionSource skipped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public AssistantProviderKind? Skipped;

        public Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct) => inner.PreviewAsync(brief, seats, coordinator, seed, mode, ct);
        public IReadOnlyList<AssistantProviderKind> GetSkippableProviders(string consentId) => [];
        public bool TrySkipSeat(string consentId, AssistantProviderKind provider) { Skipped = provider; skipped.TrySetResult(); return true; }

        public async Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted, IProgress<CouncilProgressUpdate>? progress = null, CancellationToken ct = default)
        {
            CouncilProgressUpdate Update(string state, string line) => new("open", "Seat", [], null, line)
            {
                Seats = [.. accepted.Seats.Select(s => new CouncilSeatProgress(s.ProviderKind, s.ModelId.Value, state, 5, true))]
            };
            progress!.Report(Update("connecting", "Anthropic · connecting…"));
            progress.Report(Update("thinking (10 chars)", "Anthropic · thinking (10 chars)"));
            progress.Report(Update("thinking (20 chars)", "Anthropic · thinking (20 chars)"));
            await skipped.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            var fact = new CouncilFact("f1", "model-answer", "open", JsonSerializer.SerializeToElement(new { answer = "Paid for." }));
            progress.Report(Update("done", "") with { StageFacts = [fact] });
            Require(!expectFile || File.Exists(stageFile) && File.ReadAllText(stageFile).Contains("Paid for."), "The next stage began before the facts were on disk.");
            return await inner.RunAsync(accepted, progress, ct);
        }
    }

    private static async Task<(string Output, string Progress)> LiveAsync(string dir, LiveEngine engine, string outFile)
    {
        await SeedAsync(dir);
        string[] call = ["wing", "council", "--preset", "downwind", "--seed", "42", "--store", dir, "--json"];
        await WingGoalSeekVerb.RunAsync(call, TextWriter.Null, council: engine, credentials: new Credentials());
        StringWriter output = new(), progress = new();
        int exit = await WingGoalSeekVerb.RunAsync([.. call, "--confirm-packet-blake3", Hash, "--out", outFile], output, council: engine,
            credentials: new Credentials(), progress: progress, commands: new StringReader("skip 9\nskip 2\n"));
        Require(exit == 0, output.ToString() + progress);
        return (output.ToString(), progress.ToString());
    }

    private static async Task LiveProgressAsync(string dir)
    {
        string stage = Path.Combine(dir, "council.stage-1-open.json");
        var engine = new LiveEngine(stage);
        var (output, progress) = await LiveAsync(dir, engine, Path.Combine(dir, "council.json"));
        Require(engine.Skipped == AssistantProviderKind.GoogleGemini, "Number 2 is the second model of the list.");
        foreach (string needed in new[] { "No time limit is set", "2 gemini-4-carbon", "connecting", "thinking", "No model 9 in this council", "gemini-4-carbon is skipped. The others go on.", stage })
            Require(progress.Contains(needed), $"The progress does not say {needed}: {progress}");
        Require(progress.Split("· thinking").Length == 2, "A line for every token count: " + progress);
        Require(JsonSerializer.Deserialize<JsonElement>(output).GetProperty("artifactKind").GetString() == "wing-council", "Progress went into the report.");

        var console = new StringWriter();
        var seats = new[] { new CouncilSeatProgress(AssistantProviderKind.Anthropic, "claude-fable-5-2", "thinking", 75, true), new CouncilSeatProgress(AssistantProviderKind.GoogleGemini, "gemini-4-carbon", "done", null, false) };
        var consent = await engine.PreviewAsync(null!, [], AssistantProviderKind.Anthropic, 42, CouncilMode.StructuredOnly, default);
        var live = new CouncilConsole(console, engine, consent, name => name);
        live.Report(new CouncilProgressUpdate("open", "Seat", []) { Seats = seats });
        live.Tick();
        Require(console.ToString().Contains("Waiting for 1 claude-fable-5-2: thinking, 1:15") && !console.ToString().Contains("gemini-4-carbon: done"), console.ToString());
    }

    /// <summary>The words about a temperature that was not used, or that was taken as Celsius, stand on `wing council` as on `wing brief`.</summary>
    private static async Task CouncilNoticeAsync(string dir)
    {
        await SeedAsync(dir);
        string unused = await CouncilAsync(dir, new Replay(), 0, "--prompt", "water 16 C and front wing 20 C");
        Require(unused.Contains("Possible temperature not used for water: '20 C'.") && unused.Contains("Write 'water at 18 C' to state it."), unused);
        string assumed = await CouncilAsync(dir, new Replay(), 0, "--prompt", "water at 22 degrees");
        Require(assumed.Contains("' as Celsius because no scale was given."), assumed);
        string stated = await CouncilAsync(dir, new Replay(), 0, "--prompt", "water at 22 C");
        Require(!stated.Contains("Possible temperature") && !stated.Contains("as Celsius because"), stated);
    }

    /// <summary>The real store and the real engine: one process reserved and died, the next one reads what it left on disk.</summary>
    private static async Task LiveCutOffAsync(string dir)
    {
        await SeedAsync(dir);
        var profile = (await new AssistantSettingsStore(dir).LoadSettingsAsync()).Settings.Providers.Single(p => p.ProviderKind == AssistantProviderKind.Anthropic);
        var out1 = new AssistantAuditEntry("request-1", DateTimeOffset.UtcNow, AssistantArea.Setup, AssistantProposalKind.WingStrategy, AssistantProviderKind.Anthropic,
            AssistantEvalSuite.CanonicalizeEndpointOrigin(profile.EndpointUrl), profile.FrontierModelId, new string('b', 64), 9_000, "consented", "reserved", null, null, null, null) { ReservedDollars = 5.25m, CouncilRun = "r1" };
        Require(await new AssistantSettingsStore(dir).ReserveRequestCreditAsync(out1, 50), "Setup: the row was not written.");
        // No stand-in engine: the preview comes from the engine that a person gets.
        async Task<(int Exit, string Text)> Preview(params string[] more)
        {
            var writer = new StringWriter();
            int exit = await WingGoalSeekVerb.RunAsync(["wing", "council", "--preset", "downwind", "--seed", "42", "--store", dir, .. more], writer, credentials: new Credentials());
            return (exit, writer.ToString());
        }
        var (exit, text) = await Preview("--stop-at-total-dollars", "30");
        Require(exit == 0 && text.Contains("A council was cut off") && text.Contains("At most $5.25 may have been billed") && text.Contains("Never more than $24.75"), text);
        (exit, text) = await Preview("--stop-at-total-dollars", "5");
        Require(exit == 2 && text.Contains("Nothing is left"), text);
        // A damaged line in the middle: this verb counts the requests of today before the preview, and still says where and what to do.
        string path = new AssistantSettingsStore(dir).AuditPath, row = await File.ReadAllTextAsync(path);
        await File.WriteAllTextAsync(path, row[..60] + "\n" + row);
        (exit, text) = await Preview();
        Require(exit == 2 && text.Contains("WING-COUNCIL-LEDGER-UNREADABLE") && text.Contains("Line 1 ") && text.Contains("rename the file"), text);
    }

    private static async Task LiveMoneyStopAsync(string dir)
    {
        await SeedAsync(dir);
        var engine = new Replay();
        foreach (string bad in new[] { "0", "-5", "many", "1e3", "NaN" })
            Require((await CouncilAsync(dir, engine, 2, "--stop-at-dollars", bad)).Contains("WING-COUNCIL-USAGE"), bad);
        string text = await CouncilAsync(dir, engine, 0, "--stop-at-dollars", "25");
        Require(text.Contains("Never more than $25.00") && text.Contains($"--confirm-packet-blake3 {Hash} --stop-at-dollars 25"), text);
        Require((await CouncilAsync(dir, engine, 2, "--stop-at-dollars", "2")).Contains("WING-COUNCIL-STOP-TOO-LOW") && engine.Calls == 0, "Two dollars cannot carry a round.");
        await CouncilAsync(dir, engine, 0, "--stop-at-dollars", "25");
        // A confirmation without the stop is another agreement than the one that was shown.
        Require((await CouncilAsync(dir, engine, 2, "--confirm-packet-blake3", Hash)).Contains("WING-COUNCIL-CONSENT-MISMATCH") && engine.Calls == 0, "The stop was dropped.");
        await CouncilAsync(dir, engine, 0, "--stop-at-dollars", "25");
        await CouncilAsync(dir, engine, 0, "--stop-at-dollars", "25", "--confirm-packet-blake3", Hash);
        Require(engine.Calls == 1 && engine.StopAt == 25, "The engine did not get the stop.");
    }

    private static async Task LiveUnwritableAsync(string dir)
    {
        // A folder stands where the stage file belongs.
        Directory.CreateDirectory(Path.Combine(dir, "council.stage-1-open.json"));
        var (_, progress) = await LiveAsync(dir, new LiveEngine("", expectFile: false), Path.Combine(dir, "council.json"));
        Require(progress.Contains("could not be written") && File.Exists(Path.Combine(dir, "council.json")), progress);
    }

    private static async Task ConsentAsync(string dir)
    {
        await SeedAsync(dir);
        var engine = new Replay();
        string path = Path.Combine(dir, "council.json");
        await CouncilAsync(dir, engine, 2, "--confirm-packet-blake3", Hash);
        string brief = Path.Combine(dir, "brief.json");
        await InvokeAsync(0, null, "wing", "brief", "--discipline", "downwind", "--speeds-kn", "9.5,14,19.5", "--out", brief);
        await InvokeAsync(0, engine, "wing", "council", "--brief", brief, "--store", dir, "--json");
        await SeedAsync(Path.Combine(dir, "words"));
        await SeedAsync(Path.Combine(dir, "numbers"));
        const string typed = "  Round the tip.\r\n  Keep my spacing.  ";
        await InvokeAsync(0, engine, "wing", "council", "--brief", brief, "--prompt", typed, "--store", Path.Combine(dir, "words"), "--json");
        Require(engine.Brief?.RawUserPrompt == typed, "The CLI changed the designer's text.");
        Require(engine.Mode == CouncilMode.NativeSource, "Written words must ask for a native review.");
        await SeedAsync(Path.Combine(dir, "shown"));
        string offered = await InvokeAsync(0, engine, "wing", "council", "--brief", brief, "--prompt", typed, "--store", Path.Combine(dir, "shown"));
        Require(offered.Contains("Privacy edits applied. Review your outgoing words.\n>   Round the tip.\n>   Path [REDACTED_PATH] · η") ||
            offered.ReplaceLineEndings("\n").Contains("Privacy edits applied. Review your outgoing words.\n>   Round the tip.\n>   Path [REDACTED_PATH] · η"),
            "The preview does not show the outgoing words: " + offered);
        foreach (string line in new[] { "go to the other providers in this council", "e-mail addresses and phone numbers that you type are not removed",
            "does not cover full FoilDSL answers", "No earlier message is sent" })
            Require(offered.Contains(line), "The preview does not say: " + line);
        await SeedAsync(Path.Combine(dir, "shown-json"));
        var preview0 = JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(0, engine, "wing", "council", "--brief", brief, "--prompt", typed,
            "--store", Path.Combine(dir, "shown-json"), "--json"));
        Require(preview0.GetProperty("outgoingWords").GetString() == "  Round the tip.\r\n  Path [REDACTED_PATH] · η" &&
            preview0.GetProperty("privacyEditsApplied").GetBoolean() && preview0.GetProperty("disclosures").GetArrayLength() == 8, "The JSON preview hides the words.");
        string chosen = await InvokeAsync(0, engine, "wing", "council", "--brief", brief, "--prompt", typed, "--structured-only", "--store", Path.Combine(dir, "numbers"));
        Require(engine.Mode == CouncilMode.StructuredOnly && chosen.Contains("Mode: structured numbers only"), "The structured-only choice is not taken or not shown.");
        // A shape that the fixed format cannot hold is named before anything is sent, in both forms; a council that writes the source can hold it.
        foreach (string[] form in new[] { Array.Empty<string>(), ["--json"] })
            foreach (bool fixedFormat in new[] { true, false })
            {
                string folder = Path.Combine(dir, $"shape{form.Length}{fixedFormat}");
                await SeedAsync(folder);
                string said = await InvokeAsync(0, engine, ["wing", "council", "--brief", brief, "--prompt", "an ellipse", "--store", folder, .. fixedFormat ? new[] { "--structured-only" } : [], .. form]);
                Require(said.Contains("This council answers in a fixed format that cannot hold a sheared ellipse yet.") == fixedFormat && engine.Calls == 0, "The shape: " + said);
            }
        // The mode is a term of the pending preview: the same packet under the other mode is stale, and nothing is sent.
        string stale = await InvokeAsync(2, engine, "wing", "council", "--brief", brief, "--prompt", typed, "--store", Path.Combine(dir, "numbers"), "--confirm-packet-blake3", Hash);
        Require(stale.Contains("WING-COUNCIL-CONSENT-MISMATCH") && engine.Calls == 0, "A changed mode kept the consent.");
        string text = await CouncilAsync(dir, engine, 0, "--seats", "anthropic,gemini", "--coordinator", "gemini", "--out", path);
        Require(text.Contains(Hash) && text.Contains(AssistantSettings.DefaultGeminiEndpoint) && text.Contains($"The design packet is {PacketBytes:N0} bytes") &&
            text.Contains("sets no size limit") && !text.Contains("32,768") &&
            text.Contains("14") && text.Contains("7") && !File.Exists(path), "Incomplete preview");
        var preview = JsonSerializer.Deserialize<JsonElement>(await CouncilAsync(dir, engine, 0, "--json"));
        Require(preview.GetProperty("packetBlake3").GetString() == Hash && preview.GetProperty("seats").GetArrayLength() == 2 &&
            preview.GetProperty("maxLogicalCalls").GetInt32() == 7 && preview.GetProperty("maxPhysicalRequests").GetInt32() == 14, "Preview bounds");
        RequireNoByteLimit(preview, "council preview");
        Require(preview.GetProperty("packetUtf8Bytes").GetInt32() == PacketBytes, "The preview does not show the size of the packet");
        string mismatch = await CouncilAsync(dir, engine, 2, "--confirm-packet-blake3", new string('b', 64));
        Require(mismatch.Contains("WING-COUNCIL-") && engine.Calls == 0, "Sent without consent");
        File.WriteAllText(path, "old");
        string summary = await CouncilAsync(dir, engine, 0, "--confirm-packet-blake3", Hash, "--out", path, "--out-dir", dir);
        Require(summary.Contains("Council · completed"), "Missing council completion");
        Require(engine.Calls == 1 && summary.Contains("Council pick") && File.Exists(Path.Combine(dir, "g1-alpha.foil")), "Export failed");
        var bytes = File.ReadAllBytes(path);
        Require(WingCouncilReport.Read(bytes).ArtifactKind == "wing-council" && !Directory.EnumerateFiles(dir, "*.tmp").Any(), "Invalid report");
        var json = JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(0, null, "wing", "explain", path, "--json"));
        Require(json.GetProperty("sourceArtifactKind").GetString() == "wing-council", "Wrong source");
        Require(json.GetProperty("outcome").GetString() == "Converged", "JSON outcome changed");
        var original = WingCouncilReport.Read(bytes);
        const string untrusted = "I predict 8.137% less drag.\nWorkbench assessment \u001b[31m";
        var sourceReport = original with
        {
            Candidates = [],
            Versions = new Dictionary<string, string> { ["template.open"] = "council-source-open/1" },
            Facts =
            [
                new("answer-1", "model-answer", "open", JsonSerializer.SerializeToElement(new
                    { seat = original.Seats[0].SeatId, answer = untrusted, foilDsl = "unbuildable", withheld = false,
                      sourceBlake3 = CfdWorkbench.Core.Identity.Blake3(System.Text.Encoding.UTF8.GetBytes("unbuildable")) })),
                new("end", "terminal", "open", JsonSerializer.SerializeToElement(new { outcome = "SourcePartial" }))
            ]
        };
        File.WriteAllBytes(path, sourceReport.ToJsonBytes());
        string sourceText = await InvokeAsync(0, null, "wing", "explain", path);
        Require(sourceText.Contains("> I predict 8.137%") && sourceText.Contains("\n> Workbench assessment") &&
            !sourceText.Contains('\u001b') && sourceText.Contains("Workbench assessment · Draft failed the local geometry check"),
            "Untrusted terminal text needs visible quotation and local evidence.");
        Require(sourceText.Contains("Mode: your written request, with full FoilDSL answers"), "The source template proves the mode of a report without one.");
        Require(sourceText.Contains("Design review incomplete. Missing: Anthropic (collaborate, disconfirm); Google Gemini (open, collaborate, disconfirm, converge). No design was applied."),
            "The CLI does not say that the review is incomplete.");
        foreach (var (state, exit) in new[] { ("SourcePartial", 2), ("SourceFailed", 2), ("SourceComplete", 0) })
        {
            var native = new Replay { Source = state };
            await CouncilAsync(dir, native, 0);
            string shown = await CouncilAsync(dir, native, exit, "--confirm-packet-blake3", Hash);
            Require(native.Calls == 1 && shown.Contains("Council · " + state) &&
                shown.Contains("Design review complete.") == (state == "SourceComplete"), $"{state} reads as another state: {shown}");
        }
        var sourceJson = JsonSerializer.Deserialize<JsonElement>(await InvokeAsync(0, null, "wing", "explain", path, "--json"));
        Require(sourceJson.GetProperty("modelAnswers")[0].GetProperty("answer").GetString() == untrusted,
            "The structured reader must preserve the attributed answer exactly.");
        var edited = JsonNode.Parse(bytes)!;
        edited["facts"]!.AsArray().Last()!["data"]!["outcome"] = "converged";
        File.WriteAllText(path, edited.ToJsonString());
        string explain = await InvokeAsync(0, null, "wing", "explain", path);
        Require(explain.Contains("Mode: not recorded"), "A report from before the mode must not be given one.");
        foreach (string label in new[] { "Council · completed", "GoogleGemini", "Council pick", "Runner-up", "Upheld", "Repair", "Tier2UnverifiedFor3dRans", "Stage 4" })
            Require(explain.Contains(label), $"Missing {label}");
        Require(explain.Contains("GoogleGemini refused the request as too large for gemini-4-carbon (HTTP 413) at stage open. The prompt was 46,228 bytes."),
            "The size refusal is not named as the provider's: " + explain);
        var bare = edited.DeepClone();
        var refusal = bare["facts"]!.AsArray().Single(f => f!["kind"]!.GetValue<string>() == "provider-size-refusal")!["data"]!.AsObject();
        refusal.Remove("httpStatus");
        refusal["promptUtf8Bytes"] = "46228";
        string barePath = Path.Combine(dir, "bare.json");
        File.WriteAllText(barePath, bare.ToJsonString());
        string? unread = null;
        try { explain = await InvokeAsync(0, null, "wing", "explain", barePath); }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException) { unread = e.Message; }
        Require(unread == null, "wing explain does not exit 0 on a size refusal without its numbers: " + unread);
        Require(explain.Contains("(HTTP Not recorded) at stage open. Prompt size: Not recorded."), "Missing numbers do not read Not recorded: " + explain);
        var chunks = edited["candidates"]![1]!["foilDslBase64Chunks"]!;
        string chunk = chunks[0]!.GetValue<string>();
        chunks[0] = (chunk[0] == 'A' ? "B" : "A") + chunk[1..];
        File.WriteAllText(path, edited.ToJsonString());
        Require((await InvokeAsync(2, null, "wing", "explain", path, "--candidate", "g1-alpha")).Contains("WING-ARTIFACT-TAMPERED"), "Hidden tamper");
        await CouncilAsync(dir, engine, 2, "--confirm-packet-blake3", Hash);
        Require(engine.Calls == 1, "Consent reused");
    }

    /// <summary>No member of a preview reads as a byte limit: the app has none (Ruling 399).</summary>
    internal static void RequireNoByteLimit(JsonElement preview, string name)
    {
        var limits = preview.EnumerateObject().Select(p => p.Name).Where(n => n.StartsWith("max", StringComparison.OrdinalIgnoreCase) &&
            n.EndsWith("Bytes", StringComparison.Ordinal)).ToArray();
        Require(limits.Length == 0, $"The {name} has a byte limit: {string.Join(", ", limits)}");
    }

    private static async Task ChangedTermsAsync(string dir)
    {
        await SeedAsync(dir);
        var engine = new Replay();
        await CouncilAsync(dir, engine, 0);
        string mismatch = await CouncilAsync(dir, engine, 2, "--coordinator", "anthropic", "--confirm-packet-blake3", Hash);
        Require(mismatch.Contains("WING-COUNCIL-CONSENT-MISMATCH") && engine.Calls == 0, "Changed coordinator sent");
        await CouncilAsync(dir, engine, 0);
        await SeedAsync(dir, "https://changed.example");
        mismatch = await CouncilAsync(dir, engine, 2, "--confirm-packet-blake3", Hash);
        Require(mismatch.Contains("WING-COUNCIL-CONSENT-MISMATCH") && engine.Calls == 0, "Changed origin sent");
        engine.Cancel = true;
        string path = Path.Combine(dir, "partial.json");
        await CouncilAsync(dir, engine, 0);
        await CouncilAsync(dir, engine, 130, "--confirm-packet-blake3", Hash, "--out", path);
        Require(WingCouncilReport.Read(File.ReadAllBytes(path)).Candidates.Count == 0, "Lost sealed partial report");
    }

    private static async Task AmbiguousAsync(string dir)
    {
        await SeedAsync(dir);
        var engine = new Replay();
        await CouncilAsync(dir, engine, 0);
        var conflict = await CouncilAsync(dir, engine, 2, "--coordinator", "anthropic");
        Require(conflict.Contains("WING-COUNCIL-CONSENT-MISMATCH"), "Ambiguous preview accepted");
        await CouncilAsync(dir, engine, 2, "--coordinator", "anthropic", "--confirm-packet-blake3", Hash);
        await CouncilAsync(dir, engine, 2, "--confirm-packet-blake3", Hash);
        Require(engine.Calls == 0, "Conflicting previews authorized a run");
        await CouncilAsync(dir, engine, 0);
    }

    private static async Task BoundsAsync(string dir)
    {
        string path = Path.Combine(dir, "large.json");
        File.WriteAllBytes(path, new byte[WingGoalSeekVerb.MaxJsonBytes + 1]);
        await InvokeAsync(5, null, "wing", "explain", path);
        await InvokeAsync(5, null, "wing", "council", "--brief", path, "--store", dir);
        string link = Path.Combine(dir, "junction");
        string target = Directory.CreateDirectory(Path.Combine(dir, "target")).FullName;
        Require(TestLinks.TryDirectoryLink(link, target), "Junction unavailable");
        try
        {
            string linked = Path.Combine(link, "report.json");
            File.WriteAllText(Path.Combine(target, "report.json"), "{}");
            await InvokeAsync(5, null, "wing", "explain", linked);
            await SeedAsync(dir);
            var engine = new Replay();
            await CouncilAsync(dir, engine, 0);
            await CouncilAsync(dir, engine, 5, "--confirm-packet-blake3", Hash, "--out", linked);
            Require(engine.Calls == 0, "Unsafe output reached dispatch");
        }
        finally { Directory.Delete(link); }
    }

    private static async Task CompositionAsync(string dir)
    {
        await SeedAsync(dir);
        var hasEngine = typeof(OfflineWingStrategist).Assembly.GetType("CfdWorkbench.Analysis.WingDesign.MultiModelRigorCouncil") != null;
        string result = await InvokeAsync(hasEngine ? 0 : 2, null, new Credentials(), "wing", "council", "--preset", "downwind", "--store", dir, "--json");
        Require(result.Contains(hasEngine ? "packetBlake3" : "WING-COUNCIL-UNAVAILABLE"), "Unexpected default engine resolution");
    }

    // Not ASCII, so a count of characters is not the count of UTF-8 bytes.
    private const string PacketText = "{\"sessionContext\":{},\"userPrompt\":\"  Round the tip.\\r\\n  Path [REDACTED_PATH] · η\"}";
    private static readonly int PacketBytes = System.Text.Encoding.UTF8.GetByteCount(PacketText);

    private sealed class Replay : IMultiModelRigorCouncil
    {
        public int Calls;
        public bool Cancel;
        public string? Source;
        public decimal? StopAt;
        public CouncilMode? Mode;
        public WingDesignBrief? Brief;

        public Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief input, IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct)
        {
            Brief = input;
            return Task.FromResult(new CouncilBatchConsent("test", new(PacketText, Hash, "brief", seed), seats, coordinator,
                new Dictionary<string, string> { ["open"] = "1" }, (CouncilMode)(Mode = mode)!));
        }

        public Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted, IProgress<CouncilProgressUpdate>? progress = null, CancellationToken ct = default)
        {
            Require(accepted.Accepted && accepted.Packet.Seed == 42, "Wrong acceptance");
            Calls++;
            StopAt = accepted.StopAtDollars;
            var seats = accepted.Seats.Select((s, i) => new CouncilSeatSnapshot($"seat-{i}", s.ProviderKind.ToString(),
                s.EndpointOrigin, s.ModelId.Value, s.ReceiptId, s.EvaluatedAtUtc, s.ProviderKind == accepted.CoordinatorProvider,
                s.DailyRequestCap, s.DailyUsedUtc)).ToArray();
            if (Source != null)
            {
                string[] stages = Source == "SourceFailed" ? [] : Source == "SourcePartial" ? ["open"]
                    : ["open", "collaborate", "disconfirm", "converge"];
                var answers = stages.SelectMany(stage => seats.Take(stage == "converge" ? 1 : seats.Length).Select(seat =>
                    new CouncilFact($"{stage}-{seat.SeatId}", "model-answer", stage, JsonSerializer.SerializeToElement(new
                        { seat = seat.SeatId, answer = "A view.", foilDsl = "", withheld = false, sourceBlake3 = (string?)null }))));
                return Task.FromResult(new WingCouncilReport("run", "test", Hash, "brief", 42,
                    new Dictionary<string, string> { ["template.open"] = "council-source-open/1" }, seats, [],
                    [.. answers, new("end", "terminal", "open", JsonSerializer.SerializeToElement(new { outcome = Source }))]));
            }
            var rows = new List<CouncilCandidateLedgerRow>();
            if (!Cancel)
            {
                // Replay two real foils without running catalog strategy generation in the CLI harness.
                foreach (var bytes in new[] { Cli.ExampleBytes(), FoilSource.NewDefault() })
                {
                    string id = rows.Count == 0 ? "alpha" : "beta";
                    rows.Add(new(id, [seats[rows.Count].SeatId], WingReportModels.ChunkBytes(bytes),
                        Identity.Blake3(bytes), FoilSource.Parse(bytes).SurfaceHash!, Slug: "g1-" + id));
                }
            }
            CouncilFact[] facts = [
                new("1", "candidate", "open", JsonSerializer.SerializeToElement(new { })),
                new("2", "repair", "disconfirm", JsonSerializer.SerializeToElement(new { candidate = "g1:alpha", child = "g2:alpha" })),
                new("3", "adjudication", "converge", JsonSerializer.SerializeToElement(new { finding = "F1", verdict = "Upheld", accepted = true })),
                new("5", "provider-size-refusal", "open", JsonSerializer.SerializeToElement(new { seat = "seat-1", provider = "GoogleGemini",
                    modelId = "gemini-4-carbon", httpStatus = 413, providerCode = "Not recorded", promptUtf8Bytes = 46_228 })),
                new("4", "terminal", "converge", JsonSerializer.SerializeToElement(new { outcome = Cancel ? "Cancelled" : "Converged",
                    pick = Cancel ? null : "g1:alpha", runnerUp = Cancel ? null : "g1:beta" }))];
            return Task.FromResult(new WingCouncilReport("run", "test", Hash, "brief", 42, accepted.TemplateVersions, seats, rows, facts));
        }
    }
}
