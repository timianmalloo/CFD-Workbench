namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// Quads on the whole half wing: a band round the rim (cut i along the rim from the root's leading edge over the tip to the root's trailing edge,
/// line k over it from the lower face to the upper) and one core patch on each face (a chordwise, b spanwise). The band's two outer lines are the
/// outline of the cores.
/// </summary>
internal sealed class ClosingTipSurface
{
    /// <summary>Cells of a cut across the rim, and from the rim's middle to each of the two lines on which the corners of the outer blocks stand.</summary>
    public const int AcrossRim = 102, HalfRim = 9;

    /// <summary>Degrees of turn: the most that a cell across the rim may take, and where those two lines stand, counted from the rim.</summary>
    private const double RimTurn = 7.5, AnchorTurn = 50;
    /// <summary>The share by which a cell may grow for each length of its own.</summary>
    private const double Growth = 0.18;
    /// <summary>Cells round the tip (mm): at the two ends of the flat face, where the wall changes its shape within a cell or two, and away from them.</summary>
    private const double FaceEndCell = 0.2, TipCell = 0.3;
    /// <summary>The cells round the tip are the core's chordwise cells too, at the root.</summary>
    private const int LeastTipCells = 50;
    /// <summary>Passes that ease a value along the rim, and the cells over which the line held on the lower edge of the tip face pulls its neighbours.</summary>
    private const int EasePasses = 32, HoldCells = 14;

    public required MeshVector[] Points { get; init; }

    /// <summary>Four nodes each, wound so that the normal points out of the wing.</summary>
    public required int[][] Quads { get; init; }

    /// <summary>Cells along each side, from the root to the tip's corner; and round the tip, which are the core's chordwise cells.</summary>
    public required int Side { get; init; }

    public required int Chordwise { get; init; }

    /// <summary>The nodes on the symmetry plane.</summary>
    public required bool[] Root { get; init; }

    /// <summary>Cells along the rim; the cuts are numbered 0 to this.</summary>
    public int Cuts => CutsOf(Side, Chordwise);

    public int Band(int cut, int line) => BandNode(cut, line);

    public int Core(bool upper, int a, int b) => CoreNode(Side, Chordwise, upper, a, b);

    private static int CutsOf(int side, int chordwise) => 2 * side + chordwise;

    private static int BandNode(int cut, int line) => cut * (AcrossRim + 1) + line;

    private static int CoreNode(int side, int chordwise, bool upper, int a, int b)
    {
        int cuts = CutsOf(side, chordwise), line = upper ? AcrossRim : 0;
        return a == 0 ? BandNode(b, line)
            : a == chordwise ? BandNode(cuts - b, line)
            : b == side ? BandNode(side + a, line)
            : (cuts + 1) * (AcrossRim + 1) + (upper ? 0 : (chordwise - 1) * side) + (a - 1) * side + b;
    }

    /// <param name="firstCell">The height of the first cell (mm).</param>
    public static ClosingTipSurface Build(ClosingTipWing wing, double firstCell, ClosingTipWork work)
    {
        // The largest cell of the wall: 760 first cells long, under the limit of 1000 for the aspect ratio.
        double largest = 760 * firstCell;
        var rail = new Rail(wing);
        var (leading, trailing) = CoreCorners(wing, rail);
        work.Look();
        var spacing = RimSpacing.Of(rail, leading.At, trailing.At, largest, firstCell);
        int side = spacing.Side, chordwise = spacing.Chordwise, cuts = CutsOf(side, chordwise);

        var rim = new (double X, double Y)[cuts + 1];
        for (int i = 0; i <= cuts; i++)
        {
            rim[i] = rail.At(spacing.Arc[i]);
            // On the rails themselves, not on the chords between their samples.
            if (rim[i].Y < wing.Half - 1e-9) rim[i].X = spacing.Arc[i] < rail.FaceStart ? wing.Leading(rim[i].Y) : wing.Trailing(rim[i].Y);
        }
        rim[0].Y = 0;
        rim[cuts].Y = 0;
        var inward = new (double X, double Y)[cuts + 1];
        for (int i = 0; i <= cuts; i++) inward[i] = i == 0 ? (1, 0) : i == cuts ? (-1, 0) : rail.Inward(spacing.Arc[i]);

        var inner = CoreOutline(wing, spacing, rim, inward, leading.Core, trailing.Core);
        DrawRowsToCorner(wing, inner, rim, inward, side, side, -1);
        DrawRowsToCorner(wing, inner, rim, inward, side, side + chordwise, 1);
        // The core in the chart: linear between its sides.
        var core = new (double X, double Y)[chordwise + 1, side + 1];
        for (int a = 0; a <= chordwise; a++)
            for (int b = 0; b <= side; b++)
            {
                double f = a / (double)chordwise;
                var p = inner[b];
                var q = inner[cuts - b];
                core[a, b] = (p.X + f * (q.X - p.X), p.Y + f * (q.Y - p.Y));
            }

        var cutLines = BandCuts(wing, rim, inward, inner, core, side, chordwise, work);
        HoldLowerFaceEdge(cutLines, rim, wing.Half);
        var points = new MeshVector[(cuts + 1) * (AcrossRim + 1) + 2 * (chordwise - 1) * side];
        var root = new bool[points.Length];
        for (int i = 0; i <= cuts; i++)
            for (int k = 0; k <= AcrossRim; k++)
            {
                MeshVector v = cutLines[i].At(cutLines[i].Nodes[k] - cutLines[i].Nodes[0]);
                bool onRoot = root[BandNode(i, k)] = i == 0 || i == cuts;
                points[BandNode(i, k)] = onRoot ? v with { Y = 0 } : v;
            }
        for (int a = 1; a < chordwise; a++)
            for (int b = 0; b < side; b++)
            {
                int up = CoreNode(side, chordwise, true, a, b), low = CoreNode(side, chordwise, false, a, b);
                (points[up], points[low]) = wing.At(core[a, b].X, core[a, b].Y);
                root[up] = root[low] = b == 0;
            }
        return new ClosingTipSurface { Points = points, Quads = QuadsOf(side, chordwise), Side = side, Chordwise = chordwise, Root = root };
    }

    private static int[][] QuadsOf(int side, int chordwise)
    {
        int cuts = CutsOf(side, chordwise);
        int Core(bool upper, int a, int b) => CoreNode(side, chordwise, upper, a, b);
        var quads = new List<int[]>(cuts * AcrossRim + 2 * chordwise * side);
        for (int i = 0; i < cuts; i++)
            for (int k = 0; k < AcrossRim; k++) quads.Add([BandNode(i, k), BandNode(i, k + 1), BandNode(i + 1, k + 1), BandNode(i + 1, k)]);
        for (int a = 0; a < chordwise; a++)
            for (int b = 0; b < side; b++)
            {
                quads.Add([Core(true, a, b), Core(true, a + 1, b), Core(true, a + 1, b + 1), Core(true, a, b + 1)]);
                quads.Add([Core(false, a, b), Core(false, a, b + 1), Core(false, a + 1, b + 1), Core(false, a + 1, b)]);
            }
        return [.. quads];
    }

    /// <summary>The nodes that share an edge with each node, each once, in the order of the quads.</summary>
    public static List<int>[] Neighbours(IEnumerable<int[]> quads, int nodes)
    {
        var beside = new List<int>[nodes];
        for (int k = 0; k < nodes; k++) beside[k] = new(4);
        void Add(int node, int other)
        {
            if (!beside[node].Contains(other)) beside[node].Add(other);
        }
        foreach (int[] q in quads)
            for (int e = 0; e < 4; e++)
            {
                Add(q[e], q[(e + 1) % 4]);
                Add(q[(e + 1) % 4], q[e]);
            }
        return beside;
    }

    /// <summary>The quads that fold on themselves at a corner; one with a coordinate that is no number counts as folded.</summary>
    public int FoldedQuads() => Quads.Count(q =>
    {
        MeshVector normal = (Points[q[2]] - Points[q[0]]).Cross(Points[q[3]] - Points[q[1]]);
        return !Enumerable.Range(0, 4).All(e => (Points[q[(e + 1) % 4]] - Points[q[e]]).Cross(Points[q[(e + 3) % 4]] - Points[q[e]]).Dot(normal) > 0);
    });

    /// <summary>The outline of the chart as one line by its length: out along the leading edge, across the flat tip face, and back along the trailing edge.</summary>
    private sealed class Rail
    {
        private const int Samples = 6000;
        private readonly double half;
        private readonly (double X, double Y)[] points = new (double, double)[2 * (Samples + 1)];
        private readonly double[] arc = new double[2 * (Samples + 1)];

        public Rail(ClosingTipWing wing)
        {
            half = wing.Half;
            for (int k = 0; k <= Samples; k++)
            {
                double y = half * (1 - Square(k / (double)Samples));
                points[Samples - k] = (wing.Leading(y), y);
                points[Samples + 1 + k] = (wing.Trailing(y), y);
            }
            for (int k = 1; k < arc.Length; k++) arc[k] = arc[k - 1] + Hypotenuse(points[k].X - points[k - 1].X, points[k].Y - points[k - 1].Y);
        }

        public double Length => arc[^1];

        /// <summary>The two ends of the flat tip face.</summary>
        public double FaceStart => arc[Samples];

        public double FaceEnd => arc[Samples + 1];

        /// <summary>The place on a side that is so many millimetres inboard of the tip.</summary>
        public double Inboard(bool leading, double inboard)
        {
            double t = Math.Sqrt(inboard / half) * Samples, f = leading ? Samples - t : Samples + 1 + t;
            int k = (int)f;
            return arc[k] + (f - k) * (arc[k + 1] - arc[k]);
        }

        public (double X, double Y) At(double s)
        {
            int k = Array.BinarySearch(arc, s);
            if (k < 0) k = Math.Clamp(~k - 1, 0, arc.Length - 2);
            k = Math.Min(k, arc.Length - 2);
            double f = arc[k + 1] > arc[k] ? (s - arc[k]) / (arc[k + 1] - arc[k]) : 0;
            return (points[k].X + f * (points[k + 1].X - points[k].X), points[k].Y + f * (points[k + 1].Y - points[k].Y));
        }

        /// <summary>The way the outline runs, in degrees from +y toward +x: 0 out along an unswept leading edge, 90 along the tip, 180 back.</summary>
        public double Heading(double s)
        {
            var (x, y) = Along(s, 0.05);
            double heading = Degrees(Math.Atan2(x, y));
            return heading < -90 ? heading + 360 : heading;
        }

        /// <summary>The first place from <paramref name="from"/> on where the outline has this heading; <paramref name="to"/> where it has it nowhere.</summary>
        public double Where(double heading, double from, double to)
        {
            for (double s = from; s < to; s += 0.01)
                if (Heading(s) >= heading) return s;
            return to;
        }

        /// <summary>The direction into the wing, square to the outline.</summary>
        public (double X, double Y) Inward(double s)
        {
            var (x, y) = Along(s, 0.03);
            double length = Hypotenuse(x, y);
            return (y / length, -x / length);
        }

        private (double X, double Y) Along(double s, double reach)
        {
            var a = At(Math.Max(0, s - reach));
            var b = At(Math.Min(Length, s + reach));
            return (b.X - a.X, b.Y - a.Y);
        }
    }

    /// <summary>
    /// The two outer corners of the core patch and the places on the rim that their lines run to, found by search: three lines meet at each, and the
    /// largest of the angles between them is made as small as it goes (120 degrees at best). A corner stands off the rim by a share of the chord
    /// 5 mm inboard, turned from the square by a little.
    /// </summary>
    private static ((double At, (double X, double Y) Core) Leading, (double At, (double X, double Y) Core) Trailing) CoreCorners(ClosingTipWing wing, Rail rail)
    {
        double near = wing.Chord(wing.Half - 5), atLeading = rail.Inboard(true, 8), atTrailing = rail.Inboard(false, 8);
        double fromLeading = rail.Heading(atLeading), fromTrailing = rail.Heading(atTrailing);
        List<(double At, (double X, double Y) Core, double Back, double Band)> Places(bool leading)
        {
            var places = new List<(double, (double, double), double, double)>();
            for (double share = 0.1; share < 0.85; share += 0.1)
            {
                double at = rail.Where(leading ? fromLeading + share * (90 - fromLeading) : fromTrailing - share * (fromTrailing - 90), atLeading, atTrailing);
                double heading = rail.Heading(at);
                var r = rail.At(at);
                foreach (double off in (ReadOnlySpan<double>)[0.14, 0.17, 0.2, 0.23])
                    for (double turn = -40; turn <= 40; turn += 10)
                    {
                        var (sin, cos) = Math.SinCos(Radians(heading + 90 + turn));
                        // The side of the core runs along the rim; the band's line arrives half turned (the parabola of RimCut).
                        double band = heading - 90 + Degrees(Math.Atan(2 * Math.Tan(Radians(turn))));
                        places.Add((at, (r.X + off * near * sin, r.Y + off * near * cos), leading ? heading + 180 : heading, band));
                    }
            }
            return places;
        }
        static double Apart(double a, double b)
        {
            double x = Math.Abs(a - b) % 360;
            return x > 180 ? 360 - x : x;
        }
        static double Widest(double back, double band, double along)
        {
            double one = Apart(back, band), two = Apart(band, along);
            return Math.Max(one, Math.Max(two, 360 - one - two));
        }
        double best = double.MaxValue;
        ((double, (double, double)) Leading, (double, (double, double)) Trailing) chosen = default;
        var trailingPlaces = Places(false);
        foreach (var l in Places(true))
            foreach (var t in trailingPlaces)
            {
                if (t.Core.X - l.Core.X < 0.4 * near) continue;
                double tip = Degrees(Math.Atan2(t.Core.X - l.Core.X, t.Core.Y - l.Core.Y));
                double widest = Math.Max(Widest(l.Back, l.Band, tip), Widest(t.Back, t.Band, tip + 180));
                if (widest < best - 1e-9) (best, chosen) = (widest, ((l.At, l.Core), (t.At, t.Core)));
            }
        return best < double.MaxValue ? chosen : throw ClosingTipMesh.Refused("the outline of this tip has no room for the corners of its surface blocks");
    }

    /// <summary>Where the cuts stand along the rim: small cells at the two ends of the tip face, growing to <paramref name="Largest"/> along the sides.</summary>
    /// <param name="ToLeading">From the leading corner inboard to each cut of that side (mm); <paramref name="ToTrailing"/> the same for the other.</param>
    private sealed record RimSpacing(double[] Arc, int Side, int Chordwise, double[] ToLeading, double[] ToTrailing)
    {
        public static RimSpacing Of(Rail rail, double leading, double trailing, double largest, double firstCell)
        {
            double TipSize(double s) => Math.Min(TipCell, FaceEndCell + Growth * Math.Min(Math.Abs(s - rail.FaceStart), Math.Abs(s - rail.FaceEnd)));
            const int Fine = 4000;
            var sum = new double[Fine + 1];
            for (int k = 1; k <= Fine; k++) sum[k] = sum[k - 1] + (trailing - leading) / Fine / TipSize(leading + (trailing - leading) * (k - 0.5) / Fine);
            int chordwise = Math.Max(LeastTipCells, (int)Math.Ceiling(sum[Fine]));
            double leadingCell = TipSize(leading) * sum[Fine] / chordwise, trailingCell = TipSize(trailing) * sum[Fine] / chordwise;
            // Spacing cell + growth x distance, held at the largest; the cells of a side share the integral.
            double Cells(double length, double cell) => Math.Log(largest / cell) / Growth + (length - (largest - cell) / Growth) / largest;
            double cellsOut = Math.Ceiling(Math.Max(Cells(leading, leadingCell), Cells(rail.Length - trailing, trailingCell)));
            // The cells of the wall layers alone, before the first list of that many: the blocks round them hold more, and are counted when they are made.
            ClosingTipWork.RequireRoom(ClosingTipMesh.NodesACell * ((2 * cellsOut + chordwise) * AcrossRim + 2 * chordwise * cellsOut) * ClosingTipLayers.Levels(firstCell), firstCell);
            int side = (int)cellsOut;
            double[] Places(double length, double cell)
            {
                double knee = (largest - cell) / Growth, atKnee = Math.Log(largest / cell) / Growth, all = atKnee + (length - knee) / largest;
                return [.. Enumerable.Range(0, side + 1).Select(k =>
                {
                    double v = all * k / side;
                    return v < atKnee ? cell * (Math.Exp(Growth * v) - 1) / Growth : knee + (v - atKnee) * largest;
                })];
            }
            double[] toLeading = Places(leading, leadingCell), toTrailing = Places(rail.Length - trailing, trailingCell);
            int cuts = CutsOf(side, chordwise);
            var arc = new double[cuts + 1];
            for (int k = 0; k <= side; k++)
            {
                arc[k] = leading - toLeading[side - k];
                arc[cuts - k] = trailing + toTrailing[side - k];
            }
            for (int k = 1; k < chordwise; k++)
            {
                double want = sum[Fine] * k / chordwise;
                int at = Array.BinarySearch(sum, want);
                if (at < 0) at = ~at;
                arc[side + k] = leading + (trailing - leading) * (at - 1 + (want - sum[at - 1]) / (sum[at] - sum[at - 1])) / Fine;
            }
            Ease(arc, 6);
            return new RimSpacing(arc, side, chordwise, toLeading, toTrailing);
        }
    }

    /// <summary>The core's outline in the chart: off the rails by a share of the chord along the inward normal, easing into the two corners over 12 mm.</summary>
    private static (double X, double Y)[] CoreOutline(ClosingTipWing wing, RimSpacing spacing, (double X, double Y)[] rim, (double X, double Y)[] inward,
        (double X, double Y) leading, (double X, double Y) trailing)
    {
        int side = spacing.Side, chordwise = spacing.Chordwise, cuts = CutsOf(side, chordwise);
        var inner = new (double X, double Y)[cuts + 1];
        void Offset(int i, (double X, double Y) corner, (double X, double Y) cornerRim, double along)
        {
            var (nx, ny) = inward[i];
            double d = (i <= side ? 0.2 : 0.12) * wing.Chord(rim[i].Y), f = SmoothStep(along / 12.0);
            double x = f * d * nx + (1 - f) * (corner.X - cornerRim.X), y = f * d * ny + (1 - f) * (corner.Y - cornerRim.Y);
            inner[i] = (rim[i].X + x, i == 0 || i == cuts ? 0 : rim[i].Y + y);
        }
        for (int k = 0; k <= side; k++)
        {
            Offset(k, leading, rim[side], spacing.ToLeading[side - k]);
            Offset(cuts - k, trailing, rim[side + chordwise], spacing.ToTrailing[side - k]);
        }
        for (int k = 0; k <= chordwise; k++)
        {
            double f = 0.5 * k / chordwise + 0.5 * (spacing.Arc[side + k] - spacing.Arc[side]) / (spacing.Arc[side + chordwise] - spacing.Arc[side]);
            inner[side + k] = (leading.X + f * (trailing.X - leading.X), leading.Y + f * (trailing.Y - leading.Y));
        }
        return inner;
    }

    /// <summary>
    /// Beside a corner of the core the band round the tip is short for its cells, and ends finer than the core's first rows are far apart. Those rows
    /// are drawn toward the corner along the core's own side, and let go over the next sixty: a step of 2.6 to 1 stood there inside the wall layers.
    /// </summary>
    /// <param name="corner">The cut at the corner; <paramref name="inland"/>: the step of the cuts that run from it along the side.</param>
    private static void DrawRowsToCorner(ClosingTipWing wing, (double X, double Y)[] inner, (double X, double Y)[] rim, (double X, double Y)[] inward, int side, int corner, int inland)
    {
        int beside = corner - inland;
        double row = Hypotenuse(inner[corner + inland].X - inner[corner].X, inner[corner + inland].Y - inner[corner].Y);
        double[] band = RimCut.Of(wing, rim[beside], inward[beside], inner[beside], row).Nodes;
        double share = 1 - 0.5 * (band[AcrossRim] - band[AcrossRim - 1] + band[1] - band[0]) / row;
        if (share <= 0) return;
        (double X, double Y)[] line = [.. Enumerable.Range(0, side + 1).Select(j => inner[corner + inland * j])];
        var way = new double[side + 1];
        for (int j = 1; j <= side; j++) way[j] = way[j - 1] + Hypotenuse(line[j].X - line[j - 1].X, line[j].Y - line[j - 1].Y);
        double drawn = 0;
        for (int j = 1; j < side; j++)
        {
            drawn += (way[j] - way[j - 1]) * share * Math.Exp(-(j - 1) / 6.0);
            double want = way[j] - drawn * (1 - SmoothStep((j - 20) / 60.0));
            int at = Array.BinarySearch(way, want);
            if (at < 0) at = ~at;
            if (at == 0) throw ClosingTipMesh.Refused("the rows of its surface mesh cross at a corner of the tip");
            double f = (want - way[at - 1]) / (way[at] - way[at - 1]);
            inner[corner + inland * j] = (line[at - 1].X + f * (line[at].X - line[at - 1].X), line[at - 1].Y + f * (line[at].Y - line[at - 1].Y));
        }
    }

    /// <summary>The cuts of the band. Each spaces its own nodes; the spacings are then eased along the rim, so that neighbouring cuts agree.</summary>
    private static RimCut[] BandCuts(ClosingTipWing wing, (double X, double Y)[] rim, (double X, double Y)[] inward, (double X, double Y)[] inner,
        (double X, double Y)[,] core, int side, int chordwise, ClosingTipWork work)
    {
        int cuts = CutsOf(side, chordwise);
        double Step((double X, double Y) a, (double X, double Y) b) => Hypotenuse(a.X - b.X, a.Y - b.Y);
        // The size of the core's cells beside each cut, which its last cells are to meet.
        double[] end = [.. Enumerable.Range(0, cuts + 1).Select(i =>
            i <= side ? Step(core[1, i], core[0, i])
            : i >= side + chordwise ? Step(core[1, cuts - i], core[0, cuts - i])
            : Step(core[i - side, side], core[i - side, side - 1]))];
        Ease(end, 6);
        var lines = new RimCut[cuts + 1];
        work.Each(cuts + 1, i => lines[i] = RimCut.Of(wing, rim[i], inward[i], inner[i], end[i]), ClosingTipWork.Cuts);
        // Eased in mm from the rim, so that a change of a cut's length does not slide the nodes round the edge; what is then missing or over at the
        // cut's two ends is spread with the square of the distance from the edge.
        double[] Eased(int k)
        {
            double[] along = [.. lines.Select(l => l.Nodes[k])];
            Ease(along, EasePasses);
            return along;
        }
        double[][] eased = [.. Enumerable.Range(0, AcrossRim + 1).Select(Eased)];
        for (int i = 0; i <= cuts; i++)
            for (int k = 1; k < AcrossRim; k++)
            {
                double v = eased[k][i];
                int to = v < 0 ? 0 : AcrossRim;
                lines[i].Nodes[k] = v + (lines[i].Nodes[to] - eased[to][i]) * Square(v / eased[to][i]);
            }
        return lines;
    }

    /// <summary>The lower edge of the tip face is as good as sharp: one grid line is held on it along the face, and let go over ten cuts beyond.</summary>
    private static void HoldLowerFaceEdge(RimCut[] lines, (double X, double Y)[] rim, double half)
    {
        int first = Array.FindIndex(rim, p => p.Y > half - 1e-6), last = Array.FindLastIndex(rim, p => p.Y > half - 1e-6);
        const int Held = AcrossRim / 2 - HalfRim;
        for (int i = 0; i < lines.Length; i++)
        {
            double hold = 1 - SmoothStep((Math.Max(first - i, i - last) - 1) / 10.0);
            if (hold <= 0) continue;
            double[] nodes = lines[i].Nodes;
            double shift = hold * (lines[i].LowerEdge - nodes[Held]);
            for (int k = 1; k < AcrossRim; k++) nodes[k] += shift * Math.Exp(-Square((k - Held) / (double)HoldCells));
            for (int k = 1; k <= AcrossRim; k++)
                if (!(nodes[k] > nodes[k - 1])) throw ClosingTipMesh.Refused("its surface mesh folds at the lower edge of the tip face");
        }
    }

    /// <summary>A few passes that set every value but the two ends to a quarter, a half and a quarter of itself and its neighbours.</summary>
    public static void Ease(double[] values, int passes)
    {
        var old = new double[values.Length];
        for (int pass = 0; pass < passes; pass++)
        {
            values.CopyTo(old, 0);
            for (int i = 1; i < values.Length - 1; i++) values[i] = 0.25 * old[i - 1] + 0.5 * old[i] + 0.25 * old[i + 1];
        }
    }

    /// <summary>
    /// Angles in the order of operations of the mesh that was solved: <see cref="PlacementRule.RadiansPerDegree"/> differs in the last digit, and its
    /// nodes would move by it. These two are the only conversions of this mesher.
    /// </summary>
    public static double Degrees(double radians) => radians * 180 / Math.PI;

    public static double Radians(double degrees) => degrees * Math.PI / 180;

    public static double Square(double v) => v * v;

    public static double Hypotenuse(double a, double b) => Math.Sqrt(a * a + b * b);

    public static double SmoothStep(double v)
    {
        v = Math.Clamp(v, 0, 1);
        return v * v * (3 - 2 * v);
    }

    /// <summary>
    /// One cut from the core's edge on the lower face, over the rim, to its edge on the upper face: the line, its length at each sample, and its
    /// nodes, in mm from the rim. Their cells follow the turn of the surface (at most <see cref="RimTurn"/> a cell, above a floor) and grow away from it.
    /// <paramref name="LowerEdge"/>: where the surface has made a quarter of its turn, which on the tip face is the face's lower edge.
    /// </summary>
    private sealed record RimCut(MeshVector[] Line, double[] Arc, double[] Nodes, double LowerEdge)
    {
        private const int Samples = 3000, FaceSamples = 200;
        private const double Radius = ClosingTipMesh.EdgeRadiusMm;

        /// <summary>The point of the line at a length from its lower end.</summary>
        public MeshVector At(double v)
        {
            int at = Array.BinarySearch(Arc, v);
            if (at < 0) at = ~at;
            if (at <= 0) return Line[0];
            if (at >= Arc.Length) return Line[^1];
            return Line[at - 1] + (v - Arc[at - 1]) / (Arc[at] - Arc[at - 1]) * (Line[at] - Line[at - 1]);
        }

        /// <param name="end">The size of the core's cells, which the cut's last cells are to meet.</param>
        public static RimCut Of(ClosingTipWing wing, (double X, double Y) rim, (double X, double Y) inward, (double X, double Y) inner, double end)
        {
            var (line, rimPoint) = Trace(wing, rim, inward, inner);
            int count = line.Length;
            var arc = new double[count];
            var turn = new double[count];      // degrees that the line has turned up to each sample
            for (int k = 1; k < count; k++)
            {
                arc[k] = arc[k - 1] + (line[k] - line[k - 1]).Length;
                turn[k] = turn[k - 1];
                if (k == 1 || k == count - 1) continue;
                MeshVector a = (line[k] - line[k - 1]).Unit(), b = (line[k + 1] - line[k]).Unit();
                turn[k] += Degrees(Math.Atan2(a.Cross(b).Length, a.Dot(b)));
            }
            double floor = Math.PI * Radius * RimTurn / 180;
            var size = new double[count];
            for (int k = 0; k < count; k++)
                size[k] = Math.Clamp(Interpolate(turn, arc, turn[k] + 0.5 * RimTurn) - Interpolate(turn, arc, turn[k] - 0.5 * RimTurn), floor, Math.Max(floor, end));

            // Two grid lines are anchored where the surface has turned AnchorTurn from the rim: the corner lines of the outer blocks stand on them, all
            // the way round. The part between them takes its cells by the asked sizes. A part outside has a fixed count: where that is more than it
            // needs, its sizes grow more gently, so that it still ends on the core's own size; a band that was finer all along left a step of 4 to 1
            // beside the core, inside the wall layers.
            int centre = Enumerable.Range(0, count).MinBy(k => (line[k] - rimPoint).Length);
            double middle = arc[centre], from = Interpolate(turn, arc, turn[centre] - AnchorTurn), to = Interpolate(turn, arc, turn[centre] + AnchorTurn);
            double[] steep = CellsUpTo(arc, size, Growth);
            var nodes = new double[AcrossRim + 1];
            void Part(int first, int last, double start, double stop, bool gentle)
            {
                int cells = last - first;
                double Asked(double[] sums) => Interpolate(arc, sums, stop) - Interpolate(arc, sums, start);
                double[] sum = steep;
                if (gentle && Asked(steep) < cells)
                {
                    double low = 0.01, high = Growth;
                    for (int k = 0; k < 24; k++)
                    {
                        double growth = 0.5 * (low + high);
                        if (Asked(CellsUpTo(arc, size, growth)) > cells) low = growth;
                        else high = growth;
                    }
                    sum = CellsUpTo(arc, size, high);
                }
                double begin = Interpolate(arc, sum, start), asked = Asked(sum);
                for (int k = first; k <= last; k++) nodes[k] = Interpolate(sum, arc, begin + asked * (k - first) / cells) - middle;
            }
            const int Low = AcrossRim / 2 - HalfRim, High = AcrossRim / 2 + HalfRim;
            Part(0, Low, 0, from, gentle: true);
            Part(High, AcrossRim, to, arc[^1], gentle: true);
            Part(Low, High, from, to, gentle: false);
            Ease(nodes, 8);
            return new RimCut(line, arc, nodes, Interpolate(turn, arc, 0.25 * turn[^1]) - middle);
        }

        /// <summary>
        /// The samples of the cut from its lower end to its upper one, and the middle of the rim. In the chart the cut leaves the rim square to it and
        /// bends to the core's corner (a parabola).
        /// </summary>
        private static (MeshVector[] Line, MeshVector RimPoint) Trace(ClosingTipWing wing, (double X, double Y) rim, (double X, double Y) inward, (double X, double Y) inner)
        {
            var upper = new MeshVector[Samples + 1];
            var lower = new MeshVector[Samples + 1];
            double x = inner.X - rim.X, y = inner.Y - rim.Y, reach = 0.5 * Math.Max(0, x * inward.X + y * inward.Y);
            for (int k = 0; k <= Samples; k++)
            {
                double f = Square(k / (double)Samples), g = 2 * f * (1 - f) * reach;
                (upper[k], lower[k]) = wing.At(rim.X + g * inward.X + f * f * x, rim.Y + g * inward.Y + f * f * y);
            }
            const double Closed = 1e-6;
            if ((upper[0] - lower[0]).Length > Closed) RoundFace(lower, upper, inward);
            bool face = (upper[0] - lower[0]).Length > Closed;
            var line = new List<MeshVector>(2 * Samples + FaceSamples + 2);
            for (int k = Samples; k >= 0; k--) line.Add(lower[k]);
            if (face)
                for (int k = 1; k < FaceSamples; k++) line.Add(lower[0] + k / (double)FaceSamples * (upper[0] - lower[0]));
            for (int k = face ? 0 : 1; k <= Samples; k++) line.Add(upper[k]);
            // Samples nearer than this carry rounding, not shape.
            const double Least = 3e-4;
            var kept = new List<MeshVector>(line.Count) { line[0] };
            foreach (MeshVector v in line)
                if ((v - kept[^1]).Length > Least) kept.Add(v);
            kept[^1] = line[^1];
            return ([.. kept], 0.5 * (upper[0] + lower[0]));
        }

        /// <summary>The value at a place among keys that rise; the first or the last one beyond them.</summary>
        private static double Interpolate(double[] keys, double[] values, double at)
        {
            int k = Array.BinarySearch(keys, at);
            if (k < 0) k = ~k;
            if (k <= 0) return values[0];
            if (k >= keys.Length) return values[^1];
            double f = keys[k] > keys[k - 1] ? (at - keys[k - 1]) / (keys[k] - keys[k - 1]) : 0;
            return values[k - 1] + f * (values[k] - values[k - 1]);
        }

        /// <summary>The cells counted from the lower end, when their sizes may grow by this share of the way.</summary>
        private static double[] CellsUpTo(double[] arc, double[] size, double growth)
        {
            var own = (double[])size.Clone();
            for (int k = 1; k < own.Length; k++) own[k] = Math.Min(own[k], own[k - 1] + growth * (arc[k] - arc[k - 1]));
            for (int k = own.Length - 2; k >= 0; k--) own[k] = Math.Min(own[k], own[k + 1] + growth * (arc[k + 1] - arc[k]));
            var cells = new double[own.Length];
            for (int k = 1; k < own.Length; k++) cells[k] = cells[k - 1] + (arc[k] - arc[k - 1]) * 2 / (own[k] + own[k - 1]);
            return cells;
        }

        /// <summary>
        /// The edges of the flat tip face: where the upper or the lower surface meets the face in less than the radius, the edge becomes an arc of that
        /// radius that touches both. Material is cut here, at the most 0.41 of the radius deep. Where the face runs out and is too low for two arcs, the
        /// radius shrinks to what fits.
        /// </summary>
        private static void RoundFace(MeshVector[] lower, MeshVector[] upper, (double X, double Y) inward)
        {
            MeshVector rim = 0.5 * (lower[0] + upper[0]);
            (double U, double Z) Flat(MeshVector q) => (-(q.X - rim.X) * inward.X - (q.Y - rim.Y) * inward.Y, q.Z);
            // The twist shifts the two sides against each other along the face: a side keeps its own shift, or the arc would meet it with a jog.
            double Shift(MeshVector q) => -(q.X - rim.X) * inward.Y + (q.Y - rim.Y) * inward.X;
            MeshVector Lift(double u, double z, double shift) => new(rim.X - u * inward.X - shift * inward.Y, rim.Y - u * inward.Y + shift * inward.X, z);
            // A disc of the radius that touches the face from inside is let down (or up) until it rests on the side: the sample it rests on, and the
            // height of its centre. Sample 0: it rests on the face's own edge, so the side turns wide enough by itself.
            (int At, double Z) Touch(MeshVector[] side, double sign, double r)
            {
                int at = 0;
                double height = side[0].Z;
                for (int k = 1; k < side.Length; k++)
                {
                    var (u, z) = Flat(side[k]);
                    if (u < -2 * r) break;
                    double reach = z - sign * Math.Sqrt(Math.Max(0, r * r - Square(u + r)));
                    if (sign * (reach - height) < 0) (at, height) = (k, reach);
                }
                return (at, height);
            }
            void Round(MeshVector[] side, (int At, double Z) touch, double r)
            {
                if (touch.At <= 1) return;
                var (u, z) = Flat(side[touch.At]);
                double end = Math.Atan2(z - touch.Z, u + r), shift0 = Shift(side[0]), shift1 = Shift(side[touch.At]);
                for (int k = 0; k <= touch.At; k++)
                {
                    var (sin, cos) = Math.SinCos(end * k / touch.At);
                    side[k] = Lift(-r + r * cos, touch.Z + r * sin, shift0 + (shift1 - shift0) * k / touch.At);
                }
            }
            double fit = Radius;
            for (int pass = 0; pass < 12; pass++, fit *= 0.8)
            {
                var low = Touch(lower, -1, fit);
                var high = Touch(upper, 1, fit);
                if ((low.At > 1 ? low.Z : lower[0].Z) > (high.At > 1 ? high.Z : upper[0].Z)) continue;
                Round(lower, low, fit);
                Round(upper, high, fit);
                return;
            }
        }
    }
}
