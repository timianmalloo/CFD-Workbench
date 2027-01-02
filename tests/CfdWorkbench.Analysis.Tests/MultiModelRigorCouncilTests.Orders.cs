using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Persistence.Assistant;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Money and waits as rules over generated courses of a reply, not as a list of the orders that somebody found. A letter is one event:
/// S opening, T text, P a part without text, E end word with counts, e end word without, L length limit with counts, U counts alone,
/// N end word with a negative count, M message_stop, D [DONE], R the closing event of another format, X an unknown event, Z an error,
/// B a refused prompt, d an event called error that holds [DONE], n such an event without data, Q the end word with counts, and with lower
/// ones in a second place. The stub is honest: it counts what it wrote so far. Everything but a count and a mark is work that it bills.
/// </summary>
internal static partial class MultiModelRigorCouncilTests
{
    private const string Letters = "STPEeLUNMDRXZBdnQ", Work = "TRXZB";

    private static void OrderChecks()
    {
        Check("CouncilOrder_Money_NoCourseCostsTooLittle", NoCourseCostsTooLittle);
        Check("CouncilOrder_Money_TheThreeOrdersOfTheSeventhRead", OrdersOfTheSeventhRead);
        Check("CouncilOrder_Money_TheOrdersOfTheEighthRead", OrdersOfTheEighthRead);
        Check("CouncilOrder_Money_AReplyOfAnotherFormatSettlesNothing", RepliesOfAnotherFormat);
        Check("CouncilOrder_Money_TheReservationCoversTheWorstReading", ReservationCoversTheWorst);
        Check("CouncilOrder_Ledger_TheLineOfTheSeventhRead", LineOfTheSeventhRead);
        Check("CouncilOrder_Ledger_AnAmountWithoutItsCountsIsDamage", AmountWithoutCounts);
        Check("CouncilOrder_Disk_ACostThatIsNotWrittenFreesNothing", CostThatIsNotWritten);
        Check("CouncilOrder_Money_TheUsualAnswerOfEachProviderSettles", UsualAnswersSettle);
        Check("CouncilOrder_Money_AKillAtAnyByteKeepsTheSum", KillAtAnyByte);
        Check("CouncilOrder_Ledger_EveryFieldByEveryDamage", EveryFieldByEveryDamage);
        Check("CouncilOrder_Waits_EveryWaitEndsOrCanBeDropped", EveryWaitEnds);
        Check("CouncilOrder_Waits_EveryModelOfEveryRunCanBeDropped", EveryModelOfEveryRun);
    }

    /// <summary>
    /// The judge. It is written by hand from the pages of the providers (2027-01-01) and takes nothing from the product: the order of each
    /// format, the prices of a million tokens below the long prompt, and how far an output limit holds the provider back.
    /// </summary>
    /// <param name="Order">The counts stand once at the end. Counts that come again are in no order.</param>
    /// <param name="Limits">The output limits that a council sends; 0 is none.</param>
    /// <param name="Reasoning">0: the limit counts the reasoning. Otherwise the most reasoning beside it.</param>
    private sealed record Page(string Format, Regex Order, decimal Input, decimal Output, int[] Limits, int Unset = 0, int Reasoning = 0)
    {
        /// <summary>What the provider writes when the course asks it for <paramref name="wanted"/> tokens, and as much reasoning where that is counted apart.</summary>
        public (int Written, int Thinking) Write(Wire wire, int wanted, int limit) => Reasoning > 0 ? (Math.Min(wanted, limit == 0 ? Unset : limit), Math.Min(wanted, Reasoning))
            : Math.Min(wanted, wire.Beside ? limit / 2 : limit) is var written ? (written, written) : default;

        public decimal Cost(Wire wire, int written, int thinking) => (900 * Input + ((long)written + (wire.Beside ? thinking : 0)) * Output) / 1_000_000m;
    }

    private static readonly Dictionary<string, Page> Pages = new()
    {
        ["Anthropic"] = new("messages", new("^S[TP]*[EL]P*M$"), 8, 40, [128_000]),
        ["OpenAI responses"] = new("responses", new("^S[TPU]*[EL]$"), 8, 40, [128_000]),
        ["chat completions"] = new("chat", new("^[STP]*([EL]|eU)D$"), 8, 40, [128_000]),
        ["xAI"] = new("chat", new("^[STP]*([EL]|eU)D$"), 2, 6, [0, 256_000], Unset: 128_000, Reasoning: 500_000),
        ["Gemini"] = new("generateContent", new("^[STP]*[EL]$"), 4, 20, [65_536])
    };

    private static string Usual(Wire wire) => wire.Name switch { "Anthropic" => "STEM", "OpenAI responses" => "STE", "Gemini" => "STE", _ => "STeUD" };

    /// <summary>One event as the provider of <paramref name="wire"/> would write it after <paramref name="written"/> tokens.</summary>
    private static string Event(Wire wire, char letter, int written, int thinking, string text)
    {
        JsonObject With(JsonObject frame, int? output = null)
        {
            frame[wire.UsageName] = Counts(wire, 7, [900, output ?? written, output ?? thinking]);
            return frame;
        }
        JsonObject Response(string type, JsonObject? response = null) => response == null ? new() { ["type"] = type } : new() { ["type"] = type, ["response"] = response };
        switch (letter)
        {
            case 'D': return "data: [DONE]\n\n";
            case 'd': return "event: error\ndata: [DONE]\n\n";
            case 'n': return "event: error\n\n";
            case 'Q':
                var end = JsonNode.Parse(Event(wire, 'E', written, thinking, text)["data: ".Length..])!.AsObject();
                var second = Counts(wire, 7, [1, 1, 1]);
                if (wire.Name == "OpenAI responses") end["usage"] = second;
                else end["response"] = new JsonObject { ["usage"] = second };
                return Frame(end);
            case 'M': return Frame(new() { ["type"] = "message_stop" });
            case 'X': return Frame(new() { ["type"] = "news", ["note"] = 1 });
            case 'Z': return "event: error\n" + Frame(new() { ["type"] = "error", ["error"] = new JsonObject { ["type"] = "overloaded_error", ["message"] = "x" } });
            case 'B': return Frame(new() { ["promptFeedback"] = new JsonObject { ["blockReason"] = "SAFETY" } });
            case 'R': return Frame(wire.Name == "OpenAI responses"
                ? new() { ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["delta"] = new JsonObject(), ["finish_reason"] = "stop" }) } : Response("response.completed"));
        }
        JsonObject frame;
        switch (wire.Name)
        {
            case "Anthropic":
                JsonObject Delta(string? reason) => new() { ["type"] = "message_delta", ["delta"] = new JsonObject { ["stop_reason"] = reason } };
                frame = letter switch
                {
                    'S' => new() { ["type"] = "message_start", ["message"] = With([]) },
                    'T' => new() { ["type"] = "content_block_delta", ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = text } },
                    'P' => new() { ["type"] = "ping" },
                    'e' => Delta("end_turn"), 'L' => With(Delta("max_tokens")), 'U' => With(Delta(null)), 'N' => With(Delta("end_turn"), -5), _ => With(Delta("end_turn"))
                };
                break;
            case "OpenAI responses":
                JsonObject Whole(string status) => new() { ["status"] = status, ["output"] = new JsonArray(new JsonObject { ["type"] = "message", ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = text }) }) };
                frame = letter switch
                {
                    'S' => Response("response.created", new() { ["status"] = "in_progress", ["usage"] = null }),
                    'T' => new() { ["type"] = "response.output_text.delta", ["delta"] = text },
                    'P' => Response("response.in_progress"), 'U' => Response("response.in_progress", With([])),
                    'e' => Response("response.completed", Whole("completed")), 'L' => Response("response.incomplete", With(Whole("incomplete"))),
                    'N' => Response("response.completed", With(Whole("completed"), -5)), _ => Response("response.completed", With(Whole("completed")))
                };
                break;
            case "Gemini":
                JsonObject Candidate(string? content, string? reason)
                {
                    var one = new JsonObject { ["index"] = 0 };
                    if (content != null) one["content"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = content }) };
                    if (reason != null) one["finishReason"] = reason;
                    return new() { ["candidates"] = new JsonArray(one) };
                }
                frame = letter switch
                {
                    'S' => With(Candidate("", null)), 'T' => Candidate(text, null), 'P' => Candidate(null, null), 'U' => With([]),
                    'e' => Candidate(null, "STOP"), 'L' => With(Candidate(null, "MAX_TOKENS")), 'N' => With(Candidate(null, "STOP"), -5), _ => With(Candidate(null, "STOP"))
                };
                break;
            default:
                JsonObject Chunk(string? content, string? reason) => new() { ["choices"] = new JsonArray(new JsonObject
                    { ["index"] = 0, ["delta"] = content == null ? new JsonObject() : new JsonObject { ["content"] = content }, ["finish_reason"] = reason }), ["usage"] = null };
                frame = letter switch
                {
                    'S' => Chunk("", null), 'T' => Chunk(text, null), 'P' => Chunk(null, null), 'U' => With(new() { ["choices"] = new JsonArray() }),
                    'e' => Chunk(null, "stop"), 'L' => With(Chunk(null, "length")), 'N' => With(Chunk(null, "stop"), -5), _ => With(Chunk(null, "stop"))
                };
                break;
        }
        return Frame(frame);
    }

    /// <param name="work">The tokens that each piece of work asks for.</param>
    private static string CourseOf(Wire wire, string letters, out decimal cost, string text = WireText, int work = 1_000, int limit = 1_000_000)
    {
        var stream = new StringBuilder();
        int wanted = 0;
        (int Written, int Thinking) done = default;
        foreach (char letter in letters)
        {
            if (Work.Contains(letter)) wanted += work;
            done = Pages[wire.Name].Write(wire, wanted, limit);
            stream.Append(Event(wire, letter, done.Written, done.Thinking, text));
        }
        cost = Pages[wire.Name].Cost(wire, done.Written, done.Thinking);
        return stream.ToString();
    }

    /// <summary>Every course up to <paramref name="length"/> events, and every course that is one or two changes away from the usual one.</summary>
    private static HashSet<string> Courses(Wire wire, int length)
    {
        HashSet<string> all = [""];
        var last = all.ToList();
        for (int i = 0; i < length; i++)
        {
            last = [.. last.SelectMany(s => Letters.Select(c => s + c))];
            all.UnionWith(last);
        }
        static IEnumerable<string> Changed(string s) => Enumerable.Range(0, s.Length + 1).SelectMany(i => Letters.Select(c => s.Insert(i, c.ToString())))
            .Concat(Enumerable.Range(0, s.Length).SelectMany(i => Letters.Select(c => s[..i] + c + s[(i + 1)..]).Append(s.Remove(i, 1))));
        string[] once = [.. Changed(Usual(wire))];
        all.UnionWith(once);
        all.UnionWith(once.SelectMany(Changed));
        return all;
    }

    private sealed class FixedHandler : HttpMessageHandler
    {
        public string Reply = "";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Reply, Encoding.UTF8, "text/event-stream") });
    }

    private static void NoCourseCostsTooLittle()
    {
        var payload = PromptRedactor.RedactPayload("Respond with valid JSON.", "Return {\"ok\":true} as JSON.", [], RedactionContext.Empty);
        int tried = 0, settledAll = 0, tooLittle = 0, above = 0, unwritten = 0, kept = 0;
        var wrong = new List<string>();
        var gate = new object();
        // Four pieces of work pass every limit, so the stub also stops where its provider would.
        const int work = 40_000;
        foreach (var (wire, limit) in Wires.SelectMany(w => Pages[w.Name].Limits.Select(l => (w, l))))
        {
            decimal reserved = CouncilModelTable.HighestRequest(wire.Model, 1_000, limit)!.Value;
            Parallel.ForEach(Courses(wire, 3), new ParallelOptions { MaxDegreeOfParallelism = 4 }, () =>
            {
                var handler = new FixedHandler();
                return (handler, new ByokLlmTransport(handler));
            }, (letters, _, own) =>
            {
                own.handler.Reply = CourseOf(wire, letters, out decimal cost, work: work, limit: limit);
                var reply = own.Item2.SendAsync(new LlmTransportRequest(wire.Kind, wire.Url, wire.Model, WireKey, payload, limit, 0) { PreferStreaming = true }).GetAwaiter().GetResult();
                decimal? settled = Settled(wire, reply, 1_000, reserved).Dollars;
                decimal spent = settled ?? reserved;
                bool isWritten = Pages[wire.Name].Order.IsMatch(letters);
                string fault = "";
                lock (gate)
                {
                    tried++;
                    if (settled != null) settledAll++;
                    if (spent < cost) { tooLittle++; fault += $" counts {spent} for {cost};"; }
                    if (spent > reserved) { above++; fault += $" counts {spent} above {reserved};"; }
                    if (settled != null && !isWritten) { unwritten++; fault += " settles in an order that is not written down;"; }
                    if (settled == null && isWritten) { kept++; fault += " does not settle;"; }
                    if (fault.Length > 0) wrong.Add($"{wire.Name} {letters}:{fault}");
                }
                return own;
            }, own => own.Item2.Dispose());
        }
        string sums = $"{tried} courses, {settledAll} settle. Too little: {tooLittle}. Above the reservation: {above}. In an order that is not written down: {unwritten}. Usual but not settled: {kept}.";
        Console.WriteLine("INFO CouncilOrder " + sums);
        Require(wrong.Count == 0, sums + "\n" + string.Join("\n", wrong.OrderBy(w => w.Length).Take(25)));
    }

    private static void OrdersOfTheSeventhRead()
    {
        Wire chat = Wires.Single(w => w.Name == "chat completions"), gemini = WireOf(G);
        string blocked = CourseOf(gemini, "ST", out _) + Frame(new() { ["promptFeedback"] = new JsonObject { ["blockReason"] = "SAFETY" }, ["usageMetadata"] = Counts(gemini, 7, [900, 1_000, 1_000]) });
        var wrong = new List<string>();
        foreach (var (name, wire, stream, left) in new[]
        {
            ("the closing event of another format in place of [DONE]", chat, CourseOf(chat, "STeUR", out _), "event 5, after Counted"),
            ("a refused prompt with counts and no finish reason", gemini, blocked, "event 3, after Writing"),
            ("more text and a second end without counts", gemini, CourseOf(gemini, "STETe", out _), "event 3, after Closed"),
            ("no [DONE]", chat, CourseOf(chat, "STeU", out _), "the connection, after Counted")
        })
        {
            var reply = SendWire(wire, stream, stream: true).Reply;
            if (Settled(wire, reply, 1_000).Dollars is { } dollars) wrong.Add($"{name}: settles {dollars}");
            if (reply.OrderLeftAt != left) wrong.Add($"{name}: left at {reply.OrderLeftAt ?? "nothing"}");
        }
        Require(wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void OrdersOfTheEighthRead()
    {
        Wire chat = Wires.Single(w => w.Name == "chat completions");
        var wrong = new List<string>();
        foreach (var (name, wire, letters) in new[] { ("[DONE] inside an error event", chat, "SEd"), ("an error event without data", chat, "SEnD"), ("counts that come again", chat, "SEUD") }
            .Concat(Wires.Select(w => ("lower counts in a second place", w, Usual(w).Replace("eU", "E").Replace('E', 'Q')))))
        {
            var reply = SendWire(wire, CourseOf(wire, letters, out _), stream: true).Reply;
            if (Settled(wire, reply, 1_000).Dollars is { } dollars) wrong.Add($"{wire.Name}, {name}: settles {dollars}");
        }
        Require(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>A whole reply, as a stream and as a body, to a request of every other format.</summary>
    private static void RepliesOfAnotherFormat()
    {
        int tried = 0;
        var wrong = new List<string>();
        foreach (var asked in Wires)
            foreach (var came in Wires.Where(w => Pages[w.Name].Format != Pages[asked.Name].Format))
                foreach (bool stream in new[] { true, false })
                {
                    tried++;
                    string text = stream ? CourseOf(came, Usual(came), out _) : WireBody(came, came.Whole, Counts(came, 7, TrueCounts));
                    if (Settled(asked, SendWire(asked, text, stream).Reply, 1_000).Dollars is { } dollars) wrong.Add($"{came.Name} to {asked.Name}, {(stream ? "stream" : "body")}: settles {dollars}");
                }
        // A body that holds two formats at once is of none.
        foreach (var wire in Wires)
        {
            tried++;
            var body = JsonNode.Parse(WireBody(wire, wire.Whole, Counts(wire, 7, TrueCounts)))!.AsObject();
            body["response"] = new JsonObject { ["usage"] = Counts(wire, 7, [1, 1, 1]) };
            if (Settled(wire, SendWire(wire, body.ToJsonString(), stream: false).Reply, 1_000).Dollars is { } dollars) wrong.Add($"{wire.Name}, a second usage in the body: settles {dollars}");
        }
        Console.WriteLine($"INFO CouncilOrder {tried} replies of another format, {wrong.Count} settle.");
        Require(wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void ReservationCoversTheWorst()
    {
        var wrong = new List<string>();
        foreach (var wire in Wires)
            foreach (int limit in Pages[wire.Name].Limits)
            {
                var (written, thinking) = Pages[wire.Name].Write(wire, int.MaxValue, limit);
                decimal cost = Pages[wire.Name].Cost(wire, written, thinking), reserved = CouncilModelTable.HighestRequest(wire.Model, 1_000, limit)!.Value;
                Console.WriteLine($"INFO CouncilOrder {wire.Name}, limit {limit}: {reserved} set aside, {cost} possible");
                if (reserved < cost) wrong.Add($"{wire.Name}, limit {limit}: {reserved} set aside, {cost} possible");
            }
        Require(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>An outcome that frees a part of its reservation proves the amount with its own counts.</summary>
    private static void AmountWithoutCounts()
    {
        using var disk = new DiskLedger();
        string first = disk.Line(DiskLedger.Row("a", 5.25m)), outcome = disk.Line(DiskLedger.Row("a", 5.25m, 1.5m, "shown"));
        var wrong = new List<string>();
        void Refuses(string name, Action<JsonObject> damage)
        {
            var row = JsonNode.Parse(outcome)!.AsObject();
            damage(row);
            disk.Write(first + row.ToJsonString() + "\n");
            if (disk.Next().Ledger is { } ledger) wrong.Add($"{name}: counts {ledger.Total}");
        }
        Refuses("nothing settled and no counts", r => { r["settledDollars"] = 0; r["usageInputTokens"] = r["usageOutputTokens"] = null; });
        Refuses("nothing settled", r => r["settledDollars"] = 0);
        Refuses("no output count", r => r["usageOutputTokens"] = null);
        Refuses("no input count", r => r["usageInputTokens"] = null);
        Refuses("a lower output count", r => r["usageOutputTokens"] = 1);
        Refuses("thinking left out where it is billed apart", r => { r["providerKind"] = "XaiGrok"; r["modelId"] = "grok-4.7"; r["settledDollars"] = 0.225; });
        // Rows from before the reservations: two counts that no 32-bit sum holds.
        foreach (var (kind, model, price) in new[] { (G, "gemini-4-carbon", 20m), (X, "grok-4.7", 6m) })
        {
            var old = DiskLedger.Row("o", null, null, "shown") with { ProviderKind = kind, ModelId = model, CouncilRun = null, UsageInputTokens = 0, UsageOutputTokens = 2_000_000_000, UsageThoughtsTokens = 2_000_000_000 };
            if (CouncilLedger.Of([old]).Total != 4_000 * price) wrong.Add($"{kind}: two large counts are {CouncilLedger.Of([old]).Total}");
        }
        Require(wrong.Count == 0, $"{wrong.Count} wrong: " + string.Join("; ", wrong));
    }

    /// <summary>A real store whose disk is full while the outcomes of the first round are written, and has space again behind it.</summary>
    private sealed class FullDisk(AssistantSettingsStore store, int refused) : IAssistantSettingsStore
    {
        private int left = refused;
        public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default) =>
            Interlocked.Decrement(ref left) >= 0 ? Task.FromResult(false) : store.AppendAuditEntryAsync(entry, ct);
        public Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default) => store.LoadSettingsAsync(ct);
        public Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default) => store.SaveSettingsAsync(settings, ct);
        public Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default) => store.ReadAuditEntriesAsync(maxEntries, ct);
        public Task<AssistantLedgerRows> ReadLedgerRowsAsync(CancellationToken ct = default) => store.ReadLedgerRowsAsync(ct);
        public Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default) => store.CountDailyRequestsUtcAsync(utcDate, ct);
        public Task<int> CountDailyRequestsUtcAsync(AssistantProviderKind provider, DateOnly utcDate, CancellationToken ct = default) => store.CountDailyRequestsUtcAsync(provider, utcDate, ct);
        public Task<CouncilAllowance> TakeAllowanceAsync(string run, decimal? stop, decimal? total, CancellationToken ct = default) => store.TakeAllowanceAsync(run, stop, total, ct);
        public Task<bool> ReserveRequestCreditAsync(AssistantAuditEntry attempt, int cap, CancellationToken ct = default) => store.ReserveRequestCreditAsync(attempt, cap, ct);
    }

    private static void CostThatIsNotWritten()
    {
        const decimal limit = 30;
        var wrong = new List<string>();
        foreach (int refused in new[] { 0, 1, 4, 100 })
        {
            using var disk = new DiskLedger();
            var full = new FullDisk(disk.Store, refused);
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var council = new MultiModelRigorCouncil(new AssistantService(fx.Keys, full, new ByokLlmTransport(fx.Handler)), full, Envelopes);
            var consent = council.PreviewAsync(Brief with { RawUserPrompt = "Round the tip." }, fx.Seats, A, 72, CouncilMode.NativeSource, default).GetAwaiter().GetResult();
            decimal highest = 0;
            var gate = new object();
            fx.Handler.Respond = (req, _) =>
            {
                lock (gate)
                {
                    highest = Math.Max(highest, disk.Next().Ledger!.Total);
                    var wire = req.Provider == O ? Wires.Single(w => w.Name == "chat completions") : WireOf(req.Provider);
                    return Task.FromResult(Stream(CourseOf(wire, Usual(wire), out decimal _, Envelope(req, consent.Packet.PacketBlake3))));
                }
            };
            var run = council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = limit }).GetAwaiter().GetResult();
            decimal after = disk.Next().Ledger!.Total;
            var end = run.Report.Facts.Last(f => f.Kind == "terminal").Data;
            decimal inMemory = end.GetProperty("measuredDollars").GetDecimal() + end.GetProperty("mayBeBilledDollars").GetDecimal();
            if (Math.Max(highest, after) > limit) wrong.Add($"{refused} refused: the record holds {Math.Max(highest, after)} of {limit}");
            if (Math.Abs(inMemory - after) > 0.001m) wrong.Add($"{refused} refused: {inMemory} in the run, {after} on the disk");
            int told = CouncilDesignReview.Events(run.Report).Count(l => l.Contains("could not write the cost of this request", StringComparison.Ordinal));
            if (refused <= 4 ? told != refused : told == 0) wrong.Add($"{refused} refused: the person is told of {told}");
        }
        Require(wrong.Count == 0, string.Join("; ", wrong));
    }

    private static void LineOfTheSeventhRead()
    {
        using var disk = new DiskLedger();
        disk.Write(disk.Line(DiskLedger.Row("a", 5.25m)).Replace("\"reservedDollars\":5.25", "\"reservedDollars\":null", StringComparison.Ordinal));
        var (ledger, refusal) = disk.Next();
        Require(refusal?.Message.Contains("Line 1 ", StringComparison.Ordinal) == true, $"An amount of null counts as {ledger?.Total}.");
    }

    /// <summary>The examples of the providers' own pages and the transcripts that this repository has. No raw stream of a live run is in it.</summary>
    private static void UsualAnswersSettle()
    {
        Wire By(string name) => Wires.Single(w => w.Name == name);
        const string chat = "{\"id\":\"g1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{";
        (Wire Wire, string Name, string Stream, int Input, int Output)[] rows =
        [
            (By("Anthropic"), "the page of the provider", "event: message_start\ndata: {\"type\": \"message_start\", \"message\": {\"id\": \"msg_1\", \"type\": \"message\", \"role\": \"assistant\", \"content\": [], \"stop_reason\": null, \"stop_sequence\": null, \"usage\": {\"input_tokens\": 25, \"output_tokens\": 1}}}\n\n" +
                "event: content_block_start\ndata: {\"type\": \"content_block_start\", \"index\": 0, \"content_block\": {\"type\": \"text\", \"text\": \"\"}}\n\nevent: ping\ndata: {\"type\": \"ping\"}\n\n" +
                "event: content_block_delta\ndata: {\"type\": \"content_block_delta\", \"index\": 0, \"delta\": {\"type\": \"text_delta\", \"text\": \"{}\"}}\n\nevent: content_block_stop\ndata: {\"type\": \"content_block_stop\", \"index\": 0}\n\n" +
                "event: message_delta\ndata: {\"type\": \"message_delta\", \"delta\": {\"stop_reason\": \"end_turn\", \"stop_sequence\":null}, \"usage\": {\"input_tokens\": 25, \"cache_creation_input_tokens\": 0, \"cache_read_input_tokens\": 0, \"output_tokens\": 15}}\n\n" +
                "event: message_stop\ndata: {\"type\": \"message_stop\"}\n\n", 25, 15),
            (By("OpenAI responses"), "thinking, then text", "event: response.created\ndata: {\"type\":\"response.created\",\"sequence_number\":0,\"response\":{\"id\":\"resp_1\",\"status\":\"in_progress\",\"error\":null,\"usage\":null}}\n\n" +
                "event: response.in_progress\ndata: {\"type\":\"response.in_progress\",\"sequence_number\":1,\"response\":{\"id\":\"resp_1\",\"status\":\"in_progress\",\"usage\":null}}\n\n" +
                string.Concat(new[] { "response.output_item.added", "response.reasoning_summary_part.added", "response.reasoning_summary_text.delta", "response.reasoning_summary_text.done", "response.reasoning_summary_part.done",
                    "response.output_item.done", "response.output_item.added", "response.content_part.added", "response.output_text.delta", "response.output_text.done", "response.content_part.done", "response.output_item.done" }
                    .Select(t => $"event: {t}\ndata: {{\"type\":\"{t}\",\"delta\":\"{{}}\"}}\n\n")) +
                "event: response.completed\ndata: {\"type\":\"response.completed\",\"response\":{\"id\":\"resp_1\",\"status\":\"completed\",\"error\":null,\"incomplete_details\":null,\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"{}\"}]}]," +
                "\"usage\":{\"input_tokens\":37,\"input_tokens_details\":{\"cached_tokens\":0},\"output_tokens\":11,\"output_tokens_details\":{\"reasoning_tokens\":4},\"total_tokens\":48}}}\n\n", 37, 11),
            (By("chat completions"), "counts behind the end word", $"data: {chat}\"role\":\"assistant\",\"content\":\"\"}},\"logprobs\":null,\"finish_reason\":null}}],\"usage\":null}}\n\ndata: {chat}\"content\":\"{{}}\"}},\"finish_reason\":null}}],\"usage\":null}}\n\n" +
                $"data: {chat}}},\"finish_reason\":\"stop\"}}],\"usage\":null}}\n\ndata: {{\"id\":\"g1\",\"choices\":[],\"usage\":{{\"prompt_tokens\":19,\"completion_tokens\":10,\"total_tokens\":29}}}}\n\ndata: [DONE]\n\n", 19, 10),
            (By("xAI"), "counts in every chunk", string.Concat(new[] { (1, "\"role\":\"assistant\",\"content\":\"{}\"}", ""), (5, "}", ",\"finish_reason\":\"stop\"") }.Select(c =>
                $"data: {chat}{c.Item2}{c.Item3}}}],\"usage\":{{\"prompt_tokens\":41,\"completion_tokens\":{c.Item1},\"completion_tokens_details\":{{\"reasoning_tokens\":34}}}}}}\n\n")) + "data: [DONE]\n\n", 41, 39),
            (By("Gemini"), "counts in every chunk", "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\"}],\"role\":\"model\"},\"index\":0}],\"usageMetadata\":{\"promptTokenCount\":120,\"candidatesTokenCount\":3,\"thoughtsTokenCount\":40},\"modelVersion\":\"m\"}\r\n\r\n" +
                "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"}\",\"thoughtSignature\":\"s\"}],\"role\":\"model\"},\"finishReason\":\"STOP\",\"index\":0}],\"usageMetadata\":{\"promptTokenCount\":120,\"candidatesTokenCount\":6,\"thoughtsTokenCount\":40},\"modelVersion\":\"m\"}\r\n\r\n", 120, 46)
        ];
        foreach (var (wire, name, stream, input, output) in rows)
        {
            var (reply, _, bytes) = SendWire(wire, stream, stream: true);
            Require(reply.Succeeded, $"{wire.Name}, {name}: {reply.ErrorCode}");
            Equal((decimal?)CouncilModelTable.Find(wire.Model)!.Price(input, output), Settled(wire, reply, bytes).Dollars, $"{wire.Name}, {name}");
        }
    }

    /// <summary>
    /// Whole councils whose replies take any course, on a real record. At every byte of that record the program may have died: the next
    /// start counts at least what the requests so far cost, and never more than the person's amount.
    /// </summary>
    private static void KillAtAnyByte()
    {
        int states = 0, low = 0, high = 0, refused = 0;
        var wrong = new List<string>();
        using var next = new DiskLedger();
        for (int seed = 1; seed <= 5; seed++)
        {
            var random = new Random(seed);
            decimal limit = 20 + random.Next(0, 20);
            var gate = new object();
            var costs = new List<(long From, decimal Dollars)>();
            using var disk = new DiskLedger();
            var fx = new Fixture(FourSettings(), [A, O, G, X]);
            var council = new MultiModelRigorCouncil(new AssistantService(fx.Keys, disk.Store, new ByokLlmTransport(fx.Handler)), disk.Store, Envelopes);
            var consent = council.PreviewAsync(Brief with { RawUserPrompt = "Round the tip." }, fx.Seats, A, 72, CouncilMode.NativeSource, default).GetAwaiter().GetResult();
            // The fixture's address is a local one, where OpenAI means chat completions.
            Wire WireHere(AssistantProviderKind kind) => kind == O ? Wires.Single(w => w.Name == "chat completions") : WireOf(kind);
            fx.Handler.Respond = (req, _) =>
            {
                lock (gate)
                {
                    var wire = WireHere(req.Provider);
                    string letters = Usual(wire);
                    for (int i = random.Next(3); i > 0; i--) letters = letters.Insert(random.Next(letters.Length + 1), Letters[random.Next(Letters.Length)].ToString());
                    string stream = CourseOf(wire, letters, out decimal cost, Envelope(req, consent.Packet.PacketBlake3));
                    costs.Add((new FileInfo(disk.Store.AuditPath).Length, cost));
                    return Task.FromResult(Stream(stream));
                }
            };
            council.RunDetailedAsync(consent with { Accepted = true, StopAtDollars = limit }).GetAwaiter().GetResult();
            Require(costs.Count >= 4, $"seed {seed}: Setup: nothing was sent.");
            byte[] record = File.ReadAllBytes(disk.Store.AuditPath);
            var cuts = Enumerable.Range(0, record.Length + 1).Where(i => i == record.Length || i % 331 == 0 || record[i] == '\n' || i > 0 && record[i - 1] == '\n');
            foreach (int cut in cuts)
            {
                File.WriteAllBytes(next.Store.AuditPath, record[..cut]);
                states++;
                decimal cost = costs.Where(c => c.From <= cut).Sum(c => c.Dollars);
                if (next.Next().Ledger is not { } ledger) { refused++; wrong.Add($"seed {seed}, byte {cut}: refused"); continue; }
                if (ledger.Total < cost) { low++; wrong.Add($"seed {seed}, byte {cut}: {ledger.Total} for {cost}"); }
                if (ledger.Total > limit) { high++; wrong.Add($"seed {seed}, byte {cut}: {ledger.Total} above {limit}"); }
            }
        }
        string sums = $"{states} kills. Too little: {low}. Above the amount: {high}. No start: {refused}.";
        Console.WriteLine("INFO CouncilOrder " + sums);
        Require(wrong.Count == 0, sums + "\n" + string.Join("\n", wrong.Take(20)));
    }

    private static void EveryFieldByEveryDamage()
    {
        using var disk = new DiskLedger();
        var plain = DiskLedger.Row("p", null, null, "shown") with { CouncilRun = null, ProposalKind = AssistantProposalKind.AnalysisExplanation };
        string first = disk.Line(DiskLedger.Row("a", 5.25m)), outcome = disk.Line(DiskLedger.Row("a", 5.25m, 1.5m, "shown")), other = disk.Line(plain);
        string[] words = ["requestId", "endpointOrigin", "modelId", "payloadSha256", "councilRun", "errorCode"];
        // What the store itself writes as null: a count, a time or a code that nobody gave, and a cost that is not known.
        static bool MayBeNull(string field) => field is "usageInputTokens" or "usageOutputTokens" or "usageThoughtsTokens" or "durationMs" or "errorCode" or "settledDollars";
        // A settled amount is nothing without the counts and the model that give it.
        static bool Proves(string field) => field is "usageInputTokens" or "usageOutputTokens" or "modelId";
        (string Name, Func<JsonNode?> Value)[] damages =
        [
            ("null", () => null), ("text", () => "text"), ("NaN", () => "NaN"), ("negative", () => -1), ("huge", () => JsonNode.Parse("1e30")), ("a huge number as text", () => "99999999999999"),
            ("nothing in quotes", () => ""), ("an object", () => new JsonObject())
        ];
        int cells = 0, broken = 0;
        var wrong = new List<string>();
        foreach (var (name, line, before, known) in new[] { ("the first row", first, "", 5.25m), ("the outcome", outcome, first, 1.5m), ("the outcome alone", outcome, "", 1.5m), ("a row without money", other, first, 5.25m) })
        {
            bool money = name != "a row without money";
            foreach (string field in JsonNode.Parse(line)!.AsObject().Select(p => p.Key).ToArray())
                foreach (var (damage, value) in damages.Prepend(("missing", () => null)))
                {
                    var row = JsonNode.Parse(line)!.AsObject();
                    if (damage == "missing") row.Remove(field);
                    else row[field] = value();
                    bool legal = !(name.StartsWith("the outcome") && Proves(field)) && (damage == "null" && (MayBeNull(field) || !money && field is "reservedDollars" or "settledDollars" or "councilRun") ||
                        words.Contains(field) && damage is "text" or "NaN" or "a huge number as text" && (money || field != "councilRun"));
                    string text = before + row.ToJsonString() + "\n";
                    disk.Write(text);
                    cells++;
                    var (ledger, refusal) = disk.Next();
                    string fault = ledger != null ? ledger.Total < known ? $"counts {ledger.Total} for {known}" : legal ? "" : "is taken as sound"
                        : legal ? "is refused" : refusal!.Message.Contains($"Line {(before.Length > 0 ? 2 : 1)} ") && refusal.Message.Contains(disk.Store.AuditPath) ? "" : "does not say where";
                    if (fault.Length == 0) continue;
                    broken++;
                    wrong.Add($"{name}, {field} {damage}: {fault}");
                }
        }
        Console.WriteLine($"INFO CouncilOrder {cells} damaged fields, {broken} wrong.");
        Require(broken == 0, $"{broken} of {cells} wrong:\n" + string.Join("\n", wrong.Take(40)));
        // A field that nobody knows may mean money.
        disk.Write(first.Replace("}", ",\"more\":1}", StringComparison.Ordinal));
        Require(disk.Next().Refusal != null, "A field that is not in the schema was passed over.");
        // The rows of the versions before the reservations still read.
        var old = JsonNode.Parse(other)!.AsObject();
        foreach (string later in new[] { "reservedDollars", "settledDollars", "settledIsAtMost", "councilRun", "usageThoughtsTokens" }) old.Remove(later);
        disk.Write(old.ToJsonString() + "\n" + first);
        Equal((decimal?)5.25m, disk.Next().Ledger?.Total, "A record of an earlier version is refused.");
        // A paid run does not start on a damaged line, and the store writes no row that it would refuse itself.
        disk.Write(first.Replace("5.25", "null", StringComparison.Ordinal));
        string code = "started";
        try { using var taken = disk.Store.TakeAllowanceAsync("t", 50, 100).GetAwaiter().GetResult(); }
        catch (CfdWorkbench.Core.ContractError e) { code = e.Code; }
        Equal("WING-COUNCIL-LEDGER-UNREADABLE", code);
        disk.Write(first);
        Equal(false, disk.Store.ReserveRequestCreditAsync(DiskLedger.Row("n", -1), 1_000).GetAwaiter().GetResult(), "A negative reservation was written.");
        Equal(first, File.ReadAllText(disk.Store.AuditPath));
    }

    private static void EveryWaitEnds()
    {
        var cells = new List<(string Name, bool Ends, Task<(LlmTransportResponse? Reply, bool Hung)> Course)>();
        foreach (var wire in Wires)
        {
            string ending = "EeLNDZ" + wire.Name switch { "Anthropic" => "M", "Gemini" => "B", "chat completions" => "R", _ => "" };
            var tails = Letters.Select(c => c.ToString()).ToList();
            foreach (string tail in tails.Concat(tails.SelectMany(t => Letters.Select(c => t + c))).Append(""))
            {
                string letters = "ST" + tail;
                cells.Add(($"{wire.Name} {letters}", tail.Any(ending.Contains), Silent(wire, CourseOf(wire, letters, out _))));
            }
        }
        // The person drops what still waits after a time that is long against the two seconds behind an end.
        static async Task<(LlmTransportResponse?, bool)> Silent(Wire wire, string stream)
        {
            using var person = new CancellationTokenSource();
            var payload = PromptRedactor.RedactPayload("Respond with valid JSON.", "Return {\"ok\":true} as JSON.", [], RedactionContext.Empty);
            using var handler = new ContentHandler(new EndlessContent(stream, "text/event-stream"));
            using var transport = new ByokLlmTransport(handler);
            var sending = transport.SendAsync(new LlmTransportRequest(wire.Kind, wire.Url, wire.Model, WireKey, payload, 1024, 0) { PreferStreaming = true }, person.Token);
            if (await Task.WhenAny(sending, Task.Delay(12_000)).ConfigureAwait(false) == sending) return (await sending.ConfigureAwait(false), false);
            person.Cancel();
            try { return (await sending.WaitAsync(TimeSpan.FromSeconds(12)).ConfigureAwait(false), true); }
            catch (OperationCanceledException) { return (null, false); }
            catch (TimeoutException) { return (null, true); }
        }
        var wrong = new List<string>();
        foreach (var (name, ends, course) in cells)
        {
            var (reply, hung) = course.GetAwaiter().GetResult();
            if (hung) wrong.Add(name + ": the person could not drop it");
            else if (ends && reply == null) wrong.Add(name + ": its end was there, and it waited for the person");
            else if (reply?.Usage != null) wrong.Add(name + ": its cost is final on an open connection");
        }
        Console.WriteLine($"INFO CouncilOrder {cells.Count} waits, {wrong.Count} wrong.");
        Require(wrong.Count == 0, $"{wrong.Count} of {cells.Count} wrong:\n" + string.Join("\n", wrong.Take(25)));
    }

    /// <summary>Three runs on one engine. The second ends while the first and the third wait for models that never say a word.</summary>
    private static void EveryModelOfEveryRun()
    {
        var fx = new Fixture(FourSettings(), [A, O, G, X]);
        CouncilBatchConsent[] consents = [.. Enumerable.Range(72, 3).Select(seed => fx.Council.PreviewAsync(Brief with { RawUserPrompt = $"Round the tip by {seed} percent." }, fx.Seats, A, seed,
            CouncilMode.NativeSource, default).GetAwaiter().GetResult())];
        int silent = 0;
        fx.Handler.Respond = async (req, ct) =>
        {
            int run = Array.FindIndex(consents, c => req.Text.Contains(c.Packet.PacketBlake3, StringComparison.Ordinal));
            if (run != 1) { Interlocked.Increment(ref silent); await Task.Delay(Timeout.Infinite, ct); }
            return SourceReply(req, consents[run].Packet.PacketBlake3, "A view.", "");
        };
        using var person = new CancellationTokenSource();
        Task<CouncilRunResult> Start(int i) => fx.Council.RunDetailedAsync(consents[i] with { Accepted = true }, null, person.Token);
        var first = Start(0);
        Require(SpinWait.SpinUntil(() => Volatile.Read(ref silent) == 4, TimeSpan.FromSeconds(20)), "Setup: the first run did not send.");
        Equal("SourceComplete", Start(1).GetAwaiter().GetResult().Outcome.ToString(), "Setup: the second run.");
        var third = Start(2);
        Require(SpinWait.SpinUntil(() => Volatile.Read(ref silent) == 8, TimeSpan.FromSeconds(20)), "Setup: the third run did not send.");
        var wrong = new List<string>();
        foreach (int i in new[] { 0, 2 })
            foreach (var kind in new[] { A, O, G, X })
                if (!Waiting(fx, consents[i]).Contains(kind) || !Drop(fx, consents[i], kind)) wrong.Add($"run {i + 1}, {kind}");
        if (Waiting(fx, consents[1]).Count > 0) wrong.Add("the run that ended still waits");
        bool ended = Task.WhenAll(first, third).Wait(TimeSpan.FromSeconds(20));
        person.Cancel();
        Require(wrong.Count == 0 && ended, $"{wrong.Count} of 8 models could not be dropped ({string.Join("; ", wrong)}), and the runs {(ended ? "ended" : "never ended")}.");
    }

    private static IReadOnlyList<AssistantProviderKind> Waiting(Fixture fx, CouncilBatchConsent run) => fx.Council.GetSkippableProviders(run.ConsentId);

    private static bool Drop(Fixture fx, CouncilBatchConsent run, AssistantProviderKind kind) => fx.Council.TrySkipSeat(run.ConsentId, kind);
}
