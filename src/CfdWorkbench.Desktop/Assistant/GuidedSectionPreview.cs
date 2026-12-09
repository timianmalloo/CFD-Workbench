using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// The guided preview card's section overlay (H7): the accepted and proposed sections of the first station whose section the edit
/// changes, each read from its own source bytes through a throwaway <see cref="AuthoringSession"/> (the same
/// <see cref="AuthoringSession.ProfileAt"/> the section views read). The open session is never touched: a preview commits nothing.
/// </summary>
internal static class GuidedSectionPreview
{
    /// <summary>The first station whose section differs between the two sources, or null when none does (an outline-only edit) or
    /// when either source cannot be read as a wing.</summary>
    public static (ProfileView Accepted, ProfileView Proposed)? FirstChangedSection(byte[] acceptedSource, byte[] candidateSource)
    {
        ArgumentNullException.ThrowIfNull(acceptedSource);
        ArgumentNullException.ThrowIfNull(candidateSource);
        try
        {
            var accepted = Sections(acceptedSource);
            var proposed = Sections(candidateSource);
            for (int i = 0; i < Math.Min(accepted.Length, proposed.Length); i++)
                if (!SameCurves(accepted[i], proposed[i])) return (accepted[i], proposed[i]);
            return null;
        }
        catch (ContractError)
        {
            // The overlay is a view of bytes the planner already admitted; a source it cannot read shows no overlay, and the
            // preview card's diff rows still stand.
            return null;
        }
    }

    private static ProfileView[] Sections(byte[] source)
    {
        using var session = new AuthoringSession();
        // The operation id is a GUID, as the controller opens a source (a plain name is refused with DOC-ID).
        session.Open(source, Guid.NewGuid().ToString("D"), acceptIdInsertion: false);
        int count = session.InspectAccepted().Authored.Assignments.Count;
        return Enumerable.Range(0, count).Select(session.ProfileAt).ToArray();
    }

    private static bool SameCurves(ProfileView a, ProfileView b) =>
        a.UpperCurve.SequenceEqual(b.UpperCurve) && a.LowerCurve.SequenceEqual(b.LowerCurve);
}
