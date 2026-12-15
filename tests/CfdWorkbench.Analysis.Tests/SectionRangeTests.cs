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
                var reference = SpikeXfoil((int)re, ncrit) ?? AirfoilTools((int)re, ncrit)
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
            if (Math.Abs(dCl) > ClTolerance || Math.Abs(dLn) > LnCdTolerance)
                failures.Add($"alpha {alpha}: dCl {dCl:+0.0000;-0.0000}, d ln Cd {dLn:+0.0000;-0.0000}");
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
    private static Dictionary<int, (double Cl, double Cd)>? SpikeXfoil(int re, double ncrit)
    {
        string path = Proof("spike-ana-1", "data", $"polar-re{re}-n{ncrit.ToString(CultureInfo.InvariantCulture)}.txt");
        if (!File.Exists(path)) return null;
        var rows = new Dictionary<int, (double Cl, double Cd)>();
        foreach (string line in File.ReadLines(path))
        {
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 9 || !double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double alpha) ||
                !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double cl)) continue;
            rows[(int)Math.Round(alpha)] = (cl, double.Parse(f[2], CultureInfo.InvariantCulture));
        }
        return rows;
    }
}
