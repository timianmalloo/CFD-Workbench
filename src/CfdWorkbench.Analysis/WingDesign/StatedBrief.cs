using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// What the person states on the size and the tip of the wing, from every place where it can stand: the words, and the requirements with
/// the answers to the questions (FR-357). Who holds a wing against the brief takes the limits from here and gives them to <see cref="WingLimits"/>.
/// </summary>
public sealed record StatedBrief(IReadOnlyList<WingLimit> Limits, WingRoundingRequest? Rounding)
{
    /// <summary>
    /// The words say each limit as it was typed. The requirements add the sizes that the words do not name, and a later answer
    /// (<see cref="GrillTreeEngine.Answer"/>) takes the place of what it speaks of (<see cref="WingLimit.GivesWayTo"/>).
    /// </summary>
    public static StatedBrief Of(WingRequest? words, IReadOnlyList<FoilReqConstraint>? requirements) => Of(words, requirements, _ => false);

    private static StatedBrief Of(WingRequest? words, IReadOnlyList<FoilReqConstraint>? requirements, Func<FoilReqConstraint, bool> isLater)
    {
        // A later size with the value of the words is no other size, and the words say it more exactly.
        bool Said(WingLimit limit) => words?.Limits.Any(w => w.Kind == limit.Kind && Math.Abs(w.Value - limit.Value) < 1e-6) == true;
        var held = (requirements ?? []).SelectMany(c => StatedSizes.Of(c).Select(l => (Limit: l, Answer: c.Tag.Rationale == GrillTreeEngine.Answer || isLater(c) && !Said(l)))).ToArray();
        WingLimit[] answers = [.. held.Where(h => h.Answer).Select(h => h.Limit)];
        WingLimit[] typed = [.. words?.Limits ?? []];
        WingLimit[] before = [.. typed, .. held.Where(h => !h.Answer && typed.All(l => l.Kind != h.Limit.Kind)).Select(h => h.Limit)];
        return new([.. before.Where(l => !answers.Any(l.GivesWayTo)), .. answers], words?.Rounding);
    }

    /// <summary>The brief of a notebook candidate: the requirement version that it was made for, and the words which that version grew from.</summary>
    public static StatedBrief Of(NotebookSessionRecord session, string reqVersionId)
    {
        ArgumentNullException.ThrowIfNull(session);
        RequirementSpecVersion? Version(string? id) => session.Requirements.FirstOrDefault(r => r.ReqVersionId == id);
        static IReadOnlyList<FoilReqConstraint> Sizes(RequirementSpecVersion? version) => version is null ? [] : FoilReqParser.Parse(NotebookRecords.JoinChunks(version.DslLines)).Document?.Envelope ?? [];
        var now = Sizes(Version(reqVersionId));
        for (var from = Version(reqVersionId); from is not null; from = Version(from.ParentReqVersionId))
            if (session.Turns.LastOrDefault(t => t.Kind == "user-prompt" && t.ReqVersionId == from.ReqVersionId) is { } typed)
            {
                // What changed since the version of the words was answered later, in an older project too.
                var first = Sizes(from);
                return Of(Read(NotebookRecords.JoinChunks(typed.BodyLines)), now, c => !first.Contains(c));
            }
        return Of(null, now);
    }

    /// <summary>The brief of a project: of its Studio, else of its notebook. Without limits when it has neither.</summary>
    public static StatedBrief Of(AuthoringSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.ReadStudioSession() is { FoilReqs.Count: > 0 } studio)
            return Of(Read(studio.Turns.LastOrDefault(t => t.Kind == StudioRecords.BriefWordsKind) is { } words ? StudioRecords.JoinChunks(words.BodyLines) : null),
                FoilReq2Parser.Parse(StudioRecords.JoinChunks(studio.FoilReqs[^1].DslLines)).Document?.Envelope);
        return session.ReadNotebookSession() is { Requirements.Count: > 0 } notebook ? Of(notebook, notebook.Requirements[^1].ReqVersionId) : new([], null);
    }

    /// <summary>The words as limits. Words that cannot be read have none; the requirements made from them still count.</summary>
    public static WingRequest? Read(string? words)
    {
        if (string.IsNullOrWhiteSpace(words)) return null;
        try { return WingRequestReader.Read(words); }
        catch (ContractError) { return null; }
    }

    /// <summary>Without the sizes that a flag names, and the aspect ratio that follows from them.</summary>
    public StatedBrief Without(StudioWingBriefArgs typed) => this with
    {
        Limits = [.. Limits.Where(l => !(typed.MaxSpanM is not null && l.Kind is WingLimitKind.Span or WingLimitKind.AspectRatio) &&
            !(typed.TargetAreaM2 is not null && l.Kind is WingLimitKind.Area or WingLimitKind.AspectRatio) && !(typed.Taper is not null && l.Kind is WingLimitKind.TipChord or WingLimitKind.TipChordRatio))]
    };

    /// <summary>The sizes that were typed as flags. A recipe is planned to them; a wing that a model made is held against them.</summary>
    public static IReadOnlyList<WingLimit> Flags(StudioWingBriefArgs typed)
    {
        var limits = new List<WingLimit>();
        if (typed.MaxSpanM is { } span) limits.Add(new(WingLimitKind.Span, WingLimitRelation.AtMost, Math.Round(span * 1000, 3), ""));
        if (typed.TargetAreaM2 is { } area) limits.Add(new(WingLimitKind.Area, WingLimitRelation.About, Math.Round(area * 1e4, 3), ""));
        if (typed.Taper is { } taper) limits.Add(new(WingLimitKind.TipChordRatio, WingLimitRelation.About, Math.Round(taper * 100, 4), ""));
        return limits;
    }

    /// <summary>The requirements that a model read from new words, with the answers that the person gave before and that the words did not replace.</summary>
    public static IReadOnlyList<FoilReqConstraint> WithAnswers(IReadOnlyList<FoilReqConstraint> read, IReadOnlyList<FoilReqConstraint>? before)
    {
        FoilReqConstraint[] answers = [.. (before ?? []).Where(c => c.Tag.Rationale == GrillTreeEngine.Answer)];
        if (answers.Length == 0) return read;
        var all = read.ToList();
        foreach (var answer in answers) StatedSizes.Answer(all, answer);
        return all;
    }
}
