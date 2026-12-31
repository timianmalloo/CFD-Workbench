using System.Diagnostics;
using System.Globalization;

// Steps 2 and 3 of ../plan.md: the surface and the wall layers of a wing with a closing tip. No volume, no solve.
// Usage: mesher <wing.foil> [--cell um] [--radius mm] [--stack mm] [--lean f] [--n cells] [--c cells] [--ease passes] [--hold cells] [--dense] [--pictures folder] [--plant quad|fold|node|layers]
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string? Text(string name) { int k = Array.IndexOf(args, name); return k < 0 ? null : args[k + 1]; }
double Number(string name, double other) => Text(name) is { } v ? double.Parse(v, CultureInfo.InvariantCulture) : other;
double cell = Number("--cell", 1.40), radius = Number("--radius", 0.03), stack = Number("--stack", 3), lean = Number("--lean", 0.5), h1 = 2e-3 * cell;
int n = (int)Number("--n", 98), dense = args.Contains("--dense") ? 2 : 1;
string? plant = Text("--plant"), pictures = Text("--pictures");
var failed = new List<string>();
var clock = Stopwatch.StartNew();
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}"); if (!ok) failed.Add(what); }
static string At(V p, double half) => $"x {p.X:0.00} z {p.Z:0.00}, {half - p.Y:0.000} mm inboard";

byte[] source = File.ReadAllBytes(args[0]);
var wing = new Wing(source, radius);
var s = Surface.Build(wing, h1, (int)Number("--c", 50), n, (int)Number("--ease", 24), Number("--hold", 14));
Console.WriteLine($"cell centre {cell} um, trailing edge radius {radius} mm in the mesh, layers {stack} mm, lean {lean}, plant {plant ?? "none"}");
Console.WriteLine($"surface: {s.Quads.Length} quads, {s.P.Length} nodes, rim {s.I} (s {s.S}, c {s.C}), across the rim {s.N}");
Console.WriteLine($"line held on the lower edge of the tip face: moved by {s.Drift.Least:0.0} to {s.Drift.Most:0.0} cells");
int coarse = Array.IndexOf(s.Scale, s.Scale.Max());
Console.WriteLine($"cells asked over given across the rim: worst {s.Scale[coarse]:0.00} at cut {coarse}, {At(s.P[s.Band(coarse, n / 2)], wing.Half)}");
foreach (var (name, from, to) in new[] { ("leading edge", 0, s.S), ("round the tip", s.S, s.S + s.C), ("trailing edge", s.S + s.C, s.I) })
{
    double least = s.Radius[from..(to + 1)].Min();
    int i = Array.IndexOf(s.Radius, least, from);
    Console.WriteLine($"  least radius over a turn of 7.5 degrees, {name}: {least:0.0000} mm at cut {i}, {At(s.P[s.Band(i, n / 2)], wing.Half)}");
}
// The edges of the drawn tip face: beside the face the surface rises as b sqrt(d), a parabola of radius b^2 / 2 at the edge.
var bare = new Wing(source, 0);
foreach (bool upper in new[] { true, false })
{
    double least = 1e9, where = 0;
    double a = wing.Le(wing.Half), b = wing.Te(wing.Half);
    for (int k = 1; k < 100; k++)
    {
        double x = a + k / 100.0 * (b - a), d = 1e-5;
        var (u0, l0) = bare.At(x, wing.Half); var (u1, l1) = bare.At(x, wing.Half - d);
        double rise = upper ? u1.Z - u0.Z : l0.Z - l1.Z, r = rise * rise / (2 * d);
        if (r < least) (least, where) = (r, x);
    }
    Console.WriteLine($"  drawn tip face, {(upper ? "upper" : "lower")} edge: least radius {least:0.0000} mm at x {where:0.00} (face x {a:0.00} to {b:0.00})");
}

if (plant == "quad") Array.Reverse(s.Quads[s.Quads.Length / 2]);
if (plant == "fold") { int k = s.Core(true, s.C / 2, s.S / 2); s.P[k] = s.P[k] + 2 * (s.P[s.Core(true, s.C / 2 + 1, s.S / 2)] - s.P[k]); }
if (plant == "node") { int k = s.Core(true, s.C / 2, s.S / 2); s.P[k] += new V(0, 0, 0.4); }

var (edges, folded, inward, corner, cornerAt) = Measure.Quads(wing, s);
Check(edges == 0, $"SURFACE-EDGES each edge shared once each way: {edges} faults");
Check(folded == 0, $"SURFACE-FOLDED folded quads: {folded}");
Check(inward == 0, $"SURFACE-INWARD quads that face into the wing: {inward}");
Console.WriteLine($"largest corner angle off 90 degrees: {corner:0.0} at {At(cornerAt, wing.Half)}");
var drawn = Measure.Drawn(source, wing.Half, 1600 * dense, 300 * dense);
var (there, back, worst) = Measure.Distances(wing, s, drawn, new Nearest(drawn.Points, drawn.Triangles));
for (int r = 0; r < 4; r++) Console.WriteLine($"  {Measure.Regions[r],-22} mesh to drawn {there[r]:0.0000} mm, drawn to mesh {back[r]:0.0000} mm");
Check(Math.Max(there.Max(), back.Max()) <= 0.3, $"SURFACE-DISTANCE largest distance {Math.Max(there.Max(), back.Max()):0.0000} mm (limit 0.3) at {At(worst, wing.Half)}");
Console.WriteLine($"[{clock.Elapsed.TotalSeconds:0} s]");

if (plant is null or "layers")
{
    var fronts = Layers.March(s, h1, 1.18, stack, lean);
    if (plant == "layers") { int k = s.Core(true, s.C / 2, s.S / 2); (fronts[5][k], fronts[6][k]) = (fronts[6][k], fronts[5][k]); }
    var v = Measure.Volume(s, fronts);
    Console.WriteLine($"layers: {fronts.Length - 1} levels, {v.Cells} cells, last cell {(fronts[^1][s.Core(true, 9, 9)] - fronts[^2][s.Core(true, 9, 9)]).Length:0.000} mm");
    Check(v.Inverted == 0, $"LAYER-INVERTED cells with a corner or a volume not positive: {v.Inverted} (least corner {v.LeastJacobian:0.000})");
    Check(v.Reach > 0.8, $"LAYER-CROSSING least distance of the last front to the wall, over the stack: {v.Reach:0.000} (limit 0.8) at {At(v.ReachAt, wing.Half)}");
    Check(v.NonOrthogonality <= 65, $"LAYER-ANGLE non-orthogonality {v.NonOrthogonality:0.0} degrees (pass line 65) at {At(v.NonOrthogonalityAt, wing.Half)}");
    Console.WriteLine($"  faces over 65 degrees: {v.Over}");
    Check(v.Weight >= 0.05, $"LAYER-WEIGHT least face weight {v.Weight:0.000} (limit 0.05) at {At(v.WeightAt, wing.Half)}");
    Check(v.Aspect <= 1000, $"LAYER-ASPECT {v.Aspect:0} (limit 1000) at {At(v.AspectAt, wing.Half)}");
    Check(v.Skewness <= 4, $"LAYER-SKEWNESS {v.Skewness:0.00} (limit 4)");
    if (v.Gate is { } g)
    {
        Check(g.AtLeast10Fraction >= 1, $"LAYER-COUNT-10 faces with 10 layers {g.AtLeast10Fraction:0.00000} (limit 1, least {g.MinLayers})");
        Check(g.AtLeast20Fraction >= 0.95, $"LAYER-COUNT-20 faces with 20 layers {g.AtLeast20Fraction:0.0000} (limit 0.95)");
        Check(g.ExpansionRatioP95 <= 1.2, $"LAYER-GROWTH p95 {g.ExpansionRatioP95:0.000} (limit 1.2), largest {g.ExpansionRatioMax:0.00}");
        foreach (var region in g.Regions) Console.WriteLine($"  {region.Region}: {region.Faces} faces, least layers {region.MinLayers}");
    }
    Console.WriteLine($"first cell centre against the wall normal: at most {v.WallAngle:0.0} degrees at {At(v.WallAngleAt, wing.Half)}");
    Console.WriteLine($"whole line against the wall normal: at most {v.Lean:0.0} degrees at {At(v.LeanAt, wing.Half)}");
    int mid = s.I - s.S / 2;
    foreach (int w in new[] { 0, 10, 15, 18, 20, 22, 26, 30, fronts.Length - 1 }.Where(k => k < fronts.Length).Distinct())
    {
        double height = (fronts[w][s.Core(true, 9, 9)] - fronts[0][s.Core(true, 9, 9)]).Length;
        var te = Measure.AcrossRim(s, fronts[w], s.S + s.C, s.I); var tip = Measure.AcrossRim(s, fronts[w], s.S, s.S + s.C); var le = Measure.AcrossRim(s, fronts[w], 0, s.S);
        Console.WriteLine($"  front {w,2} at {height:0.000} mm: neighbour ratio across the rim, trailing edge {te.Ratio:0.00} (mid span {Measure.AcrossRim(s, fronts[w], mid, mid).Ratio:0.00}), tip {tip.Ratio:0.00}, leading edge {le.Ratio:0.00}");
    }
    if (pictures is not null)
    {
        void CutPicture(string name, string title, int i, double size, Func<V, (double, double)> view)
        {
            V o = s.P[s.Band(i, n / 2)]; var (cx, cy) = view(o);
            var d = new Draw(title, cx - size, cx + size, cy - 0.6 * size, cy + 0.6 * size);
            for (int k = 0; k <= n; k++) d.Line(fronts.Select(f => view(f[s.Band(i, k)])));
            foreach (var f in fronts) d.Line(Enumerable.Range(0, n + 1).Select(k => view(f[s.Band(i, k)])), ReferenceEquals(f, fronts[0]) ? "#c00" : "#246", ReferenceEquals(f, fronts[0]) ? 1.5 : 0.5);
            d.Save(Path.Combine(pictures, name));
        }
        CutPicture("layers-te-midspan.svg", "Layers at the trailing edge, mid span: x against z, 8 mm wide", mid, 4, p => (p.X, p.Z));
        CutPicture("layers-te-midspan-near.svg", "Layers at the trailing edge, mid span: x against z, 0.6 mm wide", mid, 0.3, p => (p.X, p.Z));
        CutPicture("layers-tip-face.svg", "Layers at the middle of the tip face: y against z, 2.4 mm wide", s.S + s.C / 2, 1.2, p => (p.Y, p.Z));
        var plan = new Draw("Upper surface mesh, outer 14 mm of the wing seen from above: y against -x", wing.Half - 14, wing.Half + 0.3, -114, -88);
        for (int i = 0; i <= s.I; i++) plan.Line(Enumerable.Range(n / 2, n - n / 2 + 1).Select(k => s.P[s.Band(i, k)]).Select(p => (p.Y, -p.X)));
        for (int k = n / 2; k <= n; k++) plan.Line(Enumerable.Range(0, s.I + 1).Select(i => s.P[s.Band(i, k)]).Select(p => (p.Y, -p.X)), "#246", 0.4);
        for (int a = 0; a <= s.C; a++) plan.Line(Enumerable.Range(0, s.S + 1).Select(b => s.P[s.Core(true, a, b)]).Select(p => (p.Y, -p.X)), "#a50");
        for (int b = 0; b <= s.S; b++) plan.Line(Enumerable.Range(0, s.C + 1).Select(a => s.P[s.Core(true, a, b)]).Select(p => (p.Y, -p.X)), "#a50");
        plan.Save(Path.Combine(pictures, "surface-tip-plan.svg"));
        var face = new Draw("The tip seen from outboard: x against z, 13 mm wide", 98.2, 111.2, s.P[s.Band(s.S + s.C / 2, n / 2)].Z - 1.5, s.P[s.Band(s.S + s.C / 2, n / 2)].Z + 1.5);
        for (int i = s.S; i <= s.S + s.C; i++) face.Line(Enumerable.Range(0, n + 1).Select(k => s.P[s.Band(i, k)]).Select(p => (p.X, p.Z)));
        for (int k = 0; k <= n; k++) face.Line(Enumerable.Range(s.S, s.C + 1).Select(i => s.P[s.Band(i, k)]).Select(p => (p.X, p.Z)), "#246", 0.4);
        face.Save(Path.Combine(pictures, "surface-tip-face.svg"));
    }
}
Console.WriteLine($"{(failed.Count == 0 ? "GREEN" : "RED " + string.Join("; ", failed.Select(f => f.Split(' ')[0])))} [{clock.Elapsed.TotalSeconds:0} s]");
return failed.Count == 0 ? 0 : 1;
