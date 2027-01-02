using CfdWorkbench.Tests;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>ST r6 (Rulings 424 and 425): the local verdict on the view is at a speed of the brief, says what it is, and is worked out beside the window.</summary>
internal static class StudioVerdictTests
{
    public static void Run()
    {
        DesktopChecks.Check("StudioVerdict_FlaggedStandsBesideTheChecked", HumansCase);
        DesktopChecks.Check("StudioVerdict_EverySurfaceHoldsOnePoint", OnePoint);
        DesktopChecks.Check("StudioVerdict_CardAndVerdictShowOneDepth", OneDepth);
        DesktopChecks.Check("StudioVerdict_WindowAnswersWhileItRuns", WindowAnswers);
        DesktopChecks.Check("StudioVerdict_ANewerEditCancelsTheOlderRun", NewerEditCancels);
        DesktopChecks.Check("StudioVerdict_ANewBriefReplacesTheEstimate", NewBriefReplaces);
        DesktopChecks.Check("StudioVerdict_AStoppedRunIsNotShownAsWhole", StoppedRunIsNotWhole);
        DesktopChecks.Check("StudioVerdict_TheFlowPreviewFollowsIt", PreviewFollows);
        DesktopChecks.Check("StudioVerdict_BeforeItStands_NothingIsLostAndNothingIsInvented", BeforeItStands);
        DesktopChecks.Check("StudioVerdict_TwoSpeedsAreNotCompared", NotCompared);
        DesktopChecks.Check("StudioVerdict_OneUnitThatOfTheSetting", OneUnit);
        StudioVerdictQuestionTests.Run();
    }

    private static string HumansPrompt([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(self)!, "..", "fixtures", "wing-brief", "human-prompt-2026-12-30.txt")).ReplaceLineEndings(" ");

    internal static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static StudioCommandOutcome Do(StudioWorkspaceView studio, string command)
    {
        var outcome = Wait(studio.ExecuteCommandAsync(command));
        Require(outcome.Succeeded, $"{command}: {outcome.ReceiptLine}");
        return outcome;
    }

    /// <summary>A seeded downwind wing with a brief of its own speeds.</summary>
    internal static void WithSeed(string brief, Action<WorkbenchController, StudioWorkspaceView> check, string preset = "downwind", bool forget = true) => StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
    {
        Do(studio, $"/seed {preset} --acknowledge-flagged");
        if (brief.Length > 0) Do(studio, "/wing brief " + brief);
        StudioDesktopTests.WaitIdle(controller, studio);
        if (forget) StudioWorkspaceView.ForgetVerdicts();   // these checks look at a run, so none is known from an earlier check
        check(controller, studio);
    });

    internal static string[] Texts(StudioWorkspaceView studio, string name) =>
        [.. studio.FindControl<Control>(name)!.GetSelfAndLogicalDescendants().OfType<TextBlock>().Where(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Text!)];

    /// <summary>A picture for the reader when <c>CFD_SHOT_DIR</c> names a folder; the check does not read it.</summary>
    private static void Picture(StudioWorkspaceView studio, string name, Action<StudioWorkspaceView>? before = null, Action<StudioWorkspaceView>? after = null)
    {
        if (Environment.GetEnvironmentVariable("CFD_SHOT_DIR") is not { Length: > 0 } folder) return;
        var window = (Window)TopLevel.GetTopLevel(studio)!;
        (studio.Width, studio.Height, window.Width, window.Height) = (1500, 1400, 1500, 1400);
        before?.Invoke(studio);
        studio.FindControl<Control>("VerdictPointText")!.BringIntoView();
        for (int i = 0; i < 20; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(20); }
        using var bitmap = new RenderTargetBitmap(new PixelSize(1500, 1400));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(folder, name + ".png"));
        after?.Invoke(studio);
    }

    /// <summary>The human's brief from text to verdict: 10 to 20 kn, 90 kg, 22 °C, on the wing that the recipe gives.</summary>
    private static void HumansCase() => StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
    {
        Do(studio, "/wing brief " + HumansPrompt());
        Do(studio, "/wing strategize --structured-only");
        Do(studio, "/wing goal-seek --budget 1");
        var wing = studio.ActiveWingGoalSeek!.Candidates.First(c => c.Feasible && c.Misses < 2 && c.TakesPartInTheOrder);   // the wing of his words is promoted by its button alone
        Do(studio, "/wing promote " + wing.CandidateSlug);
        Do(studio, "/verdict --offline");
        StudioDesktopTests.WaitIdle(controller, studio);
        Picture(studio, "verdict-humans-case");
        Picture(studio, "verdict-humans-case-details", s => s.FindControl<Expander>("VerdictDetails")!.IsExpanded = true, s => s.FindControl<Expander>("VerdictDetails")!.IsExpanded = false);
        var local = studio.LatestLocalEvaluation!;
        var point = local.Point!;
        string line = studio.FindControl<TextBlock>("VerdictPointText")!.Text!;
        Console.WriteLine("ST-R6 " + wing.CandidateSlug + ": " + string.Join(" / ", Texts(studio, "VerdictSurface")).ReplaceLineEndings(" "));
        Require(point.SpeedKn is > 10 and < 20 && local.TotalDragNewtons is > 0, $"a checked drag inside 10 to 20 kn: {point.SpeedKn} kn, {local.DragNotAssessed}");
        Require(line.Contains("inside your 10 to 20 kn", StringComparison.Ordinal) && line.Contains("the angle at which the front wing alone carries", StringComparison.Ordinal) && line.EndsWith("salt water, 22 °C", StringComparison.Ordinal), line);
        string rows = string.Join("\n", Texts(studio, "VerdictGoalRows"));
        Require(rows.Contains("At 20 kn, the top of your range: front wing drag ", StringComparison.Ordinal) && rows.Contains(", computed, not validated. ", StringComparison.Ordinal), "the flagged line: " + rows);
        Require(!rows.Contains("Reynolds", StringComparison.Ordinal) && !rows.Contains("Ncrit", StringComparison.Ordinal), "the terms of the method stand behind Details: " + rows);
        // The one definition of Ruling 438, with its load; the card takes it in CN r4c. Nothing is asked that the brief did not state.
        Require(rows.Contains(FormattableString.Invariant($"carries 98 kg (90 kg rider and up to 8 kg gear) from {local.TakeoffKnots:0.##} kn, inside every limit of the lift method."), StringComparison.Ordinal), "the lowest speed names its load: " + rows);
        Require(!rows.Contains("Measured", StringComparison.Ordinal) && !string.Join("\n", Texts(studio, "VerdictActionsPanel")).Contains("/edit tip ", StringComparison.Ordinal), "a computed value is not measured, and no filler edits the tip that was asked for");
        Require(!string.Join("\n", Texts(studio, "VerdictSurface")).Contains("28 kn", StringComparison.Ordinal), "a cavitation goal that nobody typed");
        Require(studio.FindControl<Expander>("VerdictDetails") is { IsVisible: true, IsExpanded: false }, "Details is there and closed");
        Require(studio.FindControl<TextBlock>("VerdictNotCheckedText") is { IsVisible: true, Text: { } not } && not.Contains("sharp trailing edge", StringComparison.Ordinal), "what was not checked");
        Require(!rows.Contains("Met", StringComparison.Ordinal) || !rows.Contains("High cruise", StringComparison.Ordinal), "a ratio without a target is no met target");
    });

    /// <summary>The verdict, the table, /analyze, the ledger and a new decision name one speed and one angle.</summary>
    private static void OnePoint() => WithSeed("90 kg rider, 10 to 18 kn, water 22 °C", (controller, studio) =>
    {
        Do(studio, "/verdict --offline");
        StudioDesktopTests.WaitIdle(controller, studio);
        var local = studio.LatestLocalEvaluation!;
        string kn = FormattableString.Invariant($"{local.Point!.SpeedKn:0.##} kn");
        Require(local.Point.SpeedKn == 13.5, $"the middle of the downwind band: {kn}");
        string shown = studio.FindControl<TextBlock>("VerdictPointText")!.Text!, analyzed = Do(studio, "/analyze").ReceiptLine;
        Require(shown.StartsWith(kn, StringComparison.Ordinal), "the view: " + shown);
        Require(analyzed.Contains(shown, StringComparison.Ordinal) && analyzed.Contains($"Accepted foil at {kn}", StringComparison.Ordinal), "/analyze: " + analyzed);
        // The scorecard of the revisions takes its lowest speed from the same function, load and water (Ruling 438, AW-04).
        string Card() => string.Join("\n", Texts(studio, "RevisionScorecardPanel"));
        for (var clock = Stopwatch.StartNew(); Card().Contains(WingLowestSpeed.Working, StringComparison.Ordinal) && clock.Elapsed.TotalSeconds < 20; Thread.Sleep(5)) Dispatcher.UIThread.RunJobs();
        Require(Card().Contains(FormattableString.Invariant($"{local.TakeoffKnots:0.0} kn"), StringComparison.Ordinal) && Card().Contains("Lowest speed (load 883 N)", StringComparison.Ordinal), $"{local.TakeoffKnots} kn on the scorecard: " + Card());
        var ledger = StudioOrchestrator.BuildLedger(local, null, null);
        Require(ledger.Any(f => f.Name == "speed (kn)" && Math.Abs(f.Value - 13.5) < 1e-6) && ledger.Any(f => f.Name == "water temperature" && f.Value == 22), "the ledger");
        Do(studio, "/edit tip-chord 40mm");
        StudioDesktopTests.WaitIdle(controller, studio);
        Do(studio, "/edit tip-chord 42mm");
        StudioDesktopTests.WaitIdle(controller, studio);
        var metrics = controller.ActiveSession.ReadStudioSession()!.Decisions!.Last(d => d.KeyMetrics is { Count: > 0 } m && m.Any(f => f.Source == "local")).KeyMetrics!;
        Require(metrics.Any(f => f.Name == "Speed" && Math.Abs(f.Value - 13.5) < 1e-6) && metrics.Any(f => f.Name == "Angle"), "a new decision stores its point: " + string.Join(", ", metrics.Select(m => m.Name)));
    });

    /// <summary>The cards of a brief and its verdict name one depth: the person's, or the preset's with the word assumed.</summary>
    private static void OneDepth()
    {
        foreach (var (words, depth) in new[] { ("", "0.4 m, the preset for surf"), (", depth 0.6 m", "0.6 m") })
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                Do(studio, "/seed surf --acknowledge-flagged");
                StudioDesktopTests.WaitIdle(controller, studio);
                Require(studio.Viewport.Bundle is { IsLocalSynthesis: true, Provenance.DepthRefMeters: 0.4 }, $"without a brief the flow preview takes the preset of surf, as the verdict does: {studio.Viewport.Bundle?.Provenance.DepthRefMeters} m");
                Do(studio, "/wing brief --discipline surf 90 kg rider, 10 to 18 kn, water 22 °C" + words);
                Do(studio, "/wing strategize --structured-only");
                string card = Do(studio, "/wing goal-seek --budget 1").ReceiptLine;
                Do(studio, "/verdict --offline");
                StudioDesktopTests.WaitIdle(controller, studio);
                string rows = string.Join("\n", Texts(studio, "VerdictGoalRows")), metres = depth.Split(',')[0];
                Require(card.Contains("deep-water pressures at " + metres + ";", StringComparison.Ordinal), $"the card is at {metres}: {card}");
                Require(rows.Contains("°, " + depth + ": ", StringComparison.Ordinal), $"the verdict is at {depth}: {rows}");
            });
    }

    private static int shapes;
    private const double WindowTurnMs = 50, GrowthLimitMs = 400;

    private static bool warm;

    /// <summary>The first use of an act after a start compiles its code, which takes longer: its figures are printed apart.</summary>
    private static void WindowAnswers()
    {
        if (!warm)
        {
            warm = true;
            TimeActs(first: true);
        }
        TimeActs(first: false);
    }

    private static void TimeActs(bool first)
    {
        foreach (string command in new[] { "/verdict --offline", "/analyze", "/seed surf --acknowledge-flagged", "/edit tip-chord 44mm" })
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                // /verdict and /analyze are asked while the verdict of an edit is still in work. Each edit gives a shape that no sample had before.
                if (!command.StartsWith("/seed", StringComparison.Ordinal))
                {
                    Do(studio, "/seed downwind --acknowledge-flagged");
                    StudioDesktopTests.WaitIdle(controller, studio);
                }
                if (command[1] is 'v' or 'a') Do(studio, FormattableString.Invariant($"/edit tip-chord {41 + 0.05 * ++shapes:0.00}mm"));
                StudioWorkspaceView.ForgetVerdicts();
                var clock = Stopwatch.StartNew();
                var waits = new List<(double Ms, double Ended)>();
                double? began = null;   // when the verdict went to work; 0 when it was in work before the act
                bool sawWork = false;
                int asked = 0;
                // Another thread asks as a key press does, one at a time, so each wait is one turn of the window and not the sum of several.
                using (var asks = new Timer(_ =>
                {
                    if (Interlocked.Exchange(ref asked, 1) == 1) return;
                    long at = Stopwatch.GetTimestamp();
                    Dispatcher.UIThread.Post(() => { waits.Add((Stopwatch.GetElapsedTime(at).TotalMilliseconds, clock.Elapsed.TotalMilliseconds)); Volatile.Write(ref asked, 0); }, DispatcherPriority.Input);
                }, null, 0, 2))
                {
                    var task = studio.ExecuteCommandAsync(command);
                    while (!task.IsCompleted || studio.IsWorkingOutVerdict)
                    {
                        Dispatcher.UIThread.RunJobs();
                        sawWork |= studio.IsWorkingOutVerdict && studio.LatestLocalEvaluation is null;
                        if (studio.IsWorkingOutVerdict) began ??= Math.Max(0, (clock.Elapsed - studio.VerdictElapsed).TotalMilliseconds);
                        Thread.Sleep(1);
                        Require(clock.Elapsed < TimeSpan.FromSeconds(60), command + " did not end");
                    }
                    Dispatcher.UIThread.RunJobs();
                }
                Require(sawWork && began is not null, command + " showed no work: the verdict ran on the window's thread");
                // A turn that holds the act's own geometry, before the verdict goes to work, counts for the verdict only from there on.
                double beside = waits.Max(w => w.Ended - Math.Max(w.Ended - w.Ms, began!.Value)), whole = waits.Max(w => w.Ms);
                string longest = string.Join(", ", waits.OrderByDescending(w => w.Ms).Take(5).Select(w => FormattableString.Invariant($"{w.Ms:0} (to {w.Ended:0})")));
                Console.WriteLine($"MARGIN verdict-off-thread {(first ? "first use, " : "")}{command}: {waits.Count} answers, the longest wait beside the verdict {beside:0} ms of {WindowTurnMs}, the verdict in work from {began:0} ms, all waits {longest}, {clock.ElapsedMilliseconds} ms");
                Require(waits.Count >= clock.ElapsedMilliseconds / 100, $"{command} starved the window: {waits.Count} answers in {clock.ElapsedMilliseconds} ms");
                string act = (first ? "first use, " : "") + command;
                // The turn that draws the verdict passes 50 ms when the process has opened other windows before. The geometry of /seed and /edit is worked out on the window's thread.
                LaptopChecks.KnownMiss("longest wait for the window beside the verdict, " + act, beside, WindowTurnMs, GrowthLimitMs, "ST-r6, the turn that draws the verdict");
                if (began > 0) LaptopChecks.KnownMiss("longest wait for the window with the act's own geometry, " + act, whole, WindowTurnMs, GrowthLimitMs, "ST-r6, geometry on the window's thread");
            });
    }

    private static void NewerEditCancels() => WithSeed("", (controller, studio) =>
    {
        Do(studio, "/edit tip-chord 44mm");
        var older = studio.VerdictWork;
        Require(studio.IsWorkingOutVerdict && studio.LatestLocalEvaluation is null, "the older answer is gone while the new one is worked out");
        Do(studio, "/edit tip-chord 46mm");
        Require(older.IsCompleted, "the older run ends when a newer edit comes");
        string current = controller.Inspection!.Authored.Binding.SurfaceHash!;
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(studio.LatestLocalEvaluation?.SurfaceHash == current, "the verdict is of the newer shape");
    });

    private static void NewBriefReplaces() => WithSeed("90 kg rider, 10 to 18 kn, water 15 °C", (controller, studio) =>
    {
        var first = studio.LatestLocalEvaluation!;
        Do(studio, "/wing brief 90 kg rider, cruise 12 kn, water 15 °C");
        Require(!ReferenceEquals(studio.LatestLocalEvaluation, first), "the older verdict stands for the newer brief");
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(studio.LatestLocalEvaluation!.Point!.SpeedKn == 12 && first.Point!.SpeedKn == 13.5, $"12 kn after 13.5: {studio.LatestLocalEvaluation.Point.SpeedKn}");
    });

    /// <summary>A run that is stopped between its verdict and its screens leaves nothing that stands for the whole when the same brief comes back.</summary>
    private static void StoppedRunIsNotWhole() => WithSeed("", (controller, studio) =>
    {
        const string first = "/wing brief 90 kg rider, 10 to 20 kn, water 22 °C", second = "/wing brief 90 kg rider, cruise 12 kn, water 22 °C";
        string Brief() => FoilReq2Serializer.ComputeContentHash(studio.ActiveFoilReq!);
        Do(studio, second);
        StudioDesktopTests.WaitIdle(controller, studio);
        Do(studio, first);
        string stopped = Brief();
        for (var clock = Stopwatch.StartNew(); studio.LatestLocalEvaluation is null && clock.Elapsed.TotalSeconds < 20; Thread.Sleep(1)) Dispatcher.UIThread.RunJobs();
        var part = studio.LatestLocalEvaluation;
        Require(studio.IsWorkingOutVerdict && part is { Screens: null }, "the check stops the run after the verdict and before its screens");
        Do(studio, second);
        Require(!ReferenceEquals(studio.LatestLocalEvaluation, part), "the verdict of the other brief takes its place");
        Do(studio, first);
        Require(Brief() == stopped, "the same brief comes back");
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(studio.LatestLocalEvaluation is { Screens: not null }, "the verdict that came back has no flagged line and no pressure screen");
    });

    /// <summary>For about two seconds after an edit no verdict stands. A save in that time holds the decision, and no surface shows a value or a gate that rests on none.</summary>
    private static void BeforeItStands() => WithSeed("", (controller, studio) =>
    {
        var wrong = new List<string>();
        void Want(bool condition, string message) { if (!condition) wrong.Add(message); }
        Do(studio, "/edit tip-chord 44mm");
        Require(studio is { IsWorkingOutVerdict: true, LatestLocalEvaluation: null }, "the check reads before the verdict stands");
        StudioDecisionSnapshot? Edit(StudioSessionRecord? record) => record?.Decisions?.LastOrDefault(d => d.DecisionKind == "edit");
        using (var reopened = new AuthoringSession())
        {
            reopened.Reopen(controller.ActiveSession.SaveImage());
            Want(Edit(reopened.ReadStudioSession()) is { KeyMetrics: null }, "a save right after the edit loses its decision");
        }
        string hash = controller.Inspection!.Authored.Binding.SurfaceHash!;
        Want(studio.Viewport.Bundle is null, $"the flow preview shows {studio.Viewport.Bundle?.Provenance.SpeedMps / DisciplinePresets.KnotsToMps:0.#} kn and {studio.Viewport.Bundle?.Provenance.AlphaDeg:0.#} degrees before the verdict");
        studio.SetRightSurface(StudioRightSurface.Table);
        string table = string.Join("\n", Texts(studio, "TableComparisonRows").Concat(Texts(studio, "TableStiffnessRows"))), curve = studio.FindControl<TextBlock>("SweepCurveEmptyText")!.Text!;
        Want(table.Contains(StudioVerdictWords.WorkingOut, StringComparison.Ordinal) && !table.Contains("Open or seed", StringComparison.Ordinal) && !table.Contains("No stiffness", StringComparison.Ordinal), "the table: " + table);
        Want(curve == StudioVerdictWords.WorkingOut, "the speed curve: " + curve);
        studio.SetRightSurface(StudioRightSurface.Verdict);
        Want(!string.Join("\n", Texts(studio, "VerdictSurface")).Contains("Open or seed", StringComparison.Ordinal), "the verdict asks for a wing that is open");
        var answer = Wait(studio.ExecuteCommandAsync("/explain --offline"));
        Want(answer.Succeeded && studio is { IsWorkingOutVerdict: true, LatestLocalEvaluation: null }, "an explanation that does not read the verdict waits for it");

        // A flow whose gate is stored as met is not judged before the verdict stands.
        var record = controller.ActiveSession.ReadStudioSession()!;
        var met = new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P5, StudioProofStatus.Met, DateTimeOffset.UtcNow.AddSeconds(1), "Flow read from the converged run.", AcceptedId: controller.ActiveSession.CurrentAcceptedId, SurfaceHash: hash);
        controller.ActiveSession.RecordStudioSession(StudioRecords.FinalizeSession(record with { ProofFacts = [.. record.ProofFacts, met], ContentHash = "" }));
        studio.SyncFromController();
        studio.LoadFlowBundle(StudioDesktopTests.BuildSampleFlowBundle(hash));
        string Gate() => studio.LatestProofState!.Gates.Single(g => g.GateId == StudioProofGateIds.P5) is var g ? g.Status + ": " + g.Summary : "";
        Require(studio.LatestLocalEvaluation is null, "the flow arrives before the verdict");
        Want(Gate() == "Clarifying: " + "The verdict does not stand yet, so its numbers are not checked against the results.", "gate P5 before the verdict: " + Gate());
        StudioDesktopTests.WaitIdle(controller, studio);
        Want(!Gate().Contains("The verdict does not stand yet, so its numbers are not checked against the results.", StringComparison.Ordinal), "gate P5 after the verdict: " + Gate());
        Want(ToolTip.GetTip(studio.FindControl<TextBlock>("ProofSummaryText")!) is string tip && tip.Contains("Flow and verdict: ", StringComparison.Ordinal) && !tip.Contains("does not stand yet", StringComparison.Ordinal), "the gates on the screen are drawn again with the verdict");
        Want(Edit(controller.ActiveSession.ReadStudioSession())?.KeyMetrics is { } numbers && numbers.Any(n => n.Name == "Speed") && numbers.Any(n => n.Name == "Drag"), "the decision gets its numbers with the verdict");
        Require(wrong.Count == 0, string.Join("\n", wrong));
    });

    /// <summary>The preview of the flow is at the speed and angle of the verdict, also when that comes later or changes on the same shape.</summary>
    private static void PreviewFollows() => WithSeed("", (controller, studio) =>
    {
        void Same(string when) => Require(studio is { Viewport.Bundle: { IsLocalSynthesis: true } preview, LatestLocalEvaluation: { } local } && Math.Abs(preview.Provenance.SpeedMps - local.SpeedMps) < 0.01 && Math.Abs(preview.Provenance.AlphaDeg - local.AlphaDeg) < 0.05,
            $"{when}: the preview is at {studio.Viewport.Bundle?.Provenance.SpeedMps:0.00} m/s and {studio.Viewport.Bundle?.Provenance.AlphaDeg:0.00} degrees, the verdict at {studio.LatestLocalEvaluation?.SpeedMps:0.00} and {studio.LatestLocalEvaluation?.AlphaDeg:0.00}");
        Same("after a seed");
        Do(studio, "/edit tip-chord 44mm");
        StudioDesktopTests.WaitIdle(controller, studio);
        Same("after an edit");
    });

    private static void NotCompared() => WithSeed("90 kg rider, 10 to 18 kn, water 15 °C", (controller, studio) =>
    {
        Do(studio, "/edit tip-chord 44mm");
        StudioDesktopTests.WaitIdle(controller, studio);
        Do(studio, "/edit tip-chord 45mm");
        StudioDesktopTests.WaitIdle(controller, studio);
        string same = Do(studio, "/analyze").ReceiptLine;
        Require(!same.Contains("Not compared", StringComparison.Ordinal), "one speed is compared: " + same);
        var decision = controller.ActiveSession.ReadStudioSession()!.Decisions!.Last();
        var lines = StudioExplainBuilder.DecisionLines(decision, null, [new("Speed", 16, "kn", "local")]);
        Require(lines.Any(l => l.StartsWith("Not compared: this wing is at 16 kn, the last decision at 13.5 kn. ", StringComparison.Ordinal)) && !lines.Any(l => l.StartsWith("Drag", StringComparison.Ordinal) || l.StartsWith("Lift", StringComparison.Ordinal)), string.Join(" / ", lines));
        var old = decision with { KeyMetrics = [new("Lift", 3000, "N", "local"), new("Drag", 40, "N", "local"), new("Glide", 30, "", "local")] };
        Require(string.Join(" / ", StudioExplainBuilder.DecisionLines(old)) == "Lift 3000 N, speed not recorded. Drag not shown: older drags could leave out a part of the wing.", string.Join(" / ", StudioExplainBuilder.DecisionLines(old)));
    });

    private static void OneUnit() => WithSeed("90 kg rider, 10 to 20 kn, water 22 °C", (controller, studio) =>
    {
        Do(studio, "/verdict --offline");
        StudioDesktopTests.WaitIdle(controller, studio);
        string Shown() => studio.FindControl<TextBlock>("VerdictPointText")!.Text + "\n" + string.Join("\n", Texts(studio, "VerdictGoalRows"));
        string unit = Labels.ForceUnit(controller.UnitPreferences);
        Require(unit == "kg" && Shown().Contains("carries 90 kg", StringComparison.Ordinal) && !Shown().Contains(" N ", StringComparison.Ordinal) && !Shown().Contains(" N.", StringComparison.Ordinal), $"one unit, {unit}: {Shown()}");
        studio.FindControl<Button>("StudioUnitsToggleButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(Shown().Contains(" lb", StringComparison.Ordinal) && !Shown().Contains(" kg", StringComparison.Ordinal), "the other unit: " + Shown());
    });
}
