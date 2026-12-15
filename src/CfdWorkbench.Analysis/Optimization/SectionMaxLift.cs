using CfdWorkbench.Analysis.NeuralFoil;

namespace CfdWorkbench.Analysis.Optimization;

/// <summary>
/// A sourced maximum section lift coefficient, as a lower bound, for the one section that has a source here: NACA 0012
/// (FR-092). Source and uncertainty: docs/proof/fr091-section-range/README.md section 5, written before it was used.
/// </summary>
public static class SectionMaxLift
{
    /// <summary>A strip whose section or Reynolds number has no sourced maximum lift: a stall margin cannot be judged on it.</summary>
    public const string UnsourcedCode = "OPT-STALL-UNSOURCED";

    /// <summary>A strip's lift coefficient is above (1 - margin) times its maximum lift.</summary>
    public const string MarginCode = "OPT-STALL-MARGIN";

    public const string Provenance = "NACA Report 586 (Jacobs and Sherman 1937), Table I, NACA 0012; lower bound, +0.1 against SAND80-2114";

    // NACA Report 586, Table I, report page 39: effective Re and c_l,max. Re 0.449e6 and above are the NACA 0012 rows. The two
    // rows below are the lower of NACA 0009 and NACA 0015 at that Re (0.112/0.113e6 and 0.223/0.222e6, the higher Re of each
    // pair), which bracket NACA 0012 in thickness; the report says thickness changes c_l,max little there.
    private static readonly (double Reynolds, double ClMax)[] Naca0012 =
    [
        (0.113e6, 0.78), (0.223e6, 0.83), (0.449e6, 0.89), (0.871e6, 0.91), (1.740e6, 1.18),
        (3.540e6, 1.49), (6.280e6, 1.62), (8.370e6, 1.66), (8.450e6, 1.65)
    ];

    public static double MinReynolds => Naca0012[0].Reynolds;

    public static double MaxReynolds => Naca0012[^1].Reynolds;

    /// <summary>
    /// The lower bound of c_l,max at a strip's physical Reynolds number, or null where no source covers it.
    /// assume: looking up the physical Re in a table of free-air "effective" Re gives a value at or below the true one in water,
    /// because water turbulence raises the effective Re and NACA 0012's c_l,max rises with Re here (Inferred, README section 5).
    /// A measured c_l,max at the product's Ncrit 2 to 4 would confirm it; if false, the margin is less safe than stated.
    /// </summary>
    public static double? LowerBound(bool naca0012, double reynolds)
    {
        if (!naca0012 || !double.IsFinite(reynolds) || reynolds < MinReynolds || reynolds > MaxReynolds) return null;
        for (int i = 1; i < Naca0012.Length; i++)
        {
            var (re1, cl1) = Naca0012[i];
            if (reynolds > re1) continue;
            var (re0, cl0) = Naca0012[i - 1];
            double t = (Math.Log(reynolds) - Math.Log(re0)) / (Math.Log(re1) - Math.Log(re0));
            return cl0 + t * (cl1 - cl0);
        }
        return Naca0012[^1].ClMax;
    }

    /// <summary>True when the section is NACA 0012 by the product's own match (ordinates within 1.5e-3 c of the CST fit).</summary>
    public static bool IsNaca0012(NeuralFoilSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        CstFitResult fit = CstFit.Fit(section);
        return fit.MaxResidual <= NeuralFoilPolarSource.MaxCstResidual && Naca0012Reference.Matches(fit.Parameters);
    }
}
