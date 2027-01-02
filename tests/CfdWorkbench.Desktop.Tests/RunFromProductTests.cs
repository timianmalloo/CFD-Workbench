using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-009 (track R, Ruling 310 D7): the Run area runs the 2D-section valid case (Ruling 317) through a substrate the
/// <see cref="ICfdRunSubstrateFactory"/> builds, with no test hook on the product path. A stub factory covers both branches;
/// the live check launches the real Run button against the qualified distro (CFDW_LIVE_WSL_SMOKE=1, FR-056). Registered from
/// <c>--wave10-ui</c>; select with <c>CFD_TEST_ONLY=RunFromProduct_</c> or <c>CFD_TEST_ONLY=RunArea_</c>.
/// </summary>
public static class RunFromProductTests
{
    public static void Run()
    {
        DesktopChecks.Check("RunFromProduct_Refused_SaysWhyAndWhatToDo_NoRunRecorded", CheckRefused);
        DesktopChecks.Check("RunArea_SpeedTooFastForTheWater_WingRefusedBeforeTheFactory_SectionGoesOn", CheckSpeedTooFastForTheWater);
        DesktopChecks.Check("RunArea_RunsRootWithAQuote_RefusedByNameInTheBanner_NothingStaged", CheckRunsRootWithAQuote);
        DesktopChecks.Check("RunFromProduct_Qualified_FactoryBuildsSubstrate_SealedSectionRecord", CheckQualified);
        DesktopChecks.Check("RunArea_RetentionNote_StatedWhenTheRunTrimmed_NotRepeated", CheckRetentionNote);
        DesktopChecks.Check("RunFromProduct_WingChoice_StagesTheStructuredWing_RecordHasNoSection", CheckWingChoice);
        DesktopChecks.Check("RunArea_SquaredTip_TheButtonNamesIt_AndOnlyThatStartsTheSolve", CheckSquaredTip);
        DesktopChecks.Check("RunFromProduct_Running_ProgressLineShows_ThenGoes", CheckProgressLine);
        DesktopChecks.Check("RunFromProduct_LeavingTheFoil_AsksFirst_StopEndsAndRecordsTheRun", CheckLeaveWhileRunning);
        DesktopChecks.Check("RunFromProduct_CloseWindow_StopThenDiscard_Closes_SecondCloseAsksNothing", CheckCloseWhileRunning);
        DesktopChecks.Check("RunFromProduct_AcceptIdsWhileRunning_AsksFirst", CheckAcceptIdsWhileRunning);
        DesktopChecks.Check("Controller_StopCfdRuns_TwoRuns_BothCancelledAtOnce", CheckStopTwoRuns);
        DesktopChecks.Check("RunLog_StartUp_NamesTheRunThatWasCutOff_AlsoWithNoProjectOpen", CheckStartUpNamesInterruptedRun);
        DesktopChecks.Check("RunLog_OpenedProject_SaysFinishedAbsent_OnlyForItsOwnDesign", CheckOpenSaysFinishedAbsent);
        DesktopChecks.Check("Controller_RunRecordedBesideASavedDraft_IsUnsaved", CheckRecordBesideSavedDraft);
        DesktopChecks.Check("Controller_AnalysisRunBesideASavedDraft_IsUnsaved", CheckAnalysisRecordBesideSavedDraft);
        DesktopChecks.Check("RunArea_Retry_OfACaseThatChanged_Refused_NoRunRecorded", CheckRetryChanged);
        DesktopChecks.Check("RunArea_MeshCard_DeterminantIsNotALimit_ListNamesTheCase", CheckMeshCardAndList);
        DesktopChecks.Check("RunArea_SectionRun_ShowsLensLabel_ClCdDeviationFromReference", CheckSectionLabels);
        DesktopChecks.Check("RunFromProduct_Timing_SeparatesRouteEstimateWallCpuAndAdvice", CheckResourcesLine);
        DesktopChecks.Check("GuidedCfdCheck_Refused_ShowsRunRefusal_NoRunRecorded", CheckGuidedRefused);
        DesktopChecks.Check("GuidedCfdCheck_Qualified_RunAreaFactoryBuilderPipeline_SealedSectionRecord", CheckGuidedQualified);
        DesktopChecks.Check("GuidedCfdCheck_RetentionNote_StatedWhenTheStartTrimmed_NotRepeated", CheckGuidedRetentionNote);
        DesktopChecks.Check("GuidedCfdCheck_Result_LensLabelConvergedState_ReferenceOnlyWhenCompared", CheckGuidedResult);
        DesktopChecks.Check("GuidedCfdCheck_Su2StateAcrossRunAndGuide", CheckSu2State);
        DesktopChecks.Check("GuidedCfdCheck_Running_CancelFocused_CancelEndsIdle", CheckGuidedCancel);
        DesktopChecks.Check("GuidedCfdCheck_FactoryThrows_ShowsFailed_StepIdle", CheckGuidedFailed);
        DesktopChecks.Check("GuidedCfdCheck_FocusMovedAway_KeptOnFinish", CheckGuidedFocusKept);
        DesktopChecks.Check("GuidedCfdCheck_OtherRevisionOpened_ResultWithdrawnAsStale", CheckGuidedStale);
        ProjectWaterTests.RunCfdRun();
        if (!string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_SMOKE"), "1", StringComparison.Ordinal) || !OperatingSystem.IsWindows())
        {
            if (DesktopChecks.FirstPartOrWhole)   // --wave10-ui runs in parts: each SKIP is printed once across them
            {
                Console.WriteLine("SKIP RunFromProduct_LiveWsl_RunButton_SectionCaseConverges live-wsl-only (set CFDW_LIVE_WSL_SMOKE=1)");
                Console.WriteLine("SKIP GuidedCfdCheck_LiveWsl_SidebarStep_SectionCaseConverges live-wsl-only (set CFDW_LIVE_WSL_SMOKE=1)");
            }
        }
        else
        {
            DesktopChecks.Check("RunFromProduct_LiveWsl_RunButton_SectionCaseConverges", CheckLive);
            DesktopChecks.Check("GuidedCfdCheck_LiveWsl_SidebarStep_SectionCaseConverges", CheckGuidedLive);
        }
        if (!string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_WING"), "1", StringComparison.Ordinal) || !OperatingSystem.IsWindows())
        {
            if (DesktopChecks.FirstPartOrWhole) Console.WriteLine("SKIP RunFromProduct_LiveWing_CancelThenConverge live-wsl-only, hours (set CFDW_LIVE_WSL_WING=1)");
        }
        else
            DesktopChecks.Check("RunFromProduct_LiveWing_CancelThenConverge", CheckLiveWing);
    }

    /// <summary>The CAD area with the guided sidebar open on its Guide tab, the Run area bound first (FR-038's CFD step, track R2).</summary>
    private static (WorkbenchController Controller, ShellHost Host, Window Window, RunWorkspaceView View, GuidedAssistantSidebar Sidebar) OpenGuided()
    {
        var (controller, host, window, view) = Open();
        controller.EnterCad();
        host.ModelView.ToggleGuidedSidebar();
        Settle(window);
        var sidebar = host.ModelView.GuidedSidebar;
        Need<TabControl>(sidebar, "GuidedTabs").SelectedItem = Need<TabItem>(sidebar, "GuideTab");
        Settle(window);
        return (controller, host, window, view, sidebar);
    }

    /// <summary>The words the CFD step never uses for a 2D-section result (Ruling 317; CFD lens).</summary>
    private static void RequireHonestWords(string text)
    {
        foreach (string banned in new[] { "validated", "verified", "mesh-converged", "Validated", "Verified" })
            Require(!text.Contains(banned, StringComparison.Ordinal), $"the CFD step says '{banned}': '{text}'");
        Require(!text.Replace("Not the wing.", "", StringComparison.Ordinal).Contains("wing", StringComparison.OrdinalIgnoreCase),
            $"the CFD step names the wing: '{text}'");
    }

    private static string CfdCheckTexts(GuidedAssistantSidebar sidebar) => string.Join(" | ",
        new[] { "CfdCheckStatusText", "CfdCheckCaseLabelText", "CfdCheckConvergedText", "CfdCheckMeshGateText", "CfdCheckClText", "CfdCheckCdText" }.Select(name => Text(sidebar, name)));

    private static void CheckGuidedRefused()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            var factory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
            view.SubstrateFactory = factory;
            Require(ReferenceEquals(controller.CfdSubstrateFactory, factory), "the Run area and the guided step share the workbench's one factory");
            sidebar.Refresh();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            int guidedBefore = controller.AssistantComponent.RecentGuidedActions.Count;
            var button = Need<Button>(sidebar, "CfdCheckButton");
            Require(button.Content as string == GuidedCopy.CfdCheckButton, $"button: '{button.Content}'");
            Require(button.IsEnabled, "Run a CFD check sends no model request, so it is offered without a key");

            Click(button);
            Pump(sidebar.PendingCfdCheck ?? Task.CompletedTask);
            Settle(window);

            Require(Text(sidebar, "CfdCheckStatusText") == RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing),
                $"refusal: '{Text(sidebar, "CfdCheckStatusText")}'");
            Require(factory.CreateCalls == 1, $"the step asks the Run area's factory once (asked {factory.CreateCalls})");
            Require(controller.ReadCfdLedger().Runs.Count == before, "a refused CFD check records no run");
            Require(!Need<TextBlock>(sidebar, "CfdCheckCaseLabelText").IsVisible, "no result lines on a refusal");
            Require(button.IsEnabled, "the step stays offered after a refusal");
            var actions = controller.AssistantComponent.RecentGuidedActions;
            Require(actions.Count == guidedBefore + 1 && actions[^1] is { ActionKind: "cfd-check", Outcome: "refused", ErrorCode: "DistroMissing" },
                $"the step records one cfd-check action and no model call (last: {(actions.Count > 0 ? actions[^1] : null)})");
            RequireHonestWords(CfdCheckTexts(sidebar));
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>
    /// Ruling 333 D6 / Ruling 338: the guided CFD check states what its start trimmed, as the Run area and Studio do; the next check
    /// that trimmed nothing does not repeat the last one's line.
    /// </summary>
    private static void CheckGuidedRetentionNote()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            const string freed = "Freed 3.1 GB by removing the mesh and flow fields of 4 earlier runs. Their records, logs and results stay. Run folders now hold 18.2 GB (limit 20 GB).";
            void CheckOnce(string? note)
            {
                view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate()) { RetentionNote = note };
                sidebar.Refresh();
                Settle(window);
                Click(Need<Button>(sidebar, "CfdCheckButton"));
                Pump(sidebar.PendingCfdCheck ?? Task.CompletedTask);
                Settle(window);
            }
            CheckOnce(freed);
            var shown = Need<TextBlock>(sidebar, "CfdCheckRetentionText");
            Require(shown.IsVisible && shown.Text == freed, $"the trim is stated in the guided step: '{shown.Text}' (visible {shown.IsVisible})");
            CheckOnce(null);
            Require(!shown.IsVisible, $"a check that trimmed nothing does not repeat the last trim: '{shown.Text}'");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckGuidedQualified()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            var substrate = new StagingStubSubstrate();
            var factory = new StubSubstrateFactory(substrate);
            view.SubstrateFactory = factory;
            sidebar.Refresh();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            var button = Need<Button>(sidebar, "CfdCheckButton");
            button.Focus();   // a pointer press focuses the button it presses

            Click(button);
            Pump(sidebar.PendingCfdCheck ?? Task.CompletedTask);
            Settle(window);

            Require(factory.CreateCalls == 1, $"the step builds its substrate through the Run area's factory once (asked {factory.CreateCalls})");
            Require(substrate.StagedBinary.Contains(SectionCase.DatPath, StringComparer.Ordinal),
                "the step stages the 2D-section case: constant/section.dat must be staged");
            var runs = controller.ReadCfdLedger().Runs;
            Require(runs.Count == before + 1, $"one sealed run record (expected {before + 1}, got {runs.Count})");
            var record = runs[^1].Run;
            Require(CfdRunRecords.VerifyRun(record), "the run record must be sealed");
            Require(record.Section is { Station: "Root" }, $"the record is the root 2D-section case (section: {record.Section?.Station ?? "none"})");
            Require(record.BackendPin == CfdCaseModels.OpenFoamPin, "the record pins the qualified OpenFOAM build");
            Require(record.Op == controller.AnalysisOperatingPoint, "the step runs at the Analysis conditions, as Run does");

            string status = Text(sidebar, "CfdCheckStatusText");
            Require(status == GuidedCopy.CfdCheckFinished(record.RunKey[..12], CfdRunStateMachine.DisplayString(record.CurrentState, record.Events[^1].Reason)),
                $"finished line: '{status}'");
            Require(Text(sidebar, "CfdCheckCaseLabelText") == RunCopy.SectionCaseLabel("Root"), $"lens label: '{Text(sidebar, "CfdCheckCaseLabelText")}'");
            Require(!Need<TextBlock>(sidebar, "CfdCheckConvergedText").IsVisible, "a failed run shows no converged label");
            Require(!Need<TextBlock>(sidebar, "CfdCheckCdText").IsVisible, "a failed run shows no reference line");
            Require(button.IsEnabled && !Need<Button>(sidebar, "CfdCheckCancelButton").IsVisible, "the step is idle again");
            Require(ReferenceEquals(window.FocusManager?.GetFocusedElement(), Need<TextBlock>(sidebar, "CfdCheckStatusText")),
                "the result is announced by focus on its status line");
            RequireHonestWords(CfdCheckTexts(sidebar));

            // The result is the Run area's record: the same label on both surfaces.
            view.RefreshFromController();
            view.SelectRun(record.RunId);
            Settle(window);
            Require(Text(view, "CaseLabelText") == Text(sidebar, "CfdCheckCaseLabelText"), "the Run area and the sidebar label the run alike");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckSu2State()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
            var model = CfdCaseModels.Wing(controller.ActiveSession, CfdBackendKind.Su2, OperatingPoints.Custom(7, 3, 0.5), water);
            var reference = CfdSectionReferences.ExampleRootXfoil;
            var legacy = CfdWorkbench.Tests.Shared.CfdRunFakes.LegacyCompleted(model, reference.Cl, reference.Cd);
            var section = CfdRunRecords.Seal(legacy with
            {
                Section = new CfdSectionSummary("root", 0, 0.12, 0.012, 0, reference.DatBlake3, reference.Recipe)
            });
            controller.RecordCfdRun(section);
            view.RefreshFromController();
            view.SelectRun(section.RunId);
            sidebar.ShowCfdCheck(new GuidedCfdCheck(null, section));
            Settle(window);
            string readout = Text(view, "ReferenceClText");
            bool noComparison = readout == CfdRunStateMachine.Su2ResultLimits && Text(sidebar, "CfdCheckClText") == readout &&
                !Need<TextBlock>(view, "ReferenceCdText").IsVisible;
            bool unprovenMesh = Text(view, "MeshGateStatusText") == "Mesh not proven" &&
                Text(sidebar, "CfdCheckMeshGateText").Contains("Mesh not proven", StringComparison.Ordinal);
            string guided = Text(sidebar, "CfdCheckStatusText");

            var run = CfdWorkbench.Tests.Shared.CfdRunFakes.LegacyCompleted(model);
            var events = CfdRunStateMachine.AppendEvent(run.Events.SkipLast(1).ToArray(),
                CfdRunState.CompletedResidualNotMet, DateTimeOffset.UtcNow, reason: CfdRunStateMachine.Su2ResultLimits);
            var current = CfdRunRecords.Seal(run with { Events = events, ResidualSummary = run.ResidualSummary! with { CriterionMet = false },
                // The run has a class, too: both are said, each once.
                FoilClass = FoilClassRule.Of(controller.ActiveSession.Snapshot().Source), CellLean = new(new(5, 900), new(5, 90)),
                MeshChoice = new(WingShapeDeviation.StructuredMesher, CfdMeshChoice.ByPerson, false, 1.4e-6) });
            controller.RecordCfdRun(current);
            view.RefreshFromController();
            view.SelectRun(current.RunId);
            Settle(window);
            string badge = Text(view, "TerminalStatusBadgeText");
            static int Count(string text, string part) => text.Split(part).Length - 1;
            string shown = Text(view, "SelectedRunStateText") + " | " + Text(view, "ClassNotesText") + " | " + Text(view, "ConvergedLabelText");
            string ended = CfdWorkbench.Desktop.Studio.StudioCopy.SolveEnded("7 m/s", new CfdPipelineOutcome(current, [], null));
            foreach (string text in new[] { shown, ended })
                Require(Count(text, CfdRunStateMachine.Su2ResultLimits) == 1 && Count(text, MeshCardCopy.NotProvenClause) == 1, $"an SU2 run with a class says both once: '{text}'");
            Require(guided.Contains(CfdRunStateMachine.Su2ResultLimits, StringComparison.Ordinal) &&
                Text(view, "SelectedRunStateText").Contains(CfdRunStateMachine.Su2ResultLimits, StringComparison.Ordinal) &&
                badge == "Convergence not judged", $"guided '{guided}', badge '{badge}'");
            Require(noComparison, $"SU2 section '{readout}'");
            Require(unprovenMesh, "SU2 mesh reported as passed");
        }
        finally { window.Close(); controller.Dispose(); }
    }

    private static void CheckGuidedResult()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            var reference = CfdSectionReferences.ExampleRootXfoil;
            var record = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 260_912);
            controller.RecordCfdRun(record);
            sidebar.ShowCfdCheck(new GuidedCfdCheck(null, record));
            view.RefreshFromController();
            view.SelectRun(record.RunId);
            Settle(window);
            Require(Text(sidebar, "CfdCheckCaseLabelText") == "2D section case - root station, one cell deep, one mesh. Not the wing.",
                $"lens label: '{Text(sidebar, "CfdCheckCaseLabelText")}'");
            string converged = Text(sidebar, "CfdCheckConvergedText");
            Require(converged.StartsWith("Converged: residuals <= ", StringComparison.Ordinal) && converged == Text(view, "ConvergedLabelText"),
                $"converged label: '{converged}' (Run area '{Text(view, "ConvergedLabelText")}')");
            Require(Text(sidebar, "CfdCheckClText") == Text(view, "ReferenceClText") &&
                    Text(sidebar, "CfdCheckClText").StartsWith("Cl 0.32081 · reference 0.3211 (XFOIL 6.99", StringComparison.Ordinal),
                $"Cl line: '{Text(sidebar, "CfdCheckClText")}'");
            Require(Text(sidebar, "CfdCheckCdText") == Text(view, "ReferenceCdText") && Need<TextBlock>(sidebar, "CfdCheckCdText").IsVisible,
                $"Cd line: '{Text(sidebar, "CfdCheckCdText")}'");
            RequireHonestWords(CfdCheckTexts(sidebar));

            // CFD lens C1: not converged, so no deviation and no converged label.
            var notMet = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 1000, converged: false);
            sidebar.ShowCfdCheck(new GuidedCfdCheck(null, notMet));
            Settle(window);
            Require(Text(sidebar, "CfdCheckClText") == RunCopy.NotComparedWithReference, $"not-compared line: '{Text(sidebar, "CfdCheckClText")}'");
            Require(!Need<TextBlock>(sidebar, "CfdCheckCdText").IsVisible, "no Cd deviation line on a run that did not converge");
            Require(!Need<TextBlock>(sidebar, "CfdCheckConvergedText").IsVisible, "no converged label on a run that did not converge");
            RequireHonestWords(CfdCheckTexts(sidebar));

            // CFD lens C2: another section has no reference, so no deviation.
            var other = SectionRecord(controller, new string('9', 64), cl: 0.3, cd: 0.012, wallMs: 1000);
            sidebar.ShowCfdCheck(new GuidedCfdCheck(null, other));
            Settle(window);
            Require(Text(sidebar, "CfdCheckClText") == RunCopy.NoSectionReference, $"no-reference line: '{Text(sidebar, "CfdCheckClText")}'");
            Require(!Need<TextBlock>(sidebar, "CfdCheckCdText").IsVisible, "no Cd deviation line without a reference");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckGuidedCancel()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            var substrate = new GatedStagingSubstrate();
            view.SubstrateFactory = new StubSubstrateFactory(substrate);
            sidebar.Refresh();
            Settle(window);
            var button = Need<Button>(sidebar, "CfdCheckButton");
            button.Focus();
            Click(button);
            Pump(substrate.Entered.Task);
            Settle(window);
            var cancel = Need<Button>(sidebar, "CfdCheckCancelButton");
            Require(Text(sidebar, "CfdCheckStatusText") == GuidedCopy.CfdCheckRunning, $"running line: '{Text(sidebar, "CfdCheckStatusText")}'");
            Require(cancel.IsVisible && !button.IsEnabled, "while it runs, Cancel shows and the step is not offered again");
            Require(ReferenceEquals(window.FocusManager?.GetFocusedElement(), cancel), "the running state is announced by focus on Cancel");
            Require(Avalonia.Automation.AutomationProperties.GetName(cancel) == GuidedCopy.CfdCheckCancelName, "Cancel names what it cancels");

            Click(cancel);
            Pump(sidebar.PendingCfdCheck ?? Task.CompletedTask);
            Settle(window);
            string status = Text(sidebar, "CfdCheckStatusText");
            Console.WriteLine("INFO guided-cfd-cancel status: " + status);
            Require(status == GuidedCopy.CfdCheckCancelled || status.EndsWith(": Cancelled", StringComparison.Ordinal), $"cancelled line: '{status}'");
            Require(button.IsEnabled && !cancel.IsVisible, "after Cancel the step is idle again");
            Require(ReferenceEquals(window.FocusManager?.GetFocusedElement(), Need<TextBlock>(sidebar, "CfdCheckStatusText")),
                "the cancelled state is announced by focus on its status line");
            RequireHonestWords(CfdCheckTexts(sidebar));
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckGuidedFailed()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            view.SubstrateFactory = new ThrowingSubstrateFactory();
            sidebar.Refresh();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            var button = Need<Button>(sidebar, "CfdCheckButton");
            button.Focus();
            Click(button);
            Pump(sidebar.PendingCfdCheck ?? Task.CompletedTask);
            Settle(window);
            Require(Text(sidebar, "CfdCheckStatusText") == GuidedCopy.CfdCheckFailed(ThrowingSubstrateFactory.Message),
                $"failed line: '{Text(sidebar, "CfdCheckStatusText")}'");
            Require(!Need<TextBlock>(sidebar, "CfdCheckCaseLabelText").IsVisible, "no result lines on a failure");
            Require(button.IsEnabled && !Need<Button>(sidebar, "CfdCheckCancelButton").IsVisible, "after a failure the step is idle again");
            Require(controller.ReadCfdLedger().Runs.Count == before, "a check that failed before the pipeline records no run");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    // ux-accessibility F2: a check that ends while the user works elsewhere does not take their focus.
    private static void CheckGuidedFocusKept()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            var substrate = new GatedStagingSubstrate();
            view.SubstrateFactory = new StubSubstrateFactory(substrate);
            sidebar.Refresh();
            Settle(window);
            Click(Need<Button>(sidebar, "CfdCheckButton"));
            Pump(substrate.Entered.Task);
            Settle(window);
            var elsewhere = Need<CheckBox>(sidebar, "TooltipsToggle");
            elsewhere.Focus();
            Settle(window);
            substrate.Release.SetResult();
            Pump(sidebar.PendingCfdCheck ?? Task.CompletedTask);
            Settle(window);
            Require(Text(sidebar, "CfdCheckStatusText").StartsWith("CFD check ", StringComparison.Ordinal), $"finished line: '{Text(sidebar, "CfdCheckStatusText")}'");
            Require(ReferenceEquals(window.FocusManager?.GetFocusedElement(), elsewhere), "the finished check took focus from where the user was");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    // CFD lens M3, ux-accessibility F4: a result is of the revision it ran on; another revision withdraws it and says so.
    private static void CheckGuidedStale()
    {
        var (controller, _, window, _, sidebar) = OpenGuided();
        try
        {
            var record = SectionRecord(controller, CfdSectionReferences.ExampleRootXfoil.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 1000);
            controller.RecordCfdRun(record);
            sidebar.ShowCfdCheck(new GuidedCfdCheck(null, record));
            sidebar.Refresh();
            Settle(window);
            Require(Need<TextBlock>(sidebar, "CfdCheckClText").IsVisible, "the result shows on its own revision");
            Require(Text(sidebar, "CfdCheckMeshGateText") == RunCopy.MeshGateHeading + ": Passed (wall-resolved)",
                $"mesh gate line: '{Text(sidebar, "CfdCheckMeshGateText")}'");

            Pump(controller.OpenFoilAsync(GuidedDesktopStoryTests.SharpTip(), "Guided sharp tip"));
            sidebar.Refresh();
            Settle(window);
            Require(Text(sidebar, "CfdCheckStatusText") == GuidedCopy.CfdCheckStale, $"stale line: '{Text(sidebar, "CfdCheckStatusText")}'");
            foreach (string name in new[] { "CfdCheckCaseLabelText", "CfdCheckConvergedText", "CfdCheckMeshGateText", "CfdCheckClText", "CfdCheckCdText" })
                Require(!Need<TextBlock>(sidebar, name).IsVisible, $"{name} still shows another revision's result");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>
    /// The live guided step: the production factory, the sidebar's real button, the root 2D-section case at 7 m/s and 3 degrees in
    /// sea water at 15 C (the receipt case). Prints the run's values and the sidebar's lines.
    /// </summary>
    private static void CheckGuidedLive()
    {
        var (controller, _, window, view, sidebar) = OpenGuided();
        try
        {
            Require(controller.CfdSubstrateFactory is LocalCfdRunSubstrateFactory, "the product default factory must be the production factory");
            if (Environment.GetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT") is { Length: > 0 } runsRoot)
                view.SubstrateFactory = new LocalCfdRunSubstrateFactory(runsRoot: runsRoot);
            controller.SetAnalysisConditions(OperatingPoints.Custom(7.0, 3.0, 0.5),
                WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
            sidebar.Refresh();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            Click(Need<Button>(sidebar, "CfdCheckButton"));
            Settle(window);
            Console.WriteLine("LIVE-GUIDED running-line: " + Text(sidebar, "CfdCheckStatusText"));
            DesktopChecks.PumpToCompletion(sidebar.PendingCfdCheck ?? Task.CompletedTask, "the guided CFD check", TimeSpan.FromMinutes(40));
            Settle(window);
            var runs = controller.ReadCfdLedger().Runs;
            Require(runs.Count == before + 1, "the live guided step recorded no run");
            var run = runs[^1].Run;
            var r = run.ResidualSummary;
            var comparison = CfdSectionReferences.Compare(run);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"LIVE-GUIDED runId={run.RunId} runKey={run.RunKey} state={run.CurrentState} lastCode={run.Events[^1].Code} gate={run.MeshGate?.Passed} cells={run.Resources.Cells} wallMs={run.Resources.WallMs:0} clWindow={r?.ClWindowMean:0.######} cdWindow={r?.CdWindowMean:0.########} maxResidualRatio={r?.MaxInitialResidualRatio:0.###e+00} ranToLimit={r?.RanToIterationLimit} sealed={CfdRunRecords.VerifyRun(run)} clDev={comparison?.ClDeviation:+0.0000;-0.0000} cdDev={comparison?.CdDeviation:+0.0000;-0.0000}"));
            Console.WriteLine("LIVE-GUIDED status: " + Text(sidebar, "CfdCheckStatusText"));
            Console.WriteLine("LIVE-GUIDED case-label: " + Text(sidebar, "CfdCheckCaseLabelText"));
            Console.WriteLine("LIVE-GUIDED converged: " + Text(sidebar, "CfdCheckConvergedText"));
            Console.WriteLine("LIVE-GUIDED cl-line: " + Text(sidebar, "CfdCheckClText"));
            Console.WriteLine("LIVE-GUIDED cd-line: " + Text(sidebar, "CfdCheckCdText"));
            Console.WriteLine("LIVE-GUIDED gate-failures: " + string.Join("; ", run.MeshGate?.Failures.Select(f => f.Message) ?? []));
            Require(run.CurrentState == CfdRunState.Completed, $"the live run must complete (state {run.CurrentState}, {run.Events[^1].Code}: {run.Events[^1].Reason})");
            Require(run.MeshGate is { Passed: true }, "the live run must pass R1-R5");
            Require(r is { CriterionMet: true, RanToIterationLimit: false }, "the live run must converge before its iteration limit");
            Require(CfdRunRecords.VerifyRun(run), "the live record must be sealed");
            Require(Text(sidebar, "CfdCheckCaseLabelText") == RunCopy.SectionCaseLabel("Root"), "the lens label must show");
            Require(comparison is { ClInBand: true, CdInBand: true }, "Cl and Cd must sit inside the band fixed before the run");
            RequireHonestWords(CfdCheckTexts(sidebar));
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static (WorkbenchController Controller, ShellHost Host, Window Window, RunWorkspaceView View) Open()
    {
        var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        window.Show();
        Settle(window);
        Pump(controller.OpenExampleAsync());
        controller.EnterRun();
        Settle(window);
        return (controller, host, window, host.ModelView.RunView);
    }

    /// <summary>Ruling 372 (WarmWaterBase): the 3D wing at WarmWaterBase corners (25 kn 24.5 C fresh +10°/-4° and 25 kn 25 C salt +3°)
    /// reaches the factory; 25 kn 25 C fresh is refused before the factory with COPY-1554 in knots and m/s; angles outside [-4°, +10°] are
    /// refused with COPY-1555; the 2D section at the same conditions has its own mesh and goes on to the factory.</summary>
    private static void CheckSpeedTooFastForTheWater()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var factory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
            view.SubstrateFactory = factory;
            // The conditions band rewrites its boxes when the units change and hands them back, so the units go first.
            void Conditions(Units units, double knots, double alphaDeg, WaterRecord water)
            {
                controller.AnalysisUnits = units;
                Settle(window);
                controller.SetAnalysisConditions(OperatingPoints.Custom(knots * DisciplinePresets.KnotsToMps, alphaDeg, 0.45), water);
                Settle(window);
            }
            var fresh25 = WaterTable.At(25, 0.0);
            Conditions(Units.Imperial, 25, 3, fresh25);
            view.RefreshFromController();
            Need<ComboBox>(view, "CaseKindBox").SelectedIndex = 1;
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;

            Click(Need<Button>(view, "RunButton"));   // settle-only: a run control; the refusal is set before the handler's first await
            Settle(window);
            string expected = RunSetupRefusals.SpeedRefusal(25 * DisciplinePresets.KnotsToMps, fresh25, SpeedUnit.Knots, 3.0)!;
            Require(Need<Border>(view, "RunRefusalBanner").IsVisible && Text(view, "RunRefusalText") == expected && expected.Contains("24.74 knots", StringComparison.Ordinal),
                $"the wing is refused by name in knots (COPY-1554): '{Text(view, "RunRefusalText")}'");
            Require(factory.CreateCalls == 0 && controller.ReadCfdLedger().Runs.Count == before, "nothing asked of the factory, no run recorded");

            // Wave 6 RiderDefault Metric keeps universal knots; ScientificLegacy Metric switches refusal to m/s.
            Conditions(Units.Metric, 25, 3, fresh25);
            Click(Need<Button>(view, "RunButton"));
            WaitIdle(controller, window);
            Require(Text(view, "RunRefusalText").Contains("24.74 knots", StringComparison.Ordinal),
                $"in RiderDefault Metric (universal kn), knots (COPY-1554): '{Text(view, "RunRefusalText")}'");
            Require(factory.CreateCalls == 0, "still nothing asked of the factory");

            controller.UnitPreferences = UnitPreferences.ScientificLegacy(Units.Metric);
            Settle(window);
            controller.SetAnalysisConditions(OperatingPoints.Custom(25 * DisciplinePresets.KnotsToMps, 3, 0.45), fresh25);
            Settle(window);
            Click(Need<Button>(view, "RunButton"));
            WaitIdle(controller, window);
            Require(Text(view, "RunRefusalText").Contains("12.72 m/s", StringComparison.Ordinal), $"in ScientificLegacy Metric units, m/s (COPY-1554): '{Text(view, "RunRefusalText")}'");
            Require(factory.CreateCalls == 0, "still nothing asked of the factory");
            controller.UnitPreferences = UnitPreferences.RiderDefault(Units.Metric);
            Settle(window);

            // Angles outside [-4°, +10°] are refused before staging with COPY-1555.
            foreach (double badAlpha in new[] { -5.0, 11.0 })
            {
                Conditions(Units.Imperial, 15, badAlpha, WaterTable.At(20, OperatingPoints.SaltSalinityGPerKg));
                Click(Need<Button>(view, "RunButton"));
                WaitIdle(controller, window);
                Require(Need<Border>(view, "RunRefusalBanner").IsVisible && Text(view, "RunRefusalText").Contains("-4° to 10°", StringComparison.Ordinal),
                    $"angle {badAlpha}° refused with COPY-1555: '{Text(view, "RunRefusalText")}'");
                Require(factory.CreateCalls == 0, $"angle {badAlpha}° asks nothing of the factory");
            }

            // WarmWaterBase corners (25 kn 24.5 C fresh +10°/-4° and 25 kn 25 C salt +3°) pass RunSetupRefusals and reach the factory.
            int expectedCalls = 0;
            foreach (var (water, alpha) in new[] { (WaterTable.At(24.5, 0.0), 10.0), (WaterTable.At(24.5, 0.0), -4.0), (WaterTable.At(25, OperatingPoints.SaltSalinityGPerKg), 3.0) })
            {
                Conditions(Units.Imperial, 25, alpha, water);
                Click(Need<Button>(view, "RunButton"));
                WaitIdle(controller, window);
                expectedCalls++;
                Require(factory.CreateCalls == expectedCalls && Text(view, "RunRefusalText") == RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing),
                    $"WarmWaterBase corner ({water.TemperatureC} C, {alpha}°) reaches factory: '{Text(view, "RunRefusalText")}'");
            }

            // 2D section at 25 kn 25 C fresh still goes on to the factory.
            Conditions(Units.Metric, 25, 3, fresh25);
            Need<ComboBox>(view, "CaseKindBox").SelectedIndex = 0;
            Settle(window);
            Click(Need<Button>(view, "RunButton"));   // settle-only: a run control; the factory's refusal is set before the handler's first await
            Settle(window);
            Require(factory.CreateCalls == expectedCalls + 1 && Text(view, "RunRefusalText") == RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing),
                $"the 2D section goes on to the factory: '{Text(view, "RunRefusalText")}'");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>Ruling 344: the product factory under a runs root OpenFOAM cannot name refuses in the Run area's banner, by the character and the
    /// folder, and nothing is trimmed, staged or recorded.</summary>
    private static void CheckRunsRootWithAQuote()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (controller, _, window, view) = Open();
        string root = TestTemp.NewDirectory("run-area-quote-");
        try
        {
            var store = new CfdWorkbench.Analysis.SolverSetup.SetupFactStore(Path.Combine(root, "setup"));
            store.Append(CfdWorkbench.Core.SolverSetup.SetupFactEnvelope.ForSurvey(StudioSolveTests.QualifiedSurvey()));
            string runs = Path.Combine(root, "O'Brien", "cfd-runs");
            view.SubstrateFactory = new LocalCfdRunSubstrateFactory(store, runs, StudioSolveTests.NoSuchDistro);
            view.RefreshFromController();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            StatusReport? report = null;
            view.StatusReported += r => report = r;

            Click(Need<Button>(view, "RunButton"));   // settle-only: a run control; the refusal is set before the handler's first await
            Settle(window);
            string expected = RunSetupRefusals.RunsFolderRefusal(runs, RunsFolderChoice.ProductRoot)!;
            Require(Need<Border>(view, "RunRefusalBanner").IsVisible && Text(view, "RunRefusalText") == expected, $"refused by name: '{Text(view, "RunRefusalText")}'");
            Require(report is { Kind: ReportKind.Warning } && report.Text == expected, $"status report: '{report?.Text}'");
            Require(controller.ReadCfdLedger().Runs.Count == before && !Directory.Exists(runs) && Need<Button>(view, "RunButton").IsEnabled,
                "nothing recorded or staged, and Run stays enabled");
        }
        finally
        {
            window.Close();
            controller.Dispose();
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CheckRefused()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var factory = new StubSubstrateFactory(CfdSubstrateRefusal.DistroMissing);
            view.SubstrateFactory = factory;
            view.RefreshFromController();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            StatusReport? report = null;
            view.StatusReported += r => report = r;

            Click(Need<Button>(view, "RunButton"));   // settle-only: a run control, outside the direct-command surfaces (entrypoints.py)
            Settle(window);

            var refusal = Need<Border>(view, "RunRefusalBanner");
            Require(refusal.IsVisible, "the refusal banner must show in the Run area, not only in the status strip");
            Require(Text(view, "RunRefusalText") == RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing),
                $"refusal text: '{Text(view, "RunRefusalText")}'");
            Require(report is { Kind: ReportKind.Warning } && report.Text == RunCopy.Refusal(CfdSubstrateRefusal.DistroMissing),
                $"status report: '{report?.Text}'");
            Require(Text(view, "SolverReadinessText") == RunCopy.SolverNotReadyBadge, $"badge: '{Text(view, "SolverReadinessText")}'");
            Require(controller.ReadCfdLedger().Runs.Count == before, "a refused Run must record no run");
            Require(Need<Button>(view, "RunButton").IsEnabled, "Run stays enabled after a refusal");
            Require(factory.CreateCalls == 1, $"Run asks the factory once per click (asked {factory.CreateCalls})");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>
    /// Ruling 333 D6 / Ruling 338: a Run whose start trimmed earlier runs states it in the Run area, as Studio's stream does; the next Run
    /// that trimmed nothing does not repeat the last one's line.
    /// </summary>
    private static void CheckRetentionNote()
    {
        var (controller, _, window, view) = Open();
        try
        {
            const string freed = "Freed 3.1 GB by removing the mesh and flow fields of 4 earlier runs. Their records, logs and results stay. Run folders now hold 18.2 GB (limit 20 GB).";
            void RunOnce(string? note)
            {
                var substrate = new StagingStubSubstrate();
                view.SubstrateFactory = new StubSubstrateFactory(substrate) { RetentionNote = note };
                view.RefreshFromController();
                Settle(window);
                var runButton = Need<Button>(view, "RunButton");
                Click(runButton);   // settle-only: waits in a bounded loop on the run's end; the assertions re-read the note
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (DateTime.UtcNow < deadline && (!substrate.MeshCalled || !runButton.IsEnabled))
                {
                    Settle(window);
                    Thread.Sleep(10);
                }
                Settle(window);
            }
            RunOnce(freed);
            var shown = Need<TextBlock>(view, "RetentionNoteText");
            Require(shown.IsVisible && shown.Text == freed, $"the trim is stated in the Run area: '{shown.Text}' (visible {shown.IsVisible})");
            RunOnce(null);
            Require(!shown.IsVisible, $"a run that trimmed nothing does not repeat the last trim: '{shown.Text}'");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckQualified()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var substrate = new StagingStubSubstrate();
            var factory = new StubSubstrateFactory(substrate);
            view.SubstrateFactory = factory;
            view.RefreshFromController();
            Settle(window);
            Require(Text(view, "SolverReadinessText") == RunCopy.SolverFoundBadge, $"badge: '{Text(view, "SolverReadinessText")}'");
            int before = controller.ReadCfdLedger().Runs.Count;
            var runButton = Need<Button>(view, "RunButton");

            Click(runButton);   // settle-only: waits in a bounded loop on the result; the assertion re-reads it
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline && (!substrate.MeshCalled || !runButton.IsEnabled))
            {
                Settle(window);
                Thread.Sleep(10);
            }
            Settle(window);

            Require(factory.CreateCalls == 1, $"Run builds its substrate through the factory once (asked {factory.CreateCalls})");
            Require(substrate.StagedBinary.Contains(SectionCase.DatPath, StringComparer.Ordinal),
                "Run stages the 2D-section case: constant/section.dat must be staged");
            Require(!Need<Border>(view, "RunRefusalBanner").IsVisible, "no refusal banner on a qualified host");
            var runs = controller.ReadCfdLedger().Runs;
            Require(runs.Count == before + 1, $"one sealed run record (expected {before + 1}, got {runs.Count})");
            var record = runs[^1].Run;
            Require(CfdRunRecords.VerifyRun(record), "the run record must be sealed (content hash verifies)");
            Require(record.Section is { Station: "Root" }, $"the record is the root 2D-section case (section: {record.Section?.Station ?? "none"})");
            Require(record.BackendPin == CfdCaseModels.OpenFoamPin, "the record pins the qualified OpenFOAM build");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckWingChoice()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var substrate = new StagingStubSubstrate();
            view.SubstrateFactory = new StubSubstrateFactory(substrate);
            view.RefreshFromController();
            Settle(window);
            var box = Need<ComboBox>(view, "CaseKindBox");
            Require(box.SelectedIndex == 0 && Text(view, "CaseKindNoteText") == RunCopy.SectionCaseNote, "the short 2D section case is the default");
            box.SelectedIndex = 1;
            Settle(window);
            Require(Text(view, "CaseKindNoteText") == RunCopy.WingCaseNote, $"the wing says its size and time: '{Text(view, "CaseKindNoteText")}'");

            int before = controller.ReadCfdLedger().Runs.Count;
            Click(Need<Button>(view, "RunButton"));   // settle-only: waits in a bounded loop on the result; the assertion re-reads it
            WaitFor(window, () => controller.ReadCfdLedger().Runs.Count > before, "the stubbed wing run recorded nothing");
            Require(substrate.StagedBinary.Contains(StructuredCase.FoilPath, StringComparer.Ordinal), "the structured mesher's .foil is staged");
            Require(!substrate.StagedBinary.Contains(SectionCase.DatPath, StringComparer.Ordinal), "no section file is staged");
            var wingRun = controller.ReadCfdLedger().Runs[^1].Run;
            Require(wingRun.Section is null, "a wing run is not labelled a section run");
            view.RefreshFromController();   // the ledger holds the run a moment before the view does
            view.SelectRun(wingRun.RunId);
            Settle(window);
            Require(Need<TextBlock>(view, "CaseLabelText").IsVisible &&
                Text(view, "CaseLabelText") == "3D wing case - the wing alone, half of it with a mirror plane; no water surface, no cavitation, fully turbulent, one mesh. Coefficients are the whole wing's, on its planform area. No independent reference.",
                $"the wing run says what it is: '{Text(view, "CaseLabelText")}'");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>
    /// FR-200, Ruling 436: the wing whose tip the mesh would square off by 4.6 mm has one start, the button that names it; the 2D section has the
    /// plain one. Pressed, the run is solved with the consent on its record, and the list says what it was solved on.
    /// </summary>
    private static void CheckSquaredTip()
    {
        var (controller, _, window, view) = Open();
        try
        {
            Pump(controller.OpenFoilAsync(SquaredTipFoil(), "low sweep"));
            // One that solves: of a run that ended at its mesh nothing is said that begins with Solved.
            view.SubstrateFactory = new StubSubstrateFactory(new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(TestTemp.NewDirectory("squared-tip-"), cancelDuringSolve: false, writeValidOutputsOnSolve: true));
            view.RefreshFromController();
            Settle(window);
            var button = Need<Button>(view, "RunButton");
            Require((string)button.Content! == "Run", "the 2D section has the plain start");
            Need<ComboBox>(view, "CaseKindBox").SelectedIndex = 1;
            Require(Need<TextBlock>(view, "RunProgressText") is { IsVisible: true, Text: WingShapeCopy.Measuring }, "the tip is being compared and nothing says so: " + Text(view, "RunProgressText"));
            WaitFor(window, () => (string)button.Content! == "Solve with a squared tip, 4.6 mm from your design", "the button does not name the squared tip: " + button.Content);
            Require(!Need<TextBlock>(view, "RunProgressText").IsVisible, "the line goes when the answer is there");
            Require(Avalonia.Automation.AutomationProperties.GetName(button) == (string)button.Content!, "its spoken name is the same");
            Require(controller.ReadCfdLedger().Runs.Count == 0, "no run yet");
            Click(button);
            DesktopChecks.PumpToCompletion(RunEnds(), "the run of the squared tip", TimeSpan.FromSeconds(30));
            Settle(window);
            var run = controller.ReadCfdLedger().Runs[^1].Run;
            Require(WingShapeRule.Accepted(run) && run.Events[^1].Code != WingShapeRule.RefusalCode, "the person's choice is on the record: " + run.Events[^1].Reason);
            view.RefreshFromController();
            view.SelectRun(run.RunId);
            Settle(window);
            Require(Need<TextBlock>(view, "ShapeLineText") is { IsVisible: true, Text: "Solved on a squared tip, 4.6 mm from the design." }, "the run says what it was solved on: " + Text(view, "ShapeLineText"));
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }

        async Task RunEnds()
        {
            while (controller.CfdRunInProgress || controller.ReadCfdLedger().Runs.Count == 0) await Task.Delay(10);
        }
    }

    private static byte[] SquaredTipFoil([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(self)!, "..", "fixtures", "mesh-wings", "LowSweepHighCamber.foil"));

    private static void CheckProgressLine()
    {
        var solving = new CfdRunProgress("r", "k", CfdRunState.Solving, "case", 4000, 812, 0.32114, 0.012341);
        Require(RunCopy.Progress(solving, TimeSpan.FromMinutes(75)) ==
            "Solving · iteration 812 of at most 4000 · lift coefficient 0.3211, drag coefficient 0.01234 at this iteration, not a result · 1 h 15 min",
            $"solving line: '{RunCopy.Progress(solving, TimeSpan.FromMinutes(75))}'");

        var (controller, _, window, view) = Open();
        try
        {
            var substrate = new GatedStagingSubstrate();
            view.SubstrateFactory = new StubSubstrateFactory(substrate);
            view.RefreshFromController();
            Settle(window);
            var line = Need<TextBlock>(view, "RunProgressText");
            Require(!line.IsVisible, "no progress line before a run");
            int before = controller.ReadCfdLedger().Runs.Count;
            Click(Need<Button>(view, "RunButton"));
            Pump(substrate.Entered.Task);
            Settle(window);
            string meshing = CfdRunStateMachine.DisplayString(CfdRunState.Meshing);
            Require(line.IsVisible && line.Text == $"{meshing} · 0 min", $"progress line: visible {line.IsVisible}, '{line.Text}'");
            Require(!Need<ComboBox>(view, "CaseKindBox").IsEnabled, "the case cannot be changed while one runs");

            substrate.Release.SetResult();
            WaitFor(window, () => controller.ReadCfdLedger().Runs.Count > before && Need<Button>(view, "RunButton").IsEnabled, "the released run did not end");
            Require(!line.IsVisible && Need<ComboBox>(view, "CaseKindBox").IsEnabled, "the line goes when the run ends");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckLeaveWhileRunning()
    {
        var window = new MainWindow(null) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            var host = (ShellHost)window.Content!;
            var controller = host.Controller;
            Pump(controller.OpenExampleAsync());
            controller.EnterRun();
            Settle(window);
            var view = host.ModelView.RunView;
            var substrate = new GatedStagingSubstrate();
            view.SubstrateFactory = new StubSubstrateFactory(substrate);
            view.RefreshFromController();
            Settle(window);
            int stopQuestions = 0, saveQuestions = 0;
            bool stop = false;
            window.ConfirmStopRunOverride = () => { stopQuestions++; return Task.FromResult(stop); };
            window.ConfirmUnsavedOverride = () => { saveQuestions++; return Task.FromResult("Cancel"); };
            int before = controller.ReadCfdLedger().Runs.Count;
            Click(Need<Button>(view, "RunButton"));
            Pump(substrate.Entered.Task);
            Settle(window);
            Require(controller.CfdRunInProgress, "the workbench knows a run is going");

            window.Close();
            Settle(window);
            Pump(host.CloseFoilAsync());
            Settle(window);
            Require(stopQuestions == 2 && saveQuestions == 0, $"closing the window and the foil each ask about the run first ({stopQuestions}, {saveQuestions})");
            Require(window.IsVisible && controller.Inspection is not null && controller.CfdRunInProgress, "Keep running changes nothing");

            // Stop, then Cancel on the unsaved question that follows: the cancelled run is in the foil, which is why it is asked.
            stop = true;
            Pump(host.CloseFoilAsync());
            Settle(window);
            var runs = controller.ReadCfdLedger().Runs;
            Require(!controller.CfdRunInProgress, "the run has ended before the foil can close");
            Require(runs.Count == before + 1 && runs[^1].Run.CurrentState == CfdRunState.Cancelled, $"the stopped run is recorded as cancelled ({runs.Count - before} new)");
            Require(saveQuestions == 1 && controller.Inspection is not null, $"a foil with a new run record is unsaved ({saveQuestions} questions)");
        }
        finally
        {
            typeof(MainWindow).GetField("closeApproved", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(window, true);
            window.Close();
        }
    }

    /// <summary>A main window on the example foil with a run held at its mesh step; the questions are answered by the returned counters.</summary>
    private static (MainWindow Window, ShellHost Host, GatedStagingSubstrate Substrate) OpenRunning()
    {
        var window = new MainWindow(null) { Width = 1280, Height = 800 };
        window.Show();
        Settle(window);
        var host = (ShellHost)window.Content!;
        Pump(host.Controller.OpenExampleAsync());
        host.Controller.EnterRun();
        Settle(window);
        var view = host.ModelView.RunView;
        var substrate = new GatedStagingSubstrate();
        view.SubstrateFactory = new StubSubstrateFactory(substrate);
        view.RefreshFromController();
        Settle(window);
        Click(Need<Button>(view, "RunButton"));
        Pump(substrate.Entered.Task);
        Settle(window);
        return (window, host, substrate);
    }

    private static void ForceClose(MainWindow window)
    {
        typeof(MainWindow).GetField("closeApproved", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(window, true);
        window.Close();
    }

    private static void CheckCloseWhileRunning()
    {
        var (window, _, substrate) = OpenRunning();
        try
        {
            int stopQuestions = 0, saveQuestions = 0;
            window.ConfirmStopRunOverride = () => { stopQuestions++; return Task.FromResult(true); };
            window.ConfirmUnsavedOverride = () => { saveQuestions++; return Task.FromResult("Discard"); };
            substrate.CancelGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Close();
            Pump(substrate.Cancelling.Task);
            window.Close();   // again, while the solver is still being stopped
            Settle(window);
            Require(stopQuestions == 1 && saveQuestions == 0 && window.IsVisible, $"a second close while stopping asks nothing more ({stopQuestions}, {saveQuestions})");
            substrate.CancelGate.SetResult();
            WaitFor(window, () => !window.IsVisible, "the window did not close after Stop and Discard");
            Require(stopQuestions == 1 && saveQuestions == 1, $"then the unsaved run record is asked about once ({stopQuestions}, {saveQuestions})");
        }
        finally { ForceClose(window); }
    }

    private static void CheckAcceptIdsWhileRunning()
    {
        var (window, host, substrate) = OpenRunning();
        try
        {
            string before = host.Controller.ActiveSession.Snapshot().AcceptedId;
            int questions = 0;
            window.ConfirmStopRunOverride = () => { questions++; return Task.FromResult(false); };
            Pump(host.Controller.OpenAsync("docs/examples/foildsl/foil-comment.foil", CancellationToken.None));   // a candidate without IDs: the open foil stays
            host.ModelView.AcceptIdsButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: waits in a bounded loop for the question, which is answered Keep running
            WaitFor(window, () => questions > 0, "Accept IDs replaced the foil under a run without asking");
            Require(host.Controller.CfdRunInProgress && host.Controller.ActiveSession.Snapshot().AcceptedId == before, "Keep running keeps the foil and the run");
            substrate.Release.SetResult();
        }
        finally { ForceClose(window); }
    }

    private static void CheckStopTwoRuns()
    {
        using var controller = new WorkbenchController();
        Pump(controller.OpenExampleAsync());
        // Both go through the start gate of one runs folder: it refuses another program's run, not a second one of this app.
        string runs = TestTemp.NewDirectory("two-runs-");
        var slow = new GatedStagingSubstrate(runs) { CancelGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var other = new GatedStagingSubstrate(runs);
        var first = controller.RunCfdCaseAsync(slow, CfdCaseKind.Section);
        var second = controller.RunCfdCaseAsync(other, CfdCaseKind.Section);
        Pump(Task.WhenAll(slow.Entered.Task, other.Entered.Task));
        var stopping = controller.StopCfdRunsAsync();
        Pump(second);   // ends while the first is still being stopped
        Require(second.Result.Run.CurrentState == CfdRunState.Cancelled && !first.IsCompleted, "the second run is cancelled without waiting for the first");
        slow.CancelGate.SetResult();
        Pump(stopping);
        Require(!controller.CfdRunInProgress && first.Result.Run.CurrentState == CfdRunState.Cancelled, "Stop ends when both runs have ended");
    }

    /// <summary>One run's log as the product writes it, in a runs folder of the check's own (FR-197).</summary>
    private static void WriteRunLog(string runs, string runId, string acceptedId, bool ended, string runFolder = "20261230T140200Z-aaaaaaaa")
    {
        string folder = Directory.CreateDirectory(Path.Combine(runs, runFolder, "runs", "key-1")).FullName, hash = new string('a', 64);
        string log = "{\"schemaVersion\":1,\"event\":\"started\",\"runId\":\"" + runId + "\",\"atUtc\":\"2026-12-30T14:02:00Z\",\"runKey\":\"key-1\",\"caseModelHash\":\"" + hash + "\",\"meshHash\":\"" + hash
            + "\",\"acceptedId\":\"" + acceptedId + "\",\"surfaceHash\":\"" + hash + "\",\"distro\":\"d\",\"designName\":\"Race 90\"}\n";
        if (ended) log += "{\"schemaVersion\":1,\"event\":\"ended\",\"runId\":\"" + runId + "\",\"atUtc\":\"2026-12-30T16:02:00Z\",\"state\":\"Completed\",\"code\":null}\n";
        File.WriteAllText(Path.Combine(folder, CfdRunLog.FileName), log);
    }

    private static void CheckStartUpNamesInterruptedRun()
    {
        string runs = TestTemp.NewDirectory("interrupted-runs-");
        WriteRunLog(runs, Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"), ended: false);
        var window = new MainWindow(null) { Width = 1280, Height = 800 };
        try
        {
            var host = (ShellHost)window.Content!;
            host.Controller.FlowRunsRoot = runs;
            string? asked = null;
            host.Controller.RunLogScan = (distro, key, _) => { asked = distro + " " + key; return Task.FromResult(new OrphanScanResult(key, [])); };
            window.Show();
            WaitFor(window, () => (Need<TextBlock>(host.StatusStrip, "StatusText").Text ?? "").Contains("A CFD run of a foil named \"Race 90\" when the run started, started 2026-12-30 14:02 UTC, was interrupted.", StringComparison.Ordinal),
                "the start-up did not name the interrupted run: " + Need<TextBlock>(host.StatusStrip, "StatusText").Text);
            Require(host.Controller.Inspection is null && asked == "d key-1", $"no project is open, and the run's own distro was asked ({asked})");
        }
        finally { ForceClose(window); }
    }

    private static void CheckOpenSaysFinishedAbsent()
    {
        string path = TestTemp.Combine($"absent-run-{Guid.NewGuid():N}.cfdw.json"), runs = TestTemp.NewDirectory("absent-runs-");
        string accepted;
        using (var writer = new WorkbenchController())
        {
            Pump(writer.OpenExampleAsync());
            Pump(writer.SaveAsync(path));
            accepted = writer.ActiveSession.Snapshot().AcceptedId;
        }
        // One survey reads both runs and says one line, so when that line is there the other design's run was judged too.
        WriteRunLog(runs, Guid.NewGuid().ToString("D"), accepted, ended: true);
        WriteRunLog(runs, Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"), ended: true, "20261230T140200Z-bbbbbbbb");
        using var controller = new WorkbenchController { FlowRunsRoot = runs };
        Pump(controller.OpenPathAsync(path));
        var until = System.Diagnostics.Stopwatch.StartNew();
        bool Said() => controller.Status.Contains("finished, absent from this project", StringComparison.Ordinal);
        while (!Said() && until.Elapsed < TimeSpan.FromSeconds(20)) Pump(Task.Delay(50));
        Require(Said(), $"its own design: '{controller.Status}'");
        Require(!controller.Status.Contains(" more under ", StringComparison.Ordinal), $"another design: nothing is said of it: '{controller.Status}'");
    }

    /// <summary>With a saved recovery draft open, the saved state was judged by the draft alone, so a run's record was lost unasked.</summary>
    private static void CheckRecordBesideSavedDraft()
    {
        string path = TestTemp.Combine($"run-beside-draft-{Guid.NewGuid():N}.cfdw.json");
        File.Copy("tests/CfdWorkbench.Core.Tests/Fixtures/m12b/m12a-rail-recovery.cfdw", path);
        try
        {
            using var controller = new WorkbenchController();
            Pump(controller.OpenPathAsync(path));
            controller.ResumeRecovery();
            Pump(controller.SaveAsync(path));
            Require(!controller.IsDirty, "the saved draft is not unsaved work");
            Pump(controller.RunCfdCaseAsync(new StagingStubSubstrate(), CfdCaseKind.Section));
            Require(controller.IsDirty, "the new run record is unsaved work");
            Pump(controller.SaveAsync(path));
            Require(!controller.IsDirty, "and is not after a save");
        }
        finally { File.Delete(path); }
    }

    /// <summary>FR-081: an analysis run recorded beside a saved recovery draft is unsaved work; the saved draft alone is not.</summary>
    private static void CheckAnalysisRecordBesideSavedDraft()
    {
        string path = TestTemp.Combine($"analysis-beside-draft-{Guid.NewGuid():N}.cfdw.json");
        File.Copy("tests/CfdWorkbench.Core.Tests/Fixtures/m12b/m12a-rail-recovery.cfdw", path);
        try
        {
            using var controller = new WorkbenchController();
            Pump(controller.OpenPathAsync(path));
            controller.ResumeRecovery();
            Pump(controller.SaveAsync(path));
            Require(!controller.IsDirty, "the saved draft is not unsaved work");
            Pump(controller.EvaluateAnalysisAsync(controller.AnalysisOperatingPoint, controller.AnalysisWater));
            Require(controller.IsDirty, "the new analysis record is unsaved work");
            Pump(controller.SaveAsync(path));
            Require(!controller.IsDirty, "and is not after a save");
        }
        finally { File.Delete(path); }
    }

    private static void CheckRetryChanged()
    {
        var (controller, _, window, view) = Open();
        try
        {
            // A wing run whose case is not today's wing case of this foil: another mesh, other stop limits, or an edited foil.
            var record = CfdRunRecords.Seal(SectionRecord(controller, new string('7', 64), cl: 0.19, cd: 0.0134, wallMs: 1000) with { Section = null, Mesher = "structured" });
            controller.RecordCfdRun(record);
            var substrate = new StagingStubSubstrate();
            view.SubstrateFactory = new StubSubstrateFactory(substrate);
            view.RefreshFromController();
            view.SelectRun(record.RunId);
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            Click(Need<Button>(view, "RetrySampleButton"));   // settle-only: waits in a bounded loop for the refusal; nothing is recorded
            WaitFor(window, () => Need<Border>(view, "RunRefusalBanner").IsVisible && Need<Button>(view, "RunButton").IsEnabled, "the Retry was not refused");
            Require(Text(view, "RunRefusalText") == "This run cannot be retried as it was: the foil, the mesh or the stop limits have changed since. Press Run to start a new one.",
                $"refusal: '{Text(view, "RunRefusalText")}'");
            Require(!substrate.MeshCalled && controller.ReadCfdLedger().Runs.Count == before, "a refused Retry starts and records nothing");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckMeshCardAndList()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var section = SectionRecord(controller, new string('6', 64), cl: 0.32, cd: 0.0123, wallMs: 1000);
            var wing = CfdRunRecords.Seal(SectionRecord(controller, new string('6', 64), cl: 0.19, cd: 0.0134, wallMs: 1000) with { Section = null });
            controller.RecordCfdRun(section);
            controller.RecordCfdRun(wing);
            view.RefreshFromController();
            view.SelectRun(wing.RunId);
            Settle(window);
            // Ruling 315 reports the determinant and does not gate on it; every wing mesh is far under the old limit.
            Require(Text(view, "MeshGateDeterminantText") == "Cell determinant: layer 1.1e-04 / core 2.2e-05 (reported only, not a limit)",
                $"determinant line: '{Text(view, "MeshGateDeterminantText")}'");
            Require(Text(view, "ForcesCmText").StartsWith("CM about the frame origin (window): ", StringComparison.Ordinal), $"CM cell: '{Text(view, "ForcesCmText")}'");
            string[] rows = [.. Need<ListBox>(view, "RunQueueList").ItemsSource!.Cast<string>()];
            Require(rows.Count(r => r.Contains(" · 2D section · ", StringComparison.Ordinal)) == 1 && rows.Count(r => r.Contains(" · 3D wing · ", StringComparison.Ordinal)) == 1,
                "the run list tells a wing from a section: " + string.Join(" | ", rows));
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void WaitFor(Window window, Func<bool> done, string failure)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && !done())
        {
            Settle(window);
            Thread.Sleep(10);
        }
        Settle(window);
        Require(done(), failure);
    }

    private static void CheckSectionLabels()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var reference = CfdSectionReferences.ExampleRootXfoil;
            var record = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 260_912);
            controller.RecordCfdRun(record);
            view.RefreshFromController();
            view.SelectRun(record.RunId);
            Settle(window);

            Require(Text(view, "CaseLabelText") == RunCopy.SectionCaseLabel("Root"), $"lens label: '{Text(view, "CaseLabelText")}'");
            Require(Text(view, "CaseLabelText") == "2D section case - root station, one cell deep, one mesh. Not the wing.",
                $"lens label words: '{Text(view, "CaseLabelText")}'");
            string cl = Text(view, "ReferenceClText"), cd = Text(view, "ReferenceCdText");
            Require(cl == "Cl 0.32081 · reference 0.3211 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · -0.09 % · inside the ±5 % band",
                $"Cl line: '{cl}'");
            Require(cd == "Cd 0.0123210 · reference 0.01216 (XFOIL 6.99, transition fixed at 1 % chord; code-to-code) · +1.32 % · inside the ±10 % band",
                $"Cd line: '{cd}'");
            // CFD lens F4: a section run's coefficients are lower-case section coefficients; the moment is about the leading edge.
            Require(Text(view, "ForcesClText").StartsWith("Cl (window mean): ", StringComparison.Ordinal), $"Cl cell: '{Text(view, "ForcesClText")}'");
            Require(Text(view, "ForcesCmText").StartsWith("Cm about the leading edge (window mean): ", StringComparison.Ordinal), $"Cm cell: '{Text(view, "ForcesCmText")}'");

            // CFD lens C1: a run that did not converge is never compared with the reference.
            var notMet = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 1000, converged: false);
            controller.RecordCfdRun(notMet);
            view.RefreshFromController();
            view.SelectRun(notMet.RunId);
            Settle(window);
            Require(Text(view, "ReferenceClText") == RunCopy.NotComparedWithReference, $"not-compared line: '{Text(view, "ReferenceClText")}'");
            Require(!Need<TextBlock>(view, "ReferenceCdText").IsVisible, "no Cd deviation line on a run that did not converge");

            // CFD lens F5: a twisted station says the twist is not applied.
            var twisted = SectionRecord(controller, reference.DatBlake3, cl: 0.32081, cd: 0.012321, wallMs: 1000, twistDeg: 2.0);
            controller.RecordCfdRun(twisted);
            view.RefreshFromController();
            view.SelectRun(twisted.RunId);
            Settle(window);
            Require(Text(view, "CaseLabelText") == "2D section case - root station, one cell deep, one mesh. Not the wing. Flow angle is the case alpha; the station's 2° twist is not applied.",
                $"twisted label: '{Text(view, "CaseLabelText")}'");

            var other = SectionRecord(controller, new string('9', 64), cl: 0.3, cd: 0.012, wallMs: 1000);
            controller.RecordCfdRun(other);
            view.RefreshFromController();
            view.SelectRun(other.RunId);
            Settle(window);
            Require(Text(view, "ReferenceClText") == RunCopy.NoSectionReference, $"no-reference line: '{Text(view, "ReferenceClText")}'");
            Require(!Need<TextBlock>(view, "ReferenceCdText").IsVisible, "no Cd deviation line without a reference");
            Require(Text(view, "CaseLabelText") == RunCopy.SectionCaseLabel("Root"), "the lens label shows on every 2D-section run");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckResourcesLine()
    {
        var (controller, _, window, view) = Open();
        try
        {
            var record = SectionRecord(controller, new string('8', 64), cl: 0.3, cd: 0.012, wallMs: 260_912, cpuSeconds: 1234.56);
            controller.RecordCfdRun(record);
            view.RefreshFromController();
            view.SelectRun(record.RunId);
            Settle(window);
            string line = Text(view, "ResourcesText");
            Require(line.Contains("Measured wall time: 260.9 s", StringComparison.Ordinal), $"wall seconds with one decimal: '{line}'");
            Require(line.Contains("CPU time: 1234.6 s", StringComparison.Ordinal), $"cpu seconds with one decimal: '{line}'");
            var missingCpu = SectionRecord(controller, new string('9', 64), cl: 0.3, cd: 0.012, wallMs: 260_912);
            controller.RecordCfdRun(missingCpu);
            view.RefreshFromController();
            view.SelectRun(missingCpu.RunId);
            Require(Text(view, "ResourcesText").Contains("CPU time: unavailable", StringComparison.Ordinal), "missing CPU time stays unavailable");
            Require(Text(view, "ExecutionRouteText").Contains("OpenFOAM on CPU (WSL 2)", StringComparison.Ordinal), "Run names its execution route");
            Require(Text(view, "CaseKindNoteText").Contains("Estimated wall time", StringComparison.Ordinal), "forecast is labelled separately");
            Require(Text(view, "SolverTimeAdviceText").Contains("Advisory", StringComparison.Ordinal)
                && Text(view, "SolverTimeAdviceText").Contains("calibrated", StringComparison.Ordinal)
                && Text(view, "SolverTimeAdviceText").Contains("solver-time", StringComparison.Ordinal), "advice points to the scoped CLI comparison");
            CheckAdvisoryDecisions(view);
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void CheckAdvisoryDecisions(RunWorkspaceView view)
    {
        string root = TestTemp.NewDirectory("run-timing-advice-");
        try
        {
            string[] examples = File.ReadAllText("docs/design/solver-time.md").Split("```json");
            var campaign = JsonNode.Parse(examples[2].Split("```")[0].Trim())!;
            var snapshot = campaign["machine"]!;
            snapshot["gpu"] = JsonNode.Parse("""{"name":"Fixture","driver":"591","compute":"12","vramMiB":4096,"freeVramMiB":2048}""");
            var series = campaign["series"]!.AsArray();
            foreach (var (route, witness, vram) in new[] { ("su2-cpu", "su2-cpu", 0), ("su2-gpu", "su2-cuda", 2048) })
            {
                snapshot["builds"]![route] = new string('b', 64);
                var arm = series[0]!.DeepClone();
                arm["route"] = route;
                arm["vramMiB"] = vram;
                foreach (var attempt in arm["attempts"]!.AsArray())
                {
                    attempt!["witness"] = witness;
                    attempt["wallMs"] = 960;
                }
                series.Add(arm);
            }
            string machine = Path.Combine(root, "machine.json");
            string profile = Path.Combine(root, "profile.json");
            File.WriteAllText(machine, snapshot.ToJsonString());
            var factory = view.SubstrateFactory;
            string execution = Text(view, "ExecutionRouteText");
            string[] request = ["solver-time", "select", "--machine", machine, "--task", "cylinder",
                "--recipe", "re10-v1", "--cells", "2048", "--threads", "1", "--json"];
            Check(request, "uncalibrated", "foam-cpu", null);
            foreach (var (wall, status, recommended) in new (int[], string, string)[]
            {
                ([950, 920, 930, 940, 950, 970], "inconclusive", "foam-cpu"),
                ([873, 873, 873, 873, 873, 873], "measured", "su2-cpu"),
                ([800, 800, 800, 800, 800, 800], "measured", "su2-gpu")
            })
            {
                var attempts = series[^1]!["attempts"]!.AsArray();
                for (int i = 0; i < wall.Length; i++) attempts[i]!["wallMs"] = wall[i];
                File.WriteAllText(profile, campaign.ToJsonString());
                Check([.. request, "--profile", profile], status, recommended, "su2-gpu");
            }

            void Check(string[] args, string status, string recommended, string? fastest)
            {
                using var output = new StringWriter(CultureInfo.InvariantCulture);
                var call = CfdWorkbench.Cli.Cli.RunAsync(args, output);
                Pump(call);
                var decision = JsonNode.Parse(output.ToString());
                Require(call.Result == 0 && (string?)decision?["status"] == status
                    && (string?)decision?["recommended"] == recommended && (string?)decision?["fastest"] == fastest,
                    $"expected {status}, {recommended}, {fastest}: {output}");
                view.RefreshFromController();
                Require(ReferenceEquals(factory, view.SubstrateFactory) && Text(view, "ExecutionRouteText") == execution,
                    "CLI advice leaves the Run substrate and route label in agreement");
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>
    /// The live product path: the production factory (Solver setup's facts on this machine), the real Run button, the root
    /// 2D-section case at 7 m/s and 3 degrees in sea water at 15 C (the receipt case of run f2ced503). Prints the run's values.
    /// </summary>
    private static void CheckLive()
    {
        var (controller, _, window, view) = Open();
        try
        {
            Require(view.SubstrateFactory is LocalCfdRunSubstrateFactory, "the product default factory must be the production factory");
            // The same production factory, staged under CFDW_LIVE_RUNS_ROOT when set, so solver output stays out of the user's app data.
            if (Environment.GetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT") is { Length: > 0 } runsRoot)
                view.SubstrateFactory = new LocalCfdRunSubstrateFactory(runsRoot: runsRoot);
            controller.SetAnalysisConditions(OperatingPoints.Custom(7.0, 3.0, 0.5),
                WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
            view.RefreshFromController();
            Settle(window);
            int before = controller.ReadCfdLedger().Runs.Count;
            var runButton = Need<Button>(view, "RunButton");
            Click(runButton);   // settle-only: waits in a bounded loop on the result; the assertion re-reads it
            var deadline = DateTime.UtcNow.AddMinutes(40);
            while (DateTime.UtcNow < deadline && controller.ReadCfdLedger().Runs.Count == before)
            {
                Settle(window);
                Thread.Sleep(200);
            }
            Settle(window);
            var runs = controller.ReadCfdLedger().Runs;
            Require(runs.Count == before + 1, "the live Run recorded no run within 40 minutes");
            var run = runs[^1].Run;
            view.RefreshFromController();
            view.SelectRun(run.RunId);
            Settle(window);
            var r = run.ResidualSummary;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"LIVE-RUN runId={run.RunId} runKey={run.RunKey} state={run.CurrentState} lastCode={run.Events[^1].Code} gate={run.MeshGate?.Passed} cells={run.Resources.Cells} wallMs={run.Resources.WallMs:0} clWindow={r?.ClWindowMean:0.######} cdWindow={r?.CdWindowMean:0.########} maxResidualRatio={r?.MaxInitialResidualRatio:0.###e+00} ranToLimit={r?.RanToIterationLimit} sealed={CfdRunRecords.VerifyRun(run)} datBlake3={run.Section?.DatBlake3}"));
            Console.WriteLine("LIVE-RUN converged-label: " + Text(view, "ConvergedLabelText"));
            Console.WriteLine("LIVE-RUN case-label: " + Text(view, "CaseLabelText"));
            Console.WriteLine("LIVE-RUN cl-line: " + Text(view, "ReferenceClText"));
            Console.WriteLine("LIVE-RUN cd-line: " + Text(view, "ReferenceCdText"));
            Console.WriteLine("LIVE-RUN gate-failures: " + string.Join("; ", run.MeshGate?.Failures.Select(f => f.Message) ?? []));
            Require(run.CurrentState == CfdRunState.Completed, $"the live run must complete (state {run.CurrentState}, {run.Events[^1].Code}: {run.Events[^1].Reason})");
            Require(run.MeshGate is { Passed: true }, "the live run must pass R1-R5");
            Require(r is { CriterionMet: true, RanToIterationLimit: false }, "the live run must converge before its iteration limit");
            Require(CfdRunRecords.VerifyRun(run), "the live record must be sealed");
            Require(Text(view, "CaseLabelText") == RunCopy.SectionCaseLabel("Root"), "the lens label must show");
            Require(CfdSectionReferences.Compare(run) is { ClInBand: true, CdInBand: true }, "Cl and Cd must sit inside the band fixed before the run");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>
    /// The 3D wing from the real Run button, at the conditions of run 78ea94dc (the command line's, docs/proof/fr057-structured-wing).
    /// First a run cancelled while its 16 ranks solve: no solver process may be left 5 s after the click. Then a run to the end:
    /// Converged, within 2e-4 and 3e-5 of the Cl and Cd of run 5de4c923, the command line's run of the same case under the same stop rule
    /// (docs/proof/fr077-speed-range). 78ea94dc itself is an older mesh under the older stop rule.
    /// </summary>
    private static void CheckLiveWing()
    {
        const double commandLineCl = 0.191044, commandLineCd = 0.0133458;
        var (controller, _, window, view) = Open();
        try
        {
            if (Environment.GetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT") is { Length: > 0 } runsRoot)
                view.SubstrateFactory = new LocalCfdRunSubstrateFactory(runsRoot: runsRoot);
            controller.SetAnalysisConditions(OperatingPoints.Custom(7.0, 3.0, 0.5),
                WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
            view.RefreshFromController();
            Settle(window);
            Need<ComboBox>(view, "CaseKindBox").SelectedIndex = 1;
            var line = Need<TextBlock>(view, "RunProgressText");
            double slowestUiMs = 0;
            string lastPrinted = "";
            void Follow(Func<bool> done, TimeSpan limit, string failure)
            {
                var deadline = DateTime.UtcNow + limit;
                var pump = new System.Diagnostics.Stopwatch();
                while (!done())
                {
                    Require(DateTime.UtcNow < deadline, failure);
                    pump.Restart();
                    Settle(window);
                    slowestUiMs = Math.Max(slowestUiMs, pump.Elapsed.TotalMilliseconds);
                    string state = (line.Text ?? "").Split(" · ")[0];
                    if (line.IsVisible && state != lastPrinted) Console.WriteLine("LIVE-WING progress: " + line.Text);
                    lastPrinted = state;
                    Thread.Sleep(50);
                }
                Settle(window);
            }

            int before = controller.ReadCfdLedger().Runs.Count;
            var click = System.Diagnostics.Stopwatch.StartNew();
            Click(Need<Button>(view, "RunButton"));   // settle-only: followed below until the solver iterates
            slowestUiMs = click.Elapsed.TotalMilliseconds;
            Follow(() => (line.Text ?? "").Contains("iteration", StringComparison.Ordinal), TimeSpan.FromMinutes(20), "no iteration within 20 minutes");
            Console.WriteLine("LIVE-WING progress: " + line.Text);
            int solving = SolverProcesses();
            Require(solving >= 16, $"positive control: 16 ranks solve before Cancel (saw {solving})");
            var cancel = System.Diagnostics.Stopwatch.StartNew();
            Click(Need<Button>(view, "CancelButton"));   // settle-only: the record is awaited below
            Follow(() => controller.ReadCfdLedger().Runs.Count > before, TimeSpan.FromSeconds(60), "Cancel recorded no run within 60 s");
            double recordedMs = cancel.Elapsed.TotalMilliseconds;
            int left = SolverProcesses();
            double scannedMs = cancel.Elapsed.TotalMilliseconds;
            var cancelled = controller.ReadCfdLedger().Runs[^1].Run;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"LIVE-WING cancel: solver processes {solving} -> {left}, recorded after {recordedMs:0} ms, independent count after {scannedMs:0} ms, state={cancelled.CurrentState}"));
            Require(left == 0 && scannedMs <= 5000, $"{left} solver processes left {scannedMs:0} ms after Cancel");
            Require(cancelled.CurrentState == CfdRunState.Cancelled, $"the cancelled run's state is {cancelled.CurrentState}");

            before++;
            Follow(() => Need<Button>(view, "RunButton").IsEnabled, TimeSpan.FromSeconds(10), "Run is not offered again after Cancel");
            Click(Need<Button>(view, "RunButton"));   // settle-only: followed below to its end
            Follow(() => controller.ReadCfdLedger().Runs.Count > before, TimeSpan.FromHours(6), "the wing run did not end within 6 hours");
            var run = controller.ReadCfdLedger().Runs[^1].Run;
            view.RefreshFromController();
            view.SelectRun(run.RunId);
            Settle(window);
            var r = run.ResidualSummary;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"LIVE-WING run={run.RunId} state={run.CurrentState} lastCode={run.Events[^1].Code} gate={run.MeshGate?.Passed} yPlusMax={run.MeshGate?.YPlusMax:0.###} cells={run.Resources.Cells} wallMs={run.Resources.WallMs:0} clWindow={r?.ClWindowMean:0.######} cdWindow={r?.CdWindowMean:0.########} clDrift={r?.ClDriftToCome:0.##e+00} cdDrift={r?.CdDriftToCome:0.##e+00} ranToLimit={r?.RanToIterationLimit} slowestUiMs={slowestUiMs:0}"));
            Console.WriteLine("LIVE-WING converged-label: " + Text(view, "ConvergedLabelText"));
            Require(run.CurrentState == CfdRunState.Completed && run.Section is null, $"the wing run must complete ({run.CurrentState}, {run.Events[^1].Code}: {run.Events[^1].Reason})");
            Require(run.MeshGate is { Passed: true } && r is { CriterionMet: true, RanToIterationLimit: false }, "it passes the gate and converges before its limit");
            double clOff = Math.Abs(r!.ClWindowMean - commandLineCl), cdOff = Math.Abs(r.CdWindowMean - commandLineCd);
            Require(clOff <= 2e-4 && cdOff <= 3e-5, $"Cl and Cd at the command line run's values (off by {clOff:0.0e+00} and {cdOff:0.0e+00})");
            Require(SolverProcesses() == 0, "no solver process is left");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    /// <summary>simpleFoam processes in the solver distro, counted from outside the product's own scan.</summary>
    internal static int SolverProcesses()
    {
        var start = new System.Diagnostics.ProcessStartInfo("wsl.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        // The distro the product's run picks on this computer (Ruling 339), read from Solver setup's store without changing it.
        string distro = CfdSubstrateQualification.SetupDistro(new CfdWorkbench.Analysis.SolverSetup.SetupFactStore());
        foreach (string a in new[] { "-d", distro, "-u", "root", "-e", "/usr/bin/ps", "-eo", "comm" }) start.ArgumentList.Add(a);
        using var ps = System.Diagnostics.Process.Start(start)!;
        string text = ps.StandardOutput.ReadToEnd();
        ps.WaitForExit();
        Require(ps.ExitCode == 0, $"ps in the distro exited {ps.ExitCode}");
        return text.Split('\n').Count(l => l.Trim() == "simpleFoam");
    }

    /// <summary>A sealed, completed root 2D-section run at the receipt case's conditions with the given section bytes and coefficients.</summary>
    private static CfdRunRecord SectionRecord(WorkbenchController controller, string datBlake3, double cl, double cd, double wallMs,
        double? cpuSeconds = null, bool converged = true, double twistDeg = 0.0)
    {
        var snap = controller.ActiveSession.Snapshot();
        string runId = Guid.NewGuid().ToString("D");
        var t = DateTimeOffset.UtcNow;
        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(runId, t)];
        foreach (var state in new[] { CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.MeshGate, CfdRunState.Solving, CfdRunState.Harvesting,
                     converged ? CfdRunState.Completed : CfdRunState.CompletedResidualNotMet })
            events = CfdRunStateMachine.AppendEvent(events, state, t);
        var residuals = new ResidualSummary(9.94e-6, cl, cd, 0.0, 1.21e-4, 2.77e-6, 1e-3, 2e-4, 200, 0, RanToIterationLimit: false, CriterionMet: converged);
        var gate = new MeshGateResult(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1.0, 1.0, [], 0.92, 0.92, false, []);
        var inputs = new RunInputs(snap.AcceptedId, snap.SurfaceHash, [new string('a', 64)], "cfdw-cv/2", "rule-a/1");
        var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
        var op = OperatingPoints.Custom(7.0, 3.0, 0.5);
        string caseModelHash = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(runId));
        string key = CfdRunRecords.ComputeRunKey(inputs, water, op, CfdCaseModels.OpenFoamPin, caseModelHash);
        return CfdRunRecords.Seal(new CfdRunRecord(
            runId, null, null, 0, key, "", caseModelHash, new string('c', 64),
            CfdCaseModels.OpenFoamPin, inputs, water, op,
            new RunReference(0.12 * 0.012, 0.012, 0.12, "root-le", "x-aft,y-stbd,z-up"),
            gate, residuals, new CfdRunResources(75_078, 1, wallMs, cpuSeconds, null), null, events,
            new CfdSectionSummary("Root", 0.0, 0.12, 0.012, twistDeg, datBlake3, CfdCaseModels.SectionRecipe)));
    }

    private static void Click(Button button) =>
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

/// <summary>A factory that refuses with a fixed reason, or hands out one stub substrate. Counts its calls.</summary>
internal sealed class StubSubstrateFactory : ICfdRunSubstrateFactory
{
    private readonly ICfdRunSubstrate? substrate;
    private readonly CfdSubstrateRefusal? refusal;

    public StubSubstrateFactory(CfdSubstrateRefusal refusal) => this.refusal = refusal;
    public StubSubstrateFactory(ICfdRunSubstrate substrate) => this.substrate = substrate;

    public int CreateCalls { get; private set; }

    /// <summary>The line retention wrote when this start trimmed earlier runs (Ruling 333 D6); null: it trimmed none.</summary>
    public string? RetentionNote { get; init; }

    public CfdSubstrateRefusal? Qualify() => refusal;

    public CfdSubstrateChoice Create()
    {
        CreateCalls++;
        return new CfdSubstrateChoice(substrate, "stub-distro", refusal, RetentionNote);
    }
}

/// <summary>
/// The Desktop harness's default factory unless a live flag is set (CFD-TEST-REAL-SOLVER): readiness is read as the product reads it,
/// with no process started, and a run fails its check. A Studio check that answered y once started this computer's solver.
/// </summary>
internal sealed class NoRealSolverFactory : ICfdRunSubstrateFactory
{
    public const string Message = "A check reached this computer's solver: give the controller a stub CfdSubstrateFactory before it runs anything.";
    private readonly LocalCfdRunSubstrateFactory product = new();
    public static bool LiveRunsAllowed => new[] { "CFDW_LIVE_WSL_SMOKE", "CFDW_LIVE_WSL_WING", "CFDW_LIVE_WSL_STUDIO" }
        .Any(name => Environment.GetEnvironmentVariable(name) == "1");
    public CfdSubstrateRefusal? Qualify() => product.Qualify();
    public CfdSubstrateChoice Create() => throw new InvalidOperationException(Message);
}

/// <summary>A factory whose Create throws, as a substrate that cannot be built for a reason no refusal names.</summary>
internal sealed class ThrowingSubstrateFactory : ICfdRunSubstrateFactory
{
    public const string Message = "stub: the runs folder cannot be created";
    public CfdSubstrateRefusal? Qualify() => null;
    public CfdSubstrateChoice Create() => throw new IOException(Message);
}

/// <summary>The staging stub, held at its first solver step until <see cref="Release"/> completes or the run is cancelled.</summary>
internal sealed class GatedStagingSubstrate(string? runsRoot = null) : ICfdRunSubstrate
{
    public string? DistroName => "fake-distro";
    private readonly StagingStubSubstrate inner = new() { RunsRoot = runsRoot };
    public string? RunsRoot => runsRoot;
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Set: the run's cancel is held until it completes, as a solver that takes its time to die.</summary>
    public TaskCompletionSource? CancelGate { get; set; }
    public TaskCompletionSource Cancelling { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct) =>
        inner.StageCaseAsync(model, files, ct);

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct) => inner.StageCaseAsync(model, files, binaryFiles, ct);

    public async Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        Entered.TrySetResult();
        try { await Release.Task.WaitAsync(ct); }
        catch (OperationCanceledException) { return new SubstrateProcessResult(-1, "", "", Cancelled: true, TimedOut: false, DurationMs: 1); }   // as the WSL substrate reports it
        return await inner.ExecuteStepAsync(request, ct);
    }

    public async Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct)
    {
        Cancelling.TrySetResult();
        if (CancelGate is { } gate) await gate.Task.WaitAsync(ct);
        return await inner.CancelRunAsync(runKey, boundedWait, ct);
    }

    public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) => inner.ScanOrphansAsync(runKey, ct);
}

/// <summary>Records what the pipeline stages, then fails the mesh step: the run ends sealed and Failed without a solver.</summary>
internal sealed class StagingStubSubstrate : ICfdRunSubstrate
{
    public string? DistroName => "fake-distro";
    public List<string> StagedBinary { get; } = [];
    public bool MeshCalled { get; private set; }

    /// <summary>Set: the runs go through the start gate of this folder, as the product's do (FR-212).</summary>
    public string? RunsRoot { get; init; }

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files, CancellationToken ct)
    {
        // The run log needs the run's own folder, named by its key, as the product stages it.
        string run = Path.Combine(RunsRoot ?? TestTemp.NewDirectory("staging-stub-"), Guid.NewGuid().ToString("N"), "runs", model.ComputeCaseKey());
        string folder = Directory.CreateDirectory(run).FullName;
        return Task.FromResult(new SubstrateStageResult(true, folder, folder, "controlDict", new string('a', 64)));
    }

    public Task<SubstrateStageResult> StageCaseAsync(TypedCaseModel model, IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, byte[]> binaryFiles, CancellationToken ct)
    {
        StagedBinary.AddRange(binaryFiles.Keys);
        return StageCaseAsync(model, files, ct);
    }

    public Task<SubstrateProcessResult> ExecuteStepAsync(SubstrateStepRequest request, CancellationToken ct)
    {
        if (request.Step == SubstrateStepKind.Mesh) MeshCalled = true;
        return Task.FromResult(new SubstrateProcessResult(ExitCode: 1, "", "stub: no solver", false, false, 15));
    }

    public Task<SubstrateCancelResult> CancelRunAsync(string runKey, TimeSpan boundedWait, CancellationToken ct) =>
        Task.FromResult(new SubstrateCancelResult(true, false, 1, new OrphanScanResult(runKey, [])));

    public Task<OrphanScanResult> ScanOrphansAsync(string runKey, CancellationToken ct) =>
        Task.FromResult(new OrphanScanResult(runKey, []));
}
