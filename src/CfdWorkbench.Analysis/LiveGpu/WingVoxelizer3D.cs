using System.Runtime.InteropServices;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.LiveGpu;

/// <summary>GPU surface probe layout (48 bytes, 16-byte aligned) evaluated directly in <c>HarvestProbesKernel</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuSurfaceProbeInput
{
    public float PosX, PosY, PosZ, HVoxel;
    public float NormX, NormY, NormZ, Pad0;
    public float TanX, TanY, TanZ, Pad1;
}

/// <summary>Physical 3D wind-tunnel domain extents in metres.</summary>
internal readonly record struct TunnelDomainBounds(
    double MinX,
    double MaxX,
    double MinY,
    double MaxY,
    double MinZ,
    double MaxZ)
{
    public double SizeX => MaxX - MinX;
    public double SizeY => MaxY - MinY;
    public double SizeZ => MaxZ - MinZ;

    public bool ComfortablyContains(double minLeX, double maxTeX, double halfSpanM, double minWingZ, double maxWingZ, double cRef)
    {
        return minLeX - MinX >= 0.25 * cRef
            && MaxX - maxTeX >= 0.90 * cRef
            && MaxY >= 1.10 * halfSpanM
            && -MinY >= 1.10 * halfSpanM
            && minWingZ - MinZ >= 0.30 * cRef
            && MaxZ - maxWingZ >= 0.30 * cRef
            && SizeX <= 5.5 * (maxTeX - minLeX + cRef)
            && SizeY <= 4.2 * Math.Max(0.05, halfSpanM);
    }
}

/// <summary>Precomputed wall sample coordinates, outward unit normal, chordwise tangent, and panel area weight.</summary>
internal readonly record struct WingSurfaceSampleMeta(
    double Eta,
    double XOverC,
    bool IsUpper,
    double X,
    double Y,
    double Z,
    double Nx,
    double Ny,
    double Nz,
    double LocalChordM,
    double AreaWeightM2);

/// <summary>Output of <see cref="WingVoxelizer3D.Voxelize"/> for one accepted wing geometry.</summary>
internal sealed class WingVoxelizationResult
{
    private const int LutCount = 65;

    private readonly double[] leXStations;
    private readonly double[] teXStations;
    private readonly double[] zUpLut;
    private readonly double[] zLoLut;

    internal WingVoxelizationResult(
        int nx,
        int ny,
        int nz,
        TunnelDomainBounds bounds,
        double halfSpanM,
        double cRef,
        double sRef,
        double minLeX,
        double maxTeX,
        double midZ,
        uint[] solidMask,
        int solidVoxelCount,
        GpuSurfaceProbeInput[] gpuProbes,
        WingSurfaceSampleMeta[] surfaceMeta,
        IReadOnlyList<PlacedSection> positiveDisplaySections,
        double[] positiveDisplayEtas,
        double[] leXStations,
        double[] teXStations,
        double[] zUpLut,
        double[] zLoLut)
    {
        Nx = nx;
        Ny = ny;
        Nz = nz;
        Bounds = bounds;
        Dx = bounds.SizeX / nx;
        Dy = bounds.SizeY / ny;
        Dz = bounds.SizeZ / nz;
        HalfSpanM = halfSpanM;
        CRef = cRef;
        SRef = sRef;
        BRef = 2.0 * halfSpanM;
        MinLeX = minLeX;
        MaxTeX = maxTeX;
        MidZ = midZ;
        SolidMask = solidMask;
        SolidVoxelCount = solidVoxelCount;
        GpuProbes = gpuProbes;
        SurfaceMeta = surfaceMeta;
        PositiveDisplaySections = positiveDisplaySections;
        PositiveDisplayEtas = positiveDisplayEtas;
        this.leXStations = leXStations;
        this.teXStations = teXStations;
        this.zUpLut = zUpLut;
        this.zLoLut = zLoLut;
    }

    public int Nx { get; }
    public int Ny { get; }
    public int Nz { get; }
    public TunnelDomainBounds Bounds { get; }
    public double Dx { get; }
    public double Dy { get; }
    public double Dz { get; }
    public double HalfSpanM { get; }
    public double CRef { get; }
    public double SRef { get; }
    public double BRef { get; }
    public double MinLeX { get; }
    public double MaxTeX { get; }
    public double MidZ { get; }
    public uint[] SolidMask { get; }
    public int SolidVoxelCount { get; }
    public GpuSurfaceProbeInput[] GpuProbes { get; }
    public WingSurfaceSampleMeta[] SurfaceMeta { get; }
    public IReadOnlyList<PlacedSection> PositiveDisplaySections { get; }
    public double[] PositiveDisplayEtas { get; }

    /// <summary>Fast O(1) immersed-shell query used during tracer particle seeding and streamline surface deflection.</summary>
    public bool TryGetSectionEnvelope(double x, double y, out double zCamber, out double halfThickness)
    {
        zCamber = MidZ;
        halfThickness = 0.0;
        double absY = Math.Abs(y);
        if (absY > HalfSpanM || HalfSpanM <= 1e-6)
            return false;

        double eta = Math.Clamp(absY / HalfSpanM, 0.0, 1.0);
        double fSt = eta * (WingVoxelizer3D.VoxelSpanStationCount - 1);
        int s0 = Math.Min(WingVoxelizer3D.VoxelSpanStationCount - 2, (int)fSt);
        int s1 = s0 + 1;
        double tEta = fSt - s0;

        double leX = leXStations[s0] + tEta * (leXStations[s1] - leXStations[s0]);
        double teX = teXStations[s0] + tEta * (teXStations[s1] - teXStations[s0]);
        if (x < leX - 0.35 * Dx || x > teX + 0.35 * Dx)
            return false;

        double chord = Math.Max(1e-5, teX - leX);
        double u = Math.Clamp((x - leX) / chord, 0.0, 1.0);
        double fLut = u * (LutCount - 1);
        int k0 = Math.Min(LutCount - 2, (int)fLut);
        int k1 = k0 + 1;
        double tK = fLut - k0;

        int b0 = s0 * LutCount;
        int b1 = s1 * LutCount;
        double zUp0 = zUpLut[b0 + k0] + tK * (zUpLut[b0 + k1] - zUpLut[b0 + k0]);
        double zLo0 = zLoLut[b0 + k0] + tK * (zLoLut[b0 + k1] - zLoLut[b0 + k0]);
        double zUp1 = zUpLut[b1 + k0] + tK * (zUpLut[b1 + k1] - zUpLut[b1 + k0]);
        double zLo1 = zLoLut[b1 + k0] + tK * (zLoLut[b1 + k1] - zLoLut[b1 + k0]);

        double zUp = zUp0 + tEta * (zUp1 - zUp0);
        double zLo = zLo0 + tEta * (zLo1 - zLo0);
        if (zUp < zLo)
            (zUp, zLo) = (zLo, zUp);

        zCamber = 0.5 * (zUp + zLo);
        halfThickness = Math.Max(0.5 * (zUp - zLo), 0.62 * Dz);
        return true;
    }
}

/// <summary>
/// Parallel (&lt; 8 ms) 3D immersed-boundary wing voxelizer and wall-probe precomputer mapping <c>FoilDSL</c> bytes
/// onto a watertight sub-grid solid mask (<c>bit 0 = IsSolid</c>, <c>bit 1 = WasSolid</c>) plus 754 oriented surface probes.
/// </summary>
internal static class WingVoxelizer3D
{
    public const int VoxelSpanStationCount = 29;
    public const int VoxelChordSampleCount = 33;
    public const int SurfaceChordSampleCount = 29;
    public const int SurfaceProbeCount = 13 * SurfaceChordSampleCount * 2;
    private const int LutCount = 65;

    public static readonly double[] DisplayEtas =
    [
        -0.96, -0.85, -0.70, -0.55, -0.38, -0.20, 0.00,
        0.20, 0.38, 0.55, 0.70, 0.85, 0.96
    ];

    private static readonly double[] VoxelPosEtas = BuildUniformEtas(VoxelSpanStationCount);
    private static readonly double[] PositiveDisplayEtas = DisplayEtas.Where(e => e >= 0.0).OrderBy(e => e).ToArray();

    public static WingVoxelizationResult Voxelize(
        byte[] foilDslBytes,
        int nx,
        int ny,
        int nz,
        uint[]? previousMask = null,
        TunnelDomainBounds? preferredBounds = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        if (nx < 16 || ny < 16 || nz < 16 || nx > 512 || ny > 512 || nz > 512)
            throw new ArgumentOutOfRangeException(nameof(nx), "Grid dimensions must lie within [16, 512] per axis.");

        var (_, rawHalfSpanM) = Placement.TipOf(foilDslBytes);
        double halfSpanM = Math.Max(0.05, rawHalfSpanM);

        var voxelChordXs = Placement.ChordGrid(VoxelChordSampleCount);
        var voxelSections = Placement.PlacedSections(foilDslBytes, VoxelPosEtas, voxelChordXs, cancellation);

        double minLeX = double.PositiveInfinity;
        double maxTeX = double.NegativeInfinity;
        double minWingZ = double.PositiveInfinity;
        double maxWingZ = double.NegativeInfinity;

        var leXStations = new double[VoxelSpanStationCount];
        var teXStations = new double[VoxelSpanStationCount];
        var chordStations = new double[VoxelSpanStationCount];
        var zUpLut = new double[VoxelSpanStationCount * LutCount];
        var zLoLut = new double[VoxelSpanStationCount * LutCount];

        for (int s = 0; s < VoxelSpanStationCount; s++)
        {
            var sec = voxelSections[s];
            double sMinX = double.PositiveInfinity;
            double sMaxX = double.NegativeInfinity;

            for (int k = 0; k < sec.Upper.Count; k++)
            {
                var up = sec.Upper[k];
                var lo = sec.Lower[k];
                if (up.X < sMinX) sMinX = up.X;
                if (lo.X < sMinX) sMinX = lo.X;
                if (up.X > sMaxX) sMaxX = up.X;
                if (lo.X > sMaxX) sMaxX = lo.X;
                if (up.Z < minWingZ) minWingZ = up.Z;
                if (lo.Z < minWingZ) minWingZ = lo.Z;
                if (up.Z > maxWingZ) maxWingZ = up.Z;
                if (lo.Z > maxWingZ) maxWingZ = lo.Z;
            }

            if (sMinX < minLeX) minLeX = sMinX;
            if (sMaxX > maxTeX) maxTeX = sMaxX;

            leXStations[s] = sMinX;
            teXStations[s] = sMaxX;
            chordStations[s] = Math.Max(1e-4, sMaxX - sMinX);

            PopulateSectionZLookup(sec.Upper, sMinX, chordStations[s], zUpLut, s * LutCount);
            PopulateSectionZLookup(sec.Lower, sMinX, chordStations[s], zLoLut, s * LutCount);
        }

        double halfArea = 0.0;
        double dEtaVoxel = 1.0 / (VoxelSpanStationCount - 1);
        for (int s = 0; s < VoxelSpanStationCount - 1; s++)
        {
            halfArea += 0.5 * (chordStations[s] + chordStations[s + 1]) * (dEtaVoxel * halfSpanM);
        }

        double sRef = Math.Max(1e-4, 2.0 * halfArea);
        double cRef = Math.Max(0.02, sRef / (2.0 * halfSpanM));
        double midZ = 0.5 * (minWingZ + maxWingZ);
        double halfTunnelZ = Math.Max(0.85 * cRef, 0.5 * (maxWingZ - minWingZ) + 0.45 * cRef);

        TunnelDomainBounds bounds;
        bool keepLockedDomain = preferredBounds is { } locked
            && locked.ComfortablyContains(minLeX, maxTeX, halfSpanM, minWingZ, maxWingZ, cRef);
        if (keepLockedDomain)
        {
            bounds = preferredBounds!.Value;
        }
        else
        {
            bounds = new TunnelDomainBounds(
                MinX: minLeX - 0.60 * cRef,
                MaxX: maxTeX + 2.20 * cRef,
                MinY: -1.32 * halfSpanM,
                MaxY: +1.32 * halfSpanM,
                MinZ: midZ - halfTunnelZ,
                MaxZ: midZ + halfTunnelZ);
        }

        double dx = bounds.SizeX / nx;
        double dy = bounds.SizeY / ny;
        double dz = bounds.SizeZ / nz;
        double originX = bounds.MinX;
        double originY = bounds.MinY;
        double originZ = bounds.MinZ;

        int nCells = checked(nx * ny * nz);
        uint[] mask = new uint[nCells];
        uint[]? prev = (previousMask is not null && previousMask.Length == nCells && keepLockedDomain) ? previousMask : null;

        double wingBoxMinX = minLeX - 0.40 * dx;
        double wingBoxMaxX = maxTeX + 0.40 * dx;
        double wingBoxMinZ = minWingZ - 1.50 * dz;
        double wingBoxMaxZ = maxWingZ + 1.50 * dz;

        int totalSolid = 0;
        Parallel.For(0, nz, iz =>
        {
            double z = originZ + (iz + 0.5) * dz;
            bool zInBand = z >= wingBoxMinZ && z <= wingBoxMaxZ && iz > 0 && iz < nz - 1;
            int sliceSolid = 0;
            int zOffset = iz * ny * nx;

            for (int iy = 0; iy < ny; iy++)
            {
                double y = originY + (iy + 0.5) * dy;
                double absY = Math.Abs(y);
                bool yInWing = zInBand && absY <= halfSpanM && iy > 0 && iy < ny - 1;
                int rowOffset = zOffset + iy * nx;

                if (!yInWing)
                {
                    if (prev is not null)
                    {
                        for (int ix = 0; ix < nx; ix++)
                        {
                            int cIdx = rowOffset + ix;
                            mask[cIdx] = (prev[cIdx] & 1u) != 0u ? 2u : 0u;
                        }
                    }
                    continue;
                }

                double eta = Math.Clamp(absY / halfSpanM, 0.0, 1.0);
                double fSt = eta * (VoxelSpanStationCount - 1);
                int s0 = Math.Min(VoxelSpanStationCount - 2, (int)fSt);
                int s1 = s0 + 1;
                double tEta = fSt - s0;

                double leX = leXStations[s0] + tEta * (leXStations[s1] - leXStations[s0]);
                double teX = teXStations[s0] + tEta * (teXStations[s1] - teXStations[s0]);
                double chord = Math.Max(1e-5, teX - leX);
                double xLoBound = leX - 0.35 * dx;
                double xHiBound = teX + 0.35 * dx;
                int b0 = s0 * LutCount;
                int b1 = s1 * LutCount;
                double dSpanStationM = Math.Max(1e-4, dEtaVoxel * halfSpanM);

                for (int ix = 0; ix < nx; ix++)
                {
                    int cIdx = rowOffset + ix;
                    uint prevBit = (prev is not null && (prev[cIdx] & 1u) != 0u) ? 2u : 0u;

                    double x = originX + (ix + 0.5) * dx;
                    if (ix == 0 || ix >= nx - 2 || x < wingBoxMinX || x > wingBoxMaxX || x < xLoBound || x > xHiBound)
                    {
                        mask[cIdx] = prevBit;
                        continue;
                    }

                    double u = Math.Clamp((x - leX) / chord, 0.0, 1.0);
                    double fLut = u * (LutCount - 1);
                    int k0 = Math.Min(LutCount - 2, (int)fLut);
                    int k1 = k0 + 1;
                    double tK = fLut - k0;

                    double zUp0 = zUpLut[b0 + k0] + tK * (zUpLut[b0 + k1] - zUpLut[b0 + k0]);
                    double zLo0 = zLoLut[b0 + k0] + tK * (zLoLut[b0 + k1] - zLoLut[b0 + k0]);
                    double zUp1 = zUpLut[b1 + k0] + tK * (zUpLut[b1 + k1] - zUpLut[b1 + k0]);
                    double zLo1 = zLoLut[b1 + k0] + tK * (zLoLut[b1 + k1] - zLoLut[b1 + k0]);

                    double zUp = zUp0 + tEta * (zUp1 - zUp0);
                    double zLo = zLo0 + tEta * (zLo1 - zLo0);
                    if (zUp < zLo)
                        (zUp, zLo) = (zLo, zUp);

                    double zCamber0 = 0.5 * (zUp0 + zLo0);
                    double zCamber1 = 0.5 * (zUp1 + zLo1);
                    double zCamber = zCamber0 + tEta * (zCamber1 - zCamber0);

                    // Local camber slopes seal 1-voxel staircase diagonal corners in D3Q19 streaming.
                    double dzDu = 0.5 * ((zUpLut[b0 + k1] + zLoLut[b0 + k1]) - (zUpLut[b0 + k0] + zLoLut[b0 + k0])) * (LutCount - 1);
                    double dzDx = dzDu / chord;
                    double dzDy = (zCamber1 - zCamber0) / dSpanStationM;
                    double minShellHalfThick = 0.62 * dz + 0.50 * Math.Abs(dzDx) * dx + 0.50 * Math.Abs(dzDy) * dy;
                    double halfThick = Math.Max(0.5 * (zUp - zLo), minShellHalfThick);

                    bool isSolid = z >= (zCamber - halfThick) && z <= (zCamber + halfThick);
                    if (isSolid)
                    {
                        mask[cIdx] = 1u | prevBit;
                        sliceSolid++;
                    }
                    else
                    {
                        mask[cIdx] = prevBit;
                    }
                }
            }

            if (sliceSolid > 0)
                Interlocked.Add(ref totalSolid, sliceSolid);
        });

        // Precompute the 13 x 29 x 2 = 754 surface probe positions, normals, tangents, and area weights.
        var surfChordXs = Placement.ChordGrid(SurfaceChordSampleCount);
        var posDisplaySections = Placement.PlacedSections(foilDslBytes, PositiveDisplayEtas, surfChordXs, cancellation);

        var gpuProbes = new GpuSurfaceProbeInput[SurfaceProbeCount];
        var surfaceMeta = new WingSurfaceSampleMeta[SurfaceProbeCount];

        int probeIdx = 0;
        for (int eIdx = 0; eIdx < DisplayEtas.Length; eIdx++)
        {
            double signedEta = DisplayEtas[eIdx];
            double absEta = Math.Abs(signedEta);
            double signY = signedEta < 0.0 ? -1.0 : 1.0;
            int pIdx = NearestIndex(PositiveDisplayEtas, absEta);
            var sec = posDisplaySections[pIdx];

            double etaLeft = eIdx > 0 ? 0.5 * (DisplayEtas[eIdx - 1] + signedEta) : -1.0;
            double etaRight = eIdx + 1 < DisplayEtas.Length ? 0.5 * (signedEta + DisplayEtas[eIdx + 1]) : 1.0;
            double spanBandM = Math.Max(1e-4, (etaRight - etaLeft) * halfSpanM);

            // Neighboring positive section for spanwise tangent dP/dy (+Y direction).
            int pPrev = Math.Max(0, pIdx - 1);
            int pNext = Math.Min(PositiveDisplayEtas.Length - 1, pIdx + 1);
            double localChord = Math.Max(0.012, sec.Upper[^1].X - sec.Upper[0].X);

            for (int c = 0; c < SurfaceChordSampleCount; c++)
            {
                double xoc = surfChordXs[c];
                double xocLeft = c > 0 ? 0.5 * (surfChordXs[c - 1] + xoc) : 0.0;
                double xocRight = c + 1 < SurfaceChordSampleCount ? 0.5 * (xoc + surfChordXs[c + 1]) : 1.0;
                double chordBandM = Math.Max(1e-5, (xocRight - xocLeft) * localChord);

                BuildProbeForSide(
                    sec,
                    posDisplaySections[pPrev],
                    posDisplaySections[pNext],
                    c,
                    isUpper: true,
                    signedEta,
                    absEta,
                    signY,
                    xoc,
                    localChord,
                    chordBandM * spanBandM,
                    dx,
                    dy,
                    dz,
                    out gpuProbes[probeIdx],
                    out surfaceMeta[probeIdx]);
                probeIdx++;

                BuildProbeForSide(
                    sec,
                    posDisplaySections[pPrev],
                    posDisplaySections[pNext],
                    c,
                    isUpper: false,
                    signedEta,
                    absEta,
                    signY,
                    xoc,
                    localChord,
                    chordBandM * spanBandM,
                    dx,
                    dy,
                    dz,
                    out gpuProbes[probeIdx],
                    out surfaceMeta[probeIdx]);
                probeIdx++;
            }
        }

        return new WingVoxelizationResult(
            nx,
            ny,
            nz,
            bounds,
            halfSpanM,
            cRef,
            sRef,
            minLeX,
            maxTeX,
            midZ,
            mask,
            totalSolid,
            gpuProbes,
            surfaceMeta,
            posDisplaySections,
            PositiveDisplayEtas,
            leXStations,
            teXStations,
            zUpLut,
            zLoLut);
    }

    private static void BuildProbeForSide(
        PlacedSection sec,
        PlacedSection secInboard,
        PlacedSection secOutboard,
        int c,
        bool isUpper,
        double signedEta,
        double absEta,
        double signY,
        double xoc,
        double localChord,
        double panelAreaM2,
        double dx,
        double dy,
        double dz,
        out GpuSurfaceProbeInput gpuProbe,
        out WingSurfaceSampleMeta meta)
    {
        var pts = isUpper ? sec.Upper : sec.Lower;
        var pt = pts[c];
        double px = pt.X;
        double py = absEta < 1e-6 ? 0.0 : signY * Math.Abs(pt.Y);
        double pz = pt.Z;

        // Chordwise tangent (+X aft along surface).
        int c0 = Math.Max(0, c - 1);
        int c1 = Math.Min(pts.Count - 1, c + 1);
        double tx = pts[c1].X - pts[c0].X;
        double ty = (absEta < 1e-6 ? 0.0 : signY * Math.Abs(pts[c1].Y)) - (absEta < 1e-6 ? 0.0 : signY * Math.Abs(pts[c0].Y));
        double tz = pts[c1].Z - pts[c0].Z;
        double tLen = Math.Sqrt(tx * tx + ty * ty + tz * tz);
        if (tLen < 1e-9)
        {
            tx = 1.0;
            ty = 0.0;
            tz = 0.0;
        }
        else
        {
            tx /= tLen;
            ty /= tLen;
            tz /= tLen;
        }

        // Spanwise tangent pointing strictly toward +Y (starboard).
        var inPts = isUpper ? secInboard.Upper : secInboard.Lower;
        var outPts = isUpper ? secOutboard.Upper : secOutboard.Lower;
        double sx;
        double sy;
        double sz;
        if (signedEta >= 0.0)
        {
            sx = outPts[c].X - inPts[c].X;
            sy = Math.Abs(outPts[c].Y) - Math.Abs(inPts[c].Y);
            sz = outPts[c].Z - inPts[c].Z;
        }
        else
        {
            // Moving in +Y on port wing goes from outboard (-|Y_out|) toward inboard (-|Y_in|).
            sx = inPts[c].X - outPts[c].X;
            sy = (-Math.Abs(inPts[c].Y)) - (-Math.Abs(outPts[c].Y));
            sz = inPts[c].Z - outPts[c].Z;
        }

        double sLen = Math.Sqrt(sx * sx + sy * sy + sz * sz);
        if (sLen < 1e-9)
        {
            sx = 0.0;
            sy = 1.0;
            sz = 0.0;
        }
        else
        {
            sx /= sLen;
            sy /= sLen;
            sz /= sLen;
        }

        // Outward normal: Tan x SpanTan points +Z on upper surface; -(Tan x SpanTan) points -Z on lower surface.
        double signN = isUpper ? 1.0 : -1.0;
        double nx = signN * (ty * sz - tz * sy);
        double ny = signN * (tz * sx - tx * sz);
        double nz = signN * (tx * sy - ty * sx);
        double nLen = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (nLen < 1e-9)
        {
            nx = 0.0;
            ny = 0.0;
            nz = signN;
        }
        else
        {
            nx /= nLen;
            ny /= nLen;
            nz /= nLen;
        }

        // Directional voxel spacing along the outward surface normal so anisotropic dy does not overshoot thin chord/z layers.
        double hNormal = Math.Sqrt((nx * dx) * (nx * dx) + (ny * dy) * (ny * dy) + (nz * dz) * (nz * dz));
        if (!double.IsFinite(hNormal) || hNormal < 1e-5)
            hNormal = dz;

        gpuProbe = new GpuSurfaceProbeInput
        {
            PosX = (float)px,
            PosY = (float)py,
            PosZ = (float)pz,
            HVoxel = (float)hNormal,
            NormX = (float)nx,
            NormY = (float)ny,
            NormZ = (float)nz,
            Pad0 = 0f,
            TanX = (float)tx,
            TanY = (float)ty,
            TanZ = (float)tz,
            Pad1 = 0f
        };

        meta = new WingSurfaceSampleMeta(
            Eta: signedEta,
            XOverC: xoc,
            IsUpper: isUpper,
            X: px,
            Y: py,
            Z: pz,
            Nx: nx,
            Ny: ny,
            Nz: nz,
            LocalChordM: localChord,
            AreaWeightM2: panelAreaM2);
    }

    private static void PopulateSectionZLookup(IReadOnlyList<Point3> curve, double leX, double chord, double[] lut, int offset)
    {
        int n = curve.Count;
        int cursor = 0;
        for (int m = 0; m < LutCount; m++)
        {
            double targetX = leX + (m / (double)(LutCount - 1)) * chord;
            if (targetX <= curve[0].X)
            {
                lut[offset + m] = curve[0].Z;
                continue;
            }
            if (targetX >= curve[n - 1].X)
            {
                lut[offset + m] = curve[n - 1].Z;
                continue;
            }

            while (cursor + 1 < n - 1 && curve[cursor + 1].X < targetX)
                cursor++;

            double x0 = curve[cursor].X;
            double x1 = curve[cursor + 1].X;
            double span = x1 - x0;
            double t = span > 1e-9 ? Math.Clamp((targetX - x0) / span, 0.0, 1.0) : 0.0;
            lut[offset + m] = curve[cursor].Z + t * (curve[cursor + 1].Z - curve[cursor].Z);
        }
    }

    private static double[] BuildUniformEtas(int count)
    {
        var arr = new double[count];
        for (int i = 0; i < count; i++)
            arr[i] = i / (double)(count - 1);
        return arr;
    }

    private static int NearestIndex(double[] sorted, double target)
    {
        int best = 0;
        double bestDist = double.PositiveInfinity;
        for (int i = 0; i < sorted.Length; i++)
        {
            double d = Math.Abs(sorted[i] - target);
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }
}
