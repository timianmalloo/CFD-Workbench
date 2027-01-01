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
    private bool bound;

    /// <summary>What finished requests cost, and what those without a known cost may have cost.</summary>
    public (decimal Measured, decimal MayBeBilled) Standing { get { lock (gate) return (measured, unknown); } }

    /// <summary>The measured sum holds an input that is a bound, so it is "at most" that sum.</summary>
    public bool MeasuredIsAtMost { get { lock (gate) return bound; } }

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

    /// <summary>Ends the reservation of a request that went out. Without a settlement it stands in full.</summary>
    public void Settle(decimal reservation, CouncilSettlement? settlement)
    {
        lock (gate)
        {
            reserved -= reservation;
            if (settlement == null) unknown += reservation;
            else measured += settlement.Dollars;
            bound |= settlement is { InputIsBound: true };
        }
    }

    /// <summary>Ends the reservation of a request that never went out.</summary>
    public void Release(decimal reservation)
    {
        lock (gate) reserved -= reservation;
    }
}
