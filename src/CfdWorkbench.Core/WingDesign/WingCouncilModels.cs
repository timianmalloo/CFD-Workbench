using System.Text.Json;
using System.Text.Json.Serialization;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Core.WingDesign;

public interface IMultiModelRigorCouncil
{
    Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
        AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct);
    /// <summary>After execution starts, cancellation returns a sealed report retaining all completed
    /// stage facts and a terminal fact with outcome "cancelled".</summary>
    Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted, IProgress<CouncilProgressUpdate>? progress = null,
        CancellationToken ct = default);
}

public interface ISkippableRigorCouncil : IMultiModelRigorCouncil
{
    /// <param name="consentId">The run: several can live on one engine, each with a consent of its own.</param>
    bool TrySkipSeat(string consentId, AssistantProviderKind provider);
    IReadOnlyList<AssistantProviderKind> GetSkippableProviders(string consentId);
}

public sealed record CouncilProgressUpdate(
    string Stage,
    string Summary,
    IReadOnlyList<string> SeatStatuses,
    IReadOnlyList<AssistantProviderKind>? InFlightProviders = null,
    string? ConsoleLine = null)
{
    /// <summary>Each seat with its state and how long the council has waited for it.</summary>
    public IReadOnlyList<CouncilSeatProgress> Seats { get; init; } = [];
    /// <summary>Set once at the end of each stage: every fact so far, for a caller that keeps them.</summary>
    public IReadOnlyList<CouncilFact>? StageFacts { get; init; }
}

/// <param name="State">connecting, connected, thinking, writing, or how the call ended.</param>
/// <param name="WaitedSeconds">Null when the council is not waiting for this seat.</param>
public sealed record CouncilSeatProgress(AssistantProviderKind ProviderKind, string ModelId, string State, double? WaitedSeconds, bool CanSkip);
/// <summary>What a council works from. The person's surface chooses it; no engine, refusal or failure changes it (Ruling 413 D7).</summary>
public enum CouncilMode
{
    /// <summary>The designer's own words, answered with full FoilDSL drafts that nothing promotes.</summary>
    NativeSource,
    /// <summary>The numbers of the brief alone, answered with recipes that the local screening measures.</summary>
    StructuredOnly
}

public static class CouncilModes
{
    public static string Wire(this CouncilMode mode) => mode == CouncilMode.NativeSource ? "native-source" : "structured-only";

    /// <summary>The mode that a set of stage templates belongs to: only the native ones are named council-source.</summary>
    public static CouncilMode Of(IReadOnlyDictionary<string, string> templates) =>
        templates.GetValueOrDefault("open")?.StartsWith("council-source-", StringComparison.Ordinal) == true ? CouncilMode.NativeSource : CouncilMode.StructuredOnly;

    /// <summary>The mode of a request: the person's explicit structured-only choice, or else the words when there are any.</summary>
    public static CouncilMode For(WingDesignBrief brief, bool structuredOnly) =>
        structuredOnly || string.IsNullOrWhiteSpace(brief.RawUserPrompt) ? CouncilMode.StructuredOnly : CouncilMode.NativeSource;
}

public sealed record CouncilContextPacket(string CanonicalText, string PacketBlake3, string BriefBlake3, int Seed);
public sealed record CouncilSeatSpec(AssistantProviderKind ProviderKind, string EndpointOrigin,
    FrontierModelId ModelId, string ReceiptId, DateTimeOffset EvaluatedAtUtc, int DailyRequestCap,
    int DailyUsedUtc, int PerRequestMaxTokens, int TimeoutSeconds)
{
    public static CouncilSeatSpec Resolve(AssistantSettings settings, AssistantProviderKind kind, int used) =>
        Resolve(settings, kind, used, out _);

    // Keep the full profile list for cross-provider fast-model exclusions. Only this call's view selects the seat.
    public static CouncilSeatSpec Resolve(AssistantSettings settings, AssistantProviderKind kind, int used,
        out AssistantSettings seat)
    {
        var profile = settings.Providers.SingleOrDefault(p => p.ProviderKind == kind);
        if (profile is not { Enabled: true }) throw new ContractError("ASSISTANT-PROVIDER-DISABLED");
        seat = settings with { ActiveProvider = profile.ProviderKind };
        var model = FrontierModelId.Resolve(seat, council: true, out var receipt);
        string origin = AssistantEvalSuite.CanonicalizeEndpointOrigin(seat.EndpointUrl);
        return new(kind, origin, model, receipt!.ReceiptId, receipt.EvaluatedAtUtc, seat.DailyRequestCap,
            used, CouncilModelTable.Allowance(model.Value, seat.PerRequestMaxTokens), AssistantSettings.NoTimeoutSeconds);
    }
}

public sealed record CouncilBatchConsent(string ConsentId, CouncilContextPacket Packet,
    IReadOnlyList<CouncilSeatSpec> Seats, AssistantProviderKind CoordinatorProvider,
    IReadOnlyDictionary<string, string> TemplateVersions, CouncilMode Mode, bool Accepted = false)
{
    /// <summary>The person's own amount in dollars; null, the default, is no limit. It only narrows the terms, so it can be set after
    /// the preview. What is spent and what is set aside for open requests never pass it together (<see cref="CouncilPurse"/>).</summary>
    public decimal? StopAtDollars { get; init; }

    /// <summary>The person's amount for all runs of this computer together; null is no limit. The store applies it when the run starts.</summary>
    public decimal? StopAtTotalDollars { get; init; }

    /// <summary>What earlier wing requests of this computer cost. Shown before the send; no term of the consent.</summary>
    public CouncilLedger Earlier { get; init; } = CouncilLedger.Empty;

    /// <summary>How often a draft that fails the local check goes back to its model, in each stage that writes drafts.</summary>
    public const int MendsPerDraft = 2;
    public const int DraftStages = 2;

    /// <summary>3n + 1 for the four stages. A native review adds 4n mends (two for each draft, two draft stages) and n - 1 more
    /// closing calls, one for each seat that takes over: 8n in all.</summary>
    public static int CallBound(CouncilMode mode, int seats) => 3 * seats + 1 +
        (mode == CouncilMode.NativeSource ? MendsPerDraft * DraftStages * seats + seats - 1 : 0);

    public int MaxLogicalCalls => CallBound(Mode, Seats.Count);
    /// <summary>The four stages, and in a native review one mend for each seat: three of four drafts needed one in the first live run.</summary>
    public int LikelyCalls => 3 * Seats.Count + 1 + (UsesSourceReplies ? Seats.Count : 0);
    public bool UsesSourceReplies => Mode == CouncilMode.NativeSource;
    public int MaxPhysicalRequests => 2 * MaxLogicalCalls;
}

public enum BlindCandidateId
{
    [JsonStringEnumMemberName("α")] Alpha, [JsonStringEnumMemberName("β")] Beta, [JsonStringEnumMemberName("γ")] Gamma,
    [JsonStringEnumMemberName("δ")] Delta,
    [JsonStringEnumMemberName("α-r1")] AlphaRepair, [JsonStringEnumMemberName("β-r1")] BetaRepair,
    [JsonStringEnumMemberName("γ-r1")] GammaRepair, [JsonStringEnumMemberName("δ-r1")] DeltaRepair
}

public sealed record CouncilCandidateLedgerRow(string CandidateId, IReadOnlyList<string> Authors,
    IReadOnlyList<string> FoilDslBase64Chunks, string SourceBlake3, string SurfaceHash,
    string? ParentId = null, string? Slug = null, int Generation = 1)
{
    public (byte[] Bytes, SourceParse Parsed) VerifyAndDecodeFoilDsl()
    {
        if (FoilDslBase64Chunks is null || FoilDslBase64Chunks.Any(c => c is null || c.Length is 0 or > 1024))
            throw new ContractError("WING-ARTIFACT-INVALID");
        return WingReportModels.VerifyAndDecodeFoilDsl(FoilDslBase64Chunks, SourceBlake3, SurfaceHash);
    }
}

// Historical seats are snapshots, not live authority to dispatch.
public sealed record CouncilSeatSnapshot(string SeatId, string ProviderKind, string EndpointOrigin, string ModelId,
    string ReceiptId, DateTimeOffset EvaluatedAtUtc, bool Coordinator, int DailyRequestCap, int DailyUsedUtc);
public sealed record CouncilFact(string FactId, string Kind, string Stage, JsonElement Data);
/// <summary>How far a native design review got. None of the three applies, promotes or solves anything.</summary>
public enum CouncilReviewState { Failed, Partial, Complete }

/// <param name="BelowQuorum">Failed although a model answered: fewer than two seats were left.</param>
/// <param name="Missing">Each answer that a complete review needs and this one does not have.</param>
/// <param name="Withheld">Each draft that the other models did not get to see: the privacy check took it out, or its blind
/// copy would not have been exact. Such a review is never complete.</param>
public sealed record CouncilReview(CouncilReviewState State, bool BelowQuorum, IReadOnlyList<(string SeatId, string Stage)> Missing,
    IReadOnlyList<(string SeatId, string Stage)> Withheld);

public sealed record WingCouncilReport(string RunId, string ConsentId, string PacketBlake3, string BriefBlake3,
    int Seed, IReadOnlyDictionary<string, string> Versions, IReadOnlyList<CouncilSeatSnapshot> Seats,
    IReadOnlyList<CouncilCandidateLedgerRow> Candidates, IReadOnlyList<CouncilFact> Facts,
    [property: JsonRequired, JsonPropertyName("schemaVersion")] int SchemaVersion = 1,
    [property: JsonRequired, JsonPropertyName("artifactKind")] string ArtifactKind = "wing-council")
{
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public byte[] ToJsonBytes()
    {
        VerifyArtifacts();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Wire);
        if (bytes.Length > 4_194_304) throw new ContractError("WING-ARTIFACT-INVALID");
        return bytes;
    }

    /// <summary>The same record after <paramref name="door"/> has seen every word of it at once.</summary>
    public WingCouncilReport Through(Func<string, string> door)
    {
        ArgumentNullException.ThrowIfNull(door);
        string before = JsonSerializer.Serialize(this, Wire), after = door(before);
        return after == before ? this : JsonSerializer.Deserialize<WingCouncilReport>(after, Wire) ?? throw new ContractError("WING-ARTIFACT-INVALID");
    }

    public static WingCouncilReport Read(ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length is 0 or > 4_194_304) throw new ContractError("WING-ARTIFACT-INVALID");
        try
        {
            var report = JsonSerializer.Deserialize<WingCouncilReport>(utf8, Wire)
                ?? throw new ContractError("WING-ARTIFACT-INVALID");
            report.VerifyArtifacts();
            return report;
        }
        catch (JsonException) { throw new ContractError("WING-ARTIFACT-INVALID"); }
    }

    public void VerifyArtifacts()
    {
        if (SchemaVersion != 1 || ArtifactKind != "wing-council" || Seats is not { Count: >= 2 and <= 4 } ||
            Seats.Any(s => s == null) || Seats.Select(s => s.SeatId).Distinct().Count() != Seats.Count ||
            Seats.Count(s => s.Coordinator) != 1 || Candidates is null ||
            Candidates.Any(c => c == null || c.Authors is not { Count: > 0 } ||
                c.Authors.Any(author => !Seats.Any(s => s.SeatId == author))) ||
            Candidates.Select(c => (c.Generation, c.CandidateId)).Distinct().Count() != Candidates.Count ||
            Facts is not { Count: > 0 } || Facts.Any(f => f == null || string.IsNullOrWhiteSpace(f.FactId) ||
                string.IsNullOrWhiteSpace(f.Kind)) || Facts.Select(f => f.FactId).Distinct().Count() != Facts.Count)
            throw new ContractError("WING-ARTIFACT-INVALID");
        foreach (var row in Candidates) row.VerifyAndDecodeFoilDsl();
        if (Facts.Any(f => f.Kind is "model-answer" or "draft-assessment" || f.Kind == "terminal" &&
                Text(f.Data, "outcome")?.StartsWith("Source", StringComparison.OrdinalIgnoreCase) == true) ||
            IsSourceTemplate(Versions?.GetValueOrDefault("template.open")))
            VerifySourceReview();
        if (Versions?.TryGetValue("mode", out string? mode) == true && mode != (IsSourceTemplate(Versions.GetValueOrDefault("template.open"))
                ? CouncilMode.NativeSource : CouncilMode.StructuredOnly).Wire())
            throw new ContractError("WING-ARTIFACT-INVALID");
    }

    /// <summary>Version 2 shows a third section and the rules of a draft. A report of either version is a native review.</summary>
    private static bool IsSourceTemplate(string? template) => template is "council-source-open/1" or "council-source-open/2";

    /// <summary>The stored mode. A report from before the mode was stored has one only where its opening template proves it
    /// (that template was never used without the designer's words); otherwise null, which a reader shows as not recorded.</summary>
    public CouncilMode? RecordedMode() =>
        IsSourceTemplate(Versions.GetValueOrDefault("template.open")) ? CouncilMode.NativeSource :
        Versions.ContainsKey("mode") ? CouncilMode.StructuredOnly : null;

    /// <summary>
    /// The only place that decides the state of a native design review, from the accepted answers alone. The engine seals
    /// this state and every reader verifies it (Ruling 413 D7). A refused, invalid or lost answer leaves no "model-answer"
    /// fact, so it can never count. Failed: no opening answer, or fewer than two seats left. Complete: each seat answered the
    /// three rounds and the coordinator, or its stand-in, closed. Everything else is Partial and names what is missing.
    /// </summary>
    /// <param name="countSilent">Reports of the first template counted a seat that never answered; they keep their state.</param>
    public static CouncilReview ReviewOf(IReadOnlyList<CouncilSeatSnapshot> seats, IReadOnlyList<CouncilFact> facts, bool countSilent = false)
    {
        var answered = facts.Where(f => f.Kind == "model-answer").Select(f => (Text(f.Data, "seat"), f.Stage)).ToHashSet();
        var lost = facts.Where(f => f.Kind == "seat-unavailable").Select(f => Text(f.Data, "seat")).ToHashSet();
        string closer = facts.Where(f => f is { Kind: "coordinator-succession", Stage: "converge" }).Select(f => Text(f.Data, "to"))
            .LastOrDefault() ?? seats.First(s => s.Coordinator).SeatId;
        var missing = new List<(string SeatId, string Stage)>();
        foreach (var seat in seats)
            foreach (string stage in (string[])["open", "collaborate", "disconfirm", "converge"])
                if (stage == "converge" ? seat.SeatId == closer && !answered.Any(a => a.Stage == stage) : !answered.Contains((seat.SeatId, stage)))
                    missing.Add((seat.SeatId, stage));
        var withheld = facts.Where(f => f.Kind == "draft-withheld" || f.Kind == "model-answer" &&
                f.Data.TryGetProperty("withheld", out var flag) && flag.ValueKind == JsonValueKind.True)
            .Select(f => (SeatId: Text(f.Data, "seat")!, f.Stage)).ToArray();
        bool opened = answered.Any(a => a.Stage == "open");
        bool belowQuorum = opened && seats.Count(s => !lost.Contains(s.SeatId) && (countSilent || answered.Any(a => a.Item1 == s.SeatId))) < 2;
        return new(!opened || belowQuorum ? CouncilReviewState.Failed : missing.Count + withheld.Length > 0 ? CouncilReviewState.Partial : CouncilReviewState.Complete,
            belowQuorum, missing, withheld);
    }

    /// <summary>The state of this stored review, by the rule of its own template.</summary>
    public CouncilReview Review() => ReviewOf(Seats, Facts, countSilent: CountsSilentSeats());
    public bool CountsSilentSeats() => Versions?.GetValueOrDefault("template.open") == "council-source-open/1";

    private static string? Text(JsonElement d, string name) =>
        d.ValueKind == JsonValueKind.Object && d.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private void VerifySourceReview()
    {
        static void Check(bool valid)
        {
            if (!valid) throw new ContractError("WING-ARTIFACT-INVALID");
        }
        Check(Candidates.Count == 0 && IsSourceTemplate(Versions?.GetValueOrDefault("template.open")));
        Check(Facts.Count(f => f.Kind == "terminal") == 1);
        var seen = new Dictionary<(string Stage, string Seat), string?>();
        var measured = new HashSet<(string Stage, string Seat)>();
        foreach (var fact in Facts)
        {
            var d = fact.Data;
            if (fact.Kind == "terminal")
                Check(Text(d, "pick") == null && Text(d, "runnerUp") == null &&
                    (Text(d, "outcome") is "Cancelled" or "StoppedByRefusal" ||
                     Text(d, "outcome") == "Source" + Review().State));
            if (fact.Kind is not ("model-answer" or "draft-assessment" or "draft-withheld")) continue;
            string? seat = Text(d, "seat");
            Check(seat != null && Seats.Any(s => s.SeatId == seat));
            var key = (fact.Stage, seat!);
            if (fact.Kind == "draft-withheld")
            {
                Check(seen.TryGetValue(key, out string? kept) && kept != null);
                continue;
            }
            if (fact.Kind == "draft-assessment")
            {
                Check(seen.TryGetValue(key, out string? source) && source != null &&
                    source == Text(d, "sourceBlake3") && measured.Add(key));
                continue;
            }
            var foil = Text(d, "foilDsl");
            Check(foil != null && !string.IsNullOrWhiteSpace(Text(d, "answer")) &&
                d.TryGetProperty("withheld", out var flag) && flag.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                (!flag.GetBoolean() || foil.Length == 0) &&
                (fact.Stage is "open" or "collaborate" || fact.Stage is "disconfirm" or "converge" && foil.Length == 0));
            string? digest = foil!.Length == 0 ? null : Identity.Blake3(System.Text.Encoding.UTF8.GetBytes(foil));
            Check(Text(d, "sourceBlake3") == digest && seen.TryAdd(key, digest));
        }
        Check(seen.Keys.Count(k => k.Stage == "converge") <= 1);
    }
}

public enum CouncilRepairKind { ChannelDelta, AssignProfile, SetArchAngle, SetWashout }
public enum CouncilSeverity { Advisory, Major, HardVeto }
public enum CouncilVetoVerdict { Upheld, Dismissed, UpheldRepaired }
public sealed record CouncilInheritedTrait(BlindCandidateId CandidateId, string Trait, string LedgerMetricCited);
public sealed record CouncilRepairAction(CouncilRepairKind Op, double? Value = null, string? Channel = null,
    double? Eta = null, string? ProfileId = null);
public sealed record CouncilAdversaryFinding(string FindingId, BlindCandidateId CandidateId, string Dimension,
    CouncilSeverity Severity, string ComputeReceiptCitation, string Rationale, CouncilRepairAction? Repair = null);
public sealed record CouncilAdjudication(string FindingId, CouncilVetoVerdict Verdict, string Reason);
public sealed record WingCouncilReviewProposal(string Stage, string PacketBlake3,
    IReadOnlyList<CouncilAdversaryFinding>? Findings = null, IReadOnlyList<CouncilAdjudication>? Adjudications = null,
    IReadOnlyList<BlindCandidateId>? ProposedOrder = null);

public static class CouncilReviewVerifier
{
    public static string? VerifyStrategy(WingStrategyProposal proposal, string? stage, string? packetBlake3,
        IReadOnlySet<BlindCandidateId>? targets = null)
    {
        if ((stage != null || packetBlake3 != null) &&
            (string.IsNullOrWhiteSpace(packetBlake3) || proposal.PacketBlake3 != packetBlake3))
            return "WING-COUNCIL-STALE-PACKET";
        if (stage is not (null or "open" or "collaborate") ||
            stage != "open" && (proposal.Thesis != null || proposal.Assumptions != null || proposal.FailureEdge != null) ||
            stage != "collaborate" && (proposal.InheritsFrom != null || proposal.GoalSeekTargets != null))
            return "WING-COUNCIL-STAGE";
        if (proposal.InheritsFrom?.Any(t => string.IsNullOrWhiteSpace(t.LedgerMetricCited) ||
            targets != null && !targets.Contains(t.CandidateId)) == true)
            return "WING-COUNCIL-REVIEW-INVALID";
        return null;
    }

    public static string? Verify(WingCouncilReviewProposal review, string? stage, string? packetBlake3,
        IReadOnlySet<BlindCandidateId>? targets = null)
    {
        if (string.IsNullOrEmpty(packetBlake3) || review.PacketBlake3 != packetBlake3)
            return "WING-COUNCIL-STALE-PACKET";
        if (stage != review.Stage) return "WING-COUNCIL-STAGE";
        var findings = review.Findings;
        var rulings = review.Adjudications;
        var order = review.ProposedOrder;
        return review.Stage switch
        {
            "disconfirm" when findings != null && rulings == null && order == null &&
                findings.All(f => f != null && (targets == null || targets.Contains(f.CandidateId))) &&
                findings.Select(f => f.FindingId).Distinct().Count() == findings.Count => null,
            "converge" when findings == null && rulings != null && order != null &&
                order.Distinct().Count() == order.Count && order.All(id => targets == null || targets.Contains(id)) &&
                rulings.All(r => r != null) && rulings.Select(r => r.FindingId).Distinct().Count() == rulings.Count => null,
            _ => "WING-COUNCIL-REVIEW-INVALID"
        };
    }

    // Only the local evidence resolver supplies these predicates. Missing evidence never clears a veto.
    public static string? RefusalFor(CouncilAdjudication ruling, bool coordinatorIsAuthor,
        bool? receiptSupportsVeto, bool postRepairClearance) => ruling.Verdict switch
    {
        CouncilVetoVerdict.Upheld => null,
        CouncilVetoVerdict.UpheldRepaired when postRepairClearance => null,
        _ when coordinatorIsAuthor => "WING-COUNCIL-COI-DISMISSAL",
        CouncilVetoVerdict.Dismissed when receiptSupportsVeto == false => null,
        _ => "WING-COUNCIL-UNSUPPORTED-RULING"
    };
}
