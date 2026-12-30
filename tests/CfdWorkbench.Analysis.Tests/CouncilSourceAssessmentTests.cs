using System.Text;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal static class CouncilSourceAssessmentTests
{
    internal static void Run()
    {
        Check("CouncilSource_MauiLeadingOnly", MauiLeadingOnly);
        Check("CouncilSource_CustomRailsAndProfile", CustomRailsAndProfile);
        Check("CouncilSource_EarlierGrammarsWithoutCorners", EarlierGrammarsWithoutCorners);
        Check("CouncilSource_CapAlone", CapAlone);
        Check("CouncilSource_EachSurfaceMustFollowOutline", EachSurfaceMustFollowOutline);
        Check("CouncilSource_InertRefusals", InertRefusals);
        Check("CouncilSource_BoundsAndCancellation", BoundsAndCancellation);
    }

    private static void MauiLeadingOnly()
    {
        // The below-limit control in docs/proof/council-intent-rev4/Replay.cs.
        const string text = "I want tapered outline with tip chord less than 20% of root chord\n" +
            "Tip must be rounded at leading edge, can be rounded at trailing edge as well";
        var taper = StudioBriefExtractor.ExtractFromPlainText(text).Document.FindConstraint("taper")!;
        var brief = WingBriefCompiler.Compile(new WingBriefRequest("surf", null, 90, 8, [10, 15, 20],
            MaxSpanM: 0.94, TargetAreaM2: 0.08, Taper: taper.Quantity?.Value, RawUserPrompt: text));
        var original = new OfflineWingStrategist().Strategize(brief, candidateCount: 4).Candidates
            .Single(wing => wing.TipChordMeters / wing.RootChordMeters < 0.2);
        string source = Encoding.UTF8.GetString(WingReportModels.DecodeChunks(original.FoilDslBase64Chunks));
        const string end = "  }\n  dihedral cv";
        Equal(true, source.Contains("units m\n") && source.Contains(end) && !source.Contains("corners "));
        var result = Certified(source.Replace(end, "    corners { leading 0.002 }\n" + end));
        Equal(false, original.SurfaceHash == result.SurfaceHash);
        Equal(0.002, result.LeadingRadiusMeters);
        Equal(0.0, result.TrailingRadiusMeters);
        Equal(true, result.OutlineProjectionVerified);
        double root = result.RootChordMeters!.Value;
        double corner = result.CornerChordMeters!.Value / root;
        double flat = result.FlatTipEdgeMeters!.Value / root;
        Equal(true, Math.Abs(corner - 0.196) < 1e-6 && Math.Abs(flat - 0.187768) < 1e-6,
            FormattableString.Invariant($"corner {corner:R}, flat {flat:R}"));
    }

    private static void CustomRailsAndProfile()
    {
        var result = Certified(Custom);
        Equal(0.125, result.RootChordMeters);
        Equal(0.025, result.CornerChordMeters);
        Equal(true, result.FlatTipEdgeMeters is > 0 and < 0.025);
        Equal(0.004, result.LeadingRadiusMeters);
        Equal(0.002, result.TrailingRadiusMeters);
        Equal(true, result.OutlineProjectionVerified);
        var commented = Certified("# π 🌊\r\n" + Custom);
        Equal(false, commented.SourceBlake3 == result.SourceBlake3);
        Equal(result.SurfaceHash, commented.SurfaceHash);

        // Independently check both sides inside each blend against the rational evaluator.
        var bytes = Encoding.UTF8.GetBytes(Custom);
        var certificate = Geometry.Assess(FoilSource.Parse(bytes)).Certificate!;
        foreach (var blend in Planform.TipBlends(bytes))
        {
            double eta = blend.StartEta + 0.75 * (1 - blend.StartEta);
            var sample = Placement.PlacedSections(bytes, [eta], [0.1, 0.9]).Single();
            int i = blend.Rail == "leading" ? 0 : 1;
            foreach (bool upper in new[] { true, false })
            {
                var point = (upper ? sample.Upper : sample.Lower)[i];
                var enclosure = Geometry.PointAt(certificate, eta, i == 0 ? 0.1 : 0.9, upper);
                Equal(true, Within(point.X, enclosure.X) && Within(point.Z, enclosure.Z), $"{blend.Rail}, upper={upper}");
            }
        }

        static bool Within(double value, EnclosedOrdinate bound) =>
            value >= bound.Lower - 1e-8 && value <= bound.Upper + 1e-8;
    }

    private static void CapAlone()
    {
        var cap = Certified(Custom.Replace(Corners, "").Replace("tip open", "tip rounded"));
        Equal(0.0, cap.LeadingRadiusMeters);
        Equal(0.0, cap.TrailingRadiusMeters);
        Equal(cap.CornerChordMeters, cap.FlatTipEdgeMeters);
        Equal(false, cap.OutlineProjectionVerified);
    }

    private static void EachSurfaceMustFollowOutline()
    {
        var bytes = Encoding.UTF8.GetBytes(Custom);
        var frame = Placement.Frame(bytes, 1);
        var tip = Placement.PlacedSections(bytes, [1], [0, 0.5, 1]).Single();
        var sharp = Placement.PlacedSections(Encoding.UTF8.GetBytes(Custom.Replace(Corners, "")), [1], [0, 0.5, 1]).Single();
        Equal(true, CouncilSourceAssessment.FollowsOutline(frame, tip));
        Equal(false, CouncilSourceAssessment.FollowsOutline(frame, tip with { Lower = sharp.Lower }));
        Equal(false, CouncilSourceAssessment.FollowsOutline(frame, tip with { Upper = sharp.Upper }));
        Equal(false, CouncilSourceAssessment.FollowsOutline(frame, tip with { Lower = tip.Upper }));
    }

    private static CouncilSourceAssessment Certified(string source)
    {
        var result = CouncilSourceAssessment.Assess(source, default);
        Equal(true, result.Certified, result.Status);
        var bytes = Encoding.UTF8.GetBytes(source);
        Equal(Identity.Blake3(bytes), result.SourceBlake3);
        Equal(FoilSource.Parse(bytes).SurfaceHash, result.SurfaceHash);
        return result;
    }

    private static void EarlierGrammarsWithoutCorners()
    {
        byte[] original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "foils", "example.foil"));
        foreach (var bytes in new[] { original, FoilSource.EnsureHeader41(original), FoilSource.EnsureHeader42(original),
            FoilSource.EnsureHeader43(original) })
        {
            var result = Certified(Encoding.UTF8.GetString(bytes));
            Equal(Identity.Blake3(bytes), result.SourceBlake3);
            Equal(false, result.OutlineProjectionVerified);
        }
    }

    private static void InertRefusals()
    {
        Refused("foildsl \"99\"", "DSL-VERSION");
        Refused(Custom.Replace("at tip profile \"Arc\"", "at tip profile \"Secret\""), "DSL-REFERENCE");
        int start = Custom.IndexOf("upper cv", StringComparison.Ordinal);
        int end = Custom.IndexOf("sections {", StringComparison.Ordinal);
        Refused(Custom[..start] + "asset sha256 \"" + new string('a', 64) + "\" } } " + Custom[end..], "DSL-REFERENCE");
        Refused(Custom.Replace(Corners, "corners { leading 500 }"), "DSL-TIP-CORNER-BOUNDS");
        Refused(Custom.Replace("tip open", "tip point"), "GEOMETRY-UNSUPPORTED");
        Refused(Custom.Replace(" ids [\"a\", \"b\", \"c\", \"d\"]", ""), "GEOMETRY-UNSUPPORTED");
    }

    private static void Refused(string source, string code, bool hasBytes = true)
    {
        var result = CouncilSourceAssessment.Assess(source, default);
        Equal(false, result.Certified);
        Equal(code, result.Status);
        Equal(hasBytes ? Identity.Blake3(Encoding.UTF8.GetBytes(source)) : "", result.SourceBlake3);
        Equal(true, result.RootChordMeters is null && result.CornerChordMeters is null && result.FlatTipEdgeMeters is null &&
            result.LeadingRadiusMeters is null && result.TrailingRadiusMeters is null && !result.OutlineProjectionVerified);
    }

    private static void BoundsAndCancellation()
    {
        Refused("\ud800", "DSL-LEX", hasBytes: false);
        Refused(new string('π', 524289), "DSL-LIMIT", hasBytes: false);
        var cancelled = new CancellationToken(canceled: true);
        try { CouncilSourceAssessment.Assess(Custom, cancelled); }
        catch (OperationCanceledException error) when (error.CancellationToken == cancelled) { return; }
        throw new InvalidOperationException("The cancelled assessment returned.");
    }

    // Independent rails, custom cambered quintic, nonzero twist and elevation, millimetres.
    private const string Corners = "corners { leading 4 trailing 2 }";
    private const string Custom = """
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
}
