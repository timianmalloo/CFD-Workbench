using static CfdWorkbench.Core.CfdRun.ClosingTipSurface;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The whole mesh as hexahedra (mm): the shell of wall layers, and round it the top blocks (above and below the wing), the slab in the wing's plane
/// with the wake, and the corner blocks between them. Every block is a sheet of quads carried along a third direction, so no line ends inside the
/// volume. Each cut across the rim is meshed in its own upright sheet: a plan curve that leaves the rim square to it and bends to its place on the far
/// field, and the height.
/// </summary>
internal sealed class ClosingTipVolume
{
    private const double Growth = 1.2;
    /// <summary>
    /// The first cells round the shell take their height from its last layer, read at one node of the upper face: so many cells in from the core's front
    /// corner at the root, along the chord and along the span. There the wall is smooth and far from the rim, so the layer has its plain height; the
    /// core has never fewer than 20 cells along the span and 50 along the chord. They are a little higher than that layer, by less than its growth of
    /// 1.18: the gate counts this step too, and its limit is 1.2.
    /// </summary>
    private const int ProbeCells = 9;
    private const double ProbeStep = 1.1;
    /// <summary>The way over which a cut turns from square to the rim to its place on the far field (mm).</summary>
    private const double Bend = 60;
    /// <summary>What the slab's half thickness gains for each length, what the first cells of a corner block widen, and how the top block's side leans out.</summary>
    private const double SlabSlope = 0.012, CornerSlope = 0.001, TopSlope = 0.2;
    /// <summary>The ways over which a line takes the slope of its block: from the slab's front, and up the top block's side (mm).</summary>
    private const double TurnLength = 12, WallTurnLength = 3;
    /// <summary>Passes that ease the cuts' directions and turns along the rim: a jump between two cuts would stay in every front.</summary>
    private const int HeadingPasses = 120, TurnPasses = 200;
    /// <summary>The radius of the far field's upright edges (mm); on a small wing at most this share of its sides.</summary>
    private const double FarCorner = 900, MostFarCorner = 0.4;
    private const int Middle = AcrossRim / 2, SlabLow = Middle - HalfRim, SlabHigh = Middle + HalfRim, SlabLines = SlabHigh - SlabLow + 1;

    private readonly ClosingTipSurface surface;
    private readonly MeshVector[] front;
    private readonly int levels, up, outward;      // cells through the shell, up a top block, and outward from the rim
    private readonly double first;                 // the height of the first cell round the shell
    private readonly double top, bottom, middle;   // heights of the far field, and of the middle of the wing
    private readonly int[] upperColumn, lowerColumn;   // the number of a wall node among those of its top block, or -1
    private readonly List<int> upperNodes = [], lowerNodes = [];
    private readonly int upperAt, lowerAt, slabAt, upperCornerAt, lowerCornerAt;
    private readonly MeshVector[][] upperSide, lowerSide;  // the lines up the side of each top block, one for each cut
    private readonly ClosingTipWork work;

    /// <summary>The nodes, and eight of them for each cell: its base quad, then the quad over it.</summary>
    public MeshVector[] Points { get; }

    public int[] Cells { get; private set; } = [];

    /// <summary>The first cells, in the order of the wall's quads, stand on the wall with their base.</summary>
    public int WallQuads => surface.Quads.Length;

    /// <summary>The faces on the far field: the outer ends of every block that reaches it.</summary>
    public int FarFaces { get; private set; }

    public static ClosingTipVolume Build(ClosingTipWing wing, ClosingTipSurface surface, MeshVector[][] fronts, DomainExtents domain, double wakeAngleDegrees, double firstCell, ClosingTipWork work)
    {
        var volume = new ClosingTipVolume(wing, surface, fronts, domain, firstCell, work, out var far);
        volume.PlaceRoundTheRim(far);
        volume.PlaceTop(true);
        volume.PlaceTop(false);
        volume.LiftWake(wakeAngleDegrees);
        volume.NumberCells();
        return volume;
    }

    private ClosingTipVolume(ClosingTipWing wing, ClosingTipSurface surface, MeshVector[][] fronts, DomainExtents domain, double firstCell, ClosingTipWork work, out (double X, double Y)[] far)
    {
        (this.surface, this.work, front, levels) = (surface, work, fronts[^1], fronts.Length - 1);
        work.Look();
        int probe = surface.Core(true, ProbeCells, ProbeCells), nodes = surface.Points.Length, cuts = surface.Cuts;
        first = ProbeStep * (front[probe] - fronts[^2][probe]).Length;
        double chord = wing.Chord(0), x0 = surface.Points.Min(p => p.X) - domain.UpstreamChords * chord, aft = surface.Points.Max(p => p.X);
        double x1 = aft + domain.DownstreamChords * chord, span = wing.Half * (1 + domain.LateralHalfSpans);
        middle = 0.5 * (surface.Points.Min(p => p.Z) + surface.Points.Max(p => p.Z));
        top = middle + domain.VerticalChords * chord;
        bottom = middle - domain.VerticalChords * chord;
        double cellsOut = CellsFor(first, x1 - aft), cellsUp = CellsFor(first, domain.VerticalChords * chord), wall = surface.Quads.Length;
        if (cellsOut < 1 || cellsUp < 1) throw ClosingTipMesh.Refused("the water round it is no larger than its wall layers");
        ClosingTipWork.RequireRoom(ClosingTipMesh.NodesACell * (wall * (levels + cellsUp) + cuts * cellsOut * (SlabLines - 1 + 2 * cellsUp)), firstCell);
        (outward, up) = ((int)cellsOut, (int)cellsUp);
        far = FarTargets(x0, x1, span);

        upperColumn = new int[nodes];
        lowerColumn = new int[nodes];
        Array.Fill(upperColumn, -1);
        Array.Fill(lowerColumn, -1);
        static void Add(int node, int[] column, List<int> list)
        {
            if (column[node] >= 0) return;
            column[node] = list.Count;
            list.Add(node);
        }
        for (int i = 0; i <= cuts; i++)
        {
            for (int k = SlabHigh; k <= AcrossRim; k++) Add(surface.Band(i, k), upperColumn, upperNodes);
            for (int k = 0; k <= SlabLow; k++) Add(surface.Band(i, k), lowerColumn, lowerNodes);
        }
        for (int a = 0; a <= surface.Chordwise; a++)
            for (int b = 0; b <= surface.Side; b++)
            {
                Add(surface.Core(true, a, b), upperColumn, upperNodes);
                Add(surface.Core(false, a, b), lowerColumn, lowerNodes);
            }
        upperAt = nodes * (levels + 1);
        lowerAt = upperAt + upperNodes.Count * up;
        slabAt = lowerAt + lowerNodes.Count * up;
        upperCornerAt = slabAt + (cuts + 1) * SlabLines * outward;
        lowerCornerAt = upperCornerAt + (cuts + 1) * up * outward;
        Points = new MeshVector[lowerCornerAt + (cuts + 1) * up * outward];
        for (int l = 0; l <= levels; l++) fronts[l].CopyTo(Points, l * nodes);
        (upperSide, lowerSide) = (new MeshVector[cuts + 1][], new MeshVector[cuts + 1][]);
    }

    /// <summary>A node over a wall node in its top block, and one of a cut in the slab and in a corner block; a border belongs to the block before.</summary>
    private int TopNode(bool upper, int node, int j) =>
        j == 0 ? levels * surface.Points.Length + node : upper ? upperAt + upperColumn[node] * up + j - 1 : lowerAt + lowerColumn[node] * up + j - 1;

    private int SlabNode(int cut, int line, int r) =>
        r == 0 ? levels * surface.Points.Length + surface.Band(cut, line) : slabAt + (cut * SlabLines + line - SlabLow) * outward + r - 1;

    private int CornerNode(bool upper, int cut, int j, int r) =>
        j == 0 ? SlabNode(cut, upper ? SlabHigh : SlabLow, r)
        : r == 0 ? TopNode(upper, surface.Band(cut, upper ? SlabHigh : SlabLow), j)
        : (upper ? upperCornerAt : lowerCornerAt) + (cut * up + j - 1) * outward + r - 1;

    /// <summary>The slab, the sides of the top blocks and the corner blocks, cut by cut.</summary>
    private void PlaceRoundTheRim((double X, double Y)[] far)
    {
        int cuts = surface.Cuts;
        double[] headings = Headings();
        var directions = headings.Select(h => { var (sin, cos) = Math.SinCos(h); return (X: sin, Y: cos); }).ToArray();
        // The turn of the front's normal out of the wing's plane at a line of the band, degrees.
        double Turn(int i, int k)
        {
            MeshVector t = front[surface.Band(i, k + 1)] - front[surface.Band(i, k - 1)];
            double run = t.X * directions[i].X + t.Y * directions[i].Y;
            return Degrees(Math.Atan2(-run, t.Z));
        }
        double[] upperTurn = [.. Enumerable.Range(0, cuts + 1).Select(i => Turn(i, SlabHigh))], lowerTurn = [.. Enumerable.Range(0, cuts + 1).Select(i => -Turn(i, SlabLow))];
        Ease(upperTurn, TurnPasses);
        Ease(lowerTurn, TurnPasses);

        // Where a line of this cut is in plan, so far from the front; it runs to the distance of the far target.
        (double X, double Y) Plan(MeshVector p, int i, double way)
        {
            double x = far[i].X - p.X, y = far[i].Y - p.Y, length = Hypotenuse(x, y), bend = Math.Min(Bend, 0.8 * length), u = Math.Clamp(way / bend, 0, 1), f = u * u * (3 - 2 * u);
            // The direction turns; it does not shorten (a blend of the two directions put a dent in every front beside the tip).
            double from = Math.Atan2(directions[i].Y, directions[i].X), turn = Math.Atan2(y, x) - from;
            turn -= 2 * Math.PI * Math.Round(turn / (2 * Math.PI));
            var (sin, cos) = Math.SinCos(from + f * turn);
            return (p.X + way * cos, p.Y + way * sin);
        }
        double ToFar(MeshVector p, int i) => Hypotenuse(far[i].X - p.X, far[i].Y - p.Y);

        work.Each(cuts + 1, i =>
        {
            bool root = i == 0 || i == cuts;
            double full = ToFar(front[surface.Band(i, Middle)], i);
            double[] ways = Graded(first, full, outward);
            // The slab's lines leave within what the corner line allows, and turn to the plane.
            var slab = new (double Way, double Z)[SlabLines, outward + 1];
            for (int k = SlabLow; k <= SlabHigh; k++)
            {
                double turn = Turn(i, k), edge = k >= Middle ? upperTurn[i] : lowerTurn[i], start = edge > 1 ? turn * Math.Max(0, edge - 30) / edge : 0;
                double end = Degrees(Math.Atan(SlabSlope * (k - Middle) / HalfRim));
                MeshVector p = front[surface.Band(i, k)];
                double scale = ToFar(p, i) / ways[outward], z = 0;
                for (int r = 1; r <= outward; r++)
                {
                    z += Rise(ways[r - 1], ways[r], start, end, TurnLength);
                    double way = ways[r] * (1 + (scale - 1) * ways[r] / full);
                    slab[k - SlabLow, r] = (way, z);
                    var (x, y) = Plan(p, i, way);
                    Points[SlabNode(i, k, r)] = new(x, root ? 0 : y, p.Z + z);
                }
            }
            foreach (bool upper in (ReadOnlySpan<bool>)[true, false])
            {
                int line = upper ? SlabHigh : SlabLow;
                double sign = upper ? 1 : -1, edge = upper ? upperTurn[i] : lowerTurn[i];
                MeshVector c = front[surface.Band(i, line)];
                double height = upper ? top - c.Z : c.Z - bottom, own = ToFar(c, i), upright = 90 - Degrees(Math.Atan(TopSlope));
                double[] heights = Graded(first, height, up);
                var ways2 = new double[up + 1];      // how far the top block's side leans out at each height
                var side = new MeshVector[up + 1];
                side[0] = c;
                for (int j = 1; j <= up; j++)
                {
                    ways2[j] = ways2[j - 1] - Rise(heights[j - 1], heights[j], Math.Min(120, edge + 30) - 90, upright - 90, WallTurnLength);
                    var (x, y) = Plan(c, i, ways2[j]);
                    side[j] = Points[TopNode(upper, surface.Band(i, line), j)] = new(x, root ? 0 : y, c.Z + sign * heights[j]);
                }
                (upper ? upperSide : lowerSide)[i] = side;
                double[][] across = [.. Enumerable.Range(1, up).Select(j => Graded(first + CornerSlope * heights[j], own - ways2[j], outward))];
                for (int r = 1; r <= outward; r++)
                {
                    var (way, rise) = slab[line - SlabLow, r];
                    double foot = sign * rise;
                    double[] over = Graded(first + CornerSlope * way, height - foot, up);
                    for (int j = 1; j <= up; j++)
                    {
                        var (x, y) = Plan(c, i, r == outward ? own : ways2[j] + across[j - 1][r]);
                        Points[CornerNode(upper, i, j, r)] = new(x, root ? 0 : y, c.Z + sign * (j == up ? height : foot + over[j]));
                    }
                }
            }
        }, ClosingTipWork.Cuts);
    }

    /// <summary>The direction in plan in which each cut leaves the rim, as an angle from +y: -90 degrees at the root's leading edge to 90 at its trailing edge.</summary>
    private double[] Headings()
    {
        int cuts = surface.Cuts;
        double[] headings = [.. Enumerable.Range(0, cuts + 1).Select(i =>
        {
            if (i == 0) return Math.Atan2(-1, 0);
            if (i == cuts) return Math.Atan2(1, 0);
            MeshVector a = front[surface.Band(i - 1, Middle)], b = front[surface.Band(i + 1, Middle)];
            double x = b.X - a.X, y = b.Y - a.Y, length = Hypotenuse(x, y);
            return Math.Atan2(-y / length, x / length);
        })];
        Ease(headings, HeadingPasses);
        return headings;
    }

    /// <summary>A top block: every line rises with its share of the height, from its node on the front to its place on the far field's top or bottom.</summary>
    private void PlaceTop(bool upper)
    {
        work.Look();
        int corner = upper ? SlabHigh : SlabLow, last = upper ? AcrossRim : 0;
        double sign = upper ? 1 : -1;
        var plan = TopPlan(upper);
        // For a node of the band: its cut, and its share of the way from the corner line to the core, on the front and at the top.
        var nearest = new (int Cut, double Share, double TopShare)[front.Length];
        Array.Fill(nearest, (-1, 0, 0));
        for (int i = 0; i <= surface.Cuts; i++)
            for (int k = Math.Min(corner, last); k <= Math.Max(corner, last); k++)
            {
                int id = surface.Band(i, k), from = surface.Band(i, corner), to = surface.Band(i, last);
                nearest[id] = (i, (front[id] - front[from]).Length / (front[to] - front[from]).Length,
                    Hypotenuse(plan[id].X - plan[from].X, plan[id].Y - plan[from].Y) / Hypotenuse(plan[to].X - plan[from].X, plan[to].Y - plan[from].Y));
            }
        var nodes = upper ? upperNodes : lowerNodes;
        work.Each(nodes.Count, n =>
        {
            int id = nodes[n];
            var (cut, share, topShare) = nearest[id];
            if (cut >= 0 && share == 0) return;       // the side itself
            MeshVector p = front[id];
            double height = upper ? top - p.Z : p.Z - bottom;
            var line = (upper ? upperSide : lowerSide)[cut < 0 ? surface.Side : cut];
            double lineHeight = Math.Abs(line[up].Z - line[0].Z);
            for (int j = 1; j <= up; j++)
            {
                double f = Math.Abs(line[j].Z - line[0].Z) / lineHeight;
                double x = p.X + f * (plan[id].X - p.X), y = p.Y + f * (plan[id].Y - p.Y);
                double keep = cut < 0 ? 0 : Square(1 - Math.Clamp(share + f * (topShare - share), 0, 1));
                if (keep > 0)
                {
                    x += keep * (line[j].X - (line[0].X + f * (line[up].X - line[0].X)));
                    y += keep * (line[j].Y - (line[0].Y + f * (line[up].Y - line[0].Y)));
                }
                Points[TopNode(upper, id, j)] = new(x, surface.Root[id] ? 0 : y, p.Z + sign * f * height);
            }
        }, ClosingTipWork.Part / up + 1);
    }

    /// <summary>Where the nodes of a top block end in plan: its outline is each cut's own curve; the band and the core are spread inside it.</summary>
    private (double X, double Y)[] TopPlan(bool upper)
    {
        int cuts = surface.Cuts, side = surface.Side, chordwise = surface.Chordwise, corner = upper ? SlabHigh : SlabLow, direction = upper ? 1 : -1;
        const int Lines = AcrossRim - SlabHigh;
        (double X, double Y)[] outline = [.. (upper ? upperSide : lowerSide).Select(line => (line[up].X, line[up].Y))];
        double centreX = 0.5 * (outline[0].X + outline[cuts].X), half = 0.5 * (outline[cuts].X - outline[0].X), inboard = outline.Max(p => p.Y) - 0.55 * half;
        double tipX = 0.5 * (outline[side].X + outline[side + chordwise].X);
        var inner = new (double X, double Y)[cuts + 1];
        for (int b = 0; b <= side; b++)
        {
            double leading = outline[b].Y / outline[side].Y, trailing = outline[cuts - b].Y / outline[side + chordwise].Y;
            double y = 0.5 * (leading + trailing) * inboard, x = centreX + SmoothStep(0.5 * (leading + trailing)) * (tipX - centreX);
            inner[b] = (x - 0.42 * half, y);
            inner[cuts - b] = (x + 0.42 * half, y);
        }
        for (int a = 0; a <= chordwise; a++)
        {
            double f = a / (double)chordwise;
            inner[side + a] = (inner[side].X + f * (inner[side + chordwise].X - inner[side].X), inboard);
        }
        var plan = new (double X, double Y)[front.Length];
        for (int i = 0; i <= cuts; i++)
        {
            double length = Hypotenuse(inner[i].X - outline[i].X, inner[i].Y - outline[i].Y);
            double[] ways = Graded(first + CornerSlope * (upper ? top - middle : middle - bottom), length, Lines);
            for (int k = 0; k <= Lines; k++)
            {
                double f = ways[k] / length;
                plan[surface.Band(i, corner + direction * k)] = (outline[i].X + f * (inner[i].X - outline[i].X), outline[i].Y + f * (inner[i].Y - outline[i].Y));
            }
        }
        for (int a = 1; a < chordwise; a++)
            for (int b = 0; b < side; b++)
            {
                double f = a / (double)chordwise;
                var (p, q) = (inner[b], inner[cuts - b]);
                plan[surface.Core(upper, a, b)] = (p.X + f * (q.X - p.X), p.Y + f * (q.Y - p.Y));
            }
        Spread(plan, upper ? upperNodes : lowerNodes, upper ? upperColumn : lowerColumn, corner);
        return plan;
    }

    /// <summary>
    /// Every node to the mean of its neighbours, with the outline held and the root's nodes kept on the symmetry plane: inside a convex outline this
    /// has one solution and it does not fold (Tutte). Node by node in one order, so that the answer is the same on every run.
    /// </summary>
    private void Spread((double X, double Y)[] plan, List<int> nodes, int[] column, int outline)
    {
        const double Over = 1.97, Settled = 1e-4;
        const int Passes = 4000;
        var beside = Neighbours(surface.Quads.Where(q => q.All(k => column[k] >= 0)), plan.Length);
        int band = (surface.Cuts + 1) * (AcrossRim + 1);
        int[] free = [.. nodes.Where(k => k >= band || k % (AcrossRim + 1) != outline)];
        for (int pass = 0; pass < Passes; pass++)
        {
            work.Look();
            double most = 0;
            foreach (int id in free)
            {
                bool root = surface.Root[id];
                double x = 0, y = 0, all = 0;
                foreach (int k in beside[id])
                {
                    double weight = root && !surface.Root[k] ? 2 : 1;      // its mirror image counts too
                    x += weight * plan[k].X;
                    y += plan[k].Y;
                    all += weight;
                }
                double dx = x / all - plan[id].X, dy = root ? 0 : y / all - plan[id].Y;
                plan[id] = (plan[id].X + Over * dx, plan[id].Y + Over * dy);
                most = Math.Max(most, Math.Abs(dx) + Math.Abs(dy));
            }
            if (most < Settled) return;
        }
        throw ClosingTipMesh.Refused("the lines above this tip do not settle into an even spacing");
    }

    /// <summary>The wake's angle: everything behind the wing is lifted along the flow, fading to nothing at the top and the bottom.</summary>
    private void LiftWake(double degrees)
    {
        const double Soft = 0.15;
        double slope = Math.Tan(Radians(degrees)), start = front.Max(p => p.X) + 0.5;
        work.Each(Points.Length - upperAt, k =>
        {
            int id = upperAt + k;
            MeshVector p = Points[id];
            double run = p.X - start;
            if (run <= 0) return;
            double rise = slope * (run - TurnLength * (1 - Math.Exp(-run / TurnLength))), u = Math.Min(1, Math.Abs(p.Z - middle) / (top - middle));
            // Full at the wing's height, nothing at the top and the bottom, and no kink between: one at mid height bent the thin wake cells.
            double room = 1 - (Hypotenuse(u, Soft) - Soft) / (Hypotenuse(1, Soft) - Soft);
            Points[id] = p with { Z = p.Z + rise * room };
        });
    }

    private void NumberCells()
    {
        int nodes = surface.Points.Length, cuts = surface.Cuts;
        // The wall quads under the two top blocks, in their order; the slab stands on the others.
        (int[] Quad, bool Upper)[] footings = [.. surface.Quads.Select(q => (Quad: q, Upper: q.All(k => upperColumn[k] >= 0))).Where(f => f.Upper || f.Quad.All(k => lowerColumn[k] >= 0))];
        FarFaces = footings.Length + cuts * (SlabLines - 1 + 2 * up + 2 * outward);
        Cells = new int[8 * (surface.Quads.Length * levels + footings.Length * up + cuts * outward * (SlabLines - 1 + 2 * up))];
        int at = 0;
        void Add(ReadOnlySpan<int> corners)
        {
            corners.CopyTo(Cells.AsSpan(at));
            at += corners.Length;
        }
        for (int l = 0; l < levels; l++)
        {
            work.Look();
            foreach (int[] q in surface.Quads)
            {
                int low = l * nodes, high = (l + 1) * nodes;
                Add([low + q[0], low + q[1], low + q[2], low + q[3], high + q[0], high + q[1], high + q[2], high + q[3]]);
            }
        }
        for (int j = 0; j < up; j++)
        {
            work.Look();
            foreach (var (q, upper) in footings)
            {
                int Node(int e, int level) => TopNode(upper, q[e], level);
                Add([Node(0, j), Node(1, j), Node(2, j), Node(3, j), Node(0, j + 1), Node(1, j + 1), Node(2, j + 1), Node(3, j + 1)]);
            }
        }
        for (int r = 0; r < outward; r++)
        {
            work.Look();
            for (int i = 0; i < cuts; i++)
            {
                for (int k = SlabLow; k < SlabHigh; k++)
                    Add([SlabNode(i, k, r), SlabNode(i, k + 1, r), SlabNode(i + 1, k + 1, r), SlabNode(i + 1, k, r),
                        SlabNode(i, k, r + 1), SlabNode(i, k + 1, r + 1), SlabNode(i + 1, k + 1, r + 1), SlabNode(i + 1, k, r + 1)]);
                for (int j = 0; j < up; j++)
                {
                    // Upward on both sides: below the wing the higher quad corner has the lower j.
                    foreach (var (upper, low, high) in (ReadOnlySpan<(bool, int, int)>)[(true, j, j + 1), (false, j + 1, j)])
                        Add([CornerNode(upper, i, low, r), CornerNode(upper, i, high, r), CornerNode(upper, i + 1, high, r), CornerNode(upper, i + 1, low, r),
                            CornerNode(upper, i, low, r + 1), CornerNode(upper, i, high, r + 1), CornerNode(upper, i + 1, high, r + 1), CornerNode(upper, i + 1, low, r + 1)]);
                }
            }
        }
    }

    /// <summary>How many cells fill the length, as it is asked: it may be more than a mesh can hold.</summary>
    private static double CellsFor(double first, double length) => Math.Ceiling(Math.Log(1 + length * (Growth - 1) / first) / Math.Log(Growth));

    /// <summary>The places of so many cells, of which the first has this size and each grows by one ratio, so that they fill the length.</summary>
    private static double[] Graded(double first, double length, int cells)
    {
        double low = 0.2, high = 4;
        for (int k = 0; k < 80; k++)
        {
            double r = 0.5 * (low + high), sum = Math.Abs(r - 1) < 1e-12 ? cells : (Math.Pow(r, cells) - 1) / (r - 1);
            if (first * sum < length) low = r;
            else high = r;
        }
        double ratio = 0.5 * (low + high), at = 0, size = first;
        var places = new double[cells + 1];
        for (int k = 1; k <= cells; k++)
        {
            at += size;
            size *= ratio;
            places[k] = at;
        }
        for (int k = 1; k <= cells; k++) places[k] *= length / at;
        return places;
    }

    /// <summary>What a line gains across while it runs from..to along, its angle easing from start to end (degrees) over a length.</summary>
    private static double Rise(double from, double to, double start, double end, double length)
    {
        const int Parts = 8;
        double step = (to - from) / Parts, sum = 0;
        for (int k = 0; k < Parts; k++) sum += step * Math.Tan(Radians(end + (start - end) * Math.Exp(-(from + (k + 0.5) * step) / length)));
        return sum;
    }

    /// <summary>
    /// The far curve in plan, and where each cut meets it. The spacings there grow from the wing's own along the last cuts of each side to the tip's,
    /// held at the size with which they fill the curve.
    /// </summary>
    private (double X, double Y)[] FarTargets(double x0, double x1, double span)
    {
        double corner = Math.Min(FarCorner, MostFarCorner * Math.Min(span, x1 - x0));
        var path = new List<(double X, double Y)>(801);
        for (int k = 0; k <= 200; k++) path.Add((x0, (span - corner) * k / 200));
        for (int k = 1; k <= 100; k++)
        {
            var (sin, cos) = Math.SinCos(0.5 * Math.PI * k / 100);
            path.Add((x0 + corner * (1 - cos), span - corner * (1 - sin)));
        }
        for (int k = 1; k <= 200; k++) path.Add((x0 + corner + (x1 - x0 - 2 * corner) * k / 200, span));
        for (int k = 1; k <= 100; k++)
        {
            var (sin, cos) = Math.SinCos(0.5 * Math.PI * k / 100);
            path.Add((x1 - corner * (1 - sin), span - corner * (1 - cos)));
        }
        for (int k = 1; k <= 200; k++) path.Add((x1, (span - corner) * (1 - k / 200.0)));
        var arc = new double[path.Count];
        for (int k = 1; k < arc.Length; k++) arc[k] = arc[k - 1] + Hypotenuse(path[k].X - path[k - 1].X, path[k].Y - path[k - 1].Y);

        const int Fan = 60;
        const double SideGrowth = 1.05, TipGrowth = 1.25;
        int cuts = surface.Cuts, side = surface.Side, tipEnd = side + surface.Chordwise;
        MeshVector a = front[surface.Band(0, Middle)], b = front[surface.Band(1, Middle)];
        double step = Hypotenuse(b.X - a.X, b.Y - a.Y), atTip = step * Math.Pow(SideGrowth, Fan);
        double[] Spacings(double most)
        {
            var spacings = new double[cuts];
            for (int i = 0; i < cuts; i++)
            {
                int fromTip = i < side ? side - i : i >= tipEnd ? i - tipEnd + 1 : 0;
                spacings[i] = fromTip > 0 ? step * Math.Pow(SideGrowth, Math.Max(0, Fan - fromTip)) : Math.Min(most, atTip * Math.Pow(TipGrowth, Math.Min(i - side + 1, tipEnd - i)));
            }
            Ease(spacings, 12);
            return spacings;
        }
        double low = step, high = 5000;
        for (int k = 0; k < 60; k++)
        {
            double most = 0.5 * (low + high);
            if (Spacings(most).Sum() < arc[^1]) low = most;
            else high = most;
        }
        double[] widths = Spacings(0.5 * (low + high));
        double all = widths.Sum(), at = 0;
        var far = new (double X, double Y)[cuts + 1];
        for (int i = 0; i < cuts; i++)
        {
            double v = at / all * arc[^1];
            int found = Array.BinarySearch(arc, v), k = Math.Clamp(found >= 0 ? found : ~found, 1, arc.Length - 1);
            double f = Math.Clamp((v - arc[k - 1]) / (arc[k] - arc[k - 1]), 0, 1);
            far[i] = (path[k - 1].X + f * (path[k].X - path[k - 1].X), path[k - 1].Y + f * (path[k].Y - path[k - 1].Y));
            at += widths[i];
        }
        far[0] = (x0, 0);
        far[cuts] = (x1, 0);
        return far;
    }
}
