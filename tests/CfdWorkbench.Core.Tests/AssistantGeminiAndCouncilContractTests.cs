using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class AssistantGeminiAndCouncilContractTests
{
    internal static void Run(string[] args)
    {
        if (args.Length != 0 && !(args is [var part] && part.StartsWith("--part=1/", StringComparison.Ordinal))) return;
        Check("Architecture_Council_NoEditVerbs", Architecture);
        Check("AssistantGemini_RedactsAndDetectsUnconfiguredKeys", Redaction);
        Check("AssistantGemini_FrontierAndSegment", Models);
        Check("AssistantGemini_ReviewAndEvidence", Reviews);
        Check("AssistantGemini_StrategyStages", StrategyStages);
        Check("AssistantGemini_DataE", Report);
    }

    private static void Redaction()
    {
        const string key = "AIzaSyD-syntheticTestKey1234567890abcdef";
        var payload = PromptRedactor.RedactPayload("", $"key={key}.", null, RedactionContext.Empty);
        Equal("key=[REDACTED_SECRET].", payload.UserPrompt);
        Equal(1, payload.Summary.SecretsRedacted);
        Equal(false, payload.CanonicalWirePreview.Contains(key, StringComparison.Ordinal));

        // The settings dialog checks the scrub count without a configured key.
        Equal(1, PromptRedactor.ScrubSecrets(key, RedactionContext.Empty).SecretsRedacted);
        const string minimum = "AIza0123456789_123456789";
        Equal(("[REDACTED_SECRET]", 1), PromptRedactor.ScrubSecrets(minimum, RedactionContext.Empty));
        string safe = $"{minimum[..^1]} prefix{key}";
        Equal((safe, 0), PromptRedactor.ScrubSecrets(safe, RedactionContext.Empty));
    }

    private static void Report()
    {
        var seat = new CouncilSeatSnapshot("one", "Anthropic", AssistantSettings.DefaultAnthropicEndpoint,
            AssistantSettings.DefaultModelId, "receipt", DateTimeOffset.UnixEpoch, true, 50, 0);
        var peer = seat with { SeatId = "two", ProviderKind = "GoogleGemini", Coordinator = false,
            EndpointOrigin = AssistantSettings.DefaultGeminiEndpoint, ModelId = "gemini-4-carbon" };
        using var data = System.Text.Json.JsonDocument.Parse("""{"outcome":"cancelled"}""");
        var report = new WingCouncilReport("run", "consent", "packet", "brief", 42, new Dictionary<string, string>(),
            [seat, peer], [], [new("end", "terminal", "open", data.RootElement)]);
        byte[] wire = report.ToJsonBytes();
        Equal("wing-council", WingCouncilReport.Read(wire).ArtifactKind);
        var json = System.Text.Encoding.UTF8.GetString(wire);
        Refusal("WING-ARTIFACT-INVALID", () => WingCouncilReport.Read(
            System.Text.Encoding.UTF8.GetBytes(json.Replace("\"schemaVersion\":1", "\"schemaVersion\":2"))));
        var tampered = report with { Candidates = [new("α", ["one"], ["YQ=="], "wrong", "wrong")] };
        Refusal("WING-ARTIFACT-TAMPERED", tampered.VerifyArtifacts);
    }

    private static void Architecture()
    {
        string[] forbidden = ["Begin", "Update", "Apply", "Cancel", "Undo", "Redo", "ProfileAt"];
        foreach (var type in typeof(AssistantSettings).Assembly.GetTypes().Where(t =>
            t.Name.StartsWith("Council", StringComparison.Ordinal) || t == typeof(FrontierModelId) ||
            t == typeof(WingCouncilReport) || t == typeof(WingCouncilReviewProposal) || t == typeof(ProviderProfile)))
            foreach (var method in type.GetMethods())
                Equal(false, forbidden.Any(p => method.Name.StartsWith(p, StringComparison.Ordinal)), method.Name);
    }

    private static void Models()
    {
        foreach (string id in new[] { "/", "x?y", "#", "a:b", "..", "x..y", "a b", "ok\n", "%2f", new string('a', 129) })
            Equal(false, FrontierModelId.ValidGeminiSegment(id), id);
        Equal(true, FrontierModelId.ValidGeminiSegment("gemini-4-carbon"));
        var s = AssistantSettings.CreateDefault();
        Equal(s.ModelId, FrontierModelId.Resolve(s).Value);
        foreach (string tier in new[] { "mini", "haiku", "nano", "Flash", "lite", "small", "instant" })
            Refusal("WING-COUNCIL-NONFRONTIER", () => FrontierModelId.Resolve(s with { ModelId = "custom-" + tier }));
        Refusal("WING-COUNCIL-NONFRONTIER", () => FrontierModelId.Resolve(s with
        {
            Providers = [.. s.Providers, new(AssistantProviderKind.GoogleGemini, true,
                AssistantSettings.DefaultGeminiEndpoint, "gemini-4-carbon", s.ModelId)]
        }));
        Refusal("ASSISTANT-UNEVALUATED", () => FrontierModelId.Resolve(s, council: true));
    }

    private static void StrategyStages()
    {
        const AssistantProposalKind kind = AssistantProposalKind.WingStrategy;
        var contract = AssistantResponseContracts.For(kind);
        var single = new AssistantValidationInput(AssistantArea.Setup, kind);
        string hash = new('b', 64);
        var open = single with { CouncilStage = "open", PacketBlake3 = hash };
        var collaborate = open with { CouncilStage = "collaborate", CouncilTargets = new HashSet<BlindCandidateId> { BlindCandidateId.Beta } };
        string example = contract.Single.Example;
        string Envelope(string fields) => example[..^1] + ",\"packetBlake3\":\"" + hash + "\"," + fields + "}";
        string hypothesis = Envelope(""" "thesis":"Glide","assumptions":["Steady flow"],"failureEdge":"Tip stall" """);
        string hybrid = Envelope(""" "inheritsFrom":[{"candidateId":"β","trait":"sweep","ledgerMetricCited":"drag"}],"goalSeekTargets":["cruise"] """);
        Equal(AssistantVerdict.Shown, AssistantValidators.ValidateResponse(example, single).Verdict);
        Equal("WING-COUNCIL-STALE-PACKET", AssistantValidators.ValidateResponse(example, open).Reason);
        Equal("WING-COUNCIL-STALE-PACKET", AssistantValidators.ValidateResponse(hybrid.Replace(hash, "stale"), collaborate).Reason);
        var proposal = AssistantValidators.ValidateResponse(hypothesis, open);
        Equal(AssistantVerdict.Shown, proposal.Verdict, proposal.Message);
        Equal(hash, proposal.WingStrategy!.PacketBlake3);
        Equal("Glide", proposal.WingStrategy.Thesis);
        Equal("Steady flow", proposal.WingStrategy.Assumptions!.Single());
        Equal("Tip stall", proposal.WingStrategy.FailureEdge);
        var collaboration = AssistantValidators.ValidateResponse(hybrid, collaborate);
        Equal(AssistantVerdict.Shown, collaboration.Verdict, collaboration.Message);
        Equal(new CouncilInheritedTrait(BlindCandidateId.Beta, "sweep", "drag"), collaboration.WingStrategy!.InheritsFrom!.Single());
        Equal("cruise", collaboration.WingStrategy.GoalSeekTargets!.Single());
        Equal(AssistantVerdict.Refused, AssistantValidators.ValidateResponse(hybrid, open).Verdict);
        Equal(AssistantVerdict.Refused, AssistantValidators.ValidateResponse(hypothesis, collaborate).Verdict);
        Equal(AssistantVerdict.Refused, AssistantValidators.ValidateResponse(hybrid, single).Verdict);
        foreach (var invalid in new[] { hybrid.Replace("drag", "  "), hybrid.Replace("β", "α"),
            hybrid.Replace("\"trait\"", "\"score\":1,\"trait\""), hybrid.Replace("[\"cruise\"]", "[null]") })
            Equal(AssistantVerdict.Refused, AssistantValidators.ValidateResponse(invalid, collaborate).Verdict);
        Equal(0, AssistantContractInventory.Unread([contract]).Count);
    }

    private static void Reviews()
    {
        const AssistantProposalKind kind = AssistantProposalKind.WingCouncilReview;
        var contract = AssistantResponseContracts.For(kind);
        Equal(true, contract.RenderJsonSchema()!.Contains("packetBlake3", StringComparison.Ordinal));
        Equal(0, AssistantContractInventory.Unread([contract]).Count);
        var il = typeof(CouncilReviewVerifier).GetMethod(nameof(CouncilReviewVerifier.Verify))!.GetMethodBody()!.GetILAsByteArray()!;
        foreach (var property in typeof(WingCouncilReviewProposal).GetProperties())
        {
            string reader = AssistantContractInventory.ProductReaders["WingCouncilReviewProposal." + property.Name];
            Equal("CouncilReviewVerifier.Verify", reader);
            int token = property.GetMethod!.MetadataToken;
            Equal(true, Enumerable.Range(0, il.Length - 4).Any(i => il[i] is 0x28 or 0x6f &&
                BitConverter.ToInt32(il, i + 1) == token), property.Name);
        }
        string hash = new('a', 64);
        var input = new AssistantValidationInput(AssistantArea.Cad, kind, PacketBlake3: hash, CouncilStage: "disconfirm");
        string json = """{"kind":"wing-council-review","stage":"disconfirm","packetBlake3":"HASH","findings":[{"findingId":"f","candidateId":"β","dimension":"cavitation","severity":"HardVeto","computeReceiptCitation":"r","rationale":"Check margin."}]}""".Replace("HASH", hash);
        var result = AssistantValidators.ValidateResponse(json, input);
        Equal(AssistantVerdict.Shown, result.Verdict, result.Message);
        Equal("WING-COUNCIL-STALE-PACKET", AssistantValidators.ValidateResponse(json, input with { PacketBlake3 = "stale" }).Reason);
        Equal(AssistantVerdict.Refused, AssistantValidators.ValidateResponse(json.Replace("HardVeto", "Vote"), input).Verdict);
        Equal(AssistantVerdict.Refused, AssistantValidators.ValidateResponse(json.Replace("\"dimension\"", "\"score\":1,\"dimension\""), input).Verdict);
        string converge = """{"kind":"wing-council-review","stage":"converge","packetBlake3":"HASH","adjudications":[{"findingId":"f","verdict":"Dismissed","reason":"No support."}],"proposedOrder":["β"]}""".Replace("HASH", hash);
        var review = AssistantValidators.ValidateResponse(converge, input with { CouncilStage = "converge" });
        Equal(AssistantVerdict.Shown, review.Verdict, review.Message);
        var ruling = review.WingCouncilReview!.Adjudications!.Single();
        Equal("WING-COUNCIL-COI-DISMISSAL", CouncilReviewVerifier.RefusalFor(ruling, true, false, false));
        Equal(null, CouncilReviewVerifier.RefusalFor(ruling, false, false, false));
        Equal(null, CouncilReviewVerifier.RefusalFor(ruling with { Verdict = CouncilVetoVerdict.UpheldRepaired }, true, true, true));
    }

    private static void Refusal(string expected, Action action)
    {
        try { action(); }
        catch (ContractError e) { Equal(expected, e.Code); return; }
        throw new InvalidOperationException("Expected " + expected);
    }
}
