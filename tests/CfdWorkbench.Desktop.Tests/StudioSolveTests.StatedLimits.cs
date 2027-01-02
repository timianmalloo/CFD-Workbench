using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;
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
        DesktopChecks.Check("StudioWing_OneKey_LimitsOfAnAnswer_AreSaidBeforeTheWingIsApplied", CheckAnswersAreLimits);
        DesktopChecks.Check("StudioWing_Seed_OutsideAStatedLimit_WaitsForThePerson", CheckSeedOutsideALimit);
        DesktopChecks.Check("StudioWing_DraftCheck_ShowsItsPlaceAndStopsInTheMiddle", CheckStopInTheMiddle);
        DesktopChecks.Check("StudioWing_DraftCheck_AFailureLosesNoReply", CheckFailureLosesNothing);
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

        var report = Review(brief, ("open", 0, good), ("open", 1, outside), ("collaborate", 0, broken), ("collaborate", 1, ""), ("disconfirm", 0, ""), ("disconfirm", 1, ""), ("converge", 0, ""));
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

    /// <summary>Limits that stand in the requirements only: the answer to a question, by its button and by its number.</summary>
    private static void CheckAnswersAreLimits()
    {
        foreach (bool byButton in (bool[])[true, false])
            With((controller, studio, pump, _) =>
            {
                const string words = "create a new wing for surf, 100 kg rider, 12 to 18 kn, area 600 cm2, takeoff at 8 kn";
                Wait(studio.ExecuteCommandAsync(words));
                StudioDesktopTests.WaitIdle(controller, studio);
                Wait(studio.ExecuteCommandAsync("/grill"));
                StudioDesktopTests.WaitIdle(controller, studio);
                var options = studio.FindControl<StackPanel>("Stage1OptionsPanel")!;
                int at = options.Children.OfType<Button>().ToList().FindIndex(b => $"{b.Content}".Contains("Prioritize earliest takeoff", StringComparison.Ordinal));
                Require(at >= 0, "Setup: the question on the lift at takeoff is open: " + CardText(options) + studio.StreamText);
                if (byButton) options.Children.OfType<Button>().ElementAt(at).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else Wait(studio.ExecuteCommandAsync($"{at + 1}"));
                StudioDesktopTests.WaitIdle(controller, studio);
                Require(studio.ActiveFoilReq!.FindConstraint("target_area") is { Quantity.Value: 930 }, "Setup: the answer stands in the requirements");

                // 840 mm and 700 cm2: an aspect ratio of 10.08. The answer asks for about 930 cm2 and about 9.1.
                var delta = CandidateIntentValidator.Validate(
                    """{"kind":"candidate-intent-delta","spanMeters":0.84,"areaSquareMeters":0.07,"taper":0.4,"rootThicknessRatio":0.118,"anhedralDeg":0.0,"washoutDeg":-1.0,"sweepQuarterChordDeg":2.0,"rootProfileId":"cfdw-surf-118","tipProfileId":"cfdw-surf-105","provenance":[{"fieldName":"spanMeters","tag":"Stated","valueDisplay":"840 mm","reason":"Brief"}]}""").Delta!;
                var asked = NotebookRecords.CreateRequirementVersion(studio.ActiveFoilReq!.ToFoilReq1Document(), "v1.0");
                var wing = NotebookRecords.CreateCandidateRecord(1, asked.ReqVersionId, delta, FoilSource.Parse(NotebookRecords.MaterializeCandidateDsl(delta)).SurfaceHash!, nameof(GeometryStatus.Certified), null, []);
                controller.ActiveSession.RecordNotebookSession(NotebookRecords.FinalizeSession(new NotebookSessionRecord(Guid.NewGuid().ToString("D"), "Answers", DateTimeOffset.UtcNow, [asked], [], [wing], [], "")));

                int before = controller.CurrentRevisionOrdinal;
                Wait(studio.LandInitialCandidateAsync(words, wing, System.Diagnostics.Stopwatch.StartNew()));
                Require(controller.CurrentRevisionOrdinal == before, "a wing beside an answered size was applied before a word: " + studio.StreamText);
                var card = studio.GetLogicalDescendants().OfType<Control>().Single(c => c.Name == "WingLimitCard");
                string said = CardText(card);
                Require(said.Contains("area 700 cm², you asked for about 930 cm²", StringComparison.Ordinal) && said.Contains("aspect ratio 10.08, you asked for about 9.1", StringComparison.Ordinal)
                    && !said.Contains("600 cm²", StringComparison.Ordinal), "the card names the sizes of the answer, and not those that it replaced: " + said);
                card.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "WingLimitApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                pump(() => controller.CurrentRevisionOrdinal == before + 1);
                StudioDesktopTests.WaitIdle(controller, studio);
                Require(studio.StreamText.Contains(StudioCopy.ModelWingByChoice, StringComparison.Ordinal), "the receipt says whose choice it was: " + studio.StreamText);
            });
    }

    /// <summary>A recipe is no exception: it is held like the wing of a model. The project gives the same limits to the sidebar and to the optimizer.</summary>
    private static void CheckSeedOutsideALimit() => With((controller, studio, pump, _) =>
    {
        Require(Wait(studio.ExecuteCommandAsync("/wing brief surf, 90 kg rider, 15 kn, root chord under 60 mm")).Succeeded, "the brief: " + studio.StreamText);
        var stated = StatedBrief.Of(controller.ActiveSession);
        Require(stated.Limits is [{ Kind: WingLimitKind.RootChord, Relation: WingLimitRelation.Below, Value: 60 }], "the limits of the project: " + string.Join("; ", stated.Limits));
        int before = controller.CurrentRevisionOrdinal;
        var held = Wait(studio.ExecuteCommandAsync("/seed wingfoil-surf --acknowledge-flagged"));
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(controller.CurrentRevisionOrdinal == before, "a recipe outside a stated limit was applied before a word: " + held.ReceiptLine);
        Require(held is { Succeeded: false, RefusalCode: "WING-OUTSIDE-CONSTRAINT" } && held.ReceiptLine.Contains("you asked for under 60 mm", StringComparison.Ordinal), "the reply names the miss: " + held.ReceiptLine);
        studio.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "WingLimitApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        pump(() => controller.CurrentRevisionOrdinal == before + 1);
        StudioDesktopTests.WaitIdle(controller, studio);
        Require(studio.StreamText.Contains(StudioCopy.ModelWingByChoice + " Outside your constraints: root chord ", StringComparison.Ordinal), "the receipt names it too: " + studio.StreamText);
    });

    private static WingCouncilReport Review(WingDesignBrief brief, params (string Stage, int Seat, string Draft)[] replies)
    {
        var now = DateTimeOffset.UtcNow;
        CouncilSeatSnapshot[] seats =
        [
            new("seat-1", "Anthropic", "https://api.anthropic.com", "claude-fable-5-2", "r1", now, true, 50, 1),
            new("seat-2", "GoogleGemini", "https://generativelanguage.googleapis.com", "gemini-4-carbon", "r2", now, false, 50, 0)
        ];
        CouncilFact Fact(string id, string kind, string stage, object data) => new(id, kind, stage, JsonSerializer.SerializeToElement(data));
        return new WingCouncilReport("run", "consent", "b3packet", brief.BriefBlake3, 42, new Dictionary<string, string> { ["template.open"] = "council-source-open/2" }, seats, [],
        [
            .. replies.Select(r => Fact($"{r.Stage}-{r.Seat}", "model-answer", r.Stage, new { seat = seats[r.Seat].SeatId, answer = "I predict less drag.", foilDsl = r.Draft,
                sourceBlake3 = r.Draft.Length == 0 ? null : Identity.Blake3(Encoding.UTF8.GetBytes(r.Draft)), withheld = false })),
            Fact("end", "terminal", "converge", new { outcome = "SourceComplete", stage = "converge" })
        ]);
    }

    /// <summary>Two drafts of the recipes stand for the replies of a council; <paramref name="before"/> runs at the start of each solve of the check.</summary>
    private static Task<StudioCommandOutcome?> RunStoredReview(WorkbenchController controller, StudioWorkspaceView studio, Action<CancellationToken> before)
    {
        Require(Wait(studio.ExecuteCommandAsync("/wing brief surf, 90 kg rider, 15 kn, area 800 cm2, span under 900 mm")).Succeeded, "the brief: " + studio.StreamText);
        var brief = studio.ActiveWingBrief!;
        string[] drafts = [.. new OfflineWingStrategist().Strategize(brief, candidateCount: 4).Candidates.Where(w => w.GeometryCertified).Take(2).Select(w => Encoding.UTF8.GetString(WingReportModels.DecodeChunks(w.FoilDslBase64Chunks)))];
        TwoReadySeats(controller);
        studio.MultiModelRigorCouncil = new StoredReview(Review(brief, ("open", 0, drafts[0]), ("open", 1, drafts[1]), ("collaborate", 0, ""), ("collaborate", 1, ""), ("disconfirm", 0, ""), ("disconfirm", 1, ""), ("converge", 0, "")));
        studio.DraftEvaluator = new WingSourceEvaluator(new Before(before));
        StudioCommandOutcome? ended = null;
        studio.OnCommandExecuted += o => { if (o.CommandKind == "wing-council") ended = o; };
        Wait(studio.ExecuteCommandAsync("/wing council --seed 42"));
        StudioDesktopTests.WaitIdle(controller, studio);
        return Ended();
        async Task<StudioCommandOutcome?> Ended()
        {
            await studio.ApproveCouncilConsentAsync();
            return ended;
        }
    }

    private static void CheckStopInTheMiddle() => With((controller, studio, pump, _) =>
    {
        using var inside = new ManualResetEventSlim();
        var run = RunStoredReview(controller, studio, token => { inside.Set(); token.WaitHandle.WaitOne(TimeSpan.FromSeconds(20)); token.ThrowIfCancellationRequested(); throw new InvalidOperationException("nobody stopped the check"); });
        pump(() => inside.IsSet);
        string phase = studio.FindControl<TextBlock>("StudioBusyPhaseText")!.Text ?? "";
        var cancel = studio.FindControl<Button>("StudioBusyCancelButton")!;
        Require(cancel.IsVisible && phase.Contains("Draft 1 of 2", StringComparison.Ordinal), "the card says which draft is measured: " + phase);
        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        StudioDesktopTests.WaitIdle(controller, studio);
        var ended = Wait(run);
        var rows = studio.ActiveWingGoalSeek!.Candidates;
        Equal(2, rows.Count, "no draft is lost");
        foreach (var row in rows) Equal("This draft was not measured: you stopped the check.", row.RefusalReason);
        Require(ended is { Succeeded: true }, "the replies are kept: " + ended?.ReceiptLine);
    });

    private static void CheckFailureLosesNothing() => With((controller, studio, pump, _) =>
    {
        bool? keptFirst = null;
        string Turns() => string.Join("\n", controller.ActiveSession.ReadStudioSession()!.Turns.Select(t => StudioRecords.JoinChunks(t.BodyLines)));
        studio.ReviewSurface = (_, _) => throw new InvalidOperationException("no surface");
        var run = RunStoredReview(controller, studio, _ => { keptFirst ??= controller.ActiveSession.ReadStudioSession()!.Turns.Any(t => StudioRecords.JoinChunks(t.BodyLines).Contains("/wing council", StringComparison.Ordinal)); throw new InvalidOperationException("no lattice"); });
        var ended = Wait(run);
        Equal(true, keptFirst, "the reply is in the project before its drafts are measured");
        Require(ended is { Succeeded: true }, "a failure of our own check ends no review: " + ended?.ReceiptLine + Turns());
        var rows = studio.ActiveWingGoalSeek!.Candidates;
        Equal(2, rows.Count, "no draft is lost");
        foreach (var row in rows) Equal("This draft was not measured: no lattice.", row.RefusalReason);
        var list = Shown<WingCandidatePane>(studio).GetLogicalDescendants().OfType<ListBox>().Single(l => l.Name == "WingCandidates");
        list.SelectedIndex = 1;
        pump(() => true);
        Require(Shown<CouncilConvergenceCard>(studio) is not null, "the answers stay on their card");
    });

    /// <summary>The product method; <paramref name="before"/> runs at the start of each solve.</summary>
    private sealed class Before(Action<CancellationToken> before) : IWingMethod
    {
        private readonly IWingMethod inner = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        public RunMethod Method => inner.Method;
        public RunSettings Settings => inner.Settings;
        public double ReconciliationTolerance => inner.ReconciliationTolerance;
        public RunReference Reference(byte[] source) => inner.Reference(source);
        public LatticeSolution Solve(IReadOnlyList<SectionSample> sections, OperatingPoint op, WaterRecord water, CancellationToken cancellation)
        {
            before(cancellation);
            return inner.Solve(sections, op, water, cancellation);
        }
        public IReadOnlyList<StripLoad> Couple(IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            inner.Couple(sections, solution, op, water, cancellation);
    }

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
