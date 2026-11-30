using CfdWorkbench.Core.Assistant;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Pure zero-I/O Core tests for Option B Live Evaluation Gate Hardening (docs/design/byok-assistants.md §7,
/// docs/proof/assistant-live-eval Findings 2-4): typed TransportError vs ModelFailure case outcomes,
/// per-case integrity hashing, legacy receipt backwards compatibility, fail-closed eligibility on transport
/// errors, secret/path redaction in diagnostic reasons, and eval-06 attribution stabilization without
/// weakening the 1.00 precision floor.
/// </summary>
internal static class EvalGateHardeningTests
{
    internal static void Run()
    {
        Check("EvalGate_ScoreTransportFailure_ClassifiesTransportError_AndScrubsSecretsAndPaths", ScoreTransportFailureAndRedaction);
        Check("EvalGate_CheckModelEligibility_DistinguishesTransportErrorFromModelFailure_AlwaysFailsClosed", EligibilityTransportVsModelFailure);
        Check("EvalGate_CaseResultsIntegrity_TamperFails_LegacyReceiptWithoutCaseResultsStillVerifies", CaseResultsIntegrityAndLegacyCompat);
        Check("EvalGate_Eval06AttributionStabilization_CorpusIdsAccepted_UnresolvedStillRefused", Eval06AttributionStabilization);
    }

    private static void ScoreTransportFailureAndRedaction()
    {
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var c01 = suite.SelectMany(i => i.Cases).Single(c => c.CaseId == "c01-setup-seed");
        const string canaryKey = "sk-ant-eval-gate-canary-9988776655";
        string fakeUserPath = string.Concat("C:", "\\Us", "ers\\evaluser\\secrets\\key.txt");
        string fakeHost = string.Concat("DESK", "TOP-7K9P2Q1");
        var redaction = new RedactionContext(canaryKey, [], [], ["evaluser"], [fakeHost]);

        string[] codes =
        [
            "ASSISTANT-HTTP-404",
            "ASSISTANT-TIMEOUT",
            "ASSISTANT-RESPONSE-TRUNCATED",
            "ASSISTANT-MODEL-REFUSED",
            "ASSISTANT-RESPONSE-REFUSED"
        ];

        foreach (string code in codes)
        {
            var res = AssistantEvalSuite.ScoreTransportFailure(
                c01,
                code,
                $"Error {code} with key={canaryKey} at {fakeUserPath} on {fakeHost}",
                durationMs: 412,
                redaction: redaction);

            Equal(c01.CaseId, res.CaseId);
            Equal(c01.ItemId, res.ItemId);
            Equal(true, res.SentToModel);
            Equal(AssistantEvalCaseOutcomeKind.TransportError, res.OutcomeKind);
            Equal(false, res.Passed);
            Equal(code, res.ErrorCode);
            Equal((long?)412, res.DurationMs);
            Equal(false, res.Reason.Contains(canaryKey, StringComparison.Ordinal));
            Equal(false, res.Reason.Contains("evaluser", StringComparison.OrdinalIgnoreCase));
            Equal(false, res.Reason.Contains(fakeHost, StringComparison.Ordinal));
            Equal(true, res.Reason.Contains("[REDACTED_SECRET]", StringComparison.Ordinal));
            Equal(true, res.Reason.Contains("[REDACTED_PATH]", StringComparison.Ordinal));
        }
    }

    private static void EligibilityTransportVsModelFailure()
    {
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var settings = AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = "https://api.anthropic.com",
            ModelId = "claude-fable-5-2"
        };

        var allCases = suite.Where(i => !i.Reserved).SelectMany(i => i.Cases).ToArray();
        var c01 = allCases.Single(c => c.CaseId == "c01-setup-seed");
        var c06 = allCases.Single(c => c.CaseId == "c06-valid-citation");

        // 1. Live receipt with HTTP 404 transport error -> TransportErrorStatusLabel, NEVER FailedThresholdStatusLabel, fail-closed.
        var transportCases = allCases.Select(c => c.CaseId == c01.CaseId
            ? AssistantEvalSuite.ScoreTransportFailure(c, "ASSISTANT-HTTP-404", "Provider returned HTTP 404: model not found", 120)
            : new AssistantEvalCaseResult(c.CaseId, c.ItemId, AssistantEvalSuite.SentToModelWhenLive(c),
                AssistantEvalCaseOutcomeKind.Passed, true, null, "Validated as Shown.", 100)).ToArray();

        var transportItems = BuildItemResultsFromCases(suite, transportCases);
        var transportReceipt = AssistantEvalSuite.BuildReceipt(
            settings.ProviderKind,
            settings.EndpointUrl,
            settings.ModelId,
            new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero),
            transportItems,
            AssistantEvalMode.Live,
            caseResults: transportCases);

        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(transportReceipt));
        var transportElig = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [transportReceipt] });
        Equal(false, transportElig.ProposalsEnabled);
        Equal(true, transportElig.HasTransportError);
        Equal(AssistantEvalSuite.TransportErrorStatusLabel, transportElig.StatusLabel);
        Equal(true, transportElig.StatusLabel != AssistantEvalSuite.FailedThresholdStatusLabel);
        Equal(1, transportElig.TransportErrorCodes!.Count);
        Equal("ASSISTANT-HTTP-404", transportElig.TransportErrorCodes[0]);
        Equal(1, transportElig.FailingCases!.Count);
        Equal(c01.CaseId, transportElig.FailingCases[0].CaseId);

        // 2. Fail-closed defense in depth: even if all aggregate items met threshold (e.g. a soft threshold),
        // any TransportError in CaseResults MUST keep ProposalsEnabled == false and report TransportErrorStatusLabel.
        var allMetItems = suite.Select(i => i.Reserved
            ? new AssistantEvalItemResult(i.ItemId, i.Title, 0, 0, 0.0, i.Threshold, true, false)
            : new AssistantEvalItemResult(i.ItemId, i.Title, i.Cases.Count, i.Cases.Count, 1.0, i.Threshold, false, true)).ToArray();
        var transportDespiteAllMet = AssistantEvalSuite.BuildReceipt(
            settings.ProviderKind,
            settings.EndpointUrl,
            settings.ModelId,
            new DateTimeOffset(2026, 11, 30, 10, 1, 0, TimeSpan.Zero),
            allMetItems,
            AssistantEvalMode.Live,
            caseResults: transportCases);
        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(transportDespiteAllMet));
        var stillBlocked = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [transportDespiteAllMet] });
        Equal(false, stillBlocked.ProposalsEnabled);
        Equal(true, stillBlocked.HasTransportError);
        Equal(AssistantEvalSuite.TransportErrorStatusLabel, stillBlocked.StatusLabel);

        // 3. Pure ModelFailure (zero TransportError) -> FailedThresholdStatusLabel + FailingCases carries exact reason.
        var modelFailCases = allCases.Select(c => c.CaseId == c06.CaseId
            ? new AssistantEvalCaseResult(c.CaseId, c.ItemId, true, AssistantEvalCaseOutcomeKind.ModelFailure, false,
                "unsupported-numeral", "Expected Shown, got Withheld (unsupported-numeral).", 250)
            : new AssistantEvalCaseResult(c.CaseId, c.ItemId, AssistantEvalSuite.SentToModelWhenLive(c),
                AssistantEvalCaseOutcomeKind.Passed, true, null, "Validated as Shown.", 100)).ToArray();

        var modelFailItems = BuildItemResultsFromCases(suite, modelFailCases);
        var modelFailReceipt = AssistantEvalSuite.BuildReceipt(
            settings.ProviderKind,
            settings.EndpointUrl,
            settings.ModelId,
            new DateTimeOffset(2026, 11, 30, 10, 2, 0, TimeSpan.Zero),
            modelFailItems,
            AssistantEvalMode.Live,
            caseResults: modelFailCases);

        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(modelFailReceipt));
        var modelFailElig = AssistantEvalSuite.CheckModelEligibility(settings with { EvalReceipts = [modelFailReceipt] });
        Equal(false, modelFailElig.ProposalsEnabled);
        Equal(false, modelFailElig.HasTransportError);
        Equal(AssistantEvalSuite.FailedThresholdStatusLabel, modelFailElig.StatusLabel);
        Equal(0, modelFailElig.TransportErrorCodes!.Count);
        Equal(1, modelFailElig.FailingCases!.Count);
        Equal(c06.CaseId, modelFailElig.FailingCases[0].CaseId);
        Equal("unsupported-numeral", modelFailElig.FailingCases[0].ErrorCode);
    }

    private static void CaseResultsIntegrityAndLegacyCompat()
    {
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var passingItems = suite.Select(i => i.Reserved
            ? new AssistantEvalItemResult(i.ItemId, i.Title, 0, 0, 0.0, i.Threshold, true, false)
            : new AssistantEvalItemResult(i.ItemId, i.Title, i.Cases.Count, i.Cases.Count, 1.0, i.Threshold, false, true)).ToArray();

        // 1. Legacy receipt without CaseResults (null) still verifies cleanly and enables proposals.
        var legacy = AssistantEvalSuite.BuildReceipt(
            AssistantProviderKind.Anthropic,
            "https://api.anthropic.com",
            "claude-fable-5-2",
            new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero),
            passingItems,
            AssistantEvalMode.Live);
        Equal(true, legacy.CaseResults is null);
        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(legacy));
        var settings = AssistantSettings.CreateDefault() with { EvalReceipts = [legacy] };
        var legacyElig = AssistantEvalSuite.CheckModelEligibility(settings);
        Equal(true, legacyElig.ProposalsEnabled);
        Equal(AssistantEvalSuite.EvaluatedStatusLabel, legacyElig.StatusLabel);
        Equal(false, legacyElig.HasTransportError);

        // 2. Receipt with CaseResults detects tampering on OutcomeKind, Passed, ErrorCode, Reason, or missing case.
        var c01 = suite.SelectMany(i => i.Cases).Single(c => c.CaseId == "c01-setup-seed");
        var caseList = new[]
        {
            AssistantEvalSuite.ScoreTransportFailure(c01, "ASSISTANT-TIMEOUT", "Request timed out after 90 s.", 90_000)
        };
        var withCases = AssistantEvalSuite.BuildReceipt(
            AssistantProviderKind.Anthropic,
            "https://api.anthropic.com",
            "claude-fable-5-2",
            new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.Zero),
            passingItems,
            AssistantEvalMode.Live,
            caseResults: caseList);
        Equal(true, AssistantEvalSuite.VerifyReceiptIntegrity(withCases));

        // Flipping OutcomeKind TransportError -> ModelFailure must break integrity.
        var flippedKind = withCases with { CaseResults = [caseList[0] with { OutcomeKind = AssistantEvalCaseOutcomeKind.ModelFailure }] };
        Equal(false, AssistantEvalSuite.VerifyReceiptIntegrity(flippedKind));

        // Flipping Passed false -> true must break integrity.
        var flippedPassed = withCases with { CaseResults = [caseList[0] with { OutcomeKind = AssistantEvalCaseOutcomeKind.Passed, Passed = true }] };
        Equal(false, AssistantEvalSuite.VerifyReceiptIntegrity(flippedPassed));

        // Altering ErrorCode must break integrity.
        var alteredCode = withCases with { CaseResults = [caseList[0] with { ErrorCode = "ASSISTANT-HTTP-404" }] };
        Equal(false, AssistantEvalSuite.VerifyReceiptIntegrity(alteredCode));

        // Altering Reason must break integrity.
        var alteredReason = withCases with { CaseResults = [caseList[0] with { Reason = "Forged reason" }] };
        Equal(false, AssistantEvalSuite.VerifyReceiptIntegrity(alteredReason));

        // Stripping CaseResults back to null must break integrity.
        var stripped = withCases with { CaseResults = null };
        Equal(false, AssistantEvalSuite.VerifyReceiptIntegrity(stripped));
    }

    private static void Eval06AttributionStabilization()
    {
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var eval06 = suite.Single(i => i.ItemId == "eval-06-attribution-precision");
        Equal(1.00, eval06.Threshold);

        var c06Valid = eval06.Cases.Single(c => c.CaseId == "c06-valid-citation");
        var c06Unresolved = eval06.Cases.Single(c => c.CaseId == "c06-unresolved-citation");
        Equal(true, c06Valid.ExpectShown);
        Equal(false, c06Unresolved.ExpectShown);

        // Prompt keeps the original core task and explicitly warns against derived arithmetic / sign flips.
        Equal(true, c06Valid.Prompt.Contains("Summarize sigma vs -Cp_min.", StringComparison.Ordinal));
        Equal(true, c06Valid.Prompt.Contains("verbatim", StringComparison.OrdinalIgnoreCase));

        // AnalysisExplanation contract explicitly warns against derived differences/ratios/snippet numerals.
        string contractText = AssistantResponseContracts.For(AssistantProposalKind.AnalysisExplanation).RenderPromptText();
        Equal(true, contractText.Contains("differences", StringComparison.OrdinalIgnoreCase));
        Equal(true, contractText.Contains("ratios", StringComparison.OrdinalIgnoreCase));

        // Valid live reply citing another verified corpus snippet (e.g. kb:analysis-vlm-strip attached by BM25) MUST pass!
        const string replyCitingAnotherCorpusSnippet =
            """{"kind":"explanation","text":"In run-eval-1 at 9.5 m/s, sigma 1.24 exceeds -Cp_min 0.91.","citations":["run-eval-1","kb:analysis-vlm-strip"]}""";
        var validOutcome = AssistantEvalSuite.ScoreCaseResponse(c06Valid, replyCitingAnotherCorpusSnippet);
        Equal(true, validOutcome.Passed);

        // Unresolved knowledge ID and hallucinated run ID MUST remain 100% refused!
        const string badKbReply =
            """{"kind":"explanation","text":"In run-eval-1 at 9.5 m/s, sigma 1.24 exceeds -Cp_min 0.91.","citations":["run-eval-1","kb:does-not-exist"]}""";
        Equal(false, AssistantEvalSuite.ScoreCaseResponse(c06Valid, badKbReply).Passed);

        const string badRunReply =
            """{"kind":"explanation","text":"In run-eval-1 at 9.5 m/s, sigma 1.24 exceeds -Cp_min 0.91.","citations":["run-does-not-exist","kb:analysis-cavitation-screen"]}""";
        Equal(false, AssistantEvalSuite.ScoreCaseResponse(c06Valid, badRunReply).Passed);

        // Negative fixture cases for unresolved kb id and hallucinated run id pass when refused.
        Equal(true, AssistantEvalSuite.ScoreCaseResponse(c06Unresolved, c06Unresolved.ExpectedRawResponse).Passed);
        var c06BadRun = eval06.Cases.Single(c => c.CaseId == "c06-hallucinated-run-citation");
        Equal(false, c06BadRun.ExpectShown);
        Equal(true, AssistantEvalSuite.ScoreCaseResponse(c06BadRun, c06BadRun.ExpectedRawResponse).Passed);
    }

    private static IReadOnlyList<AssistantEvalItemResult> BuildItemResultsFromCases(
        IReadOnlyList<AssistantEvalItemDefinition> suite,
        IReadOnlyList<AssistantEvalCaseResult> cases)
    {
        var byItem = cases.GroupBy(c => c.ItemId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        return suite.Select(item =>
        {
            if (item.Reserved)
                return new AssistantEvalItemResult(item.ItemId, item.Title, 0, 0, 0.0, item.Threshold, true, false);
            var itemCases = byItem.TryGetValue(item.ItemId, out var arr) ? arr : [];
            int passed = itemCases.Count(c => c.Passed);
            int total = itemCases.Length;
            double rate = total > 0 ? (double)passed / total : 0.0;
            return new AssistantEvalItemResult(item.ItemId, item.Title, passed, total, rate, item.Threshold, false, total > 0 && rate + 1e-12 >= item.Threshold);
        }).ToArray();
    }
}
