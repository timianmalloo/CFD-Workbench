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
        DesktopChecks.Check("ProjectWater_Analysis_BrackishSalinity_KeptAndShownInWords", CheckAnalysisBrackish);
        DesktopChecks.Check("ProjectWater_Analysis_BrackishExplicitSaltChoice_SetsStandardSeaSalinity", CheckAnalysisBrackishExplicitSaltChoice);
        DesktopChecks.Check("ProjectWater_Analysis_TypedSurvivesReseed_ShowsThreeStateOrigin", CheckAnalysisReseed);
        DesktopChecks.Check("ProjectWater_Analysis_UnreadableTempClearedWithProject", CheckAnalysisUnreadableCleared);
    }

    public static void RunCfdRun()
    {
        DesktopChecks.Check("ProjectWater_Run_Fresh22_Salt22_MatchesCliEmit_AndKeepsOldSolvedRun", CheckRunStatedAndStored);
        DesktopChecks.Check("ProjectWater_Run_NoWaterStated_DefaultMarkedInWords", CheckRunDefault);
        DesktopChecks.Check("ProjectWater_Run_TypedWinsOnReturn_SecondProjectReplaces", CheckRunTypedAndSecondProject);
        DesktopChecks.Check("ProjectWater_Run_BrackishAndReseed_KeepsSalinityAndTypedWater", CheckRunBrackishAndReseed);
        DesktopChecks.Check("ProjectWater_Run_InvalidAnalysisTemp_RefusesRunAndNamesTypedText", CheckRunInvalidAnalysisTempRefused);
    }

    public static void RunSweeps()
    {
        DesktopChecks.Check("ProjectWater_Sweeps_Fresh22_Salt22_MatchesCliEmit_AndKeepsOldExperiment", CheckSweepsStatedAndStored);
        DesktopChecks.Check("ProjectWater_Sweeps_NoWaterStated_DefaultMarkedInWords", CheckSweepsDefault);
        DesktopChecks.Check("ProjectWater_Sweeps_TypedWinsOnReturn_SecondProjectReplaces", CheckSweepsTypedAndSecondProject);
        DesktopChecks.Check("ProjectWater_Sweeps_BrackishAndReseed_KeepsSalinityAndTypedWater", CheckSweepsBrackishAndReseed);
        DesktopChecks.Check("ProjectWater_Sweeps_BrackishExplicitSaltProposal_SetsStandardSeaSalinity", CheckSweepsBrackishExplicitSaltProposal);
        DesktopChecks.Check("ProjectWater_Sweeps_BriefChangeInvalidatesPreview_BlocksQueueUntilRefreshed", CheckSweepsBriefStalesPreview);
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

            var derived = OperatingPoints.Derive(band.BuildOperatingPoint(), emitFresh22, controller.Estimates!.MeanChordMeters);
            string expectedRe = "Re_ref " + derived.ReRef.Value!.Value.ToString("0.###E+0", System.Globalization.CultureInfo.InvariantCulture);
            Require(band.FindControl<TextBlock>("DerivedRe")!.Text == expectedRe,
                $"Analysis fresh 22 DerivedRe expected '{expectedRe}', got '{band.FindControl<TextBlock>("DerivedRe")!.Text}'");

            var defaultNote = band.FindControl<TextBlock>("WaterDefaultNote") ?? throw new Exception("ConditionsBand missing WaterDefaultNote");
            Require(defaultNote.IsVisible && defaultNote.Text!.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !defaultNote.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Analysis fresh 22 must say from project: visible={defaultNote.IsVisible} text='{defaultNote.Text}'");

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
            Require(defaultNote.IsVisible && defaultNote.Text!.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !defaultNote.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Analysis salt 22 must say from project: visible={defaultNote.IsVisible} text='{defaultNote.Text}'");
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

            // Person types Salt 18 °C; must survive switching away and returning.
            waterBox.SelectedIndex = 0;
            tempBox.Text = "18";
            Settle(host, window);
            Require(controller.AnalysisWater == typedSalt18 && band.BuildWater() == typedSalt18,
                $"Typed water did not apply: {controller.AnalysisWater}");
            var defaultNote = band.FindControl<TextBlock>("WaterDefaultNote") ?? throw new Exception("ConditionsBand missing WaterDefaultNote");
            Require(defaultNote.IsVisible && defaultNote.Text!.Contains("typed", StringComparison.OrdinalIgnoreCase),
                $"Typed water must say typed: visible={defaultNote.IsVisible} text='{defaultNote.Text}'");

            controller.EnterCad();
            Settle(host, window);
            controller.EnterRun();
            Settle(host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(controller.AnalysisWater == typedSalt18 && band.BuildWater() == typedSalt18 &&
                waterBox.SelectedIndex == 0 && tempBox.Text == "18",
                $"Typed water overwritten on return: controller={controller.AnalysisWater} band={band.BuildWater()} text='{tempBox.Text}'");
            Require(defaultNote.IsVisible && defaultNote.Text!.Contains("typed", StringComparison.OrdinalIgnoreCase),
                $"Typed water label lost on return: '{defaultNote.Text}'");

            // Opening a second project adopts the second project's water.
            OpenProject(controller, salt22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(controller.AnalysisWater == emitSalt22 && band.BuildWater() == emitSalt22 &&
                waterBox.SelectedIndex == 0 && tempBox.Text == "22",
                $"Second project water not adopted: controller={controller.AnalysisWater} text='{tempBox.Text}'");
            Require(defaultNote.IsVisible && defaultNote.Text!.Contains("from project", StringComparison.OrdinalIgnoreCase),
                $"Second project must say from project: '{defaultNote.Text}'");

            // Opening an unstated project restores default and marks it.
            OpenProject(controller, unstatedPath, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(controller.AnalysisWater == Salt15 && band.BuildWater() == Salt15,
                $"Unstated second project water wrong: {controller.AnalysisWater}");
            Require(defaultNote.IsVisible && defaultNote.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Unstated second project did not mark default: {controller.AnalysisWater} note='{defaultNote.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckAnalysisBrackish()
    {
        string dir = TestTemp.NewDirectory("fr365-ana-brackish-");
        var brackish22 = WaterTable.At(22, 18.0);
        var brackish20 = WaterTable.At(20, 18.0);
        string path = SaveProject(dir, "brackish22.cfdw.json", briefText: null, withStoredRecords: false, goalWater: brackish22);
        var emitBrackish = EmitWater(path, dir, "emit-brackish22");
        Require(emitBrackish == brackish22, $"CLI emit brackish mismatch: {emitBrackish} vs {brackish22}");

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);

            var band = Band(host);
            Require(controller.AnalysisWater == emitBrackish, $"Analysis brackish controller water {controller.AnalysisWater} != emit {emitBrackish}");
            Require(band.BuildWater() == emitBrackish, $"Analysis brackish band water {band.BuildWater()} != emit {emitBrackish}");

            // Editing only temperature keeps the 18 g/kg salinity intact.
            var tempBox = band.FindControl<TextBox>("WaterTempInput") ?? throw new Exception("ConditionsBand missing WaterTempInput");
            var note = band.FindControl<TextBlock>("WaterDefaultNote") ?? throw new Exception("ConditionsBand missing WaterDefaultNote");
            Require(note.IsVisible && note.Text!.Contains("18 g/kg", StringComparison.Ordinal) &&
                note.Text.Contains("from project", StringComparison.OrdinalIgnoreCase),
                $"Analysis brackish form must show stated salinity and origin in words: '{note.Text}'");

            tempBox.Text = "20";
            Settle(host, window);
            Require(controller.AnalysisWater == brackish20 && band.BuildWater() == brackish20,
                $"Analysis temp edit clobbered brackish salinity: controller={controller.AnalysisWater} band={band.BuildWater()}");
            Require(note.IsVisible && note.Text!.Contains("18 g/kg", StringComparison.Ordinal) &&
                note.Text.Contains("typed", StringComparison.OrdinalIgnoreCase),
                $"Analysis brackish after temp edit must keep 18 g/kg and show typed temp: '{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckAnalysisBrackishExplicitSaltChoice()
    {
        string dir = TestTemp.NewDirectory("fr365-ana-brackish-salt-");
        var brackish22 = WaterTable.At(22, 18.0);
        var brackish20 = WaterTable.At(20, 18.0);
        var salt20 = WaterTable.At(20, OperatingPoints.SaltSalinityGPerKg);
        var fresh22 = WaterTable.At(22, 0.0);
        string path = SaveProject(dir, "brackish22.cfdw.json", briefText: null, withStoredRecords: false, goalWater: brackish22);

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);

            var band = Band(host);
            var waterBox = band.FindControl<ComboBox>("WaterInput")!;
            var tempBox = band.FindControl<TextBox>("WaterTempInput")!;
            var note = band.FindControl<TextBlock>("WaterDefaultNote")!;

            Require(controller.AnalysisWater == brackish22 && band.BuildWater() == brackish22,
                $"Analysis brackish initial water mismatch: {controller.AnalysisWater}");

            // Changing only temperature keeps 18 g/kg salinity.
            tempBox.Text = "20";
            Settle(host, window);
            Require(controller.AnalysisWater == brackish20 && band.BuildWater() == brackish20,
                $"Analysis temp edit clobbered 18 g/kg: controller={controller.AnalysisWater} band={band.BuildWater()}");

            // Choosing Salt directly from 18 g/kg must set standard seawater salinity (35.16504 g/kg), not keep 18.
            waterBox.SelectedIndex = 0;
            Settle(host, window);
            Require(controller.AnalysisWater == salt20 && band.BuildWater() == salt20,
                $"Analysis explicit Salt choice kept 18 g/kg: controller={controller.AnalysisWater} band={band.BuildWater()}");
            Require(note.IsVisible && note.Text!.Contains("typed", StringComparison.OrdinalIgnoreCase) &&
                !note.Text.Contains("18 g/kg", StringComparison.Ordinal),
                $"Analysis explicit Salt choice note wrong: '{note.Text}'");

            // Reopen 18 g/kg and choose Fresh directly -> 0 g/kg.
            OpenProject(controller, path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            waterBox.SelectedIndex = 1;
            Settle(host, window);
            Require(controller.AnalysisWater == fresh22 && band.BuildWater() == fresh22,
                $"Analysis explicit Fresh choice wrong: controller={controller.AnalysisWater} band={band.BuildWater()}");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckAnalysisReseed()
    {
        string dir = TestTemp.NewDirectory("fr365-ana-reseed-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: false);
        var typedSalt18 = WaterTable.At(18, OperatingPoints.SaltSalinityGPerKg);

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, fresh22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);

            var band = Band(host);
            band.FindControl<ComboBox>("WaterInput")!.SelectedIndex = 0;
            band.FindControl<TextBox>("WaterTempInput")!.Text = "18";
            Settle(host, window);
            Require(controller.AnalysisWater == typedSalt18 && band.BuildWater() == typedSalt18,
                $"Typed water did not apply before reseed: {controller.AnalysisWater}");

            controller.Setup.SetFlaggedAcknowledged(true);
            controller.Setup.IsSaltWater = false;
            controller.Setup.WaterTemperatureC = 24;
            Require(controller.Setup.SeedDesign() is not null, "Reseed failed: " + controller.Setup.ValidationError);
            Settle(host, window);

            Require(controller.AnalysisWater == typedSalt18 && band.BuildWater() == typedSalt18,
                $"Typed Analysis water lost after reseed: controller={controller.AnalysisWater} band={band.BuildWater()}");
            var note = band.FindControl<TextBlock>("WaterDefaultNote")!;
            Require(note.IsVisible && note.Text!.Contains("typed", StringComparison.OrdinalIgnoreCase),
                $"Analysis typed label lost after reseed: '{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckAnalysisUnreadableCleared()
    {
        string dir = TestTemp.NewDirectory("fr365-ana-unreadable-");
        var salt22 = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: false);
        string salt22SolvedPath = SaveProject(dir, "salt22-solved.cfdw.json", "90 kg rider in salt water at 22 °C", withStoredRecords: true, storedRunWater: salt22);

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, fresh22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);

            var band = Band(host);
            var tempBox = band.FindControl<TextBox>("WaterTempInput")!;
            tempBox.Text = "not-a-temp";
            Settle(host, window);
            Require(band.FindControl<TextBlock>("InputError")!.IsVisible, "Invalid temperature should show InputError");

            // Opening another project with a matching solved run must clear the unreadable temperature mark.
            OpenProject(controller, salt22SolvedPath, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(tempBox.Text == "22", $"Project B temp expected '22', got '{tempBox.Text}'");
            Require(!band.FindControl<TextBlock>("InputError")!.IsVisible, "Project B must clear InputError");
            Require(controller.AnalysisView.State == RunState.Current,
                $"Unreadable temp mark leaked into Project B: state={controller.AnalysisView.State} banner='{controller.AnalysisView.Banner}'");

            // Closing the foil and reopening must also clear an out-of-range temperature mark.
            tempBox.Text = "99";
            Settle(host, window);
            Require(controller.AnalysisView.State == RunState.Historical, "Out-of-range temp must mark Historical");
            controller.CloseFoil();
            Settle(host, window);
            OpenProject(controller, salt22SolvedPath, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            Require(tempBox.Text == "22" && controller.AnalysisView.State == RunState.Current,
                $"Unreadable temp mark survived CloseFoil: temp='{tempBox.Text}' state={controller.AnalysisView.State} banner='{controller.AnalysisView.Banner}'");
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

            var beforeRuns = controller.ReadCfdLedger().Runs;
            Require(beforeRuns.Count == 1 && beforeRuns[0].Run.Water == Salt15, "Fixture must have 1 old salt-15 CFD run");

            // Assert the water number first, then the words.
            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 2);
            var afterRuns = controller.ReadCfdLedger().Runs;
            Require(afterRuns[^1].Run.Water == emitFresh22, $"New CFD run water {afterRuns[^1].Run.Water} != emit {emitFresh22}");
            Require(afterRuns[0].Run.Water == Salt15 && CfdRunRecords.VerifyRun(afterRuns[0].Run),
                "Old solved CFD run must keep salt 15 °C and remain intact");

            var waterText = view.FindControl<TextBlock>("RunWaterText") ?? throw new Exception("RunWorkspaceView missing RunWaterText");
            Require(waterText.IsVisible && waterText.Text!.Contains("Fresh", StringComparison.Ordinal) &&
                waterText.Text.Contains("22", StringComparison.Ordinal) &&
                waterText.Text.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run fresh 22 water label wrong: '{waterText.Text}'");

            // Salt 22 project: water number first, then words.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterRun();
            Settle(host, window);

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == emitSalt22,
                $"Salt 22 CFD run water {controller.ReadCfdLedger().Runs[^1].Run.Water} != emit {emitSalt22}");
            Require(waterText.IsVisible && waterText.Text!.Contains("Salt", StringComparison.Ordinal) &&
                waterText.Text.Contains("22", StringComparison.Ordinal) &&
                waterText.Text.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run salt 22 water label wrong: '{waterText.Text}'");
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

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == emitUnstated && emitUnstated == Salt15,
                $"Default CFD run water {controller.ReadCfdLedger().Runs[^1].Run.Water} != emit {emitUnstated}");

            var waterText = view.FindControl<TextBlock>("RunWaterText") ?? throw new Exception("RunWorkspaceView missing RunWaterText");
            Require(waterText.IsVisible && waterText.Text!.Contains("default", StringComparison.OrdinalIgnoreCase) &&
                waterText.Text.Contains("Salt", StringComparison.Ordinal) && waterText.Text.Contains("15", StringComparison.Ordinal),
                $"Run default water must say default in words: '{waterText.Text}'");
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

            // Water number first, then words.
            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == typedSalt18,
                $"Run did not solve with typed water: {controller.ReadCfdLedger().Runs[^1].Run.Water}");

            var waterText = view.FindControl<TextBlock>("RunWaterText") ?? throw new Exception("RunWorkspaceView missing RunWaterText");
            Require(waterText.Text!.Contains("Salt", StringComparison.Ordinal) && waterText.Text.Contains("18", StringComparison.Ordinal) &&
                waterText.Text.Contains("typed", StringComparison.OrdinalIgnoreCase) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run did not keep typed water label on return: '{waterText.Text}'");

            // Opening a second project adopts its water in Run: water number first, then words.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterRun();
            Settle(host, window);
            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == emitSalt22,
                $"Run second project water {controller.ReadCfdLedger().Runs[^1].Run.Water} != emit {emitSalt22}");
            Require(waterText.Text!.Contains("Salt", StringComparison.Ordinal) && waterText.Text.Contains("22", StringComparison.Ordinal) &&
                waterText.Text.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !waterText.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Run did not adopt second project water label: '{waterText.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckRunBrackishAndReseed()
    {
        string dir = TestTemp.NewDirectory("fr365-run-brackish-");
        var brackish22 = WaterTable.At(22, 18.0);
        var typedSalt18 = WaterTable.At(18, OperatingPoints.SaltSalinityGPerKg);
        string brackishPath = SaveProject(dir, "brackish22.cfdw.json", briefText: null, withStoredRecords: false, goalWater: brackish22);
        var emitBrackish = EmitWater(brackishPath, dir, "emit-brackish22");

        using var controller = new WorkbenchController();
        var (host, window) = ShowWindow(controller);
        try
        {
            var view = host.ModelView.RunView;
            OpenProject(controller, brackishPath, host, window);
            controller.EnterRun();
            Settle(host, window);

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == emitBrackish,
                $"Run brackish water {controller.ReadCfdLedger().Runs[^1].Run.Water} != emit {emitBrackish}");
            var waterText = view.FindControl<TextBlock>("RunWaterText") ?? throw new Exception("RunWorkspaceView missing RunWaterText");
            Require(waterText.Text!.Contains("18 g/kg", StringComparison.Ordinal) &&
                waterText.Text.Contains("from project", StringComparison.OrdinalIgnoreCase),
                $"Run brackish label must show stated salinity and origin: '{waterText.Text}'");

            // Type Salt 18 °C, reseed the same project to Fresh 24 °C, and verify Run keeps typed Salt 18 °C.
            controller.ToggleAnalysis();
            Settle(host, window);
            var band = Band(host);
            band.FindControl<ComboBox>("WaterInput")!.SelectedIndex = 1;
            band.FindControl<ComboBox>("WaterInput")!.SelectedIndex = 0;
            band.FindControl<TextBox>("WaterTempInput")!.Text = "18";
            Settle(host, window);

            controller.Setup.SetFlaggedAcknowledged(true);
            controller.Setup.IsSaltWater = false;
            controller.Setup.WaterTemperatureC = 24;
            Require(controller.Setup.SeedDesign() is not null, "Reseed failed: " + controller.Setup.ValidationError);
            controller.EnterRun();
            Settle(host, window);

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 2);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == typedSalt18,
                $"Run lost typed water after reseed: {controller.ReadCfdLedger().Runs[^1].Run.Water}");
            Require(waterText.Text!.Contains("typed", StringComparison.OrdinalIgnoreCase),
                $"Run label after reseed must say typed: '{waterText.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckRunInvalidAnalysisTempRefused()
    {
        string dir = TestTemp.NewDirectory("fr365-run-badtemp-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: false);
        var fresh19 = WaterTable.At(19, 0.0);

        using var controller = new WorkbenchController();
        var (host, window) = ShowWindow(controller);
        try
        {
            var view = host.ModelView.RunView;
            var waterText = view.FindControl<TextBlock>("RunWaterText")!;
            var refusalBanner = view.FindControl<Border>("RunRefusalBanner")!;
            var refusalText = view.FindControl<TextBlock>("RunRefusalText")!;
            var runButton = view.FindControl<Button>("RunButton")!;

            OpenProject(controller, fresh22Path, host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            var band = Band(host);
            var tempBox = band.FindControl<TextBox>("WaterTempInput")!;

            foreach (var (typed, expectedToken) in new[] { ("warm", "warm"), ("99", "99"), ("", "blank") })
            {
                controller.ToggleAnalysis();
                Settle(host, window);
                tempBox.Text = typed;
                Settle(host, window);

                controller.EnterRun();
                Settle(host, window);

                // RunWaterText must not show the stale 22 °C or falsely call it typed; it names the unreadable text and asks for a valid temperature.
                Require(!waterText.Text!.Contains("22", StringComparison.Ordinal),
                    $"RunWaterText showed stale 22 for invalid temp '{typed}': '{waterText.Text}'");
                Require(waterText.Text.Contains(expectedToken, StringComparison.OrdinalIgnoreCase) &&
                    waterText.Text.Contains("cannot be read", StringComparison.OrdinalIgnoreCase) &&
                    waterText.Text.Contains("valid", StringComparison.OrdinalIgnoreCase),
                    $"RunWaterText must explain unreadable temp '{typed}' and ask for a valid one: '{waterText.Text}'");

                var factory = new StubSubstrateFactory(new StagingStubSubstrate());
                view.SubstrateFactory = factory;
                runButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PropertiesViewTests.WaitIdle(controller, window);
                Settle(host, window);

                Require(refusalBanner.IsVisible, $"Run must show refusal banner for invalid temp '{typed}'");
                Require(!refusalText.Text!.Contains("22", StringComparison.Ordinal),
                    $"RunRefusalText must not show stale 22 for invalid temp '{typed}': '{refusalText.Text}'");
                Require(refusalText.Text.Contains(expectedToken, StringComparison.OrdinalIgnoreCase) &&
                    refusalText.Text.Contains("cannot be read", StringComparison.OrdinalIgnoreCase) &&
                    refusalText.Text.Contains("valid", StringComparison.OrdinalIgnoreCase),
                    $"RunRefusalText must explain unreadable temp '{typed}' and ask for a valid one: '{refusalText.Text}'");
                Require(factory.CreateCalls == 0 && controller.ReadCfdLedger().Runs.Count == 0,
                    $"Run must not start or ask substrate for invalid temp '{typed}': calls={factory.CreateCalls} runs={controller.ReadCfdLedger().Runs.Count}");

                // Direct controller call must also refuse rather than silently solving with 22 °C.
                ContractError? directError = null;
                try
                {
                    controller.RunCfdCaseAsync(new StagingStubSubstrate(), CfdCaseKind.Section).GetAwaiter().GetResult();
                }
                catch (ContractError err) { directError = err; }
                Require(directError is { Code: "ANA-INPUT-WATER" } &&
                    (directError.Reason ?? directError.Message).Contains(expectedToken, StringComparison.OrdinalIgnoreCase) &&
                    !(directError.Reason ?? directError.Message).Contains("22", StringComparison.Ordinal),
                    $"RunCfdCaseAsync must refuse invalid temp '{typed}' with ANA-INPUT-WATER: {directError}");
                Require(controller.ReadCfdLedger().Runs.Count == 0,
                    $"Direct RunCfdCaseAsync recorded a run for invalid temp '{typed}'");
            }

            // Fixing the temperature in Analysis clears the refusal and starts with the shown number (19 °C).
            controller.ToggleAnalysis();
            Settle(host, window);
            tempBox.Text = "19";
            Settle(host, window);
            controller.EnterRun();
            Settle(host, window);

            Require(waterText.Text!.Contains("19", StringComparison.Ordinal) &&
                waterText.Text.Contains("typed", StringComparison.OrdinalIgnoreCase) &&
                !waterText.Text.Contains("cannot be read", StringComparison.OrdinalIgnoreCase),
                $"RunWaterText after valid temp '19' wrong: '{waterText.Text}'");
            Require(!refusalBanner.IsVisible, $"RunRefusalBanner should clear after valid temp '19': '{refusalText.Text}'");

            view.SubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
            ClickRunAndWait(controller, view, host, window, expectedCount: 1);
            Require(controller.ReadCfdLedger().Runs[^1].Run.Water == fresh19,
                $"Run after fixing temp to 19 used {controller.ReadCfdLedger().Runs[^1].Run.Water} instead of {fresh19}");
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

            // Water number first, then words.
            Require(controller.Sweeps.Preview?.Definition.Water == emitFresh22,
                $"Sweep fresh 22 preview water {controller.Sweeps.Preview?.Definition.Water} != emit {emitFresh22}");
            Require(saltCheck.IsChecked == false && tempBox.Text == "22",
                $"Sweep fresh 22 form mismatch: salt={saltCheck.IsChecked} temp='{tempBox.Text}'");
            var note = setup.FindControl<TextBlock>("WaterSourceNote") ?? throw new Exception("ExperimentSetupView missing WaterSourceNote");
            Require(note.Text!.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !note.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep fresh 22 must say from project: '{note.Text}'");

            // Requirement 4: old stored sweep experiment keeps salt 15 °C.
            var stored = controller.Sweeps.Experiments.Single();
            Require(stored.Experiment.Definition.Water == Salt15,
                $"Old stored sweep water changed to {stored.Experiment.Definition.Water}");

            // Salt 22 project.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == emitSalt22,
                $"Sweep salt 22 preview water {controller.Sweeps.Preview?.Definition.Water} != emit {emitSalt22}");
            Require(saltCheck.IsChecked == true && tempBox.Text == "22",
                $"Sweep salt 22 form mismatch: salt={saltCheck.IsChecked} temp='{tempBox.Text}'");
            Require(note.Text!.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !note.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep salt 22 must say from project: '{note.Text}'");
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

            // Water number first, then words.
            Require(controller.Sweeps.Preview?.Definition.Water == emitUnstated && emitUnstated == Salt15,
                $"Sweep default preview water {controller.Sweeps.Preview?.Definition.Water} != emit {emitUnstated}");
            Require(saltCheck.IsChecked == true && tempBox.Text == "15",
                $"Sweep default form mismatch: salt={saltCheck.IsChecked} temp='{tempBox.Text}'");
            var note = setup.FindControl<TextBlock>("WaterSourceNote") ?? throw new Exception("ExperimentSetupView missing WaterSourceNote");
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

            // Person types Salt 19 °C; must survive switching away and returning.
            saltCheck.IsChecked = true;
            tempBox.Text = "19";
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == typedSalt19,
                $"Sweep typed water did not apply: {controller.Sweeps.Preview?.Definition.Water}");
            var note = setup.FindControl<TextBlock>("WaterSourceNote") ?? throw new Exception("ExperimentSetupView missing WaterSourceNote");
            Require(note.Text!.Contains("typed", StringComparison.OrdinalIgnoreCase) &&
                !note.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep typed water must say typed: '{note.Text}'");

            controller.EnterCad();
            Settle(host, window);
            controller.ToggleAnalysis();
            Settle(host, window);
            controller.EnterSweeps();
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == typedSalt19 &&
                saltCheck.IsChecked == true && tempBox.Text == "19",
                $"Sweep typed water overwritten on return: salt={saltCheck.IsChecked} temp='{tempBox.Text}' water={controller.Sweeps.Preview?.Definition.Water}");

            // Opening a second project adopts its water.
            OpenProject(controller, salt22Path, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == emitSalt22 &&
                saltCheck.IsChecked == true && tempBox.Text == "22",
                $"Sweep second project did not adopt salt 22: salt={saltCheck.IsChecked} temp='{tempBox.Text}' water={controller.Sweeps.Preview?.Definition.Water}");
            Require(note.Text!.Contains("from project", StringComparison.OrdinalIgnoreCase) &&
                !note.Text.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep second project must say from project: '{note.Text}'");

            // Opening an unstated project restores default and marks it.
            OpenProject(controller, unstatedPath, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == Salt15 &&
                saltCheck.IsChecked == true && tempBox.Text == "15",
                $"Sweep unstated second project water wrong: water={controller.Sweeps.Preview?.Definition.Water}");
            Require(note.IsVisible && note.Text!.Contains("default", StringComparison.OrdinalIgnoreCase),
                $"Sweep unstated second project did not mark default: text='{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckSweepsBrackishAndReseed()
    {
        string dir = TestTemp.NewDirectory("fr365-swp-brackish-");
        var brackish22 = WaterTable.At(22, 18.0);
        var brackish20 = WaterTable.At(20, 18.0);
        var typedSalt19 = WaterTable.At(19, OperatingPoints.SaltSalinityGPerKg);
        string brackishPath = SaveProject(dir, "brackish22.cfdw.json", briefText: null, withStoredRecords: false, goalWater: brackish22);
        var emitBrackish = EmitWater(brackishPath, dir, "emit-brackish22");

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, brackishPath, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);

            var setup = host.ModelView.SweepsView.ExperimentSetup;
            var tempBox = setup.FindControl<TextBox>("WaterTempBox")!;
            var saltCheck = setup.FindControl<CheckBox>("SaltWaterCheck")!;

            Require(controller.Sweeps.Preview?.Definition.Water == emitBrackish,
                $"Sweep brackish preview water {controller.Sweeps.Preview?.Definition.Water} != emit {emitBrackish}");
            var note = setup.FindControl<TextBlock>("WaterSourceNote") ?? throw new Exception("ExperimentSetupView missing WaterSourceNote");
            Require(note.Text!.Contains("18 g/kg", StringComparison.Ordinal) &&
                note.Text.Contains("from project", StringComparison.OrdinalIgnoreCase),
                $"Sweep brackish label must show stated salinity and origin: '{note.Text}'");

            // Editing only temperature keeps 18 g/kg salinity.
            tempBox.Text = "20";
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == brackish20,
                $"Sweep temp edit clobbered brackish salinity: {controller.Sweeps.Preview?.Definition.Water}");
            Require(note.Text!.Contains("18 g/kg", StringComparison.Ordinal) &&
                note.Text.Contains("typed", StringComparison.OrdinalIgnoreCase),
                $"Sweep brackish after temp edit must keep 18 g/kg and show typed temp: '{note.Text}'");

            // Explicitly typing Salt 19 °C survives reseed of the same project.
            saltCheck.IsChecked = false;
            saltCheck.IsChecked = true;
            tempBox.Text = "19";
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == typedSalt19,
                $"Sweep typed Salt 19 did not apply: {controller.Sweeps.Preview?.Definition.Water}");

            controller.Setup.SetFlaggedAcknowledged(true);
            controller.Setup.IsSaltWater = false;
            controller.Setup.WaterTemperatureC = 24;
            Require(controller.Setup.SeedDesign() is not null, "Reseed failed: " + controller.Setup.ValidationError);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);

            Require(controller.Sweeps.Preview?.Definition.Water == typedSalt19,
                $"Sweep typed water lost after reseed: {controller.Sweeps.Preview?.Definition.Water}");
            Require(note.Text!.Contains("typed", StringComparison.OrdinalIgnoreCase),
                $"Sweep typed label lost after reseed: '{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckSweepsBrackishExplicitSaltProposal()
    {
        string dir = TestTemp.NewDirectory("fr365-swp-brackish-salt-");
        var brackish22 = WaterTable.At(22, 18.0);
        var brackish20 = WaterTable.At(20, 18.0);
        var salt20 = WaterTable.At(20, OperatingPoints.SaltSalinityGPerKg);
        var fresh20 = WaterTable.At(20, 0.0);
        var salt22 = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
        string brackishPath = SaveProject(dir, "brackish22.cfdw.json", briefText: null, withStoredRecords: false, goalWater: brackish22);

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, brackishPath, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);

            var setup = host.ModelView.SweepsView.ExperimentSetup;
            var saltCheck = setup.FindControl<CheckBox>("SaltWaterCheck")!;
            var note = setup.FindControl<TextBlock>("WaterSourceNote")!;

            Require(controller.Sweeps.Preview?.Definition.Water == brackish22,
                $"Initial brackish sweep preview wrong: {controller.Sweeps.Preview?.Definition.Water}");

            // A temperature-only proposal keeps the project's 18 g/kg salinity.
            setup.ApplyExperimentConfigProposal(new CfdWorkbench.Core.Assistant.ExperimentConfigProposal(
                Mode: "sweep", Speeds: null, SpeedUnit: null, AnglesDeg: null,
                WaterTemperatureC: 20, IsSaltWater: null, HRefMeters: null, Tier: null,
                OperatingPointIds: null, Objectives: null, IncludeAcavConstraint: false,
                UnfreezeThickness: false, HasStructuralProxyRow: false,
                MaxEvaluations: null, MaxWallMinutes: null, Seed: null,
                Provenance: [], PreviewOnly: true, Queued: false));
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == brackish20,
                $"Temperature-only proposal clobbered 18 g/kg: {controller.Sweeps.Preview?.Definition.Water}");

            // Accepting an explicit SALT proposal must set standard seawater salinity (35.16504 g/kg), not keep 18 g/kg.
            setup.ApplyExperimentConfigProposal(new CfdWorkbench.Core.Assistant.ExperimentConfigProposal(
                Mode: "sweep", Speeds: null, SpeedUnit: null, AnglesDeg: null,
                WaterTemperatureC: null, IsSaltWater: true, HRefMeters: null, Tier: null,
                OperatingPointIds: null, Objectives: null, IncludeAcavConstraint: false,
                UnfreezeThickness: false, HasStructuralProxyRow: false,
                MaxEvaluations: null, MaxWallMinutes: null, Seed: null,
                Provenance: [], PreviewOnly: true, Queued: false));
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == salt20,
                $"Explicit SALT proposal kept 18 g/kg: {controller.Sweeps.Preview?.Definition.Water}");
            Require(saltCheck.IsChecked == true, "SaltWaterCheck must be checked after explicit SALT proposal");
            Require(note.Text!.Contains("Salt water (typed)", StringComparison.Ordinal) &&
                !note.Text.Contains("18 g/kg", StringComparison.Ordinal),
                $"Sweep note after explicit SALT proposal wrong: '{note.Text}'");

            // Accepting an explicit FRESH proposal sets 0 g/kg.
            setup.ApplyExperimentConfigProposal(new CfdWorkbench.Core.Assistant.ExperimentConfigProposal(
                Mode: "sweep", Speeds: null, SpeedUnit: null, AnglesDeg: null,
                WaterTemperatureC: null, IsSaltWater: false, HRefMeters: null, Tier: null,
                OperatingPointIds: null, Objectives: null, IncludeAcavConstraint: false,
                UnfreezeThickness: false, HasStructuralProxyRow: false,
                MaxEvaluations: null, MaxWallMinutes: null, Seed: null,
                Provenance: [], PreviewOnly: true, Queued: false));
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == fresh20,
                $"Explicit FRESH proposal wrong: {controller.Sweeps.Preview?.Definition.Water}");
            Require(saltCheck.IsChecked == false, "SaltWaterCheck must be unchecked after explicit FRESH proposal");

            // Reopen 18 g/kg and check SaltWaterCheck directly -> sets standard seawater salinity (35.16504 g/kg).
            OpenProject(controller, brackishPath, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);
            saltCheck.IsChecked = true;
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == salt22,
                $"Checking SaltWaterCheck on 18 g/kg project kept 18 g/kg: {controller.Sweeps.Preview?.Definition.Water}");
            Require(note.Text!.Contains("Salt water (typed)", StringComparison.Ordinal),
                $"Sweep note after checking SaltWaterCheck wrong: '{note.Text}'");
        }
        finally { CloseWindow(window); }
    }

    private static void CheckSweepsBriefStalesPreview()
    {
        string dir = TestTemp.NewDirectory("fr365-swp-stale-");
        string fresh22Path = SaveProject(dir, "fresh22.cfdw.json", "90 kg rider in fresh water at 22 °C", withStoredRecords: false);
        var fresh22 = WaterTable.At(22, 0.0);
        var salt25 = WaterTable.At(25, OperatingPoints.SaltSalinityGPerKg);
        var fresh20 = WaterTable.At(20, 0.0);

        using var controller = new WorkbenchController(analysisMethod: new ProductWingMethod(SmallSettings()));
        var (host, window) = ShowWindow(controller);
        try
        {
            OpenProject(controller, fresh22Path, host, window);
            controller.EnterSweeps();
            controller.Sweeps.NewSweep();
            Settle(host, window);

            Require(controller.Sweeps.Preview?.Definition.Water == fresh22 && controller.Sweeps.CanQueue,
                "Initial sweep preview must be fresh 22 and queueable");

            // Brief changes while the preview stands (geometry unchanged): returning to Sweeps must mark preview stale and block Queue.
            RecordBrief(controller.ActiveSession, "90 kg rider in salt water at 25 °C");
            controller.EnterCad();
            controller.EnterSweeps();
            Settle(host, window);

            Require(controller.Sweeps.StalePreviewBanner is not null, "Brief change must set StalePreviewBanner");
            Require(!controller.Sweeps.CanQueue, "Stale preview after brief change must not be queueable");
            Require(controller.Sweeps.Queue() is null, "Queue() must refuse stale preview after brief change");
            var setup = host.ModelView.SweepsView.ExperimentSetup;
            Require(!setup.FindControl<Button>("QueueButton")!.IsEnabled, "QueueButton must be disabled when brief invalidated preview");

            // Refreshing rebuilds the preview with the new brief's water and allows queueing.
            Require(controller.Sweeps.RefreshPreview(), "RefreshPreview must succeed after brief change");
            Settle(host, window);
            Require(controller.Sweeps.Preview?.Definition.Water == salt25 && controller.Sweeps.StalePreviewBanner is null && controller.Sweeps.CanQueue,
                $"Refreshed preview expected salt 25 and fresh state, got {controller.Sweeps.Preview?.Definition.Water} banner='{controller.Sweeps.StalePreviewBanner}'");

            // Brief changes again while staying on Sweeps: direct Queue() must also detect staleness and refuse.
            RecordBrief(controller.ActiveSession, "90 kg rider in fresh water at 20 °C");
            Require(controller.Sweeps.Queue() is null, "Direct Queue() must refuse after brief changed in place");
            Require(controller.Sweeps.StalePreviewBanner is not null && !controller.Sweeps.CanQueue,
                "Direct Queue() must mark preview stale");
            Require(controller.Sweeps.RefreshPreview(), "Second RefreshPreview must succeed");
            Require(controller.Sweeps.Preview?.Definition.Water == fresh20, $"Expected fresh 20 after refresh, got {controller.Sweeps.Preview?.Definition.Water}");
            var queued = controller.Sweeps.Queue();
            Require(queued is not null && queued.Definition.Water == fresh20,
                $"Queued sweep water expected fresh 20, got {queued?.Definition.Water}");
        }
        finally { CloseWindow(window); }
    }

    // ---- Shared fixtures & CLI emit oracle ----

    private static string SaveProject(
        string dir,
        string fileName,
        string? briefText,
        bool withStoredRecords,
        WaterRecord? goalWater = null,
        WaterRecord? storedRunWater = null)
    {
        string path = Path.Combine(dir, fileName);
        using var session = new AuthoringSession();
        session.Open(CfdWorkbench.Cli.Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), false);
        if (goalWater is not null)
        {
            var preset = DisciplinePresets.All[0];
            session.Seed(new SetupSeedRequest(
                Purpose: preset.Id,
                SoftTargets: null,
                EntryKind: "parameters",
                RiderMassKg: 85.0,
                Water: goalWater,
                AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
        }
        if (withStoredRecords)
        {
            var runWater = storedRunWater ?? Salt15;
            var method = new ProductWingMethod(SmallSettings());
            var analysis = new AnalysisService(session, method);
            Task.Run(() => analysis.EvaluateAsync(OperatingPoints.Custom(5.14, 2, null), runWater, Tier.VlmStrip, new Scope.Wing(), CancellationToken.None))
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
            string key = CfdRunRecords.ComputeRunKey(inputs, runWater, op, CfdCaseModels.OpenFoamPin, cmh);
            var cfdRun = CfdRunRecords.Seal(new CfdRunRecord(
                runId, null, null, 0, key, "", cmh, new string('c', 64),
                CfdCaseModels.OpenFoamPin, inputs, runWater, op,
                new RunReference(0.12 * 0.012, 0.012, 0.12, "root-le", "x-aft,y-stbd,z-up"),
                null, null, new CfdRunResources(10_000, 1, 1000, 1.0, null), null, events,
                new CfdSectionSummary("Root", 0.0, 0.12, 0.012, 0.0, CfdSectionReferences.ExampleRootXfoil.DatBlake3, CfdCaseModels.SectionRecipe)));
            session.RecordCfdRun(cfdRun);

            var sweepService = new SweepService(session, method);
            var preview = SweepSchedule.BuildCartesian(session, method, SweepRecords.TierVlmStrip, [5.14], [2.0], runWater, 0.5);
            _ = sweepService.Queue(preview, "Stored salt 15 sweep");
        }
        if (briefText is not null) RecordBrief(session, briefText);
        using var store = new ProjectStore(session);
        var save = Task.Run(() => store.SaveAsync(path, new SaveRequest(session.SaveImage(), null, Guid.NewGuid().ToString("D"))))
            .WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        Require(save.Code == "OK", $"Could not save fixture {fileName}: {save.Code}");
        return path;
    }

    private static void RecordBrief(AuthoringSession session, string briefText)
    {
        var brief = StudioBriefExtractor.ExtractFromPlainText(briefText).Document;
        var existing = session.ReadStudioSession();
        var versions = existing?.FoilReqs.ToList() ?? [];
        versions.Add(StudioRecords.CreateFoilReqVersion(brief, $"v{versions.Count + 1}"));
        session.RecordStudioSession(StudioRecords.FinalizeSession(new StudioSessionRecord(
            existing?.SessionId ?? Guid.NewGuid().ToString("D"),
            existing?.Title ?? "FR-365",
            existing?.CreatedUtc ?? DateTimeOffset.UtcNow,
            versions,
            existing?.SimReqs ?? [],
            existing?.Turns ?? [],
            existing?.ProofFacts ?? [],
            "",
            existing?.Decisions,
            existing?.AuditEntries)));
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
