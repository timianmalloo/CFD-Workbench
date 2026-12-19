using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

internal sealed record Section2dPointEval(
    bool Computable,
    string? UncomputableReason,
    double ClAtAlphaNcrit2,
    double ClAtAlphaNcrit4,
    double CdNcrit2,
    double CdNcrit4,
    double CmNcrit4,
    double NcritSpreadPct,
    double MinAnalysisConfidence,
    double MaxSuctionNegCpAlpha0To6,
    double PanelClAt2Deg);

internal sealed record CatalogSectionGeometryMetrics(
    double ThicknessRatio,
    double XMaxThickness,
    double MaxCamber,
    NeuralFoilSection NeuralFoilSection,
    SectionSample CosinePanelSection);

/// <summary>
/// Unified 2D section evaluator (<c>DM7</c>) shared by <see cref="CatalogEnvelopeEvaluator"/> and
/// <see cref="Tier1StationScreener"/>. Combines <see cref="NeuralFoilPolarSource"/> (<c>Ncrit = 2, 4</c>)
/// with <see cref="PanelMethod"/> across <c>alpha ∈ [0°, 6°]</c> for suction-peak air-dam screening (<c>K3D-SEC-09</c>).
/// </summary>
public sealed class Section2dEvaluator
{
    public const string PanelMethodVersion = "linear-vortex-200p/1";
    internal static readonly double[] SuctionAlphasDeg = [0.0, 2.0, 4.0, 6.0];

    private readonly NeuralFoilPolarSource neuralFoil = new(_ => null);

    internal static CatalogSectionGeometryMetrics ExtractCatalogGeometry(CatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Coordinates is null)
            throw new ContractError("CAT-UNAVAILABLE", $"Catalog entry '{entry.Id}' has no coordinates.");

        string coordSha = Identity.Sha256(entry.Coordinates);
        var dat = DatImport.Parse(entry.Coordinates);

        double maxT = 0.0;
        double xMaxT = 0.0;
        double maxCamber = 0.0;
        int nPts = Math.Min(dat.Upper.Count, dat.Lower.Count);
        for (int i = 0; i < nPts; i++)
        {
            double x = 0.5 * (dat.Upper[i].X + dat.Lower[i].X);
            double t = dat.Upper[i].Y - dat.Lower[i].Y;
            double c = Math.Abs(0.5 * (dat.Upper[i].Y + dat.Lower[i].Y));
            if (t > maxT)
            {
                maxT = t;
                xMaxT = x;
            }
            if (c > maxCamber) maxCamber = c;
        }

        // Emit minimal valid FoilDSL 4.3 (degree-3 rails/channels, DatImport.Fit) without heavy Geometry.Assess
        // so all 80 catalog Gen sections run through the exact Placement -> RunPolarResolver pipeline in < 1s.
        var fitted = DatImport.Fit(dat, entry.Id);
        string profileBlock = string.Join("\n", fitted.ProfileBlock.Split('\n').Select(line => "    " + line));
        string tcText = Math.Clamp(maxT, 0.04, 0.25).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        string miniDsl =
            "foildsl \"4.3\"\n" +
            $"foil {Jcs.Quote(entry.Id)} {{\n" +
            "  units m\n" +
            "  half_span 0.5 m\n" +
            "  evaluator \"cfdw-cv\" \"2\"\n" +
            "  symmetry mirror_y\n" +
            "  planform {\n" +
            "    leading cv { degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.333333, 0), (0.666667, 0), (1, 0)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"] }\n" +
            "    trailing cv { degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0.1), (0.333333, 0.1), (0.666667, 0.1), (1, 0.1)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"] }\n" +
            "  }\n" +
            "  dihedral cv { degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.333333, 0), (0.666667, 0), (1, 0)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"] }\n" +
            "  twist cv { degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.333333, 0), (0.666667, 0), (1, 0)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"] }\n" +
            $"  thickness cv {{ degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, {tcText}), (0.333333, {tcText}), (0.666667, {tcText}), (1, {tcText})] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"] }}\n" +
            "  profiles {\n" +
            profileBlock + "\n" +
            "  }\n" +
            $"  sections {{ at root profile {Jcs.Quote(entry.Id)} at tip profile {Jcs.Quote(entry.Id)} }}\n" +
            "  tip open\n" +
            "}\n";

        byte[] dslBytes = System.Text.Encoding.UTF8.GetBytes(miniDsl);
        var panelSample = PanelMethod.SampleSection(dslBytes, 0.0, PanelMethod.DefaultPanelCount, CancellationToken.None);
        var nfSection = ToNeuralFoilSection(panelSample, coordSha);

        return new CatalogSectionGeometryMetrics(maxT, xMaxT, maxCamber, nfSection, panelSample);
    }

    internal static NeuralFoilSection ToNeuralFoilSection(SectionSample sample, string profileId)
    {
        var upper = new double[sample.X.Count];
        var lower = new double[sample.X.Count];
        for (int i = 0; i < sample.X.Count; i++)
        {
            upper[i] = sample.Camber[i] + 0.5 * sample.Thickness[i];
            lower[i] = sample.Camber[i] - 0.5 * sample.Thickness[i];
        }
        return new NeuralFoilSection(profileId, profileId, sample.X, upper, lower);
    }

    internal Section2dPointEval Evaluate(
        NeuralFoilSection nfSection,
        PanelMethod.Prepared preparedPanel,
        double reynolds,
        double alphaDeg,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var ev2 = neuralFoil.Evaluate(nfSection, alphaDeg, reynolds, ncrit: 2.0, cancellation);
        var ev4 = neuralFoil.Evaluate(nfSection, alphaDeg, reynolds, ncrit: 4.0, cancellation);

        double maxNegCp = 0.0;
        double panelClAt2 = 0.0;
        foreach (double a in SuctionAlphasDeg)
        {
            cancellation.ThrowIfCancellationRequested();
            var pr = preparedPanel.Solve(a, cancellation);
            maxNegCp = Math.Max(maxNegCp, -pr.CpMin);
            if (Math.Abs(a - 2.0) < 1e-9)
                panelClAt2 = pr.Cl;
        }

        if (!ev2.Computable || !ev4.Computable || ev2.Prediction is null || ev4.Prediction is null)
        {
            return new Section2dPointEval(
                Computable: false,
                UncomputableReason: ev2.Reason ?? ev4.Reason ?? "Section polar evaluation failed.",
                ClAtAlphaNcrit2: 0.0,
                ClAtAlphaNcrit4: 0.0,
                CdNcrit2: 0.0,
                CdNcrit4: 0.0,
                CmNcrit4: 0.0,
                NcritSpreadPct: 0.0,
                MinAnalysisConfidence: 0.0,
                MaxSuctionNegCpAlpha0To6: maxNegCp,
                PanelClAt2Deg: panelClAt2);
        }

        double cd2 = ev2.Prediction.Cd;
        double cd4 = ev4.Prediction.Cd;
        double spreadPct = 100.0 * Math.Abs(cd2 - cd4) / Math.Max(1e-9, cd4);
        double minConf = Math.Min(ev2.Prediction.AnalysisConfidence, ev4.Prediction.AnalysisConfidence);

        return new Section2dPointEval(
            Computable: true,
            UncomputableReason: null,
            ClAtAlphaNcrit2: ev2.Prediction.Cl,
            ClAtAlphaNcrit4: ev4.Prediction.Cl,
            CdNcrit2: cd2,
            CdNcrit4: cd4,
            CmNcrit4: ev4.Prediction.Cm,
            NcritSpreadPct: spreadPct,
            MinAnalysisConfidence: minConf,
            MaxSuctionNegCpAlpha0To6: maxNegCp,
            PanelClAt2Deg: panelClAt2);
    }

    internal (bool Computable, string? Reason, double ClNcrit4, double CdNcrit2, double CdNcrit4, double CmNcrit4, double MinConfidence) EvaluateNeuralFoilOnly(
        NeuralFoilSection nfSection,
        double reynolds,
        double alphaDeg,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var ev2 = neuralFoil.Evaluate(nfSection, alphaDeg, reynolds, ncrit: 2.0, cancellation);
        var ev4 = neuralFoil.Evaluate(nfSection, alphaDeg, reynolds, ncrit: 4.0, cancellation);
        if (!ev2.Computable || !ev4.Computable || ev2.Prediction is null || ev4.Prediction is null)
            return (false, ev2.Reason ?? ev4.Reason ?? "Section polar evaluation failed.", 0.0, 0.0, 0.0, 0.0, 0.0);
        return (
            true,
            null,
            ev4.Prediction.Cl,
            ev2.Prediction.Cd,
            ev4.Prediction.Cd,
            ev4.Prediction.Cm,
            Math.Min(ev2.Prediction.AnalysisConfidence, ev4.Prediction.AnalysisConfidence));
    }
}
