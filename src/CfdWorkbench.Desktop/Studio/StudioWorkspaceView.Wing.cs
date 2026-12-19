using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// Deterministic Studio <c>/wing</c> workflow seam (<c>SEAM-WING-01</c>, Rulings 356 &amp; 357, ADR-0018 §2):
/// <c>/wing brief</c>, <c>/wing strategize</c>, <c>/wing goal-seek</c>, <c>/wing promote &lt;slug&gt;</c>, and <c>/wing help</c>.
/// Runs compute-heavy synthesis and Tier-2 screening off the UI thread with cancellation support,
/// renders selectable receipts into the append-only stream, enforces the <c>DATA-E</c> integrity &amp; certification gate
/// prior to touching <see cref="WorkbenchController"/> / <see cref="AuthoringSession"/>, and promotes as one Undo step.
/// </summary>
public partial class StudioWorkspaceView
{
    private WingDesignBrief? activeWingBrief;
    private WingStrategyReport? activeWingStrategy;
    private WingGoalSeekReport? activeWingGoalSeek;
    private readonly CatalogEnvelopeEvaluator wingEnvelopeEvaluator = new();

    /// <summary>Most recently compiled operating-envelope brief in this Studio session.</summary>
    public WingDesignBrief? ActiveWingBrief => activeWingBrief;

    /// <summary>Most recently synthesized multi-section wing strategy report in this Studio session.</summary>
    public WingStrategyReport? ActiveWingStrategy => activeWingStrategy;

    /// <summary>Most recently completed multi-fidelity Tier-2 goal-seek report in this Studio session.</summary>
    public WingGoalSeekReport? ActiveWingGoalSeek => activeWingGoalSeek;

    /// <summary>Internal seam for deterministic tamper-refusal tests.</summary>
    internal void ReplaceWingGoalSeekForTesting(WingGoalSeekReport? report) => activeWingGoalSeek = report;

    private async Task<StudioCommandOutcome> ExecuteWingSlashCommandAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        return wing.Subcommand switch
        {
            "help" => ExecuteWingHelp(rawCommand, sw),
            "brief" => ExecuteWingBrief(wing, rawCommand, sw),
            "strategize" => await ExecuteWingStrategizeAsync(wing, rawCommand, sw),
            "goal-seek" => await ExecuteWingGoalSeekAsync(wing, rawCommand, sw),
            "promote" => await ExecuteWingPromoteAsync(wing, rawCommand, sw),
            _ => RecordWingRefusal(rawCommand, "wing", StudioCopy.WingHelpText, StudioSlashCommandParser.SyntaxErrorCode)
        };
    }

    private StudioCommandOutcome ExecuteWingHelp(string rawCommand, Stopwatch sw)
    {
        string receipt = StudioCopy.WingHelpText;
        AppendStreamEntry("slash-command", rawCommand, receipt);
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        var outcome = new StudioCommandOutcome(true, false, "wing-help", receipt);
        OnStatusReported?.Invoke(new StatusReport("Displayed /wing workflow commands."));
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private StudioCommandOutcome ExecuteWingBrief(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        var args = wing.Brief ?? new StudioWingBriefArgs();
        WingBriefRequest request = BuildWingBriefRequest(args);

        WingDesignBrief compiled;
        try
        {
            compiled = WingBriefCompiler.Compile(request);
        }
        catch (ContractError ex)
        {
            string cleanReason = CleanWingReason(ex.Reason, "Check discipline, load, span, area, and speed bounds.");
            return RecordWingRefusal(rawCommand, "wing-brief", StudioCopy.WingBriefRefused(cleanReason), ex.Code);
        }

        activeWingBrief = compiled;
        activeWingStrategy = null;
        activeWingGoalSeek = null;

        string receipt = FormatWingBriefReceipt(compiled);
        string shortHash = compiled.BriefBlake3.Length >= 8 ? compiled.BriefBlake3[..8] : compiled.BriefBlake3;
        AppendStreamEntry("slash-command", rawCommand, receipt, $"brief \u00B7 {shortHash}");
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        var outcome = new StudioCommandOutcome(true, false, "wing-brief", receipt);
        OnStatusReported?.Invoke(new StatusReport($"Compiled wing brief for {compiled.Discipline} ({compiled.OperatingTargets.Count} speed points)."));
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private async Task<StudioCommandOutcome> ExecuteWingStrategizeAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        if (activeWingBrief is not { } brief)
        {
            return RecordWingRefusal(
                rawCommand,
                "wing-strategize",
                StudioCopy.WingNoBriefYet,
                "WING-PREREQ-BRIEF",
                repairCommand: "/wing brief",
                repairLabel: "Run /wing brief");
        }

        int candidates = wing.Candidates ?? 3;
        int stations = wing.Stations ?? 3;
        int seed = wing.RngSeed ?? 42;

        using var busyCts = new CancellationTokenSource();
        activeBusyCts = busyCts;
        StartStudioBusy(
            StudioCopy.WingBusyStrategizeHeader,
            StudioCopy.WingBusyStrategizePhase,
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: busyCts);

        WingStrategyReport report;
        try
        {
            report = await Task.Run(
                () => new OfflineWingStrategist(wingEnvelopeEvaluator).Strategize(
                    brief,
                    candidateCount: candidates,
                    stationCount: stations,
                    seed: seed,
                    cancellation: busyCts.Token),
                busyCts.Token);
        }
        catch (OperationCanceledException)
        {
            return RecordWingRefusal(rawCommand, "wing-strategize", StudioCopy.WingCancelledReceipt("strategize"), "WING-CANCELLED");
        }
        catch (ContractError ex)
        {
            string cleanReason = CleanWingReason(ex.Reason, "Could not synthesize multi-section archetypes from the active brief.");
            return RecordWingRefusal(rawCommand, "wing-strategize", StudioCopy.WingExecutionRefused("strategize", cleanReason), ex.Code);
        }
        finally
        {
            if (ReferenceEquals(activeBusyCts, busyCts))
                activeBusyCts = null;
            StopStudioBusy();
        }

        activeWingStrategy = report;
        activeWingGoalSeek = null;

        string receipt = FormatWingStrategyReceipt(report);
        string shortHash = report.StrategyBlake3.Length >= 8 ? report.StrategyBlake3[..8] : report.StrategyBlake3;
        AppendStreamEntry("slash-command", rawCommand, receipt, $"strategy \u00B7 {shortHash}");
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        var outcome = new StudioCommandOutcome(true, false, "wing-strategize", receipt);
        OnStatusReported?.Invoke(new StatusReport($"Synthesized {report.Candidates.Count} multi-section wing archetypes."));
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private async Task<StudioCommandOutcome> ExecuteWingGoalSeekAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        if (activeWingBrief is not { } brief)
        {
            return RecordWingRefusal(
                rawCommand,
                "wing-goal-seek",
                StudioCopy.WingNoBriefYet,
                "WING-PREREQ-BRIEF",
                repairCommand: "/wing brief",
                repairLabel: "Run /wing brief");
        }

        if (activeWingStrategy is not { } strategy)
        {
            return RecordWingRefusal(
                rawCommand,
                "wing-goal-seek",
                StudioCopy.WingNoStrategyYet,
                "WING-PREREQ-STRATEGY",
                repairCommand: "/wing strategize",
                repairLabel: "Run /wing strategize");
        }

        int maxEvals = wing.MaxEvals ?? 8;
        int wallBudgetSeconds = wing.WallBudgetSeconds ?? 120;
        int seed = wing.RngSeed ?? strategy.Seed;
        int targetCandidates = wing.Candidates ?? strategy.Candidates.Count;
        int targetStations = wing.Stations ?? (strategy.Candidates.Count > 0 ? strategy.Candidates[0].Stations.Count : 3);
        string laminateId = wing.LaminateId ?? "ud-sm-carbon-135";

        using var busyCts = new CancellationTokenSource();
        activeBusyCts = busyCts;
        StartStudioBusy(
            StudioCopy.WingBusyGoalSeekHeader,
            StudioCopy.WingBusyGoalSeekPhase(targetCandidates, maxEvals),
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: busyCts);

        WingStrategyReport effectiveStrategy = strategy;
        WingGoalSeekReport report;
        try
        {
            report = await Task.Run(() =>
            {
                if (wing.Candidates.HasValue || wing.Stations.HasValue)
                {
                    effectiveStrategy = new OfflineWingStrategist(wingEnvelopeEvaluator).Strategize(
                        brief,
                        candidateCount: targetCandidates,
                        stationCount: targetStations,
                        seed: seed,
                        cancellation: busyCts.Token);
                }

                var seeker = new MultiFidelityGoalSeeker();
                var req = new WingGoalSeekRequest(
                    Brief: effectiveStrategy.Brief,
                    Strategy: effectiveStrategy,
                    MaxEvalsPerArchetype: maxEvals,
                    WallBudgetSeconds: wallBudgetSeconds,
                    Seed: seed,
                    UnfreezeThickness: wing.UnfreezeThickness,
                    MaxDeflectionPercentSpan: wing.MaxDeflectionPercentSpan,
                    LaminateId: laminateId);
                return seeker.Run(req, busyCts.Token);
            }, busyCts.Token);
        }
        catch (OperationCanceledException)
        {
            return RecordWingRefusal(rawCommand, "wing-goal-seek", StudioCopy.WingCancelledReceipt("goal-seek"), "WING-CANCELLED");
        }
        catch (ContractError ex)
        {
            string cleanReason = CleanWingReason(ex.Reason, "Check brief speed points and goal-seek bounds.");
            return RecordWingRefusal(rawCommand, "wing-goal-seek", StudioCopy.WingExecutionRefused("goal-seek", cleanReason), ex.Code);
        }
        finally
        {
            if (ReferenceEquals(activeBusyCts, busyCts))
                activeBusyCts = null;
            StopStudioBusy();
        }

        activeWingStrategy = effectiveStrategy;
        activeWingGoalSeek = report;

        string receipt = FormatWingGoalSeekReceipt(report);
        string tag = string.Create(
            CultureInfo.InvariantCulture,
            $"goal-seek \u00B7 {report.FeasibleCount}/{report.Candidates.Count} feasible");
        AppendStreamEntry("slash-command", rawCommand, receipt, tag);
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        var outcome = new StudioCommandOutcome(true, false, "wing-goal-seek", receipt);
        OnStatusReported?.Invoke(new StatusReport(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Completed wing goal-seek ({report.EvaluationsRun} evals, {report.FeasibleCount} feasible).")));
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private async Task<StudioCommandOutcome> ExecuteWingPromoteAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        if (activeWingGoalSeek is not { } goalSeek)
        {
            string repairCmd = activeWingStrategy is not null
                ? "/wing goal-seek"
                : (activeWingBrief is not null ? "/wing strategize" : "/wing brief");
            string repairLabel = activeWingStrategy is not null
                ? "Run /wing goal-seek"
                : (activeWingBrief is not null ? "Run /wing strategize" : "Run /wing brief");
            return RecordWingRefusal(
                rawCommand,
                "wing-promote",
                StudioCopy.WingNoCandidatesYet,
                "WING-PREREQ-GOALSEEK",
                repairCommand: repairCmd,
                repairLabel: repairLabel);
        }

        string slug = wing.PromoteSlug ?? "";
        var candidate = goalSeek.Candidates.FirstOrDefault(
            c => string.Equals(c.CandidateSlug, slug, StringComparison.OrdinalIgnoreCase));
        if (candidate is null)
        {
            var available = goalSeek.Candidates.Select(c => c.CandidateSlug).ToArray();
            return RecordWingRefusal(
                rawCommand,
                "wing-promote",
                StudioCopy.WingCandidateNotFound(slug, available),
                "WING-CANDIDATE-NOT-FOUND");
        }

        // Hard ADR-0018 §2 / DATA-E integrity & certification gate BEFORE touching WorkbenchController / AuthoringSession.
        if (!TryVerifyWingCandidateForPromotion(
                candidate.FoilDslBase64Chunks,
                candidate.SourceBlake3,
                candidate.SurfaceHash,
                out byte[]? verifiedBytes,
                out SourceParse? parsed,
                out string? refusalCode,
                out string? refusalCopy) ||
            verifiedBytes is null ||
            parsed?.SurfaceHash is null)
        {
            return RecordWingRefusal(
                rawCommand,
                "wing-promote",
                refusalCopy ?? StudioCopy.WingPromoteGenericRefused,
                refusalCode ?? "WING-ARTIFACT-INVALID");
        }

        if (controller is null)
            return RecordWingRefusal(rawCommand, "wing-promote", StudioCopy.WingPromoteNoController, "DOC-EMPTY");

        if (controller.IsAnalysis)
            controller.ToggleAnalysis();

        string? committedId;
        if (controller.Inspection is null)
        {
            executingStudioMutation = true;
            try
            {
                await controller.OpenFoilAsync(verifiedBytes, candidate.CandidateSlug);
                lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash;
            }
            catch (ContractError ex)
            {
                return RecordWingRefusal(rawCommand, "wing-promote", StudioCopy.WingPromoteGenericRefused, ex.Code);
            }
            finally
            {
                executingStudioMutation = false;
            }

            if (controller.Inspection is null ||
                !string.Equals(controller.Inspection.Authored.Binding.SurfaceHash, parsed.SurfaceHash, StringComparison.Ordinal))
            {
                return RecordWingRefusal(rawCommand, "wing-promote", StudioCopy.WingPromoteGenericRefused, "WING-PROMOTE-REFUSED");
            }

            committedId = controller.Inspection.Authored.Binding.AcceptedId;
            EvaluateCurrentWingLocally();
            SetUxState(StudioUxState.Candidate);
        }
        else
        {
            byte[] activeBytes = controller.ActiveSession.Snapshot().Source;
            if (activeBytes.AsSpan().SequenceEqual(verifiedBytes))
            {
                string sameMsg = StudioCopy.WingPromoteAlreadyActive(candidate.CandidateSlug);
                string activeHash = controller.Inspection.Authored.Binding.SurfaceHash ?? parsed.SurfaceHash;
                string sameTag = activeHash.Length >= 8
                    ? $"r{Math.Max(1, controller.CurrentRevisionOrdinal)} \u00B7 {activeHash[..8]}"
                    : $"r{Math.Max(1, controller.CurrentRevisionOrdinal)}";
                AppendStreamEntry("slash-command", rawCommand, sameMsg, sameTag);
                var sameOutcome = new StudioCommandOutcome(
                    true,
                    false,
                    "wing-promote",
                    sameMsg,
                    AcceptedId: controller.Inspection.Authored.Binding.AcceptedId,
                    SurfaceHash: activeHash);
                OnStatusReported?.Invoke(new StatusReport(sameMsg));
                OnCommandExecuted?.Invoke(sameOutcome);
                return sameOutcome;
            }

            string baseAcceptedId = controller.Inspection.Authored.Binding.AcceptedId
                ?? controller.ActiveSession.CurrentAcceptedId
                ?? throw new InvalidOperationException("Accepted revision ID is unavailable.");
            string opId = Guid.NewGuid().ToString("D");

            var preview = new CadEditPreview(
                ProposalId: opId,
                BaseAcceptedId: baseAcceptedId,
                Succeeded: true,
                BaseDriftDetected: false,
                AcceptAllowed: true,
                ErrorCode: null,
                ErrorMessage: null,
                MaxFeasibleLimitMm: null,
                RepairDraft: null,
                CandidateSourceBytes: verifiedBytes,
                CandidateSurfaceHash: parsed.SurfaceHash,
                CandidateFoilDslVersion: null,
                BeforeEstimates: controller.Estimates,
                AfterEstimates: null,
                ActiveHoldPolicy: null,
                HoldPolicyOptions: [],
                DiffRows: [],
                Disclosures: [],
                Operations: []);

            CommitOutcome commit;
            executingStudioMutation = true;
            try
            {
                commit = await controller.AssistantComponent.ApplyCadPreviewAsync(preview);
                if (commit is not CommitOutcome.Refused)
                    lastStudioCommittedHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? parsed.SurfaceHash;
            }
            finally
            {
                executingStudioMutation = false;
            }

            if (commit is CommitOutcome.Refused refused)
            {
                string cleanRefusal = StudioNarrativeBuilder.IsCopyClean(refused.Copy, out _)
                    ? refused.Copy
                    : StudioCopy.WingPromoteGenericRefused;
                return RecordWingRefusal(rawCommand, "wing-promote", cleanRefusal, refused.Code);
            }

            committedId = commit is CommitOutcome.Committed c
                ? c.AcceptedId
                : (controller.Inspection.Authored.Binding.AcceptedId ?? baseAcceptedId);
            SetUxState(latestFlowBundle is not null ? StudioUxState.Stale : StudioUxState.Candidate);
        }

        string nextHash = controller.Inspection?.Authored.Binding.SurfaceHash ?? parsed.SurfaceHash;
        int revOrdinal = Math.Max(1, controller.CurrentRevisionOrdinal);
        string shortHash = nextHash.Length >= 8 ? nextHash[..8] : nextHash;
        string promoteReceipt = StudioCopy.WingPromoteSucceeded(candidate.CandidateSlug, revOrdinal, shortHash, controller.CanUndo);
        string hashTag = $"r{revOrdinal} \u00B7 {shortHash}";

        AppendStreamEntry("slash-command", rawCommand, promoteReceipt, hashTag, canUndo: controller.CanUndo);
        PersistTurnToEnvelope("slash-command", rawCommand, promoteReceipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: true);
        SyncFromController();

        var promoteOutcome = new StudioCommandOutcome(
            true,
            true,
            "wing-promote",
            promoteReceipt,
            AcceptedId: committedId,
            SurfaceHash: nextHash,
            RequestedLens: "Foil");
        OnStatusReported?.Invoke(new StatusReport(promoteReceipt));
        OnCommandExecuted?.Invoke(promoteOutcome);
        return promoteOutcome;
    }

    private static bool TryVerifyWingCandidateForPromotion(
        IReadOnlyList<string> chunks,
        string expectedSourceBlake3,
        string expectedSurfaceHash,
        out byte[]? bytes,
        out SourceParse? parsed,
        out string? refusalCode,
        out string? refusalCopy)
    {
        bytes = null;
        parsed = null;
        refusalCode = null;
        refusalCopy = null;

        byte[] decoded;
        try
        {
            decoded = WingReportModels.DecodeChunks(chunks);
        }
        catch (ContractError)
        {
            refusalCode = "WING-ARTIFACT-INVALID";
            refusalCopy = StudioCopy.WingPromoteChunkRefused;
            return false;
        }

        string actualBlake3 = Identity.Blake3(decoded);
        if (string.IsNullOrWhiteSpace(expectedSourceBlake3) ||
            !string.Equals(actualBlake3, expectedSourceBlake3, StringComparison.Ordinal))
        {
            refusalCode = "WING-ARTIFACT-TAMPERED";
            refusalCopy = StudioCopy.WingPromoteDigestRefused;
            return false;
        }

        SourceParse sourceParse;
        try
        {
            sourceParse = FoilSource.Parse(decoded);
        }
        catch (ContractError)
        {
            refusalCode = "WING-ARTIFACT-INVALID";
            refusalCopy = StudioCopy.WingPromoteGeometryRefused;
            return false;
        }

        if (!sourceParse.IsParsed)
        {
            refusalCode = "WING-ARTIFACT-INVALID";
            refusalCopy = StudioCopy.WingPromoteGeometryRefused;
            return false;
        }

        GeometryAssessment assessment;
        try
        {
            assessment = Geometry.Assess(sourceParse);
        }
        catch (ContractError)
        {
            refusalCode = "WING-ARTIFACT-INVALID";
            refusalCopy = StudioCopy.WingPromoteGeometryRefused;
            return false;
        }

        if (assessment.Status != GeometryStatus.Certified)
        {
            refusalCode = "WING-ARTIFACT-INVALID";
            refusalCopy = StudioCopy.WingPromoteGeometryRefused;
            return false;
        }

        if (string.IsNullOrWhiteSpace(expectedSurfaceHash) ||
            !string.Equals(sourceParse.SurfaceHash, expectedSurfaceHash, StringComparison.Ordinal))
        {
            refusalCode = "WING-ARTIFACT-TAMPERED";
            refusalCopy = StudioCopy.WingPromoteSurfaceHashRefused;
            return false;
        }

        bytes = decoded;
        parsed = sourceParse;
        return true;
    }

    private WingBriefRequest BuildWingBriefRequest(StudioWingBriefArgs args)
    {
        StudioBriefExtractionResult? extracted = !string.IsNullOrWhiteSpace(args.NaturalBriefText)
            ? StudioBriefExtractor.ExtractFromPlainText(args.NaturalBriefText, activeFoilReq)
            : null;
        FoilReq2Document? doc = extracted is { MatchedAnyField: true } ? extracted.Document : activeFoilReq;

        string discipline = !string.IsNullOrWhiteSpace(args.Discipline)
            ? args.Discipline.Trim()
            : NormalizeDisciplineForWingBrief(doc?.Brief.Discipline);

        double? loadN = args.LoadN;
        double? massKg = args.MassKg;
        double? kitKg = args.KitKg;

        if (!loadN.HasValue && !massKg.HasValue && extracted is { MatchedAnyField: true } &&
            extracted.Document.Rider.Find("mass") is { Tag.Kind: "@stated" } riderMass &&
            riderMass.Quantity.Value is > 0.0 and <= 500.0)
        {
            massKg = riderMass.Quantity.Value;
        }

        double? maxSpanM = args.MaxSpanM;
        if (!maxSpanM.HasValue && extracted is { MatchedAnyField: true } &&
            extracted.Document.FindConstraint("max_span") is { Tag.Kind: "@stated", Quantity: { } spQ })
        {
            maxSpanM = QuantityToMeters(spQ);
        }

        double? targetAreaM2 = args.TargetAreaM2;
        if (!targetAreaM2.HasValue && extracted is { MatchedAnyField: true } &&
            extracted.Document.FindConstraint("target_area") is { Tag.Kind: "@stated", Quantity: { } arQ })
        {
            targetAreaM2 = QuantityToSquareMeters(arQ);
        }

        double? depthM = args.DepthM;
        if (!depthM.HasValue && extracted is { MatchedAnyField: true } &&
            extracted.Document.Water.DepthRef is { } dQ &&
            extracted.Document.Water.DepthRefTag?.Kind == "@stated")
        {
            depthM = QuantityToMeters(dQ);
        }

        IReadOnlyList<double> speedsKn = args.SpeedsKn ?? DeriveDefaultWingSpeeds(extracted);

        return new WingBriefRequest(
            Discipline: discipline,
            LoadN: loadN,
            MassKg: massKg,
            KitKg: kitKg,
            SpeedsKn: speedsKn,
            DepthM: depthM,
            MaxSpanM: maxSpanM,
            TargetAreaM2: targetAreaM2,
            FuselageMm: args.FuselageMm,
            TeFloorMm: args.TeFloorMm ?? 0.50,
            AllowThinTeOverride: args.AllowThinTeOverride,
            ThinTeOverrideReason: args.ThinTeOverrideReason,
            Taper: args.Taper);
    }

    private static string NormalizeDisciplineForWingBrief(string? rawDiscipline)
    {
        if (string.IsNullOrWhiteSpace(rawDiscipline))
            return "downwind";

        string candidate = rawDiscipline.Trim().ToLowerInvariant().Replace('_', '-');
        if (candidate == "wingfoil-surf")
            candidate = "surf";

        try
        {
            return DisciplinePresets.ResolvePurpose(candidate).NormalizedPurpose;
        }
        catch (ContractError)
        {
            return "downwind";
        }
    }

    private static IReadOnlyList<double> DeriveDefaultWingSpeeds(StudioBriefExtractionResult? extracted)
    {
        if (extracted is { MatchedAnyField: true })
        {
            var takeoff = extracted.Document.Objectives.FirstOrDefault(o => o.Key == "takeoff_speed" && o.Tag.Kind == "@stated")?.Quantity?.Value;
            var top = extracted.Document.Objectives.FirstOrDefault(o => o.Key is "top_speed" or "cavitation_ceiling" && o.Tag.Kind == "@stated")?.Quantity?.Value;
            if (takeoff is >= 5.0 and <= 20.0 && top is > 10.0 and <= 35.0 && top > takeoff + 2.0)
            {
                double mid = Math.Round(0.5 * (takeoff.Value + top.Value), 1);
                return [Math.Round(takeoff.Value, 1), mid, Math.Round(top.Value, 1)];
            }
        }
        return [9.5, 14.0, 19.5];
    }

    private static double? QuantityToMeters(FoilReqQty qty)
    {
        double meters = (qty.Unit ?? "").ToLowerInvariant() switch
        {
            "mm" => qty.Value * 0.001,
            "cm" => qty.Value * 0.01,
            "m" => qty.Value,
            _ => double.NaN
        };
        return double.IsFinite(meters) && meters > 0.0 ? meters : null;
    }

    private static double? QuantityToSquareMeters(FoilReqQty qty)
    {
        double m2 = (qty.Unit ?? "").ToLowerInvariant() switch
        {
            "cm2" => qty.Value * 1e-4,
            "m2" => qty.Value,
            _ => double.NaN
        };
        return double.IsFinite(m2) && m2 > 0.0 ? m2 : null;
    }

    private static string FormatWingBriefReceipt(WingDesignBrief brief)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Wing brief | {brief.Discipline} | Load {brief.LoadN:0.0} N | Depth {brief.DepthM:0.00} m | Seawater 15 C"));
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Planform: span {brief.MaxSpanM * 1000.0:0} mm, area {brief.TargetAreaM2 * 1e4:0} cm2, AR {brief.AspectRatio:0.00}, root chord {brief.EstimatedRootChordM * 1e3:0.0} mm, tip chord {brief.EstimatedTipChordM * 1e3:0.0} mm, TE floor {brief.TeFloorMm:0.00} mm."));
        if (brief.FuselageLengthMm is { } fuseMm)
        {
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"Fuselage trim estimate: {fuseMm:0} mm (inferred)."));
        }

        foreach (var t in brief.OperatingTargets)
        {
            string bounds = t.InsideAdmittedReBracket ? "inside admitted Re bounds" : "outside admitted Re bounds";
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  {t.SpeedKn:0.0} kn | q {t.DynamicPressurePa:0} Pa | sigma {t.CavitationNumberSigma:0.00} | CL {t.RequiredCl:0.000} | Re root {t.EstimatedReRoot / 1e5:0.00}e5, tip {t.EstimatedReTip / 1e5:0.00}e5 ({bounds})"));
        }

        sb.Append("Next step: run /wing strategize to synthesize multi-section archetypes.");
        return sb.ToString();
    }

    private static string FormatWingStrategyReceipt(WingStrategyReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Wing strategy | {report.Brief.Discipline} | {report.Candidates.Count} archetypes | seed {report.Seed}"));
        foreach (var c in report.Candidates)
        {
            string stations = string.Join(" / ", c.Stations.Select(s =>
                string.Create(CultureInfo.InvariantCulture, $"{s.StationLabel}:{s.ProfileId} ({s.ThicknessRatio * 100.0:0.0}%)")));
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  [{c.CandidateSlug}] {c.ArchetypeTitle} | {c.PlanformOutline}, {c.ArchFamily} {c.ArchAngleDeg:0.#} deg | {stations}"));
            sb.AppendLine($"    {c.DesignSummary}");
        }
        sb.Append(StudioCopy.WingStrategyDisclosure);
        return sb.ToString();
    }

    private static string FormatWingGoalSeekReceipt(WingGoalSeekReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Wing goal-seek | {report.Brief.Discipline} | seed {report.Seed} | {report.EvaluationsRun} eval(s) | {report.FeasibleCount} of {report.Candidates.Count} feasible"));

        foreach (var c in report.Candidates)
        {
            string rank = c.ParetoRank is { } r
                ? string.Create(CultureInfo.InvariantCulture, $"Pareto #{r}")
                : (c.Feasible ? "Dominated" : "Infeasible");
            string stations = string.Join(" / ", c.Stations.Select(s => $"{s.StationLabel}:{s.ProfileId}"));
            sb.AppendLine($"  {rank} [{c.CandidateSlug}] {c.ArchetypeTitle} | {stations}");

            if (c.Feasible)
            {
                string vCrit = c.CriticalCavitationSpeedKn is { } vc
                    ? string.Create(CultureInfo.InvariantCulture, $"{vc:0.0} kn")
                    : "n/a";
                string defl = c.MaxDeflectionPercentSpan is { } d
                    ? string.Create(CultureInfo.InvariantCulture, $" | 1g tip deflection {d:0.00}% (sizing estimate)")
                    : "";
                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"    Drag {c.WeightedDragN:0.00} N [Ncrit 2: {c.WeightedDragNcrit2N:0.00} .. Ncrit 4: {c.WeightedDragNcrit4N:0.00}] | Eff {c.EffectiveDragWithTrimN:0.00} N | Vcrit {vCrit}{defl}"));
                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"    Screening proxies: roll damping {c.Proxies.RollDampingClp:0.000}, tip depth/chord {c.Proxies.TipSubmergence25DegOverChord:0.00}, peak -Cp {c.Proxies.MaxSuctionNegCpAlpha0To6:0.00}"));
            }
            else
            {
                sb.AppendLine("    Did not pass Tier-2 screening guards.");
            }
        }

        var leader = report.Candidates.FirstOrDefault(c => c.Feasible);
        sb.AppendLine(leader is not null ? StudioCopy.WingPromoteNextHint(leader.CandidateSlug) : StudioCopy.WingGoalSeekNoFeasible);
        sb.Append(StudioCopy.WingTier2Disclosure);
        return sb.ToString();
    }

    private StudioCommandOutcome RecordWingRefusal(
        string rawCommand,
        string commandKind,
        string message,
        string refusalCode,
        string? repairCommand = null,
        string? repairLabel = null)
    {
        string clean = SanitizeUserText(message);
        AppendStreamEntry(
            "refusal",
            rawCommand,
            clean,
            repairCommand: repairCommand,
            repairLabel: repairLabel);
        OnStatusReported?.Invoke(new StatusReport(clean, ReportKind.Warning));
        var outcome = new StudioCommandOutcome(
            false,
            false,
            commandKind,
            clean,
            RefusalCode: refusalCode,
            RepairCommand: repairCommand,
            RepairLabel: repairLabel);
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private static string CleanWingReason(string? rawReason, string fallback)
    {
        if (string.IsNullOrWhiteSpace(rawReason))
            return fallback;
        string trimmed = rawReason.Trim();
        return StudioNarrativeBuilder.IsCopyClean(trimmed, out _) ? trimmed : fallback;
    }
}
