using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

// XS r9 (README): lift slopes of the product, by the product's own path.
//   probe lattice [wing file]    the lattice of the product: the slope of a section on a very long wing, and of one real wing
//   probe estimate <ordinates.csv> <out>    the estimate on the tunnel's own sections, the contours for XFOIL, and lattice.csv for the same sections
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
(string Id, double Tc)[] sections = [("naca-4412", 0.12), ("naca-4415", 0.15), ("naca-64-412", 0.12), ("naca-23012", 0.12), ("naca-23015", 0.15), ("naca-0012", 0.12), ("naca-64-012", 0.12)];

if (args[0] == "lattice") Lattice(); else Estimate(args[1], args[2]);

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

(double Slope, double Zero) Slope(string name, byte[] foil, WaterRecord water)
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
    return (local, localZero);
}

static (double Slope, double Zero) Line(List<(double X, double Y)> points)
{
    double mx = points.Average(p => p.X), my = points.Average(p => p.Y);
    double slope = points.Sum(p => (p.X - mx) * (p.Y - my)) / points.Sum(p => (p.X - mx) * (p.X - mx));
    return (slope, mx - my / slope);
}

void Estimate(string ordinates, string folder)
{
    Directory.CreateDirectory(folder);
    var source = new NeuralFoilPolarSource(_ => null);
    WaterRecord water = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
    var table = new StringBuilder("section,re,ncrit,source,alpha,cl,cd\n");
    var lattice = new StringBuilder("section,slope,zero_lift,frame_turn,counted\n");
    // A dash stands for the shared nose or for the closing point behind an open edge: neither is a printed ordinate.
    var printed = File.ReadLines(ordinates).Skip(1).Select(line => line.Split(',')).Where(field => field[2] is "upper" or "lower" && field[4] != "" && !field[5].StartsWith("second"))
        .GroupBy(field => field[1]).ToDictionary(group => group.Key, group => group.ToLookup(field => field[2], field => (X: double.Parse(field[3]) / 100, Y: double.Parse(field[4]) / 100)));
    foreach (var (id, sides) in printed)
    {
        (double X, double Y)[] upper = [.. sides["upper"]], lower = [.. sides["lower"]];
        if (upper[0].X > 0) upper = [(0, 0), .. upper];
        double[] stations = Enumerable.Range(0, 101).Select(i => (1 - double.CosPi(i / 100.0)) / 2).ToArray();
        NeuralFoilSection section = new(new string('0', 64), id, stations, stations.Select(Cubic(upper)).ToArray(), stations.Select(Cubic(lower)).ToArray());
        CstFitResult fit = CstFit.Fit(section);
        double atPrinted = Math.Max(upper.Max(p => Math.Abs(CstFit.Ordinate(fit.Parameters, p.X, true) - p.Y)), lower.Max(p => Math.Abs(CstFit.Ordinate(fit.Parameters, p.X, false) - p.Y)));
        bool ends = atPrinted > NeuralFoilPolarSource.MaxCstResidual, refused = fit.MaxResidual > NeuralFoilPolarSource.MaxCstResidual;
        Console.WriteLine($"{id}: fit residual at the printed points {atPrinted:0.0e+00} c{(ends ? ", ENDS" : "")}; between them {fit.MaxResidual:0.0e+00} c{(refused ? ", the product itself refuses this contour as drawn" : "")}");
        var text = new StringBuilder(id + "\n");
        for (int i = 100; i >= 0; i--) text.Append($"{stations[i]:0.0000000000} {section.Upper[i]:0.0000000000}\n");
        for (int i = 1; i <= 100; i++) text.Append($"{stations[i]:0.0000000000} {section.Lower[i]:0.0000000000}\n");
        File.WriteAllText(Path.Combine(folder, id + ".dat"), text.ToString());
        // The lattice takes the section as a person would bring it in: the .dat file replaces the section of a straight wing.
        var dat = new ReplaceSource.Coordinates(id, new Provenance("dat:xs-r9", false), Encoding.UTF8.GetBytes(text.ToString()));
        ReplacePreview replaced = SectionReplace.Preview(Straight("naca-4412", 0.12, 5, 0.02), 0, SectionScope.Shared, dat, ReplaceScope.BlendChain);
        if (replaced.Bytes is null) Console.WriteLine($"{id}: the product does not draw this section: {replaced.RefusalReason}");
        else
        {
            var (slope, zero) = Slope(id + ", the tunnel's section, straight wing", replaced.Bytes, water);
            lattice.Append($"{id},{slope:0.00000},{zero:0.000},{replaced.Report?.FrameRotationDegrees:0.000},{(ends ? "no" : "yes")}\n");
            // Shown only: the estimate as the product makes it for a section that a person brings in, on the chord that the product gives it.
            NeuralFoilSection imported = RunPolarResolver.SectionsAt(replaced.Bytes, [0.0])[0.0];
            double left = CstFit.Fit(imported).MaxResidual;
            Console.WriteLine($"{id}: brought in as a .dat file, turned by {replaced.Report?.FrameRotationDegrees:0.000} degrees; fit residual {left:0.0e+00} c{(left > NeuralFoilPolarSource.MaxCstResidual ? ", refused" : "")}");
            if (left <= NeuralFoilPolarSource.MaxCstResidual) Rows(id, "imported", (alpha, re, ncrit) => source.Evaluate(imported, alpha, re, ncrit, CancellationToken.None).Prediction!);
        }
        if (ends) continue;
        Rows(id, "product", (alpha, re, ncrit) => refused ? NeuralFoilNetwork.FromEmbedded().Predict(fit.Parameters, alpha, re, ncrit)
            : source.Evaluate(section, alpha, re, ncrit, CancellationToken.None).Prediction ?? throw new InvalidOperationException(id));
    }
    File.WriteAllText(Path.Combine(folder, "estimate.csv"), table.ToString());
    File.WriteAllText(Path.Combine(folder, "lattice.csv"), lattice.ToString());

    void Rows(string id, string name, Func<double, int, int, NeuralFoilPrediction> at)
    {
        foreach (int re in new[] { 700_000, 1_000_000, 1_500_000, 2_000_000, 3_000_000 })
            foreach (int ncrit in new[] { 2, 4, 9 })
                for (int quarter = -28; quarter <= 32; quarter++)
                {
                    NeuralFoilPrediction value = at(quarter / 4.0, re, ncrit);
                    table.Append($"{id},{re},{ncrit},{name},{quarter / 4.0},{value.Cl:0.000000},{value.Cd:0.0000000}\n");
                }
    }
}

// The same curve as in XS r8: a natural cubic through the printed points in the root of x, where the nose is smooth.
static Func<double, double> Cubic((double X, double Y)[] side)
{
    double[] s = side.Select(point => Math.Sqrt(point.X)).ToArray(), y = side.Select(point => point.Y).ToArray();
    int n = s.Length;
    double[] curvature = new double[n], work = new double[n];
    for (int i = 1; i < n - 1; i++)
    {
        double ratio = (s[i] - s[i - 1]) / (s[i + 1] - s[i - 1]), pivot = ratio * curvature[i - 1] + 2;
        curvature[i] = (ratio - 1) / pivot;
        double jump = (y[i + 1] - y[i]) / (s[i + 1] - s[i]) - (y[i] - y[i - 1]) / (s[i] - s[i - 1]);
        work[i] = (6 * jump / (s[i + 1] - s[i - 1]) - ratio * work[i - 1]) / pivot;
    }
    for (int i = n - 2; i >= 0; i--) curvature[i] = curvature[i] * curvature[i + 1] + work[i];
    return x =>
    {
        double at = Math.Clamp(Math.Sqrt(x), s[0], s[^1]);
        int i = Math.Clamp(Array.FindIndex(s, value => value >= at), 1, n - 1);
        double h = s[i] - s[i - 1], a = (s[i] - at) / h, b = (at - s[i - 1]) / h;
        return a * y[i - 1] + b * y[i] + ((a * a * a - a) * curvature[i - 1] + (b * b * b - b) * curvature[i]) * h * h / 6;
    };
}
