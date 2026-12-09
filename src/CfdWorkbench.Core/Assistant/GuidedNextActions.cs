namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The Tier-0 next-action engine (GAI-01b, flow F3): a pure function from a <see cref="GuideContextSnapshot"/> to ranked
/// <see cref="NextActionHint"/>s, with no model call and no clock. The same snapshot always gives the same hints.
/// </summary>
public static class GuidedNextActions
{
    /// <summary>Reads the open wing into a snapshot. Analysis freshness, the takeoff evaluation and the run key come from the host
    /// (track E): Core cannot see the run store.</summary>
    public static GuideContextSnapshot Snapshot(byte[] acceptedBytes, string acceptedId, bool hasFreshAnalysis, bool hasTakeoffEvaluation,
        string? latestRunKey) => throw new NotImplementedException();

    /// <summary>The ranked hints for <paramref name="snapshot"/>; rank 1 is first.</summary>
    public static IReadOnlyList<NextActionHint> Rank(GuideContextSnapshot snapshot) => throw new NotImplementedException();

    /// <summary>One tooltip card per hint, anchored to the hint's control (GAI-02a).</summary>
    public static IReadOnlyList<ContextualTooltipCard> Tooltips(IReadOnlyList<NextActionHint> hints) => throw new NotImplementedException();
}
