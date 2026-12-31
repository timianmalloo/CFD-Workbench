using System.Globalization;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Assistant;

/// <summary>What a provider's own page says about one model: how much it may write, and what that costs.</summary>
/// <param name="MaxOutputTokens">The documented maximum of one reply, thinking included; null when the page states none.</param>
/// <param name="LikelyOutputTokens">Thinking and answer of one council reply, from the first live run (2026-12-31).</param>
/// <param name="LongPromptTokens">From this prompt size on, the whole request is billed at the long prices.</param>
public sealed record CouncilModelFacts(string ModelId, int? MaxOutputTokens, int ContextTokens, decimal InputPerMillion,
    decimal OutputPerMillion, int LikelyOutputTokens, string Source, int? LongPromptTokens = null,
    decimal LongInputPerMillion = 0, decimal LongOutputPerMillion = 0)
{
    /// <summary>The most that one reply can bill as output. Without a documented maximum only the context window bounds it.</summary>
    public int HighestOutputTokens => MaxOutputTokens ?? ContextTokens;

    public decimal Price(long inputTokens, long outputTokens) => LongPromptTokens is { } from && inputTokens >= from
        ? (inputTokens * LongInputPerMillion + outputTokens * LongOutputPerMillion) / 1_000_000m
        : (inputTokens * InputPerMillion + outputTokens * OutputPerMillion) / 1_000_000m;
}

/// <summary>Dollars for one seat, or for all seats whose price is known. Null: the price is not known.</summary>
public sealed record CouncilSeatCost(AssistantProviderKind ProviderKind, string ModelId, decimal? Likely, decimal? Highest);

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

    public static IReadOnlyList<CouncilModelFacts> Rows { get; } =
    [
        // Fable was cut at 16,384 in all four stages of the first run, so its real length is not measured: 30,000 is an assumption.
        new("claude-fable-5-2", 128_000, 1_000_000, 8m, 40m, 30_000, "https://platform.claude.com/docs/en/models/fable-5-2/overview"),
        new("claude-opus-5-6", 128_000, 1_000_000, 4m, 20m, 30_000, "https://platform.claude.com/docs/en/models/fable-5-2/overview"),
        new("claude-opus-5-5", 128_000, 1_000_000, 4m, 20m, 30_000, "https://platform.claude.com/docs/en/models/opus-5-5/overview"),
        new("gpt-6.3-astra", 128_000, 1_050_000, 8m, 40m, 5_000, "https://developers.openai.com/api/docs/models/gpt-6.3-astra",
            272_000, 16m, 60m),
        // Cut at 8,192 in two of three replies; the third needed 4,812.
        new("gemini-4-carbon", 65_536, 1_048_576, 4m, 20m, 12_000, "https://aistudio.google.com/docs/models/gemini-4-carbon"),
        new("grok-4.7", null, 500_000, 2m, 6m, 65_000, "https://docs.grok.com/developers/models/grok-4.7.md", 200_000, 4m, 12m)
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

    /// <summary>
    /// The likely and the highest figure for each seat. Likely: each stage once, one mend for each seat in a native review, the
    /// designated coordinator closes. Highest: every reply is as long as its model can make it and goes into every later
    /// request, every request is sent twice, every mend is used, and in a native review the closing role passes through all seats.
    /// </summary>
    public static IReadOnlyList<CouncilSeatCost> Estimate(CouncilBatchConsent consent, int packetBytes)
    {
        ArgumentNullException.ThrowIfNull(consent);
        bool native = consent.UsesSourceReplies;
        long everyReply = consent.Seats.Sum(s => (long)(Find(s.ModelId.Value)?.HighestOutputTokens ?? 2 * s.PerRequestMaxTokens));
        return [.. consent.Seats.Select(seat =>
        {
            if (Find(seat.ModelId.Value) is not { } row) return new CouncilSeatCost(seat.ProviderKind, seat.ModelId.Value, null, null);
            bool closes = seat.ProviderKind == consent.CoordinatorProvider;
            decimal likely = 0, highest = 0;
            for (int stage = 0; stage < LikelyGrowth.Length; stage++)
            {
                bool closing = stage == LikelyGrowth.Length - 1;
                if (!closing || closes)
                    likely += row.Price(packetBytes / 2 + 2_000 + LikelyGrowth[stage] * consent.Seats.Count, row.LikelyOutputTokens);
                if (closing && !closes && !native) continue;
                highest += 2 * row.Price(Math.Min(row.ContextTokens, packetBytes + HighestFrame + stage * everyReply), row.HighestOutputTokens);
            }
            if (native)
            {
                likely += row.Price(LikelyMendInput, row.LikelyOutputTokens);
                highest += 2 * CouncilBatchConsent.MendsPerDraft * CouncilBatchConsent.DraftStages *
                    row.Price(Math.Min(row.ContextTokens, packetBytes + HighestFrame + (long)row.HighestOutputTokens), row.HighestOutputTokens);
            }
            return new CouncilSeatCost(seat.ProviderKind, seat.ModelId.Value, likely, highest);
        })];
    }

    public static string Dollars(decimal value) => value >= 100
        ? "$" + Math.Ceiling(value).ToString("N0", CultureInfo.InvariantCulture)
        : "$" + value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>The cost of one seat in words.</summary>
    public static string Text(CouncilSeatCost cost) => cost is { Likely: { } likely, Highest: { } highest }
        ? $"likely {Dollars(likely)}, at most {Dollars(highest)}" : "price not known";

    /// <summary>What a person must know about money before the send.</summary>
    public static string Text(CouncilBatchConsent consent, int packetBytes)
    {
        var costs = Estimate(consent, packetBytes);
        string[] unknown = [.. costs.Where(c => c.Highest == null).Select(c => c.ModelId)];
        string calls = string.Create(CultureInfo.InvariantCulture,
            $"likely {consent.LikelyCalls} calls, at most {consent.MaxLogicalCalls} calls ({consent.MaxPhysicalRequests} requests with every repeat)");
        if (unknown.Length == costs.Count) return $"Cost: price not known ({string.Join(", ", unknown)}); {calls}.";
        return $"Cost: likely {Dollars(costs.Sum(c => c.Likely ?? 0))}, at most {Dollars(costs.Sum(c => c.Highest ?? 0))}; {calls}. " +
            (unknown.Length == 0 ? "" : $"Price not known for {string.Join(", ", unknown)}, so its cost comes on top of both figures. ") +
            "At most means that every model fills its longest possible reply each time and every request is sent twice. " +
            $"List prices read on {ReadOn}. Workbench sets no limit on money.";
    }
}
