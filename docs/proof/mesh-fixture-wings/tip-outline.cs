#:project ../../../src/CfdWorkbench.Core/CfdWorkbench.Core.csproj
#:property PublishAot=false
// The outline of the meshed wing against the drawn one, in plan (x, y): how far the mesher moves the leading and trailing edges near the tip.
// Distances are to the nearest point of the other outline, the tip's own edge included. Plan only: no height and no cap.
// dotnet run -c Release docs/proof/mesh-fixture-wings/tip-outline.cs -- <wing.foil>...
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

foreach (string path in args)
{
    byte[] foil = File.ReadAllBytes(path);
    string name = Path.GetFileNameWithoutExtension(path);
    try
    {
        double half = Placement.TipOf(foil).HalfSpanMeters;
        // Even steps inboard, and steps that shrink to the tip, where the outline turns.
        double[] etas = [.. Enumerable.Range(0, 900).Select(i => i / 1000.0), .. Enumerable.Range(0, 4001).Select(i => 1 - 0.1 * Math.Pow(1 - i / 4000.0, 3))];
        var drawn = Placement.PlacedSections(foil, etas, [0.0, 1.0]).Select((s, i) => (Y: etas[i] * half, Le: s.Upper[0].X, Te: s.Upper[^1].X)).ToArray();
        var mesh = StructuredWingMesh.Build(foil, 1.4e-6, new DomainExtents());
        var wing = mesh.Patches.Single(p => p.Name == "wing");
        var rails = new SortedDictionary<double, (double Le, double Te)>();
        for (int i = mesh.FaceStart[wing.Start]; i < mesh.FaceStart[wing.Start + wing.Count]; i++)
        {
            int p = mesh.FaceNodes[i];
            var at = rails.GetValueOrDefault(mesh.Y[p], (double.MaxValue, double.MinValue));
            rails[mesh.Y[p]] = (Math.Min(at.Item1, mesh.X[p]), Math.Max(at.Item2, mesh.X[p]));
        }
        var meshed = rails.Select(r => (Y: r.Key, r.Value.Le, r.Value.Te)).ToArray();
        // The outline as one line: up the leading edge, across the tip, back down the trailing edge.
        static (double X, double Y)[] Line((double Y, double Le, double Te)[] rail) => [.. rail.Select(r => (r.Le, r.Y)), .. rail.Reverse().Select(r => (r.Te, r.Y))];
        var (a, b) = (Line(drawn), Line(meshed));
        static double Nearest((double X, double Y) p, (double X, double Y)[] line)
        {
            double best = double.MaxValue;
            for (int i = 1; i < line.Length; i++)
            {
                double ex = line[i].X - line[i - 1].X, ey = line[i].Y - line[i - 1].Y, l = ex * ex + ey * ey;
                double t = l > 0 ? Math.Clamp(((p.X - line[i - 1].X) * ex + (p.Y - line[i - 1].Y) * ey) / l, 0, 1) : 0;
                best = Math.Min(best, Math.Sqrt(Math.Pow(p.X - line[i - 1].X - t * ex, 2) + Math.Pow(p.Y - line[i - 1].Y - t * ey, 2)));
            }
            return best;
        }
        // Points between the nodes count too, so a long edge cannot hide its middle.
        static IEnumerable<(double X, double Y)> Fine((double X, double Y)[] line, double from)
        {
            for (int i = 1; i < line.Length; i++)
            {
                if (Math.Max(line[i].Y, line[i - 1].Y) < from) continue;
                int n = 1 + (int)(Math.Sqrt(Math.Pow(line[i].X - line[i - 1].X, 2) + Math.Pow(line[i].Y - line[i - 1].Y, 2)) / 1e-4);
                for (int k = 0; k <= n; k++) yield return (line[i - 1].X + (line[i].X - line[i - 1].X) * k / n, line[i - 1].Y + (line[i].Y - line[i - 1].Y) * k / n);
            }
        }
        double from = 0.85 * half;
        double toMesh = Fine(a, from).Max(p => Nearest(p, b)), toDrawing = Fine(b, from).Max(p => Nearest(p, a));
        // The part of the span over which the meshed edge is more than 0.3 mm from the drawn one.
        double firstMoved = meshed.Where(m => m.Y > from && (Nearest((m.Le, m.Y), a) > 3e-4 || Nearest((m.Te, m.Y), a) > 3e-4)).Select(m => m.Y).DefaultIfEmpty(half).First();
        static double Area((double Y, double Le, double Te)[] r) => Enumerable.Range(1, r.Length - 1).Sum(i => (r[i].Y - r[i - 1].Y) * 0.5 * (r[i].Te - r[i].Le + r[i - 1].Te - r[i - 1].Le));
        double Drawn(double y) { var r = drawn.MinBy(d => Math.Abs(d.Y - y)); return (r.Te - r.Le) * 1000; }
        double Meshed(double y) { var r = meshed.MinBy(d => Math.Abs(d.Y - y)); return (r.Te - r.Le) * 1000; }
        Console.WriteLine(FormattableString.Invariant($"OUTLINE {name}: farthest drawn point from the meshed outline {toMesh * 1000:0.00} mm, farthest meshed point from the drawn one {toDrawing * 1000:0.00} mm; over 0.3 mm in the last {(half - firstMoved) * 1000:0.0} mm of span; half span drawn {half * 1000:0.00}, meshed {meshed[^1].Y * 1000:0.00} mm; plan area {(Area(meshed) / Area(drawn) - 1) * 100:+0.000;-0.000} %"));
        Console.WriteLine("  chord drawn/meshed (mm) at mm from the tip: " + string.Join(", ", new[] { 0.0, 1, 2, 5, 10, 20, 30 }.Select(d => FormattableString.Invariant($"{d:0}: {Drawn(half - d / 1000):0.0}/{Meshed(half - d / 1000):0.0}"))));
    }
    catch (ContractError e) { Console.WriteLine($"OUTLINE {name}: refused, {e.Code}: {e.Message}"); }
}
