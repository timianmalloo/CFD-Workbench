using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

// XS r9 (README): lift slopes of the product, by the product's own path.
//   probe lattice [wing file]    the lattice of the product: the slope of a section on a very long wing, and of one real wing
//   probe estimate <out>         lift and drag of the section estimate, and the contours for XFOIL
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
(string Id, double Tc)[] sections = [("naca-4412", 0.12), ("naca-4415", 0.15), ("naca-64-412", 0.12), ("naca-23012", 0.12), ("naca-23015", 0.15), ("naca-0012", 0.12), ("naca-64-012", 0.12)];

if (args[0] == "lattice") Lattice(); else Estimate(args[1]);

byte[] Straight(string id, double tc, double span, double chord) => MultiSectionRecipeSeeder.EmitFoilDsl(new MultiSectionWingSpec(id, span, chord, chord,
    PlanformOutline.Tapered, ArchFamily.Flat, 0, 0, 0, [new("root", 0.0, id, tc), new("55%", 0.55, id, tc), new("tip", 1.0, id, tc)])).FoilDslBytes;

void Lattice()
{
    WaterRecord water = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
    foreach (var (id, tc) in sections)
        foreach (double chord in new[] { 0.02, 0.04 })
            Slope($"{id}, straight wing, span 5 m, chord {chord * 1000:0} mm", Straight(id, tc, 5, chord), water);
    if (args.Length > 1) Slope("the wing file", File.ReadAllBytes(args[1]), water);
}

void Slope(string name, byte[] foil, WaterRecord water)
{
    using var session = new AuthoringSession();
    session.Open(foil, Guid.NewGuid().ToString("D"), true);
    byte[] source = session.Snapshot().Source;
    var method = new ProductWingMethod();
    var placed = Placement.Sections(source, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
    var reference = method.Reference(source);
    const double speed = 7.7;
    var wing = new List<(double, double)>();
    var section = new List<(double, double)>();
    for (int alpha = -2; alpha <= 6; alpha += 2)
    {
        LatticeSolution solution = method.Solve(placed, OperatingPoints.Custom(speed, alpha, 0.5), water, CancellationToken.None);
        double a = alpha * Math.PI / 180;
        wing.Add((alpha, solution.Forces.Sum(f => -f.Fx * Math.Sin(a) + f.Fz * Math.Cos(a)) / (0.5 * water.Rho * speed * speed * reference.SRef)));
        LatticeStrip middle = solution.Strips.MinBy(strip => Math.Abs(strip.Eta))!;
        section.Add((alpha + middle.TwistDeg - middle.InducedAngleDeg, middle.ClLocal));
    }
    var (whole, wholeZero) = Line(wing);
    var (local, localZero) = Line(section);
    Console.WriteLine($"{name}: aspect ratio {reference.BRef * reference.BRef / reference.SRef:0.00}; wing {whole:0.0000} per degree, zero lift at {wholeZero:0.00}; middle strip against its own angle {local:0.0000} per degree, zero lift at {localZero:0.00}");
}

static (double Slope, double Zero) Line(List<(double X, double Y)> points)
{
    double mx = points.Average(p => p.X), my = points.Average(p => p.Y);
    double slope = points.Sum(p => (p.X - mx) * (p.Y - my)) / points.Sum(p => (p.X - mx) * (p.X - mx));
    return (slope, mx - my / slope);
}

void Estimate(string folder)
{
    Directory.CreateDirectory(folder);
    var source = new NeuralFoilPolarSource(_ => null);
    var table = new StringBuilder("section,re,ncrit,source,alpha,cl,cd\n");
    foreach (var (id, tc) in sections)
    {
        NeuralFoilSection drawn = RunPolarResolver.SectionsAt(Straight(id, tc, 0.8, 0.118), [0.0])[0.0];
        Console.WriteLine($"{id}: largest residual of the fit {CstFit.Fit(drawn).MaxResidual:0.0e+00} c");
        var text = new StringBuilder(id + "\n");
        for (int i = drawn.X.Count - 1; i >= 0; i--) text.Append($"{drawn.X[i]:0.0000000000} {drawn.Upper[i]:0.0000000000}\n");
        for (int i = 1; i < drawn.X.Count; i++) text.Append($"{drawn.X[i]:0.0000000000} {drawn.Lower[i]:0.0000000000}\n");
        File.WriteAllText(Path.Combine(folder, id + ".dat"), text.ToString());
        foreach (int re in new[] { 700_000, 1_000_000, 1_500_000, 2_000_000, 3_000_000 })
            foreach (int ncrit in new[] { 2, 4, 9 })
                for (int quarter = -24; quarter <= 32; quarter++)
                {
                    NeuralFoilPrediction value = source.Evaluate(drawn, quarter / 4.0, re, ncrit, CancellationToken.None).Prediction ?? throw new InvalidOperationException(id);
                    table.Append($"{id},{re},{ncrit},product,{quarter / 4.0},{value.Cl:0.000000},{value.Cd:0.0000000}\n");
                }
    }
    File.WriteAllText(Path.Combine(folder, "estimate.csv"), table.ToString());
}
