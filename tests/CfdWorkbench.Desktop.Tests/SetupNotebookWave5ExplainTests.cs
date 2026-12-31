using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Notebook;
using CfdWorkbench.Desktop.Setup;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 5 Track T3 tests covering Area 1 Setup and Area 7 AI Notebook:
/// seamless bi-directional handoffs via <see cref="ShellHost"/>, 3-way Revision / Candidate vs Prompt Goal
/// scorecard comparison, universal terminal <see cref="AiNextActionsBar"/>, offline <see cref="ExplainFlyoutButton"/>
/// cards with live foil context, and 100% interactive tooltip + <c>AutomationProperties.Name</c> + LAB copy hygiene.
/// </summary>
public static class SetupNotebookWave5ExplainTests
{
    public static void Run()
    {
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_Handoffs_SwitchStudioAnalysisAndExperiment", CheckSeamlessHandoffs);
        DesktopChecks.Check("Wave5T3_NotebookScorecard_ThreeWayRevisionVsPromptGoal_Comparison", CheckThreeWayGoalScorecard);
        DesktopChecks.Check("TvR2_NotebookScorecard_DrawsNoPassWithoutATargetOrALoad", CheckScorecardWords);
        DesktopChecks.Check("TvR2_NotebookCandidate_TakeoffIsAnEstimateNotTheGoal", CheckCandidateTakeoff);
        DesktopChecks.Check("TvR2_NotebookChart_HasNoBandForAMissingSide", CheckCandidateBand);
        DesktopChecks.Check("TvR2_NotebookLiveWing_ItsOwnSizesAreNoGoal", CheckLiveWingGoals);
        DesktopChecks.Check("TvR2_NotebookOldGlide_IsNotShown", CheckOldGlideOnScreen);
        DesktopChecks.Check("TvR2_NotebookOldCriticalSpeed_DecidesNothing", CheckOldCriticalSpeedDecidesNothing);
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_UniversalAiNextActionsBar_AllTerminalStates", CheckUniversalNextActionsBars);
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_OfflineExplainFlyoutCards_AndLiveContext", CheckOfflineExplainFlyouts);
        DesktopChecks.Check("Wave5T3_SetupAndNotebook_100PercentTooltips_AutomationNames_AndLab01Clean", CheckTooltipsAutomationAndCopyHygiene);
    }

    private static void CheckSeamlessHandoffs()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
            controller.EnterSetup();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            var setupStudioBtn = setupView.FindControl<Button>("SetupOpenStudioButton")
                ?? throw new InvalidOperationException("SetupOpenStudioButton missing from SetupWorkspaceView");
            var setupAnalysisBtn = setupView.FindControl<Button>("SetupEvaluateAnalysisButton")
                ?? throw new InvalidOperationException("SetupEvaluateAnalysisButton missing from SetupWorkspaceView");

            setupStudioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(host.IsStudioActive, "SetupOpenStudioButton did not switch ShellHost to CFD Studio");

            host.SwitchToManualArea(WorkbenchArea.Setup);
            WaitIdle(controller, window);
            Require(!host.IsStudioActive && controller.ActiveArea == WorkbenchArea.Setup, "Failed to return to Setup");

            setupAnalysisBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(!host.IsStudioActive && controller.ActiveArea == WorkbenchArea.Analysis,
                $"SetupEvaluateAnalysisButton did not switch to Analysis (area={controller.ActiveArea})");

            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            var nbStudioBtn = notebookView.FindControl<Button>("NotebookOpenStudioButton")
                ?? throw new InvalidOperationException("NotebookOpenStudioButton missing from NotebookWorkspaceView");
            var nbSweepsBtn = notebookView.FindControl<Button>("NotebookOpenSweepsButton")
                ?? throw new InvalidOperationException("NotebookOpenSweepsButton missing from NotebookWorkspaceView");

            nbStudioBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(host.IsStudioActive, "NotebookOpenStudioButton did not switch ShellHost to CFD Studio");

            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            nbSweepsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(!host.IsStudioActive && controller.ActiveArea == WorkbenchArea.Experiment,
                $"NotebookOpenSweepsButton did not switch to Experiment (area={controller.ActiveArea})");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckThreeWayGoalScorecard()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);

            var notebookView = host.ModelView.NotebookView;
            notebookView.ApplyPreviewState(NotebookWorkspaceState.Overflow);
            notebookView.SelectTab(NotebookWorkspaceView.TabScorecard);
            WaitIdle(controller, window);

            var scorecard = notebookView.FindControl<NotebookScorecardView>("ScorecardTabPanel")
                ?? throw new InvalidOperationException("ScorecardTabPanel missing");
            var revA = scorecard.FindControl<ComboBox>("RevAPicker")
                ?? throw new InvalidOperationException("RevAPicker missing");
            var revB = scorecard.FindControl<ComboBox>("RevBPicker")
                ?? throw new InvalidOperationException("RevBPicker missing");
            var revC = scorecard.FindControl<ComboBox>("RevCPicker")
                ?? throw new InvalidOperationException("RevCPicker missing");
            var summary = scorecard.FindControl<TextBlock>("GoalCompareSummaryText")
                ?? throw new InvalidOperationException("GoalCompareSummaryText missing");
            var rowsPanel = scorecard.FindControl<StackPanel>("GoalCompareRowsPanel")
                ?? throw new InvalidOperationException("GoalCompareRowsPanel missing");

            Require(scorecard.ClauseCount >= 4, $"Existing RequirementScorecard clauses must stay intact (got {scorecard.ClauseCount})");
            Require(scorecard.CurrentGoalComparisonReport is not null, "3-way goal comparison report must populate");
            Require(scorecard.CurrentGoalComparisonReport!.RevisionLabels.Count == 3,
                $"Expected 3 revisions compared in Overflow state, got {scorecard.CurrentGoalComparisonReport.RevisionLabels.Count}");
            Require(scorecard.GoalCompareRowCount >= 5, $"Expected >= 5 comparison rows, got {scorecard.GoalCompareRowCount}");
            Require(rowsPanel.Children.Count >= 6, $"Expected header + >=5 rendered comparison rows, got {rowsPanel.Children.Count}");
            Require(summary.Text?.Contains("Compared ", StringComparison.Ordinal) == true &&
                    summary.Text.Contains("top-ranked", StringComparison.Ordinal),
                $"Plain-English goal summary missing expected comparison wording: '{summary.Text}'");

            var renderedTexts = rowsPanel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
            Require(renderedTexts.Any(t => t is "Met" or "Tight margin" or "Gap"),
                "3-way scorecard must render Met / Tight margin / Gap status chips");

            // Change Rev C picker to a different candidate and confirm live re-evaluation
            revC.SelectedIndex = 4;
            WaitIdle(controller, window);
            Require(scorecard.CurrentGoalComparisonReport is not null &&
                    scorecard.CurrentGoalComparisonReport.RevisionLabels.Count == 3,
                "Updating RevCPicker must re-evaluate 3-way comparison cleanly");

            // Also verify accepted document revisions (r1, r2, r3) from AuthoringSession populate cleanly
            controller.Setup.SelectPurpose("wingfoil-race");
            controller.Setup.SetFlaggedAcknowledged(true);
            controller.Setup.SeedDesign();
            DesktopChecks.PumpToCompletion(controller.ApplySpanAsync("1040"), "r2 span edit", TimeSpan.FromSeconds(10));
            DesktopChecks.PumpToCompletion(controller.ApplySpanAsync("980"), "r3 span edit", TimeSpan.FromSeconds(10));

            var freshNotebook = new NotebookWorkspaceView();
            freshNotebook.Bind(controller);
            freshNotebook.SelectTab(NotebookWorkspaceView.TabScorecard);
            var freshScorecard = freshNotebook.FindControl<NotebookScorecardView>("ScorecardTabPanel")!;
            Require(freshScorecard.CurrentGoalComparisonReport is not null &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Count == 3 &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Contains("r1") &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Contains("r2") &&
                    freshScorecard.CurrentGoalComparisonReport.RevisionLabels.Contains("r3"),
                $"Expected r1/r2/r3 comparison on AuthoringSession revisions, got [{string.Join(", ", freshScorecard.CurrentGoalComparisonReport?.RevisionLabels ?? [])}]");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckScorecardWords()
    {
        // 110 kg and 15 kg of assumed gear at 10 kn on 700 cm2 need CL 1.290; the stored points are those of an old project.
        var brief = FoilReqParser.Parse("""
            foilreq "1.0" {
              brief { discipline: wingfoil-surf; skill: advanced; }
              rider { mass: 110 kg @stated; }
              water { kind: salt @stated; temp: 15 C @stated; depth_ref: 0.45 m @stated; }
              envelope { max_span: <= 840 mm hard @defaulted("live wing"); target_area: ~ 700 cm2 soft(0.9) @stated; }
              objectives { takeoff_speed: <= 10 kn high @stated; }
            }
            """).Document!;
        CandidateOperatingPointSummary Point(string id, double knots, double cl, double? ld, bool old) =>
            new(id, knots, 7.5, cl, 0.02, ld, ld, ld, 5e5, -0.98, 1.332, 1.36, 28.0, 0.0, 3.86, 5.88, false, "vlm-strip/1" + (old ? "" : CandidateOperatingPointSummary.TrefftzDragMark), null, 1.0);
        CandidateIterationRecord Candidate(int ordinal, bool old) => NotebookRecords.CreateCandidateRecord(ordinal, "00000000-0000-0000-0000-000000000001",
            new CandidateIntentDelta(new string('0', 64), 0.84, 0.07, 0.4, 0.11, 0, 0, 0, "cfdw-surf-118", "cfdw-surf-105", []),
            new string('0', 64), nameof(GeometryStatus.Certified), null, [Point("takeoff", 10, 0.84, 20, old), Point("glide", 15, 0.40, 24.6, old), Point("steep_drop", 24, 0.27, 17, old)]);

        var view = new NotebookScorecardView();
        var window = new Window { Content = view, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            var second = Candidate(2, old: false);
            view.Bind(RequirementScorecard.Evaluate(brief, second.ReqVersionId, second, Candidate(1, old: true)), "", "v1");
            var wing = new RevisionSnapshotInput("r1", "", 840, 700, 10.08, 130, 52, 11, CruiseGlideLd: 3, TakeoffSpeedKnots: 11.7);
            view.BindGoalComparison(RevisionGoalTargets.FromFoilReq1(brief), [wing, wing with { RevisionLabel = "r2", CruiseGlideLd = 30 }]);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            string[] drawn = [.. view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "")];
            string all = string.Join("\n", drawn);
            Require(!drawn.Contains("Pass"), "A row of a wing that cannot take off reads Pass: " + all);
            foreach (string words in new[] { "CL 1.290, beyond the lift method, which ends at 1.0, needed to carry 1226 N at 10.0 kn (assumed: 15 kg of gear)", "CL needed <= 0.95", "<= 840.0 mm (default)",
                "Wing-only L/D 24.6 at 15.0 kn; not trimmed, the lift is 0.70 times the load", "Takeoff speed estimate (assumes a lift coefficient of 0.88, the same for every wing: this row compares area and load only)", "<= 10.0 kn" })
                Require(drawn.Contains(words), $"Missing '{words}' in: {all}");
            Require(drawn.Count(t => t == "No target stated") == 3, "The glide clause, the taper row and the L/D row name no target: " + all);
            Require(!all.Contains("\u0394Takeoff", StringComparison.Ordinal), "The comparison shows the difference of two goals as a takeoff change: " + all);
            Require(all.Contains(" \u00b7 Wing-only L/D of v1: Not assessed: it left out the induced drag", StringComparison.Ordinal), "The comparison is silent on the old L/D: " + all);
            // Of all goal rows only the area has a target that is met.
            Require(drawn.Contains("r1 (1 met \u00b7 1 gap)") && drawn.Contains("r2 (1 met \u00b7 1 gap)"), "Counts hold rows without a target: " + all);
        }
        finally
        {
            window.Close();
        }
    }

    private static CandidateIterationRecord StoredCandidate(double area, double? ncrit2, bool old = false)
    {
        CandidateOperatingPointSummary Point(string id, double knots) =>
            new(id, knots, 5, 0.8, 0.03, 20, ncrit2, 21, 5e5, null, null, null, null, 0.0, null, null, true, old ? "vlm-strip/1" : "vlm-strip/1" + CandidateOperatingPointSummary.TrefftzDragMark, null, 1.0);
        return NotebookRecords.CreateCandidateRecord(1, "00000000-0000-0000-0000-000000000001",
            new CandidateIntentDelta(new string('0', 64), 0.84, area, 0.4, 0.11, 0, 0, 0, "cfdw-surf-118", "cfdw-surf-105", []),
            new string('0', 64), nameof(GeometryStatus.Certified), null, [Point("takeoff", 10), Point("glide", 15)]);
    }

    private static void CheckCandidateTakeoff()
    {
        double? small = NotebookWorkspaceView.SnapshotFromCandidate(StoredCandidate(0.07, 19), 980.665, null).TakeoffSpeedKnots;
        double? large = NotebookWorkspaceView.SnapshotFromCandidate(StoredCandidate(0.14, 19), 980.665, null).TakeoffSpeedKnots;
        Require(small / large is { } ratio && Math.Abs(ratio - Math.Sqrt(2)) < 1e-9, $"Twice the area has the same takeoff speed: {small} and {large} kn");
        Require(NotebookWorkspaceView.SnapshotFromCandidate(StoredCandidate(0.07, 19), null, null).TakeoffSpeedKnots is null, "A takeoff speed without a load");
    }

    private static void CheckCandidateBand()
    {
        foreach (var (ncrit2, bands) in new[] { ((double?)19, 1), (null, 0) })
        {
            var series = new List<SweepCurveSeries>();
            NotebookWorkspaceView.AddCandidatePolarSeries(StoredCandidate(0.07, ncrit2), 0, UnitPreferences.ScientificLegacy(Units.Metric), series, []);
            Require(series.Single().BandUpperSegments.Count == bands, $"L/D at Ncrit 2 '{ncrit2}': {series.Single().BandUpperSegments.Count} bands drawn");
        }
    }

    private static void CheckLiveWingGoals()
    {
        using var controller = new WorkbenchController();
        DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "open example", TimeSpan.FromSeconds(15));
        var notebook = new NotebookWorkspaceView();
        var window = new Window { Content = notebook, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            // A session without a requirement: only then does the notebook make a brief from the open wing.
            notebook.BindSession(new NotebookSessionRecord("s", "", DateTimeOffset.UnixEpoch, [], [], [], [], ""));
            notebook.Bind(controller);
            notebook.SelectTab(NotebookWorkspaceView.TabScorecard);
            WaitIdle(controller, window);
            string[] drawn = [.. notebook.FindControl<NotebookScorecardView>("ScorecardTabPanel")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];
            foreach (string label in new[] { "Max span", "Aspect ratio" })
            {
                int at = Array.IndexOf(drawn, label);
                Require(at >= 0 && drawn[at + 1].EndsWith("(default)", StringComparison.Ordinal) && !drawn[(at + 1)..(at + 4)].Contains("Pass"),
                    $"The open wing's own '{label}' reads as a goal: {(at < 0 ? string.Join(" | ", drawn) : string.Join(" | ", drawn[at..(at + 4)]))}");
            }
        }
        finally { window.Close(); }
    }

    private static void CheckOldGlideOnScreen()
    {
        const string words = "Not assessed: it left out the induced drag";
        var candidate = StoredCandidate(0.07, 19, old: true);
        Require(NotebookWorkspaceView.SnapshotFromCandidate(candidate, 980.665, null) is { CruiseGlideLd: null, CruiseGlideNotAssessed: words }, "The goal row reads the old L/D");
        var brief = FoilReqParser.Parse("""foilreq "1.0" { brief { discipline: wingfoil-surf; skill: advanced; } rider { mass: 85 kg @stated; } water { kind: salt @stated; temp: 15 C @stated; depth_ref: 0.45 m @stated; } envelope { max_span: <= 840 mm hard @stated; } }""").Document!;
        var requirement = NotebookRecords.CreateRequirementVersion(brief, "v1");
        var answer = new NotebookTurnRecord("t", DateTimeOffset.UnixEpoch, "ai-translation", requirement.ReqVersionId, candidate.CandidateId, ["The wing glides at 20.0."]);
        var notebook = new NotebookWorkspaceView();
        var window = new Window { Content = notebook, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            notebook.BindSession(new NotebookSessionRecord("s", "", DateTimeOffset.UnixEpoch, [requirement], [answer], [candidate], [], ""));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            string[] texts = [.. notebook.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];
            string all = string.Join(" | ", texts.Where(t => t.Length > 0));
            Require(notebook.FindControl<TextBlock>("MetricLdText")!.Text == "Not assessed", "The metric strip reads the old L/D: " + notebook.FindControl<TextBlock>("MetricLdText")!.Text);
            Require(!all.Contains("glides at 20.0", StringComparison.Ordinal) && all.Contains(NotebookRecords.AnswerFromLeftOutDrag, StringComparison.Ordinal), "The old answer is repeated: " + all);
            var chart = notebook.FindControl<CfdWorkbench.Desktop.Sweeps.PerformanceCurveChart>("NotebookPerformanceChart")!;
            Require(chart.ChartData is { Series.Count: 0, UnavailableReason: words }, "The chart draws the old L/D, or does not say why not: " + chart.ChartData?.UnavailableReason);
        }
        finally { window.Close(); }
    }

    // The drop point of an old project: the lift is 1.22 times the load, and its critical speed is 4.8 % too high.
    private static void CheckOldCriticalSpeedDecidesNothing()
    {
        const string mark = "not trimmed, the lift is 1.22 times the load";
        var brief = FoilReqParser.Parse("""foilreq "1.0" { brief { discipline: wingfoil-surf; skill: advanced; } rider { mass: 85 kg @stated; } water { kind: salt @stated; temp: 15 C @stated; depth_ref: 0.45 m @stated; } envelope { max_span: <= 900 mm hard @stated; } objectives { drop_speed: >= 24 kn high @stated; } }""").Document!;
        var requirement = NotebookRecords.CreateRequirementVersion(brief, "v1");
        CandidateIterationRecord Candidate(string id, double cl) => NotebookRecords.CreateCandidateRecord(1, requirement.ReqVersionId,
            new CandidateIntentDelta(new string('0', 64), 0.84, 0.07, 0.4, 0.11, 0, 0, 0, "cfdw-surf-118", "cfdw-surf-105", []),
            new string('0', 64), nameof(GeometryStatus.Certified), null,
            [new("steep_drop", 24, 0, cl, 0, null, null, null, 8.6e5, -0.5, 1.02, 2.04, 34.3, 0.0, 4.0, 5.88, false, "cfdw.vlm-strip/1.4.0+PanelMethod200p", null, 1.0)], candidateId: id);

        var notebook = new NotebookWorkspaceView();
        var window = new Window { Content = notebook, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            notebook.BindSession(new NotebookSessionRecord("s", "", DateTimeOffset.UnixEpoch, [requirement], [], [Candidate("v2", 0.1791), Candidate("v1", 0.2185)], [], ""));
            notebook.SelectTab(NotebookWorkspaceView.TabScorecard);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var report = notebook.FindControl<NotebookScorecardView>("ScorecardTabPanel")!.CurrentGoalComparisonReport!;
            string row = string.Join(" | ", report.Rows.Single(r => r.MetricId == "vcrit_kn").Cells.Select(c => $"{c.RevisionLabel} {c.FormattedValue} {c.Status}"));
            Require(row == $"v2 34.3 kn Met | v1 34.3 kn; {mark} Informational", "The goal row judges an old critical speed: " + row);
            Require(report.PlainEnglishSummary.Contains("v2 is top-ranked", StringComparison.Ordinal), "An old critical speed ranks: " + report.PlainEnglishSummary);
            string[] drawn = [.. notebook.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];
            Require(drawn.Contains($"34.3 kn; {mark}"), "The goal row does not say why: " + string.Join(" | ", drawn));
            var strip = notebook.FindControl<TextBlock>("MetricVCritText")!;
            Require(strip.Text == "Not assessed" && ToolTip.GetTip(strip) is string tip && tip.Contains(mark, StringComparison.Ordinal), $"The metric strip shows an old critical speed: {strip.Text} ({ToolTip.GetTip(strip)})");
            string live = notebook.FindControl<NotebookScorecardView>("ScorecardTabPanel")!.FindControl<ExplainFlyoutButton>("ExplainGoalScorecardButton")!.LiveContextProvider!()!;
            Require(live.EndsWith($"V_crit 34.3 kn ({mark})", StringComparison.Ordinal), "The live context is silent on the trim: " + live);
        }
        finally { window.Close(); }
    }

    private static void CheckUniversalNextActionsBars()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            controller.EnterSetup();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            var setupBar = setupView.FindControl<AiNextActionsBar>("SetupAiNextActionsBar")
                ?? throw new InvalidOperationException("SetupAiNextActionsBar missing");

            // Default no-key state renders Next actions bar
            Require(setupBar.IsVisible && setupBar.ActionButtons.Count >= 3,
                $"SetupAiNextActionsBar must render in no-key state (visible={setupBar.IsVisible}, buttons={setupBar.ActionButtons.Count})");
            Require(Lab01CopyLint.CheckText("Next actions " + (setupBar.Diagnosis ?? "")).Passed,
                $"SetupAiNextActionsBar diagnosis failed LAB copy lint: '{setupBar.Diagnosis}'");

            // Completed and refused terminal states
            foreach (string kind in new[] { "completed", "refused", "failed", "blocked" })
            {
                setupView.BindAiTerminalNextActions(hasKey: true, terminalKind: kind, diagnosis: $"Terminal {kind} state check.");
                WaitIdle(controller, window);
                Require(setupBar.IsVisible && setupBar.ActionButtons.Count >= 3,
                    $"SetupAiNextActionsBar missing actions for terminal state '{kind}'");
            }

            // Clicking Switch to CFD Studio action inside SetupAiNextActionsBar navigates to Studio
            var studioActionBtn = setupBar.ActionButtons.FirstOrDefault(b => Equals(b.Content, "Switch to CFD Studio"))
                ?? throw new InvalidOperationException("Switch to CFD Studio action missing from SetupAiNextActionsBar");
            studioActionBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(host.IsStudioActive, "Clicking Switch to CFD Studio in SetupAiNextActionsBar did not switch to Studio");

            // Notebook AiNextActionsBar across terminal states + cleared while Simulating
            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            var nbBar = notebookView.FindControl<AiNextActionsBar>("NotebookAiNextActionsBar")
                ?? throw new InvalidOperationException("NotebookAiNextActionsBar missing");

            notebookView.ApplyPreviewState(NotebookWorkspaceState.Simulating);
            WaitIdle(controller, window);
            Require(!nbBar.IsVisible, "NotebookAiNextActionsBar should stay hidden while Simulating");

            foreach (var state in new[]
            {
                NotebookWorkspaceState.NoKey,
                NotebookWorkspaceState.Empty,
                NotebookWorkspaceState.Grill,
                NotebookWorkspaceState.Refused,
                NotebookWorkspaceState.Iterated,
                NotebookWorkspaceState.Overflow
            })
            {
                notebookView.ApplyPreviewState(state);
                WaitIdle(controller, window);
                Require(nbBar.IsVisible && nbBar.ActionButtons.Count >= 3,
                    $"NotebookAiNextActionsBar must render >= 3 actions in state {state} (visible={nbBar.IsVisible}, count={nbBar.ActionButtons.Count})");
                Require(Lab01CopyLint.CheckText("Next actions " + (nbBar.Diagnosis ?? "")).Passed,
                    $"NotebookAiNextActionsBar diagnosis failed LAB copy lint in {state}: '{nbBar.Diagnosis}'");
            }

            // Clicking Compare 3 revisions on Scorecard action switches Notebook to TabScorecard
            notebookView.SelectTab(NotebookWorkspaceView.TabSection);
            WaitIdle(controller, window);
            var compareBtn = nbBar.ActionButtons.FirstOrDefault(b => Equals(b.Content, "Compare 3 revisions on Scorecard"))
                ?? throw new InvalidOperationException("Compare 3 revisions on Scorecard action missing from NotebookAiNextActionsBar");
            compareBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitIdle(controller, window);
            Require(notebookView.ActiveTabIndex == NotebookWorkspaceView.TabScorecard,
                "Clicking Compare 3 revisions on Scorecard did not switch to TabScorecard");
        }
        finally
        {
            window.Close();
        }
    }

    private static void CheckOfflineExplainFlyouts()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();
            controller.EnterSetup();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            string[] expectedSetupTopics =
            [
                "setup.soft-targets",
                "cad.aspect-ratio",
                "setup.rider-system-load",
                "setup.water-properties",
                "setup.submergence-depth",
                "setup.froude-depth-number",
                "setup.speed-envelope-vs-trim",
                "setup.class-rules-drc"
            ];

            var setupExplainers = setupView.GetLogicalDescendants().OfType<ExplainFlyoutButton>().ToArray();
            foreach (string topicId in expectedSetupTopics)
            {
                var btn = setupExplainers.FirstOrDefault(b => string.Equals(b.TopicId, topicId, StringComparison.Ordinal))
                    ?? throw new InvalidOperationException($"SetupWorkspaceView missing ExplainFlyoutButton for topic '{topicId}'");
                VerifyExplainCard(btn, expectLiveContext: true, $"Setup/{topicId}");
            }

            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            notebookView.ApplyPreviewState(NotebookWorkspaceState.Iterated);
            WaitIdle(controller, window);

            string[] expectedNotebookTopics =
            [
                "setup.soft-targets",
                "workflow.proof-gates",
                "hydro.multi-point-optimizer",
                "scorecard.goal-status"
            ];

            var nbExplainers = notebookView.GetLogicalDescendants().OfType<ExplainFlyoutButton>().ToArray();
            foreach (string topicId in expectedNotebookTopics)
            {
                var btn = nbExplainers.FirstOrDefault(b => string.Equals(b.TopicId, topicId, StringComparison.Ordinal))
                    ?? throw new InvalidOperationException($"NotebookWorkspaceView missing ExplainFlyoutButton for topic '{topicId}'");
                VerifyExplainCard(btn, expectLiveContext: true, $"Notebook/{topicId}");
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void VerifyExplainCard(ExplainFlyoutButton button, bool expectLiveContext, string label)
    {
        var card = button.BuildFlyoutCard();
        var texts = card.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray();
        Require(texts.Any(t => t == "What it is"), $"{label}: missing 'What it is'");
        Require(texts.Any(t => t == "Why it matters"), $"{label}: missing 'Why it matters'");
        Require(texts.Any(t => t == "How to use it here"), $"{label}: missing 'How to use it here'");
        if (expectLiveContext)
            Require(texts.Any(t => t == "Current foil context"), $"{label}: missing 'Current foil context'");
        Require(card.GetLogicalDescendants().OfType<Button>().Any(b => b.Name == "ExplainAskAiButton"),
            $"{label}: missing 'Ask AI deeper…' button");
        foreach (string text in texts)
            Require(Lab01CopyLint.CheckText(text).Passed, $"{label}: explain card failed LAB copy lint: '{text}'");
    }

    private static void CheckTooltipsAutomationAndCopyHygiene()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 820 };
        try
        {
            window.Show();

            // 1. SetupWorkspaceView across all 3 sub-tabs including dynamic Constraints and DRC findings
            controller.EnterSetup();
            controller.Setup.SelectPurpose("wingfoil-race");
            controller.Setup.TargetAreaCm2 = 650.0;
            controller.Setup.MastLengthCm = 120.0;
            controller.Setup.RecomputePreview();
            host.RefreshPanes();
            WaitIdle(controller, window);

            var setupView = host.ModelView.SetupView;
            foreach (string tab in new[] { "brief", "goal", "checks" })
            {
                controller.Setup.SetSubTab(tab);
                WaitIdle(controller, window);
                AssertAllInteractiveControlsClean(setupView, $"Setup/{tab}");
            }

            // 2. NotebookWorkspaceView across Empty, Grill, Refused, and Iterated/Scorecard states
            host.SwitchToManualArea(WorkbenchArea.Notebook);
            WaitIdle(controller, window);
            var notebookView = host.ModelView.NotebookView;
            foreach (var state in new[]
            {
                NotebookWorkspaceState.Empty,
                NotebookWorkspaceState.NoKey,
                NotebookWorkspaceState.Grill,
                NotebookWorkspaceState.Refused,
                NotebookWorkspaceState.Iterated
            })
            {
                notebookView.ApplyPreviewState(state);
                WaitIdle(controller, window);
                AssertAllInteractiveControlsClean(notebookView, $"Notebook/{state}");
            }

            // 3. CadHandoffDialog buttons
            var activeCand = notebookView.ActiveCandidate
                ?? throw new InvalidOperationException("Iterated Notebook state must have ActiveCandidate");
            var handoffDlg = new CadHandoffDialog(activeCand, 2, "v1.4", "wingfoil-surf");
            AssertAllInteractiveControlsClean(handoffDlg, "CadHandoffDialog");
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertAllInteractiveControlsClean(Control root, string scope)
    {
        var interactive = root.GetLogicalDescendants()
            .OfType<Control>()
            .Where(c => c is Button or ToggleButton or ComboBox or TextBox or CheckBox)
            .ToArray();

        Require(interactive.Length > 0, $"{scope}: expected interactive controls");

        foreach (var ctrl in interactive)
        {
            // Skip internal template parts inside ComboBox/TextBox if any exist in logical tree
            if (ctrl.GetLogicalAncestors().Any(a => a is ComboBox or TextBox))
                continue;

            string id = ctrl.Name ?? ctrl.GetType().Name;
            string? tip = ToolTip.GetTip(ctrl) as string;
            Require(!string.IsNullOrWhiteSpace(tip), $"{scope}: control '{id}' ({ctrl.GetType().Name}) is missing ToolTip.Tip");
            Require(Lab01CopyLint.CheckText(tip!).Passed, $"{scope}: control '{id}' tooltip failed LAB copy lint: '{tip}'");

            if (ctrl is Button btn)
            {
                string? autoName = AutomationProperties.GetName(btn);
                Require(!string.IsNullOrWhiteSpace(autoName), $"{scope}: Button '{id}' is missing AutomationProperties.Name");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
