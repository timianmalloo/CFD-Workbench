using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>
/// The solved velocity near the wing, as OpenFOAM sampled it on uniform boxes after a converged run (<see cref="FlowFieldSampling"/>:
/// an <c>array</c> set per box, cellPoint interpolation, raw <c>x y z Ux Uy Uz</c> rows). Streamlines are traced through it with RK4 on
/// trilinear interpolation, and the tip-vortex core is the Q-criterion maximum of its central-difference gradient (Ruling 333 D5:
/// no model stands in for the field). A box point inside the wing is not in the mesh, so OpenFOAM leaves it out; it reads as solid
/// (zero velocity). A half-wing case (no point below y = 0) is mirrored across its symmetry plane.
/// </summary>
public sealed class FlowVelocityField
{
    /// <summary>The folder the sample is written to, under the case's postProcessing.</summary>
    public const string SampleObject = FlowFieldSampling.SampleObject;

    private const int MaxSteps = 6000;
    private const int MaxPointsPerLine = 400;

    private readonly List<Grid> grids;

    private FlowVelocityField(List<Grid> grids, string source)
    {
        // The finest box answers first where boxes overlap.
        this.grids = grids.OrderBy(g => g.MinSpacing).ToList();
        Source = source;
    }

    /// <summary>Where the field was read from, for the bundle's provenance (for example <c>postProcessing/flowField/936: near, tip</c>).</summary>
    public string Source { get; }

    /// <summary>True when the sample covers only y ≥ 0 (a half wing with a symmetry plane), so the port side is the mirror image.</summary>
    public bool IsHalfModel => grids.All(g => g.Y0 >= -1e-9);

    /// <summary>
    /// Reads every <c>*_U.xy</c> box of <c>postProcessing/flowField/&lt;time&gt;</c> (the time of the wall sample it goes with), or
    /// returns null when the run did not write one. Each box's grid is recovered from its own coordinates.
    /// </summary>
    public static FlowVelocityField? Read(string caseDirectory, string timeName)
    {
        string dir = Path.Combine(caseDirectory, "postProcessing", SampleObject, timeName);
        if (!Directory.Exists(dir)) return null;
        var files = Directory.GetFiles(dir, "*_U.xy").OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (files.Count == 0) return null;
        var grids = files.Select(f => Grid.Parse(FlowArtifactExtractor.ReadShared(f), Path.GetFileName(f))).ToList();
        string names = string.Join(", ", files.Select(f => Path.GetFileName(f)[..^"_U.xy".Length]));
        return new FlowVelocityField(grids, $"postProcessing/{SampleObject}/{timeName}: {names}");
    }

    /// <summary>A field from rows already in memory (each box one list of x, y, z, Ux, Uy, Uz rows); for the analytic fixtures.</summary>
    public static FlowVelocityField FromRows(IReadOnlyList<IReadOnlyList<double[]>> boxes, string source) =>
        new(boxes.Select((rows, i) => Grid.FromRows(rows, "box " + (i + 1))).ToList(), source);

    /// <summary>The interpolated velocity at a point, or false outside every box (a half model answers for y &lt; 0 by symmetry).</summary>
    public bool TryVelocity(double x, double y, double z, out (double U, double V, double W) velocity)
    {
        bool mirror = y < 0 && IsHalfModel;
        foreach (var grid in grids)
        {
            if (grid.TryVelocity(x, mirror ? -y : y, z, out velocity))
            {
                if (mirror) velocity = (velocity.U, -velocity.V, velocity.W);
                return true;
            }
        }
        velocity = default;
        return false;
    }

    private double SpacingAt(double x, double y, double z)
    {
        double yy = y < 0 && IsHalfModel ? -y : y;
        foreach (var grid in grids)
            if (grid.Contains(x, yy, z)) return grid.MinSpacing;
        return grids[^1].MinSpacing;
    }

    /// <summary>
    /// One steady streamline from <paramref name="seed"/>: classical RK4 with a step of half the local box spacing over the reference
    /// speed, ending at the downstream face ("outlet"), another face ("boundary"), a stagnation point ("stagnation"), or the step limit.
    /// Points are kept at most <c>400</c> per line.
    /// </summary>
    public FlowStreamline3D Trace(string id, double seedEta, FlowPoint3D seed, double referenceSpeed, double outletX, CancellationToken cancellation = default)
    {
        if (!(referenceSpeed > 0)) throw new ContractError("STU-FLOW-INPUT", "A streamline needs a positive reference speed.");
        var points = new List<FlowPoint3D> { seed };
        var p = (X: seed.X, Y: seed.Y, Z: seed.Z);
        string termination = "max-steps";
        double keepEvery = grids[^1].MinSpacing * 0.5, sinceKept = 0;
        for (int step = 0; step < MaxSteps; step++)
        {
            if (step % 64 == 0) cancellation.ThrowIfCancellationRequested();
            double dt = 0.5 * SpacingAt(p.X, p.Y, p.Z) / referenceSpeed;
            if (!TryVelocity(p.X, p.Y, p.Z, out var k1)) { termination = Leaving(p.X, outletX); break; }
            if (Math.Sqrt(k1.U * k1.U + k1.V * k1.V + k1.W * k1.W) < 1e-3 * referenceSpeed) { termination = "stagnation"; break; }
            if (!TryVelocity(p.X + k1.U * dt / 2, p.Y + k1.V * dt / 2, p.Z + k1.W * dt / 2, out var k2)
                || !TryVelocity(p.X + k2.U * dt / 2, p.Y + k2.V * dt / 2, p.Z + k2.W * dt / 2, out var k3)
                || !TryVelocity(p.X + k3.U * dt, p.Y + k3.V * dt, p.Z + k3.W * dt, out var k4))
            {
                termination = Leaving(p.X + k1.U * dt, outletX);
                break;
            }
            var next = (X: p.X + dt / 6 * (k1.U + 2 * k2.U + 2 * k3.U + k4.U),
                        Y: p.Y + dt / 6 * (k1.V + 2 * k2.V + 2 * k3.V + k4.V),
                        Z: p.Z + dt / 6 * (k1.W + 2 * k2.W + 2 * k3.W + k4.W));
            sinceKept += Math.Sqrt((next.X - p.X) * (next.X - p.X) + (next.Y - p.Y) * (next.Y - p.Y) + (next.Z - p.Z) * (next.Z - p.Z));
            p = next;
            if (p.X >= outletX) { termination = "outlet"; break; }
            if (sinceKept >= keepEvery) { points.Add(new FlowPoint3D(p.X, p.Y, p.Z)); sinceKept = 0; }
        }
        var last = new FlowPoint3D(p.X, p.Y, p.Z);
        if (points[^1] != last) points.Add(last);
        if (points.Count > MaxPointsPerLine)
        {
            int stride = (int)Math.Ceiling(points.Count / (double)MaxPointsPerLine);
            points = points.Where((_, i) => i % stride == 0 || i == points.Count - 1).ToList();
        }
        return new FlowStreamline3D(id, seedEta, points, termination);
    }

    private string Leaving(double x, double outletX) => x >= outletX || x >= grids.Max(g => g.XMax) - grids.Max(g => g.Hx) ? "outlet" : "boundary";

    /// <summary>The largest x any box reaches: streamlines that get there have left through the downstream face.</summary>
    public double OutletX => grids.Max(g => g.XMax);

    /// <summary>
    /// The tip-vortex core: in the finest box that holds <paramref name="tip"/>, the Q-criterion maximum of each cross-flow plane
    /// from <paramref name="tip"/>'s x downstream, the first plane searched whole and each next one near the last core, until Q at the
    /// core falls under a fiftieth of its first value or the core reaches the box's side. Q = ½(‖Ω‖² − ‖S‖²) from central differences.
    /// CoreStrength is the circulation inside the core (Q &gt; 0), Σ ω_x dA over the core's Q &gt; 0 nodes at the first plane, as measured: not
    /// the vortex's total circulation and never scaled toward it (Ruling 334 T4-3). The radius is that of the area where
    /// Q exceeds half its peak, at the median plane. Null when no plane has Q &gt; 0 there. On a half model the port core is the mirror.
    /// </summary>
    public IReadOnlyList<FlowVortexRibbon3D> TipCores(FlowPoint3D tip, CancellationToken cancellation = default)
    {
        var grid = grids.FirstOrDefault(g => g.Contains(tip.X, Math.Abs(tip.Y), tip.Z) || g.ContainsPlane(tip.X, Math.Abs(tip.Y), tip.Z));
        if (grid is null) return [];
        var core = grid.MarchCore(tip.X, cancellation);
        if (core is null) return [];
        var (points, gamma, radius) = core.Value;
        var starboard = new FlowVortexRibbon3D("tip-core-starboard", gamma, points, radius);
        if (!IsHalfModel) return [starboard];
        var port = new FlowVortexRibbon3D("tip-core-port", -gamma, points.Select(pt => pt with { Y = -pt.Y }).ToList(), radius);
        return [starboard, port];
    }

    /// <summary>One uniform box: its node lattice, recovered from the sampled coordinates, and the velocity at each node.</summary>
    private sealed class Grid
    {
        public double X0, Y0, Z0, Hx, Hy, Hz;
        public int Nx, Ny, Nz;
        private float[] u = [], v = [], w = [];
        private bool[] present = [];

        public double MinSpacing => Math.Min(Hx, Math.Min(Hy, Hz));
        public double XMax => X0 + (Nx - 1) * Hx;

        public static Grid Parse(string text, string name)
        {
            var rows = new List<double[]>();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 6) throw new ContractError("STU-FLOW-INPUT", name + " has a row without a velocity.");
                var row = new double[6];
                for (int i = 0; i < 6; i++)
                    if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out row[i]) || !double.IsFinite(row[i]))
                        throw new ContractError("STU-FLOW-INPUT", name + " has a row that is not all numbers.");
                rows.Add(row);
            }
            return FromRows(rows, name);
        }

        public static Grid FromRows(IReadOnlyList<double[]> rows, string name)
        {
            if (rows.Count < 8) throw new ContractError("STU-FLOW-INPUT", name + " has too few points to be a box.");
            var (x0, hx, nx) = Axis(rows, 0, name);
            var (y0, hy, ny) = Axis(rows, 1, name);
            var (z0, hz, nz) = Axis(rows, 2, name);
            var grid = new Grid { X0 = x0, Y0 = y0, Z0 = z0, Hx = hx, Hy = hy, Hz = hz, Nx = nx, Ny = ny, Nz = nz };
            long count = (long)nx * ny * nz;
            if (count > 50_000_000) throw new ContractError("STU-FLOW-INPUT", name + " is too large a box.");
            grid.u = new float[count];
            grid.v = new float[count];
            grid.w = new float[count];
            grid.present = new bool[count];
            foreach (var r in rows)
            {
                int i = (int)Math.Round((r[0] - x0) / hx), j = (int)Math.Round((r[1] - y0) / hy), k = (int)Math.Round((r[2] - z0) / hz);
                long n = grid.Index(i, j, k);
                (grid.u[n], grid.v[n], grid.w[n]) = ((float)r[3], (float)r[4], (float)r[5]);
                grid.present[n] = true;
            }
            return grid;
        }

        /// <summary>The axis' first node, spacing and node count: the distinct coordinates (to a millionth of the box) are equally spaced.</summary>
        private static (double Origin, double Spacing, int Count) Axis(IReadOnlyList<double[]> rows, int axis, string name)
        {
            var values = rows.Select(r => r[axis]).Order().ToList();
            double min = values[0], max = values[^1], tolerance = Math.Max(1e-12, (max - min) * 1e-6);
            double spacing = double.PositiveInfinity, last = min;
            foreach (double value in values)
            {
                if (value - last > tolerance) spacing = Math.Min(spacing, value - last);
                if (value - last > tolerance) last = value;
            }
            if (!double.IsFinite(spacing)) throw new ContractError("STU-FLOW-INPUT", name + " is flat along one axis; it is not a box.");
            return (min, spacing, (int)Math.Round((max - min) / spacing) + 1);
        }

        private long Index(int i, int j, int k) => ((long)k * Ny + j) * Nx + i;

        public bool Contains(double x, double y, double z) =>
            x >= X0 && y >= Y0 && z >= Z0 && x <= X0 + (Nx - 1) * Hx && y <= Y0 + (Ny - 1) * Hy && z <= Z0 + (Nz - 1) * Hz;

        /// <summary>True when the point's cross-flow plane lies in the box and the point is within one box width of it (the tip is often at the box's inner edge).</summary>
        public bool ContainsPlane(double x, double y, double z) =>
            x >= X0 && x <= XMax && Math.Abs(y - Math.Clamp(y, Y0, Y0 + (Ny - 1) * Hy)) <= (Ny - 1) * Hy
            && Math.Abs(z - Math.Clamp(z, Z0, Z0 + (Nz - 1) * Hz)) <= (Nz - 1) * Hz;

        public bool TryVelocity(double x, double y, double z, out (double U, double V, double W) velocity)
        {
            velocity = default;
            double fx = (x - X0) / Hx, fy = (y - Y0) / Hy, fz = (z - Z0) / Hz;
            if (!(fx >= 0 && fy >= 0 && fz >= 0 && fx <= Nx - 1 && fy <= Ny - 1 && fz <= Nz - 1)) return false;
            int i = Math.Min((int)fx, Nx - 2), j = Math.Min((int)fy, Ny - 2), k = Math.Min((int)fz, Nz - 2);
            double tx = fx - i, ty = fy - j, tz = fz - k;
            double su = 0, sv = 0, sw = 0;
            for (int c = 0; c < 8; c++)
            {
                int di = c & 1, dj = (c >> 1) & 1, dk = (c >> 2) & 1;
                double weight = (di == 1 ? tx : 1 - tx) * (dj == 1 ? ty : 1 - ty) * (dk == 1 ? tz : 1 - tz);
                long n = Index(i + di, j + dj, k + dk);
                su += weight * u[n];
                sv += weight * v[n];
                sw += weight * w[n];
            }
            velocity = (su, sv, sw);
            return true;
        }

        /// <summary>Q and the streamwise vorticity at an interior node, by central differences; NaN when the stencil touches the wing (a missing node).</summary>
        private (double Q, double OmegaX) QAt(int i, int j, int k)
        {
            var g = new double[3, 3];
            Span<double> h = [Hx, Hy, Hz];
            for (int axis = 0; axis < 3; axis++)
            {
                long plus = axis switch { 0 => Index(i + 1, j, k), 1 => Index(i, j + 1, k), _ => Index(i, j, k + 1) };
                long minus = axis switch { 0 => Index(i - 1, j, k), 1 => Index(i, j - 1, k), _ => Index(i, j, k - 1) };
                if (!present[plus] || !present[minus]) return (double.NaN, double.NaN);
                g[0, axis] = (u[plus] - u[minus]) / (2 * h[axis]);
                g[1, axis] = (v[plus] - v[minus]) / (2 * h[axis]);
                g[2, axis] = (w[plus] - w[minus]) / (2 * h[axis]);
            }
            double rotation = 0, strain = 0;
            for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                {
                    double sym = (g[a, b] + g[b, a]) / 2, anti = (g[a, b] - g[b, a]) / 2;
                    strain += sym * sym;
                    rotation += anti * anti;
                }
            return (0.5 * (rotation - strain), g[2, 1] - g[1, 2]);
        }

        public (List<FlowPoint3D> Points, double Gamma, double Radius)? MarchCore(double fromX, CancellationToken cancellation)
        {
            int i0 = Math.Max(1, (int)Math.Ceiling((fromX - X0) / Hx));
            if (i0 > Nx - 2 || Ny < 3 || Nz < 3) return null;
            var points = new List<FlowPoint3D>();
            var radii = new List<double>();
            double gamma = 0, firstQ = 0;
            (int J, int K)? last = null;
            int reach = 3;
            for (int i = i0; i <= Nx - 2; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                int j0 = last is { } l ? Math.Max(1, l.J - reach) : 1, j1 = last is { } l1 ? Math.Min(Ny - 2, l1.J + reach) : Ny - 2;
                int k0 = last is { } m ? Math.Max(1, m.K - reach) : 1, k1 = last is { } m1 ? Math.Min(Nz - 2, m1.K + reach) : Nz - 2;
                (int J, int K, double Q) best = (-1, -1, 0);
                for (int j = j0; j <= j1; j++)
                    for (int k = k0; k <= k1; k++)
                    {
                        double q = QAt(i, j, k).Q;
                        if (q > best.Q) best = (j, k, q);
                    }
                if (best.J < 0) break;
                if (points.Count == 0) firstQ = best.Q;
                else if (best.Q < firstQ / 50) break;
                // At the side of the box the maximum may lie outside it: the core has left the sampled region.
                if (best.J == 1 || best.J == Ny - 2 || best.K == 1 || best.K == Nz - 2) break;
                double dy = Vertex(QAt(i, best.J - 1, best.K).Q, best.Q, QAt(i, best.J + 1, best.K).Q);
                double dz = Vertex(QAt(i, best.J, best.K - 1).Q, best.Q, QAt(i, best.J, best.K + 1).Q);
                points.Add(new FlowPoint3D(X0 + i * Hx, Y0 + (best.J + dy) * Hy, Z0 + (best.K + dz) * Hz));

                int ring = 6;
                double half = 0, circulation = 0;
                for (int j = Math.Max(1, best.J - ring); j <= Math.Min(Ny - 2, best.J + ring); j++)
                    for (int k = Math.Max(1, best.K - ring); k <= Math.Min(Nz - 2, best.K + ring); k++)
                    {
                        var (q, omega) = QAt(i, j, k);
                        if (q > best.Q / 2) half += Hy * Hz;
                        if (q > 0) circulation += omega * Hy * Hz;
                    }
                radii.Add(Math.Sqrt(half / Math.PI));
                if (points.Count == 1) gamma = circulation;
                last = (best.J, best.K);
            }
            if (points.Count < 2) return null;
            radii.Sort();
            return (points, gamma, radii[radii.Count / 2]);
        }

        /// <summary>The sub-node offset of a parabola's vertex through three equally spaced values (0 when they do not bend down).</summary>
        private static double Vertex(double minus, double centre, double plus)
        {
            double curvature = minus - 2 * centre + plus;
            return curvature < 0 ? Math.Clamp(0.5 * (minus - plus) / curvature, -0.5, 0.5) : 0;
        }
    }
}
