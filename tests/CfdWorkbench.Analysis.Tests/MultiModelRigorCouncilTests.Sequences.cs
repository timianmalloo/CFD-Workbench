using System.Net;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>What the reader of record found in CN r7: five rules, each checked as the sequence of events that broke it and not as one value.</summary>
internal static partial class MultiModelRigorCouncilTests
{
    private static void SequenceChecks()
    {
        Check("CouncilSequence_Money_AlmostSpentLetsNeitherOfTwoGoOut", AlmostSpent);
        Check("CouncilSequence_Money_ARepeatIsJudgedAfterItsDelay", RepeatAfterTheDelay);
        Check("CouncilSequence_Money_AReplyWithoutUsageCountsInFull", ReplyWithoutUsage);
        Check("CouncilSequence_Money_TooLittleForTheFirstRoundIsSaidBeforeTheStart", TooLittleForTheStart);
        Check("CouncilSequence_Money_SpentAndReservedNeverPassTheAmount", NeverPassesTheAmount);
        Check("CouncilSequence_Keys_AnEchoedKeyReachesNoRecord", EchoedKey);
        Check("CouncilSequence_Stream_ACleanEndBeforeTheClosingEventIsCut", CleanEndIsCut);
        Check("CouncilSequence_Skip_TheLastButOneCanBeDropped", LastButOneCanBeDropped);
        Check("CouncilSequence_Skip_InARecipeCouncilTooAndTheResultIsOneModels", LastButOneInARecipeCouncil);
        Check("CouncilSequence_Crash_TheAmountIsOnDiskBeforeTheRequestAndCountsAtTheNextStart", CrashBetweenRequestAndReply);
    }

    /// <summary>One reply with the usage that the check wants; null usage is a reply that reports none.</summary>
    private static HttpResponseMessage Used(Request req, string packet, int? input, int? output, string foil = "")
    {
        var body = System.Text.Json.Nodes.JsonNode.Parse(Replay.Wrap(req.Provider, Envelope(req, packet, foil)).Content.ReadAsStringAsync().GetAwaiter().GetResult())!.AsObject();
        body.Remove(req.Provider == G ? "usageMetadata" : "usage");
        if (input is { } i && output is { } o)
            body[req.Provider == G ? "usageMetadata" : "usage"] = req.Provider switch
            {
                A => new System.Text.Json.Nodes.JsonObject { ["input_tokens"] = i, ["output_tokens"] = o },
                G => new System.Text.Json.Nodes.JsonObject { ["promptTokenCount"] = i, ["candidatesTokenCount"] = o },
                _ => new System.Text.Json.Nodes.JsonObject { ["prompt_tokens"] = i, ["completion_tokens"] = o }
            };
        return new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    private static void AlmostSpent()
    {
        // The two opening replies cost 49.90 of 50 dollars. The next request of either model can cost more than the ten cents left.
        var fx = new Fixture(FourSettings(), [A, O]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(Used(req, consent.Packet.PacketBlake3, 0, req.Provider == A ? 1_200_000 : 47_500));
        var run = fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 50 }).GetAwaiter().GetResult();
        Require(fx.Handler.Seen.Select(r => r.Stage).SequenceEqual(["open", "open"]), "A request went out that could pass the amount: " +
            string.Join(", ", fx.Handler.Seen.Select(r => $"{r.Provider} {r.Stage}")));
        Equal(2, run.Report.Facts.Count(f => f.Kind == "model-answer"), "What was paid for is kept.");
    }

    private static void RepeatAfterTheDelay()
    {
        // Anthropic fails and waits. In that pause the other model's reply uses the amount up. Only then is the repeat due.
        using var pause = new ManualResetEventSlim();
        var fx = new Fixture(FourSettings(), [A, O]);
        var consent = NativeConsent(fx);
        fx.OnDelay = () => { pause.Set(); return Task.Delay(1_500); };
        fx.Handler.Respond = async (req, ct) =>
        {
            if (req.Provider == A) return new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") };
            await Task.Run(() => pause.Wait(TimeSpan.FromSeconds(20), ct), ct);
            return Used(req, consent.Packet.PacketBlake3, 0, 1_200_000);
        };
        fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 50 }).GetAwaiter().GetResult();
        Equal(1, fx.Handler.Seen.Count(r => r.Provider == A), "The repeat was allowed before its delay and never judged again.");
    }

    private static void ReplyWithoutUsage()
    {
        // Four replies without usage may have cost what they could cost. That leaves too little for a second round of 25 dollars.
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(Used(req, consent.Packet.PacketBlake3, null, null));
        fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 25 }).GetAwaiter().GetResult();
        Require(!fx.Handler.Seen.Any(r => r.Stage == "collaborate"), "Replies without usage were counted as free.");
    }

    private static void TooLittleForTheStart()
    {
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = (req, _) => Task.FromResult(Used(req, consent.Packet.PacketBlake3, 100, 50));
        string? code = null, reason = null;
        try { fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 0.005m }).GetAwaiter().GetResult(); }
        catch (ContractError e) { (code, reason) = (e.Code, e.Reason); }
        Equal(0, fx.Handler.Seen.Count, "Calls went out for an amount that one of them alone can pass.");
        Equal("WING-COUNCIL-STOP-TOO-LOW", code);
        Require(reason!.Contains('$') && reason.Contains("first round"), "The person is not told which amount would carry it: " + reason);
    }

    /// <summary>The rule itself, watched from outside: at every request, what was reported so far and what every open request can
    /// still cost stay within the amount. The bound of a request is computed here from its own bytes and its own limit.</summary>
    private static void NeverPassesTheAmount()
    {
        foreach (int seed in Enumerable.Range(1, 12))
        {
            var random = new Random(seed);
            decimal limit = 16 + random.Next(0, 30), spent = 0, open = 0, worst = 0;
            var gate = new object();
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            fx.Handler.Respond = async (req, ct) =>
            {
                var row = CouncilModelTable.Rows.Single(r => r.ModelId == (req.Provider switch { A => ModelIds[0], O => ModelIds[1], G => ModelIds[2], _ => "grok-4.7" }));
                decimal highest = row.Price(Encoding.UTF8.GetByteCount(req.Text), req.Limit ?? row.HighestOutputTokens);
                int input, output, fate;
                lock (gate)
                {
                    open += highest;
                    worst = Math.Max(worst, spent + open);
                    (input, output, fate) = (random.Next(1_000, 9_000), random.Next(500, req.Limit ?? 200_000), random.Next(10));
                }
                await Task.Delay(1, ct);
                lock (gate)
                {
                    open -= highest;
                    // A fault or a reply without usage: nobody knows what it cost, so it may have cost all of it.
                    spent += fate < 3 ? highest : row.Price(input, output);
                }
                return fate == 0 ? new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") }
                    : fate < 3 ? Used(req, consent.Packet.PacketBlake3, null, null)
                    : Used(req, consent.Packet.PacketBlake3, input, output, req.Stage == "open" && random.Next(2) == 0 ? "unfinished" : "");
            };
            fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = limit }).GetAwaiter().GetResult();
            Require(worst <= limit, $"seed {seed}: {worst:0.00} dollars were spent or out against {limit}");
            Require(fx.Handler.Seen.Count >= 4, $"seed {seed}: Setup: nothing was sent.");
        }
    }

    private static void EchoedKey()
    {
        const string key = "sk-ant-council-test-key-0001";
        // The provider echoes the credential where nobody expects free text: the stop reason, and the code of a refusal.
        var run = StreamedRun((r, p, n) => n == 1
            ? Stream(Events(Envelope(r, p)).Replace("end_turn", key, StringComparison.Ordinal))
            : new((HttpStatusCode)413) { Content = new StringContent(JsonSerializer.Serialize(new { error = new { type = key, code = key, message = "too large " + key } })) }, out _);
        string stored = Encoding.UTF8.GetString(run.Report.ToJsonBytes());
        Require(!stored.Contains(key, StringComparison.Ordinal), "The key stands in the stored report.");
        Require(!string.Join('\n', CouncilDesignReview.Events(run.Report)).Contains(key, StringComparison.Ordinal), "The key is shown.");
        Equal("other", AttemptsOf(run, "seat-1", "open")[0].GetProperty("stopReason").GetString(), "Only a known reason is kept in its own words.");
    }

    /// <summary>The whole answer as valid JSON, then the end of the stream without the provider's own closing event.</summary>
    private static string Unclosed(AssistantProviderKind provider, string text)
    {
        object[] events = provider switch
        {
            A => [new { type = "message_start", message = new { usage = new { input_tokens = 9, output_tokens = 1 } } }, new { type = "content_block_delta", delta = new { type = "text_delta", text } }],
            G => [new { candidates = new[] { new { content = new { parts = new[] { new { text } } } } } }],
            _ => [new { choices = new[] { new { index = 0, delta = new { content = text } } } }]
        };
        return string.Concat(events.Select(e => "data: " + JsonSerializer.Serialize(e) + "\n\n"));
    }

    private static void CleanEndIsCut()
    {
        foreach (var kind in new[] { A, O, G, X })
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == kind && req.Stage == "open"
                ? Stream(Unclosed(kind, Envelope(req, consent.Packet.PacketBlake3))) : SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
            var run = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
            Require(!run.Report.Facts.Any(f => f.Kind == "model-answer" && f.Stage == "open" && f.Data.GetProperty("seat").GetString() == fx.SeatId(kind)),
                $"{kind}: a stream that was cut counts as an answer.");
            Equal(2, fx.Handler.Seen.Count(r => r.Provider == kind), $"{kind}: one repeat, then the seat is lost.");
            Equal("SourcePartial", run.Outcome.ToString(), kind.ToString());
        }
    }

    private static void LastButOneCanBeDropped()
    {
        using var parked = new ManualResetEventSlim();
        var fx = new Fixture(FourSettings(), [A, O]);
        var consent = NativeConsent(fx);
        fx.Handler.Respond = async (req, ct) =>
        {
            if (req.Provider == A) { parked.Set(); await Task.Delay(Timeout.Infinite, ct); }
            return SourceReply(req, consent.Packet.PacketBlake3, "My own view.", "");
        };
        var run = fx.Council.RunDetailedAsync(consent with { Accepted = true });
        Require(parked.Wait(TimeSpan.FromSeconds(20)), "Setup: nothing hangs.");
        Require(fx.Council.GetSkippableProviders().Contains(A), "A model that never answers cannot be dropped.");
        Equal(true, fx.Council.TrySkipSeat(A));
        Require(run.Wait(TimeSpan.FromSeconds(20)), "The council did not end.");
        var result = run.Result;
        Require(fx.Handler.Seen.All(r => r.Stage == "open"), "One model was asked to discuss with nobody.");
        Equal("SourceFailed", result.Outcome.ToString());
        string text = CouncilDesignReview.StatusText(WingCouncilReport.Read(result.Report.ToJsonBytes()))!;
        Require(text.Contains("one model's opinion") && text.Contains("OpenAI-compatible") && text.Contains("not a council") && !text.Contains("complete", StringComparison.OrdinalIgnoreCase),
            "The result does not say whose single view it is: " + text);
        Equal("My own view.", CouncilDesignReview.Read(result.Report).Single().Answer);
    }

    private static void CrashBetweenRequestAndReply()
    {
        var fx = new Fixture(FourSettings(), [A, O]);
        var consent = NativeConsent(fx);
        Equal(0, consent.Earlier.CutOffRequests);
        var died = new List<AssistantAuditEntry>();
        fx.Handler.Respond = (req, _) =>
        {
            // This moment is the crash: the request is out and no reply is written. What the store holds now is all that survives.
            lock (died) if (req.Provider == A && died.Count == 0) died.AddRange(fx.Store.Audit.Where(e => e.ProviderKind == A));
            return Task.FromResult(Used(req, consent.Packet.PacketBlake3, 1_000, 1_000));
        };
        fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
        Require(died is [{ Verdict: "reserved", ReservedDollars: > 5 }], "The amount was not in the store when the request went out.");

        var next = new Fixture(FourSettings(), [A, O]);
        next.Store.Restore(died);
        var after = NativeConsent(next);
        Require(after.Earlier is { CutOffRequests: 1, CutOff: > 5 } && after.Earlier.Total == after.Earlier.CutOff, "The next start does not count it.");
        string lines = string.Join('\n', CouncilDesignReview.CostLines(after));
        Require(lines.Contains("A council was cut off") && lines.Contains("At most $5.") && lines.Contains("may have been billed"), lines);
        // A whole run counts by its reported usage, and nothing of it is open.
        next.Store.Restore([.. fx.Store.Audit]);
        Require(NativeConsent(next).Earlier is { CutOffRequests: 0, Measured: > 0, MayBeBilled: 0 }, "A finished run is counted wrongly.");
    }

    private static void LastButOneInARecipeCouncil()
    {
        using var parked = new CountdownEvent(1);
        var fx = new Fixture(seats: [A, O]) { Hold = (provider, stage) => (provider, stage) == (A, "open") ? parked : null };
        var preview = fx.PreviewAsync().GetAwaiter().GetResult();
        var run = fx.Council.RunDetailedAsync(preview.Consent with { Accepted = true });
        Require(parked.Wait(TimeSpan.FromSeconds(20)), "Setup: nothing hangs.");
        Equal(true, fx.Council.TrySkipSeat(A));
        Require(run.Wait(TimeSpan.FromSeconds(20)), "The council did not end.");
        Equal(CouncilOutcome.FellBackToT2, run.Result.Outcome, "One model's recipe, not a council's pick.");
        Require(run.Result.PickCandidateId == null && run.Result.Badge.Contains("Single-model"), run.Result.Badge);
    }
}
