namespace CfdWorkbench.Core.CfdRun;

/// <summary>Where the mesh in memory has its worst value of a measure of the gate, and that value.</summary>
public sealed record MeshMeasurePlace(string Measure, double Value, CfdMeshPlace Place);

/// <summary>
/// OpenFOAM ESI's geometry (primitiveMesh face and cell centres) and the measures its checkMesh prints, for a structured wing mesh still in
/// memory (FR-083 step 0): what the mesh gate will read, known before a file is written. The two tilts are no limit of the gate; they warn.
/// </summary>
public sealed class StructuredMeshQuality
{
    public const double MaxAspectRatioLimit = 1000.0;
    /// <summary>
    /// Above these a wing is solved and the run says so. Neither is a quality limit with a source: they lie between meshes that solved and one
    /// that stalled (run 47d0be24, outer cells at 58 degrees).
    /// </summary>
    public const double OuterTiltWarningDegrees = 35.0, CornerTiltWarningDegrees = 30.0;

    public int NonPositiveVolumes { get; private init; }
    public double MinCellVolume { get; private init; }
    public double MaxNonOrthogonality { get; private init; }
    public int FaceTetFailures { get; private init; }
    public double MaxAspectRatio { get; private init; }
    public double MinWeight { get; private init; }
    public double MaxSkewness { get; private init; }
    /// <summary>The largest angle between a spanwise face and its line of centres, in the outer cells within 10 mm of the tip's plane.</summary>
    public double OuterTipTilt { get; private init; }
    /// <summary>The same angle at the tip's leading-edge corner.</summary>
    public double CornerTilt { get; private init; }
    /// <summary>How many faces each of the two looked at. With none its angle is 0 and says nothing.</summary>
    public int OuterTipFaces { get; private init; }
    public int CornerFaces { get; private init; }
    /// <summary>The two angles as a run records them: no number where no face was looked at, or where the angle is none.</summary>
    public CfdCellLean Lean => new(Reading(OuterTipTilt, OuterTipFaces), Reading(CornerTilt, CornerFaces));

    private static CfdLeanReading Reading(double degrees, int faces) => new(faces > 0 && double.IsFinite(degrees) ? degrees : null, faces);
    /// <summary>Each measure that is no number, with the first cell or face of it. A mesh with any has failed.</summary>
    public IReadOnlyList<string> NotNumbers { get; private init; } = [];

    internal double[] TripleVolumes { get; private init; } = [];
    internal double[] FaceCentres { get; private init; } = [];
    internal double[] CellCentres { get; private init; } = [];
    internal int AspectCell { get; private init; }
    internal int SmallestCell { get; private init; }
    internal (int NonOrthogonality, int Skewness, int Weight, int OuterTilt, int CornerTilt) Faces { get; private init; }
    /// <summary>The tip's plane (y) and its leading edge (x, z), in metres.</summary>
    internal (double Y, double LeX, double LeZ) Tip { get; private init; }

    private readonly record struct Worst(double Value, int At)
    {
        // A NaN loses every comparison, so the first one is kept: the measure is then no number, and At is its place.
        internal Worst Larger(double value, int at) =>
            double.IsNaN(Value) || (!double.IsNaN(value) && !(value > Value)) ? this : new Worst(value, at);
        internal Worst Larger(Worst other) => Larger(other.Value, other.At);
    }

    private struct FaceWorst
    {
        internal Worst Angle, Skew, LowWeight, Outer, Corner;
        internal int Tets, OuterFaces, CornerFaces;
    }

    public static StructuredMeshQuality Measure(StructuredWingMeshData m, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(m);
        int nf = m.Faces, nc = m.Cells, ni = m.Neighbour.Length;
        var parallel = new ParallelOptions { CancellationToken = cancellation };
        const int Chunks = 64;
        static (int From, int To) Range(int chunk, int count) => ((int)((long)count * chunk / Chunks), (int)((long)count * (chunk + 1) / Chunks));
        var fc = new double[3 * nf];
        var fa = new double[3 * nf];
        Parallel.For(0, Chunks, parallel, chunk =>
        {
            var (from, to) = Range(chunk, nf);
            for (int f = from; f < to; f++) FaceGeometry(m, f, fc, fa);
        });
        var est = new double[3 * nc];
        var count = new int[nc];
        var closed = new double[3 * nc];
        void Add(int c, int f)
        {
            for (int d = 0; d < 3; d++) { est[3 * c + d] += fc[3 * f + d]; closed[3 * c + d] += Math.Abs(fa[3 * f + d]); }
            count[c]++;
        }
        for (int f = 0; f < nf; f++) { Add(m.Owner[f], f); if (f < ni) Add(m.Neighbour[f], f); }
        for (int c = 0; c < nc; c++) for (int d = 0; d < 3; d++) est[3 * c + d] /= count[c];
        cancellation.ThrowIfCancellationRequested();
        var cc = new double[3 * nc];
        var vol = new double[nc];
        void Pyramid(int c, int f, double sign)
        {
            double v = sign * (fa[3 * f] * (fc[3 * f] - est[3 * c]) + fa[3 * f + 1] * (fc[3 * f + 1] - est[3 * c + 1]) + fa[3 * f + 2] * (fc[3 * f + 2] - est[3 * c + 2]));
            for (int d = 0; d < 3; d++) cc[3 * c + d] += v * (0.75 * fc[3 * f + d] + 0.25 * est[3 * c + d]);
            vol[c] += v;
        }
        for (int f = 0; f < nf; f++) { Pyramid(m.Owner[f], f, 1); if (f < ni) Pyramid(m.Neighbour[f], f, -1); }
        cancellation.ThrowIfCancellationRequested();
        int nonPositive = 0;
        double minVolume = double.PositiveInfinity;
        int noVolume = -1, smallest = 0;
        var aspect = new Worst(0, 0);
        for (int c = 0; c < nc; c++)
        {
            if (Math.Abs(vol[c]) > 1e-300) for (int d = 0; d < 3; d++) cc[3 * c + d] /= vol[c];
            else for (int d = 0; d < 3; d++) cc[3 * c + d] = est[3 * c + d];
            double v = vol[c] / 3;
            if (v < minVolume) smallest = c;
            minVolume = Math.Min(minVolume, v);
            if (double.IsNaN(v) && noVolume < 0) noVolume = c;
            if (!(v > 0)) { nonPositive++; continue; }
            double a = closed[3 * c], b = closed[3 * c + 1], e = closed[3 * c + 2];
            double ar = Math.Max(Math.Max(a, b), e) / (Math.Min(Math.Min(a, b), e) + 1e-150);
            aspect = aspect.Larger(Math.Max(ar, (a + b + e) / 6 / Math.Pow(v, 2.0 / 3.0)), c);
        }

        double tip = 0, leX = double.MaxValue, leZ = 0;
        var wing = m.Patches.Single(p => p.Name == "wing");
        for (int i = m.FaceStart[wing.Start]; i < m.FaceStart[wing.Start + wing.Count]; i++) tip = Math.Max(tip, m.Y[m.FaceNodes[i]]);
        for (int i = m.FaceStart[wing.Start]; i < m.FaceStart[wing.Start + wing.Count]; i++)
            if (m.FaceNodes[i] is var p && m.Y[p] == tip && m.X[p] < leX) { leX = m.X[p]; leZ = m.Z[p]; }

        // Each part keeps its first worst face, and the parts are read in order, so the answer is that of one walk over the faces.
        var parts = new FaceWorst[Chunks];
        Parallel.For(0, Chunks, parallel, chunk =>
        {
            var (from, to) = Range(chunk, nf);
            var w = new FaceWorst { LowWeight = new Worst(-1, 0) };
            for (int f = from; f < to; f++)
            {
                if (f < ni) InnerFace(m, f, fc, fa, cc, tip, leX, leZ, ref w);
                if (FaceTetsBad(m, f, fc, cc)) w.Tets++;
            }
            parts[chunk] = w;
        });
        var all = new FaceWorst { LowWeight = new Worst(-1, 0) };
        foreach (var w in parts)
        {
            all.Angle = all.Angle.Larger(w.Angle);
            all.Skew = all.Skew.Larger(w.Skew);
            all.LowWeight = all.LowWeight.Larger(w.LowWeight);
            all.Outer = all.Outer.Larger(w.Outer);
            all.Corner = all.Corner.Larger(w.Corner);
            all.Tets += w.Tets;
            all.OuterFaces += w.OuterFaces;
            all.CornerFaces += w.CornerFaces;
        }
        var notNumbers = new List<string>();
        void Named(string measure, double value, string place, int at) { if (double.IsNaN(value)) notNumbers.Add($"{measure} is not a number at {place} {at}"); }
        Named(nameof(MinCellVolume), minVolume, "cell", noVolume);
        Named(nameof(MaxAspectRatio), aspect.Value, "cell", aspect.At);
        Named(nameof(MaxNonOrthogonality), all.Angle.Value, "face", all.Angle.At);
        Named(nameof(MaxSkewness), all.Skew.Value, "face", all.Skew.At);
        Named(nameof(MinWeight), all.LowWeight.Value, "face", all.LowWeight.At);
        Named(nameof(OuterTipTilt), all.Outer.Value, "face", all.Outer.At);
        Named(nameof(CornerTilt), all.Corner.Value, "face", all.Corner.At);
        return new StructuredMeshQuality
        {
            NonPositiveVolumes = nonPositive, MinCellVolume = minVolume, MaxNonOrthogonality = all.Angle.Value, FaceTetFailures = all.Tets, MaxAspectRatio = aspect.Value,
            MinWeight = -all.LowWeight.Value, MaxSkewness = all.Skew.Value, OuterTipTilt = all.Outer.Value, CornerTilt = all.Corner.Value,
            NotNumbers = notNumbers, TripleVolumes = vol, FaceCentres = fc, CellCentres = cc, AspectCell = aspect.At, SmallestCell = smallest, OuterTipFaces = all.OuterFaces, CornerFaces = all.CornerFaces,
            Faces = (all.Angle.At, all.Skew.At, all.LowWeight.At, all.Outer.At, all.Corner.At), Tip = (tip, leX, leZ)
        };
    }

    /// <summary>The places of the worst cells and faces on this wing, under the names that the gate gives its failures.</summary>
    public IReadOnlyList<MeshMeasurePlace> Places(byte[] source)
    {
        var (y, _, _) = Tip;
        return
        [
            At("MinCellVolume", MinCellVolume, CellCentres, SmallestCell), At("MaxNonOrthogonalityDeg", MaxNonOrthogonality, FaceCentres, Faces.NonOrthogonality),
            At("MaxInternalSkewness", MaxSkewness, FaceCentres, Faces.Skewness), At("MaxBoundarySkewness", MaxSkewness, FaceCentres, Faces.Skewness),
            At("MinFaceWeight", MinWeight, FaceCentres, Faces.Weight)
        ];
        MeshMeasurePlace At(string measure, double value, double[] centres, int i) => new(measure, value, PlaceOf(source, y, centres[3 * i], centres[3 * i + 1], centres[3 * i + 2]));
    }

    /// <summary>The part of the foil that a point belongs to: the water beyond the tip, behind or round the wing, or the wall at the nose, the trailing edge, the tip or between.</summary>
    internal static CfdMeshPlace PlaceOf(byte[] source, double tipY, double x, double y, double z)
    {
        // A cell nearer to the wall than this is called by the wall's own part; the layers on the wall are about 4 mm thick.
        const double Near = 0.005, EdgeShare = 0.05;
        double half = Placement.TipOf(source).HalfSpanMeters;
        double[] chord = [.. Enumerable.Range(0, 41).Select(i => i / 40.0)];
        var s = Placement.PlacedSections(source, [Math.Clamp(y / half, 0, 1)], chord)[0];
        double nose = s.Upper[0].X, end = s.Upper[^1].X, share = Math.Clamp((x - nose) / (end - nose), 0, 1);
        int at = (int)Math.Round(share * 40);
        double off = Math.Max(0, Math.Max(z - s.Upper[at].Z, s.Lower[at].Z - z)), ahead = Math.Max(0, nose - x), behind = Math.Max(0, x - end), beyond = y - tipY;
        var (part, away) = beyond > 1e-5 ? ("water beyond the tip", beyond) : behind > Near ? ("water behind", behind)
            : Math.Max(off, ahead) > Near ? ("water round the wing", Math.Max(off, ahead))
            : (share < EdgeShare ? "nose" : share > 1 - EdgeShare ? "trailing edge" : -beyond < Near ? "tip" : "surface", Math.Max(0, -beyond));
        return new CfdMeshPlace(x, y, z, "foil", part, "mesh in memory", away, share);
    }

    private static void FaceGeometry(StructuredWingMeshData m, int f, double[] fc, double[] fa)
    {
        int s = m.FaceStart[f], n = m.FaceStart[f + 1] - s;
        double cx = 0, cy = 0, cz = 0;
        for (int i = 0; i < n; i++) { int p = m.FaceNodes[s + i]; cx += m.X[p]; cy += m.Y[p]; cz += m.Z[p]; }
        cx /= n; cy /= n; cz /= n;
        double sx = 0, sy = 0, sz = 0, sa = 0, ax = 0, ay = 0, az = 0;
        for (int i = 0; i < n; i++)
        {
            int p = m.FaceNodes[s + i], q = m.FaceNodes[s + (i + 1) % n];
            double ex = m.X[q] - m.X[p], ey = m.Y[q] - m.Y[p], ez = m.Z[q] - m.Z[p];
            double gx = cx - m.X[p], gy = cy - m.Y[p], gz = cz - m.Z[p];
            double nx = ey * gz - ez * gy, ny = ez * gx - ex * gz, nz = ex * gy - ey * gx, a = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            sx += nx; sy += ny; sz += nz; sa += a;
            ax += a * (m.X[p] + m.X[q] + cx); ay += a * (m.Y[p] + m.Y[q] + cy); az += a * (m.Z[p] + m.Z[q] + cz);
        }
        if (sa < 1e-150) { fc[3 * f] = cx; fc[3 * f + 1] = cy; fc[3 * f + 2] = cz; }
        else { fc[3 * f] = ax / (3 * sa); fc[3 * f + 1] = ay / (3 * sa); fc[3 * f + 2] = az / (3 * sa); }
        fa[3 * f] = 0.5 * sx; fa[3 * f + 1] = 0.5 * sy; fa[3 * f + 2] = 0.5 * sz;
    }

    private static void InnerFace(StructuredWingMeshData m, int f, double[] fc, double[] fa, double[] cc, double tip, double leX, double leZ, ref FaceWorst worst)
    {
        int o = m.Owner[f], nb = m.Neighbour[f];
        double dx = cc[3 * nb] - cc[3 * o], dy = cc[3 * nb + 1] - cc[3 * o + 1], dz = cc[3 * nb + 2] - cc[3 * o + 2];
        double ax = fa[3 * f], ay = fa[3 * f + 1], az = fa[3 * f + 2], area = Math.Sqrt(ax * ax + ay * ay + az * az);
        double cos = (dx * ax + dy * ay + dz * az) / (Math.Sqrt(dx * dx + dy * dy + dz * dz) * area + 1e-300);
        double angle = Math.Acos(Math.Clamp(cos, -1, 1)) / PlacementRule.RadiansPerDegree;
        worst.Angle = worst.Angle.Larger(angle, f);
        if (Math.Abs(ay) > Math.Abs(ax) + Math.Abs(az) && Math.Abs(fc[3 * f + 1] - tip) < 0.01 && Math.Abs(fc[3 * f + 2]) > 0.1)
        {
            worst.Outer = worst.Outer.Larger(angle, f);
            worst.OuterFaces++;
        }
        if (Math.Abs(ay) > 0.7 * area && Math.Abs(fc[3 * f + 1] - tip) < 0.003
            && Math.Sqrt((fc[3 * f] - leX) * (fc[3 * f] - leX) + (fc[3 * f + 2] - leZ) * (fc[3 * f + 2] - leZ)) < 0.0125)
        {
            worst.Corner = worst.Corner.Larger(angle, f);
            worst.CornerFaces++;
        }
        double dOwn = ax * (fc[3 * f] - cc[3 * o]) + ay * (fc[3 * f + 1] - cc[3 * o + 1]) + az * (fc[3 * f + 2] - cc[3 * o + 2]);
        double dNei = ax * (cc[3 * nb] - fc[3 * f]) + ay * (cc[3 * nb + 1] - fc[3 * f + 1]) + az * (cc[3 * nb + 2] - fc[3 * f + 2]);
        double w = dNei / (dOwn + dNei);
        worst.LowWeight = worst.LowWeight.Larger(-Math.Min(w, 1 - w), f);
        // faceSkewness: the miss of the centre line on the face, over the face's reach along the miss (or 0.2 |d|).
        double px = fc[3 * f] - cc[3 * o], py = fc[3 * f + 1] - cc[3 * o + 1], pz = fc[3 * f + 2] - cc[3 * o + 2];
        double t = (ax * px + ay * py + az * pz) / (ax * dx + ay * dy + az * dz + 1e-300);
        double svx = px - t * dx, svy = py - t * dy, svz = pz - t * dz, sv = Math.Sqrt(svx * svx + svy * svy + svz * svz);
        double reach = 0.2 * Math.Sqrt(dx * dx + dy * dy + dz * dz) + 1e-300;
        if (sv > 0)
            for (int i = m.FaceStart[f]; i < m.FaceStart[f + 1]; i++)
            {
                int p = m.FaceNodes[i];
                reach = Math.Max(reach, Math.Abs((svx * (m.X[p] - fc[3 * f]) + svy * (m.Y[p] - fc[3 * f + 1]) + svz * (m.Z[p] - fc[3 * f + 2])) / sv));
            }
        worst.Skew = worst.Skew.Larger(sv / reach, f);
    }

    // polyMeshTetDecomposition::checkFaceTets: the face-centre tets of each side, then a base point shared by both sides.
    private static bool FaceTetsBad(StructuredWingMeshData m, int f, double[] fc, double[] cc)
    {
        const double tol = 1e-15;
        int s = m.FaceStart[f], n = m.FaceStart[f + 1] - s, o = m.Owner[f], nb = f < m.Neighbour.Length ? m.Neighbour[f] : -1;
        (double, double, double) P(int i) { int p = m.FaceNodes[s + i]; return (m.X[p], m.Y[p], m.Z[p]); }
        var fcen = (fc[3 * f], fc[3 * f + 1], fc[3 * f + 2]);
        var oc = (cc[3 * o], cc[3 * o + 1], cc[3 * o + 2]);
        var nc = nb < 0 ? oc : (cc[3 * nb], cc[3 * nb + 1], cc[3 * nb + 2]);
        for (int i = 0; i < n; i++)
        {
            if (!(Quality(P(i), P((i + 1) % n), fcen, oc) <= -tol)) return true;
            if (nb >= 0 && !(Quality(P(i), P((i + 1) % n), fcen, nc) >= tol)) return true;
        }
        for (int b = 0; b < n; b++)
        {
            double worst = double.MaxValue;
            for (int i = 1; i < n - 1; i++)
            {
                var pa = P((b + i) % n); var pq = P((b + i + 1) % n);
                worst = Math.Min(worst, Quality(oc, P(b), pa, pq));
                if (nb >= 0) worst = Math.Min(worst, Quality(nc, P(b), pq, pa));
            }
            if (double.IsNaN(worst)) return true;
            if (worst > tol) return false;
        }
        return true;
    }

    // tetrahedron::quality: signed volume over 8 / (9 sqrt 3) R^3, R the circumradius.
    private static double Quality((double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c, (double X, double Y, double Z) d)
    {
        double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z, wx = d.X - a.X, wy = d.Y - a.Y, wz = d.Z - a.Z;
        double vol = (ux * (vy * wz - vz * wy) - uy * (vx * wz - vz * wx) + uz * (vx * wy - vy * wx)) / 6.0;
        double uu = ux * ux + uy * uy + uz * uz, vv = vx * vx + vy * vy + vz * vz, ww = wx * wx + wy * wy + wz * wz;
        double ox = uu * (vy * wz - vz * wy) + vv * (wy * uz - wz * uy) + ww * (uy * vz - uz * vy);
        double oy = uu * (vz * wx - vx * wz) + vv * (wz * ux - wx * uz) + ww * (uz * vx - ux * vz);
        double oz = uu * (vx * wy - vy * wx) + vv * (wx * uy - wy * ux) + ww * (ux * vy - uy * vx);
        double r = Math.Abs(vol) < 1e-300 ? 1e300 : Math.Min(Math.Sqrt(ox * ox + oy * oy + oz * oz) / Math.Abs(12 * vol), 1e15);
        return vol / (8.0 / (9.0 * Math.Sqrt(3.0)) * r * r * r + 1e-150);
    }
}
