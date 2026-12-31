/// <summary>Quads on the whole half wing: the rim band (i along the rim, n over it) and one core patch on each face.</summary>
sealed class Surface
{
    public required V[] P;
    public required int[][] Quads;
    public required int S, C, N, I;
    public required Func<int, int, int> Band;          // (i, n)
    public required Func<bool, int, int, int> Core;    // (upper, a chordwise, b spanwise)
    public required bool[] Root;
    public required double[] Scale;                    // per cut: cells asked over cells given; above 1 the cells are larger than asked
    public required (double Least, double Most) Drift; // cells the line held on the lower edge of the tip face was moved from its natural place
    public required double[] Radius;                   // per cut: the least radius over a turn of 7.5 degrees (mm)

    // Cells round the tip: small at the two ends of the flat face, where the wall changes its shape within a cell or two, and larger away from them.
    const int LeastTipCells = 50;                      // they are the core's chordwise cells too, at the root
    public required double WorstSector;                // degrees: the largest angle between two lines at a corner of the core patch
    public required ((double X, double Y) Rim, (double X, double Y) Core) LeCorner, TeCorner;
    const double RimTurn = 7.5;                        // degrees a cell may turn
    const double AnchorTurn = 50;                      // degrees
    public const int HalfRim = 7;                      // cells from the rim's middle to an anchored line

    public static Surface Build(Wing w, double h1, int n, int passes, double width, double faceEndCell, double tipCell, double growth = 0.18)
    {
        double step = 760 * h1;
        // 1. The rim in the chart: leading rail out, tip face, trailing rail back.
        var rail = new List<(double X, double Y)>();
        const int M = 6000;
        for (int k = M; k >= 0; k--) { double y = w.Half * (1 - Sq(k / (double)M)); rail.Add((w.Le(y), y)); }
        int tipA = rail.Count - 1;
        for (int k = 0; k <= M; k++) { double y = w.Half * (1 - Sq(k / (double)M)); rail.Add((w.Te(y), y)); }
        var arc = new double[rail.Count];
        for (int k = 1; k < rail.Count; k++) arc[k] = arc[k - 1] + Hypot(rail[k].X - rail[k - 1].X, rail[k].Y - rail[k - 1].Y);
        double ArcAt(bool leading, double inboard)
        {
            double t = Math.Sqrt(inboard / w.Half) * M;
            double f = leading ? tipA - t : tipA + 1 + t;
            int k = (int)f;
            return arc[k] + (f - k) * (arc[k + 1] - arc[k]);
        }
        (double X, double Y) RimAt(double s)
        {
            int k = Array.BinarySearch(arc, s);
            if (k < 0) k = Math.Clamp(~k - 1, 0, arc.Length - 2);
            k = Math.Min(k, arc.Length - 2);
            double f = arc[k + 1] > arc[k] ? (s - arc[k]) / (arc[k + 1] - arc[k]) : 0;
            return (rail[k].X + f * (rail[k + 1].X - rail[k].X), rail[k].Y + f * (rail[k + 1].Y - rail[k].Y));
        }
        double total = arc[^1], atLe = ArcAt(true, 8), atTe = ArcAt(false, 8);
        // Heading along the way round, degrees from +y toward +x: 0 out along an unswept leading edge, 90 along the tip, 180 back.
        double Heading(double v)
        {
            var a = RimAt(Math.Max(0, v - 0.05)); var b = RimAt(Math.Min(total, v + 0.05));
            return Math.Atan2(b.X - a.X, b.Y - a.Y) * 180 / Math.PI is var h && h < -90 ? h + 360 : Math.Atan2(b.X - a.X, b.Y - a.Y) * 180 / Math.PI;
        }
        double Where(double heading)
        {
            for (double v = atLe; v < atTe; v += 0.01) if (Heading(v) >= heading) return v;
            return atTe;
        }
        // The two corners of the core patch, found by search: three lines meet at each, and the largest of the angles between them is made as
        // small as it goes (120 degrees at best). A corner stands off the rim by a share of the chord 5 mm inboard, turned from the square by a little.
        double near = w.Te(w.Half - 5) - w.Le(w.Half - 5), fromLe = Heading(atLe), fromTe = Heading(atTe);
        (double X, double Y) Unit(double degrees) { var (sin, cos) = Math.SinCos(degrees * Math.PI / 180); return (sin, cos); }
        List<(double V, (double X, double Y) Core, double Back, double Band)> Places(bool leading)
        {
            var list = new List<(double, (double, double), double, double)>();
            for (double share = 0.1; share < 0.85; share += 0.1)
            {
                double v = leading ? Where(fromLe + share * (90 - fromLe)) : Where(fromTe - share * (fromTe - 90)), h = Heading(v);
                var r = RimAt(v);
                foreach (double off in new[] { 0.14, 0.17, 0.2, 0.23 })
                    for (double turn = -40; turn <= 40; turn += 10)
                    {
                        var u = Unit(h + 90 + turn);
                        // The side of the core runs along the rim; the band's line arrives half turned (the parabola of Cut).
                        double band = h - 90 + Math.Atan(2 * Math.Tan(turn * Math.PI / 180)) * 180 / Math.PI;
                        list.Add((v, (r.X + off * near * u.X, r.Y + off * near * u.Y), leading ? h + 180 : h, band));
                    }
            }
            return list;
        }
        static double Apart(double a, double b) { double x = Math.Abs(a - b) % 360; return x > 180 ? 360 - x : x; }
        var (best, aLe, aTe, cornerA, cornerB) = (double.MaxValue, 0.0, 0.0, (X: 0.0, Y: 0.0), (X: 0.0, Y: 0.0));
        double worst = 0;
        foreach (var l in Places(true))
            foreach (var q in Places(false))
            {
                double tip = Math.Atan2(q.Core.X - l.Core.X, q.Core.Y - l.Core.Y) * 180 / Math.PI;
                if (q.Core.X - l.Core.X < 0.4 * near) continue;
                double most = 0;
                foreach (var (back, band, along) in new[] { (l.Back, l.Band, tip), (q.Back, q.Band, tip + 180) })
                {
                    double one = Apart(back, band), two = Apart(band, along), three = 360 - one - two;
                    most = Math.Max(most, Math.Max(one, Math.Max(two, three)));
                }
                if (most < best - 1e-9) (best, worst, aLe, aTe, cornerA, cornerB) = (most, most, l.V, q.V, l.Core, q.Core);
            }

        double end1 = arc[tipA], end2 = arc[tipA + 1];
        double TipSize(double v) => Math.Min(tipCell, faceEndCell + growth * Math.Min(Math.Abs(v - end1), Math.Abs(v - end2)));
        const int Fine = 4000;
        var tipSum = new double[Fine + 1];
        for (int k = 1; k <= Fine; k++) tipSum[k] = tipSum[k - 1] + (aTe - aLe) / Fine / TipSize(aLe + (aTe - aLe) * (k - 0.5) / Fine);
        int c = Math.Max(LeastTipCells, (int)Math.Ceiling(tipSum[Fine]));
        double cellLe = TipSize(aLe) * tipSum[Fine] / c, cellTe = TipSize(aTe) * tipSum[Fine] / c;
        double[] Side(double length, int count, double cell)
        {
            // Spacing cell + growth x distance, held at step; count cells share the integral.
            double knee = (step - cell) / growth, atKnee = Math.Log(step / cell) / growth, all = atKnee + (length - knee) / step;
            return [.. Enumerable.Range(0, count + 1).Select(k =>
            {
                double v = all * k / count;
                return v < atKnee ? cell * (Math.Exp(growth * v) - 1) / growth : knee + (v - atKnee) * step;
            })];
        }
        double Cells(double length, double cell) => Math.Log(step / cell) / growth + (length - (step - cell) / growth) / step;
        int s = (int)Math.Ceiling(Math.Max(Cells(aLe, cellLe), Cells(total - aTe, cellTe)));
        double[] leSide = Side(aLe, s, cellLe), teSide = Side(total - aTe, s, cellTe);
        int I = 2 * s + c;
        var rimArc = new double[I + 1];
        for (int k = 0; k <= s; k++) { rimArc[k] = aLe - leSide[s - k]; rimArc[I - k] = aTe + teSide[s - k]; }
        for (int k = 1; k < c; k++)
        {
            double want = tipSum[Fine] * k / c;
            int at = Array.BinarySearch(tipSum, want);
            if (at < 0) at = ~at;
            rimArc[s + k] = aLe + (aTe - aLe) * (at - 1 + (want - tipSum[at - 1]) / (tipSum[at] - tipSum[at - 1])) / Fine;
        }
        Ease(rimArc, 6);
        var rim = new (double X, double Y)[I + 1];
        for (int i = 0; i <= I; i++) rim[i] = RimAt(rimArc[i]);
        // On the rails themselves, not on the chords between their samples.
        for (int i = 0; i <= I; i++)
            if (rim[i].Y < w.Half - 1e-9) rim[i].X = rimArc[i] < arc[tipA] ? w.Le(rim[i].Y) : w.Te(rim[i].Y);
        rim[0] = (rim[0].X, 0); rim[I] = (rim[I].X, 0);

        var inward = new (double X, double Y)[I + 1];
        for (int i = 0; i <= I; i++)
        {
            const double e = 0.03;
            var a = RimAt(Math.Max(0, rimArc[i] - e)); var b = RimAt(Math.Min(total, rimArc[i] + e));
            double tx = b.X - a.X, ty = b.Y - a.Y, l = Hypot(tx, ty);
            inward[i] = i == 0 ? (1, 0) : i == I ? (-1, 0) : (ty / l, -tx / l);      // right of the way round
        }

        // 2. The core's outline: off the rails by 12 % of the chord along the inward normal, easing into the two corners.
        var inner = new (double X, double Y)[I + 1];
        void Offset(int i, (double X, double Y) corner, (double X, double Y) cornerRim, double along)
        {
            var (nx, ny) = inward[i];
            double d = (i <= s ? 0.2 : 0.12) * (w.Te(rim[i].Y) - w.Le(rim[i].Y));
            double f = SmoothStep(along / 12.0);
            double ox = f * d * nx + (1 - f) * (corner.X - cornerRim.X), oy = f * d * ny + (1 - f) * (corner.Y - cornerRim.Y);
            inner[i] = (rim[i].X + ox, i == 0 || i == I ? 0 : rim[i].Y + oy);
        }
        for (int k = 0; k <= s; k++)
        {
            Offset(k, cornerA, rim[s], leSide[s - k]);
            Offset(I - k, cornerB, rim[s + c], teSide[s - k]);
        }
        for (int k = 0; k <= c; k++)
        {
            double f = 0.5 * k / c + 0.5 * (rimArc[s + k] - rimArc[s]) / (rimArc[s + c] - rimArc[s]);
            inner[s + k] = (cornerA.X + f * (cornerB.X - cornerA.X), cornerA.Y + f * (cornerB.Y - cornerA.Y));
        }

        // 3. The core in the chart: linear between the sides, then smoothed.
        var core = new (double X, double Y)[c + 1, s + 1];
        for (int a = 0; a <= c; a++)
            for (int b = 0; b <= s; b++)
            {
                double f = a / (double)c;
                var p = inner[b]; var q = inner[I - b];
                core[a, b] = (p.X + f * (q.X - p.X), p.Y + f * (q.Y - p.Y));
            }

        // 4. Nodes.
        int bandCount = (I + 1) * (n + 1), coreInner = (c - 1) * s;
        int Band(int i, int k) => i * (n + 1) + k;
        int Core(bool upper, int a, int b) =>
            a == 0 ? Band(b, upper ? n : 0) : a == c ? Band(I - b, upper ? n : 0) : b == s ? Band(s + a, upper ? n : 0)
            : bandCount + (upper ? 0 : coreInner) + (a - 1) * s + b;
        var points = new V[bandCount + 2 * coreInner];
        var root = new bool[points.Length];
        for (int k = 0; k <= n; k++) root[Band(0, k)] = root[Band(I, k)] = true;
        for (int a = 1; a < c; a++)
            for (int b = 0; b < s; b++)
            {
                var (up, lo) = w.At(core[a, b].X, core[a, b].Y);
                points[Core(true, a, b)] = up; points[Core(false, a, b)] = lo;
                if (b == 0) root[Core(true, a, 0)] = root[Core(false, a, 0)] = true;
            }
        var scale = new double[I + 1]; var radius = new double[I + 1];
        double[] end = [.. Enumerable.Range(0, I + 1).Select(i =>
            i <= s ? Hypot(core[1, i].X - core[0, i].X, core[1, i].Y - core[0, i].Y)
            : i >= s + c ? Hypot(core[1, I - i].X - core[0, I - i].X, core[1, I - i].Y - core[0, I - i].Y)
            : Hypot(core[i - s, s].X - core[i - s, s - 1].X, core[i - s, s].Y - core[i - s, s - 1].Y))];
        Ease(end, passes);
        // Each cut spaces its own nodes; the spacings are then eased along the rim, so that neighbouring cuts agree.
        var cuts = new (V[] Line, double[] Arc, double[] Node, double Edge)[I + 1];
        Parallel.For(0, I + 1, i => cuts[i] = Cut(w, rim[i], inward[i], inner[i], n, end[i], w.TeRadius, out scale[i], out radius[i]));
        var eased = cuts.Select(x => new double[n + 1]).ToArray();
        for (int k = 1; k < n; k++)
        {
            double[] along = [.. cuts.Select(x => x.Node[k])];
            Ease(along, passes);
            for (int i = 0; i <= I; i++) eased[i][k] = along[i];
        }
        // Eased in mm from the rim, so that a change of a cut's length does not slide the nodes round the edge; what is then
        // missing or over at the cut's two ends is spread with the square of the distance from the edge.
        double[] low = [.. cuts.Select(x => x.Node[0])], high = [.. cuts.Select(x => x.Node[n])];
        double[] lowEased = [.. low], highEased = [.. high];
        Ease(lowEased, passes); Ease(highEased, passes);
        for (int i = 0; i <= I; i++)
            for (int k = 1; k < n; k++)
            {
                double v = eased[i][k], to = v < 0 ? low[i] : high[i], from = v < 0 ? lowEased[i] : highEased[i];
                cuts[i].Node[k] = v + (to - from) * Sq(v / from);
            }
        // The lower edge of the tip face is as good as sharp: one grid line is held on it along the face, and let go over ten cuts beyond.
        double Index(int i)
        {
            double[] v = cuts[i].Node;
            int k = 1;
            while (k < n && v[k] < cuts[i].Edge) k++;
            return k - 1 + (cuts[i].Edge - v[k - 1]) / (v[k] - v[k - 1]);
        }
        int[] face = [.. Enumerable.Range(0, I + 1).Where(i => rim[i].Y > w.Half - 1e-6)];
        int held = n / 2 - HalfRim;
        double[] drift = [.. face.Select(i => Index(i) - held)];
        for (int i = 0; i <= I; i++)
        {
            double hold = 1 - SmoothStep((Math.Max(face[0] - i, i - face[^1]) - 1) / 10.0);
            if (hold <= 0 || width <= 0) continue;
            double shift = hold * (cuts[i].Edge - cuts[i].Node[held]);
            for (int k = 1; k < n; k++) cuts[i].Node[k] += shift * Math.Exp(-Sq((k - held) / width));
            for (int k = 1; k <= n; k++)
                if (cuts[i].Node[k] <= cuts[i].Node[k - 1]) throw new InvalidOperationException($"The held line folds cut {i}.");
        }
        for (int i = 0; i <= I; i++)
            for (int k = 0; k <= n; k++)
            {
                V v = On(cuts[i].Line, cuts[i].Arc, cuts[i].Node[k] - cuts[i].Node[0]);
                points[Band(i, k)] = i == 0 || i == I ? v with { Y = 0 } : v;
            }

        // 5. Quads, wound so that their normal points out of the wing.
        var quads = new List<int[]>();
        for (int i = 0; i < I; i++)
            for (int k = 0; k < n; k++) quads.Add([Band(i, k), Band(i, k + 1), Band(i + 1, k + 1), Band(i + 1, k)]);
        for (int a = 0; a < c; a++)
            for (int b = 0; b < s; b++)
            {
                quads.Add([Core(true, a, b), Core(true, a + 1, b), Core(true, a + 1, b + 1), Core(true, a, b + 1)]);
                quads.Add([Core(false, a, b), Core(false, a, b + 1), Core(false, a + 1, b + 1), Core(false, a + 1, b)]);
            }
        return new Surface { P = points, Quads = [.. quads], S = s, C = c, N = n, I = I, Band = Band, Core = Core, Root = root, Scale = scale, Radius = radius, Drift = (drift.Min(), drift.Max()), WorstSector = worst, LeCorner = (rim[s], cornerA), TeCorner = (rim[s + c], cornerB) };
    }

    /// <summary>
    /// The cut from the core's edge on the lower face, over the rim, to its edge on the upper face, with n cells whose size follows the turn of
    /// the surface (at most <see cref="RimTurn"/> a cell, above a floor) and grows by 1.2 away from it.
    /// </summary>
    static (V[] Line, double[] Arc, double[] Node, double Edge) Cut(Wing w, (double X, double Y) rim, (double X, double Y) inward, (double X, double Y) inner, int n, double end, double r, out double scale, out double radius)
    {
        const int M = 3000, Face = 200;
        var up = new V[M + 1]; var lo = new V[M + 1];
        // In the chart the cut leaves the rim square to it and bends to the core's corner (a parabola).
        double ox = inner.X - rim.X, oy = inner.Y - rim.Y, reach = 0.5 * Math.Max(0, ox * inward.X + oy * inward.Y);
        for (int k = 0; k <= M; k++)
        {
            double f = Sq(k / (double)M), g = 2 * f * (1 - f) * reach;
            (up[k], lo[k]) = w.At(rim.X + g * inward.X + f * f * ox, rim.Y + g * inward.Y + f * f * oy);
        }
        var line = new List<V>();
        for (int k = M; k >= 0; k--) line.Add(lo[k]);
        if ((up[0] - lo[0]).Length > 1e-6)
            for (int k = 1; k < Face; k++) line.Add(lo[0] + k / (double)Face * (up[0] - lo[0]));
        for (int k = (up[0] - lo[0]).Length > 1e-6 ? 0 : 1; k <= M; k++) line.Add(up[k]);
        // Samples nearer than this carry rounding, not shape.
        var kept = new List<V> { line[0] };
        foreach (V v in line) if ((v - kept[^1]).Length > 3e-4) kept.Add(v);
        kept[^1] = line[^1];
        line = kept;
        int m = line.Count;
        var s = new double[m]; var turn = new double[m];
        for (int k = 1; k < m; k++)
        {
            s[k] = s[k - 1] + (line[k] - line[k - 1]).Length;
            turn[k] = turn[k - 1];
            if (k < m - 1 && k > 1)
            {
                V a = (line[k] - line[k - 1]).Unit(), b = (line[k + 1] - line[k]).Unit();
                turn[k] += Math.Atan2(a.Cross(b).Length, a.Dot(b)) * 180 / Math.PI;
            }
        }
        double floor = Math.PI * Math.Max(r, 0.015) * RimTurn / 180;
        double At(double[] key, double[] val, double v)
        {
            int k = Array.BinarySearch(key, v);
            if (k < 0) k = ~k;
            if (k <= 0) return val[0];
            if (k >= m) return val[^1];
            double f = key[k] > key[k - 1] ? (v - key[k - 1]) / (key[k] - key[k - 1]) : 0;
            return val[k - 1] + f * (val[k] - val[k - 1]);
        }
        radius = double.MaxValue;
        var size = new double[m];
        for (int k = 0; k < m; k++)
        {
            double window = At(turn, s, turn[k] + 0.5 * RimTurn) - At(turn, s, turn[k] - 0.5 * RimTurn);
            if (turn[k] > RimTurn && turn[k] < turn[^1] - RimTurn) radius = Math.Min(radius, window / (RimTurn * Math.PI / 180));
            size[k] = Math.Clamp(window, floor, end);
        }
        for (int k = 1; k < m; k++) size[k] = Math.Min(size[k], size[k - 1] + 0.18 * (s[k] - s[k - 1]));
        for (int k = m - 2; k >= 0; k--) size[k] = Math.Min(size[k], size[k + 1] + 0.18 * (s[k + 1] - s[k]));
        var sum = new double[m];
        for (int k = 1; k < m; k++) sum[k] = sum[k - 1] + (s[k] - s[k - 1]) * 2 / (size[k] + size[k - 1]);
        // Two grid lines are anchored where the surface has turned AnchorTurn from the rim: the corner lines of the outer blocks stand on
        // them, all the way round. The three parts share their cells by the asked sizes, and the steps between the parts are smoothed.
        V rimPoint = 0.5 * (up[0] + lo[0]);
        int centre = Enumerable.Range(0, m).MinBy(k => (line[k] - rimPoint).Length);
        double middle = s[centre];
        double[] part = [0, At(turn, sum, turn[centre] - AnchorTurn), At(turn, sum, turn[centre] + AnchorTurn), sum[^1]];
        int[] at0 = [0, n / 2 - HalfRim, n / 2 + HalfRim, n];
        var share = new double[n + 1];
        scale = 0;
        for (int g = 0; g < 3; g++)
        {
            scale = Math.Max(scale, (part[g + 1] - part[g]) / (at0[g + 1] - at0[g]));
            for (int k = at0[g]; k <= at0[g + 1]; k++) share[k] = part[g] + (part[g + 1] - part[g]) * (k - at0[g]) / (at0[g + 1] - at0[g]);
        }
        for (int pass = 0; pass < 8; pass++)
        {
            var old = (double[])share.Clone();
            for (int k = 1; k < n; k++) share[k] = 0.25 * old[k - 1] + 0.5 * old[k] + 0.25 * old[k + 1];
        }
        var nodes = new double[n + 1];     // mm from the rim: the edge, or the middle of the tip face
        nodes[0] = -middle; nodes[n] = s[^1] - middle;
        for (int k = 1; k < n; k++) nodes[k] = At(sum, s, share[k]) - middle;
        return ([.. line], s, nodes, At(turn, s, 0.25 * turn[^1]) - middle);
    }

    static V On(V[] line, double[] arc, double v)
    {
        int at = Array.BinarySearch(arc, v);
        if (at < 0) at = ~at;
        if (at <= 0) return line[0];
        if (at >= arc.Length) return line[^1];
        return line[at - 1] + (v - arc[at - 1]) / (arc[at] - arc[at - 1]) * (line[at] - line[at - 1]);
    }

    public static void Ease(double[] v, int passes)
    {
        for (int pass = 0; pass < passes; pass++)
        {
            var old = (double[])v.Clone();
            for (int i = 1; i < v.Length - 1; i++) v[i] = 0.25 * old[i - 1] + 0.5 * old[i] + 0.25 * old[i + 1];
        }
    }

    public static double Sq(double v) => v * v;
    public static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);
    public static double SmoothStep(double v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
}
