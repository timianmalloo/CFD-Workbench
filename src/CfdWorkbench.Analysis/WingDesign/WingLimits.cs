using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// The one answer to "which stated limits does this wing miss". The recipes, the drafts and picks of a council, and the wing of a
/// single model all ask here, so no way to a wing has a rule of its own (FR-356 to FR-358).
/// </summary>
public static class WingLimits
{
    /// <summary>Each stated limit beside what is built, both as they are shown: the shown value decides, so 20.0000 % is not under 20 %.</summary>
    public static IReadOnlyList<WingLimitResult> Judge(IReadOnlyList<WingLimit>? limits, WingEstimates built)
    {
        double root = built.RootChordMeters, corner = built.TipChordBeforeRoundingMeters, flat = built.TipChordMeters;
        var results = new List<WingLimitResult>();
        foreach (var limit in limits ?? [])
        {
            // A stated tip chord is the one before its corners are rounded. The straight edge that is left is shown beside it, and it is
            // judged against an upper limit only: a rounded corner always makes it shorter.
            bool edgeCounts = limit.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost;
            (string Name, double Value, int Decimals, bool Counts)[] measured = limit.Kind switch
            {
                WingLimitKind.Span => [("span-with-tip-caps", built.OverallSpanMeters * 1000, 3, true)],
                WingLimitKind.AspectRatio => [("aspect-ratio-without-tip-caps", built.AspectRatio, 4, true)],
                WingLimitKind.Area => [("area", built.AreaSquareMeters * 10_000, 2, true)],
                WingLimitKind.RootChord => [("root-chord", root * 1000, 3, true)],
                WingLimitKind.TipChord => [("tip-chord-before-rounding", corner * 1000, 3, true), ("straight-tip-edge", flat * 1000, 3, edgeCounts)],
                _ => [("tip-chord-before-rounding", 100 * corner / root, 4, true), ("straight-tip-edge", 100 * flat / root, 4, edgeCounts)]
            };
            foreach (var (name, value, decimals, counts) in measured)
            {
                double shown = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
                results.Add(new(limit, name, shown, !counts ? null : limit.Relation switch
                {
                    WingLimitRelation.Below => shown < limit.Value,
                    WingLimitRelation.AtMost => shown <= limit.Value,
                    WingLimitRelation.Above => shown > limit.Value,
                    WingLimitRelation.AtLeast => shown >= limit.Value,
                    _ => null
                }));
            }
        }
        return results;
    }

    /// <summary>The stated limits that a built wing does not hold, each once, and each "about" that it misses by more than 5 %.</summary>
    public static IReadOnlyList<WingGaveWay> Missed(IReadOnlyList<WingLimit>? limits, WingEstimates built) =>
        [.. First(limits, built).Where(r => r.Missed).Select(r => Line(r.Result))];

    /// <summary>The stated limits that a built wing holds.</summary>
    public static IReadOnlyList<WingGaveWay> Held(IReadOnlyList<WingLimit>? limits, WingEstimates built) =>
        [.. First(limits, built).Where(r => !r.Missed).Select(r => Line(r.Result))];

    private static IEnumerable<(WingLimitResult Result, bool Missed)> First(IReadOnlyList<WingLimit>? limits, WingEstimates built)
    {
        var judged = Judge(limits, built);
        foreach (var limit in limits ?? [])
        {
            var own = judged.Where(r => ReferenceEquals(r.Limit, limit)).ToArray();
            if (own.FirstOrDefault(r => r.Met == false) is { } missed) yield return (missed, true);
            else yield return (own[0], limit.Relation == WingLimitRelation.About && Math.Abs(own[0].Measured / limit.Value - 1) > 0.05);
        }
    }

    private static WingGaveWay Line(WingLimitResult r) => new(r.Limit.Kind, r.Limit.Relation, r.Limit.Value, Math.Round(r.Measured, 2), r.Limit.Wish);

    /// <summary>True when the brief asks for a rounded corner that the wing does not have. Bytes that are no wing have none.</summary>
    public static bool LacksRounding(WingRoundingRequest? asked, byte[] source)
    {
        if (asked is null) return false;
        var tip = TipCornerState.Of(source);
        return asked.Leading && !Enough(tip?.LeadingRadiusMeters, asked.LeadingMinMm) || asked.Trailing && !Enough(tip?.TrailingRadiusMeters, asked.TrailingMinMm);

        static bool Enough(double? metres, double? leastMm) => metres is > 0 && Math.Round(metres.Value * 1000, 3) >= (leastMm ?? 0);
    }
}
