using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Core.Studio;
using Xunit;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Tier-0 section inertia and Tier-1 coupled beam sizing (ADR-0017, Ruling 328 W1B): closed-form accuracy, the KB 12 washout sign,
/// monotonicity over construction, root t/c and laminate, the real FoilDSL loft through Placement inside the latency budget, and the
/// sizing-only disclosure.
/// </summary>
public sealed class StiffnessSizingTests
{
    private const double SemispanNewtons = 1050;

    private static string FoilText(double thicknessRatio)
    {
        string t = thicknessRatio.ToString("R", CultureInfo.InvariantCulture);
        return "foildsl \"4.3\"\n"
            + "foil \"Sizing foil\" {\n"
            + "  units mm\n"
            + "  half_span 460 mm\n"
            + "  evaluator \"cfdw-cv\" \"2\"\n"
            + "  symmetry mirror_y\n"
            + "  planform {\n"
            + "    leading cv { degree 3 knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1] points [(0, 0), (0.1, 0), (0.3, 0), (0.5, 0), (0.7, 0), (0.9, 0), (1, 0)] }\n"
            + "    trailing cv { degree 3 knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1] points [(0, 120), (0.1, 115), (0.3, 105), (0.5, 95), (0.7, 85), (0.9, 75), (1, 70)] }\n"
            + "  }\n"
            + "  dihedral cv { degree 3 knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1] points [(0, 0), (0.1, 0), (0.3, 0), (0.5, 0), (0.7, 0), (0.9, 0), (1, 0)] }\n"
            + "  twist cv { degree 3 knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1] points [(0, 0), (0.1, 0), (0.3, 0), (0.5, 0), (0.7, 0), (0.9, 0), (1, 0)] }\n"
            + "  thickness cv { degree 3 knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1] points [(0, " + t + "), (0.1, " + t + "), (0.3, " + t + "), (0.5, " + t + "), (0.7, " + t + "), (0.9, " + t + "), (1, " + t + ")] }\n"
            + "  profiles {\n"
            + "    profile \"section-a\" {\n"
            + "      upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.025), (0.15, 0.055), (0.35, 0.065), (0.55, 0.05), (0.75, 0.03), (0.9, 0.01), (1, 0)] }\n"
            + "      lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.025), (0.15, -0.055), (0.35, -0.065), (0.55, -0.05), (0.75, -0.03), (0.9, -0.01), (1, 0)] }\n"
            + "    }\n"
            + "  }\n"
            + "  sections { at root profile \"section-a\" at tip profile \"section-a\" }\n"
            + "}\n";
    }

    private static byte[] Foil(double thicknessRatio) => Encoding.UTF8.GetBytes(FoilText(thicknessRatio));

    private static StiffnessSpecInput Spec(string construction = StiffnessConstructions.SkinOverCore, string laminate = "ud-sm-carbon-135", double bias = 0) =>
        new(construction, laminate, bias, SemispanNewtons * 2);

    private static CoupledBeamInput Uniform(double ei, double gj, double k, double q, double t, double length)
    {
        const int n = StiffnessSizingEngine.ElementCount;
        double[] Fill(double value) => Enumerable.Repeat(value, n).ToArray();
        return new CoupledBeamInput(Enumerable.Range(0, n + 1).Select(i => length * i / n).ToArray(), Fill(ei), Fill(gj), Fill(k), Fill(q), Fill(t));
    }

    [Xunit.Fact]
    public void SolveCoupledBeam_UncoupledUniformLoad_MatchesCantileverWithinPointTwoPercent()
    {
        const double ei = 324, gj = 43, q = 1140, length = 0.46;
        var solved = StiffnessSizingEngine.SolveCoupledBeam(Uniform(ei, gj, 0, q, 0, length));
        double exact = q * Math.Pow(length, 4) / (8 * ei);
        Assert.InRange(Math.Abs(solved.Deflection[^1] - exact) / exact, 0, 0.002);
        Assert.Equal(0, solved.WashoutRadians[^1], 12);
    }

    [Xunit.Fact]
    public void SolveCoupledBeam_UniformTorque_MatchesSaintVenantTwist()
    {
        const double ei = 324, gj = 43, t = 7, length = 0.46;
        var solved = StiffnessSizingEngine.SolveCoupledBeam(Uniform(ei, gj, 0, 0, t, length));
        double exact = t * length * length / (2 * gj);
        Assert.InRange(Math.Abs(solved.WashoutRadians[^1] - exact) / exact, 0, 0.002);
        Assert.Equal(0, solved.Deflection[^1], 12);
    }

    [Xunit.Fact]
    public void SolveCoupledBeam_CoupledUniformLoad_MatchesClosedFormBendingSoftening()
    {
        const double ei = 324, gj = 43, k = 30, q = 1140, length = 0.46;
        double d = ei * gj - k * k;
        Assert.True(d > 0);
        var solved = StiffnessSizingEngine.SolveCoupledBeam(Uniform(ei, gj, k, q, 0, length));
        double deflection = gj / d * q * Math.Pow(length, 4) / 8;
        double washout = k / d * q * Math.Pow(length, 3) / 6;
        Assert.InRange(Math.Abs(solved.Deflection[^1] - deflection) / deflection, 0, 0.002);
        Assert.InRange(Math.Abs(solved.WashoutRadians[^1] - washout) / washout, 0, 0.002);
    }

    [Xunit.Fact]
    public void SolveCoupledBeam_IndefiniteCompliance_IsRefused()
    {
        var input = Uniform(100, 10, 40, 1, 0, 1);
        var error = Assert.Throws<ContractError>(() => StiffnessSizingEngine.SolveCoupledBeam(input));
        Assert.Equal("STIFFNESS-BEAM", error.Code);
    }

    [Xunit.Fact]
    public void ComputeSectionInertia_RectangleBothWindings_MatchesClosedForm()
    {
        SectionPoint[] clockwise = [new(0, 0), new(0, 0.01), new(0.1, 0.01), new(0.1, 0)];
        foreach (var polygon in new[] { clockwise, clockwise.Reverse().ToArray() })
        {
            var section = StiffnessSizingEngine.ComputeSectionInertia(polygon, StiffnessConstructions.MonolithicSpar, 0.001);
            Assert.Equal(0.001, section.Area, 12);
            Assert.Equal(0.05, section.NeutralX, 12);
            Assert.Equal(0.005, section.NeutralZ, 12);
            Assert.Equal(0.1 * Math.Pow(0.01, 3) / 12, section.Ixx, 15);
            Assert.Equal(0.01 * Math.Pow(0.1, 3) / 12, section.Izz, 15);
        }
    }

    [Xunit.Fact]
    public void ComputeSectionInertia_EllipseMonolithic_SaintVenantJWithinThreePercent()
    {
        const double a = 0.05, b = 0.006;
        var polygon = Enumerable.Range(0, 720).Select(i => new SectionPoint(a * Math.Cos(2 * Math.PI * i / 720), b * Math.Sin(2 * Math.PI * i / 720))).ToArray();
        var section = StiffnessSizingEngine.ComputeSectionInertia(polygon, StiffnessConstructions.MonolithicSpar, 0.001);
        double exactJ = Math.PI * Math.Pow(a, 3) * Math.Pow(b, 3) / (a * a + b * b);
        Assert.InRange(Math.Abs(section.J - exactJ) / exactJ, 0, 0.03);
        Assert.InRange(Math.Abs(section.Ixx - Math.PI * a * Math.Pow(b, 3) / 4) / (Math.PI * a * Math.Pow(b, 3) / 4), 0, 1e-4);
    }

    [Xunit.Fact]
    public void ComputeSectionInertia_ThinBox_MatchesBredtBathoAndThinWallInertia()
    {
        const double w = 0.1, h = 0.01, t = 0.001;
        SectionPoint[] box = [new(0, 0), new(0, h), new(w, h), new(w, 0)];
        var section = StiffnessSizingEngine.ComputeSectionInertia(box, StiffnessConstructions.SkinOverCore, t);
        double perimeter = 2 * (w + h);
        Assert.Equal(t * perimeter, section.Area, 12);
        Assert.Equal(4 * w * w * h * h * t / perimeter, section.J, 12);
        double expectedIxx = t * (2 * w * h * h / 4 + 2 * h * h * h / 12);
        Assert.Equal(expectedIxx, section.Ixx, 12);
        Assert.Equal(h / 2, section.NeutralZ, 12);
    }

    [Xunit.Fact]
    public void Evaluate_FoilLoft_GivesNoseDownWashoutForPositiveFiberBiasAndNoseUpForNegative()
    {
        byte[] foil = Foil(0.112);
        var plus = StiffnessSizingEngine.Evaluate(foil, Spec(bias: 10));
        var minus = StiffnessSizingEngine.Evaluate(foil, Spec(bias: -10));
        var neutral = StiffnessSizingEngine.Evaluate(foil, Spec(bias: 0));
        Assert.True(plus.OneG.TipTwistDeg < 0, "+bias must wash the tip out");
        Assert.True(minus.OneG.TipTwistDeg > 0, "-bias must wash the tip in");
        Assert.Equal(-plus.OneG.TipTwistDeg, minus.OneG.TipTwistDeg, 9);
        Assert.Equal(0, neutral.OneG.TipTwistDeg, 12);
        Assert.True(plus.RootCouplingK > 0 && minus.RootCouplingK < 0);
        Assert.True(plus.RootEi * plus.RootGj - plus.RootCouplingK * plus.RootCouplingK > 0);
        Assert.True(plus.MinimumCompliance > 0 && minus.MinimumCompliance > 0);
        Assert.True(plus.OneG.TipDeflectionMeters > neutral.OneG.TipDeflectionMeters, "coupling softens the free-torque bending");
        Assert.True(Math.Abs(plus.OneG.TipTwistDeg) > 0.01 && Math.Abs(plus.OneG.TipTwistDeg) < 20, "washout is of foil order");
    }

    [Xunit.Fact]
    public void Evaluate_ElasticAxisAftOfAerodynamicCentre_AddsWashInTorque()
    {
        byte[] foil = Foil(0.112);
        var free = StiffnessSizingEngine.Evaluate(foil, Spec());
        var aft = StiffnessSizingEngine.Evaluate(foil, Spec() with { ElasticAxisFraction = 0.4 });
        Assert.Equal(0, free.OneG.TipTwistDeg, 12);
        Assert.True(aft.OneG.TipTwistDeg > 0);
    }

    [Xunit.Fact]
    public void Evaluate_OneGAndTwoG_AreLinearWithA21StationSpine()
    {
        var result = StiffnessSizingEngine.Evaluate(Foil(0.112), Spec(bias: 10));
        Assert.Equal(2 * result.OneG.TipDeflectionMeters, result.TwoG.TipDeflectionMeters, 12);
        Assert.Equal(2 * result.OneG.TipTwistDeg, result.TwoG.TipTwistDeg, 9);
        Assert.Equal(1, result.OneG.LoadFactor);
        Assert.Equal(2, result.TwoG.LoadFactor);
        Assert.Equal(21, result.TwoG.Spine.Count);
        Assert.Equal(0, result.TwoG.Spine[0].Eta);
        Assert.Equal(1, result.TwoG.Spine[^1].Eta);
        Assert.Equal(0, result.TwoG.Spine[0].DeflectionZ);
        Assert.Equal(0, result.TwoG.Spine[0].TwistDeg);
        Assert.Equal(result.HalfSpanMeters, result.TwoG.Spine[^1].SpanY, 12);
        Assert.Equal(result.TwoG.TipDeflectionMeters, result.TwoG.Spine[^1].DeflectionZ);
        Assert.Equal(100 * result.TwoG.TipDeflectionMeters / result.HalfSpanMeters, result.TwoG.TipDeflectionPercentSemispan, 12);
        Assert.True(result.TwoG.Spine.Zip(result.TwoG.Spine.Skip(1), (a, b) => b.SpanY > a.SpanY && b.DeflectionZ > a.DeflectionZ).All(ok => ok));
        Console.WriteLine("MEASURE stiffness_1g_tip_pct="+result.OneG.TipDeflectionPercentSemispan.ToString("F3", CultureInfo.InvariantCulture)+" twist_deg="+result.OneG.TipTwistDeg.ToString("F3", CultureInfo.InvariantCulture));
        Assert.InRange(result.OneG.TipDeflectionPercentSemispan, 0.05, 25);
    }

    [Xunit.Fact]
    public void Evaluate_LoftThicknessRatio_FeedsTheSection()
    {
        var result = StiffnessSizingEngine.Evaluate(Foil(0.112), Spec(StiffnessConstructions.MonolithicSpar));
        Assert.InRange(result.RootThicknessRatio, 0.1119, 0.1121);
        double chord = Placement.Frame(Foil(0.112), 0).ChordMeters;
        Assert.InRange(result.RootSection.EnclosedArea / (chord * chord), 0.05, 0.12);
        Assert.InRange(result.RootSection.Ixx / (chord * Math.Pow(0.112 * chord, 3)), 0.02, 0.06);
    }

    [Xunit.Fact]
    public void Evaluate_RootThicknessRatio_ThickerIsStiffer()
    {
        foreach (string construction in new[] { StiffnessConstructions.MonolithicSpar, StiffnessConstructions.SkinOverCore })
        {
        double[] ratios = [0.09, 0.112, 0.13];
        var results = ratios.Select(ratio => StiffnessSizingEngine.Evaluate(Foil(ratio), Spec(construction))).ToArray();
        Assert.True(results[0].RootEi < results[1].RootEi && results[1].RootEi < results[2].RootEi);
        Assert.True(results[0].OneG.TipDeflectionMeters > results[1].OneG.TipDeflectionMeters
            && results[1].OneG.TipDeflectionMeters > results[2].OneG.TipDeflectionMeters);
        }
    }

    [Xunit.Fact]
    public void Evaluate_MonolithicSpar_IsStifferThanThinSkinOverCoreAtSameThickness()
    {
        byte[] foil = Foil(0.112);
        var spar = StiffnessSizingEngine.Evaluate(foil, Spec(StiffnessConstructions.MonolithicSpar));
        var skin = StiffnessSizingEngine.Evaluate(foil, Spec(StiffnessConstructions.SkinOverCore));
        Assert.True(spar.RootEi > skin.RootEi);
        Assert.True(spar.OneG.TipDeflectionMeters < skin.OneG.TipDeflectionMeters);
        Assert.NotEqual(spar.RootSection.J, skin.RootSection.J);
    }

    [Xunit.Fact]
    public void Evaluate_LaminateModulus_OrdersTheDeflection()
    {
        byte[] foil = Foil(0.112);
        string[] ids = ["ud-hm-carbon-175", "ud-sm-carbon-135", "woven-carbon-70", "e-glass-40"];
        foreach (string construction in new[] { StiffnessConstructions.MonolithicSpar, StiffnessConstructions.SkinOverCore })
        {
            var results = ids.Select(id => StiffnessSizingEngine.Evaluate(foil, Spec(construction, id))).ToArray();
            for (int index = 0; index + 1 < results.Length; index++)
            {
                Assert.True(results[index].RootEi > results[index + 1].RootEi, ids[index] + " must be stiffer than " + ids[index + 1]);
                Assert.True(results[index].OneG.TipDeflectionMeters < results[index + 1].OneG.TipDeflectionMeters);
            }
        }
    }

    [Xunit.Fact]
    public void Evaluate_Aluminium_IgnoresFiberBias()
    {
        var plus = StiffnessSizingEngine.Evaluate(Foil(0.112), Spec(laminate: "alu-6061-72", bias: 10));
        Assert.Equal(0, plus.OneG.TipTwistDeg, 12);
        Assert.Equal(0, plus.RootCouplingK, 12);
    }

    [Xunit.Fact]
    public void GetLaminate_FiveKb12Presets_AndUnknownIsRefused()
    {
        string[] expected = ["ud-hm-carbon-175", "ud-sm-carbon-135", "woven-carbon-70", "e-glass-40", "alu-6061-72"];
        Assert.Equal(expected, StiffnessLaminates.All.Select(preset => preset.Id).ToArray());
        Assert.Equal(175e9, StiffnessLaminates.GetLaminate("ud-hm-carbon-175").YoungModulusPa);
        var error = Assert.Throws<ContractError>(() => StiffnessLaminates.GetLaminate("unobtainium"));
        Assert.Equal("STIFFNESS-LAMINATE", error.Code);
    }

    [Xunit.Fact]
    public void Evaluate_OutOfRangeSpec_IsRefused()
    {
        byte[] foil = Foil(0.112);
        Assert.Equal("STIFFNESS-RANGE", Assert.Throws<ContractError>(() => StiffnessSizingEngine.Evaluate(foil, Spec(bias: 60))).Code);
        Assert.Equal("STIFFNESS-RANGE", Assert.Throws<ContractError>(() => StiffnessSizingEngine.Evaluate(foil, Spec() with { TotalLoadNewtons = 0 })).Code);
        Assert.Equal("STIFFNESS-RANGE", Assert.Throws<ContractError>(() => StiffnessSizingEngine.Evaluate(foil, Spec() with { SkinThicknessMeters = 0 })).Code);
        Assert.Equal("STIFFNESS-CONSTRUCTION", Assert.Throws<ContractError>(() => StiffnessSizingEngine.Evaluate(foil, Spec("sandwich"))).Code);
        Assert.Equal("STIFFNESS-LOADSHAPE", Assert.Throws<ContractError>(() => StiffnessSizingEngine.Evaluate(foil, Spec() with { LoadShape = "triangular" })).Code);
        Assert.Equal("STIFFNESS-POLYGON", Assert.Throws<ContractError>(() => StiffnessSizingEngine.ComputeSectionInertia([new(0, 0), new(1, 0)], StiffnessConstructions.MonolithicSpar, 0.001)).Code);
    }

    [Xunit.Fact]
    public void Evaluate_SameInput_IsBitIdentical()
    {
        var first = StiffnessSizingEngine.Evaluate(Foil(0.112), Spec(bias: 10));
        var second = StiffnessSizingEngine.Evaluate(Foil(0.112), Spec(bias: 10));
        Assert.Equal(first.OneG.Spine, second.OneG.Spine);
        Assert.Equal(first.TwoG.Spine, second.TwoG.Spine);
        Assert.Equal(first.RootEi, second.RootEi);
    }

    [Xunit.Fact]
    public void Evaluate_RealLoft_RunsWithinTheLatencyBudget()
    {
        byte[] foil = Foil(0.112);
        var spec = Spec(bias: 10);
        _ = StiffnessSizingEngine.Evaluate(foil, spec);
        var times = new List<double>();
        for (int run = 0; run < 15; run++)
        {
            var watch = Stopwatch.StartNew();
            _ = StiffnessSizingEngine.Evaluate(foil, spec);
            watch.Stop();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        Console.WriteLine("MEASURE stiffness_evaluate_best_ms=" + times[0].ToString("F3", CultureInfo.InvariantCulture)
            + " median_ms=" + times[7].ToString("F3", CultureInfo.InvariantCulture));
        // The best of 15 warmed runs: the budget is on the work, and a parallel test collection can only add time, never remove it.
        Assert.True(times[0] <= 25, "best Evaluate took " + times[0].ToString("F3", CultureInfo.InvariantCulture) + " ms");
    }

    [Xunit.Fact]
    public void Evaluate_Result_CarriesTheSizingOnlyScopeAndACleanDisclosure()
    {
        var result = StiffnessSizingEngine.Evaluate(Foil(0.112), Spec());
        Assert.Equal("sizing-only-not-structural-signoff", result.Scope);
        Assert.Equal(StiffnessScope.Disclosure, result.Disclosure);
        Assert.Contains("not a structural sign-off", result.Disclosure, StringComparison.Ordinal);
        foreach (string banned in new[] { "certified", "validated", "safe" })
            Assert.DoesNotContain(banned, result.Disclosure, StringComparison.OrdinalIgnoreCase);
    }
}
