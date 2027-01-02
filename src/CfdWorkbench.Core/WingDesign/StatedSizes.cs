using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>The sizes of stored requirements as limits, and the one way for an answer into them.</summary>
public static class StatedSizes
{
    /// <summary>
    /// Writes an answer into the requirements: what it speaks of goes (<see cref="WingLimit.GivesWayTo"/>), as does a size that nobody stated, and every
    /// other bound stands. The answer comes before them, for a reader that takes one value of a size.
    /// </summary>
    public static void Answer(List<FoilReqConstraint> envelope, FoilReqConstraint answer)
    {
        WingLimit[] said = [.. Of(answer)];
        int at = envelope.FindIndex(c => c.Key == answer.Key);
        FoilReqConstraint[] stand = [.. envelope.Where(c => c.Key == answer.Key).SelectMany(c =>
        {
            WingLimit[] limits = [.. Of(c)], left = [.. limits.Where(l => !said.Any(l.GivesWayTo))];
            // A range of areas is one entry with two ends, and each end stands or falls by itself.
            return limits.Length < 2 ? left.Select(_ => c)
                : left.Select(l => c with { Comparator = l.Relation == WingLimitRelation.AtMost ? "<=" : ">=", Quantity = new FoilReqQty(l.Value, "cm2"), Tag = new FoilReqTag("@stated") });
        })];
        envelope.RemoveAll(c => c.Key == answer.Key);
        envelope.InsertRange(at < 0 ? envelope.Count : at, [answer, .. stand]);
    }

    /// <summary>The limits that a stored size states; none when nobody stated it.</summary>
    public static IEnumerable<WingLimit> Of(FoilReqConstraint c)
    {
        if (c.Quantity is not { } size || c.IsUnknown) yield break;
        // The document holds the middle of a stated range of areas; its two ends stand in the tag.
        if (StudioBriefExtractor.StatedAreaRange(c.Tag) is { } range && c.Key == "target_area")
        {
            yield return new(WingLimitKind.Area, WingLimitRelation.AtLeast, range.LowCm2, "");
            yield return new(WingLimitKind.Area, WingLimitRelation.AtMost, range.HighCm2, "");
        }
        if (c.Tag.Kind != "@stated") yield break;
        (WingLimitKind Kind, double Value)? read = c.Key switch
        {
            "max_span" or "min_span" when size.TryToMeters(out double m) => (WingLimitKind.Span, m * 1000),
            "max_chord" when size.TryToMeters(out double m) => (WingLimitKind.RootChord, m * 1000),
            "min_tip_chord" when size.TryToMeters(out double m) => (WingLimitKind.TipChord, m * 1000),
            "target_area" when size.TryToSquareMeters(out double m2) => (WingLimitKind.Area, m2 * 1e4),
            "target_ar" when size.Unit is null => (WingLimitKind.AspectRatio, size.Value),
            "taper" when size.Unit is null => (WingLimitKind.TipChordRatio, size.Value * 100),
            _ => null
        };
        if (read is not { } limit) yield break;
        bool strict = c.Tag.Rationale == StudioBriefExtractor.StrictLimit;
        var relation = c.Comparator switch
        {
            "<=" or "<" => strict || c.Comparator == "<" ? WingLimitRelation.Below : WingLimitRelation.AtMost,
            ">=" or ">" => strict || c.Comparator == ">" ? WingLimitRelation.Above : WingLimitRelation.AtLeast,
            _ => WingLimitRelation.About
        };
        // Only the span is stored with a word on whether it is a wish; for the others "soft" says how a model weighs them.
        yield return new(limit.Kind, relation, Math.Round(limit.Value, 6), "") { Wish = c.Key == "max_span" && c.Priority?.Kind == "soft" };
    }
}
