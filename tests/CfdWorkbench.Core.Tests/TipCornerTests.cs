using System.Text;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Tip corner points + G2 corner radii (FoilDSL 4.3), docs/design/tip-corner-fillet.md §5. Pure, zero I/O.
/// </summary>
internal static class TipCornerTests
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static void Run()
    {
        Check("TipCorner_01_Grammar43ParsePrintAndHash", T01_Grammar);
        Check("TipCorner_01_Grammar43BoundarySet", T01_Boundaries);
        Check("TipCorner_06_PrintRefusesEffectiveCurve", T06_PrintGuard);
        Check("TipCorner_02_KernelG2RadiusAndIdentityCurvedEdges", T02_KernelCurved);
        Check("TipCorner_02_KernelG2StraightEdges60_90_120", T02_KernelStraight);
        Check("TipCorner_03_MaxRadiusAndRoundTip", T03_MaxRadiusAndRound);
        Check("TipCorner_Perf_BlendBuildAndSearchesMeasured", TPerf);
    }

    /// <summary>
    /// Measured cost of the kernel calls the session and the plan-view drag make (spec A7: blend rebuild under 2 ms per
    /// edge). The ceilings sit about 5× above the 2026-11-30 Debug measurement (Release is ~10× faster) so CI load cannot flake them, and well below the 6–12 s the first kernel took; the printed medians are the record.
    /// </summary>
    private static void TPerf()
    {
        byte[] rounded = Foil("4.3", "corners { leading 8 trailing 5 }"), round = Foil("4.3", "corners round");
        double Median(Action run)
        {
            run();
            var samples = new double[9];
            for (int i = 0; i < samples.Length; i++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                run();
                samples[i] = watch.Elapsed.TotalMilliseconds;
            }
            Array.Sort(samples);
            return samples[samples.Length / 2];
        }
        double effective = Median(() => TipCornerMath.Effective(Parsed(rounded)));
        double parse = Median(() => Parsed(rounded));
        double maxRadius = Median(() => TipCornerMath.MaxRadiusMeters(Parsed(rounded), "leading"));
        double roundTip = Median(() => TipCornerMath.Effective(Parsed(round)));
        Console.WriteLine($"MEASURE tip-corner ms: parse {parse:F2}, effective (2 blends) {effective - parse:F2}, max radius {maxRadius - parse:F2}, round tip {roundTip - parse:F2}");
        True(effective - parse < 100, "two-blend rebuild ceiling");
        True(maxRadius - parse < 3000 && roundTip - parse < 3000, "search ceilings");
    }

    private static string F(double value) => value.ToString("G17", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Straight edges: the LE runs from (0, 0) to (1, xTip) and the TE is the LE moved 300 mm aft.</summary>
    internal static byte[] StraightWing(double xTipMm, string? corners)
    {
        string Rail(double x0) =>
            $"degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, {F(x0)}), (0.33, {F(x0 + 0.33 * xTipMm)}), (0.67, {F(x0 + 0.67 * xTipMm)}), (1, {F(x0 + xTipMm)})] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]";
        return Foil("4.3", corners, leading: Rail(0), trailing: Rail(300));
    }

    private static double[] Eval(Curve curve, double u)
    {
        var (breaks, pieces) = TipCornerMath.Decompose(curve);
        int j = 0;
        while (j < pieces.Count - 1 && u >= breaks[j + 1]) j++;
        return TipCornerMath.Point(pieces[j], (u - breaks[j]) / (breaks[j + 1] - breaks[j]));
    }

    /// <summary>Signed plan-plane curvature on each side of u_T, measured on the stored effective curve (η scaled to metres).</summary>
    private static (double Left, double Right, double End) MeasuredCurvature(Curve effective, double uT, double halfSpan)
    {
        var (breaks, pieces) = TipCornerMath.Decompose(effective);
        int blend = Array.FindIndex(breaks, b => b == uT);
        True(blend > 0 && blend == pieces.Count - 1, "u_T is the last breakpoint");
        double[][] Plan(double[][] piece) => piece.Select(p => new[] { p[0] * halfSpan, p[1] }).ToArray();
        double K(double[][] piece, double t)
        {
            var d1 = TipCornerMath.Derivative(Plan(piece));
            return TipCornerMath.SignedCurvature(d1, TipCornerMath.Derivative(d1), t);
        }
        return (K(pieces[blend - 1], 1), K(pieces[blend], 0), K(pieces[blend], 1));
    }

    private static int CurvaturePeaks(double[][] q)
    {
        var d1 = TipCornerMath.Derivative(q); var d2 = TipCornerMath.Derivative(d1);
        var k = Enumerable.Range(0, 401).Select(i => Math.Abs(TipCornerMath.SignedCurvature(d1, d2, i / 400.0))).ToArray();
        return Enumerable.Range(1, 399).Count(i => k[i] > k[i - 1] && k[i] >= k[i + 1]);
    }

    private static void True(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private static void Near(double expected, double actual, double tolerance, string label)
    {
        if (!double.IsFinite(actual) || Math.Abs(expected - actual) > tolerance)
            throw new InvalidOperationException($"{label}: expected {expected:G12} ± {tolerance:G4}, actual {actual:G12}");
    }

    private static void CheckBlend(Definition definition, EffectivePlanform plan, string rail, double radius)
    {
        var blend = plan.Blend(rail) ?? throw new InvalidOperationException(rail + " has no blend");
        var effective = plan.Edge(rail);
        var authored = definition.Curves[rail];
        double h = definition.HalfSpan;
        True(effective.Effective && effective.Degree == 5, rail + " effective curve is a marked quintic");
        Near(radius, 1.0 / TipCornerMath.MaxAbsCurvature(blend.Q), 1e-6 * radius, rail + " tightest radius");
        Equal(1, CurvaturePeaks(blend.Q));
        var (left, right, end) = MeasuredCurvature(effective, blend.UT, h);
        True(Math.Abs(left - right) <= 1e-9 * Math.Max(1, Math.Abs(left)), $"{rail} G2 at u_T: edge {left:G12} blend {right:G12}");
        True(Math.Abs(end) <= 1e-9, $"{rail} curvature where the blend meets the tip line: {end:G6}");
        Equal(1.0, effective.Points[^1][0]);
        for (int i = 0; i <= 50; i++)
        {
            double u = blend.UT * i / 50;
            var a = Eval(authored, u); var e = Eval(effective, u);
            True(Math.Abs(a[0] - e[0]) * h <= 1e-12 && Math.Abs(a[1] - e[1]) <= 1e-12, $"{rail} effective = authored at u = {u:G6}");
        }
        for (int i = 1; i < effective.Points.Length; i++)
            True(effective.Points[i][0] >= effective.Points[i - 1][0], rail + " η coefficients never decrease");
        // Rounding never adds area: the LE blend ends aft of the LE corner, the TE blend forward of the TE corner.
        True(rail == "leading" ? blend.EndXMeters > blend.CornerXMeters : blend.EndXMeters < blend.CornerXMeters, rail + " blend trims the corner");
    }

    private static void T02_KernelCurved()
    {
        var definition = Parsed(Foil("4.3", "corners { leading 8 trailing 5 }"));
        var plan = TipCornerMath.Effective(definition);
        CheckBlend(definition, plan, "leading", 0.008);
        CheckBlend(definition, plan, "trailing", 0.005);
        True(plan.FlatTipEdgeMeters >= TipChord.MinimumMeters(TipCornerMath.RootChordMeters(definition)), "flat at least the minimum");
        // Sharp: the authored curves themselves.
        var sharp = Parsed(Foil("4.3", null));
        True(ReferenceEquals(sharp.Edge("leading"), sharp.Curves["leading"]), "sharp edge is the authored curve");
        True(ReferenceEquals(definition.Edge("dihedral"), definition.Curves["dihedral"]), "other channels are authored");
    }

    private static void T02_KernelStraight()
    {
        double h = 457.5;
        foreach (double c in new[] { 0.5, 0.0, -0.5 })
        {
            double xTip = c * h / Math.Sqrt(1 - c * c);
            var definition = Parsed(StraightWing(xTip, "corners { leading 20 trailing 20 }"));
            var plan = TipCornerMath.Effective(definition);
            CheckBlend(definition, plan, "leading", 0.020);
            CheckBlend(definition, plan, "trailing", 0.020);
        }
    }

    private static void T03_MaxRadiusAndRound()
    {
        var definition = Parsed(Foil("4.3", "corners { trailing 5 }"));
        double min = TipChord.MinimumMeters(TipCornerMath.RootChordMeters(definition));
        double max = TipCornerMath.MaxRadiusMeters(definition, "leading");
        True(max > 0.005, "a useful maximum: " + max);
        Equal(max, Math.Floor(max * 1e5) / 1e5);
        string Mm(double m) => F(Math.Round(m * 1e3, 2));
        var atMax = Parsed(Foil("4.3", $"corners {{ leading {Mm(max)} trailing 5 }}"));
        True(TipCornerMath.Effective(atMax).FlatTipEdgeMeters >= min, "the maximum is admitted");
        bool refused = false;
        try { TipCornerMath.Effective(Parsed(Foil("4.3", $"corners {{ leading {Mm(max + 1e-5)} trailing 5 }}"))); }
        catch (ContractError error) { refused = error.Code == TipCornerMath.BoundsCode; }
        True(refused, "max + 0.01 mm is refused");

        var round = Parsed(Foil("4.3", "corners round"));
        var plan = TipCornerMath.Effective(round);
        Near(min, plan.FlatTipEdgeMeters, 1e-5, "round tip flat");
        Near(plan.Le!.RadiusMeters, plan.Te!.RadiusMeters, 0, "round tip radii are equal");
    }

    internal static byte[] Foil(string version, string? corners, string tipClause = "tip open",
        string? leading = null, string? trailing = null) =>
        RoundedTipTests.BuildFoil(version, 457.5, leading, trailing, tipClause, cornersClause: corners);

    private static Definition Parsed(byte[] source)
    {
        var parse = FoilSource.Parse(source);
        if (!parse.IsParsed)
            throw new InvalidOperationException("parse failed: " + parse.Diagnostics[0].Code);
        return parse.Definition!;
    }

    private static string Code(byte[] source)
    {
        var parse = FoilSource.Parse(source);
        if (parse.Diagnostics.Count == 0)
        {
            string text = Utf8.GetString(source);
            int at = text.IndexOf("corners", StringComparison.Ordinal);
            throw new InvalidOperationException("accepted: " + (at < 0 ? text[..20] : text.Substring(at, Math.Min(40, text.Length - at))));
        }
        return parse.Diagnostics[0].Code;
    }

    private static void T01_Grammar()
    {
        var rounded = Parsed(Foil("4.3", "corners { leading 18 trailing 10 }"));
        Equal(0.018, rounded.Corners.Leading);
        Equal(0.010, rounded.Corners.Trailing);
        Equal(false, rounded.Corners.Round);
        Equal("4.3", rounded.Version);

        // Print round-trips the clause and the semantic identity.
        var reprinted = FoilSource.Parse(FoilSource.Print(rounded));
        Equal(true, reprinted.IsParsed);
        Equal(rounded.Corners, reprinted.Definition!.Corners);
        Equal(true, Utf8.GetString(FoilSource.Print(rounded)).Contains("    corners { leading 18 trailing 10 }\n", StringComparison.Ordinal));
        Equal(true, Utf8.GetString(FoilSource.PatchCorners(Foil("4.1", null), new TipCorners(0.01805, 0, false)))
            .Contains("corners { leading 18.05 }", StringComparison.Ordinal));
        Equal(FoilSource.Parse(Foil("4.3", "corners { leading 18 trailing 10 }")).SurfaceHash, reprinted.SurfaceHash);

        var round = Parsed(Foil("4.3", "corners round"));
        Equal(true, round.Corners.Round);
        Equal(true, Utf8.GetString(FoilSource.Print(round)).Contains("    corners round\n", StringComparison.Ordinal));

        // Order inside the braces does not matter; one edge alone is allowed.
        Equal(Parsed(Foil("4.3", "corners { trailing 10 leading 18 }")).Corners, rounded.Corners);
        Equal(0.0, Parsed(Foil("4.3", "corners { trailing 10 }")).Corners.Leading);

        // Sharp corners: the clause adds nothing to the surface identity, and Print omits it.
        string sharpHash = FoilSource.Parse(Foil("4.2", null)).SurfaceHash!;
        Equal(sharpHash, FoilSource.Parse(Foil("4.3", null)).SurfaceHash);
        Equal(sharpHash, FoilSource.Parse(Foil("4.3", "corners { leading 0 trailing 0 }")).SurfaceHash);
        Equal(sharpHash, FoilSource.Parse(Foil("4.3", "corners { }")).SurfaceHash);
        Equal(false, Utf8.GetString(FoilSource.Print(Parsed(Foil("4.3", "corners { leading 0 }")))).Contains("corners", StringComparison.Ordinal));
        Equal(true, FoilSource.Parse(Foil("4.3", "corners { leading 18 }")).SurfaceHash != sharpHash);

        // 4.3 accepts every 4.2 form: the 3D cap, and the header helpers never downgrade it.
        Equal(true, FoilSource.Parse(Foil("4.3", "corners { leading 18 }", "tip rounded 1")).IsParsed);
        byte[] v43 = Foil("4.3", "corners round");
        Equal(true, FoilSource.EnsureHeader41(v43).SequenceEqual(v43));
        Equal(true, FoilSource.EnsureHeader42(v43).SequenceEqual(v43));
        byte[] upgraded = FoilSource.EnsureHeader43(Foil("4.1", null));
        Equal("4.3", Parsed(upgraded).Version);

        // Text patch: add, change and remove the clause; the rest of the bytes stay as they were.
        byte[] plain = Foil("4.1", null);
        byte[] patched = FoilSource.PatchCorners(plain, new TipCorners(0.018, 0.01, false));
        Equal(new TipCorners(0.018, 0.01, false), Parsed(patched).Corners);
        byte[] roundPatched = FoilSource.PatchCorners(patched, new TipCorners(0, 0, true));
        Equal(true, Parsed(roundPatched).Corners.Round);
        byte[] removed = FoilSource.PatchCorners(roundPatched, TipCorners.None);
        Equal(false, Utf8.GetString(removed).Contains("corners", StringComparison.Ordinal));
        Equal(FoilSource.Parse(plain).SurfaceHash, FoilSource.Parse(removed).SurfaceHash);
    }

    private static void T01_Boundaries()
    {
        Equal("DSL-SYNTAX", Code(Foil("4.2", "corners { leading 18 }")));
        Equal("DSL-SYNTAX", Code(Foil("4.1", "corners round")));
        Equal("DSL-SYNTAX", Code(Foil("4.0", "corners round")));
        Equal("DSL-UNIT", Code(Foil("4.3", "corners { leading -1 }")));
        Equal("DSL-LEX", Code(Foil("4.3", "corners { leading NaN }")));
        Equal("DSL-LEX", Code(Foil("4.3", "corners { leading 1e400 }")));
        Equal("DSL-SYNTAX", Code(Foil("4.3", "corners { leading 18 leading 20 }")));
        Equal("DSL-SYNTAX", Code(Foil("4.3", "corners { tip 18 }")));
        Equal("DSL-SYNTAX", Code(Foil("4.3", "corners square")));

        // A 4.2 vertical tip tangent and a corner radius on the same edge: DSL-LOCK.
        string leVertical = "degree 3 knots [0, 0, 0, 0, 0.7, 1, 1, 1, 1] points [(0, 0), (0.35, 0), (0.85, 18), (1, 30), (1, 42)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\"] tangents { \"cv-4\" vertical }";
        Equal("DSL-LOCK", Code(Foil("4.3", "corners { leading 5 }", leading: leVertical)));
        Equal("DSL-LOCK", Code(Foil("4.3", "corners round", leading: leVertical)));
        // The other edge's radius is fine.
        Equal(true, FoilSource.Parse(Foil("4.3", "corners { trailing 5 }", leading: leVertical)).IsParsed);
    }

    private static void T06_PrintGuard()
    {
        var definition = Parsed(Foil("4.3", null));
        var leading = definition.Curves["leading"] with { Effective = true };
        var forged = definition with { Curves = new Dictionary<string, Curve>(definition.Curves, StringComparer.Ordinal) { ["leading"] = leading } };
        bool threw = false;
        try { FoilSource.Print(forged); }
        catch (InvalidOperationException) { threw = true; }
        Equal(true, threw);
    }
}
