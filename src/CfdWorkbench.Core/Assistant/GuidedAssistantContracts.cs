namespace CfdWorkbench.Core.Assistant;

// The guided assistant's contracts on FoilDSL 4.3 (docs/specs/guided-ai-assistant.md; Ruling 311). Tracks E (Desktop) and F
// (eval and CLI) build on these types: a later change adds members, it never reshapes one (a reshape is a seam request).

/// <summary>What an Aspect Ratio driving-dimension edit holds constant (spec §A3 Scenario 2). Stored tip corners are held in metres
/// under every policy (Ruling 311 Q3).</summary>
public enum ArHoldPolicy
{
    HoldSpan,
    HoldArea,
    HoldRootChord
}

/// <summary>The planform quantity a <see cref="GeometryEditOpKind.SetDrivingDimension"/> edit sets.</summary>
public enum DrivingDimension
{
    AspectRatio,
    Span,
    Area
}

/// <summary>The provenance badge on a Before→After diff row (COPY-958).</summary>
public enum GuidedDiffBadge
{
    Stated,
    Derived,
    Preserved
}

/// <summary>The typed refusal codes the guided assistant adds. Codes owned elsewhere (<c>DSL-TIP-CORNER-BOUNDS</c>,
/// <c>DSL-TIP-CHORD-MIN</c>, <c>AI-BASE-DRIFT</c>) keep their owner's constant.</summary>
public static class GuidedRefusalCodes
{
    /// <summary>A reply carried <c>SetTipTangent</c> or <c>SetTipRadius</c>, the FoilDSL 4.2 tip verbs; 4.3 rounds a tip with the
    /// corner verbs (Ruling 311 Q2).</summary>
    public const string LegacyTipOp = "AI-OP-LEGACY-TIP";

    /// <summary>A reply asked for <c>tier: cfd</c> outside FR-038's one-point 2D-section check, the one CFD request W6 round 3 admits
    /// (Ruling 311 Q9).</summary>
    public const string CfdTierUntilW6 = "AI-TIER-CFD-W6";

    /// <summary>A guided request on a model whose deciding eval receipt is not v3 (Ruling 311 Q8; <see cref="GuidedReceiptGate"/>).</summary>
    public const string GuidedLocked = "AI-GUIDED-V3-RECEIPT";
}

/// <summary>A validated, grounded answer for the sidebar's Ask tab (GAI-03).</summary>
public sealed record ContextualQaProposal(
    string Text,
    IReadOnlyList<string> Citations,
    IReadOnlyList<string> Disclosures,
    string? BaseAcceptedId);

/// <summary>One Before→After row of the conversational CAD property-sheet diff.</summary>
public sealed record BeforeAfterDiffRow(
    string Field,
    string BeforeValue,
    string AfterValue,
    string? Unit,
    GuidedDiffBadge Badge);

/// <summary>What one AR hold policy would give, computed by Core with no model call. A refused option carries its code and, for
/// <c>DSL-TIP-CORNER-BOUNDS</c>, the largest corner radius that fits (<see cref="LimitMeters"/>, the "Use &lt;max&gt; mm" repair).</summary>
public sealed record HoldPolicyOptionSummary(
    ArHoldPolicy Policy,
    double SpanMeters,
    double AreaSquareMeters,
    double AspectRatio,
    double RootChordMeters,
    double TipFlatEdgeMeters,
    bool Admitted,
    string? RefusalCode,
    double? LimitMeters);

/// <summary>A local physics before/after preview with its mandatory method disclosures. Null values are "not evaluated".</summary>
public sealed record GuidedPhysicsPreview(
    double? TakeoffSpeedKnBefore,
    double? TakeoffSpeedKnAfter,
    double? ClMaxBefore,
    double? ClMaxAfter,
    IReadOnlyList<string> Disclosures,
    bool EvaluatedLocally);

/// <summary>
/// The transient result of compiling a <see cref="GeometryEditDraftSpec"/> over an accepted revision (never stored, DM7).
/// <see cref="CandidateSourceBytes"/> are the bytes Apply commits (ADR-0002, FR-002). A refusal keeps the base: no candidate bytes,
/// the code in <see cref="ErrorCode"/>, and for a corner that no longer fits the largest radius that does
/// (<see cref="MaxFeasibleLimitMm"/>) with the draft that applies it (<see cref="RepairDraft"/>).
/// </summary>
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

/// <summary>
/// A derived inspection of the open wing for the Tier-0 next-action engine (never stored, DM7). <see cref="TipFlatEdgeMeters"/> is
/// the chord the tip minimum reads on 4.3 (the corner chord less both corner blends, Ruling 93); <see cref="TipCornerShape"/> is
/// <c>sharp</c>, <c>radius</c> or <c>round</c>. <see cref="HasFreshAnalysis"/> is passed in by the host, not inferred.
/// </summary>
public sealed record GuideContextSnapshot(
    string AcceptedId,
    string SurfaceHash,
    string FoilDslVersion,
    string TipCornerShape,
    double LeadingCornerRadiusMeters,
    double TrailingCornerRadiusMeters,
    double SpanMeters,
    double AreaSquareMeters,
    double AspectRatio,
    double RootChordMeters,
    double TipFlatEdgeMeters,
    double MinTipChordMeters,
    bool HasFreshAnalysis,
    bool HasTakeoffEvaluation,
    string? LatestRunKey,
    int OpenHintCount);

/// <summary>One ranked Tier-0 next step (no model call). <see cref="TargetControlId"/> names the control "Open control" focuses.</summary>
public sealed record NextActionHint(
    string HintId,
    int PriorityRank,
    string Title,
    string WhyText,
    string TargetArea,
    string TargetControlId,
    string? StarterAiPrompt,
    bool CanDoWithAi);

/// <summary>One tooltip card anchored to a named Area 2 control (GAI-02); shown only while the persisted toggle
/// (<see cref="AssistantSettings.ShowContextualTooltips"/>) is on.</summary>
public sealed record ContextualTooltipCard(
    string TargetControlId,
    string HintId,
    string Title,
    string WhyText,
    string? StarterAiPrompt,
    string AskWhyPrompt);

/// <summary>A zero-PII telemetry event of one guided operation.</summary>
public sealed record GuidedActionTelemetry(
    string ActionKind,
    string Outcome,
    string? ErrorCode,
    double DurationMs,
    int OperationCount);

/// <summary>The thresholds version an eval receipt was scored under, read as what it unlocks (Ruling 311 Q8).</summary>
public enum AssistantReceiptKind
{
    /// <summary>A version this build does not know: unlocks nothing.</summary>
    Unknown,
    /// <summary>Eval v2.x: the proposal features of Wave 11/13B.</summary>
    V2,
    /// <summary>Eval v3.x: the v2 features and the guided features.</summary>
    V3
}

/// <summary>The feature sets an eval receipt can unlock.</summary>
public enum AssistantFeatureSet
{
    /// <summary>The v2 proposal features (prompt-bar edits, explanations, notebook proposals).</summary>
    Proposals,
    /// <summary>The guided assistant: Do with AI, guided CAD edits, contextual Q&amp;A.</summary>
    Guided
}

/// <summary>The eval thresholds versions and what a receipt of each unlocks (Ruling 311 Q8: guided features need a v3 receipt; a v2
/// receipt keeps the v2 features).</summary>
public static class AssistantEvalThresholds
{
    public const string V2 = "2.0";
    public const string V3 = "3.0";

    /// <summary>Reads a receipt's thresholds version: the major number decides, so <c>2.1</c> is v2 and <c>3.0</c> is v3.</summary>
    public static AssistantReceiptKind KindOf(string? evalThresholdsVersion)
    {
        string[] parts = (evalThresholdsVersion ?? "").Trim().Split('.');
        if (parts.Length != 2 || !parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit))) return AssistantReceiptKind.Unknown;
        return parts[0] switch
        {
            "2" => AssistantReceiptKind.V2,
            "3" => AssistantReceiptKind.V3,
            _ => AssistantReceiptKind.Unknown
        };
    }

    /// <summary>Whether a receipt of <paramref name="kind"/> unlocks <paramref name="features"/>.</summary>
    public static bool Unlocks(AssistantReceiptKind kind, AssistantFeatureSet features) => (kind, features) switch
    {
        (AssistantReceiptKind.V3, _) => true,
        (AssistantReceiptKind.V2, AssistantFeatureSet.Proposals) => true,
        _ => false
    };
}
