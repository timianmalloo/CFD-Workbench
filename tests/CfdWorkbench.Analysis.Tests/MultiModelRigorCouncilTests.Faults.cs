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
        Check("CouncilSequence_Grid_AnyEventAfterEveryEvent", AnyEventAfterEveryEvent);
        Check("CouncilSequence_Grid_ALateTextIsNotedAndChangesNothing", LateTextIsNoted);
        Check("CouncilSequence_Money_IsFinalOnlyAfterAnEndInOrder", FinalOnlyAfterAnEndInOrder);
        Check("CouncilSequence_Money_AWholeReplyIsNeverPaidTwice", NeverPaidTwice);
        Check("CouncilSequence_Skip_AWholeAnswerOfADroppedModelCounts", DroppedBehindItsAnswer);
        Check("CouncilSequence_Ledger_AHalfWrittenLastLineIsSetAside", HalfWrittenLastLine);
        Check("CouncilSequence_Ledger_OtherDamageIsNeverNoCost", OtherDamage);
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
        var cases = new List<(string Name, Wire Wire, Task<LlmTransportResponse?> Reply, bool Kept, bool Final)>();
        foreach (var wire in Wires)
        {
            var counts = Counts(wire, 7, TrueCounts);
            string whole = WireStream(wire, wire.Whole, counts), body = WireBody(wire, wire.Whole, counts);
            // Without the last mark (message_stop, [DONE]): the end word and the usage are there already.
            string NoMark(string stream) => wire.Name is "OpenAI responses" or "Gemini" ? stream : stream[..(stream.TrimEnd().LastIndexOf("\n\n", StringComparison.Ordinal) + 2)];
            string noMark = NoMark(whole);
            void Plays(string name, HttpContent content, bool kept, bool stream = true, int? cancel = null, bool final = false) => cases.Add((name, wire, SendContent(wire, content, stream, cancel), kept, final));
            Plays("an end in order", new StringContent(whole, Encoding.UTF8, "text/event-stream"), true, final: true);
            Plays("a whole body and its end", new StringContent(body, Encoding.UTF8, "application/json"), true, stream: false, final: true);
            Plays("a reset after the whole stream", new BrokenContent(whole), true);
            Plays("a reset before the last mark", new BrokenContent(noMark), true);
            Plays("a reset before the blank line of the last event", new BrokenContent(noMark[..^1]), true);
            Plays("a clean end before the last mark", new StringContent(noMark, Encoding.UTF8, "text/event-stream"), true, final: noMark == whole);
            Plays("a connection that never ends", new EndlessContent(noMark, "text/event-stream"), true);
            Plays("a person who cancels then", new EndlessContent(noMark, "text/event-stream"), true, cancel: 700);
            Plays("an error event behind the answer", new StringContent(noMark + "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}\n\n", Encoding.UTF8, "text/event-stream"), true);
            Plays("a reset behind a whole body", new BrokenContent(body, "application/json"), true, stream: false);
            Plays("a person who cancels behind a whole body", new EndlessContent(body, "application/json"), true, stream: false, cancel: 700);
            Plays("a connection that never ends behind a whole body", new EndlessContent(body, "application/json"), true, stream: false);
            Plays("a second value behind a whole body", new StringContent(body + "{\"more\":1}", Encoding.UTF8, "application/json"), true, stream: false);
            string bare = WireBody(wire, wire.Whole, null), silent = WireStream(wire, wire.Whole, null);
            Plays("a reset where the end has no usage", new BrokenContent(NoMark(silent)), true);
            Plays("a connection that never ends and no usage", new EndlessContent(NoMark(silent), "text/event-stream"), true);
            Plays("a person who cancels and no usage", new EndlessContent(NoMark(silent), "text/event-stream"), true, cancel: 700);
            Plays("a reset behind a whole body without usage", new BrokenContent(bare, "application/json"), true, stream: false);
            Plays("a person who cancels behind a whole body without usage", new EndlessContent(bare, "application/json"), true, stream: false, cancel: 700);
            // The other side: without the end word the answer is not whole.
            Plays("a reset in the text", new BrokenContent(WireStream(wire, null, null)[..^30]), false);
            Plays("a reset after a limit", new BrokenContent(WireStream(wire, wire.Name switch { "Anthropic" => "max_tokens", "OpenAI responses" => "incomplete", "Gemini" => "MAX_TOKENS", _ => "length" }, counts)), false);
            Plays("a reset in the body", new BrokenContent(body[..^5], "application/json"), false, stream: false);
        }
        var wrong = new List<string>();
        foreach (var (name, wire, sending, kept, final) in cases)
        {
            var reply = sending.GetAwaiter().GetResult();
            if ((reply?.Succeeded == true) != kept) wrong.Add($"{wire.Name}, {name}: {(reply == null ? "cancelled or hung" : reply.Succeeded ? "kept" : reply.ErrorCode)}");
            else if (kept && (reply!.RawText != WireText || reply.Usage?.Output != (final ? TrueCounts[1] : null)))
                wrong.Add($"{wire.Name}, {name}: kept as '{reply.RawText}' with {reply.Usage?.Output.ToString() ?? "no"} tokens, {(final ? "and its cost is final" : "and nobody knows what would have followed")}");
        }
        // An end that is no answer, and a refusal, do not hang either.
        foreach (var wire in Wires)
        {
            string limit = wire.Name switch { "Anthropic" => "max_tokens", "OpenAI responses" => "incomplete", "Gemini" => "MAX_TOKENS", _ => "length" };
            string? cut = SendContent(wire, new EndlessContent(WireStream(wire, limit, null), "text/event-stream"), true).GetAwaiter().GetResult()?.ErrorCode;
            if (cut != "ASSISTANT-RESPONSE-TRUNCATED") wrong.Add($"{wire.Name}, a limit and a connection that never ends: {cut ?? "hung"}");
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

    /// <summary>Parts of a reply, each after a wait of its own; then the connection closes as it should.</summary>
    private sealed class SlowContent : HttpContent
    {
        private readonly (int AfterMs, string Text)[] parts;
        public SlowContent(params (int AfterMs, string Text)[] parts)
        {
            this.parts = parts;
            Headers.ContentType = new("text/event-stream");
        }
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            foreach (var (_, text) in parts) await stream.WriteAsync(Encoding.UTF8.GetBytes(text)).ConfigureAwait(false);
        }
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new Slow(parts));
        protected override bool TryComputeLength(out long length) { length = -1; return false; }

        private sealed class Slow((int AfterMs, string Text)[] parts) : MemoryStream
        {
            private int next;
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
            {
                while (next < parts.Length && parts[next] is { AfterMs: 0, Text: "" }) next++;
                if (next == parts.Length) return 0;
                await Task.Delay(parts[next].AfterMs, ct).ConfigureAwait(false);
                return Encoding.UTF8.GetBytes(parts[next++].Text, buffer.Span);
            }
        }
    }

    private static void FinalOnlyAfterAnEndInOrder()
    {
        var wrong = new List<string>();
        foreach (var wire in Wires)
        {
            int[] low = [1, 1, 1];
            string all = ManyClosings(wire, WireText, low, TrueCounts);
            string[] frames = all.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
            int at = wire.Name is "Anthropic" or "OpenAI responses" ? 3 : 2;
            string first = string.Concat(frames[..at].Select(f => f + "\n\n")), rest = string.Concat(frames[at..].Select(f => f + "\n\n"));
            decimal cost = CouncilModelTable.Find(wire.Model)!.Price(900, 60_000 + (wire.Beside ? 40_000 : 0));
            foreach (var (wait, dollars) in new (int, decimal?)[] { (200, cost), (3_500, null) })
            {
                var reply = SendContent(wire, new SlowContent((0, first), (wait, rest)), true).GetAwaiter().GetResult();
                decimal? settled = reply == null ? -1 : Settled(wire, reply, 1_000).Dollars;
                if (reply?.Succeeded != true || settled != dollars)
                    wrong.Add($"{wire.Name}, the higher usage after {wait} ms: {reply?.ErrorCode ?? "ok"}, settled {settled?.ToString() ?? "nothing"} where {dollars?.ToString() ?? "the reservation"} stands");
            }
        }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));
    }

    /// <summary>Parts that come at once, one read each; then the connection closes as it should, or stays open for ever.</summary>
    private static HttpContent Course(bool closes, params string[] parts) => closes
        ? new SlowContent([.. parts.Select(p => (0, p))]) : new SlowContent([.. parts.Select(p => (0, p)), (Timeout.Infinite, "")]);

    /// <summary>
    /// The course of a reply as a grid: each wire, each place in its stream, each thing that can come there, and a connection that closes
    /// or stays open. Three rules hold in every cell. A reply that has ended never hangs. What was whole by the end word stays as it was.
    /// A cost that counts as final is never below the true one, and needs the last mark of this very wire and an orderly close.
    /// </summary>
    private static void AnyEventAfterEveryEvent()
    {
        var cells = new List<(string Name, Wire Wire, Task<LlmTransportResponse?> Reply, bool Whole, bool Ended, decimal True, bool MayBeFinal)>();
        foreach (var wire in Wires)
        {
            string limit = wire.Name switch { "Anthropic" => "max_tokens", "OpenAI responses" => "incomplete", "Gemini" => "MAX_TOKENS", _ => "length" };
            string[] Frames(string? reason, int[] counts) => [.. WireStream(wire, reason, Counts(wire, 7, counts)).Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(f => f + "\n\n")];
            string[] frames = Frames(wire.Whole, TrueCounts);
            // Where the end word stands, and where the last mark of this wire does.
            int end = wire.Name is "Anthropic" or "OpenAI responses" ? 2 : 1, mark = wire.Name is "Gemini" or "OpenAI responses" ? end : frames.Length - 1;
            int[] low = [1, 1, 1], high = [1_000, 70_000, 50_000];
            decimal Cost(int[] c) => CouncilModelTable.Find(wire.Model)!.Price(c[0], c[1] + (wire.Beside ? c[2] : 0));
            string text = Frames(wire.Whole, low)[wire.Name is "Anthropic" or "OpenAI responses" ? 1 : 0];
            (string Name, string Frame, decimal True, bool Ends)[] things =
            [
                ("nothing", "", Cost(TrueCounts), false),
                ("an unknown event", "data: {\"type\":\"news\",\"note\":1}\n\n", Cost(TrueCounts), false),
                ("garbage", "data: {\"type\":\n\n", Cost(TrueCounts), true),
                ("an error", "event: error\ndata: {\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"x\"}}\n\n", Cost(TrueCounts), true),
                ("a heartbeat", ": ping\n\n", Cost(TrueCounts), false),
                ("a text", text, Cost(TrueCounts), false),
                ("the same end with less", Frames(wire.Whole, low)[end], Cost(TrueCounts), true),
                ("the same end with more", Frames(wire.Whole, high)[end], Cost(high), true),
                ("another end", Frames(limit, low)[end], Cost(TrueCounts), true),
                ("[DONE]", "data: [DONE]\n\n", Cost(TrueCounts), true),
                ("message_stop", "data: {\"type\":\"message_stop\"}\n\n", Cost(TrueCounts), wire.Kind == A),
                ("[DONE] without its line ends", "data: [DONE]", Cost(TrueCounts), true)
            ];
            for (int place = 0; place < frames.Length; place++)
                foreach (var thing in things)
                {
                    string[] before = frames[..(place + 1)], after = frames[(place + 1)..];
                    bool whole = place >= end;
                    // Alone: the last byte was this one, and the connection stays open.
                    if (whole || thing.Ends)
                        cells.Add(($"{wire.Name}, {thing.Name} after event {place + 1}, then silence", wire, SendContent(wire, Course(false, [.. before, thing.Frame]), true), whole, true, thing.True, false));
                    if (whole)
                        cells.Add(($"{wire.Name}, {thing.Name} after event {place + 1}, then a close", wire, SendContent(wire, Course(true, [.. before, thing.Frame]), true), true, true, thing.True,
                            place >= mark || thing.Name is "[DONE]" or "[DONE] without its line ends" && mark > end && wire.Kind != A || thing.Name == "message_stop" && wire.Kind == A));
                    if (thing.Name.EndsWith("line ends", StringComparison.Ordinal)) continue;
                    foreach (bool closes in new[] { true, false })
                        cells.Add(($"{wire.Name}, {thing.Name} after event {place + 1}, then the rest and {(closes ? "a close" : "silence")}", wire, SendContent(wire, Course(closes, [.. before, thing.Frame, .. after]), true),
                            whole, true, thing.True, closes));
                }
            // The last byte stands in the middle of the line ends, or before them.
            foreach (int cut in new[] { 1, 2 })
                cells.Add(($"{wire.Name}, its end without {cut} line ends, then silence", wire, SendContent(wire, Course(false, [.. frames[..end], frames[end][..^cut]]), true), true, true, Cost(TrueCounts), false));
            // Nobody works behind a refusal or a body that is no JSON.
            string body = WireBody(wire, wire.Whole, Counts(wire, 7, TrueCounts));
            foreach (string more in new[] { "junk", "{\"type\":", body, " ", "\n\n" })
                foreach (bool closes in new[] { true, false })
                {
                    var content = Course(closes, body, more);
                    content.Headers.ContentType = new("application/json");
                    cells.Add(($"{wire.Name}, a whole body, then '{more[..Math.Min(8, more.Length)].Trim()}' and {(closes ? "a close" : "silence")}", wire, SendContent(wire, content, false), true, true, Cost(TrueCounts), closes && more.Trim().Length == 0));
                }
            var page = Course(false, "<html>busy");
            page.Headers.ContentType = new("text/html");
            cells.Add(($"{wire.Name}, a page that never ends", wire, SendContent(wire, page, false), false, true, Cost(TrueCounts), false));
        }
        var wrong = new List<string>();
        foreach (var (name, wire, sending, whole, ended, cost, mayBeFinal) in cells)
        {
            var reply = sending.GetAwaiter().GetResult();
            if (reply == null) { if (ended) wrong.Add(name + ": hangs"); continue; }
            if (whole && (!reply.Succeeded || reply.RawText != WireText)) wrong.Add($"{name}: {(reply.Succeeded ? "the answer became " + reply.RawText : reply.ErrorCode)}");
            if (Settled(wire, reply, 1_000).Dollars is not { } dollars) continue;
            if (!mayBeFinal) wrong.Add($"{name}: settled {dollars} without an end in order");
            else if (dollars < cost) wrong.Add($"{name}: settled {dollars} for {cost}");
        }
        // Without a mark of the wire, or with that of another, nothing is final. With its own, the cost is.
        foreach (var wire in Wires)
            if (Settled(wire, SendWire(wire, WireStream(wire, wire.Whole, Counts(wire, 7, TrueCounts)), stream: true).Reply, 1_000).Dollars == null) wrong.Add($"{wire.Name}: an end in order settles nothing");
        Require(wrong.Count == 0, $"{wrong.Count} of {cells.Count} wrong:\n" + string.Join("\n", wrong));
    }

    private static void LateTextIsNoted()
    {
        foreach (var kind in new[] { A, O, G, X })
        {
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var consent = NativeConsent(fx);
            var wire = WireOf(kind);
            fx.Handler.Respond = (req, _) =>
            {
                if (req.Provider != kind) return Task.FromResult(SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
                string[] frames = [.. WireStream(wire, wire.Whole, Counts(wire, 7, [1, 1, 1]), text: Envelope(req, consent.Packet.PacketBlake3)).Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(f => f + "\n\n")];
                int end = wire.Name is "Anthropic" or "OpenAI responses" ? 2 : 1;
                string late = WireStream(wire, wire.Whole, null, text: "late").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)[end - 1] + "\n\n";
                return Task.FromResult(Stream(string.Concat(frames[..(end + 1)]) + late + string.Concat(frames[(end + 1)..])));
            };
            var run = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
            Equal("SourceComplete", run.Outcome.ToString(), $"{kind}: a text behind the end took the answer away.");
            Equal(kind == A ? 4 : 3, fx.Handler.Seen.Count(r => r.Provider == kind), $"{kind}: requests");
            Require(AttemptsOf(run, fx.SeatId(kind), "open").Single().TryGetProperty("textAfterTheEnd", out var noted) && noted.GetInt32() == 4, $"{kind}: the record does not note the late text.");
        }
    }

    private static void NeverPaidTwice()
    {
        var wrong = new List<string>();
        foreach (var kind in new[] { A, O, G, X })
            foreach (var (name, usage, stream) in new[] { ("a stream without usage", false, true), ("a stream with usage", true, true), ("a body without usage", false, false), ("a body with usage", true, false) })
            {
                var fx = new Fixture(FourSettings(), [A, O, G, X]);
                var consent = NativeConsent(fx);
                var wire = WireOf(kind);
                string Text(Request req) => stream ? WireStream(wire, wire.Whole, usage ? Counts(wire, 7, [1, 1, 1]) : null, text: Envelope(req, consent.Packet.PacketBlake3))
                    : Used(req, consent.Packet.PacketBlake3, usage ? 1 : null, usage ? 1 : null).Content.ReadAsStringAsync().GetAwaiter().GetResult();
                fx.Handler.Respond = (req, _) => Task.FromResult(req.Provider == kind && req.Stage == "open"
                    ? new(HttpStatusCode.OK) { Content = new BrokenContent(Text(req), stream ? "text/event-stream" : "application/json") } : SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
                var run = fx.Council.RunDetailedAsync(consent with { Accepted = true }).GetAwaiter().GetResult();
                int sent = fx.Handler.Seen.Count(r => r.Provider == kind && r.Stage == "open");
                var row = fx.Store.Audit.First(r => r.ProviderKind == kind);
                double open = run.Report.Facts.Single(f => f.Kind == "terminal").Data.GetProperty("mayBeBilledDollars").GetDouble();
                if (sent != 1 || run.Outcome != CouncilOutcome.SourceComplete) wrong.Add($"{kind}, {name}: {sent} requests, {run.Outcome}");
                else if (row.SettledDollars != null || row.ReservedDollars is not > 0 || open < (double)row.ReservedDollars - 0.001)
                    wrong.Add($"{kind}, {name}: settled {row.SettledDollars}, set aside {row.ReservedDollars}, may be billed {open}");
            }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));
    }

    private static void DroppedBehindItsAnswer()
    {
        var wrong = new List<string>();
        foreach (var kind in new[] { A, O, G, X })
            foreach (bool stream in new[] { true, false })
            {
                var fx = new Fixture(FourSettings(), [A, O, G, X]);
                var consent = NativeConsent(fx);
                using var arrived = new ManualResetEventSlim();
                string Body(Request req) => stream ? WireStream(WireOf(kind), WireOf(kind).Whole, Counts(WireOf(kind), 7, TrueCounts), text: Envelope(req, consent.Packet.PacketBlake3))
                    : Used(req, consent.Packet.PacketBlake3, 900, 400).Content.ReadAsStringAsync().GetAwaiter().GetResult();
                fx.Handler.Respond = (req, _) =>
                {
                    if (req.Provider != kind || req.Stage != "open") return Task.FromResult(SourceReply(req, consent.Packet.PacketBlake3, "A view.", ""));
                    arrived.Set();
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new EndlessContent(Body(req), stream ? "text/event-stream" : "application/json") });
                };
                var running = fx.Council.RunDetailedAsync(consent with { Accepted = true });
                Require(arrived.Wait(TimeSpan.FromSeconds(20)), "Setup: no request went out.");
                Thread.Sleep(400);
                if (!fx.Council.TrySkipSeat(kind)) wrong.Add($"{kind}, {(stream ? "stream" : "body")}: Setup: the model could not be dropped");
                var run = running.GetAwaiter().GetResult();
                string seat = fx.SeatId(kind), name = $"{kind}, {(stream ? "stream" : "body")}";
                if (!run.Report.Facts.Any(f => f is { Kind: "model-answer", Stage: "open" } && f.Data.GetProperty("seat").GetString() == seat)) wrong.Add(name + ": the whole answer is lost");
                if (!fx.Handler.Seen.Any(r => r.Stage == "collaborate" && r.Provider != kind)) wrong.Add(name + ": the others did not go on");
                if (fx.Handler.Seen.Count(r => r.Provider == kind) != 1) wrong.Add(name + ": the dropped model got another request");
                if (!run.Report.Facts.Any(f => f.Kind == "seat-unavailable" && f.Data.GetProperty("seat").GetString() == seat)) wrong.Add(name + ": the record does not say that it was dropped");
                if (fx.Store.Audit.First(r => r.ProviderKind == kind) is not { Verdict: "shown", SettledDollars: null, ReservedDollars: > 0 }) wrong.Add(name + ": its amount was given back");
                WingCouncilReport.Read(run.Report.ToJsonBytes());
            }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));
    }

    /// <summary>A store on the disk, and what the next start reads from its record: the ledger, or the refusal.</summary>
    private sealed class DiskLedger : IDisposable
    {
        private readonly string dir = Path.Combine(AppContext.BaseDirectory, "council-ledger-" + Guid.NewGuid().ToString("N"));
        private readonly Fixture fx = new(FourSettings(), [A, O, G, X]);
        public AssistantSettingsStore Store { get; }
        public string Folder => Path.GetDirectoryName(Store.AuditPath)!;
        public DiskLedger()
        {
            Store = new(dir);
            Equal(true, Store.SaveSettingsAsync(FourSettings()).GetAwaiter().GetResult().Succeeded, "Setup: the settings were not saved.");
        }
        public static AssistantAuditEntry Row(string id, decimal? reserved, decimal? settled = null, string verdict = "reserved") => new(id, DateTimeOffset.UtcNow, AssistantArea.Setup,
            AssistantProposalKind.WingCouncilReview, A, "https://api.anthropic.com", "claude-fable-5-2", "hash", 100, "consented", verdict, null, null, null, null)
            { ReservedDollars = reserved, SettledDollars = settled, CouncilRun = "r1" };
        public string Line(AssistantAuditEntry row)
        {
            File.Delete(Store.AuditPath);
            Equal(true, Store.AppendAuditEntryAsync(row).GetAwaiter().GetResult(), "Setup: no row.");
            return File.ReadAllText(Store.AuditPath);
        }
        public void Write(string text) => File.WriteAllText(Store.AuditPath, text);
        /// <param name="preview">Through the whole preview, which takes seconds. Otherwise the reading alone, on which the preview stands.</param>
        public (CouncilLedger? Ledger, ContractError? Refusal) Next(bool preview = false)
        {
            var fresh = new AssistantSettingsStore(dir);
            try
            {
                if (!preview)
                {
                    var record = fresh.ReadLedgerRowsAsync().GetAwaiter().GetResult();
                    return (CouncilLedger.Of(record.OrRefuse()) with { SetAside = record.SetAside }, null);
                }
                var council = new MultiModelRigorCouncil(new AssistantService(fx.Keys, fresh, new ByokLlmTransport(fx.Handler)), fresh, Envelopes);
                return (council.PreviewAsync(Brief with { RawUserPrompt = "Round the tip." }, fx.Seats, A, 72, CouncilMode.NativeSource, default).GetAwaiter().GetResult().Earlier, null);
            }
            catch (ContractError e) { return (null, e); }
        }
        public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static void HalfWrittenLastLine()
    {
        using var disk = new DiskLedger();
        string first = disk.Line(DiskLedger.Row("a", 5.25m)), outcome = disk.Line(DiskLedger.Row("a", 5.25m, 1.5m, "shown")), cost = "\"reservedDollars\":5.25";
        var wrong = new List<string>();
        void Is(string name, string text, decimal total, bool said = true)
        {
            disk.Write(text);
            var (ledger, refusal) = disk.Next();
            if (ledger == null) { wrong.Add($"{name}: {refusal!.Code}"); return; }
            bool says = string.Join(' ', ledger.Lines).Contains("written only in part");
            if (ledger.Total != total) wrong.Add($"{name}: {ledger.Total} for {total}");
            if (says != said) wrong.Add($"{name}: the person {(says ? "was told" : "was not told")}");
            if (disk.Next().Ledger is not { } again || again.Total != total || string.Join(' ', again.Lines).Contains("written only in part")) wrong.Add($"{name}: the second start differs or says it again");
        }
        disk.Write(first + outcome[..90]);
        if (disk.Next(preview: true).Ledger is not { Total: 5.25m } shown || !string.Join(' ', shown.Lines).Contains("written only in part")) wrong.Add("the preview does not stand on the mended record and say so");
        // The outcome was cut: the request keeps all that it set aside.
        for (int cut = 1; cut < outcome.Length - 1; cut += 23) Is($"the outcome, cut at {cut}", first + outcome[..cut], 5.25m);
        Is("the outcome without its settled sum", first + outcome[..(outcome.IndexOf(",\"settled", StringComparison.Ordinal) + 1)], 5.25m);
        Is("zeros, as after a power cut", first + new string('\0', 40), 5.25m);
        Is("only the line end is missing", first + outcome[..^1], 1.5m, said: false);
        // The first row was cut: its amount counts when it stands there whole, and is never a part of itself.
        int amount = first.IndexOf(cost, StringComparison.Ordinal) + cost.Length;
        Is("the first row behind its amount", first[..(amount + 1)], 5.25m);
        Is("the first row inside its amount", first[..(amount - 1)], 0);
        // The next row stands on a line of its own, and the half line is kept.
        disk.Write(first + outcome[..90]);
        Equal(true, disk.Store.AppendAuditEntryAsync(DiskLedger.Row("b", 2, 1, "shown")).GetAwaiter().GetResult(), "No row could be written behind a half line.");
        var after = disk.Next().Ledger;
        if (after?.Total != 6.25m) wrong.Add($"a row behind a half line: {after?.Total.ToString() ?? "refused"}");
        if (!Directory.GetFiles(disk.Folder, "*torn*").Any(f => File.ReadAllText(f).Contains(outcome[..90], StringComparison.Ordinal))) wrong.Add("the half line is not kept");
        // A start that holds to a total reads the same record.
        disk.Write(first + outcome[..90]);
        using (var taken = disk.Store.TakeAllowanceAsync("t", 50, 10).GetAwaiter().GetResult())
            if (taken.Dollars != 4.75m) wrong.Add($"the start under a total holds {taken.Dollars}");
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));
    }

    private static void OtherDamage()
    {
        using var disk = new DiskLedger();
        string first = disk.Line(DiskLedger.Row("a", 5.25m)), outcome = disk.Line(DiskLedger.Row("a", 5.25m, 1.5m, "shown")), other = disk.Line(DiskLedger.Row("b", 2, 1, "shown"));
        var wrong = new List<string>();
        void Refuses(string name, string text, int line)
        {
            disk.Write(text);
            var (ledger, refusal) = disk.Next();
            if (refusal?.Code != "WING-COUNCIL-LEDGER-UNREADABLE") wrong.Add($"{name}: counted as {ledger?.Total}");
            else if (!refusal.Message.Contains(disk.Store.AuditPath, StringComparison.Ordinal) || !refusal.Message.Contains($"Line {line} ", StringComparison.Ordinal) || !refusal.Message.Contains("rename the file", StringComparison.Ordinal))
                wrong.Add($"{name}: it does not say where and what to do: {refusal.Message}");
            if (File.ReadAllText(disk.Store.AuditPath) != text) wrong.Add($"{name}: the record was changed");
        }
        void Counts(string name, string text, decimal total)
        {
            disk.Write(text);
            var (ledger, refusal) = disk.Next();
            if (ledger?.Total != total) wrong.Add($"{name}: {ledger?.Total.ToString() ?? refusal!.Code} for {total}");
        }
        disk.Write(first[..80] + "\n" + other);
        if (disk.Next(preview: true).Refusal?.Code != "WING-COUNCIL-LEDGER-UNREADABLE") wrong.Add("a preview stood on a damaged record");
        Refuses("a half line in the middle", first[..80] + "\n" + other, 1);
        // The daily count and the record agree on what is damaged, so that each refusal says where.
        disk.Write(other + "\n" + first);
        Equal(1, disk.Store.CountDailyRequestsUtcAsync(A, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-9))).GetAwaiter().GetResult() == 0 ? 1 : 0, "An empty line ended the daily count.");
        byte[] noText = Encoding.UTF8.GetBytes(other + first);
        noText[noText.AsSpan().IndexOf("claude"u8)] = 0xFF;
        File.WriteAllBytes(disk.Store.AuditPath, noText);
        if (disk.Next().Refusal is not { } at || !at.Message.Contains("Line 1 ", StringComparison.Ordinal)) wrong.Add("bytes that are no text are not named");
        Refuses("a damaged last line with its line end", other + first[..80] + "\n", 2);
        foreach (string bad in new[] { "\"5\"", "-1", "true", "1e999", "{}" })
        {
            string Broken(string line, string name, string value) => line.Replace($"\"{name}\":{value}", $"\"{name}\":{bad}", StringComparison.Ordinal);
            string noAmount = Broken(first, "reservedDollars", "5.25"), noSum = Broken(outcome, "settledDollars", "1.5");
            Require(noAmount != first && noSum != outcome, "Setup: no amount was replaced.");
            Refuses($"set aside {bad}", other + noAmount, 2);
            Refuses($"neither amount, {bad}", other + Broken(noSum, "reservedDollars", "5.25"), 2);
            Counts($"settled {bad}", first + noSum, 5.25m);
            Counts($"settled {bad} and its copy of what was set aside", first + Broken(noSum, "reservedDollars", "5.25"), 5.25m);
            Counts($"set aside {bad} and a good outcome", noAmount + outcome, 1.5m);
        }
        // The amounts of a running council are money too.
        disk.Write(first);
        string live = Path.Combine(disk.Folder, "council-live");
        using (disk.Store.TakeAllowanceAsync("one", 5, null).GetAwaiter().GetResult()) { }
        foreach (string amounts in new[] { "5;abc", "abc;10", "5" })
            using (var held = new FileStream(Path.Combine(live, "held.run"), FileMode.Create, FileAccess.ReadWrite, FileShare.Read))
            {
                held.Write(Encoding.UTF8.GetBytes(amounts));
                held.Flush(true);
                try
                {
                    using var taken = disk.Store.TakeAllowanceAsync("two", 5, null).GetAwaiter().GetResult();
                    wrong.Add($"a running council with '{amounts}': another one started");
                }
                catch (ContractError e) { if (e.Code != "ASSISTANT-IO") wrong.Add($"a running council with '{amounts}': {e.Code}"); }
            }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));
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
        string stop = CouncilDesignReview.CostLines(consent with { StopAtDollars = 20.004m })[^1];
        Require(stop.StartsWith("Never more than $20.01,", StringComparison.Ordinal), stop);
    }
}
