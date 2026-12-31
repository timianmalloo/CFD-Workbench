using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// How one end of a corner blend joins on: metres, radians, and curvature in 1/m. <paramref name="ControlErrorMeters"/> is how
/// far the stored control points are from the ones a smooth join needs, and <paramref name="RoundingBoundMeters"/> how far
/// binary64 arithmetic alone can put them. When the stored points agree, the curvatures are those of the exact join.
/// </summary>
public sealed record WingJoinReading(double PositionGapMeters, double TangentRadians, double CurvatureBefore, double CurvatureAfter,
    double ControlErrorMeters, double RoundingBoundMeters);

/// <summary>
/// One corner of a draft, measured. <see cref="Refusal"/> is null when the corner is rounded. A corner with no radius is not
/// called sharp: an outline can also be curved by its edge, and only a corner radius is measured.
/// </summary>
public sealed record WingCornerCheck(string Rail, double RadiusMeters, double? BlendLengthMeters, WingJoinReading? EdgeJoin,
    WingJoinReading? TipJoin, double? LargestSurfaceErrorMeters, string? Refusal);

/// <summary>
/// The rounding of a draft, measured on its own outline and on both placed surfaces (design-council-native-design, round r4,
/// part 5). The placed points are compared with the certificate's enclosure. Both use one transform and one reader of the
/// channels, so the outline and the chord line are also recovered from the points by an inverse that is written here, with
/// outline, twist and elevation read from the record by <see cref="ExactCurve"/>.
/// </summary>
public static class WingRoundingCheck
{
    /// <summary>The product's own radius step.</summary>
    public const double MinRadiusMeters = 1e-5;
    public const double PositionToleranceMeters = 1e-8;
    public const double TangentToleranceRadians = 1e-8;
    public const double CurvatureTolerance = 1e-9;
    public const string NoCornerRadius = "no-corner-radius";
    public const string RadiusTooSmall = "radius-too-small";
    public const string JoinNotSmooth = "join-not-smooth";
    public const string SurfaceOff = "surface-off-outline";
    public const string NotReadable = "not-readable";

    private static readonly double[] BlendFractions = [0.005, 0.1, 0.25, 0.5, 0.75, 0.9, 0.995];
    private static readonly double[] ChordFractions = [0, 0.5, 1];

    public static IReadOnlyList<WingCornerCheck> Measure(byte[] source, GeometryCertificate certificate, double? leadingMinMeters, double? trailingMinMeters,
        int workers, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(certificate);
        var view = Planform.View(source, "draft", 0);
        var blends = Planform.TipBlends(source).ToDictionary(b => b.Rail, StringComparer.Ordinal);
        var result = new List<WingCornerCheck>(2);
        foreach (string rail in new[] { "leading", "trailing" })
        {
            double least = Math.Max(MinRadiusMeters, (rail == "leading" ? leadingMinMeters : trailingMinMeters) ?? 0);
            if (!blends.TryGetValue(rail, out var blend))
            {
                result.Add(new(rail, 0, null, null, null, null, NoCornerRadius));
                continue;
            }
            var curve = rail == "leading" ? view.Leading : view.Trailing;
            var outline = curve.Outline ?? curve;
            double length = Math.Abs(outline.Points[^1].Ordinate - curve.Points[^1].Ordinate);
            var joins = Joins(curve, outline);
            double? error = null;
            string? refusal = blend.RadiusMeters < least ? RadiusTooSmall : null;
            if (joins is null) refusal ??= NotReadable;
            else if (!Smooth(joins.Value.Edge) || !Smooth(joins.Value.Tip)) refusal ??= JoinNotSmooth;
            double[] etas = BlendFractions.Select(f => blend.StartEta + f * (1 - blend.StartEta)).ToArray();
            try
            {
                var placed = Placement.PlacedSections(source, etas, ChordFractions, cancellation);
                var stations = Stations(source);
                var errors = new double[placed.Count];
                var refused = new ContractError?[placed.Count];
                Parallel.For(0, placed.Count, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = cancellation }, i =>
                {
                    try
                    {
                        errors[i] = SurfaceError([placed[i]], stations, view.HalfSpanMeters, (eta, x, upper) => Geometry.PointAt(certificate, eta, x, upper, cancellationToken: cancellation));
                    }
                    catch (ContractError failure) { refused[i] = failure; }
                });
                // The geometry core reports a stop as its own refusal.
                cancellation.ThrowIfCancellationRequested();
                if (refused.FirstOrDefault(f => f is not null) is { } first) throw first;
                error = errors.Max();
                if (!(error <= PositionToleranceMeters)) refusal ??= SurfaceOff;
            }
            catch (ContractError) { refusal ??= NotReadable; }
            result.Add(new(rail, blend.RadiusMeters, length, joins?.Edge, joins?.Tip, error, refusal));
        }
        return result;
    }

    /// <summary>True when position, tangent and curvature agree within the limits. NaN never agrees.</summary>
    internal static bool Smooth(WingJoinReading join) =>
        join.PositionGapMeters <= PositionToleranceMeters && join.TangentRadians <= TangentToleranceRadians && join.ControlErrorMeters <= join.RoundingBoundMeters &&
        Math.Abs(join.CurvatureBefore - join.CurvatureAfter) <= CurvatureTolerance * Math.Max(1, Math.Abs(join.CurvatureBefore));

    // Half an ulp for each of the few steps that make a control point: split, elevation, blend, division by the half span.
    private const decimal RoundingSteps = 32;
    private const decimal HalfUlp = 1.1102230246251565e-16m;

    /// <summary>
    /// The two ends of the blend. A small blend has control legs of micrometres in coordinates of half a metre, and a curvature
    /// taken from their difference is mostly rounding. So the control points of an exact join are built here from the authored
    /// edge, in decimal arithmetic and in the axes of the join: position, tangent and curvature of the edge fix where the points
    /// before the join and the distance of the second point after it from the tangent must be. The stored points must agree
    /// within what binary64 can do to them. The curvatures are then read from the exact points. Null when the outline has no
    /// blend piece.
    /// </summary>
    internal static (WingJoinReading Edge, WingJoinReading Tip)? Joins(CurveView authored, CurveView outline)
    {
        ArgumentNullException.ThrowIfNull(authored);
        ArgumentNullException.ThrowIfNull(outline);
        int degree = outline.Degree, join = outline.Points.Count - 1 - degree, last = outline.Points.Count - 1;
        if (degree < 3 || join < degree || authored.Degree < 2) return null;
        decimal halfSpan = ExactCurve.Exact(authored.Points[^1].SpanMeters);
        var edge = ExactCurve.Of(authored, halfSpan);
        var stored = ExactCurve.Of(outline, halfSpan);
        for (int i = 1; i <= degree; i++)
            if (stored.Knot(join + i) != stored.Knot(join + 1)) return null;
        decimal knot = stored.Knot(join + 1), piece = knot - stored.Knot(join);
        var (at, d1, d2) = edge.Jet(knot);
        decimal speed = ExactCurve.Sqrt(Dot(d1, d1));
        if (piece <= 0 || speed <= 0) return null;
        (decimal U, decimal V) along = (d1.U / speed, d1.V / speed), across = (-along.V, along.U);
        decimal curvature = Cross(along, (d2.U / speed, d2.V / speed)) / speed;

        decimal scale = Math.Max(halfSpan, outline.Points.Max(q => Math.Abs(ExactCurve.Exact(q.Ordinate))));
        decimal bound = RoundingSteps * HalfUlp * scale;
        // Before the join the outline is the edge itself: 5 (Q0 - Q-1) / L = C' and 20 (Q0 - 2 Q-1 + Q-2) / L² = C''.
        (decimal U, decimal V) near = (at.U - piece / degree * d1.U, at.V - piece / degree * d1.V);
        decimal second = piece * piece / (degree * (degree - 1));
        (decimal U, decimal V) far = (2 * near.U - at.U + second * d2.U, 2 * near.V - at.V + second * d2.V);
        // After it, the first point lies on the tangent at any distance, and that distance fixes how far the second is from it.
        var first = Minus(stored.Point(join + 1), at);
        var next = Minus(stored.Point(join + 2), at);
        decimal leg = Dot(first, along);
        if (leg <= 0) return null;
        decimal needed = curvature * leg * leg * degree / (degree - 1);
        decimal error = new[]
        {
            Length(Minus(stored.Point(join - 1), near)), Length(Minus(stored.Point(join - 2), far)),
            Math.Abs(Dot(first, across)), Math.Abs(Dot(next, across) - needed)
        }.Max();
        bool agree = error <= bound;
        decimal offset = agree ? needed : Dot(next, across);
        var edgeJoin = new WingJoinReading((double)Length(Minus(stored.Point(join), at)), Math.Atan2((double)Math.Abs(Dot(first, across)), (double)leg),
            (double)EndCurvature(degree, Minus(at, near), Minus(near, far)), (double)-EndCurvature(degree, (leg, 0), (Dot(next, along) - leg, offset)),
            (double)error, (double)bound);

        // The tip line runs along the chord. It has no curvature, and the blend must end on it in its direction.
        var final = Minus(stored.Point(last), stored.Point(last - 1));
        decimal finalLeg = Length(final);
        if (finalLeg <= 0) return null;
        var tipJoin = new WingJoinReading((double)Math.Abs(stored.Point(last).U - halfSpan), Math.Atan2((double)Math.Abs(final.U), (double)Math.Abs(final.V)),
            (double)EndCurvature(degree, final, Minus(stored.Point(last - 1), stored.Point(last - 2))), 0, 0, (double)bound);
        return (edgeJoin, tipJoin);
    }

    /// <summary>(n-1)/n · (inner leg × end leg) / |end leg|³, divided leg by leg so that no digits are lost.</summary>
    private static decimal EndCurvature(int degree, (decimal U, decimal V) endLeg, (decimal U, decimal V) innerLeg)
    {
        decimal length = Length(endLeg);
        return (degree - 1m) / degree * Cross((innerLeg.U / length, innerLeg.V / length), (endLeg.U / length, endLeg.V / length)) / length;
    }

    private static (decimal U, decimal V) Minus((decimal U, decimal V) a, (decimal U, decimal V) b) => (a.U - b.U, a.V - b.V);
    private static decimal Cross((decimal U, decimal V) a, (decimal U, decimal V) b) => a.U * b.V - a.V * b.U;
    private static decimal Dot((decimal U, decimal V) a, (decimal U, decimal V) b) => a.U * b.U + a.V * b.V;
    private static decimal Length((decimal U, decimal V) a) => ExactCurve.Sqrt(Dot(a, a));

    /// <summary>Outline, elevation and twist at any station, read from the record and not from the placement frame.</summary>
    internal static Func<double, (double Leading, double Trailing, double Elevation, double TwistDegrees)> Stations(byte[] source)
    {
        var view = Planform.View(source, "draft", 0);
        ExactCurve leading = ExactCurve.Of(view.Leading.Outline ?? view.Leading, 1), trailing = ExactCurve.Of(view.Trailing.Outline ?? view.Trailing, 1),
            elevation = ExactCurve.Of(Channels.View(source, "dihedral", "draft", 0), 1), twist = ExactCurve.Of(Channels.View(source, "twist", "draft", 0), 1);
        return eta =>
        {
            decimal at = ExactCurve.Exact(eta);
            return ((double)leading.OrdinateAt(at), (double)trailing.OrdinateAt(at), (double)elevation.OrdinateAt(at), (double)twist.OrdinateAt(at));
        };
    }

    /// <summary>
    /// The largest distance of any placed point from the certificate's enclosure and from the outline that is recovered from
    /// it. Each profile starts at the origin of its chord line, so the nose must lie on that line: this is where a displacement
    /// along the normal shows. Infinity when the upper surface is not above the lower one at mid-chord.
    /// </summary>
    internal static double SurfaceError(IReadOnlyList<PlacedSection> placed,
        Func<double, (double Leading, double Trailing, double Elevation, double TwistDegrees)> stationAt, double halfSpanMeters, Func<double, double, bool, PlacedPointEnclosure> certified)
    {
        double worst = 0;
        void Take(double error) => worst = double.IsNaN(error) ? double.PositiveInfinity : Math.Max(worst, error);
        foreach (var section in placed)
        {
            var (leading, trailing, elevation, twist) = stationAt(section.Eta);
            double angle = VortexLattice.ToRadians(twist), sin = Math.Sin(angle), cos = Math.Cos(angle);
            double Across(Point3 p) => (p.X - leading) * sin + (p.Z - elevation) * cos;
            for (int i = 0; i < ChordFractions.Length; i++)
                foreach (bool upper in new[] { true, false })
                {
                    var p = (upper ? section.Upper : section.Lower)[i];
                    double along = (p.X - leading) * cos - (p.Z - elevation) * sin;
                    Take(Math.Abs(along - ChordFractions[i] * (trailing - leading)));
                    Take(Math.Abs(p.Y - section.Eta * halfSpanMeters));
                    var box = certified(section.Eta, ChordFractions[i], upper);
                    Take(Outside(p.X, box.X));
                    Take(Outside(p.Y, box.Y));
                    Take(Outside(p.Z, box.Z));
                }
            Take(Math.Abs(Across(section.Upper[0])));
            Take(Math.Abs(Across(section.Lower[0])));
            if (!(Across(section.Upper[1]) > Across(section.Lower[1]))) Take(double.PositiveInfinity);
        }
        return worst;
    }

    private static double Outside(double value, EnclosedOrdinate box) => Math.Max(0, Math.Max(box.Lower - value, value - box.Upper));
}
