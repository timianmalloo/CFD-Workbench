using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using SectionPoint = CfdWorkbench.Core.Studio.SectionPoint;
using CfdWorkbench.Core.WingDesign;

// FS r1b. JSON lines on stdin/stdout. Same trim and mirror convention as XS r11.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
void Write(object row) => Console.WriteLine(JsonSerializer.Serialize(row, JsonSerializerOptions.Web));

if (args[0] is "wing" or "plan")
{
    byte[] foil = args.Length > 1 ? File.ReadAllBytes(args[1]) :
        MultiSectionRecipeSeeder.EmitFoilDsl(new MultiSectionWingSpec("FS", .900, .115, .020,
            PlanformOutline.SweptInflectedSurf, ArchFamily.Gull, -4.6, 4.8, -.60,
            [new("root", 0, "cfdw-surf-118", .118), new("55%", .55, "cfdw-surf-105", .102),
             new("tip", 1, "cfdw-tip-ramp-084", .084)])).FoilDslBytes;
    var water = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
    var grid = Settings.WithStations(Settings.Default with { NSpanPerHalf = 64, SectionEtas = [], SectionXs = [] });
    var side = Placement.Sections(foil, grid.SectionEtas!, grid.SectionXs!, CancellationToken.None);
    SectionSample[] wing = [.. side.Where(s => Math.Abs(s.PlacedCamber[0].Y) > 1e-9)
        .Select(s => s with { Frame = s.Frame with { Eta = -s.Frame.Eta, SpanMeters = -s.Frame.SpanMeters },
            PlacedCamber = [.. s.PlacedCamber.Select(p => new Point3(p.X, -p.Y, p.Z))] }), .. side];
    double[] eta = [.. Enumerable.Range(0, 41).Select(i => i <= 20 ? .55*i/20 : .55 + .45*(i-20)/20)];
    var stations = Placement.Sections(foil, eta, [0, 1], CancellationToken.None);
    Write(new { hash = Identity.Blake3(foil), water.Nu, water.Rho,
        chords = stations.Select(s => 1000 * s.Frame.ChordMeters) });
    if (args[0] == "plan") return;
    foreach (int kn in new[] { 10, 15, 20 })
    foreach (int bank in new[] { 0, 30 })
    {
        double speed = kn * 1852.0 / 3600, target = 98 * 9.80665 / Math.Cos(bank * Math.PI / 180);
        LatticeSolution At(double a) => VortexLattice.Solve(wing, grid, OperatingPoints.Custom(speed, a, .5),
            water.Rho, CancellationToken.None);
        double last = 1, alpha = 5, error = Trefftz.WindAxes(At(last).Forces, last).Lift - target;
        for (int i = 0; ; i++)
        {
            if (i == 12 || !double.IsFinite(alpha)) throw new InvalidOperationException("No trim");
            var solved = At(alpha);
            double lift = Trefftz.WindAxes(solved.Forces, alpha).Lift, next = lift - target;
            if (Math.Abs(next) < 1e-8 * target)
            {
                Write(new { kn, bank, alpha, lift, strips = solved.Strips.Where(s => s.Eta > 0).Select(s =>
                    new { s.Eta, s.Chord, s.TwistDeg, s.ClLocal, effective = alpha + s.TwistDeg - s.InducedAngleDeg,
                        area = s.Chord * s.Dy, re = speed * s.Chord / water.Nu,
                        force = Trefftz.WindAxes([solved.Forces.Single(f => f.J == s.J)], alpha).Lift }) });
                break;
            }
            (last, alpha, error) = (alpha, alpha - next * (alpha - last) / (next - error), next);
        }
    }
    return;
}

var source = new NeuralFoilPolarSource(_ => null);
while (Console.ReadLine() is string line)
{
    var job = JsonSerializer.Deserialize<Job>(line)!;
    var s = new NeuralFoilSection(job.Hash, job.Name, job.X, job.U, job.L);
    var fit = CstFit.Fit(s);
    var polygon = job.X.Select((x,i) => new SectionPoint(x, job.U[i])).Reverse()
        .Concat(job.X.Skip(1).Select((x,i) => new SectionPoint(x, job.L[i+1])))
        .Select(p => new SectionPoint(p.X * job.Chord / 1000, p.Z * job.Chord / 1000)).ToArray();
    var inertia = StiffnessSizingEngine.ComputeSectionInertia(polygon, StiffnessConstructions.MonolithicSpar, 0);
    Write(new { job.Name, fit.MaxResidual, areaMm2 = inertia.EnclosedArea * 1e6, ixxMm4 = inertia.Ixx * 1e12,
        upper = job.X.Select(x => CstFit.Ordinate(fit.Parameters, x, true)),
        lower = job.X.Select(x => CstFit.Ordinate(fit.Parameters, x, false)) });
    foreach (var point in job.Points)
    {
        NeuralFoilEvaluation At(double a) => source.Evaluate(s, a, point.Re, point.N, CancellationToken.None);
        double alpha = point.Angle ?? 0;
        var result = At(alpha);
        if (point.Target is double target)
        {
            // Seek the rising branch. Never return the last iterate as a matched point.
            for (int i = 0; i < 14 && result.Prediction is { } prev && Math.Abs(prev.Cl-target) > .0001; i++)
            {
                alpha = Math.Clamp(alpha + (target-prev.Cl)*9, -10, 18);
                result = At(alpha);
            }
        }
        var p = result.Prediction;
        Write(new { alpha, p, result.Reason, result.OutsideBracketReasons,
            matched = p != null && (point.Target == null || Math.Abs(p.Cl-point.Target.Value) <= .0001) });
    }
}

record Job(string Hash, string Name, double Chord, double[] X, double[] U, double[] L, Point[] Points);
record Point(int Re, int N, double? Angle, double? Target);
