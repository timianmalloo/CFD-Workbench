using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>What the arch of a built wing is, read from its bytes.</summary>
/// <param name="SteepestDeg">The steepest slope of the arch, up or down.</param>
/// <param name="CrestShare">The highest point over the root, over the half span. 0 for a wing that only droops.</param>
/// <param name="CrestEta">Where that point stands.</param>
/// <param name="TipShare">The height of the tip over the root, over the half span. Below 0 the tips droop.</param>
/// <param name="SurfaceOverProjected">The surface along the arch over the projected area. The stated area of a person is the projected one.</param>
public sealed partial record WingArch(double SteepestDeg, double CrestShare, double CrestEta, double TipShare, double SurfaceOverProjected)
{
    /// <summary>The height of the crest of a gull over its half span. The human's number (2026-12-31), and the one place that holds it.</summary>
    public const double GullCrest = 0.05;
    /// <summary>How far the tips of a gull stand below the root, over the half span.</summary>
    public const double GullTipDrop = 0.08;

    /// <summary>The angle of a gull from the root straight to the tip, as every arch angle is meant.</summary>
    public static double GullAngleDeg => -Math.Round(Math.Atan(GullTipDrop) / PlacementRule.RadiansPerDegree, 1);

    /// <summary>The steepest slope up to which the straight-beam estimate is shown. A threshold of the structures lens and no standard.</summary>
    public const double BeamMostDeg = 25;

    // The arch has knots of its own: the common ones stand at the tip, and between root and 37 % they leave one cubic, which would bend
    // sharply behind a crest at 30 %. Both rows are the arch of least bending with a level root, once with a crest of 1 at 30 % and a level
    // tip and once with a tip of 1 and no crest, so that any crest and any drop is their sum.
    private static readonly double[] Inner = [0.12, 0.24, 0.36, 0.5, 0.68, 0.84];
    private static readonly double[] Crest = [0.0, 0.0, 0.33631, 1.06877, 0.96109, 0.81208, 0.57752, 0.29326, 0.09771, 0.0];
    private static readonly double[] Tip = [0.0, 0.0, 0.00167, 0.00538, -0.00932, 0.09782, 0.3279, 0.65183, 0.88393, 1.0];

    internal static (double[] Knots, double[] X, double[] Height) GullChannel(double halfSpan)
    {
        double[] knots = [0, 0, 0, 0, .. Inner, 1, 1, 1, 1];
        return (knots, [.. Enumerable.Range(0, Crest.Length).Select(i => (knots[i + 1] + knots[i + 2] + knots[i + 3]) / 3)], [.. Crest.Zip(Tip, (c, t) => halfSpan * (GullCrest * c - GullTipDrop * t))]);
    }

    public static WingArch Of(byte[] source)
    {
        var parsed = FoilSource.Parse(source);
        if (parsed.Definition is not { Kind: "foil" } wing) throw new ContractError("DSL-PATCH");
        const int Steps = 800;
        double steepest = 0, crest = 0, at = 0, flat = 0, along = 0, root = Height(0), before = root, chordBefore = WingEstimates.Chord(wing, 0);
        double Height(double eta) => WingEstimates.OrdinateAt(wing.Curves["dihedral"], eta);
        for (int i = 1; i <= Steps; i++)
        {
            double eta = i / (double)Steps, height = Height(eta), chord = WingEstimates.Chord(wing, eta), run = wing.HalfSpan / Steps, rise = height - before, mean = 0.5 * (chord + chordBefore);
            steepest = Math.Max(steepest, Math.Atan2(Math.Abs(rise), run) / PlacementRule.RadiansPerDegree);
            if (height - root > crest) (crest, at) = (height - root, eta);
            flat += mean * run;
            along += mean * Math.Sqrt(run * run + rise * rise);
            (before, chordBefore) = (height, chord);
        }
        return new(steepest, crest / wing.HalfSpan, at, (Height(1) - root) / wing.HalfSpan, along / flat);
    }

    // A gull is a wing here: no seagulls, no Gullane, and no doors of a car.
    [GeneratedRegex(@"\bgull(?:[\s-]*wing(?:s|ed)?)?\b(?![\s-]*(?:wing(?:ed)?[\s-]+)?doors?\b)|\bsea-?gull[\s-]+(?:wing|dihedral|arch|shape)\w*|\bmoustache\b|\bmustache\b|\bpoly-?hedral\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Names();

    /// <summary>True when these words ask for a gull and do not refuse it.</summary>
    internal static bool IsGullAskedFor(string words) => ShapeWish.IsAskedFor(words, Names());

    // "A 5 percent gull", "on the gull go with 5%", "a gull wing with a crest of 20 mm". A value with a name of its own behind it ("3 % camber") is no height of the gull.
    private const string Share = @"(?<value>\d+(?:[.,]\d+)?)\s*(?:(?<share>%|percent\b|per\s+cent\b)|mm\b)", GullName = @"(?:sea-?)?gull(?:[\s-]*wings?)?";
    [GeneratedRegex(Share + @"\s+(?:high\s+|true\s+)?" + GullName + @"\b|\b" + GullName + @"(?:\s+(?:wing|arch|shape|dihedral|go|with|at|of|by|to|the|an?|is|rises?|crest|height|about|around))*\s+" + Share
        + @"(?=\s*(?:$|[.,;:!?)\n]|high\b|height\b|crest\b|rise\b|and\b|with\b|at\b|above\b|of\s+(?:the\s+)?half\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeightPhrase();

    /// <summary>Whether <paramref name="value"/> is stated in these words as the height of a gull that is asked for, and is the height that Workbench draws. Null when it is no such height.</summary>
    public static bool? DrawsHeight(string? brief, double value)
    {
        if (!AsksForGull(brief)) return null;
        var said = HeightPhrase().Matches(WingRequestReader.WithoutQuotations(brief!)).FirstOrDefault(m => double.TryParse(m.Groups["value"].Value.Replace(',', '.'), CultureInfo.InvariantCulture, out double read) && Math.Abs(read - value) < 1e-9);
        return said is null ? null : said.Groups["share"].Success && Math.Abs(value - 100 * GullCrest) < 1e-9;
    }

    internal static IEnumerable<string> GullsAskedFor(string words) => ShapeWish.AskedFor(words, Names());

    /// <summary>The gull or the drooped tips in words, for a card and the command line: percent of the half span first, the millimetres beside it (Ruling 444 D4). Null for every other arch.</summary>
    public string? Words(double halfSpanMm) => !IsGull ? TipShare < -0.01 ? string.Create(CultureInfo.InvariantCulture, $"Drooped tips: the leading edge of the tip stands {-100 * TipShare:0.0} % of the half span ({-TipShare * halfSpanMm:0} mm) below the root.") : null // COPY-2660
        : string.Create(CultureInfo.InvariantCulture, $"Gull: the leading edge stands highest {100 * CrestShare:0.0} % of the half span ({CrestShare * halfSpanMm:0} mm) above the root, at {100 * CrestEta:0} % of the half span. The tips stand {100 * Math.Abs(TipShare):0.0} % ({Math.Abs(TipShare) * halfSpanMm:0} mm) {(TipShare < 0 ? "below" : "above")} the root. Workbench chose to measure it so, and that can change."); // COPY-2474

    /// <summary>The highest point stands inside the half span, and the arch falls behind it. A wing that rises to its tip is no gull.</summary>
    public bool IsGull => CrestShare > 0.005 && CrestEta < 0.98 && CrestShare - TipShare > 0.01;

    public static bool AsksForGull(string? brief) => !string.IsNullOrWhiteSpace(brief) && IsGullAskedFor(WingRequestReader.WithoutQuotations(brief));
}
