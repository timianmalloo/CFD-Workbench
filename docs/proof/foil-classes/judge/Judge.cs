using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

// judge <verdicts.tsv> <folder of the trial wings> <folder of the runs> <the mesher's dll> <wing>...
// One row for each trial: holds, does not hold, not judged (a time limit was met) or not run. Section 13 of docs/design/foil-classes.md is the rule.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const int TimeLimitExit = 124;
string mesher = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(args[3])))[..16];
var lines = new List<string> { "wing\tverdict\twhy\tangle_deg\tcells\tdistance_m\tnon_orthogonality_deg\tmesher_exit\tcheckmesh_exit\tmesher_sha256" };
foreach (string wing in args[4..])
{
    string folder = Path.Combine(args[2], wing);
    string cells = "-", distance = "-", angle = "-", largest = "-";
    var faults = new List<string>();
    int? made = Exit("mesher.exit"), read = Exit("checkMesh.exit");
    if (made is 0)
    {
        string said = File.ReadAllText(Path.Combine(folder, "mesher.txt"));
        if (!said.TrimEnd().Split('\n')[^1].StartsWith("GREEN", StringComparison.Ordinal)) faults.Add("the mesher's last line is not GREEN");
        if (!said.Contains("cell centre 1.4 um, edges rounded by 0.04 mm", StringComparison.Ordinal) || !said.Contains("layers 3 mm, lean 0.5, plant none", StringComparison.Ordinal))
            faults.Add("another setting than the trial's");
        angle = Regex.Match(said, @"wake angle ([-\d.]+) deg") is { Success: true } at ? at.Groups[1].Value : "-";
        if (angle != "3") faults.Add($"the mesh stands at {angle} degrees and not at 3");
        double metres = Distance(Path.Combine(args[1], wing + ".foil"), Path.Combine(folder, "constant", "polyMesh"));
        distance = metres.ToString("R");
        if (!double.IsFinite(metres) || WingShapeRule.Flagged(new CfdShapeDeviation("closing-tip", 0, false, null, [new(WingShapeDeviation.Surface, metres, null, 1, 0)], 0)))
            faults.Add("WingShapeRule flags the distance");
    }
    else if (made is not null and not TimeLimitExit) faults.Add($"the mesher ended with {made}");
    if (read is 0)
    {
        try
        {
            var log = OpenFoamMeshLog.ParseCheckMesh(File.ReadAllText(Path.Combine(folder, "checkMesh.log")));
            (cells, largest) = (log.Cells.ToString(), log.MaxNonOrthogonalityDeg.ToString("R"));
            string[] other = [.. log.FailedCheckNames!.Where(n => !n.StartsWith("Cells with small determinant", StringComparison.Ordinal))];
            if (other.Length > 0 || log.FailedChecks != log.FailedCheckNames!.Count) faults.Add($"checkMesh: {log.FailedChecks} failed, {string.Join(", ", other.DefaultIfEmpty("not all of them named"))}");
        }
        catch (ContractError e) { faults.Add(e.Code); }
    }
    else if (read is not null and not TimeLimitExit) faults.Add($"checkMesh ended with {read}");
    string verdict = faults.Count > 0 ? "does not hold" : made is TimeLimitExit || read is TimeLimitExit ? "not judged" : made is null || read is null ? "not run" : "holds";
    lines.Add(string.Join('\t', wing, verdict, faults.Count > 0 ? string.Join("; ", faults) : "-", angle, cells, distance, largest, made?.ToString() ?? "-", read?.ToString() ?? "-", mesher));

    int? Exit(string file) => File.Exists(Path.Combine(folder, file)) ? int.Parse(File.ReadAllText(Path.Combine(folder, file))) : null;
}
File.WriteAllText(args[0], string.Join('\n', lines) + "\n");
Console.WriteLine(string.Join('\n', lines));
return 0;

// The largest distance (m) both ways between the written mesh's wall and the drawn wing: 15 points on each wall triangle, and 1601 by 301 points on each side of the drawing.
static double Distance(string foil, string poly)
{
    byte[] source = File.ReadAllBytes(foil);
    string patch = Regex.Match(File.ReadAllText(Path.Combine(poly, "boundary")), @"\bwing\s*\{[^}]*\}").Value;
    int Of(string name) => int.Parse(Regex.Match(patch, name + @"\s+(\d+);").Groups[1].Value);
    var triangles = new List<int>();
    foreach (string line in Entries(Path.Combine(poly, "faces")).Skip(Of("startFace")).Take(Of("nFaces")))
    {
        int[] f = [.. line[(line.IndexOf('(') + 1)..line.IndexOf(')')].Split(' ').Select(int.Parse)];
        for (int e = 1; e + 1 < f.Length; e++) triangles.AddRange([f[0], f[e], f[e + 1]]);
    }
    if (triangles.Count != 6 * Of("nFaces")) throw new InvalidOperationException("the wall was not read whole");
    V[] points = [.. Entries(Path.Combine(poly, "points")).Select(line =>
    {
        string[] c = line.Trim('(', ')').Split(' ');
        return new V(1e3 * double.Parse(c[0]), 1e3 * double.Parse(c[1]), 1e3 * double.Parse(c[2]));
    })];
    var drawn = Measure.Drawn(source, Placement.TipOf(source).HalfSpanMeters * 1e3, 1600, 300);
    Nearest drawing = new(drawn.Points, drawn.Triangles), wall = new(points, triangles);
    double there = Enumerable.Range(0, triangles.Count / 3).AsParallel().Max(t =>
    {
        V p = points[triangles[3 * t]], q = points[triangles[3 * t + 1]], r = points[triangles[3 * t + 2]];
        double most = 0;
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 4 - i; j++) most = Math.Max(most, drawing.Distance(p + i / 4.0 * (q - p) + j / 4.0 * (r - p)));
        return most;
    });
    return Math.Max(there, drawn.Points.AsParallel().Max(wall.Distance)) * 1e-3;
}

// The entries of an OpenFOAM list, one a line: what stands between the line "(" and the line ")".
static IEnumerable<string> Entries(string path) => File.ReadLines(path, Encoding.UTF8).SkipWhile(l => l != "(").Skip(1).TakeWhile(l => l != ")");
