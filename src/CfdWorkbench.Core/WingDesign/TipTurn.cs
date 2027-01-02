namespace CfdWorkbench.Core.WingDesign;

/// <summary>
/// The last step of the eight recipe outlines: both edges run to a small tip chord, and Round tip joins them, so that the outline turns into the
/// edge as the sheared ellipse does (<see cref="ShearedEllipse"/>). The human agreed to these eight outlines on 2027-01-02, as they stand in
/// docs/proof/recipe-tips. Everything inboard of the last two control points stays as the recipe draws it.
/// </summary>
public static class TipTurn
{
    /// <summary>A drawn tip that is wider than this over the turned one, in shares of the root chord, closes over the last two points. The widest of the agreed short turns is 0.108, of Bell.</summary>
    private const double LongestShortStep = 0.11;

    /// <summary>
    /// The most that the chord may shrink over the longer closing, which is that of Elliptical on the sheet, 5.25 times. A recipe with a wide tip closes less far:
    /// more would be a step that the lattice does not resolve (<c>WingShapeSteps</c>).
    /// </summary>
    private const double SteepestClosing = 5.3;

    /// <summary>
    /// The most that an edge may run in over the longer closing, for each metre of span, which is 1.05 for Elliptical on the sheet and a little more once its chords have grown. A wide tip that closed
    /// faster had strips that are swept past the limit of the lift method, and then all wings of a downwind brief left the order of the cards.
    /// </summary>
    private const double SteepestEdge = 1.06;

    /// <summary>The least room for the two corners: the tip chord over the smallest flat end that is allowed.</summary>
    private const double CornerRoom = 1.5;

    /// <summary>
    /// The tip chord over the root chord, and whether the last two points move (both edges then run nearly straight over the outer 5 % of the half
    /// span) or the last one alone. <c>Aft</c>: how far the middle of the tip moves aft, over the root chord. Only Elliptical has it: half a millimetre on the
    /// wing of the sheet, under the width of its line, which takes the steepest angle of its mesh from 65.1 to 64.4 degrees.
    /// </summary>
    private static (double Share, bool Straight, double Aft) Agreed(PlanformOutline outline) => outline switch
    {
        PlanformOutline.Tapered => (0.117894, false, 0),
        PlanformOutline.Elliptical => (0.088594, true, 0.00443),
        PlanformOutline.Bell => (0.090583, false, 0),
        PlanformOutline.ReflexHighAspect => (0.160512, false, 0),
        PlanformOutline.LowSweepHighCamber => (0.129986, true, 0),
        PlanformOutline.SweptInflectedSurf => (0.118539, false, 0),
        PlanformOutline.StraightMedian => (0.151748, false, 0),
        PlanformOutline.MoustacheSurf => (0.112436, true, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(outline), outline, "This outline has a tip of its own.")
    };

    /// <summary>The tip chord of the turned outline before its corners are rounded. It is never wider than the drawn one.</summary>
    /// <param name="least">The least tip chord that a person states, in metres, or 0.</param>
    public static double ChordMeters(PlanformOutline outline, double root, double drawn, double least) =>
        Math.Min(drawn, Math.Max(Agreed(outline).Share * root, Math.Max(least, CornerRoom * TipChord.MinimumMeters(root))));

    /// <summary>
    /// The edges to try, the agreed one first. Round tip refuses an edge that itself turns too tightly where the corner would begin; then the tip
    /// chord grows toward the drawn one, and after that the longer closing is tried.
    /// </summary>
    /// <param name="x">Where the control points stand, as shares of <paramref name="halfSpan"/> (m).</param>
    /// <param name="leastChord">The least tip chord that a person states, in metres, or 0.</param>
    internal static IEnumerable<(double[] Lead, double[] Trail)> Edges(PlanformOutline outline, double[] x, double[] lead, double[] trail, double halfSpan, double leastChord)
    {
        double root = trail[0] - lead[0], drawn = trail[^1] - lead[^1], chord = ChordMeters(outline, root, drawn, leastChord);
        bool straight = Agreed(outline).Straight;
        straight |= drawn - chord > LongestShortStep * root;
        const int Steps = 5;
        foreach (bool longer in straight ? [true] : new[] { false, true })
        {
            double inner = trail[^3] - lead[^3], room = 2 * SteepestEdge * (1 - x[^3]) * halfSpan;
            double least = longer ? Math.Min(drawn, Math.Max(chord, Math.Max(inner / SteepestClosing, inner - room))) : chord;
            for (int i = 0; i <= Steps; i++)
                yield return Closed(x, lead, trail, least + (drawn - least) * i / Steps, Agreed(outline).Aft * root, longer);
        }
    }

    private static (double[] Lead, double[] Trail) Closed(double[] x, double[] lead, double[] trail, double chord, double aft, bool straight)
    {
        double middle = (lead[^1] + trail[^1]) / 2 + aft;
        return (Edge(lead, middle - chord / 2), Edge(trail, middle + chord / 2));

        double[] Edge(double[] drawn, double end)
        {
            double[] edge = [.. drawn];
            edge[^1] = end;
            if (straight) edge[^2] = end + (edge[^3] - end) * (1 - x[^2]) / (1 - x[^3]);
            return edge;
        }
    }
}
