using System.Diagnostics;
using System.Globalization;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

public sealed record ByokWingPreviewResult(
    bool Allowed,
    AssistantGateBlockKind BlockKind,
    string? BlockCode,
    string? Message,
    PreparedAssistantCall Prepared,
    ModelEligibilityStatus? Eligibility,
    int DailyUsedUtc,
    int DailyCap);

/// <summary>
/// T2 explicit opt-in BYOK wing strategist directly backed by concrete <see cref="AssistantService"/> (<c>FR-149</c>).
/// Enforces <c>AI-04</c> redacted preview + SHA-256 consent, <c>AI-06</c> eval gate, <c>PromptRedactor</c>,
/// <c>StrictJsonOptions</c>, <c>AI-03</c>, <c>Lab01CopyLint</c>, and explicit fallback to <see cref="OfflineWingStrategist"/> (<c>AI-01</c>).
/// </summary>
public sealed class ByokWingStrategist
{
    private const string SystemPromptText =
        "CFD-Workbench multi-section 3D hydrofoil strategist. Execute specifically on the designer's verbatim prompt " +
        "requirements (riding conditions, priorities, foil inspirations, section character, planform outline/taper, and " +
        "arch/dihedral) alongside the structured brief context. Select only admitted active Gen catalog profile IDs " +
        "and typed scalar parameters matching the response contract below.";

    private readonly AssistantService assistantService;
    private readonly OfflineWingStrategist offlineStrategist;

    public ByokWingStrategist(AssistantService assistantService, OfflineWingStrategist offlineStrategist)
    {
        this.assistantService = assistantService ?? throw new ArgumentNullException(nameof(assistantService));
        this.offlineStrategist = offlineStrategist ?? throw new ArgumentNullException(nameof(offlineStrategist));
    }

    public async Task<ByokWingPreviewResult> PreparePreviewAsync(
        WingDesignBrief brief,
        string userPrompt,
        RedactionContext? redaction = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(brief);
        if (string.IsNullOrWhiteSpace(userPrompt))
            throw new ContractError("WING-BYOK-INVALID", "Option --prompt <text> is required when --byok is enabled.");

        var (previewReq, _) = BuildPreviewRequest(brief, userPrompt);
        var gate = await assistantService.PreparePreviewAsync(previewReq, redaction, cancellation).ConfigureAwait(false);
        if (gate.Allowed && gate.Prepared?.Frontier is FrontierModelId)
        {
            return new ByokWingPreviewResult(
                Allowed: true,
                BlockKind: AssistantGateBlockKind.None,
                BlockCode: null,
                Message: null,
                Prepared: gate.Prepared,
                Eligibility: gate.Eligibility,
                DailyUsedUtc: gate.DailyUsedUtc,
                DailyCap: gate.DailyCap);
        }

        // Build deterministic offline preview so the user can inspect PayloadSha256 without sending over network.
        var status = await assistantService.GetStatusAsync(cancellation).ConfigureAwait(false);
        var offlinePrepared = assistantService.BuildOfflinePreview(previewReq, status.Settings, redaction);
        return new ByokWingPreviewResult(
            Allowed: false,
            BlockKind: gate.BlockKind,
            BlockCode: gate.BlockCode,
            Message: gate.Message,
            Prepared: offlinePrepared,
            Eligibility: gate.Eligibility,
            DailyUsedUtc: gate.DailyUsedUtc,
            DailyCap: gate.DailyCap);
    }

    public async Task<WingStrategyReport> StrategizeAsync(
        WingDesignBrief brief,
        string userPrompt,
        string confirmedPayloadSha256,
        int candidateCount = 3,
        int stationCount = 3,
        int seed = 42,
        RedactionContext? redaction = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(brief);
        if (string.IsNullOrWhiteSpace(userPrompt))
            throw new ContractError("WING-BYOK-INVALID", "Option --prompt <text> is required when --byok is enabled.");
        if (string.IsNullOrWhiteSpace(confirmedPayloadSha256))
            throw new ContractError("WING-BYOK-INVALID", "Option --confirm-payload-sha256 is required to execute BYOK.");
        if (candidateCount is < 2 or > 4)
            throw new ContractError("WING-STRATEGY-INVALID", "Candidate count must be between 2 and 4.");
        if (stationCount is not (3 or 4))
            throw new ContractError("WING-STRATEGY-INVALID", "Station count must be 3 or 4.");

        using var activity = WingDesignTelemetry.ActivitySource.StartActivity("wing.strategize.byok");
        var sw = Stopwatch.StartNew();

        var (previewReq, validationInput) = BuildPreviewRequest(brief, userPrompt);
        var gate = await assistantService.PreparePreviewAsync(previewReq, redaction, cancellation).ConfigureAwait(false);
        if (!gate.Allowed || gate.Prepared?.Frontier is not FrontierModelId)
        {
            return FallbackReport(brief, candidateCount, stationCount, seed,
                $"{gate.Message ?? "BYOK gate refused execution"} ({gate.BlockCode ?? "ASSISTANT-BLOCKED"}).", cancellation);
        }

        var exec = await assistantService.ExecuteConsentedAsync(
            gate.Prepared,
            confirmedPayloadSha256.Trim(),
            validationInput,
            cancellation).ConfigureAwait(false);

        if (!exec.Succeeded || exec.Validation?.WingStrategy is not { } proposal)
        {
            string code = exec.ErrorCode ?? exec.Validation?.Reason ?? "ASSISTANT-REFUSED";
            string msg = exec.ErrorMessage ?? exec.Validation?.Message ?? "BYOK reply did not satisfy WingStrategy contract";
            return FallbackReport(brief, candidateCount, stationCount, seed, $"{msg} ({code}).", cancellation);
        }

        WingStrategyCandidateRecord byokCandidate;
        try
        {
            if (!TryParseFamily(proposal.PlanformOutline, out PlanformOutline outline) ||
                !TryParseFamily(proposal.ArchFamily, out ArchFamily arch))
            {
                return FallbackReport(brief, candidateCount, stationCount, seed,
                    "BYOK returned unknown planform or arch family (WING-STRATEGY-INVALID).", cancellation);
            }

            byokCandidate = offlineStrategist.CompileArchetype(
                brief: brief,
                title: proposal.ArchetypeTitle,
                summary: proposal.Summary,
                strategistTier: "T2",
                rootProfileId: proposal.RootProfileId,
                midProfileId: proposal.MidProfileId,
                tipProfileId: proposal.TipProfileId,
                rootThicknessRatio: 0.0,
                midThicknessRatio: 0.0,
                tipThicknessRatio: 0.0,
                planformOutline: outline,
                archFamily: arch,
                archAngleDeg: proposal.ArchAngleDeg,
                sweepDeg: proposal.SweepQuarterChordDeg,
                washoutDeg: proposal.WashoutDeg,
                tipChordScale: 1.0,
                stationCount: stationCount,
                citedRuleIds: proposal.CitedRuleIds,
                cancellation: cancellation);
        }
        catch (ContractError ce)
        {
            return FallbackReport(brief, candidateCount, stationCount, seed,
                $"{ce.Reason ?? "BYOK candidate compilation failed"} ({ce.Code}).", cancellation);
        }

        var offlineBase = offlineStrategist.Strategize(brief, candidateCount: 4, stationCount: stationCount, seed: seed, cancellation: cancellation);
        var combined = new List<WingStrategyCandidateRecord>(candidateCount) { byokCandidate };
        string byokSig = Signature(byokCandidate);
        foreach (var off in offlineBase.Candidates)
        {
            if (combined.Count >= candidateCount) break;
            if (string.Equals(Signature(off), byokSig, StringComparison.Ordinal)) continue;
            combined.Add(off);
        }

        sw.Stop();
        string strategyHash = OfflineWingStrategist.ComputeStrategyHash(brief.BriefBlake3, "T2", "byok-assistant-service", seed, combined);

        WingDesignTelemetry.StrategizeRuns.Add(1, new KeyValuePair<string, object?>("tier", "T2"));
        WingDesignTelemetry.StrategizeDurationMs.Record(sw.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("tier", "T2"));

        return new WingStrategyReport(
            SchemaVersion: WingReportModels.CurrentSchemaVersion,
            ArtifactKind: WingReportModels.StrategyArtifactKind,
            StrategyBlake3: strategyHash,
            BriefBlake3: brief.BriefBlake3,
            Brief: brief,
            StrategistTier: "T2",
            StrategistMode: "byok-assistant-service",
            Seed: seed,
            RulebookVersion: DesignPrincipleRulebook.RulebookVersion,
            FallbackDisclosed: false,
            FallbackReason: null,
            Candidates: combined,
            WallMs: sw.Elapsed.TotalMilliseconds);
    }

    private WingStrategyReport FallbackReport(
        WingDesignBrief brief,
        int candidateCount,
        int stationCount,
        int seed,
        string reason,
        CancellationToken cancellation)
    {
        var offline = offlineStrategist.Strategize(brief, candidateCount, stationCount, seed, cancellation);
        string hash = OfflineWingStrategist.ComputeStrategyHash(brief.BriefBlake3, "T1", "offline-fallback", seed, offline.Candidates);
        return offline with
        {
            StrategyBlake3 = hash,
            StrategistMode = "offline-fallback",
            FallbackDisclosed = true,
            FallbackReason = reason
        };
    }

    private static (AssistantPreviewRequest Request, AssistantValidationInput ValidationInput) BuildPreviewRequest(
        WingDesignBrief brief,
        string userPrompt)
    {
        string speedsText = string.Join(", ", brief.OperatingTargets.Select(t => t.SpeedKn.ToString("0.##", CultureInfo.InvariantCulture)));
        string sharedContext = string.Create(
            CultureInfo.InvariantCulture,
            $"Discipline {brief.Discipline}, load {brief.LoadN:0.#} N, depth {brief.DepthM:0.##} m, span {brief.MaxSpanM:0.##} m, " +
            $"area {brief.TargetAreaM2 * 1e4:0.#} cm2, AR {brief.AspectRatio:0.##}, root chord {brief.EstimatedRootChordM * 1e3:0.#} mm, " +
            $"tip chord {brief.EstimatedTipChordM * 1e3:0.#} mm, TE floor {brief.TeFloorMm:0.##} mm, speeds {speedsText} kn.");

        string effectivePrompt = !string.IsNullOrWhiteSpace(brief.RawUserPrompt) &&
            !userPrompt.Contains(brief.RawUserPrompt, StringComparison.Ordinal)
            ? userPrompt.TrimEnd() + "\n\nDesigner verbatim brief:\n" + brief.RawUserPrompt
            : userPrompt;

        var validationInput = new AssistantValidationInput(
            Area: AssistantArea.Setup,
            ProposalKind: AssistantProposalKind.WingStrategy,
            SharedContextText: sharedContext,
            UserPrompt: effectivePrompt,
            FallbackText: "Falling back to deterministic offline wing strategist.");

        var request = new AssistantPreviewRequest(
            Area: AssistantArea.Setup,
            ProposalKind: AssistantProposalKind.WingStrategy,
            SystemPrompt: SystemPromptText,
            UserPrompt: effectivePrompt,
            KnowledgeQuery: $"{brief.Discipline} hydrofoil multi-section wing strategy {effectivePrompt}",
            ValidationContext: validationInput);

        return (request, validationInput);
    }

    internal static bool TryParseFamily<T>(string name, out T family) where T : struct, Enum
    {
        string normalized = name.Trim().Replace("-", "");
        return Enum.TryParse(normalized, ignoreCase: true, out family) &&
            normalized.Equals(Enum.GetName(family), StringComparison.OrdinalIgnoreCase);
    }

    private static string Signature(WingStrategyCandidateRecord c) =>
        $"{string.Join("/", c.Stations.Select(s => s.ProfileId))}|{c.PlanformOutline}|{c.ArchFamily}";
}
