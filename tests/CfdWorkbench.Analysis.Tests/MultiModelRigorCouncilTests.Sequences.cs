using System.Net;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Persistence.Assistant;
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
        Check("CouncilSequence_Money_AnEarlyUsageFreesNothing", EarlyUsageFreesNothing);
        Check("CouncilSequence_Keys_AModelsOwnTextReachesNoRecordWithAKey", KeyInAReviewersCitation);
        Check("CouncilSequence_Stream_OnlyAPositiveEndIsWhole", OnlyAPositiveEndIsWhole);
        Check("CouncilSequence_OneLeft_IsNoCouncilInAnyStageOrFormat", OneLeftIsNoCouncil);
        Check("CouncilSequence_Money_TwoRunsAtOnceShareOneTotal", TwoRunsAtOnce);
        Check("CouncilWire_Money_EverySubsetOfTheCounts", EverySubsetOfTheCounts);
        Check("CouncilWire_Ends_EveryProviderHasItsOwn", EveryEndOfEveryProvider);
        Check("CouncilWire_Keys_TheStoreTakesWhatTheScrubRemoves", AShortKeyIsNeverStored);
        RunFaults();
        Check("CouncilSequence_Crash_TheAmountIsOnDiskBeforeTheRequestAndCountsAtTheNextStart", CrashBetweenRequestAndReply);
    }

    private static string Sse(params object[] events) => string.Concat(events.Select(e => "data: " + JsonSerializer.Serialize(e) + "\n\n"));

    /// <summary>A whole reply whose first event reports a small usage and whose closing event reports none.</summary>
    private static string OnlyEarlyUsage(AssistantProviderKind provider, string text) => provider switch
    {
        A => Sse(new { type = "message_start", message = new { usage = new { input_tokens = 900, output_tokens = 1 } } },
            new { type = "content_block_delta", delta = new { type = "text_delta", text } },
            new { type = "message_delta", delta = new { stop_reason = "end_turn" } }, new { type = "message_stop" }),
        O => Sse(new { type = "response.created", response = new { status = "in_progress", usage = new { input_tokens = 900, output_tokens = 1 } } },
            new { type = "response.output_text.delta", delta = text },
            new { type = "response.completed", response = new { status = "completed", output = new[] { new { type = "message", content = new[] { new { type = "output_text", text } } } } } }),
        G => Sse(new { usageMetadata = new { promptTokenCount = 900, candidatesTokenCount = 1 }, candidates = new[] { new { content = new { parts = new[] { new { text } } } } } },
            new { candidates = new[] { new { finishReason = "STOP" } } }),
        _ => Sse(new { usage = new { prompt_tokens = 900, completion_tokens = 1 }, choices = new[] { new { index = 0, delta = new { content = text } } } },
            new { choices = new[] { new { index = 0, delta = new { }, finish_reason = "stop" } } })
    };

    private static void EarlyUsageFreesNothing()
    {
        foreach (var kind in new[] { A, O, G, X })
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == kind && req.Stage == "open"
                ? Stream(OnlyEarlyUsage(kind, Envelope(req, consent.Packet.PacketBlake3))) : Used(req, consent.Packet.PacketBlake3, 100, 50));
            var run = fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 20 }).GetAwaiter().GetResult();
            Require(run.Report.Facts.Any(f => f.Kind == "model-answer" && f.Stage == "open" && f.Data.GetProperty("seat").GetString() == fx.SeatId(kind)), $"{kind}: Setup: the reply is whole.");
            var attempt = AttemptsOf(run, fx.SeatId(kind), "open").Single();
            Equal(CouncilModelTable.NoUsage, attempt.GetProperty("costDollars").ToString(), $"{kind}: the count of the first event settled the cost.");
            Require(run.Report.Facts.Single(f => f.Kind == "terminal").Data.GetProperty("mayBeBilledDollars").GetDouble() > 1, $"{kind}: the money set aside was given back.");
            // Fable and GPT-6.3 Astra: five dollars stay set aside, and 20 do not carry a second round beside them.
            if (kind is A or O) Require(!fx.Handler.Seen.Any(r => r.Stage == "collaborate"), $"{kind}: a round went out on money that may be spent.");
        }
    }

    private static void KeyInAReviewersCitation()
    {
        const string key = "sk-council-openai-test-key-0002";
        var fx = new Fixture();
        fx.Disconfirm = (seat, _) => HonestReview(extra: user => seat != O ? [] :
            [new { findingId = "k1", candidateId = Ledger(user)[0].GetProperty("id").GetString(), dimension = "cavitation", severity = "Advisory", computeReceiptCitation = key, rationale = "The suction looks deep." }]);
        var shown = new List<string>();
        var run = fx.RunAsync(progress: new SimpleProgress<CouncilProgressUpdate>(u =>
        {
            lock (shown) shown.AddRange([u.Summary, u.ConsoleLine ?? "", .. u.SeatStatuses, .. (u.StageFacts ?? []).Select(f => f.Data.GetRawText())]);
        })).GetAwaiter().GetResult();
        Require(fx.Handler.Seen.Any(r => r.Stage == "disconfirm" && r.Reply.Contains(key)), "Setup: no reviewer wrote the key.");
        Require(run.Report.Facts.Any(f => f.Kind == "finding"), "Setup: the finding was refused.");
        Require(!Encoding.UTF8.GetString(run.Report.ToJsonBytes()).Contains(key, StringComparison.Ordinal), "The key stands in the stored report.");
        Require(!shown.Any(s => s.Contains(key, StringComparison.Ordinal)), "The key is in the facts of a stage or on the screen.");
        WingCouncilReport.Read(run.Report.ToJsonBytes());
        // In a native review a model writes free text into the answer, the draft and its note on a mend.
        var native = LiveRun(r => r.Provider != O ? ("A view.", "") : ("I saw " + key, IsMend(r) ? CouncilSourceReply.Example + "\n# " + key : "unfinished " + key), out _);
        Require(!Encoding.UTF8.GetString(native.Report.ToJsonBytes()).Contains(key, StringComparison.Ordinal), "The key stands in the stored review.");
        // The key of another provider in a good draft: the run is still sealed, and its record still reads.
        const string other = "AIzaCouncilGeminiTestKey000000003";
        var foreign = LiveRun(r => r.Provider != O ? ("A view.", "") : ("I saw " + other, CouncilSourceReply.Example + "\n# " + other), out _);
        byte[] stored = foreign.Report.ToJsonBytes();
        Require(!Encoding.UTF8.GetString(stored).Contains(other, StringComparison.Ordinal), "Another provider's key stands in the stored review.");
        WingCouncilReport.Read(stored);
    }

    private static void OnlyAPositiveEndIsWhole()
    {
        // Every end that is not the provider's own "this was the whole reply", after text that would be a valid answer.
        (AssistantProviderKind Kind, string Name, Func<string, string> Events)[] ends =
        [
            (O, "response.incomplete without a status", text => Sse(new { type = "response.output_text.delta", delta = text }, new { type = "response.incomplete", response = new { } })),
            (O, "response.completed that says in_progress", text => Sse(new { type = "response.output_text.delta", delta = text }, new { type = "response.completed", response = new { status = "in_progress" } })),
            (O, "response.failed without an error", text => Sse(new { type = "response.output_text.delta", delta = text }, new { type = "response.failed", response = new { } })),
            (A, "message_stop without a reason", text => Sse(new { type = "content_block_delta", delta = new { type = "text_delta", text } }, new { type = "message_stop" })),
            (A, "a pause", text => Sse(new { type = "content_block_delta", delta = new { type = "text_delta", text } }, new { type = "message_delta", delta = new { stop_reason = "pause_turn" } }, new { type = "message_stop" })),
            (X, "an unknown finish", text => Sse(new { choices = new[] { new { index = 0, delta = new { content = text } } } }, new { choices = new[] { new { index = 0, delta = new { }, finish_reason = "paused" } } })),
            (G, "an unknown finish", text => Sse(new { candidates = new[] { new { finishReason = "PAUSED", content = new { parts = new[] { new { text } } } } } }))
        ];
        foreach (var (kind, name, events) in ends)
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == kind && req.Stage == "open"
                ? Stream(events(Envelope(req, consent.Packet.PacketBlake3))) : SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
            var run = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
            Require(!run.Report.Facts.Any(f => f.Kind == "model-answer" && f.Stage == "open" && f.Data.GetProperty("seat").GetString() == fx.SeatId(kind)),
                $"{kind}, {name}: it counts as a whole answer.");
        }
    }

    private static void OneLeftIsNoCouncil()
    {
        // Two seats from numbers only. The coordinator hangs at the last stage and the person drops it.
        using var parked = new CountdownEvent(1);
        var fx = new Fixture(seats: [A, O]) { Hold = (provider, stage) => (provider, stage) == (A, "converge") ? parked : null };
        var preview = fx.PreviewAsync().GetAwaiter().GetResult();
        var run = fx.Council.RunDetailedAsync(preview.Consent with { Accepted = true });
        Require(parked.Wait(TimeSpan.FromSeconds(30)), "Setup: the closing request was not sent.");
        Equal(true, fx.Council.TrySkipSeat(A));
        var result = run.GetAwaiter().GetResult();
        Require(result.PickCandidateId == null && result.Outcome == CouncilOutcome.FellBackToT2 && result.Badge.Contains("Single-model"), $"One model gave a council's pick: {result.Outcome}, {result.Badge}");

        // A native review of two in which one never gives a valid answer: the other's view stands alone.
        var native = SourceRun(_ => null, r => r.Provider == G, out _);
        Equal("SourceFailed", native.Outcome.ToString());
        Equal("Not a council: fewer than two models answered", native.Badge);
        string text = CouncilDesignReview.StatusText(WingCouncilReport.Read(native.Report.ToJsonBytes()))!;
        Require(text.Contains("not a council") && text.Contains("only Anthropic") && text.Contains("one model's opinion"), text);
    }

    /// <summary>The store of a person on disk, and two programs that open it at once.</summary>
    private static void TwoRunsAtOnce()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "council-overlap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settings = FourSettings();
            Equal(true, new AssistantSettingsStore(dir).SaveSettingsAsync(settings).GetAwaiter().GetResult().Succeeded, "Setup: the settings were not saved.");
            // Both programs show their preview while nothing is spent, then both are confirmed. The total is 20 dollars.
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            (Fixture Fx, MultiModelRigorCouncil Council, CouncilBatchConsent Consent) Program()
            {
                var fx = new Fixture(settings, [A, O, G, X]);
                var store = new AssistantSettingsStore(dir);
                var council = new MultiModelRigorCouncil(new AssistantService(fx.Keys, store, new ByokLlmTransport(fx.Handler)), store, Envelopes);
                var consent = council.PreviewAsync(Brief with { RawUserPrompt = "Round the tip." }, fx.Seats, A, 72, CouncilMode.NativeSource, default).GetAwaiter().GetResult();
                // No provider says what it used, so all that was set aside may be billed.
                fx.Handler.Respond = async (req, _) => { await gate.Task; return Used(req, consent.Packet.PacketBlake3, null, null); };
                return (fx, council, consent with { Accepted = true, StopAtTotalDollars = 20 });
            }
            var one = Program();
            var two = Program();
            string Run((Fixture Fx, MultiModelRigorCouncil Council, CouncilBatchConsent Consent) p)
            {
                try { return p.Council.RunDetailedAsync(p.Consent).GetAwaiter().GetResult().Outcome.ToString(); }
                catch (ContractError e) { return e.Code; }
            }
            var runs = new[] { Task.Run(() => Run(one)), Task.Run(() => Run(two)) };
            // One is refused before it sends anything; the other waits for its models.
            var first = Task.WhenAny(runs).WaitAsync(TimeSpan.FromSeconds(8)).ContinueWith(t => t.IsCompletedSuccessfully).GetAwaiter().GetResult();
            gate.SetResult();
            string[] ends = Task.WhenAll(runs).GetAwaiter().GetResult();
            decimal used = CouncilLedger.Of(new AssistantSettingsStore(dir).ReadAuditEntriesAsync(int.MaxValue).GetAwaiter().GetResult()).Total;
            Require(used <= 20, $"Two runs at once took {used} of 20 dollars: {string.Join(", ", ends)}");
            Require(first && ends.Count(e => e == "WING-COUNCIL-STOP-TOO-LOW") == 1, string.Join(", ", ends));
            Require(one.Fx.Handler.Seen.Count == 0 || two.Fx.Handler.Seen.Count == 0, "The refused run sent a request.");

            // The amounts themselves. A run holds its whole amount until it ends, not only what it has reserved so far.
            IAssistantSettingsStore Store() => new AssistantSettingsStore(dir);
            decimal total = used + 40;
            CouncilAllowance Take(string id, decimal? stop, decimal? all) => Store().TakeAllowanceAsync(id, stop, all).GetAwaiter().GetResult();
            using (var a = Take("a", 18, total))
            using (var b = Take("b", null, total))
            using (var c = Take("c", 5, total))
                Equal("18, 22, 0", FormattableString.Invariant($"{a.Dollars}, {b.Dollars:0.##}, {c.Dollars:0.##}"));
            using (var again = Take("d", null, total)) Equal(40m, again.Dollars, "An ended run gave nothing back.");
            // What a running council has used counts once, not in the rows and in its amount.
            using (var a = Take("e", 18, null))
            {
                var row = Store().ReadAuditEntriesAsync(int.MaxValue).GetAwaiter().GetResult()[0] with { RequestId = "of-e", Verdict = "reserved", ReservedDollars = 6, CouncilRun = "e" };
                Equal(true, Store().ReserveRequestCreditAsync(row, 1000).GetAwaiter().GetResult(), "Setup: the row was not written.");
                using var b = Take("f", null, total);
                Equal(22m, b.Dollars);
            }
            // A program that died leaves a file that nobody holds.
            File.WriteAllText(Path.Combine(dir, "assistant", "council-live", "dead.run"), "30");
            using (var after = Take("g", null, total)) Equal(34m, after.Dollars, "A dead run still holds its amount.");
            // The total of a running council holds for every council that starts beside it, also for one that was not told of it.
            using (Take("k", 5, total))
            {
                string needed = "";
                try { using var none = Take("l", null, null); }
                catch (ContractError e) { needed = e.Code + ": " + e.Reason; }
                Require(needed.StartsWith("WING-COUNCIL-AMOUNT-NEEDED: A total of $", StringComparison.Ordinal), "A run without an amount started beside a total. " + needed);
                using var own = Take("m", 100, null);
                Equal(29m, own.Dollars, "An amount of its own passed the total of a running council.");
            }
            using (var alone = Take("n", null, null)) Equal((decimal?)null, alone.Dollars, "The total outlived its run.");
            // A run without an amount can use any sum, so no total can be promised beside it.
            using (Take("h", null, null))
            {
                string code = "";
                try { using var none = Take("i", 5, total); }
                catch (ContractError e) { code = e.Code; }
                Equal("WING-COUNCIL-RUNNING", code);
                using var free = Take("j", 5, null);
                Equal(5m, free.Dollars);
            }
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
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
                G => new System.Text.Json.Nodes.JsonObject { ["promptTokenCount"] = i, ["candidatesTokenCount"] = o, ["thoughtsTokenCount"] = 0 },
                X => new System.Text.Json.Nodes.JsonObject { ["prompt_tokens"] = i, ["completion_tokens"] = o, ["completion_tokens_details"] = new System.Text.Json.Nodes.JsonObject { ["reasoning_tokens"] = 0 } },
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
