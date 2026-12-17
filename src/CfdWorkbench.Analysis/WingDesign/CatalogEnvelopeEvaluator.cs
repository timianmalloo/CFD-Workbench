using System.Collections.Concurrent;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

public sealed record EnvelopeCacheKey(
    string ProfileId,
    string ProfileCoordinateSha256,
    string NeuralFoilMethodId,
    string NeuralFoilMethodVersion,
    string PanelMethodVersion,
    int PanelCount,
    string EnvelopeGridAndRuleVersion);

public sealed record CatalogSectionEnvelope(
    string ProfileId,
    string Designation,
    bool Computable,
    string? UncomputableReason,
    double ThicknessRatio,
    double XMaxThickness,
    double MaxCamber,
    double Cm0AtRe5e5Alpha0Ncrit4,
    double ClAtRe2e5Alpha2Ncrit4,
    double CdNcrit2AtRe2e5Alpha2,
    double CdNcrit4AtRe2e5Alpha2,
    double NcritSpreadAtRe2e5Alpha2,
    double MinAnalysisConfidenceAtRe2e5Alpha2,
    double ClAtRe5e5Alpha2Ncrit4,
    double CdNcrit2AtRe5e5Alpha2,
    double CdNcrit4AtRe5e5Alpha2,
    double MinAnalysisConfidenceAtRe5e5Alpha2,
    double MaxSuctionNegCpAlpha0To6,
    IReadOnlyList<string> EligibleRoles);

/// <summary>
/// Cancellable-safe, per-section memoized derived capability envelope evaluator (<c>FR-145</c>, <c>DM7</c>/<c>DM11</c>, <c>DATA-F</c>).
/// Never uses <c>Lazy&lt;T&gt;</c>; checks <see cref="CancellationToken"/> between sections and inserts only completed evaluations.
/// </summary>
public sealed class CatalogEnvelopeEvaluator
{
    public const string EnvelopeGridVersion = "env-grid-v1/" + DesignPrincipleRulebook.RulebookVersion;

    private readonly Section2dEvaluator sectionEvaluator;
    private readonly ConcurrentDictionary<EnvelopeCacheKey, CatalogSectionEnvelope> cache = new();

    public CatalogEnvelopeEvaluator(Section2dEvaluator? sectionEvaluator = null)
    {
        this.sectionEvaluator = sectionEvaluator ?? new Section2dEvaluator();
    }

    public void ClearCache() => cache.Clear();

    public IReadOnlyList<CatalogSectionEnvelope> EvaluateAll(CancellationToken cancellation = default)
    {
        var entries = Catalog.Load()
            .Where(e => e.Class == AdmissionClass.Gen && e.DisabledReason is null && e.Coordinates is not null)
            .OrderBy(e => e.Id, StringComparer.Ordinal)
            .ToArray();

        var results = new List<CatalogSectionEnvelope>(entries.Length);
        foreach (var entry in entries)
        {
            cancellation.ThrowIfCancellationRequested();
            results.Add(EvaluateEntry(entry, cancellation));
        }
        return results.ToArray();
    }

    public CatalogSectionEnvelope EvaluateById(string profileId, CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(profileId))
            throw new ContractError("CAT-UNAVAILABLE", "Profile ID is required.");

        var entry = Catalog.Load().FirstOrDefault(e => string.Equals(e.Id, profileId.Trim(), StringComparison.Ordinal));
        if (entry is null)
            throw new ContractError("CAT-UNAVAILABLE", $"Profile '{profileId}' is not in the catalog.");
        if (entry.Class == AdmissionClass.Link)
            throw new ContractError("WING-CATALOG-LINK-FORBIDDEN", $"Cite-only LINK profile '{entry.Id}' cannot be copied or evaluated (COMMIT-02).");
        if (entry.Class != AdmissionClass.Gen || entry.DisabledReason is not null || entry.Coordinates is null)
            throw new ContractError("CAT-UNAVAILABLE", $"Profile '{entry.Id}' is not an active Gen catalog entry.");

        return EvaluateEntry(entry, cancellation);
    }

    public CatalogSectionEnvelope EvaluateEntry(CatalogEntry entry, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellation.ThrowIfCancellationRequested();

        if (entry.Class == AdmissionClass.Link)
            throw new ContractError("WING-CATALOG-LINK-FORBIDDEN", $"Cite-only LINK profile '{entry.Id}' cannot be copied or evaluated (COMMIT-02).");
        if (entry.Class != AdmissionClass.Gen || entry.DisabledReason is not null || entry.Coordinates is null)
            throw new ContractError("CAT-UNAVAILABLE", $"Profile '{entry.Id}' is not an active Gen catalog entry.");

        string coordSha = Identity.Sha256(entry.Coordinates);
        var key = new EnvelopeCacheKey(
            ProfileId: entry.Id,
            ProfileCoordinateSha256: coordSha,
            NeuralFoilMethodId: NeuralFoilPolarSource.Method.Id,
            NeuralFoilMethodVersion: NeuralFoilPolarSource.Method.Version,
            PanelMethodVersion: Section2dEvaluator.PanelMethodVersion,
            PanelCount: PanelMethod.DefaultPanelCount,
            EnvelopeGridAndRuleVersion: EnvelopeGridVersion);

        if (cache.TryGetValue(key, out var cached))
            return DefensiveCopy(cached);

        var geom = Section2dEvaluator.ExtractCatalogGeometry(entry);
        var preparedPanel = PanelMethod.Prepare(geom.CosinePanelSection, cancellation);

        var re2e5a2 = sectionEvaluator.Evaluate(geom.NeuralFoilSection, preparedPanel, 200_000.0, 2.0, cancellation);
        var re5e5a2 = sectionEvaluator.EvaluateNeuralFoilOnly(geom.NeuralFoilSection, 500_000.0, 2.0, cancellation);
        var re5e5a0 = sectionEvaluator.EvaluateNeuralFoilOnly(geom.NeuralFoilSection, 500_000.0, 0.0, cancellation);

        bool computable = re2e5a2.Computable && re5e5a2.Computable && re5e5a0.Computable;
        string? uncompReason = re2e5a2.UncomputableReason ?? re5e5a2.Reason ?? re5e5a0.Reason;

        var roles = InferEligibleRoles(entry, geom);
        var env = new CatalogSectionEnvelope(
            ProfileId: entry.Id,
            Designation: entry.Designation,
            Computable: computable,
            UncomputableReason: uncompReason,
            ThicknessRatio: geom.ThicknessRatio,
            XMaxThickness: geom.XMaxThickness,
            MaxCamber: geom.MaxCamber,
            Cm0AtRe5e5Alpha0Ncrit4: re5e5a0.CmNcrit4,
            ClAtRe2e5Alpha2Ncrit4: re2e5a2.ClAtAlphaNcrit4,
            CdNcrit2AtRe2e5Alpha2: re2e5a2.CdNcrit2,
            CdNcrit4AtRe2e5Alpha2: re2e5a2.CdNcrit4,
            NcritSpreadAtRe2e5Alpha2: re2e5a2.NcritSpreadPct / 100.0,
            MinAnalysisConfidenceAtRe2e5Alpha2: re2e5a2.MinAnalysisConfidence,
            ClAtRe5e5Alpha2Ncrit4: re5e5a2.ClNcrit4,
            CdNcrit2AtRe5e5Alpha2: re5e5a2.CdNcrit2,
            CdNcrit4AtRe5e5Alpha2: re5e5a2.CdNcrit4,
            MinAnalysisConfidenceAtRe5e5Alpha2: re5e5a2.MinConfidence,
            MaxSuctionNegCpAlpha0To6: re2e5a2.MaxSuctionNegCpAlpha0To6,
            EligibleRoles: roles);

        cancellation.ThrowIfCancellationRequested();
        cache.TryAdd(key, env);
        return DefensiveCopy(env);
    }

    private static CatalogSectionEnvelope DefensiveCopy(CatalogSectionEnvelope source) =>
        source with { EligibleRoles = source.EligibleRoles.ToArray() };

    private static string[] InferEligibleRoles(CatalogEntry entry, CatalogSectionGeometryMetrics geom)
    {
        var roles = new List<string>(3);
        if (geom.ThicknessRatio >= 0.100) roles.Add("root");
        if (geom.ThicknessRatio is >= 0.075 and <= 0.115) roles.Add("mid");
        if (geom.ThicknessRatio <= 0.105 && !entry.Id.StartsWith("cfdw-mast", StringComparison.Ordinal)) roles.Add("tip");
        if (roles.Count == 0) roles.Add("mid");
        return roles.ToArray();
    }
}
