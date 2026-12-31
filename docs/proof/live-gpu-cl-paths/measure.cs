#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
// The measurement of README.md: the wing lift coefficient that the Live GPU tier shows, on each path that can produce it.
// One process measures one path, because a refused D3D library stays refused for the life of a process.
// dotnet run -c Release docs/proof/live-gpu-cl-paths/measure.cs -- path <hardware|warp|managed|preview|direct12|direct64> <out.tsv>
// dotnet run -c Release docs/proof/live-gpu-cl-paths/measure.cs -- table <folder with the six files>
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args)
{
    case ["path", var path, var file]: File.WriteAllLines(file, Measure.Path(path)); return 0;
    case ["table", var folder]: Measure.Table(folder); return 0;
    default: Console.Error.WriteLine("path <name> <file> | table <folder>"); return 2;
}

static class Measure
{
    const double SpeedKnots = 16.0, KnotsToMps = 0.5144444444444445, DepthMeters = 0.45;
    static readonly string[] Paths = ["hardware", "warp", "managed", "preview", "direct12", "direct64"];

    /// <summary>One row for each wing and angle: wing, surface hash, angle, Cl. The first lines say which path really ran.</summary>
    internal static IEnumerable<string> Path(string path) => path.StartsWith("direct", StringComparison.Ordinal) ? Direct(path) : Tier(path);

    static IEnumerable<string> Tier(string path)
    {
        var assembly = typeof(LiveGpuLbmSimulator).Assembly;
        RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
        if (path == "managed")
            NativeLibrary.SetDllImportResolver(assembly, (name, _, _) => name == "d3d11.dll" ? throw new DllNotFoundException("refused by measure.cs") : 0);
        if (path == "preview")
            typeof(LiveGpuSimulatorFactory).GetField("registeredProvider", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, null);
        using var sim = LiveGpuSimulatorFactory.Create(new LiveGpuSimulatorOptions(DepthRefMeters: DepthMeters, ParticleCount: 64, AllowHardwareGpu: path is "hardware"));
        bool first = true;
        foreach (var (name, bytes) in Wings.All())
        {
            string hash = FoilSource.Parse(bytes).SurfaceHash!;
            for (int angle = -4; angle <= 6; angle++)
            {
                sim.HotSwapOperatingState(bytes, "r1", hash, SpeedKnots, angle);
                var frame = sim.StepFrame(2);
                if (first)
                {
                    string expected = path switch { "hardware" => "d3d11-hardware", "warp" => "d3d11-warp", "managed" => "cpu-d3q19", _ => ": fallback" };
                    if (!frame.Bundle.FlowFieldSource!.Contains(expected, StringComparison.Ordinal))
                        throw new InvalidOperationException($"path {path} did not run: {sim.AdapterName}, {frame.Bundle.FlowFieldSource}");
                    yield return $"# path {path}: adapter \"{sim.AdapterName}\"; source \"{frame.Bundle.FlowFieldSource}\"; grid {sim.GridDimensions.Nx} x {sim.GridDimensions.Ny} x {sim.GridDimensions.Nz}; hardware {sim.IsHardwareGpu}";
                    first = false;
                }
                yield return Row(name, hash, angle, frame.Telemetry.ClSteady ?? double.NaN);
            }
        }
    }

    /// <summary>A reference, not a path of the tier: one lattice solve at the angle itself, with no blend between angles.</summary>
    static IEnumerable<string> Direct(string path)
    {
        var settings = path == "direct12" ? Settings.WithStations(Settings.Default with { NSpanPerHalf = 12, NChord = 2 }) : Settings.Default;
        var method = new ProductWingMethod(settings);
        var water = WaterTable.At(18.0, 35.0);
        double speed = SpeedKnots * KnotsToMps, q = 0.5 * water.Rho * speed * speed;
        yield return $"# path {path}: {settings.NSpanPerHalf} strips a side, {settings.NChord} chordwise, {settings.SpanSpacing}/{settings.ChordSpacing}, wake {settings.WakeSpans} spans";
        foreach (var (name, bytes) in Wings.All())
        {
            string hash = FoilSource.Parse(bytes).SurfaceHash!;
            double area = method.Reference(bytes).SRef;
            var sections = Placement.Sections(bytes, method.Settings.SectionEtas!, method.Settings.SectionXs!, default);
            for (int angle = -4; angle <= 6; angle++)
            {
                var solved = method.Solve(sections, new OperatingPoint(speed, 101_325.0, DepthMeters, "root-le", angle, null), water, default);
                double a = angle * Math.PI / 180.0;
                yield return Row(name, hash, angle, solved.Forces.Sum(f => -f.Fx * Math.Sin(a) + f.Fz * Math.Cos(a)) / (q * area));
            }
        }
    }

    static string Row(string name, string hash, int angle, double cl) => string.Join('\t', name, hash[..12], angle, cl.ToString("R"));

    internal static void Table(string folder)
    {
        var files = Paths.ToDictionary(p => p, p => File.ReadAllLines(System.IO.Path.Combine(folder, p + ".tsv")));
        foreach (string p in Paths) Console.WriteLine("- " + files[p][0][2..]);
        var rows = Paths.ToDictionary(p => p, p => files[p].Skip(1).Select(l => l.Split('\t')).ToArray());
        int count = rows["hardware"].Length;
        if (rows.Values.Any(r => r.Length != count)) throw new InvalidOperationException("the paths do not hold the same points");
        double Cl(string p, int i) => double.Parse(rows[p][i][3]);
        string Largest(string a, string b)
        {
            int i = Enumerable.Range(0, count).MaxBy(k => Math.Abs(Cl(a, k) - Cl(b, k)));
            var differ = new[] { 1, 2, 3 }.Select(d => Enumerable.Range(0, count).Count(k => Cl(a, k).ToString("F" + d) != Cl(b, k).ToString("F" + d)));
            return $"| {a} against {b} | {Cl(a, i) - Cl(b, i):+0.00000;-0.00000;0.00000} | {rows[a][i][0]}, {rows[a][i][2]} deg | {string.Join(" | ", differ)} |";
        }
        Console.WriteLine($"\n{count} points. The last three columns count the points where the two texts differ.\n");
        Console.WriteLine("| pair | largest difference | where | one decimal | two decimals | three decimals |\n|---|---|---|---|---|---|");
        foreach (var (a, b) in new[] { ("hardware", "warp"), ("hardware", "managed"), ("hardware", "preview"), ("managed", "preview"), ("hardware", "direct12"), ("preview", "direct64"), ("hardware", "direct64") })
            Console.WriteLine(Largest(a, b));
        Console.WriteLine("\n| wing | surface hash | angle (deg) | " + string.Join(" | ", Paths) + " | hardware - preview |\n|---|---|---|" + string.Concat(Paths.Select(_ => "---|")) + "---|");
        for (int i = 0; i < count; i++)
        {
            var at = rows["hardware"][i];
            if (Paths.Any(p => !rows[p][i].Take(3).SequenceEqual(at.Take(3)))) throw new InvalidOperationException("the paths do not hold the same points");
            Console.WriteLine($"| {at[0]} | {at[1]} | {at[2]} | " + string.Join(" | ", Paths.Select(p => Cl(p, i).ToString("0.00000"))) + $" | {Cl("hardware", i) - Cl("preview", i):+0.00000;-0.00000;0.00000} |");
        }
    }
}

static class Wings
{
    /// <summary>Every wing of tests/CfdWorkbench.Analysis.Tests/LiveGpuLbmSimulatorTests.cs, and two foils of the repository with another planform.</summary>
    internal static IEnumerable<(string Name, byte[] Bytes)> All()
    {
        foreach (var (twist, sweep) in new[] { (0.0, 0.0), (0.0, 10.0), (-1.0, 18.0), (-1.0, 20.0), (-1.2, 22.0), (-1.5, 36.0), (-2.0, 20.0), (-2.5, 34.0) })
            yield return ($"live twist {twist:0.0} sweep {sweep:0}", Make(twist, sweep));
        string root = Root();
        yield return ("foil-basic", File.ReadAllBytes(System.IO.Path.Combine(root, "docs/examples/foildsl/foil-basic.foil")));
        yield return ("tapered (fr077)", File.ReadAllBytes(System.IO.Path.Combine(root, "docs/proof/fr077-speed-range/tapered.foil")));
    }

    static string Root([CallerFilePath] string here = "") => System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(here)!, "../../.."));

    /// <summary>The same text as MakeTestFoil of that test file.</summary>
    static byte[] Make(double tipTwistDeg, double sweepTipMm)
    {
        const string knots = "knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1]";
        double[] etas = [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1];
        double[] chords = [120, 115, 105, 95, 85, 75, 70], thickness = [0.112, 0.112, 0.110, 0.106, 0.102, 0.098, 0.095];
        string Curve(string name, Func<int, double> value) =>
            $"{name} cv {{ degree 3 {knots} points [{string.Join(", ", etas.Select((e, i) => $"({e:0.######}, {value(i):0.######})"))}] }}\n";
        const string section = "cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points ";
        return Encoding.UTF8.GetBytes("foildsl \"4.3\"\nfoil \"Live GPU foil\" {\n  units mm\n  half_span 460 mm\n  evaluator \"cfdw-cv\" \"2\"\n  symmetry mirror_y\n  planform {\n    "
            + Curve("leading", i => etas[i] * etas[i] * sweepTipMm) + "    " + Curve("trailing", i => etas[i] * etas[i] * sweepTipMm + chords[i]) + "  }\n  "
            + Curve("dihedral", _ => 0) + "  " + Curve("twist", i => etas[i] * tipTwistDeg) + "  " + Curve("thickness", i => thickness[i])
            + "  profiles {\n    profile \"section-gpu\" {\n      upper " + section + "[(0, 0), (0, 0.025), (0.15, 0.058), (0.35, 0.068), (0.55, 0.052), (0.75, 0.031), (0.9, 0.011), (1, 0)] }\n      lower "
            + section + "[(0, 0), (0, -0.023), (0.15, -0.050), (0.35, -0.058), (0.55, -0.044), (0.75, -0.026), (0.9, -0.009), (1, 0)] }\n    }\n  }\n"
            + "  sections { at root profile \"section-gpu\" at tip profile \"section-gpu\" }\n}\n");
    }
}
