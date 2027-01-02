using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// An independent reference for one 2D-section case: the section's .dat bytes (BLAKE3), the angle and the Reynolds number it
/// was computed at, its Cl and Cd, and the band the CFD lens fixed before the run (a fraction of the reference value).
/// </summary>
public sealed record SectionReference(string Source, string Recipe, string DatBlake3, double AlphaDeg, double Reynolds,
    double Cl, double Cd, double ClBandFraction, double CdBandFraction);

/// <summary>A run's window-mean Cl and Cd against its reference: signed deviations as fractions, and whether each is in band.</summary>
public sealed record SectionReferenceComparison(SectionReference Reference, double Cl, double Cd, double ClDeviation, double CdDeviation)
{
    public bool ClInBand => Math.Abs(ClDeviation) <= Reference.ClBandFraction;
    public bool CdInBand => Math.Abs(CdDeviation) <= Reference.CdBandFraction;
}

/// <summary>
/// The committed references for 2D-section cases (Ruling 317; docs/proof/w6a-valid-case/README.md). A run is compared only with
/// a reference for the same section bytes, the same angle, and a Reynolds number within <see cref="ReynoldsTolerance"/>;
/// otherwise there is no reference, and the Run area says so. The band is never widened after a run.
/// </summary>
public static class CfdSectionReferences
{
    /// <summary>
    /// XFOIL 6.99 on the root station of the example design (PANE 280, M 0, transition fixed at 1 % chord on both sides), for the
    /// current recipe. section-case/2 changed only how the solve stops (FR-066: the stop rule also waits for Cl and Cd to settle),
    /// so the reference values and the band the CFD lens fixed carry over; the first /2 run reproduced /1's window means to five
    /// digits (Cl 0.32081, Cd 0.012321; docs/proof/fr057-structured-wing/README.md).
    /// </summary>
    public static readonly SectionReference ExampleRootXfoil = new(
        Source: "XFOIL 6.99, transition fixed at 1 % chord; code-to-code",
        Recipe: "section-case/2",   // a literal: a bumped CfdCaseModels.SectionRecipe must stop matching this reference (CFD lens C2)
        DatBlake3: "a2dfc739d5da025575fe4e42e1ef881b871f3cfd3b1f44ac57e3a5094cf6a7b3",
        AlphaDeg: 3.0,
        Reynolds: 706_886,
        Cl: 0.3211,
        Cd: 0.01216,
        ClBandFraction: 0.05,
        CdBandFraction: 0.10);

    /// <summary>The Reynolds number may differ from the reference's by this fraction (the receipt case: 0.075 %).</summary>
    public const double ReynoldsTolerance = 0.001;

    /// <summary>The same reference for runs saved under section-case/1 (stopped by SIMPLE residualControl), so they keep their comparison.</summary>
    public static readonly SectionReference ExampleRootXfoilRecipe1 = ExampleRootXfoil with { Recipe = "section-case/1" };

    public static IReadOnlyList<SectionReference> All { get; } = [ExampleRootXfoil, ExampleRootXfoilRecipe1];

    /// <summary>The run's Reynolds number on its section chord: U c / nu. Null for a run that is not a 2D-section case.</summary>
    public static double? Reynolds(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Section is { } s && run.Water.Nu > 0 ? run.Op.Speed * s.ChordMeters / run.Water.Nu : null;
    }

    /// <summary>
    /// Whether a 2D-section run may be compared with a reference at all (CFD lens C1): it completed, met its residual criterion
    /// before the iteration limit, and passed the post-solve mesh gate (with y+). A run that did not is never shown inside or outside a band.
    /// </summary>
    public static bool IsComparable(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return !run.IsSu2 && run.Section is not null &&
               run.CurrentState == CfdRunState.Completed &&
               run.ResidualSummary is { CriterionMet: true, RanToIterationLimit: false } &&
               run.MeshGate is { Passed: true, IsScreenOnly: false };
    }

    /// <summary>The comparison for a 2D-section run with window-mean coefficients and a matching reference, else null.</summary>
    public static SectionReferenceComparison? Compare(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (!IsComparable(run) || run.Section is not { } section || run.ResidualSummary is not { } summary || Reynolds(run) is not { } re) return null;
        // CFD lens C2: the same case recipe, exactly. A record with no recipe fails closed; it is never given a guessed one.
        var match = All.FirstOrDefault(r =>
            section.Recipe is not null && string.Equals(r.Recipe, section.Recipe, StringComparison.Ordinal) &&
            string.Equals(r.DatBlake3, section.DatBlake3, StringComparison.Ordinal) &&
            Math.Abs(r.AlphaDeg - run.Op.AlphaDeg) < 1e-9 &&
            Math.Abs(re - r.Reynolds) <= ReynoldsTolerance * r.Reynolds);
        if (match is null) return null;
        double cl = summary.ClWindowMean, cd = summary.CdWindowMean;
        return new SectionReferenceComparison(match, cl, cd, (cl - match.Cl) / match.Cl, (cd - match.Cd) / match.Cd);
    }
}
