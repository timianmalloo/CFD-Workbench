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
            foreach (var (lead, trail) in new[] { ("8", "5"), ("4", "2"), ("2", "2") })
                foreach (var corner in Measure(Foil($"corners {{ leading {lead} trailing {trail} }}")))
                {
                    Equal(null, corner.Refusal, $"{lead}/{trail} {corner}");
                    Equal(true, corner.BlendLengthMeters > 0 && corner.LargestSurfaceErrorMeters <= WingRoundingCheck.PositionToleranceMeters);
                }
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
            double middle = (Planform.TipBlends(source)[0].StartEta + 1) / 2;
            Equal(double.PositiveInfinity, Error(source, middle, place: s => s with { Upper = s.Lower, Lower = s.Upper }), "swapped surfaces");
        });
        Check("CouncilRounding_JoinsAreSmooth", () =>
        {
            var outline = Planform.View(Foil("corners { leading 4 trailing 2 }"), "test", 0).Leading.Outline!;
            var good = WingRoundingCheck.Joins(outline)!.Value;
            Equal(true, WingRoundingCheck.Smooth(good.Edge) && WingRoundingCheck.Smooth(good.Tip), good.ToString());
            int join = outline.Points.Count - 6;
            // One leg turned is a tangent step, the next one moved along is a curvature step, a tip point off the line is a kink there.
            var tangent = WingRoundingCheck.Joins(Move(outline, join + 1, 0, 1e-6))!.Value.Edge;
            Equal(true, tangent.TangentRadians > 1e-8 && !WingRoundingCheck.Smooth(tangent), tangent.ToString());
            var curvature = WingRoundingCheck.Joins(Move(outline, join + 2, 0, 1e-6))!.Value.Edge;
            Equal(true, curvature.TangentRadians <= 1e-8 && !WingRoundingCheck.Smooth(curvature), curvature.ToString());
            Equal(false, WingRoundingCheck.Smooth(WingRoundingCheck.Joins(Move(outline, outline.Points.Count - 2, -1e-6, 0))!.Value.Tip));
            Equal(false, WingRoundingCheck.Smooth(good.Edge with { PositionGapMeters = 2e-8 }));
            Equal(false, WingRoundingCheck.Smooth(good.Edge with { TangentRadians = double.NaN }));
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
        });
    }

    private static IReadOnlyList<WingCornerCheck> Measure(byte[] source, double? least = null) =>
        WingRoundingCheck.Measure(source, Geometry.Assess(FoilSource.Parse(source)).Certificate!, least, 3, default);

    private static double Error(byte[] source, double eta, Func<PlacedSection, PlacedSection>? place = null, double certifiedShift = 0, bool shiftUpper = false)
    {
        var certificate = Geometry.Assess(FoilSource.Parse(source)).Certificate!;
        var view = Planform.View(source, "test", 0);
        double Aft(CurveView curve) => Planform.CurvatureAt(curve.Outline!, Planform.ParameterAtEta(curve.Outline!, eta)).Aft;
        var section = Placement.PlacedSections(source, [eta], [0, 0.5, 1]).Single();
        return WingRoundingCheck.SurfaceError([place?.Invoke(section) ?? section], e => Placement.Frame(source, e), _ => (Aft(view.Leading), Aft(view.Trailing)),
            view.HalfSpanMeters, (e, x, upper) =>
            {
                var box = Geometry.PointAt(certificate, e, x, upper);
                return upper == shiftUpper && certifiedShift != 0 ? box with { X = new(box.X.Lower + certifiedShift, box.X.Upper + certifiedShift) } : box;
            });
    }

    private static PlacedSection Shift(PlacedSection section, bool upper, double by)
    {
        Point3[] Moved(IReadOnlyList<Point3> points) => points.Select(p => p with { X = p.X + by }).ToArray();
        return upper ? section with { Upper = Moved(section.Upper) } : section with { Lower = Moved(section.Lower) };
    }

    private static CurveView Move(CurveView outline, int index, double span, double aft) => outline with
    {
        Points = outline.Points.Select((p, i) => i == index ? p with { SpanMeters = p.SpanMeters + span, Ordinate = p.Ordinate + aft } : p).ToArray()
    };

    internal static byte[] Foil(string corners) => Encoding.UTF8.GetBytes(Text(corners));

    /// <summary>The cambered, twisted test foil with independent rails, in millimetres.</summary>
    internal static string Text(string corners) => Assistant.CouncilSourceReply.Example.ReplaceLineEndings("\n").Replace("corners { leading 4 trailing 2 }", corners);
}
