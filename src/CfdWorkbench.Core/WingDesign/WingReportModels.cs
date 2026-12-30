using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.WingDesign;

public sealed record WingStrategyCandidateRecord(
    string CandidateSlug,
    string CandidateId,
    string ArchetypeTitle,
    string StrategistTier,
    string DesignSummary,
    IReadOnlyList<SpanStationSpec> Stations,
    PlanformOutline PlanformOutline,
    ArchFamily ArchFamily,
    double SpanMeters,
    double RootChordMeters,
    double TipChordMeters,
    double SweepQuarterChordDeg,
    double ArchAngleDeg,
    double WashoutDeg,
    double TeThicknessMm,
    string ManufacturingProvenance,
    ManufacturingFloorCheck ManufacturingCheck,
    IReadOnlyList<string> CitedRuleIds,
    IReadOnlyList<DesignPrinciple> RuleCitations,
    string SourceBlake3,
    string SurfaceHash,
    IReadOnlyList<string> FoilDslBase64Chunks,
    bool GeometryCertified);

public sealed record WingStrategyReport(
    int SchemaVersion,
    string ArtifactKind,
    string StrategyBlake3,
    string BriefBlake3,
    WingDesignBrief Brief,
    string StrategistTier,
    string StrategistMode,
    int Seed,
    string RulebookVersion,
    bool FallbackDisclosed,
    string? FallbackReason,
    IReadOnlyList<WingStrategyCandidateRecord> Candidates,
    double WallMs);

public sealed record Tier1StationScreenResult(
    string StationLabel,
    double Eta,
    string ProfileId,
    double LocalReynolds,
    double ClAt2Deg,
    double CdNcrit2,
    double CdNcrit4,
    double NcritSpreadPct,
    double MinAnalysisConfidence,
    double MaxSuctionNegCp,
    bool InsideAdmittedReBracket,
    IReadOnlyList<string> Warnings);

public sealed record Tier2ProxyMetrics(
    double RollDampingClp,
    double RollSideslipClBeta,
    double TipSubmergence25DegOverChord,
    double MaxSuctionNegCpAlpha0To6,
    double OuterPanelClAtVMax,
    double? FuselageTrimDragN,
    string FuselageTrimProvenance,
    string ScreeningTag = "Tier2ScreeningProxy");

public sealed record ExploitationGuardVerdict(
    bool Passed,
    double MinAnalysisConfidence,
    double NcritSpreadPct,
    double OuterPanelClAtVMax,
    double MaxSuctionNegCp,
    double MinSigmaAtVMax,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> Warnings);

/// <summary>
/// The cavitation screen of one brief speed, a flown state: the governing station at its local depth and trimmed effective
/// angle. <paramref name="Margin"/> is sigma less suction. It is null, with a <paramref name="Reason"/>, when the speed
/// has no screen.
/// </summary>
public sealed record WingSpeedCavitation(
    double SpeedKn,
    double AlphaEffDeg,
    string? Station,
    double? Sigma,
    double? Suction,
    double? Margin,
    string? Reason);

public sealed record WingGoalSeekCandidateResult(
    int? ParetoRank,
    bool Feasible,
    string? RefusalCode,
    string? RefusalReason,
    string CandidateSlug,
    string CandidateId,
    string ArchetypeTitle,
    IReadOnlyList<SpanStationSpec> Stations,
    PlanformOutline PlanformOutline,
    ArchFamily ArchFamily,
    double WeightedDragN,
    double WeightedDragNcrit2N,
    double WeightedDragNcrit4N,
    double EffectiveDragWithTrimN,
    double? CriticalCavitationSpeedKn,
    double? MaxDeflectionPercentSpan,
    IReadOnlyList<Tier1StationScreenResult> Tier1Screens,
    Tier2ProxyMetrics Proxies,
    ExploitationGuardVerdict GuardVerdict,
    IReadOnlyList<DesignPrinciple> RuleCitations,
    string SourceBlake3,
    string SurfaceHash,
    IReadOnlyList<string> FoilDslBase64Chunks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WingSpeedCavitation>? SpeedCavitation = null);

public sealed record WingGoalSeekReport(
    int SchemaVersion,
    string ArtifactKind,
    string VerificationStatus,
    string BriefBlake3,
    string StrategyBlake3,
    WingDesignBrief Brief,
    int Seed,
    int MaxEvalsPerArchetype,
    int WallBudgetSeconds,
    string TerminationReason,
    int EvaluationsRun,
    int FeasibleCount,
    string RulebookVersion,
    IReadOnlyList<WingGoalSeekCandidateResult> Candidates,
    double WallMs);

/// <summary>
/// Shared report transport helpers (<c>DM15</c>, <c>DATA-E</c> chunk reconstruction &amp; verification, <c>LEX-D</c> slug sanitization).
/// </summary>
public static class WingReportModels
{
    public const int CurrentSchemaVersion = 1;
    public const string BriefArtifactKind = "wing-brief";
    public const string StrategyArtifactKind = "wing-strategy";
    public const string GoalSeekArtifactKind = "wing-goal-seek";
    public const string Unverified3dRansStatus = "Tier2UnverifiedFor3dRans";
    public const int FoilDslChunkMaxChars = 1024;
    public const int MaxSlugLength = 48;

    public static readonly Regex SlugRegex = new(
        @"\A[a-z0-9](?:[a-z0-9-]{0,46}[a-z0-9])?\z",
        RegexOptions.CultureInvariant);

    public static bool IsValidSlug(string? slug) =>
        !string.IsNullOrWhiteSpace(slug) && SlugRegex.IsMatch(slug);

    public static string SanitizeSlug(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "wing-candidate";
        var sb = new StringBuilder(MaxSlugLength);
        bool prevDash = true;
        foreach (char c in raw.ToLowerInvariant())
        {
            if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (sb.Length >= MaxSlugLength) break;
                sb.Append(c);
                prevDash = false;
            }
            else if (!prevDash && sb.Length < MaxSlugLength - 1)
            {
                sb.Append('-');
                prevDash = true;
            }
        }
        string candidate = sb.ToString().Trim('-');
        if (candidate.Length == 0) return "wing-candidate";
        if (candidate.Length > MaxSlugLength) candidate = candidate[..MaxSlugLength].TrimEnd('-');
        return IsValidSlug(candidate) ? candidate : "wing-candidate";
    }

    public static IReadOnlyList<string> ChunkBytes(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return OptimizationRecords.ChunkBytes(bytes);
    }

    public static byte[] DecodeChunks(IReadOnlyList<string> chunks)
    {
        if (chunks is null || chunks.Count == 0)
            throw new ContractError("WING-ARTIFACT-INVALID", "Candidate FoilDslBase64Chunks cannot be empty.");
        try
        {
            return OptimizationRecords.DecodeChunks(chunks.ToArray());
        }
        catch (ContractError)
        {
            throw new ContractError("WING-ARTIFACT-INVALID", "Candidate FoilDslBase64Chunks could not be decoded.");
        }
        catch (FormatException)
        {
            throw new ContractError("WING-ARTIFACT-INVALID", "Candidate FoilDslBase64Chunks contained invalid Base64.");
        }
    }

    public static (byte[] Bytes, SourceParse Parsed) VerifyAndDecodeFoilDsl(
        IReadOnlyList<string> chunks,
        string expectedSourceBlake3,
        string expectedSurfaceHash)
    {
        byte[] bytes = DecodeChunks(chunks);
        string actualBlake3 = Identity.Blake3(bytes);
        if (!string.Equals(actualBlake3, expectedSourceBlake3, StringComparison.Ordinal))
            throw new ContractError("WING-ARTIFACT-TAMPERED", "Reconstructed FoilDSL SourceBlake3 does not match report digest.");

        var parsed = FoilSource.Parse(bytes);
        if (!parsed.IsParsed)
            throw new ContractError("WING-ARTIFACT-INVALID", "Reconstructed FoilDSL failed syntax/semantic parse.");

        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified)
            throw new ContractError("WING-ARTIFACT-INVALID", "Reconstructed FoilDSL failed Geometry.Assess certification.");

        if (!string.Equals(parsed.SurfaceHash, expectedSurfaceHash, StringComparison.Ordinal))
            throw new ContractError("WING-ARTIFACT-TAMPERED", "Reconstructed FoilDSL SurfaceHash does not match report digest.");

        return (bytes, parsed);
    }
}
