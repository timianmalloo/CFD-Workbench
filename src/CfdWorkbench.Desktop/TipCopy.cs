using System.Globalization;
using CfdWorkbench.Analysis;

namespace CfdWorkbench.Desktop;

/// <summary>
/// Approved Wave 13A Rounded &amp; Radiused Wing Tips UI copy (<c>DESIGN.md</c> <c>COPY-935..942</c>,
/// operator-approved 2026-11-27, <c>LAB-01</c> clean).
/// </summary>
public static class TipCopy
{
    public const string GroupHeading = "Tip";                                                                // COPY-935
    public const string LeTangentLabel = "LE tip tangent";
    public const string TeTangentLabel = "TE tip tangent";
    public const string TangentFree = "Free";                                                                // COPY-936
    public const string TangentVertical = "Vertical (G1)";                                                   // COPY-936
    public const string LeRadiusLabel = "LE tip radius";                                                     // COPY-937
    public const string TeRadiusLabel = "TE tip radius";                                                     // COPY-937
    public const string VerticalHandleRequired =                                                             // COPY-939
        "Vertical tip tangent requires a nonzero handle length along the tip edge.";
    public const string CapLabel = "3D tip cap";                                                             // COPY-940
    public const string CapFlat = "Flat (open)";                                                             // COPY-940
    public const string CapRounded = "Rounded";                                                              // COPY-940
    public const string CapRatioLabel = "Cap ratio";                                                         // COPY-940
    public const string CapRatioHelp = "1.00 = semicircular";                                                // COPY-940
    public const string OverallSpanLabel = "Overall span (with cap)";
    public const string VerticalTipHandleNote =
        "Vertical tip tangent (G1): handle moves fore and aft along the tip edge only.";

    // Tip corners (docs/specs/rounded-wing-tips.md C2, RTIP2-COPY-01..13, proposed: numbered in DESIGN.md on approval).
    public const string CornerShapeLabel = "Corner shape";                                                   // RTIP2-COPY-01
    public const string ShapeSharp = "Sharp";                                                                // RTIP2-COPY-01
    public const string ShapeRounded = "Rounded corners";                                                    // RTIP2-COPY-01
    public const string ShapeRound = "Round tip";                                                            // RTIP2-COPY-01
    public const string LeCornerLabel = "LE corner radius";                                                  // RTIP2-COPY-02
    public const string TeCornerLabel = "TE corner radius";                                                  // RTIP2-COPY-02
    public const string CornerChordLabel = "Corner chord";                                                   // RTIP2-COPY-02
    public const string FlatLabel = "Flat tip edge";                                                         // RTIP2-COPY-02
    public const string CornerRadiusHelp =                                                                   // RTIP2-COPY-03
        "Tightest radius in the smooth (G2) blend. A circular fillet of the same radius would be slightly shorter. 0 = sharp.";
    public const string SetByRoundTip = "Set by Round tip";                                                  // RTIP2-COPY-06
    public const string LegacyTangent = "This edge uses the earlier tip tangent. Set its tip tangent to Free first."; // RTIP2-COPY-08
    public const string LeBlendLabel = "LE blend on tip edge";                                               // RTIP2-COPY-12
    public const string TeBlendLabel = "TE blend on tip edge";                                               // RTIP2-COPY-12

    /// <summary>The radius row's limit note (spec B1), at the 0.01 mm typed-length precision.</summary>
    public static string MaxHere(double maxMeters) => $"(max {Quantity.TypedLength(maxMeters)} mm here)";

    /// <summary>RTIP2-COPY-07: the flat tip edge's minimum.</summary>
    public static string FlatMinimum(double minMeters) =>                                                    // RTIP2-COPY-07
        $"Minimum {Quantity.TypedLength(minMeters)} mm (the larger of 5 mm and 2 % of the root chord).";

    /// <summary>The flat tip edge's note under Round tip (spec B1).</summary>
    public static string KeepsMinimum(double minMeters) => $"Keeps the {Quantity.TypedLength(minMeters)} mm minimum flat";

    /// <summary>The plan view's live pill on a radius-handle drag (spec B1): <c>R = 18.00 mm · flat 33.44 mm</c>.</summary>
    public static string RadiusPill(double radiusMeters, double flatMeters) =>
        $"R = {Quantity.TypedLength(radiusMeters)} mm · flat {Quantity.TypedLength(flatMeters)} mm";

    /// <summary>COPY-941 single source of truth shared with Area 3 <see cref="Labels.RoundedTipCapNotice"/>.</summary>
    public static string AnalysisCapNotModelled => Labels.RoundedTipCapNotice;                               // COPY-941

    /// <summary>COPY-938: <c>DSL-TIP-RADIUS-BOUNDS</c> refusal copy with exact max feasible radius.</summary>
    public static string RadiusOutOfBounds(double requestedMm, double maxMm) =>                              // COPY-938
        string.Create(CultureInfo.InvariantCulture,
            $"Tip radius {requestedMm:0.0} mm exceeds feasible envelope (max {maxMm:0.00} mm at current tip chord and span). Use {maxMm:0.00} mm");

    /// <summary>COPY-942: Dual span disclosure shown when <c>tip rounded</c> is active.</summary>
    public static string DualSpanDisclosure(double projectedSpanMm, double overallSpanMm) =>                 // COPY-942
        string.Create(CultureInfo.InvariantCulture,
            $"Projected loft span: {projectedSpanMm:0.0} mm · Overall span (with cap): {overallSpanMm:0.0} mm");
}
