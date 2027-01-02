using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.WingDesign.CouncilContextPacketBuilder;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>Terminal outcome of a council run (spec §A5 <c>Council Outcome</c>).</summary>
public enum CouncilOutcome
{
    Converged,
    AllVetoedFallbackToT1,
    NoFeasibleCandidate,
    FellBackToT2,
    FellBackToT1,
    Cancelled,
    StoppedByRefusal,
    SourceFailed,
    SourcePartial,
    SourceComplete
}

/// <param name="MaxEvalsPerArchetype">Goal-seek evaluations per finalist, clamped to 1..8 (MRC-10).</param>
/// <param name="WallBudgetSeconds">Goal-seek wall budget, clamped to 1..300 s (MRC-10).</param>
/// <param name="RetryDelay">The wait before the single transient retry; defaults to <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</param>
public sealed record CouncilEngineOptions(
    int MaxEvalsPerArchetype = 8,
    int WallBudgetSeconds = 300,
    int StationCount = 3,
    int BaselineCandidateCount = 3,
    Func<TimeSpan, CancellationToken, Task>? RetryDelay = null,
    Func<DateTimeOffset>? Clock = null,
    int? StageDeadlineSeconds = null);

public sealed record CouncilSeatExclusion(AssistantProviderKind ProviderKind, string Code, string Reason);

/// <summary>The zero-send preview: the consent to accept plus everything the designer must see before any byte leaves.</summary>
public sealed record CouncilConsentPreview(
    CouncilBatchConsent Consent,
    IReadOnlyList<CouncilSeatExclusion> Excluded,
    IReadOnlyList<int> RemainingDailyRequests,
    AssistantProviderKind? CoordinatorReassignedFrom,
    int MaxEvalsPerArchetype,
    int WallBudgetSeconds,
    int SuccessionOrderCount);

public sealed record CouncilRunResult(
    WingCouncilReport Report,
    CouncilOutcome Outcome,
    bool DegradedQuorum,
    bool LeanSkippedStage2,
    string? PickCandidateId,
    string? RunnerUpCandidateId,
    string Badge,
    WingStrategyReport? Fallback,
    string? StopCode,
    int LogicalCalls,
    int PhysicalRequests,
    bool Tier2UnverifiedFor3dRans = true)
{
    public WingGoalSeekCandidateResult? OfflineBaseline { get; init; }
}

/// <summary>The eight bounded-tag council instruments on the wing telemetry meter (architecture §5, MRC-15).</summary>
internal static class CouncilTelemetry
{
    public static readonly Counter<long> Runs = WingDesignTelemetry.Meter.CreateCounter<long>("wing.council.runs");
    public static readonly Histogram<double> DurationMs = WingDesignTelemetry.Meter.CreateHistogram<double>("wing.council.duration_ms", "ms");
    public static readonly Counter<long> Calls = WingDesignTelemetry.Meter.CreateCounter<long>("wing.council.calls");
    public static readonly Counter<long> Requests = WingDesignTelemetry.Meter.CreateCounter<long>("wing.council.requests");
    public static readonly Histogram<double> CallDurationMs = WingDesignTelemetry.Meter.CreateHistogram<double>("wing.council.call.duration_ms", "ms");
    public static readonly Counter<long> Tokens = WingDesignTelemetry.Meter.CreateCounter<long>("wing.council.tokens");
    public static readonly Counter<long> Findings = WingDesignTelemetry.Meter.CreateCounter<long>("wing.council.findings");
    public static readonly Counter<long> Adjudications = WingDesignTelemetry.Meter.CreateCounter<long>("wing.council.adjudications");

    public static KeyValuePair<string, object?> Tag(string key, object? value) => new(key, value);
}

/// <summary>
/// T3 Compute-Mediated Deterministic-Arbiter Rigor Council (ADR-0020, FR-192, MRC-08..MRC-15). LOA E Generate-Verify-Select
/// with B Adversarial Ensemble cross-examination; patterns: Deterministic Verifier (<see cref="CouncilComputeBarrier"/>),
/// Adversarial Debater (stages 2–3) and Receipt Ledger (<see cref="WingCouncilReport"/> facts). Every model call goes through
/// the concrete <see cref="AssistantService"/>, one consented seat at a time; only local code compiles, measures,
/// sustains a veto or picks. A pick stays Tier-2 screening evidence (<c>Tier2UnverifiedFor3dRans</c>, COMMIT-01).
/// </summary>
public sealed partial class MultiModelRigorCouncil : ISkippableRigorCouncil
{
    public const int OrdinarySeatWorstCaseRequests = 6;
    public const int CoordinatorWorstCaseRequests = 8;
    /// <summary>A native review: two draft stages with two mends each, the challenge and, for any seat, the closing word; each sent twice.</summary>
    public const int NativeSeatWorstCaseRequests = 2 * (CouncilBatchConsent.DraftStages * (1 + CouncilBatchConsent.MendsPerDraft) + 2);
    private static int WorstCase(CouncilMode mode, bool coordinator) => mode == CouncilMode.NativeSource ? NativeSeatWorstCaseRequests
        : coordinator ? CoordinatorWorstCaseRequests : OrdinarySeatWorstCaseRequests;
    public const int MaxGoalSeekEvals = 8;
    public const int MaxGoalSeekWallSeconds = 300;
    public const string Redacted = "[REDACTED_IDENTITY]";
    public const string RedactedClaim = "[REDACTED_CLAIM]";
    private const string KnowledgeQuery = "hydrofoil multi-section wing design principles cavitation tip lift";
    private const string FallbackText = "The council could not use this reply.";

    private static readonly Regex IdentityRegex = new(
        @"(?i)\b(?:anthropic|claude|openai|chatgpt|gpt|google|gemini|xai|grok|fable|opus|sonnet|haiku)\b", RegexOptions.CultureInvariant);

    private readonly AssistantService assistant;
    private readonly IAssistantSettingsStore store;
    private readonly OfflineWingStrategist offline;
    private readonly CouncilContextPacketBuilder packets;
    private readonly ICouncilMeasurer measurer;
    private readonly CouncilEngineOptions options;
    private readonly Func<DateTimeOffset> clock;
    private readonly ConcurrentDictionary<string, PreviewState> issued = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> spent = new(StringComparer.Ordinal);
    // Every run that lives, by its consent: a consent is spent once.
    private readonly ConcurrentDictionary<string, Run> running = new(StringComparer.Ordinal);

    public MultiModelRigorCouncil(AssistantService assistant, IAssistantSettingsStore store,
        CatalogEnvelopeEvaluator? envelopes = null, ICouncilMeasurer? measurer = null, CouncilEngineOptions? options = null)
    {
        this.assistant = assistant ?? throw new ArgumentNullException(nameof(assistant));
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        var evaluator = envelopes ?? new CatalogEnvelopeEvaluator();
        offline = new OfflineWingStrategist(evaluator);
        packets = new CouncilContextPacketBuilder(evaluator);
        this.measurer = measurer ?? new GoalSeekCouncilMeasurer();
        this.options = options ?? new CouncilEngineOptions();
        clock = this.options.Clock ?? (() => DateTimeOffset.UtcNow);
    }

    private int GoalSeekEvals => Math.Clamp(options.MaxEvalsPerArchetype, 1, MaxGoalSeekEvals);
    private int GoalSeekWall => Math.Clamp(options.WallBudgetSeconds, 1, MaxGoalSeekWallSeconds);

    private sealed record PreviewState(CouncilBatchConsent Consent, WingDesignBrief Brief, WingStrategyReport Baseline,
        WingGoalSeekReport BaselineMeasured);

    private sealed class CouncilStop(string code, string reason) : Exception(reason)
    {
        public string Code { get; } = code;
    }

    private sealed class Seat(int index, CouncilSeatSpec spec, bool coordinator)
    {
        public int Index { get; } = index;
        public string Id { get; } = "seat-" + (index + 1).ToString(CultureInfo.InvariantCulture);
        public CouncilSeatSpec Spec { get; } = spec;
        public bool Coordinator { get; } = coordinator;
        public string Provider => Spec.ProviderKind.ToString();
        public volatile bool Available = true;
        public volatile bool Answered;
        public string? LostCode;
    }

    private sealed class Candidate
    {
        public required BlindCandidateId Blind { get; init; }
        public required int Generation { get; init; }
        public required IReadOnlyList<string> Authors { get; init; }
        /// <summary>Seats that proposed the same hybrid as its author. They may review it, but not dismiss a veto on it.</summary>
        public IReadOnlyList<string> Endorsers { get; init; } = [];
        public required WingStrategyProposal Parameters { get; init; }
        public required WingStrategyCandidateRecord Original { get; init; }
        public required WingStrategyCandidateRecord Record { get; set; }
        public string? ParentKey { get; init; }
        public Candidate? Parent { get; init; }
        public IReadOnlyList<(string Field, string Text)> PeerText { get; init; } = [];
        public WingGoalSeekCandidateResult? Measured { get; set; }
        public IReadOnlyList<CouncilComputeReceipt> Receipts { get; set; } = [];
        public bool Reviewed { get; set; }
        public string Display => CouncilComputeBarrier.Display(Blind);
        public string Ascii => CouncilComputeBarrier.Ascii(Blind);
        public string Key => $"g{Generation.ToString(CultureInfo.InvariantCulture)}:{Display}";
        public string Slug => $"g{Generation.ToString(CultureInfo.InvariantCulture)}-{Ascii}";
        public bool Feasible => Measured is { Feasible: true };
    }

    private sealed class SeatCall(Seat seat, string stage, PreparedAssistantCall prepared, AssistantValidationInput input,
        IReadOnlyList<Candidate> targets)
    {
        public Seat Seat { get; } = seat;
        public string Stage { get; } = stage;
        public PreparedAssistantCall Prepared { get; } = prepared;
        public AssistantValidationInput Input { get; } = input;
        public IReadOnlyList<Candidate> Targets { get; } = targets;
        public List<Dictionary<string, object?>> Attempts { get; } = [];
        public int InFlightOrdinal = -1;
        public bool Finished;
        public volatile bool SkippedByOperator;
        public CancellationTokenSource? SeatCts;
        public volatile string LivePhase = "queued";
        public AssistantResponseValidation? Validation;
        public CouncilSourceReply? SourceReply;
        public CouncilSourceAssessment? Check;
        /// <summary>The mends of this call's draft, in order. Empty for a mend itself.</summary>
        public List<DraftMend> Mends { get; } = [];
        public int MendNumber;
        /// <summary>What is set aside for the request that is out now.</summary>
        public decimal Reserved;
        /// <summary>What the person's money stop held back in this call (a mend or a repeat), and the cost at that moment.</summary>
        public (string What, decimal Spent)? Withheld;
        public long StartedAt;
        public string? RefusalCode;
        public Dictionary<string, object?>? SizeRefusal;
    }

    private sealed class Finding(string id, Seat reviewer, CouncilAdversaryFinding raw, CouncilVetoEvidence evidence, Candidate target)
    {
        public string Id { get; } = id;
        public Seat Reviewer { get; } = reviewer;
        public CouncilAdversaryFinding Raw { get; } = raw;
        public CouncilVetoEvidence Evidence { get; } = evidence;
        public Candidate Target { get; } = target;
        public Candidate? Child { get; set; }
        public bool? ClearedOnChild { get; set; }
    }

    private sealed class Run(PreviewState state, CouncilBatchConsent consent, Seat[] seats, RedactionContext redaction)
    {
        // Each saved key, longest form first, also as JSON, a link or base64 would write it.
        private readonly string[] keyForms = [.. (redaction.AdditionalSecrets ?? []).Select(k => k.Trim()).Where(k => k.Length >= AssistantSettings.MinKeyLength)
            .SelectMany(k => new[] { k, JsonEncodedText.Encode(k).ToString(), Uri.EscapeDataString(k), Convert.ToBase64String(Encoding.UTF8.GetBytes(k)) })
            .Distinct().OrderByDescending(k => k.Length)];

        /// <summary>Every text of this run passes it on its way to a file or a screen, whoever wrote the text and whichever field holds it.</summary>
        public string Door(string text) => keyForms.Aggregate(text, (t, key) => t.Replace(key, "[REDACTED_SECRET]", StringComparison.Ordinal));
        /// <summary>Seats that this run lost and has not yet written down. Another run on the same engine has its own.</summary>
        public ConcurrentQueue<(Seat Seat, string Code)> Lost { get; } = new();
        /// <summary>This run alone, also when two runs have one consent.</summary>
        public string AllowanceId { get; init; } = "";
        public RedactionContext Redaction { get; } = redaction;
        public object Sync { get; } = new();
        public PreviewState State { get; } = state;
        public CouncilBatchConsent Consent { get; } = consent;
        public Seat[] Seats { get; } = seats;
        public WingDesignBrief Brief => State.Brief;
        public int Seed => Consent.Packet.Seed;
        public string RunId { get; } = "cr-" + Identity.Blake3(Encoding.UTF8.GetBytes(consent.ConsentId + ":" +
            consent.Packet.Seed.ToString(CultureInfo.InvariantCulture)))[..32];
        public List<CouncilFact> Facts { get; } = [];
        public List<Candidate> Ledger { get; } = [];
        public List<SeatCall>? Pending;
        public string Stage = "consent";
        public int Logical;
        public int Physical;
        public bool Lean;
        public bool Stage4Spent;
        public CouncilPurse Purse { get; } = new(consent.StopAtDollars);
        /// <summary>Set when the amount could not carry a whole round.</summary>
        public bool Stopped;
        public int PacketBytes { get; } = Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText);
    }

    // ── Preview (MRC-08): zero sends, exact terms, exclusions and succession ─────────────────────────────────────────────

    Task<CouncilBatchConsent> IMultiModelRigorCouncil.PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
        AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct) => PreviewAsync(brief, seats, coordinator, seed, mode, ct);

    public async Task<CouncilBatchConsent> PreviewAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
        AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct, StudioCouncilPriorContext? priorSession = null) =>
        (await PrepareBatchConsentAsync(brief, seats, coordinator, seed, mode, ct, priorSession).ConfigureAwait(false)).Consent;

    /// <summary>
    /// Re-resolves every roster seat against the current settings (frontier id, live v3.0 receipt, origin, limits), excludes
    /// a seat with less than its worst-case daily headroom (6 requests; 8 for the coordinator), designates a coordinator in
    /// roster succession order, measures the T1 baseline and freezes the packet. Sends nothing.
    /// </summary>
    public async Task<CouncilConsentPreview> PrepareBatchConsentAsync(WingDesignBrief brief, IReadOnlyList<CouncilSeatSpec> seats,
        AssistantProviderKind coordinator, int seed, CouncilMode mode, CancellationToken ct, StudioCouncilPriorContext? priorSession = null)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(seats);
        if (mode == CouncilMode.NativeSource && string.IsNullOrWhiteSpace(brief.RawUserPrompt))
            throw new ContractError("WING-COUNCIL-NO-WORDS", "A design review needs a written request.");
        if (seats.Count is < 2 or > 4 || seats.Any(s => s is null) ||
            seats.Select(s => s.ProviderKind).Distinct().Count() != seats.Count ||
            seats.All(s => s.ProviderKind != coordinator))
            throw new ContractError("WING-COUNCIL-ROSTER-INVALID", "A council roster names 2 to 4 distinct providers and includes its coordinator.");

        var loaded = await store.LoadSettingsAsync(ct).ConfigureAwait(false);
        if (loaded.NeverWrite) throw new ContractError(loaded.Codes.FirstOrDefault() ?? "ASSISTANT-SETTINGS");
        var record = await store.ReadLedgerRowsAsync(ct).ConfigureAwait(false);
        var earlier = CouncilLedger.Of(record.OrRefuse()) with { SetAside = record.SetAside };
        var today = DateOnly.FromDateTime(clock().UtcDateTime);
        var admitted = new List<(CouncilSeatSpec Spec, int Headroom)>();
        var excluded = new List<CouncilSeatExclusion>();
        foreach (var requested in seats)
        {
            int used = await store.CountDailyRequestsUtcAsync(requested.ProviderKind, today, ct).ConfigureAwait(false);
            if (used == int.MaxValue)
            {
                excluded.Add(new(requested.ProviderKind, "ASSISTANT-QUOTA-UNAVAILABLE", "Daily usage could not be read."));
                continue;
            }
            CouncilSeatSpec fresh;
            try { fresh = CouncilSeatSpec.Resolve(loaded.Settings, requested.ProviderKind, used); }
            catch (ContractError e)
            {
                excluded.Add(new(requested.ProviderKind, e.Code, e.Code == FrontierModelId.Refusal
                    ? "Not a frontier model for foil design." : "Seat is not eligible."));
                continue;
            }
            int headroom = fresh.DailyRequestCap - used;
            if (headroom < WorstCase(mode, false))
            {
                excluded.Add(new(requested.ProviderKind, "ASSISTANT-DAILY-CAP", "Daily cap reached"));
                continue;
            }
            admitted.Add((fresh, headroom));
        }
        if (admitted.Count < 2)
            throw new ContractError("WING-COUNCIL-BELOW-QUORUM",
                "Fewer than two eligible seats: " + string.Join(", ", excluded.Select(e => $"{e.ProviderKind} {e.Code}")) +
                ". Use the single-model strategy instead.");

        AssistantProviderKind? reassignedFrom = null;
        var designated = admitted.FirstOrDefault(a => a.Spec.ProviderKind == coordinator && a.Headroom >= WorstCase(mode, true));
        if (designated.Spec is null)
        {
            designated = admitted.FirstOrDefault(a => a.Headroom >= WorstCase(mode, true));
            if (designated.Spec is null)
                throw new ContractError("ASSISTANT-DAILY-CAP", "No seat has the coordinator's worst-case daily headroom.");
            reassignedFrom = coordinator;
        }

        var baseline = offline.Strategize(brief, Math.Clamp(options.BaselineCandidateCount, 2, 4), options.StationCount, seed, ct);
        var baselineMeasured = measurer.Measure(new WingGoalSeekRequest(brief, baseline, 1, GoalSeekWall, seed), ct);
        var templates = TemplatesOf(mode);
        var packet = packets.Build(brief, baseline, baselineMeasured, seed, mode, templates, ct, priorSession,
            mode == CouncilMode.NativeSource ? assistant.CouncilRedaction() : null);   // no words, no key read
        var specs = admitted.Select(a => a.Spec).ToArray();
        string consentId = ConsentIdFor(packet, specs, designated.Spec.ProviderKind, templates);
        var consent = new CouncilBatchConsent(consentId, packet, specs, designated.Spec.ProviderKind, templates, mode);
        consent = consent with { Earlier = earlier };
        issued[consentId] = new PreviewState(consent, brief, baseline, baselineMeasured);
        return new CouncilConsentPreview(consent, excluded, admitted.Select(a => a.Headroom).ToArray(), reassignedFrom,
            GoalSeekEvals, GoalSeekWall, specs.Length);
    }

    /// <summary>
    /// Rebinds an issued preview consent in-situ when the designer selects a subset/superset of eligible council seats
    /// or switches the coordinator directly on <c>CouncilConsentCard</c> before approving the run (zero recomputation of T1 baseline).
    /// </summary>
    public CouncilBatchConsent RebindSeats(
        CouncilBatchConsent existing,
        IReadOnlyList<CouncilSeatSpec> selectedSeats,
        AssistantProviderKind preferredCoordinator)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(selectedSeats);
        if (!issued.TryGetValue(existing.ConsentId, out var state))
            throw new ContractError("WING-COUNCIL-CONSENT-MISMATCH", "Cannot rebind seats on an unknown consent preview.");
        if (selectedSeats.Count is < 2 or > 4 || selectedSeats.Select(s => s.ProviderKind).Distinct().Count() != selectedSeats.Count)
            throw new ContractError("WING-COUNCIL-BELOW-QUORUM", "Select between 2 and 4 distinct evaluated council models.");

        var specs = selectedSeats.ToArray();
        foreach (var s in specs)
        {
            int headroom = s.DailyRequestCap - s.DailyUsedUtc;
            if (headroom < WorstCase(state.Consent.Mode, false))
                throw new ContractError("ASSISTANT-DAILY-CAP", $"{ProviderLabel(s.ProviderKind)} has insufficient daily headroom.");
        }

        var designated = specs.FirstOrDefault(s => s.ProviderKind == preferredCoordinator &&
            (s.DailyRequestCap - s.DailyUsedUtc) >= WorstCase(state.Consent.Mode, true));
        designated ??= specs.FirstOrDefault(s => (s.DailyRequestCap - s.DailyUsedUtc) >= WorstCase(state.Consent.Mode, true))
            ?? throw new ContractError("ASSISTANT-DAILY-CAP", "No selected model has the coordinator's worst-case daily headroom.");

        string consentId = CouncilContextPacketBuilder.ConsentIdFor(
            state.Consent.Packet,
            specs,
            designated.ProviderKind,
            state.Consent.TemplateVersions);
        var rebound = new CouncilBatchConsent(
            consentId,
            state.Consent.Packet,
            specs,
            designated.ProviderKind,
            state.Consent.TemplateVersions,
            state.Consent.Mode) { Earlier = state.Consent.Earlier };
        issued[consentId] = state with { Consent = rebound };
        return rebound;
    }

    // ── Run ──────────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<WingCouncilReport> RunAsync(CouncilBatchConsent accepted, IProgress<CouncilProgressUpdate>? progress = null,
        CancellationToken ct = default) =>
        (await RunDetailedAsync(accepted, progress, ct).ConfigureAwait(false)).Report;

    internal static string ProviderLabel(AssistantProviderKind kind) => kind switch
    {
        AssistantProviderKind.Anthropic => "Anthropic",
        AssistantProviderKind.OpenAiCompatible => "OpenAI-compatible",
        AssistantProviderKind.GoogleGemini => "Google Gemini",
        AssistantProviderKind.XaiGrok => "xAI Grok",
        _ => "Model seat"
    };

    internal static string PlainReasonForCode(string? code) => code switch
    {
        "ASSISTANT-AUTH-FAILED" => "authentication check failed",
        "ASSISTANT-QUOTA-EXHAUSTED" => "account credits or quota exhausted",
        "ASSISTANT-RATE-LIMITED" or "ASSISTANT-DAILY-CAP" => "provider rate limit reached",
        "ASSISTANT-TIMEOUT" => "provider timed out",
        "ASSISTANT-NETWORK" => "network connection interrupted",
        "ASSISTANT-PROVIDER-ERROR" => "provider reported an error",
        "ASSISTANT-STREAM-CUT" => "reply broke off before the provider closed it",
        StoreFailed => "Workbench could not write its record of the request",
        "ASSISTANT-INCOMPLETE-RESPONSE" => "reply stopped before completion",
        "ASSISTANT-RESPONSE-TRUNCATED" => "reply cut off at its output limit",
        "ASSISTANT-MODEL-REFUSED" => "model declined this prompt",
        "ASSISTANT-RESPONSE-TOO-LARGE" => "reply exceeded response size cap",
        "WING-COUNCIL-SEAT-SKIPPED" => "skipped by user",
        "WING-COUNCIL-STAGE-DEADLINE" => "stage deadline reached",
        _ => "did not match the stage contract"
    };

    public IReadOnlyList<AssistantProviderKind> GetSkippableProviders(string consentId)
    {
        if (!running.TryGetValue(consentId, out var run))
            return [];

        lock (run.Sync)
        {
            if (run.Pending is not { Count: > 0 } pending)
                return [];

            return pending
                .Where(CanSkipLocked)
                .Select(c => c.Seat.Spec.ProviderKind)
                .Distinct()
                .ToArray();
        }
    }

    /// <summary>A mend, and the closing word of a native review: a skip ends this call alone. The seat stays, because its draft
    /// is already kept, or because another seat takes the role.</summary>
    private static bool SkipEndsTheCallOnly(Run run, SeatCall call) =>
        call.MendNumber > 0 || run.Consent.UsesSourceReplies && call.Stage == CouncilStageTemplates.Converge;

    // Any model that the council waits for. With one left there is no council any more, and the result says so.
    private static bool CanSkipLocked(SeatCall call) => !call.Finished && call.Seat.Available && !call.SkippedByOperator;

    public bool TrySkipSeat(string consentId, AssistantProviderKind provider)
    {
        if (!running.TryGetValue(consentId, out var run))
            return false;

        CancellationTokenSource? ctsToCancel;
        lock (run.Sync)
        {
            if (run.Pending is not { Count: > 0 } pending)
                return false;

            var call = pending.FirstOrDefault(c => c.Seat.Spec.ProviderKind == provider && CanSkipLocked(c));
            if (call is null)
                return false;

            call.SkippedByOperator = true;
            call.LivePhase = "skipped";
            if (!SkipEndsTheCallOnly(run, call))
                MarkUnavailableLocked(run, call.Seat, "WING-COUNCIL-SEAT-SKIPPED", buffer: true);
            ctsToCancel = call.SeatCts;
        }

        try { ctsToCancel?.Cancel(); }
        catch (ObjectDisposedException) { }
        return true;
    }

    public async Task<CouncilRunResult> RunDetailedAsync(CouncilBatchConsent accepted,
        IProgress<CouncilProgressUpdate>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        if (!accepted.Accepted || !issued.TryGetValue(accepted.ConsentId, out var state) || !SameTerms(state.Consent, accepted))
            throw new ContractError("WING-COUNCIL-CONSENT-MISMATCH", "The run is not covered by an accepted consent preview.");
        // From here on this run holds its amount, and another one that starts now cannot count on it.
        string id = Guid.NewGuid().ToString("N");
        using var allowance = await store.TakeAllowanceAsync(id, accepted.StopAtDollars, accepted.StopAtTotalDollars, ct).ConfigureAwait(false);
        // An amount of 0 that the person typed is a fault of its own, which StopProblem names.
        if (allowance.Dollars <= 0 && accepted.StopAtDollars is not <= 0)
            throw new ContractError("WING-COUNCIL-STOP-TOO-LOW", "Earlier and running councils use all of the total. Nothing is left for another.");
        accepted = accepted with { StopAtDollars = allowance.Dollars };
        if (CouncilModelTable.StopProblem(accepted, Encoding.UTF8.GetByteCount(accepted.Packet.CanonicalText)) is { } problem)
            throw new ContractError(problem.Code, problem.Reason);
        if (!spent.TryAdd(accepted.ConsentId, 0))
            throw new ContractError("WING-COUNCIL-CONSENT-MISMATCH", "This consent was already spent. Preview again.");

        var seats = accepted.Seats.Select((s, i) => new Seat(i, s, s.ProviderKind == accepted.CoordinatorProvider)).ToArray();
        var run = new Run(state, accepted, seats, assistant.CouncilRedaction()) { AllowanceId = id };
        running[accepted.ConsentId] = run;
        using var activity = WingDesignTelemetry.ActivitySource.StartActivity("wing.council");
        var sw = Stopwatch.StartNew();
        CouncilRunResult result;
        try
        {
            result = await ExecuteStagesAsync(run, progress, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Independent finalization: sealing is local and synchronous, so the cancelled caller gets every completed fact.
            FlushPending(run, cancelled: true);
            result = Seal(run, CouncilOutcome.Cancelled, null, null, "Council cancelled at stage " + run.Stage +
                ". An aborted request may still be billed.");
        }
        catch (CouncilStop stop)
        {
            FlushPending(run, cancelled: false);
            result = Seal(run, CouncilOutcome.StoppedByRefusal, null, stop.Code, stop.Message);
        }
        // Between the calls too: whatever the disk does, the answers that were paid for are sealed and returned.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            FlushPending(run, cancelled: false);
            result = Seal(run, CouncilOutcome.StoppedByRefusal, null, StoreFailed, "Workbench could not read or write its own files. The answers so far are kept.");
        }
        // Nor does a failure of our own measuring between the rounds take an answer with it.
        catch (Exception error) when (error is not OutOfMemoryException and not ContractError)
        {
            FlushPending(run, cancelled: false);
            result = Seal(run, CouncilOutcome.StoppedByRefusal, null, CheckFailed, "A check of Workbench failed, so the council stopped. The answers so far are kept.");
        }
        finally
        {
            running.TryRemove(accepted.ConsentId, out _);
        }
        sw.Stop();
        string outcome = result.Outcome.ToString();
        CouncilTelemetry.Runs.Add(1, CouncilTelemetry.Tag("outcome", outcome),
            CouncilTelemetry.Tag("seats", run.Seats.Count(s => s.Available)), CouncilTelemetry.Tag("lean", run.Lean));
        CouncilTelemetry.DurationMs.Record(sw.Elapsed.TotalMilliseconds, CouncilTelemetry.Tag("outcome", outcome));
        activity?.SetTag("outcome", outcome);
        return result;
    }

    private static IReadOnlyDictionary<string, string> TemplatesOf(CouncilMode mode) =>
        mode == CouncilMode.NativeSource ? SourceVersions : CouncilStageTemplates.Versions;

    private static bool SameTerms(CouncilBatchConsent a, CouncilBatchConsent b) =>
        a.ConsentId == b.ConsentId && a.Mode == b.Mode && a.Packet == b.Packet && a.CoordinatorProvider == b.CoordinatorProvider &&
        a.Seats.SequenceEqual(b.Seats) && a.TemplateVersions.Count == b.TemplateVersions.Count &&
        a.TemplateVersions.All(kv => b.TemplateVersions.TryGetValue(kv.Key, out var v) && v == kv.Value);

    private async Task<CouncilRunResult> ExecuteStagesAsync(Run run, IProgress<CouncilProgressUpdate>? progress, CancellationToken ct)
    {
        var consent = run.Consent;
        Fact(run, "consent", "consent", Map(("consentId", consent.ConsentId), ("packetBlake3", consent.Packet.PacketBlake3),
            ("mode", consent.Mode.Wire()),
            ("coordinator", run.Seats.First(s => s.Coordinator).Id), ("maxLogicalCalls", consent.MaxLogicalCalls),
            ("maxPhysicalRequests", consent.MaxPhysicalRequests), ("stopAtDollars", Num((double?)consent.StopAtDollars)),
            ("templates", consent.TemplateVersions.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .ToDictionary(kv => kv.Key, kv => (object?)kv.Value)),
            ("seats", run.Seats.Select(s => (object?)s.Id).ToList())));

        if (consent.UsesSourceReplies)
            return await SourceStagesAsync(run, progress, ct).ConfigureAwait(false);

        // Stage 1 · OPEN ──────────────────────────────────────────────────────────────────────────────────────────
        Enter(run, CouncilStageTemplates.Open, progress);
        var openPlan = run.Seats.Where(s => s.Available)
            .Select(s => (s, OpenPrompt(run))).ToList();
        var opened = await StageAsync(run, CouncilStageTemplates.Open, openPlan, progress, ct).ConfigureAwait(false);
        var hypotheses = new List<(Seat Seat, WingStrategyProposal Proposal, WingStrategyCandidateRecord Record)>();
        foreach (var call in opened.OrderBy(c => c.Seat.Index))
        {
            if (call.Validation?.WingStrategy is not { } raw) continue;
            var proposal = RedactClaims(run, call.Seat, raw);
            WingStrategyCandidateRecord record;
            try { record = CouncilComputeBarrier.Compile(offline, run.Brief, proposal, options.StationCount, ct); }
            catch (ContractError e)
            {
                Fact(run, "envelope-set-aside", run.Stage, Map(("seat", call.Seat.Id), ("code", e.Code)));
                continue;
            }
            hypotheses.Add((call.Seat, proposal, record));
        }
        if (NoCouncil(run)) return FallbackBelowQuorum(run, hypotheses.Select(h => (h.Seat, h.Record)).ToList());
        if (hypotheses.Count == 0)
            return SealFallback(run, CouncilOutcome.FellBackToT1, null, "No valid Stage 1 hypothesis.", ct);

        var blind1 = CouncilComputeBarrier.BlindIds(hypotheses.Count, run.Seed, 1);
        var round1 = hypotheses.Select((h, i) => new Candidate
        {
            Blind = blind1[i], Generation = 1, Authors = [h.Seat.Id], Parameters = h.Proposal, Original = h.Record,
            Record = h.Record, PeerText = PeerTexts(run, h.Proposal)
        }).OrderBy(c => c.Blind).ToList();
        Register(run, round1, "open");
        Measure(run, round1, 1, adoptMeasuredBytes: true, ct);

        // Stage 2 · COLLABORATE or the FR-150 lean path ─────────────────────────────────────────────────────────────
        Enter(run, CouncilStageTemplates.Collaborate, progress);
        List<Candidate> finalists;
        int? leader = CouncilComputeBarrier.LeanLeader(round1.Select(c => c.Measured!).ToArray());
        if (leader is { } lead)
        {
            run.Lean = true;
            Fact(run, "lean-skip", run.Stage, Map(("leader", round1[lead].Display),
                ("displayedCallBound", 2 * consent.Seats.Count + 1), ("reason", "FR-150 guarded dominance over every peer")));
            finalists = CarryForward(run, round1);
        }
        else
        {
            var targets = round1.Select(c => c.Blind).ToHashSet();
            var collaboratePlan = run.Seats.Where(s => s.Available)
                .Select(s => (s, CollaboratePrompt(run, round1, targets))).ToList();
            var collaborated = await StageAsync(run, CouncilStageTemplates.Collaborate, collaboratePlan, progress, ct).ConfigureAwait(false);
            finalists = Hybrids(run, round1, collaborated, ct);
            if (finalists.Count == 0)
            {
                Fact(run, "no-valid-hybrid", run.Stage, Map(("reason", "Every hybrid was refused; the Round-1 set is tuned.")));
                finalists = CarryForward(run, round1);
            }
        }
        if (NoCouncil(run)) return FallbackBelowQuorum(run, round1.Select(c => (SeatOf(run, c.Authors[0]), c.Original)).ToList());
        Fact(run, "goal-seek-clamp", run.Stage, Map(("maxEvalsPerArchetype", GoalSeekEvals), ("wallBudgetSeconds", GoalSeekWall),
            ("maxWorkers", Math.Max(1, Environment.ProcessorCount / 2))));
        Measure(run, finalists, GoalSeekEvals, adoptMeasuredBytes: true, ct);

        // Stage 3 · DISCONFIRM (author ≠ reviewer; an endorser may review) ───────────────────────────────────────────
        Enter(run, CouncilStageTemplates.Disconfirm, progress);
        var reviewPlan = new List<(Seat, StagePrompt)>();
        foreach (var seat in run.Seats.Where(s => s.Available))
        {
            var eligible = finalists.Where(f => !f.Authors.Contains(seat.Id)).ToList();
            if (eligible.Count == 0)
            {
                Fact(run, "no-eligible-target", run.Stage, Map(("seat", seat.Id)));
                continue;
            }
            reviewPlan.Add((seat, DisconfirmPrompt(run, eligible)));
        }
        var reviewed = await StageAsync(run, CouncilStageTemplates.Disconfirm, reviewPlan, progress, ct).ConfigureAwait(false);
        var findings = CollectFindings(run, reviewed);
        foreach (var f in finalists.Where(f => !f.Reviewed))
            Fact(run, "insufficient-review", run.Stage, Map(("candidate", f.Key), ("reason", "No independent reviewer replied.")));
        foreach (var f in finalists.Where(f => f.Reviewed))
        {
            string[] reviewers = [.. reviewed.Where(c => c.Validation?.WingCouncilReview != null && c.Targets.Contains(f)).Select(c => c.Seat.Id)];
            if (reviewers.All(f.Endorsers.Contains))
                Fact(run, "endorser-review", run.Stage, Map(("candidate", f.Key), ("reviewers", reviewers.Select(r => (object?)r).ToList()),
                    ("reason", "Every reviewer of this wing also endorsed it.")));
        }
        var repairs = Repair(run, finalists, findings, ct);
        if (NoCouncil(run)) return FallbackBelowQuorum(run, round1.Select(c => (SeatOf(run, c.Authors[0]), c.Original)).ToList());

        // Stage 4 · CONVERGE (designated coordinator, or the earliest available roster seat) ──────────────────────────
        Enter(run, CouncilStageTemplates.Converge, progress);
        var pool = finalists.Concat(repairs).ToList();
        var review = await ConvergeAsync(run, pool, findings, progress, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested(); // a cancel during the reply callback ends the run before a pick exists
        if (NoCouncil(run, atTheEnd: true)) return FallbackBelowQuorum(run, round1.Select(c => (SeatOf(run, c.Authors[0]), c.Original)).ToList());
        string? missingCode = review.Review == null ? review.Code ?? "WING-COUNCIL-NO-CONVERGENCE" : null;
        return Adjudicate(run, pool, findings, review.Review, review.Coordinator, missingCode);
    }

    private void Enter(Run run, string stage, IProgress<CouncilProgressUpdate>? progress, string? consoleLine = null)
    {
        run.Stage = stage;
        progress?.Report(Update(run, stage, $"Stage {stage}",
            consoleLine ?? $"Entering stage '{stage}' ({run.Seats.Count(s => s.Available)} active seats)"));
    }

    private CouncilProgressUpdate Update(Run run, string stage, string summary, string? consoleLine) =>
        new(stage, run.Door(summary), BuildSeatStatuses(run), GetSkippableProviders(run.Consent.ConsentId), consoleLine == null ? null : run.Door(consoleLine)) { Seats = SeatProgress(run) };

    /// <summary>Every fact so far goes to the caller before the next stage spends anything.</summary>
    private void StageEnded(Run run, string stage, IProgress<CouncilProgressUpdate>? progress) =>
        progress?.Report(Update(run, stage, $"Stage {stage} ended", $"Stage '{stage}' ended") with
            { StageFacts = JsonSerializer.Deserialize<CouncilFact[]>(run.Door(JsonSerializer.Serialize(run.Facts))) });

    private static CouncilSeatProgress[] SeatProgress(Run run)
    {
        lock (run.Sync)
            return [.. run.Seats.Select(seat =>
            {
                var call = run.Pending?.LastOrDefault(c => c.Seat == seat);
                bool waiting = call is { Finished: false, StartedAt: > 0 };
                return new CouncilSeatProgress(seat.Spec.ProviderKind, seat.Spec.ModelId.Value,
                    call != null ? (call.MendNumber > 0 ? "mending, " : "") + call.LivePhase : seat.Available ? "ready" : "unavailable",
                    waiting ? Stopwatch.GetElapsedTime(call!.StartedAt).TotalSeconds : null, call != null && CanSkipLocked(call));
            })];
    }

    private static string[] BuildSeatStatuses(Run run)
    {
        lock (run.Sync)
        {
            var pending = run.Pending;
            return run.Seats.Select(s =>
            {
                string label = ProviderLabel(s.Spec.ProviderKind);
                if (!s.Available)
                    return $"{label} unavailable";
                var call = pending?.LastOrDefault(c => c.Seat == s);
                if (call is null)
                    return $"{label} ready";
                return $"{label} {call.LivePhase}";
            }).ToArray();
        }
    }

    // ── Prompts ──────────────────────────────────────────────────────────────────────────────────────────────────

    private sealed record StagePrompt(AssistantProposalKind Kind, string User, IReadOnlyList<UntrustedExcerpt> Excerpts,
        string Shared, IReadOnlySet<BlindCandidateId>? Targets, IReadOnlyList<Candidate> TargetCandidates);

    private static string Header(Run run, string stage, IEnumerable<Candidate> targets) =>
        $"Stage: {stage}\npacketBlake3 = {run.Consent.Packet.PacketBlake3}\nTargets: " +
        string.Join(", ", targets.Select(t => t.Display));


    private static StagePrompt OpenPrompt(Run run)
    {
        string packet = run.Consent.Packet.CanonicalText;
        string user = Header(run, CouncilStageTemplates.Open, []) +
            "\nPacket (canonical JSON): " + packet;
        return new(AssistantProposalKind.WingStrategy, user, [], packet, null, []);
    }

    private static StagePrompt CollaboratePrompt(Run run, IReadOnlyList<Candidate> round1, IReadOnlySet<BlindCandidateId> targets)
    {
        string ledger = LedgerText(round1);
        string packet = run.Consent.Packet.CanonicalText;
        string user = Header(run, CouncilStageTemplates.Collaborate, round1) +
            "\nLedger (blind JSON): " + ledger +
            "\nPacket (canonical JSON): " + packet;
        if (round1.Count > 0 && round1.All(c => !c.Feasible))
        {
            string gaps = string.Join(" | ", round1.Select(c => FeasibilityGap(run, c, forPrompt: true)).Distinct().Take(4));
            user += "\nGeneration 2 feasibility repair: all first-round designs failed. " + gaps +
                ". Adjust chord, area, camber or washout within the brief to clear these limits before reducing drag.";
        }
        return new(AssistantProposalKind.WingStrategy, user, Fences(round1), packet + "\n" + ledger, targets, round1);
    }

    private static StagePrompt DisconfirmPrompt(Run run, IReadOnlyList<Candidate> targets)
    {
        string ledger = LedgerText(targets);
        string packet = run.Consent.Packet.CanonicalText;
        string user = Header(run, CouncilStageTemplates.Disconfirm, targets) +
            "\nLedger (blind JSON): " + ledger +
            "\nPacket (canonical JSON): " + packet;
        return new(AssistantProposalKind.WingCouncilReview, user, Fences(targets), packet + "\n" + ledger,
            targets.Select(t => t.Blind).ToHashSet(), targets);
    }

    private static StagePrompt ConvergePrompt(Run run, IReadOnlyList<Candidate> pool, IReadOnlyList<Finding> findings)
    {
        string ledger = LedgerText(pool);
        string evidence = Jcs.Write(findings.Select(f => (object?)Map(("id", f.Id), ("candidate", f.Target.Display),
            ("dimension", f.Raw.Dimension), ("claimed", f.Raw.Severity.ToString()),
            ("effective", f.Evidence.EffectiveSeverity.ToString()), ("status", f.Evidence.Status),
            ("receipt", f.Evidence.ReceiptId), ("receiptSupportsVeto", f.Evidence.ReceiptSupportsVeto),
            ("repair", f.Raw.Repair == null ? null : RepairText(f.Raw.Repair)), ("repairChild", f.Child?.Display),
            ("clearedOnChild", f.ClearedOnChild))).ToList());
        string packet = run.Consent.Packet.CanonicalText;
        string user = Header(run, CouncilStageTemplates.Converge, pool) +
            "\nLedger (blind JSON): " + ledger +
            "\nFindings and Veto Evidence (JSON): " + evidence + "\nPacket (canonical JSON): " + packet;
        var fences = Fences(pool).Concat(findings.Select(f =>
            new UntrustedExcerpt("peer", f.Id + "-rationale", Scrub(run, f.Raw.Rationale)))).ToArray();
        return new(AssistantProposalKind.WingCouncilReview, user, fences, packet + "\n" + ledger + "\n" + evidence,
            pool.Select(p => p.Blind).ToHashSet(), pool);
    }

    /// <summary>The blind ledger projection: ids, catalog ids, enums and measured rows only. Prose goes in fences.</summary>
    private static string LedgerText(IReadOnlyList<Candidate> candidates) => Jcs.Write(candidates.Select(c =>
        (object?)Map(("id", c.Display), ("generation", c.Generation), ("parent", c.Parent?.Display),
            ("profiles", c.Record.Stations.Select(s => (object?)s.ProfileId).ToList()),
            ("planformOutline", c.Record.PlanformOutline.ToString()), ("archFamily", c.Record.ArchFamily.ToString()),
            ("archAngleDeg", Num(c.Record.ArchAngleDeg)), ("sweepDeg", Num(c.Record.SweepQuarterChordDeg)),
            ("washoutDeg", Num(c.Record.WashoutDeg)), ("feasible", c.Feasible),
            ("refusalCode", c.Measured?.RefusalCode),
            // Compact rows keep the ledger small. No row is ever dropped to save bytes.
            ("receipts", c.Receipts.Select(r => (object?)new List<object?>
            {
                r.ReceiptId, r.Dimension, CouncilContextPacketBuilder.Sig(r.Value), r.Unit, CouncilContextPacketBuilder.Sig(r.Threshold),
                r.Comparator, r.Crossed
            }.Concat(r.Station == null && r.Reason == null ? [] : r.Reason == null ? [r.Station] : new object?[] { r.Station, r.Reason })
                .ToList()).ToList()))).ToList());

    private static IReadOnlyList<UntrustedExcerpt> Fences(IEnumerable<Candidate> candidates) =>
        candidates.SelectMany(c => c.PeerText.Select(p => new UntrustedExcerpt("peer", $"{c.Ascii}-{p.Field}", p.Text))).ToArray();

    private static IReadOnlyList<(string Field, string Text)> PeerTexts(Run run, WingStrategyProposal p)
    {
        var list = new List<(string, string)> { ("title", Scrub(run, p.ArchetypeTitle + "\n" + p.Summary)) };
        if (!string.IsNullOrWhiteSpace(p.Thesis)) list.Add(("thesis", Scrub(run, p.Thesis)));
        if (p.Assumptions is { Count: > 0 } a) list.Add(("assumptions", Scrub(run, string.Join("\n", a))));
        if (!string.IsNullOrWhiteSpace(p.FailureEdge)) list.Add(("failure-edge", Scrub(run, p.FailureEdge)));
        if (p.InheritsFrom is { Count: > 0 } traits)
            list.Add(("traits", Scrub(run, string.Join("\n", traits.Select(t =>
                $"{CouncilComputeBarrier.Display(t.CandidateId)}: {t.Trait} ({t.LedgerMetricCited})")))));
        return list;
    }

    private static string FeasibilityGap(Run run, Candidate c, bool forPrompt = false)
    {
        var crossed = c.Receipts.FirstOrDefault(r => r.Crossed == true && r.Value != null && r.Threshold != null);
        if (crossed != null)
            return CrossedText(crossed);
        // Keep free text out of the blind prompt, even when the solver has no measured row.
        if (forPrompt)
        {
            var low = run.Brief.OperatingTargets[0];
            var high = run.Brief.OperatingTargets[^1];
            return FormattableString.Invariant($"Check required CL {low.RequiredCl:0.###} at {low.SpeedKn:0.#} kn and root Re {high.EstimatedReRoot:0} at {high.SpeedKn:0.#} kn against the section range {WingBriefCompiler.AdmittedReMin:0} to {WingBriefCompiler.AdmittedReMax:0}");
        }
        string reason = Scrub(run, c.Measured?.RefusalReason);
        return string.IsNullOrWhiteSpace(reason) || !Lab01CopyLint.CheckText(reason).Passed
            ? "Steady trim or section evidence is missing at a required speed."
            : reason;
    }

    /// <summary>The point of a per-speed row as text: 9p5kn reads 9.5 kn.</summary>
    private static string SpeedText(string point) => point[..^2].Replace('p', '.') + " kn";

    private static string CrossedText(CouncilComputeReceipt r)
    {
        // Only a per-speed row has a station.
        string point = r.Station == null ? r.Point : $"{SpeedText(r.Point)}, {r.Station}";
        return r.Threshold is { } limit
            ? FormattableString.Invariant($"{r.Metric.Replace('-', ' ')} at {point}: {r.Value:0.####} {r.Unit} {r.Comparator} {limit:0.####} {r.Unit}")
            : FormattableString.Invariant($"{r.Metric.Replace('-', ' ')} at {point}: {r.Value:0.####} {r.Unit} is outside the admitted range");
    }

    /// <summary>Strip provider and model identity from forwarded peer prose before it is fenced.</summary>
    private static string Scrub(Run run, string? text)
    {
        string s = text ?? "";
        foreach (var seat in run.Seats)
            s = s.Replace(seat.Spec.ModelId.Value, Redacted, StringComparison.OrdinalIgnoreCase);
        return IdentityRegex.Replace(s, Redacted);
    }

    /// <summary>
    /// Replace each Stage 1 text that makes a forbidden claim before anything stores or forwards it (P4). The catalog ids are
    /// not a claim, so the design still compiles. The whole text goes: the rest of it may rest on the claim.
    /// </summary>
    private static WingStrategyProposal RedactClaims(Run run, Seat seat, WingStrategyProposal p)
    {
        static string? Clean(string? text) => LintPeer([text]) == null ? text : RedactedClaim;
        var fields = new List<object?>();
        if (LintPeer([p.Thesis]) != null) fields.Add("thesis");
        if (LintPeer(p.Assumptions ?? []) != null) fields.Add("assumptions");
        if (LintPeer([p.FailureEdge]) != null) fields.Add("failureEdge");
        if (fields.Count == 0) return p;
        Fact(run, "claim-redacted", run.Stage, Map(("seat", seat.Id), ("code", "lab01-forbidden-claim"), ("fields", fields)));
        return p with { Thesis = Clean(p.Thesis), FailureEdge = Clean(p.FailureEdge), Assumptions = p.Assumptions?.Select(a => Clean(a)!).ToArray() };
    }

    private static string? LintPeer(IEnumerable<string?> texts)
    {
        foreach (string? text in texts)
            if (text != null && !Lab01CopyLint.CheckText(text).Passed) return "lab01-forbidden-claim";
        return null;
    }

    private static string RepairText(CouncilRepairAction r) => r.Op switch
    {
        CouncilRepairKind.ChannelDelta => string.Create(CultureInfo.InvariantCulture, $"ChannelDelta {r.Channel} eta {r.Eta} {r.Value}"),
        CouncilRepairKind.AssignProfile => string.Create(CultureInfo.InvariantCulture, $"AssignProfile eta {r.Eta} {r.ProfileId}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{r.Op} {r.Value}")
    };

    // ── Dispatch: preflight, coverage, one transient retry, buffered facts ─────────────────────────────────────────

    private static decimal HighestCost(SeatCall call, int allowance) => CouncilModelTable.HighestRequest(call.Seat.Spec.ModelId.Value,
        Encoding.UTF8.GetByteCount(call.Prepared.Payload.CanonicalWirePreview), allowance) ?? 0;

    /// <summary>Ends what is set aside for a call: with its settlement, in full when it was out and has none, or as free when it never left.</summary>
    private static void Settle(Run run, SeatCall call, bool sent, CouncilSettlement? settlement)
    {
        if (sent) run.Purse.Settle(call.Reserved, settlement);
        else run.Purse.Release(call.Reserved);
        call.Reserved = 0;
    }

    private static void NoteStop(Run run, string stage)
    {
        run.Stopped = true;
        Fact(run, "money-stop", stage, StopFact(run, "stage", null, run.Purse.Standing.Measured));
    }

    private static Dictionary<string, object?> StopFact(Run run, string what, string? seat, decimal measured) => AtMost(run, Map(("withheld", what), ("seat", seat),
        ("limitDollars", Num((double?)run.Consent.StopAtDollars)), ("measuredDollars", Num((double)measured))));

    /// <summary>Marks a fact whose measured sum holds a bound; a sum that is all measured carries no mark.</summary>
    private static Dictionary<string, object?> AtMost(Run run, Dictionary<string, object?> fact)
    {
        if (run.Purse.MeasuredIsAtMost) fact["measuredIsAtMost"] = true;
        return fact;
    }

    /// <summary>The exact request of one seat; null when the seat can take none, which the run then records.</summary>
    private async Task<SeatCall?> PrepareCallAsync(Run run, string stage, Seat seat, StagePrompt prompt, string more, CancellationToken ct)
    {
        var input = new AssistantValidationInput(AssistantArea.Setup, prompt.Kind, SharedContextText: prompt.Shared,
            UserPrompt: prompt.User, FallbackText: FallbackText, PacketBlake3: run.Consent.Packet.PacketBlake3,
            CouncilStage: stage, CouncilTargets: prompt.Targets);
        string? challenge = run.Consent.UsesSourceReplies ? Guid.NewGuid().ToString("N") : null;
        string instructions = challenge == null ? CouncilStageTemplates.SystemPrompt(stage) :
            SourceInstructions(stage, run.Consent.Packet.PacketBlake3, challenge) + more;
        var request = new AssistantPreviewRequest(AssistantArea.Setup, prompt.Kind, instructions,
            prompt.User, prompt.Excerpts, KnowledgeQuery, ValidationContext: input, CouncilSeat: seat.Spec)
            { SourceChallenge = challenge };
        var preview = await assistant.PreparePreviewAsync(request, run.Redaction, ct).ConfigureAwait(false);
        if (!preview.Allowed || preview.Prepared is not { } prepared)
        {
            // A mend that cannot be sent leaves its draft as it is. The next stage finds out whether the seat can still answer.
            if (more.Length == 0) MarkUnavailable(run, seat, preview.BlockCode ?? "ASSISTANT-BLOCKED");
            return null;
        }
        if (CheckPromptSize(prepared.Payload) is { } oversize)
            throw new CouncilStop(oversize, $"The {stage} prompt would have been cut short; nothing was sent.");
        return new SeatCall(seat, stage, prepared, input, prompt.TargetCandidates);
    }

    private async Task<IReadOnlyList<SeatCall>> StageAsync(Run run, string stage, IReadOnlyList<(Seat Seat, StagePrompt Prompt)> plan,
        IProgress<CouncilProgressUpdate>? progress, CancellationToken ct)
    {
        // Preflight every input before fan-out: a prompt that was cut short stops the run with zero sends in this stage.
        var calls = new List<SeatCall>();
        foreach (var (seat, prompt) in plan)
            if (await PrepareCallAsync(run, stage, seat, prompt, "", ct).ConfigureAwait(false) is { } ready)
                calls.Add(ready);
        if (run.Logical + calls.Count > run.Consent.MaxLogicalCalls)
            throw new CouncilStop("WING-COUNCIL-CONSENT-MISMATCH", "The stage would exceed the consented call bound.");
        // A round goes out whole or not at all: half of the models would not be the council that the person agreed to.
        decimal[] costs = [.. calls.Select(c => HighestCost(c, c.Seat.Spec.PerRequestMaxTokens))];
        if (!run.Purse.TryReserve(costs))
        {
            NoteStop(run, stage);
            return [];
        }
        for (int i = 0; i < calls.Count; i++) calls[i].Reserved = costs[i];

        // No arbitrary stage wall-clock kill unless explicitly requested via StageDeadlineSeconds (live SSE + manual Cancel / Skip seat govern).
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (options.StageDeadlineSeconds is { } explicitDeadline && explicitDeadline > 0)
            deadline.CancelAfter(TimeSpan.FromSeconds(explicitDeadline));
        lock (run.Sync)
        {
            foreach (var call in calls)
                call.SeatCts = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
            run.Pending = [.. calls];
        }

        progress?.Report(Update(run, stage, $"Dispatched {calls.Count} seat request(s) for {stage}",
            $"Dispatched {calls.Count} seat(s) for {stage}: {string.Join(", ", calls.Select(c => $"{ProviderLabel(c.Seat.Spec.ProviderKind)} ({c.Seat.Spec.ModelId.Value})"))}"));
        try
        {
            await Task.WhenAll(calls.Select(c => SeatAsync(run, c, progress, c.SeatCts!.Token, ct))).ConfigureAwait(false);
        }
        finally
        {
            List<CancellationTokenSource> detached = [];
            lock (run.Sync)
            {
                foreach (var call in calls)
                {
                    if (call.SeatCts is { } cts)
                    {
                        detached.Add(cts);
                        call.SeatCts = null;
                    }
                }
            }
            foreach (var cts in detached)
                cts.Dispose();
        }
        FlushPending(run, cancelled: false);
        // A native review still adds the assessments of the drafts before its stage ends.
        if (!run.Consent.UsesSourceReplies) StageEnded(run, stage, progress);
        return calls;
    }

    /// <summary>Council stage prompts impose no artificial byte cap; only an explicitly pre-truncated payload refuses.</summary>
    internal static string? CheckPromptSize(RedactedPromptPayload payload) =>
        payload.Summary.PromptTruncated ? "WING-COUNCIL-PROMPT-OVERSIZE" : null;

    private async Task CallAsync(Run run, SeatCall call, IProgress<CouncilProgressUpdate>? progress, CancellationToken stageCt, CancellationToken userCt)
    {
        var seat = call.Seat;
        string seatLabel = ProviderLabel(seat.Spec.ProviderKind);
        Interlocked.Increment(ref run.Logical);
        var sw = Stopwatch.StartNew();
        call.StartedAt = Stopwatch.GetTimestamp();
        int allowance = seat.Spec.PerRequestMaxTokens;
        string result = "cancelled";
        long lastProgressTick = 0;
        void EmitSeatProgress(string phaseText, string? consoleLine = null, bool force = false)
        {
            call.LivePhase = phaseText;
            if (progress is null) return;
            long now = Environment.TickCount64;
            if (!force && now - lastProgressTick < 350) return;
            lastProgressTick = now;
            progress.Report(Update(run, call.Stage, $"{seatLabel} {phaseText}", consoleLine));
        }
        try
        {
            for (int ordinal = 0; ordinal < 2; ordinal++)
            {
                lock (run.Sync)
                {
                    if (!seat.Available) { result = "unavailable"; call.Finished = true; return; }
                }
                CheckCoverage(run, call);
                if (Interlocked.Increment(ref run.Physical) > run.Consent.MaxPhysicalRequests)
                {
                    Interlocked.Decrement(ref run.Physical);
                    throw new CouncilStop("WING-COUNCIL-CONSENT-MISMATCH", "The request bound in the consent is spent.");
                }
                // A retry reuses the exact consented body under a new request id (architecture §5 item 3).
                var prepared = ordinal == 0 ? call.Prepared : call.Prepared with { RequestId = Guid.NewGuid().ToString("D"), MoreRoom = allowance };
                prepared = prepared with { ReservedDollars = call.Reserved, CouncilRun = run.AllowanceId };
                call.InFlightOrdinal = ordinal;
                EmitSeatProgress("connecting", $"{seatLabel} ({seat.Spec.ModelId.Value}) · connecting…", force: true);
                var exec = await assistant.ExecuteConsentedAsync(
                    prepared,
                    prepared.Payload.PayloadSha256,
                    call.Input,
                    stageCt,
                    onStreamProgress: sp =>
                    {
                        string p = sp.Phase switch
                        {
                            LlmStreamPhase.Connecting => "connecting",
                            LlmStreamPhase.Connected => "connected",
                            LlmStreamPhase.Thinking => sp.ReasoningChars > 0 ? $"thinking ({sp.ReasoningChars} chars)" : "thinking",
                            LlmStreamPhase.ReceivingJson => $"writing ({sp.OutputChars} chars)",
                            _ => "finishing"
                        };
                        EmitSeatProgress(p, sp.Phase is LlmStreamPhase.Thinking or LlmStreamPhase.ReceivingJson
                            ? $"{seatLabel} · {p}"
                            : null);
                    }).ConfigureAwait(false);
                call.InFlightOrdinal = -1;
                var t = exec.Transport;
                bool sent = t?.PayloadSha256 != null;
                if (!sent) Interlocked.Decrement(ref run.Physical);
                else
                {
                    CouncilTelemetry.Requests.Add(1, CouncilTelemetry.Tag("stage", call.Stage),
                        CouncilTelemetry.Tag("provider", seat.Provider), CouncilTelemetry.Tag("retry", ordinal));
                    if (t!.UsageInputTokens is { } tin)
                        CouncilTelemetry.Tokens.Add(tin, CouncilTelemetry.Tag("provider", seat.Provider), CouncilTelemetry.Tag("direction", "in"));
                    if (t.UsageOutputTokens is { } tout)
                        CouncilTelemetry.Tokens.Add(tout, CouncilTelemetry.Tag("provider", seat.Provider), CouncilTelemetry.Tag("direction", "out"));
                }
                call.Attempts.Add(Map(("stage", call.Stage), ("seat", seat.Id), ("ordinal", ordinal),
                    ("consentId", run.Consent.ConsentId), ("modelId", seat.Spec.ModelId.Value), ("sent", sent),
                    ("payloadSha256", sent ? exec.AuditEntry.PayloadSha256 : null), ("promptUtf8Bytes", prepared.Payload.PromptUtf8Bytes),
                    ("usageInputTokens", (object?)t?.UsageInputTokens ?? "Not recorded"),
                    ("usageOutputTokens", (object?)t?.UsageOutputTokens ?? "Not recorded"),
                    ("usageThoughtsTokens", (object?)t?.UsageThoughtsTokens ?? "Not recorded"),
                    ("maxOutputTokens", allowance == CouncilModelTable.NotSent ? "Not sent" : allowance),
                    ("stopReason", t?.StopReason ?? "Not recorded"),
                    ("result", exec.Succeeded ? "ok" : "refused"), ("code", exec.ErrorCode)));
                // Only a native review: a recipe report is byte-identical on replay.
                if (run.Consent.UsesSourceReplies)
                {
                    static object Seconds(long? ms) => ms is { } value ? Math.Round(value / 1000.0, 2) : "Not recorded";
                    call.Attempts[^1]["waitedSeconds"] = Math.Round(sw.Elapsed.TotalSeconds, 1);
                    call.Attempts[^1]["firstEventSeconds"] = Seconds(t?.FirstEventMs);
                    call.Attempts[^1]["firstTextSeconds"] = Seconds(t?.FirstTextMs);
                }
                if (call.MendNumber > 0) call.Attempts[^1]["mend"] = call.MendNumber;
                string model = seat.Spec.ModelId.Value;
                if (sent) call.Attempts[^1]["costDollars"] = exec.Settlement is { } settled ? Num((double)settled.Dollars)
                    : CouncilModelTable.Find(model) == null ? CouncilModelTable.NoPrice : CouncilModelTable.NoUsage;
                if (exec.Settlement is { IsAtMost: true }) call.Attempts[^1]["costIsAtMost"] = true;
                if (exec.CostNotWritten)
                {
                    call.Attempts[^1]["costNotWritten"] = true;
                    EmitSeatProgress("cost not recorded", $"{seatLabel} · {CostNotWritten}", force: true);
                }
                if (t is { OrderLeftAt: { } place }) call.Attempts[^1]["orderLeftAt"] = place;
                if (t is { TextAfterTheEnd: > 0 }) call.Attempts[^1]["textAfterTheEnd"] = t.TextAfterTheEnd;
                Settle(run, call, sent, exec.Settlement);
                if (exec.Succeeded && exec.Validation is { } validation)
                {
                    // A whole answer is paid for and counts, also when its model was dropped meanwhile. A dropped model gets no further request.
                    lock (run.Sync)
                    {
                        call.Validation = validation;
                        call.SourceReply = exec.SourceReply;
                        seat.Answered = true;
                        call.Finished = true;
                    }
                    result = "ok";
                    EmitSeatProgress("done", $"{seatLabel} ({seat.Spec.ModelId.Value}) · reply accepted ({sw.Elapsed.TotalSeconds:0.0} s)", force: true);
                    return;
                }
                // A repeat is a new request with its own amount, judged at the moment when it would go out.
                bool MayRepeat(int room)
                {
                    decimal again = HighestCost(call, room);
                    if (run.Purse.TryReserve([again])) { call.Reserved = again; return true; }
                    call.Withheld = ("repeat", run.Purse.Standing.Measured);
                    return false;
                }
                if (exec.ErrorCode == "ASSISTANT-RESPONSE-TRUNCATED" && ordinal == 0 && CouncilModelTable.MoreRoom(model, allowance) is { } more && MayRepeat(more))
                {
                    allowance = more;
                    call.Attempts[^1]["billing"] = SentAgain;
                    EmitSeatProgress("asking again", string.Create(CultureInfo.InvariantCulture,
                        $"{seatLabel} · the reply was cut off; asking once more with room for {more:N0} tokens"), force: true);
                    continue;
                }
                bool transient = t is { ErrorKind: AssistantTransportErrorKind.Timeout or AssistantTransportErrorKind.RateLimitedOrQuota or AssistantTransportErrorKind.NetworkUnavailable } ||
                    t is { ErrorKind: AssistantTransportErrorKind.ProviderError, HttpStatusCode: 408 or >= 500 } || t is { Temporary: true };
                if (transient && ordinal == 0)
                {
                    int wait = Math.Clamp(t!.RetryAfterSeconds ?? 1, 1, 60);
                    EmitSeatProgress($"retrying in {wait}s", $"{seatLabel} · temporary provider delay, retrying in {wait} s…", force: true);
                    await (options.RetryDelay ?? Task.Delay)(TimeSpan.FromSeconds(wait), stageCt).ConfigureAwait(false);
                    if (MayRepeat(allowance))
                    {
                        call.Attempts[^1]["billing"] = SentAgain;
                        continue;
                    }
                }
                if (transient || !sent || t is { ErrorKind: AssistantTransportErrorKind.AuthenticationFailed or AssistantTransportErrorKind.QuotaExhausted })
                {
                    string rawErrCode = exec.ErrorCode ?? "ASSISTANT-REFUSED";
                    lock (run.Sync)
                    {
                        LoseLocked(run, call, rawErrCode);
                        call.Finished = true;
                    }
                    result = "unavailable";
                    EmitSeatProgress("unavailable", $"{seatLabel} · unavailable ({PlainReasonForCode(rawErrCode)})", force: true);
                    return;
                }
                // A refused envelope leaves the seat seated (MRC-09); only its contribution is set aside.
                lock (run.Sync)
                {
                    call.RefusalCode = exec.ErrorCode ?? exec.Validation?.Reason ?? "ASSISTANT-REFUSED";
                    if (t is { ErrorKind: AssistantTransportErrorKind.RequestTooLarge })
                        call.SizeRefusal = Map(("seat", seat.Id), ("provider", seat.Provider), ("modelId", seat.Spec.ModelId.Value),
                            ("httpStatus", t.HttpStatusCode), ("providerCode", t.ProviderErrorCode ?? "Not recorded"),
                            ("promptUtf8Bytes", prepared.Payload.PromptUtf8Bytes));
                    call.Finished = true;
                }
                result = "refused";
                EmitSeatProgress("set aside", call.SizeRefusal != null
                    ? $"{seatLabel} refused the request as too large for {seat.Spec.ModelId.Value} (HTTP {t!.HttpStatusCode})"
                    : $"{seatLabel} · reply set aside ({PlainReasonForCode(call.RefusalCode)})", force: true);
                return;
            }
        }
        catch (OperationCanceledException) when (!userCt.IsCancellationRequested)
        {
            string code = call.SkippedByOperator ? "WING-COUNCIL-SEAT-SKIPPED" : "WING-COUNCIL-STAGE-DEADLINE";
            if (call.InFlightOrdinal >= 0) call.Attempts.Add(Aborted(run, call));
            Settle(run, call, sent: call.InFlightOrdinal >= 0, null);
            call.InFlightOrdinal = -1;
            lock (run.Sync)
            {
                if (call.SkippedByOperator && SkipEndsTheCallOnly(run, call)) call.RefusalCode = code;
                else LoseLocked(run, call, code);
                call.Finished = true;
            }
            result = "unavailable";
            EmitSeatProgress(call.SkippedByOperator ? "skipped" : "unavailable",
                call.SkippedByOperator
                    ? $"{seatLabel} · skipped by user; continuing with remaining council seats"
                    : $"{seatLabel} · stage deadline reached",
                force: true);
        }
        // The store of Workbench failed, around a request that may be paid for. That costs this model its seat and nobody else anything.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (call.InFlightOrdinal >= 0)
            {
                var lost = Aborted(run, call);
                lost["result"] = "lost";
                lost["code"] = StoreFailed;
                call.Attempts.Add(lost);
            }
            Settle(run, call, sent: call.InFlightOrdinal >= 0, null);
            call.InFlightOrdinal = -1;
            lock (run.Sync)
            {
                LoseLocked(run, call, StoreFailed);
                call.Finished = true;
            }
            result = "unavailable";
            EmitSeatProgress("unavailable", $"{seatLabel} · unavailable ({PlainReasonForCode(StoreFailed)})", force: true);
        }
        finally
        {
            // The person stopped the whole council, or a rule did: a request that was out may have cost all that was set aside.
            if (call.Reserved > 0) Settle(run, call, sent: call.InFlightOrdinal >= 0, null);
            lock (run.Sync)
            {
                if (result != "cancelled")
                    call.Finished = true;
            }
            CouncilTelemetry.Calls.Add(1, CouncilTelemetry.Tag("stage", call.Stage), CouncilTelemetry.Tag("provider", seat.Provider),
                CouncilTelemetry.Tag("result", result));
            CouncilTelemetry.CallDurationMs.Record(sw.Elapsed.TotalMilliseconds, CouncilTelemetry.Tag("stage", call.Stage),
                CouncilTelemetry.Tag("provider", seat.Provider));
        }
    }

    private const string StoreFailed = "ASSISTANT-STORE-IO", CheckFailed = "WING-COUNCIL-CHECK-FAILED";
    internal const string CostNotWritten = "Workbench could not write the cost of this request to the disk, so all that was set aside for it counts.";
    private const string SentAgain = "This request was sent again after a fault. It may be billed twice.";

    /// <summary>A failed call loses its seat. A failed mend does not: it is optional, and its draft is already kept.</summary>
    private void LoseLocked(Run run, SeatCall call, string code)
    {
        if (call.MendNumber > 0) call.RefusalCode = code;
        else MarkUnavailableLocked(run, call.Seat, code, buffer: true);
    }

    private static Dictionary<string, object?> Aborted(Run run, SeatCall call) => Map(("stage", call.Stage), ("seat", call.Seat.Id),
        ("ordinal", call.InFlightOrdinal), ("consentId", run.Consent.ConsentId), ("modelId", call.Seat.Spec.ModelId.Value),
        ("result", "aborted"), ("costDollars", CouncilModelTable.NoUsage), ("billing", "An aborted request may still be billed."));

    /// <summary>Coverage (spec §A5): consented packet, template, seat, origin and model, and a whole prompt, else refuse the send.</summary>
    private static void CheckCoverage(Run run, SeatCall call)
    {
        var c = run.Consent;
        bool source = c.UsesSourceReplies;
        string version = TemplatesOf(c.Mode)[call.Stage];
        bool covered = c.Accepted && c.Seats.Contains(call.Seat.Spec) && call.Prepared.CouncilSeat == call.Seat.Spec &&
            c.TemplateVersions.TryGetValue(call.Stage, out var consented) && consented == version &&
            call.Prepared.Payload.SystemPrompt.Contains(version, StringComparison.Ordinal) &&
            call.Input.PacketBlake3 == c.Packet.PacketBlake3 &&
            (source ? CoversSource(call, c.Packet) :
                call.Prepared.Payload.UserPrompt.Contains(c.Packet.PacketBlake3, StringComparison.Ordinal)) &&
            call.Prepared.EndpointOrigin == call.Seat.Spec.EndpointOrigin &&
            call.Prepared.Frontier == call.Seat.Spec.ModelId && CheckPromptSize(call.Prepared.Payload) == null;
        if (!covered)
            throw new CouncilStop("WING-COUNCIL-CONSENT-MISMATCH", "A request is not covered by the accepted consent.");
    }

    private void MarkUnavailable(Run run, Seat seat, string code, bool buffer = false)
    {
        bool emitImmediate = false;
        lock (run.Sync)
        {
            emitImmediate = MarkUnavailableLocked(run, seat, code, buffer);
        }
        if (emitImmediate)
            Fact(run, "seat-unavailable", run.Stage, Map(("seat", seat.Id), ("code", code)));
    }

    private bool MarkUnavailableLocked(Run run, Seat seat, string code, bool buffer)
    {
        if (!seat.Available) return false;
        seat.Available = false;
        seat.LostCode = code;
        // Inside a parallel stage the transition is buffered and flushed in roster order with the stage's other facts.
        if (buffer)
        {
            run.Lost.Enqueue((seat, code));
            return false;
        }
        return true;
    }

    private void FlushPending(Run run, bool cancelled)
    {
        List<SeatCall>? calls;
        lock (run.Sync)
        {
            calls = run.Pending;
            run.Pending = null;
        }
        var lost = new List<(Seat Seat, string Code)>();
        while (run.Lost.TryDequeue(out var item)) lost.Add(item);
        if (calls == null)
        {
            foreach (var (seat, code) in lost.OrderBy(l => l.Seat.Index))
                Fact(run, "seat-unavailable", run.Stage, Map(("seat", seat.Id), ("code", code)));
            return;
        }
        foreach (var call in calls.Where(c => c.MendNumber == 0).OrderBy(c => c.Seat.Index))
        {
            foreach (var attempt in call.Attempts) Fact(run, "attempt", call.Stage, attempt);
            foreach (var mend in call.Mends)
            {
                foreach (var attempt in mend.Call.Attempts) Fact(run, "attempt", call.Stage, attempt);
                if (cancelled && mend.Call.InFlightOrdinal >= 0) Fact(run, "attempt", call.Stage, Aborted(run, mend.Call));
                Fact(run, "draft-mend", call.Stage, Map(("seat", call.Seat.Id), ("mend", mend.Number), ("status", mend.Check.Status),
                    ("line", mend.Check.Fault?.Line), ("column", mend.Check.Fault?.Column), ("token", mend.Check.Fault?.Token),
                    ("words", mend.Check.Fault?.Words), ("replacedFoilDsl", mend.Replaced), ("replacedBlake3", mend.Check.SourceBlake3),
                    ("received", mend.Call.SourceReply is { FoilDsl.Length: > 0 }), ("code", mend.Call.RefusalCode),
                    ("note", mend.Call.SourceReply?.Answer),
                    ("otherChanges", OtherChanges(call, mend).Select(c => (object?)c).ToList())));
            }
            foreach (var held in call.Mends.Select(m => m.Call).Prepend(call).Where(c => c.Withheld != null))
                Fact(run, "money-stop", call.Stage, StopFact(run, held.Withheld!.Value.What, call.Seat.Id, held.Withheld.Value.Spent));
            if (call.SourceReply is { } reply)
                Fact(run, "model-answer", call.Stage, Map(("seat", call.Seat.Id), ("answer", reply.Answer),
                    ("foilDsl", reply.FoilDsl), ("withheld", reply.SourceWithheld),
                    ("sourceBlake3", reply.FoilDsl.Length == 0 ? null : Identity.Blake3(Encoding.UTF8.GetBytes(reply.FoilDsl)))));
            if (cancelled && call.InFlightOrdinal >= 0)
                Fact(run, "attempt", call.Stage, Aborted(run, call));
            if (call.Validation != null)
                Fact(run, "envelope", call.Stage, Map(("seat", call.Seat.Id), ("verdict", "accepted"),
                    ("targets", call.Targets.Select(t => (object?)t.Key).ToList())));
            else if (call.RefusalCode != null)
            {
                if (call.SizeRefusal != null) Fact(run, "provider-size-refusal", call.Stage, call.SizeRefusal);
                Fact(run, "envelope-set-aside", call.Stage, Map(("seat", call.Seat.Id), ("code", call.RefusalCode)));
            }
            foreach (var (seat, code) in lost.Where(l => l.Seat == call.Seat))
                Fact(run, "seat-unavailable", call.Stage, Map(("seat", seat.Id), ("code", code)));
        }
        foreach (var (seat, code) in lost.Where(l => calls.All(c => c.Seat != l.Seat)).OrderBy(l => l.Seat.Index))
            Fact(run, "seat-unavailable", run.Stage, Map(("seat", seat.Id), ("code", code)));
    }

    // ── Compute barriers ─────────────────────────────────────────────────────────────────────────────────────────

    private void Register(Run run, IEnumerable<Candidate> candidates, string stage)
    {
        foreach (var c in candidates)
        {
            run.Ledger.Add(c);
            Fact(run, "candidate", stage, Map(("candidate", c.Key), ("parent", c.ParentKey),
                ("authors", c.Authors.Select(a => (object?)a).ToList()), ("sourceBlake3", c.Record.SourceBlake3),
                ("surfaceHash", c.Record.SurfaceHash), ("citedRuleIds", c.Record.CitedRuleIds.Select(r => (object?)r).ToList())));
        }
    }

    private void Measure(Run run, IReadOnlyList<Candidate> candidates, int evals, bool adoptMeasuredBytes, CancellationToken ct)
    {
        if (candidates.Count == 0) return;
        var records = candidates.Select(c => c.Record with { CandidateSlug = c.Slug }).ToArray();
        var strategy = new WingStrategyReport(WingReportModels.CurrentSchemaVersion, WingReportModels.StrategyArtifactKind,
            OfflineWingStrategist.ComputeStrategyHash(run.Brief.BriefBlake3, "T3", "council", run.Seed, records),
            run.Brief.BriefBlake3, run.Brief, "T3", "council", run.Seed, DesignPrincipleRulebook.RulebookVersion, false, null,
            records, 0.0);
        var report = measurer.Measure(new WingGoalSeekRequest(run.Brief, strategy, evals, GoalSeekWall, run.Seed), ct);
        foreach (var c in candidates)
        {
            var m = report.Candidates.Single(r => r.CandidateSlug == c.Slug);
            if (adoptMeasuredBytes)
            {
                // The ledger carries the exact bytes that were measured (DATA-E).
                WingReportModels.VerifyAndDecodeFoilDsl(m.FoilDslBase64Chunks, m.SourceBlake3, m.SurfaceHash);
                c.Record = c.Record with { CandidateSlug = c.Slug, SourceBlake3 = m.SourceBlake3, SurfaceHash = m.SurfaceHash,
                    FoilDslBase64Chunks = m.FoilDslBase64Chunks };
            }
            c.Measured = m;
            c.Receipts = CouncilComputeBarrier.Receipts(c.Blind, c.Generation, m, c.Record, run.Brief);
            Fact(run, "receipts", run.Stage, Map(("candidate", c.Key), ("evaluations", evals), ("feasible", m.Feasible),
                ("refusalCode", m.RefusalCode), ("refusalReason", Scrub(run, m.RefusalReason)), ("sourceBlake3", c.Record.SourceBlake3),
                ("rows", c.Receipts.Select(r => (object?)Map(("id", r.ReceiptId), ("dimension", r.Dimension), ("metric", r.Metric),
                    ("value", Num(r.Value)), ("unit", r.Unit), ("threshold", Num(r.Threshold)), ("comparator", r.Comparator),
                    ("crossed", r.Crossed), ("station", r.Station), ("reason", r.Reason))).ToList())));
        }
    }

    private List<Candidate> CarryForward(Run run, IReadOnlyList<Candidate> round1)
    {
        var ids = CouncilComputeBarrier.BlindIds(round1.Count, run.Seed, 2);
        var carried = round1.Select((c, i) => new Candidate
        {
            Blind = ids[i], Generation = 2, Authors = c.Authors, Parameters = c.Parameters, Original = c.Original,
            Record = c.Record, ParentKey = c.Key, PeerText = c.PeerText
        }).OrderBy(c => c.Blind).ToList();
        Register(run, carried, run.Stage);
        return carried;
    }

    private List<Candidate> Hybrids(Run run, IReadOnlyList<Candidate> round1, IReadOnlyList<SeatCall> calls, CancellationToken ct)
    {
        var accepted = new List<(Seat Seat, WingStrategyProposal Proposal, WingStrategyCandidateRecord Record)>();
        foreach (var call in calls.OrderBy(c => c.Seat.Index))
        {
            if (call.Validation?.WingStrategy is not { } p) continue;
            string? code = null;
            if (p.InheritsFrom is not { Count: > 0 } traits) code = "WING-COUNCIL-REVIEW-INVALID";
            else
            {
                foreach (var trait in traits)
                {
                    var source = round1.FirstOrDefault(c => c.Blind == trait.CandidateId);
                    // Every ledgerMetricCited names a receipt id or a measured metric of the cited candidate (MRC-10).
                    if (source == null || !source.Receipts.Any(r => r.ReceiptId == trait.LedgerMetricCited || r.Metric == trait.LedgerMetricCited))
                    {
                        code = "WING-COUNCIL-REVIEW-INVALID";
                        break;
                    }
                }
            }
            if (code == null && p.GoalSeekTargets is { Count: > 8 }) code = "WING-COUNCIL-REVIEW-INVALID";
            code ??= LintPeer(p.InheritsFrom!.Select(t => (string?)t.Trait));
            WingStrategyCandidateRecord? record = null;
            if (code == null)
            {
                try { record = CouncilComputeBarrier.Compile(offline, run.Brief, p, options.StationCount, ct); }
                catch (ContractError e) { code = e.Code; }
            }
            if (code != null || record == null)
            {
                Fact(run, "envelope-set-aside", run.Stage, Map(("seat", call.Seat.Id), ("code", code)));
                continue;
            }
            accepted.Add((call.Seat, p, record));
        }
        // Identical hybrids merge (same section triple, outline and arch). The first seat in roster order is the author; the
        // others endorse it, so an agreed wing still has somebody who may review it.
        var groups = accepted.GroupBy(a => Signature(a.Record)).ToList();
        var ids = CouncilComputeBarrier.BlindIds(groups.Count, run.Seed, 2);
        var hybrids = groups.Select((g, i) =>
        {
            var first = g.First();
            string[] endorsers = [.. g.Skip(1).Select(x => x.Seat.Id)];
            if (endorsers.Length > 0)
                Fact(run, "merge", run.Stage, Map(("signature", g.Key), ("authors", new List<object?> { first.Seat.Id }),
                    ("endorsers", endorsers.Select(e => (object?)e).ToList())));
            return new Candidate
            {
                Blind = ids[i], Generation = 2, Authors = [first.Seat.Id], Endorsers = endorsers, Parameters = first.Proposal,
                Original = first.Record, Record = first.Record, PeerText = PeerTexts(run, first.Proposal)
            };
        }).OrderBy(c => c.Blind).ToList();
        Register(run, hybrids, run.Stage);
        return hybrids;
    }

    private static string Signature(WingStrategyCandidateRecord c) =>
        $"{string.Join("/", c.Stations.Select(s => s.ProfileId))}|{c.PlanformOutline}|{c.ArchFamily}";

    private List<Finding> CollectFindings(Run run, IReadOnlyList<SeatCall> calls)
    {
        var findings = new List<Finding>();
        foreach (var call in calls.OrderBy(c => c.Seat.Index))
        {
            if (call.Validation?.WingCouncilReview is not { Findings: { } list }) continue;
            foreach (var t in call.Targets) t.Reviewed = true;
            foreach (var raw in list)
            {
                var target = call.Targets.First(t => t.Blind == raw.CandidateId); // the validator bound findings to these targets
                if (target.Authors.Contains(call.Seat.Id))
                    throw new CouncilStop("WING-COUNCIL-REVIEW-INVALID", "A reviewer reached its own candidate.");
                var evidence = CouncilComputeBarrier.Verify(raw, target.Receipts);
                var finding = new Finding("F" + (findings.Count + 1).ToString(CultureInfo.InvariantCulture), call.Seat, raw, evidence, target);
                findings.Add(finding);
                Fact(run, "finding", run.Stage, Map(("finding", finding.Id), ("reviewer", call.Seat.Id), ("candidate", target.Key),
                    ("dimension", raw.Dimension), ("claimed", raw.Severity.ToString()), ("effective", evidence.EffectiveSeverity.ToString()),
                    ("status", evidence.Status), ("receipt", evidence.ReceiptId), ("citation", raw.ComputeReceiptCitation),
                    ("receiptSupportsVeto", evidence.ReceiptSupportsVeto), ("repair", raw.Repair == null ? null : RepairText(raw.Repair)),
                    ("rationale", Scrub(run, raw.Rationale))));
                CouncilTelemetry.Findings.Add(1, CouncilTelemetry.Tag("dimension", raw.Dimension),
                    CouncilTelemetry.Tag("severity", evidence.EffectiveSeverity.ToString()),
                    CouncilTelemetry.Tag("cited", evidence.Status != CouncilComputeBarrier.StatusUncited));
            }
        }
        return findings;
    }

    // One child per parent. Vote by operation and target, then take the median of independent proposals.
    // Incompatible profile choices and distinct channels must still fail closed.
    public static CouncilRepairAction? MergeRepairs(IReadOnlyList<CouncilRepairAction> actions)
    {
        if (actions.Count == 0) return null;
        var op = actions[0].Op;
        if (actions.Any(a => a.Op != op)) return null;
        if (op == CouncilRepairKind.AssignProfile)
        {
            if (actions[0].Eta is not double eta || actions[0].ProfileId is not string profile) return null;
            double station = Math.Round(eta * 20, MidpointRounding.AwayFromZero);
            if (actions.Any(a => a.ProfileId != profile || a.Eta is not double e ||
                Math.Round(e * 20, MidpointRounding.AwayFromZero) != station)) return null;
            return new(op, Eta: station / 20, ProfileId: profile);
        }
        string? channel = op == CouncilRepairKind.ChannelDelta ? actions[0].Channel : null;
        if (op == CouncilRepairKind.ChannelDelta && (channel is null || actions.Any(a => a.Channel != channel))) return null;
        if (actions.Any(a => a.Value is not double v || !double.IsFinite(v))) return null;
        var values = actions.Select(a => a.Value!.Value).Order().ToArray();
        return new(op, (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2, channel);
    }

    // Keep parent and child rows and remeasure each child once.
    private List<Candidate> Repair(Run run, IReadOnlyList<Candidate> finalists, IReadOnlyList<Finding> findings, CancellationToken ct)
    {
        var children = new List<(Candidate Child, List<Finding> Vetoes)>();
        foreach (var parent in finalists.OrderBy(f => f.Blind))
        {
            var standing = findings.Where(f => f.Target == parent && f.Evidence.Standing).ToList();
            if (standing.Count == 0) continue;
            var actions = new List<CouncilRepairAction>();
            foreach (var finding in standing)
            {
                if (finding.Raw.Repair is { } proposal) actions.Add(proposal);
                else if (parent.Receipts.Any(r => r.ReceiptId == finding.Evidence.ReceiptId &&
                    r.Dimension == "tip-lift" && r.Value < 0 && r.Crossed == true))
                    actions.Add(new(CouncilRepairKind.SetWashout, Math.Max(-0.8, parent.Parameters.WashoutDeg + 1.2)));
            }
            if (MergeRepairs(actions) is not { } action)
            {
                Fact(run, actions.Count == 0 ? "repair-none" : "repair-conflict", run.Stage, Map(("candidate", parent.Key),
                    ("vetoes", standing.Select(f => (object?)f.Id).ToList())));
                continue;
            }
            WingStrategyCandidateRecord record;
            var parameters = action.Op switch
            {
                CouncilRepairKind.SetArchAngle => parent.Parameters with { ArchAngleDeg = action.Value ?? parent.Parameters.ArchAngleDeg },
                CouncilRepairKind.SetWashout => parent.Parameters with { WashoutDeg = action.Value ?? parent.Parameters.WashoutDeg },
                _ => parent.Parameters
            };
            try
            {
                record = CouncilComputeBarrier.ApplyRepair(offline, run.Brief, parent.Parameters, parent.Record, action,
                    options.StationCount, ct);
            }
            catch (ContractError e)
            {
                Fact(run, "repair-failed", run.Stage, Map(("candidate", parent.Key), ("code", e.Code)));
                continue;
            }
            var child = new Candidate
            {
                Blind = CouncilComputeBarrier.RepairOf(parent.Blind), Generation = 3, Authors = parent.Authors,
                Parameters = parameters, Original = record, Record = record, ParentKey = parent.Key, Parent = parent,
                PeerText = parent.PeerText
            };
            children.Add((child, standing));
            Fact(run, "repair", run.Stage, Map(("candidate", parent.Key), ("child", child.Key), ("op", RepairText(action)),
                ("vetoes", standing.Select(f => (object?)f.Id).ToList())));
        }
        var made = children.Select(c => c.Child).ToList();
        Register(run, made, run.Stage);
        Measure(run, made, 1, adoptMeasuredBytes: true, ct);
        foreach (var (child, vetoes) in children)
        {
            foreach (var veto in vetoes)
            {
                var cited = veto.Target.Receipts.First(r => r.ReceiptId == veto.Evidence.ReceiptId);
                var after = child.Receipts.FirstOrDefault(r => r.Metric == cited.Metric && r.Point == cited.Point);
                veto.Child = child;
                veto.ClearedOnChild = after?.Crossed == false && child.Feasible;
                Fact(run, "repair-check", run.Stage, Map(("finding", veto.Id), ("child", child.Key), ("receipt", after?.ReceiptId),
                    ("before", Num(cited.Value)), ("after", Num(after?.Value)),
                    ("verdict", veto.ClearedOnChild == true ? "UpheldRepaired" : "UpheldUnresolved")));
            }
        }
        return made;
    }

    // ── Stage 4 and the deterministic adjudication guard ──────────────────────────────────────────────────────────

    private async Task<(WingCouncilReviewProposal? Review, Seat? Coordinator, string? Code)> ConvergeAsync(Run run,
        IReadOnlyList<Candidate> pool, IReadOnlyList<Finding> findings, IProgress<CouncilProgressUpdate>? progress, CancellationToken ct)
    {
        var designated = run.Seats.First(s => s.Coordinator);
        var coordinator = designated.Available ? designated : run.Seats.FirstOrDefault(s => s.Available);
        if (coordinator == null) return (null, null, "WING-COUNCIL-BELOW-QUORUM");
        if (coordinator != designated)
            Fact(run, "coordinator-succession", run.Stage, Map(("from", designated.Id), ("to", coordinator.Id),
                ("reason", designated.LostCode)));
        string? code = null;
        while (coordinator != null)
        {
            var calls = await StageAsync(run, CouncilStageTemplates.Converge, [(coordinator, ConvergePrompt(run, pool, findings))], progress, ct)
                .ConfigureAwait(false);
            run.Stage4Spent = true;
            if (calls.FirstOrDefault()?.Validation?.WingCouncilReview is { } review) return (review, coordinator, null);
            code = calls.FirstOrDefault()?.RefusalCode ?? coordinator.LostCode ?? "WING-COUNCIL-NO-CONVERGENCE";
            // A stand-in takes the slot only if the coordinator was lost and a consented call remains (lean path headroom).
            var next = coordinator.Available ? null : run.Seats.FirstOrDefault(s => s.Available);
            if (next == null || run.Logical >= run.Consent.MaxLogicalCalls) break;
            Fact(run, "coordinator-succession", run.Stage, Map(("from", coordinator.Id), ("to", next.Id), ("reason", coordinator.LostCode)));
            coordinator = next;
        }
        return (null, coordinator, code);
    }

    /// <param name="missingCode">Why there is no coordinator review; null when there is one. Local rules decide either way.</param>
    private CouncilRunResult Adjudicate(Run run, IReadOnlyList<Candidate> pool, IReadOnlyList<Finding> findings,
        WingCouncilReviewProposal? review, Seat? coordinator, string? missingCode)
    {
        if (missingCode != null)
            Fact(run, "adjudication-missing", run.Stage, Map(("coordinator", coordinator?.Id), ("refusal", missingCode),
                ("reason", "The coordinator did not adjudicate. Local rules decided the pick.")));
        var rulings = review?.Adjudications ?? [];
        bool coi = false;
        foreach (var f in findings)
        {
            var ruling = rulings.FirstOrDefault(r => r.FindingId == f.Id);
            bool coordinatorIsAuthor = coordinator != null && f.Target.Authors.Contains(coordinator.Id);
            bool conflicted = coordinatorIsAuthor || coordinator != null && f.Target.Endorsers.Contains(coordinator.Id);
            string? refusal = ruling == null
                ? (f.Evidence.Standing ? missingCode ?? "WING-COUNCIL-UNSUPPORTED-RULING" : null)
                : CouncilReviewVerifier.RefusalFor(ruling, conflicted, f.Evidence.ReceiptSupportsVeto, f.ClearedOnChild == true);
            coi |= refusal == "WING-COUNCIL-COI-DISMISSAL";
            Fact(run, "adjudication", run.Stage, Map(("finding", f.Id), ("verdict", ruling?.Verdict.ToString()),
                ("accepted", ruling != null && refusal == null), ("refusal", refusal), ("coordinatorIsAuthor", coordinatorIsAuthor),
                ("vetoStands", f.Evidence.Standing), ("reason", ruling == null ? null : Scrub(run, ruling.Reason))));
            if (ruling != null)
                CouncilTelemetry.Adjudications.Add(1, CouncilTelemetry.Tag("ruling", ruling.Verdict.ToString()),
                    CouncilTelemetry.Tag("verified", refusal == null));
        }
        foreach (var stray in rulings.Where(r => findings.All(f => f.Id != r.FindingId)))
        {
            Fact(run, "adjudication", run.Stage, Map(("finding", stray.FindingId), ("verdict", stray.Verdict.ToString()),
                ("accepted", false), ("refusal", "WING-COUNCIL-UNSUPPORTED-RULING")));
            CouncilTelemetry.Adjudications.Add(1, CouncilTelemetry.Tag("ruling", stray.Verdict.ToString()), CouncilTelemetry.Tag("verified", false));
        }

        // Disposition follows evidence: guarded, independently reviewed, no standing veto; a child must clear every
        // supported veto of its parent at the same measurement coordinates. A crossed receipt rules a wing out whether or
        // not a reviewer cited it (FR-198). A flown speed with no cavitation value does the same.
        bool Eligible(Candidate c, out string reason, out string? citation)
        {
            reason = "eligible";
            citation = null;
            var reviewedBy = c.Parent ?? c;
            if (!c.Feasible) reason = "Steady trim or physical limit failed. " + FeasibilityGap(run, c);
            else if (!reviewedBy.Reviewed) reason = "insufficient independent review";
            else if (c.Parent == null && findings.Any(f => f.Target == c && f.Evidence.Standing)) reason = "standing HardVeto";
            else if (c.Parent != null && findings.Any(f => f.Target == c.Parent && f.Evidence.Standing && f.ClearedOnChild != true))
                reason = "a parent HardVeto is not cleared";
            else if (c.Receipts.FirstOrDefault(r => CouncilComputeBarrier.Blocks(r.Dimension, r.Comparator, r.Crossed)) is { } crossed)
            {
                reason = "crossed receipt: " + CrossedText(crossed);
                citation = crossed.ReceiptId;
            }
            else if (c.Receipts.FirstOrDefault(r => CouncilComputeBarrier.LacksCavitationValue(r.Metric, r.Value)) is { } missing)
            {
                reason = $"cavitation not computed at {SpeedText(missing.Point)}: {missing.Reason ?? "not recorded"}";
                citation = missing.ReceiptId;
            }
            return reason == "eligible";
        }
        var eligible = new List<Candidate>();
        foreach (var c in pool)
        {
            bool ok = Eligible(c, out string reason, out string? citation);
            if (ok) eligible.Add(c);
            else Fact(run, "disposition", run.Stage, Map(("candidate", c.Key), ("disposition", "ruled-out"), ("reason", reason),
                ("citation", citation)));
        }
        var order = CouncilComputeBarrier.ParetoOrder(eligible.Select(c => (c.Measured!, c.Slug)).ToArray())
            .Select(i => eligible[i]).ToList();
        var proposed = review?.ProposedOrder?.Select(CouncilComputeBarrier.Display).ToList() ?? [];
        Fact(run, "order", run.Stage, Map(("deterministic", order.Select(c => (object?)c.Display).ToList()),
            ("proposed", proposed.Select(p => (object?)p).ToList()),
            ("coordinatorOrderAgrees", review == null ? null : proposed.Take(order.Count).SequenceEqual(order.Select(c => c.Display))),
            ("overriddenBy", coi ? "WING-COUNCIL-COI-DISMISSAL" : null)));
        for (int i = 0; i < order.Count; i++)
            Fact(run, "disposition", run.Stage, Map(("candidate", order[i].Key),
                ("disposition", i == 0 ? "pick" : i == 1 ? "runner-up" : "eligible"), ("reason", "FR-150 guarded Pareto order")));
        if (order.Count > 0)
            return Seal(run, CouncilOutcome.Converged, order[0], null, null, order.ElementAtOrDefault(1));
        var baseline = MultiFidelityGoalSeeker.FeasibleBaseline(run.State.BaselineMeasured);
        bool baselineFeasible = baseline != null;
        return Seal(run, baselineFeasible ? CouncilOutcome.AllVetoedFallbackToT1 : CouncilOutcome.NoFeasibleCandidate, null, null,
            baselineFeasible ? "Every finalist is ruled out. The T1 offline baseline is shown for comparison, not as a pick."
                : "No feasible candidate. See the repair diagnostics.", baseline: baseline);
    }

    // ── Degradation (MRC-13): 3 → 2 → T2 → T1 with zero further requests ──────────────────────────────────────────

    /// <summary>The one rule: fewer than two seats that answer are no council. Between the stages a silent seat may still speak;
    /// at the end it has not. A native review applies the same rule to its stored answers (<see cref="WingCouncilReport.ReviewOf"/>).</summary>
    private static bool NoCouncil(Run run, bool atTheEnd = false) => run.Seats.Count(s => s.Available && (s.Answered || !atTheEnd)) < 2;

    private static Seat SeatOf(Run run, string id) => run.Seats.First(s => s.Id == id);

    private CouncilRunResult FallbackBelowQuorum(Run run, IReadOnlyList<(Seat Seat, WingStrategyCandidateRecord Record)> hypotheses)
    {
        var remaining = run.Seats.FirstOrDefault(s => s.Available);
        var own = remaining == null ? default : hypotheses.FirstOrDefault(h => h.Seat == remaining);
        if (own.Record == null)
            return SealFallback(run, CouncilOutcome.FellBackToT1, null,
                "Council below quorum and no valid single-model hypothesis remains: offline T1 strategy.", CancellationToken.None);
        return SealFallback(run, CouncilOutcome.FellBackToT2, own.Record,
            "Council below quorum: single-model T2 strategy from the remaining seat's Stage 1 hypothesis plus offline candidates.",
            CancellationToken.None);
    }

    private CouncilRunResult SealFallback(Run run, CouncilOutcome outcome, WingStrategyCandidateRecord? hypothesis, string reason,
        CancellationToken ct)
    {
        int stations = options.StationCount;
        WingStrategyReport report;
        if (hypothesis == null)
        {
            var t1 = offline.Strategize(run.Brief, 3, stations, run.Seed, ct);
            report = t1 with
            {
                StrategyBlake3 = OfflineWingStrategist.ComputeStrategyHash(run.Brief.BriefBlake3, "T1", "offline-fallback", run.Seed, t1.Candidates),
                StrategistMode = "offline-fallback", FallbackDisclosed = true, FallbackReason = reason
            };
        }
        else
        {
            // simplify: mirrors ByokWingStrategist's T2 composition (lines 159-168) without a send; factor a shared composer
            // when a third caller appears.
            var combined = new List<WingStrategyCandidateRecord>(3) { hypothesis with { StrategistTier = "T2" } };
            foreach (var c in offline.Strategize(run.Brief, 4, stations, run.Seed, ct).Candidates)
            {
                if (combined.Count >= 3) break;
                if (Signature(c) != Signature(hypothesis)) combined.Add(c);
            }
            report = new WingStrategyReport(WingReportModels.CurrentSchemaVersion, WingReportModels.StrategyArtifactKind,
                OfflineWingStrategist.ComputeStrategyHash(run.Brief.BriefBlake3, "T2", "council-degraded", run.Seed, combined),
                run.Brief.BriefBlake3, run.Brief, "T2", "council-degraded", run.Seed, DesignPrincipleRulebook.RulebookVersion,
                true, reason, combined, 0.0);
        }
        Fact(run, "fallback", run.Stage, Map(("tier", report.StrategistTier), ("mode", report.StrategistMode),
            ("strategyBlake3", report.StrategyBlake3), ("candidates", report.Candidates.Select(c => (object?)c.SourceBlake3).ToList()),
            ("requestsAfterFallback", 0)));
        return Seal(run, outcome, null, null, reason, fallback: report);
    }

    // ── Ledger and the sealed report ─────────────────────────────────────────────────────────────────────────────

    private static void Fact(Run run, string kind, string stage, Dictionary<string, object?> data)
    {
        using var doc = JsonDocument.Parse(Jcs.Write(data));
        run.Facts.Add(new CouncilFact("f" + (run.Facts.Count + 1).ToString("D4", CultureInfo.InvariantCulture), kind, stage,
            doc.RootElement.Clone()));
    }

    private static CouncilSeatSnapshot[] Snapshots(Run run) => run.Seats.Select(s => new CouncilSeatSnapshot(s.Id,
        s.Spec.ProviderKind.ToString(), s.Spec.EndpointOrigin, s.Spec.ModelId.Value, s.Spec.ReceiptId, s.Spec.EvaluatedAtUtc,
        s.Coordinator, s.Spec.DailyRequestCap, s.Spec.DailyUsedUtc)).ToArray();

    private CouncilRunResult Seal(Run run, CouncilOutcome outcome, Candidate? pick, string? stopCode, string? reason,
        Candidate? runnerUp = null, WingStrategyReport? fallback = null, WingGoalSeekCandidateResult? baseline = null)
    {
        int seated = run.Seats.Count(s => s.Available);
        int lost = run.Seats.Length - seated;
        bool degraded = seated < run.Seats.Length && outcome is CouncilOutcome.Converged or CouncilOutcome.SourcePartial or CouncilOutcome.SourceFailed or CouncilOutcome.AllVetoedFallbackToT1
            or CouncilOutcome.NoFeasibleCandidate;
        string badge = outcome switch
        {
            CouncilOutcome.Cancelled => "Council cancelled. An aborted request may still be billed.",
            CouncilOutcome.FellBackToT2 => "Single-model strategy (council below quorum)",
            CouncilOutcome.FellBackToT1 => "Offline strategy (council unavailable)",
            CouncilOutcome.SourceFailed when NoCouncil(run, atTheEnd: true) => "Not a council: fewer than two models answered", // COPY-2751
            _ when degraded => $"{seated}-model council ({lost} {(lost == 1 ? "seat" : "seats")} unavailable)",
            _ => $"{seated}-model council"
        };
        Fact(run, "terminal", run.Stage, AtMost(run, Map(("outcome", outcome.ToString()), ("stage", run.Stage), ("reason", reason),
            ("offlineBaselineSummary", baseline == null ? null : $"{baseline.CandidateSlug} · {baseline.ArchetypeTitle} · feasible locally"),
            ("stopCode", stopCode), ("pick", pick?.Key), ("runnerUp", runnerUp?.Key), ("degradedQuorum", degraded),
            ("badge", badge), ("leanSkippedStage2", run.Lean), ("logicalCalls", run.Logical), ("physicalRequests", run.Physical),
            ("measuredDollars", Num((double)run.Purse.Standing.Measured)), ("mayBeBilledDollars", Num((double)run.Purse.Standing.MayBeBilled)),
            ("verificationStatus", WingReportModels.Unverified3dRansStatus), ("tier2UnverifiedFor3dRans", true))));
        var versions = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["packet"] = CouncilContextPacketBuilder.PacketFormat,
            ["rulebook"] = DesignPrincipleRulebook.RulebookVersion,
            ["engine"] = "council-engine/1",
            ["mode"] = run.Consent.Mode.Wire()
        };
        foreach (var kv in run.Consent.TemplateVersions) versions["template." + kv.Key] = kv.Value;
        var rows = run.Ledger.Select(c => new CouncilCandidateLedgerRow(c.Display, c.Authors, c.Record.FoilDslBase64Chunks,
            c.Record.SourceBlake3, c.Record.SurfaceHash, c.ParentKey, c.Slug, c.Generation)).ToArray();
        var report = new WingCouncilReport(run.RunId, run.Consent.ConsentId, run.Consent.Packet.PacketBlake3,
            run.Consent.Packet.BriefBlake3, run.Seed, versions, Snapshots(run), rows, run.Facts.ToArray()).Through(run.Door);
        report.VerifyArtifacts();
        return new CouncilRunResult(report, outcome, degraded, run.Lean, pick?.Key, runnerUp?.Key, badge, fallback, stopCode,
            run.Logical, run.Physical) { OfflineBaseline = baseline };
    }
}
