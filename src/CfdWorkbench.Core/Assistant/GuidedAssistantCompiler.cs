using System.Globalization;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// Compiles a validated guided <see cref="GeometryEditDraftSpec"/> over the accepted bytes into a <see cref="CadEditPreview"/> with no
/// model call. The candidate bytes are <see cref="AssistantEditPlanner.Plan(byte[], GeometryEditDraftSpec)"/>'s bytes, the ones Apply
/// commits through <see cref="AuthoringSession.CommitAssistantEdit"/> (FR-002, ADR-0002). A refused corner carries the largest radius
/// that fits and a repair draft that applies it (Ruling 311 Q3, "Use &lt;max&gt; mm").
/// </summary>
public static class GuidedAssistantCompiler
{
    public static CadEditPreview Preview(byte[] baseBytes, string currentAcceptedId, GeometryEditDraftSpec draft)
    {
        ArgumentNullException.ThrowIfNull(baseBytes);
        ArgumentNullException.ThrowIfNull(draft);
        var before = GuidedEditCompiler.Estimates(baseBytes);
        if (!string.Equals(draft.BaseAcceptedId, currentAcceptedId, StringComparison.Ordinal))
            return Refused(draft, "AI-BASE-DRIFT", "The foil changed after this proposal was made. Nothing changed.", before, drift: true);

        var plan = AssistantEditPlanner.Plan(baseBytes, draft);
        var options = HoldOptions(baseBytes, draft);
        if (plan.Refused is { } refused)
        {
            double? limitMm = refused.LimitMeters is { } limit ? Math.Floor(limit * 1e4) / 10.0 : null;
            string? rail = refused.LimitRail ?? (refused.Kind == GeometryEditOpKind.SetTipCornerRadius ? draft.Operations[refused.Index].Rail : null);
            GeometryEditDraftSpec? repair = limitMm is { } mm && rail is not null ? Repair(draft, refused, rail, mm) : null;
            if (repair is not null && !AssistantEditPlanner.Plan(baseBytes, repair).Admitted) (limitMm, repair) = (null, null);
            return Refused(draft, refused.RefusalCode!, refused.Detail, before, drift: false, limitMm, repair, options);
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
