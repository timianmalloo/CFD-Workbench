using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>
/// The drafts of a native council as rows of the candidate table (FR-356). Each one is measured on this computer by
/// <see cref="WingSourceEvaluator"/> against the brief of the person. Nothing here applies a wing or asks a provider.
/// </summary>
public static class CouncilDrafts
{
    public const string NotBuiltCode = "WING-DRAFT-NOT-BUILT", NotHeldCode = "WING-DRAFT-NOT-HELD", NotMeasuredCode = "WING-DRAFT-NOT-MEASURED";

    /// <summary>What holds the brief comes first, then what misses a wish, a limit or a speed, then what is no wing. Equal ones keep the order of the review.</summary>
    /// <param name="began">Told the number of the draft that is measured next, and how many there are.</param>
    /// <param name="cancellation">Ends the measuring. A draft that was not reached says so, and none is lost.</param>
    public static IReadOnlyList<WingGoalSeekCandidateResult> Measure(WingDesignBrief brief, WingCouncilReport report, int workers, Action<int, int>? began, CancellationToken cancellation, WingSourceEvaluator? evaluator = null)
    {
        var drafts = CouncilDesignReview.Read(report, CancellationToken.None).Where(d => d.FoilDsl.Length > 0).ToArray();
        if (drafts.Length == 0) return [];
        WingDraftSetup? setup = null;
        string? refused = null;
        try { setup = WingDraftSetup.Of(brief); }
        catch (ContractError error) { refused = error.Reason; }
        evaluator ??= new WingSourceEvaluator();
        var measured = new Dictionary<string, WingDraftAssessment>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<WingGoalSeekCandidateResult>();
        for (int i = 0; i < drafts.Length; i++)
        {
            var draft = drafts[i];
            string name = $"{draft.Provider}-{draft.Stage}".ToLowerInvariant(), slug = name;
            for (int n = 2; !used.Add(slug); n++) slug = $"{name}-{n}";
            WingDraftAssessment? assessment = null;
            string? why = refused;
            if (setup is not null && !measured.TryGetValue(draft.FoilDsl, out assessment))
                try
                {
                    began?.Invoke(i + 1, drafts.Length);
                    measured[draft.FoilDsl] = assessment = evaluator.Evaluate(setup, draft.FoilDsl, workers, cancellation);
                }
                catch (Exception) when (cancellation.IsCancellationRequested) { why = "you stopped the check"; }
                // Whatever fails here fails for this draft alone: its text was paid for, and the others are measured.
                catch (Exception error) when (error is not OutOfMemoryException) { why = Cause(error); }
            string title = $"{draft.Provider} {draft.Model}, {draft.Stage}";
            try { rows.Add(Row(brief, draft, slug, title, assessment, why)); }
            catch (Exception error) when (error is not OutOfMemoryException) { rows.Add(Bare(brief, draft, slug, title, Cause(error))); }
        }
        return [.. rows.OrderBy(r => r.Feasible ? r.Misses : r.RefusalCode == NotBuiltCode ? 4 : 3)];
    }

    /// <summary>It carries the load at every speed, and it misses nothing that the person stated.</summary>
    public static bool HoldsBrief(WingGoalSeekCandidateResult draft) => draft is { Feasible: true, Misses: 0 };

    /// <summary>The line of the receipt (COPY-2950).</summary>
    public static string Summary(IReadOnlyList<WingGoalSeekCandidateResult> drafts) => drafts.Count(HoldsBrief) is var holds
        ? string.Create(CultureInfo.InvariantCulture, $"{holds} of {drafts.Count} {(drafts.Count == 1 ? "draft" : "drafts")} {(holds == 1 ? "holds" : "hold")} your brief, by an estimate of Workbench on this computer. Compare them below; you choose whether one is applied.") : "";

    /// <summary>The words of the first cause: parallel work wraps it.</summary>
    public static string Cause(Exception error)
    {
        while (error is AggregateException { InnerExceptions: [var first, ..] }) error = first;
        return (error is ContractError { Reason: { Length: > 0 } reason } ? reason : error.Message).TrimEnd('.');
    }

    /// <summary>A draft whose own row cannot be worked out: its text, and why there is no more.</summary>
    private static WingGoalSeekCandidateResult Bare(WingDesignBrief brief, CouncilDesignReview draft, string slug, string title, string why) => new(null, false, NotMeasuredCode,
        $"This draft was not measured: {why.TrimEnd('.')}.", slug, slug, title, [], default, default, double.NaN, double.NaN, double.NaN, double.NaN, null, null, [],
        new Tier2ProxyMetrics(0, 0, 0, 0, 0, null, "not in this estimate"), new ExploitationGuardVerdict(false, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, [], []), [],
        draft.Geometry?.SourceBlake3 ?? "", "", WingReportModels.ChunkBytes(Encoding.UTF8.GetBytes(draft.FoilDsl))) { CouncilDraft = true, GaveWay = WingLimits.AllMissed(WingLimits.Of(brief)), Holds = [] };

    private static WingGoalSeekCandidateResult Row(WingDesignBrief brief, CouncilDesignReview draft, string slug, string title, WingDraftAssessment? assessment, string? why)
    {
        byte[] source = Encoding.UTF8.GetBytes(draft.FoilDsl);
        bool built = draft.Geometry is { Certified: true, SurfaceHash: not null };
        var size = built ? WingEstimates.From(source, "draft", 0) : null;
        var points = assessment?.Points ?? [];
        // The mean stands over the speeds that have a drag only where the others are above the section data, as for a recipe.
        bool drag = points.Count > 0 && points.All(p => p.Drag != WingDragState.NotAssessed) && assessment!.MeanDragNcrit2Newtons is not null;
        double low = drag ? assessment!.MeanDragNcrit2Newtons!.Value : double.NaN, high = drag ? assessment!.MeanDragNcrit4Newtons!.Value : double.NaN;
        var (code, reason) = !built && draft.Geometry!.Status != NotMeasuredCode ? (NotBuiltCode, NotBuilt(draft.Geometry))
            : !built || assessment is null ? (NotMeasuredCode, $"This draft was not measured: {(why ?? "no reason was given").TrimEnd('.')}.")
            : Refusal(assessment) is { Length: > 0 } words ? (NotHeldCode, words) : (null, (string?)null);
        return new WingGoalSeekCandidateResult(null, code is null, code, reason, slug, slug, title, [], default, default,
            Math.Max(low, high), low, high, double.NaN, null, null, [],
            new Tier2ProxyMetrics(0, 0, 0, 0, 0, null, "not in this estimate"),
            assessment?.Guard ?? new ExploitationGuardVerdict(code is null, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, [], []), [],
            draft.Geometry!.SourceBlake3, draft.Geometry.SurfaceHash ?? "", WingReportModels.ChunkBytes(source),
            SpeedNotes: [.. points.Where(p => p.Drag == WingDragState.AboveRange).Select(p => new WingSpeedNote(p.SpeedKn, WingSpeedState.NoDrag))])
        {
            CouncilDraft = true,
            GaveWay = size is null ? null : WingLimits.Missed(WingLimits.Of(brief), size),
            Holds = size is null ? [] : WingLimits.Held(WingLimits.Of(brief), size),
            TipStaysSharp = built && WingLimits.LacksRounding(brief.StatedRounding, source),
            DraftMargin = points.Where(p => p.CavitationMargin is not null).Select(p => ((double, double)?)(p.CavitationMargin!.Value, p.SpeedKn)).MinBy(p => p!.Value.Item1)
        };
    }

    private static string NotBuilt(CouncilSourceAssessment check) => "This draft cannot be built" +
        (check.Fault is { } fault ? $": {fault.Text.TrimEnd('.')}." : $" ({check.Status}).");

    /// <summary>Why the estimate does not carry a draft, one sentence for each cause. A missed limit has a line of its own and is not among them.</summary>
    internal static string Refusal(WingDraftAssessment a)
    {
        var lines = new List<string>();
        foreach (var cause in a.Reasons.Where(r => r.Code != "limit").GroupBy(r => r.Code))
        {
            double[] speeds = [.. cause.Select(r => r.SpeedKn).OfType<double>()];
            string at = speeds.Length == 0 ? "" : string.Join(", ", speeds.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture))) + " kn";
            // A missing corner is said by the line of the rounding. A corner that is there and not clean is said here.
            string? line = cause.Key switch
            {
                "trim" => $"No angle that the lift method allows carries the load at {at}.",
                "strips-left-out" => $"Part of the wing is missing from the lift at {at}.",
                "lift" => $"The lift does not carry the load at {at}.",
                "envelope" => $"At {at} a part of the wing is outside the limits of the lift method, so its estimate does not stand there.",
                "cavitation" => $"The pressure screen does not pass at {at}: cavitation can start there.",
                "drag" => $"The drag cannot be estimated at {at}.",
                "drag-speeds" => "Fewer than two speeds have a drag.",
                "guard" => string.Join(" ", a.Guard!.Failures),
                "rounding" => cause.Any(r => r.Detail is { } d && !d.EndsWith(WingRoundingCheck.NoCornerRadius, StringComparison.Ordinal) && !d.EndsWith(WingRoundingCheck.RadiusTooSmall, StringComparison.Ordinal))
                    ? "The rounded tip corner does not join the edges smoothly." : null,
                _ => "The lift method gives no answer for this wing."
            };
            if (line is not null) lines.Add(line);
        }
        return string.Join(" ", lines);
    }
}
