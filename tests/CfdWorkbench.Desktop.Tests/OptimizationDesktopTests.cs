using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Sweeps;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Area 4 Optimization Loop real-display Desktop tests (T-OPT-09, T-OPT-10 in docs/design/local-optimization.md §5):
/// 4. Optimize sub-tab alongside intact Sweep sub-tabs, ZERO Run button in SetupPanel (XS-03 / UX-17),
/// Light/Dark/HighContrast clean render, 0 LAB-01 forbidden claims, and end-to-end Queue -&gt; Run -&gt;
/// Pareto + Parallel Coords + Table Twin + Candidate Provenance -&gt; Accept into CAD + Undo.
/// </summary>
public static class OptimizationDesktopTests
{
    private static readonly string[] Lab01Forbidden =
    [
        "cavitation-free", "ventilation-safe", "validated", "optimized", "best", "recommended", "certified"
    ];

    public static void Run()
    {
        DesktopChecks.Check("Desktop_Optimize_NoRunInSetup_Refusals_Themes_Lab01Clean", T_Opt09_StructureRefusalsAndLab01);
        DesktopChecks.Check("Desktop_Optimize_QueueRunParetoParallelAndAcceptIntoCad", T_Opt10_EndToEndParetoAndAccept);
        DesktopChecks.Check("Optimization_FR182_StatedRootBendingLimit_DistinctFromDefault_RefusesInvalidAndEstimator", T_Opt182_StatedRootBendingLimit);
        DesktopChecks.Check("Optimization_FR204_RunLine_SpeaksForTheSelectedRecord", T_Fr204_RunLineOfTheSelectedRecord);
        DesktopChecks.Check("Optimization_FR204_ExperimentPicker_TakesAChoice", T_Fr204_ExperimentPicker);
        DesktopChecks.Check("Optimization_FR204_TypedLimit_StaysWithItsProject", T_Fr204_LimitOfTheNextProject);
        DesktopChecks.Check("Optimization_FR204_StatedLimit_TypedRefusedQueued_AndCountsShownApart", T_Fr204_StatedLimitAndCounts);
    }

    private static void T_Opt09_StructureRefusalsAndLab01()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var controller = new WorkbenchController(analysisMethod: method);
        OpenExample(controller);
        controller.EnterSweeps();
        controller.Sweeps.SetSubTab(SweepSubTab.Optimize);

        var sweepsView = new SweepsWorkspaceView();
        sweepsView.Bind(controller.Sweeps);
        var window = new Window { Width = 1280, Height = 820, Content = sweepsView };
        try
        {
            window.Show();
            Flush();

            // Verify existing 3 Sweep sub-tabs remain intact alongside 4. Optimize.
            Require((string?)sweepsView.FindControl<ToggleButton>("SubTabSetupButton")!.Content == "1. Sweep setup", "1. Sweep setup intact");
            Require((string?)sweepsView.FindControl<ToggleButton>("SubTabRunButton")!.Content == "2. Local queue", "2. Local queue intact");
            Require((string?)sweepsView.FindControl<ToggleButton>("SubTabResultsButton")!.Content == "3. Polars", "3. Polars intact");
            Require((string?)sweepsView.FindControl<ToggleButton>("SubTabOptimizeButton")!.Content == "4. Optimize", "4. Optimize present");

            var optView = sweepsView.Optimize;
            Require(optView.IsVisible, "OptimizeWorkspaceView visible on sub-tab 4");

            // XS-03 / UX-17: SetupPanel MUST contain ZERO Run/Start/Execute buttons.
            var setupPanel = optView.FindControl<Grid>("SetupPanel")!;
            foreach (var btn in setupPanel.GetLogicalDescendants().OfType<Button>())
            {
                string label = btn.Content?.ToString() ?? "";
                Require(!label.StartsWith("Run", StringComparison.OrdinalIgnoreCase) &&
                        !label.Contains("Start", StringComparison.OrdinalIgnoreCase) &&
                        !label.Contains("Execute", StringComparison.OrdinalIgnoreCase),
                    $"XS-03 violation: SetupPanel button '{label}'");
            }

            // Trigger single-point refusal & verify exact A5.9 string + Queue disabled.
            controller.Sweeps.NewOptimizationDraft();
            controller.Sweeps.OptSinglePointMode = true;
            controller.Sweeps.RefreshOptimizationPreview();
            optView.Refresh();
            Flush();
            Require(optView.FindControl<Border>("OptRefusalBanner")!.IsVisible, "single-point refusal banner visible");
            Require(optView.FindControl<TextBlock>("OptRefusalText")!.Text == OptimizationCopy.SinglePointRefusal, "exact A5.9 refusal in UI");
            Require(!optView.FindControl<Button>("QueueOptimizeButton")!.IsEnabled, "Queue disabled on single-point");

            // Trigger unfrozen thickness without proxy refusal.
            controller.Sweeps.OptSinglePointMode = false;
            controller.Sweeps.OptUnfreezeThickness = true;
            controller.Sweeps.OptIncludeRootBendingProxy = false;
            controller.Sweeps.RefreshOptimizationPreview();
            optView.Refresh();
            Flush();
            Require(optView.FindControl<TextBlock>("OptRefusalText")!.Text == OptimizationCopy.FrozenThicknessRefusal, "exact A5.9 thickness refusal in UI");

            // Render across Light, Dark, HighContrast and verify 0 LAB-01 forbidden claims.
            controller.Sweeps.OptUnfreezeThickness = false;
            controller.Sweeps.RefreshOptimizationPreview();
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark, NativeReviewThemes.HighContrast })
            {
                window.RequestedThemeVariant = theme;
                optView.Refresh();
                Flush();
                AssertNoLab01(optView);
            }
        }
        finally
        {
            window.Close();
            Flush();
        }
    }

    private static void T_Opt10_EndToEndParetoAndAccept()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var controller = new WorkbenchController(analysisMethod: method);
        OpenExample(controller);
        string initialAccepted = controller.ActiveSession.Snapshot().AcceptedId;
        controller.EnterSweeps();
        controller.Sweeps.SetSubTab(SweepSubTab.Optimize);

        var sweepsView = new SweepsWorkspaceView();
        sweepsView.Bind(controller.Sweeps);
        var window = new Window { Width = 1280, Height = 820, Content = sweepsView };
        try
        {
            window.Show();
            Flush();

            var optView = sweepsView.Optimize;
            controller.Sweeps.NewOptimizationDraft();
            controller.Sweeps.OptTier = SweepRecords.TierEstimator;
            controller.Sweeps.OptMaxEvaluations = 8;
            controller.Sweeps.OptSeed = 42;
            controller.Sweeps.RefreshOptimizationPreview();
            Require(controller.Sweeps.QueueOptimization(), "QueueOptimization succeeded");

            var outcome = WaitTask(controller.Sweeps.RunSelectedOptimizationAsync());
            Require(outcome is not null && outcome.EvaluationsRun == 8 && outcome.FeasibleCount >= 2 && outcome.CandidateCount >= 1,
                $"expected 8 evals, >=2 feasible, >=1 Pareto candidate; got evals={outcome?.EvaluationsRun}, feasible={outcome?.FeasibleCount}, cands={outcome?.CandidateCount}");
            var nonNullOutcome = outcome!;
            string baseSurface = controller.ActiveSession.Snapshot().SurfaceHash;
            Require(nonNullOutcome.Experiment.Evaluations.Any(e => e.EvaluationIndex > 0 && e.Feasible && e.SurfaceHash != baseSurface),
                "units mm example.foil optimization must produce feasible perturbed evaluations (P0-A1/P0-A2)");

            optView.SetPanelMode(OptimizePanelMode.Results);
            optView.Refresh();

            var paretoPlot = optView.FindControl<ParetoChart>("ParetoPlot")!;
            WaitForRender(window, () => paretoPlot.RenderedPointCount >= 1 && paretoPlot.RenderedFrontierCount >= 1);

            Require(paretoPlot.RenderedPointCount >= 1 && paretoPlot.RenderedFrontierCount >= 1,
                $"ParetoChart rendered points={paretoPlot.RenderedPointCount}, frontier={paretoPlot.RenderedFrontierCount}");

            // Switch to Parallel Coordinates + Table Twin and confirm both render cleanly.
            var parallelBtn = optView.FindControl<ToggleButton>("ChartParallelButton")!;
            parallelBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var twinBtn = optView.FindControl<ToggleButton>("OptTableTwinButton")!;
            twinBtn.IsChecked = true;
            twinBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: an Optimization chart toggle, outside the direct-command surfaces (entrypoints.py)

            var parallelPlot = optView.FindControl<ParallelCoordsChart>("ParallelPlot")!;
            WaitForRender(window, () => parallelPlot.IsVisible && parallelPlot.RenderedAxisCount >= 4 && parallelPlot.RenderedRowCount >= 1);
            Require(parallelPlot.IsVisible && parallelPlot.RenderedAxisCount >= 4 && parallelPlot.RenderedRowCount >= 1,
                $"ParallelCoordsChart rendered vis={parallelPlot.IsVisible} axes={parallelPlot.RenderedAxisCount} rows={parallelPlot.RenderedRowCount}");
            Require(optView.FindControl<Border>("OptTableTwinPanel")!.IsVisible, "Table Twin visible");
            AssertNoLab01(optView);

            // Accept Pareto candidate into CAD -> AcceptedId updates & single Undo restores initialAccepted.
            string candId = nonNullOutcome.Experiment.Candidates[0].CandidateId;
            string? accepted = controller.Sweeps.AcceptOptimizationCandidate(candId);
            Require(accepted is not null && accepted != initialAccepted, "Accept into CAD created new revision");
            Require(controller.ActiveSession.Snapshot().AcceptedId == accepted, "session points to accepted candidate");

            controller.ActiveSession.Undo(Guid.NewGuid().ToString("D"));
            Require(controller.ActiveSession.Snapshot().AcceptedId == initialAccepted, "single Undo restores baseline");
        }
        finally
        {
            window.Close();
            Flush();
        }
    }

    private static void AssertNoLab01(Control root)
    {
        foreach (var tb in root.GetLogicalDescendants().OfType<TextBlock>())
        {
            string text = tb.Text ?? "";
            foreach (string word in Lab01Forbidden)
            {
                if (Regex.IsMatch(text, $@"\b{Regex.Escape(word)}\b", RegexOptions.IgnoreCase))
                    throw new Exception($"LAB-01 forbidden word '{word}' rendered in OptimizeWorkspaceView: '{text}'");
            }
        }
    }

    private static void T_Opt182_StatedRootBendingLimit()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var controller = new WorkbenchController(analysisMethod: method);
        OpenExample(controller);
        controller.EnterSweeps();
        controller.Sweeps.SetSubTab(SweepSubTab.Optimize);
        var sweepsView = new SweepsWorkspaceView();
        sweepsView.Bind(controller.Sweeps);
        var window = new Window { Width = 1280, Height = 820, Content = sweepsView };
        try
        {
            window.Show();
            Flush();
            var opt = sweepsView.Optimize;
            controller.Sweeps.NewOptimizationDraft();
            controller.Sweeps.OptTier = SweepRecords.TierEstimator;
            opt.Refresh();
            Flush();
            var box = opt.FindControl<TextBox>("OptRootBendingLimitBox")!;
            Require(string.IsNullOrEmpty(box.Text), "a new draft leaves the limit box empty");
            Click(opt, "RefreshOptimizePreviewButton");
            PropertiesViewTests.WaitIdle(controller, window);
            Require(controller.Sweeps.OptPreview is { CanQueue: true }, "an empty box keeps the default limit and can queue");
            Require(opt.FindControl<Button>("QueueOptimizeButton")!.IsEnabled, "Queue stays enabled for the default");
            string tier = opt.FindControl<TextBlock>("OptTierEnvelopeText")!.Text ?? "";
            Require(tier.Contains(OptimizationCopy.BendingNotJudgedStatement, StringComparison.Ordinal),
                "the Estimator says the default limit is not judged: " + tier);
            string rows = PreviewRows(opt);
            Require(rows.Contains("Structural proxy (Beam tier reserved)", StringComparison.Ordinal)
                && !rows.Contains("stated by the designer", StringComparison.Ordinal),
                "the blank box is the default row: " + rows);

            opt.FindControl<RadioButton>("OptTierVlmRadio")!.IsChecked = true;
            box.Text = "0.90";
            Click(opt, "RefreshOptimizePreviewButton");
            PropertiesViewTests.WaitIdle(controller, window);
            Require(controller.Sweeps.OptPreview is { CanQueue: true }, "VLM judges a stated 0.90");
            rows = PreviewRows(opt);
            Require(rows.Contains("stated by the designer", StringComparison.Ordinal) && rows.Contains("0.9", StringComparison.Ordinal),
                "0.90 is the stated ratio: " + rows);

            box.Text = "1.00";
            Click(opt, "RefreshOptimizePreviewButton");
            PropertiesViewTests.WaitIdle(controller, window);
            rows = PreviewRows(opt);
            Require(controller.Sweeps.OptPreview is { CanQueue: true }, "VLM accepts an explicit 1.00");
            Require(rows.Contains("stated by the designer", StringComparison.Ordinal)
                && !rows.Contains("Structural proxy (Beam tier reserved)", StringComparison.Ordinal),
                "explicit 1.00 is stated, not the default row: " + rows);

            opt.FindControl<RadioButton>("OptTierEstimatorRadio")!.IsChecked = true;
            Click(opt, "RefreshOptimizePreviewButton");
            PropertiesViewTests.WaitIdle(controller, window);
            Require(opt.FindControl<TextBlock>("OptRefusalText")!.Text == OptimizationCopy.BendingNeedsStripsRefusal,
                "the Estimator refuses a stated limit");
            Require(!opt.FindControl<Button>("QueueOptimizeButton")!.IsEnabled, "Queue is disabled when the Estimator refuses");

            foreach (string bad in new[] { "abc", "NaN", "Infinity", "-1", "0" })
            {
                box.Text = bad;
                Click(opt, "RefreshOptimizePreviewButton");
                PropertiesViewTests.WaitIdle(controller, window);
                Require(opt.FindControl<TextBlock>("OptRefusalText")!.Text == SweepController.RootBendingInputRefusal,
                    $"'{bad}' is refused: " + opt.FindControl<TextBlock>("OptRefusalText")!.Text);
                Require(!opt.FindControl<Button>("QueueOptimizeButton")!.IsEnabled, $"Queue stays disabled for '{bad}'");
            }

            box.Text = "";
            Click(opt, "RefreshOptimizePreviewButton");
            PropertiesViewTests.WaitIdle(controller, window);
            Require(controller.Sweeps.OptPreview is { CanQueue: true }, "clearing the box returns to the default the Estimator can queue");
            Require(PreviewRows(opt).Contains(OptimizationCopy.BendingNotJudgedStatement, StringComparison.Ordinal) || (opt.FindControl<TextBlock>("OptTierEnvelopeText")!.Text ?? "").Contains(OptimizationCopy.BendingNotJudgedStatement, StringComparison.Ordinal),
                "the cleared box is unjudged again");
        }
        finally
        {
            window.Close();
            Flush();
        }
    }

    /// <summary>OP r2b check 9. The run line speaks for the selected record. A free-thickness Estimator record with no stiffness code reads
    /// COPY-1164 then COPY-2164, also when a run of another record has left its banner.</summary>
    private static void T_Fr204_RunLineOfTheSelectedRecord()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var controller = new WorkbenchController(analysisMethod: method);
        OpenExample(controller);
        controller.EnterSweeps();
        var sweeps = controller.Sweeps;
        sweeps.SetSubTab(SweepSubTab.Optimize);
        var sweepsView = new SweepsWorkspaceView();
        sweepsView.Bind(sweeps);
        var window = new Window { Width = 1280, Height = 820, Content = sweepsView };
        try
        {
            window.Show();
            Flush();
            var opt = sweepsView.Optimize;
            opt.SetPanelMode(OptimizePanelMode.Run);
            string RunLine()
            {
                opt.Refresh();
                Flush();
                return opt.FindControl<TextBlock>("OptRunStatusText")!.Text ?? "";
            }
            string Queue(string name)
            {
                sweeps.OptName = name;
                sweeps.OptTier = SweepRecords.TierEstimator;
                sweeps.OptMaxEvaluations = 4;
                sweeps.OptUnfreezeThickness = true;
                sweeps.RefreshOptimizationPreview();
                Require(sweeps.QueueOptimization(), $"{name} is queued: {sweeps.OptPreview?.RefusalMessage}");
                return sweeps.SelectedOptimizationId!;
            }
            sweeps.NewOptimizationDraft();
            // Record Y as a build before the gate left it: evaluated, and no stiffness code. The session's own store writes it.
            Queue("Y");
            string stored = StoreOlderRecord(controller, sweeps.SelectedOptimization!.Experiment, "OPT-SECTION-DRAG-MISSING");
            string expected = $"1 evaluations · 0 feasible · 0 Pareto candidates. {OptimizationCopy.BendingNotJudgedStatement} {OptimizationCopy.StiffnessScreenNotRecorded}";

            // Arm 1: no banner, as after the project is opened again.
            sweeps.BindSession(controller.ActiveSession);
            string line = RunLine();
            Require(line == expected, $"arm 1, the stored record: '{line}'");

            // Arm 2: record X runs and leaves its banner; then Y is chosen in the picker.
            string ran = Queue("X");
            Require(WaitTask(sweeps.RunSelectedOptimizationAsync()) is not null, "record X runs");
            Require(RunLine() == sweeps.OptimizationLastBanner, "the banner of X stands beside X");
            sweeps.SelectOptimization(ran);
            Require(RunLine() == sweeps.OptimizationLastBanner, "to select X again keeps it");
            var picker = opt.FindControl<ComboBox>("OptimizationPicker")!;
            picker.SelectedItem = picker.Items.OfType<ComboBoxItem>().Single(i => (string?)i.Tag == stored);
            Flush();
            Require(sweeps.SelectedOptimizationId == stored, "the picker selects Y");
            line = RunLine();
            Require(line == expected, $"arm 2, the banner of X beside Y: '{line}'");

            // Arm 3: record Z runs, and Y is chosen while it does. Neither the progress words nor the final banner of Z stand beside Y.
            string later = Queue("Z");
            var run = sweeps.RunSelectedOptimizationAsync();
            Require(sweeps.IsOptimizationRunning && RunLine().StartsWith("Running", StringComparison.Ordinal), $"beside Z the run is shown: '{RunLine()}'");
            sweeps.SelectOptimization(stored);
            bool progressed = false;
            var deadline = DateTime.UtcNow.AddSeconds(90);
            while (!run.IsCompleted && DateTime.UtcNow < deadline)
            {
                progressed |= sweeps.OptLiveProgress is not null;
                line = RunLine();
                Require(line == expected, $"arm 3, the progress of Z beside Y: '{line}'");
                Thread.Sleep(10);
            }
            Require(WaitTask(run) is not null && progressed, "record Z reports progress and ends");
            line = RunLine();
            Require(line == expected, $"arm 3, the final banner of Z beside Y: '{line}'");
            sweeps.SelectOptimization(later);
            Require(RunLine().StartsWith("Evaluation budget reached", StringComparison.Ordinal), $"beside Z its own end is shown: '{RunLine()}'");

            // The candidate picker takes a choice too, while its own change refreshes the panel.
            var source = sweeps.Optimizations.Single(o => o.Experiment.Id == ran).Experiment;
            var first = source.Candidates[0];
            var other = source.Evaluations.First(e => e.Feasible && e.EvaluationIndex != first.EvaluationIndex);
            var pair = source with
            {
                Id = Guid.NewGuid().ToString("D"),
                SeriesId = Guid.NewGuid().ToString("D"),
                Candidates = [first with { CandidateId = Guid.NewGuid().ToString("D") },
                    first with { CandidateId = Guid.NewGuid().ToString("D"), EvaluationIndex = other.EvaluationIndex, SurfaceHash = other.SurfaceHash! }]
            };
            controller.ActiveSession.RecordOptimization(pair);
            sweeps.SelectOptimization(pair.Id);
            var candidates = opt.FindControl<ComboBox>("CandidatePicker")!;
            candidates.SelectedItem = candidates.Items.OfType<ComboBoxItem>().Last();
            Flush();
            Require(candidates.ItemCount == 2 && candidates.SelectedIndex == 1, $"the second candidate is chosen: {candidates.SelectedIndex} of {candidates.ItemCount}");
        }
        finally
        {
            window.Close();
            Flush();
        }
    }

    /// <summary>Stores a copy of a record as a build before OP r2b left it: no stiffness rule, and one refused evaluation for each code.</summary>
    private static string StoreOlderRecord(WorkbenchController controller, OptimizationExperiment of, params string[] codes)
    {
        var older = OptimizationRecords.Seal(of with
        {
            Id = Guid.NewGuid().ToString("D"),
            SeriesId = Guid.NewGuid().ToString("D"),
            Definition = of.Definition with { StiffnessRule = null },
            Evaluations = codes.Select((code, index) => new OptimizationEvaluation(index, of.Definition.Variables.Select(v => v.BaselineValue).ToArray(), null,
                false, code, null, null, null, null, null, null, null, [], 1.0)).ToArray()
        });
        controller.ActiveSession.RecordOptimization(older);
        return older.Id;
    }

    /// <summary>OP r2b. A person types a tip deflection limit: the field starts empty, a bad text is refused in words, a limit under the
    /// starting wing is refused with the wing's own value, and a valid one reaches the queued record. Check 8: the result shows how many
    /// designs were softer and how many could not be sized, each with its own number.</summary>
    private static void T_Fr204_StatedLimitAndCounts()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var controller = new WorkbenchController(analysisMethod: method);
        OpenExample(controller);
        controller.EnterSweeps();
        var sweeps = controller.Sweeps;
        sweeps.SetSubTab(SweepSubTab.Optimize);
        var sweepsView = new SweepsWorkspaceView();
        sweepsView.Bind(sweeps);
        var window = new Window { Width = 1280, Height = 820, Content = sweepsView };
        try
        {
            window.Show();
            Flush();
            sweeps.BindWorkbench(controller);   // the shell does this; the view alone in a window has no shell above it
            var opt = sweepsView.Optimize;
            sweeps.NewOptimizationDraft();
            opt.Refresh();
            Flush();
            var box = opt.FindControl<TextBox>("OptTipDeflectionLimitBox")!;
            string Text(string name) => opt.FindControl<TextBlock>(name)!.Text ?? "";
            void Type(string text)
            {
                box.Text = text;
                Click(opt, "RefreshOptimizePreviewButton");
                PropertiesViewTests.WaitIdle(controller, window);
            }
            Require(string.IsNullOrEmpty(box.Text), $"no limit is proposed: '{box.Text}'");
            Require(Text("OptTipDeflectionHelpText").StartsWith("This is a beam estimate for comparing designs, not the deflection of a built wing.", StringComparison.Ordinal)
                && Text("OptTipDeflectionHelpText").EndsWith("The tool does not suggest a limit and does not judge the one you give.", StringComparison.Ordinal), "the help under the field");
            foreach (string bad in new[] { "abc", "NaN", "Infinity", "-1", "0" })
            {
                Type(bad);
                Require(Text("OptRefusalText") == OptimizationCopy.StiffnessLimitRangeRefusal && !opt.FindControl<Button>("QueueOptimizeButton")!.IsEnabled,
                    $"'{bad}' is refused: '{Text("OptRefusalText")}'");
            }
            Type("0.25");
            Require(Text("OptRefusalText").StartsWith("The starting wing bends 0.48 % of the semispan at the tip, more than the limit you set, 0.25 %", StringComparison.Ordinal),
                $"a limit under the starting wing: '{Text("OptRefusalText")}'");
            Type("0.75");
            Require(sweeps.OptPreview is { CanQueue: true } && box.Text == "0.75", $"a valid limit stays as typed and can queue: '{Text("OptRefusalText")}', '{box.Text}'");
            Require(Text("OptTierEnvelopeText").Contains("The starting wing bends 0.48 % in this estimate; your limit is 0.75 %.", StringComparison.Ordinal), $"the setup: '{Text("OptTierEnvelopeText")}'");
            Require(sweeps.QueueOptimization() && sweeps.SelectedOptimization!.Experiment.Definition.StiffnessRule is { Rule: "stated-limit", MaxTipDeflectionPercentSemispan: 0.75 },
                "the queued record names the limit");
            opt.SetPanelMode(OptimizePanelMode.Results);
            Flush();
            Require(Text("CandidateBasisText").Contains("The starting wing bends 0.48 % in the same estimate.", StringComparison.Ordinal), $"the basis note derives the start: '{Text("CandidateBasisText")}'");
            Type("");
            Require(sweeps.OptPreview is { CanQueue: true, Definition.StiffnessRule.Rule: "relative-floor" }, "an empty field returns to the relative floor");

            var count = opt.FindControl<TextBlock>("OptStiffnessCountText")!;
            string mixed = StoreOlderRecord(controller, sweeps.SelectedOptimization!.Experiment, "OPT-STIFFNESS-DEFLECTION", "STIFFNESS-POLYGON", "OPT-STIFFNESS-DEFLECTION", "OPT-SECTION-DRAG-MISSING");
            string silent = StoreOlderRecord(controller, sweeps.SelectedOptimization!.Experiment, "OPT-SECTION-DRAG-MISSING");
            sweeps.SelectOptimization(mixed);
            opt.Refresh();
            Flush();
            Require(count.IsEffectivelyVisible && count.Text == "Refused for stiffness: 2 bent more at the tip than the starting wing; 1 could not be sized.", $"the count on the result: '{count.Text}', visible {count.IsEffectivelyVisible}");
            sweeps.SelectOptimization(silent);
            opt.Refresh();
            Flush();
            Require(!count.IsVisible, $"a record that shows no screen has no count: '{count.Text}'");
        }
        finally
        {
            window.Close();
            Flush();
        }
    }

    /// <summary>OP r2b. The experiment picker of the Sweeps view has the shape of the two pickers of the Optimize view: a choice notifies, and
    /// the refresh comes back while the picker still raises it.</summary>
    private static void T_Fr204_ExperimentPicker()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var controller = new WorkbenchController(analysisMethod: method);
        OpenExample(controller);
        controller.EnterSweeps();
        var sweeps = controller.Sweeps;
        var sweepsView = new SweepsWorkspaceView();
        sweepsView.Bind(sweeps);
        var window = new Window { Width = 1280, Height = 820, Content = sweepsView };
        try
        {
            window.Show();
            Flush();
            foreach (string name in new[] { "first", "second" })
            {
                sweeps.NewSweep();
                sweeps.SpeedsText = "10, 14";
                sweeps.AnglesText = "0, 2";
                sweeps.RefreshPreview();
                Require(sweeps.Queue() is not null, $"the {name} sweep is queued: {sweeps.ValidationError}");
            }
            Flush();
            var picker = sweepsView.FindControl<ComboBox>("ExperimentPicker")!;
            Require(picker.ItemCount == 2 && picker.SelectedIndex == 1, $"fixture: two sweeps, the later one chosen: {picker.SelectedIndex} of {picker.ItemCount}");
            string first = (string)picker.Items.OfType<ComboBoxItem>().First().Tag!;
            picker.SelectedItem = picker.Items.OfType<ComboBoxItem>().First();
            Flush();
            Require(sweeps.SelectedExperiment?.Experiment.Id == first && picker.SelectedIndex == 0, $"the first sweep is chosen: {picker.SelectedIndex}");
        }
        finally
        {
            window.Close();
            Flush();
        }
    }

    /// <summary>OP r2b. A tip deflection limit is an absolute number for one wing. It does not stand in the field of the next project, whether
    /// that one is opened, seeded, or left by closing the last, and also when the field holds the focus. In the same project a refresh leaves
    /// the text under the person's hands alone.</summary>
    private static void T_Fr204_LimitOfTheNextProject()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var controller = new WorkbenchController(analysisMethod: method);
        OpenExample(controller);
        controller.EnterSweeps();
        controller.Sweeps.SetSubTab(SweepSubTab.Optimize);
        var sweepsView = new SweepsWorkspaceView();
        sweepsView.Bind(controller.Sweeps);
        var window = new Window { Width = 1280, Height = 820, Content = sweepsView };
        try
        {
            window.Show();
            Flush();
            var opt = sweepsView.Optimize;
            var box = opt.FindControl<TextBox>("OptTipDeflectionLimitBox")!;
            foreach (var (way, change) in new (string, Action)[]
            {
                ("opened", () => OpenExample(controller)),
                ("seeded", () =>
                {
                    controller.Setup.SetFlaggedAcknowledged(true);
                    Require(controller.Setup.SeedDesign() is not null, "fixture: the design is seeded: " + controller.Setup.ValidationError);
                }),
                ("closed", controller.CloseFoil)
            })
            {
                foreach (var (typed, focused) in new[] { ("0.75", false), ("abc", false), ("0.75", true), ("abc", true) })
                {
                    if (way == "closed") OpenExample(controller);
                    controller.Sweeps.NewOptimizationDraft();
                    opt.Refresh();
                    Flush();
                    if (focused) box.Focus();
                    else opt.FindControl<TextBox>("OptNameBox")!.Focus();
                    Require(box.IsFocused == focused, $"fixture: the field has the focus: {box.IsFocused}");
                    box.Text = typed;
                    Flush();
                    Require((controller.Sweeps.OptTipDeflectionLimit, controller.Sweeps.OptTipDeflectionInputError) is not (null, null), $"fixture: '{typed}' is taken");
                    change();
                    opt.Refresh();
                    Flush();
                    // The next refresh of the preview reads the field again.
                    Click(opt, "RefreshOptimizePreviewButton");
                    PropertiesViewTests.WaitIdle(controller, window);
                    Require(controller.Sweeps is { OptTipDeflectionLimit: null, OptTipDeflectionInputError: null } && string.IsNullOrEmpty(box.Text),
                        $"{way}, '{typed}' typed for the last wing, focus {focused}: {controller.Sweeps.OptTipDeflectionLimit}, '{controller.Sweeps.OptTipDeflectionInputError}', field '{box.Text}'");
                }
            }

            OpenExample(controller);
            opt.Refresh();
            Flush();
            box.Focus();
            foreach (string half in new[] { "0.", ".", "1e", "" })
            {
                box.Text = half;
                opt.Refresh();   // a run or another view may refresh this one before the field's own change is taken
                Require(box.Text == half, $"'{half}' stays when a refresh comes first: '{box.Text}'");
                Flush();
                Click(opt, "RefreshOptimizePreviewButton");
                PropertiesViewTests.WaitIdle(controller, window);
                Require(box.IsFocused && box.Text == half, $"'{half}' stays in the same project: '{box.Text}'");
            }
        }
        finally
        {
            window.Close();
            Flush();
        }
    }

    private static string PreviewRows(Control root) =>
        string.Join("\n", root.FindControl<StackPanel>("OptPreviewRowsHost")!.Children.OfType<TextBlock>().Select(t => t.Text));

    private static void Click(Control root, string name) =>
        root.FindControl<Button>(name)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    private static void OpenExample(WorkbenchController controller) =>
        Task.Run(controller.OpenExampleAsync).WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();

    private static T WaitTask<T>(Task<T> task, int timeoutSeconds = 30)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            Flush();
            Thread.Sleep(10);
        }
        if (!task.IsCompleted) throw new TimeoutException($"Async task timed out after {timeoutSeconds}s");
        Flush();
        return task.GetAwaiter().GetResult();
    }

    private static void WaitForRender(Window window, Func<bool> ready, int timeoutSeconds = 10)
    {
        window.UpdateLayout();
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!ready() && deadline.Elapsed < TimeSpan.FromSeconds(timeoutSeconds))
        {
            Flush();
            if (ready()) break;
            Thread.Sleep(10);
        }
        Flush();
    }

    private static void Flush() => Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
