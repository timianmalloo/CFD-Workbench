using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave-4 FR-195 Desktop UI tests for multi-provider <see cref="AssistantSettingsDialog"/> (Anthropic, OpenAI-compatible,
/// Google Gemini, Council Roster, Coordinator picker, future-version read-only) and Studio <c>/wing council</c>
/// (<see cref="CouncilConsentCard"/>, 4-stage streaming progress, <see cref="CouncilConvergenceCard"/>,
/// <c>/wing council stop</c> &lt; 2 s cancel, DATA-E tamper refusal, Preview -&gt; Promote -&gt; Undo, copy hygiene, and scaling).
/// Uses <c>WaitIdle</c> / <see cref="Dispatcher.UIThread"/> exclusively (zero raw sleeps, zero settle-only notes).
/// </summary>
public static class StudioWingCouncilTests
{
    private static readonly Regex Lab01Banned = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Fr020InternalId = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static void Run()
    {
        DesktopChecks.Check(
            "StudioDesktop_WingCouncil_SettingsMultiProvider_GeminiFrontierValidation_CouncilRosterAndFutureVersionReadOnly",
            CheckSettingsMultiProviderAndCouncilRoster);
        DesktopChecks.Check(
            "StudioDesktop_WingCouncil_ZeroPreConsent_EscAndHeadingEnter_FourStageStreamingAndConvergenceCard",
            CheckZeroPreConsentStreamingConvergencePromoteUndoAndHygiene);
        DesktopChecks.Check(
            "StudioDesktop_WingCouncil_DegradedQuorum_LeanSkip_AllVetoed_CancelUnder2s_AndDataETamperRefusal",
            CheckDegradedAllVetoedCancelUnder2sAndTamperRefusal);
        DesktopChecks.Check(
            "StudioDesktop_WingCouncil_RealEngineSchemaProjection_5ParamCtorReflection_AndHighContrastCards",
            CheckRealEngineSchemaReflectionAndHighContrastCards);
        DesktopChecks.Check(
            "StudioDesktop_AssistantSettings_EvalQuotaAndAuthBannerHeadings_AndDeduplicatedCaseDiagnostics",
            CheckEvalQuotaAndAuthBannerHeadingsAndDeduplication);
        DesktopChecks.Check(
            "StudioDesktop_WingCouncil_DefaultEndToEndBriefLoop_SessionAutoApprove_LiveConsole_AndSkipSlowSeat",
            CheckDefaultEndToEndBriefLoopSessionAutoApproveAndLiveConsole);
        DesktopChecks.Check(
            "StudioDesktop_WingCouncil_ShowPacket_PreservesRawMultiLineWaveWingfoilPrompt_AndInfeasibleGrillOtherOverride",
            CheckShowPacketPreservesRawWaveWingfoilPromptAndGrillOverride);
        DesktopChecks.Check("StudioDesktop_WingCouncil_DesignerTextNeverRunsTheRecipeLoop", CheckDesignerTextNeverRunsRecipeLoop);
        DesktopChecks.Check("StudioDesktop_WingCouncil_RestoredSessionKeepsTheWordsWhole", CheckRestoredSessionKeepsWords);
        DesktopChecks.Check("StudioDesktop_WingCouncil_MoneyStopIsATermOfTheCard", CheckMoneyStopOnTheCard);
        DesktopChecks.Check("StudioDesktop_WingCouncil_ADamagedRecordSaysWhereAndWhatToDo", CheckDamagedRecord);
        DesktopChecks.Check("StudioDesktop_WingCouncil_NativeConsentNeedsItsOwnApproval", CheckNativeConsentNeedsApproval);
        foreach (string act in new[] { "/wing run --taper 0.3", "/wing --discipline surf --mass-kg 80 --speeds-kn 9,14,19", "/wing council --discipline surf --mass-kg 80" })
            DesktopChecks.Check("StudioDesktop_WingCouncil_NumbersKeepTheWords_" + act[1..].Replace(' ', '_'), () => CheckNumbersKeepWords(act));
        DesktopChecks.Check("StudioDesktop_WingCouncil_NumbersKeepTheWords_brief_and_strategize", CheckBriefByFlagsKeepsWords);
        DesktopChecks.Check("StudioDesktop_WingCouncil_StoredWordsAreTheLiveWords_AfterEachAct", CheckStoredWordsAfterEachAct);
    }

    private const string WordsBrief = "  Design a downwind wing for an 85 kg rider with 11 kg kit, speeds 10, 16, 22 kn, max span 1050 mm, " +
        "area 1050 cm2.\r\n    Round the leading tip corner.  \r\n";

    /// <summary>Studio counts the requests of today before the preview. A damaged line there must not read as "no model".</summary>
    private static void CheckDamagedRecord()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "studio-ledger-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new CfdWorkbench.Persistence.Assistant.AssistantSettingsStore(dir);
            InGreenfieldStudio((controller, studio) =>
            {
                SeedThreeEvaluatedProviders(controller.Assistant);
                File.WriteAllText(store.AuditPath, "{\"requestId\":\"half\n");
                var run = Wait(studio.ExecuteCommandAsync("/wing council --discipline surf --mass-kg 80"));
                StudioDesktopTests.WaitIdle(controller, studio);
                string shown = string.Join("\n", studio.StreamEntries.Select(e => e.Summary)) + "\n" + run.ReceiptLine;
                Require(!run.Succeeded && shown.Contains("Line 1 of the record", StringComparison.Ordinal) && shown.Contains("rename the file", StringComparison.Ordinal), shown);
            }, store);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    /// <summary>The person's own limit in dollars is part of what is approved, also after another choice of models.</summary>
    private static void CheckMoneyStopOnTheCard() => InGreenfieldStudio((controller, studio) =>
    {
        SeedThreeEvaluatedProviders(controller.Assistant);
        AssistantProviderKind[] kinds = [AssistantProviderKind.Anthropic, AssistantProviderKind.OpenAiCompatible, AssistantProviderKind.GoogleGemini];
        CouncilSeatSpec[] seats = [.. kinds.Select(k => CouncilSeatSpec.Resolve(controller.Assistant.CurrentSettings, k, 0))];
        var consent = new CouncilBatchConsent("money", new CouncilContextPacket("{}", new string('a', 64), "brief", 42), seats, kinds[0],
            new Dictionary<string, string> { ["open"] = "1.0" }, CouncilMode.StructuredOnly);
        var card = new CouncilConsentCard(consent, [], () => { }, () => { },
            inSituSeatOptions: [.. seats.Select(s => new CouncilInSituSeatOption(s.ProviderKind, s.ProviderKind.ToString(), s, true))],
            onRebindSeats: (chosen, lead) => consent with { Seats = chosen, CoordinatorProvider = lead });
        var window = new Window { Content = card, Width = 720, Height = 680 };
        window.Show();
        DrainUi(window);
        try
        {
            string likely = card.LikelyCostText.Text!;
            Require(likely.StartsWith("Likely cost: $", StringComparison.Ordinal) && card.HighestCostText.Text!.StartsWith("At most $", StringComparison.Ordinal) &&
                card.StopText.Text!.StartsWith("No money stop is set.", StringComparison.Ordinal) && card.CurrentConsent.StopAtDollars == null && card.ApproveButton.IsEnabled, "The stop is not off by default: " + likely);
            card.StopBox.Text = "25";
            DrainUi(window);
            Require(card.CurrentConsent.StopAtDollars == 25 && card.StopText.Text!.StartsWith("Never more than $25.00", StringComparison.Ordinal), "The typed stop is not in the terms.");
            card.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Name == "CouncilSeatCheck_OpenAiCompatible").IsChecked = false;
            DrainUi(window);
            Require(card.CurrentConsent is { StopAtDollars: 25, Seats.Count: 2 } && card.LikelyCostText.Text != likely, "Another choice of models dropped the stop or kept the old cost.");
            card.StopBox.Text = "2";
            DrainUi(window);
            Require(!card.ApproveButton.IsEnabled && card.StopText.Text!.Contains("cannot carry the first round"), "An amount that one round can pass lets the run go.");
            card.StopBox.Text = "a lot";
            DrainUi(window);
            Require(!card.ApproveButton.IsEnabled && card.StopText.Text!.StartsWith("Type an amount", StringComparison.Ordinal), "A limit that cannot be read lets the run go.");
            card.StopBox.Text = "";
            DrainUi(window);
            Require(card.ApproveButton.IsEnabled && card.CurrentConsent.StopAtDollars == null, "An empty field is no stop.");
        }
        finally { window.Close(); }
    });

    private static void CheckNativeConsentNeedsApproval() => InGreenfieldStudio((controller, studio) =>
    {
        SeedThreeEvaluatedProviders(controller.Assistant);
        studio.MultiModelRigorCouncil = new FailedReviewCouncil();
        studio.IsCouncilSessionAutoApproveEnabled = true;
        Wait(studio.ExecuteCommandAsync(WordsBrief));
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(studio.IsCouncilConsentPending && !studio.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Any(),
            "A native request was sent without its own approval.");
    });

    /// <summary>Numbers change the numbers. The words stay, the mode stays, and without a council the choice is offered again.</summary>
    private static void CheckNumbersKeepWords(string act) => InGreenfieldStudio((controller, studio) =>
    {
        Wait(studio.ExecuteCommandAsync("/wing brief " + SlashWords));
        double load = studio.ActiveWingBrief!.LoadN, taper = studio.ActiveWingBrief.EstimatedTaper;
        var run = Wait(studio.ExecuteCommandAsync(act));
        StudioDesktopTests.WaitIdle(controller, studio);
        string words = JsonSerializer.Serialize(studio.ActiveWingBrief?.RawUserPrompt);
        Require(controller.Inspection is null && studio.ActiveWingGoalSeek is null,
            $"{act} ran the recipe loop: words now {words}, outcome {run.CommandKind} {run.ReceiptLine}");
        Require(studio.ActiveWingBrief?.RawUserPrompt == SlashWords, $"{act} dropped the words: {words}");
        Require(studio.ActiveWingBrief!.LoadN != load || studio.ActiveWingBrief!.EstimatedTaper != taper, $"{act} did not change the numbers.");
        Require(!run.Succeeded && run.RefusalCode is "WING-DESIGNER-TEXT-NEEDS-COUNCIL" && run.RepairCommand == act + " --structured-only", $"{act}: {run}");
    });

    private static void CheckBriefByFlagsKeepsWords() => InGreenfieldStudio((controller, studio) =>
    {
        // The Optimize pane applies a tradeoff with these same three commands.
        Wait(studio.ExecuteCommandAsync("/wing brief " + SlashWords));
        Require(Wait(studio.ExecuteCommandAsync("/wing brief --discipline surf --mass-kg 80 --taper 0.4")).Succeeded, "Setup: brief by flags");
        Require(studio.ActiveWingBrief?.RawUserPrompt == SlashWords && studio.ActiveWingBrief.EstimatedTaper == 0.4,
            $"/wing brief with flags alone: words now {JsonSerializer.Serialize(studio.ActiveWingBrief?.RawUserPrompt)}");
        var recipe = Wait(studio.ExecuteCommandAsync("/wing strategize"));
        Require(recipe.RefusalCode == "WING-DESIGNER-TEXT-NEEDS-COUNCIL" && studio.ActiveWingStrategy is null &&
            recipe.RepairCommand == "/wing strategize --structured-only", $"/wing strategize set the words aside: {recipe}");
        Require(Wait(studio.ExecuteCommandAsync(recipe.RepairCommand)).Succeeded && studio.ActiveWingStrategy is not null &&
            studio.ActiveWingBrief?.RawUserPrompt == SlashWords, "The named choice runs the recipe and keeps the words.");
        // New words name what they replace.
        Wait(studio.ExecuteCommandAsync("/wing brief 95kg rider, round the trailing tip corner"));
        Equal("95kg rider, round the trailing tip corner", studio.ActiveWingBrief?.RawUserPrompt);
    });

    private const string SlashWords = "90kg rider, span under 940 mm, round the leading tip corner";
    private const string OtherGoal = "Keep the moustache tip flip";
    // Each act that touches the words, or that a reader of the stored turns could take for new words.
    private static readonly (string Name, string Starts, Action<WorkbenchController, StudioWorkspaceView> Acts)[] RestoredActs =
    [
        ("words_by_command", SlashWords, (_, _) => { }),
        ("typed_words_on_an_open_wing", OpenWingWords, (_, studio) => Wait(studio.ExecuteCommandAsync(OpenWingWords))),
        ("an_edit_of_the_open_wing", SlashWords, (_, studio) => Wait(studio.ExecuteCommandAsync("increase the span to 900 mm for a 70 kg rider"))),
        ("numbers_by_brief", SlashWords, (_, studio) => Wait(studio.ExecuteCommandAsync("/wing brief --mass-kg 80"))),
        ("numbers_by_run", SlashWords, (_, studio) => Wait(studio.ExecuteCommandAsync("/wing run --taper 0.3"))),
        ("numbers_by_the_short_form", SlashWords, (_, studio) => Wait(studio.ExecuteCommandAsync("/wing --discipline surf --mass-kg 80"))),
        ("the_structured_choice", SlashWords, (_, studio) => Wait(studio.ExecuteCommandAsync("/wing strategize --structured-only"))),
        ("refused_words", SlashWords, (_, studio) => Require(!Wait(studio.ExecuteCommandAsync("/wing brief 80kg rider in sea water at -5 °C")).Succeeded, "Setup: refusal")),
        ("new_words", "95kg rider, round the trailing tip corner", (_, studio) =>
        {
            Wait(studio.ExecuteCommandAsync("/wing brief 95kg rider, round the trailing tip corner"));
            Wait(studio.ExecuteCommandAsync("/wing brief --mass-kg 80"));
        }),
        ("a_question", SlashWords, (_, studio) => Wait(studio.ExecuteCommandAsync("what was the last decision"))),
        ("a_clarification", SlashWords + "\nClarification (", (controller, studio) =>
        {
            studio.SetUxState(StudioUxState.Grilling);
            StudioDesktopTests.WaitIdle(controller, studio);
            Wait(studio.ExecuteCommandAsync("soft and playful, 12 kn"));
            studio.SetUxState(StudioUxState.Candidate);
        }),
        ("another_goal", SlashWords + "\n\nAdditional designer goal/criterion override:\n" + OtherGoal, (controller, studio) =>
        {
            Wait(studio.ExecuteCommandAsync("/grill"));
            StudioDesktopTests.WaitIdle(controller, studio);
            Need<TextBox>(studio, "GrillGlobalOtherInput").Text = OtherGoal;
            StudioDesktopTests.WaitIdle(controller, studio);
            Click(Need<Button>(studio, "GrillApplyRerunButton"));
            Wait(studio.ActiveAdjustment);
        }),
        ("a_project_from_before_the_words_were_stored", SlashWords, (controller, studio) =>
        {
            Wait(studio.ExecuteCommandAsync("what was the last decision"));
            var session = controller.ActiveSession;
            var stored = session.ReadStudioSession()!;
            session.RecordStudioSession(StudioRecords.FinalizeSession(stored with { Turns = stored.Turns.Where(turn => turn.Kind != "brief-words").ToArray() }));
        })
    ];
    private const string OpenWingWords = "85 kg rider with 9 kg kit, cruise at 15 kn";

    /// <summary>
    /// After each act the stored session gives the words that the live one holds. One Studio runs all the acts, each from the same words,
    /// because the whole suite has a time limit; the save and the reopening of a file have their own check above.
    /// </summary>
    private static void CheckStoredWordsAfterEachAct() => InGreenfieldStudio((controller, studio) =>
    {
        Require(Wait(studio.ExecuteCommandAsync("/seed downwind")).Succeeded, "Setup: /seed");
        var wrong = new List<string>();
        foreach (var (name, starts, act) in RestoredActs)
        {
            Require(Wait(studio.ExecuteCommandAsync("/wing brief " + SlashWords)).Succeeded && studio.BriefWords == SlashWords, $"Setup: the words before {name}");
            act(controller, studio);
            StudioDesktopTests.WaitIdle(controller, studio);
            string? live = studio.BriefWords, stored = StudioWorkspaceView.RestoredWords(controller.ActiveSession.ReadStudioSession()!);
            if (live != stored || live?.StartsWith(starts, StringComparison.Ordinal) != true)
                wrong.Add($"{name}: live {JsonSerializer.Serialize(live)}, stored {JsonSerializer.Serialize(stored)}");
        }
        Require(wrong.Count == 0, string.Join("\n", wrong));
    });

    private static void CheckDesignerTextNeverRunsRecipeLoop() => InGreenfieldStudio((controller, studio) =>
    {
        SeedThreeEvaluatedProviders(controller.Assistant);
        studio.MultiModelRigorCouncil = new FailedReviewCouncil();
        Wait(studio.ExecuteCommandAsync(WordsBrief));
        StudioDesktopTests.WaitIdle(controller, studio);
        Click(studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
        var failed = Wait(studio.ActiveCouncilRunTask!);
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(!failed.Succeeded && failed.ReceiptLine.StartsWith("No valid opening answers", StringComparison.Ordinal), $"Setup: {failed}");

        // The failed review spent the day's requests: no seat has headroom any more.
        var settings = controller.Assistant.CurrentSettings;
        var saved = Wait(controller.Assistant.SaveSettingsAsync(settings with
        {
            Providers = settings.Providers.Select(p => p with { DailyRequestCap = 1 }).ToArray()
        }));
        Require(saved.Succeeded, $"Setup: {saved.Message}");

        var run = Wait(studio.ExecuteCommandAsync("/wing run"));
        StudioDesktopTests.WaitIdle(controller, studio);
        Untouched("/wing run");
        Require(!run.Succeeded && run.RefusalCode == "WING-DESIGNER-TEXT-NEEDS-COUNCIL" && run.RepairCommand == "/wing run --structured-only" &&
            run.ReceiptLine.Contains("Nothing was sent and nothing was applied.", StringComparison.Ordinal), $"/wing run: {run}");

        Require(Wait(studio.ExecuteCommandAsync("/grill")).Succeeded, "Setup: /grill");
        StudioDesktopTests.WaitIdle(controller, studio);
        StudioCommandOutcome? applied = null;
        studio.OnCommandExecuted += o => applied = o;
        Click(Need<Button>(studio, "GrillApplyRerunButton"));
        Wait(studio.ActiveAdjustment);
        StudioDesktopTests.WaitIdle(controller, studio);
        Untouched("the grill's Apply");
        Require(applied?.RefusalCode == "WING-DESIGNER-TEXT-NEEDS-COUNCIL" &&
            applied.RepairCommand?.EndsWith(" --structured-only", StringComparison.Ordinal) == true, $"The grill's Apply: {applied}");

        // That the offered choice then runs the local loop is proved by Wave6Studio_SurfBriefAndWalkthrough.
        void Untouched(string by) => Require(controller.Inspection is null && studio.ActiveWingGoalSeek is null or { Candidates.Count: 0 },
            $"A brief with designer text ran the recipe loop through {by}.");
    });

    private static void CheckRestoredSessionKeepsWords()
    {
        string folder = Directory.CreateTempSubdirectory("cfdw-words-").FullName;
        try
        {
            string path = Path.Combine(folder, "words.cfdw.json");
            InGreenfieldStudio((controller, studio) =>
            {
                SeedThreeEvaluatedProviders(controller.Assistant);
                studio.MultiModelRigorCouncil = new FailedReviewCouncil();
                Require(Wait(studio.ExecuteCommandAsync("/seed downwind")).Succeeded, "Setup: /seed");
                // An open wing takes free text as an edit, so the words enter through the new-wing request.
                Wait(studio.ExecuteCommandAsync("  Start a new wing." + WordsBrief));
                StudioDesktopTests.WaitIdle(controller, studio);
                Require(studio.ActiveWingBrief?.RawUserPrompt == "  Start a new wing." + WordsBrief, "Setup: the words did not reach the brief.");
                studio.DeclineCouncilConsent();
                Require(Wait(studio.ExecuteCommandAsync("/wing brief --mass-kg 80")).Succeeded, "Setup: a brief by numbers after the words");
                Equal("OK", Wait(controller.SaveAsync(path)).Code);
            });
            InGreenfieldStudio((controller, studio) =>
            {
                Require(Wait(controller.OpenAsync(path)) is OpenOutcome.Opened, "Setup: reopen");
                studio.BindController(controller);
                // The numbers of the last brief come back too. The words say 85 kg, so a lost brief by numbers shows as 85.
                Require(Wait(studio.ExecuteCommandAsync("/grill")).Succeeded, "Setup: /grill");
                double? rider = Need<CfdWorkbench.Desktop.Common.InfeasibleGrillCard>(studio, "StudioInfeasibleGrillCard").CurrentAdjustment?.RevisedRequest.MassKg;
                Require(rider == 80, $"The reopened session lost the numbers of the last brief: rider {rider} kg, typed 80 kg");
                Require(Wait(studio.ExecuteCommandAsync("/wing brief")).Succeeded, "Setup: /wing brief");
                Require(studio.ActiveWingBrief?.RawUserPrompt == "  Start a new wing." + WordsBrief,
                    $"The restored session changed the words: {JsonSerializer.Serialize(studio.ActiveWingBrief?.RawUserPrompt)}");
            });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    internal static void InGreenfieldStudio(Action<WorkbenchController, StudioWorkspaceView> check, IAssistantSettingsStore? store = null)
    {
        using var controller = new WorkbenchController(assistantSettingsStore: store) { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
        var studio = new StudioWorkspaceView { Width = 1024, Height = 700 };
        studio.BindController(controller);
        var window = new Window { Content = studio, Width = 1024, Height = 700 };
        window.Show();
        DrainUi(window);
        try { check(controller, studio); }
        finally { window.Close(); }
    }

    /// <summary>A native review in which no model gave a valid opening answer.</summary>
    private sealed class FailedReviewCouncil : IMultiModelRigorCouncil
    {
        private static readonly Dictionary<string, string> Templates = new() { ["open"] = "council-source-open/1" };

        public Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct)
        {
            string text = JsonSerializer.Serialize(new { userPrompt = brief.RawUserPrompt });
            return Task.FromResult(new CouncilBatchConsent("failed-review", new CouncilContextPacket(text,
                Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(text)), brief.BriefBlake3, seed), seats, coordinator, Templates, mode));
        }

        public Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted, IProgress<CouncilProgressUpdate>? progress = null,
            CancellationToken ct = default) => Task.FromResult(new WingCouncilReport("failed-run", accepted.ConsentId, accepted.Packet.PacketBlake3,
                accepted.Packet.BriefBlake3, accepted.Packet.Seed, new Dictionary<string, string> { ["template.open"] = "council-source-open/1" },
                accepted.Seats.Select((s, i) => new CouncilSeatSnapshot($"seat-{i + 1}", s.ProviderKind.ToString(), s.EndpointOrigin, s.ModelId.Value,
                    s.ReceiptId, s.EvaluatedAtUtc, s.ProviderKind == accepted.CoordinatorProvider, s.DailyRequestCap, s.DailyUsedUtc)).ToArray(), [],
                [new CouncilFact("end", "terminal", "open", JsonSerializer.SerializeToElement(new { outcome = "SourceFailed", stage = "open" }))]));
    }

    private static void CheckSettingsMultiProviderAndCouncilRoster()
    {
        var themes = new[] { ThemeVariant.Light, ThemeVariant.Dark, NativeReviewThemes.HighContrast };
        foreach (var theme in themes)
        {
            using var controller = new WorkbenchController();
            var owner = new Window { Width = 1024, Height = 700, RequestedThemeVariant = theme };
            owner.Show();
            DrainUi(owner);
            try
            {
                var dlg = new AssistantSettingsDialog(controller.Assistant)
                {
                    RequestedThemeVariant = theme
                };
                dlg.Show(owner);
                DrainUi(dlg);
                try
                {
                    // UX-MRC-6: with only 1 enabled provider (Anthropic), Council section stays hidden.
                    var councilSection = Need<Border>(dlg, "CouncilSection");
                    Require(!councilSection.IsVisible, "Council section must be hidden when fewer than 2 profiles are enabled.");

                    var providerPicker = Need<ComboBox>(dlg, "ProviderPicker");
                    Require(providerPicker.Items.Count == 4, $"ProviderPicker must list 4 providers, got {providerPicker.Items.Count}.");

                    // Enable OpenAI-compatible, Google Gemini, and xAI Grok profiles.
                    Need<CheckBox>(dlg, "OpenAiEnabledCheck").IsChecked = true;
                    DrainUi(dlg);
                    Need<CheckBox>(dlg, "GeminiEnabledCheck").IsChecked = true;
                    DrainUi(dlg);
                    Need<CheckBox>(dlg, "GrokEnabledCheck").IsChecked = true;
                    DrainUi(dlg);

                    Require(councilSection.IsVisible, "Council section must appear once >= 2 profiles are enabled.");
                    Require(Need<Grid>(dlg, "ActiveProviderRow").IsVisible, "Active provider selector must appear with >= 2 enabled profiles.");

                    // Switch to xAI Grok profile card and verify curated default + grok-4-fast non-frontier refusal.
                    Click(Need<Button>(dlg, "SelectGrokCardButton"));
                    StudioDesktopTests.WaitIdle(controller);
                    DrainUi(dlg);
                    var modelBox = Need<TextBox>(dlg, "ModelIdBox");
                    var endpointBox = Need<TextBox>(dlg, "EndpointUrlBox");
                    Require(endpointBox.Text == AssistantSettings.DefaultXaiEndpoint,
                        $"Expected default xAI Grok endpoint '{AssistantSettings.DefaultXaiEndpoint}', got '{endpointBox.Text}'.");
                    Require(modelBox.Text == FrontierModelId.DefaultFor(AssistantProviderKind.XaiGrok),
                        $"Expected curated xAI Grok frontier default 'grok-4.7', got '{modelBox.Text}'.");
                    modelBox.Text = "grok-4-fast";
                    DrainUi(dlg);
                    var fastGrokSave = Wait(dlg.SaveSettingsNowAsync());
                    DrainUi(dlg);
                    Require(!fastGrokSave.Succeeded && fastGrokSave.Code == FrontierModelId.Refusal,
                        $"Expected {FrontierModelId.Refusal} refusal for grok-4-fast, got {fastGrokSave}.");
                    modelBox.Text = FrontierModelId.DefaultFor(AssistantProviderKind.XaiGrok);
                    DrainUi(dlg);

                    // Switch to Google Gemini profile card and verify curated default + non-frontier refusal.
                    Click(Need<Button>(dlg, "SelectGeminiCardButton"));
                    StudioDesktopTests.WaitIdle(controller);
                    DrainUi(dlg);
                    Require(endpointBox.Text == AssistantSettings.DefaultGeminiEndpoint,
                        $"Expected default Gemini endpoint '{AssistantSettings.DefaultGeminiEndpoint}', got '{endpointBox.Text}'.");
                    Require(modelBox.Text == FrontierModelId.DefaultFor(AssistantProviderKind.GoogleGemini),
                        $"Expected curated Gemini frontier default 'gemini-4-carbon', got '{modelBox.Text}'.");

                    // Custom frontier model without eval receipt shows COPY-1812 notice.
                    modelBox.Text = "gemini-4-pro-custom";
                    DrainUi(dlg);
                    var customNotice = Need<TextBlock>(dlg, "CustomModelNoticeText");
                    Require(customNotice.IsVisible && customNotice.Text == AssistantCopy.CustomModelUnevaluatedNotice,
                        $"Custom unevaluated frontier ID must show COPY-1812, got '{customNotice.Text}'.");

                    // Fast model ID refused with WING-COUNCIL-NONFRONTIER and COPY-1794.
                    modelBox.Text = "gemini-2.5-flash";
                    DrainUi(dlg);
                    var fastSave = Wait(dlg.SaveSettingsNowAsync());
                    DrainUi(dlg);
                    Require(!fastSave.Succeeded && fastSave.Code == FrontierModelId.Refusal,
                        $"Expected {FrontierModelId.Refusal} refusal for fast model, got {fastSave}.");
                    Require(Need<TextBlock>(dlg, "EndpointErrorText").Text == AssistantCopy.NonFrontierModelRefusal("gemini-2.5-flash"),
                        $"Expected COPY-1794 refusal copy, got '{Need<TextBlock>(dlg, "EndpointErrorText").Text}'.");

                    // Invalid Gemini segment refused before write.
                    modelBox.Text = "gemini/bad:id";
                    DrainUi(dlg);
                    var badSegSave = Wait(dlg.SaveSettingsNowAsync());
                    Require(!badSegSave.Succeeded && badSegSave.Code == "ASSISTANT-MODEL-ID-INVALID",
                        $"Expected ASSISTANT-MODEL-ID-INVALID, got {badSegSave}.");

                    // Restore valid frontier ID; roster checkboxes stay disabled until keys + passing live eval v3.0 exist.
                    modelBox.Text = FrontierModelId.DefaultFor(AssistantProviderKind.GoogleGemini);
                    DrainUi(dlg);
                    Require(!Need<CheckBox>(dlg, "CouncilSeatGeminiCheck").IsEnabled,
                        "Google Gemini roster checkbox must stay disabled without key and eval v3.0 receipt.");
                    Require((Need<TextBlock>(dlg, "CouncilSeatGeminiNote").Text ?? "").Contains("No key", StringComparison.OrdinalIgnoreCase),
                        $"Expected missing-key setup step, got '{Need<TextBlock>(dlg, "CouncilSeatGeminiNote").Text}'.");

                    // Save keys + passing live eval v3.0 receipts for all 3 providers, refresh, and configure 3-seat council.
                    SeedThreeEvaluatedProviders(controller.Assistant);
                    Wait(dlg.RefreshFromStoreAsync());
                    DrainUi(dlg);

                    var seatAnt = Need<CheckBox>(dlg, "CouncilSeatAnthropicCheck");
                    var seatOai = Need<CheckBox>(dlg, "CouncilSeatOpenAiCheck");
                    var seatGem = Need<CheckBox>(dlg, "CouncilSeatGeminiCheck");
                    var seatGrok = Need<CheckBox>(dlg, "CouncilSeatGrokCheck");
                    Require(seatAnt.IsEnabled && seatOai.IsEnabled && seatGem.IsEnabled && seatGrok.IsEnabled,
                        "All 4 council roster checkboxes must enable once keys and live eval v3.0 receipts exist.");

                    seatAnt.IsChecked = true;
                    seatOai.IsChecked = true;
                    seatGem.IsChecked = true;
                    seatGrok.IsChecked = true;
                    DrainUi(dlg);

                    var coordPicker = Need<ComboBox>(dlg, "CoordinatorModelPicker");
                    Require(coordPicker.IsEnabled && coordPicker.Items.Count == 4,
                        $"Coordinator picker must list 4 roster members, got {coordPicker.Items.Count}.");
                    coordPicker.SelectedIndex = 3; // xAI Grok
                    DrainUi(dlg);

                    var boundText = Need<TextBlock>(dlg, "CouncilBoundText");
                    Require(boundText.IsVisible && (boundText.Text ?? "").Contains("up to 13 model calls", StringComparison.Ordinal),
                        $"Expected COPY-1808 bound line with 13 calls for 4 seats, got '{boundText.Text}'.");

                    var savedV2 = Wait(dlg.SaveSettingsNowAsync());
                    DrainUi(dlg);
                    Require(savedV2.Succeeded, $"Saving valid v2 4-provider council settings failed: {savedV2.Message}");
                    Require(controller.Assistant.CurrentSettings.CouncilRoster.Count == 4 &&
                            controller.Assistant.CurrentSettings.CoordinatorProvider == AssistantProviderKind.XaiGrok,
                        "Saved AssistantSettings v2 did not persist 4-seat roster and xAI Grok coordinator.");

                    // Busy-seat lock while a council run uses Google Gemini.
                    Click(Need<Button>(dlg, "SelectGeminiCardButton"));
                    StudioDesktopTests.WaitIdle(controller);
                    DrainUi(dlg);
                    controller.Assistant.SetCouncilBusy([AssistantProviderKind.GoogleGemini]);
                    DrainUi(dlg);
                    Require(Need<Border>(dlg, "CouncilBusyNoticeBanner").IsVisible && !Need<TextBox>(dlg, "ModelIdBox").IsEnabled,
                        "Busy council seat must display notice and disable mutations.");
                    controller.Assistant.SetCouncilBusy(null);
                    DrainUi(dlg);

                    // 150% and 200% scaling layout sanity (0 clipping on sticky footer).
                    foreach (double fontSize in new[] { 21.0, 28.0 })
                    {
                        dlg.FontSize = fontSize;
                        DrainUi(dlg);
                        var closeBtn = Need<Button>(dlg, "CloseButton");
                        var pos = closeBtn.TranslatePoint(default, dlg);
                        Require(pos is { } p && p.Y + closeBtn.Bounds.Height <= dlg.Bounds.Height + 1.0,
                            $"CloseButton clipped at FontSize={fontSize}.");
                    }

                    // Copy hygiene across settings dialog visual tree.
                    AssertCleanTextTree(dlg, $"AssistantSettingsDialog({theme})");
                }
                finally
                {
                    dlg.Close();
                }

                // Future version (version > 2) read-only banner & never-write enforcement.
                var futureSettings = controller.Assistant.CurrentSettings with { LoadedSchemaVersion = 99 };
                var futureStore = new FixedLoadSettingsStore(futureSettings);
                using var futureHub = new AssistantRuntimeHub(new InMemoryCredentialStore(), futureStore);
                var futureDlg = new AssistantSettingsDialog(futureHub) { RequestedThemeVariant = theme };
                futureDlg.Show(owner);
                Wait(futureDlg.RefreshFromStoreAsync());
                DrainUi(futureDlg);
                try
                {
                    Require(Need<Border>(futureDlg, "FutureVersionBanner").IsVisible,
                        "FutureVersionReadOnly must display read-only banner.");
                    Require(!Need<Button>(futureDlg, "SaveSettingsButton").IsEnabled &&
                            !Need<Button>(futureDlg, "SaveKeyButton").IsEnabled &&
                            !Need<TextBox>(futureDlg, "ModelIdBox").IsEnabled,
                        "FutureVersionReadOnly must disable mutation controls.");
                    var blockedSave = Wait(futureDlg.SaveSettingsNowAsync());
                    Require(!blockedSave.Succeeded && blockedSave.Outcome == "never-write" &&
                            blockedSave.Code == AssistantSettings.FutureVersionCode,
                        $"FutureVersionReadOnly save must fail closed with never-write, got {blockedSave}.");
                }
                finally
                {
                    futureDlg.Close();
                }
            }
            finally
            {
                owner.Close();
            }
        }
    }

    private static void CheckZeroPreConsentStreamingConvergencePromoteUndoAndHygiene()
    {
        using var f = new CouncilStudioFixture();
        // 0 keys -> COPY-1820 + Configure keys action
        var noKeyRes = Wait(f.Studio.ExecuteCommandAsync("/wing council"));
        f.WaitIdle();
        Require(!noKeyRes.Succeeded && noKeyRes.ReceiptLine.Contains(StudioCopy.CouncilNoKeysNotice, StringComparison.Ordinal),
            $"Expected COPY-1820 with 0 keys, got: {noKeyRes.ReceiptLine}");

        // 1 key -> COPY-1821
        f.Controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-single-123456");
        var oneKeyRes = Wait(f.Studio.ExecuteCommandAsync("/wing council"));
        f.WaitIdle();
        Require(!oneKeyRes.Succeeded && oneKeyRes.ReceiptLine.Contains(StudioCopy.CouncilOneKeyNotice, StringComparison.Ordinal),
            $"Expected COPY-1821 with 1 key, got: {oneKeyRes.ReceiptLine}");

        // Configure all 3 evaluated providers & seed real certified FoilDSL candidates from OfflineWingStrategist
        SeedThreeEvaluatedProviders(f.Controller.Assistant);
        var (pickBytes, pickHash, pickBlake3, runnerBytes, runnerHash, runnerBlake3) = f.GenerateCertifiedCandidatePair();
        var fakeEngine = new DeterministicFakeCouncil(
            pickBytes, pickHash, pickBlake3, runnerBytes, runnerHash, runnerBlake3,
            mode: FakeCouncilMode.FullConverged);
        f.Studio.MultiModelRigorCouncil = fakeEngine;

        // 1. /wing council opens CouncilConsentCard with ZERO RunAsync sends!
        var consentOutcome = Wait(f.Studio.ExecuteCommandAsync("/wing council --seed 42"));
        f.WaitIdle();
        Require(consentOutcome.Succeeded && f.Studio.IsCouncilConsentPending && fakeEngine.PreviewCalls == 1 && fakeEngine.RunCalls == 0,
            $"Zero pre-consent sends violated: preview={fakeEngine.PreviewCalls}, run={fakeEngine.RunCalls}, pending={f.Studio.IsCouncilConsentPending}");

        var consentCard = f.Studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single();
        string consentText = CollectText(consentCard);
        Require(consentText.Contains(StudioCopy.CouncilConsentHeader, StringComparison.Ordinal) &&
                consentText.Contains("https://api.anthropic.com", StringComparison.Ordinal) &&
                consentText.Contains("https://api.openai.com", StringComparison.Ordinal) &&
                consentText.Contains("https://generativelanguage.googleapis.com", StringComparison.Ordinal) &&
                consentText.Contains("gpt-6.3-astra", StringComparison.Ordinal) &&
                consentText.Contains("gemini-4-carbon", StringComparison.Ordinal) &&
                consentText.Contains("10 model calls", StringComparison.Ordinal) &&
                consentText.Contains("20 requests", StringComparison.Ordinal) &&
                consentText.Contains("The app sets no size limit.", StringComparison.Ordinal) &&
                !consentText.Contains("32,768", StringComparison.Ordinal) &&
                consentText.Contains("Packet hash b3:", StringComparison.Ordinal),
            $"Consent card missing UX-MRC-3 disclosures:\n{consentText}");

        // Show packet toggles canonical byte-exact packet text.
        Click(consentCard.ShowPacketButton);
        f.WaitIdle();
        Require(consentCard.PacketPreviewBox.IsVisible && consentCard.PacketPreviewBox.Text!.Contains("downwind", StringComparison.OrdinalIgnoreCase),
            "Show packet must reveal canonical packet preview.");
        Require(consentText.Contains($"design packet of {System.Text.Encoding.UTF8.GetByteCount(consentCard.PacketPreviewBox.Text!).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} bytes", StringComparison.Ordinal),
            $"The consent does not show the UTF-8 size of the packet that Show packet reveals:\n{consentText}");
        Click(consentCard.ShowPacketButton);
        f.WaitIdle();

        // Part C §C6: Enter on heading does nothing (0 sends); Esc triggers Not now (0 sends).
        KeyPress(consentCard.HeadingControl, Key.Enter);
        f.WaitIdle();
        Require(f.Studio.IsCouncilConsentPending && fakeEngine.RunCalls == 0,
            "Pressing Enter on CouncilConsentHeading must NEVER approve/send.");
        KeyPress(consentCard, Key.Escape);
        f.WaitIdle();
        Require(!f.Studio.IsCouncilConsentPending && fakeEngine.RunCalls == 0,
            "Pressing Escape on CouncilConsentCard must decline without sending.");

        // 2. Open consent again, Approve, and verify 4-stage streaming progress + CouncilConvergenceCard.
        Wait(f.Studio.ExecuteCommandAsync("/wing council --seed 42"));
        f.WaitIdle();
        var secondConsent = f.Studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single();
        Click(secondConsent.ApproveButton);
        Wait(f.Studio.ActiveCouncilRunTask ?? Task.CompletedTask);
        f.WaitIdle();

        Require(fakeEngine.RunCalls == 1 && !f.Studio.IsCouncilRunning && !f.Studio.IsCouncilConsentPending,
            $"Council run did not complete cleanly: runCalls={fakeEngine.RunCalls}");
        Require(fakeEngine.ReportedStages.SequenceEqual(["open", "collaborate", "disconfirm", "converge"]),
            $"Expected 4 stages reported, got: {string.Join(", ", fakeEngine.ReportedStages)}");

        var convCard = f.Studio.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Single();
        string convText = CollectText(convCard);
        Require(convText.Contains(StudioCopy.CouncilPickLabel, StringComparison.Ordinal) &&
                convText.Contains(StudioCopy.CouncilRunnerUpLabel, StringComparison.Ordinal) &&
                convText.Contains(StudioCopy.CouncilRuledOutLabel, StringComparison.Ordinal) &&
                convText.Contains(StudioCopy.CouncilGeometryCheckedChip, StringComparison.Ordinal) &&
                convText.Contains(StudioCopy.CouncilLowOrderCaveat, StringComparison.Ordinal) &&
                convText.Contains(StudioCopy.CouncilBlockingIssueLabel, StringComparison.Ordinal) &&
                convText.Contains("Designed by", StringComparison.Ordinal) &&
                convText.Contains(StudioCopy.CouncilCoiDismissalRefused, StringComparison.Ordinal),
            $"CouncilConvergenceCard missing required copy:\n{convText}");

        // Provenance drawer starts collapsed; expands to reveal Round 1..4 debate & evidence rows.
        var provPanel = Need<StackPanel>(convCard, "CouncilProvenancePanel");
        var provToggle = Need<Button>(convCard, "CouncilProvenanceToggle");
        Require(!provPanel.IsVisible, "Council debate provenance must start collapsed.");
        Click(provToggle);
        f.WaitIdle();
        Require(provPanel.IsVisible, "Council debate provenance toggle must expand the drawer.");
        string provText = CollectText(provPanel);
        Require(provText.Contains("Stage 1", StringComparison.Ordinal) &&
                provText.Contains("Stage 2", StringComparison.Ordinal) &&
                provText.Contains("Stage 3", StringComparison.Ordinal) &&
                provText.Contains("Stage 4", StringComparison.Ordinal) &&
                provText.Contains("Upheld and repaired", StringComparison.Ordinal) &&
                provText.Contains("Packet hash b3:", StringComparison.Ordinal),
            $"Expanded debate provenance missing stages/verdicts:\n{provText}");

        // LAB-01 + FR-020 copy sweep across EVERY rendered element in Studio!
        f.Studio.UpdateLayout();
        foreach (string rendered in f.Studio.CollectRenderedCopy())
        {
            Require(!Lab01Banned.IsMatch(rendered), $"LAB-01 banned term in Studio visual tree: '{rendered}'");
            Require(!Fr020InternalId.IsMatch(rendered.Replace("UTF-8", "").Replace("SHA-256", "")),
                $"FR-020 internal ID leaked in Studio visual tree: '{rendered}'");
        }

        // 1024x700 outer horizontal overflow == 0 px & 150%/200% scaling sanity.
        Require(f.Studio.StreamScrollViewer.Extent.Width <= f.Studio.StreamScrollViewer.Viewport.Width + 1.0,
            $"Horizontal overflow at 1024x700: extent={f.Studio.StreamScrollViewer.Extent.Width:F1} viewport={f.Studio.StreamScrollViewer.Viewport.Width:F1}");
        foreach (double fs in new[] { 21.0, 28.0 })
        {
            f.Studio.FontSize = fs;
            f.WaitIdle();
            Require(f.Studio.StreamScrollViewer.Extent.Width <= f.Studio.StreamScrollViewer.Viewport.Width + 1.5,
                $"Horizontal overflow at FontSize={fs}: extent={f.Studio.StreamScrollViewer.Extent.Width:F1} viewport={f.Studio.StreamScrollViewer.Viewport.Width:F1}");
        }
        f.Studio.FontSize = 14;
        f.WaitIdle();

        // 3. WingCandidatePane Preview -> /wing promote -> 1-step Undo -> Staleness guard!
        var pane = f.Studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        Wait(pane.PreviewReady);
        f.WaitIdle();
        Require(pane.Promote.IsEnabled, "Feasible council pick must enable Promote in WingCandidatePane.");

        var beforeSnap = f.Controller.ActiveSession.Snapshot();
        int revBefore = f.Controller.CurrentRevisionOrdinal;
        var promoteOutcome = Wait(f.Studio.ExecuteCommandAsync("/wing promote beta-r1"));
        f.WaitIdle();
        Require(promoteOutcome.Succeeded && promoteOutcome.MutatedGeometry &&
                f.Controller.CurrentRevisionOrdinal == revBefore + 1 &&
                f.Controller.Inspection?.Authored.Binding.SurfaceHash == pickHash,
            $"Promoting feasible council pick failed: {promoteOutcome}");

        // Editing/promoting flips CouncilConvergenceCard stale banner to visible!
        Require(Need<Border>(convCard, "CouncilStaleBanner").IsVisible,
            "CouncilConvergenceCard must show 'Out of date — wing changed' after wing revision changes.");

        // 1-step Undo restores exact prior wing revision!
        var undoOutcome = Wait(f.Studio.ExecuteCommandAsync("/undo"));
        f.WaitIdle();
        var afterUndo = f.Controller.ActiveSession.Snapshot();
        Require(undoOutcome.Succeeded && afterUndo.AcceptedId == beforeSnap.AcceptedId &&
                afterUndo.SurfaceHash == beforeSnap.SurfaceHash,
            "Single-step Undo did not restore prior wing after council promotion.");
    }

    private static void CheckDegradedAllVetoedCancelUnder2sAndTamperRefusal()
    {
        using var f = new CouncilStudioFixture();
        SeedThreeEvaluatedProviders(f.Controller.Assistant);
        var (pickBytes, pickHash, pickBlake3, runnerBytes, runnerHash, runnerBlake3) = f.GenerateCertifiedCandidatePair();

        // 1. Degraded 2-model council + lean Stage-2 skip + stand-in coordinator.
        f.Studio.MultiModelRigorCouncil = new DeterministicFakeCouncil(
            pickBytes, pickHash, pickBlake3, runnerBytes, runnerHash, runnerBlake3,
            mode: FakeCouncilMode.DegradedAndLean);
        Wait(f.Studio.ExecuteCommandAsync("/wing council --seed 42"));
        f.WaitIdle();
        Click(f.Studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
        Wait(f.Studio.ActiveCouncilRunTask ?? Task.CompletedTask);
        f.WaitIdle();

        var degradedCard = f.Studio.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Last();
        string degText = CollectText(degradedCard);
        Require(degText.Contains(StudioCopy.CouncilDegradedBadge, StringComparison.Ordinal) &&
                degText.Contains(StudioCopy.CouncilLeanRunNote, StringComparison.Ordinal) &&
                degText.Contains("coordinator role moved", StringComparison.Ordinal),
            $"Degraded/lean council card missing badges:\n{degText}");

        // 2. All-vetoed outcome -> COPY-1795 + Offline baseline + cannot promote vetoed row.
        f.Studio.MultiModelRigorCouncil = new DeterministicFakeCouncil(
            pickBytes, pickHash, pickBlake3, runnerBytes, runnerHash, runnerBlake3,
            mode: FakeCouncilMode.AllVetoed);
        Wait(f.Studio.ExecuteCommandAsync("/wing council --seed 42"));
        f.WaitIdle();
        Click(f.Studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
        Wait(f.Studio.ActiveCouncilRunTask ?? Task.CompletedTask);
        f.WaitIdle();

        var vetoCard = f.Studio.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Last();
        string vetoText = CollectText(vetoCard);
        Require(vetoText.Contains(StudioCopy.CouncilAllVetoedNotice, StringComparison.Ordinal) &&
                vetoText.Contains(StudioCopy.CouncilOfflineBaselineLabel, StringComparison.Ordinal) &&
                vetoCard.PromotePickButton is null,
            $"All-vetoed card must show COPY-1795, Offline baseline, and no pick promote button:\n{vetoText}");

        var vetoPromote = Wait(f.Studio.ExecuteCommandAsync("/wing promote beta-r1"));
        Require(!vetoPromote.Succeeded && vetoPromote.RefusalCode == "WING-INFEASIBLE",
            $"All-vetoed candidate must not be promotable, got {vetoPromote}");

        // 3. < 2 s Cancel via `/wing council stop` while StudioBusyCard is active (proves TryRejectWhileStudioBusy exemption!).
        var cancellable = new DeterministicFakeCouncil(
            pickBytes, pickHash, pickBlake3, runnerBytes, runnerHash, runnerBlake3,
            mode: FakeCouncilMode.WaitUntilCancelled);
        f.Studio.MultiModelRigorCouncil = cancellable;
        Wait(f.Studio.ExecuteCommandAsync("/wing council --seed 42"));
        f.WaitIdle();
        Click(f.Studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
        Wait(cancellable.EnteredRun.Task);
        f.WaitIdle();
        Require(f.Studio.IsCouncilRunning, "Council should be actively running before /wing council stop.");

        var cancelWatch = Stopwatch.StartNew();
        var stopOutcome = Wait(f.Studio.ExecuteCommandAsync("/wing council stop"));
        Wait(f.Studio.ActiveCouncilRunTask ?? Task.CompletedTask);
        cancelWatch.Stop();
        f.WaitIdle();

        Require(stopOutcome.Succeeded && stopOutcome.CommandKind == "wing-council-stop",
            $"/wing council stop must succeed while busy, got {stopOutcome}");
        Require(cancelWatch.Elapsed < TimeSpan.FromSeconds(2),
            $"Council cancellation exceeded 2 s budget: {cancelWatch.Elapsed.TotalMilliseconds:F0} ms");
        var cancelCard = f.Studio.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Last();
        Require(CollectText(cancelCard).Contains("Council run stopped at stage 2", StringComparison.Ordinal),
            $"Cancelled council card must display COPY-1796 with stage reached, got: {CollectText(cancelCard)}");
        Require(!f.Studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single().Promote.IsEnabled,
            "Partial cancelled council results must remain read-only.");

        // 4. DATA-E tamper refusal on council candidate promote -> COPY-1817 & session untouched!
        var sessionBefore = f.Controller.ActiveSession.Snapshot();
        var tamperedReport = f.Studio.ActiveWingGoalSeek!;
        var tamperedCandidate = tamperedReport.Candidates[0] with
        {
            Feasible = true,
            RefusalCode = null,   // offered, so the digest is what refuses it
            SourceBlake3 = new string('0', 64)
        };
        f.Studio.ReplaceWingCouncilGoalSeekForTesting(
            tamperedReport with { Candidates = [tamperedCandidate], FeasibleCount = 1 },
            f.Studio.ActiveWingCouncil!);
        var tamperRes = Wait(f.Studio.ExecuteCommandAsync($"/wing promote {tamperedCandidate.CandidateSlug}"));
        f.WaitIdle();
        Require(!tamperRes.Succeeded && tamperRes.RefusalCode == "WING-ARTIFACT-TAMPERED" &&
                tamperRes.ReceiptLine == StudioCopy.CouncilPromoteTamperRefused,
            $"Expected WING-ARTIFACT-TAMPERED with COPY-1817, got {tamperRes}");
        Require(f.Controller.ActiveSession.Snapshot().AcceptedId == sessionBefore.AcceptedId,
            "DATA-E tamper refusal must leave AuthoringSession untouched.");
    }

    private sealed class FiveParamStubCouncil(
        AssistantService assistant,
        IAssistantSettingsStore store,
        CfdWorkbench.Analysis.WingDesign.CatalogEnvelopeEvaluator? envelopes = null,
        object? measurer = null,
        object? options = null) : IMultiModelRigorCouncil
    {
        public AssistantService Assistant => assistant;
        public IAssistantSettingsStore Store => store;
        public CfdWorkbench.Analysis.WingDesign.CatalogEnvelopeEvaluator? Envelopes => envelopes;
        public object? Measurer => measurer;
        public object? Options => options;

        public Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted,
            IProgress<CouncilProgressUpdate>? progress = null, CancellationToken ct = default) =>
            throw new NotImplementedException();
    }

    private static void CheckRealEngineSchemaReflectionAndHighContrastCards()
    {
        using var f = new CouncilStudioFixture();
        SeedThreeEvaluatedProviders(f.Controller.Assistant);

        // A1: Verify TryConstructCouncilEngine binds real 5-parameter MultiModelRigorCouncil constructor signature.
        var constructed = StudioWorkspaceView.TryConstructCouncilEngine(
            typeof(FiveParamStubCouncil),
            f.Controller.Assistant,
            new CfdWorkbench.Analysis.WingDesign.CatalogEnvelopeEvaluator());
        Require(constructed is FiveParamStubCouncil stub &&
                ReferenceEquals(stub.Assistant, f.Controller.Assistant.Service) &&
                ReferenceEquals(stub.Store, f.Controller.Assistant.SettingsStore) &&
                stub.Envelopes is not null,
            "TryConstructCouncilEngine must resolve 5-parameter MultiModelRigorCouncil constructors with default trailing args.");

        // A2: Verify CouncilReportProjection.Build against exact real MultiModelRigorCouncil CouncilFact JSON schema
        // (PascalCase outcome, g{Generation}:{CandidateId} keys, receipts rows[], effective downgraded severity,
        // coordinator-succession, disposition, and adjudication vetoStands).
        var (pickBytes, pickHash, pickBlake3, runnerBytes, runnerHash, runnerBlake3) = f.GenerateCertifiedCandidatePair();
        var pickChunks = WingReportModels.ChunkBytes(pickBytes);
        var runnerChunks = WingReportModels.ChunkBytes(runnerBytes);
        var now = DateTimeOffset.UtcNow;
        var seats = new[]
        {
            new CouncilSeatSnapshot("seat-1", "Anthropic", "https://api.anthropic.com", "claude-fable-5-2", "r1", now, false, 50, 1),
            new CouncilSeatSnapshot("seat-2", "OpenAiCompatible", "https://api.openai.com", "gpt-6.3-astra", "r2", now, false, 50, 2),
            new CouncilSeatSnapshot("seat-3", "GoogleGemini", "https://generativelanguage.googleapis.com", "gemini-4-carbon", "r3", now, true, 50, 0)
        };
        var candidates = new[]
        {
            new CouncilCandidateLedgerRow("β", ["seat-2"], runnerChunks, runnerBlake3, runnerHash, Slug: "beta", Generation: 1),
            new CouncilCandidateLedgerRow("β-r1", ["seat-2"], pickChunks, pickBlake3, pickHash, ParentId: "β", Slug: "beta-r1", Generation: 2),
            new CouncilCandidateLedgerRow("γ", ["seat-3"], runnerChunks, runnerBlake3, runnerHash, Slug: "gamma", Generation: 2),
            new CouncilCandidateLedgerRow("α", ["seat-1"], runnerChunks, runnerBlake3, runnerHash, Slug: "alpha", Generation: 2)
        };
        static CouncilFact RealFact(string id, string kind, string stage, object data) =>
            new(id, kind, stage, JsonSerializer.SerializeToElement(data));
        var facts = new[]
        {
            RealFact("r-c1", "candidate", "open", new { candidate = "g2:β-r1", title = "Repaired gull glide", feasible = true }),
            RealFact("r-m1", "receipts", "disconfirm", new
            {
                candidate = "g2:β-r1",
                feasible = true,
                rows = new object[]
                {
                    new { id = "b-r1.g2.weighted-drag-ncrit2.multipoint", dimension = "drag", metric = "weighted-drag-ncrit2", value = 31.1, unit = "N", threshold = (double?)null, comparator = "none", crossed = (bool?)null },
                    new { id = "b-r1.g2.weighted-drag-ncrit4.multipoint", dimension = "drag", metric = "weighted-drag-ncrit4", value = 32.3, unit = "N", threshold = (double?)null, comparator = "none", crossed = (bool?)null },
                    new { id = "b-r1.g2.critical-speed.multipoint", dimension = "cavitation", metric = "critical-speed", value = 24.4, unit = "kn", threshold = (double?)null, comparator = "none", crossed = (bool?)null },
                    new { id = "b-r1.g2.analysis-confidence.multipoint", dimension = "confidence", metric = "analysis-confidence", value = 0.92, unit = "", threshold = 0.5, crossed = false }
                }
            }),
            RealFact("r-c2", "candidate", "collaborate", new { candidate = "g2:γ", title = "Elliptic mild anhedral", feasible = true }),
            RealFact("r-m2", "receipts", "collaborate", new
            {
                candidate = "g2:γ",
                feasible = true,
                rows = new object[]
                {
                    new { id = "g.g2.weighted-drag.multipoint", dimension = "drag", metric = "weighted-drag", value = 32.8, unit = "N", threshold = (double?)null, comparator = "none", crossed = (bool?)null },
                    new { id = "g.g2.critical-speed.multipoint", dimension = "cavitation", metric = "critical-speed", value = 23.4, unit = "kn", threshold = (double?)null, comparator = "none", crossed = (bool?)null }
                }
            }),
            // Downgraded finding: raw severity is HardVeto, effective severity is Major -> MUST NOT rule out β-r1!
            RealFact("r-f-down", "finding", "disconfirm", new
            {
                finding = "F-DOWN",
                reviewer = "seat-1",
                candidate = "g2:β-r1",
                severity = "HardVeto",
                effective = "Major",
                status = "downgraded",
                citation = "g2:β-r1/T2/roll",
                rationale = "Roll-yaw proxy cannot block."
            }),
            // Uncited finding: status == "uncited" -> marked uncited, never blocks!
            RealFact("r-f-uncited", "finding", "disconfirm", new
            {
                finding = "F-UNC",
                reviewer = "seat-1",
                candidate = "g2:γ",
                severity = "HardVeto",
                effective = "Advisory",
                status = "uncited",
                rationale = "No row cited."
            }),
            // Standing blocking issue on g2:α + COI dismissal refusal
            RealFact("r-f-block", "finding", "disconfirm", new
            {
                finding = "F-BLK",
                reviewer = "seat-2",
                candidate = "g2:α",
                severity = "HardVeto",
                effective = "HardVeto",
                citation = "g2:α/T2/top-speed/tip",
                rationale = "Negative outer-panel lift at 19.5 kn."
            }),
            RealFact("r-adj", "adjudication", "converge", new
            {
                finding = "F-BLK",
                verdict = "Dismissed",
                refusal = "WING-COUNCIL-COI-DISMISSAL",
                vetoStands = true,
                reason = "Self-dismissal refused."
            }),
            RealFact("r-succ", "coordinator-succession", "disconfirm", new { from = "seat-3", to = "seat-1" }),
            RealFact("r-d1", "disposition", "converge", new { candidate = "g2:β-r1", disposition = "pick", reason = "Lowest effective drag with clear receipts." }),
            RealFact("r-d2", "disposition", "converge", new { candidate = "g2:γ", disposition = "runner-up", reason = "Second on drag." }),
            RealFact("r-d3", "disposition", "converge", new { candidate = "g2:α", disposition = "ruled-out", reason = "Standing blocking issue on tip lift." }),
            RealFact("r-term", "terminal", "converge", new { outcome = "Converged", stage = "converge", pick = "g2:β-r1", runnerUp = "g2:γ" })
        };

        var realReport = new WingCouncilReport("real-run-1", "real-consent-1", "b3packet1234567890",
            f.Studio.ActiveWingBrief!.BriefBlake3, 42,
            new Dictionary<string, string> { ["open"] = "1.0", ["converge"] = "1.0" },
            seats, candidates, facts);
        var proj = CouncilReportProjection.Build(realReport);
        Require(proj.Outcome == "converged" &&
                proj.Pick?.CandidateKey == "g2:β-r1" &&
                proj.RunnerUp?.CandidateKey == "g2:γ" &&
                proj.RuledOut.Any(r => r.CandidateKey == "g2:α") &&
                !proj.RuledOut.Any(r => r.CandidateKey == "g2:β-r1") &&
                proj.DegradedQuorum &&
                proj.CoiDismissalRefused &&
                proj.StandInFrom?.Contains("Google Gemini", StringComparison.Ordinal) == true &&
                proj.StandInTo?.Contains("Anthropic", StringComparison.Ordinal) == true &&
                proj.Pick.DragNcrit2N == 31.1 && proj.Pick.DragNcrit4N == 32.3 && proj.Pick.VcritKn == 24.4 &&
                proj.Provenance.Any(p => p.IsUncited),
            $"Real-engine CouncilReportProjection mismatch: outcome={proj.Outcome}, pick={proj.Pick?.CandidateKey}, runner={proj.RunnerUp?.CandidateKey}");

        // Verify StoppedByRefusal + stopCode maps cleanly to COPY-1815 (oversize).
        var oversizeReport = realReport with
        {
            Facts = [RealFact("r-term-ov", "terminal", "disconfirm", new { outcome = "StoppedByRefusal", stopCode = "WING-COUNCIL-PROMPT-OVERSIZE", stage = "disconfirm" })]
        };
        var ovProj = CouncilReportProjection.Build(oversizeReport);
        Require(ovProj.Outcome == "stopped-oversize" && ovProj.StageReached == 3,
            $"Expected stopped-oversize at stage 3, got {ovProj.Outcome} stage {ovProj.StageReached}");

        // U1: Render CouncilConsentCard and CouncilConvergenceCard across Light, Dark, and HighContrast themes!
        var consentSeats = new[]
        {
            CouncilSeatSpec.Resolve(f.Controller.Assistant.CurrentSettings, AssistantProviderKind.Anthropic, 1),
            CouncilSeatSpec.Resolve(f.Controller.Assistant.CurrentSettings, AssistantProviderKind.GoogleGemini, 0)
        };
        var consent = new CouncilBatchConsent(
            "hc-consent-1",
            new CouncilContextPacket("{\"discipline\":\"downwind\"}", "abcdef1234567890", f.Studio.ActiveWingBrief.BriefBlake3, 42),
            consentSeats,
            AssistantProviderKind.GoogleGemini,
            new Dictionary<string, string> { ["open"] = "1.0" }, CouncilMode.StructuredOnly);

        const string words = "Round the leading corner.\nKeep the full FoilDSL.";
        const string prediction = "I predict 8.137% less drag. I could be wrong.";
        string source = System.Text.Encoding.UTF8.GetString(pickBytes);
        var sourceConsent = consent with
        {
            Mode = CouncilMode.NativeSource,
            TemplateVersions = new Dictionary<string, string> { ["open"] = "council-source-open/1" },
            Packet = consent.Packet with { CanonicalText = JsonSerializer.Serialize(new { sessionContext = new { }, userPrompt = words }) }
        };
        var sourceReport = realReport with
        {
            Candidates = [],
            Versions = new Dictionary<string, string> { ["template.open"] = "council-source-open/1" },
            Facts =
            [
                RealFact("a1", "model-answer", "open", new { seat = seats[0].SeatId, answer = prediction,
                    foilDsl = source, sourceBlake3 = pickBlake3, withheld = false }),
                RealFact("a2", "terminal", "converge", new { outcome = "SourcePartial", stage = "converge" })
            ]
        };
        var sourceProjection = CouncilReportProjection.Build(sourceReport);
        var disclosure = new CouncilConsentCard(sourceConsent, [], () => { }, () => { });
        var responses = new CouncilConvergenceCard(sourceReport, sourceProjection, _ => { }, () => { });
        var sourceWindow = new Window { Content = new ScrollViewer { Content = new StackPanel { Children = { disclosure, responses } } },
            Width = 720, Height = 680 };
        sourceWindow.Show();
        DrainUi(sourceWindow);
        try
        {
            Require(disclosure.GetLogicalDescendants().OfType<TextBox>().SingleOrDefault(x => x.Name == "CouncilApprovedTurn")?.Text == words && !disclosure.AutoApproveSessionCheck.IsVisible,
                "A new source disclosure needs visible native text and individual consent.");
            foreach (string line in new[] { "go to the other providers in this council", "e-mail addresses and phone numbers that you type are not removed",
                "does not cover full FoilDSL answers", "No earlier message is sent" })
                Require(CollectText(disclosure).Contains(line, StringComparison.Ordinal), "The card does not say: " + line);
            Require(responses.GetLogicalDescendants().OfType<TextBox>().SingleOrDefault(x => x.Name == "CouncilModelAnswer1")?.Text == prediction &&
                responses.GetLogicalDescendants().OfType<TextBox>().SingleOrDefault(x => x.Name == "CouncilDraftSource1")?.Text == source &&
                responses.GetLogicalDescendants().OfType<TextBlock>().SingleOrDefault(x => x.Name == "CouncilLocalAssessment1")?.Text?.Contains("Workbench assessment") == true &&
                responses.PromotePickButton == null && responses.Bounds.Width <= 720.5,
                "Source review must show the prediction, exact source and separate local evidence without promotion.");
            Require(sourceProjection.Outcome == "source-partial" &&
                responses.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("review incomplete") == true),
                "The visible card cannot claim completion without an accepted final answer.");
            var failedReport = sourceReport with
            {
                Facts = [new CouncilFact("end", "terminal", "open", JsonSerializer.SerializeToElement(new { outcome = "SourceFailed", stage = "open" }))]
            };
            var failed = new CouncilConvergenceCard(failedReport, CouncilReportProjection.Build(failedReport), _ => { }, () => { });
            Require(failed.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("No valid opening answers") == true),
                "Refused opening replies must show a failed discussion.");
        }
        finally { sourceWindow.Close(); }

        // The same three states through the real Studio run: one sentence each, no recipe action, no revision.
        string accepted = f.Controller.ActiveSession.Snapshot().AcceptedId;
        CouncilFact Reply(string stage, int seat) => RealFact($"{stage}-{seat}", "model-answer", stage,
            new { seat = seats[seat].SeatId, answer = prediction, foilDsl = "", sourceBlake3 = (string?)null, withheld = false });
        var every = new[] { "open", "collaborate", "disconfirm" }
            .SelectMany(stage => Enumerable.Range(0, seats.Length).Select(i => Reply(stage, i))).Append(Reply("converge", 0)).ToArray();
        foreach (string? words0 in new[] { null, SlashWords })
        foreach (var (state, replies, sentence, ok) in new[]
        {
            ("SourceFailed", Array.Empty<CouncilFact>(), "No valid opening answers. No design was applied.", false),
            ("SourcePartial", every[..^1], "Design review incomplete. Missing: Google Gemini (converge). No design was applied.", false),
            ("SourceFailed", [every[0], RealFact("gone", "seat-unavailable", "open", new { seat = seats[1].SeatId, code = "ASSISTANT-AUTH-FAILED" }),
                .. seats.Length > 2 ? [RealFact("gone2", "seat-unavailable", "open", new { seat = seats[2].SeatId, code = "ASSISTANT-AUTH-FAILED" })] : Array.Empty<CouncilFact>()],
                "This is not a council: only Anthropic was left. What it wrote is one model's opinion. Nobody challenged it, and there was no vote and no agreement. No design was applied.", false),
            ("SourceComplete", every, "Design review complete. Drafts received: 0. Drafts that passed the geometry check: 0. Inspect the model answers", true)
        })
        {
            f.Studio.MultiModelRigorCouncil = new SourceReviewCouncil(sourceConsent, sourceReport with
            {
                Facts = [.. replies, RealFact("end", "terminal", "converge", new { outcome = state, stage = "converge" })]
            });
            if (words0 != null && f.Studio.ActiveWingBrief!.RawUserPrompt != words0)
                Require(Wait(f.Studio.ExecuteCommandAsync("/wing brief " + words0)).Succeeded, "Setup: a brief with words");
            StudioCommandOutcome? ended = null;
            f.Studio.OnCommandExecuted += Record;
            Wait(f.Studio.ExecuteCommandAsync("/wing council --seed 42"));
            f.WaitIdle();
            var asked = f.Studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Last().CurrentConsent;
            Require(asked.Mode == (words0 == null ? CouncilMode.StructuredOnly : CouncilMode.NativeSource), $"{state} was not run in the mode of its brief: {asked.Mode}");
            Click(f.Studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Last().ApproveButton);
            Wait(f.Studio.ActiveCouncilRunTask ?? Task.CompletedTask);
            f.WaitIdle();
            f.Studio.OnCommandExecuted -= Record;
            var shown = f.Studio.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Last();
            string text = CollectText(shown);
            Require(ended?.Succeeded == ok && ended.ReceiptLine.StartsWith(sentence, StringComparison.Ordinal) &&
                text.Contains(sentence, StringComparison.Ordinal), $"{state} reads as another state: {ended?.ReceiptLine}\n{text}");
            Require(shown.GetLogicalDescendants().OfType<TextBox>().Count(b => b.Name?.StartsWith("CouncilModelAnswer") == true) == replies.Count(r => r.Kind == "model-answer"),
                $"{state} dropped an attributed answer.");
            string offered = string.Join(" | ", shown.NextActions.GetLogicalDescendants().OfType<Button>().Select(b => b.Content?.ToString()));
            Require(offered.Contains("Review request") && !offered.Contains("feasible envelope") && !offered.Contains("Promote") &&
                !offered.Contains(StudioCopy.WingStageSeedLabel), $"{state} offers a recipe action: {offered}");
            Require(f.Studio.ActiveWingGoalSeek is { Candidates.Count: 0, FeasibleCount: 0 } && f.Studio.ActiveWingBrief?.RawUserPrompt == words0,
                $"{state} changed the brief or filled the promotion ledger.");
            var promote = Wait(f.Studio.ExecuteCommandAsync("/wing promote g1-alpha"));
            Require(!promote.Succeeded, $"{state} left a wing that can be promoted.");
            Equal(accepted, f.Controller.ActiveSession.Snapshot().AcceptedId);

            void Record(StudioCommandOutcome outcome)
            {
                if (outcome.CommandKind == "wing-council") ended = outcome;
            }
        }

        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark, NativeReviewThemes.HighContrast })
        {
            var stack = new StackPanel
            {
                Children =
                {
                    new CouncilConsentCard(consent, [], () => { }, () => { }),
                    new CouncilConvergenceCard(realReport, proj, _ => { }, () => { })
                }
            };
            var hostWin = new Window { Content = stack, Width = 1024, Height = 700, RequestedThemeVariant = variant };
            hostWin.Show();
            DrainUi(hostWin);
            try
            {
                foreach (string key in new[] { "SurfaceBrush", "InkBrush", "PrimaryBrush", "DangerBrush", "WarningBrush", "LineBrush" })
                {
                    Require(hostWin.TryFindResource(key, variant, out var res) && res is Avalonia.Media.IBrush,
                        $"Theme '{variant}' failed to resolve '{key}' on Council cards.");
                }
                Require(stack.Bounds.Width <= 1024.5, $"Council cards overflowed 1024 px under {variant}.");
            }
            finally
            {
                hostWin.Close();
            }
        }
    }

    // ---------------------------------------------------------------- Helpers & deterministic fakes

    private sealed class SourceReviewCouncil(CouncilBatchConsent consent, WingCouncilReport report) : IMultiModelRigorCouncil
    {
        public Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct) => Task.FromResult(consent with { Mode = mode });

        public Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted,
            IProgress<CouncilProgressUpdate>? progress = null, CancellationToken ct = default) => Task.FromResult(report);
    }

    private sealed class CouncilStudioFixture : IDisposable
    {
        public readonly WorkbenchController Controller = new()
        {
            CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing)
        };
        public readonly StudioWorkspaceView Studio = new() { Width = 1024, Height = 700 };
        private readonly Window window;

        public CouncilStudioFixture()
        {
            Studio.BindController(Controller);
            window = new Window { Content = Studio, Width = 1024, Height = 700 };
            window.Show();
            Wait(Studio.ExecuteCommandAsync("/seed wingfoil-race"));
            Wait(Studio.ExecuteCommandAsync("/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
            WaitIdle();
        }

        public void WaitIdle() => StudioDesktopTests.WaitIdle(Controller, Studio);

        public (byte[] PickBytes, string PickHash, string PickBlake3, byte[] RunnerBytes, string RunnerHash, string RunnerBlake3)
            GenerateCertifiedCandidatePair()
        {
            var strat = new CfdWorkbench.Analysis.WingDesign.OfflineWingStrategist(
                new CfdWorkbench.Analysis.WingDesign.CatalogEnvelopeEvaluator())
                .Strategize(Studio.ActiveWingBrief!, candidateCount: 2, stationCount: 3, seed: 42);
            var c0 = strat.Candidates[0];
            var c1 = strat.Candidates[1];
            return (
                WingReportModels.DecodeChunks(c0.FoilDslBase64Chunks), c0.SurfaceHash, c0.SourceBlake3,
                WingReportModels.DecodeChunks(c1.FoilDslBase64Chunks), c1.SurfaceHash, c1.SourceBlake3);
        }

        public void Dispose()
        {
            foreach (var pane in Studio.GetLogicalDescendants().OfType<WingCandidatePane>())
                pane.CancelPreview();
            window.Close();
            Controller.Dispose();
        }
    }

    private enum FakeCouncilMode { FullConverged, DegradedAndLean, AllVetoed, WaitUntilCancelled, WaitUntilSlowSeatSkipped }

    private sealed class DeterministicFakeCouncil(
        byte[] pickBytes, string pickHash, string pickBlake3,
        byte[] runnerBytes, string runnerHash, string runnerBlake3,
        FakeCouncilMode mode) : ISkippableRigorCouncil
    {
        private readonly TaskCompletionSource<AssistantProviderKind> slowSeatSkipped =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int PreviewCalls { get; private set; }
        public int RunCalls { get; private set; }
        public AssistantProviderKind? SkippedProvider { get; private set; }
        public List<string> ReportedStages { get; } = [];
        public TaskCompletionSource<bool> EnteredRun { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<AssistantProviderKind> GetSkippableProviders(string consentId) =>
            mode == FakeCouncilMode.WaitUntilSlowSeatSkipped && SkippedProvider is null
                ? [AssistantProviderKind.XaiGrok]
                : [];

        public bool TrySkipSeat(string consentId, AssistantProviderKind provider)
        {
            if (mode != FakeCouncilMode.WaitUntilSlowSeatSkipped || SkippedProvider is not null)
                return false;
            SkippedProvider = provider;
            slowSeatSkipped.TrySetResult(provider);
            return true;
        }

        public Task<CouncilBatchConsent> PreviewAsync(
            WingDesignBrief brief,
            IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator,
            int seed,
            CouncilMode mode,
            CancellationToken ct)
        {
            PreviewCalls++;
            string canonical = $"{{\"discipline\":\"{brief.Discipline}\",\"loadN\":{brief.LoadN},\"seed\":{seed}}}";
            string packetHash = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(canonical));
            var packet = new CouncilContextPacket(canonical, packetHash, brief.BriefBlake3, seed);
            var versions = new Dictionary<string, string> { ["open"] = "1.0", ["collaborate"] = "1.0", ["disconfirm"] = "1.0", ["converge"] = "1.0", ["rulebook"] = "1.0" };
            return Task.FromResult(new CouncilBatchConsent("consent-test-1", packet, seats, coordinator, versions, mode, Accepted: false));
        }

        public async Task<WingCouncilReport> RunAsync(
            CouncilBatchConsent accepted,
            IProgress<CouncilProgressUpdate>? progress = null,
            CancellationToken ct = default)
        {
            RunCalls++;
            if (!accepted.Accepted)
                throw new ContractError("WING-COUNCIL-CONSENT-MISMATCH");

            var seatSnaps = accepted.Seats.Select((s, idx) => new CouncilSeatSnapshot(
                $"seat-{idx + 1}",
                s.ProviderKind.ToString(),
                s.EndpointOrigin,
                s.ModelId.Value,
                s.ReceiptId,
                s.EvaluatedAtUtc,
                s.ProviderKind == accepted.CoordinatorProvider,
                s.DailyRequestCap,
                s.DailyUsedUtc)).ToArray();

            var pickChunks = WingReportModels.ChunkBytes(pickBytes);
            var runnerChunks = WingReportModels.ChunkBytes(runnerBytes);

            var candidates = new[]
            {
                new CouncilCandidateLedgerRow("β-r1", [seatSnaps[1].SeatId], pickChunks, pickBlake3, pickHash, ParentId: "β", Slug: "beta-r1", Generation: 2),
                new CouncilCandidateLedgerRow("γ", [seatSnaps[^1].SeatId], runnerChunks, runnerBlake3, runnerHash, Slug: "gamma", Generation: 1),
                new CouncilCandidateLedgerRow("α", [seatSnaps[0].SeatId], runnerChunks, runnerBlake3, runnerHash, Slug: "alpha", Generation: 1)
            };

            if (mode == FakeCouncilMode.WaitUntilCancelled)
            {
                Emit("open", "Proposing designs", ["Anthropic done", "OpenAI-compatible done", "Google Gemini done"]);
                Emit("collaborate", "Combining designs", ["Anthropic running", "OpenAI-compatible running"]);
                EnteredRun.TrySetResult(true);
                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var reg = ct.Register(() => tcs.TrySetResult(true));
                await tcs.Task.ConfigureAwait(false);
                var cancelFacts = new[]
                {
                    Fact("f-m1", "candidate-metrics", "open", new { candidateId = "β-r1", title = "Bell gull glide", weightedDragN = 31.6, weightedDragNcrit2N = 31.1, weightedDragNcrit4N = 32.3, effectiveDragWithTrimN = 31.6, criticalCavitationSpeedKn = 24.0, feasible = false }),
                    Fact("f-term", "terminal", "collaborate", new { outcome = "cancelled", stageReached = 2 })
                };
                return new WingCouncilReport("run-cancel-1", accepted.ConsentId, accepted.Packet.PacketBlake3,
                    accepted.Packet.BriefBlake3, accepted.Packet.Seed, accepted.TemplateVersions, seatSnaps, [candidates[0]], cancelFacts);
            }

            if (mode == FakeCouncilMode.WaitUntilSlowSeatSkipped)
            {
                ReportedStages.Add("open");
                progress?.Report(new CouncilProgressUpdate(
                    "open",
                    "Waiting on xAI Grok while 3 peers completed",
                    ["Anthropic done", "OpenAI-compatible done", "Google Gemini done", "xAI Grok thinking"],
                    InFlightProviders: [AssistantProviderKind.XaiGrok],
                    ConsoleLine: "xAI Grok · thinking (3,400 chars)…")
                {
                    Seats =
                    [
                        new(AssistantProviderKind.Anthropic, "claude-fable-5-2", "writing (900 chars)", 48, true),
                        new(AssistantProviderKind.OpenAiCompatible, "gpt-6.3-astra", "done", null, false),
                        new(AssistantProviderKind.GoogleGemini, "gemini-4-carbon", "done", null, false),
                        new(AssistantProviderKind.XaiGrok, "grok-4.7", "thinking (3400 chars)", 161, true)
                    ]
                });
                EnteredRun.TrySetResult(true);
                using var reg = ct.Register(() => slowSeatSkipped.TrySetCanceled());
                await slowSeatSkipped.Task.ConfigureAwait(false);
            }

            Emit("open", "3 hypotheses compiled", ["Anthropic done", "OpenAI-compatible done", "Google Gemini done"]);
            Emit("collaborate", mode == FakeCouncilMode.DegradedAndLean ? "Dominant Round-1 design skipped synthesis" : "Hybrid candidates goal-seeked",
                ["Anthropic done", "OpenAI-compatible done", "Google Gemini done"]);
            Emit("disconfirm", "Independent cross-checks and repair pass finished", ["Anthropic done", "OpenAI-compatible done"]);
            Emit("converge", "Coordinator adjudicated all findings", ["Google Gemini done"]);

            var facts = new List<CouncilFact>
            {
                Fact("f-h1", "hypothesis", "open", new { seatId = seatSnaps[1].SeatId, candidateId = "β-r1", thesis = "Bell gull glide with smooth root transition.", failureEdge = "Tip suction at 19.5 kn." }),
                Fact("f-s2", "synthesis", "collaborate", new { seatId = seatSnaps[1].SeatId, candidateId = "β-r1", summary = "Inherited low-drag root and clean tip washout.", ledgerMetricCited = "β/T2/cruise/drag" }),
                Fact("f-m1", "candidate-metrics", "open", new { candidateId = "β-r1", title = "Bell gull glide (repaired)", weightedDragN = 31.6, weightedDragNcrit2N = 31.1, weightedDragNcrit4N = 32.3, effectiveDragWithTrimN = 31.6, criticalCavitationSpeedKn = 24.0, tipLiftTopSpeed = 0.05, minAnalysisConfidence = 0.91, feasible = mode != FakeCouncilMode.AllVetoed }),
                Fact("f-m2", "candidate-metrics", "open", new { candidateId = "γ", title = "Elliptic mild anhedral", weightedDragN = 32.8, weightedDragNcrit2N = 32.3, weightedDragNcrit4N = 33.5, effectiveDragWithTrimN = 32.8, criticalCavitationSpeedKn = 23.4, minAnalysisConfidence = 0.89, feasible = mode != FakeCouncilMode.AllVetoed }),
                Fact("f-m3", "candidate-metrics", "open", new { candidateId = "α", title = "High-aspect straight taper", weightedDragN = 34.1, weightedDragNcrit2N = 33.6, weightedDragNcrit4N = 34.9, effectiveDragWithTrimN = 34.1, criticalCavitationSpeedKn = 21.1, minAnalysisConfidence = 0.82, feasible = false }),
                Fact("f-v1", "finding", "disconfirm", new { reviewerSeatId = seatSnaps[0].SeatId, candidateId = "α", severity = "HardVeto", computeReceiptCitation = "α/T2/top-speed/tip", rationale = "Tip lift below zero at 19.5 kn.", standing = true }),
                Fact("f-v2", "finding", "disconfirm", new { reviewerSeatId = seatSnaps[0].SeatId, candidateId = "β-r1", severity = "HardVeto", computeReceiptCitation = "β/T2/top-speed/cav", rationale = "Root suction peak repaired via washout.", repairSummary = "Repaired as β-r1", standing = mode == FakeCouncilMode.AllVetoed }),
                Fact("f-a1", "adjudication", "converge", new { coordinatorSeatId = seatSnaps[^1].SeatId, findingId = "f-v2", verdict = "UpheldRepaired", clearedCandidateId = mode == FakeCouncilMode.AllVetoed ? "" : "β-r1", reason = "Recomputed post-repair row clears suction margin.", evidenceRow = "β-r1/T2/top-speed/cav" }),
                Fact("f-a2", "adjudication", "converge", new { coordinatorSeatId = seatSnaps[^1].SeatId, findingId = "f-v1", verdict = "Dismissed", refusalCode = "WING-COUNCIL-COI-DISMISSAL", reason = "Attempted self-dismissal." })
            };

            // As the engine: one disposition for each wing, which alone offers a wing or rules it out (Ruling 388 D2).
            bool allVetoed = mode == FakeCouncilMode.AllVetoed;
            facts.Add(Fact("f-d1", "disposition", "converge", new { candidate = "β-r1", disposition = allVetoed ? "ruled-out" : "pick", reason = allVetoed ? "Standing blocking issue on suction." : "Least drag." }));
            facts.Add(Fact("f-d2", "disposition", "converge", new { candidate = "γ", disposition = allVetoed ? "ruled-out" : "runner-up", reason = allVetoed ? "Standing blocking issue on suction." : "Second on drag." }));
            facts.Add(Fact("f-d3", "disposition", "converge", new { candidate = "α", disposition = "ruled-out", reason = "Standing blocking issue on tip lift." }));

            if (mode == FakeCouncilMode.AllVetoed)
            {
                facts.Add(Fact("f-v3", "finding", "disconfirm", new { reviewerSeatId = seatSnaps[1].SeatId, candidateId = "γ", severity = "HardVeto", computeReceiptCitation = "γ/T2/top-speed/cav", rationale = "Cavitation margin below zero at 19.5 kn.", standing = true }));
                facts.Add(Fact("f-term", "terminal", "converge", new { outcome = "all-vetoed", stageReached = 4, offlineBaselineSummary = "Downwind baseline drag 35.2 N at 14.0 kn." }));
            }
            else if (mode == FakeCouncilMode.DegradedAndLean)
            {
                facts.Add(Fact("f-standin", "coordinator-moved", "disconfirm", new { fromSeat = seatSnaps[^1].SeatId, toSeat = seatSnaps[0].SeatId }));
                facts.Add(Fact("f-term", "terminal", "converge", new { outcome = "converged", stageReached = 4, degradedQuorum = true, leanSkippedStage2 = true, pickCandidateId = "β-r1", runnerUpCandidateId = "γ" }));
            }
            else
            {
                facts.Add(Fact("f-term", "terminal", "converge", new { outcome = "converged", stageReached = 4, pickCandidateId = "β-r1", runnerUpCandidateId = "γ", coiDismissalRefused = true }));
            }

            return new WingCouncilReport("run-test-1", accepted.ConsentId, accepted.Packet.PacketBlake3,
                accepted.Packet.BriefBlake3, accepted.Packet.Seed, accepted.TemplateVersions, seatSnaps, candidates, facts);

            void Emit(string stage, string summary, IReadOnlyList<string> statuses)
            {
                ReportedStages.Add(stage);
                progress?.Report(new CouncilProgressUpdate(stage, summary, statuses));
            }
        }

        private static CouncilFact Fact(string id, string kind, string stage, object payload) =>
            new(id, kind, stage, JsonSerializer.SerializeToElement(payload));
    }

    private sealed class FixedLoadSettingsStore(AssistantSettings fixedSettings) : IAssistantSettingsStore
    {
        public Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default) =>
            Task.FromResult(new AssistantSettingsLoadResult(fixedSettings, "restored", [AssistantSettings.FutureVersionCode], NeverWrite: true, SessionOnly: true));
        public Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default) =>
            Task.FromResult(new AssistantSettingsSaveResult(false, "never-write", AssistantSettings.FutureVersionCode, "Newer settings are read-only."));
        public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AssistantAuditEntry>>([]);
        public Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default) => Task.FromResult(0);
    }

    internal static void SeedThreeEvaluatedProviders(AssistantRuntimeHub hub)
    {
        hub.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-council-test-key-111111");
        hub.SaveKey(AssistantProviderKind.OpenAiCompatible, "sk-oai-council-test-key-222222");
        hub.SaveKey(AssistantProviderKind.GoogleGemini, "AIzaSyCouncilTestKey333333333333333333");
        hub.SaveKey(AssistantProviderKind.XaiGrok, "xai-CouncilTestKey44444444444444444444");

        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Select(def => def.Reserved
                ? new AssistantEvalItemResult(def.ItemId, def.Title, 0, 0, 0.0, def.Threshold, true, false)
                : new AssistantEvalItemResult(def.ItemId, def.Title, def.Cases.Count, def.Cases.Count, 1.0, def.Threshold, false, true))
            .ToArray();

        var pAnt = new ProviderProfile(AssistantProviderKind.Anthropic, true, AssistantSettings.DefaultAnthropicEndpoint, FrontierModelId.DefaultFor(AssistantProviderKind.Anthropic));
        var pOai = new ProviderProfile(AssistantProviderKind.OpenAiCompatible, true, AssistantSettings.DefaultOpenAiEndpoint, FrontierModelId.DefaultFor(AssistantProviderKind.OpenAiCompatible));
        var pGem = new ProviderProfile(AssistantProviderKind.GoogleGemini, true, AssistantSettings.DefaultGeminiEndpoint, FrontierModelId.DefaultFor(AssistantProviderKind.GoogleGemini));
        var pGrok = new ProviderProfile(AssistantProviderKind.XaiGrok, true, AssistantSettings.DefaultXaiEndpoint, FrontierModelId.DefaultFor(AssistantProviderKind.XaiGrok));

        var now = DateTimeOffset.UtcNow;
        var receipts = new[]
        {
            AssistantEvalSuite.BuildReceipt(pAnt.ProviderKind, pAnt.EndpointUrl, pAnt.FrontierModelId, now, items, AssistantEvalMode.Live),
            AssistantEvalSuite.BuildReceipt(pOai.ProviderKind, pOai.EndpointUrl, pOai.FrontierModelId, now, items, AssistantEvalMode.Live),
            AssistantEvalSuite.BuildReceipt(pGem.ProviderKind, pGem.EndpointUrl, pGem.FrontierModelId, now, items, AssistantEvalMode.Live),
            AssistantEvalSuite.BuildReceipt(pGrok.ProviderKind, pGrok.EndpointUrl, pGrok.FrontierModelId, now, items, AssistantEvalMode.Live)
        };

        var settings = new AssistantSettings(
            Format: AssistantSettings.FormatId,
            Version: AssistantSettings.CurrentVersion,
            Providers: [pAnt, pOai, pGem, pGrok],
            ActiveProvider: AssistantProviderKind.Anthropic,
            CouncilRoster: [AssistantProviderKind.Anthropic, AssistantProviderKind.OpenAiCompatible, AssistantProviderKind.GoogleGemini],
            CoordinatorProvider: AssistantProviderKind.GoogleGemini,
            EvalReceipts: receipts);
        var saved = Wait(hub.SaveSettingsAsync(settings));
        Require(saved.Succeeded, $"Seeding 4 evaluated providers failed: {saved.Message}");
    }

    private static void DrainUi(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Need<T>(Control root, string name) where T : Control =>
        root.FindControl<T>(name)
        ?? root.GetLogicalDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new InvalidOperationException($"Missing control '{name}' of type {typeof(T).Name}.");

    private static void Click(Button button) =>
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void KeyPress(InputElement target, Key key) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    private static string CollectText(Control root) =>
        string.Join("\n", root.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")
            .Concat(root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? ""))
            .Concat(root.GetLogicalDescendants().OfType<Button>().Select(b => b.Content?.ToString() ?? ""))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct());

    private static void AssertCleanTextTree(Control root, string context)
    {
        foreach (string text in root.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")
            .Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            Require(!Lab01Banned.IsMatch(text), $"{context}: LAB-01 banned term in '{text}'");
        }

        string[] newSectionNames =
        [
            "ProviderProfilesSection", "CouncilSection", "FutureVersionBanner", "CouncilBusyNoticeBanner",
            "EndpointErrorText", "CustomModelNoticeText", "SettingsFeedbackText"
        ];
        foreach (string sectionName in newSectionNames)
        {
            if (root.FindControl<Control>(sectionName) is not { } section) continue;
            var blocks = section is TextBlock direct
                ? new[] { direct }
                : section.GetLogicalDescendants().OfType<TextBlock>().ToArray();
            foreach (string text in blocks.Select(t => t.Text ?? "").Where(s => !string.IsNullOrWhiteSpace(s)))
            {
                Require(!Fr020InternalId.IsMatch(text.Replace("UTF-8", "").Replace("SHA-256", "")),
                    $"{context}/{sectionName}: FR-020 internal ID in '{text}'");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CheckEvalQuotaAndAuthBannerHeadingsAndDeduplication()
    {
        Require(AssistantCopy.EvalTransportBannerHeading(["ASSISTANT-QUOTA-EXHAUSTED"], AssistantEvalSuite.TransportErrorStatusLabel)
                == AssistantCopy.EvalQuotaExhaustedHeading,
            "Quota exhaustion must display dedicated billing-credits heading");
        Require(AssistantCopy.EvalTransportBannerHeading(["ASSISTANT-AUTH-FAILED"], AssistantEvalSuite.TransportErrorStatusLabel)
                == AssistantCopy.EvalAuthFailedHeading,
            "Auth failure must display dedicated API-key-rejected heading");
        Require(AssistantCopy.EvalTransportBannerHeading(["ASSISTANT-HTTP-404"], AssistantEvalSuite.TransportErrorStatusLabel)
                == AssistantEvalSuite.TransportErrorStatusLabel,
            "Generic HTTP 404 transport error must preserve TransportErrorStatusLabel");

        Require(!Lab01Banned.IsMatch(AssistantCopy.EvalQuotaExhaustedHeading), "Quota heading must be LAB-01 clean");
        Require(!Lab01Banned.IsMatch(AssistantCopy.EvalAuthFailedHeading), "Auth heading must be LAB-01 clean");
        Require(!Lab01Banned.IsMatch(AssistantCopy.EvalTransportErrorDetail(["ASSISTANT-QUOTA-EXHAUSTED"])), "Quota detail must be LAB-01 clean");
        Require(!Lab01Banned.IsMatch(AssistantCopy.EvalTransportErrorDetail(["ASSISTANT-AUTH-FAILED"])), "Auth detail must be LAB-01 clean");

        // 17 identical case failures collapse into "+16 other cases" instead of repeating the JSON error payload 17 times.
        var repeated = Enumerable.Range(1, 17)
            .Select(i => new AssistantEvalCaseResult(
                $"c{i:00}-case",
                "eval-01-extraction-accuracy",
                true,
                AssistantEvalCaseOutcomeKind.TransportError,
                false,
                "ASSISTANT-QUOTA-EXHAUSTED",
                "Sample 1 of 5: API credit balance or billing quota exhausted (HTTP 429): no credits remaining.",
                180))
            .ToArray();
        string summary = AssistantCopy.FormatFailingCasesSummary(repeated);
        Require(summary.Contains("c01-case (+16 other cases) [ASSISTANT-QUOTA-EXHAUSTED]:", StringComparison.Ordinal),
            $"Expected collapsed +16 summary, got '{summary}'");
        Require(!summary.Contains("c02-case", StringComparison.Ordinal),
            $"Collapsed summary must not repeat every duplicate case ID, got '{summary}'");

        // 2 distinct case failures in a single row still display individually.
        var pair = repeated.Take(2).ToArray();
        string pairSummary = AssistantCopy.FormatFailingCasesSummary(pair);
        Require(pairSummary.Contains("c01-case", StringComparison.Ordinal) && pairSummary.Contains("c02-case", StringComparison.Ordinal),
            "2-case item row diagnostic must still list both cases");
    }

    private static void CheckDefaultEndToEndBriefLoopSessionAutoApproveAndLiveConsole()
    {
        using var controller = new WorkbenchController
        {
            CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing)
        };
        var studio = new StudioWorkspaceView { Width = 1024, Height = 700 };
        studio.BindController(controller);
        var window = new Window { Content = studio, Width = 1024, Height = 700 };
        window.Show();
        DrainUi(window);
        try
        {
            // 1. Live CLI console box exists inside StudioBusyCard for CLI-grade streaming progress.
            var busyConsole = Need<TextBox>(studio, "StudioBusyConsoleBox");
            Require(busyConsole.IsReadOnly, "StudioBusyConsoleBox must be read-only CLI console output.");

            // 2. Greenfield session with >= 2 evaluated council providers: entering a wing brief of numbers
            //    automatically compiles the brief, opens one upfront CouncilConsentCard (with session auto-approve toggle),
            //    and upon Approve executes all 4 stages + Tier-2 screening AND auto-promotes the Council pick into Inspection (r1)!
            SeedThreeEvaluatedProviders(controller.Assistant);
            var probeBrief = WingBriefCompiler.Compile(new WingBriefRequest(
                Discipline: "downwind", LoadN: null, MassKg: 85, KitKg: 11,
                SpeedsKn: [10.0, 16.0, 22.0], DepthM: 0.45, MaxSpanM: 1.05, TargetAreaM2: 0.1050));
            var strat = new CfdWorkbench.Analysis.WingDesign.OfflineWingStrategist(
                new CfdWorkbench.Analysis.WingDesign.CatalogEnvelopeEvaluator())
                .Strategize(probeBrief, candidateCount: 2, stationCount: 3, seed: 42);
            var c0 = strat.Candidates[0];
            var c1 = strat.Candidates[1];
            var fakeEngine = new DeterministicFakeCouncil(
                WingReportModels.DecodeChunks(c0.FoilDslBase64Chunks), c0.SurfaceHash, c0.SourceBlake3,
                WingReportModels.DecodeChunks(c1.FoilDslBase64Chunks), c1.SurfaceHash, c1.SourceBlake3,
                mode: FakeCouncilMode.FullConverged);
            studio.MultiModelRigorCouncil = fakeEngine;

            // The wing of the stand-in council has 1130 cm2, so the brief asks for that: a pick that meets the brief is applied without a question (FR-358).
            var nlOutcome = Wait(studio.ExecuteCommandAsync(
                "/wing run --discipline downwind --mass-kg 85 --kit-kg 11 --speeds-kn 10,16,22 --max-span-m 1.06 --area-cm2 1130"));
            StudioDesktopTests.WaitIdle(controller, studio);
            Require(nlOutcome.Succeeded && studio.IsCouncilConsentPending && fakeEngine.PreviewCalls == 1 && fakeEngine.RunCalls == 0,
                $"A wing brief of numbers with >=2 council seats must prepare CouncilConsentCard directly (got {nlOutcome.CommandKind}: {nlOutcome.ReceiptLine})");
            Require(controller.Inspection is null, "Zero geometry mutation before CouncilConsentCard approval.");

            var consentCard = studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single();
            var autoApproveCheck = Need<CheckBox>(consentCard, "CouncilAutoApproveSessionCheck");
            autoApproveCheck.IsChecked = true;
            DrainUi(window);

            Click(consentCard.ApproveButton);
            Wait(studio.ActiveCouncilRunTask ?? Task.CompletedTask);
            StudioDesktopTests.WaitIdle(controller, studio);

            Require(fakeEngine.RunCalls == 1 && controller.Inspection is not null &&
                    controller.Inspection.Authored.Binding.SurfaceHash == c0.SurfaceHash,
                $"Default end-to-end brief loop must auto-promote winning Council pick into active 3D wing (expected {c0.SurfaceHash}, got {controller.Inspection?.Authored.Binding.SurfaceHash}): {studio.StreamText}");

            // 3. With 'Auto-approve council runs for this session' enabled, a second '/wing --discipline ...' brief runs
            //    straight through all 4 council stages + auto-promotes c1/c0 with ZERO additional consent pause (and 1-step Undo works)!
            var secondFake = new DeterministicFakeCouncil(
                WingReportModels.DecodeChunks(c1.FoilDslBase64Chunks), c1.SurfaceHash, c1.SourceBlake3,
                WingReportModels.DecodeChunks(c0.FoilDslBase64Chunks), c0.SurfaceHash, c0.SourceBlake3,
                mode: FakeCouncilMode.FullConverged);
            studio.MultiModelRigorCouncil = secondFake;

            var flagLoop = Wait(studio.ExecuteCommandAsync(
                "/wing --discipline surf --mass-kg 80 --kit-kg 10 --speeds-kn 9,14,19 --max-span-m 1.06 --area-cm2 1130"));
            Wait(studio.ActiveCouncilRunTask ?? Task.CompletedTask);
            StudioDesktopTests.WaitIdle(controller, studio);
            Require(flagLoop.Succeeded && !studio.IsCouncilConsentPending && secondFake.RunCalls == 1 &&
                    controller.Inspection?.Authored.Binding.SurfaceHash == c1.SurfaceHash,
                $"Second brief under session auto-approve must run straight through and auto-promote {c1.SurfaceHash}, got {controller.Inspection?.Authored.Binding.SurfaceHash}");

            // Single-step Undo restores r1 cleanly!
            Require(studio.ExecuteUndo() && controller.Inspection?.Authored.Binding.SurfaceHash == c0.SurfaceHash,
                "Ctrl+Z / ExecuteUndo must restore prior wing in one step after end-to-end council auto-promote.");

            // 4. Slow seat skip button ('Skip xAI Grok') unblocks an in-flight council stage without aborting the run!
            var slowFake = new DeterministicFakeCouncil(
                WingReportModels.DecodeChunks(c1.FoilDslBase64Chunks), c1.SurfaceHash, c1.SourceBlake3,
                WingReportModels.DecodeChunks(c0.FoilDslBase64Chunks), c0.SurfaceHash, c0.SourceBlake3,
                mode: FakeCouncilMode.WaitUntilSlowSeatSkipped);
            studio.MultiModelRigorCouncil = slowFake;
            studio.IsCouncilSessionAutoApproveEnabled = true;

            var slowLoopTask = studio.ExecuteCommandAsync("/wing --discipline downwind --mass-kg 88 --speeds-kn 10,15,21");
            var entered = Stopwatch.StartNew();
            while (!slowFake.EnteredRun.Task.IsCompleted && entered.ElapsedMilliseconds < 5000)
                DrainUi(window);
            DrainUi(window);

            Require(studio.IsCouncilRunning && (busyConsole.Text ?? "").Contains("xAI Grok", StringComparison.Ordinal),
                $"Expected live CLI console line for xAI Grok while waiting, got '{busyConsole.Text}'");
            // Each waiting model stands there with its name, what it does and its time so far, and with its own button.
            string Row(string part, string kind) => studio.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == $"CouncilWait{part}_{kind}" && t.IsEffectivelyVisible).Text ?? "";
            Require(Row("Name", "XaiGrok").Contains("xAI Grok · grok-4.7") && Row("State", "XaiGrok") == "thinking" && Row("Time", "XaiGrok").StartsWith("2:4", StringComparison.Ordinal) &&
                Row("Name", "Anthropic").Contains("claude-fable-5-2") && Row("State", "Anthropic") == "writing" && Row("Time", "Anthropic").StartsWith("0:", StringComparison.Ordinal),
                $"The waiting models are not shown: {Row("Name", "XaiGrok")} {Row("State", "XaiGrok")} {Row("Time", "XaiGrok")}");
            Require(!studio.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "CouncilWaitName_GoogleGemini"), "A model that has answered still counts as waiting.");
            string before = Row("Time", "XaiGrok");
            var second = Stopwatch.StartNew();
            // RunJobs alone never lets a timer of the window system fire, so the message loop itself runs here.
            while (Row("Time", "XaiGrok") == before && second.ElapsedMilliseconds < 5_000)
            {
                var turn = new DispatcherFrame();
                DispatcherTimer.RunOnce(() => turn.Continue = false, TimeSpan.FromMilliseconds(100));
                Dispatcher.UIThread.PushFrame(turn);
            }
            Require(Row("Time", "XaiGrok") != before, "The time stands still while the model works.");
            if (Environment.GetEnvironmentVariable("CFDW_COUNCIL_SHOT") is { Length: > 0 } shot)
            {
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Bounds.Width * 2, (int)window.Bounds.Height * 2), new Vector(192, 192));
                bitmap.Render(window);
                bitmap.Save(shot);
            }
            var skipGrokBtn = Need<Button>(studio, "CouncilSkipSeatButton_XaiGrok");
            Click(skipGrokBtn);
            var slowOutcome = Wait(slowLoopTask);
            StudioDesktopTests.WaitIdle(controller, studio);
            Require(slowOutcome.Succeeded && slowFake.SkippedProvider == AssistantProviderKind.XaiGrok &&
                    controller.Inspection?.Authored.Binding.SurfaceHash == c1.SurfaceHash,
                $"Clicking Skip xAI Grok must skip the slow seat and finish auto-promoting winner {c1.SurfaceHash}.");

            // 5. NoTimeoutCheck in AssistantSettingsDialog persists TimeoutSeconds == 0 cleanly.
            var settingsDlg = new AssistantSettingsDialog(controller.Assistant);
            settingsDlg.Show(window);
            Wait(settingsDlg.RefreshFromStoreAsync());
            DrainUi(settingsDlg);
            try
            {
                var noTimeoutCheck = Need<CheckBox>(settingsDlg, "NoTimeoutCheck");
                var timeoutBox = Need<TextBox>(settingsDlg, "TimeoutSecondsBox");
                noTimeoutCheck.IsChecked = true;
                DrainUi(settingsDlg);
                Require(!timeoutBox.IsEnabled && timeoutBox.Text == "0",
                    "Checking NoTimeoutCheck must set TimeoutSecondsBox to 0 and disable manual numeric input.");
                var savedZero = Wait(settingsDlg.SaveSettingsNowAsync());
                Require(savedZero.Succeeded && controller.Assistant.CurrentSettings.TimeoutSeconds == 0,
                    $"Expected TimeoutSeconds == 0 saved cleanly, got {savedZero.Message}");
                AssertCleanTextTree(settingsDlg, "AssistantSettingsDialog(NoTimeout)");
            }
            finally
            {
                settingsDlg.Close();
            }
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class FastPreviewMeasurer : CfdWorkbench.Analysis.WingDesign.ICouncilMeasurer
    {
        public WingGoalSeekReport Measure(CfdWorkbench.Analysis.WingDesign.WingGoalSeekRequest request, CancellationToken cancellation)
        {
            var rows = request.Strategy.Candidates.Select((c, idx) => new WingGoalSeekCandidateResult(
                ParetoRank: idx + 1,
                Feasible: true,
                RefusalCode: null,
                RefusalReason: null,
                CandidateSlug: c.CandidateSlug,
                CandidateId: c.CandidateId,
                ArchetypeTitle: c.ArchetypeTitle,
                Stations: c.Stations,
                PlanformOutline: c.PlanformOutline,
                ArchFamily: c.ArchFamily,
                WeightedDragN: 34.0 + idx,
                WeightedDragNcrit2N: 33.4 + idx,
                WeightedDragNcrit4N: 34.6 + idx,
                EffectiveDragWithTrimN: 34.0 + idx,
                CriticalCavitationSpeedKn: 25.5,
                MaxDeflectionPercentSpan: 1.8,
                Tier1Screens: [],
                Proxies: new Tier2ProxyMetrics(-0.42, -0.08, 0.35, 1.15, 0.22, null, "Tier2ScreeningProxy"),
                GuardVerdict: new ExploitationGuardVerdict(true, 0.92, 4.0, 0.22, 1.15, 1.45, [], []),
                RuleCitations: c.RuleCitations,
                SourceBlake3: c.SourceBlake3,
                SurfaceHash: c.SurfaceHash,
                FoilDslBase64Chunks: c.FoilDslBase64Chunks)).ToArray();

            return new WingGoalSeekReport(
                WingReportModels.CurrentSchemaVersion,
                WingReportModels.GoalSeekArtifactKind,
                WingReportModels.Unverified3dRansStatus,
                request.Brief.BriefBlake3,
                request.Strategy.StrategyBlake3,
                request.Brief,
                request.Seed,
                request.MaxEvalsPerArchetype,
                request.WallBudgetSeconds,
                "completed",
                rows.Length,
                rows.Length,
                DesignPrincipleRulebook.RulebookVersion,
                rows,
                1.0);
        }
    }

    private static void CheckShowPacketPreservesRawWaveWingfoilPromptAndGrillOverride()
    {
        using var controller = new WorkbenchController
        {
            CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing)
        };
        var studio = new StudioWorkspaceView { Width = 1024, Height = 700 };
        studio.BindController(controller);
        var window = new Window { Content = studio, Width = 1024, Height = 700 };
        window.Show();
        DrainUi(window);
        try
        {
            SeedThreeEvaluatedProviders(controller.Assistant);
            studio.MultiModelRigorCouncil = new CfdWorkbench.Analysis.WingDesign.MultiModelRigorCouncil(
                controller.Assistant.Service,
                controller.Assistant.SettingsStore,
                new CfdWorkbench.Analysis.WingDesign.CatalogEnvelopeEvaluator(),
                new FastPreviewMeasurer());

            string rawMultiLineBrief =
                "Help me design a new front wing for wingfoiling with a focus on wave riding in waist high to double overhead waves.\n" +
                "Here are my parameters and preferences\n" +
                "- Rider: 95kg\n" +
                "- Board: 85L\n" +
                "- Speed range 10 to 25 kts\n" +
                "- Riding in 22 degree Celsius sea water (maui)\n\n" +
                "Characteristics:\n" +
                "- good pitch stability\n" +
                "- good carve radius in the speed range\n" +
                "- favor acceleration over top speed\n" +
                "- inspire the design from the F4 foils Orca, F-one foils Sk8, KT Atlas\n" +
                "- I am partial to Eppler pressure recovery foil sections\n" +
                "- make it maximally stiff\n" +
                "- wing tip should be <25% of root\n" +
                "- Outline, sheered elliptical, more rake/curve to the LE than the TE, TE should inflect and be straighter to the tip\n" +
                "- tips should have rounded corners on both LE and TE\n" +
                "- dihedral: should be \"w\" or \"moustache\" type where it is anhedral with a flipped up tip to help minimize ventilation in large breaches of the tip";

            rawMultiLineBrief = "  " + rawMultiLineBrief + "  \r\n";
            var outcome = Wait(studio.ExecuteCommandAsync(rawMultiLineBrief));
            StudioDesktopTests.WaitIdle(controller, studio);
            Require(outcome.Succeeded && studio.IsCouncilConsentPending,
                $"Expected CouncilConsentCard pending after multi-line wave-wingfoil prompt, got {outcome.CommandKind}: {outcome.ReceiptLine}");
            Require(studio.ActiveWingBrief?.RawUserPrompt == rawMultiLineBrief,
                "ActiveWingBrief.RawUserPrompt must retain the user's exact verbatim multi-line prompt.");

            var consentCard = studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single();
            Click(consentCard.ShowPacketButton);
            StudioDesktopTests.WaitIdle(controller, studio);
            Require(consentCard.PacketPreviewBox.IsVisible, "Clicking Show packet must reveal CouncilPacketPreviewBox.");
            string renderedPacket = consentCard.PacketPreviewBox.Text ?? "";
            Require(CollectText(consentCard).Contains($"design packet of {System.Text.Encoding.UTF8.GetByteCount(consentCard.PacketPreviewBox.Text!).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} bytes", StringComparison.Ordinal),
                "The consent does not show the UTF-8 size of the real packet.");

            string[] verbatimClauses =
            [
                "\"userPrompt\":",
                "F4 foils Orca, F-one foils Sk8, KT Atlas",
                "Eppler pressure recovery foil sections",
                "sheered elliptical, more rake/curve to the LE than the TE",
                "rounded corners on both LE and TE",
                "anhedral with a flipped up tip to help minimize ventilation in large breaches of the tip"
            ];
            foreach (string clause in verbatimClauses)
            {
                Require(renderedPacket.Contains(clause, StringComparison.Ordinal),
                    $"Rendered CouncilPacketPreviewBox lost verbatim user clause '{clause}':\n{renderedPacket}");
            }

            // Decline before sending, then open the parameter walkthrough (/grill), enter an 'Other…' custom goal override,
            // click Apply & Re-run, and verify CouncilPacketPreviewBox retains BOTH the original verbatim prompt AND the override!
            studio.DeclineCouncilConsent();
            DrainUi(window);

            var grillOutcome = Wait(studio.ExecuteCommandAsync("/grill"));
            StudioDesktopTests.WaitIdle(controller, studio);
            Require(grillOutcome.Succeeded, $"Expected /grill to open StudioInfeasibleGrillCard, got {grillOutcome.ReceiptLine}");

            var grillCard = Need<CfdWorkbench.Desktop.Common.InfeasibleGrillCard>(studio, "StudioInfeasibleGrillCard");
            var otherBox = Need<TextBox>(grillCard, "GrillGlobalOtherInput");
            otherBox.Text = "Keep moustache tip flip and cap top speed target at 23 kn for tighter bottom turns";
            DrainUi(window);

            Click(Need<Button>(grillCard, "GrillApplyRerunButton"));
            Wait(studio.ActiveAdjustment);
            StudioDesktopTests.WaitIdle(controller, studio);

            Require(studio.IsCouncilConsentPending, "Applying InfeasibleGrillCard adjustment must prepare a fresh CouncilConsentCard.");
            var secondCard = studio.GetLogicalDescendants().OfType<CouncilConsentCard>().Single();

            // Verify in-situ backend model picker & coordinator selector right inside CouncilConsentCard (without opening Settings)!
            var anthCheck = Need<CheckBox>(secondCard, "CouncilSeatCheck_Anthropic");
            var oaiCheck = Need<CheckBox>(secondCard, "CouncilSeatCheck_OpenAiCompatible");
            var gemCheck = Need<CheckBox>(secondCard, "CouncilSeatCheck_GoogleGemini");
            var coordCombo = Need<ComboBox>(secondCard, "CouncilCoordinatorPicker");
            Require(anthCheck.IsChecked == true && oaiCheck.IsChecked == true && gemCheck.IsChecked == true,
                "All 3 evaluated providers must be checked in-situ on CouncilConsentCard.");
            string hash3Seats = secondCard.CurrentConsent.ConsentId;
            Equal(3, secondCard.CurrentConsent.Seats.Count);

            // Uncheck OpenAI in-situ -> rebinds live to 2-seat council (Anthropic + Gemini) with new ConsentId and at most 8 x 2 calls.
            oaiCheck.IsChecked = false;
            DrainUi(window);
            Equal(2, secondCard.CurrentConsent.Seats.Count);
            Require(secondCard.CurrentConsent.ConsentId != hash3Seats && secondCard.ApproveButton.IsEnabled,
                "Unchecking 1 of 3 seats in-situ must rebind ConsentId live and keep Send enabled at 2-seat quorum.");
            Require((secondCard.SummaryControl.Text ?? "").Contains("Up to 16 model calls; up to 32 requests", StringComparison.Ordinal),
                $"Expected the bound of 2 seats, 16 model calls, after unchecking 1 seat, got '{secondCard.SummaryControl.Text}'");

            // Unchecking a 2nd seat drops below 2-model quorum -> disables Send and displays calm quorum notice!
            gemCheck.IsChecked = false;
            DrainUi(window);
            Require(!secondCard.ApproveButton.IsEnabled && secondCard.QuorumNoticeControl.IsVisible,
                "Dropping below 2 checked models in-situ must disable CouncilApproveButton and show CouncilQuorumNoticeText.");

            // Re-check Google Gemini and switch Coordinator in-situ to Google Gemini!
            gemCheck.IsChecked = true;
            DrainUi(window);
            Require(secondCard.ApproveButton.IsEnabled && !secondCard.QuorumNoticeControl.IsVisible,
                "Restoring 2 checked models must re-enable CouncilApproveButton.");
            coordCombo.SelectedIndex = 1; // Google Gemini
            DrainUi(window);
            Equal(AssistantProviderKind.GoogleGemini, secondCard.CurrentConsent.CoordinatorProvider);
            AssertCleanTextTree(secondCard, "CouncilConsentCard(InSituPicker)");

            Click(secondCard.ShowPacketButton);
            StudioDesktopTests.WaitIdle(controller, studio);
            string secondPacket = secondCard.PacketPreviewBox.Text ?? "";
            Require(secondPacket.Contains("Eppler pressure recovery foil sections", StringComparison.Ordinal) &&
                    secondPacket.Contains("F4 foils Orca, F-one foils Sk8, KT Atlas", StringComparison.Ordinal) &&
                    secondPacket.Contains("Keep moustache tip flip and cap top speed target at 23 kn for tighter bottom turns", StringComparison.Ordinal),
                $"Post-grilling CouncilPacketPreviewBox must retain both original verbatim prompt and 'Other' custom override:\n{secondPacket}");
            studio.DeclineCouncilConsent();
        }
        finally
        {
            window.Close();
        }
    }
}
