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
    bool GeometryCertified)
{
    /// <summary>The stated sizes that this outline cannot hold. Null when it holds all. Not written: a strategy file has no stated ranges.</summary>
    [JsonIgnore] public IReadOnlyList<WingGaveWay>? GaveWay { get; init; }
    /// <summary>The words ask for a rounded tip, and the edges of this outline leave no room for one.</summary>
    [JsonIgnore] public bool TipStaysSharp { get; init; }
}

/// <summary>A stated size that this outline cannot hold beside the others, and the value that the built wing has.</summary>
public sealed record WingGaveWay(WingLimitKind Kind, WingLimitRelation Relation, double Stated, double Actual, bool Wish = false)
{
    /// <summary><see cref="Actual"/> is the straight edge that the rounded corners leave of the tip, not the tip chord before rounding.</summary>
    public bool StraightEdge { get; init; }
}

/// <summary>
/// The strips at both tips that are swept past the limit of the lift method. They are not judged, their lift and drag stand in the totals, and
/// the wing takes no part in an order (Rulings 435 and 438). The shares are those of the half span, of the area, and the largest of the profile drag.
/// </summary>
public sealed record WingTipStrips(int Count, double SpanShare, double AreaShare, double ProfileDragShare)
{
    /// <summary>
    /// What a tip may be: the strips that are not judged, for any reason and together, hold at most this share of the area and of the lift.
    /// Above it the wing is outside of the lift method. The judgement of the hydrodynamics lens: with half of the tip's lift lost, the wing loses under 1.5 %.
    /// </summary>
    public const double MostShare = 0.03;
}

/// <summary>
/// The lowest speed at which a wing carries its load inside every limit of the lift method (Ruling 438 D1), with that load.
/// <paramref name="TightAreaCm2"/>: the lowest stated speed leaves less than the allowance on the load, and about this area would leave it. Else null.
/// </summary>
public sealed record WingLoadSpeed(double SpeedKn, double LoadN, double? StatedKn, double? TightAreaCm2);

/// <summary>What a speed of a wing is when it is not simply measured with its drag.</summary>
public enum WingSpeedState { NotMet, LowestSteady, NoDrag, NoDragBeyondMethod, Added, NoDragBelowData }

/// <summary><see cref="WingSpeedState.NotMet"/> holds the lift coefficient that the speed needs and the most that the wing gives.
/// <paramref name="BeyondMethod"/>: the pressure screen is not passed there, and the wing is at or beyond the limits of the lift method, so the screen informs.</summary>
public sealed record WingSpeedNote(double SpeedKn, WingSpeedState State, double? NeededCl = null, double? GivenCl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool BeyondMethod = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WingSlowTip? SlowTip = null);

/// <summary>The outer part of a wing whose strips are below the Reynolds numbers of the section data at a speed: its share of the half span and of the area.</summary>
public sealed record WingSlowTip(double SpanShare, double AreaShare)
{
    /// <summary>The larger share, of the area or the lift, of these strips and every other that is not judged. Null in a report of an earlier build.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? UnjudgedShare { get; init; }
    /// <summary>The share of the lift that the slow strips alone carry. Null in a report of an earlier build.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? LiftShare { get; init; }
    /// <summary>The reason that takes the lift away, in words: the slow strips alone by their area, by their lift, or only together with the others.</summary>
    [JsonIgnore] public string WhyNotAssessed => AreaShare > WingTipStrips.MostShare ? "more than 3 % of the area is below Reynolds 50,000 there"
        : LiftShare > WingTipStrips.MostShare ? "the part below Reynolds 50,000 there carries more than 3 % of the lift"
        : "the strips that are not judged there, below Reynolds 50,000 or for another reason, hold together more than 3 % of the area or of the lift";
    [JsonIgnore] public bool LiftStands => (UnjudgedShare ?? AreaShare) <= WingTipStrips.MostShare;
}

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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WingSpeedCavitation>? SpeedCavitation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WingSpeedNote>? SpeedNotes = null)
{
    // SpeedNotes: the stated speeds that are not met, the lowest steady speed that stands for them, and the measured speeds without a
    // drag. Written only when there is one, and the report then has UnmetSpeedSchemaVersion. Every other report stays as it was.

    /// <summary>The lowest speed at which the wing trims, to 0.1 kn. Null when it was not asked for. Not written.</summary>
    [JsonIgnore] public double? LowestSteadySpeedKn { get; init; } = SpeedNotes?.FirstOrDefault(n => n.State == WingSpeedState.LowestSteady)?.SpeedKn;

    /// <summary>The one lowest speed that every surface shows. Null when it was not asked for or the method gives none. Not written.</summary>
    [JsonIgnore] public WingLoadSpeed? LowestSpeed { get; init; }

    /// <summary>Null where every strip is judged. A report with one has TipStripsSchemaVersion, so that no earlier build shows its drag without the word.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public WingTipStrips? TipStrips { get; init; }

    /// <summary>The lowest speed that the person states, where this wing has no drag there because its tip is below the section data. It then has no place in the order.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? NoDragAtLowestStatedKn { get; init; }

    /// <summary>False for a wing that no order holds: it is never the one that is chosen for the person.</summary>
    [JsonIgnore] public bool TakesPartInTheOrder => TipStrips is null && NoDragAtLowestStatedKn is null;

    /// <summary>An earlier build ranked it beside a wing that is not offered any more, so its place says nothing. Not written.</summary>
    [JsonIgnore] public bool RankedByEarlierRule { get; init; }

    /// <summary>The stated sizes that its outline cannot hold, as in its recipe. Not written.</summary>
    [JsonIgnore] public IReadOnlyList<WingGaveWay>? GaveWay { get; init; }
    [JsonIgnore] public bool TipStaysSharp { get; init; }

    /// <summary>The stated sizes that it holds. Set for a wing that a model made, for which nobody knows what another size would hold. Not written.</summary>
    [JsonIgnore] public IReadOnlyList<WingGaveWay>? Holds { get; init; }

    /// <summary>It is the draft of a model in a council, measured by Workbench and ranked by nobody. Not written.</summary>
    [JsonIgnore] public bool CouncilDraft { get; init; }

    /// <summary>The smallest margin of the pressure screen of such a draft, and its speed in knots. Not written.</summary>
    [JsonIgnore] public (double Margin, double SpeedKn)? DraftMargin { get; init; }

    /// <summary>0: it holds every stated size. 1: it misses a wish, such as "about 115 mm". 2: it is outside a constraint, and it is never chosen for the person.</summary>
    [JsonIgnore] public int Misses => GaveWay?.Any(g => g.Relation != WingLimitRelation.About && !g.Wish) == true ? 2 : GaveWay is { Count: > 0 } || TipStaysSharp ? 1 : 0;

    /// <summary>The pressure screen at the added lowest speed when it is not passed and the wing is at or beyond the lift method there (Ruling 428).</summary>
    [JsonIgnore] public WingSpeedCavitation? LowestSteadyScreen => SpeedNotes?.FirstOrDefault(n => n.BeyondMethod) is { } added ? (SpeedCavitation ?? []).FirstOrDefault(c => c.SpeedKn == added.SpeedKn) : null;

    /// <summary>The speeds over which the mean drag is taken, or null when it is over every measured speed.</summary>
    [JsonIgnore] public IReadOnlyList<double>? DragSpeedsKn => NoDragSpeedsKn.Count == 0 ? null
        : [.. (SpeedCavitation ?? []).Select(c => c.SpeedKn).Where(v => !NoDragSpeedsKn.Contains(v))];

    /// <summary>The smallest margin of the pressure screen, with its own speed and angle. The critical speed is taken at the angle of one speed and says nothing of another.</summary>
    [JsonIgnore] public WingSpeedCavitation? SmallestMargin => (SpeedCavitation ?? []).Where(c => c.Margin is not null).MinBy(c => c.Margin);

    /// <summary>The measured speeds without a drag: above the section data, or with a part of the wing outside the lift method.</summary>
    [JsonIgnore] public IReadOnlyList<double> NoDragSpeedsKn => [.. (SpeedNotes ?? []).Where(n => n.State is WingSpeedState.NoDrag or WingSpeedState.NoDragBeyondMethod or WingSpeedState.NoDragBelowData).Select(n => n.SpeedKn).Order()];
}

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
    /// <summary>What a person reads for an arch. The stored name of the drooped tips is Gull, and no text says so (Ruling 434 D2).</summary>
    public static string ArchName(ArchFamily arch) => arch switch { ArchFamily.Gull => "drooped tips", ArchFamily.CrestedGull => "gull", _ => arch.ToString() };

    public const int CurrentSchemaVersion = 1;
    /// <summary>
    /// A goal-seek report with a wing that does not fly at a stated speed, or that has no drag at a measured one. An earlier build skips a
    /// member that it does not know, and it would show such a wing, and a mean over some speeds, without that word. It refuses this version instead. Every other report keeps version 1.
    /// </summary>
    public const int UnmetSpeedSchemaVersion = 2;
    /// <summary>A goal-seek report with a wing whose tip strips are not judged. An earlier build refuses it.</summary>
    public const int TipStripsSchemaVersion = 3;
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
