using System.Globalization;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;

// XS r11 (README, section 1). Prints tables; judges nothing.
//   probe controls <R.foil>                 test 0
//   probe wing <name> <foil> <strips>       one wing at one lattice, 10 and 15 kn: totals, and strips.tsv lines
//   probe cut <name> <foil> <strips>        the same wing cut where its quarter-chord line passes 30 degrees
//   probe labels <name> <foil>              which strips past 30 degrees the product judges, and which it leaves unjudged at the tip
//   probe equal <name> <foil>               test 4: the inboard strips of the full and of the cut wing at equal local lift, 10 kn
//   probe whole <name> <foil> [<area m2> <span m> <s>]    test 5: equal lift of the whole inboard part, 10 kn; with numbers, the sections of the file on a sheared ellipse
//   probe ellipse <foil> <strips>           the plain ellipse with the area and span of that wing
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const double LoadNewton = 98 * 9.80665, Limit = 30;
double[] knots = [10, 15];
WaterRecord water = WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg);
var source = new NeuralFoilPolarSource(_ => null);

switch (args[0])
{
    case "controls": Controls(File.ReadAllBytes(args[1])); break;
    case "wing": Wing(args[1], Accepted(File.ReadAllBytes(args[2])), int.Parse(args[3]), 1); break;
    case "cut":
        byte[] foil = Accepted(File.ReadAllBytes(args[2]));
        double at = CutEta(foil);
        Console.WriteLine($"#cut\t{args[1]}\teta\t{at:0.000000}");
        Wing(args[1] + "-cut", foil, int.Parse(args[3]), at);
        break;
    case "labels": Labelled(args[1], Accepted(File.ReadAllBytes(args[2]))); break;
    case "equal": Equal(args[1], Accepted(File.ReadAllBytes(args[2]))); break;
    case "whole": Whole(args[1], Accepted(File.ReadAllBytes(args[2])), [.. args.Skip(3).Select(double.Parse)]); break;
    case "ellipse": Ellipse(Accepted(File.ReadAllBytes(args[1])), int.Parse(args[2])); break;
    default: throw new ArgumentException(args[0]);
}

byte[] Accepted(byte[] file)
{
    using var session = new AuthoringSession();
    session.Open(file, Guid.NewGuid().ToString("D"), true);
    return session.Snapshot().Source;
}

RunSettings Lattice(int strips) => Settings.WithStations(Settings.Default with { NSpanPerHalf = strips, SectionEtas = [], SectionXs = [] });

// Port is the starboard section with y and eta negated, as ProductWingMethod.Mirror does (internal there; control b compares).
SectionSample[] Mirror(IReadOnlyList<SectionSample> starboard) => [.. starboard.Where(s => Math.Abs(s.PlacedCamber[0].Y) > 1e-9)
    .Select(s => s with { Frame = s.Frame with { Eta = -s.Frame.Eta, SpanMeters = -s.Frame.SpanMeters }, PlacedCamber = [.. s.PlacedCamber.Select(p => new Point3(p.X, -p.Y, p.Z))] }), .. starboard];

double NearLift(LatticeSolution solved, double alpha) => Trefftz.WindAxes(solved.Forces, alpha).Lift;

// The outermost run of stations whose quarter-chord line is steeper than the limit begins at the station returned.
double CutEta(byte[] foil)
{
    double[] etas = [.. Enumerable.Range(0, 4001).Select(i => i / 4000.0)];
    var placed = Placement.Sections(foil, etas, [0.0, 1.0], CancellationToken.None);
    double Quarter(int i) => placed[i].Frame.LeadingMeters + 0.25 * placed[i].Frame.ChordMeters;
    int k = etas.Length - 1;
    while (k > 0 && Math.Abs(Math.Atan2(Quarter(k) - Quarter(k - 1), placed[k].PlacedCamber[0].Y - placed[k - 1].PlacedCamber[0].Y)) * 180 / Math.PI > Limit) k--;
    return etas[k];
}

(LatticeSolution Solved, double Alpha) Trim(SectionSample[] wing, RunSettings lattice, double speed, double load = LoadNewton)
{
    LatticeSolution At(double a) => VortexLattice.Solve(wing, lattice, OperatingPoints.Custom(speed, a, 0.5), water.Rho, CancellationToken.None);
    double a0 = 1, a1 = 5, f0 = NearLift(At(a0), a0) - load;
    LatticeSolution solved = At(a1);
    for (int i = 0; i < 12; i++)
    {
        double f1 = NearLift(solved, a1) - load;
        if (Math.Abs(f1) < 1e-9 * load) return (solved, a1);
        (a0, a1, f0) = (a1, a1 - f1 * (a1 - a0) / (f1 - f0), f1);
        solved = At(a1);
    }
    throw new InvalidOperationException("no trim");
}

void Wing(string name, byte[] foil, int strips, double upTo)
{
    RunSettings lattice = Lattice(strips);
    var placed = Placement.Sections(foil, [.. lattice.SectionEtas!.Select(eta => eta * upTo)], lattice.SectionXs!, CancellationToken.None);
    SectionSample[] wing = Mirror(placed);
    IReadOnlyDictionary<double, NeuralFoilSection>? sections = null;
    foreach (double kn in knots)
    {
        double speed = kn * DisciplinePresets.KnotsToMps, q = 0.5 * water.Rho * speed * speed;
        var (solved, alpha) = Trim(wing, lattice, speed);
        sections ??= RunPolarResolver.SectionsAt(foil, [.. solved.Strips.Select(s => Math.Abs(s.Eta)).Distinct()]);
        double profile2 = 0, profile4 = 0;
        var rows = new List<string>();
        foreach (LatticeStrip s in solved.Strips)
        {
            double effective = alpha + s.TwistDeg - s.InducedAngleDeg, re = speed * s.Chord / water.Nu;
            double Cd(double ncrit) => source.Evaluate(sections[Math.Abs(s.Eta)], effective, re, ncrit, CancellationToken.None).Prediction?.Cd ?? double.NaN;
            double d2 = q * s.Chord * s.Dy * Cd(2), d4 = q * s.Chord * s.Dy * Cd(4);
            profile2 += d2;
            profile4 += d4;
            if (s.Eta > 0)
                rows.Add($"strip\t{name}\t{strips}\t{kn}\t{s.Eta:0.000000}\t{s.SweepDeg:0.000}\t{s.Chord:0.000000}\t{s.Chord * s.Dy:0.000000000}\t{water.Rho * speed * s.Gamma * s.Dy:0.000000}\t{s.ClLocal:0.0000}\t{effective:0.0000}\t{re:0}\t{d2:0.00000000}\t{d4:0.00000000}");
        }
        double span = solved.Strips.Max(s => s.YOutboard) - solved.Strips.Min(s => s.YInboard);
        double lift = Loads.TrefftzLift(solved, water.Rho, speed), drag = Loads.TrefftzDrag(solved, water.Rho);
        LatticeSolution other = VortexLattice.Solve(wing, lattice, OperatingPoints.Custom(speed, alpha + 1, 0.5), water.Rho, CancellationToken.None);
        double perDegree = (NearLift(other, alpha + 1) - NearLift(solved, alpha)) / q;
        Console.WriteLine($"wing\t{name}\t{strips}\t{kn}\t{alpha:0.000000}\t{span:0.000000}\t{solved.Strips.Sum(s => s.Chord * s.Dy):0.000000000}\t{lift:0.000000}\t{drag:0.00000000}\t{profile2:0.00000000}\t{profile4:0.00000000}\t{lift * lift / (q * Math.PI * span * span * drag):0.000000}\t{perDegree:0.0000000000}\t{Loads.InducedDragGap(solved, alpha, water.Rho):0.00000}");
        rows.ForEach(Console.WriteLine);
    }
}

// Flat, uncambered, untwisted, straight quarter-chord line.
SectionSample[] Elliptic(double half, double root, RunSettings lattice)
{
    double[] xs = [.. lattice.SectionXs!], zero = new double[xs.Length];
    SectionSample At(double eta)
    {
        double chord = root * Math.Sqrt(Math.Max(0, 1 - eta * eta)), y = eta * half;
        return new SectionSample(new StationFrame(eta, y, -chord / 4, 0.75 * chord, 0, 0, 0), xs, zero, zero, zero, [.. xs.Select(x => new Point3((x - 0.25) * chord, y, 0))]);
    }
    return Mirror([.. lattice.SectionEtas!.Select(At)]);
}

void Ellipse(byte[] foil, int strips)
{
    RunReference reference = ReferenceQuantities.From(foil);
    double half = reference.BRef / 2, root = 4 * reference.SRef / (Math.PI * reference.BRef);
    RunSettings lattice = Lattice(strips);
    SectionSample[] wing = Elliptic(half, root, lattice);
    foreach (double kn in knots)
    {
        double speed = kn * DisciplinePresets.KnotsToMps, q = 0.5 * water.Rho * speed * speed;
        var (solved, alpha) = Trim(wing, lattice, speed);
        double span = solved.Strips.Max(s => s.YOutboard) - solved.Strips.Min(s => s.YInboard);
        double lift = Loads.TrefftzLift(solved, water.Rho, speed), drag = Loads.TrefftzDrag(solved, water.Rho);
        LatticeSolution other = VortexLattice.Solve(wing, lattice, OperatingPoints.Custom(speed, alpha + 1, 0.5), water.Rho, CancellationToken.None);
        Console.WriteLine($"wing\tellipse\t{strips}\t{kn}\t{alpha:0.000000}\t{span:0.000000}\t{solved.Strips.Sum(s => s.Chord * s.Dy):0.000000000}\t{lift:0.000000}\t{drag:0.00000000}\tNaN\tNaN\t{lift * lift / (q * Math.PI * span * span * drag):0.000000}\t{(NearLift(other, alpha + 1) - NearLift(solved, alpha)) / q:0.0000000000}\t{Loads.InducedDragGap(solved, alpha, water.Rho):0.00000}");
        Console.WriteLine($"#ellipse\t{strips}\t{kn}\tlargest sweep\t{solved.Strips.Max(s => Math.Abs(s.SweepDeg)):0.000000}");
    }
}

void Equal(string name, byte[] foil)
{
    const double Shift = 0.5;
    RunSettings lattice = Lattice(64);
    double cutEta = CutEta(foil), speed = 10 * DisciplinePresets.KnotsToMps, q = 0.5 * water.Rho * speed * speed;
    SectionSample[] Placed(double upTo) => Mirror(Placement.Sections(foil, [.. lattice.SectionEtas!.Select(eta => eta * upTo)], lattice.SectionXs!, CancellationToken.None));
    SectionSample[] whole = Placed(1), cut = Placed(cutEta);
    var (full, alpha) = Trim(whole, lattice, speed);
    LatticeStrip[] inboard = [.. full.Strips.Where(s => s.Eta > 0 && Math.Abs(s.SweepDeg) <= Limit)];
    // The angle of each section of the cut wing as a line of its lift, from two angles of the wing.
    LatticeSolution At(double a) => VortexLattice.Solve(cut, lattice, OperatingPoints.Custom(speed, a, 0.5), water.Rho, CancellationToken.None);
    LatticeSolution low = At(alpha - 1), high = At(alpha + 1);
    var lines = low.Strips.Zip(high.Strips).Where(p => p.First.Eta > 0).Select(p =>
    {
        double e0 = alpha - 1 + p.First.TwistDeg - p.First.InducedAngleDeg, e1 = alpha + 1 + p.Second.TwistDeg - p.Second.InducedAngleDeg;
        double slope = (e1 - e0) / (p.Second.ClLocal - p.First.ClLocal);
        return (p.First.Eta, Slope: slope, Zero: e0 - slope * p.First.ClLocal);
    }).ToArray();
    double AngleAt(double eta, double cl)
    {
        int i = Math.Clamp(Array.FindIndex(lines, l => l.Eta >= eta), 1, lines.Length - 1);
        if (eta > lines[^1].Eta) i = lines.Length - 1;
        double w = Math.Clamp((eta - lines[i - 1].Eta) / (lines[i].Eta - lines[i - 1].Eta), 0, 1);
        double Value((double Eta, double Slope, double Zero) l) => l.Zero + l.Slope * cl;
        return (1 - w) * Value(lines[i - 1]) + w * Value(lines[i]);
    }
    var sections = RunPolarResolver.SectionsAt(foil, [.. inboard.Select(s => s.Eta)]);
    foreach (LatticeStrip s in inboard)
    {
        double mine = alpha + s.TwistDeg - s.InducedAngleDeg, other = AngleAt(s.Eta, s.ClLocal), re = speed * s.Chord / water.Nu;
        double Drag(double angle, double ncrit) => q * s.Chord * s.Dy * source.Evaluate(sections[s.Eta], angle, re, ncrit, CancellationToken.None).Prediction!.Cd;
        Console.WriteLine($"equal\t{name}\t{s.Eta:0.000000}\t{s.ClLocal:0.0000}\t{mine:0.0000}\t{other:0.0000}\t{Drag(mine, 2):0.00000000}\t{Drag(mine, 4):0.00000000}\t{Drag(other, 2):0.00000000}\t{Drag(other, 4):0.00000000}\t{Drag(other + Shift, 2):0.00000000}\t{Drag(other + Shift, 4):0.00000000}");
    }
    // Shown: the cut wing trimmed to the lift of the inboard strips of the full wing.
    double share = full.Strips.Where(s => Math.Abs(s.SweepDeg) <= Limit).Sum(s => s.Gamma * s.Dy) / full.Strips.Sum(s => s.Gamma * s.Dy);
    var (trimmed, at) = Trim(cut, lattice, speed, share * LoadNewton);
    var own = RunPolarResolver.SectionsAt(foil, [.. trimmed.Strips.Select(s => Math.Abs(s.Eta)).Distinct()]);
    double Sum(double ncrit) => trimmed.Strips.Sum(s => q * s.Chord * s.Dy * source.Evaluate(own[Math.Abs(s.Eta)], at + s.TwistDeg - s.InducedAngleDeg, speed * s.Chord / water.Nu, ncrit, CancellationToken.None).Prediction!.Cd);
    Console.WriteLine($"equal-sum\t{name}\t{share:0.000000}\t{at:0.0000}\t{Sum(2):0.00000000}\t{Sum(4):0.00000000}");
}

void Whole(string name, byte[] foil, double[] ellipse)
{
    const double Shift = 0.5, NoSweepCut = 0.95;
    RunSettings lattice = Lattice(64);
    double speed = 10 * DisciplinePresets.KnotsToMps, q = 0.5 * water.Rho * speed * speed;
    SectionSample Drawn(SectionSample s)
    {
        if (ellipse.Length == 0) return s;
        double span = ellipse[1], root = 4 * ellipse[0] / (Math.PI * span), g = Math.Sqrt(Math.Max(0, 1 - s.Frame.Eta * s.Frame.Eta)), chord = root * g;
        double lead = root / 4 + ellipse[2] * root * (1 - g) - chord / 4, y = s.Frame.Eta * span / 2, up = s.Frame.Eta == 0 ? 1 : y / s.Frame.SpanMeters, k = chord / s.Frame.ChordMeters;
        // The placement turns about a fixed part of the chord, so a new chord is a scaling about the leading edge and the elevation.
        return s with { Frame = s.Frame with { SpanMeters = y, LeadingMeters = lead, TrailingMeters = lead + chord, ElevationMeters = s.Frame.ElevationMeters * up },
            PlacedCamber = [.. s.PlacedCamber.Select(p => new Point3(lead + (p.X - s.Frame.LeadingMeters) * k, y, s.Frame.ElevationMeters * up + (p.Z - s.Frame.ElevationMeters) * k))] };
    }
    SectionSample[] Starboard(IEnumerable<double> etas, double[] xs) => [.. Placement.Sections(foil, [.. etas], xs, CancellationToken.None).Select(Drawn)];
    SectionSample[] fine = Starboard(Enumerable.Range(0, 4001).Select(i => i / 4000.0), [0.0, 1.0]);
    double Quarter(SectionSample s) => s.Frame.LeadingMeters + 0.25 * s.Frame.ChordMeters;
    int last = fine.Length - 1;
    while (last > 0 && Math.Abs(Math.Atan2(Quarter(fine[last]) - Quarter(fine[last - 1]), fine[last].Frame.SpanMeters - fine[last - 1].Frame.SpanMeters)) * 180 / Math.PI > Limit) last--;
    double cutEta = last == fine.Length - 1 ? NoSweepCut : fine[last].Frame.Eta, cutY = cutEta * fine[^1].Frame.SpanMeters;
    SectionSample[] whole = Mirror(Starboard(lattice.SectionEtas!, [.. lattice.SectionXs!])), cut = Mirror(Starboard(lattice.SectionEtas!.Select(eta => eta * cutEta), [.. lattice.SectionXs!]));
    var (full, alpha) = Trim(whole, lattice, speed);
    double Inboard(LatticeStrip s) => Math.Clamp((cutY - Math.Min(Math.Abs(s.YInboard), Math.Abs(s.YOutboard))) / s.Dy, 0, 1);
    double share = full.Strips.Sum(s => Inboard(s) * s.Gamma * s.Dy) / full.Strips.Sum(s => s.Gamma * s.Dy);
    var (part, at) = Trim(cut, lattice, speed, share * LoadNewton);
    var sections = RunPolarResolver.SectionsAt(foil, [.. full.Strips.Concat(part.Strips).Select(s => Math.Abs(s.Eta)).Distinct()]);
    double Drag(LatticeSolution wing, double angle, double shift, double ncrit, Func<LatticeStrip, double> weight) => wing.Strips.Sum(s => weight(s) * q * s.Chord * s.Dy
        * Cd(s, angle + shift + s.TwistDeg - s.InducedAngleDeg, ncrit));
    // Where the product gives no section drag the sum is NaN, and the strip is named with the product's reason.
    double Cd(LatticeStrip s, double angle, double ncrit)
    {
        NeuralFoilEvaluation value = source.Evaluate(sections[Math.Abs(s.Eta)], angle, speed * s.Chord / water.Nu, ncrit, CancellationToken.None);
        if (value.Prediction is { } found) return found.Cd;
        if (s.Eta > 0) Console.WriteLine($"missing\t{name}\t{s.Eta:0.000000}\t{s.SweepDeg:0.00}\t{s.ClLocal:0.0000}\t{angle:0.000}\t{speed * s.Chord / water.Nu:0}\t{ncrit}\t{value.Reason}");
        return double.NaN;
    }
    string Pair(Func<double, double> of) => $"{of(2):0.00000000}\t{of(4):0.00000000}";
    Console.WriteLine($"whole\t{name}\t{cutEta:0.000000}\t{(last == fine.Length - 1 ? 0 : 1)}\t{share:0.000000}\t{alpha:0.0000}\t{at:0.0000}\t{Pair(n => Drag(full, alpha, 0, n, _ => 1))}\t{Pair(n => Drag(full, alpha, 0, n, Inboard))}\t{Pair(n => Drag(part, at, 0, n, _ => 1))}\t{Pair(n => Drag(part, at, Shift, n, _ => 1))}\t{full.Strips.Sum(s => s.Chord * s.Dy):0.000000}\t{2 * fine[^1].Frame.SpanMeters:0.000000}");
}

void Labelled(string name, byte[] foil)
{
    RunSettings lattice = Lattice(64);
    var placed = Placement.Sections(foil, lattice.SectionEtas!, lattice.SectionXs!, CancellationToken.None);
    OperatingPoint op = OperatingPoints.Custom(10 * DisciplinePresets.KnotsToMps, 5, 0.5);
    var method = new ProductWingMethod();
    LatticeSolution solved = method.Solve(placed, op, water, CancellationToken.None);
    var loads = method.Couple(foil, placed, solved, op, water, CancellationToken.None);
    for (int i = 0; i < loads.Count; i++)
        if (loads[i].Eta > 0 && Math.Abs(solved.Strips[i].SweepDeg) > Limit)
            Console.WriteLine($"label\t{name}\t{loads[i].Eta:0.000000}\t{solved.Strips[i].SweepDeg:0.000}\t{(loads[i].Provisional == true ? "not judged: " + loads[i].ProvisionalReason : "judged")}");
}

void Controls(byte[] file)
{
    // a: fixture F-2, aspect ratio 8, root chord 1/pi on a half span of 1, area 0.5, 5 degrees.
    foreach (int n in new[] { 32, 64, 128 })
    {
        LatticeSolution solved = VortexLattice.Solve(Elliptic(1, 1 / Math.PI, Lattice(n)), Lattice(n), OperatingPoints.Custom(1, 5, 0.5), 1000, CancellationToken.None);
        Console.WriteLine($"control-a\t{n}\t{NearLift(solved, 5) / (0.5 * 1000 * 0.5):0.00000000}");
    }
    // b: the product's own run of the same wing at the angle that this path finds.
    byte[] foil = Accepted(file);
    using var session = new AuthoringSession();
    session.Open(foil, Guid.NewGuid().ToString("D"), true);
    var method = new ProductWingMethod();
    RunSettings lattice = Lattice(64);
    SectionSample[] wing = Mirror(Placement.Sections(foil, lattice.SectionEtas!, lattice.SectionXs!, CancellationToken.None));
    foreach (double kn in knots)
    {
        double speed = kn * DisciplinePresets.KnotsToMps;
        double alpha = Trim(wing, lattice, speed).Alpha;
        AnalysisRun run = new AnalysisService(session, method).EvaluateAsync(OperatingPoints.Custom(speed, alpha, 0.5), water, Tier.VlmStrip, new Scope.Wing(), CancellationToken.None).GetAwaiter().GetResult();
        double lift = run.Strips.Sum(s => -s.Fx * Math.Sin(alpha * Math.PI / 180) + s.Fz * Math.Cos(alpha * Math.PI / 180));
        string Show(StripValue v) => v.Value is { } x ? $"{x:0.00000000}" : "none";
        Console.WriteLine($"control-b\t{kn}\t{alpha:0.000000}\t{lift:0.00000000}\t{Show(Loads.InducedDrag(run))}\t{Show(Loads.ProfileDrag(run, 2))}\t{Show(Loads.ProfileDrag(run, 4))}\t{run.Strips.Count(s => s.CdNcrit2.Value is null)} strips without drag");
    }
}
