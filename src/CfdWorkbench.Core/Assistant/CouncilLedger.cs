using System.Globalization;

namespace CfdWorkbench.Core.Assistant;

public static class AssistantRequestCount
{
    /// <summary>The requests of today, or the refusal that says what is wrong with their record. Who counts before a preview asks here.</summary>
    public static async Task<int> CountOrRefuseAsync(this IAssistantSettingsStore store, AssistantProviderKind provider, DateOnly day, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        int used = await store.CountDailyRequestsUtcAsync(provider, day, ct).ConfigureAwait(false);
        if (used != int.MaxValue) return used;
        (await store.ReadLedgerRowsAsync(ct).ConfigureAwait(false)).OrRefuse();
        throw new ContractError("ASSISTANT-QUOTA-UNAVAILABLE", "How many requests went out today could not be read. Nothing was sent.");
    }
}

/// <summary>
/// What all wing requests of this computer cost before now, from the audit rows alone. The store writes a row with the most that
/// a request can cost, and flushes it, before the request leaves; a second row with the same id holds the outcome. A first row
/// without a second one is a request that was out when Workbench ended.
/// </summary>
/// <param name="Measured">Dollars by reported usage.</param>
/// <param name="MayBeBilled">The reservations of finished requests that reported no usage.</param>
/// <param name="CutOff">The reservations of requests without an outcome.</param>
/// <param name="MeasuredIsAtMost">Some of that sum is a bound, because a provider left out an input count.</param>
/// <param name="Uncounted">Requests without usage and without a reservation: they are older than the reservations.</param>
/// <param name="SetAside">Where the half-written last line of a crash was put, when that just happened.</param>
public sealed record CouncilLedger(decimal Measured, decimal MayBeBilled, decimal CutOff, int CutOffRequests, DateTimeOffset? CutOffAt, int Uncounted, bool MeasuredIsAtMost = false, string? SetAside = null)
{
    public static readonly CouncilLedger Empty = new(0, 0, 0, 0, null, 0);

    private const string Unreadable = "WING-COUNCIL-LEDGER-UNREADABLE";

    /// <summary>Rows that nobody could read are an unknown cost, not none: no preview and no total for all runs stands on them.</summary>
    public static ContractError Unread(string path) => new(Unreadable,
        $"The record of earlier wing requests could not be read, so what they cost and how many went out today is not known. Nothing was sent. Close other programs that use {path}, then try again.");

    /// <summary>A line that holds no readable cost. Workbench does not guess it, and only a person may put the record away.</summary>
    public static ContractError Damaged(string path, int line) => new(Unreadable, string.Create(CultureInfo.InvariantCulture,
        $"Line {line} of the record of earlier wing requests is damaged, so what they cost is not known. Nothing was sent. The file is {path}. ") +
        "Repair that line. Or rename the file and keep it: Workbench then starts a new record, and earlier costs and the requests of today no longer count.");

    /// <summary>The smaller of two amounts; null is no limit.</summary>
    public static decimal? Lesser(decimal? a, decimal? b) => a is { } x && b is { } y ? Math.Min(x, y) : a ?? b;

    /// <summary>What counts toward a total for all runs.</summary>
    public decimal Total => Measured + MayBeBilled + CutOff;

    public static CouncilLedger Of(IEnumerable<AssistantAuditEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var sum = Empty;
        foreach (var row in entries.Where(e => e.ConsentAction == "consented" && (e.ReservedDollars != null ||
            e.ProposalKind is AssistantProposalKind.WingStrategy or AssistantProposalKind.WingCouncilReview)))
        {
            if (row.Verdict == "reserved")
                sum = sum with
                {
                    CutOff = sum.CutOff + (row.ReservedDollars ?? 0), CutOffRequests = sum.CutOffRequests + 1, CutOffAt = row.TimestampUtc,
                    Uncounted = sum.Uncounted + (row.ReservedDollars == null ? 1 : 0)
                };
            else if (row.SettledDollars is { } cost)
                sum = sum with { Measured = sum.Measured + cost, MeasuredIsAtMost = sum.MeasuredIsAtMost || row.SettledIsAtMost };
            else if (row.ReservedDollars is { } reserved) sum = sum with { MayBeBilled = sum.MayBeBilled + reserved };
            else if (BeforeReservations(row.ProviderKind, row.ModelId, row.UsageInputTokens, row.UsageOutputTokens, row.UsageThoughtsTokens) is { } old)
                sum = sum with { Measured = sum.Measured + old };
            else sum = sum with { Uncounted = sum.Uncounted + 1 };
        }
        return sum;
    }

    /// <summary>The cost of a row that is older than the reservations, from the counts it holds. Such a row set nothing aside, so this
    /// can only add to what was spent and never frees an amount.</summary>
    internal static decimal? BeforeReservations(AssistantProviderKind kind, string modelId, int? input, int? output, int? thinking) =>
        CouncilModelTable.Find(modelId) is { } row && input != null && (output ?? thinking) != null
            ? row.Price(input.Value, (output ?? 0) + (kind is AssistantProviderKind.GoogleGemini or AssistantProviderKind.XaiGrok ? thinking ?? 0 : 0)) : null;

    /// <summary>What a person must know about earlier runs before the next one; empty when there were none.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            var lines = new List<string>();
            if (SetAside != null)
                lines.Add($"The last line of the record of earlier wing requests was written only in part, as after a crash. It is kept in {SetAside}. What its request had set aside counts in full below.");
            if (CutOffRequests > 0)
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"A council was cut off, or still runs, since {CutOffAt?.ToLocalTime():yyyy-MM-dd HH:mm}: ") +
                    $"{CutOffRequests} {(CutOffRequests == 1 ? "request has" : "requests have")} no outcome. At most {CouncilModelTable.DollarsUp(CutOff)} may have been billed. It counts below.");
            if (Total > 0 || Uncounted > 0)
                lines.Add($"Earlier wing requests on this computer: {CouncilModelTable.Measured(Measured, MeasuredIsAtMost)} by reported usage" +
                    (MayBeBilled + CutOff > 0 ? $", and at most {CouncilModelTable.DollarsUp(MayBeBilled + CutOff)} more without a final cost" : "") +
                    (Uncounted > 0 ? $". {Uncounted} older {(Uncounted == 1 ? "request has" : "requests have")} no cost on record" : "") + ".");
            return lines;
        }
    }
}
