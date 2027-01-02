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
    /// <summary>The brief's own taper; null when it states none.</summary>
    public FoilReqConstraint? Taper { get; init; }

    /// <summary>The metric ids whose target is a default that nobody stated. Such a target is shown by name and judges nothing.</summary>
    public IReadOnlyList<string> Defaulted { get; init; } = [];

    /// <summary>The metric ids whose target Workbench inferred. Such a target is shown by name and judges nothing, as a default does.</summary>
    public IReadOnlyList<string> Inferred { get; init; } = [];

    /// <summary>The stated limits of the area. A stated range is judged by its two ends, not by the middle that the plan takes from it.</summary>
    public double? MinAreaCm2 { get; init; }
    public double? MaxAreaCm2 { get; init; }

    /// <summary>What the ends of a stated range say is the person's own, although the document derives them. All else that is inferred is not.</summary>
    private static bool IsInferred(FoilReqTag tag) => tag.Kind == "@inferred"
        && !(tag.Rationale?.StartsWith(StudioBriefExtractor.RangeEnd, StringComparison.Ordinal) ?? false)
        && StudioBriefExtractor.StatedAreaRange(tag) is null;

    public static RevisionGoalTargets FromFoilReq2(FoilReq2Document doc, string sourceLabel = "Active Studio brief")
    {
        ArgumentNullException.ThrowIfNull(doc);
        var baseTargets = FromFoilReq1(doc.ToFoilReq1Document(), sourceLabel);
        double? maxDeflPct = null;
        if (doc.Stiffness?.MaxTipDeflection is { Quantity: { Unit: "%" } q })
            maxDeflPct = q.Value;
        var taper = doc.FindConstraint("taper") is { Quantity: not null } stated ? stated : null;
        return baseTargets with
        {
            MaxTipDeflectionPercent = maxDeflPct,
            Taper = taper,
            Defaulted = [.. baseTargets.Defaulted,
                .. taper is { Tag.Kind: FoilReqTag.Defaulted } ? new[] { "taper" } : [],
                .. doc.Stiffness?.MaxTipDeflection is { Tag.Kind: FoilReqTag.Defaulted } ? new[] { "spar_deflection" } : []],
            Inferred = [.. baseTargets.Inferred,
                .. taper is not null && IsInferred(taper.Tag) ? new[] { "taper" } : [],
                .. doc.Stiffness?.MaxTipDeflection is { } bend && IsInferred(bend.Tag) ? new[] { "spar_deflection" } : []]
        };
    }

    public static RevisionGoalTargets FromFoilReq1(FoilReqDocument doc, string sourceLabel = "Active design brief")
    {
        ArgumentNullException.ThrowIfNull(doc);
        double? maxSpanMm = doc.FindConstraint("max_span")?.Quantity is { } ms && ms.TryToMeters(out double msM) ? Math.Round(msM * 1000.0, 6) : null;
        double? minSpanMm = doc.FindConstraint("min_span")?.Quantity is { } mns && mns.TryToMeters(out double mnsM) ? Math.Round(mnsM * 1000.0, 6) : null;
        var area = doc.FindConstraint("target_area");
        double? targetArea = area?.Quantity is { } ta && ta.TryToSquareMeters(out double taM2) ? Math.Round(taM2 * 1e4, 6) : null;
        var areaRange = area is null ? null : StudioBriefExtractor.StatedAreaRange(area.Tag);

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
        var defaulted = new List<string>();
        var inferred = new List<string>();
        void NoteDefault(string metricId, IEnumerable<FoilReqTag> tags)
        {
            defaulted.Remove(metricId);
            inferred.Remove(metricId);
            if (!tags.Any() || tags.Any(t => t.Kind != FoilReqTag.Defaulted && !IsInferred(t))) return;
            (tags.Any(IsInferred) ? inferred : defaulted).Add(metricId);
        }
        IEnumerable<FoilReqTag> TagsOf(params string[] keys) => doc.Envelope.Where(c => keys.Contains(c.Key) && c.Quantity is not null).Select(c => c.Tag);
        NoteDefault("span", TagsOf("max_span", "min_span"));
        NoteDefault("area", TagsOf("target_area"));
        NoteDefault("aspect_ratio", TagsOf("target_ar"));
        foreach (var obj in doc.Objectives)
        {
            if (obj.Quantity is not { } oq) continue;
            if (obj.Key.Contains("takeoff", StringComparison.OrdinalIgnoreCase) || obj.Key.Contains("stall", StringComparison.OrdinalIgnoreCase))
            {
                if (!oq.TryToKnots(out double kn)) continue;
                maxTakeoffKn = kn;
                NoteDefault("takeoff_kn", [obj.Tag]);
            }
            else if (obj.Key.Contains("top_speed", StringComparison.OrdinalIgnoreCase) ||
                     obj.Key.Contains("cavitation", StringComparison.OrdinalIgnoreCase) ||
                     obj.Key.Contains("vcrit", StringComparison.OrdinalIgnoreCase) ||
                     obj.Key.Contains("drop", StringComparison.OrdinalIgnoreCase))
            {
                if (!oq.TryToKnots(out double kn)) continue;
                minVCritKn = kn;
                NoteDefault("vcrit_kn", [obj.Tag]);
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
            RiderLoadNewtons: loadN,
            SubmergenceMeters: depthM)
        {
            Defaulted = defaulted, Inferred = inferred,
            MinAreaCm2 = areaRange?.LowCm2 ?? (area?.Comparator is ">=" or ">" ? targetArea : null),
            MaxAreaCm2 = areaRange?.HighCm2 ?? (area?.Comparator is "<=" or "<" ? targetArea : null)
        };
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
    /// <summary>Why there is no <see cref="CruiseGlideLd"/>, where the reason is known.</summary>
    public string? CruiseGlideNotAssessed { get; init; }

    /// <summary>In place of <see cref="CavitationVCritKnots"/>: a critical speed that decides nothing, with the reason.</summary>
    public string? VCritNotAssessed { get; init; }

    /// <summary>In place of <see cref="TakeoffSpeedKnots"/>, the lowest speed of the lift method: why it is not there.</summary>
    public string? LowestSpeedNotComputed { get; init; }

    private static readonly double[] QuickChordGrid = [0.0, 0.25, 0.5, 0.75, 1.0];

    /// <summary>The snapshot of a source. The lowest speed comes from the caller, who takes it from the one function of the analysis.</summary>
    public static RevisionSnapshotInput FromFoilBytes(
        byte[] foilDslBytes,
        string revisionLabel,
        string provenanceNote = "Tier 0 Geometry",
        double? lowestSpeedKnots = null,
        double? cruiseGlideLd = null,
        double? cruiseSpeedKnots = null,
        double? minCp = null,
        double? cavitationVCritKnots = null,
        double? cavitationMargin = null,
        double? pitchMomentCm = null,
        double? tipDeflectionPercent = null)
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        var estimates = WingEstimates.From(foilDslBytes, "scorecard", 0);
        double spanMm = estimates.SpanMeters * 1000.0;
        double areaCm2 = estimates.AreaSquareMeters * 1e4;
        double rootChordMm = estimates.RootChordMeters * 1000.0;
        // A taper is the tip chord before its corners are rounded, over the root chord, here as on the card of a wing and in its limits.
        double tipChordMm = estimates.TipChordBeforeRoundingMeters * 1000.0;

        var sampled = Placement.Sections(foilDslBytes, [0.0, 0.35, 1.0], QuickChordGrid, CancellationToken.None);
        double rootTcPct = sampled[0].Thickness.Count > 0 ? sampled[0].Thickness.Max() * 100.0 : 10.0;
        double washoutDeg = sampled[^1].Frame.TwistDegrees - sampled[0].Frame.TwistDegrees;
        double archSpanMm = Math.Max(Math.Abs(sampled[1].Frame.ElevationMeters - sampled[0].Frame.ElevationMeters),
                                     Math.Abs(sampled[^1].Frame.ElevationMeters - sampled[1].Frame.ElevationMeters)) * 1000.0;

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
            TakeoffSpeedKnots: lowestSpeedKnots,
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
    IReadOnlyList<RevisionMetricCell> Cells);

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
    public const string NoTarget = "No target stated"; // COPY-2400
    public const string LowestSpeedNotice = "The lowest speed is computed: from there the wing carries the load inside every limit of the lift method. Stall is not modelled; the real lowest speed may be higher."; // COPY-2401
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
            classify: v => ClassifyRange(v, targets.MinSpanMm, targets.MaxSpanMm, toleranceFrac: 0.02)));

        // 2. Projected area
        rows.Add(BuildRow(
            metricId: "area",
            label: "Projected area",
            explainTopicId: "cad.projected-area",
            targetDisplay: targets.MinAreaCm2 is not null || targets.MaxAreaCm2 is not null ? FormatBound(targets.MinAreaCm2, targets.MaxAreaCm2, null, "0", "cm2")
                : targets.TargetAreaCm2 is { } ta ? $"~ {Fmt(ta, "0")} cm2 (+/-6%)" : "Recorded",
            revisions: revisions,
            valueOf: r => r.AreaCm2,
            formatValue: v => $"{Fmt(v, "0.0")} cm2",
            formatDelta: d => $"{Signed(d, "0.0")} cm2",
            classify: v => targets.MinAreaCm2 is not null || targets.MaxAreaCm2 is not null ? ClassifyRange(v, targets.MinAreaCm2, targets.MaxAreaCm2, toleranceFrac: 0.02)
                : targets.TargetAreaCm2 is { } tgt
                ? ClassifyTarget(v, tgt, metFrac: 0.06, tightFrac: 0.12)
                : GoalSatisfactionKind.Informational));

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
            classify: v => ClassifyRange(v, targets.MinAspectRatio, targets.MaxAspectRatio, toleranceFrac: 0.03)));

        // 4. Taper & root thickness
        rows.Add(BuildRow(
            metricId: "taper",
            label: "Taper ratio (c_tip / c_root, before the tip is rounded)",
            explainTopicId: "cad.taper-ratio",
            targetDisplay: targets.Taper is not { Quantity: { } taper } ? NoTarget
                : targets.Taper.Comparator is "<=" or "<" ? $"<= {Fmt(taper.Value, "0.00")}"
                : targets.Taper.Comparator is ">=" or ">" ? $">= {Fmt(taper.Value, "0.00")}"
                : $"~ {Fmt(taper.Value, "0.00")} (+/-6%)", // COPY-2407
            revisions: revisions,
            valueOf: r => r.RootChordMm > 1e-6 ? r.TipChordMm / r.RootChordMm : 1.0,
            formatValue: v => Fmt(v, "0.00"),
            formatDelta: d => Signed(d, "0.00"),
            classify: v => targets.Taper is not { Quantity: { } taper } ? GoalSatisfactionKind.Informational
                : targets.Taper.Comparator is "<=" or "<" ? ClassifyRange(v, null, taper.Value, toleranceFrac: 0.06)
                : targets.Taper.Comparator is ">=" or ">" ? ClassifyRange(v, taper.Value, null, toleranceFrac: 0.06)
                : ClassifyTarget(v, taper.Value, metFrac: 0.06, tightFrac: 0.12)));

        // 5. Cruise wing-only L/D
        if (revisions.Any(r => r.CruiseGlideLd.HasValue || r.CruiseGlideNotAssessed is not null) || targets.MinCruiseGlideLd.HasValue)
        {
            rows.Add(BuildOptionalRow(
                metricId: "cruise_ld",
                label: "Wing-only cruise L/D",
                explainTopicId: "hydro.glide-ratio-ld",
                targetDisplay: targets.MinCruiseGlideLd is { } minLd ? $">= {Fmt(minLd, "0.0")}" : NoTarget,
                revisions: revisions,
                valueOf: r => r.CruiseGlideLd,
                formatValue: v => Fmt(v, "0.0"),
                formatDelta: d => $"{Signed(d, "0.0")}",
                classify: v => targets.MinCruiseGlideLd is { } minLd
                    ? (v >= minLd ? GoalSatisfactionKind.Met : v >= minLd * 0.93 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap)
                    : GoalSatisfactionKind.Informational,
                missing: r => r.CruiseGlideNotAssessed));
        }

        // 6. The lowest speed that carries the load inside the lift method (Ruling 438, AW-04)
        if (revisions.Any(r => r.TakeoffSpeedKnots.HasValue || r.LowestSpeedNotComputed is not null) || targets.MaxTakeoffKnots.HasValue)
        {
            rows.Add(BuildOptionalRow(
                metricId: "takeoff_kn",
                label: $"Lowest speed{(targets.RiderLoadNewtons is { } load ? $" (load {Fmt(load, "0")} N)" : "")}", // COPY-2401
                explainTopicId: "setup.takeoff-stall-speed",
                targetDisplay: targets.MaxTakeoffKnots is { } tk ? $"<= {Fmt(tk, "0.0")} kn" : NoTarget, // COPY-2402
                revisions: revisions,
                valueOf: r => r.TakeoffSpeedKnots,
                formatValue: v => $"{Fmt(v, "0.0")} kn",
                formatDelta: d => $"{Signed(d, "0.0")} kn",
                classify: v => targets.MaxTakeoffKnots is { } tk
                    ? (v <= tk - 0.5 ? GoalSatisfactionKind.Met : v <= tk ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap)   // as the verdict says it
                    : GoalSatisfactionKind.Informational,
                missing: r => r.LowestSpeedNotComputed));
        }

        // 7. Cavitation onset V_crit
        if (revisions.Any(r => r.CavitationVCritKnots.HasValue || r.VCritNotAssessed is not null) || targets.MinVCritKnots.HasValue)
        {
            rows.Add(BuildOptionalRow(
                metricId: "vcrit_kn",
                label: "Cavitation ceiling (V_crit)",
                explainTopicId: "hydro.critical-speed-vcrit",
                targetDisplay: targets.MinVCritKnots is { } vc ? $">= {Fmt(vc, "0.0")} kn" : NoTarget,
                revisions: revisions,
                valueOf: r => r.CavitationVCritKnots,
                formatValue: v => $"{Fmt(v, "0.0")} kn",
                formatDelta: d => $"{Signed(d, "0.0")} kn",
                classify: v => targets.MinVCritKnots is { } vc
                    ? (v >= vc ? GoalSatisfactionKind.Met : v >= vc * 0.94 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap)
                    : GoalSatisfactionKind.Informational,
                missing: r => r.VCritNotAssessed));
        }

        // 8. Pitching moment trim |Cm|
        if (revisions.Any(r => r.PitchMomentCm.HasValue))
        {
            rows.Add(BuildOptionalRow(
                metricId: "pitch_cm",
                label: "Pitching moment (Cm)",
                explainTopicId: "hydro.pitching-moment",
                targetDisplay: targets.MaxAbsPitchCm is { } cm ? $"|Cm| <= {Fmt(cm, "0.00")}" : NoTarget,
                revisions: revisions,
                valueOf: r => r.PitchMomentCm,
                formatValue: v => Fmt(v, "0.000"),
                formatDelta: d => Signed(d, "0.000"),
                classify: v => targets.MaxAbsPitchCm is not { } maxCm ? GoalSatisfactionKind.Informational
                    : Math.Abs(v) <= maxCm
                    ? GoalSatisfactionKind.Met
                    : Math.Abs(v) <= maxCm * 1.25 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap));
        }

        // 9. Spar tip deflection
        if (revisions.Any(r => r.TipDeflectionPercent.HasValue) || targets.MaxTipDeflectionPercent.HasValue)
        {
            rows.Add(BuildOptionalRow(
                metricId: "spar_deflection",
                label: "Spar tip deflection (sizing)",
                explainTopicId: "struct.cantilever-deflection",
                targetDisplay: targets.MaxTipDeflectionPercent is { } limit ? $"<= {Fmt(limit, "0.0")} % half-span" : NoTarget,
                revisions: revisions,
                valueOf: r => r.TipDeflectionPercent,
                formatValue: v => $"{Fmt(v, "0.00")} %",
                formatDelta: d => $"{Signed(d, "0.00")} %",
                classify: v => targets.MaxTipDeflectionPercent is { } maxDefl
                    ? (v <= maxDefl ? GoalSatisfactionKind.Met : v <= maxDefl * 1.15 ? GoalSatisfactionKind.TightMargin : GoalSatisfactionKind.Gap)
                    : GoalSatisfactionKind.Informational));
        }

        for (int i = 0; i < rows.Count; i++)
            if ((targets.Defaulted.Contains(rows[i].MetricId) ? " (default)" : targets.Inferred.Contains(rows[i].MetricId) ? " (inferred)" : null) is { } nobodys) // COPY-2408, COPY-2353
                rows[i] = rows[i] with
                {
                    TargetDisplay = rows[i].TargetDisplay + nobodys,
                    Cells = [.. rows[i].Cells.Select(c => c with { Status = GoalSatisfactionKind.Informational })]
                };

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

        // Prefer the latest revision on ties so evolutionary refinement (r1 -> r2 -> r3) highlights the refined revision cleanly.
        int topMet = labels.Max(l => metCounts[l]);
        int minGapAtTopMet = labels.Where(l => metCounts[l] == topMet).Min(l => gapCounts[l]);
        string topLabel = labels.Last(l => metCounts[l] == topMet && gapCounts[l] == minGapAtTopMet);

        var summary = new StringBuilder();
        summary.Append($"Compared {string.Join(" vs ", labels)} against {targets.GoalSourceLabel}: ");
        summary.Append(activeScoredRows == 0
            ? "No revision is ranked, because no row has a stated target." // COPY-2403
            : $"{topLabel} is top-ranked ({metCounts[topLabel]} of {activeScoredRows} active targets met, {gapCounts[topLabel]} gap(s)).");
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
            RequirementScorecard.VentilationNotice,
            .. revisions.Any(r => r.TakeoffSpeedKnots.HasValue) ? new[] { LowestSpeedNotice } : []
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
        Func<double, GoalSatisfactionKind> classify)
    {
        double baseVal = valueOf(revisions[0]);
        var cells = new List<RevisionMetricCell>(revisions.Count);

        for (int i = 0; i < revisions.Count; i++)
        {
            double v = valueOf(revisions[i]);
            string? delta = i == 0 ? null : formatDelta(v - baseVal);
            var status = classify(v);
            cells.Add(new RevisionMetricCell(revisions[i].RevisionLabel, formatValue(v), delta, status));
        }

        return new RevisionGoalRow(metricId, label, explainTopicId, targetDisplay, cells);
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
        Func<RevisionSnapshotInput, string?>? missing = null)
    {
        double? baseVal = valueOf(revisions[0]);
        var cells = new List<RevisionMetricCell>(revisions.Count);

        for (int i = 0; i < revisions.Count; i++)
        {
            if (valueOf(revisions[i]) is { } v)
            {
                string? delta = i == 0 || baseVal is null ? null : formatDelta(v - baseVal.Value);
                cells.Add(new RevisionMetricCell(revisions[i].RevisionLabel, formatValue(v), delta, classify(v)));
            }
            else
            {
                cells.Add(new RevisionMetricCell(revisions[i].RevisionLabel, missing?.Invoke(revisions[i]) ?? "Not evaluated", null, GoalSatisfactionKind.Informational));
            }
        }

        return new RevisionGoalRow(metricId, label, explainTopicId, targetDisplay, cells);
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
