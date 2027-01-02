using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// The size of a recipe wing. Each outline fills another share of span times root chord, so each has its own root chord for the
/// planned area. Every stated range is held where one size can hold them all. Where none can, the size says which gave way.
/// </summary>
internal static class RecipeSize
{
    internal sealed record Fit(double SpanMeters, double AreaSquareMeters, double RootMeters, IReadOnlyList<WingLimitKind> LetGo);

    // The margins inside a limit, in its display unit. They cover the rounding of the numbers that are shown.
    private static double Margin(WingLimitKind kind) => kind switch
    {
        WingLimitKind.Span => 1, WingLimitKind.Area => 1, WingLimitKind.AspectRatio => 0.01, WingLimitKind.TipChordRatio => 0.1, _ => 0.2
    };

    /// <summary>What gives way first when no size holds every limit. The span stays longest: it is what fits the board and the bag.</summary>
    private static readonly WingLimitKind[][] GivesWay = [[WingLimitKind.RootChord], [WingLimitKind.TipChord, WingLimitKind.TipChordRatio], [WingLimitKind.AspectRatio], [WingLimitKind.Area], [WingLimitKind.Span]];

    /// <param name="fill">Area over span times root chord of this outline, measured on a built wing.</param>
    /// <param name="taper">Tip chord over root chord.</param>
    public static Fit Of(WingDesignBrief brief, double fill, double taper)
    {
        var limits = brief.StatedLimits ?? [];
        var planned = new Fit(brief.MaxSpanM, brief.TargetAreaM2, brief.TargetAreaM2 / (brief.MaxSpanM * fill), []);
        if (limits.Count == 0) return planned;
        for (int drop = 0; drop <= GivesWay.Length; drop++)
        {
            var letGo = GivesWay.Take(drop).SelectMany(k => k).ToArray();
            if (Best(brief, fill, taper, [.. limits.Where(l => !letGo.Contains(l.Kind))], [.. limits.Where(l => letGo.Contains(l.Kind))]) is { } fit) return fit with { LetGo = letGo };
        }
        return planned;
    }

    private static Fit? Best(WingDesignBrief brief, double fill, double taper, IReadOnlyList<WingLimit> limits, IReadOnlyList<WingLimit> loose)
    {
        const int Steps = 160;
        double? Upper(WingLimitKind kind) => limits.Where(l => l.Kind == kind && l.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost).Select(l => (double?)l.Value - Margin(kind)).Min();
        double? Lower(WingLimitKind kind) => limits.Where(l => l.Kind == kind && l.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast).Select(l => (double?)l.Value + Margin(kind)).Max();
        double? About(WingLimitKind kind) => limits.FirstOrDefault(l => l.Kind == kind && l.Relation == WingLimitRelation.About)?.Value;
        double span0 = brief.MaxSpanM * 1000, area0 = brief.TargetAreaM2 * 1e4;
        // Without a stated range the planned value moves by a fifth at most, and only when another limit asks for it.
        double spanHigh = Upper(WingLimitKind.Span) ?? span0, spanLow = Math.Min(Lower(WingLimitKind.Span) ?? 0.8 * span0, spanHigh);
        double areaHigh = Upper(WingLimitKind.Area) ?? 1.2 * area0, areaLow = Math.Min(Lower(WingLimitKind.Area) ?? 0.8 * area0, areaHigh);
        (double Score, Fit Fit)? best = null;
        foreach (double span in Values(spanLow, spanHigh, span0))
            foreach (double area in Values(areaLow, areaHigh, area0))
            {
                double aspect = span * span / (area * 100), root = area * 100 / (span * fill);
                if (!Inside(WingLimitKind.AspectRatio, aspect) || !Inside(WingLimitKind.RootChord, root) || !Inside(WingLimitKind.TipChord, taper * root) || !Inside(WingLimitKind.TipChordRatio, 100 * taper)) continue;
                double score = Off(area, area0) + Off(span, span0) + Off(root, About(WingLimitKind.RootChord)) + Off(aspect, About(WingLimitKind.AspectRatio)) + Off(taper * root, About(WingLimitKind.TipChord));
                // What gives way stays as near to its limit as the others let it.
                score += 4 * loose.Sum(l => Beyond(l, l.Kind switch { WingLimitKind.Span => span, WingLimitKind.Area => area, WingLimitKind.AspectRatio => aspect, WingLimitKind.RootChord => root, WingLimitKind.TipChord => taper * root, _ => 100 * taper }));
                if (best is null || score < best.Value.Score - 1e-12) best = (score, new(span / 1000, area / 1e4, root / 1000, []));
            }
        return best?.Fit;

        bool Inside(WingLimitKind kind, double value) => !(value > Upper(kind)) && !(value < Lower(kind));
        static double Beyond(WingLimit limit, double value) => limit.Relation switch
        {
            WingLimitRelation.Below or WingLimitRelation.AtMost => value > limit.Value ? Off(value, limit.Value) : 0, WingLimitRelation.Above or WingLimitRelation.AtLeast => value < limit.Value ? Off(value, limit.Value) : 0, _ => 0
        };
        static double Off(double value, double? wanted) => wanted is { } w ? (value / w - 1) * (value / w - 1) : 0;
        static IEnumerable<double> Values(double low, double high, double planned)
        {
            if (planned >= low && planned <= high) yield return planned;
            for (int i = 0; i <= Steps; i++) yield return low + i * (high - low) / Steps;
        }
    }

    /// <summary>The stated limits that a built wing does not hold, and each "about" that it misses by more than 5 %.</summary>
    public static IReadOnlyList<WingGaveWay> Missed(IReadOnlyList<WingLimit>? limits, WingEstimates built)
    {
        var missed = new List<WingGaveWay>();
        foreach (var limit in limits ?? [])
        {
            double actual = limit.Kind switch
            {
                WingLimitKind.Span => built.OverallSpanMeters * 1000, WingLimitKind.Area => built.AreaSquareMeters * 1e4, WingLimitKind.AspectRatio => built.AspectRatio,
                WingLimitKind.RootChord => built.RootChordMeters * 1000, WingLimitKind.TipChord => built.TipChordBeforeRoundingMeters * 1000, _ => 100 * built.TipChordBeforeRoundingMeters / built.RootChordMeters
            };
            bool held = limit.Relation switch
            {
                WingLimitRelation.Below => actual < limit.Value, WingLimitRelation.AtMost => actual <= limit.Value + 1e-6, WingLimitRelation.Above => actual > limit.Value,
                WingLimitRelation.AtLeast => actual >= limit.Value - 1e-6, _ => Math.Abs(actual / limit.Value - 1) <= 0.05
            };
            if (!held) missed.Add(new(limit.Kind, limit.Relation, limit.Value, Math.Round(actual, 2), limit.Wish));
        }
        return missed;
    }
}
