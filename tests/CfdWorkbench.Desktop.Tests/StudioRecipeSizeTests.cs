using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Studio;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>The recipe holds the stated sizes, and a stated speed that cannot be flown is named and does not bar the wing (Ruling 426 D1).</summary>
internal static class StudioRecipeSizeTests
{
    public static void Run()
    {
        DesktopChecks.Check("WingRecipe_TheMauiPromptGetsAWing", MauiGetsAWing);
        DesktopChecks.Check("WingRecipe_TheStructuredBriefHoldsItsRanges", () => HoldsItsRanges(Reference("human-prompt-2-structured.txt")));
        DesktopChecks.Check("WingRecipe_EachOutlineHoldsTheStatedArea", () => HoldsItsRanges("90 kg rider, area 850 to 900 cm2, span under 1000 mm, 12 to 18 kn"));
        DesktopChecks.Check("WingRecipe_WhatGivesWayIsNamed", GivesWay);
        DesktopChecks.Check("WingRecipe_AWingOutsideAConstraintIsNotPromoted", OutsideIsNotPromoted);
        DesktopChecks.Check("WingEllipse_ItsButtonNamesTheTipStrips", TipStrips);
        DesktopChecks.Check("WingGull_TheCardAndTheStiffnessSayWhatTheCurveDoes", Gull);
        DesktopChecks.Check("WingGull_AWingThatRisesToItsTipIsNone", DihedralIsNoGull);
        DesktopChecks.Check("WingHeights_TheWordsReachTheReadingTheCardAndTheCommand", StatedHeights);
        DesktopChecks.Check("WingEllipse_ARunPromotesNothingBesideTheWingOfTheWords", RunBesideTheWords);
        DesktopChecks.Check("WingGull_TheOutlineCatalogNamesNoDroopedTipSo", CatalogNames);
        DesktopChecks.Check("WingGull_AFirstThatIsNoGullIsNotPromotedForWhoAsksForOne", GullBesideTheFirst);
        DesktopChecks.Check("WingEllipse_AnAddedSpeedIsNotCalledStated", NoStatedSpeed);
        foreach (var (name, words, ellipse, gull) in TheirWords)
            DesktopChecks.Check("WingWords_" + name, () => WordsToWing(name, words, ellipse, gull));
        // Two checks: together they took 65 s on a slow hosted runner, more than half of the limit of a suite.
        DesktopChecks.Check("WingRecipe_ASpeedTooLowIsNamedAndTheWingIsOffered", () => TooLow("90 kg rider, 8 to 22 kn, area 800 cm2, span under 950 mm"));
        DesktopChecks.Check("WingRecipe_ASpeedTooLowInAListIsNamedAndTheWingIsOffered", () => TooLow("goals - 90 kg rider - 8 to 22 kn constraints - area 800 cm2 - span under 950 mm"));
        DesktopChecks.Check("WingRecipe_AStoredSearchSelectsNothing", StoredSearch);
        DesktopChecks.Check("WingRecipe_ASpeedStatedAsALimitBars", () => InStudio("90 kg rider, must fly at 8 kn, 15 kn and 20 kn, area 800 cm2, span under 950 mm", (studio, _) =>
            Require(studio.ActiveWingGoalSeek!.FeasibleCount == 0, "a wing is offered although 8 kn is a limit")));
    }

    private static string Reference(string file) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(Self())!, "..", "fixtures", "wing-brief", file)).ReplaceLineEndings(" ");
    private static string Self([System.Runtime.CompilerServices.CallerFilePath] string self = "") => self;

    /// <summary>Text to result on the recipe path, offline. The second argument is the reply of the goal seek.</summary>
    private static void InStudio(string text, Action<StudioWorkspaceView, string> check) => StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
    {
        foreach (string command in new[] { "/wing brief " + text, "/wing strategize --structured-only" })
            Require(Wait(studio.ExecuteCommandAsync(command)) is { Succeeded: true } done, "Setup: " + command);
        var seek = Wait(studio.ExecuteCommandAsync("/wing goal-seek --budget 1"));
        StudioDesktopTests.WaitIdle(controller, studio);
        settle = () => StudioDesktopTests.WaitIdle(controller, studio);
        Require(studio.ActiveWingGoalSeek is not null, "Setup: the goal seek ran: " + seek.ReceiptLine);
        check(studio, seek.ReceiptLine);
    });

    private static Action settle = () => { };
    private static void WaitIdle() => settle();

    private static byte[] Source(WingGoalSeekCandidateResult wing) => Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks));

    /// <summary>The limits of the words against the built wing, counted here and not by the recipe.</summary>
    private static string[] Outside(string text, WingEstimates size)
    {
        double Actual(WingLimitKind kind) => kind switch
        {
            WingLimitKind.Span => size.OverallSpanMeters * 1000, WingLimitKind.Area => size.AreaSquareMeters * 10_000, WingLimitKind.AspectRatio => size.AspectRatio, WingLimitKind.RootChord => size.RootChordMeters * 1000,
            WingLimitKind.TipChord => size.TipChordBeforeRoundingMeters * 1000, _ => size.TipChordBeforeRoundingMeters / size.RootChordMeters * 100
        };
        return [.. WingRequestReader.Read(text).Limits.Where(l => l.Relation switch
        {
            WingLimitRelation.Below => !(Actual(l.Kind) < l.Value), WingLimitRelation.AtMost => !(Actual(l.Kind) <= l.Value), WingLimitRelation.Above => !(Actual(l.Kind) > l.Value), WingLimitRelation.AtLeast => !(Actual(l.Kind) >= l.Value), _ => false
        }).Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Kind} {l.Relation} {l.Value}: {Actual(l.Kind):0.##}"))];
    }

    private static void MauiGetsAWing()
    {
        string text = Reference("human-prompt-2026-12-30.txt");
        InStudio(text, (studio, receipt) =>
        {
            var offered = studio.ActiveWingGoalSeek!.Candidates.Where(c => c.Feasible).ToArray();
            Require(offered.Length > 0, "no wing is offered: " + receipt);
            // Every number stands with its own speed, and the words of the tip say what is built.
            Require(!receipt.Contains("Vcrit", StringComparison.Ordinal) && !receipt.Contains("air-dam", StringComparison.Ordinal) && receipt.Contains("Smallest pressure margin ", StringComparison.Ordinal), receipt);
            Require(receipt.Contains("Tip corners rounded by ", StringComparison.Ordinal) && !receipt.Contains("rounded tip", StringComparison.OrdinalIgnoreCase), receipt);
            Require(receipt.Contains(" are not in it.", StringComparison.Ordinal) && !receipt.Contains(" kn is not in it. ", StringComparison.Ordinal) || !receipt.Contains(" and 15 and ", StringComparison.Ordinal), receipt);
            Require(studio.StreamText.Contains("\"the smaller the better\"", StringComparison.Ordinal) && studio.StreamText.Contains("is not used by the recipe yet", StringComparison.Ordinal), "the wish of the area: " + studio.StreamText);
            Require(receipt.Contains("Your 10 kn is tight: this wing trims there with less than the 15 % allowance. About 870 cm² would meet the allowance in the lift method.", StringComparison.Ordinal), "his lowest speed: " + receipt);
            Require(studio.StreamText.Contains("Among three wings it takes the place of the recipe Tapered Pocket Cruiser.", StringComparison.Ordinal), "the recipe that gave its place");
            // What the reading says of his wishes, against the wings themselves.
            string read = studio.StreamText;
            string[] sections = [.. studio.ActiveWingGoalSeek!.Candidates[0].Stations.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.ProfileId} ({s.ThicknessRatio * 100:0.0} %)"))];
            Require(read.Contains($"Stated \"3 phase foil section\": used: each wing has three sections. The first wing has {sections[0]} at the root, {sections[1]} at 55 % of the half span and {sections[2]} at the tip. They are not optimized for your goals.", StringComparison.Ordinal), "his three sections: " + read);
            Require(read.Contains("read as tip chord under 20 % of the root chord. Each recipe wing shows its own.", StringComparison.Ordinal) && !read.Contains("plans 19.9 %", StringComparison.Ordinal), "his taper: " + read);
            Require(read.Contains("The sections of the recipes are Workbench's own. None is an Eppler section or made from one.", StringComparison.Ordinal), "Eppler: " + read);
            string open = read.Split('\n').Single(l => l.Contains("The recipe does not use them: ", StringComparison.Ordinal));
            foreach (string used in new[] { "90kg", "surface area", "less than 20%", "tapered outline", "Tip must be rounded", "gull", "elliptical" }) Require(!open.Contains(used, StringComparison.OrdinalIgnoreCase), $"\"{used}\" stands under what is not used: {open}");
            foreach (string wish in new[] { "pitch stability", "low stall speed", "advanced rider", "Eppler pressure recovery", "optimize for low end lift at root" }) Require(open.Contains(wish, StringComparison.OrdinalIgnoreCase), $"\"{wish}\" is lost: {open}");
            string card = string.Join("\n", studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single().GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
            Require(!card.Contains("Vcrit", StringComparison.Ordinal) && !card.Contains("air-dam advisory", StringComparison.Ordinal) && card.Contains("Margin", StringComparison.Ordinal) && card.Contains("deep-water pressures at 0.4 m; no roughness, gust, turn or tip vortex.", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(card, "Smallest pressure margin [0-9.]+, at [0-9.]+ kn, at eta [0-9.]+, with the section at -?[0-9.]+ degrees"), card);
            var setup = new WingDraftSetup(studio.ActiveWingBrief!, WingRequestReader.Read(text));
            var wrong = new List<string>();
            foreach (var wing in offered)
            {
                byte[] source = Source(wing);
                var size = WingEstimates.From(source, "check", 0);
                string[] outside = Outside(text, size);
                // The evaluator of the drafts measures the wing again, by its own code.
                var judged = new WingSourceEvaluator().Evaluate(setup, System.Text.Encoding.UTF8.GetString(source), 4, default);
                string[] untrimmed = [.. judged.Points.Where(p => p.AlphaDeg is null).Select(p => p.SpeedKn + " kn")];
                if (outside.Length == 0 && untrimmed.Length == 0 && judged.Points.Count == 3 && judged.Corners.Count == 2 && judged.Corners.All(c => c.Refusal is null && c.RadiusMeters > 0) && size.TipChordMeters < size.RootChordMeters) return;
                wrong.Add($"{wing.CandidateSlug}: outside {string.Join(", ", outside)}; no trim at {string.Join(", ", untrimmed)}; corners {string.Join(", ", judged.Corners.Select(c => c.Rail + " " + (c.Refusal ?? "ok")))}; {string.Join(", ", judged.Reasons.Select(r => r.Code + " " + r.SpeedKn + " " + r.Detail))}");
            }
            Require(false, "no offered wing holds every stated range and trims at 10, 15 and 20 kn:\n" + string.Join("\n", wrong));
        });
    }

    /// <summary>A wing that leaves a stated range says so. In silence none does.</summary>
    private static void HoldsItsRanges(string text) => InStudio(text, (studio, receipt) =>
    {
        int holds = 0;
        foreach (var wing in studio.ActiveWingGoalSeek!.Candidates)
        {
            string[] outside = Outside(text, WingEstimates.From(Source(wing), "check", 0));
            if (outside.Length == 0) holds++;
            string own = receipt[receipt.IndexOf('[' + wing.CandidateSlug + ']', StringComparison.Ordinal)..];
            int next = own.IndexOf("\n  ", 1, StringComparison.Ordinal);
            while (next >= 0 && own[next + 3] == ' ') next = own.IndexOf("\n  ", next + 1, StringComparison.Ordinal);
            if (next > 0) own = own[..next];
            Require(outside.Length == 0 || own.Contains("Outside your constraints: ", StringComparison.Ordinal), $"{wing.CandidateSlug} leaves {string.Join(", ", outside)} without a word:\n{own}");
        }
        Require(holds > 0, "no outline holds every stated range: " + receipt);
    });

    /// <summary>Area 900 and aspect ratio 11 need a span of 995 mm, and the span is under 900: something gives way, and it is named.</summary>
    private static void GivesWay() => StudioWingCouncilTests.InGreenfieldStudio((_, studio) =>
    {
        Require(Wait(studio.ExecuteCommandAsync("/wing brief 90 kg rider, area 800 to 900 cm2, root chord 90 to 95 mm, span under 900 mm, 12 to 18 kn")).Succeeded, "Setup: the brief");
        string receipt = Wait(studio.ExecuteCommandAsync("/wing strategize --structured-only")).ReceiptLine;
        Require(receipt.Contains("Outside your constraints: root chord ", StringComparison.Ordinal) && receipt.Contains(" mm, you asked for 90 to 95 mm.", StringComparison.Ordinal), receipt);
        Require(!receipt.Contains("constraints: area", StringComparison.Ordinal) && !receipt.Contains("constraints: span", StringComparison.Ordinal), "the area and the span hold: " + receipt);
    });

    /// <summary>Ruling 428 D2: a wing outside a constraint is shown, and neither the command nor a button promotes it.</summary>
    private static void OutsideIsNotPromoted()
    {
        string text = Reference("human-prompt-2-structured.txt");
        InStudio(text, (studio, receipt) =>
        {
            var outside = studio.ActiveWingGoalSeek!.Candidates.FirstOrDefault(c => c.Feasible && Outside(text, WingEstimates.From(Source(c), "check", 0)).Length > 0);
            Require(outside is not null, "Setup: one outline is outside a constraint: " + receipt);
            var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
            Require(pane.Selected?.CandidateId != outside!.CandidateId, "it is chosen for the person");
            var list = pane.GetLogicalDescendants().OfType<ListBox>().First();
            list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => (i.Tag as WingGoalSeekCandidateResult)?.CandidateId == outside.CandidateId);
            Wait(pane.PreviewReady);
            WaitIdle();
            Require(pane.Selected?.CandidateId == outside.CandidateId && !pane.Promote.IsEnabled && !pane.NextActions.ActionButtons[0].IsEnabled, "a button promotes it");
            Require(string.Join("\n", pane.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text)).Contains(StudioCopy.WingPromoteOutside, StringComparison.Ordinal), "the reason is not shown");
            var refused = Wait(studio.ExecuteCommandAsync("/wing promote " + outside.CandidateSlug));
            Require(refused.RefusalCode == "WING-OUTSIDE-CONSTRAINT" && !refused.MutatedGeometry && refused.ReceiptLine.Contains("Outside your constraints: ", StringComparison.Ordinal), $"{refused.RefusalCode}: {refused.ReceiptLine}");
        });
    }

    /// <summary>The wing of the words stands first, has no place in the order, and one button alone promotes it, with the word for its tip strips (Ruling 435 D2).</summary>
    private static void TipStrips() => InStudio("surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, sheared ellipse, area 800 cm2, span under 890 mm", (studio, receipt) =>
    {
        var wing = studio.ActiveWingGoalSeek!.Candidates[0];
        Require(wing is { Feasible: true, CandidateSlug: "sheared-ellipse-carve", ParetoRank: null, TipStrips: not null }, "it is offered first: " + receipt);
        Require(receipt.Contains("Not ranked [sheared-ellipse-carve]", StringComparison.Ordinal) && receipt.Contains("    Your words chose this shape.", StringComparison.Ordinal) && receipt.Contains("Not ranked: the drag of its very tip cannot be judged.", StringComparison.Ordinal) && receipt.Contains("Drag computed, tip strips not judged: ", StringComparison.Ordinal) && receipt.Contains("A difference smaller than their drag decides nothing.", StringComparison.Ordinal), receipt);
        Require(!receipt.Contains("/wing promote sheared-ellipse-carve", StringComparison.Ordinal), "it is recommended to the person: " + receipt);
        var refused = Wait(studio.ExecuteCommandAsync("/wing promote sheared-ellipse-carve"));
        Require(refused.RefusalCode == "WING-TIP-NOT-JUDGED" && !refused.MutatedGeometry, $"{refused.RefusalCode}: {refused.ReceiptLine}");
        var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        var list = pane.GetLogicalDescendants().OfType<ListBox>().First();
        list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => (i.Tag as WingGoalSeekCandidateResult)?.CandidateId == wing.CandidateId);
        Wait(pane.PreviewReady);
        WaitIdle();
        Require(pane.Promote.IsEnabled && Equals(pane.Promote.Content, "Promote, although its tip strips are not judged"), "the button: " + pane.Promote.Content);
        Require(!pane.NextActions.ActionButtons[0].IsEnabled, "a second button promotes it without the word");
        var applied = new TaskCompletionSource<StudioCommandOutcome>();
        studio.OnCommandExecuted = outcome => applied.TrySetResult(outcome);
        pane.Promote.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var promoted = Wait(applied.Task);
        WaitIdle();
        Require(promoted.MutatedGeometry && promoted.ReceiptLine.Contains("tip strips not judged", StringComparison.Ordinal), "the promotion: " + promoted.ReceiptLine);
        // One wing shows one lowest speed on its card and in its verdict (Ruling 438 D1), and the verdict judges the tip as the card does.
        string line = receipt.Split('\n').Select(l => l.Trim()).First(l => l.StartsWith("The front wing alone carries ", StringComparison.Ordinal));
        string analyzed = Wait(studio.ExecuteCommandAsync("/analyze")).ReceiptLine;
        WaitIdle();
        string shown = analyzed + "\n" + studio.StreamText;
        Require(shown.Contains(line, StringComparison.Ordinal) && shown.Contains("are swept past 30 degrees and are not judged; their drag counts as computed.", StringComparison.Ordinal), $"the card: {line}\nthe verdict: {shown}");
        Wait(studio.ExecuteCommandAsync("/verdict --offline"));
        WaitIdle();
        Require(studio.FindControl<TextBlock>("VerdictNotCheckedText") is { Text: { } not } && not.Contains("are swept past 30 degrees and are not judged; their drag counts as computed.", StringComparison.Ordinal), "the verdict itself does not say it");
    });

    /// <summary>The wings that a search of an earlier build found: none has a place, none is selected, and a person may promote each by hand (Ruling 440).</summary>
    private static void StoredSearch() => InStudio("surf, 90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm", (studio, receipt) =>
    {
        var fresh = studio.ActiveWingGoalSeek!;
        Require(receipt.Contains("Each wing is a recipe for your brief, measured. Workbench did not search for a better one.", StringComparison.Ordinal), receipt);
        Require(studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single().Selected is not null, "a measured recipe is selected");
        studio.ReplaceWingGoalSeekForTesting(fresh with { MaxEvalsPerArchetype = 8, EvaluationsRun = 24 });
        WaitIdle();
        var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        Require(pane.Selected is null && !pane.Promote.IsEnabled, "it is chosen for the person: " + pane.Selected?.CandidateSlug);
        var feasible = studio.ActiveWingGoalSeek!.Candidates.Where(c => c.Feasible).ToArray();
        Require(feasible.Length > 0 && feasible.All(c => StudioWorkspaceView.WingRank(c) == "Ordered by the earlier rule"), string.Join(" ", feasible.Select(StudioWorkspaceView.WingRank)));
        var list = pane.GetLogicalDescendants().OfType<ListBox>().First();
        list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => (i.Tag as WingGoalSeekCandidateResult)?.CandidateId == feasible[0].CandidateId);
        Wait(pane.PreviewReady);
        WaitIdle();
        Require(pane.Promote.IsEnabled, "a person may promote it by hand");
    });

    /// <summary>The gull of the words: its card names the height, the loose roll and both areas, and beside the stiffness of the open wing stands what the beam leaves out.</summary>
    private static void Gull() => InStudio("surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, gull wing, sheared ellipse, area 800 cm2, span under 890 mm", (studio, receipt) =>
    {
        var wing = studio.ActiveWingGoalSeek!.Candidates[0];
        Require(wing is { Feasible: true, CandidateSlug: "sheared-ellipse-carve", ArchFamily: ArchFamily.CrestedGull }, "it is offered: " + receipt);
        Require(receipt.Contains("Gull: the leading edge stands highest 5.0 % of the half span (22 mm) above the root, at 30 % of the half span. The tips stand 8.0 % (36 mm) below the root. Workbench chose to measure it so, and that can change.", StringComparison.Ordinal) &&
            receipt.Contains("    The roll damping below is a strip estimate from the plan alone; it is the same for a flat wing. Drooped tips act in sideslip: the wing levels itself less, which riders feel as looser roll. Workbench does not size that effect.", StringComparison.Ordinal) &&
            receipt.Contains("cm² is the projected one, as you state it. The surface along the arch is ", StringComparison.Ordinal), receipt);
        var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        var list = pane.GetLogicalDescendants().OfType<ListBox>().First();
        list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => (i.Tag as WingGoalSeekCandidateResult)?.CandidateId == wing.CandidateId);
        Wait(pane.PreviewReady);
        WaitIdle();
        var applied = new TaskCompletionSource<StudioCommandOutcome>();
        studio.OnCommandExecuted = outcome => applied.TrySetResult(outcome);
        pane.Promote.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var promoted = Wait(applied.Task);
        WaitIdle();
        Require(promoted.MutatedGeometry, "it is promoted: " + promoted.ReceiptLine);
        string analyzed = Wait(studio.ExecuteCommandAsync("/analyze")).ReceiptLine;
        WaitIdle();
        studio.SetRightSurface(StudioRightSurface.Table);
        string rows = string.Join(" | ", studio.FindControl<StackPanel>("TableStiffnessRows")!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Require(rows.Contains("1g tip deflection", StringComparison.Ordinal) && rows.Contains("Straight-beam estimate: the curve of the arch is not in it; this wing bends more.", StringComparison.Ordinal), "the stiffness rows: " + rows + " | " + analyzed);
    });

    /// <summary>Stated heights (FR-369): what is read stands in the answer to the brief, every card measures its wing, a promoted one has them, and the command sets others.</summary>
    private static void StatedHeights() => StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
    {
        settle = () => StudioDesktopTests.WaitIdle(controller, studio);
        string Say(string command) { string line = Wait(studio.ExecuteCommandAsync(command)).ReceiptLine; WaitIdle(); return line; }
        string unclear = Say("/wing brief " + TheirSizes + "A gull with its crest 3 % high at 40 %, a trough at 75 %.");
        Require(unclear.Contains("You gave no height for the trough at 75 %. State it, for example -1 %.", StringComparison.Ordinal) && studio.ActiveWingBrief is null, "an unclear height: " + unclear);
        string read = Say("/wing brief " + TheirSizes + "A gull wing with its crest 3 % high at 40 % of the half span and the tips 4 % below the root.");
        Require(read.Contains("Heights read: root 0, crest +3 % at 40 %, tip -4 %. A smooth curve, level at the root.", StringComparison.Ordinal) && !read.Contains("not used:", StringComparison.Ordinal) && read.Contains("The recipe does not use them: surf.", StringComparison.Ordinal) && !read.Contains("rises to 5 %", StringComparison.Ordinal), read);
        Say("/wing strategize --structured-only");
        string receipt = Say("/wing goal-seek --budget 1");
        const string met = "Your heights are met: asked +3.0 % (";
        var wings = studio.ActiveWingGoalSeek!.Candidates;
        Require(wings.Count == 3 && receipt.Split(met).Length == 4, "every card measures its wing: " + receipt);
        string wrong = string.Join(" ", StudioWorkspaceView.WingLines(wings[0], null, words: "gull crest 4 % at 40 %, tips 4 % below the root"));
        Require(wrong.Contains("Your heights are missed: asked +4.0 % (", StringComparison.Ordinal) && wrong.Contains(" mm), got +3.0 % (", StringComparison.Ordinal), wrong);
        // A pick of a council that misses a stated height waits for the person, whatever moved it; one that holds them all does not.
        var mine = studio.ActiveWingBrief!;
        Require(StudioWorkspaceView.PickHeldBack(mine, CouncilMode.StructuredOnly, wings[0]) is null, "a pick at the stated heights is held back");
        string? waits = StudioWorkspaceView.PickHeldBack(mine with { RawUserPrompt = "gull crest 4 % at 40 %, tips 4 % below the root" }, CouncilMode.StructuredOnly, wings[0]);
        Require(waits?.StartsWith($"Nothing is promoted for you: {wings[0].CandidateSlug} misses heights that you state: asked +4.0 % (", StringComparison.Ordinal) == true, "a pick off the stated heights: " + waits);
        string promoted = Say("/wing promote " + wings.First(w => w.Feasible).CandidateSlug);
        Require(WingHeightCheck.Of(WingHeightRequest.In("gull crest 3 % at 40 %, tip -4 %")!, controller.ActiveSession.Snapshot().Source).Met, "the promoted wing: " + promoted);
        string set = Say("/edit height 50% +2%, 75% -1%, tip 0");
        Require(set.Contains("Your heights are met: asked +2.0 % (", StringComparison.Ordinal) && WingHeightCheck.Of(WingHeightRequest.In("gull +2 % at 50 %, -1 % at 75 %, tip 0")!, controller.ActiveSession.Snapshot().Source).Met, "the command: " + set);
    });

    /// <summary>A gull has its crest inside the half span and falls after it. The dihedral cruiser is highest at its tip.</summary>
    private static void DihedralIsNoGull()
    {
        foreach (bool asked in new[] { false, true })
            InStudio("wingfoil freeride, 90 kg rider, 12 to 20 kn, area 800 cm2, span under 950 mm" + (asked ? ", gull wing" : ""), (studio, receipt) =>
            {
                Require(studio.ActiveWingGoalSeek!.Candidates.Any(c => c.CandidateSlug == "dihedral-cruiser"), "Setup: " + receipt);
                foreach (var wing in studio.ActiveWingGoalSeek.Candidates)
                {
                    bool named = StudioWorkspaceView.WingLines(wing, null).Any(l => l.StartsWith("Gull:", StringComparison.Ordinal));
                    Require(named == (asked && wing.ArchFamily == ArchFamily.CrestedGull), $"{wing.CandidateSlug}, gull asked {asked}: named a gull {named}");
                }
            });
    }

    /// <summary>Cold water and a large wing: the speed without a drag was added by Workbench, so the card does not say that the person states it.</summary>
    private static void NoStatedSpeed() => InStudio("surf, 90 kg rider, 8 °C sea water, sheared ellipse, area 1300 cm2, span under 1150 mm", (studio, receipt) =>
    {
        var wing = studio.ActiveWingGoalSeek!.Candidates.Single(c => c.CandidateSlug == "sheared-ellipse-carve");
        string card = string.Join("\n", StudioWorkspaceView.WingLines(wing, null));
        Require(wing.Feasible && card.Contains("No drag at ", StringComparison.Ordinal) && !card.Contains("you state", StringComparison.Ordinal), card + "\n" + receipt);
    });

    /// <summary>Where the words chose a wing that no order holds, a run promotes nothing: it names both wings and how to take each.</summary>
    private static void RunBesideTheWords()
    {
        foreach (bool ellipse in new[] { true, false })
            StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
            {
                string text = "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm" + (ellipse ? ", sheared ellipse" : "");
                Require(Wait(studio.ExecuteCommandAsync("/wing brief " + text)).Succeeded, "Setup: the brief");
                var ran = Wait(studio.ExecuteCommandAsync("/wing run --structured-only"));
                StudioDesktopTests.WaitIdle(controller, studio);
                if (!ellipse) { Require(ran.MutatedGeometry, "without such a wing the first of the order is promoted: " + ran.ReceiptLine); return; }
                Require(!ran.MutatedGeometry, "it promoted for the person: " + ran.ReceiptLine);
                Require(studio.StreamText.Contains("Your words chose sheared-ellipse-carve, and it is not the first of the order, so nothing is promoted for you. The button on its card takes it; /wing promote surf-droop-carve takes the first.", StringComparison.Ordinal), studio.StreamText);
            });
    }

    /// <summary>A gull asked for alone: a first of the order that is no gull is not promoted for the person.</summary>
    private static void GullBesideTheFirst()
    {
        var wings = new Dictionary<bool, WingGoalSeekReport>();
        InStudio("surf, 90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm, gull wing", (studio, _) => wings[true] = studio.ActiveWingGoalSeek!);
        InStudio("surf, 90 kg rider, 10 to 20 kn, area 800 cm2, span under 950 mm", (studio, _) => wings[false] = studio.ActiveWingGoalSeek!);
        foreach (bool asked in new[] { true, false })
        {
            var report = wings[asked];
            var gull = report.Candidates.FirstOrDefault(c => c.Feasible && c.ArchFamily == ArchFamily.CrestedGull);
            Require(gull is not null == asked, "Setup: the gull");
            foreach (var first in report.Candidates.Where(c => c.Feasible))
                Require(StudioWorkspaceView.BesideTheWords(report, first, report.Brief) is not null == (asked && first.ArchFamily != ArchFamily.CrestedGull), $"gull asked {asked}, first {first.CandidateSlug} {first.ArchFamily}");
        }
    }

    private const string TheirSizes = "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm. ";
    private static readonly (string Name, string Words, bool Ellipse, bool Gull)[] TheirWords =
    [
        ("TheEllipse", "I want a sheared ellipse with a straight trailing edge and a round tip.", true, false),
        ("TheGull", "On the gull go with 5%.", false, true),
        ("Both", "A sheared ellipse with a straight trailing edge, a round tip and a 5 percent gull.", true, true),
        ("RoundedTipsAndAStraightTrailingEdge", "Rounded tips and a straight trailing edge.", true, false)
    ];

    /// <summary>
    /// A person's own sentence to the wing that they ride: it is offered and drawn, measured here against the words, promoted by its button,
    /// judged, warned about before a 3D solve, saved, and the same wing after the project is opened again.
    /// </summary>
    private static void WordsToWing(string name, string words, bool ellipse, bool gull) => StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
    {
        settle = () => StudioDesktopTests.WaitIdle(controller, studio);
        string read = Wait(studio.ExecuteCommandAsync("/wing brief " + TheirSizes + words)).ReceiptLine;
        Require(Wait(studio.ExecuteCommandAsync("/wing strategize --structured-only")).Succeeded, "Setup: the strategy");
        string receipt = Wait(studio.ExecuteCommandAsync("/wing goal-seek --budget 1")).ReceiptLine;
        WaitIdle();
        var wing = studio.ActiveWingGoalSeek!.Candidates.FirstOrDefault(c => c.Feasible && (ellipse ? c.PlanformOutline == PlanformOutline.ShearedEllipse : c.ArchFamily == ArchFamily.CrestedGull));
        Require(wing is not null, "the wing of the words is not offered: " + receipt);
        byte[] source = Source(wing!);
        Measure(source, ellipse, gull, TheirSizes + words);
        string card = string.Join("\n", StudioWorkspaceView.WingLines(wing!, studio.ActiveWingBrief!.StatedLimits));
        Console.WriteLine($"INFO words {name} read: {read.ReplaceLineEndings(" | ")}\nINFO words {name} card: {card.ReplaceLineEndings(" | ")}");
        // The reading says which words are used and for what, and no value of theirs is turned down.
        Require(!read.Contains("not used:", StringComparison.Ordinal) && read.Contains("Used, in the outline of the wing Sheared Ellipse Carve: ", StringComparison.Ordinal) == ellipse && read.Contains("Used, in the arch of the wings", StringComparison.Ordinal) == gull
            && read.Contains("used: the gull rises to this share of the half span, measured at the leading edge.", StringComparison.Ordinal) == gull && read.Contains("Used, in the corners of the tip: ", StringComparison.Ordinal) == ellipse, read);
        Require(card.StartsWith("Your words chose this shape.", StringComparison.Ordinal) && card.Contains(gull ? "Gull: the leading edge stands highest 5.0 % of the half span (22 mm) above the root, at 30 % of the half span. The tips stand 8.0 % (36 mm) below the root."
            : "Drooped tips: the leading edge of the tip stands 8.0 % of the half span (36 mm) below the root.", StringComparison.Ordinal) && !card.Contains("Gave way", StringComparison.Ordinal) && !card.Contains("Outside your constraints", StringComparison.Ordinal), card);
        Require(!receipt.Contains("Next step: run /wing promote", StringComparison.Ordinal) || receipt.Contains("run /wing promote " + wing!.CandidateSlug, StringComparison.Ordinal), "another wing is recommended: " + receipt);

        var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
        var list = pane.GetLogicalDescendants().OfType<ListBox>().First();
        list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => (i.Tag as WingGoalSeekCandidateResult)?.CandidateId == wing!.CandidateId);
        Wait(pane.PreviewReady);
        WaitIdle();
        Picture(studio, name + "-card");
        Require(pane.Promote.IsEnabled, "no button takes it: " + pane.Promote.Content);
        var applied = new TaskCompletionSource<StudioCommandOutcome>();
        studio.OnCommandExecuted = outcome => applied.TrySetResult(outcome);
        pane.Promote.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var promoted = Wait(applied.Task);
        WaitIdle();
        studio.OnCommandExecuted = null;
        Require(promoted.MutatedGeometry && controller.ActiveSession.Snapshot().Source.AsSpan().SequenceEqual(source), "the open wing is another one: " + promoted.ReceiptLine);
        string table = Texts(pane);
        Require(table.Contains(wing!.CandidateSlug + " is your open wing now. Rerun screening before you promote another.", StringComparison.Ordinal) && !table.Contains("Out of date", StringComparison.Ordinal), table);

        Require(Wait(studio.ExecuteCommandAsync("/verdict --offline")).Succeeded, "the verdict");
        WaitIdle();
        string lowest = card.Split('\n').First(l => l.StartsWith("The front wing alone carries ", StringComparison.Ordinal));
        string speed = System.Text.RegularExpressions.Regex.Match(lowest, @"from ([0-9.]+ kn)").Groups[1].Value;
        string verdict = Texts(studio.FindControl<ScrollViewer>("VerdictSurface")!);
        Console.WriteLine($"INFO words {name} lowest speed {speed}, verdict: {verdict.ReplaceLineEndings(" | ")}");
        Require(speed.Length > 0 && studio.LatestLocalEvaluation!.TakeoffKnots is { } verdictSpeed && speed == verdictSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " kn" && verdict.Contains(speed, StringComparison.Ordinal), $"the card says {speed}, the verdict {studio.LatestLocalEvaluation!.TakeoffKnots}");
        Picture(studio, name + "-verdict");
        studio.SetRightSurface(StudioRightSurface.Flow3D);
        WaitIdle();
        Picture(studio, name + "-3d");

        // Before a person starts a solve: no mesher of the app keeps the closing tip of the ellipse, and the setup and its button say how far off it would be.
        // The gull alone keeps its cut tip, and the setup stands as it was once the comparison has ended.
        Wait(studio.ExecuteCommandAsync("/solve"));
        Wait(studio.ExecuteCommandAsync("15 kn, at 3 degrees, 45 cm deep, salt water at 15 C"));
        Require(studio.FindControl<TextBlock>("Stage2QuestionText")!.Text == CfdWorkbench.Core.CfdRun.WingShapeCopy.Measuring, "nothing says that the tip is being compared: " + studio.FindControl<TextBlock>("Stage2QuestionText")!.Text);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        DesktopChecks.PumpToCompletion(controller.MeasureTipAsync(), "the measure of the meshed tip", TimeSpan.FromSeconds(90));
        Console.WriteLine($"INFO words {name} the tip was compared in {clock.Elapsed.TotalSeconds:0.0} s");
        WaitIdle();
        string setup = studio.FindControl<TextBlock>("Stage2QuestionText")!.Text!, start = (string)studio.FindControl<Button>("Stage2ConfirmRunButton")!.Content!;
        if (!ellipse) Require(controller.TipShape is not null && controller.SquaredTip is null && setup.StartsWith("Simulation setup is complete. Click Confirm", StringComparison.Ordinal) && start == "Confirm & start solve", setup + " | " + start);
        else
        {
            Require(setup.Contains("The mesh would square off this tip, 8.7 mm from your design, so the result is for another shape.", StringComparison.Ordinal) && start == "Solve with a squared tip, 8.7 mm from your design", setup + " | " + start);
        }

        string folder = TestTemp.NewDirectory("wing-words-"), project = Path.Combine(folder, "words.cfdw.json");
        try
        {
            Require(Wait(controller.SaveAsync(project)).Code == "OK", "the project is saved");
            using var second = new WorkbenchController();
            Require(Wait(second.OpenAsync(project)) is OpenOutcome.Opened, "the project opens again");
            Require(second.ActiveSession.Snapshot().Source.AsSpan().SequenceEqual(source), "the wing is another one after a save");
        }
        finally { Directory.Delete(folder, recursive: true); }
    });

    private static string Texts(Control of) => string.Join("\n", of.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).Select(t => t.Text));

    /// <summary>The built wing against the words, by the points of its curves and not by what the recipe says.</summary>
    private static void Measure(byte[] source, bool ellipse, bool gull, string text)
    {
        var size = WingEstimates.From(source, "check", 0);
        var view = Planform.View(source, "check", 0);
        var heights = Channels.View(source, "dihedral", "check", 0).Samples;
        double half = size.SpanMeters * 500;
        double Trail(double eta) => 1000 * Planform.Probe(view, eta).TrailingAftMeters;
        double off = Enumerable.Range(0, 451).Max(i => Math.Abs(Trail(i / 500.0) - Trail(0)));
        var corners = TipCornerState.Of(source);
        var top = heights.MaxBy(h => h.Ordinate)!;
        double crest = (top.Ordinate - heights[0].Ordinate) * 1000, tip = (heights[^1].Ordinate - heights[0].Ordinate) * 1000;
        string line = string.Create(CultureInfo.InvariantCulture, $" area {size.AreaSquareMeters * 1e4:0.0} cm2, span {size.OverallSpanMeters * 1000:0.0} mm, root {size.RootChordMeters * 1000:0.0} mm, tip chord {size.TipChordBeforeRoundingMeters * 1000:0.0} mm, corners {corners?.LeadingRadiusMeters * 1000:0.0}/{corners?.TrailingRadiusMeters * 1000:0.0} mm, trailing edge {off:0.000} mm off its line to 90 %, crest {crest:0.0} mm at {100000 * top.SpanMeters / half:0} %, tip {tip:0.0} mm, half span {half:0.0} mm");
        Console.WriteLine("INFO words measured: " + line);
        Require(Outside(text, size).Length == 0, "a stated size is missed: " + string.Join(", ", Outside(text, size)) + "; " + line);
        // The tapered tip ends in two corners that are seen, and the trailing edge is straight to a hundredth of a millimetre up to the last tenth.
        if (ellipse) Require(off < 0.01 && corners is { LeadingRadiusMeters: > 0.005, TrailingRadiusMeters: > 0.002 } && Math.Abs(size.TipChordBeforeRoundingMeters / size.RootChordMeters - 0.11) < 0.001, line);
        // Percent of the half span at the leading edge: the height curve itself, read by its samples.
        Require(Math.Abs(crest / half - (gull ? 0.05 : 0)) < 0.0005 && Math.Abs(tip / half + (gull ? 0.08 : 0.0805)) < 0.001, line);
    }

    private static void Picture(Control of, string name)
    {
        if (Environment.GetEnvironmentVariable("CFDW_WORDS_DIR") is not { Length: > 0 } folder || TopLevel.GetTopLevel(of) is not { } window) return;
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)(window.Bounds.Width * 2), (int)(window.Bounds.Height * 2)), new Avalonia.Vector(192, 192));
        // The card of the section slice lies over the drawing in a window of this size.
        if (of.FindControl<Border>("SectionSliceCard") is { } slice) { slice.IsVisible = false; window.UpdateLayout(); }
        bitmap.Render(window);
        bitmap.Save(Path.Combine(folder, name + ".png"));
    }

    /// <summary>The catalog of outlines prints no stored name for the arch of the recipes (Ruling 434 D2).</summary>
    private static void CatalogNames()
    {
        var said = typeof(CfdWorkbench.Desktop.CatalogDialog).GetMethod("OutlineDetails", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Require(said is not null, "the details of an outline have no text of their own");
        foreach (var preset in WingfoilOutlineCatalog.All)
        {
            string text = (string)said!.Invoke(null, [preset])!;
            Require(!text.Contains("gull", StringComparison.OrdinalIgnoreCase) && (preset.Arch != ArchFamily.Gull || text.Contains("drooped tips", StringComparison.Ordinal)), $"{preset.Id}: {text}");
        }
    }

    private static void TooLow(string text) =>
        InStudio(text, (studio, receipt) =>
        {
            var offered = studio.ActiveWingGoalSeek!.Candidates.Where(c => c.Feasible).ToArray();
            Require(offered.Length > 0, "no wing is offered: " + receipt);
            Require(receipt.Contains("Your 8 kn is not met: it needs a lift coefficient of ", StringComparison.Ordinal) && receipt.Contains("The lift method trims this wing from ", StringComparison.Ordinal), receipt);
            // Two speeds stand there, and one sentence says why.
            Require(offered.All(w => w.LowestSpeed is not { } low || !(w.LowestSteadySpeedKn < low.SpeedKn) || StudioWorkspaceView.WingLines(w, null).Any(l => l.StartsWith("Between ", StringComparison.Ordinal))), "two speeds without a reason: " + receipt);
            Require(!receipt.Contains("meets", StringComparison.OrdinalIgnoreCase) && !receipt.Contains("run /wing promote", StringComparison.Ordinal), "nothing says that the wing meets the brief: " + receipt);
            var refused = Wait(studio.ExecuteCommandAsync("/wing promote " + offered[0].CandidateSlug));
            Require(refused.RefusalCode == "WING-SPEED-NOT-MET" && refused.ReceiptLine.Contains("8 kn", StringComparison.Ordinal), "a promotion names the speed: " + refused.ReceiptLine);
            // One button alone promotes it, and it names the speed (Ruling 426 D1).
            var pane = studio.GetLogicalDescendants().OfType<WingCandidatePane>().Single();
            Wait(pane.PreviewReady);
            WaitIdle();
            Require(pane.Promote.IsEnabled && Equals(pane.Promote.Content, "Promote, although 8 kn is not met"), "the button: " + pane.Promote.Content);
            Require(!pane.NextActions.ActionButtons[0].IsEnabled, "a second button promotes it without the speed");
            var applied = new TaskCompletionSource<StudioCommandOutcome>();
            studio.OnCommandExecuted = outcome => applied.TrySetResult(outcome);
            pane.Promote.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var promoted = Wait(applied.Task);
            WaitIdle();
            Require(promoted.MutatedGeometry && promoted.ReceiptLine.Contains("8 kn is not met", StringComparison.Ordinal), "the promotion: " + promoted.ReceiptLine);
            var typed = Wait(studio.ExecuteCommandAsync("/wing promote " + offered[0].CandidateSlug));
            Require(typed.RefusalCode == "WING-SPEED-NOT-MET", $"the button opened the typed command too: {typed.RefusalCode} {typed.ReceiptLine}");
        });

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
