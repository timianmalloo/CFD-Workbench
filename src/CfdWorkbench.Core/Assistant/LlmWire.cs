using System.Text.Json;

namespace CfdWorkbench.Core.Assistant;

/// <summary>Counts that a provider gives while it still writes. They are for the screen: no settlement takes this type.</summary>
public readonly record struct EarlyCounts(int? Input, int? Output, int? Thinking);

/// <summary>
/// One way to talk to a provider: what its counts are called, which of them have a price of their own, and the one word with
/// which it says that a reply is whole, and the last mark that it sends. Everything that settles money or accepts a reply reads this table and nothing else.
/// </summary>
public sealed class LlmWire
{
    private readonly string usageName, input, output, thinking;
    private readonly bool thinkingBeside;
    private readonly string[] unpriced, lastMarks;

    /// <param name="input">A path into the usage object; a dot goes one level down.</param>
    /// <param name="thinkingBeside">The thinking is billed beside the output. Otherwise it is part of the output count.</param>
    /// <param name="lastMarks">The last thing that this provider sends; only then can an orderly close make a cost final. The mark of
    /// another provider is nothing here.</param>
    /// <param name="unpriced">Counts that stand outside the input count and whose price the table does not know.</param>
    private LlmWire(string wholeEnd, string[] lastMarks, string usageName, string input, string output, string thinking, bool thinkingBeside, params string[] unpriced)
    {
        WholeEnd = wholeEnd;
        this.lastMarks = lastMarks;
        (this.usageName, this.input, this.output, this.thinking) = (usageName, input, output, thinking);
        (this.thinkingBeside, this.unpriced) = (thinkingBeside, unpriced);
    }

    /// <summary>The line without an event that ends a stream of chat completions.</summary>
    public const string DoneMark = "[DONE]";
    /// <summary>Gemini has no mark of its own: the event with this field is its last but for counts.</summary>
    public const string FinishField = "finishReason";

    public string WholeEnd { get; }

    // Workbench sends no cache mark, so the two cache counts stay 0. If one is not, nobody here knows what it costs.
    public static LlmWire Anthropic { get; } = new("end_turn", ["message_stop"], "usage", "input_tokens", "output_tokens", "output_tokens_details.thinking_tokens", false,
        "cache_creation_input_tokens", "cache_read_input_tokens");
    public static LlmWire OpenAiResponses { get; } = new("completed", ["response.completed", "response.incomplete", "response.failed"], "usage", "input_tokens", "output_tokens", "output_tokens_details.reasoning_tokens", false);
    public static LlmWire ChatCompletions { get; } = new("stop", [DoneMark], "usage", "prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens", false);
    public static LlmWire Xai { get; } = new("stop", [DoneMark], "usage", "prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens", true);
    public static LlmWire Gemini { get; } = new("STOP", [FinishField], "usageMetadata", "promptTokenCount", "candidatesTokenCount", "thoughtsTokenCount", true, "toolUsePromptTokenCount");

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

    public bool IsLastMark(string word) => lastMarks.Contains(word, StringComparer.Ordinal);

    public bool HasUsage(JsonElement element) => Usage(element) != null;

    /// <summary>The usage of a reply that comes as one body: its only event is the closing one.</summary>
    /// <param name="endedInOrder">Nothing but the end of the body followed it.</param>
    public ClosingUsage? Close(JsonElement body, bool endedInOrder)
    {
        var tally = new LlmTally();
        tally.Close(this, body);
        if (endedInOrder) tally.EndInOrder();
        return tally.Usage;
    }

    /// <summary>What <paramref name="element"/> reports; null when it reports nothing.</summary>
    internal (int? Input, int? Output, int? Thinking, bool Unpriced)? Counts(JsonElement element) => Usage(element) is { } usage
        ? (Count(usage, input), Count(usage, output), Count(usage, thinking),
            unpriced.Any(name => usage.TryGetProperty(name, out var count) && count.ValueKind != JsonValueKind.Null && Count(usage, name) != 0)) : null;

    internal bool ThinkingBeside => thinkingBeside;

    private JsonElement? Usage(JsonElement element) => element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(usageName, out var usage) && usage.ValueKind == JsonValueKind.Object ? usage : null;

    private static int? Count(JsonElement usage, string path)
    {
        foreach (string name in path.Split('.'))
            if (usage.ValueKind != JsonValueKind.Object || !usage.TryGetProperty(name, out usage)) return null;
        return usage.ValueKind == JsonValueKind.Number && usage.TryGetInt32(out int count) && count >= 0 ? count : null;
    }
}

/// <summary>
/// The counts of one request, over all events of its reply. A count never goes down: of two events that disagree the higher one
/// stands, in whichever order they came, because the lower one would free money that may be spent.
/// This is the one place that says whether a cost is final: only when the connection ended in order after the provider's own last
/// mark, and with the closing counts complete. In every other case there is no usage, so the reservation stands in full.
/// </summary>
public sealed class LlmTally
{
    private int? input, output, thinking;
    private bool unpriced, disagreed, ended;
    private LlmWire? closedBy;
    private (int? Input, int? Output, int? Thinking, bool Unpriced)? closing;

    /// <summary>The highest counts so far, for the screen.</summary>
    public EarlyCounts Highest => new(input, output, thinking);

    /// <summary>
    /// The usage of a finished request. Null before the end in order, when the last closing event leaves out a count of what was
    /// written, or when an event names a count that has no price here: then nobody knows the cost, whatever was said before.
    /// </summary>
    public ClosingUsage? Usage => ended && closedBy is { } wire && closing is { Output: not null } said && (said.Thinking != null || !wire.ThinkingBeside) && !unpriced
        ? new ClosingUsage(said.Input == null ? null : input, output!.Value, thinking, (long)output.Value + (wire.ThinkingBeside ? thinking!.Value : 0), input ?? 0, disagreed) : null;

    /// <summary>Takes the counts of an event that does not close the reply.</summary>
    public void Read(LlmWire wire, JsonElement element) => Raise(wire.Counts(element));

    /// <summary>Takes the counts of a closing event.</summary>
    public void Close(LlmWire wire, JsonElement closingEvent)
    {
        (closedBy, closing) = (wire, wire.Counts(closingEvent));
        Raise(closing);
    }

    /// <summary>The reply goes on after an event that seemed to close it: its cost is open again.</summary>
    public void Reopen() => closing = null;

    /// <summary>The provider gave its last mark, and then the connection ended as it should. No count can follow.</summary>
    public void EndInOrder() => ended = true;

    private void Raise((int? Input, int? Output, int? Thinking, bool Unpriced)? counts)
    {
        if (counts is not { } said) return;
        unpriced |= said.Unpriced;
        disagreed |= said.Input < input || said.Output < output || said.Thinking < thinking;
        input = Higher(input, said.Input);
        output = Higher(output, said.Output);
        thinking = Higher(thinking, said.Thinking);
    }

    private static int? Higher(int? a, int? b) => a is { } x && b is { } y ? Math.Max(x, y) : a ?? b;
}

/// <summary>What the events of one finished request reported. Only <see cref="LlmTally"/> makes it.</summary>
public sealed class ClosingUsage
{
    internal ClosingUsage(int? input, int output, int? thinking, long billedOutput, int inputSeen, bool disagreed) =>
        (Input, Output, Thinking, BilledOutput, InputSeen, Disagreed) = (input, output, thinking, billedOutput, inputSeen, disagreed);

    /// <summary>Null when the closing event leaves it out, which the interface of Anthropic allows.</summary>
    public int? Input { get; }
    public int Output { get; }
    public int? Thinking { get; }
    /// <summary>All that is billed as output, thinking included.</summary>
    public long BilledOutput { get; }
    /// <summary>The highest input count of any event; 0 when none gave one.</summary>
    public int InputSeen { get; }
    /// <summary>A count was lower in a later event than before it. The higher one stands here.</summary>
    public bool Disagreed { get; }
}

/// <summary>
/// The cost with which a reservation ends. It is never below the true cost by the list prices: the output is what the closing event
/// reported, and an input count that the event leaves out is the highest that this request can have.
/// </summary>
public sealed class CouncilSettlement
{
    private CouncilSettlement(decimal dollars, bool inputIsBound, bool disagreed) => (Dollars, InputIsBound, Disagreed) = (dollars, inputIsBound, disagreed);

    public decimal Dollars { get; }
    /// <summary>The output is measured, the input is a bound: the cost is "at most" these dollars.</summary>
    public bool InputIsBound { get; }
    /// <summary>The provider gave two counts for one reply, and the higher one is settled.</summary>
    public bool Disagreed { get; }
    public bool IsAtMost => InputIsBound || Disagreed;

    /// <summary>Null: the cost is not known, so the reservation stands in full.</summary>
    /// <param name="textBytes">The size of the request text, as the reservation counted it.</param>
    public static CouncilSettlement? Of(string modelId, ClosingUsage? usage, int textBytes) =>
        usage != null && CouncilModelTable.Find(modelId) is { } row
            ? new(row.Price(usage.Input ?? Math.Max(CouncilModelTable.HighestInput(textBytes), usage.InputSeen), usage.BilledOutput), usage.Input == null, usage.Disagreed) : null;
}
