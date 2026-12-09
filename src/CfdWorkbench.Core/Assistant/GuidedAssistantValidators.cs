using System.Text.Json;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The guided assistant's validators (pure, no I/O): the grounded Q&amp;A reply (<see cref="AssistantProposalKind.ContextualQa"/>,
/// AI-03 numerals from context, LAB-01 claims, resolved citations).
/// </summary>
public static class GuidedAssistantValidators
{
    public static AssistantResponseValidation ValidateContextualQa(string rawJson, AssistantValidationInput input) =>
        throw new NotImplementedException();
}
