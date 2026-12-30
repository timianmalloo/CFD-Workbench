#:project ../../../src/CfdWorkbench.Core/CfdWorkbench.Core.csproj
#:property PublishAot=false
// Stage 2 of README.md: three shapes made from formulas, fitted with FoilDSL, evaluated by the product (Placement), measured
// in both directions. The fitter reads points, never a formula; for the outline case it is also told the angle of the ellipse
// that spaces the points of the edges. Every case runs the control first and stops when it fails. Millimetres throughout.
// dotnet run -c Release docs/proof/foildsl-expressiveness/fixtures.cs -- control | loft <points a side> <sections ...> |
// loft-shifted <points a side> <sections ...> | outline | arch | twist | both
using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var clock = Stopwatch.StartNew();
Action? work = args.FirstOrDefault() switch
{
    "control" => () => { },
    "loft" or "loft-shifted" when args.Length > 2 => () => Run.Loft(int.Parse(args[1]), args.Skip(2).Select(int.Parse).ToArray(), args[0] == "loft-shifted"),
    "outline" => () => { Run.Outline(0.02); Run.Outline(0); },
    "arch" => () => Run.Arch("arch, no twist", true, 0),
    "twist" => () => Run.Arch("twist, no arch", false, -4),
    "both" => () => Run.Arch("arch and twist", true, -4),
    _ => null,
};
if (work is null) { Console.Error.WriteLine("control | loft <points a side> <sections ...> | loft-shifted <points a side> <sections ...> | outline | arch | twist | both"); return 2; }
int exit = Run.Control();
Console.WriteLine();
if (exit == 0) work();
Console.WriteLine($"\nRun time {clock.Elapsed.TotalSeconds:0} s.");
return exit;

static class Run
{
    static readonly double[] Two = [0, 1];
    static double[] Even(int stations) => Enumerable.Range(0, stations).Select(i => i / (stations - 1.0)).ToArray();

    // The control: a FoilDSL foil, exported as points and fitted again. The exit code is 0 only when every fit passes,
    // the shifted copy fails, and the two tests of the distance function hold.
    internal static int Control()
    {
        Surface Plate(double z, double pit) => new(400, (etas, xs) => Points.Of(etas, xs, (eta, x, side) =>
            (150 * x, 400 * eta, z + pit * Math.Exp(-Math.Pow((400 * eta - 200.5) / 0.2, 2)))), Two, false);
        var plates = Distance.Between(Plate(0, 0), Plate(0.300, 0), 401);
        var pitted = Distance.Between(Plate(0, 0), Plate(0, -0.2), 4097, sourceRows: 401);
        Console.WriteLine($"plates 0.300 mm apart: file to foil {plates.ToFoil:0.000000}, foil to file {plates.ToFile:0.000000}");
        Console.WriteLine($"a pit of 0.200 mm between the rows of the file: file to foil {pitted.ToFoil:0.000000}, foil to file {pitted.ToFile:0.000000}");
        bool ok = Math.Abs(plates.Worst - 0.3) < 1e-9 && pitted.ToFile > 0.18 && pitted.ToFoil < 0.001;

        double[] stations = Even(5);
        var foil = Fit.Foil(Shapes.Arch(true, -4), stations, 10, 10).Source;
        var export = Shapes.Placed(foil, 400, stations, false);
        Console.WriteLine("\n| control | channel points | side points | copy residual (mm) | d (mm) | at or under 0.010 |\n|---|---|---|---|---|---|");
        foreach (var (name, channel, side, shift, pass) in new[] { ("same sizes", 10, 10, 0.0, true), ("at the caps", 16, 32, 0.0, true), ("station 3 shifted by 0.05 mm", 10, 10, 0.05, false) })
        {
            var again = Fit.Foil(export, stations, channel, side, shiftStation: 2, shift: shift);
            var d = Distance.Between(export, Shapes.Placed(again.Source, 400, stations, false), 129);
            Console.WriteLine($"| {name} | {channel} | {side} | {Copy(again.Source)} | {Text(d)} | {(d.Worst <= 0.010 ? "pass" : "FAIL")} |");
            ok &= d.Worst <= 0.010 == pass;
        }
        Console.WriteLine(ok ? "\nCONTROL PASSED: both fits pass and the shifted copy fails" : "\nCONTROL FAILED: no row may be written");
        return ok ? 0 : 1;
    }

    // Fixture 1. The five channels are inside the language, and so is every single section: only the blend can cause a distance.
    internal static void Loft(int side, int[] counts, bool shifted)
    {
        const int Channel = 8;
        Console.WriteLine("| sections | copy residual (mm) | d (mm) | tangent jump (deg) | at the mirror plane (deg) | certificate | bound, all | bound, two | assess (ms) | proof work | one query (ms) | 129 sections (ms) |\n|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (int count in counts)
        {
            double[] stations = Even(count);
            var fit = Fit.Foil(Shapes.Loft(), stations, Channel, side, shifted: shifted);
            var foil = Shapes.Placed(fit.Source, 400, stations, false);
            var d = Distance.Between(Shapes.Loft(), foil, 129);
            var parsed = FoilSource.Parse(fit.Source);
            var assessment = Geometry.Assess(parsed);
            double assess = Median(9, () => Geometry.Assess(parsed));
            string bound = Bound(count, side, Channel).ToString();
            if (assessment.Certificate is { } certificate) bound += certificate.QueryFeasibility.RationalOperationsUpper == Bound(count, side, Channel) ? " (= product)" : " (NOT the product's number)";
            double query = Median(51, () => Placement.PlacedSections(fit.Source, [0.37], [0, 0.3, 1]));
            double surface = Median(3, () => Placement.Surface(fit.Source, "proof", 0, default, 129, 101));
            Console.WriteLine($"| {count} | {Copy(fit.Source)} | {Text(d)} | {d.Jump:0.0000} | {d.Mirror:0.0000} | {assessment.Status} {assessment.Code} | {bound} | {Bound(Math.Min(count, 2), side, Channel)} | {assess:0.0} | {assessment.ProofWork} | {query:0.00} | {surface:0} |");
        }
    }

    // Fixture 3. One section, so only the outline and the tip can cause a distance.
    internal static void Outline(double camber)
    {
        const double Floor = 5; // max(5 mm, 2 % of 150 mm), TipChord.cs
        var ellipse = Shapes.Ellipse(camber);
        var probe = Fit.Foil(ellipse, Two, 16, 10, 90).Source;
        var parsed = FoilSource.Parse(probe);
        var assessed = Geometry.Assess(parsed);
        var tip = Placement.PlacedSections(probe, [1 - 1e-9, 1], [0, 0.3, 1]);
        Console.WriteLine($"camber {camber}\n\ntip point with vertical edges: parsed {parsed.IsParsed}; Placement evaluates it, chord at eta = 1: {Placement.Frame(probe, 1).ChordMeters * 1000:R} mm, all finite: {tip.All(s => s.Upper.Concat(s.Lower).All(p => double.IsFinite(p.X + p.Y + p.Z)))}; assessment: {assessed.Status} ({assessed.Reason})\n");
        Console.WriteLine("| tip | channel points | half span (mm) | cap ratio | copy residual (mm) | d (mm) | largest distance inboard of 390 mm |\n|---|---|---|---|---|---|---|");
        double end = 400 * Math.Sqrt(1 - Math.Pow(Floor / 150, 2)), angle = double.RadiansToDegrees(Math.Asin(end / 400));
        foreach (int channel in new[] { 8, 12, 16 })
        {
            Row("point", channel, 400, Fit.Foil(ellipse, Two, channel, 10, 90).Source, null);
            var open = Fit.Foil(ellipse, Two, channel, 10, angle, halfSpan: end);
            Row("minimum chord, open", channel, end, open.Source, 0);
            // The ratio is the one free number of the rounded tip: a scan of the tip region over its whole range, then a finer one.
            double Tip(double ratio) => Distance.Between(ellipse, Shapes.Placed(open.With("rounded", ratio), end, Two, true, ratio), 1025, from: 397).Worst;
            double best = Enumerable.Range(0, 36).Select(i => 0.25 + 0.05 * i).MinBy(Tip);
            best = Enumerable.Range(-5, 11).Select(i => Math.Clamp(best + 0.01 * i, TipCapMath.MinCapRatio, TipCapMath.MaxCapRatio)).MinBy(Tip);
            Row("minimum chord, rounded", channel, end, open.With("rounded", best), best);
        }
        Console.WriteLine();
        void Row(string name, int channel, double half, byte[] source, double? ratio)
        {
            var foil = Shapes.Placed(source, half, Two, true, ratio);
            var d = Distance.Between(ellipse, foil, 1025);
            var inner = Distance.Between(ellipse, foil, 1025, to: 390);
            Console.WriteLine($"| {name} | {channel} | {half:0.0000} | {(ratio is > 0 ? $"{ratio:0.00}" : "none")} | {Copy(source)} | {Text(d)} | {inner.Largest:0.000000} |");
        }
    }

    // Fixture 2. Sections square to a circular arch, turned about the quarter chord, cut again by planes of constant y.
    internal static void Arch(string name, bool arched, double twist)
    {
        Console.WriteLine($"{name}\n\n| sections | channel points | side points | copy residual (mm) | d (mm) | tangent jump (deg) | at the mirror plane (deg) | certificate |\n|---|---|---|---|---|---|---|---|");
        var source = Shapes.Arch(arched, twist);
        foreach (var (count, channel, side) in new[] { (2, 16, 16), (3, 16, 16), (4, 16, 16), (5, 16, 16), (6, 16, 16), (12, 16, 16), (6, 8, 16), (6, 12, 16), (12, 8, 16), (12, 12, 16), (6, 16, 32) })
        {
            var fit = Fit.Foil(source, Even(count), channel, side);
            var d = Distance.Between(source, Shapes.Placed(fit.Source, 400, Even(count), false), 129);
            var assessment = Geometry.Assess(FoilSource.Parse(fit.Source));
            Console.WriteLine($"| {count} | {channel} | {side} | {Copy(fit.Source)} | {Text(d)} | {d.Jump:0.0000} | {d.Mirror:0.0000} | {assessment.Status} {assessment.Code} {assessment.Certificate?.QueryFeasibility.RationalOperationsUpper} |");
        }
    }

    static string Text(Distance d) => $"{d.Worst:0.000000} (distance: to the foil {d.ToFoil:0.000000}, to the file {d.ToFile:0.000000}, at y {d.Y:0.00} x/c {d.X:0.000}; thickness {d.Thickness:0.000000}; trailing edge {d.Trailing:0.000000}; unmatched {d.Unmatched})";
    static string Copy(byte[] source)
    {
        var matches = Compatible.Matches(source);
        return $"{matches.Max(m => m.SurfaceDeviationMeters) * 1000:0.000000} ({string.Join(", ", matches.Select(m => m.Kind).Distinct())})";
    }

    static double Median(int turns, Action work)
    {
        work();
        var times = new double[turns];
        for (int i = 0; i < turns; i++) { var watch = Stopwatch.StartNew(); work(); times[i] = watch.Elapsed.TotalMilliseconds; }
        return times.Order().ElementAt(turns / 2);
    }

    // Recomputed from Geometry.cs:719-785; the loft table compares it with the product wherever the product certifies.
    static long Bound(int profiles, int side, int channel)
    {
        static long Curve(long spans, long p) => 8 * spans + 128 * (8 * p * (p + 1) + 32 * (p + 1) + 64);
        long s = side - 5, nodes = Math.Max(256, 48 * s), height = (long)Math.Floor(Math.Log2(s + nodes));
        long blend = profiles < 2 ? 0 : 64 * nodes + 2 * (2 * s + s * (5 + height) + nodes * (10 + 4 * height + 3) + 2);
        return 10000 + 5 * Curve(channel - 3, 3) + 2 * profiles * Curve(s, 5) + blend;
    }
}

/// <summary>A half wing that can be asked for points at (eta, x) on each side. <c>Breaks</c>: where its spanwise tangent may jump.
/// <c>Cap</c>: null, or the ratio of the product's half-elliptic cap; 0 is the flat end face.</summary>
sealed record Surface(double HalfSpan, Func<double[], double[], Points> Sample, double[] Breaks, bool RoundTip, double? Cap = null);

/// <summary>Points of the upper [0] and the lower [1] side, x y z, row by row: one row for each eta.</summary>
sealed record Points(double[][] P)
{
    internal static Points Of(double[] etas, double[] xs, Func<double, double, int, (double X, double Y, double Z)> at)
    {
        double[][] p = [new double[3 * etas.Length * xs.Length], new double[3 * etas.Length * xs.Length]];
        Parallel.For(0, etas.Length, Distance.Four, i =>
        {
            for (int side = 0; side < 2; side++)
                for (int j = 0; j < xs.Length; j++)
                {
                    int k = 3 * (i * xs.Length + j);
                    (p[side][k], p[side][k + 1], p[side][k + 2]) = at(etas[i], xs[j], side);
                }
        });
        return new(p);
    }
}

static class Shapes
{
    // Thickness t(1-t^2)(1+bt^2) over its maximum, and parabolic camber, with t = sqrt(x): of degree 5 in t, so a section side holds it.
    static double Section(double x, int side, double ratio, double camber, double b)
    {
        static double T(double s, double b) => Math.Sqrt(s) * (1 - s) * (1 + b * s);
        double peak = 2 / (3 * (1 - b) + Math.Sqrt(9 * (1 - b) * (1 - b) + 20 * b));
        return 4 * camber * x * (1 - x) + (side == 0 ? 0.5 : -0.5) * ratio * T(x, b) / T(peak, b);
    }

    static (double X, double Z) Place(double x, double z, double chord, double degrees)
    {
        var (sin, cos) = Math.SinCos(double.DegreesToRadians(degrees));
        return (chord * (x * cos + z * sin), chord * (z * cos - x * sin));
    }

    internal static Surface Loft() => new(400, (etas, xs) => Points.Of(etas, xs, (e, x, side) =>
    {
        double ease = e * e * (3 - 2 * e);
        var (px, pz) = Place(x, Section(x, side, 0.12 - 0.03 * ease, 0.010 + 0.015 * Math.Cos(Math.PI * e / 2), 0.2 - 0.6 * e * e), 150 - 80 * e * e, -2 * ease);
        return (30 * e * e + px, 400 * e, -20 * e * e + pz);
    }), [0, 1], false);

    internal static Surface Ellipse(double camber) => new(400, (etas, xs) => Points.Of(etas, xs, (e, x, side) =>
    {
        double root = Math.Sqrt((1 - e) * (1 + e));
        return (37.5 * (1 - root) + 150 * root * x, 400 * e, 150 * root * Section(x, side, 0.12, camber, 0));
    }), [0, 1], true);

    internal static Surface Arch(bool arched, double twist) => new(400, (etas, xs) => Points.Of(etas, xs, (e, x, side) =>
    {
        const double Radius = 1000; // bank at the tip: asin(0.4) = 23.6 degrees
        double y = 400 * e, z = Section(x, side, 0.12, 0.02, 0), tip = Math.Asin(400 / Radius);
        (double X, double N) At(double s)
        {
            var (px, pn) = Place(x - 0.25, z, 150 * (0.4 + 0.6 * Math.Cos(Math.PI * s / 2)), twist * (1 - Math.Cos(Math.PI * s / 2)));
            return (37.5 + px, pn);
        }
        if (!arched) { var (fx, fn) = At(e); return (fx, y, fn); }
        double theta = Math.Asin(y / Radius);
        for (double last = -1; Math.Abs(theta - last) > 1e-15;) (last, theta) = (theta, Math.Asin(y / (Radius + At(theta / tip).N)));
        var (ax, an) = At(theta / tip);
        return (ax, y, (Radius + an) * Math.Cos(theta) - Radius);
    }), [0, 1], false);

    internal static Surface Placed(byte[] source, double halfSpan, double[] stations, bool roundTip, double? cap = null) => new(halfSpan, (etas, xs) =>
    {
        var sections = Placement.PlacedSections(source, etas, xs);
        return new([Flat(s => s.Upper), Flat(s => s.Lower)]);
        double[] Flat(Func<PlacedSection, IReadOnlyList<Point3>> side) => sections.SelectMany(s => side(s)).SelectMany(p => new[] { 1000 * p.X, 1000 * p.Y, 1000 * p.Z }).ToArray();
    }, stations, roundTip, cap);
}

/// <summary>The fitted foil as FoilDSL text.</summary>
sealed record Fit(string Text)
{
    const int Samples = 400;
    internal byte[] Source => With("open", 0);
    internal byte[] With(string tip, double ratio) => Encoding.UTF8.GetBytes(Text.Replace("TIP", Text.Contains("vertical") ? "point" : tip == "rounded" ? $"rounded {ratio:R}" : "open"));

    /// <param name="shifted">Moves each section by a sixteenth of its second difference along the span, so that the blend errs to
    /// both sides instead of one.</param>
    /// <param name="tipAngle">0 for a plain outline; else the angle of the ellipse that the edges reach, and 90 closes the tip to a point.</param>
    internal static Fit Foil(Surface from, double[] stations, int channel, int side, double tipAngle = 0, double? halfSpan = null, int shiftStation = 0, double shift = 0, bool shifted = false)
    {
        double half = halfSpan ?? from.HalfSpan;
        double[] t = Enumerable.Range(0, Samples + 1).Select(i => i / (double)Samples).ToArray();
        double[] knots = Spline.Knots(3, channel), plain = Spline.Greville(3, channel), edge = plain;
        if (tipAngle > 0)
        {
            double angle = double.DegreesToRadians(tipAngle);
            edge = Spline.Solve(3, knots, t, t.Select(v => Math.Sin(angle * v) / Math.Sin(angle)).ToArray(), tipAngle == 90 ? new() { [0] = 0, [channel - 2] = 1, [channel - 1] = 1 } : new() { [0] = 0, [channel - 1] = 1 });
        }
        double[] Etas(double[] abscissae) => t.Select(v => Math.Clamp(Spline.Value(3, knots, abscissae, v), 0, 1)).ToArray();
        double Scale(double eta) => eta * half / from.HalfSpan;
        var frames = Read(from, Etas(plain).Select(e => Math.Min(Scale(e), 1 - 1e-6 * (tipAngle == 90 ? 1 : 0))).ToArray(), t);
        var edges = tipAngle > 0 ? Read(from, Etas(edge).Select(Scale).ToArray(), t) : frames;
        string Channel(string name, double[] abscissae, IEnumerable<double> values)
        {
            double[] data = values.ToArray();
            double[] y = Spline.Solve(3, knots, t, data, new() { [0] = data[0], [1] = data[0], [channel - 1] = data[^1] });
            string tangent = abscissae[^2] == 1 ? $" tangents {{ \"c{channel - 1}\" vertical }}" : "";
            return $"{name} {Curve(3, knots, abscissae, y, tangent)}\n";
        }
        var text = new StringBuilder("foildsl \"4.2\"\nfoil \"fixture\" {\nunits mm\nhalf_span ").Append(half.ToString("R")).Append(" mm\nevaluator \"cfdw-cv\" \"2\"\nsymmetry mirror_y\nplanform {\n");
        text.Append(Channel("leading", edge, edges.Select(f => f.X))).Append(Channel("trailing", edge, edges.Select(f => f.X + f.Chord))).Append("}\n");
        text.Append(Channel("dihedral", plain, frames.Select(f => f.Z))).Append(Channel("twist", plain, frames.Select(f => f.Twist))).Append(Channel("thickness", plain, frames.Select(f => f.Ratio)));

        double[] sideKnots = Spline.Knots(5, side), abscissa = Spline.Square(sideKnots, side);
        var sections = Read(from, stations.Select(e => Math.Min(Scale(e), 1 - 1e-6 * (tipAngle == 90 ? 1 : 0))).ToArray(), t);
        if (shifted) sections = Balance(sections);
        text.Append("profiles {\n");
        int used = tipAngle > 0 ? 1 : sections.Length; // the outline fixture has one section
        for (int k = 0; k < used; k++)
        {
            double lift = k == shiftStation ? shift / sections[k].Chord : 0;
            string Side(double[] z)
            {
                double[] y = Spline.Solve(5, sideKnots, t, z, new() { [0] = 0, [side - 1] = 0 });
                for (int i = 1; i < side - 1; i++) y[i] += lift;
                return Curve(5, sideKnots, abscissa, y, "");
            }
            text.Append($"profile \"s{k}\" {{\nupper {Side(sections[k].Upper)}\nlower {Side(sections[k].Lower)}\nclosure closed\n}}\n");
        }
        text.Append("}\nsections {\n");
        for (int k = 0; k < stations.Length; k++)
            text.Append(k == 0 ? "at root" : k == stations.Length - 1 ? "at tip" : $"at {(half * stations[k]).ToString("R")} mm").Append($" profile \"s{Math.Min(k, used - 1)}\"\n");
        return new(text.Append("}\ntip TIP\n}\n").ToString());
    }

    static string Curve(int degree, double[] knots, double[] x, double[] y, string tail) =>
        $"cv {{ degree {degree} knots [{string.Join(", ", knots.Select(v => v.ToString("R")))}] points [{string.Join(", ", x.Zip(y, (a, b) => $"({a:R}, {b:R})"))}] ids [{string.Join(", ", x.Select((_, i) => $"\"c{i}\""))}]{tail} }}";

    sealed record Frame(double X, double Z, double Chord, double Twist, double Ratio, double[] Upper, double[] Lower);

    // Camber and unit thickness, the two shapes that the blend carries, less a sixteenth of their second difference. The root takes
    // the mirrored neighbour, the tip the second difference of the station before it.
    static Frame[] Balance(Frame[] at)
    {
        int n = at[0].Upper.Length, last = at.Length - 1;
        double Camber(int k, int j) => (at[k].Upper[j] + at[k].Lower[j]) / 2;
        double Unit(int k, int j) => (at[k].Upper[j] - at[k].Lower[j]) / at[k].Ratio;
        double Moved(Func<int, int, double> f, int k, int j)
        {
            int i = last > 1 ? Math.Min(k, last - 1) : 0;
            return f(k, j) - (f(Math.Abs(i - 1), j) - 2 * f(i, j) + f(i + 1, j)) / 16;
        }
        return at.Select((frame, k) => frame with
        {
            Upper = Enumerable.Range(0, n).Select(j => Moved(Camber, k, j) + frame.Ratio * Moved(Unit, k, j) / 2).ToArray(),
            Lower = Enumerable.Range(0, n).Select(j => Moved(Camber, k, j) - frame.Ratio * Moved(Unit, k, j) / 2).ToArray(),
        }).ToArray();
    }

    // Reads each slice from its points: nose, chord line, and the height of both sides at x = t^2 in the frame of the chord.
    static Frame[] Read(Surface from, double[] etas, double[] t)
    {
        double[] want = t.Select(v => v * v).ToArray();
        int n = want.Length;
        var all = from.Sample(etas, want);
        return etas.Select((eta, row) =>
        {
            var z = new double[2][];
            double nx = all.P[0][3 * row * n], nz = all.P[0][3 * row * n + 2];
            int last = 3 * (row * n + n - 1);
            double ex = (all.P[0][last] + all.P[1][last]) / 2 - nx, ez = (all.P[0][last + 2] + all.P[1][last + 2]) / 2 - nz;
            double chord = Math.Sqrt(ex * ex + ez * ez);
            if (chord < 1e-9) return new Frame(nx, nz, 0, 0, 0, [], []);
            double cos = ex / chord, sin = -ez / chord;
            for (int side = 0; side < 2; side++)
            {
                double[] ask = (double[])t.Clone(), points = all.P[side][(3 * row * n)..(3 * (row + 1) * n)];
                double[] low = new double[n], high = Enumerable.Repeat(1.0, n).ToArray(), before = Enumerable.Repeat(double.MaxValue, n).ToArray();
                z[side] = new double[n];
                // The slice may be sheared against the section it came from, so its x is not the x that was asked for:
                // a bracketed search in sqrt(x), by Newton's step for x = t^2 and by halving where that does not converge.
                for (int turn = 0; ; turn++)
                {
                    double worst = 0;
                    for (int j = 0; j < n; j++)
                    {
                        double dx = points[3 * j] - nx, dz = points[3 * j + 2] - nz, miss = want[j] - (dx * cos - dz * sin) / chord;
                        z[side][j] = (dx * sin + dz * cos) / chord;
                        if (j == 0 || j == n - 1) continue;
                        worst = Math.Max(worst, Math.Abs(miss));
                        if (Math.Abs(miss) < 1e-13) continue;
                        if (miss > 0) low[j] = ask[j]; else high[j] = ask[j];
                        double next = ask[j] + miss / (2 * ask[j]);
                        ask[j] = next > low[j] && next < high[j] && Math.Abs(miss) < before[j] / 2 ? next : (low[j] + high[j]) / 2;
                        before[j] = Math.Abs(miss);
                    }
                    if (worst < 1e-12) break;
                    if (turn == 100) throw new InvalidOperationException($"slice at eta {eta}: x not reached, {worst:E2} left");
                    points = from.Sample([eta], ask.Select(v => v * v).ToArray()).P[side];
                }
            }
            double[] thick = z[0].Zip(z[1], (u, l) => u - l).ToArray();
            int peak = Math.Clamp(Array.IndexOf(thick, thick.Max()), 1, n - 2);
            double a = thick[peak - 1], b = thick[peak], c = thick[peak + 1], bend = 2 * b - a - c;
            return new Frame(nx, nz, chord, double.RadiansToDegrees(Math.Atan2(sin, cos)), bend > 0 ? b + (a - c) * (a - c) / (8 * bend) : b, z[0], z[1]);
        }).ToArray();
    }

    internal static (double Thickness, double Trailing)[] Gauges(Surface of, double[] etas)
    {
        double[] t = Enumerable.Range(0, Samples + 1).Select(i => i / (double)Samples).ToArray();
        return Read(of, etas, t).Select(f => f.Chord == 0 ? (0, 0) : (f.Ratio * f.Chord, (f.Upper[^1] - f.Lower[^1]) * f.Chord)).ToArray();
    }
}

static class Spline
{
    internal static double[] Knots(int p, int n) => [.. Enumerable.Repeat(0.0, p + 1), .. Enumerable.Range(1, n - p - 1).Select(i => i / (double)(n - p)), .. Enumerable.Repeat(1.0, p + 1)];
    internal static double[] Greville(int p, int n) { var k = Knots(p, n); return Enumerable.Range(0, n).Select(i => k[(i + 1)..(i + p + 1)].Sum() / p).ToArray(); }

    // Control abscissae that make x(t) = t^2 exactly: the mean product of two knots of each window (the blossom of t^2).
    internal static double[] Square(double[] k, int n) => Enumerable.Range(0, n).Select(i =>
    {
        double sum = 0;
        for (int a = 1; a <= 5; a++) for (int b = a + 1; b <= 5; b++) sum += k[i + a] * k[i + b];
        return sum / 10;
    }).ToArray();

    static double[] Basis(int p, double[] k, int n, double t)
    {
        var all = new double[n];
        int span = n - 1;
        while (span > p && t < k[span]) span--;
        double[] b = new double[p + 1];
        b[0] = 1;
        for (int d = 1; d <= p; d++)
        {
            double saved = 0;
            for (int r = 0; r < d; r++)
            {
                double right = k[span + r + 1], left = k[span + 1 - d + r], part = b[r] / (right - left);
                b[r] = saved + (right - t) * part;
                saved = (t - left) * part;
            }
            b[d] = saved;
        }
        for (int r = 0; r <= p; r++) all[span - p + r] = b[r];
        return all;
    }

    internal static double Value(int p, double[] k, double[] c, double t) => Basis(p, k, c.Length, t).Zip(c, (a, b) => a * b).Sum();

    // Least squares with fixed control values, by the normal equations and Cholesky.
    internal static double[] Solve(int p, double[] k, double[] t, double[] data, Dictionary<int, double> set)
    {
        int n = k.Length - p - 1;
        int[] free = Enumerable.Range(0, n).Where(i => !set.ContainsKey(i)).ToArray();
        int m = free.Length;
        var a = new double[m, m];
        var y = new double[m];
        for (int s = 0; s < t.Length; s++)
        {
            double[] b = Basis(p, k, n, t[s]);
            double rest = data[s] - set.Sum(pair => b[pair.Key] * pair.Value);
            for (int i = 0; i < m; i++) { y[i] += b[free[i]] * rest; for (int j = 0; j <= i; j++) a[i, j] += b[free[i]] * b[free[j]]; }
        }
        for (int i = 0; i < m; i++)
        {
            for (int j = 0; j <= i; j++)
            {
                double sum = a[i, j];
                for (int q = 0; q < j; q++) sum -= a[i, q] * a[j, q];
                a[i, j] = i == j ? Math.Sqrt(sum) : sum / a[j, j];
            }
            for (int q = 0; q < i; q++) y[i] -= a[i, q] * y[q];
            y[i] /= a[i, i];
        }
        for (int i = m - 1; i >= 0; i--) { for (int q = i + 1; q < m; q++) y[i] -= a[q, i] * y[q]; y[i] /= a[i, i]; }
        var c = new double[n];
        foreach (var (index, value) in set) c[index] = value;
        for (int i = 0; i < m; i++) c[free[i]] = y[i];
        return c;
    }
}

/// <summary>The distance of FI A1 between a file (a formula or an export) and a foil: both directions, upper to upper and lower to
/// lower, with no match whose normals point more than 90 degrees apart. Sampled, not a bound.</summary>
sealed class Distance
{
    internal static readonly ParallelOptions Four = new() { MaxDegreeOfParallelism = 4 };
    const int Columns = 2001;
    static readonly double[] Chord = [.. Placement.ChordGrid(Columns)];

    internal double ToFoil, ToFile, X, Y, Thickness, Trailing, Jump, Mirror;
    internal long Unmatched;
    internal double Largest => Math.Max(ToFoil, ToFile);
    internal double Worst => Math.Max(Largest, Math.Max(Thickness, Trailing));

    /// <param name="rows">Rows of the foil for each interval between two stations.</param>
    /// <param name="sourceRows">Rows of the file for each interval between two of its breaks; at most 1 mm apart when not given.</param>
    internal static Distance Between(Surface file, Surface foil, int rows, int? sourceRows = null, double from = 0, double to = double.MaxValue)
    {
        var result = new Distance();
        Mesh[][] a = Meshes(file, sourceRows ?? 0), b = Meshes(foil, rows);
        for (int side = 0; side < 2; side++)
        {
            result.ToFoil = Math.Max(result.ToFoil, result.OneWay(a[side], b[side], 5, from, to));
            result.ToFile = Math.Max(result.ToFile, result.OneWay(b[side], a[side], 1, from, to));
            for (int k = 0; k + 1 < foil.Breaks.Length - 1; k++) result.Jump = Math.Max(result.Jump, Crease(j => b[side][k].Normal(b[side][k].Rows - 1, j), j => b[side][k + 1].Normal(0, j)));
            // The port half is the mirror image, so its normal at the root has the opposite y.
            var root = b[side][0];
            Point3 Port(Point3 normal) => normal with { Y = -normal.Y };
            result.Mirror = Math.Max(result.Mirror, Crease(j => Port(root.Normal(0, j)), j => root.Normal(0, j)));
        }
        double[] etas = foil.Breaks.Where(e => e < 1 || foil.Cap is not null || !foil.RoundTip).ToArray();
        foreach (var (one, two) in Fit.Gauges(file, etas.Select(e => e * foil.HalfSpan / file.HalfSpan).ToArray()).Zip(Fit.Gauges(foil, etas)))
        {
            result.Thickness = Math.Max(result.Thickness, Math.Abs(one.Thickness - two.Thickness));
            result.Trailing = Math.Max(result.Trailing, Math.Abs(one.Trailing - two.Trailing));
        }
        return result;
    }

    // One mesh for each interval, so no patch crosses a break; then the cap or the end face.
    static Mesh[][] Meshes(Surface s, int rows)
    {
        List<Mesh>[] sides = [[], []];
        for (int k = 0; k + 1 < s.Breaks.Length; k++)
        {
            double start = s.Breaks[k], length = s.Breaks[k + 1] - start;
            bool round = s.RoundTip && k + 2 == s.Breaks.Length;
            int count = rows > 0 ? rows : Math.Max(129, (int)Math.Ceiling(s.HalfSpan * length * (round ? 2 : 1)) + 1);
            var etas = Enumerable.Range(0, count).Select(i => i / (count - 1.0)).Select(v => v == 1 ? s.Breaks[k + 1] : start + length * (round ? v * (2 - v) : v)).ToArray();
            var points = s.Sample(etas, Chord);
            for (int side = 0; side < 2; side++) sides[side].Add(new(count, points.P[side]));
        }
        if (s.Cap is { } ratio)
        {
            var tip = s.Sample([1], Chord);
            Point3 At(int side, int j) => new(tip.P[side][3 * j], tip.P[side][3 * j + 1], tip.P[side][3 * j + 2]);
            for (int side = 0; side < 2; side++)
            {
                const int Turn = 65;
                var p = new double[3 * Turn * Columns];
                for (int i = 0; i < Turn; i++)
                    for (int j = 0; j < Columns; j++)
                    {
                        var q = TipCapMath.EvaluateCapPoint(At(0, j), At(1, j), side == 0 ? 0.5 * i / (Turn - 1) : 1 - 0.5 * i / (Turn - 1), ratio);
                        int k = 3 * (i * Columns + j);
                        (p[k], p[k + 1], p[k + 2]) = (q.X, q.Y, q.Z);
                    }
                sides[side].Add(new(Turn, p));
            }
        }
        return [.. sides.Select(list => list.ToArray())];
    }

    double OneWay(Mesh[] query, Mesh[] target, int stride, double from, double to)
    {
        double worst = 0;
        foreach (var mesh in query)
            Parallel.For(0, mesh.Rows, Four, i =>
            {
                double most = 0, atX = 0, atY = 0;
                long lost = 0;
                for (int j = 0; j < Columns; j += stride)
                {
                    var p = mesh.At(i, j);
                    if (p.Y < from || p.Y > to) continue;
                    double d = Nearest(target, p, mesh.Normal(i, j));
                    if (double.IsPositiveInfinity(d)) lost++;
                    else if (d > most) (most, atX, atY) = (d, Chord[j], p.Y);
                }
                lock (this)
                {
                    Unmatched += lost;
                    if (most > Math.Max(worst, Largest)) (X, Y) = (atX, atY);
                    worst = Math.Max(worst, most);
                }
            });
        return worst;
    }

    static double Nearest(Mesh[] target, Point3 p, Point3 normal)
    {
        int k = 0;
        while (k + 1 < target.Length && target[k].End < p.Y) k++;
        double best = target[k].Descend(p, target[k].RowAt(p.Y), normal, out int edge);
        // A foot on the border of one mesh may lie in the next one.
        for (int next = k + edge; edge != 0 && next >= 0 && next < target.Length; next += edge)
        {
            best = Math.Min(best, target[next].Descend(p, edge > 0 ? 0 : target[next].Rows - 1, normal, out int again));
            if (again != edge) break;
        }
        return best;
    }

    // The angle between the normals on the two sides of a station.
    static double Crease(Func<int, Point3> left, Func<int, Point3> right)
    {
        double worst = 0;
        for (int j = 0; j < Columns - 1; j++)
        {
            Point3 a = left(j), b = right(j);
            var c = Mesh.Cross(a, b);
            worst = Math.Max(worst, Math.Atan2(Math.Sqrt(Mesh.Dot(c, c)), Mesh.Dot(a, b)));
        }
        return double.RadiansToDegrees(worst);
    }

    /// <summary>A grid of surface points, read between its nodes as the biquadratic through the nearest nine.</summary>
    sealed record Mesh(int Rows, double[] P)
    {
        internal double End => P[^2];
        internal Point3 At(int i, int j) { int k = 3 * (i * Columns + j); return new(P[k], P[k + 1], P[k + 2]); }
        internal static double Dot(Point3 a, Point3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        internal static Point3 Cross(Point3 a, Point3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        internal Point3 Normal(int i, int j) { Read(i, j, out _, out var u, out var v); return Cross(u, v); }

        internal double RowAt(double y)
        {
            int low = 0, high = Rows - 1;
            while (high - low > 1) { int mid = (low + high) / 2; if (P[3 * mid * Columns + 1] <= y) low = mid; else high = mid; }
            double a = P[3 * low * Columns + 1], b = P[3 * high * Columns + 1];
            return b > a ? low + Math.Clamp((y - a) / (b - a), 0, 1) : low;
        }

        // The column of a row whose x is nearest from below; never the last one, where the spacing of the chord grid vanishes.
        int ColumnAt(int row, double x)
        {
            int low = 1, high = Columns - 2;
            while (high - low > 1) { int mid = (low + high) / 2; if (P[3 * (row * Columns + mid)] <= x) low = mid; else high = mid; }
            return low;
        }

        void Read(double u, double v, out Point3 s, out Point3 du, out Point3 dv)
        {
            int i = Math.Clamp((int)Math.Round(u), 1, Rows - 2), j = Math.Clamp((int)Math.Round(v), 1, Columns - 2);
            double a = u - i, b = v - j;
            Span<double> la = [a * (a - 1) / 2, 1 - a * a, a * (a + 1) / 2], lb = [b * (b - 1) / 2, 1 - b * b, b * (b + 1) / 2], da = [a - 0.5, -2 * a, a + 0.5], db = [b - 0.5, -2 * b, b + 0.5];
            double x = 0, y = 0, z = 0, xu = 0, yu = 0, zu = 0, xv = 0, yv = 0, zv = 0;
            for (int m = 0; m < 3; m++)
                for (int n = 0; n < 3; n++)
                {
                    int k = 3 * ((i - 1 + m) * Columns + j - 1 + n);
                    double w = la[m] * lb[n], wu = da[m] * lb[n], wv = la[m] * db[n];
                    x += w * P[k]; y += w * P[k + 1]; z += w * P[k + 2];
                    xu += wu * P[k]; yu += wu * P[k + 1]; zu += wu * P[k + 2];
                    xv += wv * P[k]; yv += wv * P[k + 1]; zv += wv * P[k + 2];
                }
            (s, du, dv) = (new(x, y, z), new(xu, yu, zu), new(xv, yv, zv));
        }

        // Damped Gauss-Newton from the place with the same y and x on the other surface. Any point it stops at is on the surface, so the
        // answer is never too small. edge: +1 or -1 when the foot is on the outer or the inner border row.
        internal double Descend(Point3 p, double u, Point3 normal, out int edge)
        {
            double v = ColumnAt((int)u, p.X);
            Read(u, v, out var s, out var su, out var sv);
            var r = new Point3(s.X - p.X, s.Y - p.Y, s.Z - p.Z);
            double best = Dot(r, r), damping = 0;
            for (int turn = 0; turn < 60; turn++)
            {
                double gu = Dot(r, su), gv = Dot(r, sv), uu = Dot(su, su) * (1 + damping), vv = Dot(sv, sv) * (1 + damping), uv = Dot(su, sv);
                bool holdU = u == 0 && gu >= 0 || u == Rows - 1 && gu <= 0 || uu < 1e-24, holdV = v == 0 && gv >= 0 || v == Columns - 1 && gv <= 0 || vv < 1e-24;
                double det = uu * vv - uv * uv, stepU, stepV;
                if (holdU && holdV) break;
                if (holdU) (stepU, stepV) = (0, -gv / vv);
                else if (holdV) (stepU, stepV) = (-gu / uu, 0);
                else (stepU, stepV) = det > 1e-12 * uu * vv ? ((uv * gv - vv * gu) / det, (uv * gu - uu * gv) / det) : (-gu / uu, 0);
                double nu = Math.Clamp(u + stepU, 0, Rows - 1), nv = Math.Clamp(v + stepV, 0, Columns - 1);
                if (Math.Abs(nu - u) + Math.Abs(nv - v) < 1e-7) break;
                Read(nu, nv, out var t, out var tu, out var tv);
                var q = new Point3(t.X - p.X, t.Y - p.Y, t.Z - p.Z);
                double next = Dot(q, q);
                if (next < best) { (u, v, su, sv, r, best) = (nu, nv, tu, tv, q, next); damping = damping < 1e-3 ? 0 : damping / 10; }
                else if (best < 1e-24 || damping > 1e6) break;
                else damping = Math.Max(1e-3, damping * 10);
            }
            edge = u == Rows - 1 ? 1 : u == 0 ? -1 : 0;
            return Dot(Cross(su, sv), normal) < 0 ? double.PositiveInfinity : Math.Sqrt(best);
        }
    }
}
