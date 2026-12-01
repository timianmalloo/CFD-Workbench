namespace CfdWorkbench.Core.Assistant;

/// <summary>Explicit hold policy for under-constrained Aspect Ratio driving-dimension edits (spec-guided-ai-assistant §A3 Scenario 2).</summary>
public enum ArHoldPolicy
{
    HoldSpan,
    HoldArea,
    HoldRootChord
}

/// <summary>Provenance/invariance badge rendered on every Before-&gt;After property sheet diff row (COPY-958).</summary>
public enum GuidedDiffBadge
{
    Stated,
    Derived,
    Preserved
}

/// <summary>Validated grounded engineering Q&amp;A response for Area 2 CAD Ask tab (AI-03 + LAB-01 + KB citations).</summary>
public sealed record ContextualQaProposal(
    string Text,
    IReadOnlyList<string> Citations,
    IReadOnlyList<string> Disclosures,
    string? BaseAcceptedId);

/// <summary>One Before-&gt;After row in the conversational CAD property-sheet diff table.</summary>
public sealed record BeforeAfterDiffRow(
    string Field,
    string BeforeValue,
    string AfterValue,
    string? Unit,
    GuidedDiffBadge Badge);

/// <summary>Deterministic zero-token preview summary for one AR hold policy option.</summary>
public sealed record HoldPolicyOptionSummary(
    ArHoldPolicy Policy,
    double SpanMeters,
    double AreaSquareMeters,
    double AspectRatio,
    double RootChordMeters,
    double TipChordMeters,
    bool Admitted,
    string? RefusalCode);

/// <summary>Local PanelMethod / VLM+strip physics delta preview with mandatory ANA-05 / A5.1 / COPY-941 disclosures.</summary>
public sealed record GuidedPhysicsPreview(
    double? TakeoffSpeedKnBefore,
    double? TakeoffSpeedKnAfter,
    double? ClMaxBefore,
    double? ClMaxAfter,
    double? MinusCpMin22KnBefore,
    double? MinusCpMin22KnAfter,
    double? CavitationMarginRatio22KnBefore,
    double? CavitationMarginRatio22KnAfter,
    double? VCritKnBefore,
    double? VCritKnAfter,
    IReadOnlyList<string> Disclosures,
    bool EvaluatedLocally);

/// <summary>Transient deterministic compilation result of a <see cref="GeometryEditDraftSpec"/> over an accepted wing.</summary>
public sealed record CadEditPreview(
    string ProposalId,
    string BaseAcceptedId,
    bool Succeeded,
    bool BaseDriftDetected,
    bool AcceptAllowed,
    string? ErrorCode,
    string? ErrorMessage,
    double? MaxFeasibleLimitMm,
    GeometryEditDraftSpec? RepairDraft,
    byte[]? CandidateSourceBytes,
    string? CandidateSurfaceHash,
    string? CandidateFoilDslVersion,
    WingEstimates? BeforeEstimates,
    WingEstimates? AfterEstimates,
    ArHoldPolicy? ActiveHoldPolicy,
    IReadOnlyList<HoldPolicyOptionSummary> HoldPolicyOptions,
    IReadOnlyList<BeforeAfterDiffRow> DiffRows,
    IReadOnlyList<string> Disclosures,
    IReadOnlyList<GeometryEditOp> Operations,
    GuidedPhysicsPreview? PhysicsPreview = null);

/// <summary>Derived Tier-0 inspection snapshot of the open wing for deterministic next-action guidance (DM7: never stored).</summary>
public sealed record GuideContextSnapshot(
    string AcceptedId,
    string SurfaceHash,
    string FoilDslVersion,
    string TipMode,
    double SpanMeters,
    double OverallSpanMeters,
    double AreaSquareMeters,
    double AspectRatio,
    double RootChordMeters,
    double TipChordMeters,
    double MinTipChordMeters,
    bool HasFreshAnalysis,
    bool HasTakeoffEvaluation,
    string? LatestRunKey,
    int OpenHintCount);

/// <summary>One prioritized Tier-0 deterministic next engineering step (0 tokens, LAB-01 clean, UX-17 compliant).</summary>
public sealed record NextActionHint(
    string HintId,
    int PriorityRank,
    string Title,
    string WhyText,
    string TargetArea,
    string TargetControlId,
    string? StarterAiPrompt,
    bool CanDoWithAi);

/// <summary>One contextual tooltip coachmark card anchored to a named Area 2 CAD control.</summary>
public sealed record ContextualTooltipCard(
    string TargetControlId,
    string HintId,
    string Title,
    string WhyText,
    string? StarterAiPrompt,
    string AskWhyPrompt);

/// <summary>Structured zero-PII telemetry event emitted by Tier-0 guided CAD assistant operations.</summary>
public sealed record GuidedActionTelemetry(
    string ActionKind,
    string Outcome,
    string? ErrorCode,
    double DurationMs,
    int OperationCount);
