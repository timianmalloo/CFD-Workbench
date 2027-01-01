using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Analysis;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Sweeps;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-365: the water stated by a project brief reaches Analysis, Run and the sweep form via the same rule as
/// <c>cfd-run emit</c>; unstated water marks itself as a default; user-typed values win on return; opening a second
/// project adopts its water; stored runs and sweeps keep their recorded water.
/// </summary>
public static class ProjectWaterTests
{
    private static readonly WaterRecord Salt15 = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);

    public static void RunAnalysis()
    {
        DesktopChecks.Check("ProjectWater_Analysis_Fresh22_Salt22_MatchesCliEmit_AndKeepsOldSolvedRun", CheckAnalysisStatedAndStored);
        DesktopChecks.Check("ProjectWater_Analysis_NoWaterStated_DefaultMarkedInWords", CheckAnalysisDefault);
        DesktopChecks.Check("ProjectWater_Analysis_TypedWinsOnReturn_SecondProjectReplaces", CheckAnalysisTypedAndSecondProject);
    }

    public static void RunCfdRun()
    {
        DesktopChecks.Check("ProjectWater_Run_Fresh22_Salt22_MatchesCliEmit_AndKeepsOldSolvedRun", CheckRunStatedAndStored);
        DesktopChecks.Check("ProjectWater_Run_NoWaterStated_DefaultMarkedInWords", CheckRunDefault);
        DesktopChecks.Check("ProjectWater_Run_TypedWinsOnReturn_SecondProjectReplaces", CheckRunTypedAndSecondProject);
    }

    public static void RunSweeps()
    {
        DesktopChecks.Check("ProjectWater_Sweeps_Fresh22_Salt22_MatchesCliEmit_AndKeepsOldExperiment", CheckSweepsStatedAndStored);
        DesktopChecks.Check("ProjectWater_Sweeps_NoWaterStated_DefaultMarkedInWords", CheckSweepsDefault);
        DesktopChecks.Check("ProjectWater_Sweeps_TypedWinsOnReturn_SecondProjectReplaces", CheckSweepsTypedAndSecondProject);
    }

    // ---- Analysis ----

    private static void CheckAnalysisStatedAndStored()
    {
        string dir = TestTemp.NewDirectory("fr365-ana-stated-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: true);
        string salt22Path = SaveProject(dir, "salt22.cfdw.json", "90 kg rider in salt water at 22 °C", withStoredRecords: false);
        var emitFresh22 = EmitWater(fresh22Path, dir, "emit-fresh22");
        var emitSalt22 = EmitWater(salt22Path, dir, "emit-salt22");

        var method = new ProductWingMethod(SmallSettings());
        using var controller = new WorkbenchController(analysisMethod: method);
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, fresh22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);

            var band = Band(host);
            Require(controller.AnalysisWater == emitFresh22, $"Analysis fresh 22 controller water: {controller.AnalysisWater} vs emit {emitFresh22}");
            Require(band.BuildWater() == emitFresh22, $"Analysis fresh 22 band water: {band.BuildWater()} vs emit {emitFresh22}");
            Require(band.FindControl<ComboBox>("WaterInput")!.SelectedIndex == 1, "Analysis fresh 22 WaterInput must select Fresh");
            var tempBox = band.FindControl<TextBox>("WaterTempInput") ?? throw new Exception("ConditionsBand missing WaterTempInput");
            Require(tempBox.Text == "22", $"Analysis fresh 22 WaterTempInput expected '22', got '{tempBox.Text}'");
            var defaultNote = band.FindControl<TextBlock>("WaterDefaultNote") ?? throw new Exception("ConditionsBand missing WaterDefaultNote");
            Require(!defaultNote.IsVisible, $"Analysis fresh 22 must not mark default: '{defaultNote.Text}'");

            var derived = OperatingPoints.Derive(band.BuildOperatingPoint(), emitFresh22, controller.Estimates!.MeanChordMeters);
            string expectedRe = "Re_ref " + derived.ReRef.Value!.Value.ToString("0.###E+0", System.Globalization.CultureInfo.InvariantCulture);
            Require(band.FindControl<TextBlock>("DerivedRe")!.Text == expectedRe,
                $"Analysis fresh 22 DerivedRe expected '{expectedRe}', got '{band.FindControl<TextBlock>("DerivedRe")!.Text}'");

            // Requirement 4: old solved Analysis run keeps salt 15 °C and intact key.
            var stored = controller.ActiveSession.ReadRuns().Runs.Single();
            Require(stored.Run.Water == Salt15, $"Old solved Analysis run water changed to {stored.Run.Water}");
            Require(RunRecord.RecomputedKey(stored.Run) == stored.Run.RunKey, "Old solved Analysis run key changed");
            Require(controller.AnalysisView.State == RunState.Historical, "Old salt-15 run must be Historical under fresh-22 water");

            // Salt 22 project.
            OpenProject(controller, salt22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(controller.AnalysisWater == emitSalt22, $"Analysis salt 22 controller water: {controller.AnalysisWater} vs emit {emitSalt22}");
            Require(band.BuildWater() == emitSalt22, $"Analysis salt 22 band water: {band.BuildWater()} vs emit {emitSalt22}");
            Require(band.FindControl<ComboBox>("WaterInput")!.SelectedIndex == 0, "Analysis salt 22 WaterInput must select Salt");
            Require(tempBox.Text == "22", $"Analysis salt 22 WaterTempInput expected '22', got '{tempBox.Text}'");
            Require(!defaultNote.IsVisible, $"Analysis salt 22 must not mark default: '{defaultNote.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckAnalysisDefault()
    {
        string dir = TestTemp.NewDirectory("fr365-ana-default-");
        string unstatedPath = SaveProject(dir, "unstated.cfdw.json", briefText: null, withStoredRecords: false);
        var emitUnstated = EmitWater(unstatedPath, dir, "emit-unstated");

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, unstatedPath, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);

            var band = Band(host);
            Require(controller.AnalysisWater == emitUnstated && emitUnstated == Salt15,
                $"Analysis default water mismatch: {controller.AnalysisWater} vs emit {emitUnstated}");
            Require(band.BuildWater() == emitUnstated, $"Analysis default band water mismatch: {band.BuildWater()}");
            var tempBox = band.FindControl<TextBox>("WaterTempInput") ?? throw new Exception("ConditionsBand missing WaterTempInput");
            Require(tempBox.Text == "15", $"Analysis default temp expected '15', got '{tempBox.Text}'");
            var defaultNote = band.FindControl<TextBlock>("WaterDefaultNote") ?? throw new Exception("ConditionsBand missing WaterDefaultNote");
            Require(defaultNote.IsVisible && (defaultNote.Text?.Contains("default", StringComparison.OrdinalIgnoreCase) == true),
                $"Analysis default form must say default in words: visible={defaultNote.IsVisible} text='{defaultNote.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckAnalysisTypedAndSecondProject()
    {
        string dir = TestTemp.NewDirectory("fr365-ana-typed-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: false);
        string salt22Path = SaveProject(dir, "salt22.cfdw.json", "90 kg rider in salt water at 22 °C", withStoredRecords: false);
        string unstatedPath = SaveProject(dir, "unstated.cfdw.json", briefText: null, withStoredRecords: false);
        var emitSalt22 = EmitWater(salt22Path, dir, "emit-salt22");
        var typedSalt18 = WaterTable.At(18, OperatingPoints.SaltSalinityGPerKg);

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, fresh22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);

            var band = Band(host);
            var waterBox = band.FindControl<ComboBox>("WaterInput")!;
            var tempBox = band.FindControl<TextBox>("WaterTempInput") ?? throw new Exception("ConditionsBand missing WaterTempInput");
            var defaultNote = band.FindControl<TextBlock>("WaterDefaultNote") ?? throw new Exception("ConditionsBand missing WaterDefaultNote");

            // Person types Salt 18 °C; must survive switching away and returning.
            waterBox.SelectedIndex = 0;
            tempBox.Text = "18";
            Settle(host, window);
            Require(controller.AnalysisWater == typedSalt18 && band.BuildWater() == typedSalt18,
                $"Typed water did not apply: {controller.AnalysisWater}");
            Require(!defaultNote.IsVisible, "Typed water must not show default");

            controller.EnterCad();
            Settle(host, window);
            controller.EnterRun();
            Settle(host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(controller.AnalysisWater == typedSalt18 && band.BuildWater() == typedSalt18 &&
                waterBox.SelectedIndex == 0 && tempBox.Text == "18",
                $"Typed water overwritten on return: controller={controller.AnalysisWater} band={band.BuildWater()} text='{tempBox.Text}'");

            // Opening a second project adopts the second project's water.
            OpenProject(controller, salt22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(controller.AnalysisWater == emitSalt22 && band.BuildWater() == emitSalt22 &&
                waterBox.SelectedIndex == 0 && tempBox.Text == "22" && !defaultNote.IsVisible,
                $"Second project water not adopted: controller={controller.AnalysisWater} text='{tempBox.Text}'");

            // Opening an unstated project restores default and marks it.
            OpenProject(controller, unstatedPath, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(controller.AnalysisWater == Salt15 && band.BuildWater() == Salt15 &&
                defaultNote.IsVisible && defaultNote.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Unstated second project did not mark default: {controller.AnalysisWater} note='{defaultNote.Text}'");
        }
        finally { CloseWindow(window); }
    }

    // ---- Run area ----

    private static void CheckRunStatedAndStored()
    {
        string dir = TestTemp.NewDirectory("fr365-run-stated-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: true);
        string salt22Path = SaveProject(dir, "salt22.cfdw.json", "90 kg rider in salt water at 22 °C", withStoredRecords: false);
        var emitFresh22 = EmitWater(fresh22Path, dir, "emit-fresh22");
        var emitSalt22 = EmitWater(salt22Path, dir, "emit-salt22");

        using var controller = new WorkbenchController();
        var (host, window) = ShowWindow(controller);
        try
        {
            var view = host.ModelView.RunView;
            OpenProject(controller, fresh22Path, host, window);
            controller.EnterRun();
            Settle(host, window);

            var waterText = view.FindControl<TextBlock>("RunWaterText") ?? throw new Exception("RunWorkspaceView missing RunWaterText");
            Require(waterText.IsVisible && waterText.Text!.Contains("Fresh", StringComparison.Ordinal) &&
                waterText.Text.Contains("22", StringComparison.Ordinal) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run fresh 22 water label wrong: '{waterText.Text}'");

            var beforeRuns = controller.ReadCfdLedger().Runs;
            Require(beforeRuns.Count == 1 && beforeRuns[0].Run.Water == Salt15, "Fixture must have 1 old salt-15 CFD run");

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 2);
            var afterRuns = controller.ReadCfdLedger().Runs;
            Require(afterRuns[^1].Run.Water == emitFresh22, $"New CFD run water {afterRuns[^1].Run.Water} != emit {emitFresh22}");
            Require(afterRuns[0].Run.Water == Salt15 && CfdRunRecords.VerifyRun(afterRuns[0].Run),
                "Old solved CFD run must keep salt 15 °C and remain intact");

            // Salt 22 project.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterRun();
            Settle(host, window);
            Require(waterText.IsVisible && waterText.Text!.Contains("Salt", StringComparison.Ordinal) &&
                waterText.Text.Contains("22", StringComparison.Ordinal) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run salt 22 water label wrong: '{waterText.Text}'");

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == emitSalt22,
                $"Salt 22 CFD run water {controller.ReadCfdLedger().Runs[^1].Run.Water} != emit {emitSalt22}");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckRunDefault()
    {
        string dir = TestTemp.NewDirectory("fr365-run-default-");
        string unstatedPath = SaveProject(dir, "unstated.cfdw.json", briefText: null, withStoredRecords: false);
        var emitUnstated = EmitWater(unstatedPath, dir, "emit-unstated");

        using var controller = new WorkbenchController();
        var (host, window) = ShowWindow(controller);
        try
        {
            var view = host.ModelView.RunView;
            OpenProject(controller, unstatedPath, host, window);
            controller.EnterRun();
            Settle(host, window);

            var waterText = view.FindControl<TextBlock>("RunWaterText") ?? throw new Exception("RunWorkspaceView missing RunWaterText");
            Require(waterText.IsVisible && waterText.Text!.Contains("default", StringComparison.OrdinalIgnoreCase) &&
                waterText.Text.Contains("Salt", StringComparison.Ordinal) && waterText.Text.Contains("15", StringComparison.Ordinal),
                $"Run default water must say default in words: '{waterText.Text}'");

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == emitUnstated && emitUnstated == Salt15,
                $"Default CFD run water {controller.ReadCfdLedger().Runs[^1].Run.Water} != emit {emitUnstated}");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckRunTypedAndSecondProject()
    {
        string dir = TestTemp.NewDirectory("fr365-run-typed-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: false);
        string salt22Path = SaveProject(dir, "salt22.cfdw.json", "90 kg rider in salt water at 22 °C", withStoredRecords: false);
        var emitSalt22 = EmitWater(salt22Path, dir, "emit-salt22");
        var typedSalt18 = WaterTable.At(18, OperatingPoints.SaltSalinityGPerKg);

        using var controller = new WorkbenchController();
        var (host, window) = ShowWindow(controller);
        try
        {
            var view = host.ModelView.RunView;
            OpenProject(controller, fresh22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            var band = Band(host);
            band.FindControl<ComboBox>("WaterInput")!.SelectedIndex = 0;
            (band.FindControl<TextBox>("WaterTempInput") ?? throw new Exception("ConditionsBand missing WaterTempInput")).Text = "18";
            Settle(host, window);

            controller.EnterRun();
            Settle(host, window);
            controller.EnterCad();
            Settle(host, window);
            controller.EnterRun();
            Settle(host, window);

            var waterText = view.FindControl<TextBlock>("RunWaterText") ?? throw new Exception("RunWorkspaceView missing RunWaterText");
            Require(waterText.Text!.Contains("Salt", StringComparison.Ordinal) && waterText.Text.Contains("18", StringComparison.Ordinal) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run did not keep typed water on return: '{waterText.Text}'");

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == typedSalt18,
                $"Run did not solve with typed water: {controller.ReadCfdLedger().Runs[^1].Run.Water}");

            // Opening a second project adopts its water in Run.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterRun();
            Settle(host, window);
            Require(waterText.Text!.Contains("Salt", StringComparison.Ordinal) && waterText.Text.Contains("22", StringComparison.Ordinal) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run did not adopt second project water: '{waterText.Text}'");
            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == emitSalt22,
                $"Run second project water {controller.ReadCfdLedger().Runs[^1].Run.Water} != emit {emitSalt22}");
        }
        finally { CloseWindow(window); }
    }

    // ---- Sweep form ----

    private static void CheckSweepsStatedAndStored()
    {
        string dir = TestTemp.NewDirectory("fr365-swp-stated-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: true);
        string salt22Path = SaveProject(dir, "salt22.cfdw.json", "90 kg rider in salt water at 22 °C", withStoredRecords: false);
        var emitFresh22 = EmitWater(fresh22Path, dir, "emit-fresh22");
        var emitSalt22 = EmitWater(salt22Path, dir, "emit-salt22");

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, fresh22Path, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);

            var setup = host.ModelView.SweepsView.ExperimentSetup;
            var tempBox = setup.FindControl<TextBox>("WaterTempBox")!;
            var saltCheck = setup.FindControl<CheckBox>("SaltWaterCheck")!;
            var note = setup.FindControl<TextBlock>("WaterSourceNote") ?? throw new Exception("ExperimentSetupView missing WaterSourceNote");

            Require(saltCheck.IsChecked == false && tempBox.Text == "22",
                $"Sweep fresh 22 form mismatch: salt={saltCheck.IsChecked} temp='{tempBox.Text}'");
            Require(controller.Sweeps.Preview?.Definition.Water == emitFresh22,
                $"Sweep fresh 22 preview water {controller.Sweeps.Preview?.Definition.Water} != emit {emitFresh22}");
            Require(!note.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep fresh 22 must not mark default: '{note.Text}'");

            // Requirement 4: old stored sweep experiment keeps salt 15 °C.
            var stored = controller.Sweeps.Experiments.Single();
            Require(stored.Experiment.Definition.Water == Salt15,
                $"Old stored sweep water changed to {stored.Experiment.Definition.Water}");

            // Salt 22 project.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);
            Require(saltCheck.IsChecked == true && tempBox.Text == "22",
                $"Sweep salt 22 form mismatch: salt={saltCheck.IsChecked} temp='{tempBox.Text}'");
            Require(controller.Sweeps.Preview?.Definition.Water == emitSalt22,
                $"Sweep salt 22 preview water {controller.Sweeps.Preview?.Definition.Water} != emit {emitSalt22}");
            Require(!note.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep salt 22 must not mark default: '{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckSweepsDefault()
    {
        string dir = TestTemp.NewDirectory("fr365-swp-default-");
        string unstatedPath = SaveProject(dir, "unstated.cfdw.json", briefText: null, withStoredRecords: false);
        var emitUnstated = EmitWater(unstatedPath, dir, "emit-unstated");

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, unstatedPath, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);

            var setup = host.ModelView.SweepsView.ExperimentSetup;
            var tempBox = setup.FindControl<TextBox>("WaterTempBox")!;
            var saltCheck = setup.FindControl<CheckBox>("SaltWaterCheck")!;
            var note = setup.FindControl<TextBlock>("WaterSourceNote") ?? throw new Exception("ExperimentSetupView missing WaterSourceNote");

            Require(saltCheck.IsChecked == true && tempBox.Text == "15",
                $"Sweep default form mismatch: salt={saltCheck.IsChecked} temp='{tempBox.Text}'");
            Require(controller.Sweeps.Preview?.Definition.Water == emitUnstated && emitUnstated == Salt15,
                $"Sweep default preview water {controller.Sweeps.Preview?.Definition.Water} != emit {emitUnstated}");
            Require(note.IsVisible && note.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep default must say default in words: visible={note.IsVisible} text='{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckSweepsTypedAndSecondProject()
    {
        string dir = TestTemp.NewDirectory("fr365-swp-typed-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: false);
        string salt22Path = SaveProject(dir, "salt22.cfdw.json", "90 kg rider in salt water at 22 °C", withStoredRecords: false);
        string unstatedPath = SaveProject(dir, "unstated.cfdw.json", briefText: null, withStoredRecords: false);
        var emitSalt22 = EmitWater(salt22Path, dir, "emit-salt22");
        var typedSalt19 = WaterTable.At(19, OperatingPoints.SaltSalinityGPerKg);

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, fresh22Path, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);

            var setup = host.ModelView.SweepsView.ExperimentSetup;
            var tempBox = setup.FindControl<TextBox>("WaterTempBox")!;
            var saltCheck = setup.FindControl<CheckBox>("SaltWaterCheck")!;
            var note = setup.FindControl<TextBlock>("WaterSourceNote") ?? throw new Exception("ExperimentSetupView missing WaterSourceNote");

            // Person types Salt 19 °C; must survive switching away and returning.
            saltCheck.IsChecked = true;
            tempBox.Text = "19";
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == typedSalt19,
                $"Sweep typed water did not apply: {controller.Sweeps.Preview?.Definition.Water}");
            Require(!note.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep typed water must not mark default: '{note.Text}'");

            controller.EnterCad();
            Settle(host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            controller.EnterSweeps();
            Settle(host, window);
            Require(saltCheck.IsChecked == true && tempBox.Text == "19" &&
                controller.Sweeps.Preview?.Definition.Water == typedSalt19,
                $"Sweep typed water overwritten on return: salt={saltCheck.IsChecked} temp='{tempBox.Text}' water={controller.Sweeps.Preview?.Definition.Water}");

            // Opening a second project adopts its water.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);
            Require(saltCheck.IsChecked == true && tempBox.Text == "22" &&
                controller.Sweeps.Preview?.Definition.Water == emitSalt22 &&
                !note.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep second project did not adopt salt 22: salt={saltCheck.IsChecked} temp='{tempBox.Text}' water={controller.Sweeps.Preview?.Definition.Water}");

            // Opening an unstated project restores default and marks it.
            OpenProject(controller, unstatedPath, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);
            Require(saltCheck.IsChecked == true && tempBox.Text == "15" &&
                controller.Sweeps.Preview?.Definition.Water == Salt15 &&
                note.IsVisible && note.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep unstated second project did not mark default: text='{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    // ---- Shared fixtures & CLI emit oracle ----

    private static string SaveProject(string dir, string fileName, string? briefText, bool withStoredRecords)
    {
        string path = Path.Combine(dir, fileName);
        using var session = new AuthoringSession();
        session.Open(CfdWorkbench.Cli.Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), false);
        if (withStoredRecords)
        {
            var method = new ProductWingMethod(SmallSettings());
            var analysis = new AnalysisService(session, method);
            Task.Run(() => analysis.EvaluateAsync(OperatingPoints.Custom(5.14, 2, null), Salt15, Tier.VlmStrip, new Scope.Wing(), CancellationToken.None))
                .WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();

            var snap = session.Snapshot();
            string runId = Guid.NewGuid().ToString("D");
            var now = DateTimeOffset.UtcNow;
            IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(runId, now)];
            foreach (var state in new[] { CfdRunState.Readiness, CfdRunState.Meshing, CfdRunState.MeshGate, CfdRunState.Solving, CfdRunState.Harvesting, CfdRunState.Completed })
                events = CfdRunStateMachine.AppendEvent(events, state, now);
            var inputs = new RunInputs(snap.AcceptedId, snap.SurfaceHash, [new string('a', 64)], "cfdw-cv/2", "rule-a/1");
            var op = OperatingPoints.Custom(7.0, 3.0, 0.5);
            string cmh = Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(runId));
            string key = CfdRunRecords.ComputeRunKey(inputs, Salt15, op, CfdCaseModels.OpenFoamPin, cmh);
            var cfdRun = CfdRunRecords.Seal(new CfdRunRecord(
                runId, null, null, 0, key, "", cmh, new string('c', 64),
                CfdCaseModels.OpenFoamPin, inputs, Salt15, op,
                new RunReference(0.12 * 0.012, 0.012, 0.12, "root-le", "x-aft,y-stbd,z-up"),
                null, null, new CfdRunResources(10_000, 1, 1000, 1.0, null), null, events,
                new CfdSectionSummary("Root", 0.0, 0.12, 0.012, 0.0, CfdSectionReferences.ExampleRootXfoil.DatBlake3, CfdCaseModels.SectionRecipe)));
            session.RecordCfdRun(cfdRun);

            var sweepService = new SweepService(session, method);
            var preview = SweepSchedule.BuildCartesian(session, method, SweepRecords.TierVlmStrip, [5.14], [2.0], Salt15, 0.5);
            _ = sweepService.Queue(preview, "Stored salt 15 sweep");
        }
        if (briefText is not null)
        {
            var brief = StudioBriefExtractor.ExtractFromPlainText(briefText).Document;
            session.RecordStudioSession(StudioRecords.FinalizeSession(new StudioSessionRecord(
                Guid.NewGuid().ToString("D"), "FR-365", DateTimeOffset.UtcNow,
                [StudioRecords.CreateFoilReqVersion(brief, "v1")], [], [], [], "")));
        }
        using var store = new ProjectStore(session);
        var save = Task.Run(() => store.SaveAsync(path, new SaveRequest(session.SaveImage(), null, Guid.NewGuid().ToString("D"))))
            .WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        Require(save.Code == "OK", $"Could not save fixture {fileName}: {save.Code}");
        return path;
    }

    private static WaterRecord EmitWater(string projectPath, string dir, string subDir)
    {
        using var output = new StringWriter();
        int exit = Task.Run(() => CfdWorkbench.Cli.Cli.RunAsync(
                ["cfd-run", "emit", projectPath, "--backend", "openfoam", "--out", Path.Combine(dir, subDir), "--speed", "7", "--json"],
                output))
            .WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        Require(exit == 0, $"cfd-run emit exited {exit}: {output}");
        using var doc = JsonDocument.Parse(output.ToString());
        return doc.RootElement.GetProperty("water").Deserialize<WaterRecord>(JsonSerializerOptions.Web)
            ?? throw new Exception("cfd-run emit output had no water record");
    }

    private static void OpenProject(WorkbenchController controller, string path, ShellHost host, Window window)
    {
        DesktopChecks.PumpToCompletion(controller.OpenPathAsync(path), "open " + Path.GetFileName(path), TimeSpan.FromSeconds(20));
        Settle(host, window);
    }

    private static void ClickRunAndWait(WorkbenchController controller, RunWorkspaceView view, ShellHost host, Window window, int expectedCount)
    {
        var button = view.FindControl<Button>("RunButton")!;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline && (controller.CfdRunInProgress || controller.ReadCfdLedger().Runs.Count < expectedCount))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(15);
        }
        PropertiesViewTests.WaitIdle(controller, window);
        Settle(host, window);
        Require(controller.ReadCfdLedger().Runs.Count == expectedCount,
            $"Expected {expectedCount} CFD runs after Run, got {controller.ReadCfdLedger().Runs.Count} (banner='{view.FindControl<TextBlock>("RunRefusalText")?.Text}')");
    }

    private static ConditionsBand Band(ShellHost host) => host.ModelView.FindControl<ConditionsBand>("AnalysisConditionsBand")!;

    private static RunSettings SmallSettings() => Settings.Default with { NSpanPerHalf = 4, NChord = 1, SectionEtas = null, SectionXs = null };

    private static (ShellHost Host, Window Window) ShowWindow(WorkbenchController controller)
    {
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1500, Height = 870 };
        window.Show();
        Settle(host, window);
        return (host, window);
    }

    private static void Settle(ShellHost host, Window window)
    {
        host.RefreshPanes();
        for (int pass = 0; pass < 6; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static void CloseWindow(Window window)
    {
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
