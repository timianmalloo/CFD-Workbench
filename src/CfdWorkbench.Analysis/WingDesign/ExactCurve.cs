using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// A B-spline of the record, evaluated in decimal arithmetic (28 digits). It is the second reader of the rounding check: it
/// shares no code with the evaluators of Core, so a fault there cannot hide in the comparison.
/// </summary>
internal sealed class ExactCurve
{
    private readonly decimal[] knots;
    private readonly (decimal U, decimal V)[] points;
    private readonly int degree;

    private ExactCurve(decimal[] knots, (decimal, decimal)[] points, int degree) => (this.knots, this.points, this.degree) = (knots, points, degree);

    /// <summary>The curve with η multiplied by <paramref name="scale"/> (1, or the half span for plan metres) and its ordinate as stored.</summary>
    internal static ExactCurve Of(CurveView curve, decimal scale) => new(curve.Knots.Select(Exact).ToArray(),
        curve.Points.Select(p => (Exact(p.Eta) * scale, Exact(p.Ordinate))).ToArray(), curve.Degree);

    internal decimal Knot(int index) => knots[index];
    internal (decimal U, decimal V) Point(int index) => points[index];

    /// <summary>The point and the first two derivatives at <paramref name="t"/>, from the span that ends there.</summary>
    internal ((decimal U, decimal V) P, (decimal U, decimal V) D1, (decimal U, decimal V) D2) Jet(decimal t)
    {
        var first = Derivative();
        return (At(t), first.At(t), first.degree > 0 ? first.Derivative().At(t) : (0, 0));
    }

    /// <summary>The ordinate where the first coordinate is <paramref name="u"/>. The record keeps that coordinate from decreasing.</summary>
    internal decimal OrdinateAt(decimal u)
    {
        if (u <= points[0].U) return points[0].V;
        if (u >= points[^1].U) return points[^1].V;
        decimal low = knots[0], high = knots[^1];
        for (int i = 0; i < 90; i++)
        {
            decimal middle = (low + high) / 2;
            if (At(middle).U < u) low = middle; else high = middle;
        }
        return At((low + high) / 2).V;
    }

    private (decimal U, decimal V) At(decimal t)
    {
        int span = degree;
        while (span < points.Length - 1 && !(t <= knots[span + 1] && knots[span] < knots[span + 1])) span++;
        var work = new (decimal U, decimal V)[degree + 1];
        for (int i = 0; i <= degree; i++) work[i] = points[span - degree + i];
        for (int r = 1; r <= degree; r++)
            for (int i = degree; i >= r; i--)
            {
                int k = span - degree + i;
                decimal a = (t - knots[k]) / (knots[k + degree - r + 1] - knots[k]);
                work[i] = ((1 - a) * work[i - 1].U + a * work[i].U, (1 - a) * work[i - 1].V + a * work[i].V);
            }
        return work[degree];
    }

    private ExactCurve Derivative()
    {
        var d = new (decimal, decimal)[points.Length - 1];
        for (int i = 0; i < d.Length; i++)
        {
            decimal width = knots[i + degree + 1] - knots[i + 1];
            if (width > 0) d[i] = (degree * (points[i + 1].U - points[i].U) / width, degree * (points[i + 1].V - points[i].V) / width);
        }
        return new(knots[1..^1], d, degree - 1);
    }

    /// <summary>The value of a binary64 number to 28 digits. A cast keeps only 15.</summary>
    internal static decimal Exact(double value)
    {
        if (!double.IsFinite(value) || Math.Abs(value) > 1e9) throw new ContractError("DSL-RANGE");
        long bits = BitConverter.DoubleToInt64Bits(value);
        int exponent = (int)((bits >> 52) & 0x7FF);
        decimal result = (bits & 0xFFFFFFFFFFFFFL) | (exponent == 0 ? 0 : 1L << 52);
        for (int left = Math.Max(exponent, 1) - 1075; left != 0;)
        {
            int step = Math.Min(Math.Abs(left), 60);
            if (left < 0) { result /= 1L << step; left += step; if (result == 0) break; }
            else { result *= 1L << step; left -= step; }
        }
        return value < 0 ? -result : result;
    }

    internal static decimal Sqrt(decimal value)
    {
        if (value <= 0) return 0;
        decimal root = (decimal)Math.Sqrt((double)value);
        if (root == 0) return 0;
        for (int i = 0; i < 4; i++) root = (root + value / root) / 2;
        return root;
    }
}
