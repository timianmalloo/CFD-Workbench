using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// Compiles a validated guided <see cref="GeometryEditDraftSpec"/> over the accepted bytes into a <see cref="CadEditPreview"/> with no
/// model call. The candidate bytes are <see cref="AssistantEditPlanner.Plan(byte[], GeometryEditDraftSpec)"/>'s bytes, the ones Apply
/// commits through <see cref="AuthoringSession.CommitAssistantEdit"/> (FR-002, ADR-0002). A refused corner carries the largest radius
/// that fits and a repair draft that applies it (Ruling 311 Q3, "Use &lt;max&gt; mm").
/// </summary>
public static class GuidedAssistantCompiler
{
    // Rounds of the repair fixed point (review M3); each round only tightens the radius, so it ends.
    private const int RepairRounds = 4;
    private static readonly Regex UseRepair = new(@"Use \d+(?:\.\d+)? mm, or keep", RegexOptions.CultureInvariant);

    public static CadEditPreview Preview(byte[] baseBytes, string currentAcceptedId, GeometryEditDraftSpec draft)
    {
        ArgumentNullException.ThrowIfNull(baseBytes);
        ArgumentNullException.ThrowIfNull(draft);
        var before = GuidedEditCompiler.Estimates(baseBytes);
        if (!string.Equals(draft.BaseAcceptedId, currentAcceptedId, StringComparison.Ordinal))
            return Refused(draft, "AI-BASE-DRIFT", "The foil changed after this proposal was made. Nothing changed.", before, drift: true);

        draft = NormalizeGuidedOps(draft);
        draft = CanonicalizePlanformOps(baseBytes, draft);
        var plan = AssistantEditPlanner.Plan(baseBytes, draft);
        var options = HoldOptions(baseBytes, draft);
        if (plan.Refused is { } refused)
        {
            double? limitMm = refused.LimitMeters is { } limit ? Math.Floor(limit * 1e4) / 10.0 : null;
            string? rail = refused.LimitRail ?? (refused.Kind == GeometryEditOpKind.SetTipCornerRadius ? draft.Operations[refused.Index].Rail : null);
            GeometryEditDraftSpec? repair = limitMm is { } mm && rail is not null ? Repair(draft, refused, rail, mm) : null;
            // Review M3: a rail solve's limit is read where the solve stopped, so the repair can still miss the target; its own refusal
            // names a tighter limit on the same rail, tried in turn (a bounded fixed point). Only a repair that plans is offered.
            for (int round = 0; repair is not null && limitMm is { } current && round < RepairRounds; round++)
            {
                var check = AssistantEditPlanner.Plan(baseBytes, repair);
                if (check.Admitted) break;
                double? tighter = check.Refused is { RefusalCode: TipCornerMath.BoundsCode, LimitMeters: { } next } again && (again.LimitRail ?? rail) == rail
                    ? Math.Floor(next * 1e4) / 10.0 : null;
                (limitMm, repair) = tighter is { } t && t < current ? (t, Repair(draft, refused, rail!, t)) : ((double?)null, (GeometryEditDraftSpec?)null);
            }
            if (repair is not null && !AssistantEditPlanner.Plan(baseBytes, repair).Admitted) (limitMm, repair) = (null, null);
            // Re-review finding 4: the limit is read at a geometry that overshoots toward the failing side, so it is safe but can be
            // short of the largest. Bisect up to the shown 0.1 mm between the offer (plans) and the refused radius (does not).
            if (repair is not null && limitMm is { } low && RefusedRadiusMm(baseBytes, draft, refused, rail!) is { } high)
            {
                for (int round = 0; high - low > 0.1 + 1e-9 && round < RepairRounds * 4; round++)
                {
                    double mid = Math.Max(low + 0.1, Math.Floor((low + high) / 2 * 10) / 10);
                    if (AssistantEditPlanner.Plan(baseBytes, Repair(draft, refused, rail!, mid)).Admitted) low = mid; else high = mid;
                }
                (limitMm, repair) = (low, Repair(draft, refused, rail!, low));
            }
            // The message names the repair the card offers, or none.
            string message = UseRepair.Replace(refused.Detail, limitMm is { } use ? $"Use {F(use, "0.0")} mm, or keep" : "Keep", 1);
            return Refused(draft, refused.RefusalCode!, message, before, drift: false, limitMm, repair, options);
        }

        var parsed = FoilSource.Parse(plan.Bytes);
        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified)
            return Refused(draft, assessment.Code, assessment.Reason + " Nothing changed.", before, drift: false, null, null, options);
        var after = GuidedEditCompiler.Estimates(plan.Bytes);
        return new CadEditPreview(draft.ProposalId, draft.BaseAcceptedId, Succeeded: true, BaseDriftDetected: false, AcceptAllowed: true,
            ErrorCode: null, ErrorMessage: null, MaxFeasibleLimitMm: null, RepairDraft: null,
            CandidateSourceBytes: plan.Bytes, CandidateSurfaceHash: parsed.SourceHash, CandidateFoilDslVersion: parsed.Definition?.Version,
            BeforeEstimates: before, AfterEstimates: after,
            ActiveHoldPolicy: draft.Operations.FirstOrDefault(op => op.Kind == GeometryEditOpKind.SetDrivingDimension) is { } dimension
                ? GuidedEditCompiler.EffectivePolicy(dimension) : null,
            HoldPolicyOptions: options, DiffRows: DiffRows(baseBytes, plan.Bytes, before, after, draft), Disclosures: Disclosures(draft),
            Operations: draft.Operations);
    }

    /// <summary>
    /// Canonicalizes multi-operation planform/tip drafts into the 4-stage geometric order
    /// (<c>1: AdjustRailSweep (SweepDeltaDeg != 0) -&gt; 2: SetDrivingDimension / SetChordDimension -&gt;
    /// 3: AdjustRailSweep (pure StraightenFactor) -&gt; 4: SetTipCornerShape / SetTipCornerRadius / SetTipCap</c>)
    /// when every operation is a planform/tip verb and no operation relaxes an already-larger stored corner radius on
    /// <paramref name="baseBytes"/> (preserving <c>RepairDraft</c> corner-relaxation ordering).
    /// </summary>
    private static GeometryEditDraftSpec NormalizeGuidedOps(GeometryEditDraftSpec draft)
    {
        if (!draft.Operations.Any(op => op.Kind == GeometryEditOpKind.AssignProfile && op.Eta is not null && !string.IsNullOrWhiteSpace(op.ProfileId)))
            return draft;

        var normalized = draft.Operations.Select(op =>
            op.Kind == GeometryEditOpKind.AssignProfile && op.Eta is { } eta && !string.IsNullOrWhiteSpace(op.ProfileId)
                ? new GeometryEditOp(
                    GeometryEditOpKind.TuneSectionProfile,
                    null,
                    null,
                    null,
                    null,
                    op.ProfileId,
                    null,
                    null,
                    null,
                    EtaStart: eta,
                    EtaEnd: eta,
                    HoldSpanAndAr: true)
                : op).ToArray();
        return draft with { Operations = normalized };
    }

    private static GeometryEditDraftSpec CanonicalizePlanformOps(byte[] baseBytes, GeometryEditDraftSpec draft)
    {
        if (draft.Operations.Count <= 1 || draft.ProposalId.EndsWith("-repair", StringComparison.Ordinal))
            return draft;

        var baseDef = FoilSource.Parse(baseBytes).Definition;
        if (baseDef is null)
            return draft;

        static bool IsPlanformStageOp(GeometryEditOp op) => op.Kind is
            GeometryEditOpKind.AdjustRailSweep or
            GeometryEditOpKind.SetDrivingDimension or
            GeometryEditOpKind.SetChordDimension or
            GeometryEditOpKind.SetTipCornerRadius or
            GeometryEditOpKind.SetTipCornerShape or
            GeometryEditOpKind.SetTipCap;

        var planformIndices = new List<int>(draft.Operations.Count);
        for (int idx = 0; idx < draft.Operations.Count; idx++)
        {
            var op = draft.Operations[idx];
            if (op.Kind == GeometryEditOpKind.ChannelDelta && op.Channel is "leading" or "trailing")
                return draft;

            if (!IsPlanformStageOp(op))
                continue;

            if (op.Kind == GeometryEditOpKind.SetTipCornerShape &&
                string.Equals(op.CornerShape, "sharp", StringComparison.Ordinal) &&
                !baseDef.Corners.IsSharp)
            {
                return draft;
            }

            if (op.Kind == GeometryEditOpKind.SetTipCornerRadius &&
                !baseDef.Corners.IsSharp && !baseDef.Corners.Round &&
                op.Rail is "leading" or "trailing" &&
                op.RadiusMm is { } nextMm &&
                nextMm < baseDef.Corners.For(op.Rail) * 1000.0 - 1e-6)
            {
                return draft;
            }

            planformIndices.Add(idx);
        }

        if (planformIndices.Count <= 1)
            return draft;

        static int StageOf(GeometryEditOp op) => op.Kind switch
        {
            GeometryEditOpKind.AdjustRailSweep when Math.Abs(op.SweepDeltaDeg ?? 0.0) > 1e-9 => 1,
            GeometryEditOpKind.SetDrivingDimension or GeometryEditOpKind.SetChordDimension => 2,
            GeometryEditOpKind.AdjustRailSweep => 3,
            _ => 4
        };

        var sortedPlanform = planformIndices.Select(i => draft.Operations[i]).OrderBy(StageOf).ToArray();
        var reordered = draft.Operations.ToArray();
        bool changed = false;
        for (int k = 0; k < planformIndices.Count; k++)
        {
            int targetIdx = planformIndices[k];
            if (!ReferenceEquals(sortedPlanform[k], draft.Operations[targetIdx]))
                changed = true;
            reordered[targetIdx] = sortedPlanform[k];
        }

        return changed ? draft with { Operations = reordered } : draft;
    }

    // The radius the refusal turned down, in mm: the refused corner op's own radius, or the stored corner a rail edit broke.
    private static double? RefusedRadiusMm(byte[] baseBytes, GeometryEditDraftSpec draft, AssistantOpOutcome refused, string rail) =>
        refused.Kind == GeometryEditOpKind.SetTipCornerRadius
            ? draft.Operations[refused.Index].RadiusMm
            : FoilSource.Parse(baseBytes).Definition?.Corners.For(rail) * 1000.0;

    // The draft that applies the largest radius that fits: the refused corner op at that radius, or that corner set before a rail edit.
    private static GeometryEditDraftSpec Repair(GeometryEditDraftSpec draft, AssistantOpOutcome refused, string rail, double limitMm)
    {
        var corner = new GeometryEditOp(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: rail, RadiusMm: limitMm);
        var ops = draft.Operations.ToList();
        if (refused.Kind == GeometryEditOpKind.SetTipCornerRadius) ops[refused.Index] = corner;
        else ops.Insert(refused.Index, corner);
        return draft with { ProposalId = draft.ProposalId + "-repair", Operations = ops };
    }

    private static IReadOnlyList<HoldPolicyOptionSummary> HoldOptions(byte[] baseBytes, GeometryEditDraftSpec draft)
    {
        int index = draft.Operations.ToList().FindIndex(op => op.Kind == GeometryEditOpKind.SetDrivingDimension && op.Dimension == DrivingDimension.AspectRatio);
        if (index < 0) return [];
        var summaries = new List<HoldPolicyOptionSummary>(3);
        foreach (var policy in Enum.GetValues<ArHoldPolicy>())
        {
            var ops = draft.Operations.ToList();
            ops[index] = ops[index] with { HoldPolicy = policy };
            var plan = AssistantEditPlanner.Plan(baseBytes, draft with { Operations = ops });
            if (plan.Refused is { } refused)
            {
                summaries.Add(new(policy, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, false, refused.RefusalCode, refused.LimitMeters));
                continue;
            }
            var e = GuidedEditCompiler.Estimates(plan.Bytes);
            summaries.Add(new(policy, e.SpanMeters, e.AreaSquareMeters, e.AspectRatio, e.RootChordMeters,
                GuidedEditCompiler.TipFlatEdgeMeters(plan.Bytes), true, null, null));
        }
        return summaries;
    }

    private static IReadOnlyList<BeforeAfterDiffRow> DiffRows(byte[] baseBytes, byte[] candidate, WingEstimates before, WingEstimates after, GeometryEditDraftSpec draft)
    {
        var stated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in draft.Operations)
        {
            if (op.Kind == GeometryEditOpKind.SetTipCornerRadius) stated.Add(op.Rail == "leading" ? "Leading tip corner" : "Trailing tip corner");
            if (op.Kind == GeometryEditOpKind.SetDrivingDimension)
                stated.Add(op.Dimension switch { DrivingDimension.AspectRatio => "Aspect ratio", DrivingDimension.Span => "Span", _ => "Area" });
            if (op.Kind == GeometryEditOpKind.SetChordDimension)
                stated.Add(op.ChordKind == "root-chord" ? "Root chord" : "Tip chord (flat edge)");
        }
        var oldDefinition = FoilSource.Parse(baseBytes).Definition!;
        var newDefinition = FoilSource.Parse(candidate).Definition!;
        var rows = new List<BeforeAfterDiffRow>();
        void Row(string field, string beforeText, string afterText, string? unit) =>
            rows.Add(new(field, beforeText, afterText, unit,
                stated.Contains(field) ? GuidedDiffBadge.Stated : beforeText == afterText ? GuidedDiffBadge.Preserved : GuidedDiffBadge.Derived));
        Row("FoilDSL", oldDefinition.Version, newDefinition.Version, null);
        Row("Span", F(before.SpanMeters * 1000, "0.0"), F(after.SpanMeters * 1000, "0.0"), "mm");
        Row("Area", F(before.AreaSquareMeters * 1e4, "0.0"), F(after.AreaSquareMeters * 1e4, "0.0"), "cm²");
        Row("Aspect ratio", F(before.AspectRatio, "0.00"), F(after.AspectRatio, "0.00"), null);
        Row("Root chord", F(before.RootChordMeters * 1000, "0.0"), F(after.RootChordMeters * 1000, "0.0"), "mm");
        Row("Tip chord (flat edge)", F(GuidedEditCompiler.TipFlatEdgeMeters(baseBytes) * 1000, "0.0"), F(GuidedEditCompiler.TipFlatEdgeMeters(candidate) * 1000, "0.0"), "mm");
        Row("Leading tip corner", F(oldDefinition.Corners.Leading * 1000, "0.0"), F(newDefinition.Corners.Leading * 1000, "0.0"), "mm");
        Row("Trailing tip corner", F(oldDefinition.Corners.Trailing * 1000, "0.0"), F(newDefinition.Corners.Trailing * 1000, "0.0"), "mm");
        // Review M5: a chord scale about the root leading edge changes the quarter-chord sweep of a swept foil; the row shows it.
        Row("Quarter-chord sweep", F(GuidedEditCompiler.QuarterChordSweepDeg(baseBytes), "0.00"), F(GuidedEditCompiler.QuarterChordSweepDeg(candidate), "0.00"), "deg");
        return rows;
    }

    private static IReadOnlyList<string> Disclosures(GeometryEditDraftSpec draft) =>
        draft.Operations.Any(op => op.Kind == GeometryEditOpKind.TuneSectionProfile)
            ? ["The section change does not move the outline. Run Analysis to see its effect."]
            : [];

    private static CadEditPreview Refused(GeometryEditDraftSpec draft, string code, string message, WingEstimates before, bool drift,
        double? limitMm = null, GeometryEditDraftSpec? repair = null, IReadOnlyList<HoldPolicyOptionSummary>? options = null) =>
        new(draft.ProposalId, draft.BaseAcceptedId, Succeeded: false, BaseDriftDetected: drift, AcceptAllowed: false, code, message, limitMm, repair,
            CandidateSourceBytes: null, CandidateSurfaceHash: null, CandidateFoilDslVersion: null, before, AfterEstimates: null, ActiveHoldPolicy: null,
            options ?? [], [], [], draft.Operations);

    private static string F(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
