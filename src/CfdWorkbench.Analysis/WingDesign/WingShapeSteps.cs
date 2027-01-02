using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>A place where a wing changes its shape within less span than the lattice resolves.</summary>
/// <param name="SpanMm">The strip in the middle of the three that are compared.</param>
/// <param name="Change">Degrees for the arch and the twist, a share of the local chord for the chord and the leading edge.</param>
public sealed record WingShapeStep(string Channel, double SpanMm, double Change, double Allowed);

/// <summary>
/// What the lattice can see of a wing (Ruling 434): each curve is read at the centres of the strips, and the second difference over three
/// neighbouring strips is limited. So the measure follows the strips and the shape, and not the places of the control points.
/// It informs and bars nothing (Ruling 440), but for a turn of the arch, which is certain. The rest has two known faults: a bump between two
/// strip centres is not seen, and a smooth twist can pass its limit at the mirror plane.
/// </summary>
public static class WingShapeSteps
{
    public const string RefusalCode = "OPT-SHAPE-STEP";
    public const string StoredReason = "Drag not valid: this wing has a step that the lattice cannot see."; // COPY-2460

    // Flagged: provisional limits of the geometry lens. 10 degrees keep the error of the normal under 0.5 %. The twist is a limit chosen from
    // the recipes, sixteen times their largest change, and it is not derived. The leading edge takes the share of the chord, so that both edges cannot jump aft together.
    private const double ArchTurnDeg = 10, TwistDeg = 0.1, ChordShare = 0.25;

    /// <summary>The worst step on the strips of the search and on twice as many, or null.</summary>
    public static WingShapeStep? Of(byte[] source) => Of(source, MultiFidelityGoalSeeker.Tier2Strips, 2 * MultiFidelityGoalSeeker.Tier2Strips);

    /// <summary>
    /// A turn of the arch that 24 or 48 strips a half do not resolve, or null. This alone marks a stored wing, and the drag of a wing that a person
    /// drew. The two grids are fixed, whatever a run uses: on fewer strips a smooth gull would be marked and a fence would escape.
    /// </summary>
    public static WingShapeStep? ArchTurn(byte[] source) =>
        new[] { MultiFidelityGoalSeeker.Tier2Strips, 2 * MultiFidelityGoalSeeker.Tier2Strips }.SelectMany(n => Changes(source, n)).Where(s => s.Channel == "arch" && s.Change > s.Allowed).MaxBy(s => s.Change);

    /// <summary>The worst step on these lattices.</summary>
    internal static WingShapeStep? Of(byte[] source, params int[] stripsPerHalf)
    {
        WingShapeStep? worst = null;
        foreach (int strips in stripsPerHalf)
            foreach (var step in Changes(source, strips))
                if (step.Change > step.Allowed && (worst is null || step.Change / step.Allowed > worst.Change / worst.Allowed)) worst = step;
        return worst;
    }

    /// <summary>The largest change of each curve over three neighbouring strips of a half.</summary>
    internal static IReadOnlyList<WingShapeStep> Largest(byte[] source, int stripsPerHalf) => [.. Changes(source, stripsPerHalf).GroupBy(c => c.Channel).Select(g => g.MaxBy(c => c.Change)!)];

    private static IEnumerable<WingShapeStep> Changes(byte[] source, int stripsPerHalf)
    {
        // A jump that is narrower than a strip is under-read at the centres, so the outermost strip is read on the curve itself.
        const int Inside = 16;
        double inner = Spacing.Edge(2 * stripsPerHalf - 1, 2 * stripsPerHalf, "cosine");
        var last = Placement.Sections(source, [.. Enumerable.Range(0, Inside + 1).Select(i => i == Inside ? 1 : inner + (1 - inner) * i / Inside)], [0, 1], CancellationToken.None).Select(s => s.Frame).ToArray();
        yield return new("twist", last[0].SpanMeters * 1000, last.Max(f => f.TwistDegrees) - last.Min(f => f.TwistDegrees), TwistDeg);
        double[] centres = [.. Enumerable.Range(stripsPerHalf, stripsPerHalf).Select(i => 0.5 * (Spacing.Edge(i, 2 * stripsPerHalf, "cosine") + Spacing.Edge(i + 1, 2 * stripsPerHalf, "cosine")))];
        var at = Placement.Sections(source, centres, [0, 1], CancellationToken.None).Select(s => s.Frame).ToList();
        // The first strip of the other half, so that the pair across the mirror plane counts too.
        at.Insert(0, at[0] with { SpanMeters = -at[0].SpanMeters });
        for (int i = 1; i < at.Count - 1; i++)
        {
            var (a, b, c) = (at[i - 1], at[i], at[i + 1]);
            double Second(Func<StationFrame, double> of) => Math.Abs(of(a) - 2 * of(b) + of(c));
            static double Rise(StationFrame from, StationFrame to) => Math.Atan2(to.ElevationMeters - from.ElevationMeters, to.SpanMeters - from.SpanMeters) / VortexLattice.ToRadians(1);
            double mm = b.SpanMeters * 1000;
            yield return new("arch", mm, Math.Abs(Rise(b, c) - Rise(a, b)), ArchTurnDeg);
            yield return new("twist", mm, Second(f => f.TwistDegrees), TwistDeg);
            yield return new("chord", mm, Second(f => f.ChordMeters) / b.ChordMeters, ChordShare);
            yield return new("leading edge", mm, Second(f => f.LeadingMeters) / b.ChordMeters, ChordShare);
        }
    }

    /// <summary>
    /// A report that an earlier build stored, as this build reads it. A wing whose arch turns between two strips is not offered. Where such a wing
    /// goes, or where a search found the wings, no wing keeps a place: a person may still promote each by hand. It is derived from what is stored,
    /// and the stored report stays as it is.
    /// </summary>
    public static WingGoalSeekReport Judged(WingGoalSeekReport report)
    {
        static bool Turns(WingGoalSeekCandidateResult wing)
        {
            try { return wing.Feasible && ArchTurn(Convert.FromBase64String(string.Concat(wing.FoilDslBase64Chunks))) is not null; }
            catch (Exception ex) when (ex is FormatException or ContractError) { return false; }   // the check of the stored bytes refuses it, with its own words
        }
        // Each recipe is measured once now. More trials than wings are those of the search that Ruling 440 took out.
        bool searched = report.EvaluationsRun > report.Candidates.Count;
        if (!searched && !report.Candidates.Any(Turns)) return report;
        var candidates = report.Candidates.Select(c => Turns(c) ? c with { Feasible = false, ParetoRank = null, RefusalCode = RefusalCode, RefusalReason = StoredReason } : c.Feasible ? c with { ParetoRank = null, RankedByEarlierRule = true } : c).OrderBy(c => !c.Feasible).ToArray();
        return report with { Candidates = candidates, FeasibleCount = candidates.Count(c => c.Feasible) };
    }
}
