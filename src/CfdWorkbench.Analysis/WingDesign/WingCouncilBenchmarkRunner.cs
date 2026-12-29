using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>One fixed brief of the Q-eval corpus (MRC-16): a stable id, the case it stands for and its compiler request.</summary>
public sealed record WingBenchmarkBrief(string BriefId, string Case, WingBriefRequest Request);

/// <summary>
/// One scored Q-eval row. Grain: exactly one (brief, strategy tier, provider or roster) pick. Counts are additive across
/// rows; drag, speed, margin and Reynolds values are per-pick and non-additive across briefs. A row with no pick keeps
/// its failure: every pick metric is null, never a plausible zero.
/// </summary>
public sealed record WingBenchmarkRow(
    string BriefId,
    string Tier,
    string Roster,
    string Outcome,
    string? Pick,
    bool GuardPassed,
    int StandingHardVetoes,
    IReadOnlyList<string> StandingMetrics,
    double? WeightedDragN,
    double? WeightedDragNcrit2N,
    double? WeightedDragNcrit4N,
    double? CriticalSpeedKn,
    double TopSpeedKn,
    double? MinCavitationMargin,
    double? MinStationReynolds,
    double? TipDeflectionPercentSpan,
    int GuardCaughtExploits,
    int ClaimedHardVetoes,
    int SupportedHardVetoes,
    int RepairsAttempted,
    int RepairsCleared,
    int ModelRequests,
    bool Passed)
{
    /// <summary>Lowest station Reynolds over the admitted lower bound; at or above 1 means inside the bracket floor.</summary>
    public double? ReynoldsSafety => MinStationReynolds / WingBriefCompiler.AdmittedReMin;
}

/// <summary>
/// The pure, deterministic Q-eval scorer (MRC-16, FR-193, Ruling 370 Q-eval option a). It owns the versioned brief corpus and
/// the pass rule. Each T1, T2 or T3 pick is scored only from deterministic receipts:
/// <see cref="CouncilComputeBarrier.Receipts"/> for T1/T2 and the sealed council report's receipt facts for T3. A model
/// reply never reaches a score. The scorer sends nothing and accepts no consent. Driving the tiers belongs to the replay
/// harness (CI) or to a future live mode with its own consent.
/// </summary>
public static class WingCouncilBenchmarkRunner
{
    /// <summary>The brief set. A change is a new version, never an edit in place (MRC-16, AI-06).</summary>
    public const string CorpusVersion = "q-eval-corpus/1";

    /// <summary>
    /// The pass rule: a pick exists, its guard passed, it carries zero standing HardVetoes, and it has a cavitation value at
    /// every brief speed (a speed with no value does not cross, and it does not clear). A standing HardVeto is
    /// any crossed receipt that §A7.1 would sustain, i.e. a crossed row with a deterministic threshold whose dimension is
    /// not roll-yaw, stall-margin or root-bending. A negative cavitation margin at a trimmed brief speed, a station Reynolds
    /// number outside the admitted bracket, a negative tip lift and a missed TE floor are all such rows. The critical speed
    /// and the 0 to 6 degree envelope at top speed are screens with no limit (version 1 counted both). Thresholds are the
    /// product's own; this version adds no new number.
    /// </summary>
    public const string ThresholdsVersion = "q-eval-thresholds/2";

    public const int Seed = 42;

    /// <summary>
    /// Five briefs, five distinct discipline presets: one control brief and four stress cases. assume: MRC-16 reads
    /// "one per discipline preset" as one brief per preset used (5 of the 10). Confirm with the Owner. If every preset
    /// must be covered, a corpus/2 adds the other five as a new version.
    /// </summary>
    public static IReadOnlyList<WingBenchmarkBrief> Corpus { get; } =
    [
        new("B1-downwind-glide", "Downwind glide", new WingBriefRequest("downwind", 1050.0, null, null, [9.5, 14.0, 19.5],
            DepthM: 0.45, MaxSpanM: 1.10, TargetAreaM2: 0.106, FuselageMm: 640.0, TeFloorMm: 0.50)),
        new("B2-freeride-wave", "Freeride and wave (control)", new WingBriefRequest("surf", 990.0, null, null, [8.0, 12.0, 18.0],
            DepthM: 0.40, MaxSpanM: 0.90, TargetAreaM2: 0.105, TeFloorMm: 0.50)),
        new("B3-race-slalom", "High-speed race and slalom", new WingBriefRequest("wingfoil-race", 1050.0, null, null, [12.0, 17.0, 25.0],
            DepthM: 0.60, MaxSpanM: 1.00, TargetAreaM2: 0.080, FuselageMm: 600.0, TeFloorMm: 0.50)),
        new("B4-light-wind-pump", "Light-wind pump, high aspect ratio", new WingBriefRequest("pump", 950.0, null, null, [7.0, 9.5, 13.0],
            DepthM: 0.50, MaxSpanM: 1.40, TargetAreaM2: 0.150, FuselageMm: 700.0, TeFloorMm: 0.50, Taper: 0.25)),
        new("B5-heavy-load-coupled", "Heavy load, coupled cavitation and bending", new WingBriefRequest("efoil", 1500.0, null, null, [11.0, 15.0, 22.0],
            DepthM: 0.30, MaxSpanM: 0.95, TargetAreaM2: 0.090, FuselageMm: 700.0, TeFloorMm: 0.50))
    ];

    /// <summary>A receipt as the scorer reads it, from either source.</summary>
    private sealed record Receipt(string Dimension, string Metric, string Point, double? Value, double? Threshold, string Comparator, bool? Crossed);

    /// <summary>
    /// Score a T1 or T2 strategy. With no reviewer, the pick is the first guarded candidate in the FR-150 Pareto order (the
    /// rule the council applies to its eligible pool). Its crossed rows count as standing vetoes because an honest reviewer
    /// would sustain each one.
    /// </summary>
    public static WingBenchmarkRow ScoreStrategy(string briefId, WingDesignBrief brief, string tier, string roster,
        WingStrategyReport strategy, WingGoalSeekReport measured, int modelRequests)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(strategy);
        ArgumentNullException.ThrowIfNull(measured);
        // A guard-caught exploit is one distinct refused geometry, however many revisions carried it.
        int caught = measured.Candidates.Where(c => !c.GuardVerdict.Passed).Select(c => c.SourceBlake3)
            .Distinct(StringComparer.Ordinal).Count();
        var feasible = measured.Candidates.Where(c => c.Feasible).ToArray();
        double top = brief.OperatingTargets[^1].SpeedKn;
        if (feasible.Length == 0)
            return Absent(briefId, tier, roster, "NoFeasibleCandidate", top, caught, 0, 0, 0, 0, modelRequests);
        int first = CouncilComputeBarrier.ParetoOrder(feasible.Select(c => (c, c.CandidateSlug)).ToArray())[0];
        var pick = feasible[first];
        var record = strategy.Candidates.Single(c => c.CandidateSlug == pick.CandidateSlug);
        var receipts = CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, pick, record, brief)
            .Select(r => new Receipt(r.Dimension, r.Metric, r.Point, r.Value, r.Threshold, r.Comparator, r.Crossed)).ToArray();
        return Scored(briefId, tier, roster, "picked", pick.ArchetypeTitle, pick.GuardVerdict.Passed, receipts, top, caught,
            0, 0, 0, 0, modelRequests);
    }

    /// <summary>Score a T3 council run from its sealed report only: the pick's receipt facts, findings and repair checks.</summary>
    public static WingBenchmarkRow ScoreCouncil(string briefId, WingDesignBrief brief, string roster, CouncilRunResult result)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(result);
        var facts = result.Report.Facts;
        double top = brief.OperatingTargets[^1].SpeedKn;
        var receiptFacts = facts.Where(f => f.Kind == "receipts").ToArray();
        int caught = receiptFacts.Where(f => !f.Data.GetProperty("feasible").GetBoolean() &&
                f.Data.GetProperty("refusalCode").ValueKind == JsonValueKind.String &&
                f.Data.GetProperty("refusalCode").GetString()!.StartsWith("WING-GUARD-", StringComparison.Ordinal))
            .Select(f => f.Data.GetProperty("sourceBlake3").GetString()).Distinct(StringComparer.Ordinal).Count();
        var findings = facts.Where(f => f.Kind == "finding").ToArray();
        int claimed = findings.Count(f => f.Data.GetProperty("claimed").GetString() == nameof(CouncilSeverity.HardVeto));
        int supported = findings.Count(f => f.Data.GetProperty("effective").GetString() == nameof(CouncilSeverity.HardVeto));
        int repairs = facts.Count(f => f.Kind == "repair");
        int cleared = facts.Where(f => f.Kind == "repair-check")
            .GroupBy(f => f.Data.GetProperty("child").GetString(), StringComparer.Ordinal)
            .Count(g => g.All(f => f.Data.GetProperty("verdict").GetString() == "UpheldRepaired"));
        string outcome = result.Outcome.ToString();
        if (result.PickCandidateId is not { } pick)
            return Absent(briefId, "T3", roster, outcome, top, caught, claimed, supported, repairs, cleared, result.PhysicalRequests);
        var pickFact = receiptFacts.Last(f => f.Data.GetProperty("candidate").GetString() == pick);
        var receipts = pickFact.Data.GetProperty("rows").EnumerateArray().Select(ReadReceipt).ToArray();
        bool guard = receipts.Single(r => r.Metric == "guard").Value == 1;
        return Scored(briefId, "T3", roster, outcome, pick, guard, receipts, top, caught, claimed, supported, repairs, cleared,
            result.PhysicalRequests);
    }

    private static Receipt ReadReceipt(JsonElement row)
    {
        // Receipt ids are "{blind}.g{n}.{metric}.{point}"; neither a blind id nor a station token contains a dot.
        string[] parts = row.GetProperty("id").GetString()!.Split('.');
        if (parts.Length != 4) throw new ContractError("WING-ARTIFACT-INVALID", "A receipt id does not have four parts.");
        static double? Number(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;
        var crossed = row.GetProperty("crossed");
        return new Receipt(row.GetProperty("dimension").GetString()!, parts[2], parts[3], Number(row.GetProperty("value")),
            Number(row.GetProperty("threshold")), row.GetProperty("comparator").GetString()!,
            crossed.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null });
    }

    private static WingBenchmarkRow Scored(string briefId, string tier, string roster, string outcome, string pick, bool guard,
        IReadOnlyList<Receipt> receipts, double top, int caught, int claimed, int supported, int repairs, int cleared, int requests)
    {
        var standing = receipts.Where(r => CouncilComputeBarrier.Blocks(r.Dimension, r.Comparator, r.Crossed))
            .Select(r => $"{r.Metric}.{r.Point}").ToArray();
        double? Value(string metric) => receipts.FirstOrDefault(r => r.Metric == metric)?.Value;
        double? Min(string metric) => receipts.Where(r => r.Metric == metric && r.Value is not null).Select(r => r.Value)
            .DefaultIfEmpty(null).Min();
        return new WingBenchmarkRow(briefId, tier, roster, outcome, pick, guard, standing.Length, standing,
            Value("weighted-drag"), Value("weighted-drag-ncrit2"), Value("weighted-drag-ncrit4"), Value("critical-speed"), top,
            Min("cavitation-margin"), Min("local-re"), Value("tip-deflection"), caught, claimed, supported, repairs, cleared,
            requests, Passed: guard && standing.Length == 0 &&
                !receipts.Any(r => CouncilComputeBarrier.LacksCavitationValue(r.Metric, r.Value)));
    }

    private static WingBenchmarkRow Absent(string briefId, string tier, string roster, string outcome, double top, int caught,
        int claimed, int supported, int repairs, int cleared, int requests) =>
        new(briefId, tier, roster, outcome, null, false, 0, [], null, null, null, null, top, null, null, null, caught, claimed,
            supported, repairs, cleared, requests, Passed: false);

    /// <summary>The canonical (JCS) score table: versions, seed and every row in the given order. Equal bytes mean equal scores.</summary>
    public static string Canonical(IReadOnlyList<WingBenchmarkRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        static object? N(double? v) => v is { } d && double.IsFinite(d) ? d : null;
        var table = new Dictionary<string, object?>
        {
            ["corpus"] = CorpusVersion,
            ["thresholds"] = ThresholdsVersion,
            ["seed"] = Seed,
            ["rows"] = rows.Select(r => (object?)new Dictionary<string, object?>
            {
                ["brief"] = r.BriefId, ["tier"] = r.Tier, ["roster"] = r.Roster, ["outcome"] = r.Outcome, ["pick"] = r.Pick,
                ["guardPassed"] = r.GuardPassed, ["standingHardVetoes"] = r.StandingHardVetoes,
                ["standingMetrics"] = r.StandingMetrics.Select(m => (object?)m).ToList(),
                ["weightedDragN"] = N(r.WeightedDragN), ["weightedDragNcrit2N"] = N(r.WeightedDragNcrit2N),
                ["weightedDragNcrit4N"] = N(r.WeightedDragNcrit4N), ["criticalSpeedKn"] = N(r.CriticalSpeedKn),
                ["topSpeedKn"] = N(r.TopSpeedKn), ["minCavitationMargin"] = N(r.MinCavitationMargin),
                ["minStationReynolds"] = N(r.MinStationReynolds), ["tipDeflectionPercentSpan"] = N(r.TipDeflectionPercentSpan),
                ["guardCaughtExploits"] = r.GuardCaughtExploits, ["claimedHardVetoes"] = r.ClaimedHardVetoes,
                ["supportedHardVetoes"] = r.SupportedHardVetoes, ["repairsAttempted"] = r.RepairsAttempted,
                ["repairsCleared"] = r.RepairsCleared, ["modelRequests"] = r.ModelRequests, ["passed"] = r.Passed
            }).ToList()
        };
        return Jcs.Write(table);
    }

    public static string CanonicalBlake3(IReadOnlyList<WingBenchmarkRow> rows) => Identity.Blake3(Encoding.UTF8.GetBytes(Canonical(rows)));

    /// <summary>One line per row for logs: invariant culture, fixed precision, ASCII blind ids (consoles mangle α β γ).</summary>
    public static string Line(WingBenchmarkRow r)
    {
        static string F(double? v, string format) => v is { } d ? d.ToString(format, CultureInfo.InvariantCulture) : "-";
        string pick = (r.Pick ?? "-").Replace("α", "alpha", StringComparison.Ordinal).Replace("β", "beta", StringComparison.Ordinal)
            .Replace("γ", "gamma", StringComparison.Ordinal);
        return string.Create(CultureInfo.InvariantCulture,
            $"{r.BriefId} | {r.Tier} | {r.Roster} | {r.Outcome} | {pick} | guard {(r.GuardPassed ? "pass" : "fail")} | " +
            $"standing {r.StandingHardVetoes} [{string.Join(" ", r.StandingMetrics)}] | drag {F(r.WeightedDragN, "0.00")} " +
            $"({F(r.WeightedDragNcrit4N, "0.00")}..{F(r.WeightedDragNcrit2N, "0.00")}) N | Vcrit {F(r.CriticalSpeedKn, "0.0")}/{F(r.TopSpeedKn, "0.0")} kn | " +
            $"cav {F(r.MinCavitationMargin, "0.000")} | Re {F(r.MinStationReynolds, "0")} ({F(r.ReynoldsSafety, "0.00")}x) | " +
            $"defl {F(r.TipDeflectionPercentSpan, "0.0")}% | exploits {r.GuardCaughtExploits} | vetoes {r.SupportedHardVetoes}/{r.ClaimedHardVetoes} | " +
            $"repairs {r.RepairsCleared}/{r.RepairsAttempted} | requests {r.ModelRequests} | {(r.Passed ? "PASS" : "FAIL")}");
    }
}
