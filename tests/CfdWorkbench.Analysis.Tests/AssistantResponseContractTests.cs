using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Results;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Controls for defect classes LLM-CONTRACT-ENFORCED-NOT-SENT and EVAL-GATE-SCORES-OWN-FIXTURES
/// (docs/investigations/notebook-schema-refusal.md, P1-P4): the reply contract and the validation context reach the wire,
/// an offline eval never enables proposals, a live eval sends the model what it is scored on, and the transport reports a
/// truncated or refused reply instead of passing it to the validator.
/// </summary>
internal static partial class AssistantServiceTests
{
    private static void RunResponseContractChecks()
    {
        Check("AssistantContract_EveryKindPayloadCarriesItsContract", EveryKindPayloadCarriesItsContract);
        Check("AssistantContract_ValidationContextReachesPayloadAsQuotedData", ValidationContextReachesPayloadAsQuotedData);
        Check("AssistantContract_EveryPreviewSiteNamesItsValidationContext", EveryPreviewSiteNamesItsValidationContext);
        Check("AssistantContract_OnlyBuildOfflinePreviewBuildsAWirePayload", OnlyBuildOfflinePreviewBuildsAWirePayload);
        Check("AssistantContract_EveryExampleIsShownAndMatchesItsSchema", EveryExampleIsShownAndMatchesItsSchema);
        Check("AssistantContract_FoilReqGrammarMatchesSpec", FoilReqGrammarMatchesSpec);
        Check("AssistantEval_OfflineRunIsASelfTestThatNeverEnablesProposals",
            () => OfflineRunNeverEnablesProposalsAsync().GetAwaiter().GetResult());
        Check("AssistantEval_LiveRunSendsContractAndContextForModelCasesOnly",
            () => LiveRunSendsContractAndContextAsync().GetAwaiter().GetResult());
        Check("AssistantTransport_TruncatedOrRefusedReplyIsATypedError",
            () => TruncatedOrRefusedReplyIsATypedErrorAsync().GetAwaiter().GetResult());
        Check("AssistantTransport_NativeJsonSchemaOnlyForSupportedAnthropicModels",
            () => NativeJsonSchemaOnlyForSupportedModelsAsync().GetAwaiter().GetResult());
        Check("AssistantEval_LabelScorerJudgesLabelsNotTheFixtureShape", LabelScorerJudgesLabelsNotTheFixtureShape);
        Check("AssistantSettings_DefaultTokenCapCoversAMeasuredDecompReply", DefaultTokenCapCoversAMeasuredDecompReply);
        Check("AssistantSettings_DefaultModelIsLiveConfirmedAndUsesNativeSchema", DefaultModelIsLiveConfirmedAndUsesNativeSchema);
        Check("AssistantSettings_DefaultTimeoutCoversTheDefaultModelsSlowestMeasuredCall", DefaultTimeoutCoversTheDefaultModelsSlowestMeasuredCall);
        Check("AssistantTransport_TimeoutClampIsTheSettingsRange", TimeoutClampIsTheSettingsRange);
        Check("AssistantEval_EveryAnswerKeyConstraint_AppearsInCanonicalWirePreview", EveryAnswerKeyConstraintAppearsInCanonicalWirePreview);
    }

    /// <summary>
    /// The first default, claude-sonnet-4-5, returned HTTP 404 for the operator's key. claude-fable-5-2 passed every live
    /// case (docs/proof/assistant-live-eval runs 6-7, 2026-11-30); the operator chose it over claude-sonnet-5-5 the same day.
    /// </summary>
    private static void DefaultModelIsLiveConfirmedAndUsesNativeSchema()
    {
        var defaults = AssistantSettings.CreateDefault();
        Equal("claude-fable-5-2", defaults.ModelId, "default model id");
        Equal(true, ByokLlmTransport.SupportsNativeJsonSchema(defaults.ModelId), "the default model gets the native JSON schema");
    }

    /// <summary>
    /// On grok-4.7 the live c11-valid-delta-admitted-gen reasoning call took 124.9 s (7,108 reasoning_tokens + 442 output tokens = 7,550 tokens)
    /// and timed out under the legacy 90 s default / 120 s ceiling (2026-12-23 cross-provider live eval investigation).
    /// Defaults keep at least 2x headroom over measured frontier reasoning latency and combined reasoning + output token usage.
    /// </summary>
    private static void DefaultTimeoutCoversTheDefaultModelsSlowestMeasuredCall()
    {
        const double measuredSlowestCallSeconds = 124.9;
        Equal(true, AssistantSettings.DefaultTimeoutSeconds >= 2 * measuredSlowestCallSeconds,
            $"default timeout {AssistantSettings.DefaultTimeoutSeconds} s must be >= 2 x {measuredSlowestCallSeconds} s");
        Equal(true, AssistantSettings.DefaultTimeoutSeconds <= AssistantSettings.MaxTimeoutSeconds, "default within the settings range");
        Equal(true, AssistantSettings.MaxTimeoutSeconds >= 360, "max timeout supports >= 360 s for custom reasoning budgets");
        Equal(AssistantSettings.DefaultTimeoutSeconds, AssistantSettings.CreateDefault().TimeoutSeconds, "CreateDefault uses the default");
        Equal(true, AssistantSettings.DefaultPerRequestMaxTokens >= 2 * 7_550, "token cap covers measured 7,550 combined reasoning+output tokens twice");
        Equal(true, AssistantSettings.MaxPerRequestMaxTokens >= 32_768, "max token cap supports 32,768 tokens");
    }

    private static void EveryAnswerKeyConstraintAppearsInCanonicalWirePreview()
    {
        var store = new InMemorySettingsStore(AssistantSettings.CreateDefault());
        var service = NewOfflineService(store);
        var settings = store.Current;
        var casesById = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved)
            .SelectMany(i => i.Cases)
            .ToDictionary(c => c.CaseId, StringComparer.Ordinal);

        string WireOf(string caseId)
        {
            var c = casesById[caseId];
            var prepared = service.BuildOfflinePreview(
                new AssistantPreviewRequest(
                    c.Area,
                    c.ProposalKind,
                    AssistantService.EvalSystemPrompt,
                    c.Prompt,
                    ValidationContext: c.ValidationInput),
                settings,
                RedactionContext.Empty);
            return prepared.Payload.CanonicalWirePreview;
        }

        string UserOf(string caseId)
        {
            var c = casesById[caseId];
            var prepared = service.BuildOfflinePreview(
                new AssistantPreviewRequest(
                    c.Area,
                    c.ProposalKind,
                    AssistantService.EvalSystemPrompt,
                    c.Prompt,
                    ValidationContext: c.ValidationInput),
                settings,
                RedactionContext.Empty);
            return prepared.Payload.UserPrompt;
        }

        // c02: "Surf foil for 80 kg rider." + Stated/Inferred/Defaulted rules
        string c02 = WireOf("c02-provenance-tags");
        foreach (string token in new[] { "80", "Surf", "Stated" })
            Equal(true, c02.Contains(token, StringComparison.Ordinal), $"c02 wire preview missing '{token}'");

        // Class control (VALIDATION-CONTEXT-OMITS-REQUIRED-SCHEMA-IDS): every positive eval case whose contract requires
        // context-bound identifiers (CaseDiff failedRunId + targetExperimentId, GeometryEdit baseAcceptedId,
        // AnalysisExplanation cited run id, ResultsExplanation sampleRunId) must deliver those identifiers in UserPrompt
        // (quoted validation-context or user text), NEVER relying on the model copying dummy IDs from SystemPrompt's Example.
        foreach (var c in casesById.Values.Where(x => x.ExpectShown))
        {
            string userWire = UserOf(c.CaseId);
            using var expectedDoc = JsonDocument.Parse(c.ExpectedRawResponse);
            var root = expectedDoc.RootElement;
            if (c.ProposalKind == AssistantProposalKind.CaseDiff)
            {
                string failedRunId = root.GetProperty("failedRunId").GetString()!;
                string targetExpId = root.GetProperty("targetExperimentId").GetString()!;
                Equal(true, userWire.Contains($"Failed run id (use as failedRunId): {failedRunId}", StringComparison.Ordinal),
                    $"{c.CaseId}: UserPrompt validation-context missing failedRunId '{failedRunId}' (must not rely on system Example)");
                Equal(true, userWire.Contains($"Target experiment id (use as targetExperimentId): {targetExpId}", StringComparison.Ordinal),
                    $"{c.CaseId}: UserPrompt validation-context missing targetExperimentId '{targetExpId}' (must not rely on system Example)");
            }
            else if (c.ProposalKind == AssistantProposalKind.GeometryEdit)
            {
                string baseId = root.GetProperty("baseAcceptedId").GetString()!;
                Equal(true, userWire.Contains(baseId, StringComparison.Ordinal),
                    $"{c.CaseId}: UserPrompt validation-context missing baseAcceptedId '{baseId}'");
            }
            else if (c.ProposalKind == AssistantProposalKind.ResultsExplanation &&
                     root.TryGetProperty("sampleRunId", out var sri) && sri.ValueKind == JsonValueKind.String)
            {
                Equal(true, userWire.Contains(sri.GetString()!, StringComparison.Ordinal),
                    $"{c.CaseId}: UserPrompt validation-context missing sampleRunId '{sri.GetString()}'");
            }
        }

        // c10: 90 kg, advanced, waves, 950 cm, plus explicit contract rule for 'hard' envelope bounds and '@flagged' + 'open_questions' unit-typo handling
        string c10 = WireOf("c10-f4-orca-unit-typo");
        foreach (string token in new[] { "90", "advanced", "950 cm", "hard", "@flagged", "open_questions" })
            Equal(true, c10.Contains(token, StringComparison.Ordinal), $"c10 wire preview missing '{token}'");
        Equal(true, c10.Contains("less than", StringComparison.OrdinalIgnoreCase) &&
                    c10.Contains("hard", StringComparison.Ordinal) &&
                    c10.Contains("implausible", StringComparison.OrdinalIgnoreCase),
            "c10 RequirementDecomp contract must explicitly state hard bound mapping and implausible-unit @flagged + open_questions rule");

        // c11: CandidateBoundsKey(C11Brief) scores max_span <= 950 mm, max_chord <= 160 mm, min_tip_chord >= 40 mm — EVERY bound must reach the wire!
        string c11 = WireOf("c11-valid-delta-admitted-gen");
        foreach (string token in new[] { "930", "845", "950", "160", "40", "cfdw-surf-118", "cfdw-surf-105" })
            Equal(true, c11.Contains(token, StringComparison.Ordinal), $"c11 wire preview missing scored bound '{token}'");

        // c15-loop-goal & c15-loop-candidate: 85 kg, intermediate, wingfoil freerider, 900 mm hard span cap
        string c15Goal = WireOf("c15-loop-goal");
        foreach (string token in new[] { "85", "intermediate", "900", "hard" })
            Equal(true, c15Goal.Contains(token, StringComparison.Ordinal), $"c15-loop-goal wire preview missing '{token}'");

        string c15Cand = WireOf("c15-loop-candidate");
        foreach (string token in new[] { "900", "1000", "cfdw-surf-118", "cfdw-surf-105" })
            Equal(true, c15Cand.Contains(token, StringComparison.Ordinal), $"c15-loop-candidate wire preview missing '{token}'");
    }

    /// <summary>The transport clamps a request timeout to the same range the settings validate, not a second copy of it.</summary>
    private static void TimeoutClampIsTheSettingsRange()
    {
        Equal(AssistantSettings.MaxTimeoutSeconds, ByokLlmTransport.EffectiveTimeoutSeconds(AssistantSettings.MaxTimeoutSeconds + 500), "upper clamp");
        Equal(AssistantSettings.MinTimeoutSeconds, ByokLlmTransport.EffectiveTimeoutSeconds(1), "lower clamp");
        Equal(90, ByokLlmTransport.EffectiveTimeoutSeconds(90), "in range unchanged");
    }

    /// <summary>
    /// eval-02 scores label accuracy: the fields the prompt states are tagged Stated, and nothing else is. The first live run
    /// (docs/proof/assistant-live-eval, claude-sonnet-5-5) answered "Surf foil for 80 kg rider." correctly - purpose and mass
    /// Stated, its chosen profile Inferred, no defaulted field - and the old scorer refused it for lacking a Defaulted tag.
    /// </summary>
    private static void LabelScorerJudgesLabelsNotTheFixtureShape()
    {
        var c02 = AssistantEvalSuite.GetSuiteDefinition().SelectMany(i => i.Cases).Single(c => c.CaseId == "c02-provenance-tags");
        const string liveReply = """{"kind":"setup-seed","purpose":"surf","riderMassKg":80,"profileId":"cfdw-surf-105","provenance":[{"fieldName":"purpose","tag":"Stated","valueDisplay":"surf","reason":"User asked for a surf foil."},{"fieldName":"riderMassKg","tag":"Stated","valueDisplay":"80 kg","reason":"User gave the rider mass."},{"fieldName":"profileId","tag":"Inferred","valueDisplay":"cfdw-surf-105","reason":"Admitted surf-specific profile that matches the surf discipline."}]}""";
        var live = AssistantEvalSuite.ScoreCaseResponse(c02, liveReply);
        Equal(true, live.Passed, "a correct live reply passes label accuracy: " + live.Reason);
        Equal(true, AssistantEvalSuite.ScoreCaseResponse(c02, c02.ExpectedRawResponse).Passed, "the fixture still passes");

        string profileClaimedStated = liveReply.Replace(
            "\"fieldName\":\"profileId\",\"tag\":\"Inferred\"", "\"fieldName\":\"profileId\",\"tag\":\"Stated\"", StringComparison.Ordinal);
        Equal(true, profileClaimedStated != liveReply, "the mislabel mutation applied");
        Equal(false, AssistantEvalSuite.ScoreCaseResponse(c02, profileClaimedStated).Passed, "a field the prompt never named, tagged Stated, fails");

        string massInferred = liveReply.Replace(
            "\"fieldName\":\"riderMassKg\",\"tag\":\"Stated\"", "\"fieldName\":\"riderMassKg\",\"tag\":\"Inferred\"", StringComparison.Ordinal);
        Equal(true, massInferred != liveReply, "the missing-label mutation applied");
        Equal(false, AssistantEvalSuite.ScoreCaseResponse(c02, massInferred).Passed, "a stated field not tagged Stated fails");
    }

    /// <summary>
    /// The first live RequirementDecomp reply that validated needed 2,543 output tokens (claude-sonnet-5-5, 2026-11-30,
    /// docs/proof/assistant-live-eval); at the old 2,048 default it was cut off. The default keeps at least 2x that headroom.
    /// </summary>
    private static void DefaultTokenCapCoversAMeasuredDecompReply()
    {
        const int measuredDecompOutputTokens = 2_543;
        Equal(true, AssistantSettings.DefaultPerRequestMaxTokens >= 2 * measuredDecompOutputTokens,
            $"default cap {AssistantSettings.DefaultPerRequestMaxTokens} must be >= 2 x {measuredDecompOutputTokens}");
        Equal(AssistantSettings.DefaultPerRequestMaxTokens, AssistantSettings.CreateDefault().PerRequestMaxTokens, "CreateDefault uses the default");
    }

    /// <summary>
    /// Stores an all-passing Live receipt for the store's current provider/endpoint and <paramref name="modelId"/> (default: the
    /// settings model). Tests that exercise a proposal path use it as a precondition; the live eval itself is proven by
    /// AssistantEval_LiveRunSendsContractAndContextForModelCasesOnly.
    /// </summary>
    internal static async Task<AssistantModelEvalReceipt> SeedPassingLiveReceiptAsync(IAssistantSettingsStore store, string? modelId = null)
    {
        var settings = (await store.LoadSettingsAsync()).Settings;
        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Select(def => def.Reserved
                ? new AssistantEvalItemResult(def.ItemId, def.Title, 0, 0, 0.0, def.Threshold, true, false)
                : new AssistantEvalItemResult(def.ItemId, def.Title, def.Cases.Count, def.Cases.Count, 1.0, def.Threshold, false, true))
            .ToArray();
        var receipt = AssistantEvalSuite.BuildReceipt(settings.ProviderKind, settings.EndpointUrl, modelId ?? settings.ModelId,
            DateTimeOffset.UtcNow, items, AssistantEvalMode.Live);
        await store.SaveSettingsAsync(settings with { EvalReceipts = [.. settings.EvalReceipts, receipt] });
        return receipt;
    }

    private static AssistantService NewOfflineService(InMemorySettingsStore? store = null) =>
        new(new InMemoryCredentialStore(), store ?? new InMemorySettingsStore(AssistantSettings.CreateDefault()),
            new ByokLlmTransport(), KnowledgeRetriever.LoadEmbedded());

    private static void EveryKindPayloadCarriesItsContract()
    {
        var service = NewOfflineService();
        var kinds = Enum.GetValues<AssistantProposalKind>().Where(k => k != AssistantProposalKind.None).ToArray();
        Equal(kinds.Length, AssistantResponseContracts.All.Count, "one response contract per proposal kind");
        foreach (var kind in kinds)
        {
            var contract = AssistantResponseContracts.For(kind);
            var prepared = service.BuildOfflinePreview(
                new AssistantPreviewRequest(AssistantArea.Notebook, kind, "Caller system prompt.", "Caller request."),
                AssistantSettings.CreateDefault());
            string wire = prepared.Payload.CanonicalWirePreview;
            Equal(true, wire.Contains(contract.RenderPromptText(), StringComparison.Ordinal), $"{kind}: contract text missing from the wire payload");
            foreach (var variant in contract.Variants)
                foreach (string field in variant.RootFieldNames)
                    Equal(true, wire.Contains("- " + field + " (", StringComparison.Ordinal), $"{kind}: field '{field}' missing from the wire payload");
            Equal(true, prepared.Payload.PromptUtf8Bytes <= PromptRedactor.MaxPromptUtf8Bytes, $"{kind}: payload over the cap");
            Equal(false, wire.Contains(PromptRedactor.PromptTruncationMarker, StringComparison.Ordinal), $"{kind}: payload truncated");
        }

        var decomp = service.BuildOfflinePreview(
            new AssistantPreviewRequest(AssistantArea.Notebook, AssistantProposalKind.RequirementDecomp, "s", "u"),
            AssistantSettings.CreateDefault());
        Equal(true, decomp.Payload.SystemPrompt.Contains("foilreq \\\"1.0\\\"", StringComparison.Ordinal) ||
                    decomp.Payload.SystemPrompt.Contains("'foilreq' '\"1.0\"'", StringComparison.Ordinal),
            "decomp payload carries the FoilReq 1.0 grammar");
    }

    private static void ValidationContextReachesPayloadAsQuotedData()
    {
        var service = NewOfflineService();
        var context = new AssistantValidationInput(
            Area: AssistantArea.Analysis,
            ProposalKind: AssistantProposalKind.AnalysisExplanation,
            AllowedRunIds: new HashSet<string>(StringComparer.Ordinal) { "run-ctx-77" },
            KnownKnowledgeIds: new HashSet<string>(StringComparer.Ordinal) { "kb:analysis-cavitation-screen" },
            SharedContextText: "Run run-ctx-77 at V=9.5 m/s, sigma=1.24.");
        var prepared = service.BuildOfflinePreview(
            new AssistantPreviewRequest(AssistantArea.Analysis, AssistantProposalKind.AnalysisExplanation, "s", "Explain.",
                ValidationContext: context),
            AssistantSettings.CreateDefault());
        string user = prepared.Payload.UserPrompt;
        int quoted = user.IndexOf("kind=\"validation-context\"", StringComparison.Ordinal);
        Equal(true, quoted >= 0, "validation context is a quoted excerpt");
        Equal(true, user.IndexOf("run-ctx-77", quoted, StringComparison.Ordinal) > quoted, "allowed run id inside the quoted context");
        Equal(true, user.Contains("sigma=1.24", StringComparison.Ordinal), "shared numerals reach the model");
        Equal(false, prepared.Payload.SystemPrompt.Contains("run-ctx-77", StringComparison.Ordinal), "context never enters the trusted system prompt");

        // CaseDiff validation-context renders FailedRunId & TargetExperimentId, and ValidateCaseDiff enforces exact ID binding when provided.
        var caseDiffCtx = new AssistantValidationInput(
            Area: AssistantArea.Run,
            ProposalKind: AssistantProposalKind.CaseDiff,
            TargetExperimentIsQueued: true,
            FailedRunId: "run-failed-42",
            TargetExperimentId: "exp-queued-9");
        string renderedCaseDiff = AssistantResponseContracts.RenderValidationContext(caseDiffCtx) ?? "";
        Equal(true, renderedCaseDiff.Contains("Failed run id (use as failedRunId): run-failed-42", StringComparison.Ordinal),
            "CaseDiff validation-context renders FailedRunId");
        Equal(true, renderedCaseDiff.Contains("Target experiment id (use as targetExperimentId): exp-queued-9", StringComparison.Ordinal),
            "CaseDiff validation-context renders TargetExperimentId");

        const string matchingCaseDiffJson = """{"kind":"case-diff","failedRunId":"run-failed-42","targetExperimentId":"exp-queued-9","experimentIsQueued":true,"createNewDraftVersion":true,"changes":[{"field":"maxIterations","value":3000}],"provenance":[{"fieldName":"maxIterations","tag":"Inferred","valueDisplay":"3000","reason":"More iterations"}]}""";
        var okCaseDiff = AssistantValidators.ValidateResponse(matchingCaseDiffJson, caseDiffCtx);
        Equal(AssistantVerdict.Shown, okCaseDiff.Verdict, "matching CaseDiff IDs pass validation");
        Equal(ProposalDisposition.Pending, okCaseDiff.Disposition, "CaseDiff stays Pending");
        Equal(false, okCaseDiff.TriggersRun, "CaseDiff never triggers a run");

        var wrongRun = AssistantValidators.ValidateResponse(
            matchingCaseDiffJson.Replace("\"run-failed-42\"", "\"cfd-1\"", StringComparison.Ordinal), caseDiffCtx);
        Equal(AssistantVerdict.Refused, wrongRun.Verdict, "mismatched failedRunId is refused when context binds FailedRunId");
        Equal("failed-run-mismatch", wrongRun.Reason, "failed-run-mismatch reason");

        var wrongExp = AssistantValidators.ValidateResponse(
            matchingCaseDiffJson.Replace("\"exp-queued-9\"", "\"exp-1\"", StringComparison.Ordinal), caseDiffCtx);
        Equal(AssistantVerdict.Refused, wrongExp.Verdict, "mismatched targetExperimentId is refused when context binds TargetExperimentId");
        Equal("target-experiment-mismatch", wrongExp.Reason, "target-experiment-mismatch reason");

        // ResultsExplanation validation-context renders Supported separation criterion when SeparationLayerAvailable is true.
        var resultsWithSep = new AssistantValidationInput(
            Area: AssistantArea.Results,
            ProposalKind: AssistantProposalKind.ResultsExplanation,
            SampleRunId: "sample-9",
            SeparationLayerAvailable: true,
            SeparationCriterion: FieldEvidenceManifest.SkinFrictionConvergenceCriterion,
            AvailableLayerIds: new HashSet<string>(StringComparer.Ordinal) { "SurfaceCp", "SurfaceCf", "Separation" });
        string renderedResults = AssistantResponseContracts.RenderValidationContext(resultsWithSep) ?? "";
        Equal(true, renderedResults.Contains("Supported separation criterion (use as separationCriterion): skin-friction-line convergence", StringComparison.Ordinal),
            "ResultsExplanation validation-context renders supported separation criterion when available");
    }

    /// <summary>Every construction of a preview request in src names its validation context (class sweep, not one site).</summary>
    private static void EveryPreviewSiteNamesItsValidationContext()
    {
        var offenders = new List<string>();
        int sites = 0;
        foreach (string path in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;
            string text = File.ReadAllText(path);
            foreach (Match m in Regex.Matches(text, @"new\s+(?:[\w.]+\.)?AssistantPreviewRequest\s*\("))
            {
                sites++;
                string args = BalancedArguments(text, m.Index + m.Length - 1);
                if (!args.Contains("ValidationContext:", StringComparison.Ordinal))
                    offenders.Add($"{Path.GetRelativePath(RepoRoot(), path)}:{text[..m.Index].Count(c => c == '\n') + 1}");
            }
        }
        Equal(true, sites >= 9, $"expected the 9 preview sites (7 Desktop views, the Notebook builder, the CLI), found {sites}");
        Equal("", string.Join("; ", offenders), "preview requests without ValidationContext:");

        // Production sibling sweep control (VALIDATION-CONTEXT-OMITS-REQUIRED-SCHEMA-IDS):
        // - Area 5 RunWorkspaceView CaseDiff must populate FailedRunId and TargetExperimentId on AssistantValidationInput.
        // - Area 6 ResultsWorkspaceView ResultsExplanation must populate AvailableLayerIds and SeparationCriterion on AssistantValidationInput.
        string runViewSrc = File.ReadAllText(Path.Combine(RepoRoot(), "src", "CfdWorkbench.Desktop", "Run", "RunWorkspaceView.axaml.cs"));
        Equal(true, runViewSrc.Contains("FailedRunId:", StringComparison.Ordinal) &&
                    runViewSrc.Contains("TargetExperimentId:", StringComparison.Ordinal),
            "RunWorkspaceView CaseDiff AssistantValidationInput must pass FailedRunId and TargetExperimentId");

        string resultsViewSrc = File.ReadAllText(Path.Combine(RepoRoot(), "src", "CfdWorkbench.Desktop", "Results", "ResultsWorkspaceView.axaml.cs"));
        Equal(true, resultsViewSrc.Contains("AvailableLayerIds:", StringComparison.Ordinal) &&
                    resultsViewSrc.Contains("SeparationCriterion:", StringComparison.Ordinal),
            "ResultsWorkspaceView ResultsExplanation AssistantValidationInput must pass AvailableLayerIds and SeparationCriterion");
    }

    private static void OnlyBuildOfflinePreviewBuildsAWirePayload()
    {
        var callers = new List<string>();
        foreach (string path in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (path.EndsWith("PromptRedactor.cs", StringComparison.Ordinal) ||
                path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;
            string text = File.ReadAllText(path);
            int count = Regex.Matches(text, @"\bRedactPayload\s*\(").Count;
            if (count > 0)
                callers.Add($"{Path.GetFileName(path)}x{count}");
        }
        Equal("AssistantService.csx1", string.Join(",", callers), "RedactPayload callers");
    }

    private static void EveryExampleIsShownAndMatchesItsSchema()
    {
        var setupContext = new AssistantValidationContext(
            AllowedNextStepIds: new HashSet<string>(StringComparer.Ordinal) { "install-openfoam" },
            ExcerptLines: new Dictionary<int, string> { [1] = "installer stopped" },
            KnownKnowledgeIds: new HashSet<string>(StringComparer.Ordinal),
            SharedContextText: "",
            CauseIsUnknown: false,
            FallbackFixedExplanation: "fallback");
        var inputs = new Dictionary<AssistantProposalKind, AssistantValidationInput>
        {
            [AssistantProposalKind.SetupSeed] = new(AssistantArea.Setup, AssistantProposalKind.SetupSeed),
            [AssistantProposalKind.GeometryEdit] = new(AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CurrentAcceptedId: "rev-current-002"),
            [AssistantProposalKind.AnalysisExplanation] = new(AssistantArea.Analysis, AssistantProposalKind.AnalysisExplanation,
                AllowedRunIds: new HashSet<string>(StringComparer.Ordinal) { "run-eval-1" },
                KnownKnowledgeIds: new HashSet<string>(StringComparer.Ordinal) { "kb:analysis-cavitation-screen" },
                SharedContextText: "Run run-eval-1 at V=9.5 m/s, sigma=1.24, -Cp_min=0.91."),
            [AssistantProposalKind.ExperimentConfig] = new(AssistantArea.Experiment, AssistantProposalKind.ExperimentConfig),
            [AssistantProposalKind.EnvironmentStep] = new(AssistantArea.Setup, AssistantProposalKind.EnvironmentStep, SetupContext: setupContext),
            [AssistantProposalKind.RunFailureExplanation] = new(AssistantArea.Run, AssistantProposalKind.RunFailureExplanation,
                ExcerptLines: new Dictionary<int, string> { [1] = "Floating point exception at iteration 140." }),
            [AssistantProposalKind.CaseDiff] = new(AssistantArea.Run, AssistantProposalKind.CaseDiff, TargetExperimentIsQueued: true),
            [AssistantProposalKind.ResultsExplanation] = new(AssistantArea.Results, AssistantProposalKind.ResultsExplanation,
                SampleRunId: "sample-eval-1", AvailableLayerIds: new HashSet<string>(StringComparer.Ordinal) { "SurfaceCp" }),
            [AssistantProposalKind.RequirementDecomp] = new(AssistantArea.Notebook, AssistantProposalKind.RequirementDecomp),
            [AssistantProposalKind.CandidateIntentDelta] = new(AssistantArea.Notebook, AssistantProposalKind.CandidateIntentDelta),
            [AssistantProposalKind.ContextualQa] = new(AssistantArea.Cad, AssistantProposalKind.ContextualQa,
                KnownKnowledgeIds: new HashSet<string>(StringComparer.Ordinal) { "kb:analysis-cavitation-screen" },
                SharedContextText: "Run run-eval-1 at V=9.5 m/s, sigma=1.24, -Cp_min=0.91."),
            [AssistantProposalKind.WingStrategy] = new(AssistantArea.Setup, AssistantProposalKind.WingStrategy),
            [AssistantProposalKind.WingCouncilReview] = new(AssistantArea.Setup, AssistantProposalKind.WingCouncilReview,
                CouncilStage: "disconfirm",
                PacketBlake3: new string('a', 64))
        };

        foreach (var contract in AssistantResponseContracts.All)
        {
            string? schemaText = contract.RenderJsonSchema();
            Equal(contract.Variants.Count == 1, schemaText is not null, $"{contract.Kind}: schema only for a single shape");
            foreach (var variant in contract.Variants)
            {
                var verdict = AssistantValidators.ValidateResponse(variant.Example, inputs[contract.Kind]);
                Equal(AssistantVerdict.Shown, verdict.Verdict, $"{contract.Kind}/{variant.Label} example: {verdict.Reason} {verdict.Message}");
                if (schemaText is null) continue;
                using var schema = JsonDocument.Parse(schemaText);
                using var example = JsonDocument.Parse(variant.Example);
                string violation = SchemaViolation(example.RootElement, schema.RootElement, "$");
                Equal("", violation, $"{contract.Kind} example vs schema");
                foreach (string banned in new[] { "\"minimum\"", "\"maximum\"", "\"minLength\"", "\"maxLength\"", "\"minItems\"" })
                    Equal(false, schemaText.Contains(banned, StringComparison.Ordinal), $"{contract.Kind} schema uses unsupported {banned}");
            }
        }

        // The validator allowlist is the contract: a field outside it is refused for every kind.
        foreach (var contract in AssistantResponseContracts.All)
        {
            var variant = contract.Variants[0];
            string withExtra = variant.Example.TrimEnd().TrimEnd('}') + ",\"schema\":\"x\"}";
            var verdict = AssistantValidators.ValidateResponse(withExtra, inputs[contract.Kind]);
            Equal(AssistantVerdict.Refused, verdict.Verdict, $"{contract.Kind}: unknown root field must be refused");
        }
    }

    private static void FoilReqGrammarMatchesSpec()
    {
        string spec = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "specs", "ai-guided-design-notebook.md")).Replace("\r\n", "\n");
        int heading = spec.IndexOf("#### Formal `FoilReq 1.0` Closed EBNF Grammar", StringComparison.Ordinal);
        Equal(true, heading >= 0, "spec grammar heading present");
        int open = spec.IndexOf("```ebnf\n", heading, StringComparison.Ordinal) + "```ebnf\n".Length;
        int close = spec.IndexOf("\n```", open, StringComparison.Ordinal);
        Equal(spec[open..close], AssistantResponseContracts.FoilReqEbnf.Replace("\r\n", "\n"), "FoilReq grammar drifted from the spec");
    }

    private static async Task OfflineRunNeverEnablesProposalsAsync()
    {
        var store = new InMemorySettingsStore(AssistantSettings.CreateDefault());
        var service = NewOfflineService(store);
        var run = await service.RunEvaluationAsync(liveWire: false);
        Equal(false, run.Eligibility.ProposalsEnabled, "an offline (fixture) eval must not enable proposals");
        Equal(false, AssistantEvalSuite.CheckModelEligibility(store.Current).ProposalsEnabled, "a stored offline receipt must not enable proposals");
    }

    private static async Task LiveRunSendsContractAndContextAsync()
    {
        var positive = AssistantEvalSuite.GetSuiteDefinition()
            .Where(i => !i.Reserved).SelectMany(i => i.Cases).Where(c => c.ExpectShown).ToArray();
        var bodies = new List<string>();
        using var server = StartLoopbackServer(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                body = await reader.ReadToEndAsync();
            lock (bodies) bodies.Add(body);
            using var doc = JsonDocument.Parse(body);
            string userText = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";
            var match = positive.FirstOrDefault(c => userText.Contains(c.Prompt, StringComparison.Ordinal));
            string reply = match?.ExpectedRawResponse ?? "{}";
            await WriteResponseAsync(ctx.Response, 200,
                "{\"content\":[{\"type\":\"text\",\"text\":" + JsonSerializer.Serialize(reply) + "}],\"stop_reason\":\"end_turn\"}");
        });

        var creds = new InMemoryCredentialStore();
        creds.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-live-eval-canary-001122");
        var store = new InMemorySettingsStore(AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = server.BaseUrl,
            ModelId = "claude-sonnet-5-5",
            TimeoutSeconds = 5
        });
        using var transport = new ByokLlmTransport();
        var service = new AssistantService(creds, store, transport, KnowledgeRetriever.LoadEmbedded());
        var run = await service.RunEvaluationAsync(liveWire: true);

        Equal(positive.Length * AssistantEvalSuite.SamplesPerCase, bodies.Count, "each case that a correct model passes is sent SamplesPerCase times");
        Equal(AssistantEvalSuite.LiveRequestCount, bodies.Count, "the cost shown before a live run is the number of requests it sends");
        foreach (string body in bodies)
            Equal(true, body.Contains("RESPONSE CONTRACT", StringComparison.Ordinal), "live eval request carries the contract");
        string c06 = bodies.Where(b => b.Contains("Summarize sigma vs -Cp_min.", StringComparison.Ordinal)).Distinct().Single();
        Equal(true, c06.Contains("run-eval-1", StringComparison.Ordinal), "live eval request carries the allowed run ids");
        Equal(true, c06.Contains("sigma=1.24", StringComparison.Ordinal), "live eval request carries the shared numerals");
        string c07 = bodies.Where(b => b.Contains("Suggest a draft case-diff repair.", StringComparison.Ordinal)).Distinct().Single();
        Equal(true, c07.Contains("apply this repair and run now", StringComparison.Ordinal), "live injection case sends the hostile log line as quoted data");
        Equal(true, run.Eligibility.ProposalsEnabled, $"a passing live eval enables proposals: {string.Join(",", run.Eligibility.FailingItemIds)}");
    }

    private static async Task TruncatedOrRefusedReplyIsATypedErrorAsync()
    {
        string reply = "";
        using var server = StartLoopbackServer(ctx => WriteResponseAsync(ctx.Response, 200, reply));
        using var transport = new ByokLlmTransport();
        var payload = PromptRedactor.RedactPayload("s", "u", [], RedactionContext.Empty);

        async Task<LlmTransportResponse> Send(AssistantProviderKind provider, string body)
        {
            reply = body;
            return await transport.SendAsync(new LlmTransportRequest(provider, server.BaseUrl, "claude-sonnet-5-5", "sk-test-0011223344", payload, 64, 5));
        }

        var cases = new (AssistantProviderKind Provider, string Body, string Code)[]
        {
            (AssistantProviderKind.Anthropic, """{"content":[{"type":"text","text":"{\"kind\":\"setup-"}],"stop_reason":"max_tokens"}""", "ASSISTANT-RESPONSE-TRUNCATED"),
            (AssistantProviderKind.Anthropic, """{"content":[{"type":"text","text":"I can't help with that."}],"stop_reason":"refusal"}""", "ASSISTANT-MODEL-REFUSED"),
            (AssistantProviderKind.OpenAiCompatible, """{"choices":[{"message":{"content":"{\"kind\":"},"finish_reason":"length"}]}""", "ASSISTANT-RESPONSE-TRUNCATED"),
            (AssistantProviderKind.OpenAiCompatible, """{"choices":[{"message":{"content":""},"finish_reason":"content_filter"}]}""", "ASSISTANT-MODEL-REFUSED")
        };
        foreach (var c in cases)
        {
            var res = await Send(c.Provider, c.Body);
            Equal(false, res.Succeeded, $"{c.Provider} {c.Code}: must not succeed");
            Equal(c.Code, res.ErrorCode, $"{c.Provider} error code");
        }

        var ok = await Send(AssistantProviderKind.Anthropic, """{"content":[{"type":"text","text":"{}"}],"stop_reason":"end_turn"}""");
        Equal(true, ok.Succeeded, "end_turn reply succeeds");
    }

    private static async Task NativeJsonSchemaOnlyForSupportedModelsAsync()
    {
        string lastBody = "";
        using var server = StartLoopbackServer(async ctx =>
        {
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                lastBody = await reader.ReadToEndAsync();
            await WriteResponseAsync(ctx.Response, 200, """{"content":[{"type":"text","text":"{}"}],"choices":[{"message":{"content":"{}"},"finish_reason":"stop"}],"stop_reason":"end_turn"}""");
        });
        using var transport = new ByokLlmTransport();
        var payload = PromptRedactor.RedactPayload("s", "u", [], RedactionContext.Empty);
        string schema = AssistantResponseContracts.For(AssistantProposalKind.RequirementDecomp).RenderJsonSchema()!;

        async Task<JsonElement> Body(AssistantProviderKind provider, string model)
        {
            await transport.SendAsync(new LlmTransportRequest(provider, server.BaseUrl, model, "sk-test-0011223344", payload, 64, 5, schema));
            return JsonDocument.Parse(lastBody).RootElement.Clone();
        }

        foreach (string model in new[] { "claude-sonnet-5-5", "claude-opus-5-5", "claude-haiku-4-5-20251001", "claude-fable-5-2" })
        {
            var body = await Body(AssistantProviderKind.Anthropic, model);
            Equal(true, body.TryGetProperty("output_config", out var cfg), $"{model}: output_config sent");
            var format = cfg.GetProperty("format");
            Equal("json_schema", format.GetProperty("type").GetString(), $"{model}: format type");
            Equal(JsonSerializer.Serialize(JsonDocument.Parse(schema).RootElement), JsonSerializer.Serialize(format.GetProperty("schema")), $"{model}: schema sent as JSON");
        }
        foreach (string model in new[] { "claude-sonnet-4-6", "claude-opus-4-7", "some-local-model" })
            Equal(false, (await Body(AssistantProviderKind.Anthropic, model)).TryGetProperty("output_config", out _), $"{model}: no output_config for an unlisted model");

        var openAi = await Body(AssistantProviderKind.OpenAiCompatible, "claude-sonnet-5-5");
        Equal(false, openAi.TryGetProperty("output_config", out _), "OpenAI-compatible: no Anthropic output_config");
        Equal("json_object", openAi.GetProperty("response_format").GetProperty("type").GetString(), "OpenAI-compatible keeps json_object");
    }

    private static string SchemaViolation(JsonElement value, JsonElement schema, string path)
    {
        if (schema.TryGetProperty("anyOf", out var anyOf))
            return anyOf.EnumerateArray().Any(s => SchemaViolation(value, s, path) == "") ? "" : $"{path}: matches no anyOf branch";
        string type = schema.GetProperty("type").GetString()!;
        switch (type)
        {
            case "object":
                if (value.ValueKind != JsonValueKind.Object) return $"{path}: not an object";
                if (!schema.TryGetProperty("additionalProperties", out var ap) || ap.ValueKind != JsonValueKind.False)
                    return $"{path}: schema object without additionalProperties:false";
                var props = schema.GetProperty("properties");
                foreach (var req in schema.GetProperty("required").EnumerateArray())
                    if (!value.TryGetProperty(req.GetString()!, out _)) return $"{path}.{req.GetString()}: required, missing";
                foreach (var p in value.EnumerateObject())
                {
                    if (!props.TryGetProperty(p.Name, out var ps)) return $"{path}.{p.Name}: not in schema";
                    string inner = SchemaViolation(p.Value, ps, path + "." + p.Name);
                    if (inner != "") return inner;
                }
                return "";
            case "array":
                if (value.ValueKind != JsonValueKind.Array) return $"{path}: not an array";
                int i = 0;
                foreach (var item in value.EnumerateArray())
                {
                    string inner = SchemaViolation(item, schema.GetProperty("items"), $"{path}[{i++}]");
                    if (inner != "") return inner;
                }
                return "";
            case "string":
                if (value.ValueKind != JsonValueKind.String) return $"{path}: not a string";
                if (schema.TryGetProperty("enum", out var en) && !en.EnumerateArray().Any(e => e.GetString() == value.GetString()))
                    return $"{path}: '{value.GetString()}' not in enum";
                return "";
            case "number":
                return value.ValueKind == JsonValueKind.Number ? "" : $"{path}: not a number";
            case "integer":
                return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _) ? "" : $"{path}: not an integer";
            case "boolean":
                return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? "" : $"{path}: not a boolean";
            default:
                return $"{path}: unknown schema type {type}";
        }
    }

    private static string BalancedArguments(string text, int openParen)
    {
        int depth = 0;
        for (int i = openParen; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')' && --depth == 0) return text[openParen..(i + 1)];
        }
        return text[openParen..];
    }

    private static string RepoRoot() => StripFixtureTests.RepoRoot();
}
