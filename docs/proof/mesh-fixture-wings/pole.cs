#:project ../../../src/CfdWorkbench.Core/CfdWorkbench.Core.csproj
#:property PublishAot=false
// The locator of the nose pole: for each wing the largest angle between neighbouring core cells of the last ring, station by station past the tip,
// and at the worst station the shape of the cells on both sides of each line into the pole.
// dotnet run -c Release docs/proof/mesh-fixture-wings/pole.cs -- <first cell in um> <wing.foil>...
using CfdWorkbench.Core.CfdRun;

double cell = double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) * 1e-6;
foreach (string path in args[1..])
{
    var m = StructuredWingMesh.Build(File.ReadAllBytes(path), cell, new DomainExtents());
    var wing = m.Patches.Single(p => p.Name == "wing");
    double tip = 0;
    for (int i = m.FaceStart[wing.Start]; i < m.FaceStart[wing.Start + wing.Count]; i++) tip = Math.Max(tip, m.Y[m.FaceNodes[i]]);
    int M = m.CoreCells, core = m.CoreColumnStart;
    // The bottom polygon of each last-ring core cell: the spanwise face with the lowest y.
    var bottom = new Dictionary<int, (double Y, int Face)>();
    var top = new Dictionary<int, double>();
    for (int f = 0; f < m.Faces; f++)
    {
        int s = m.FaceStart[f], n = m.FaceStart[f + 1] - s;
        double low = double.MaxValue, high = double.MinValue;
        for (int i = 0; i < n; i++) { double y = m.Y[m.FaceNodes[s + i]]; low = Math.Min(low, y); high = Math.Max(high, y); }
        foreach (int c in f < m.Neighbour.Length ? new[] { m.Owner[f], m.Neighbour[f] } : [m.Owner[f]])
        {
            if (m.CellColumn[c] < core || (m.CellColumn[c] - core) % M != M - 1) continue;
            top[c] = Math.Max(top.GetValueOrDefault(c, double.MinValue), high);
            if (high - low < 1e-12 && (!bottom.TryGetValue(c, out var held) || low < held.Y)) bottom[c] = (low, f);
        }
    }
    var worst = new List<(double Angle, int A, int B, double Y)>();
    (double X, double Z) Centre(int c)
    {
        var (_, f) = bottom[c];
        int s = m.FaceStart[f], n = m.FaceStart[f + 1] - s;
        double area = 0, x = 0, z = 0;
        for (int i = 0; i < n; i++)
        {
            int p = m.FaceNodes[s + i], q = m.FaceNodes[s + (i + 1) % n];
            double k = m.X[p] * m.Z[q] - m.X[q] * m.Z[p];
            area += k; x += k * (m.X[p] + m.X[q]); z += k * (m.Z[p] + m.Z[q]);
        }
        return (x / (3 * area), z / (3 * area));
    }
    for (int f = 0; f < m.Neighbour.Length; f++)
    {
        int a = m.Owner[f], b = m.Neighbour[f];
        if (!bottom.ContainsKey(a) || !bottom.ContainsKey(b) || Math.Abs(bottom[a].Y - bottom[b].Y) > 1e-12) continue;
        // The side they share, seen in the station's plane.
        var nodes = m.FaceNodes[m.FaceStart[f]..m.FaceStart[f + 1]].Where(p => Math.Abs(m.Y[p] - bottom[a].Y) < 1e-12).ToArray();
        if (nodes.Length != 2) continue;
        double ex = m.X[nodes[1]] - m.X[nodes[0]], ez = m.Z[nodes[1]] - m.Z[nodes[0]], l = Math.Sqrt(ex * ex + ez * ez);
        var (ca, cb) = (Centre(a), Centre(b));
        double dx = cb.X - ca.X, dz = cb.Z - ca.Z, d = Math.Sqrt(dx * dx + dz * dz);
        worst.Add((Math.Asin(Math.Clamp(Math.Abs(dx * ex + dz * ez) / (l * d), 0, 1)) * 180 / Math.PI, a, b, bottom[a].Y));
    }
    string name = Path.GetFileNameWithoutExtension(path);
    Console.WriteLine(FormattableString.Invariant($"POLE {name} M {M}; largest angle by mm past the tip: ")
        + string.Join(", ", worst.Where(w => w.Y > tip).GroupBy(w => Math.Round((w.Y - tip) * 1000, 1)).OrderBy(g => g.Key).Where(g => g.Key is > 1 and < 200).Where((_, i) => i % 3 == 0)
            .Select(g => FormattableString.Invariant($"{g.Key:0.#}: {g.Max(w => w.Angle):0.0}"))));
    var peak = worst.Where(w => w.Y > tip).MaxBy(w => w.Angle);
    foreach (var w in worst.Where(w => w.Y == peak.Y).OrderByDescending(w => w.Angle).Take(6))
    {
        string Cell(int c)
        {
            var (_, f) = bottom[c];
            var p = m.FaceNodes[m.FaceStart[f]..m.FaceStart[f + 1]];
            var side = Enumerable.Range(0, p.Length).Select(i => 1e6 * Math.Sqrt(Math.Pow(m.X[p[i]] - m.X[p[(i + 1) % p.Length]], 2) + Math.Pow(m.Z[p[i]] - m.Z[p[(i + 1) % p.Length]], 2)));
            return FormattableString.Invariant($"line {(m.CellColumn[c] - core) / M}, sides {string.Join("/", side.Select(v => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture)))} um, step {(top[c] - bottom[c].Y) * 1e6:0}");
        }
        Console.WriteLine(FormattableString.Invariant($"  {w.Angle:0.0} deg at {(w.Y - tip) * 1000:0.00} mm: ") + Cell(w.A) + " | " + Cell(w.B));
    }
}
