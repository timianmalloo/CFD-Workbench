namespace CfdWorkbench.Core.Studio;

/// <summary>The brief that a project holds, as every reader of the stored session takes it.</summary>
public static class StoredBrief
{
    /// <summary>
    /// The latest stored brief; null when there is none or it does not parse. Until the end of 2026 the built-in brief held its goal of
    /// 28 kn as stated by the person, so in a record from then it is not known who stated it, and it judges nothing. The stored bytes stay.
    /// </summary>
    // simplify: the date of the record is the only evidence. Ceiling: a person's own 28 kn from before that date. Upgrade trigger: TV r3 reads the words that set it, here.
    public static FoilReq2Document? Latest(StudioSessionRecord session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.FoilReqs.Count == 0 || FoilReq2Parser.Parse(StudioRecords.JoinChunks(session.FoilReqs[^1].DslLines)) is not { IsValid: true, Document: { } stored }) return null;
        if (session.FoilReqs[^1].CreatedUtc >= FirstTrueTag || stored.FindObjective("cavitation_ceiling") is not { Tag.Kind: "@stated", Quantity: { Value: 28.0, Unit: "kn" } }) return stored;
        return stored with { Objectives = stored.Objectives.Select(o => o.Key == "cavitation_ceiling" ? o with { Tag = new(Notebook.FoilReqTag.Defaulted, "Not known whether you stated it") } : o).ToArray() };
    }

    private static readonly DateTimeOffset FirstTrueTag = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
}
