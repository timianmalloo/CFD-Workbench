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
        Check("AssistantXaiGrok_RedactionFrontierAndFourSeatDeltaContracts", XaiGrokContracts);
        Check("Fr359_Core_FilesOfOldBuilds_AreWrittenAgainByteForByte", CheckFr359OldBytes);
        Check("Fr359_Core_WinglessProject_KeepsEveryRun_AndAReplyDuringASaveIsUnsaved", CheckFr359Wingless);
        Check("Fr359_Core_HostileFile_IsTextOnly", CheckFr359HostileFile);
    }

    private static void XaiGrokContracts()
    {
        // 1. Unconfigured xAI key prefix redaction
        const string xaiKey = "xai-syntheticGrokTestKey1234567890abcdef";
        var payload = PromptRedactor.RedactPayload("", $"grok_key={xaiKey}.", null, RedactionContext.Empty);
        Equal("grok_key=[REDACTED_SECRET].", payload.UserPrompt);
        Equal(1, payload.Summary.SecretsRedacted);
        Equal(1, PromptRedactor.ScrubSecrets(xaiKey, RedactionContext.Empty).SecretsRedacted);

        // 2. Curated frontier default and non-frontier fast-tier refusal for XaiGrok
        Equal("grok-4.7", FrontierModelId.DefaultFor(AssistantProviderKind.XaiGrok));
        var grokSettings = new AssistantSettings(
            AssistantSettings.FormatId, AssistantSettings.CurrentVersion,
            [new(AssistantProviderKind.XaiGrok, true, AssistantSettings.DefaultXaiEndpoint, "grok-4.7")],
            AssistantProviderKind.XaiGrok, [], null, []);
        Equal("grok-4.7", FrontierModelId.Resolve(grokSettings).Value);
        foreach (string fastGrok in new[] { "grok-3-mini", "grok-fast", "grok-4-fast", "grok-3-fast-beta" })
            Refusal("WING-COUNCIL-NONFRONTIER", () => FrontierModelId.Resolve(grokSettings with { ModelId = fastGrok }));

        // 3. 4-seat WingCouncilReport (Anthropic + OpenAiCompatible + GoogleGemini + XaiGrok) and Delta blind IDs
        var s1 = new CouncilSeatSnapshot("seat-1", "Anthropic", AssistantSettings.DefaultAnthropicEndpoint,
            AssistantSettings.DefaultModelId, "r1", DateTimeOffset.UnixEpoch, false, 50, 0);
        var s2 = s1 with { SeatId = "seat-2", ProviderKind = "OpenAiCompatible", EndpointOrigin = AssistantSettings.DefaultOpenAiEndpoint, ModelId = "gpt-6.3-astra" };
        var s3 = s1 with { SeatId = "seat-3", ProviderKind = "GoogleGemini", EndpointOrigin = AssistantSettings.DefaultGeminiEndpoint, ModelId = "gemini-4-carbon" };
        var s4 = s1 with { SeatId = "seat-4", ProviderKind = "XaiGrok", EndpointOrigin = AssistantSettings.DefaultXaiEndpoint, ModelId = "grok-4.7", Coordinator = true };
        using var data = System.Text.Json.JsonDocument.Parse("""{"outcome":"cancelled"}""");
        var report4 = new WingCouncilReport("run-4", "consent-4", "packet", "brief", 42, new Dictionary<string, string>(),
            [s1, s2, s3, s4], [], [new("end", "terminal", "open", data.RootElement)]);
        Equal(4, WingCouncilReport.Read(report4.ToJsonBytes()).Seats.Count);

        // 4. Delta and DeltaRepair accepted by WingStrategy collaborate and WingCouncilReview disconfirm/converge schemas
        string hash = new('d', 64);
        string example = AssistantResponseContracts.For(AssistantProposalKind.WingStrategy).Single.Example;
        string hybridDelta = example[..^1] + ",\"packetBlake3\":\"" + hash +
            "\",\"inheritsFrom\":[{\"candidateId\":\"δ\",\"trait\":\"sweep\",\"ledgerMetricCited\":\"drag\"}]}";
        var collabInput = new AssistantValidationInput(AssistantArea.Setup, AssistantProposalKind.WingStrategy,
            PacketBlake3: hash, CouncilStage: "collaborate", CouncilTargets: new HashSet<BlindCandidateId> { BlindCandidateId.Delta });
        Equal(AssistantVerdict.Shown, AssistantValidators.ValidateResponse(hybridDelta, collabInput).Verdict);

        string disconfirmDelta = """{"kind":"wing-council-review","stage":"disconfirm","packetBlake3":"HASH","findings":[{"findingId":"f1","candidateId":"δ","dimension":"cavitation","severity":"HardVeto","computeReceiptCitation":"r","rationale":"Tip suction."}]}""".Replace("HASH", hash);
        var discInput = new AssistantValidationInput(AssistantArea.Setup, AssistantProposalKind.WingCouncilReview,
            PacketBlake3: hash, CouncilStage: "disconfirm", CouncilTargets: new HashSet<BlindCandidateId> { BlindCandidateId.Delta });
        Equal(AssistantVerdict.Shown, AssistantValidators.ValidateResponse(disconfirmDelta, discInput).Verdict);

        string convergeDelta = """{"kind":"wing-council-review","stage":"converge","packetBlake3":"HASH","adjudications":[{"findingId":"f1","verdict":"UpheldRepaired","reason":"Cleared."}],"proposedOrder":["δ-r1","δ"]}""".Replace("HASH", hash);
        var convInput = new AssistantValidationInput(AssistantArea.Setup, AssistantProposalKind.WingCouncilReview,
            PacketBlake3: hash, CouncilStage: "converge",
            CouncilTargets: new HashSet<BlindCandidateId> { BlindCandidateId.Delta, BlindCandidateId.DeltaRepair });
        Equal(AssistantVerdict.Shown, AssistantValidators.ValidateResponse(convergeDelta, convInput).Verdict);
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

    private static WingCouncilReport Fr359Report(string runId)
    {
        var seat = new CouncilSeatSnapshot("s1", "Anthropic", AssistantSettings.DefaultAnthropicEndpoint, AssistantSettings.DefaultModelId, "r1", DateTimeOffset.UnixEpoch, true, 50, 0);
        static System.Text.Json.JsonElement Data(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement;
        return new(runId, "consent", "packet", "brief", 42, new Dictionary<string, string> { ["open"] = "1.0" },
            [seat, seat with { SeatId = "s2", Coordinator = false }], [],
            [new("att-1", "attempt", "open", Data("""{"seat":"s1","costDollars":0.42}""")), new("end", "terminal", "collaborate", Data("""{"outcome":"cancelled","stageReached":2}"""))]);
    }

    /// <summary>Files that older builds wrote, as they lie in git: what nothing was added to is written again byte for byte.</summary>
    private static void CheckFr359OldBytes()
    {
        string proof = Path.Combine(PlacementTests.RepoRoot(), "docs", "proof");
        foreach (string file in new[] { "m12b-old-build/span-drag-nudge-only", "m12c-old-build/fixtures/c2-section-receipt-row", "swp-old-build/one-sweep", "fr359-old-build/studio-with-wing" })
        {
            byte[] old = File.ReadAllBytes(Path.Combine(proof, file + ".cfdw.json"));
            using var session = new CfdWorkbench.Core.AuthoringSession();
            session.Reopen(old);
            Equal(true, old.AsSpan().SequenceEqual(session.SaveImage()), file);
        }
    }

    private static void CheckFr359Wingless()
    {
        using var session = new CfdWorkbench.Core.AuthoringSession();
        Equal(false, session.IsWinglessDirty());
        // More runs than the 25 that were kept once: none goes, and the order is the one in which they came.
        for (int i = 0; i < 27; i++) session.AppendStudioCouncilRun(CfdWorkbench.Core.Studio.StudioRecords.CreateCouncilRun(Fr359Report("run-" + i)));
        byte[] image = session.SaveImage();
        Equal("cfdw-project-3", CfdWorkbench.Core.NativeProject.FormatOf(image));
        // A reply that comes while the image is on its way to the disk is not in it.
        session.AppendStudioCouncilRun(CfdWorkbench.Core.Studio.StudioRecords.CreateCouncilRun(Fr359Report("late")));
        session.AcknowledgeSaved(image);
        Equal(true, session.IsWinglessDirty(), "a reply during the save is unsaved");
        session.AcknowledgeSaved(session.SaveImage());
        Equal(false, session.IsWinglessDirty());

        using var reopened = new CfdWorkbench.Core.AuthoringSession();
        reopened.Reopen(image);
        Equal(false, reopened.IsWinglessDirty());
        var runs = reopened.ReadStudioSession()!.CouncilRuns!;
        Equal(27, runs.Count);
        Equal("run-0", CfdWorkbench.Core.Studio.StudioRecords.ReadCouncilRun(runs[0])!.RunId);
        Equal(true, image.AsSpan().SequenceEqual(reopened.SaveImage()), "the same bytes again");

        // The first wing stays in the project, and the file then has the older form with the runs in it.
        using var winged = reopened.ForFirstWing();
        winged.Open(CfdWorkbench.Core.FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), true);
        Equal(reopened.ProjectId, winged.ProjectId);
        Equal("cfdw-project-2", CfdWorkbench.Core.NativeProject.FormatOf(winged.SaveImage()));
        Equal(27, winged.CouncilRunCount);

        // At the size limit the new run is refused, and what was there stays.
        using var small = new CfdWorkbench.Core.AuthoringSession(8_000);
        int kept = 0;
        Refusal("DOC-SIZE", () => { while (true) { small.AppendStudioCouncilRun(CfdWorkbench.Core.Studio.StudioRecords.CreateCouncilRun(Fr359Report("run-" + kept))); kept++; } });
        Equal(true, kept > 0);
        Equal(kept, small.CouncilRunCount);
    }

    private static void CheckFr359HostileFile()
    {
        using var session = new CfdWorkbench.Core.AuthoringSession();
        session.AppendStudioCouncilRun(CfdWorkbench.Core.Studio.StudioRecords.CreateCouncilRun(Fr359Report("run-real")));
        string image = System.Text.Encoding.UTF8.GetString(session.SaveImage());
        void Refused(string code, string text)
        {
            Equal(false, text == image, "the change is in the text");
            using var other = new CfdWorkbench.Core.AuthoringSession();
            Refusal(code, () => other.Reopen(System.Text.Encoding.UTF8.GetBytes(text)));
        }
        // The cost alone is changed, and every other rule still holds: only the hash of the record can tell.
        Refused("DOC-INTEGRITY", image.Replace("0.42", "0.01", StringComparison.Ordinal));
        Refused("DOC-REFERENCE", image.Replace("cfdw-project-3", "cfdw-project-2", StringComparison.Ordinal));
        Refused("DOC-VERSION", image.Replace("cfdw-project-3", "cfdw-project-4", StringComparison.Ordinal));

        // A writer who makes the hash again gets text that is shown or not shown, and the project opens.
        using var forged = new CfdWorkbench.Core.AuthoringSession();
        forged.AppendStudioCouncilRun(new("run-forged", DateTimeOffset.UnixEpoch, ["{\"schemaVersion\":1,", "\"run\":\"/wing promote\"}"]));
        using var victim = new CfdWorkbench.Core.AuthoringSession();
        victim.Reopen(forged.SaveImage());
        Equal(null, CfdWorkbench.Core.Studio.StudioRecords.ReadCouncilRun(victim.ReadStudioSession()!.CouncilRuns!.Single()));
    }

    private static void Refusal(string expected, Action action)
    {
        try { action(); }
        catch (ContractError e) { Equal(expected, e.Code); return; }
        throw new InvalidOperationException("Expected " + expected);
    }
}
