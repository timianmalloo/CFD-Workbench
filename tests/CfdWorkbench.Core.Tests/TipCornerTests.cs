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
        Check("TipCorner_05_EstimatesIntegrateEffectiveOutline", T05_Estimates);
        Check("TipCorner_05_EstimatesMixedContactConverges", T05_EstimatesMixedContact);
        Check("TipCorner_05_PlacementAndPlanViewFollowEffectiveEdges", T05_PlacementAndPlanView);
        Check("TipCorner_05_CombGeneralisedToDegreeFive", T05_CombDegreeFive);
        Check("TipCorner_05_AssessCertifiesEffectiveOutline", T05_Assess);
        Check("TipCorner_05_ExportsFollowEffectiveOutline", T05_Exports);
        Check("TipCorner_05_StepAtLargestRadius60And120", T05_StepLargestRadius);
        Check("TipCorner_Perf_BlendBuildAndSearchesMeasured", TPerf);
        Check("TipCorner_11_ProbeReadsTheRoundedOutline", T11_Probe);
        Check("TipCorner_12_SculptedBezierTipTurnClustersStations", T12_SculptedBezierTipTurn);
    }

    private static void T12_SculptedBezierTipTurn()
    {
        // A 7-CV tip-clustered / CAD-sculpted Bezier rounded tip (with Corners == Sharp and Points[^2].Eta = 0.9948 < 1.0)
        // must still trigger HasTipTurn and cluster spanwise stations smoothly into [0.95, 1.00] rather than faceting on Δη = 0.025.
        string sculptedLe = "degree 3 knots [0, 0, 0, 0, 0.578125, 0.875, 0.984375, 1, 1, 1, 1] points [(0, 0), (0.193, 0), (0.484, 8), (0.813, 22), (0.953, 31), (0.9948, 37), (1, 45)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\", \"cv-6\"]";
        string sculptedTe = "degree 3 knots [0, 0, 0, 0, 0.578125, 0.875, 0.984375, 1, 1, 1, 1] points [(0, 112.4), (0.193, 112.4), (0.484, 102), (0.813, 86), (0.953, 76), (0.9948, 71), (1, 64)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\", \"cv-6\"]";
        byte[] sculpted = Foil("4.3", null, leading: sculptedLe, trailing: sculptedTe);
        byte[] plainSharp = Foil("4.3", null);

        True(TipCornerMath.HasTipTurn(Parsed(sculpted)), "Bezier-sculpted outboard tip turn activates HasTipTurn");
        True(!TipCornerMath.HasTipTurn(Parsed(plainSharp)), "Plain gentle taper stays uniform");

        var sculptedSurf = Placement.Surface(sculpted, "accepted", 0, CancellationToken.None, stations: 41, chordSamples: 51);
        var plainSurf = Placement.Surface(plainSharp, "accepted", 0, CancellationToken.None, stations: 41, chordSamples: 51);
        int sculptedOutboard = sculptedSurf.Sections.Count(s => s.Eta > 0.95);
        int plainOutboard = plainSurf.Sections.Count(s => s.Eta > 0.95);
        True(sculptedOutboard >= 5 && sculptedOutboard > plainOutboard,
            $"Expected >= 5 outboard stations in (0.95, 1.0] for sculpted tip, got {sculptedOutboard} vs plain {plainOutboard}");
    }

    /// <summary>
    /// Ruling 280: the plan-view probe (hover, station and slice chords, the tip dimension, #tip_chord in point entry)
    /// reads the rounded outline, so it agrees with the estimates' chord everywhere, and at η = 1 it is the flat tip edge.
    /// </summary>
    private static void T11_Probe()
    {
        byte[] source = Foil("4.3", "corners { leading 8 trailing 5 }");
        var definition = Parsed(source);
        var view = Planform.View(source, "probe", 1);
        double start = Planform.TipBlends(source).Min(blend => blend.StartEta);
        foreach (double eta in new[] { 0.0, 0.5, start - 1e-3, start + 0.25 * (1 - start), start + 0.75 * (1 - start), 1.0 })
        {
            double probe = Planform.Probe(view, eta).ChordMeters, estimate = WingEstimates.Chord(definition, eta);
            True(Math.Abs(probe - estimate) <= 1e-9, $"probe at η {eta}: {probe} against the outline's {estimate}");
        }
        True(TipCornerMath.CornerChordMeters(definition) - Planform.Probe(view, 1).ChordMeters > 1e-3, "the tip reading is the flat edge, not the corner chord");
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

    private static string Mm(double meters) => F(Math.Round(meters * 1e3, 2));

    /// <summary>x on an η-monotone rail at η, by bisection on its own Bézier pieces (independent of ChannelEvaluator and SplineBasis).</summary>
    private static double XAt(List<double[][]> pieces, double eta)
    {
        foreach (var piece in pieces)
        {
            if (eta > piece[^1][0]) continue;
            double lo = 0, hi = 1;
            for (int step = 0; step < 80; step++)
            {
                double mid = 0.5 * (lo + hi);
                if (TipCornerMath.Point(piece, mid)[0] < eta) lo = mid; else hi = mid;
            }
            return TipCornerMath.Point(piece, 0.5 * (lo + hi))[1];
        }
        return pieces[^1][^1][1];
    }

    /// <summary>
    /// Area and MAC of the effective outline by a 4096-point rule (2048 cells × 2-point Gauss) in s, with η = 1 − sⁿ so the
    /// tip contact of order n is smooth in s. Independent of WingEstimates: η is inverted on the effective curves' own pieces.
    /// </summary>
    private static (double Area, double Mac) Reference(Definition definition, int exponent)
    {
        var plan = TipCornerMath.Effective(definition);
        var le = TipCornerMath.Decompose(plan.Leading).Pieces;
        var te = TipCornerMath.Decompose(plan.Trailing).Pieces;
        const int cells = 2048;
        double h = 1.0 / cells, offset = 0.5 * h / Math.Sqrt(3);
        double first = 0, second = 0;
        for (int cell = 0; cell < cells; cell++)
            foreach (double s in new[] { (cell + 0.5) * h - offset, (cell + 0.5) * h + offset })
            {
                double power = 1;
                for (int k = 1; k < exponent; k++) power *= s;
                double eta = 1 - power * s, weight = exponent * power * 0.5 * h;
                double chord = XAt(te, eta) - XAt(le, eta);
                first += chord * weight;
                second += chord * chord * weight;
            }
        double span = 2 * definition.HalfSpan;
        return (span * first, second / first);
    }

    private static void T05_Estimates()
    {
        byte[] source = Foil("4.3", "corners { leading 8 trailing 5 }");
        var definition = Parsed(source);
        var plan = TipCornerMath.Effective(definition);
        var rounded = WingEstimates.From(source, "accepted", 0);
        var sharp = WingEstimates.From(Foil("4.3", null), "accepted", 0);
        True(rounded.Converged, "estimates converge on the cube-root blend contact");
        var (area, mac) = Reference(definition, 3);
        True(Math.Abs(rounded.AreaSquareMeters - area) / area < 1e-6, $"area {rounded.AreaSquareMeters:G12} vs reference {area:G12}");
        True(Math.Abs(rounded.MacMeters - mac) / mac < 1e-6, $"MAC {rounded.MacMeters:G12} vs reference {mac:G12}");
        True(sharp.AreaSquareMeters - rounded.AreaSquareMeters > 1e-6, "rounding removes area");
        True(Math.Abs(sharp.MacMeters - rounded.MacMeters) > 1e-7, "rounding changes the MAC");
        Near(plan.FlatTipEdgeMeters, rounded.TipChordMeters, 1e-12, "estimates tip chord is the flat tip edge");
        Near(plan.FlatTipEdgeMeters, WingEstimates.ChordMeters(source, 1), 1e-12, "chord at η = 1");
        Near(plan.FlatTipEdgeMeters, FoilSource.RootAndTipChords(source).TipChordMeters, 1e-12, "RootAndTipChords tip");
        Near(0.025, sharp.TipChordMeters, 1e-12, "sharp tip chord is the corner chord");
    }

    private static void T05_EstimatesMixedContact()
    {
        // A 4.2 vertical tip tangent on the leading edge (square-root contact) and a rounded trailing corner (cube-root
        // contact): DSL-LOCK locks only an edge that has both, so this is allowed and needs the s⁶ substitution.
        string leVertical = "degree 3 knots [0, 0, 0, 0, 0.7, 1, 1, 1, 1] points [(0, 0), (0.35, 0), (0.85, 18), (1, 30), (1, 42)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\"] tangents { \"cv-4\" vertical }";
        byte[] source = Foil("4.3", "corners { trailing 5 }", leading: leVertical);
        var definition = Parsed(source);
        var plan = TipCornerMath.Effective(definition);
        Equal(2, plan.ContactOrder("leading"));
        Equal(3, plan.ContactOrder("trailing"));
        var estimates = WingEstimates.From(source, "accepted", 0);
        True(estimates.Converged, "mixed square-root and cube-root contact converges");
        var (area, mac) = Reference(definition, 6);
        True(Math.Abs(estimates.AreaSquareMeters - area) / area < 1e-6, $"area {estimates.AreaSquareMeters:G12} vs reference {area:G12}");
        True(Math.Abs(estimates.MacMeters - mac) / mac < 1e-6, $"MAC {estimates.MacMeters:G12} vs reference {mac:G12}");
    }

    private static void T05_PlacementAndPlanView()
    {
        byte[] source = Foil("4.3", "corners { leading 8 trailing 5 }");
        byte[] sharpSource = Foil("4.3", null);
        var definition = Parsed(source);
        var plan = TipCornerMath.Effective(definition);
        double h = definition.HalfSpan;
        var tip = Placement.Frame(source, 1);
        Near(plan.FlatTipEdgeMeters, tip.ChordMeters, 1e-12, "Placement tip-section chord is the flat tip edge");
        Near(plan.Le!.EndXMeters, tip.LeadingMeters, 1e-12, "Placement tip leading edge is the blend end");
        True(TipCornerMath.HasTipTurn(definition) && !TipCornerMath.HasTipTurn(Parsed(sharpSource)), "a corner radius is a tip turn");
        int Outboard(byte[] bytes) => Placement.Surface(bytes, "accepted", 0, CancellationToken.None).Sections.Count(section => section.Eta > 0.95);
        True(Outboard(source) > Outboard(sharpSource), "stations cluster toward a rounded tip");

        var view = Planform.View(source, "accepted", 0);
        foreach (var rail in new[] { view.Leading, view.Trailing })
        {
            True(rail.Points.All(point => point.Id.StartsWith("cv-", StringComparison.Ordinal)), rail.Curve + " points are the authored points");
            foreach (var sample in rail.Samples)
            {
                var frame = Placement.Frame(source, Math.Clamp(sample.SpanMeters / h, 0, 1));
                double placed = rail.Curve == "leading" ? frame.LeadingMeters : frame.TrailingMeters;
                True(Math.Abs(placed - sample.Ordinate) <= 5e-5, $"{rail.Curve} plan sample at y {sample.SpanMeters:G6}: {sample.Ordinate:G9} vs Placement {placed:G9}");
            }
            var blend = plan.Blend(rail.Curve)!;
            var corner = rail.Corner ?? throw new InvalidOperationException(rail.Curve + " has no corner view");
            Near(blend.RadiusMeters, corner.RadiusMeters, 0, rail.Curve + " corner radius");
            Near(1.0, corner.Handle.SpanMeters / h, 1e-15, rail.Curve + " handle on the tip line");
            Near(blend.EndXMeters, corner.Handle.Ordinate, 0, rail.Curve + " handle at the blend end");
            Near(blend.TangentEta(h), corner.TangentEta, 0, rail.Curve + " tangent η");
            Near(blend.Q[0][1], corner.Tangent.Ordinate, 0, rail.Curve + " tangent point");
            Near(blend.EndXMeters, rail.Samples[^1].Ordinate, 1e-12, rail.Curve + " last sample is the blend end");
        }
        var sharpView = Planform.View(sharpSource, "accepted", 0);
        True(sharpView.Leading.Corner is null && sharpView.Trailing.Corner is null, "a sharp corner has no corner view");
        Near(0.042, sharpView.Leading.Samples[^1].Ordinate, 1e-12, "sharp last sample is the corner");
    }

    private static CurveView ViewOf(Curve curve, double halfSpan) => new(curve.Path, 16, curve.Knots,
        curve.Points.Select((point, index) => new PointView(curve.Path, "~eff-" + index, index, point[0], point[0] * halfSpan, point[1],
            PointRole.Control, null, null, PointFreedom.Free, [])).ToArray(), []);

    private static void T05_CombDegreeFive()
    {
        var definition = Parsed(Foil("4.3", "corners { leading 8 trailing 5 }"));
        var plan = TipCornerMath.Effective(definition);
        foreach (string rail in new[] { "leading", "trailing" })
        {
            var effective = plan.Edge(rail);
            var blend = plan.Blend(rail)!;
            var view = ViewOf(effective, definition.HalfSpan);
            Equal(5, view.Degree);
            // The comb shows no step where the blend leaves the edge, and none where it meets the tip line.
            var junction = Planform.ReadAt(view, blend.UT);
            True(junction.Kind is not (StationKind.Corner or StationKind.CurvatureJump), $"{rail} junction reads {junction.Kind}");
            Near(junction.Root.Curvature, junction.Tip.Curvature, 1e-9 * Math.Max(1, Math.Abs(junction.Root.Curvature)), rail + " one-sided curvatures");
            True(Planform.CurvatureAt(view, 1.0, CurveSide.Before).Straight, rail + " zero curvature on the tip line");
            Near(blend.RadiusMeters, 1 / Planform.Teeth(view, 4096).Select(tooth => Math.Abs(tooth.Curvature)).Aggregate(Math.Max), 1e-3 * blend.RadiusMeters, rail + " comb tightest radius");
            var eta = Planform.ParameterAtEta(view, blend.TangentEta(definition.HalfSpan));
            Near(blend.UT, eta, 1e-9, rail + " parameter at the tangent η");
            Equal(double.PositiveInfinity, Planform.TipRadiusMeters(view));
        }
    }

    private static void T05_Assess()
    {
        var rounded = FoilSource.Parse(Foil("4.3", "corners { leading 8 trailing 5 }"));
        var assessment = Geometry.Assess(rounded);
        Equal(GeometryStatus.Certified, assessment.Status);
        var sharp = Geometry.Assess(FoilSource.Parse(Foil("4.3", null)));
        // The certificate is of the effective outline: the elevated edge plus the blend, not the authored cubic.
        True(assessment.Certificate!.Spans["leading"].Length > sharp.Certificate!.Spans["leading"].Length, "the certified leading edge is the effective edge");
        Equal(6, assessment.Certificate.Spans["leading"][^1].Y.Length);

        var tooLarge = Geometry.Assess(FoilSource.Parse(Foil("4.3", "corners { leading 200 }")));
        Equal(GeometryStatus.Invalid, tooLarge.Status);
        Equal(TipCornerMath.BoundsCode, tooLarge.Code);

        string leNarrow = "degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.33, 0), (0.67, 20), (1, 63)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]";
        var belowFloor = Geometry.Assess(FoilSource.Parse(Foil("4.3", "corners round", leading: leNarrow)));
        Equal(GeometryStatus.Invalid, belowFloor.Status);
        Equal("DSL-TIP-CHORD-MIN", belowFloor.Code);
    }

    private static void T05_Exports()
    {
        byte[] source = Foil("4.3", "corners { leading 8 trailing 5 }");
        var definition = Parsed(source);
        var plan = TipCornerMath.Effective(definition);
        var skin = CadExportExtractor.BuildSkin(source);
        True(skin.Deviation.MaxClosestPointMm <= CadExportExtractor.AcceptanceFloorMm, $"skin closest point {skin.Deviation.MaxClosestPointMm:F5} mm");
        foreach (var blend in new[] { plan.Le!, plan.Te! })
            True(skin.StationEtas.Any(eta => Math.Abs(eta - blend.TangentEta(definition.HalfSpan)) <= 1e-12), blend.Rail + " tangent η is a skin station");

        var stl = StlExport.Build(source, "rounded-corners", 1, StlScope.Whole, StlExport.PrintMm);
        var check = StlExport.Check(stl.Bytes);
        True(check.Closed && check.UnpairedEdges == 0 && check.Euler == 2, "STL closed");
        True(stl.DeviationMm <= StlExport.PrintMm, $"STL deviation {stl.DeviationMm} mm");
        var sharpStl = StlExport.Build(Foil("4.3", null), "sharp", 1, StlScope.Whole, StlExport.PrintMm);
        True(sharpStl.VolumeMm3 - stl.VolumeMm3 > 1, "rounding removes volume from the mesh");

        var step = StepAp203Export.Build(source, "rounded-corners", 1, StlScope.Whole, StepVariant.ClosedShell);
        True(step.Verification.Passed, "STEP: " + string.Join("; ", step.Verification.Errors));
        True(step.DeviationMm <= CadExportExtractor.AcceptanceFloorMm, $"STEP closest point {step.DeviationMm:F5} mm");
        var rhino = Rhino3dmExport.Build(source, "rounded-corners", 1, StlScope.Whole);
        True(rhino.Verification.Passed, "3DM: " + string.Join("; ", rhino.Verification.Errors));
    }

    private static void T05_StepLargestRadius()
    {
        // c = 0.5 turns the leading corner 60° and the trailing corner 120°; c = −0.5 the other way round.
        foreach (double c in new[] { 0.5, -0.5 })
        {
            double le = TipCornerMath.MaxRadiusMeters(Parsed(RootLockedStraightWing(c, null)), "leading");
            double te = TipCornerMath.MaxRadiusMeters(Parsed(RootLockedStraightWing(c, $"corners {{ leading {Mm(le)} }}")), "trailing");
            True(le > 0.01 && te > 0.01, $"useful maxima: {le} {te}");
            byte[] source = RootLockedStraightWing(c, $"corners {{ leading {Mm(le)} trailing {Mm(te)} }}");
            var assessment = Geometry.Assess(FoilSource.Parse(source));
            True(assessment.Status == GeometryStatus.Certified, $"c {c} (r {le}, {te}): {assessment.Code} {assessment.Reason}");
            var step = StepAp203Export.Build(source, "largest-radius", 1, StlScope.Half, StepVariant.ClosedShell);
            True(step.Verification.Passed, $"c {c}: STEP " + string.Join("; ", step.Verification.Errors));
            True(step.DeviationMm <= CadExportExtractor.AcceptanceFloorMm, $"c {c}: STEP closest point {step.DeviationMm:F5} mm");
        }
    }

    private static string F(double value) => value.ToString("G17", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Straight edges: the LE runs from (0, 0) to (1, xTip) and the TE is the LE moved 300 mm aft.</summary>
    internal static byte[] StraightWing(double xTipMm, string? corners)
    {
        string Rail(double x0) =>
            $"degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, {F(x0)}), (0.33, {F(x0 + 0.33 * xTipMm)}), (0.67, {F(x0 + 0.67 * xTipMm)}), (1, {F(x0 + xTipMm)})] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]";
        return Foil("4.3", corners, leading: Rail(0), trailing: Rail(300));
    }

    /// <summary>
    /// A wing whose edges keep the root tangent lock (flat from η 0 to 0.1) and are straight from η 0.1 to the tip, meeting
    /// the tip line at a turn whose cosine is <paramref name="c"/> on the leading edge (−c on the trailing edge). The TE is
    /// the LE moved 300 mm aft. Points 1–5 are collinear, so both cubic spans touching the tip are straight.
    /// </summary>
    internal static byte[] RootLockedStraightWing(double c, string? corners)
    {
        double slope = c / Math.Sqrt(1 - c * c) * 457.5; // mm of x per unit η along the straight part
        string Rail(double x0)
        {
            string P(double eta) => $"({F(eta)}, {F(x0 + slope * Math.Max(0, eta - 0.1))})";
            return $"degree 3 knots [0, 0, 0, 0, 0.4, 0.7, 1, 1, 1, 1] points [{P(0)}, {P(0.1)}, {P(0.3)}, {P(0.5)}, {P(0.75)}, {P(1)}] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\"]";
        }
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
        if (!double.IsFinite(actual) || !(Math.Abs(expected - actual) <= tolerance))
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
