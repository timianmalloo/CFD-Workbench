using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>
/// The outline of a wave wing as a person describes it: an ellipse whose chords all end at one near-straight trailing edge, so that the
/// leading edge alone sweeps back in a curve (Ruling 435). Its last tenth eases forward to a small tip with two rounded corners.
/// </summary>
public static partial class ShearedEllipse
{
    // Fitted to an ellipse inboard and to the shares of a real wave wing near the tip, within 1.1 mm at a root chord of 115 mm. The last two
    // knots stand close to the tip, so that the closing chord is one smooth curve; the radius of the leading edge there is 137 to 160 mm.
    private static readonly double[] Inner = [0.5, 0.9, 0.92];
    /// <summary>The control points of both edges aft of the nose of the root, as shares of the root chord. The first five of the trailing edge stand on one line, so it is straight to 90 % of the half span.</summary>
    private static readonly double[] Lead = [0, 0, 0.07802, 0.3157, 0.65205, 0.73949, 0.8466], Trail = [1, 1, 1, 1, 1, 0.97974, 0.95660];

    /// <summary>The chord at the tip line before the corners are rounded, over the root chord.</summary>
    public static double TipShare => Trail[^1] - Lead[^1];

    /// <summary>The sweep of the quarter-chord line from root to tip, for a half span of <paramref name="halfSpan"/>. The outline has it; nothing sets it.</summary>
    public static double SweepDeg(double rootChord, double halfSpan) => Math.Atan2(rootChord * (0.75 * Lead[^1] + 0.25 * Trail[^1] - 0.25), halfSpan) / PlacementRule.RadiansPerDegree;

    internal static (double[] Knots, double[] X, double[] Lead, double[] Trail) Rails(double rootChord)
    {
        double[] knots = [0, 0, 0, 0, .. Inner, 1, 1, 1, 1];
        double[] x = [.. Enumerable.Range(0, Lead.Length).Select(i => (knots[i + 1] + knots[i + 2] + knots[i + 3]) / 3)];
        return (knots, x, [.. Lead.Select(v => v * rootChord)], [.. Trail.Select(v => v * rootChord)]);
    }

    /// <summary>
    /// The corners of this outline: 90 % of the largest radii that leave the flat end its least length, so that a small change of the edges
    /// still fits. The trailing corner takes 28 % of the tip chord, enough to be seen, and the leading corner the rest.
    /// </summary>
    internal static TipCorners CornersOf(Definition sharp, double rootChord, double leastLeading, double leastTrailing)
    {
        double chord = TipCornerMath.CornerChordMeters(sharp), room = 1 - TipChord.MinimumMeters(rootChord) / chord;
        const double trailing = 0.28, share = 0.9;
        double lead = sharp.Curves["leading"].Points[^1][1], trail = sharp.Curves["trailing"].Points[^1][1];
        double le = share * TipCornerMath.RadiusEndingAt(sharp, "leading", lead + (room - trailing) * chord), te = share * TipCornerMath.RadiusEndingAt(sharp, "trailing", trail - trailing * chord);
        static double Rounded(double metres) => Math.Floor(metres * 1e5) / 1e5;
        return new(Math.Max(Rounded(le), leastLeading), Math.Max(Rounded(te), leastTrailing), false);
    }

    // The plain word brings it too: an ellipse, an elliptical outline, "make it elliptical". A lift or a load that is spread as an ellipse is no outline.
    [GeneratedRegex(@"(?<!\b(?:lift|load(?:s|ing)?|distribution|circulation|downwash|fuselage|mast)\b(?:(?!\b(?:and|with|but|on|from|use|want)\b)[^.,;\n]){0,40})\b(?:ellipse\b(?![\s-]+(?:of\s+|like\s+|shaped\s+)?(?:lift|load|circulation))|elliptic(?:al)?[\s-]+(?:front[\s-]+)?(?:outline|plan(?:form)?|wing|foil|shape)s?\b(?!\s+(?:lift|load))|elliptic(?:al)?(?=\s*(?:$|[.,;!?\n]|(?:please|and|with|but|this\s+time|for\s+me|in\s+(?:plan|outline|shape))\b)))|\b(?:shear(?:ed)?|sheer(?:ed)?|swept(?:[\s-]+back)?|raked)[\s-]+(?:back\s+)?ellip\w*|\b(?:trailing|back|rear)[\s-]+edge\b(?!\s+(?:of|on)\s+my\b)[^.,;\n]{0,24}\bstraight(?:er)?\b|\bstraight(?:er)?\s+(?:trailing|back|rear)[\s-]+edge\b|\b(?:leading|front)[\s-]+edge\b[^.,;\n]{0,24}\b(?:more\s+(?:rake|curv\w*|sweep)|curves)\b|\bmore\s+(?:rake|curv\w*|sweep)\s+(?:on|in|at)\s+(?:the\s+)?(?:leading|front)[\s-]+edge\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Names();

    /// <summary>True when these words describe this outline and do not refuse it. A quotation is left out by the caller.</summary>
    internal static bool IsAskedFor(string words) => ShapeWish.IsAskedFor(words, Names());

    internal static IEnumerable<string> AskedFor(string words) => ShapeWish.AskedFor(words, Names());
}

/// <summary>The words of a brief that a recipe draws. Every other wish stays in the list of what is not used.</summary>
public static class WingOutlineWords
{
    public static bool AsksForShearedEllipse(string? brief) => !string.IsNullOrWhiteSpace(brief) && ShearedEllipse.IsAskedFor(WingRequestReader.WithoutQuotations(brief));

    /// <summary>The wishes that the outline of the first wing meets.</summary>
    public static IReadOnlyList<string> UsedOf(IReadOnlyList<string> wishes) => [.. wishes.Where(ShearedEllipse.IsAskedFor)];

    /// <summary>The wishes that the arch of the wings meets.</summary>
    public static IReadOnlyList<string> GullOf(IReadOnlyList<string> wishes) => [.. wishes.Where(WingArch.IsGullAskedFor)];

    /// <summary>All words that bring the outline: the wishes, and the names in a sentence that holds a number, which is no wish.</summary>
    public static IReadOnlyList<string> OutlineIn(string? brief, IReadOnlyList<string> wishes) => WithNames(UsedOf(wishes), brief, ShearedEllipse.AskedFor);

    /// <summary>All words that bring the gull, in the same way.</summary>
    public static IReadOnlyList<string> GullIn(string? brief, IReadOnlyList<string> wishes) => WithNames(GullOf(wishes), brief, WingArch.GullsAskedFor);

    private static IReadOnlyList<string> WithNames(IReadOnlyList<string> used, string? brief, Func<string, IEnumerable<string>> names) => string.IsNullOrWhiteSpace(brief) ? used
        : [.. used, .. names(WingRequestReader.WithoutQuotations(brief)).Where(n => !used.Any(u => u.Contains(n, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase)];
}
