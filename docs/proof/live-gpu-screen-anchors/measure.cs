#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// The measurement of README.md: how low, and how high, the critical speed of the Live GPU screen reads against a panel that is solved at the
// point itself, for each choice of the angles where the panels are solved. It calls the panel method and the lattice, not the simulator.
// dotnet run -c Release docs/proof/live-gpu-screen-anchors/measure.cs
using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
double[] etas = [0.0, 0.38, 0.85, 0.96];
double[] grid = [.. Enumerable.Range(0, 41).Select(i => -4.0 + 0.25 * i)];
int[] degrees = [.. Enumerable.Range(0, 11).Select(i => 4 * i)];   // -4 to +6 in steps of 1, as places in the grid
int At(double angle) => (int)Math.Round((angle + 4.0) * 4);

// One station of one wing: the Cp of every node and the lowest Cp of the direct solves, at each angle of the grid.
var stations = new List<(string Wing, double Eta, double[][] Nodes, double[] Direct)>();
foreach (var (name, foil) in Wings.All())
{
    var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 12, NChord = 2 }));
    var sections = Placement.Sections(foil, method.Settings.SectionEtas!, method.Settings.SectionXs!, default);
    var strips = grid.Select(a => method.Solve(sections, new OperatingPoint(16.0 * 0.5144444444444445, 101_325.0, 0.45, "root-le", a, null), WaterTable.At(18.0, 35.0), default)
        .Strips.Where(s => s.Y >= 0).ToArray()).ToArray();
    var samples = PanelMethod.SampleSections(foil, etas, PanelMethod.GoverningPanelCount);
    for (int e = 0; e < etas.Length; e++)
    {
        var panel = PanelMethod.Prepare(samples[e]);
        double Angle(int i) => strips[i].MinBy(s => Math.Abs(s.Eta - etas[e])) is { } s ? grid[i] + s.TwistDeg - s.InducedAngleDeg : double.NaN;
        var solved = Enumerable.Range(0, grid.Length).Select(i => panel.Solve(Angle(i))).ToArray();
        const int omitted = PanelMethod.CpMinTrailingEdgePanelsPerSide;
        stations.Add((name, etas[e], [.. solved.Select(r => r.Upper.Skip(omitted).Concat(r.Lower.SkipLast(omitted)).Select(p => p.Cp).ToArray())],
            [.. solved.Select(r => r.CpMin)]));
    }
}

// The critical speed shown over the direct one: above 1 the screen reads too safe.
double Ratio((string Wing, double Eta, double[][] Nodes, double[] Direct) s, double[] anchors, int i)
{
    int k = Math.Clamp(Array.FindIndex(anchors, a => a >= grid[i] - 1e-9), 1, anchors.Length - 1);
    var (lo, hi) = (s.Nodes[At(anchors[k - 1])], s.Nodes[At(anchors[k])]);
    double t = (grid[i] - anchors[k - 1]) / (anchors[k] - anchors[k - 1]), shown = double.PositiveInfinity;
    for (int n = 0; n < lo.Length; n++) shown = Math.Min(shown, lo[n] + t * (hi[n] - lo[n]));
    return Math.Sqrt(s.Direct[i] / shown);
}
(double Low, double Cruise, double High) Judge(double[] anchors, IEnumerable<int> at)
{
    double low = 9, cruise = 9, high = 0;
    foreach (var s in stations)
        foreach (int i in at)
        {
            double a = Ratio(s, anchors, i);
            low = Math.Min(low, a);
            if (grid[i] is >= -1 and <= 5) cruise = Math.Min(cruise, a);
            high = Math.Max(high, a);
        }
    return (low, cruise, high);
}

// Added anchors on the half degrees; the best set of each size is the one whose lowest reading is highest.
double[] free = [.. grid.Where(a => a * 2 == Math.Round(a * 2) && a is > -4 and < 6 && a != 0)];
IEnumerable<double[]> Choose(int count, int from = 0) => count == 0 ? [[]]
    : Enumerable.Range(from, free.Length - from).SelectMany(i => Choose(count - 1, i + 1).Select(rest => (double[])[free[i], .. rest]));
int[] all = [.. Enumerable.Range(0, grid.Length)];
Console.WriteLine("| added anchors | anchors (deg) | lowest | lowest, -1 to +5 | highest | lowest at every quarter degree | the same, -1 to +5 | highest at every quarter degree |\n|---|---|---|---|---|---|---|---|");
double[] built = [-4, -1.5, 0, 1.5, 3.5, 6];
var best = new List<double[]>();
for (int count = 0; count <= 5; count++)
{
    if (count == 5 && best.Any(b => b.SequenceEqual(built))) break;
    var set = count == 5 ? built : Choose(count).Select(add => (double[])[.. add.Concat([-4.0, 0.0, 6.0]).Order()]).MaxBy(a => Judge(a, degrees).Low)!;
    best.Add(set);
    var (low, cruise, high) = Judge(set, degrees);
    var (qLow, qCruise, qHigh) = Judge(set, all);
    Console.WriteLine($"| {set.Length - 3} | {string.Join(", ", set)} | {low:0.000} | {cruise:0.000} | {high:0.000} | {qLow:0.000} | {qCruise:0.000} | {qHigh:0.000} |");
}
Console.WriteLine("\nOne added anchor, by its angle: the lowest reading, and the lowest from -1 to +5 degrees.\n\n| added (deg) | lowest | lowest, -1 to +5 |\n|---|---|---|");
foreach (double a in free)
{
    var (low, cruise, _) = Judge([.. new[] { a, -4.0, 0.0, 6.0 }.Order()], degrees);
    Console.WriteLine($"| {a} | {low:0.000} | {cruise:0.000} |");
}
foreach (var set in best)
{
    Console.WriteLine($"\nAnchors {string.Join(", ", set)}: lowest to highest over the four spans, against 400 panels.\n\n| wing | {string.Join(" | ", degrees.Select(i => grid[i].ToString("+0;-0;0")))} |\n|---|{string.Concat(degrees.Select(_ => "---|"))}");
    foreach (var wing in stations.GroupBy(s => s.Wing))
        Console.WriteLine($"| {wing.Key} | {string.Join(" | ", degrees.Select(i => { var r = wing.Select(s => Ratio(s, set, i)).ToArray(); return $"{r.Min():0.000} to {r.Max():0.000}"; }))} |");
}
Console.WriteLine("\nThe built anchors at every quarter degree, by wing.\n\n| wing | lowest | where | lowest, -1 to +5 | where | highest |\n|---|---|---|---|---|---|");
foreach (var wing in stations.GroupBy(s => s.Wing))
{
    var points = wing.SelectMany(s => all.Select(i => (Angle: grid[i], s.Eta, Ratio: Ratio(s, built, i)))).ToArray();
    var (low, cruise) = (points.MinBy(p => p.Ratio), points.Where(p => p.Angle is >= -1 and <= 5).MinBy(p => p.Ratio));
    Console.WriteLine($"| {wing.Key} | {low.Ratio:0.000} | {low.Angle} deg, span {low.Eta} | {cruise.Ratio:0.000} | {cruise.Angle} deg, span {cruise.Eta} | {points.Max(p => p.Ratio):0.000} |");
}

static class Wings
{
    /// <summary>The four wings of MinimumCpHoldsThePeak in tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs.</summary>
    internal static (string Name, byte[] Foil)[] All() =>
    [
        ("fixture", Make(-2.0, 20)), ("thick, low aspect", Make(-1.0, 10, 300, 1.7, 1.6)), ("thin, high aspect", Make(-1.5, 30, 650, 0.7, 0.7)),
        ("cambered", Make(-2.0, 20, upper: "(0, 0), (0, 0.030), (0.15, 0.085), (0.35, 0.105), (0.55, 0.085), (0.75, 0.050), (0.9, 0.020), (1, 0)",
            lower: "(0, 0), (0, -0.018), (0.15, -0.028), (0.35, -0.022), (0.55, -0.012), (0.75, -0.004), (0.9, -0.001), (1, 0)")),
    ];

    static byte[] Make(double twist, double sweep, double halfSpan = 460, double chordScale = 1, double thicknessScale = 1,
        string upper = "(0, 0), (0, 0.025), (0.15, 0.058), (0.35, 0.068), (0.55, 0.052), (0.75, 0.031), (0.9, 0.011), (1, 0)",
        string lower = "(0, 0), (0, -0.023), (0.15, -0.050), (0.35, -0.058), (0.55, -0.044), (0.75, -0.026), (0.9, -0.009), (1, 0)")
    {
        const string knots = "knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1]";
        double[] etas = [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1], chords = [120, 115, 105, 95, 85, 75, 70], thickness = [0.112, 0.112, 0.110, 0.106, 0.102, 0.098, 0.095];
        string Curve(string name, Func<int, double> value) =>
            $"{name} cv {{ degree 3 {knots} points [{string.Join(", ", etas.Select((e, i) => $"({e:0.######}, {value(i):0.######})"))}] }}\n";
        const string section = "cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [";
        return Encoding.UTF8.GetBytes($"foildsl \"4.3\"\nfoil \"Live GPU foil\" {{\n  units mm\n  half_span {halfSpan} mm\n  evaluator \"cfdw-cv\" \"2\"\n  symmetry mirror_y\n  planform {{\n    "
            + Curve("leading", i => etas[i] * etas[i] * sweep) + "    " + Curve("trailing", i => etas[i] * etas[i] * sweep + chords[i] * chordScale) + "  }\n  "
            + Curve("dihedral", _ => 0) + "  " + Curve("twist", i => etas[i] * twist) + "  " + Curve("thickness", i => thickness[i] * thicknessScale)
            + "  profiles {\n    profile \"section-gpu\" {\n      upper " + section + upper + "] }\n      lower " + section + lower + "] }\n    }\n  }\n"
            + "  sections { at root profile \"section-gpu\" at tip profile \"section-gpu\" }\n}\n");
    }
}
