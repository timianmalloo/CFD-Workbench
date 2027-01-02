using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Studio;

public sealed partial class StudioWorkspaceView
{
    private string? renderedSessionId;
    private string? renderedTail;

    private void RestoreSession(WorkbenchController controller, StudioSessionRecord? persisted)
    {
        bool restore = ShouldRestoreTranscript(persisted);
        if (persisted is not null)
        {
            if (StoredBrief.Latest(persisted) is { } stored) activeFoilReq = stored;
            if (restore)
            {
                activeUserRawBriefPrompt = RestoredWords(persisted);
                var lastBrief = persisted.Decisions?.LastOrDefault(d => d.DecisionKind == "wing-brief" && d.Outcome == "completed");
                if (lastBrief != null && StudioSlashCommandParser.Parse(StudioRecords.JoinChunks(lastBrief.PromptLines)).Command is
                    StudioSlashCommand.Wing { Brief: { } args } command && IsNewest(persisted, lastBrief.UtcTimestamp))
                {
                    // Only reconstruct explicit parameters, also those typed behind words. Never execute a stored command or replay a provider request.
                    if (args.DefaultWater) acceptedWaterFor = activeUserRawBriefPrompt;
                    activeWingRequest = RequestOf(command with { Brief = args with { NaturalBriefText = null } }, ReadableStanding());
                }
                foreach (var turn in StudioRecords.Transcript(persisted))
                {
                    string cmd = StudioRecords.JoinChunks(turn.BodyLines);
                    terminalHistory.RecordSubmitted(cmd);
                    var simSlots = turn.Kind == "sim-grill" ? StudioOrchestrator.DetectSimReqSlots(cmd) : null;
                    streamEntries.Add(new StudioStreamEntry(
                        turn.TurnId,
                        turn.Kind,
                        cmd,
                        turn.ReceiptSummary ?? cmd,
                        turn.SurfaceHash is { Length: >= 8 } h ? h[..8] : null,
                        CanUndo: controller.CanUndo,
                        AnsweredSimSlots: simSlots is { Count: > 0 } ? simSlots : null));
                }
            }
        }

        if (restore)
        {
            RebuildStreamLog();
            if (persisted?.CouncilRuns is { Count: > 0 })
                RestoreCouncilRuns(controller, persisted);
        }
        UpdateSessionBadge(persisted);
    }

    private void RestoreCouncilRuns(WorkbenchController controller, StudioSessionRecord persisted)
    {
        if (persisted.CouncilRuns is not { Count: > 0 } runs) return;

        // Compile the standing brief deterministically in memory (zero network) so restored council runs can project candidates and promote.
        if (activeWingBrief is null)
        {
            try
            {
                var req = activeWingRequest;
                if (req is null && (activeUserRawBriefPrompt is not null || persisted.FoilReqs.Count > 0))
                {
                    req = BuildWingBriefRequest(
                        new StudioWingBriefArgs(),
                        ReadableStanding(),
                        activeFoilReq,
                        activeUserRawBriefPrompt,
                        applyDefaultMassWhenMissing: true);
                    activeWingRequest ??= req;
                }
                if (req is not null)
                    activeWingBrief = WingBriefCompiler.Compile(req);
            }
            catch (ContractError)
            {
            }
        }

        for (int i = 0; i < runs.Count; i++)
        {
            var runRec = runs[i];
            WingCouncilReport report;
            try
            {
                report = StudioRecords.ReadCouncilReport(runRec);
            }
            catch (ContractError)
            {
                continue;
            }

            string rawCommand = StudioRecords.JoinChunks(runRec.CommandLines);
            if (string.IsNullOrWhiteSpace(rawCommand)) rawCommand = "/wing council";

            var projection = CouncilReportProjection.Build(report);
            if (!string.IsNullOrWhiteSpace(runRec.OfflineBaselineSummary))
                projection = projection with { OfflineBaselineSummary = runRec.OfflineBaselineSummary };

            var card = new CouncilConvergenceCard(
                report,
                projection,
                onPromoteSlug: slug => { _ = ExecuteUiSecondaryCommandAsync($"/wing promote {slug}"); },
                onRerun: () => { _ = ExecuteUiSecondaryCommandAsync(rawCommand); },
                units: DisplayUnits);

            StackPanel? targetBlock = null;
            if (runRec.TurnId is { } tid)
            {
                int entryIdx = streamEntries.FindIndex(e => string.Equals(e.EntryId, tid, StringComparison.Ordinal));
                if (entryIdx >= 0 && entryIdx < StreamItemsPanel.Children.Count)
                    targetBlock = StreamItemsPanel.Children[entryIdx] as StackPanel;
            }
            targetBlock ??= StreamItemsPanel.Children.LastOrDefault() as StackPanel;

            if (targetBlock is not null)
                targetBlock.Children.Add(card);
            else
                CliBufferStack.Children.Insert(CliBufferStack.Children.IndexOf(StreamItemsPanel) + 1, card);

            if (i == runs.Count - 1)
            {
                activeWingCouncil = report;
                activeCouncilConvergenceCard = card;
                var brief = activeWingBrief ?? WingBriefCompiler.Compile(new WingBriefRequest(
                    "downwind", null, 85, 11, [10.0, 16.0, 22.0], 0.45, 1.05, 0.1050, RawUserPrompt: activeUserRawBriefPrompt));
                if (activeWingBrief is null && string.Equals(brief.BriefBlake3, report.BriefBlake3, StringComparison.Ordinal))
                    activeWingBrief = brief;
                var source = CaptureWingSource(brief, report.Seed, rawCommand);
                var projectedGoalSeek = ProjectCouncilToGoalSeekReport(brief, report, projection);
                SetWingReport(projectedGoalSeek, source, card);
                if (targetBlock is not null && wingPane is { Parent: Panel currentParent } pane && !ReferenceEquals(currentParent, targetBlock))
                {
                    currentParent.Children.Remove(pane);
                    targetBlock.Children.Add(pane);
                }
                WatchWingRevision(card, () => card.SetCurrent(ReferenceEquals(activeWingGoalSeek, projectedGoalSeek) && WingIsCurrent()));
            }
        }
    }

    /// <summary>True when neither the words nor the document of the brief changed after a command. The first document may be stored later than the command.</summary>
    private static bool IsNewest(StudioSessionRecord persisted, DateTimeOffset command) =>
        !persisted.Turns.Any(t => t.Kind == StudioRecords.BriefWordsKind && t.UtcTimestamp > command) && !persisted.FoilReqs.Skip(1).Any(r => r.CreatedUtc > command);

    /// <summary>The words as the live session stored them (<see cref="SetBriefWords"/>).</summary>
    internal static string? RestoredWords(StudioSessionRecord persisted)
    {
        if (persisted.Turns.LastOrDefault(t => t.Kind == StudioRecords.BriefWordsKind) is { } stored)
            return StudioRecords.JoinChunks(stored.BodyLines);

        // A project from before the words were stored: what stood last, a brief that was accepted in words or words typed as they are.
        // A typed line counts when it would be adopted as a brief. A question or an edit of the open wing is none.
        var accepted = (persisted.Decisions ?? []).Where(d => d.DecisionKind == "wing-brief" && d.Outcome == "completed")
            .Select(d => (d.UtcTimestamp, Words: WordsOf(StudioRecords.JoinChunks(d.PromptLines))));
        var typedLines = persisted.Turns.Where(t => t.Kind == "prompt")
            .Select(t => (t.UtcTimestamp, Words: WordsOf(StudioRecords.JoinChunks(t.BodyLines))))
            .Where(t => t.Words is not null && (StudioBriefExtractor.ExtractFromPlainText(t.Words).MatchedAnyField || StudioBriefExtractor.RequestsExplicitNewWingReset(t.Words)));
        return typedLines.Concat(accepted).Where(w => w.Words is not null).OrderBy(w => w.UtcTimestamp).LastOrDefault().Words;

        static string? WordsOf(string text) => string.IsNullOrWhiteSpace(text) ? null
            : !text.TrimStart().StartsWith('/') ? text
            : StudioSlashCommandParser.Parse(text).Command is StudioSlashCommand.Wing { Brief.NaturalBriefText: { Length: > 0 } typed } ? typed : null;
    }

    private void UpdateSessionBadge(StudioSessionRecord? record)
    {
        renderedSessionId = record?.SessionId;
        renderedTail = record?.Turns.LastOrDefault()?.TurnId;
        string label = $"Session: {record?.Title ?? "CFD Studio"} · {(record is null ? 0 : StudioRecords.Transcript(record).Count())} turns";
        StudioSessionBadge.Text = label;
        ToolTip.SetTip(StudioSessionBadge, label + " · Use /session for details");
        AutomationProperties.SetName(StudioSessionBadge, label);
    }

    private bool ShouldRestoreTranscript(StudioSessionRecord? record)
    {
        // Use the tail identity because a full turn buffer can advance without changing count.
        bool changed = renderedSessionId != record?.SessionId;
        if (!changed && renderedTail == record?.Turns.LastOrDefault()?.TurnId) return false;
        if (changed && (renderedSessionId != null || record != null))
        {
            if (renderedSessionId != null) IsCouncilSessionAutoApproveEnabled = false;
            activeFoilReq = DefaultFoilReq2.Value;
            activeWingBrief = null;
            activeWingRequest = null;
            activeUserRawBriefPrompt = null;
            acceptedWaterFor = null;
            activeWingStrategy = null;
            activeWingCouncil = null;
            SetWingReport(null, null);
            ClearCouncilConsentCard();
            StudioInfeasibleGrillCard.Clear();
            stage1History.Clear();
            activeEditGrill = null;
            lastObservedSurfaceHash = null;
            ForgetVerdict();
            sizingWaits = null;
        }
        streamEntries.Clear();
        terminalHistory = new();
        return true;
    }

    internal StudioCouncilPriorContext? PriorContext()
    {
        var record = controller?.ActiveSession.ReadStudioSession();
        if (record == null) return null;
        // The common extractor recognizes "command", while Studio's persisted transcript uses "slash-command".
        return StudioRecords.ExtractCouncilPriorContext(record with
        {
            Turns = record.Turns.Select(t => t.Kind == "slash-command" ? t with { Kind = "command" } : t).ToArray()
        });
    }

    private StudioCommandOutcome SessionReply(string prompt, string kind, string text, Stopwatch clock, bool persist = true)
    {
        AppendStreamEntry(kind, prompt, text);
        if (persist) PersistTurnToEnvelope("slash-command", prompt, text, clock.Elapsed.TotalMilliseconds, false);
        var result = new StudioCommandOutcome(true, false, kind, text);
        OnCommandExecuted?.Invoke(result);
        return result;
    }

    private StudioCommandOutcome ManageSession(StudioSlashCommand.Session command, Stopwatch clock)
    {
        if (controller == null) return new(false, false, "session", "Open a project first.");
        var session = controller.ActiveSession;
        var record = session.ReadStudioSession();
        if (command.Action != "status")
        {
            if (Encoding.UTF8.GetByteCount(command.Title) > 512)
                return SessionReply(command.RawCommand, "session", "Choose a shorter session title.", clock, false);
            string title = string.IsNullOrWhiteSpace(command.Title) ? "CFD Studio Session" : command.Title;
            if (command.Action == "new" || record == null)
            {
                // The envelope requires at least one fact. Bind the first audit fact to the new ID atomically.
                string id = Guid.NewGuid().ToString("D");
                var first = WorkbenchAuditLogStore.ScrubEntry(StudioRecords.CreateAuditEntry(
                    id, controller.AuditLog.NextSequence(), "studio", "session.new", "applied", title));
                record = session.RecordStudioSession(StudioRecords.FinalizeSession(new StudioSessionRecord(
                    id, title, first.TimestampUtc, [], [], [], [], "", AuditEntries: [first])));
                controller.AuditLog.TryAppend(first);
                ShouldRestoreTranscript(record);
                RebuildStreamLog();
                SetUxState(controller.Inspection == null ? StudioUxState.Empty : StudioUxState.Candidate);
            }
            else
            {
                session.RecordStudioSession(StudioRecords.FinalizeSession(record with { Title = title }));
                controller.RecordAudit("studio", "session.title", "applied", title, persistInProjectSession: true);
                record = session.ReadStudioSession();
            }
            UpdateSessionBadge(record);
            controller.NotifyProjectStateChanged();
            SyncFromController();
        }
        var selected = record?.Decisions?.LastOrDefault(d => d.SelectedCandidateSlug != null)?.SelectedCandidateSlug;
        string status = record == null ? "No Studio session yet. Use /session new to start." :
            $"{record.Title} · {record.SessionId}\n{StudioRecords.Transcript(record).Count()} turns · {record.Decisions?.Count ?? 0} decisions · " +
            $"{record.AuditEntries?.Count ?? 0} audit entries · Latest candidate {selected ?? "none"}";
        return SessionReply(command.RawCommand, "session", status, clock, false);
    }

    private StudioCommandOutcome ReadAudit(StudioSlashCommand.Audit command, Stopwatch clock)
    {
        if (controller == null) return new(false, false, "audit", "Open Studio first.");
        if (command.Filter == "path")
            return SessionReply(command.RawCommand, "audit", controller.AuditLog.ResolvedPath, clock, false);
        var record = controller.ActiveSession.ReadStudioSession();
        bool history = command.Filter == "history";
        var query = new WorkbenchAuditQuery(
            SessionId: history ? record?.SessionId : null,
            Area: command.Filter == "area" ? command.Value : null,
            Outcome: command.Filter == "outcome" ? command.Value : null,
            TailCount: command.Filter == "tail" ? int.Parse(command.Value, CultureInfo.InvariantCulture) : null);
        var entries = (record?.AuditEntries ?? []).Select(WorkbenchAuditLogStore.ScrubEntry)
            .Concat(history && record == null ? [] : controller.AuditLog.Query(query))
            .DistinctBy(e => e.EventId).OrderBy(e => e.TimestampUtc);
        string report = WorkbenchAuditLogStore.FormatHumanReport(WorkbenchAuditLogStore.FilterEntries(entries, query));
        if (history && record != null)
            report = record.Title + "\n" + string.Join("\n", StudioRecords.Transcript(record).Select(t =>
                $"{t.UtcTimestamp:u} · {StudioRecords.JoinChunks(t.BodyLines)} · {t.ReceiptSummary}")) + "\n" + report;
        // A log read must never embed a copy of the log (or its machine-specific path) into the project.
        return SessionReply(command.RawCommand, history ? "history" : "audit", report, clock, false);
    }

    private string LastDecisionText() => StudioExplainBuilder.ExplainLastDecision(
        controller?.ActiveSession.ReadStudioSession()?.Decisions?.LastOrDefault(), FormatDecisionMetric);

    private string FormatDecisionMetric(StudioExplainScalarFact fact) => fact.Unit switch
        {
            "N" => ForceText(fact.Value),
            "kn" => KnotText(fact.Value),
            "m/s" => SpeedText(fact.Value),
            _ => FormattableString.Invariant($"{fact.Value:0.##} {fact.Unit}")
        };

    internal void RecordDecision(string action, string outcome, string prompt, string summary, double? elapsed,
        WingGoalSeekCandidateResult? selected = null, StudioSolvePlan? solvedPlan = null, StudioVerdictQuestion? asked = null)
    {
        if (controller == null) return;
        var session = controller.ActiveSession;
        bool ran = outcome is not ("refused" or "cancelled");
        var report = ran && action is ("council" or "wing-goal-seek" or "wing-promote") ? activeWingGoalSeek : null;
        var council = ran && action is ("council" or "wing-promote") ? activeWingCouncil : null;
        selected ??= report?.Candidates.FirstOrDefault(c => c.Feasible && c.ParetoRank == 1);
        if (report?.FeasibleCount == 0 && outcome == "completed") outcome = "infeasible";
        var vetoes = new List<string>();
        var repairs = new List<string>();
        static string? Field(JsonElement data, string key) =>
            data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var field) ? field.ToString() : null;
        var cleared = (council?.Facts ?? []).Where(f => f.Kind == "repair-check" && Field(f.Data, "verdict") == "UpheldRepaired")
            .Select(f => Field(f.Data, "finding")).OfType<string>().ToHashSet(StringComparer.Ordinal);
        foreach (var fact in council?.Facts ?? [])
        {
            var data = fact.Data;
            if (fact.Kind == "finding" && !cleared.Contains(Field(data, "finding") ?? "") &&
                (Field(data, "effective") == "HardVeto" || (Field(data, "severity") == "HardVeto" && Field(data, "standing") == "True")))
                vetoes.Add(CouncilReportProjection.SanitizeCouncilText($"{Field(data, "dimension")} · {Field(data, "rationale")}"));
            if (fact.Kind == "repair" && Field(data, "op") is { } op)
                repairs.Add(CouncilReportProjection.SanitizeCouncilText(op));
        }
        if (outcome == "all-vetoed" && vetoes.Count == 0)
            vetoes.AddRange(report?.Candidates.Where(c => !IsNotDecided(c)).Select(WingGuardReason) ?? []);
        if (action == "grill.apply" && ran) repairs.Add(summary);

        var metrics = new List<StudioExplainScalarFact>();
        VerdictRun? numbersFollow = null;
        void Add(string name, double? value, string unit, string source)
        {
            if (value is double v && double.IsFinite(v)) metrics.Add(new(name, v, unit, source));
        }
        string? hash = solvedPlan?.SurfaceHash ?? controller.Inspection?.Authored.Binding.SurfaceHash;
        if (ran && activeWingBrief is { } b && (action.StartsWith("wing", StringComparison.Ordinal) || action == "council"))
        {
            Add("Load", b.LoadN, "N", "brief");
            Add("Cruise", b.OperatingTargets[b.OperatingTargets.Count / 2].SpeedKn, "kn", "screening");
            Add("Aspect ratio", b.AspectRatio, "", "brief");
            Add("Drag", selected?.WeightedDragN, "N", "screening");
            Add("Smallest pressure margin", selected?.SmallestMargin?.Margin, "", "screening");
        }
        else if ((asked ?? QuestionNow)?.Local is { } question)
        {
            // The figures of the question that the act stood on, which a solve of hours can outlive.
            var local = answered is { } now && now.Question == question ? now.Value : localEvalCache.GetValueOrDefault(question);
            if (local?.SurfaceHash == hash) metrics.AddRange(LocalNumbers(local!));
            else if (verdictRun?.Question == question) numbersFollow = verdictRun;
        }
        string cleanPrompt = WorkbenchAuditLogStore.ScrubSensitiveText(prompt);
        string cleanSummary = WorkbenchAuditLogStore.ScrubSensitiveText(summary);
        var cleanVetoes = vetoes.Select(WorkbenchAuditLogStore.ScrubSensitiveText).ToArray();
        var cleanRepairs = repairs.Select(WorkbenchAuditLogStore.ScrubSensitiveText).ToArray();
        var decision = StudioRecords.CreateDecision(action, outcome, cleanPrompt, cleanSummary, selected?.CandidateSlug,
            selected?.ArchetypeTitle, solvedPlan?.AcceptedId ?? session.CurrentAcceptedId, hash,
            report?.FeasibleCount, report?.EvaluationsRun, council?.Seats.Select(s => $"{s.ProviderKind} · {s.ModelId}").ToArray(),
            cleanVetoes, cleanRepairs, metrics);
        try
        {
            UpdateSessionBadge(session.AppendStudioDecision(decision));
            if (numbersFollow is not null) _ = AddNumbersToDecisionAsync(numbersFollow, session, decision.DecisionId);
        }
        catch (ContractError) { OnStatusReported?.Invoke(new StatusReport("Decision could not be saved in this project.", ReportKind.Warning)); }
        var entry = controller.RecordAudit("studio", action, outcome, cleanSummary, durationMs: elapsed,
            promptOrCommand: cleanPrompt, findings: cleanVetoes, metrics: metrics, persistInProjectSession: true);
        if (controller.Inspection == null)
        {
            try
            {
                UpdateSessionBadge(session.AppendStudioAuditEntry(entry));
                controller.NotifyProjectStateChanged();
            }
            catch (ContractError) { }
        }
    }
}
