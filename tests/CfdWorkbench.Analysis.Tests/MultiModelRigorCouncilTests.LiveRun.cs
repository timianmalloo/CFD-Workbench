using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>What the first live run of 2026-12-31 showed: replies cut by our own limit, drafts lost to one missing percent sign,
/// a silent coordinator, and no way to see or drop a slow model. The drafts are the recorded ones, without the models' prose.</summary>
internal static partial class MultiModelRigorCouncilTests
{
    private static void LiveRunChecks()
    {
        Check("CouncilLive_Allowance_FollowsEachModelsOwnPage", AllowanceOnTheWire);
        Check("CouncilLive_CutReply_IsAskedOnceMoreWithMoreRoom", CutReplyGetsMoreRoom);
        Check("CouncilLive_CutAtTheModelsMaximum_IsNotPaidTwiceAndIsNamed", CutAtMaximum);
        Check("CouncilLive_Example_HasThreeSectionsAndIsCertified", ExampleHasThreeSections);
        Check("CouncilLive_MakoMended_IsCertifiedWithThreeSections", MakoMended);
        Check("CouncilLive_Mend_GoesToItsModelBeforeTheNextStage", MendReachesTheNextStage);
        Check("CouncilLive_Mend_SecondFaultGetsASecondMend", SecondMend);
        Check("CouncilLive_Mend_AfterTwoTheDraftFailsWithItsFaultNamed", TwoMendsThenFailed);
        Check("CouncilLive_Mend_DoesNotHoldUpTheOthers", MendRunsBesideTheOthers);
        Check("CouncilLive_Mend_ThatCannotBeSentDoesNotCostTheSeat", FailedMendKeepsTheSeat);
        Check("CouncilLive_Closing_PassesToTheNextSeatThatAnswered", ClosingPassesOn);
        Check("CouncilLive_NoTimeLimit_IsPromisedOrSet", NoTimeLimit);
        Check("CouncilLive_Bounds_CoverMendsAndSuccessionAndCostIsStated", BoundsAndCost);
        Check("CouncilLive_Cost_AnUnknownPriceIsNeverZero", UnknownPrice);
        Check("CouncilLive_Stage_FactsArriveBeforeTheNextStageSpends", StageFactsFirst);
        Check("CouncilLive_Progress_NamesStateAndWaitPerModel", ProgressPerModel);
        Check("CouncilLive_Skip_OfAMendKeepsTheSeatAndTheDraft", SkipMend);
        Check("CouncilLive_Skip_OfTheCloserPassesTheRoleOn", SkipCloser);
        Check("CouncilLive_Money_MeasuresTheFirstLiveRun", MeasuresTheFirstRun);
        Check("CouncilLive_Money_StopHoldsBackTheNextStageAndKeepsTheAnswers", StopBeforeTheNextStage);
        Check("CouncilLive_Money_ClosingAnswerGoesBeforeMends", ClosingBeforeMends);
        Check("CouncilLive_Money_ReachedLimitStopsARepeat", StopHoldsBackARepeat);
        Check("CouncilLive_Money_StopHoldsInARecipeCouncil", StopInARecipeCouncil);
        Check("CouncilLive_Money_WordsNameOverrunAndUncountedModels", StopWords);
        Check("CouncilLens_ADropInMidStreamCostsOneRepeatThenTheSeat", DropInMidStream);
        Check("CouncilLens_AFailedAuditWriteKeepsThePaidAnswers", FailedAuditWrite);
        Check("CouncilLens_AnErrorEventAfter200IsRepeated", ErrorEventIsRepeated);
        Check("CouncilLens_ARepeatMayBeBilledTwice_IsSaid", RepeatIsNamed);
        Check("CouncilLens_EachAttemptRecordsItsCourse", AttemptRecordsItsCourse);
        Check("CouncilLens_AMendNamesWhatElseItChanged", MendNamesOtherChanges);
        Check("CouncilLens_TheLikelyCostIsARange", LikelyCostIsARange);
        Check("CouncilLens_TheThreeFailedDraftsReplay", FailedDraftsReplay);
    }

    private static string DraftFile(string name) => File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(),
        "tests/CfdWorkbench.Analysis.Tests/Fixtures/council", name)).ReplaceLineEndings("\n");

    private static AssistantSettings FourSettings(int tokens = 8_192, string anthropicModel = "claude-fable-5-2")
    {
        AssistantProviderKind[] kinds = [A, O, G, X];
        string[] models = [anthropicModel, ModelIds[1], ModelIds[2], "grok-4.7"];
        return new(AssistantSettings.FormatId, AssistantSettings.CurrentVersion,
            kinds.Select((k, i) => new ProviderProfile(k, true, Origin, models[i], PerRequestMaxTokens: tokens, TimeoutSeconds: 90)).ToArray(),
            A, kinds, A, kinds.Select((k, i) => Receipt(k, models[i])).ToArray());
    }

    /// <summary>A native review in which <paramref name="reply"/> gives the answer and the draft; null means a reply that was cut.</summary>
    private static CouncilRunResult LiveRun(Func<Request, (string Answer, string Draft)?> reply, out Fixture fx,
        AssistantSettings? settings = null, IProgress<CouncilProgressUpdate>? progress = null, Action? onRequest = null, params AssistantProviderKind[] seats)
    {
        fx = new Fixture(settings ?? FourSettings(), seats.Length == 0 ? [A, O, G, X] : seats);
        var consent = fx.Council.PreviewAsync(Brief with { RawUserPrompt = "A three phase section, please." }, fx.Seats, A, 72,
            CouncilMode.NativeSource, default).GetAwaiter().GetResult();
        fx.Handler.Respond = (req, _) =>
        {
            onRequest?.Invoke();
            return Task.FromResult(reply(req) is { } r
                ? SourceReply(req, consent.Packet.PacketBlake3, r.Answer, r.Draft) : Cut(req.Provider));
        };
        return fx.Council.RunDetailedAsync(consent with { Accepted = true }, progress).GetAwaiter().GetResult();
    }

    private static HttpResponseMessage Cut(AssistantProviderKind provider)
    {
        object body = provider switch
        {
            A => new { id = "m", type = "message", stop_reason = "max_tokens", content = Array.Empty<object>(), usage = new { input_tokens = 100, output_tokens = 16_384 } },
            G => new { candidates = new[] { new { finishReason = "MAX_TOKENS" } }, usageMetadata = new { promptTokenCount = 100, thoughtsTokenCount = 8_192 } },
            _ => new { choices = new[] { new { message = new { content = "" }, finish_reason = "length" } }, usage = new { prompt_tokens = 100, completion_tokens = 8_192 } }
        };
        return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
    }

    private static bool IsMend(Request r) => r.Text.Contains("council-source-mend/", StringComparison.Ordinal);

    private static void AllowanceOnTheWire()
    {
        LiveRun(_ => ("A view.", ""), out var fx);
        int? Sent(AssistantProviderKind kind) => fx.Handler.Seen.Where(r => r.Provider == kind).Select(r => r.Limit).Distinct().Single();
        // The stored settings hold 8,192. The figures are those of the providers' own pages, read on 2026-12-31.
        Equal(128_000, Sent(A));
        Equal(128_000, Sent(O));
        Equal(65_536, Sent(G));
        Equal(null, Sent(X), "The xAI page states no maximum and its interface lets the field be left out.");
    }

    private static void CutReplyGetsMoreRoom()
    {
        // A model that the table does not know: its page was not read, so the first allowance is a guess that can be too small.
        int asked = 0;
        var run = LiveRun(r => r.Provider == A && r.Stage == "open" && ++asked == 1 ? null : ("A view.", ""), out var fx,
            FourSettings(anthropicModel: "claude-fable-9"));
        var limits = fx.Handler.Seen.Where(r => r.Provider == A && r.Stage == "open").Select(r => r.Limit).ToArray();
        Equal(2, limits.Length, "One more request, no more.");
        Require(limits[1] > limits[0], $"The second request had no more room: {limits[0]}, {limits[1]}");
        Equal("SourceComplete", run.Outcome.ToString());
    }

    private static void CutAtMaximum()
    {
        var run = LiveRun(r => r.Provider == A && r.Stage == "open" ? null : ("A view.", ""), out var fx);
        Equal(1, fx.Handler.Seen.Count(r => r.Provider == A && r.Stage == "open"), "There is no more room to give, so a second try would only cost.");
        Require(CouncilDesignReview.Events(run.Report).Any(line => line.Contains("claude-fable-5-2") && line.Contains("open") &&
            line.Contains("cut off") && line.Contains("128,000")), "The result does not say what happened: " + string.Join(" | ", CouncilDesignReview.Events(run.Report)));
    }

    private static void ExampleHasThreeSections()
    {
        Equal(3, FoilSource.Parse(Encoding.UTF8.GetBytes(CouncilSourceReply.Example)).Definition!.Assignments.Length);
        Equal("Certified", CouncilSourceAssessment.Assess(CouncilSourceReply.Example, default).Status);
        foreach (string stage in new[] { "open", "collaborate" })
        {
            string text = MultiModelRigorCouncil.SourceInstructions(stage, "PACKET", "CHALLENGE");
            Require(text.Contains(CouncilSourceReply.Example, StringComparison.Ordinal) && text.Contains("at 55 %", StringComparison.Ordinal),
                "The instruction does not show how a middle section is placed.");
        }
    }

    private static void MakoMended()
    {
        string mended = DraftFile("mako-784-mended.foil");
        Equal(DraftFile("mako-784-draft.foil").Replace("at 0.55 profile", "at 55 % profile"), mended, "One token was mended, nothing else.");
        Equal("Certified", CouncilSourceAssessment.Assess(mended, default).Status);
        Equal(3, FoilSource.Parse(Encoding.UTF8.GetBytes(mended)).Definition!.Assignments.Length);
    }

    private static void MendReachesTheNextStage()
    {
        string draft = DraftFile("mako-784-draft.foil"), mended = DraftFile("mako-784-mended.foil");
        var run = LiveRun(r => r is { Provider: A, Stage: "open" } ? ("The long answer.", IsMend(r) ? mended : draft) : ("A view.", ""), out var fx);
        var seen = fx.Handler.Seen.ToArray();
        var mend = seen.Single(IsMend);
        Equal(A, mend.Provider);
        Equal("open", mend.Stage);
        foreach (string needed in new[] { "\"Line\":86", "Mako PR109 Drive", "at 55 %", "degree 5", "root" })
            Require(mend.Text.Contains(needed, StringComparison.Ordinal), $"The mend does not carry {needed}");
        Require(Array.IndexOf(seen, mend) < Array.FindIndex(seen, r => r.Stage == "collaborate"), "The next stage did not wait for the mend.");
        var peer = seen.First(r => r is { Provider: G, Stage: "collaborate" });
        Require(peer.Text.Contains("at 55 % profile", StringComparison.Ordinal) && !peer.Text.Contains("at 0.55 profile", StringComparison.Ordinal) &&
            peer.Text.Contains("\"Certified\":true", StringComparison.Ordinal), "The other models did not get the mended draft.");
        Require(seen.Length == 4 * 3 + 1 + 1, $"{seen.Length} requests");
        var stored = WingCouncilReport.Read(run.Report.ToJsonBytes());
        var fact = stored.Facts.Single(f => f.Kind == "draft-mend").Data;
        Equal(draft, fact.GetProperty("replacedFoilDsl").GetString());
        Equal(86, fact.GetProperty("line").GetInt32());
        var kept = CouncilDesignReview.Read(stored).Single(a => a.FoilDsl.Length > 0);
        Equal(mended, kept.FoilDsl);
        Equal("The long answer.", kept.Answer);
        Equal(true, kept.Geometry!.Certified);
        Equal("SourceComplete", run.Outcome.ToString());
    }

    private static void SecondMend()
    {
        // The first fault hid a second one in two of the three drafts of the live run.
        string first = DraftFile("evoshear-draft.foil");
        string second = first.Replace("at 0.45 profile", "at 45 % profile");
        Equal("DSL-CURVE", CouncilSourceAssessment.Assess(second, default).Status);
        int mends = 0;
        var run = LiveRun(r => r is { Provider: X, Stage: "open" }
            ? ("A view.", !IsMend(r) ? first : ++mends == 1 ? second : CouncilSourceReply.Example) : ("A view.", ""), out var fx);
        var asked = fx.Handler.Seen.Where(IsMend).ToArray();
        Equal(2, asked.Length);
        Require(asked[0].Text.Contains("DSL-SYNTAX") && asked[1].Text.Contains("DSL-CURVE") && asked[1].Text.Contains("at 45 % profile"),
            "The second mend does not carry the second fault and the newer draft.");
        Equal(true, CouncilDesignReview.Read(run.Report).Single(a => a.FoilDsl.Length > 0).Geometry!.Certified);
    }

    private static void TwoMendsThenFailed()
    {
        string draft = DraftFile("shearpr735-draft.foil");
        var run = LiveRun(r => ("A view.", r is { Provider: X, Stage: "collaborate" } ? draft : ""), out var fx);
        Equal(2, fx.Handler.Seen.Count(IsMend), "Two mends for one draft in one stage, then it stands as failed.");
        var kept = CouncilDesignReview.Read(WingCouncilReport.Read(run.Report.ToJsonBytes())).Single(a => a.FoilDsl.Length > 0);
        Equal(false, kept.Geometry!.Certified);
        Require(kept.AssessmentText.Contains("line 29") && kept.AssessmentText.Contains("at 42 %"), "The fault is not named: " + kept.AssessmentText);
        Require(fx.Handler.Seen.Where(r => r.Stage == "disconfirm" && r.Provider != X).All(r => r.Text.Contains("\"Line\":29")),
            "The other models do not get the place of the fault.");
        // A token is text of the model. It may not stand in a block that only Workbench writes.
        Require(fx.Handler.Seen.Where(r => r.Stage == "disconfirm").SelectMany(r => r.Text.Split("kind=\"workbench-check\"").Skip(1))
            .All(block => !block.Split("<<<END_CFDW_QUOTED_DATA>>>")[0].Contains("DriveMid")), "Model text stands in a Workbench block.");
    }

    private static void MendRunsBesideTheOthers()
    {
        using var slow = new ManualResetEventSlim();
        string draft = DraftFile("mako-784-draft.foil"), mended = DraftFile("mako-784-mended.foil");
        bool mendedFirst = false;
        LiveRun(r =>
        {
            if (r is { Provider: G, Stage: "open" }) mendedFirst = slow.Wait(TimeSpan.FromSeconds(20));
            if (IsMend(r)) slow.Set();
            return ("A view.", r is { Provider: A, Stage: "open" } ? IsMend(r) ? mended : draft : "");
        }, out _);
        Require(mendedFirst, "The mend waited for the slowest model of the stage.");
    }

    private static void FailedMendKeepsTheSeat()
    {
        string draft = DraftFile("mako-784-draft.foil");
        var fx = new Fixture(FourSettings(), [A, O]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(IsMend(req)
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") }
            : SourceReply(req, consent.Packet.PacketBlake3, "A view.", req is { Provider: A, Stage: "open" } ? draft : ""));
        var result = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
        Equal("SourceComplete", result.Outcome.ToString(), "A mend is optional: its failure may not end a council of two.");
        Equal(4, fx.Handler.Seen.Count(IsMend), "Two mends, each sent twice.");
        Equal(draft, CouncilDesignReview.Read(result.Report).Single(a => a.FoilDsl.Length > 0).FoilDsl);
        Equal(2, result.Report.Facts.Count(f => f.Kind == "draft-mend" && !f.Data.GetProperty("received").GetBoolean()));
    }

    private static void ClosingPassesOn()
    {
        // In the live run the coordinator was cut off in all four stages, and three paid answers gave no closing word.
        var run = LiveRun(r => r.Provider == A ? null : ("A view.", ""), out var fx);
        Require(fx.Handler.Seen.Where(r => r.Stage == "converge").Select(r => r.Provider).SequenceEqual([A, O]), "The role did not pass on.");
        var succession = run.Report.Facts.Single(f => f.Kind == "coordinator-succession").Data;
        Equal("seat-1", succession.GetProperty("from").GetString());
        Equal("seat-2", succession.GetProperty("to").GetString());
        Require(run.Report.Facts.Any(f => f.Kind == "model-answer" && f.Stage == "converge"), "Nobody closed the review.");
        string text = CouncilDesignReview.StatusText(WingCouncilReport.Read(run.Report.ToJsonBytes()))!;
        Require(text.Contains("OpenAI-compatible closed the review in place of Anthropic"), "The result does not name who closed: " + text);
    }

    private static CouncilBatchConsent NativeConsent(Fixture fx) => fx.Council.PreviewAsync(Brief with { RawUserPrompt = "Round the tip." },
        fx.Seats, A, 72, CouncilMode.NativeSource, default).GetAwaiter().GetResult();

    private static void BoundsAndCost()
    {
        var consent = NativeConsent(new Fixture(FourSettings(), [A, O, G, X]));
        Equal(32, consent.MaxLogicalCalls, "8n: 3n + 1 for the stages, 4n mends, n - 1 more closers");
        Equal(64, consent.MaxPhysicalRequests);
        Equal(17, consent.LikelyCalls);
        var costs = CouncilModelTable.Estimate(consent, Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText));
        Equal(4, costs.Count);
        Require(costs.All(c => c.LikelyLow > 0 && c.LikelyHigh > c.LikelyLow && c.Highest > c.LikelyHigh), "A figure is missing.");
        // Fable, highest: 8 calls sent twice, 128,000 tokens at 40 dollars a million each, before any input.
        Require(costs[0].Highest > 16 * 128_000 * 40m / 1_000_000m, $"The highest figure is no bound: {costs[0].Highest}");
        var lines = CouncilDesignReview.CostLines(consent);
        Require(lines[0].StartsWith("Likely cost: $", StringComparison.Ordinal) && lines[0].Contains("for 17 calls. Basis: ") && lines[0].Contains(CouncilModelTable.ReadOn), "The first line is not the likely figure with its basis: " + lines[0]);
        Require(lines[1].StartsWith("At most $", StringComparison.Ordinal) && lines[1].Contains("for 32 calls (64 requests)"), lines[1]);
        Equal("No money stop is set.", lines[2]);
        // The long-prompt price holds for the whole request.
        var gpt = CouncilModelTable.Find("gpt-6.3-astra")!;
        Equal(271_999 * 8m / 1_000_000m, gpt.Price(271_999, 0));
        Equal(272_000 * 16m / 1_000_000m + 0.06m, gpt.Price(272_000, 1_000));
    }

    private static void UnknownPrice()
    {
        var consent = NativeConsent(new Fixture(FourSettings(anthropicModel: "claude-fable-9"), [A, O, G, X]));
        var cost = CouncilModelTable.Estimate(consent, 10_000)[0];
        Require(cost is { LikelyLow: null, LikelyHigh: null, Highest: null } && CouncilModelTable.Text(cost) == "price not known", "An unknown price has a figure.");
        Require(CouncilModelTable.CostLines(consent, 10_000)[0].Contains("Price not known for claude-fable-9; its cost comes on top.", StringComparison.Ordinal), "The sum hides the unknown price.");
        string alone = string.Join(' ', CouncilModelTable.CostLines(consent with { Seats = [consent.Seats[0]] }, 10_000));
        Require(alone.StartsWith("Likely cost: price not known (claude-fable-9)", StringComparison.Ordinal) && !alone.Contains('$'), alone);
    }

    private static void StageFactsFirst()
    {
        var ended = new List<(string Stage, int Sent, int Answers)>();
        int sent = 0;
        LiveRun(_ => ("A view.", ""), out _, progress: new SimpleProgress<CouncilProgressUpdate>(u =>
        {
            if (u.StageFacts is { } facts) ended.Add((u.Stage, sent, facts.Count(f => f.Kind == "model-answer")));
        }), onRequest: () => Interlocked.Increment(ref sent));
        Equal("open 4 4, collaborate 8 8, disconfirm 12 12, converge 13 13", string.Join(", ", ended.Select(e => $"{e.Stage} {e.Sent} {e.Answers}")));
    }

    private static void ProgressPerModel()
    {
        var updates = new List<CouncilProgressUpdate>();
        LiveRun(_ => ("A view.", ""), out _, progress: new SimpleProgress<CouncilProgressUpdate>(u => { lock (updates) updates.Add(u); }));
        var working = updates.SelectMany(u => u.Seats).Where(s => s.WaitedSeconds != null).ToArray();
        Require(working.Select(s => s.ModelId).Distinct().Count() == 4 && working.All(s => s.WaitedSeconds >= 0) &&
            working.Any(s => s.State == "connecting"), "The progress does not name each model with its state and wait.");
        Require(updates.SelectMany(u => u.Seats).Where(s => s.State == "done").All(s => s.WaitedSeconds == null), "A finished model still counts its wait.");
    }

    private static void SkipMend()
    {
        using var parked = new ManualResetEventSlim();
        string draft = DraftFile("mako-784-draft.foil");
        var fx = new Fixture(FourSettings(), [A, O]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = async (req, ct) =>
        {
            if (IsMend(req)) { parked.Set(); await Task.Delay(Timeout.Infinite, ct); }
            return SourceReply(req, consent.Packet.PacketBlake3, "A view.", req is { Provider: A, Stage: "open" } ? draft : "");
        };
        var run = fx.Council.RunDetailedAsync(consent with { Accepted = true });
        Require(parked.Wait(TimeSpan.FromSeconds(20)), "No mend was sent.");
        Require(Waiting(fx, consent).SequenceEqual([A]), "Two seats: the mend can be dropped, no model is lost by it.");
        Equal(true, Drop(fx, consent, A));
        var result = run.GetAwaiter().GetResult();
        Equal(1, fx.Handler.Seen.Count(IsMend), "A skipped mend is not asked again.");
        Equal("SourceComplete", result.Outcome.ToString());
        Equal(draft, CouncilDesignReview.Read(result.Report).Single(a => a.FoilDsl.Length > 0).FoilDsl);
        Require(CouncilDesignReview.Events(result.Report).Any(e => e.Contains("claude-fable-5-2") && e.Contains("stopped by you")), "The result does not name the skip.");
    }

    private static void SkipCloser()
    {
        using var parked = new ManualResetEventSlim();
        var fx = new Fixture(FourSettings(), [A, O]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = async (req, ct) =>
        {
            if (req is { Provider: A, Stage: "converge" }) { parked.Set(); await Task.Delay(Timeout.Infinite, ct); }
            return SourceReply(req, consent.Packet.PacketBlake3, "A view.", "");
        };
        var run = fx.Council.RunDetailedAsync(consent with { Accepted = true });
        Require(parked.Wait(TimeSpan.FromSeconds(20)), "The closing request was not sent.");
        Equal(true, Drop(fx, consent, A));
        var result = run.GetAwaiter().GetResult();
        Equal("SourceComplete", result.Outcome.ToString());
        Require(CouncilDesignReview.StatusText(result.Report)!.Contains("OpenAI-compatible closed the review in place of Anthropic (skipped by user)"),
            CouncilDesignReview.StatusText(result.Report)!);
    }

    /// <summary>A native review of four under an amount. <paramref name="output"/> is what each reply writes, in tokens.</summary>
    private static CouncilRunResult StoppedRun(decimal stop, Func<Request, string> draft, out Fixture fx, Func<Request, int>? output = null)
    {
        fx = new Fixture(FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(Used(req, consent.Packet.PacketBlake3, 100, output?.Invoke(req) ?? 50, draft(req)));
        return fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = stop }).GetAwaiter().GetResult();
    }

    private static void MeasuresTheFirstRun()
    {
        // The usage that the providers reported on 2026-12-31, in rows without a reservation. Google and xAI give the thinking beside the answer.
        decimal? Cost(AssistantProviderKind kind, string model, params (int In, int? Out, int? Thoughts)[] calls) =>
            calls.Sum(c => CouncilLedger.BeforeReservations(kind, model, c.In, c.Out, c.Thoughts));
        Equal(3.45m, Math.Round(Cost(A, "claude-fable-5-2", (7307, 16384, null), (19510, 16384, null), (31453, 16384, null), (45840, 16384, null))!.Value, 2));
        Equal(0.76m, Math.Round(Cost(O, "gpt-6.3-astra", (5384, 4509, 313), (13448, 4780, 117), (12692, 3281, 152))!.Value, 2, MidpointRounding.ToPositiveInfinity));
        Equal(0.61m, Math.Round(Cost(G, "gemini-4-carbon", (7084, null, 8192), (15967, null, 8192), (24489, 2177, 2635))!.Value, 2));
        Equal(1.23m, Math.Round(Cost(X, "grok-4.7", (6719, 4115, 75644), (14858, 3818, 78096), (14699, 4202, 26316))!.Value, 2));
        Equal(null, CouncilLedger.BeforeReservations(A, "claude-fable-9", 7307, 16384, null), "An unknown price has no cost, not zero.");
        Equal(null, CouncilLedger.BeforeReservations(A, "claude-fable-5-2", null, null, null), "A reply without usage has no cost, not zero.");
    }

    private static void StopBeforeTheNextStage()
    {
        // Fable's opening is as long as it can be and costs 5.12 dollars. What is left of 20 cannot carry a second round, which can cost 15. They can carry
        // the closing answer, so the council closes with what it has and nothing passes the amount.
        var run = StoppedRun(20, _ => "", out var fx, r => r is { Provider: A, Stage: "open" } ? 128_000 : 50);
        Equal("open, open, open, open, converge", string.Join(", ", fx.Handler.Seen.Select(r => r.Stage)));
        Equal("SourcePartial", run.Outcome.ToString());
        Equal("WING-COUNCIL-MONEY-STOP", run.StopCode);
        var stored = WingCouncilReport.Read(run.Report.ToJsonBytes());
        Equal(5, stored.Facts.Count(f => f.Kind == "model-answer"));
        string text = CouncilDesignReview.StatusText(stored)!;
        Require(text.Contains("Stopped at your limit of $20.00") && text.Contains("could not carry another round") && text.Contains("What they gave is kept."), text);
        // Off by default: the same replies without an amount run to the end.
        LiveRun(_ => ("A view.", ""), out var free);
        Equal(13, free.Handler.Seen.Count);
    }

    private static void ClosingBeforeMends()
    {
        string draft = DraftFile("mako-784-draft.foil");
        // The two long openings cost 10.24 dollars. What is left of 18 is enough for the mend, or for the closing answer, but not for both.
        var run = StoppedRun(18, r => r is { Provider: X, Stage: "open" } ? draft : "", out var fx, r => r is { Provider: A or O, Stage: "open" } ? 128_000 : 50);
        Equal(0, fx.Handler.Seen.Count(IsMend), "A mend took money that the closing answer needs.");
        Equal(1, run.Report.Facts.Count(f => f is { Kind: "model-answer", Stage: "converge" }));
        Require(CouncilDesignReview.Events(run.Report).Any(e => e.Contains("grok-4.7") && e.Contains("the closing answer goes first")), "The result does not say why there was no mend.");
        // Room for both: the mend goes out.
        StoppedRun(50, r => r is { Provider: X, Stage: "open" } ? IsMend(r) ? CouncilSourceReply.Example : draft : "", out var rich);
        Equal(1, rich.Handler.Seen.Count(IsMend));
    }

    private static void StopHoldsBackARepeat()
    {
        // The failed request may have cost all that was set aside for it. After it, the price of one round carries no second one beside the others.
        using var paused = new ManualResetEventSlim();
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        decimal stop = CouncilModelTable.FirstRound(consent, Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText))!.Value;
        fx.OnDelay = () => { paused.Set(); return Task.Delay(1_000); };
        fx.Handler.Respond = async (req, ct) =>
        {
            if (req.Provider == A) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") };
            await Task.Run(() => paused.Wait(TimeSpan.FromSeconds(20), ct), ct);
            return Used(req, consent.Packet.PacketBlake3, 100, req.Provider is O or X ? 128_000 : 50);
        };
        var result = fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = stop }).GetAwaiter().GetResult();
        Equal(1, fx.Handler.Seen.Count(r => r.Provider == A), "A failed request was sent again without the money for it.");
        Require(CouncilDesignReview.Events(result.Report).Any(e => e.Contains("claude-fable-5-2") && e.Contains("was not repeated")), "The result does not name it.");
        Equal(3, result.Report.Facts.Count(f => f is { Kind: "model-answer", Stage: "open" }));
        string measured = CouncilModelTable.MeasuredText(result.Report.Facts)!;
        Require(measured.Contains("1 without a final cost. Their cost is not known, so the reserved amount is counted: up to $5."), measured);
    }

    private static void StopInARecipeCouncil()
    {
        var fx = new Fixture();
        var consent = fx.PreviewAsync().GetAwaiter().GetResult().Consent;
        // The amount just carries the first round, and two replies of it are as long as they can be.
        decimal stop = CouncilModelTable.FirstRound(consent, Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText))!.Value;
        var plain = fx.Handler.Respond;
        fx.Handler.Respond = async (req, ct) =>
        {
            var reply = await plain(req, ct);
            if (req.Provider == G) return reply;
            string body = (await reply.Content.ReadAsStringAsync(ct)).Replace("put_tokens\":50", $"put_tokens\":{req.Limit}", StringComparison.Ordinal).Replace("completion_tokens\":50", $"completion_tokens\":{req.Limit}", StringComparison.Ordinal);
            return new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        };
        var run = fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = stop }).GetAwaiter().GetResult();
        Require(fx.Handler.Seen.All(r => r.Stage == "open") && fx.Handler.Seen.Count == 3, "A recipe council went on without the money for a round.");
        Require(CouncilDesignReview.Events(run.Report).Any(e => e.StartsWith("Stopped at your limit of $", StringComparison.Ordinal)), "The result does not say that it stopped.");
        Equal("WING-COUNCIL-USAGE", CodeOf(() => fx.Council.RunDetailedAsync(fx.PreviewAsync().GetAwaiter().GetResult().Consent with
            { Accepted = true, StopAtDollars = 0 }).GetAwaiter().GetResult()));
    }

    private static void StopWords()
    {
        var consent = NativeConsent(new Fixture(FourSettings(), [A, O, G, X]));
        string stop = CouncilDesignReview.CostLines(consent with { StopAtDollars = 25 })[2];
        Require(stop.StartsWith("Never more than $25.00", StringComparison.Ordinal) && stop.Contains("set aside") && stop.Contains("counts in full"), stop);
        string low = CouncilDesignReview.CostLines(consent with { StopAtDollars = 5 })[2];
        Require(Regex.IsMatch(low, @"^\$5\.00 cannot carry the first round, which can cost up to \$1[0-9]\.[0-9]{2}\. Set at least \$1[0-9]\.00"), low);
        // An unknown price cannot be counted, so a stop cannot be promised with it: it is refused before anything is sent.
        var unknown = new Fixture(FourSettings(anthropicModel: "claude-fable-9"), [A, O, G, X]);
        var unpriced = NativeConsent(unknown) with { StopAtDollars = 25 };
        Require(CouncilDesignReview.CostLines(unpriced)[2].Contains("Price not known: claude-fable-9", StringComparison.Ordinal), CouncilDesignReview.CostLines(unpriced)[2]);
        Equal("WING-COUNCIL-STOP-UNPRICED", CodeOf(() => unknown.Council.RunDetailedAsync(unpriced with { Accepted = true }).GetAwaiter().GetResult()));
        Equal(0, unknown.Handler.Seen.Count);
        // The date of the prices is always there, and an old one is said.
        Equal("list prices read on 2026-12-31", CouncilModelTable.PriceDate(new(2027, 1, 30)));
        Require(CouncilModelTable.PriceDate(new(2027, 2, 15)).Contains("46 days ago: check them"), CouncilModelTable.PriceDate(new(2027, 2, 15)));
    }

    /// <summary>One Anthropic reply as a stream of server-sent events.</summary>
    /// <param name="input">The input count of the closing event, which the interface allows to leave out.</param>
    private static string Events(string text, int output = 700, int thinking = 500, int? input = 1_000) => string.Concat(new object[]
    {
        new { type = "message_start", message = new { usage = new { input_tokens = 1_000, output_tokens = 1 } } },
        new { type = "content_block_start", content_block = new { type = "thinking" } },
        new { type = "content_block_delta", delta = new { type = "text_delta", text } },
        new { type = "message_delta", delta = new { stop_reason = "end_turn" }, usage = new { input_tokens = input, output_tokens = output, output_tokens_details = new { thinking_tokens = thinking } } },
        new { type = "message_stop" }
    }.Select(e => "data: " + JsonSerializer.Serialize(e) + "\n\n"));

    private static HttpResponseMessage Stream(string events) =>
        new(HttpStatusCode.OK) { Content = new StringContent(events, Encoding.UTF8, "text/event-stream") };

    /// <summary>A connection that gives its first bytes and then breaks, as HttpClient reports it.</summary>
    private sealed class BrokenContent : HttpContent
    {
        private readonly byte[] first;
        public BrokenContent(string text, string mediaType = "text/event-stream")
        {
            first = Encoding.UTF8.GetBytes(text);
            Headers.ContentType = new(mediaType);
        }
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new Breaking(first));
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new IOException("reset");
        protected override bool TryComputeLength(out long length) { length = -1; return false; }

        private sealed class Breaking(byte[] first) : MemoryStream(first)
        {
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
                Position < Length ? new(Read(buffer.Span)) : throw new HttpIOException(HttpRequestError.ResponseEnded, "The response ended prematurely.");
        }
    }

    private static string Envelope(Request req, string packet, string foil = "") => JsonSerializer.Serialize(new
        { stage = req.Stage, packetBlake3 = packet, challenge = Line(req.Text, "challenge = "), answer = "A view.", foilDsl = foil });

    /// <summary>A review of four in which Anthropic answers as <paramref name="answer"/> says: its first argument is the request, the second the try.</summary>
    private static CouncilRunResult StreamedRun(Func<Request, string, int, HttpResponseMessage> answer, out Fixture fx, params AssistantProviderKind[] seats)
    {
        fx = new Fixture(FourSettings(), seats.Length == 0 ? [A, O, G, X] : seats);
        var consent = NativeConsent(fx);
        int tries = 0;
        fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == A
            ? answer(req, consent.Packet.PacketBlake3, Interlocked.Increment(ref tries)) : SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
        return fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
    }

    private static JsonElement[] AttemptsOf(CouncilRunResult run, string seat, string stage) =>
        [.. run.Report.Facts.Where(f => f.Kind == "attempt" && f.Stage == stage && f.Data.GetProperty("seat").GetString() == seat).Select(f => f.Data)];

    private static void DropInMidStream()
    {
        string part = Events("{\"stage\":\"op")[..260];
        // Twice: the seat is lost, the others go on, and what they gave is sealed.
        var lost = StreamedRun((_, _, _) => new(HttpStatusCode.OK) { Content = new BrokenContent(part) }, out var fx);
        Equal(2, fx.Handler.Seen.Count(r => r.Provider == A), "One repeat, then the seat is lost.");
        Equal("SourcePartial", lost.Outcome.ToString());
        Equal(3 * 3 + 1, WingCouncilReport.Read(lost.Report.ToJsonBytes()).Facts.Count(f => f.Kind == "model-answer"));
        // Once: the repeat answers and nothing is missing.
        var mended = StreamedRun((r, p, n) => n == 1 ? new(HttpStatusCode.OK) { Content = new BrokenContent(part) } : Stream(Events(Envelope(r, p))), out _);
        Equal("SourceComplete", mended.Outcome.ToString());
    }

    private static void FailedAuditWrite()
    {
        // The audit row is written after the reply is paid for. A full disk there may cost that seat, never the run.
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
        fx.Store.FailAppend = e => e.ProviderKind == A;
        var run = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
        Equal(3 * 3 + 1, run.Report.Facts.Count(f => f.Kind == "model-answer"));
        Equal("SourcePartial", run.Outcome.ToString());
    }

    private static void ErrorEventIsRepeated()
    {
        const string overloaded = "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}\n\n";
        var run = StreamedRun((r, p, n) => Stream(n == 1 ? overloaded : Events(Envelope(r, p))), out var fx);
        Equal(2, fx.Handler.Seen.Count(r => r is { Provider: A, Stage: "open" }), "An overloaded provider that says so after HTTP 200 is asked again.");
        Equal("SourceComplete", run.Outcome.ToString());
        // A fault of the request itself is not.
        const string invalid = "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"message\":\"No\"}}\n\n";
        StreamedRun((r, p, n) => Stream(n == 1 ? invalid : Events(Envelope(r, p))), out var once);
        Equal(1, once.Handler.Seen.Count(r => r is { Provider: A, Stage: "open" }));
    }

    private static void RepeatIsNamed()
    {
        var run = StreamedRun((r, p, n) => n == 1 ? new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") } : Stream(Events(Envelope(r, p))), out var fx);
        var tries = AttemptsOf(run, "seat-1", "open");
        Equal(2, tries.Length);
        Require(tries[0].TryGetProperty("billing", out var said) && said.GetString()!.Contains("billed twice"), "The fact of the attempt does not say it.");
        Require(!tries[1].TryGetProperty("billing", out _), "The good reply is not in doubt.");
        var consent = NativeConsent(fx);
        Require(string.Join(' ', CouncilDesignReview.Disclosures(consent)).Contains("may be billed twice"), "The consent does not say it.");
        Require(CouncilDesignReview.CostLines(consent with { StopAtDollars = 25 })[2].Contains("without a final cost counts in full"), "The stop does not say how it counts a silent request.");
    }

    private static void AttemptRecordsItsCourse()
    {
        var run = StreamedRun((r, p, _) => Stream(Events(Envelope(r, p))), out _);
        var first = AttemptsOf(run, "seat-1", "open").Single();
        Equal("end_turn", first.GetProperty("stopReason").GetString());
        Equal(500, first.GetProperty("usageThoughtsTokens").GetInt32());
        // OpenAI says "incomplete" for a limit and for a filter; only its details name the cause.
        const string cut = "data: {\"type\":\"response.incomplete\",\"response\":{\"status\":\"incomplete\",\"incomplete_details\":{\"reason\":\"max_output_tokens\"}}}\n\n";
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == O ? Stream(cut) : SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
        var limited = AttemptsOf(fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult(), "seat-2", "open").Single();
        Equal("incomplete: max_output_tokens", limited.GetProperty("stopReason").GetString());
        Equal(700, first.GetProperty("usageOutputTokens").GetInt32());
        // Anthropic counts the thinking inside the output: 1,000 in at 8 dollars and 700 out at 40 dollars a million.
        Equal(0.036, first.GetProperty("costDollars").GetDouble());
        Equal(false, first.TryGetProperty("costIsAtMost", out _));
        // Without the input count in the closing event the highest input is counted, and the record says so.
        var bound = AttemptsOf(StreamedRun((r, p, _) => Stream(Events(Envelope(r, p), input: null)), out _), "seat-1", "open").Single();
        Require(bound.GetProperty("costDollars").GetDouble() > 0.036 && bound.GetProperty("costIsAtMost").GetBoolean(), "A cost with a bound in it is not marked as one: " + bound);
        Require(first.GetProperty("firstEventSeconds").GetDouble() >= 0 && first.GetProperty("firstTextSeconds").GetDouble() >= first.GetProperty("firstEventSeconds").GetDouble(),
            "The course of the reply is not recorded.");
    }

    private static void MendNamesOtherChanges()
    {
        string draft = DraftFile("mako-784-draft.foil"), mended = DraftFile("mako-784-mended.foil");
        string moved = mended.Replace("(0.82,102)", "(0.82,97)");
        Require(moved != mended, "Setup: nothing moved.");
        CouncilRunResult Run(string answer, out Fixture fx) =>
            LiveRun(r => ("The outline is my first one.", r is { Provider: A, Stage: "open" } ? IsMend(r) ? answer : draft : ""), out fx);

        var run = Run(moved, out var fx);
        string text = CouncilDesignReview.Read(run.Report).Single(a => a.FoilDsl.Length > 0).AssessmentText;
        Require(text.Contains("written for the first draft") && text.Contains("trailing") && text.Contains("102") && text.Contains("97"), "The person is not told: " + text);
        string check = fx.Handler.Seen.First(r => r is { Provider: G, Stage: "collaborate" }).Text.Split("kind=\"workbench-check\"")[1].Split("<<<END_CFDW_QUOTED_DATA>>>")[0];
        Require(check.Contains("trailing") && check.Contains("102") && check.Contains("97") && !check.Contains("Mako"), "The peers are not told, or the block holds text of the model: " + check);
        string peer = fx.Handler.Seen.First(r => r is { Provider: G, Stage: "collaborate" }).Text;
        Require(peer.IndexOf("before the mend", StringComparison.Ordinal) is var mark and > 0 && mark < peer.IndexOf("The outline is my first one.", StringComparison.Ordinal),
            "The first commentary stands beside a changed source unmarked.");

        // Only the fault was mended.
        text = CouncilDesignReview.Read(Run(mended, out _).Report).Single(a => a.FoilDsl.Length > 0).AssessmentText;
        Require(text.Contains("written for the first draft") && text.Contains("Nothing else changed"), text);
    }

    private static void LikelyCostIsARange()
    {
        var consent = NativeConsent(new Fixture(FourSettings(), [A, O, G, X]));
        string line = CouncilDesignReview.CostLines(consent)[0];
        Require(Regex.IsMatch(line, @"^Likely cost: \$[0-9.]+ to \$[0-9.]+ for 17 calls\. Basis: "), line);
        Require(line.Contains("claude-fable-5-2") && line.Contains("16,384") && line.Contains("60,000"), "The assumption is not named: " + line);
    }

    /// <summary>The three failed drafts of the first live run, offline: each fault is named, and a mend by the three rules alone certifies each.</summary>
    private static void FailedDraftsReplay()
    {
        foreach (var (name, line, token, percent) in new[] { ("mako-784", 86, "\"Mako PR109 Drive\"", 55), ("evoshear", 29, "\"EvoMid\"", 45), ("shearpr735", 29, "\"DriveMid\"", 42) })
        {
            var failed = CouncilSourceAssessment.Assess(DraftFile(name + "-draft.foil"), default);
            Equal(("DSL-SYNTAX", (int?)line, token), (failed.Status, failed.Fault!.Line, failed.Fault.Token), name);
            Equal($"A station needs % or a length: write `at {percent} %`.", failed.Fault.Words);
            var good = CouncilSourceAssessment.Assess(DraftFile(name + "-mended.foil"), default);
            Equal("Certified", good.Status, $"{name}: {good.Fault?.Text}");
        }
    }

    private static void NoTimeLimit()
    {
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        Require(fx.Seats.All(s => s.TimeoutSeconds == AssistantSettings.NoTimeoutSeconds), "A consent holds a time limit that a council does not set.");
        var consent = fx.Council.PreviewAsync(Brief with { RawUserPrompt = "Round the tip." }, fx.Seats, A, 72, CouncilMode.NativeSource, default)
            .GetAwaiter().GetResult();
        string text = string.Join("\n", CouncilDesignReview.Disclosures(consent));
        Require(text.Contains("No time limit") && text.Contains("skip"), "The preview does not say that nothing is timed: " + text);
    }
}
