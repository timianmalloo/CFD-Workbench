using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core.Studio;
using SectionPoint = CfdWorkbench.Core.Studio.SectionPoint;
using PanelPoint = CfdWorkbench.Analysis.SectionPoint;

// FS r2. JSON lines on stdin and stdout, in order. "score": the fast method, the panel method and the outline of a shape.
// "inverse": the heights of the control points that come nearest to a prescribed speed.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var lines = Console.In.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
var results = new string[lines.Length];
Parallel.For(0, lines.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
{
    object row;
    try
    {
        row = args[0] == "inverse" ? Inverse.Solve(JsonSerializer.Deserialize<InverseJob>(lines[i], JsonSerializerOptions.Web)!)
            : Score.Run(JsonSerializer.Deserialize<ScoreJob>(lines[i], JsonSerializerOptions.Web)!);
    }
    catch (Exception e) when (e is not OutOfMemoryException) { row = new { error = e.GetType().Name + ": " + e.Message }; }
    results[i] = JsonSerializer.Serialize(row, JsonSerializerOptions.Web);
});
foreach (var r in results) Console.WriteLine(r);

static class Panel
{
    // The closed shape: the panel method wants a closed edge, so the opening is taken off as it was put on.
    internal static PanelMethod.Prepared Of(double[] x, double[] u, double[] l)
    {
        int n = x.Length;
        double gap = u[^1] - l[^1], mid = (u[^1] + l[^1]) / 2;
        var c = new PanelPoint[2 * n - 1];
        for (int i = 0; i < n; i++) c[n - 1 - i] = new(x[i], u[i] - x[i] * (gap / 2 + mid));
        for (int i = 1; i < n; i++) c[n - 1 + i] = new(x[i], l[i] + x[i] * (gap / 2 - mid));
        return PanelMethod.Prepare(c);
    }

    internal static double Angle(PanelMethod.Prepared p, double cl)
    {
        double a = 0, b = 4, ca = p.Solve(a).Cl, cb = p.Solve(b).Cl;
        for (int i = 0; i < 6 && Math.Abs(cb - cl) > 1e-6; i++) (a, ca, b, cb) = (b, cb, b + (cl - cb) * (b - a) / (cb - ca), 0) switch
        {
            var t => (t.Item1, t.Item2, t.Item3, p.Solve(t.Item3).Cl)
        };
        return b;
    }
}

static class Score
{
    static readonly NeuralFoilNetwork Net = NeuralFoilNetwork.FromEmbedded();

    internal static object Run(ScoreJob j)
    {
        var fit = CstFit.Fit(new NeuralFoilSection(j.Name, j.Name, j.X, j.U, j.L));
        double confidence = 1;
        var points = j.Points.Select(p =>
        {
            // Seek the target lift on the rising branch. A target that is not met gives no number.
            double alpha = (p.Target ?? 0) * 9 - 3;
            if (p.Angle is double fixedAngle) alpha = fixedAngle;
            var r = Net.Predict(fit.Parameters, alpha, p.Re, p.N);
            for (int i = 0; p.Target is double t && i < 14 && Math.Abs(r.Cl - t) > 1e-4; i++)
                r = Net.Predict(fit.Parameters, alpha = Math.Clamp(alpha + (t - r.Cl) * 9, -10, 18), p.Re, p.N);
            bool ok = p.Target is not double w || Math.Abs(r.Cl - w) <= 1e-4;
            return new { alpha, cl = r.Cl, cd = ok ? r.Cd : (double?)null, cm = r.Cm, conf = r.AnalysisConfidence, top = r.XtrUpper, bottom = r.XtrLower };
        }).ToArray();
        confidence = points.Where((_, i) => j.Points[i].Target != null).Select(p => p.conf).DefaultIfEmpty(1).Min();
        var prepared = Panel.Of(j.X, j.U, j.L);
        var suction = (j.Suction ?? []).Select(s => prepared.Solve(Panel.Angle(prepared, s.Cl) + s.Add).CpMin).ToArray();
        var pressure = (j.Pressure ?? []).Select(cl =>
        {
            var r = prepared.Solve(Panel.Angle(prepared, cl));
            return new { cl, upper = r.Upper.Select(c => new[] { c.X, c.Cp }), lower = r.Lower.Select(c => new[] { c.X, c.Cp }) };
        }).ToArray();
        var polygon = j.X.Select((x, i) => new SectionPoint(x, j.U[i])).Reverse()
            .Concat(j.X.Skip(1).Select((x, i) => new SectionPoint(x, j.L[i + 1])))
            .Select(p => new SectionPoint(p.X * j.Chord / 1000, p.Z * j.Chord / 1000)).ToArray();
        var inertia = StiffnessSizingEngine.ComputeSectionInertia(polygon, StiffnessConstructions.MonolithicSpar, 0);
        return new { j.Name, fit = fit.MaxResidual, conf = confidence, ixx = inertia.Ixx * 1e12, area = inertia.EnclosedArea * 1e6, points, suction, pressure };
    }
}

static class Inverse
{
    // Damped Gauss-Newton with a finite-difference Jacobian. Unknowns: heights of both faces, the angle, the two levels.
    internal static object Solve(InverseJob j)
    {
        int m = j.U0.Length, n = 2 * m + 3;
        var q = new double[n];
        j.U0.CopyTo(q, 0); j.L0.CopyTo(q, m);
        q[2 * m] = (j.Cl * 9 - 3) / 10; q[2 * m + 1] = 1.6; q[2 * m + 2] = 1.0;
        double[] scale = [.. j.U0.Select((u, i) => .15 * (u - j.L0[i])), .. j.U0.Select((u, i) => .15 * (u - j.L0[i])), .3, .3, .3];
        double[] start = [.. q];
        double[] Line(double[] h, int at) => [.. j.B.Select(row => row.Select((b, k) => b * h[at + k]).Sum())];
        double[] Residual(double[] v)
        {
            double[] u = Line(v, 0), l = Line(v, m);
            double thick = u.Zip(l, (a, b) => a - b).Max();
            var r = Panel.Of(j.X, u, l).Solve(v[2 * m] * 10);
            var o = new List<double>();
            void Face(IReadOnlyList<PanelCp> face, double onset, double p, double level)
            {
                // One value every 2 % chord, so that the crowded panels at the ends do not count more.
                for (int k = 2; k < 48; k++)
                {
                    double x = .02 * k;
                    var near = face.MinBy(c => Math.Abs(c.X - x));
                    double want = x < onset ? level : j.Edge + (level - j.Edge) * Math.Pow(1 - (x - onset) / (1 - onset), p);
                    o.Add((1 - near.Cp - want) * .3);
                }
            }
            Face(r.Upper, j.Onset, j.Power, v[2 * m + 1]);
            Face(r.Lower, j.LowerOnset, j.LowerPower, v[2 * m + 2]);
            o.Add(10 * (r.Cl - j.Cl));
            o.Add(20 * (thick / j.Thickness - 1));
            for (int k = 0; k < n; k++) o.Add(.08 * (v[k] - start[k]) / scale[k]);
            return [.. o];
        }
        var res = Residual(q);
        double cost = res.Sum(v => v * v), damp = 1e-3;
        for (int it = 0; it < 12; it++)
        {
            var jac = new double[n][];
            for (int k = 0; k < n; k++)
            {
                var t = (double[])q.Clone(); double h = 1e-3 * scale[k]; t[k] += h;
                jac[k] = [.. Residual(t).Zip(res, (a, b) => (a - b) / h * scale[k])];
            }
            bool moved = false;
            for (int attempt = 0; attempt < 6 && !moved; attempt++, damp *= 8)
            {
                var step = Linear(jac, res, damp);
                var t = q.Select((v, k) => v - step[k] * scale[k]).ToArray();
                double[] next;
                try { next = Residual(t); } catch (Exception e) when (e is CfdWorkbench.Core.ContractError) { continue; }
                double c = next.Sum(v => v * v);
                if (!(c < cost)) continue;
                moved = true; bool small = cost - c < 1e-6 * cost;
                (q, res, cost) = (t, next, c); damp = Math.Max(damp / 64, 1e-6);
                if (small) it = 99;
            }
            if (!moved) break;
        }
        return new { u = q[..m], l = q[m..(2 * m)], alpha = q[2 * m] * 10, upperLevel = q[2 * m + 1], lowerLevel = q[2 * m + 2], cost,
            rms = Math.Sqrt(res.Take(92).Sum(v => v * v) / 92) / .3 };
    }

    static double[] Linear(double[][] jac, double[] r, double damp)
    {
        int n = jac.Length;
        var a = new double[n][];
        for (int i = 0; i < n; i++)
        {
            a[i] = new double[n + 1];
            for (int k = 0; k < n; k++) a[i][k] = jac[i].Zip(jac[k], (p, s) => p * s).Sum();
            a[i][i] *= 1 + damp; a[i][i] += 1e-12;
            a[i][n] = jac[i].Zip(r, (p, s) => p * s).Sum();
        }
        for (int c = 0; c < n; c++)
        {
            int pivot = Enumerable.Range(c, n - c).MaxBy(i => Math.Abs(a[i][c]));
            (a[c], a[pivot]) = (a[pivot], a[c]);
            for (int i = c + 1; i < n; i++) { double f = a[i][c] / a[c][c]; for (int k = c; k <= n; k++) a[i][k] -= f * a[c][k]; }
        }
        var x = new double[n];
        for (int i = n - 1; i >= 0; i--) { double s = a[i][n]; for (int k = i + 1; k < n; k++) s -= a[i][k] * x[k]; x[i] = s / a[i][i]; }
        return x;
    }
}

record FlowPoint(double Re, double N, double? Angle, double? Target);
record SuctionPoint(double Cl, double Add);
record ScoreJob(string Name, double Chord, double[] X, double[] U, double[] L, FlowPoint[] Points, SuctionPoint[]? Suction, double[]? Pressure);
record InverseJob(double[] X, double[][] B, double[] U0, double[] L0, double Onset, double Power, double LowerOnset, double LowerPower,
    double Edge, double Cl, double Thickness);
