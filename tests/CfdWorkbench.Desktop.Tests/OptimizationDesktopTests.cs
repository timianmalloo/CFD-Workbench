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
            Flush();

            var paretoPlot = optView.FindControl<ParetoChart>("ParetoPlot")!;
            Require(paretoPlot.RenderedPointCount >= 1 && paretoPlot.RenderedFrontierCount >= 1,
                $"ParetoChart rendered points={paretoPlot.RenderedPointCount}, frontier={paretoPlot.RenderedFrontierCount}");

            // Switch to Parallel Coordinates + Table Twin and confirm both render cleanly.
            var parallelBtn = optView.FindControl<ToggleButton>("ChartParallelButton")!;
            parallelBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var twinBtn = optView.FindControl<ToggleButton>("OptTableTwinButton")!;
            twinBtn.IsChecked = true;
            twinBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));   // settle-only: an Optimization chart toggle, outside the direct-command surfaces (entrypoints.py)
            window.UpdateLayout();
            Flush();
            Thread.Sleep(80);
            Flush();

            var parallelPlot = optView.FindControl<ParallelCoordsChart>("ParallelPlot")!;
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

    private static void Flush() => Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
