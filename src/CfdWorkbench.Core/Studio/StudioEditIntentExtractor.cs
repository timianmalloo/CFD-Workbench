using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Core.Studio;

public enum StudioEditAnalysisKind
{
    None,
    UnresolvedClause,
    NeedsGrilling,
    ReadyToExecute
}

public sealed record StudioEditGrillOption(
    int Number,
    string OptionId,
    string Label,
    string CommandPreview);

public sealed record StudioEditGrillQuestion(
    string QuestionId,
    int QuestionOrdinal,
    int TotalQuestions,
    string TargetSummary,
    string Prompt,
    IReadOnlyList<StudioEditGrillOption> Options,
    string CustomHint);

public sealed record StudioEditResolvedClause(
    int CanonicalStage,
    string ClauseSummary,
    string SlashCommand);

public sealed record StudioEditExecutionPlan(
    IReadOnlyList<StudioEditResolvedClause> OrderedClauses,
    string CommandBatchText);

public sealed record PendingComparativeClause(
    string ClauseId,
    string Target,
    string Direction,
    string? Rail,
    int CanonicalStage,
    string RawText);

public sealed record StudioEditGrillSession(
    string OriginalPrompt,
    byte[] BaseSource,
    IReadOnlyList<StudioEditResolvedClause> SettledClauses,
    IReadOnlyList<PendingComparativeClause> PendingClauses,
    StudioEditGrillQuestion? ActiveQuestion,
    int TotalComparativeQuestions)
{
    public int PendingCount => PendingClauses.Count;
    public bool IsComplete => ActiveQuestion is null && PendingClauses.Count == 0;
}

public sealed record StudioEditGrillStepOutcome(
    bool Succeeded,
    string ReceiptLine,
    StudioEditGrillSession Session,
    StudioEditExecutionPlan? ReadyPlan = null,
    string? ErrorCode = null);

public sealed record StudioEditPromptAnalysis(
    StudioEditAnalysisKind Kind,
    StudioEditExecutionPlan? ReadyPlan = null,
    StudioEditGrillSession? GrillSession = null,
    string? UnresolvedClause = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

/// <summary>
/// Pure zero-I/O deterministic plain-English geometry refinement analyzer, comparative grilling engine,
/// and canonical 4-stage (<c>1: Sweep -> 2: Chord/Dimensions -> 3: Straighten -> 4: Corners/Cap</c>) edit compiler.
/// Comparative / unquantified clauses always enter serial inline grilling rather than guessing unstated numbers (NG1).
/// </summary>
public static class StudioEditIntentExtractor
{
    private static readonly Regex ClauseSplitRegex = new(
        @"(?:\r?\n|[;,]|\b(?:and\s+then|then|and|also|while|plus)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EditImperativeRegex = new(
        @"\b(?:make|set|adjust|change|modify|tune|increase|decrease|reduce|grow|shrink|widen|narrow|round|rounder|sharpen|straighten|straighter|sweep|taper|thicken|thin|add|drop|raise|lower)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex QuantityTokenRegex = new(
        @"([+-]?\d+(?:\.\d+)?)\s*(mm|cm|m2|cm2|cm\u00B2|m\u00B2|m|deg|degrees?|\u00B0|%|ratio)?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static StudioEditPromptAnalysis AnalyzePrompt(string? rawPrompt, byte[]? activeFoilBytes)
    {
        if (string.IsNullOrWhiteSpace(rawPrompt) || activeFoilBytes is null || activeFoilBytes.Length == 0)
            return new StudioEditPromptAnalysis(StudioEditAnalysisKind.None);

        string trimmed = rawPrompt.Trim();
        if (trimmed.StartsWith('/'))
            return new StudioEditPromptAnalysis(StudioEditAnalysisKind.None);

        // If the prompt explicitly asks to create/seed a brand-new wing from scratch, let StudioBriefExtractor handle it.
        if (StudioBriefExtractor.RequestsExplicitNewWingReset(trimmed))
            return new StudioEditPromptAnalysis(StudioEditAnalysisKind.None);

        var rawClauses = ClauseSplitRegex.Split(trimmed)
            .Select(c => c.Trim())
            .Where(c => c.Length > 0)
            .ToList();

        if (rawClauses.Count == 0)
            return new StudioEditPromptAnalysis(StudioEditAnalysisKind.None);

        var settled = new List<StudioEditResolvedClause>();
        var pending = new List<PendingComparativeClause>();
        var unresolved = new List<string>();
        string? inheritedSubject = null;

        for (int i = 0; i < rawClauses.Count; i++)
        {
            string clause = rawClauses[i];
            if (TryParseClause(clause, inheritedSubject, i + 1, out var resolvedClause, out var comparativeClause, out string? nextSubject))
            {
                inheritedSubject = nextSubject ?? inheritedSubject;
                if (resolvedClause is not null)
                    settled.Add(resolvedClause);
                else if (comparativeClause is not null)
                    pending.Add(comparativeClause);
            }
            else
            {
                unresolved.Add(clause);
            }
        }

        int recognizedCount = settled.Count + pending.Count;
        if (recognizedCount == 0)
        {
            if (EditImperativeRegex.IsMatch(trimmed))
            {
                return new StudioEditPromptAnalysis(
                    StudioEditAnalysisKind.UnresolvedClause,
                    UnresolvedClause: trimmed,
                    ErrorCode: "STU-NL-UNRESOLVED",
                    ErrorMessage: $"Could not map '{trimmed}' to a deterministic wing parameter. Use /edit (tip-chord, tip, sweep, straighten, washout, tc, span, area, ar, taper) or configure an assistant model.");
            }
            return new StudioEditPromptAnalysis(StudioEditAnalysisKind.None);
        }

        // All-or-nothing rule: never silently drop an unrecognized clause alongside recognized ones.
        if (unresolved.Count > 0)
        {
            string bad = unresolved[0];
            return new StudioEditPromptAnalysis(
                StudioEditAnalysisKind.UnresolvedClause,
                UnresolvedClause: bad,
                ErrorCode: "STU-NL-PARTIAL-UNRESOLVED",
                ErrorMessage: $"Could not map clause '{bad}' to a deterministic geometry edit. Nothing changed; refine the clause or use /edit commands.");
        }

        // Order pending comparative questions: Stages 1..3 in prompt order, Stage 4 (tip corners) last so radius options fit the staged tip chord!
        if (pending.Count > 0)
        {
            var orderedPending = pending
                .OrderBy(p => p.CanonicalStage == 4 ? 1 : 0)
                .ToList();

            var firstQuestion = BuildQuestionForPending(
                orderedPending[0],
                questionOrdinal: 1,
                totalQuestions: orderedPending.Count,
                baseSource: activeFoilBytes,
                settledSoFar: settled);

            var grillSession = new StudioEditGrillSession(
                OriginalPrompt: trimmed,
                BaseSource: [.. activeFoilBytes],
                SettledClauses: settled,
                PendingClauses: orderedPending,
                ActiveQuestion: firstQuestion,
                TotalComparativeQuestions: orderedPending.Count);

            return new StudioEditPromptAnalysis(
                StudioEditAnalysisKind.NeedsGrilling,
                GrillSession: grillSession);
        }

        var readyPlan = BuildExecutionPlan(settled);
        return new StudioEditPromptAnalysis(
            StudioEditAnalysisKind.ReadyToExecute,
            ReadyPlan: readyPlan);
    }

    public static StudioEditGrillStepOutcome ResolveGrillStep(StudioEditGrillSession session, string? answerText)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.IsComplete || session.ActiveQuestion is null || session.PendingClauses.Count == 0)
        {
            var plan = BuildExecutionPlan(session.SettledClauses);
            return new StudioEditGrillStepOutcome(true, "All refinement choices are settled.", session, ReadyPlan: plan);
        }

        string trimmed = (answerText ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return new StudioEditGrillStepOutcome(
                false,
                "Choose option 1, 2, or 3, or enter an explicit value with units.",
                session,
                ErrorCode: "STU-EDIT-GRILL-EMPTY");
        }

        var currentPending = session.PendingClauses[0];
        var question = session.ActiveQuestion;
        string? chosenCommand = null;
        string? chosenLabel = null;

        // 1. Check numeric option index: "1", "2", "3" or "[1]".."[3]"
        string indexCandidate = trimmed.TrimStart('[').TrimEnd(']').Trim();
        if (int.TryParse(indexCandidate, NumberStyles.Integer, CultureInfo.InvariantCulture, out int choiceNum) &&
            choiceNum >= 1 && choiceNum <= question.Options.Count)
        {
            var opt = question.Options[choiceNum - 1];
            chosenCommand = opt.CommandPreview;
            chosenLabel = opt.Label;
        }
        else
        {
            // 2. Check custom value entry (e.g. "34mm", "-10%", "+3.5deg", "80%", "round", "radius", "sharp")
            if (!TryCompileCustomGrillAnswer(currentPending, trimmed, out chosenCommand, out chosenLabel, out string? parseError))
            {
                return new StudioEditGrillStepOutcome(
                    false,
                    parseError ?? "Could not parse answer. Pick 1, 2, or 3, or enter a numeric value with units.",
                    session,
                    ErrorCode: "STU-EDIT-GRILL-PARSE");
            }
        }

        var candidateClause = new StudioEditResolvedClause(
            currentPending.CanonicalStage,
            chosenLabel!,
            chosenCommand!);

        // Validate candidateClause against BaseSource + SettledClauses in canonical stage order right now!
        var nextSettled = session.SettledClauses.Append(candidateClause).ToList();
        if (!TrySimulateClauses(session.BaseSource, nextSettled, out _, out string? refusalMessage, out string? refusalCode))
        {
            return new StudioEditGrillStepOutcome(
                false,
                refusalMessage ?? "That value does not fit the active planform. Choose one of the listed options or a value within bounds.",
                session,
                ErrorCode: refusalCode ?? "STU-EDIT-GRILL-BOUNDS");
        }

        var remaining = session.PendingClauses.Skip(1).ToList();
        int answeredOrdinal = question.QuestionOrdinal;
        if (remaining.Count == 0)
        {
            var completedSession = session with
            {
                SettledClauses = nextSettled,
                PendingClauses = [],
                ActiveQuestion = null
            };
            var finalPlan = BuildExecutionPlan(nextSettled);
            return new StudioEditGrillStepOutcome(
                true,
                $"Selected {chosenLabel}. Executing refinement plan.",
                completedSession,
                ReadyPlan: finalPlan);
        }

        var nextQuestion = BuildQuestionForPending(
            remaining[0],
            questionOrdinal: answeredOrdinal + 1,
            totalQuestions: session.TotalComparativeQuestions,
            baseSource: session.BaseSource,
            settledSoFar: nextSettled);

        var advancedSession = session with
        {
            SettledClauses = nextSettled,
            PendingClauses = remaining,
            ActiveQuestion = nextQuestion
        };

        return new StudioEditGrillStepOutcome(
            true,
            $"Selected {chosenLabel}.",
            advancedSession,
            ReadyPlan: null);
    }

    public static StudioCommandOutcome ExecutePlan(
        AuthoringSession session,
        StudioEditExecutionPlan plan,
        string? operationId = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(plan);

        if (session.CurrentAcceptedId is null)
            return new StudioCommandOutcome(false, false, "edit", "Open or seed a foil before editing.", RefusalCode: "DOC-EMPTY");
        if (plan.OrderedClauses.Count == 0)
            return new StudioCommandOutcome(false, false, "edit", "Refinement plan has no operations.", RefusalCode: StudioSlashCommandParser.SyntaxErrorCode);

        var baseSnap = session.Snapshot();
        var beforeGuide = GuidedNextActions.Snapshot(baseSnap.Source, baseSnap.AcceptedId, false, false, null);
        string opId = string.IsNullOrWhiteSpace(operationId) ? Guid.NewGuid().ToString("D") : operationId.Trim();

        using var staging = new AuthoringSession();
        staging.Open(baseSnap.Source, Guid.NewGuid().ToString("D"), false);

        StudioCommandOutcome? lastFailure = null;
        foreach (var clause in plan.OrderedClauses)
        {
            var parsed = StudioSlashCommandParser.Parse(clause.SlashCommand);
            if (!parsed.IsValid || parsed.Command is null)
            {
                return new StudioCommandOutcome(
                    false,
                    false,
                    "edit",
                    parsed.ErrorMessage ?? $"Invalid compiled command '{clause.SlashCommand}'.",
                    RefusalCode: parsed.ErrorCode ?? StudioSlashCommandParser.SyntaxErrorCode);
            }

            var stepRes = StudioEditExecutor.ExecuteCommand(staging, parsed.Command, Guid.NewGuid().ToString("D"));
            if (!stepRes.Succeeded)
            {
                lastFailure = stepRes;
                break;
            }
        }

        if (lastFailure is not null)
            return lastFailure;

        var finalSnap = staging.Snapshot();
        if (baseSnap.Source.AsSpan().SequenceEqual(finalSnap.Source))
        {
            return new StudioCommandOutcome(
                true,
                false,
                "edit",
                "Active geometry already matches the requested targets.",
                AcceptedId: baseSnap.AcceptedId,
                SurfaceHash: baseSnap.SurfaceHash,
                RequestedLens: "Foil");
        }

        try
        {
            string committedId = session.CommitAssistantEdit(opId, baseSnap.AcceptedId, finalSnap.Source);
            var afterSnap = session.Snapshot();
            var afterGuide = GuidedNextActions.Snapshot(afterSnap.Source, afterSnap.AcceptedId, false, false, null);
            string commandsInline = string.Join(" ; ", plan.OrderedClauses.Select(c => c.SlashCommand));
            string receipt = string.Create(
                CultureInfo.InvariantCulture,
                $"Applied {plan.OrderedClauses.Count} geometry edit(s) [{commandsInline}] — span {afterGuide.SpanMeters * 1000.0:0} mm, area {afterGuide.AreaSquareMeters * 1e4:0} cm2, tip chord {beforeGuide.TipFlatEdgeMeters * 1000.0:F1} -> {afterGuide.TipFlatEdgeMeters * 1000.0:F1} mm.");
            return new StudioCommandOutcome(
                true,
                true,
                "edit",
                receipt,
                AcceptedId: committedId,
                SurfaceHash: afterSnap.SurfaceHash,
                RequestedLens: "Foil");
        }
        catch (ContractError ex)
        {
            return new StudioCommandOutcome(
                false,
                false,
                "edit",
                StudioNarrativeBuilder.IsCopyClean(ex.Reason ?? ex.Message, out _) ? (ex.Reason ?? ex.Message) : "Refinement refused by geometry constraints. Nothing changed.",
                RefusalCode: ex.Code);
        }
    }

    private static StudioEditExecutionPlan BuildExecutionPlan(IReadOnlyList<StudioEditResolvedClause> clauses)
    {
        var ordered = clauses
            .Select((c, idx) => (Clause: c, Index: idx))
            .OrderBy(x => x.Clause.CanonicalStage)
            .ThenBy(x => x.Index)
            .Select(x => x.Clause)
            .ToArray();
        string batch = string.Join("\n", ordered.Select(c => c.SlashCommand));
        return new StudioEditExecutionPlan(ordered, batch);
    }

    private static bool TrySimulateClauses(
        byte[] baseSource,
        IReadOnlyList<StudioEditResolvedClause> clauses,
        out byte[] finalBytes,
        out string? refusalMessage,
        out string? refusalCode)
    {
        finalBytes = baseSource;
        refusalMessage = null;
        refusalCode = null;

        var plan = BuildExecutionPlan(clauses);
        using var staging = new AuthoringSession();
        staging.Open(baseSource, Guid.NewGuid().ToString("D"), false);
        foreach (var c in plan.OrderedClauses)
        {
            var parsed = StudioSlashCommandParser.Parse(c.SlashCommand);
            if (!parsed.IsValid || parsed.Command is null)
            {
                refusalMessage = parsed.ErrorMessage;
                refusalCode = parsed.ErrorCode;
                return false;
            }
            var outStep = StudioEditExecutor.ExecuteCommand(staging, parsed.Command, Guid.NewGuid().ToString("D"));
            if (!outStep.Succeeded)
            {
                refusalMessage = outStep.ReceiptLine;
                refusalCode = outStep.RefusalCode;
                return false;
            }
        }
        finalBytes = staging.Snapshot().Source;
        return true;
    }

    private static bool TryParseClause(
        string rawClause,
        string? inheritedSubject,
        int index,
        out StudioEditResolvedClause? resolved,
        out PendingComparativeClause? comparative,
        out string? detectedSubject)
    {
        resolved = null;
        comparative = null;
        detectedSubject = null;

        string lower = Regex.Replace(rawClause.ToLowerInvariant(), @"\s+", " ").Trim();

        if (Regex.IsMatch(lower, @"^(?:(?:add|set|apply) (?:a )?)?(?:moustache|seagull) dihedral(?: arch)?[.!]?$"))
        {
            resolved = new StudioEditResolvedClause(2, "moustache arch", "/edit dihedral moustache");
            return true;
        }

        // Detect rail context if present
        string? explicitRail = null;
        if (Regex.IsMatch(lower, @"\b(?:leading(?:\s+edge)?|le)\b"))
            explicitRail = "leading";
        else if (Regex.IsMatch(lower, @"\b(?:trailing(?:\s+edge)?|te)\b"))
            explicitRail = "trailing";

        // Detect target parameter
        string? target = null;
        if (Regex.IsMatch(lower, @"\btip\s*[-]?\s*chord\b"))
            target = "tip-chord";
        else if (Regex.IsMatch(lower, @"\broot\s*[-]?\s*chord\b"))
            target = "root-chord";
        else if (Regex.IsMatch(lower, @"\btaper(?:\s+ratio)?\b"))
            target = "taper";
        else if (Regex.IsMatch(lower, @"\b(?:washout|tip\s+twist|twist)\b"))
            target = "washout";
        else if (Regex.IsMatch(lower, @"\b(?:root\s+thickness|t\s*/\s*c|thickness)\b"))
            target = "tc";
        else if (Regex.IsMatch(lower, @"\b(?:aspect\s+ratio|ar)\b"))
            target = "ar";
        else if (Regex.IsMatch(lower, @"\b(?:wing\s*span|span)\b"))
            target = "span";
        else if (Regex.IsMatch(lower, @"\b(?:surface\s+area|wing\s+area|area)\b"))
            target = "area";
        else if (Regex.IsMatch(lower, @"\b(?:straighter|straighten(?:ed)?|flatter|linear)\b"))
            target = "straighten";
        else if (Regex.IsMatch(lower, @"\b(?:sweep|swept)\b"))
            target = "sweep";
        else if (Regex.IsMatch(lower, @"\b(?:tip\s+corners?|corners?|rounded|rounder|sharper|round\s+tips?|sharp\s+tips?)\b"))
            target = "tip";
        else if (Regex.IsMatch(lower, @"\btips?\b") && Regex.IsMatch(lower, @"\b(?:round|rounder|rounded|sharp|sharper|radius|smooth|smaller|narrower|wider|larger)\b"))
        {
            target = Regex.IsMatch(lower, @"\b(?:round|rounder|rounded|sharp|sharper|radius|smooth)\b") ? "tip" : "tip-chord";
        }
        else if (inheritedSubject is not null)
        {
            // Inherit subject across conjunctions like "make the tip chord smaller and more rounded" or "make span shorter"
            if (Regex.IsMatch(lower, @"\b(?:rounded|rounder|sharper|radius)\b"))
                target = "tip";
            else if (Regex.IsMatch(lower, @"\b(?:smaller|narrower|shorter|wider|larger|bigger|more|less|higher|lower|thicker|thinner)\b") || QuantityTokenRegex.IsMatch(lower))
                target = inheritedSubject;
        }

        if (target is null)
            return false;

        detectedSubject = target == "tip-chord" ? "tip-chord" : target;
        int stage = CanonicalStageOf(target);
        string rail = explicitRail ?? (target == "straighten" ? "trailing" : target == "sweep" ? "leading" : "both");

        // Check explicit discrete non-comparative shapes for tip corners
        if (target == "tip")
        {
            if (Regex.IsMatch(lower, @"\b(?:full\s+round(?:\s+tip)?|completely\s+round)\b"))
            {
                resolved = new StudioEditResolvedClause(4, "full round tip contour", "/edit tip round");
                return true;
            }
            if (Regex.IsMatch(lower, @"\b(?:sharp|square)\b") && !Regex.IsMatch(lower, @"\bsharper\b"))
            {
                resolved = new StudioEditResolvedClause(4, "sharp tip corners", "/edit tip sharp");
                return true;
            }
        }

        // Check whether an explicit numeric quantity was stated in this clause
        var qtyMatch = QuantityTokenRegex.Match(lower);
        if (qtyMatch.Success &&
            double.TryParse(qtyMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double numVal) &&
            double.IsFinite(numVal))
        {
            string rawUnit = qtyMatch.Groups[2].Value.ToLowerInvariant()
                .Replace("\u00B2", "2", StringComparison.Ordinal)
                .Replace("degrees", "deg", StringComparison.Ordinal)
                .Replace("degree", "deg", StringComparison.Ordinal)
                .Replace("\u00B0", "deg", StringComparison.Ordinal);

            bool hasExplicitSign = qtyMatch.Groups[1].Value.StartsWith('+') || qtyMatch.Groups[1].Value.StartsWith('-');
            bool isDeltaWord = hasExplicitSign || Regex.IsMatch(lower, @"\b(?:by|add|increase|decrease|reduce|drop|raise)\b") && !Regex.IsMatch(lower, @"\b(?:to|=)\s*[+-]?\d");
            bool isDecreaseWord = Regex.IsMatch(lower, @"\b(?:decrease|reduce|smaller|narrower|shorter|drop|less|thinner|lower)\b");

            if (TryBuildQuantifiedCommand(target, rail, numVal, rawUnit, hasExplicitSign, isDeltaWord, isDecreaseWord, out string? cmd, out string? summary))
            {
                resolved = new StudioEditResolvedClause(stage, summary!, cmd!);
                return true;
            }
        }

        // Otherwise, verify a comparative / directional word is present -> enter serial inline grilling (Ruling #2)!
        string? direction = DetectComparativeDirection(target, lower);
        if (direction is null)
            return false;

        comparative = new PendingComparativeClause(
            ClauseId: $"cmp-{index}-{target}",
            Target: target,
            Direction: direction,
            Rail: explicitRail,
            CanonicalStage: stage,
            RawText: rawClause);
        return true;
    }

    private static int CanonicalStageOf(string target) => target switch
    {
        "sweep" => 1,
        "span" or "area" or "ar" or "root-chord" or "tip-chord" or "taper" or "tc" or "washout" => 2,
        "straighten" => 3,
        "tip" => 4,
        _ => 2
    };

    private static string? DetectComparativeDirection(string target, string lower)
    {
        if (target == "tip")
        {
            if (Regex.IsMatch(lower, @"\b(?:more\s+rounded|rounder|round|rounded|smooth|smoother)\b"))
                return "rounder";
            if (Regex.IsMatch(lower, @"\bsharper\b"))
                return "sharper";
            return null;
        }
        if (target == "straighten")
        {
            if (Regex.IsMatch(lower, @"\b(?:straighter|straighten|flatter|linear)\b"))
                return "increase";
            return null;
        }
        if (Regex.IsMatch(lower, @"\b(?:smaller|narrower|shorter|thinner|lower|less|tighter|reduce|decrease|forward)\b"))
            return "decrease";
        if (Regex.IsMatch(lower, @"\b(?:larger|wider|bigger|longer|thicker|higher|more|add|increase|swept|aft)\b"))
            return "increase";
        return null;
    }

    private static bool TryBuildQuantifiedCommand(
        string target,
        string rail,
        double numVal,
        string unit,
        bool hasExplicitSign,
        bool isDeltaWord,
        bool isDecreaseWord,
        out string? command,
        out string? summary)
    {
        command = null;
        summary = null;
        double signedVal = (!hasExplicitSign && isDeltaWord && isDecreaseWord && numVal > 0) ? -numVal : numVal;

        switch (target)
        {
            case "tip-chord":
            case "root-chord":
            {
                string u = string.IsNullOrEmpty(unit) ? "mm" : unit;
                if (u is not ("mm" or "cm" or "m" or "%")) return false;
                string tok = isDeltaWord
                    ? string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.##;-0.##;0}{u}")
                    : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(numVal):0.##}{u}");
                command = $"/edit {target} {tok}";
                summary = $"{target} {tok}";
                break;
            }
            case "tip":
            {
                string u = string.IsNullOrEmpty(unit) ? "mm" : unit;
                if (u is not ("mm" or "cm" or "m")) return false;
                string tok = isDeltaWord
                    ? string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.#;-0.#;0}{u}")
                    : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(numVal):0.#}{u}");
                string railFlag = rail is "leading" or "trailing" ? $" --rail {rail}" : " --rail both";
                command = $"/edit tip {tok}{railFlag}";
                summary = $"tip corners {tok}";
                break;
            }
            case "sweep":
            {
                string r = rail == "trailing" ? "trailing" : "leading";
                string tok = string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.##;-0.##;0.0}deg");
                command = $"/edit sweep {tok} --rail {r}";
                summary = $"{r} sweep {tok}";
                break;
            }
            case "straighten":
            {
                string r = rail == "leading" ? "leading" : "trailing";
                double pct = (unit == "%" || numVal > 1.0) ? Math.Abs(numVal) : Math.Abs(numVal) * 100.0;
                if (pct > 100.0) return false;
                string tok = string.Create(CultureInfo.InvariantCulture, $"{pct:0.#}%");
                command = $"/edit straighten {tok} --rail {r}";
                summary = $"{r} straighten {tok}";
                break;
            }
            case "washout":
            {
                double v = (!hasExplicitSign && isDecreaseWord && numVal > 0) ? -numVal : signedVal;
                string tok = string.Create(CultureInfo.InvariantCulture, $"{v:+0.##;-0.##;0.0}deg");
                command = $"/edit washout {tok}";
                summary = $"tip washout {tok}";
                break;
            }
            case "tc":
            {
                string tok = isDeltaWord
                    ? string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.##;-0.##;0}%")
                    : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(numVal):0.##}%");
                command = $"/edit tc {tok}";
                summary = $"root thickness {tok}";
                break;
            }
            case "span":
            {
                string u = string.IsNullOrEmpty(unit) ? (Math.Abs(numVal) > 10 ? "mm" : "m") : unit;
                if (u is not ("mm" or "cm" or "m" or "%")) return false;
                string tok = isDeltaWord
                    ? string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.##;-0.##;0}{u}")
                    : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(numVal):0.##}{u}");
                command = $"/edit span {tok}";
                summary = $"span {tok}";
                break;
            }
            case "area":
            {
                string u = string.IsNullOrEmpty(unit) ? (Math.Abs(numVal) > 5 ? "cm2" : "m2") : unit;
                if (u is not ("cm2" or "m2" or "%")) return false;
                string tok = isDeltaWord
                    ? string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.#;-0.#;0}{u}")
                    : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(numVal):0.#}{u}");
                command = $"/edit area {tok}";
                summary = $"area {tok}";
                break;
            }
            case "ar":
            {
                string u = unit == "%" ? "%" : "";
                string tok = isDeltaWord
                    ? string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.##;-0.##;0}{u}")
                    : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(numVal):0.##}{u}");
                command = $"/edit ar {tok}";
                summary = $"aspect ratio {tok}";
                break;
            }
            case "taper":
            {
                string u = unit == "%" ? "%" : "";
                string tok = isDeltaWord
                    ? string.Create(CultureInfo.InvariantCulture, $"{signedVal:+0.##;-0.##;0}{u}")
                    : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(numVal):0.##}{u}");
                command = $"/edit taper {tok}";
                summary = $"taper {tok}";
                break;
            }
            default:
                return false;
        }

        return StudioSlashCommandParser.Parse(command).IsValid;
    }

    private static StudioEditGrillQuestion BuildQuestionForPending(
        PendingComparativeClause clause,
        int questionOrdinal,
        int totalQuestions,
        byte[] baseSource,
        IReadOnlyList<StudioEditResolvedClause> settledSoFar)
    {
        byte[] stagedBytes = TrySimulateClauses(baseSource, settledSoFar, out byte[] simBytes, out _, out _)
            ? simBytes
            : baseSource;

        var guide = GuidedNextActions.Snapshot(stagedBytes, "staged", false, false, null);
        var tipState = TipCornerState.Of(stagedBytes);

        string prompt;
        string customHint;
        var options = new List<StudioEditGrillOption>(3);

        switch (clause.Target)
        {
            case "tip-chord":
            {
                double curMm = guide.TipFlatEdgeMeters * 1000.0;
                double minFloorMm = Math.Max(guide.MinTipChordMeters * 1000.0 + 1.0, 6.0);
                double[] factors = clause.Direction == "decrease" ? [0.85, 0.75, 0.65] : [1.15, 1.25, 1.40];
                string[] tags = clause.Direction == "decrease"
                    ? ["Modest taper (-15%)", "Medium taper (-25%)", "Strong taper (-35%)"]
                    : ["Modest widening (+15%)", "Medium widening (+25%)", "Strong widening (+40%)"];

                for (int i = 0; i < 3; i++)
                {
                    double targetMm = Math.Max(minFloorMm, Math.Round(curMm * factors[i], 1));
                    string cmd = string.Create(CultureInfo.InvariantCulture, $"/edit tip-chord {targetMm:F1}mm");
                    options.Add(new StudioEditGrillOption(
                        i + 1,
                        $"opt-{i + 1}",
                        string.Create(CultureInfo.InvariantCulture, $"{tags[i]} -> {targetMm:F1} mm tip chord"),
                        cmd));
                }
                prompt = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Tip chord is currently {curMm:F1} mm (floor {guide.MinTipChordMeters * 1000.0:F1} mm). Choose target tip chord:");
                customHint = "Pick 1-3 or enter a length/delta (for example 34mm or -15%).";
                break;
            }
            case "root-chord":
            {
                double curMm = guide.RootChordMeters * 1000.0;
                double[] factors = clause.Direction == "decrease" ? [0.92, 0.85, 0.78] : [1.08, 1.15, 1.25];
                for (int i = 0; i < 3; i++)
                {
                    double targetMm = Math.Round(curMm * factors[i], 1);
                    string cmd = string.Create(CultureInfo.InvariantCulture, $"/edit root-chord {targetMm:F1}mm");
                    options.Add(new StudioEditGrillOption(
                        i + 1,
                        $"opt-{i + 1}",
                        string.Create(CultureInfo.InvariantCulture, $"{targetMm:F1} mm root chord"),
                        cmd));
                }
                prompt = string.Create(CultureInfo.InvariantCulture, $"Root chord is currently {curMm:F1} mm. Choose target root chord:");
                customHint = "Pick 1-3 or enter a length/delta (for example 110mm or -10%).";
                break;
            }
            case "tip":
            {
                double maxLeMm = Math.Floor((tipState?.LeadingMaxRadiusMeters ?? 0.015) * 10000.0) / 10.0;
                double maxTeMm = Math.Floor((tipState?.TrailingMaxRadiusMeters ?? 0.010) * 10000.0) / 10.0;
                double maxBothMm = Math.Max(1.0, Math.Min(maxLeMm, maxTeMm));

                if (clause.Direction == "sharper")
                {
                    double halfMm = Math.Max(0.0, Math.Round((guide.LeadingCornerRadiusMeters * 1000.0) * 0.5, 1));
                    options.Add(new StudioEditGrillOption(1, "opt-1", "Sharp corners (0.0 mm)", "/edit tip sharp"));
                    options.Add(new StudioEditGrillOption(2, "opt-2", string.Create(CultureInfo.InvariantCulture, $"Small 3.0 mm corner blend"), string.Create(CultureInfo.InvariantCulture, $"/edit tip {Math.Min(3.0, maxBothMm):F1}mm --rail both")));
                    options.Add(new StudioEditGrillOption(3, "opt-3", string.Create(CultureInfo.InvariantCulture, $"Half current radius ({Math.Min(halfMm, maxBothMm):F1} mm)"), string.Create(CultureInfo.InvariantCulture, $"/edit tip {Math.Min(Math.Max(1.5, halfMm), maxBothMm):F1}mm --rail both")));
                }
                else
                {
                    double subtleMm = Math.Round(Math.Min(5.0, maxBothMm * 0.45), 1);
                    double mediumMm = Math.Round(Math.Min(9.0, maxBothMm * 0.75), 1);
                    subtleMm = Math.Max(1.0, subtleMm);
                    mediumMm = Math.Max(subtleMm, mediumMm);

                    string railFlag = clause.Rail is "leading" or "trailing" ? $" --rail {clause.Rail}" : " --rail both";
                    options.Add(new StudioEditGrillOption(
                        1,
                        "opt-1",
                        "Balanced rounded corners (12 / 8 mm target, fitted to tip chord)",
                        "/edit tip radius"));
                    options.Add(new StudioEditGrillOption(
                        2,
                        "opt-2",
                        string.Create(CultureInfo.InvariantCulture, $"Symmetric {mediumMm:F1} mm corner blend"),
                        string.Create(CultureInfo.InvariantCulture, $"/edit tip {mediumMm:F1}mm{railFlag}")));
                    options.Add(new StudioEditGrillOption(
                        3,
                        "opt-3",
                        "Full round tip contour (tangent arc across tip)",
                        "/edit tip round"));
                }
                prompt = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Tip corners are currently {guide.TipCornerShape} (max symmetric radius {maxBothMm:F1} mm on staged tip). Choose tip rounding:");
                customHint = "Pick 1-3 or enter a corner radius in mm (for example 7mm, radius, or round).";
                break;
            }
            case "sweep":
            {
                string r = clause.Rail == "trailing" ? "trailing" : "leading";
                double sign = clause.Direction == "decrease" ? -1.0 : 1.0;
                double[] degs = [2.0 * sign, 3.5 * sign, 5.0 * sign];
                string[] labels = ["Subtle", "Moderate", "Pronounced"];
                for (int i = 0; i < 3; i++)
                {
                    string tok = string.Create(CultureInfo.InvariantCulture, $"{degs[i]:+0.0;-0.0;0.0}deg");
                    options.Add(new StudioEditGrillOption(
                        i + 1,
                        $"opt-{i + 1}",
                        string.Create(CultureInfo.InvariantCulture, $"{labels[i]} {r}-edge sweep ({tok})"),
                        $"/edit sweep {tok} --rail {r}"));
                }
                prompt = $"Choose how much sweep to apply on the {r} edge:";
                customHint = "Pick 1-3 or enter a sweep angle in degrees (for example +3deg or -2deg).";
                break;
            }
            case "straighten":
            {
                string r = clause.Rail == "leading" ? "leading" : "trailing";
                int[] pcts = [65, 85, 100];
                string[] labels = ["Partial straighten (65%)", "Mostly linear taper (85%)", "Straight root-to-tip line (100%)"];
                for (int i = 0; i < 3; i++)
                {
                    options.Add(new StudioEditGrillOption(
                        i + 1,
                        $"opt-{i + 1}",
                        labels[i],
                        $"/edit straighten {pcts[i]}% --rail {r}"));
                }
                prompt = $"Choose how far to straighten the {r} edge toward a straight root-to-tip line:";
                customHint = "Pick 1-3 or enter a percentage from 0% to 100% (for example 80%).";
                break;
            }
            case "washout":
            {
                double sign = clause.Direction == "decrease" ? 1.0 : -1.0; // "more washout" = more negative tip twist
                double[] degs = [0.5 * sign, 1.0 * sign, 1.8 * sign];
                for (int i = 0; i < 3; i++)
                {
                    string tok = string.Create(CultureInfo.InvariantCulture, $"{degs[i]:+0.0;-0.0;0.0}deg");
                    options.Add(new StudioEditGrillOption(i + 1, $"opt-{i + 1}", $"Adjust tip washout by {tok}", $"/edit washout {tok}"));
                }
                prompt = "Choose tip washout twist adjustment:";
                customHint = "Pick 1-3 or enter degrees (for example -0.8deg).";
                break;
            }
            case "tc":
            {
                double sign = clause.Direction == "decrease" ? -1.0 : 1.0;
                double[] deltas = [0.5 * sign, 1.0 * sign, 1.8 * sign];
                for (int i = 0; i < 3; i++)
                {
                    string tok = string.Create(CultureInfo.InvariantCulture, $"{deltas[i]:+0.0;-0.0;0.0}%");
                    options.Add(new StudioEditGrillOption(i + 1, $"opt-{i + 1}", $"Root thickness {tok}", $"/edit tc {tok}"));
                }
                prompt = "Choose root thickness ratio change:";
                customHint = "Pick 1-3 or enter a percentage (for example 11.2% or +0.8%).";
                break;
            }
            case "span":
            {
                double curMm = guide.SpanMeters * 1000.0;
                double sign = clause.Direction == "decrease" ? -1.0 : 1.0;
                double[] deltas = [25.0 * sign, 50.0 * sign, 80.0 * sign];
                for (int i = 0; i < 3; i++)
                {
                    double targetMm = Math.Max(350.0, curMm + deltas[i]);
                    options.Add(new StudioEditGrillOption(
                        i + 1,
                        $"opt-{i + 1}",
                        string.Create(CultureInfo.InvariantCulture, $"{targetMm:0} mm span ({deltas[i]:+0;-0;0} mm)"),
                        string.Create(CultureInfo.InvariantCulture, $"/edit span {targetMm:0}mm")));
                }
                prompt = string.Create(CultureInfo.InvariantCulture, $"Span is currently {curMm:0} mm. Choose target span:");
                customHint = "Pick 1-3 or enter span in mm (for example 860mm or -40mm).";
                break;
            }
            case "area":
            {
                double curCm2 = guide.AreaSquareMeters * 1e4;
                double sign = clause.Direction == "decrease" ? -1.0 : 1.0;
                double[] deltas = [40.0 * sign, 80.0 * sign, 130.0 * sign];
                for (int i = 0; i < 3; i++)
                {
                    double targetCm2 = Math.Max(250.0, curCm2 + deltas[i]);
                    options.Add(new StudioEditGrillOption(
                        i + 1,
                        $"opt-{i + 1}",
                        string.Create(CultureInfo.InvariantCulture, $"{targetCm2:0} cm2 area ({deltas[i]:+0;-0;0} cm2)"),
                        string.Create(CultureInfo.InvariantCulture, $"/edit area {targetCm2:0}cm2")));
                }
                prompt = string.Create(CultureInfo.InvariantCulture, $"Projected area is currently {curCm2:0} cm2. Choose target area:");
                customHint = "Pick 1-3 or enter area in cm2 (for example 740cm2 or -50cm2).";
                break;
            }
            default: // ar or taper
            {
                if (clause.Target == "taper")
                {
                    double curTaper = guide.TipFlatEdgeMeters / Math.Max(1e-6, guide.RootChordMeters);
                    double[] mults = clause.Direction == "decrease" ? [0.85, 0.75, 0.65] : [1.15, 1.25, 1.35];
                    for (int i = 0; i < 3; i++)
                    {
                        double t = Math.Clamp(curTaper * mults[i], 0.08, 0.95);
                        options.Add(new StudioEditGrillOption(
                            i + 1,
                            $"opt-{i + 1}",
                            string.Create(CultureInfo.InvariantCulture, $"Taper ratio {t:0.00}"),
                            string.Create(CultureInfo.InvariantCulture, $"/edit taper {t:0.00}")));
                    }
                    prompt = string.Create(CultureInfo.InvariantCulture, $"Taper ratio is currently {curTaper:0.00}. Choose target taper ratio:");
                    customHint = "Pick 1-3 or enter taper ratio (for example 0.28).";
                }
                else
                {
                    double curAr = guide.AspectRatio;
                    double sign = clause.Direction == "decrease" ? -1.0 : 1.0;
                    double[] deltas = [0.5 * sign, 1.0 * sign, 1.6 * sign];
                    for (int i = 0; i < 3; i++)
                    {
                        double ar = Math.Max(3.0, curAr + deltas[i]);
                        options.Add(new StudioEditGrillOption(
                            i + 1,
                            $"opt-{i + 1}",
                            string.Create(CultureInfo.InvariantCulture, $"Aspect ratio {ar:0.00}"),
                            string.Create(CultureInfo.InvariantCulture, $"/edit ar {ar:0.00}")));
                    }
                    prompt = string.Create(CultureInfo.InvariantCulture, $"Aspect ratio is currently {curAr:0.00}. Choose target aspect ratio:");
                    customHint = "Pick 1-3 or enter aspect ratio (for example 8.8).";
                }
                break;
            }
        }

        return new StudioEditGrillQuestion(
            QuestionId: clause.ClauseId,
            QuestionOrdinal: questionOrdinal,
            TotalQuestions: totalQuestions,
            TargetSummary: clause.Target,
            Prompt: prompt,
            Options: options,
            CustomHint: customHint);
    }

    private static bool TryCompileCustomGrillAnswer(
        PendingComparativeClause clause,
        string rawAnswer,
        out string? command,
        out string? label,
        out string? error)
    {
        command = null;
        label = null;
        error = null;

        string lower = rawAnswer.Trim().ToLowerInvariant();
        if (lower.StartsWith("/edit ", StringComparison.Ordinal) || lower.StartsWith("/tweak ", StringComparison.Ordinal))
        {
            var direct = StudioSlashCommandParser.Parse(rawAnswer.Trim());
            if (direct.IsValid)
            {
                command = rawAnswer.Trim();
                label = command;
                return true;
            }
            error = direct.ErrorMessage;
            return false;
        }

        if (clause.Target == "tip" && lower is "sharp" or "radius" or "round")
        {
            command = $"/edit tip {lower}";
            label = $"tip corners {lower}";
            return true;
        }

        var m = QuantityTokenRegex.Match(lower);
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
        {
            error = $"Enter 1, 2, or 3, or a numeric value for {clause.Target}.";
            return false;
        }

        string unit = m.Groups[2].Value.ToLowerInvariant()
            .Replace("\u00B2", "2", StringComparison.Ordinal)
            .Replace("degrees", "deg", StringComparison.Ordinal)
            .Replace("degree", "deg", StringComparison.Ordinal)
            .Replace("\u00B0", "deg", StringComparison.Ordinal);
        bool hasSign = m.Groups[1].Value.StartsWith('+') || m.Groups[1].Value.StartsWith('-');
        string rail = clause.Rail ?? (clause.Target == "straighten" ? "trailing" : clause.Target == "sweep" ? "leading" : "both");

        if (TryBuildQuantifiedCommand(clause.Target, rail, num, unit, hasSign, hasSign, clause.Direction == "decrease", out command, out label))
            return true;

        error = $"Value '{rawAnswer}' is not a valid unit or range for {clause.Target}.";
        return false;
    }
}
