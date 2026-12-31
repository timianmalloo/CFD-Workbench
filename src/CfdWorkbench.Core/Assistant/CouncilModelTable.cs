using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Assistant;

/// <summary>What a provider's own page says about one model: how much it may write, and what that costs.</summary>
/// <param name="MaxOutputTokens">The documented maximum of one reply, thinking included; null when the page states none.</param>
/// <param name="ShortOutputTokens">Thinking and answer of the shortest council reply in the first live run (2026-12-31).</param>
/// <param name="LongOutputTokens">The same for the longest reply.</param>
/// <param name="LengthNote">What of the two is assumed, because that run cut this model off or did not have it.</param>
/// <param name="LongPromptTokens">From this prompt size on, the whole request is billed at the long prices.</param>
public sealed record CouncilModelFacts(string ModelId, int? MaxOutputTokens, int ContextTokens, decimal InputPerMillion,
    decimal OutputPerMillion, int ShortOutputTokens, int LongOutputTokens, string Source, int? LongPromptTokens = null,
    decimal LongInputPerMillion = 0, decimal LongOutputPerMillion = 0, string? LengthNote = null)
{
    /// <summary>The most that one reply can bill as output. Without a documented maximum only the context window bounds it.</summary>
    public int HighestOutputTokens => MaxOutputTokens ?? ContextTokens;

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
    private const int GrokSecondTokens = 256_000;
    // The context window of the three Claude models.
    private const int ClaudeContext = 1_000_000;

    public static IReadOnlyList<CouncilModelFacts> Rows { get; } =
    [
        // assume: the long length of the Claude models and of Gemini, which the first run cut off. The second live run measures
        // them. If they are wrong, the upper end of the likely range is wrong, and the preview says that it is assumed.
        new("claude-fable-5-2", 128_000, ClaudeContext, 8m, 40m, 16_384, 60_000, "https://platform.claude.com/docs/en/models/fable-5-2/overview",
            LengthNote: "claude-fable-5-2 was cut off there at 16,384 tokens, so 60,000 is assumed for its longest reply"),
        new("claude-opus-5-6", 128_000, ClaudeContext, 4m, 20m, 16_384, 60_000, "https://platform.claude.com/docs/en/models/fable-5-2/overview",
            LengthNote: "claude-opus-5-6 did not take part, so 16,384 to 60,000 tokens a reply are assumed"),
        new("claude-opus-5-5", 128_000, ClaudeContext, 4m, 20m, 16_384, 60_000, "https://platform.claude.com/docs/en/models/opus-5-5/overview",
            LengthNote: "claude-opus-5-5 did not take part, so 16,384 to 60,000 tokens a reply are assumed"),
        new("gpt-6.3-astra", 128_000, 1_050_000, 8m, 40m, 3_281, 4_780, "https://developers.openai.com/api/docs/models/gpt-6.3-astra",
            272_000, 16m, 60m),
        new("gemini-4-carbon", 65_536, 1_048_576, 4m, 20m, 4_812, 16_384, "https://aistudio.google.com/docs/models/gemini-4-carbon",
            LengthNote: "gemini-4-carbon was cut off there at 8,192 tokens, so 16,384 is assumed for its longest reply"),
        new("grok-4.7", null, 500_000, 2m, 6m, 30_518, 81_914, "https://docs.grok.com/developers/models/grok-4.7.md", 200_000, 4m, 12m)
    ];

    public static CouncilModelFacts? Find(string modelId) => Rows.FirstOrDefault(r => r.ModelId == modelId);

    /// <summary>The output allowance of a council request: the model's own maximum, never the smaller value of the settings.</summary>
    public static int Allowance(string modelId, int configured) => Find(modelId) is { } row
        ? row.MaxOutputTokens ?? NotSent : Math.Max(configured, UnknownModelTokens);

    /// <summary>The allowance for one more try after a cut reply; null when the model has no more to give.</summary>
    public static int? MoreRoom(string modelId, int current) => Find(modelId) is { } row
        ? row.MaxOutputTokens == null && current == NotSent ? GrokSecondTokens : null
        : 2 * current;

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

    /// <summary>What a mend needs under a money stop: its own likely cost and that of the closing answer, which goes first.</summary>
    public static decimal NeededForAMend(CouncilBatchConsent consent, string modelId, int packetBytes)
    {
        ArgumentNullException.ThrowIfNull(consent);
        var closer = consent.Seats.First(s => s.ProviderKind == consent.CoordinatorProvider);
        return (Find(modelId) is { } own ? LikelyMend(own) : 0) +
            (Find(closer.ModelId.Value) is { } row ? LikelyCall(row, ClosingStage, consent.Seats.Count, packetBytes, longest: true) : 0);
    }

    /// <summary>How far a money stop can run over: one request of each seat can be out when the limit is reached.</summary>
    private static (decimal Likely, decimal Highest) Overrun(CouncilBatchConsent consent, int packetBytes)
    {
        var rows = consent.Seats.Select(s => Find(s.ModelId.Value)).OfType<CouncilModelFacts>().ToArray();
        long everyReply = EveryReply(consent);
        return (Enumerable.Range(0, ClosingStage).Max(stage => rows.Sum(r => LikelyCall(r, stage, consent.Seats.Count, packetBytes, longest: true))),
            Enumerable.Range(0, ClosingStage).Max(stage => rows.Sum(r => HighestCall(r, stage, everyReply, packetBytes))));
    }

    /// <summary>What a finished request cost by the usage that its provider reported; null without a price or without usage.
    /// Google and xAI report the thinking beside the answer. Anthropic and OpenAI count it in the output.</summary>
    public static decimal? Measured(AssistantProviderKind kind, string modelId, int? input, int? output, int? thoughts) =>
        Find(modelId) is { } row && (input ?? output ?? thoughts) != null
            ? row.Price(input ?? 0, (output ?? 0) + (kind is AssistantProviderKind.GoogleGemini or AssistantProviderKind.XaiGrok ? thoughts ?? 0 : 0))
            : null;

    public const string NoPrice = "Price not known", NoUsage = "No usage reported";

    /// <summary>The measured cost in the facts of a run, with what it leaves out; null when no fact holds a cost.</summary>
    public static string? MeasuredText(IReadOnlyList<CouncilFact> facts)
    {
        decimal sum = 0;
        int silent = 0, unpriced = 0, seen = 0;
        foreach (var fact in facts.Where(f => f.Kind == "attempt" && f.Data.ValueKind == JsonValueKind.Object))
        {
            if (!fact.Data.TryGetProperty("costDollars", out var cost)) continue;
            if (cost.ValueKind == JsonValueKind.Number) sum += cost.GetDecimal();
            else if (cost.ValueKind == JsonValueKind.String && cost.GetString() == NoPrice) unpriced++;
            else if (cost.ValueKind == JsonValueKind.String) silent++;
            else continue;
            seen++;
        }
        if (seen == 0) return null;
        string[] left = [.. new[] { silent == 0 ? "" : $"{silent} without reported usage", unpriced == 0 ? "" : $"{unpriced} of a model whose price is not known" }.Where(s => s.Length > 0)];
        return $"Measured cost: {Dollars(sum)} at list prices." + (left.Length == 0 ? "" : $" Not counted: requests, {string.Join(" and ", left)}.");
    }

    public static string Dollars(decimal value) => value >= 100
        ? "$" + Math.Ceiling(value).ToString("N0", CultureInfo.InvariantCulture)
        : "$" + value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>The cost of one seat in words.</summary>
    public static string Text(CouncilSeatCost cost) => cost is { LikelyLow: { } low, LikelyHigh: { } high, Highest: { } highest }
        ? $"likely {Dollars(low)} to {Dollars(high)}, at most {Dollars(highest)}" : "price not known";

    private static string[] Unknown(CouncilBatchConsent consent) =>
        [.. consent.Seats.Select(s => s.ModelId.Value).Where(id => Find(id) == null)];

    /// <summary>What a person must know about money before the send. The likely figure and its basis come first; the bound
    /// stands below it; the last line is the money stop, which only the person sets.</summary>
    public static IReadOnlyList<string> CostLines(CouncilBatchConsent consent, int packetBytes)
    {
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
            $"Likely cost: {Dollars(costs.Sum(c => c.LikelyLow ?? 0))} to {Dollars(costs.Sum(c => c.LikelyHigh ?? 0))} for {calls}. Basis: the shortest and the longest reply of each model in the first live run, and list prices read on {ReadOn}." +
                (notes.Length == 0 ? "" : $" {string.Join("; ", notes)}.") +
                (unknown.Length == 0 ? "" : $" Price not known for {names}; its cost comes on top."),
            $"At most {Dollars(costs.Sum(c => c.Highest ?? 0))} for {bound}: every model fills its longest possible reply each time, and every request is sent twice.",
            StopText(consent, packetBytes)
        ];
    }

    private static string StopText(CouncilBatchConsent consent, int packetBytes)
    {
        if (consent.StopAtDollars is not { } stop) return "No money stop is set.";
        string[] unknown = Unknown(consent);
        if (unknown.Length == consent.Seats.Count) return $"The stop at {Dollars(stop)} cannot work: no price is known for these models.";
        var (likely, highest) = Overrun(consent, packetBytes);
        return $"Stops at {Dollars(stop)}: no new call starts once the finished calls have cost that much. Calls that are out are not cut, so it can " +
            $"run over by about {Dollars(likely)}, at most {Dollars(highest)}. The closing answer goes before further mends. A request that fails or is skipped reports no cost, so it is not counted." +
            (unknown.Length == 0 ? "" : $" It cannot count {string.Join(", ", unknown)}: the price is not known.");
    }
}
