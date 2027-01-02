using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// The stated limits of a brief on every way to a wing (FR-356, FR-358): with two keys in both forms of the council, and with
/// none. The way with one key is walked in StudioDesktopTests, beside its loopback provider. No provider is called.
/// </summary>
internal static partial class StudioSolveTests
{
    private static void RunStatedLimits()
    {
        DesktopChecks.Check("StudioWing_CouncilPickOutsideAStatedLimit_IsNamedAndNotApplied", CheckPickOutsideALimit);
        DesktopChecks.Check("StudioWing_CouncilDrafts_AreMeasuredDrawnAndAppliedByThePerson", CheckDraftsAgainstTheBrief);
        DesktopChecks.Check("StudioWing_NoKey_AWingOutsideAStatedLimit_IsNamedAndNotApplied", CheckLocalWingOutsideALimit);
    }

    private static void Equal<T>(T expected, T actual, string what = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected {expected}, got {actual}");
    }

    private const string DownwindWords = "downwind, 96 kg rider, 9.5 to 19.5 kn, area 1060 cm2, span under 1100 mm";

    private static void CheckPickOutsideALimit() => With((controller, studio, pump, _) =>
    {
        var seats = new ScriptedSeats { Script = title => title.Contains("One", StringComparison.Ordinal) ? new(39, 25) : new(41, 25) };
        int before = controller.CurrentRevisionOrdinal;
        string surface = controller.ActiveSession.Snapshot().SurfaceHash!;
        var outcome = RunCouncilLoop(studio, controller, seats, DownwindWords + ", root chord under 60 mm");
        var card = Shown<CouncilConvergenceCard>(studio);
        Require(card.Projection.Pick is not null, "the council named a pick: " + outcome.ReceiptLine);
        Require(controller.CurrentRevisionOrdinal == before && controller.ActiveSession.Snapshot().SurfaceHash == surface && !outcome.MutatedGeometry,
            "a pick outside a stated limit was applied on its own: " + outcome.ReceiptLine);

        var pick = studio.ActiveWingGoalSeek!.Candidates.Single(c => c.ParetoRank == 1);
        double root = WingEstimates.From(Convert.FromBase64String(string.Concat(pick.FoilDslBase64Chunks)), "check", 0).RootChordMeters * 1000;
        string named = FormattableString.Invariant($"Outside your constraints: root chord {root:0.##} mm, you asked for under 60 mm.");
        string shown = CardText(card);
        Require(shown.Contains(named, StringComparison.Ordinal), $"the card names the limit and the built value ({named}): {shown}");
        Require(!shown.Contains("No size of this outline", StringComparison.Ordinal), "nobody tried every size of a wing of the council");
        Require(card.PromotePickButton is null && !shown.Contains("Next: /wing promote", StringComparison.Ordinal), "the card offers no button for it: " + shown);
        Require(outcome.ReceiptLine.Contains(named, StringComparison.Ordinal) && outcome.ReceiptLine.Contains("Nothing is applied for you", StringComparison.Ordinal), "the receipt says why: " + outcome.ReceiptLine);

        var pane = Shown<WingCandidatePane>(studio);
        var list = pane.GetLogicalDescendants().OfType<ListBox>().Single(l => l.Name == "WingCandidates");
        list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => ReferenceEquals(i.Tag, pick));
        Wait(pane.PreviewReady);
        Require(!pane.Promote.IsEnabled && CardText(pane).Contains(named, StringComparison.Ordinal), "nor does the table: " + CardText(pane));
        var typed = Wait(studio.ExecuteCommandAsync("/wing promote " + pick.CandidateSlug));
        Require(!typed.Succeeded && typed.RefusalCode == "WING-OUTSIDE-CONSTRAINT" && typed.ReceiptLine.Contains(named, StringComparison.Ordinal), "nor the command: " + typed.ReceiptLine);
        Equal(before, controller.CurrentRevisionOrdinal);
    });

    private static void CheckDraftsAgainstTheBrief() => With((controller, studio, pump, _) =>
    {
        const string words = "surf, 90 kg rider, 10, 15 and 20 kn, area 800 cm2, span under 900 mm";
        Require(Wait(studio.ExecuteCommandAsync("/wing brief " + words)).Succeeded, "the brief: " + studio.StreamText);
        var brief = studio.ActiveWingBrief!;
        var setup = new WingDraftSetup(brief, WingRequestReader.Read(words));
        var judge = new WingSourceEvaluator();
        var tried = new List<string>();
        string? good = null;
        foreach (var wing in new OfflineWingStrategist().Strategize(brief, candidateCount: 4).Candidates)
        {
            string text = Encoding.UTF8.GetString(WingReportModels.DecodeChunks(wing.FoilDslBase64Chunks));
            var judged = judge.Evaluate(setup, text, 4, default);
            tried.Add(wing.CandidateSlug + ": " + string.Join(", ", judged.Reasons));
            if (judged.Reasons.Count == 0) { good = text; break; }
        }
        Require(good is not null, "Setup: a wing that holds this brief:\n" + string.Join("\n", tried));
        var wide = WingBriefCompiler.Compile(new WingBriefRequest("surf", null, 90, 8, [10, 15, 20], MaxSpanM: 1.1, TargetAreaM2: 0.11));
        string outside = Encoding.UTF8.GetString(WingReportModels.DecodeChunks(new OfflineWingStrategist().Strategize(wide, candidateCount: 2).Candidates[0].FoilDslBase64Chunks));
        string broken = good!.Replace("span ", "spam ", StringComparison.Ordinal);

        var now = DateTimeOffset.UtcNow;
        CouncilSeatSnapshot[] seats =
        [
            new("seat-1", "Anthropic", "https://api.anthropic.com", "claude-fable-5-2", "r1", now, true, 50, 1),
            new("seat-2", "GoogleGemini", "https://generativelanguage.googleapis.com", "gemini-4-carbon", "r2", now, false, 50, 0)
        ];
        CouncilFact Fact(string id, string kind, string stage, object data) => new(id, kind, stage, JsonSerializer.SerializeToElement(data));
        CouncilFact Reply(string stage, int seat, string draft) => Fact($"{stage}-{seat}", "model-answer", stage,
            new { seat = seats[seat].SeatId, answer = "I predict less drag.", foilDsl = draft, sourceBlake3 = draft.Length == 0 ? null : Identity.Blake3(Encoding.UTF8.GetBytes(draft)), withheld = false });
        var report = new WingCouncilReport("run", "consent", "b3packet", brief.BriefBlake3, 42, new Dictionary<string, string> { ["template.open"] = "council-source-open/2" }, seats, [],
        [
            Reply("open", 0, good), Reply("open", 1, outside), Reply("collaborate", 0, broken), Reply("collaborate", 1, ""),
            Reply("disconfirm", 0, ""), Reply("disconfirm", 1, ""), Reply("converge", 0, ""), Fact("end", "terminal", "converge", new { outcome = "SourceComplete", stage = "converge" })
        ]);
        TwoReadySeats(controller);
        studio.MultiModelRigorCouncil = new StoredReview(report);
        int before = controller.CurrentRevisionOrdinal;
        string surface = controller.ActiveSession.Snapshot().SurfaceHash!;
        StudioCommandOutcome? ended = null;
        studio.OnCommandExecuted += o => { if (o.CommandKind == "wing-council") ended = o; };
        Wait(studio.ExecuteCommandAsync("/wing council --seed 42"));
        StudioDesktopTests.WaitIdle(controller, studio);
        Wait(studio.ApproveCouncilConsentAsync());
        StudioDesktopTests.WaitIdle(controller, studio);
        Equal(before, controller.CurrentRevisionOrdinal);

        var pane = Shown<WingCandidatePane>(studio);
        var list = pane.GetLogicalDescendants().OfType<ListBox>().Single(l => l.Name == "WingCandidates");
        Require(list.Items.Count == 3, $"each of the three drafts stands in the table, found {list.Items.Count}: {ended?.ReceiptLine}");
        string slugs = string.Join(",", studio.ActiveWingGoalSeek!.Candidates.Select(c => c.CandidateSlug));
        Equal("anthropic-open,googlegemini-open,anthropic-collaborate", slugs, "what holds the brief first, then what misses a limit, then what cannot be built");
        string Select(int row)
        {
            list.SelectedIndex = row;
            Wait(pane.PreviewReady);
            return CardText(pane);
        }
        string first = Select(0);
        Require(first.Contains("Holds: span ", StringComparison.Ordinal) && first.Contains("you asked for under 900 mm", StringComparison.Ordinal) && !first.Contains("Outside your constraints", StringComparison.Ordinal), "what the first draft meets: " + first);
        var drawn = studio.FindControl<StudioFlowViewportControl>("FlowViewport")!;
        Equal(FoilSource.Parse(Encoding.UTF8.GetBytes(good)).SourceHash, drawn.CandidateSurface?.SourceHash, "the draft that is selected is drawn");
        Require(pane.Promote.IsEnabled, "a draft that holds the brief can be applied: " + first);

        string second = Select(1);
        Require(second.Contains("Outside your constraints: span ", StringComparison.Ordinal) && second.Contains("you asked for under 900 mm", StringComparison.Ordinal) && !pane.Promote.IsEnabled, "what the second draft misses: " + second);
        Equal(FoilSource.Parse(Encoding.UTF8.GetBytes(outside)).SourceHash, drawn.CandidateSurface?.SourceHash, "it is drawn too");
        Require(second.Contains(StudioCopy.DraftDragOverFewer, StringComparison.Ordinal) && !first.Contains(StudioCopy.DraftDragOverFewer, StringComparison.Ordinal), "a mean over fewer speeds says so: " + second);
        string third = Select(2);
        Require(third.Contains("cannot be built: line ", StringComparison.Ordinal) && !pane.Promote.IsEnabled, "why the third is no wing: " + third);
        Equal(false, FoilSource.Parse(Encoding.UTF8.GetBytes(outside)).SourceHash == drawn.CandidateSurface?.SourceHash, "nothing stands in for a draft that cannot be drawn");
        Equal(surface, controller.ActiveSession.Snapshot().SurfaceHash, "looking changes no wing");
        Require(!CardText(Shown<CouncilConvergenceCard>(studio)).Contains("Performance unassessed", StringComparison.Ordinal), "the card does not deny the table beside it");
        Require(ended!.ReceiptLine.Contains("1 of 3 drafts holds your brief", StringComparison.Ordinal), "the receipt: " + ended.ReceiptLine);

        Console.WriteLine("INFO drafts: " + string.Join(" || ", ended.ReceiptLine, first, second, third).ReplaceLineEndings(" / "));

        var broke = Wait(studio.ExecuteCommandAsync("/wing promote anthropic-collaborate"));
        Require(!broke.Succeeded && broke.RefusalCode == CouncilDrafts.NotBuiltCode && broke.ReceiptLine.Contains("cannot be built: line ", StringComparison.Ordinal), "the command for the broken draft: " + broke.ReceiptLine);
        var refused = Wait(studio.ExecuteCommandAsync("/wing promote googlegemini-open"));
        Require(!refused.Succeeded && refused.RefusalCode == "WING-OUTSIDE-CONSTRAINT", "the command for the draft outside the limit: " + refused.ReceiptLine);
        var applied = Wait(studio.ExecuteCommandAsync("/wing promote anthropic-open"));
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(applied.Succeeded && controller.CurrentRevisionOrdinal == before + 1, "the person applies the first: " + applied.ReceiptLine);
        Equal(FoilSource.Parse(Encoding.UTF8.GetBytes(good)).SurfaceHash, controller.ActiveSession.Snapshot().SurfaceHash);
        controller.Undo();
        Equal(surface, controller.ActiveSession.Snapshot().SurfaceHash, "one step back");
    });

    private static void CheckLocalWingOutsideALimit() => With((controller, studio, pump, _) =>
    {
        int before = controller.CurrentRevisionOrdinal;
        Require(Wait(studio.ExecuteCommandAsync("/wing brief " + DownwindWords + ", root chord under 60 mm")).Succeeded, studio.StreamText);
        var outcome = Wait(studio.ExecuteCommandAsync("/wing run --structured-only"));
        StudioDesktopTests.WaitIdle(controller, studio);
        var wing = studio.ActiveWingGoalSeek!.Candidates.First(c => c.Feasible);
        Require(wing.Misses == 2 && studio.StreamText.Contains("Outside your constraints: root chord ", StringComparison.Ordinal), "the miss is named: " + studio.StreamText);
        Equal(before, controller.CurrentRevisionOrdinal, outcome.ReceiptLine);
        Equal("WING-OUTSIDE-CONSTRAINT", Wait(studio.ExecuteCommandAsync("/wing promote " + wing.CandidateSlug)).RefusalCode);
    });

    /// <summary>A finished review as the engine seals it. Nothing is asked of a provider.</summary>
    private sealed class StoredReview(WingCouncilReport report) : IMultiModelRigorCouncil
    {
        public Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats, AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct) =>
            Task.FromResult(new CouncilBatchConsent("consent", new CouncilContextPacket(JsonSerializer.Serialize(new { userPrompt = brief.RawUserPrompt }), "b3packet", brief.BriefBlake3, seed), seats, coordinator,
                new Dictionary<string, string> { ["open"] = "council-source-open/2" }, mode));

        public Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted, IProgress<CouncilProgressUpdate>? progress = null, CancellationToken ct = default) => Task.FromResult(report);
    }
}
