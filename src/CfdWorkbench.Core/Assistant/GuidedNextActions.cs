using System.Globalization;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The Tier-0 next-action engine (GAI-01b, flow F3): a pure function from a <see cref="GuideContextSnapshot"/> to ranked
/// <see cref="NextActionHint"/>s, with no model call and no clock. The same snapshot always gives the same hints.
/// </summary>
/// <remarks>
/// The rules, in rank order: the flat tip edge within twice the minimum tip chord (<c>verify-tip-chord</c>); a run that predates the
/// wing (<c>stale-analysis-refresh</c>) or no run at all (<c>run-vlm-sweep</c>); a current run with no takeoff evaluation
/// (<c>check-takeoff-speed</c>); sharp tip corners (<c>tip-round-flat</c>, the one hint the guided CAD edit can do). Analysis
/// freshness is the host's input (track E), never inferred here.
/// </remarks>
public static class GuidedNextActions
{
    /// <summary>The flat tip edge is "near" the minimum within this multiple of it.</summary>
    public const double NearMinimumFactor = 2.0;

    private const string Cad = "Cad", Analysis = "Analysis", AnalysisPanel = "AnalysisPanel";

    /// <summary>Reads the open wing into a snapshot. Analysis freshness, the takeoff evaluation and the run key come from the host
    /// (track E): Core cannot see the run store.</summary>
    public static GuideContextSnapshot Snapshot(byte[] acceptedBytes, string acceptedId, bool hasFreshAnalysis, bool hasTakeoffEvaluation,
        string? latestRunKey)
    {
        ArgumentNullException.ThrowIfNull(acceptedBytes);
        var parsed = FoilSource.Parse(acceptedBytes);
        var definition = parsed.Definition ?? throw new ContractError("DSL-PATCH", "The open wing could not be read. Nothing changed.");
        var estimates = GuidedEditCompiler.Estimates(acceptedBytes);
        var corners = definition.Corners;
        string shape = corners.IsSharp ? "sharp" : corners.Round ? "round" : "radius";
        return new GuideContextSnapshot(acceptedId, parsed.SourceHash, definition.Version, shape, corners.Leading, corners.Trailing,
            estimates.SpanMeters, estimates.AreaSquareMeters, estimates.AspectRatio, estimates.RootChordMeters,
            GuidedEditCompiler.TipFlatEdgeMeters(acceptedBytes), TipChord.MinimumMeters(estimates.RootChordMeters),
            hasFreshAnalysis, hasTakeoffEvaluation, latestRunKey, OpenHintCount: 0);
    }

    /// <summary>The ranked hints for <paramref name="snapshot"/>; rank 1 is first.</summary>
    public static IReadOnlyList<NextActionHint> Rank(GuideContextSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var hints = new List<(string Id, string Title, string Why, string Area, string Control, string? Starter)>();
        if (snapshot.TipFlatEdgeMeters <= NearMinimumFactor * snapshot.MinTipChordMeters)
            hints.Add(("verify-tip-chord", "Check tip chord",
                $"The flat tip edge is {Mm(snapshot.TipFlatEdgeMeters)}; the minimum is {Mm(snapshot.MinTipChordMeters)}.", Cad, "TipCornerChordInput", null));
        if (snapshot.LatestRunKey is null)
            hints.Add(("run-vlm-sweep", "Run a first analysis", "There is no analysis of this wing yet.", Analysis, AnalysisPanel, null));
        else if (!snapshot.HasFreshAnalysis)
            hints.Add(("stale-analysis-refresh", "Run analysis again",
                "The wing changed after the last analysis, so its results describe an older shape.", Analysis, AnalysisPanel, null));
        else if (!snapshot.HasTakeoffEvaluation)
            hints.Add(("check-takeoff-speed", "Check takeoff speed", "The analysis is current but has no takeoff evaluation yet.", Analysis, AnalysisPanel, null));
        if (snapshot.TipCornerShape == "sharp")
            hints.Add(("tip-round-flat", "Round the tip corners", "The tip corners are sharp. A radius softens the tip outline.", Cad,
                "TipCornerShapeControl", "Make the tip rounder"));
        return hints.Select((h, i) => new NextActionHint(h.Id, i + 1, h.Title, h.Why, h.Area, h.Control, h.Starter, h.Starter is not null)).ToArray();
    }

    /// <summary>One tooltip card per hint, anchored to the hint's control (GAI-02a).</summary>
    public static IReadOnlyList<ContextualTooltipCard> Tooltips(IReadOnlyList<NextActionHint> hints)
    {
        ArgumentNullException.ThrowIfNull(hints);
        return hints.Select(h => new ContextualTooltipCard(h.TargetControlId, h.HintId, h.Title, h.WhyText, h.StarterAiPrompt,
            $"Why is \"{h.Title}\" a priority next step for this wing?")).ToArray();
    }

    private static string Mm(double meters) => (meters * 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " mm";
}
