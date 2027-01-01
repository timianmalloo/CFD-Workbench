using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Sweeps;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// The Units switch (Ruling 115; GEO-09, ANA-18): View ▸ Units ▸ Metric / Imperial and the status-bar item. Ring: the controller
/// checks all run at readiness (0.4-1.1 s each): the fast ring has no room, so the one controller-level check sits here too.
/// The checks find the parts by name and id, so each one ran red on the tree before the switch existed.
/// </summary>
public static class UnitsSwitchTests
{
    private const string Metric = "view.units-metric", Imperial = "view.units-imperial";

    private static void RegisterControllerCheck()
    {
        DesktopChecks.Check("Units_Switch_ChangesForceAndSpeed_KeysAndStoredValuesUnchanged", () =>
        {
            using var controller = Evaluated();
            // Default RiderDefault: kg <-> lb forces, universal knots (kn) speeds in both Metric and Imperial.
            VerifySwitch(controller, units => controller.AnalysisUnits = units);
            // ScientificLegacy override: N <-> lbf forces, m/s <-> kn speeds.
            controller.UnitPreferences = UnitPreferences.ScientificLegacy(Units.Metric);
            VerifyScientificSwitch(controller, units => controller.AnalysisUnits = units);
        });
    }

    private static WorkbenchController Evaluated()
    {
        var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(
            Settings.Default with { NSpanPerHalf = 4, NChord = 1, SectionEtas = null, SectionXs = null }));
        Task.Run(controller.OpenExampleAsync).WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
        Task.Run(() => controller.EvaluateAnalysisAsync(OperatingPoints.Custom(5.14, 2, null), controller.AnalysisWater))
            .WaitAsync(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();
        return controller;
    }

    /// <summary>GEO-09 / ANA-18 (Wave 6 RiderDefault): <paramref name="choose"/> switches Metric (kg, kn) &lt;-&gt; Imperial (lb, kn); force rows convert by 2.20462, universal kn speeds stay in kn, nothing else moves.</summary>
    private static void VerifySwitch(WorkbenchController controller, Action<Units> choose)
    {
        var metric = Rows(controller);
        string key = controller.AnalysisView.RunKey ?? throw new Exception("no run key");
        double speed = controller.AnalysisOperatingPoint.Speed;
        if (!metric.Any(row => row.Unit == "kg") || !metric.Any(row => row.Unit == "kn"))
            throw new Exception("the RiderDefault Metric fixture shows no kg and kn rows");
        choose(Units.Imperial);
        var imperial = Rows(controller);
        if (imperial.Count != metric.Count) throw new Exception($"{metric.Count} rows became {imperial.Count}");
        int converted = 0;
        const double lbPerKg = 9.80665 / 4.4482216152605;
        for (int i = 0; i < metric.Count; i++)
        {
            var (m, p) = (metric[i], imperial[i]);
            if (m.Unit == "kg")
            {
                if (p.Unit != "lb" || m.Label != p.Label) throw new Exception($"{m.Label}: {m.Unit} -> {p.Unit}");
                if (double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double was) &&
                    double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double now))
                {
                    double expected = was * lbPerKg;
                    if (!(Math.Abs(expected - now) <= 0.011 + Math.Abs(expected) * 1e-3)) throw new Exception($"{m.Label}: {m.Value} {m.Unit} -> {p.Value} {p.Unit}");
                }
                converted++;
                continue;
            }
            if (m != p) throw new Exception($"{m.Label} changed unexpectedly: {m} -> {p}");
        }
        if (converted == 0) throw new Exception("no force row was converted from kg to lb");
        if (controller.AnalysisView.RunKey != key || controller.AnalysisOperatingPoint.Speed != speed)
            throw new Exception($"run key '{key}' or stored speed {speed} changed: '{controller.AnalysisView.RunKey}' {controller.AnalysisOperatingPoint.Speed}");
        choose(Units.Metric);
        if (!Rows(controller).SequenceEqual(metric)) throw new Exception("Metric did not return the Metric rows");
    }

    private static void VerifyScientificSwitch(WorkbenchController controller, Action<Units> choose)
    {
        var metric = Rows(controller);
        string key = controller.AnalysisView.RunKey ?? throw new Exception("no run key");
        double speed = controller.AnalysisOperatingPoint.Speed;
        if (!metric.Any(row => row.Unit == "N") || !metric.Any(row => row.Unit == "m/s"))
            throw new Exception("the ScientificLegacy Metric fixture shows no N and m/s rows");
        choose(Units.Imperial);
        var imperial = Rows(controller);
        if (imperial.Count != metric.Count) throw new Exception($"{metric.Count} rows became {imperial.Count}");
        int converted = 0;
        for (int i = 0; i < metric.Count; i++)
        {
            var (m, p) = (metric[i], imperial[i]);
            double factor = m.Unit == "N" ? 4.4482216152605 : m.Unit == "m/s" ? 1.9438444924406 : 0;
            if (factor == 0)
            {
                if (m != p) throw new Exception($"{m.Label} changed: {m} -> {p}");
                continue;
            }
            string unit = m.Unit == "N" ? "lbf" : "kn";
            if (p.Unit != unit || m.Label != p.Label) throw new Exception($"{m.Label}: {m.Unit} -> {p.Unit}");
            if (double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double was) &&
                double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double now))
            {
                bool metricIsNewtons = m.Unit == "N";
                double expected = metricIsNewtons ? was / factor : was * factor;
                if (!(Math.Abs(expected - now) <= 0.011 + Math.Abs(expected) * 1e-3)) throw new Exception($"{m.Label}: {m.Value} {m.Unit} -> {p.Value} {p.Unit}");
            }
            converted++;
        }
        if (converted == 0) throw new Exception("no row was converted");
        if (controller.AnalysisView.RunKey != key || controller.AnalysisOperatingPoint.Speed != speed)
            throw new Exception($"run key '{key}' or stored speed {speed} changed: '{controller.AnalysisView.RunKey}' {controller.AnalysisOperatingPoint.Speed}");
        choose(Units.Metric);
        if (!Rows(controller).SequenceEqual(metric)) throw new Exception("Metric did not return the Metric rows");
    }

    // A check that expects the units (or Text size) to survive a restart runs as written where the store works. Where it is
    // unsupported (Windows today, Ruling 206 O2) it asserts the designed session-only behaviour instead (StoreSupport).
    private static void PersistCheck(string name, Action persists) =>
        DesktopChecks.Check(name, () => StoreSupport.OrSessionOnly(persists, () => UnitsSessionOnly(StoreSupport.Real)));

    /// <summary>The designed behaviour without a store: the choices hold for the session, no file is written, a restart reads Metric and
    /// the default Text size, a file that cannot be read is left as it is, and nothing throws.</summary>
    private static void UnitsSessionOnly(Func<CfdWorkbench.Persistence.IProjectStore> store)
    {
        string root = Root();
        Restart(root, (host, controller) =>
        {
            Pump(host.UnitsLoaded);
            Pump(host.TextSizeLoaded);
            host.SetTextScale(1.5);
            Pump(host.TextSizeSaved);
            Pump(host.RunCommand(Imperial));
            Pump(host.UnitsSaved);
            if (controller.AnalysisUnits != Units.Imperial || !(Math.Abs(host.TextScale - 1.5) <= 1e-9))
                throw new Exception($"the session did not keep its own choice: {controller.AnalysisUnits}, text {host.TextScale}");
        }, store);
        if (Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length != 0) throw new Exception("a file was written without a store");
        Restart(root, (host, controller) =>
        {
            Pump(host.UnitsLoaded);
            Pump(host.TextSizeLoaded);
            if (controller.AnalysisUnits != Units.Metric || !(Math.Abs(host.TextScale - 1.0) <= 1e-9))
                throw new Exception($"a restart kept a setting that could not be saved: {controller.AnalysisUnits}, text {host.TextScale}");
        }, store);
        string other = Root();
        const string seeded = "{\"format\":\"cfdw-display\",\"version\":1,\"textSize\":150,\"units\":\"imperial\"}";
        WriteDisplay(other, seeded);
        Restart(other, (host, controller) =>
        {
            Pump(host.UnitsLoaded);
            Pump(host.TextSizeLoaded);
            if (controller.AnalysisUnits != Units.Metric || !(Math.Abs(host.TextScale - 1.0) <= 1e-9))
                throw new Exception("a file the store cannot read was applied");
            Pump(host.RunCommand(Metric));
            Pump(host.UnitsSaved);
        }, store);
        if (File.ReadAllText(Path.Combine(other, "display", "display.json")) != seeded) throw new Exception("the unreadable file was rewritten");
    }

    public static void RunReadiness()
    {
        RegisterControllerCheck();
        DesktopChecks.Check("Units_UnsupportedStore_SessionOnly_NoFile_NoError", () => UnitsSessionOnly(StoreSupport.Unsupported));
        PersistCheck("Units_Persist_ChoiceSurvivesShellRestart_TextSizeKept", () =>
        {
            string root = Root();
            Restart(root, (host, controller) =>
            {
                Pump(host.UnitsLoaded);
                Pump(host.TextSizeLoaded);
                host.SetTextScale(1.5);
                Pump(host.TextSizeSaved);
                Pump(host.RunCommand(Imperial));
                Pump(host.UnitsSaved);
            });
            Restart(root, (host, controller) =>
            {
                Pump(host.UnitsLoaded);
                Pump(host.TextSizeLoaded);
                if (controller.AnalysisUnits != Units.Imperial || (string?)Need<Button>(host.StatusStrip, "UnitsButton").Content != "Imperial")
                    throw new Exception($"after a restart: {controller.AnalysisUnits}");
                if (!(Math.Abs(host.TextScale - 1.5) <= 1e-9)) throw new Exception("units save lost the Text size: " + host.TextScale);
                Pump(host.RunCommand(Metric));
                Pump(host.UnitsSaved);
            });
            Restart(root, (host, controller) =>
            {
                Pump(host.UnitsLoaded);
                if (controller.AnalysisUnits != Units.Metric) throw new Exception("Metric was not kept");
            });
        });

        PersistCheck("Units_OldPreferenceFileWithoutKey_LoadsMetric", () =>
        {
            string root = Root();
            WriteDisplay(root, "{\"format\":\"cfdw-display\",\"version\":1,\"textSize\":125}");
            Restart(root, (host, controller) =>
            {
                Pump(host.UnitsLoaded);
                Pump(host.TextSizeLoaded);
                if (controller.AnalysisUnits != Units.Metric || !(Math.Abs(host.TextScale - 1.25) <= 1e-9))
                    throw new Exception($"{controller.AnalysisUnits}, text {host.TextScale}");
            });
        });

        PersistCheck("Units_UnknownValue_FallsBackToMetric_FileNeverRewritten", () =>
        {
            string root = Root();
            const string bad = "{\"format\":\"cfdw-display\",\"version\":1,\"textSize\":150,\"units\":\"furlongs\"}";
            WriteDisplay(root, bad);
            Restart(root, (host, controller) =>
            {
                Pump(host.UnitsLoaded);
                if (controller.AnalysisUnits != Units.Metric || (string?)Need<Button>(host.StatusStrip, "UnitsButton").Content != "Metric")
                    throw new Exception("an unknown value did not read Metric");
                Pump(host.RunCommand(Imperial));
                Pump(host.UnitsSaved);
                if (controller.AnalysisUnits != Units.Imperial) throw new Exception("the session choice was refused");
                if (host.StatusStrip.Text.Contains("session only", StringComparison.OrdinalIgnoreCase)) throw new Exception("a units save wrote Text size wording");
            });
            if (File.ReadAllText(Path.Combine(root, "display", "display.json")) != bad) throw new Exception("the unreadable file was rewritten");
        });
        DesktopChecks.Check("Units_MenuAndItemRoutes_ConvertTheAnalysisRows", () =>
        {
            using var controller = Evaluated();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                VerifySwitch(controller, units => Pump(host.RunCommand(units == Units.Imperial ? Imperial : Metric)));
                var button = Need<Button>(host.StatusStrip, "UnitsButton");
                Click(button);   // settle-only: the units switch is view state on the UI thread
                if (controller.AnalysisUnits != Units.Imperial) throw new Exception("the item did not switch the controller");
            }
            finally { window.Close(); }
        });

        Pane("Units_MenuItems_ExistAreCheckedByState_AndToggle", (controller, host, window) =>
        {
            var menu = Cfd(NativeMenuBuilder.BuildMenu(window));
            var units = menu.Single(item => item.Header == "View").Menu!.Items.OfType<NativeMenuItem>()
                .SingleOrDefault(item => item.Header == "Units") ?? throw new Exception("View has no Units submenu");
            var items = units.Menu!.Items.OfType<NativeMenuItem>().ToList();
            if (!items.Select(item => item.Header).SequenceEqual(["Metric", "Imperial"]))
                throw new Exception("Units items: " + string.Join(", ", items.Select(item => item.Header)));
            RequireChecked(items, true, false, "start");
            items[1].Command!.Execute(null);   // settle-only: the Units item sets AnalysisUnits synchronously; it starts no commit
            RequireChecked(items, false, true, "after Imperial");
            if (controller.AnalysisUnits != Units.Imperial) throw new Exception("the Imperial item did not set Imperial");
            items[0].Command!.Execute(null);   // settle-only: the Units item sets AnalysisUnits synchronously; it starts no commit
            RequireChecked(items, true, false, "after Metric");
            if (controller.AnalysisUnits != Units.Metric) throw new Exception("the Metric item did not set Metric");
            controller.AnalysisUnits = Units.Imperial;
            RequireChecked(items, false, true, "a change from elsewhere");
        });

        Pane("Units_StatusItem_TogglesAndShowsState", (controller, host, window) =>
        {
            var button = Need<Button>(host.StatusStrip, "UnitsButton");
            if ((string?)button.Content != "Metric" || !button.IsEffectivelyVisible) throw new Exception($"item reads '{button.Content}'");
            Capture(host.StatusStrip, "status-metric");
            Click(button);   // settle-only: the units switch is view state on the UI thread
            Capture(host.StatusStrip, "status-imperial");
            if ((string?)button.Content != "Imperial" || controller.AnalysisUnits != Units.Imperial)
                throw new Exception($"after a click: '{button.Content}', {controller.AnalysisUnits}");
            Click(button);   // settle-only: the units switch is view state on the UI thread
            if ((string?)button.Content != "Metric" || controller.AnalysisUnits != Units.Metric) throw new Exception("a second click did not return to Metric");
            _ = host.RunCommand(Imperial);
            if ((string?)button.Content != "Imperial") throw new Exception("the menu route did not update the item");
        });

        Pane("Units_KeyboardAccess_PaletteRowsAndFocusedItemTakeSpaceAndEnter", (controller, host, window) =>
        {
            var palette = CommandTable.PaletteEntries().Where(entry => entry.Menu == "Units").Select(entry => entry.Id).ToList();
            if (!palette.SequenceEqual([Metric, Imperial])) throw new Exception("palette rows: " + string.Join(", ", palette));
            var button = Need<Button>(host.StatusStrip, "UnitsButton");
            if (!button.Focusable || !button.IsTabStop) throw new Exception("the status item is not a tab stop");
            foreach (var pressed in new[] { Avalonia.Input.Key.Space, Avalonia.Input.Key.Enter })   // settle-only: a key table; the press is in the loop body, and it changes view state on the UI thread
            {
                var before = controller.AnalysisUnits;
                button.Focus(NavigationMethod.Tab);
                button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = pressed, Source = button });
                button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = pressed, Source = button });
                if (controller.AnalysisUnits == before) throw new Exception($"{pressed} on the focused item did not toggle");
            }
        });
    }

    /// <summary>With CFDW_UNITS_CAPTURE_DIR set, saves the control's pixels there as a PNG (the track's evidence; off in the rings).</summary>
    private static void Capture(Control control, string name)
    {
        if (Environment.GetEnvironmentVariable("CFDW_UNITS_CAPTURE_DIR") is not { Length: > 0 } dir) return;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        control.UpdateLayout();
        var size = new Avalonia.PixelSize((int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height));
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
        bitmap.Render(control);
        bitmap.Save(Path.Combine(dir, name + ".png"));
    }

    // The store refuses a symlinked root so the root is used as given.
    private static string Root()
    {
        string path = Directory.CreateTempSubdirectory("units-").FullName;
        return path;
    }

    private static void WriteDisplay(string root, string json)
    {
        Directory.CreateDirectory(Path.Combine(root, "display"));
        File.WriteAllText(Path.Combine(root, "display", "display.json"), json);
    }

    /// <summary>One shell run on a fresh controller and a fresh store over <paramref name="root"/>: a restart.</summary>
    private static void Restart(string root, Action<ShellHost, WorkbenchController> body, Func<CfdWorkbench.Persistence.IProjectStore>? store = null)
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller, new CfdWorkbench.Persistence.PreferenceStore(root, store ?? (() => StoreSupport.Real())));
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            body(host, controller);
        }
        finally { window.Close(); }
    }

    private static List<ResultRow> Rows(WorkbenchController controller) =>
        controller.AnalysisView.Groups.SelectMany(group => group.Rows).ToList();

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static List<NativeMenuItem> Cfd(NativeMenu menu) => menu.Items.OfType<NativeMenuItem>().ToList();

    private static void RequireChecked(List<NativeMenuItem> items, bool metric, bool imperial, string when)
    {
        if (items[0].IsChecked != metric || items[1].IsChecked != imperial)
            throw new Exception($"{when}: Metric {items[0].IsChecked}, Imperial {items[1].IsChecked}");
    }
}

public static class ShellWave6FoundationTests
{
    public static void Run()
    {
        DesktopChecks.Check("Wave6F0_StatusStripUnitsAlwaysVisible_AndControllerDefaultsToRiderKgAndKnots", () =>
        {
            using var controller = new WorkbenchController();
            if (controller.UnitPreferences != UnitPreferences.RiderDefault(Units.Metric))
                throw new InvalidOperationException($"Expected RiderDefault(Metric), got {controller.UnitPreferences}");

            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);

                var unitsItem = host.StatusStrip.FindControl<Control>("UnitsItem")
                    ?? throw new InvalidOperationException("UnitsItem missing");
                var unitsBtn = host.StatusStrip.FindControl<Button>("UnitsButton")
                    ?? throw new InvalidOperationException("UnitsButton missing");
                if (!unitsItem.IsVisible || !Equals(unitsBtn.Content, "Metric"))
                    throw new InvalidOperationException($"Expected visible UnitsItem 'Metric' before foil open, got visible={unitsItem.IsVisible}, content={unitsBtn.Content}");

                string? tip = ToolTip.GetTip(unitsBtn) as string;
                if (string.IsNullOrWhiteSpace(tip) || !tip.Contains("kg", StringComparison.Ordinal))
                    throw new InvalidOperationException($"UnitsButton tooltip missing kg hint: '{tip}'");
            }
            finally
            {
                window.Close();
            }
        });

        DesktopChecks.Check("Wave6F0_InfeasibleGrillCard_AccessibleTooltips_SuggestedSelection_AndResidualBanner", () =>
        {
            var reports = new List<StatusReport>();
            InfeasibleGrillAdjustment? committed = null;
            var card = new InfeasibleGrillCard
            {
                OnStatusReported = r => reports.Add(r),
                OnAdjustmentCommitted = a => committed = a
            };

            var window = new Window { Content = card, Width = 960, Height = 720 };
            try
            {
                window.Show();
                var input = new InfeasibleGrillInput(
                    Discipline: "wingfoil-surf",
                    RiderMassKg: 90.0,
                    GearMassKg: 8.0,
                    MaxSpanMm: 950.0,
                    TargetAreaCm2: 680.0,
                    MinAspectRatio: 8.5,
                    MaxAspectRatio: 11.0,
                    TakeoffSpeedKnots: 11.0,
                    TopSpeedKnots: 21.0,
                    TipTaperRatio: 0.22,
                    FailureSummaries: ["outer tip lift negative at 21 kn"]);
                card.BindSession(input, focusFirstOption: true);
                Settle(window);

                if (!card.IsVisible || card.Plan is null || card.Plan.Questions.Count < 3)
                    throw new InvalidOperationException("InfeasibleGrillCard did not bind >= 3 tradeoff questions");
                if (reports.Count == 0)
                    throw new InvalidOperationException("InfeasibleGrillCard emitted no polite StatusReport announcement on bind");

                foreach (var ctrl in card.GetVisualDescendants().Where(c => c is Button or RadioButton or TextBox).Cast<Control>())
                {
                    string? tip = ToolTip.GetTip(ctrl) as string;
                    string? a11y = AutomationProperties.GetName(ctrl);
                    if (string.IsNullOrWhiteSpace(tip) || string.IsNullOrWhiteSpace(a11y))
                        throw new InvalidOperationException($"Grill control '{ctrl.Name}' missing tooltip ('{tip}') or AutomationProperties.Name ('{a11y}')");
                    if (!Lab01CopyLint.CheckText(tip).Passed || !Lab01CopyLint.CheckText(a11y).Passed)
                        throw new InvalidOperationException($"Grill control '{ctrl.Name}' failed LAB-01 copy check");
                }

                card.SelectAllSuggested();
                Settle(window);
                var applyBtn = card.FindControl<Button>("GrillApplyRerunButton")
                    ?? throw new InvalidOperationException("GrillApplyRerunButton missing");
                applyBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                DesktopChecks.PumpToCompletion(Task.CompletedTask, "apply choices", TimeSpan.FromSeconds(5));
                Settle(window);

                if (committed is null || !committed.WingSlashCommand.StartsWith("/wing council ", StringComparison.Ordinal))
                    throw new InvalidOperationException("Clicking Apply choices & Re-run Design did not commit adjustment");

                card.SetBusy(true, "Re-running design with updated parameters…");
                if (!card.IsBusy || applyBtn.IsEnabled)
                    throw new InvalidOperationException("SetBusy(true) did not disable GrillApplyRerunButton");

                card.ShowResidualOutcome("Residual gap: top-speed cavitation still tight at 25 kn.");
                Settle(window);
                var warnBand = card.FindControl<Border>("GrillResidualWarningBand")
                    ?? throw new InvalidOperationException("GrillResidualWarningBand missing");
                if (card.IsBusy || !warnBand.IsVisible)
                    throw new InvalidOperationException("ShowResidualOutcome did not unbusy card and show GrillResidualWarningBand");
            }
            finally
            {
                window.Close();
            }
        });

        DesktopChecks.Check("Wave6F0_PerformanceCurveChart_RendersDualAxisLiftAndDrag_AcrossAllThemes", () =>
        {
            var chart = new PerformanceCurveChart { Width = 720, Height = 360 };
            var series = new[]
            {
                new SweepCurveSeries(
                    "total-lift", "Total Lift (kg)", 2.0, "°", 0,
                    [
                        new SweepSeriesSegment([new SweepPlotPoint(0, 10.0, 62.0, null, "10 kn")]),
                        new SweepSeriesSegment([new SweepPlotPoint(2, 18.0, 198.0, null, "18 kn")])
                    ],
                    [], [],
                    [new SweepGapMarker(1, 14.0, "ANA-SOLVE", "Failed at 14 kn", "Case 2 failed")])
                {
                    UseSecondaryYAxis = false,
                    ValueUnit = "kg"
                },
                new SweepCurveSeries(
                    "total-drag", "Total Drag (kg)", 2.0, "°", 1,
                    [
                        new SweepSeriesSegment([new SweepPlotPoint(0, 10.0, 3.1, 3.4, "10 kn")]),
                        new SweepSeriesSegment([new SweepPlotPoint(2, 18.0, 8.9, 9.5, "18 kn")])
                    ],
                    [], [], [])
                {
                    UseSecondaryYAxis = true,
                    ValueUnit = "kg"
                }
            };
            var data = new SweepChartData(
                SweepCurveMetric.LiftAndDrag,
                SweepXAxis.Speed,
                "Total Lift & Drag vs Velocity (α 2°)",
                "Left axis: Total Lift (kg) · Right axis: Total Drag (kg)",
                "Velocity (kn)",
                "Lift (kg)",
                null,
                series,
                [],
                null)
            {
                SecondaryYAxisLabel = "Drag (kg)",
                AvailableAlphasDeg = [0.0, 2.0, 4.0],
                SelectedAlphaDeg = 2.0
            };

            var window = new Window { Content = chart, Width = 760, Height = 400 };
            try
            {
                window.Show();
                chart.Update(data, selectedCaseIndex: 0);
                foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark, NativeReviewThemes.HighContrast })
                {
                    window.RequestedThemeVariant = theme;
                    Settle(window);
                    using var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(720, 360));
                    bmp.Render(chart);
                    if (chart.RenderedSegmentCount != 4 || chart.RenderedGapCount != 1)
                        throw new InvalidOperationException($"Theme {theme}: expected 4 segments & 1 gap, got {chart.RenderedSegmentCount} & {chart.RenderedGapCount}");
                    if (chart.LastEndLabelPositions.Count != 2)
                        throw new InvalidOperationException($"Theme {theme}: expected 2 direct end labels, got {chart.LastEndLabelPositions.Count}");
                }
            }
            finally
            {
                window.Close();
            }
        });

        DesktopChecks.Check("Wave6F0c_SolverSetup_RecognizesFourProviderKeys_AndOpenSolverSetupNeverResetsHasApiKey", () =>
        {
            using var controller = new WorkbenchController();
            var creds = controller.Assistant.Credentials;
            creds.WriteKey(CfdWorkbench.Core.Assistant.AssistantProviderKind.GoogleGemini, "test-gemini-key-wave6-solver-check-123456");
            creds.WriteKey(CfdWorkbench.Core.Assistant.AssistantProviderKind.OpenAiCompatible, "test-openai-key-wave6-solver-check-123456");
            creds.WriteKey(CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic, "test-anthropic-key-wave6-solver-check-1234");
            creds.WriteKey(CfdWorkbench.Core.Assistant.AssistantProviderKind.XaiGrok, "test-xai-grok-key-wave6-solver-check-12345");

            var multiSettings = new CfdWorkbench.Core.Assistant.AssistantSettings(
                Format: CfdWorkbench.Core.Assistant.AssistantSettings.FormatId,
                Version: CfdWorkbench.Core.Assistant.AssistantSettings.CurrentVersion,
                Providers:
                [
                    new(CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic, true, CfdWorkbench.Core.Assistant.AssistantSettings.DefaultAnthropicEndpoint, "claude-fable-5-2"),
                    new(CfdWorkbench.Core.Assistant.AssistantProviderKind.OpenAiCompatible, true, CfdWorkbench.Core.Assistant.AssistantSettings.DefaultOpenAiEndpoint, "gpt-6.3-astra"),
                    new(CfdWorkbench.Core.Assistant.AssistantProviderKind.GoogleGemini, true, CfdWorkbench.Core.Assistant.AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon"),
                    new(CfdWorkbench.Core.Assistant.AssistantProviderKind.XaiGrok, true, CfdWorkbench.Core.Assistant.AssistantSettings.DefaultXaiEndpoint, "grok-4.7")
                ],
                ActiveProvider: null,
                CouncilRoster:
                [
                    CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic,
                    CfdWorkbench.Core.Assistant.AssistantProviderKind.OpenAiCompatible,
                    CfdWorkbench.Core.Assistant.AssistantProviderKind.GoogleGemini,
                    CfdWorkbench.Core.Assistant.AssistantProviderKind.XaiGrok
                ],
                CoordinatorProvider: CfdWorkbench.Core.Assistant.AssistantProviderKind.GoogleGemini,
                EvalReceipts: []);
            controller.Assistant.SettingsStore.SaveSettingsAsync(multiSettings).GetAwaiter().GetResult();

            // Even BEFORE RefreshStatusAsync runs, HasApiKey is true because keys exist in credentials;
            // and OpenSolverSetup() (which lazily calls BindService(service)) must NOT clobber HasApiKey to false!
            if (!controller.Assistant.HasApiKey)
                throw new InvalidOperationException("Expected controller.Assistant.HasApiKey == true when 4 provider keys exist before RefreshStatusAsync");

            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                host.OpenSolverSetup();
                Settle(window);
                if (!host.SolverSetup.HasApiKey)
                    throw new InvalidOperationException("OpenSolverSetup clobbered SolverSetup.HasApiKey to false!");

                controller.Assistant.RefreshStatusAsync().GetAwaiter().GetResult();
                Settle(window);
                if (controller.Assistant.CurrentSettings.ActiveProvider != CfdWorkbench.Core.Assistant.AssistantProviderKind.GoogleGemini)
                    throw new InvalidOperationException($"Expected RefreshStatusAsync to resolve ActiveProvider to CoordinatorProvider GoogleGemini, got {controller.Assistant.CurrentSettings.ActiveProvider}");
                if (!host.SolverSetup.HasApiKey)
                    throw new InvalidOperationException("SolverSetup.HasApiKey false after RefreshStatusAsync");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
