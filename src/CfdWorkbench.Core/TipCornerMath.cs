using System.Runtime.CompilerServices;

namespace CfdWorkbench.Core;

/// <summary>
/// One rounded tip corner under rule <see cref="TipCornerMath.RuleId"/>, in the plan plane, metres.
/// <see cref="Q"/> holds the six quintic control points as (y = η·half span, x).
/// </summary>
internal sealed record CornerBlend(string Rail, double[][] Q, double UT, double RadiusMeters, double CornerXMeters)
{
    /// <summary>The η where the blend leaves the authored edge (the tangent point).</summary>
    internal double TangentEta(double halfSpan) => Q[0][0] / halfSpan;
    /// <summary>x where the blend meets the tip line.</summary>
    internal double EndXMeters => Q[5][1];
    /// <summary>Length of tip edge the blend uses, from the corner point to the blend's end.</summary>
    internal double FootprintMeters => Math.Abs(EndXMeters - CornerXMeters);
}

/// <summary>One rounded tip corner as readers outside Core see it: the rail, the η where its blend leaves the edge, and its radius.</summary>
public sealed record TipBlendSpan(string Rail, double StartEta, double RadiusMeters);

public static partial class Planform
{
    /// <summary>The corner blends of <paramref name="source"/>, leading first; empty when both corners are sharp.</summary>
    public static IReadOnlyList<TipBlendSpan> TipBlends(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var parsed = FoilSource.Parse(source);
        if (!parsed.IsParsed || parsed.Definition is not { Kind: "foil" } definition)
            throw new ContractError(parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-PATCH");
        var plan = TipCornerMath.Effective(definition);
        return new[] { plan.Le, plan.Te }.OfType<CornerBlend>()
            .Select(blend => new TipBlendSpan(blend.Rail, blend.TangentEta(definition.HalfSpan), blend.RadiusMeters)).ToArray();
    }
}

/// <summary>The planform every compute reader uses: the authored edges with any corner blends joined on.</summary>
internal sealed record EffectivePlanform(Curve Leading, Curve Trailing, CornerBlend? Le, CornerBlend? Te)
{
    internal Curve Edge(string rail) => rail == "leading" ? Leading : Trailing;
    internal CornerBlend? Blend(string rail) => rail == "leading" ? Le : Te;
    /// <summary>How the edge meets the tip: 1 plain, 2 legacy vertical tangent (square-root), 3 corner blend (cube-root).</summary>
    internal int ContactOrder(string rail) => Blend(rail) is not null ? 3 : TipCapMath.IsVerticalTip(Edge(rail)) ? 2 : 1;
    internal bool HasCorners => Le is not null || Te is not null;
    /// <summary>The straight tip edge between the two blends (the corner chord when both corners are sharp).</summary>
    internal double FlatTipEdgeMeters => Trailing.Points[^1][1] - Leading.Points[^1][1];
}

/// <summary>
/// Rule cfdw-corner/1 (docs/specs/rounded-wing-tips.md A5.3, frozen): each rounded corner is a quintic Bézier blend that
/// leaves the authored edge with G2 contact at T and meets the tip line with zero curvature. T sits at arc length L back
/// from the corner along the authored edge; both legs measure s = |C′ − T|, where C′ is where the edge tangent at T meets
/// the tip line. The shape fraction a is fixed and b is read from a table over c = t̂·ŝ. L is sized so the blend's
/// tightest radius of curvature equals the stored radius. Every loop has a fixed count and no transcendental call is
/// made, so results are bit-identical across platforms. Changing anything here is a new rule id.
/// </summary>
internal static class TipCornerMath
{
    internal const string RuleId = "cfdw-corner/1";
    internal const double ShapeA = 1.0 / 6.0;
    internal const string BoundsCode = "DSL-TIP-CORNER-BOUNDS";

    /// <summary>RTIP2-COPY-06: a value the Round tip rule sets.</summary>
    internal const string RoundLockReason = "Set by Round tip";

    /// <summary>A typed tip chord whose flat edge did not settle within the fixed steps (Ruling 280).</summary>
    internal const string FlatUnsettledReason = "This tip chord could not be reached with these corner radii. Try a smaller corner radius.";
    // Rule 1 table: c = cos(turn from the edge tangent at T to the tip-edge direction) → b. Spike S5, 2026-11-30: the
    // smallest-footprint b whose |κ| has exactly one interior maximum, also at b − 0.01; one maximum at every quarter point.
    private static readonly double[] TableC =
        [0.95, 0.9, 0.85, 0.8, 0.75, 0.7, 0.65, 0.6, 0.55, 0.5, 0.45, 0.4, 0.35, 0.3, 0.25, 0.2, 0.15, 0.1, 0.05, 0.0,
         -0.05, -0.1, -0.15, -0.2, -0.25, -0.3, -0.35, -0.4, -0.45, -0.5, -0.55, -0.6, -0.65, -0.7, -0.75, -0.8];
    private static readonly double[] TableB =
        [0.6925, 0.685, 0.68, 0.6725, 0.6675, 0.66, 0.6525, 0.6475, 0.64, 0.6325, 0.625, 0.615, 0.6075, 0.6, 0.59, 0.58, 0.5725,
         0.5625, 0.5525, 0.54, 0.53, 0.52, 0.51, 0.4975, 0.4875, 0.475, 0.4625, 0.45, 0.435, 0.42, 0.4025, 0.385, 0.365, 0.3425,
         0.3175, 0.29];
    private const int ScanSamples = 256, GoldenSteps = 40, SizeSteps = 60, SearchSteps = 60, EdgeSamples = 64;
    private static readonly double Golden = (Math.Sqrt(5.0) - 1.0) / 2.0;
    private static readonly ConditionalWeakTable<Definition, EffectivePlanform> Cache = new();
    private static readonly ConditionalWeakTable<Definition, Dictionary<string, PlanEdge>> Edges = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> Rounds = new();
    private const int MostRounds = 256;

    /// <summary>The edge a compute reader uses: effective for leading/trailing, authored for every other channel.</summary>
    internal static Curve Edge(this Definition definition, string path) =>
        path is "leading" or "trailing" && definition.Kind == "foil" ? Effective(definition).Edge(path) : definition.Curves[path];

    /// <summary>The tip turns sharply enough to cluster spanwise stations: a legacy vertical tip tangent, a Bezier-sculpted outboard tip turn, or any rounded corner.</summary>
    internal static bool HasTipTurn(Definition definition) =>
        TipCapMath.HasVerticalTip(definition) ||
        TipCapMath.HasSculptedTipTurn(definition) ||
        (definition.Kind == "foil" && !definition.Corners.IsSharp);

    /// <summary>The effective planform, or null when the stored corners do not fit (the refusal Geometry.Assess reports).</summary>
    internal static EffectivePlanform? TryEffective(Definition definition)
    {
        try { return Effective(definition); }
        catch (ContractError refusal) when (refusal.Code is BoundsCode or "DSL-TIP-CHORD-MIN") { return null; }
    }

    internal static EffectivePlanform Effective(Definition definition)
    {
        if (definition.Kind != "foil" || definition.Corners.IsSharp)
            return new(definition.Curves["leading"], definition.Curves["trailing"], null, null);
        return Cache.GetValue(definition, Build);
    }

    internal static double RootChordMeters(Definition definition) =>
        definition.Curves["trailing"].Points[0][1] - definition.Curves["leading"].Points[0][1];

    /// <summary>The authored chord between the two corner points (the tip chord when both corners are sharp).</summary>
    internal static double CornerChordMeters(Definition definition) =>
        definition.Curves["trailing"].Points[^1][1] - definition.Curves["leading"].Points[^1][1];

    private static EffectivePlanform Build(Definition definition)
    {
        double rLe = definition.Corners.Leading, rTe = definition.Corners.Trailing;
        if (definition.Corners.Round) rLe = rTe = RoundRadiusMeters(definition);
        var le = rLe > 0 ? Blend(definition, "leading", rLe) ?? throw new ContractError(BoundsCode) : null;
        var te = rTe > 0 ? Blend(definition, "trailing", rTe) ?? throw new ContractError(BoundsCode) : null;
        var plan = new EffectivePlanform(
            le is null ? definition.Curves["leading"] : Join(definition, definition.Curves["leading"], le),
            te is null ? definition.Curves["trailing"] : Join(definition, definition.Curves["trailing"], te), le, te);
        if (plan.FlatTipEdgeMeters < TipChord.MinimumMeters(RootChordMeters(definition))) throw new ContractError(BoundsCode);
        return plan;
    }

    /// <summary>x where each edge meets the tip line for the given radii (0 = sharp); null when a blend does not fit.</summary>
    internal static double? FlatFor(Definition definition, double rLe, double rTe)
    {
        double? le = EndX(definition, "leading", rLe), te = EndX(definition, "trailing", rTe);
        return le is null || te is null ? null : te.Value - le.Value;
    }

    /// <summary>x where <paramref name="rail"/> meets the tip line with this radius (0 = sharp: the corner point); null when the blend does not fit.</summary>
    internal static double? EndX(Definition definition, string rail, double radius) =>
        radius > 0 ? Blend(definition, rail, radius)?.EndXMeters : definition.Curves[rail].Points[^1][1];

    private static bool Fits(Definition definition, double rLe, double rTe) =>
        FlatFor(definition, rLe, rTe) is { } flat && flat >= TipChord.MinimumMeters(RootChordMeters(definition));

    /// <summary>The largest radius on <paramref name="rail"/> that fits with the other corner as stored, truncated to 0.01 mm.</summary>
    internal static double MaxRadiusMeters(Definition definition, string rail)
    {
        Guard.Require(rail is "leading" or "trailing" && definition.Kind == "foil", "DSL-TARGET");
        string otherRail = rail == "leading" ? "trailing" : "leading";
        double other = definition.Corners.Round ? 0 : definition.Corners.For(otherRail);
        // The other corner is fixed: its end on the tip line is computed once, not per search step.
        double? otherEnd = other > 0 ? Blend(definition, otherRail, other)?.EndXMeters : definition.Curves[otherRail].Points[^1][1];
        if (otherEnd is not { } fixedEnd) return 0;
        double min = TipChord.MinimumMeters(RootChordMeters(definition));
        var edge = Prepare(definition, rail);
        bool FitsAt(double r)
        {
            if (Blend(edge, rail, r) is not { } blend) return false;
            return (rail == "leading" ? fixedEnd - blend.EndXMeters : blend.EndXMeters - fixedEnd) >= min;
        }
        double cap = edge.MinParameter() is { } u && SizedAt(edge, u) is { } widest ? widest.Radius : 0;
        if (!(cap > 0) || !FitsAt(cap * 1e-6)) return 0;
        double lo = 0, hi = cap;
        if (FitsAt(cap)) lo = cap;
        else
            for (int i = 0; i < SearchSteps; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (FitsAt(mid)) lo = mid; else hi = mid;
            }
        double truncated = Math.Floor(lo * 1e5) / 1e5;
        while (truncated > 0 && !FitsAt(truncated)) truncated -= 1e-5;
        return Math.Max(0, truncated);
    }

    /// <summary>Round tip: the common radius whose flat tip edge is the minimum tip chord (or the largest that fits).</summary>
    internal static double RoundRadiusMeters(Definition definition)
    {
        // The search takes tens of milliseconds, and one wing is parsed many times while it is measured: the radius is remembered by the two edges that it depends on.
        string edges = string.Join(',', new[] { "leading", "trailing" }.Select(name => definition.Curves[name]).SelectMany(c => c.Knots.Append(c.Degree).Concat(c.Points.SelectMany(p => p)))
            .Append(definition.HalfSpan).Select(v => BitConverter.DoubleToInt64Bits(v).ToString("x", System.Globalization.CultureInfo.InvariantCulture)));
        if (Rounds.TryGetValue(edges, out double known)) return known;
        double radius = SearchRoundRadius(definition);
        if (Rounds.Count >= MostRounds) Rounds.Clear();
        return Rounds[edges] = radius;
    }

    private static double SearchRoundRadius(Definition definition)
    {
        if (!Fits(definition, 0, 0)) throw new ContractError("DSL-TIP-CHORD-MIN");
        double cap = double.PositiveInfinity;
        var le = Prepare(definition, "leading");
        var te = Prepare(definition, "trailing");
        foreach (var edge in new[] { le, te })
            cap = Math.Min(cap, edge.MinParameter() is { } u && SizedAt(edge, u) is { } widest ? widest.Radius : 0);
        if (!(cap > 0)) throw new ContractError(BoundsCode);
        double min = TipChord.MinimumMeters(RootChordMeters(definition));
        bool FitsAt(double r) =>
            Blend(le, "leading", r) is { } a && Blend(te, "trailing", r) is { } b && b.EndXMeters - a.EndXMeters >= min;
        if (FitsAt(cap)) return cap;
        double lo = 0, hi = cap;
        for (int i = 0; i < SearchSteps; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (FitsAt(mid)) lo = mid; else hi = mid;
        }
        if (!(lo > 0)) throw new ContractError(BoundsCode);
        return lo;
    }

    /// <summary>The blend of <paramref name="rail"/> whose tightest radius is <paramref name="radius"/>, or null when it does not fit.</summary>
    internal static CornerBlend? Blend(Definition definition, string rail, double radius) =>
        Blend(Prepare(definition, rail), rail, radius);

    /// <summary>
    /// Sizing: the tangent parameter u_T is found by bisection on u between the inboard limit and the corner, because the
    /// blend shrinks as T moves toward the corner. This yields the same T as sizing by arc length, without inverting it.
    /// </summary>
    private static CornerBlend? Blend(PlanEdge edge, string rail, double radius)
    {
        if (!(radius > 0) || !double.IsFinite(radius)) return null;
        if (edge.MinParameter() is not { } uMin) return null;
        var widest = SizedAt(edge, uMin);
        if (widest is null || widest.Value.Radius < radius) return null;
        double lo = uMin, hi = 1;
        for (int i = 0; i < SizeSteps; i++)
        {
            double mid = 0.5 * (lo + hi);
            var sized = SizedAt(edge, mid);
            if (sized is not null && sized.Value.Radius < radius) hi = mid; else lo = mid;
        }
        if ((SizedAt(edge, lo) ?? SizedAt(edge, hi)) is not { } found) return null;
        // Post-checks (geometry review P2-5): the sizing converged, and the edge is not tighter than the blend inside it.
        if (Math.Abs(found.Radius - radius) > 1e-6 * radius) return null;
        if (edge.MaxCurvature(found.U, 1.0) * radius >= 1.0) return null;
        return new(rail, found.Q, found.U, radius, edge.Corner[1]);
    }

    /// <summary>
    /// The radius whose blend on <paramref name="rail"/> ends at <paramref name="endX"/> on the tip line (a radius-handle drag):
    /// a bisection on u, because the blend shrinks as T moves toward the corner, then one sizing. 0 at or outside the corner;
    /// the widest blend's radius past that blend's end.
    /// </summary>
    internal static double RadiusEndingAt(Definition definition, string rail, double endX)
    {
        var edge = Prepare(definition, rail);
        if (edge.MinParameter() is not { } uMin || SizedAt(edge, uMin) is not { } widest) return 0;
        double inward = rail == "leading" ? 1 : -1, corner = edge.Corner[1];
        double want = inward * (endX - corner);
        if (!(want > 0)) return 0;
        if (inward * (widest.Q[5][1] - corner) <= want) return widest.Radius;
        double lo = uMin, hi = 1;
        for (int i = 0; i < SearchSteps; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (edge.BlendAt(mid) is { } q && inward * (q[5][1] - corner) > want) lo = mid; else hi = mid;
        }
        return SizedAt(edge, lo)?.Radius ?? 0;
    }

    private static (double[][] Q, double U, double Radius)? SizedAt(PlanEdge edge, double u)
    {
        if (!(u < 1)) return null;
        var q = edge.BlendAt(u);
        if (q is null) return null;
        double kappa = MaxAbsCurvature(q);
        return kappa > 0 ? (q, u, 1.0 / kappa) : null;
    }

    /// <summary>b for rule 1 by linear interpolation over c; null outside the table (a turn too shallow or too sharp).</summary>
    internal static double? ShapeB(double c)
    {
        if (!(c <= TableC[0] && c >= TableC[^1])) return null;
        for (int i = 0; i < TableC.Length - 1; i++)
            if (c <= TableC[i] && c >= TableC[i + 1])
                return TableB[i] + (TableC[i] - c) / (TableC[i] - TableC[i + 1]) * (TableB[i + 1] - TableB[i]);
        return null;
    }

    /// <summary>Largest |κ| on a quintic: a fixed scan, then a golden-section refinement of every local maximum.</summary>
    internal static double MaxAbsCurvature(double[][] q)
    {
        var d1 = Derivative(q); var d2 = Derivative(d1);
        double K(double t) => Math.Abs(SignedCurvature(d1, d2, t));
        var samples = new double[ScanSamples + 1];
        for (int i = 0; i <= ScanSamples; i++) samples[i] = K((double)i / ScanSamples);
        double best = 0;
        for (int i = 0; i <= ScanSamples; i++)
        {
            bool left = i == 0 || samples[i] >= samples[i - 1], right = i == ScanSamples || samples[i] >= samples[i + 1];
            if (!left || !right) continue;
            double a = Math.Max(0, (i - 1.0) / ScanSamples), b = Math.Min(1, (i + 1.0) / ScanSamples);
            double x1 = b - Golden * (b - a), x2 = a + Golden * (b - a), f1 = K(x1), f2 = K(x2);
            for (int step = 0; step < GoldenSteps; step++)
            {
                if (f1 < f2) { a = x1; x1 = x2; f1 = f2; x2 = a + Golden * (b - a); f2 = K(x2); }
                else { b = x2; x2 = x1; f2 = f1; x1 = b - Golden * (b - a); f1 = K(x1); }
            }
            best = Math.Max(best, Math.Max(samples[i], Math.Max(f1, f2)));
        }
        return best;
    }

    // ---------- the effective curve: authored cubic on [0, u_T] degree-elevated to 5, then the blend on [u_T, 1] ----------

    private static Curve Join(Definition definition, Curve authored, CornerBlend blend)
    {
        double h = definition.HalfSpan;
        var (breaks, pieces) = Decompose(authored);
        var points = new List<double[]>();
        var knots = new List<double> { 0, 0, 0, 0, 0, 0 };
        for (int j = 0; j < pieces.Count; j++)
        {
            double u0 = breaks[j], u1 = breaks[j + 1];
            if (u0 >= blend.UT) break;
            var piece = pieces[j];
            if (u1 > blend.UT) piece = SplitLeft(piece, (blend.UT - u0) / (u1 - u0));
            var quintic = Elevate(Elevate(piece));
            for (int i = points.Count == 0 ? 0 : 1; i < quintic.Length; i++) points.Add(quintic[i]);
            double end = Math.Min(u1, blend.UT);
            for (int m = 0; m < 5; m++) knots.Add(end);
        }
        // The blend shares the last point (the tangent point) exactly; its tip-side points sit on η = 1 exactly.
        for (int i = 1; i <= 5; i++) points.Add(i >= 3 ? [1.0, blend.Q[i][1]] : [blend.Q[i][0] / h, blend.Q[i][1]]);
        knots.AddRange([1, 1, 1, 1, 1, 1]);
        Guard.Require(knots.Count == points.Count + 6, "DSL-PATCH");
        var ids = points.Select((_, index) => "~eff-" + index).ToArray();
        return new Curve(authored.Path, 5, knots.ToArray(), points.ToArray(), ids, [], 0, false, [], null, 0, 0, 0, 0) { Effective = true };
    }

    /// <summary>Bézier decomposition of a clamped B-spline by knot insertion: breakpoints and one control polygon per span.</summary>
    internal static (double[] Breaks, List<double[][]> Pieces) Decompose(Curve curve)
    {
        int p = curve.Degree;
        var knots = curve.Knots.ToList();
        var points = curve.Points.Select(point => (double[])point.Clone()).ToList();
        foreach (double u in curve.Knots.Where(k => k > 0 && k < 1).Distinct().ToArray())
            while (knots.Count(k => k == u) < p) InsertKnot(knots, points, p, u);
        var breaks = new List<double> { 0 };
        breaks.AddRange(knots.Where(k => k > 0 && k < 1).Distinct());
        breaks.Add(1);
        var pieces = new List<double[][]>();
        for (int j = 0; j < breaks.Count - 1; j++) pieces.Add(points.Skip(j * p).Take(p + 1).ToArray());
        return (breaks.ToArray(), pieces);
    }

    private static void InsertKnot(List<double> knots, List<double[]> points, int p, double u)
    {
        int k = knots.FindLastIndex(x => x <= u);
        var inserted = new List<double[]>();
        for (int i = k - p + 1; i <= k; i++)
        {
            double alpha = (u - knots[i]) / (knots[i + p] - knots[i]);
            inserted.Add([(1 - alpha) * points[i - 1][0] + alpha * points[i][0], (1 - alpha) * points[i - 1][1] + alpha * points[i][1]]);
        }
        points.RemoveRange(k - p + 1, p - 1);
        points.InsertRange(k - p + 1, inserted);
        knots.Insert(k + 1, u);
    }

    private static double[][] SplitLeft(double[][] piece, double t)
    {
        var work = piece.Select(point => (double[])point.Clone()).ToArray();
        var left = new double[piece.Length][];
        left[0] = work[0];
        for (int r = 1; r < piece.Length; r++)
        {
            for (int i = 0; i < piece.Length - r; i++)
                work[i] = [(1 - t) * work[i][0] + t * work[i + 1][0], (1 - t) * work[i][1] + t * work[i + 1][1]];
            left[r] = work[0];
        }
        return left;
    }

    private static double[][] Elevate(double[][] p)
    {
        int n = p.Length; // degree n-1 → n
        var q = new double[n + 1][];
        q[0] = p[0]; q[n] = p[n - 1];
        for (int i = 1; i < n; i++)
        {
            double f = (double)i / n;
            q[i] = [f * p[i - 1][0] + (1 - f) * p[i][0], f * p[i - 1][1] + (1 - f) * p[i][1]];
        }
        return q;
    }

    // ---------- Bézier helpers in the plan plane, points (y, x) ----------

    internal static double[][] Derivative(double[][] p)
    {
        int n = p.Length - 1;
        var d = new double[n][];
        for (int i = 0; i < n; i++) d[i] = [n * (p[i + 1][0] - p[i][0]), n * (p[i + 1][1] - p[i][1])];
        return d;
    }

    internal static double[] Point(double[][] p, double t)
    {
        var w = p.Select(point => (double[])point.Clone()).ToArray();
        for (int r = 1; r < w.Length; r++)
            for (int i = 0; i < w.Length - r; i++)
                w[i] = [(1 - t) * w[i][0] + t * w[i + 1][0], (1 - t) * w[i][1] + t * w[i + 1][1]];
        return w[0];
    }

    /// <summary>Signed curvature with cross(a, b) = a.y·b.x − a.x·b.y in (y, x) coordinates (left normal (−t.x, t.y)).</summary>
    internal static double SignedCurvature(double[][] d1, double[][] d2, double t)
    {
        var (ay, ax) = Evaluate(d1, t); var (by, bx) = Evaluate(d2, t);
        double speed = Math.Sqrt(ay * ay + ax * ax);
        return (ay * bx - ax * by) / (speed * speed * speed);
    }

    /// <summary>de Casteljau without allocation (the hot path of the sizing searches); degree ≤ 7.</summary>
    private static (double Y, double X) Evaluate(double[][] p, double t)
    {
        Span<double> y = stackalloc double[8], x = stackalloc double[8];
        int n = p.Length;
        for (int i = 0; i < n; i++) { y[i] = p[i][0]; x[i] = p[i][1]; }
        double s = 1 - t;
        for (int r = 1; r < n; r++)
            for (int i = 0; i < n - r; i++) { y[i] = s * y[i] + t * y[i + 1]; x[i] = s * x[i] + t * x[i + 1]; }
        return (y[0], x[0]);
    }

    /// <summary>The authored edge in the plan plane, built once per definition and rail (the searches reuse it).</summary>
    private static PlanEdge Prepare(Definition definition, string rail)
    {
        var edges = Edges.GetValue(definition, _ => new Dictionary<string, PlanEdge>(StringComparer.Ordinal));
        lock (edges)
        {
            if (edges.TryGetValue(rail, out var cached)) return cached;
            var curve = definition.Curves[rail];
            var (breaks, pieces) = Decompose(curve);
            double h = definition.HalfSpan;
            var plan = pieces.Select(piece => piece.Select(point => new[] { point[0] * h, point[1] }).ToArray()).ToList();
            return edges[rail] = new PlanEdge(curve.Path, h, breaks, plan, curve.Points[^2][0] * h, new[] { h, curve.Points[^1][1] });
        }
    }

    /// <summary>The authored edge in the plan plane (metres) with the arc-length and blend-construction primitives.</summary>
    private sealed class PlanEdge(string rail, double halfSpan, double[] breaks, List<double[][]> pieces, double lastInteriorY, double[] corner)
    {
        internal double[] Corner { get; } = corner;
        private readonly List<double[][]> d1 = pieces.Select(Derivative).ToList();
        private readonly List<double[][]> d2 = pieces.Select(piece => Derivative(Derivative(piece))).ToList();

        private (int Piece, double T) Locate(double u)
        {
            int j = 0;
            while (j < pieces.Count - 1 && u >= breaks[j + 1]) j++;
            return (j, (u - breaks[j]) / (breaks[j + 1] - breaks[j]));
        }

        private double Y(double u) { var (j, t) = Locate(u); return Point(pieces[j], t)[0]; }

        /// <summary>
        /// The smallest parameter a blend may start at: the blend may not start inboard of the last interior control
        /// point's η. The tangent point moves toward the corner as u grows, so the blend shrinks monotonically in u.
        /// </summary>
        internal double? MinParameter()
        {
            if (!(lastInteriorY < halfSpan)) return null;
            double lo = 0, hi = 1;
            for (int i = 0; i < SearchSteps; i++) { double mid = 0.5 * (lo + hi); if (Y(mid) < lastInteriorY) lo = mid; else hi = mid; }
            return hi < 1 ? hi : null;
        }

        internal double MaxCurvature(double u0, double u1)
        {
            double best = 0;
            for (int i = 0; i <= EdgeSamples; i++)
            {
                var (j, t) = Locate(u0 + (u1 - u0) * i / EdgeSamples);
                best = Math.Max(best, Math.Abs(SignedCurvature(d1[j], d2[j], t)));   // curvature is parameter-invariant
            }
            return best;
        }

        /// <summary>The rule-1 control points for a blend starting at u, or null when the construction does not apply.</summary>
        internal double[][]? BlendAt(double u)
        {
            var (j, t) = Locate(u);
            var T = Point(pieces[j], t);
            var v = Point(d1[j], t);
            double speed = Math.Sqrt(v[0] * v[0] + v[1] * v[1]);
            if (!(speed > 0)) return null;
            double ty = v[0] / speed, tx = v[1] / speed;
            if (!(ty > 0)) return null;                              // the edge must head outboard at T
            double kappa = SignedCurvature(d1[j], d2[j], t);
            double sy = 0, sx = rail == "leading" ? 1.0 : -1.0;       // tip-edge direction: aft for LE, forward for TE
            double c = ty * sy + tx * sx;
            if (ShapeB(c) is not { } b) return null;
            double s = (halfSpan - T[0]) / ty;                        // T → C′ along the tangent
            if (!(s > 0)) return null;
            double cx = T[1] + s * tx;
            double a = ShapeA, f2 = a + b * (1 - a), d = 1.25 * kappa * (a * s) * (a * s);
            double ny = -tx, nx = ty;                                 // left normal of (ty, tx) in (y, x)
            var q = new double[6][];
            q[0] = T;
            q[1] = [T[0] + a * s * ty, T[1] + a * s * tx];
            q[2] = [T[0] + f2 * s * ty + d * ny, T[1] + f2 * s * tx + d * nx];
            q[3] = [halfSpan, cx + (1 - f2) * s * sx];
            q[4] = [halfSpan, cx + (1 - a) * s * sx];
            q[5] = [halfSpan, cx + s * sx];
            // η must not decrease along the blend, and Q2 must stay inboard of the tip line (geometry review P2-4).
            if (!(q[0][0] <= q[1][0] && q[1][0] <= q[2][0] && q[2][0] < halfSpan)) return null;
            return q;
        }
    }
}
