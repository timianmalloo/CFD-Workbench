using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>How one end of a corner blend joins on: metres, radians, and curvature in 1/m.</summary>
public sealed record WingJoinReading(double PositionGapMeters, double TangentRadians, double CurvatureBefore, double CurvatureAfter);

/// <summary>
/// One corner of a draft, measured. <see cref="Refusal"/> is null when the corner is rounded. A corner with no radius is not
/// called sharp: an outline can also be curved by its edge, and only a corner radius is measured.
/// </summary>
public sealed record WingCornerCheck(string Rail, double RadiusMeters, double? BlendLengthMeters, WingJoinReading? EdgeJoin,
    WingJoinReading? TipJoin, double? LargestSurfaceErrorMeters, string? Refusal);

/// <summary>
/// The rounding of a draft, measured on its own outline and on both placed surfaces (design-council-native-design, round r4,
/// part 5). The placed points are compared with the certificate's enclosure and, because both use one transform, the outline
/// is also recovered from them by an inverse that is written here and shares nothing with it.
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

    public static IReadOnlyList<WingCornerCheck> Measure(byte[] source, GeometryCertificate certificate, double? minRadiusMeters,
        int workers, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(certificate);
        var view = Planform.View(source, "draft", 0);
        var blends = Planform.TipBlends(source).ToDictionary(b => b.Rail, StringComparer.Ordinal);
        double least = Math.Max(MinRadiusMeters, minRadiusMeters ?? 0);
        var result = new List<WingCornerCheck>(2);
        foreach (string rail in new[] { "leading", "trailing" })
        {
            if (!blends.TryGetValue(rail, out var blend))
            {
                result.Add(new(rail, 0, null, null, null, null, NoCornerRadius));
                continue;
            }
            var curve = rail == "leading" ? view.Leading : view.Trailing;
            var outline = curve.Outline ?? curve;
            double length = Math.Abs(outline.Points[^1].Ordinate - curve.Points[^1].Ordinate);
            var joins = Joins(outline);
            double? error = null;
            string? refusal = blend.RadiusMeters < least ? RadiusTooSmall : null;
            if (joins is null) refusal ??= NotReadable;
            else if (!Smooth(joins.Value.Edge) || !Smooth(joins.Value.Tip)) refusal ??= JoinNotSmooth;
            double[] etas = BlendFractions.Select(f => blend.StartEta + f * (1 - blend.StartEta)).ToArray();
            try
            {
                var placed = Placement.PlacedSections(source, etas, ChordFractions, cancellation);
                var errors = new double[placed.Count];
                var refused = new ContractError?[placed.Count];
                Parallel.For(0, placed.Count, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = cancellation }, i =>
                {
                    try
                    {
                        errors[i] = SurfaceError([placed[i]], eta => Placement.Frame(source, eta), eta => (AftAt(view.Leading, eta), AftAt(view.Trailing, eta)),
                            view.HalfSpanMeters, (eta, x, upper) => Geometry.PointAt(certificate, eta, x, upper, cancellationToken: cancellation));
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
        join.PositionGapMeters <= PositionToleranceMeters && join.TangentRadians <= TangentToleranceRadians &&
        Math.Abs(join.CurvatureBefore - join.CurvatureAfter) <= CurvatureTolerance * Math.Max(1, Math.Abs(join.CurvatureBefore));

    /// <summary>
    /// The two ends of the blend, read from the control points of the effective outline in plan metres. The blend is its last
    /// Bezier piece, so the end tangents are the end legs and the end curvature is (n-1)/n · (leg × next leg) / |leg|³.
    /// Null when the outline has no such piece.
    /// </summary>
    internal static (WingJoinReading Edge, WingJoinReading Tip)? Joins(CurveView outline)
    {
        ArgumentNullException.ThrowIfNull(outline);
        int degree = outline.Degree, join = outline.Points.Count - 1 - degree;
        if (degree < 2 || join < degree) return null;
        double knot = outline.Knots[join + 1];
        for (int i = 1; i <= degree; i++)
            if (outline.Knots[join + i] != knot) return null;
        (double Y, double X) P(int i) => (outline.Points[i].SpanMeters, outline.Points[i].Ordinate);
        (double Y, double X) Leg(int from) => (P(from + 1).Y - P(from).Y, P(from + 1).X - P(from).X);
        double Curvature((double Y, double X) end, (double Y, double X) turnFrom, (double Y, double X) turnTo) =>
            (degree - 1.0) / degree * Cross(turnFrom, turnTo) / Math.Pow(Math.Sqrt(Dot(end, end)), 3);

        var before = Planform.CurvatureAt(outline, knot, CurveSide.Before);
        var after = Planform.CurvatureAt(outline, knot, CurveSide.After);
        double gap = Math.Sqrt(Math.Pow(before.SpanMeters - after.SpanMeters, 2) + Math.Pow(before.Aft - after.Aft, 2));
        var arrive = Leg(join - 1);
        var leave = Leg(join);
        var edge = new WingJoinReading(gap, Angle(arrive, leave), Curvature(arrive, Leg(join - 2), arrive), Curvature(leave, leave, Leg(join + 1)));

        // The tip line runs along the chord. It has no curvature, and the blend must end on it in its direction.
        int last = outline.Points.Count - 1;
        var final = Leg(last - 1);
        var tip = new WingJoinReading(Math.Abs(outline.Points[last].Eta - 1) * outline.Points[last].SpanMeters,
            Angle(final, (0, Math.Sign(final.X))), Curvature(final, Leg(last - 2), final), 0);
        return (edge, tip);
    }

    private static double Cross((double Y, double X) a, (double Y, double X) b) => a.Y * b.X - a.X * b.Y;
    private static double Dot((double Y, double X) a, (double Y, double X) b) => a.Y * b.Y + a.X * b.X;

    /// <summary>The angle between two directions. A zero leg has no direction and reads NaN.</summary>
    private static double Angle((double Y, double X) a, (double Y, double X) b) =>
        Dot(a, a) > 0 && Dot(b, b) > 0 ? Math.Atan2(Math.Abs(Cross(a, b)), Dot(a, b)) : double.NaN;

    /// <summary>
    /// The largest distance of any placed point from the certificate's enclosure and from the outline that is recovered from
    /// it. Infinity when the upper surface is not above the lower one at mid-chord.
    /// </summary>
    internal static double SurfaceError(IReadOnlyList<PlacedSection> placed, Func<double, StationFrame> frameAt,
        Func<double, (double Leading, double Trailing)> outlineAt, double halfSpanMeters, Func<double, double, bool, PlacedPointEnclosure> certified)
    {
        double worst = 0;
        void Take(double error) => worst = double.IsNaN(error) ? double.PositiveInfinity : Math.Max(worst, error);
        foreach (var section in placed)
        {
            var frame = frameAt(section.Eta);
            var (leading, trailing) = outlineAt(section.Eta);
            double angle = frame.TwistDegrees * Math.PI / 180, sin = Math.Sin(angle), cos = Math.Cos(angle);
            double Across(Point3 p) => (p.X - leading) * sin + (p.Z - frame.ElevationMeters) * cos;
            for (int i = 0; i < ChordFractions.Length; i++)
                foreach (bool upper in new[] { true, false })
                {
                    var p = (upper ? section.Upper : section.Lower)[i];
                    double along = (p.X - leading) * cos - (p.Z - frame.ElevationMeters) * sin;
                    Take(Math.Abs(along - ChordFractions[i] * (trailing - leading)));
                    Take(Math.Abs(p.Y - section.Eta * halfSpanMeters));
                    var box = certified(section.Eta, ChordFractions[i], upper);
                    Take(Outside(p.X, box.X));
                    Take(Outside(p.Y, box.Y));
                    Take(Outside(p.Z, box.Z));
                }
            if (!(Across(section.Upper[1]) > Across(section.Lower[1]))) Take(double.PositiveInfinity);
        }
        return worst;
    }

    private static double Outside(double value, EnclosedOrdinate box) => Math.Max(0, Math.Max(box.Lower - value, value - box.Upper));

    private static double AftAt(CurveView curve, double eta)
    {
        var outline = curve.Outline ?? curve;
        return Planform.CurvatureAt(outline, Planform.ParameterAtEta(outline, eta)).Aft;
    }
}
