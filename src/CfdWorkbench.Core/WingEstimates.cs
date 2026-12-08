using System.Diagnostics;

namespace CfdWorkbench.Core;

/// <summary>One <c>estimates.compute</c> measurement. A missing run is not a zero.</summary>
public sealed record EstimateCompute(string Name, double DurationMilliseconds, int IntervalCount, int Iterations, string Outcome);

/// <summary>
/// Derived wing quantities. Never stored. <see cref="Basis"/> is <c>accepted</c> or <c>preview</c>,
/// and <see cref="Generation"/> is the source generation the value was computed from.
/// </summary>
public sealed record WingEstimates(
    double SpanMeters,
    double RootChordMeters,
    double TipChordMeters,
    double MeanChordMeters,
    double MacMeters,
    double MaxThicknessRatio,
    double AspectRatio,
    double AreaSquareMeters,
    string Basis,
    long Generation,
    bool Converged,
    EstimateCompute Compute)
{
    /// <summary>Full overall span including 3D rounded tip caps when <c>tip rounded</c> is active; equals <see cref="SpanMeters"/> for <c>tip open</c>.</summary>
    public double OverallSpanMeters { get; init; } = SpanMeters;

    public static WingEstimates From(byte[] source, string basis, long generation)
    {
        var timer = Stopwatch.StartNew();
        var definition = RequireFoil(source);
        var plan = TipCornerMath.Effective(definition);
        var leading = plan.Leading;
        var trailing = plan.Trailing;
        int intervals = SpanCount(leading) + SpanCount(trailing);
        double chordIntegral = IntegrateOrdinate(trailing) - IntegrateOrdinate(leading);
        double span = 2 * definition.HalfSpan;
        double area = span * chordIntegral;
        var squared = IntegrateSquare(leading, trailing, TerminalExponent(plan));
        // Validity is per quantity: mean chord and aspect ratio need only a finite positive area (a crossing
        // draft has none); only MAC also needs the squared-chord integral to converge.
        bool hasArea = double.IsFinite(area) && area > 0 && double.IsFinite(span) && span > 0;
        double mean = hasArea ? area / span : double.NaN;
        double aspect = hasArea ? span * span / area : double.NaN;
        double mac = hasArea && squared.Converged ? span * squared.Integral / area : double.NaN;
        double tipEta = definition.Assignments.Length == 0 ? 1 : definition.Assignments[^1].Eta;
        double tipChordAtOne = Chord(definition, 1);
        double tipThicknessAtOne = OrdinateAt(definition.Curves["thickness"], 1);
        double overallSpan = definition.Tip == "rounded"
            ? span + 2.0 * TipCapMath.MaxCapProtrusionMeters(tipChordAtOne, tipThicknessAtOne, definition.TipCapRatio)
            : span;
        timer.Stop();
        string outcome = hasArea && squared.Converged ? "ok" : "not-converged";
        return new(span, Chord(definition, 0), Chord(definition, tipEta), mean, mac, MaxOrdinate(definition.Curves["thickness"]),
            aspect, area, basis, generation, squared.Converged, new("estimates.compute", timer.Elapsed.TotalMilliseconds, intervals, squared.Iterations, outcome))
        {
            OverallSpanMeters = overallSpan
        };
    }

    public static double ChordMeters(byte[] source, double eta) => Chord(RequireFoil(source), eta);

    private static Definition RequireFoil(byte[] source)
    {
        var parsed = FoilSource.Parse(source);
        if (!parsed.IsParsed || parsed.Definition is not { Kind: "foil" } definition)
            throw new ContractError(parsed.Diagnostics.Count > 0 ? parsed.Diagnostics[0].Code : "DSL-PATCH");
        return definition;
    }

    internal static double Chord(Definition definition, double eta) =>
        OrdinateAt(definition.Edge("trailing"), eta) - OrdinateAt(definition.Edge("leading"), eta);

    /// <summary>
    /// The exponent n of the terminal substitution η = 1 − (1 − η_last)·sⁿ: the least common multiple of the two rails'
    /// contact orders (1 plain, 2 legacy vertical tangent, 3 corner blend), so chord(η) is smooth in s at the tip (spec A5.5).
    /// </summary>
    internal static int TerminalExponent(EffectivePlanform plan) =>
        (plan.ContactOrder("leading"), plan.ContactOrder("trailing")) switch
        {
            (1, var order) => order,
            (var order, 1) => order,
            (var a, var b) when a == b => a,
            _ => 6
        };

    // ∫x dη = ∫x(u)·η′(u) du, degree 2p−1 on each span, so p-point Gauss–Legendre is exact up to round-off.
    private static double IntegrateOrdinate(Curve curve)
    {
        int degree = curve.Degree;
        int count = curve.Points.Length;
        double sum = 0;
        for (int span = degree; span < count; span++)
        {
            double start = curve.Knots[span], end = curve.Knots[span + 1];
            if (!(end > start)) continue;
            sum += Quadrature(degree, start, end, parameter =>
            {
                var jet = SplineBasis.Evaluate(curve.Knots, degree, parameter);
                double ordinate = 0, dAbscissa = 0;
                for (int i = 0; i < count; i++)
                {
                    ordinate += jet.N[i] * curve.Points[i][1];
                    dAbscissa += jet.D1[i] * curve.Points[i][0];
                }
                return ordinate * dAbscissa;
            });
        }
        return sum;
    }

    // ∫leading·trailing dη mixes two parameterisations, so it is adaptive in η over both rails' knot images.
    private static (double Integral, int Iterations, bool Converged) IntegrateSquare(Curve leading, Curve trailing, int exponent)
    {
        var breaks = new List<double> { 0, 1 };
        void Images(Curve curve)
        {
            for (int span = curve.Degree; span <= curve.Points.Length; span++)
                breaks.Add(Math.Clamp(Abscissa(curve, curve.Knots[span]), 0, 1));
        }
        Images(leading);
        Images(trailing);
        breaks.Sort();
        double total = 0;
        int iterations = 1;
        bool converged = true;
        double previous = breaks[0];
        for (int index = 1; index < breaks.Count; index++)
        {
            double end = breaks[index];
            if (end - previous <= 1e-15) continue;
            (double Value, int Iterations, bool Converged) piece;
            if (exponent > 1 && end == 1.0)
            {
                // Exact substitution η = 1 − (1 − η_last)·sⁿ removes the tip's (1 − η)^{1/2} or ^{1/3} contact analytically.
                // sⁿ⁻¹ is a product loop, not Math.Pow (Ruling 156).
                double spanLen = 1.0 - previous;
                piece = Adaptive(0.0, 1.0, s =>
                {
                    double power = 1.0;
                    for (int k = 1; k < exponent; k++) power *= s;
                    double eta = 1.0 - spanLen * power * s;
                    double chord = OrdinateByValues(trailing, eta) - OrdinateByValues(leading, eta);
                    return chord * chord * exponent * spanLen * power;
                });
            }
            else
            {
                piece = Adaptive(previous, end, eta =>
                {
                    double chord = OrdinateByValues(trailing, eta) - OrdinateByValues(leading, eta);
                    return chord * chord;
                });
            }
            total += piece.Value;
            iterations = Math.Max(iterations, piece.Iterations);
            converged &= piece.Converged;
            previous = end;
        }
        return (total, iterations, converged);
    }

    // A short handle beside an anchor makes dη/du ≈ 0 at a piece end, so chord²(η) is near-singular there and the
    // Gauss ladder alone does not agree (D-4). Bisect such a piece; each half gets half the absolute tolerance.
    // Iterations reports the deepest level reached plus the ladder steps at that leaf. The fixed depth cap bounds
    // the worst case at 2^MaxBisectionDepth leaves per piece; the measured per-frame cost is estimatesP95Ms.
    private const int MaxBisectionDepth = 8;

    private static (double Value, int Iterations, bool Converged) Adaptive(double start, double end, Func<double, double> f) =>
        Adaptive(start, end, f, tolerance: double.NaN, depth: 0);

    private static (double Value, int Iterations, bool Converged) Adaptive(double start, double end, Func<double, double> f, double tolerance, int depth)
    {
        int[] orders = [4, 8, 12, 16];
        double previous = Quadrature(orders[0], start, end, f);
        for (int step = 1; step < orders.Length; step++)
        {
            double next = Quadrature(orders[step], start, end, f);
            double limit = double.IsNaN(tolerance) ? 1e-9 * Math.Max(Math.Max(Math.Abs(previous), Math.Abs(next)), 1e-30) : tolerance;
            if (Math.Abs(next - previous) <= limit) return (next, depth + step + 1, true);
            previous = next;
        }
        if (depth == MaxBisectionDepth) return (previous, depth + orders.Length, false);
        double childTolerance = 0.5 * (double.IsNaN(tolerance) ? 1e-9 * Math.Max(Math.Abs(previous), 1e-30) : tolerance);
        double mid = 0.5 * (start + end);
        var left = Adaptive(start, mid, f, childTolerance, depth + 1);
        var right = Adaptive(mid, end, f, childTolerance, depth + 1);
        return (left.Value + right.Value, Math.Max(left.Iterations, right.Iterations), left.Converged && right.Converged);
    }

    private static int SpanCount(Curve curve)
    {
        int count = 0;
        for (int span = curve.Degree; span < curve.Points.Length; span++)
            if (curve.Knots[span + 1] > curve.Knots[span]) count++;
        return count;
    }

    private static double MaxOrdinate(Curve curve)
    {
        double max = Math.Max(Ordinate(curve, 0), Ordinate(curve, 1));
        for (int span = curve.Degree; span < curve.Points.Length; span++)
        {
            double start = curve.Knots[span], end = curve.Knots[span + 1];
            if (!(end > start)) continue;
            const int grid = 16;
            double previousParameter = start, previousSlope = OrdinateSlope(curve, start);
            max = Math.Max(max, Ordinate(curve, start));
            for (int sample = 1; sample <= grid; sample++)
            {
                double parameter = start + (end - start) * sample / grid;
                double slope = OrdinateSlope(curve, parameter);
                max = Math.Max(max, Ordinate(curve, parameter));
                if (previousSlope == 0 || previousSlope > 0 && slope <= 0)
                    max = Math.Max(max, Ordinate(curve, Root(curve, previousParameter, parameter, previousSlope)));
                previousParameter = parameter;
                previousSlope = slope;
            }
        }
        return max;
    }

    private static double Root(Curve curve, double start, double end, double startSlope)
    {
        double low = start, high = end, lowSlope = startSlope;
        for (int step = 0; step < 50; step++)
        {
            double mid = (low + high) / 2;
            double slope = OrdinateSlope(curve, mid);
            if (lowSlope == 0 || (lowSlope > 0) == (slope > 0)) { low = mid; lowSlope = slope; }
            else high = mid;
        }
        return (low + high) / 2;
    }

    private static double OrdinateAt(Curve curve, double eta) =>
        ChannelEvaluator.Value(curve.Knots, curve.Degree, curve.Points, eta);

    // The squared-chord integrand's ordinate at η (90 % of an estimate, track Q): ChannelEvaluator.Value's 60-step bisection
    // and dot product with the same arithmetic, but each step evaluates the basis values only (SplineBasis.Evaluate's ndu
    // triangle and FindSpan) on the stack, not the full jet whose three derivatives Value discarded. Bit-identical by
    // construction; WingEstimates_SquaredChord_SameBitsAsChannelEvaluator pins it to ChannelEvaluator.Value.
    internal static double OrdinateByValues(Curve curve, double eta)
    {
        double[][] points = curve.Points;
        if (eta <= points[0][0]) return points[0][1];
        if (eta >= points[^1][0]) return points[^1][1];
        double lo = 0, hi = 1;
        for (int step = 0; step < 60; step++)
        {
            double mid = (lo + hi) / 2;
            if (ValueDot(curve, mid, 0) < eta) lo = mid;
            else hi = mid;
        }
        return ValueDot(curve, (lo + hi) / 2, 1);
    }

    private static double ValueDot(Curve curve, double t, int coordinate)
    {
        double[] knots = curve.Knots;
        int degree = curve.Degree, width = degree + 1;
        int count = knots.Length - degree - 1;
        int span = FindSpan(knots, degree, count, t);
        Span<double> ndu = stackalloc double[width * width];
        Span<double> left = stackalloc double[width];
        Span<double> right = stackalloc double[width];
        ndu[0] = 1;
        for (int level = 1; level <= degree; level++)
        {
            left[level] = t - knots[span + 1 - level];
            right[level] = knots[span + level] - t;
            double saved = 0;
            for (int row = 0; row < level; row++)
            {
                ndu[level * width + row] = right[row + 1] + left[level - row];
                double temp = ndu[row * width + level - 1] / ndu[level * width + row];
                ndu[row * width + level] = saved + right[row + 1] * temp;
                saved = left[level - row] * temp;
            }
            ndu[level * width + level] = saved;
        }
        // Every basis function, zero outside the span, in index order: the same sum as the full-length basis array.
        double[][] points = curve.Points;
        int first = span - degree;
        double value = 0;
        for (int i = 0; i < count; i++)
        {
            double basis = i >= first && i <= span ? ndu[(i - first) * width + degree] : 0;
            value += basis * points[i][coordinate];
        }
        return value;
    }

    private static int FindSpan(double[] knots, int degree, int count, double t)
    {
        if (t >= knots[count]) return count - 1;
        int low = degree, high = count, mid = (low + high) / 2;
        while (t < knots[mid] || t >= knots[mid + 1])
        {
            if (t < knots[mid]) high = mid;
            else low = mid;
            mid = (low + high) / 2;
        }
        return mid;
    }

    private static double Abscissa(Curve curve, double parameter) => Dot(curve, parameter, 0, false);
    private static double Ordinate(Curve curve, double parameter) => Dot(curve, parameter, 1, false);
    private static double OrdinateSlope(Curve curve, double parameter) => Dot(curve, parameter, 1, true);

    private static double Dot(Curve curve, double parameter, int coordinate, bool derivative)
    {
        var jet = SplineBasis.Evaluate(curve.Knots, curve.Degree, parameter);
        double[] basis = derivative ? jet.D1 : jet.N;
        double value = 0;
        for (int i = 0; i < basis.Length; i++) value += basis[i] * curve.Points[i][coordinate];
        return value;
    }

    private static double Quadrature(int order, double start, double end, Func<double, double> f)
    {
        var (nodes, weights) = GaussLegendre(order);
        double mid = 0.5 * (start + end), half = 0.5 * (end - start), sum = 0;
        for (int i = 0; i < order; i++) sum += weights[i] * f(mid + half * nodes[i]);
        return sum * half;
    }

    private static (double[] Nodes, double[] Weights) GaussLegendre(int order)
    {
        var nodes = new double[order];
        var weights = new double[order];
        for (int i = 0; i < (order + 1) / 2; i++)
        {
            double z = Math.Cos(Math.PI * (i + 0.75) / (order + 0.5));
            double derivative = 0;
            for (int iter = 0; iter < 50; iter++)
            {
                double p0 = 1, p1 = z;
                for (int k = 2; k <= order; k++)
                {
                    double next = ((2 * k - 1) * z * p1 - (k - 1) * p0) / k;
                    p0 = p1;
                    p1 = next;
                }
                derivative = order * (z * p1 - p0) / (z * z - 1);
                double step = p1 / derivative;
                z -= step;
                if (Math.Abs(step) < 1e-15) break;
            }
            nodes[i] = -z;
            nodes[order - 1 - i] = z;
            weights[i] = weights[order - 1 - i] = 2 / ((1 - z * z) * derivative * derivative);
        }
        return (nodes, weights);
    }
}
