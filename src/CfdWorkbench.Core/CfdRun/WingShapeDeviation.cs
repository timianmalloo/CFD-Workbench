namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The distance between the drawn wing, its cap included, and the wall that <see cref="StructuredWingMesh"/> makes of it (FR-200), taken both
/// ways: every wall node to the drawn surface, and dense points of the drawn surface to the faces of the wall. The gate's R5 compares area and
/// extents only, so a tip squared off by millimetres inside the wing's box passes it.
/// </summary>
public static partial class WingShapeDeviation
{
    public const string Nose = "nose", Surface = "surface", TrailingEdge = "trailing-edge", Cap = "cap", Inboard = "inboard";

    /// <summary>The regions a record may name; the store refuses another.</summary>
    public static readonly IReadOnlyList<string> Regions = [Nose, Surface, TrailingEdge, Cap, Inboard];

    /// <summary>
    /// What <see cref="CfdShapeDeviation.MeasureVersion"/> 1 names: the largest nearest-surface distance both ways, wall nodes to the drawn
    /// surface and 731 x 161 points a side of it (25 round the cap) to the wall's faces, in the five regions; the cap is one only where the drawing has a rounded cap. Every sample that is as
    /// far as its neighbours is refined between them. Another way to measure is another number.
    /// </summary>
    public const int MeasureVersion = 1;

    /// <summary>How far a measured value can be from the true one: the drawn surface is read as flat facets, and a plain tip that lies on it reads up to this.</summary>
    public const double ResolutionMeters = 1.5e-5;

    /// <summary>
    /// How much a true deviation can be above the measured one: the drawn surface is looked at in points, and a ridge narrower than their steps can
    /// stand between two that are no peak (0.035 mm on a made cap). Looking between the points added at most 0.0007 mm on the 88 wings of the family (docs/proof/wing-family).
    /// </summary>
    public const double SamplingMarginMeters = 5e-5;

    /// <summary>The peaks of a region that are always looked into; each costs about a tenth of a second.</summary>
    private const int PeaksInARegion = 4;

    /// <summary>The mesher's id on a record: runs of two meshers are not compared.</summary>
    public const string StructuredMesher = "structured";

    /// <summary>The part of the chord at each end that is the nose and the trailing edge, and the outer part of the span that a tip change can reach.</summary>
    private const double EdgeShare = 0.05, OuterShare = 0.08;

    private readonly record struct Vec(double X, double Y, double Z)
    {
        internal static Vec Of(Point3 p) => new(p.X, p.Y, p.Z);
        public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec operator *(double s, Vec a) => new(s * a.X, s * a.Y, s * a.Z);
        internal double Dot(Vec b) => X * b.X + Y * b.Y + Z * b.Z;
        internal double Along(int axis) => axis == 0 ? X : axis == 1 ? Y : Z;
    }

    /// <summary>A surface as a net of points: rows across the span, or round the cap. <paramref name="Places"/>: where each point stands, for a net whose rows are no stations.</summary>
    private sealed record Net(Vec[][] Rows, double[] Eta, double[] Chord, bool IsCap, (double Eta, double Chord)[][]? Places = null)
    {
        internal (double Eta, double Chord) PlaceOf(int row, int column) => Places is { } places ? places[row][column] : (Eta[row], Chord[column]);
    }

    // What was measured, by all that a wall is made of: the foil's bytes, the first cell and the mesher's options. A view, the run and the Results area ask
    // for the same one, and each measure takes seconds. One measure runs at a time across the process; a cancelled one leaves nothing here.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Foil, double FirstLayer, StructuredWingMesh.Options Options), CfdShapeDeviation> measured = new();
    private static readonly SemaphoreSlim measureGate = new(1, 1);
    private static int measures;
    private static int lastPlacerStations;
    private static int lastPlacerSamples;
    private const int KeptMeasures = 32;

    /// <summary>
    /// Background tip measurement always takes at most a quarter of the processors (at least one), solve or not,
    /// so a measurement that began before a solve cannot starve a CFD solve that starts beside it (FR-366).
    /// </summary>
    private static int MostProcessors => ShareOf(Environment.ProcessorCount);

    internal static int ShareOf(int processors) => Math.Max(1, processors / 4);

    /// <summary>
    /// Runs another measure that holds much memory in turn with those of <see cref="Measure"/>, as a whole mesh in memory is (FR-366, FR-374). It must
    /// not call <see cref="Measure"/> itself.
    /// </summary>
    public static T InTurn<T>(Func<T> measure, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(measure);
        measureGate.Wait(cancellation);
        try { return measure(); }
        finally { measureGate.Release(); }
    }

    /// <summary>How often a wall was worked out in this process, for a check.</summary>
    internal static int Measures => Volatile.Read(ref measures);
    internal static int LastPlacerStationEntries => Volatile.Read(ref lastPlacerStations);
    internal static int LastPlacerSampleEntries => Volatile.Read(ref lastPlacerSamples);
    internal static int LastPlacerCacheEntries => LastPlacerStationEntries + LastPlacerSampleEntries;

    public static CfdShapeDeviation Measure(byte[] source, double firstLayerHeightMeters, StructuredWingMesh.Options? options = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var made = (Identity.Blake3(source), firstLayerHeightMeters, options ?? new StructuredWingMesh.Options());
        if (measured.TryGetValue(made, out var known)) return known;
        // One measure at a time across the whole process: who asks for the same wall meanwhile waits and reads the cached answer.
        measureGate.Wait(cancellation);
        try
        {
            if (measured.TryGetValue(made, out known)) return known;
            Interlocked.Increment(ref measures);
            if (measured.Count >= KeptMeasures) measured.Clear();
            var (y, sections, adapted) = StructuredWingMesh.Wall(source, firstLayerHeightMeters, options, cancellation);
            return measured[made] = Between(source, y, sections, adapted, cancellation);
        }
        finally { measureGate.Release(); }
    }

    /// <summary>
    /// False for a wing whose wall lies on the drawing by the way it is made (an open tip that the mesher does not change), so that a view can ask
    /// for every open wing: this reads a few sections, and the measure takes seconds.
    /// </summary>
    public static bool CanBeOff(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return CapRatio(source) is not null || StructuredWingMesh.AdaptsTip(source);
    }

    /// <summary>The measure for a wall given as sections at spanwise stations, closed by a flat cap at the last one. A check asks for one of the two ways.</summary>
    internal static CfdShapeDeviation Between(byte[] source, IReadOnlyList<double> wallY, IReadOnlyList<PlacedSection> wall, bool adapted,
        CancellationToken cancellation = default, bool fromWall = true, bool fromDrawing = true, int peaksInARegion = PeaksInARegion, bool betweenSamples = true)
    {
        var (_, half) = Placement.TipOf(source);
        Net[] nets = [.. Skins(wall, [.. wallY.Select(v => v / half)]), CapNet(wall[^1], Fractions(wall[^1]), null)];
        return Between(source, nets, new CfdShapeDeviation(StructuredMesher, StructuredWingMesh.Revision, adapted, null, [], MeasureVersion), cancellation, fromWall, fromDrawing, peaksInARegion, betweenSamples);
    }

    /// <summary>The measure for a wall given as nets. <paramref name="made"/>: what is known of the wall; the regions and the drawn cap are filled in here.</summary>
    private static CfdShapeDeviation Between(byte[] source, Net[] wallNets, CfdShapeDeviation made,
        CancellationToken cancellation, bool fromWall, bool fromDrawing, int peaksInARegion = PeaksInARegion, bool betweenSamples = true)
    {
        var placer = new Placement.SectionPlacer(source, cancellation);
        // Even steps over the span, and steps that shrink to the tip, where a closing outline turns within a millimetre.
        double[] etas = [.. Enumerable.Range(0, 230).Select(i => i / 250.0), .. Enumerable.Range(0, 501).Select(i => 1 - 0.08 * Math.Pow(1 - i / 500.0, 3))];
        double[] chord = [.. Enumerable.Range(0, 161).Select(i => 0.5 * (1 - Math.Cos(Math.PI * i / 160)))];
        double? capRatio = CapRatio(source);
        var drawn = placer.PlacedSections(etas, chord, cancellation);
        double capHeight = capRatio is { } k ? TipCapMath.MaxHalfThicknessMeters(drawn[^1]) * k : 0;
        var thickness = drawn.Select(s => Enumerable.Range(0, chord.Length).Max(i => s.Upper[i].Z - s.Lower[i].Z)).ToArray();

        Net[] drawnNets = [.. Skins(drawn, etas), CapNet(drawn[^1], chord, capRatio)];

        var worst = new Dictionary<string, CfdShapeRegion>(StringComparer.Ordinal);
        var toWall = new Tree(wallNets);
        var peaks = new List<(int Net, int Row, int Column, double Distance)>();
        if (fromDrawing) Farthest(drawnNets, toWall, peaks);
        if (!betweenSamples) peaks.Clear();
        // Between the samples: round every sample that is as far as its neighbours, on ever finer steps, and over a region's border where it leads there.
        // Of each region its largest peaks, and then every other that could still carry the wing over a size of the rule. A distance to a surface changes by
        // no more than the way walked, so near a peak it is at most the sample and the way to the farthest point that the sample stands for.
        var ordered = peaks.GroupBy(p => RegionOf(p.Net == 2, p.Net == 2 ? 1 : etas[p.Row], chord[p.Column]))
            .SelectMany(g => g.OrderByDescending(p => p.Distance).Select((p, i) => (Peak: p, First: i < peaksInARegion))).OrderByDescending(p => p.First).ThenByDescending(p => p.Peak.Distance).ToArray();
        // A search reads nothing of another one, so some go side by side, and what they found is taken in their order: the same answer as one by one.
        bool Matters((int Net, int Row, int Column, double Distance) p, bool first) =>
            first || WingShapeRule.CouldPass(worst.Values.Max(r => r.MaxMeters), p.Distance + Reach(drawnNets[p.Net].Rows, p.Row, p.Column));
        foreach (var some in ordered.Chunk(4 * MostProcessors))
        {
            var found = new List<CfdShapeRegion>?[some.Length];
            bool[] asked = [.. some.Select(p => Matters(p.Peak, p.First))];
            Parallel.For(0, some.Length, new ParallelOptions { CancellationToken = cancellation, MaxDegreeOfParallelism = MostProcessors }, n => found[n] = asked[n] ? Search(some[n].Peak) : null);
            for (int n = 0; n < some.Length; n++)
                if (found[n] is { } regions && Matters(some[n].Peak, some[n].First))
                    foreach (var region in regions)
                        if (region.MaxMeters > worst[region.Region].MaxMeters) worst[region.Region] = region;
        }
        if (fromWall) Farthest(wallNets, new Tree(drawnNets), null);
        Volatile.Write(ref lastPlacerStations, placer.StationCacheEntries);
        Volatile.Write(ref lastPlacerSamples, placer.SampleCacheEntries);
        return made with { CapRatio = capRatio, Regions = [.. worst.Values.OrderByDescending(r => r.MaxMeters).ThenBy(r => r.Region, StringComparer.Ordinal)] };

        // The largest distance of each region on the way from one sample to the top beside it.
        List<CfdShapeRegion> Search((int Net, int Row, int Column, double Distance) peak)
        {
            var (net, row, column, top) = peak;
            var best = new Dictionary<string, CfdShapeRegion>(StringComparer.Ordinal);
            double turn = net == 2 ? row / (double)(drawnNets[2].Rows.Length - 1) : 0, turnStep = 1.0 / (drawnNets[2].Rows.Length - 1);
            double eta = net == 2 ? 1 : etas[row], etaStep = net == 2 ? 0 : Math.Max(row > 0 ? etas[row] - etas[row - 1] : 0, row + 1 < etas.Length ? etas[row + 1] - etas[row] : 0);
            double u = chord[column], uStep = Math.Max(column > 0 ? chord[column] - chord[column - 1] : 0, column + 1 < chord.Length ? chord[column + 1] - chord[column] : 0);
            // The window shrinks round its best point; while the best lies on its edge it follows, with longer steps. Five shrinks, or 60 rounds.
            for (int round = 0, shrunk = 0; round < 60 && shrunk < 5; round++)
            {
                var (eta0, u0, turn0) = (eta, u, turn);
                double[] us = Around(u, uStep), across = net == 2 ? [1.0] : Around(eta, etaStep), turns = net == 2 ? Around(turn, turnStep) : [0.0];
                var finer = placer.PlacedSections(across, us, cancellation);
                for (int s = 0; s < across.Length; s++)
                    for (int i = 0; i < us.Length; i++)
                        foreach (double t in turns)
                        {
                            var (upper, lower) = (finer[s].Upper[i], finer[s].Lower[i]);
                            var p = net == 0 ? Vec.Of(upper) : net == 1 ? Vec.Of(lower) : CapPoint(upper, lower, t, capRatio);
                            double distance = toWall.Distance(p);
                            if (distance > top) (top, eta, u, turn) = (distance, across[s], us[i], t);
                            string region = RegionOf(net == 2, across[s], us[i]);
                            if (best.TryGetValue(region, out var held) && distance <= held.MaxMeters) continue;
                            double local = Enumerable.Range(0, us.Length).Max(j => finer[s].Upper[j].Z - finer[s].Lower[j].Z);
                            local = Math.Max(local, thickness[Near(across[s])]);
                            best[region] = new CfdShapeRegion(region, distance, local > 0 ? distance / local : null, across[s], us[i]);
                        }
                static bool OnEdge(double now, double was, double step) => step > 0 && Math.Abs(now - was) > 0.99 * step;
                if (OnEdge(eta, eta0, etaStep) || OnEdge(u, u0, uStep) || OnEdge(turn, turn0, turnStep)) { turnStep *= 1.5; etaStep *= 1.5; uStep *= 1.5; }
                else { shrunk++; turnStep /= 4; etaStep /= 4; uStep /= 4; }
            }
            return [.. best.Values];
        }

        // Half the longest diagonal of the net's cells at a sample: no point between the samples is farther from its nearest one.
        static double Reach(Vec[][] rows, int r, int i)
        {
            double longest = 0;
            for (int dr = -1; dr <= 1; dr++)
                for (int di = -1; di <= 1; di++)
                    if (r + dr >= 0 && r + dr < rows.Length && i + di >= 0 && i + di < rows[r].Length) { var way = rows[r + dr][i + di] - rows[r][i]; longest = Math.Max(longest, way.Dot(way)); }
            return 0.5 * Math.Sqrt(longest);
        }

        static double[] Around(double centre, double step) => [.. Enumerable.Range(-4, 9).Select(k => Math.Clamp(centre + step * k / 4, 0, 1)).Distinct()];

        int Near(double eta) => Array.BinarySearch(etas, eta) is var near && near < 0 ? Math.Min(~near, etas.Length - 1) : near;

        string RegionOf(bool cap, double eta, double u) =>
            cap && capRatio is not null ? Cap : eta < 1 - OuterShare ? Inboard : u < EdgeShare ? Nose : u > 1 - EdgeShare ? TrailingEdge : Surface;

        void Farthest(Net[] from, Tree to, List<(int Net, int Row, int Column, double Distance)>? peaks)
        {
            for (int n = 0; n < from.Length; n++)
            {
                var net = from[n];
                var row = new (double Distance, int At)[net.Rows.Length][];
                Parallel.For(0, net.Rows.Length, new ParallelOptions { CancellationToken = cancellation, MaxDegreeOfParallelism = MostProcessors }, r => row[r] = [.. net.Rows[r].Select((p, i) => (to.Distance(p), i))]);
                // A gap under the resolution is the facets' own. Of a level place its first sample stands for all.
                bool Peak(int r, int i)
                {
                    double here = row[r][i].Distance;
                    for (int dr = -1; dr <= 1; dr++)
                        for (int di = -1; di <= 1; di++)
                            if (r + dr >= 0 && r + dr < row.Length && i + di >= 0 && i + di < row[r].Length && (row[r + dr][i + di].Distance is var there && there > here || there == here && (dr < 0 || dr == 0 && di < 0))) return false;
                    return here > ResolutionMeters;
                }
                for (int r = 0; r < row.Length; r++)
                    foreach (var (distance, at) in row[r])
                    {
                        if (peaks is not null && Peak(r, at)) peaks.Add((n, r, at, distance));
                        var (eta, u) = net.PlaceOf(r, at);
                        // The flat face that closes the wall under a drawn cap misses it by the cap's height at most; what is farther out is outline.
                        string region = RegionOf(net.IsCap && (peaks is not null || distance <= capHeight + ResolutionMeters), eta, u);
                        if (worst.TryGetValue(region, out var held) && held.MaxMeters >= distance) continue;
                        double local = thickness[Near(eta)];
                        worst[region] = new CfdShapeRegion(region, distance, local > 0 ? distance / local : null, eta, u);
                    }
            }
        }
    }

    /// <summary>The ratio of the drawn wing's rounded cap; null for an open tip.</summary>
    private static double? CapRatio(byte[] source) => FoilSource.Parse(source).Definition is { Tip: "rounded" } drawn ? drawn.TipCapRatio : null;

    private static double[] Fractions(PlacedSection s) => [.. s.Upper.Select(p => (p.X - s.Upper[0].X) / (s.Upper[^1].X - s.Upper[0].X))];

    private static IEnumerable<Net> Skins(IReadOnlyList<PlacedSection> sections, double[] etas)
    {
        double[] chord = Fractions(sections[0]);
        yield return new Net([.. sections.Select(s => s.Upper.Select(Vec.Of).ToArray())], etas, chord, false);
        yield return new Net([.. sections.Select(s => s.Lower.Select(Vec.Of).ToArray())], etas, chord, false);
    }

    private static Vec CapPoint(Point3 upper, Point3 lower, double turn, double? ratio) =>
        ratio is { } k ? Vec.Of(TipCapMath.EvaluateCapPoint(upper, lower, turn, k)) : Vec.Of(upper) + turn * (Vec.Of(lower) - Vec.Of(upper));

    /// <summary>The tip's closure: flat between the two edges, or the drawn cap of the given ratio.</summary>
    private static Net CapNet(PlacedSection tip, double[] chord, double? ratio)
    {
        const int Turns = 24;
        var rows = Enumerable.Range(0, Turns + 1).Select(k => k / (double)Turns)
            .Select(t => tip.Upper.Select((u, i) => CapPoint(u, tip.Lower[i], t, ratio)).ToArray()).ToArray();
        return new Net(rows, [.. Enumerable.Repeat(1.0, Turns + 1)], chord, true);
    }

    /// <summary>The triangles of some nets in a box tree, for the nearest distance from a point.</summary>
    private sealed class Tree
    {
        private readonly List<(Vec A, Vec B, Vec C)> triangles = [];
        private readonly int[] order;
        private readonly List<(Vec Low, Vec High, int From, int To, int Left, int Right)> nodes = [];

        internal Tree(Net[] nets)
        {
            foreach (var net in nets)
                for (int r = 1; r < net.Rows.Length; r++)
                    for (int i = 1; i < net.Rows[r].Length; i++)
                    {
                        var (a, b, c, d) = (net.Rows[r - 1][i - 1], net.Rows[r - 1][i], net.Rows[r][i], net.Rows[r][i - 1]);
                        triangles.Add((a, b, c));
                        triangles.Add((a, c, d));
                    }
            order = [.. Enumerable.Range(0, triangles.Count)];
            Split(0, order.Length);
        }

        private int Split(int from, int to)
        {
            Vec low = new(double.MaxValue, double.MaxValue, double.MaxValue), high = new(double.MinValue, double.MinValue, double.MinValue);
            for (int i = from; i < to; i++)
            {
                var (a, b, c) = triangles[order[i]];
                foreach (var p in (ReadOnlySpan<Vec>)[a, b, c])
                {
                    low = new(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y), Math.Min(low.Z, p.Z));
                    high = new(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y), Math.Max(high.Z, p.Z));
                }
            }
            int at = nodes.Count;
            nodes.Add((low, high, from, to, -1, -1));
            if (to - from <= 8) return at;
            var size = high - low;
            int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
            var keys = new double[to - from];
            for (int i = from; i < to; i++) { var (a, b, c) = triangles[order[i]]; keys[i - from] = a.Along(axis) + b.Along(axis) + c.Along(axis); }
            var part = order[from..to];
            Array.Sort(keys, part);
            part.CopyTo(order, from);
            int middle = (from + to) / 2;
            int left = Split(from, middle), right = Split(middle, to);
            nodes[at] = (low, high, from, to, left, right);
            return at;
        }

        internal double Distance(Vec p)
        {
            double best = double.MaxValue;
            Span<int> stack = stackalloc int[64];
            int depth = 0;
            stack[depth++] = 0;
            while (depth > 0)
            {
                var node = nodes[stack[--depth]];
                if (ToBox(p, node.Low, node.High) >= best) continue;
                if (node.Left < 0)
                {
                    for (int i = node.From; i < node.To; i++) best = Math.Min(best, ToTriangle(p, triangles[order[i]]));
                    continue;
                }
                bool leftFirst = ToBox(p, nodes[node.Left].Low, nodes[node.Left].High) <= ToBox(p, nodes[node.Right].Low, nodes[node.Right].High);
                stack[depth++] = leftFirst ? node.Right : node.Left;
                stack[depth++] = leftFirst ? node.Left : node.Right;
            }
            return Math.Sqrt(best);
        }

        private static double ToBox(Vec p, Vec low, Vec high)
        {
            double x = Math.Max(0, Math.Max(low.X - p.X, p.X - high.X)), y = Math.Max(0, Math.Max(low.Y - p.Y, p.Y - high.Y)), z = Math.Max(0, Math.Max(low.Z - p.Z, p.Z - high.Z));
            return x * x + y * y + z * z;
        }

        /// <summary>The squared distance to a triangle: to its plane where the foot lies inside, else to its nearest edge.</summary>
        private static double ToTriangle(Vec p, (Vec A, Vec B, Vec C) t)
        {
            Vec ab = t.B - t.A, ac = t.C - t.A, ap = p - t.A;
            double d00 = ab.Dot(ab), d01 = ab.Dot(ac), d11 = ac.Dot(ac), d20 = ap.Dot(ab), d21 = ap.Dot(ac), area = d00 * d11 - d01 * d01;
            if (area > 0)
            {
                double v = (d11 * d20 - d01 * d21) / area, w = (d00 * d21 - d01 * d20) / area;
                if (v >= 0 && w >= 0 && v + w <= 1) { var off = ap - v * ab - w * ac; return off.Dot(off); }
            }
            return Math.Min(ToEdge(p, t.A, t.B), Math.Min(ToEdge(p, t.B, t.C), ToEdge(p, t.C, t.A)));
        }

        private static double ToEdge(Vec p, Vec a, Vec b)
        {
            Vec e = b - a, q = p - a;
            double length = e.Dot(e), s = length > 0 ? Math.Clamp(q.Dot(e) / length, 0, 1) : 0;
            var off = q - s * e;
            return off.Dot(off);
        }
    }
}
