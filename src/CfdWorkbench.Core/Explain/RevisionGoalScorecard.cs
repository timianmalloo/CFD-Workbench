using System.Globalization;
using System.Text;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Core.Explain;

/// <summary>Goal compliance classification for one revision on one brief/setup metric.</summary>
public enum GoalSatisfactionKind
{
    Met,
    TightMargin,
    Gap,
    Informational
}

/// <summary>
/// Normalized quantitative brief/setup targets extracted from <see cref="FoilReq2Document"/>,
/// <see cref="FoilReqDocument"/>, or <see cref="GoalStateVersion"/> so 2, 3, or N revisions can be
/// scored consistently across Studio, AI Notebook, and Analysis Compare.
/// </summary>
public sealed record RevisionGoalTargets(
    string GoalSourceLabel,
    double? MaxSpanMm = null,
    double? MinSpanMm = null,
    double? TargetAreaCm2 = null,
    double? MinAspectRatio = null,
    double? MaxAspectRatio = null,
    double? TargetAspectRatio = null,
    double? MaxTakeoffKnots = null,
    double? MinVCritKnots = null,
    double? MinCavitationMargin = null,
    double? MinCruiseGlideLd = null,
    double? MaxTipDeflectionPercent = null,
    double? MaxAbsPitchCm = null,
    double? RiderLoadNewtons = null,
    double? SubmergenceMeters = null)
{
    public static RevisionGoalTargets FromFoilReq2(FoilReq2Document doc, string sourceLabel = "Active Studio brief")
    {
        ArgumentNullException.ThrowIfNull(doc);
        var baseTargets = FromFoilReq1(doc.ToFoilReq1Document(), sourceLabel);
        double? maxDeflPct = null;
        if (doc.Stiffness?.MaxTipDeflection is { Quantity: { Unit: "%" } q })
            maxDeflPct = q.Value;
        return baseTargets with { MaxTipDeflectionPercent = maxDeflPct ?? baseTargets.MaxTipDeflectionPercent };
    }

    public static RevisionGoalTargets FromFoilReq1(FoilReqDocument doc, string sourceLabel = "Active design brief")
    {
        ArgumentNullException.ThrowIfNull(doc);
        double? maxSpanMm = doc.FindConstraint("max_span")?.Quantity is { } ms && ms.TryToMeters(out double msM) ? Math.Round(msM * 1000.0, 6) : null;
        double? minSpanMm = doc.FindConstraint("min_span")?.Quantity is { } mns && mns.TryToMeters(out double mnsM) ? Math.Round(mnsM * 1000.0, 6) : null;
        double? targetArea = doc.FindConstraint("target_area")?.Quantity is { } ta && ta.TryToSquareMeters(out double taM2) ? Math.Round(taM2 * 1e4, 6) : null;

        double? targetAr = null;
        double? minAr = null;
        double? maxAr = null;
        foreach (var c in doc.Envelope.Where(e => string.Equals(e.Key, "target_ar", StringComparison.Ordinal) && e.Quantity is not null))
        {
            double v = c.Quantity!.Value;
            if (c.Comparator is ">=" or ">") minAr = v;
            else if (c.Comparator is "<=" or "<") maxAr = v;
            else targetAr = v;
        }
        if (targetAr is not null && minAr is null && maxAr is null)
        {
            minAr = targetAr.Value * 0.92;
            maxAr = targetAr.Value * 1.08;
        }

        double? maxTakeoffKn = null;
        double? minVCritKn = null;
        foreach (var obj in doc.Objectives)
        {
            if (obj.Quantity is not { } oq) continue;
            if (obj.Key.Contains("takeoff", StringComparison.OrdinalIgnoreCase) || obj.Key.Contains("stall", StringComparison.OrdinalIgnoreCase))
            {
                if (oq.TryToKnots(out double kn)) maxTakeoffKn = kn;
            }
            else if (obj.Key.Contains("top_speed", StringComparison.OrdinalIgnoreCase) ||
                     obj.Key.Contains("cavitation", StringComparison.OrdinalIgnoreCase) ||
                     obj.Key.Contains("vcrit", StringComparison.OrdinalIgnoreCase) ||
                     obj.Key.Contains("drop", StringComparison.OrdinalIgnoreCase))
            {
                if (oq.TryToKnots(out double kn)) minVCritKn = kn;
            }
        }

        double totalKg = 0.0;
        foreach (var rf in doc.Rider.Fields)
        {
            if (rf.Quantity.TryToKg(out double kg))
                totalKg += kg;
        }
        double? loadN = totalKg > 1.0 ? totalKg * GoalStateVersion.StandardGravity : null;
        double? depthM = !doc.Water.IsDepthUnset && doc.Water.DepthRef is { } dr && dr.TryToMeters(out double dm) ? dm : null;

        return new RevisionGoalTargets(
            GoalSourceLabel: sourceLabel,
            MaxSpanMm: maxSpanMm,
            MinSpanMm: minSpanMm,
            TargetAreaCm2: targetArea,
            MinAspectRatio: minAr,
            MaxAspectRatio: maxAr,
            TargetAspectRatio: targetAr,
            MaxTakeoffKnots: maxTakeoffKn,
            MinVCritKnots: minVCritKn,
            MinCavitationMargin: 1.15,
            MaxAbsPitchCm: 0.08,
            RiderLoadNewtons: loadN,
            SubmergenceMeters: depthM);
    }

    public static RevisionGoalTargets FromGoalState(GoalStateVersion goal, string sourceLabel = "Active Setup goal state")
    {
        ArgumentNullException.ThrowIfNull(goal);
        var st = goal.SoftTargets;
        double? targetAr = st.TargetAspectRatio?.Value;
        double? takeoffKn = goal.SpeedBand.TakeoffMaxMps > 0 ? goal.SpeedBand.TakeoffMaxMps / DisciplinePresets.KnotsToMps : null;
        double? topKn = goal.SpeedBand.TopMaxMps > 0 ? goal.SpeedBand.TopMaxMps / DisciplinePresets.KnotsToMps : null;
        double? depthM = goal.DepthBand is { } db ? 0.5 * (db.MinMeters + db.MaxMeters) : null;

        return new RevisionGoalTargets(
            GoalSourceLabel: sourceLabel,
            MaxSpanMm: st.MaxSpanMeters is { } ms ? ms.Value * 1000.0 : null,
            TargetAreaCm2: st.TargetAreaSquareMeters is { } ta ? ta.Value * 1e4 : null,
            MinAspectRatio: targetAr is { } arMin ? arMin * 0.92 : null,
            MaxAspectRatio: targetAr is { } arMax ? arMax * 1.08 : null,
            TargetAspectRatio: targetAr,
            MaxTakeoffKnots: takeoffKn,
            MinVCritKnots: topKn,
            MinCavitationMargin: 1.15,
            MaxAbsPitchCm: 0.08,
            RiderLoadNewtons: goal.FrontWingLoadN > 0 ? goal.FrontWingLoadN : goal.SystemWeightN,
            SubmergenceMeters: depthM);
    }
}

/// <summary>Measured geometry + physics snapshot for one revision column (<c>r1</c>, <c>r2</c>, <c>r3</c>, ...).</summary>
public sealed record RevisionSnapshotInput(
    string RevisionLabel,
    string ProvenanceNote,
    double SpanMm,
    double AreaCm2,
    double AspectRatio,
    double RootChordMm,
    double TipChordMm,
    double RootThicknessPercent,
    double AnhedralOrArchMm = 0.0,
    double WashoutDeg = 0.0,
    double? CruiseGlideLd = null,
    double? CruiseSpeedKnots = null,
    double? TakeoffSpeedKnots = null,
    double? MinCp = null,
    double? CavitationVCritKnots = null,
    double? CavitationMargin = null,
    double? PitchMomentCm = null,
    double? TipDeflectionPercent = null)
{
    private static readonly double[] QuickChordGrid = [0.0, 0.25, 0.5, 0.75, 1.0];

    public static RevisionSnapshotInput FromFoilBytes(
        byte[] foilDslBytes,
        string revisionLabel,
        string provenanceNote = "Tier 0 Geometry",
        double? riderLoadNewtons = null,
        double waterDensityKgM3 = 1024.0,
        double? cruiseGlideLd = null,
        double? cruiseSpeedKnots = null,
        double? takeoffSpeedKnots = null,
        double? minCp = null,
        double? cavitationVCritKnots = null,
        double? cavitationMargin = null,
        double? pitchMomentCm = null,
        double? tipDeflectionPercent = null)
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        var estimates = WingEstimates.From(foilDslBytes, "scorecard", 0);
        var tipState = TipCornerState.Of(foilDslBytes);
        double spanMm = estimates.SpanMeters * 1000.0;
        double areaCm2 = estimates.AreaSquareMeters * 1e4;
        double rootChordMm = estimates.RootChordMeters * 1000.0;
        double tipChordMm = (tipState?.FlatTipEdgeMeters ?? estimates.TipChordMeters) * 1000.0;

        var sampled = Placement.Sections(foilDslBytes, [0.0, 0.35, 1.0], QuickChordGrid, CancellationToken.None);
        double rootTcPct = sampled[0].Thickness.Count > 0 ? sampled[0].Thickness.Max() * 100.0 : 10.0;
        double washoutDeg = sampled[^1].Frame.TwistDegrees - sampled[0].Frame.TwistDegrees;
        double archSpanMm = Math.Max(Math.Abs(sampled[1].Frame.ElevationMeters - sampled[0].Frame.ElevationMeters),
                                     Math.Abs(sampled[^1].Frame.ElevationMeters - sampled[1].Frame.ElevationMeters)) * 1000.0;

        double? estTakeoffKn = takeoffSpeedKnots;
        if (estTakeoffKn is null && riderLoadNewtons is > 10.0 && estimates.AreaSquareMeters > 1e-4)
        {
            const double ReferenceClMax = 0.88;
            double vMps = Math.Sqrt((2.0 * riderLoadNewtons.Value) / (waterDensityKgM3 * estimates.AreaSquareMeters * ReferenceClMax));
            estTakeoffKn = vMps / DisciplinePresets.KnotsToMps;
        }

        return new RevisionSnapshotInput(
            RevisionLabel: revisionLabel,
            ProvenanceNote: provenanceNote,
            SpanMm: spanMm,
            AreaCm2: areaCm2,
            AspectRatio: estimates.AspectRatio,
            RootChordMm: rootChordMm,
            TipChordMm: tipChordMm,
            RootThicknessPercent: rootTcPct,
            AnhedralOrArchMm: archSpanMm,
            WashoutDeg: washoutDeg,
            CruiseGlideLd: cruiseGlideLd,
            CruiseSpeedKnots: cruiseSpeedKnots,
            TakeoffSpeedKnots: estTakeoffKn,
            MinCp: minCp,
            CavitationVCritKnots: cavitationVCritKnots,
            CavitationMargin: cavitationMargin,
            PitchMomentCm: pitchMomentCm,
            TipDeflectionPercent: tipDeflectionPercent);
    }
}

public sealed record RevisionMetricCell(
    string RevisionLabel,
    string FormattedValue,
    string? DeltaVsFirstDisplay,
    GoalSatisfactionKind Status);

public sealed record RevisionGoalRow(
    string MetricId,
    string Label,
    string ExplainTopicId,
    string TargetDisplay,
    IReadOnlyList<RevisionMetricCell> Cells,
    string LeadingRevisionLabel);

public sealed record RevisionGoalScorecardReport(
    string GoalSourceLabel,
    IReadOnlyList<string> RevisionLabels,
    IReadOnlyList<RevisionGoalRow> Rows,
    IReadOnlyDictionary<string, int> MetCountsByRevision,
    IReadOnlyDictionary<string, int> GapCountsByRevision,
    string PlainEnglishSummary,
    IReadOnlyList<string> MandatoryNotices);

/// <summary>
/// Pure zero-I/O multi-revision vs original-prompt-goal comparator (<c>r1 vs r2 vs r3...</c>).
/// Obeys DM7 (derived on read, never stored) and LAB copy discipline.
/// </summary>
public static class RevisionGoalScorecard
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static RevisionGoalScorecardReport Compare(
        RevisionGoalTargets targets,
        IReadOnlyList<RevisionSnapshotInput> revisions)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(revisions);
        if (revisions.Count == 0)
            throw new ArgumentException("At least one revision snapshot is required.", nameof(revisions));

        var labels = revisions.Select(r => r.RevisionLabel).ToArray();
        var rows = new List<RevisionGoalRow>();
        var first = revisions[0];

        // 1. Span
        rows.Add(BuildRow(
            metricId: "span",
            label: "Wingspan",
            explainTopicId: "cad.span",
            targetDisplay: FormatBound(targets.MinSpanMm, targets.MaxSpanMm, null, "0", "mm"),
            revisions: revisions,
            valueOf: r => r.SpanMm,
            formatValue: v => $"{Fmt(v, "0")} mm",
            formatDelta: d => $"{Signed(d, "0")} mm",
            classify: v => ClassifyRange(v, targets.MinSpanMm, targets.MaxSpanMm, toleranceFrac: 0.02),
            rankScore: v => ScoreRange(v, targets.MinSpanMm, targets.MaxSpanMm, null)));

        // 2. Projected area
        rows.Add(BuildRow(
            metricId: "area",
            label: "Projected area",
            explainTopicId: "cad.projected-area",
            targetDisplay: targets.TargetAreaCm2 is { } ta ? $"~ {Fmt(ta, "0")} cm2 (+/-6%)" : "Recorded",
            revisions: revisions,
            valueOf: r => r.AreaCm2,
            formatValue: v => $"{Fmt(v, "0.0")} cm2",
            formatDelta: d => $"{Signed(d, "0.0")} cm2",
            classify: v => targets.TargetAreaCm2 is { } tgt
                ? ClassifyTarget(v, tgt, metFrac: 0.06, tightFrac: 0.12)
                : GoalSatisfactionKind.Informational,
            rankScore: v => targets.TargetAreaCm2 is { } tgt ? -Math.Abs(v - tgt) : v));

        // 3. Aspect ratio
        rows.Add(BuildRow(
            metricId: "aspect_ratio",
            label: "Aspect ratio",
            explainTopicId: "cad.aspect-ratio",
            targetDisplay: FormatBound(targets.MinAspectRatio, targets.MaxAspectRatio, targets.TargetAspectRatio, "0.00", ""),
            revisions: revisions,
            valueOf: r => r.AspectRatio,
            formatValue: v => Fmt(v, "0.00"),
            formatDelta: d => Signed(d, "0.00"),
            classify: v => ClassifyRange(v, targets.MinAspectRatio, targets.MaxAspectRatio, toleranceFrac: 0.03),
            rankScore: v => ScoreRange(v, targets.MinAspectRatio, targets.MaxAspectRatio, targets.TargetAspectRatio)));

        // 4. Taper & root thickness
        rows.Add(BuildRow(
            metricId: "taper",
            label: "Taper ratio (c_tip / c_root)",
            explainTopicId: "cad.taper-ratio",
            targetDisplay: "0.32 .. 0.65",
            revisions: revisions,
            valueOf: r => r.RootChordMm > 1e-6 ? r.TipChordMm / r.RootChordMm : 1.0,
            formatValue: v => Fmt(v, "0.00"),
            formatDelta: d => Signed(d, "0.00"),
            classify: v => ClassifyRange(v, 0.32, 0.65, toleranceFrac: 0.08),
            rankScore: v => -Math.Abs(v - 0.44)));

        // 5. Cruise wing-only L/D
        if (revisions.Any(r => r.CruiseGlideLd.HasValue) || targets.MinCruiseGlideLd.HasValue)
        {
            rows.Add(BuildOptionalRow(
                metricId: "cruise_ld",
                label: "Wing-only cruise L/D",
                explainTopicId: "hydro.glide-ratio-ld",
                targetDisplay: targets.MinCruiseGlideLd is { } minLd ? $">= {Fmt(minLd, "0.0")}" : "Higher glide",
                revisions: revisions,
                valueOf: r => r.CruiseGlideLd,
                formatValue: v => Fmt(v, "0.0"),
                formatDelta: d => $"{Signed(d, "0.0")}",
                classify: v => targets.MinCruiseGlideLd is { } minLd
                    ? (v >= minLd ? GoalSatisfactionKind.Met : v >= minLd * 0.93 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap)
                    : GoalSatisfactionKind.Met,
                rankScore: v => v));
        }

        // 6. Takeoff speed estimate
        if (revisions.Any(r => r.TakeoffSpeedKnots.HasValue) || targets.MaxTakeoffKnots.HasValue)
        {
            rows.Add(BuildOptionalRow(
                metricId: "takeoff_kn",
                label: "Takeoff speed estimate",
                explainTopicId: "setup.takeoff-stall-speed",
                targetDisplay: targets.MaxTakeoffKnots is { } tk ? $"<= {Fmt(tk, "0.0")} kn (with pump)" : "Recorded",
                revisions: revisions,
                valueOf: r => r.TakeoffSpeedKnots,
                formatValue: v => $"{Fmt(v, "0.0")} kn",
                formatDelta: d => $"{Signed(d, "0.0")} kn",
                classify: v => targets.MaxTakeoffKnots is { } tk
                    ? (v <= tk * 1.18 ? GoalSatisfactionKind.Met : v <= tk * 1.38 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap)
                    : GoalSatisfactionKind.Informational,
                rankScore: v => -v));
        }

        // 7. Cavitation onset V_crit
        if (revisions.Any(r => r.CavitationVCritKnots.HasValue) || targets.MinVCritKnots.HasValue)
        {
            rows.Add(BuildOptionalRow(
                metricId: "vcrit_kn",
                label: "Cavitation ceiling (V_crit)",
                explainTopicId: "hydro.critical-speed-vcrit",
                targetDisplay: targets.MinVCritKnots is { } vc ? $">= {Fmt(vc, "0.0")} kn" : ">= top speed",
                revisions: revisions,
                valueOf: r => r.CavitationVCritKnots,
                formatValue: v => $"{Fmt(v, "0.0")} kn",
                formatDelta: d => $"{Signed(d, "0.0")} kn",
                classify: v => targets.MinVCritKnots is { } vc
                    ? (v >= vc ? GoalSatisfactionKind.Met : v >= vc * 0.94 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap)
                    : GoalSatisfactionKind.Informational,
                rankScore: v => v));
        }

        // 8. Pitching moment trim |Cm|
        if (revisions.Any(r => r.PitchMomentCm.HasValue))
        {
            double maxCm = targets.MaxAbsPitchCm ?? 0.08;
            rows.Add(BuildOptionalRow(
                metricId: "pitch_cm",
                label: "Pitching moment (Cm)",
                explainTopicId: "hydro.pitching-moment",
                targetDisplay: $"|Cm| <= {Fmt(maxCm, "0.00")}",
                revisions: revisions,
                valueOf: r => r.PitchMomentCm,
                formatValue: v => Fmt(v, "0.000"),
                formatDelta: d => Signed(d, "0.000"),
                classify: v => Math.Abs(v) <= maxCm
                    ? GoalSatisfactionKind.Met
                    : Math.Abs(v) <= maxCm * 1.25 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap,
                rankScore: v => -Math.Abs(v)));
        }

        // 9. Spar tip deflection
        if (revisions.Any(r => r.TipDeflectionPercent.HasValue) || targets.MaxTipDeflectionPercent.HasValue)
        {
            double maxDefl = targets.MaxTipDeflectionPercent ?? 4.0;
            rows.Add(BuildOptionalRow(
                metricId: "spar_deflection",
                label: "Spar tip deflection (sizing)",
                explainTopicId: "struct.cantilever-deflection",
                targetDisplay: $"<= {Fmt(maxDefl, "0.0")} % half-span",
                revisions: revisions,
                valueOf: r => r.TipDeflectionPercent,
                formatValue: v => $"{Fmt(v, "0.00")} %",
                formatDelta: d => $"{Signed(d, "0.00")} %",
                classify: v => v <= maxDefl
                    ? GoalSatisfactionKind.Met
                    : v <= maxDefl * 1.15 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap,
                rankScore: v => -v));
        }

        var metCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var gapCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string label in labels)
        {
            metCounts[label] = 0;
            gapCounts[label] = 0;
        }
        int activeScoredRows = 0;
        foreach (var row in rows)
        {
            if (row.Cells.Any(c => c.Status != GoalSatisfactionKind.Informational))
                activeScoredRows++;
            foreach (var cell in row.Cells)
            {
                if (cell.Status == GoalSatisfactionKind.Met)
                    metCounts[cell.RevisionLabel]++;
                else if (cell.Status == GoalSatisfactionKind.Gap)
                    gapCounts[cell.RevisionLabel]++;
            }
        }

        string topLabel = labels
            .OrderByDescending(l => metCounts[l])
            .ThenBy(l => gapCounts[l])
            .LastOrDefault() ?? first.RevisionLabel;
        // Prefer the latest revision on ties so evolutionary refinement (r1 -> r2 -> r3) highlights the refined revision cleanly.
        int topMet = labels.Max(l => metCounts[l]);
        int minGapAtTopMet = labels.Where(l => metCounts[l] == topMet).Min(l => gapCounts[l]);
        topLabel = labels.Last(l => metCounts[l] == topMet && gapCounts[l] == minGapAtTopMet);

        var summary = new StringBuilder();
        summary.Append($"Compared {string.Join(" vs ", labels)} against {targets.GoalSourceLabel}: ");
        summary.Append($"{topLabel} is top-ranked ({metCounts[topLabel]} of {Math.Max(1, activeScoredRows)} active targets met, {gapCounts[topLabel]} gap(s)).");
        if (revisions.Count >= 2)
        {
            var latest = revisions[^1];
            double dAr = latest.AspectRatio - first.AspectRatio;
            summary.Append($" From {first.RevisionLabel} to {latest.RevisionLabel}, AR shifted {Signed(dAr, "0.00")}");
            if (first.CruiseGlideLd is { } ld0 && latest.CruiseGlideLd is { } ldN)
                summary.Append($", wing-only L/D shifted {Signed(ldN - ld0, "0.0")}");
            if (first.CavitationVCritKnots is { } vc0 && latest.CavitationVCritKnots is { } vcN)
                summary.Append($", and V_crit shifted {Signed(vcN - vc0, "0.0")} kn");
            summary.Append('.');
        }

        IReadOnlyList<string> notices =
        [
            RequirementScorecard.WingOnlyNotice,
            RequirementScorecard.AttachedFlowNotice,
            RequirementScorecard.VentilationNotice
        ];

        return new RevisionGoalScorecardReport(
            GoalSourceLabel: targets.GoalSourceLabel,
            RevisionLabels: labels,
            Rows: rows,
            MetCountsByRevision: metCounts,
            GapCountsByRevision: gapCounts,
            PlainEnglishSummary: summary.ToString(),
            MandatoryNotices: notices);
    }

    private static RevisionGoalRow BuildRow(
        string metricId,
        string label,
        string explainTopicId,
        string targetDisplay,
        IReadOnlyList<RevisionSnapshotInput> revisions,
        Func<RevisionSnapshotInput, double> valueOf,
        Func<double, string> formatValue,
        Func<double, string> formatDelta,
        Func<double, GoalSatisfactionKind> classify,
        Func<double, double> rankScore)
    {
        double baseVal = valueOf(revisions[0]);
        var cells = new List<RevisionMetricCell>(revisions.Count);
        string leadingLabel = revisions[0].RevisionLabel;
        double leadingScore = double.NegativeInfinity;

        for (int i = 0; i < revisions.Count; i++)
        {
            double v = valueOf(revisions[i]);
            string? delta = i == 0 ? null : formatDelta(v - baseVal);
            var status = classify(v);
            cells.Add(new RevisionMetricCell(revisions[i].RevisionLabel, formatValue(v), delta, status));
            double sc = rankScore(v);
            if (sc >= leadingScore)
            {
                leadingScore = sc;
                leadingLabel = revisions[i].RevisionLabel;
            }
        }

        return new RevisionGoalRow(metricId, label, explainTopicId, targetDisplay, cells, leadingLabel);
    }

    private static RevisionGoalRow BuildOptionalRow(
        string metricId,
        string label,
        string explainTopicId,
        string targetDisplay,
        IReadOnlyList<RevisionSnapshotInput> revisions,
        Func<RevisionSnapshotInput, double?> valueOf,
        Func<double, string> formatValue,
        Func<double, string> formatDelta,
        Func<double, GoalSatisfactionKind> classify,
        Func<double, double> rankScore)
    {
        double? baseVal = valueOf(revisions[0]);
        var cells = new List<RevisionMetricCell>(revisions.Count);
        string leadingLabel = revisions[0].RevisionLabel;
        double leadingScore = double.NegativeInfinity;

        for (int i = 0; i < revisions.Count; i++)
        {
            if (valueOf(revisions[i]) is { } v)
            {
                string? delta = i == 0 || baseVal is null ? null : formatDelta(v - baseVal.Value);
                cells.Add(new RevisionMetricCell(revisions[i].RevisionLabel, formatValue(v), delta, classify(v)));
                double sc = rankScore(v);
                if (sc >= leadingScore)
                {
                    leadingScore = sc;
                    leadingLabel = revisions[i].RevisionLabel;
                }
            }
            else
            {
                cells.Add(new RevisionMetricCell(revisions[i].RevisionLabel, "Not evaluated", null, GoalSatisfactionKind.Informational));
            }
        }

        return new RevisionGoalRow(metricId, label, explainTopicId, targetDisplay, cells, leadingLabel);
    }

    private static GoalSatisfactionKind ClassifyTarget(double value, double target, double metFrac, double tightFrac)
    {
        double rel = Math.Abs(value - target) / Math.Max(1e-6, Math.Abs(target));
        return rel <= metFrac
            ? GoalSatisfactionKind.Met
            : rel <= tightFrac ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap;
    }

    private static GoalSatisfactionKind ClassifyRange(double value, double? min, double? max, double toleranceFrac)
    {
        if (min is null && max is null) return GoalSatisfactionKind.Informational;
        if (min is { } lo)
        {
            if (value < lo * (1.0 - toleranceFrac)) return GoalSatisfactionKind.Gap;
            if (value < lo) return GoalSatisfactionKind.TightMargin;
        }
        if (max is { } hi)
        {
            if (value > hi * (1.0 + toleranceFrac)) return GoalSatisfactionKind.Gap;
            if (value > hi) return GoalSatisfactionKind.TightMargin;
        }
        return GoalSatisfactionKind.Met;
    }

    private static double ScoreRange(double value, double? min, double? max, double? target)
    {
        if (target is { } tgt) return -Math.Abs(value - tgt);
        if (min is { } lo && max is { } hi)
        {
            if (value >= lo && value <= hi) return 0.0;
            return value < lo ? -(lo - value) : -(value - hi);
        }
        if (max is { } onlyHi) return value <= onlyHi ? 0.0 : -(value - onlyHi);
        if (min is { } onlyLo) return value >= onlyLo ? 0.0 : -(onlyLo - value);
        return 0.0;
    }

    private static string FormatBound(double? min, double? max, double? target, string fmt, string unit)
    {
        string suffix = string.IsNullOrEmpty(unit) ? "" : " " + unit;
        if (min is { } lo && max is { } hi) return $"{Fmt(lo, fmt)} .. {Fmt(hi, fmt)}{suffix}";
        if (max is { } onlyHi) return $"<= {Fmt(onlyHi, fmt)}{suffix}";
        if (min is { } onlyLo) return $">= {Fmt(onlyLo, fmt)}{suffix}";
        if (target is { } tgt) return $"~ {Fmt(tgt, fmt)}{suffix}";
        return "Recorded";
    }

    private static string Fmt(double value, string fmt) => value.ToString(fmt, Inv);

    private static string Signed(double value, string fmt) =>
        (value >= 0.0 ? "+" : "") + value.ToString(fmt, Inv);
}
