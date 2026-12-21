using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;

namespace CfdWorkbench.Desktop.Studio;

internal sealed record CouncilCandidateView(
    CouncilCandidateLedgerRow Row,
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
    string? BlockingReason,
    string? CitedRow);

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
    string? OfflineBaselineSummary,
    CouncilCandidateView? Pick,
    CouncilCandidateView? RunnerUp,
    IReadOnlyList<CouncilCandidateView> RuledOut,
    IReadOnlyList<CouncilCandidateView> AllCandidates,
    IReadOnlyList<CouncilProvenanceRow> Provenance)
{
    private static readonly Regex Lab01Banned = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal static string SanitizeCouncilText(string? raw, string fallback = "")
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        string cleaned = StudioWorkspaceView.WingUserText(raw, fallback);
        if (Lab01Banned.IsMatch(cleaned))
        {
            cleaned = Lab01Banned.Replace(cleaned, "screened");
        }
        return cleaned;
    }

    internal static CouncilReportProjection Build(WingCouncilReport report)
    {
        var seatMap = report.Seats.ToDictionary(s => s.SeatId, FormatSeatLabel, StringComparer.Ordinal);
        string outcome = "converged";
        int stageReached = 4;
        bool degraded = false;
        bool leanSkipped = false;
        bool coiRefused = false;
        string? standInFrom = null;
        string? standInTo = null;
        string? offlineBaseline = null;
        string? pickId = null;
        string? runnerUpId = null;

        var metricsByCandidate = new Dictionary<string, CandidateMetricBag>(StringComparer.Ordinal);
        var ruledOutByCandidate = new Dictionary<string, (string Reason, string? CitedRow)>(StringComparer.Ordinal);
        var reviewersByCandidate = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var provenance = new List<CouncilProvenanceRow>();

        foreach (var fact in report.Facts)
        {
            string kind = fact.Kind.ToLowerInvariant();
            string stage = (fact.Stage ?? "").ToLowerInvariant();
            int stNum = StageNumber(stage);
            if (stNum > 0 && outcome == "converged")
                stageReached = Math.Max(stageReached == 4 ? 0 : stageReached, stNum);

            if (fact.Data.ValueKind != JsonValueKind.Object)
                continue;

            var d = fact.Data;
            if (kind is "terminal" or "run-terminal" or "outcome")
            {
                outcome = GetString(d, "outcome") ?? outcome;
                if (GetInt(d, "stageReached") is { } sr || (GetInt(d, "finalStage") is { } fs && (sr = fs) > 0))
                    stageReached = Math.Clamp(sr, 1, 4);
                else if (StageNumber(GetString(d, "finalStage") ?? stage) is > 0 and var parsedStage)
                    stageReached = parsedStage;

                if (GetBool(d, "degradedQuorum") == true) degraded = true;
                if (GetBool(d, "leanSkippedStage2") == true) leanSkipped = true;
                if (GetBool(d, "coiDismissalRefused") == true) coiRefused = true;
                pickId = GetString(d, "pickCandidateId") ?? GetString(d, "councilPickId") ?? pickId;
                runnerUpId = GetString(d, "runnerUpCandidateId") ?? runnerUpId;
                offlineBaseline = GetString(d, "offlineBaselineSummary") ?? offlineBaseline;
                standInFrom = GetString(d, "standInFrom") ?? standInFrom;
                standInTo = GetString(d, "standInTo") ?? standInTo;
            }
            else if (kind.Contains("unavailable", StringComparison.Ordinal) || kind == "seat-degraded")
            {
                degraded = true;
            }
            else if (kind.Contains("lean", StringComparison.Ordinal) || kind == "stage2-skipped")
            {
                leanSkipped = true;
            }
            else if (kind.Contains("standin", StringComparison.Ordinal) || kind == "coordinator-moved")
            {
                standInFrom = ResolveSeat(GetString(d, "fromSeat") ?? GetString(d, "failedProvider"), seatMap);
                standInTo = ResolveSeat(GetString(d, "toSeat") ?? GetString(d, "standInProvider"), seatMap);
            }
            else if (kind is "compute-observation" or "candidate-metrics" or "screen" or "metrics")
            {
                string? cid = GetString(d, "candidateId");
                if (!string.IsNullOrWhiteSpace(cid))
                {
                    if (!metricsByCandidate.TryGetValue(cid, out var bag))
                        metricsByCandidate[cid] = bag = new CandidateMetricBag();
                    bag.Title = GetString(d, "title") ?? GetString(d, "archetypeTitle") ?? bag.Title;
                    bag.DragN = GetDouble(d, "weightedDragN") ?? GetDouble(d, "dragN") ?? bag.DragN;
                    bag.DragNcrit2N = GetDouble(d, "weightedDragNcrit2N") ?? GetDouble(d, "ncrit2N") ?? bag.DragNcrit2N;
                    bag.DragNcrit4N = GetDouble(d, "weightedDragNcrit4N") ?? GetDouble(d, "ncrit4N") ?? bag.DragNcrit4N;
                    bag.EffectiveDragN = GetDouble(d, "effectiveDragWithTrimN") ?? GetDouble(d, "effectiveDragN") ?? bag.EffectiveDragN;
                    bag.VcritKn = GetDouble(d, "criticalCavitationSpeedKn") ?? GetDouble(d, "vcritKn") ?? bag.VcritKn;
                    bag.Confidence = GetDouble(d, "minAnalysisConfidence") ?? GetDouble(d, "confidence") ?? bag.Confidence;
                    bag.TipLiftTopSpeed = GetDouble(d, "tipLiftTopSpeed") ?? bag.TipLiftTopSpeed;
                    if (GetBool(d, "feasible") is { } f) bag.Feasible = f;
                }
            }
            else if (kind.Contains("hypothesis", StringComparison.Ordinal) || (stage == "open" && kind.Contains("envelope", StringComparison.Ordinal)))
            {
                string actor = ResolveSeat(GetString(d, "seatId") ?? GetString(d, "provider"), seatMap);
                string target = GetString(d, "candidateId") ?? "";
                string thesis = SanitizeCouncilText(GetString(d, "thesis") ?? GetString(d, "summary"), "Round-1 hypothesis recorded.");
                string? edge = GetString(d, "failureEdge");
                string detail = string.IsNullOrWhiteSpace(edge) ? thesis : $"{thesis} \u00B7 Edge: {SanitizeCouncilText(edge)}";
                provenance.Add(new("Stage 1 \u00B7 Proposing designs", actor, target, detail, null, null, false, false));
            }
            else if (kind.Contains("synthesis", StringComparison.Ordinal) || kind.Contains("collaborate", StringComparison.Ordinal))
            {
                string actor = ResolveSeat(GetString(d, "seatId") ?? GetString(d, "provider"), seatMap);
                string target = GetString(d, "candidateId") ?? "";
                string detail = SanitizeCouncilText(GetString(d, "summary") ?? GetString(d, "traitSummary") ?? GetString(d, "trait"), "Trait synthesis recorded.");
                string? cited = GetString(d, "ledgerMetricCited");
                provenance.Add(new("Stage 2 \u00B7 Combining designs", actor, target, detail, cited, null, false, false));
            }
            else if (kind.Contains("finding", StringComparison.Ordinal) || kind.Contains("veto", StringComparison.Ordinal) || kind.Contains("disconfirm", StringComparison.Ordinal))
            {
                string actor = ResolveSeat(GetString(d, "reviewerSeatId") ?? GetString(d, "seatId"), seatMap);
                string target = GetString(d, "candidateId") ?? "";
                if (!string.IsNullOrWhiteSpace(target) && !string.IsNullOrWhiteSpace(actor))
                {
                    if (!reviewersByCandidate.TryGetValue(target, out var set))
                        reviewersByCandidate[target] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(actor);
                }
                string severity = GetString(d, "severity") ?? "Advisory";
                bool isBlocking = string.Equals(severity, "HardVeto", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(severity, StudioCopy.CouncilBlockingIssueLabel, StringComparison.OrdinalIgnoreCase);
                string? cited = GetString(d, "computeReceiptCitation") ?? GetString(d, "citedRow");
                bool uncited = GetBool(d, "uncited") == true || string.IsNullOrWhiteSpace(cited);
                string rationale = SanitizeCouncilText(GetString(d, "rationale") ?? GetString(d, "reason"), "Finding recorded.");
                string sevLabel = isBlocking ? StudioCopy.CouncilBlockingIssueLabel : severity;
                string? repairNote = GetString(d, "repairSummary") ?? GetString(d, "repairedCandidateId");
                string detail = string.IsNullOrWhiteSpace(repairNote)
                    ? $"{sevLabel}: {rationale}"
                    : $"{sevLabel}: {rationale} \u00B7 Repair: {SanitizeCouncilText(repairNote)}";

                if (isBlocking && !uncited && GetBool(d, "standing") != false && !string.IsNullOrWhiteSpace(target))
                    ruledOutByCandidate[target] = (rationale, cited);

                provenance.Add(new("Stage 3 \u00B7 Cross-checking designs", actor, target, detail,
                    uncited ? StudioCopy.CouncilUncitedFindingLabel : cited, null, uncited, isBlocking));
            }
            else if (kind.Contains("adjudication", StringComparison.Ordinal) || kind.Contains("converge", StringComparison.Ordinal))
            {
                string actor = ResolveSeat(GetString(d, "coordinatorSeatId") ?? GetString(d, "seatId"), seatMap);
                string target = GetString(d, "findingId") ?? GetString(d, "candidateId") ?? "";
                string verdict = GetString(d, "verdict") ?? "";
                string? refusal = GetString(d, "refusalCode");
                if (string.Equals(refusal, "WING-COUNCIL-COI-DISMISSAL", StringComparison.Ordinal))
                    coiRefused = true;
                string reason = string.Equals(refusal, "WING-COUNCIL-COI-DISMISSAL", StringComparison.Ordinal)
                    ? StudioCopy.CouncilCoiDismissalRefused
                    : SanitizeCouncilText(GetString(d, "reason"), "Adjudication recorded.");
                string? evidenceRow = GetString(d, "evidenceRow");
                string verdictLabel = verdict switch
                {
                    "Upheld" => "Upheld (blocking issue stands)",
                    "UpheldRepaired" => "Upheld and repaired",
                    "Dismissed" => "Dismissed with receipt",
                    _ => SanitizeCouncilText(verdict, "Recorded")
                };
                if (string.Equals(verdict, "UpheldRepaired", StringComparison.OrdinalIgnoreCase) &&
                    GetString(d, "clearedCandidateId") is { } cleared)
                {
                    ruledOutByCandidate.Remove(cleared);
                }
                provenance.Add(new("Stage 4 \u00B7 Deciding", actor, target, reason, evidenceRow, verdictLabel, false, false));
            }
        }

        var views = new List<CouncilCandidateView>(report.Candidates.Count);
        foreach (var c in report.Candidates)
        {
            metricsByCandidate.TryGetValue(c.CandidateId, out var bag);
            bool ruledOut = ruledOutByCandidate.TryGetValue(c.CandidateId, out var blockInfo) ||
                            bag?.Feasible == false;
            string slug = !string.IsNullOrWhiteSpace(c.Slug) ? c.Slug : MakeSlug(c.CandidateId);
            string title = SanitizeCouncilText(bag?.Title, $"Candidate {c.CandidateId}");
            string authors = string.Join(" + ", c.Authors.Select(a => seatMap.TryGetValue(a, out var lbl) ? lbl : a));
            string reviewers = reviewersByCandidate.TryGetValue(c.CandidateId, out var revs) && revs.Count > 0
                ? string.Join(", ", revs)
                : string.Join(", ", report.Seats.Where(s => !c.Authors.Contains(s.SeatId)).Select(FormatSeatLabel));

            views.Add(new CouncilCandidateView(
                Row: c,
                Slug: slug,
                Title: title,
                Attribution: authors,
                ReviewedBy: string.IsNullOrWhiteSpace(reviewers) ? "independent reviewer" : reviewers,
                DragN: bag?.DragN,
                DragNcrit2N: bag?.DragNcrit2N,
                DragNcrit4N: bag?.DragNcrit4N,
                EffectiveDragN: bag?.EffectiveDragN ?? bag?.DragN,
                VcritKn: bag?.VcritKn,
                Confidence: bag?.Confidence,
                TipLiftTopSpeed: bag?.TipLiftTopSpeed,
                IsPick: false,
                IsRunnerUp: false,
                IsRuledOut: ruledOut,
                BlockingReason: ruledOut ? (blockInfo.Reason ?? "Blocking issue found during cross-check.") : null,
                CitedRow: ruledOut ? blockInfo.CitedRow : null));
        }

        CouncilCandidateView? pick = null;
        CouncilCandidateView? runnerUp = null;
        if (outcome is not ("all-vetoed" or "cancelled" or "stopped-oversize" or "stopped-stale" or "stopped-refusal" or "consent-mismatch"))
        {
            var eligible = views.Where(v => !v.IsRuledOut).ToList();
            if (pickId is not null)
                pick = eligible.FirstOrDefault(v => string.Equals(v.Row.CandidateId, pickId, StringComparison.Ordinal) ||
                                                    string.Equals(v.Slug, pickId, StringComparison.OrdinalIgnoreCase));
            pick ??= eligible.OrderBy(v => v.EffectiveDragN ?? double.MaxValue).FirstOrDefault();

            if (runnerUpId is not null)
                runnerUp = eligible.FirstOrDefault(v => !ReferenceEquals(v, pick) &&
                    (string.Equals(v.Row.CandidateId, runnerUpId, StringComparison.Ordinal) ||
                     string.Equals(v.Slug, runnerUpId, StringComparison.OrdinalIgnoreCase)));
            runnerUp ??= eligible.Where(v => !ReferenceEquals(v, pick))
                .OrderBy(v => v.EffectiveDragN ?? double.MaxValue)
                .FirstOrDefault();
        }

        var finalViews = views.Select(v => v with
        {
            IsPick = ReferenceEquals(v, pick),
            IsRunnerUp = ReferenceEquals(v, runnerUp)
        }).ToArray();

        return new CouncilReportProjection(
            Outcome: outcome,
            StageReached: Math.Clamp(stageReached, 1, 4),
            DegradedQuorum: degraded,
            LeanSkippedStage2: leanSkipped,
            CoiDismissalRefused: coiRefused,
            StandInFrom: standInFrom,
            StandInTo: standInTo,
            OfflineBaselineSummary: SanitizeCouncilText(offlineBaseline),
            Pick: finalViews.FirstOrDefault(v => v.IsPick),
            RunnerUp: finalViews.FirstOrDefault(v => v.IsRunnerUp),
            RuledOut: finalViews.Where(v => v.IsRuledOut).ToArray(),
            AllCandidates: finalViews,
            Provenance: provenance);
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
        public bool? Feasible;
    }

    private static string FormatSeatLabel(CouncilSeatSnapshot s)
    {
        string provider = s.ProviderKind switch
        {
            "Anthropic" or "anthropic" => AssistantCopy.ProviderAnthropicShort,
            "OpenAiCompatible" or "openai-compatible" or "openai" => AssistantCopy.ProviderOpenAiShort,
            "GoogleGemini" or "google-gemini" or "gemini" => AssistantCopy.ProviderGoogleGeminiShort,
            _ => s.ProviderKind
        };
        return $"{provider} {s.ModelId}";
    }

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
            .ToLowerInvariant();
        return Regex.Replace(slug, @"[^a-z0-9-]+", "-").Trim('-');
    }

    private static string? GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static bool? GetBool(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? prop.GetBoolean() : null;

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
    private readonly StackPanel provenancePanel;
    private readonly Button provenanceToggle;

    internal CouncilReportProjection Projection { get; }
    internal Button RerunButton { get; }
    internal Button? PromotePickButton { get; }
    internal Button? PromoteRunnerUpButton { get; }

    internal CouncilConvergenceCard(
        WingCouncilReport report,
        CouncilReportProjection projection,
        Action<string> onPromoteSlug,
        Action onRerun)
    {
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
        root.Children.Add(headerText);

        var badgesWrap = new WrapPanel { Classes = { "toolbar-wrap" } };
        if (projection.DegradedQuorum)
        {
            badgesWrap.Children.Add(MakeBadge("CouncilDegradedBadge", StudioCopy.CouncilDegradedBadge, "WarningBrush"));
        }
        if (projection.LeanSkippedStage2)
        {
            badgesWrap.Children.Add(MakeBadge("CouncilLeanBadge", StudioCopy.CouncilLeanRunNote, "MutedBrush"));
        }
        if (badgesWrap.Children.Count > 0)
            root.Children.Add(badgesWrap);

        if (!string.IsNullOrWhiteSpace(projection.StandInFrom) && !string.IsNullOrWhiteSpace(projection.StandInTo))
        {
            root.Children.Add(Note(StudioCopy.CouncilStandInCoordinator(projection.StandInFrom, projection.StandInTo)));
        }

        if (projection.CoiDismissalRefused)
        {
            root.Children.Add(Note(StudioCopy.CouncilCoiDismissalRefused, "DangerBrush", bold: true));
        }

        // Terminal outcome notice for non-converged states
        if (projection.Outcome == "cancelled")
        {
            root.Children.Add(Note(StudioCopy.CouncilCancelledNotice(projection.StageReached), "WarningBrush", bold: true));
        }
        else if (projection.Outcome == "all-vetoed" || (projection.Pick is null && projection.RuledOut.Count > 0))
        {
            root.Children.Add(Note(StudioCopy.CouncilAllVetoedNotice, "DangerBrush", bold: true));
            string baselineText = string.IsNullOrWhiteSpace(projection.OfflineBaselineSummary)
                ? $"{StudioCopy.CouncilOfflineBaselineLabel}: local deterministic baseline preserved for comparison."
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
        else if (projection.Outcome == "fallback-t1")
        {
            root.Children.Add(Note(StudioCopy.CouncilFallbackOffline, "WarningBrush", bold: true));
        }

        // Council pick (COPY-1780)
        if (projection.Pick is { } pick)
        {
            root.Children.Add(BuildCandidateSummaryRow("CouncilPickRow", StudioCopy.CouncilPickLabel, pick, isPick: true));
        }

        // Runner-up (COPY-1781)
        if (projection.RunnerUp is { } runner)
        {
            root.Children.Add(BuildCandidateSummaryRow("CouncilRunnerUpRow", StudioCopy.CouncilRunnerUpLabel, runner, isPick: false));
        }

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
        if (projection.Pick is { } p)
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

        if (projection.RunnerUp is { } ru)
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

        Child = root;
    }

    internal void SetCurrent(bool isCurrent)
    {
        staleBanner.IsVisible = !isCurrent;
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
            ? string.Create(CultureInfo.InvariantCulture, $"Cavitation speed {vc:0.0} kn")
            : "Cavitation speed n/a";
        string tipPart = c.TipLiftTopSpeed is { } tl
            ? string.Create(CultureInfo.InvariantCulture, $" \u00B7 Tip lift {tl:+0.00;-0.00;0.00}")
            : "";
        var metricsBlock = Note($"{dragPart} \u00B7 {vcritPart}{tipPart}");
        metricsBlock.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        stack.Children.Add(metricsBlock);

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

    private static string FormatDragRange(CouncilCandidateView c)
    {
        if (c.DragN is { } d && c.DragNcrit2N is { } d2 && c.DragNcrit4N is { } d4)
        {
            double lo = Math.Min(d2, d4);
            double hi = Math.Max(d2, d4);
            return string.Create(CultureInfo.InvariantCulture, $"Drag {d:0.0} N [{lo:0.0}\u2013{hi:0.0} N]");
        }
        if (c.DragN is { } only)
            return string.Create(CultureInfo.InvariantCulture, $"Drag {only:0.0} N");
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
