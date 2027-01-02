using System.Diagnostics;
using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

// Steps 2 to 4 of ../plan.md: the surface, the wall layers and the volume of a wing with a closing tip. No solve.
// Usage: mesher <wing.foil> [--cell um] [--radius mm] [--stack mm] [--lean f] [--n cells] [--ease passes] [--face-end mm] [--tip-cell mm] [--hold cells] [--dense] [--pictures folder] [--plant quad|fold|node|layers]
//        [--volume] [--angle deg] [--bend share] [--growth g] [--volume-only] [--write case folder] [--su2 file]
//        [--stl file] [--compare svg file] [--today]
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string? Text(string name) { int k = Array.IndexOf(args, name); return k < 0 ? null : args[k + 1]; }
double Number(string name, double other) => Text(name) is { } v ? double.Parse(v, CultureInfo.InvariantCulture) : other;
double cell = Number("--cell", 1.40), radius = Number("--radius", 0.04), stack = Number("--stack", 3), lean = Number("--lean", 0.5), h1 = 2e-3 * cell;
int n = (int)Number("--n", 102), dense = args.Contains("--dense") ? 2 : 1;
string? plant = Text("--plant"), pictures = Text("--pictures");
var failed = new List<string>();
var clock = Stopwatch.StartNew();
void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}"); if (!ok) failed.Add(what); }
static string At(V p, double half) => $"x {p.X:0.00} z {p.Z:0.00}, {half - p.Y:0.000} mm inboard";

byte[] source = File.ReadAllBytes(args[0]);
if (args.Contains("--today"))
{
    // The present mesher on this wing, for a comparison: its distance from the drawing by this program's measure, and its polyMesh for checkmesh.sh.
    var its = StructuredWingMesh.Build(source, cell * 1e-6, new DomainExtents());
    var (points, faces, _) = Compare.Patch(its);
    double halfSpan = Placement.TipOf(source).HalfSpanMeters * 1e3;
    var drawing0 = Measure.Drawn(source, halfSpan, 1600, 300);
    var (largest, where) = Compare.Distance(points, faces, drawing0, new Nearest(drawing0.Points, drawing0.Triangles), -1);
    Console.WriteLine($"today's mesher, revision {StructuredWingMesh.Revision}: {its.Cells} cells, {largest:0.000} mm from the drawing at {At(where, halfSpan)}");
    if (Text("--write") is { } case0)
    {
        string poly0 = Path.Combine(case0, "constant", "polyMesh");
        Directory.CreateDirectory(poly0);
        StructuredWingMesh.Write(its, name => new StreamWriter(Path.Combine(poly0, name), false, new System.Text.UTF8Encoding(false), 1 << 20));
    }
    return 0;
}
var wing = new Wing(source, radius);
var s = Surface.Build(wing, h1, n, (int)Number("--ease", 32), Number("--hold", 14), Number("--face-end", 0.2), Number("--tip-cell", 0.3));
Console.WriteLine($"cell centre {cell} um, edges rounded by {radius} mm in the mesh (trailing edge and tip face); influence not measured; layers {stack} mm, lean {lean}, plant {plant ?? "none"}");
Console.WriteLine($"surface: {s.Quads.Length} quads, {s.P.Length} nodes, rim {s.I} (s {s.S}, c {s.C}), across the rim {s.N}");
Console.WriteLine($"line held on the lower edge of the tip face: moved by {s.Drift.Least:0.0} to {s.Drift.Most:0.0} cells");
Console.WriteLine($"core corners: rim ({s.LeCorner.Rim.X:0.0}, {wing.Half - s.LeCorner.Rim.Y:0.0} inboard) core ({s.LeCorner.Core.X:0.0}, {wing.Half - s.LeCorner.Core.Y:0.0}); rim ({s.TeCorner.Rim.X:0.0}, {wing.Half - s.TeCorner.Rim.Y:0.0}) core ({s.TeCorner.Core.X:0.0}, {wing.Half - s.TeCorner.Core.Y:0.0}); widest angle there {s.WorstSector:0} degrees; c {s.C}");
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
if (args.Contains("--radii")) for (int i = s.S; i <= s.S + s.C; i++) Console.WriteLine($"  cut {i} x {s.P[s.Band(i, n / 2)].X:0.00} {wing.Half - s.P[s.Band(i, n / 2)].Y:0.000} inboard: least radius {s.Radius[i]:0.0000}");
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
var (stepRatio, stepAt, stepWhich) = Measure.WallStep(s);
Console.WriteLine($"largest size step on the wall: {stepRatio:0.00} at {At(stepAt, wing.Half)}, {stepWhich}");
Console.WriteLine($"largest corner angle off 90 degrees: {corner:0.0} at {At(cornerAt, wing.Half)}");
bool quick = args.Contains("--volume-only");
if (!quick)
{
var drawn = Measure.Drawn(source, wing.Half, 1600 * dense, 300 * dense);
var (there, back, worst) = Measure.Distances(wing, s, drawn, new Nearest(drawn.Points, drawn.Triangles));
for (int r = 0; r < 4; r++) Console.WriteLine($"  {Measure.Regions[r],-22} mesh to drawn {there[r]:0.0000} mm, drawn to mesh {back[r]:0.0000} mm");
double flagged = 1e3 * (WingShapeRule.FlagMeters - WingShapeDeviation.SamplingMarginMeters);      // from here on the product says that a wing is off its drawing
Check(Math.Max(there.Max(), back.Max()) <= flagged, $"SURFACE-DISTANCE largest distance {Math.Max(there.Max(), back.Max()):0.0000} mm (limit {flagged:0.00}) at {At(worst, wing.Half)}");
}
Console.WriteLine($"[{clock.Elapsed.TotalSeconds:0} s]");

if (Text("--stl") is { } stlPath)
{
    // The product's own STL of the wing as drawn (flat tip, half wing, Print tolerance), as a case stages it, against this mesh and against the drawing.
    var stl = StlExport.Build(source, "wing", 0, StlScope.Half, StlExport.PrintMm);
    File.WriteAllBytes(stlPath, stl.Bytes);
    var corners = new V[stl.Triangles * 3];
    for (int k = 0; k < corners.Length; k++)
    {
        int at = 84 + 50 * (k / 3) + 12 + 12 * (k % 3);
        corners[k] = new(BitConverter.ToSingle(stl.Bytes, at), BitConverter.ToSingle(stl.Bytes, at + 4), BitConverter.ToSingle(stl.Bytes, at + 8));
    }
    // Without the lid on the symmetry plane: the mesh has none.
    var skin = Enumerable.Range(0, stl.Triangles).Where(k => Math.Abs(corners[3 * k].Y) + Math.Abs(corners[3 * k + 1].Y) + Math.Abs(corners[3 * k + 2].Y) > 1e-6).SelectMany(k => new[] { 3 * k, 3 * k + 1, 3 * k + 2 }).ToList();
    double Area(V[] q, List<int> of) => Enumerable.Range(0, of.Count / 3).Sum(k => 0.5 * (q[of[3 * k + 1]] - q[of[3 * k]]).Cross(q[of[3 * k + 2]] - q[of[3 * k]]).Length);
    var quads = s.Quads.SelectMany(q => new[] { q[0], q[1], q[2], q[0], q[2], q[3] }).ToList();
    var dense2 = Measure.Drawn(source, wing.Half, 1600, 300);
    var (toMesh, toStl, far) = Measure.Distances(wing, s, (corners, skin), new Nearest(corners, skin));
    Console.WriteLine($"stl: {stl.Triangles} triangles, rung {stl.Stations} x {stl.ChordPoints}, its own deviation {stl.DeviationMm:0.0000} mm (asked {stl.ToleranceMm}), size {stl.SizeXMm:0.000} x {stl.SizeYMm:0.000} x {stl.SizeZMm:0.000} mm, closed");
    for (int r = 0; r < 4; r++) Console.WriteLine($"  {Measure.Regions[r],-22} mesh to stl {toMesh[r]:0.0000} mm, stl to mesh {toStl[r]:0.0000} mm");
    Console.WriteLine($"  largest {Math.Max(toMesh.Max(), toStl.Max()):0.0000} mm at {At(far, wing.Half)}");
    var stlTree = new Nearest(corners, skin);
    var off = dense2.Points.AsParallel().Select(q => (P: q, D: stlTree.Distance(q))).MaxBy(q => q.D);
    Console.WriteLine($"  the stl against the drawing: {off.D:0.0000} mm at {At(off.P, wing.Half)}");
    double meshArea = Area(s.P, quads), stlArea = Area(corners, skin);
    V Low(IEnumerable<V> q) => new(q.Min(v => v.X), q.Min(v => v.Y), q.Min(v => v.Z)); V High(IEnumerable<V> q) => new(q.Max(v => v.X), q.Max(v => v.Y), q.Max(v => v.Z));
    V l = Low(s.P) - Low(corners), h = High(s.P) - High(corners);
    double box = new[] { l.X, l.Y, l.Z, h.X, h.Y, h.Z }.Max(Math.Abs);
    Check(Math.Abs(meshArea / stlArea - 1) <= MeshGateEvaluator.MaxWingAreaDeviationFraction, $"STL-AREA mesh {meshArea / 100:0.000} cm2, stl {stlArea / 100:0.000} cm2, off by {100 * (meshArea / stlArea - 1):0.000} % (gate limit 1)");
    Check(box <= 1e3 * MeshGateEvaluator.MaxWingBoxAxisDeviationMeters, $"STL-BOX largest side off by {box:0.0000} mm (gate limit 0.3)");
}
if (Text("--compare") is { } comparePath)
{
    var drawing = Measure.Drawn(source, wing.Half, 1600, 300);
    var tree = new Nearest(drawing.Points, drawing.Triangles);
    var today = Compare.Today(source, cell);
    double from = wing.Half - 40;
    var mine = Compare.Distance(s.P, s.Quads, drawing, tree, from); var its = Compare.Distance(today.Points, today.Faces, drawing, tree, from);
    Console.WriteLine($"outer 40 mm, largest distance to the drawing: this mesher {mine.Largest:0.000} mm at {At(mine.At, wing.Half)}; today's {its.Largest:0.000} mm at {At(its.At, wing.Half)} ({today.Cells} cells, {today.Faces.Length} wing faces)");
    Compare.Save(comparePath, bare, [("New mesher", $"follows the drawn tip: {mine.Largest:0.00} mm off at the most", s.P, s.Quads), ("Today's mesher", $"cuts the tip square: up to {its.Largest:0.0} mm off", today.Points, today.Faces)]);
}

if (!quick && plant is null or "layers")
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
    Console.WriteLine($"first cells leaning over 20 degrees: {100 * v.LeanOver20:0.00} % of the wall faces, over 30: {100 * v.LeanOver30:0.00} %; {v.LeanWhere}");
    Console.WriteLine($"fewest layers: {v.Few}");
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
        var plan = new Draw("Upper surface mesh, outer 14 mm of the wing seen from above: y against -x", wing.Half - 14, wing.Half + 0.3, -(wing.Te(wing.Half) + 7), -(wing.Le(wing.Half) - 14));
        for (int i = 0; i <= s.I; i++) plan.Line(Enumerable.Range(n / 2, n - n / 2 + 1).Select(k => s.P[s.Band(i, k)]).Select(p => (p.Y, -p.X)));
        for (int k = n / 2; k <= n; k++) plan.Line(Enumerable.Range(0, s.I + 1).Select(i => s.P[s.Band(i, k)]).Select(p => (p.Y, -p.X)), "#246", 0.4);
        for (int a = 0; a <= s.C; a++) plan.Line(Enumerable.Range(0, s.S + 1).Select(b => s.P[s.Core(true, a, b)]).Select(p => (p.Y, -p.X)), "#a50");
        for (int b = 0; b <= s.S; b++) plan.Line(Enumerable.Range(0, s.C + 1).Select(a => s.P[s.Core(true, a, b)]).Select(p => (p.Y, -p.X)), "#a50");
        plan.Save(Path.Combine(pictures, "surface-tip-plan.svg"));
        double faceA = wing.Le(wing.Half) - 3.7, faceB = wing.Te(wing.Half) + 4.3;
        var face = new Draw($"The tip seen from outboard: x against z, {faceB - faceA:0} mm wide", faceA, faceB, s.P[s.Band(s.S + s.C / 2, n / 2)].Z - 1.5, s.P[s.Band(s.S + s.C / 2, n / 2)].Z + 1.5);
        for (int i = s.S; i <= s.S + s.C; i++) face.Line(Enumerable.Range(0, n + 1).Select(k => s.P[s.Band(i, k)]).Select(p => (p.X, p.Z)));
        for (int k = 0; k <= n; k++) face.Line(Enumerable.Range(s.S, s.C + 1).Select(i => s.P[s.Band(i, k)]).Select(p => (p.X, p.Z)), "#246", 0.4);
        face.Save(Path.Combine(pictures, "surface-tip-face.svg"));
        double frontX = wing.Le(wing.Half), frontZ = s.P[s.Band(s.S + s.C / 2, n / 2)].Z;
        var end = new Draw("The front end of the tip face seen from outboard: x against z, 4 mm wide", frontX - 1, frontX + 3, frontZ - 1.2, frontZ + 1.2);
        for (int i = s.S; i <= s.S + s.C; i++) end.Line(Enumerable.Range(0, n + 1).Select(k => s.P[s.Band(i, k)]).Where(p => p.Y > wing.Half - 0.3).Select(p => (p.X, p.Z)));
        for (int k = 0; k <= n; k++) end.Line(Enumerable.Range(s.S, s.C + 1).Select(i => s.P[s.Band(i, k)]).Where(p => p.Y > wing.Half - 0.3).Select(p => (p.X, p.Z)), k == n / 2 - Surface.HalfRim || k == n / 2 + Surface.HalfRim ? "#c00" : "#246", k == n / 2 - Surface.HalfRim || k == n / 2 + Surface.HalfRim ? 1.2 : 0.4);
        end.Save(Path.Combine(pictures, "surface-tip-face-front.svg"));
    }
}
if (args.Contains("--volume"))
{
    var fronts = Layers.March(s, h1, 1.18, stack, lean);
    var o = new Volume.Settings();
    o = o with { Angle = Number("--angle", 0), Bend = Number("--bend", o.Bend), Growth = Number("--growth", o.Growth), WallTurnLength = Number("--wall-turn", o.WallTurnLength), TurnLength = Number("--turn", o.TurnLength),
        EaseHeading = (int)Number("--ease-heading", o.EaseHeading), EaseTurn = (int)Number("--ease-turn", o.EaseTurn) };
    var volume = Volume.Build(wing, s, fronts, o);
    var mesh = new Mesh(volume);
    Console.WriteLine($"volume: {mesh.Cells} cells, {volume.P.Length} nodes, J {volume.J}, K {volume.K}, wake angle {o.Angle} deg, slab {2 * Surface.HalfRim} cells [{clock.Elapsed.TotalSeconds:0} s]");
    Console.WriteLine($"  front's turn at the corner line, upper side: {volume.CornerTurn.Min():0} to {volume.CornerTurn.Max():0} degrees (root LE {volume.CornerTurn[0]:0}, tip {volume.CornerTurn[s.S + s.C / 2]:0}, root TE {volume.CornerTurn[^1]:0}); lower {volume.CornerTurnLow.Min():0} to {volume.CornerTurnLow.Max():0}");
    var (by, all, mean) = mesh.Measure();
    string Where(V p) => $"({p.X:0.0} {p.Y:0.0} {p.Z:0.0})";
    foreach (var (name, q) in by.OrderBy(b => b.Key.Length).ThenBy(b => b.Key, StringComparer.Ordinal))
        Console.WriteLine($"  {name,-4}{(q.Cells > 0 ? $"{q.Cells,8} cells" : $"{q.Faces,8} faces")} | angle {q.Angle:0.0} {Where(q.AngleAt)} over 65: {q.Over65} | size ratio {(1 - q.Weight) / q.Weight:0.0} {Where(q.WeightAt)} | skew {q.Skew:0.00} {Where(q.SkewAt)}"
            + (q.Cells > 0 ? $" | inverted {q.Inverted}, corner {q.Corner:0.00} {Where(q.CornerAt)} | aspect {q.Aspect:0} {Where(q.AspectAt)}" : ""));
    var (wakeRatio, wakeAt) = mesh.LargestStep(q => q.Y < wing.Half && q.X > wing.Te(Math.Max(0, q.Y)) && Math.Abs(q.Z - wing.At(wing.Te(Math.Max(0, q.Y)), Math.Max(0, q.Y)).Upper.Z - (q.X - wing.Te(Math.Max(0, q.Y))) * Math.Tan(o.Angle * Math.PI / 180)) < 8 + 0.02 * (q.X - wing.Te(Math.Max(0, q.Y))));
    Console.WriteLine($"  largest size ratio on the path of the wake (8 mm either side at the edge, 2 % wider with the way): {wakeRatio:0.00} {Where(wakeAt)}");
    Check(mesh.WrongPairs == 0, $"MESH-FACES inner faces without exactly one partner: {mesh.WrongPairs}");
    Check(all.Inverted == 0, $"MESH-INVERTED {all.Inverted} (least corner {all.Corner:0.000})");
    Check(all.BadTets == 0, $"MESH-TETS faces with a bad tetrahedral split: {all.BadTets}{(all.BadTets > 0 ? $", within {Where(all.BadLow)} to {Where(all.BadHigh)}, inboard {wing.Half - all.BadHigh.Y:0.000} to {wing.Half - all.BadLow.Y:0.000}" : "")}");
    Check(all.Angle <= 65, $"MESH-ANGLE {all.Angle:0.0} degrees (pass line 65), mean {mean:0.0}, over 65: {all.Over65}");
    Check(all.Weight >= 0.05, $"MESH-WEIGHT {all.Weight:0.000} (limit 0.05)");
    Check(all.Aspect <= 1000, $"MESH-ASPECT {all.Aspect:0} (limit 1000)");
    Check(all.Skew <= 4, $"MESH-SKEWNESS {all.Skew:0.00} (limit 4)");
    // The cell height that the wake meets when the flow is off the mesh's angle, at mid span.
    int cut = s.I - s.S / 2;
    double te0 = s.P[s.Band(cut, n / 2)].X, z0 = s.P[s.Band(cut, n / 2)].Z, root = wing.Te(0) - wing.Le(0);
    foreach (double behind in new[] { 0.5, 1, 3, 10 })
    {
        int r = Enumerable.Range(0, volume.K).MinBy(q => Math.Abs(volume.Along(cut, q) - te0 - behind * root));
        double[] z = volume.Column(cut, r);
        double run = volume.Along(cut, r) - te0;
        double Height(double off)
        {
            double at = z0 + run * Math.Tan((o.Angle + off) * Math.PI / 180);
            int k = Array.FindIndex(z, v => v > at);
            return z[k] - z[k - 1];
        }
        Console.WriteLine($"  wake {run / root:0.0} chords behind: cell height {Height(0):0.00} mm on the mesh's angle, " + string.Join(", ", new[] { 1.0, 2, 3, 5 }.Select(v => $"{Math.Max(Height(v), Height(-v)):0.0} at {v:0} deg off")));
    }
    if (Text("--section") is { } sections)
    {
        var near = new Draw($"The volume cut at mid span, 60 mm wide: x against z, wake at {o.Angle} degrees", te0 - 20, te0 + 40, z0 - 15, z0 + 20);
        var wide = new Draw($"The volume cut at mid span, 1000 mm wide: x against z, wake at {o.Angle} degrees", te0 - 300, te0 + 700, z0 - 250, z0 + 300);
        foreach (var picture in new[] { near, wide })
        {
            foreach (int i in new[] { cut })
                for (int r = 0; r <= volume.K; r++) picture.Line(volume.Column(i, r).Select(q => (volume.Along(i, r), q)), "#246", 0.4);
            int columns = volume.Column(cut, 0).Length;
            for (int k = 0; k < columns; k++) picture.Line(Enumerable.Range(0, volume.K + 1).Select(r => (volume.Along(cut, r), volume.Column(cut, r)[k])), k >= volume.J && k < columns - volume.J ? "#a50" : "#246", 0.4);
        }
        near.Save(Path.Combine(sections, "volume-wake-near.svg")); wide.Save(Path.Combine(sections, "volume-wake.svg"));
    }
    if (args.Contains("--list-tets"))
        foreach (var (c, e, why) in mesh.BadTetFaces().Take(40))
            if (c < volume.WallQuads * (fronts.Length - 1) && c % volume.WallQuads < s.I * s.N)
                Console.WriteLine($"  tet: level {c / volume.WallQuads} cut {c % volume.WallQuads / s.N} line {c % volume.WallQuads % s.N} side {e}: {why}");
            else Console.WriteLine($"  tet: cell {c} side {e}: {why}");
    if (Text("--plans") is { } plans)
        foreach (var (level, name) in new[] { (12, "low"), (20, "mid"), (volume.J, "top") })
        {
            V[] at = [.. Enumerable.Range(0, s.P.Length).Select(k => { try { return volume.P[volume.Top(true, k, level)]; } catch (IndexOutOfRangeException) { return new V(1e9, 0, 0); } })];
            int kB = n / 2 + Surface.HalfRim;
            V tip = at[s.Band(s.S + s.C / 2, kB)], core = at[s.Core(true, s.C / 2, s.S)];
            double size = 1.3 * Math.Abs(tip.Y - core.Y) + 3;
            var plan = new Draw($"T from above at level {level}, z {tip.Z:0}: x against y", core.X - size, core.X + size, tip.Y - 1.8 * size, tip.Y + 0.1 * size);
            for (int i = 0; i <= s.I; i++) plan.Line(Enumerable.Range(kB, n - kB + 1).Select(k => at[s.Band(i, k)]).Select(q => (q.X, q.Y)));
            for (int k = kB; k <= n; k++) plan.Line(Enumerable.Range(0, s.I + 1).Select(i => at[s.Band(i, k)]).Select(q => (q.X, q.Y)));
            for (int a = 0; a <= s.C; a++) plan.Line(Enumerable.Range(0, s.S + 1).Select(b => at[s.Core(true, a, b)]).Select(q => (q.X, q.Y)), "#a50");
            for (int b = 0; b <= s.S; b++) plan.Line(Enumerable.Range(0, s.C + 1).Select(a => at[s.Core(true, a, b)]).Select(q => (q.X, q.Y)), "#a50");
            plan.Save(Path.Combine(plans, $"T-{name}.svg"));
        }
    if (Text("--write") is { } folder)
    {
        string poly = Path.Combine(folder, "constant", "polyMesh");
        Directory.CreateDirectory(poly);
        StructuredWingMesh.Write(mesh.Product(s, wing.Te(wing.Half) - wing.Le(wing.Half)), name => new StreamWriter(Path.Combine(poly, name), false, new System.Text.UTF8Encoding(false), 1 << 20));
        Console.WriteLine($"polyMesh written [{clock.Elapsed.TotalSeconds:0} s]");
    }
    if (Text("--su2") is { } su2) { mesh.WriteSu2(su2); Console.WriteLine($"su2 written [{clock.Elapsed.TotalSeconds:0} s]"); }
}
Console.WriteLine($"{(failed.Count == 0 ? "GREEN" : "RED " + string.Join("; ", failed.Select(f => f.Split(' ')[0])))} [{clock.Elapsed.TotalSeconds:0} s]");
return failed.Count == 0 ? 0 : 1;
