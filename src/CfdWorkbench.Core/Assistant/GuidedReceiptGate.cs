namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The receipt gate of the guided features (Ruling 311 Q8): the newest intact, live, passing receipt for the configured provider,
/// endpoint and model decides, read through <see cref="AssistantEvalThresholds.KindOf"/> and <see cref="AssistantEvalThresholds.Unlocks"/>.
/// A failing receipt, an offline receipt, a receipt with a transport error or a tampered one unlocks nothing. The gate only reads
/// receipts; it never mints one (H6).
/// </summary>
public static class GuidedReceiptGate
{
    public const string LockedMessage =
        "Guided features need an eval v3 receipt for this model. Run the eval suite in Assistant settings. Manual CAD works without it.";

    /// <summary>The kind of the receipt that decides for <paramref name="settings"/>, or <see cref="AssistantReceiptKind.Unknown"/>.</summary>
    public static AssistantReceiptKind KindFor(AssistantSettings settings, string? modelIdOverride = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string origin = AssistantEvalSuite.CanonicalizeEndpointOrigin(settings.EndpointUrl ?? "");
        string model = string.IsNullOrWhiteSpace(modelIdOverride) ? (settings.ModelId ?? "").Trim() : modelIdOverride.Trim();
        if (origin.Length == 0 || model.Length == 0) return AssistantReceiptKind.Unknown;
        var latest = (settings.EvalReceipts ?? [])
            .Where(receipt => receipt.Mode == AssistantEvalMode.Live && receipt.ProviderKind == settings.ProviderKind &&
                              string.Equals(AssistantEvalSuite.CanonicalizeEndpointOrigin(receipt.EndpointOrigin), origin, StringComparison.OrdinalIgnoreCase) &&
                              string.Equals(receipt.ModelId, model, StringComparison.Ordinal) &&
                              AssistantEvalSuite.VerifyReceiptIntegrity(receipt))
            .MaxBy(receipt => receipt.EvaluatedAtUtc);
        if (latest is null || !latest.AllActiveItemsMetThreshold) return AssistantReceiptKind.Unknown;
        if (latest.CaseResults?.Any(c => c.OutcomeKind == AssistantEvalCaseOutcomeKind.TransportError) == true) return AssistantReceiptKind.Unknown;
        return AssistantEvalThresholds.KindOf(latest.EvalThresholdsVersion);
    }

    /// <summary>Whether the deciding receipt unlocks <paramref name="features"/>.</summary>
    public static bool Unlocks(AssistantSettings settings, AssistantFeatureSet features, string? modelIdOverride = null) =>
        AssistantEvalThresholds.Unlocks(KindFor(settings, modelIdOverride), features);
}
