using System.Text.Json;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The guided assistant's validators (pure, no I/O): the grounded Q&amp;A reply (<see cref="AssistantProposalKind.ContextualQa"/>,
/// AI-03 numerals from context, LAB-01 claims, resolved citations).
/// </summary>
public static class GuidedAssistantValidators
{
    public static AssistantResponseValidation ValidateContextualQa(string rawJson, AssistantValidationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!AssistantValidators.TryParseStrictObject(rawJson, out var doc, out var parseError))
            return parseError!;
        using (doc!)
        {
            var root = doc.RootElement;
            var allowed = AssistantResponseContracts.For(AssistantProposalKind.ContextualQa).Single.RootFieldNames;
            foreach (var property in root.EnumerateObject())
            {
                if (AssistantValidators.ForbiddenGeometryOrPhysicsFields.Contains(property.Name))
                    return AssistantValidators.Refused("forbidden-field:" + property.Name,
                        $"Proposal refused: field '{property.Name}' is not allowed in an answer.", input.FallbackText);
                if (!allowed.Contains(property.Name))
                    return AssistantValidators.Refused("extra-field:" + property.Name,
                        $"Proposal refused: unknown field '{property.Name}' in contextual-qa.", input.FallbackText);
            }
            if (!AssistantValidators.TryGetRequiredString(root, "kind", out string kind) || kind != "contextual-qa")
                return AssistantValidators.Refused("invalid-kind", "Proposal refused: kind must be 'contextual-qa'.", input.FallbackText);
            if (!AssistantValidators.TryGetRequiredString(root, "text", out string text))
                return AssistantValidators.Withheld("empty-text", "Response withheld: the answer is empty.", input.FallbackText);
            if (!AssistantValidators.TryResolveCitations(root, input, out var citations, out var citedLines, out string citationError))
                return AssistantValidators.Withheld("unresolved-citation", citationError, input.FallbackText);
            if (AssistantValidators.CheckExplanationTextSafety(text, input, citedLines) is { } unsafeText)
                return unsafeText;
            if (!TryReadDisclosures(root, input, out var disclosures, out var disclosureError))
                return disclosureError!;

            return new AssistantResponseValidation(
                Verdict: SolverSetup.AssistantVerdict.Shown,
                Disposition: ProposalDisposition.Pending,
                Reason: "ok",
                Message: "Answer checked against the shared context.",
                DisplayText: text,
                Citations: citations,
                ContextualQa: new ContextualQaProposal(text, citations, disclosures, input.CurrentAcceptedId));
        }
    }

    private static bool TryReadDisclosures(JsonElement root, AssistantValidationInput input, out List<string> disclosures,
        out AssistantResponseValidation? error)
    {
        disclosures = [];
        error = null;
        if (!root.TryGetProperty("disclosures", out var element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.Array)
        {
            error = AssistantValidators.Refused("invalid-field:disclosures", "Proposal refused: disclosures must be a list of text.", input.FallbackText);
            return false;
        }
        foreach (var item in element.EnumerateArray())
        {
            string? value = item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null;
            if (string.IsNullOrEmpty(value))
            {
                error = AssistantValidators.Refused("invalid-field:disclosures", "Proposal refused: each disclosure must be non-empty text.", input.FallbackText);
                return false;
            }
            var lint = Lab01CopyLint.CheckText(value);
            if (!lint.Passed)
            {
                error = AssistantValidators.Withheld("lab01-forbidden-claim",
                    $"Response withheld: the disclosure claims '{lint.Violations[0].Snippet}'.", input.FallbackText);
                return false;
            }
            disclosures.Add(value);
        }
        return true;
    }
}
