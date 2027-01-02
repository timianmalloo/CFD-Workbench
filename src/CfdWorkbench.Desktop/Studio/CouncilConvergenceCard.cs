using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Common;
using static CfdWorkbench.Desktop.Studio.StudioWorkspaceView;

namespace CfdWorkbench.Desktop.Studio;

internal sealed record CouncilCandidateView(
    CouncilCandidateLedgerRow Row,
    string CandidateKey,
    string Slug,
    string Title,
    string Attribution,
    string ReviewedBy,
    double? DragN,
    double? DragNcrit2N,
    double? DragNcrit4N,
    double? EffectiveDragN,
    double? VcritKn,
    double? Confidence,
    double? TipLiftTopSpeed,
    bool IsPick,
    bool IsRunnerUp,
    bool IsRuledOut,
    bool IsOffered,
    string? BlockingReason,
    string? CitedRow,
    double Gap = double.PositiveInfinity);

internal sealed record CouncilProvenanceRow(
    string StageLabel,
    string Actor,
    string Target,
    string Detail,
    string? CitedRow,
    string? Verdict,
    bool IsUncited,
    bool IsBlocking);

internal sealed record CouncilReportProjection(
    string Outcome,
    int StageReached,
    bool DegradedQuorum,
    bool LeanSkippedStage2,
    bool CoiDismissalRefused,
    string? StandInFrom,
    string? StandInTo,
    string? FallbackProvider,
    string? FallbackModel,
    string? OfflineBaselineSummary,
    CouncilCandidateView? Pick,
    CouncilCandidateView? RunnerUp,
    IReadOnlyList<CouncilCandidateView> RuledOut,
    IReadOnlyList<CouncilCandidateView> AllCandidates,
    IReadOnlyList<CouncilProvenanceRow> Provenance,
    string? DegradedBadge = null)
{
    private static readonly Regex Lab01Banned = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal static string SanitizeCouncilText(string? raw, string fallback = "")
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        string cleaned = StudioWorkspaceView.WingUserText(raw, fallback);
        if (Lab01Banned.IsMatch(cleaned))
            cleaned = Lab01Banned.Replace(cleaned, "screened");
        return cleaned;
    }

    internal static string KeyOf(CouncilCandidateLedgerRow c) =>
        string.Create(CultureInfo.InvariantCulture, $"g{c.Generation}:{c.CandidateId}");

    internal static CouncilReportProjection Build(WingCouncilReport report)
    {
        var seatMap = report.Seats.ToDictionary(s => s.SeatId, FormatSeatLabel, StringComparer.Ordinal);
        string outcome = "converged";
        int stageReached = 4;
        bool sawStage = false;
        bool degraded = false;
        bool leanSkipped = false;
        bool coiRefused = false;
        string? standInFrom = null;
        string? standInTo = null;
        string? fallbackProvider = null;
        string? fallbackModel = null;
        string? offlineBaseline = null;
        string? degradedBadge = null;
        string? pickRef = null;
        string? runnerUpRef = null;

        var metricsByKey = new Dictionary<string, CandidateMetricBag>(StringComparer.Ordinal);
        var ruledOutByKey = new Dictionary<string, (string Reason, string? CitedRow)>(StringComparer.Ordinal);
        var offeredKeys = new HashSet<string>(StringComparer.Ordinal);
        var lostSeats = new HashSet<string>(StringComparer.Ordinal);
        var reviewersByKey = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var provenance = new List<CouncilProvenanceRow>();

        foreach (var fact in report.Facts)
        {
            string kind = fact.Kind.ToLowerInvariant();
            string stage = (fact.Stage ?? "").ToLowerInvariant();
            int stNum = StageNumber(stage);
            if (stNum > 0)
            {
                stageReached = sawStage ? Math.Max(stageReached, stNum) : stNum;
                sawStage = true;
            }

            if (fact.Data.ValueKind != JsonValueKind.Object)
                continue;

            var d = fact.Data;
            if (kind is "terminal" or "run-terminal" or "outcome")
            {
                string? rawOutcome = GetString(d, "outcome");
                string? stopCode = GetString(d, "stopCode") ?? GetString(d, "code");
                outcome = NormalizeOutcome(rawOutcome, stopCode);

                if (GetInt(d, "stageReached") is { } sr)
                    stageReached = Math.Clamp(sr, 1, 4);
                else if (GetInt(d, "finalStage") is { } fs)
                    stageReached = Math.Clamp(fs, 1, 4);
                else if (StageNumber(GetString(d, "stage") ?? GetString(d, "finalStage") ?? stage) is > 0 and var parsedStage)
                    stageReached = parsedStage;

                if (GetBool(d, "degradedQuorum") == true || GetBool(d, "degraded") == true) degraded = true;
                if (GetBool(d, "leanSkippedStage2") == true || GetBool(d, "lean") == true) leanSkipped = true;
                if (GetBool(d, "coiDismissalRefused") == true) coiRefused = true;
                if (GetString(d, "badge") is { Length: > 0 } rawBadge && rawBadge.Contains("unavailable", StringComparison.OrdinalIgnoreCase))
                    degradedBadge = SanitizeCouncilText(rawBadge);
                pickRef = GetString(d, "pick") ?? GetString(d, "pickCandidateId") ?? GetString(d, "councilPickId") ?? pickRef;
                runnerUpRef = GetString(d, "runnerUp") ?? GetString(d, "runnerUpCandidateId") ?? runnerUpRef;
                offlineBaseline = GetString(d, "offlineBaselineSummary") ?? GetString(d, "baseline") ?? offlineBaseline;
                standInFrom = GetString(d, "standInFrom") ?? standInFrom;
                standInTo = GetString(d, "standInTo") ?? standInTo;
                fallbackProvider = GetString(d, "fallbackProvider") ?? GetString(d, "provider") ?? fallbackProvider;
                fallbackModel = GetString(d, "fallbackModel") ?? GetString(d, "model") ?? fallbackModel;
            }
            else if (kind.Contains("unavailable", StringComparison.Ordinal) || kind == "seat-degraded")
            {
                degraded = true;
                if (GetString(d, "seat") is { Length: > 0 } lost) lostSeats.Add(lost);
            }
            else if (kind.Contains("lean", StringComparison.Ordinal) || kind == "stage2-skipped")
            {
                leanSkipped = true;
            }
            else if (kind is "coordinator-succession" or "coordinator-moved" || kind.Contains("standin", StringComparison.Ordinal))
            {
                degraded = true;
                standInFrom = ResolveSeat(GetString(d, "from") ?? GetString(d, "fromSeat") ?? GetString(d, "failedProvider"), seatMap);
                standInTo = ResolveSeat(GetString(d, "to") ?? GetString(d, "toSeat") ?? GetString(d, "standInProvider"), seatMap);
            }
            else if (kind is "candidate" or "receipts" or "compute-observation" or "candidate-metrics" or "screen" or "metrics")
            {
                string? cid = GetString(d, "candidate") ?? GetString(d, "candidateId");
                if (!string.IsNullOrWhiteSpace(cid))
                {
                    if (!metricsByKey.TryGetValue(cid, out var bag))
                        metricsByKey[cid] = bag = new CandidateMetricBag();
                    bag.Title = GetString(d, "title") ?? GetString(d, "archetypeTitle") ?? bag.Title;
                    bag.DragN = GetDouble(d, "weightedDragN") ?? GetDouble(d, "dragN") ?? bag.DragN;
                    bag.DragNcrit2N = GetDouble(d, "weightedDragNcrit2N") ?? GetDouble(d, "ncrit2N") ?? bag.DragNcrit2N;
                    bag.DragNcrit4N = GetDouble(d, "weightedDragNcrit4N") ?? GetDouble(d, "ncrit4N") ?? bag.DragNcrit4N;
                    bag.EffectiveDragN = GetDouble(d, "effectiveDragWithTrimN") ?? GetDouble(d, "effectiveDragN") ?? bag.EffectiveDragN;
                    bag.VcritKn = GetDouble(d, "criticalCavitationSpeedKn") ?? GetDouble(d, "vcritKn") ?? bag.VcritKn;
                    bag.Confidence = GetDouble(d, "minAnalysisConfidence") ?? GetDouble(d, "confidence") ?? bag.Confidence;
                    bag.TipLiftTopSpeed = GetDouble(d, "tipLiftTopSpeed") ?? bag.TipLiftTopSpeed;
                    if (GetString(d, "refusalReason") is { Length: > 0 } refusal)
                        bag.Reason = SanitizeCouncilText(refusal);

                    // The council's receipts fact: [{ id, dimension, metric, value, unit, threshold, comparator, crossed }]
                    if (d.TryGetProperty("rows", out var rowsEl) && rowsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var row in rowsEl.EnumerateArray())
                        {
                            if (row.ValueKind != JsonValueKind.Object) continue;
                            if (GetDouble(row, "value") is not { } v || GetString(row, "metric") is not { } metric) continue;

                            if (GetBool(row, "crossed") == true && GetDouble(row, "threshold") is { } limit)
                            {
                                string unit = GetString(row, "unit") is { Length: > 0 } u and not "1" ? " " + u : "";
                                string comparison = GetString(row, "comparator") switch
                                {
                                    "<" => "below", ">" => "above", _ => "against"
                                };
                                bag.Gaps.Add(SanitizeCouncilText($"{metric.Replace('-', ' ')} {Measured(v, limit)}{unit} {comparison} the limit of {Limit(limit)}{unit}"));
                                bag.Distance += Math.Abs(v - limit) / (limit == 0 ? 1 : Math.Abs(limit));
                            }

                            // By the exact metric, and by the point where a metric repeats: the stations have an analysis confidence each.
                            switch (metric)
                            {
                                case "weighted-drag": bag.DragN = v; break;
                                case "weighted-drag-ncrit2": bag.DragNcrit2N = v; break;
                                case "weighted-drag-ncrit4": bag.DragNcrit4N = v; break;
                                case "effective-drag": bag.EffectiveDragN = v; break;
                                case "critical-speed" when Point(row) == "multipoint": bag.VcritKn = v; break;
                                case "analysis-confidence" when Point(row) == "multipoint": bag.Confidence = v; break;
                                case "outer-panel-cl": bag.TipLiftTopSpeed = v; break;
                            }
                        }
                    }
                }
            }
            else if (kind == "disposition")
            {
                string? cid = GetString(d, "candidate") ?? GetString(d, "candidateId");
                string? disp = GetString(d, "disposition")?.ToLowerInvariant();
                if (!string.IsNullOrWhiteSpace(cid) && !string.IsNullOrWhiteSpace(disp))
                {
                    if (disp is "pick" or "runner-up" or "eligible") offeredKeys.Add(cid);
                    if (disp == "pick") pickRef = cid;
                    else if (disp == "runner-up") runnerUpRef = cid;
                    else if (disp == "ruled-out")
                    {
                        string reason = SanitizeCouncilText(GetString(d, "reason"), "Independent review could not establish feasibility.");
                        string? cited = GetString(d, "citation") ?? GetString(d, "citedRow");
                        ruledOutByKey[cid] = (reason, cited);
                    }
                }
            }
            else if (kind.Contains("hypothesis", StringComparison.Ordinal) || (stage == "open" && kind.Contains("envelope", StringComparison.Ordinal)))
            {
                string actor = ResolveSeat(GetString(d, "seat") ?? GetString(d, "seatId") ?? GetString(d, "provider"), seatMap);
                string target = GetString(d, "candidate") ?? GetString(d, "candidateId") ?? "";
                string thesis = SanitizeCouncilText(GetString(d, "thesis") ?? GetString(d, "summary"), "Round-1 hypothesis recorded.");
                string? edge = GetString(d, "failureEdge");
                string detail = string.IsNullOrWhiteSpace(edge) ? thesis : $"{thesis} \u00B7 Edge: {SanitizeCouncilText(edge)}";
                provenance.Add(new("Stage 1 \u00B7 Proposing designs", actor, target, detail, null, null, false, false));
            }
            else if (kind.Contains("synthesis", StringComparison.Ordinal) || kind.Contains("collaborate", StringComparison.Ordinal))
            {
                string actor = ResolveSeat(GetString(d, "seat") ?? GetString(d, "seatId") ?? GetString(d, "provider"), seatMap);
                string target = GetString(d, "candidate") ?? GetString(d, "candidateId") ?? "";
                string detail = SanitizeCouncilText(GetString(d, "summary") ?? GetString(d, "traitSummary") ?? GetString(d, "trait"), "Trait synthesis recorded.");
                string? cited = GetString(d, "ledgerMetricCited") ?? GetString(d, "citation");
                provenance.Add(new("Stage 2 \u00B7 Combining designs", actor, target, detail, cited, null, false, false));
            }
            else if (kind.Contains("finding", StringComparison.Ordinal) || kind.Contains("veto", StringComparison.Ordinal) || kind.Contains("disconfirm", StringComparison.Ordinal))
            {
                string actor = ResolveSeat(GetString(d, "reviewer") ?? GetString(d, "reviewerSeatId") ?? GetString(d, "seatId"), seatMap);
                string target = GetString(d, "candidate") ?? GetString(d, "candidateId") ?? "";
                if (!string.IsNullOrWhiteSpace(target) && !string.IsNullOrWhiteSpace(actor))
                {
                    if (!reviewersByKey.TryGetValue(target, out var set))
                        reviewersByKey[target] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(actor);
                }

                // Honor deterministic verifier downgrade: use effective severity before raw severity!
                string effectiveSeverity = GetString(d, "effective") ?? GetString(d, "severity") ?? "Advisory";
                bool isBlocking = string.Equals(effectiveSeverity, "HardVeto", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(effectiveSeverity, StudioCopy.CouncilBlockingIssueLabel, StringComparison.OrdinalIgnoreCase);
                string? status = GetString(d, "status");
                string? cited = GetString(d, "citation") ?? GetString(d, "computeReceiptCitation") ?? GetString(d, "citedRow");
                bool uncited = string.Equals(status, "uncited", StringComparison.OrdinalIgnoreCase) ||
                               GetBool(d, "uncited") == true ||
                               string.IsNullOrWhiteSpace(cited);
                string rationale = SanitizeCouncilText(GetString(d, "rationale") ?? GetString(d, "reason"), "Finding recorded.");
                string sevLabel = isBlocking ? StudioCopy.CouncilBlockingIssueLabel : SanitizeCouncilText(effectiveSeverity, "Advisory");
                string? repairNote = GetString(d, "repair") ?? GetString(d, "repairSummary") ?? GetString(d, "repairedCandidateId");
                string detail = string.IsNullOrWhiteSpace(repairNote)
                    ? $"{sevLabel}: {rationale}"
                    : $"{sevLabel}: {rationale} \u00B7 Repair: {SanitizeCouncilText(repairNote)}";

                provenance.Add(new("Stage 3 \u00B7 Cross-checking designs", actor, target, detail,
                    uncited ? StudioCopy.CouncilUncitedFindingLabel : cited, null, uncited, isBlocking && !uncited));
            }
            else if (kind.Contains("adjudication", StringComparison.Ordinal) || kind.Contains("converge", StringComparison.Ordinal))
            {
                string actor = ResolveSeat(GetString(d, "coordinator") ?? GetString(d, "coordinatorSeatId") ?? GetString(d, "seatId"), seatMap);
                string fid = GetString(d, "finding") ?? GetString(d, "findingId") ?? "";
                string target = !string.IsNullOrWhiteSpace(fid) ? fid : (GetString(d, "candidate") ?? GetString(d, "candidateId") ?? "");
                string verdict = GetString(d, "verdict") ?? "";
                string? refusal = GetString(d, "refusal") ?? GetString(d, "refusalCode");
                if (string.Equals(refusal, "WING-COUNCIL-COI-DISMISSAL", StringComparison.Ordinal))
                    coiRefused = true;
                string reason = string.Equals(refusal, "WING-COUNCIL-COI-DISMISSAL", StringComparison.Ordinal)
                    ? StudioCopy.CouncilCoiDismissalRefused
                    : SanitizeCouncilText(GetString(d, "reason"), "Adjudication recorded.");
                string? evidenceRow = GetString(d, "evidenceRow") ?? GetString(d, "citation");
                string verdictLabel = verdict switch
                {
                    "Upheld" => "Upheld (blocking issue stands)",
                    "UpheldRepaired" => "Upheld and repaired",
                    "Dismissed" => "Dismissed with receipt",
                    _ => SanitizeCouncilText(verdict, "Recorded")
                };

                provenance.Add(new("Stage 4 \u00B7 Deciding", actor, target, reason, evidenceRow, verdictLabel, false, false));
            }
        }

        // If report contains both gen-1 and gen-2 candidates with colliding bare slugs, disambiguate non-finalist slugs.
        var usedSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var orderedRows = report.Candidates
            .OrderByDescending(c => c.Generation)
            .ThenBy(c => c.CandidateId, StringComparer.Ordinal)
            .ToArray();

        // The engine's fallback fact names no model: the single model is the one seat that was not lost.
        if (outcome == "fallback-t2" && fallbackModel is null && report.Seats.Where(s => !lostSeats.Contains(s.SeatId)).ToArray() is [var alone])
            (fallbackProvider, fallbackModel) = (ProviderShort(alone.ProviderKind), alone.ModelId);

        // Ruling 388 D2: the engine decides, Studio shows. A wing is ruled out or offered only by its disposition; without one it is not decided.
        bool ended = outcome is "all-vetoed" or "cancelled" or "stopped-oversize" or "stopped-stale" or "stopped-refusal" or "consent-mismatch";
        var views = new List<CouncilCandidateView>(report.Candidates.Count);
        foreach (var c in orderedRows)
        {
            string key = KeyOf(c);
            CandidateMetricBag? bag = TryLookup(metricsByKey, key, c.CandidateId);
            bool ruledOut = TryLookupBlock(ruledOutByKey, key, c.CandidateId, out var blockInfo);
            bool offered = !ended && !ruledOut && (offeredKeys.Contains(key) || offeredKeys.Contains(c.CandidateId));
            string open = outcome == "cancelled" ? "Run stopped early \u2014 partial results only." : StudioCopy.CouncilNotDecidedReason;
            string reason = string.IsNullOrWhiteSpace(bag?.Reason) ? (ruledOut ? blockInfo.Reason : open)
                : ruledOut ? bag.Reason : $"{bag.Reason} {open}";
            if (bag is { Gaps.Count: > 0 })
                reason = string.Join(". ", bag.Gaps.Take(3)) + ". " + reason;

            string baseSlug = !string.IsNullOrWhiteSpace(c.Slug) ? c.Slug : MakeSlug(c.CandidateId);
            string slug = usedSlugs.Add(baseSlug)
                ? baseSlug
                : $"{baseSlug}-g{c.Generation}";
            usedSlugs.Add(slug);

            string title = SanitizeCouncilText(bag?.Title, $"Candidate {c.CandidateId}");
            string authors = string.Join(" + ", c.Authors.Select(a => seatMap.TryGetValue(a, out var lbl) ? lbl : a));
            var revs = TryLookup(reviewersByKey, key, c.CandidateId);
            string reviewers = revs is { Count: > 0 }
                ? string.Join(", ", revs)
                : "No reviewer recorded";

            views.Add(new CouncilCandidateView(
                Row: c,
                CandidateKey: key,
                Slug: slug,
                Title: title,
                Attribution: authors,
                ReviewedBy: reviewers,
                DragN: bag?.DragN,
                DragNcrit2N: bag?.DragNcrit2N,
                DragNcrit4N: bag?.DragNcrit4N,
                EffectiveDragN: bag?.EffectiveDragN,
                VcritKn: bag?.VcritKn,
                Confidence: bag?.Confidence,
                TipLiftTopSpeed: bag?.TipLiftTopSpeed,
                IsPick: false,
                IsRunnerUp: false,
                IsRuledOut: ruledOut,
                IsOffered: offered,
                BlockingReason: offered ? null : reason,
                CitedRow: ruledOut ? blockInfo.CitedRow : null,
                Gap: bag is { Gaps.Count: > 0 } ? bag.Distance : double.PositiveInfinity));
        }

        CouncilCandidateView? Named(string? candidateRef) =>
            ended || candidateRef is null ? null : views.FirstOrDefault(v => !v.IsRuledOut && MatchesCandidateRef(v, candidateRef));
        var pick = Named(pickRef);
        var runnerUp = Named(runnerUpRef);

        var finalViews = views
            .Select(v => v with
            {
                IsPick = ReferenceEquals(v, pick),
                IsRunnerUp = ReferenceEquals(v, runnerUp)
            })
            .OrderByDescending(v => v.IsPick)
            .ThenByDescending(v => v.IsRunnerUp)
            .ThenByDescending(v => v.IsOffered)
            .ThenBy(v => v.IsRuledOut)
            .ThenBy(v => v.EffectiveDragN ?? double.MaxValue)
            .ToArray();

        return new CouncilReportProjection(
            Outcome: outcome,
            StageReached: Math.Clamp(stageReached, 1, 4),
            DegradedQuorum: degraded,
            LeanSkippedStage2: leanSkipped,
            CoiDismissalRefused: coiRefused,
            StandInFrom: standInFrom,
            StandInTo: standInTo,
            FallbackProvider: fallbackProvider,
            FallbackModel: fallbackModel,
            OfflineBaselineSummary: SanitizeCouncilText(offlineBaseline),
            Pick: finalViews.FirstOrDefault(v => v.IsPick),
            RunnerUp: finalViews.FirstOrDefault(v => v.IsRunnerUp),
            RuledOut: finalViews.Where(v => v.IsRuledOut).ToArray(),
            AllCandidates: finalViews,
            Provenance: provenance,
            DegradedBadge: degraded ? (degradedBadge ?? StudioCopy.CouncilDegradedBadge) : null);
    }

    private static string NormalizeOutcome(string? rawOutcome, string? stopCode)
    {
        string normalized = (rawOutcome ?? "").Trim().ToLowerInvariant();
        if (normalized is "converged") return "converged";
        if (normalized == "sourcefailed") return "source-failed";
        if (normalized == "sourcepartial") return "source-partial";
        if (normalized == "sourcecomplete") return "source-complete";
        if (normalized is "all-vetoed" or "allvetoedfallbacktot1" or "nofeasiblecandidate") return "all-vetoed";
        if (normalized is "fallback-t2" or "fellbacktot2") return "fallback-t2";
        if (normalized is "fallback-t1" or "fellbacktot1") return "fallback-t1";
        if (normalized is "cancelled" or "canceled") return "cancelled";
        if (normalized is "stopped-oversize") return "stopped-oversize";
        if (normalized is "stopped-stale") return "stopped-stale";
        if (normalized is "consent-mismatch") return "consent-mismatch";
        if (normalized is "stopped-refusal" or "stoppedbyrefusal")
        {
            return (stopCode ?? "").ToUpperInvariant() switch
            {
                "WING-COUNCIL-PROMPT-OVERSIZE" => "stopped-oversize",
                "WING-COUNCIL-STALE-PACKET" => "stopped-stale",
                "WING-COUNCIL-CONSENT-MISMATCH" => "consent-mismatch",
                _ => "stopped-refusal"
            };
        }
        return string.IsNullOrWhiteSpace(normalized) ? "converged" : normalized;
    }

    private static bool MatchesCandidateRef(CouncilCandidateView view, string candidateRef) =>
        string.Equals(view.CandidateKey, candidateRef, StringComparison.Ordinal) ||
        string.Equals(view.Row.CandidateId, candidateRef, StringComparison.Ordinal) ||
        string.Equals(view.Slug, candidateRef, StringComparison.OrdinalIgnoreCase);

    private static T? TryLookup<T>(Dictionary<string, T> map, string genKey, string bareId) where T : class =>
        map.TryGetValue(genKey, out var v) ? v : (map.TryGetValue(bareId, out var b) ? b : null);

    private static bool TryLookupBlock(
        Dictionary<string, (string Reason, string? CitedRow)> map,
        string genKey,
        string bareId,
        out (string Reason, string? CitedRow) value)
    {
        if (map.TryGetValue(genKey, out value)) return true;
        return map.TryGetValue(bareId, out value);
    }

    private sealed class CandidateMetricBag
    {
        public string? Title;
        public double? DragN;
        public double? DragNcrit2N;
        public double? DragNcrit4N;
        public double? EffectiveDragN;
        public double? VcritKn;
        public double? Confidence;
        public double? TipLiftTopSpeed;
        public string? Reason;
        public List<string> Gaps { get; } = [];
        public double Distance;
    }

    private static string FormatSeatLabel(CouncilSeatSnapshot s) => $"{ProviderShort(s.ProviderKind)} {s.ModelId}";

    private static string ProviderShort(string kind) => kind switch
    {
        "Anthropic" or "anthropic" => AssistantCopy.ProviderAnthropicShort,
        "OpenAiCompatible" or "openai-compatible" or "openai" => AssistantCopy.ProviderOpenAiShort,
        "GoogleGemini" or "google-gemini" or "gemini" => AssistantCopy.ProviderGoogleGeminiShort,
        "XaiGrok" or "xai-grok" or "grok" or "xai" => AssistantCopy.ProviderXaiGrokShort,
        _ => kind
    };

    private static string ResolveSeat(string? id, Dictionary<string, string> seatMap) =>
        string.IsNullOrWhiteSpace(id) ? "Council seat"
        : seatMap.TryGetValue(id, out var label) ? label : SanitizeCouncilText(id, "Council seat");

    private static int StageNumber(string stage) => stage switch
    {
        "open" or "1" or "stage1" => 1,
        "collaborate" or "2" or "stage2" => 2,
        "disconfirm" or "3" or "stage3" => 3,
        "converge" or "4" or "stage4" => 4,
        _ => 0
    };

    private static string MakeSlug(string candidateId)
    {
        string slug = candidateId
            .Replace("\u03B1", "alpha", StringComparison.Ordinal)
            .Replace("\u03B2", "beta", StringComparison.Ordinal)
            .Replace("\u03B3", "gamma", StringComparison.Ordinal)
            .Replace("\u03B4", "delta", StringComparison.Ordinal)
            .ToLowerInvariant();
        return Regex.Replace(slug, @"[^a-z0-9-]+", "-").Trim('-');
    }

    /// <summary>FR-220: three significant figures and a true minus; more figures only where three would read the same as the limit.</summary>
    private static string Measured(double value, double limit)
    {
        int figures = 3;
        while (figures < 6 && value != limit && RoundTo(value, figures) == RoundTo(limit, figures)) figures++;
        double rounded = RoundTo(value, figures);
        int decimals = rounded == 0 ? 0 : Math.Clamp(figures - 1 - (int)Math.Floor(Math.Log10(Math.Abs(rounded))), 0, 12);
        return rounded.ToString("F" + decimals, CultureInfo.InvariantCulture).Replace('-', '\u2212');
    }

    private static string Limit(double limit) => limit.ToString("0.####", CultureInfo.InvariantCulture).Replace('-', '\u2212');

    private static double RoundTo(double value, int figures)
    {
        if (value == 0 || !double.IsFinite(value)) return value;
        double scale = Math.Pow(10, figures - 1 - Math.Floor(Math.Log10(Math.Abs(value))));
        return Math.Round(value * scale) / scale;
    }

    private static string? GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static bool? GetBool(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? prop.GetBoolean() : null;

    /// <summary>The operating point of a receipt row, which the fact carries only in its id: <c>{wing}.g{round}.{metric}.{point}</c>.</summary>
    private static string? Point(JsonElement row) => GetString(row, "id")?.Split('.') is [_, _, _, var point] ? point : null;

    private static int? GetInt(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out int v)
            ? v : null;

    private static double? GetDouble(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out double v) && double.IsFinite(v)
            ? v : null;
}

/// <summary>
/// Transcript convergence card for <c>/wing council</c> (Part B §B6, Part C §C4–C8, COPY-1780..1823).
/// Displays revealed provider/model attribution, "Council pick", "Runner-up", "Ruled out", degraded/lean badges,
/// tier-honesty caveat, staleness banner, and an expandable "Council debate provenance" drawer.
/// </summary>
internal sealed class CouncilConvergenceCard : Border
{
    private readonly Border staleBanner;
    private readonly UnitPreferences displayUnits;
    private readonly StackPanel provenancePanel;
    private readonly Button provenanceToggle;

    internal CouncilReportProjection Projection { get; }
    internal AiNextActionsBar NextActions { get; } = new();
    internal Button RerunButton { get; }
    internal Button? PromotePickButton { get; }
    internal Button? PromoteRunnerUpButton { get; }

    internal CouncilConvergenceCard(
        WingCouncilReport report,
        CouncilReportProjection projection,
        Action<string> onPromoteSlug,
        Action onRerun, UnitPreferences? units = null, WingGoalSeekReport? against = null)
    {
        this.against = against;
        displayUnits = units ?? UnitPreferences.RiderDefault();
        Projection = projection;
        Name = "CouncilConvergenceCard";
        Classes.Add("cli-inline-gate");
        AutomationProperties.SetName(this, "Design council result");

        var root = new StackPanel();
        root.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap2"));

        // Staleness header (TQ9: shown when wing or brief changes after the run)
        staleBanner = new Border
        {
            Name = "CouncilStaleBanner",
            IsVisible = false,
            Classes = { "eval-banner" }
        };
        staleBanner.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceSoftBrush"));
        staleBanner.Bind(BorderThicknessProperty, this.GetResourceObservable("WarningBandBorder"));
        staleBanner.Bind(PaddingProperty, this.GetResourceObservable("Space2"));
        var staleRow = new WrapPanel { Classes = { "toolbar-wrap" } };
        var staleLabel = new TextBlock
        {
            Name = "CouncilStaleText",
            Text = StudioCopy.CouncilStaleHeader,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        var staleRerun = new Button
        {
            Name = "CouncilStaleRerunButton",
            Content = "Re-run",
            Classes = { "cli-term-action" }
        };
        staleRerun.Click += (_, _) => onRerun();
        staleRow.Children.Add(staleLabel);
        staleRow.Children.Add(staleRerun);
        staleBanner.Child = staleRow;
        root.Children.Add(staleBanner);

        // Header + outcome badges (never color-only: explicit text labels)
        var headerText = new TextBlock
        {
            Name = "CouncilConvergenceHeading",
            Text = $"DESIGN COUNCIL RESULT \u00B7 SEED {report.Seed}",
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        headerText.Classes.Add("caption");
        headerText.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        root.Children.Add(new WrapPanel { Classes = { "toolbar-wrap" },
            Children = { headerText, ExplainAt(this, "workflow.multi-model-council") } });

        var badgesWrap = new WrapPanel { Classes = { "toolbar-wrap" } };
        if (projection.DegradedQuorum)
            badgesWrap.Children.Add(MakeBadge("CouncilDegradedBadge", projection.DegradedBadge ?? StudioCopy.CouncilDegradedBadge, "WarningBrush"));
        if (projection.LeanSkippedStage2)
            badgesWrap.Children.Add(MakeBadge("CouncilLeanBadge", StudioCopy.CouncilLeanRunNote, "MutedBrush"));
        if (badgesWrap.Children.Count > 0)
            root.Children.Add(badgesWrap);

        if (!string.IsNullOrWhiteSpace(projection.StandInFrom) && !string.IsNullOrWhiteSpace(projection.StandInTo))
            root.Children.Add(Note(StudioCopy.CouncilStandInCoordinator(projection.StandInFrom, projection.StandInTo)));

        if (projection.CoiDismissalRefused)
            root.Children.Add(Note(StudioCopy.CouncilCoiDismissalRefused, "DangerBrush", bold: true));

        root.Children.Add(Note(CouncilDesignReview.ModeText(report.RecordedMode())));
        if (CouncilDesignReview.StatusText(report) is { } reviewStatus)
            root.Children.Add(Note(reviewStatus, projection.Outcome switch
            {
                "source-failed" => "DangerBrush",
                "source-partial" => "WarningBrush",
                _ => "InkBrush"
            }, bold: true));

        int number = 0;
        foreach (var answer in CouncilDesignReview.Read(report))
        {
            number++;
            root.Children.Add(Note($"Model answer · {answer.Stage} · {answer.Provider} · {answer.Model}", bold: true));
            TextBox ReadOnlyText(string name, string label, string text)
            {
                var box = new TextBox { Name = name + number, Text = text, IsReadOnly = true, AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap };
                box.Bind(Layoutable.MaxHeightProperty, this.GetResourceObservable("GuidedPayloadMaxHeight"));
                AutomationProperties.SetName(box, label);
                return box;
            }
            root.Children.Add(ReadOnlyText("CouncilModelAnswer", "Model answer", answer.Answer));
            var assessment = Note("Workbench assessment · " + answer.AssessmentText);
            assessment.Name = "CouncilLocalAssessment" + number;
            root.Children.Add(assessment);
            if (answer.FoilDsl.Length > 0)
                root.Children.Add(new Expander { Header = "Inspect FoilDSL draft", Content =
                    ReadOnlyText("CouncilDraftSource", "FoilDSL draft", answer.FoilDsl) });
        }

        if (against?.Candidates.Any(c => c.CouncilDraft) == true) root.Children.Add(Note(StudioCopy.DraftsInTheTable, bold: true));

        // Terminal outcome notice for non-converged states
        if (projection.Outcome == "cancelled")
        {
            root.Children.Add(Note(StudioCopy.CouncilCancelledNotice(projection.StageReached), "WarningBrush", bold: true));
        }
        else if (projection.Outcome == "all-vetoed")
        {
            root.Children.Add(Note(StudioCopy.CouncilAllVetoedNotice, "DangerBrush", bold: true));
            string baselineText = string.IsNullOrWhiteSpace(projection.OfflineBaselineSummary)
                ? $"{StudioCopy.CouncilOfflineBaselineLabel}: No feasible measurement recorded."
                : $"{StudioCopy.CouncilOfflineBaselineLabel}: {projection.OfflineBaselineSummary}";
            var baselineBlock = Note(baselineText);
            baselineBlock.Name = "CouncilOfflineBaselineRow";
            root.Children.Add(baselineBlock);
        }
        else if (projection.Outcome == "stopped-oversize")
        {
            root.Children.Add(Note(StudioCopy.CouncilPromptOversize(projection.StageReached), "DangerBrush", bold: true));
        }
        else if (projection.Outcome == "stopped-stale")
        {
            root.Children.Add(Note(StudioCopy.CouncilStalePacket, "DangerBrush", bold: true));
        }
        else if (projection.Outcome == "consent-mismatch")
        {
            root.Children.Add(Note(StudioCopy.CouncilConsentMismatch, "DangerBrush", bold: true));
        }
        else if (projection.Outcome == "fallback-t2" &&
                 !string.IsNullOrWhiteSpace(projection.FallbackProvider) &&
                 !string.IsNullOrWhiteSpace(projection.FallbackModel))
        {
            root.Children.Add(Note(StudioCopy.CouncilFallbackSingleModel(projection.FallbackProvider, projection.FallbackModel), "WarningBrush", bold: true));
        }
        else if (projection.Outcome == "fallback-t1")
        {
            root.Children.Add(Note(StudioCopy.CouncilFallbackOffline, "WarningBrush", bold: true));
        }

        // Council pick (COPY-1780)
        if (projection.Pick is { } pick)
            root.Children.Add(BuildCandidateSummaryRow("CouncilPickRow", StudioCopy.CouncilPickLabel, pick, isPick: true));

        // Runner-up (COPY-1781)
        if (projection.RunnerUp is { } runner)
            root.Children.Add(BuildCandidateSummaryRow("CouncilRunnerUpRow", StudioCopy.CouncilRunnerUpLabel, runner, isPick: false));

        // Ruled out (COPY-1783)
        if (projection.RuledOut.Count > 0)
        {
            var ruledPanel = new StackPanel { Name = "CouncilRuledOutPanel" };
            ruledPanel.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));
            foreach (var r in projection.RuledOut)
            {
                string citation = string.IsNullOrWhiteSpace(r.CitedRow) ? "" : $" ({r.CitedRow})";
                string line = $"{StudioCopy.CouncilRuledOutLabel} \u00B7 {r.Row.CandidateId} {r.Title} \u00B7 {StudioCopy.CouncilBlockingIssueLabel}: {r.BlockingReason}{citation}";
                var tb = Note(line, "DangerBrush");
                AutomationProperties.SetName(tb, line);
                ruledPanel.Children.Add(tb);
            }
            root.Children.Add(ruledPanel);
        }

        // Expandable Council debate provenance (COPY-1800, collapsed by default; Enter/Space toggles)
        provenancePanel = new StackPanel
        {
            Name = "CouncilProvenancePanel",
            IsVisible = false
        };
        provenancePanel.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

        provenanceToggle = new Button
        {
            Name = "CouncilProvenanceToggle",
            Content = $"\u25B8 {StudioCopy.CouncilDebateProvenanceHeading}",
            Classes = { "cli-term-action" }
        };
        AutomationProperties.SetName(provenanceToggle, StudioCopy.CouncilDebateProvenanceHeading);
        provenanceToggle.Click += (_, _) =>
        {
            bool open = !provenancePanel.IsVisible;
            provenancePanel.IsVisible = open;
            provenanceToggle.Content = (open ? "\u25BE " : "\u25B8 ") + StudioCopy.CouncilDebateProvenanceHeading;
        };
        root.Children.Add(provenanceToggle);

        PopulateProvenancePanel(report, projection);
        root.Children.Add(provenancePanel);

        // Next steps & actions
        var actionsWrap = new WrapPanel { Classes = { "toolbar-wrap" } };
        if (projection.Pick is { } p && MayPromote(p))
        {
            root.Children.Add(Note($"Next: /wing promote {p.Slug} \u00B7 then /solve to check this wing in 3D"));
            PromotePickButton = new Button
            {
                Name = "CouncilPromotePickButton",
                Content = $"Promote {p.Slug}",
                Classes = { "primary" }
            };
            PromotePickButton.Bind(Layoutable.MinHeightProperty, this.GetResourceObservable("CompactTargetSize"));
            PromotePickButton.Bind(TemplatedControl.PaddingProperty, this.GetResourceObservable("ModeBarButtonPadding"));
            PromotePickButton.Click += (_, _) => onPromoteSlug(p.Slug);
            actionsWrap.Children.Add(PromotePickButton);
        }

        if (projection.RunnerUp is { } ru && MayPromote(ru))
        {
            PromoteRunnerUpButton = new Button
            {
                Name = "CouncilPromoteRunnerUpButton",
                Content = $"Promote {ru.Slug}",
                Classes = { "cli-term-action" }
            };
            PromoteRunnerUpButton.Click += (_, _) => onPromoteSlug(ru.Slug);
            actionsWrap.Children.Add(PromoteRunnerUpButton);
        }

        RerunButton = new Button
        {
            Name = "CouncilRerunButton",
            Content = "Re-run council",
            Classes = { "cli-term-action" }
        };
        RerunButton.Click += (_, _) => onRerun();
        actionsWrap.Children.Add(RerunButton);
        root.Children.Add(actionsWrap);

        Describe(staleRerun, "Repeat the council review for the current revision");
        Describe(provenanceToggle, "Show or hide the evidence and reviewer decisions (Space)");
        if (PromotePickButton != null) Describe(PromotePickButton, "Apply the council pick as one revision (Ctrl+Z to undo)");
        if (PromoteRunnerUpButton != null) Describe(PromoteRunnerUpButton, "Apply the runner-up as one revision (Ctrl+Z to undo)");
        Describe(RerunButton, "Repeat the design council with this brief");
        NextActions.BindActions([new("Re-run council", "Request another council review", onRerun),
            new("Review evidence", "Show the measurements and cross-checks", () => provenancePanel.IsVisible = true)]);
        root.Children.Add(NextActions);
        Child = root;
    }

    private readonly WingGoalSeekReport? against;

    /// <summary>The wing of the table with this name, with what it misses of the brief.</summary>
    private WingGoalSeekCandidateResult? Judged(string slug) => against?.Candidates.FirstOrDefault(c => c.CandidateSlug == slug);

    /// <summary>A wing outside a stated limit gets no button (FR-358).</summary>
    private bool MayPromote(CouncilCandidateView wing) => wing.IsOffered && Judged(wing.Slug) is not { Misses: 2 };

    internal void SetCurrent(bool isCurrent)
    {
        staleBanner.IsVisible = !isCurrent;
        if (NextActions.ActionButtons.FirstOrDefault() is { } primary && primary.Classes.Contains("primary"))
            primary.IsEnabled = isCurrent;
        if (PromotePickButton is not null) PromotePickButton.IsEnabled = isCurrent;
        if (PromoteRunnerUpButton is not null) PromoteRunnerUpButton.IsEnabled = isCurrent;
    }

    private Border BuildCandidateSummaryRow(string controlName, string roleLabel, CouncilCandidateView c, bool isPick)
    {
        var border = new Border
        {
            Name = controlName,
            Classes = { "prop-chip" }
        };
        border.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceBrush"));
        border.Bind(BorderBrushProperty, this.GetResourceObservable(isPick ? "PrimaryBrush" : "LineBrush"));
        border.Bind(BorderThicknessProperty, this.GetResourceObservable("HairlineThickness"));
        border.Bind(CornerRadiusProperty, this.GetResourceObservable("RoundedSm"));
        border.Bind(PaddingProperty, this.GetResourceObservable("Space2"));

        var stack = new StackPanel();
        stack.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));

        string heading = $"{roleLabel} \u00B7 {c.Row.CandidateId} ({c.Slug}) \u00B7 {c.Title} \u00B7 {StudioCopy.CouncilGeometryCheckedChip}";
        var headBlock = Note(heading, bold: true);
        stack.Children.Add(headBlock);

        string dragPart = FormatDragRange(c);
        string vcritPart = c.VcritKn is { } vc
            ? string.Create(CultureInfo.InvariantCulture, $"Cavitation speed {Labels.Speed(vc * DisciplinePresets.KnotsToMps, displayUnits):0.0} {Labels.SpeedUnit(displayUnits)}")
            : "Cavitation speed n/a";
        string tipPart = c.TipLiftTopSpeed is { } tl
            ? string.Create(CultureInfo.InvariantCulture, $" \u00B7 Tip lift {tl:+0.00;-0.00;0.00}")
            : "";
        var metricsBlock = Note($"{dragPart} \u00B7 {vcritPart}{tipPart}");
        metricsBlock.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        stack.Children.Add(metricsBlock);

        if (Judged(c.Slug) is { } judged)
        {
            foreach (string line in StudioWorkspaceView.LimitLines(judged.GaveWay, judged.Holds, judged.TipStaysSharp, against!.Brief.StatedLimits)) stack.Children.Add(Note(line));
            if (judged.Misses == 2) stack.Children.Add(Note(StudioCopy.WingPromoteOutside, bold: true));
        }
        stack.Children.Add(Note(StudioCopy.CouncilAttributionLine(c.Attribution, c.ReviewedBy), "MutedBrush"));
        stack.Children.Add(Note(StudioCopy.CouncilLowOrderCaveat, "MutedBrush"));

        AutomationProperties.SetName(border, $"{heading}. {metricsBlock.Text}. {StudioCopy.CouncilAttributionLine(c.Attribution, c.ReviewedBy)}.");
        border.Child = stack;
        return border;
    }

    private void PopulateProvenancePanel(WingCouncilReport report, CouncilReportProjection projection)
    {
        if (projection.Provenance.Count == 0)
        {
            provenancePanel.Children.Add(Note("No debate findings recorded in this report.", "MutedBrush"));
        }
        else
        {
            foreach (var row in projection.Provenance)
            {
                string citationPart = string.IsNullOrWhiteSpace(row.CitedRow) ? "" : $" \u00B7 Row: {row.CitedRow}";
                string verdictPart = string.IsNullOrWhiteSpace(row.Verdict) ? "" : $" \u00B7 Ruling: {row.Verdict}";
                string targetPart = string.IsNullOrWhiteSpace(row.Target) ? "" : $" \u2192 {row.Target}";
                string line = $"{row.StageLabel} \u00B7 {row.Actor}{targetPart}: {row.Detail}{citationPart}{verdictPart}";
                var item = Note(line, row.IsBlocking ? "DangerBrush" : (row.IsUncited ? "WarningBrush" : "InkBrush"));
                AutomationProperties.SetName(item, line);
                provenancePanel.Children.Add(item);
            }
        }

        // TQ8 provenance footprint: packet hash, seed, template versions, model IDs & receipt dates
        string shortHash = report.PacketBlake3.Length > 12
            ? $"{report.PacketBlake3[..6]}\u2026{report.PacketBlake3[^4..]}"
            : report.PacketBlake3;
        string seatsLine = string.Join("; ", report.Seats.Select(s =>
            string.Create(CultureInfo.InvariantCulture,
                $"{s.ModelId} (evaluated {s.EvaluatedAtUtc.ToUniversalTime():yyyy-MM-dd})")));
        string versionsLine = report.Versions.Count > 0
            ? string.Join(", ", report.Versions.Select(kv => $"{kv.Key}={kv.Value}"))
            : "v1";
        var footprint = Note($"Packet hash b3:{shortHash} \u00B7 seed {report.Seed} \u00B7 {seatsLine} \u00B7 templates: {versionsLine}", "MutedBrush");
        footprint.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        provenancePanel.Children.Add(footprint);
    }

    private string FormatDragRange(CouncilCandidateView c)
    {
        if (c.DragN is { } d && c.DragNcrit2N is { } d2 && c.DragNcrit4N is { } d4)
        {
            double lo = Math.Min(d2, d4);
            double hi = Math.Max(d2, d4);
            return string.Create(CultureInfo.InvariantCulture, $"Drag {Labels.Force(d, displayUnits):0.##} {Labels.ForceUnit(displayUnits)} [{Labels.Force(lo, displayUnits):0.##}\u2013{Labels.Force(hi, displayUnits):0.##} {Labels.ForceUnit(displayUnits)}]");
        }
        if (c.DragN is { } only)
            return string.Create(CultureInfo.InvariantCulture, $"Drag {Labels.Force(only, displayUnits):0.##} {Labels.ForceUnit(displayUnits)}");
        return "Drag screening pending";
    }

    private Border MakeBadge(string controlName, string text, string brushKey)
    {
        var border = new Border { Name = controlName, Classes = { "prop-chip" } };
        border.Bind(BorderBrushProperty, this.GetResourceObservable(brushKey));
        border.Bind(BorderThicknessProperty, this.GetResourceObservable("HairlineThickness"));
        border.Bind(CornerRadiusProperty, this.GetResourceObservable("RoundedSm"));
        border.Bind(PaddingProperty, this.GetResourceObservable("Space1"));
        var tb = Note(text, brushKey, bold: true);
        border.Child = tb;
        AutomationProperties.SetName(border, text);
        return border;
    }

    private TextBlock Note(string text, string brushKey = "InkBrush", bool bold = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal
        };
        tb.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(brushKey));
        return tb;
    }
}
