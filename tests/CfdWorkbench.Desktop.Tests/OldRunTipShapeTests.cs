using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Results;
using CfdWorkbench.Core.Studio;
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
    private const int OldRunCount = 7;

    public static void Run()
    {
        DesktopChecks.Check("OldRunTipShape_OpeningRunAndResults_WithSevenOld3dRuns_MeasuresNothingOnUiThread", CheckOpeningWithSevenOldRuns);
        DesktopChecks.Check("OldRunTipShape_MeasuredOncePerMesh_SharedAcrossRunAndResults", CheckMeasuredOncePerMesh);
        DesktopChecks.Check("OldRunTipShape_OverlappingRunAndResults_OneComputation_BothGetWord", CheckOverlappingRunAndResults);
        DesktopChecks.Check("OldRunTipShape_StaleResultsDropped_AnotherProject_SameSessionRemoval_HiddenArea_TwoOpenings", CheckStaleness);
        DesktopChecks.Check("OldRunTipShape_OneBrokenRun_ShowsAtThatRun_AndStopsNoOther", CheckOneBrokenRun);
        DesktopChecks.Check("OldRunTipShape_ArrivalUpdatesLabelsOnly_PreservesReplayAndDifference", CheckArrivalPreservesReplayAndDifference);
        DesktopChecks.Check("OldRunTipShape_ClassComesWithoutMeasuringTheTip_ArrivalBringsItsCard", CheckClassAndArrival);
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

            SeedSevenRealOld3dRuns(controller);
            Settle(window);

            // 1. Cold opening of Run with 7 real old 3D runs (real CfdRunShape, no stub).
            CfdRunShape.ForgetComputed();
            var runView = host.ModelView.RunView;
            controller.EnterRun();
            Require(Volatile.Read(ref uiThreadComputes) == 0, $"Opening Run measured {uiThreadComputes} tip(s) on the UI thread.");
            Require(Need<ListBox>(runView, "RunQueueList").ItemCount == OldRunCount, "Run queue must show all 7 runs immediately.");
            Require(Need<TextBlock>(runView, "ShapeLineText") is { IsVisible: true, Text: WingShapeCopy.Measuring },
                $"Run must show measuring text at once, got '{Text(runView, "ShapeLineText")}'.");
            Require(Text(runView, "ConvergedLabelText").StartsWith(WingShapeCopy.ConvergedDeviationUnknown, StringComparison.Ordinal),
                $"Run must show honest converged text while measuring, got '{Text(runView, "ConvergedLabelText")}'.");
            Dispatcher.UIThread.RunJobs();

            PumpUntil(() => !Need<TextBlock>(runView, "ShapeLineText").IsVisible || Text(runView, "ShapeLineText") != WingShapeCopy.Measuring,
                TimeSpan.FromSeconds(45), "selected old run tip word did not arrive in Run");
            Require(!Need<TextBlock>(runView, "ShapeLineText").IsVisible,
                $"Example wing lies on its drawing so ShapeLineText should hide after measurement, got '{Text(runView, "ShapeLineText")}'.");
            Require(Text(runView, "ConvergedLabelText").StartsWith("Converged: residuals", StringComparison.Ordinal),
                $"Converged label did not update after measurement: '{Text(runView, "ConvergedLabelText")}'.");

            var remainingRunTask = runView.TipShapeWork;
            controller.EnterCad();
            Dispatcher.UIThread.RunJobs();
            PumpUntil(() => remainingRunTask.IsCompleted, TimeSpan.FromSeconds(15), "remaining Run tip work did not stop on leave");
            CfdRunShape.ForgetComputed();

            // 2. Cold opening of Results with the same 7 real old 3D runs (real CfdRunShape, no stub).
            var resultsView = host.ModelView.ResultsView;
            controller.EnterResults();
            Require(Volatile.Read(ref uiThreadComputes) == 0, $"Opening Results measured {uiThreadComputes} tip(s) on the UI thread.");
            Require(Need<ComboBox>(resultsView, "SamplePicker").ItemCount == OldRunCount, "Results picker must show all 7 samples immediately.");
            Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                $"Results provenance must show measuring text at once, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");
            Dispatcher.UIThread.RunJobs();

            PumpUntil(() => !Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                TimeSpan.FromSeconds(45), "selected old run tip word did not arrive in Results");
            Require(Text(resultsView, "ProvEvidenceLabelText").Contains("Converged: residuals", StringComparison.Ordinal),
                $"Results provenance did not update after measurement: '{Text(resultsView, "ProvEvidenceLabelText")}'.");

            var remainingResultsTask = resultsView.TipShapeWork;
            controller.EnterCad();
            Dispatcher.UIThread.RunJobs();
            PumpUntil(() => remainingResultsTask.IsCompleted, TimeSpan.FromSeconds(15), "remaining Results tip work did not stop on leave");

            Require(Volatile.Read(ref uiThreadComputes) == 0, $"UI-thread computes must remain 0, got {uiThreadComputes}.");
            Require(Volatile.Read(ref offUiComputes) >= 2, $"Expected real off-UI computations for Run and Results, got {offUiComputes}.");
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

        CfdRunShape.ComputeOverride = (run, _, ct) =>
        {
            if (Dispatcher.UIThread.CheckAccess()) Interlocked.Increment(ref uiThreadCalls);
            counts.AddOrUpdate(CfdRunShape.KeyOf(run)!.Value, 1, (_, n) => n + 1);
            gate.Wait(ct);
            return FakeSquaredTip(4.6e-3);
        };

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

            controller.EnterRun();
            Dispatcher.UIThread.RunJobs();
            Require(runView.IsMeasuringTipShapes, "Run should measure pending meshes off-UI.");
            Require(Text(runView, "ShapeLineText") == WingShapeCopy.Measuring, "Run should show measuring copy before release.");
            string[] queueBefore = [.. Need<ListBox>(runView, "RunQueueList").ItemsSource!.Cast<string>()];
            Require(queueBefore.All(row => row.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal)),
                $"Run queue rows must show measuring copy while pending: {string.Join(" | ", queueBefore)}");

            // Duplicate RefreshFromController for the same question must not duplicate measurements.
            runView.RefreshFromController();
            Dispatcher.UIThread.RunJobs();

            gate.Set();
            PumpUntil(() => !runView.IsMeasuringTipShapes, TimeSpan.FromSeconds(10), "Run tip measurement did not finish");

            Require(uiThreadCalls == 0, $"Expected 0 UI-thread measurements, got {uiThreadCalls}.");
            Require(counts.Count == 2 && counts.Values.All(c => c == 1),
                $"Expected each of the 2 meshes measured once, got {string.Join(", ", counts.Select(kv => $"{kv.Key.MeshHash[..6]}={kv.Value}"))}.");
            string[] queueAfter = [.. Need<ListBox>(runView, "RunQueueList").ItemsSource!.Cast<string>()];
            Require(queueAfter.All(row => !row.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal)),
                $"Run queue rows must clear measuring copy after arrival: {string.Join(" | ", queueAfter)}");

            foreach (var run in new[] { runA1, runA2, runB })
            {
                runView.SelectRun(run.RunId);
                Dispatcher.UIThread.RunJobs();
                Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 4.6 mm from the design (computed after the run).",
                    $"Run {run.RunId} missing arrived tip word: '{Text(runView, "ShapeLineText")}'.");
            }

            // Opening Results on the same project reuses CfdRunShape's cache with 0 additional measurements.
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
            CfdRunShape.ComputeOverride = null;
            window.Close();
            CfdRunShape.ForgetComputed();
        }
    }

    private static void CheckOverlappingRunAndResults()
    {
        CfdRunShape.ForgetComputed();
        using var controller = new WorkbenchController();
        var runView = new RunWorkspaceView();
        var resultsView = new ResultsWorkspaceView();
        var panel = new Grid();
        panel.Children.Add(runView);
        panel.Children.Add(resultsView);
        var window = new Window { Content = panel, Width = 1280, Height = 800 };
        using var gate = new ManualResetEventSlim(false);
        using var entered = new ManualResetEventSlim(false);
        var counts = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        int activeNow = 0;
        int maxActive = 0;

        CfdRunShape.ComputeOverride = (run, _, ct) =>
        {
            int cur = Interlocked.Increment(ref activeNow);
            UpdateMax(ref maxActive, cur);
            try
            {
                counts.AddOrUpdate(run.MeshHash!, 1, (_, n) => n + 1);
                if (run.MeshHash == Hex64('a'))
                {
                    entered.Set();
                    gate.Wait(ct);
                }
                return FakeSquaredTip(4.6e-3);
            }
            finally
            {
                Interlocked.Decrement(ref activeNow);
            }
        };

        try
        {
            window.Show();
            Settle(window);

            Pump(controller.OpenExampleAsync());
            var snap = controller.ActiveSession.Snapshot();
            var run1 = BuildSyntheticOld3dRun(snap, Hex64('a'), alphaDeg: 3.0, speedMs: 7.0);
            var run2 = BuildSyntheticOld3dRun(snap, Hex64('b'), alphaDeg: 4.0, speedMs: 9.0);
            controller.RecordCfdRun(run1);

            runView.Bind(controller, isSolverReady: false);
            Dispatcher.UIThread.RunJobs();
            Require(entered.Wait(TimeSpan.FromSeconds(5)), "Run measurement never entered gate.");

            // Open Results over Run while mesh A's measurement is held open by the gate, and also ask for mesh B synchronously on a worker.
            resultsView.Bind(controller);
            Dispatcher.UIThread.RunJobs();
            var syncWorker = Task.Run(() => CfdRunShape.Of(run2, controller.ActiveSession));

            string[] pickerBefore = [.. Need<ComboBox>(resultsView, "SamplePicker").ItemsSource!.Cast<string>()];
            Require(pickerBefore.All(row => row.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal)),
                $"Results picker rows must show measuring copy while held open: {string.Join(" | ", pickerBefore)}");
            resultsView.SelectVisualizationPreset(FlowVisualizationPreset.SurfacePressureAndSeparation);
            Dispatcher.UIThread.RunJobs();
            Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                $"Preset provenance must show measuring copy while held open, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");

            // While gate holds mesh A, neither Results nor the sync worker may start a second concurrent measurement.
            Require(Volatile.Read(ref maxActive) == 1 && counts.GetValueOrDefault(Hex64('a')) == 1 && !syncWorker.IsCompleted,
                $"Expected 1 active measurement while gated, got maxActive={maxActive}, meshA={counts.GetValueOrDefault(Hex64('a'))}, syncDone={syncWorker.IsCompleted}.");
            // Synchronous UI-thread wait on TipShapeWork would deadlock because completion posts to Dispatcher.UIThread.
            bool waitBlocked = false, awaiterBlocked = false;
            try { runView.TipShapeWork.Wait(); } catch (InvalidOperationException) { waitBlocked = true; }
            try { runView.TipShapeWork.GetAwaiter().GetResult(); } catch (InvalidOperationException) { awaiterBlocked = true; }
            Require(waitBlocked && awaiterBlocked, "Synchronous UI-thread wait on incomplete TipShapeWork must fail fast instead of deadlocking.");

            gate.Set();
            PumpUntil(() => !runView.IsMeasuringTipShapes && !resultsView.IsMeasuringTipShapes && syncWorker.IsCompleted,
                TimeSpan.FromSeconds(10), "Overlapping Run, Results, and sync worker measurements did not finish");

            Require(counts.GetValueOrDefault(Hex64('a')) == 1,
                $"Overlapping Run and Results must perform 1 computation for mesh A, got {counts.GetValueOrDefault(Hex64('a'))}.");
            Require(counts.GetValueOrDefault(Hex64('b')) == 1,
                $"Sync worker must perform 1 computation for mesh B, got {counts.GetValueOrDefault(Hex64('b'))}.");
            Require(Volatile.Read(ref maxActive) == 1,
                $"At most 1 measurement may run at a time across Run, Results, and sync workers, got peak {maxActive}.");
            Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 4.6 mm from the design (computed after the run).",
                $"Run did not receive arrived word: '{Text(runView, "ShapeLineText")}'.");
            string[] pickerAfter = [.. Need<ComboBox>(resultsView, "SamplePicker").ItemsSource!.Cast<string>()];
            Require(pickerAfter.All(row => !row.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal)),
                $"Results picker rows must clear measuring copy after arrival: {string.Join(" | ", pickerAfter)}");
            Require(!Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                $"Preset provenance must clear measuring copy after arrival, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");
        }
        finally
        {
            gate.Set();
            CfdRunShape.ComputeOverride = null;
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
        // (a) Another project: late failure from project A arriving after switching to project B is dropped and never attributed to project B.
        {
            CfdRunShape.ForgetComputed();
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            using var projectAGate = new ManualResetEventSlim(false);
            using var projectAEntered = new ManualResetEventSlim(false);
            int activeNow = 0, maxActive = 0;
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

                CfdRunShape.ComputeOverride = (run, _, _) =>
                {
                    int cur = Interlocked.Increment(ref activeNow);
                    UpdateMax(ref maxActive, cur);
                    try
                    {
                        if (run.MeshHash == meshA)
                        {
                            projectAEntered.Set();
                            projectAGate.Wait(TimeSpan.FromSeconds(10)); // ignores cancellation on purpose
                            throw new InvalidOperationException("late project A failure");
                        }
                        return FakeSquaredTip(4.2e-3);
                    }
                    finally { Interlocked.Decrement(ref activeNow); }
                };

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                Require(projectAEntered.Wait(TimeSpan.FromSeconds(5)), "Project A measurement never started.");
                var olderTask = isResults ? resultsView.TipShapeWork : runView.TipShapeWork;

                // Switch to Project B and open the area; Project B waits behind the single queue while Project A unwinds.
                Pump(controller.OpenExampleAsync());
                string? projectBId = controller.ActiveSession.TryReadProjectId();
                var snapB = controller.ActiveSession.Snapshot();
                string meshB = Hex64('2');
                var runB = BuildSyntheticOld3dRun(snapB, meshB, alphaDeg: 3.0, speedMs: 9.0);
                controller.RecordCfdRun(runB);
                Require(!(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    "Opening another project must cancel the prior project's tip measurement.");

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();

                // Release Project A's cancelled worker so it fails late, exits the single queue, and lets Project B run.
                projectAGate.Set();
                PumpUntil(() => olderTask.IsCompleted && !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    TimeSpan.FromSeconds(10), "Project A unwind and Project B measurement did not complete");

                Require(Volatile.Read(ref maxActive) == 1, $"Cancelled Project A batch overlapped Project B: maxActive={maxActive}.");
                Require(!controller.AuditLog.Query().Any(e => e.Action == "cfd.tip_shape" && e.ProjectId == projectBId),
                    $"Project A's late failure was attributed to Project B ({projectBId}) in the audit log.");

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
                var probeRunA = runA with { Inputs = runA.Inputs with { AcceptedId = snapB.AcceptedId, SurfaceHash = snapB.SurfaceHash } };
                Require(CfdRunShape.KnownOf(probeRunA, controller.ActiveSession).State == CfdRunShapeState.Pending,
                    "Cancelled stale Project A measurement must not be remembered in CfdRunShape.");
            }
            finally
            {
                projectAGate.Set();
                CfdRunShape.ComputeOverride = null;
                window.Close();
                CfdRunShape.ForgetComputed();
            }
        }

        // (b) Same-session run removal: a run is removed from the SAME AuthoringSession while it is measured -> its late result is dropped.
        {
            CfdRunShape.ForgetComputed();
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            using var deletedGate = new ManualResetEventSlim(false);
            using var deletedEntered = new ManualResetEventSlim(false);
            int activeNow = 0, maxActive = 0;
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
                // Put runDeleted first in Results (selected index 0) or last in Run (selected last) so it is prioritized and measured first.
                if (isResults)
                {
                    controller.RecordCfdRun(runDeleted);
                    controller.RecordCfdRun(runKeep);
                }
                else
                {
                    controller.RecordCfdRun(runKeep);
                    controller.RecordCfdRun(runDeleted);
                }

                var runView = host.ModelView.RunView;
                var resultsView = host.ModelView.ResultsView;

                CfdRunShape.ComputeOverride = (run, _, _) =>
                {
                    int cur = Interlocked.Increment(ref activeNow);
                    UpdateMax(ref maxActive, cur);
                    try
                    {
                        if (run.MeshHash == meshDeleted)
                        {
                            deletedEntered.Set();
                            deletedGate.Wait(TimeSpan.FromSeconds(10)); // ignores cancellation on purpose
                            return FakeSquaredTip(8.8e-3);
                        }
                        return FakeSquaredTip(3.5e-3);
                    }
                    finally { Interlocked.Decrement(ref activeNow); }
                };

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                Require(deletedEntered.Wait(TimeSpan.FromSeconds(5)), "Deleted run measurement never started.");
                var olderTask = isResults ? resultsView.TipShapeWork : runView.TipShapeWork;

                // Remove runDeleted from the SAME AuthoringSession while it is being measured and refresh the area.
                var sameSession = controller.ActiveSession;
                RemoveCfdRunFromSession(sameSession, runDeleted.RunId);
                if (isResults) resultsView.RefreshFromController(); else runView.RefreshFromController();
                Dispatcher.UIThread.RunJobs();

                // Release late result for the deleted run; it exits the single queue and lets runKeep measure.
                deletedGate.Set();
                PumpUntil(() => olderTask.IsCompleted && !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    TimeSpan.FromSeconds(10), "Deleted run unwind and kept run measurement did not finish");

                Require(Volatile.Read(ref maxActive) == 1, $"Deleted run batch overlapped kept run: maxActive={maxActive}.");
                if (isResults)
                {
                    Require(Need<ComboBox>(resultsView, "SamplePicker").ItemCount == 1, "Deleted run must not reappear in Results.");
                    Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal),
                        $"Kept run Results evidence wrong: '{Text(resultsView, "ProvEvidenceLabelText")}'.");
                }
                else
                {
                    Require(Need<ListBox>(runView, "RunQueueList").ItemCount == 1, "Deleted run must not reappear in Run.");
                    Require(Text(runView, "ShapeLineText") == "Solved on a squared tip, 3.5 mm from the design (computed after the run).",
                        $"Kept run text polluted by deleted run: '{Text(runView, "ShapeLineText")}'.");
                }
                Require(CfdRunShape.KnownOf(runDeleted, sameSession).State == CfdRunShapeState.Pending,
                    "Deleted run's stale result must not be remembered in CfdRunShape.");
            }
            finally
            {
                deletedGate.Set();
                CfdRunShape.ComputeOverride = null;
                window.Close();
                CfdRunShape.ForgetComputed();
            }
        }

        // (c) Closed area (leaving to CAD) and hidden area (Studio mode): cancels work, drops late result, and starts no work while hidden.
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

                CfdRunShape.ComputeOverride = (_, _, _) =>
                {
                    closeEntered.Set();
                    closeGate.Wait(TimeSpan.FromSeconds(10));
                    return FakeSquaredTip(7.7e-3);
                };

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

                // Hidden area (Studio hides DockHost while RunWorkspace/ResultsWorkspace.IsVisible stays true): refresh starts NO work.
                int hiddenCalls = 0;
                CfdRunShape.ComputeOverride = (_, _, _) =>
                {
                    Interlocked.Increment(ref hiddenCalls);
                    return FakeSquaredTip(4.1e-3);
                };
                host.SetStudioMode(true, announce: false);
                Dispatcher.UIThread.RunJobs();
                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                if (isResults) resultsView.RefreshFromController(); else runView.RefreshFromController();
                Dispatcher.UIThread.RunJobs();
                Require(!(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes) && Volatile.Read(ref hiddenCalls) == 0,
                    $"A hidden area must start no tip measurement work, got calls={hiddenCalls}.");
            }
            finally
            {
                closeGate.Set();
                CfdRunShape.ComputeOverride = null;
                window.Close();
                CfdRunShape.ForgetComputed();
            }
        }

        // (d) Two openings in a row (open -> close -> reopen): late result from opening #1 is dropped; opening #2 waits on the single queue and wins.
        {
            CfdRunShape.ForgetComputed();
            using var controller = new WorkbenchController();
            var host = new ShellHost(controller);
            var window = new Window { Content = host, Width = 1280, Height = 800 };
            using var firstGate = new ManualResetEventSlim(false);
            using var firstEntered = new ManualResetEventSlim(false);
            int calls = 0, activeNow = 0, maxActive = 0;
            try
            {
                window.Show();
                Settle(window);

                Pump(controller.OpenExampleAsync());
                var snap = controller.ActiveSession.Snapshot();
                controller.RecordCfdRun(BuildSyntheticOld3dRun(snap, Hex64('6'), alphaDeg: 3.0, speedMs: 7.0));

                var runView = host.ModelView.RunView;
                var resultsView = host.ModelView.ResultsView;

                CfdRunShape.ComputeOverride = (_, _, _) =>
                {
                    int cur = Interlocked.Increment(ref activeNow);
                    UpdateMax(ref maxActive, cur);
                    try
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
                    finally { Interlocked.Decrement(ref activeNow); }
                };

                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();
                Require(firstEntered.Wait(TimeSpan.FromSeconds(5)), "First opening never started.");
                var firstTask = isResults ? resultsView.TipShapeWork : runView.TipShapeWork;

                controller.EnterCad();
                Dispatcher.UIThread.RunJobs();
                if (isResults) controller.EnterResults(); else controller.EnterRun();
                Dispatcher.UIThread.RunJobs();

                firstGate.Set();
                PumpUntil(() => firstTask.IsCompleted && !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                    TimeSpan.FromSeconds(10), "Two-openings tasks did not finish");

                Require(Volatile.Read(ref maxActive) == 1, $"Two openings overlapped in flight: maxActive={maxActive}.");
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
                CfdRunShape.ComputeOverride = null;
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
            string? projectId = controller.ActiveSession.TryReadProjectId();
            var snap = controller.ActiveSession.Snapshot();
            var run1 = BuildSyntheticOld3dRun(snap, Hex64('7'), alphaDeg: 2.0, speedMs: 7.0);
            var run2 = BuildSyntheticOld3dRun(snap, Hex64('8'), alphaDeg: 3.0, speedMs: 9.0);
            var run3 = BuildSyntheticOld3dRun(snap, Hex64('9'), alphaDeg: 4.0, speedMs: 11.0);
            controller.RecordCfdRun(run1);
            controller.RecordCfdRun(run2);
            controller.RecordCfdRun(run3);

            var runView = host.ModelView.RunView;
            var resultsView = host.ModelView.ResultsView;

            CfdRunShape.ComputeOverride = (run, _, _) =>
            {
                if (run.MeshHash == run2.MeshHash)
                    throw new InvalidOperationException("simulated corrupt mesh for run2");
                return FakeSquaredTip(4.6e-3);
            };

            if (isResults) controller.EnterResults(); else controller.EnterRun();
            PumpUntil(() => !(isResults ? resultsView.IsMeasuringTipShapes : runView.IsMeasuringTipShapes),
                TimeSpan.FromSeconds(10), "Broken-run batch did not complete");

            string expectedFailure = WingShapeCopy.ComparisonFailed();
            Require(controller.AuditLog.Query().Any(e => e.Action == "cfd.tip_shape" && e.ProjectId == projectId),
                "Failure of the active project must be recorded against its own projectId in the audit log.");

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

            Require(CfdRunShape.KnownOf(run2, controller.ActiveSession).State == CfdRunShapeState.Pending,
                "Failed run must not be permanently cached as known-null.");
        }
        finally
        {
            CfdRunShape.ComputeOverride = null;
            window.Close();
            CfdRunShape.ForgetComputed();
        }
    }

    private static void CheckArrivalPreservesReplayAndDifference()
    {
        CfdRunShape.ForgetComputed();
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        using var gate = new ManualResetEventSlim(false);
        using var entered = new ManualResetEventSlim(false);

        CfdRunShape.ComputeOverride = (_, _, ct) =>
        {
            entered.Set();
            gate.Wait(ct);
            return FakeSquaredTip(4.6e-3);
        };

        try
        {
            window.Show();
            Settle(window);

            Pump(controller.OpenExampleAsync());
            var snap = controller.ActiveSession.Snapshot();
            string meshA = Hex64('a');
            var resultsView = host.ModelView.ResultsView;
            // The two sides of the difference are to be read differently: one is not proven for its class, the other's cells lean.
            var foil = FoilClassRule.Of(snap.Source);
            var run1 = CfdRunRecords.Seal(BuildSyntheticOld3dRun(snap, meshA, alphaDeg: 2.0, speedMs: 7.2) with
                { FoilClass = foil, MeshChoice = new("gmsh", CfdMeshChoice.ByPerson, false, 1.4e-6), CellLean = new(new(5, 900), new(5, 90)) });
            var run2 = CfdRunRecords.Seal(BuildSyntheticOld3dRun(snap, meshA, alphaDeg: 4.0, speedMs: 7.2) with
                { FoilClass = foil, MeshChoice = new(WingShapeDeviation.StructuredMesher, CfdMeshChoice.ByClass, true, 1.4e-6), CellLean = new(new(46.9, 900), new(5, 90)) });
            void BothSides(string when)
            {
                string shown = Text(resultsView, "ProvEvidenceLabelText");
                int target = shown.IndexOf(" → target: ", StringComparison.Ordinal);
                Require(target > 0 && shown.StartsWith("Evidence: base: ", StringComparison.Ordinal), $"{when}: both sides of the difference: '{shown}'");
                string own = shown[..target], other = shown[target..];
                static int Count(string text, string part) => text.Split(part).Length - 1;
                Require(Count(own, MeshCardCopy.NotProvenClause) == 1 && !own.Contains("47 degrees", StringComparison.Ordinal), $"{when}: the base's own words, once: '{own}'");
                Require(Count(other, "47 degrees") == 1 && !other.Contains(MeshCardCopy.NotProvenClause, StringComparison.Ordinal), $"{when}: the target's own words, once: '{other}'");
            }
            controller.RecordCfdRun(run1);
            controller.RecordCfdRun(run2);
            foreach (var r in new[] { run1, run2 })
            {
                controller.RecordFieldEvidence(CfdRunRecords.Seal(new FieldEvidenceRecord(
                    Guid.NewGuid().ToString("D"), r.RunId, "", "surface", "postProcessing/wingSurface/500/wing.raw",
                    Hex64('d'), meshA, ["Cp"], "face",
                    [new FieldRangeRecord("Cp", "dimensionless", -1.6, 1.0, "sample-range")],
                    "crameri-8.0", "cfdw-harvester", "1.0.0",
                    HasWallShearStress: false, SeparationCriterion: null, HasTurbulentKineticEnergy: false, IsTransient: false, Timesteps: [])));
            }

            controller.EnterResults();
            Dispatcher.UIThread.RunJobs();
            Require(entered.Wait(TimeSpan.FromSeconds(5)), "Results measurement never entered gate.");

            // Start Replay playback and unlock range while measurement is in flight.
            resultsView.BuildReplayForSample(run1.RunId);
            Dispatcher.UIThread.RunJobs();
            Click(Need<Button>(resultsView, "ReplayPlayButton"));
            Click(Need<ToggleButton>(resultsView, "ReplayLockRangeToggle"));
            PumpUntil(() => controller.Gesture == GestureState.Idle && resultsView.ActiveReplay is { IsPlaying: true, RangeLocked: false, CurrentIndex: 0 },
                TimeSpan.FromSeconds(5), "Replay must be playing and unlocked before arrival.");

            // Also display a difference overlay before the word arrives.
            resultsView.ComputeDifferenceBetween(run1.RunId, run2.RunId, "Cp");
            Dispatcher.UIThread.RunJobs();
            var canvas = Need<ResultsFieldCanvas>(resultsView, "FieldCanvas");
            Require(resultsView.ActiveDifference is { Available: true } && canvas.ActiveVariable == "ΔCp" && canvas.HasDifferenceOverlay,
                $"Difference overlay should be active before arrival, got '{canvas.ActiveVariable}'.");
            Require(Text(resultsView, "ProvEvidenceLabelText").Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                $"Difference provenance should show measuring before arrival, got '{Text(resultsView, "ProvEvidenceLabelText")}'.");

            BothSides("before the word");

            // Release gate so the word arrives.
            gate.Set();
            PumpUntil(() => !resultsView.IsMeasuringTipShapes, TimeSpan.FromSeconds(10), "Results tip measurement did not finish");
            BothSides("after the word");

            Require(resultsView.ActiveReplay is { IsPlaying: true, RangeLocked: false, CurrentIndex: 0 },
                $"Replay state was reset when tip word arrived: IsPlaying={resultsView.ActiveReplay?.IsPlaying}, RangeLocked={resultsView.ActiveReplay?.RangeLocked}, Index={resultsView.ActiveReplay?.CurrentIndex}.");
            Require(canvas.ActiveVariable == "ΔCp" && canvas.HasDifferenceOverlay,
                $"Difference overlay was cleared when tip word arrived: ActiveVariable='{canvas.ActiveVariable}'.");
            string diffEvidenceAfter = Text(resultsView, "ProvEvidenceLabelText");
            Require(!diffEvidenceAfter.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal)
                    && diffEvidenceAfter.Contains(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal)
                    && resultsView.ActiveDifference?.Provenance?.EvidenceLabel is { } provEv
                    && !provEv.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal),
                $"Difference provenance kept measuring after arrival: text='{diffEvidenceAfter}', prov='{resultsView.ActiveDifference?.Provenance?.EvidenceLabel}'.");
            string[] pickerAfter = [.. Need<ComboBox>(resultsView, "SamplePicker").ItemsSource!.Cast<string>()];
            Require(pickerAfter.All(row => !row.Contains(WingShapeCopy.Measuring, StringComparison.Ordinal)),
                $"Picker rows still show measuring after arrival: {string.Join(" | ", pickerAfter)}");
        }
        finally
        {
            gate.Set();
            CfdRunShape.ComputeOverride = null;
            window.Close();
            CfdRunShape.ForgetComputed();
        }
    }

    /// <summary>FR-366 with FR-374: the class of an old run is worked out beside the window without a measure of its tip; the word brings the card that names the distance.</summary>
    private static void CheckClassAndArrival()
    {
        CfdRunShape.ForgetComputed();
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        using var gate = new ManualResetEventSlim(false);
        int measures = 0;
        CfdRunShape.ComputeOverride = (_, _, ct) =>
        {
            Interlocked.Increment(ref measures);
            gate.Wait(ct);
            return FakeSquaredTip(4.6e-3);
        };
        try
        {
            window.Show();
            Settle(window);
            Pump(controller.OpenExampleAsync());
            var run = BuildSyntheticOld3dRun(controller.ActiveSession.Snapshot(), Hex64('a'), alphaDeg: 2.0, speedMs: 7.2);
            controller.RecordCfdRun(run);
            var runView = host.ModelView.RunView;
            controller.EnterRun();
            PumpUntil(() => Text(runView, "FoilClassText").Contains("computed after the run", StringComparison.Ordinal), TimeSpan.FromSeconds(30), "the class waits for the tip");
            var card = Need<Border>(runView, "MeshCardPanel");
            Require(runView.IsMeasuringTipShapes && Volatile.Read(ref measures) == 1 && !card.IsVisible, $"one measure, by the queue, and no card yet: {measures}");
            string classLine = Text(runView, "FoilClassText");
            gate.Set();
            PumpUntil(() => !runView.IsMeasuringTipShapes && card.IsVisible, TimeSpan.FromSeconds(10), "the word brought no card");
            string words = string.Join(" | ", Need<StackPanel>(runView, "MeshCardParts").Children.OfType<TextBlock>().Select(t => t.Text));
            Require(words.Contains("4.6 mm from the drawing", StringComparison.Ordinal) && Text(runView, "FoilClassText") == classLine && measures == 1, $"the card names the distance: {words}; {measures} measures");
        }
        finally
        {
            gate.Set();
            CfdRunShape.ComputeOverride = null;
            window.Close();
            CfdRunShape.ForgetComputed();
        }
    }

    private static void RemoveCfdRunFromSession(AuthoringSession session, string runId)
    {
        var sync = typeof(AuthoringSession).GetField("sync", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        var runs = (List<CfdRunRecord>)typeof(AuthoringSession).GetField("cfdRuns", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        lock (sync) runs.RemoveAll(r => string.Equals(r.RunId, runId, StringComparison.Ordinal));
    }

    private static void UpdateMax(ref int target, int candidate)
    {
        int prev;
        do { prev = Volatile.Read(ref target); }
        while (candidate > prev && Interlocked.CompareExchange(ref target, candidate, prev) != prev);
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

    private static void Click(Button button) =>
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent, button));

    private static string Text(Control root, string name) => Need<TextBlock>(root, name).Text ?? "";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
