using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Studio shows what the council engine decided and names no pick of its own (Ruling 388 D2). The reports are made by the
/// production <see cref="MultiModelRigorCouncil"/> behind the product's consent and end-to-end loop: only the provider replies
/// and the measured values are scripted, so compile, receipts, dispositions and the terminal fact are the product's.
/// </summary>
internal static partial class StudioSolveTests
{
    private const AssistantProviderKind Claude = AssistantProviderKind.Anthropic, Gemini = AssistantProviderKind.GoogleGemini;
    private const string CouncilRun = "/wing run --discipline downwind --load-n 1050 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-m2 0.106 --fuselage-mm 640 --taper 0.5";

    private static void RunCouncil()
    {
        DesktopChecks.Check("StudioWing_QuorumLostInReview_OffersNothingAndPromotesNothing", CheckQuorumLostInReview);
        DesktopChecks.Check("StudioWing_PickAndNoRunnerUp_ShowsOnePromote", CheckPickAndNoRunnerUp);
        DesktopChecks.Check("StudioWing_NoCavitationValueAtAFlownSpeed_IsRuledOutAndNotOffered", CheckMissingCavitationValue);
        DesktopChecks.Check("StudioWing_CardPick_IsTheEnginesWing", CheckCardPickIsTheEngines);
        DesktopChecks.Check("StudioWing_ProductionReceipts_ProjectTheMeasuredValues", CheckProductionReceipts);
        DesktopChecks.Check("StudioWing_ProductionReceipts_ConfidenceBreaksATie", CheckConfidenceBreaksATie);
        DesktopChecks.Check("StudioWing_CoordinatorLostAtTheEnd_NamesNoPick", CheckCoordinatorLostAtTheEnd);
        DesktopChecks.Check("StudioWing_ACouncilWithoutTheShapeOfTheWords_SaysSoFirstAndPromotesNothing", CheckShapeTheCouncilLacks);
        RunStatedLimits();
    }

    /// <summary>The words ask for a shape that the fixed reply format does not hold: the person reads it before anything is sent, and no other shape is promoted for them.</summary>
    private static void CheckShapeTheCouncilLacks()
    {
        foreach (var (words, shape) in new[] { ("sheared ellipse", "a sheared ellipse"), ("gull wing", "a gull with its crest inside the half span"), ("", "") })
            With((controller, studio, pump, _) =>
            {
                var seats = new ScriptedSeats { Script = title => title.Contains("One", StringComparison.Ordinal) ? new(39, 25) : new(41, 25) };
                int before = controller.CurrentRevisionOrdinal;
                const string brief = "downwind, 96 kg rider, 9.5 to 19.5 kn, area 1060 cm2, span under 1100 mm";
                if (shape.Length == 0)
                {
                    RunCouncilLoop(studio, controller, seats, brief);
                    Require(studio.StreamText.Length > 0 && controller.CurrentRevisionOrdinal == before + 1, "without such words the pick is promoted: " + studio.StreamText);
                    return;
                }
                var outcome = RunCouncilLoop(studio, controller, seats, brief + ", " + words, () =>
                {
                    string card = CardText(Shown<CouncilConsentCard>(studio));
                    Require(seats.Asked.Count == 0 && card.Contains($"This council answers in a fixed format that cannot hold {shape} yet.", StringComparison.Ordinal), "before anything is sent: " + card);
                });
                Require(seats.Asked.Count > 0 && Shown<CouncilConvergenceCard>(studio).Projection.Pick is not null, "the council ran and named a pick: " + outcome.ReceiptLine);
                Require(controller.CurrentRevisionOrdinal == before && !outcome.MutatedGeometry && outcome.ReceiptLine.Contains($"Nothing is promoted for you: your words ask for {shape}", StringComparison.Ordinal), "promoted another shape, or without a word: " + outcome.ReceiptLine);
            });
    }

    private static void CheckQuorumLostInReview() => With((controller, studio, pump, _) =>
    {
        // Every wing is measured under its top speed and with one weak station: crossed receipts with limits. The second seat's
        // round-1 wing also fails the guard, so a reader that marks rows itself would call it ruled out.
        var seats = new ScriptedSeats
        {
            Fails = (kind, stage) => kind == Gemini && stage == "disconfirm",
            Script = title => title == "Taper Glide Two" ? new(41, 15, TipCl: -0.05, StationConfidence: 0.4) : new(39, 15, StationConfidence: 0.4)
        };
        int before = controller.CurrentRevisionOrdinal;
        string surface = controller.ActiveSession.Snapshot().SurfaceHash!;
        var outcome = RunCouncilLoop(studio, controller, seats);
        var report = studio.ActiveWingCouncil!;
        var terminal = report.Facts.Single(f => f.Kind == "terminal");
        Console.WriteLine($"INFO quorum lost in review: outcome {Text(terminal, "outcome")}, stage {Text(terminal, "stage")}, pick {Text(terminal, "pick") ?? "null"}, dispositions [{Dispositions(report)}], stages asked {string.Join(",", seats.Asked.Distinct())}");
        Require(Text(terminal, "outcome") == "FellBackToT2" && Text(terminal, "stage") == "disconfirm" && Text(terminal, "pick") is null && Dispositions(report).Length == 0,
            "the engine lost the quorum in review, named no pick and disposed no wing");
        Require(report.Facts.Any(f => f.Kind == "receipts" && Text(f, "candidate")!.StartsWith("g1:", StringComparison.Ordinal) && f.Data.GetProperty("feasible").GetBoolean() &&
            f.Data.GetProperty("rows").EnumerateArray().Any(r => r.GetProperty("crossed").ValueKind == JsonValueKind.True && r.GetProperty("threshold").ValueKind == JsonValueKind.Number)),
            "a round-1 wing passes the guard and holds a crossed receipt with a limit");

        var card = Shown<CouncilConvergenceCard>(studio);
        Require(card.Projection is { Outcome: "fallback-t2", Pick: null, RunnerUp: null }, $"the projection names no wing: pick {card.Projection.Pick?.CandidateKey}, runner-up {card.Projection.RunnerUp?.CandidateKey}");
        string shown = CardText(card);
        Require(card.PromotePickButton is null && card.PromoteRunnerUpButton is null && !shown.Contains(StudioCopy.CouncilPickLabel, StringComparison.Ordinal) &&
            !shown.Contains(StudioCopy.CouncilRunnerUpLabel, StringComparison.Ordinal) && !shown.Contains("Promote", StringComparison.Ordinal), "the card has no pick row, no runner-up row and no Promote: " + shown);
        Require(shown.Contains("designed alone. There is no council result.", StringComparison.Ordinal), "the card says what happened: " + shown);

        var pane = Shown<WingCandidatePane>(studio);
        var list = pane.GetLogicalDescendants().OfType<ListBox>().Single(l => l.Name == "WingCandidates");
        Require(list.Items.Count == report.Candidates.Count && studio.ActiveWingGoalSeek!.FeasibleCount == 0, "every ledger wing is listed and none is offered");
        for (int i = 0; i < list.Items.Count; i++)
        {
            list.SelectedIndex = i;
            Wait(pane.PreviewReady);
            Require(!pane.Promote.IsEnabled, "row " + i + " is not offered for promotion");
        }
        string rows = CardText(pane);
        Require(rows.Contains("Not decided", StringComparison.Ordinal) && !rows.Contains("Infeasible", StringComparison.Ordinal) && !rows.Contains("No feasible wings", StringComparison.Ordinal) &&
            !rows.Contains("Promote selected wing", StringComparison.Ordinal), "a wing nobody decided on reads so: " + rows);
        Require(rows.Contains("analysis confidence 0.400 below the limit of 0.5", StringComparison.Ordinal), "with its measured gaps: " + rows);

        Require(controller.CurrentRevisionOrdinal == before && controller.ActiveSession.Snapshot().SurfaceHash == surface && !outcome.MutatedGeometry, "the loop left the foil as it was");
        string receipt = studio.StreamEntries.Last(e => e.Summary.Contains("designed alone", StringComparison.Ordinal)).Summary;
        Console.WriteLine("INFO card: " + shown.ReplaceLineEndings(" / "));
        Console.WriteLine("INFO receipt: " + receipt.ReplaceLineEndings(" / "));
        Require(receipt.Contains("No wing was promoted: the council named no pick.", StringComparison.Ordinal), "the receipt says that no wing was promoted, and why: " + receipt);

        var refused = Wait(studio.ExecuteCommandAsync("/wing promote " + studio.ActiveWingGoalSeek!.Candidates[0].CandidateSlug));
        Require(!refused.Succeeded && refused.RefusalCode == "WING-NOT-DECIDED" && !refused.ReceiptLine.Contains("nfeasible", StringComparison.Ordinal), "a typed promote is refused with the true reason: " + refused.ReceiptLine);

        // One ruled-out row does not turn a fallback into "every candidate has a blocking issue", and an eligible row is offered.
        string eligible = CouncilReportProjection.KeyOf(report.Candidates[1]);
        foreach (var (outcomeName, words) in new[] { ("FellBackToT2", "designed alone. There is no council result."), ("FellBackToT1", StudioCopy.CouncilFallbackOffline) })
        {
            var ruled = report with
            {
                Facts = [.. report.Facts.Where(f => f.Kind != "terminal"),
                    new("x1", "disposition", "converge", JsonSerializer.SerializeToElement(new { candidate = CouncilReportProjection.KeyOf(report.Candidates[0]), disposition = "ruled-out", reason = "standing HardVeto" })),
                    new("x3", "disposition", "converge", JsonSerializer.SerializeToElement(new { candidate = eligible, disposition = "eligible", reason = "FR-150 guarded Pareto order" })),
                    new("x2", "terminal", "disconfirm", JsonSerializer.SerializeToElement(new { outcome = outcomeName, stage = "disconfirm" }))]
            };
            var projection = CouncilReportProjection.Build(ruled);
            string text = CardText(new CouncilConvergenceCard(ruled, projection, _ => { }, () => { })), summary = StudioWorkspaceView.BuildCouncilReceiptSummary(ruled, projection);
            Require(projection.RuledOut.Count == 1 && text.Contains(words, StringComparison.Ordinal) && summary.Contains(words, StringComparison.Ordinal), $"{outcomeName}: the fallback words show: {text} | {summary}");
            var open = projection.AllCandidates.Single(c => c.CandidateKey == eligible);
            var row = StudioWorkspaceView.ProjectCouncilToGoalSeekReport(studio.ActiveWingGoalSeek!.Brief, ruled, projection).Candidates.Single(c => c.CandidateSlug == open.Slug);
            // A drag that the council did not record is no number: no zero, and no other drag in its place (Ruling 427 D2).
            var silent = projection with { AllCandidates = [.. projection.AllCandidates.Select(c => c with { DragN = null, DragNcrit2N = null, DragNcrit4N = null, EffectiveDragN = null })] };
            var empty = StudioWorkspaceView.ProjectCouncilToGoalSeekReport(studio.ActiveWingGoalSeek!.Brief, ruled, silent);
            Require(empty.Candidates.All(c => double.IsNaN(c.WeightedDragN) && double.IsNaN(c.WeightedDragNcrit2N) && double.IsNaN(c.WeightedDragNcrit4N) && double.IsNaN(c.EffectiveDragWithTrimN)), "a missing drag reads as a number");
            var half = StudioWorkspaceView.ProjectCouncilToGoalSeekReport(studio.ActiveWingGoalSeek!.Brief, ruled, projection with { AllCandidates = [.. projection.AllCandidates.Select(c => c with { DragN = 40, DragNcrit2N = null, EffectiveDragN = null })] });
            Require(half.Candidates.All(c => c.WeightedDragN == 40 && double.IsNaN(c.WeightedDragNcrit2N) && double.IsNaN(c.EffectiveDragWithTrimN)), "another drag stands for the missing one");
            string shownRows = string.Join(" ", new WingCandidatePane(empty, (_, _) => Task.FromResult(new WingPreview("", false, []))).GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            Require(shownRows.Contains(StudioCopy.NotRecorded, StringComparison.Ordinal) && !shownRows.Contains(" 0.00 ", StringComparison.Ordinal), "the row says that the drag is not recorded: " + shownRows);
            Require(open.IsOffered && row.Feasible && row.RefusalCode is null, $"{outcomeName}: the row that the engine disposed as eligible is offered: {StudioWorkspaceView.WingRank(row)}, {row.RefusalCode}");
            Require(!text.Contains(StudioCopy.CouncilAllVetoedNotice, StringComparison.Ordinal) && !summary.Contains(StudioCopy.CouncilAllVetoedNotice, StringComparison.Ordinal), $"{outcomeName}: not every candidate has a blocking issue: {text} | {summary}");
        }
    });

    private static void CheckPickAndNoRunnerUp() => With((controller, studio, pump, _) =>
    {
        // Both round-1 wings pass; of the two finalists one fails the guard, so the engine disposes one pick and one ruled-out wing.
        var seats = new ScriptedSeats { Script = title => title == "Hybrid South" ? new(41, 23, TipCl: -0.05) : new(title == "Hybrid North" ? 39 : 40, 24) };
        RunCouncilLoop(studio, controller, seats);
        var report = studio.ActiveWingCouncil!;
        var terminal = report.Facts.Single(f => f.Kind == "terminal");
        Console.WriteLine($"INFO one survivor: outcome {Text(terminal, "outcome")}, pick {Text(terminal, "pick")}, runner-up {Text(terminal, "runnerUp") ?? "null"}, dispositions [{Dispositions(report)}]");
        Require(Text(terminal, "outcome") == "Converged" && Text(terminal, "pick") is not null && Text(terminal, "runnerUp") is null, "the engine names a pick and no runner-up");
        var open = report.Candidates.Where(c => !Dispositions(report).Contains(CouncilReportProjection.KeyOf(c) + "=", StringComparison.Ordinal)).ToArray();
        Require(open.Length > 0, "a ledger wing has no disposition");

        var card = Shown<CouncilConvergenceCard>(studio);
        Require(card.Projection.Pick?.CandidateKey == Text(terminal, "pick") && card.Projection.RunnerUp is null, "the card names the engine's pick and no runner-up: " + card.Projection.RunnerUp?.CandidateKey);
        // The candidate table and its next actions stand inside the card and have buttons of their own for the selected row.
        var promotes = card.GetLogicalDescendants().OfType<Button>().Where(b => !b.GetLogicalAncestors().Any(a => a is WingCandidatePane or CfdWorkbench.Desktop.Common.AiNextActionsBar) && (b.Content as string)?.StartsWith("Promote", StringComparison.Ordinal) == true).ToArray();
        Require(promotes is [var only] && ReferenceEquals(only, card.PromotePickButton) && card.PromoteRunnerUpButton is null, "one Promote button: " + string.Join(", ", promotes.Select(b => b.Content)));
        foreach (var wing in open)
        {
            var row = studio.ActiveWingGoalSeek!.Candidates.Single(c => c.CandidateSlug == wing.Slug);
            Require(!row.Feasible && StudioWorkspaceView.WingRank(row) == "Not decided", $"{wing.Slug} is not offered: {StudioWorkspaceView.WingRank(row)}");
        }
    });

    private static void CheckMissingCavitationValue() => With((controller, studio, pump, _) =>
    {
        // The wing of least drag has no margin at the middle speed (Ruling 397 D1); its tip lift says which wing it is.
        const string noValue = "no suction at the trimmed angle";
        var seats = new ScriptedSeats { Script = title => title == "Hybrid North" ? new(30, 24, TipCl: 0.053, NoMarginAtKn: 14, NoMarginReason: noValue) : new(40, 24) };
        RunCouncilLoop(studio, controller, seats);
        var report = studio.ActiveWingCouncil!;
        var terminal = report.Facts.Single(f => f.Kind == "terminal");
        var card = Shown<CouncilConvergenceCard>(studio);
        var wing = card.Projection.AllCandidates.Single(c => c.TipLiftTopSpeed == 0.053);
        string engine = Text(report.Facts.Single(f => f.Kind == "disposition" && Text(f, "candidate") == wing.CandidateKey), "reason")!, shown = CardText(card);
        Console.WriteLine($"INFO no cavitation value: outcome {Text(terminal, "outcome")}, pick {Text(terminal, "pick")}, dispositions [{Dispositions(report)}], reason: {engine}");
        Require(engine.Contains("cavitation not computed at 14", StringComparison.Ordinal) && engine.Contains(noValue, StringComparison.Ordinal), "the engine rules it out for the missing value: " + engine);
        Require(wing.IsRuledOut && card.Projection.Pick is { } pick && pick.CandidateKey == Text(terminal, "pick") && pick.CandidateKey != wing.CandidateKey, "the wing of least drag is ruled out and another wing is the pick");
        string? line = shown.Split('\n').FirstOrDefault(l => l.StartsWith(StudioCopy.CouncilRuledOutLabel, StringComparison.Ordinal) && l.Contains(engine, StringComparison.Ordinal));
        Require(line is not null, "the card reads ruled out with the engine's reason: " + shown);
        Require(!card.GetLogicalDescendants().OfType<Button>().Any(b => b.Content is string text && text.StartsWith("Promote " + wing.Slug, StringComparison.Ordinal)), "no Promote button names it: " + shown);

        var row = studio.ActiveWingGoalSeek!.Candidates.Single(c => c.CandidateSlug == wing.Slug);
        Require(!row.Feasible && StudioWorkspaceView.WingRank(row) == StudioCopy.CouncilRuledOutLabel, $"its row reads ruled out: {StudioWorkspaceView.WingRank(row)}");
        var refused = Wait(studio.ExecuteCommandAsync("/wing promote " + wing.Slug));
        Require(!refused.Succeeded && refused.ReceiptLine.Contains("cavitation not computed at 14", StringComparison.Ordinal), "a typed promote is refused with that reason: " + refused.ReceiptLine);
    });

    private static void CheckCardPickIsTheEngines() => With((controller, studio, pump, _) =>
    {
        // The round-1 wings have less drag than either finalist, so a card that ranks by drag names another wing. The coordinator
        // answers Stage 4 in prose. It keeps its seat, so the local rules name the pick, and the card says so.
        var seats = new ScriptedSeats { Script = FinalistsWithMoreDrag, AnswersInProse = stage => stage == "converge" };
        int before = controller.CurrentRevisionOrdinal;
        RunCouncilLoop(studio, controller, seats);
        var report = studio.ActiveWingCouncil!;
        var terminal = report.Facts.Single(f => f.Kind == "terminal");
        var card = Shown<CouncilConvergenceCard>(studio);
        Console.WriteLine($"INFO converged: outcome {Text(terminal, "outcome")}, pick {Text(terminal, "pick")}, runner-up {Text(terminal, "runnerUp")}, dispositions [{Dispositions(report)}]");
        var pick = card.Projection.Pick;
        Require(Text(terminal, "outcome") == "Converged" && pick is not null, "Setup: two seated models give a pick: " + Outcome(report));
        Require(pick!.CandidateKey == Text(terminal, "pick") && card.Projection.RunnerUp?.CandidateKey == Text(terminal, "runnerUp"), "the card's pick and runner-up are the engine's: " + pick.CandidateKey);
        Require(card.Projection.AllCandidates.Any(c => c.EffectiveDragN < pick.EffectiveDragN), "and the pick is not the wing of least drag");
        Require(CardText(card).Contains("The coordinator did not adjudicate. Local rules decided the pick.", StringComparison.Ordinal), "the card says that Stage 4 had no answer and who decided: " + CardText(card));
        Require(controller.CurrentRevisionOrdinal == before + 1 && controller.ActiveSession.Snapshot().SurfaceHash == pick.Row.SurfaceHash, "the loop promotes that wing");
    });

    private static Measured FinalistsWithMoreDrag(string title) =>
        new(title switch { "Hybrid North" => 39, "Hybrid South" => 41, _ => 30 }, title == "Hybrid South" ? 25 : 24);

    /// <summary>Two seats, and the coordinator is lost at Stage 4: one model is no council, so Studio shows no pick and changes no foil.</summary>
    private static void CheckCoordinatorLostAtTheEnd() => With((controller, studio, pump, _) =>
    {
        int before = controller.CurrentRevisionOrdinal;
        string surface = controller.ActiveSession.Snapshot().SurfaceHash!;
        RunCouncilLoop(studio, controller, new ScriptedSeats { Script = FinalistsWithMoreDrag, Fails = (_, stage) => stage == "converge" });
        var report = studio.ActiveWingCouncil!;
        var terminal = report.Facts.Single(f => f.Kind == "terminal");
        Require(Text(terminal, "outcome") == "FellBackToT2" && Text(terminal, "stage") == "converge" && Text(terminal, "pick") is null, "one model is no council: " + Outcome(report));
        var card = Shown<CouncilConvergenceCard>(studio);
        Require(card.Projection is { Pick: null, RunnerUp: null } && card.PromotePickButton is null && card.PromoteRunnerUpButton is null, "the card offers no wing: " + CardText(card));
        Require(controller.CurrentRevisionOrdinal == before && controller.ActiveSession.Snapshot().SurfaceHash == surface, "the loop left the foil as it was");
    });

    /// <summary>K-23: <see cref="CouncilComputeBarrier.Receipts"/> writes the rows, the engine puts them in its fact, the card reads them back.</summary>
    private static void CheckProductionReceipts() => With((controller, studio, pump, _) =>
    {
        var measured = new Measured(40, 23.5, TipCl: 0.061, StationConfidence: 0.71, Confidence: 0.87);
        RunCouncilLoop(studio, controller, new ScriptedSeats { Script = _ => measured });
        Console.WriteLine("INFO production receipts: " + Outcome(studio.ActiveWingCouncil!));
        foreach (var view in Shown<CouncilConvergenceCard>(studio).Projection.AllCandidates)
        {
            (string Name, double? Shown, double Measured)[] values =
            [
                ("confidence", view.Confidence, 0.87), ("drag", view.DragN, 40), ("drag at Ncrit 2", view.DragNcrit2N, 40 * 0.98), ("drag at Ncrit 4", view.DragNcrit4N, 40 * 1.02),
                ("effective drag", view.EffectiveDragN, 41), ("critical speed", view.VcritKn, 23.5), ("tip lift", view.TipLiftTopSpeed, 0.061)
            ];
            string all = string.Join("; ", values.Select(v => FormattableString.Invariant($"{v.Name} {v.Shown?.ToString("0.####") ?? "none"} (measured {v.Measured:0.####})")));
            Console.WriteLine($"INFO production receipts, {view.Slug}: {all}");
            Require(values.Select(v => v.Measured).Distinct().Count() == values.Length && values.All(v => v.Shown is { } s && Math.Abs(s - v.Measured) < 1e-9), $"{view.Slug} shows what was measured: {all}");
        }
    });

    private static void CheckConfidenceBreaksATie()
    {
        foreach (string best in new[] { "Hybrid North", "Hybrid South", "Gull Glide One" })
            With((controller, studio, pump, _) =>
            {
                RunCouncilLoop(studio, controller, new ScriptedSeats
                {
                    Fails = (kind, stage) => kind == Gemini && stage == "disconfirm",
                    // The ledger keeps no title: the tip lift says which wing is which, and nothing ranks by it.
                    Script = title => new(40, 15, TipCl: title == best ? 0.053 : 0.051, Confidence: title == best ? 0.83 : 0.72)
                });
                Console.WriteLine($"INFO tie, {best} surer: " + Outcome(studio.ActiveWingCouncil!));
                var wings = Shown<CouncilConvergenceCard>(studio).Projection.AllCandidates;
                string slug = wings.Single(v => v.TipLiftTopSpeed == 0.053).Slug;
                string closest = CardText(Shown<WingCandidatePane>(studio).NextActions);
                Require(closest.Contains(slug + " \u00B7", StringComparison.Ordinal), $"of wings that differ only in confidence, {best} ({slug}) is the closest: {closest}");
            });
    }

    // ---------------------------------------------------------------- The production engine with scripted seats

    private static string? Text(CouncilFact fact, string name) =>
        fact.Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Dispositions(WingCouncilReport report) =>
        string.Join(", ", report.Facts.Where(f => f.Kind == "disposition").Select(f => $"{Text(f, "candidate")}={Text(f, "disposition")}"));

    private static string Outcome(WingCouncilReport report)
    {
        var terminal = report.Facts.Single(f => f.Kind == "terminal");
        return $"outcome {Text(terminal, "outcome")}, pick {Text(terminal, "pick") ?? "null"}, runner-up {Text(terminal, "runnerUp") ?? "null"}, dispositions [{Dispositions(report)}]";
    }

    private static T Shown<T>(StudioWorkspaceView studio) where T : Control => studio.GetLogicalDescendants().OfType<T>().Single();

    private static string CardText(Control control) => string.Join("\n", control.GetLogicalDescendants().Select(c => c switch
    {
        TextBlock t => t.Text,
        Button { Content: string b } => b,
        _ => null
    }).Where(t => !string.IsNullOrWhiteSpace(t)));

    /// <summary>Two evaluated seats, the session's consent given, then <c>/wing run</c>: brief, council, promote.</summary>
    private static StudioCommandOutcome RunCouncilLoop(StudioWorkspaceView studio, WorkbenchController controller, ScriptedSeats seats, string? words = null, Action? beforeSend = null)
    {
        var hub = controller.Assistant;
        TwoReadySeats(controller);
        // The transport's handler seam is internal to Analysis, which this assembly is no friend of; the product's own constructor would send.
        var transport = (ByokLlmTransport)Activator.CreateInstance(typeof(ByokLlmTransport), BindingFlags.Instance | BindingFlags.NonPublic, null, [seats, false], null)!;
        var service = new AssistantService(hub.Credentials, hub.SettingsStore, transport);
        studio.MultiModelRigorCouncil = new MultiModelRigorCouncil(service, hub.SettingsStore, measurer: seats, options: new CouncilEngineOptions(RetryDelay: (_, _) => Task.CompletedTask));
        studio.IsCouncilSessionAutoApproveEnabled = true;
        if (words is not null) Require(Wait(studio.ExecuteCommandAsync("/wing brief " + words)).Succeeded, "the brief");
        var outcome = Wait(studio.ExecuteCommandAsync(words is null ? CouncilRun : "/wing run --structured-only"));
        StudioDesktopTests.WaitIdle(controller, studio);
        if (beforeSend is not null)
        {
            beforeSend();
            outcome = Wait(studio.ApproveCouncilConsentAsync());
            StudioDesktopTests.WaitIdle(controller, studio);
        }
        Require(studio.ActiveWingCouncil is not null, "the council ran: " + outcome.ReceiptLine);
        return outcome;
    }

    /// <summary>Two keys and a passed evaluation for each, as a person has them before a council.</summary>
    private static void TwoReadySeats(WorkbenchController controller)
    {
        var hub = controller.Assistant;
        hub.SaveKey(Claude, "sk-ant-council-test-key-0001");
        hub.SaveKey(Gemini, "AIzaCouncilGeminiTestKey000000003");
        var items = AssistantEvalSuite.GetSuiteDefinition().Select(d => d.Reserved
            ? new AssistantEvalItemResult(d.ItemId, d.Title, 0, 0, 0.0, d.Threshold, true, false)
            : new AssistantEvalItemResult(d.ItemId, d.Title, d.Cases.Count, d.Cases.Count, 1.0, d.Threshold, false, true)).ToArray();
        ProviderProfile[] profiles =
        [
            new(Claude, true, AssistantSettings.DefaultAnthropicEndpoint, FrontierModelId.DefaultFor(Claude)),
            new(Gemini, true, AssistantSettings.DefaultGeminiEndpoint, FrontierModelId.DefaultFor(Gemini)),
        ];
        Require(Wait(hub.SaveSettingsAsync(new AssistantSettings(AssistantSettings.FormatId, AssistantSettings.CurrentVersion, profiles, Claude, [Claude, Gemini], Claude,
            profiles.Select(p => AssistantEvalSuite.BuildReceipt(p.ProviderKind, p.EndpointUrl, p.FrontierModelId, DateTimeOffset.UtcNow, items, AssistantEvalMode.Live)).ToArray()))).Succeeded, "two evaluated seats");
    }

    /// <summary>What one wing measures. The guard fails on a negative tip lift; a weak station or a low critical speed only crosses a receipt.</summary>
    private sealed record Measured(double Drag, double VcritKn, double TipCl = 0.05, double StationConfidence = 0.9, double Confidence = 0.9,
        double? NoMarginAtKn = null, string? NoMarginReason = null);

    /// <summary>Two provider replies and the measured values; every other step is the engine's.</summary>
    private sealed class ScriptedSeats : HttpMessageHandler, ICouncilMeasurer
    {
        public Func<AssistantProviderKind, string, bool> Fails { get; init; } = (_, _) => false;
        /// <summary>A reply that is whole and holds no valid answer: the seat stays, its contribution is set aside.</summary>
        public Func<string, bool> AnswersInProse { get; init; } = _ => false;
        public required Func<string, Measured> Script { get; init; }
        public List<string> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct)
        {
            using var doc = JsonDocument.Parse(await message.Content!.ReadAsStringAsync(ct).ConfigureAwait(false));
            var kind = message.RequestUri!.AbsolutePath.EndsWith("/v1/messages", StringComparison.Ordinal) ? Claude : Gemini;
            string user = Strings(doc.RootElement).First(s => s.StartsWith("Stage: ", StringComparison.Ordinal)), stage = Line(user, "Stage: ");
            lock (Asked) Asked.Add(stage);
            if (Fails(kind, stage)) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"error\":\"busy\"}") };
            string packet = Line(user, "packetBlake3 = ");
            string reply = AnswersInProse(stage) ? "I would take the second wing." : stage switch
            {
                "open" => kind == Claude ? Wing(user, "Gull Glide One", "cfdw-glide-root-115", "cfdw-surf-105", "Elliptical", "Gull", -4.0)
                    : Wing(user, "Taper Glide Two", "cfdw-surf-118", "cfdw-surf-105", "Tapered", "Anhedral", -3.5),
                "collaborate" => kind == Claude ? Wing(user, "Hybrid North", "cfdw-glide-root-115", "cfdw-dw-092", "Bell", "Gull", -5.0)
                    : Wing(user, "Hybrid South", "cfdw-surf-118", "cfdw-dw-105", "Tapered", "Anhedral", -3.0),
                "disconfirm" => JsonSerializer.Serialize(new { kind = "wing-council-review", stage, packetBlake3 = packet, findings = Array.Empty<object>() }),
                _ => JsonSerializer.Serialize(new { kind = "wing-council-review", stage, packetBlake3 = packet, adjudications = Array.Empty<object>(),
                    proposedOrder = Ledger(user).Select(c => c.GetProperty("id").GetString()).ToArray() }),
            };
            object body = kind == Claude
                ? new { id = "m", type = "message", content = new[] { new { type = "text", text = reply } }, stop_reason = "end_turn", usage = new { input_tokens = 100, output_tokens = 50 } }
                : new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = reply } } } } }, usageMetadata = new { promptTokenCount = 100, candidatesTokenCount = 50, thoughtsTokenCount = 10 } };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        }

        private static IEnumerable<string> Strings(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.String => [e.GetString()!],
            JsonValueKind.Object => e.EnumerateObject().SelectMany(p => Strings(p.Value)),
            JsonValueKind.Array => e.EnumerateArray().SelectMany(Strings),
            _ => []
        };

        private static string Line(string user, string prefix) => user.Split('\n').First(l => l.StartsWith(prefix, StringComparison.Ordinal))[prefix.Length..];

        private static JsonElement[] Ledger(string user) => [.. JsonDocument.Parse(Line(user, "Ledger (blind JSON): ")).RootElement.EnumerateArray()];

        private static string Wing(string user, string title, string root, string mid, string outline, string arch, double archAngle)
        {
            var reply = new Dictionary<string, object?>
            {
                ["kind"] = "wing-strategy", ["packetBlake3"] = Line(user, "packetBlake3 = "), ["archetypeTitle"] = title, ["summary"] = "Downwind glide wing for the shared brief.",
                ["rootProfileId"] = root, ["midProfileId"] = mid, ["tipProfileId"] = "cfdw-tip-ramp-084", ["planformOutline"] = outline, ["archFamily"] = arch, ["archAngleDeg"] = archAngle,
                ["sweepQuarterChordDeg"] = 3.5, ["washoutDeg"] = -0.4, ["citedRuleIds"] = new[] { "K3D-SEC-01", "K3D-ARCH-01", "K3D-ARCH-02", "K3D-MFG-01" },
                ["provenance"] = new[] { new { fieldName = "rootProfileId", tag = "Inferred", valueDisplay = root, reason = "Root spar section" } }
            };
            if (Line(user, "Stage: ") == "open")
            {
                reply["thesis"] = title + " keeps the outboard panel loaded.";
                reply["assumptions"] = new[] { "Steady downwind runs" };
                reply["failureEdge"] = "Gusts at top speed.";
            }
            else
            {
                var first = Ledger(user)[0];
                string receipt = first.GetProperty("receipts").EnumerateArray().Select(r => r[0].GetString()!).First(id => id.Contains(".effective-drag.", StringComparison.Ordinal));
                reply["inheritsFrom"] = new[] { new { candidateId = first.GetProperty("id").GetString(), trait = "root section and planform", ledgerMetricCited = receipt } };
            }
            return JsonSerializer.Serialize(reply);
        }

        public WingGoalSeekReport Measure(WingGoalSeekRequest request, CancellationToken cancellation)
        {
            var rows = request.Strategy.Candidates.Select(c => Row(c, Script(c.ArchetypeTitle), request.Brief.OperatingTargets)).ToArray();
            return new(WingReportModels.CurrentSchemaVersion, WingReportModels.GoalSeekArtifactKind, WingReportModels.Unverified3dRansStatus, request.Brief.BriefBlake3,
                request.Strategy.StrategyBlake3, request.Brief, request.Seed, request.MaxEvalsPerArchetype, request.WallBudgetSeconds, "completed", rows.Length,
                rows.Count(r => r.Feasible), DesignPrincipleRulebook.RulebookVersion, rows, 1.0);
        }

        /// <summary>A made straight line, not physics: the margin is zero at the critical speed and below zero above it.</summary>
        private static WingSpeedCavitation Cavitation(double speedKn, Measured m)
        {
            if (speedKn == m.NoMarginAtKn) return new(speedKn, 1.0, "eta 0", 1.0, null, null, m.NoMarginReason);
            double margin = (m.VcritKn - speedKn) / 10.0;
            return new(speedKn, 1.0, "eta 0", 1.0, 1.0 - margin, margin, null);
        }

        internal static WingGoalSeekCandidateResult Row(WingStrategyCandidateRecord c, Measured m, IReadOnlyList<WingOperatingTarget> targets)
        {
            var screens = c.Stations.Select((s, i) => new Tier1StationScreenResult(s.StationLabel, i / Math.Max(1.0, c.Stations.Count - 1), s.ProfileId, 300_000, 0.4, 0.008, 0.0085, 4.0,
                i == c.Stations.Count - 1 ? m.StationConfidence : 0.9, 0.3, true, [])).ToArray();
            var guard = ExploitationGuard.Evaluate(m.Confidence, 4.0, m.TipCl, 0.3, targets[^1].CavitationNumberSigma);
            return new(null, guard.Passed, guard.Passed ? null : "WING-GUARD-TIP-LIFT", guard.Passed ? null : string.Join(" ", guard.Failures), c.CandidateSlug, c.CandidateId, c.ArchetypeTitle,
                c.Stations, c.PlanformOutline, c.ArchFamily, m.Drag, m.Drag * 0.98, m.Drag * 1.02, m.Drag + 1.0, m.VcritKn, null, screens,
                new Tier2ProxyMetrics(-0.4, -0.05, 0.9, 0.3, m.TipCl, 1.0, "test"), guard, c.RuleCitations, c.SourceBlake3, c.SurfaceHash, c.FoilDslBase64Chunks,
                [.. targets.Select(t => Cavitation(t.SpeedKn, m))]);
        }
    }
}
