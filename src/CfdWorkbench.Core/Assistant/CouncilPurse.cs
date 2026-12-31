namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The amount that a person agreed to for one council. Before a request goes out, the most that it can cost is reserved; what is
/// spent and what is reserved never pass the amount together. A request that ends without a known cost keeps its whole
/// reservation: it may have cost all of it. Without an amount everything is allowed and only counted.
/// </summary>
public sealed class CouncilPurse(decimal? amount)
{
    private readonly Lock gate = new();
    private decimal measured, unknown, reserved;

    /// <summary>What finished requests cost, and what those without a reported cost may have cost.</summary>
    public (decimal Measured, decimal MayBeBilled) Standing { get { lock (gate) return (measured, unknown); } }

    /// <summary>Reserves all of <paramref name="costs"/> or none of them.</summary>
    /// <param name="keep">An amount that must stay free after it, for a request that matters more.</param>
    public bool TryReserve(IReadOnlyCollection<decimal> costs, decimal keep = 0)
    {
        ArgumentNullException.ThrowIfNull(costs);
        decimal sum = costs.Sum();
        lock (gate)
        {
            if (amount is { } most && measured + unknown + reserved + sum + keep > most) return false;
            reserved += sum;
            return true;
        }
    }

    /// <summary>Ends one reservation with the cost that the provider reported, or with null when it reported none.</summary>
    public void Settle(decimal reservation, decimal? cost)
    {
        lock (gate)
        {
            reserved -= reservation;
            if (cost is { } known) measured += known;
            else unknown += reservation;
        }
    }
}
