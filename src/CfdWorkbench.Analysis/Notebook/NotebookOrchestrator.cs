using System.Diagnostics;
using System.Globalization;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.Notebook;

public sealed record NotebookDecompOutcome(
    bool Succeeded,
    string? ErrorCode,
    string? ErrorMessage,
    RequirementSpecVersion? RequirementVersion,
    FoilReqDocument? Document,
    FoilReqValidationResult? Validation,
    GrillTreeState? GrillState,
    AssistantExecutionResult? Execution);

public sealed record NotebookCandidateOutcome(
    bool Succeeded,
    string? ErrorCode,
    string? ErrorMessage,
    CandidateIterationRecord? Candidate,
    RequirementScorecardResult? Scorecard,
    string? SolverContext,
    AssistantExecutionResult? Execution);

public sealed record NotebookTranslationOutcome(
    bool Succeeded,
    bool Withheld,
    string? ErrorCode,
    string DisplayText,
    NotebookTurnRecord? Turn,
    AssistantExecutionResult? Execution);

/// <summary>
/// Wave 13B AI-Guided Design Notebook orchestrator (<c>docs/design/ai-guided-design-notebook.md §3.4</c>).
/// Composes with <see cref="AssistantService"/> and <see cref="INotebookSolverRunner"/>:
/// - Passes ONLY fixed trusted directives in <see cref="AssistantPreviewRequest.UserPrompt"/>; EVERY untrusted user brief,
///   commercial reference, custom grill answer, and bounded turn history (last 6 turns) enters strictly via
///   <see cref="UntrustedExcerpt"/> so <see cref="PromptRedactor"/> wraps it in <c>&lt;&lt;&lt;CFDW_QUOTED_DATA</c>.
/// - Enforces explicit byte-exact <c>SHA-256</c> consent, <c>NB-EMPTY-PROMPT</c>, <c>max_repair_attempts = 2</c>
///   (<c>NB-REPAIR-CAP-REACHED</c>), optional same-endpoint <c>OptionalFastModelId</c>, and <c>AI-03</c>/<c>LAB-01</c>
///   withhold (<c>COPY-934</c>) while preserving all local solver artifacts.
/// - ZERO new C# <c>event</c>s (uses <see cref="IProgress{T}"/> + existing <see cref="AssistantService.TelemetryEmitted"/>)
///   and ZERO banned <c>ArchitectureTests</c> Core calls.
/// </summary>
public sealed class NotebookOrchestrator
{
    public const int MaxRepairAttempts = 2;
    public const int MaxHistoryTurnsWindow = 6;
    public const string EmptyPromptCode = "NB-EMPTY-PROMPT";
    public const string RepairCapCode = "NB-REPAIR-CAP-REACHED";
    public const string WithheldBannerCopy934 =
        "Response withheld — cited a number that is not in the local solver output, or made a claim the app cannot support.";

    // simplify: Multi-turn UntrustedExcerpt window keeps pinned FoilReq + latest active candidate summary + last 6 turns within 32,768 UTF-8 B cap; upgrade trigger: when sessions routinely exceed 25 iterations.

    public const string NotebookSystemPrompt =
        "CFD-Workbench AI-Guided Design Notebook. Reply following the response contract below.";

    private const string TrustedDecompDirective =
        "Decompose the quoted user brief into strict requirement-decomp JSON carrying EBNF-valid FoilReq 1.0 DSL, conceptual-only reference policy, and field provenance. Never copy proprietary coordinates or use LAB-01 banned claims.";

    private const string TrustedDeltaDirective =
        "Synthesize a bounded candidate-intent-delta JSON using admitted GEN or My sections profile IDs matching the quoted FoilReq 1.0 specification and refinement request. Never emit raw coordinates, meshes, forces, or scores.";

    private const string TrustedRepairDirective =
        "Repair the quoted candidate-intent-delta JSON to resolve the named deterministic geometry or validation refusal while preserving FoilReq 1.0 bounds and admitted profile IDs. Never emit raw coordinates or forces.";

    private const string TrustedTranslationDirective =
        "Translate the quoted Tier-0 local solver_context into concise riding-feel engineering guidance as strict AnalysisExplanation JSON citing the candidate ID. Cite ONLY numerals present verbatim in solver_context and obey LAB-01.";

    private readonly AssistantService assistant;
    private readonly INotebookSolverRunner solverRunner;
    private readonly Func<DateTimeOffset> clock;

    public NotebookOrchestrator(
        AssistantService assistant,
        INotebookSolverRunner? solverRunner = null,
        Func<DateTimeOffset>? clock = null)
    {
        this.assistant = assistant ?? throw new ArgumentNullException(nameof(assistant));
        this.solverRunner = solverRunner ?? new NotebookCandidateRunner();
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public Task<AssistantPreviewResult> PrepareDecompPreviewAsync(
        string userBriefText,
        NotebookSessionRecord? existingSession = null,
        RedactionContext? redaction = null,
        bool useFastModel = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userBriefText))
            return Task.FromResult(EmptyPromptBlocked());

        return PrepareRequestAsync(BuildDecompRequest(userBriefText, existingSession), redaction, useFastModel, ct);
    }

    /// <summary>The exact request a decomposition turn sends (also what the Notebook payload preview shows).</summary>
    public static AssistantPreviewRequest BuildDecompRequest(string userBriefText, NotebookSessionRecord? existingSession)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userBriefText);
        var excerpts = new List<UntrustedExcerpt>
        {
            new("user-brief", "brief:1", userBriefText.Trim())
        };
        AppendBoundedHistoryExcerpts(excerpts, existingSession);
        return NotebookRequest(AssistantProposalKind.RequirementDecomp, TrustedDecompDirective, excerpts,
            DecompValidationInput(), "hydrofoil setup brief requirements");
    }

    public async Task<NotebookDecompOutcome> ExecuteDecompAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        AuthoringSession? authoringSession = null,
        string? rawUserPromptForTurn = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var valInput = DecompValidationInput();

        var exec = await assistant.ExecuteConsentedAsync(prepared, consentedPayloadSha256, valInput, ct).ConfigureAwait(false);
        sw.Stop();

        if (!exec.Succeeded || exec.Validation?.RequirementDecomp is not { } decomp)
        {
            authoringSession?.RecordNotebookEvent("notebook.decomp", exec.ErrorCode ?? "refused", sw.Elapsed.TotalMilliseconds,
                new NotebookTelemetry("notebook.decomp", ModelId: prepared.ResolvedModelId, PayloadBytes: prepared.Payload.PromptUtf8Bytes,
                    Valid: false, Code: exec.ErrorCode ?? "refused"));
            return new NotebookDecompOutcome(false, exec.ErrorCode, exec.ErrorMessage, null, null, null, null, exec);
        }

        var existing = authoringSession?.ReadNotebookSession();
        var doc = ReconcileDecompBrief(decomp.Document, rawUserPromptForTurn, existing);
        var docValidation = ReferenceEquals(doc, decomp.Document) ? decomp.Validation : FoilReqValidator.Validate(doc);
        if (docValidation.HasBlockingError)
        {
            doc = decomp.Document;
            docValidation = decomp.Validation;
        }

        int nextOrdinal = (existing?.Requirements.Count ?? 0) + 1;
        string ordinalLabel = $"v1.{nextOrdinal - 1}";
        string? parentReqId = existing?.Requirements.Count > 0 ? existing.Requirements[^1].ReqVersionId : null;

        var reqVer = NotebookRecords.CreateRequirementVersion(
            doc,
            ordinalLabel,
            parentReqId,
            createdUtc: clock());
        var grillState = GrillTreeEngine.EvaluateState(doc, docValidation, []);

        if (authoringSession is not null)
        {
            var turns = new List<NotebookTurnRecord>(existing?.Turns ?? []);
            if (!string.IsNullOrWhiteSpace(rawUserPromptForTurn))
            {
                turns.Add(new NotebookTurnRecord(
                    Guid.NewGuid().ToString("D"), clock(), "user-prompt", reqVer.ReqVersionId, null,
                    NotebookRecords.ChunkText(rawUserPromptForTurn.Trim())));
            }
            turns.Add(new NotebookTurnRecord(
                Guid.NewGuid().ToString("D"), clock(), "foilreq-decomp", reqVer.ReqVersionId, null,
                NotebookRecords.ChunkText(decomp.Summary), WallTimeMs: sw.Elapsed.TotalMilliseconds));

            var updated = NotebookRecords.FinalizeSession(existing is null
                ? new NotebookSessionRecord(
                    Guid.NewGuid().ToString("D"),
                    NotebookRecords.DeterministicSessionTitle(doc),
                    clock(),
                    [reqVer],
                    turns,
                    [],
                    [],
                    "")
                : existing with
                {
                    Requirements = [.. existing.Requirements, reqVer],
                    Turns = turns
                });

            authoringSession.RecordNotebookSession(updated);
            authoringSession.RecordNotebookEvent("notebook.decomp", "ok", sw.Elapsed.TotalMilliseconds,
                new NotebookTelemetry(
                    EventKind: "notebook.decomp",
                    ModelId: prepared.ResolvedModelId,
                    PayloadBytes: prepared.Payload.PromptUtf8Bytes,
                    Valid: true,
                    UnitFlagged: docValidation.Findings.Any(f => f.Code == FoilReqValidator.UnitSanityCode),
                    PhysicsTension: docValidation.Findings.Any(f => f.Code == FoilReqValidator.PhysicsTensionCode),
                    Code: "ok"));
        }

        return new NotebookDecompOutcome(true, null, null, reqVer, doc, docValidation, grillState, exec);
    }

    public Task<AssistantPreviewResult> PrepareCandidateDeltaPreviewAsync(
        FoilReqDocument req,
        string? refinementPrompt = null,
        NotebookSessionRecord? existingSession = null,
        RedactionContext? redaction = null,
        bool useFastModel = false,
        IReadOnlySet<string>? admittedMySectionIds = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);
        return PrepareRequestAsync(BuildCandidateDeltaRequest(req, refinementPrompt, existingSession, admittedMySectionIds),
            redaction, useFastModel, ct);
    }

    /// <summary>The exact request a candidate synthesis turn sends (also what the Notebook payload preview shows).</summary>
    public static AssistantPreviewRequest BuildCandidateDeltaRequest(
        FoilReqDocument req,
        string? refinementPrompt,
        NotebookSessionRecord? existingSession,
        IReadOnlySet<string>? admittedMySectionIds)
    {
        ArgumentNullException.ThrowIfNull(req);
        var excerpts = new List<UntrustedExcerpt>
        {
            new("foilreq", "foilreq:current", FoilReqSerializer.Format(req))
        };
        if (!string.IsNullOrWhiteSpace(refinementPrompt))
            excerpts.Add(new UntrustedExcerpt("user-brief", "refinement:1", refinementPrompt.Trim()));
        AppendBoundedHistoryExcerpts(excerpts, existingSession);
        return NotebookRequest(AssistantProposalKind.CandidateIntentDelta, TrustedDeltaDirective, excerpts,
            CandidateValidationInput(req, admittedMySectionIds, mySectionDatSnapshots: null),
            "hydrofoil planform section taper aspect ratio");
    }

    /// <summary>
    /// Prepares a strictly user-consented repair preview capped at <see cref="MaxRepairAttempts"/> (2).
    /// Attempting a 3rd repair fails closed with <see cref="RepairCapCode"/> and makes 0 HTTP calls.
    /// </summary>
    public Task<AssistantPreviewResult> PrepareRepairPreviewAsync(
        FoilReqDocument req,
        int currentRepairAttemptIndex,
        string refusalCode,
        string refusalDetail,
        NotebookSessionRecord? existingSession = null,
        RedactionContext? redaction = null,
        bool useFastModel = false,
        IReadOnlySet<string>? admittedMySectionIds = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);
        if (currentRepairAttemptIndex >= MaxRepairAttempts)
        {
            return Task.FromResult(new AssistantPreviewResult(
                Allowed: false,
                BlockKind: AssistantGateBlockKind.SettingsError,
                BlockCode: RepairCapCode,
                Message: $"Repair cap reached ({MaxRepairAttempts} attempts). Adjust FoilReq or geometry parameters manually.",
                Prepared: null,
                Eligibility: null,
                DailyUsedUtc: 0,
                DailyCap: 0));
        }

        var excerpts = new List<UntrustedExcerpt>
        {
            new("foilreq", "foilreq:current", FoilReqSerializer.Format(req)),
            new("grill-answer", "repair:context", $"Previous candidate refused with {refusalCode}: {refusalDetail}")
        };
        AppendBoundedHistoryExcerpts(excerpts, existingSession);

        return PrepareRequestAsync(
            NotebookRequest(AssistantProposalKind.CandidateIntentDelta, TrustedRepairDirective, excerpts,
                CandidateValidationInput(req, admittedMySectionIds, mySectionDatSnapshots: null),
                "hydrofoil tip chord geometry refusal repair"),
            redaction, useFastModel, ct);
    }

    public async Task<NotebookCandidateOutcome> ExecuteCandidateSynthesisAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        FoilReqDocument req,
        string reqVersionId,
        int repairAttemptIndex = 0,
        AuthoringSession? authoringSession = null,
        CandidateIterationRecord? baseline = null,
        IReadOnlySet<string>? admittedMySectionIds = null,
        IReadOnlyDictionary<string, string>? mySectionDatSnapshots = null,
        IProgress<NotebookProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);
        if (repairAttemptIndex > MaxRepairAttempts)
        {
            return new NotebookCandidateOutcome(false, RepairCapCode,
                $"Repair cap reached (max {MaxRepairAttempts} attempts).", null, null, null, null);
        }

        var valInput = CandidateValidationInput(req, admittedMySectionIds, mySectionDatSnapshots);

        var exec = await assistant.ExecuteConsentedAsync(prepared, consentedPayloadSha256, valInput, ct).ConfigureAwait(false);
        if (!exec.Succeeded || exec.Validation?.CandidateIntent is not { } delta)
        {
            return new NotebookCandidateOutcome(false, exec.ErrorCode, exec.ErrorMessage, null, null, null, exec);
        }

        // Run local deterministic physics (direct ProductWingMethod / PanelMethod / NeuralFoil — zero Envelope.Analysis mutation).
        var runRes = await solverRunner.EvaluateCandidateAsync(req, delta, progress, ct).ConfigureAwait(false);

        var existing = authoringSession?.ReadNotebookSession();
        int ordinal = (existing?.Candidates.Count ?? 0) + 1;
        var candidate = NotebookRecords.CreateCandidateRecord(
            ordinal: ordinal,
            reqVersionId: reqVersionId,
            delta: delta,
            surfaceHash: runRes.SurfaceHash,
            geometryStatus: runRes.GeometryStatus,
            refusalCode: runRes.RefusalCode,
            operatingPoints: runRes.OperatingPoints,
            repairAttemptIndex: repairAttemptIndex,
            createdUtc: clock());

        var scorecard = RequirementScorecard.Evaluate(req, reqVersionId, candidate, baseline, reqVersionId);
        string solverContext = RequirementScorecard.FormatSolverContext(scorecard, candidate, baseline);

        if (authoringSession is not null && existing is not null)
        {
            var turn = new NotebookTurnRecord(
                Guid.NewGuid().ToString("D"),
                clock(),
                runRes.Certified ? "candidate-evaluated" : "candidate-refused",
                reqVersionId,
                candidate.CandidateId,
                NotebookRecords.ChunkText(runRes.Certified
                    ? $"Local solver evaluated {candidate.CandidateId}: span {scorecard.SpanMm:0.0} mm, AR {scorecard.AspectRatio:0.00} ({runRes.OperatingPoints.Count} operating points)."
                    : $"Candidate {candidate.CandidateId} refused: {runRes.RefusalCode ?? runRes.GeometryStatus}."),
                WallTimeMs: runRes.TotalWallMs,
                ErrorCode: runRes.RefusalCode,
                RepairAttempt: repairAttemptIndex > 0 ? repairAttemptIndex : null);

            var updated = NotebookRecords.FinalizeSession(existing with
            {
                Candidates = [.. existing.Candidates, candidate],
                Turns = [.. existing.Turns, turn]
            });
            authoringSession.RecordNotebookSession(updated);
            authoringSession.RecordNotebookEvent("notebook.candidate.run", runRes.Certified ? "ok" : (runRes.RefusalCode ?? "refused"),
                runRes.TotalWallMs,
                new NotebookTelemetry(
                    EventKind: "notebook.candidate.run",
                    CandidateOrdinal: ordinal,
                    GeometryStatus: runRes.GeometryStatus,
                    SolverWallMs: runRes.TotalWallMs,
                    OpCount: runRes.OperatingPoints.Count,
                    RepairAttempt: repairAttemptIndex,
                    Code: runRes.RefusalCode ?? "ok"));
        }

        return new NotebookCandidateOutcome(
            Succeeded: runRes.Certified,
            ErrorCode: runRes.RefusalCode,
            ErrorMessage: runRes.Certified ? null : $"Candidate refused: {runRes.RefusalCode ?? runRes.GeometryStatus}.",
            Candidate: candidate,
            Scorecard: scorecard,
            SolverContext: solverContext,
            Execution: exec);
    }

    public Task<AssistantPreviewResult> PrepareTranslationPreviewAsync(
        string candidateId,
        string solverContext,
        NotebookSessionRecord? existingSession = null,
        RedactionContext? redaction = null,
        bool useFastModel = false,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateId);
        ArgumentException.ThrowIfNullOrWhiteSpace(solverContext);

        var excerpts = new List<UntrustedExcerpt>
        {
            new("solver-context", candidateId, solverContext)
        };
        AppendBoundedHistoryExcerpts(excerpts, existingSession);

        return PrepareRequestAsync(
            NotebookRequest(AssistantProposalKind.AnalysisExplanation, TrustedTranslationDirective, excerpts,
                TranslationValidationInput(candidateId, solverContext), "hydrofoil cavitation margin glide takeoff"),
            redaction, useFastModel, ct);
    }

    /// <summary>
    /// Executes the physics-to-riding-feel translation turn via <see cref="AssistantProposalKind.AnalysisExplanation"/>,
    /// enforcing <c>AI-03</c> numeral grounding against <paramref name="solverContext"/> and <c>LAB-01</c>.
    /// On withhold, records a <c>Withheld</c> turn carrying <c>COPY-934</c> while leaving all local solver artifacts intact.
    /// </summary>
    public async Task<NotebookTranslationOutcome> ExecuteTranslationAsync(
        PreparedAssistantCall prepared,
        string consentedPayloadSha256,
        string candidateId,
        string reqVersionId,
        string solverContext,
        AuthoringSession? authoringSession = null,
        CancellationToken ct = default)
    {
        var valInput = TranslationValidationInput(candidateId, solverContext);

        var exec = await assistant.ExecuteConsentedAsync(prepared, consentedPayloadSha256, valInput, ct).ConfigureAwait(false);
        bool withheld = exec.Validation?.Verdict is AssistantVerdict.Withheld or AssistantVerdict.Refused;
        string displayText = exec.Succeeded && exec.Validation?.AnalysisExplanation is { } exp
            ? exp.Text
            : WithheldBannerCopy934;

        var turn = new NotebookTurnRecord(
            Guid.NewGuid().ToString("D"),
            clock(),
            exec.Succeeded ? "ai-translation" : "withheld",
            reqVersionId,
            candidateId,
            NotebookRecords.ChunkText(displayText),
            WallTimeMs: exec.AuditEntry.DurationMs,
            ErrorCode: exec.Succeeded ? null : (exec.ErrorCode ?? "AI-03-WITHHELD"));

        if (authoringSession is not null && authoringSession.ReadNotebookSession() is { } existing)
        {
            var updated = NotebookRecords.FinalizeSession(existing with
            {
                Turns = [.. existing.Turns, turn]
            });
            authoringSession.RecordNotebookSession(updated);
        }

        return new NotebookTranslationOutcome(
            Succeeded: exec.Succeeded,
            Withheld: withheld,
            ErrorCode: exec.ErrorCode,
            DisplayText: displayText,
            Turn: turn,
            Execution: exec);
    }

    private async Task<AssistantPreviewResult> PrepareRequestAsync(
        AssistantPreviewRequest request,
        RedactionContext? redaction,
        bool useFastModel,
        CancellationToken ct)
    {
        if (useFastModel && request.Area == AssistantArea.Notebook &&
            request.ProposalKind is not (AssistantProposalKind.WingStrategy or AssistantProposalKind.WingCouncilReview))
        {
            var status = await assistant.GetStatusAsync(ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(status.Settings.OptionalFastModelId))
                request = request with { ModelIdOverride = status.Settings.OptionalFastModelId };
        }

        return await assistant.PreparePreviewAsync(request, redaction, ct).ConfigureAwait(false);
    }

    private static AssistantPreviewRequest NotebookRequest(
        AssistantProposalKind kind,
        string trustedDirective,
        List<UntrustedExcerpt> excerpts,
        AssistantValidationInput validationContext,
        string knowledgeQuery) => new(
            Area: AssistantArea.Notebook,
            ProposalKind: kind,
            SystemPrompt: NotebookSystemPrompt,
            UserPrompt: trustedDirective,
            Excerpts: excerpts,
            KnowledgeQuery: knowledgeQuery,
            ValidationContext: validationContext,
            Features: AssistantFeatureSet.Guided);

    /// <summary>The validation input of a decomposition turn; the preview sends it to the model, the execute checks against it.</summary>
    public static AssistantValidationInput DecompValidationInput() => new(
        Area: AssistantArea.Notebook,
        ProposalKind: AssistantProposalKind.RequirementDecomp,
        FallbackText: WithheldBannerCopy934);

    /// <summary>The validation input of a candidate synthesis or repair turn (hard span cap from the FoilReq, admitted sections).</summary>
    public static AssistantValidationInput CandidateValidationInput(
        FoilReqDocument req,
        IReadOnlySet<string>? admittedMySectionIds,
        IReadOnlyDictionary<string, string>? mySectionDatSnapshots)
    {
        ArgumentNullException.ThrowIfNull(req);
        double? hardMaxSpan = req.FindConstraint("max_span") is { Priority.Kind: "hard", Quantity: { } sq } && sq.TryToMeters(out double sm)
            ? sm
            : null;
        return new AssistantValidationInput(
            Area: AssistantArea.Notebook,
            ProposalKind: AssistantProposalKind.CandidateIntentDelta,
            AdmittedMySectionIds: admittedMySectionIds,
            MySectionDatSnapshots: mySectionDatSnapshots,
            HardMaxSpanMeters: hardMaxSpan,
            FallbackText: WithheldBannerCopy934);
    }

    /// <summary>The validation input of a translation turn: the candidate id is the only citable run, the solver context the only numerals.</summary>
    public static AssistantValidationInput TranslationValidationInput(string candidateId, string solverContext) => new(
        Area: AssistantArea.Notebook,
        ProposalKind: AssistantProposalKind.AnalysisExplanation,
        AllowedRunIds: new HashSet<string>(StringComparer.Ordinal) { candidateId },
        SharedContextText: solverContext,
        FallbackText: WithheldBannerCopy934);

    private static void AppendBoundedHistoryExcerpts(List<UntrustedExcerpt> excerpts, NotebookSessionRecord? session)
    {
        if (session is null || session.Turns.Count == 0) return;
        int start = Math.Max(0, session.Turns.Count - MaxHistoryTurnsWindow);
        for (int i = start; i < session.Turns.Count; i++)
        {
            var t = session.Turns[i];
            string body = NotebookRecords.ShownBody(session, t);
            if (string.IsNullOrWhiteSpace(body)) continue;
            excerpts.Add(new UntrustedExcerpt("turn-history", $"turn:{i + 1}:{t.Kind}", body));
        }
    }

    private static FoilReqDocument ReconcileDecompBrief(FoilReqDocument doc, string? rawUserPrompt, NotebookSessionRecord? existing)
    {
        if (string.IsNullOrWhiteSpace(rawUserPrompt)) return doc;
        var read = WingRequestReader.ReadRest(rawUserPrompt);
        double[] statedKnots = [.. read.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn)];
        bool MatchesStated(double kn) => statedKnots.Any(s => Math.Abs(s - kn) < 0.05);

        static bool IsSpeedObjectiveKey(string key) =>
            key is "takeoff_speed" or "low_takeoff_speed" or "cruise_speed" or "glide_speed" or "top_speed" or "drop_speed";

        var objectives = doc.Objectives
            .Select(o => IsSpeedObjectiveKey(o.Key) && o.Tag.Kind == "@stated" &&
                         (o.Quantity is not { } q || !q.TryToKnots(out double kn) || !MatchesStated(kn))
                ? o with { Tag = new FoilReqTag(FoilReqTag.Defaulted, o.Tag.Rationale) }
                : o)
            .ToList();

        void ReplaceOrAdd(string key, string comparator, double knots, string priority, FoilReqTag tag)
        {
            var next = new FoilReqObjective(key, comparator, new FoilReqQty(knots, "kn"), null, false, new FoilReqPriority(priority), tag);
            int idx = objectives.FindIndex(o => string.Equals(o.Key, key, StringComparison.Ordinal));
            if (idx >= 0) objectives[idx] = next;
            else objectives.Add(next);
        }

        IReadOnlyList<WingBriefValue> Values(WingBriefField field) => read.Brief.Where(b => b.Field == field).ToArray();
        IReadOnlyList<WingBriefValue> One(WingBriefField field) => Values(field).DistinctBy(v => v.Value).ToArray() is [var own] ? [own] : [];
        static FoilReqTag Strict(WingBriefValue value) => value.Relation is WingLimitRelation.Below or WingLimitRelation.Above
            ? new FoilReqTag("@stated", StudioBriefExtractor.StrictLimit)
            : new FoilReqTag("@stated");

        var stated = new FoilReqTag("@stated");
        FoilReqWater? priorWater = existing?.Requirements is { Count: > 0 } priorReqs &&
            FoilReqParser.Parse(NotebookRecords.JoinChunks(priorReqs[^1].DslLines)).Document is { } priorDoc
            ? priorDoc.Water
            : null;
        var water = doc.Water;
        if (StudioBriefExtractor.ReadWaterKind(rawUserPrompt) is { } statedKind)
        {
            water = water with { Kind = statedKind, KindTag = stated };
        }
        else if (priorWater is { KindTag.Kind: "@stated" })
        {
            water = water with { Kind = priorWater.Kind, KindTag = priorWater.KindTag };
        }
        else
        {
            water = water with
            {
                Kind = "salt",
                KindTag = new FoilReqTag(FoilReqTag.Defaulted, water.KindTag.Kind == FoilReqTag.Defaulted ? water.KindTag.Rationale : null)
            };
        }

        var degrees = StudioBriefExtractor.ReadTemperature(rawUserPrompt, out string? openWater);
        if (openWater is null && Values(WingBriefField.WaterTemperature).Count > 0 && degrees is { Value: >= 0 and <= 50 } tempQty)
        {
            water = water with { Temp = tempQty, TempTag = stated };
        }
        else if (openWater is null && priorWater is { TempTag.Kind: "@stated" })
        {
            water = water with { Temp = priorWater.Temp, TempTag = priorWater.TempTag };
        }
        else
        {
            water = water with
            {
                Temp = new FoilReqQty(DisciplinePresets.DefaultSaltWater15C.TemperatureC, "C"),
                TempTag = new FoilReqTag(FoilReqTag.Defaulted, water.TempTag.Kind == FoilReqTag.Defaulted ? water.TempTag.Rationale : null)
            };
        }

        var takeoff = One(WingBriefField.TakeoffSpeed);
        var top = One(WingBriefField.TopSpeed);
        if (takeoff.Count > 0)
            ReplaceOrAdd("takeoff_speed", takeoff[0].Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast ? ">=" : "<=", takeoff[0].Value, "high", Strict(takeoff[0]));
        if (top.Count > 0)
            ReplaceOrAdd("top_speed", top[0].Relation is WingLimitRelation.Below or WingLimitRelation.AtMost ? "<=" : ">=", top[0].Value, "medium", Strict(top[0]));

        if (read.SpeedRange is { } ends && ends != read.CruiseRange)
        {
            var endTag = new FoilReqTag("@inferred", string.Create(CultureInfo.InvariantCulture, $"{StudioBriefExtractor.RangeEnd} {ends.LowKn:0.##} to {ends.HighKn:0.##} kn"));
            if (Values(WingBriefField.TakeoffSpeed).Count == 0)
                ReplaceOrAdd("takeoff_speed", "<=", ends.LowKn, "high", endTag);
            if (Values(WingBriefField.TopSpeed).Count == 0 && Values(WingBriefField.DropSpeed).Count == 0)
                ReplaceOrAdd("top_speed", ">=", ends.HighKn, "medium", endTag);
        }

        var cruises = Values(WingBriefField.CruiseSpeed).GroupBy(v => v.Quote).ToArray();
        if (cruises.Where(c => c.Count() == 1).Select(c => c.First()).DistinctBy(c => c.Value).ToArray() is [var cruise])
        {
            ReplaceOrAdd("cruise_speed", "~", cruise.Value, "high", stated);
        }
        else if (cruises.Length < 2 &&
                 (cruises.Length == 1 && cruises[0].ToArray() is [var slow, var fast] ? new WingSpeedRange(slow.Value, fast.Value) : read.CruiseRange) is { } between &&
                 (cruises.Length == 1 || between.LowKn < between.HighKn))
        {
            ReplaceOrAdd("cruise_speed", "~", (between.LowKn + between.HighKn) / 2.0, "high",
                new FoilReqTag("@inferred", string.Create(CultureInfo.InvariantCulture, $"Middle of {between.LowKn:0.##} to {between.HighKn:0.##} kn")));
        }

        if (Values(WingBriefField.DropSpeed) is [var drop, ..])
            ReplaceOrAdd("drop_speed", ">=", drop.Value, "high", stated);

        if (objectives.Count == 0)
            objectives.Add(new FoilReqObjective("glide", null, null, new FoilReqPriority("high"), false, null, new FoilReqTag(FoilReqTag.Defaulted)));

        return doc with { Water = water, Objectives = objectives };
    }

    private static AssistantPreviewResult EmptyPromptBlocked() => new(
        Allowed: false,
        BlockKind: AssistantGateBlockKind.SettingsError,
        BlockCode: EmptyPromptCode,
        Message: "Enter a riding brief or refinement prompt before sending.",
        Prepared: null,
        Eligibility: null,
        DailyUsedUtc: 0,
        DailyCap: 0);
}
