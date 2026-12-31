using System.Collections.Concurrent;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;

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
            var shape = new StudioLocalPoint.Shape(foilDslBytes, cancellation);
            if (Known.Count >= 64) Known.Clear();
            Known[key] = wing = (shape.AreaM2, shape.MostCl);
        }
        return Knots(loadNewtons, waterDensity, wing.AreaM2, wing.MostCl);
    }

    /// <summary>Half a percent and the next tenth of a knot keep the trim inside, which stops within 1 % of the load.</summary>
    internal static double? Knots(double loadNewtons, double waterDensity, double areaM2, double mostCl) =>
        loadNewtons > 0 && mostCl > 0 ? StudioLocalPoint.Up(1.005 * Math.Sqrt(loadNewtons / (0.5 * waterDensity * areaM2 * mostCl)) / DisciplinePresets.KnotsToMps) : null;
}
