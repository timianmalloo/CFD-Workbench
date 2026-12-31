namespace CfdWorkbench.Core.WingDesign;

/// <summary>The speeds that a wing is computed at: every stated one, and as many as it takes beside them, each marked as added.</summary>
public static class WingRequestSpeeds
{
    /// <summary>The speeds of a brief that states none, and the ends for one that states a single speed.</summary>
    private static readonly double[] PresetKn = [9.5, 14.0, 19.5];

    /// <summary>
    /// Two speeds get their middle, one gets the preset ends beside it, and none gets the preset. Nothing is added beyond an end
    /// that the person gave: "at least 14 kn" gets no speed below 14.
    /// </summary>
    public static IReadOnlyList<WingRequestSpeed> Of(WingRequest? request)
    {
        static WingRequestSpeed Added(double kn) => new(kn, false, null);
        var speeds = request?.Speeds.ToList() ?? [];
        if (speeds.Count == 0) return [.. PresetKn.Select(Added)];
        if (speeds.Count == 1)
        {
            var only = speeds[0];
            bool lowest = only.Relation is WingLimitRelation.AtLeast or WingLimitRelation.Above, highest = only.Relation is WingLimitRelation.AtMost or WingLimitRelation.Below;
            if (!lowest && only.SpeedKn > PresetKn[0]) speeds.Insert(0, Added(PresetKn[0]));
            if (!highest && only.SpeedKn < PresetKn[^1]) speeds.Add(Added(PresetKn[^1]));
        }
        if (speeds.Count == 2) speeds.Insert(1, Added((speeds[0].SpeedKn + speeds[1].SpeedKn) / 2));
        return speeds;
    }
}
