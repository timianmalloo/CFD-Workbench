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
            // The tip chord before its corners are rounded and the straight edge that is left: both must meet a tip limit (council-native-design.md, L5).
            (string Name, double Value, int Decimals)[] measured = limit.Kind switch
            {
                WingLimitKind.Span => [("span-with-tip-caps", built.OverallSpanMeters * 1000, 3)],
                WingLimitKind.AspectRatio => [("aspect-ratio-without-tip-caps", built.AspectRatio, 4)],
                WingLimitKind.Area => [("area", built.AreaSquareMeters * 10_000, 2)],
                WingLimitKind.RootChord => [("root-chord", root * 1000, 3)],
                WingLimitKind.TipChord => [("tip-chord-before-rounding", corner * 1000, 3), (StraightEdge, flat * 1000, 3)],
                _ => [("tip-chord-before-rounding", 100 * corner / root, 4), (StraightEdge, 100 * flat / root, 4)]
            };
            foreach (var (name, value, decimals) in measured)
            {
                double shown = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
                // A size that is missing or no number holds nothing. "About" is shown and not judged here.
                bool known = double.IsFinite(shown) && (shown > 0 || name == StraightEdge && shown == 0);
                results.Add(new(limit, name, shown, !known ? false : limit.Relation == WingLimitRelation.About ? null : Holds(limit, shown)));
            }
        }
        return results;
    }

    private const string StraightEdge = "straight-tip-edge";

    private static bool Holds(WingLimit limit, double value) => limit.Relation switch
    {
        WingLimitRelation.Below => value < limit.Value,
        WingLimitRelation.AtMost => value <= limit.Value,
        WingLimitRelation.Above => value > limit.Value,
        WingLimitRelation.AtLeast => value >= limit.Value,
        _ => Math.Abs(value / limit.Value - 1) <= 0.05
    };

    /// <summary>What a wing that a model made is held against: the limits of the words, of the answers, and of the flags.</summary>
    public static IReadOnlyList<WingLimit> Of(WingDesignBrief brief) => [.. brief.StatedLimits ?? [], .. brief.FlagLimits ?? []];

    /// <summary>Every limit as missed by a wing whose size is not known.</summary>
    public static IReadOnlyList<WingGaveWay> AllMissed(IReadOnlyList<WingLimit>? limits) => [.. (limits ?? []).Select(l => new WingGaveWay(l.Kind, l.Relation, l.Value, double.NaN, l.Wish))];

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
            else yield return (own[0], limit.Relation == WingLimitRelation.About && !Holds(limit, own[0].Measured));
        }
    }

    /// <summary>Two decimals, unless they would say something else than the verdict.</summary>
    private static WingGaveWay Line(WingLimitResult r)
    {
        double two = Math.Round(r.Measured, 2);
        return new(r.Limit.Kind, r.Limit.Relation, r.Limit.Value, Holds(r.Limit, two) == Holds(r.Limit, r.Measured) ? two : r.Measured, r.Limit.Wish) { StraightEdge = r.Quantity == StraightEdge };
    }

    /// <summary>True when the brief asks for a rounded corner that the wing does not have. Bytes that are no wing have none.</summary>
    public static bool LacksRounding(WingRoundingRequest? asked, byte[] source)
    {
        if (asked is null) return false;
        var tip = TipCornerState.Of(source);
        return asked.Leading && !Enough(tip?.LeadingRadiusMeters, asked.LeadingMinMm) || asked.Trailing && !Enough(tip?.TrailingRadiusMeters, asked.TrailingMinMm);

        static bool Enough(double? metres, double? leastMm) => metres is > 0 && Math.Round(metres.Value * 1000, 3) >= (leastMm ?? 0);
    }
}
