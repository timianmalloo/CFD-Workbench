using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-359 end-to-end Desktop proofs:
/// 1. Closing the window, closing the project, or changing the project while paid requests run asks ONE plain-words
///    question (what runs, cost until now, what happens) with "Keep it running" as the focused safe default.
/// 2. Finished council runs (drafts, decisions, receipts, costs) save and reopen in a project without a wing
///    (both NativeSource and StructuredOnly), while unchanged old projects remain byte-for-byte identical.
/// 3. Window title ("•") and close/replace unsaved question reflect unsaved council state without a wing.
/// 4. Cancelling/stopping an active council run preserves completed Stage 1 paid results, marks dirty, and saves/reopens.
/// 5. Failing disk write reports plain words in StatusStrip, keeps window open and dirty, and loses nothing in memory.
/// 6. Two windows open on one project: second window's stale in-place Save refuses with plain-words conflict, preserves
///    both disk and memory, and Save As succeeds.
/// </summary>
public static class Fr359CouncilPersistenceAndCloseTests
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
            "Fr359_Desktop_1_PaidRequestsRunning_CloseWindowCloseProjectSwitchProject_AskOnePlainQuestion_KeepItRunningDefault",
            CheckPaidRequestsCloseAndSwitchGuard);
        DesktopChecks.Check(
            "Fr359_Desktop_2_FinishedCouncilWithoutWing_SavesAndReopens_DraftsDecisionsReceiptsCosts_NativeAndStructured",
            CheckWinglessCouncilSaveAndReopen);
        DesktopChecks.Check(
            "Fr359_Desktop_3_TitleAndCloseQuestion_KnowWinglessCouncilIsUnsaved",
            CheckTitleAndCloseQuestionWhenWinglessUnsaved);
        DesktopChecks.Check(
            "Fr359_Desktop_4_CancelWhilePaidCouncilRuns_KeepsPaidStage1DraftsAndCosts_MarksUnsavedAndSaves",
            CheckCancelKeepsPaidStage1AndPromptsSave);
        DesktopChecks.Check(
            "Fr359_Desktop_5_FailingDisk_ShowsPlainWords_LosesNothingInMemory_AndKeepsWindowOpen",
            CheckFailingDiskKeepsMemoryAndShowsPlainWords);
        DesktopChecks.Check(
            "Fr359_Desktop_6_TwoWindowsOnOneProject_ConflictRefusalLosesNothingInMemory_AndSaveAsSucceeds",
            CheckTwoWindowsOnOneProject);
        DesktopChecks.Check("Fr359_Desktop_7_CouncilWhileAFileLoads_IsAskedAbout_AndNeverWritesIntoTheOther", CheckCouncilWhileLoading);
        DesktopChecks.Check("Fr359_Desktop_8_ReplyDuringASave_StaysUnsaved", CheckReplyDuringSave);
        DesktopChecks.Check("Fr359_Desktop_9_RunThatDoesNotFit_IsSaid_AndAskedAboutAtTheClose", CheckRunThatDoesNotFit);
        DesktopChecks.Check("Fr359_Desktop_10_LiveEvaluation_CostCountsEachRequestSent", CheckEvaluationCost);
        DesktopChecks.Check("Fr359_Desktop_11_ProjectWithAWing_KeepsTheAnswersAsTheyCame", CheckProjectWithAWing);
    }

    /// <summary>Ruling 472: a project with a wing kept a summary of a council alone. It keeps the answers as they came, in the same form.</summary>
    private static void CheckProjectWithAWing()
    {
        string dir = TestTemp.NewDirectory("fr359-winged-"), path = Path.Combine(dir, "winged.cfdw");
        const string commentary = "The outer panel washes out toward the tip.";
        string draft, surface;
        var ctrl = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
        var win = new MainWindow(null, ctrl, startInStudio: true) { Width = 1280, Height = 800 };
        win.Show();
        Settle(win);
        try
        {
            StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl.Assistant);
            Pump(ctrl.OpenExampleAsync());
            StudioDesktopTests.WaitIdle(ctrl, win.StudioView);
            surface = ctrl.Inspection!.Authored.Binding.SurfaceHash!;
            Pump(win.StudioView.ExecuteCommandAsync("/wing brief Design a surf wing for an 85 kg rider, speeds 10 to 22 kn, span 980 mm, area 1020 cm2."));
            Settle(win);
            var pair = GenerateCandidatePair(win.StudioView.ActiveWingBrief!);
            draft = Encoding.UTF8.GetString(pair.PickBytes);
            win.StudioView.MultiModelRigorCouncil = new ScriptedWinglessCouncil(pair, nativeMode: true, modelAnswer: commentary, measuredCostDollars: 0.64m);
            Pump(win.StudioView.ExecuteCommandAsync("/wing council --seed 42"));
            Settle(win);
            Click(win.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
            Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
            StudioDesktopTests.WaitIdle(ctrl, win.StudioView);
            Require(ctrl.ActiveSession.CouncilRunCount == 1 && ctrl.IsDirty, "The run must be in the project and unsaved.");
            Pump(win.SaveToAsync(path));
            Require(NativeProject.FormatOf(File.ReadAllBytes(path)) == "cfdw-project-2", "A project with a wing keeps its form.");
        }
        finally
        {
            ForceClose(win);
            ctrl.Dispose();
        }
        var again = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
        var window = new MainWindow(null, again, startInStudio: true) { Width = 1280, Height = 800 };
        window.Show();
        Settle(window);
        try
        {
            Pump(window.Shell.OpenFileAsync(path));
            window.Shell.SetStudioMode(true, announce: false);
            StudioDesktopTests.WaitIdle(again, window.StudioView);
            string past = PastRunText(window);
            Require(past.Contains(commentary, StringComparison.Ordinal) && past.Contains(draft, StringComparison.Ordinal) && past.Contains("Measured cost: $0.64", StringComparison.Ordinal),
                $"The answer, the draft and the cost must come back whole:\n{past}");
            Require(window.StudioView.ActiveWingCouncil is null && again.Inspection!.Authored.Binding.SurfaceHash == surface && !again.IsDirty, "Reading a past run changes nothing.");
        }
        finally
        {
            ForceClose(window);
            again.Dispose();
            Directory.Delete(dir, true);
        }
    }

    /// <summary>A window with a compiled brief, no wing, and a council whose second stage waits. Approve starts it.</summary>
    private static (WorkbenchController Ctrl, MainWindow Win, GatedPaidCouncilEngine Council) Briefed(Func<AuthoringSession, IProjectStore>? store = null)
    {
        var ctrl = new WorkbenchController(storeFactory: store) { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
        var win = new MainWindow(null, ctrl, startInStudio: true) { Width = 1280, Height = 800 };
        win.Show();
        Settle(win);
        StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl.Assistant);
        var council = new GatedPaidCouncilEngine(ctrl.Assistant);
        win.StudioView.MultiModelRigorCouncil = council;
        Pump(win.StudioView.ExecuteCommandAsync(
            "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
        Settle(win);
        council.ConfigureCandidates(win.StudioView.ActiveWingBrief!);
        Pump(win.StudioView.ExecuteCommandAsync("/wing council --seed 42"));
        Settle(win);
        return (ctrl, win, council);
    }

    private static void Approve(MainWindow win, GatedPaidCouncilEngine council)
    {
        Click(win.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
        Pump(council.Stage2InFlight.Task);
        Settle(win);
    }

    private static void CheckCouncilWhileLoading()
    {
        string dir = TestTemp.NewDirectory("fr359-loading-"), other = Path.Combine(dir, "other.cfdw");
        using (var session = new AuthoringSession())
        {
            session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), true);
            File.WriteAllBytes(other, session.SaveImage());
        }
        // The council runs when the file is there, or it has ended by then. Both are new since the person answered.
        foreach (bool ended in new[] { false, true })
        {
            var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var (ctrl, win, council) = Briefed(active => new SlowStore(new ProjectStore(active), read.Task, Task.CompletedTask));
            try
            {
                int asked = 0;
                string id = ctrl.ActiveSession.ProjectId;
                win.ConfirmUnsavedOverride = () => Task.FromResult(asked++ == 0 ? "Discard" : "Cancel");
                var open = win.Shell.OpenFileAsync(other);
                Settle(win);
                Approve(win, council);
                if (ended)
                {
                    council.ReleaseStage2.TrySetResult(true);
                    Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
                }
                read.SetResult();
                if (!ended)
                {
                    var modal = WaitForSingleModal(win, "a council that began while the file loaded");
                    AssertPaidGuardCopy(modal, ModalTitleAndBody(modal), "$0.42", "council");
                    Click(SafeDefaultButton(modal));
                    WaitForModalClosed(win);
                }
                Pump(open);
                StudioDesktopTests.WaitIdle(ctrl, win.StudioView);
                Require(asked == (ended ? 2 : 1), $"The unsaved question came {asked} times (ended={ended}).");
                Require(ctrl.Inspection is null && ctrl.ActiveSession.ProjectId == id, $"The asking project must stay open (ended={ended}).");
                council.ReleaseStage2.TrySetResult(true);
                Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
                Settle(win);
                Require(ctrl.ActiveSession.ProjectId == id && ctrl.ActiveSession.CouncilRunCount == 1, "The reply belongs to the project that asked.");
            }
            finally
            {
                council.ReleaseStage2.TrySetResult(true);
                ForceClose(win);
                ctrl.Dispose();
            }
        }
        // A project that goes without a question takes no reply of another.
        {
            var (ctrl, win, council) = Briefed();
            try
            {
                Approve(win, council);
                var run = win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask;
                ctrl.CloseFoil();
                council.ReleaseStage2.TrySetResult(true);
                Pump(run);
                Settle(win);
                Require(ctrl.ActiveSession.CouncilRunCount == 0 && win.StudioView.ActiveWingCouncil is null, "A reply went into a project that did not ask.");
            }
            finally
            {
                ForceClose(win);
                ctrl.Dispose();
            }
        }
        Directory.Delete(dir, true);
    }

    private static void CheckReplyDuringSave()
    {
        string dir = TestTemp.NewDirectory("fr359-save-"), path = Path.Combine(dir, "mine.cfdw");
        var write = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (ctrl, win, council) = Briefed(active => new SlowStore(new ProjectStore(active), Task.CompletedTask, write.Task));
        try
        {
            Approve(win, council);
            var save = ctrl.SaveAsync(path);
            council.ReleaseStage2.TrySetResult(true);
            Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
            write.SetResult();
            Require(PumpResult(save).Code == "OK", "The save of the older image must succeed.");
            Settle(win);
            Require(ctrl.ActiveSession.CouncilRunCount == 1 && ctrl.IsDirty && (win.Title ?? "").Contains('•'),
                $"A reply that the saved image does not hold is unsaved (dirty={ctrl.IsDirty}, title '{win.Title}').");
        }
        finally
        {
            ForceClose(win);
            ctrl.Dispose();
            Directory.Delete(dir, true);
        }
    }

    private static void CheckRunThatDoesNotFit()
    {
        var (ctrl, win, council) = Briefed();
        try
        {
            Approve(win, council);
            typeof(AuthoringSession).GetField("envelopeCap", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(ctrl.ActiveSession, 1_000);
            council.ReleaseStage2.TrySetResult(true);
            Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
            Settle(win);
            Require(ctrl.CouncilRunNotKept && ctrl.ActiveSession.CouncilRunCount == 0, "The run must be refused for its size.");
            Require(CollectCardText(win.StudioView).Contains(StudioCopy.CouncilRunNotKept, StringComparison.Ordinal), "The refusal must be said in the transcript.");
            win.Close();
            var modal = WaitForSingleModal(win, "close with a run that the project does not hold");
            Require(ModalTitleAndBody(modal).Contains(StudioCopy.CouncilRunNotKeptTitle, StringComparison.Ordinal) &&
                    SafeDefaultButton(modal).Content as string == StudioCopy.CouncilRunNotKeptStay, $"Wrong question: {ModalTitleAndBody(modal)}");
            Click(SafeDefaultButton(modal));
            WaitForModalClosed(win);
            StudioDesktopTests.WaitIdle(ctrl, win.StudioView);
            Require(win.IsVisible, "The safe answer keeps the window.");
        }
        finally
        {
            council.ReleaseStage2.TrySetResult(true);
            ForceClose(win);
            ctrl.Dispose();
        }
    }

    private static void CheckEvaluationCost()
    {
        using var server = new GatedLoopbackLlmServer(answeredAtOnce: 2);
        var hub = new AssistantRuntimeHub();
        try
        {
            ConfigureEvaluatedLoopbackProvider(hub, server.EndpointUrl);
            var run = hub.StartOrJoinEvaluationAsync(liveWire: true, targetModelId: null);
            Pump(server.RequestArrived.Task);
            string text = hub.DescribePaidWork() ?? "";
            Require(text.Contains("for 3 requests sent", StringComparison.Ordinal) && text.Contains("more for those without a final cost", StringComparison.Ordinal),
                $"Two answered requests and one that is out are three: {text}");
            var cost = hub.Service.PaidWorkInProgress.Single().Cost;
            Require(cost is { Sent: 3, Measured: > 0, Open: > 0 }, $"Wrong cost: {cost}");
            Pump(hub.StopPaidWorkAsync());
            Pump(run);
            Require(hub.DescribePaidWork() is null, "A stopped evaluation costs nothing more.");
        }
        finally { hub.Dispose(); }
    }

    private sealed class SlowStore(IProjectStore inner, Task read, Task write) : IProjectStore
    {
        public async Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default)
        {
            await read;
            return await inner.ReadAsync(path, cancellation);
        }

        public async Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
        {
            await write;
            return await inner.SaveAsync(path, request, cancellation);
        }

        public void Dispose() => inner.Dispose();
    }

    private static string PastRunText(MainWindow win)
    {
        var past = win.StudioView.GetLogicalDescendants().OfType<PastCouncilRun>().Single();
        past.IsExpanded = true;
        Settle(win);
        return string.Join("\n", past.GetLogicalDescendants().OfType<TextBox>().Select(b => b.Text).Prepend(CollectCardText(past)));
    }

    // ---------------------------------------------------------------- 1. Paid requests running guard

    private static void CheckPaidRequestsCloseAndSwitchGuard()
    {
        // Part A: Paid multi-model council running in a wingless project (Stage 1 settled $0.42, Stage 2 in flight).
        var controller = new WorkbenchController
        {
            CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing)
        };
        var window = new MainWindow(null, controller, startInStudio: true) { Width = 1280, Height = 800 };
        window.Show();
        Settle(window);
        var gatedCouncil = new GatedPaidCouncilEngine(controller.Assistant);
        try
        {
            StudioWingCouncilTests.SeedThreeEvaluatedProviders(controller.Assistant);
            Require(controller.Inspection is null, "Project must start without a wing.");
            window.StudioView.MultiModelRigorCouncil = gatedCouncil;

            Pump(window.StudioView.ExecuteCommandAsync(
                "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
            Settle(window);
            gatedCouncil.ConfigureCandidates(window.StudioView.ActiveWingBrief!);

            Pump(window.StudioView.ExecuteCommandAsync("/wing council --seed 42"));
            Settle(window);
            var consentCard = window.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single();
            Click(consentCard.ApproveButton);
            Pump(gatedCouncil.Stage2InFlight.Task);
            Settle(window);
            Require(window.StudioView.IsCouncilRunning, "Council run must be in flight at Stage 2.");

            // 1a. Closing the window asks ONE plain-words question with "Keep it running" as focused default.
            window.Close();
            var modal = WaitForSingleModal(window, "close window while paid council runs");
            string modalText = ModalTitleAndBody(modal);
            AssertPaidGuardCopy(modal, modalText, expectedCostSubstring: "$0.42", expectedWhatSubstring: "council");

            var safeButton = SafeDefaultButton(modal);
            Require(string.Equals(safeButton.Content?.ToString(), "Keep it running", StringComparison.Ordinal),
                $"Safe default button must be 'Keep it running', got '{safeButton.Content}'");
            Click(safeButton);
            WaitForModalClosed(window);
            StudioDesktopTests.WaitIdle(controller, window.StudioView);
            Require(window.IsVisible && window.StudioView.IsCouncilRunning && !gatedCouncil.WasCancelled,
                "Choosing 'Keep it running' on window close must keep window open and council running.");

            // 1b. Closing the project (CloseFoilAsync) while paid requests run asks the same ONE question; Escape/Close keeps running.
            var closeProjectTask = window.Shell.CloseFoilAsync();
            var closeProjectModal = WaitForSingleModal(window, "close project while paid council runs");
            AssertPaidGuardCopy(closeProjectModal, ModalTitleAndBody(closeProjectModal), "$0.42", "council");
            closeProjectModal.Close(); // Closing the dialog chooses the safe cancel/default ("Keep it running").
            Pump(closeProjectTask);
            WaitForModalClosed(window);
            Require(window.StudioView.IsCouncilRunning && !gatedCouncil.WasCancelled,
                "Closing the modal on CloseFoilAsync must keep the council running without loss.");

            // 1c. Changing the project (OpenExampleAsync) while paid requests run asks the same ONE question; "Keep it running" aborts switch.
            var switchTask = window.Shell.OpenExampleAsync();
            var switchModal = WaitForSingleModal(window, "switch project while paid council runs");
            AssertPaidGuardCopy(switchModal, ModalTitleAndBody(switchModal), "$0.42", "council");
            Click(SafeDefaultButton(switchModal));
            Pump(switchTask);
            WaitForModalClosed(window);
            Require(controller.Inspection is null && window.StudioView.IsCouncilRunning && !gatedCouncil.WasCancelled,
                "Choosing 'Keep it running' when switching project must leave the wingless council project active.");

            // Let council complete cleanly.
            gatedCouncil.ReleaseStage2.TrySetResult(true);
            Pump(window.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
            Settle(window);
        }
        finally
        {
            gatedCouncil.ReleaseStage2.TrySetResult(true);
            ForceClose(window);
            controller.Dispose();
        }

        // Part B: Single non-council paid BYOK call over real loopback HTTP also triggers the close guard.
        using var loopback = new GatedLoopbackLlmServer();
        var singleCtrl = new WorkbenchController
        {
            CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing)
        };
        var singleWin = new MainWindow(null, singleCtrl, startInStudio: true) { Width = 1280, Height = 800 };
        singleWin.Show();
        Settle(singleWin);
        try
        {
            ConfigureEvaluatedLoopbackProvider(singleCtrl.Assistant, loopback.EndpointUrl);
            var preview = PumpResult(singleCtrl.Assistant.PreparePreviewAsync(new AssistantPreviewRequest(
                AssistantArea.Setup,
                AssistantProposalKind.ContextualQa,
                "Answer hydrofoil setup question.",
                "Explain aspect ratio tradeoffs for downwind foiling.")));
            Require(preview.Allowed && preview.Prepared is not null, $"Preview should be allowed: {preview.Message}");

            var execTask = singleCtrl.Assistant.ExecuteConsentedAsync(
                preview.Prepared!,
                preview.Prepared!.Payload.PayloadSha256,
                new AssistantValidationInput(AssistantArea.Setup, AssistantProposalKind.ContextualQa));
            Pump(loopback.RequestArrived.Task);
            Settle(singleWin);

            singleWin.Close();
            var singleModal = WaitForSingleModal(singleWin, "close window while single paid BYOK request runs");
            string singleText = ModalTitleAndBody(singleModal);
            AssertPaidGuardCopy(singleModal, singleText, expectedCostSubstring: "$", expectedWhatSubstring: "request");
            Click(SafeDefaultButton(singleModal));
            WaitForModalClosed(singleWin);
            StudioDesktopTests.WaitIdle(singleCtrl, singleWin.StudioView);
            Require(singleWin.IsVisible && !execTask.IsCompleted,
                "'Keep it running' must leave single paid BYOK request running.");

            loopback.ReleaseResponse();
            _ = PumpResult(execTask);
        }
        finally
        {
            loopback.ReleaseResponse();
            ForceClose(singleWin);
            singleCtrl.Dispose();
        }
    }

    // ---------------------------------------------------------------- 2. Wingless save & reopen (NativeSource + StructuredOnly + byte-for-byte old)

    private static void CheckWinglessCouncilSaveAndReopen()
    {
        string workDir = TestTemp.NewDirectory("fr359-wingless-save-");
        string auditPath = Path.Combine(workDir, "audit.jsonl");
        string? prevAudit = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);
        Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, auditPath);

        try
        {
            // --- 2A. NativeSource council run (designer text + FoilDSL draft + commentary + local assessment + receipts + costs) ---
            string nativePath = Path.Combine(workDir, "native-wingless.cfdw");
            const string designerPrompt = "Design a surf wing for an 85 kg rider, speeds 10 to 22 kn, span 980 mm, area 1020 cm2. Round the leading tip corner.";
            const string modelCommentary = "Root carries low-drag camber while outer panel washes out smoothly toward the rounded tip.";
            string draftSourceText;

            {
                var ctrl = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
                var win = new MainWindow(null, ctrl, startInStudio: true) { Width = 1280, Height = 800 };
                win.Show();
                Settle(win);
                try
                {
                    StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl.Assistant);
                    var sampleBrief = WingBriefCompiler.Compile(new WingBriefRequest(
                        "surf", null, 85, 10, [10.0, 16.0, 22.0], 0.45, 0.98, 0.1020));
                    var samplePair = GenerateCandidatePair(sampleBrief);
                    draftSourceText = Encoding.UTF8.GetString(samplePair.PickBytes);

                    win.StudioView.MultiModelRigorCouncil = new ScriptedWinglessCouncil(
                        samplePair,
                        nativeMode: true,
                        modelAnswer: modelCommentary,
                        measuredCostDollars: 0.64m);

                    var run = PumpResult(win.StudioView.ExecuteCommandAsync(designerPrompt));
                    Settle(win);
                    Require(run.Succeeded && win.StudioView.IsCouncilConsentPending && ctrl.Inspection is null,
                        $"Expected pending native council consent without wing, got {run}");

                    var consent = win.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single();
                    Click(consent.ApproveButton);
                    Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
                    Settle(win);

                    Require(ctrl.Inspection is null, "NativeSource council review must not auto-promote a wing.");
                    var liveCard = win.StudioView.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Single();
                    Require(liveCard.GetLogicalDescendants().OfType<TextBox>().Any(b => b.Text == modelCommentary), "The live card lost the answer.");

                    win.PickSavePathOverride = () => Task.FromResult<string?>(nativePath);
                    ExecuteNativeMenu(win, "Save");
                    WaitForCondition(win, () => File.Exists(nativePath) && !ctrl.IsDirty, "save native wingless .cfdw");
                }
                finally
                {
                    ForceClose(win);
                    ctrl.Dispose();
                }
            }

            // Reopen native-wingless.cfdw in a brand-new MainWindow and verify drafts, answers, decisions, receipts, and costs!
            {
                var ctrl2 = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
                var win2 = new MainWindow(null, ctrl2, startInStudio: true) { Width = 1280, Height = 800 };
                win2.Show();
                Settle(win2);
                try
                {
                    Pump(win2.Shell.OpenFileAsync(nativePath));
                    Settle(win2);
                    StudioDesktopTests.WaitIdle(ctrl2, win2.StudioView);

                    Require(ctrl2.Inspection is null, "Reopened wingless project must still have Inspection == null.");
                    Require(!ctrl2.IsDirty, "Reopened wingless project must start clean (IsDirty == false).");
                    Require(string.Equals(ctrl2.NativePath, nativePath, StringComparison.Ordinal), "NativePath must match reopened file.");

                    var persisted = ctrl2.ActiveSession.ReadStudioSession()
                        ?? throw new InvalidOperationException("StudioSessionRecord missing on reopen.");
                    Require((persisted.Decisions?.Count ?? 0) >= 1, "Council decision must be saved and restored.");

                    string past = PastRunText(win2);
                    Require(past.Contains("The file says: Measured cost: $0.64", StringComparison.Ordinal) && past.Contains(StudioCopy.PastRunNote, StringComparison.Ordinal),
                        $"The past run must show its cost as a word of the file:\n{past}");
                    Require(past.Contains(modelCommentary, StringComparison.Ordinal) && past.Contains(draftSourceText, StringComparison.Ordinal),
                        $"The answer and the draft must come back whole:\n{past}");
                }
                finally
                {
                    ForceClose(win2);
                    ctrl2.Dispose();
                }
            }

            // --- 2B. StructuredOnly council run without wing -> save .cfdw & .cfdw.json -> reopen -> promote candidate & re-save ---
            string structuredPath = Path.Combine(workDir, "structured-wingless.cfdw");
            string legacyStructuredPath = Path.Combine(workDir, "structured-wingless.cfdw.json");
            string expectedPickHash;

            {
                var ctrl = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
                var win = new MainWindow(null, ctrl, startInStudio: true) { Width = 1280, Height = 800 };
                win.Show();
                Settle(win);
                try
                {
                    StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl.Assistant);
                    Pump(win.StudioView.ExecuteCommandAsync(
                        "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
                    Settle(win);
                    var pair = GenerateCandidatePair(win.StudioView.ActiveWingBrief!);
                    expectedPickHash = pair.PickHash;

                    win.StudioView.MultiModelRigorCouncil = new ScriptedWinglessCouncil(
                        pair,
                        nativeMode: false,
                        modelAnswer: "",
                        measuredCostDollars: 0.58m);

                    // `/wing council` (explicit command, autoPromoteWinner: false) finishes without promoting a wing!
                    Pump(win.StudioView.ExecuteCommandAsync("/wing council --seed 42"));
                    Settle(win);
                    Click(win.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
                    Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
                    Settle(win);

                    Require(ctrl.Inspection is null, "Explicit /wing council without /wing run must leave Inspection == null.");
                    Pump(win.SaveToAsync(structuredPath));
                    Pump(win.SaveToAsync(legacyStructuredPath));
                    Require(File.Exists(structuredPath) && File.Exists(legacyStructuredPath) && !ctrl.IsDirty,
                        "Both .cfdw and .cfdw.json wingless structured council saves must succeed.");

                    string id = ctrl.ActiveSession.ProjectId, file = ctrl.NativePath!;
                    var promote = PumpResult(win.StudioView.ExecuteCommandAsync("/wing promote beta-r1"));
                    StudioDesktopTests.WaitIdle(ctrl, win.StudioView);
                    Require(promote.Succeeded && ctrl.Inspection?.Authored.Binding.SurfaceHash == expectedPickHash, $"Promoting the live pick failed: {promote}");
                    Require(ctrl.ActiveSession.ProjectId == id && ctrl.NativePath == file && ctrl.ActiveSession.CouncilRunCount == 1 && ctrl.IsDirty,
                        "The first wing must keep the project, its file and its council run.");
                }
                finally
                {
                    ForceClose(win);
                    ctrl.Dispose();
                }
            }

            foreach (string pathToOpen in new[] { structuredPath, legacyStructuredPath })
            {
                var ctrlR = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
                var winR = new MainWindow(null, ctrlR, startInStudio: true) { Width = 1280, Height = 800 };
                winR.Show();
                Settle(winR);
                try
                {
                    Pump(winR.Shell.OpenFileAsync(pathToOpen));
                    Settle(winR);
                    StudioDesktopTests.WaitIdle(ctrlR, winR.StudioView);

                    Require(ctrlR.Inspection is null && !ctrlR.IsDirty, $"Reopened {Path.GetFileName(pathToOpen)} must be wingless and clean.");
                    string past = PastRunText(winR);
                    Require(past.Contains("Measured cost: $0.58", StringComparison.Ordinal) &&
                            winR.StudioView.GetLogicalDescendants().OfType<TextBox>().Count(b => b.Name == "PastRunDraft" && FoilSource.Parse(Encoding.UTF8.GetBytes(b.Text ?? "")).IsParsed) >= 2,
                        $"The past run must show its cost and its drafts:\n{past}");
                    // What the file calls a pick is no pick here: no table, no promotion, no button that runs something.
                    Require(winR.StudioView.ActiveWingCouncil is null && winR.StudioView.ActiveWingGoalSeek is null &&
                            !winR.StudioView.GetLogicalDescendants().OfType<WingCandidatePane>().Any() &&
                            !winR.StudioView.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Any(), "A stored run must not become the council of this session.");
                    Require(!winR.StudioView.GetLogicalDescendants().OfType<PastCouncilRun>().Single().GetLogicalDescendants().OfType<Button>().Any(), "A past run has no button.");
                    var refused = PumpResult(winR.StudioView.ExecuteCommandAsync("/wing promote beta-r1"));
                    Require(!refused.Succeeded && ctrlR.Inspection is null, $"A stored pick must not be promoted: {refused}");
                }
                finally
                {
                    ForceClose(winR);
                    ctrlR.Dispose();
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAudit);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    // ---------------------------------------------------------------- 3. Title ("•") & close question know wingless project is unsaved

    private static void CheckTitleAndCloseQuestionWhenWinglessUnsaved()
    {
        string workDir = TestTemp.NewDirectory("fr359-title-close-");
        string savedPath = Path.Combine(workDir, "wingless-titled.cfdw");
        string auditPath = Path.Combine(workDir, "audit.jsonl");
        string? prevAudit = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);
        Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, auditPath);

        try
        {
            var ctrl = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var win = new MainWindow(null, ctrl, startInStudio: true) { Width = 1280, Height = 800 };
            win.Show();
            Settle(win);
            try
            {
                Require(!ctrl.IsDirty && !ctrl.HasWorkToLose && !(win.Title ?? "").Contains('•'),
                    $"Fresh empty window must not start dirty: IsDirty={ctrl.IsDirty}, Title='{win.Title}'");

                StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl.Assistant);
                Pump(win.StudioView.ExecuteCommandAsync(
                    "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
                Settle(win);
                var pair = GenerateCandidatePair(win.StudioView.ActiveWingBrief!);
                win.StudioView.MultiModelRigorCouncil = new ScriptedWinglessCouncil(pair, nativeMode: false, "", 0.51m);
                Pump(win.StudioView.ExecuteCommandAsync("/wing council --seed 42"));
                Settle(win);
                Click(win.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
                Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
                Settle(win);

                Require(ctrl.Inspection is null && ctrl.IsDirty && ctrl.HasWorkToLose,
                    $"Finished wingless council run must mark project dirty (Inspection={ctrl.Inspection}, IsDirty={ctrl.IsDirty}).");
                Require((win.Title ?? "").Contains(" • — CFD Workbench", StringComparison.Ordinal),
                    $"Window title must show unsaved bullet '•', got '{win.Title}'");
                Require(CanExecuteNativeMenu(win, "Save") && CanExecuteNativeMenu(win, "Save As…") && CanExecuteNativeMenu(win, "Close foil"),
                    "Native File > Save, Save As…, and Close foil menu items must be enabled for an unsaved wingless project.");

                // 3a. Closing window asks unsaved question; Cancel keeps window open and dirty.
                win.Close();
                var unsavedModal = WaitForSingleModal(win, "close dirty wingless window");
                string unsavedText = ModalTitleAndBody(unsavedModal);
                AssertCleanPlainWords(unsavedText, "Wingless unsaved close dialog");
                Click(FindButton(unsavedModal, "Cancel"));
                WaitForModalClosed(win);
                StudioDesktopTests.WaitIdle(ctrl, win.StudioView);
                Require(win.IsVisible && ctrl.IsDirty, "Cancel on unsaved dialog must keep wingless window open and dirty.");

                // 3b. Closing window and choosing Save writes file, clears dirty state, and closes window.
                win.PickSavePathOverride = () => Task.FromResult<string?>(savedPath);
                win.Close();
                var saveModal = WaitForSingleModal(win, "close and save dirty wingless window");
                Click(FindButton(saveModal, "Save"));
                WaitForCondition(win, () => !win.IsVisible && File.Exists(savedPath), "window closes after saving wingless project");
            }
            finally
            {
                ForceClose(win);
                ctrl.Dispose();
            }

            // 3c. Reopen saved file: clean title without "•", then new brief change adds "•" to filename title, and CloseFoilAsync asks.
            var ctrl2 = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var win2 = new MainWindow(null, ctrl2, startInStudio: true) { Width = 1280, Height = 800 };
            win2.Show();
            Settle(win2);
            try
            {
                Pump(win2.Shell.OpenFileAsync(savedPath));
                Settle(win2);
                Require(!ctrl2.IsDirty && string.Equals(win2.Title, "wingless-titled.cfdw — CFD Workbench", StringComparison.Ordinal),
                    $"Expected clean reopened title 'wingless-titled.cfdw — CFD Workbench', got '{win2.Title}'");

                Pump(win2.StudioView.ExecuteCommandAsync("/session title Updated Wingless Study"));
                Settle(win2);
                Require(ctrl2.IsDirty && string.Equals(win2.Title, "wingless-titled.cfdw • — CFD Workbench", StringComparison.Ordinal),
                    $"Expected dirty reopened title 'wingless-titled.cfdw • — CFD Workbench', got '{win2.Title}'");

                var closeProj = win2.Shell.CloseFoilAsync();
                var closeModal = WaitForSingleModal(win2, "CloseFoilAsync on dirty wingless project");
                Click(FindButton(closeModal, "Discard"));
                Pump(closeProj);
                Settle(win2);
                Require(!ctrl2.IsDirty && ctrl2.NativePath is null,
                    "Discarding on CloseFoilAsync must close the wingless project cleanly.");
            }
            finally
            {
                ForceClose(win2);
                ctrl2.Dispose();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAudit);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    // ---------------------------------------------------------------- 4. Cancel preserves Stage 1 paid drafts/costs & prompts Save

    private static void CheckCancelKeepsPaidStage1AndPromptsSave()
    {
        string workDir = TestTemp.NewDirectory("fr359-cancel-save-");
        string cancelledPath = Path.Combine(workDir, "cancelled-stage1.cfdw");
        string auditPath = Path.Combine(workDir, "audit.jsonl");
        string? prevAudit = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);
        Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, auditPath);

        try
        {
            var ctrl = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var win = new MainWindow(null, ctrl, startInStudio: true) { Width = 1280, Height = 800 };
            win.Show();
            Settle(win);
            var gatedCouncil = new GatedPaidCouncilEngine(ctrl.Assistant);
            try
            {
                StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl.Assistant);
                win.StudioView.MultiModelRigorCouncil = gatedCouncil;
                Pump(win.StudioView.ExecuteCommandAsync(
                    "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
                Settle(win);
                gatedCouncil.ConfigureCandidates(win.StudioView.ActiveWingBrief!);

                Pump(win.StudioView.ExecuteCommandAsync("/wing council --seed 42"));
                Settle(win);
                Click(win.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
                Pump(gatedCouncil.Stage2InFlight.Task);
                Settle(win);

                // User initiates window close while Stage 2 runs -> chooses to stop requests -> Stage 1 results are kept -> Unsaved dialog appears!
                win.PickSavePathOverride = () => Task.FromResult<string?>(cancelledPath);
                win.Close();
                var stopModal = WaitForSingleModal(win, "stop paid council on close");
                var stopButton = stopModal.GetVisualDescendants().OfType<Button>()
                    .Single(b => !string.Equals(b.Content?.ToString(), "Keep it running", StringComparison.Ordinal));
                var stopWatch = Stopwatch.StartNew();
                Click(stopButton);
                WaitForCondition(win, () => win.OwnedWindows.Count > 0 && !ReferenceEquals(win.OwnedWindows[0], stopModal),
                    "unsaved prompt after stopping paid council");
                StudioDesktopTests.WaitIdle(ctrl, win.StudioView);

                // Immediately after stopping (< 2 s), because Stage 1 completed results were sealed into StudioSessionRecord,
                // MayReplaceAsync must present the Unsaved dialog so nothing paid for is silently discarded!
                var unsavedModal = WaitForSingleModal(win, "unsaved prompt after stopping paid council");
                stopWatch.Stop();
                Require(stopWatch.Elapsed < TimeSpan.FromSeconds(2),
                    $"Stopping council and reaching unsaved prompt exceeded 2 s: {stopWatch.Elapsed.TotalMilliseconds:F0} ms");
                Require(ctrl.IsDirty && win.StudioView.ActiveWingCouncil is not null,
                    "Stopped council must leave completed Stage 1 report in memory and mark project dirty.");

                Click(FindButton(unsavedModal, "Save"));
                WaitForCondition(win, () => !win.IsVisible && File.Exists(cancelledPath), "save stopped council on close");
            }
            finally
            {
                gatedCouncil.ReleaseStage2.TrySetResult(true);
                ForceClose(win);
                ctrl.Dispose();
            }

            // Reopen cancelled-stage1.cfdw and verify Stage 1 results and measured cost ($0.42) are preserved!
            var ctrl2 = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var win2 = new MainWindow(null, ctrl2, startInStudio: true) { Width = 1280, Height = 800 };
            win2.Show();
            Settle(win2);
            try
            {
                Pump(win2.Shell.OpenFileAsync(cancelledPath));
                Settle(win2);
                StudioDesktopTests.WaitIdle(ctrl2, win2.StudioView);

                string past = PastRunText(win2);
                Require(past.Contains("Measured cost: $0.42", StringComparison.Ordinal) && past.Contains("β-r1", StringComparison.Ordinal),
                    $"The stopped run must come back with its draft and its cost:\n{past}");
            }
            finally
            {
                ForceClose(win2);
                ctrl2.Dispose();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAudit);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    // ---------------------------------------------------------------- 5. Failing disk: plain words, nothing lost in memory, window stays open

    private static void CheckFailingDiskKeepsMemoryAndShowsPlainWords()
    {
        string workDir = TestTemp.NewDirectory("fr359-failing-disk-");
        string targetPath = Path.Combine(workDir, "disk-fail.cfdw");
        string recoveredPath = Path.Combine(workDir, "disk-recovered.cfdw");
        string auditPath = Path.Combine(workDir, "audit.jsonl");
        string? prevAudit = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);
        Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, auditPath);

        try
        {
            FailureMode mode = FailureMode.ThrowIoException;
            var ctrl = new WorkbenchController(storeFactory: active => new FailingProjectStore(new ProjectStore(active), () => mode))
            {
                CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing)
            };
            var win = new MainWindow(null, ctrl, startInStudio: true) { Width = 1280, Height = 800 };
            win.Show();
            Settle(win);
            try
            {
                StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl.Assistant);
                Pump(win.StudioView.ExecuteCommandAsync(
                    "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
                Settle(win);
                var pair = GenerateCandidatePair(win.StudioView.ActiveWingBrief!);
                win.StudioView.MultiModelRigorCouncil = new ScriptedWinglessCouncil(pair, nativeMode: false, "", 0.58m);
                Pump(win.StudioView.ExecuteCommandAsync("/wing council --seed 42"));
                Settle(win);
                Click(win.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
                Pump(win.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
                Settle(win);

                string expectedRunId = win.StudioView.ActiveWingCouncil!.RunId;
                int expectedTurns = ctrl.ActiveSession.ReadStudioSession()!.Turns.Count;

                // 5a. Window Close -> Save when disk throws IOException: window MUST NOT close or crash, shows plain words, keeps memory!
                win.PickSavePathOverride = () => Task.FromResult<string?>(targetPath);
                win.Close();
                var modal1 = WaitForSingleModal(win, "close before IOException disk failure");
                Click(FindButton(modal1, "Save"));
                WaitForModalClosed(win);
                StudioDesktopTests.WaitIdle(ctrl, win.StudioView);

                string strip1 = CollectCardText(win.Shell.StatusStrip);
                Require(win.IsVisible && ctrl.IsDirty && (win.Title ?? "").Contains('•'),
                    $"Window must stay open and dirty after IOException on save-at-close (visible={win.IsVisible}, dirty={ctrl.IsDirty}).");
                Require(strip1.Contains("the disk couldn't be written", StringComparison.Ordinal) &&
                        strip1.Contains("your changes are kept", StringComparison.OrdinalIgnoreCase),
                    $"Expected plain-words disk failure in StatusStrip, got '{strip1}'");
                Require(win.StudioView.ActiveWingCouncil?.RunId == expectedRunId &&
                        ctrl.ActiveSession.ReadStudioSession()?.Turns.Count == expectedTurns &&
                        win.StudioView.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Any(),
                    "Nothing in memory may be lost after a thrown IOException during save.");

                // 5b. Direct File > Save when disk returns DOC-DISK-FULL: plain words, memory intact, still dirty.
                mode = FailureMode.ReturnDiskFull;
                ExecuteNativeMenu(win, "Save");
                StudioDesktopTests.WaitIdle(ctrl, win.StudioView);
                string strip2 = CollectCardText(win.Shell.StatusStrip);
                Require(ctrl.IsDirty &&
                        strip2.Contains("the disk is full", StringComparison.Ordinal) &&
                        strip2.Contains("your changes are kept", StringComparison.OrdinalIgnoreCase),
                    $"Expected plain-words disk-full refusal in StatusStrip, got '{strip2}'");
                Require(win.StudioView.ActiveWingCouncil?.RunId == expectedRunId,
                    "Council report in memory must survive DOC-DISK-FULL.");

                // 5c. The file is published and the disk fails then: nobody knows that it holds, so the work stays unsaved until it is confirmed.
                mode = FailureMode.FailAfterPublication;
                string published = Path.Combine(workDir, "disk-after.cfdw");
                win.PickSavePathOverride = () => Task.FromResult<string?>(published);
                ExecuteNativeMenu(win, "Save As…");
                WaitForCondition(win, () => ctrl.SaveUncertain, "a save with an unknown end");
                Require(ctrl.IsDirty && (win.Title ?? "").Contains('•') && ctrl.ActiveSession.CouncilRunCount == 1 && File.Exists(published),
                    "After a disk failure behind the publication the project must stay unsaved and keep its run.");
                mode = FailureMode.None;
                Require(PumpResult(ctrl.ResolveUncertainSaveAsync()) && !ctrl.IsDirty, "Confirming the same image must end the doubt.");
                Pump(win.StudioView.ExecuteCommandAsync("/session title After the disk"));
                Settle(win);

                // 5d. Disk recovers -> Save As succeeds and clears dirty state!
                mode = FailureMode.None;
                win.PickSavePathOverride = () => Task.FromResult<string?>(recoveredPath);
                ExecuteNativeMenu(win, "Save As…");
                WaitForCondition(win, () => File.Exists(recoveredPath) && !ctrl.IsDirty, "Save As after disk recovery");
            }
            finally
            {
                ForceClose(win);
                ctrl.Dispose();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAudit);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    // ---------------------------------------------------------------- 6. Two windows on one project

    private static void CheckTwoWindowsOnOneProject()
    {
        string workDir = TestTemp.NewDirectory("fr359-two-windows-");
        string sharedPath = Path.Combine(workDir, "shared-study.cfdw");
        string win2SaveAsPath = Path.Combine(workDir, "window2-study.cfdw");
        string auditPath = Path.Combine(workDir, "audit.jsonl");
        string? prevAudit = Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable);
        Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, auditPath);

        try
        {
            // Seed initial saved wingless project on disk.
            {
                var seedCtrl = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
                var seedWin = new MainWindow(null, seedCtrl, startInStudio: true) { Width = 1280, Height = 800 };
                seedWin.Show();
                Settle(seedWin);
                try
                {
                    Pump(seedWin.StudioView.ExecuteCommandAsync(
                        "/wing brief --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060"));
                    Settle(seedWin);
                    Pump(seedWin.SaveToAsync(sharedPath));
                }
                finally
                {
                    ForceClose(seedWin);
                    seedCtrl.Dispose();
                }
            }

            // Open the exact same wingless .cfdw project in two MainWindow instances simultaneously.
            var ctrl1 = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var win1 = new MainWindow(null, ctrl1, startInStudio: true) { Width = 1280, Height = 800 };
            var ctrl2 = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var win2 = new MainWindow(null, ctrl2, startInStudio: true) { Width = 1280, Height = 800 };
            win1.Show();
            win2.Show();
            Settle(win1);
            Settle(win2);
            try
            {
                Pump(win1.Shell.OpenFileAsync(sharedPath));
                Pump(win2.Shell.OpenFileAsync(sharedPath));
                Settle(win1);
                Settle(win2);
                Require(!ctrl1.IsDirty && !ctrl2.IsDirty, "Both windows must open shared-study.cfdw cleanly.");

                // Window 1 updates title/brief and saves in place -> advances shared-study.cfdw on disk.
                Pump(win1.StudioView.ExecuteCommandAsync("/session title Window 1 Saved Revision"));
                Settle(win1);
                ExecuteNativeMenu(win1, "Save");
                WaitForCondition(win1, () => !ctrl1.IsDirty, "Window 1 in-place save");
                byte[] diskBytesAfterWin1 = File.ReadAllBytes(sharedPath);

                // Window 2 runs a paid council run and tries to Save in place -> DOC-CONFLICT plain words, zero loss!
                StudioWingCouncilTests.SeedThreeEvaluatedProviders(ctrl2.Assistant);
                Pump(win2.StudioView.ExecuteCommandAsync(
                    "/wing brief --discipline surf --load-n 980 --speeds-kn 10,15,20 --depth-m 0.45 --max-span-m 1.00 --area-cm2 1000"));
                Settle(win2);
                var pair2 = GenerateCandidatePair(win2.StudioView.ActiveWingBrief!);
                win2.StudioView.MultiModelRigorCouncil = new ScriptedWinglessCouncil(pair2, nativeMode: false, "", 0.71m);
                Pump(win2.StudioView.ExecuteCommandAsync("/wing council --seed 77"));
                Settle(win2);
                Click(win2.StudioView.GetLogicalDescendants().OfType<CouncilConsentCard>().Single().ApproveButton);
                Pump(win2.StudioView.ActiveCouncilRunTask ?? Task.CompletedTask);
                Settle(win2);

                ExecuteNativeMenu(win2, "Save");
                WaitForCondition(
                    win2,
                    () => CollectCardText(win2.Shell.StatusStrip).Contains("changed since you opened it", StringComparison.Ordinal),
                    "Window 2 off-thread ProjectStore DOC-CONFLICT refusal");
                StudioDesktopTests.WaitIdle(ctrl2, win2.StudioView);

                string win2Strip = CollectCardText(win2.Shell.StatusStrip);
                Require(ctrl2.IsDirty, "Window 2 must stay dirty after conflict refusal.");
                Require(win2Strip.Contains("changed since you opened it", StringComparison.Ordinal) &&
                        win2Strip.Contains("Save As", StringComparison.Ordinal),
                    $"Window 2 must explain the two-window conflict in plain words with Save As guidance, got '{win2Strip}'");
                Require(File.ReadAllBytes(sharedPath).AsSpan().SequenceEqual(diskBytesAfterWin1),
                    "Window 2 conflict must not overwrite Window 1's saved file on disk.");
                Require(win2.StudioView.ActiveWingCouncil is not null && ctrl2.ActiveSession.CouncilRunCount == 1 &&
                        win2.StudioView.GetLogicalDescendants().OfType<CouncilConvergenceCard>().Any(),
                    "Window 2 must not lose its council run in memory on conflict.");

                // Window 2 saves via Save As -> succeeds, and reopening verifies Window 2's council run!
                win2.PickSavePathOverride = () => Task.FromResult<string?>(win2SaveAsPath);
                ExecuteNativeMenu(win2, "Save As…");
                WaitForCondition(win2, () => File.Exists(win2SaveAsPath) && !ctrl2.IsDirty, "Window 2 Save As");
            }
            finally
            {
                ForceClose(win2);
                ForceClose(win1);
                ctrl2.Dispose();
                ctrl1.Dispose();
            }

            // Reopen window2-study.cfdw in a 3rd window to verify Save As persisted Window 2's full council run.
            var ctrl3 = new WorkbenchController { CfdSubstrateFactory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing) };
            var win3 = new MainWindow(null, ctrl3, startInStudio: true) { Width = 1280, Height = 800 };
            win3.Show();
            Settle(win3);
            try
            {
                Pump(win3.Shell.OpenFileAsync(win2SaveAsPath));
                Settle(win3);
                StudioDesktopTests.WaitIdle(ctrl3, win3.StudioView);
                string past = PastRunText(win3);
                Require(past.Contains("Measured cost: $0.71", StringComparison.Ordinal), $"The file of window 2 lost its run:\n{past}");
            }
            finally
            {
                ForceClose(win3);
                ctrl3.Dispose();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable, prevAudit);
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    // ---------------------------------------------------------------- Helpers & deterministic fakes

    private enum FailureMode { None, ThrowIoException, ReturnDiskFull, FailAfterPublication }

    private sealed class FailingProjectStore(IProjectStore inner, Func<FailureMode> mode) : IProjectStore
    {
        public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default) =>
            inner.ReadAsync(path, cancellation);

        public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default) =>
            mode() switch
            {
                FailureMode.ThrowIoException => Task.FromException<SaveResult>(new IOException("Simulated disk write failure.")),
                FailureMode.ReturnDiskFull => Task.FromResult(new SaveResult("DOC-DISK-FULL", null, false, false)),
                FailureMode.FailAfterPublication => Published(path, request, cancellation),
                _ => inner.SaveAsync(path, request, cancellation)
            };

        private async Task<SaveResult> Published(string path, SaveRequest request, CancellationToken cancellation) =>
            await inner.SaveAsync(path, request, cancellation) with { Code = "DOC-SAVE-UNCERTAIN", DurabilityConfirmed = false };

        public Task<ClearResult> ClearUnfinishedSaveAsync(string path, CancellationToken cancellation = default) =>
            inner.ClearUnfinishedSaveAsync(path, cancellation);

        public void Dispose() => inner.Dispose();
    }

    private readonly record struct CandidatePair(
        byte[] PickBytes, string PickHash, string PickBlake3,
        byte[] RunnerBytes, string RunnerHash, string RunnerBlake3);

    private static CandidatePair GenerateCandidatePair(WingDesignBrief brief)
    {
        var strat = new OfflineWingStrategist(new CatalogEnvelopeEvaluator())
            .Strategize(brief, candidateCount: 2, stationCount: 3, seed: 42);
        var c0 = strat.Candidates[0];
        var c1 = strat.Candidates[1];
        return new CandidatePair(
            WingReportModels.DecodeChunks(c0.FoilDslBase64Chunks), c0.SurfaceHash, c0.SourceBlake3,
            WingReportModels.DecodeChunks(c1.FoilDslBase64Chunks), c1.SurfaceHash, c1.SourceBlake3);
    }

    private sealed class ScriptedWinglessCouncil(
        CandidatePair pair,
        bool nativeMode,
        string modelAnswer,
        decimal measuredCostDollars) : IMultiModelRigorCouncil
    {
        public Task<CouncilBatchConsent> PreviewAsync(
            WingDesignBrief brief,
            IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator,
            int seed,
            CouncilMode mode,
            CancellationToken ct)
        {
            string canonical = JsonSerializer.Serialize(new
            {
                sessionContext = new { discipline = brief.Discipline, loadN = brief.LoadN },
                userPrompt = brief.RawUserPrompt ?? ""
            });
            var packet = new CouncilContextPacket(canonical, Identity.Blake3(Encoding.UTF8.GetBytes(canonical)), brief.BriefBlake3, seed);
            var versions = nativeMode
                ? new Dictionary<string, string> { ["open"] = "council-source-open/1", ["converge"] = "council-source-converge/1" }
                : new Dictionary<string, string> { ["open"] = "1.0", ["collaborate"] = "1.0", ["disconfirm"] = "1.0", ["converge"] = "1.0", ["rulebook"] = "1.0" };
            return Task.FromResult(new CouncilBatchConsent("fr359-consent", packet, seats, coordinator, versions, mode, Accepted: false));
        }

        public Task<WingCouncilReport> RunAsync(
            CouncilBatchConsent accepted,
            IProgress<CouncilProgressUpdate>? progress = null,
            CancellationToken ct = default)
        {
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

            progress?.Report(new CouncilProgressUpdate("open", "Proposing designs", ["Anthropic done", "Google Gemini done"]));
            progress?.Report(new CouncilProgressUpdate("converge", "Deciding", ["Google Gemini done"]));

            if (nativeMode)
            {
                string sourceText = Encoding.UTF8.GetString(pair.PickBytes);
                var nativeFacts = new List<CouncilFact>
                {
                    Fact("att-1", "attempt", "open", new { seat = seatSnaps[0].SeatId, costDollars = measuredCostDollars / 2m }),
                    Fact("att-2", "attempt", "converge", new { seat = seatSnaps[^1].SeatId, costDollars = measuredCostDollars - (measuredCostDollars / 2m) })
                };
                foreach (string stage in new[] { "open", "collaborate", "disconfirm" })
                {
                    for (int s = 0; s < seatSnaps.Length; s++)
                    {
                        bool firstDraft = stage == "open" && s == 0;
                        nativeFacts.Add(Fact($"ans-{stage}-{s}", "model-answer", stage, new
                        {
                            seat = seatSnaps[s].SeatId,
                            answer = firstDraft ? modelAnswer : $"Reviewed rounded tip draft at {stage}.",
                            foilDsl = firstDraft ? sourceText : "",
                            sourceBlake3 = firstDraft ? pair.PickBlake3 : (string?)null,
                            withheld = false
                        }));
                    }
                }
                string closerId = seatSnaps.First(s => s.Coordinator).SeatId;
                nativeFacts.Add(Fact("ans-converge", "model-answer", "converge", new
                {
                    seat = closerId,
                    answer = "Closing review confirms the rounded leading corner draft.",
                    foilDsl = "",
                    sourceBlake3 = (string?)null,
                    withheld = false
                }));
                nativeFacts.Add(Fact("term", "terminal", "converge", new { outcome = "SourceComplete", stage = "converge" }));

                return Task.FromResult(new WingCouncilReport(
                    "fr359-native-run",
                    accepted.ConsentId,
                    accepted.Packet.PacketBlake3,
                    accepted.Packet.BriefBlake3,
                    accepted.Packet.Seed,
                    new Dictionary<string, string> { ["template.open"] = "council-source-open/1" },
                    seatSnaps,
                    [],
                    nativeFacts));
            }

            var pickChunks = WingReportModels.ChunkBytes(pair.PickBytes);
            var runnerChunks = WingReportModels.ChunkBytes(pair.RunnerBytes);
            var candidates = new[]
            {
                new CouncilCandidateLedgerRow("β-r1", [seatSnaps[0].SeatId], pickChunks, pair.PickBlake3, pair.PickHash, ParentId: "β", Slug: "beta-r1", Generation: 2),
                new CouncilCandidateLedgerRow("γ", [seatSnaps[^1].SeatId], runnerChunks, pair.RunnerBlake3, pair.RunnerHash, Slug: "gamma", Generation: 1),
                new CouncilCandidateLedgerRow("α", [seatSnaps[0].SeatId], runnerChunks, pair.RunnerBlake3, pair.RunnerHash, Slug: "alpha", Generation: 1)
            };
            var structuredFacts = new[]
            {
                Fact("att-1", "attempt", "open", new { seat = seatSnaps[0].SeatId, costDollars = measuredCostDollars / 2m }),
                Fact("att-2", "attempt", "converge", new { seat = seatSnaps[^1].SeatId, costDollars = measuredCostDollars - (measuredCostDollars / 2m) }),
                Fact("f-m1", "candidate-metrics", "open", new { candidateId = "β-r1", title = "Bell gull glide", weightedDragN = 31.6, weightedDragNcrit2N = 31.1, weightedDragNcrit4N = 32.3, effectiveDragWithTrimN = 31.6, criticalCavitationSpeedKn = 24.0, minAnalysisConfidence = 0.91, feasible = true }),
                Fact("f-m2", "candidate-metrics", "open", new { candidateId = "γ", title = "Elliptic mild anhedral", weightedDragN = 32.8, weightedDragNcrit2N = 32.3, weightedDragNcrit4N = 33.5, effectiveDragWithTrimN = 32.8, criticalCavitationSpeedKn = 23.4, minAnalysisConfidence = 0.89, feasible = true }),
                Fact("f-m3", "candidate-metrics", "open", new { candidateId = "α", title = "High-aspect straight taper", weightedDragN = 34.1, weightedDragNcrit2N = 33.6, weightedDragNcrit4N = 34.9, effectiveDragWithTrimN = 34.1, criticalCavitationSpeedKn = 21.1, minAnalysisConfidence = 0.82, feasible = false }),
                Fact("f-v1", "finding", "disconfirm", new { reviewerSeatId = seatSnaps[0].SeatId, candidateId = "α", severity = "HardVeto", computeReceiptCitation = "α/T2/top-speed/tip", rationale = "Tip lift below zero at 19.5 kn.", standing = true }),
                Fact("f-d1", "disposition", "converge", new { candidate = "β-r1", disposition = "pick", reason = "Lowest effective drag." }),
                Fact("f-d2", "disposition", "converge", new { candidate = "γ", disposition = "runner-up", reason = "Second on drag." }),
                Fact("f-d3", "disposition", "converge", new { candidate = "α", disposition = "ruled-out", reason = "Standing blocking issue on tip lift." }),
                Fact("f-term", "terminal", "converge", new { outcome = "converged", stageReached = 4, pickCandidateId = "β-r1", runnerUpCandidateId = "γ" })
            };
            return Task.FromResult(new WingCouncilReport(
                "fr359-struct-run",
                accepted.ConsentId,
                accepted.Packet.PacketBlake3,
                accepted.Packet.BriefBlake3,
                accepted.Packet.Seed,
                accepted.TemplateVersions,
                seatSnaps,
                candidates,
                structuredFacts));
        }
    }

    private sealed class GatedPaidCouncilEngine(AssistantRuntimeHub hub) : IMultiModelRigorCouncil
    {
        private CandidatePair pair;
        public TaskCompletionSource<bool> Stage2InFlight { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> ReleaseStage2 { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool WasCancelled { get; private set; }

        public void ConfigureCandidates(WingDesignBrief brief) => pair = GenerateCandidatePair(brief);

        public Task<CouncilBatchConsent> PreviewAsync(
            WingDesignBrief brief,
            IReadOnlyList<CouncilSeatSpec> seats,
            AssistantProviderKind coordinator,
            int seed,
            CouncilMode mode,
            CancellationToken ct)
        {
            string canonical = $"{{\"discipline\":\"{brief.Discipline}\",\"seed\":{seed}}}";
            var packet = new CouncilContextPacket(canonical, Identity.Blake3(Encoding.UTF8.GetBytes(canonical)), brief.BriefBlake3, seed);
            var versions = new Dictionary<string, string> { ["open"] = "1.0", ["collaborate"] = "1.0", ["disconfirm"] = "1.0", ["converge"] = "1.0" };
            return Task.FromResult(new CouncilBatchConsent("fr359-gated-consent", packet, seats, coordinator, versions, mode, Accepted: false));
        }

        public async Task<WingCouncilReport> RunAsync(
            CouncilBatchConsent accepted,
            IProgress<CouncilProgressUpdate>? progress = null,
            CancellationToken ct = default)
        {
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

            // Two requests of this run are settled ($0.22 + $0.20 = $0.42). Another window pays $5.00 into the shared ledger at the same time.
            await hub.SettingsStore.AppendAuditEntryAsync(new AssistantAuditEntry(
                Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, AssistantArea.Setup, AssistantProposalKind.WingStrategy,
                accepted.Seats[0].ProviderKind, accepted.Seats[0].EndpointOrigin, accepted.Seats[0].ModelId.Value,
                new string('a', 64), 256, "consented", "shown", 5000, 4500, 900, null)
            { ReservedDollars = 6m, SettledDollars = 5m }, CancellationToken.None);
            var work = hub.Service.PaidWorkInProgress.Single();
            work.Sent(0.80m);
            work.Sent(0.80m);
            work.Settled(0.80m, 0.22m, false);
            work.Settled(0.80m, 0.20m, false);

            progress?.Report(new CouncilProgressUpdate("open", "Stage 1 designs completed", ["Anthropic done", "OpenAI-compatible done", "Google Gemini done"]));
            progress?.Report(new CouncilProgressUpdate("collaborate", "Combining designs", ["Anthropic running", "Google Gemini running"]));
            Stage2InFlight.TrySetResult(true);

            var cancelTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var reg = ct.Register(() =>
            {
                WasCancelled = true;
                cancelTcs.TrySetResult(true);
            });

            var completed = await Task.WhenAny(ReleaseStage2.Task, cancelTcs.Task).ConfigureAwait(false);
            var pickChunks = WingReportModels.ChunkBytes(pair.PickBytes);
            var stage1Candidate = new CouncilCandidateLedgerRow("β-r1", [seatSnaps[0].SeatId], pickChunks, pair.PickBlake3, pair.PickHash, Slug: "beta-r1", Generation: 1);

            if (completed == cancelTcs.Task || ct.IsCancellationRequested)
            {
                WasCancelled = true;
                var cancelFacts = new[]
                {
                    Fact("att-1", "attempt", "open", new { seat = seatSnaps[0].SeatId, costDollars = 0.22m }),
                    Fact("att-2", "attempt", "open", new { seat = seatSnaps[1].SeatId, costDollars = 0.20m }),
                    Fact("f-m1", "candidate-metrics", "open", new { candidateId = "β-r1", title = "Bell gull glide", weightedDragN = 31.6, criticalCavitationSpeedKn = 24.0, feasible = false }),
                    Fact("f-term", "terminal", "collaborate", new { outcome = "cancelled", stageReached = 2 })
                };
                return new WingCouncilReport("fr359-cancelled-run", accepted.ConsentId, accepted.Packet.PacketBlake3,
                    accepted.Packet.BriefBlake3, accepted.Packet.Seed, accepted.TemplateVersions, seatSnaps, [stage1Candidate], cancelFacts);
            }

            var doneFacts = new[]
            {
                Fact("att-1", "attempt", "open", new { seat = seatSnaps[0].SeatId, costDollars = 0.22m }),
                Fact("att-2", "attempt", "open", new { seat = seatSnaps[1].SeatId, costDollars = 0.20m }),
                Fact("f-m1", "candidate-metrics", "open", new { candidateId = "β-r1", title = "Bell gull glide", weightedDragN = 31.6, criticalCavitationSpeedKn = 24.0, minAnalysisConfidence = 0.91, feasible = true }),
                Fact("f-d1", "disposition", "converge", new { candidate = "β-r1", disposition = "pick", reason = "Lowest drag." }),
                Fact("f-term", "terminal", "converge", new { outcome = "converged", stageReached = 4, pickCandidateId = "β-r1" })
            };
            return new WingCouncilReport("fr359-finished-run", accepted.ConsentId, accepted.Packet.PacketBlake3,
                accepted.Packet.BriefBlake3, accepted.Packet.Seed, accepted.TemplateVersions, seatSnaps, [stage1Candidate], doneFacts);
        }
    }

    private sealed class GatedLoopbackLlmServer : IDisposable
    {
        private readonly TcpListener listener;
        private readonly CancellationTokenSource cts = new();
        private readonly Task acceptLoop;
        private readonly TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> RequestArrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string EndpointUrl { get; }

        public GatedLoopbackLlmServer(int answeredAtOnce = 0)
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            EndpointUrl = $"http://127.0.0.1:{port}/v1/messages";
            acceptLoop = Task.Run(async () =>
            {
                for (int i = 0; i < answeredAtOnce; i++) await ServeOnceAsync(gated: false);
                await ServeOnceAsync(gated: true);
            });
        }

        public void ReleaseResponse() => release.TrySetResult(true);

        private async Task ServeOnceAsync(bool gated)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(cts.Token).ConfigureAwait(false);
                using var stream = client.GetStream();
                // The whole request is read: a close with unread bytes resets the connection, and the reply is lost.
                var buf = new byte[1 << 20];
                int got = 0;
                while (true)
                {
                    got += await stream.ReadAsync(buf.AsMemory(got), cts.Token).ConfigureAwait(false);
                    string head = Encoding.ASCII.GetString(buf, 0, got);
                    int body0 = head.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (body0 >= 0 && Regex.Match(head[..body0], @"(?i)content-length: (\d+)") is { Success: true } length &&
                        got >= body0 + 4 + int.Parse(length.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)) break;
                }
                if (gated)
                {
                    RequestArrived.TrySetResult(true);
                    await release.Task.WaitAsync(cts.Token).ConfigureAwait(false);
                }

                string contentJson = AssistantResponseContracts.For(AssistantProposalKind.ContextualQa).Single.Example;
                string body = JsonSerializer.Serialize(new
                {
                    id = "msg_fr359",
                    type = "message",
                    role = "assistant",
                    content = new[] { new { type = "text", text = contentJson } },
                    stop_reason = "end_turn",
                    usage = new { input_tokens = 1200, output_tokens = 400 }
                });
                byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                string header = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
                byte[] headerBytes = Encoding.ASCII.GetBytes(header);
                await stream.WriteAsync(headerBytes, cts.Token).ConfigureAwait(false);
                await stream.WriteAsync(bodyBytes, cts.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        public void Dispose()
        {
            release.TrySetResult(true);
            cts.Cancel();
            try { listener.Stop(); } catch { }
            try { acceptLoop.Wait(TimeSpan.FromSeconds(1)); } catch { }
            cts.Dispose();
        }
    }

    private static void ConfigureEvaluatedLoopbackProvider(AssistantRuntimeHub hub, string endpointUrl)
    {
        hub.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-fr359-loopback-key-11111111");
        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Select(def => def.Reserved
                ? new AssistantEvalItemResult(def.ItemId, def.Title, 0, 0, 0.0, def.Threshold, true, false)
                : new AssistantEvalItemResult(def.ItemId, def.Title, def.Cases.Count, def.Cases.Count, 1.0, def.Threshold, false, true))
            .ToArray();
        var model = FrontierModelId.DefaultFor(AssistantProviderKind.Anthropic);
        var profile = new ProviderProfile(AssistantProviderKind.Anthropic, true, endpointUrl, model);
        var receipt = AssistantEvalSuite.BuildReceipt(
            AssistantProviderKind.Anthropic, endpointUrl, model, DateTimeOffset.UtcNow, items, AssistantEvalMode.Live);
        var settings = new AssistantSettings(
            AssistantSettings.FormatId,
            AssistantSettings.CurrentVersion,
            [profile],
            AssistantProviderKind.Anthropic,
            [],
            null,
            [receipt]);
        var saved = PumpResult(hub.SaveSettingsAsync(settings));
        Require(saved.Succeeded, $"ConfigureEvaluatedLoopbackProvider failed: {saved.Message}");
    }

    private static void AssertPaidGuardCopy(Window modal, string modalText, string expectedCostSubstring, string expectedWhatSubstring)
    {
        AssertCleanPlainWords(modalText, "Paid-requests running close dialog");
        Require(modalText.Contains(expectedWhatSubstring, StringComparison.OrdinalIgnoreCase),
            $"Paid-requests dialog must state what is running ('{expectedWhatSubstring}'):\n{modalText}");
        Require(modalText.Contains(expectedCostSubstring, StringComparison.Ordinal),
            $"Paid-requests dialog must state cost until now ('{expectedCostSubstring}'):\n{modalText}");
        Require(modalText.Contains("billed", StringComparison.OrdinalIgnoreCase) &&
                modalText.Contains("stays in this project", StringComparison.Ordinal),
            $"Paid-requests dialog must explain what happens if stopped vs kept running:\n{modalText}");
        var buttons = modal.GetVisualDescendants().OfType<Button>().ToArray();
        Require(buttons.Length == 2, $"Expected 2 choices on paid-requests question, found {buttons.Length}");
    }

    private static void AssertCleanPlainWords(string text, string context)
    {
        Require(!Lab01Banned.IsMatch(text), $"{context}: LAB-01 banned superlative in '{text}'");
        Require(!Fr020InternalId.IsMatch(text.Replace("UTF-8", "").Replace("SHA-256", "")),
            $"{context}: FR-020 internal error code in '{text}'");
    }

    private static Button SafeDefaultButton(Window modal) =>
        modal.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.IsDefault && b.IsCancel)
        ?? throw new InvalidOperationException($"Modal '{modal.Title}' has no single IsDefault && IsCancel safe button.");

    private static Button FindButton(Window modal, string content) =>
        modal.GetVisualDescendants().OfType<Button>()
            .SingleOrDefault(b => string.Equals(b.Content?.ToString(), content, StringComparison.Ordinal))
        ?? throw new InvalidOperationException($"Modal '{modal.Title}' has no button '{content}'.");

    private static Window WaitForSingleModal(MainWindow owner, string label)
    {
        WaitForCondition(owner, () => !owner.IsVisible || owner.OwnedWindows.Count > 0, $"modal open ({label})");
        Require(owner.IsVisible && owner.OwnedWindows.Count > 0, $"Window closed or proceeded silently without asking ({label}).");
        Require(owner.OwnedWindows.Count == 1, $"Expected exactly 1 modal question for {label}, found {owner.OwnedWindows.Count}.");
        var modal = owner.OwnedWindows[0];
        Settle(modal);
        return modal;
    }

    private static void WaitForModalClosed(MainWindow owner) =>
        WaitForCondition(owner, () => owner.OwnedWindows.Count == 0, "modal closed");

    private static string ModalTitleAndBody(Window modal) =>
        (modal.Title ?? "") + "\n" + CollectCardText(modal);

    private static string CollectCardText(Control root) =>
        string.Join("\n", root.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")
            .Concat(root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? ""))
            .Concat(root.GetLogicalDescendants().OfType<Button>().Select(b => b.Content?.ToString() ?? ""))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct());

    private static NativeMenuItem FindFileMenuItem(MainWindow window, string header)
    {
        var root = NativeMenu.GetMenu(window) ?? throw new InvalidOperationException("MainWindow has no NativeMenu.");
        foreach (var top in root.Items.OfType<NativeMenuItem>())
        {
            if (top.Menu is null) continue;
            foreach (var sub in top.Menu.Items.OfType<NativeMenuItem>())
                if (string.Equals(sub.Header, header, StringComparison.Ordinal))
                    return sub;
        }
        throw new InvalidOperationException($"NativeMenu item '{header}' not found.");
    }

    private static bool CanExecuteNativeMenu(MainWindow window, string header) =>
        FindFileMenuItem(window, header).Command?.CanExecute(null) == true;

    private static void ExecuteNativeMenu(MainWindow window, string header)
    {
        var item = FindFileMenuItem(window, header);
        Require(item.Command?.CanExecute(null) == true, $"NativeMenu '{header}' is disabled.");
        item.Command!.Execute(null);
        WaitForCondition(window, () => true, $"menu '{header}' dispatch");
    }

    private static CouncilFact Fact(string id, string kind, string stage, object payload) =>
        new(id, kind, stage, JsonSerializer.SerializeToElement(payload));

    private static void Click(Button button) =>
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Pump(Task task) =>
        DesktopChecks.PumpToCompletion(task, "FR-359 async step", TimeSpan.FromSeconds(20));

    private static T PumpResult<T>(Task<T> task)
    {
        Pump(task);
        return task.GetAwaiter().GetResult();
    }

    private static void WaitForCondition(Window window, Func<bool> predicate, string label)
    {
        var sw = Stopwatch.StartNew();
        while (!predicate())
        {
            if (sw.Elapsed > TimeSpan.FromSeconds(10))
                throw new TimeoutException($"Timed out waiting for {label}.");
            var frame = new DispatcherFrame();
            DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(15));
            Dispatcher.UIThread.PushFrame(frame);
            window.UpdateLayout();
        }
        Settle(window);
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static void ForceClose(MainWindow window)
    {
        foreach (var child in window.OwnedWindows.ToArray())
        {
            try { child.Close(); } catch { }
        }
        typeof(MainWindow).GetField("closeApproved", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(window, true);
        try { window.Close(); } catch { }
        Dispatcher.UIThread.RunJobs();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
