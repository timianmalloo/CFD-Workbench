using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Persistence.Assistant;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>One fault after the point where a request is paid for: what it cost, what it said and whose it was must survive.</summary>
internal static partial class MultiModelRigorCouncilTests
{
    private static void RunFaults()
    {
        Check("CouncilSequence_Money_CountsNeverGoDown", CountsNeverGoDown);
        Check("CouncilSequence_Money_AnUnreadableLedgerIsNotEmpty", UnreadableLedger);
        Check("CouncilSequence_Stream_AWholeAnswerOutlivesItsConnection", WholeAnswerStays);
        Check("CouncilSequence_Cancel_AValidatedAnswerIsKeptAndSettled", CancelWhileTheRowIsWritten);
        Check("CouncilSequence_TwoRunsOnOneEngine_KeepTheirOwnLosses", TwoRunsOnOneEngine);
        Check("CouncilSequence_Words_RepeatsAndAtMostFigures", RepeatsAndAtMostFigures);
    }

    private static Wire WireOf(AssistantProviderKind kind) => Wires.First(w => w.Kind == kind);

    /// <summary>A stream with one closing event for each entry of <paramref name="closings"/>.</summary>
    private static string ManyClosings(Wire wire, string text, params int[][] closings)
    {
        string[] Frames(int[] counts) => WireStream(wire, wire.Whole, Counts(wire, 7, counts), text: text).Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        int at = wire.Name is "Anthropic" or "OpenAI responses" ? 2 : 1;
        string[] all = Frames(closings[0]);
        return string.Concat(all[..at].Concat(closings.Select(c => Frames(c)[at])).Concat(all[(at + 1)..]).Select(f => f + "\n\n"));
    }

    private static void CountsNeverGoDown()
    {
        var wrong = new List<string>();
        foreach (var wire in Wires)
        {
            decimal Cost(int input, int output, int thinking) => CouncilModelTable.Find(wire.Model)!.Price(input, output + (wire.Beside ? thinking : 0));
            void Settles(string name, string stream, decimal cost)
            {
                var (reply, _, bytes) = SendWire(wire, stream, stream: true);
                var (dollars, _) = Settled(wire, reply, bytes);
                if (!reply.Succeeded || dollars != cost) wrong.Add($"{wire.Name}, {name}: settled {dollars?.ToString() ?? "nothing"} for {cost} ({reply.ErrorCode ?? "ok"})");
            }
            int[] low = [1, 1, 1];
            Settles("a lower second end", ManyClosings(wire, WireText, TrueCounts, low), Cost(900, 60_000, 40_000));
            Settles("a higher second end", ManyClosings(wire, WireText, low, TrueCounts), Cost(900, 60_000, 40_000));
            Settles("each count highest in another end", ManyClosings(wire, WireText, [900, 1, 1], [1, 60_000, 1], [1, 1, 40_000]), Cost(900, 60_000, 40_000));
            Settles("an early count above the end", WireStream(wire, wire.Whole, Counts(wire, 7, low), early: TrueCounts), Cost(900, 60_000, 40_000));
            // A later end that leaves a count out says that nobody knows the cost.
            var (half, _, size) = SendWire(wire, ManyClosings(wire, WireText, TrueCounts, TrueCounts).Replace("\"" + wire.Fields[1] + "\":60000", "\"left_out\":0", StringComparison.Ordinal), stream: true);
            if (Settled(wire, half, size).Dollars != null) wrong.Add($"{wire.Name}: ends without an output count settled a cost");
        }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));

        foreach (var kind in new[] { A, O, G, X })
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == kind && req.Stage == "open"
                ? Stream(ManyClosings(WireOf(kind), Envelope(req, consent.Packet.PacketBlake3), TrueCounts, [1, 1, 1])) : SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
            var run = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
            var attempt = AttemptsOf(run, fx.SeatId(kind), "open").Single();
            Require(attempt.TryGetProperty("usageDisagreed", out var said) && said.GetBoolean(), $"{kind}: the record does not say that the counts disagreed.");
            string text = CouncilModelTable.MeasuredText(run.Report.Facts)!;
            Require(text.StartsWith("Measured cost: at most $", StringComparison.Ordinal) && text.Contains("two different counts"), $"{kind}: {text}");
        }
    }

    private static void UnreadableLedger()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "council-ledger-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settings = FourSettings();
            var store = new AssistantSettingsStore(dir);
            Equal(true, store.SaveSettingsAsync(settings).GetAwaiter().GetResult().Succeeded, "Setup: the settings were not saved.");
            string Code(Action act) { try { act(); return "started"; } catch (ContractError e) { return e.Code; } }
            string Take(string id, decimal? stop, decimal? all) => Code(() => new AssistantSettingsStore(dir).TakeAllowanceAsync(id, stop, all).GetAwaiter().GetResult().Dispose());
            const string refused = "WING-COUNCIL-LEDGER-UNREADABLE";

            // One paid request, so that there is a record which can be hidden.
            var fx = new Fixture(settings, [A, O, G, X]);
            (MultiModelRigorCouncil Council, CouncilBatchConsent Consent) Program(AssistantProviderKind closer)
            {
                var council = new MultiModelRigorCouncil(new AssistantService(fx.Keys, store, new ByokLlmTransport(fx.Handler)), store, Envelopes);
                return (council, council.PreviewAsync(Brief with { RawUserPrompt = "Round the tip." }, fx.Seats, closer, 72, CouncilMode.NativeSource, default).GetAwaiter().GetResult());
            }
            fx.Handler.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") });
            var paid = Program(A);
            paid.Council.RunDetailedAsync(paid.Consent with { Accepted = true, StopAtDollars = 30 }).GetAwaiter().GetResult();
            Require(CouncilLedger.Of(store.ReadAuditEntriesAsync(int.MaxValue).GetAwaiter().GetResult()).Total > 0, "Setup: nothing was spent.");
            int sent = fx.Handler.Seen.Count;

            foreach (var closer in new[] { A, O, G, X })
            {
                // The preview could still read it. The start reads it again.
                var late = Program(closer);
                using (new FileStream(store.AuditPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Equal(refused, Code(() => late.Council.RunDetailedAsync(late.Consent with { Accepted = true, StopAtTotalDollars = 1_000 }).GetAwaiter().GetResult()), closer.ToString());
                    Equal(refused, Code(() => Program(closer)), "A preview stood on a record that nobody could read.");
                }
            }
            Equal(sent, fx.Handler.Seen.Count, "A refused run sent a request.");
            using (new FileStream(store.AuditPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Equal("started", Take("own", 5, null), "An amount of its own needs no record of the others.");
                using var total = new AssistantSettingsStore(dir).TakeAllowanceAsync("none", null, null).GetAwaiter().GetResult();
                Equal((decimal?)null, total.Dollars);
            }
            using (new AssistantSettingsStore(dir).TakeAllowanceAsync("running", 5, 1_000).GetAwaiter().GetResult())
            using (new FileStream(store.AuditPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Equal(refused, Take("beside", 5, null), "The total of a running council did not hold for a start that could not read the record.");
            Equal("started", Take("after", 5, 1_000), "Once the record can be read a council starts.");
            // A line that nobody can read may be a cost.
            File.AppendAllText(store.AuditPath, "{\"requestId\":\"torn\n");
            Equal(refused, Take("torn", 5, 1_000), "A damaged line counted as no cost.");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    /// <summary>A reply whose bytes all arrive, and whose connection then never ends.</summary>
    private sealed class EndlessContent : HttpContent
    {
        private readonly byte[] first;
        public EndlessContent(string text, string mediaType)
        {
            first = Encoding.UTF8.GetBytes(text);
            Headers.ContentType = new(mediaType);
        }
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new Endless(first));
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new IOException("reset");
        protected override bool TryComputeLength(out long length) { length = -1; return false; }

        private sealed class Endless(byte[] first) : MemoryStream(first)
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
            {
                if (Position < Length) return Read(buffer.Span);
                await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                return 0;
            }
        }
    }

    private sealed class ContentHandler(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    private static async Task<LlmTransportResponse?> SendContent(Wire wire, HttpContent content, bool stream, int? cancelAfterMs = null)
    {
        var payload = PromptRedactor.RedactPayload("Respond with valid JSON.", "Return {\"ok\":true} as JSON.", [], RedactionContext.Empty);
        using var handler = new ContentHandler(content);
        using var transport = new ByokLlmTransport(handler);
        using var person = new CancellationTokenSource();
        if (cancelAfterMs is { } ms) person.CancelAfter(ms);
        var sending = transport.SendAsync(new LlmTransportRequest(wire.Kind, wire.Url, wire.Model, WireKey, payload, 1024, 0) { PreferStreaming = stream }, person.Token);
        try { return await sending.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false); }
        catch (OperationCanceledException) { return null; }
        catch (TimeoutException) { person.Cancel(); return null; }
    }

    private static void WholeAnswerStays()
    {
        var cases = new List<(string Name, Wire Wire, Task<LlmTransportResponse?> Reply, bool Kept)>();
        foreach (var wire in Wires)
        {
            var counts = Counts(wire, 7, TrueCounts);
            string whole = WireStream(wire, wire.Whole, counts), body = WireBody(wire, wire.Whole, counts);
            // Without the last mark (message_stop, [DONE]): the end word and the usage are there already.
            string NoMark(string stream) => wire.Name is "OpenAI responses" or "Gemini" ? stream : stream[..(stream.TrimEnd().LastIndexOf("\n\n", StringComparison.Ordinal) + 2)];
            string noMark = NoMark(whole);
            void Plays(string name, HttpContent content, bool kept, bool stream = true, int? cancel = null) => cases.Add((name, wire, SendContent(wire, content, stream, cancel), kept));
            Plays("a reset after the whole stream", new BrokenContent(whole), true);
            Plays("a reset before the last mark", new BrokenContent(noMark), true);
            Plays("a reset before the blank line of the last event", new BrokenContent(noMark[..^1]), true);
            Plays("a clean end before the last mark", new StringContent(noMark, Encoding.UTF8, "text/event-stream"), true);
            Plays("a connection that never ends", new EndlessContent(noMark, "text/event-stream"), true);
            Plays("a person who cancels then", new EndlessContent(noMark, "text/event-stream"), true, cancel: 700);
            Plays("an error event behind the answer", new StringContent(noMark + "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}\n\n", Encoding.UTF8, "text/event-stream"), true);
            Plays("a reset behind a whole body", new BrokenContent(body, "application/json"), true, stream: false);
            Plays("a person who cancels behind a whole body", new EndlessContent(body, "application/json"), true, stream: false, cancel: 700);
            // The other side: without the end word, or without its usage, the answer is not whole and paid for.
            Plays("a reset in the text", new BrokenContent(WireStream(wire, null, null)[..^30]), false);
            Plays("a reset where the end has no usage", new BrokenContent(NoMark(WireStream(wire, wire.Whole, null))), false);
            Plays("a reset after a limit", new BrokenContent(WireStream(wire, wire.Name switch { "Anthropic" => "max_tokens", "OpenAI responses" => "incomplete", "Gemini" => "MAX_TOKENS", _ => "length" }, counts)), false);
            Plays("a reset in the body", new BrokenContent(body[..^5], "application/json"), false, stream: false);
        }
        var wrong = new List<string>();
        foreach (var (name, wire, sending, kept) in cases)
        {
            var reply = sending.GetAwaiter().GetResult();
            if ((reply?.Succeeded == true) != kept) wrong.Add($"{wire.Name}, {name}: {(reply == null ? "cancelled or hung" : reply.Succeeded ? "kept" : reply.ErrorCode)}");
            else if (kept && (reply!.RawText != WireText || reply.Usage?.Output != TrueCounts[1])) wrong.Add($"{wire.Name}, {name}: kept as '{reply.RawText}' with {reply.Usage?.Output} tokens");
        }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));

        foreach (var kind in new[] { A, O, G, X })
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == kind && req.Stage == "open"
                ? new(HttpStatusCode.OK) { Content = new BrokenContent(WireStream(WireOf(kind), WireOf(kind).Whole, Counts(WireOf(kind), 7, TrueCounts), text: Envelope(req, consent.Packet.PacketBlake3))) }
                : SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
            var run = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
            Equal(1, fx.Handler.Seen.Count(r => r.Provider == kind && r.Stage == "open"), $"{kind}: a whole answer was paid for twice.");
            Equal("SourceComplete", run.Outcome.ToString(), kind.ToString());
        }
    }

    private static void CancelWhileTheRowIsWritten()
    {
        foreach (var kind in new[] { A, O, G, X })
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            fx.Handler.Respond = (req, _) => Task.FromResult(Used(req, consent.Packet.PacketBlake3, 900, 400));
            using var person = new CancellationTokenSource();
            fx.Store.OnAppend = (row, ct) =>
            {
                if (row.ProviderKind != kind || row.Verdict != "shown") return;
                person.Cancel();
                ct.ThrowIfCancellationRequested();
            };
            var run = fx.Council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = 60 }, null, person.Token).GetAwaiter().GetResult();
            Equal(CouncilOutcome.Cancelled, run.Outcome, kind.ToString());
            Require(run.Report.Facts.Any(f => f.Kind == "model-answer" && f.Data.GetProperty("seat").GetString() == fx.SeatId(kind)), $"{kind}: the validated answer is lost.");
            var row = fx.Store.Audit.Single(r => r.ProviderKind == kind);
            Require(row.Verdict == "shown" && row.SettledDollars is > 0 and < 1, $"{kind}: the row says {row.Verdict}, settled {row.SettledDollars}, reserved {row.ReservedDollars}.");
        }
    }

    private static void TwoRunsOnOneEngine()
    {
        foreach (var kind in new[] { A, O, G, X })
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var first = NativeConsent(fx);
            var second = fx.Council.PreviewAsync(Brief with { RawUserPrompt = "Square the tip." }, fx.Seats, A, 73, CouncilMode.NativeSource, default).GetAwaiter().GetResult();
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var lost = new ManualResetEventSlim();
            int firstSends = 0;
            fx.Handler.Respond = async (req, _) =>
            {
                // The first four requests are the opening of the first run. One model fails for good, the others wait.
                if (Interlocked.Increment(ref firstSends) <= 4)
                {
                    if (req.Provider == kind) return new(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") };
                    await gate.Task;
                }
                return SourceReply(req, (req.Text.Contains(second.Packet.PacketBlake3, StringComparison.Ordinal) ? second : first).Packet.PacketBlake3, "A view.", "");
            };
            var one = fx.Council.RunDetailedAsync(first with { Accepted = true }, new SimpleProgress<CouncilProgressUpdate>(u =>
            {
                if (u.ConsoleLine?.Contains("unavailable (", StringComparison.Ordinal) == true) lost.Set();
            }));
            Require(lost.Wait(TimeSpan.FromSeconds(20)), "Setup: no model was lost.");
            Require(SpinWait.SpinUntil(() => Volatile.Read(ref firstSends) == 4, TimeSpan.FromSeconds(20)), "Setup: the first run did not send its opening.");
            var two = fx.Council.RunDetailedAsync(second with { Accepted = true }).GetAwaiter().GetResult();
            gate.SetResult();
            var result = one.GetAwaiter().GetResult();
            string[] Lost(CouncilRunResult run) => [.. run.Report.Facts.Where(f => f.Kind == "seat-unavailable").Select(f => f.Data.GetProperty("seat").GetString()!)];
            Equal(fx.SeatId(kind), string.Join(",", Lost(result)), $"{kind}: the run that lost the model does not say so.");
            Equal("SourcePartial", result.Outcome.ToString(), kind.ToString());
            Equal("", string.Join(",", Lost(two)), $"{kind}: the other run reports a loss that was not its own.");
            Equal("SourceComplete", two.Outcome.ToString(), kind.ToString());
        }
    }

    private static void RepeatsAndAtMostFigures()
    {
        var consent = NativeConsent(new Fixture(FourSettings(), [A, O, G, X]));
        string words = string.Join(' ', CouncilDesignReview.Disclosures(consent));
        foreach (string said in new[] { "connection breaks", "busy", "cut for length", "Nothing else is tried again", "without credit", "money stop cannot carry" })
            Require(words.Contains(said, StringComparison.Ordinal), $"The consent does not say '{said}': {words}");

        // 1.001 dollars are at most 1.01 dollars, never 1.00.
        string earlier = string.Join(' ', new CouncilLedger(1.001m, 1.001m, 1.001m, 1, DateTimeOffset.UnixEpoch, 0, MeasuredIsAtMost: true).Lines);
        Require(earlier.Contains("At most $1.01 may have been billed") && earlier.Contains("at most $1.01 by reported usage") && earlier.Contains("at most $2.01 more"), earlier);
        static CouncilFact Fact(string kind, object data) => new("f", kind, "open", System.Text.Json.JsonSerializer.SerializeToElement(data));
        string measured = CouncilModelTable.MeasuredText([Fact("attempt", new { costDollars = 1.001, costIsAtMost = true }), Fact("attempt", new { costDollars = CouncilModelTable.NoUsage }),
            Fact("terminal", new { mayBeBilledDollars = 2.001 })])!;
        Require(measured.Contains("at most $1.01") && measured.Contains("up to $2.01"), measured);
        string seat = CouncilModelTable.Text(new CouncilSeatCost(A, "claude-fable-5-2", 1.001m, 1.002m, 3.001m));
        Equal("likely $1.00 to $1.00, at most $3.01", seat);
        Equal("$1.00", CouncilModelTable.Dollars(1.001m), "A measured figure is not rounded up.");
    }
}
