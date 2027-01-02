using System.Collections.Concurrent;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.WingDesign;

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

    /// <summary>
    /// The allowance on the load of the hydrodynamics lens. It is no correction: in tests on other sections the measured lift was up to 15 %
    /// below that of this method.
    /// </summary>
    public const double LoadAllowance = 1.15;

    /// <summary>The lowest speed of a wing for the load of its brief, and the area it would need where the lowest stated speed leaves less than the allowance.</summary>
    /// <remarks>At a fixed shape the lift grows with the area and the square of the speed, so the area follows from the two speeds. It is an estimate, to the next 10 cm².</remarks>
    internal static WingLoadSpeed? Read(byte[] foilDslBytes, WingDesignBrief brief, CancellationToken cancellation)
    {
        var (area, most) = Of(foilDslBytes, cancellation);
        if (Knots(brief.LoadN, brief.Water.Rho, area, most) is not { } lowest || Knots(LoadAllowance * brief.LoadN, brief.Water.Rho, area, most) is not { } allowed) return null;
        return new(lowest, brief.LoadN, brief.LowestStatedKn, brief.LowestStatedKn is { } stated && lowest <= stated && allowed > stated ? 10 * Math.Ceiling(1000 * area * Math.Pow(allowed / stated, 2)) : null);
    }

    /// <summary>The words for a tight lowest speed; null when it is none.</summary>
    public static string? TightWords(WingLoadSpeed speed, IReadOnlyList<WingLimit>? limits)
    {
        if (speed.TightAreaCm2 is not { } area) return null;
        bool outside = (limits ?? []).Any(l => l.Kind == WingLimitKind.Area && l.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost && area > l.Value);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Your {speed.StatedKn:0.##} kn is tight: this wing trims there with less than the 15 % allowance. About {area:0} cm² would meet the allowance in the lift method{(outside ? ", and that is outside the area that you state" : "")}."); // COPY-2653
    }

    /// <summary>Why a card shows two speeds where it was measured at the lower one, in the place of a stated speed that is not met; null when they are one.</summary>
    public static string? BetweenWords(double? trimsFromKn, WingLoadSpeed speed) => trimsFromKn < speed.SpeedKn
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Between {trimsFromKn:0.##} and {speed.SpeedKn:0.##} kn it trims too, but part of the wing is past another limit of the lift method.") : null; // COPY-2655

    /// <summary>The speed in knots, to the next 0.1; null without a load, or when the wing gives no lift inside the method.</summary>
    /// <remarks>The first question about a shape costs about a second, so ask off the UI thread. Another load or water on it costs nothing.</remarks>
    public static double? Knots(byte[] foilDslBytes, double loadNewtons, double waterDensity, CancellationToken cancellation = default)
    {
        var (area, most) = Of(foilDslBytes, cancellation);
        return Knots(loadNewtons, waterDensity, area, most);
    }

    /// <summary>The area and the largest lift coefficient of a wing. Another thread may clear what is known at any time, so a caller asks once and keeps the answer.</summary>
    private static (double AreaM2, double MostCl) Of(byte[] foilDslBytes, CancellationToken cancellation)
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
        return wing;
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
