using CfdWorkbench.Tests;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Panes;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Tip corners on the Desktop (docs/design/tip-corner-fillet.md §5 T-TC-09 / T-TC-10, spec docs/specs/rounded-wing-tips.md B1).
/// T-TC-09 drives the Properties pane's own input, never the controller: the control for PREREQ-MODE-HIDES-EDIT (US-RT6).
/// T-TC-10 drives the plan canvas's pointer and keyboard paths. The Analysis check reads the Desktop projection path.
/// </summary>
public static class TipCornerDesktopTests
{
    public static void Run()
    {
        DesktopChecks.Check("T_TC_09_PaneTypedRadiusRoundsAFreshSharpWing", CheckTypedRadiusRounds);
        DesktopChecks.Check("T_TC_09_PaneRefusalUseMaxAndRoundTipReadOnly", CheckRefusalUseMaxAndRoundTip);
        DesktopChecks.Check("T_TC_09_LegacyVerticalFileShowsTangentRows", CheckLegacyTangentRows);
        DesktopChecks.Check("T_TC_09_PaneRadiusNudgeCommitsOnKeyRelease", CheckPaneNudge);
        DesktopChecks.Check("T_TC_09_FactsLandingRefreshesTipRowsWithoutSessionReads", CheckFactsLandingReadsNoSession);
        DesktopChecks.Check("T_TC_10_PlanRadiusHandlesDottedOutlineAndTicks", CheckPlanHandles);
        DesktopChecks.Check("T_TC_10_PlanKeyboardNudgeCommitsOnce", CheckKeyboardNudge);
        DesktopChecks.Check("T_TC_10_PlanRadiusDragCommitsOnceAndEscapeAddsNoUndo", CheckRadiusDrag);
        DesktopChecks.Check("T_TC_10_PlanInteriorPointDragHoldsAtTheFlatMinimum", CheckInteriorDragHolds);
        DesktopChecks.Check("T_TC_10_PlanInteriorPointDragHoldsAtTheBlendStart", CheckInteriorDragHoldsAtBlend);
        DesktopChecks.Check("T_TC_10_PlanHeldFramesDoNoViewWorkAndReleaseAtTheLimit", () => CheckHeldFramesQuiet(null));
        DesktopChecks.Check("T_TC_10_PlanHeldFramesBaselineOutlastsABuildInFlight", () => CheckHeldFramesQuiet(new HeldSurfaces()));
        DesktopChecks.Check("T_TC_10_PlanDragFrameDrawsThePlanOnce", CheckDragFrameWork);
        DesktopChecks.Check("T_TC_AnalysisDesktopPathMarksBlendStrips", CheckAnalysisBlends);
        DesktopChecks.Check("T_TC_AnalysisDesktopPathNamesASharpBend", CheckAnalysisBend);
        DesktopChecks.Check("T_TC_ExportSummaryNamesTipCorners", CheckExportSummary);
        DesktopChecks.Check("T_TC_11_PaneTipChordIsTheFlatEdgeCornerChordTyped", CheckTipChordIsFlat);
        DesktopChecks.Check("T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged", CheckMovingDragWrites);
        DesktopChecks.Check("T_TC_PaneRefresh_StatusIconWrittenOnKindChangeOnly", CheckStatusIconWrites);
        DesktopChecks.Check("T_TC_FrameReads_EveryEditKindMatchesFromScratch", CheckFrameReadsFromScratch);
    }

    /// <summary>The wall-clock ceilings (Ruling 291), in their own mode: the harness runs it in the serial tail, alone.</summary>
    public static void RunPerfCeilings() =>
        DesktopChecks.Check("T_TC_Perf_PlanHeldDragFrameMeasured", () => TwoOfThree(() => CheckHeldDragFrames(0.05)));

    /// <summary>In the harness parent, before the spawn: where the wall-clock ceiling check runs.</summary>
    public static void RunHarnessOrder()
    {
        DesktopChecks.Check("PerfCeiling_FreeDrag_TwoOfThreeRunsDecide", CheckTwoOfThree);
        DesktopChecks.Check("LaptopChecks_MedianOfThree_OneSlowSamplePassesTwoFail", CheckMedianOfThree);
        DesktopChecks.Check("LaptopChecks_KnownMiss_IsPrintedAndMustNotGrow", CheckKnownMiss);
        DesktopChecks.Check("LaptopChecks_List_NamesEachCheckOnce", CheckLaptopList);
        DesktopChecks.Check("Spawn_CeilingCheckRunsAloneAfterEveryParallelSuite",
            () => CheckRunsAlone(mode => mode == DesktopHarness.CeilingMode, DesktopHarness.CeilingMode, 1));
        // Track E8: a --uia-probe part reads keyboard focus and listens on the desktop from another process, so it needs the
        // machine alone too. Beside the other suites all eight parts hit the 120 s child limit in the ring (b766e1b3), and eight
        // at once without them failed the focus rows (GuidedCfdCheck, GuidedOpenManually) in 3 of 3 runs; each part alone passed.
        DesktopChecks.Check("Spawn_UiaProbePartsRunAloneAfterEveryParallelSuite",
            () => CheckRunsAlone(mode => mode.StartsWith("--uia-probe ", StringComparison.Ordinal), "--uia-probe", 8));
    }

    /// <summary>One slow run of three is forgiven, two are not, and a failure of another kind is never repeated (Ruling 426 D4).</summary>
    private static void CheckTwoOfThree()
    {
        foreach (var (runs, red, expected) in new[] { ("ok", false, 1), ("over ok ok", false, 3), ("over ok over", true, 3), ("over over ok", true, 3), ("over over over", true, 3), ("other", true, 1), ("over other", true, 2) })
        {
            string[] steps = runs.Split(' ');
            int ran = 0;
            bool failed = false;
            try
            {
                TwoOfThree(() =>
                {
                    string step = steps[ran++];
                    if (step == "over") throw new FreeDragOverCeilingException("a made run");
                    if (step == "other") throw new InvalidOperationException("another failure");
                });
            }
            catch (InvalidOperationException) { failed = true; }
            if (failed != red || ran != expected) throw new InvalidOperationException($"runs {runs}: red {failed} after {ran} runs, expected {red} after {expected}");
        }
    }

    private static void CheckMedianOfThree()
    {
        foreach (var (samples, red, expected) in new[] { ("ok ok ok", false, 3), ("over ok ok", false, 3), ("ok over ok", false, 3), ("ok over over", true, 3), ("over ok over", true, 3), ("over over over", true, 3), ("ok other", true, 2),
            ("over over miss", true, 3), ("miss over over", true, 3), ("miss ok ok", false, 3), ("miss over ok", true, 3), ("ok miss miss", true, 3) })
        {
            string[] steps = samples.Split(' ');
            int ran = 0;
            string failure = "";
            try
            {
                LaptopChecks.MedianOfThree("made", () =>
                {
                    string step = steps[ran++];
                    if (step == "over") throw new BudgetException("a slow sample");
                    if (step == "miss") throw new LoadMissException("a slow sample under load");
                    if (step == "other") throw new InvalidOperationException("another failure");
                });
            }
            catch (Exception error) when (error is InvalidOperationException or LoadMissException) { failure = error.Message; }
            bool missed = failure == "a slow sample under load";
            if (failure.Length > 0 != red || ran != expected || samples.EndsWith("other", StringComparison.Ordinal) && failure != "another failure" ||
                missed != (samples is "miss over ok" or "ok miss miss"))
                throw new InvalidOperationException($"samples {samples}: '{failure}' after {ran}, expected red {red} after {expected}");
        }
        // Three batches of 20, 45 and 45 ms hold six slow frames: a batch is judged by its median, and each frame stands in the line.
        foreach (var (batch, red) in new[] { (new[] { 45.0, 20, 45 }, true), (new[] { 20.0, 45, 20 }, false) })
        {
            bool slow = false;
            string printed;
            var console = Console.Out;
            var kept = new StringWriter();
            Console.SetOut(kept);
            try { LaptopChecks.MedianOfThree("batches", () => LaptopChecks.MedianBudget("frame", batch, 33)); }
            catch (BudgetException) { slow = true; }
            finally { Console.SetOut(console); printed = kept.ToString(); }
            string each = "(" + string.Join(", ", batch.Select(ms => ms.ToString("F1", CultureInfo.InvariantCulture))) + ")";
            if (slow != red || printed.Split(each).Length != 4)
                throw new InvalidOperationException($"batches {each}: red {slow}, expected {red}, each frame printed in: {printed}");
        }
    }

    private static void CheckKnownMiss()
    {
        foreach (var (ms, red, said) in new[] { (1900.0, false, "KNOWN MISS, a row"), (3001.0, true, "KNOWN MISS, a row"), (40.0, false, "make this check judge it") })
        {
            bool failed = false;
            var console = Console.Out;
            var kept = new StringWriter();
            Console.SetOut(kept);
            try { LaptopChecks.MedianOfThree("known", () => LaptopChecks.KnownMiss("toggle", ms, 50, 3000, "a row")); }
            catch (BudgetException) { failed = true; }
            finally { Console.SetOut(console); }
            if (failed != red || !kept.ToString().Contains(said, StringComparison.Ordinal))
                throw new InvalidOperationException($"{ms} ms: red {failed}, expected {red}, printed {kept}");
        }
    }

    private static void CheckLaptopList()
    {
        if (LaptopChecks.Kind("T_TC_Perf_PlanHeldDragFrameMeasured") != "drag") throw new InvalidOperationException("the list was not read");
        if (!LaptopChecks.MedianJudged("AnalysisLayers_WindowRendersAndPeersFollowVisibility")) throw new InvalidOperationException("the camera step is judged by one sample");
        foreach (var (asked, hosted, bound) in new[] { (15.0, true, 60.0), (15.0, false, 15.0), (90.0, true, 90.0), (0.25, true, 0.25) })
            if (LaptopChecks.HangBound(TimeSpan.FromSeconds(asked), hosted) != TimeSpan.FromSeconds(bound)) throw new InvalidOperationException($"a wait of {asked} s, hosted {hosted}, is not bounded at {bound} s");
        foreach (string bad in new[] { "Desktop | --a | X", "Desktop | --a | X | slow", "Desktop | --a | X | timed\nDesktop | --b | X | timed" })
        {
            bool refused = false;
            try { LaptopChecks.Read(bad.Split('\n')); }
            catch (InvalidDataException) { refused = true; }
            if (!refused) throw new InvalidOperationException("a bad list was read: " + bad);
        }
    }

    /// <summary>Only the free drag is over its ceiling. Any other failure of the check has another type and is never repeated.</summary>
    private sealed class FreeDragOverCeilingException(string message) : InvalidOperationException(message);

    /// <summary>Ruling 426 D4, until the slowdown of the free drag is found: a run over the free ceiling is repeated twice, and the check is red
    /// when two of the three are over. The ceiling itself does not move, and every figure is printed.</summary>
    private static void TwoOfThree(Action run)
    {
        var over = new List<string>();
        for (int i = 1; i <= 3; i++)
        {
            try { run(); }
            catch (FreeDragOverCeilingException failure)
            {
                over.Add(failure.Message);
                Console.WriteLine($"MEASURE free-drag ceiling passed in run {i} of 3: {failure.Message}");
            }
            if (over.Count == 0) return;
        }
        if (over.Count >= 2) throw new InvalidOperationException($"{over.Count} of 3 runs are over the free ceiling: {string.Join("; ", over)}");
    }

    // Ruling 291's ceilings are wall-clock, so their mode must run with no other Desktop child (TIME-LIMIT-CALIBRATED-ELSEWHERE:
    // inside the 10-slot wave the held p95 read 43.30 ms against 23-27 ms alone). The real mode lists run through the
    // injected runner: the ceiling mode starts only after every parallel suite has exited, alone, and once.
    private static void CheckRunsAlone(Func<string, bool> alone, string label, int expected)
    {
        int running = 0, finished = 0, aloneRuns = 0;
        string? violation = null;
        string[] suites = DesktopHarness.SuiteModes;
        int others = suites.Count(mode => !alone(mode));
        int listed = suites.Concat(DesktopHarness.TailModes).Count(alone);
        if (listed != expected || suites.Concat(DesktopHarness.TailModes).Where(alone).Distinct().Count() != expected)
            throw new InvalidOperationException($"{label} is listed {listed} times, expected {expected} distinct modes");
        (List<(bool Error, string Text)> Lines, int ExitCode, double Seconds) Run(string mode)
        {
            int now = Interlocked.Increment(ref running);
            try
            {
                if (!alone(mode)) Thread.Sleep(5);
                else
                {
                    Interlocked.Increment(ref aloneRuns);
                    int done = Volatile.Read(ref finished);
                    if (now != 1 || done < others)   // an earlier tail mode counts as finished too
                        violation ??= $"{mode} started with {now - 1} other children running and {done} of {others} parallel suites exited";
                }
                return ([], 0, 0.0);
            }
            finally
            {
                if (!alone(mode)) Interlocked.Increment(ref finished);
                Interlocked.Decrement(ref running);
            }
        }
        // The exit is not read: the injected children print no SCALE_CONTEXT line, which SpawnWith fails on its own.
        DesktopChecks.SpawnWith(TextWriter.Null, TextWriter.Null, Run, suites, key => key == "CFD_DESKTOP_SLOTS" ? "10" : null,
            tail: DesktopHarness.TailModes);
        if (violation is not null) throw new InvalidOperationException(violation);
        if (aloneRuns != expected) throw new InvalidOperationException($"{label} ran {aloneRuns} times, expected {expected}");
    }

    private static void CheckTypedRadiusRounds()
    {
        WithShell((controller, host, window) =>
        {
            controller.Select(new Selection.Foil());
            var state = Ready(controller, window);
            if (state.Shape != "sharp") throw new InvalidOperationException("fixture: the example wing opens sharp, got " + state.Shape);
            var shape = Need<ComboBox>(host.Properties, "TipCornerShapeControl");
            if (!shape.IsEffectivelyVisible || (shape.SelectedItem as ComboBoxItem)?.Tag as string != "sharp")
                throw new InvalidOperationException("Corner shape must show Sharp on a fresh wing");
            var before = controller.Planform!.Leading.Samples.ToArray();
            double radius = Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 2));

            // US-RT6: one typed value, no other row touched.
            var le = Need<TextBox>(host.Properties, "TipLeCornerInput");
            if (!le.IsEffectivelyVisible || !le.IsEffectivelyEnabled) throw new InvalidOperationException("LE corner radius must be an editable input on a sharp wing");
            Type(host, window, le, Mm(radius));

            string source = controller.AcceptedSource;
            if (!source.StartsWith("foildsl \"4.3\"", StringComparison.Ordinal) || !source.Contains("corners", StringComparison.Ordinal))
                throw new InvalidOperationException("The typed radius did not write a corners clause:\n" + source[..Math.Min(400, source.Length)]);
            var after = controller.Planform!.Leading;
            if (after.Corner is not { } corner || !(Math.Abs(corner.RadiusMeters - radius) <= 1e-9))
                throw new InvalidOperationException($"LE corner not rounded at {radius}: {after.Corner?.RadiusMeters}");
            if (after.Samples.SequenceEqual(before)) throw new InvalidOperationException("The plan outline did not change");
            var rounded = Ready(controller, window);
            if (rounded.Shape != "radius") throw new InvalidOperationException("Typing > 0 on Sharp must make it Rounded corners, got " + rounded.Shape);
            if ((Need<ComboBox>(host.Properties, "TipCornerShapeControl").SelectedItem as ComboBoxItem)?.Tag as string != "radius")
                throw new InvalidOperationException("Corner shape row must read Rounded corners after the typed radius");
            foreach (string key in new[] { "tip:le-blend", "tip:te-blend", "tip:flat" })
                if (Row(host, key) is not { Kind: RowKind.Fact }) throw new InvalidOperationException($"Read-only row {key} missing");
            if (Row(host, "tip:le-tangent") is not null || Row(host, "tip:le-radius") is not null)
                throw new InvalidOperationException("The old radius-behind-tangent rows must be gone on a non-legacy file");

            // Typing 0 on both edges switches the shape back to Sharp.
            Type(host, window, Need<TextBox>(host.Properties, "TipLeCornerInput"), "0");
            if (Ready(controller, window).Shape != "sharp" || controller.AcceptedSource.Contains("corners", StringComparison.Ordinal))
                throw new InvalidOperationException("0 on both edges must make the tip Sharp and remove the clause");
        });
    }

    /// <summary>
    /// Ruling 280 through the pane: on a rounded wing the Wing "Tip chord" row and the plan probe read the flat tip edge,
    /// typing a tip chord sets that flat edge, the Tip group's Corner chord is a typed input that sets the corner span, and
    /// under Round tip the Tip chord row is read-only "Set by Round tip".
    /// </summary>
    private static void CheckTipChordIsFlat()
    {
        WithShell((controller, host, window) =>
        {
            controller.Select(new Selection.Foil());
            var sharp = Ready(controller, window);
            Type(host, window, Need<TextBox>(host.Properties, "TipLeCornerInput"), Mm(Grid(Math.Min(0.004, sharp.LeadingMaxRadiusMeters / 2))));
            var state = Ready(controller, window);
            if (state.FlatTipEdgeMeters is not { } flat || !(state.CornerChordMeters - flat >= 1e-4))
                throw new InvalidOperationException($"fixture: the radius must shorten the flat edge: corner {state.CornerChordMeters}, flat {state.FlatTipEdgeMeters}");
            if (WingRow(host, "w:tip") is not { Kind: RowKind.Input } tipRow || tipRow.Value != Mm(flat))
                throw new InvalidOperationException($"Tip chord row must read the flat edge {Mm(flat)}, got '{WingRow(host, "w:tip")?.Value}'");
            double probe = Planform.Probe(controller.Planform!, 1).ChordMeters;
            if (!(Math.Abs(probe - flat) <= 1e-9)) throw new InvalidOperationException($"Plan probe at the tip {probe} must be the flat edge {flat}");

            double target = Grid(flat + 0.002);
            Type(host, window, Need<TextBox>(host.Properties, "TipChordInput"), Mm(target));
            var typed = Ready(controller, window);
            if (typed.FlatTipEdgeMeters is not { } reached || !(Math.Abs(reached - target) <= 1e-7))
                throw new InvalidOperationException($"Typed tip chord {target} must set the flat edge, got {typed.FlatTipEdgeMeters} (corner {typed.CornerChordMeters})");

            if (Row(host, "tip:corner-chord") is not { Kind: RowKind.Input }) throw new InvalidOperationException("Corner chord must be a typed input");
            double corner = Grid(typed.CornerChordMeters + 0.003);
            Type(host, window, Need<TextBox>(host.Properties, "TipCornerChordInput"), Mm(corner));
            if (!(Math.Abs(Ready(controller, window).CornerChordMeters - corner) <= 1e-9))
                throw new InvalidOperationException($"Typed corner chord {corner} must set the corner span, got {controller.TipCorners?.CornerChordMeters}");

            var shape = Need<ComboBox>(host.Properties, "TipCornerShapeControl");
            shape.Focus();
            shape.SelectedItem = shape.Items.OfType<ComboBoxItem>().Single(item => item.Tag as string == "round");
            shape.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = shape, Key = Key.Enter });
            DesktopChecks.PumpToCompletion(host.Properties.Pending, "round tip", TimeSpan.FromSeconds(30));
            if (Ready(controller, window).Shape != "round") throw new InvalidOperationException("Round tip did not commit");
            if (WingRow(host, "w:tip") is not { Kind: RowKind.Fact, State: RowState.Locked, Description: TipCopy.SetByRoundTip })
                throw new InvalidOperationException("Tip chord must be read-only 'Set by Round tip' under Round tip");
            if (host.Properties.GetVisualDescendants().OfType<TextBox>().Any(box => box.Name == "TipChordInput" && box.IsEffectivelyVisible))
                throw new InvalidOperationException("The Tip chord input must be hidden under Round tip");
        });
    }

    private static void CheckRefusalUseMaxAndRoundTip()
    {
        WithShell((controller, host, window) =>
        {
            controller.Select(new Selection.Foil());
            var state = Ready(controller, window);
            byte[] accepted = Encoding.UTF8.GetBytes(controller.AcceptedSource);
            var le = Need<TextBox>(host.Properties, "TipLeCornerInput");
            Type(host, window, le, Mm(state.LeadingMaxRadiusMeters + 0.005));
            if (!Encoding.UTF8.GetBytes(controller.AcceptedSource).AsSpan().SequenceEqual(accepted))
                throw new InvalidOperationException("A refused radius changed the accepted bytes");
            var message = Need<TextBlock>(host.Properties, "Message_tip_le_corner");
            if (message.Text?.Contains("Largest that fits: " + Mm(state.LeadingMaxRadiusMeters) + " mm", StringComparison.Ordinal) != true)
                throw new InvalidOperationException("Refusal must name the largest radius that fits: " + message.Text);
            var use = Need<HyperlinkButton>(host.Properties, "UseLimit_tip_le_corner");
            if (!use.IsVisible || use.Content as string != $"Use {Mm(state.LeadingMaxRadiusMeters)} mm")
                throw new InvalidOperationException($"Use-max link missing or wrong: visible={use.IsVisible} '{use.Content}'");
            use.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, use));
            DesktopChecks.PumpToCompletion(host.Properties.Pending, "use max", TimeSpan.FromSeconds(30));
            var used = Ready(controller, window);
            if (used.LeadingRadiusMeters is not { } committed || !(Math.Abs(committed - state.LeadingMaxRadiusMeters) <= 1e-12))
                throw new InvalidOperationException($"Use max must commit exactly {state.LeadingMaxRadiusMeters}, got {used.LeadingRadiusMeters}");

            // Round tip through the pane's picker: the radius rows turn read-only with "Set by Round tip".
            var shape = Need<ComboBox>(host.Properties, "TipCornerShapeControl");
            shape.Focus();
            shape.SelectedItem = shape.Items.OfType<ComboBoxItem>().Single(item => item.Tag as string == "round");
            shape.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = shape, Key = Key.Enter });
            DesktopChecks.PumpToCompletion(host.Properties.Pending, "round tip", TimeSpan.FromSeconds(30));
            if (Ready(controller, window).Shape != "round") throw new InvalidOperationException("Round tip did not commit");
            foreach (string key in new[] { "tip:le-corner", "tip:te-corner" })
                if (Row(host, key) is not { Kind: RowKind.Fact, State: RowState.Locked, Message.Text: TipCopy.SetByRoundTip, Unit: "mm" })
                    throw new InvalidOperationException($"{key} must be read-only 'Set by Round tip' under Round tip");
            if (host.Properties.GetVisualDescendants().OfType<TextBox>().Any(box => box.Name == "TipLeCornerInput" && box.IsEffectivelyVisible))
                throw new InvalidOperationException("The LE corner input must be hidden under Round tip");
            if (Row(host, "tip:flat") is not { Description: { } note } || !note.StartsWith("Keeps the ", StringComparison.Ordinal))
                throw new InvalidOperationException("Flat tip edge note under Round tip: " + Row(host, "tip:flat")?.Description);
        });
    }

    private static void CheckLegacyTangentRows()
    {
        WithShell((controller, host, window) =>
        {
            controller.Select(new Selection.Foil());
            Settle(window);
            if (Row(host, "tip:le-tangent") is not null) throw new InvalidOperationException("No tangent rows on a file without a vertical tip tangent");
            if (Pump(controller.ApplyTipTangentAsync("leading", true)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE vertical tangent");
            Ready(controller, window);
            if (Row(host, "tip:le-tangent") is not { Kind: RowKind.Choice }) throw new InvalidOperationException("A legacy vertical edge shows its tangent row");
            if (Row(host, "tip:le-corner") is not { Kind: RowKind.Fact, State: RowState.Locked } legacy || legacy.HelperText != TipCopy.LegacyTangent)
                throw new InvalidOperationException("The legacy edge's corner radius is read-only with RTIP2-COPY-08");
            if (Row(host, "tip:te-corner") is not { Kind: RowKind.Input }) throw new InvalidOperationException("The other edge stays editable");
        });
    }

    private static void CheckPaneNudge()
    {
        bool enabled = PropertiesFieldNudge.Enabled, onWindows = PropertiesFieldNudge.OnWindows;
        PropertiesFieldNudge.Enabled = true;   // DR-UID-2: field nudges are gated (off on Windows); the check opens the gate
        PropertiesFieldNudge.OnWindows = false;
        try
        {
            WithShell((controller, host, window) =>
            {
                controller.Select(new Selection.Foil());
                var state = Ready(controller, window);
                double radius = Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 2));
                if (Pump(controller.ApplyTipCornerRadiusAsync("leading", radius)) is not CommitOutcome.Committed)
                    throw new InvalidOperationException("fixture: LE radius");
                Ready(controller, window);
                string before = controller.AcceptedSource;
                var le = Need<TextBox>(host.Properties, "TipLeCornerInput");
                le.Focus();
                for (int i = 0; i < 3; i++)
                    le.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = le, Key = Key.Up });
                if (controller.AcceptedSource != before) throw new InvalidOperationException("A key-down must not commit");
                if (le.Text != Mm(radius + 0.0003)) throw new InvalidOperationException($"The field follows the nudge: '{le.Text}'");
                le.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Source = le, Key = Key.Up });
                DesktopChecks.PumpToCompletion(host.Properties.Pending, "nudge commit", TimeSpan.FromSeconds(30));
                double? nudged = Ready(controller, window).LeadingRadiusMeters;
                if (nudged is null || !(Math.Abs(nudged.Value - (radius + 0.0003)) <= 1e-12))
                    throw new InvalidOperationException($"Three plain Up presses add 0.3 mm in one commit, got {nudged}");
                controller.Undo();
                WaitIdle(controller, window);
                if (controller.AcceptedSource != before) throw new InvalidOperationException("One Undo must restore the radius before the nudge run");
            });
        }
        finally
        {
            PropertiesFieldNudge.Enabled = enabled;
            PropertiesFieldNudge.OnWindows = onWindows;
        }
    }

    // The corner facts land off the UI thread, after the edit that made the revision (and after whatever the user did next).
    // The landing refreshes the Tip rows from the last bind and records no session event: a late document.snapshot would sit
    // after an export's write on the session ring (ExportTelemetry_Dialog_WrittenDat_OneWriteEventOnTheSessionRing).
    private static void CheckFactsLandingReadsNoSession()
    {
        using var controller = new WorkbenchController();
        Pump(controller.OpenExampleAsync());
        // The ring holds 256 events, so its count saturates: the landing is measured by the last event's identity.
        SessionEvent? before = null, after = null;
        bool landedBefore = false, landedAfter = false;
        controller.TipCornersChanged += () => { before = controller.LocalEvents.LastOrDefault(); landedBefore = true; };   // runs before the shell's handler
        var host = new ShellHost(controller);
        controller.TipCornersChanged += () => { after = controller.LocalEvents.LastOrDefault(); landedAfter = true; };    // runs after it
        var window = new Window { Width = 1280, Height = 800, Content = host };
        try
        {
            window.Show();
            Settle(window);
            controller.Select(new Selection.Foil());
            Settle(window);
            var state = Ready(controller, window);
            landedBefore = landedAfter = false;
            double radius = Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 2));
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", radius)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE radius");
            var landed = Ready(controller, window);
            if (!landedBefore || !landedAfter) throw new InvalidOperationException("The new revision's facts did not land through TipCornersChanged");
            if (!ReferenceEquals(after, before))
                throw new InvalidOperationException("The facts landing recorded a session event: " +
                    string.Join(", ", controller.LocalEvents.SkipWhile(item => !ReferenceEquals(item, before)).Skip(1).Select(item => item.Operation)));
            if (landed.FlatTipEdgeMeters is not { } flat || Row(host, "tip:flat") is not { Value: var shown } || shown != Mm(flat))
                throw new InvalidOperationException($"The Tip rows show the landed facts: flat {Row(host, "tip:flat")?.Value}, facts {landed.FlatTipEdgeMeters}");
        }
        finally { window.Close(); }
    }

    private static void CheckPlanHandles()
    {
        WithShell((controller, host, window) =>
        {
            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var state = Ready(controller, window);
            if (canvas.RadiusHandles.Count != 0 || canvas.DottedSharpOutline.Count != 0 || canvas.BlendStartTicks.Count != 0)
                throw new InvalidOperationException("A sharp wing draws no radius handle, dotted outline or tick");
            var trailingEnd = controller.Planform!.Trailing.Points[^1];
            canvas.SelectPoint(new PointRef("trailing", trailingEnd.Id), false, false);
            Settle(window);
            if (canvas.RadiusHandles.SingleOrDefault() is not { Rail: "trailing" } sharpHandle ||
                !(Point.Distance(sharpHandle.Center, canvas.ScreenPoint(trailingEnd)) <= 0.5))
                throw new InvalidOperationException("A selected sharp corner shows its radius handle on the corner square");

            double radius = Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 2));
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", radius)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE radius");
            controller.Select(new Selection.Foil());
            Settle(window);
            var handle = canvas.RadiusHandles.SingleOrDefault(item => item.Rail == "leading");
            var corner = controller.Planform!.Leading.Corner!;
            if (handle.Rail is null || !(Point.Distance(handle.Center, canvas.OutlineScreenPoint(corner.Handle)) <= 0.5))
                throw new InvalidOperationException("The LE radius handle sits where the blend meets the tip line");
            if (canvas.RadiusHandles.Any(item => item.Rail == "trailing")) throw new InvalidOperationException("No TE handle while TE is sharp and unselected");
            if (canvas.DottedSharpOutline.Count == 0) throw new InvalidOperationException("The sharp outline is drawn dotted when a radius is set");
            if (canvas.BlendStartTicks.Count != 1 || !(Point.Distance(canvas.BlendStartTicks[0], canvas.OutlineScreenPoint(corner.Tangent)) <= 0.5))
                throw new InvalidOperationException("One tick marks where the LE blend starts");
            // The comb runs on the rounded outline: it measures the rounded edge (which runs on along the tip line to the blend's end), not the authored rail.
            var leadingRail = controller.Planform!.Leading;
            double combLength = RailComb.Build(controller.Planform!, RailComb.DefaultDensity).LeadingPieces.ArcLengthMeters;
            double outlineLength = Planform.ArcLength(leadingRail.Outline ?? throw new InvalidOperationException("A rounded LE carries its outline"));
            double authoredLength = Planform.ArcLength(leadingRail);
            if (!(Math.Abs(combLength - outlineLength) <= 1e-9) || !(Math.Abs(outlineLength - authoredLength) >= 1e-6))
                throw new InvalidOperationException($"The LE comb measures {combLength} m; rounded outline {outlineLength} m, authored rail {authoredLength} m");

            // Pixel evidence: the round handle is filled with the station brush.
            var fill = (canvas.SelectionBrush as ISolidColorBrush)?.Color ?? throw new InvalidOperationException("station brush");
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height));
            bitmap.Render(canvas);
            var pixel = PixelAt(bitmap, handle.Center);
            if (Math.Abs(pixel.R - fill.R) > 12 || Math.Abs(pixel.G - fill.G) > 12 || Math.Abs(pixel.B - fill.B) > 12)
                throw new InvalidOperationException($"Radius handle pixel {pixel} is not the station brush {fill}");
            if (Environment.GetEnvironmentVariable("CFD_EVIDENCE_DIR") is { Length: > 0 } evidence)
            {
                Directory.CreateDirectory(evidence);
                bitmap.Save(Path.Combine(evidence, "t-tc-10-plan-radius-handle.png"));
                Console.WriteLine($"EVIDENCE t-tc-10 handle pixel {pixel} station {fill} at {handle.Center}");
            }
        });
    }

    private static void CheckKeyboardNudge()
    {
        WithShell((controller, host, window) =>
        {
            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var state = Ready(controller, window);
            double radius = Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 2));
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", radius)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE radius");
            Ready(controller, window);
            string before = controller.AcceptedSource;
            canvas.FocusRadiusHandle("leading");
            Settle(window);
            if (canvas.FocusedRadiusHandle != "leading") throw new InvalidOperationException("The LE radius handle takes keyboard focus");
            for (int i = 0; i < 3; i++)
                canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = canvas, Key = Key.Up });
            if (controller.AcceptedSource != before) throw new InvalidOperationException("A key-down must not commit");
            if (canvas.RadiusPill?.StartsWith($"R = {Mm(radius + 0.0003)} mm · flat ", StringComparison.Ordinal) != true)
                throw new InvalidOperationException("The pill follows the nudge: " + canvas.RadiusPill);
            canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Source = canvas, Key = Key.Up });
            DesktopChecks.PumpToCompletion(canvas.PendingCommit, "nudge commit", TimeSpan.FromSeconds(30));
            Settle(window);
            double? nudged = Ready(controller, window).LeadingRadiusMeters;
            if (nudged is null || !(Math.Abs(nudged.Value - (radius + 0.0003)) <= 1e-12))
                throw new InvalidOperationException($"Three plain Up presses add 0.3 mm in one commit, got {nudged}");
            controller.Undo();
            WaitIdle(controller, window);
            if (controller.AcceptedSource != before) throw new InvalidOperationException("One Undo must restore the radius before the nudge run");
        });
    }

    private static void CheckRadiusDrag()
    {
        WithShell((controller, host, window) =>
        {
            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var state = Ready(controller, window);
            double radius = Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 3));
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", radius)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE radius");
            Ready(controller, window);
            string before = controller.AcceptedSource;
            var start = canvas.RadiusHandles.Single(item => item.Rail == "leading").Center;
            var pointer = new Pointer(1, PointerType.Mouse, true);

            // Escape mid-drag restores the starting radius and adds no undo step.
            Press(canvas, pointer, start);
            Move(canvas, pointer, start + new Vector(0, 12));
            if (!canvas.RadiusDragActive || canvas.RadiusPill is null) throw new InvalidOperationException("Dragging the radius handle shows the live pill");
            if (controller.AcceptedSource != before) throw new InvalidOperationException("A drag frame must not commit");
            canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = canvas, Key = Key.Escape });
            Release(canvas, pointer, start + new Vector(0, 12));
            Settle(window);
            if (canvas.RadiusDragActive || controller.AcceptedSource != before) throw new InvalidOperationException("Escape must cancel the drag with nothing committed");
            if (controller.CanUndo)
            {
                controller.Undo();
                WaitIdle(controller, window);
                if (controller.AcceptedSource.Contains("corners", StringComparison.Ordinal))
                    throw new InvalidOperationException("Escape added an undo step: one Undo should reach the sharp wing");
                controller.Redo();
                WaitIdle(controller, window);
            }

            // A full drag commits once, at the radius the pill showed.
            Press(canvas, pointer, start);
            Move(canvas, pointer, start + new Vector(0, 6));
            Move(canvas, pointer, start + new Vector(0, 12));
            string pill = canvas.RadiusPill ?? throw new InvalidOperationException("pill");
            Release(canvas, pointer, start + new Vector(0, 12));
            DesktopChecks.PumpToCompletion(canvas.PendingCommit, "drag commit", TimeSpan.FromSeconds(30));
            var dragged = Ready(controller, window);
            if (dragged.LeadingRadiusMeters is not { } shown || !pill.StartsWith($"R = {Mm(shown)} mm", StringComparison.Ordinal) || !(shown > radius))
                throw new InvalidOperationException($"The release commits the pill's radius: pill '{pill}', committed {dragged.LeadingRadiusMeters}");
            controller.Undo();
            WaitIdle(controller, window);
            if (controller.AcceptedSource != before) throw new InvalidOperationException("The drag is one undo step");

            // A drag past the largest radius stops at it; the flat-minimum hold says so (RTIP2-COPY-11).
            Press(canvas, pointer, start);
            Move(canvas, pointer, start + new Vector(0, 2000));
            if (canvas.RadiusPill?.StartsWith($"R = {Mm(state.LeadingMaxRadiusMeters)} mm", StringComparison.Ordinal) != true)
                throw new InvalidOperationException("The drag stops at the largest radius: " + canvas.RadiusPill);
            if (canvas.RadiusHoldText is { } hold && !hold.StartsWith("Flat tip edge is at its minimum", StringComparison.Ordinal))
                throw new InvalidOperationException("The hold text is RTIP2-COPY-11: " + hold);
            canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = canvas, Key = Key.Escape });
            Release(canvas, pointer, start);
            Settle(window);
        });
    }

    /// <summary>
    /// Ruling 285 through the real plan-canvas pointer: an interior LE point dragged aft on a rounded wing stops where the
    /// flat tip edge reaches the minimum, the strip and the plan say RTIP2-COPY-11, and the release commits the held place as
    /// one undo step. The fixture is the example wing with the spec A3 rails (the example's own rectangle meets the edge-fit
    /// limit before the flat one), rounded LE 18 mm and TE 30 mm: a 13 mm flat.
    /// </summary>
    private static void CheckInteriorDragHolds()
    {
        const string Hold = "Flat tip edge is at its minimum, 5 mm. Reduce a corner radius to move the corner further.";
        // 4.1: a four-point rail (4.0 needs six to ten points).
        string example = Encoding.UTF8.GetString(CfdWorkbench.Cli.Cli.ExampleBytes()).Replace("foildsl \"4.0\"", "foildsl \"4.1\"", StringComparison.Ordinal);
        string[] lines = example.Split('\n');
        int le = Array.FindIndex(lines, line => line.TrimStart().StartsWith("leading cv", StringComparison.Ordinal));
        int te = Array.FindIndex(lines, line => line.TrimStart().StartsWith("trailing cv", StringComparison.Ordinal));
        if (le < 0 || te < 0) throw new InvalidOperationException("fixture: the example has no leading/trailing cv rows");
        lines[le] = "    leading cv { degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.33, 0), (0.67, 12), (1, 26)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"] }";
        lines[te] = "    trailing cv { degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 112.4), (0.33, 112.4), (0.67, 100), (1, 86)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"] }";
        WithShell((controller, host, window) =>
        {
            Pump(controller.OpenFoilAsync(Encoding.UTF8.GetBytes(string.Join('\n', lines)), "Ruling 285 fixture"));
            Ready(controller, window);
            if (!controller.AcceptedSource.Contains("(0.67, 12)", StringComparison.Ordinal))
                throw new InvalidOperationException("fixture: the A3 rails did not open: " + controller.Status);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", 0.018)) is not CommitOutcome.Committed ||
                Pump(controller.ApplyTipCornerRadiusAsync("trailing", 0.030)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE 18 mm, TE 30 mm");
            var state = Ready(controller, window);
            if (state.FlatTipEdgeMeters is not { } flat0 || !(flat0 >= 0.010)) throw new InvalidOperationException("fixture: a flat over 10 mm, got " + state.FlatTipEdgeMeters);
            string before = controller.AcceptedSource;

            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var point = controller.Planform!.Leading.Points[2];
            canvas.SelectPoint(new PointRef("leading", point.Id), false, false);
            Settle(window);
            var start = canvas.ScreenPoint(point);
            var past = canvas.ScreenPoint(point with { Ordinate = point.Ordinate + 0.08 });
            var pointer = new Pointer(1, PointerType.Mouse, true);
            Press(canvas, pointer, start);
            Move(canvas, pointer, start + (past - start) / 4);
            controller.FlushGestureFrame();
            Move(canvas, pointer, past);
            controller.FlushGestureFrame();
            Settle(window);
            if (controller.GestureLimit is not { FlatTipEdge: true } || controller.GestureLimitText != Hold || controller.Status != Hold)
                throw new InvalidOperationException($"The drag holds with RTIP2-COPY-11: limit {controller.GestureLimit}, strip '{controller.Status}'");
            double moved = controller.Planform!.Leading.Points[2].Ordinate - point.Ordinate;
            if (!(moved > 0.01 && moved < 0.075)) throw new InvalidOperationException($"The point stops short of the pointer: moved {moved * 1e3:F3} mm of 80 mm");
            if (controller.AcceptedSource != before) throw new InvalidOperationException("A held frame must not commit");

            Release(canvas, pointer, past);
            WaitIdle(controller, window);
            var held = Ready(controller, window);
            if (controller.AcceptedSource == before || controller.GestureLimit is not null)
                throw new InvalidOperationException("The release commits the held place and clears the hold: " + controller.Status);
            if (held.FlatTipEdgeMeters is not { } flat || !(flat >= 0.005 - 1e-9) || !(flat <= 0.005 + 2e-5))
                throw new InvalidOperationException($"The committed flat is the minimum: {held.FlatTipEdgeMeters}");
            controller.Undo();
            WaitIdle(controller, window);
            if (controller.AcceptedSource != before) throw new InvalidOperationException("The held drag is one undo step");
        });
    }

    /// <summary>
    /// Ruling 288 through the real plan-canvas pointer on the default example wing (a 120 mm rectangle): with a 40 mm LE
    /// corner, dragging the LE's last interior point aft stops where the blend's start reaches it, the strip says the
    /// proposed blend hold copy, and the release commits the held place as one undo step instead of being refused.
    /// </summary>
    private static void CheckInteriorDragHoldsAtBlend()
    {
        const string Hold = "The LE blend reaches its last control point. Reduce a corner radius to move further.";
        WithShell((controller, host, window) =>
        {
            Ready(controller, window);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", 0.040)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE 40 mm");
            Ready(controller, window);
            string before = controller.AcceptedSource;

            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var point = controller.Planform!.Leading.Points[^2];
            canvas.SelectPoint(new PointRef("leading", point.Id), false, false);
            Settle(window);
            var start = canvas.ScreenPoint(point);
            var past = canvas.ScreenPoint(point with { Ordinate = point.Ordinate + 0.05 });
            var pointer = new Pointer(1, PointerType.Mouse, true);
            Press(canvas, pointer, start);
            Move(canvas, pointer, past);
            controller.FlushGestureFrame();
            Settle(window);
            if (controller.GestureLimit is not { Kind: GestureLimitKind.BlendStart, Rail: "leading" } || controller.GestureLimitText != Hold || controller.Status != Hold)
                throw new InvalidOperationException($"The drag holds with the blend hold copy: limit {controller.GestureLimit}, strip '{controller.Status}'");
            double moved = controller.Planform!.Leading.Points[^2].Ordinate - point.Ordinate;
            if (!(moved > 0 && moved < 0.045)) throw new InvalidOperationException($"The point stops short of the pointer: moved {moved * 1e3:F3} mm of 50 mm");

            Release(canvas, pointer, past);
            WaitIdle(controller, window);
            var held = Ready(controller, window);
            if (controller.AcceptedSource == before || controller.GestureLimit is not null)
                throw new InvalidOperationException("The release commits the held place and clears the hold: " + controller.Status);
            if (held.FlatTipEdgeMeters is null) throw new InvalidOperationException("The committed blends fit their edges");
            controller.Undo();
            WaitIdle(controller, window);
            if (controller.AcceptedSource != before) throw new InvalidOperationException("The held drag is one undo step");
        });
    }

    /// <summary>
    /// PERF-BUDGET-UNMEASURED (spec rounded-wing-tips.md A7: "Dragging a corner or radius handle keeps the plan view ≥ 60 fps"):
    /// the frame time a user sees while an interior point drag is held at a tip-corner limit. Ruling 288's fixture (example
    /// wing, LE corner 40 mm) drags the LE's last interior point aft through the real plan-canvas pointer in the real
    /// <see cref="MainWindow"/> (its menu and title refresh on Changed and SelectionChanged run in the frame): 60 steps out to
    /// 1.2 × <paramref name="reach"/>, past the blend-start hold, and 60 steps back to the press. The same drag runs once
    /// first and is released and undone, so the sampled frames are warm (JIT tier-0 frames are not the user's steady frame,
    /// report held-drag-frame-cost.md §4.4). One frame is the pointer move, the dispatcher jobs it posts (the Render-priority
    /// gesture flush and what it fans out to), one layout pass and a render of the plan canvas at the window's
    /// <c>RenderScaling</c>. A frame still under the drag threshold is not sampled; the rest are classed free or held by
    /// <see cref="WorkbenchController.GestureLimit"/> after the frame. It prints <c>MEASURE plan held-drag frame ms</c> with the
    /// p95, median and max of each class, the canvas size and the scale. Spec A7's 16.7 ms is the target and is not met; the
    /// check holds Ruling 291's regression ceilings, lowered by track J to its worst full-gate p95 + 20 % (gates of 2026-12-04:
    /// held 17.19 / 16.00 / 17.41, free 129.42 / 134.61 / 129.35 ms): held p95 ≤ 20.9 ms. Track M lowered the free ceiling
    /// from its 3 gates (2026-12-07: free 122.49 / 125.89 / 122.86 ms; held 17.80 / 19.11 / 19.03, whose + 20 % is above
    /// 20.9, so the held ceiling stays): free p95 ≤ 151.1 ms.
    /// Track Q (2026-12-08: free 118.99 / 110.56 / 114.72; held 20.00 / 17.94 / 19.67 ms): free p95 ≤ 142.8 ms, held p95 ≤ 20.9 ms.
    /// Ruling 304 (2026-12-08, track T): the ceilings are the worst p95 over every recorded run at the head + 20 % (held 11.82,
    /// free 115.10 ms; 3 gates alone gave 7.0 / 115.4, which noise would fail): held p95 ≤ 14.2 ms, free p95 ≤ 138.1 ms.
    /// A ceiling is only ever lowered.
    /// </summary>
    private static void CheckHeldDragFrames(double reach)
    {
        var controller = new WorkbenchController();
        Pump(controller.OpenExampleAsync());
        var window = new MainWindow(new PreferenceStore(TestTemp.NewDirectory("held-drag-prefs-"), () => new ProjectStore()), controller);
        try
        {
            window.Show();
            Settle(window);
            var host = (ShellHost)window.Content!;
            Ready(controller, window);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", 0.040)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE 40 mm");
            Ready(controller, window);
            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            double scale = window.RenderScaling;
            var size = new PixelSize((int)Math.Ceiling(canvas.Bounds.Width * scale), (int)Math.Ceiling(canvas.Bounds.Height * scale));
            var dpi = new Vector(96 * scale, 96 * scale);
            // One surface for every frame, as the compositor keeps one: a fresh 6 MB bitmap per frame forced a gen-2 GC every ~6 frames
            // (native memory pressure) that the app never pays, and it showed as 50-65 ms render spikes.
            using var bitmap = new RenderTargetBitmap(size, dpi);
            const int Steps = 60;
            const double Out = 1.2;
            // MainWindow's menu refresh re-queries every menu command (CanExecuteChanged), counted on one of them: during the drag
            // frames and after the release.
            static IEnumerable<NativeMenuItem> Items(NativeMenu? level) =>
                level?.Items.OfType<NativeMenuItem>().SelectMany(item => Items(item.Menu).Prepend(item)) ?? [];
            var menuCommand = Items(NativeMenu.GetMenu(window)).First(item => item.Command is not null).Command!;
            int menuDuring = 0, menuAfter = 0;
            bool released = false;
            menuCommand.CanExecuteChanged += (_, _) => { if (released) menuAfter++; else menuDuring++; };

            List<(bool Held, double Total, double Update, double Render)> Drag(out double moved, out GestureLimit? limit, out int selectionChanges, out int resizes)
            {
                var point = controller.Planform!.Leading.Points[^2];
                canvas.SelectPoint(new PointRef("leading", point.Id), false, false);
                Settle(window);
                var start = canvas.ScreenPoint(point);
                var end = canvas.ScreenPoint(point with { Ordinate = point.Ordinate + Out * reach });
                var pointer = new Pointer(1, PointerType.Mouse, true);
                var frames = new List<(bool Held, double Total, double Update, double Render)>();
                Press(canvas, pointer, start);
                Settle(window);
                ShellEvents.Clear();
                moved = 0;
                limit = null;
                menuDuring = menuAfter = 0;
                released = false;
                int selections = 0;
                int sizes = 0;
                void CountSize(object? sender, SizeChangedEventArgs e) => sizes++;
                canvas.SizeChanged += CountSize;
                void CountSelection() => selections++;
                controller.SelectionChanged += CountSelection;
                for (int step = 1; step <= 2 * Steps; step++)
                {
                    double t = step <= Steps ? step / (double)Steps : (2 * Steps - step) / (double)Steps;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    Move(canvas, pointer, start + (end - start) * t);
                    Dispatcher.UIThread.RunJobs();
                    controller.FlushGestureFrame();
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    double update = clock.Elapsed.TotalMilliseconds;
                    bitmap.Render(canvas);
                    double total = clock.Elapsed.TotalMilliseconds;
                    if (controller.Gesture == GestureState.Pressed) continue;
                    frames.Add((controller.GestureLimit is not null, total, update, total - update));
                    if (step == Steps)
                    {
                        moved = controller.Planform!.Leading.Points[^2].Ordinate - point.Ordinate;
                        limit = controller.GestureLimit;
                    }
                }
                controller.SelectionChanged -= CountSelection;
                canvas.SizeChanged -= CountSize;
                resizes = sizes;
                released = true;
                selectionChanges = selections;
                Release(canvas, pointer, start);
                WaitIdle(controller, window);
                return frames;
            }

            // Warm-up: the same drag, released and undone. Its frames are not sampled.
            var warmSource = controller.AcceptedSource;
            Drag(out _, out _, out _, out _);
            if (controller.AcceptedSource != warmSource)
            {
                controller.Undo();
                WaitIdle(controller, window);
            }
            if (controller.AcceptedSource != warmSource) throw new InvalidOperationException("fixture: the warm-up drag did not undo");

            var frames = Drag(out double moved, out var limit, out int selectionChanges, out int resizes);
            var free = frames.Where(f => !f.Held).ToList();
            var held = frames.Where(f => f.Held).ToList();
            // The controller's own split of the update phase (the session's gesture update versus the preview estimates), and
            // the shell events the drag emitted by name (the ring keeps 256, so a total of 256 means it saturated).
            var events = ShellEvents.Read();
            var gesture = events.LastOrDefault(item => item.Name == "gesture.end");
            string names = string.Join(",", events.GroupBy(item => item.Name).Select(group => $"{group.Key}={group.Count()}"));
            string split = (gesture is null ? "gesture.end not recorded" : FormattableString.Invariant(
                $"gesture.end update_p95 {gesture.UpdateP95Ms:F2} estimates_p95 {gesture.EstimatesP95Ms:F2} frames {gesture.Frames} three_d_visible {gesture.ThreeDVisible} fanout [{gesture.Fanout}]")) +
                $"; events {events.Count} [{names}]";
            var surfaces = events.Where(item => item.Name == "view.surface").Select(item => item.DurationMilliseconds).Order().ToArray();
            if (surfaces.Length > 0)
                split += FormattableString.Invariant($"; view.surface ms median {surfaces[surfaces.Length / 2]:F2} max {surfaces[^1]:F2}");
            Console.WriteLine(FormattableString.Invariant(
                $"MEASURE plan held-drag frame ms (warm): free {FrameStats(free)}; held {FrameStats(held)}; canvas {canvas.Bounds.Width:F0}x{canvas.Bounds.Height:F0} DIP at scale {scale:F2} = bitmap {size.Width}x{size.Height} px; moved {moved * 1e3:F2} mm of {Out * reach * 1e3:F0} mm; limit {limit?.Kind.ToString() ?? "none"}; {split}"));
            if (!(moved > 1e-4)) throw new InvalidOperationException($"The drag did not move the point: {moved * 1e3:F3} mm");
            if (held.Count < 40) throw new InvalidOperationException($"Too few held frames sampled: {held.Count}, expected ≥ 40");
            if (free.Count < 20) throw new InvalidOperationException($"Too few free frames sampled: {free.Count}, expected ≥ 20");
            // F1: a reconcile that keeps every selected point keeps the selection, so a drag raises no SelectionChanged.
            if (selectionChanges != 0) throw new InvalidOperationException($"The {2 * Steps}-frame drag raised SelectionChanged {selectionChanges} times, expected 0");
            // The Tracing strip under the plan wraps: a strip that showed the hover text and then the drag readout in one frame changed
            // height twice, so the canvas was resized twice and rebuilt its plan twice (UpdatePlan, ~10.8 ms per frame). Once is real: the
            // readout replaces the shorter point reading when the drag opens.
            if (resizes > 1) throw new InvalidOperationException($"The {2 * Steps}-frame drag resized the plan canvas {resizes} times, expected at most 1");
            // A pointer drag changes no menu command's enablement (the draft is not committed, the selection is fixed): the menu is
            // refreshed by the release, not by each frame (~11.8 ms a free frame).
            if (menuDuring != 0 || menuAfter == 0)
                throw new InvalidOperationException($"The menu was refreshed {menuDuring} times during the {2 * Steps}-frame drag and {menuAfter} after the release, expected 0 and at least 1");
            // Every held frame after the first of its run (it enters the hold) whose next frame was sampled: the controller
            // counts a frame's window when the next frame opens it.
            int steadyHeld = Enumerable.Range(1, frames.Count - 2).Count(i => frames[i].Held && frames[i - 1].Held);
            ExpectHeldFanout(gesture?.Fanout, steadyHeld);
            // Last, so that a run forgiven for its free ceiling (TwoOfThree) has passed every other assertion.
            // Ruling 291: regression ceilings, not spec A7 (16.7 ms is the target, not met).
            const double HeldP95Ceiling = 14.2, FreeP95Ceiling = 138.1;
            double heldP95 = Percentile(held.Select(f => f.Total).Order().ToArray(), 0.95);
            double freeP95 = Percentile(free.Select(f => f.Total).Order().ToArray(), 0.95);
            if (!(heldP95 <= HeldP95Ceiling) || !(freeP95 <= FreeP95Ceiling))
            {
                string over = FormattableString.Invariant(
                    $"Ruling 291 ceilings: held p95 {heldP95:F2} ms (ceiling {HeldP95Ceiling}), free p95 {freeP95:F2} ms (ceiling {FreeP95Ceiling})");
                throw !(heldP95 <= HeldP95Ceiling) ? new InvalidOperationException(over) : new FreeDragOverCeilingException(over);
            }
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// Ruling 292 follow-up (track M): during a moving drag each pane rewrites only what changed, synchronously. The fixture is
    /// the held-drag frame check's (MainWindow, example wing, LE corner 40 mm, the LE's last interior point dragged through the
    /// plan canvas), but the drag stays inside the limit, so every sampled frame is free. A frame is the same as that check's:
    /// the move, the dispatcher jobs, the gesture flush and one layout pass. Every local-value Avalonia property change in the
    /// window is recorded; a write whose value at the frame's end equals its value at the frame's start (an equal new
    /// instance included) rewrote an unchanged value, and must be 0. Positive control: each frame whose draft differs from the
    /// frame before it changes a value of the Properties pane. Two moves less than a pixel apart can make the same draft, and
    /// such a frame has nothing to write. With <c>CFD_PANE_CAPTURE=&lt;file&gt;</c> it also writes every text in the window after
    /// each frame and after the release, with no extra settle, and the estimate doubles as bits: the byte-identical
    /// comparison against main.
    /// </summary>
    private static void CheckMovingDragWrites()
    {
        // FR-073/FR-087, cause: the view plates' text and automation name change with the surface build ("· Updating…" while the
        // build lags, cleared when it lands). A build that landed inside a measured frame wrote the plates twice (A, B, A), which a
        // frame's before/after compare reads as an unchanged write; one that landed after it left the frame with its one real change.
        // Which happened depended on the machine's load, in both directions (also a frame with no change at all). So the builds are
        // held while a frame is measured and let land, outside the window, before the next frame (a longer wait would not remove it).
        var held = new HeldSurfaces();
        var controller = new WorkbenchController(surfaceCompute: held.Compute);
        Pump(controller.OpenExampleAsync());
        var window = new MainWindow(new PreferenceStore(TestTemp.NewDirectory("pane-writes-prefs-"), () => new ProjectStore()), controller);
        var recorder = new WriteRecorder();
        string? capturePath = Environment.GetEnvironmentVariable("CFD_PANE_CAPTURE");
        var capture = capturePath is null ? null : new StringBuilder();
        try
        {
            window.Show();
            Settle(window);
            var host = (ShellHost)window.Content!;
            Ready(controller, window);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", 0.040)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE 40 mm");
            Ready(controller, window);
            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var point = controller.Planform!.Leading.Points[^2];
            canvas.SelectPoint(new PointRef("leading", point.Id), false, false);
            Settle(window);
            var start = canvas.ScreenPoint(point);
            var end = canvas.ScreenPoint(point with { Ordinate = point.Ordinate + 0.010 });
            var pointer = new Pointer(1, PointerType.Mouse, true);
            Press(canvas, pointer, start);
            Settle(window);
            held.Hold();
            void LandHeldSurfaces()
            {
                held.LetGo();
                var wait = System.Diagnostics.Stopwatch.StartNew();
                // SurfaceUpdating, not SurfaceBehind: "behind" is false for the first 250 ms, so that wait ended at once and the
                // build landed inside or outside the next frame by chance (VIEW-READ-AFTER-A-FIXED-PUMP).
                while (controller.SurfaceUpdating)
                {
                    if (wait.Elapsed > TimeSpan.FromSeconds(30)) throw new InvalidOperationException("a held surface build did not land within 30 s");
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(1);
                }
                Dispatcher.UIThread.RunJobs();
                held.Hold();
            }
            LandHeldSurfaces();   // a build from before the drag lands before the first measured frame, not inside it
            const int Steps = 16;
            var unchanged = new List<string>();
            var reads = new List<string>();
            var afterWrite = new List<string>();
            int sampled = 0, leastChanged = int.MaxValue;
            var changedByFrame = new List<string>();
            var silent = new List<int>();
            int differed = 0;
            byte[] Shown() => controller.Draft?.Bytes ?? Encoding.UTF8.GetBytes(controller.AcceptedSource);
            long Sequence() => controller.LocalEvents.LastOrDefault()?.Sequence ?? 0;
            for (int step = 1; step <= Steps; step++)
            {
                recorder.Watch(window);
                long mark = Sequence();
                recorder.Begin();
                long panesBefore = host.PaneRefreshes;
                byte[] before = Shown();
                Move(canvas, pointer, start + (end - start) * (step / (double)Steps));
                Dispatcher.UIThread.RunJobs();
                controller.FlushGestureFrame();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var (same, changed) = recorder.End();
                capture?.Append(Capture(window, controller, $"frame {step}"));
                LandHeldSurfaces();
                if (controller.Gesture != GestureState.Dragging || controller.GestureLimit is not null) continue;
                sampled++;
                if (!Shown().AsSpan().SequenceEqual(before))
                {
                    differed++;
                    if (recorder.PaneChanged == 0) silent.Add(step);
                }
                leastChanged = Math.Min(leastChanged, changed);
                changedByFrame.Add($"{step}:{changed}@gen{controller.Draft?.Generation}/panes+{host.PaneRefreshes - panesBefore}");
                unchanged.AddRange(same.Select(item => $"frame {step}: {item}"));
                // FR-087: a chance failure must name its cause from its own output: the frame, the property, where it was first written.
                foreach (string detail in recorder.UnchangedDetail) Console.WriteLine($"DIAG moving-drag frame {step} unchanged write: {detail}");
                // A write starts a new view: the frame that begins the drag reads the accepted state before the begin and once after it,
                // so only the reads after a frame's last write are counted against the one-read rule.
                var frameEvents = controller.LocalEvents.Where(item => item.Sequence > mark).ToList();
                int lastWrite = frameEvents.FindLastIndex(item => item.Operation == "document.begin");
                reads.AddRange(frameEvents.Select(item => $"frame {step}: {item.Operation}"));
                afterWrite.AddRange(frameEvents.Skip(lastWrite + 1).Select(item => $"frame {step}: {item.Operation}"));
                // The dirty marker on a drag frame comes from the controller's draft: it must be the session's.
                if (controller.ActiveSession.Snapshot().Draft is not { } sessionDraft || controller.Draft is not { } mirror ||
                    sessionDraft.Id != mirror.Id || sessionDraft.Generation != mirror.Generation)
                    throw new InvalidOperationException($"frame {step}: the controller's draft is not the session's");
            }
            long released = Sequence();
            Release(canvas, pointer, end);
            capture?.Append(Capture(window, controller, "release"));
            WaitIdle(controller, window);
            // The release commits and refreshes every pane from the session, so it records the Setup reads: the control for that count.
            int releaseEvents = controller.LocalEvents.Count(item => item.Sequence > released);
            int releaseSetupReads = controller.LocalEvents.Count(item => item.Sequence > released && SetupReads.Contains(item.Operation));
            int frameSetupReads = reads.Count(item => SetupReads.Contains(item[(item.IndexOf(':') + 2)..]));
            capture?.Append(Capture(window, controller, "idle"));
            if (capturePath is not null) File.WriteAllText(capturePath, capture!.ToString());
            string top = string.Join("; ", unchanged.Select(item => item[(item.IndexOf(':') + 2)..]).GroupBy(key => key)
                .OrderByDescending(group => group.Count()).Take(12).Select(group => $"{group.Key} ×{group.Count()}"));
            Console.WriteLine($"MEASURE moving-drag writes: {sampled} free frames, unchanged-value writes {unchanged.Count} " +
                              $"({(sampled == 0 ? 0 : unchanged.Count / (double)sampled):F1} a frame), least changed-value writes in a frame {leastChanged}, [{string.Join(" ", changedByFrame)}]; top: {top}; " +
                              $"session events in free frames {reads.Count} [{string.Join(",", reads.Select(item => item[(item.IndexOf(':') + 2)..]).GroupBy(op => op).Select(group => $"{group.Key}={group.Count()}"))}], after the release {releaseEvents}");
            Console.WriteLine($"MARGIN T_TC_PaneRefresh changed={differed - silent.Count} differed={differed} free={sampled} limit=every-differing-free-frame-changes-a-pane-value");
            if (sampled < Steps / 2) throw new InvalidOperationException($"Only {sampled} of {Steps} frames were free drag frames");
            var failures = new List<string>();
            // Positive control (FR-087, Ruling 335): the recorder saw the panes follow the drag. A pane value, because the Tracing
            // strip is written by the canvas's own pointer move, with or without a pane refresh.
            if (differed < Steps / 4) failures.Add($"positive control: only {differed} of {sampled} free drag frames changed the draft");
            if (silent.Count > 0) failures.Add($"positive control: a free drag frame changed the draft and no pane value (frames {string.Join(",", silent)}; changed-value writes by frame: {string.Join(" ", changedByFrame)})");
            if (releaseSetupReads < 1) failures.Add("positive control: the release recorded no Setup read");
            // Every pane, the status strip included (track Q), rewrites nothing unchanged.
            if (unchanged.Count > 0) failures.Add($"{unchanged.Count} unchanged-value writes in {sampled} free frames: {top}");
            // A drag changes only the draft: the Setup state (the accepted revision's envelope, the setup record, the recipe status)
            // is read again by the release's refresh, not by each frame.
            if (frameSetupReads > 0) failures.Add($"{frameSetupReads} Setup session reads in {sampled} free frames, expected 0");
            // Track Q: a frame changes only the draft, so every pane reads the accepted state from one read of each kind a frame.
            var repeated = afterWrite.Where(item => AcceptedReads.Contains(item[(item.IndexOf(':') + 2)..])).GroupBy(item => item)
                .Where(group => group.Count() > 1).Select(group => $"{group.Key} x{group.Count()}").ToList();
            if (repeated.Count > 0)
                failures.Add($"{repeated.Count} accepted-state reads repeated within a free frame (at most 1 of each a frame): {string.Join("; ", repeated.Take(8))}");
            if (failures.Count > 0) throw new InvalidOperationException(string.Join(" | ", failures));
        }
        finally
        {
            held.LetGo();
            recorder.Dispose();
            window.Close();
        }
    }

    /// <summary>
    /// Track Q, TA C8: after every edit kind, and inside every drag frame's broadcast, the estimates equal a from-scratch
    /// WingEstimates.From of the bytes the frame shows (bit for bit) and the frame's accepted-state reads equal the session's.
    /// Rows: drag frames, a recovery capture between frames, a failed frame estimate (none shown, its code in gesture.end),
    /// release, undo, redo, field entry, add point, tip-mode change, Esc-cancel, and a second source dragged to the same
    /// draft generation as the first.
    /// </summary>
    private static void CheckFrameReadsFromScratch()
    {
        var controller = new WorkbenchController();
        Pump(controller.OpenExampleAsync());
        var window = new MainWindow(new PreferenceStore(TestTemp.NewDirectory("frame-reads-prefs-"), () => new ProjectStore()), controller);
        var rows = new List<string>();
        var failures = new List<string>();
        int inFrame = 0;
        string? inFrameMismatch = null;
        static string Bits(WingEstimates? estimates) => estimates is null ? "none" : string.Join(",", typeof(WingEstimates).GetProperties()
            .Where(property => property.PropertyType == typeof(double))
            .Select(property => BitConverter.DoubleToInt64Bits((double)property.GetValue(estimates)!).ToString("X16", System.Globalization.CultureInfo.InvariantCulture)));
        string? ReadsDiffer()
        {
            var session = controller.ActiveSession;
            var view = session.Snapshot();
            if (controller.HasRecovery != (view.Recovery is not null)) return "HasRecovery";
            if (controller.AcceptedSource != Encoding.UTF8.GetString(view.Source)) return "AcceptedSource";
            if (controller.CompareRuns.Runs.Count != session.ReadRuns().Runs.Count) return "runs";
            if (controller.HasNotebookSession != (controller.IsNotebook || session.ReadNotebookSession() is not null)) return "notebook";
            return null;
        }
        // A pane inside the frame's broadcast: its reads must be the session's (the in-frame half of every drag row).
        void Observe()
        {
            if (controller.Gesture != GestureState.Dragging) return;
            inFrame++;
            inFrameMismatch ??= ReadsDiffer();
        }
        void Row(string name, bool preview)
        {
            var session = controller.ActiveSession;
            WingEstimates? scratch;
            try
            {
                scratch = preview && controller.Draft is { } shown ? WingEstimates.From(shown.Bytes, "preview", shown.Generation)
                    : WingEstimates.From(session.Snapshot().Source, "accepted", 0);
            }
            catch (ContractError) { scratch = null; }
            bool same = Bits(controller.Estimates) == Bits(scratch);
            string? reads = ReadsDiffer() ?? inFrameMismatch;
            rows.Add($"{name}: estimates {(same ? "same" : "DIFFER")}, reads {reads ?? "same"}");
            if (!same || reads is not null) failures.Add($"{name} ({(same ? "" : "estimates ")}{reads})");
            inFrameMismatch = null;
        }
        PlanCanvas Canvas() => ((ShellHost)window.Content!).GetVisualDescendants().OfType<PlanCanvas>().First();
        // Presses the LE's last interior point and moves it aft in frames; returns the pointer, the canvas and the end point.
        (Pointer Pointer, PlanCanvas Canvas, Point End) Drag(int frames, string label, Action<int>? between = null)
        {
            var canvas = Canvas();
            var point = controller.Planform!.Leading.Points[^2];
            canvas.SelectPoint(new PointRef("leading", point.Id), false, false);
            Settle(window);
            var start = canvas.ScreenPoint(point);
            var end = canvas.ScreenPoint(point with { Ordinate = point.Ordinate + 0.010 });
            var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            Press(canvas, pointer, start);
            Settle(window);
            for (int step = 1; step <= frames; step++)
            {
                between?.Invoke(step);
                Move(canvas, pointer, start + (end - start) * (step / 16.0));
                Dispatcher.UIThread.RunJobs();
                controller.FlushGestureFrame();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                if (controller.Gesture == GestureState.Dragging && controller.GestureLimit is null && controller.EstimateOf == (Func<byte[], string, long, WingEstimates>)WingEstimates.From)
                    Row($"{label} frame {step}", preview: true);
            }
            return (pointer, canvas, end);
        }
        controller.Changed += Observe;
        try
        {
            window.Show();
            Settle(window);
            Ready(controller, window);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", 0.040)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE 40 mm");
            Ready(controller, window);
            Row("fixture", preview: false);
            // A recovery capture between frames 9 and 10 is a session write: frame 10 must read it, not frame 9's view.
            // Frame 12's estimate fails: the frame shows none, never frame 11's, and the code reaches gesture.end.
            var drag = Drag(14, "drag", step =>
            {
                if (step == 10) controller.ActiveSession.CaptureRecovery();
                controller.EstimateOf = step == 12 ? (_, _, _) => throw new ContractError("DSL-PATCH") : WingEstimates.From;
                if (step == 13)
                {
                    bool none = controller.Estimates is null;
                    rows.Add($"failed frame estimate: {(none ? "none shown" : "a value shown")}");
                    if (!none) failures.Add("failed frame estimate showed a value");
                }
            });
            controller.EstimateOf = WingEstimates.From;
            Row("after a recovery capture mid-drag", preview: true);
            Release(drag.Canvas, drag.Pointer, drag.End);
            WaitIdle(controller, window);
            Row("release", preview: false);
            string? codes = CfdWorkbench.Desktop.Shell.ShellEvents.Read().LastOrDefault(item => item.Name == "gesture.end")?.EstimateErrors;
            rows.Add($"gesture.end estimate errors: {codes ?? "none"}");
            if (codes != "DSL-PATCH x1") failures.Add($"gesture.end estimate errors '{codes}', expected 'DSL-PATCH x1'");
            controller.Undo();
            WaitIdle(controller, window);
            Row("undo", preview: false);
            controller.Redo();
            WaitIdle(controller, window);
            Row("redo", preview: false);
            _ = Pump(controller.ApplySpanAsync("1.3"));
            WaitIdle(controller, window);
            Row("field entry (span)", preview: false);
            _ = Pump(controller.ApplyPointCommandAsync(new PointCommand.AddPoint("trailing", 0.5)));
            WaitIdle(controller, window);
            Row("add point", preview: false);
            _ = Pump(controller.ApplyTipCapAsync("open"));
            WaitIdle(controller, window);
            Row("tip-mode change", preview: false);
            _ = Drag(8, "cancelled drag");
            long generationA = controller.Draft?.Generation ?? -1;
            _ = Pump(controller.EndGestureAsync(GestureEnd.Escape));
            WaitIdle(controller, window);
            Row("Esc-cancel", preview: false);
            // A second source, dragged to the same draft generation: every value must be its own, never the first source's.
            var opened = Pump(controller.OpenAsync(Path.GetFullPath("docs/examples/foildsl/foil-basic.foil")));
            if (opened is OpenOutcome.NeedsIds ids)
            {
                string withIds = Path.Combine(TestTemp.NewDirectory("frame-reads-second-"), "second.foil");
                File.WriteAllBytes(withIds, ids.Candidate);
                opened = Pump(controller.OpenAsync(withIds));
            }
            if (opened is not OpenOutcome.Opened)
                throw new InvalidOperationException($"fixture: open foil-basic: {opened}");
            Ready(controller, window);
            Row("second source opened", preview: false);
            var second = Drag(8, "second source");
            rows.Add($"same generation: first {generationA}, second {controller.Draft?.Generation}");
            if (controller.Draft?.Generation != generationA) failures.Add($"the second drag reached generation {controller.Draft?.Generation}, not {generationA}");
            Release(second.Canvas, second.Pointer, second.End);
            WaitIdle(controller, window);
            Row("second source release", preview: false);
            Console.WriteLine($"MEASURE frame reads from scratch: {rows.Count} rows, {inFrame} in-frame reads checked; " + string.Join(" | ", rows));
            if (inFrame < 10) failures.Add($"only {inFrame} in-frame observations");
            if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
        }
        finally
        {
            controller.Changed -= Observe;
            window.Close();
        }
    }

    /// <summary>
    /// Track Q: the status strip parses its kind icon only when the kind changes. A report of the same kind leaves the icon's
    /// geometry as it was (no write); a report of another kind writes a new one (the positive control), and so does a return.
    /// </summary>
    private static void CheckStatusIconWrites()
    {
        var strip = new StatusStrip();
        var icon = strip.FindControl<Avalonia.Controls.Shapes.Path>("StatusKindIcon") ?? throw new InvalidOperationException("no StatusKindIcon");
        int writes = 0;
        icon.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Shapes.Path.DataProperty) writes++; };
        strip.Show(new StatusReport("first", ReportKind.Info));
        int afterFirst = writes;
        var shown = icon.Data;
        strip.Show(new StatusReport("second", ReportKind.Info));
        if (writes != afterFirst || !ReferenceEquals(icon.Data, shown))
            throw new InvalidOperationException($"a same-kind report wrote the icon {writes - afterFirst} times, expected 0");
        strip.Show(new StatusReport("careful", ReportKind.Warning));
        if (writes != afterFirst + 1 || ReferenceEquals(icon.Data, shown))
            throw new InvalidOperationException($"positive control: a Warning after Info wrote the icon {writes - afterFirst} times, expected 1");
        strip.Show(new StatusReport("back", ReportKind.Info));
        if (writes != afterFirst + 2)
            throw new InvalidOperationException($"positive control: Info after Warning wrote the icon {writes - afterFirst - 1} times, expected 1");
        Console.WriteLine($"MEASURE status icon writes: same kind 0, kind changes 2 of 2");
    }

    /// <summary>
    /// Records every local-value property change on the objects it watches, per frame: the value before the frame's first change
    /// and after its last. A key whose two values are equal (<see cref="SameValue"/>) was rewritten with what it already held.
    /// </summary>
    // The session operations SetupController.RefreshFromSession records (and no other reader on a drag frame).
    private static readonly HashSet<string> SetupReads = ["document.envelope", "document.read-setup", "document.recipe-status"];
    // The accepted-state reads the panes make on a drag frame (track Q): each kind is read at most once a frame.
    private static readonly HashSet<string> AcceptedReads = ["document.snapshot", "document.read-runs", "document.read-experiments",
        "document.read-notebook-session", "document.read-cfd-ledger", "document.revision-of"];

    private sealed class WriteRecorder : IDisposable
    {
        private readonly HashSet<AvaloniaObject> watched = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<(AvaloniaObject Owner, AvaloniaProperty Property), (object? Before, object? After)> frame = new();
        private readonly Dictionary<(AvaloniaObject Owner, AvaloniaProperty Property), string> firstWrite = new();
        private bool open;

        /// <summary>FR-087: for each unchanged-value write of the last frame, its name and the stack of its first write, so a chance failure names its cause.</summary>
        public List<string> UnchangedDetail { get; } = [];

        /// <summary>The last frame's changed values that belong to the Properties pane.</summary>
        public int PaneChanged { get; private set; }

        public void Watch(Window window)
        {
            foreach (var item in window.GetSelfAndVisualDescendants().Cast<AvaloniaObject>()
                         .Concat(window.GetSelfAndLogicalDescendants().Cast<AvaloniaObject>()))
                if (watched.Add(item)) item.PropertyChanged += OnChanged;
        }

        public void Begin()
        {
            frame.Clear();
            firstWrite.Clear();
            open = true;
        }

        public (List<string> Unchanged, int Changed) End()
        {
            open = false;
            var unchanged = frame.Where(entry => SameValue(entry.Value.Before, entry.Value.After)).ToList();
            PaneChanged = frame.Count(entry => !SameValue(entry.Value.Before, entry.Value.After) &&
                Describe(entry.Key.Owner, entry.Key.Property).StartsWith("PropertiesPane/", StringComparison.Ordinal));
            UnchangedDetail.Clear();
            UnchangedDetail.AddRange(unchanged.Select(entry => Describe(entry.Key.Owner, entry.Key.Property) + "\n" + firstWrite.GetValueOrDefault(entry.Key, "")));
            return (unchanged.Select(entry => Describe(entry.Key.Owner, entry.Key.Property)).ToList(), frame.Count - unchanged.Count);
        }

        private void OnChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            // A read-only property is the control's own computed state (a scroll extent), not a write the product made.
            if (!open || e.Property.IsReadOnly || e.Priority != Avalonia.Data.BindingPriority.LocalValue || sender is not AvaloniaObject owner) return;
            var key = (owner, e.Property);
            if (!frame.ContainsKey(key))
                firstWrite[key] = string.Join("\n", new System.Diagnostics.StackTrace(1, false).ToString().Split('\n').Take(14).Select(line => "      " + line.Trim()));
            frame[key] = frame.TryGetValue(key, out var seen) ? (seen.Before, e.NewValue) : (e.OldValue, e.NewValue);
        }

        // A new instance equal by value is not a change: a re-parsed geometry with the same bounds, an equal list.
        private static bool SameValue(object? before, object? after) => Equals(before, after) || (before, after) switch
        {
            (string, _) => false,
            (Avalonia.Media.Geometry a, Avalonia.Media.Geometry b) => a.GetType() == b.GetType() && a.Bounds == b.Bounds,
            (System.Collections.IEnumerable a, System.Collections.IEnumerable b) => a.Cast<object?>().SequenceEqual(b.Cast<object?>()),
            _ => false
        };

        // The owning product control (the nearest CfdWorkbench type above it), then the object and the property.
        private static string Describe(AvaloniaObject owner, AvaloniaProperty property)
        {
            string self = owner is Control control ? $"{control.GetType().Name}#{control.Name}" : owner.GetType().Name;
            string? pane = (owner as Visual)?.GetVisualAncestors().FirstOrDefault(item => item.GetType().Namespace?.StartsWith("CfdWorkbench", StringComparison.Ordinal) == true)?.GetType().Name;
            return $"{pane ?? "-"}/{self}.{property.Name}";
        }

        public void Dispose()
        {
            foreach (var item in watched) item.PropertyChanged -= OnChanged;
            watched.Clear();
        }
    }

    // The byte-identical capture: every text the window shows (visible or not, in tree order) and the estimate doubles as bits.
    private static string Capture(Window window, WorkbenchController controller, string label)
    {
        var text = new StringBuilder().Append("== ").Append(label).Append('\n');
        foreach (var item in window.GetVisualDescendants().OfType<Control>())
        {
            string? value = item switch
            {
                TextBox box => box.Text,
                TextBlock block => block.Text,
                ContentControl { Content: string content } => content,
                _ => null
            };
            if (value is not null)
                text.Append(item.GetType().Name).Append('#').Append(item.Name).Append(item.IsEffectivelyVisible ? " " : " (hidden) ").Append(value).Append('\n');
        }
        if (controller.Estimates is { } estimates)
            foreach (var property in estimates.GetType().GetProperties().Where(property => property.PropertyType == typeof(double)))
                text.Append("estimate ").Append(property.Name).Append(' ')
                    .Append(BitConverter.DoubleToInt64Bits((double)property.GetValue(estimates)!).ToString("X16", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        return text.ToString();
    }

    /// <summary>The nearest-rank p95, the median and the max of a class of frames, and the update and render medians.</summary>
    private static string FrameStats(List<(bool Held, double Total, double Update, double Render)> frames)
    {
        if (frames.Count == 0) return "n=0";
        double[] total = frames.Select(f => f.Total).Order().ToArray();
        double Median(Func<(bool Held, double Total, double Update, double Render), double> part) =>
            frames.Select(part).Order().ElementAt(frames.Count / 2);
        return FormattableString.Invariant(
            $"n={frames.Count} p95 {Percentile(total, 0.95):F2} median {total[total.Length / 2]:F2} max {total[^1]:F2} (update median {Median(f => f.Update):F2}, render median {Median(f => f.Render):F2})");
    }

    private static double Percentile(double[] sorted, double p) => sorted[Math.Max(0, (int)Math.Ceiling(p * sorted.Length) - 1)];

    // F4b (Ruling 290): a held frame after the first changes nothing, so it does no view work: no surface, no pane refresh. The
    // hold is announced once, clears when the pointer comes back inside, and a release while held commits the held position.
    // With `held` (HELD-FRAME-BASELINE-BEFORE-AN-IN-FLIGHT-BUILD), the drag's surface builds are held on the pool until the
    // first held frame, then let go there: a build the moving frames requested lands during the held frames, deterministically.
    private static void CheckHeldFramesQuiet(HeldSurfaces? held)
    {
        WithShell(held is null ? null : held.Compute, (controller, host, window) =>
        {
            Ready(controller, window);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", 0.040)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE 40 mm");
            Ready(controller, window);
            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var point = controller.Planform!.Leading.Points[^2];
            canvas.SelectPoint(new PointRef("leading", point.Id), false, false);
            Settle(window);
            var start = canvas.ScreenPoint(point);
            var end = canvas.ScreenPoint(point with { Ordinate = point.Ordinate + 0.05 });
            var pointer = new Pointer(1, PointerType.Mouse, true);
            Press(canvas, pointer, start);
            Settle(window);
            held?.Hold();
            int announced = 0, heldFrames = 0;
            string? holdText = null;
            double? heldOrdinate = null;
            long panes = 0;
            int surfaces = 0;
            void Frame(double t)
            {
                Move(canvas, pointer, start + (end - start) * t);
                Dispatcher.UIThread.RunJobs();
                controller.FlushGestureFrame();
                window.UpdateLayout();
            }
            for (int step = 1; step <= 40; step++)
            {
                string shown = controller.Status;
                Frame(step / 40.0);
                if (controller.GestureLimit is not { } limit)
                {
                    if (heldFrames > 0) throw new InvalidOperationException($"the hold let go at step {step} while the pointer stayed past the limit");
                    continue;
                }
                if (controller.Status != shown && controller.Status == TipChord.HoldText(limit)) announced++;
                if (++heldFrames == 1)
                {
                    if (held is not null && held.LetGo() == 0)
                        throw new InvalidOperationException("fixture: no surface build was in flight at the first held frame");
                    // The baseline follows the builds requested up to here (HELD-FRAME-BASELINE-BEFORE-AN-IN-FLIGHT-BUILD): a
                    // landing of one of them is the moving frames' mesh, not held-frame work. Later requests are not waited for.
                    Pump(controller.WhenSurfaceSettledAsync());
                    holdText = controller.Status;
                    heldOrdinate = controller.Planform!.Leading.Points[^2].Ordinate;
                    panes = host.PaneRefreshes;
                    surfaces = ShellEvents.Read().Count(item => item.Name == "view.surface");
                }
                else if (controller.Planform!.Leading.Points[^2].Ordinate != heldOrdinate)
                    throw new InvalidOperationException($"the held point moved at step {step}");
            }
            if (heldFrames < 10) throw new InvalidOperationException($"fixture: only {heldFrames} held frames");
            // Every build requested so far lands before the closing count, so a held frame that requested one is counted.
            Pump(controller.WhenSurfaceSettledAsync());
            Settle(window);
            long quietPanes = host.PaneRefreshes - panes;
            int quietSurfaces = ShellEvents.Read().Count(item => item.Name == "view.surface") - surfaces;
            if (quietPanes != 0 || quietSurfaces != 0)
                throw new InvalidOperationException($"{heldFrames - 1} held frames after the first refreshed the panes {quietPanes} times and drew {quietSurfaces} surfaces, expected 0 and 0");
            if (announced != 1) throw new InvalidOperationException($"the hold was announced {announced} times, expected once");

            Frame(0.05);   // back inside the limit
            Settle(window);
            if (controller.GestureLimit is not null || controller.Status == holdText)
                throw new InvalidOperationException($"the hold did not clear inside the limit: limit {controller.GestureLimit}, strip '{controller.Status}'");

            Frame(1.0);    // past the limit again, then release there
            Settle(window);
            if (controller.GestureLimit is null) throw new InvalidOperationException("fixture: the second hold did not hold");
            double releaseHeld = controller.Planform!.Leading.Points[^2].Ordinate;
            Release(canvas, pointer, end);
            WaitIdle(controller, window);
            double committed = controller.Planform!.Leading.Points[^2].Ordinate;
            if (!(Math.Abs(committed - releaseHeld) <= 1e-6))
                throw new InvalidOperationException($"the release committed {committed * 1e3:F4} mm, the hold sat at {releaseHeld * 1e3:F4} mm");
        });
    }

    // Ruling 291, the moving frame: one drag frame is the pointer move, the jobs it posts, a layout pass and a render of the plan
    // canvas into a bitmap (the window's own render pass runs in the jobs). Across free and held frames, the whole plan is
    // drawn at most once per frame: the window's pass and the bitmap replay one drawing. No frame reads the hover (the strip
    // shows the drag's Δ, no tooltip); the release reads it again where the pointer is, on the committed plan.
    private static void CheckDragFrameWork()
    {
        WithShell((controller, host, window) =>
        {
            Ready(controller, window);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", 0.040)) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE 40 mm");
            Ready(controller, window);
            var canvas = host.GetVisualDescendants().OfType<PlanCanvas>().First();
            var point = controller.Planform!.Leading.Points[^2];
            canvas.SelectPoint(new PointRef("leading", point.Id), false, false);
            Settle(window);
            var start = canvas.ScreenPoint(point);
            var end = canvas.ScreenPoint(point with { Ordinate = point.Ordinate + 0.06 });
            var pointer = new Pointer(1, PointerType.Mouse, true);
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(canvas.Bounds.Width), (int)Math.Ceiling(canvas.Bounds.Height)));
            Press(canvas, pointer, start);
            Settle(window);
            int free = 0, held = 0;
            var draws = new List<string>();   // per sampled frame: F or H and the plan draws
            var hovered = new List<string>();
            for (int step = 1; step <= 40; step++)
            {
                long before = canvas.PlanDraws;
                Move(canvas, pointer, start + (end - start) * (step / 40.0));
                Dispatcher.UIThread.RunJobs();
                controller.FlushGestureFrame();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                bitmap.Render(canvas);
                if (controller.Gesture == GestureState.Pressed) continue;
                if (controller.GestureLimit is null) free++; else held++;
                draws.Add((controller.GestureLimit is null ? "F" : "H") + (canvas.PlanDraws - before));
                if (canvas.ProbeText?.Contains("At pointer", StringComparison.Ordinal) != false || canvas.TooltipText is not null)
                    hovered.Add($"step {step}: probe '{canvas.ProbeText}', tooltip '{canvas.TooltipText}'");
            }
            if (free < 5 || held < 5) throw new InvalidOperationException($"fixture: {free} free and {held} held frames, expected 5 of each");
            Release(canvas, pointer, end);
            WaitIdle(controller, window);
            if (draws.Any(frame => frame[1..] is not ("0" or "1"))) throw new InvalidOperationException($"a drag frame drew the whole plan more than once (frame: free/held and draws): {string.Join(" ", draws)}");
            if (hovered.Count > 0) throw new InvalidOperationException($"{hovered.Count} drag frames read the hover: {hovered[0]}");
            string? released = canvas.ProbeText;
            if (released?.StartsWith("At pointer", StringComparison.Ordinal) != true)
                throw new InvalidOperationException($"the hover readout did not return on release: '{released}'");
            // The returned readout is the committed plan's at the station it names.
            var named = System.Text.RegularExpressions.Regex.Match(released, @"from root (\d+\.\d+) mm .* chord (\d+\.\d+) mm");
            double Number(int group) => double.Parse(named.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (!named.Success) throw new InvalidOperationException($"no station and chord in the readout after release: '{released}'");
            var plan = controller.Planform!;
            double chord = Planform.Probe(plan, Number(1) / 1000 / plan.HalfSpanMeters).ChordMeters * 1000;
            if (!(Math.Abs(chord - Number(2)) <= 0.02))
                throw new InvalidOperationException($"the readout after release names chord {Number(2)} mm at {Number(1)} mm, the committed plan has {chord:F3} mm");
        });
    }

    // GESTURE-FRAME-BROADCAST-FANOUT (docs/investigations/held-drag-frame-cost.md §4.1, §7): what one held frame fans out to,
    // read from gesture.end on the normal path. Each phase of docs/coordination/held-drag-frame-fixes.md lowers a number here.
    private static readonly (string What, Func<GestureFanout, FrameCount> Read, int Expected)[] HeldFrameFanout =
    [
        ("Notify", fanout => fanout.Notifies, 0),
        ("SelectionChanged", fanout => fanout.SelectionChanges, 0),
        ("pane refreshes", fanout => fanout.PaneRefreshes, 0),
        ("model-area refreshes", fanout => fanout.ModelAreaRefreshes, 0),
        ("surface requests", fanout => fanout.SurfaceRequests, 0),
    ];

    private static void ExpectHeldFanout(GestureFanout? fanout, int steadyHeldFrames)
    {
        if (fanout is null) throw new InvalidOperationException("gesture.end carries no fan-out counts");
        if (fanout.HeldFrames != steadyHeldFrames)
            throw new InvalidOperationException($"gesture.end counted {fanout.HeldFrames} steady held frames, expected {steadyHeldFrames}");
        if (double.IsNaN(fanout.NotifyP95Ms) || fanout.Notifies.Max > 0 != fanout.NotifyP95Ms > 0)
            throw new InvalidOperationException($"gesture.end Notify fan-out time {fanout.NotifyP95Ms} ms for {fanout.Notifies} Notify per frame");
        var wrong = HeldFrameFanout.Where(row => row.Read(fanout) != new FrameCount(row.Expected, row.Expected))
            .Select(row => $"{row.What} {row.Read(fanout)} (expected {row.Expected})").ToArray();
        if (wrong.Length > 0) throw new InvalidOperationException("Per held frame: " + string.Join("; ", wrong));
    }

    private static void CheckAnalysisBlends()
    {
        WithShell((controller, host, window) =>
        {
            var state = Ready(controller, window);
            if (Pump(controller.ApplyTipCornerRadiusAsync("leading", Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 2)))) is not CommitOutcome.Committed)
                throw new InvalidOperationException("fixture: LE radius");
            controller.ToggleAnalysis();
            Pump(controller.EvaluateAnalysisAsync(controller.AnalysisOperatingPoint, controller.AnalysisWater));
            Settle(window);
            var rows = controller.AnalysisView.Groups.SelectMany(group => group.Rows).ToArray();
            if (!rows.Any(row => row.Label == "Tip corners" && row.Value == Labels.TipCornersDisclosure))
                throw new InvalidOperationException("The Desktop projection must carry the tip-corner disclosure (RTIP2-COPY-10)");
        });
    }

    /// <summary>The own wing of a person with a sharp bend keeps its bytes and its results, and the projection of the Studio names the bend (Ruling 440).</summary>
    private static void CheckAnalysisBend()
    {
        foreach (bool bent in new[] { false, true })
            WithShell((controller, host, window) =>
            {
                byte[] source = CfdWorkbench.Cli.Cli.ExampleBytes();
                var tip = FoilSource.MasterCurveControls(source).Last(c => c.Channel == "dihedral");
                if (bent) source = FoilSource.PatchControlValues(source, [("dihedral", tip.VertexId, tip.Value + 0.15)]);
                Pump(controller.OpenFoilAsync(source, "bend"));
                controller.ToggleAnalysis();
                Pump(controller.EvaluateAnalysisAsync(controller.AnalysisOperatingPoint, controller.AnalysisWater));
                Settle(window);
                var rows = controller.AnalysisView.Groups.SelectMany(group => group.Rows).ToArray();
                string shape = rows.SingleOrDefault(row => row.Label == "Shape")?.Value ?? "";
                if (shape.StartsWith("The lattice cannot resolve the arch at ", StringComparison.Ordinal) != bent) throw new InvalidOperationException($"bent {bent}: \"{shape}\"");
                if (!rows.Any(row => row.Label == "CL" && !row.Value.StartsWith("Unavailable", StringComparison.Ordinal))) throw new InvalidOperationException("the wing is measured all the same");
            });
    }

    private static void CheckExportSummary()
    {
        using var controller = new WorkbenchController();
        Pump(controller.OpenExampleAsync());
        DesktopChecks.PumpToCompletion(controller.TipCornersReady, "tip corner facts", TimeSpan.FromSeconds(30));
        var state = controller.TipCorners ?? throw new InvalidOperationException("TipCorners");
        double radius = Grid(Math.Min(0.003, state.LeadingMaxRadiusMeters / 2));
        if (Pump(controller.ApplyTipCornerRadiusAsync("leading", radius)) is not CommitOutcome.Committed)
            throw new InvalidOperationException("fixture: LE radius");
        var session = new CfdWorkbench.Analysis.Export.ExportSession(controller.ExportSnapshot() ?? throw new InvalidOperationException("ExportSnapshot"));
        var dialog = new ExportDialog(session);
        try
        {
            dialog.Show();
            Settle(dialog);
            Need<ListBoxItem>(dialog, "StlFormatItem").IsSelected = true;
            Pump(dialog.Preparation);
            Settle(dialog);
            string expected = $"Tip corners: LE {Mm(radius)} mm · TE 0.00 mm";
            string? shown = Need<TextBlock>(dialog, "TipClosureValue").Text;
            if (shown?.Split('\n') is not [CfdWorkbench.Analysis.Export.ExportCopy.TipClosureFlat, var corners] || corners != expected)
                throw new InvalidOperationException($"The Export summary names the tip corners (RTIP2-COPY-09): '{shown}'");
        }
        finally { dialog.Close(); }
    }

    // ---------------- helpers ----------------

    private static string Mm(double meters) => Quantity.TypedLength(meters);

    private static double Grid(double meters) => Math.Round(meters * 1e5) / 1e5;

    private static TipCornerState Ready(WorkbenchController controller, Window window)
    {
        WaitIdle(controller, window);
        DesktopChecks.PumpToCompletion(controller.TipCornersReady, "tip corner facts", TimeSpan.FromSeconds(30));
        Settle(window);
        return controller.TipCorners ?? throw new InvalidOperationException("TipCorners not available");
    }

    private static void Type(ShellHost host, Window window, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = box, Key = Key.Enter });
        DesktopChecks.PumpToCompletion(host.Properties.Pending, "typed " + text, TimeSpan.FromSeconds(30));
        Settle(window);
    }

    private static PropertyRow? WingRow(ShellHost host, string key) =>
        host.Properties.ShownModel?.Wing?.Rows.FirstOrDefault(row => row.Key == key);

    private static PropertyRow? Row(ShellHost host, string key) =>
        host.Properties.ShownModel?.Groups.SelectMany(group => group.Rows).FirstOrDefault(row => row.Key == key);

    private static void Press(PlanCanvas canvas, IPointer pointer, Point at) =>
        canvas.RaiseEvent(new PointerPressedEventArgs(canvas, pointer, canvas, at, 1,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));

    private static void Move(PlanCanvas canvas, IPointer pointer, Point at) =>
        canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, canvas, at, 2,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));

    private static void Release(PlanCanvas canvas, IPointer pointer, Point at) =>
        canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, canvas, at, 3,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));

    private static Color PixelAt(RenderTargetBitmap bitmap, Point at)
    {
        double scale = bitmap.PixelSize.Width / Math.Max(1, bitmap.Size.Width);
        int x = (int)Math.Round(at.X * scale), y = (int)Math.Round(at.Y * scale);
        byte[] pixel = new byte[4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixel, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { bitmap.CopyPixels(new PixelRect(x, y, 1, 1), handle.AddrOfPinnedObject(), 4, 4); }
        finally { handle.Free(); }
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    private static void WithShell(Action<WorkbenchController, ShellHost, Window> body) => WithShell(null, body);

    private static void WithShell(WorkbenchController.SurfaceCompute? surfaces, Action<WorkbenchController, ShellHost, Window> body)
    {
        using var controller = new WorkbenchController(surfaceCompute: surfaces);
        Pump(controller.OpenExampleAsync());
        var host = new ShellHost(controller);
        var window = new Window { Width = 1280, Height = 800, Content = host };
        try
        {
            window.Show();
            Settle(window);
            body(controller, host, window);
        }
        finally { window.Close(); }
    }

    private static void WaitIdle(WorkbenchController controller, Window window) => PropertiesViewTests.WaitIdle(controller, window, 15);

    private static void Pump(Task task, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(task))] string what = "") =>
        DesktopChecks.PumpToCompletion(task, what, TimeSpan.FromSeconds(60));

    private static T Pump<T>(Task<T> task, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(task))] string what = "")
    {
        DesktopChecks.PumpToCompletion(task, what, TimeSpan.FromSeconds(60));
        return task.Result;
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 10; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    /// <summary>The product's pool build, except that between <see cref="Hold"/> and <see cref="LetGo"/> each build waits on a gate.</summary>
    private sealed class HeldSurfaces
    {
        private readonly List<TaskCompletionSource> gates = [];
        private bool holding;

        public void Hold() => holding = true;

        /// <summary>Stops holding and opens every gate; returns how many builds were held.</summary>
        public int LetGo()
        {
            holding = false;
            int opened = gates.Count;
            foreach (var gate in gates) gate.SetResult();
            gates.Clear();
            return opened;
        }

        public async Task<SurfaceView> Compute(byte[] source, string basis, long generation, CancellationToken cancellation)
        {
            if (holding)
            {
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                gates.Add(gate);
                await gate.Task.ConfigureAwait(false);
            }
            return await Task.Run(() => Placement.Surface(source, basis, generation, cancellation), cancellation).ConfigureAwait(false);
        }
    }

    private static T Need<T>(Control root, string name) where T : Control =>
        root.GetLogicalDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new InvalidOperationException($"Control '{name}' ({typeof(T).Name}) not found");
}
