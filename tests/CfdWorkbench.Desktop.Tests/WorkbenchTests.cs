using CfdWorkbench.Tests;
using CfdWorkbench.Desktop;
using CfdWorkbench.Core;
using CfdWorkbench.Persistence;
using Avalonia.Input;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Animation;
using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Color = Avalonia.Media.Color;
using ISolidColorBrush = Avalonia.Media.ISolidColorBrush;
using SolidColorBrush = Avalonia.Media.SolidColorBrush;
using System.Text;
using System.Text.Json.Nodes;

/// <summary>
/// The Desktop console harness: the parent that spawns one child process per suite mode, and every mode a child runs
/// (docs/design/app-shell.md §12.2). Program.cs runs it on `--harness`; tests/HarnessTests.cs reports its lines as tests.
/// </summary>
internal static class DesktopHarness
{
    /// <summary>The parallel suite modes, longest first (the order notes are at the spawn).</summary>
    internal static readonly string[] SuiteModes =
    [
        "--wave11-ai --part=1/4", "--wave11-ai --part=2/4", "--wave11-ai --part=3/4", "--wave11-ai --part=4/4",
        "--studio-desktop --part=1/48", "--studio-desktop --part=2/48", "--studio-desktop --part=3/48", "--studio-desktop --part=4/48", "--studio-desktop --part=5/48", "--studio-desktop --part=6/48",
        "--studio-desktop --part=7/48", "--studio-desktop --part=8/48", "--studio-desktop --part=9/48", "--studio-desktop --part=10/48", "--studio-desktop --part=11/48", "--studio-desktop --part=12/48",
        "--studio-desktop --part=13/48", "--studio-desktop --part=14/48", "--studio-desktop --part=15/48", "--studio-desktop --part=16/48", "--studio-desktop --part=17/48", "--studio-desktop --part=18/48",
        "--studio-desktop --part=19/48", "--studio-desktop --part=20/48", "--studio-desktop --part=21/48", "--studio-desktop --part=22/48", "--studio-desktop --part=23/48", "--studio-desktop --part=24/48",
        "--studio-desktop --part=25/48", "--studio-desktop --part=26/48", "--studio-desktop --part=27/48", "--studio-desktop --part=28/48", "--studio-desktop --part=29/48", "--studio-desktop --part=30/48",
        "--studio-desktop --part=31/48", "--studio-desktop --part=32/48", "--studio-desktop --part=33/48", "--studio-desktop --part=34/48", "--studio-desktop --part=35/48", "--studio-desktop --part=36/48",
        "--studio-desktop --part=37/48", "--studio-desktop --part=38/48", "--studio-desktop --part=39/48", "--studio-desktop --part=40/48", "--studio-desktop --part=41/48", "--studio-desktop --part=42/48",
        "--studio-desktop --part=43/48", "--studio-desktop --part=44/48", "--studio-desktop --part=45/48", "--studio-desktop --part=46/48", "--studio-desktop --part=47/48", "--studio-desktop --part=48/48",
        "--wave6-long --part=1/3", "--wave6-long --part=2/3", "--wave6-long --part=3/3", "--wave6-ux --part=1/2", "--wave6-ux --part=2/2",
        "--shell-window --part=2/2", "--shell-window --part=1/2", "--controller-shell",
        "--plan-canvas --part=1/3", "--plan-canvas --part=2/3", "--plan-canvas --part=3/3",
        "--properties-view --part=1/4", "--properties-view --part=2/4", "--properties-view --part=3/4", "--properties-view --part=4/4", "--analysis", "--notebook",
        "--section-editor --part=1/6", "--section-editor --part=2/6", "--section-editor --part=3/6", "--section-editor --part=4/6", "--section-editor --part=5/6", "--section-editor --part=6/6",
        "--views --part=2/2", "--views --part=1/2", "--rounded-tips --part=1/2", "--rounded-tips --part=2/2", "--ui-p0", "--ui-w7-analysis",
        "--properties-cells --part=2/2", "--ui-w7-cad", "--wave10-ui --part=1/2", "--wave10-ui --part=2/2", "--sweeps", "--properties-cells --part=1/2",
        "--optimize", "--status-strip --part=1/3", "--status-strip --part=2/3", "--setup", "--ui-w7-shell",
        "--status-strip --part=3/3", "--export-cad", "--shell-model", "--studio-viewport --part=1/2", "--studio-viewport --part=2/2",
        "--wave5-ux --part=1/2", "--wave5-ux --part=2/2",
    ];

    /// <summary>The mode that runs the wall-clock ceiling check T_TC_Perf_PlanHeldDragFrameMeasured (Ruling 291).</summary>
    internal const string CeilingMode = "--perf-ceilings";

    /// <summary>The serial tail: run one at a time after every parallel suite has exited, so a wall-clock ceiling measures a
    /// machine with no other Desktop child on it (TIME-LIMIT-CALIBRATED-ELSEWHERE). The --uia-probe parts and --solver-setup run
    /// here too (track E8): they read keyboard focus and listen on the desktop from another process, which needs the machine alone. In the
    /// 10-slot wave all eight hit the 120 s child limit; eight at once without the wave took 63-87 s but lost focus rows in 3 of
    /// 3 runs; each alone took 27-33 s.</summary>
    internal static readonly string[] TailModes =
    [
        CeilingMode, "--solver-setup",
        "--uia-probe --part=1/8", "--uia-probe --part=2/8", "--uia-probe --part=3/8", "--uia-probe --part=4/8",
        "--uia-probe --part=5/8", "--uia-probe --part=6/8", "--uia-probe --part=7/8", "--uia-probe --part=8/8",
    ];
    public static async Task<int> Run(string[] args)
    {
        // A full run also writes its log to the file tools/run-tests.sh names: dotnet test shows harness output only when a
        // check fails, so a green gate's SUITE-TIME, MARGIN and INFO timing lines would otherwise reach no one.
        if (args.Length == 0 && Environment.GetEnvironmentVariable("CFD_DESKTOP_HARNESS_LOG") is { Length: > 0 } harnessLog)
            Console.SetOut(new TeeWriter(Console.Out, new StreamWriter(harnessLog) { AutoFlush = true }));
        CfdWorkbench.Desktop.Tests.DesktopChecks.MarkMainEntry();
        if (!CfdWorkbench.Desktop.Tests.NoRealSolverFactory.LiveRunsAllowed)
            WorkbenchController.NewCfdSubstrateFactory = () => new CfdWorkbench.Desktop.Tests.NoRealSolverFactory();
        if (!CfdWorkbench.Desktop.Tests.NoRealSetupActions.LiveSetupAllowed)
            CfdWorkbench.Analysis.SolverSetup.SolverSetupService.NewProductActions = _ => new CfdWorkbench.Desktop.Tests.NoRealSetupActions();
        // FR-117: no check changes the real remembered runs folder; the product setting is a scratch one for the whole run.
        CfdWorkbench.Desktop.Tests.RunsFolderChoiceTests.UseScratchSetting();
        // Wave 6 #6: keep harness audit writes in an isolated private subdirectory (never directly in shared %TEMP% root).
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(WorkbenchAuditLogStore.PathEnvironmentVariable)))
            WorkbenchAuditLogStore.TestDefaultPathOverride = Path.Combine(CfdWorkbench.Desktop.Tests.TestTemp.NewDirectory("cfdw-harness-audit-"), "workbench-audit.jsonl");
        var failureProbe = args.FirstOrDefault(arg => arg.StartsWith(CfdWorkbench.Desktop.Tests.SelfLaunchTests.FailureProbe, StringComparison.Ordinal));
        // The harness prints a crash's message and frame (the Windows ring died with the type only); the failure probe keeps the product shape.
        if (failureProbe is not null && CfdWorkbench.Desktop.Tests.AppRecordTests.IsProbe)
            CfdWorkbench.Desktop.Tests.AppRecordTests.Probe(failureProbe[CfdWorkbench.Desktop.Tests.SelfLaunchTests.FailureProbe.Length..]);
        StartupFailure.Install(detail: failureProbe is null);
        // A stage name before it runs: the last STAGE or SUITE line in a crashed log names where it died.
        static void Stage(string name) => CfdWorkbench.Desktop.Tests.DesktopChecks.Stage(name, Console.Out);
        if (failureProbe is not null) throw new InvalidOperationException(failureProbe);
        // `--theme-evidence` (tools/verify-application-adapters.py, Debug): the same in-process prefix as a full run, then only the
        // suite that prints the THEME-ROW matrix. The fast ring runs every mode in Release (docs/plans/test-cost.md L2).
        bool themeEvidence = args is ["--theme-evidence"];
        if (args.Length == 0 || themeEvidence) { Stage("SelfLaunchTests"); CfdWorkbench.Desktop.Tests.SelfLaunchTests.Run(); }

        // CR2: the SkiaSharp vertices-lifetime probe; never in Spawn's list or a ring, live only under CFD_VERTICES_GC_PROBE=1.
        if (args is [CfdWorkbench.Desktop.Tests.VerticesLifetimeProbe.Mode])
            Environment.Exit(CfdWorkbench.Desktop.Tests.VerticesLifetimeProbe.Spawn());
        if (args is [var probeMode] && probeMode.StartsWith(CfdWorkbench.Desktop.Tests.VerticesLifetimeProbe.Mode + "=", StringComparison.Ordinal))
            Environment.Exit(CfdWorkbench.Desktop.Tests.VerticesLifetimeProbe.RunArm(probeMode[(probeMode.IndexOf('=') + 1)..]));

        // FR-004 (G10): the out-of-process UIA reader a --uia-probe check launches; no Avalonia, no check, no suite.
        if (args is [CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ReaderMode, var readHwnd])
            Environment.Exit(CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ReaderMain(readHwnd));
        if (args is [CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ReaderMode, var listenHwnd, CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ListenFlag])
            Environment.Exit(CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ReaderMain(listenHwnd, listen: true));
        if (args is [CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ReaderMode, var coldHwnd, CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ColdListenFlag])
            Environment.Exit(CfdWorkbench.Desktop.Tests.UiaCurrentStateTests.ReaderMain(coldHwnd, listen: true, cold: true));

        // Ruling 184: report the scale and nothing else (no check, no suite). Listed in no Spawn call and no ring.
        if (args is ["--scale-diagnostic"])
        {
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ScaleDiagnostic(mode =>
            {
                AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
                return CfdWorkbench.Desktop.Tests.DesktopChecks.ScaleContextLine(mode);
            }, Console.Out));
        }

        // Wave 5 off-screen 1080p@30fps narrated teaser-video vignette recorder CLI (never spawned by SuiteModes; invoked explicitly).
        if (args.Contains("--record-vignettes", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            int rc = InvokeOptionalRunner("VignetteDirectorRunner", "RunCli", [args]);
            Environment.Exit(rc);
        }

        // Three checks of wave 6 that are one long scenario each (up to 79 s on a hosted runner, of the 120 s of a suite): one a part, nothing beside it.
        if (args.Contains("--wave6-long", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("wave6-long");
            CfdWorkbench.Desktop.Tests.StudioWave6GrillingAndChartsTests.RunLong();
            CfdWorkbench.Desktop.Tests.Wave6SweepsAndAnalysisChartsTests.RunLong();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--wave6-ux", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("wave6-ux");
            CfdWorkbench.Desktop.Tests.ShellWave6FoundationTests.Run();
            RunOptionalSuite("StudioWave6GrillingAndChartsTests");
            RunOptionalSuite("Wave6SweepsAndAnalysisChartsTests");
            RunOptionalSuite("Wave6ResultsRunSetupSettingsTests");
            RunOptionalSuite("Wave6CfdwPersistenceTests");
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--wave5-ux", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("wave5-ux");
            CfdWorkbench.Desktop.Tests.ShellWave5FoundationTests.Run();
            RunOptionalSuite("StudioWave5SeamlessUxTests");
            RunOptionalSuite("CadWave5DiscoverabilityTests");
            RunOptionalSuite("SetupNotebookWave5ExplainTests");
            RunOptionalSuite("AnalysisSweepsWave5ExplainTests");
            RunOptionalSuite("RunResultsDialogsWave5ExplainTests");
            RunOptionalSuite("VignetteDirectorTests");
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--section-canvas", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("section-canvas");
            CfdWorkbench.Desktop.Tests.SectionCanvasTests.Run();
            Console.WriteLine("SectionCanvas tests passed.");
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--catalog-dialog", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("catalog-dialog");
            CfdWorkbench.Desktop.Tests.CatalogDialogTests.Run();
            CfdWorkbench.Desktop.Tests.SourceTextTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        // Named-check suites (docs/design/app-shell.md §12.2): each prints PASS/FAIL lines and exits nonzero if any failed.
        if (args.Contains("--shell-model", StringComparer.Ordinal))
        {
            CfdWorkbench.Desktop.Tests.ShellModelTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--studio-viewport", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("studio-viewport");
            CfdWorkbench.Desktop.Tests.StudioViewportTests.Run();
            CfdWorkbench.Desktop.Tests.LiveGpuStudioDesktopTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--studio-desktop", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("studio-desktop");
            CfdWorkbench.Desktop.Tests.StudioDesktopTests.Run();
            CfdWorkbench.Desktop.Tests.StudioSolveTests.Run();
            CfdWorkbench.Desktop.Tests.RunsFolderChoiceTests.RunStudio();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--controller-shell", StringComparer.Ordinal))
        {
            CfdWorkbench.Desktop.Tests.ControllerShellTests.Run();
            CfdWorkbench.Desktop.Tests.StoreCodeSurfaceTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        // The THEME-ROW matrix alone: the verify-application-adapters gate's evidence, and a readiness check (Ruling 143).
        if (args.Contains("--theme-matrix", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("theme-matrix");
            CfdWorkbench.Desktop.Tests.ShellWindowTests.RunThemeMatrix();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--shell-window", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("shell-window");
            CfdWorkbench.Desktop.Tests.ShellWindowTests.Run();
            CfdWorkbench.Desktop.Tests.WindowsShellTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--plan-canvas", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("plan-canvas");
            CfdWorkbench.Desktop.Tests.PlanCanvasTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--views", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("views");
            CfdWorkbench.Desktop.Tests.ViewCameraTests.Run();
            CfdWorkbench.Desktop.Tests.ControllerViewTests.Run();
            CfdWorkbench.Desktop.Tests.ElevationTests.Run();
            CfdWorkbench.Desktop.Tests.View3dTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--properties-view", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("properties-view");
            CfdWorkbench.Desktop.Tests.PropertiesViewTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--properties-cells", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("properties-cells");
            CfdWorkbench.Desktop.Tests.PropertiesCellsTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--section-editor", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("section-editor");
            CfdWorkbench.Desktop.Tests.ControllerSectionTests.Run();
            CfdWorkbench.Desktop.Tests.SectionEditorTests.Run();
            CfdWorkbench.Desktop.Tests.CatalogDialogTests.Run();
            CfdWorkbench.Desktop.Tests.SourceTextTests.Run();
            CfdWorkbench.Desktop.Tests.FolderRefusalDialogTests.Run();
            CfdWorkbench.Desktop.Tests.FolderRefusalDialogTests.RunWindowsStore();
            CfdWorkbench.Desktop.Tests.SaveBlockedDialogTests.Run();
            CfdWorkbench.Desktop.Tests.ControllerShellOneDriveTests.Run();
            CfdWorkbench.Desktop.Tests.ExportTests.Run();
            CfdWorkbench.Desktop.Tests.ExportStlTests.Run();
            CfdWorkbench.Desktop.Tests.ExportThreeMfTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--ui-p0", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("ui-p0");
            CfdWorkbench.Desktop.Tests.UiP0HardeningTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--ui-w7-shell", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("ui-w7-shell");
            CfdWorkbench.Desktop.Tests.UiW7ShellTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--ui-w7-cad", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("ui-w7-cad");
            CfdWorkbench.Desktop.Tests.UiW7CadTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--ui-w7-analysis", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("ui-w7-analysis");
            CfdWorkbench.Desktop.Tests.UiW7AnalysisTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--uia-probe", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("uia-probe");
            CfdWorkbench.Desktop.Tests.WindowsUiaTreeTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--sweeps", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("sweeps");
            CfdWorkbench.Desktop.Tests.SweepViewTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--setup", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("setup");
            CfdWorkbench.Desktop.Tests.SetupViewTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--status-strip", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("status-strip");
            CfdWorkbench.Desktop.Tests.StatusStripTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--export-cad", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("export-cad");
            CfdWorkbench.Desktop.Tests.ExportCadDialogTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--solver-setup", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("solver-setup");
            CfdWorkbench.Desktop.Tests.SolverSetupViewTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--wave10-ui", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("wave10-ui");
            CfdWorkbench.Desktop.Tests.Wave10UiTests.Run();
            CfdWorkbench.Desktop.Tests.RunFromProductTests.Run();
            CfdWorkbench.Desktop.Tests.RunsFolderChoiceTests.Run();
            CfdWorkbench.Desktop.Tests.OldRunTipShapeTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--wave11-ai", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("wave11-ai");
            CfdWorkbench.Desktop.Tests.Wave11AiUiTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--perf-ceilings", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("perf-ceilings");
            CfdWorkbench.Desktop.Tests.TipCornerDesktopTests.RunPerfCeilings();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--rounded-tips", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("rounded-tips");
            CfdWorkbench.Desktop.Tests.RoundedTipDesktopTests.Run();
            CfdWorkbench.Desktop.Tests.TipCornerDesktopTests.Run();
            CfdWorkbench.Desktop.Tests.GestureFanoutTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--notebook", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("notebook");
            CfdWorkbench.Desktop.Tests.NotebookDesktopTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        if (args.Contains("--optimize", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("optimize");
            CfdWorkbench.Desktop.Tests.OptimizationDesktopTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        // Area 3 Analysis (docs/design/area3-analysis.md §18.2, seam S-A8): one child of the Desktop harness. PRE registers the mode
        // with three empty suites; TGL, LAY and PNA fill their own suite files only.
        if (args.Contains("--analysis", StringComparer.Ordinal))
        {
            AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("analysis");
            CfdWorkbench.Desktop.Tests.AnalysisToggleTests.Run();
            CfdWorkbench.Desktop.Tests.AnalysisFeedTests.Run();
            CfdWorkbench.Desktop.Tests.AnalysisHistoricalFeedTests.Run();
            CfdWorkbench.Desktop.Tests.AnalysisLayerTests.Run();
            CfdWorkbench.Desktop.Tests.AnalysisPanelTests.Run();
            CfdWorkbench.Desktop.Tests.ComparePaneTests.Run();
            CfdWorkbench.Desktop.Tests.StaleConditionsTests.Run();
            CfdWorkbench.Desktop.Tests.NotResolvedViewTests.Run();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        // A child that sleeps inside one named check, so a test can prove the parent's TIMEOUT line names it (PVH); never spawned by Spawn.
        if (args.Contains("--inflight-probe", StringComparer.Ordinal))
        {
            CfdWorkbench.Desktop.Tests.DesktopChecks.Check("InFlightProbe_SleepsPastTheTimeout", () => Thread.Sleep(TimeSpan.FromSeconds(60)));
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        // DRAIN-ON-ARM64-LAPTOP: a child that starts a grandchild with inherited standard handles and exits at once, so a test can prove
        // the parent's DRAIN line names the grandchild as the pipe holder. The grandchild holds the pipes for 5 s. Never spawned by Spawn.
        if (args.Contains("--drain-probe", StringComparer.Ordinal))
        {
            using var grandchild = System.Diagnostics.Process.Start(CfdWorkbench.Desktop.Tests.SelfLaunch.StartInfo("--drain-probe-hold"))!;
            Console.WriteLine($"DRAIN-PROBE grandchild pid={grandchild.Id}");
            Environment.Exit(0);
        }
        if (args.Contains("--drain-probe-hold", StringComparer.Ordinal))
        {
            Thread.Sleep(TimeSpan.FromSeconds(5));
            Environment.Exit(0);
        }

        // Readiness tier (docs/design/m12b-points.md §12.3): never spawned by run-tests.sh or DesktopChecks.Spawn.
        // PRE adds the switch; U1a and U1b fill the RunReadiness members it calls.
        if (args.Contains("--readiness", StringComparer.Ordinal))
        {
            CfdWorkbench.Desktop.Tests.ControllerShellTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.PlanCanvasTests.RunReadiness();
            // PlanCanvasTests.RunReadiness sets up Avalonia (a second setup throws), so the line follows it: it precedes every check but
            // that suite's own frame-time checks. A subset (CFD_TEST_ONLY) runs none of those, so its line is before its first check.
            CfdWorkbench.Desktop.Tests.DesktopChecks.PrintScaleContext("readiness");
            CfdWorkbench.Desktop.Tests.ControllerViewTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.View3dTests.RunReadiness();
            // PlanCanvasTests.RunReadiness set up the Avalonia app above.
            CfdWorkbench.Desktop.Tests.SectionEditorTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.AnalysisToggleTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.AnalysisFeedTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.AnalysisPanelTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.DxSectionPanelTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.SectionForceViewTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.SectionMainAreaTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.PointsPaneTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.ElevationTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.PropertiesCellsTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.ShellWindowTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.GestureLimitTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.AnalysisLayerTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.ControllerSectionTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.PropertiesViewTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.StatusStripTests.RunReadiness();
            CfdWorkbench.Desktop.Tests.StageTimingTests.RunReadiness();
            Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.ExitCode);
        }

        Stage("native-review-options");
        var reviewValues = new Dictionary<string, string>
        {
            ["CFDW_REVIEW_MODE"] = "1", ["CFDW_REVIEW_PERSONA"] = "keyboard",
            ["CFDW_REVIEW_SIZE"] = "1024x700", ["CFDW_REVIEW_STATE"] = "invalid-input",
            ["CFDW_REVIEW_THEME"] = "dark", ["CFDW_REVIEW_REDUCED_MOTION"] = "1"
        };
        var review = NativeReviewOptions.Parse(key => reviewValues.GetValueOrDefault(key))
            ?? throw new Exception("Review selector was ignored");
        if (review.Persona != "keyboard" || review.Width != 1024 || review.Height != 700 ||
            review.State != "invalid-input" || review.Theme != "dark" || !review.ReducedMotion ||
            NativeReviewOptions.Parse(_ => null) is not null)
            throw new Exception("Native review selectors did not round-trip");
        var motionControl = new Button { Transitions = new Transitions { new DoubleTransition { Property = Button.OpacityProperty, Duration = TimeSpan.FromSeconds(1) } } };
        MainWindow.SuppressTransitions(motionControl);
        if (motionControl.Transitions is { Count: > 0 }) throw new Exception("Reduced-motion review retained a control transition");
        using (var reviewController = new WorkbenchController())
        {
            // The shell window types "-" into Span for this state; the controller keeps the certified Example and opens no draft.
            await review.ApplyStateAsync(reviewController);
            if (reviewController.Draft is not null || reviewController.Inspection?.Geometry.Status != GeometryStatus.Certified)
                throw new Exception("Invalid-input review state did not open the certified Example without a draft");
        }
        bool retiredDraftStateRefused = false;
        try { NativeReviewOptions.Parse(key => key == "CFDW_REVIEW_MODE" ? "1" : key == "CFDW_REVIEW_STATE" ? "draft" : null); }
        catch (ArgumentException) { retiredDraftStateRefused = true; }
        if (!retiredDraftStateRefused) throw new Exception("Review harness still offers the retired per-control draft state");
        bool reviewInvalidSizeRefused = false;
        try { NativeReviewOptions.Parse(key => key == "CFDW_REVIEW_MODE" ? "1" : key == "CFDW_REVIEW_SIZE" ? "900x600" : null); }
        catch (ArgumentException) { reviewInvalidSizeRefused = true; }
        if (!reviewInvalidSizeRefused) throw new Exception("Review harness accepted a window below its minimum size");
        using (var refusedReview = new WorkbenchController())
        {
            await new NativeReviewOptions("designer", 1280, 800, "refused-open", "system", false, null)
                .ApplyStateAsync(refusedReview);
            if (refusedReview.Inspection?.Geometry.Status != GeometryStatus.Certified ||
                string.IsNullOrEmpty(refusedReview.AcceptedSource) || refusedReview.PendingOriginal is null)
                throw new Exception("Refused-open review state did not preserve a real accepted source and refused bytes");
        }
        using (var denseFileReview = new WorkbenchController())
        {
            await new NativeReviewOptions("dense", 1024, 700, "file", "dark", true,
                "src/CfdWorkbench.Desktop/Assets/example.foil").ApplyStateAsync(denseFileReview);
            if (denseFileReview.Inspection?.Geometry.Status != GeometryStatus.Certified)
                throw new Exception("File review state did not admit the real certified source");
        }
        bool falseNotAssessedRefused = false;
        try
        {
            using var notAssessedReview = new WorkbenchController();
            await new NativeReviewOptions("designer", 1024, 700, "not-assessed", "system", false,
                "src/CfdWorkbench.Desktop/Assets/example.foil").ApplyStateAsync(notAssessedReview);
        }
        catch (ArgumentException) { falseNotAssessedRefused = true; }
        if (!falseNotAssessedRefused) throw new Exception("Review harness falsely labelled certified source Not assessed");
        string geometryPath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"geometry-{Guid.NewGuid():N}.foil");
        try
        {
            var validBytes = await File.ReadAllTextAsync("src/CfdWorkbench.Desktop/Assets/example.foil");
            var invalidGeometry = validBytes.Replace("points [(0, 0), (0.1, 0)", "points [(0, 1), (0.1, 0)", StringComparison.Ordinal);
            if (invalidGeometry == validBytes) throw new Exception("Invalid geometry fixture construction failed");
            await File.WriteAllTextAsync(geometryPath, invalidGeometry);
            using var invalidGeometryReview = new WorkbenchController();
            await new NativeReviewOptions("designer", 1024, 700, "invalid-geometry", "system", false, geometryPath)
                .ApplyStateAsync(invalidGeometryReview);
            if (invalidGeometryReview.Inspection is not null || invalidGeometryReview.PendingOriginal is null)
                throw new Exception("Invalid geometry review was accepted or original bytes were lost");
        }
        finally { File.Delete(geometryPath); }

        using var workbench = new WorkbenchController();
        await workbench.OpenExampleAsync();
        if (workbench.Inspection?.Geometry.Status != GeometryStatus.Certified) throw new Exception("Example is not certified");
        if (workbench.Points.Count != 15) throw new Exception("Expected 15 certified samples");
        string source = workbench.AcceptedSource;
        string acceptedHash = workbench.Inspection.Authored.Binding.SourceHash;
        await workbench.OpenFoilAsync(Encoding.UTF8.GetBytes("not FoilDSL"), "invalid.foil");
        if (workbench.AcceptedSource != source || workbench.Inspection?.Authored.Binding.SourceHash != acceptedHash)
            throw new Exception("Rejected FoilDSL replaced the active accepted document");
        string invalidNativePath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"invalid-{Guid.NewGuid():N}.cfdw.json");
        try
        {
            await File.WriteAllTextAsync(invalidNativePath, "not a native project");
            try { await workbench.OpenPathAsync(invalidNativePath); }
            catch (ContractError) { }
            if (workbench.AcceptedSource != source || workbench.Inspection?.Authored.Binding.SourceHash != acceptedHash)
                throw new Exception("Rejected native project replaced the active accepted document");
        }
        finally { File.Delete(invalidNativePath); }
        await workbench.EnterSectionAsync(0, EntryOrigin.Properties);
        var sectionVertex = workbench.SectionCurve(SurfaceSide.Upper)!.Points.First(vertex => vertex.Freedom != PointFreedom.Fixed);
        await workbench.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, sectionVertex.Id, sectionVertex.SpanMeters,
            sectionVertex.Ordinate + .01));
        if (workbench.Section?.Draft.Cursor != 1) throw new Exception("Section step was not shown");
        workbench.CancelSection();
        if (workbench.AcceptedSource != source) throw new Exception("Cancel changed accepted source");
        await workbench.EnterSectionAsync(0, EntryOrigin.Properties);
        await workbench.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, sectionVertex.Id, sectionVertex.SpanMeters,
            sectionVertex.Ordinate + .01));
        await workbench.FinishSectionAsync();
        if (workbench.AcceptedSource == source) throw new Exception("Finish did not change source");
        workbench.Changed += () =>
        {
            if (workbench.Provenance.StartsWith("accepted", StringComparison.Ordinal) &&
                workbench.Frame is { } shown && workbench.Inspection is { } active &&
                shown.SourceHash != active.Authored.Binding.SourceHash)
                throw new Exception("A stale frame was displayed as the current accepted identity");
        };
        workbench.Undo();
        if (workbench.AcceptedSource != source) throw new Exception("Undo did not restore source");
        workbench.Redo();
        if (workbench.AcceptedSource == source) throw new Exception("Redo did not restore edit");
        string conflictPath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"existing-{Guid.NewGuid():N}.cfdw.json");
        byte[] foreignImage = Encoding.UTF8.GetBytes("foreign project bytes");
        // A named check, not a throw: on Windows the store answers DOC-UNSUPPORTED-PERSISTENCE until W-2 B2, and a throw here aborted
        // the whole harness and hid every later check (WRT-HARNESS-ABORT). The assertion is unchanged; the failure is one FAIL line.
        CfdWorkbench.Desktop.Tests.DesktopChecks.Check("Save_ExistingFile_DefiniteCreateOnlyConflict", () =>
        {
            try
            {
                File.WriteAllBytes(conflictPath, foreignImage);
                var conflict = workbench.SaveAsync(conflictPath).GetAwaiter().GetResult();
                if (conflict.Code != "DOC-CONFLICT") throw new Exception("Expected definite create-only save conflict; actual " + conflict.Code);
                if (workbench.SaveUncertain) throw new Exception("Definite prepublication conflict entered uncertain-save state");
                if (!File.ReadAllBytes(conflictPath).SequenceEqual(foreignImage))
                    throw new Exception("Save conflict changed existing disk bytes");
            }
            finally { File.Delete(conflictPath); }
        });
        var uncertainStore = new UncertainStore();
        using (var uncertainWorkbench = new WorkbenchController(_ => uncertainStore))
        {
            await uncertainWorkbench.OpenExampleAsync();
            string attemptedPath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"uncertain-{Guid.NewGuid():N}.cfdw.json");
            var first = await uncertainWorkbench.SaveAsync(attemptedPath);
            if (first.Code != "DOC-SAVE-UNCERTAIN" || !uncertainWorkbench.SaveUncertain ||
                uncertainWorkbench.UncertainPath != attemptedPath || !uncertainWorkbench.IsDirty)
                throw new Exception("First Save As did not retain its uncertain path and dirty source");
            if (await uncertainWorkbench.ResolveUncertainSaveAsync() || !uncertainWorkbench.IsDirty)
                throw new Exception("Matching readback or conflict incorrectly acknowledged durability");
            if (!await uncertainWorkbench.ResolveUncertainSaveAsync() || uncertainWorkbench.IsDirty ||
                uncertainWorkbench.NativePath != attemptedPath)
                throw new Exception("Confirmed durable retry did not acknowledge exact first Save As image");
        }
        var delayedStore = new DelayedStore();
        using (var replacingWorkbench = new WorkbenchController(_ => delayedStore))
        {
            await replacingWorkbench.OpenExampleAsync();
            string attemptedPath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"held-{Guid.NewGuid():N}.cfdw.json");
            var heldSave = replacingWorkbench.SaveAsync(attemptedPath);
            await delayedStore.Started.Task;
            await replacingWorkbench.OpenExampleAsync();
            string? replacementId = replacingWorkbench.Inspection!.Authored.Binding.AcceptedId;
            delayedStore.Release();
            await heldSave;
            if (replacingWorkbench.Inspection?.Authored.Binding.AcceptedId != replacementId ||
                replacingWorkbench.NativePath is not null || !replacingWorkbench.IsDirty)
                throw new Exception("Late save acknowledged or attached its path to a replacement session");
        }
        // A named check, not top-level throws: every step opens or saves through the real store, which answers DOC-UNSUPPORTED-PERSISTENCE on
        // Windows until W-2 B2, and a throw here aborted the harness and hid every later check (WRT-HARNESS-ABORT).
        CfdWorkbench.Desktop.Tests.DesktopChecks.Check("Recovery_SaveReopenResume_KeepsDraftSeparateFromAccepted",
            () => RecoverySaveReopenResumeAsync().GetAwaiter().GetResult());
        async Task RecoverySaveReopenResumeAsync()
        {
            string recoveryPath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"recovery-{Guid.NewGuid():N}.cfdw.json");
            string seedRecoveryPath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"seed-recovery-{Guid.NewGuid():N}.cfdw.json");
            try
            {
                // The rail draft left after the per-control draft API retired is a resumed M1.2a recovery (golden bytes).
                File.Copy("tests/CfdWorkbench.Core.Tests/Fixtures/m12b/m12a-rail-recovery.cfdw", seedRecoveryPath);
                using var savingDraft = new WorkbenchController();
                await savingDraft.OpenPathAsync(seedRecoveryPath);
                string acceptedBeforeDraft = savingDraft.Inspection!.Authored.Binding.SourceHash;
                savingDraft.ResumeRecovery();
                byte[] retainedDraftBytes = savingDraft.Draft!.Bytes;
                var savedRecovery = await savingDraft.SaveAsync(recoveryPath);
                if (savedRecovery.Code != "OK" || savingDraft.IsDirty)
                    throw new Exception("Durable recovery save did not settle the unchanged visible draft; save answered " + savedRecovery.Code);
                using var reopenedDraft = new WorkbenchController();
                await reopenedDraft.OpenPathAsync(recoveryPath);
                if (!reopenedDraft.HasRecovery || reopenedDraft.Draft is not null ||
                    reopenedDraft.Inspection?.Authored.Binding.SourceHash != acceptedBeforeDraft)
                    throw new Exception("Native reopen did not offer a separate draft beside the original accepted source");
                if (reopenedDraft.RecoverySource != Encoding.UTF8.GetString(retainedDraftBytes))
                    throw new Exception("Native recovery offer does not expose exact retained draft bytes");
                using var recoveryReview = new WorkbenchController();
                await new NativeReviewOptions("screen-reader", 1024, 700, "recovery", "high-contrast", true, recoveryPath)
                    .ApplyStateAsync(recoveryReview);
                if (!recoveryReview.HasRecovery || recoveryReview.Draft is not null ||
                    recoveryReview.Inspection?.Authored.Binding.SourceHash != acceptedBeforeDraft)
                    throw new Exception("Recovery review state bypassed the saved-project offer");
                recoveryReview.ResumeRecovery();
                if (recoveryReview.Draft is null || !recoveryReview.Draft.Bytes.SequenceEqual(retainedDraftBytes))
                    throw new Exception("Resumed recovery did not bind its current draft bytes");
                reopenedDraft.ResumeRecovery();
                if (reopenedDraft.Draft is null || !reopenedDraft.Draft.Bytes.SequenceEqual(retainedDraftBytes) ||
                    reopenedDraft.Inspection?.Authored.Binding.SourceHash != acceptedBeforeDraft)
                    throw new Exception("Resume did not keep recovery separate from accepted identity");
                var invalidImage = JsonNode.Parse(await File.ReadAllTextAsync(recoveryPath))!;
                invalidImage["recovery"]!["utf8Base64Chunks"] = new JsonArray(Convert.ToBase64String(Encoding.UTF8.GetBytes("not FoilDSL")));
                string invalidRecoveryPath = CfdWorkbench.Desktop.Tests.TestTemp.Combine($"invalid-recovery-{Guid.NewGuid():N}.cfdw.json");
                await File.WriteAllTextAsync(invalidRecoveryPath, invalidImage.ToJsonString());
                using var invalidRecovery = new WorkbenchController();
                try { await invalidRecovery.OpenPathAsync(invalidRecoveryPath); }
                finally { File.Delete(invalidRecoveryPath); }
                invalidRecovery.ResumeRecovery();
                if (invalidRecovery.Draft is null ||
                    invalidRecovery.RecoverySource != "not FoilDSL" ||
                    invalidRecovery.Inspection?.Authored.Binding.SourceHash != acceptedBeforeDraft)
                    throw new Exception("Unprojectable recovery draft did not retain raw bytes and accepted source separately");
                if (!invalidRecovery.DraftInputValid) throw new Exception("Unprojectable recovery was marked as invalid numeric input");
                await invalidRecovery.PreviewAsync();
                if (invalidRecovery.Provenance != "draft — unavailable geometry" ||
                    !invalidRecovery.DraftInputValid || invalidRecovery.Inspection?.Authored.Binding.SourceHash != acceptedBeforeDraft)
                    throw new Exception("Unprojectable recovery could not report Preview diagnostics without changing accepted source");
                // Ruling 158 (5)-(7): a draft that is not a section has no station; the status is plain and ends with the code, never leads with it.
                if (!invalidRecovery.Status.StartsWith("This shape ", StringComparison.Ordinal) ||
                    !invalidRecovery.Status.Contains(" (", StringComparison.Ordinal) ||
                    !invalidRecovery.Status.Contains("The last valid shape is still shown", StringComparison.Ordinal) ||
                    invalidRecovery.Status.Contains("Draft ", StringComparison.Ordinal))
                    throw new Exception("Unavailable draft status is not the Ruling 158 sentence: " + invalidRecovery.Status);
            }
            finally { File.Delete(recoveryPath); File.Delete(seedRecoveryPath); }
        }
        Console.WriteLine("Desktop Example, bounded preview, cancel, apply, undo and redo passed.");

        AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
        var loadedStyles = (Styles)AvaloniaXamlLoader.Load(
            new Uri("avares://CfdWorkbench.Desktop/Styles.axaml"), null);
        var expectedThemeBrushes = new (string Key, string Light, string Dark, string HighContrast)[]
        {
            ("CanvasBrush", "#f0f2f1", "#172326", "#000000"),
            ("SurfaceBrush", "#fbfcfb", "#1e2d31", "#000000"),
            ("SurfaceSoftBrush", "#e8edeb", "#2a3d40", "#000000"),
            ("InkBrush", "#1b2929", "#ebf3f0", "#ffffff"),
            ("MutedBrush", "#526362", "#b2c4bf", "#ffffff"),
            ("LineBrush", "#c9d3cf", "#49605b", "#ffffff"),
            ("PrimaryBrush", "#006c67", "#88d8c6", "#ffee58"),
            ("OnPrimaryBrush", "#ffffff", "#172326", "#000000"),
            ("DangerBrush", "#a92e37", "#ffaeb5", "#ffee58"),
            ("ViewportBrush", "#17272c", "#17272c", "#000000"),
            ("ViewportGridBrush", "#344b50", "#344b50", "#ffffff"),
            ("ViewportInkBrush", "#edf4f2", "#edf4f2", "#ffffff"),
            ("FoilBrush", "#85c9c4", "#85c9c4", "#ffee58"),
            ("StationBrush", "#66ddc8", "#66ddc8", "#00ffff")
        };
        void AssertThemeBrushes(bool emit)
        {
            foreach (var (key, light, dark, highContrast) in expectedThemeBrushes)
                foreach (var (variant, expected) in new[] {
                    (ThemeVariant.Light, light), (ThemeVariant.Dark, dark),
                    (NativeReviewThemes.HighContrast, highContrast) })
                {
                    if (!loadedStyles.TryGetResource(key, variant, out var value) ||
                        value is not ISolidColorBrush brush || brush.Color != Color.Parse(expected))
                        throw new Exception($"Loaded XAML theme brush {variant.Key}/{key}: " +
                            $"expected {expected}, observed {((value as ISolidColorBrush)?.Color.ToString() ?? "missing/non-solid")}");
                    if (emit)
                        Console.WriteLine($"THEME-RESOURCE {variant.Key}/{key}=#{brush.Color.A:X2}{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}");
                }
        }
        AssertThemeBrushes(emit: true);
        foreach (var (key, light, dark, highContrast) in new[] {
            ("SystemControlFocusVisualPrimaryBrush", "#006c67", "#88d8c6", "#ffee58"),
            ("SystemControlFocusVisualSecondaryBrush", "#1b2929", "#ebf3f0", "#ffffff") })
            foreach (var (variant, expected) in new[] {
                (ThemeVariant.Light, light), (ThemeVariant.Dark, dark),
                (NativeReviewThemes.HighContrast, highContrast) })
            {
                if (!loadedStyles.TryGetResource(key, variant, out var value) ||
                    value is not ISolidColorBrush brush || brush.Color != Color.Parse(expected) ||
                    !(Math.Abs(brush.Opacity - 1) <= 0.000001))
                    throw new Exception($"Loaded XAML focus brush {variant.Key}/{key} is missing, translucent, or wrong");
                Console.WriteLine($"THEME-FOCUS-RESOURCE {variant.Key}/{key}=#{brush.Color.A:X2}{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}");
            }
        loadedStyles.Resources["SurfaceBrush"] = new SolidColorBrush(Color.Parse("#fbfcfb"));
        bool shadowMutationRefused = false;
        try { AssertThemeBrushes(emit: false); }
        catch (Exception error) when (error.Message.Contains("Dark/SurfaceBrush", StringComparison.Ordinal))
        { shadowMutationRefused = true; }
        loadedStyles.Resources.Remove("SurfaceBrush");
        if (!shadowMutationRefused) throw new Exception("Root-key shadow mutation escaped loaded-resource control");
        Console.WriteLine("THEME-SHADOW-MUTATION refused Dark/SurfaceBrush");
        AssertThemeBrushes(emit: false);
        Console.WriteLine("THEME-RESOURCE-CHECK loaded-XAML Light/Dark/HighContrast 42");
        CfdWorkbench.Desktop.Tests.StageTimingTests.Run();
        CfdWorkbench.Desktop.Tests.TipCornerDesktopTests.RunHarnessOrder();
        Stage("SectionCanvasTests");
        CfdWorkbench.Desktop.Tests.SectionCanvasTests.Run();
        Stage("spawn");
        // Longest first by measured SUITE-TIME, so the slots never wait on a long part started last (docs/plans/test-cost.md
        // L5/L6, B2 9.5). 2026-10-05, load 16-20, seconds: plan-canvas 33.6/28.6, properties-view 26.1/23.0, shell-window
        // 24.4/21.5, views 20.2/16.8, section-editor 18.9/17.3, controller-shell 15.3, properties-cells 12.8/11.5,
        // status-strip 12.0/10.3/7.0. Greedy on 8 slots in this order ends at 40.6 s; the earlier order ended at 44.7 s.
        // SUITE-TIME shows when to re-order. Re-ordered 2026-10-08 (Ruling 143) after moving 22 checks to readiness; load 9-17,
        // seconds: section-editor 27.2/24.1, properties-view 27.1/23.6, shell-window 25.3/22.7, plan-canvas 21.4/21.2,
        // controller-shell 21.0, views 18.1/16.7, analysis 16.7, properties-cells 9.6/9.5, status-strip 8.5/6.2/6.0. `--analysis`
        // had been last and started at about 25 s, so it set the Desktop wall; on 10 slots it now starts with the second wave.
        // Ruling 287 (2026-12-02, quiet 20-core ARM64 laptop, Release, 12 slots, seconds): plan-canvas 83.1/100.3 (the 120 s
        // child limit's margin was 17 %), section-editor 75.7/71.3, shell-window 73.5/74.7, controller-shell 70.5,
        // properties-view 58.8/61.1, analysis 55.3, notebook 51.9, views 40.8/44.2, rounded-tips 37.6, ui-p0 36.0. plan-canvas
        // and section-editor now run as three parts each, and the order is longest first again. Full runs are Release; Debug
        // runs a suite at about 1.2-3x these and is for single checks and suites.
        if (themeEvidence) Environment.Exit(CfdWorkbench.Desktop.Tests.DesktopChecks.Spawn("--theme-matrix"));
        CfdWorkbench.Desktop.Tests.DesktopChecks.SettleGuard();
        int spawnedExit = CfdWorkbench.Desktop.Tests.DesktopChecks.SpawnThenTail(SuiteModes, TailModes);
        // The in-process checks above fail the run too, not only the child suites.
        return spawnedExit != 0 ? spawnedExit : CfdWorkbench.Desktop.Tests.DesktopChecks.FailureCount > 0 ? 1 : 0;
    }

    private static void RunOptionalSuite(string className)
    {
        var type = typeof(DesktopHarness).Assembly.GetType("CfdWorkbench.Desktop.Tests." + className, throwOnError: false);
        var method = type?.GetMethod("Run", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, Type.EmptyTypes);
        method?.Invoke(null, null);
    }

    private static int InvokeOptionalRunner(string className, string methodName, object?[] invokeArgs)
    {
        var type = typeof(DesktopHarness).Assembly.GetType("CfdWorkbench.Desktop.Tests." + className, throwOnError: false)
                   ?? typeof(DesktopHarness).Assembly.GetType("CfdWorkbench.Desktop.Tests.Vignettes." + className, throwOnError: false);
        if (type is null)
        {
            Console.Error.WriteLine($"FAIL {className} is not compiled into CfdWorkbench.Desktop.Tests yet.");
            return 2;
        }
        var method = type.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (method is null)
        {
            Console.Error.WriteLine($"FAIL {className}.{methodName} not found.");
            return 2;
        }
        object? result = method.Invoke(null, invokeArgs);
        if (result is Task<int> taskInt)
            return taskInt.GetAwaiter().GetResult();
        if (result is Task task)
        {
            task.GetAwaiter().GetResult();
            return 0;
        }
        return result is int code ? code : 0;
    }
}

/// <summary>Writes every character to both writers: the harness's stdout and its log file.</summary>
sealed class TeeWriter(TextWriter first, TextWriter second) : TextWriter
{
    public override Encoding Encoding => first.Encoding;
    public override void Write(char value) { first.Write(value); second.Write(value); }
    public override void Write(string? value) { first.Write(value); second.Write(value); }
    public override void WriteLine(string? value) { first.WriteLine(value); second.WriteLine(value); }
    public override void Flush() { first.Flush(); second.Flush(); }
}

sealed class UncertainStore : IProjectStore
{
    private byte[]? image;
    private int saves;
    public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
    {
        image = request.Image;
        saves++;
        return Task.FromResult(saves switch
        {
            1 => new SaveResult("DOC-SAVE-UNCERTAIN", Identity.Sha256(image), true, false),
            2 => new SaveResult("DOC-CONFLICT", null, false, false),
            _ => new SaveResult("OK", Identity.Sha256(image), true, true)
        });
    }
    public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default)
    {
        if (image is null) throw new Exception("No captured image");
        return Task.FromResult(new ReadResult(image, Identity.Sha256(image)));
    }
    public void Dispose() { }
}

sealed class DelayedStore : IProjectStore
{
    private readonly TaskCompletionSource<SaveResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private byte[]? image;
    public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
    {
        image = request.Image;
        Started.SetResult(true);
        return completion.Task;
    }
    public void Release()
    {
        if (image is null) throw new Exception("No held save");
        completion.SetResult(new SaveResult("OK", Identity.Sha256(image), true, true));
    }
    public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default) => throw new NotSupportedException();
    public void Dispose() { }
}

namespace CfdWorkbench.Desktop.Tests
{
    /// <summary>The Desktop named-check harness, like the Core one (docs/design/app-shell.md §12.2).</summary>
    public static class DesktopChecks
    {
        private static int failures;

        /// <summary>Checks that printed FAIL in this process; the default run folds it into its exit code.</summary>
        public static int FailureCount => failures;

        /// <summary>
        /// Pumps the UI thread until <paramref name="task"/> completes, then returns its result (a faulted task rethrows). A task
        /// still incomplete after <paramref name="deadline"/> throws a named <see cref="TimeoutException"/>: a bare
        /// <c>GetResult()</c> on an incomplete task blocks the UI thread, which the task may need, until the 120 s child watchdog
        /// (PVH, 2026-10-12; defect class WAIT-UNBOUNDED-A).
        /// </summary>
        public static void PumpToCompletion(Task task, string what, TimeSpan deadline)
        {
            deadline = LaptopChecks.HangBound(deadline, LaptopChecks.Hosted);
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            while (!task.IsCompleted && System.Diagnostics.Stopwatch.GetElapsedTime(began) < deadline)
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            if (!task.IsCompleted)
                throw new TimeoutException($"{what} did not complete within {deadline.TotalSeconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} s");
            task.GetAwaiter().GetResult();
        }

        /// <summary>
        /// Ruling 81 (DR-RDY-1): a frame-time readiness budget fails only when the machine is quiet. Above the gate, or where the
        /// load is not recorded, the check prints <c>READINESS-MISS</c> with the load and neither passes nor fails: a loaded run
        /// is not evidence about the frame. The gate is Ruling 84/87's value (24) and it is kept on measured data: the quiet ring
        /// ends at load 12-18 and loaded runs at 40-125 (docs/proof/ring-b2/profile.md), so 24 separates them, and a frame
        /// median at load 12-18 sits at 9-14 ms against the 33 ms budget.
        /// </summary>
        public const double ReadinessLoadGate = 24.0;

        /// <summary>
        /// Ruling 81 on Windows (track N2): Windows has no getloadavg, so the load is the CPUs that other processes kept busy
        /// across the check (<see cref="OtherBusyCpus"/>), in a load average's units but sampled over the timed region, not
        /// smoothed over a minute. Ruling 298 sets the gate at 3.0 from the calibration in
        /// docs/proof/track-n2-load-source/README.md: a Windows frame over budget FAILs below 3.0 and is READINESS-MISS at
        /// or above it (the Unix gate fails at its value, Ruling 81/84).
        /// </summary>
        public const double WindowsReadinessLoadGate = 3.0;

        /// <summary>Whether a load equal to the gate still fails: yes for the Unix gate, no for Windows (Ruling 298, "below 3.0").</summary>
        public static bool ReadinessGateFailsAtValue => !OperatingSystem.IsWindows();

        /// <summary>The gate for this machine's load source: <see cref="WindowsReadinessLoadGate"/> on Windows, else <see cref="ReadinessLoadGate"/>.</summary>
        public static double? ReadinessGateHere => OperatingSystem.IsWindows() ? WindowsReadinessLoadGate : ReadinessLoadGate;

        public enum FrameVerdict { Pass, Fail, Miss }

        /// <summary>
        /// Ruling 177 (2) / 182: the in-process scale a window check ran at, printed once per mode before its first check, on pass as
        /// well as fail. A probe window gives the scale the checks' own windows get; the line reads the same on every machine.
        /// </summary>
        public static void PrintScaleContext(string mode)
        {
            if (avaloniaReady == 0) avaloniaReady = System.Diagnostics.Stopwatch.GetTimestamp();   // every window mode calls this right after SetupWithoutStarting
            Console.WriteLine(ScaleContextLine(mode));
        }

        // Track B (item 3): where one child's wall time goes, marked as the child passes each point. Stopwatch timestamps; 0 = not reached.
        private static long mainEntryMs, mainEntry, avaloniaReady, firstCheck, lastCheckEnd;

        /// <summary>Marks the harness entry: the time since the OS started the process, and the clock the other parts read from.</summary>
        public static void MarkMainEntry()
        {
            mainEntryMs = long.Parse(HarnessElapsedMs(), System.Globalization.CultureInfo.InvariantCulture);
            mainEntry = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        /// <summary>
        /// The child's own parts, printed as it exits: process start (OS start to harness entry), Avalonia start-up (entry to the
        /// first scale line; 0 in a mode that opens no window), fixture (to the first check) and checks (first check start to last end).
        /// </summary>
        private static string SplitPartsLine()
        {
            static long Ms(long from, long to) => from == 0 || to == 0 ? 0 : (long)System.Diagnostics.Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;
            long avaloniaEnd = avaloniaReady != 0 ? avaloniaReady : mainEntry;
            return $"SPLIT-PARTS process_start_ms={mainEntryMs} avalonia_ms={Ms(mainEntry, avaloniaEnd)} fixture_ms={Ms(avaloniaEnd, firstCheck)} checks_ms={Ms(firstCheck, lastCheckEnd)}";
        }

        /// <summary>The parent's STARTUP-SPLIT line: a child's four parts in seconds, their sum, and the sum's share of the wall it measured.</summary>
        public static string StartupSplitLine(string mode, string parts, double wallSeconds)
        {
            try
            {
                var seconds = parts.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(field => field.Split('='))
                    .ToDictionary(field => field[0], field => double.Parse(field[1], System.Globalization.CultureInfo.InvariantCulture) / 1000);
                double sum = seconds["process_start_ms"] + seconds["avalonia_ms"] + seconds["fixture_ms"] + seconds["checks_ms"];
                return FormattableString.Invariant($"STARTUP-SPLIT {mode} process-start {seconds["process_start_ms"]:F1} s, avalonia {seconds["avalonia_ms"]:F1} s, fixture {seconds["fixture_ms"]:F1} s, checks {seconds["checks_ms"]:F1} s; sum {sum:F1} of {wallSeconds:F1} s wall ({100 * sum / wallSeconds:F1} %)");
            }
            catch (Exception error) when (error is FormatException or KeyNotFoundException or IndexOutOfRangeException)
            {
                return $"STARTUP-SPLIT {mode} not-recorded: {parts}";
            }
        }

        /// <summary>The line <see cref="PrintScaleContext"/> prints; a field a platform cannot answer reads <c>not-recorded</c>, never a guess.</summary>
        public static string ScaleContextLine(string mode)
        {
            var probe = new Avalonia.Controls.Window { Width = 300, Height = 200 };
            try
            {
                probe.Show();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var primary = probe.Screens?.Primary;
                string area = primary is null ? "not-recorded" : FormattableString.Invariant($"{primary.WorkingArea.Width}x{primary.WorkingArea.Height}");
                string primaryScaling = primary is null ? "not-recorded" : primary.Scaling.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                return FormattableString.Invariant($"{ScaleContextTag} mode={mode} RenderScaling={probe.RenderScaling:R} PrimaryScaling={primaryScaling} WorkingArea={area} UseLayoutRounding={probe.UseLayoutRounding}");
            }
            finally
            {
                probe.Close();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
        }

        /// <summary>
        /// Ruling 184 (option A): <c>--scale-diagnostic</c> only reports the scale. It prints one SCALE_CONTEXT line, runs no check and
        /// returns 0; a failure to read the scale is one <c>FAIL SCALE_DIAGNOSTIC</c> line and 1. A tool for the Windows runner:
        /// no Spawn list or ring runs it.
        /// </summary>
        public static int ScaleDiagnostic(Func<string, string> lineFor, TextWriter output)
        {
            try
            {
                output.WriteLine(lineFor("scale-diagnostic"));
                return 0;
            }
            catch (Exception error)
            {
                output.WriteLine("FAIL SCALE_DIAGNOSTIC " + error.Message.ReplaceLineEndings(" "));
                return 1;
            }
        }

        /// <summary>The line's first word, which the receipts and the Spawn control grep for.</summary>
        public const string ScaleContextTag = "SCALE_CONTEXT";

        /// <summary>Spawned modes that open Avalonia windows, so each must print the scale line (controller-shell and shell-model open none).</summary>
        private static readonly string[] ScaleModes =
            ["--section-editor", "--properties-view", "--shell-window", "--plan-canvas", "--views", "--analysis", "--properties-cells", "--status-strip", "--ui-w7-shell", "--ui-w7-cad", "--ui-w7-analysis", "--uia-probe", "--export-cad", "--solver-setup", "--wave10-ui", "--wave11-ai", "--notebook", "--optimize", "--studio-viewport", "--wave5-ux", "--wave6-ux", "--wave6-long"];

        /// <summary>
        /// Pure verdict: over the limit is Fail at a recorded load below a ruled gate (or at it, when <paramref name="failsAtGate"/>),
        /// else Miss; at or under the limit, Pass.
        /// </summary>
        public static FrameVerdict FrameBudgetVerdict(double valueMs, double limitMs, double? load, double? gate, bool failsAtGate = true) =>
            valueMs <= limitMs ? FrameVerdict.Pass
            : load is { } l && gate is { } g && (l < g || (failsAtGate && l == g)) ? FrameVerdict.Fail : FrameVerdict.Miss;

        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "getloadavg")]
        private static extern int GetLoadAverage(double[] values, int count);

        [System.Runtime.InteropServices.DllImport("kernel32")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);

        /// <summary>The 1-minute load average; null where libc has no getloadavg (Windows), never a guess.</summary>
        private static double? LoadAverage1()
        {
            try
            {
                var values = new double[1];
                return GetLoadAverage(values, 1) == 1 ? values[0] : null;
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return null; }
        }

        /// <summary>The larger of two load readings (before and after the timed frames), so a load spike inside the check counts.</summary>
        public static double? LoadDuring(double? before, double? after) =>
            before is { } b && after is { } a ? Math.Max(a, b) : null;

        /// <summary>
        /// Pure: the CPUs other processes kept busy over <paramref name="wall"/>, the system's busy time less this process's own
        /// CPU (so a frame that spins is never read as load). Never below 0, since the two clocks tick at different grains.
        /// </summary>
        public static double? OtherBusyCpus(TimeSpan systemBusy, TimeSpan ownCpu, TimeSpan wall) =>
            wall > TimeSpan.Zero ? Math.Max(0, (systemBusy - ownCpu) / wall) : null;

        /// <summary>A load reading opened at a check's start and closed by <see cref="LoadSince"/> at its end.</summary>
        public readonly record struct LoadMark(double? LoadAverage, long Started, TimeSpan? SystemBusy, TimeSpan OwnCpu);

        // Busy = kernel + user - idle (kernel time includes idle); FILETIME and TimeSpan ticks are both 100 ns.
        private static TimeSpan? SystemBusyTime() =>
            GetSystemTimes(out long idle, out long kernel, out long user) ? TimeSpan.FromTicks(kernel + user - idle) : null;

        private static TimeSpan OwnCpuTime()
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return self.TotalProcessorTime;
        }

        /// <summary>Opens a load reading: the 1-minute load average, or on Windows the system's busy time and this process's CPU.</summary>
        public static LoadMark MarkLoad() => OperatingSystem.IsWindows()
            ? new LoadMark(null, System.Diagnostics.Stopwatch.GetTimestamp(), SystemBusyTime(), OwnCpuTime())
            : new LoadMark(LoadAverage1(), System.Diagnostics.Stopwatch.GetTimestamp(), null, TimeSpan.Zero);

        /// <summary>The load across the check: <see cref="OtherBusyCpus"/> on Windows, else the larger load average; null when unread.</summary>
        public static double? LoadSince(LoadMark mark)
        {
            if (!OperatingSystem.IsWindows()) return LoadDuring(mark.LoadAverage, LoadAverage1());
            TimeSpan wall = System.Diagnostics.Stopwatch.GetElapsedTime(mark.Started);
            return mark.SystemBusy is { } before && SystemBusyTime() is { } after
                ? OtherBusyCpus(after - before, OwnCpuTime() - mark.OwnCpu, wall)
                : null;
        }

        private static string LoadText(double? load) =>
            load is { } l ? l.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) : "not-recorded";

        /// <summary>A gate as a readiness line prints it: the value, or <c>not-ruled</c>.</summary>
        public static string GateText(double? gate) =>
            gate is { } g ? g.ToString(System.Globalization.CultureInfo.InvariantCulture) : "not-ruled";

        private sealed class ReadinessMissException(string line) : LoadMissException(line);

        /// <summary>
        /// Applies the Ruling 81 verdict to a measured value with the load read across the check since <paramref name="mark"/>,
        /// and prints the load on every verdict (READINESS-LOAD), so the gate's calibration is read from ordinary rings.
        /// </summary>
        public static void RequireFrameBudget(string name, double valueMs, double limitMs, LoadMark mark)
        {
            double? load = LoadSince(mark);
            Console.WriteLine(FormattableString.Invariant(
                $"READINESS-LOAD {name} load={LoadText(load)} gate={GateText(ReadinessGateHere)} source={(OperatingSystem.IsWindows() ? "other-busy-cpus" : "loadavg-1m")}"));
            LaptopChecks.Note(FormattableString.Invariant($"{name} {valueMs:F2} ms of {limitMs:F0} at load {LoadText(load)}"));
            RequireFrameBudget(name, valueMs, limitMs, load, ReadinessGateHere, ReadinessGateFailsAtValue);
        }

        /// <summary>The pure half of <see cref="RequireFrameBudget(string, double, double, LoadMark)"/>: a Miss ends the check without PASS or FAIL.</summary>
        public static void RequireFrameBudget(string name, double valueMs, double limitMs, double? load, double? gate, bool failsAtGate = true)
        {
            switch (FrameBudgetVerdict(valueMs, limitMs, load, gate, failsAtGate))
            {
                case FrameVerdict.Fail:
                    throw new BudgetException(FormattableString.Invariant($"{name} {valueMs:F2} ms is over {limitMs:F0} ms at load {LoadText(load)} (gate {GateText(gate)})"));
                case FrameVerdict.Miss:
                    throw new ReadinessMissException(FormattableString.Invariant(
                        $"READINESS-MISS {name} value_ms={valueMs:F2} target_ms={limitMs:F0} load={LoadText(load)} gate={GateText(gate)}"));
            }
        }

        /// <summary>
        /// The Check boundary for a Miss, exposed so the planted-input check can drive it: runs the assertion and returns the
        /// printed outcome line, "PASS name", "FAIL name ..." or the READINESS-MISS line. Never prints.
        /// </summary>
        public static string Outcome(string name, Action assertion)
        {
            try { assertion(); return "PASS " + name; }
            catch (ReadinessMissException miss) { return miss.Message; }
            catch (Exception failure) { return "FAIL " + name + " " + failure.Message; }
        }
        /// <summary>
        /// The saved 10-point New foil of the build before Ruling 64 (the Core tests' fixture, copied by the csproj). A check that
        /// needs a real interior control point or a rail index beyond 3 opens it; New foil now ships 4 control vertices per rail.
        /// </summary>
        public static byte[] TenPointFoil() =>
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "planform-verbs", "new-default-10.foil"));
        // The Core harness's subset selector (comma-separated check-name prefixes), so one check can run in a loop.
        // A prefix that selects no check fails the run, so a subset can never pass empty (HARNESS-SILENT-EXIT).
        private static readonly string[]? only = Environment.GetEnvironmentVariable("CFD_TEST_ONLY")?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        private static readonly HashSet<string> matched = [];
        // A suite split across processes (`--part=k/n`, an argument, never an environment variable an old shell could
        // leak): this process runs the checks whose registration index i has i % n == k - 1. Every part enumerates the
        // same registrations, so the parts together run each check exactly once; Spawn proves that from PARTITION lines.
        private static readonly (int Index, int Count)? part = ParsePart(Environment.GetCommandLineArgs());
        private static int registered, ran;
        private static PartDeal? deal;

        /// <summary>True in a whole suite or its part 1: a line printed outside Check (a SKIP) is printed once across the parts
        /// (track E8: eight --uia-probe parts printed the cold rows' SKIP eight times, and HarnessTests failed a name printed twice).</summary>
        public static bool FirstPartOrWhole => part is not { Index: > 1 };

        public static (int Index, int Count)? ParsePart(string[] args)
        {
            string? value = args.LastOrDefault(arg => arg.StartsWith("--part=", StringComparison.Ordinal))?["--part=".Length..];
            if (value is null) return null;
            string[] fields = value.Split('/');
            if (fields.Length == 2 && int.TryParse(fields[0], out int index) && int.TryParse(fields[1], out int count) &&
                index >= 1 && index <= count)
                return (index, count);
            throw new ArgumentException($"--part={value} is not k/n with 1 <= k <= n");
        }

        /// <summary>The folder the settle scan reads instead of the tests' own, for the check that plants an offender.</summary>
        public const string SettleRootArgument = "--settle-root=";

        private static bool settleGuarded;

        /// <summary>
        /// Ruling 389 D3: the settle scan runs once in every process that runs named checks, whatever suite, part or selector was
        /// named. It is no registered check: it moves no partition index and matches no selector. The process's own arguments are
        /// part of its name, because a full run reads one name printed twice as two checks (TEST-NAME-DUPLICATE).
        /// </summary>
        public static void SettleGuard()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (settleGuarded || args.Contains("--inflight-probe", StringComparer.Ordinal)) return;
            settleGuarded = true;
            string? planted = args.LastOrDefault(arg => arg.StartsWith(SettleRootArgument, StringComparison.Ordinal))?[SettleRootArgument.Length..];
            string mode = string.Concat(args.Skip(1).Where(arg => arg.StartsWith("--", StringComparison.Ordinal) && arg != "--harness" && !arg.StartsWith(SettleRootArgument, StringComparison.Ordinal)));
            string name = "SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion" + mode;
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            string outcome = Outcome(name, () => GroupDragTests.RequireNoSettleOnlySites(planted));
            if (outcome.StartsWith("FAIL", StringComparison.Ordinal)) failures++;
            Console.WriteLine(outcome);
            Console.WriteLine("COST " + name + " " + System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The exit code of a named-check suite process: nonzero when any check failed, a selector prefix matched none, or
        /// a part of a split suite ran no check. A part also prints <c>PARTITION k/n of N checks</c> for Spawn to compare.
        /// </summary>
        public static int ExitCode
        {
            get
            {
                SettleGuard();
                string[] unmatched = only is null ? [] : only.Length == 0 ? ["(empty selector)"] : only.Where(prefix => !matched.Contains(prefix)).ToArray();
                foreach (string prefix in unmatched) Console.WriteLine("FAIL SELECTOR " + prefix + " matched no check");
                ClearInFlight();   // a clean exit leaves no note, so only a killed child's note is ever read
                Console.WriteLine(SplitPartsLine());
                bool emptyPart = part is not null && only is null && ran == 0;
                if (part is { } p)
                {
                    Console.WriteLine($"PARTITION {p.Index}/{p.Count} of {registered} checks");
                    if (emptyPart) Console.WriteLine($"FAIL PARTITION {p.Index}/{p.Count} ran no check");
                }
                return failures == 0 && unmatched.Length == 0 && !emptyPart ? 0 : 1;
            }
        }

        /// <summary>Runs one named check, prints <c>PASS name</c> or <c>FAIL name …</c>, and continues either way.</summary>
        public static void Check(string name, Action assertion)
        {
            if (only is not null)
            {
                string? prefix = only.FirstOrDefault(candidate => name.StartsWith(candidate, StringComparison.Ordinal));
                if (prefix is null) return;
                matched.Add(prefix);
            }
            // After the selector, so a prefix counts as matched in every part and a subset run splits like a full one.
            registered++;
            if (part is { } p && (deal ??= new(Environment.GetCommandLineArgs().First(a => a.StartsWith("--", StringComparison.Ordinal) && a != "--harness"), p.Count)).Of(name) != p.Index) return;
            ran++;
            if (LaptopChecks.LeftToTheLaptop(name))
            {
                Console.WriteLine("SKIP " + name + " laptop-only");
                return;
            }
            Action body = assertion;
            if (LaptopChecks.MedianJudged(name)) assertion = () => LaptopChecks.MedianOfThree(name, body);
            if (firstCheck == 0) firstCheck = System.Diagnostics.Stopwatch.GetTimestamp();
            RecordInFlight(name);
            // Test-runner boundary: report unexpected exceptions as failures and continue. The STACK line keeps a one-off
            // flake debuggable from the log alone: a job queued by an earlier check surfaces inside this check's
            // RunJobs, and only the stack shows whose job it was (UI-LIFETIME, 2026-10-02).
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            try { assertion(); Console.WriteLine("PASS " + name); }
            catch (ReadinessMissException miss) { Console.WriteLine(miss.Message); }   // Ruling 81: no PASS, no FAIL
            catch (Exception failure)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " " + failure.GetType().Name + ": " + failure.Message);
                Console.WriteLine("STACK " + name + " " + failure.ToString().ReplaceLineEndings(" | "));
            }
            // Per-check wall time, for the Desktop CPU profile (B5); not read by check-test-costs.py.
            Console.WriteLine("COST " + name + " " + System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            lastCheckEnd = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        /// <summary>
        /// Runs every suite mode as a child process, at most 3/8 of the processors at a time, and returns the first nonzero
        /// child exit code in mode order, else 0. A mode may carry a part (`--shell-window --part=1/2`); the parts of one
        /// suite must be 1..n and report one check count, or the run fails. Each child's output is buffered and printed in
        /// mode order once it finishes, so the log reads as a sequential run would. The children share no files, ports or
        /// state: every scratch path is a GUID name under the temp directory (docs/reviews/test-ci-waste.md §10 and §12).
        /// </summary>
        public static int Spawn(params string[] modes) => SpawnWith(Console.Out, Console.Error, RunBuffered, modes);

        /// <summary>Spawn the parallel modes, then each <paramref name="tail"/> mode alone once all of them have exited.</summary>
        public static int SpawnThenTail(string[] modes, string[] tail) => SpawnWith(Console.Out, Console.Error, RunBuffered, modes, tail: tail);

        /// <summary>A stage name before it runs, with the time since the harness process started (Ruling 170: a killed log reads slow or hung).</summary>
        public static void Stage(string name, TextWriter output)
        {
            output.WriteLine("STAGE " + name + " elapsed_ms=" + HarnessElapsedMs());
            output.Flush();
        }

        // The harness process start, not the first call: a stage line reads against the wall the ring's kill timer measures.
        private static string HarnessElapsedMs()
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return Math.Max(0, (long)(DateTime.Now - self.StartTime).TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The child-slot count and where it came from. CFD_DESKTOP_SLOTS (1..modes, else ArgumentException, never clamped) beats
        /// CFD_DESKTOP_SLOTS_BASELINE (a host's limit.desktop_slots value; tools/run-tests.sh clears it; capped at the mode count),
        /// which beats the laptop-tuned ProcessorCount * 5 / 8.
        /// </summary>
        public static (int Slots, string Source) ResolveSlots(Func<string, string?> env, int cpus, int modeCount)
        {
            static bool Whole(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, "^[1-9][0-9]{0,5}$");
            string? set = env("CFD_DESKTOP_SLOTS");
            if (set != null)
            {
                if (!Whole(set) || int.Parse(set, System.Globalization.CultureInfo.InvariantCulture) > modeCount)
                    throw new ArgumentException($"CFD_DESKTOP_SLOTS='{set}' is refused: use a whole number from 1 to {modeCount}");
                return (int.Parse(set, System.Globalization.CultureInfo.InvariantCulture), "env");
            }
            string? fromBaseline = env("CFD_DESKTOP_SLOTS_BASELINE");
            if (fromBaseline != null)
            {
                if (!Whole(fromBaseline)) throw new ArgumentException($"limit.desktop_slots='{fromBaseline}' is refused: use a positive whole number");
                return (Math.Min(int.Parse(fromBaseline, System.Globalization.CultureInfo.InvariantCulture), modeCount), "baseline");
            }
            return (Math.Clamp(cpus * 5 / 8, 1, modeCount), "default");
        }

        /// <summary>Spawn with its output and child runner injected, so the start lines are checkable without launching a child.</summary>
        public static int SpawnWith(TextWriter output, TextWriter errors,
            Func<string, (List<(bool Error, string Text)> Lines, int ExitCode, double Seconds)> runBuffered, string[] modes,
            Func<string, string?>? env = null, int? cpus = null, string[]? tail = null)
        {
            int slotCount;
            var getEnv = env ?? Environment.GetEnvironmentVariable;
            string[] wrapper = (getEnv(SelfLaunch.WrapperVariable) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool wrapped = wrapper.Length > 0;
            int childLimit = ChildLimitSeconds(getEnv);
            try
            {
                (int count, string source) = ResolveSlots(getEnv, cpus ?? Environment.ProcessorCount, modes.Length);
                slotCount = count;
                output.WriteLine($"DESKTOP-SLOTS {count} (source: {source})");
                output.Flush();
            }
            catch (ArgumentException exception)
            {
                output.WriteLine("FAIL DESKTOP-SLOTS " + exception.Message);
                return 2;
            }
            // CR1: a wrapped run is a diagnostic. Each child's exit is read from the wrapper's output (ChildWrapper.Read); the log says so once.
            if (wrapped)
            {
                output.WriteLine("CHILD-WRAPPER active: " + Path.GetFileName(wrapper[0].Replace('\\', '/')) + " (suite children run under it; their exit is read from its Process Exit line)");
                output.Flush();
            }
            // A child uses about 1.4 cores. The proof budget now counts deterministic bit-work rather than wall time,
            // so thread contention cannot starve proofs into GEOMETRY-BUDGET failures. 1/2 (8 of 16) uses the available
            // headroom to parallelize child runs faster. B3: 5/8 (10 of 16). At quiet load, 3 runs each: 8 slots read Desktop
            // 46.0 / 46.4 / 43.7 s, 10 slots 40.5 / 40.4 / 40.3 s (the greedy fill of the measured child times predicts 40.5 and 34.5 s at 8 and 10).
            using var slots = new SemaphoreSlim(slotCount);
            var runs = new Task<(List<(bool Error, string Text)> Lines, int ExitCode, double Seconds)>[modes.Length];
            for (int index = 0; index < modes.Length; index++)
            {
                string mode = modes[index];
                slots.Wait(); // start strictly in mode order; the thread pool alone would not keep that order
                // Unbuffered: a child's own output is held until it exits, so a killed log would otherwise show only "STAGE spawn" (Ruling 170).
                output.WriteLine("SPAWN-START " + mode + " elapsed_ms=" + HarnessElapsedMs());
                output.Flush();
                runs[index] = Task.Run(() => { try { return runBuffered(mode); } finally { slots.Release(); } });
            }
            int exitCode = 0;
            var partCounts = new Dictionary<string, List<string>>();
            // The serial tail (Ruling 291): a tail mode starts only when the loop has read every parallel child's exit, and runs
            // alone, one at a time. Its output is reported like a parallel child's.
            string[] tailModes = tail ?? [];
            for (int index = 0; index < modes.Length + tailModes.Length; index++)
            {
                string current = index < modes.Length ? modes[index] : tailModes[index - modes.Length];
                if (index >= modes.Length)
                {
                    output.WriteLine("SPAWN-START " + current + " elapsed_ms=" + HarnessElapsedMs() + " (serial tail)");
                    output.Flush();
                }
                var (rawLines, childExit, seconds) = index < modes.Length ? runs[index].GetAwaiter().GetResult() : runBuffered(current);
                // CR1: only a child run under ProcDump (CFD_TEST_CHILD_WRAPPER) shares stdout with its UTF-16 text, whose NULs can start a harness line.
                var lines = wrapped ? rawLines.Select(line => (line.Error, Text: line.Text.Replace("\0", "", StringComparison.Ordinal))).ToList() : rawLines;
                foreach (var (error, text) in lines) (error ? errors : output).WriteLine(text);
                output.WriteLine($"SUITE {current} exit {childExit}");
                output.WriteLine(FormattableString.Invariant($"SUITE-TIME {current} {seconds:F1} s"));
                if (seconds >= childLimit * 0.75)
                    output.WriteLine(FormattableString.Invariant($"MARGIN {current} {seconds:F1} s is {100 * seconds / childLimit:F1} % of the {childLimit} s child limit"));
                string? splitParts = lines.LastOrDefault(line => !line.Error && line.Text.StartsWith("SPLIT-PARTS ", StringComparison.Ordinal)).Text;
                if (splitParts is not null) output.WriteLine(StartupSplitLine(current, splitParts, seconds));
                string[] spec = current.Split(' ');
                if (spec.Length > 1)
                {
                    string counts = string.Join(",", lines.Where(line => !line.Error && line.Text.StartsWith("PARTITION ", StringComparison.Ordinal))
                        .Select(line => line.Text.Split(" of ")[^1]));
                    partCounts.TryAdd(spec[0], []);
                    partCounts[spec[0]].Add(spec[1] + " " + counts);
                }
                if (ScaleModes.Contains(spec[0]) && !lines.Any(line => !line.Error && line.Text.StartsWith($"{ScaleContextTag} mode={spec[0][2..]} ", StringComparison.Ordinal)))
                {
                    output.WriteLine($"FAIL {ScaleContextTag} {current} printed no {ScaleContextTag} line before its first check");
                    if (exitCode == 0) exitCode = 1;
                }
                if (childExit == 0) continue;
                output.WriteLine(ExitLine(current, childExit, OperatingSystem.IsWindows()));
                if (exitCode == 0) exitCode = childExit;
            }
            // The parts run each check once only if the mode list holds parts 1..n of one n, and each part enumerated the
            // same registrations (one PARTITION line each, one count). Otherwise a check could drop out silently.
            foreach (var (mode, reports) in partCounts)
            {
                var parts = reports.Select(report => report.Split(' ', 2)).ToArray();
                int count = parts.Length;
                bool complete = parts.Select(fields => fields[0]).Order(StringComparer.Ordinal)
                    .SequenceEqual(Enumerable.Range(1, count).Select(k => $"--part={k}/{count}").Order(StringComparer.Ordinal));
                var counts = parts.Select(fields => fields[1]).ToArray();
                if (complete && counts.All(value => value.Length > 0 && !value.Contains(',')) && counts.Distinct().Count() == 1) continue;
                output.WriteLine($"FAIL PARTITION {mode} parts are incomplete or enumerated different checks: [{string.Join(" | ", reports)}]");
                if (exitCode == 0) exitCode = 1;
            }
            return exitCode;
        }

        internal static (List<(bool Error, string Text)> Lines, int ExitCode, double Seconds) RunBuffered(string mode) =>
            RunBufferedWithin(mode, ChildLimitSeconds(Environment.GetEnvironmentVariable));

        /// <summary>The child limit in seconds: CFD_TEST_CHILD_TIMEOUT_SECONDS when a positive whole number, else 120. One reader for the kill and the MARGIN line.</summary>
        public static int ChildLimitSeconds(Func<string, string?> env) =>
            int.TryParse(env("CFD_TEST_CHILD_TIMEOUT_SECONDS"), out int seconds) && seconds > 0 ? seconds : 120;

        /// <summary>The environment variable that carries a child's in-flight sidecar path (PVH, WAIT-UNBOUNDED-A).</summary>
        private const string InFlightVariable = "CFD_TEST_INFLIGHT_FILE";
        private static readonly string? inFlightPath = Environment.GetEnvironmentVariable(InFlightVariable);

        // Child side: the name of the check about to run, where the parent can read it if this process is killed. One small
        // overwrite per check (measured under 0.1 ms, against checks of 1-1000 ms); no output line, so the log does not grow.
        private static void RecordInFlight(string name)
        {
            if (inFlightPath is null) return;
            try { File.WriteAllText(inFlightPath, name); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // a lost note reads (unknown), never fails a check
        }

        private static void ClearInFlight()
        {
            if (inFlightPath is null) return;
            try { File.Delete(inFlightPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }

        /// <summary>The TIMEOUT line for a killed child, ending with the check its sidecar names, or <c>(unknown)</c> without one.</summary>
        public static string TimeoutLine(string mode, int limit, string sidecar)
        {
            string name = "";
            try { name = File.ReadAllText(sidecar).Trim(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return $"FAIL TIMEOUT {mode} after {limit} s (CFD_TEST_CHILD_TIMEOUT_SECONDS); its process tree was killed; in-flight check: {(name.Length == 0 ? "(unknown)" : name)}";
        }

        /// <summary>The FAIL line for a child that ended with a non-zero exit.</summary>
        /// <remarks>
        /// A native termination is named as one: on Windows any negative exit (an NTSTATUS, 0xC0000000 and up, e.g.
        /// -1073740940 = 0xC0000374 heap corruption), on POSIX 129 to 255 (128 plus the signal). 124 and 125 keep their meaning.
        /// </remarks>
        public static string ExitLine(string mode, int exit, bool windows)
        {
            string plain = $"FAIL {mode} exited {exit}";
            const string tail = ": native crash, not a check verdict";
            if (windows && exit < 0) return plain + $" (0x{unchecked((uint)exit):X8})" + tail;
            if (!windows && exit is >= 129 and <= 255) return plain + $" (signal {exit - 128})" + tail;
            return plain;
        }

        /// <summary>Reads one redirected stream to end of file on its own thread, appending each line; <paramref name="onEof"/> marks the moment.</summary>
        private static Thread Pump(StreamReader reader, bool error, List<(bool Error, string Text)> lines, Action onEof)
        {
            var pump = new Thread(() =>
            {
                try { while (reader.ReadLine() is { } line) lock (lines) lines.Add((error, line)); }
                catch (Exception failure) when (failure is IOException or ObjectDisposedException) { }   // the handle was closed under a blocked read: that is the end
                onEof();
            }) { IsBackground = true };
            pump.Start();
            return pump;
        }

        /// <summary>True when every thread ended within <paramref name="limit"/> in all.</summary>
        private static bool JoinAll(Thread[] threads, TimeSpan limit)
        {
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (var thread in threads)
            {
                var remaining = limit - System.Diagnostics.Stopwatch.GetElapsedTime(began);
                if (!thread.Join(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero)) return false;
            }
            return true;
        }

        /// <summary>Runs one mode as a child, killing its process tree after <paramref name="limit"/> seconds; after the child ends its
        /// output must reach end of file within <paramref name="drainSeconds"/>, or the DRAIN line names what still holds the pipe.</summary>
        /// <param name="only">The child's CFD_TEST_ONLY; null leaves this process's own, empty clears it.</param>
        public static (List<(bool Error, string Text)> Lines, int ExitCode, double Seconds) RunBufferedWithin(string mode, int limit, int drainSeconds = 10, string? only = null)
        {
            string[] spec = mode.Split(' ');
            var info = SelfLaunch.StartInfo(spec[0]);
            string sidecar = TestTemp.Combine("cfdwb-inflight-" + Guid.NewGuid().ToString("N") + ".txt");
            info.Environment[InFlightVariable] = sidecar;
            if (spec[0] == "--inflight-probe") info.Environment.Remove("CFD_TEST_ONLY");   // the probe check must run under a one-check inner-loop selector
            if (only is not null) info.Environment["CFD_TEST_ONLY"] = only.Length == 0 ? null : only;
            foreach (string argument in spec[1..]) info.ArgumentList.Add(argument);
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            var lines = new List<(bool Error, string Text)>();
            using var child = new System.Diagnostics.Process { StartInfo = info };
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            DateTime startedUtc = DateTime.UtcNow;   // the floor for the child's lineage: a descendant was created after this
            child.Start();
            // The harness pumps both pipes on its own threads: it then holds the read ends (the DRAIN scan needs their identity), and
            // end of file is read straight from the kernel, with no thread-pool hop between the write end closing and the parent seeing it.
            var pipes = new[] { PipeHolders.Of("stdout", child.StandardOutput), PipeHolders.Of("stderr", child.StandardError) };
            long[] eofAt = new long[2];
            var pumps = new[] { Pump(child.StandardOutput, false, lines, () => eofAt[0] = System.Diagnostics.Stopwatch.GetTimestamp()),
                                Pump(child.StandardError, true, lines, () => eofAt[1] = System.Diagnostics.Stopwatch.GetTimestamp()) };
            // A hung native-window check must not hang the join (test-cost F-2): past the limit the child's whole process
            // tree is killed and the log names the mode. 120 s is about 2.4x the slowest child under load 24 (49.5 s).
            bool timedOut = !child.WaitForExit(TimeSpan.FromSeconds(limit));
            long ended = System.Diagnostics.Stopwatch.GetTimestamp();
            if (timedOut)
            {
                // CLEANUP-BLOCKS-CEILING: a failed kill (the child ended first, or the OS refused) must not throw past the ceiling.
                try { child.Kill(entireProcessTree: true); }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            }
            // After the child ends both pipes must reach end of file: a process that inherited or duplicated a write end can hold one
            // open, so the wait is bounded, and on the failure path what holds it is named while it still holds it.
            bool drained = JoinAll(pumps, TimeSpan.FromSeconds(drainSeconds));
            if (timedOut) lines.Add((false, TimeoutLine(mode, limit, sidecar)));
            try { File.Delete(sidecar); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            if (!drained)
            {
                // DRAIN-ON-ARM64-LAPTOP: name what holds the pipe while it is still held (measured, not reasoned), then keep waiting
                // a bounded while so the log also says whether end of file ever arrived and how long after the child ended.
                string exited;
                try { exited = $"exit {child.ExitCode} at {child.ExitTime.ToUniversalTime():HH:mm:ss.fff}Z"; }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { exited = "exit not recorded"; }
                string holders;
                try { holders = PipeHolders.Describe(child.Id, startedUtc, pipes); }
                catch (Exception error) { holders = $"holder scan failed: {error.GetType().Name}: {error.Message}"; }   // the scan is evidence, never a second failure
                lines.Add((false, $"FAIL DRAIN {mode}: its output did not reach end of file within {drainSeconds} s of the child ending ({exited}); {holders}"));
                JoinAll(pumps, TimeSpan.FromSeconds(20));
                lines.Add((false, $"DRAIN-EOF {mode}: " + string.Join("; ", pipes.Select((pipe, i) => eofAt[i] != 0
                    ? FormattableString.Invariant($"{pipe.Stream} end of file arrived {System.Diagnostics.Stopwatch.GetElapsedTime(ended, eofAt[i]).TotalSeconds:F1} s after the child ended")
                    : FormattableString.Invariant($"{pipe.Stream} still open {System.Diagnostics.Stopwatch.GetElapsedTime(ended).TotalSeconds:F0} s after the child ended")))));
            }
            int exitCode = timedOut ? 124 : !drained ? 125 : child.ExitCode;
            // CR1: ProcDump -x exits 0 whatever the child's code; the child's own code is on its Process Exit line, and a missing line fails the child.
            if (!timedOut && drained && SelfLaunch.Wrapper(spec[0]).Length > 0)
            {
                string[] snapshot;
                lock (lines) snapshot = lines.Select(line => line.Text).ToArray();
                (exitCode, string? failure) = ChildWrapper.Read(mode, snapshot, exitCode);
                if (failure is not null) lines.Add((false, failure));
            }
            return (lines, exitCode, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
    }
}
