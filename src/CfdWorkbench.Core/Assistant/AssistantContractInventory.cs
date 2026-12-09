namespace CfdWorkbench.Core.Assistant;

/// <summary>One response field and where it goes: the typed member that carries it out of validation, or the typed refusal.</summary>
public sealed record ContractFieldDisposition(string Path, string? Consumer, string? RefusalCode);

/// <summary>
/// FR-003 (Ruling 311 Q9): the inventory of every root field of every response contract. A field is consumed when the validated
/// record of its kind has a member for it; a field nothing reads is a defect (the reply carries data the product drops).
/// </summary>
public static class AssistantContractInventory
{
    public static IReadOnlyList<ContractFieldDisposition> Map(IEnumerable<AssistantResponseContract> contracts) => throw new NotImplementedException();

    /// <summary>The paths (<c>Kind/variant.field</c>) with neither a consumer nor a refusal.</summary>
    public static IReadOnlyList<string> Unread(IEnumerable<AssistantResponseContract> contracts) =>
        Map(contracts).Where(d => d.Consumer is null && d.RefusalCode is null).Select(d => d.Path).ToList();
}
