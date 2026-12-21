using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Core.Notebook;
using System.Reflection;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// One response field and where it goes: the typed member that carries it out of validation, or the typed refusal. For a consumed
/// field, <paramref name="Property"/> is the record member and <paramref name="ProductReader"/> the product method that reads it.
/// </summary>
public sealed record ContractFieldDisposition(string Path, string? Consumer, string? RefusalCode, PropertyInfo? Property = null, string? ProductReader = null, string? KnownUnread = null);

/// <summary>
/// FR-003 (Ruling 311 Q9), FR-054: the inventory of every root field of every response contract. A field is consumed when the
/// validated record of its kind has a member for it (the field name in PascalCase, or the named member below) <b>and</b> the member
/// has a declared product reader (<see cref="ProductReaders"/>); a field nothing reads is a defect (the reply carries data the
/// product drops). Core cannot see the readers: the Desktop harness reads the compiled IL of every product assembly and fails a
/// declared reader that does not call the member (GuidedDesktop_Fr054_...). <c>tier: cfd</c> is the one typed refusal; W6 round 3
/// admits it only for FR-038's one-point 2D-section check.
/// </summary>
public static class AssistantContractInventory
{
    private static readonly Dictionary<AssistantProposalKind, Type> Records = new()
    {
        [AssistantProposalKind.SetupSeed] = typeof(SetupSeedProposal),
        [AssistantProposalKind.GeometryEdit] = typeof(GeometryEditDraftSpec),
        [AssistantProposalKind.ContextualQa] = typeof(ContextualQaProposal),
        [AssistantProposalKind.AnalysisExplanation] = typeof(AnalysisExplanationProposal),
        [AssistantProposalKind.ExperimentConfig] = typeof(ExperimentConfigProposal),
        [AssistantProposalKind.EnvironmentStep] = typeof(AssistantResponseValidation),
        [AssistantProposalKind.RunFailureExplanation] = typeof(RunFailureExplanationProposal),
        [AssistantProposalKind.CaseDiff] = typeof(CaseDiffProposal),
        [AssistantProposalKind.ResultsExplanation] = typeof(ResultsExplanationProposal),
        [AssistantProposalKind.RequirementDecomp] = typeof(RequirementDecompProposal),
        [AssistantProposalKind.CandidateIntentDelta] = typeof(CandidateIntentDelta),
        [AssistantProposalKind.WingStrategy] = typeof(WingStrategyProposal),
        [AssistantProposalKind.WingCouncilReview] = typeof(WingCouncilReviewProposal),
    };

    // Fields whose member name is not the field name in PascalCase. "kind" is the discriminator the validator dispatches on.
    private static readonly Dictionary<string, string> Members = new(StringComparer.Ordinal)
    {
        ["GeometryEdit.edits"] = "Operations",
        ["EnvironmentStep.stepId"] = "SuggestedEnvironmentStepId",
        ["EnvironmentStep.text"] = "DisplayText",
        ["CaseDiff.createNewDraftVersion"] = "CreatesNewDraftVersion",
        ["RequirementDecomp.foilReq"] = "Document",
    };

    // Fields read only as the input of a typed refusal; they leave validation as that refusal, never as a member.
    private static readonly Dictionary<string, string> Gates = new(StringComparer.Ordinal)
    {
        ["CaseDiff/case-diff.experimentIsQueued"] = "queued-experiment-immutable",
    };

    private static readonly Dictionary<string, string> Refusals = new(StringComparer.Ordinal)
    {
        ["ExperimentConfig/sweep.tier"] = GuidedRefusalCodes.CfdTierUntilW6,
    };

    // FR-054: "Record.Member" -> "Type.Method" in CfdWorkbench.{Core,Analysis,Persistence,Cli,Desktop}: the product method that calls the
    // member's getter. Never the validator that builds the record, never the record's own generated members.
    // READERS-BEGIN
    private static readonly Dictionary<string, string> Readers = new(StringComparer.Ordinal)
    {
        ["AnalysisExplanationProposal.Text"] = "NotebookOrchestrator.ExecuteTranslationAsync",
        ["AnalysisExplanationProposal.WhatIfOffer"] = "AssistantConsentPreviewDialog.RenderProposalStep",
        ["AssistantResponseValidation.Citations"] = "AnalysisPanel.HandleAnalysisPromptAsync",
        ["AssistantResponseValidation.DisplayText"] = "AnalysisPanel.HandleAnalysisPromptAsync",
        ["AssistantResponseValidation.SuggestedEnvironmentStepId"] = "SolverSetupView.OnAskAssistantAsync",
        ["CandidateIntentDelta.AnhedralDeg"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CandidateIntentDelta.AreaSquareMeters"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CandidateIntentDelta.Provenance"] = "AssistantConsentPreviewDialog.ExtractProvenance",
        ["CandidateIntentDelta.RootProfileId"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CandidateIntentDelta.RootThicknessRatio"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CandidateIntentDelta.SpanMeters"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CandidateIntentDelta.SweepQuarterChordDeg"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CandidateIntentDelta.Taper"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CandidateIntentDelta.TipCapRatio"] = "NotebookRecords.MaterializeCandidateDsl",
        ["CandidateIntentDelta.TipLeRadiusMm"] = "NotebookRecords.MaterializeCandidateDsl",
        ["CandidateIntentDelta.TipProfileId"] = "CadHandoffDialog.BindCandidate",
        ["CandidateIntentDelta.TipStyle"] = "NotebookRecords.MaterializeCandidateDsl",
        ["CandidateIntentDelta.TipTeRadiusMm"] = "NotebookRecords.MaterializeCandidateDsl",
        ["CandidateIntentDelta.WashoutDeg"] = "AuthoringSession.HandoffNotebookCandidate",
        ["CaseDiffProposal.Changes"] = "RunWorkspaceView.ApplyCaseDiffProposal",
        ["CaseDiffProposal.FailedRunId"] = "RunWorkspaceView.ApplyCaseDiffProposal",
        ["CaseDiffProposal.Provenance"] = "AssistantConsentPreviewDialog.ExtractProvenance",
        ["ContextualQaProposal.Citations"] = "GuidedAssistantSidebar.ShowOutcome",
        ["ContextualQaProposal.Disclosures"] = "GuidedAssistantSidebar.ShowOutcome",
        ["ContextualQaProposal.Text"] = "GuidedAssistantSidebar.ShowOutcome",
        ["ExperimentConfigProposal.AnglesDeg"] = "ExperimentSetupView.ApplyExperimentConfigProposal",
        ["ExperimentConfigProposal.HRefMeters"] = "ExperimentSetupView.ApplyExperimentConfigProposal",
        ["ExperimentConfigProposal.HasStructuralProxyRow"] = "ExperimentSetupView.SeedOptimization",
        ["ExperimentConfigProposal.IsSaltWater"] = "ExperimentSetupView.ApplyExperimentConfigProposal",
        ["ExperimentConfigProposal.MaxEvaluations"] = "ExperimentSetupView.SeedOptimization",
        ["ExperimentConfigProposal.MaxWallMinutes"] = "ExperimentSetupView.SeedOptimization",
        ["ExperimentConfigProposal.Mode"] = "ExperimentSetupView.ApplyExperimentConfigProposal",
        ["ExperimentConfigProposal.OperatingPointIds"] = "ExperimentSetupView.SeedOptimization",
        ["ExperimentConfigProposal.Provenance"] = "AssistantConsentPreviewDialog.ExtractProvenance",
        ["ExperimentConfigProposal.Seed"] = "ExperimentSetupView.SeedOptimization",
        ["ExperimentConfigProposal.SpeedUnit"] = "ExperimentSetupView.ApplyExperimentConfigProposal",
        ["ExperimentConfigProposal.Speeds"] = "ExperimentSetupView.ApplyExperimentConfigProposal",
        ["ExperimentConfigProposal.UnfreezeThickness"] = "ExperimentSetupView.SeedOptimization",
        ["ExperimentConfigProposal.WaterTemperatureC"] = "ExperimentSetupView.ApplyExperimentConfigProposal",
        ["GeometryEditDraftSpec.BaseAcceptedId"] = "AssistantComponent.ApplyGeometryEditAsync",
        ["GeometryEditDraftSpec.Operations"] = "AssistantComponent.ApplyGeometryEditAsync",
        ["GeometryEditDraftSpec.Provenance"] = "AssistantConsentPreviewDialog.ExtractProvenance",
        ["RequirementDecompProposal.Document"] = "NotebookOrchestrator.ExecuteDecompAsync",
        ["RequirementDecompProposal.Provenance"] = "AssistantConsentPreviewDialog.ExtractProvenance",
        ["RequirementDecompProposal.Summary"] = "GuidedAssistantSidebar.ShowGoal",
        ["SetupSeedProposal.AnhedralDeg"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.HRefMeters"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.IsSaltWater"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.MastLengthCm"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.ProfileId"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.Provenance"] = "AssistantConsentPreviewDialog.ExtractProvenance",
        ["SetupSeedProposal.Purpose"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.RiderMassKg"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.RootThicknessPercent"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.SoftTargets"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.Taper"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.WashoutDeg"] = "SetupController.ApplySetupSeedProposal",
        ["SetupSeedProposal.WaterTemperatureC"] = "SetupController.ApplySetupSeedProposal",
        ["WingCouncilReviewProposal.Stage"] = "CouncilReviewVerifier.Verify",
        ["WingCouncilReviewProposal.PacketBlake3"] = "CouncilReviewVerifier.Verify",
        ["WingCouncilReviewProposal.Findings"] = "CouncilReviewVerifier.Verify",
        ["WingCouncilReviewProposal.Adjudications"] = "CouncilReviewVerifier.Verify",
        ["WingCouncilReviewProposal.ProposedOrder"] = "CouncilReviewVerifier.Verify",
        ["WingStrategyProposal.ArchAngleDeg"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.ArchFamily"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.ArchetypeTitle"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.Assumptions"] = "CouncilReviewVerifier.VerifyStrategy",
        ["WingStrategyProposal.CitedRuleIds"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.FailureEdge"] = "CouncilReviewVerifier.VerifyStrategy",
        ["WingStrategyProposal.GoalSeekTargets"] = "CouncilReviewVerifier.VerifyStrategy",
        ["WingStrategyProposal.InheritsFrom"] = "CouncilReviewVerifier.VerifyStrategy",
        ["WingStrategyProposal.MidProfileId"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.PacketBlake3"] = "CouncilReviewVerifier.VerifyStrategy",
        ["WingStrategyProposal.PlanformOutline"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.RootProfileId"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.Summary"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.SweepQuarterChordDeg"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.Thesis"] = "CouncilReviewVerifier.VerifyStrategy",
        ["WingStrategyProposal.TipProfileId"] = "ByokWingStrategist.StrategizeAsync",
        ["WingStrategyProposal.WashoutDeg"] = "ByokWingStrategist.StrategizeAsync",
    };
    // READERS-END

    /// <summary>The declared product reader of each record member the contracts name (<c>Record.Member</c> to <c>Type.Method</c>).</summary>
    public static IReadOnlyDictionary<string, string> ProductReaders => Readers;

    private const string Carried = "the reply's text reaches the user through AssistantResponseValidation.DisplayText/Citations, not through this member";
    private const string Dropped = "FR-054 finding: validated, then no product method reads it (the reply's data is dropped)";

    // FR-054: record members the IL audit found with no product caller. Each is a tracked finding, not a pass: the Desktop audit fails
    // when a member listed here gains a reader (delete the entry) and the Core check pins this list, so a new unread member fails.
    private static readonly Dictionary<string, string> Unreferenced = new(StringComparer.Ordinal)
    {
        ["AnalysisExplanationProposal.Citations"] = Carried,
        ["RunFailureExplanationProposal.Text"] = Carried,
        ["RunFailureExplanationProposal.Citations"] = Carried,
        ["RunFailureExplanationProposal.Observations"] = Dropped,
        ["RunFailureExplanationProposal.Hypotheses"] = Dropped,
        ["ResultsExplanationProposal.Text"] = Carried,
        ["ResultsExplanationProposal.Citations"] = Carried,
        ["ResultsExplanationProposal.SampleRunId"] = Dropped,
        ["ResultsExplanationProposal.SeparationCriterion"] = Dropped,
        ["CaseDiffProposal.TargetExperimentId"] = Dropped,
        ["CaseDiffProposal.CreatesNewDraftVersion"] = Dropped,
        ["ExperimentConfigProposal.Objectives"] = Dropped,
        ["ExperimentConfigProposal.IncludeAcavConstraint"] = Dropped,
        ["WingStrategyProposal.Provenance"] = Dropped,
    };

    /// <summary>The record members (<c>Record.Member</c>) known to have no product reader, each with why (FR-054 findings).</summary>
    public static IReadOnlyDictionary<string, string> KnownUnreadMembers => Unreferenced;

    /// <param name="contracts">The contracts to map.</param>
    /// <param name="readers">The declared readers; null is <see cref="ProductReaders"/> (a check passes its own to plant a missing one).</param>
    public static IReadOnlyList<ContractFieldDisposition> Map(IEnumerable<AssistantResponseContract> contracts, IReadOnlyDictionary<string, string>? readers = null)
    {
        readers ??= Readers;
        var map = new List<ContractFieldDisposition>();
        foreach (var contract in contracts)
        foreach (var variant in contract.Variants)
        foreach (var field in variant.Fields)
        {
            string path = $"{contract.Kind}/{variant.Label}.{field.Name}";
            string? refusal = Refusals.TryGetValue(path, out string? code) ? code : null;
            string display = refusal is null ? path : path + "=cfd";
            if (field.Name == "kind") { map.Add(new(display, "AssistantValidators.ValidateResponse (discriminator)", refusal)); continue; }
            if (Gates.TryGetValue(path, out string? gate)) { map.Add(new(display, "AssistantValidators (gate of " + gate + ")", refusal)); continue; }
            var (record, property) = Member(contract.Kind, field.Name);
            string key = record is null || property is null ? "" : record.Name + "." + property.Name;
            string? reader = readers.TryGetValue(key, out string? declared) ? declared : null;
            string? waived = Unreferenced.TryGetValue(key, out string? why) ? why : null;
            map.Add(new(display, reader is null ? null : key, refusal, property, reader, reader is null ? waived : null));
        }
        return map;
    }

    /// <summary>
    /// The paths (<c>Kind/variant.field</c>) with neither a consumer (a record member that a declared product reader reads), nor a
    /// refusal, nor a place in <see cref="KnownUnreadMembers"/> (a finding that is tracked, not passed silently).
    /// </summary>
    public static IReadOnlyList<string> Unread(IEnumerable<AssistantResponseContract> contracts, IReadOnlyDictionary<string, string>? readers = null) =>
        Map(contracts, readers).Where(d => d.Consumer is null && d.RefusalCode is null && d.KnownUnread is null).Select(d => d.Path).ToList();

    private static (Type? Record, PropertyInfo? Property) Member(AssistantProposalKind kind, string field)
    {
        if (!Records.TryGetValue(kind, out var record)) return (null, null);
        string member = Members.TryGetValue(kind + "." + field, out string? named) ? named : char.ToUpperInvariant(field[0]) + field[1..];
        return (record, record.GetProperty(member, BindingFlags.Public | BindingFlags.Instance));
    }
}
