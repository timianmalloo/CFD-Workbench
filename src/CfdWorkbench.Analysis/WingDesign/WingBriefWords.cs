using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// One reading of the words of a brief for both paths: the document that the Studio stores, and the numbers of
/// <see cref="WingRequestReader"/>. Pure. A refused text throws and leaves nothing behind.
/// </summary>
public sealed record WingBriefWords(StudioBriefExtractionResult Extracted, WingRequest Request)
{
    /// <summary>The speeds of a brief that states none, and the ends for one that states a single speed.</summary>
    private static readonly double[] PresetSpeedsKn = [9.5, 14.0, 19.5];

    public static WingBriefWords Read(string words, FoilReq2Document? baseline)
    {
        var request = WingRequestReader.Read(words);
        // The extractor knows no decimal comma: it would take 5 kg out of "6,5 kg".
        var extracted = StudioBriefExtractor.ExtractFromPlainText(WingRequestReader.Settle(words), baseline);
        var envelope = extracted.Document.Envelope.ToList();
        var before = baseline?.Envelope ?? [];
        foreach (var kind in request.Limits.GroupBy(l => l.Kind))
            Hold(envelope, before, kind.Key, [.. kind]);
        return new(extracted with
        {
            MatchedAnyField = extracted.MatchedAnyField || request.Limits.Count > 0 || request.Speeds.Count > 0,
            Document = extracted.Document with { Envelope = envelope }
        }, request);
    }

    /// <summary>
    /// Every stated speed, in order. Two speeds get their middle, one gets the preset ends beside it, and none gets the preset
    /// speeds. Each of those is marked as added.
    /// </summary>
    public static IReadOnlyList<WingRequestSpeed> SpeedsOf(WingRequest? request)
    {
        var speeds = request?.Speeds.ToList() ?? [];
        static WingRequestSpeed Added(double kn) => new(kn, false, null);
        if (speeds.Count == 0) return [.. PresetSpeedsKn.Select(Added)];
        if (speeds.Count > 1) return speeds;
        double only = speeds[0].SpeedKn;
        if (only > PresetSpeedsKn[0]) speeds.Insert(0, Added(PresetSpeedsKn[0]));
        if (only < PresetSpeedsKn[^1]) speeds.Add(Added(PresetSpeedsKn[^1]));
        if (speeds.Count == 2) speeds.Insert(1, Added((speeds[0].SpeedKn + speeds[1].SpeedKn) / 2));
        return speeds;
    }

    /// <summary>Makes the document hold the stated limits. What the extractor read in the same way stays as it wrote it.</summary>
    private static void Hold(List<FoilReqConstraint> envelope, IReadOnlyList<FoilReqConstraint> before, WingLimitKind kind, WingLimit[] limits)
    {
        double? upper = limits.LastOrDefault(l => l.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost)?.Value;
        double? lower = limits.LastOrDefault(l => l.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast)?.Value;
        double? about = limits.LastOrDefault(l => l.Relation is WingLimitRelation.About)?.Value;
        switch (kind)
        {
            case WingLimitKind.Span: One("max_span", "<=", upper ?? about, q => q.TryToMeters(out double m) ? m * 1000 : double.NaN, v => new(v, "mm"), new("hard")); break;
            case WingLimitKind.TipChordRatio: One("taper", upper is null ? "~" : "<=", upper ?? about, q => q.Value * 100, v => new(v / 100, null), new("soft", 0.85)); break;
            case WingLimitKind.Area:
                double? held = CentimetresSquared(envelope.FirstOrDefault(c => c.Key == "target_area")?.Quantity);
                // Between two limits the extractor has chosen a target of its own. It stays when it meets both.
                bool chosen = upper is { } most && lower is { } least && held >= least && held <= most;
                if (!chosen) One("target_area", "~", about ?? (upper is { } u && lower is { } l ? (u + l) / 2 : upper ?? lower), q => CentimetresSquared(q) ?? double.NaN, v => new(v, "cm2"), new("soft", 0.85));
                break;
            case WingLimitKind.AspectRatio:
                var wanted = new List<(string Comparator, double Value)>();
                if (lower is { } lo) wanted.Add((">=", lo));
                if (upper is { } hi) wanted.Add(("<=", hi));
                if (wanted.Count == 0) wanted.Add(("~", about!.Value));
                var stated = envelope.Where(c => c.Key == "target_ar").ToArray();
                if (stated.Length == wanted.Count && stated.Zip(wanted).All(p => p.First.Comparator == p.Second.Comparator && Near(p.First.Quantity?.Value, p.Second.Value))) break;
                envelope.RemoveAll(c => c.Key == "target_ar");
                envelope.AddRange(wanted.Select(w => new FoilReqConstraint("target_ar", w.Comparator, new(w.Value, null), false, new("hard"), new("@stated"))));
                break;
        }

        void One(string key, string comparator, double? value, Func<FoilReqQty, double> read, Func<double, FoilReqQty> write, FoilReqPriority priority)
        {
            var now = envelope.FirstOrDefault(c => c.Key == key);
            if (value is { } v && now?.Quantity is { } q && now.Comparator == comparator && Near(read(q), v)) return;
            // A least span is no greatest one, so the constraint from before stands and the receipt names the value.
            var next = value is { } w ? new FoilReqConstraint(key, comparator, write(w), false, priority, new("@stated")) : before.FirstOrDefault(c => c.Key == key);
            envelope.RemoveAll(c => c.Key == key);
            if (next is not null) envelope.Add(next);
        }
    }

    private static bool Near(double? a, double b) => a is { } x && Math.Abs(x - b) <= 1e-6 * Math.Max(1, Math.Abs(b));

    private static double? CentimetresSquared(FoilReqQty? q) => q?.Unit switch { "cm2" => q.Value, "m2" => q.Value * 10_000, _ => null };
}
