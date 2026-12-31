using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

// XS r7: the shapes and the section estimates of the product, by the product's own path (README, section 3).
//   probe shapes <foil> <out>       drawn (D) and fitted (F) contour of every section and blend, and shapes.tsv
//   probe polars <foil> <out>       the product's Cl and Cd at every point of the grid, and at the planted angle
//   probe wing <foil> <kg> <out>    the strips of one wing at 10, 15 and 20 kn, with the same two contours per strip
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const double PlantedShiftDeg = 0.5;
// Each section at the thickness that the recipes of OfflineWingStrategist.cs give it where they use it most.
(string Id, double Tc)[] sections =
[
    ("cfdw-surf-118", 0.118), ("cfdw-surf-105", 0.102), ("cfdw-tip-ramp-084", 0.084),
    ("cfdw-glide-root-115", 0.115), ("cfdw-dw-105", 0.110), ("cfdw-dw-092", 0.092), ("cfdw-race-085", 0.085),
    ("cfdw-race-075", 0.075), ("cfdw-speed-082", 0.082), ("naca-63-210", 0.098), ("naca-63-412", 0.108),
    ("naca-64-210", 0.096), ("naca-66-209", 0.088), ("naca-4412", 0.12), ("naca-0012", 0.12)
];
// Three blends of the wing file, as the product builds a strip there.
(string Id, double Eta)[] blends = [("blend-25", 0.25), ("blend-50", 0.50), ("blend-75", 0.75)];
double[] reynolds = [100_000, 200_000, 500_000, 1_000_000, 1_500_000];
double[] ncrits = [2, 4, 9];
var source = new NeuralFoilPolarSource(_ => null);
string folder = args[^1];
byte[] wingFile = File.ReadAllBytes(args[1]);
Directory.CreateDirectory(folder);

switch (args[0])
{
    case "shapes": Shapes(); break;
    case "polars": Polars(); break;
    case "wing": Wing(wingFile, double.Parse(args[2])); break;
    default: throw new ArgumentException(args[0]);
}

// A straight wing with this one section at every station, written by the recipe seeder, and read back as a run reads it.
(byte[] Foil, NeuralFoilSection Section) Drawn(string id, double tc)
{
    var spec = new MultiSectionWingSpec(id, 0.8, 0.118, 0.060, PlanformOutline.Tapered, ArchFamily.Flat, 0, 0, 0,
        [new("root", 0.0, id, tc), new("55%", 0.55, id, tc), new("tip", 1.0, id, tc)]);
    byte[] foil = MultiSectionRecipeSeeder.EmitFoilDsl(spec).FoilDslBytes;
    return (foil, RunPolarResolver.SectionsAt(foil, [0.0])[0.0]);
}

IEnumerable<(string Id, NeuralFoilSection Section)> All()
{
    foreach (var (id, tc) in sections) yield return (id, Drawn(id, tc).Section);
    var placed = RunPolarResolver.SectionsAt(wingFile, blends.Select(blend => blend.Eta).ToArray());
    foreach (var (id, eta) in blends) yield return (id, placed[eta]);
}

void Shapes()
{
    var catalog = Catalog.Load().ToDictionary(entry => entry.Id);
    var table = new StringBuilder("section\tthickness_drawn\tcatalog_to_drawn_max\tdrawn_to_fitted_max\tdrawn_to_fitted_rms\tte_gap_drawn\tte_gap_fitted\n");
    foreach (var (id, drawn) in All())
    {
        CstFitResult fit = CstFit.Fit(drawn);
        string worst = catalog.TryGetValue(id, out CatalogEntry? entry) ? $"{CatalogToDrawn(id, entry.Coordinates!):0.00e+00}" : "-";
        Contours(id, drawn, fit.Parameters);
        table.Append($"{id}\t{drawn.X.Select((_, i) => drawn.Upper[i] - drawn.Lower[i]).Max():0.00000}\t{worst}\t{fit.MaxResidual:0.00e+00}\t{fit.RmsResidual:0.00e+00}\t{drawn.Upper[^1] - drawn.Lower[^1]:0.000000}\t{fit.Parameters.TrailingEdge:0.000000}\n");
    }
    Write("shapes.tsv", table);
}

// The largest vertical distance between the catalog's points and the section that the product draws, at the catalog's own thickness.
double CatalogToDrawn(string id, byte[] coordinates)
{
    (double X, double Y)[] points = [.. Encoding.UTF8.GetString(coordinates).Split('\n').Skip(1).Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Where(field => field.Length == 2).Select(field => (Math.Clamp(double.Parse(field[0]), 0, 1), double.Parse(field[1])))];
    int nose = Array.IndexOf(points, points.MinBy(point => point.X));
    (double X, double Y)[] upper = [.. points[..(nose + 1)].Reverse()], lower = points[nose..];
    static double At((double X, double Y)[] side, double x)
    {
        int i = Math.Clamp(Array.FindIndex(side, point => point.X >= x), 1, side.Length - 1);
        return side[i - 1].Y + (side[i].Y - side[i - 1].Y) * (x - side[i - 1].X) / (side[i].X - side[i - 1].X);
    }
    double own = Enumerable.Range(1, 1998).Max(i => At(upper, i / 1999.0) - At(lower, i / 1999.0));
    byte[] foil = Drawn(id, own).Foil;
    double worst = 0;
    foreach (bool isUpper in new[] { true, false })
    {
        (double X, double Y)[] side = isUpper ? upper : lower;
        SectionSample placed = Placement.Sections(foil, [0.0], side.Select(point => point.X).ToArray(), CancellationToken.None)[0];
        for (int i = 0; i < side.Length; i++)
            worst = Math.Max(worst, Math.Abs(placed.Camber[i] + (isUpper ? 1 : -1) * placed.Thickness[i] / 2 - side[i].Y));
    }
    return worst;
}

// Both contours on the product's own 101 chord stations a side: upper trailing edge, nose, lower trailing edge.
void Contours(string name, NeuralFoilSection drawn, CstParameters fit)
{
    foreach (bool fitted in new[] { false, true })
    {
        var text = new StringBuilder(name + (fitted ? "-F" : "-D") + "\n");
        double Y(int i, bool upper) => fitted ? CstFit.Ordinate(fit, drawn.X[i], upper) : upper ? drawn.Upper[i] : drawn.Lower[i];
        for (int i = drawn.X.Count - 1; i >= 0; i--) text.Append($"{drawn.X[i]:0.0000000000} {Y(i, true):0.0000000000}\n");
        for (int i = 1; i < drawn.X.Count; i++) text.Append($"{drawn.X[i]:0.0000000000} {Y(i, false):0.0000000000}\n");
        Write(name + (fitted ? "-F" : "-D") + ".dat", text);
    }
}

void Polars()
{
    var table = new StringBuilder("section\tre\tncrit\talpha\tcl\tcd\tcl_shifted\tcd_shifted\tconfidence\n");
    foreach (var (id, drawn) in All())
    {
        foreach (double re in reynolds)
            foreach (double ncrit in ncrits)
                for (int alpha = -4; alpha <= 10; alpha++)
                {
                    NeuralFoilPrediction at = At(drawn, alpha, re, ncrit), shifted = At(drawn, alpha + PlantedShiftDeg, re, ncrit);
                    table.Append($"{id}\t{re:0}\t{ncrit:0}\t{alpha}\t{at.Cl:0.000000}\t{at.Cd:0.0000000}\t{shifted.Cl:0.000000}\t{shifted.Cd:0.0000000}\t{at.AnalysisConfidence:0.000}\n");
                }
    }
    Write("product.tsv", table);
}

NeuralFoilPrediction At(NeuralFoilSection section, double alpha, double re, double ncrit) =>
    source.Evaluate(section, alpha, re, ncrit, CancellationToken.None).Prediction ?? throw new InvalidOperationException("no estimate: " + section.Family);

void Wing(byte[] foil, double kilograms)
{
    using var session = new AuthoringSession();
    session.Open(foil, Guid.NewGuid().ToString("D"), true);
    byte[] accepted = session.Snapshot().Source;
    WaterRecord water = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
    var method = new ProductWingMethod();
    var placed = Placement.Sections(accepted, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
    var table = new StringBuilder("knots\tstrip\teta\tre\talpha\tcl_strip\tnewton_per_cd\tcd2\tcd4\tcl2\tcl4\n");
    var totals = new StringBuilder("knots\talpha\tcl_wing\tinduced_N\tproduct_N_ncrit2\tproduct_N_ncrit4\tstate\n");
    var done = new HashSet<double>();
    foreach (double knots in new[] { 10.0, 15.0, 20.0 })
    {
        double speed = knots * DisciplinePresets.KnotsToMps, load = kilograms * 9.80665;
        double qS = 0.5 * water.Rho * speed * speed * method.Reference(accepted).SRef;
        SearchResult found = OperatingSearch.FindAlpha(alpha => new StripValue(method.Solve(placed, OperatingPoints.Custom(speed, alpha, 0.5), water, CancellationToken.None)
            .Forces.Sum(f => -f.Fx * Math.Sin(alpha * Math.PI / 180) + f.Fz * Math.Cos(alpha * Math.PI / 180)) / qS, null), load / qS, -4, 10, "xs-r7");
        if (found.Value is not { } trimmed) { totals.Append($"{knots}\tno trim from -4 to 10 degrees\n"); continue; }
        AnalysisRun run = new AnalysisService(session, method).EvaluateAsync(OperatingPoints.Custom(speed, trimmed, 0.5), water, Tier.VlmStrip, new Scope.Wing(), CancellationToken.None).GetAwaiter().GetResult();
        WingSpeedDrag drag = WingSpeedDrag.Of(run, accepted);
        (double n2, double n4, string state) = drag switch
        {
            WingSpeedDrag.Checked c => (c.DragNcrit2.Value!.Value, c.DragNcrit4.Value!.Value, "in the admitted Re range"),
            WingSpeedDrag.Flagged f => (f.Drag.DragNcrit2N, f.Drag.DragNcrit4N, "flagged"),
            WingSpeedDrag.None n => (double.NaN, double.NaN, n.Reason),
            _ => throw new InvalidOperationException()
        };
        totals.Append($"{knots}\t{trimmed:0.0000}\t{load / qS:0.0000}\t{Loads.InducedDrag(run).Value:0.0000}\t{n2:0.0000}\t{n4:0.0000}\t{state}\n");
        double[] etas = run.Strips.Select(strip => Math.Abs(strip.Eta)).Distinct().ToArray();
        var byEta = RunPolarResolver.SectionsAt(accepted, etas);
        foreach (StripLoad strip in run.Strips.Where(strip => strip.Eta > 0))
        {
            NeuralFoilSection section = byEta[Math.Abs(strip.Eta)];
            NeuralFoilPrediction two = At(section, strip.AlphaEff, strip.ReLocal, 2), four = At(section, strip.AlphaEff, strip.ReLocal, 4);
            // Both halves of the wing.
            double newtons = 2 * 0.5 * water.Rho * speed * speed * strip.Chord * Loads.StripWidth(run, strip);
            table.Append($"{knots}\t{strip.J}\t{strip.Eta:0.000000}\t{strip.ReLocal:0}\t{strip.AlphaEff:0.0000}\t{strip.ClLocal:0.0000}\t{newtons:0.000000}\t{two.Cd:0.0000000}\t{four.Cd:0.0000000}\t{two.Cl:0.000000}\t{four.Cl:0.000000}\n");
            if (done.Add(Math.Abs(strip.Eta))) Contours("strip-" + strip.J, section, CstFit.Fit(section).Parameters);
        }
    }
    Write("strips.tsv", table);
    Write("totals.tsv", totals);
}

void Write(string name, StringBuilder text) => File.WriteAllText(Path.Combine(folder, name), text.ToString());
