using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.Assistant;

/// <summary>Foil model identity. No unchecked constructor, writable value or string conversion.</summary>
public sealed record FrontierModelId
{
    public const string Refusal = "WING-COUNCIL-NONFRONTIER";
    private FrontierModelId(string value) => Value = value;
    public string Value { get; }

    public static bool ValidGeminiSegment(string? id) => id is not null && id != "." &&
        !id.Contains("..", StringComparison.Ordinal) && Regex.IsMatch(id, @"\A[A-Za-z0-9._-]{1,128}\z");

    public static string DefaultFor(AssistantProviderKind kind) => kind switch
    {
        AssistantProviderKind.Anthropic => AssistantSettings.DefaultModelId,
        AssistantProviderKind.OpenAiCompatible => "gpt-6.3-astra",
        AssistantProviderKind.GoogleGemini => "gemini-4-carbon",
        AssistantProviderKind.XaiGrok => "grok-4.7",
        _ => throw new ContractError(AssistantSettings.UnknownProviderCode)
    };

    public static FrontierModelId Resolve(AssistantSettings settings, bool council = false) =>
        Resolve(settings, council, out _);

    internal static FrontierModelId Resolve(AssistantSettings settings, bool council, out AssistantModelEvalReceipt? receipt)
    {
        string id = settings.ModelId;
        var provider = settings.ProviderKind;
        string curated = DefaultFor(provider);
        if (!settings.HasActiveProfile || string.IsNullOrWhiteSpace(id) || id.Trim() != id ||
            Regex.IsMatch(id, @"haiku|(?<!ge)mini|nano|flash|lite|small|instant|grok-(?:[a-z0-9._-]*-)?fast", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            settings.Providers.Any(p => string.Equals(p.OptionalFastModelId?.Trim(), id, StringComparison.OrdinalIgnoreCase)))
            throw new ContractError(Refusal);
        if (provider == AssistantProviderKind.GoogleGemini && !ValidGeminiSegment(id))
            throw new ContractError("ASSISTANT-MODEL-ID-INVALID");

        bool custom = id != curated && !(provider == AssistantProviderKind.Anthropic && id == "claude-opus-5-5");
        receipt = null;
        if (council || custom)
        {
            var v3 = settings.EvalReceipts.Where(r => r.EvalThresholdsVersion == AssistantEvalSuite.EvalThresholdsVersion).ToArray();
            var status = AssistantEvalSuite.CheckModelEligibility(settings, v3, id);
            if (!status.ProposalsEnabled || status.MatchingReceipt == null)
                throw new ContractError("ASSISTANT-UNEVALUATED");
            receipt = status.MatchingReceipt;
        }
        return new(id);
    }
}
