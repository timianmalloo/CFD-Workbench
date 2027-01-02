using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Core.Tests;

/// <summary>What the wings need of the Core tests: where the repository is, from the place of WingFamily.cs, which calls it.</summary>
internal static class PlacementTests
{
    internal static string RepoRoot([CallerFilePath] string self = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));
}

/// <summary>
/// The quantities that docs/design/foil-classes.md classifies by, for each of the 88 family wings, and for edited copies and probe wings that
/// its cards name. Geometry only: no mesh. The held-back wings are not read.
/// </summary>
internal static class Program
{
    private static readonly string[] Columns =
    [
        "set", "wing", "certified", "half_span_mm", "tip_chord_mm", "slope_le", "slope_te", "largest_chord_mm", "face_share", "tightest_turn_mm", "cap_ratio",
        "tc_min", "tc_max", "tc_tip", "tip_thickness_mm", "front_angle_deg", "front_angle_at", "front_corner_deg", "front_corner_at"
    ];

    // The three wings of question 3 in docs/design/foil-classes.md; their files are written where a second argument names a folder.
    private static readonly string[] Trials = ["recipe-SweptInflectedSurf tip chord 10 and round tip", "hard-FOIL1 round tip", "recipe-Bell tip chord 14 and round tip"];
    private static readonly List<double> Milliseconds = [];

    private static void Main(string[] args)
    {
        var lines = new List<string> { string.Join('\t', Columns) };
        foreach (var wing in WingFamily.All()) lines.Add(Row("family", wing.Name, wing.Source()));
        foreach (var (name, source) in Edits())
        {
            // An edit that the product refuses is a result: the card may not offer it.
            try
            {
                lines.Add(Row("edit", name, source));
                if (args.Length > 1 && Trials.Contains(name)) File.WriteAllBytes(Path.Combine(args[1], name.Replace(' ', '-') + ".foil"), source);
            }
            catch (ContractError e) { lines.Add(string.Join('\t', Columns.Select((_, i) => i switch { 0 => "refused", 1 => name, 2 => e.Code, _ => "-" }))); }
        }
        File.WriteAllText(args[0], string.Join('\n', lines) + "\n");
        Milliseconds.Sort();
        Console.WriteLine(FormattableString.Invariant($"the measures of one wing: median {Milliseconds[Milliseconds.Count / 2]:0} ms, longest {Milliseconds[^1]:0} ms, {Milliseconds.Count} wings"));
    }

    private static IEnumerable<(string Name, byte[] Source)> Edits()
    {
        foreach (var wing in WingFamily.All().Where(w => w.Group is "recipe" or "closing" || w.Name is "hard-r37" or "hard-FOIL1"))
        {
            yield return (wing.Name + " corners none", FoilSource.PatchCorners(wing.Source(), TipCorners.None));
            yield return (wing.Name + " round tip", FoilSource.PatchCorners(wing.Source(), new TipCorners(0, 0, true)));
            if (wing.Group != "recipe") continue;
            foreach (double chord in new[] { 8.0, 10, 12, 14, 16, 18 })
                yield return (FormattableString.Invariant($"{wing.Name} tip chord {chord} and round tip"), FoilSource.PatchCorners(WithTipChord(wing.Source(), chord), new TipCorners(0, 0, true)));
            yield return (wing.Name + " tip chord 50 and corners none", FoilSource.PatchCorners(WithTipChord(wing.Source(), 50), TipCorners.None));
        }
        foreach (double r in new[] { 0.3, 0.8 })
            yield return ("base corners " + r.ToString(CultureInfo.InvariantCulture), FoilSource.PatchCorners(WingFamily.Draw(new()), new TipCorners(r / 1000, r / 2000, false)));
        // Just beside a limit: the mesher's slope of 0.55, the thickness of tip44's narrow tip (5.28 mm), and a wing shorter than the 60 mm that the turn is read over.
        foreach (double slope in new[] { 0.54999, 0.55001 })
            yield return (FormattableString.Invariant($"probe slope {slope}"), WingFamily.Draw(new() { Root = 150, Tip = 100, Sweep = 20, LeadingTurn = slope }));
        foreach (double tip in new[] { 43.92, 44.0 })
            yield return (FormattableString.Invariant($"probe narrow tip {tip}"), WingFamily.Draw(new() { Tip = tip }));
        yield return ("probe half span 50", WingFamily.Draw(new() { HalfSpan = 50, Sweep = 4 }));
        // Two troubles at once: the closing outline with the height curve of the 70-degree winglet.
        string bent = Encoding.UTF8.GetString(WingFamily.Draw(new() { Winglet = 70, Droop = 0 }));
        string closing = Encoding.UTF8.GetString(WingFamily.All().Single(w => w.Name == "closing-sheared-ellipse").Source());
        var height = new Regex(@"dihedral cv \{[^}]*\}");
        string metres = new Regex(@"\(([0-9.]+), ([-0-9.]+)\)").Replace(height.Match(bent).Value, m => FormattableString.Invariant($"({m.Groups[1].Value}, {double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) / 1000 * 0.4417 / 0.45:0.000000000})"));
        yield return ("probe closing with winglet 70", Encoding.UTF8.GetBytes(height.Replace(closing, metres)));
        // The two height curves of docs/proposals/gull-and-polyhedral-height.md, on the plain wing.
        string plain = Encoding.UTF8.GetString(WingFamily.Draw(new()));
        yield return ("proposal gull smooth", Dihedral(plain, "0, 0, 0, 0, 0.5, 0.5, 0.75, 0.75, 1, 1, 1, 1",
            "(0, 0), (0.166666667, 0), (0.333333333, 9), (0.583333333, 9), (0.666666667, -4.5), (0.833333333, -4.5), (0.916666667, -2.25), (1, 0)", 8));
        yield return ("proposal polyhedral", Dihedral(plain, "0, 0, 0, 0, 0.5, 0.5, 0.5, 0.75, 0.75, 0.75, 1, 1, 1, 1",
            "(0, 0), (0.166666667, 3), (0.333333333, 6), (0.5, 9), (0.583333333, 4.5), (0.666666667, 0), (0.75, -4.5), (0.833333333, -3), (0.916666667, -1.5), (1, 0)", 10));
    }

    /// <summary>The same wing with the last control point of both edges moved, so that the drawn tip chord (mm) stands round the same middle.</summary>
    private static byte[] WithTipChord(byte[] source, double chord)
    {
        string text = Encoding.UTF8.GetString(source);
        if (!text.Contains("units m\n", StringComparison.Ordinal)) throw new InvalidOperationException("a recipe outline is in metres");
        var edges = FoilSource.Parse(source).Definition!.Curves;
        double middle = (edges["leading"].Points[^1][1] + edges["trailing"].Points[^1][1]) / 2;
        foreach (var (name, x) in new[] { ("leading", middle - chord / 2000), ("trailing", middle + chord / 2000) })
        {
            var last = new Regex($@"({name} cv \{{[^}}]*\(1, )[^)]*(\)\])");
            if (last.Matches(text).Count != 1) throw new InvalidOperationException($"no single end of the {name} edge");
            text = last.Replace(text, m => m.Groups[1].Value + x.ToString("0.000000000", CultureInfo.InvariantCulture) + m.Groups[2].Value);
        }
        return Encoding.UTF8.GetBytes(text);
    }

    private static byte[] Dihedral(string text, string knots, string points, int count)
    {
        string ids = string.Join(", ", Enumerable.Range(0, count).Select(i => $"\"cv-{i}\""));
        return Encoding.UTF8.GetBytes(Regex.Replace(text, @"dihedral cv \{[^}]*\}", $"dihedral cv {{ degree 3 knots [{knots}] points [{points}] ids [{ids}] }}"));
    }

    private static string Row(string set, string name, byte[] source)
    {
        var definition = FoilSource.Parse(source).Definition ?? throw new InvalidOperationException(name + " does not parse");
        var clock = Stopwatch.StartNew();
        var (_, half) = Placement.TipOf(source);
        // The mesher's own nine stations (StructuredWingMesh.MaxOuterPlanformSlope), so that the limit 0.55 means here what it means there.
        double[] outer = [0.90, 0.93, 0.955, 0.975, 0.985, 0.992, 0.996, 0.9985, 1.0];
        var s = Placement.PlacedSections(source, outer, [0.0, 1.0]);
        double Slope(Func<PlacedSection, double> x) => Enumerable.Range(1, outer.Length - 1).Max(i => Math.Abs(x(s[i]) - x(s[i - 1])) / ((outer[i] - outer[i - 1]) * half));

        // The outline of the last 60 mm, or of the whole half span where that is shorter, as one line: out along the leading edge, across the tip face, back along the trailing edge.
        double[] inboard = [.. Enumerable.Range(0, 1501).Select(i => Math.Min(0.06, half) * Math.Pow(i / 1500.0, 2))];
        var near = Placement.PlacedSections(source, [.. inboard.Select(d => Math.Max(0, 1 - d / half))], [0.0, 1.0]);
        double tipChord = near[0].Upper[^1].X - near[0].Upper[0].X, slopeLe = Slope(p => p.Upper[0].X), slopeTe = Slope(p => p.Upper[^1].X);
        // The two comparisons that are the mesher's own are made on unrounded numbers, and must come out as the mesher's.
        if (StructuredWingMesh.AdaptsTip(source) != (tipChord < 0.048 || Math.Max(slopeLe, slopeTe) > 0.55)) throw new InvalidOperationException(name + ": the mesher reads another slope or tip chord");
        (double X, double Y)[] outline = [.. inboard.Select((d, i) => (near[i].Upper[0].X, half - d)).Reverse(), .. inboard.Select((d, i) => (near[i].Upper[^1].X, half - d))];
        double tightest = TightestTurn(outline, 45);
        double largest = StructuredWingMesh.LargestChordMeters(source);

        double[] span = [.. Enumerable.Range(0, 2001).Select(i => i / 2000.0)];
        double[] thickness = [.. span.Select(e => ChannelEvaluator.At(definition.Curves["thickness"], e))];
        var height = definition.Curves["dihedral"];
        double Angle(double a, double b) => 180 / Math.PI * Math.Atan((ChannelEvaluator.At(height, b) - ChannelEvaluator.At(height, a)) / ((b - a) * half));
        var (front, frontAt) = span.Skip(1).Select((e, i) => (Math.Abs(Angle(span[i], e)), e)).Max();
        // A corner needs a knot of the height curve, so the direction is compared on both sides of each one.
        const double Step = 1e-5;
        var (corner, cornerAt) = height.Knots.Distinct().Where(k => k > 0 && k < 1).Select(k => SplineBasis.Combine(height.Knots, height.Degree, height.Points, k, 0))
            .Select(e => (Math.Abs(Angle(e, e + Step) - Angle(e - Step, e)), e)).DefaultIfEmpty((0, 0)).Max();

        Milliseconds.Add(clock.Elapsed.TotalMilliseconds);
        object[] cells =
        [
            set, name, WingFamily.Certified(source) ? "yes" : "no", F(1000 * half), Exact(1000 * tipChord), Exact(slopeLe), Exact(slopeTe), F(1000 * largest), F6(tipChord / largest),
            double.IsPositiveInfinity(tightest) ? "-" : F(1000 * tightest), definition.Tip == "rounded" ? F(definition.TipCapRatio) : "-",
            F6(thickness.Min()), F6(thickness.Max()), F6(thickness[^1]), F(1000 * (definition.Edge("trailing").Points[^1][1] - definition.Edge("leading").Points[^1][1]) * thickness[^1]),
            F(front), F(frontAt), F(corner), F(cornerAt)
        ];
        return string.Join('\t', cells);
    }

    /// <summary>The shortest stretch of the line over which its direction turns by the angle: 0 at a sharp corner, infinite where it never turns so far.</summary>
    private static double TightestTurn((double X, double Y)[] line, double degrees)
    {
        int n = line.Length - 1;
        double[] direction = [.. Enumerable.Range(0, n).Select(i => Math.Atan2(line[i + 1].Y - line[i].Y, line[i + 1].X - line[i].X) * 180 / Math.PI)];
        var along = new double[n + 1];
        for (int i = 0; i < n; i++) along[i + 1] = along[i] + Math.Sqrt(Math.Pow(line[i + 1].X - line[i].X, 2) + Math.Pow(line[i + 1].Y - line[i].Y, 2));
        double shortest = double.PositiveInfinity;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n && along[j] - along[i + 1] < shortest; j++)
                if (Math.Abs(direction[j] - direction[i]) >= degrees) shortest = along[j] - along[i + 1];
        return shortest;
    }

    private static string Exact(double v) => double.IsFinite(v) ? v.ToString("R", CultureInfo.InvariantCulture) : throw new InvalidOperationException("a measure is no finite number");
    private static string F(double v) => double.IsFinite(v) ? v.ToString("0.0000", CultureInfo.InvariantCulture) : throw new InvalidOperationException("a measure is no finite number");
    private static string F6(double v) => double.IsFinite(v) ? v.ToString("0.000000", CultureInfo.InvariantCulture) : throw new InvalidOperationException("a measure is no finite number");
}
