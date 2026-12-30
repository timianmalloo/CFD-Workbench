using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// W4 track E2, E row item 3: one Desktop check per guided story id (docs/specs/guided-ai-assistant.md A7), each driving the real
/// sidebar through <c>GuidedAssistantService</c> against <see cref="LoopbackServer"/> with authored replies under
/// <c>tests/fixtures/assistant-replies/desktop/guided/</c>. The v3 receipt is minted through the settings dialog's live eval on the
/// same loopback (H6: never <c>BuildReceipt</c>, never <c>SeedPassingLiveReceiptAsync</c>). Registered from <c>--wave11-ai</c>;
/// select with <c>CFD_TEST_ONLY=GuidedDesktop_</c>.
/// </summary>
public static class GuidedDesktopStoryTests
{
    private const string KbId = "kb:analysis-cavitation-screen";

    public static void Run()
    {
        DesktopChecks.Check("GuidedDesktop_GAI01a_NoKey_NoTooltips_NoRequests", NoKey);
        DesktopChecks.Check("GuidedDesktop_GAI01b_GuideTab_RankedNextSteps", GuideTabRanked);
        DesktopChecks.Check("GuidedDesktop_GAI02a_TooltipCard_ClearOfHandle_EscapeRestoresFocus", TooltipCard);
        DesktopChecks.Check("GuidedDesktop_GAI02b_TooltipsOff_NoPins", TooltipsOff);
        DesktopChecks.Check("GuidedDesktop_GAI03a_AskTab_GroundedAnswerCited", AskGrounded);
        DesktopChecks.Check("GuidedDesktop_GAI03b_AskTab_WithheldNotice", AskWithheld);
        DesktopChecks.Check("GuidedDesktop_GAI04a_RounderTip_DiffRows_ApplyOneUndo", RounderTip);
        DesktopChecks.Check("GuidedDesktop_GAI04b_Refused_UseMaxRepair", RefusedUseMax);
        DesktopChecks.Check("GuidedDesktop_GAI05a_HoldPolicyToggle_Replans", HoldPolicy);
        DesktopChecks.Check("GuidedDesktop_GAI06a_ProfilePreview_Preserved", ProfilePreview);
        DesktopChecks.Check("GuidedDesktop_GAI06a_SectionOverlay_ProposedTokenPixel_GoneAfterDiscard", SectionOverlay);
        DesktopChecks.Check("GuidedDesktop_GAI07a_SweepPreview_Overlay", SweepOverlay);
        DesktopChecks.Check("GuidedDesktop_GAI08a_BaseDrift_RefreshOverCurrent", BaseDrift);
        DesktopChecks.Check("GuidedDesktop_GAI08b_InspectPayload_ByteCountHash", InspectPayload);
        DesktopChecks.Check("GuidedDesktop_GAI08c_UndoLastAiEdit_ByteIdentical", UndoLastAiEdit);
        DesktopChecks.Check("GuidedDesktop_Receipt_V2LocksGuided_KeepsProposals_V3MintedThroughSettingsUnlocks", ReceiptLockout);
        DesktopChecks.Check("GuidedDesktop_Freshness_RunAndEdit_ReachGuideTab", Freshness);
        DesktopChecks.Check("GuidedDesktop_Telemetry_ActionRecorded_ReachesDesktop", Telemetry);
        DesktopChecks.Check("GuidedDesktop_Fr118_CfdCheck_RefusedRunsFolder_WritesEventWithItsCause", CfdCheckRefusedFolderTelemetry);
        DesktopChecks.Check("GuidedDesktop_Fr123_CfdCheck_RunsRootIoFailure_WritesEventWithCodeOnly", CfdCheckRunsRootIoTelemetry);
        DesktopChecks.Check("GuidedDesktop_Fr054_EveryContractMemberHasAProductReader_ProvenInTheCompiledIl", ProductReaderAudit);
        DesktopChecks.Check("GuidedDesktop_Fr054_ProductReaderAudit_RejectsAPlantedPropertyNothingReads", ProductReaderAuditRejectsPlantedUnreadProperty);
        DesktopChecks.Check("GuidedDesktop_Fr038_Timeout_CopyAndRetry", TimeoutRetry);
        DesktopChecks.Check("GuidedDesktop_Fr038_RateLimit_RetryAfterCopyAndRetry", RateLimitRetry);
        DesktopChecks.Check("GuidedDesktop_Fr038_Loop_GoalCandidateCadEditReanalysisOptimizeSeed_SeedsArea4", Fr038Loop);
        DesktopChecks.Check("GuidedDesktop_Fr038_Trend_TwoAppliedEdits_TwoRowsInOrder", Fr038Trend);
        DesktopChecks.Check("GuidedDesktop_Fr038_CadToNotebookReentry_KeepsAppliedRevision", Fr038Reentry);
        DesktopChecks.Check("GuidedDesktop_GAI02a_OpenControl_FocusesNamedPropertiesControl", OpenControlFocus);
        DesktopChecks.Check("GuidedDesktop_A11y_FocusFollowsTheFlow_PreviewDiscardCancelFailure", FocusFollowsFlow);
        DesktopChecks.Check("GuidedDesktop_A11y_TooltipCardButtonsNameTheStep_SpotlightNeverSilent", TooltipNamesAndSpotlightFeedback);
        DesktopChecks.Check("GuidedDesktop_A11y_GhostBaselineDashed_AcceptedNotDimmed", GhostBaselineDashed);
    }

    // ---- ux-accessibility Adversary findings (WCAG 2.4.3, 4.1.2, 1.4.1, 1.4.11) -----------------------------------------------

    private static Control? Focused(Rig rig) => rig.Window.FocusManager?.GetFocusedElement() as Control;

    private static void RequireFocus(Rig rig, string name, string when) =>
        Require(Focused(rig)?.Name == name, $"{when}: focus is on {Focused(rig)?.Name ?? Focused(rig)?.GetType().Name ?? "nothing"}, not {name}");

    private static void FocusFollowsFlow() => WithRig(Baseline(), key: true, rig =>
    {
        // A proposed change is announced by moving focus to it (the Blocker: focus stayed on the hidden Send button).
        rig.PreviewEdit("Make the tip rounder", "edit-rounder-tip.json");
        RequireFocus(rig, "ApplyChangeButton", "the preview is ready");
        Require((Avalonia.Automation.AutomationProperties.GetHelpText(Need<Button>(rig.Sidebar, "ApplyChangeButton")) ?? "").Contains("ready", StringComparison.Ordinal),
            "Apply Change does not say the proposed change is ready");
        Click(rig, Need<Button>(rig.Sidebar, "DiscardPreviewButton"));
        rig.Settle();
        RequireFocus(rig, "PromptBox", "after Discard");
        // A failure state takes focus to Retry.
        rig.SelectTab("AskTab");
        rig.Ask("What is my wing area?", "state-rate-limit.json");
        RequireFocus(rig, "GuidedSendButton", "the consent step opened");
        rig.Send();
        RequireFocus(rig, "GuidedRetryButton", $"the rate-limit state ('{Text(rig.Sidebar, "GuidedStateText")}', Retry shown {Need<Button>(rig.Sidebar, "GuidedRetryButton").IsEffectivelyVisible})");
        // Cancel at the consent step returns focus to where the flow started (last: a cancelled call leaves its pinned reply queued).
        rig.Ask("What is my wing area?", "qa-grounded.json");
        Click(rig, Need<Button>(rig.Sidebar, "GuidedCancelButton"));
        rig.PumpGuided();
        RequireFocus(rig, "AskBox", "after Cancel");
    });

    private static void TooltipNamesAndSpotlightFeedback() => WithRig(SharpTip(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("GuideTab");
        Click(rig, Need<Button>(rig.Sidebar, "Spotlight_tip-round-flat"));
        rig.Settle();
        foreach (string name in new[] { "TooltipDoWithAiButton", "TooltipAskWhyButton", "TooltipOpenControlButton", "TooltipDismissButton" })
        {
            string spoken = Avalonia.Automation.AutomationProperties.GetName(Need<Button>(rig.Sidebar, name)) ?? "";
            Require(spoken.EndsWith("Round the tip corners", StringComparison.Ordinal), $"{name} is announced as '{spoken}', without the step");
        }
        Click(rig, Need<Button>(rig.Sidebar, "TooltipDismissButton"));
        rig.Settle();
        // Spotlight on a step whose control is not in CAD says so instead of doing nothing.
        Click(rig, Need<Button>(rig.Sidebar, "Spotlight_run-vlm-sweep"));
        rig.Settle();
        var status = Need<TextBlock>(rig.Sidebar, "GuideStatusText");
        Require(status.IsEffectivelyVisible && (status.Text ?? "").Length > 0, "Spotlight on an Analysis step did nothing and said nothing");
    });

    private static void GhostBaselineDashed() => WithRig(Baseline(), key: true, rig =>
    {
        var plan = Need<Control>(rig.Host.ModelView, "PlanCanvas");
        rig.PreviewEdit("Make the outline more swept in leading edge and more straight in trailing edge", "edit-sweep.json");
        rig.Settle();
        Require(Reflect(plan, "GuidedBaselineDashed") is true, "the accepted outline is not dashed under a guided preview (non-colour encoding)");
        Require(Reflect(plan, "AcceptedOpacity") is 1.0, $"the accepted wing and its handles are dimmed to {Reflect(plan, "AcceptedOpacity")}");
    });

    // ---- FR-038: the loop, the trend, re-entry -------------------------------------------------------------------------------

    private static void Fr038Loop() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("GuideTab");
        Need<TextBox>(rig.Sidebar, "GoalBox").Text = "A 90 kg advanced wingfoil-surf rider, span under 950 mm";
        rig.Step("SetGoalButton", "loop-goal.json");
        Require(Text(rig.Sidebar, "GoalSummaryText") == "90 kg advanced wingfoil-surf brief with a 950 mm span cap.",
            $"the goal step shows '{Text(rig.Sidebar, "GoalSummaryText")}'");
        rig.Step("ProposeCandidateButton", "loop-candidate.json");
        string candidate = Text(rig.Sidebar, "CandidateSummaryText");
        Require(candidate.Contains("930.0 mm", StringComparison.Ordinal) && candidate.Contains("845.0 cm²", StringComparison.Ordinal),
            $"the candidate step shows '{candidate}'");
        string baseSource = rig.Controller.AcceptedSource;
        rig.ApplyEdit("Make the tip rounder", "edit-rounder-tip.json");
        Require(rig.Controller.AcceptedSource != baseSource, "the loop's CAD edit did not commit");
        Require(rig.Controller.AssistantComponent.RecentGuidedActions.Any(a => a.ActionKind == "reanalysis"), "no re-analysis after the apply");
        Require(Text(rig.Sidebar, "FeedbackText").Contains("Next:", StringComparison.Ordinal), $"the apply names no next step: '{Text(rig.Sidebar, "FeedbackText")}'");
        Require(rig.TrendRows().Length == 1, $"the trend has {rig.TrendRows().Length} rows after one apply");
        rig.SelectTab("GuideTab");
        rig.Step("SeedOptimizeButton", "loop-optimize-seed.json");
        var sweeps = rig.Controller.Sweeps;
        Require(rig.Controller.IsSweeps && sweeps.ActiveSubTab == CfdWorkbench.Desktop.Sweeps.SweepSubTab.Optimize,
            $"the optimize seed did not open Area 4's Optimize tab (sweeps {rig.Controller.IsSweeps}, tab {sweeps.ActiveSubTab})");
        Require(sweeps.OptMaxEvaluations == 60 && sweeps.OptSeed == 7, $"Area 4 is seeded with {sweeps.OptMaxEvaluations} evaluations, seed {sweeps.OptSeed}");
        Require(rig.GuidedRequests == 4, $"the loop sent {rig.GuidedRequests} requests, not 4 (goal, candidate, edit, optimize seed)");
    });

    private static void Fr038Trend() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.ApplyEdit("Make the tip rounder", "edit-rounder-tip.json");
        rig.ApplyEdit("Make the AR 10", "edit-ar10.json");
        string[] rows = rig.TrendRows();
        Require(rows.Length == 2 && rows[0].StartsWith("Edit 1:", StringComparison.Ordinal) && rows[0].Contains("AR 7.52", StringComparison.Ordinal)
            && rows[1].StartsWith("Edit 2:", StringComparison.Ordinal) && rows[1].Contains("AR 10.00", StringComparison.Ordinal),
            $"the trend reads [{string.Join(" | ", rows)}]");
        Require(Need<Control>(rig.Sidebar, "TrendPanel").IsEffectivelyVisible, "the trend is not shown");
    });

    private static void Fr038Reentry() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.ApplyEdit("Make the tip rounder", "edit-rounder-tip.json");
        string applied = rig.Controller.AcceptedSource;
        var reentry = Need<Button>(rig.Sidebar, "ContinueInNotebookButton");
        Require(reentry.IsEffectivelyVisible && reentry.IsEnabled, "no way back to the notebook after a CAD edit");
        Click(rig, reentry);
        rig.Settle();
        Require(rig.Controller.IsNotebook && Need<Control>(rig.Host.ModelView, "NotebookWorkspace").IsEffectivelyVisible, "the notebook did not open");
        Require(rig.Controller.AcceptedSource == applied, "re-entry changed the applied revision");
    });

    private static void OpenControlFocus() => WithRig(SharpTip(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("GuideTab");
        Click(rig, Need<Button>(rig.Sidebar, "Spotlight_tip-round-flat"));
        rig.Settle();
        Require(rig.TooltipOpen, "Spotlight did not open the card");
        Click(rig, Need<Button>(rig.Sidebar, "TooltipOpenControlButton"));
        rig.Settle();
        var focused = rig.Window.FocusManager?.GetFocusedElement() as Control;
        Require(focused?.Name == "TipCornerShapeControl", $"Open control focused {focused?.Name ?? focused?.GetType().Name ?? "nothing"}, not TipCornerShapeControl");
        Require(!rig.TooltipOpen, "Open control left the card open");
    });

    // ---- GAI-01 ---------------------------------------------------------------------------------------------------------------

    private static void NoKey() => WithRig(Baseline(), key: false, rig =>
    {
        rig.OpenSidebar();
        Require(Need<Button>(rig.Sidebar, "ConfigureKeyButton").IsEffectivelyVisible, "no key: Configure key is not offered");
        Require(Text(rig.Sidebar, "StatusDetailText") == AssistantCopy.NoKeyNotice, "no key: the no-key card is not shown");
        rig.SelectTab("GuideTab");
        var rows = rig.HintTitles();
        Require(rows.Length > 0, "no key: the Guide tab lists no deterministic next step");
        foreach (var button in rig.HintButtons("DoWithAi_"))
            Require(!button.IsEnabled, $"no key: {button.Name} is enabled");
        Click(rig.HintButtons("Spotlight_")[0]);
        rig.Settle();
        Require(!rig.TooltipOpen, "no key: a contextual tooltip opened");
        // Manual CAD and the Property grid work identically.
        rig.Controller.Select(new Selection.Foil());
        rig.Settle();
        string before = rig.Controller.AcceptedSource;
        Type(rig.Controller, rig.Window, Need<TextBox>(rig.Host.Properties, "TipLeCornerInput"), "14");
        Require(rig.Controller.AcceptedSource != before, "no key: a manual corner edit did not commit");
        Require(rig.Server.RequestCount == 0, $"no key: the loopback saw {rig.Server.RequestCount} requests");
    });

    private static void GuideTabRanked() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("GuideTab");
        var rows = rig.HintTitles();
        Require(rows.SequenceEqual(["1. Run a first analysis"]), $"the baseline's ranked next steps are [{string.Join(" | ", rows)}]");
        foreach (string prefix in new[] { "OpenManually_", "Spotlight_", "DoWithAi_" })
            Require(rig.HintButtons(prefix).Length == rows.Length, $"a next step lacks its {prefix.TrimEnd('_')} action");
        Require(!rig.HintButtons("DoWithAi_")[0].IsEnabled, "Do with AI is enabled on a step with no AI starter");
        Require(rig.GuidedRequests == 0, $"the Guide tab sent {rig.GuidedRequests} requests (0 LLM tokens)");
        Lab01Clean(string.Join(" ", rows));
    });

    // ---- GAI-02 ---------------------------------------------------------------------------------------------------------------

    private static void TooltipCard() => WithRig(SharpTip(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("GuideTab");
        Require(rig.HintTitles().Any(t => t.EndsWith("Round the tip corners", StringComparison.Ordinal)),
            $"a sharp tip ranks no 'Round the tip corners' step: [{string.Join(" | ", rig.HintTitles())}]");
        var spotlight = Need<Button>(rig.Sidebar, "Spotlight_tip-round-flat");
        spotlight.Focus();
        Click(rig, spotlight);
        rig.Settle();
        Require(rig.TooltipOpen, "Spotlight control did not open the contextual tooltip card (Tooltips: On is the default)");
        var popup = Need<Popup>(rig.Sidebar, "TooltipCardPopup");
        Require(popup.PlacementTarget?.Name == "TipCornerShapeControl", $"the card is anchored to {popup.PlacementTarget?.Name ?? "nothing"}");
        Require(Text(rig.Sidebar, "TooltipCardTitleText") == "Round the tip corners", "the card does not name the step");
        Require(Text(rig.Sidebar, "TooltipCardWhyText").Length > 0, "the card does not say why the step is prioritized");
        foreach (string name in new[] { "TooltipDoWithAiButton", "TooltipAskWhyButton", "TooltipOpenControlButton", "TooltipDismissButton" })
            Require(Need<Button>(rig.Sidebar, name).IsEffectivelyVisible, $"the card does not offer {name}");
        // Clear of the geometry: the card's screen rectangle does not overlap the plan view where the handles are.
        var card = Need<Control>(rig.Sidebar, "ContextualTooltipCard");
        var plan = Need<Control>(rig.Host.ModelView, "PlanCanvas");
        if (plan.IsEffectivelyVisible)
        {
            Rect cardRect = ScreenRect(card), planRect = ScreenRect(plan);
            Require(!cardRect.Intersects(planRect), $"the card {cardRect} overlaps the plan view {planRect}");
        }
        Key(card, Avalonia.Input.Key.Escape);
        rig.Settle();
        Require(!rig.TooltipOpen, "Escape did not close the card");
        var focused = rig.Window.FocusManager?.GetFocusedElement();
        Require(ReferenceEquals(focused, spotlight), $"Escape left focus on {(focused as Control)?.Name ?? focused?.GetType().Name ?? "nothing"}, not on Spotlight");
        // Do with AI from the card: the Edit tab with the step's starter prompt, at the consent step (nothing sent).
        Click(rig, spotlight);
        rig.Settle();
        Click(rig, Need<Button>(rig.Sidebar, "TooltipDoWithAiButton"));
        rig.WaitFor(() => Need<Control>(rig.Sidebar, "GuidedConsentCard").IsEffectivelyVisible, "the consent card after Do with AI");
        Require(Need<TabControl>(rig.Sidebar, "GuidedTabs").SelectedItem == Need<TabItem>(rig.Sidebar, "EditTab"), "Do with AI did not open the Edit tab");
        Require(Need<TextBox>(rig.Sidebar, "PromptBox").Text == "Make the tip rounder", "Do with AI did not carry the step's starter prompt");
        Require(rig.GuidedRequests == 0, "Do with AI sent a request before consent");
        Click(rig, Need<Button>(rig.Sidebar, "GuidedCancelButton"));
        rig.PumpGuided();
    });

    private static void TooltipsOff() => WithRig(SharpTip(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("GuideTab");
        var toggle = Need<ToggleButton>(rig.Sidebar, "TooltipsToggle");
        Require(toggle.IsChecked == true, "Tooltips: On is not the default");
        Click(rig, toggle);
        rig.Settle();
        DesktopChecks.PumpToCompletion(Task.Run(async () => { while (rig.Controller.Assistant.CurrentSettings.ShowContextualTooltips) await Task.Delay(10); }),
            "the toggle saves", TimeSpan.FromSeconds(5));
        var stored = Await(rig.Controller.Assistant.SettingsStore.LoadSettingsAsync());
        Require(!stored.Settings.ShowContextualTooltips, "Tooltips: Off was not persisted through ShowContextualTooltips");
        Click(rig, Need<Button>(rig.Sidebar, "Spotlight_tip-round-flat"));
        rig.Settle();
        Require(!rig.TooltipOpen, "Tooltips: Off, yet Spotlight opened a tooltip card");
        rig.SelectTab("EditTab");
        Require(Need<TextBox>(rig.Sidebar, "PromptBox").IsEnabled && Need<Button>(rig.Sidebar, "SubmitButton").IsEnabled,
            "Tooltips: Off made the sidebar unusable");
    });

    // ---- GAI-03 ---------------------------------------------------------------------------------------------------------------

    private static void AskGrounded() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.RunAnalysis();
        string readout = rig.FirstAnalysisReadout();
        rig.OpenSidebar();
        rig.SelectTab("AskTab");
        string live = Text(rig.Sidebar, "LiveReadoutsText");
        Require(live.Contains("1079.1", StringComparison.Ordinal), $"the live readouts do not carry S = 1079.1 cm2: '{live}'");
        rig.Ask("What are my takeoff speed and cavitation margin at 22 kn?", "qa-grounded.json");
        string payload = Need<TextBox>(rig.Sidebar, "PayloadPreviewBox").Text ?? "";
        Require(payload.Contains("1079.1", StringComparison.Ordinal), "the live wing context is not in the consented payload");
        Require(payload.Contains(readout, StringComparison.Ordinal), $"the live analysis readout '{readout}' is not in the payload (live analysis context)");
        rig.Send();
        Require(Text(rig.Sidebar, "AskAnswerText") == "The planform area S is 1079.1 cm2 and the aspect ratio is 7.51.",
            $"the grounded answer is not shown: '{Text(rig.Sidebar, "AskAnswerText")}'");
        Require(Text(rig.Sidebar, "AskCitationsText").Contains(KbId, StringComparison.Ordinal), "the answer's citation is not shown");
        Require(!Need<Control>(rig.Sidebar, "AskWithheldText").IsVisible, "a grounded answer shows the withheld notice");
        Require(rig.GuidedRequests == 1, $"the Ask tab sent {rig.GuidedRequests} requests, not 1");
    });

    private static void AskWithheld() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("AskTab");
        rig.Ask("What is the stall angle?", "qa-ungrounded.json");
        rig.Send();
        var withheld = Need<TextBlock>(rig.Sidebar, "AskWithheldText");
        Require(withheld.IsEffectivelyVisible && (withheld.Text ?? "").Length > 0, "an ungrounded numeral is not withheld with a notice");
        Require(!Text(rig.Sidebar, "AskAnswerText").Contains("19.4", StringComparison.Ordinal), "the withheld prose is shown");
        Require(Need<Control>(rig.Sidebar, "LiveReadoutsText").IsEffectivelyVisible, "the live readouts are hidden with the withheld notice");
    });

    // ---- GAI-04..07: conversational CAD edits ---------------------------------------------------------------------------------

    private static void RounderTip() => WithRig(Baseline(), key: true, rig =>
    {
        string baseSource = rig.PreviewEdit("Make the tip rounder", "edit-rounder-tip.json");
        rig.RequireRows("Leading tip corner: 12.0 → 24.0 mm (Stated)", "Trailing tip corner: 8.0 → 10.0 mm (Stated)",
            "Span: 900.0 → 900.0 mm (Preserved)", "Area: 1079.1 → 1077.0 cm² (Derived)", "Aspect ratio: 7.51 → 7.52 (Derived)",
            "Tip chord (flat edge): 98.8 → 83.9 mm (Derived)");
        rig.ApplyOneUndoStep(baseSource);
    });

    private static void RefusedUseMax() => WithRig(Baseline(), key: true, rig =>
    {
        string baseSource = rig.PreviewEdit("Make the leading tip corner 95 mm", "edit-corner-95.json");
        Require(!Need<Button>(rig.Sidebar, "ApplyChangeButton").IsEnabled, "Apply Change is enabled on a refused plan");
        string refusal = Text(rig.Sidebar, "GuidedRefusalText");
        Require(refusal.Contains("DSL-TIP-CORNER-BOUNDS", StringComparison.Ordinal), $"the refusal card does not name DSL-TIP-CORNER-BOUNDS: '{refusal}'");
        var repair = Need<Button>(rig.Sidebar, "UseMaxRepairButton");
        Require(repair.IsEffectivelyVisible && repair.Content as string == "Use 42.4 mm", $"the repair button reads '{repair.Content}', not 'Use 42.4 mm'");
        Require(rig.Controller.AcceptedSource == baseSource, "a refused plan changed the bytes");
        Click(rig, repair);
        rig.Settle();
        rig.RequireRows("Leading tip corner: 12.0 → 42.4 mm (Stated)");
        Require(Need<Button>(rig.Sidebar, "ApplyChangeButton").IsEnabled, "the repaired plan does not enable Apply Change");
        Require(rig.GuidedRequests == 1, $"the repair sent a request ({rig.GuidedRequests} in all)");
        Require(rig.Controller.AcceptedSource == baseSource, "the repair committed before Apply");
    });

    private static void HoldPolicy() => WithRig(Baseline(), key: true, rig =>
    {
        string baseSource = rig.PreviewEdit("Make the AR 10", "edit-ar10.json");
        Require(Need<Control>(rig.Sidebar, "HoldPolicyPanel").IsEffectivelyVisible, "the hold policy toggle is not shown");
        Require(Need<RadioButton>(rig.Sidebar, "HoldSpanOption").IsChecked == true, "Hold Span is not the default policy");
        rig.RequireRows("Span: 900.0 → 900.0 mm (Preserved)", "Area: 1079.1 → 810.0 cm² (Derived)", "Aspect ratio: 7.51 → 10.00 (Stated)");
        Click(rig, Need<RadioButton>(rig.Sidebar, "HoldAreaOption"));
        rig.Settle();
        rig.RequireRows("Span: 900.0 → 1038.8 mm (Derived)", "Area: 1079.1 → 1079.1 cm² (Preserved)");
        Require(rig.GuidedRequests == 1, $"switching the hold policy sent a request ({rig.GuidedRequests} in all)");
        rig.ApplyOneUndoStep(baseSource);
    });

    private static void ProfilePreview() => WithRig(Baseline(), key: true, rig =>
    {
        string baseSource = rig.PreviewEdit("More lift at lower speeds for earlier takeoff; keep the span and AR", "edit-profile.json");
        rig.RequireRows("Span: 900.0 → 900.0 mm (Preserved)", "Area: 1079.1 → 1079.1 cm² (Preserved)", "Aspect ratio: 7.51 → 7.51 (Preserved)");
        Require(Text(rig.Sidebar, "GuidedDisclosuresText").Length > 0, "the preview carries no local-tier disclosure");
        rig.ApplyOneUndoStep(baseSource);
    });

    // H7's section overlay: the profile edit's proposed section is drawn from the candidate bytes on the preview card's section
    // canvas, over the accepted section, in the guided token; nothing is drawn before the preview or after Discard.
    private static void SectionOverlay() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        var section = Need<Control>(rig.Sidebar, "GuidedSectionCanvas");
        Require(!section.IsEffectivelyVisible && SectionProbe(section) is null, "the section canvas shows a proposed section with no preview");
        rig.PreviewEdit("More lift at lower speeds for earlier takeoff; keep the span and AR", "edit-profile.json", mint: false);
        rig.Settle();
        Require(section.IsEffectivelyVisible, "the profile preview shows no section canvas");
        var at = SectionProbe(section) ?? throw new InvalidOperationException("the profile preview drew no proposed section");
        var token = TokenColor(section, "GuidedPreviewBrush");
        var pixel = PixelAt(rig.Window, section, at);
        Require(Near(pixel, token), $"the proposed section at {at} is {pixel}, not the token {token}");
        // The E4 ux-accessibility Major: a read-only overlay lists no editable vertices and names what it shows.
        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(section);
        Require(peer.GetChildren().Count == 0, $"the overlay lists {peer.GetChildren().Count} vertices to a screen reader");
        Require(peer.GetName().Contains("proposed", StringComparison.Ordinal), $"the overlay's accessible name is '{peer.GetName()}'");
        var inWindow = section.TranslatePoint(at, rig.Window) ?? throw new InvalidOperationException("the section canvas is not in the window");
        Click(rig, Need<Button>(rig.Sidebar, "DiscardPreviewButton"));
        rig.Settle();
        Require(SectionProbe(section) is null, "Discard left the proposed section on the section canvas");
        var after = PixelAt(rig.Window, rig.Window, inWindow);
        Require(!Near(after, token), $"after Discard the pixel at {inWindow} is {after}, still the preview token colour");
    });

    private static void SweepOverlay() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        var plan = Need<Control>(rig.Host.ModelView, "PlanCanvas");
        Require(Probe(plan) is null, "the plan view has a guided ghost with no preview");
        rig.PreviewEdit("Make the outline more swept in leading edge and more straight in trailing edge", "edit-sweep.json", mint: false);
        rig.RequireRows("Span: 900.0 → 900.0 mm (Preserved)", "Area: 1079.1 → 1149.0 cm² (Derived)", "Aspect ratio: 7.51 → 7.05 (Derived)");
        var at = Probe(plan) ?? throw new InvalidOperationException("the preview drew no proposed outline on the plan view");
        var token = TokenColor(plan, "GuidedPreviewBrush");
        Require(Near(PixelAt(rig.Window, plan, at), token), $"the proposed outline at {at} is {PixelAt(rig.Window, plan, at)}, not the token {token}");
        Require(!Need<Control>(rig.Sidebar, "GuidedSectionCanvas").IsEffectivelyVisible, "an outline-only edit shows a section overlay");
        Click(rig, Need<Button>(rig.Sidebar, "DiscardPreviewButton"));
        rig.Settle();
        Require(Probe(plan) is null, "Discard left the proposed outline on the plan view");
        Require(!Near(PixelAt(rig.Window, plan, at), token), "after Discard the plan pixel still has the preview token colour");
    });

    // ---- GAI-08 ---------------------------------------------------------------------------------------------------------------

    private static void BaseDrift() => WithRig(Baseline(), key: true, rig =>
    {
        rig.PreviewEdit("Make the tip rounder", "edit-rounder-tip.json");
        rig.Controller.Select(new Selection.Foil());
        rig.Settle();
        Type(rig.Controller, rig.Window, Need<TextBox>(rig.Host.Properties, "TipTeCornerInput"), "9");
        rig.Settle();
        Require(Need<Control>(rig.Sidebar, "BaseDriftText").IsEffectivelyVisible, "a manual edit under the preview shows no base drift");
        Require(!Need<Button>(rig.Sidebar, "ApplyChangeButton").IsEnabled, "Apply Change stays enabled over a drifted base");
        Click(rig, Need<Button>(rig.Sidebar, "RefreshOverCurrentButton"));
        rig.Settle();
        rig.RequireRows("Trailing tip corner: 9.0 → 10.0 mm (Stated)");
        Require(Need<Button>(rig.Sidebar, "ApplyChangeButton").IsEnabled, "the refreshed plan does not enable Apply Change");
        Require(rig.GuidedRequests == 1, $"Refresh sent a request ({rig.GuidedRequests} in all)");
    });

    private static void InspectPayload() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("AskTab");
        rig.Ask("Why is my takeoff speed what it is?", "qa-grounded.json");
        string size = Text(rig.Sidebar, "PayloadSizeText");
        Require(System.Text.RegularExpressions.Regex.IsMatch(size, @"^[0-9,]+ B \(UTF-8\)$"), $"the size label is not the byte count alone, with no limit: '{size}'");
        string hash = Text(rig.Sidebar, "PayloadHashText");
        Require(System.Text.RegularExpressions.Regex.IsMatch(hash, "[0-9a-f]{64}"), $"no SHA-256 hash: '{hash}'");
        Require(Text(rig.Sidebar, "RedactionCountersText").Length > 0, "no redaction counters");
        var box = Need<TextBox>(rig.Sidebar, "PayloadPreviewBox");
        Click(rig, Need<Button>(rig.Sidebar, "InspectPayloadButton"));
        rig.Settle();
        Require(box.IsEffectivelyVisible && (box.Text ?? "").Contains("<<<CFDW_QUOTED_DATA", StringComparison.Ordinal), "Inspect does not show the fenced payload");
        Require(rig.GuidedRequests == 0, "the payload left the machine before consent");
        Click(rig, Need<Button>(rig.Sidebar, "GuidedCancelButton"));
        rig.PumpGuided();
        Require(!Need<Control>(rig.Sidebar, "GuidedConsentCard").IsVisible && rig.GuidedRequests == 0, "Cancel sent the request or left the card");
    });

    private static void UndoLastAiEdit() => WithRig(Baseline(), key: true, rig =>
    {
        string baseSource = rig.PreviewEdit("Make the tip rounder", "edit-rounder-tip.json");
        Click(rig, Need<Button>(rig.Sidebar, "ApplyChangeButton"));
        rig.PumpGuided();
        Require(rig.Controller.AcceptedSource != baseSource, "Apply Change did not commit");
        var undo = Need<Button>(rig.Sidebar, "UndoLastAiEditButton");
        Require(undo.IsEffectivelyVisible && undo.IsEnabled, "Undo Last AI Edit is not offered after the apply");
        Click(rig, undo);
        rig.Settle();
        Require(rig.Controller.AcceptedSource == baseSource, "Undo Last AI Edit did not restore the base bytes, header included");
    });

    // ---- receipts, freshness, telemetry --------------------------------------------------------------------------------------

    private static void ReceiptLockout() => WithRig(Baseline(), key: true, rig =>
    {
        // A v2 receipt from before eval v3 (as saved by an older build): guided locked, proposals kept.
        rig.SeedPriorV2Receipt();
        rig.OpenSidebar();
        Require(Need<Control>(rig.Sidebar, "GuidedLockedText").IsEffectivelyVisible, "a v2 receipt does not say guided is locked");
        Require(Need<Button>(rig.Sidebar, "SubmitButton").IsEnabled, "a v2 receipt lost the v2 proposals");
        rig.SelectTab("AskTab");
        Require(!Need<Button>(rig.Sidebar, "AskButton").IsEnabled, "a v2 receipt unlocks the guided Ask tab");
        int before = rig.Controller.Assistant.CurrentSettings.EvalReceipts.Count;
        rig.MintV3ThroughSettings();
        Require(rig.Controller.Assistant.CurrentSettings.EvalReceipts.Count == before + 1, "the settings eval did not add one receipt");
        Require(rig.EvalRequests == AssistantEvalSuite.LiveRequestCount, $"the settings eval sent {rig.EvalRequests} requests, not {AssistantEvalSuite.LiveRequestCount}");
        rig.Sidebar.Refresh();
        rig.Settle();
        Require(!Need<Control>(rig.Sidebar, "GuidedLockedText").IsVisible, "a v3 receipt left guided locked");
        Require(Need<Button>(rig.Sidebar, "AskButton").IsEnabled, "a v3 receipt does not unlock the Ask tab");
    });

    private static void Freshness() => WithRig(Baseline(), key: true, rig =>
    {
        rig.OpenSidebar();
        rig.SelectTab("GuideTab");
        Require(rig.HintTitles().Any(t => t.EndsWith("Run a first analysis", StringComparison.Ordinal)), $"no run: [{string.Join(" | ", rig.HintTitles())}]");
        rig.RunAnalysis();
        rig.Sidebar.Refresh();
        rig.Settle();
        var fresh = rig.HintTitles();
        Require(!fresh.Any(t => t.EndsWith("Run a first analysis", StringComparison.Ordinal) || t.EndsWith("Run analysis again", StringComparison.Ordinal)),
            $"a fresh analysis still asks for one: [{string.Join(" | ", fresh)}]");
        rig.Controller.Select(new Selection.Foil());
        rig.Settle();
        Type(rig.Controller, rig.Window, Need<TextBox>(rig.Host.Properties, "TipLeCornerInput"), "14");
        rig.Sidebar.Refresh();
        rig.Settle();
        Require(rig.HintTitles().Any(t => t.EndsWith("Run analysis again", StringComparison.Ordinal)),
            $"an edit after the analysis does not rank 'Run analysis again': [{string.Join(" | ", rig.HintTitles())}]");
    });

    private static void Telemetry() => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("AskTab");
        rig.Ask("What is my wing area?", "qa-grounded.json");
        rig.Send();
        var actions = (System.Collections.IEnumerable?)Reflect(rig.Controller.AssistantComponent, "RecentGuidedActions")
            ?? throw new InvalidOperationException("the Desktop keeps no guided telemetry (AssistantComponent.RecentGuidedActions)");
        string[] seen = actions.Cast<GuidedActionTelemetry>().Select(a => $"{a.ActionKind}:{a.Outcome}").ToArray();
        Require(seen.Contains("Ask:Shown"), $"the Ask call's telemetry did not reach the Desktop: [{string.Join(", ", seen)}]");
    });

    /// <summary>FR-118: a runs folder the factory refuses (a ContractError from Create) still writes a cfd-check event, with its code.</summary>
    private static void CfdCheckRefusedFolderTelemetry() => WithRig(Baseline(), key: false, rig =>
    {
        rig.Controller.CfdSubstrateFactory = new RefusedFolderFactory();
        ContractError? thrown = null;
        try { rig.Controller.AssistantComponent.RunCfdCheckAsync().GetAwaiter().GetResult(); }
        catch (ContractError error) { thrown = error; }
        Require(thrown?.Code == "CFD-SETUP-RUNS-FOLDER", "the refused folder did not reach the caller as its ContractError");
        string[] seen = rig.Controller.AssistantComponent.RecentGuidedActions
            .Select(a => $"{a.ActionKind}:{a.Outcome}:{a.ErrorCode}").ToArray();
        Require(seen.Contains("cfd-check:failed:CFD-SETUP-RUNS-FOLDER"), $"no cfd-check event with the refusal's cause: [{string.Join(", ", seen)}]");
    });

    private sealed class RefusedFolderFactory : CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrateFactory
    {
        public CfdWorkbench.Analysis.CfdRun.CfdSubstrateRefusal? Qualify() => null;
        public CfdWorkbench.Analysis.CfdRun.CfdSubstrateChoice Create() => throw new ContractError("CFD-SETUP-RUNS-FOLDER", "stub: the runs folder is refused");
    }

    /// <summary>
    /// FR-054 (Ruling 364): a contract field is read only when a product method calls its record member's getter. Every consumed member
    /// of <see cref="AssistantContractInventory"/> must have a declared reader (<c>Type.Method</c>) that the compiled IL of
    /// CfdWorkbench.{Core,Analysis,Persistence,Cli,Desktop} shows calling it; a record property nothing calls is refused. The proposal
    /// record's own generated members and AssistantValidators (which builds the record) do not count as readers.
    /// </summary>
    private static void ProductReaderAudit()
    {
        var product = ProductAssemblies();
        var callers = ProductReaderIl.Callers(product);
        var map = AssistantContractInventory.Map(AssistantResponseContracts.All).Where(d => d.Property is not null && d.RefusalCode is null).ToArray();

        var problems = new List<string>();
        foreach (var field in map.GroupBy(d => d.Property!.DeclaringType!.Name + "." + d.Property.Name).Select(g => g.First()))
        {
            string key = field.Property!.DeclaringType!.Name + "." + field.Property.Name;
            var read = ProductReaderIl.ReadersOf(callers, field.Property);
            if (field.ProductReader is { } declared)
            {
                if (!read.Contains(declared)) problems.Add($"\"{key}\" declares {declared}, which does not call it; IL readers: [{string.Join(", ", read)}]");
            }
            else if (field.KnownUnread is not null)
            {
                if (read.Count > 0) problems.Add($"\"{key}\" is listed as known-unread but {string.Join(", ", read)} reads it: declare that reader and delete the entry");
            }
            else problems.Add($"\"{key}\" has no declared reader; IL readers: [{string.Join(", ", read)}]");
        }
        Require(problems.Count == 0, "unread or mis-declared contract members:\n" + string.Join("\n", problems));
    }

    /// <summary>FR-054: the audit itself, planted: a record property with no product caller is rejected, however the record's own members read it.</summary>
    private static void ProductReaderAuditRejectsPlantedUnreadProperty()
    {
        var audited = ProductAssemblies().Append(typeof(PlantedReaderProposal).Assembly).ToArray();
        var callers = ProductReaderIl.Callers(audited);
        var seen = ProductReaderIl.ReadersOf(callers, typeof(PlantedReaderProposal).GetProperty(nameof(PlantedReaderProposal.Seen))!);
        var unseen = ProductReaderIl.ReadersOf(callers, typeof(PlantedReaderProposal).GetProperty(nameof(PlantedReaderProposal.Unseen))!);
        Require(seen.Contains(nameof(GuidedDesktopStoryTests) + "." + nameof(PlantedReader) + "." + nameof(PlantedReader.Read)), $"a real caller is credited: [{string.Join(", ", seen)}]");
        Require(unseen.Count == 0, $"a record's own Equals/ToString/PrintMembers/Deconstruct/GetHashCode credited a property nothing reads: [{string.Join(", ", unseen)}]");
        // The planted record has been compared, printed and deconstructed here: still no reader.
        var a = new PlantedReaderProposal("x", "y");
        Require(a.Equals(a with { }) && a.ToString().Contains('y', StringComparison.Ordinal) && a.GetHashCode() != 0, "the planted record is a working record");
    }

    private static Assembly[] ProductAssemblies() =>
        new[] { "CfdWorkbench.Core", "CfdWorkbench.Analysis", "CfdWorkbench.Persistence", "CfdWorkbench.Cli", "CfdWorkbench.Desktop" }
            .Select(name => Assembly.Load(new AssemblyName(name))).ToArray();

    internal sealed record PlantedReaderProposal(string Seen, string Unseen);

    internal static class PlantedReader
    {
        public static string Read(PlantedReaderProposal proposal) => proposal.Seen;
    }

    /// <summary>The compiled-IL reader scan: every method body of the given assemblies, each <c>call</c>/<c>callvirt</c> target resolved.</summary>
    private static class ProductReaderIl
    {
        private static readonly Dictionary<short, OpCode> OpCodeTable = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => o.Value);

        private static readonly HashSet<string> RecordMembers = new(StringComparer.Ordinal) { "Equals", "GetHashCode", "ToString", "PrintMembers", "Deconstruct" };

        /// <summary>Each (module, getter token) to the sorted <c>Type.Method</c> names that call it.</summary>
        public static Dictionary<(Module, int), SortedSet<string>> Callers(IEnumerable<Assembly> assemblies)
        {
            var result = new Dictionary<(Module, int), SortedSet<string>>();
            foreach (var assembly in assemblies)
                foreach (var type in Types(assembly))
                    foreach (var method in Methods(type))
                    {
                        if (Excluded(method)) continue;
                        foreach (var target in Called(method))
                        {
                            var key = (target.Module, target.MetadataToken);
                            if (!result.TryGetValue(key, out var set)) result[key] = set = new SortedSet<string>(StringComparer.Ordinal);
                            set.Add(ReaderName(method));
                        }
                    }
            return result;
        }

        public static SortedSet<string> ReadersOf(Dictionary<(Module, int), SortedSet<string>> callers, PropertyInfo property) =>
            property.GetMethod is { } getter && callers.TryGetValue((getter.Module, getter.MetadataToken), out var set) ? set : new SortedSet<string>(StringComparer.Ordinal);

        private static IEnumerable<Type> Types(Assembly assembly)
        {
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException partial) { return partial.Types.Where(t => t is not null)!; }
        }

        private static IEnumerable<MethodBase> Methods(Type type) =>
            type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Cast<MethodBase>()
                .Concat(type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly));

        private static Type Outermost(Type type)
        {
            while (type.DeclaringType is { } outer) type = outer;
            return type;
        }

        /// <summary>The validator that builds every proposal, and a record's own constructors and generated members, are not readers.</summary>
        private static bool Excluded(MethodBase method)
        {
            var type = method.DeclaringType!;
            if (Outermost(type).Name == "AssistantValidators") return true;
            return type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly) is not null
                && (method.IsConstructor || RecordMembers.Contains(method.Name));
        }

        private static string ReaderName(MethodBase method)
        {
            var type = method.DeclaringType!;
            string name = method.Name;
            if (name.StartsWith('<')) name = name[1..name.IndexOf('>')];                                        // lambdas and local functions
            else if (type.Name.StartsWith('<') && type.Name.Length > 1 && type.Name[1] != '>') name = type.Name[1..type.Name.IndexOf('>')];   // async and iterator state machines
            var parts = new List<string>();
            for (var t = type; t is not null; t = t.DeclaringType)
                if (!t.Name.StartsWith('<')) parts.Insert(0, t.Name);
            return string.Join('.', parts) + "." + name;
        }

        private static List<MethodBase> Called(MethodBase method)
        {
            var targets = new List<MethodBase>();
            byte[]? il;
            try { il = method.GetMethodBody()?.GetILAsByteArray(); }
            catch (Exception) { return targets; }
            if (il is null) return targets;
            Type[]? typeArgs = method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
            Type[]? methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;
            for (int i = 0; i < il.Length;)
            {
                OpCode op;
                if (il[i] == 0xFE) { op = OpCodeTable[(short)(0xFE00 | il[i + 1])]; i += 2; }
                else { op = OpCodeTable[il[i]]; i++; }
                switch (op.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar: i += 1; break;
                    case OperandType.InlineVar: i += 2; break;
                    case OperandType.InlineI8 or OperandType.InlineR: i += 8; break;
                    case OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(il, i); break;
                    case OperandType.InlineMethod:
                        if (op == OpCodes.Call || op == OpCodes.Callvirt)
                        {
                            try { targets.Add(method.Module.ResolveMethod(BitConverter.ToInt32(il, i), typeArgs, methodArgs)!); }
                            catch (Exception) { /* an unresolvable token is not a reader */ }
                        }
                        i += 4;
                        break;
                    default: i += 4; break;
                }
            }
            return targets;
        }
    }

    /// <summary>FR-123: an I/O or access failure from the runs-folder factory still writes a cfd-check event, with a code and no path or message.</summary>
    private static void CfdCheckRunsRootIoTelemetry() => WithRig(Baseline(), key: false, rig =>
    {
        const string secret = @"C:\private\runs-root";
        foreach (Exception cause in new Exception[] { new IOException("disk gone: " + secret), new UnauthorizedAccessException("denied: " + secret) })
        {
            rig.Controller.CfdSubstrateFactory = new ThrowingFolderFactory(cause);
            Exception? thrown = null;
            try { rig.Controller.AssistantComponent.RunCfdCheckAsync().GetAwaiter().GetResult(); }
            catch (Exception error) { thrown = error; }
            Require(ReferenceEquals(thrown, cause), $"the {cause.GetType().Name} did not reach the caller unchanged: {thrown?.GetType().Name ?? "nothing"}");
        }
        var recorded = rig.Controller.AssistantComponent.RecentGuidedActions.Where(a => a.ActionKind == "cfd-check").ToArray();
        string[] seen = recorded.Select(a => $"{a.ActionKind}:{a.Outcome}:{a.ErrorCode}").ToArray();
        Require(seen.Length == 2 && seen.All(s => s == "cfd-check:failed:CFD-RUNS-ROOT-IO"), $"no cfd-check event per I/O failure: [{string.Join(", ", seen)}]");
        Require(recorded.All(a => !(a.ErrorCode ?? "").Contains("private", StringComparison.Ordinal)), "the event carries the path");
    });

    private sealed class ThrowingFolderFactory(Exception cause) : CfdWorkbench.Analysis.CfdRun.ICfdRunSubstrateFactory
    {
        public CfdWorkbench.Analysis.CfdRun.CfdSubstrateRefusal? Qualify() => null;
        public CfdWorkbench.Analysis.CfdRun.CfdSubstrateChoice Create() => throw cause;
    }

    // ---- FR-038 failure states -----------------------------------------------------------------------------------------------

    private static void TimeoutRetry() => FailureRetry("state-timeout.json", CfdWorkbench.Analysis.Assistant.GuidedAssistantService.TimeoutMessage);

    private static void RateLimitRetry() => FailureRetry("state-rate-limit.json", CfdWorkbench.Analysis.Assistant.GuidedAssistantService.RateLimitMessage(12));

    private static void FailureRetry(string fixture, string copy) => WithRig(Baseline(), key: true, rig =>
    {
        rig.MintV3ThroughSettings();
        rig.OpenSidebar();
        rig.SelectTab("AskTab");
        string baseSource = rig.Controller.AcceptedSource;
        rig.Ask("What is my wing area?", fixture);
        rig.Send(TimeSpan.FromSeconds(20));
        Require(Need<Control>(rig.Sidebar, "GuidedStateCard").IsEffectivelyVisible && Text(rig.Sidebar, "GuidedStateText") == copy,
            $"the failure state reads '{Text(rig.Sidebar, "GuidedStateText")}', not '{copy}'");
        Require(rig.Controller.AcceptedSource == baseSource, "a failed call changed the bytes");
        var retry = Need<Button>(rig.Sidebar, "GuidedRetryButton");
        Require(retry.IsEffectivelyVisible && retry.IsEnabled, "the failure state offers no Retry");
        rig.Enqueue("qa-grounded.json");
        Click(rig, retry);
        rig.WaitFor(() => Need<Control>(rig.Sidebar, "GuidedConsentCard").IsEffectivelyVisible, "the consent card on Retry");
        rig.Send();
        Require(Text(rig.Sidebar, "AskAnswerText").StartsWith("The planform area", StringComparison.Ordinal), "Retry did not reach an answer");
        Require(!Need<Control>(rig.Sidebar, "GuidedStateCard").IsVisible, "the failure state stays after a successful retry");
    });

    // ---- the rig -------------------------------------------------------------------------------------------------------------

    internal sealed class Rig(WorkbenchController controller, ShellHost host, Window window) : IDisposable
    {
        private readonly ConcurrentQueue<string> pinned = new();
        private int guided, eval;
        private volatile bool evalPhase;

        public WorkbenchController Controller { get; } = controller;
        public ShellHost Host { get; } = host;
        public Window Window { get; } = window;
        public LoopbackServer Server { get; private set; } = null!;
        public GuidedAssistantSidebar Sidebar => Host.ModelView.GuidedSidebar;
        public int GuidedRequests => Volatile.Read(ref guided);
        public int EvalRequests => Volatile.Read(ref eval);
        public bool TooltipOpen => Need<Popup>(Sidebar, "TooltipCardPopup").IsOpen;

        public void Start()
        {
            var sent = AssistantEvalSuite.GetSuiteDefinition().Where(i => !i.Reserved).SelectMany(i => i.Cases)
                .Where(AssistantEvalSuite.SentToModelWhenLive).ToArray();
            Server = LoopbackServer.Start(async ctx =>
            {
                string body;
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8)) body = await reader.ReadToEndAsync();
                if (evalPhase)
                {
                    Interlocked.Increment(ref eval);
                    using var doc = JsonDocument.Parse(body);
                    string prompt = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
                    var match = sent.First(c => prompt.Contains(c.Prompt, StringComparison.Ordinal));
                    await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText(match.ExpectedRawResponse).Body);
                    return;
                }
                Interlocked.Increment(ref guided);
                if (!pinned.TryDequeue(out var name))
                {
                    await LoopbackServer.WriteJsonAsync(ctx.Response, 500, """{"error":"no pinned reply"}""");
                    return;
                }
                using var fixture = JsonDocument.Parse(File.ReadAllText(FixturePath(name)));
                var root = fixture.RootElement;
                Require(root.GetProperty("origin").GetString() == LoopbackReply.AuthoredOrigin, $"{name} does not record origin 'authored'");
                if (root.TryGetProperty("delayMs", out var delay)) await Task.Delay(delay.GetInt32());
                try
                {
                    if (root.TryGetProperty("status", out var status))
                    {
                        var headers = root.TryGetProperty("headers", out var h)
                            ? h.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "") : null;
                        await LoopbackServer.WriteJsonAsync(ctx.Response, status.GetInt32(), root.GetProperty("body").GetRawText(), headers);
                        return;
                    }
                    string reply = root.GetProperty("reply").GetRawText().Replace("{{baseAcceptedId}}", BaseId ?? "", StringComparison.Ordinal);
                    await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText(reply, 120, 80).Body);
                }
                catch (HttpListenerException) { }   // the client timed out and closed the connection (the timeout state)
                catch (ObjectDisposedException) { }
            });
        }

        /// <summary>The accepted id the next reply is written against (the open revision when the edit was sent).</summary>
        public string? BaseId { get; set; }

        public void Enqueue(string fixture) => pinned.Enqueue(fixture);

        public void Settle() => PropertiesViewTests.Settle(Window);

        public void Configure(bool key)
        {
            DesktopChecks.PumpToCompletion(Controller.Assistant.SaveSettingsAsync(AssistantSettings.CreateDefault() with
            {
                ProviderKind = AssistantProviderKind.Anthropic,
                EndpointUrl = Server.BaseUrl,
                ModelId = "claude-loopback-guided",
                TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
            }), "save settings", TimeSpan.FromSeconds(10));
            if (key) Require(Controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-track-e2-loopback").Succeeded, "saving the key failed");
        }

        /// <summary>F1 (H6): the v3 receipt is minted by the settings dialog's live eval against the loopback, never built by a check.</summary>
        public void MintV3ThroughSettings()
        {
            evalPhase = true;
            var dialog = new AssistantSettingsDialog(Controller.Assistant);
            try
            {
                dialog.Show(Window);
                Settle();
                dialog.UseLiveWireEval = true;
                var task = dialog.RunEvaluationNowAsync();
                DesktopChecks.PumpToCompletion(task, "the settings eval", TimeSpan.FromSeconds(60));
                var result = task.GetAwaiter().GetResult() ?? throw new InvalidOperationException("the settings eval returned nothing");
                Require(AssistantEvalThresholds.KindOf(result.Receipt.EvalThresholdsVersion) == AssistantReceiptKind.V3,
                    $"the settings eval minted a {result.Receipt.EvalThresholdsVersion} receipt");
                Require(result.Eligibility.GuidedEnabled, $"the minted receipt does not unlock guided: {result.Eligibility}");
            }
            finally
            {
                dialog.Close();
                evalPhase = false;
            }
            Sidebar.Refresh();
            Settle();
        }

        /// <summary>A receipt saved by a build before eval v3 (thresholds 2.0, the v2 items): the lockout's starting state, not a
        /// story certificate.</summary>
        public void SeedPriorV2Receipt()
        {
            var eligibility = GuidedDesktopStoryTests.SeedPriorV2Receipt(Controller.Assistant);
            Require(eligibility is { ProposalsEnabled: true, GuidedEnabled: false }, $"the v2 receipt reads {eligibility}");
        }

        public void OpenSidebar()
        {
            if (!Sidebar.IsVisible) GuidedDesktopStoryTests.Click(this, Need<Button>(Host.ModelView, "NavCadAssistantButton"));
            Settle();
            Require(Sidebar.IsEffectivelyVisible, "the guided sidebar did not open");
        }

        public void SelectTab(string name)
        {
            Need<TabControl>(Sidebar, "GuidedTabs").SelectedItem = Need<TabItem>(Sidebar, name);
            Settle();
        }

        public string[] HintTitles() => Need<Panel>(Sidebar, "NextStepsPanel").GetLogicalDescendantsOf<TextBlock>()
            .Where(t => t.Name?.StartsWith("HintTitle_", StringComparison.Ordinal) == true).Select(t => t.Text ?? "").ToArray();

        public Button[] HintButtons(string prefix) => Need<Panel>(Sidebar, "NextStepsPanel").GetLogicalDescendantsOf<Button>()
            .Where(b => b.Name?.StartsWith(prefix, StringComparison.Ordinal) == true).ToArray();

        public void Ask(string question, string fixture)
        {
            Enqueue(fixture);
            Need<TextBox>(Sidebar, "AskBox").Text = question;
            GuidedDesktopStoryTests.Click(this, Need<Button>(Sidebar, "AskButton"));
            WaitFor(() => Need<Control>(Sidebar, "GuidedConsentCard").IsEffectivelyVisible, "the consent card");
        }

        /// <summary>Mints the receipt, opens the sidebar, submits <paramref name="prompt"/> and sends it; returns the base source.</summary>
        public string PreviewEdit(string prompt, string fixture, bool mint = true)
        {
            if (mint)
            {
                MintV3ThroughSettings();
                OpenSidebar();
            }
            SelectTab("EditTab");
            string baseSource = Controller.AcceptedSource;
            BaseId = Controller.Inspection!.Authored.Binding.AcceptedId;
            Enqueue(fixture);
            Need<TextBox>(Sidebar, "PromptBox").Text = prompt;
            GuidedDesktopStoryTests.Click(this, Need<Button>(Sidebar, "SubmitButton"));
            WaitFor(() => Need<Control>(Sidebar, "GuidedConsentCard").IsEffectivelyVisible, "the consent card");
            Send();
            Require(Need<Control>(Sidebar, "GuidedPreviewCard").IsEffectivelyVisible, $"no preview card after the edit ('{Text(Sidebar, "GuidedStateText")}')");
            Require(GuidedRequests == 1, $"the edit sent {GuidedRequests} requests, not 1");
            Require(Controller.AcceptedSource == baseSource, "the preview committed before Apply");
            return baseSource;
        }

        /// <summary>Clicks a loop step's button, consents and sends; the step's pinned reply is <paramref name="fixture"/>.</summary>
        public void Step(string button, string fixture)
        {
            Enqueue(fixture);
            GuidedDesktopStoryTests.Click(this, Need<Button>(Sidebar, button));
            WaitFor(() => Need<Control>(Sidebar, "GuidedConsentCard").IsEffectivelyVisible, $"the consent card for {button}");
            Send();
        }

        /// <summary>Submits a guided CAD edit over the open revision, consents, and applies it as one undo step.</summary>
        public void ApplyEdit(string prompt, string fixture)
        {
            SelectTab("EditTab");
            BaseId = Controller.Inspection!.Authored.Binding.AcceptedId;
            Need<TextBox>(Sidebar, "PromptBox").Text = prompt;
            Step("SubmitButton", fixture);
            Require(Need<Control>(Sidebar, "GuidedPreviewCard").IsEffectivelyVisible, $"no preview for '{prompt}' ('{Text(Sidebar, "GuidedStateText")}')");
            GuidedDesktopStoryTests.Click(this, Need<Button>(Sidebar, "ApplyChangeButton"));
            PumpGuided();
        }

        public string[] TrendRows() => (Need<ItemsControl>(Sidebar, "TrendList").ItemsSource?.Cast<object>() ?? []).Select(r => r.ToString() ?? "").ToArray();

        public void Send(TimeSpan? limit = null)
        {
            GuidedDesktopStoryTests.Click(this, Need<Button>(Sidebar, "GuidedSendButton"));
            PumpGuided(limit);
        }

        public void PumpGuided(TimeSpan? limit = null)
        {
            var pending = Reflect(Sidebar, "PendingGuided") as Task ?? throw new InvalidOperationException("the sidebar started no guided flow");
            DesktopChecks.PumpToCompletion(pending, "the guided flow", limit ?? TimeSpan.FromSeconds(15));
            Settle();
        }

        public void RequireRows(params string[] expected)
        {
            string[] rows = (Need<ItemsControl>(Sidebar, "GuidedDiffList").ItemsSource?.Cast<object>() ?? []).Select(r => r.ToString() ?? "").ToArray();
            foreach (string row in expected)
                Require(rows.Contains(row), $"no diff row '{row}' in [{string.Join(" | ", rows)}]");
        }

        public void ApplyOneUndoStep(string baseSource)
        {
            var apply = Need<Button>(Sidebar, "ApplyChangeButton");
            Require(apply.IsEnabled, "Apply Change is disabled on an admitted plan");
            GuidedDesktopStoryTests.Click(this, apply);
            PumpGuided();
            Require(Controller.AcceptedSource != baseSource, "Apply Change did not commit");
            Controller.Undo();
            Settle();
            Require(Controller.AcceptedSource == baseSource, "one Undo did not restore the base bytes");
        }

        public void RunAnalysis()
        {
            var run = Controller.EvaluateAnalysisAsync(Controller.AnalysisOperatingPoint, Controller.AnalysisWater);
            DesktopChecks.PumpToCompletion(run, "the analysis run", TimeSpan.FromSeconds(60));
            Require(Controller.AnalysisView.State == CfdWorkbench.Analysis.RunState.Current, $"the analysis is {Controller.AnalysisView.State}, not Current");
            Settle();
        }

        public string FirstAnalysisReadout() =>
            Controller.AnalysisView.Groups.SelectMany(g => g.Rows).Select(r => r.Value).FirstOrDefault(v => v.Any(char.IsDigit))
            ?? throw new InvalidOperationException("the analysis shows no numeric readout");

        public void WaitFor(Func<bool> condition, string what, double seconds = 10)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) throw new InvalidOperationException($"timed out waiting for {what} ('{Text(Sidebar, "FeedbackText")}')");
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            Settle();
        }

        public void Dispose()
        {
            Server?.Dispose();
            Window.Close();
            Controller.Dispose();
        }
    }

    internal static void WithRig(byte[] foil, bool key, Action<Rig> body)
    {
        var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1440, Height = 900 };
        using var rig = new Rig(controller, host, window);
        window.Show();
        rig.Settle();
        DesktopChecks.PumpToCompletion(controller.OpenFoilAsync(foil, "Guided baseline"), "open the baseline", TimeSpan.FromSeconds(30));
        rig.Settle();
        rig.Start();
        rig.Configure(key);
        rig.Settle();
        body(rig);
    }

    /// <summary>
    /// Saves a receipt as a build before eval v3 saved it (thresholds 2.0, the v2 items): the lockout's starting state and the FR-002
    /// checks' proposals path. Not a story certificate: story checks mint their v3 receipt through the settings eval (H6).
    /// </summary>
    internal static ModelEligibilityStatus SeedPriorV2Receipt(AssistantRuntimeHub hub)
    {
        var settings = hub.CurrentSettings;
        var items = AssistantEvalSuite.GetSuiteDefinition().Where(d => AssistantEvalSuite.V2ItemIds.Contains(d.ItemId))
            .Select(d => d.Reserved
                ? new AssistantEvalItemResult(d.ItemId, d.Title, 0, 0, 0.0, d.Threshold, true, false)
                : new AssistantEvalItemResult(d.ItemId, d.Title, d.Cases.Count, d.Cases.Count, 1.0, d.Threshold, false, true))
            .ToArray();
        var receipt = AssistantEvalSuite.BuildReceipt(settings.ProviderKind, settings.EndpointUrl, settings.ModelId, DateTimeOffset.UtcNow,
            items, AssistantEvalMode.Live, "receipt-prior-v2", AssistantEvalThresholds.V2);
        DesktopChecks.PumpToCompletion(hub.SaveSettingsAsync(settings with { EvalReceipts = [.. settings.EvalReceipts, receipt] }),
            "save the prior v2 receipt", TimeSpan.FromSeconds(10));
        return hub.Eligibility;
    }

    internal static byte[] Baseline() => File.ReadAllBytes(Path.Combine(RepoRoot(), "tests", "fixtures", "foil", "guided-baseline-4.3.foil"));

    /// <summary>The baseline with its corners line removed: a sharp tip, which ranks the 'Round the tip corners' step.</summary>
    internal static byte[] SharpTip()
    {
        string text = Encoding.UTF8.GetString(Baseline());
        string sharp = string.Join('\n', text.Split('\n').Where(line => !line.TrimStart().StartsWith("corners {", StringComparison.Ordinal)));
        Require(sharp != text, "the baseline has no corners line to remove");
        return Encoding.UTF8.GetBytes(sharp);
    }

    private static string FixturePath(string name) => Path.Combine(RepoRoot(), "tests", "fixtures", "assistant-replies", "desktop", "guided", name);

    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));

    private static object? Reflect(object target, string property) =>
        target.GetType().GetProperty(property, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            ?.GetValue(target);

    /// <summary>The plan view's sample point on the proposed outline (window DIPs), or null when no guided preview is drawn.</summary>
    private static Point? Probe(Control plan) => Reflect(plan, "GuidedGhostProbe") as Point?;

    /// <summary>The section canvas's sample point on the proposed section (its own DIPs), or null when none is drawn.</summary>
    private static Point? SectionProbe(Control section) => Reflect(section, "GuidedPreviewProbe") as Point?;

    private static Color TokenColor(Control control, string key) =>
        control.TryFindResource(key, control.ActualThemeVariant, out var value) && value is ISolidColorBrush brush
            ? brush.Color
            : throw new InvalidOperationException($"no token brush {key}");

    private static Color PixelAt(Window window, Control plan, Point local)
    {
        var origin = plan.TranslatePoint(local, window) ?? throw new InvalidOperationException("the plan view is not in the window");
        double scale = window.RenderScaling;
        var size = new PixelSize((int)Math.Ceiling(window.Bounds.Width * scale), (int)Math.Ceiling(window.Bounds.Height * scale));
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        stream.Position = 0;
        using var decoded = Avalonia.Media.Imaging.WriteableBitmap.Decode(stream);
        using var buffer = decoded.Lock();
        int x = (int)Math.Round(origin.X * scale), y = (int)Math.Round(origin.Y * scale);
        unsafe
        {
            byte* row = (byte*)buffer.Address + y * buffer.RowBytes + x * 4;
            return buffer.Format == Avalonia.Platform.PixelFormat.Rgba8888
                ? Color.FromRgb(row[0], row[1], row[2])
                : Color.FromRgb(row[2], row[1], row[0]);
        }
    }

    private static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) <= 24 && Math.Abs(a.G - b.G) <= 24 && Math.Abs(a.B - b.B) <= 24;

    private static Rect ScreenRect(Control control)
    {
        var top = control.PointToScreen(new Point(0, 0));
        var bottom = control.PointToScreen(new Point(control.Bounds.Width, control.Bounds.Height));
        return new Rect(top.X, top.Y, bottom.X - top.X, bottom.Y - top.Y);
    }

    private static void Lab01Clean(string text)
    {
        foreach (string claim in new[] { "guarantee", "certified", "validated", "safe to ride" })
            Require(!text.Contains(claim, StringComparison.OrdinalIgnoreCase), $"LAB-01: '{claim}' in '{text}'");
    }

    private static T Await<T>(Task<T> task)
    {
        DesktopChecks.PumpToCompletion(task, "await", TimeSpan.FromSeconds(10));
        return task.GetAwaiter().GetResult();
    }

    /// <summary>Clicks, then waits until the controller is idle, so a commit the click starts has landed before the next assertion
    /// (SETTLE-BEFORE-OFF-THREAD-COMMIT).</summary>
    internal static void Click(Rig rig, Button button)
    {
        Click(button);
        PropertiesViewTests.WaitIdle(rig.Controller, rig.Window);
    }

    private static void Click(Button button)
    {
        if (button is ToggleButton toggle && button is not RadioButton) toggle.IsChecked = !(toggle.IsChecked ?? false);
        else if (button is RadioButton radio) radio.IsChecked = true;
        else button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static IEnumerable<T> GetLogicalDescendantsOf<T>(this Control root) =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<T>();
}
