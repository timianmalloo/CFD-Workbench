using CfdWorkbench.Core.Notebook;
using System.Reflection;

namespace CfdWorkbench.Core.Assistant;

/// <summary>One response field and where it goes: the typed member that carries it out of validation, or the typed refusal.</summary>
public sealed record ContractFieldDisposition(string Path, string? Consumer, string? RefusalCode);

/// <summary>
/// FR-003 (Ruling 311 Q9): the inventory of every root field of every response contract. A field is consumed when the validated
/// record of its kind has a member for it (the field name in PascalCase, or the named member below); a field nothing reads is a
/// defect (the reply carries data the product drops). <c>tier: cfd</c> is the one typed refusal; W6 round 3 admits it only for
/// FR-038's one-point 2D-section check.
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

    public static IReadOnlyList<ContractFieldDisposition> Map(IEnumerable<AssistantResponseContract> contracts)
    {
        var map = new List<ContractFieldDisposition>();
        foreach (var contract in contracts)
        foreach (var variant in contract.Variants)
        foreach (var field in variant.Fields)
        {
            string path = $"{contract.Kind}/{variant.Label}.{field.Name}";
            string? consumer = field.Name == "kind" ? "AssistantValidators.ValidateResponse (discriminator)"
                : Gates.TryGetValue(path, out string? gate) ? "AssistantValidators (gate of " + gate + ")"
                : Consumer(contract.Kind, field.Name);
            string? refusal = Refusals.TryGetValue(path, out string? code) ? code : null;
            map.Add(new(refusal is null ? path : path + "=cfd", consumer, refusal));
        }
        return map;
    }

    /// <summary>The paths (<c>Kind/variant.field</c>) with neither a consumer nor a refusal.</summary>
    public static IReadOnlyList<string> Unread(IEnumerable<AssistantResponseContract> contracts) =>
        Map(contracts).Where(d => d.Consumer is null && d.RefusalCode is null).Select(d => d.Path).ToList();

    private static string? Consumer(AssistantProposalKind kind, string field)
    {
        if (!Records.TryGetValue(kind, out var record)) return null;
        string member = Members.TryGetValue(kind + "." + field, out string? named) ? named : char.ToUpperInvariant(field[0]) + field[1..];
        return record.GetProperty(member, BindingFlags.Public | BindingFlags.Instance) is null ? null : record.Name + "." + member;
    }
}
