using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// Deterministic low-order single-phase Tier-2 screening proxy calculator (<c>D-W3</c>, <c>D-W4</c>, <c>FR-150</c>).
/// Computes <c>C_lp</c>, <c>C_lbeta</c>, <c>25°</c>-bank <c>h_tip(25°)/c</c>, <c>alpha ∈ [0°, 6°]</c> <c>-Cp_min</c>,
/// outer-panel <c>Cl(V_max)</c>, and optional compact-fuselage trim drag (<c>Inferred</c> or <c>"not applied"</c>).
/// </summary>
public static class Tier2ProxyCalculator
{
    private const double BankAngleDeg = 25.0;
    private const double StabilizerAreaFraction = 0.22;
    private const double StabilizerAspectRatio = 6.0;
    private const double StabilizerOswald = 0.80;

    public static Tier2ProxyMetrics Compute(
        WingDesignBrief brief,
        RunReference reference,
        IReadOnlyList<SectionSample> vlmSections,
        IReadOnlyList<StripLoad> cruiseStrips,
        IReadOnlyList<StripLoad> vMaxStrips,
        double maxSuctionNegCpAlpha0To6,
        double meanWingCm)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(vlmSections);
        ArgumentNullException.ThrowIfNull(cruiseStrips);
        ArgumentNullException.ThrowIfNull(vMaxStrips);

        double sRef = Math.Max(1e-9, reference.SRef);
        double bRef = Math.Max(1e-9, reference.BRef);
        double cRef = Math.Max(1e-9, reference.CRef);

        var starboardCruise = cruiseStrips.Where(s => s.Y >= 0).OrderBy(s => s.Y).ToArray();
        double clpSum = 0.0;
        double clBetaSum = 0.0;

        foreach (var strip in starboardCruise)
        {
            double width = strip.YLow.HasValue && strip.YHigh.HasValue
                ? Math.Max(0.0, strip.YHigh.Value - strip.YLow.Value)
                : bRef / Math.Max(2, starboardCruise.Length * 2);

            double localDihedralRad = LocalDihedralRad(vlmSections, Math.Abs(strip.Eta));
            double localTanSweep = LocalTanQuarterChordSweep(vlmSections, Math.Abs(strip.Eta));

            // Strip roll damping derivative C_lp = -(4 / (S * b^2)) * int(2*pi*c*y^2 dy)
            clpSum += 2.0 * Math.PI * strip.Chord * width * strip.Y * strip.Y;

            // Dihedral + sweep roll-sideslip derivative C_lbeta
            clBetaSum += 2.0 * Math.PI * strip.Chord * width * strip.Y * Math.Sin(localDihedralRad)
                       + strip.ClLocal * strip.Chord * width * strip.Y * localTanSweep;
        }

        double rollDampingClp = -(4.0 / (sRef * bRef * bRef)) * clpSum;
        double rollSideslipClBeta = -(2.0 / (sRef * bRef)) * clBetaSum;

        // 25° bank tip submergence h_tip(25°) / c_ref
        var tipFrame = vlmSections[^1].Frame;
        double bankRad = BankAngleDeg * PlacementRule.RadiansPerDegree;
        double rolledTipRise = tipFrame.SpanMeters * Math.Sin(bankRad) + tipFrame.ElevationMeters * Math.Cos(bankRad);
        double hTip = brief.DepthM - rolledTipRise;
        double tipSubmergenceOverChord = hTip / cRef;

        // Outer-panel Cl at V_max (eta >= 0.70, excluding outermost provisional tip strip if interior outer strips exist)
        var outerNonProvisional = vMaxStrips.Where(s => s.Y >= 0 && s.Eta >= 0.70 && !s.Provisional).ToArray();
        var outerPool = outerNonProvisional.Length > 0
            ? outerNonProvisional
            : vMaxStrips.Where(s => s.Y >= 0 && s.Eta >= 0.70).ToArray();
        double outerClAtVMax = outerPool.Length > 0 ? outerPool.Min(s => s.ClLocal) : 0.0;

        // Optional compact-fuselage stabilizer trim-drag proxy (D-W4, K3D-SEC-08)
        double? trimDragN = null;
        string trimProvenance = "not applied";
        if (brief.FuselageLengthMm is { } fuseMm && fuseMm > 0.0)
        {
            double lFuseM = fuseMm / 1000.0;
            double sStab = StabilizerAreaFraction * sRef;
            double totalTrimDrag = 0.0;
            foreach (var op in brief.OperatingTargets)
            {
                double q = op.DynamicPressurePa;
                double pitchMomentNm = q * sRef * cRef * meanWingCm;
                double stabLiftN = -pitchMomentNm / lFuseM;
                double clStab = stabLiftN / (q * sStab);
                double cdTrim = (clStab * clStab) / (Math.PI * StabilizerAspectRatio * StabilizerOswald);
                totalTrimDrag += q * sStab * cdTrim;
            }
            trimDragN = totalTrimDrag / brief.OperatingTargets.Count;
            trimProvenance = string.Create(CultureInfo.InvariantCulture,
                $"Inferred (K3D-SEC-08, {fuseMm:0} mm fuselage)");
        }

        return new Tier2ProxyMetrics(
            RollDampingClp: rollDampingClp,
            RollSideslipClBeta: rollSideslipClBeta,
            TipSubmergence25DegOverChord: tipSubmergenceOverChord,
            MaxSuctionNegCpAlpha0To6: maxSuctionNegCpAlpha0To6,
            OuterPanelClAtVMax: outerClAtVMax,
            FuselageTrimDragN: trimDragN,
            FuselageTrimProvenance: trimProvenance,
            ScreeningTag: "Tier2ScreeningProxy");
    }

    private static double LocalDihedralRad(IReadOnlyList<SectionSample> sections, double eta)
    {
        if (sections.Count < 2) return 0.0;
        for (int i = 1; i < sections.Count; i++)
        {
            if (eta <= sections[i].Frame.Eta || i == sections.Count - 1)
            {
                double dy = sections[i].Frame.SpanMeters - sections[i - 1].Frame.SpanMeters;
                double dz = sections[i].Frame.ElevationMeters - sections[i - 1].Frame.ElevationMeters;
                return Math.Abs(dy) > 1e-9 ? Math.Atan2(dz, dy) : 0.0;
            }
        }
        return 0.0;
    }

    private static double LocalTanQuarterChordSweep(IReadOnlyList<SectionSample> sections, double eta)
    {
        if (sections.Count < 2) return 0.0;
        for (int i = 1; i < sections.Count; i++)
        {
            if (eta <= sections[i].Frame.Eta || i == sections.Count - 1)
            {
                var f0 = sections[i - 1].Frame;
                var f1 = sections[i].Frame;
                double dy = f1.SpanMeters - f0.SpanMeters;
                double x0 = f0.LeadingMeters + 0.25 * f0.ChordMeters;
                double x1 = f1.LeadingMeters + 0.25 * f1.ChordMeters;
                return Math.Abs(dy) > 1e-9 ? (x1 - x0) / dy : 0.0;
            }
        }
        return 0.0;
    }
}
