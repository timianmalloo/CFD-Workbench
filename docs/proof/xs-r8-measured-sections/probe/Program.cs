using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core.WingDesign;

// XS r8: the product's lift and drag on the measured contours (README, sections 2 and 3).
//   probe <contours.csv> <out> <set>...    estimate.csv for the named sets (A1, A2, A2-outer, B), and one contour a set for XFOIL
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var source = new NeuralFoilPolarSource(_ => null);
Directory.CreateDirectory(args[1]);
var contours = File.ReadLines(args[0]).Skip(1).Select(line => line.Split(',')).GroupBy(field => field[0], field => (X: double.Parse(field[1]), Y: double.Parse(field[2])))
    .ToDictionary(group => group.Key, group => OnStations(group.Key, [.. group]));
contours["B"] = Catalog4412();
var printed = new Dictionary<(string, int), double>
{
    [("A1", 100000)] = 100029, [("A1", 200000)] = 199879, [("A1", 300000)] = 300289, [("A1", 350000)] = 349865, [("A1", 460000)] = 459961, [("A1", 500000)] = 500094
};
// The product refuses this contour for its residual between the measured points; the CFD lens lets this set alone go on (README, section 5.2).
const string PastTheLimit = "A2";
var measured = File.ReadLines(args[0]).Skip(1).Select(line => line.Split(',')).ToLookup(field => field[0], field => (X: double.Parse(field[1]), Y: double.Parse(field[2])));
var table = new StringBuilder("contour,re,ncrit,source,alpha,cl,cd\n");
foreach (var (name, section) in contours.Where(set => args.Skip(2).Contains(set.Key)))
{
    CstFitResult fit = CstFit.Fit(section);
    Console.WriteLine($"{name}: largest residual of the fit {fit.MaxResidual:0.0e+00} c (rms {fit.RmsResidual:0.0e+00}), trailing edge {section.Upper[^1] - section.Lower[^1]:0.00000} c, fitted {fit.Parameters.TrailingEdge:0.00000} c");
    if (measured.Contains(name))
    {
        (double X, double Y)[] points = [.. measured[name]];
        int nose = Array.IndexOf(points, points.MinBy(point => point.X));
        double worst = points.Select((point, i) => Math.Abs(CstFit.Ordinate(fit.Parameters, point.X, i <= nose) - point.Y)).Max();
        Console.WriteLine($"{name}: largest residual at the measured points {worst:0.0e+00} c");
        if (worst > NeuralFoilPolarSource.MaxCstResidual) throw new InvalidOperationException(name + " ends: the residual at its measured points is over the limit.");
    }
    var text = new StringBuilder(name + "\n");
    for (int i = section.X.Count - 1; i >= 0; i--) text.Append($"{section.X[i]:0.00000000} {section.Upper[i]:0.00000000}\n");
    for (int i = 1; i < section.X.Count; i++) text.Append($"{section.X[i]:0.00000000} {section.Lower[i]:0.00000000}\n");
    File.WriteAllText(Path.Combine(args[1], name + ".dat"), text.ToString());
    int[] speeds = name == "B" ? [800000, 1090000, 1310000] : name == "A1" ? [100000, 200000, 300000, 350000, 460000, 500000] : [100000, 200000, 300000];
    foreach (int re in speeds)
        foreach (double ncrit in new double[] { 2, 4, 7, 9, 11 })
            for (int quarter = -20; quarter <= 36; quarter++)
            {
                double reynolds = printed.GetValueOrDefault((name, re), re);
                NeuralFoilPrediction value = name == PastTheLimit ? NeuralFoilNetwork.FromEmbedded().Predict(fit.Parameters, quarter / 4.0, reynolds, ncrit)
                    : source.Evaluate(section, quarter / 4.0, reynolds, ncrit, CancellationToken.None).Prediction ?? throw new InvalidOperationException(name);
                table.Append($"{name},{re},{ncrit},product,{quarter / 4.0},{value.Cl:0.000000},{value.Cd:0.0000000}\n");
            }
}
File.WriteAllText(Path.Combine(args[1], "estimate.csv"), table.ToString());

// The measured points of one side on the 101 stations of the product: a natural cubic through them in the root of x, where the nose is smooth.
NeuralFoilSection OnStations(string name, (double X, double Y)[] points)
{
    int nose = Array.IndexOf(points, points.MinBy(point => point.X));
    double[] stations = Enumerable.Range(0, 101).Select(i => (1 - double.CosPi(i / 100.0)) / 2).ToArray();
    var upper = Cubic([.. points[..(nose + 1)].Reverse()]);
    var lower = Cubic(points[nose..]);
    return new(new string('0', 64), name, stations, stations.Select(upper).ToArray(), stations.Select(lower).ToArray());
}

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

// NACA 4412 of the catalog, as a recipe draws it (the path of XS r7).
static NeuralFoilSection Catalog4412()
{
    const string id = "naca-4412";
    var spec = new MultiSectionWingSpec(id, 0.8, 0.118, 0.060, PlanformOutline.Tapered, ArchFamily.Flat, 0, 0, 0,
        [new("root", 0.0, id, 0.12), new("55%", 0.55, id, 0.12), new("tip", 1.0, id, 0.12)]);
    return RunPolarResolver.SectionsAt(MultiSectionRecipeSeeder.EmitFoilDsl(spec).FoilDslBytes, [0.0])[0.0];
}
