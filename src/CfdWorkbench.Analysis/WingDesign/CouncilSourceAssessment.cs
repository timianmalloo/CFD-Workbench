using System.Text;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// Local geometry evidence for one unmodified draft. SourceBlake3 is empty when there are no
/// admissible UTF-8 bytes. OutlineProjectionVerified covers sampled blends on both sides only.
/// </summary>
public sealed record CouncilSourceAssessment(
    bool Certified,
    string Status,
    string SourceBlake3,
    string? SurfaceHash = null,
    double? RootChordMeters = null,
    double? CornerChordMeters = null,
    double? FlatTipEdgeMeters = null,
    double? LeadingRadiusMeters = null,
    double? TrailingRadiusMeters = null,
    bool OutlineProjectionVerified = false)
{
    // Same UTF-8 ceiling as FoilSource.Parse, checked before allocating a source buffer.
    private const int MaxSourceBytes = 1_048_576;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static CouncilSourceAssessment Assess(string foilDsl, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string digest = "";
        string? surface = null;
        CouncilSourceAssessment Refuse(string code) => new(false, code, digest, surface);

        try
        {
            if (foilDsl is null) return Refuse("DSL-LEX");
            if (foilDsl.Length > MaxSourceBytes || Utf8.GetByteCount(foilDsl) > MaxSourceBytes)
                return Refuse("DSL-LIMIT");
            byte[] source = Utf8.GetBytes(foilDsl);
            digest = Identity.Blake3(source);
            var parsed = FoilSource.Parse(source);
            cancellation.ThrowIfCancellationRequested();
            if (!parsed.IsParsed) return Refuse(parsed.Diagnostics[0].Code);
            surface = parsed.SurfaceHash;
            var geometry = Geometry.Assess(parsed);
            cancellation.ThrowIfCancellationRequested();
            if (geometry.Status != GeometryStatus.Certified || geometry.Certificate is not { } certificate)
                return Refuse(geometry.Status == GeometryStatus.Unsupported ? "GEOMETRY-UNSUPPORTED" : geometry.Code);
            if (certificate.SourceHash != parsed.SourceHash || certificate.SurfaceHash != surface)
                return Refuse("GEOMETRY-IDENTITY");

            var (root, _) = FoilSource.RootAndTipChords(source);
            var tip = TipCornerState.Of(source);
            if (tip?.FlatTipEdgeMeters is not double flat || tip.LeadingRadiusMeters is not double leading ||
                tip.TrailingRadiusMeters is not double trailing)
                return Refuse("DSL-TIP-CORNER-BOUNDS");
            cancellation.ThrowIfCancellationRequested();
            bool rounded = leading > 0 || trailing > 0;
            if (rounded && !CheckProjection(source, flat, cancellation))
                return Refuse("GEOMETRY-OUTLINE");
            return new(true, "Certified", digest, surface, root, tip.CornerChordMeters, flat, leading, trailing, rounded);
        }
        catch (EncoderFallbackException) { return Refuse("DSL-LEX"); }
        catch (ContractError error) { return Refuse(error.Code); }
        // Untrusted source boundary. Keep caller cancellation and runtime failures visible.
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException
            or FormatException or IndexOutOfRangeException or KeyNotFoundException or System.Text.Json.JsonException)
        {
            return Refuse("DSL-GEOMETRY");
        }
    }

    private static readonly double[] Fractions = [0, 0.5, 1];

    private static bool CheckProjection(byte[] source, double flat, CancellationToken cancellation)
    {
        var blends = Planform.TipBlends(source);
        if (blends.Count == 0) return false;
        // One sample inside each blend and one on the flat end. Include separated points
        // through the thickness, since the upper and lower edges alone may coincide.
        var etas = blends.Select(blend => (blend.StartEta + 1) / 2).Append(1.0).ToArray();
        foreach (var section in Placement.PlacedSections(source, etas, Fractions, cancellation))
        {
            cancellation.ThrowIfCancellationRequested();
            var frame = Placement.Frame(source, section.Eta);
            if (section.Eta == 1 && Math.Abs(frame.ChordMeters - flat) > ToleranceMeters) return false;
            if (!FollowsOutline(frame, section)) return false;
        }
        return true;
    }

    private const double ToleranceMeters = 1e-8; // Core Geometry.PointAt resolution.

    internal static bool FollowsOutline(StationFrame frame, PlacedSection section)
    {
        var (sin, cos) = double.SinCosPi(frame.TwistDegrees / 180);
        // Project along the local chord after undoing the section twist about its nose.
        bool Matches(Point3 point, double expected)
        {
            double along = (point.X - frame.LeadingMeters) * cos - (point.Z - frame.ElevationMeters) * sin;
            return Math.Abs(along - expected) <= ToleranceMeters && Math.Abs(point.Y - frame.SpanMeters) <= ToleranceMeters;
        }
        for (int i = 0; i < Fractions.Length; i++)
        {
            double expected = Fractions[i] * frame.ChordMeters;
            if (!Matches(section.Upper[i], expected) || !Matches(section.Lower[i], expected)) return false;
        }
        var upper = section.Upper[1];
        var lower = section.Lower[1];
        return (upper.X - lower.X) * sin + (upper.Z - lower.Z) * cos > 0;
    }
}
