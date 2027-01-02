using System.Globalization;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>
/// The rules of three proof gates, shared by the window and the console (items 29 and 16): P1 is met only with every tension of the brief
/// resolved or kept as flagged, P2 only after sizing ran on certified geometry, and a met P5 is shown met only while its table agrees
/// with its plots and the verdict's numerals are grounded. Pure: each rule reads its inputs and stores nothing.
/// </summary>
public static class StudioGateRules
{
    /// <summary>
    /// Each tension the brief's validator raises, the grill question whose designer-recorded skip keeps it as flagged, and its plain name.
    /// A tension with no question (or without an explicit <c>@skipped</c> recorded on its grill question) has no flag the designer gave
    /// (Ruling 350 A(b), FR-131), so P1 stays unmet until the designer answers or flags it in the grill or resolves the tension.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (string? QuestionId, string Name)> Tensions =
        new Dictionary<string, (string?, string)>(StringComparer.Ordinal)
        {
            [FoilReqValidator.PhysicsTensionCode] = (GrillTreeEngine.Q2PhysicsTensionId, "takeoff lift"),
            [FoilReq2Validator.StiffnessTensionCode] = (GrillTreeEngine.StiffnessTensionId, "stiffness"),
        };

    /// <summary>
    /// P1 for <paramref name="brief"/>: met when it validates and every tension is either resolved (the validator no longer raises it) or
    /// kept as flagged (its grill question was skipped, <c>@skipped</c>); clarifying otherwise, naming what is open.
    /// </summary>
    public static (StudioProofStatus Status, string Summary) P1(FoilReq2Document brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var validation = FoilReq2Validator.Validate(brief);
        if (validation.HasBlockingError) return (StudioProofStatus.Clarifying, StudioGateCopy.P1BriefError);
        var open = new List<string>();
        int flagged = 0;
        foreach (var finding in validation.Findings)
        {
            if (!Tensions.TryGetValue(finding.Code, out var tension)) continue;
            if (tension.QuestionId is { } question && brief.OpenQuestions.Any(q => q.Id == question && q.State == "@skipped")) flagged++;
            else if (!open.Contains(tension.Name)) open.Add(tension.Name);
        }
        if (open.Count > 0) return (StudioProofStatus.Clarifying, StudioGateCopy.P1TensionOpen(string.Join(" and ", open)));
        return (StudioProofStatus.Met, flagged > 0 ? StudioGateCopy.P1MetFlagged(flagged) : StudioGateCopy.P1Met);
    }

    /// <summary>P2 for the active revision: refused without certified geometry, clarifying until sizing ran for it, met after.</summary>
    public static (StudioProofStatus Status, string Summary) P2(bool geometryCertified, bool sizingRan) =>
        !geometryCertified ? (StudioProofStatus.Refused, StudioGateCopy.P2NotCertified)
        : !sizingRan ? (StudioProofStatus.Clarifying, StudioProofLedger.P2SizingNotRun)
        : (StudioProofStatus.Met, StudioGateCopy.P2Met);

    /// <summary>The kind of the turn that records a revised brief answer (UX-STU-3); the results before it are out of date.</summary>
    public const string RevisedAnswerTurnKind = "grill-revise";

    /// <summary>The kind of the turn that records a revised simulation-setup answer (FR-132, Ruling 350 A(d)); downstream gates before it are out of date.</summary>
    public const string RevisedSimAnswerTurnKind = "sim-revise";

    /// <summary>P2 as shown for the open revision: the rule on its certification and whether sizing ran for it, bound to its surface.</summary>
    public static StudioProofState WithP2(StudioProofState state, bool geometryCertified, bool sizingRan)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (string.IsNullOrEmpty(state.CurrentSurfaceHash)) return state;
        var (status, summary) = P2(geometryCertified, sizingRan);
        var gates = state.Gates
            .Select(g => g.GateId == StudioProofGateIds.P2
                ? g with { Status = status, Summary = summary, IsStale = false, BoundSurfaceHash = state.CurrentSurfaceHash }
                : g)
            .ToArray();
        return StudioProofLedger.Of(state.CurrentSurfaceHash, gates);
    }

    /// <summary>
    /// UX-STU-3 &amp; FR-132 (Ruling 350 A(d)): a revised brief or simulation-setup answer leaves the downstream gates before it out of date.
    /// Derived from the record (DM7): a met P3, P4 or P5 whose latest fact is older than the latest <see cref="RevisedAnswerTurnKind"/> or
    /// <see cref="RevisedSimAnswerTurnKind"/> turn is shown out of date. Nothing is stored for it.
    /// </summary>
    public static StudioProofState WithRevisedAnswers(StudioProofState state, StudioSessionRecord? record)
    {
        ArgumentNullException.ThrowIfNull(state);
        var revisedTurn = record?.Turns.LastOrDefault(t => t.Kind is RevisedAnswerTurnKind or RevisedSimAnswerTurnKind);
        if (revisedTurn is null) return state;
        var at = revisedTurn.UtcTimestamp;
        string summary = revisedTurn.Kind == RevisedSimAnswerTurnKind
            ? StudioGateCopy.OutOfDateAfterSimRevision
            : StudioGateCopy.OutOfDateAfterRevision;
        bool Before(string gateId) => record!.ProofFacts.LastOrDefault(f => f.GateId == gateId) is { } fact && fact.UtcTimestamp < at;
        var gates = state.Gates
            .Select(g => g.Status == StudioProofStatus.Met && g.GateId is StudioProofGateIds.P3 or StudioProofGateIds.P4 or StudioProofGateIds.P5 && Before(g.GateId)
                ? g with { Status = StudioProofStatus.OutOfDate, Summary = summary, IsStale = true }
                : g)
            .ToArray();
        return StudioProofLedger.Of(state.CurrentSurfaceHash, gates);
    }

    /// <summary>
    /// P5 as shown: a met P5 stays met only while the table shows the plotted values exactly (<paramref name="parityMismatches"/> empty) and
    /// the verdict quotes no number that the table and the results do not hold (<paramref name="ungroundedNumerals"/> empty). Otherwise
    /// it is clarifying with the reason. The stored fact is not changed: this is worked out on every refresh.
    /// </summary>
    public static StudioProofState WithP5Check(StudioProofState state, IReadOnlyList<string> parityMismatches, IReadOnlyList<string> ungroundedNumerals, bool verdictStands = true)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(parityMismatches);
        ArgumentNullException.ThrowIfNull(ungroundedNumerals);
        if (parityMismatches.Count == 0 && ungroundedNumerals.Count == 0 && verdictStands) return state;
        if (!state.Gates.Any(g => g.GateId == StudioProofGateIds.P5 && g.Status == StudioProofStatus.Met)) return state;
        string summary = parityMismatches.Count > 0 ? StudioGateCopy.P5TableDiffers : ungroundedNumerals.Count > 0 ? StudioGateCopy.P5Ungrounded(ungroundedNumerals) : StudioGateCopy.P5NoVerdict;
        var gates = state.Gates
            .Select(g => g.GateId == StudioProofGateIds.P5 ? g with { Status = StudioProofStatus.Clarifying, Summary = summary } : g)
            .ToArray();
        return StudioProofLedger.Of(state.CurrentSurfaceHash, gates);
    }
}

/// <summary>The gates' words (DESIGN.md COPY-1335 to COPY-1343 and COPY-1347; COPY-1340 is <see cref="StudioProofLedger.P2SizingNotRun"/>).</summary>
public static class StudioGateCopy
{
    public const string P1BriefError = "The brief has a value to fix before its requirements are met."; // COPY-1335

    public static string P1TensionOpen(string names) => names.Contains(" and ", StringComparison.Ordinal)
        ? $"The brief's {names} tensions are open: answer their questions, skip them to keep them flagged, or change a target." // COPY-1336
        : $"The brief's {names} tension is open: answer its question, skip it to keep it flagged, or change a target.";

    public const string P1Met = "Design brief recorded; no tension is open."; // COPY-1337

    public static string P1MetFlagged(int count) => count == 1
        ? "Design brief recorded; 1 tension is kept as flagged." // COPY-1338
        : string.Create(CultureInfo.InvariantCulture, $"Design brief recorded; {count} tensions are kept as flagged.");

    public const string P2Met = "Geometry passed its shape checks and sizing ran for this revision."; // COPY-1339

    public const string P2NotCertified = "Geometry has not passed its shape checks."; // COPY-1341

    public const string P5TableDiffers = "The table does not show the plotted values exactly; the verdict waits until they agree."; // COPY-1342

    public const string P5NoVerdict = "The verdict does not stand yet, so its numbers are not checked against the results."; // COPY-2318

    public static string P5Ungrounded(IReadOnlyList<string> numerals) =>
        $"The verdict quotes {string.Join(", ", numerals)}, which the table and the results do not show."; // COPY-1343

    public const string OutOfDateAfterRevision = "Out of date: a brief answer was revised after this result."; // COPY-1347

    public const string OutOfDateAfterSimRevision = "Out of date: a simulation setup answer was revised after this result."; // COPY-1600
}
