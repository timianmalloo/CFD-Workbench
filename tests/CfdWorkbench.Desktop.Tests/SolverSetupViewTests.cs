using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Persistence;
using CfdWorkbench.Core;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.SolverSetup;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 8C (W8-SLV-UI) Guided Solver Setup Desktop UI tests:
/// - SETUP-04 no-command copy lint over every SolverSetupCopy constant and DESIGN.md COPY-766..805
/// - All 6 hard states (Survey, Step Ready, Existing Unverified, Failed, Needs Restart, Ready)
/// - DR-SETUP-5 Technical details collapsed by default, revealing exact command + pin on expand
/// - DR-SETUP-1 Other options route switcher (win-wsl-of2512 <-> win-su2-850)
/// - Zero-PII Copy a report output (A8.5)
/// - DR-SETUP-4 / AI-01 / AI-11 key-free offline rails + assistant validator slot
/// - Zero first-launch nagging + View > Set up a solver, StatusStrip Solver item, and AnalysisPanel entry Dock tab wiring
/// </summary>
public static class SolverSetupViewTests
{
    public static void Run()
    {
        DesktopChecks.Check("SolverSetup_CopyLint_EveryConstantAndDesignRow_ZeroCommandsToType", CheckCopyLint);
        DesktopChecks.Check("SolverSetup_AllSixHardStates_RenderCleanly", CheckAllSixHardStates);
        DesktopChecks.Check("SolverSetup_PrimaryButton_DrivesTheExecutor_ProgressStopAndEachOutcome", CheckPrimaryButtonDrivesExecutor);
        DesktopChecks.Check("SolverSetup_ProductService_InTheHarness_RefusesEveryRealAction", CheckProductServiceRefusesRealActions);
        DesktopChecks.Check("SolverSetup_RunAll_ListFirst_OneActionToReady_StopsOnlyAtLicenceElevationRestartFailure", CheckRunAll);
        DesktopChecks.Check("SolverSetup_TryThisStepAgain_RunsTheFailedStep_AndOnlyThat", CheckTryStepAgain);
        DesktopChecks.Check("SolverSetup_BrokenPackages_FailureOffersRemove_ThenSetupStartsAgain", CheckBrokenPackagesOfferRemove);
        DesktopChecks.Check("SolverSetup_WaitLine_SaysWhatAndHowLong_WithTryAgainAndStop", CheckWaitLine);
        DesktopChecks.Check("SolverSetup_PendingRestartOfWindows_AsksForOneRestart_InTheWindow", CheckOneRestartInTheWindow);
        DesktopChecks.Check("SolverSetup_TryThisStepAgain_NoOtherStepRuns_AndNoneTwice", CheckRetryRunsNothingElse);
        DesktopChecks.Check("SolverSetup_ClosedWhileTheRetryLooks_StartsNothing", CheckCloseEndsPendingRetry);
        DesktopChecks.Check("SolverSetup_ClosedDuringADownload_NoLaterStepStarts", CheckCloseEndsThePlan);
        DesktopChecks.Check("SolverSetup_NotesCannotBeWritten_SaysSoAndWhatToDo", CheckNotesCannotBeWritten);
        DesktopChecks.Check("SolverSetup_NotesWriter_HeldFor200ms_DoesNotBlockWindow", CheckNotesWriterDoesNotBlockWindow);
        DesktopChecks.Check("SolverSetup_DiskFullAtTheEndOfAStep_StartButtonsWorkAgain", CheckEndNotWritten);
        DesktopChecks.Check("SolverSetup_LinuxReplacedByABrokenOne_NotReady_AndStartIsOffered", CheckReplacedIsNotReady);
        DesktopChecks.Check("SolverSetup_WindowStart_CachedReady_LooksAgainWhenAnotherOrNoLinuxIsThere", CheckWindowStartReads);
        DesktopChecks.Check("SolverSetup_RunArea_CachedReady_NotReadyWhenTheLinuxChanged", CheckRunAreaReads);
        DesktopChecks.Check("SolverSetup_RunButton_PressStartsOnlyInTheTestedLinux", CheckRunButtonReads);
        DesktopChecks.Check("SolverSetup_RemoveRefused_SaysWhy_AndShowsHowToDoItYourself", CheckRemoveRefused);
        DesktopChecks.Check("SolverSetup_RunAllConsent_TwoLicences_AcceptingOneNeverAcceptsTheOther", CheckRunAllConsentTwoLicences);
        DesktopChecks.Check("SolverSetup_CombinedConsent_AcceptDisabledUntilEveryLicenceTextShown", CheckAcceptDisabledUntilLicenceShown);
        DesktopChecks.Check("SolverSetup_LicenceReadiness_ReachesWindowsUia", CheckLicenceReadinessReachesUia);
        DesktopChecks.Check("SolverSetup_OtherOptions_SwitchesRouteBetweenOpenFoamAndSu2", CheckOtherOptionsRouteSwitch);
        DesktopChecks.Check("SolverSetup_CopyReport_EmitsZeroPiiText", CheckCopyReportZeroPii);
        DesktopChecks.Check("SolverSetup_OfflineAssistant_KeyFreeAndAi11Validator", CheckOfflineAssistantAndValidator);
        DesktopChecks.Check("SolverSetup_ShellWiring_ZeroFirstLaunchNag_MenuStatusStripAnalysisPanelOpenDockTab", CheckShellWiring);
        DesktopChecks.Check("SolverSetup_InterruptedLaunch_OffersOnce_ContinueOnlyRechecks", CheckInterruptedLaunch);
    }

    private static void CheckCopyLint()
    {
        // Negative control: verify SetupCopyLint catches shell commands.
        var planted = SetupCopyLint.Lint("Type wsl --install -d Ubuntu in your terminal.");
        if (planted.Passed)
            throw new InvalidOperationException("SETUP-04 negative control escaped: shell command was not flagged.");

        var allCopy = SolverSetupCopy.AllUserFacingCopy();
        if (allCopy.Count < 35)
            throw new InvalidOperationException($"Expected >= 35 SolverSetupCopy constants, found {allCopy.Count}.");

        var failures = new List<string>();
        foreach (var (name, text) in allCopy)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                failures.Add($"{name}: empty copy constant");
                continue;
            }
            var lint = SetupCopyLint.Lint(text);
            if (!lint.Passed)
                failures.Add($"{name}: {string.Join(", ", lint.Violations.Select(v => $"{v.Rule}({v.Snippet})"))}");
        }

        // Verify DESIGN.md COPY-766..805 exist, are proposed, and pass SETUP-04 no-command lint.
        string designPath = FindRepoFile("DESIGN.md");
        string designText = File.ReadAllText(designPath);
        var rowRegex = new Regex(@"^\|\s*COPY-(\d+)\s*\|\s*(.+?)\s*\|\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        var foundIds = new HashSet<int>();
        foreach (Match m in rowRegex.Matches(designText))
        {
            int id = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (id is < 766 or > 805) continue;
            foundIds.Add(id);
            string body = m.Groups[2].Value;
            int split = body.IndexOf(" — approved —", StringComparison.Ordinal);
            if (split < 0) split = body.IndexOf(" — proposed —", StringComparison.Ordinal);
            // A retired row stays visible with its old text (COPY-796, Ruling 346); its copy is still linted.
            if (split < 0) split = body.IndexOf(" — retired —", StringComparison.Ordinal);
            if (split < 0)
                failures.Add($"DESIGN.md COPY-{id} is not marked '— approved —', '— proposed —' or '— retired —'.");
            string copyText = split > 0 ? body[..split] : body;
            var lint = SetupCopyLint.Lint(copyText);
            if (!lint.Passed)
                failures.Add($"DESIGN.md COPY-{id}: {string.Join(", ", lint.Violations.Select(v => $"{v.Rule}({v.Snippet})"))}");
        }

        for (int id = 766; id <= 805; id++)
        {
            if (!foundIds.Contains(id))
                failures.Add($"DESIGN.md missing COPY-{id}.");
        }

        if (failures.Count > 0)
            throw new InvalidOperationException("SETUP-04 copy lint failures:\n  " + string.Join("\n  ", failures));
    }

    private static void CheckAllSixHardStates()
    {
        string dir = NewScratchDir("slv-states");
        try
        {
            var probe = new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: false, wslVersion: null));
            var service = new SolverSetupService(dir, probe);
            var view = new SolverSetupView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);

                // --- Hard State 1: Survey / RouteSelection (no survey yet -> run read-only check -> route selection) ---
                view.BindService(service);
                Settle(window);
                Require(view.ViewModel.Screen == SetupScreenKind.RouteSelection, "initial screen should be RouteSelection");
                Require(NeedText(view, "HeaderStatusText") == SolverSetupCopy.HeaderNotSetUp,
                    $"expected header '{SolverSetupCopy.HeaderNotSetUp}', got '{NeedText(view, "HeaderStatusText")}'");
                var otherExpander = Need<Expander>(view, "OtherOptionsExpander");
                Require(!otherExpander.IsExpanded, "Other options must be collapsed by default");

                // Run read-only survey via service -> now we have a Windows survey + StepReady (step 2: wsl.enable).
                Pump(view.RunSurveyAsync());
                Settle(window);

                // --- Hard State 2: Step Ready + Technical details collapsed by default (DR-SETUP-5) ---
                Require(view.ViewModel.Screen == SetupScreenKind.StepReady, $"expected StepReady, got {view.ViewModel.Screen}");
                Require(view.ViewModel.CurrentCard?.StepId == "wsl.enable", $"expected wsl.enable, got {view.ViewModel.CurrentCard?.StepId}");
                var techExpander = Need<Expander>(view, "TechnicalDetailsExpander");
                Require(techExpander.IsVisible, "Technical details disclosure must be visible on step card");
                Require(!techExpander.IsExpanded, "Technical details must be collapsed by default (DR-SETUP-5)");
                string techCmd = NeedText(view, "TechnicalCommandText");
                Require(techCmd.Contains("wsl.exe --install --no-distribution", StringComparison.Ordinal),
                    $"Technical details missing exact command: '{techCmd}'");
                techExpander.IsExpanded = true;
                Settle(window);
                Require(techExpander.IsExpanded, "Technical details did not expand");
                Require(Need<TextBlock>(view, "TechnicalCommandText").IsEffectivelyVisible,
                    "Exact command must be visibly rendered when Technical details is expanded");

                // Verify primary consent button records a ConsentRecordFact with exact technical command shown.
                var primaryBtn = Need<Button>(view, "PrimaryActionButton");
                Require(primaryBtn.IsEffectivelyVisible && primaryBtn.IsEnabled, "Primary consent button must be enabled");
                Click(primaryBtn);   // settle-only: a Solver setup control, outside the direct-command surfaces (entrypoints.py)
                Pump(view.CurrentRun ?? Task.CompletedTask);
                Settle(window);
                var consents = service.Store.ReadAll().Where(f => f.Kind == SetupFactEnvelope.KindConsent).ToList();
                Require(consents.Count == 1 && consents[0].Consent!.StepId == "wsl.enable" &&
                        consents[0].Consent!.TechnicalCommandShown.Contains("wsl.exe --install", StringComparison.Ordinal),
                    "Clicking primary step button must record consent with exact technical command");

                // --- Hard State 3: Needs Restart (DR-SETUP-6) ---
                service.RecordStepOutcome(new EnvironmentStepFact(
                    "step-wsl-restart", view.SessionId, RouteCatalogue.WinWslOpenFoamId, "2512.1.0",
                    "wsl.enable", consents[0].Consent!.ConsentId,
                    DateTimeOffset.UtcNow.AddSeconds(-5), DateTimeOffset.UtcNow,
                    StepOutcome.NeedsRestart, null, 0, true, 0, null, 5000));
                view.RefreshProjection();
                Settle(window);
                Require(view.ViewModel.Screen == SetupScreenKind.NeedsRestart, $"expected NeedsRestart, got {view.ViewModel.Screen}");
                Require(Need<Control>(view, "NeedsRestartPanel").IsVisible, "NeedsRestartPanel must be visible");
                // Ruling 346: no RunOnce and no restart of setup's own. The window says in plain words what the user does.
                Require(view.FindControl<Button>("RestartNowButton") is null, "no Restart now: setup never restarts Windows or registers a resume");
                Require(NeedText(view, "NeedsRestartBodyText") == SetupRunCopy.RestartNeeded, "the plain restart line: " + NeedText(view, "NeedsRestartBodyText"));

                // --- Hard State 4: Failed with Cause + Next Step (known cause with firmware click path) ---
                string failDir = NewScratchDir("slv-fail");
                try
                {
                    var failService = new SolverSetupService(failDir, new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: false, wslVersion: null, virtEnabled: false, maker: "Lenovo")));
                    Pump(failService.RunSurveyAsync());
                    failService.RecordStepOutcome(new EnvironmentStepFact(
                        "step-fail-virt", "sess-fail", RouteCatalogue.WinWslOpenFoamId, "2512.1.0",
                        "wsl.enable", null, DateTimeOffset.UtcNow.AddSeconds(-2), DateTimeOffset.UtcNow,
                        StepOutcome.Failed, "win.virtualization-off", 1, false, 0,
                        "1  WSL error 0x80370102: Virtualization is disabled in firmware.", 2000));
                    view.BindService(failService, sessionId: "sess-fail");
                    Settle(window);
                    Require(view.ViewModel.Screen == SetupScreenKind.FailedKnown, $"expected FailedKnown, got {view.ViewModel.Screen}");
                    Require(Need<Control>(view, "FailurePanel").IsVisible, "FailurePanel must be visible");
                    Require(NeedText(view, "CauseSummaryText").Contains("Virtualization is off", StringComparison.Ordinal),
                        $"unexpected cause summary: '{NeedText(view, "CauseSummaryText")}'");
                    Require(NeedText(view, "NextStepText").Length > 0, "NextStepText must be non-empty");
                    Require(Need<StackPanel>(view, "ClickPathList").Children.Count >= 4,
                        "Firmware click path steps must render for win.virtualization-off");
                }
                finally { DeleteDir(failDir); }

                // --- Hard State 5: Existing Unverified Install (DR-SEC-1 A) ---
                string unverifiedDir = NewScratchDir("slv-unverified");
                try
                {
                    var existing = new ExistingInstallInfo(
                        "OpenFOAM", "v2512", "wsl://custom-of", "deadbeef0123456789", MatchesPin: false, IsSupportedVersion: true);
                    var unverifiedSurvey = MakeWindowsSurvey(wslAvailable: true, wslVersion: 2, existingInstalls: [existing]);
                    var unverifiedService = new SolverSetupService(unverifiedDir, new StubSurveyProbe(unverifiedSurvey));
                    Pump(unverifiedService.RunSurveyAsync());
                    view.BindService(unverifiedService, sessionId: "sess-unv");
                    Settle(window);
                    Require(view.ViewModel.Screen == SetupScreenKind.ExistingUnverified,
                        $"expected ExistingUnverified, got {view.ViewModel.Screen}");
                    Require(Need<Control>(view, "ExistingUnverifiedPanel").IsVisible, "ExistingUnverifiedPanel must be visible");
                    Require(Need<Button>(view, "InstallTestedButton").IsEffectivelyVisible, "InstallTestedButton must be visible");
                    var useMine = Need<Button>(view, "UseMineAnywayButton");
                    Require(useMine.IsEffectivelyVisible, "UseMineAnywayButton must be visible");
                    Click(useMine);   // settle-only: a Solver setup control, outside the direct-command surfaces (entrypoints.py)
                    Pump(view.CurrentRun ?? Task.CompletedTask);
                    Settle(window);
                    Require(unverifiedService.Store.ReadAll().Any(f => f.Kind == SetupFactEnvelope.KindAcceptance),
                        "Clicking Use mine anyway must append InstallAcceptanceFact");
                    Require(view.ViewModel.Screen != SetupScreenKind.ExistingUnverified,
                        "View must advance past ExistingUnverified after accepting unverified install");
                }
                finally { DeleteDir(unverifiedDir); }

                // --- Hard State 6: Ready (SETUP-08, M2 Disallowing banner) ---
                string readyDir = NewScratchDir("slv-ready");
                try
                {
                    var there = new RegistrationNow(true, "{11111111-1111-1111-1111-111111111111}");
                    var readyService = new SolverSetupService(readyDir, new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: true, wslVersion: 2)),
                        registrationNow: _ => there);
                    Pump(readyService.RunSurveyAsync());
                    const string idHash = "verified-pin-hash-2512";
                    readyService.RecordBackendCheck(new BackendCheckFact(
                        "chk-id", DateTimeOffset.UtcNow.AddSeconds(-6), RouteCatalogue.WinWslOpenFoamId,
                        "OpenFOAM", "v2512", "wsl://" + RouteCatalogue.WslDistroName, idHash, true,
                        BackendCheckKind.Identify, true, "_bd2b6720-20260127", "Disallowing",
                        null, null, null, true, 500, null, "{11111111-1111-1111-1111-111111111111}"));
                    readyService.RecordBackendCheck(new BackendCheckFact(
                        "chk-smoke", DateTimeOffset.UtcNow, RouteCatalogue.WinWslOpenFoamId,
                        "OpenFOAM", "v2512", "wsl://" + RouteCatalogue.WslDistroName, idHash, true,
                        BackendCheckKind.Smoke, true, "_bd2b6720-20260127", "Disallowing",
                        "courant_mean", 0.222158, 1e-3, true, 4800, null, "{11111111-1111-1111-1111-111111111111}"));
                    view.BindService(readyService, sessionId: "sess-ready");
                    Settle(window);
                    Require(view.ViewModel.Screen == SetupScreenKind.Ready, $"expected Ready, got {view.ViewModel.Screen}");
                    Require(Need<Control>(view, "ReadyPanel").IsVisible, "ReadyPanel must be visible");
                    Require(NeedText(view, "HeaderStatusText") == SolverSetupCopy.HeaderReady,
                        $"expected header '{SolverSetupCopy.HeaderReady}', got '{NeedText(view, "HeaderStatusText")}'");
                    Require(NeedText(view, "ReadySummaryText").Contains("OpenFOAM v2512", StringComparison.Ordinal),
                        $"unexpected Ready summary: '{NeedText(view, "ReadySummaryText")}'");
                }
                finally { DeleteDir(readyDir); }
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    private static void CheckOtherOptionsRouteSwitch()
    {
        string dir = NewScratchDir("slv-route");
        try
        {
            var service = new SolverSetupService(dir, new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: false, wslVersion: null)));
            Pump(service.RunSurveyAsync());
            var view = new SolverSetupView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                view.BindService(service);
                Settle(window);

                Require(view.SelectedRouteId == RouteCatalogue.WinWslOpenFoamId,
                    $"expected default Windows route {RouteCatalogue.WinWslOpenFoamId}, got '{view.SelectedRouteId}'");
                Require(view.ViewModel.OtherRoutes.Any(r => r.Id == RouteCatalogue.WinSu2Id),
                    "Other options must list win-su2-850 on Windows");

                var otherExpander = Need<Expander>(view, "OtherOptionsExpander");
                otherExpander.IsExpanded = true;
                Settle(window);

                var switchBtn = Need<StackPanel>(view, "OtherRoutesList")
                    .GetVisualDescendants().OfType<Button>()
                    .FirstOrDefault(b => Equals(b.Tag, RouteCatalogue.WinSu2Id))
                    ?? throw new InvalidOperationException("Missing route switch button for win-su2-850");
                Click(switchBtn);   // settle-only: a Solver setup control, outside the direct-command surfaces (entrypoints.py)
                Settle(window);

                Require(view.SelectedRouteId == RouteCatalogue.WinSu2Id,
                    $"route did not switch to {RouteCatalogue.WinSu2Id}, actual '{view.SelectedRouteId}'");
                Require(view.ViewModel.RouteId == RouteCatalogue.WinSu2Id && view.ViewModel.Steps.Count == 4,
                    $"expected 4 SU2 steps after switch, got {view.ViewModel.Steps.Count}");
                Require(view.ViewModel.OtherRoutes.Any(r => r.Id == RouteCatalogue.WinWslOpenFoamId),
                    "OpenFOAM WSL route should now appear under Other options");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    private static void CheckCopyReportZeroPii()
    {
        string dir = NewScratchDir("slv-report");
        try
        {
            string fakeUser = "FakeDesignerName";
            string fakePath = "C:\\" + "Users\\" + fakeUser + "\\AppData\\Local\\temp";
            string fakeSid = "S-1-5-" + "21-111111111-222222222-333333333-1001";
            string fakeKey = "sk-" + "secret1234567890abcdef";
            var service = new SolverSetupService(dir, new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: true, wslVersion: 2)));
            Pump(service.RunSurveyAsync());
            service.RecordStepOutcome(new EnvironmentStepFact(
                "step-pii", "sess-pii", RouteCatalogue.WinWslOpenFoamId, "2512.1.0",
                "wsl.base.import", null, DateTimeOffset.UtcNow.AddSeconds(-1), DateTimeOffset.UtcNow,
                StepOutcome.Failed, "unknown", 1, false, 0,
                $"Failed at {fakePath} SID {fakeSid} key={fakeKey}",
                1000));

            var view = new SolverSetupView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                view.BindService(service, sessionId: "sess-pii");
                Settle(window);

                Click(Need<Button>(view, "CopyReportButton"));   // settle-only: a Solver setup control, outside the direct-command surfaces (entrypoints.py)
                Settle(window);

                string report = view.LastCopiedReport ?? "";
                Require(report.Contains("CFD Workbench Solver Setup Report", StringComparison.Ordinal), "Report header missing");
                Require(!report.Contains(fakeUser, StringComparison.OrdinalIgnoreCase), "Report leaked Windows user name!");
                Require(!report.Contains("111111111-222222222", StringComparison.Ordinal), "Report leaked machine SID!");
                Require(!report.Contains(fakeKey, StringComparison.Ordinal), "Report leaked API key!");
                Require(Need<TextBlock>(view, "ReportReceiptText").IsVisible, "Inline Copy a report receipt should be visible");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    private static void CheckOfflineAssistantAndValidator()
    {
        string dir = NewScratchDir("slv-ai");
        try
        {
            var service = new SolverSetupService(dir, new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: false, wslVersion: null)));
            Pump(service.RunSurveyAsync());
            var view = new SolverSetupView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                view.BindService(service, hasApiKey: false);
                Settle(window);

                // AI-01 / DR-SETUP-4: no key shows offline notice and never disables rails.
                Require(Need<Control>(view, "AssistantOfflineCard").IsVisible, "Offline no-key notice must be visible");
                Require(!Need<TextBox>(view, "AssistantPromptBox").IsEnabled, "Assistant prompt should be disabled without a key");
                Require(Need<Button>(view, "PrimaryActionButton").IsEnabled, "Primary rails button must remain enabled without a key");

                // AI-11: valid explanation with resolvable citation is shown.
                var kbIds = new HashSet<string>(StringComparer.Ordinal) { "kb-wsl" };
                var shown = view.ApplyAssistantResponse(
                    """{"kind":"explanation","text":"WSL is turned off on this PC and needs Windows permission once.","citations":["kb-wsl"]}""",
                    knownKnowledgeIds: kbIds);
                Settle(window);
                Require(shown.Verdict == AssistantVerdict.Shown, $"expected Shown, got {shown.Verdict}: {shown.Message}");
                Require(Need<Control>(view, "AssistantResultCard").IsVisible, "AssistantResultCard must be visible after response");

                // AI-11: command-to-type explanation is withheld and shows fixed fallback.
                var withheld = view.ApplyAssistantResponse(
                    """{"kind":"explanation","text":"Run wsl --install -d Ubuntu to fix it.","citations":["kb-wsl"]}""",
                    knownKnowledgeIds: kbIds);
                Settle(window);
                Require(withheld.Verdict == AssistantVerdict.Withheld && withheld.Reason == "command-to-type",
                    $"expected Withheld(command-to-type), got {withheld.Verdict}({withheld.Reason})");
                Require(NeedText(view, "AssistantVerdictText").Contains("Response withheld", StringComparison.Ordinal),
                    $"expected withheld notice, got '{NeedText(view, "AssistantVerdictText")}'");

                // AI-11: disallowed step id is refused.
                var refused = view.ApplyAssistantResponse("""{"kind":"environment-step","stepId":"of.install"}""");
                Settle(window);
                Require(refused.Verdict == AssistantVerdict.Refused && refused.Reason == "step-not-allowed",
                    $"expected Refused(step-not-allowed), got {refused.Verdict}({refused.Reason})");

                // R2-08 (C6): when AssistantRuntimeHub is bound, SolverSetupView must enforce IsReadyForProposals
                // (key without passing 9-item eval stays locked with Unevaluated notice; passing eval enables prompt).
                using var hub = new CfdWorkbench.Desktop.Assistant.AssistantRuntimeHub();
                view.BindAssistant(hub);
                Settle(window);
                hub.SaveKey(CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic, "sk-ant-solver-setup-test-12345");
                view.BindAssistant(hub);
                Settle(window);
                Require(hub.HasApiKey && !hub.IsReadyForProposals, "Hub should have key but not yet be evaluated");
                Require(!Need<TextBox>(view, "AssistantPromptBox").IsEnabled,
                    "R2-08: SolverSetupView must keep AssistantPromptBox disabled until 9-item eval passes (IsReadyForProposals)");
                Require(Need<Control>(view, "AssistantOfflineCard").IsVisible,
                    "R2-08: SolverSetupView must keep AssistantOfflineCard visible when model is unevaluated");
                var usageChip = view.FindControl<TextBlock>("AssistantUsageChipText");
                Require(usageChip is not null && usageChip.Text!.Contains("Used ", StringComparison.Ordinal),
                    $"R2-08: SolverSetupView must display metered daily cap chip, got '{usageChip?.Text}'");

                Pump(Wave11AiUiTests.SeedPassingLiveReceiptAsync(hub));
                view.BindAssistant(hub);
                Settle(window);
                Require(hub.IsReadyForProposals, "Hub should be ready after passing 9-item eval");
                Require(Need<TextBox>(view, "AssistantPromptBox").IsEnabled && !Need<Control>(view, "AssistantOfflineCard").IsVisible,
                    "R2-08: SolverSetupView must enable AssistantPromptBox once IsReadyForProposals is true");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    private static void CheckInterruptedLaunch()
    {
        string dir = NewScratchDir("slv-resume");
        try
        {
            var survey = MakeWindowsSurvey(wslAvailable: false, wslVersion: null);
            var probe = new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: true, wslVersion: 2));
            var service = new SolverSetupService(dir, probe, setupActions: new NoRealSetupActions(),
                registrationNow: _ => new RegistrationNow(true, "{11111111-1111-1111-1111-111111111111}"));
            service.Store.Append(SetupFactEnvelope.ForSurvey(survey));
            var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
            var step = route.Steps.Single(s => s.Id == "wsl.enable");
            var attempt = new EnvironmentStepFact("resume-started", "previous-launch", route.Id, route.Version,
                step.Id, null, DateTimeOffset.UtcNow, null, StepOutcome.Started, null, null, false, 0, null, null);
            service.RecordStepOutcome(attempt);

            foreach (bool defer in new[] { true, false })
            {
                int savedFacts = service.Store.ReadAll().Count;
                using var controller = new WorkbenchController();
                var host = new ShellHost(controller);
                host.BindSolverSetup(service, sessionId: "resume-session", hasApiKey: true);
                if (!defer) host.SetStudioMode(true, announce: false);
                var window = new Window { Content = host, Width = 1280, Height = 800 };
                try
                {
                    window.Show();
                    Settle(window);
                    var offer = host.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.Name == "ContinueSolverSetupButton");
                    Require(offer is { IsEffectivelyVisible: true, Focusable: true }, "an interrupted setup offers a reachable Continue button");
                    string? help = AutomationProperties.GetHelpText(offer!);
                    Require(help?.Contains(step.Title, StringComparison.Ordinal) == true
                        && help.Contains("administrator", StringComparison.OrdinalIgnoreCase), "Continue names the next step and privilege boundary");
                    Require(probe.Calls == 0 && service.Store.ReadAll().Count == savedFacts, "launch runs no probe or setup and preserves the attempt");
                    Require(!ReferenceEquals(host.LayoutFactory.MainDocumentDock.ActiveDockable, host.SolverSetupDocument), "offer stays non-modal");
                    Require(host.RowDefinitions.Count == 4 && Grid.GetRow(host.StatusStrip) == 3, "the offer adds one shell row");
                    if (defer)
                    {
                        host.SetStudioMode(true, announce: false);
                        Settle(window);
                        Require(Grid.GetRow(host.StudioView) == Grid.GetRow(host.DockHost), "Studio opens in the workspace below the offer");
                        var later = host.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DeferSolverSetupButton");
                        Require(later.IsEffectivelyVisible && later.Focusable, "Later is keyboard reachable");
                        Require(later.Focus(), "Later takes focus before dismissal");
                        Click(later);
                        WaitIdle(controller, window);
                        host.RefreshPanes();
                        Require(service.Store.ReadAll().Count == savedFacts, "Later preserves the attempt");
                        Require(host.IsStudioActive && host.StudioView.CommandInput.IsFocused, "Later returns focus to the Studio command input");
                    }
                    else
                    {
                        Click(offer!);
                        WaitIdle(controller, window);
                        Require(ReferenceEquals(host.LayoutFactory.MainDocumentDock.ActiveDockable, host.SolverSetupDocument), "Continue opens setup");
                        Require(!host.IsStudioActive && host.SolverSetup.IsEffectivelyVisible, "Continue leaves Studio and reveals setup");
                        Require(host.SolverSetup.SessionId == "resume-session" && host.SolverSetup.HasApiKey,
                            "Continue preserves the bound setup session and API-key state");
                        Require(probe.Calls == 1 && host.SolverSetup.ViewModel.CurrentCard?.StepId == "wsl.base.download",
                            "a fresh survey advances the wizard past stale WSL setup information");
                        Require(service.Store.ReadAll().Count == savedFacts + 1 && host.SolverSetup.CurrentRun is null, "Continue adds only a fresh survey");
                    }
                    Require(!host.IsVisualAncestorOf(offer!), "dismissal removes the offer from the shell");
                    Require(host.RowDefinitions.Count == 3 && Grid.GetRow(host.StatusStrip) == 2, "dismissal restores the base shell rows");
                    Require(Grid.GetRow(host.StudioView) == Grid.GetRow(host.DockHost), "Studio and the dock share the workspace row");
                }
                finally { window.Close(); }
                if (defer) service.RecoverOnLaunch();
            }

            var install = new string('a', 64);
            service.RecordBackendCheck(new BackendCheckFact("resume-identify", DateTimeOffset.UtcNow, route.Id,
                route.BackendName, route.BackendVersion, "wsl://" + RouteCatalogue.WslDistroName, install, true,
                BackendCheckKind.Identify, true, route.ExpectedBuildId, "Disallowing", null, null, null, true, 10, null, "{11111111-1111-1111-1111-111111111111}"));
            service.RecordBackendCheck(new BackendCheckFact("resume-smoke", DateTimeOffset.UtcNow, route.Id,
                route.BackendName, route.BackendVersion, "wsl://" + RouteCatalogue.WslDistroName, install, true,
                BackendCheckKind.Smoke, true, route.ExpectedBuildId, "Disallowing", "courant_mean",
                route.SmokeScalarReference, route.SmokeRelativeTolerance, true, 10, null, "{11111111-1111-1111-1111-111111111111}"));
            using var completeController = new WorkbenchController();
            var complete = new ShellHost(completeController);
            complete.BindSolverSetup(service);
            var completeWindow = new Window { Content = complete, Width = 1280, Height = 800 };
            try
            {
                completeWindow.Show();
                Settle(completeWindow);
                Require(complete.IsSolverReady && !complete.GetVisualDescendants().OfType<Button>()
                    .Any(b => b.Name == "ContinueSolverSetupButton" && b.IsEffectivelyVisible), "a completed setup stays silent after a prior interruption");
            }
            finally { completeWindow.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    private static void CheckShellWiring()
    {
        string dir = NewScratchDir("slv-shell");
        try
        {
            var service = new SolverSetupService(dir, new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: false, wslVersion: null)));
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            host.BindSolverSetup(service);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);

                // F7a: zero first-launch nagging — SolverSetupDocument is NOT open at startup.
                Require(host.LayoutFactory.MainDocumentDock.VisibleDockables?.Contains(host.SolverSetupDocument) != true,
                    "Solver setup tab must not open automatically on first launch");
                Require(ReferenceEquals(host.LayoutFactory.MainDocumentDock.ActiveDockable, host.LayoutFactory.ModelDocument),
                    "Model document must stay active at startup");
                Require(!host.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ContinueSolverSetupButton" && b.IsEffectivelyVisible),
                    "an empty setup history stays silent");
                Require(host.RowDefinitions.Count == 3 && Grid.GetRow(host.StatusStrip) == 2, "a shell without an offer keeps its base rows");

                // StatusStrip shows derived Solver: not set up item.
                var solverText = Need<TextBlock>(host.StatusStrip, "SolverItemText");
                Require(solverText.Text == SolverSetupCopy.StripNotSetUp,
                    $"expected '{SolverSetupCopy.StripNotSetUp}', got '{solverText.Text}'");

                // CommandTable + NativeMenuBuilder View > Set up a solver (Modal: false).
                var row = CommandTable.Rows.Single(r => r.Id == "solver.setup");
                Require(row.Title == SolverSetupCopy.VerbTitle && row.Menu == "View" && !row.Modal,
                    $"CommandTable row mismatch: title='{row.Title}' menu='{row.Menu}' modal={row.Modal}");
                var menu = NativeMenuBuilder.BuildMenu(window);
                var viewMenu = menu.Items.OfType<NativeMenuItem>().Single(i => Equals(i.Header, "View")).Menu!;
                Require(viewMenu.Items.OfType<NativeMenuItem>().Any(i => Equals(i.Header, SolverSetupCopy.VerbTitle)),
                    "View menu is missing 'Set up a solver'");

                // Entry point 1: View > Set up a solver command opens non-blocking Dock document tab.
                Pump(host.RunCommand("solver.setup"));
                Settle(window);
                Require(host.LayoutFactory.MainDocumentDock.VisibleDockables!.Contains(host.SolverSetupDocument),
                    "RunCommand('solver.setup') did not add SolverSetupDocument to MainDocumentDock");
                Require(ReferenceEquals(host.LayoutFactory.MainDocumentDock.ActiveDockable, host.SolverSetupDocument),
                    "RunCommand('solver.setup') did not activate SolverSetupDocument");
                Require(ReferenceEquals(host.SolverSetupDocument.Context, host.SolverSetup),
                    "SolverSetupDocument.Context must be host.SolverSetup");

                // Non-blocking: user can switch back to ModelDocument without closing SolverSetup.
                host.LayoutFactory.MainDocumentDock.ActiveDockable = host.LayoutFactory.ModelDocument;
                Settle(window);
                Require(ReferenceEquals(host.LayoutFactory.MainDocumentDock.ActiveDockable, host.LayoutFactory.ModelDocument),
                    "Could not switch back from Solver setup tab to Model document");

                // Entry point 2: StatusStrip Solver button opens/focuses SolverSetupDocument.
                host.CloseSolverSetup();
                Settle(window);
                Require(!host.LayoutFactory.MainDocumentDock.VisibleDockables!.Contains(host.SolverSetupDocument),
                    "CloseSolverSetup did not remove SolverSetupDocument");
                host.SetStudioMode(true, announce: false);
                Click(Need<Button>(host.StatusStrip, "SolverButton"));   // settle-only: a Solver setup control, outside the direct-command surfaces (entrypoints.py)
                Settle(window);
                Require(ReferenceEquals(host.LayoutFactory.MainDocumentDock.ActiveDockable, host.SolverSetupDocument),
                    "Clicking StatusStrip SolverButton did not open SolverSetupDocument");
                Require(!host.IsStudioActive && host.SolverSetup.IsEffectivelyVisible, "StatusStrip leaves Studio and reveals setup");

                // Entry point 3: AnalysisPanel 'Set up a solver' entry opens/focuses SolverSetupDocument.
                host.CloseSolverSetup();
                Pump(controller.OpenExampleAsync());
                controller.ToggleAnalysis();
                host.RefreshPanes();
                Settle(window);
                var analysisSolverBtn = Need<Button>(host.AnalysisPanel, "SolverSetupButton");
                Require(analysisSolverBtn.IsEffectivelyVisible, "AnalysisPanel SolverSetupButton must be visible in Analysis");
                Click(analysisSolverBtn);   // settle-only: a Solver setup control, outside the direct-command surfaces (entrypoints.py)
                Settle(window);
                Require(ReferenceEquals(host.LayoutFactory.MainDocumentDock.ActiveDockable, host.SolverSetupDocument),
                    "Clicking AnalysisPanel SolverSetupButton did not open SolverSetupDocument");

                // StatusStrip derived Solver state transitions.
                host.StatusStrip.ShowSolverState(new SolverStatusSummary(
                    SolverReadiness.SettingUp, "Solver: step 3 of 9", "OpenFOAM", "v2512", null, false, 3, 9, 0.3, null, null, null));
                Require(solverText.Text == "Solver: step 3 of 9", $"expected SettingUp label, got '{solverText.Text}'");
                host.StatusStrip.ShowSolverState(new SolverStatusSummary(
                    SolverReadiness.Ready, SolverSetupCopy.StripReady, "OpenFOAM", "v2512", "_bd2b6720", true, null, null, 1.0, DateTimeOffset.UtcNow, 4000, null));
                Require(solverText.Text == SolverSetupCopy.StripReady, $"expected Ready label, got '{solverText.Text}'");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    /// <summary>
    /// Ruling 340 (FR-113): the primary button runs the card's step through the setup executor, here over stub actions that can never
    /// reach WSL, the network or a real download. The window shows the step and its bytes while it runs, Stop cancels it, and each
    /// step's outcome is shown; one click runs only the card's step.
    /// </summary>
    private static void CheckPrimaryButtonDrivesExecutor()
    {
        string dir = NewScratchDir("slv-exec");
        try
        {
            var survey = MakeWindowsSurvey(wslAvailable: true, wslVersion: 2);
            var actions = new StubSetupActions(survey);
            var service = new SolverSetupService(dir, new StubSurveyProbe(survey), setupActions: actions,
                executorOptions: new SetupExecutorOptions(dir, SetupExecutorOptions.ScratchPrefix + "desk-stub"));
            var view = new SolverSetupView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                view.BindService(service, RouteCatalogue.WinWslOpenFoamId);
                Pump(view.RunSurveyAsync());
                Settle(window);
                Require(view.ViewModel.CurrentCard?.StepId == "wsl.base.download", $"expected the download card, got {view.ViewModel.CurrentCard?.StepId}");
                var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
                var image = RouteCatalogue.PinsFor(route, SetupArch.Arm64).Single(p => p.FileName.EndsWith(".wsl", StringComparison.Ordinal));
                var primary = Need<Button>(view, "PrimaryActionButton");
                var stop = Need<Button>(view, "StopRunButton");
                var cacheLine = Need<TextBlock>(view, "CacheSizeText");
                Require(!cacheLine.IsVisible, "no image yet, so no cache line");

                // Start the download, see it run, then Stop it.
                actions.HoldDownload = true;
                Click(primary);
                Pump(actions.DownloadReached.Task);
                Settle(window);
                Require(stop.IsEffectivelyVisible && stop.IsEnabled && !primary.IsEnabled, "a running step shows Stop and holds the primary button");
                string running = NeedText(view, "RunProgressText");
                string downloadTitle = route.Steps.Single(s => s.Id == "wsl.base.download").Title;
                Require(running == SolverSetupCopy.RunProgress(4, 9, downloadTitle) + " " + SolverSetupCopy.RunBytes(image.SizeBytes / 2, image.SizeBytes),
                    "the step and its bytes while it runs: " + running);
                Click(stop);
                Pump(view.CurrentRun!);
                Settle(window);
                var stopped = view.LastRunSteps[^1];
                Require(stopped.StepId == "wsl.base.download" && stopped.Outcome == StepOutcome.Interrupted &&
                        stopped.Message.StartsWith(SetupRunCopy.StoppedByYou, StringComparison.Ordinal), $"Stop ends the step: {stopped.Outcome} {stopped.Message}");
                Require(NeedText(view, "ReportReceiptText") == stopped.Message, "the stop is said in the window");
                Require(!stop.IsVisible && primary.IsEnabled, "after the stop the step can start again");

                // Start it again: it completes, each step's outcome is listed, and the card moves on.
                actions.HoldDownload = false;
                Click(primary);
                Pump(view.CurrentRun!);
                Settle(window);
                var done = view.LastRunSteps[^1];
                Require(done.StepId == "wsl.base.download" && done.Outcome == StepOutcome.Succeeded && done.Bytes == image.SizeBytes &&
                        done.Message.EndsWith($" {Math.Round(image.SizeBytes / 1e6):0} MB downloaded.", StringComparison.Ordinal), $"the download's outcome: {done.Outcome} {done.Message}");
                string lines = NeedText(view, "RunProgressText");
                foreach (var step in view.LastRunSteps)
                    Require(lines.Contains($"{step.StepNumber}. {step.Title}: {step.Message}", StringComparison.Ordinal), "each step's outcome is listed: " + lines);
                Require(view.ViewModel.CurrentCard?.StepId == "wsl.base.import", $"the card moves on, got {view.ViewModel.CurrentCard?.StepId}");
                long cached = new FileInfo(Path.Combine(dir, "cache", image.FileName)).Length;
                Require(cacheLine.IsEffectivelyVisible && cacheLine.Text == SolverSetupCopy.CacheSize(cached),
                    "the kept image's size is shown while it exists (Ruling 346 D3): " + cacheLine.Text);
                Require(string.Join(",", actions.Calls) == "download,download", "one click runs only the card's step: " + string.Join(",", actions.Calls));
                Require(service.Store.ReadAll().Count(f => f.Kind == SetupFactEnvelope.KindConsent && f.Consent!.StepId == "wsl.base.download") == 2,
                    "each click records consent with the technical details shown");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Ruling 346: a check that builds the shell's own service (as OpenSolverSetup does, e.g. the Wave10 checks) holds refusing
    /// actions, so a click on the primary button can never download, import, elevate or call WSL. The type is checked before any
    /// action is called, so this check, red, calls none of the real ones.
    /// </summary>
    private static void CheckProductServiceRefusesRealActions()
    {
        var service = new SolverSetupService();
        var actions = service.Executor?.Actions;
        Require(actions is NoRealSetupActions, "the harness's product service holds refusing actions, not " + (actions?.GetType().Name ?? "none"));
        var pin = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId)!.Pins[0];
        foreach (var (name, call) in new (string, Func<Task>)[]
        {
            ("download", () => actions!.DownloadAsync(pin, TestTemp.Combine("never"), null, CancellationToken.None)),
            ("import", () => actions!.ImportAsync("cfdw-never", "never", "never", TimeSpan.Zero, CancellationToken.None)),
            ("elevate", () => actions!.EnableWslElevatedAsync(CancellationToken.None)),
            ("survey", () => actions!.SurveyAsync(CancellationToken.None)),
        })
        {
            var refused = Record(() => call().GetAwaiter().GetResult());
            Require(refused is InvalidOperationException { Message: NoRealSetupActions.Message }, $"{name} is refused: {refused?.Message ?? "it ran"}");
        }
    }

    /// <summary>
    /// FR-119 (Ruling 346 item 2): the window lists every step first (what it does, its size, the licence); one action runs every step
    /// still to do over the stub computer; it stops at Windows' administrator prompt only when the person chooses No, at the restart, at
    /// the licence (no licence is accepted without its own click on the card that shows it) and at a failure; after the licence click the
    /// rest runs to Ready. Every step that ran has its own consent with its technical command.
    /// </summary>
    private static void CheckRunAll()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        int Number(string id) => route.Steps.ToList().FindIndex(s => s.Id == id) + 1;

        // A computer without WSL 2: the list first, then one action to the restart.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { WslOn = false }, (world, service, view, window) =>
        {
            var plan = Need<StackPanel>(view, "PlanPanel");
            Require(plan.IsEffectivelyVisible && NeedText(view, "PlanHeadingText") == SolverSetupCopy.PlanHeading, "the list is shown first");
            var lines = view.PlanLines;
            Require(lines.Count == route.Steps.Count, $"every step is listed: {lines.Count} of {route.Steps.Count}");
            for (int i = 0; i < route.Steps.Count; i++)
            {
                var step = route.Steps[i];
                string line = lines[i];
                Require(line.Contains($"{i + 1}. {step.Title}", StringComparison.Ordinal) && line.Contains(step.PlainWhat, StringComparison.Ordinal)
                    && line.Contains(step.TimeEstimate, StringComparison.Ordinal), "what it does: " + line);
                string size = RouteCatalogue.DownloadEstimateFor(route, step, SetupArch.Arm64);
                Require(size == "none" || line.Contains(SolverSetupCopy.PlanDownload(size), StringComparison.Ordinal), "its size: " + line);
                Require(!step.NeedsAdmin || line.Contains(SolverSetupCopy.NeedsAdminBadge, StringComparison.Ordinal), "the administrator prompt: " + line);
                Require(!step.NeedsRestart || line.Contains(SolverSetupCopy.NeedsRestartBadge, StringComparison.Ordinal), "the restart: " + line);
                Require(string.IsNullOrEmpty(step.TermsId) || line.Contains(SolverSetupCopy.PlanLicence(step.TermsId), StringComparison.Ordinal), "the licence: " + line);
            }
            Require(lines[Number("of.install") - 1].Contains("GPL-3.0", StringComparison.Ordinal), "the licence is named in the list");
            var runAll = Need<Button>(view, "RunAllButton");
            Require(runAll.IsEffectivelyVisible && runAll.IsEnabled && (string?)runAll.Content == SolverSetupCopy.RunAllButton, "one action runs the rest");
            Require(Need<Button>(view, "PrimaryActionButton").IsEffectivelyVisible, "one step at a time stays available");
            Require(world.ElevationCalls == 0 && !world.Calls.Any(c => c.StartsWith("download", StringComparison.Ordinal)), "nothing ran before the click");

            Click(runAll);
            Pump(view.CurrentRun!);
            Settle(window);
            Require(view.LastRunOutcome == SetupRunOutcome.NeedsRestart && view.ViewModel.Screen == SetupScreenKind.NeedsRestart,
                $"it stops at the restart: {view.LastRunOutcome}, {view.ViewModel.Screen}");
            Require(world.ElevationCalls == 1 && !world.Calls.Any(c => c.StartsWith("download", StringComparison.Ordinal)),
                "Windows' prompt was the one elevated step; nothing downloaded before the restart");
            Require(Consents(service, "wsl.enable") == 1, "the elevated step has its own consent");

            // The person restarts Windows and opens setup again: one action runs to the licence and stops there.
            world.WslOn = true;
            world.RestartWindows();
            Pump(view.RunSurveyAsync());
            Settle(window);
            Click(runAll);
            Pump(view.CurrentRun!);
            Settle(window);
            Require(view.LastRunOutcome == SetupRunOutcome.Paused && view.ViewModel.CurrentCard?.StepId == "of.install",
                $"it stops at the licence: {view.LastRunOutcome}, {view.ViewModel.CurrentCard?.StepId}");
            Require(NeedText(view, "ReportReceiptText") == SolverSetupCopy.StoppedForLicence(Number("of.install"), "Install OpenFOAM"),
                "it says why it stopped: " + NeedText(view, "ReportReceiptText"));
            Require(Need<StackPanel>(view, "TermsPanel").IsEffectivelyVisible && (string?)runAll.Content == SolverSetupCopy.AcceptAndRunAllButton,
                "the licence is shown with the accept action");
            Require(Consents(service, "of.install") == 0, "no licence was accepted for the person");
            var termsExpander = Need<Expander>(view, "TermsExpander");
            Require(!termsExpander.IsExpanded && !runAll.IsEnabled, "FR-124: Accept stays disabled until the licence text is opened");
            foreach (string id in new[] { "wsl.base.download", "wsl.base.import", "of.repo" })
                Require(view.LastRunSteps.Any(s => s.StepId == id && s.Outcome == StepOutcome.Succeeded) && Consents(service, id) == 1,
                    $"{id} ran with its own consent: {string.Join(", ", view.LastRunSteps.Select(s => s.StepId + " " + s.Outcome))}");

            // Opening the licence text enables Accept; accepting the licence on its card runs the rest to Ready.
            termsExpander.IsExpanded = true;
            Settle(window);
            Require(Need<TextBlock>(view, "TermsText").IsEffectivelyVisible && runAll.IsEnabled, "opening the licence text enables Accept");
            Click(runAll);
            Pump(view.CurrentRun!);
            Settle(window);
            Require(view.LastRunOutcome == SetupRunOutcome.Ready && view.ViewModel.Screen == SetupScreenKind.Ready, $"Ready: {view.LastRunOutcome}, {view.ViewModel.Screen}");
            var accepted = service.Store.ReadAll().Where(f => f.Consent is { StepId: "of.install" }).Select(f => f.Consent!).ToList();
            Require(accepted is [{ TermsAccepted: true, TermsCopyId: RunAllConsent.AcceptCopyId }], "the licence consent is the click on its card");
            Require(Consents(service, "of.identify") == 1 && Consents(service, "smoke.openfoam") == 1, "the last steps ran with their consent");
            Require(world.ElevationCalls == 1, "Windows was asked once");
        });

        // Choosing No in Windows' prompt stops the run there; nothing else runs.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { WslOn = false, DeclineElevation = true }, (world, _, view, window) =>
        {
            Click(Need<Button>(view, "RunAllButton"));
            Pump(view.CurrentRun!);
            Settle(window);
            Require(view.LastRunOutcome == SetupRunOutcome.Stopped && view.LastRunSteps[^1] is { StepId: "wsl.enable", Outcome: StepOutcome.Declined },
                $"No at the prompt stops the run: {view.LastRunOutcome} {view.LastRunSteps[^1].StepId} {view.LastRunSteps[^1].Outcome}");
            Require(!world.Calls.Any(c => c.StartsWith("download", StringComparison.Ordinal)), "nothing else ran");
        });

        // A failure stops the run at the failed step.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { FailStep = "of.repo" }, (_, service, view, window) =>
        {
            Click(Need<Button>(view, "RunAllButton"));
            Pump(view.CurrentRun!);
            Settle(window);
            Require(view.LastRunOutcome == SetupRunOutcome.Stopped && view.LastRunSteps[^1] is { StepId: "of.repo", Outcome: StepOutcome.Failed },
                $"a failure stops the run: {view.LastRunOutcome} {view.LastRunSteps[^1].StepId} {view.LastRunSteps[^1].Outcome}");
            Require(Consents(service, "of.install") == 0, "no step after the failure ran");
        });
    }

    /// <summary>
    /// "Try this step again" looks at the computer and then runs the step that failed (SETUP r1, slice 2); it starts no other step. Where
    /// the person must first do something outside Windows (the firmware steps), the button says "Check again": it looks, asks Windows for
    /// nothing, and the step's own card is back.
    /// </summary>
    private static void CheckTryStepAgain()
    {
        static int Count(CfdWorkbench.Tests.Shared.SetupStubWorld world, string start) => world.Calls.Count(c => c.StartsWith(start, StringComparison.Ordinal));

        // A download that failed, tried again while the cause is still there, and again after it is gone.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { FailStep = "wsl.base.download" }, (world, service, view, window) =>
        {
            void Press(string button) { Click(Need<Button>(view, button)); Pump(view.CurrentRun!); Settle(window); }
            var retry = Need<Button>(view, "RetryStepButton");
            Press("PrimaryActionButton");
            Require(view.ViewModel.Screen == SetupScreenKind.FailedKnown && retry.IsEffectivelyVisible && (string?)retry.Content == SolverSetupCopy.TryStepAgainButton,
                $"positive control: the failure offers the button: {view.ViewModel.Screen}, {retry.Content}");
            Press("RetryStepButton");
            Require(Count(world, "download ") == 2, $"the button runs the step: {Count(world, "download ")} downloads");
            Require(view.ViewModel.Screen == SetupScreenKind.FailedKnown && view.ViewModel.CauseCode == "net.offline", "the cause is still there, and says so again");
            world.FailStep = null;
            Press("RetryStepButton");
            Require(Count(world, "download ") == 3 && view.LastRunSteps.Any(s => s is { StepId: "wsl.base.download", Outcome: StepOutcome.Succeeded }),
                "the cause gone, the step is done: " + string.Join(", ", view.LastRunSteps.Select(s => s.StepId + " " + s.Outcome)));
            Require(Count(world, "import ") == 0 && view.ViewModel is { Screen: SetupScreenKind.StepReady, CurrentCard.StepId: "wsl.base.import" },
                $"no other step ran, and the next one is offered: {view.ViewModel.Screen}, {view.ViewModel.CurrentCard?.StepId}");
            Require(Consents(service, "wsl.base.download") == 3, "each start of the step has its consent");
        });

        // The whole plan was started: the button says that it goes on with it, and does, up to the licence that needs its own click.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { FailStep = "wsl.base.download" }, (world, service, view, window) =>
        {
            void Press(string button) { Click(Need<Button>(view, button)); Pump(view.CurrentRun!); Settle(window); }
            Press("RunAllButton");
            Require((string?)Need<Button>(view, "RetryStepButton").Content == SolverSetupCopy.TryAgainAndGoOnButton, $"the button says it: {Need<Button>(view, "RetryStepButton").Content}");
            world.FailStep = null;
            Press("RetryStepButton");
            Require(view.LastRunOutcome == SetupRunOutcome.Paused && view.ViewModel.CurrentCard?.StepId == "of.install" && Consents(service, "of.install") == 0,
                $"it goes on to the licence and stops there: {view.LastRunOutcome}, {view.ViewModel.CurrentCard?.StepId}");
        });

        // No in Windows' prompt: the button asks Windows again.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { WslOn = false, DeclineElevation = true }, (world, _, view, window) =>
        {
            Click(Need<Button>(view, "RunAllButton"));
            Pump(view.CurrentRun!);
            Settle(window);
            world.DeclineElevation = false;
            Click(Need<Button>(view, "RetryStepButton"));
            Pump(view.CurrentRun!);
            Settle(window);
            Require(world.ElevationCalls == 2 && view.ViewModel.Screen == SetupScreenKind.NeedsRestart, $"{world.ElevationCalls} prompts, {view.ViewModel.Screen}");
        });

        // One step was started, and its cause went away together with its work: nothing is started, the next step is offered.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { WslOn = false, DeclineElevation = true }, (world, _, view, window) =>
        {
            Click(Need<Button>(view, "PrimaryActionButton"));
            Pump(view.CurrentRun!);
            Settle(window);
            world.WslOn = true;
            Click(Need<Button>(view, "RetryStepButton"));
            Pump(view.CurrentRun!);
            Settle(window);
            Require(world.ElevationCalls == 1 && Count(world, "download ") == 0 && view.ViewModel.CurrentCard?.StepId == "wsl.base.download",
                $"{world.ElevationCalls} prompts, {Count(world, "download ")} downloads, {view.ViewModel.CurrentCard?.StepId}");
        });

        // The firmware steps: "Check again" only looks.
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { WslOn = false }, (world, service, view, window) =>
        {
            var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
            service.RecordStepOutcome(new EnvironmentStepFact("virt-1", view.SessionId, route.Id, route.Version, "wsl.enable", null,
                DateTimeOffset.UtcNow.AddSeconds(-2), DateTimeOffset.UtcNow, StepOutcome.Failed, "win.virtualization-off", 1, true, 0, null, 2000));
            view.RefreshProjection();
            Settle(window);
            var retry = Need<Button>(view, "RetryStepButton");
            Require((string?)retry.Content == SolverSetupCopy.CheckAgainButton, "positive control: the firmware steps say Check again");
            Click(retry);
            Pump(view.CurrentRun!);
            Settle(window);
            Require(world.ElevationCalls == 0 && view.ViewModel is { Screen: SetupScreenKind.StepReady, CurrentCard.StepId: "wsl.enable" }
                    && Need<Button>(view, "RunAllButton").IsEffectivelyVisible,
                $"it only looks, and the step's card is back: {world.ElevationCalls} prompts, {view.ViewModel.Screen}");
        });
    }

    /// <summary>Packages that cannot be repaired: the failure itself offers to remove what setup made, and setup then starts from its download.</summary>
    private static void CheckBrokenPackagesOfferRemove()
    {
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld(), (world, service, view, window) =>
        {
            void Press(string button) { Click(Need<Button>(view, button)); Pump(view.CurrentRun!); Settle(window); }
            Press("RunAllButton");
            Need<Expander>(view, "TermsExpander").IsExpanded = true;
            Settle(window);
            world.InstallErrorAlways = "Temporary failure resolving 'ports.ubuntu.com'";
            Press("RunAllButton");
            var remove = view.FindControl<Button>("FailureRemoveButton");
            Require(remove is { IsVisible: false }, "another failure does not offer to remove anything");
            world.InstallErrorAlways = "E: dpkg was interrupted, you must manually run 'dpkg --configure -a' to correct the problem.";
            Press("RetryStepButton");
            Require(view.ViewModel.CauseCode == "apt.broken" && remove!.IsEffectivelyVisible, $"the failure offers it: {view.ViewModel.CauseCode}");
            Require(world.DistroNames().Count == 1, "nothing is removed before the person says so");
            Click(Need<Button>(view, "FailureRemoveButton"));
            Pump(Becomes(Need<Border>(view, "RemoveConfirmPanel"), visible: true));
            Settle(window);
            Require(world.DistroNames().Count == 1 && Need<Border>(view, "RemoveConfirmPanel").IsEffectivelyVisible, "it asks first");
            Press("RemoveConfirmButton");
            Require(world.DistroNames().Count == 0 && Consents(service, "wsl.unregister") == 1, "the click removes it, with its consent");
            Require(view.ViewModel is { Screen: SetupScreenKind.StepReady, CurrentCard.StepId: "wsl.base.download" }
                    && Need<Button>(view, "RunAllButton").IsEffectivelyVisible, $"setup starts again: {view.ViewModel.Screen}, {view.ViewModel.CurrentCard?.StepId}");
        });
    }

    /// <summary>A silent download in the window: what is awaited and for how long, Try again that reaches the download, and Stop.</summary>
    private static void CheckWaitLine()
    {
        string dir = NewScratchDir("slv-wait");
        try
        {
            var again = new TaskCompletionSource();
            var survey = MakeWindowsSurvey(wslAvailable: true, wslVersion: 2);
            var actions = new StubSetupActions(survey) { HoldDownload = true, Wait = new SetupWait(SetupRunCopy.NoData(75, 200_000_000, 388_000_000), () => again.SetResult()) };
            var service = new SolverSetupService(dir, new StubSurveyProbe(survey), setupActions: actions,
                executorOptions: new SetupExecutorOptions(dir, SetupExecutorOptions.ScratchPrefix + "desk-wait"));
            var view = new SolverSetupView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                view.BindService(service, RouteCatalogue.WinWslOpenFoamId);
                Pump(view.RunSurveyAsync());
                Settle(window);
                var panel = Need<Control>(view, "WaitPanel");
                Require(!panel.IsVisible, "nothing is awaited yet");
                Click(Need<Button>(view, "PrimaryActionButton"));
                Pump(actions.DownloadReached.Task);
                Settle(window);
                Require(panel.IsEffectivelyVisible && NeedText(view, "WaitText") == "No data for 75 seconds. 200 of 388 MB are here. The download goes on by itself when data comes.",
                    "the wait is said: " + NeedText(view, "WaitText"));
                Click(Need<Button>(view, "WaitTryAgainButton"));
                Pump(again.Task);
                Require(view.CurrentRun is { IsCompleted: false }, "Try again reaches the download and ends nothing");
                Click(Need<Button>(view, "WaitStopButton"));
                Pump(view.CurrentRun!);
                Settle(window);
                Require(view.LastRunSteps[^1].Outcome == StepOutcome.Interrupted && !panel.IsVisible, $"Stop ends it: {view.LastRunSteps[^1].Outcome}");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    /// <summary>
    /// WSL turned on by hand, Windows' own pending sign set for ever, no Linux: the window asks for one restart. The note is written where
    /// the person sees the screen, not only by a run of the executor, so the same screen does not come back after the restart.
    /// </summary>
    private static void CheckOneRestartInTheWindow()
    {
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { RebootPending = true }, (world, service, view, window) =>
        {
            int Notes() => service.Store.ReadAll().Count(f => f.Step is { StepId: "os.restart", Outcome: StepOutcome.NeedsRestart });
            Require(view.ViewModel.Screen == SetupScreenKind.NeedsRestart, $"the screen asks for a restart: {view.ViewModel.Screen}");
            Require(Notes() == 1, $"shown once, noted once: {Notes()}");
            Pump(view.RunSurveyAsync());
            Settle(window);
            Require(view.ViewModel.Screen == SetupScreenKind.NeedsRestart && Notes() == 1, $"another look before the restart changes nothing: {view.ViewModel.Screen}, {Notes()}");
            world.RestartWindows();
            var next = new SolverSetupView();
            window.Content = next;
            next.BindService(service, RouteCatalogue.WinWslOpenFoamId);
            Pump(next.RunSurveyAsync());
            Settle(window);
            Require(next.ViewModel is { Screen: SetupScreenKind.StepReady, CurrentCard.StepId: "wsl.base.download" },
                $"after the restart setup goes on, though the sign is still set: {next.ViewModel.Screen}, {next.ViewModel.CurrentCard?.StepId}");
        });
    }

    /// <summary>
    /// The look of a retry runs no solver: with the packages installed, a failed start or test of OpenFOAM is run once by the button, not
    /// once by the look and once by the step, and a start that now works does not run the test as well.
    /// </summary>
    private static void CheckRetryRunsNothingElse()
    {
        static CfdWorkbench.Tests.Shared.SetupStubWorld Installed(string fails)
        {
            var world = new CfdWorkbench.Tests.Shared.SetupStubWorld { FailStep = fails };
            world.PreInstall(RouteCatalogue.LegacyArm64WslDistroName);
            return world;
        }
        static int Count(CfdWorkbench.Tests.Shared.SetupStubWorld world, string start) => world.Calls.Count(c => c.StartsWith(start, StringComparison.Ordinal));

        RunAllTrial(Installed("smoke.openfoam"), (world, _, view, window) =>
        {
            void Press(string button) { Click(Need<Button>(view, button)); Pump(view.CurrentRun!); Settle(window); }
            Require(view.ViewModel.CurrentCard?.StepId == "smoke.openfoam", $"positive control: {view.ViewModel.CurrentCard?.StepId}");
            Press("PrimaryActionButton");
            Require(view.ViewModel.CauseCode == "smoke.scalar", $"the test failed: {view.ViewModel.CauseCode}");
            int starts = Count(world, "identify "), tests = Count(world, "smoke ");
            Press("RetryStepButton");
            Require(Count(world, "smoke ") == tests + 1 && Count(world, "identify ") == starts,
                $"one press, one test: {Count(world, "smoke ") - tests} tests and {Count(world, "identify ") - starts} starts");
        }, RouteCatalogue.WslDistroName);

        RunAllTrial(Installed("of.identify"), (world, _, view, window) =>
        {
            void Press(string button) { Click(Need<Button>(view, button)); Pump(view.CurrentRun!); Settle(window); }
            Press("PrimaryActionButton");
            Require(view.ViewModel.Screen == SetupScreenKind.FailedKnown, $"the start failed: {view.ViewModel.Screen}");
            world.FailStep = null;
            Press("RetryStepButton");
            Require(Count(world, "smoke ") == 0 && view.ViewModel.CurrentCard?.StepId == "smoke.openfoam",
                $"the start works now, and the test waits for its own click: {Count(world, "smoke ")} tests, {view.ViewModel.Screen}");
        }, RouteCatalogue.WslDistroName);
    }

    private sealed class HeldProbe(CfdWorkbench.Tests.Shared.SetupStubWorld world) : IHostSurveyProbe
    {
        public TaskCompletionSource? Hold { get; set; }

        public async Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken = default, IProgress<SetupWait?>? watcher = null)
        {
            if (Hold is { } hold) await hold.Task;
            return world.Survey();
        }
    }

    private static void CheckCloseEndsThePlan()
    {
        string dir = NewScratchDir("slv-closeplan");
        try
        {
            var world = new CfdWorkbench.Tests.Shared.SetupStubWorld { DownloadGate = new TaskCompletionSource() };
            var service = new SolverSetupService(dir, new WorldProbe(world), setupActions: world,
                executorOptions: new SetupExecutorOptions(dir, SetupExecutorOptions.ScratchPrefix + "desk-closeplan"));
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            host.BindSolverSetup(service);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                host.OpenSolverSetup();
                Pump(host.SolverSetup.RunSurveyAsync());
                Settle(window);
                Click(Need<Button>(host.SolverSetup, "RunAllButton"));
                Pump(world.DownloadReached.Task);
                host.CloseSolverSetup();
                world.DownloadGate.SetResult();
                Pump(host.SolverSetup.CurrentRun!);
                Require(!world.Calls.Any(c => c.StartsWith("import ", StringComparison.Ordinal)), "setup was closed during the download, so no later step may start: " + string.Join("; ", world.Calls));
                Require(host.SolverSetup.LastRunOutcome == SetupRunOutcome.Cancelled, $"the plan ended: {host.SolverSetup.LastRunOutcome}");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    /// <summary>The disk fills while a step runs, so its end cannot be written; with space again the person goes on with one click.</summary>
    private static void CheckEndNotWritten()
    {
        var gate = new TaskCompletionSource();
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { DownloadGate = gate }, (world, service, view, window) =>
        {
            var write = service.Store.Write;
            Click(Need<Button>(view, "RunAllButton"));
            Pump(world.DownloadReached.Task);
            service.Store.Write = (_, _) => throw new IOException("full", unchecked((int)0x80070070));
            gate.SetResult();
            Pump(view.CurrentRun!);
            Settle(window);
            Require(NeedText(view, "ReportReceiptText").StartsWith("Setup cannot write its notes", StringComparison.Ordinal), NeedText(view, "ReportReceiptText"));
            Require(StepSelector.FindOpenAttempts(service.Store.ReadAll()).Count == 1, "positive control: the attempt has no end in the record");
            service.Store.Write = write;
            foreach (string button in new[] { "PrimaryActionButton", "RunAllButton" })
                Require(Need<Button>(view, button).IsEffectivelyEnabled, $"{button} works: an attempt without an end does not hold the next one");
            Click(Need<Button>(view, "RunAllButton"));
            Pump(view.CurrentRun!);
            Settle(window);
            Require(world.Calls.Any(c => c.StartsWith("import ", StringComparison.Ordinal)), "and setup goes on: " + string.Join("; ", world.Calls));
        });
    }

    private static void CheckReplacedIsNotReady()
    {
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld(), (world, _, view, window) =>
        {
            void Press(string button) { Click(Need<Button>(view, button)); Pump(view.CurrentRun!); Settle(window); }
            Press("RunAllButton");
            Need<Expander>(view, "TermsExpander").IsExpanded = true;
            Settle(window);
            Press("RunAllButton");
            Require(view.ViewModel.Screen == SetupScreenKind.Ready, $"positive control: {view.ViewModel.Screen}");
            string name = world.DistroNames().Single();
            world.ReplaceByHand(name, sameFolder: true);
            Pump(view.RunSurveyAsync());
            Settle(window);
            Require(view.ViewModel.Screen != SetupScreenKind.Ready && Need<Button>(view, "RunAllButton") is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true },
                $"the one that is there now was never tested, and setup can be started: {view.ViewModel.Screen}");
            Press("RunAllButton");
            Require(NeedText(view, "ReportReceiptText") == SetupRunCopy.NotProven(name) && world.Unregistered.Count == 0, "and it says what to do: " + NeedText(view, "ReportReceiptText"));
        });
    }

    /// <summary>A record that says Ready, for a tested Linux in the stub; the window is then opened on it.</summary>
    private static void CachedReadyWindow(Action<CfdWorkbench.Tests.Shared.SetupStubWorld, string, SolverSetupService, Func<MainWindow>> open)
    {
        const string Linux = RouteCatalogue.LegacyArm64WslDistroName;
        string dir = NewScratchDir("slv-start");
        try
        {
            var world = new CfdWorkbench.Tests.Shared.SetupStubWorld();
            world.PreInstall(Linux);
            var service = new SolverSetupService(dir, new WorldProbe(world), setupActions: world,
                executorOptions: new SetupExecutorOptions(dir, RouteCatalogue.WslDistroName));
            Pump(service.RunSurveyAsync());
            Require(service.Project().StatusSummary.Readiness == SolverReadiness.Ready, "positive control: the record says Ready");
            using var controller = new WorkbenchController();
            MainWindow? window = null;
            try
            {
                open(world, Linux, service, () =>
                {
                    window = new MainWindow(new PreferenceStore(NewScratchDir("slv-start-prefs"), () => new ProjectStore()), controller,
                        solverSetup: service) { Width = 1280, Height = 800 };
                    window.Show();
                    Settle(window);
                    return window;
                });
            }
            finally { window?.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    private static int Looks(SolverSetupService service) => service.Store.ReadAll().Count(f => f.Survey is not null);

    private static void CheckWindowStartReads()
    {
        foreach (string what in new[] { "same", "another", "gone", "held" })
            CachedReadyWindow((world, linux, service, start) =>
            {
                if (what is "another" or "held") world.ReplaceByHand(linux);
                if (what == "gone") world.RemoveByHand(linux);
                int before = Looks(service);
                if (what == "held")
                {
                    using var writer = new FileStream(service.Store.FilePath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
                    var attempted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var write = service.Store.Write;
                    service.Store.Write = (path, bytes) => { attempted.TrySetResult(); write(path, bytes); };
                    var release = Task.Run(async () => { await attempted.Task; await Task.Delay(200); writer.Dispose(); });
                    start();
                    var seen = System.Diagnostics.Stopwatch.StartNew();
                    while (!attempted.Task.IsCompleted && seen.Elapsed < TimeSpan.FromSeconds(20))
                    {
                        Thread.Sleep(20);
                        Dispatcher.UIThread.RunJobs();
                    }
                    Require(attempted.Task.IsCompleted, "held: the window must try to record its new look");
                    Pump(release);
                    var afterRelease = System.Diagnostics.Stopwatch.StartNew();
                    while (Looks(service) == before && afterRelease.Elapsed < TimeSpan.FromSeconds(20))
                    {
                        Thread.Sleep(20);
                        Dispatcher.UIThread.RunJobs();
                    }
                    Require(Looks(service) > before, "held: a read must not lose the new look");
                    return;
                }
                start();
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (what != "same" && Looks(service) == before && waited.Elapsed < TimeSpan.FromSeconds(20))
                {
                    Thread.Sleep(20);
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                }
                Require(what == "same" ? Looks(service) == before : Looks(service) > before,
                    $"{what}: looks at the computer at the window's start: {Looks(service) - before}");
                if (what == "gone")
                    Require(service.Project().CurrentCard?.StepId == "wsl.base.download", "gone: the install is offered, not another test: " + service.Project().CurrentCard?.StepId);
            });
    }

    /// <summary>The Run area's line beside its Run button, in the real window, with the record still saying Ready.</summary>
    private static void CheckRunAreaReads() => CachedReadyWindow((world, linux, _, start) =>
    {
        var window = start();
        var host = (ShellHost)window.Content!;
        string Line()
        {
            host.Controller.EnterArea(WorkbenchArea.Cad);
            host.Controller.EnterArea(WorkbenchArea.Run);
            Settle(window);
            return NeedText(host.ModelView.FindControl<Control>("RunWorkspace")!, "SolverReadinessText");
        }
        Require(Line() == RunCopy.SolverReadyBadge, "positive control: " + Line());
        world.ReplaceByHand(linux);
        Require(Line() != RunCopy.SolverReadyBadge, "another Linux is there, and the Run area still says " + Line());
    });

    /// <summary>The Run button itself, pressed in the real window, with the product's factory reading the stub.</summary>
    private static void CheckRunButtonReads() => CachedReadyWindow((world, linux, service, start) =>
    {
        var window = start();
        var host = (ShellHost)window.Content!;
        Pump(host.Controller.OpenExampleAsync());
        host.Controller.EnterRun();
        Settle(window);
        var view = host.ModelView.RunView;
        string runs = NewScratchDir("slv-runs");
        var factory = new QualifiedStartCounter(new LocalCfdRunSubstrateFactory(service.Store, runs,
            registration: SetupExecutor.ReadingFrom(world)));
        view.SubstrateFactory = factory;
        view.RefreshFromController();
        Settle(window);
        void Press()
        {
            int before = factory.Asked;
            var button = Need<Button>(view, "RunButton");
            Require(button.IsEffectivelyEnabled, "the Run button is offered");
            var reached = factory.NextAsk();
            Click(button);
            Pump(reached);
            Settle(window);
            Require(factory.Asked == before + 1, "the press reached the factory");
        }
        Press();
        Require(factory.Started == 1, "positive control: in the tested Linux the press starts: " + NeedText(view, "RunRefusalText"));
        world.ReplaceByHand(linux);
        Press();
        Require(factory.Started == 1, "another Linux is there, and the press still starts a run");
        Require(NeedText(view, "RunRefusalText") == RunCopy.Refusal(CfdSubstrateRefusal.NotAsTested), "and says why: " + NeedText(view, "RunRefusalText"));
        DeleteDir(runs);
    });

    /// <summary>The product's factory decides; a start it allows is counted and stops here, so no solver is ever launched.</summary>
    private sealed class QualifiedStartCounter(ICfdRunSubstrateFactory product) : ICfdRunSubstrateFactory
    {
        public int Asked { get; private set; }
        public int Started { get; private set; }
        private TaskCompletionSource asked = new();
        public Task NextAsk() => (asked = new()).Task;
        public CfdSubstrateRefusal? Qualify() => product.Qualify();

        public CfdSubstrateChoice Create()
        {
            Asked++;
            asked.TrySetResult();
            var choice = product.Create();
            if (!choice.Qualified) return choice;
            Started++;
            return new CfdSubstrateChoice(null, choice.Distro, CfdSubstrateRefusal.NotSurveyed);
        }
    }

    private static void CheckRemoveRefused()
    {
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld(), (world, service, view, window) =>
        {
            void Press(string button) { Click(Need<Button>(view, button)); Pump(view.CurrentRun!); Settle(window); }
            Press("RunAllButton");
            Need<Expander>(view, "TermsExpander").IsExpanded = true;
            Settle(window);
            Press("RunAllButton");
            Require(view.ViewModel.Screen == SetupScreenKind.Ready, $"positive control: {view.ViewModel.Screen}");
            string name = world.DistroNames().Single();
            world.ReplaceByHand(name, sameFolder: true);
            var question = Need<Border>(view, "RemoveConfirmPanel");
            Click(Need<Button>(view, "RemoveInstalledButton"));
            Pump(Becomes(question, visible: true));
            Settle(window);
            string asks = NeedText(view, "RemoveConfirmText");
            Require(asks.Contains(name, StringComparison.Ordinal) && asks.Contains(service.Executor!.Options.ImportFolder, StringComparison.Ordinal)
                    && asks.Contains("by its name", StringComparison.Ordinal), "the question names the Linux, its folder and how Windows removes: " + asks);
            Click(Need<Button>(view, "RemoveKeepButton"));
            Pump(Becomes(question, visible: false));
            Settle(window);
            Require(Consents(service, "wsl.unregister") == 0, "Keep it removes nothing");
            Click(Need<Button>(view, "RemoveInstalledButton"));
            Pump(Becomes(question, visible: true));
            Settle(window);
            Press("RemoveConfirmButton");
            Require(world.Unregistered.Count == 0 && NeedText(view, "ReportReceiptText") == SetupRunCopy.NotProven(name), "it says why: " + NeedText(view, "ReportReceiptText"));
            var details = Need<Expander>(view, "TechnicalDetailsExpander");
            Require(details is { IsEffectivelyVisible: true, IsExpanded: true } && NeedText(view, "TechnicalCommandText") == SetupCommands.RemoveYourself(name),
                "and how the person does it: " + NeedText(view, "TechnicalCommandText"));
        });
    }

    private static void CheckNotesCannotBeWritten()
    {
        foreach (string button in new[] { "PrimaryActionButton", "RunAllButton" })
        {
            RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld(), (world, service, view, window) =>
            {
                File.SetAttributes(service.Store.FilePath, FileAttributes.ReadOnly);
                try
                {
                    var fault = Record(() =>
                    {
                        Click(Need<Button>(view, button));
                        Pump(view.CurrentRun ?? Task.CompletedTask);
                    });
                    Settle(window);
                    Require(fault is null, $"{button}: no error reaches the window's event loop: {fault?.GetType().Name}");
                    Require(NeedText(view, "ReportReceiptText").StartsWith("Setup cannot write its notes", StringComparison.Ordinal), $"{button}: it says so: {NeedText(view, "ReportReceiptText")}");
                    Require(!world.Calls.Any(c => c.StartsWith("download ", StringComparison.Ordinal)), $"{button}: nothing is started without its note");
                }
                finally { File.SetAttributes(service.Store.FilePath, FileAttributes.Normal); }
                Click(Need<Button>(view, button));
                Pump(view.CurrentRun!);
                Settle(window);
                Require(world.Calls.Any(c => c.StartsWith("download ", StringComparison.Ordinal)), $"{button}: and it starts when the notes can be written");
            });
        }
    }

    private static void CheckNotesWriterDoesNotBlockWindow() => RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld(),
        (_, service, view, window) =>
        {
            string step = view.ViewModel.CurrentCard!.StepId;
            using var holder = new FileStream(service.Store.FilePath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
            var release = Task.Run(async () => { await Task.Delay(200); holder.Dispose(); });
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            Click(Need<Button>(view, "PrimaryActionButton"));
            var elapsedAtClick = elapsed.Elapsed;
            bool hadRun = view.CurrentRun is not null;
            var pending = view.CurrentRun ?? Task.CompletedTask;
            Pump(Task.WhenAll(release, pending));
            Settle(window);
            Require(elapsedAtClick < TimeSpan.FromMilliseconds(500), "a held writer must not block the window's thread");
            Require(hadRun, "the consent remains pending instead of being swallowed");
            Require(Consents(service, step) == 1, "the consent is written after the other writer releases");
        });

    private static void CheckCloseEndsPendingRetry()
    {
        string dir = NewScratchDir("slv-close");
        try
        {
            var world = new CfdWorkbench.Tests.Shared.SetupStubWorld { FailStep = "wsl.base.download" };
            var probe = new HeldProbe(world);
            var service = new SolverSetupService(dir, probe, setupActions: world,
                executorOptions: new SetupExecutorOptions(dir, SetupExecutorOptions.ScratchPrefix + "desk-close"));
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            host.BindSolverSetup(service);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                host.OpenSolverSetup();
                Pump(host.SolverSetup.RunSurveyAsync());
                Settle(window);
                Click(Need<Button>(host.SolverSetup, "PrimaryActionButton"));
                Pump(host.SolverSetup.CurrentRun!);
                Settle(window);
                world.FailStep = null;
                probe.Hold = new TaskCompletionSource();
                Click(Need<Button>(host.SolverSetup, "RetryStepButton"));
                Settle(window);
                host.CloseSolverSetup();
                probe.Hold.SetResult();
                Pump(host.SolverSetup.CurrentRun!);
                Settle(window);
                int downloads = world.Calls.Count(c => c.StartsWith("download ", StringComparison.Ordinal));
                Require(downloads == 1, $"setup was closed while the retry still looked, so nothing may start: {downloads} downloads");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    /// <summary>
    /// Security lens condition C2 (FR-119): a licence accepted on its card is bound to that one step id. With two licensed steps, the
    /// acceptance of the first never accepts the second: the run stops before it, and only the accepted step has a consent with its terms.
    /// The route has one licensed step, so a second is made by giving a later step a licence; nothing runs, MayRun only records.
    /// </summary>
    private static void CheckRunAllConsentTwoLicences()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var first = route.Steps.Single(s => s.Id == "of.install");
        var second = route.Steps.Single(s => s.Id == "smoke.openfoam") with { TermsId = "Other-Licence-1.0" };
        var plain = route.Steps.Single(s => s.Id == "of.identify");
        Require(first.TermsId is { Length: > 0 } && string.IsNullOrEmpty(plain.TermsId), "positive control: one step with a licence, one without");
        string dir = NewScratchDir("slv-consent2");
        try
        {
            var service = new SolverSetupService(dir, new StubSurveyProbe(MakeWindowsSurvey(wslAvailable: true, wslVersion: 2)));
            // FR-124: even for the accepted step id, omitting shownTermsIds refuses consent!
            var unshownConsent = new RunAllConsent(service, "s-unshown", route.Id, acceptedTermsStepId: first.Id);
            Require(!unshownConsent.MayRun(first) && unshownConsent.StoppedForLicence == first,
                "FR-124: accepting a licensed step without showing its licence text is refused");
            Require(Consents(service, first.Id) == 0, "nothing recorded when licence text was not shown");

            var shownFirst = new HashSet<string>(StringComparer.Ordinal) { first.TermsId! };
            var consent = new RunAllConsent(service, "s-two-licences", route.Id, acceptedTermsStepId: first.Id, shownTermsIds: shownFirst);
            Require(consent.MayRun(first), "the accepted licence's step runs");
            Require(consent.MayRun(plain), "a step with no licence runs");
            Require(!consent.MayRun(second), "a second licence is not accepted by the first one's click");
            Require(consent.StoppedForLicence == second, "the run says it stopped at the second licence");
            var facts = service.Store.ReadAll().Where(f => f.Kind == SetupFactEnvelope.KindConsent).Select(f => f.Consent!).ToList();
            Require(facts.Count(f => f.StepId == first.Id && f.TermsAccepted && f.TermsCopyId == RunAllConsent.AcceptCopyId) == 1,
                "the accepted licence is recorded once, with its terms and COPY-1304");
            Require(facts.Count(f => f.StepId == plain.Id && !f.TermsAccepted && f.TermsCopyId is null) == 1, "the plain step's consent carries no terms");
            Require(facts.All(f => f.StepId != second.Id), "nothing is recorded for the step whose licence was not accepted");

            var none = new RunAllConsent(service, "s-no-licence", route.Id, acceptedTermsStepId: null);
            Require(!none.MayRun(first) && none.StoppedForLicence == first, "with no licence accepted, the first licensed step stops the run");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void CheckAcceptDisabledUntilLicenceShown()
    {
        RunAllTrial(new CfdWorkbench.Tests.Shared.SetupStubWorld { WslOn = true }, (_, service, view, window) =>
        {
            var runAll = Need<Button>(view, "RunAllButton");
            var primary = Need<Button>(view, "PrimaryActionButton");
            // Run non-licensed steps up to of.install (GPL-3.0).
            Click(runAll);
            Pump(view.CurrentRun!);
            Settle(window);
            Require(view.ViewModel.CurrentCard?.StepId == "of.install", $"expected of.install, got {view.ViewModel.CurrentCard?.StepId}");
            Require((string?)runAll.Content == SolverSetupCopy.AcceptAndRunAllButton, "expected combined-consent Accept label");

            // FR-124: before the licence text is opened/shown on screen, BOTH Accept buttons MUST be disabled!
            var termsExpander = Need<Expander>(view, "TermsExpander");
            var hint = Need<TextBlock>(view, "TermsRequiredHintText");
            Require(AutomationProperties.GetHelpText(termsExpander)?.Contains("1 licence remaining", StringComparison.Ordinal) == true,
                "the collapsed licence exposes the unread count");
            Require(AutomationProperties.GetHelpText(primary)?.Contains("Open and read", StringComparison.Ordinal) == true
                && AutomationProperties.GetHelpText(runAll)?.Contains("1 licence remaining", StringComparison.Ordinal) == true,
                "both Accept actions explain the disabled state");
            Require(!termsExpander.IsExpanded, "FR-124: licence disclosure starts collapsed so text is explicitly opened");
            Require(hint.IsVisible && hint.Text == SolverSetupCopy.ReadLicenceBeforeAcceptHint, "FR-124: hint tells user to open licence text first");
            Require(!runAll.IsEnabled, "FR-124: RunAll Accept must be disabled before licence text is shown");
            Require(!primary.IsEnabled, "FR-124: Single-step Accept must be disabled before licence text is shown");
            Require(view.ViewModel.CurrentCard?.AllRequiredLicencesShown == false, "FR-124: projection agrees licence is not yet shown");

            // Guard even against programmatic click while unshown: zero consents recorded and no run starts.
            var priorRun = view.CurrentRun;
            Click(runAll);
            Pump(view.CurrentRun ?? Task.CompletedTask);
            Click(primary);
            Pump(view.CurrentRun ?? Task.CompletedTask);
            Require(ReferenceEquals(view.CurrentRun, priorRun), "no new run may start while licence text is unshown");
            Require(Consents(service, "of.install") == 0, "no consent recorded while unshown");

            // Expanding the licence reveals the verbatim text and enables BOTH Accept buttons!
            var header = termsExpander.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "ExpanderHeader");
            Require(header.Focus() && header.IsFocused, "the licence header can take keyboard focus");
            string? announced = null;
            view.Reported += report => announced = report.Text;
            termsExpander.IsExpanded = true;
            Settle(window);
            Require(header.IsFocused, "focus stays on the same licence after refresh");
            Require(AutomationProperties.GetHelpText(termsExpander)?.Contains("0 licences remaining", StringComparison.Ordinal) == true
                && announced?.Contains("ready to accept", StringComparison.OrdinalIgnoreCase) == true, "final disclosure announces readiness");
            var termsText = Need<TextBlock>(view, "TermsText");
            Require(termsText.IsEffectivelyVisible && termsText.Text == RouteCatalogue.Gpl3SummaryText,
                "verbatim GPL-3.0 text must be visibly rendered when expanded");
            Require(!hint.IsVisible, "hint clears once all required licence texts are shown");
            Require(view.ViewModel.CurrentCard?.AllRequiredLicencesShown == true, "projection agrees all required licences are shown");
            Require(runAll.IsEnabled && primary.IsEnabled, "FR-124: Accept buttons enable once licence text has been shown");

            // Switching to SU2 route (LGPL-2.1) clears prior shown state and keeps Accept disabled until LGPL-2.1 is shown.
            view.SelectRoute(RouteCatalogue.WinSu2Id);
            Settle(window);
            Require(view.ViewModel.CurrentCard?.StepId == "su2.download", $"expected su2.download, got {view.ViewModel.CurrentCard?.StepId}");
            Require(!termsExpander.IsExpanded && !runAll.IsEnabled && !primary.IsEnabled,
                "FR-124: switching to SU2 route disables Accept until LGPL-2.1 text is shown");
            Require(!Need<TextBlock>(view, "ReportReceiptText").IsVisible, "a different licence clears the old readiness receipt");
            termsExpander.IsExpanded = true;
            Settle(window);
            Require(termsText.IsEffectivelyVisible && termsText.Text == RouteCatalogue.Lgpl21SummaryText,
                "verbatim LGPL-2.1 text must be visibly rendered when expanded");
            Require(runAll.IsEnabled && primary.IsEnabled, "FR-124: SU2 Accept enables once LGPL-2.1 text is shown");

            // The catalogue displays one licence per current step. Exercise the combined disclosure with two real licence texts.
            var card = view.ViewModel.CurrentCard!;
            var lgpl = card.RequiredLicences!.Single() with { Shown = false };
            var gpl = new SolverSetupLicenceItem("GPL-3.0", "of.install", "OpenFOAM", RouteCatalogue.Gpl3SummaryText, false);
            view.RenderTermsSection(card with { RequiredLicences = [lgpl, gpl], AllRequiredLicencesShown = false });
            Settle(window);
            var extra = Need<StackPanel>(view, "AdditionalLicencesPanel").Children.OfType<Expander>().Single();
            var extraHeader = extra.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "ExpanderHeader");
            Require(AutomationProperties.GetName(extraHeader)?.Contains("2 licences remaining", StringComparison.Ordinal) == true
                && extraHeader.Focus(), "the second licence is reachable and exposes both unread texts");
            view.RenderTermsSection(card with { RequiredLicences = [gpl, lgpl with { Shown = true }], AllRequiredLicencesShown = false });
            Settle(window);
            Require(header.IsFocused && AutomationProperties.GetName(header)?.Contains(gpl.TermsId, StringComparison.Ordinal) == true,
                "after reordering, focus moves with the same licence instead of the old row");
            Require(AutomationProperties.GetHelpText(runAll)?.Contains("1 licence remaining", StringComparison.Ordinal) == true,
                "one shown licence leaves one to read");
            view.RenderTermsSection(card with { RequiredLicences = [gpl with { Shown = true }, lgpl with { Shown = true }] });
            Require(AutomationProperties.GetHelpText(runAll)?.Contains("0 licences remaining", StringComparison.Ordinal) == true,
                "both shown licences leave zero to read");
            view.RenderTermsSection(card with { RequiredLicences = [gpl with { LicenceText = "" }, lgpl with { Shown = true }], AllRequiredLicencesShown = false });
            Require(hint.IsVisible && hint.Text == SolverSetupCopy.LicenceTextUnavailableHint, "missing text has an explicit refusal");
        });
    }

    private static void CheckLicenceReadinessReachesUia()
    {
        if (!OperatingSystem.IsWindows()) return;
        string dir = NewScratchDir("slv-licence-uia");
        try
        {
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var survey = MakeWindowsSurvey(wslAvailable: true, wslVersion: 2);
            var service = new SolverSetupService(dir, new StubSurveyProbe(survey));
            service.Store.Append(SetupFactEnvelope.ForSurvey(survey));
            host.BindSolverSetup(service, RouteCatalogue.WinSu2Id);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                host.OpenSolverSetup();
                Settle(window);
                var terms = Need<Expander>(host.SolverSetup, "TermsExpander");
                var header = terms.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "ExpanderHeader");
                Require(header.Focus(), "licence header takes keyboard focus");
                var hwnd = window.TryGetPlatformHandle()!.Handle;
                var (before, reader) = UiaCurrentStateTests.ReadOutOfProcess(hwnd);
                Require(reader != Environment.ProcessId && before.Any(n => n.Name.Contains("1 licence remaining", StringComparison.Ordinal)),
                    "Windows UIA exposes the unread count before disclosure");
                var (events, subscriptions, listener) = UiaCurrentStateTests.ListenOutOfProcess(hwnd,
                    () => terms.IsExpanded = true, () => Settle(window), () =>
                    {
                        string token = "SetupLicenceBarrier" + Guid.NewGuid().ToString("N");
                        UiaNotification.Raise(window, token, UiaNotification.Processing.All, "SetupLicenceBarrier");
                        return token;
                    });
                Require(listener != Environment.ProcessId && subscriptions.All(s => s.EndsWith("0x00000000", StringComparison.Ordinal)),
                    "Windows UIA subscribed out of process");
                Require(events.Count(e => e.EventId is UiaCurrentStateTests.LiveRegionChangedEventId or UiaCurrentStateTests.NotificationEventId
                        && e.Name == SolverSetupCopy.LicenceAcceptanceReady) == 1,
                    $"the shell announces readiness once: {string.Join(" | ", events.Select(e => e.Name))}");
                Require(header.IsFocused, "the announcement preserves keyboard focus");
            }
            finally { window.Close(); }
        }
        finally { DeleteDir(dir); }
    }

    private static int Consents(SolverSetupService service, string stepId) =>
        service.Store.ReadAll().Count(f => f.Kind == SetupFactEnvelope.KindConsent && f.Consent!.StepId == stepId);

    private static void RunAllTrial(CfdWorkbench.Tests.Shared.SetupStubWorld world, Action<CfdWorkbench.Tests.Shared.SetupStubWorld, SolverSetupService, SolverSetupView, Window> body,
        string distro = SetupExecutorOptions.ScratchPrefix + "desk-runall")
    {
        string dir = NewScratchDir("slv-runall");
        try
        {
            var service = new SolverSetupService(dir, new WorldProbe(world), setupActions: world,
                executorOptions: new SetupExecutorOptions(dir, distro));
            var view = new SolverSetupView();
            var window = new Window { Content = view, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                view.BindService(service, RouteCatalogue.WinWslOpenFoamId);
                Pump(view.RunSurveyAsync());
                Settle(window);
                body(world, service, view, window);
            }
            finally { window.Close(); }
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private sealed class WorldProbe(CfdWorkbench.Tests.Shared.SetupStubWorld world) : IHostSurveyProbe
    {
        public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken = default, IProgress<SetupWait?>? watcher = null) => Task.FromResult(world.Survey());
    }

    /// <summary>Ends when the control is shown, or hidden.</summary>
    private static Task Becomes(Control control, bool visible)
    {
        var done = new TaskCompletionSource();
        control.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Visual.IsVisibleProperty && control.IsVisible == visible) done.TrySetResult(); };
        if (control.IsVisible == visible) done.TrySetResult();
        return done.Task;
    }

    private static Exception? Record(Action action)
    {
        try { action(); return null; }
        catch (Exception e) { return e; }
    }

    /// <summary>Setup actions for a check: a download that writes a stub file; every other action fails the check if called.</summary>
    private sealed class StubSetupActions(HostSurveyFact survey) : ISetupActions
    {
        public bool HoldDownload { get; set; }
        public SetupWait? Wait { get; set; }
        public TaskCompletionSource DownloadReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> Calls { get; } = [];

        public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null) => Task.FromResult(survey);

        public long? FreeBytes(string folder) => 200_000_000_000L;

        public Task<bool> FileMatchesPinAsync(string path, RoutePin pin, CancellationToken cancellationToken) => Task.FromResult(File.Exists(path));

        public async Task<AdapterStepResult> DownloadAsync(RoutePin pin, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
        {
            Calls.Add("download");
            progress?.Report(new DownloadProgress(pin.SizeBytes / 2, pin.SizeBytes, Wait));
            if (HoldDownload)
            {
                DownloadReached.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            await File.WriteAllTextAsync(destinationPath, "stub image", cancellationToken);
            return new AdapterStepResult(true, null, "ok", BytesDownloaded: pin.SizeBytes);
        }

        public Task<(AdapterStepResult Result, byte[]? Bytes)> FetchAsync(Uri url, TimeSpan limit, CancellationToken cancellationToken) => throw Never("fetch");
        public Task<AdapterStepResult> EnableWslElevatedAsync(CancellationToken cancellationToken) => throw Never("elevate");
        public Task<AdapterStepResult> ImportAsync(string distro, string folder, string imagePath, TimeSpan limit, CancellationToken cancellationToken) => throw Never("import");
        public Task<AdapterStepResult> UnregisterAsync(string distro, string registrationId, TimeSpan limit, CancellationToken cancellationToken) => throw Never("unregister");
        public Task<WslRegistration?> RegistrationAsync(string distro, CancellationToken cancellationToken) => throw Never("base path");
        public Task<ProcessRunResult> RunAsRootAsync(string distro, IReadOnlyList<string> argv, TimeSpan timeout, CancellationToken cancellationToken) => throw Never("root");
        public Task<SolverLaunchResult> IdentifyAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken) => throw Never("identify");
        public Task<SolverLaunchResult> SmokeAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken) => throw Never("smoke");

        private InvalidOperationException Never(string action)
        {
            Calls.Add(action);
            return new InvalidOperationException("the window ran a step it was not asked to run: " + action);
        }
    }

    private sealed class StubSurveyProbe(HostSurveyFact fact) : IHostSurveyProbe
    {
        public int Calls { get; private set; }

        public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken = default, IProgress<SetupWait?>? watcher = null)
        {
            Calls++;
            return Task.FromResult(fact);
        }
    }

    private static HostSurveyFact MakeWindowsSurvey(
        bool wslAvailable,
        int? wslVersion,
        bool? virtEnabled = true,
        string? maker = "Dell",
        IReadOnlyList<ExistingInstallInfo>? existingInstalls = null) =>
        new(
            FactId: "surv-" + Guid.NewGuid().ToString("N")[..8],
            AtUtc: DateTimeOffset.UtcNow,
            Os: SetupOs.Windows,
            OsName: "Windows 11 Pro",
            OsBuild: 26300,
            Arch: SetupArch.Arm64,
            FreeDiskBytes: 120L * 1_073_741_824L,
            RebootPending: false,
            VirtualizationFirmwareEnabled: virtEnabled,
            HypervisorPresent: virtEnabled,
            WslAvailable: wslAvailable,
            WslDefaultVersion: wslVersion,
            WslDistros: wslAvailable ? [new WslDistroInfo("Ubuntu-24.04", "Stopped", 2, true)] : [],
            ExistingInstalls: existingInstalls ?? [],
            DeviceMaker: maker,
            ManagedDeviceHint: false,
            ProxyDetected: false,
            DurationMs: 42);

    private static string NeedText(Control root, string name) =>
        Need<TextBlock>(root, name).Text ?? "";

    private static void Click(Button button) =>
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string NewScratchDir(string prefix)
    {
        string path = TestTemp.Combine($"{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteDir(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
    }

    private static string FindRepoFile(string relative)
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && dir is not null; i++)
        {
            string candidate = Path.Combine(dir, relative);
            if (File.Exists(candidate)) return candidate;
            dir = Path.GetDirectoryName(dir);
        }
        if (File.Exists(relative)) return Path.GetFullPath(relative);
        throw new FileNotFoundException($"Could not locate repo file '{relative}'.");
    }
}

/// <summary>
/// The Desktop harness's setup actions for the shell's own service unless CFDW_LIVE_SETUP_EXECUTOR=1 (Ruling 346, as
/// <see cref="NoRealSolverFactory"/> for solves): every action is refused before it downloads, imports, elevates or calls WSL.
/// </summary>
internal sealed class NoRealSetupActions : ISetupActions
{
    public const string Message = "A check reached this computer's setup actions: give the service stub ISetupActions before it runs a step.";
    public static bool LiveSetupAllowed => Environment.GetEnvironmentVariable("CFDW_LIVE_SETUP_EXECUTOR") == "1";

    public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null) => throw Refused();
    public long? FreeBytes(string folder) => throw Refused();
    public Task<bool> FileMatchesPinAsync(string path, RoutePin pin, CancellationToken cancellationToken) => throw Refused();
    public Task<AdapterStepResult> DownloadAsync(RoutePin pin, string destinationPath, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken) => throw Refused();
    public Task<(AdapterStepResult Result, byte[]? Bytes)> FetchAsync(Uri url, TimeSpan limit, CancellationToken cancellationToken) => throw Refused();
    public Task<AdapterStepResult> EnableWslElevatedAsync(CancellationToken cancellationToken) => throw Refused();
    public Task<AdapterStepResult> ImportAsync(string distro, string folder, string imagePath, TimeSpan limit, CancellationToken cancellationToken) => throw Refused();
    public Task<AdapterStepResult> UnregisterAsync(string distro, string registrationId, TimeSpan limit, CancellationToken cancellationToken) => throw Refused();
    public Task<WslRegistration?> RegistrationAsync(string distro, CancellationToken cancellationToken) => throw Refused();
    public Task<ProcessRunResult> RunAsRootAsync(string distro, IReadOnlyList<string> argv, TimeSpan timeout, CancellationToken cancellationToken) => throw Refused();
    public Task<SolverLaunchResult> IdentifyAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken) => throw Refused();
    public Task<SolverLaunchResult> SmokeAsync(string distro, string runKey, string? expectedBuildId, TimeSpan limit, CancellationToken cancellationToken) => throw Refused();

    private static InvalidOperationException Refused() => new(Message);
}
