using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-117 (Ruling 344 item 5, Ruling 345 item 5): Studio and the Run area each have a runs-folder choice. The folder is shown and checked
/// where a run is set up, a folder OpenFOAM cannot name is refused when chosen and is not remembered, and a remembered folder is the
/// root the product factory stages in. No check here writes the real remembered folder: the harness points the product setting at a
/// scratch folder at its entry (<see cref="UseScratchSetting"/>), and each check gives its panel a scratch setting of its own.
/// </summary>
internal static class RunsFolderChoiceTests
{
    private static RunsFolderSetting? scratch;

    /// <summary>The harness entry's guard: the product runs-folder setting is one scratch folder for the whole process.</summary>
    internal static void UseScratchSetting()
    {
        RunsFolderSetting.NewProduct = () => scratch ??= new RunsFolderSetting(TestTemp.NewDirectory("runs-folder-setting-"));
    }

    /// <summary>The Run area's checks (<c>--wave10-ui</c>).</summary>
    internal static void Run()
    {
        DesktopChecks.Check("RunsFolder_Harness_ProductSettingIsAScratchFolder", CheckHarnessSetting);
        DesktopChecks.Check("RunsFolder_RunArea_ShownAndChecked_QuotedRefusedWhenChosen_ChosenIsTheFactoryRoot", CheckRunArea);
        if (string.Equals(Environment.GetEnvironmentVariable(LiveFlag), "1", StringComparison.Ordinal) && OperatingSystem.IsWindows())
            DesktopChecks.Check("RunsFolder_LiveWsl_ChosenInTheRunArea_SectionStagesAndIteratesThere", CheckLive);
        else if (DesktopChecks.FirstPartOrWhole)
            Console.WriteLine($"SKIP RunsFolder_LiveWsl_ChosenInTheRunArea_SectionStagesAndIteratesThere live-wsl-only, a lease window (set {LiveFlag}=1)");
    }

    /// <summary>The live proof's opt-in (docs/proof/runs-folder-choice): a real 2D section start, so only in a solver lease window.</summary>
    internal const string LiveFlag = "CFDW_LIVE_WSL_RUNSFOLDER";

    /// <summary>
    /// FR-117's live proof: in the Run area, a runs folder is chosen with the panel and the product factory (the real Solver setup facts,
    /// the qualified distro) reads it; the root 2D section starts, stages under the chosen folder and iterates there; then Cancel. The app
    /// root of the choice is a scratch folder (CFDW_LIVE_RUNS_ROOT, or the check's own), so the real remembered folder is never changed.
    /// </summary>
    private static void CheckLive()
    {
        string scratchRoot = Environment.GetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT") is { Length: > 0 } named
            ? Directory.CreateDirectory(named).FullName : TestTemp.NewDirectory("runs-folder-live-");
        var setting = new RunsFolderSetting(Path.Combine(scratchRoot, "app"));
        string chosen = Path.Combine(scratchRoot, "chosen runs");
        Directory.CreateDirectory(chosen);
        var controller = new WorkbenchController();
        var host = new CfdWorkbench.Desktop.Shell.ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            Pump(controller.OpenExampleAsync());
            controller.EnterRun();
            Settle(window);
            var view = host.ModelView.RunView;
            var panel = Need<RunsFolderPanel>(view, "RunsFolderRow");
            panel.Setting = setting;
            panel.PickFolderOverride = () => Task.FromResult<string?>(chosen);
            Click(Need<Button>(panel, "ChangeFolderButton"));
            Pump(panel.CurrentChange!);
            Require(setting.Read().Folder == Path.GetFullPath(chosen), "the folder is remembered: " + setting.Read().Folder);
            view.SubstrateFactory = new LocalCfdRunSubstrateFactory(runsFolder: setting);
            controller.SetAnalysisConditions(OperatingPoints.Custom(7.0, 3.0, 0.5),
                WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
            view.RefreshFromController();
            Settle(window);
            Require(Need<ComboBox>(view, "CaseKindBox").SelectedIndex == 0, "the 2D section case");

            var line = Need<TextBlock>(view, "RunProgressText");
            int before = controller.ReadCfdLedger().Runs.Count;
            var started = System.Diagnostics.Stopwatch.StartNew();
            Click(Need<Button>(view, "RunButton"));   // settle-only: followed below until the solver has iterated
            Follow(window, () => System.Text.RegularExpressions.Regex.Match(line.Text ?? "", @"iteration (\d+)") is { Success: true } m && int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) >= 5,
                TimeSpan.FromMinutes(10), "no fifth iteration within 10 minutes");
            Console.WriteLine($"LIVE-RUNSFOLDER progress after {started.Elapsed.TotalSeconds:0} s: {line.Text}");
            Click(Need<Button>(view, "CancelButton"));   // settle-only: the record is awaited below
            Follow(window, () => controller.ReadCfdLedger().Runs.Count > before, TimeSpan.FromSeconds(90), "Cancel recorded no run within 90 s");
            var run = controller.ReadCfdLedger().Runs[^1].Run;

            string[] runFolders = Directory.GetDirectories(chosen).Where(d => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d), @"^\d{8}T\d{6}Z-[0-9a-f]{8}$")).ToArray();
            Require(runFolders.Length == 1, $"one run folder under the chosen folder: {runFolders.Length}");
            string? log = Directory.GetFiles(runFolders[0], "log.simpleFoam", SearchOption.AllDirectories).FirstOrDefault();
            Require(log is not null, "simpleFoam's log is in the case under the chosen folder");
            int iterations = File.ReadLines(log!).Count(l => l.StartsWith("Time = ", StringComparison.Ordinal));
            Console.WriteLine($"LIVE-RUNSFOLDER run={run.RunId} key={run.RunKey[..12]} state={run.CurrentState} folder={Path.GetFileName(runFolders[0])} iterations={iterations} default-folder-exists={Directory.Exists(setting.DefaultFolder)} wall={started.Elapsed.TotalSeconds:0}s");
            Require(iterations >= 5, $"simpleFoam iterated under the chosen folder: {iterations}");
            Require(!Directory.Exists(setting.DefaultFolder), "nothing went to the default folder");
        }
        finally
        {
            window.Close();
            controller.Dispose();
        }
    }

    private static void Follow(Window window, Func<bool> done, TimeSpan limit, string failure)
    {
        var deadline = DateTime.UtcNow + limit;
        while (!done())
        {
            Require(DateTime.UtcNow < deadline, failure);
            Settle(window);
            Thread.Sleep(100);
        }
        Settle(window);
    }

    /// <summary>Studio's check (<c>--studio-desktop</c>).</summary>
    internal static void RunStudio()
    {
        DesktopChecks.Check("RunsFolder_StudioSetupCard_ShowsTheFolder_RefusesAQuotedOneWhenShown", CheckStudioSetupCard);
    }

    private static void CheckHarnessSetting()
    {
        string real = Path.GetFullPath(RunsFolderSetting.ProductAppRoot());
        Require(!string.Equals(RunsFolderSetting.Product().AppRoot, real, StringComparison.OrdinalIgnoreCase),
            "the harness's product runs-folder setting is a scratch folder, not " + real);
        Require(RunsFolderSetting.Product().AppRoot.StartsWith(TestTemp.Root, StringComparison.OrdinalIgnoreCase), "it is under the harness's temp root");
    }

    private static void CheckRunArea()
    {
        if (!OperatingSystem.IsWindows()) return;   // the factory refuses off Windows before it reads the root
        string root = TestTemp.NewDirectory("runs-folder-run-area-");
        var controller = new WorkbenchController();
        var host = new CfdWorkbench.Desktop.Shell.ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            Pump(controller.OpenExampleAsync());
            controller.EnterRun();
            Settle(window);
            var view = host.ModelView.RunView;

            // The app's own folder holds an apostrophe, as a profile such as O'Brien puts one in the default root.
            var setting = new RunsFolderSetting(Path.Combine(root, "O'Brien", "CFD Workbench"));
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(StudioSolveTests.QualifiedSurvey()));
            var factory = new LocalCfdRunSubstrateFactory(store, runsRoot: null, StudioSolveTests.NoSuchDistro, runsFolder: setting);
            view.SubstrateFactory = factory;
            var panel = Need<RunsFolderPanel>(view, "RunsFolderRow");
            panel.Setting = setting;
            panel.Refresh();
            Settle(window);

            // Shown with the setup, and checked then, not only at Run (Ruling 345 item 4's finding).
            string refusedDefault = RunSetupRefusals.RunsFolderRefusal(setting.DefaultFolder, RunsFolderChoice.ProductRoot)!;
            Require(panel.ShownFolderText == RunCopy.RunsFolderShown(setting.DefaultFolder, isDefault: true), "the default folder is shown: " + panel.ShownFolderText);
            Require(panel.ShownRefusal == refusedDefault, "and refused when shown: " + panel.ShownRefusal);
            Require(refusedDefault.Contains("Change runs folder", StringComparison.Ordinal) && !refusedDefault.Contains("cannot change the runs folder yet", StringComparison.Ordinal),
                "COPY-1202 says where the folder is changed, and no longer that it cannot be: " + refusedDefault);

            // Run is refused by the factory, by the character and the folder (T8's refusal), and nothing is staged.
            Click(Need<Button>(view, "RunButton"));   // settle-only: a run control; the refusal is set before the handler's first await
            Settle(window);
            Require(Text(view, "RunRefusalText") == refusedDefault, "Run refuses the default folder: " + Text(view, "RunRefusalText"));

            // A quoted folder is refused when chosen, and not remembered.
            string quoted = Path.Combine(root, "Jo's runs");
            panel.PickFolderOverride = () => Task.FromResult<string?>(quoted);
            Click(Need<Button>(panel, "ChangeFolderButton"));
            Pump(panel.CurrentChange!);
            Settle(window);
            Require(panel.ShownRefusal == RunSetupRefusals.RunsFolderRefusal(quoted, RunsFolderChoice.Chosen), "refused when chosen: " + panel.ShownRefusal);
            Require(setting.Read().IsDefault && !File.Exists(setting.FilePath), "a refused folder is not remembered");

            // FR-126: $ and ~ are refused when chosen and never remembered.
            foreach (string expansion in new[] { Path.Combine(root, "runs$var"), Path.Combine(root, "runs~home") })
            {
                panel.PickFolderOverride = () => Task.FromResult<string?>(expansion);
                Click(Need<Button>(panel, "ChangeFolderButton"));
                Pump(panel.CurrentChange!);
                Settle(window);
                Require(panel.ShownRefusal == RunSetupRefusals.RunsFolderRefusal(expansion, RunsFolderChoice.Chosen),
                    "expansion character refused when chosen: " + panel.ShownRefusal);
                Require(setting.Read().IsDefault && !File.Exists(setting.FilePath), "expansion folder is not remembered");
            }

            // A cancelled pick changes nothing.
            panel.PickFolderOverride = () => Task.FromResult<string?>(null);
            Click(Need<Button>(panel, "ChangeFolderButton"));
            Pump(panel.CurrentChange!);
            Require(setting.Read().IsDefault, "a cancelled pick changes nothing");

            // A plain folder is remembered, answers the Run refusal, states the retention rule (FR-125), and is the root the factory stages in.
            string chosen = Path.Combine(root, "D runs", "cfd");
            Directory.CreateDirectory(chosen);
            panel.PickFolderOverride = () => Task.FromResult<string?>(chosen);
            Click(Need<Button>(panel, "ChangeFolderButton"));
            Pump(panel.CurrentChange!);
            Settle(window);
            Require(setting.Read() is { IsDefault: false } read && read.Folder == Path.GetFullPath(chosen), "the folder is remembered: " + setting.Read().Folder);
            Require(panel.ShownRefusal is null && panel.ShownFolderText == RunCopy.RunsFolderShown(Path.GetFullPath(chosen), isDefault: false),
                "the panel shows it with no refusal: " + panel.ShownFolderText);
            Require(panel.ShownStatus == RunCopy.RunsFolderChanged(Path.GetFullPath(chosen)), "and says earlier runs stay: " + panel.ShownStatus);
            Require(panel.ShownStatus!.Contains("newest 3 runs per wing", StringComparison.Ordinal)
                && panel.ShownStatus.Contains("20 GB", StringComparison.Ordinal)
                && panel.ShownStatus.Contains("run records, logs, and flow bundles stay", StringComparison.Ordinal),
                "COPY-1294 states Ruling 333 D6 retention rule (FR-125): " + panel.ShownStatus);
            Require(!Need<Border>(view, "RunRefusalBanner").IsVisible, "the folder refusal it answers is gone");
            Require(factory.RunsRoot == Path.GetFullPath(chosen), "the factory's root is the chosen folder: " + factory.RunsRoot);
            var choice = factory.Create();
            Require(choice.Qualified, "the factory builds a run in the chosen folder: " + choice.Refusal);

            string previous = chosen;
            string retained = Path.Combine(previous, "old-run.txt");
            File.WriteAllText(retained, "previous run");
            chosen = Directory.CreateDirectory(Path.Combine(root, "next-runs")).FullName;
            string? changed = null;
            panel.FolderChanged += folder => changed = folder;
            Require(panel.Choose(chosen) is null && changed == chosen && panel.ShownFolderText.Contains(chosen, StringComparison.Ordinal),
                "the effective folder and event agree after switching roots");
            Require(panel.ShownStatus?.Contains("reopen", StringComparison.OrdinalIgnoreCase) == true
                && panel.ShownStatus.Contains("automatic pruning", StringComparison.OrdinalIgnoreCase)
                && File.ReadAllText(retained) == "previous run", "previous runs are outside reopen and pruning, and their files stay intact");
            Require(panel.Choose(quoted) is not null && panel.ShownStatus is null && changed == chosen, "refusal clears success without changing roots");
            Require(panel.Choose(chosen) is null, "the current folder can be reselected");

            // FR-128: if the chosen folder disappears from disk, Refresh shows the missing-folder refusal and factory.Create refuses before staging.
            Directory.Delete(chosen, recursive: true);
            panel.Refresh();
            Settle(window);
            string expectedMissing = RunSetupRefusals.MissingChosenRunsFolderRefusal(chosen)!.Message;
            Require(panel.ShownRefusal == expectedMissing, "removed chosen folder refused on Refresh (FR-128): " + panel.ShownRefusal);
            Require(panel.ShownStatus is null, "refresh clears stale folder-change success");
            CfdWorkbench.Core.ContractError? missingAtStart = null;
            try { factory.Create(); } catch (CfdWorkbench.Core.ContractError ex) { missingAtStart = ex; }
            Require(missingAtStart?.Code == RunSetupRefusals.RunsFolderMissingCode && missingAtStart.Reason == expectedMissing && !Directory.Exists(chosen),
                $"removed chosen folder refused at start before staging: {missingAtStart?.Code} / {missingAtStart?.Reason}");

            // Use the default folder forgets the choice.
            Click(Need<Button>(panel, "UseDefaultFolderButton"));   // settle-only: the handler is synchronous (a file delete), no off-thread commit
            Settle(window);
            Require(setting.Read().IsDefault && !File.Exists(setting.FilePath) && panel.ShownStatus is null && panel.ShownRefusal == refusedDefault,
                "reset returns to the default folder and reports its validation refusal: " + panel.ShownRefusal);
        }
        finally
        {
            window.Close();
            controller.Dispose();
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Studio's simulation setup card shows the runs folder with the same panel; it reads the folder when the card is shown, so a folder
    /// OpenFOAM cannot name is refused before the person confirms a setup that cannot start (Ruling 345 item 4).
    /// </summary>
    private static void CheckStudioSetupCard()
    {
        string root = TestTemp.NewDirectory("runs-folder-studio-");
        using var controller = new WorkbenchController();
        var studio = new StudioWorkspaceView();
        var window = new Window { Width = 1440, Height = 900, Content = studio };
        try
        {
            window.Show();
            Pump(controller.OpenExampleAsync());
            studio.BindController(controller);
            Dispatcher.UIThread.RunJobs();
            var card = Need<Border>(studio, "Stage2GrillCard");
            var panel = Need<RunsFolderPanel>(studio, "Stage2RunsFolderPanel");
            Require(!card.IsVisible, "the setup card is hidden before /solve");
            var setting = new RunsFolderSetting(Path.Combine(root, "O'Brien", "CFD Workbench"));
            panel.Setting = setting;   // no Refresh: showing the card must read it

            var opened = studio.ExecuteCommandAsync("/solve");
            Pump(opened);
            Require(opened.Result.Succeeded, opened.Result.ReceiptLine);
            Settle(window);
            Require(card.IsEffectivelyVisible && panel.IsEffectivelyVisible, "the setup card shows the runs folder");
            string refused = RunSetupRefusals.RunsFolderRefusal(setting.DefaultFolder, RunsFolderChoice.ProductRoot)!;
            Require(panel.ShownFolderText == RunCopy.RunsFolderShown(setting.DefaultFolder, isDefault: true) && panel.ShownRefusal == refused,
                $"read and refused when the card is shown: '{panel.ShownFolderText}' / '{panel.ShownRefusal}'");

            string chosen = Path.Combine(root, "plain runs");
            Directory.CreateDirectory(chosen);
            panel.PickFolderOverride = () => Task.FromResult<string?>(chosen);
            Click(Need<Button>(panel, "ChangeFolderButton"));
            Pump(panel.CurrentChange!);
            Settle(window);
            Require(panel.ShownRefusal is null && setting.Read().Folder == Path.GetFullPath(chosen), "Studio's choice is remembered: " + setting.Read().Folder);
            string newRoot = Directory.CreateDirectory(Path.Combine(root, "new runs")).FullName;
            panel.PickFolderOverride = () => Task.FromResult<string?>(newRoot);
            Click(Need<Button>(panel, "ChangeFolderButton"));
            Pump(panel.CurrentChange!);
            Require(panel.ShownFolderText.Contains(newRoot, StringComparison.Ordinal)
                && panel.ShownStatus?.Contains("automatic pruning", StringComparison.OrdinalIgnoreCase) == true,
                "Studio uses the new folder and shows the same retention boundary");
        }
        finally
        {
            window.Close();
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Click(Button button) =>
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
