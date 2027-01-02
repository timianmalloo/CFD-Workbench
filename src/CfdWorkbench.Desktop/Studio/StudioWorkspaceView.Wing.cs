using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Desktop.Common;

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
    /// <summary>
    /// The compiled brief, or null when the words or the document of the brief are newer than it. Everything that computes, sends or
    /// shows a brief asks here, so no older value can win over a newer one.
    /// </summary>
    private WingDesignBrief? activeWingBrief
    {
        get => compiledFrom == BriefDocumentHash() ? compiledWingBrief : null;
        set => (compiledWingBrief, compiledFrom) = (value, BriefDocumentHash());
    }
    private WingBriefRequest? activeWingRequest
    {
        get => compiledFrom == BriefDocumentHash() ? compiledWingRequest : null;
        set => (compiledWingRequest, compiledFrom) = (value, BriefDocumentHash());
    }
    private WingDesignBrief? compiledWingBrief;
    private WingBriefRequest? compiledWingRequest;
    private string? compiledFrom;
    private (FoilReq2Document Document, string Hash)? hashedBrief;

    /// <summary>A brief was compiled, and the words or the document changed since.</summary>
    private bool BriefIsOlder => compiledWingBrief is not null && activeWingBrief is null;

    /// <summary>
    /// The compiled brief for a reader that only shows a point: the Live GPU view, the local flow, the offered answers of a solve.
    /// Without one, or when it is older than the words, the brief that stands is compiled for that reader, so no preset stands in for it:
    /// the flags of a reopened project with its words, else the words alone.
    /// </summary>
    private WingDesignBrief? StandingWingBrief
    {
        get
        {
            if (activeWingBrief is { } compiled || (activeWingRequest is null && string.IsNullOrWhiteSpace(activeUserRawBriefPrompt))) return activeWingBrief;
            if (OpenWaterQuestion is not null) return null;
            var key = (activeUserRawBriefPrompt, BriefDocumentHash(), activeWingRequest);
            if (standingFor != key)
            {
                standingFor = key;
                try { standingWingBrief = WingBriefCompiler.Compile(activeWingRequest ?? BuildWingBriefRequest(new StudioWingBriefArgs(), StandingBrief(), activeFoilReq, activeUserRawBriefPrompt, applyDefaultMassWhenMissing: true)); }
                catch (ContractError) { standingWingBrief = null; }
            }
            return standingWingBrief;
        }
    }
    private WingDesignBrief? standingWingBrief;
    private (string? Words, string? Document, WingBriefRequest? Typed) standingFor;

    /// <summary>Why a command of the recipe or the council waits for a brief.</summary>
    private string NoBriefFor(string command, string never) => OpenWaterQuestion ?? (BriefIsOlder ? StudioCopy.WingBriefIsOlder(command) : never);

    /// <summary>The document of the brief with the typed flags over it: what a surface shows and judges by. The words and a new reading start from <see cref="activeFoilReq"/>.</summary>
    private FoilReq2Document? BriefAsTyped
    {
        get
        {
            if (activeFoilReq is not { } document || activeWingRequest is not { Typed: { } typed } request) return activeFoilReq;
            if (typedBrief is not { } known || !ReferenceEquals(known.Of, document) || !ReferenceEquals(known.Request, request))
                typedBrief = known = (document, request, TypedBrief.Over(document, typed));
            return known.Brief;
        }
    }
    private (FoilReq2Document Of, WingBriefRequest Request, FoilReq2Document Brief)? typedBrief;

    private string? BriefDocumentHash()
    {
        if (activeFoilReq is not { } document) return null;
        if (hashedBrief is not { } known || !ReferenceEquals(known.Document, document))
            hashedBrief = known = (document, FoilReq2Serializer.ComputeContentHash(document));
        return known.Hash;
    }
    private SurfaceView? reviewSurface;   // a candidate shown for review only, until the next command or edit
    private string? activeUserRawBriefPrompt;
    internal string? BriefWords => activeUserRawBriefPrompt;
    // A brief that was refused for its water while no brief was accepted. It keeps a default from standing in for that water.
    private (AuthoringSession? Session, string Text)? refusedBrief;
    private bool applyingInfeasibleGrillAdjustment;
    private double? pendingGrillWashoutDeg;
    private double? pendingGrillRootTcPercent;
    private WingStrategyReport? activeWingStrategy;
    private WingGoalSeekReport? activeWingGoalSeek;
    private WingCouncilReport? activeWingCouncil;
    private PendingCouncilRun? pendingCouncilConsent;
    private CouncilConsentCard? activeCouncilConsentCard;
    private CouncilConvergenceCard? activeCouncilConvergenceCard;
    private CancellationTokenSource? activeCouncilCts;
    private Task<StudioCommandOutcome>? activeCouncilRunTask;
    private const string LocalScreening = "Local screening · no API key used";
    private sealed record WingSource(AuthoringSession? Session, string? AcceptedId, string BriefBlake3, int Seed, string Command);
    private sealed record PendingCouncilRun(
        IMultiModelRigorCouncil Engine,
        CouncilBatchConsent Consent,
        WingDesignBrief Brief,
        string RawCommand,
        int Seed,
        IReadOnlyList<string> ExcludedSeats,
        WingDesignBrief? StandsOn,
        bool AutoPromoteWinner = false);
    private WingSource? wingSource;
    private WingCandidatePane? wingPane;
    private readonly CatalogEnvelopeEvaluator wingEnvelopeEvaluator = new();

    /// <summary>Session-scoped opt-in allowing subsequent <c>/wing</c> council runs in this Studio instance to start without repeating the consent stop.</summary>
    public bool IsCouncilSessionAutoApproveEnabled { get; set; }

    /// <summary>Injectable multi-model rigor council engine seam for Studio <c>/wing council</c>.</summary>
    public IMultiModelRigorCouncil? MultiModelRigorCouncil { get; set; }

    /// <summary>Most recently compiled operating-envelope brief in this Studio session.</summary>
    public WingDesignBrief? ActiveWingBrief => activeWingBrief;

    /// <summary>Most recently synthesized multi-section wing strategy report in this Studio session.</summary>
    public WingStrategyReport? ActiveWingStrategy => activeWingStrategy;

    /// <summary>Most recently completed multi-fidelity Tier-2 goal-seek report in this Studio session.</summary>
    public WingGoalSeekReport? ActiveWingGoalSeek => activeWingGoalSeek;

    /// <summary>Most recently completed multi-model rigor council report in this Studio session.</summary>
    public WingCouncilReport? ActiveWingCouncil => activeWingCouncil;

    /// <summary>True while a <c>/wing council</c> batch consent card is awaiting Approve or Not now.</summary>
    public bool IsCouncilConsentPending => pendingCouncilConsent is not null;

    /// <summary>True while a <c>/wing council</c> 4-stage execution is in flight.</summary>
    public bool IsCouncilRunning => activeCouncilCts is not null;

    /// <summary>Active council execution task if one was started from Approve.</summary>
    internal Task<StudioCommandOutcome>? ActiveCouncilRunTask => activeCouncilRunTask;

    /// <summary>Synchronous test seam called on the screening progress boundary after posting the UI update.</summary>
    internal Action<WingGoalSeekProgress>? OnWingGoalSeekProgress { get; set; }

    /// <summary>Internal seam for deterministic tamper-refusal tests.</summary>
    internal void ReplaceWingGoalSeekForTesting(WingGoalSeekReport? report)
    {
        activeWingBrief ??= report?.Brief;
        activeWingCouncil = null;
        SetWingReport(report, report == null ? null : wingSource ?? CaptureWingSource(report.Brief, report.Seed, "/wing goal-seek"));
    }

    /// <summary>Internal seam for deterministic council tamper-refusal tests.</summary>
    internal void ReplaceWingCouncilGoalSeekForTesting(WingGoalSeekReport report, WingCouncilReport councilReport)
    {
        activeWingBrief ??= report.Brief;
        activeWingCouncil = councilReport;
        SetWingReport(report, CaptureWingSource(report.Brief, report.Seed, "/wing council"));
    }

    private void HandleInfeasibleGrillAdjustment(
        InfeasibleGrillAdjustment adjustment,
        Action<InfeasibleGrillAdjustment>? baseCommit)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        if (TryRejectWhileStudioBusy(out _))
            return;

        if (!string.IsNullOrWhiteSpace(adjustment.CustomGoalsAndCriteriaText))
        {
            string rawCustom = adjustment.CustomGoalsAndCriteriaText.Trim();
            string withGoal = WithOtherGoal(activeUserRawBriefPrompt, rawCustom);
            var check = CheckBrief(rawCustom, activeFoilReq ?? DefaultFoilReq2.Value, combined: withGoal);
            if (check.Refusal is { } refusal)
            {
                RefuseBrief(rawCustom, refusal);
                return;
            }
            activeFoilReq ??= DefaultFoilReq2.Value;
            SetBriefWords(withGoal);
            if (check.Words is { } goal)
                AdoptRidingBrief(goal.Document);
            else
                PersistFoilReqVersion(activeFoilReq);

            string cleanCustom = SanitizeUserText(rawCustom);
            string turnPrompt = $"Other goal/criterion override: {cleanCustom}";
            AppendStreamEntry("brief", turnPrompt, adjustment.SummaryLine);
            PersistTurnToEnvelope("brief", turnPrompt, adjustment.SummaryLine, 0.0, mutatedGeometry: false);
            RecordDecision("grill.apply", "applied", turnPrompt, $"{turnPrompt} — {adjustment.SummaryLine}", null);
        }

        baseCommit?.Invoke(adjustment);
    }

    /// <summary>The one place that changes the designer's words. It stores them in the same step, so a reopened project holds the
    /// words that stood last and does not have to read them out of the transcript.</summary>
    /// <param name="show">False for `/wing brief`, whose receipt shows the reading itself.</param>
    private void SetBriefWords(string? words, bool show = true)
    {
        if (words == activeUserRawBriefPrompt && activeWingRequest is null && activeWingBrief is null) return;
        activeUserRawBriefPrompt = words;
        // The compiled brief and an open consent are those of the older words.
        compiledFrom = "older words";
        wingPane?.SetCurrent(false);
        CloseCouncilConsent(StudioCopy.CouncilConsentClosedReceipt);
        readingIsDue = show;
        if (!string.IsNullOrWhiteSpace(words))
            PersistTurnToEnvelope(StudioRecords.BriefWordsKind, words, "Words of the brief.", 0.0, mutatedGeometry: false);
    }

    private static string WithOtherGoal(string? words, string goal) => string.IsNullOrWhiteSpace(words)
        ? goal : $"{words}\n\n{WingRequestReader.LaterHeading}\n{goal}";

    private WingSource CaptureWingSource(WingDesignBrief brief, int seed, string command) =>
        new(controller?.ActiveSession, controller?.ActiveSession.CurrentAcceptedId, brief.BriefBlake3, seed, command);

    private bool WingIsCurrent() =>
        activeWingGoalSeek is { } report && wingSource is { } source &&
        ReferenceEquals(source.Session, controller?.ActiveSession) && source.AcceptedId == source.Session?.CurrentAcceptedId &&
        source.BriefBlake3 == activeWingBrief?.BriefBlake3 && source.BriefBlake3 == report.BriefBlake3 &&
        source.BriefBlake3 == report.Brief.BriefBlake3 && source.Seed == report.Seed;

    /// <summary>The wing of the table that is the open wing, for the brief that the table answers; null for any other wing or brief.</summary>
    private string? TakenFromTable() =>
        activeWingGoalSeek is { } report && report.BriefBlake3 == activeWingBrief?.BriefBlake3 && controller?.Inspection?.Authored.Binding.SurfaceHash is { } open
            ? report.Candidates.FirstOrDefault(c => c.Feasible && c.SurfaceHash == open)?.CandidateSlug : null;

    private void SetWingReport(WingGoalSeekReport? report, WingSource? source, CouncilConvergenceCard? card = null)
    {
        if (wingPane is { } old)
        {
            if (card == null)
                activeCouncilConvergenceCard?.SetCurrent(false);
            old.CancelPreview();
            if (old.Parent is Panel panel) panel.Children.Remove(old);
            wingPane = null;
        }
        if (report != null) report = WingShapeSteps.Judged(report);
        activeWingGoalSeek = report;
        wingSource = source;
        if (report == null || source == null) return;

        var pane = new WingCandidatePane(report, PreviewWingAsync, DisplayUnits, WingLoad());
        wingPane = pane;
        pane.Promote.Click += async (_, _) =>
        {
            if (pane.Selected is { Feasible: true } selected && ReferenceEquals(pane, wingPane))
            {
                // This button names the speed that is not met, so it answers for it. The typed command does not (Ruling 426 D1).
                promotedAlthough = selected.CandidateId;
                try { await ExecuteUiSecondaryCommandAsync($"/wing promote {selected.CandidateSlug}"); }
                finally { promotedAlthough = null; }
            }
        };
        pane.Rerun.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync(source.Command);
        BindWingActions(report, source, pane, card);
        WatchWingRevision(pane, () => pane.SetCurrent(ReferenceEquals(wingPane, pane) && WingIsCurrent(), ReferenceEquals(wingPane, pane) ? TakenFromTable() : null));
        if (StreamItemsPanel.Children.LastOrDefault() is StackPanel receipt) receipt.Children.Add(pane);
        else CliBufferStack.Children.Insert(CliBufferStack.Children.IndexOf(StreamItemsPanel) + 1, pane);
    }

    private void BindWingActions(WingGoalSeekReport report, WingSource source, WingCandidatePane pane, CouncilConvergenceCard? card)
    {
        var actions = new List<AiNextActionItem>();
        string? diagnosis = null;
        bool Current()
        {
            if (TryRejectWhileStudioBusy(out _)) return false;
            if (ReferenceEquals(wingPane, pane) && WingIsCurrent()) return true;
            RecordWingRefusal(source.Command, "wing-promote", "The brief or wing changed. Rerun screening before loading geometry.", "WING-STALE");
            return false;
        }
        // A native design review never leads into the recipe workflow, whatever its state: only the same request is offered again.
        if (report.TerminationReason is "cancelled" or "stopped-oversize" or "stopped-stale" or "stopped-refusal" or "consent-mismatch"
            or "source-failed" or "source-partial" or "source-complete")
        {
            actions.Add(new("Review request", "Stage the previous command without sending it", () => StageCommand(source.Command)));
        }
        else if (report.Candidates.Any(c => c.Feasible))
        {
            actions.Add(new("Promote selected wing", "Apply the selected feasible row as one revision (Ctrl+Z to undo)", async () =>
            {
                if (Current() && pane.Selected is { } selected)
                    await ExecuteUiSecondaryCommandAsync($"/wing promote {selected.CandidateSlug}");
            }, true));
        }
        else
        {
            // Rank measured gaps first. Use normalized guard shortfalls when no council rows exist.
            var gaps = card?.Projection.AllCandidates.ToDictionary(c => c.Slug, c => c.Gap);
            var closest = report.Candidates
                .OrderBy(c => gaps?.GetValueOrDefault(c.CandidateSlug, double.PositiveInfinity) ?? OfflineGap(c))
                .ThenBy(c => !(c.WeightedDragN > 0))
                .ThenBy(c => c.GuardVerdict.Failures.Count)
                .ThenByDescending(c => c.GuardVerdict.MinAnalysisConfidence)
                .FirstOrDefault(c => TryVerifyWingCandidateForPromotion(c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash,
                    out _, out _, out _, out _));
            diagnosis = "Closest candidate — review constraint gap. " + (closest == null
                ? StudioCopy.WingNoCandidateToShow
                : $"{closest.CandidateSlug} · {WingGuardReason(closest)}");
            // FR-205: looking is not accepting. The preview touches no revision, and a seed waits in the command line for Enter.
            actions.Add(closest is null
                ? new(StudioCopy.WingStageSeedLabel, StudioCopy.VerdictActionStageTip,
                    () => StageCommand(StudioBriefExtractor.BuildSeedCommand(activeFoilReq ?? DefaultFoilReq2.Value, acknowledgeFlagged: true)), true)
                : new("Load closest candidate into 3D view", "Load geometry for review only. The failed checks still apply.",
                    () => { if (Current()) ShowCandidateForReview(closest); }, true));
            var b = report.Brief;
            double relaxedCm2 = Math.Min(20000, b.TargetAreaM2 * 1e4 * 1.12);
            string speeds = string.Join(",", b.OperatingTargets.Select(t => t.SpeedKn.ToString("0.##", CultureInfo.InvariantCulture)));
            double floor = Math.Max(b.TeFloorMm, WingBriefCompiler.StandardTeFloorMm);
            string relaxed = FormattableString.Invariant($"/wing run --discipline {b.Discipline} --load-n {b.LoadN:0.###}") +
                FormattableString.Invariant($" --area-cm2 {relaxedCm2:0.#} --max-span-m {b.MaxSpanM:0.####} --depth-m {b.DepthM:0.###}") +
                FormattableString.Invariant($" --taper {b.EstimatedTaper:0.###} --te-floor-mm {floor:0.###} --speeds-kn {speeds}");
            if (b.FuselageLengthMm is { } length)
                relaxed += FormattableString.Invariant($" --fuselage-mm {length:0.##}");
            actions.Add(new("Re-run with suggested feasible envelope", "Stage a trial with 12% more area. Review the command before submitting.",
                () => StageCommand(relaxed)));
        }
        actions.Add(new("Review parameter tradeoffs…", "Check this candidate and adjust its design limits",
            () => { if (Current()) OpenWalkthrough(); }));
        actions.Add(SetupAction);
        actions.Add(CadAction);
        pane.NextActions.BindActions(actions, diagnosis);
        card?.NextActions.BindActions(actions, diagnosis);
    }

    private static double OfflineGap(WingGoalSeekCandidateResult candidate)
    {
        if (!(candidate.WeightedDragN > 0)) return double.PositiveInfinity;
        var guard = candidate.GuardVerdict;
        double gap = Math.Max(0, 1 - guard.MinAnalysisConfidence / ExploitationGuard.ConfidenceFailThreshold)
            + Math.Max(0, guard.NcritSpreadPct / ExploitationGuard.MaxNcritSpreadPct - 1)
            + Math.Max(0, -guard.OuterPanelClAtVMax);
        return double.IsFinite(gap) ? gap : double.PositiveInfinity;
    }

    // Observe outside edits only while this receipt is mounted. Commands always recheck the session directly.
    private void WatchWingRevision(Control control, Action refresh)
    {
        var owner = controller;
        bool subscribed = false;
        void Attach()
        {
            if (!subscribed && owner != null)
            {
                owner.Changed += refresh;
                subscribed = true;
            }
            refresh();
        }
        void Detach()
        {
            if (subscribed && owner != null)
            {
                owner.Changed -= refresh;
                subscribed = false;
            }
        }
        control.AttachedToVisualTree += (_, _) => Attach();
        control.DetachedFromVisualTree += (_, _) => Detach();
        if (Avalonia.VisualTree.VisualExtensions.IsAttachedToVisualTree(control))
            Attach();
        else
            refresh();
    }

    private async Task<StudioCommandOutcome> ExecuteWingSlashCommandAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        return wing.Subcommand switch
        {
            "help" => ExecuteWingHelp(rawCommand, sw),
            "run" => await ExecuteWingEndToEndLoopAsync(wing, rawCommand, sw),
            "brief" => ExecuteWingBrief(wing, rawCommand, sw),
            "strategize" => await ExecuteWingStrategizeAsync(wing, rawCommand, sw),
            "council" => await ExecuteWingCouncilAsync(wing, rawCommand, sw),
            "council-stop" => ExecuteWingCouncilStop(rawCommand, sw),
            "goal-seek" => await ExecuteWingGoalSeekAsync(wing, rawCommand, sw),
            "promote" => await ExecuteWingPromoteAsync(wing, rawCommand, sw),
            _ => RecordWingRefusal(rawCommand, "wing", StudioCopy.WingHelpText, StudioSlashCommandParser.SyntaxErrorCode)
        };
    }

    private async Task<bool> HasReadyCouncilQuorumAsync()
    {
        if (controller?.Assistant is not { } hub)
            return false;
        // A damaged record of requests is not "no model": the council refuses and says where, and a local run in its place would hide that.
        AssistantProviderKind[] keyed = [.. Enum.GetValues<AssistantProviderKind>().Where(hub.Credentials.HasKey)];
        if (keyed.Length >= 2 && await hub.SettingsStore.CountDailyRequestsUtcAsync(keyed[0], DateOnly.FromDateTime(DateTime.UtcNow)) == int.MaxValue)
            return true;
        var (eligible, _, _) = await ResolveEligibleCouncilSeatsAsync(hub);
        return eligible.Count >= 2 && ResolveCouncilEngine() is not null;
    }

    private async Task<(List<CouncilSeatSpec> Eligible, List<string> ExcludedSummaries, AssistantProviderKind PreferredCoordinator)>
        ResolveEligibleCouncilSeatsAsync(AssistantRuntimeHub hub)
    {
        var (eligible, excluded, coord, _) = await ResolveAllCouncilSeatOptionsAsync(hub);
        return (eligible, excluded, coord);
    }

    private async Task<(
        List<CouncilSeatSpec> InitialEligible,
        List<string> ExcludedSummaries,
        AssistantProviderKind PreferredCoordinator,
        List<CouncilInSituSeatOption> AllOptions)>
        ResolveAllCouncilSeatOptionsAsync(AssistantRuntimeHub hub)
    {
        var settings = hub.CurrentSettings;
        var allProviders = new[]
        {
            AssistantProviderKind.Anthropic,
            AssistantProviderKind.OpenAiCompatible,
            AssistantProviderKind.GoogleGemini,
            AssistantProviderKind.XaiGrok
        };

        var rosterSet = settings.CouncilRoster.Count >= 2
            ? settings.CouncilRoster.ToHashSet()
            : settings.Providers.Where(p => p.Enabled).Select(p => p.ProviderKind).ToHashSet();

        AssistantProviderKind preferredCoordinator = settings.CoordinatorProvider
            ?? (settings.CouncilRoster.Count > 0 ? settings.CouncilRoster[0] : AssistantProviderKind.Anthropic);

        var allEligible = new List<CouncilSeatSpec>();
        var excludedSummaries = new List<string>();
        var options = new List<CouncilInSituSeatOption>(allProviders.Length);

        foreach (var kind in allProviders)
        {
            string providerLabel = AssistantCopy.ProviderDisplayName(kind);
            var profile = settings.Providers.FirstOrDefault(p => p.ProviderKind == kind);
            if (!hub.Credentials.HasKey(kind))
            {
                if (rosterSet.Contains(kind) || profile?.Enabled == true)
                    excludedSummaries.Add($"{providerLabel}: No key stored");
                options.Add(new CouncilInSituSeatOption(kind, providerLabel, null, false, "No key stored"));
                continue;
            }

            int used;
            try { used = await hub.SettingsStore.CountOrRefuseAsync(kind, DateOnly.FromDateTime(DateTime.UtcNow)); }
            catch (ContractError e)
            {
                string why = e.Reason ?? e.Code;
                if (!excludedSummaries.Contains(why)) excludedSummaries.Add(why);
                options.Add(new CouncilInSituSeatOption(kind, providerLabel, null, false, why));
                continue;
            }
            int minNeed = kind == preferredCoordinator ? 8 : 6;
            if (profile is not null && used + minNeed > profile.DailyRequestCap)
            {
                string capMsg = StudioCopy.CouncilDailyCapReached(providerLabel, used, profile.DailyRequestCap, minNeed);
                excludedSummaries.Add(capMsg);
                options.Add(new CouncilInSituSeatOption(kind, providerLabel, null, false, "Daily limit reached"));
                continue;
            }

            // Allow in-situ activation of any keyed & evaluated provider even if its Settings toggle or roster box was previously off!
            var candidateSettings = profile is { Enabled: false }
                ? settings with
                {
                    Providers = settings.Providers
                        .Select(p => p.ProviderKind == kind ? p with { Enabled = true } : p)
                        .ToArray()
                }
                : settings;

            try
            {
                var spec = CouncilSeatSpec.Resolve(candidateSettings, kind, used);
                allEligible.Add(spec);
                options.Add(new CouncilInSituSeatOption(kind, providerLabel, spec, rosterSet.Contains(kind)));
            }
            catch (ContractError ex)
            {
                string reason = ex.Code switch
                {
                    FrontierModelId.Refusal => AssistantCopy.NonFrontierModelRefusal(profile?.FrontierModelId ?? ""),
                    "ASSISTANT-UNEVALUATED" => StudioCopy.CouncilSeatUnevaluated,
                    "ASSISTANT-PROVIDER-DISABLED" => "Provider is disabled",
                    _ => CleanWingReason(ex.Reason, StudioCopy.CouncilSeatUnevaluated)
                };
                if (rosterSet.Contains(kind) || profile?.Enabled == true)
                    excludedSummaries.Add($"{providerLabel}: {reason}");
                options.Add(new CouncilInSituSeatOption(kind, providerLabel, null, false, reason));
            }
        }

        // If fewer than 2 roster-checked models are eligible, but >= 2 evaluated models exist overall, pre-select all eligible models!
        var initialSelected = options
            .Where(o => o.EligibleSpec is not null && o.InitiallySelected)
            .Select(o => o.EligibleSpec!)
            .ToList();
        if (initialSelected.Count < 2 && allEligible.Count >= 2)
        {
            initialSelected = allEligible.ToList();
            options = options
                .Select(o => o.EligibleSpec is not null ? o with { InitiallySelected = true } : o)
                .ToList();
        }

        return (initialSelected, excludedSummaries, preferredCoordinator, options);
    }

    /// <summary>
    /// Default end-to-end wing-brief workflow: compiles the brief immediately, then runs the full Multi-Model Design Council
    /// (when &gt;= 2 evaluated seats are ready) or offline strategize -&gt; Tier-2 goal-seek, and auto-promotes the top feasible
    /// candidate into the active 3D Studio wing as one Undoable revision.
    /// </summary>
    private async Task<StudioCommandOutcome> ExecuteWingEndToEndLoopAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        var briefOutcome = ExecuteWingBrief(wing, rawCommand, sw);
        if (!briefOutcome.Succeeded)
            return briefOutcome;

        // Designer text always goes to the council, which refuses by name when it cannot run. The local loop below is for a
        // brief of numbers, or for the person's own structured-only choice (Ruling 413 D7).
        if (CouncilModes.For(activeWingBrief!, wing.StructuredOnly) == CouncilMode.NativeSource || await HasReadyCouncilQuorumAsync())
            return await ExecuteWingCouncilCoreAsync(wing, rawCommand, sw, autoPromoteWinner: true);

        var stratOutcome = await ExecuteWingStrategizeAsync(wing, rawCommand, sw);
        if (!stratOutcome.Succeeded)
            return stratOutcome;

        var gsOutcome = await ExecuteWingGoalSeekAsync(wing, rawCommand, sw);
        if (!gsOutcome.Succeeded || activeWingGoalSeek is not { } gsReport)
            return gsOutcome;

        // Without a first place nothing is chosen for the person.
        var winner = gsReport.Candidates.FirstOrDefault(c => c.Feasible && c.ParetoRank == 1);
        if (winner is null)
            return gsOutcome;
        if (BesideTheWords(gsReport, winner, activeWingBrief) is { } beside)
        {
            AppendStreamEntry("slash-command", rawCommand, beside);
            return gsOutcome with { ReceiptLine = gsOutcome.ReceiptLine + "\n" + beside };
        }

        string promoteCmd = $"/wing promote {winner.CandidateSlug}";
        return await ExecuteWingPromoteAsync(
            new StudioSlashCommand.Wing(promoteCmd, "promote", PromoteSlug: winner.CandidateSlug),
            promoteCmd,
            sw);
    }

    /// <summary>
    /// The words chose another offered wing than the first of the order, so a run chooses neither for the person. The line names both and how to
    /// take each. Null where the first of the order is the only choice.
    /// </summary>
    internal static string? BesideTheWords(WingGoalSeekReport report, WingGoalSeekCandidateResult winner, WingDesignBrief? brief)
    {
        Func<WingGoalSeekCandidateResult, bool>? asked = WingOutlineWords.AsksForShearedEllipse(brief?.RawUserPrompt) ? c => c.CandidateSlug == OfflineWingStrategist.ShearedEllipseSlug
            : WingArch.AsksForGull(brief?.RawUserPrompt) ? c => c.ArchFamily == ArchFamily.CrestedGull : null;
        return asked is not null && !asked(winner) && report.Candidates.FirstOrDefault(c => c.Feasible && asked(c)) is { } chosen
            ? StudioCopy.WingRunBeside(chosen.CandidateSlug, winner.CandidateSlug) : null;
    }

    private StudioCommandOutcome ExecuteWingHelp(string rawCommand, Stopwatch sw)
    {
        string receipt = $"{LocalScreening}\n{StudioCopy.WingHelpText}\nStart a brief and add your load and speeds.";
        AppendStreamEntry("slash-command", rawCommand, receipt);
        if (StreamItemsPanel.Children.LastOrDefault() is StackPanel block)
        {
            var starters = new WrapPanel { Classes = { "toolbar-wrap" } };
            foreach (string discipline in new[] { "downwind", "surf", "wingfoil-freeride", "pump", "wingfoil-race" })
            {
                var starter = new Button { Content = discipline, Classes = { "cli-term-action" } };
                Describe(starter, $"Stage a {discipline} wing brief in the prompt");
                starter.Click += (_, _) => StageCommand($"/wing brief --discipline {discipline} ");
                starters.Children.Add(starter);
            }
            block.Children.Add(starters);
        }
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        var outcome = new StudioCommandOutcome(true, false, "wing-help", receipt);
        OnStatusReported?.Invoke(new StatusReport("Displayed /wing workflow commands."));
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    /// <summary>A run needs a rider and assumes one where the brief names none; `/wing brief` takes the load of the discipline.</summary>
    private static bool AssumesRider(StudioSlashCommand.Wing wing) => wing.Subcommand == "run";

    /// <summary>The request of a typed command: the one way for the command as it runs and for the same command in a reopened project.</summary>
    /// <param name="read">The words that it stands on, as they are read: its own, or the standing ones.</param>
    private WingBriefRequest RequestOf(StudioSlashCommand.Wing wing, StudioBriefExtractionResult? read) =>
        BuildWingBriefRequest(wing.Brief ?? new(), read, read?.Document ?? activeFoilReq, activeUserRawBriefPrompt, AssumesRider(wing));

    private StudioCommandOutcome ExecuteWingBrief(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw)
    {
        var args = wing.Brief ?? new StudioWingBriefArgs();
        WingBriefRequest request;
        WingDesignBrief compiled;
        StudioBriefExtractionResult? read;
        string? text = string.IsNullOrWhiteSpace(args.NaturalBriefText) ? null : args.NaturalBriefText;
        try
        {
            // Every check of the brief comes first. Nothing of the accepted one changes before the last has passed.
            if (text is not null)
            {
                if (WaterRefusal(text) is { } water) throw new ContractError("WING-BRIEF-INVALID", water);
                read = StudioBriefExtractor.ExtractFromPlainText(text, activeFoilReq);
                if (read.Unreadable is { } line) throw new ContractError("WING-BRIEF-INVALID", line);
            }
            else
            {
                if (refusedBrief is { } refused && activeUserRawBriefPrompt is null && ReferenceEquals(refused.Session, controller?.ActiveSession) &&
                    (StatesEveryValue(args) ? WaterRefusal(refused.Text) : CheckBrief(refused.Text, activeFoilReq, isBrief: true).Refusal) is { } still)
                    throw new ContractError("WING-BRIEF-INVALID", StudioCopy.WingBriefEarlierRefused(still));
                if (WaterRefusal(activeUserRawBriefPrompt) is { } water) throw new ContractError("WING-BRIEF-INVALID", water);
                read = StandingBrief();
            }
            if (WaterRefusal(null, read?.Document.Water ?? activeFoilReq?.Water) is { } stored)
                throw new ContractError("WING-BRIEF-INVALID", stored);
            request = RequestOf(wing, read);
            if (applyingInfeasibleGrillAdjustment)
                request = request with { TargetWashoutDeg = pendingGrillWashoutDeg, TargetRootThicknessPercent = pendingGrillRootTcPercent };
            compiled = WingBriefCompiler.Compile(request);
        }
        catch (ContractError ex)
        {
            string cleanReason = CleanWingReason(ex.Reason, StudioCopy.WingBriefBoundsReason);
            if (text is not null) RememberRefusedBrief(text);
            return RecordWingRefusal(rawCommand, "wing-brief", StudioCopy.WingBriefRefused(cleanReason), ex.Code, ownWords: text is null ? "" : RestOf(text));
        }

        refusedBrief = null;
        if (text is not null && read is { MatchedAnyField: true })
            AdoptRidingBrief(read.Document);
        else if (activeFoilReq is not null && controller?.ActiveSession.ReadStudioSession()?.FoilReqs.Count is not > 0)
            PersistFoilReqVersion(activeFoilReq);
        if (text is not null) SetBriefWords(text, show: false);
        else CloseCouncilConsent(StudioCopy.CouncilConsentClosedReceipt);
        if (args.DefaultWater) acceptedWaterFor = activeUserRawBriefPrompt;
        string[] stated = read?.Request is { } numbers ? [.. StatedLines(numbers, args, request, compiled, request.RawUserPrompt), .. AssumedDiscipline(request.RawUserPrompt, args, compiled), .. KeptFromDocument(numbers, args, read.Document),
            .. AssumesRider(wing) && WeightIsAssumed(args) ? new[] { StudioCopy.WingBriefAssumed("weight", WeightText(compiled)) } : []] : [];
        if (OpenWaterQuestion is { } question)
        {
            // The rest stands and is read back. Nothing is computed before the person answers (Ruling 426 D2).
            activeWingBrief = null;
            activeWingRequest = null;
            SetWingReport(null, null);
            return RecordWingRefusal(rawCommand, "wing-brief", StudioCopy.WingBriefReadBack, "WING-WATER-QUESTION", ownWords: "\n" + string.Join("\n", stated.Append(question)),
                repairCommand: "/wing brief --default-water", repairLabel: StudioCopy.WingWaterDefault(OperatingPoints.DefaultTemperatureC));
        }
        activeWingRequest = request;
        activeWingBrief = compiled;
        _ = WorkOutVerdictAsync();
        activeWingStrategy = null;
        activeWingCouncil = null;
        SetWingReport(null, null);

        string receipt = FormatWingBriefReceipt(compiled, args.SpeedsKn is null ? [.. SpeedsFor(read).Where(s => !s.Stated).Select(s => s.SpeedKn)] : [],
            stated);
        string shortHash = compiled.BriefBlake3.Length >= 8 ? compiled.BriefBlake3[..8] : compiled.BriefBlake3;
        AppendStreamEntry("slash-command", rawCommand, receipt, $"brief \u00B7 {shortHash}");
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        RecordDecision("wing-brief", "completed", rawCommand, receipt, sw.Elapsed.TotalMilliseconds);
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
                NoBriefFor("/wing strategize", StudioCopy.WingNoBriefYet),
                "WING-PREREQ-BRIEF",
                repairCommand: "/wing brief",
                repairLabel: "Run /wing brief");
        }

        if (CouncilModes.For(brief, wing.StructuredOnly) == CouncilMode.NativeSource)
            return RefuseRecipeForWords(rawCommand, "wing-strategize", rawCommand.Trim() + " --structured-only", []);

        int candidates = wing.Candidates ?? 3;
        int stations = wing.Stations ?? 3;
        int seed = wing.RngSeed ?? 42;

        using var busyCts = new CancellationTokenSource();
        activeBusyCts = busyCts;
        StartStudioBusy(
            StudioCopy.WingBusyStrategizeHeader,
            $"{LocalScreening}\n{StudioCopy.WingBusyStrategizePhase}",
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
        activeWingCouncil = null;
        SetWingReport(null, null);

        string receipt = $"{LocalScreening}\n{FormatWingStrategyReceipt(report)}";
        string shortHash = report.StrategyBlake3.Length >= 8 ? report.StrategyBlake3[..8] : report.StrategyBlake3;
        AppendStreamEntry("slash-command", rawCommand, receipt, $"strategy \u00B7 {shortHash}");
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        RecordDecision("wing-strategize", "completed", rawCommand, receipt, sw.Elapsed.TotalMilliseconds);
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
                NoBriefFor("/wing strategize", StudioCopy.WingNoBriefYet),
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
        var source = CaptureWingSource(brief, seed, rawCommand);
        int budget = targetCandidates;   // each recipe is measured once (Ruling 440)
        var completed = new List<WingTrial>();

        using var busyCts = new CancellationTokenSource();
        activeBusyCts = busyCts;
        object? previousCancel = StudioBusyCancelButton.Content;
        string? previousName = AutomationProperties.GetName(StudioBusyCancelButton);
        StudioBusyCancelButton.Content = "Stop";
        AutomationProperties.SetName(StudioBusyCancelButton, "Stop local screening");
        StartStudioBusy(
            StudioCopy.WingBusyGoalSeekHeader,
            $"{LocalScreening}\nPreparing · 0 / {budget} evaluations. {StudioCopy.WingBusyGoalSeekPhase(targetCandidates)}",
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: busyCts);
        StudioBusyProgressBar.IsIndeterminate = false;
        StudioBusyProgressBar.Value = 0;

        void Progress(WingGoalSeekProgress tick)
        {
            // Serialized by the search, read only after all workers exit, even on cancellation.
            if (tick.Evaluation is { } trial) completed.Add(trial);
            Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(activeBusyCts, busyCts) || busyCts.IsCancellationRequested) return;
                string phase = $"{LocalScreening}\nTier {tick.Tier} · {tick.Completed} / {tick.Budget} evaluations";
                UpdateStudioBusyPhase(StudioCopy.WingBusyGoalSeekHeader, phase, null, null, false, true);
                StudioBusyProgressBar.Value = 100.0 * tick.Completed / tick.Budget;
                OnStatusReported?.Invoke(new StatusReport(phase));
            });
            OnWingGoalSeekProgress?.Invoke(tick);
        }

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
                    LaminateId: laminateId) { OfferWithUnmetSpeed = true };
                return seeker.Run(req, busyCts.Token, Progress);
            }, busyCts.Token);
            busyCts.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException)
        {
            var partial = new StringBuilder(LocalScreening).AppendLine()
                .AppendLine(FormattableString.Invariant($"Stopped · {completed.Count} / {budget} evaluations · {sw.Elapsed.TotalSeconds:0.0} s · seed {seed}"))
                .AppendLine("Partial results only · read-only. The wing is unchanged.");
            foreach (var trial in completed)
                partial.AppendLine($"{trial.CandidateSlug} #{trial.Number} · " + (trial.WeightedDragN is { } drag
                    ? ForceText(drag)
                    : WingUserText(trial.RefusalReason, "Screening failed.")));
            if (activeWingGoalSeek != null) partial.Append("The previous complete report remains active for /wing promote.");
            return RecordWingRefusal(rawCommand, "wing-goal-seek", partial.ToString().TrimEnd(), "WING-CANCELLED",
                rawCommand, "Rerun screening");
        }
        catch (ContractError ex)
        {
            string cleanReason = CleanWingReason(ex.Reason, "Check brief speed points and goal-seek bounds.");
            return RecordWingRefusal(rawCommand, "wing-goal-seek", StudioCopy.WingExecutionRefused("goal-seek", cleanReason), ex.Code);
        }
        finally
        {
            StudioBusyCancelButton.Content = previousCancel;
            AutomationProperties.SetName(StudioBusyCancelButton, previousName);
            if (ReferenceEquals(activeBusyCts, busyCts))
                activeBusyCts = null;
            StopStudioBusy();
        }

        activeWingStrategy = effectiveStrategy;
        activeWingCouncil = null;

        string receipt = $"{LocalScreening}\n{FormatWingGoalSeekReceipt(report)}";
        string tag = string.Create(
            CultureInfo.InvariantCulture,
            $"goal-seek \u00B7 {report.FeasibleCount}/{report.Candidates.Count} feasible");
        AppendStreamEntry("slash-command", rawCommand, receipt, tag);
        SetWingReport(report, source);
        UpdateWalkthrough(report);
        // Submit returns to the tail. Reveal the decision above the station detail for this run only.
        Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(report, activeWingGoalSeek) && activeBusyOp == null && wingPane?.IsEffectivelyVisible == true)
                wingPane.RevealResults();
        }, DispatcherPriority.Background);
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        RecordDecision("wing-goal-seek", "completed", rawCommand, receipt, sw.Elapsed.TotalMilliseconds);
        var outcome = new StudioCommandOutcome(true, false, "wing-goal-seek", receipt);
        OnStatusReported?.Invoke(new StatusReport(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Completed wing goal-seek ({report.EvaluationsRun} evals, {report.FeasibleCount} feasible).")));
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    /// <summary>FR-205: shows a candidate that failed its checks in the 3D view. The open wing, its revisions and its results stay as they are.</summary>
    private void ShowCandidateForReview(WingGoalSeekCandidateResult candidate)
    {
        string command = $"Review constraint gap · {candidate.CandidateSlug}";
        if (!TryVerifyWingCandidateForPromotion(candidate.FoilDslBase64Chunks, candidate.SourceBlake3, candidate.SurfaceHash,
                out byte[]? bytes, out _, out string? code, out string? copy) || bytes is null)
        {
            RecordWingRefusal(command, "wing-review", copy ?? StudioCopy.WingPromoteGenericRefused, code ?? "WING-ARTIFACT-INVALID");
            return;
        }
        if (IsLiveGpuActive) StopLiveGpuFlow(restoreStaticPreview: false);
        reviewSurface = Placement.Surface(bytes, candidate.SurfaceHash, 0, CancellationToken.None, stations: 57, chordSamples: 81);
        FlowViewport.Bundle = null;
        FlowViewport.StiffnessGhost = null;
        FlowViewport.IsFlowStale = false;
        FlowViewport.CandidateSurface = reviewSurface;
        string receipt = StudioCopy.WingShownForReview(candidate.CandidateSlug, WingGuardReason(candidate));
        AppendStreamEntry("slash-command", command, receipt);
        PersistTurnToEnvelope("slash-command", command, receipt, 0.0, mutatedGeometry: false);
        SetRightSurface(StudioRightSurface.Flow3D);
        OnStatusReported?.Invoke(new StatusReport(receipt));
    }

    /// <summary>Puts the open wing, or an empty view, back in the 3D view after a review.</summary>
    private void EndCandidateReview()
    {
        if (reviewSurface is null) return;
        reviewSurface = null;
        FlowViewport.Bundle ??= latestFlowBundle;
        FlowViewport.StiffnessGhost = latestLocalEval?.Stiffness;
        FlowViewport.CandidateSurface = controller?.Inspection?.Authored.Binding is { } own
            ? ResolveCandidateSurface(own.SourceHash, own.SurfaceHash ?? "", Math.Max(1, controller.CurrentRevisionOrdinal)) : null;
        RefreshAllSurfaces();
    }

    private Task<WingPreview> PreviewWingAsync(WingGoalSeekCandidateResult candidate, CancellationToken token)
    {
        if (!WingIsCurrent() || controller == null || activeWingGoalSeek is not { } report)
            return Task.FromResult(new WingPreview("Out of date. Rerun screening.", false, []));
        if (!candidate.Feasible)
            return Task.FromResult(new WingPreview(WingGuardReason(candidate), false, []));

        var snapshot = controller.Inspection == null ? null : controller.ActiveSession.Snapshot().Source;
        string revision = WingRevisionLabel();
        return Task.Run(() =>
        {
            if (!TryVerifyWingCandidateForPromotion(candidate.FoilDslBase64Chunks, candidate.SourceBlake3,
                candidate.SurfaceHash, out var bytes, out var parsed, out _, out var refusal) || bytes == null || parsed == null)
                return new WingPreview(refusal ?? StudioCopy.WingPromoteGenericRefused, false, []);

            token.ThrowIfCancellationRequested();
            bool identical = snapshot != null && snapshot.AsSpan().SequenceEqual(bytes);
            var before = snapshot == null ? null : WingEstimates.From(snapshot, "accepted", 0);
            var after = WingEstimates.From(bytes, "preview", 0);
            string delta = string.Join("\n", WingDelta(before, after).Select(r =>
                $"{r.Field}  {r.BeforeValue} → {r.AfterValue} {r.Unit}"));
            string action = identical ? "Already active. No change." : before == null
                ? "Promote opens a new wing." : $"Undo will restore {revision}.";
            string summary = $"{revision} → {candidate.SurfaceHash[..8]}\n{delta}\n{action}";
            try
            {
                var stations = new Tier1StationScreener().StationEvidence(report.Brief, parsed, token);
                return new WingPreview(summary, !identical, stations);
            }
            catch (ContractError ex)
            {
                return new WingPreview($"{summary}\n{CleanWingReason(ex.Reason, "Station screening unavailable.")}", !identical, []);
            }
        }, token);
    }

    private string WingRevisionLabel() => controller?.Inspection?.Authored.Binding.SurfaceHash is { Length: >= 8 } hash
        ? $"r{controller.CurrentRevisionOrdinal} ({hash[..8]})" : "No wing";

    private static IReadOnlyList<BeforeAfterDiffRow> WingDelta(WingEstimates? before, WingEstimates after)
    {
        static string Format(double? n) => n.HasValue && double.IsFinite(n.Value)
            ? n.Value.ToString("0.00", CultureInfo.InvariantCulture) : "—";
        static BeforeAfterDiffRow Row(string name, double? a, double b, string unit) =>
            new(name, Format(a), Format(b), unit, a == b ? GuidedDiffBadge.Preserved : GuidedDiffBadge.Derived);
        return [
            Row("Span", before?.OverallSpanMeters * 1000, after.OverallSpanMeters * 1000, "mm"),
            Row("Area", before?.AreaSquareMeters * 10000, after.AreaSquareMeters * 10000, "cm²"),
            Row("Root chord", before?.RootChordMeters * 1000, after.RootChordMeters * 1000, "mm"),
            Row("Tip chord", before?.TipChordBeforeRoundingMeters * 1000, after.TipChordBeforeRoundingMeters * 1000, "mm"),
            Row("Aspect ratio", before?.AspectRatio, after.AspectRatio, "")
        ];
    }

    /// <summary>The wing whose button named the unmet speed, while that button works.</summary>
    private string? promotedAlthough;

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

        // A rejected evaluation can still carry the strategy's intact, certified bytes.
        if (IsNotDecided(candidate))
            return RecordWingRefusal(rawCommand, "wing-promote", WingGuardReason(candidate), NotDecidedCode,
                wingSource?.Command ?? "/wing council", "Re-run council");
        if (!candidate.Feasible)
            return RecordWingRefusal(rawCommand, "wing-promote",
                $"Infeasible wing. {WingGuardReason(candidate)} Choose a feasible row or revise the brief and rerun.",
                "WING-INFEASIBLE", "/wing goal-seek", "Rerun screening");

        // A missed constraint stays a reason against promotion (Ruling 428 D2).
        if (candidate.Misses == 2)
            return RecordWingRefusal(rawCommand, "wing-promote", string.Join("\n", SizeLines(candidate.FoilDslBase64Chunks, candidate.GaveWay, false, goalSeek.Brief.StatedLimits).Skip(1).Append(StudioCopy.WingPromoteOutside)), "WING-OUTSIDE-CONSTRAINT");
        if (UnmetSpeeds(candidate) is { Length: > 0 } unmet && promotedAlthough != candidate.CandidateId)
            return RecordWingRefusal(rawCommand, "wing-promote", StudioCopy.WingPromoteUnmet(string.Join(" and ", unmet.Select(N)) + " kn"), "WING-SPEED-NOT-MET");
        if (candidate.TipStrips is not null && promotedAlthough != candidate.CandidateId)
            return RecordWingRefusal(rawCommand, "wing-promote", StudioCopy.WingPromoteTipTyped, "WING-TIP-NOT-JUDGED");

        if (!WingIsCurrent())
            return RecordWingRefusal(rawCommand, "wing-promote",
                "Out of date. The source wing or brief changed. Rerun screening before promoting.",
                "WING-STALE", wingSource?.Command ?? "/wing goal-seek", "Rerun screening");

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
            string effectiveCopy = activeWingCouncil is not null &&
                string.Equals(refusalCode, "WING-ARTIFACT-TAMPERED", StringComparison.Ordinal)
                ? StudioCopy.CouncilPromoteTamperRefused
                : (refusalCopy ?? StudioCopy.WingPromoteGenericRefused);
            return RecordWingRefusal(
                rawCommand,
                "wing-promote",
                effectiveCopy,
                refusalCode ?? "WING-ARTIFACT-INVALID");
        }

        if (controller is null)
            return RecordWingRefusal(rawCommand, "wing-promote", StudioCopy.WingPromoteNoController, "DOC-EMPTY");

        string prior = WingRevisionLabel();
        string? committedId;
        if (controller.Inspection is null)
        {
            if (controller.IsAnalysis) controller.ToggleAnalysis();
            executingStudioMutation = true;
            try
            {
                await controller.OpenFoilInCurrentProjectAsync(verifiedBytes, candidate.CandidateSlug);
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
            if (activeFoilReq != null) PersistFoilReqVersion(activeFoilReq);
            _ = WorkOutVerdictAsync();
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

            string baseAcceptedId = wingSource?.AcceptedId
                ?? throw new InvalidOperationException("Accepted revision ID is unavailable.");
            string opId = Guid.NewGuid().ToString("D");
            var before = WingEstimates.From(activeBytes, "accepted", 0);
            var after = WingEstimates.From(verifiedBytes, "preview", 0);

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
                BeforeEstimates: before,
                AfterEstimates: after,
                ActiveHoldPolicy: null,
                HoldPolicyOptions: [],
                DiffRows: WingDelta(before, after),
                Disclosures: [],
                Operations: []);

            CommitOutcome commit;
            if (controller.IsAnalysis) controller.ToggleAnalysis();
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
        bool canRestore = wingSource?.AcceptedId != null && controller.CanUndo && committedId != null;
        string promoteReceipt = $"{WingRank(candidate)} · " + StudioCopy.WingPromoteSucceeded(
            candidate.CandidateSlug, revOrdinal, shortHash, canUndo: false);
        if (UnmetSpeeds(candidate) is { Length: > 0 } missed) promoteReceipt += StudioCopy.WingPromotedAlthough(And(missed) + " kn");
        if (candidate.TipStrips is { } swept) promoteReceipt += " " + StudioCopy.WingTipLine(swept);
        if (canRestore) promoteReceipt += $" Undo restores {prior}.";
        string hashTag = $"r{revOrdinal} \u00B7 {shortHash}";

        AppendStreamEntry("slash-command", rawCommand, promoteReceipt, hashTag);
        if (canRestore && StreamItemsPanel.Children.LastOrDefault() is StackPanel block)
        {
            var session = controller.ActiveSession;
            bool CanRestore() => ReferenceEquals(controller.ActiveSession, session) &&
                session.CurrentAcceptedId == committedId && controller.CanUndo;
            var undo = new Button { Name = "WingUndo", Content = $"Undo to {prior}", Classes = { "cli-term-action" } };
            Describe(undo, $"Restore {prior} (Ctrl+Z)");
            undo.Click += (_, _) => { if (CanRestore()) ExecuteUndo(); };
            WatchWingRevision(undo, () => undo.IsVisible = CanRestore());
            block.Children.Add(undo);
        }
        if (activeFoilReq is not null && controller.ActiveSession.ReadStudioSession()?.FoilReqs.Count is not > 0)
            PersistFoilReqVersion(activeFoilReq);
        RecordDecision("wing-promote", "promoted", rawCommand, promoteReceipt, sw.Elapsed.TotalMilliseconds, candidate);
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

    /// <param name="words">The words that the numbers come from: the new ones, or the standing ones for a brief by flags.</param>
    /// <param name="doc">The document that these words made.</param>
    private static WingBriefRequest BuildWingBriefRequest(StudioWingBriefArgs args, StudioBriefExtractionResult? words, FoilReq2Document? doc,
        string? standingWords, bool applyDefaultMassWhenMissing = false)
    {
        var extracted = words;
        string? rawUserPrompt;
        if (!string.IsNullOrWhiteSpace(args.NaturalBriefText))
        {
            rawUserPrompt = args.NaturalBriefText;
        }
        else
        {
            // The one rule for the designer's words (Ruling 413 D7): numbers change the numbers. Only new words replace the words,
            // and only the named structured-only choice sets them aside, for that one command.
            rawUserPrompt = standingWords;
        }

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
        if (!loadN.HasValue && !kitKg.HasValue && doc != null &&
            (doc.Rider.Find("kit") ?? doc.Rider.Find("foil_mass")) is { Tag.Kind: "@stated" } riderKit &&
            riderKit.Quantity.Value is >= 0.0 and <= 500.0)
        {
            kitKg = riderKit.Quantity.Value;
        }
        if (!loadN.HasValue && !massKg.HasValue && applyDefaultMassWhenMissing)
        {
            if (doc?.Rider.Find("mass") is { Quantity.Value: > 0.0 and <= 500.0 } fallbackMass)
                massKg = fallbackMass.Quantity.Value;
            else
                massKg = 85.0;
        }

        double? maxSpanM = args.MaxSpanM;
        if (!maxSpanM.HasValue && extracted is { MatchedAnyField: true } &&
            extracted.Document.FindConstraint("max_span") is { Tag.Kind: "@stated", Quantity: { } spQ })
        {
            // A strict limit leaves its own value out, so the plan stays 1 mm under it.
            maxSpanM = QuantityToMeters(spQ) - (IsStrict(extracted.Document.FindConstraint("max_span")) ? 0.001 : 0);
        }

        double? targetAreaM2 = args.TargetAreaM2;
        if (!targetAreaM2.HasValue && extracted is { MatchedAnyField: true } &&
            extracted.Document.FindConstraint("target_area") is { Tag.Kind: "@stated" or "@inferred", Quantity: { } arQ } plannedArea)
        {
            targetAreaM2 = QuantityToSquareMeters(arQ) + (IsStrict(plannedArea) ? plannedArea.Comparator == "<=" ? -1e-4 : 1e-4 : 0);
        }

        // A span typed as a flag stands as it is.
        if (args.MaxSpanM is null && targetAreaM2 is > 0 && extracted is { MatchedAnyField: true } && doc != null)
        {
            var bounds = doc.Envelope.Where(c => c is { Key: "target_ar", Tag.Kind: "@stated", Quantity: not null }).ToArray();
            double? min = bounds.FirstOrDefault(c => c.Comparator == ">=") is { } low ? low.Quantity!.Value + (IsStrict(low) ? 0.01 : 0) : null;
            double? max = bounds.FirstOrDefault(c => c.Comparator == "<=") is { } high ? high.Quantity!.Value - (IsStrict(high) ? 0.01 : 0) : null;
            double? target = min.HasValue && max.HasValue ? (min + max) / 2 : max ?? min ?? bounds.FirstOrDefault()?.Quantity?.Value;
            if (target is > 0)
            {
                double arSpan = Math.Sqrt(targetAreaM2.Value * target.Value);
                double span = Math.Min(maxSpanM ?? arSpan, arSpan);
                if (min.HasValue && span * span / targetAreaM2.Value < min.Value - 1e-9)
                    throw new ContractError("WING-BRIEF-INVALID", ConflictOf(extracted.Request) ?? "Span and area cannot reach the minimum aspect ratio. Increase span or reduce area.");
                maxSpanM = span;
            }
        }

        double? depthM = args.DepthM;
        if (!depthM.HasValue && extracted is { MatchedAnyField: true } &&
            extracted.Document.Water.DepthRef is { } dQ &&
            extracted.Document.Water.DepthRefTag?.Kind == "@stated")
        {
            depthM = QuantityToMeters(dQ);
        }

        IReadOnlyList<double> speedsKn = args.SpeedsKn ?? [.. SpeedsFor(words).Select(s => s.SpeedKn)];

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
            Taper: args.Taper ?? (extracted?.Document.FindConstraint("taper") is { Quantity: { } taper } tip ? taper.Value - (IsStrict(tip) ? 0.001 : 0) : null),
            RawUserPrompt: rawUserPrompt,
            Water: StatedWater(doc?.Water))
            { Typed = args, StatedSpeedsKn = args.SpeedsKn ?? [.. SpeedsFor(words).Where(s => s.Stated).Select(s => s.SpeedKn)], StatedSpeedRangeKn = args.SpeedsKn is null ? words?.Request?.SpeedRange : null, StatedCruiseRangeKn = args.SpeedsKn is null ? words?.Request?.CruiseRange : null,
                // A flag replaces the size that it names, and the aspect ratio that follows from it.
                StatedLimits = words?.Request?.Limits.Where(l => !(args.MaxSpanM is not null && l.Kind is WingLimitKind.Span or WingLimitKind.AspectRatio) &&
                    !(args.TargetAreaM2 is not null && l.Kind is WingLimitKind.Area or WingLimitKind.AspectRatio) && !(args.Taper is not null && l.Kind is WingLimitKind.TipChord or WingLimitKind.TipChordRatio)).ToArray() ?? [],
                StatedRounding = words?.Request?.Rounding, RequiredSpeedsKn = args.SpeedsKn is null ? words?.Request?.Speeds.Where(s => s.Required).Select(s => s.SpeedKn).ToArray() : null };
    }

    private static bool IsStrict(FoilReqConstraint? limit) => limit?.Tag.Rationale == StudioBriefExtractor.StrictLimit;

    private static bool IsStated(FoilReqTag? tag) => tag?.Kind == "@stated";

    /// <summary>
    /// FR-199: the water that the active brief states, from the water table. A value that is not stated is the default (salt, 15 °C).
    /// Null when nothing is stated, so the brief keeps its default water and its hash, and when the table does not hold the stated
    /// temperature. <see cref="WaterRefusal"/> refuses it at compilation so the project can still reopen.
    /// </summary>
    private static WaterRecord? StatedWater(FoilReqWater? water)
    {
        if (water is null || (!IsStated(water.KindTag) && !IsStated(water.TempTag))) return null;
        return StudioSolvePlan.TryWater(
            IsStated(water.KindTag) && water.Kind == "fresh" ? "ittc_freshwater" : "ittc_seawater",
            IsStated(water.TempTag) ? water.Temp : new FoilReqQty(OperatingPoints.DefaultTemperatureC, "C"));
    }

    /// <summary>
    /// The one gate for the water of a brief. Every text that can change the brief passes here before it is adopted. Gives the
    /// words of the refusal, or null. The stored water is checked too, because a reopened brief can have no prompt.
    /// </summary>
    internal static string? WaterRefusal(string? text, FoilReqWater? stored = null)
    {
        if (StudioBriefExtractor.ReadTemperature(text) is { Value: < 0 or > 50 } outside)
            return StudioCopy.WingWaterOutsideTable(outside);
        return IsStated(stored?.TempTag) && StudioSolvePlan.TryWater("ittc_seawater", stored!.Temp) is null
            ? StudioCopy.WingWaterOutsideTable(stored.Temp) : null;
    }

    private StudioCommandOutcome RefuseBrief(string text, string refusal) =>
        RecordWingRefusal(text, "wing-brief", StudioCopy.WingBriefRefused(refusal), "WING-BRIEF-INVALID", ownWords: RestOf(text));

    /// <summary>
    /// Load, speeds, span and area as flags: then nothing of a refused text is missing, and no default stands in for it. The water has
    /// no flag, so an unreadable water still stops the brief.
    /// </summary>
    private static bool StatesEveryValue(StudioWingBriefArgs args) =>
        (args.LoadN ?? args.MassKg) is not null && args.SpeedsKn is not null && args.MaxSpanM is not null && args.TargetAreaM2 is not null;

    /// <summary>An accepted brief stands after a refusal. With none, a later command must not compute the defaults in its place.</summary>
    private void RememberRefusedBrief(string text)
    {
        if (activeUserRawBriefPrompt is null && activeWingBrief is null)
            refusedBrief = (controller?.ActiveSession, text.Trim());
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

    /// <summary>
    /// The speeds of a brief: every stated one. With none in the words, the stated goals of the document, and then the preset.
    /// </summary>
    private static IReadOnlyList<WingRequestSpeed> SpeedsFor(StudioBriefExtractionResult? words)
    {
        // The document speaks only where the words hold no speed at all: a goal that was chosen from a list. A speed that the
        // reader left out stays out.
        if (words is { Request: { Speeds.Count: 0 } read } && read.Readings.All(q => q.UnitClass != "Speed"))
        {
            var doc = words.Document;
            var takeoff = doc.Objectives.FirstOrDefault(o => o.Key == "takeoff_speed" && o.Tag.Kind == "@stated")?.Quantity?.Value;
            var top = doc.Objectives.FirstOrDefault(o => o.Key == "top_speed" && o.Tag.Kind == "@stated")?.Quantity?.Value;
            if (takeoff is >= 5.0 and <= 20.0 && top is > 10.0 and <= 35.0 && top > takeoff + 2.0)
                return [new(takeoff.Value, true, null), new((takeoff.Value + top.Value) / 2, false, null), new(top.Value, true, null)];
        }
        return WingRequestSpeeds.Of(words?.Request);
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

    private string FormatWingBriefReceipt(WingDesignBrief brief, IReadOnlyList<double> added, IReadOnlyList<string> stated)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Wing brief | {brief.Discipline} | Load {ForceText(brief.LoadN)} | Depth {brief.DepthM:0.00} m | {StudioCopy.WingBriefWater(brief.Water, IsStated(activeFoilReq?.Water.KindTag), IsStated(activeFoilReq?.Water.TempTag))}"));
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Planform: span {brief.MaxSpanM * 1000.0:0} mm, area {brief.TargetAreaM2 * 1e4:0} cm2, AR {brief.AspectRatio:0.00}, root chord {brief.EstimatedRootChordM * 1e3:0.0} mm, tip chord {brief.EstimatedTipChordM * 1e3:0.0} mm."));
        sb.AppendLine(StudioCopy.WingTrailingEdgeAsked(brief.TeFloorMm));
        if (brief.FuselageLengthMm is { } fuseMm)
        {
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"Fuselage trim estimate: {fuseMm:0} mm (inferred)."));
        }

        if (brief.OperatingTargets[0].RequiredCl > 0.82)
            sb.AppendLine(StudioCopy.WingBriefHighLift);
        sb.AppendLine("Steady 1g cruise trim points");
        foreach (var t in brief.OperatingTargets)
        {
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  {KnotText(t.SpeedKn)} | q {t.DynamicPressurePa:0} Pa | sigma {t.CavitationNumberSigma:0.00} | CL {t.RequiredCl:0.000} | Re root {t.EstimatedReRoot / 1e5:0.00}e5, tip {t.EstimatedReTip / 1e5:0.00}e5 | {PointNotes(t, added)}"));
        }

        foreach (string line in stated) sb.AppendLine(line);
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
                $"  [{c.CandidateSlug}] {c.ArchetypeTitle} | {c.PlanformOutline}, {WingReportModels.ArchName(c.ArchFamily)} {c.ArchAngleDeg:0.#} deg | {stations}"));
            sb.AppendLine($"    {c.DesignSummary}");
            foreach (string line in SizeLines(c.FoilDslBase64Chunks, c.GaveWay, c.TipStaysSharp, report.Brief.StatedLimits)) sb.AppendLine("    " + line);
        }
        sb.Append(StudioCopy.WingStrategyDisclosure);
        return sb.ToString();
    }

    private string FormatWingGoalSeekReceipt(WingGoalSeekReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Wing goal-seek | {report.Brief.Discipline} | seed {report.Seed} | {report.EvaluationsRun} eval(s) | {report.FeasibleCount} of {report.Candidates.Count} feasible"));

        foreach (var c in report.Candidates)
        {
            string rank = WingRank(c);
            string stations = string.Join(" / ", c.Stations.Select(s => $"{s.StationLabel}:{s.ProfileId}"));
            sb.AppendLine($"  {rank} [{c.CandidateSlug}] {c.ArchetypeTitle} | {stations}");
            foreach (string line in WingLines(c, report.Brief.StatedLimits, WingLoad(), DisplayUnits)) sb.AppendLine("    " + line);

            if (c.Feasible)
            {
                string defl = c.MaxDeflectionPercentSpan is { } d
                    ? string.Create(CultureInfo.InvariantCulture, $" | 1g tip deflection {d:0.00}% (sizing estimate)")
                    : "";
                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"    Drag {ForceText(c.WeightedDragN)} [Ncrit 2: {ForceText(c.WeightedDragNcrit2N)} .. Ncrit 4: {ForceText(c.WeightedDragNcrit4N)}] | Eff {ForceText(c.EffectiveDragWithTrimN)}{defl}"));
                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"    {StudioCopy.WingRollDamping}{(TipsDroop(c) ? " " + StudioCopy.WingDroopRoll : "")}"));
                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"    Screening proxies: roll damping {c.Proxies.RollDampingClp:0.000}, tip depth/chord {c.Proxies.TipSubmergence25DegOverChord:0.00}, peak -Cp {c.Proxies.MaxSuctionNegCpAlpha0To6:0.00}"));
            }
            else
            {
                sb.AppendLine($"    {WingGuardReason(c)}");
            }
        }

        sb.AppendLine(StudioCopy.WingRecipesMeasured);
        if (report.FeasibleCount > 0) sb.AppendLine(StudioCopy.WingGridUncertainty);
        if (report.Candidates.Any(c => c.SmallestMargin is not null)) sb.AppendLine(StudioCopy.WingScreenScope(N(report.Brief.DepthM)));
        if (report.FeasibleCount > 1) sb.AppendLine(StudioCopy.WingOrder);
        var leader = report.Candidates.FirstOrDefault(c => c is { Feasible: true, TakesPartInTheOrder: true, RankedByEarlierRule: false } && c.Misses < 2 && UnmetSpeeds(c).Length == 0);
        sb.AppendLine(leader is not null ? BesideTheWords(report, leader, report.Brief) ?? StudioCopy.WingPromoteNextHint(leader.CandidateSlug) : report.Candidates.Any(c => c.Feasible) ? StudioCopy.WingAllUnmet : StudioCopy.WingGoalSeekNoFeasible);
        sb.Append(StudioCopy.WingTier2Disclosure);
        return sb.ToString();
    }

    /// <summary>The size of a wing as it is built, and each stated value that this outline cannot hold.</summary>
    /// <summary>All that a wing says of itself beside its drag: its built size, what it misses, and its speeds.</summary>
    internal static IEnumerable<string> WingLines(WingGoalSeekCandidateResult wing, IReadOnlyList<WingLimit>? limits, StudioLocalLoad? load = null, UnitPreferences? units = null) => ((string[])(wing.PlanformOutline == PlanformOutline.ShearedEllipse || wing.ArchFamily == ArchFamily.CrestedGull ? [StudioCopy.WingYourWords, .. wing.TipStrips is null ? Array.Empty<string>() : [StudioCopy.WingWhyNotRanked]] : [])).Concat(SizeLines(wing.FoilDslBase64Chunks, wing.GaveWay, wing.TipStaysSharp, limits)).Concat(SpeedLines(wing, limits, load, units));

    /// <summary>The sizes of the bytes of a wing. Bytes that are no wing have no sizes; the preview names their fault.</summary>
    private static WingEstimates? SizeOf(IReadOnlyList<string> chunks)
    {
        try { return WingEstimates.From(Convert.FromBase64String(string.Concat(chunks)), "recipe", 0); }
        catch (Exception ex) when (ex is FormatException or ContractError) { return null; }
    }

    private static (string Leading, string Trailing)? CornersOf(IReadOnlyList<string> chunks)
    {
        try
        {
            return TipCornerState.Of(Convert.FromBase64String(string.Concat(chunks))) is { } c && (c.LeadingRadiusMeters > 0 || c.TrailingRadiusMeters > 0)
                ? (Mm(c.LeadingRadiusMeters), Mm(c.TrailingRadiusMeters)) : null;
        }
        catch (Exception ex) when (ex is FormatException or ContractError) { return null; }

        static string Mm(double? metres) => ((metres ?? 0) * 1000).ToString("0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>The thickness of the wing at its outermost end in millimetres when a finish by hand is due, else null.</summary>
    private static double? TipEndMm(IReadOnlyList<string> chunks)
    {
        try
        {
            byte[] source = Convert.FromBase64String(string.Concat(chunks));
            double end = 1000 * FoilSource.RootAndTipChords(source).TipChordMeters * Channels.View(source, "thickness", "tip", 0).Samples[^1].Ordinate;
            return end < 0.8 ? end : null;
        }
        catch (Exception ex) when (ex is FormatException or ContractError) { return null; }
    }

    /// <summary>The tips stand below the root by more than a hundredth of the half span.</summary>
    internal static bool TipsDroop(WingGoalSeekCandidateResult wing) => ArchOf(wing.FoilDslBase64Chunks) is { TipShare: < -0.01 };

    private static WingArch? ArchOf(IReadOnlyList<string> chunks)
    {
        try { return WingArch.Of(Convert.FromBase64String(string.Concat(chunks))); }
        catch (Exception ex) when (ex is FormatException or ContractError) { return null; }
    }

    private static string MarginLine(WingSpeedCavitation c) => StudioCopy.WingSmallestMargin(c.Margin!.Value.ToString("0.00", CultureInfo.InvariantCulture), $"{N(c.SpeedKn)} kn", c.Station ?? "the wing", c.AlphaEffDeg.ToString("0.0", CultureInfo.InvariantCulture));

    private static IEnumerable<string> SizeLines(IReadOnlyList<string> chunks, IReadOnlyList<WingGaveWay>? gaveWay, bool tipStaysSharp, IReadOnlyList<WingLimit>? limits)
    {
        if (SizeOf(chunks) is { } size) yield return string.Create(CultureInfo.InvariantCulture, $"Area {size.AreaSquareMeters * 1e4:0} cm², span {size.OverallSpanMeters * 1000:0} mm, aspect ratio {size.AspectRatio:0.00}, root chord {size.RootChordMeters * 1000:0.0} mm, tip chord {size.TipChordBeforeRoundingMeters * 1000:0.0} mm ({100 * size.TipChordBeforeRoundingMeters / size.RootChordMeters:0.0} %)") + (size.TipChordBeforeRoundingMeters - size.TipChordMeters > 5e-5 ? StudioCopy.WingFlatEnd(size.TipChordMeters * 1000) : "");
        if (ArchOf(chunks) is { } arch && SizeOf(chunks) is { } flat)
        {
            if (arch.Words(500 * flat.SpanMeters) is { } height) yield return height;
            if (arch.SurfaceOverProjected > 1.01) yield return StudioCopy.WingTwoAreas(flat.AreaSquareMeters * 1e4, flat.AreaSquareMeters * arch.SurfaceOverProjected * 1e4);
        }
        if (tipStaysSharp) yield return StudioCopy.WingTipStaysSharp;
        // What is built, and no word like "round": how far a corner goes is seen by its radius.
        else if (CornersOf(chunks) is { } corners) yield return StudioCopy.WingCorners(corners.Leading, corners.Trailing);
        // The end of the tip as it is built, and what the drawing does not hold (the manufacturing lens).
        if (TipEndMm(chunks) is { } end) yield return StudioCopy.WingThinTip(end);
        foreach (var way in gaveWay ?? [])
        {
            var (name, unit) = NameOf(way.Kind);
            string relation = way.Relation switch { WingLimitRelation.Below => "under ", WingLimitRelation.AtMost => "at most ", WingLimitRelation.Above => "above ", WingLimitRelation.AtLeast => "at least ", _ => "about " };
            if (way.Relation != WingLimitRelation.About && !way.Wish)
            {
                // "115 to 130 mm" when both ends are stated, else the one that is.
                var own = (limits ?? []).Where(l => l.Kind == way.Kind && l.Relation != WingLimitRelation.About).Select(l => l.Value).Order().ToArray();
                yield return StudioCopy.WingOutside($"{name} {N(way.Actual)}{unit}", own.Length == 2 ? $"{N(own[0])} to {N(own[1])}{unit}" : relation + N(way.Stated) + unit);
            }
            else yield return StudioCopy.WingGaveWay("the " + name, relation + N(way.Stated) + unit, N(way.Actual) + unit);
        }
    }

    private static string And(IReadOnlyList<double> speeds) => speeds.Count < 2 ? string.Join("", speeds.Select(N)) : string.Join(", ", speeds.SkipLast(1).Select(N)) + " and " + N(speeds[^1]);

    /// <summary>The load of the brief in the person's own figures, as the verdict says it.</summary>
    private StudioLocalLoad? WingLoad() => TypedLoad() ?? StudioLocalLoad.Of(BriefAsTyped);

    /// <summary>The stated speeds that a wing cannot fly, the speed from which it does, and the speeds without a drag (Ruling 426 D1).</summary>
    private static IEnumerable<string> SpeedLines(WingGoalSeekCandidateResult wing, IReadOnlyList<WingLimit>? limits, StudioLocalLoad? load, UnitPreferences? units)
    {
        foreach (var note in wing.SpeedNotes ?? [])
            if (note.State == WingSpeedState.NotMet) yield return StudioCopy.WingSpeedNotMet($"{N(note.SpeedKn)} kn", note.NeededCl!.Value, note.GivenCl!.Value);
        var slow = (wing.SpeedNotes ?? []).Where(n => n.State == WingSpeedState.NoDragBelowData).ToArray();
        if (slow.FirstOrDefault(n => n.SlowTip is { LiftStands: false }) is { } unheld) yield return StudioCopy.WingLowestNotAssessed(unheld.SlowTip!);
        else
        {
            // The speed at 10 degrees stands only where it was measured in the place of a stated one. The lowest speed is that of every surface (Ruling 438).
            if (wing.LowestSteadySpeedKn is { } from && (wing.LowestSpeed is null || wing.SpeedNotes?.Any(n => n.State == WingSpeedState.LowestSteady) == true))
                yield return StudioCopy.WingSteadyFrom($"{N(from)} kn") + (wing.SpeedNotes?.Any(n => n.State == WingSpeedState.LowestSteady) == true ? $" {N(from)} kn is {StudioCopy.WingBriefSpeedAdded}." : "");
            if (wing.LowestSpeed is { } lowestSpeed)
            {
                yield return load is not null && Math.Abs(load.Newtons - lowestSpeed.LoadN) < 1 ? StudioVerdictWords.LowestSpeed(lowestSpeed.SpeedKn, load, units) : StudioVerdictWords.LowestSpeed(lowestSpeed.SpeedKn, new(lowestSpeed.LoadN, load?.Assumed ?? false), units);
                if (wing.SpeedNotes?.FirstOrDefault(n => n.State == WingSpeedState.LowestSteady) is { } added && WingLowestSpeed.BetweenWords(added.SpeedKn, lowestSpeed) is { } between) yield return between;
                if (WingLowestSpeed.TightWords(lowestSpeed, limits) is { } tight) yield return tight;
            }
        }
        foreach (var note in wing.SpeedNotes ?? [])
            if (note.State == WingSpeedState.NoDrag) yield return StudioCopy.WingNoDragAt($"{N(note.SpeedKn)} kn");
            else if (note is { State: WingSpeedState.NoDragBelowData, SlowTip: { } tip }) yield return StudioCopy.WingNoDragBelow($"{N(note.SpeedKn)} kn", tip.SpanShare) + (tip.LiftStands ? " " + StudioCopy.WingSlowTipLift($"{N(note.SpeedKn)} kn") : "");
            else if (note.State == WingSpeedState.NoDragBeyondMethod) yield return StudioCopy.WingDragNotAssessed($"{N(note.SpeedKn)} kn");
            else if (note.State == WingSpeedState.Added) yield return $"{N(note.SpeedKn)} kn is {StudioCopy.WingBriefSpeedAdded}.";
        if (wing is { Feasible: true, DragSpeedsKn: { Count: > 0 } over }) yield return StudioCopy.WingDragOver($"{wing.WeightedDragNcrit2N.ToString("0.0", CultureInfo.InvariantCulture)} N", $"{wing.WeightedDragNcrit4N.ToString("0.0", CultureInfo.InvariantCulture)} N",
            And(over) + " kn", And(wing.NoDragSpeedsKn) + " kn", wing.NoDragSpeedsKn.Count > 1);
        if (wing.TipStrips is { } tips) yield return StudioCopy.WingTipLine(tips);
        if (wing.NoDragAtLowestStatedKn is { } lowest) yield return StudioCopy.WingNoPlace($"{N(lowest)} kn");
        // The screen at the added lowest speed has a row of its own.
        if (wing.SmallestMargin is { } least && least.SpeedKn != wing.LowestSteadyScreen?.SpeedKn) yield return MarginLine(least);
        if (wing.LowestSteadyScreen is { } screen) yield return StudioCopy.WingPressureScreen($"{N(screen.SpeedKn)} kn", screen.Margin ?? double.NaN, screen.Station ?? "the wing");
    }

    /// <summary>The stated speeds that this wing cannot fly. The button that promotes it will name them (Ruling 426 D1).</summary>
    internal static double[] UnmetSpeeds(WingGoalSeekCandidateResult wing) => [.. (wing.SpeedNotes ?? []).Where(n => n.State == WingSpeedState.NotMet).Select(n => n.SpeedKn)];

    /// <summary>The state of a council wing that the engine neither offered nor ruled out. It is not promotable, and not infeasible either.</summary>
    private const string NotDecidedCode = "WING-NOT-DECIDED";
    private const string CouncilRuledOutCode = "WING-COUNCIL-VETO";

    internal static bool IsNotDecided(WingGoalSeekCandidateResult candidate) => candidate.RefusalCode == NotDecidedCode;

    internal static string WingRank(WingGoalSeekCandidateResult candidate) =>
        IsNotDecided(candidate) ? StudioCopy.CouncilNotDecidedLabel
        : candidate.RefusalCode == CouncilRuledOutCode ? StudioCopy.CouncilRuledOutLabel
        : !candidate.Feasible ? "Infeasible" : candidate.ParetoRank is { } rank ? $"Pareto #{rank}" : !candidate.TakesPartInTheOrder ? StudioCopy.WingNotOrdered : candidate.RankedByEarlierRule ? StudioCopy.WingEarlierOrder : "Dominated";

    internal static string WingGuardReason(WingGoalSeekCandidateResult candidate)
    {
        string reason = string.IsNullOrWhiteSpace(candidate.RefusalReason)
            ? string.Join(" ", candidate.GuardVerdict.Failures)
            : candidate.RefusalReason;
        string fallback = string.IsNullOrWhiteSpace(candidate.RefusalCode)
            ? "Screening failed. No further detail is available."
            : $"Screening failed · {candidate.RefusalCode.Replace('-', ' ').ToLowerInvariant()}.";
        return WingUserText(reason, fallback);
    }

    internal static string WingUserText(string? raw, string fallback) =>
        CleanWingReason(WingGuardText(raw ?? ""), fallback);

    // Keep internal keys out of receipts and tooltips.
    private static string WingGuardText(string text)
    {
        text = text.Replace("refused fail-closed", "outside the section data", StringComparison.Ordinal)
            .Replace("ANA-PROFILE-DRAG-MISSING-CD:ANA-POLAR-ALPHA-OUTSIDE", "angle beyond the section polar", StringComparison.Ordinal)
            .Replace("alphaSolved=", "trim angle (deg) ", StringComparison.Ordinal)
            .Replace("alphaEff=", "local angles (deg) ", StringComparison.Ordinal);
        const string ruleId = @"(?:(?:K3D|WING|ANA|OPT)-[A-Z0-9-]+|[A-Z]{2,}-\d[A-Za-z0-9-]*)";
        // Keep the measurement in a citation such as "(K3D-SEC-08, 640 mm fuselage)".
        text = Regex.Replace(text, @"\(" + ruleId + @",\s*", "(");
        text = Regex.Replace(text, @"\s*\(" + ruleId + @"\)", "");
        text = Regex.Replace(text, @"\b" + ruleId + @":?\s*", "");
        return text.Replace("analysis_confidence", "confidence", StringComparison.Ordinal);
    }

    private StudioCommandOutcome RecordWingRefusal(
        string rawCommand,
        string commandKind,
        string message,
        string refusalCode,
        string? repairCommand = null,
        string? repairLabel = null,
        string ownWords = "")
    {
        // The words of the person are shown as they are. The lint of our own copy reads only what we wrote.
        string clean = SanitizeUserText(message) + ownWords;
        RecordDecision(commandKind, refusalCode == "WING-CANCELLED" ? "cancelled" : "refused", rawCommand, clean, null);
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

    /// <summary>The refusal that names the choice: the recipe workflow on a brief with words is an act of the person.</summary>
    private StudioCommandOutcome RefuseRecipeForWords(string rawCommand, string kind, string structured, IEnumerable<string> details) =>
        RecordWingRefusal(rawCommand, kind, string.Join("\n", details.Prepend(StudioCopy.DesignerTextNeedsCouncil)),
            "WING-DESIGNER-TEXT-NEEDS-COUNCIL", repairCommand: structured, repairLabel: StudioCopy.StructuredOnlyLabel);

    private static string CleanWingReason(string? rawReason, string fallback)
    {
        if (string.IsNullOrWhiteSpace(rawReason))
            return fallback;
        string trimmed = rawReason.Trim();
        return StudioNarrativeBuilder.IsCopyClean(trimmed, out _) ? trimmed : fallback;
    }

    // ---------------------------------------------------------------- Wave-4 FR-195: Studio /wing council workflow

    internal static IMultiModelRigorCouncil? TryConstructCouncilEngine(
        Type councilType,
        AssistantRuntimeHub hub,
        CatalogEnvelopeEvaluator envelopes)
    {
        var constructors = councilType.GetConstructors()
            .OrderByDescending(c => c.GetParameters().Count(p => !p.HasDefaultValue));
        foreach (var ctor in constructors)
        {
            var parms = ctor.GetParameters();
            var args = new object?[parms.Length];
            bool matched = true;
            for (int i = 0; i < parms.Length; i++)
            {
                var p = parms[i];
                if (p.ParameterType.IsInstanceOfType(hub.Service))
                    args[i] = hub.Service;
                else if (p.ParameterType.IsInstanceOfType(hub.SettingsStore))
                    args[i] = hub.SettingsStore;
                else if (p.ParameterType.IsInstanceOfType(envelopes))
                    args[i] = envelopes;
                else if (p.HasDefaultValue)
                    args[i] = p.DefaultValue;
                else
                {
                    matched = false;
                    break;
                }
            }
            if (matched && ctor.Invoke(args) is IMultiModelRigorCouncil instance)
                return instance;
        }
        return null;
    }

    private IMultiModelRigorCouncil? ResolveCouncilEngine()
    {
        if (MultiModelRigorCouncil is not null)
            return MultiModelRigorCouncil;

        // Discover the concrete Analysis MultiModelRigorCouncil dynamically once Stage-B Track B joins.
        var asm = typeof(OfflineWingStrategist).Assembly;
        var type = asm.GetType("CfdWorkbench.Analysis.WingDesign.MultiModelRigorCouncil");
        if (type is not null && controller?.Assistant is { } hub)
            return TryConstructCouncilEngine(type, hub, wingEnvelopeEvaluator);
        return null;
    }

    private Task<StudioCommandOutcome> ExecuteWingCouncilAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw) =>
        ExecuteWingCouncilCoreAsync(wing, rawCommand, sw, autoPromoteWinner: false);

    private async Task<StudioCommandOutcome> ExecuteWingCouncilCoreAsync(
        StudioSlashCommand.Wing wing,
        string rawCommand,
        Stopwatch sw,
        bool autoPromoteWinner)
    {
        string offlineStep = wing.StructuredOnly ? "/wing strategize --structured-only" : "/wing strategize";
        if (activeWingBrief is not { } brief)
        {
            return RecordWingRefusal(
                rawCommand,
                "wing-council",
                NoBriefFor("/wing council", StudioCopy.CouncilNoBriefYet),
                "WING-PREREQ-BRIEF",
                repairCommand: "/wing brief",
                repairLabel: "Run /wing brief");
        }

        var standsOn = brief;
        if (controller?.Assistant is not { } hub)
        {
            return RecordWingRefusal(
                rawCommand,
                "wing-council",
                StudioCopy.CouncilNoKeysNotice,
                "WING-COUNCIL-NO-KEYS",
                repairCommand: offlineStep,
                repairLabel: "Run /wing strategize");
        }

        var mode = CouncilModes.For(brief, wing.StructuredOnly);
        if (mode == CouncilMode.NativeSource)
        {
            var (ready, excluded, _) = await ResolveEligibleCouncilSeatsAsync(hub);
            if (ready.Count < 2 || ResolveCouncilEngine() is null)
            {
                // The command the person may choose instead: the same one, with their choice written into it.
                string structured = wing.Subcommand == "run" && rawCommand.TrimStart().StartsWith('/')
                    ? rawCommand.Trim() + " --structured-only" : "/wing run --structured-only";
                var refusal = RefuseRecipeForWords(rawCommand, "wing-council", structured, excluded);
                AttachConfigureKeysAction();
                return refusal;
            }
        }

        var settings = hub.CurrentSettings;
        int keyedCount = Enum.GetValues<AssistantProviderKind>().Count(k => hub.Credentials.HasKey(k));
        if (keyedCount == 0)
        {
            var refusal = RecordWingRefusal(
                rawCommand,
                "wing-council",
                StudioCopy.CouncilNoKeysNotice,
                "WING-COUNCIL-NO-KEYS",
                repairCommand: offlineStep,
                repairLabel: "Run /wing strategize");
            AttachConfigureKeysAction();
            return refusal;
        }

        if (keyedCount == 1)
        {
            var refusal = RecordWingRefusal(
                rawCommand,
                "wing-council",
                StudioCopy.CouncilOneKeyNotice,
                "WING-COUNCIL-ONE-KEY",
                repairCommand: offlineStep,
                repairLabel: "Run /wing strategize");
            AttachConfigureKeysAction();
            return refusal;
        }

        var (eligibleSeats, excludedSummaries, preferredCoordinator, inSituOptions) = await ResolveAllCouncilSeatOptionsAsync(hub);

        if (eligibleSeats.Count < 2)
        {
            string detail = eligibleSeats.Count == 1
                ? StudioCopy.CouncilFallbackSingleModel(
                    AssistantCopy.ProviderDisplayName(eligibleSeats[0].ProviderKind),
                    eligibleSeats[0].ModelId.Value)
                : StudioCopy.CouncilFallbackOffline;
            if (excludedSummaries.Count > 0)
                detail = detail + "\n" + string.Join("\n", excludedSummaries);
            var refusal = RecordWingRefusal(
                rawCommand,
                "wing-council",
                detail,
                "WING-COUNCIL-QUORUM",
                repairCommand: offlineStep,
                repairLabel: "Run /wing strategize");
            AttachConfigureKeysAction();
            return refusal;
        }

        var engine = ResolveCouncilEngine();
        if (engine is null)
        {
            return RecordWingRefusal(
                rawCommand,
                "wing-council",
                StudioCopy.CouncilEngineUnavailable,
                "WING-COUNCIL-UNAVAILABLE",
                repairCommand: offlineStep,
                repairLabel: "Run /wing strategize");
        }

        AssistantProviderKind coordinator = eligibleSeats.Any(s => s.ProviderKind == preferredCoordinator)
            ? preferredCoordinator
            : eligibleSeats[0].ProviderKind;
        int seed = wing.RngSeed ?? 42;

        // Clear any prior pending council consent before preparing a new one
        ClearCouncilConsentCard();
        TerminalStatusText.Text = StudioCopy.CouncilPreparingPacket;

        CouncilBatchConsent consent;
        try
        {
            consent = engine is MultiModelRigorCouncil council
                ? await council.PreviewAsync(brief, eligibleSeats, coordinator, seed, mode, CancellationToken.None, PriorContext())
                : await engine.PreviewAsync(brief, eligibleSeats, coordinator, seed, mode, CancellationToken.None);
            if (consent.Mode != mode)
                throw new ContractError("WING-COUNCIL-CONSENT-MISMATCH", StudioCopy.CouncilConsentMismatch);
        }
        catch (ContractError ex)
        {
            string cleanReason = CleanWingReason(ex.Reason, "Could not prepare the design council packet.");
            return RecordWingRefusal(rawCommand, "wing-council", cleanReason, ex.Code,
                repairCommand: offlineStep, repairLabel: "Run /wing strategize");
        }

        pendingCouncilConsent = new PendingCouncilRun(
            engine,
            consent,
            brief,
            rawCommand,
            seed,
            excludedSummaries,
            standsOn,
            AutoPromoteWinner: autoPromoteWinner);

        // A consent for the session does not cover this: nobody pays to learn that their shape is not among the answers.
        string? lacks = CouncilDesignReview.ShapeNotHeld(brief, consent.Mode);
        if (!consent.UsesSourceReplies && autoPromoteWinner && IsCouncilSessionAutoApproveEnabled && lacks is null)
        {
            AppendStreamEntry("slash-command", rawCommand, StudioCopy.CouncilAutoApproveSessionNotice);
            var autoTask = ApproveCouncilConsentAsync();
            activeCouncilRunTask = autoTask;
            return await autoTask;
        }

        CouncilBatchConsent? RebindCouncilSeatsInSitu(
            IReadOnlyList<CouncilSeatSpec> selectedSeats,
            AssistantProviderKind selectedCoordinator)
        {
            try
            {
                CouncilBatchConsent rebound;
                if (engine is MultiModelRigorCouncil mmCouncil)
                {
                    rebound = mmCouncil.RebindSeats(consent, selectedSeats, selectedCoordinator);
                }
                else
                {
                    AssistantProviderKind coord = selectedSeats.Any(s => s.ProviderKind == selectedCoordinator)
                        ? selectedCoordinator
                        : selectedSeats[0].ProviderKind;
                    string cid = CouncilContextPacketBuilder.ConsentIdFor(consent.Packet, selectedSeats, coord, consent.TemplateVersions);
                    rebound = new CouncilBatchConsent(cid, consent.Packet, selectedSeats, coord, consent.TemplateVersions, consent.Mode);
                }

                if (pendingCouncilConsent is { } currentPending)
                    pendingCouncilConsent = currentPending with { Consent = rebound };
                return rebound;
            }
            catch (ContractError)
            {
                return null;
            }
        }

        var card = new CouncilConsentCard(
            consent,
            excludedSummaries,
            onApprove: () => { activeCouncilRunTask = ApproveCouncilConsentAsync(); },
            onCancel: DeclineCouncilConsent,
            initialSessionAutoApprove: IsCouncilSessionAutoApproveEnabled,
            originalTurn: brief.RawUserPrompt,
            beforeYouSend: lacks is null ? null : StudioCopy.CouncilLacksShape(lacks),
            onSessionAutoApproveChanged: enabled => IsCouncilSessionAutoApproveEnabled = enabled,
            inSituSeatOptions: inSituOptions,
            onRebindSeats: RebindCouncilSeatsInSitu,
            onOpenSettings: OnConfigureAssistant is not null ? () => OnConfigureAssistant.Invoke() : null);
        activeCouncilConsentCard = card;
        CouncilConsentHost.Children.Clear();
        CouncilConsentHost.Children.Add(card);
        CouncilConsentHost.IsVisible = true;
        UpdatePromptChrome();

        string receipt = StudioCopy.CouncilConsentReadyReceipt;
        AppendStreamEntry("slash-command", rawCommand, receipt);
        PersistTurnToEnvelope("slash-command", rawCommand, receipt, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);

        if (IsVisible)
        {
            CliScrollViewer.ScrollToEnd();
            card.BringIntoView();
            // Part C §C6: focus lands on the heading, NEVER on Send council run!
            Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(activeCouncilConsentCard, card) && card.IsEffectivelyVisible)
                    card.HeadingControl.Focus();
            }, DispatcherPriority.Loaded);
        }

        var outcome = new StudioCommandOutcome(true, false, "wing-council-consent", receipt);
        OnStatusReported?.Invoke(new StatusReport(receipt));
        OnCommandExecuted?.Invoke(outcome);
        return outcome;
    }

    private void AttachConfigureKeysAction()
    {
        if (StreamItemsPanel.Children.LastOrDefault() is StackPanel block)
        {
            var btn = new Button
            {
                Name = "CouncilConfigureKeysButton",
                Content = AssistantCopy.ConfigureKeyButton,
                Classes = { "cli-term-action" }
            };
            Describe(btn, "Open assistant provider key settings");
            btn.Click += (_, _) => OnConfigureAssistant?.Invoke();
            block.Children.Add(btn);
        }
    }

    private void ClearCouncilConsentCard()
    {
        pendingCouncilConsent = null;
        activeCouncilConsentCard = null;
        CouncilConsentHost.Children.Clear();
        CouncilConsentHost.IsVisible = false;
    }

    /// <summary>Declines the pending council batch consent without sending any bytes.</summary>
    public void DeclineCouncilConsent() => CloseCouncilConsent(StudioCopy.CouncilConsentDeclinedReceipt);

    private void CloseCouncilConsent(string receipt)
    {
        if (pendingCouncilConsent is not { } pending)
            return;

        ClearCouncilConsentCard();
        UpdatePromptChrome();
        AppendStreamEntry("slash-command", pending.RawCommand, receipt);
        var outcome = new StudioCommandOutcome(false, false, "wing-council-declined", receipt, RefusalCode: "WING-COUNCIL-DECLINED");
        OnStatusReported?.Invoke(new StatusReport(receipt));
        OnCommandExecuted?.Invoke(outcome);
    }

    /// <summary>Approves the pending council batch consent and runs Stages 1–4 with live progress and cancellation.</summary>
    public async Task<StudioCommandOutcome> ApproveCouncilConsentAsync()
    {
        if (pendingCouncilConsent is not { } pending)
        {
            return new StudioCommandOutcome(false, false, "wing-council",
                "No design council consent is pending.", RefusalCode: "WING-COUNCIL-NO-CONSENT");
        }

        var sw = Stopwatch.StartNew();
        // The last gate before the send: the brief of the card is the one that stands, and the packet is the one that the card showed.
        string shown = pending.Consent.Packet.PacketBlake3;
        if (activeCouncilConsentCard is { } liveCard)
            pending = pending with { Consent = liveCard.CurrentConsent };
        if (!ReferenceEquals(pending.StandsOn, activeWingBrief) || pending.Consent.Packet.PacketBlake3 != shown)
        {
            CloseCouncilConsent(StudioCopy.CouncilConsentClosedReceipt);
            return new StudioCommandOutcome(false, false, "wing-council", StudioCopy.CouncilConsentClosedReceipt, RefusalCode: "WING-COUNCIL-NO-CONSENT",
                RepairCommand: "/wing brief", RepairLabel: "Run /wing brief");
        }

        // Persist any in-situ model / coordinator selection back into AssistantSettings so future council runs remember it!
        if (controller?.Assistant is { } persistHub && pending.Consent.Seats.Count >= 2)
        {
            var curSettings = persistHub.CurrentSettings;
            var chosenKinds = pending.Consent.Seats.Select(s => s.ProviderKind).ToArray();
            bool rosterChanged = !curSettings.CouncilRoster.SequenceEqual(chosenKinds) ||
                curSettings.CoordinatorProvider != pending.Consent.CoordinatorProvider;
            if (rosterChanged && curSettings.LoadedSchemaVersion <= AssistantSettings.CurrentVersion)
            {
                var updatedProviders = curSettings.Providers
                    .Select(p => chosenKinds.Contains(p.ProviderKind) && !p.Enabled ? p with { Enabled = true } : p)
                    .ToArray();
                _ = persistHub.SaveSettingsAsync(curSettings with
                {
                    Providers = updatedProviders,
                    CouncilRoster = chosenKinds,
                    CoordinatorProvider = pending.Consent.CoordinatorProvider
                });
            }
        }

        ClearCouncilConsentCard();
        var source = CaptureWingSource(pending.Brief, pending.Seed, pending.RawCommand);
        var seatProviders = pending.Consent.Seats.Select(s => s.ProviderKind).ToArray();
        controller?.Assistant.SetCouncilBusy(seatProviders);

        using var councilCts = new CancellationTokenSource();
        activeCouncilCts = councilCts;
        activeBusyCts = councilCts;
        var runFinishedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable? paidCouncilScope = controller is null
            ? null
            : await controller.Assistant.BeginCouncilOperationAsync(pending.Consent, councilCts, () => runFinishedTcs.Task);
        try
        {

        object? previousCancel = StudioBusyCancelButton.Content;
        string? previousCancelName = AutomationProperties.GetName(StudioBusyCancelButton);
        StudioBusyCancelButton.Content = "Cancel";
        AutomationProperties.SetName(StudioBusyCancelButton, "Cancel design council");

        var initialStatuses = pending.Consent.Seats
            .Select(s => $"{AssistantCopy.ProviderDisplayName(s.ProviderKind)} running")
            .ToArray();
        string initialLine = StudioCopy.CouncilStageProgressLine(1, StudioCopy.CouncilStageName(1), initialStatuses);
        StartStudioBusy(
            StudioCopy.CouncilBusyHeader,
            initialLine,
            modelId: null,
            timeoutSeconds: null,
            isNetworkCall: false,
            cts: councilCts);
        // Part C §C6: no animated progress bar; determinate stage progress only.
        StudioBusyProgressBar.IsIndeterminate = false;
        StudioBusyProgressBar.Value = 25;
        AppendStudioBusyConsoleLine($"Starting {pending.Consent.Seats.Count}-model design council ({string.Join(", ", pending.Consent.Seats.Select(s => AssistantCopy.ProviderDisplayName(s.ProviderKind)))})…");

        var skippableEngine = pending.Engine as ISkippableRigorCouncil;
        CouncilWaitList? waiting = skippableEngine == null ? null : new CouncilWaitList(kind =>
        {
            if (skippableEngine.TrySkipSeat(pending.Consent.ConsentId, kind))
                AppendStudioBusyConsoleLine(StudioCopy.CouncilSeatSkippedNotice(AssistantCopy.ProviderDisplayName(kind)));
        });
        void RefreshSkipButtons(IReadOnlyList<AssistantProviderKind>? inFlight = null)
        {
            if (skippableEngine is null)
            {
                UpdateStudioBusySkipSeats(null, null);
                return;
            }
            var candidates = inFlight ?? skippableEngine.GetSkippableProviders(pending.Consent.ConsentId);
            UpdateStudioBusySkipSeats(candidates, providerToSkip =>
            {
                if (skippableEngine.TrySkipSeat(pending.Consent.ConsentId, providerToSkip))
                {
                    string pName = AssistantCopy.ProviderDisplayName(providerToSkip);
                    AppendStudioBusyConsoleLine(StudioCopy.CouncilSeatSkippedNotice(pName));
                    RefreshSkipButtons();
                }
            });
        }

        int lastStageReached = 1;
        var progress = new CouncilDirectProgress(update =>
        {
            int st = ParseCouncilStageIndex(update.Stage);
            if (st > 0) lastStageReached = Math.Max(lastStageReached, st);
            Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(activeCouncilCts, councilCts)) return;
                int stageNum = st > 0 ? st : lastStageReached;
                string stageLabel = StudioCopy.CouncilStageName(stageNum);
                string line = StudioCopy.CouncilStageProgressLine(stageNum, stageLabel, update.SeatStatuses);
                if (!string.IsNullOrWhiteSpace(update.Summary))
                    line = line + "\n" + CleanWingReason(update.Summary, "");
                UpdateStudioBusyPhase(StudioCopy.CouncilBusyHeader, line.TrimEnd(), null, null, false, true);
                StudioBusyProgressBar.Value = Math.Clamp(stageNum * 25.0, 25.0, 100.0);
                AppendStudioBusyConsoleLine(update.ConsoleLine ?? line);
                if (waiting != null && update.Seats.Count > 0)
                {
                    waiting.Show(update.Seats);
                    if (!StudioBusySkipSeatPanel.Children.Contains(waiting))
                    {
                        StudioBusySkipSeatPanel.Children.Clear();
                        StudioBusySkipSeatPanel.Children.Add(waiting);
                    }
                    StudioBusySkipSeatPanel.IsVisible = waiting.IsVisible;
                }
                else RefreshSkipButtons(update.InFlightProviders);
                OnStatusReported?.Invoke(new StatusReport(line));
            });
        });

        WingCouncilReport? report = null;
        WingGoalSeekCandidateResult? baseline = null;
        string? failureCode = null;
        string? failureCopy = null;

        try
        {
            var accepted = pending.Consent with { Accepted = true };
            if (pending.Engine is MultiModelRigorCouncil council)
            {
                var run = await council.RunDetailedAsync(accepted, progress, councilCts.Token);
                report = run.Report;
                baseline = run.OfflineBaseline;
            }
            else report = await pending.Engine.RunAsync(accepted, progress, councilCts.Token);
        }
        catch (OperationCanceledException)
        {
            failureCode = "WING-CANCELLED";
            failureCopy = StudioCopy.CouncilCancelledNotice(lastStageReached);
        }
        catch (ContractError ex)
        {
            failureCode = ex.Code;
            failureCopy = ex.Code switch
            {
                "WING-COUNCIL-PROMPT-OVERSIZE" => StudioCopy.CouncilPromptOversize(lastStageReached),
                "WING-COUNCIL-STALE-PACKET" => StudioCopy.CouncilStalePacket,
                "WING-COUNCIL-CONSENT-MISMATCH" => StudioCopy.CouncilConsentMismatch,
                _ => CleanWingReason(ex.Reason, "Could not complete the design council run.")
            };
        }
        finally
        {
            controller?.Assistant.SetCouncilBusy(null);
            StudioBusyCancelButton.Content = previousCancel;
            AutomationProperties.SetName(StudioBusyCancelButton, previousCancelName);
            if (ReferenceEquals(activeCouncilCts, councilCts))
                activeCouncilCts = null;
            if (ReferenceEquals(activeBusyCts, councilCts))
                activeBusyCts = null;
            StopStudioBusy();
        }

        if (report is null)
        {
            return RecordWingRefusal(
                pending.RawCommand,
                "wing-council",
                failureCopy ?? StudioCopy.CouncilCancelledNotice(lastStageReached),
                failureCode ?? "WING-COUNCIL-FAILED",
                repairCommand: pending.RawCommand,
                repairLabel: "Re-run council");
        }

        activeWingCouncil = report;
        var projection = CouncilReportProjection.Build(report);
        string receiptLine = BuildCouncilReceiptSummary(report, projection);
        if (baseline != null)
        {
            string comparison = $"{projection.OfflineBaselineSummary} · Drag {ForceText(baseline.WeightedDragN)}";
            projection = projection with { OfflineBaselineSummary = comparison };
            receiptLine += $"\n{StudioCopy.CouncilOfflineBaselineLabel} · {comparison}";
        }
        if (pending.AutoPromoteWinner && projection.Pick is not { IsOffered: true })
            receiptLine += "\n" + StudioCopy.CouncilNoWingPromoted;
        string tag = projection.Outcome switch
        {
            "cancelled" => $"council \u00B7 stopped stage {projection.StageReached}",
            "all-vetoed" => "council \u00B7 no pick",
            "fallback-t2" => "single-model fallback",
            "fallback-t1" => "offline fallback",
            "stopped-oversize" or "stopped-stale" or "stopped-refusal" or "consent-mismatch" or "source-failed" => "council \u00B7 stopped",
            "source-partial" => "council \u00B7 incomplete",
            _ when projection.DegradedQuorum => (projection.DegradedBadge ?? StudioCopy.CouncilDegradedBadge).Split('(')[0].Trim(),
            _ => $"council \u00B7 {report.Seats.Count} seats"
        };

        AppendStreamEntry("slash-command", pending.RawCommand, receiptLine, tag);

        var card = new CouncilConvergenceCard(
            report,
            projection,
            onPromoteSlug: slug => { _ = ExecuteUiSecondaryCommandAsync($"/wing promote {slug}"); },
            onRerun: () => { _ = ExecuteUiSecondaryCommandAsync(pending.RawCommand); }, units: DisplayUnits);
        activeCouncilConvergenceCard = card;

        if (StreamItemsPanel.Children.LastOrDefault() is StackPanel receiptBlock)
            receiptBlock.Children.Add(card);
        else
            CliBufferStack.Children.Insert(CliBufferStack.Children.IndexOf(StreamItemsPanel) + 1, card);

        // Project council candidates into WingCandidatePane so Preview -> /wing promote <slug> -> Ctrl+Z Undo works identically!
        var projectedGoalSeek = ProjectCouncilToGoalSeekReport(pending.Brief, report, projection);
        SetWingReport(projectedGoalSeek, source, card);
        RecordDecision("council", projection.Outcome, pending.RawCommand, receiptLine, sw.Elapsed.TotalMilliseconds);
        if (projection.Outcome is "all-vetoed" or "converged") UpdateWalkthrough(projectedGoalSeek);
        WatchWingRevision(card, () => card.SetCurrent(ReferenceEquals(activeWingGoalSeek, projectedGoalSeek) && WingIsCurrent()));

        if (activeFoilReq is not null && controller?.ActiveSession.ReadStudioSession()?.FoilReqs.Count is not > 0)
            PersistFoilReqVersion(activeFoilReq);
        string? turnId = PersistTurnToEnvelope("slash-command", pending.RawCommand, receiptLine, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
        PersistCouncilRunToEnvelope(report, pending.RawCommand, turnId, baseline is not null ? projection.OfflineBaselineSummary : null);
        bool succeeded = projection.Outcome is not ("cancelled" or "stopped-oversize" or "stopped-stale" or "stopped-refusal" or "consent-mismatch"
            or "source-failed" or "source-partial");

        if (succeeded && !pending.Consent.UsesSourceReplies && pending.AutoPromoteWinner)
        {
            var winner = projectedGoalSeek.Candidates.FirstOrDefault(c => c.Feasible && c.ParetoRank == 1);
            if (winner is not null && CouncilDesignReview.ShapeNotHeld(pending.Brief, pending.Consent.Mode) is { } shape)
            {
                string held = StudioCopy.CouncilPickHasAnotherShape(shape);
                AppendStreamEntry("slash-command", pending.RawCommand, held);
                receiptLine += "\n" + held;
            }
            else if (winner is not null)
            {
                string promoteCmd = $"/wing promote {winner.CandidateSlug}";
                var promoteOutcome = await ExecuteWingPromoteAsync(
                    new StudioSlashCommand.Wing(promoteCmd, "promote", PromoteSlug: winner.CandidateSlug),
                    promoteCmd,
                    sw);
                if (promoteOutcome.Succeeded)
                    return promoteOutcome;
            }
        }

        var finalOutcome = new StudioCommandOutcome(
            succeeded,
            false,
            "wing-council",
            receiptLine,
            RefusalCode: succeeded ? null : (projection.Outcome == "cancelled" ? "WING-CANCELLED" : "WING-COUNCIL-STOPPED"));
        OnStatusReported?.Invoke(new StatusReport(receiptLine));
        OnCommandExecuted?.Invoke(finalOutcome);
        return finalOutcome;
        }
        finally
        {
            paidCouncilScope?.Dispose();
            runFinishedTcs.TrySetResult();
        }
    }

    private void PersistCouncilRunToEnvelope(
        WingCouncilReport report,
        string rawCommand,
        string? turnId,
        string? offlineBaselineSummary)
    {
        if (controller is null) return;
        try
        {
            var councilRecord = StudioRecords.CreateCouncilRun(report, rawCommand, turnId, offlineBaselineSummary);
            var updated = controller.ActiveSession.AppendStudioCouncilRun(councilRecord);
            UpdateSessionBadge(updated);
            controller.NotifyProjectStateChanged();
        }
        catch (ContractError)
        {
            // Keep in-memory council state intact if envelope approaches MaxBytes.
        }
    }

    private StudioCommandOutcome ExecuteWingCouncilStop(string rawCommand, Stopwatch sw)
    {
        if (activeCouncilCts is { IsCancellationRequested: false } cts)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
            string msg = StudioCopy.CouncilStoppingReceipt;
            AppendStreamEntry("slash-command", rawCommand, msg);
            PersistTurnToEnvelope("slash-command", rawCommand, msg, sw.Elapsed.TotalMilliseconds, mutatedGeometry: false);
            var outcome = new StudioCommandOutcome(true, false, "wing-council-stop", msg);
            OnStatusReported?.Invoke(new StatusReport(msg));
            OnCommandExecuted?.Invoke(outcome);
            return outcome;
        }

        if (pendingCouncilConsent is not null)
        {
            DeclineCouncilConsent();
            return new StudioCommandOutcome(true, false, "wing-council-stop", StudioCopy.CouncilConsentDeclinedReceipt);
        }

        string none = StudioCopy.CouncilNothingToStop;
        AppendStreamEntry("slash-command", rawCommand, none);
        var idleOutcome = new StudioCommandOutcome(true, false, "wing-council-stop", none);
        OnStatusReported?.Invoke(new StatusReport(none));
        OnCommandExecuted?.Invoke(idleOutcome);
        return idleOutcome;
    }

    internal static WingGoalSeekReport ProjectCouncilToGoalSeekReport(
        WingDesignBrief brief,
        WingCouncilReport report,
        CouncilReportProjection projection)
    {
        var candidates = new List<WingGoalSeekCandidateResult>(projection.AllCandidates.Count);
        foreach (var c in projection.AllCandidates)
        {
            // Here "feasible" means that the engine disposed the wing as pick, runner-up or eligible, so it may be promoted.
            bool feasible = c.IsOffered;
            int? paretoRank = c.IsPick ? 1 : c.IsRunnerUp ? 2 : null;
            string roleTag = c.IsPick ? StudioCopy.CouncilPickLabel
                : c.IsRunnerUp ? StudioCopy.CouncilRunnerUpLabel
                : c.IsRuledOut ? StudioCopy.CouncilRuledOutLabel
                : c.IsOffered ? StudioCopy.CouncilGeometryCheckedChip
                : StudioCopy.CouncilNotDecidedLabel;
            string displayTitle = $"{c.Title} ({roleTag} \u00B7 {c.Attribution})";
            string? refusalReason = c.IsRuledOut ? $"{StudioCopy.CouncilBlockingIssueLabel}: {c.BlockingReason}" : c.BlockingReason;
            // A drag that nobody recorded stays missing (NaN) and is shown as "not recorded". No zero and no other drag stands for it (Ruling 427 D2).
            double drag = c.DragN ?? double.NaN;
            double n2 = c.DragNcrit2N ?? double.NaN;
            double n4 = c.DragNcrit4N ?? double.NaN;
            double eff = c.EffectiveDragN ?? double.NaN;
            // P5: a confidence nobody recorded stays missing (NaN): it is shown as "not recorded" and ranks last, never as a stand-in number.
            double conf = c.Confidence ?? double.NaN;

            candidates.Add(new WingGoalSeekCandidateResult(
                ParetoRank: paretoRank,
                Feasible: feasible,
                RefusalCode: feasible ? null : (c.IsRuledOut ? CouncilRuledOutCode : NotDecidedCode),
                RefusalReason: refusalReason,
                CandidateSlug: c.Slug,
                CandidateId: c.Row.CandidateId,
                ArchetypeTitle: displayTitle,
                Stations: [],
                PlanformOutline: default,
                ArchFamily: default,
                WeightedDragN: drag,
                WeightedDragNcrit2N: n2,
                WeightedDragNcrit4N: n4,
                EffectiveDragWithTrimN: eff,
                CriticalCavitationSpeedKn: c.VcritKn,
                MaxDeflectionPercentSpan: null,
                Tier1Screens: [],
                Proxies: new Tier2ProxyMetrics(0, 0, 0, 0, 0, null, "Low-order screening only"),
                GuardVerdict: new ExploitationGuardVerdict(feasible, conf, 5, 0, 0, 0,
                    feasible ? [] : [refusalReason ?? "Blocking issue"], []),
                RuleCitations: [],
                SourceBlake3: c.Row.SourceBlake3,
                SurfaceHash: c.Row.SurfaceHash,
                FoilDslBase64Chunks: c.Row.FoilDslBase64Chunks));
        }

        return new WingGoalSeekReport(
            SchemaVersion: WingReportModels.CurrentSchemaVersion,
            ArtifactKind: WingReportModels.GoalSeekArtifactKind,
            VerificationStatus: WingReportModels.Unverified3dRansStatus,
            BriefBlake3: brief.BriefBlake3,
            StrategyBlake3: report.PacketBlake3,
            Brief: brief,
            Seed: report.Seed,
            MaxEvalsPerArchetype: 8,
            WallBudgetSeconds: 300,
            TerminationReason: projection.Outcome,
            EvaluationsRun: candidates.Count,
            FeasibleCount: candidates.Count(c => c.Feasible),
            RulebookVersion: report.Versions.TryGetValue("rulebook", out var rv) ? rv : "1.0",
            Candidates: candidates,
            WallMs: 0);
    }

    internal static string BuildCouncilReceiptSummary(WingCouncilReport report, CouncilReportProjection projection)
    {
        if (projection.Outcome == "cancelled")
            return StudioCopy.CouncilCancelledNotice(projection.StageReached);
        if (projection.Outcome == "all-vetoed")
            return StudioCopy.CouncilAllVetoedNotice;
        if (projection.Outcome == "fallback-t2" &&
            !string.IsNullOrWhiteSpace(projection.FallbackProvider) &&
            !string.IsNullOrWhiteSpace(projection.FallbackModel))
            return StudioCopy.CouncilFallbackSingleModel(projection.FallbackProvider, projection.FallbackModel);
        if (projection.Outcome == "fallback-t1")
            return StudioCopy.CouncilFallbackOffline;
        if (CouncilDesignReview.StatusText(report) is { } reviewStatus)
            return reviewStatus;
        if (projection.Outcome == "stopped-oversize")
            return StudioCopy.CouncilPromptOversize(projection.StageReached);
        if (projection.Outcome == "stopped-stale")
            return StudioCopy.CouncilStalePacket;
        if (projection.Outcome == "consent-mismatch")
            return StudioCopy.CouncilConsentMismatch;
        if (projection.Pick is { } pick)
        {
            string deg = projection.DegradedQuorum ? $" \u00B7 {projection.DegradedBadge ?? StudioCopy.CouncilDegradedBadge}" : "";
            return $"{StudioCopy.CouncilPickLabel}: {pick.Slug} ({pick.Title}){deg}. {StudioCopy.CouncilLowOrderCaveat}";
        }
        return $"Design council finished ({report.Candidates.Count} candidate(s)). {StudioCopy.CouncilLowOrderCaveat}";
    }

    private static int ParseCouncilStageIndex(string? stage) => (stage ?? "").Trim().ToLowerInvariant() switch
    {
        "1" or "open" or "stage1" or "proposing designs" => 1,
        "2" or "collaborate" or "stage2" or "combining designs" => 2,
        "3" or "disconfirm" or "stage3" or "cross-checking designs" => 3,
        "4" or "converge" or "stage4" or "deciding" => 4,
        _ => 0
    };

    private sealed class CouncilDirectProgress(Action<CouncilProgressUpdate> handler) : IProgress<CouncilProgressUpdate>
    {
        public void Report(CouncilProgressUpdate value) => handler(value);
    }
}
