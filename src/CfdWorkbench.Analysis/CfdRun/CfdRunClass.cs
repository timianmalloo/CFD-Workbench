using System.Collections.Concurrent;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>What the surfaces show of a run's foil class: its line, the sentences beside its result, and the card of a mesh that failed or is off.</summary>
public sealed record CfdRunClassView(string? ClassLine, IReadOnlyList<string> Notes, MeshCard? Card);

/// <summary>
/// The class of a run's foil (FR-374): the recorded one, or for a run saved before the field the one worked out now from the revision that the
/// project still holds, and marked so. Nothing computed is stored.
/// </summary>
public static class CfdRunClass
{
    private static readonly ConcurrentDictionary<string, CfdFoilClass?> computed = new(StringComparer.Ordinal);

    /// <summary>Whether <see cref="Of"/> answers from the record alone; otherwise it may read the wing, which is not for the window's thread.</summary>
    public static bool IsRecorded(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Section is not null || run.FoilClass is not null || run.MeshChoice is not null;
    }

    /// <param name="run">The run.</param>
    /// <param name="session">The project that may hold its revision; null answers from the record alone.</param>
    /// <param name="shape">What is known of its tip now. Null measures it here, one at a time (<see cref="CfdRunShape"/>), which takes seconds and is not for the window.</param>
    public static CfdRunClassView Of(CfdRunRecord run, AuthoringSession? session, CfdRunShapeLookup? shape = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Section is not null) return new CfdRunClassView(null, [], null);
        bool after = !IsRecorded(run) && session is not null;
        var foil = run.FoilClass ?? (after && session!.AcceptedSourceOf(run.Inputs.AcceptedId) is { } source ? computed.GetOrAdd(run.Inputs.SurfaceHash, _ => Compute(source)) : null);
        return new CfdRunClassView(foil is null ? MeshCardCopy.ClassNotRecorded : MeshCardCopy.Class(foil, after), MeshCardCopy.Notes(run),
            MeshCards.Of(run, foil, (shape ?? CfdRunShape.LookupOf(run, session)).Shape, after));
    }

    /// <summary>The line of a wing before its run: its class, the mesher that a run takes, and whether that one was shown on the class. Not for the window's thread.</summary>
    public static string SetupLine(AuthoringSession session, string? acceptedId)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (((acceptedId is null ? session.Snapshot().Source : session.AcceptedSourceOf(acceptedId)) is { } source ? Compute(source) : null) is not { } foil) return MeshCardCopy.ClassNotKnown;
        return MeshCardCopy.Setup(foil, WingShapeDeviation.StructuredMesher);
    }

    private static CfdFoilClass? Compute(byte[] source)
    {
        try { return FoilClassRule.Of(source); }
        catch (ContractError) { return null; }
    }
}
