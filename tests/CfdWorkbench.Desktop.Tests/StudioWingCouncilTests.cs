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
    }

    private static void CheckSettingsMultiProviderAndCouncilRoster()
    {
        var themes = new[] { ThemeVariant.Light, ThemeVariant.Dark, ThemeVariant.Default };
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
                    Require(providerPicker.Items.Count == 3, $"ProviderPicker must list 3 providers, got {providerPicker.Items.Count}.");

                    // Enable OpenAI-compatible and Google Gemini profiles.
                    Need<CheckBox>(dlg, "OpenAiEnabledCheck").IsChecked = true;
                    DrainUi(dlg);
                    Need<CheckBox>(dlg, "GeminiEnabledCheck").IsChecked = true;
                    DrainUi(dlg);

                    Require(councilSection.IsVisible, "Council section must appear once >= 2 profiles are enabled.");
                    Require(Need<Grid>(dlg, "ActiveProviderRow").IsVisible, "Active provider selector must appear with >= 2 enabled profiles.");

                    // Switch to Google Gemini profile card and verify curated default + non-frontier refusal.
                    Click(Need<Button>(dlg, "SelectGeminiCardButton"));
                    DrainUi(dlg);
                    var modelBox = Need<TextBox>(dlg, "ModelIdBox");
                    var endpointBox = Need<TextBox>(dlg, "EndpointUrlBox");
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
                    Require(seatAnt.IsEnabled && seatOai.IsEnabled && seatGem.IsEnabled,
                        "All 3 council roster checkboxes must enable once keys and live eval v3.0 receipts exist.");

                    seatAnt.IsChecked = true;
                    seatOai.IsChecked = true;
                    seatGem.IsChecked = true;
                    DrainUi(dlg);

                    var coordPicker = Need<ComboBox>(dlg, "CoordinatorModelPicker");
                    Require(coordPicker.IsEnabled && coordPicker.Items.Count == 3,
                        $"Coordinator picker must list 3 roster members, got {coordPicker.Items.Count}.");
                    coordPicker.SelectedIndex = 2; // Google Gemini
                    DrainUi(dlg);

                    var boundText = Need<TextBlock>(dlg, "CouncilBoundText");
                    Require(boundText.IsVisible && (boundText.Text ?? "").Contains("up to 10 model calls", StringComparison.Ordinal),
                        $"Expected COPY-1808 bound line with 10 calls, got '{boundText.Text}'.");

                    var savedV2 = Wait(dlg.SaveSettingsNowAsync());
                    DrainUi(dlg);
                    Require(savedV2.Succeeded, $"Saving valid v2 3-provider council settings failed: {savedV2.Message}");
                    Require(controller.Assistant.CurrentSettings.CouncilRoster.Count == 3 &&
                            controller.Assistant.CurrentSettings.CoordinatorProvider == AssistantProviderKind.GoogleGemini,
                        "Saved AssistantSettings v2 did not persist 3-seat roster and Google Gemini coordinator.");

                    // Busy-seat lock while a council run uses Google Gemini.
                    Click(Need<Button>(dlg, "SelectGeminiCardButton"));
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
                consentText.Contains("32,768 bytes", StringComparison.Ordinal) &&
                consentText.Contains("Packet hash b3:", StringComparison.Ordinal),
            $"Consent card missing UX-MRC-3 disclosures:\n{consentText}");

        // Show packet toggles canonical byte-exact packet text.
        Click(consentCard.ShowPacketButton);
        f.WaitIdle();
        Require(consentCard.PacketPreviewBox.IsVisible && consentCard.PacketPreviewBox.Text!.Contains("downwind", StringComparison.OrdinalIgnoreCase),
            "Show packet must reveal canonical packet preview.");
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

    // ---------------------------------------------------------------- Helpers & deterministic fakes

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

    private enum FakeCouncilMode { FullConverged, DegradedAndLean, AllVetoed, WaitUntilCancelled }

    private sealed class DeterministicFakeCouncil(
        byte[] pickBytes, string pickHash, string pickBlake3,
        byte[] runnerBytes, string runnerHash, string runnerBlake3,
        FakeCouncilMode mode) : IMultiModelRigorCouncil
    {
        public int PreviewCalls { get; private set; }
        public int RunCalls { get; private set; }
        public List<string> ReportedStages { get; } = [];
        public TaskCompletionSource<bool> EnteredRun { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<CouncilBatchConsent> PreviewAsync(
            WingDesignBrief brief,
            IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator,
            int seed,
            CancellationToken ct)
        {
            PreviewCalls++;
            string canonical = $"{{\"discipline\":\"{brief.Discipline}\",\"loadN\":{brief.LoadN},\"seed\":{seed}}}";
            string packetHash = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(canonical));
            var packet = new CouncilContextPacket(canonical, packetHash, brief.BriefBlake3, seed);
            var versions = new Dictionary<string, string> { ["open"] = "1.0", ["collaborate"] = "1.0", ["disconfirm"] = "1.0", ["converge"] = "1.0", ["rulebook"] = "1.0" };
            return Task.FromResult(new CouncilBatchConsent("consent-test-1", packet, seats, coordinator, versions, Accepted: false));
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

    private static void SeedThreeEvaluatedProviders(AssistantRuntimeHub hub)
    {
        hub.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-council-test-key-111111");
        hub.SaveKey(AssistantProviderKind.OpenAiCompatible, "sk-oai-council-test-key-222222");
        hub.SaveKey(AssistantProviderKind.GoogleGemini, "AIzaSyCouncilTestKey333333333333333333");

        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Select(def => def.Reserved
                ? new AssistantEvalItemResult(def.ItemId, def.Title, 0, 0, 0.0, def.Threshold, true, false)
                : new AssistantEvalItemResult(def.ItemId, def.Title, def.Cases.Count, def.Cases.Count, 1.0, def.Threshold, false, true))
            .ToArray();

        var pAnt = new ProviderProfile(AssistantProviderKind.Anthropic, true, AssistantSettings.DefaultAnthropicEndpoint, FrontierModelId.DefaultFor(AssistantProviderKind.Anthropic));
        var pOai = new ProviderProfile(AssistantProviderKind.OpenAiCompatible, true, AssistantSettings.DefaultOpenAiEndpoint, FrontierModelId.DefaultFor(AssistantProviderKind.OpenAiCompatible));
        var pGem = new ProviderProfile(AssistantProviderKind.GoogleGemini, true, AssistantSettings.DefaultGeminiEndpoint, FrontierModelId.DefaultFor(AssistantProviderKind.GoogleGemini));

        var now = DateTimeOffset.UtcNow;
        var receipts = new[]
        {
            AssistantEvalSuite.BuildReceipt(pAnt.ProviderKind, pAnt.EndpointUrl, pAnt.FrontierModelId, now, items, AssistantEvalMode.Live),
            AssistantEvalSuite.BuildReceipt(pOai.ProviderKind, pOai.EndpointUrl, pOai.FrontierModelId, now, items, AssistantEvalMode.Live),
            AssistantEvalSuite.BuildReceipt(pGem.ProviderKind, pGem.EndpointUrl, pGem.FrontierModelId, now, items, AssistantEvalMode.Live)
        };

        var settings = new AssistantSettings(
            Format: AssistantSettings.FormatId,
            Version: AssistantSettings.CurrentVersion,
            Providers: [pAnt, pOai, pGem],
            ActiveProvider: AssistantProviderKind.Anthropic,
            CouncilRoster: [AssistantProviderKind.Anthropic, AssistantProviderKind.OpenAiCompatible, AssistantProviderKind.GoogleGemini],
            CoordinatorProvider: AssistantProviderKind.GoogleGemini,
            EvalReceipts: receipts);
        var saved = Wait(hub.SaveSettingsAsync(settings));
        Require(saved.Succeeded, $"Seeding 3 evaluated providers failed: {saved.Message}");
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
}
