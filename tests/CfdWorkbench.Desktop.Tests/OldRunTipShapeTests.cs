using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Results;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-366: opening Run or Results must not measure older 3D run tips synchronously on the UI thread.
/// Registered in <c>--wave10-ui</c>; select with <c>CFD_TEST_ONLY=OldRunTipShape_</c>.
/// </summary>
public static class OldRunTipShapeTests
{
    private const double WindowTurnLimitMs = 50.0;
    private const int OldRunCount = 7;

    public static void Run()
    {
        DesktopChecks.Check("OldRunTipShape_OpeningRunAndResults_WithSevenOld3dRuns_MeasuresNothingOnUiThread", CheckOpeningWithSevenOldRuns);
        DesktopChecks.Check("OldRunTipShape_MeasuredOncePerMesh_SharedAcrossRunAndResults", CheckMeasuredOncePerMesh);
        DesktopChecks.Check("OldRunTipShape_StaleResultsDropped_AnotherProject_DeletedRun_ClosedArea_TwoOpenings", CheckStaleness);
        DesktopChecks.Check("OldRunTipShape_OneBrokenRun_ShowsAtThatRun_AndStopsNoOther", CheckOneBrokenRun);
    }

    private static void CheckOpeningWithSevenOldRuns()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        int uiThreadComputes = 0;
        int offUiComputes = 0;
        Action<CfdRunShapeKey>? previousObserver = CfdRunShape.OnComputeStarted;
        CfdRunShape.OnComputeStarted = _ =>
        {
            if (Dispatcher.UIThread.CheckAccess())
                Interlocked.Increment(ref uiThreadComputes);
            else
                Interlocked.Increment(ref offUiComputes);
        };
        try
        {
            window.Show();
            Settle(window);

            // Warm Avalonia XAML templates and JIT for empty Run/Results once before timing 7 old 3D runs.
            controller.EnterRun();
            Dispatcher.UIThread.RunJobs();
            controller.EnterResults();
            Dispatcher.UIThread.RunJobs();
            controller.EnterCad();
            Dispatcher.UIThread.RunJobs();

            SeedSevenRealOld3dRuns(controller);
            Settle(window);

            // 1. Cold opening of Run with 7 real old 3D runs (real CfdRunShape.MeasureAndCache, no stub).
            CfdRunShape.ForgetComputed();
            var runView = host.ModelView.RunView;
            var swRun = Stopwatch.StartNew();
            controller.EnterRun();
            double runEnterMs = swRun.Elapsed.TotalMilliseconds;
            // Assert immediately after EnterRun (before RunJobs can drain a fast background completion).
            Require(Volatile.Read(ref uiThreadComputes) == 0, $"Opening Run measured {uiThreadComputes} tip(s) on the UI thread.");
            Require(Need<ListBox>(runView, "RunQueueList").ItemCount == OldRunCount, "Run queue must show all 7 runs immediately.");
            Require(Need<TextBlock>(runView, "ShapeLineText") is { IsVisible: true, Text: WingShapeCopy.Measuring },
                $"Run must show measuring text at once, got '{Text(runView, "ShapeLineText")}'.");
            Require(Text(runView, "ConvergedLabelText").StartsWith(WingShapeCopy.ConvergedDeviationUnknown, StringComparison.Ordinal),
                $"Run must show honest converged text while measuring, got '{Text(runView, "ConvergedLabelText")}'.");
            Dispatcher.UIThread.RunJobs();
            swRun.Stop();
            double runOpenMs = swRun.Elapsed.TotalMilliseconds;

            // Wait for the selected run (prioritized first) to receive its real computed tip word.
            PumpUntil(() => !Need<TextBlock>(runView, "ShapeLineText").IsVisible || Text(runView, "ShapeLineText") != WingShapeCopy.Measuring,
                TimeSpan.FromSeconds(45), "selected old run tip word did not arrive in Run");
            Require(!Need<TextBlock>(runView, "ShapeLineText").IsVisible,
                $"Example wing lies on its drawing so ShapeLineText should hide after measurement, got '{Text(runView, "ShapeLineText")}'.");
            Require(Text(runView, "ConvergedLabelText").StartsWith("Converged: residuals", StringComparison.Ordinal),
                $"Converged label did not update after measurement: '{Text(runView, "ConvergedLabelText")}'.");

            // Leave Run (cancels remaining background runs), wait for cancellation to unwind, and reset cache for cold Results opening.
            var remainingRunTask = runView.TipShapeWork;
            controller.EnterCad();
            Dispatcher.UIThread.RunJobs();
            PumpUntil(() => remainingRunTask.IsCompleted, TimeSpan.FromSeconds(15), "remaining Run tip work did not stop on leave");
            CfdRunShape.ForgetComputed();

            // 2. Cold opening of Results with the same 7 real old 3D runs (real CfdRunShape.MeasureAndCache, no stub).
            var resultsView = host.ModelView.ResultsView;
            var swResults = Stopwatch.StartNew();
            controller.EnterResults();
            double resultsEnterMs = swResults.Elapsed.TotalMilliseconds;
            // Assert immediately after EnterResults (before RunJobs can drain a fast background completion).
            Require(Volatile.Read(ref uiThreadComputes) == 0, $"Opening Results measured {uiThreadComputes} tip(s) on the UI thread.");
            Require(Need<ComboBox>(resultsView, "SamplePicker").ItemCount == OldRunCount, "Results picker must show all 7 samples immediately.");
            Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                $"Results provenance must show measuring text at once, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");
            Dispatcher.UIThread.RunJobs();
            swResults.Stop();
            double resultsOpenMs = swResults.Elapsed.TotalMilliseconds;

            PumpUntil(() => !Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                TimeSpan.FromSeconds(45), "selected old run tip word did not arrive in Results");
            string resultsArrived = Text(resultsView, "ProvEvidenceLabelText");
            Require(resultsArrived.Contains("Converged: residuals", StringComparison.Ordinal),
                $"Results provenance did not update after measurement: '{resultsArrived}'.");

            var remainingResultsTask = resultsView.TipShapeWork;
            controller.EnterCad();
            Dispatcher.UIThread.RunJobs();
            PumpUntil(() => remainingResultsTask.IsCompleted, TimeSpan.FromSeconds(15), "remaining Results tip work did not stop on leave");

            Require(Volatile.Read(ref uiThreadComputes) == 0, $"UI-thread computes must remain 0, got {uiThreadComputes}.");
            Require(Volatile.Read(ref offUiComputes) >= 2, $"Expected real off-UI computations for Run and Results, got {offUiComputes}.");

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"FR366-MEASURE what=7 old 3D wing runs (ShapeDeviation=null, 7 distinct real rev-5 mesh hashes, cold CfdRunShape cache, warm view templates) how=Stopwatch on UI thread around controller.EnterRun/EnterResults + Dispatcher.UIThread.RunJobs() + CfdRunShape.OnComputeStarted UI-thread counter RunEnterMs={runEnterMs:0.0} RunOpenMs={runOpenMs:0.0} ResultsEnterMs={resultsEnterMs:0.0} ResultsOpenMs={resultsOpenMs:0.0} UiThreadComputes={uiThreadComputes} OffUiComputes={offUiComputes} TargetMs={WindowTurnLimitMs:0.0}"));
        }
        finally
        {
            CfdRunShape.OnComputeStarted = previousObserver;
            window.Close();
            CfdRunShape.ForgetComputed();
        }
    }

    private static void CheckMeasuredOncePerMesh()
    {
        CfdRunShape.ForgetComputed();
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        using var gate = new ManualResetEventSlim(false);
        var counts = new ConcurrentDictionary<CfdRunShapeKey, int>();
        int uiThreadCalls = 0;

        CfdShapeDeviation? StubMeasure(CfdRunRecord run, byte[] source, CancellationToken ct)
        {
            if (Dispatcher.UIThread.CheckAccess()) Interlocked.Increment(ref uiThreadCalls);
            counts.AddOrUpdate(CfdRunShape.KeyOf(run)!.Value, 1, (_, n) => n + 1);
            gate.Wait(ct);
            return FakeSquaredTip(4.6e-3);
        }

        try
        {
            window.Show();
            Settle(window);

            Pump(controller.OpenExampleAsync());
            var snap = controller.ActiveSession.Snapshot();
            string meshA = Hex64('a');
            string meshB = Hex64('b');
            var runA1 = BuildSyntheticOld3dRun(snap, meshA, alphaDeg: 2.0, speedMs: 7.0);
            var runA2 = BuildSyntheticOld3dRun(snap, meshA, alphaDeg: 4.0, speedMs: 7.0);
            var runB = BuildSyntheticOld3dRun(snap, meshB, alphaDeg: 3.0, speedMs: 11.0);
            controller.RecordCfdRun(runA1);
            controller.RecordCfdRun(runA2);
            controller.RecordCfdRun(runB);

            var runView = host.ModelView.RunView;
            var resultsView = host.ModelView.ResultsView;
            runView.WorkTipShape = StubMeasure;
            resultsView.WorkTipShape = StubMeasure;

            controller.EnterRun();
            Dispatcher.UIThread.RunJobs();
            Require(runView.IsMeasuringTipShapes, "Run should measure pending meshes off-UI.");
            Require(Text(runView, "ShapeLineText") == WingShapeCopy.Measuring, "Run should show measuring copy before release.");

            // Duplicate RefreshFromController for the same question must not duplicate measurements.
            runView.RefreshFromController();
            Dispatcher.UIThread.RunJobs();

            gate.Set();
            PumpUntil(() => !runView.IsMeasuringTipShapes, TimeSpan.FromSeconds(10), "Run tip measurement did not finish");

            Require(uiThreadCalls == 0, $"Expected 0 UI-thread measurements, got {uiThreadCalls}.");
            Require(counts.Count == 2 && counts.Values.All(c => c == 1),
                $"Expected each of the 2 meshes measured once, got {string.Join(", ", counts.Select(kv => $"{kv.Key.MeshHash[..6]}={kv.Value}"))}.");

            foreach (var run in new[] { runA1, runA2, runB })
            {
                runView.SelectRun(run.RunId);
                Dispatcher.UIThread.RunJobs();
                Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 4.6 mm from the design (computed after the run).",
                    $"Run {run.RunId} missing arrived tip word: '{Text(runView, "ShapeLineText")}'.");
            }

            // Opening Results on the same project must reuse CfdRunShape's cache and perform 0 additional measurements.
            controller.EnterResults();
            Dispatcher.UIThread.RunJobs();
            Require(!resultsView.IsMeasuringTipShapes, "Results should not re-measure meshes already cached by CfdRunShape.");
            Require(counts.Values.Sum() == 2, $"Results triggered extra measurements: total={counts.Values.Sum()}.");
            Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal),
                $"Results should immediately show cached tip verdict, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");
        }
        finally
        {
            gate.Set();
            window.Close();
            CfdRunShape.ForgetComputed();
        }
    }

    private static void CheckStaleness()
    {
        CheckStalenessForArea(isResults: false);
        CheckStalenessForArea(isResults: true);
    }

    private static void CheckStalenessForArea(bool isResults)
    {
        // (a) Another project: slow result from project A arriving after switching to project B is dropped.
        {
            CfdRunShape.ForgetComputed();
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            using var projectAGate = new ManualResetEventSlim(false);
            using var projectAEntered = new ManualResetEventSlim(false);
            try
            {
                window.Show();
                Settle(window);

                Pump(controller.OpenExampleAsync());
                var snapA = controller.ActiveSession.Snapshot();
                string meshA = Hex64('1');
                var runA = BuildSyntheticOld3dRun(snapA, meshA, alphaDeg: 3.0, speedMs: 7.0);
                controller.RecordCfdRun(runA);

                var runView = host.ModelView.RunView;
                var resultsView = host.ModelView.ResultsView;

                CfdShapeDeviation? Stub(CfdRunRecord run, byte[] source, CancellationToken ct)
                {
                    if (run.MeshHash == meshA)
                    {
                        projectAEntered.Set();
                        projectAGate.Wait(TimeSpan.FromSeconds(10)); // ignores cancellation on purpose
                        return FakeSquaredTip(9.9e-3);
                    }
                    return FakeSquaredTip(4.2e-3);
                }
                runView.WorkTipShape = Stub;
                resultsView.WorkTipShape = Stub;

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                Require(projectAEntered.Wait(TimeSpan.FromSeconds(5)), "Project A measurement never started.");
                var olderTask = isResults ? resultsView.TipShapeWork : runView.TipShapeWork;

                // Switch to Project B (a brand-new AuthoringSession with its own old 3D run) and open the area.
                Pump(controller.OpenExampleAsync());
                var snapB = controller.ActiveSession.Snapshot();
                string meshB = Hex64('2');
                var runB = BuildSyntheticOld3dRun(snapB, meshB, alphaDeg: 3.0, speedMs: 9.0);
                controller.RecordCfdRun(runB);
                Require(!(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    "Opening another project must cancel the prior project's tip measurement.");

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                PumpUntil(() => !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    TimeSpan.FromSeconds(10), "Project B measurement did not finish");

                // Now let Project A's stale worker finish late.
                projectAGate.Set();
                PumpUntil(() => olderTask.IsCompleted, TimeSpan.FromSeconds(10), "Project A old task did not complete");

                if (isResults)
                {
                    string ev = Text(resultsView, "ProvEvidenceLabelText");
                    Require(ev.Contains(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal), $"Project B Results evidence wrong: '{ev}'.");
                }
                else
                {
                    Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 4.2 mm from the design (computed after the run).",
                        $"Project B Run shape polluted by stale Project A result: '{Text(runView, "ShapeLineText")}'.");
                }
                // Confirm runA's stale result was NOT cached in CfdRunShape.
                var probeRunA = runA with { Inputs = runA.Inputs with { AcceptedId = snapB.AcceptedId, SurfaceHash = snapB.SurfaceHash } };
                Require(CfdRunShape.KnownOf(probeRunA, controller.ActiveSession).State == CfdRunShapeState.Pending,
                    "Cancelled stale Project A measurement must not be remembered in CfdRunShape.");
            }
            finally
            {
                projectAGate.Set();
                window.Close();
                CfdRunShape.ForgetComputed();
            }
        }

        // (b) Deleted run: a run disappears from the ledger while measuring -> its late result is dropped.
        {
            CfdRunShape.ForgetComputed();
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            using var deletedGate = new ManualResetEventSlim(false);
            using var deletedEntered = new ManualResetEventSlim(false);
            try
            {
                window.Show();
                Settle(window);

                Pump(controller.OpenExampleAsync());
                var snap = controller.ActiveSession.Snapshot();
                string meshKeep = Hex64('3');
                string meshDeleted = Hex64('4');
                var runKeep = BuildSyntheticOld3dRun(snap, meshKeep, alphaDeg: 2.0, speedMs: 7.0);
                var runDeleted = BuildSyntheticOld3dRun(snap, meshDeleted, alphaDeg: 4.0, speedMs: 11.0);
                controller.RecordCfdRun(runKeep);
                controller.RecordCfdRun(runDeleted);

                var runView = host.ModelView.RunView;
                var resultsView = host.ModelView.ResultsView;

                CfdShapeDeviation? Stub(CfdRunRecord run, byte[] source, CancellationToken ct)
                {
                    if (run.MeshHash == meshDeleted)
                    {
                        deletedEntered.Set();
                        deletedGate.Wait(TimeSpan.FromSeconds(10));
                        return FakeSquaredTip(8.8e-3);
                    }
                    return FakeSquaredTip(3.5e-3);
                }
                runView.WorkTipShape = Stub;
                resultsView.WorkTipShape = Stub;

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                Require(deletedEntered.Wait(TimeSpan.FromSeconds(5)), "Deleted run measurement never started.");
                var olderTask = isResults ? resultsView.TipShapeWork : runView.TipShapeWork;

                // Bind a controller whose ledger no longer contains runDeleted (only runKeep).
                using var controllerWithoutDeleted = new WorkbenchController();
                Pump(controllerWithoutDeleted.OpenExampleAsync());
                var snapKeep = controllerWithoutDeleted.ActiveSession.Snapshot();
                controllerWithoutDeleted.RecordCfdRun(BuildSyntheticOld3dRun(snapKeep, meshKeep, alphaDeg: 2.0, speedMs: 7.0));
                if (isResults) resultsView.Bind(controllerWithoutDeleted); else runView.Bind(controllerWithoutDeleted, isSolverReady: false);
                PumpUntil(() => !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    TimeSpan.FromSeconds(10), "Remaining run did not finish measuring");

                // Release late result for the deleted run.
                deletedGate.Set();
                PumpUntil(() => olderTask.IsCompleted, TimeSpan.FromSeconds(10), "Deleted run old task did not complete");

                if (isResults)
                {
                    Require(Need<ComboBox>(resultsView, "SamplePicker").ItemCount == 1, "Deleted run must not reappear in Results.");
                }
                else
                {
                    Require(Need<ListBox>(runView, "RunQueueList").ItemCount == 1, "Deleted run must not reappear in Run.");
                    Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 3.5 mm from the design (computed after the run).",
                        $"Kept run text polluted by deleted run: '{Text(runView, "ShapeLineText")}'.");
                }
                var probeDeleted = runDeleted with { Inputs = runDeleted.Inputs with { AcceptedId = snapKeep.AcceptedId, SurfaceHash = snapKeep.SurfaceHash } };
                Require(CfdRunShape.KnownOf(probeDeleted, controllerWithoutDeleted.ActiveSession).State == CfdRunShapeState.Pending,
                    "Deleted run's stale result must not be remembered in CfdRunShape.");
            }
            finally
            {
                deletedGate.Set();
                window.Close();
                CfdRunShape.ForgetComputed();
            }
        }

        // (c) Closed area (leaving to CAD): cancels work and drops late result.
        {
            CfdRunShape.ForgetComputed();
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            using var closeGate = new ManualResetEventSlim(false);
            using var closeEntered = new ManualResetEventSlim(false);
            try
            {
                window.Show();
                Settle(window);

                Pump(controller.OpenExampleAsync());
                var snap = controller.ActiveSession.Snapshot();
                var run1 = BuildSyntheticOld3dRun(snap, Hex64('5'), alphaDeg: 3.0, speedMs: 7.0);
                controller.RecordCfdRun(run1);

                var runView = host.ModelView.RunView;
                var resultsView = host.ModelView.ResultsView;

                CfdShapeDeviation? Stub(CfdRunRecord run, byte[] source, CancellationToken ct)
                {
                    closeEntered.Set();
                    closeGate.Wait(TimeSpan.FromSeconds(10));
                    return FakeSquaredTip(7.7e-3);
                }
                runView.WorkTipShape = Stub;
                resultsView.WorkTipShape = Stub;

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                Require(closeEntered.Wait(TimeSpan.FromSeconds(5)), "Closed-area measurement never started.");
                var olderTask = isResults ? resultsView.TipShapeWork : runView.TipShapeWork;

                controller.EnterCad();
                Dispatcher.UIThread.RunJobs();
                Require(!(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    "Leaving area must cancel active tip measurement.");

                closeGate.Set();
                PumpUntil(() => olderTask.IsCompleted, TimeSpan.FromSeconds(10), "Closed-area old task did not complete");

                Require(CfdRunShape.KnownOf(run1, controller.ActiveSession).State == CfdRunShapeState.Pending,
                    "Late result after closing area must be dropped and not cached.");
            }
            finally
            {
                closeGate.Set();
                window.Close();
                CfdRunShape.ForgetComputed();
            }
        }

        // (d) Two openings in a row (open -> close -> reopen): late result from opening #1 is dropped; opening #2 wins.
        {
            CfdRunShape.ForgetComputed();
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            using var firstGate = new ManualResetEventSlim(false);
            using var firstEntered = new ManualResetEventSlim(false);
            int calls = 0;
            try
            {
                window.Show();
                Settle(window);

                Pump(controller.OpenExampleAsync());
                var snap = controller.ActiveSession.Snapshot();
                controller.RecordCfdRun(BuildSyntheticOld3dRun(snap, Hex64('6'), alphaDeg: 3.0, speedMs: 7.0));

                var runView = host.ModelView.RunView;
                var resultsView = host.ModelView.ResultsView;

                CfdShapeDeviation? Stub(CfdRunRecord run, byte[] source, CancellationToken ct)
                {
                    int n = Interlocked.Increment(ref calls);
                    if (n == 1)
                    {
                        firstEntered.Set();
                        firstGate.Wait(TimeSpan.FromSeconds(10)); // ignores cancellation; returns stale 9.9 mm
                        return FakeSquaredTip(9.9e-3);
                    }
                    return FakeSquaredTip(4.4e-3);
                }
                runView.WorkTipShape = Stub;
                resultsView.WorkTipShape = Stub;

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                Require(firstEntered.Wait(TimeSpan.FromSeconds(5)), "First opening never started.");
                var firstTask = isResults ? resultsView.TipShapeWork : runView.TipShapeWork;

                // Close and reopen immediately -> second opening runs and finishes first with 4.4 mm.
                controller.EnterCad();
                Dispatcher.UIThread.RunJobs();
                if (isResults) controller.EnterResults(); else controller.EnterRun();
                PumpUntil(() => !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    TimeSpan.FromSeconds(10), "Second opening did not finish");

                // Now let first opening's stale 9.9 mm result return late.
                firstGate.Set();
                PumpUntil(() => firstTask.IsCompleted, TimeSpan.FromSeconds(10), "First opening task did not complete");

                if (isResults)
                {
                    Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal),
                        $"Results after two openings wrong: '{Text(resultsView, "ProvEvidenceLabelText")}'.");
                }
                else
                {
                    Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 4.4 mm from the design (computed after the run).",
                        $"Late result from first opening overwrote second opening: '{Text(runView, "ShapeLineText")}'.");
                }
            }
            finally
            {
                firstGate.Set();
                window.Close();
                CfdRunShape.ForgetComputed();
            }
        }
    }

    private static void CheckOneBrokenRun()
    {
        CheckOneBrokenRunForArea(isResults: false);
        CheckOneBrokenRunForArea(isResults: true);
    }

    private static void CheckOneBrokenRunForArea(bool isResults)
    {
        CfdRunShape.ForgetComputed();
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);

            Pump(controller.OpenExampleAsync());
            var snap = controller.ActiveSession.Snapshot();
            var run1 = BuildSyntheticOld3dRun(snap, Hex64('7'), alphaDeg: 2.0, speedMs: 7.0);
            var run2 = BuildSyntheticOld3dRun(snap, Hex64('8'), alphaDeg: 3.0, speedMs: 9.0);
            var run3 = BuildSyntheticOld3dRun(snap, Hex64('9'), alphaDeg: 4.0, speedMs: 11.0);
            controller.RecordCfdRun(run1);
            controller.RecordCfdRun(run2);
            controller.RecordCfdRun(run3);

            var runView = host.ModelView.RunView;
            var resultsView = host.ModelView.ResultsView;

            CfdShapeDeviation? Stub(CfdRunRecord run, byte[] source, CancellationToken ct)
            {
                if (run.MeshHash == run2.MeshHash)
                    throw new InvalidOperationException("simulated corrupt mesh for run2");
                return FakeSquaredTip(4.6e-3);
            }
            runView.WorkTipShape = Stub;
            resultsView.WorkTipShape = Stub;

            if (isResults) controller.EnterResults(); else controller.EnterRun();
            PumpUntil(() => !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                TimeSpan.FromSeconds(10), "Broken-run batch did not complete");

            string expectedFailure = WingShapeCopy.ComparisonFailed();

            if (!isResults)
            {
                runView.SelectRun(run1.RunId);
                Dispatcher.UIThread.RunJobs();
                Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 4.6 mm from the design (computed after the run).",
                    $"Run 1 should succeed despite run 2 failing, got '{Text(runView, "ShapeLineText")}'.");

                runView.SelectRun(run2.RunId);
                Dispatcher.UIThread.RunJobs();
                Require(Text(runView, "ShapeLineText") == expectedFailure,
                    $"Broken run 2 should show failure at that run, got '{Text(runView, "ShapeLineText")}'.");
                Require(Text(runView, "ConvergedLabelText").StartsWith(WingShapeCopy.ConvergedDeviationUnknown, StringComparison.Ordinal),
                    $"Broken run 2 must keep honest converged text, got '{Text(runView, "ConvergedLabelText")}'.");

                runView.SelectRun(run3.RunId);
                Dispatcher.UIThread.RunJobs();
                Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 4.6 mm from the design (computed after the run).",
                    $"Run 3 after broken run 2 must still be measured, got '{Text(runView, "ShapeLineText")}'.");
            }
            else
            {
                resultsView.SelectSample(run1.RunId);
                Dispatcher.UIThread.RunJobs();
                Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal),
                    $"Results sample 1 should succeed, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");

                resultsView.SelectSample(run2.RunId);
                Dispatcher.UIThread.RunJobs();
                string brokenEvidence = Text(resultsView, "ProvEvidenceLabelText");
                Require(brokenEvidence.Contains(expectedFailure, StringComparison.Ordinal)
                        && !brokenEvidence.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                    $"Results broken sample 2 should show failure at that run, got '{brokenEvidence}'.");

                resultsView.SelectSample(run3.RunId);
                Dispatcher.UIThread.RunJobs();
                Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal),
                    $"Results sample 3 after broken sample 2 must still be measured, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");
            }

            // Broken run must NOT be cached as null in CfdRunShape so a later retry can measure it.
            Require(CfdRunShape.KnownOf(run2, controller.ActiveSession).State == CfdRunShapeState.Pending,
                "Failed run must not be permanently cached as known-null.");
        }
        finally
        {
            window.Close();
            CfdRunShape.ForgetComputed();
        }
    }

    private static IReadOnlyList<CfdRunRecord> SeedSevenRealOld3dRuns(WorkbenchController controller)
    {
        Pump(controller.OpenExampleAsync());
        var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
        double[] speeds = [5.0, 7.0, 9.0, 11.0, 13.0, 15.5, 18.0];
        var runs = new List<CfdRunRecord>(speeds.Length);
        var seenHashes = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < speeds.Length; i++)
        {
            var op = OperatingPoints.Custom(speeds[i], 2.0 + i * 0.5, 0.50);
            var model = CfdCaseModels.WingRun(controller.ActiveSession, op, water);
            string meshHash = model.ComputeMeshHash();
            Require(seenHashes.Add(meshHash), $"Expected 7 distinct real mesh hashes, duplicate at speed {speeds[i]}.");
            var run = BuildOld3dRun(model.Inputs, model.Reference, model.ComputeCaseKey(), meshHash, op, water);
            controller.RecordCfdRun(run);
            runs.Add(run);
        }

        return runs;
    }

    private static CfdRunRecord BuildSyntheticOld3dRun(SessionView snap, string meshHash, double alphaDeg, double speedMs)
    {
        var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
        var op = OperatingPoints.Custom(speedMs, alphaDeg, 0.50);
        var reference = new RunReference(0.10, 1.0, 0.12, "root-le", "x-aft,y-stbd,z-up");
        var inputs = new RunInputs(snap.AcceptedId, snap.SurfaceHash, [Hex64('c')], "cfdw-cv/2", "rule-a/1");
        return BuildOld3dRun(inputs, reference, Hex64('f'), meshHash, op, water);
    }

    private static CfdShapeDeviation FakeSquaredTip(double noseMeters) =>
        new(
            WingShapeDeviation.StructuredMesher,
            StructuredWingMesh.Revision,
            TipAdapted: true,
            CapRatio: null,
            Regions:
            [
                .. WingShapeDeviation.Regions.Where(r => r != WingShapeDeviation.Cap)
                    .Select(r => new CfdShapeRegion(r, r == WingShapeDeviation.Nose ? noseMeters : 1e-6, 0.1, r == WingShapeDeviation.Inboard ? 0.5 : 1.0, 0.01))
            ],
            MeasureVersion: WingShapeDeviation.MeasureVersion);

    private static CfdRunRecord BuildOld3dRun(
        RunInputs inputs,
        RunReference reference,
        string caseModelHash,
        string meshHash,
        OperatingPoint op,
        WaterRecord water)
    {
        string runId = Guid.NewGuid().ToString("D");
        var now = DateTimeOffset.UtcNow;
        var pin = new CfdBackendPin("openfoam-esi", "v2512", "wsl2", "_bd2b6720-20260127", Hex64('e'), true);

        var meshGate = new MeshGateResult(
            Passed: true,
            Branch: "wall-resolved",
            MaxNonOrthogonalityDeg: 42.3,
            MaxInternalSkewness: 1.8,
            MaxBoundarySkewness: 3.4,
            MinCellVolume: 1.2e-11,
            MinCellDeterminantLayer: 0.042,
            MinCellDeterminantCore: 0.68,
            LayerCoverage20PlusFraction: 0.985,
            LayerCoverage10PlusFraction: 1.0,
            RegionCoverage: [new RegionLayerCoverage("leading-edge", 20, 0.99, 1.0)],
            YPlusP95: 0.62,
            YPlusMax: 1.38,
            IsScreenOnly: false,
            Failures: [],
            YPlusP95Basis: YPlusP95Bases.AreaWeighted);

        var residuals = new ResidualSummary(
            MaxInitialResidualRatio: 4.2e-4,
            ClWindowMean: 0.412,
            CdWindowMean: 0.0184,
            CmWindowMean: -0.041,
            ClHalfBandUi: 1.8e-4,
            CdHalfBandUi: 4.5e-5,
            ClHalfBandCap: 1.0e-3,
            CdHalfBandCap: 2.0e-4,
            AveragingWindowIterations: 200,
            TurbulenceBoundingCountInWindow: 0,
            RanToIterationLimit: false,
            CriterionMet: true,
            ClDriftToCome: 2.4e-4,
            CdDriftToCome: 3.1e-5);

        IReadOnlyList<CfdRunStateEvent> events = [CfdRunStateMachine.CreatePending(runId, now)];
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Readiness, now.AddSeconds(1));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Meshing, now.AddSeconds(2));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.MeshGate, now.AddSeconds(3));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Solving, now.AddSeconds(4));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Harvesting, now.AddSeconds(5));
        events = CfdRunStateMachine.AppendEvent(events, CfdRunState.Completed, now.AddSeconds(6));

        string runKey = CfdRunRecords.ComputeRunKey(inputs, water, op, pin, caseModelHash);
        return CfdRunRecords.Seal(new CfdRunRecord(
            runId,
            null,
            null,
            0,
            runKey,
            "",
            caseModelHash,
            meshHash,
            pin,
            inputs,
            water,
            op,
            reference,
            meshGate,
            residuals,
            new CfdRunResources(1_840_000, 4, 142_300, 512.4, 2_147_483_648),
            null,
            events,
            Section: null,
            ShapeDeviation: null));
    }

    private static string Hex64(char digit) => new(digit, 64);

    private static void PumpUntil(Func<bool> condition, TimeSpan timeout, string message)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Dispatcher.UIThread.RunJobs();
            if (condition()) return;
            if (clock.Elapsed >= timeout)
                throw new TimeoutException($"{message} (waited {clock.Elapsed.TotalSeconds:0.0} s).");
            Thread.Sleep(5);
        }
    }

    private static string Text(Control root, string name) => Need<TextBlock>(root, name).Text ?? "";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
