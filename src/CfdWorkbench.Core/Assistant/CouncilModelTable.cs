using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Assistant;

/// <summary>What a provider's own page says about one model: how much it may write, and what that costs.</summary>
/// <param name="MaxOutputTokens">The documented maximum of one reply; null when the page states none.</param>
/// <param name="ShortOutputTokens">Thinking and answer of the shortest council reply in the first live run (2026-12-31).</param>
/// <param name="LongOutputTokens">The same for the longest reply.</param>
/// <param name="LengthNote">What of the two is assumed, because that run cut this model off or did not have it.</param>
/// <param name="LimitSource">The sentence of the provider that says whether the output limit counts the reasoning, its page and the day it was read.</param>
/// <param name="UnsetOutputTokens">What the provider applies when a request states no limit.</param>
/// <param name="ReasoningBeside">The most reasoning that is billed on top of the limit; 0 where the provider says that the limit counts it.</param>
/// <param name="LongPromptTokens">From this prompt size on, the whole request is billed at the long prices.</param>
public sealed record CouncilModelFacts(string ModelId, int? MaxOutputTokens, int ContextTokens, decimal InputPerMillion,
    decimal OutputPerMillion, int ShortOutputTokens, int LongOutputTokens, string Source, string LimitSource, int? LongPromptTokens = null,
    decimal LongInputPerMillion = 0, decimal LongOutputPerMillion = 0, string? LengthNote = null,
    int UnsetOutputTokens = 0, int ReasoningBeside = 0)
{
    /// <summary>The most that one reply can bill as output under the limit that is sent, by the worst reading of the provider's page.</summary>
    public int HighestOutput(int allowance) => (allowance == CouncilModelTable.NotSent ? UnsetOutputTokens : allowance) + ReasoningBeside;

    /// <summary>The same under the largest limit that a council sends to this model.</summary>
    public int HighestOutputTokens => HighestOutput(MaxOutputTokens ?? CouncilModelTable.GrokSecondTokens);

    public decimal Price(long inputTokens, long outputTokens) => LongPromptTokens is { } from && inputTokens >= from
        ? (inputTokens * LongInputPerMillion + outputTokens * LongOutputPerMillion) / 1_000_000m
        : (inputTokens * InputPerMillion + outputTokens * OutputPerMillion) / 1_000_000m;
}

/// <summary>Dollars for one seat, or for all seats whose price is known. Null: the price is not known.</summary>
/// <param name="LikelyLow">With the shortest measured replies.</param>
/// <param name="LikelyHigh">With the longest.</param>
public sealed record CouncilSeatCost(AssistantProviderKind ProviderKind, string ModelId, decimal? LikelyLow, decimal? LikelyHigh, decimal? Highest);

/// <summary>The dated facts behind the output allowance and the cost figures of a council. Only pages of the providers are a source.</summary>
public static class CouncilModelTable
{
    public const string ReadOn = "2026-12-31";
    /// <summary>The allowance value for "the request states no limit".</summary>
    public const int NotSent = 0;
    // A model without a row: its page was not read. Start at the largest value that the assistant settings admit, and give
    // twice that once when a reply is cut. A larger first value could be refused by a model that allows less.
    private const int UnknownModelTokens = AssistantSettings.MaxPerRequestMaxTokens;
    // The xAI interface applies 128,000 visible tokens when the field is left out, and accepts a larger value.
    internal const int GrokSecondTokens = 256_000;
    // The context window of the three Claude models.
    private const int ClaudeContext = 1_000_000;

    // Whether an output limit counts the reasoning. Where the provider does not say so clearly, both are set aside.
    private const string ClaudeLimit = "\"`max_tokens` covers thinking and text together, and Claude doesn't write past it.\" https://platform.claude.com/docs/en/build-with-claude/thinking/reference/configuration, 2027-01-01",
        OpenAiLimit = "\"An upper bound for the number of tokens that can be generated for a response, including visible output tokens and reasoning tokens.\" https://developers.openai.com/api/reference/python/resources/responses/methods/create, 2027-01-01",
        GeminiLimit = "\"sets the maximum number of tokens a response can generate, including thought tokens.\" https://aistudio.google.com/docs/thinking?generate-content=true, 2027-01-01",
        // No page bounds the reasoning, and the page of the model does not say what its context window of 500,000 tokens covers. So the window is set aside for the reasoning alone.
        GrokLimit = "\"An upper bound for the number of tokens that can be generated for a completion, only applies to visible output tokens (i.e. does not apply to tokens used for reasoning or function calls). Defaults to 128,000 when unset\" https://docs.grok.com/developers/rest-api-reference/inference/chat-completions, 2027-01-01";

    // The record of requests proves each settled amount with these prices (CouncilSettlement.IsProven). Who changes a price keeps the old
    // one for the rows before that day, or those rows are refused as damaged.
    public static IReadOnlyList<CouncilModelFacts> Rows { get; } =
    [
        // assume: the long length of the Claude models and of Gemini, which the first run cut off. The second live run measures
        // them. If they are wrong, the upper end of the likely range is wrong, and the preview says that it is assumed.
        new("claude-fable-5-2", 128_000, ClaudeContext, 8m, 40m, 16_384, 60_000, "https://platform.claude.com/docs/en/models/fable-5-2/overview", ClaudeLimit,
            LengthNote: "claude-fable-5-2 was cut off there at 16,384 tokens, so 60,000 is assumed for its longest reply"),
        new("claude-opus-5-6", 128_000, ClaudeContext, 4m, 20m, 16_384, 60_000, "https://platform.claude.com/docs/en/models/fable-5-2/overview", ClaudeLimit,
            LengthNote: "claude-opus-5-6 did not take part, so 16,384 to 60,000 tokens a reply are assumed"),
        new("claude-opus-5-5", 128_000, ClaudeContext, 4m, 20m, 16_384, 60_000, "https://platform.claude.com/docs/en/models/opus-5-5/overview", ClaudeLimit,
            LengthNote: "claude-opus-5-5 did not take part, so 16,384 to 60,000 tokens a reply are assumed"),
        new("gpt-6.3-astra", 128_000, 1_050_000, 8m, 40m, 3_281, 4_780, "https://developers.openai.com/api/docs/models/gpt-6.3-astra", OpenAiLimit,
            272_000, 16m, 60m),
        new("gemini-4-carbon", 65_536, 1_048_576, 4m, 20m, 4_812, 16_384, "https://aistudio.google.com/docs/models/gemini-4-carbon", GeminiLimit,
            LengthNote: "gemini-4-carbon was cut off there at 8,192 tokens, so 16,384 is assumed for its longest reply"),
        new("grok-4.7", null, 500_000, 2m, 6m, 30_518, 81_914, "https://docs.grok.com/developers/models/grok-4.7.md", GrokLimit, 200_000, 4m, 12m,
            UnsetOutputTokens: 128_000, ReasoningBeside: 500_000)
    ];

    public static CouncilModelFacts? Find(string modelId) => Rows.FirstOrDefault(r => r.ModelId == modelId);

    /// <summary>The output allowance of a council request: the model's own maximum, never the smaller value of the settings.</summary>
    public static int Allowance(string modelId, int configured) => Find(modelId) is { } row
        ? row.MaxOutputTokens ?? NotSent : Math.Max(configured, UnknownModelTokens);

    /// <summary>The allowance for one more try after a cut reply; null when the model has no more to give.</summary>
    public static int? MoreRoom(string modelId, int current) => Find(modelId) is { } row
        ? row.MaxOutputTokens == null && current == NotSent ? GrokSecondTokens : null
        : 2 * current;

    /// <summary>The most that one request can cost: each byte of its text one token, and the longest reply that its limit allows, with the reasoning that the limit does not count.</summary>
    /// <param name="allowance">The output limit that is sent; <see cref="NotSent"/> leaves the one that the provider applies.</param>
    public static decimal? HighestRequest(string modelId, int textBytes, int allowance) => Find(modelId) is { } row
        ? row.Price(HighestInput(textBytes), row.HighestOutput(allowance)) : null;

    // The reply schema and the names of the fields around the text of a request.
    private const int EnvelopeTokens = 2_000;

    /// <summary>The most input tokens that a request with this text can have: a token is never less than one byte.</summary>
    public static int HighestInput(int textBytes) => textBytes + EnvelopeTokens;

    /// <summary>The most that the first round can cost; null when a price is not known.</summary>
    public static decimal? FirstRound(CouncilBatchConsent consent, int packetBytes)
    {
        ArgumentNullException.ThrowIfNull(consent);
        var costs = consent.Seats.Select(s => HighestRequest(s.ModelId.Value, packetBytes + HighestFrame, s.PerRequestMaxTokens)).ToArray();
        return costs.Any(c => c == null) ? null : costs.Sum(c => c!.Value);
    }

    /// <summary>Why a money stop cannot start this council, with the amount that could; null when it can.</summary>
    public static (string Code, string Reason)? StopProblem(CouncilBatchConsent consent, int packetBytes)
    {
        ArgumentNullException.ThrowIfNull(consent);
        if (consent.StopAtDollars is not { } stop) return null;
        if (stop <= 0) return ("WING-COUNCIL-USAGE", "A money stop is more than 0 dollars.");
        if (FirstRound(consent, packetBytes) is not { } needed)
            return ("WING-COUNCIL-STOP-UNPRICED", $"A money stop needs the price of every model. Price not known: {string.Join(", ", Unknown(consent))}. Leave it out, or run without a stop.");
        return stop >= needed ? null : ("WING-COUNCIL-STOP-TOO-LOW", $"{Dollars(stop)} cannot carry the first round, which can cost up to {DollarsUp(needed)}. Set at least {Dollars(Math.Ceiling(needed))}, or leave a model out.");
    }

    /// <summary>What must stay free for the closing answer before a mend may go out.</summary>
    public static decimal ClosingReserve(CouncilBatchConsent consent)
    {
        ArgumentNullException.ThrowIfNull(consent);
        var closer = consent.Seats.First(s => s.ProviderKind == consent.CoordinatorProvider);
        return HighestRequest(closer.ModelId.Value, ClosingBytes, closer.PerRequestMaxTokens) ?? 0;
    }

    // The closing request of the first live run had 112,889 bytes.
    private const int ClosingBytes = 150_000;

    private const int PricesGoOldAfterDays = 30;

    /// <summary>The date of the prices, and a warning when it is long ago.</summary>
    public static string PriceDate(DateOnly today)
    {
        int days = today.DayNumber - DateOnly.ParseExact(ReadOn, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber;
        return $"list prices read on {ReadOn}" + (days > PricesGoOldAfterDays ? string.Create(CultureInfo.InvariantCulture, $", {days} days ago: check them before you rely on these figures") : "");
    }

    // Tokens that each earlier stage adds to a request, per seat; measured in the first live run with four seats.
    private static readonly int[] LikelyGrowth = [0, 3_000, 6_000, 9_600];
    private const int LikelyMendInput = 5_000;
    // Instructions, example, quoted knowledge and delimiters around the packet. A token is never less than one byte.
    private const int HighestFrame = 16_000;

    private static decimal LikelyCall(CouncilModelFacts row, int stage, int seats, int packetBytes, bool longest) =>
        row.Price(packetBytes / 2 + 2_000 + LikelyGrowth[stage] * seats, longest ? row.LongOutputTokens : row.ShortOutputTokens);

    // Every earlier reply was as long as its model can make it and stands in this request.
    private static decimal HighestCall(CouncilModelFacts row, int stage, long everyReply, int packetBytes) =>
        row.Price(Math.Min(row.ContextTokens, packetBytes + HighestFrame + stage * everyReply), row.HighestOutputTokens);

    private static long EveryReply(CouncilBatchConsent consent) =>
        consent.Seats.Sum(s => (long)(Find(s.ModelId.Value)?.HighestOutputTokens ?? 2 * s.PerRequestMaxTokens));

    private const int ClosingStage = 3;

    /// <summary>
    /// The likely and the highest figure for each seat. Likely: each stage once, one mend for each seat in a native review, the
    /// designated coordinator closes. Highest: every reply is as long as its model can make it and goes into every later
    /// request, every request is sent twice, every mend is used, and in a native review the closing role passes through all seats.
    /// </summary>
    public static IReadOnlyList<CouncilSeatCost> Estimate(CouncilBatchConsent consent, int packetBytes)
    {
        ArgumentNullException.ThrowIfNull(consent);
        bool native = consent.UsesSourceReplies;
        long everyReply = EveryReply(consent);
        return [.. consent.Seats.Select(seat =>
        {
            if (Find(seat.ModelId.Value) is not { } row) return new CouncilSeatCost(seat.ProviderKind, seat.ModelId.Value, null, null, null);
            bool closes = seat.ProviderKind == consent.CoordinatorProvider;
            decimal low = 0, high = 0, highest = 0;
            for (int stage = 0; stage <= ClosingStage; stage++)
            {
                if (stage < ClosingStage || closes)
                {
                    low += LikelyCall(row, stage, consent.Seats.Count, packetBytes, longest: false);
                    high += LikelyCall(row, stage, consent.Seats.Count, packetBytes, longest: true);
                }
                if (stage < ClosingStage || closes || native) highest += 2 * HighestCall(row, stage, everyReply, packetBytes);
            }
            if (native)
            {
                low += row.Price(LikelyMendInput, row.ShortOutputTokens);
                high += LikelyMend(row);
                highest += 2 * CouncilBatchConsent.MendsPerDraft * CouncilBatchConsent.DraftStages *
                    HighestCall(row, 1, row.HighestOutputTokens, packetBytes);
            }
            return new CouncilSeatCost(seat.ProviderKind, seat.ModelId.Value, low, high, highest);
        })];
    }

    private static decimal LikelyMend(CouncilModelFacts row) => row.Price(LikelyMendInput, row.LongOutputTokens);

    public const string NoPrice = "Price not known", NoUsage = "No final cost";

    /// <summary>The measured cost in the facts of a run, with what it leaves out; null when no fact holds a cost.</summary>
    public static string? MeasuredText(IReadOnlyList<CouncilFact> facts)
    {
        decimal sum = 0;
        int silent = 0, unpriced = 0, seen = 0;
        bool noInput = false;
        foreach (var fact in facts.Where(f => f.Kind == "attempt" && f.Data.ValueKind == JsonValueKind.Object))
        {
            if (!fact.Data.TryGetProperty("costDollars", out var cost)) continue;
            if (cost.ValueKind == JsonValueKind.Number)
            {
                sum += cost.GetDecimal();
                noInput |= fact.Data.TryGetProperty("costIsAtMost", out _);
            }
            else if (cost.ValueKind == JsonValueKind.String && cost.GetString() == NoPrice) unpriced++;
            else if (cost.ValueKind == JsonValueKind.String) silent++;
            else continue;
            seen++;
        }
        if (seen == 0) return null;
        string[] left = [.. new[] { silent == 0 ? "" : $"{silent} without a final cost", unpriced == 0 ? "" : $"{unpriced} of a model whose price is not known" }.Where(s => s.Length > 0)];
        decimal more = facts.LastOrDefault(f => f.Kind == "terminal") is { Data.ValueKind: JsonValueKind.Object } end && end.Data.TryGetProperty("mayBeBilledDollars", out var rest) &&
            rest.ValueKind == JsonValueKind.Number ? rest.GetDecimal() : 0;
        return $"Measured cost: {Measured(sum, noInput)} at list prices." + (noInput ? " A provider left out the size of the input, so the highest possible input is counted." : "") +
            (left.Length == 0 ? "" : $" Not in it: requests, {string.Join(" and ", left)}" +
            (more > 0 ? $". Their cost is not known, so the reserved amount is counted: up to {DollarsUp(more)}." : "."));
    }

    public static string Dollars(decimal value) => value >= 100
        ? "$" + Math.Ceiling(value).ToString("N0", CultureInfo.InvariantCulture)
        : "$" + value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>A figure that the text calls a most: a fraction of a cent makes it the next cent, never less than it is.</summary>
    public static string DollarsUp(decimal value) => Dollars(Math.Ceiling(value * 100) / 100);

    /// <summary>A measured sum, or the most that it can be when it holds a bound.</summary>
    public static string Measured(decimal value, bool isAtMost) => isAtMost ? "at most " + DollarsUp(value) : Dollars(value);

    /// <summary>The cost of one seat in words.</summary>
    public static string Text(CouncilSeatCost cost) => cost is { LikelyLow: { } low, LikelyHigh: { } high, Highest: { } highest }
        ? $"likely {Dollars(low)} to {Dollars(high)}, at most {DollarsUp(highest)}" : "price not known";

    private static string[] Unknown(CouncilBatchConsent consent) =>
        [.. consent.Seats.Select(s => s.ModelId.Value).Where(id => Find(id) == null)];

    /// <summary>What a person must know about money before the send. The likely figure and its basis come first; the bound
    /// stands below it; the last line is the money stop, which only the person sets.</summary>
    public static IReadOnlyList<string> CostLines(CouncilBatchConsent consent, int packetBytes, DateOnly? today = null)
    {
        string prices = PriceDate(today ?? DateOnly.FromDateTime(DateTime.UtcNow));
        var costs = Estimate(consent, packetBytes);
        string[] unknown = Unknown(consent);
        string names = string.Join(", ", unknown);
        string calls = string.Create(CultureInfo.InvariantCulture, $"{consent.LikelyCalls} calls");
        string bound = string.Create(CultureInfo.InvariantCulture, $"{consent.MaxLogicalCalls} calls ({consent.MaxPhysicalRequests} requests)");
        if (unknown.Length == costs.Count)
            return [$"Likely cost: price not known ({names}), for {calls}.", $"At most {bound}; price not known.", StopText(consent, packetBytes)];
        string[] notes = [.. consent.Seats.Select(s => Find(s.ModelId.Value)?.LengthNote).OfType<string>()];
        return
        [
            $"Likely cost: {Dollars(costs.Sum(c => c.LikelyLow ?? 0))} to {Dollars(costs.Sum(c => c.LikelyHigh ?? 0))} for {calls}. Basis: the shortest and the longest reply of each model in the first live run, and {prices}." +
                (notes.Length == 0 ? "" : $" {string.Join("; ", notes)}.") +
                (unknown.Length == 0 ? "" : $" Price not known for {names}; its cost comes on top."),
            $"At most {DollarsUp(costs.Sum(c => c.Highest ?? 0))} for {bound}: every model fills its longest possible reply each time, and every request is sent twice.",
            StopText(consent, packetBytes)
        ];
    }

    private static string StopText(CouncilBatchConsent consent, int packetBytes)
    {
        if (consent.StopAtDollars is not { } stop) return "No money stop is set.";
        if (StopProblem(consent, packetBytes) is { } problem) return problem.Reason;
        return $"Never more than {DollarsUp(stop)}, by the list prices: before a request goes out, the most that it can cost is set aside. " +
            "A request without a final cost counts in full. When the rest cannot carry a round, the council closes with what it has.";
    }
}
