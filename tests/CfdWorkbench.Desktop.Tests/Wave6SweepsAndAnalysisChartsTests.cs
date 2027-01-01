using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Analysis;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Sweeps;
using static CfdWorkbench.Desktop.Tests.SweepViewTests;

namespace CfdWorkbench.Desktop.Tests;

public static class Wave6SweepsAndAnalysisChartsTests
{
    /// <summary>The mode --wave6-long.</summary>
    public static void RunLong() => DesktopChecks.Check("Wave6T2_OptimizationUnitsTradeoffsAndAudit", Optimization);

    public static void Run()
    {
        DesktopChecks.Check("Wave6T2_AnalysisUnitsAndPolarHandoff", AnalysisHandoff);
        DesktopChecks.Check("Wave6T2_SweepAxesAnglesTwinVersionAndAudit", SweepChart);
        DesktopChecks.Check("Wave6T2_OptimizationTradeoffs_NameTheStudyWater", () => StudyWater(false, false));
        DesktopChecks.Check("Wave6T2_OptimizationTradeoffs_SelectedExperiment", () => StudyWater(true, true));
        DesktopChecks.Check("Wave6T2_OptimizationTradeoffs_MissingDefinition", () => StudyWater(false, true));
    }

    private static void WithShell(Action<WorkbenchController, ShellHost> check, bool refuse = false)
    {
        var method = new FastSweepMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        using var owner = new WorkbenchController(analysisMethod: refuse ? new FaultingSweepMethod(method, _ => true) : method);
        OpenExample(owner);
        var host = new ShellHost(owner);
        var window = new Window { Width = 1500, Height = 870, Content = host };
        try
        {
            window.Show();
            Flush();
            check(owner, host);
        }
        finally { window.Close(); Flush(); }
    }

    private static void Press(Button button)
    {
        Require(button.IsEnabled && ToolTip.GetTip(button) is not null &&
            !string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)), $"Unavailable or unlabelled {button.Name}");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush();
    }

    private static string[] Cells(Control view) =>
        [.. view.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    private static void AnalysisHandoff() => WithShell((owner, host) =>
    {
        host.SwitchToManualArea(WorkbenchArea.Analysis);
        Flush();
        var band = host.ModelView.FindControl<ConditionsBand>("AnalysisConditionsBand")!;
        var input = band.FindControl<TextBox>("SpeedInput")!;
        Require(band.FindControl<TextBlock>("SpeedUnit")!.Text == "kn", "Metric starts in knots");
        input.Text = "12";
        double si = band.BuildOperatingPoint().Speed;
        Require(Math.Abs(si - 12 / Labels.KnotsPerMeterSecond) < 1e-10, "Knots reach the SI builder");
        var toggle = host.AnalysisPanel.FindControl<Button>("AnalysisUnitsToggleButton")!;
        Press(toggle);
        Require(owner.AnalysisUnits == Units.Imperial && input.Text == "12", "Imperial keeps the speed in knots");
        Press(toggle);
        owner.UnitPreferences = UnitPreferences.ScientificLegacy();
        Flush();
        Require(band.FindControl<TextBlock>("SpeedUnit")!.Text == "m/s" && band.BuildOperatingPoint().Speed == si,
            $"Changing modes keeps {si:R} m/s, got {band.BuildOperatingPoint().Speed:R} from {input.Text} {band.FindControl<TextBlock>("SpeedUnit")!.Text}");
        owner.UnitPreferences = UnitPreferences.RiderDefault();
        Press(host.AnalysisPanel.FindControl<Button>("SweepPolarButton")!);
        Require(owner.IsSweeps && owner.Sweeps.SpeedUnit == SweepSpeedUnit.Knots &&
            owner.Sweeps.Preview is { Rows.Count: > 0 } preview && preview.Rows.All(r => Math.Abs(r.SpeedMetersPerSecond - si) < 1e-10),
            "Sweep Polar carries the current speed into the knots draft");
    });

    private static void SweepChart() => WithShell((owner, host) =>
    {
        owner.EnterSweeps();
        var sweep = owner.Sweeps;
        var workspace = host.ModelView.SweepsView;
        sweep.NewSweep();
        Require(sweep.SpeedUnit == SweepSpeedUnit.Knots && sweep.SpeedsText == "10, 14, 18", "New rider draft");
        sweep.SpeedsText = "10, 14";
        sweep.AnglesText = "0, 2, 4";
        Require(sweep.RefreshPreview() && sweep.Queue() is not null, "Queue six points");
        sweep.SetSubTab(SweepSubTab.LocalRun);
        Require(Cells(workspace.LocalRun).Any(t => t.Contains("10 kn")), "Local queue shows knots");
        Require(WaitTask(sweep.RunSelectedAsync()) is { CompletedCases: 6 }, "All six samples completed");
        sweep.SetSubTab(SweepSubTab.Results);
        sweep.SetShowTableTwin(true);
        Flush();
        var view = workspace.Results;
        var data = view.Chart.ChartData!;
        Require(data is { XAxisLabel: "Velocity (kn)", YAxisLabel: "Lift (kg)", SecondaryYAxisLabel: "Drag (kg)" } &&
            data.Series is [{ SeriesId: "total-lift", UseSecondaryYAxis: false }, { SeriesId: "total-drag", UseSecondaryYAxis: true }],
            "Initial chart has independent force axes");
        var bar = view.FindControl<StackPanel>("SweepAlphaSwitcherBar")!;
        var pills = bar.Children.OfType<ToggleButton>().ToArray();
        Require(bar.IsVisible && pills.Length == 3 && pills[1].IsChecked == true, "Middle angle selected");
        Press(pills[2]);
        Require(sweep.SelectedAlphaDeg == 4 && view.Chart.ChartData!.SelectedAlphaDeg == 4 &&
            pills.Count(p => p.IsChecked == true) == 1 && pills[2].IsChecked == true, "Angle selection tracks chart");
        var toggle = workspace.FindControl<Button>("SweepsUnitsToggleButton")!;
        Press(toggle);
        var twin = view.FindControl<StackPanel>("TableTwinRowsHost")!;
        var cells = Cells(twin);
        Require(cells.Contains("Speed (kn)") && cells.Contains("Lift (lb)") && cells.Contains("Drag (lb)") &&
            view.Chart.ChartData!.YAxisLabel == "Lift (lb)", "Imperial axes and table agree");
        var first = data.TableRows[0];
        Require(Cells(twin.Children[1])[3] == Labels.Number(Labels.Force(first.LiftN!.Value, owner.UnitPreferences), "0.##"),
            "Lift cell converts the recorded force");
        Press(view.FindControl<ToggleButton>("MetricClButton")!);
        Require(!bar.IsVisible, "Coefficient chart hides the angle selector");
        sweep.NewVersionFromSelected();
        Require(sweep.SpeedUnit == SweepSpeedUnit.Knots && sweep.Preview!.Rows[0].SpeedMetersPerSecond == first.SpeedMetersPerSecond,
            "New version round-trips the original speed");
        owner.UnitPreferences = UnitPreferences.ScientificLegacy();
        sweep.NewVersionFromSelected();
        Require(sweep.SpeedUnit == SweepSpeedUnit.MetersPerSecond && Cells(workspace.ExperimentSetup).Contains("Speed (m/s)"),
            "Scientific version and preview agree");
        Require(owner.AuditLog.Query(new(Area: "sweeps", Action: "sweep.completed")).Any(e => e.DurationMs >= 0),
            "Completion recorded with elapsed time");
    });

    private static void Optimization() => WithShell((owner, host) =>
    {
        owner.EnterSweeps();
        var sweep = owner.Sweeps;
        sweep.SetSubTab(SweepSubTab.Optimize);
        var view = host.ModelView.SweepsView.Optimize;
        sweep.NewOptimizationDraft();
        sweep.OptMaxEvaluations = OptimizationRecords.MinEvaluations;
        sweep.RefreshOptimizationPreview();
        Require(Cells(view.FindControl<StackPanel>("OptPreviewRowsHost")!).Any(t => t.Contains(" kn") && t.Contains(" kg")),
            "Optimization setup shows speed and load");
        Require(sweep.QueueOptimization(), "Queue refusal fixture");
        Require(WaitTask(sweep.RunSelectedOptimizationAsync()) is { FeasibleCount: 0, Cancelled: false }, "No feasible designs");
        var card = view.FindControl<InfeasibleGrillCard>("OptimizeInfeasibleGrillCard")!;
        Require(card.IsVisible && card.Plan?.Questions.Count > 0, "Infeasible run opens the walkthrough");
        Press(card.DismissButton);
        Require(!card.IsVisible, "Dismissal survives refresh");
        Press(view.FindControl<Button>("OptimizeOpenGrillButton")!);
        Require(card.IsVisible && card.CurrentAdjustment is not null, "Manual walkthrough has a revised brief");
        owner.AnalysisUnits = Units.Imperial;
        var parallel = view.FindControl<ParallelCoordsChart>("ParallelPlot")!.Projection!;
        Require(parallel.Axes.Any(a => a.Unit == "lb") && parallel.Axes.Any(a => a.Unit == "kn"),
            "Parallel coordinates follow Imperial rider units");
        string? accepted = owner.ActiveSession.CurrentAcceptedId;
        Press(card.ApplyRerunButton);
        DesktopChecks.PumpToCompletion(view.ActiveScreening, "Local tradeoff screening", TimeSpan.FromSeconds(90));
        Require(!card.IsBusy && host.StudioView.ActiveWingGoalSeek is not null &&
            owner.ActiveSession.CurrentAcceptedId == accepted, "Local screening finishes without accepting geometry");
        var entries = owner.AuditLog.Query(new(Area: "optimize"));
        Require(entries.Any(e => e.Action == "optimization.completed") &&
            entries.Any(e => e.Action == "tradeoffs.screened") &&
            entries.Any(e => e.Action == "tradeoffs.opened" && e.Outcome == "infeasible") &&
            entries.Any(e => e.Action == "tradeoffs.opened" && e.Outcome == "requested"), "Both opening paths reach the audit log");
    }, refuse: true);

    // FR-199: the tradeoff request takes the study's water, and the panel says which water the Studio screen uses.
    private static void StudyWater(bool queue, bool invalidateDraft) => WithShell((owner, host) =>
    {
        owner.Setup.SelectPurpose("wingfoil-race");
        owner.Setup.SetFlaggedAcknowledged(true);
        owner.Setup.WaterTemperatureC = 22;
        Require(owner.Setup.SeedDesign() is not null, "a goal in salt water at 22 \u00B0C: " + owner.Setup.ValidationError);
        owner.EnterSweeps();
        owner.Sweeps.SetSubTab(SweepSubTab.Optimize);
        owner.Sweeps.NewOptimizationDraft();
        if (queue) Require(owner.Sweeps.QueueOptimization(), "the study is stored");
        if (invalidateDraft)
        {
            owner.Sweeps.OptRootBendingInputError = SweepController.RootBendingInputRefusal;
            owner.Sweeps.RefreshOptimizationPreview();
            Require(owner.Sweeps.OptPreview?.Definition is null, "the draft has no water");
        }
        var view = host.ModelView.SweepsView.Optimize;
        Press(view.FindControl<Button>("OptimizeOpenGrillButton")!);
        string words = view.FindControl<InfeasibleGrillCard>("OptimizeInfeasibleGrillCard")!.Plan!.DiagnosisSummary;
        string expected = invalidateDraft && !queue ? "The water of this study is not recorded." : "This study is in salt water at 22 °C.";
        Require(words.Contains(expected + " The Studio screen uses the water of the Studio brief.", StringComparison.Ordinal),
            "the panel names both waters: " + words);
    }, refuse: true);
}
