using System.Text.Json;

namespace CfdWorkbench.Core.Assistant;

/// <summary>Counts that a provider gives while it still writes. They are for the screen: no settlement takes this type.</summary>
public readonly record struct EarlyCounts(int? Input, int? Output, int? Thinking);

/// <summary>How far a reply has come in the one order of events that is written down for its wire.</summary>
internal enum LlmPlace
{
    Start, Writing,
    /// <summary>The end word is there, its counts are not.</summary>
    Ended,
    /// <summary>The closing counts are there, the last mark is not.</summary>
    Counted,
    /// <summary>Nothing may follow but the end of the connection.</summary>
    Closed,
    /// <summary>Something else came. There is no way back.</summary>
    Off
}

/// <summary>
/// One way to talk to a provider: what its counts are called, which of them have a price of their own, the one word with which it
/// says that a reply is whole, and the one order of events after which its cost is known. Everything that settles money or accepts
/// a reply reads this table and nothing else.
/// </summary>
public sealed class LlmWire
{
    private readonly string usageName, input, output, thinking, limitEnd;
    private readonly bool thinkingBeside;
    private readonly string[] unpriced;
    private readonly Func<LlmWire, LlmPlace, string?, JsonElement, LlmPlace> next;
    private readonly Func<JsonElement, string?> bodyEnd;

    /// <param name="limitEnd">The word for a reply that its length limit cut. It is no answer, but its counts are final.</param>
    /// <param name="input">A path into the usage object; a dot goes one level down.</param>
    /// <param name="thinkingBeside">The thinking is billed beside the output. Otherwise it is part of the output count.</param>
    /// <param name="next">Where an event leads, by its type. Each event that is not in the order leads to <see cref="LlmPlace.Off"/>.</param>
    /// <param name="bodyEnd">The end word of a reply that comes as one body.</param>
    /// <param name="unpriced">Counts that stand outside the input count and whose price the table does not know.</param>
    private LlmWire(string wholeEnd, string limitEnd, string usageName, string input, string output, string thinking, bool thinkingBeside,
        Func<LlmWire, LlmPlace, string?, JsonElement, LlmPlace> next, Func<JsonElement, string?> bodyEnd, params string[] unpriced)
    {
        (WholeEnd, this.limitEnd) = (wholeEnd, limitEnd);
        (this.usageName, this.input, this.output, this.thinking) = (usageName, input, output, thinking);
        (this.thinkingBeside, this.next, this.bodyEnd, this.unpriced) = (thinkingBeside, next, bodyEnd, unpriced);
    }

    /// <summary>The line without an event that ends a stream of chat completions.</summary>
    public const string DoneMark = "[DONE]";

    public string WholeEnd { get; }

    // Workbench sends no cache mark, so the two cache counts stay 0. If one is not, nobody here knows what it costs.
    public static LlmWire Anthropic { get; } = new("end_turn", "max_tokens", "usage", "input_tokens", "output_tokens", "output_tokens_details.thinking_tokens", false,
        NextOfAnthropic, body => Text(body, "stop_reason"), "cache_creation_input_tokens", "cache_read_input_tokens");
    public static LlmWire OpenAiResponses { get; } = new("completed", "incomplete", "usage", "input_tokens", "output_tokens", "output_tokens_details.reasoning_tokens", false,
        NextOfResponses, body => Text(body, "status"));
    public static LlmWire ChatCompletions { get; } = new("stop", "length", "usage", "prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens", false,
        NextOfChat, EndOfChatBody);
    public static LlmWire Xai { get; } = new("stop", "length", "usage", "prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens", true,
        NextOfChat, EndOfChatBody);
    public static LlmWire Gemini { get; } = new("STOP", "MAX_TOKENS", "usageMetadata", "promptTokenCount", "candidatesTokenCount", "thoughtsTokenCount", true,
        NextOfGemini, body => Only(body, "candidates") is { } candidate ? Text(candidate, "finishReason") : null, "toolUsePromptTokenCount");

    public static LlmWire For(AssistantProviderKind provider, bool openAiResponses) => provider switch
    {
        AssistantProviderKind.Anthropic => Anthropic,
        AssistantProviderKind.GoogleGemini => Gemini,
        AssistantProviderKind.XaiGrok => Xai,
        AssistantProviderKind.OpenAiCompatible => openAiResponses ? OpenAiResponses : ChatCompletions,
        _ => throw new ContractError(AssistantSettings.UnknownProviderCode)
    };

    /// <summary>The only end that makes an answer. A limit, a refusal, a pause, another provider's word and no word at all are not.</summary>
    public bool IsWhole(string? end) => string.Equals(end, WholeEnd, StringComparison.Ordinal);

    private bool HasFinalCounts(string? end) => IsWhole(end) || string.Equals(end, limitEnd, StringComparison.Ordinal);

    // message_start, content blocks, one message_delta with the end word and the counts, message_stop. A ping may stand between any two of them.
    private static LlmPlace NextOfAnthropic(LlmWire wire, LlmPlace at, string? type, JsonElement root) => (at, type) switch
    {
        (LlmPlace.Start, "message_start") => LlmPlace.Writing,
        (LlmPlace.Writing or LlmPlace.Counted, "ping") => at,
        (LlmPlace.Writing, "content_block_start" or "content_block_delta" or "content_block_stop") => LlmPlace.Writing,
        (LlmPlace.Writing, "message_delta") when root.TryGetProperty("delta", out var delta) && wire.HasFinalCounts(Text(delta, "stop_reason")) => LlmPlace.Counted,
        (LlmPlace.Counted, "message_stop") => LlmPlace.Closed,
        _ => LlmPlace.Off
    };

    // response.created, parts of the output, then response.completed or response.incomplete with that same word as its status and with the counts.
    private static LlmPlace NextOfResponses(LlmWire wire, LlmPlace at, string? type, JsonElement root) => (at, type) switch
    {
        (LlmPlace.Start, "response.created") => LlmPlace.Writing,
        (LlmPlace.Writing, "response.queued" or "response.in_progress" or "response.output_item.added" or "response.output_item.done" or
            "response.content_part.added" or "response.content_part.done" or "response.output_text.delta" or "response.output_text.done" or
            "response.output_text.annotation.added" or "response.reasoning_summary_part.added" or "response.reasoning_summary_part.done" or
            "response.reasoning_summary_text.delta" or "response.reasoning_summary_text.done" or "response.reasoning_text.delta" or
            "response.reasoning_text.done") => LlmPlace.Writing,
        (LlmPlace.Writing, "response.completed" or "response.incomplete") when root.TryGetProperty("response", out var response) &&
            Text(response, "status") is { } status && type == "response." + status && wire.HasFinalCounts(status) => LlmPlace.Closed,
        _ => LlmPlace.Off
    };

    // Chunks with one choice, the last of them with the end word. The counts stand in that one, in a chunk without a choice behind it, or alike in both. Then [DONE].
    private static LlmPlace NextOfChat(LlmWire wire, LlmPlace at, string? type, JsonElement root)
    {
        if (type != null) return at == LlmPlace.Counted && type == DoneMark ? LlmPlace.Closed : LlmPlace.Off;
        bool counts = wire.CountsOf(root) != null;
        if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() == 0)
            return counts && at is LlmPlace.Ended or LlmPlace.Counted ? LlmPlace.Counted : LlmPlace.Off;
        return at is LlmPlace.Start or LlmPlace.Writing ? WithChoice(wire, root, "choices", "finish_reason", counts ? LlmPlace.Counted : LlmPlace.Ended) : LlmPlace.Off;
    }

    // Chunks with one candidate, the last of them with the end word and the counts.
    private static LlmPlace NextOfGemini(LlmWire wire, LlmPlace at, string? type, JsonElement root) =>
        type == null && at is LlmPlace.Start or LlmPlace.Writing && !root.TryGetProperty("promptFeedback", out _)
            ? WithChoice(wire, root, "candidates", "finishReason", LlmPlace.Closed) : LlmPlace.Off;

    private static LlmPlace WithChoice(LlmWire wire, JsonElement root, string list, string end, LlmPlace ended) =>
        Only(root, list) is not { } choice ? LlmPlace.Off
        : !choice.TryGetProperty(end, out var word) || word.ValueKind == JsonValueKind.Null ? LlmPlace.Writing
        : wire.HasFinalCounts(Text(choice, end)) ? ended : LlmPlace.Off;

    private static string? EndOfChatBody(JsonElement body) => Only(body, "choices") is { } choice ? Text(choice, "finish_reason") : null;

    private static JsonElement? Only(JsonElement root, string list) => root.TryGetProperty(list, out var all) && all.ValueKind == JsonValueKind.Array &&
        all.GetArrayLength() == 1 && all[0].ValueKind == JsonValueKind.Object ? all[0] : null;

    private static string? Text(JsonElement root, string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var word) &&
        word.ValueKind == JsonValueKind.String ? word.GetString() : null;

    /// <summary>Where an event leads. One that names itself in two ways, or that holds an error, is in no order.</summary>
    internal LlmPlace Next(LlmPlace at, string eventName, JsonElement root)
    {
        string? type = Text(root, "type");
        return eventName.Length > 0 && eventName != type || type == DoneMark || HasError(root) ? LlmPlace.Off : next(this, at, type, root);
    }

    internal LlmPlace AfterDone(LlmPlace at) => next(this, at, DoneMark, default);

    /// <summary>A reply that comes as one body is its own closing event.</summary>
    internal LlmPlace AfterBody(JsonElement body) => HasFinalCounts(bodyEnd(body)) && !HasError(body) ? LlmPlace.Closed : LlmPlace.Off;

    private static bool HasError(JsonElement root) => root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null;

    /// <summary>What an event reports; null when it reports nothing. A field that should hold a count and does not makes it <c>Damaged</c>.</summary>
    internal (int? Input, int? Output, int? Thinking, bool Damaged)? CountsOf(JsonElement root)
    {
        var holder = root;
        // Anthropic opens with a message, and OpenAI puts a response into its events: the usage stands in there.
        foreach (string name in new[] { "message", "response" })
            if (root.TryGetProperty(name, out var inner) && inner.ValueKind == JsonValueKind.Object) holder = inner;
        if (!holder.TryGetProperty(usageName, out var usage) || usage.ValueKind == JsonValueKind.Null) return null;
        bool damaged = false;
        int? Count(string path)
        {
            var at = usage;
            foreach (string name in path.Split('.'))
            {
                if (at.ValueKind == JsonValueKind.Null) return null;
                if (at.ValueKind != JsonValueKind.Object) { damaged = true; return null; }
                if (!at.TryGetProperty(name, out at)) return null;
            }
            if (at.ValueKind == JsonValueKind.Null) return null;
            if (at.ValueKind == JsonValueKind.Number && at.TryGetInt32(out int count) && count >= 0) return count;
            damaged = true;
            return null;
        }
        var (i, o, t) = (Count(input), Count(output), Count(thinking));
        foreach (string name in unpriced) damaged |= Count(name) is > 0;
        return (i, o, t, damaged);
    }

    internal bool ThinkingBeside => thinkingBeside;
}

/// <summary>
/// The counts of one request, over all events of its reply, and the one place that says whether its cost is known: only when every
/// event, from the first to the end of the connection, was the next one in the order of its wire, the closing counts came once and
/// complete, and no count went down. Every other reply, known or unknown, has no usage here, so its reservation stands in full.
/// </summary>
public sealed class LlmTally(LlmWire wire)
{
    private int? input, output, thinking;
    private (int? Input, int? Output, int? Thinking, bool Damaged)? closing;
    private LlmPlace at = LlmPlace.Start;
    private int events;
    private string? left;
    private bool ended;

    /// <summary>The highest counts so far, for the screen.</summary>
    public EarlyCounts Highest => new(input, output, thinking);

    /// <summary>The usage of a finished request; null when nobody knows its cost.</summary>
    public ClosingUsage? Usage => ended && at == LlmPlace.Closed && closing is { Output: { } written } said
        ? new ClosingUsage(said.Input, written, said.Thinking, (long)written + (wire.ThinkingBeside ? said.Thinking!.Value : 0), input ?? 0) : null;

    /// <summary>Where the reply left the written order, without a word of the provider: so a real order that the table lacks can be found. Null when it did not.</summary>
    public string? LeftAt => left ?? (Usage == null ? $"the connection, after {at}" : null);

    /// <summary>Takes the next event of a stream.</summary>
    /// <param name="eventName">The name on its own line, or nothing.</param>
    public void Take(string eventName, JsonElement root) => Go(wire.Next(at, eventName, root), wire.CountsOf(root));

    public void TakeDone() => Go(wire.AfterDone(at), null);

    public void TakeBody(JsonElement body) => Go(wire.AfterBody(body), wire.CountsOf(body));

    /// <summary>A line arrived. Behind the last event nothing may, whatever it says.</summary>
    public void TakeLine() { if (at == LlmPlace.Closed) Move(LlmPlace.Off); }

    /// <summary>The connection ended as it should.</summary>
    public void EndInOrder() => ended = true;

    private void Go(LlmPlace to, (int? Input, int? Output, int? Thinking, bool Damaged)? counts)
    {
        bool closes = at < LlmPlace.Counted && to is LlmPlace.Counted or LlmPlace.Closed;
        if (closes && (counts is not { Output: not null } last || wire.ThinkingBeside && last.Thinking == null)) to = LlmPlace.Off;
        if (counts is { } said)
        {
            bool mayCount = closes || to == LlmPlace.Writing || said == closing;
            if (!mayCount || said.Damaged || said.Input < input || said.Output < output || said.Thinking < thinking) to = LlmPlace.Off;
            if (closes) closing = said;
            input = Higher(input, said.Input);
            output = Higher(output, said.Output);
            thinking = Higher(thinking, said.Thinking);
        }
        events++;
        Move(to);
    }

    private void Move(LlmPlace to)
    {
        if (at == LlmPlace.Off) return;
        if (to == LlmPlace.Off) left = $"event {events}, after {at}";
        at = to;
    }

    private static int? Higher(int? a, int? b) => a is { } x && b is { } y ? Math.Max(x, y) : a ?? b;
}

/// <summary>What the events of one finished request reported. Only <see cref="LlmTally"/> makes it.</summary>
public sealed class ClosingUsage
{
    internal ClosingUsage(int? input, int output, int? thinking, long billedOutput, int inputSeen) =>
        (Input, Output, Thinking, BilledOutput, InputSeen) = (input, output, thinking, billedOutput, inputSeen);

    /// <summary>Null when the closing event leaves it out, which the interface of Anthropic allows.</summary>
    public int? Input { get; }
    public int Output { get; }
    public int? Thinking { get; }
    /// <summary>All that is billed as output, thinking included.</summary>
    public long BilledOutput { get; }
    /// <summary>The highest input count of any event; 0 when none gave one.</summary>
    public int InputSeen { get; }
}

/// <summary>
/// The cost with which a reservation ends. It is never below the true cost by the list prices: the output is what the closing event
/// reported, and an input count that the event leaves out is the highest that this request can have.
/// </summary>
public sealed class CouncilSettlement
{
    private CouncilSettlement(decimal dollars, bool isAtMost) => (Dollars, IsAtMost) = (dollars, isAtMost);

    public decimal Dollars { get; }
    /// <summary>The output is measured, the input is a bound: the cost is "at most" these dollars.</summary>
    public bool IsAtMost { get; }

    /// <summary>Null: the cost is not known, or it is above what was set aside. Then the reservation stands in full.</summary>
    /// <param name="textBytes">The size of the request text, as the reservation counted it.</param>
    /// <param name="reserved">What was set aside for the request; null when nothing was.</param>
    public static CouncilSettlement? Of(string modelId, ClosingUsage? usage, int textBytes, decimal? reserved)
    {
        if (usage == null || CouncilModelTable.Find(modelId) is not { } row) return null;
        decimal dollars = row.Price(usage.Input ?? Math.Max(CouncilModelTable.HighestInput(textBytes), usage.InputSeen), usage.BilledOutput);
        return dollars > reserved ? null : new(dollars, usage.Input == null);
    }
}
