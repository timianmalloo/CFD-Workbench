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

    /// <summary>Three times each cell's volume, and the centres of every face and cell: filled only when they are asked for, since they are longer than the mesh.</summary>
    internal double[] TripleVolumes { get; private init; } = [];
    internal double[] FaceCentres { get; private init; } = [];
    internal double[] CellCentres { get; private init; } = [];
    /// <summary>What the walk itself held beside the mesh, in bytes.</summary>
    internal long WorkingBytes { get; private init; }
    /// <summary>The centres of the smallest cell and of the worst faces by angle, skewness and weight, for <see cref="Places"/>.</summary>
    private (Point3 Smallest, Point3 Angle, Point3 Skewness, Point3 Weight) Centres { get; init; }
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

    /// <summary>
    /// Walks the mesh in blocks of cells, so that it needs memory for a few of its sections and not for all (a mesh of 12 million cells is solved on a
    /// computer that holds it once). A face joins its owner's block to the same block or the next one: a block is at least as long as the largest step
    /// from an owner to its neighbour (952,000 cells there), so only numbers of cells are kept and a face is worked out again where it is needed. Each
    /// sum is taken in the order of the faces, so the numbers are those of one walk over the whole mesh.
    /// <paramref name="keepFields"/>: also gives the volumes and centres of every cell and face.
    /// </summary>
    public static StructuredMeshQuality Measure(StructuredWingMeshData m, CancellationToken cancellation = default, bool keepFields = false)
    {
        ArgumentNullException.ThrowIfNull(m);
        int nf = m.Faces, nc = m.Cells, ni = m.Neighbour.Length;
        var parallel = new ParallelOptions { CancellationToken = cancellation };
        const int Chunks = 64, LeastBlock = 1 << 14, Batch = 1 << 15;
        static (int From, int To) Range(int chunk, int count) => ((int)((long)count * chunk / Chunks), (int)((long)count * (chunk + 1) / Chunks));

        double tip = 0, leX = double.MaxValue, leZ = 0;
        var wing = m.Patches.Single(p => p.Name == "wing");
        for (int i = m.FaceStart[wing.Start]; i < m.FaceStart[wing.Start + wing.Count]; i++) tip = Math.Max(tip, m.Y[m.FaceNodes[i]]);
        for (int i = m.FaceStart[wing.Start]; i < m.FaceStart[wing.Start + wing.Count]; i++)
            if (m.FaceNodes[i] is var p && m.Y[p] == tip && m.X[p] < leX) { leX = m.X[p]; leZ = m.Z[p]; }

        int step = 0;
        bool ordered = true;
        for (int f = 0; f < ni; f++)
        {
            step = Math.Max(step, m.Neighbour[f] - m.Owner[f]);
            ordered &= m.Neighbour[f] >= m.Owner[f] && (f == 0 || m.Owner[f] >= m.Owner[f - 1]);
        }
        int size = ordered ? Math.Min(nc, Math.Max(step, LeastBlock)) : nc;   // a mesh in another order is one block
        int blocks = size == 0 ? 0 : (nc + size - 1) / size, window = blocks > 1 ? 2 * size : size;

        // The faces of each block: the inner ones lie together, those on the boundary are listed block by block in their own order.
        var innerFrom = new int[blocks + 1];
        for (int f = 0; ordered && f < ni; f++) innerFrom[m.Owner[f] / size + 1]++;
        if (!ordered && blocks > 0) innerFrom[1] = ni;
        var edgeFrom = new int[blocks + 1];
        for (int f = ni; f < nf; f++) edgeFrom[m.Owner[f] / size + 1]++;
        for (int b = 0; b < blocks; b++) { innerFrom[b + 1] += innerFrom[b]; edgeFrom[b + 1] += edgeFrom[b]; }
        var edges = new int[nf - ni];
        var next = edgeFrom[..blocks];
        for (int f = ni; f < nf; f++) edges[next[m.Owner[f] / size]++] = f;

        // Centre and area vector of the faces in hand; the centres of the cells of this block and the one before; the estimates of those of this one and the next.
        double[] fc = new double[3 * Batch], fa = new double[3 * Batch];
        double[] est = new double[3 * window], closed = new double[3 * window], cc = new double[3 * window], vol = new double[size];
        var count = new int[window];
        double[] allVolumes = new double[keepFields ? nc : 0], allFaces = new double[keepFields ? 3 * nf : 0], allCells = new double[keepFields ? 3 * nc : 0];

        int nonPositive = 0;
        double minVolume = double.PositiveInfinity;
        int noVolume = -1, smallest = 0;
        Point3 smallestAt = default;
        var aspect = new Worst(0, 0);
        var all = new FaceWorst { LowWeight = new Worst(-1, 0) };
        var parts = new FaceWorst[Chunks];

        // Gives each face to take, in order, with its place in fc and fa. Inner faces whose neighbour lies before the cell named least are left out.
        void Walk(int from, int to, bool onEdge, int least, Action<int, int> take)
        {
            for (int start = from; start < to; start += Batch)
            {
                int first = start, held = Math.Min(Batch, to - start);
                int Face(int i) => onEdge ? edges[first + i] : first + i;
                Parallel.For(0, Chunks, parallel, chunk =>
                {
                    var (i, end) = Range(chunk, held);
                    for (; i < end; i++) if (onEdge || m.Neighbour[first + i] >= least) FaceGeometry(m, Face(i), fc, fa, i);
                });
                for (int i = 0; i < held; i++) if (onEdge || m.Neighbour[first + i] >= least) take(Face(i), i);
            }
        }
        void Add(int c, int i)
        {
            for (int d = 0; d < 3; d++) { est[3 * c + d] += fc[3 * i + d]; closed[3 * c + d] += Math.Abs(fa[3 * i + d]); }
            count[c]++;
        }
        // e: the cell among the estimates, whose first is this block's; to: among the centres, whose first is that of the block before.
        void Pyramid(int e, int to, int i, double sign)
        {
            double v = sign * (fa[3 * i] * (fc[3 * i] - est[3 * e]) + fa[3 * i + 1] * (fc[3 * i + 1] - est[3 * e + 1]) + fa[3 * i + 2] * (fc[3 * i + 2] - est[3 * e + 2]));
            for (int d = 0; d < 3; d++) cc[3 * to + d] += v * (0.75 * fc[3 * i + d] + 0.25 * est[3 * e + d]);
            vol[e] += v;
        }
        // The inner faces of a block whose both sides have their centres now.
        void Judge(int from, int to, int firstCell)
        {
            Parallel.For(0, Chunks, parallel, chunk =>
            {
                var (a, b) = Range(chunk, to - from);
                var w = new FaceWorst { LowWeight = new Worst(-1, 0) };
                double[] centre = new double[3], area = new double[3];
                for (int f = from + a; f < from + b; f++)
                {
                    FaceGeometry(m, f, centre, area, 0);
                    InnerFace(m, f, centre, area, 0, cc, firstCell, tip, leX, leZ, ref w);
                    if (FaceTetsBad(m, f, centre, 0, cc, firstCell)) w.Tets++;
                }
                parts[chunk] = w;
            });
            // Each part keeps its first worst face, and the parts are read in order, so the answer is that of one walk over the faces.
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
        }

        for (int b = 0; b < blocks; b++)
        {
            cancellation.ThrowIfCancellationRequested();
            int cells = b * size, held = Math.Min(size, nc - cells), before = b > 0 ? size : 0;   // the centres of the block before stand first
            int earlier = innerFrom[Math.Max(0, b - 1)], from = innerFrom[b], to = innerFrom[b + 1], on = edgeFrom[b], off = edgeFrom[b + 1];
            Walk(from, to, false, 0, (f, i) => { Add(m.Owner[f] - cells, i); Add(m.Neighbour[f] - cells, i); if (keepFields) Array.Copy(fc, 3 * i, allFaces, 3 * f, 3); });
            Walk(on, off, true, 0, (f, i) => { Add(m.Owner[f] - cells, i); if (keepFields) Array.Copy(fc, 3 * i, allFaces, 3 * f, 3); });
            for (int c = 0; c < held; c++) for (int d = 0; d < 3; d++) est[3 * c + d] /= count[c];

            Walk(earlier, from, false, cells, (f, i) => Pyramid(m.Neighbour[f] - cells, before + m.Neighbour[f] - cells, i, -1));
            Walk(from, to, false, 0, (f, i) =>
            {
                Pyramid(m.Owner[f] - cells, before + m.Owner[f] - cells, i, 1);
                if (m.Neighbour[f] - cells is var c && c < held) Pyramid(c, before + c, i, -1);
            });
            Walk(on, off, true, 0, (f, i) => Pyramid(m.Owner[f] - cells, before + m.Owner[f] - cells, i, 1));

            for (int c = 0; c < held; c++)
            {
                int at = 3 * (before + c);
                if (Math.Abs(vol[c]) > 1e-300) for (int d = 0; d < 3; d++) cc[at + d] /= vol[c];
                else for (int d = 0; d < 3; d++) cc[at + d] = est[3 * c + d];
                double v = vol[c] / 3;
                if (v < minVolume) smallest = cells + c;
                if (smallest == cells + c) smallestAt = new Point3(cc[at], cc[at + 1], cc[at + 2]);
                minVolume = Math.Min(minVolume, v);
                if (double.IsNaN(v) && noVolume < 0) noVolume = cells + c;
                if (!(v > 0)) { nonPositive++; continue; }
                double x = closed[3 * c], y = closed[3 * c + 1], z = closed[3 * c + 2];
                double ar = Math.Max(Math.Max(x, y), z) / (Math.Min(Math.Min(x, y), z) + 1e-150);
                aspect = aspect.Larger(Math.Max(ar, (x + y + z) / 6 / Math.Pow(v, 2.0 / 3.0)), cells + c);
            }
            if (keepFields)
            {
                Array.Copy(vol, 0, allVolumes, cells, held);
                Array.Copy(cc, 3 * before, allCells, 3 * cells, 3 * held);
            }
            Walk(on, off, true, 0, (f, i) => { if (FaceTetsBad(m, f, fc, i, cc, cells - before)) all.Tets++; });
            if (b > 0) Judge(earlier, from, cells - before);
            if (b == blocks - 1) { Judge(from, to, cells - before); break; }

            // This block becomes the one before.
            if (b > 0) Array.Copy(cc, 3 * size, cc, 0, 3 * size);
            Array.Clear(cc, 3 * size, 3 * size);
            Array.Clear(vol);
            foreach (var kept in new[] { est, closed })
            {
                Array.Copy(kept, 3 * size, kept, 0, 3 * size);
                Array.Clear(kept, 3 * size, 3 * size);
            }
            Array.Copy(count, size, count, 0, size);
            Array.Clear(count, size, size);
        }

        Point3 CentreOf(int f)
        {
            double[] centre = new double[3], area = new double[3];
            if (f < nf) FaceGeometry(m, f, centre, area, 0);
            return new Point3(centre[0], centre[1], centre[2]);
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
            WorkingBytes = 8L * (fc.Length + fa.Length + est.Length + closed.Length + cc.Length + vol.Length) + 4L * (count.Length + edges.Length + innerFrom.Length + edgeFrom.Length + next.Length),
            NotNumbers = notNumbers, TripleVolumes = allVolumes, FaceCentres = allFaces, CellCentres = allCells, AspectCell = aspect.At, SmallestCell = smallest, OuterTipFaces = all.OuterFaces, CornerFaces = all.CornerFaces,
            Faces = (all.Angle.At, all.Skew.At, all.LowWeight.At, all.Outer.At, all.Corner.At), Tip = (tip, leX, leZ),
            Centres = (smallestAt, CentreOf(all.Angle.At), CentreOf(all.Skew.At), CentreOf(all.LowWeight.At))
        };
    }

    /// <summary>The places of the worst cells and faces on this wing, under the names that the gate gives its failures.</summary>
    public IReadOnlyList<MeshMeasurePlace> Places(byte[] source)
    {
        var (y, _, _) = Tip;
        return
        [
            .. new[]
            {
                At("MinCellVolume", MinCellVolume, Centres.Smallest), At("MaxNonOrthogonalityDeg", MaxNonOrthogonality, Centres.Angle), At("MaxInternalSkewness", MaxSkewness, Centres.Skewness),
                At("MaxBoundarySkewness", MaxSkewness, Centres.Skewness), At("MinFaceWeight", MinWeight, Centres.Weight)
            }.OfType<MeshMeasurePlace>()
        ];
        // A place whose centre is no number is none, and the record then says that it was not recorded.
        MeshMeasurePlace? At(string measure, double value, Point3 p) => double.IsFinite(value) && double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z)
            ? new(measure, value, PlaceOf(source, y, p.X, p.Y, p.Z)) : null;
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

    private static void FaceGeometry(StructuredWingMeshData m, int f, double[] fc, double[] fa, int at)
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
        if (sa < 1e-150) { fc[3 * at] = cx; fc[3 * at + 1] = cy; fc[3 * at + 2] = cz; }
        else { fc[3 * at] = ax / (3 * sa); fc[3 * at + 1] = ay / (3 * sa); fc[3 * at + 2] = az / (3 * sa); }
        fa[3 * at] = 0.5 * sx; fa[3 * at + 1] = 0.5 * sy; fa[3 * at + 2] = 0.5 * sz;
    }

    private static void InnerFace(StructuredWingMeshData m, int f, double[] fc, double[] fa, int at, double[] cc, int firstCell, double tip, double leX, double leZ, ref FaceWorst worst)
    {
        int o = m.Owner[f] - firstCell, nb = m.Neighbour[f] - firstCell;
        double dx = cc[3 * nb] - cc[3 * o], dy = cc[3 * nb + 1] - cc[3 * o + 1], dz = cc[3 * nb + 2] - cc[3 * o + 2];
        double ax = fa[3 * at], ay = fa[3 * at + 1], az = fa[3 * at + 2], area = Math.Sqrt(ax * ax + ay * ay + az * az);
        double cos = (dx * ax + dy * ay + dz * az) / (Math.Sqrt(dx * dx + dy * dy + dz * dz) * area + 1e-300);
        double angle = Math.Acos(Math.Clamp(cos, -1, 1)) / PlacementRule.RadiansPerDegree;
        worst.Angle = worst.Angle.Larger(angle, f);
        if (Math.Abs(ay) > Math.Abs(ax) + Math.Abs(az) && Math.Abs(fc[3 * at + 1] - tip) < 0.01 && Math.Abs(fc[3 * at + 2]) > 0.1)
        {
            worst.Outer = worst.Outer.Larger(angle, f);
            worst.OuterFaces++;
        }
        if (Math.Abs(ay) > 0.7 * area && Math.Abs(fc[3 * at + 1] - tip) < 0.003
            && Math.Sqrt((fc[3 * at] - leX) * (fc[3 * at] - leX) + (fc[3 * at + 2] - leZ) * (fc[3 * at + 2] - leZ)) < 0.0125)
        {
            worst.Corner = worst.Corner.Larger(angle, f);
            worst.CornerFaces++;
        }
        double dOwn = ax * (fc[3 * at] - cc[3 * o]) + ay * (fc[3 * at + 1] - cc[3 * o + 1]) + az * (fc[3 * at + 2] - cc[3 * o + 2]);
        double dNei = ax * (cc[3 * nb] - fc[3 * at]) + ay * (cc[3 * nb + 1] - fc[3 * at + 1]) + az * (cc[3 * nb + 2] - fc[3 * at + 2]);
        double w = dNei / (dOwn + dNei);
        worst.LowWeight = worst.LowWeight.Larger(-Math.Min(w, 1 - w), f);
        // faceSkewness: the miss of the centre line on the face, over the face's reach along the miss (or 0.2 |d|).
        double px = fc[3 * at] - cc[3 * o], py = fc[3 * at + 1] - cc[3 * o + 1], pz = fc[3 * at + 2] - cc[3 * o + 2];
        double t = (ax * px + ay * py + az * pz) / (ax * dx + ay * dy + az * dz + 1e-300);
        double svx = px - t * dx, svy = py - t * dy, svz = pz - t * dz, sv = Math.Sqrt(svx * svx + svy * svy + svz * svz);
        double reach = 0.2 * Math.Sqrt(dx * dx + dy * dy + dz * dz) + 1e-300;
        if (sv > 0)
            for (int i = m.FaceStart[f]; i < m.FaceStart[f + 1]; i++)
            {
                int p = m.FaceNodes[i];
                reach = Math.Max(reach, Math.Abs((svx * (m.X[p] - fc[3 * at]) + svy * (m.Y[p] - fc[3 * at + 1]) + svz * (m.Z[p] - fc[3 * at + 2])) / sv));
            }
        worst.Skew = worst.Skew.Larger(sv / reach, f);
    }

    // polyMeshTetDecomposition::checkFaceTets: the face-centre tets of each side, then a base point shared by both sides.
    private static bool FaceTetsBad(StructuredWingMeshData m, int f, double[] fc, int at, double[] cc, int firstCell)
    {
        const double tol = 1e-15;
        int s = m.FaceStart[f], n = m.FaceStart[f + 1] - s, o = m.Owner[f] - firstCell, nb = f < m.Neighbour.Length ? m.Neighbour[f] - firstCell : -1;
        (double, double, double) P(int i) { int p = m.FaceNodes[s + i]; return (m.X[p], m.Y[p], m.Z[p]); }
        var fcen = (fc[3 * at], fc[3 * at + 1], fc[3 * at + 2]);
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
    internal static double Quality((double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c, (double X, double Y, double Z) d)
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
