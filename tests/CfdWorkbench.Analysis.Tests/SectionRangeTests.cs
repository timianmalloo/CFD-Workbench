using System.Globalization;
using CfdWorkbench.Analysis.NeuralFoil;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// FR-091: the section-drag Reynolds range against its 2D reference (docs/proof/fr091-section-range/README.md, whose reference,
/// tolerance and rules were committed before any comparison, f1bf9bab). The tolerance is DR-ANA-1's, at every point.
/// </summary>
internal static class SectionRangeTests
{
    private const double ClTolerance = 0.02, LnCdTolerance = 0.03;
    private static readonly int[] Alphas = Enumerable.Range(-6, 13).ToArray();

    internal static void Run()
    {
        AnalysisChecks.Check("NeuralFoil_Fr091_ReferenceAgreesWithRepoXfoil", ReferenceAgreesWithRepoXfoil);
        AnalysisChecks.Check("NeuralFoil_Fr091_Admitted1e5Not5e4AtNcrit5And9", Admitted1e5Not5e4);
        AnalysisChecks.Check("NeuralFoil_Fr091_TipRuleIsNotAnUpperBound", TipRuleIsNotAnUpperBound);
        AnalysisChecks.Check("NeuralFoil_Fr091_BracketCornersHaveAReference", BracketCornersHaveAReference);
        AnalysisChecks.Check("NeuralFoil_Fr110_XfoilBuildAndR7DeckMatchSpikeAna1", XfoilBuildAndR7DeckMatchSpike);
        AnalysisChecks.Check("NeuralFoil_Fr091_AdmittedRangeIsTheSection4Rule_Ncrit249", AdmittedRangeIsTheRule);
        FlaggedDragTests.Run();
        StudioLocalPointTests.Run();
        ResultsDragTests.Run();
    }

    // README section 6 item 1: the Re values the 21 XFOIL polars were run at (Ruling 334), each at Ncrit 2, 4 and 9.
    private static readonly int[] BelowBracket = [150000, 100000, 70000, 50000];
    private static readonly int[] AboveBracket = [1500000, 2000000, 3000000];
    private static readonly int[] RulingNcrit = [2, 4, 9];

    /// <summary>
    /// FR-110, README R7a conditions 3 and 4: the XFOIL built in WSL Ubuntu-24.04 (binary SHA-256 a8753b94..., pinned in
    /// run_xfoil.py) with R7's deck (a fresh boundary layer per alpha) gives SPIKE-ANA-1's six polars at every point, within
    /// the paired bounds of condition 1: |dCL| and |dCM| at most 1e-4, |dCD| at most 1e-5, each transition point at most 1e-3 c.
    /// The section 4 tolerance would be about a thousand times looser and could not see a biased deck.
    /// </summary>
    private static void XfoilBuildAndR7DeckMatchSpike()
    {
        foreach (int re in new[] { 200000, 1000000 })
            foreach (int ncrit in RulingNcrit)
            {
                var built = XfoilRows(Proof("fr091-section-range", "xfoil-polars-r7", $"polar-re{re}-n{ncrit}.txt"))
                    ?? throw new Exception($"no R7 polar at Re {re}, Ncrit {ncrit}");
                var spike = XfoilRows(Proof("spike-ana-1", "data", $"polar-re{re}-n{ncrit}.txt"))!;
                if (built.Count != 13 || spike.Count != 13) throw new Exception($"Re {re}, Ncrit {ncrit}: {built.Count} R7 and {spike.Count} SPIKE-ANA-1 points, not 13");
                foreach (var (alpha, b) in built)
                {
                    var s = spike[alpha];
                    var off = new[] { ("CL", b.Cl - s.Cl, 1e-4), ("CD", b.Cd - s.Cd, 1e-5), ("CM", b.Cm - s.Cm, 1e-4),
                                      ("Top_Xtr", b.TopXtr - s.TopXtr, 1e-3), ("Bot_Xtr", b.BotXtr - s.BotXtr, 1e-3) }
                        .Where(d => !(Math.Abs(d.Item2) <= d.Item3 + PrintedRounding)).ToArray();
                    if (off.Length > 0)
                        throw new Exception($"Re {re}, Ncrit {ncrit}, alpha {alpha}: " + string.Join(", ", off.Select(d => $"d{d.Item1} {d.Item2:+0.00000;-0.00000}")));
                }
            }
    }

    // The polars are printed to 4 or 5 decimals, so a bound of one last digit is met inclusively; this absorbs the binary
    // rounding of the printed decimals, nothing more.
    private const double PrintedRounding = 1e-9;

    /// <summary>
    /// Ruling 334, applied with no further ruling: a Re is admitted when every point (alpha -6 to 6 by 1) passes the section 4 tolerance at
    /// Ncrit 2, 4 and 9 against the 21 XFOIL polars; an absent point fails its Re. The range is the unbroken run from 2e5 downward and from
    /// 1e6 upward. <c>NeuralFoilPolarSource.ReynoldsMin</c> and <c>ReynoldsMax</c> must be exactly what the rule gives.
    /// FR-110 (README R7a condition 5): below 1e6 the polars are R6's (ff9aba5b, continued alpha sequence); above 1e6 they are
    /// R7's (ccd81c44, a fresh boundary layer per alpha), so R7 can neither lower nor raise the range below 1e6.
    /// </summary>
    private static void AdmittedRangeIsTheRule()
    {
        bool Admitted(int re)
        {
            bool all = true;
            bool r7 = re > 1000000;
            foreach (int ncrit in RulingNcrit)
            {
                var reference = (r7 ? Fr110XfoilR7(re, ncrit) : Fr091Xfoil(re, ncrit))
                    ?? throw new Exception($"the {(r7 ? "R7" : "R6")} XFOIL polar at Re {re}, Ncrit {ncrit} is not committed");
                var candidate = NeuralFoil(re, ncrit);
                var failures = Compare(candidate, reference);
                var shared = reference.Keys.Where(candidate.ContainsKey).ToArray();
                double worstCl = shared.Select(a => candidate[a].Cl - reference[a].Cl).MaxBy(Math.Abs);
                double worstLn = shared.Select(a => Math.Log(candidate[a].Cd / reference[a].Cd)).MaxBy(Math.Abs);
                Console.WriteLine($"FR091-ADMISSION Re {re} Ncrit {ncrit} ({(r7 ? "R7 ccd81c44" : "R6 ff9aba5b")}): {13 - failures.Count} of 13 pass, worst dCl {worstCl:+0.0000;-0.0000}, " +
                    $"worst d ln Cd {worstLn:+0.0000;-0.0000}" + (failures.Count > 0 ? " | " + string.Join("; ", failures) : ""));
                all &= failures.Count == 0;
            }
            return all;
        }
        // Every Re is judged and printed (the table in the README); only the unbroken run from the bracket's edge is admitted.
        var below = BelowBracket.Select(re => (re, ok: Admitted(re))).ToArray();
        var above = AboveBracket.Select(re => (re, ok: Admitted(re))).ToArray();
        double min = below.TakeWhile(r => r.ok).Select(r => (double)r.re).DefaultIfEmpty(200000).Min();
        double max = above.TakeWhile(r => r.ok).Select(r => (double)r.re).DefaultIfEmpty(1000000).Max();
        Console.WriteLine($"FR091-ADMISSION admitted Re {min} to {max}");
        if (NeuralFoilPolarSource.ReynoldsMin != min || NeuralFoilPolarSource.ReynoldsMax != max)
            throw new Exception($"the rule admits Re {min} to {max}; NeuralFoilPolarSource has {NeuralFoilPolarSource.ReynoldsMin} to {NeuralFoilPolarSource.ReynoldsMax}");
    }

    /// <summary>R1: the Airfoil Tools polars are used only because they match this repo's own XFOIL 6.99 where both exist.</summary>
    private static void ReferenceAgreesWithRepoXfoil()
    {
        foreach (int re in new[] { 200000, 1000000 })
        {
            var failures = Compare(AirfoilTools(re, 9)!, SpikeXfoil(re, 9)!);
            if (failures.Count > 0) throw new Exception($"Re {re}: " + string.Join("; ", failures));
        }
    }

    /// <summary>R2: Re 1e5 passes at Ncrit 5 and 9; Re 5e4 is not admitted, because the reference has no point at alpha 4, Ncrit 5.</summary>
    private static void Admitted1e5Not5e4()
    {
        foreach (double ncrit in new[] { 5.0, 9.0 })
        {
            var failures = Compare(NeuralFoil(100000, ncrit), AirfoilTools(100000, ncrit)!);
            if (failures.Count > 0) throw new Exception($"Re 1e5, Ncrit {ncrit}: " + string.Join("; ", failures));
        }
        if (Compare(NeuralFoil(50000, 9), AirfoilTools(50000, 9)!).Count != 0) throw new Exception("Re 5e4, Ncrit 9 no longer passes");
        var at5 = AirfoilTools(50000, 5)!;
        if (at5.ContainsKey(4)) throw new Exception("the reference now has alpha 4 at Re 5e4, Ncrit 5: re-judge Re 5e4 by section 4");
        if (Compare(NeuralFoil(50000, 5), at5).Count != 1) throw new Exception("Re 5e4, Ncrit 5 should fail on the absent point only");
    }

    /// <summary>R4: drag at 1e5 times (1e5/Re)^0.5 is not an upper bound at 5e4, so the tip rule stated before its check is not used.</summary>
    private static void TipRuleIsNotAnUpperBound()
    {
        var net = NeuralFoilNetwork.FromEmbedded();
        int broken = 0;
        foreach (double ncrit in new[] { 5.0, 9.0 })
            foreach (var (alpha, reference) in AirfoilTools(50000, ncrit)!)
                if (Math.Log(net.Predict(Naca0012Cst, alpha, 100000, ncrit).Cd * Math.Sqrt(2) / reference.Cd) < -LnCdTolerance) broken++;
        if (broken != 9) throw new Exception($"{broken} points break the bound; R4 recorded 9. Re-judge the rule if this changed.");
    }

    /// <summary>
    /// The rule section 4 sets, as a control: each corner of the validated bracket (lowest and highest Re, at every Ncrit the product
    /// samples) has a committed reference polar, and the surrogate meets the tolerance there. Lowering ReynoldsMin without one fails.
    /// </summary>
    private static void BracketCornersHaveAReference()
    {
        foreach (double re in new[] { NeuralFoilPolarSource.ReynoldsMin, NeuralFoilPolarSource.ReynoldsMax })
            foreach (int ncrit in Settings.Default.Ncrit)
            {
                var reference = SpikeXfoil((int)re, ncrit) ?? Fr091Xfoil((int)re, ncrit) ?? AirfoilTools((int)re, ncrit)
                    ?? throw new Exception($"no committed 2D reference at Re {re.ToString(CultureInfo.InvariantCulture)}, Ncrit {ncrit}: the bracket edge is not validated");
                var failures = Compare(NeuralFoil(re, ncrit), reference);
                if (failures.Count > 0) throw new Exception($"Re {re}, Ncrit {ncrit}: " + string.Join("; ", failures));
            }
    }

    // SPIKE-ANA-1's NACA 0012 CST fit, the one its 78-point accuracy check used.
    private static readonly CstParameters Naca0012Cst = new(NeuralFoilCaseTable.Rows[0].Upper, NeuralFoilCaseTable.Rows[0].Lower,
        NeuralFoilCaseTable.Rows[0].Leading, NeuralFoilCaseTable.Rows[0].Trailing);

    private static Dictionary<int, (double Cl, double Cd)> NeuralFoil(double re, double ncrit)
    {
        var net = NeuralFoilNetwork.FromEmbedded();
        return Alphas.ToDictionary(a => a, a => { var p = net.Predict(Naca0012Cst, a, re, ncrit); return (p.Cl, p.Cd); });
    }

    // Every reference alpha must have a surrogate point within the tolerance; an absent reference point is a failure too.
    private static List<string> Compare(IReadOnlyDictionary<int, (double Cl, double Cd)> candidate, IReadOnlyDictionary<int, (double Cl, double Cd)> reference)
    {
        var failures = new List<string>();
        foreach (int alpha in Alphas)
        {
            if (!reference.TryGetValue(alpha, out var r)) { failures.Add($"alpha {alpha}: no reference point"); continue; }
            if (!candidate.TryGetValue(alpha, out var c)) { failures.Add($"alpha {alpha}: no compared point"); continue; }
            double dCl = c.Cl - r.Cl, dLn = Math.Log(c.Cd / r.Cd);
            if (!(Math.Abs(dCl) <= ClTolerance) || !(Math.Abs(dLn) <= LnCdTolerance))
                failures.Add($"alpha {alpha}: Cl {c.Cl:R} vs {r.Cl:R}, Cd {c.Cd:R} vs {r.Cd:R}, dCl {dCl:+0.0000;-0.0000}, d ln Cd {dLn:+0.0000;-0.0000}");
        }
        return failures;
    }

    private static string Proof(params string[] parts) => Path.Combine([StripFixtureTests.RepoRoot(), "docs", "proof", .. parts]);

    // Airfoil Tools CSV (XFOIL 6.99, n0012-il): Ncrit 9 has no suffix, Ncrit 5 is "-n5"; no other Ncrit is published.
    private static Dictionary<int, (double Cl, double Cd)>? AirfoilTools(int re, double ncrit)
    {
        string? suffix = ncrit switch { 9 => "", 5 => "-n5", _ => null };
        if (suffix is null) return null;
        string path = Proof("fr091-section-range", "airfoiltools", $"xf-n0012-il-{re}{suffix}.csv");
        if (!File.Exists(path)) return null;
        return File.ReadLines(path).SkipWhile(l => !l.StartsWith("Alpha,", StringComparison.Ordinal)).Skip(1)
            .Select(l => l.Split(',')).Where(f => f.Length >= 3)
            .Select(f => (Alpha: double.Parse(f[0], CultureInfo.InvariantCulture), Cl: double.Parse(f[1], CultureInfo.InvariantCulture), Cd: double.Parse(f[2], CultureInfo.InvariantCulture)))
            .Where(p => p.Alpha == Math.Round(p.Alpha) && Math.Abs(p.Alpha) <= 6).ToDictionary(p => (int)p.Alpha, p => (p.Cl, p.Cd));
    }

    // SPIKE-ANA-1's local XFOIL 6.99 polars, NACA 0012, alpha -6 to 6 by 1.
    private static Dictionary<int, (double Cl, double Cd)>? SpikeXfoil(int re, double ncrit) =>
        XfoilPolar(Proof("spike-ana-1", "data", $"polar-re{re}-n{ncrit.ToString(CultureInfo.InvariantCulture)}.txt"));

    // The XFOIL 6.99 polars this folder's xfoil/run_xfoil.py wrote (Ruling 334's 21, and the six toolchain checks).
    private static Dictionary<int, (double Cl, double Cd)>? Fr091Xfoil(int re, double ncrit) =>
        XfoilPolar(Proof("fr091-section-range", "xfoil-polars", $"polar-re{re}-n{ncrit.ToString(CultureInfo.InvariantCulture)}.txt"));

    // FR-110's R7 polars (README R7, the same build with a fresh boundary layer per alpha); used above Re 1e6 only.
    private static Dictionary<int, (double Cl, double Cd)>? Fr110XfoilR7(int re, double ncrit) =>
        XfoilPolar(Proof("fr091-section-range", "xfoil-polars-r7", $"polar-re{re}-n{ncrit.ToString(CultureInfo.InvariantCulture)}.txt"));

    private static Dictionary<int, (double Cl, double Cd)>? XfoilPolar(string path) =>
        XfoilRows(path)?.ToDictionary(p => p.Key, p => (p.Value.Cl, p.Value.Cd));

    // XFOIL's PWRT polar file (alpha CL CD CDp CM Top_Xtr Bot_Xtr ...): a converged point is one row; a point that did not
    // converge has no row.
    private static Dictionary<int, (double Cl, double Cd, double Cm, double TopXtr, double BotXtr)>? XfoilRows(string path)
    {
        if (!File.Exists(path)) return null;
        var rows = new Dictionary<int, (double Cl, double Cd, double Cm, double TopXtr, double BotXtr)>();
        foreach (string line in File.ReadLines(path))
        {
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 9 || !double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double alpha) ||
                !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double cl)) continue;
            double At(int i) => double.Parse(f[i], CultureInfo.InvariantCulture);
            rows[(int)Math.Round(alpha)] = (cl, At(2), At(4), At(5), At(6));
        }
        return rows;
    }
}
