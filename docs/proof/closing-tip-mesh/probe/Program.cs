using System.Globalization;
using CfdWorkbench.Core;

// Measures the drawn wing for the block plan (../plan.md). It builds no mesh. Usage: probe <wing.foil>
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
byte[] source = File.ReadAllBytes(args[0]);
var (tipMode, half) = Placement.TipOf(source);
Console.WriteLine($"tip {tipMode}, half span {half * 1e3:0.000} mm");

// Chord fractions, dense at both ends: 0, 1e-6 .. 1.
double[] xs = [0, .. Enumerable.Range(0, 200).Select(i => Math.Pow(10, -6 + 5 * i / 200.0)), .. Enumerable.Range(0, 401).Select(i => 0.1 + 0.9 * i / 400.0)];
xs = [.. xs.Select(v => Math.Min(1, v)).Distinct()];

PlacedSection[] At(params double[] etas) => [.. Placement.PlacedSections(source, etas, xs)];
static double Deg(double rad) => rad * 180 / Math.PI;

Console.WriteLine("inboard_mm  chord  LE_x  TE_x  thick_max  sweepLE_deg  sweepTE_deg  nose_R_mm  nose_R_normal_mm  TE_angle_deg");
foreach (double d in new[] { 441.7, 220, 88, 44, 30, 20, 15, 10, 7, 5, 4, 3, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01, 0.001, 0 })
{
    double eta = Math.Clamp(1 - d * 1e-3 / half, 0, 1), step = Math.Max(1e-9, Math.Min(1e-5, 1e-3 * d * 1e-3 / half));
    double lo = Math.Max(0, eta - step), hi = Math.Min(1, eta + step);
    var s = At(eta, lo, hi);
    double sweepLe = Deg(Math.Atan((s[2].Upper[0].X - s[1].Upper[0].X) / ((hi - lo) * half)));
    double sweepTe = Deg(Math.Atan((s[2].Upper[^1].X - s[1].Upper[^1].X) / ((hi - lo) * half)));
    var m = s[0];
    double chord = m.Upper[^1].X - m.Upper[0].X;
    double thick = Enumerable.Range(0, xs.Length).Max(i => m.Upper[i].Z - m.Lower[i].Z);
    int k = Array.FindIndex(xs, v => v >= 1e-4);
    double hz = 0.5 * (m.Upper[k].Z - m.Lower[k].Z), r = hz * hz / (2 * xs[k] * chord);
    int t = Array.FindIndex(xs, v => v >= 0.98);
    double te = Deg(Math.Atan((m.Upper[t].Z - m.Lower[t].Z) / ((1 - xs[t]) * chord)));
    Console.WriteLine($"{d,8:0.###} {chord * 1e3,8:0.000} {m.Upper[0].X * 1e3,8:0.000} {m.Upper[^1].X * 1e3,8:0.000} {thick * 1e3,7:0.000} {sweepLe,7:0.0} {sweepTe,7:0.0} {r * 1e3,8:0.0000} {r * 1e3 / Math.Cos(sweepLe * Math.PI / 180),8:0.0000} {te,6:0.0}");
}

// The rail round the tip: length and turn, outboard of the 45 degree point of each rail.
double[] fine = [.. Enumerable.Range(0, 20001).Select(i => { double v = 1 - i / 20000.0; return 1 - 0.1 * v * v; })];
var rail = Placement.PlacedSections(source, fine, [0.0, 1.0]);
foreach (bool leading in new[] { true, false })
{
    double Px(int i) => (leading ? rail[i].Upper[0] : rail[i].Upper[1]).X;
    double Pz(int i) => (leading ? rail[i].Upper[0] : rail[i].Upper[1]).Z;
    double length = 0, after45 = 0, total = 0;
    int at45 = -1;
    for (int i = 1; i < fine.Length; i++)
    {
        double dx = Px(i) - Px(i - 1), dy = (fine[i] - fine[i - 1]) * half, dz = Pz(i) - Pz(i - 1);
        length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        total += length;
        if (at45 < 0 && Math.Abs(dx) > dy) at45 = i;
        if (at45 >= 0) after45 += length;
    }
    Console.WriteLine($"{(leading ? "LE" : "TE")} rail: outer 10 % is {total * 1e3:0.00} mm long; it passes 45 degrees {(1 - fine[at45]) * half * 1e3:0.000} mm inboard, {after45 * 1e3:0.00} mm of rail from the tip end");
}

// Where the wing surface meets the cap: the surface at fixed X falls toward the tip plane, the cap leaves it outward (+Y).
var tip = At(1.0)[0];
double tipLe = tip.Upper[0].X, tipTe = tip.Upper[^1].X;
Console.WriteLine($"tip face: X {tipLe * 1e3:0.000} to {tipTe * 1e3:0.000} mm; cap protrusion {TipCapMath.MaxHalfThicknessMeters(tip) * TipCapMath.DefaultCapRatio * 1e3:0.000} mm at ratio 1");
(double Upper, double Lower) ZAt(double eta, double x)
{
    var s = At(eta)[0];
    double Read(IReadOnlyList<Point3> p)
    {
        for (int i = 1; i < p.Count; i++)
            if (p[i].X >= x) return p[i - 1].Z + (x - p[i - 1].X) / (p[i].X - p[i - 1].X) * (p[i].Z - p[i - 1].Z);
        return p[^1].Z;
    }
    return (Read(s.Upper), Read(s.Lower));
}
foreach (double f in new[] { 0.1, 0.3, 0.5, 0.9 })
{
    double x = tipLe + f * (tipTe - tipLe);
    var end = ZAt(1, x);
    Console.WriteLine($"at {f:0.0} of the tip face (half thickness {(end.Upper - end.Lower) * 500:0.0000} mm): inboard_mm, rise of the upper / lower surface over the face edge (mm), fall angle of the upper surface (deg)");
    foreach (double d in new[] { 0.001, 0.005, 0.02, 0.05, 0.1, 0.2, 0.5, 1 })
    {
        var a = ZAt(1 - d * 1e-3 / half, x);
        var b = ZAt(1 - 0.98 * d * 1e-3 / half, x);
        Console.WriteLine($"  {d,6:0.000} {(a.Upper - end.Upper) * 1e3,8:0.0000} {(end.Lower - a.Lower) * 1e3,8:0.0000} {Deg(Math.Atan((a.Upper - b.Upper) / (0.02 * d * 1e-3))),6:0.0}");
    }
}
