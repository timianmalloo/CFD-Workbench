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
        Require(costs.All(c => c.Likely > 0 && c.Highest > c.Likely), "A figure is missing.");
        // Fable, highest: 8 calls sent twice, 128,000 tokens at 40 dollars a million each, before any input.
        Require(costs[0].Highest > 16 * 128_000 * 40m / 1_000_000m, $"The highest figure is no bound: {costs[0].Highest}");
        var lines = CouncilDesignReview.CostLines(consent);
        Require(lines[0].StartsWith("Likely cost: $", StringComparison.Ordinal) && lines[0].Contains("for 17 calls. Basis: ") && lines[0].Contains(CouncilModelTable.ReadOn) &&
            lines[0].Contains("The length of claude-fable-5-2 is assumed."), "The first line is not the likely figure with its basis: " + lines[0]);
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
        Require(cost is { Likely: null, Highest: null } && CouncilModelTable.Text(cost) == "price not known", "An unknown price has a figure.");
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
        Require(fx.Council.GetSkippableProviders().SequenceEqual([A]), "Two seats: the mend can be dropped, no model is lost by it.");
        Equal(true, fx.Council.TrySkipSeat(A));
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
        Equal(true, fx.Council.TrySkipSeat(A));
        var result = run.GetAwaiter().GetResult();
        Equal("SourceComplete", result.Outcome.ToString());
        Require(CouncilDesignReview.StatusText(result.Report)!.Contains("OpenAI-compatible closed the review in place of Anthropic (skipped by user)"),
            CouncilDesignReview.StatusText(result.Report)!);
    }

    private static CouncilRunResult StoppedRun(decimal stop, Func<Request, string> draft, out Fixture fx, AssistantSettings? settings = null)
    {
        fx = new Fixture(settings ?? FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(SourceReply(req, consent.Packet.PacketBlake3, "A view.", draft(req)));
        return fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = stop }).GetAwaiter().GetResult();
    }

    private static void MeasuresTheFirstRun()
    {
        // The usage that the providers reported on 2026-12-31. Google and xAI give the thinking beside the answer.
        decimal? Cost(AssistantProviderKind kind, string model, params (int In, int? Out, int? Thoughts)[] calls) =>
            calls.Sum(c => CouncilModelTable.Measured(kind, model, c.In, c.Out, c.Thoughts));
        Equal(3.45m, Math.Round(Cost(A, "claude-fable-5-2", (7307, 16384, null), (19510, 16384, null), (31453, 16384, null), (45840, 16384, null))!.Value, 2));
        Equal(0.76m, Math.Round(Cost(O, "gpt-6.3-astra", (5384, 4509, 313), (13448, 4780, 117), (12692, 3281, 152))!.Value, 2, MidpointRounding.ToPositiveInfinity));
        Equal(0.61m, Math.Round(Cost(G, "gemini-4-carbon", (7084, null, 8192), (15967, null, 8192), (24489, 2177, 2635))!.Value, 2));
        Equal(1.23m, Math.Round(Cost(X, "grok-4.7", (6719, 4115, 75644), (14858, 3818, 78096), (14699, 4202, 26316))!.Value, 2));
        Equal(null, CouncilModelTable.Measured(A, "claude-fable-9", 7307, 16384, null), "An unknown price has no cost, not zero.");
        Equal(null, CouncilModelTable.Measured(A, "claude-fable-5-2", null, null, null), "A reply without usage has no cost, not zero.");
    }

    private static void StopBeforeTheNextStage()
    {
        // The four opening answers cost 0.0076 dollars by the usage of the replies. All four are out when the limit is reached.
        var run = StoppedRun(0.005m, _ => "", out var fx);
        Equal(4, fx.Handler.Seen.Count, "A new call started after the limit, or a running one was cut.");
        Equal("SourcePartial", run.Outcome.ToString());
        Equal("WING-COUNCIL-MONEY-STOP", run.StopCode);
        var stored = WingCouncilReport.Read(run.Report.ToJsonBytes());
        Equal(4, stored.Facts.Count(f => f.Kind == "model-answer"));
        string text = CouncilDesignReview.StatusText(stored)!;
        Require(text.Contains("Stopped at your limit of $0.01.") && text.Contains("What they gave is kept."), text);
        Require(CouncilModelTable.MeasuredText(stored.Facts) == "Measured cost: $0.01 at list prices.", CouncilModelTable.MeasuredText(stored.Facts)!);
        // Off by default: the same replies without a stop run to the end.
        LiveRun(_ => ("A view.", ""), out var free);
        Equal(13, free.Handler.Seen.Count);
    }

    private static void ClosingBeforeMends()
    {
        string draft = DraftFile("mako-784-draft.foil");
        // One dollar is far above what these small replies cost and below what a mend and the closing answer are likely to need.
        var run = StoppedRun(1m, r => r is { Provider: X, Stage: "open" } ? draft : "", out var fx);
        Equal(0, fx.Handler.Seen.Count(IsMend), "A mend took money that the closing answer needs.");
        Equal("SourceComplete", run.Outcome.ToString());
        Require(CouncilDesignReview.Events(run.Report).Any(e => e.Contains("grok-4.7") && e.Contains("the closing answer goes first")), "The result does not say why there was no mend.");
        // Room for both: the mend goes out.
        StoppedRun(50m, r => r is { Provider: X, Stage: "open" } ? IsMend(r) ? CouncilSourceReply.Example : draft : "", out var rich);
        Equal(1, rich.Handler.Seen.Count(IsMend));
    }

    private static void StopHoldsBackARepeat()
    {
        using var firstDone = new ManualResetEventSlim();
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = async (req, ct) =>
        {
            if (req.Provider == A) return SourceReply(req, consent.Packet.PacketBlake3, "A view.", "");
            await Task.Run(() => firstDone.Wait(TimeSpan.FromSeconds(20), ct), ct);
            return req.Provider == G ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") }
                : SourceReply(req, consent.Packet.PacketBlake3, "A view.", "");
        };
        var result = fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 0.002m }, new SimpleProgress<CouncilProgressUpdate>(u =>
        {
            if (u.Seats.Any(s => s.ProviderKind == A && s.State == "done")) firstDone.Set();
        })).GetAwaiter().GetResult();
        Equal(1, fx.Handler.Seen.Count(r => r.Provider == G), "A failed request was sent again after the limit.");
        Require(CouncilDesignReview.Events(result.Report).Any(e => e.Contains("gemini-4-carbon") && e.Contains("was not repeated")), "The result does not name it.");
        Equal(3, result.Report.Facts.Count(f => f.Kind == "model-answer"));
    }

    private static void StopInARecipeCouncil()
    {
        var fx = new Fixture();
        var consent = fx.PreviewAsync().GetAwaiter().GetResult().Consent;
        var run = fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 0.001m }).GetAwaiter().GetResult();
        Require(fx.Handler.Seen.All(r => r.Stage == "open") && fx.Handler.Seen.Count == 3, "A recipe council went on after the limit.");
        Require(CouncilDesignReview.Events(run.Report).Any(e => e.StartsWith("Stopped at your limit of $", StringComparison.Ordinal)), "The result does not say that it stopped.");
        Equal("WING-COUNCIL-USAGE", CodeOf(() => fx.Council.RunDetailedAsync(fx.PreviewAsync().GetAwaiter().GetResult().Consent with
            { Accepted = true, StopAtDollars = 0 }).GetAwaiter().GetResult()));
    }

    private static void StopWords()
    {
        var consent = NativeConsent(new Fixture(FourSettings(anthropicModel: "claude-fable-9"), [A, O, G, X])) with { StopAtDollars = 25 };
        string stop = CouncilDesignReview.CostLines(consent)[2];
        Require(Regex.IsMatch(stop, @"^Stops at \$25\.00: .* run over by about \$[0-9.]+, at most \$[0-9.,]+\. ") &&
            stop.Contains("cannot count claude-fable-9: the price is not known", StringComparison.Ordinal), stop);
        Require(CouncilDesignReview.CostLines(consent with { Seats = [consent.Seats[0]] })[2].Contains("cannot work", StringComparison.Ordinal), "A stop that can count nothing is promised.");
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
