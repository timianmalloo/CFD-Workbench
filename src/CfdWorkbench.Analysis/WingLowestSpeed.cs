using System.Collections.Concurrent;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;

namespace CfdWorkbench.Analysis;

/// <summary>
/// The lowest speed at which a wing carries the stated load, rider and gear, inside every limit of the method record: 10 degrees of wing
/// angle, 10 degrees from zero lift and a lift coefficient of 1.0 on each strip that the method judges, and its sweep (Ruling 438, AW-04).
/// The one definition for every surface. A surface names the load beside it. Stall is not modelled, so the real lowest speed may be higher.
/// </summary>
public static class WingLowestSpeed
{
    // The lift coefficient at the largest angle inside the method, and the area: neither depends on speed, load or water.
    private static readonly ConcurrentDictionary<string, (double AreaM2, double MostCl)> Known = new(StringComparer.Ordinal);

    /// <summary>The speed in knots, to the next 0.1; null without a load, or when the wing gives no lift inside the method.</summary>
    /// <remarks>The first question about a shape costs about a second, so ask off the UI thread. Another load or water on it costs nothing.</remarks>
    public static double? Knots(byte[] foilDslBytes, double loadNewtons, double waterDensity, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        string key = Identity.Blake3(foilDslBytes);
        if (!Known.TryGetValue(key, out var wing))
        {
            // A wing that the method does not take has no speed, and the answer stands as every other.
            try { var shape = StudioLocalPoint.Shape.Of(foilDslBytes, cancellation); wing = (shape.AreaM2, shape.MostCl); }
            catch (ContractError) { wing = default; }
            if (Known.Count >= 64) Known.Clear();
            Known[key] = wing;
        }
        return Knots(loadNewtons, waterDensity, wing.AreaM2, wing.MostCl);
    }

    /// <summary>
    /// A snapshot of the scorecard with this speed in it, or with the reason why there is none. With <paramref name="work"/> false it only
    /// takes what is known already, and says that the rest is being worked out.
    /// </summary>
    public static RevisionSnapshotInput Into(RevisionSnapshotInput snapshot, byte[] foilDslBytes, double? loadNewtons, double waterDensity, bool work)
    {
        if (loadNewtons is not > 0) return snapshot with { TakeoffSpeedKnots = null, LowestSpeedNotComputed = NoLoad };
        if (!work && !Known.ContainsKey(Identity.Blake3(foilDslBytes))) return snapshot with { TakeoffSpeedKnots = null, LowestSpeedNotComputed = Working };
        double? knots = Knots(foilDslBytes, loadNewtons.Value, waterDensity);
        return snapshot with { TakeoffSpeedKnots = knots, LowestSpeedNotComputed = knots is null ? "Not computed: the lift method gives no value for this wing." : null };
    }

    public const string NoLoad = "Not computed: the brief gives no load."; // COPY-2449
    public const string Working = "Working out the lowest speed…"; // COPY-2401
    public const string Failed = "Not computed: the calculation stopped with an error."; // COPY-2401
    public const string WorkingRevisions = "Working out the revisions…"; // COPY-2401

    /// <summary>Half a percent and the next tenth of a knot keep the trim inside, which stops within 1 % of the load.</summary>
    internal static double? Knots(double loadNewtons, double waterDensity, double areaM2, double mostCl) =>
        loadNewtons > 0 && mostCl > 0 ? StudioLocalPoint.Up(1.005 * Math.Sqrt(loadNewtons / (0.5 * waterDensity * areaM2 * mostCl)) / DisciplinePresets.KnotsToMps) : null;
}
