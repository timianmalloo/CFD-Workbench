using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// Tier-1 spanwise station screener (<c>FR-150</c>, <c>AI-02</c>).
/// Screens every authored station (<c>root 0%</c>, <c>mid 55%</c>, <c>tip 100%</c>, or 4-station override)
/// across <c>Ncrit = 2, 4</c> and <c>alpha ∈ [0°, 6°]</c> <c>-Cp_min</c> via <see cref="Section2dEvaluator"/>
/// without ever silently swapping the user's section (<c>AI-02</c>).
/// </summary>
public sealed class Tier1StationScreener
{
    private readonly Section2dEvaluator sectionEvaluator;

    public Tier1StationScreener(Section2dEvaluator? sectionEvaluator = null)
    {
        this.sectionEvaluator = sectionEvaluator ?? new Section2dEvaluator();
    }

    public IReadOnlyList<Tier1StationScreenResult> ScreenStations(
        WingDesignBrief brief,
        WingStrategyCandidateRecord candidate,
        byte[] foilDslBytes,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(foilDslBytes);

        var etas = new double[candidate.Stations.Count];
        for (int i = 0; i < candidate.Stations.Count; i++)
            etas[i] = ResolveStationEta(candidate.Stations[i]);

        IReadOnlyList<SectionSample> samples = PanelMethod.SampleSections(foilDslBytes, etas, PanelMethod.DefaultPanelCount, cancellation);
        double vMin = brief.OperatingTargets[0].SpeedMps;
        double vCruise = brief.OperatingTargets[brief.OperatingTargets.Count / 2].SpeedMps;
        double vMax = brief.OperatingTargets[^1].SpeedMps;
        double sigmaAtVMax = brief.OperatingTargets[^1].CavitationNumberSigma;

        var results = new List<Tier1StationScreenResult>(candidate.Stations.Count);
        for (int i = 0; i < candidate.Stations.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var spec = candidate.Stations[i];
            var sample = samples[i];
            double chord = sample.Frame.ChordMeters;
            double reMin = vMin * chord / brief.Water.Nu;
            double reCruise = vCruise * chord / brief.Water.Nu;
            double reMax = vMax * chord / brief.Water.Nu;

            var nfSection = Section2dEvaluator.ToNeuralFoilSection(sample, spec.ProfileId);
            var preparedPanel = PanelMethod.Prepare(sample, cancellation);
            var eval = sectionEvaluator.Evaluate(nfSection, preparedPanel, reCruise, alphaDeg: 2.0, cancellation);

            var warnings = new List<string>();
            if (!eval.Computable && eval.UncomputableReason is not null)
                warnings.Add(eval.UncomputableReason);
            bool insideRe = true;
            if (reMin < WingBriefCompiler.AdmittedReMin)
            {
                insideRe = false;
                warnings.Add($"ReBelowAdmittedMin ({reMin:0} < {WingBriefCompiler.AdmittedReMin:0})");
            }
            if (reMax > WingBriefCompiler.AdmittedReMax)
            {
                insideRe = false;
                warnings.Add($"ReAboveAdmittedMax ({reMax:0} > {WingBriefCompiler.AdmittedReMax:0})");
            }
            if (eval.MinAnalysisConfidence < 0.50)
                warnings.Add("LowAnalysisConfidenceBelowFloor");
            else if (eval.MinAnalysisConfidence < 0.85)
                warnings.Add("LowAnalysisConfidenceAdvisory");
            if (eval.NcritSpreadPct > 12.0)
                warnings.Add("NcritSpreadAbove12Pct");
            if (eval.MaxSuctionNegCpAlpha0To6 > sigmaAtVMax)
                warnings.Add("SuctionPeakExceedsSigmaAtVMax (K3D-SEC-09)");

            results.Add(new Tier1StationScreenResult(
                StationLabel: spec.StationLabel,
                Eta: etas[i],
                ProfileId: spec.ProfileId,
                LocalReynolds: reCruise,
                ClAt2Deg: eval.ClAtAlphaNcrit4,
                CdNcrit2: eval.CdNcrit2,
                CdNcrit4: eval.CdNcrit4,
                NcritSpreadPct: eval.NcritSpreadPct,
                MinAnalysisConfidence: eval.MinAnalysisConfidence,
                MaxSuctionNegCp: eval.MaxSuctionNegCpAlpha0To6,
                InsideAdmittedReBracket: insideRe,
                Warnings: warnings));
        }

        return results;
    }

    private static double ResolveStationEta(SpanStationSpec st)
    {
        if (st.EtaOverride.HasValue) return st.EtaOverride.Value;
        string label = (st.StationLabel ?? "").Trim();
        if (string.Equals(label, "root", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(label, "center", StringComparison.OrdinalIgnoreCase))
            return 0.0;
        if (string.Equals(label, "tip", StringComparison.OrdinalIgnoreCase))
            return 1.0;
        if (label.EndsWith('%') && double.TryParse(label[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
            return pct * 0.01;
        return 0.55;
    }
}
