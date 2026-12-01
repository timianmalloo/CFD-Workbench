using System.Diagnostics;
using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.Assistant;

public sealed record GuidedCadEditOutcome(
    bool Succeeded,
    CadEditPreview? Preview,
    AssistantExecutionResult Execution,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>
/// Option A Integrated Guided AI Assistant orchestrator (<c>docs/design/guided-ai-assistant.md §1.2</c>).
/// Composes Tier-0 deterministic guidance (<see cref="GuidedNextActionEngine"/>), grounded Ask Q&amp;A
/// (<see cref="AssistantProposalKind.ContextualQa"/>), conversational CAD Edit Wing
/// (<see cref="AssistantProposalKind.GeometryEdit"/> + <see cref="GuidedAssistantCompiler"/>), and local
/// <see cref="ProductWingMethod"/> + <see cref="SectionTier"/> physics previews with mandatory
/// <c>ANA-05</c>, <c>A5.1</c>, and <c>COPY-941</c> disclosures.
/// ZERO banned <c>ArchitectureTests</c> Core calls and ZERO new C# events.
/// </summary>
public sealed class GuidedAssistantService
{
    public const string QaSystemPrompt =
        "CFD-Workbench Area 2 CAD contextual Q&A helper. Answer the user's engineering question strictly from the quoted wing geometry, local solver readouts, and knowledge snippets. Cite ONLY numerals present in the shared context and verified citation IDs. Obey LAB-01.";

    public const string CadEditSystemPrompt =
        "CFD-Workbench Area 2 CAD conversational edit co-pilot. Translate the user's shaping intent into typed geometry-edit operations (SetTipTangent, SetTipRadius, SetTipCap, SetDrivingDimension, TuneSectionProfile, AdjustRailSweep, ChannelDelta, AddStation, RemoveStation, AssignProfile, LockChange). Never emit raw coordinates, meshes, forces, or scores.";

    public const string FreeSurfaceDisclosure =
        "Free-surface depth ratio h/c_root < 5: free-surface effects are significant; ventilation is not modelled (A5.1 / A5.4).";

    // simplify: GuidedAssistantService offline starter helper maps the 4 canonical starter intents deterministically without invoking the LLM; ceiling: the 4 starter chips + free-text fallback routes to live BYOK AssistantService; upgrade trigger: if starter intents become user-configurable templates.

    private readonly AssistantService assistant;
    private readonly ProductWingMethod wingMethod;
    private readonly Action<GuidedActionTelemetry>? telemetrySink;

    public GuidedAssistantService(
        AssistantService assistant,
        ProductWingMethod? wingMethod = null,
        Action<GuidedActionTelemetry>? telemetrySink = null)
    {
        this.assistant = assistant ?? throw new ArgumentNullException(nameof(assistant));
        this.wingMethod = wingMethod ?? new ProductWingMethod();
        this.telemetrySink = telemetrySink;
    }

    public (GuideContextSnapshot Snapshot, IReadOnlyList<NextActionHint> Hints, IReadOnlyList<ContextualTooltipCard> Tooltips) BuildGuideState(
        byte[] sourceBytes,
        string acceptedId,
        string surfaceHash,
        bool hasFreshAnalysis = false,
        bool hasTakeoffEvaluation = false,
        string? latestRunKey = null)
    {
        var sw = Stopwatch.StartNew();
        var snapshot = GuidedNextActionEngine.InspectContext(
            sourceBytes, acceptedId, surfaceHash, hasFreshAnalysis, hasTakeoffEvaluation, latestRunKey);
        var hints = GuidedNextActionEngine.BuildNextActions(snapshot);
        var tooltips = GuidedNextActionEngine.BuildTooltipCards(snapshot, hints);
        sw.Stop();

        telemetrySink?.Invoke(new GuidedActionTelemetry("guide.refresh", "ok", null, sw.Elapsed.TotalMilliseconds, hints.Count));
        return (snapshot, hints, tooltips);
    }

    public Task<AssistantPreviewResult> PrepareContextualQaAsync(
        string question,
        GuideContextSnapshot snapshot,
        string? analysisContextText,
        RedactionContext? redaction = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string sharedContext = BuildWingSharedContext(snapshot, analysisContextText);
        var valInput = new AssistantValidationInput(
            Area: AssistantArea.Cad,
            ProposalKind: AssistantProposalKind.ContextualQa,
            CurrentAcceptedId: snapshot.AcceptedId,
            SharedContextText: sharedContext,
            UserPrompt: question);

        var req = new AssistantPreviewRequest(
            Area: AssistantArea.Cad,
            ProposalKind: AssistantProposalKind.ContextualQa,
            SystemPrompt: QaSystemPrompt,
            UserPrompt: question,
            Excerpts: [new UntrustedExcerpt("wing-context", "wing:1", sharedContext)],
            KnowledgeQuery: question,
            ValidationContext: valInput);

        return assistant.PreparePreviewAsync(req, redaction, ct);
    }

    public Task<AssistantExecutionResult> ExecuteContextualQaAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        GuideContextSnapshot snapshot,
        string? analysisContextText,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(snapshot);
        string sharedContext = BuildWingSharedContext(snapshot, analysisContextText);

        var valInput = new AssistantValidationInput(
            Area: AssistantArea.Cad,
            ProposalKind: AssistantProposalKind.ContextualQa,
            CurrentAcceptedId: snapshot.AcceptedId,
            SharedContextText: sharedContext,
            FallbackText: "Response withheld — cited an ungrounded numeral outside local solver context or breached LAB-01 claim policy. Local measurements remain intact.");

        return assistant.ExecuteConsentedAsync(prepared, consentedPayloadSha256, valInput, ct);
    }

    public Task<AssistantPreviewResult> PrepareCadEditAsync(
        string prompt,
        GuideContextSnapshot snapshot,
        IReadOnlySet<string>? admittedMySectionIds = null,
        RedactionContext? redaction = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string sharedContext = BuildWingSharedContext(snapshot, null);
        var valInput = new AssistantValidationInput(
            Area: AssistantArea.Cad,
            ProposalKind: AssistantProposalKind.GeometryEdit,
            CurrentAcceptedId: snapshot.AcceptedId,
            AdmittedMySectionIds: admittedMySectionIds,
            SharedContextText: sharedContext,
            UserPrompt: prompt);

        var req = new AssistantPreviewRequest(
            Area: AssistantArea.Cad,
            ProposalKind: AssistantProposalKind.GeometryEdit,
            SystemPrompt: CadEditSystemPrompt,
            UserPrompt: prompt,
            Excerpts: [new UntrustedExcerpt("wing-context", "wing:1", sharedContext)],
            KnowledgeQuery: prompt,
            ValidationContext: valInput);

        return assistant.PreparePreviewAsync(req, redaction, ct);
    }

    public async Task<GuidedCadEditOutcome> ExecuteCadEditAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        byte[] baseSourceBytes,
        string currentAcceptedId,
        bool computeLocalPhysicsPreview = true,
        IReadOnlySet<string>? admittedMySectionIds = null,
        IReadOnlyDictionary<string, string>? mySectionDatSnapshots = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(baseSourceBytes);

        var valInput = new AssistantValidationInput(
            Area: AssistantArea.Cad,
            ProposalKind: AssistantProposalKind.GeometryEdit,
            ProposalId: prepared.RequestId,
            CurrentAcceptedId: currentAcceptedId,
            AdmittedMySectionIds: admittedMySectionIds);

        var exec = await assistant.ExecuteConsentedAsync(prepared, consentedPayloadSha256, valInput, ct).ConfigureAwait(false);
        if (!exec.Succeeded || exec.Validation is not { Verdict: AssistantVerdict.Shown, GeometryEdit: { } draftSpec })
        {
            return new GuidedCadEditOutcome(
                Succeeded: false,
                Preview: null,
                Execution: exec,
                ErrorCode: exec.ErrorCode ?? exec.Validation?.Reason ?? "ASSISTANT-REFUSED",
                ErrorMessage: exec.ErrorMessage ?? exec.Validation?.Message ?? "Geometry edit proposal was refused.");
        }

        var sw = Stopwatch.StartNew();
        var preview = GuidedAssistantCompiler.CompilePreview(
            baseSourceBytes,
            draftSpec.BaseAcceptedId,
            currentAcceptedId,
            draftSpec,
            mySectionDatSnapshots: mySectionDatSnapshots);

        if (computeLocalPhysicsPreview && preview.Succeeded && preview.CandidateSourceBytes is not null)
        {
            var physics = ComputeLocalPhysicsPreview(baseSourceBytes, preview.CandidateSourceBytes, ct: ct);
            var mergedDisclosures = preview.Disclosures.Concat(physics.Disclosures).Distinct(StringComparer.Ordinal).ToArray();
            preview = preview with { PhysicsPreview = physics, Disclosures = mergedDisclosures };
        }
        sw.Stop();

        telemetrySink?.Invoke(new GuidedActionTelemetry(
            "cad.compile",
            preview.Succeeded ? "ok" : "refused",
            preview.ErrorCode,
            sw.Elapsed.TotalMilliseconds,
            draftSpec.Operations.Count));

        return new GuidedCadEditOutcome(
            Succeeded: preview.Succeeded,
            Preview: preview,
            Execution: exec,
            ErrorCode: preview.ErrorCode,
            ErrorMessage: preview.ErrorMessage);
    }

    public CadEditPreview CompileOfflineStarterPreview(
        string starterId,
        byte[] baseSourceBytes,
        string baseAcceptedId,
        string currentAcceptedId,
        ArHoldPolicy? holdPolicyOverride = null,
        bool computeLocalPhysicsPreview = false,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var plan = GuidedAssistantCompiler.BuildStarterPlan(starterId, baseAcceptedId);
        var preview = GuidedAssistantCompiler.CompilePreview(
            baseSourceBytes, baseAcceptedId, currentAcceptedId, plan, holdPolicyOverride);

        if (computeLocalPhysicsPreview && preview.Succeeded && preview.CandidateSourceBytes is not null)
        {
            var physics = ComputeLocalPhysicsPreview(baseSourceBytes, preview.CandidateSourceBytes, ct: ct);
            var merged = preview.Disclosures.Concat(physics.Disclosures).Distinct(StringComparer.Ordinal).ToArray();
            preview = preview with { PhysicsPreview = physics, Disclosures = merged };
        }
        sw.Stop();

        telemetrySink?.Invoke(new GuidedActionTelemetry(
            holdPolicyOverride is not null ? "cad.hold-policy" : "cad.compile",
            preview.Succeeded ? "ok" : "refused",
            preview.ErrorCode,
            sw.Elapsed.TotalMilliseconds,
            plan.Operations.Count));

        return preview;
    }

    public GuidedPhysicsPreview ComputeLocalPhysicsPreview(
        byte[] baseSourceBytes,
        byte[] candidateSourceBytes,
        double riderMassKg = 90.0,
        CancellationToken ct = default)
    {
        var disclosures = new List<string>
        {
            GuidedAssistantCompiler.ProfileLiftDisclosure
        };

        var before = EvaluateQuickPoint(baseSourceBytes, riderMassKg, ct);
        var after = EvaluateQuickPoint(candidateSourceBytes, riderMassKg, ct);

        if (after.IsRoundedTip)
            disclosures.Add(GuidedAssistantCompiler.RoundedTipCapDisclosure);
        if (after.HOverCRoot is < 5.0 || before.HOverCRoot is < 5.0)
            disclosures.Add(FreeSurfaceDisclosure);

        return new GuidedPhysicsPreview(
            TakeoffSpeedKnBefore: before.TakeoffSpeedKn,
            TakeoffSpeedKnAfter: after.TakeoffSpeedKn,
            ClMaxBefore: before.ClTakeoff,
            ClMaxAfter: after.ClTakeoff,
            MinusCpMin22KnBefore: before.MinusCpMin22,
            MinusCpMin22KnAfter: after.MinusCpMin22,
            CavitationMarginRatio22KnBefore: before.CavMargin22,
            CavitationMarginRatio22KnAfter: after.CavMargin22,
            VCritKnBefore: before.VCritKn22,
            VCritKnAfter: after.VCritKn22,
            Disclosures: disclosures.Distinct(StringComparer.Ordinal).ToArray(),
            EvaluatedLocally: before.Succeeded && after.Succeeded);
    }

    private sealed record QuickEvalSummary(
        bool Succeeded,
        double? TakeoffSpeedKn,
        double? ClTakeoff,
        double? MinusCpMin22,
        double? CavMargin22,
        double? VCritKn22,
        double? HOverCRoot,
        bool IsRoundedTip);

    private QuickEvalSummary EvaluateQuickPoint(byte[] foilBytes, double riderMassKg, CancellationToken ct)
    {
        try
        {
            var parsed = FoilSource.Parse(foilBytes);
            if (!parsed.IsParsed)
                return new(false, null, null, null, null, null, null, false);

            var est = WingEstimates.From(foilBytes, "preview", 0);
            bool isRoundedTip = string.Equals(
                GuidedNextActionEngine.InspectContext(foilBytes, "preview", "").TipMode,
                "rounded",
                StringComparison.OrdinalIgnoreCase);
            var settings = wingMethod.Settings;
            var etas = settings.SectionEtas!;
            var xs = settings.SectionXs!;
            var sections = Placement.Sections(foilBytes, etas, xs, ct);
            var reference = wingMethod.Reference(foilBytes);
            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
            double weightN = (riderMassKg + 15.0) * OperatingPoints.Gravity;
            double hRef = 0.45;
            double hOverC = est.RootChordMeters > 1e-9 ? hRef / est.RootChordMeters : double.PositiveInfinity;

            // Takeoff operating point (9.5 kn, 6.0 deg attached-flow check).
            double vTakeoffRef = 9.5 * DisciplinePresets.KnotsToMps;
            var opTakeoff = new OperatingPoint(vTakeoffRef, DisciplinePresets.StandardAtmospherePa, hRef, DisciplinePresets.RootLeadingEdgeDatum, 6.0, weightN);
            var solT = wingMethod.Solve(sections, opTakeoff, water, ct);
            var stripsT = wingMethod.Couple(foilBytes, sections, solT, opTakeoff, water, ct);
            double qT = 0.5 * water.Rho * vTakeoffRef * vTakeoffRef;
            double liftT = stripsT.Sum(s => s.Fz);
            double clT = reference.SRef > 1e-9 && qT > 1e-9 ? Math.Max(0.15, liftT / (qT * reference.SRef)) : 0.85;
            double vTakeoffMps = Math.Sqrt(2.0 * weightN / (water.Rho * Math.Max(reference.SRef, 1e-6) * clT));
            double vTakeoffKn = vTakeoffMps / DisciplinePresets.KnotsToMps;

            // High-speed 22 kn screening point (alpha 0.5 deg) across 3 representative stations (root, mid, tip)
            // to keep interactive preview latency under the 2.5 s p95 NFR (spec-guided-ai-assistant §A8).
            double vHigh = 22.0 * DisciplinePresets.KnotsToMps;
            var opHigh = new OperatingPoint(vHigh, DisciplinePresets.StandardAtmospherePa, hRef, DisciplinePresets.RootLeadingEdgeDatum, 0.5, weightN);
            var solH = wingMethod.Solve(sections, opHigh, water, ct);
            var stripsH = wingMethod.Couple(foilBytes, sections, solH, opHigh, water, ct);
            double[] previewEtas = etas.Count >= 3 ? [etas[0], etas[etas.Count / 2], etas[^1]] : etas.ToArray();
            var secTier = SectionTier.Evaluate(foilBytes, previewEtas, stripsH, opHigh, water, ct);

            double? minusCpMin = secTier.Cavitation.CpMin is { } cp ? -cp : null;
            double? sigma = secTier.Cavitation.Sigma;
            double? margin = (sigma is { } s && minusCpMin is { } mcp && mcp > 1e-6) ? s / mcp : null;
            double? vCritKn = secTier.Cavitation.CriticalSpeed is { } vcs ? vcs / DisciplinePresets.KnotsToMps : null;

            return new(true, vTakeoffKn, clT, minusCpMin, margin, vCritKn, hOverC, isRoundedTip);
        }
        catch (ContractError)
        {
            return new(false, null, null, null, null, null, null, false);
        }
    }

    public static string BuildWingSharedContext(GuideContextSnapshot snapshot, string? analysisContextText)
    {
        string baseLine = string.Create(CultureInfo.InvariantCulture,
            $"Revision {snapshot.AcceptedId} (FoilDSL {snapshot.FoilDslVersion}, tip {snapshot.TipMode}): " +
            $"span {snapshot.SpanMeters * 1000.0:0.0} mm, overall span {snapshot.OverallSpanMeters * 1000.0:0.0} mm, " +
            $"area {snapshot.AreaSquareMeters * 1e4:0.0} cm2, AR {snapshot.AspectRatio:0.00}, " +
            $"root chord {snapshot.RootChordMeters * 1000.0:0.0} mm, tip chord {snapshot.TipChordMeters * 1000.0:0.0} mm " +
            $"(min tip chord {snapshot.MinTipChordMeters * 1000.0:0.0} mm).");
        return string.IsNullOrWhiteSpace(analysisContextText)
            ? baseLine
            : baseLine + " " + analysisContextText.Trim();
    }
}
