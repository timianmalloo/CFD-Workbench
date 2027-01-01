using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Tests.Shared;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>Studio's <c>/solve confirm</c> runs the solver: it starts, shows, stops and records the 3D wing run of the confirmed setup.</summary>
internal static partial class StudioSolveTests
{
    private const string Answer = "15 kn at 3 degrees, 45 cm deep, salt water at 15 C";
    private const string TwoPoints = "15 and 20 kn at 3 degrees, 45 cm deep, salt water at 15 C";

    internal static void Run()
    {
        RunSetup();
        RunCouncil();
        DesktopChecks.Check("StudioSolve_Converged_LoadsFlow_RecordsRunAndProof", CheckConverged);
        DesktopChecks.Check("StudioSolve_VerdictNumberThatNothingSupports_KeepsP5Clarifying_AlsoWhenItEqualsACount", CheckUnsupportedVerdictNumber);
        DesktopChecks.Check("StudioSolve_Sampling_FailureKeepsForcesAndClearsPriorStreamlines", () => CheckHeldSampler(SampleEnd.Failure));
        DesktopChecks.Check("StudioSolve_Sampling_SuccessLoadsNewStreamlines", () => CheckHeldSampler(SampleEnd.Success));
        DesktopChecks.Check("StudioSolve_Sampling_StopKeepsCompletedSolve", () => CheckHeldSampler(SampleEnd.Stop));
        DesktopChecks.Check("StudioSolve_TemperatureOnConfirm_PreservesFreshWater", CheckTemperatureOnConfirm);
        DesktopChecks.Check("StudioSolve_Stop_CancelsTheRunItself_NoResultLeft", CheckStop);
        DesktopChecks.Check("StudioSolve_Failed_SaysSo_ProofRefused", CheckFailed);
        DesktopChecks.Check("StudioSolve_RefusedSetup_StartsNothing_RecordsNoConfirm", CheckRefusedSetup);
        DesktopChecks.Check("StudioSolve_SpeedTooFastForTheWater_RefusedAtSetup_ConfirmStartsNothing", CheckSpeedTooFastForTheWater);
        DesktopChecks.Check("StudioSolve_WaterAndDepthFlags_SameSetupAsTheConsole_InvalidRefused_EnvelopeKept", CheckWaterFlagsParity);
        DesktopChecks.Check("StudioSolve_RunsRootWithAQuote_ConfirmRefusedByName_NothingStaged", CheckRunsRootWithAQuote);
        DesktopChecks.Check("StudioSolve_FoilEditedBetweenPoints_NextPointNotRun", CheckEditedBetweenPoints);
        DesktopChecks.Check("StudioSolve_SecondRunWhileOneSolves_Refused", CheckBusy);
        DesktopChecks.Check("StudioSolve_Solving_FollowedLive_BesideOtherWork", CheckFollowed);
        DesktopChecks.Check("StudioSolve_NextSetup_StartsWithoutTheLastOnesProof", CheckProofOfAnotherSetup);
        DesktopChecks.Check("StudioSolve_StopAllRuns_EndsThePlan", CheckStopAllRuns);
        DesktopChecks.Check("StudioSolve_HarnessDefault_NeverThisComputersSolver", CheckHarnessDefault);
        DesktopChecks.Check("StudioSolve_28Knots_RefusedByName_ExperimentFlagShowsCallOutBeforeConfirm", CheckSpeedPolicy);
        DesktopChecks.Check("StudioVerdict_NextAction_StagesTheCommand_RunsNothing_SolveSaysTwoHoursAPoint", CheckVerdictStages);
        DesktopChecks.Check("StudioSolve_HeldLoadPlan_MadeOffTheWindowThread", CheckPlanOffTheWindowThread);
        DesktopChecks.Check("StudioSolve_ThreePoints_ShowsEachPoint_PicksOne_P4KeepsEveryRunId", CheckThreePoints);
        DesktopChecks.Check("StudioSolve_FlowWrittenWithItsRun_ReopenedFoilShowsIt", CheckReopen);
        DesktopChecks.Check("StudioFlow_HotspotClick_TipShowsStation_StagesItsCommand_RunsNothing", CheckHotspotStages);
        DesktopChecks.Check("StudioSolve_LiveRunsRoot_NeverTheUsersRunsFolder_FlowReadWhereRunsStage", CheckLiveRunsRoot);
        DesktopChecks.Check("StudioSolve_Reopened_NamesThePointShown_CountsTheOthers", CheckReopenNamesThePoint);
        DesktopChecks.Check("StudioSolve_Experiment_RecordedWithItsRuns_NewSolveStartsWithoutIt", CheckExperimentRecorded);
        DesktopChecks.Check("StudioMount_LiveCurves_LiveWhileSolving_ConvergedLabelAtTheEnd", CheckLiveCurvesMounted);
        DesktopChecks.Check("StudioMount_LiveCurves_FailedRun_SaysItEndedWithoutConverging", CheckLiveCurvesEnded);
        DesktopChecks.Check("StudioMount_SectionCp_FollowsTheSlice_LoadingThenLocal_EachEmptyStateSaid", CheckSectionCpMounted);
        DesktopChecks.Check("StudioMount_SectionCp_LocalRefused_CfdLinesStay_ReasonSaid", CheckSectionCpLocalRefused);
        DesktopChecks.Check("StudioMount_RetentionNote_InTheRunStream_OnlyWhenRunsWereTrimmed", CheckRetentionNote);
        DesktopChecks.Check("StudioMount_SidePane_HasItsOwnWidthToken", CheckSidePaneToken);
        DesktopChecks.Check("StudioSweep_TwoSpeeds_PauseAfterAPoint_ResumeFinishes_SpeedCurveDrawn_RunsCarryTheStudy", CheckSweep);
        DesktopChecks.Check("StudioSweep_Consent_WholeOrderedListCountAndStopRule_NoDiscards_SingleConfirmRunsOnePoint", CheckSweepConsent);
        DesktopChecks.Check("StudioSweep_FR170_ReopenedStudy_PointChipsByRunId_EachSelectsItsOwnRun_MissingMiddleBundleIsANamedGap", CheckReopenedSweepChips);
        DesktopChecks.Check("StudioSimSetup_FR161_RevisedSpeed_VisibleEarlierSetupBand_GeometryUnchanged_FreshRunClears", CheckRevisedSetupStaleBand);
        DesktopChecks.Check("StudioSolve_SquaredTip_TheConfirmNamesIt_AndOnlyThatStartsTheSolve", CheckSquaredTip);
        DesktopChecks.Check("StudioSolve_InteractiveStage2GrillCard_SlotChipsOptionButtonsAndOtherInput", CheckInteractiveStage2GrillCard);
        RunSbStudio();
        if (string.Equals(Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_STUDIO"), "1", StringComparison.Ordinal) && OperatingSystem.IsWindows())
            DesktopChecks.Check("StudioSolve_LiveWing_StopThenConverge", CheckLive);
        else if (DesktopChecks.FirstPartOrWhole)   // --studio-desktop runs in parts: the SKIP is printed once across them
            Console.WriteLine("SKIP StudioSolve_LiveWing_StopThenConverge live-wsl-only, hours (set CFDW_LIVE_WSL_STUDIO=1)");
    }

    /// <summary>FR-200, Ruling 436: a typed yes does not start the solve of a squared tip; the confirm button names it, and pressed it does.</summary>
    private static void CheckSquaredTip() => With((controller, studio, pump, root) =>
    {
        Wait(controller.OpenFoilAsync(SquaredTipFoil(), "low sweep"));
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) });
        var refused = Confirm(studio, Answer);
        Require(!refused.Succeeded && refused.RefusalCode == WingShapeRule.RefusalCode && refused.ReceiptLine.Contains("4.6 mm from the design", StringComparison.Ordinal), "the plain confirm is refused by name: " + refused.ReceiptLine);
        Require(controller.ReadCfdLedger().Runs.Count == 0 && !studio.IsSolveRunning, "nothing started");
        var button = studio.FindControl<Button>("Stage2ConfirmRunButton")!;
        pump(() => (string)button.Content! == "Solve with a squared tip, 4.6 mm from your design" && button.IsEnabled);
        Require(studio.FindControl<TextBlock>("Stage2QuestionText")!.Text!.Contains("would square off this tip, 4.6 mm from your design", StringComparison.Ordinal), "the card says what the button does");
        TriggerButton(button);
        pump(() => controller.ReadCfdLedger().Runs.Count == 1 && studio.ActiveSolve.IsCompleted);
        var run = controller.ReadCfdLedger().Runs.Single().Run;
        Require(run.CurrentState == CfdRunState.Completed && WingShapeRule.Accepted(run), $"solved, with the person's choice on the record: {run.CurrentState} {run.Events[^1].Reason}");
    });

    private static byte[] SquaredTipFoil([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(self)!, "..", "fixtures", "mesh-wings", "LowSweepHighCamber.foil"));

    private static void CheckInteractiveStage2GrillCard() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
        {
            OnSolveOutputs = dir => WriteFlow(dir, halfSpan)
        };
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);

        // 1. Seed a wing brief first so /solve grilling picks up brief speeds, load, and depth
        Require(Wait(studio.ExecuteCommandAsync("/wing brief --discipline surf --mass-kg 90 --kit-kg 8 --speeds-kn 11,15,19 --depth-m 0.40 --max-span-m 0.90 --area-m2 0.080")).Succeeded,
            "wing brief succeeds");

        // 2. Invoke /solve -> interactive Stage2GrillCard appears with clickable slot chips and speed option buttons
        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "/solve opens interactive grilling");
        var card = studio.FindControl<Border>("Stage2GrillCard")!;
        var slotChips = studio.FindControl<WrapPanel>("Stage2SlotChipsPanel")!;
        var optionsPanel = studio.FindControl<StackPanel>("Stage2OptionsPanel")!;
        var otherRow = studio.FindControl<Grid>("Stage2OtherInputRow")!;
        var otherBox = studio.FindControl<TextBox>("Stage2OtherInputBox")!;
        var otherApply = studio.FindControl<Button>("Stage2OtherApplyButton")!;
        var confirmBtn = studio.FindControl<Button>("Stage2ConfirmRunButton")!;

        Require(card.IsVisible && studio.UxState == StudioUxState.CfdGrilling, "Stage2GrillCard visible");
        Require(slotChips.Children.OfType<Button>().Count() == 4, "4 interactive slot chips rendered");

        // Click brief cruise speed button
        var briefSpeedBtn = optionsPanel.Children.OfType<Button>().First(b => b.Name == "Stage2Choice_speed_brief_cruise");
        TriggerButton(briefSpeedBtn);
        pump(() => studio.ActiveSimReqStep?.MissingSlot == "trim");

        // Click brief rider+kit load button on trim slot
        var briefTrimBtn = optionsPanel.Children.OfType<Button>().First(b => b.Name == "Stage2Choice_trim_brief_load");
        TriggerButton(briefTrimBtn);
        pump(() => studio.ActiveSimReqStep?.MissingSlot == "depth");

        // Click "Other…" on depth slot and enter custom "38 cm deep"
        var otherBtn = optionsPanel.Children.OfType<Button>().First(b => b.Name == "Stage2Choice_Other");
        TriggerButton(otherBtn);
        pump(() => otherRow.IsVisible);
        otherBox.Text = "38 cm deep";
        TriggerButton(otherApply);
        pump(() => studio.ActiveSimReqStep?.MissingSlot == "water");

        // Click warm ocean seawater 22 C option on water slot -> setup becomes Ready!
        var waterBtn = optionsPanel.Children.OfType<Button>().First(b => b.Name == "Stage2Choice_water_salt_22");
        TriggerButton(waterBtn);
        StudioDesktopTests.WaitIdle(controller, studio);
        pump(() => studio.ActiveSimReqStep?.Ready == true);
        Require(confirmBtn.IsEnabled, "Confirm & start solve button enabled after interactive grilling");

        // Re-open speed slot via slot chip and pick 16 kn
        var speedChip = slotChips.Children.OfType<Button>().First(b => b.Name == "Stage2SlotChip_speed");
        TriggerButton(speedChip);
        pump(() => studio.ActiveSimReqStep?.MissingSlot == "speed" && !confirmBtn.IsEnabled);
        var speed16Btn = optionsPanel.Children.OfType<Button>().First(b => b.Name == "Stage2Choice_speed_16");
        TriggerButton(speed16Btn);
        pump(() => studio.ActiveSimReqStep?.Ready == true && confirmBtn.IsEnabled);

        // Confirm directly via Stage2ConfirmRunButton and verify solve completes (waiting through off-thread held-load trim + run)
        TriggerButton(confirmBtn);
        pump(() => studio.UxState == StudioUxState.Complete && !studio.IsSolveRunning && studio.ActiveSolve.IsCompleted);
        var completedRun = controller.ReadCfdLedger().Runs.Single().Run;
        Require(completedRun.CurrentState == CfdRunState.Completed, $"Interactive grilled solve completed ({completedRun.CurrentState})");
    });

    private static void CheckConverged() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) };
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        var confirm = Confirm(studio, Answer);
        Require(confirm.Succeeded && confirm.ReceiptLine.Contains("15 knots at 3.0°", StringComparison.Ordinal), "the confirm says what runs: " + confirm.ReceiptLine);
        Require(studio.IsSolveRunning && studio.UxState == StudioUxState.Running, $"Studio shows the run ({studio.UxState})");
        pump(() => studio.ActiveSolve.IsCompleted);

        var run = controller.ReadCfdLedger().Runs.Single().Run;
        Require(run.CurrentState == CfdRunState.Completed, $"the run completed ({run.CurrentState}: {run.Events[^1].Reason})");
        var water = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);
        Require(run.Section is null && run.Water == water && run.Op.AlphaDeg == 3 && Math.Abs(run.Op.Speed - 15 * DisciplinePresets.KnotsToMps) < 1e-9 && run.Op.HRef == 0.45,
            "it is the wing at the confirmed speed, angle, depth and water");
        Require(studio.UxState == StudioUxState.Complete && !studio.IsSolveRunning, $"Studio is done ({studio.UxState})");
        Require(studio.Viewport.Bundle?.Provenance.RunId == run.RunId && studio.Viewport.Bundle.Provenance.MeshHash == run.MeshHash, "the flow shown is this run's");
        VerdictWithLocalEstimate(studio, pump);
        Require(Gate(studio, StudioProofGateIds.P5) != StudioProofStatus.Clarifying, "the verdict's own count of met targets does not put P5 back: " + GateText(studio, StudioProofGateIds.P5));
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Met && Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Met, $"the solve and its flow are proved: {GateText(studio, StudioProofGateIds.P4)} | {GateText(studio, StudioProofGateIds.P5)} | table against plots: [{string.Join("; ", studio.PlotParityMismatches())}]");
        var turn = controller.ActiveSession.ReadStudioSession()!.Turns[^1];
        Require(turn.RunId == run.RunId && turn.Kind == "sim-result" && turn.ReceiptSummary!.Contains("lift coefficient 0.412", StringComparison.Ordinal) &&
            turn.ReceiptSummary.Contains("no cavitation", StringComparison.Ordinal), "the turn names the run, its result and what it leaves out: " + turn.ReceiptSummary);
        Require(studio.StreamEntries.All(e => StudioNarrativeBuilder.IsCopyClean(e.Summary, out _)), "the copy is clean");
        Require(studio.StreamEntries[^1].Summary == turn.ReceiptSummary, "the stream shows the same line: " + studio.StreamEntries[^1].Summary);
    });

    /// <summary>Ruling 409 D1: a count in the verdict supports that count alone, and no other number in the verdict.</summary>
    private static void CheckUnsupportedVerdictNumber() => With((controller, studio, pump, root) =>
    {
        SolveOnce(controller, studio, pump, root);
        VerdictWithLocalEstimate(studio, pump);
        var written = studio.LatestNarrative!;
        Require(Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Met, "P5 is met before the number is planted: " + GateText(studio, StudioProofGateIds.P5));
        // A count that no fact of the ledger rounds to, so only the words around the count itself could support it.
        var facts = StudioOrchestrator.BuildLedger(studio.LatestLocalEvaluation, studio.Viewport.Bundle, studio.LatestProofState);
        int met = Enumerable.Range(61, 39).First(n => facts.All(f => Math.Abs(Math.Abs(f.Value) - n) > 1));
        var counts = written.Counts with { Met = met };
        foreach (var (number, verdict) in new[] { ("97.31", written), (met.ToString(CultureInfo.InvariantCulture), written with { Counts = counts, QualitativeAndQuantitativeSummary = "The wing " + counts.MetWords + "." }) })
        {
            studio.PlantNarrative(verdict);
            Require(Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Met, "P5 is met with the count alone: " + GateText(studio, StudioProofGateIds.P5));
            studio.PlantNarrative(verdict with { QualitativeAndQuantitativeSummary = verdict.QualitativeAndQuantitativeSummary + " " + number + " strips separate." });
            Console.WriteLine("INFO planted " + number + ": " + GateText(studio, StudioProofGateIds.P5));
            Require(Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Clarifying && GateText(studio, StudioProofGateIds.P5).Contains("The verdict quotes " + number + ",", StringComparison.Ordinal),
                "the number " + number + ", which nothing supports, keeps P5 clarifying: " + GateText(studio, StudioProofGateIds.P5));
        }
    });

    /// <summary>Waits for the verdict as it is written again when the local estimate at the run's own point is there.</summary>
    private static void VerdictWithLocalEstimate(StudioWorkspaceView studio, Action<Func<bool>> pump)
    {
        bool Written() => studio.LatestNarrative?.QualitativeAndQuantitativeSummary.Contains(" are reported side by side ", StringComparison.Ordinal) == true;
        try
        {
            pump(Written);
            SettledProof(studio);   // the screens of the verdict write it once more
        }
        catch (Exception ex) when (!Written())
        {
            throw new InvalidOperationException("the verdict was never written again with the local estimate at the run's point, so P5 was not judged: " + studio.LatestNarrative?.QualitativeAndQuantitativeSummary, ex);
        }
    }

    private enum SampleEnd { Failure, Success, Stop }

    private static void CheckHeldSampler(SampleEnd end) => With((controller, studio, pump, root) =>
    {
        var snapshot = controller.ActiveSession.Snapshot();
        double halfSpan = Placement.TipOf(snapshot.Source).HalfSpanMeters;
        studio.LoadFlowBundle(StudioDesktopTests.BuildSampleFlowBundle(snapshot.SurfaceHash) with
        {
            FlowFieldSource = "postProcessing/flowField/1200: near, tip"
        });
        Require(studio.Viewport.Bundle is { FlowFieldSource: not null, Streamlines.Count: > 0 }, "the previous run has sampled streamlines");

        var solving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sampling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
        {
            OnSolveOutputs = dir => WriteFlow(dir, halfSpan),
            HoldSolve = solving,
            SampleFlowAsync = async (request, ct) =>
            {
                using var stop = ct.Register(() => release.TrySetResult());
                sampling.SetResult();
                await release.Task;
                if (ct.IsCancellationRequested) return new(-1, "", "", Cancelled: true, TimedOut: false, DurationMs: 10);
                if (end == SampleEnd.Failure) return new(1, "", "", false, false, 10);
                // Two uniform velocity boxes covering the seeds and wake, in the sampler's x y z Ux Uy Uz format.
                string folder = Directory.CreateDirectory(Path.Combine(request.CaseDirectory, "postProcessing", FlowFieldSampling.SampleObject, "500")).FullName;
                var rows = from x in new[] { -1, 0, 1, 2 } from y in new[] { 0, 1, 2 } from z in new[] { -1, 0, 1 } select $"{x} {y} {z} 7.7 0 0";
                foreach (string name in new[] { "near_U.xy", "tip_U.xy" }) File.WriteAllLines(Path.Combine(folder, name), rows);
                return new(0, "", "", false, false, 10);
            }
        };
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        var strip = studio.FindControl<TextBlock>("RunIterationText")!;
        try
        {
            pump(() => studio.IsLiveRunActive && strip.Text!.StartsWith("Iteration 500", StringComparison.Ordinal));
            var queued = new StudioInSituStreamer(new StudioStreamOptions(solver.LastCaseDirectory!)).Poll();
            solving.SetResult();
            pump(() => sampling.Task.IsCompleted && strip.Text!.Contains(CfdRunProgress.SamplingPhase, StringComparison.Ordinal));
            string? phase = strip.Text;
            studio.ApplyStreamFrame(queued); // A frame already posted when the monitor was cancelled.
            Require(strip.Text == phase && !studio.IsLiveRunActive, $"sampling owns the strip after a queued frame: {strip.Text}, monitor active: {studio.IsLiveRunActive}");
            if (end == SampleEnd.Failure)
            {
                pump(() => strip.Text != phase);
                Require(strip.Text!.Contains(CfdRunProgress.SamplingPhase, StringComparison.Ordinal), "elapsed sampling time advances: " + strip.Text);
            }
            Require(studio.IsSolveRunning && !studio.ActiveSolve.IsCompleted && studio.FindControl<Border>("LiveRunStrip")!.IsVisible &&
                studio.StreamEntries.All(e => e.Kind != "sim-result"), "sampling stays visible before any result");
            if (end == SampleEnd.Stop) Require(Wait(studio.ExecuteCommandAsync("/solve stop")).Succeeded, "stop reaches sampling");
            else release.SetResult();
            pump(() => studio.ActiveSolve.IsCompleted);
        }
        finally
        {
            solving.TrySetResult();
            release.TrySetResult();
            pump(() => studio.ActiveSolve.IsCompleted);
        }
        var run = controller.ReadCfdLedger().Runs.Single().Run;
        string receipt = studio.StreamEntries.Single(e => e.Kind == "sim-result").Summary;
        Require(run.CurrentState == CfdRunState.Completed && Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Met &&
            receipt.Contains("lift coefficient 0.412", StringComparison.Ordinal), "the force result stands: " + receipt);
        var bundle = studio.Viewport.Bundle;
        Require(!studio.IsSolveRunning && !studio.IsLiveRunActive && !studio.FindControl<Border>("LiveRunStrip")!.IsVisible &&
            bundle?.Provenance.RunId == run.RunId && !bundle.Provenance.IsInSituCheckpoint,
            "the final flow belongs to this run");
        if (end == SampleEnd.Success)
            Require(bundle is { FlowFieldSource: not null, Streamlines.Count: > 0 } && !receipt.Contains("sample failed", StringComparison.Ordinal), receipt);
        else
        {
            string reason = end == SampleEnd.Stop ? "was stopped before it finished" : "exited with code 1";
            Require(bundle is { FlowFieldSource: null, Streamlines.Count: 0 }, "no previous velocity field survives");
            Require(receipt.Split("Forces kept", StringSplitOptions.None).Length == 2 && receipt.Contains(reason, StringComparison.Ordinal) &&
                receipt.Contains("solve this point again", StringComparison.Ordinal), "one explanation and repair: " + receipt);
        }
    });

    private static void CheckTemperatureOnConfirm() => With((controller, studio, pump, root) =>
    {
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true));
        Require(Wait(studio.ExecuteCommandAsync("/solve --points 15kn@3deg --water fresh")).Succeeded, "fresh water is staged");
        var confirm = Wait(studio.ExecuteCommandAsync("/solve confirm --water-temp 18 --depth 45cm"));
        Require(confirm.Succeeded, confirm.ReceiptLine);
        pump(() => studio.ActiveSolve.IsCompleted);
        var run = controller.ReadCfdLedger().Runs.Single().Run;
        Require(run.Water == WaterTable.At(18, 0) && run.Op.HRef == 0.45, $"a temperature alone keeps fresh water: {run.Water}");
    });

    private static void CheckStop() => With((controller, studio, pump, root) =>
    {
        var solver = new GatedStagingSubstrate();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        pump(() => solver.Entered.Task.IsCompleted);
        Require(Wait(studio.ExecuteCommandAsync("/solve status")).ReceiptLine.Contains("running", StringComparison.Ordinal), "the status says it runs");
        // A picture of the running solve is shown while it runs, and goes with a run that has no result.
        var snap = controller.ActiveSession.Snapshot();
        double halfSpan = Placement.TipOf(snap.Source).HalfSpanMeters;
        WriteFlow(root, halfSpan);
        var picture = FlowArtifactExtractor.Extract(new FlowExtractionRequest(root, Guid.NewGuid().ToString("D"), snap.AcceptedId, snap.SurfaceHash,
            new string('a', 64), halfSpan, 7.717, 3, 1026, 1705, 0.45, 2, [new(0, "root"), new(1, "tip")], "v2512", "Spalart-Allmaras"));
        studio.ApplyStreamFrame(new StudioStreamFrame(1, 5400, "running", new FlowRunTelemetry("500", 500, new Dictionary<string, double>(),
            new Dictionary<string, double>(), 0.2, 0.01, null, null, null, null, null, null), picture, null, ""));
        Require(studio.Viewport.Bundle is not null, "the picture of iteration 500 is shown");
        Require(studio.FindControl<TextBlock>("RunIterationText")!.Text == "Iteration 500 · 90 min", "the time of a long run is in minutes");
        studio.FindControl<Button>("StopRunButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: the next line pumps until the solve itself has ended
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(solver.Cancelling.Task.IsCompleted, "the solver was told to stop, not only its monitor");
        Require(controller.ReadCfdLedger().Runs.Single().Run.CurrentState == CfdRunState.Cancelled, "the run is recorded as cancelled");
        Require(studio.UxState == StudioUxState.Candidate && studio.Viewport.Bundle is null, "no flow of it is left");
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Unstarted, "and no proof of it");
        Require(studio.StreamEntries[^1].Summary.Contains("Cancelled", StringComparison.OrdinalIgnoreCase), studio.StreamEntries[^1].Summary);
        Require(Wait(studio.ExecuteCommandAsync("/solve stop")).ReceiptLine == StudioCopy.SolveNothingToStop, "nothing is left to stop");
    });

    /// <summary>The strip and the picture follow the solver's files; a brief typed meanwhile keeps the screen, and the run keeps its Stop.</summary>
    private static void CheckFollowed() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { OnSolveOutputs = dir => WriteFlow(dir, halfSpan), HoldSolve = hold });
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        var strip = studio.FindControl<TextBlock>("RunIterationText")!;
        pump(() => strip.Text!.StartsWith("Iteration 500", StringComparison.Ordinal) && studio.Viewport.Bundle is not null);
        Require(studio.FindControl<TextBlock>("RunAeroTrendText")!.Text!.Contains("Cl 0.41", StringComparison.Ordinal) && studio.IsSolveRunning, "the solver's own coefficients, while it solves");
        Wait(studio.ExecuteCommandAsync("/grill"));
        Require(studio.UxState == StudioUxState.Grilling, $"a brief can be answered ({studio.UxState})");
        var until = DateTime.UtcNow.AddSeconds(1.5);
        pump(() => DateTime.UtcNow > until);   // the monitor reads once a second
        Require(studio.UxState == StudioUxState.Grilling && studio.FindControl<Border>("LiveRunStrip")!.IsVisible, $"the next reading does not take the screen ({studio.UxState}), and the run still has its Stop");
        hold.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(studio.UxState == StudioUxState.Grilling && !studio.FindControl<Border>("LiveRunStrip")!.IsVisible, $"nor does its end ({studio.UxState}); the strip goes with the run");
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Met && studio.Viewport.Bundle is { Provenance.IsInSituCheckpoint: false }, "the result is kept");
    });

    /// <summary>A second setup on the same foil is not proved by the first one's run; stopped, it shows the first one's flow, out of date after an edit.</summary>
    private static void CheckProofOfAnotherSetup() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) });
        Confirm(studio, Answer);
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Met, "the first run is proved");
        var first = studio.Viewport.Bundle!;
        Require(Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg")).Succeeded, "the foil is edited");
        var solver = new GatedStagingSubstrate();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Confirm(studio, Answer.Replace("15 kn", "20 kn", StringComparison.Ordinal));
        pump(() => solver.Entered.Task.IsCompleted);
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Unstarted && Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Unstarted, "the second is not, while it solves");
        int lines = studio.StreamEntries.Count;
        Wait(studio.ExecuteCommandAsync("/solve confirm"));
        Require(studio.StreamEntries.Count == lines + 1, "a typed confirm answers once");
        Wait(studio.ExecuteCommandAsync("/solve stop"));
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(studio.Viewport.Bundle == first && studio.UxState == StudioUxState.Stale && studio.Viewport.IsFlowStale, $"the flow of the wing before the edit is shown as out of date ({studio.UxState})");
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Unstarted, "and the stopped run proves nothing");
    });

    /// <summary>Closing the window stops every run. A point that ends at that moment is not followed by the next.</summary>
    /// <summary>CFD-TEST-REAL-SOLVER: a controller made in this harness without a stub refuses to build a solver, by name, and a
    /// confirm through it starts nothing.</summary>
    private static void CheckHarnessDefault()
    {
        if (NoRealSolverFactory.LiveRunsAllowed) return;
        using var controller = new WorkbenchController();
        Require(controller.CfdSubstrateFactory is NoRealSolverFactory, $"the harness default is {controller.CfdSubstrateFactory.GetType().Name}");
        var thrown = Record(() => controller.CfdSubstrateFactory.Create());
        Require(thrown is InvalidOperationException { Message: NoRealSolverFactory.Message }, "a forgotten stub fails by name: " + thrown?.Message);
    }

    private static Exception? Record(Action action)
    {
        try { action(); return null; }
        catch (Exception ex) { return ex; }
    }

    private static void CheckStopAllRuns() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        Task? stopping = null;
        // The run is past its last wait, so it completes whatever the stop says.
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { OnSolveOutputs = dir => { WriteFlow(dir, halfSpan); } });
        Require(Confirm(studio, TwoPoints, "/solve --points 2").Succeeded, "the run starts");
        studio.OnStatusReported += _ => stopping ??= controller.StopCfdRunsAsync();   // the first point's result is said
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(stopping is not null && controller.ReadCfdLedger().Runs.Count == 1, $"the second point does not start ({controller.ReadCfdLedger().Runs.Count} runs)");
    });

    /// <summary>Ruling 333 D1 on the typed path: 28 knots is asked again by name and the flag is staged, not set; run as typed, the flag
    /// shows the call-out before the confirm, and only then does a run start.</summary>
    private static void CheckSpeedPolicy() => With((controller, studio, pump, _) =>
    {
        var solver = new GatedStagingSubstrate();
        var factory = new StubSubstrateFactory(solver);
        controller.CfdSubstrateFactory = factory;
        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "the setup opens");
        string said = Wait(studio.ExecuteCommandAsync("28 kn at 3 degrees, 45 cm deep, salt water at 15 C, as an experiment")).ReceiptLine;
        Require(said.Contains("28 knots", StringComparison.Ordinal) && studio.ActiveSimReqStep is { Ready: false }, "28 knots is refused by name: " + said);
        Require(studio.CommandInput.Text == "/solve --experiment", "the flag is staged in the command line: " + studio.CommandInput.Text);
        Require(!Wait(studio.ConfirmSimReqSetupAsync()).Succeeded && factory.CreateCalls == 0, "words do not set it: nothing starts");

        said = Wait(studio.ExecuteCommandAsync(studio.CommandInput.Text)).ReceiptLine;
        var card = studio.FindControl<StackPanel>("Stage2DefaultsPanel")!.Children.OfType<TextBlock>().Select(t => t.Text ?? "");
        Require(studio.ActiveSimReqStep is { Ready: true } && said.Contains("25.5 knots", StringComparison.Ordinal), "the typed flag keeps the answers and says the call-out: " + said);
        Require(card.Any(t => t.Contains("25.5 knots", StringComparison.Ordinal)), "the setup card shows it before the confirm");
        Require(factory.CreateCalls == 0, "and nothing has started yet");
        var confirm = Wait(studio.ConfirmSimReqSetupAsync());
        Require(confirm.Succeeded && confirm.ReceiptLine.Contains("28 knots at 3.0°", StringComparison.Ordinal) && confirm.ReceiptLine.Contains("25.5 knots", StringComparison.Ordinal),
            "confirmed, it runs 28 knots and says the call-out again: " + confirm.ReceiptLine);
        pump(() => solver.Entered.Task.IsCompleted);
        Wait(studio.ExecuteCommandAsync("/solve stop"));
        pump(() => studio.ActiveSolve.IsCompleted);
    });

    /// <summary>Item 7 (US-5, P4): a stubbed 3-point solve shows each point, lets one be picked, and P4 and P5 keep every point's run and flow.</summary>
    private static void CheckThreePoints() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) });
        Require(Confirm(studio, "15, 20 and 25 kn at 3 degrees, 45 cm deep, salt water at 15 C").Succeeded, "the run starts");
        pump(() => studio.ActiveSolve.IsCompleted);

        var runs = controller.ReadCfdLedger().Runs.Select(r => r.Run).ToArray();
        Require(runs.Length == 3 && runs.All(r => r.CurrentState == CfdRunState.Completed), $"three runs completed ({runs.Length})");
        Require(string.Join(",", runs.Select(r => (r.Op.Speed / DisciplinePresets.KnotsToMps).ToString("0.#", CultureInfo.InvariantCulture))) == "15,20,25", "at the stated speeds, in order");
        var facts = controller.ActiveSession.ReadStudioSession()!.ProofFacts;
        foreach (string gate in new[] { StudioProofGateIds.P4, StudioProofGateIds.P5 })
        {
            var kept = facts.Where(f => f.GateId == gate && f.RunId is not null).ToArray();
            Require(kept.Select(f => f.RunId).SequenceEqual(runs.Select(r => r.RunId)) && kept.All(f => f.BundleHash is not null && f.Status == StudioProofStatus.Met),
                $"{gate} keeps each point's run and flow: {string.Join(",", kept.Select(f => f.RunId?[..8]))}");
        }
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Met, "the solve is proved");

        var panel = studio.FindControl<StackPanel>("SolvedPointsPanel")!;
        ToggleButton[] Chips() => panel.Children.OfType<ToggleButton>().ToArray();
        Require(panel.IsVisible && Chips().Length == 3 && studio.SolvedPointRunIds.SequenceEqual(runs.Select(r => r.RunId)), $"a chip for each point ({Chips().Length})");
        Require(studio.Viewport.Bundle?.Provenance.RunId == runs[2].RunId && Chips()[2].IsChecked == true, "the last point is shown");
        Chips()[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: the chip loads its flow in the handler
        Require(studio.Viewport.Bundle?.Provenance.RunId == runs[0].RunId && Chips()[0].IsChecked == true && Chips()[2].IsChecked != true, "the picked point is shown");
        foreach (var run in runs)
            Require(Directory.GetFiles(Path.Combine(root, "runs", run.RunKey, StudioFlowStore.FolderName), "*" + FlowArtifactExtractor.BundleExtension).Length == 1,
                "each point's flow is written with its run");
    });

    /// <summary>Item 8 (FR-090, D6): the flow is written inside the run's folder, outside its mesh and field folders, and a foil opened again
    /// (a new window, as after a restart) shows the flow of its newest converged run.</summary>
    private static void CheckReopen() => With((controller, studio, pump, root) =>
    {
        var (project, runsRoot, runFolder) = SolveAndSave(controller, studio, pump, root, Answer);
        var run = controller.ReadCfdLedger().Runs.Single().Run;
        Require(Directory.GetFiles(Path.Combine(runFolder, "runs", run.RunKey, StudioFlowStore.FolderName), "*" + FlowArtifactExtractor.BundleExtension).Length == 1,
            "the flow is written with its run");
        Reopened(project, runsRoot, pump, (_, reopened) =>
            Require(reopened.Viewport.Bundle!.Provenance.RunId == run.RunId && !reopened.Viewport.IsFlowStale && reopened.UxState == StudioUxState.Complete,
                $"the reopened foil shows its run's flow ({reopened.UxState})"));
    });

    /// <summary>Ruling 336 (7): a reopened two-point setup names the point shown (speed, trim, run) and says one other point has a result not shown.</summary>
    private static void CheckReopenNamesThePoint() => With((controller, studio, pump, root) =>
    {
        var (project, runsRoot, _) = SolveAndSave(controller, studio, pump, root, "15 and 20 kn at 3 degrees, 45 cm deep, salt water at 15 C");
        var runs = controller.ReadCfdLedger().Runs.Select(r => r.Run).ToArray();
        Require(runs.Length == 2, "two runs");
        Reopened(project, runsRoot, pump, (_, reopened) =>
        {
            var note = reopened.FindControl<TextBlock>("ShownPointText");
            string said = note?.IsVisible == true ? note.Text ?? "" : "";
            Require(reopened.Viewport.Bundle!.Provenance.RunId == runs[1].RunId, "the newest point is shown");
            Require(said == $"Shown: 20 knots at 3.0°, run {runs[1].RunId[..8]}. 1 other point of this setup has a result not shown.", "the view names it: '" + said + "'");
        });
    });

    /// <summary>Ruling 336 (2): an experiment's runs are recorded as one, and a new /solve starts without the flag.</summary>
    private static void CheckExperimentRecorded() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) });
        Require(Confirm(studio, "26 kn at 3 degrees, 45 cm deep, salt water at 15 C", StudioSolvePlan.ExperimentCommand).Succeeded, "the experiment starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        var run = controller.ReadCfdLedger().Runs.Single().Run;
        var record = controller.ActiveSession.ReadStudioSession()!;
        var turn = record.Turns.LastOrDefault(t => t.RunId == run.RunId);
        Require(turn is not null && StudioRecords.JoinChunks(turn.BodyLines) == StudioSolvePlan.ExperimentCommand,
            "the run's record says it was an experiment: " + (turn is null ? "no turn" : StudioRecords.JoinChunks(turn.BodyLines)));
        Require(turn!.SimReqId is { } setup && record.SimReqs.Any(s => s.SimReqId == setup && s.ConfirmedByUser), "and names its confirmed setup");

        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "a new setup opens");
        string said = Wait(studio.ExecuteCommandAsync("26 kn at 3 degrees, 45 cm deep, salt water at 15 C")).ReceiptLine;
        Require(studio.ActiveSimReqStep is { Ready: false } && said.Contains("26 knots", StringComparison.Ordinal), "a new /solve starts without the flag: " + said);
    });

    /// <summary>Solves an answer on the stub solver in a run folder of the check's own, then saves the foil.</summary>
    private static (string Project, string RunsRoot, string RunFolder) SolveAndSave(WorkbenchController controller, StudioWorkspaceView studio, Action<Func<bool>> pump,
        string root, string answer)
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        string runsRoot = Path.Combine(root, "cfd-runs"), runFolder = Path.Combine(runsRoot, "20261215T000000Z-0000t1t1");
        controller.FlowRunsRoot = runsRoot;
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(runFolder, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) });
        Require(Confirm(studio, answer).Succeeded, "the run starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        string project = Path.Combine(root, "solved.cfdw.json");
        Require(Wait(controller.SaveAsync(project)).Code == "OK", "the solved foil is saved");
        return (project, runsRoot, runFolder);
    }

    /// <summary>Opens the saved foil again in a new controller and window, as after a restart, and waits for its flow.</summary>
    private static void Reopened(string project, string runsRoot, Action<Func<bool>> pump, Action<WorkbenchController, StudioWorkspaceView> body)
    {
        using var again = new WorkbenchController { FlowRunsRoot = runsRoot, CfdSubstrateFactory = new ThrowingSubstrateFactory() };
        var reopened = new StudioWorkspaceView();
        var window = new Window { Width = 1440, Height = 900, Content = reopened };
        try
        {
            window.Show();
            Require(Wait(again.OpenAsync(project)) is OpenOutcome.Opened, "the foil opens again");
            reopened.BindController(again);
            pump(() => reopened.Viewport.Bundle is not null);
            body(again, reopened);
        }
        finally { window.Close(); }
    }

    /// <summary>Item 10 (US-7c): clicking a flow hotspot opens its tip with the pin's station in the foil file and puts its suggested command
    /// in the command line; nothing runs and the foil is unchanged.</summary>
    private static void CheckHotspotStages() => With((controller, studio, pump, _) =>
    {
        string hash = controller.Inspection!.Authored.Binding.SurfaceHash!;
        studio.LoadFlowBundle(StudioDesktopTests.BuildSampleFlowBundle(hash));
        studio.SetRightSurface(StudioRightSurface.Flow3D);
        pump(() => studio.Viewport.Bounds.Width > 0);
        var viewport = studio.Viewport;
        var at = viewport.GetProjectedHotspotCenter("pin-shear", viewport.Bounds.Size) ?? throw new InvalidOperationException("the pin is drawn");
        int turns = studio.StreamEntries.Count;
        studio.CommandInput.Text = "";
        var props = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        viewport.RaiseEvent(new PointerPressedEventArgs(viewport, new Pointer(7, PointerType.Mouse, true), viewport, at, 10, props, KeyModifiers.None, 1));
        Dispatcher.UIThread.RunJobs();

        var card = studio.FindControl<Border>("HotspotTipCard")!;
        string tip = string.Join(" | ", card.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text));
        Require(card.IsVisible && tip.Contains("Station in the foil file: at 85 %", StringComparison.Ordinal), "the tip names the pin's station: " + tip);
        Require(tip.Contains("/edit washout -0.6deg", StringComparison.Ordinal), "the tip names the command: " + tip);
        Require(studio.CommandInput.Text == "/edit washout -0.6deg", "the pin's command is staged in the command line: '" + studio.CommandInput.Text + "'");
        Require(studio.StreamEntries.Count == turns && controller.Inspection!.Authored.Binding.SurfaceHash == hash, "nothing ran");

        viewport.RaiseEvent(new PointerPressedEventArgs(viewport, new Pointer(7, PointerType.Mouse, true), viewport, at, 20, props, KeyModifiers.None, 1));
        Dispatcher.UIThread.RunJobs();
        Require(!card.IsVisible, "clicking the pin again closes its tip");
    });

    /// <summary>FR-089: a held load finds its angle with the lattice, about a second a point. The confirm returns to the window before the
    /// plan is made, and a second confirm meanwhile is refused as busy.</summary>
    private static void CheckPlanOffTheWindowThread() => With((controller, studio, pump, _) =>
    {
        var solver = new GatedStagingSubstrate();
        var factory = new StubSubstrateFactory(solver);
        controller.CfdSubstrateFactory = factory;
        Require(Wait(studio.ExecuteCommandAsync("/solve --points 2")).Succeeded, "the setup opens");
        Wait(studio.ExecuteCommandAsync("15 and 20 kn holding 90 kg, 45 cm deep, salt water at 15 C"));
        Require(studio.ActiveSimReqStep is { Ready: true }, "two held-load points are set up: " + studio.ActiveSimReqStep?.NextQuestion);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var confirming = studio.ConfirmSimReqSetupAsync();
        long returnedMs = clock.ElapsedMilliseconds;
        Require(!confirming.IsCompleted, $"the confirm returned to the window before its plan was made ({returnedMs} ms)");
        Require(Wait(studio.ConfirmSimReqSetupAsync()).ReceiptLine == StudioCopy.SolveAlreadyRunning, "a second confirm meanwhile is refused");
        var confirmed = Wait(confirming);
        Console.WriteLine($"MARGIN StudioSolve_HeldLoadPlan returned_ms={returnedMs} planned_ms={clock.ElapsedMilliseconds}");
        Require(confirmed.Succeeded && factory.CreateCalls == 1, "then the run starts: " + confirmed.ReceiptLine);
        pump(() => solver.Entered.Task.IsCompleted);
        Wait(studio.ExecuteCommandAsync("/solve stop"));
        pump(() => studio.ActiveSolve.IsCompleted);
    });

    /// <summary>Item 11 (US-8a): a verdict's next action puts its command in the command line and runs nothing; the solve's says how long a point takes.</summary>
    private static void CheckVerdictStages() => With((controller, studio, pump, _) =>
    {
        var panel = studio.FindControl<StackPanel>("VerdictActionsPanel")!;
        studio.SetRightSurface(StudioRightSurface.Verdict);
        pump(() => panel.Children.Count > 0);
        var solveRow = panel.Children.OfType<Border>().FirstOrDefault(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "/solve"));
        Require(solveRow is not null, "the verdict offers a solve");
        string rowText = string.Join(" ", solveRow!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Require(rowText.Contains(SolveTimeEstimate.Words + " a point", StringComparison.Ordinal) && !rowText.Contains("several minutes", StringComparison.Ordinal),
            "the solve says how long it takes: " + rowText);
        foreach (var row in panel.Children.OfType<Border>().ToArray())
        {
            string command = row.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text?.StartsWith('/') == true).Text!;
            string hash = controller.ActiveSession.Snapshot().SurfaceHash;
            int lines = studio.StreamEntries.Count;
            var ux = studio.UxState;
            studio.CommandInput.Text = "";
            row.GetLogicalDescendants().OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: staging is synchronous in the handler
            Dispatcher.UIThread.RunJobs();
            Require(studio.CommandInput.Text == command, $"{command} is staged in the command line: '{studio.CommandInput.Text}'");
            Require(controller.ActiveSession.Snapshot().SurfaceHash == hash && studio.StreamEntries.Count == lines && studio.UxState == ux && studio.ActiveSimReqStep is null,
                command + " did not run");
        }
    });

    private static void CheckFailed() => With((controller, studio, pump, _) =>
    {
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        string said = studio.StreamEntries[^1].Summary;
        Require(controller.ReadCfdLedger().Runs.Single().Run.CurrentState == CfdRunState.Failed, "the run is recorded as failed");
        Require(said.Contains("no result to use", StringComparison.Ordinal) || said.Contains(StudioCopy.SolveSeeRunArea, StringComparison.Ordinal), "the failure is said: " + said);
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Refused, "the solve gate is not met");
        Require(studio.UxState == StudioUxState.Candidate, $"Studio does not show a finished run ({studio.UxState})");
    });

    /// <summary>Ruling 372 (WarmWaterBase): points above WarmWaterBase (25 kn fresh 25 C) and angles outside [-4°, +10°] (-5°, 12°) are refused at
    /// the setup step with COPY-1554 / COPY-1555 and no flag staged; WarmWaterBase corners (25 kn 24.5 C fresh +10°) confirm with zero 'never above 6°' copy.</summary>
    private static void CheckSpeedTooFastForTheWater() => With((controller, studio, pump, _) =>
    {
        var factory = new StubSubstrateFactory(new StagingStubSubstrate());
        controller.CfdSubstrateFactory = factory;
        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "the setup opens");
        string said = Wait(studio.ExecuteCommandAsync("25 kn at 3 degrees, 45 cm deep, fresh water at 25 C")).ReceiptLine;
        Require(said.Contains("checked envelope", StringComparison.Ordinal) && said.Contains("24.74 knots", StringComparison.Ordinal)
            && studio.ActiveSimReqStep is { Ready: false, StagedCommand: null }, "refused at the setup step with COPY-1554: " + said);
        Require(studio.CommandInput.Text != StudioSolvePlan.ExperimentCommand, "no flag is staged: it would not help");
        Require(!Wait(studio.ConfirmSimReqSetupAsync()).Succeeded && factory.CreateCalls == 0 && controller.ReadCfdLedger().Runs.Count == 0, "a confirm starts nothing");

        foreach (string badAngle in new[] { "15 kn at 12 degrees, 45 cm deep, salt water at 20 C", "15 kn at -5 degrees, 45 cm deep, salt water at 20 C" })
        {
            Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "reopen setup");
            string angleSaid = Wait(studio.ExecuteCommandAsync(badAngle)).ReceiptLine;
            Require(angleSaid.Contains("-4° to 10°", StringComparison.Ordinal) && studio.ActiveSimReqStep is { Ready: false, StagedCommand: null },
                $"out-of-range angle refused with COPY-1555 ({badAngle}): {angleSaid}");
            Require(!Wait(studio.ConfirmSimReqSetupAsync()).Succeeded && factory.CreateCalls == 0, "confirm starts nothing for bad angle");
        }

        // WarmWaterBase worst corner (25 kn 24.5 C fresh +10°) confirms and emits zero 'never above 6°' copy.
        var confirm = Confirm(studio, "25 kn at 10 degrees, 45 cm deep, fresh water at 24.5 C");
        Require(confirm.Succeeded && !confirm.ReceiptLine.Contains("never above 6°", StringComparison.Ordinal)
            && confirm.ReceiptLine.Contains("example and tapered wings", StringComparison.Ordinal),
            "WarmWaterBase worst corner confirms cleanly without 'never above 6°': " + confirm.ReceiptLine);
        pump(() => studio.ActiveSolve.IsCompleted);
    });

    /// <summary>FR-172: the window reads --water, --water-temp and --depth as the console does, so the same /solve makes the same setup
    /// (fresh water at 18 C, 0.45 m deep) and echoes it with units and what the depth is for; an invalid value is refused by name and starts
    /// nothing; an out-of-envelope point stays refused after the flags answer the water.</summary>
    private static void CheckWaterFlagsParity() => With((controller, studio, _, _) =>
    {
        var factory = new StubSubstrateFactory(new StagingStubSubstrate());
        controller.CfdSubstrateFactory = factory;
        var said = Wait(studio.ExecuteCommandAsync("/solve --points 15kn@3deg --water fresh --water-temp 18 --depth 45cm"));
        Require(said.Succeeded && studio.ActiveSimReqStep is { Ready: true } step, "the flags answer the setup: " + said.ReceiptLine);
        var draft = studio.ActiveSimReqStep!.Draft;
        // The console's setup of the same command: its parser, then the shared answer (StudioSolveConsole.Setup).
        var console = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --points 15kn@3deg --water fresh --water-temp 18 --depth 45cm").Command!;
        var expected = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", draft.SurfaceHash, console.PointCount, console.PressureArm, console.Experiment, console.Points).Draft,
            StudioSolvePlan.WaterAnswer(console.Fresh ?? false, console.WaterTempC ?? 15, console.DepthMeters, depthUnknownWhenUnstated: true)!).Draft;
        Require(draft.WaterKind == expected.WaterKind && draft.WaterTemp == expected.WaterTemp && draft.Depth == expected.Depth && !draft.DepthUnknown,
            $"the window's water and depth are the console's ({draft.WaterKind} {draft.WaterTemp} {draft.Depth} vs {expected.WaterKind} {expected.WaterTemp} {expected.Depth})");
        Require(draft.WaterKind is not null && draft.WaterKind != "ittc_seawater" && draft.WaterTemp is { } t && t.TryToCelsius(out double c) && c == 18 && draft.Depth is not null,
            $"fresh water at 18 C with a depth: {draft.WaterKind} {draft.WaterTemp} {draft.Depth}");
        Require(said.ReceiptLine.Contains("From the command: fresh water at 18 °C; depth 0.45 m, used for the cavitation check", StringComparison.Ordinal),
            "the receipt echoes the water, its temperature and the depth with units: " + said.ReceiptLine);

        foreach (var (bad, reason) in new[] { ("--water brackish", "--water must be salt or fresh."), ("--water-temp NaN", "--water-temp takes a temperature"),
                     ("--depth 0cm", "--depth takes a depth below the surface"), ("--depth", "Missing value after '--depth'.") })
        {
            var refused = Wait(studio.ExecuteCommandAsync("/solve --points 15kn@3deg " + bad));
            Require(!refused.Succeeded && refused.ReceiptLine.Contains(reason, StringComparison.Ordinal), $"{bad} is refused by name: {refused.ReceiptLine}");
        }
        // The WarmWaterBase envelope reads the water the flags gave: 25 kn 25 C salt and 25 kn 24.5 C fresh +10° are ready; 25 kn 25 C fresh is refused with COPY-1554.
        var warmOk = Wait(studio.ExecuteCommandAsync("/solve --points 25kn@10deg --water fresh --water-temp 24.5 --depth 45cm"));
        Require(warmOk.Succeeded && studio.ActiveSimReqStep is { Ready: true }, "WarmWaterBase corner ready via flags: " + warmOk.ReceiptLine);
        var saltOk = Wait(studio.ExecuteCommandAsync("/solve --points 25kn@3deg --water salt --water-temp 25 --depth 45cm"));
        Require(saltOk.Succeeded && studio.ActiveSimReqStep is { Ready: true }, "R1 corner ready via flags: " + saltOk.ReceiptLine);
        var warm = Wait(studio.ExecuteCommandAsync("/solve --points 25kn@3deg --water fresh --water-temp 25 --depth 45cm"));
        Require(warm.ReceiptLine.Contains("24.74 knots", StringComparison.Ordinal) && studio.ActiveSimReqStep is { Ready: false },
            "WarmWaterBase refuses 25 kn fresh 25 C via flags: " + warm.ReceiptLine);
        Require(!Wait(studio.ConfirmSimReqSetupAsync()).Succeeded && factory.CreateCalls == 0 && controller.ReadCfdLedger().Runs.Count == 0, "no invalid launch");
    });

    /// <summary>Ruling 344: a runs root OpenFOAM cannot name is refused at the confirm, by the character and the folder, saying where the
    /// folder is set; nothing is trimmed or staged and no run starts.</summary>
    private static void CheckRunsRootWithAQuote() => With((controller, studio, _, root) =>
    {
        if (!OperatingSystem.IsWindows()) return;
        var store = new CfdWorkbench.Analysis.SolverSetup.SetupFactStore(Path.Combine(root, "setup"));
        store.Append(CfdWorkbench.Core.SolverSetup.SetupFactEnvelope.ForSurvey(QualifiedSurvey()));
        string runs = Path.Combine(root, "O'Brien", "cfd-runs");
        controller.CfdSubstrateFactory = new LocalCfdRunSubstrateFactory(store, runs, StudioSolveTests.NoSuchDistro);
        var confirm = Confirm(studio, Answer);
        Require(!confirm.Succeeded && confirm.ReceiptLine == RunSetupRefusals.RunsFolderRefusal(runs, RunsFolderChoice.ProductRoot),
            "refused by the character and the folder: " + confirm.ReceiptLine);
        Require(!studio.IsSolveRunning && controller.ReadCfdLedger().Runs.Count == 0 && !Directory.Exists(runs), "nothing started or staged");
        // Ruling 345 item 4: the setup may be stamped confirmed, but nothing in the stream or the proof ledger reads as started.
        Require(!studio.StreamEntries.Any(e => e.Summary.Contains("started", StringComparison.OrdinalIgnoreCase)),
            "no stream entry says started: " + string.Join(" | ", studio.StreamEntries.Select(e => e.Summary)));
        Require(Gate(studio, StudioProofGateIds.P4) is null or StudioProofStatus.Unstarted, $"the solve gate is not started: {Gate(studio, StudioProofGateIds.P4)}");
    });

    /// <summary>A distro no computer has: a refusal check that builds the product factory names it, so with the refusal removed (a
    /// red-first run) the run fails at the first WSL call and never solves (class REFUSAL-CHECK-REACHES-REAL-SOLVER).</summary>
    internal const string NoSuchDistro = "cfdw-no-such-distro-t8";

    /// <summary>A survey that qualifies <see cref="NoSuchDistro"/> as a WSL 2 distro.</summary>
    internal static CfdWorkbench.Core.SolverSetup.HostSurveyFact QualifiedSurvey() => new("survey-t", DateTimeOffset.UnixEpoch,
        CfdWorkbench.Core.SolverSetup.SetupOs.Windows, "Windows 11", 28000, CfdWorkbench.Core.SolverSetup.SetupArch.Arm64, null, false, true, true, true, 2,
        [new CfdWorkbench.Core.SolverSetup.WslDistroInfo(StudioSolveTests.NoSuchDistro, "Stopped", 2, false)], [], null, null, null, 1);

    private static void CheckRefusedSetup() => With((controller, studio, _, _) =>
    {
        var factory = new StubSubstrateFactory(new StagingStubSubstrate());
        controller.CfdSubstrateFactory = factory;
        var gpu = Confirm(studio, Answer, "/solve --arm gpu");
        Require(!gpu.Succeeded && gpu.ReceiptLine.Contains("/solve --arm cpu", StringComparison.Ordinal), "the graphics card is refused with the way on: " + gpu.ReceiptLine);
        Require(factory.CreateCalls == 0 && !studio.IsSolveRunning && controller.ReadCfdLedger().Runs.Count == 0, "nothing started");
        Require(Gate(studio, StudioProofGateIds.P3) != StudioProofStatus.Met, "and the setup is not confirmed");
    });

    private static void CheckEditedBetweenPoints() => With((controller, studio, pump, _) =>
    {
        var solver = new GatedStagingSubstrate();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Confirm(studio, TwoPoints, "/solve --points 2").Succeeded, "the run starts");
        Require(studio.StreamEntries.Any(e => e.Summary.Contains("Point 2 of 2", StringComparison.Ordinal)), "it has two points");
        pump(() => solver.Entered.Task.IsCompleted);
        Require(Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg")).Succeeded, "the foil can be edited while a run solves");
        solver.Release.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(controller.ReadCfdLedger().Runs.Count == 1, "the second point is not a run of another wing");
        Require(studio.StreamEntries[^1].Summary.Contains("changed since", StringComparison.Ordinal), "and Studio says why: " + studio.StreamEntries[^1].Summary);
    });

    private static void CheckBusy() => With((controller, studio, pump, _) =>
    {
        var solver = new GatedStagingSubstrate();
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        pump(() => solver.Entered.Task.IsCompleted);
        foreach (string again in new[] { "/solve", "/solve confirm" })
            Require(Wait(studio.ExecuteCommandAsync(again)) is { Succeeded: false } refused && refused.ReceiptLine == StudioCopy.SolveAlreadyRunning, again + " is refused while one runs");
        var area = new RunWorkspaceView();
        area.Bind(controller, true);
        area.FindControl<Button>("RunButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // settle-only: the refusal is set before the handler's first await
        Require(area.FindControl<TextBlock>("RunRefusalText")!.Text == RunCopy.AlreadyRunning, "the Run area starts none beside it");
        Wait(studio.ExecuteCommandAsync("/solve stop"));
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(controller.ReadCfdLedger().Runs.Count == 1, "one run in all");

        // The other way round: Studio cannot stop a run of the Run area, so it says where to.
        solver = new GatedStagingSubstrate();
        var other = controller.RunCfdCaseAsync(solver, CfdCaseKind.Section);
        pump(() => solver.Entered.Task.IsCompleted);
        Require(Confirm(studio, Answer) is { Succeeded: false } elsewhere && elsewhere.ReceiptLine == StudioCopy.SolveRunningElsewhere, "Studio says where the other run is stopped");
        Wait(controller.StopCfdRunsAsync());
        Wait(other);
    });

    /// <summary>
    /// The whole path on this computer's solver, from typed commands: one run stopped while its 16 ranks solve, then one to its end. The
    /// environment gives the speed (CFDW_LIVE_STUDIO_KNOTS, 30 by default) and the command line's Cl and Cd at the same conditions
    /// (CFDW_LIVE_STUDIO_CL, _CD), which the run must repeat within 2e-4 and 3e-5: it is the same case.
    /// </summary>
    private static void CheckLive() => With((controller, studio, _, _) =>
    {
        string Setting(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;
        string answer = Setting("CFDW_LIVE_STUDIO_KNOTS", "30") + " kn at 3 degrees, 45 cm deep, salt water at 15 C";
        var strip = studio.FindControl<TextBlock>("RunIterationText")!;
        double slowestMs = 0;
        string printed = "";
        void Follow(Func<bool> done, TimeSpan limit, string failure)
        {
            var deadline = DateTime.UtcNow + limit;
            while (!done())
            {
                Require(DateTime.UtcNow < deadline, failure);
                var turn = System.Diagnostics.Stopwatch.StartNew();
                Dispatcher.UIThread.RunJobs();
                slowestMs = Math.Max(slowestMs, turn.Elapsed.TotalMilliseconds);
                string state = strip.Text ?? "", key = state.StartsWith("Iteration ", StringComparison.Ordinal) ? "Iteration" : state.Split(" · ").ElementAtOrDefault(1) ?? "";
                if (key != printed) Console.WriteLine("LIVE-STUDIO " + state);
                printed = key;
                Thread.Sleep(50);
            }
        }

        string solve = double.Parse(Setting("CFDW_LIVE_STUDIO_KNOTS", "30"), CultureInfo.InvariantCulture) > StudioSolvePlan.MaxPlainKnots ? StudioSolvePlan.ExperimentCommand : "/solve";
        Require(Confirm(studio, answer, solve).Succeeded, studio.StreamEntries[^1].Summary);
        Follow(() => (strip.Text ?? "").StartsWith("Iteration ", StringComparison.Ordinal), TimeSpan.FromMinutes(30), "no iteration within 30 minutes");
        int solving = RunFromProductTests.SolverProcesses();
        Require(solving >= 16, $"positive control: 16 ranks solve before the stop (saw {solving})");
        Wait(studio.ExecuteCommandAsync("/solve stop"));
        Follow(() => studio.ActiveSolve.IsCompleted, TimeSpan.FromSeconds(60), "the stop did not end the run within 60 s");
        Require(RunFromProductTests.SolverProcesses() == 0, "no solver process is left after the stop");
        Require(controller.ReadCfdLedger().Runs.Single().Run.CurrentState == CfdRunState.Cancelled, "the stopped run is recorded as cancelled");
        Console.WriteLine("LIVE-STUDIO stopped: " + studio.StreamEntries[^1].Summary);

        Require(Confirm(studio, answer, solve).Succeeded, studio.StreamEntries[^1].Summary);
        bool pictured = false;
        Follow(() =>
        {
            pictured |= studio.IsSolveRunning && studio.Viewport.Bundle is not null;
            return studio.ActiveSolve.IsCompleted;
        }, TimeSpan.FromHours(6), "no end within 6 hours");
        var run = controller.ReadCfdLedger().Runs[^1].Run;
        var flow = studio.Viewport.Bundle;
        Console.WriteLine("LIVE-STUDIO result: " + studio.StreamEntries[^1].Summary);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"LIVE-STUDIO run={run.RunId} key={run.RunKey} state={run.CurrentState} yPlusP95={run.MeshGate?.YPlusP95:0.###} yPlusMax={run.MeshGate?.YPlusMax:0.###} cells={run.Resources.Cells} wallMs={run.Resources.WallMs:0} cl={run.ResidualSummary?.ClWindowMean:0.000000} cd={run.ResidualSummary?.CdWindowMean:0.00000000} pictureWhileSolving={pictured} pins={string.Join(",", flow?.HotspotPins.Select(h => h.Kind) ?? [])} minCp={flow?.SurfaceSamples.Min(s => s.Cp):0.000} slowestUiMs={slowestMs:0}"));
        Require(run.CurrentState == CfdRunState.Completed && run.MeshGate is { Passed: true }, $"the run completes on a mesh that passes ({run.Events[^1].Reason})");
        Require(flow is not null && flow.Provenance.RunId == run.RunId && studio.UxState == StudioUxState.Complete, "its flow is shown");
        Require(Gate(studio, StudioProofGateIds.P4) == StudioProofStatus.Met && Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Met, "its proof is recorded");
        if (Setting("CFDW_LIVE_STUDIO_CL", "") is { Length: > 0 } cl && Setting("CFDW_LIVE_STUDIO_CD", "") is { Length: > 0 } cd)
        {
            double clOff = Math.Abs(run.ResidualSummary!.ClWindowMean - double.Parse(cl, CultureInfo.InvariantCulture)),
                cdOff = Math.Abs(run.ResidualSummary.CdWindowMean - double.Parse(cd, CultureInfo.InvariantCulture));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"LIVE-STUDIO off the command line by {clOff:0.0e+00} in Cl and {cdOff:0.0e+00} in Cd"));
            Require(clOff <= 2e-4 && cdOff <= 3e-5, "the command line's coefficients");
        }
    });

    /// <summary>
    /// Ruling 335: a live check stages its runs under CFDW_LIVE_RUNS_ROOT when set, else under a fresh folder of the check's own, never under
    /// the user's runs folder, which retention trims at the start of each run. Without a live solver, the check asserts the root the live path
    /// uses; and the product's controller reads flow from the root its factory stages under.
    /// </summary>
    private static void CheckLiveRunsRoot()
    {
        string scratch = TestTemp.NewDirectory("studio-live-root-");
        string? before = Environment.GetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT");
        string users = Path.GetFullPath(LocalCfdRunSubstrateFactory.DefaultRunsRoot());
        try
        {
            Environment.SetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT", null);
            string fresh = Path.GetFullPath(LiveRunsRoot(scratch));
            Require(fresh.StartsWith(Path.GetFullPath(scratch), StringComparison.OrdinalIgnoreCase) && !fresh.StartsWith(users, StringComparison.OrdinalIgnoreCase),
                "without CFDW_LIVE_RUNS_ROOT the live check stages in its own folder: " + fresh);
            string named = Path.Combine(scratch, "named-root");
            Environment.SetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT", named);
            Require(LiveRunsRoot(scratch) == named, "CFDW_LIVE_RUNS_ROOT names the live root");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT", before);
            Directory.Delete(scratch, recursive: true);
        }
        using var product = new WorkbenchController();
        // FR-117: the product root is the folder chosen in the app, else the default; the harness's choice is a scratch one.
        string stages = Path.GetFullPath(new LocalCfdRunSubstrateFactory().RunsRoot);
        Require(Path.GetFullPath(product.FlowRunsRoot) == stages, "the product reads flow where its factory stages runs: " + product.FlowRunsRoot + " vs " + stages);
    }

    /// <summary>Where a live check stages its runs (Ruling 335): CFDW_LIVE_RUNS_ROOT, or a fresh folder inside the check's own.</summary>
    private static string LiveRunsRoot(string scratch) =>
        Environment.GetEnvironmentVariable("CFDW_LIVE_RUNS_ROOT") is { Length: > 0 } named ? named : Path.Combine(scratch, "cfd-runs");

    /// <summary>
    /// Plan item 15 (US-6a) in the side pane: before a run the pane says what shows there; while a stubbed solve runs, the curves follow
    /// the solver's files and read "Live, in progress"; at its end they carry the run's own converged label.
    /// </summary>
    private static void CheckLiveCurvesMounted() => With((controller, studio, pump, root) =>
    {
        var curves = Pane<StudioLiveCurvesView>(studio, "LiveCurves");
        var empty = Pane<TextBlock>(studio, "LiveCurvesEmptyText");
        // The local curve selects its own chart when the verdict arrives: at once when an earlier check of this process left it in the cache. So the pane is looked at after it.
        StudioDesktopTests.WaitIdle(controller, studio);
        Pane<ToggleButton>(studio, "SidePaneRunCurvesButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(!curves.IsVisible && empty.IsEffectivelyVisible && empty.Text == StudioWorkspaceView.LiveCurvesNoRun, $"before a run the pane says what shows there: '{empty.Text}'");
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { OnSolveOutputs = dir => WriteFlow(dir, halfSpan), HoldSolve = hold });
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        pump(() => curves.Series.Cl is not null);
        Require(curves.IsEffectivelyVisible && !empty.IsVisible && curves.StatusText == StudioFlowCharts.LiveLabel, $"while it solves the curves are live: '{curves.StatusText}'");
        Require(curves.Series.Residuals.Count > 0 && curves.Series.Cd is not null, "the residuals, lift and drag come from the solver's files");
        hold.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);
        var run = controller.ReadCfdLedger().Runs.Single().Run;
        string? label = CfdRunProjection.ConvergedLabel(run, intact: true);
        Require(label is not null && curves.StatusText == label, $"at the end the curves carry the run's converged label: '{curves.StatusText}' (run's '{label}')");
        // Ruling 350 B: the flow result now selects the pressure chart; the run chart keeps the ended run's curves behind its option.
        Require(curves.IsVisible, "the curves of the ended run stay in the pane's run chart");
        Wait(controller.OpenExampleAsync());
        studio.SyncFromController();   // as the shell does when the document changes (ShellHost)
        pump(() => !curves.IsVisible);
        Require(empty.IsVisible && curves.Series.Cl is null, "another foil does not show the last foil's run curves");
    });

    /// <summary>Plan item 15, its error state: a run that ends without the converged label says so above its last curves.</summary>
    private static void CheckLiveCurvesEnded() => With((controller, studio, pump, _) =>
    {
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        var curves = studio.FindControl<StudioLiveCurvesView>("LiveCurves")!;
        Require(curves.IsEffectivelyVisible && curves.StatusText == StudioFlowCharts.EndedLabel, $"the failed run's curves say it ended unconverged: '{curves.StatusText}'");
    });

    /// <summary>
    /// Plan item 14 (US-7a) beside the flow view: no flow, a solve under way, the local curve still being worked out, then CFD and local
    /// lines that follow the slice, the flow-field note of a run without a velocity sample, and a flow made out of date by an edit.
    /// </summary>
    private static void CheckSectionCpMounted() => With((controller, studio, pump, root) =>
    {
        var plot = Pane<StudioSectionCpPlotView>(studio, "SectionCpPlot");
        var state = Pane<TextBlock>(studio, "SectionCpStateText");
        var fieldNote = Pane<TextBlock>(studio, "FlowFieldNoteText");
        Require(!plot.IsVisible && state.IsVisible && state.Text == StudioWorkspaceView.SectionCpNoFlow, $"no flow: '{state.Text}'");

        var built = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        studio.SectionSolverFactory = async (foil, at) =>
        {
            await built.Task;
            return await StudioSectionCpPlotView.CreateLocalSolver(foil, at);
        };
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            { OnSolveOutputs = dir => WriteFlow(dir, halfSpan), HoldSolve = hold });
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        pump(() => studio.Viewport.Bundle is not null);
        Require(!plot.IsVisible && state.Text == StudioWorkspaceView.SectionCpWhileSolving, $"while it solves: '{state.Text}'");
        hold.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);

        int Lines() => plot.Model?.Plots.Single().Series.Count ?? 0;
        Require(plot.IsEffectivelyVisible && !state.IsVisible && Lines() == 2 && plot.LegendText.EndsWith(StudioWorkspaceView.SectionCpLocalWorking, StringComparison.Ordinal),
            $"the CFD lines show while the local curve is worked out ({Lines()} lines): '{plot.LegendText}'");
        string? caption = StudioFlowViewportControl.FlowFieldCaption(studio.Viewport.Bundle);
        Require(caption is not null && fieldNote.IsEffectivelyVisible && fieldNote.Text == caption, $"a run without a velocity sample says why in the pane: '{fieldNote.Text}' (viewport '{caption}')");

        built.SetResult();
        pump(() => Lines() == 4);
        studio.SetSliceEta(0.50);
        pump(() => Lines() == 4 && plot.Model!.Title == "Pressure at span 0.50");
        var at50 = plot.Model!;
        // The local solve runs off the window's thread: the move itself shows the CFD lines at once and says the local curve is coming.
        var moved = System.Diagnostics.Stopwatch.StartNew();
        studio.SetSliceEta(0.20);
        moved.Stop();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"MEASURE StudioMount_SectionCp slice-move-ms={moved.Elapsed.TotalMilliseconds:0.0}"));
        // Nothing is pumped since the move, so an off-thread solve cannot have shown yet: 4 lines here would mean it ran on this thread.
        Require(plot.Model!.Title == "Pressure at span 0.20" && Lines() == 2 && plot.LegendText.EndsWith(StudioWorkspaceView.SectionCpLocalWorking, StringComparison.Ordinal),
            $"the moved slice shows its CFD lines at once and says the local curve is coming ({Lines()} lines): '{plot.LegendText}'");
        pump(() => Lines() == 4);
        var at20 = plot.Model!;
        Require(at50.Title == "Pressure at span 0.50" && at20.Title == "Pressure at span 0.20", $"the plot follows the slice: '{at50.Title}', '{at20.Title}'");
        static IReadOnlyList<ChartPoint> LocalUpper(ChartModel m) => m.Plots.Single().Series.Single(s => s.Name == StudioFlowCharts.LocalUpper).Points;
        Require(at20.Plots.Single().Series.Count == 4 && !LocalUpper(at50).SequenceEqual(LocalUpper(at20)), "the local curve is solved again at the new station");

        Require(Wait(studio.ExecuteCommandAsync("/edit washout -0.5deg")).Succeeded, "the foil is edited");
        Require(!plot.IsVisible && state.IsEffectivelyVisible && state.Text == StudioWorkspaceView.SectionCpStale, $"a flow of an earlier version is not plotted: '{state.Text}'");
    });

    /// <summary>Plan item 14, its error state: when the local section cannot be solved, the CFD lines stay and the legend says why.</summary>
    private static void CheckSectionCpLocalRefused() => With((controller, studio, pump, root) =>
    {
        const string why = "The foil does not parse.";
        studio.SectionSolverFactory = (_, _) => Task.FromResult<(StudioFlowCharts.LocalSectionSolver?, string?)>((null, why));
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) });
        Require(Confirm(studio, Answer).Succeeded, "the run starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        var plot = studio.FindControl<StudioSectionCpPlotView>("SectionCpPlot")!;
        pump(() => plot.LegendText.EndsWith(why, StringComparison.Ordinal));
        Require(plot.IsEffectivelyVisible && plot.Model?.Plots.Single().Series.Count == 2, "the CFD lines stay without the local ones");
    });

    /// <summary>T2a seam (Ruling 333 D6): a run whose start trimmed earlier runs says so in the run stream; one that trimmed none says nothing.</summary>
    private static void CheckRetentionNote() => With((controller, studio, pump, root) =>
    {
        const string freed = "Freed 3.1 GB by removing the mesh and flow fields of 4 earlier runs. Their records, logs and results stay. Run folders now hold 18.2 GB (limit 20 GB).";
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate());
        Require(Confirm(studio, Answer).Succeeded, "the first run starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(!studio.StreamEntries.Any(e => e.Kind == "retention"), "a run that trimmed nothing says nothing of it");
        controller.CfdSubstrateFactory = new StubSubstrateFactory(new StagingStubSubstrate()) { RetentionNote = freed };
        Require(Confirm(studio, Answer).Succeeded, "the second run starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        var said = studio.StreamEntries.Where(e => e.Kind == "retention").ToArray();
        Require(said.Length == 1 && said[0].Summary == freed, "the trim is stated once in the run stream: " + string.Join(" | ", said.Select(e => e.Summary)));
    });

    /// <summary>A control of Studio's side pane, by name; a pane without it fails the check by name.</summary>
    private static T Pane<T>(StudioWorkspaceView studio, string name) where T : Control =>
        studio.FindControl<T>(name) ?? throw new InvalidOperationException($"The side pane has no {name}.");

    /// <summary>
    /// Ruling 338: the side pane's width is its own token, in Styles.axaml and DESIGN.md's spacing tokens, so a change to another
    /// surface's token (the tip card's) never moves the pane.
    /// </summary>
    private static void CheckSidePaneToken() => With((_, studio, _, _) =>
    {
        var pane = Pane<Border>(studio, "FlowSidePane");
        Require(studio.TryFindResource("StudioSidePaneWidth", out object? token) && token is double width && pane.Width == width,
            $"the pane's width is the StudioSidePaneWidth token ({pane.Width}, token {token ?? "missing"})");
        string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "..", ".."));
        string view = File.ReadAllText(Path.Combine(root, "src", "CfdWorkbench.Desktop", "Studio", "StudioWorkspaceView.axaml"));
        int at = view.IndexOf("x:Name=\"FlowSidePane\"", StringComparison.Ordinal);
        string paneTag = at < 0 ? "" : view[at..view.IndexOf('>', at)];
        Require(paneTag.Contains("{StaticResource StudioSidePaneWidth}", StringComparison.Ordinal), "the pane names its own token: " + paneTag);
        Require(File.ReadAllText(Path.Combine(root, "DESIGN.md")).Contains("  studio-side-pane: ", StringComparison.Ordinal), "DESIGN.md's spacing tokens hold studio-side-pane");
    });

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string self = "") => self;

    /// <summary>Types the setup and confirms it.</summary>
    /// <summary>
    /// Item 25 in the window, on stub substrates (one run folder each, as the product makes them): the confirm of <c>/solve sweep</c> runs
    /// every speed, <c>/solve pause</c> typed while the first point solves stops after it, <c>/solve resume</c> runs the rest, and the speed
    /// curve is drawn from the converged points.
    /// </summary>
    private static void CheckSweep() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.FlowRunsRoot = root;
        var factory = new FolderPerRunFactory(root, halfSpan) { HoldFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        controller.CfdSubstrateFactory = factory;
        var store = new StudioStudyStore(root);
        var confirm = Confirm(studio, Answer, "/solve sweep --speeds 15,20 --angle 3deg");
        Require(confirm.Succeeded && confirm.ReceiptLine.Contains("2 speeds (15, 20 kn) at 3.0°", StringComparison.Ordinal), "the confirm starts the sweep: " + confirm.ReceiptLine);
        pump(() => store.ReadAll() is [var s] && StudioStudyView.Of(s).Cases[0].Selected?.RunFolder is not null);
        var pause = Wait(studio.ExecuteCommandAsync("/solve pause"));
        Require(pause.Succeeded && pause.ReceiptLine.StartsWith("Pause asked", StringComparison.Ordinal), "a pause is asked while a point solves: " + pause.ReceiptLine);
        factory.HoldFirst.SetResult();
        pump(() => studio.ActiveSolve.IsCompleted);
        var paused = StudioStudyView.Of(store.ReadAll().Single());
        Require(paused is { DoneCount: 1, PauseRequested: true, Finished: false } && factory.CreateCalls == 1, $"the sweep stopped after its first point ({paused.DoneCount}, {factory.CreateCalls} runs)");
        Require(studio.StreamEntries[^1].Summary.Contains("Paused; type /solve resume", StringComparison.Ordinal), "the stream says it paused: " + studio.StreamEntries[^1].Summary);
        Require(Wait(studio.ExecuteCommandAsync("/solve status")).ReceiptLine.Contains("1 of 2 points have a result, paused", StringComparison.Ordinal), "the status names the sweep");

        var resume = Wait(studio.ExecuteCommandAsync("/solve resume"));
        Require(resume.Succeeded, "the sweep goes on: " + resume.ReceiptLine);
        pump(() => studio.ActiveSolve.IsCompleted);
        var done = StudioStudyView.Of(store.ReadAll().Single());
        Require(done.Finished && done.Cases.All(c => c.Converged) && factory.CreateCalls == 2, $"both speeds converged, the second only after the resume ({factory.CreateCalls} runs)");
        var runs = controller.ReadCfdLedger().Runs.Select(r => r.Run).ToArray();
        Require(runs.Length == 2 && runs.All(r => r.ExperimentId == done.Definition.StudyId) && runs.Select(r => r.CaseIndex).Order().SequenceEqual([0, 1]),
            "each run record carries the study and its case");
        var chart = studio.FindControl<CfdWorkbench.Desktop.Sweeps.PerformanceCurveChart>("SweepCurveChart")!;
        Require(chart.IsVisible && chart.RenderedSegmentCount == 1 && chart.RenderedGapCount == 0 && chart.ChartData!.Series[0].PrimarySegments[0].Points.Count == 2,
            $"the speed curve has its two points ({chart.RenderedSegmentCount} segments, {chart.RenderedGapCount} gaps)");
        Require(studio.FindControl<TextBlock>("SweepCurveText")!.Text!.Contains("2 of 2 speeds", StringComparison.Ordinal), "the curve says what it shows");
        foreach (var entry in studio.StreamEntries)
            Require(StudioNarrativeBuilder.IsCopyClean(entry.Summary, out string? bad), $"the copy is clean ({bad}): {entry.Summary}");
    });

    /// <summary>
    /// FR-161: with the solved geometry unchanged, revising a saved speed shows "Earlier setup · P3–P5 out of date" in words (not a
    /// tooltip), says the geometry is unchanged, and only a fresh matching run removes it.
    /// </summary>
    private static void CheckRevisedSetupStaleBand() => With((controller, studio, pump, root) =>
    {
        Require(Wait(studio.ExecuteCommandAsync("/grill")).Succeeded && Wait(studio.ExecuteCommandAsync("1")).Succeeded, "settle the brief");
        Require(Wait(studio.ExecuteCommandAsync("/solve")).Succeeded, "open sim-setup");
        foreach (string answer in new[] { "15 kn", "at 3 degrees", "45 cm deep", "salt water at 15 C" })
            Require(Wait(studio.ExecuteCommandAsync(answer)).Succeeded, "answer " + answer);
        pump(() => studio.LatestLocalEvaluation is { Stiffness: not null });
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        var solver = new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = dir => WriteFlow(dir, halfSpan) };
        controller.CfdSubstrateFactory = new StubSubstrateFactory(solver);
        Require(Wait(studio.ExecuteCommandAsync("/solve confirm")).Succeeded, "confirm and solve");
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(Gate(studio, StudioProofGateIds.P5) == StudioProofStatus.Met && studio.SetupStaleNotice is null, "no stale band while the results are current");
        string hashBefore = controller.ActiveSession.Snapshot().SurfaceHash;

        var stream = studio.FindControl<StackPanel>("StreamItemsPanel")!;
        var speedRevise = stream.GetLogicalDescendants().OfType<Button>()
            .Last(b => (b.Content as string) == StudioCopy.ReviseAction
                && Avalonia.Automation.AutomationProperties.GetName(b) == StudioCopy.ReviseCommand("15 kn"));
        TriggerButton(speedRevise);
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(Gate(studio, StudioProofGateIds.P3) == StudioProofStatus.OutOfDate, "P3 out of date after the revision");
        string notice = studio.SetupStaleNotice ?? "";
        Require(notice.StartsWith(StudioCopy.SetupStaleTitle, StringComparison.Ordinal) && notice.Contains("geometry is unchanged", StringComparison.Ordinal)
            && notice.Contains("simulation setup answer", StringComparison.Ordinal),
            "the band says the setup is earlier and the geometry is unchanged: " + notice);
        Require(studio.FindControl<Border>("SetupStaleBand")!.IsVisible && controller.ActiveSession.Snapshot().SurfaceHash == hashBefore,
            "the band is visible and the geometry did not change");
        Require(StudioNarrativeBuilder.IsCopyClean(notice, out string? bad), $"the band copy is clean ({bad})");

        Require(Wait(studio.ExecuteCommandAsync("15 kn")).Succeeded && studio.ActiveSimReqStep is { Ready: true }, "answer the speed again");
        Require(Wait(studio.ExecuteCommandAsync("/solve confirm")).Succeeded, "confirm the revised setup");
        pump(() => studio.ActiveSolve.IsCompleted);
        // The stub reuses the run folder, so the second solve does not finish: P5 then reads unsolved, never the earlier run as current.
        Require(studio.SetupStaleNotice is null && Gate(studio, StudioProofGateIds.P3) == StudioProofStatus.Met && Gate(studio, StudioProofGateIds.P5) != StudioProofStatus.OutOfDate,
            $"a fresh matching run alone clears the band ({studio.SetupStaleNotice}; P3 {Gate(studio, StudioProofGateIds.P3)}: {Summary(studio, StudioProofGateIds.P3)}; P5 {Gate(studio, StudioProofGateIds.P5)}: {Summary(studio, StudioProofGateIds.P5)}; {studio.StreamEntries[^1].Summary})");
    });

    /// <summary>
    /// FR-170: a three-speed sweep reopened after a restart gets its point chips back from the study record, one per case in order, each
    /// showing its own case's run; with the middle point's flow removed from disk, that chip is a named, disabled gap and no other run
    /// stands in for it.
    /// </summary>
    private static void CheckReopenedSweepChips() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.FlowRunsRoot = root;
        controller.CfdSubstrateFactory = new FolderPerRunFactory(root, halfSpan);
        Require(Confirm(studio, Answer, "/solve sweep --speeds 15,20,25 --angle 3deg").Succeeded, "the sweep starts");
        pump(() => studio.ActiveSolve.IsCompleted);
        var view = StudioStudyView.Of(new StudioStudyStore(root).ReadAll().Single());
        Require(view.Finished && view.Cases.Count == 3 && view.Cases.All(c => c.Converged && c.Selected?.FlowBundle is not null), "three converged points, each with its flow");
        string[] runIds = [.. view.Cases.OrderBy(c => c.Case.Index).Select(c => c.Selected!.Run!.RunId)];
        string project = Path.Combine(root, "swept.cfdw.json");
        Require(Wait(controller.SaveAsync(project)).Code == "OK", "the swept foil is saved");

        void Reopen(bool middleGone) => Reopened(project, root, pump, (again, reopened) =>
        {
            var panel = reopened.FindControl<StackPanel>("SolvedPointsPanel")!;
            ToggleButton[] Chips() => [.. panel.Children.OfType<ToggleButton>()];
            Require(panel.IsVisible && Chips().Length == 3 && reopened.SolvedPointRunIds.SequenceEqual(runIds),
                $"a chip per point, in case order, by run ({Chips().Length}: {string.Join(",", reopened.SolvedPointRunIds.Select(r => r.Length >= 8 ? r[..8] : r))})");
            Require(reopened.Viewport.Bundle!.Provenance.RunId == runIds[2] && Chips()[2].IsChecked == true, "the newest point is shown and its chip checked");
            for (int i = 0; i < 3; i++)
            {
                var chip = Chips()[i];
                if (middleGone && i == 1)
                {
                    Require(!chip.IsEnabled && chip.Content as string == StudioCopy.SolvedPointGapChip(1), $"the missing point is a named gap ({chip.Content})");
                    continue;
                }
                Require(chip.IsEnabled && chip.Content as string == StudioCopy.SolvedPointChip(i), $"point {i + 1} has its flow ({chip.Content})");
                chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                StudioDesktopTests.WaitIdle(again, reopened);
                Require(reopened.Viewport.Bundle!.Provenance.RunId == runIds[i] && Chips()[i].IsChecked == true, $"point {i + 1} shows its own run");
            }
        });

        Reopen(middleGone: false);
        File.Delete(Path.Combine(root, view.Cases.Single(c => c.Case.Index == 1).Selected!.FlowBundle!));
        Reopen(middleGone: true);
    });

    /// <summary>
    /// FR-162: before Yes the setup shows every speed in order, the count and the stop rule; No discards the sweep, so a later single
    /// setup confirms one point only and makes no study.
    /// </summary>
    private static void CheckSweepConsent() => With((controller, studio, pump, root) =>
    {
        double halfSpan = Placement.TipOf(controller.ActiveSession.Snapshot().Source).HalfSpanMeters;
        controller.FlowRunsRoot = root;
        var factory = new FolderPerRunFactory(root, halfSpan);
        controller.CfdSubstrateFactory = factory;
        var store = new StudioStudyStore(root);
        Require(Wait(studio.ExecuteCommandAsync("/solve sweep --speeds 12,15,20 --angle 3deg")).Succeeded, "the sweep setup opens");
        Wait(studio.ExecuteCommandAsync(Answer));
        Require(studio.ActiveSimReqStep is { Ready: true }, "the answer settles the sweep setup");
        string summary = studio.PendingSweepSummary ?? "";
        Require(summary.Contains("3 points", StringComparison.Ordinal) && summary.Contains("12, 15, 20 kn", StringComparison.Ordinal)
            && (summary.Contains("stops at the first point", StringComparison.Ordinal) || summary.Contains("goes on", StringComparison.Ordinal)),
            "the confirmation names every speed, the count and the stop rule: " + summary);
        Require(studio.StreamEntries[^1].Summary.Contains("12, 15, 20 kn", StringComparison.Ordinal), "the ready receipt shows the whole sweep: " + studio.StreamEntries[^1].Summary);
        Require(StudioNarrativeBuilder.IsCopyClean(summary, out string? bad), $"the sweep copy is clean ({bad})");

        Wait(studio.ExecuteCommandAsync("no"));
        Require(studio.SweepStopsOnFail is null && studio.PendingSweepSummary is null, "No discards the pending sweep");

        var single = Confirm(studio, Answer);
        Require(single.Succeeded, "the single setup confirms: " + single.ReceiptLine);
        pump(() => studio.ActiveSolve.IsCompleted);
        Require(store.ReadAll().Count == 0 && factory.CreateCalls == 1, $"the single confirm runs one point and no study ({factory.CreateCalls} runs, {store.ReadAll().Count} studies)");
    });

    /// <summary>Every Create is a new run folder named as the product names them; the first run's solve waits for <see cref="HoldFirst"/>.</summary>
    private sealed class FolderPerRunFactory(string root, double halfSpan) : ICfdRunSubstrateFactory
    {
        public int CreateCalls { get; private set; }
        public TaskCompletionSource? HoldFirst { get; init; }
        public CfdSubstrateRefusal? Qualify() => null;

        public CfdSubstrateChoice Create()
        {
            CreateCalls++;
            string folder = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8]);
            return new CfdSubstrateChoice(new FakeCfdRunSubstrate(folder, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
            {
                OnSolveOutputs = dir => WriteFlow(dir, halfSpan),
                HoldSolve = CreateCalls == 1 ? HoldFirst : null
            }, "stub-distro", null);
        }
    }

    private static StudioCommandOutcome Confirm(StudioWorkspaceView studio, string answer, string solve = "/solve")
    {
        var opened = Wait(studio.ExecuteCommandAsync(solve));
        Require(opened.Succeeded, opened.ReceiptLine);
        Wait(studio.ExecuteCommandAsync(answer));
        Require(studio.ActiveSimReqStep is { Ready: true }, "the answer settles the setup: " + studio.ActiveSimReqStep?.NextQuestion);
        return Wait(studio.ConfirmSimReqSetupAsync());
    }

    private static string GateText(StudioWorkspaceView studio, string id) =>
        SettledProof(studio)?.Gates.Single(g => g.GateId == id) is { } gate ? $"{id} {gate.Status}: {gate.Summary}" : id + " has no state";

    private static StudioProofStatus? Gate(StudioWorkspaceView studio, string id) => SettledProof(studio)?.Gates.Single(g => g.GateId == id).Status;

    /// <summary>The gates when the verdict has landed: gate P5 judges its numbers, and the run of a solve can end before it.</summary>
    private static StudioProofState? SettledProof(StudioWorkspaceView studio)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (studio.IsWorkingOutVerdict || studio.IsEstimatingAtFlow)
        {
            Require(waited.Elapsed < TimeSpan.FromSeconds(60), "the verdict lands");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Dispatcher.UIThread.RunJobs();
        return studio.LatestProofState;
    }

    /// <summary>The solver's surface fields on a flat elliptic-section wing of the open foil's span: enough to read a flow from.</summary>
    private static void WriteFlow(string caseDirectory, double halfSpan)
    {
        const double q = 0.5 * 7.717 * 7.717, chord = 0.12;
        var p = new StringBuilder("# p POINT_DATA\n# x y z p\n");
        var shear = new StringBuilder("# wallShearStress POINT_DATA\n# x y z wallShearStress_x wallShearStress_y wallShearStress_z\n");
        for (int s = 0; s <= 40; s++)
            for (int c = 0; c <= 30; c++)
                foreach (int side in new[] { 1, -1 })
                {
                    double xc = 0.5 * (1 - Math.Cos(Math.PI * c / 30.0)), z = side * 0.12 * chord * Math.Sqrt(xc * (1 - xc));
                    string at = string.Create(CultureInfo.InvariantCulture, $"{xc * chord:0.########} {halfSpan * s / 40.0:0.########} {z:0.########} ");
                    p.Append(at).Append((-side * 0.5 * q * (1 - xc)).ToString("0.######", CultureInfo.InvariantCulture)).Append('\n');
                    shear.Append(at).Append((-0.004 * q).ToString("0.######", CultureInfo.InvariantCulture)).Append(" 0 0\n");
                }
        string folder = Directory.CreateDirectory(Path.Combine(caseDirectory, "postProcessing", "wingSurface", "500")).FullName;
        File.WriteAllText(Path.Combine(folder, "p_wing.raw"), p.ToString());
        File.WriteAllText(Path.Combine(folder, "wallShearStress_wing.raw"), shear.ToString());
    }

    /// <summary>The example foil open in a shown Studio; <c>pump</c> runs the window until a condition holds.</summary>
    private static void With(Action<WorkbenchController, StudioWorkspaceView, Action<Func<bool>>, string> body)
    {
        string root = TestTemp.NewDirectory("studio-solve-");
        using var controller = new WorkbenchController();
        controller.CfdSubstrateFactory = new ThrowingSubstrateFactory();   // a check that forgets its stub never reaches this computer's solver
        var studio = new StudioWorkspaceView();
        var window = new Window { Width = 1440, Height = 900, Content = studio };
        try
        {
            window.Show();
            Wait(controller.OpenExampleAsync());
            studio.BindController(controller);
            Dispatcher.UIThread.RunJobs();
            if (Environment.GetEnvironmentVariable("CFDW_LIVE_WSL_STUDIO") == "1")
            {
                string runsRoot = LiveRunsRoot(root);
                controller.CfdSubstrateFactory = new LocalCfdRunSubstrateFactory(runsRoot: runsRoot);
                controller.FlowRunsRoot = runsRoot;
            }
            body(controller, studio, done =>
            {
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (!done())
                {
                    Require(DateTime.UtcNow < deadline, "Studio did not get there within 30 s");
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(5);
                }
                Dispatcher.UIThread.RunJobs();
            }, root);
        }
        finally
        {
            window.Close();
            Directory.Delete(root, recursive: true);
        }
    }

    private static T Wait<T>(Task<T> task)
    {
        Wait((Task)task);
        return task.Result;
    }

    private static void Wait(Task task)
    {
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
        task.GetAwaiter().GetResult();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
