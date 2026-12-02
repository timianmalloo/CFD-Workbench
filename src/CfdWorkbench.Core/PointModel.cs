namespace CfdWorkbench.Core;

public enum PointRole { RootEnd, RootHandle, Control, AnchorHandle, Anchor, TipHandle, TipEnd, Nose, NoseHandle, TrailingEnd, TrailingHandle }
public enum TangentKind { Corner, Smooth, Symmetric, Horizontal, Vertical, Angle }
public enum PointFreedom { Fixed, SpanOnly, ValueOnly, Free }

public static class PointModel
{
    // The five editable channels.
    public static IReadOnlySet<string> EditableCurves { get; } = new HashSet<string>(Channels.Names, StringComparer.Ordinal);
}

public sealed record PointView(string Curve, string Id, int Index, double Eta, double SpanMeters, double Ordinate,
    PointRole Role, string? AnchorId, TangentKind? Kind, PointFreedom Freedom, IReadOnlyList<string> Locks, double? AngleDegrees = null);
public sealed record PlanSample(double SpanMeters, double Ordinate);
public sealed record CombTooth(double SpanMeters, double Ordinate, double NormalSpan, double NormalAft,
    double Curvature, bool BreakBefore);

public readonly record struct HandleTargetPoint(double SpanMeters, double Ordinate);
/// <summary>
/// A rounded tip corner as the plan view draws it: the blend's tightest radius, the tangent point where it leaves the
/// authored edge (η, x) and the radius handle where it meets the tip line (η = 1, x). Derived, never stored.
/// </summary>
public sealed record TipCornerView(double RadiusMeters, double TangentEta, PlanSample Tangent, PlanSample Handle);

/// <summary>
/// One channel for the plan view. <see cref="Knots"/> and <see cref="Points"/> are the authored curve (what an edit moves);
/// <see cref="Samples"/> trace the effective outline, which differs from the authored rail only inside a corner blend.
/// <see cref="Outline"/> is that effective curve itself when a corner is rounded (its control points are derived, never
/// handles), so the curvature comb reads the rounded outline; null when the edge is its own outline.
/// </summary>
public sealed record CurveView(string Curve, int Ceiling, IReadOnlyList<double> Knots,
    IReadOnlyList<PointView> Points, IReadOnlyList<PlanSample> Samples, TipCornerView? Corner = null, CurveView? Outline = null)
{
    /// <summary>The B-spline degree implied by the clamped knot vector and the control points.</summary>
    public int Degree => Knots.Count - Points.Count - 1;
}
public sealed record PlanformView(string SourceHash, string Basis, long Generation, string Version,
    double HalfSpanMeters, CurveView Leading, CurveView Trailing, IReadOnlyList<AuthoredAssignment> Stations)
{
    /// <summary>The planform has `corners round`: the Round tip rule sets the radii and the flat tip edge (Ruling 280).</summary>
    public bool RoundTip { get; init; }
}
public sealed record ProbeReading(double Eta, double SpanMeters, double LeadingAftMeters, double TrailingAftMeters,
    double ChordMeters);

public static partial class Planform
{
    public static PlanformView View(byte[] source, string basis, long generation)
    {
        ArgumentNullException.ThrowIfNull(source);
        var parsed = FoilSource.Parse(source);
        if (!parsed.IsParsed || parsed.Definition is not { Kind: "foil" } definition)
            throw new ContractError(parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-PATCH");
        int ceiling = definition.Version is "4.1" or "4.2" or "4.3" ? 16 : 10;
        return new(parsed.SourceHash, basis, generation, definition.Version, definition.HalfSpan,
            Project(definition, "leading", ceiling), Project(definition, "trailing", ceiling), parsed.Authored().Assignments)
        { RoundTip = definition.Corners.Round };
    }

    public static ProbeReading Probe(PlanformView view, double eta)
    {
        ArgumentNullException.ThrowIfNull(view);
        // Ruling 280: a reading is of the real (rounded) outline; at η = 1 that is the blend's end on the tip line.
        double leading = OutlineAftAt(view.Leading, eta, view.HalfSpanMeters);
        double trailing = OutlineAftAt(view.Trailing, eta, view.HalfSpanMeters);
        return new(eta, eta * view.HalfSpanMeters, leading, trailing, trailing - leading);
    }

    public static HandleTargetPoint HandleTarget(PlanformView view, string curve, string handleId, double angleDegrees, double lengthMeters)
    {
        ArgumentNullException.ThrowIfNull(view);
        var rail = curve == "leading" ? view.Leading : view.Trailing;
        var handle = rail.Points.Single(point => point.Id == handleId);
        var anchor = rail.Points.Single(point => point.Id == handle.AnchorId);
        var (sin, cos) = PlacementRule.SinCosDegrees(angleDegrees);
        double span = cos * lengthMeters;
        double aft = sin * lengthMeters;
        if (handle.Index < anchor.Index) { span = -span; aft = -aft; }
        return new(anchor.SpanMeters + span, anchor.Ordinate + aft);
    }

    private static TangentKind MapKind(string kind) => kind switch
    {
        "symmetric" => TangentKind.Symmetric,
        "smooth" => TangentKind.Smooth,
        "horizontal" => TangentKind.Horizontal,
        "vertical" => TangentKind.Vertical,
        "angle" => TangentKind.Angle,
        _ => TangentKind.Corner
    };

    internal static CurveView Project(Definition definition, string name, int ceiling)
    {
        var curve = definition.Curves[name];
        bool mirror = definition.Locks.Any(item => item.Kind == "root_mirror" && item.Channel.Text == name);
        bool verticalTip = name is "leading" or "trailing" &&
            curve.Tangents.Any(item => item.Id == curve.Ids[^1] && item.Kind == "vertical");
        var anchors = new bool[curve.Points.Length];
        for (int index = 0; index < anchors.Length; index++)
            anchors[index] = FoilSource.IsAnchor(curve.Knots, curve.Points.Length, curve.Degree, index);
        var points = new PointView[curve.Points.Length];
        for (int index = 0; index < points.Length; index++)
        {
            bool anchor = anchors[index];
            bool neighbor = (index > 0 && anchors[index - 1]) || (index + 1 < anchors.Length && anchors[index + 1]);
            var role = Role(index, points.Length, anchor, neighbor);
            string? anchorId = role switch
            {
                PointRole.RootHandle => curve.Ids[0],
                PointRole.TipHandle => curve.Ids[^1],
                PointRole.AnchorHandle when index > 0 && anchors[index - 1] => curve.Ids[index - 1],
                PointRole.AnchorHandle => curve.Ids[index + 1],
                _ => null
            };
            TangentKind? kind = null;
            int row = anchor ? Array.FindIndex(curve.Tangents, item => item.Id == curve.Ids[index]) : -1;
            if (anchor) kind = row < 0 ? TangentKind.Corner : MapKind(curve.Tangents[row].Kind);
            else if (index == points.Length - 1 && verticalTip) kind = TangentKind.Vertical;
            var freedom = Freedom(name, index, points.Length, mirror, verticalTip);
            string[] locks = definition.Locks.Where(item => item.Channel.Text == name &&
                (item.Kind == "root_mirror" ? index < 2 : item.Id is null || item.Id.String == curve.Ids[index]))
                .Select(item => item.Kind).Distinct().ToArray();
            double eta = curve.Points[index][0];
            double? angle = anchor && row >= 0 ? curve.Tangents[row].Angle : null;
            points[index] = new(name, curve.Ids[index], index, eta, eta * definition.HalfSpan, curve.Points[index][1],
                role, anchorId, kind, freedom, locks, angle);
        }
        // Points are the authored curve (what an edit moves); the samples trace the effective outline. Corners that do not
        // fit leave the authored outline drawn and no corner view: Geometry.Assess reports that refusal.
        var plan = name is "leading" or "trailing" ? TipCornerMath.TryEffective(definition) : null;
        var outline = plan?.Edge(name) ?? curve;
        int spans = 0;
        for (int span = outline.Degree; span < outline.Points.Length; span++)
            if (outline.Knots[span] < outline.Knots[span + 1]) spans++;
        int per = 8;
        if (spans > 0)
            while (per + (spans - 1) * (per - 1) < 64) per++;
        var samples = new List<PlanSample>();
        bool firstSpan = true;
        for (int span = outline.Degree; span < outline.Points.Length; span++)
        {
            if (outline.Knots[span] >= outline.Knots[span + 1]) continue;
            double start = outline.Knots[span], end = outline.Knots[span + 1];
            for (int step = firstSpan ? 0 : 1; step < per; step++)
            {
                double t = start + step / (double)(per - 1) * (end - start);
                var place = Evaluate(outline.Knots, outline.Points, outline.Degree, t, definition.HalfSpan);
                samples.Add(new(place.Span, place.Aft));
            }
            firstSpan = false;
        }
        var blend = plan?.Blend(name);
        return new(name, ceiling, curve.Knots, points, samples, blend is null ? null : CornerOf(blend, definition.HalfSpan),
            blend is null ? null : OutlineOf(name, ceiling, outline, samples, definition.HalfSpan));
    }

    private static CurveView OutlineOf(string name, int ceiling, Curve outline, IReadOnlyList<PlanSample> samples, double halfSpan)
    {
        var points = outline.Points.Select((point, index) => new PointView(name, $"outline-{index}", index, point[0], point[0] * halfSpan,
            point[1], PointRole.Control, null, null, PointFreedom.Fixed, [])).ToArray();
        return new(name, ceiling, outline.Knots, points, samples);
    }

    private static TipCornerView CornerOf(CornerBlend blend, double halfSpan) =>
        new(blend.RadiusMeters, blend.TangentEta(halfSpan), new(blend.Q[0][0], blend.Q[0][1]), new(halfSpan, blend.EndXMeters));

    private static PointRole Role(int index, int count, bool anchor, bool neighbor)
    {
        if (index == 0) return PointRole.RootEnd;
        if (index == 1) return PointRole.RootHandle;
        if (index == count - 1) return PointRole.TipEnd;
        if (index == count - 2) return PointRole.TipHandle;
        if (anchor) return PointRole.Anchor;
        if (neighbor) return PointRole.AnchorHandle;
        return PointRole.Control;
    }

    private static PointFreedom Freedom(string curve, int index, int count, bool mirror, bool verticalTip)
    {
        if (index == 0 && curve is "leading" or "dihedral") return PointFreedom.Fixed;
        if (index == count - 1 || index == 0) return PointFreedom.ValueOnly;
        if (index == count - 2 && verticalTip) return PointFreedom.ValueOnly;
        if (index == 1 && mirror) return PointFreedom.SpanOnly;
        return PointFreedom.Free;
    }

    private static (double Span, double Aft) Evaluate(double[] knots, double[][] points, int degree, double t, double halfSpan)
    {
        var jet = SplineBasis.Evaluate(knots, degree, t);
        double eta = 0, aft = 0;
        for (int index = 0; index < points.Length; index++)
        {
            eta += jet.N[index] * points[index][0];
            aft += jet.N[index] * points[index][1];
        }
        return (eta * halfSpan, aft);
    }

    private static double[] Knots(CurveView curve) => curve.Knots as double[] ?? curve.Knots.ToArray();

    /// <summary>The blend's last control points all sit on the tip line (η = 1), so η does not identify a point there: the tip reads the blend's end.</summary>
    private static double OutlineAftAt(CurveView curve, double eta, double halfSpan) =>
        curve.Outline is not { } outline ? AftAt(curve, eta, halfSpan)
        : eta >= 1 && curve.Corner is { } corner ? corner.Handle.Ordinate
        : AftAt(outline, eta, halfSpan);

    private static double AftAt(CurveView curve, double eta, double halfSpan)
    {
        // Span scaling is not part of the inversion. The shared evaluator inverts η directly.
        _ = halfSpan;
        var points = new double[curve.Points.Count][];
        for (int index = 0; index < points.Length; index++)
            points[index] = [curve.Points[index].Eta, curve.Points[index].Ordinate];
        return ChannelEvaluator.Value(Knots(curve), curve.Degree, points, eta);
    }
}

public sealed record ChannelUnit(string Curve, string SiUnit, string DisplayUnit, double Quantum,
    double NudgeFine, double NudgePlain, double NudgeCoarse, double? RowTolerance,
    double? DomainLower, double? DomainUpper, string HandleTyping);

public static class Channels
{
    public static readonly string[] Names = ["leading", "trailing", "dihedral", "twist", "thickness"];
    public const string AngleAndLength = "AngleAndLength";
    public const string SpanAndValue = "SpanAndValue";

    public static string Family(string curve) => curve is "leading" or "trailing" ? "rail" : curve;

    public static CurveView View(byte[] source, string curve, string basis, long generation)
    {
        _ = basis;
        _ = generation;
        ArgumentNullException.ThrowIfNull(source);
        var (definition, ceiling) = Open(source);
        if (!definition.Curves.ContainsKey(curve)) throw new ContractError("DSL-TARGET");
        return Planform.Project(definition, curve, ceiling);
    }

    public static ChannelUnit Unit(string curve) => curve switch
    {
        "leading" or "trailing" => Length(curve, null, null, null),
        "dihedral" => Length(curve, 1e-6, null, null),
        "twist" => new("twist", "deg", "°", 1e-5, 0.01, 0.1, 1, 1e-6,
            -Geometry.TwistDomainDegrees, Geometry.TwistDomainDegrees, SpanAndValue),
        "thickness" => new("thickness", "1", "%", 1e-7, 1e-4, 1e-3, 1e-2, 1e-8,
            Geometry.ThicknessDomain.Lower, Geometry.ThicknessDomain.Upper, SpanAndValue),
        _ => throw new ContractError("DSL-TARGET")
    };

    internal static (Definition Definition, int Ceiling) Open(byte[] source)
    {
        var parsed = FoilSource.Parse(source);
        if (!parsed.IsParsed || parsed.Definition is not { Kind: "foil" } definition)
            throw new ContractError(parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-PATCH");
        return (definition, definition.Version is "4.1" or "4.2" or "4.3" ? 16 : 10);
    }

    private static ChannelUnit Length(string curve, double? rowTolerance, double? lower, double? upper) =>
        new(curve, "m", "mm", 1e-6, 1e-5, 1e-4, 1e-3, rowTolerance, lower, upper,
            curve is "twist" or "thickness" ? SpanAndValue : AngleAndLength);
}
