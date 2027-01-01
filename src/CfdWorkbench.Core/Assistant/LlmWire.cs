using System.Text.Json;

namespace CfdWorkbench.Core.Assistant;

/// <summary>Counts that a provider gives while it still writes. They are for the screen: no settlement takes this type.</summary>
public readonly record struct EarlyCounts(int? Input, int? Output, int? Thinking);

/// <summary>
/// One way to talk to a provider: what its counts are called, which of them have a price of their own, and the one word with
/// which it says that a reply is whole. Everything that settles money or accepts a reply reads this table and nothing else.
/// </summary>
public sealed class LlmWire
{
    private readonly string usageName, input, output, thinking;
    private readonly bool thinkingBeside;
    private readonly string[] unpriced;

    /// <param name="input">A path into the usage object; a dot goes one level down.</param>
    /// <param name="thinkingBeside">The thinking is billed beside the output. Otherwise it is part of the output count.</param>
    /// <param name="unpriced">Counts that stand outside the input count and whose price the table does not know.</param>
    private LlmWire(string wholeEnd, string usageName, string input, string output, string thinking, bool thinkingBeside, params string[] unpriced)
    {
        WholeEnd = wholeEnd;
        (this.usageName, this.input, this.output, this.thinking) = (usageName, input, output, thinking);
        (this.thinkingBeside, this.unpriced) = (thinkingBeside, unpriced);
    }

    public string WholeEnd { get; }

    // Workbench sends no cache mark, so the two cache counts stay 0. If one is not, nobody here knows what it costs.
    public static LlmWire Anthropic { get; } = new("end_turn", "usage", "input_tokens", "output_tokens", "output_tokens_details.thinking_tokens", false,
        "cache_creation_input_tokens", "cache_read_input_tokens");
    public static LlmWire OpenAiResponses { get; } = new("completed", "usage", "input_tokens", "output_tokens", "output_tokens_details.reasoning_tokens", false);
    public static LlmWire ChatCompletions { get; } = new("stop", "usage", "prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens", false);
    public static LlmWire Xai { get; } = new("stop", "usage", "prompt_tokens", "completion_tokens", "completion_tokens_details.reasoning_tokens", true);
    public static LlmWire Gemini { get; } = new("STOP", "usageMetadata", "promptTokenCount", "candidatesTokenCount", "thoughtsTokenCount", true, "toolUsePromptTokenCount");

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

    public bool HasUsage(JsonElement element) => Usage(element) != null;

    /// <summary>What <paramref name="element"/> reports, over what was known before it.</summary>
    public EarlyCounts Early(JsonElement element, EarlyCounts before) => Usage(element) is { } usage
        ? new(Count(usage, input) ?? before.Input, Count(usage, output) ?? before.Output, Count(usage, thinking) ?? before.Thinking) : before;

    /// <summary>
    /// The usage of a finished request, from the closing event alone. Null when that event leaves out a count of what was
    /// written, or names a count that has no price here: then nobody knows the cost, whatever was said before it.
    /// </summary>
    public ClosingUsage? Close(JsonElement closingEvent)
    {
        if (Usage(closingEvent) is not { } usage || Count(usage, output) is not { } written) return null;
        int? thought = Count(usage, thinking);
        if (thinkingBeside && thought == null) return null;
        if (unpriced.Any(name => usage.TryGetProperty(name, out var count) && count.ValueKind != JsonValueKind.Null && Count(usage, name) != 0)) return null;
        return new ClosingUsage(Count(usage, input), written, thought, (long)written + (thinkingBeside ? thought!.Value : 0));
    }

    private JsonElement? Usage(JsonElement element) => element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(usageName, out var usage) && usage.ValueKind == JsonValueKind.Object ? usage : null;

    private static int? Count(JsonElement usage, string path)
    {
        foreach (string name in path.Split('.'))
            if (usage.ValueKind != JsonValueKind.Object || !usage.TryGetProperty(name, out usage)) return null;
        return usage.ValueKind == JsonValueKind.Number && usage.TryGetInt32(out int count) && count >= 0 ? count : null;
    }
}

/// <summary>What the closing event of one request reported. Only <see cref="LlmWire.Close"/> makes it.</summary>
public sealed class ClosingUsage
{
    internal ClosingUsage(int? input, int output, int? thinking, long billedOutput) =>
        (Input, Output, Thinking, BilledOutput) = (input, output, thinking, billedOutput);

    /// <summary>Null when the closing event leaves it out, which the interface of Anthropic allows.</summary>
    public int? Input { get; }
    public int Output { get; }
    public int? Thinking { get; }
    /// <summary>All that is billed as output, thinking included.</summary>
    public long BilledOutput { get; }
}

/// <summary>
/// The cost with which a reservation ends. It is never below the true cost by the list prices: the output is what the closing event
/// reported, and an input count that the event leaves out is the highest that this request can have.
/// </summary>
public sealed class CouncilSettlement
{
    private CouncilSettlement(decimal dollars, bool inputIsBound) => (Dollars, InputIsBound) = (dollars, inputIsBound);

    public decimal Dollars { get; }
    /// <summary>The output is measured, the input is a bound: the cost is "at most" these dollars.</summary>
    public bool InputIsBound { get; }

    /// <summary>Null: the cost is not known, so the reservation stands in full.</summary>
    /// <param name="textBytes">The size of the request text, as the reservation counted it.</param>
    public static CouncilSettlement? Of(string modelId, ClosingUsage? usage, int textBytes) =>
        usage != null && CouncilModelTable.Find(modelId) is { } row
            ? new(row.Price(usage.Input ?? CouncilModelTable.HighestInput(textBytes), usage.BilledOutput), usage.Input == null) : null;
}
