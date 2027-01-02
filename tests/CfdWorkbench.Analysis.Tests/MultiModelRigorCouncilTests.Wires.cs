using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Persistence.Assistant;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>What a reply cost and whether it is whole, over one table: each way to talk to a provider, each set of counts, each end.</summary>
internal static partial class MultiModelRigorCouncilTests
{
    private const string WireKey = "sk-wire-test-key-000000001";
    private const string WireText = "{\"ok\":true}";

    /// <param name="Fields">The names of the input, the output and the thinking count; a dot goes into an object.</param>
    /// <param name="Beside">The thinking is billed beside the output, not inside it.</param>
    private sealed record Wire(string Name, AssistantProviderKind Kind, string Url, string Model, string UsageName, string[] Fields, bool Beside, string Whole);

    private static readonly Wire[] Wires =
    [
        new("Anthropic", A, "https://api.anthropic.com", "claude-fable-5-2", "usage", ["input_tokens", "output_tokens", "output_tokens_details.thinking_tokens"], false, "end_turn"),
        new("OpenAI responses", O, "https://api.openai.com", "gpt-6.3-astra", "usage", ["input_tokens", "output_tokens", "output_tokens_details.reasoning_tokens"], false, "completed"),
        new("chat completions", O, "https://models.example.org/v1/chat/completions", "gpt-6.3-astra", "usage", ["prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens"], false, "stop"),
        new("xAI", X, "https://api.x.ai", "grok-4.7", "usage", ["prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens"], true, "stop"),
        new("Gemini", G, "https://generativelanguage.googleapis.com", "gemini-4-carbon", "usageMetadata", ["promptTokenCount", "candidatesTokenCount", "thoughtsTokenCount"], true, "STOP")
    ];

    private static readonly int[] TrueCounts = [900, 60_000, 40_000];

    private static JsonObject Counts(Wire wire, int subset, int[] counts)
    {
        var usage = new JsonObject();
        for (int i = 0; i < 3; i++)
        {
            if ((subset & 1 << i) == 0) continue;
            string[] path = wire.Fields[i].Split('.');
            if (path.Length == 1) usage[path[0]] = counts[i];
            else usage[path[0]] = new JsonObject { [path[1]] = counts[i] };
        }
        return usage;
    }

    private static string Frame(JsonObject frame) => "data: " + frame.ToJsonString() + "\n\n";

    /// <summary>A stream whose first event reports every count, all too small, and whose end carries <paramref name="closing"/>.</summary>
    /// <param name="later">The usage comes in an event of its own after the end, as chat completions do.</param>
    /// <param name="early">The counts of the first event.</param>
    private static string WireStream(Wire wire, string? reason, JsonObject? closing, bool later = false, string text = WireText, int[]? early = null)
    {
        var first = Counts(wire, 7, early ?? [1, 1, 1]);
        JsonObject With(JsonObject frame, JsonObject? usage) { if (usage != null) frame[wire.UsageName] = usage.DeepClone(); return frame; }
        switch (wire.Name)
        {
            case "Anthropic":
                return Frame(new() { ["type"] = "message_start", ["message"] = With([], first) }) +
                    Frame(new() { ["type"] = "content_block_delta", ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = text } }) +
                    Frame(With(new() { ["type"] = "message_delta", ["delta"] = new JsonObject { ["stop_reason"] = reason } }, closing)) + Frame(new() { ["type"] = "message_stop" });
            case "OpenAI responses":
            {
                string kind = reason is "incomplete" or "failed" ? reason : "completed";
                var body = With(new() { ["output"] = new JsonArray(new JsonObject { ["type"] = "message", ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = text }) }) }, closing);
                if (reason != null) body["status"] = reason;
                return Frame(new() { ["type"] = "response.created", ["response"] = With(new() { ["status"] = "in_progress" }, first) }) +
                    Frame(new() { ["type"] = "response.output_text.delta", ["delta"] = text }) + Frame(new() { ["type"] = "response." + kind, ["response"] = body });
            }
            case "Gemini":
                return Frame(With(new() { ["candidates"] = new JsonArray(new JsonObject { ["content"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) } }) }, first)) +
                    Frame(With(new() { ["candidates"] = new JsonArray(new JsonObject { ["finishReason"] = reason }) }, later ? null : closing)) + (later ? Frame(With([], closing)) : "");
            default:
                return Frame(With(new() { ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["delta"] = new JsonObject { ["content"] = text } }) }, first)) +
                    Frame(With(new() { ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["delta"] = new JsonObject(), ["finish_reason"] = reason }) }, later ? null : closing)) +
                    (later ? Frame(With(new() { ["choices"] = new JsonArray() }, closing)) : "") + "data: [DONE]\n\n";
        }
    }

    private static string WireBody(Wire wire, string? reason, JsonObject? usage)
    {
        JsonObject body = wire.Name switch
        {
            "Anthropic" => new() { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = WireText }), ["stop_reason"] = reason },
            "OpenAI responses" => new() { ["object"] = "response", ["status"] = reason, ["output"] = new JsonArray(new JsonObject { ["type"] = "message", ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = WireText }) }) },
            "Gemini" => new() { ["candidates"] = new JsonArray(new JsonObject { ["finishReason"] = reason, ["content"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = WireText }) } }) },
            _ => new() { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = WireText }, ["finish_reason"] = reason }) }
        };
        if (usage != null) body[wire.UsageName] = usage.DeepClone();
        return body.ToJsonString();
    }

    private sealed class WireHandler(string reply, bool stream) : HttpMessageHandler
    {
        public string Sent = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent = await request.Content!.ReadAsStringAsync(ct).ConfigureAwait(false);
            return new(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, stream ? "text/event-stream" : "application/json") };
        }
    }

    private static (LlmTransportResponse Reply, string Sent, int TextBytes) SendWire(Wire wire, string reply, bool stream)
    {
        var payload = PromptRedactor.RedactPayload("Respond with valid JSON.", "Return {\"ok\":true} as JSON.", [], RedactionContext.Empty);
        using var handler = new WireHandler(reply, stream);
        using var transport = new ByokLlmTransport(handler);
        var result = transport.SendAsync(new LlmTransportRequest(wire.Kind, wire.Url, wire.Model, WireKey, payload, 1024, 0)).GetAwaiter().GetResult();
        return (result, handler.Sent, Encoding.UTF8.GetByteCount(payload.CanonicalWirePreview));
    }

    /// <summary>What the purse gets back for a reply: dollars, or null when the reservation stands in full.</summary>
    private static (decimal? Dollars, bool InputIsBound) Settled(Wire wire, LlmTransportResponse reply, int textBytes, decimal? reserved = null) =>
        CouncilSettlement.Of(wire.Model, reply.Usage, textBytes, reserved) is { } s ? (s.Dollars, s.IsAtMost) : (null, false);

    private static void EverySubsetOfTheCounts()
    {
        var wrong = new List<string>();
        foreach (var wire in Wires)
        {
            decimal cost = CouncilModelTable.Find(wire.Model)!.Price(TrueCounts[0], TrueCounts[1] + (wire.Beside ? TrueCounts[2] : 0));
            for (int subset = 0; subset < 8; subset++)
                foreach (var (shape, stream) in new[] { ("stream", true), ("later", true), ("whole body", false) })
                {
                    var closing = Counts(wire, subset, TrueCounts);
                    string text = stream ? WireStream(wire, wire.Whole, closing, later: shape == "later") : WireBody(wire, wire.Whole, closing);
                    var (reply, _, bytes) = SendWire(wire, text, stream);
                    string where = $"{wire.Name}, {shape}, counts {Convert.ToString(subset, 2).PadLeft(3, '0')}";
                    if (!reply.Succeeded) { wrong.Add($"{where}: setup, {reply.ErrorCode}"); continue; }
                    var (dollars, bound) = Settled(wire, reply, bytes);
                    // Bit 1 is the output, bit 2 the thinking, which has a price of its own only when it stands beside the output.
                    bool output = (subset & 2) != 0 && (!wire.Beside || (subset & 4) != 0), input = (subset & 1) != 0;
                    // Gemini gives its counts with the end word. Behind it they stand in no order that is written down.
                    output &= shape != "later" || wire.Kind != G;
                    if (dollars < cost) wrong.Add($"{where}: settled {dollars} for a true cost of {cost}");
                    if ((dollars != null) != output) wrong.Add($"{where}: {(output ? "the counts were there and the reservation stands" : $"a missing count was settled with {dollars}")}");
                    if (output && input && dollars != cost) wrong.Add($"{where}: {dollars}, not the measured {cost}");
                    if (dollars != null && bound == input) wrong.Add($"{where}: it does not say rightly whether its input is measured or a bound");
                }
            // Input that is priced apart and has no price in the table: nobody knows the cost.
            if (wire.Kind != A) continue;
            foreach (string cache in new[] { "cache_creation_input_tokens", "cache_read_input_tokens" })
            {
                var closing = Counts(wire, 7, TrueCounts);
                closing[cache] = 5;
                var (reply, sent, bytes) = SendWire(wire, WireStream(wire, wire.Whole, closing), stream: true);
                if (Settled(wire, reply, bytes).Dollars != null) wrong.Add($"{wire.Name}: {cache} was left out of the cost");
                if (sent.Contains("cache_control", StringComparison.Ordinal)) wrong.Add("A cache mark is sent, and its price is not in the bound.");
            }
        }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));
    }

    private static void EveryEndOfEveryProvider()
    {
        string?[] ends = ["end_turn", "stop", "STOP", "completed", "stop_sequence", "max_tokens", "MAX_TOKENS", "length", "incomplete", "failed", "in_progress", "refusal", "content_filter",
            "SAFETY", "tool_use", "tool_calls", "pause_turn", "something new", "", null];
        var wrong = new List<string>();
        foreach (var wire in Wires)
            foreach (string? end in ends)
                foreach (bool stream in new[] { true, false })
                {
                    // The name of the closing event itself says "completed" when a response states no status.
                    if (end == null && stream && wire.Name == "OpenAI responses") continue;
                    var usage = Counts(wire, 7, TrueCounts);
                    var (reply, _, _) = SendWire(wire, stream ? WireStream(wire, end, usage) : WireBody(wire, end, usage), stream);
                    if (reply.Succeeded != (end == wire.Whole)) wrong.Add($"{wire.Name}, {(stream ? "stream" : "whole body")}, end '{end ?? "none"}': {(reply.Succeeded ? "whole" : reply.ErrorCode)}");
                }
        Require(wrong.Count == 0, $"{wrong.Count} wrong:\n" + string.Join("\n", wrong));
    }

    /// <summary>One length for both: what the store takes, the scrub removes.</summary>
    private static void AShortKeyIsNeverStored()
    {
        var store = new OsCredentialStore("cfdw-test-" + Guid.NewGuid().ToString("N") + "-");
        try
        {
            if (!store.IsSupported) return;
            Equal(false, store.WriteKey(A, "sk-1234").Succeeded, "The store took a key that the scrub leaves in the record.");
        }
        finally { store.DeleteKey(A); }
        const string shortest = "sk-12345";
        var fx = new Fixture();
        fx.Keys.WriteKey(O, shortest);
        fx.Disconfirm = (seat, _) => HonestReview(extra: user => seat != O ? [] :
            [new { findingId = "k1", candidateId = Ledger(user)[0].GetProperty("id").GetString(), dimension = "cavitation", severity = "Advisory", computeReceiptCitation = shortest, rationale = "The suction looks deep." }]);
        var run = fx.RunAsync().GetAwaiter().GetResult();
        Require(fx.Handler.Seen.Any(r => r.Stage == "disconfirm" && r.Reply.Contains(shortest)), "Setup: no reviewer wrote the key.");
        Require(!Encoding.UTF8.GetString(run.Report.ToJsonBytes()).Contains(shortest, StringComparison.Ordinal), "The shortest key that the store takes stands in the report.");
    }
}
