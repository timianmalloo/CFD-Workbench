/// <summary>
/// The whole mesh as hexahedra: the shell S of wall layers, and round it T (above and below), B (the slab in the wing's plane, with the wake)
/// and V (between them). Every block is a sheet of quads carried along a third direction, so no line ends inside the volume.
/// Each cut i across the rim is meshed in its own upright sheet: a plan curve that leaves the rim square to it and bends to its place on the
/// far field, and the height. Lengths in millimetres.
/// </summary>
sealed class Volume
{
    public enum Block : byte { Shell, TopUp, TopLow, Slab, CornerUp, CornerLow }
    public sealed record Settings
    {
        public double Growth { get; init; } = 1.2;
        /// <summary>The way (mm) over which a cut turns from square to the rim to its target on the far field.</summary>
        public double Bend { get; init; } = 60;
        /// <summary>The flow's angle to the chart's x axis in degrees: the wake's sheet of cells is turned by it behind the wing.</summary>
        public double Angle { get; init; }
        /// <summary>The slab's widening: half thickness gained a unit of distance.</summary>
        public double SlabSlope { get; init; } = 0.012;
        /// <summary>How the first cells of V widen with the distance along the other direction.</summary>
        public double CornerSlope { get; init; } = 0.001;
        /// <summary>The side of T leans outward by this much a unit of height.</summary>
        public double TopSlope { get; init; } = 0.2;
        public double TurnLength { get; init; } = 12;
        public double WallTurnLength { get; init; } = 3;
        public int EaseHeading { get; init; } = 120;
        public int EaseTurn { get; init; } = 200;
        public double Upstream { get; init; } = 12;
        public double Downstream { get; init; } = 24;
        public double HalfSpans { get; init; } = 6;
        public double Vertical { get; init; } = 12.25;
        public double FarCorner { get; init; } = 900;
    }

    public required V[] P;
    public required int[] Hex;               // 8 a cell: base quad, then the quad over it
    public required Block[] Of;
    public required int WallQuads;
    public required Func<bool, int, int, int> Top;            // node over a surface node in T: (upper, surface node, level)
    public required Func<int, int, double[]> Column;            // heights of the grid over one plan point of a cut: (cut, step outward)
    public required Func<int, int, double> Along;               // x of that point
    public required int J, K;
    public required double[] CornerTurn, CornerTurnLow;     // per cut: the front's normal at the two corner lines, degrees off the plane
    public required double FarX0, FarX1, FarY, FarZ0, FarZ1;
    public int Cells => Of.Length;

    static double Hyp(double a, double b) => Math.Sqrt(a * a + b * b);

    /// <summary>The ratio with which n cells from first fill length.</summary>
    public static double Ratio(double first, double length, int n)
    {
        double lo = 0.2, hi = 4;
        for (int k = 0; k < 80; k++)
        {
            double r = 0.5 * (lo + hi), sum = Math.Abs(r - 1) < 1e-12 ? n : (Math.Pow(r, n) - 1) / (r - 1);
            if (first * sum < length) lo = r; else hi = r;
        }
        return 0.5 * (lo + hi);
    }

    static double[] Graded(double first, double length, int n)
    {
        double r = Ratio(first, length, n), at = 0, size = first;
        var d = new double[n + 1];
        for (int k = 1; k <= n; k++) { at += size; size *= r; d[k] = at; }
        for (int k = 1; k <= n; k++) d[k] *= length / at;
        return d;
    }

    static int CellsFor(double first, double length, double growth) => (int)Math.Ceiling(Math.Log(1 + length * (growth - 1) / first) / Math.Log(growth));

    public static Volume Build(Wing w, Surface s, V[][] fronts, Settings o)
    {
        int I = s.I, n = s.N, mid = n / 2, kA = mid - Surface.HalfRim, kB = mid + Surface.HalfRim, nodes = s.P.Length, levels = fronts.Length - 1;
        V[] front = fronts[^1];
        double last = (front[s.Core(true, 9, 9)] - fronts[^2][s.Core(true, 9, 9)]).Length, first = 1.1 * last;
        double chord = w.Te(0) - w.Le(0), le = s.P.Min(p => p.X), te = s.P.Max(p => p.X);
        double x0 = le - o.Upstream * chord, x1 = te + o.Downstream * chord, yFar = w.Half * (1 + o.HalfSpans);
        double zMid = 0.5 * (s.P.Min(p => p.Z) + s.P.Max(p => p.Z)), zTop = zMid + o.Vertical * chord, zLow = zMid - o.Vertical * chord;
        int K = CellsFor(first, x1 - te, o.Growth), J = CellsFor(first, o.Vertical * chord, o.Growth);

        // 1. The far curve in plan, and where each cut meets it: spacings grow from the wing's own along the last cuts of each side to the tip's.
        var far = FarTargets(s, front, mid, x0, x1, yFar, o.FarCorner);

        // 2. Per cut: directions and the curve in plan from the middle of the rim.
        var outward = new (double X, double Y)[I + 1];
        for (int i = 0; i <= I; i++)
        {
            V a = front[s.Band(Math.Max(0, i - 1), mid)], b = front[s.Band(Math.Min(I, i + 1), mid)];
            double tx = b.X - a.X, ty = b.Y - a.Y, l = Hyp(tx, ty);
            outward[i] = i == 0 ? (-1, 0) : i == I ? (1, 0) : (-ty / l, tx / l);
        }
        var heading = outward.Select(v => Math.Atan2(v.X, v.Y)).ToArray();      // from -90 degrees at the root's leading edge to 90 at its trailing edge
        Surface.Ease(heading, o.EaseHeading);
        for (int i = 0; i <= I; i++) { var (sin, cos) = Math.SinCos(heading[i]); outward[i] = (sin, cos); }
        // Turn of the front's normal out of the plane at band node k, degrees.
        double Phi(int i, int k)
        {
            V a = front[s.Band(i, k - 1)], b = front[s.Band(i, k + 1)], t = b - a;
            double run = t.X * outward[i].X + t.Y * outward[i].Y;        // from the lower side to the upper: +z at the rim
            return Math.Atan2(-run, t.Z) * 180 / Math.PI;
        }
        (double X, double Y) Plan(V p, int i, double q)
        {
            // q runs to the distance of the far target.
            double lx = far[i].X - p.X, ly = far[i].Y - p.Y, length = Hyp(lx, ly), bend = Math.Min(o.Bend, 0.8 * length), u = Math.Clamp(q / bend, 0, 1), f = u * u * (3 - 2 * u);
            // The direction turns; it does not shorten (a blend of the two directions put a dent in every front beside the tip).
            double from = Math.Atan2(outward[i].Y, outward[i].X), turn = Math.Atan2(ly, lx) - from;
            turn -= 2 * Math.PI * Math.Round(turn / (2 * Math.PI));
            var (ey, ex) = Math.SinCos(from + f * turn);
            return (p.X + q * ex, p.Y + q * ey);
        }

        // 3. Number the nodes: the shell's fronts, then T, then B, then V.
        var topOf = new int[nodes]; var lowOf = new int[nodes];
        Array.Fill(topOf, -1); Array.Fill(lowOf, -1);
        var topList = new List<int>(); var lowList = new List<int>();
        void AddTop(int id) { if (topOf[id] < 0) { topOf[id] = topList.Count; topList.Add(id); } }
        void AddLow(int id) { if (lowOf[id] < 0) { lowOf[id] = lowList.Count; lowList.Add(id); } }
        for (int i = 0; i <= I; i++) { for (int k = kB; k <= n; k++) AddTop(s.Band(i, k)); for (int k = 0; k <= kA; k++) AddLow(s.Band(i, k)); }
        for (int a = 0; a <= s.C; a++) for (int b = 0; b <= s.S; b++) { AddTop(s.Core(true, a, b)); AddLow(s.Core(false, a, b)); }
        int shellNodes = nodes * (levels + 1), topAt = shellNodes, lowAt = topAt + topList.Count * J, slabAt = lowAt + lowList.Count * J, ns = kB - kA + 1;
        int upAt = slabAt + (I + 1) * ns * K, downAt = upAt + (I + 1) * J * K, count = downAt + (I + 1) * J * K;
        int T(bool up, int id, int j) => j == 0 ? levels * nodes + id : up ? topAt + topOf[id] * J + j - 1 : lowAt + lowOf[id] * J + j - 1;
        int B(int i, int k, int r) => r == 0 ? levels * nodes + s.Band(i, k) : slabAt + ((i * ns) + k - kA) * K + r - 1;
        int C(bool up, int i, int j, int r) => j == 0 ? B(i, up ? kB : kA, r) : r == 0 ? T(up, s.Band(i, up ? kB : kA), j) : (up ? upAt : downAt) + (i * J + j - 1) * K + r - 1;
        var P = new V[count];
        for (int l = 0; l <= levels; l++) fronts[l].CopyTo(P, l * nodes);
        // The turns at the two corner lines, eased along the rim: the blocks start by them, and a jump between two cuts would stay in every front.
        double[] turnUp = [.. Enumerable.Range(0, I + 1).Select(i => Phi(i, kB))], turnLow = [.. Enumerable.Range(0, I + 1).Select(i => -Phi(i, kA))];
        var cornerTurn = (double[])turnUp.Clone(); var cornerTurnLow = (double[])turnLow.Clone();
        Surface.Ease(turnUp, o.EaseTurn); Surface.Ease(turnLow, o.EaseTurn);

        // 4. B, T's side and V, cut by cut.
        var sideAt = new Dictionary<bool, (double X, double Y, double Z)[][]> { [true] = new (double, double, double)[I + 1][], [false] = new (double, double, double)[I + 1][] };
        Parallel.For(0, I + 1, i =>
        {
            V m0 = front[s.Band(i, mid)];
            double full = Hyp(far[i].X - m0.X, far[i].Y - m0.Y);
            double[] d = Graded(first, full, K);
            double phiUp = turnUp[i], phiLow = turnLow[i];
            // The slab's lines leave within what the corner line allows, and turn to the plane over TurnLength.
            var slab = new (double Q, double Z)[ns, K + 1];
            for (int k = kA; k <= kB; k++)
            {
                double phi = Phi(i, k), edge = k >= mid ? phiUp : phiLow, start = edge > 1 ? phi * Math.Max(0, edge - 30) / edge : 0;
                double end = Math.Atan(o.SlabSlope * (k - mid) / Surface.HalfRim) * 180 / Math.PI;
                (double Q, double Z) at = (0, 0);
                slab[k - kA, 0] = at;
                for (int r = 1; r <= K; r++)
                {
                    at = (d[r], at.Z + Rise(d[r - 1], d[r], start, end, o.TurnLength));
                    slab[k - kA, r] = at;
                }
                V p = front[s.Band(i, k)];
                double own = Hyp(far[i].X - p.X, far[i].Y - p.Y), scale = own / slab[k - kA, K].Q;
                for (int r = 1; r <= K; r++)
                {
                    double q = slab[k - kA, r].Q; q *= 1 + (scale - 1) * d[r] / full;
                    slab[k - kA, r].Q = q;
                    var (x, y) = Plan(p, i, q);
                    P[B(i, k, r)] = new(x, i == 0 || i == I ? 0 : y, p.Z + slab[k - kA, r].Z);
                }
            }
            foreach (bool up in new[] { true, false })
            {
                int kC = up ? kB : kA; double sign = up ? 1 : -1, edge = up ? phiUp : phiLow;
                V c = front[s.Band(i, kC)];
                double top = up ? zTop - c.Z : c.Z - zLow, own = Hyp(far[i].X - c.X, far[i].Y - c.Y);
                double upright = 90 - Math.Atan(o.TopSlope) * 180 / Math.PI;
                double[] e = Graded(first, top, J);
                var wall = new (double Q, double Z)[J + 1];
                for (int j = 1; j <= J; j++) wall[j] = (wall[j - 1].Q - Rise(e[j - 1], e[j], Math.Min(120, edge + 30) - 90, upright - 90, o.WallTurnLength), e[j]);
                var line = new (double, double, double)[J + 1];
                line[0] = (c.X, c.Y, c.Z);
                for (int j = 1; j <= J; j++)
                {
                    var (x, y) = Plan(c, i, wall[j].Q);
                    line[j] = (x, i == 0 || i == I ? 0 : y, c.Z + sign * wall[j].Z);
                    P[T(up, s.Band(i, kC), j)] = new(line[j].Item1, line[j].Item2, line[j].Item3);
                }
                sideAt[up][i] = line;
                var across = new double[J + 1][]; var over = new double[K + 1][];
                for (int j = 1; j <= J; j++) across[j] = Graded(first + o.CornerSlope * wall[j].Z, own - wall[j].Q, K);
                for (int r = 1; r <= K; r++)
                {
                    double baseZ = sign * slab[kC - kA, r].Z;
                    over[r] = Graded(first + o.CornerSlope * slab[kC - kA, r].Q, top - baseZ, J);
                }
                for (int j = 1; j <= J; j++)
                    for (int r = 1; r <= K; r++)
                    {
                        double q = wall[j].Q + across[j][r], z = sign * slab[kC - kA, r].Z + over[r][j];
                        if (r == K) q = own;
                        if (j == J) z = top;
                        var (x, y) = Plan(c, i, q);
                        P[C(up, i, j, r)] = new(x, i == 0 || i == I ? 0 : y, c.Z + sign * z);
                    }
            }
        });

        // 5. T's top in plan: its outline is each cut's own curve; the core and the band are spread inside it.
        var topPlan = new Dictionary<bool, (double X, double Y)[]>();
        foreach (bool up in new[] { true, false })
        {
            double height = up ? zTop - zMid : zMid - zLow;
            int kC = up ? kB : kA, kEnd = up ? n : 0, dir = up ? 1 : -1, m = Math.Abs(kEnd - kC);
            var outline = new (double X, double Y)[I + 1];
            for (int i = 0; i <= I; i++) outline[i] = (sideAt[up][i][J].X, sideAt[up][i][J].Y);
            var plan = new (double X, double Y)[nodes];
            double xm = 0.5 * (outline[0].X + outline[I].X), half = 0.5 * (outline[I].X - outline[0].X), yTop = outline.Max(p => p.Y);
            double yIn = yTop - 0.55 * half;
            var inner = new (double X, double Y)[I + 1];
            double yLe = outline[s.S].Y, yTe = outline[s.S + s.C].Y, tipX = 0.5 * (outline[s.S].X + outline[s.S + s.C].X);
            for (int b = 0; b <= s.S; b++)
            {
                double fl = outline[b].Y / yLe, ft = outline[I - b].Y / yTe, y = 0.5 * (fl + ft) * yIn, g = 0.5 * (fl + ft);
                double centre = xm + Surface.SmoothStep(g) * (tipX - xm);
                inner[b] = (centre - 0.42 * half, y); inner[I - b] = (centre + 0.42 * half, y);
            }
            for (int a = 0; a <= s.C; a++)
            {
                double f = a / (double)s.C;
                inner[s.S + a] = (inner[s.S].X + f * (inner[s.S + s.C].X - inner[s.S].X), yIn);
            }
            for (int i = 0; i <= I; i++)
            {
                double l = Hyp(inner[i].X - outline[i].X, inner[i].Y - outline[i].Y);
                double[] d = Graded(first + o.CornerSlope * height, l, m);
                for (int k = 0; k <= m; k++) { double f = d[k] / l; plan[s.Band(i, kC + dir * k)] = (outline[i].X + f * (inner[i].X - outline[i].X), outline[i].Y + f * (inner[i].Y - outline[i].Y)); }
            }
            for (int a = 1; a < s.C; a++)
                for (int b = 0; b < s.S; b++)
                {
                    double f = a / (double)s.C; var p = inner[b]; var q = inner[I - b];
                    plan[s.Core(up, a, b)] = (p.X + f * (q.X - p.X), p.Y + f * (q.Y - p.Y));
                }
            Spread(s, plan, up ? topList : lowList, id => id < (I + 1) * (n + 1) && id % (n + 1) == kC);
            topPlan[up] = plan;
        }

        // 6. The inside of T: every line rises with its height share, from its front node to its place on the top.
        foreach (bool up in new[] { true, false })
        {
            int kC = up ? kB : kA; double sign = up ? 1 : -1;
            var plan = topPlan[up];
            var nearest = new (int Cut, double Off)[nodes];
            Array.Fill(nearest, (-1, 0));
            var topShare = new double[nodes]; int kEnd = up ? n : 0;
            for (int i = 0; i <= I; i++)
                for (int k = up ? kB : 0; k <= (up ? n : kA); k++) {
                    int id = s.Band(i, k), from = s.Band(i, kC), to = s.Band(i, kEnd);
                    nearest[id] = (i, (front[id] - front[from]).Length / (front[to] - front[from]).Length);
                    topShare[id] = Hyp(plan[id].X - plan[from].X, plan[id].Y - plan[from].Y) / Hyp(plan[to].X - plan[from].X, plan[to].Y - plan[from].Y);
                }
            Parallel.ForEach(up ? topList : lowList, id =>
            {
                V p = front[id];
                var (cut, off) = nearest[id];
                if (cut >= 0 && off == 0) return;       // the side itself
                bool root = s.Root[id];
                double top = up ? zTop - p.Z : p.Z - zLow;
                var line = sideAt[up][cut < 0 ? s.S : cut];
                double lineTop = Math.Abs(line[J].Z - line[0].Z);
                for (int j = 1; j <= J; j++)
                {
                    double f = Math.Abs(line[j].Z - line[0].Z) / lineTop;
                    double x = p.X + f * (plan[id].X - p.X), y = p.Y + f * (plan[id].Y - p.Y);
                    double keep = cut < 0 ? 0 : Surface.Sq(1 - Math.Clamp(off + f * (topShare[id] - off), 0, 1));
                    if (keep > 0)
                    {
                        x += keep * (line[j].X - (line[0].X + f * (line[J].X - line[0].X)));
                        y += keep * (line[j].Y - (line[0].Y + f * (line[J].Y - line[0].Y)));
                    }
                    P[T(up, id, j)] = new(x, root ? 0 : y, p.Z + sign * f * top);
                }
            });
        }

        // 7. The wake's angle: everything behind the wing is lifted along the flow, fading to nothing at the top and the bottom.
        const double Soft = 0.15;
        double lift = Math.Tan(o.Angle * Math.PI / 180), start0 = front.Max(p => p.X) + 0.5, soft = o.TurnLength;
        if (lift != 0)
            Parallel.For(shellNodes, count, id =>
            {
                V p = P[id];
                double run = p.X - start0;
                if (run <= 0) return;
                double rise = lift * (run - soft * (1 - Math.Exp(-run / soft))), u = Math.Min(1, Math.Abs(p.Z - zMid) / (zTop - zMid));
                // Full at the wing's height, nothing at the top and the bottom, and no kink between: one at mid height bent the thin wake cells.
                double room = 1 - (Hyp(u, Soft) - Soft) / (Hyp(1, Soft) - Soft);
                P[id] = p with { Z = p.Z + rise * room };
            });

        // 8. Cells.
        int quads = s.Quads.Length;
        var hex = new List<int>(8 * (quads * (levels + J + J) + I * (2 * J + ns) * K)); var of = new List<Block>();
        for (int l = 0; l < levels; l++)
            foreach (int[] q in s.Quads) { foreach (int k in q) hex.Add(l * nodes + k); foreach (int k in q) hex.Add((l + 1) * nodes + k); of.Add(Block.Shell); }
        for (int j = 0; j < J; j++)
            foreach (int[] q in s.Quads)
            {
                bool up = q.All(k => topOf[k] >= 0), down = q.All(k => lowOf[k] >= 0);
                if (!up && !down) continue;
                foreach (int k in q) hex.Add(T(up, k, j));
                foreach (int k in q) hex.Add(T(up, k, j + 1));
                of.Add(up ? Block.TopUp : Block.TopLow);
            }
        for (int r = 0; r < K; r++)
            for (int i = 0; i < I; i++)
            {
                for (int k = kA; k < kB; k++)
                {
                    hex.AddRange([B(i, k, r), B(i, k + 1, r), B(i + 1, k + 1, r), B(i + 1, k, r), B(i, k, r + 1), B(i, k + 1, r + 1), B(i + 1, k + 1, r + 1), B(i + 1, k, r + 1)]);
                    of.Add(Block.Slab);
                }
                for (int j = 0; j < J; j++)
                {
                    hex.AddRange([C(true, i, j, r), C(true, i, j + 1, r), C(true, i + 1, j + 1, r), C(true, i + 1, j, r), C(true, i, j, r + 1), C(true, i, j + 1, r + 1), C(true, i + 1, j + 1, r + 1), C(true, i + 1, j, r + 1)]);
                    of.Add(Block.CornerUp);
                    hex.AddRange([C(false, i, j + 1, r), C(false, i, j, r), C(false, i + 1, j, r), C(false, i + 1, j + 1, r), C(false, i, j + 1, r + 1), C(false, i, j, r + 1), C(false, i + 1, j, r + 1), C(false, i + 1, j + 1, r + 1)]);
                    of.Add(Block.CornerLow);
                }
            }
        return new Volume
        {
            P = P, Hex = [.. hex], Of = [.. of], WallQuads = quads, Top = T, Along = (i, r) => P[B(i, mid, r)].X,
            Column = (i, r) => [.. Enumerable.Range(0, J + 1).Select(j => P[C(false, i, J - j, r)].Z), .. Enumerable.Range(kA + 1, kB - kA - 1).Select(k => P[B(i, k, r)].Z), .. Enumerable.Range(0, J + 1).Select(j => P[C(true, i, j, r)].Z)],
            J = J, K = K, CornerTurn = cornerTurn, CornerTurnLow = cornerTurnLow,
            FarX0 = x0, FarX1 = x1, FarY = yFar, FarZ0 = zLow, FarZ1 = zTop
        };
    }

    /// <summary>What a line gains across while it runs from..to along, its angle easing from start to end (degrees) over a length.</summary>
    static double Rise(double from, double to, double start, double end, double length)
    {
        const int Parts = 8;
        double h = (to - from) / Parts, sum = 0;
        for (int k = 0; k < Parts; k++) sum += h * Math.Tan((end + (start - end) * Math.Exp(-(from + (k + 0.5) * h) / length)) * Math.PI / 180);
        return sum;
    }

    /// <summary>
    /// Every node to the mean of its neighbours, with the outline held and the root's nodes kept on the symmetry plane: inside a convex
    /// outline this has one solution and it does not fold (Tutte).
    /// </summary>
    static void Spread(Surface s, (double X, double Y)[] plan, List<int> ids, Func<int, bool> held)
    {
        var inside = new HashSet<int>(ids);
        var beside = ids.ToDictionary(k => k, _ => new HashSet<int>());
        foreach (int[] q in s.Quads)
            if (q.All(inside.Contains))
                for (int e = 0; e < 4; e++) { beside[q[e]].Add(q[(e + 1) % 4]); beside[q[(e + 1) % 4]].Add(q[e]); }
        var free = ids.Where(k => !held(k)).Select(k => (Id: k, By: beside[k].ToArray(), Root: s.Root[k])).ToArray();
        const double Over = 1.97;
        for (int pass = 0; pass < 4000; pass++)
        {
            double most = 0;
            foreach (var (id, by, root) in free)
            {
                double x = 0, y = 0, all = 0;
                foreach (int k in by) { double g = root && !s.Root[k] ? 2 : 1; x += g * plan[k].X; y += plan[k].Y; all += g; }
                double dx = x / all - plan[id].X, dy = root ? 0 : y / all - plan[id].Y;
                plan[id] = (plan[id].X + Over * dx, plan[id].Y + Over * dy);
                most = Math.Max(most, Math.Abs(dx) + Math.Abs(dy));
            }
            if (most < 1e-4) break;
        }
    }

    static (double X, double Y)[] FarTargets(Surface s, V[] front, int mid, double x0, double x1, double yFar, double corner)
    {
        var path = new List<(double X, double Y)>();
        for (int k = 0; k <= 200; k++) path.Add((x0, (yFar - corner) * k / 200));
        for (int k = 1; k <= 100; k++) { var (sin, cos) = Math.SinCos(0.5 * Math.PI * k / 100); path.Add((x0 + corner * (1 - cos), yFar - corner * (1 - sin))); }
        for (int k = 1; k <= 200; k++) path.Add((x0 + corner + (x1 - x0 - 2 * corner) * k / 200, yFar));
        for (int k = 1; k <= 100; k++) { var (sin, cos) = Math.SinCos(0.5 * Math.PI * k / 100); path.Add((x1 - corner * (1 - sin), yFar - corner * (1 - cos))); }
        for (int k = 1; k <= 200; k++) path.Add((x1, (yFar - corner) * (1 - k / 200.0)));
        var arc = new double[path.Count];
        for (int k = 1; k < arc.Length; k++) arc[k] = arc[k - 1] + Hyp(path[k].X - path[k - 1].X, path[k].Y - path[k - 1].Y);
        int I = s.I, S = s.S, c = s.C;
        const int Fan = 60; const double Side = 1.05, Tip = 1.25;
        double step = Hyp(front[s.Band(1, mid)].X - front[s.Band(0, mid)].X, front[s.Band(1, mid)].Y - front[s.Band(0, mid)].Y), atTip = step * Math.Pow(Side, Fan);
        double[] Spacings(double cap)
        {
            var v = new double[I];
            for (int i = 0; i < I; i++)
            {
                int m = i < S ? S - i : i >= S + c ? i - S - c + 1 : 0, t = Math.Min(i - S + 1, S + c - i);
                v[i] = m > 0 ? step * Math.Pow(Side, Math.Max(0, Fan - m)) : Math.Min(cap, atTip * Math.Pow(Tip, t));
            }
            for (int pass = 0; pass < 12; pass++)
            {
                var old = (double[])v.Clone();
                for (int i = 1; i < I - 1; i++) v[i] = 0.25 * old[i - 1] + 0.5 * old[i] + 0.25 * old[i + 1];
            }
            return v;
        }
        double lo = step, hi = 5000;
        for (int k = 0; k < 60; k++) { double cap = 0.5 * (lo + hi); if (Spacings(cap).Sum() < arc[^1]) lo = cap; else hi = cap; }
        double[] w = Spacings(0.5 * (lo + hi));
        double all = w.Sum(), at = 0;
        var far = new (double X, double Y)[I + 1];
        for (int i = 0; i <= I; i++)
        {
            double v = at / all * arc[^1];
            int k = Math.Clamp(Array.BinarySearch(arc, v) is var z && z >= 0 ? z : ~z, 1, arc.Length - 1);
            double f = Math.Clamp((v - arc[k - 1]) / (arc[k] - arc[k - 1]), 0, 1);
            far[i] = (path[k - 1].X + f * (path[k].X - path[k - 1].X), path[k - 1].Y + f * (path[k].Y - path[k - 1].Y));
            if (i < I) at += w[i];
        }
        far[0] = (x0, 0); far[I] = (x1, 0);
        return far;
    }
}
