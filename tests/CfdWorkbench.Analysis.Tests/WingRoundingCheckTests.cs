using System.Text;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>A corner is rounded only when its joins and both placed surfaces say so (CN r4, step A).</summary>
internal static class WingRoundingCheckTests
{
    internal static void Run()
    {
        Check("CouncilRounding_KernelFixturesPass", () =>
        {
            foreach (var (lead, trail) in new[] { ("8", "5"), ("4", "2"), ("1.5", "1.5"), ("0.2", "0.2"), ("0.01", "0.01") })
                foreach (var corner in Measure(Foil($"corners {{ leading {lead} trailing {trail} }}")))
                {
                    Equal(null, corner.Refusal, $"{lead}/{trail} {corner}");
                    Equal(true, corner.BlendLengthMeters > 0 && corner.LargestSurfaceErrorMeters <= WingRoundingCheck.PositionToleranceMeters);
                    Equal(true, Step(corner.EdgeJoin!) <= 1e-9 * Math.Max(1, Math.Abs(corner.EdgeJoin!.CurvatureBefore)) && Math.Abs(corner.TipJoin!.CurvatureBefore) <= 1e-9, corner.ToString());
                }
            // The half span of the review's counterexample, and a wide tip that takes 50 mm.
            foreach (var corner in Measure(Encoding.UTF8.GetBytes(Text("corners { leading 0.01 trailing 0.01 }").Replace("half_span 470 mm", "half_span 511 mm"))))
                Equal(null, corner.Refusal, "511 mm " + corner);
            Equal(null, Measure(Wide())[0].Refusal, "50 mm " + Measure(Wide())[0]);
        });
        Check("CouncilRounding_IndependentSurfacePoints", () =>
        {
            byte[] source = Foil("corners { leading 4 trailing 2 }");
            foreach (var blend in Planform.TipBlends(source))
                foreach (double fraction in new[] { 0.005, 0.5, 0.995 })
                    foreach (bool upper in new[] { true, false })
                    {
                        double eta = blend.StartEta + fraction * (1 - blend.StartEta);
                        Equal(true, Error(source, eta) <= 1e-8, $"{blend.Rail} {fraction} without a fault");
                        Equal(true, Error(source, eta, place: s => Shift(s, upper, 2e-8)) > 1e-8, $"{blend.Rail} {fraction} {upper} placed surface");
                        // Both paths share one transform, so a fault there moves the placed point and its enclosure together.
                        Equal(true, Error(source, eta, place: s => Shift(s, upper, 2e-8), certifiedShift: 2e-8, shiftUpper: upper) > 1e-8, $"{blend.Rail} {fraction} {upper} shared transform");
                    }
            foreach (double at in new[] { 0.2, 0.9 })
            {
                double eta = Planform.TipBlends(source)[0].StartEta + at * (1 - Planform.TipBlends(source)[0].StartEta);
                // Twist and elevation come from one reader for the points and the certificate, so a fault there moves everything.
                Equal(true, Error(source, eta, place: s => Lift(s, 2e-8), certifiedLift: 2e-8) > 1e-8, $"{at} a common displacement along the normal");
                Equal(true, Error(source, eta, place: s => Lift(s, 0.5e-8), certifiedLift: 0.5e-8) <= 1e-8, $"{at} inside the limit");
            }
            double middle = (Planform.TipBlends(source)[0].StartEta + 1) / 2;
            Equal(double.PositiveInfinity, Error(source, middle, place: s => s with { Upper = s.Lower, Lower = s.Upper }), "swapped surfaces");
        });
        Check("CouncilRounding_JoinsAreSmooth", () =>
        {
            foreach (var (source, radius) in new[] { (Foil("corners { leading 0.01 trailing 0.01 }"), 1e-5), (Foil("corners { leading 4 trailing 2 }"), 4e-3), (Wide(), 0.05) })
            {
                var view = Planform.View(source, "test", 0);
                CurveView authored = view.Leading, outline = authored.Outline!;
                (WingJoinReading Edge, WingJoinReading Tip) Read(CurveView moved) => WingRoundingCheck.Joins(authored, moved)!.Value;
                var good = Read(outline);
                Equal(true, WingRoundingCheck.Smooth(good.Edge) && WingRoundingCheck.Smooth(good.Tip), $"{radius} {good}");
                int join = outline.Points.Count - 6;
                var (q0, q1) = (outline.Points[join], outline.Points[join + 1]);
                double du = q1.SpanMeters - q0.SpanMeters, dv = q1.Ordinate - q0.Ordinate, leg = Math.Sqrt(du * du + dv * dv);
                // The review's plant: the second point along the normal, a curvature step of one millionth of 1/R. The tangent stays.
                double step = 1.25 * leg * leg * (1e-6 / radius);
                var curvature = Read(Move(outline, join + 2, -dv / leg * step, du / leg * step)).Edge;
                Equal(true, curvature.TangentRadians <= 1e-8 && Step(curvature) > 1e-9 && !WingRoundingCheck.Smooth(curvature), $"{radius} {curvature}");
                var tangent = Read(Move(outline, join + 1, -dv / leg * leg * 1e-6, du / leg * leg * 1e-6)).Edge;
                Equal(true, tangent.TangentRadians > 1e-8 && !WingRoundingCheck.Smooth(tangent), $"{radius} {tangent}");
                Equal(false, WingRoundingCheck.Smooth(Read(Move(outline, join - 2, 1e-9, 0)).Edge), "the piece before the join");
                Equal(false, WingRoundingCheck.Smooth(Read(Move(outline, join, 2e-8, 0)).Edge), "a gap");
                Equal(false, WingRoundingCheck.Smooth(Read(Move(outline, outline.Points.Count - 3, -leg * 1e-3, 0)).Tip), "a bend at the tip line");
                Equal(false, WingRoundingCheck.Smooth(good.Edge with { TangentRadians = double.NaN }));
            }
        });
        Check("CouncilRounding_FloorAndOtherForms", () =>
        {
            string Refusal(string corners, int index, double? least = null) => Measure(Foil(corners), least)[index].Refusal ?? "";
            Equal(WingRoundingCheck.NoCornerRadius, Refusal("", 0));
            Equal(WingRoundingCheck.NoCornerRadius, Measure(Encoding.UTF8.GetBytes(Text("").Replace("tip open", "tip rounded")), null)[0].Refusal, "a cap alone");
            Equal(WingRoundingCheck.NoCornerRadius, Refusal("corners { trailing 2 }", 0), "the other corner alone");
            Equal(WingRoundingCheck.RadiusTooSmall, Refusal("corners { leading 0.009 }", 0));
            Equal(WingRoundingCheck.RadiusTooSmall, Refusal("corners { leading 0.0096 }", 0), "shown as 0.010");
            Equal(WingRoundingCheck.RadiusTooSmall, Refusal("corners { leading 3.9996 }", 0, 0.004), "under the stated radius");
            Equal("", Refusal("corners { leading 4 }", 0, 0.004), "at the stated radius");
            Equal("", Refusal("corners { leading 0.01 }", 0), "at the floor");
            var apart = Measure(Foil("corners { leading 2 trailing 2 }"), 0.004, 0.001);
            Equal((WingRoundingCheck.RadiusTooSmall, null), (apart[0].Refusal, apart[1].Refusal), "each edge has its own least radius");
        });
    }

    private static IReadOnlyList<WingCornerCheck> Measure(byte[] source, double? least = null, double? trailingLeast = null) =>
        WingRoundingCheck.Measure(source, Geometry.Assess(FoilSource.Parse(source)).Certificate!, least, trailingLeast, 3, default);

    private static double Error(byte[] source, double eta, Func<PlacedSection, PlacedSection>? place = null, double certifiedShift = 0, bool shiftUpper = false, double certifiedLift = 0)
    {
        var certificate = Geometry.Assess(FoilSource.Parse(source)).Certificate!;
        var section = Placement.PlacedSections(source, [eta], [0, 0.5, 1]).Single();
        var (sin, cos) = Normal(source, eta);
        return WingRoundingCheck.SurfaceError([place?.Invoke(section) ?? section], WingRoundingCheck.Stations(source),
            Planform.View(source, "test", 0).HalfSpanMeters, (e, x, upper) =>
            {
                var box = Geometry.PointAt(certificate, e, x, upper);
                double dx = (upper == shiftUpper ? certifiedShift : 0) + certifiedLift * sin, dz = certifiedLift * cos;
                return box with { X = new(box.X.Lower + dx, box.X.Upper + dx), Z = new(box.Z.Lower + dz, box.Z.Upper + dz) };
            });
    }

    private static (double Sin, double Cos) Normal(byte[] source, double eta) => Math.SinCos(Placement.Frame(source, eta).TwistDegrees * Math.PI / 180);

    private static double Step(WingJoinReading join) => Math.Abs(join.CurvatureBefore - join.CurvatureAfter);

    /// <summary>Both surfaces moved along the normal of the chord line of the 4 mm test foil.</summary>
    private static PlacedSection Lift(PlacedSection section, double by)
    {
        var (sin, cos) = Normal(Foil("corners { leading 4 trailing 2 }"), section.Eta);
        Point3[] Moved(IReadOnlyList<Point3> points) => points.Select(p => p with { X = p.X + by * sin, Z = p.Z + by * cos }).ToArray();
        return section with { Upper = Moved(section.Upper), Lower = Moved(section.Lower) };
    }

    /// <summary>A tip chord of 220 mm that takes a leading radius of 50 mm.</summary>
    private static byte[] Wide() => Encoding.UTF8.GetBytes(Text("corners { leading 50 }").Replace("[(0,125),(0.28,125),(0.74,78),(1,25)]", "[(0,250),(0.28,250),(0.74,240),(1,220)]"));

    private static PlacedSection Shift(PlacedSection section, bool upper, double by)
    {
        Point3[] Moved(IReadOnlyList<Point3> points) => points.Select(p => p with { X = p.X + by }).ToArray();
        return upper ? section with { Upper = Moved(section.Upper) } : section with { Lower = Moved(section.Lower) };
    }

    private static CurveView Move(CurveView outline, int index, double span, double aft) => outline with
    {
        Points = outline.Points.Select((p, i) => i == index ? p with { Eta = p.Eta + span / (p.SpanMeters / p.Eta), SpanMeters = p.SpanMeters + span, Ordinate = p.Ordinate + aft } : p).ToArray()
    };

    internal static byte[] Foil(string corners) => Encoding.UTF8.GetBytes(Text(corners));

    // Its own text: the example that the models see may gain sections or words without moving a measured value here.
    private const string TwoSections = """
        foildsl "4.3"
        foil "Arc" {
          units mm
          half_span 470 mm
          evaluator "cfdw-cv" "2"
          symmetry mirror_y
          planform {
            leading cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0),(0.31,0),(0.69,-7),(1,0)] ids ["a", "b", "c", "d"] }
            trailing cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,125),(0.28,125),(0.74,78),(1,25)] ids ["a", "b", "c", "d"] }
            corners { leading 4 trailing 2 }
          }
          dihedral cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0),(0.3,0),(0.7,-7),(1,9)] ids ["a", "b", "c", "d"] }
          twist cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0),(0.3,0),(0.7,-1),(1,-5)] ids ["a", "b", "c", "d"] }
          thickness cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0.11),(0.3,0.11),(0.7,0.1),(1,0.08)] ids ["a", "b", "c", "d"] }
          profiles {
            profile "Arc" {
              upper cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,0.03),(0.21,0.074),(0.59,0.058),(0.88,0.02),(1,0)] ids ["a","b","c","d","e","f"] }
              lower cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,-0.02),(0.21,-0.055),(0.59,-0.038),(0.88,-0.01),(1,0)] ids ["a","b","c","d","e","f"] }
            }
          }
          sections { at root profile "Arc" at tip profile "Arc" }
          tip open
        }
        """;

    /// <summary>The cambered, twisted test foil with independent rails, in millimetres.</summary>
    internal static string Text(string corners) => TwoSections.ReplaceLineEndings("\n").Replace("corners { leading 4 trailing 2 }", corners);
}
