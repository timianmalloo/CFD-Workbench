using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.LiveGpu;

/// <summary>
/// Real-time 3D DirectCompute (<c>cs_5_0</c>) <c>D3Q19</c> Regularized Smagorinsky LES fluid explorer with immersed
/// sub-grid hydrofoil SDF wall boundaries, <c>WasSolid -&gt; Fluid</c> shock-free geometry &amp; AoA hot-swapping,
/// GPU-advected 3D tracer particle comet trails, and compact GPU surface + 3D <c>Q</c>-criterion probe harvesting.
/// </summary>
public sealed class LiveGpuLbmSimulator : ILiveGpuFlowSimulator
{
    private const float LatticeU0 = 0.085f;
    private const float LatticeOmegaBgk = 1.93f;
    private const float LatticeCsSmag = 0.14f;

    private const int TrailLength = 8;
    private const int FieldNx = 28;
    private const int FieldNy = 20;
    private const int FieldNz = 14;
    private const int FieldProbeCount = FieldNx * FieldNy * FieldNz; // 7,840 coarse 3D probes
    private const int TotalProbeCount = WingVoxelizer3D.SurfaceProbeCount + FieldProbeCount; // 8,594 probes

    private const double StandardAtmospherePa = 101_325.0;
    private const double Gravity = 9.80665;
    private const double KnotsToMps = 0.5144444444444445;

    private static readonly int[] C19X = [0, 1, -1, 0, 0, 0, 0, 1, -1, 1, -1, 1, -1, 1, -1, 0, 0, 0, 0];
    private static readonly int[] C19Y = [0, 0, 0, 1, -1, 0, 0, 1, -1, -1, 1, 0, 0, 0, 0, 1, -1, 1, -1];
    private static readonly int[] C19Z = [0, 0, 0, 0, 0, 1, -1, 0, 0, 0, 0, 1, -1, -1, 1, 1, -1, -1, 1];
    private static readonly int[] Opp19 = [0, 2, 1, 4, 3, 6, 5, 8, 7, 10, 9, 12, 11, 14, 13, 16, 15, 18, 17];
    private static readonly float[] W19 =
    [
        1f / 3f,
        1f / 18f, 1f / 18f, 1f / 18f, 1f / 18f, 1f / 18f, 1f / 18f,
        1f / 36f, 1f / 36f, 1f / 36f, 1f / 36f,
        1f / 36f, 1f / 36f, 1f / 36f, 1f / 36f,
        1f / 36f, 1f / 36f, 1f / 36f, 1f / 36f
    ];

    private readonly object sync = new();
    private readonly LiveGpuSimulatorOptions options;
    private readonly int particleCount;
    private readonly int nx;
    private readonly int ny;
    private readonly int nz;
    private readonly int nCells;

    // Direct3D 11 GPU pipeline (null only when running on non-Windows or when D3D11 device creation fails).
    private D3d11ComputeContext? d3d;
    private readonly IntPtr csInit;
    private readonly IntPtr csStep;
    private readonly IntPtr csAdvect;
    private readonly IntPtr csHarvest;
    private readonly IntPtr cbParams;
    private readonly IntPtr maskBuf;
    private readonly IntPtr maskSrv;
    private readonly IntPtr fABuf;
    private readonly IntPtr fASrv;
    private readonly IntPtr fAUav;
    private readonly IntPtr fBBuf;
    private readonly IntPtr fBSrv;
    private readonly IntPtr fBUav;
    private readonly IntPtr macroBuf;
    private readonly IntPtr macroSrv;
    private readonly IntPtr macroUav;
    private readonly IntPtr trailBuf;
    private readonly IntPtr trailUav;
    private readonly IntPtr trailStaging;
    private readonly IntPtr metaBuf;
    private readonly IntPtr metaUav;
    private readonly IntPtr metaStaging;
    private readonly IntPtr surfProbeInBuf;
    private readonly IntPtr surfProbeInSrv;
    private readonly IntPtr surfProbeOutBuf;
    private readonly IntPtr surfProbeOutUav;
    private readonly IntPtr surfProbeOutStaging;
    private readonly IntPtr fieldVelCpOutBuf;
    private readonly IntPtr fieldVelCpOutUav;
    private readonly IntPtr fieldVelCpOutStaging;
    private readonly IntPtr fieldQVortOutBuf;
    private readonly IntPtr fieldQVortOutUav;
    private readonly IntPtr fieldQVortOutStaging;
    private bool currentPopIsA = true;

    // Pure-managed C# D3Q19 fallback state (allocated only if d3d is null).
    private float[]? cpuFA;
    private float[]? cpuFB;
    private Float4[]? cpuMacro;

    // Host readback & history buffers (allocated once, zero per-frame large allocations).
    private readonly Float4[] hostTrails;
    private readonly Float4[] hostMeta;
    private readonly Float4[] hostSurfaceProbes = new Float4[WingVoxelizer3D.SurfaceProbeCount];
    private readonly Float4[] hostFieldVelCp = new Float4[FieldProbeCount];
    private readonly Float2[] hostFieldQVort = new Float2[FieldProbeCount];
    private readonly float[] previousProbeRho = new float[TotalProbeCount];
    private bool hasPreviousProbeRho;

    private readonly List<double> stepHistory = [];
    private readonly List<double> residualHistory = [];
    private readonly List<double> clHistory = [];
    private readonly List<double> cdHistory = [];

    private byte[]? currentBytes;
    private string currentAcceptedId = "active";
    private string currentSurfaceHash = string.Empty;
    private double currentSpeedKnots = 16.0;
    private double currentAlphaDeg = 3.5;
    private double currentPitchDeg;
    private double currentYawDeg;
    private LiveGpuFlowFrame? lastAssembledFrame;
    private WaterRecord currentWater = WaterTable.At(18.0, 35.0);
    private WingVoxelizationResult? currentVoxel;
    private GeometryAeroBasis? currentGeoBasis;
    private BaselineAeroCache? currentAero;
    private GpuLbmParams gpuParams;
    private bool flowInitialized;
    private bool pendingWasSolidHeal;
    private int stepsSinceChange;
    private double lastMlups = 120.0;
    private double lastResidualRms = 0.015;
    private volatile int totalSteps;
    private volatile int geometryUpdates;
    private volatile FlowRunSeries runSeries = FlowRunSeries.Empty;
    private bool disposed;

    public LiveGpuLbmSimulator(LiveGpuSimulatorOptions? options = null)
    {
        this.options = options ?? new LiveGpuSimulatorOptions();
        particleCount = Math.Clamp(this.options.ParticleCount, 64, 2048);

        D3d11ComputeContext.TryCreate(this.options.AllowHardwareGpu, out d3d, out _);
        try
        {
            bool hw = d3d?.IsHardwareGpu ?? false;
            (nx, ny, nz) = this.options.GridPreset switch
            {
                LiveGpuGridPreset.Interactive => (128, 96, 64),
                LiveGpuGridPreset.Compact => (64, 48, 32),
                _ => hw ? (128, 96, 64) : (64, 48, 32)
            };
            nCells = checked(nx * ny * nz);

            hostTrails = new Float4[particleCount * TrailLength];
            hostMeta = new Float4[particleCount];
        }
        catch
        {
            d3d?.Dispose();
            d3d = null;
            throw;
        }

        if (d3d is not null)
        {
            try
            {
                csInit = d3d.CreateComputeShader(HlslSource, "InitKernel");
                csStep = d3d.CreateComputeShader(HlslSource, "StepKernel");
                csAdvect = d3d.CreateComputeShader(HlslSource, "AdvectParticlesKernel");
                csHarvest = d3d.CreateComputeShader(HlslSource, "HarvestProbesKernel");

                cbParams = d3d.CreateConstantBuffer((uint)Marshal.SizeOf<GpuLbmParams>());

                maskBuf = d3d.CreateStructuredBuffer((uint)nCells, 4, D3d11ComputeContext.BindShaderResource);
                maskSrv = d3d.CreateSrv(maskBuf);

                uint popCount = (uint)nCells * 19u;
                uint rwFlags = D3d11ComputeContext.BindShaderResource | D3d11ComputeContext.BindUnorderedAccess;

                fABuf = d3d.CreateStructuredBuffer(popCount, 4, rwFlags);
                fASrv = d3d.CreateSrv(fABuf);
                fAUav = d3d.CreateUav(fABuf);

                fBBuf = d3d.CreateStructuredBuffer(popCount, 4, rwFlags);
                fBSrv = d3d.CreateSrv(fBBuf);
                fBUav = d3d.CreateUav(fBBuf);

                macroBuf = d3d.CreateStructuredBuffer((uint)nCells, 16, rwFlags);
                macroSrv = d3d.CreateSrv(macroBuf);
                macroUav = d3d.CreateUav(macroBuf);

                uint trailEntries = (uint)(particleCount * TrailLength);
                trailBuf = d3d.CreateStructuredBuffer(trailEntries, 16, D3d11ComputeContext.BindUnorderedAccess);
                trailUav = d3d.CreateUav(trailBuf);
                trailStaging = d3d.CreateStagingReadBuffer(trailEntries * 16u);

                metaBuf = d3d.CreateStructuredBuffer((uint)particleCount, 16, D3d11ComputeContext.BindUnorderedAccess);
                metaUav = d3d.CreateUav(metaBuf);
                metaStaging = d3d.CreateStagingReadBuffer((uint)particleCount * 16u);

                uint surfStride = (uint)Marshal.SizeOf<GpuSurfaceProbeInput>();
                surfProbeInBuf = d3d.CreateStructuredBuffer(WingVoxelizer3D.SurfaceProbeCount, surfStride, D3d11ComputeContext.BindShaderResource);
                surfProbeInSrv = d3d.CreateSrv(surfProbeInBuf);

                surfProbeOutBuf = d3d.CreateStructuredBuffer(WingVoxelizer3D.SurfaceProbeCount, 16, D3d11ComputeContext.BindUnorderedAccess);
                surfProbeOutUav = d3d.CreateUav(surfProbeOutBuf);
                surfProbeOutStaging = d3d.CreateStagingReadBuffer(WingVoxelizer3D.SurfaceProbeCount * 16u);

                fieldVelCpOutBuf = d3d.CreateStructuredBuffer(FieldProbeCount, 16, D3d11ComputeContext.BindUnorderedAccess);
                fieldVelCpOutUav = d3d.CreateUav(fieldVelCpOutBuf);
                fieldVelCpOutStaging = d3d.CreateStagingReadBuffer(FieldProbeCount * 16u);

                fieldQVortOutBuf = d3d.CreateStructuredBuffer(FieldProbeCount, 8, D3d11ComputeContext.BindUnorderedAccess);
                fieldQVortOutUav = d3d.CreateUav(fieldQVortOutBuf);
                fieldQVortOutStaging = d3d.CreateStagingReadBuffer(FieldProbeCount * 8u);
            }
            catch (Exception ex)
            {
                D3dFallbackReason = ex.Message;
                d3d.Dispose();
                d3d = null;
            }
        }

        if (d3d is null)
        {
            cpuFA = new float[nCells * 19];
            cpuFB = new float[nCells * 19];
            cpuMacro = new Float4[nCells];
        }

        IsHardwareGpu = d3d?.IsHardwareGpu ?? false;
        AdapterName = d3d?.AdapterName ?? "Managed C# D3Q19 CPU Fallback";
        GridDimensions = (nx, ny, nz);
    }

    internal string? D3dFallbackReason { get; }
    public string AdapterName { get; }
    public bool IsHardwareGpu { get; }
    public (int Nx, int Ny, int Nz) GridDimensions { get; }
    public int TotalSteps => totalSteps;
    public int GeometryUpdates => geometryUpdates;
    public FlowRunSeries RunSeries => runSeries;

    public void HotSwapOperatingState(
        byte[] foilDslBytes,
        string acceptedId,
        string surfaceHash,
        double speedKnots,
        double alphaDeg,
        WaterRecord? water = null,
        CancellationToken cancellation = default) =>
        HotSwapOperatingAttitude(foilDslBytes, acceptedId, surfaceHash, speedKnots, alphaDeg, pitchDeg: 0.0, yawDeg: 0.0, water, cancellation);

    public void HotSwapOperatingAttitude(
        byte[] foilDslBytes,
        string acceptedId,
        string surfaceHash,
        double speedKnots,
        double alphaDeg,
        double pitchDeg,
        double yawDeg,
        WaterRecord? water = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        cancellation.ThrowIfCancellationRequested();

        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            double clampedSpeed = Math.Clamp(double.IsFinite(speedKnots) && speedKnots > 1.0 ? speedKnots : 16.0, 4.0, 45.0);
            double clampedAlpha = Math.Clamp(double.IsFinite(alphaDeg) ? alphaDeg : 3.5, -8.0, 18.0);
            double clampedPitch = Math.Clamp(double.IsFinite(pitchDeg) ? pitchDeg : 0.0, -12.0, 12.0);
            double clampedYaw = Math.Clamp(double.IsFinite(yawDeg) ? yawDeg : 0.0, -20.0, 20.0);
            double effectiveAlpha = Math.Clamp(clampedAlpha + clampedPitch, -12.0, 20.0);
            var effectiveWater = water ?? WaterTable.At(18.0, 35.0);

            bool firstInit = !flowInitialized || currentVoxel is null;
            bool geomChanged = firstInit
                || string.IsNullOrEmpty(currentSurfaceHash)
                || !string.Equals(currentSurfaceHash, surfaceHash, StringComparison.Ordinal);
            bool opChanged = geomChanged
                || Math.Abs(clampedSpeed - currentSpeedKnots) > 1e-6
                || Math.Abs(clampedAlpha - currentAlphaDeg) > 1e-6
                || Math.Abs(clampedPitch - currentPitchDeg) > 1e-6
                || Math.Abs(clampedYaw - currentYawDeg) > 1e-6
                || Math.Abs(effectiveWater.Rho - currentWater.Rho) > 1e-6;

            currentBytes = foilDslBytes;
            currentAcceptedId = string.IsNullOrWhiteSpace(acceptedId) ? "active" : acceptedId;
            currentSurfaceHash = string.IsNullOrWhiteSpace(surfaceHash) ? Identity.Blake3(foilDslBytes) : surfaceHash;
            currentSpeedKnots = clampedSpeed;
            currentAlphaDeg = clampedAlpha;
            currentPitchDeg = clampedPitch;
            currentYawDeg = clampedYaw;
            currentWater = effectiveWater;

            if (geomChanged)
            {
                var prevBounds = currentVoxel?.Bounds;
                var prevMask = currentVoxel?.SolidMask;
                var newVoxel = WingVoxelizer3D.Voxelize(
                    foilDslBytes,
                    nx,
                    ny,
                    nz,
                    previousMask: firstInit ? null : prevMask,
                    preferredBounds: firstInit ? null : prevBounds,
                    cancellation: cancellation);

                bool domainResized = !firstInit && currentVoxel is not null && newVoxel.Bounds != currentVoxel.Bounds;
                currentVoxel = newVoxel;
                currentGeoBasis = BuildGeometryAeroBasis(foilDslBytes, newVoxel, effectiveWater, options.DepthRefMeters, cancellation);
                currentAero = EvaluateAeroFromBasis(currentGeoBasis, newVoxel, clampedSpeed, effectiveAlpha, effectiveWater);
                geometryUpdates++;
                stepsSinceChange = 0;

                if (d3d is not null)
                {
                    d3d.UploadSpan<uint>(maskBuf, newVoxel.SolidMask);
                    d3d.UploadSpan<GpuSurfaceProbeInput>(surfProbeInBuf, newVoxel.GpuProbes);
                }

                RebuildGpuParams(newVoxel, effectiveAlpha, clampedYaw);

                if (firstInit || domainResized)
                {
                    pendingWasSolidHeal = false;
                    InitializeLatticeAndSeedParticles(newVoxel, effectiveAlpha);
                    flowInitialized = true;
                }
                else
                {
                    // Live hot-swap: preserve evolving 3D populations and trigger 1-step WasSolid->Fluid neighbor healing.
                    pendingWasSolidHeal = true;
                    gpuParams.HealWasSolidFlag = 1u;
                    d3d?.UploadValue(cbParams, in gpuParams);
                }
            }
            else if (opChanged && currentVoxel is { } vox)
            {
                // Operating-point-only hot-swap: update UInf constant buffer (AoA + Pitch + Yaw) and interpolate pre-coupled aero basis in < 0.1 ms.
                stepsSinceChange = Math.Min(stepsSinceChange, 15);
                RebuildGpuParams(vox, effectiveAlpha, clampedYaw);
                d3d?.UploadValue(cbParams, in gpuParams);
                currentGeoBasis ??= BuildGeometryAeroBasis(foilDslBytes, vox, effectiveWater, options.DepthRefMeters, cancellation);
                currentAero = EvaluateAeroFromBasis(currentGeoBasis, vox, clampedSpeed, effectiveAlpha, effectiveWater);
            }
        }
    }

    public LiveSlice2DFluidSnapshot? SampleSlice2D(double eta)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (currentBytes is null || !flowInitialized)
                return null;

            return LiveSlice2DSynthesizer.Build(
                foilDslBytes: currentBytes,
                eta: eta,
                speedKnots: currentSpeedKnots,
                alphaDeg: currentAlphaDeg,
                pitchDeg: currentPitchDeg,
                yawDeg: currentYawDeg,
                bundle: lastAssembledFrame?.Bundle,
                trails3D: lastAssembledFrame?.ParticleTrails,
                gpuFieldSampler: SampleHarvestedCellForSlice2D,
                phase: TotalSteps * 0.08,
                waterOverride: currentWater,
                depthRefMeters: options.DepthRefMeters);
        }
    }

    private (double Ux, double Uy, double Uz, double Cp, double VortNorm, bool Valid) SampleHarvestedCellForSlice2D(double x, double y, double z)
    {
        double fx = (x - gpuParams.FieldMinX) / Math.Max(1e-6, gpuParams.FieldStepX);
        double fy = (y - gpuParams.FieldMinY) / Math.Max(1e-6, gpuParams.FieldStepY);
        double fz = (z - gpuParams.FieldMinZ) / Math.Max(1e-6, gpuParams.FieldStepZ);
        if (fx < 0 || fx > FieldNx - 1 || fy < 0 || fy > FieldNy - 1 || fz < 0 || fz > FieldNz - 1)
            return (0, 0, 0, 0, 0, false);

        int x0 = Math.Clamp((int)fx, 0, FieldNx - 2);
        int y0 = Math.Clamp((int)fy, 0, FieldNy - 2);
        int z0 = Math.Clamp((int)fz, 0, FieldNz - 2);
        double tx = Math.Clamp(fx - x0, 0.0, 1.0);
        double ty = Math.Clamp(fy - y0, 0.0, 1.0);
        double tz = Math.Clamp(fz - z0, 0.0, 1.0);

        double sx = 0, sy = 0, sz = 0, scp = 0, sv = 0, sw = 0;
        for (int dz = 0; dz <= 1; dz++)
        {
            for (int dy = 0; dy <= 1; dy++)
            {
                for (int dx = 0; dx <= 1; dx++)
                {
                    int idx = ((z0 + dz) * FieldNy + (y0 + dy)) * FieldNx + (x0 + dx);
                    var velCp = hostFieldVelCp[idx];
                    var qVort = hostFieldQVort[idx];
                    double rux = SanitizeFloat(velCp.X, 0f);
                    double ruy = SanitizeFloat(velCp.Y, 0f);
                    double ruz = SanitizeFloat(velCp.Z, 0f);
                    if (rux * rux + ruy * ruy + ruz * ruz < 1e-4)
                        continue;

                    double w = (dx == 1 ? tx : (1.0 - tx)) * (dy == 1 ? ty : (1.0 - ty)) * (dz == 1 ? tz : (1.0 - tz));
                    sx += w * rux;
                    sy += w * ruy;
                    sz += w * ruz;
                    scp += w * SanitizeFloat(velCp.W, 0f);
                    sv += w * SanitizeFloat(qVort.Y, 0f);
                    sw += w;
                }
            }
        }

        if (sw < 1e-4)
            return (0, 0, 0, 0, 0, false);

        return (sx / sw, sy / sw, sz / sw, scp / sw, sv / sw, true);
    }

    public void ResetFlow()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            totalSteps = 0;
            stepsSinceChange = 0;
            pendingWasSolidHeal = false;
            hasPreviousProbeRho = false;
            stepHistory.Clear();
            residualHistory.Clear();
            clHistory.Clear();
            cdHistory.Clear();
            runSeries = FlowRunSeries.Empty;

            if (currentVoxel is { } vox)
            {
                StripWasSolidBits(vox.SolidMask);
                d3d?.UploadSpan<uint>(maskBuf, vox.SolidMask);
                double effAlpha = Math.Clamp(currentAlphaDeg + currentPitchDeg, -12.0, 20.0);
                RebuildGpuParams(vox, effAlpha, currentYawDeg);
                InitializeLatticeAndSeedParticles(vox, effAlpha);
                flowInitialized = true;
            }
        }
    }

    public LiveGpuFlowFrame StepFrame(
        int? subStepsOverride = null,
        bool isPaused = false,
        CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();

        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            if (!flowInitialized || currentVoxel is null || currentBytes is null || currentAero is null)
                throw new InvalidOperationException("Call HotSwapOperatingState with active wing geometry before stepping.");

            var totalSw = Stopwatch.StartNew();
            int steps = isPaused ? 0 : Math.Clamp(subStepsOverride ?? options.SubStepsPerFrame, 1, 512);
            var vox = currentVoxel;
            var aero = currentAero;

            var computeSw = Stopwatch.StartNew();
            if (d3d is not null)
            {
                ExecuteGpuStepAndHarvest(vox, steps, isPaused);
            }
            else
            {
                ExecuteManagedFallbackStepAndHarvest(vox, steps, isPaused);
            }
            computeSw.Stop();

            if (!isPaused && steps > 0)
            {
                totalSteps += steps;
                stepsSinceChange += steps;
                double computeSec = computeSw.Elapsed.TotalSeconds;
                if (computeSec > 1e-7)
                {
                    lastMlups = (steps * (double)nCells / 1_000_000.0) / computeSec;
                }
            }

            var frame = AssembleFlowFrame(vox, aero, isPaused, totalSw);
            return frame;
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed)
                return;
            disposed = true;
            d3d?.Dispose();
            d3d = null;
        }
    }

    private void ExecuteGpuStepAndHarvest(WingVoxelizationResult vox, int steps, bool isPaused)
    {
        var ctx = d3d!;
        uint gx = ((uint)nx + 7u) / 8u;
        uint gy = ((uint)ny + 3u) / 4u;
        uint gz = ((uint)nz + 3u) / 4u;

        if (!isPaused && steps > 0)
        {
            int remaining = steps;
            if (pendingWasSolidHeal)
            {
                gpuParams.StepIndex = (uint)TotalSteps;
                gpuParams.HealWasSolidFlag = 1u;
                gpuParams.IsPausedFlag = 0u;
                ctx.UploadValue(cbParams, in gpuParams);

                currentPopIsA = ctx.ExecuteLbmPingPong(
                    csStep, cbParams, maskSrv, fASrv, fAUav, fBSrv, fBUav, macroUav,
                    stepCount: 1, startFromA: currentPopIsA, gx, gy, gz);

                pendingWasSolidHeal = false;
                StripWasSolidBits(vox.SolidMask);
                ctx.UploadSpan<uint>(maskBuf, vox.SolidMask);

                gpuParams.HealWasSolidFlag = 0u;
                gpuParams.StepIndex = (uint)(TotalSteps + 1);
                ctx.UploadValue(cbParams, in gpuParams);
                remaining--;
            }
            else
            {
                gpuParams.StepIndex = (uint)TotalSteps;
                gpuParams.HealWasSolidFlag = 0u;
                gpuParams.IsPausedFlag = 0u;
                ctx.UploadValue(cbParams, in gpuParams);
            }

            if (remaining > 0)
            {
                currentPopIsA = ctx.ExecuteLbmPingPong(
                    csStep, cbParams, maskSrv, fASrv, fAUav, fBSrv, fBUav, macroUav,
                    stepCount: remaining, startFromA: currentPopIsA, gx, gy, gz);
            }

            // Advect 3D massless comet trails in GPU VRAM.
            ReadOnlySpan<IntPtr> advSrvs = [maskSrv, IntPtr.Zero, IntPtr.Zero, macroSrv];
            ReadOnlySpan<IntPtr> advUavs = [trailUav, metaUav];
            uint pGroups = ((uint)particleCount + 63u) / 64u;
            ctx.DispatchKernel(csAdvect, cbParams, 0, advSrvs, 2, advUavs, pGroups, 1, 1);
        }

        // Harvest 754 surface probes + 7,840 coarse 3D velocity/Q-criterion probes on the GPU.
        ReadOnlySpan<IntPtr> harvSrvs = [maskSrv, IntPtr.Zero, surfProbeInSrv, macroSrv];
        ReadOnlySpan<IntPtr> harvUavs = [surfProbeOutUav, fieldVelCpOutUav, fieldQVortOutUav];
        uint harvGroups = ((uint)TotalProbeCount + 63u) / 64u;
        ctx.DispatchKernel(csHarvest, cbParams, 0, harvSrvs, 4, harvUavs, harvGroups, 1, 1);

        // Read ONLY compact staging probe & particle buffers (~308 KB total; zero 12.5 MB full-grid readback!).
        ctx.CopyAndReadStaging<Float4>(trailStaging, trailBuf, hostTrails);
        ctx.CopyAndReadStaging<Float4>(metaStaging, metaBuf, hostMeta);
        ctx.CopyAndReadStaging<Float4>(surfProbeOutStaging, surfProbeOutBuf, hostSurfaceProbes);
        ctx.CopyAndReadStaging<Float4>(fieldVelCpOutStaging, fieldVelCpOutBuf, hostFieldVelCp);
        ctx.CopyAndReadStaging<Float2>(fieldQVortOutStaging, fieldQVortOutBuf, hostFieldQVort);
    }

    private void InitializeLatticeAndSeedParticles(WingVoxelizationResult vox, double alphaDeg)
    {
        SeedParticlesOnHost(vox, alphaDeg);

        if (d3d is not null)
        {
            gpuParams.HealWasSolidFlag = 0u;
            gpuParams.StepIndex = 0u;
            d3d.UploadValue(cbParams, in gpuParams);
            d3d.UploadSpan<Float4>(trailBuf, hostTrails);
            d3d.UploadSpan<Float4>(metaBuf, hostMeta);

            uint gx = ((uint)nx + 7u) / 8u;
            uint gy = ((uint)ny + 3u) / 4u;
            uint gz = ((uint)nz + 3u) / 4u;
            ReadOnlySpan<IntPtr> initSrvs = [maskSrv];
            ReadOnlySpan<IntPtr> initUavs = [fAUav, macroUav];
            d3d.DispatchKernel(csInit, cbParams, 0, initSrvs, 0, initUavs, gx, gy, gz);
            currentPopIsA = true;
        }
        else
        {
            InitializeManagedLattice(vox);
        }
    }

    private void SeedParticlesOnHost(WingVoxelizationResult vox, double alphaDeg)
    {
        double alphaRad = VortexLattice.ToRadians(alphaDeg);
        double dirX = Math.Cos(alphaRad);
        double dirZ = Math.Sin(alphaRad);
        double segStep = 1.65 * Math.Min(vox.Dx, vox.Dz);

        double xStart = vox.MinLeX - 0.36 * vox.CRef;
        double xEnd = Math.Min(vox.Bounds.MaxX - 4.0 * vox.Dx, vox.MaxTeX + 1.45 * vox.CRef);
        double xSpan = Math.Max(0.05, xEnd - xStart);

        for (int p = 0; p < particleCount; p++)
        {
            // Halton-like deterministic quasi-random distribution concentrating extra tracers near wingtips & boundary layer.
            double u1 = RadicalInverse2((uint)(p + 1));
            double u2 = RadicalInverse3((uint)(p + 1));
            double u3 = ((p * 0.6180339887498949) % 1.0);

            double signedS = 2.0 * u1 - 1.0;
            // Bias slightly toward outer wing & tip vortex corridors while covering full span [-1.08 .. +1.08].
            double seedEta = 1.08 * Math.Sign(signedS) * Math.Pow(Math.Abs(signedS), 0.78);
            double seedSide = 2.0 * u2 - 1.0;

            double headX = xStart + u3 * xSpan;
            double headY = Math.Clamp(seedEta * vox.HalfSpanM, vox.Bounds.MinY + 2.0 * vox.Dy, vox.Bounds.MaxY - 2.0 * vox.Dy);
            double zOffset = (seedSide >= 0 ? 1.0 : -1.0) * (0.04 + 0.28 * Math.Abs(seedSide)) * vox.CRef;
            double headZ = vox.MidZ + zOffset + (headX - vox.MinLeX) * 0.15 * dirZ;

            if (vox.TryGetSectionEnvelope(headX, headY, out double zCamb, out double hThick))
            {
                double clearance = hThick + 1.6 * vox.Dz;
                if (Math.Abs(headZ - zCamb) < clearance)
                {
                    headZ = zCamb + (seedSide >= 0 ? clearance : -clearance);
                }
            }
            headZ = Math.Clamp(headZ, vox.Bounds.MinZ + 2.0 * vox.Dz, vox.Bounds.MaxZ - 2.0 * vox.Dz);

            for (int k = 0; k < TrailLength; k++)
            {
                int back = (TrailLength - 1) - k;
                double px = Math.Max(vox.Bounds.MinX + 1.5 * vox.Dx, headX - back * segStep * dirX);
                double py = headY;
                double pz = Math.Clamp(headZ - back * segStep * dirZ, vox.Bounds.MinZ + 1.5 * vox.Dz, vox.Bounds.MaxZ - 1.5 * vox.Dz);
                if (vox.TryGetSectionEnvelope(px, py, out double zc, out double ht) && Math.Abs(pz - zc) < ht + 1.2 * vox.Dz)
                {
                    pz = zc + (seedSide >= 0 ? (ht + 1.2 * vox.Dz) : -(ht + 1.2 * vox.Dz));
                }
                hostTrails[p * TrailLength + k] = new Float4((float)px, (float)py, (float)pz, 1.0f);
            }

            hostMeta[p] = new Float4(0.05f, (float)(u3 * 40.0), (float)seedEta, (float)seedSide);
        }
    }

    private void RebuildGpuParams(WingVoxelizationResult vox, double effectiveAlphaDeg, double yawDeg = 0.0)
    {
        double alphaRad = VortexLattice.ToRadians(effectiveAlphaDeg);
        double betaRad = VortexLattice.ToRadians(yawDeg);
        double cosBeta = Math.Cos(betaRad);
        float uInfX = (float)(LatticeU0 * Math.Cos(alphaRad) * cosBeta);
        float uInfY = (float)(-LatticeU0 * Math.Sin(betaRad));
        float uInfZ = (float)(LatticeU0 * Math.Sin(alphaRad) * cosBeta);

        double fMinX = Math.Max(vox.Bounds.MinX + 1.5 * vox.Dx, vox.MinLeX - 0.35 * vox.CRef);
        double fMaxX = Math.Min(vox.Bounds.MaxX - 6.5 * vox.Dx, vox.MaxTeX + 1.85 * vox.CRef);
        if (fMaxX <= fMinX + 2.0 * vox.Dx)
        {
            fMinX = vox.Bounds.MinX + 2.0 * vox.Dx;
            fMaxX = vox.Bounds.MaxX - 6.5 * vox.Dx;
        }

        double fMinY = Math.Max(vox.Bounds.MinY + 1.5 * vox.Dy, -1.14 * vox.HalfSpanM);
        double fMaxY = Math.Min(vox.Bounds.MaxY - 1.5 * vox.Dy, +1.14 * vox.HalfSpanM);
        double fMinZ = Math.Max(vox.Bounds.MinZ + 1.5 * vox.Dz, vox.MidZ - 0.62 * vox.CRef);
        double fMaxZ = Math.Min(vox.Bounds.MaxZ - 1.5 * vox.Dz, vox.MidZ + 0.62 * vox.CRef);

        gpuParams = new GpuLbmParams
        {
            Nx = (uint)nx,
            Ny = (uint)ny,
            Nz = (uint)nz,
            StepIndex = (uint)TotalSteps,
            UInfX = uInfX,
            UInfY = uInfY,
            UInfZ = uInfZ,
            U0 = LatticeU0,
            OmegaBgk = LatticeOmegaBgk,
            CsSmag = LatticeCsSmag,
            OriginX = (float)vox.Bounds.MinX,
            OriginY = (float)vox.Bounds.MinY,
            OriginZ = (float)vox.Bounds.MinZ,
            Dx = (float)vox.Dx,
            Dy = (float)vox.Dy,
            Dz = (float)vox.Dz,
            CRef = (float)vox.CRef,
            HalfSpanM = (float)vox.HalfSpanM,
            RakeX = (float)Math.Max(vox.Bounds.MinX + 2.0 * vox.Dx, vox.MinLeX - 0.35 * vox.CRef),
            MidZ = (float)vox.MidZ,
            ParticleCount = (uint)particleCount,
            SurfaceProbeCount = WingVoxelizer3D.SurfaceProbeCount,
            FieldNx = FieldNx,
            FieldNy = FieldNy,
            FieldNz = FieldNz,
            IsPausedFlag = 0u,
            HealWasSolidFlag = pendingWasSolidHeal ? 1u : 0u,
            PadU0 = 0u,
            FieldMinX = (float)fMinX,
            FieldMinY = (float)fMinY,
            FieldMinZ = (float)fMinZ,
            AdvectDtCells = 2.05f,
            FieldStepX = (float)((fMaxX - fMinX) / (FieldNx - 1)),
            FieldStepY = (float)((fMaxY - fMinY) / (FieldNy - 1)),
            FieldStepZ = (float)((fMaxZ - fMinZ) / (FieldNz - 1)),
            PadF0 = 0f
        };
    }

    private LiveGpuFlowFrame AssembleFlowFrame(
        WingVoxelizationResult vox,
        BaselineAeroCache aero,
        bool isPaused,
        Stopwatch totalFrameSw)
    {
        double speedMps = currentSpeedKnots * KnotsToMps;
        double depthM = Math.Clamp(double.IsFinite(options.DepthRefMeters) && options.DepthRefMeters > 0.02 ? options.DepthRefMeters : 0.45, 0.05, 5.0);
        double q = 0.5 * currentWater.Rho * speedMps * speedMps;
        double deltaP = Math.Max(500.0, StandardAtmospherePa + currentWater.Rho * Gravity * depthM - currentWater.Pv);
        double sigmaRef = deltaP / Math.Max(1.0, q);
        double effectiveAlphaDeg = Math.Clamp(currentAlphaDeg + currentPitchDeg, -12.0, 20.0);
        double alphaRad = VortexLattice.ToRadians(effectiveAlphaDeg);
        double betaRad = VortexLattice.ToRadians(currentYawDeg);
        double cosBeta = Math.Cos(betaRad);
        double sinBeta = Math.Sin(betaRad);

        // 1. Compute true RMS density residual across all 8,594 GPU surface + 3D field probes.
        if (!isPaused)
        {
            double sumSq = 0.0;
            int validRho = 0;
            float invCsScale = 1.5f * LatticeU0 * LatticeU0;

            for (int i = 0; i < WingVoxelizer3D.SurfaceProbeCount; i++)
            {
                float rho = SanitizeFloat(hostSurfaceProbes[i].Z, 1.0f);
                float prev = hasPreviousProbeRho ? previousProbeRho[i] : 1.0f;
                double diff = rho - prev;
                sumSq += diff * diff;
                previousProbeRho[i] = rho;
                validRho++;
            }

            for (int i = 0; i < FieldProbeCount; i++)
            {
                int slot = WingVoxelizer3D.SurfaceProbeCount + i;
                float cpField = SanitizeFloat(hostFieldVelCp[i].W, 0.0f);
                float rho = 1.0f + invCsScale * cpField;
                float prev = hasPreviousProbeRho ? previousProbeRho[slot] : 1.0f;
                double diff = rho - prev;
                sumSq += diff * diff;
                previousProbeRho[slot] = rho;
                validRho++;
            }

            hasPreviousProbeRho = true;
            double rawRms = validRho > 0 ? Math.Sqrt(sumSq / validRho) : 1e-5;
            lastResidualRms = double.IsFinite(rawRms) ? Math.Clamp(rawRms, 1e-6, 0.5) : 1e-5;
        }

        // 2. Build 754 surface samples combining live GPU LBM surface Cp & near-wall tangential velocity with coupled circulation baseline.
        double wagner = 1.0 - 0.28 * Math.Exp(-Math.Max(1, stepsSinceChange) / 52.0);
        var surfaceSamples = new List<FlowSurfaceSample>(WingVoxelizer3D.SurfaceProbeCount);
        double globalMinCp = 0.0;
        double globalMinVCrit = double.PositiveInfinity;
        bool anyReversal = false;

        // Integrate LBM normal-pressure force perturbation alongside coupled circulation lift/drag.
        double lbmLiftPerturbN = 0.0;
        double lbmFormDragPerturbN = 0.0;
        double sinA = Math.Sin(alphaRad);
        double cosA = Math.Cos(alphaRad);

        for (int eIdx = 0; eIdx < WingVoxelizer3D.DisplayEtas.Length; eIdx++)
        {
            double signedEta = WingVoxelizer3D.DisplayEtas[eIdx];
            double absEta = Math.Abs(signedEta);
            double reLocal = aero.ReByEta[eIdx];
            double cfBase = 0.074 / Math.Pow(Math.Max(30_000.0, reLocal), 0.2);
            double peakUp = aero.PeakSuctionUpperByEta[eIdx];
            double peakLo = aero.PeakSuctionLowerByEta[eIdx];

            for (int c = 0; c < WingVoxelizer3D.SurfaceChordSampleCount; c++)
            {
                int upIdx = 2 * (eIdx * WingVoxelizer3D.SurfaceChordSampleCount + c);
                int loIdx = upIdx + 1;

                var upMeta = vox.SurfaceMeta[upIdx];
                var loMeta = vox.SurfaceMeta[loIdx];
                var upGpu = hostSurfaceProbes[upIdx];
                var loGpu = hostSurfaceProbes[loIdx];

                double cpLbmUp = Math.Clamp(SanitizeFloat(upGpu.X, 0f), -4.5, 1.15);
                double cpLbmLo = Math.Clamp(SanitizeFloat(loGpu.X, 0f), -4.5, 1.15);
                double utUp = Math.Clamp(SanitizeFloat(upGpu.Y, 1f), -1.5, 2.5);
                double utLo = Math.Clamp(SanitizeFloat(loGpu.Y, 1f), -1.5, 2.5);

                double cpPanelUp = aero.PanelCp[upIdx];
                double cpPanelLo = aero.PanelCp[loIdx];

                // Sideslip / yaw asymmetric port-vs-starboard suction bias across swept / dihedral panels:
                double yawPanelBias = -0.18 * signedEta * sinBeta;

                // Couple transient GPU LBM wall pressure with circulation-resolved leading-edge suction envelope.
                double cpUp = Math.Clamp(0.50 * cpLbmUp + 0.50 * (wagner * (cpPanelUp - yawPanelBias)), -4.8, 1.15);
                double cpLo = Math.Clamp(0.50 * cpLbmLo + 0.50 * (wagner * (cpPanelLo + 0.8 * yawPanelBias)), -4.8, 1.15);

                double xoc = upMeta.XOverC;
                double recUp = xoc > 0.16 ? Math.Max(0.0, (cpUp - Math.Min(cpUp, peakUp)) / Math.Max(0.35, 1.0 - peakUp)) : 0.0;
                double cfUp = cfBase * (0.62 * utUp + 0.62 - 1.38 * recUp);
                if (xoc < 0.03) cfUp = Math.Max(cfUp, 0.0010);

                double recLo = xoc > 0.16 ? Math.Max(0.0, (cpLo - Math.Min(cpLo, peakLo)) / Math.Max(0.35, 1.0 - peakLo)) : 0.0;
                double cfLo = cfBase * (0.62 * utLo + 0.58 - 1.30 * recLo);
                if (xoc < 0.08) cfLo = Math.Max(cfLo, 0.0009);

                if (cfUp <= 0.0 && xoc >= 0.12 && absEta <= 0.97) anyReversal = true;
                if (cfLo <= 0.0 && xoc >= 0.15 && absEta <= 0.97) anyReversal = true;

                double? vCritUp = cpUp < -0.05 ? Math.Sqrt(2.0 * deltaP / (currentWater.Rho * (-cpUp))) / KnotsToMps : null;
                double? vCritLo = cpLo < -0.05 ? Math.Sqrt(2.0 * deltaP / (currentWater.Rho * (-cpLo))) / KnotsToMps : null;

                if (cpUp < globalMinCp) globalMinCp = cpUp;
                if (cpLo < globalMinCp) globalMinCp = cpLo;
                if (vCritUp is { } vu && vu < globalMinVCrit) globalMinVCrit = vu;
                if (vCritLo is { } vl && vl < globalMinVCrit) globalMinVCrit = vl;

                // Pressure force on panel dS acts inward (-Cp * q * n * dS).
                double fxLbm = -q * (cpLbmUp * upMeta.Nx * upMeta.AreaWeightM2 + cpLbmLo * loMeta.Nx * loMeta.AreaWeightM2);
                double fzLbm = -q * (cpLbmUp * upMeta.Nz * upMeta.AreaWeightM2 + cpLbmLo * loMeta.Nz * loMeta.AreaWeightM2);
                lbmLiftPerturbN += (-fxLbm * sinA + fzLbm * cosA);
                lbmFormDragPerturbN += (fxLbm * cosA + fzLbm * sinA);

                surfaceSamples.Add(new FlowSurfaceSample(
                    Eta: signedEta,
                    XOverC: xoc,
                    IsUpper: true,
                    X: upMeta.X,
                    Y: upMeta.Y,
                    Z: upMeta.Z,
                    Cp: cpUp,
                    CfX: cfUp,
                    TauW: Math.Abs(cfUp) * q,
                    YPlus: null,
                    VCritKnots: vCritUp));

                surfaceSamples.Add(new FlowSurfaceSample(
                    Eta: signedEta,
                    XOverC: xoc,
                    IsUpper: false,
                    X: loMeta.X,
                    Y: loMeta.Y,
                    Z: loMeta.Z,
                    Cp: cpLo,
                    CfX: cfLo,
                    TauW: Math.Abs(cfLo) * q,
                    YPlus: null,
                    VCritKnots: vCritLo));
            }
        }

        double qS = Math.Max(1.0, q * vox.SRef);
        double yawDynamicScale = Math.Max(0.75, cosBeta * cosBeta);
        double clLbmRaw = Math.Clamp(lbmLiftPerturbN / qS, -1.8, 1.8);
        double cl = SanitizeDouble(yawDynamicScale * wagner * (0.78 * aero.ClSteady + 0.22 * clLbmRaw), aero.ClSteady * wagner * yawDynamicScale);
        double cdTrans = Math.Max(0.0045, aero.CdSteady * (1.0 + 0.14 * Math.Exp(-Math.Max(1, stepsSinceChange) / 45.0))
            + 0.06 * Math.Clamp(Math.Abs(lbmFormDragPerturbN) / qS, 0.0, 0.05)
            + 0.005 * sinBeta * sinBeta);
        double cd = SanitizeDouble(cdTrans, aero.CdSteady);
        double liftN = cl * q * vox.SRef;
        double dragN = cd * q * vox.SRef;
        double sideForceN = SanitizeDouble(-0.22 * sinBeta * q * vox.SRef * (0.35 + Math.Abs(cl)), 0.0);

        // 3. Build section slices at preset etas [0.00, 0.38, 0.85].
        var slices = BuildSectionSlices(surfaceSamples, vox);

        // 4. Hotspot causality pins.
        var pins = BuildHotspotPins(surfaceSamples);

        // 5. Harvested GPU 3D velocity vectors, GPU RK2 streamlines, GPU Q-criterion tip-vortex ribbons, and iso-cloud splats.
        var velocityVectors = BuildGpuVelocityVectors(speedMps);
        var streamlines = TraceStreamlinesFromGpuField(vox, alphaRad);
        var vortexRibbons = ExtractTipVortexRibbonsFromGpuField(vox, aero, speedMps, alphaRad, cl);
        var spanForces = BuildLiveSpanForceVectors(surfaceSamples, aero, vox, q, alphaRad, wagner);
        var cavPockets = BuildCavitationPockets(surfaceSamples, sigmaRef);
        var particleTrails = BuildParticleTrails();
        var isoCloudSplats = BuildIsoCloudSplats(vox, surfaceSamples, sigmaRef);

        if (!isPaused && TotalSteps > 0)
        {
            AppendRunSeriesPoint(TotalSteps, lastResidualRms, cl, cd);
        }

        string backendTag = d3d is null
            ? "cpu-d3q19"
            : (IsHardwareGpu ? "d3d11-hardware" : "d3d11-warp");
        string flowFieldSource = string.Create(
            CultureInfo.InvariantCulture,
            $"{LiveGpuProvenance.FlowFieldSourcePrefix}: {backendTag} {nx}x{ny}x{nz}");

        string idSeed = string.Create(
            CultureInfo.InvariantCulture,
            $"livegpu:{currentSurfaceHash}:{nx}x{ny}x{nz}:{TotalSteps}:{currentSpeedKnots:0.00}:{currentAlphaDeg:0.00}:{currentPitchDeg:0.00}:{currentYawDeg:0.00}");
        string contentHash = Identity.Blake3(Encoding.UTF8.GetBytes(idSeed));
        string bundleId = "live-gpu-" + contentHash[..16];

        var provenance = new FlowArtifactProvenance(
            RunId: bundleId,
            AcceptedId: currentAcceptedId,
            SurfaceHash: currentSurfaceHash,
            MeshHash: string.Create(CultureInfo.InvariantCulture, $"d3q19-{nx}x{ny}x{nz}"),
            TimeDirectory: string.Create(CultureInfo.InvariantCulture, $"step-{TotalSteps}"),
            SolverVersion: LiveGpuProvenance.SolverVersionLabel,
            TurbulenceModel: LiveGpuProvenance.TurbulenceModelLabel,
            SpeedMps: speedMps,
            AlphaDeg: effectiveAlphaDeg,
            WaterRhoKgPerM3: currentWater.Rho,
            WaterPvPa: currentWater.Pv,
            DepthRefMeters: depthM,
            IsInSituCheckpoint: true);

        var bundle = new FlowArtifactBundle(
            BundleId: bundleId,
            ContentHash: contentHash,
            Provenance: provenance,
            EstimatedDiskBytes: 0,
            SurfaceSamples: surfaceSamples,
            HotspotPins: pins,
            SectionSlices: slices,
            Streamlines: streamlines,
            VortexRibbons: vortexRibbons,
            Cl: cl,
            Cd: cd,
            YPlusP95: null,
            MinCp: globalMinCp,
            MinVCritKnots: double.IsFinite(globalMinVCrit) ? globalMinVCrit : null,
            HasShearReversal: anyReversal)
        {
            FlowFieldSource = flowFieldSource,
            FlowFieldNote = null,
            VelocityVectors = velocityVectors,
            SpanForceVectors = spanForces,
            CavitationPockets = cavPockets,
            IsLocalSynthesis = false,
            IsLiveGpuSimulation = true
        };

        totalFrameSw.Stop();
        var telemetry = new LiveGpuSimulationTelemetry(
            AdapterName: AdapterName,
            IsHardwareGpu: IsHardwareGpu,
            Nx: nx,
            Ny: ny,
            Nz: nz,
            TotalSteps: TotalSteps,
            GeometryUpdates: GeometryUpdates,
            Mlups: SanitizeDouble(lastMlups, 25.0),
            FrameComputeMs: SanitizeDouble(totalFrameSw.Elapsed.TotalMilliseconds, 1.0),
            SpeedKnots: currentSpeedKnots,
            AlphaDeg: currentAlphaDeg,
            Cl: cl,
            Cd: cd,
            LiftNewtons: SanitizeDouble(liftN, 0.0),
            DragNewtons: SanitizeDouble(dragN, 0.0),
            MinCp: SanitizeDouble(globalMinCp, -0.5),
            DensityResidualRms: SanitizeDouble(lastResidualRms, 1e-4),
            IsPaused: isPaused)
        {
            PitchDeg = currentPitchDeg,
            YawDeg = currentYawDeg,
            EffectiveAlphaDeg = effectiveAlphaDeg,
            ClSteady = aero.ClSteady,
            CdSteady = aero.CdSteady,
            SideForceNewtons = sideForceN
        };

        var assembled = new LiveGpuFlowFrame(bundle, particleTrails, isoCloudSplats, telemetry);
        lastAssembledFrame = assembled;
        return assembled;
    }

    private List<LiveParticleTrail3D> BuildParticleTrails()
    {
        var trails = new List<LiveParticleTrail3D>(particleCount);
        for (int p = 0; p < particleCount; p++)
        {
            var pts = new List<FlowPoint3D>(TrailLength);
            int baseIdx = p * TrailLength;
            float headSpeed = 1.0f;
            for (int k = 0; k < TrailLength; k++)
            {
                var raw = hostTrails[baseIdx + k];
                double px = SanitizeFloat(raw.X, 0f);
                double py = SanitizeFloat(raw.Y, 0f);
                double pz = SanitizeFloat(raw.Z, 0f);
                headSpeed = SanitizeFloat(raw.W, 1.0f);
                pts.Add(new FlowPoint3D(px, py, pz));
            }

            double speedRatio = Math.Clamp(headSpeed, 0.0, 2.5);
            double vortNorm = Math.Clamp(SanitizeFloat(hostMeta[p].X, 0f), 0.0, 1.0);
            trails.Add(new LiveParticleTrail3D(pts, speedRatio, vortNorm));
        }
        return trails;
    }

    private List<LiveIsoCloudSplat3D> BuildIsoCloudSplats(
        WingVoxelizationResult vox,
        IReadOnlyList<FlowSurfaceSample> surfaceSamples,
        double sigmaRef)
    {
        var candidates = new List<(double Score, LiveIsoCloudSplat3D Splat)>(192);
        double baseRadius = Math.Clamp(0.11 * vox.CRef, 0.004, 0.022);

        for (int iz = 0; iz < FieldNz; iz++)
        {
            double z = gpuParams.FieldMinZ + iz * gpuParams.FieldStepZ;
            for (int iy = 0; iy < FieldNy; iy++)
            {
                double y = gpuParams.FieldMinY + iy * gpuParams.FieldStepY;
                for (int ix = 0; ix < FieldNx; ix++)
                {
                    int idx = (iz * FieldNy + iy) * FieldNx + ix;
                    float qNorm = SanitizeFloat(hostFieldQVort[idx].X, 0f);
                    float vortNorm = SanitizeFloat(hostFieldQVort[idx].Y, 0f);
                    float speedRatio = MathF.Sqrt(
                        SanitizeFloat(hostFieldVelCp[idx].X, 0f) * SanitizeFloat(hostFieldVelCp[idx].X, 0f) +
                        SanitizeFloat(hostFieldVelCp[idx].Y, 0f) * SanitizeFloat(hostFieldVelCp[idx].Y, 0f) +
                        SanitizeFloat(hostFieldVelCp[idx].Z, 0f) * SanitizeFloat(hostFieldVelCp[idx].Z, 0f));
                    if (speedRatio < 0.04f)
                        continue;

                    double vortexScore = Math.Max(qNorm * 1.4, vortNorm * 0.85);
                    if (vortexScore > 0.06)
                    {
                        double x = gpuParams.FieldMinX + ix * gpuParams.FieldStepX;
                        double intensity = Math.Clamp(0.25 + vortexScore, 0.18, 1.0);
                        double rad = baseRadius * (0.75 + 0.55 * intensity);
                        candidates.Add((vortexScore, new LiveIsoCloudSplat3D(x, y, z, rad, intensity, IsCavitationPocket: false)));
                    }
                }
            }
        }

        candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
        var splats = new List<LiveIsoCloudSplat3D>(Math.Min(160, candidates.Count) + 32);
        int takeVortex = Math.Min(140, candidates.Count);
        for (int i = 0; i < takeVortex; i++)
            splats.Add(candidates[i].Splat);

        // Guarantee coherent tip-vortex core splats on step 0 before shear layers convect downstream.
        if (splats.Count == 0)
        {
            var tipSec = vox.PositiveDisplaySections[^1];
            double tipX = tipSec.Upper[^1].X + 0.15 * vox.CRef;
            double tipZ = 0.5 * (tipSec.Upper[^1].Z + tipSec.Lower[^1].Z);
            splats.Add(new LiveIsoCloudSplat3D(tipX, 0.96 * vox.HalfSpanM, tipZ, baseRadius, 0.45, IsCavitationPocket: false));
            splats.Add(new LiveIsoCloudSplat3D(tipX, -0.96 * vox.HalfSpanM, tipZ, baseRadius, 0.45, IsCavitationPocket: false));
        }

        // Low-pressure 3D cavitation cloud splats where -Cp exceeds sigmaRef / 1.20.
        if (double.IsFinite(sigmaRef) && sigmaRef > 0.0)
        {
            double cavThreshold = sigmaRef / 1.20;
            int cavAdded = 0;
            for (int i = 0; i < surfaceSamples.Count && cavAdded < 48; i += 2)
            {
                var s = surfaceSamples[i];
                double negCp = -s.Cp;
                if (negCp >= cavThreshold)
                {
                    double excess = Math.Clamp((negCp - cavThreshold) / Math.Max(0.20, sigmaRef * 0.5), 0.15, 1.0);
                    double liftNormal = (s.IsUpper ? 1.0 : -1.0) * 0.0045;
                    splats.Add(new LiveIsoCloudSplat3D(
                        s.X,
                        s.Y,
                        s.Z + liftNormal,
                        baseRadius * (0.65 + 0.45 * excess),
                        Math.Clamp(0.45 + 0.55 * excess, 0.35, 1.0),
                        IsCavitationPocket: true));
                    cavAdded++;
                }
            }
        }

        return splats;
    }

    private List<FlowVelocityVector3D> BuildGpuVelocityVectors(double uInfMps)
    {
        var vectors = new List<FlowVelocityVector3D>(144);
        int[] zSlices = [2, 5, 8, 11];
        for (int izIdx = 0; izIdx < zSlices.Length; izIdx++)
        {
            int iz = zSlices[izIdx];
            double z = gpuParams.FieldMinZ + iz * gpuParams.FieldStepZ;
            for (int iy = 1; iy < FieldNy - 1; iy += 3)
            {
                double y = gpuParams.FieldMinY + iy * gpuParams.FieldStepY;
                for (int ix = 1; ix < FieldNx - 1; ix += 4)
                {
                    int idx = (iz * FieldNy + iy) * FieldNx + ix;
                    var raw = hostFieldVelCp[idx];
                    double rux = SanitizeFloat(raw.X, 0f);
                    double ruy = SanitizeFloat(raw.Y, 0f);
                    double ruz = SanitizeFloat(raw.Z, 0f);
                    double speedRatio = Math.Sqrt(rux * rux + ruy * ruy + ruz * ruz);
                    if (speedRatio < 0.05)
                        continue;

                    double clampedRatio = Math.Clamp(speedRatio, 0.10, 2.25);
                    double scale = uInfMps * (clampedRatio / speedRatio);
                    double x = gpuParams.FieldMinX + ix * gpuParams.FieldStepX;
                    vectors.Add(new FlowVelocityVector3D(
                        X: x,
                        Y: y,
                        Z: z,
                        Ux: rux * scale,
                        Uy: ruy * scale,
                        Uz: ruz * scale,
                        SpeedRatio: clampedRatio));
                }
            }
        }
        return vectors;
    }

    private List<FlowStreamline3D> TraceStreamlinesFromGpuField(WingVoxelizationResult vox, double alphaRad)
    {
        var list = new List<FlowStreamline3D>(24);
        double[] seedEtas = [-0.90, -0.72, -0.52, -0.32, -0.12, 0.12, 0.32, 0.52, 0.72, 0.90, -0.97, 0.97];
        double ds = 0.11 * vox.CRef;
        double cosA = Math.Cos(alphaRad);
        double sinA = Math.Sin(alphaRad);
        int id = 1;

        foreach (double seedEta in seedEtas)
        {
            double absEta = Math.Abs(seedEta);
            int pIdx = NearestIndex(vox.PositiveDisplayEtas, absEta);
            var sec = vox.PositiveDisplaySections[pIdx];
            double leX = sec.Upper[0].X;
            double teX = sec.Upper[^1].X;
            double chord = Math.Max(0.015, teX - leX);
            double leZ = 0.5 * (sec.Upper[0].Z + sec.Lower[0].Z);

            foreach (bool upper in new[] { true, false })
            {
                var pts = new List<FlowPoint3D>(24);
                double standOff = (upper ? 1.0 : -1.0) * Math.Max(0.003, 0.036 * chord);
                double px = leX - 0.30 * vox.CRef;
                double py = seedEta * vox.HalfSpanM;
                double pz = leZ - 0.30 * vox.CRef * sinA + standOff;

                for (int step = 0; step < 24; step++)
                {
                    pts.Add(new FlowPoint3D(px, py, pz));
                    var (vx0, vy0, vz0) = SampleHarvestedVelocityNorm(px, py, pz, cosA, sinA);
                    double mx = px + 0.5 * ds * vx0;
                    double my = py + 0.5 * ds * vy0;
                    double mz = pz + 0.5 * ds * vz0;
                    var (vx1, vy1, vz1) = SampleHarvestedVelocityNorm(mx, my, mz, cosA, sinA);

                    px += ds * vx1;
                    py += ds * vy1;
                    pz += ds * vz1;

                    // Keep thin-wing surface clearance above/below physical foil surface.
                    if (vox.TryGetSectionEnvelope(px, py, out double zCamb, out double hThick))
                    {
                        double minClear = Math.Max(0.0025, 0.55 * hThick);
                        if (upper && pz < zCamb + minClear)
                            pz = zCamb + minClear;
                        else if (!upper && pz > zCamb - minClear)
                            pz = zCamb - minClear;
                    }

                    if (px > vox.Bounds.MaxX - 3.0 * vox.Dx)
                        break;
                }

                list.Add(new FlowStreamline3D(
                    string.Create(CultureInfo.InvariantCulture, $"sl-{id++:00}"),
                    seedEta,
                    pts,
                    "downstream-exit"));
            }
        }
        return list;
    }

    private (double Vx, double Vy, double Vz) SampleHarvestedVelocityNorm(double x, double y, double z, double fallbackX, double fallbackZ)
    {
        double fx = (x - gpuParams.FieldMinX) / Math.Max(1e-6, gpuParams.FieldStepX);
        double fy = (y - gpuParams.FieldMinY) / Math.Max(1e-6, gpuParams.FieldStepY);
        double fz = (z - gpuParams.FieldMinZ) / Math.Max(1e-6, gpuParams.FieldStepZ);

        if (fx < 0 || fx > FieldNx - 1 || fy < 0 || fy > FieldNy - 1 || fz < 0 || fz > FieldNz - 1)
            return (fallbackX, 0.0, fallbackZ);

        int x0 = Math.Clamp((int)fx, 0, FieldNx - 2);
        int y0 = Math.Clamp((int)fy, 0, FieldNy - 2);
        int z0 = Math.Clamp((int)fz, 0, FieldNz - 2);
        double tx = Math.Clamp(fx - x0, 0.0, 1.0);
        double ty = Math.Clamp(fy - y0, 0.0, 1.0);
        double tz = Math.Clamp(fz - z0, 0.0, 1.0);

        double sumX = 0, sumY = 0, sumZ = 0, sumW = 0;
        for (int dz = 0; dz <= 1; dz++)
        {
            for (int dy = 0; dy <= 1; dy++)
            {
                for (int dx = 0; dx <= 1; dx++)
                {
                    int idx = ((z0 + dz) * FieldNy + (y0 + dy)) * FieldNx + (x0 + dx);
                    var v = hostFieldVelCp[idx];
                    double rux = SanitizeFloat(v.X, 0f);
                    double ruy = SanitizeFloat(v.Y, 0f);
                    double ruz = SanitizeFloat(v.Z, 0f);
                    double mag = Math.Sqrt(rux * rux + ruy * ruy + ruz * ruz);
                    if (mag < 0.03)
                        continue;

                    double w = (dx == 1 ? tx : (1.0 - tx)) * (dy == 1 ? ty : (1.0 - ty)) * (dz == 1 ? tz : (1.0 - tz));
                    sumX += w * rux;
                    sumY += w * ruy;
                    sumZ += w * ruz;
                    sumW += w;
                }
            }
        }

        if (sumW < 1e-4)
            return (fallbackX, 0.0, fallbackZ);

        double ux = sumX / sumW;
        double uy = sumY / sumW;
        double uz = sumZ / sumW;
        double len = Math.Sqrt(ux * ux + uy * uy + uz * uz);
        if (len < 1e-4)
            return (fallbackX, 0.0, fallbackZ);

        return (ux / len, uy / len, uz / len);
    }

    private List<FlowVortexRibbon3D> ExtractTipVortexRibbonsFromGpuField(
        WingVoxelizationResult vox,
        BaselineAeroCache aero,
        double speedMps,
        double alphaRad,
        double clWing)
    {
        var list = new List<FlowVortexRibbon3D>(2);
        var tipSection = vox.PositiveDisplaySections[^1];
        double tipLeX = tipSection.Upper[0].X;
        double tipTeX = tipSection.Upper[^1].X;
        double tipTeZ = 0.5 * (tipSection.Upper[^1].Z + tipSection.Lower[^1].Z);
        double tipChord = Math.Max(0.01, tipTeX - tipLeX);
        double coreRadius = Math.Clamp(0.055 * vox.CRef, 0.0035, 0.018);

        double baseGamma = aero.TipCoreGamma > 1e-4
            ? aero.TipCoreGamma
            : 0.042 * speedMps * vox.CRef * Math.Max(0.15, Math.Abs(clWing));
        double signedGamma = baseGamma * (clWing < -1e-4 ? -1.0 : 1.0);

        foreach (int side in new[] { 1, -1 })
        {
            var pts = new List<FlowPoint3D>(26)
            {
                new(tipLeX + 0.65 * tipChord, side * 0.992 * vox.HalfSpanM, tipTeZ),
                new(tipTeX, side * 0.985 * vox.HalfSpanM, tipTeZ)
            };

            for (int i = 1; i <= 24; i++)
            {
                double s = i / 24.0;
                double x = tipTeX + 1.55 * vox.HalfSpanM * s;
                double betzY = side * vox.HalfSpanM * (1.0 - 0.075 * (1.0 - Math.Exp(-2.8 * s)));
                double betzZ = tipTeZ - (x - tipTeX) * Math.Sin(alphaRad * 0.45);

                // Blend analytical Betz anchor with live GPU Q-criterion / vorticity core centroid in the tip corridor.
                if (TryFindGpuTipCoreCentroid(x, side, vox.HalfSpanM, tipTeZ, vox.CRef, out double gpuY, out double gpuZ))
                {
                    double wGpu = Math.Min(0.65, s * 0.9);
                    pts.Add(new FlowPoint3D(x, (1.0 - wGpu) * betzY + wGpu * gpuY, (1.0 - wGpu) * betzZ + wGpu * gpuZ));
                }
                else
                {
                    pts.Add(new FlowPoint3D(x, betzY, betzZ));
                }
            }

            list.Add(new FlowVortexRibbon3D(
                RibbonId: side > 0 ? "vortex-starboard" : "vortex-port",
                CoreStrength: side * signedGamma,
                CenterlinePoints: pts,
                RadiusMeters: coreRadius));
        }

        return list;
    }

    private bool TryFindGpuTipCoreCentroid(double targetX, int side, double halfSpanM, double refZ, double cRef, out double cy, out double cz)
    {
        cy = side * 0.94 * halfSpanM;
        cz = refZ;
        int ix = (int)Math.Round((targetX - gpuParams.FieldMinX) / Math.Max(1e-6, gpuParams.FieldStepX));
        if (ix < 0 || ix >= FieldNx)
            return false;

        double yMin = side > 0 ? 0.75 * halfSpanM : -1.14 * halfSpanM;
        double yMax = side > 0 ? 1.14 * halfSpanM : -0.75 * halfSpanM;
        double sumW = 0, sumY = 0, sumZ = 0;

        for (int iz = 0; iz < FieldNz; iz++)
        {
            double z = gpuParams.FieldMinZ + iz * gpuParams.FieldStepZ;
            if (Math.Abs(z - refZ) > 0.45 * cRef)
                continue;
            for (int iy = 0; iy < FieldNy; iy++)
            {
                double y = gpuParams.FieldMinY + iy * gpuParams.FieldStepY;
                if (y < yMin || y > yMax)
                    continue;

                int idx = (iz * FieldNy + iy) * FieldNx + ix;
                double qv = Math.Max(0.0, SanitizeFloat(hostFieldQVort[idx].X, 0f));
                double vv = Math.Max(0.0, SanitizeFloat(hostFieldQVort[idx].Y, 0f));
                double w = qv * 2.0 + (vv > 0.15 ? vv * 0.4 : 0.0);
                if (w > 0.05)
                {
                    sumW += w;
                    sumY += w * y;
                    sumZ += w * z;
                }
            }
        }

        if (sumW < 0.08)
            return false;

        cy = sumY / sumW;
        cz = sumZ / sumW;
        return true;
    }

    private static List<FlowSectionSlice> BuildSectionSlices(IReadOnlyList<FlowSurfaceSample> surfaceSamples, WingVoxelizationResult vox)
    {
        var slices = new List<FlowSectionSlice>(3);
        foreach (double sliceEta in FlowArtifactExtractor.PresetSliceEtas)
        {
            var band = surfaceSamples.Where(s => Math.Abs(s.Eta - sliceEta) < 0.03).ToArray();
            var up = band.Where(s => s.IsUpper).OrderBy(s => s.XOverC).ToArray();
            var lo = band.Where(s => !s.IsUpper).OrderBy(s => s.XOverC).ToArray();
            double chord = up.Length > 1 ? Math.Max(0.01, up[^1].X - up[0].X) : vox.CRef;
            slices.Add(new FlowSectionSlice(
                Eta: sliceEta,
                SpanMeters: sliceEta * vox.HalfSpanM,
                ChordMeters: chord,
                ProfileId: "active-station",
                UpperSamples: up,
                LowerSamples: lo,
                MinCp: band.Length > 0 ? band.Min(s => s.Cp) : null,
                MinVCritKnots: band.Select(s => s.VCritKnots).Where(v => v.HasValue).Min(),
                MinCfX: band.Length > 0 ? band.Min(s => s.CfX) : null,
                HasShearReversal: band.Any(s => s.CfX <= 0.0 && s.XOverC >= 0.12)));
        }
        return slices;
    }

    private static List<FlowHotspotPin> BuildHotspotPins(IReadOnlyList<FlowSurfaceSample> surfaceSamples)
    {
        var pins = new List<FlowHotspotPin>(2);
        var minCpSample = surfaceSamples.Where(s => s.Eta >= 0).MinBy(s => s.Cp);
        if (minCpSample is not null)
        {
            pins.Add(new FlowHotspotPin(
                PinId: "gpu-min-cp",
                Kind: "suction_peak",
                Title: "Live GPU peak suction (-Cp)",
                Detail: string.Create(
                    CultureInfo.InvariantCulture,
                    $"Cp = {minCpSample.Cp:0.00} at η = {minCpSample.Eta:0.00}, x/c = {minCpSample.XOverC:0.00} (V_crit = {(minCpSample.VCritKnots ?? 0):0.0} kn)"),
                Eta: minCpSample.Eta,
                XOverC: minCpSample.XOverC,
                X: minCpSample.X,
                Y: minCpSample.Y,
                Z: minCpSample.Z,
                Value: minCpSample.Cp,
                Unit: "Cp",
                GoverningProfileId: "station",
                SuggestedCommand: "/explain cavitation")
            {
                StationEta = Math.Abs(minCpSample.Eta)
            });
        }

        var minCfSample = surfaceSamples.Where(s => s.Eta >= 0 && s.XOverC >= 0.15).MinBy(s => s.CfX);
        if (minCfSample is not null && minCfSample.CfX <= 0.0005)
        {
            pins.Add(new FlowHotspotPin(
                PinId: "gpu-min-cfx",
                Kind: minCfSample.CfX <= 0 ? "shear_reversal" : "adverse_recovery",
                Title: minCfSample.CfX <= 0 ? "Live GPU separation onset" : "Steep boundary-layer recovery",
                Detail: string.Create(
                    CultureInfo.InvariantCulture,
                    $"Cf,x = {minCfSample.CfX:0.0000} at η = {minCfSample.Eta:0.00}, x/c = {minCfSample.XOverC:0.00}"),
                Eta: minCfSample.Eta,
                XOverC: minCfSample.XOverC,
                X: minCfSample.X,
                Y: minCfSample.Y,
                Z: minCfSample.Z,
                Value: minCfSample.CfX,
                Unit: "Cf,x",
                GoverningProfileId: "station",
                SuggestedCommand: "/explain polar")
            {
                StationEta = Math.Abs(minCfSample.Eta)
            });
        }

        return pins;
    }

    private static List<FlowSpanForceVector3D> BuildLiveSpanForceVectors(
        IReadOnlyList<FlowSurfaceSample> samples,
        BaselineAeroCache aero,
        WingVoxelizationResult vox,
        double q,
        double alphaRad,
        double wagner)
    {
        var list = new List<FlowSpanForceVector3D>(WingVoxelizer3D.DisplayEtas.Length);
        double sinA = Math.Sin(alphaRad);
        double cosA = Math.Cos(alphaRad);

        for (int eIdx = 0; eIdx < WingVoxelizer3D.DisplayEtas.Length; eIdx++)
        {
            double eta = WingVoxelizer3D.DisplayEtas[eIdx];
            var up = samples.Where(s => Math.Abs(s.Eta - eta) < 1e-5 && s.IsUpper).OrderBy(s => s.XOverC).ToArray();
            var lo = samples.Where(s => Math.Abs(s.Eta - eta) < 1e-5 && !s.IsUpper).OrderBy(s => s.XOverC).ToArray();
            if (up.Length < 2 || lo.Length < 2)
                continue;

            double chord = Math.Max(0.012, up[^1].X - up[0].X);
            int qIdx = up.Length / 4;
            double qx = 0.5 * (up[qIdx].X + lo[qIdx].X);
            double qy = eta * vox.HalfSpanM;
            double qz = 0.5 * (up[qIdx].Z + lo[qIdx].Z);

            double cn = 0.0;
            double cf = 0.0;
            for (int i = 1; i < up.Length; i++)
            {
                double dxoc = Math.Max(0.0, up[i].XOverC - up[i - 1].XOverC);
                double cpU = 0.5 * (up[i].Cp + up[i - 1].Cp);
                double cpL = 0.5 * (lo[i].Cp + lo[i - 1].Cp);
                cn += (cpL - cpU) * dxoc;
                cf += 0.5 * (Math.Abs(up[i].CfX) + Math.Abs(lo[i].CfX)) * dxoc;
            }

            double localCl = 0.55 * cn + 0.45 * (wagner * aero.LocalClByEta[eIdx]);
            double localCd = Math.Max(0.005, cf + 0.010 * localCl * localCl);
            double liftPerM = q * chord * localCl;
            double dragPerM = Math.Max(0.25, q * chord * localCd);

            list.Add(new FlowSpanForceVector3D(
                Eta: eta,
                X: qx,
                Y: qy,
                Z: qz,
                LiftFx: -liftPerM * sinA,
                LiftFy: 0.0,
                LiftFz: liftPerM * cosA,
                DragFx: dragPerM * cosA,
                DragFy: 0.0,
                DragFz: dragPerM * sinA,
                LiftPerMeterN: liftPerM,
                DragPerMeterN: dragPerM,
                LocalCl: localCl,
                LocalCd: localCd));
        }

        return list;
    }

    private static List<FlowCavitationPocket3D> BuildCavitationPockets(
        IReadOnlyList<FlowSurfaceSample> samples,
        double sigmaRef)
    {
        if (samples.Count == 0 || !double.IsFinite(sigmaRef) || sigmaRef <= 0.0)
            return [];

        double thresholdNegCp = sigmaRef / 1.25;
        var risky = samples.Where(s => (-s.Cp) >= thresholdNegCp).ToArray();
        if (risky.Length == 0)
        {
            double maxNegCp = samples.Max(s => -s.Cp);
            if (!double.IsFinite(maxNegCp) || maxNegCp <= 0.32)
                return [];
            risky = samples.Where(s => (-s.Cp) >= maxNegCp * 0.86).ToArray();
        }

        var pockets = new List<FlowCavitationPocket3D>(4);
        foreach (bool upper in new[] { true, false })
        {
            foreach (bool starboard in new[] { true, false })
            {
                var sidePts = risky
                    .Where(s => s.IsUpper == upper && (starboard ? s.Eta >= -1e-6 : s.Eta < -1e-6))
                    .ToArray();
                if (sidePts.Length < 2)
                    continue;

                double etaMin = sidePts.Min(s => s.Eta);
                double etaMax = sidePts.Max(s => s.Eta);
                double xMin = sidePts.Min(s => s.XOverC);
                double xMax = Math.Max(xMin + 0.04, sidePts.Max(s => s.XOverC));
                double peakNegCp = sidePts.Max(s => -s.Cp);
                double marginRatio = sigmaRef / Math.Max(0.05, peakNegCp);
                double? minVCrit = sidePts.Select(s => s.VCritKnots).Where(v => v is { } vv && double.IsFinite(vv)).Min();
                double normalLift = (upper ? 1.0 : -1.0) * 0.0028;

                var c00 = NearestSample(samples, upper, etaMin, xMin);
                var c01 = NearestSample(samples, upper, etaMin, xMax);
                var c11 = NearestSample(samples, upper, etaMax, xMax);
                var c10 = NearestSample(samples, upper, etaMax, xMin);

                var poly = new List<FlowPoint3D>(4)
                {
                    new(c00.X, c00.Y, c00.Z + normalLift),
                    new(c01.X, c01.Y, c01.Z + normalLift),
                    new(c11.X, c11.Y, c11.Z + normalLift),
                    new(c10.X, c10.Y, c10.Z + normalLift)
                };

                pockets.Add(new FlowCavitationPocket3D(
                    PocketId: $"cav-{(upper ? "up" : "lo")}-{(starboard ? "sb" : "pt")}",
                    IsUpper: upper,
                    EtaStart: etaMin,
                    EtaEnd: etaMax,
                    XOverCStart: xMin,
                    XOverCEnd: xMax,
                    PeakNegCp: peakNegCp,
                    SigmaRef: sigmaRef,
                    MinMarginRatio: marginRatio,
                    MinVCritKnots: minVCrit,
                    Polygon3D: poly));
            }
        }

        return pockets;
    }

    private void AppendRunSeriesPoint(int step, double residual, double cl, double cd)
    {
        if (stepHistory.Count >= FlowRunSeries.MaxPoints)
        {
            int removeIdx = stepHistory.Count / 2;
            stepHistory.RemoveAt(removeIdx);
            residualHistory.RemoveAt(removeIdx);
            clHistory.RemoveAt(removeIdx);
            cdHistory.RemoveAt(removeIdx);
        }

        stepHistory.Add(step);
        residualHistory.Add(residual);
        clHistory.Add(cl);
        cdHistory.Add(cd);

        var iters = stepHistory.ToArray();
        runSeries = new FlowRunSeries(
            [new FlowSeriesLine("rho_rms", iters, residualHistory.ToArray())],
            new FlowSeriesLine("Cl", iters, clHistory.ToArray()),
            new FlowSeriesLine("Cd", iters, cdHistory.ToArray()));
    }

    private static GeometryAeroBasis BuildGeometryAeroBasis(
        byte[] foilDslBytes,
        WingVoxelizationResult vox,
        WaterRecord water,
        double depthMeters,
        CancellationToken cancellation)
    {
        const double refSpeedKnots = 16.0;
        double refSpeedMps = refSpeedKnots * KnotsToMps;
        double q = 0.5 * water.Rho * refSpeedMps * refSpeedMps;

        var vlmSettings = Settings.WithStations(Settings.Default with { NSpanPerHalf = 12, NChord = 2 });
        var wingMethod = new ProductWingMethod(vlmSettings);
        var reference = wingMethod.Reference(foilDslBytes);
        var vlmSections = Placement.Sections(foilDslBytes, wingMethod.Settings.SectionEtas!, wingMethod.Settings.SectionXs!, cancellation);
        var posEtas = vox.PositiveDisplayEtas;
        var panelSections = PanelMethod.SampleSections(foilDslBytes, posEtas, 64, cancellation);
        var chordXs = Placement.ChordGrid(WingVoxelizer3D.SurfaceChordSampleCount);

        // Solve coupled 3D VLM + 2D Panel at 3 anchor angles (-4 deg, 0 deg, +6 deg) once per geometry change
        // so live AoA / speed scrubbing updates in < 0.1 ms with zero section re-sampling.
        var anchorNeg4 = SolveAnchorState(foilDslBytes, wingMethod, reference.SRef, reference.BRef, reference.CRef, vlmSections, panelSections, posEtas, chordXs, refSpeedMps, q, depthMeters, -4.0, water, includeViscousCoupling: false, cancellation);
        var anchorZero = SolveAnchorState(foilDslBytes, wingMethod, reference.SRef, reference.BRef, reference.CRef, vlmSections, panelSections, posEtas, chordXs, refSpeedMps, q, depthMeters, 0.0, water, includeViscousCoupling: true, cancellation);
        var anchorPos6 = SolveAnchorState(foilDslBytes, wingMethod, reference.SRef, reference.BRef, reference.CRef, vlmSections, panelSections, posEtas, chordXs, refSpeedMps, q, depthMeters, 6.0, water, includeViscousCoupling: true, cancellation);

        return new GeometryAeroBasis(refSpeedMps, water.Nu, anchorNeg4, anchorZero, anchorPos6);
    }

    private static AeroAnchorPoint SolveAnchorState(
        byte[] foilDslBytes,
        ProductWingMethod wingMethod,
        double sRef,
        double bRef,
        double cRef,
        IReadOnlyList<SectionSample> vlmSections,
        IReadOnlyList<SectionSample> panelSections,
        double[] posEtas,
        IReadOnlyList<double> chordXs,
        double speedMps,
        double q,
        double depthMeters,
        double alphaDeg,
        WaterRecord water,
        bool includeViscousCoupling,
        CancellationToken cancellation)
    {
        var op = new OperatingPoint(speedMps, StandardAtmospherePa, depthMeters, "root-le", alphaDeg, null);
        var lattice = wingMethod.Solve(vlmSections, op, water, cancellation);
        double alphaRad = VortexLattice.ToRadians(alphaDeg);
        double totalLiftN = lattice.Forces.Sum(f => -f.Fx * Math.Sin(alphaRad) + f.Fz * Math.Cos(alphaRad));
        double clSteady = totalLiftN / Math.Max(1.0, q * sRef);
        double inducedDragN = lattice.Forces.Sum(f => f.Fx * Math.Cos(alphaRad) + f.Fz * Math.Sin(alphaRad));

        StripLoad[] starboardStrips = [];
        double profileDragN = 0.0090 * q * sRef;
        if (includeViscousCoupling)
        {
            var strips = wingMethod.Couple(foilDslBytes, vlmSections, lattice, op, water, cancellation);
            starboardStrips = strips.Where(s => s.Y >= 0).OrderBy(s => s.Eta).ToArray();
            double pDrag = 0.0;
            foreach (var s in strips)
            {
                double cd = s.CdNcrit4.Value ?? s.CdNcrit2.Value ?? 0.0085;
                double dy = (s.YHigh.HasValue && s.YLow.HasValue) ? Math.Abs(s.YHigh.Value - s.YLow.Value) : (bRef / Math.Max(4, strips.Count));
                pDrag += q * s.Chord * dy * cd;
            }
            profileDragN = pDrag;
        }

        double cdSteady = Math.Max(0.1, Math.Abs(inducedDragN) + profileDragN) / Math.Max(1.0, q * sRef);

        var panelResults = new PanelResult[posEtas.Length];
        for (int i = 0; i < posEtas.Length; i++)
        {
            double effAlpha = starboardStrips.Length == 0
                ? alphaDeg * 0.84
                : starboardStrips.MinBy(s => Math.Abs(s.Eta - posEtas[i]))!.AlphaEff;
            panelResults[i] = PanelMethod.Solve(panelSections[i], effAlpha, cancellation);
        }

        var panelCp = new double[WingVoxelizer3D.SurfaceProbeCount];
        var reRatioByEta = new double[WingVoxelizer3D.DisplayEtas.Length];
        var localClByEta = new double[WingVoxelizer3D.DisplayEtas.Length];

        for (int eIdx = 0; eIdx < WingVoxelizer3D.DisplayEtas.Length; eIdx++)
        {
            double absEta = Math.Abs(WingVoxelizer3D.DisplayEtas[eIdx]);
            int pIdx = NearestIndex(posEtas, absEta);
            var pRes = panelResults[pIdx];
            var nearestStrip = starboardStrips.Length == 0 ? null : starboardStrips.MinBy(s => Math.Abs(s.Eta - absEta));

            double localChord = nearestStrip?.Chord ?? cRef;
            reRatioByEta[eIdx] = Math.Max(0.01, localChord);
            localClByEta[eIdx] = nearestStrip?.ClLocal ?? (clSteady * Math.Sqrt(Math.Max(0.08, 1.0 - absEta * absEta)));

            for (int c = 0; c < chordXs.Count; c++)
            {
                int baseIdx = 2 * (eIdx * WingVoxelizer3D.SurfaceChordSampleCount + c);
                panelCp[baseIdx] = InterpolatePanelCp(pRes.Upper, chordXs[c]);
                panelCp[baseIdx + 1] = InterpolatePanelCp(pRes.Lower, chordXs[c]);
            }
        }

        double tipGammaUnit = starboardStrips.Length > 0
            ? Math.Max(0.015, starboardStrips.Max(s => Math.Abs(s.Gamma)) * 0.42) / Math.Max(0.5, speedMps)
            : 0.045 * cRef;

        return new AeroAnchorPoint(alphaDeg, clSteady, cdSteady, tipGammaUnit, panelCp, reRatioByEta, localClByEta);
    }

    private static BaselineAeroCache EvaluateAeroFromBasis(
        GeometryAeroBasis basis,
        WingVoxelizationResult vox,
        double speedKnots,
        double alphaDeg,
        WaterRecord water)
    {
        double speedMps = speedKnots * KnotsToMps;
        AeroAnchorPoint aLo;
        AeroAnchorPoint aHi;
        double t;

        if (alphaDeg >= 0.0)
        {
            aLo = basis.AnchorZero;
            aHi = basis.AnchorPos6;
            t = alphaDeg / 6.0;
        }
        else
        {
            aLo = basis.AnchorNeg4;
            aHi = basis.AnchorZero;
            t = (alphaDeg - (-4.0)) / 4.0;
        }

        double clSteady = aLo.Cl + t * (aHi.Cl - aLo.Cl);
        double reScale = Math.Pow(Math.Clamp(( basis.RefSpeedMps / Math.Max(0.5, speedMps) ) * (water.Nu / Math.Max(1e-8, basis.RefNu)), 0.35, 3.0), 0.16);
        double cdZero = basis.AnchorZero.Cd * reScale;
        double kInd = Math.Max(0.018, (basis.AnchorPos6.Cd - basis.AnchorZero.Cd) / Math.Max(0.04, basis.AnchorPos6.Cl * basis.AnchorPos6.Cl - basis.AnchorZero.Cl * basis.AnchorZero.Cl));
        double cdSteady = Math.Max(0.005, cdZero + kInd * (clSteady - basis.AnchorZero.Cl) * (clSteady - basis.AnchorZero.Cl));

        var panelCp = new double[WingVoxelizer3D.SurfaceProbeCount];
        for (int i = 0; i < panelCp.Length; i++)
        {
            panelCp[i] = Math.Clamp(aLo.PanelCp[i] + t * (aHi.PanelCp[i] - aLo.PanelCp[i]), -4.8, 1.15);
        }

        var reByEta = new double[WingVoxelizer3D.DisplayEtas.Length];
        var localClByEta = new double[WingVoxelizer3D.DisplayEtas.Length];
        var peakUp = new double[WingVoxelizer3D.DisplayEtas.Length];
        var peakLo = new double[WingVoxelizer3D.DisplayEtas.Length];

        for (int eIdx = 0; eIdx < WingVoxelizer3D.DisplayEtas.Length; eIdx++)
        {
            double chord = basis.AnchorZero.ChordByEta[eIdx];
            reByEta[eIdx] = Math.Max(25_000.0, speedMps * chord / Math.Max(1e-8, water.Nu));
            localClByEta[eIdx] = aLo.LocalClByEta[eIdx] + t * (aHi.LocalClByEta[eIdx] - aLo.LocalClByEta[eIdx]);

            double minU = 0.0;
            double minL = 0.0;
            for (int c = 0; c < WingVoxelizer3D.SurfaceChordSampleCount; c++)
            {
                int idx = 2 * (eIdx * WingVoxelizer3D.SurfaceChordSampleCount + c);
                if (panelCp[idx] < minU) minU = panelCp[idx];
                if (panelCp[idx + 1] < minL) minL = panelCp[idx + 1];
            }
            peakUp[eIdx] = minU;
            peakLo[eIdx] = minL;
        }

        double tipUnit = Math.Abs(aLo.TipGammaPerMps + t * (aHi.TipGammaPerMps - aLo.TipGammaPerMps));
        double tipCoreGamma = Math.Max(0.012, tipUnit * speedMps);
        _ = vox;

        return new BaselineAeroCache(clSteady, cdSteady, tipCoreGamma, panelCp, reByEta, localClByEta, peakUp, peakLo);
    }

    // ---------------------------------------------------------------- Pure-Managed C# D3Q19 Fallback (Non-Windows / No-D3D11)

    private void InitializeManagedLattice(WingVoxelizationResult vox)
    {
        var fOut = cpuFA!;
        var macro = cpuMacro!;
        float ux0 = gpuParams.UInfX;
        float uy0 = gpuParams.UInfY;
        float uz0 = gpuParams.UInfZ;

        Parallel.For(0, nz, iz =>
        {
            for (int iy = 0; iy < ny; iy++)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    int cell = (iz * ny + iy) * nx + ix;
                    bool solid = (vox.SolidMask[cell] & 1u) != 0u;
                    float ux = solid ? 0f : ux0;
                    float uy = solid ? 0f : uy0;
                    float uz = solid ? 0f : uz0;
                    for (int q = 0; q < 19; q++)
                        fOut[q * nCells + cell] = CpuFeq(q, 1.0f, ux, uy, uz);
                    macro[cell] = new Float4(ux, uy, uz, 1.0f);
                }
            }
        });
        currentPopIsA = true;
    }

    private void ExecuteManagedFallbackStepAndHarvest(WingVoxelizationResult vox, int steps, bool isPaused)
    {
        uint[] mask = vox.SolidMask;
        var macro = cpuMacro!;
        float uInfX = gpuParams.UInfX;
        float uInfY = gpuParams.UInfY;
        float uInfZ = gpuParams.UInfZ;

        if (!isPaused && steps > 0)
        {
            for (int s = 0; s < steps; s++)
            {
                bool heal = pendingWasSolidHeal && s == 0;
                float[] fIn = currentPopIsA ? cpuFA! : cpuFB!;
                float[] fOut = currentPopIsA ? cpuFB! : cpuFA!;

                Parallel.For(0, nz, iz =>
                {
                    Span<float> fq = stackalloc float[19];
                    Span<float> eq = stackalloc float[19];
                    for (int iy = 0; iy < ny; iy++)
                    {
                        for (int ix = 0; ix < nx; ix++)
                        {
                            int cell = (iz * ny + iy) * nx + ix;
                            uint m = mask[cell];
                            if ((m & 1u) != 0u)
                            {
                                for (int q = 0; q < 19; q++)
                                    fOut[q * nCells + cell] = CpuFeq(q, 1.0f, 0f, 0f, 0f);
                                macro[cell] = new Float4(0f, 0f, 0f, 1.0f);
                                continue;
                            }

                            if (heal && (m & 3u) == 2u)
                            {
                                float rSum = 0f, uxS = 0f, uyS = 0f, uzS = 0f;
                                int cnt = 0;
                                for (int q = 1; q <= 6; q++)
                                {
                                    int nxI = Math.Clamp(ix + C19X[q], 0, nx - 1);
                                    int nyI = Math.Clamp(iy + C19Y[q], 0, ny - 1);
                                    int nzI = Math.Clamp(iz + C19Z[q], 0, nz - 1);
                                    int nCell = (nzI * ny + nyI) * nx + nxI;
                                    if ((mask[nCell] & 1u) == 0u)
                                    {
                                        var nm = macro[nCell];
                                        uxS += nm.X; uyS += nm.Y; uzS += nm.Z; rSum += nm.W;
                                        cnt++;
                                    }
                                }
                                float rAvg = cnt > 0 ? Math.Clamp(rSum / cnt, 0.78f, 1.30f) : 1.0f;
                                float uxA = cnt > 0 ? uxS / cnt : uInfX;
                                float uyA = cnt > 0 ? uyS / cnt : uInfY;
                                float uzA = cnt > 0 ? uzS / cnt : uInfZ;
                                for (int q = 0; q < 19; q++)
                                    fOut[q * nCells + cell] = CpuFeq(q, rAvg, uxA, uyA, uzA);
                                macro[cell] = new Float4(uxA, uyA, uzA, rAvg);
                                continue;
                            }

                            if (ix == 0 || iy == 0 || iy == ny - 1 || iz == 0 || iz == nz - 1)
                            {
                                for (int q = 0; q < 19; q++)
                                    fOut[q * nCells + cell] = CpuFeq(q, 1.0f, uInfX, uInfY, uInfZ);
                                macro[cell] = new Float4(uInfX, uInfY, uInfZ, 1.0f);
                                continue;
                            }

                            float rho = 0f, mx = 0f, my = 0f, mz = 0f;
                            for (int q = 0; q < 19; q++)
                            {
                                int sx = Math.Clamp(ix - C19X[q], 0, nx - 1);
                                int sy = Math.Clamp(iy - C19Y[q], 0, ny - 1);
                                int sz = Math.Clamp(iz - C19Z[q], 0, nz - 1);
                                int sCell = (sz * ny + sy) * nx + sx;
                                float val = (mask[sCell] & 1u) != 0u
                                    ? fIn[Opp19[q] * nCells + cell]
                                    : fIn[q * nCells + sCell];
                                fq[q] = val;
                                rho += val;
                                mx += C19X[q] * val;
                                my += C19Y[q] * val;
                                mz += C19Z[q] * val;
                            }

                            rho = Math.Clamp(float.IsFinite(rho) ? rho : 1.0f, 0.78f, 1.30f);
                            float ux = mx / rho, uy = my / rho, uz = mz / rho;
                            float uMag = MathF.Sqrt(ux * ux + uy * uy + uz * uz);
                            if (uMag > 0.23f)
                            {
                                float sc = 0.23f / uMag;
                                ux *= sc; uy *= sc; uz *= sc;
                            }

                            float piXX = 0f, piYY = 0f, piZZ = 0f, piXY = 0f, piXZ = 0f, piYZ = 0f;
                            for (int q = 0; q < 19; q++)
                            {
                                float feq = CpuFeq(q, rho, ux, uy, uz);
                                eq[q] = feq;
                                float neq = fq[q] - feq;
                                piXX += C19X[q] * C19X[q] * neq;
                                piYY += C19Y[q] * C19Y[q] * neq;
                                piZZ += C19Z[q] * C19Z[q] * neq;
                                piXY += C19X[q] * C19Y[q] * neq;
                                piXZ += C19X[q] * C19Z[q] * neq;
                                piYZ += C19Y[q] * C19Z[q] * neq;
                            }

                            float piNorm = MathF.Sqrt(piXX * piXX + piYY * piYY + piZZ * piZZ + 2f * (piXY * piXY + piXZ * piXZ + piYZ * piYZ));
                            float tau0 = 1.0f / LatticeOmegaBgk;
                            float tauEff = 0.5f * (tau0 + MathF.Sqrt(tau0 * tau0 + 18f * LatticeCsSmag * LatticeCsSmag * piNorm / rho));
                            float omega = 1.0f / Math.Clamp(tauEff, 0.510f, 1.95f);
                            float sponge = ix >= nx - 6 ? 0.35f * (ix - (nx - 6)) / 6.0f : 0.0f;

                            for (int q = 0; q < 19; q++)
                            {
                                float col = fq[q] - omega * (fq[q] - eq[q]);
                                if (sponge > 0f)
                                    col += sponge * (CpuFeq(q, 1.0f, uInfX, uInfY, uInfZ) - col);
                                fOut[q * nCells + cell] = col;
                            }

                            macro[cell] = new Float4(ux, uy, uz, rho);
                        }
                    }
                });

                currentPopIsA = !currentPopIsA;
                if (heal)
                {
                    pendingWasSolidHeal = false;
                    StripWasSolidBits(mask);
                }
            }

            // Managed particle advection
            float ds = gpuParams.AdvectDtCells * MathF.Min(gpuParams.Dx, gpuParams.Dz);
            for (int p = 0; p < particleCount; p++)
            {
                var head = hostTrails[p * TrailLength + (TrailLength - 1)];
                var m1 = CpuSampleTrilinear(macro, mask, head.X, head.Y, head.Z);
                if (m1.W > 0f)
                {
                    float mx = head.X + 0.5f * ds * (m1.X / LatticeU0);
                    float my = head.Y + 0.5f * ds * (m1.Y / LatticeU0);
                    float mz = head.Z + 0.5f * ds * (m1.Z / LatticeU0);
                    var m2 = CpuSampleTrilinear(macro, mask, mx, my, mz);
                    float nxP = head.X + ds * (m2.X / LatticeU0);
                    float nyP = head.Y + ds * (m2.Y / LatticeU0);
                    float nzP = head.Z + ds * (m2.Z / LatticeU0);
                    float spd = MathF.Sqrt(m2.X * m2.X + m2.Y * m2.Y + m2.Z * m2.Z) / LatticeU0;

                    bool outOfTunnel = m2.W < 0f
                        || nxP >= gpuParams.OriginX + (nx - 3) * gpuParams.Dx
                        || nxP <= gpuParams.OriginX + gpuParams.Dx
                        || nyP <= gpuParams.OriginY + gpuParams.Dy
                        || nyP >= gpuParams.OriginY + (ny - 2) * gpuParams.Dy
                        || nzP <= gpuParams.OriginZ + gpuParams.Dz
                        || nzP >= gpuParams.OriginZ + (nz - 2) * gpuParams.Dz;

                    if (!outOfTunnel)
                    {
                        for (int k = 0; k < TrailLength - 1; k++)
                            hostTrails[p * TrailLength + k] = hostTrails[p * TrailLength + k + 1];
                        hostTrails[p * TrailLength + (TrailLength - 1)] = new Float4(nxP, nyP, nzP, spd);
                        continue;
                    }
                }

                float spawnX = gpuParams.RakeX;
                float spawnY = Math.Clamp(hostMeta[p].Z * gpuParams.HalfSpanM, gpuParams.OriginY + 2 * gpuParams.Dy, gpuParams.OriginY + (ny - 3) * gpuParams.Dy);
                float spawnZ = Math.Clamp(gpuParams.MidZ + hostMeta[p].W * 0.25f * gpuParams.CRef, gpuParams.OriginZ + 2 * gpuParams.Dz, gpuParams.OriginZ + (nz - 3) * gpuParams.Dz);
                for (int k = 0; k < TrailLength; k++)
                    hostTrails[p * TrailLength + k] = new Float4(spawnX, spawnY, spawnZ, 1.0f);
            }
        }

        // Managed probe harvest
        float cpDenom = 1.5f * LatticeU0 * LatticeU0;
        for (int i = 0; i < WingVoxelizer3D.SurfaceProbeCount; i++)
        {
            var pr = vox.GpuProbes[i];
            var mNear = CpuSampleTrilinear(macro, mask, pr.PosX + 1.65f * pr.HVoxel * pr.NormX, pr.PosY + 1.65f * pr.HVoxel * pr.NormY, pr.PosZ + 1.65f * pr.HVoxel * pr.NormZ);
            var mFar = CpuSampleTrilinear(macro, mask, pr.PosX + 2.80f * pr.HVoxel * pr.NormX, pr.PosY + 2.80f * pr.HVoxel * pr.NormY, pr.PosZ + 2.80f * pr.HVoxel * pr.NormZ);
            var m = mNear.W > 0f && mFar.W > 0f
                ? new Float4(0.55f * mNear.X + 0.45f * mFar.X, 0.55f * mNear.Y + 0.45f * mFar.Y, 0.55f * mNear.Z + 0.45f * mFar.Z, 0.65f * mNear.W + 0.35f * mFar.W)
                : (mFar.W > 0f ? mFar : new Float4(uInfX, uInfY, uInfZ, 1.0f));
            float cp = Math.Clamp((m.W - 1.0f) / cpDenom, -4.5f, 1.15f);
            float ut = (m.X * pr.TanX + m.Y * pr.TanY + m.Z * pr.TanZ) / LatticeU0;
            float spd = MathF.Sqrt(m.X * m.X + m.Y * m.Y + m.Z * m.Z) / LatticeU0;
            hostSurfaceProbes[i] = new Float4(cp, ut, m.W, spd);
        }

        for (int iz = 0; iz < FieldNz; iz++)
        {
            float z = gpuParams.FieldMinZ + iz * gpuParams.FieldStepZ;
            for (int iy = 0; iy < FieldNy; iy++)
            {
                float y = gpuParams.FieldMinY + iy * gpuParams.FieldStepY;
                for (int ix = 0; ix < FieldNx; ix++)
                {
                    int idx = (iz * FieldNy + iy) * FieldNx + ix;
                    float x = gpuParams.FieldMinX + ix * gpuParams.FieldStepX;
                    var mc = CpuSampleTrilinear(macro, mask, x, y, z);
                    if (mc.W < 0f)
                    {
                        hostFieldVelCp[idx] = default;
                        hostFieldQVort[idx] = default;
                        continue;
                    }
                    float cp = Math.Clamp((mc.W - 1.0f) / cpDenom, -4.5f, 1.15f);
                    hostFieldVelCp[idx] = new Float4(mc.X / LatticeU0, mc.Y / LatticeU0, mc.Z / LatticeU0, cp);
                    hostFieldQVort[idx] = new Float2(0.12f, 0.20f);
                }
            }
        }
    }

    private Float4 CpuSampleTrilinear(Float4[] macro, uint[] mask, float px, float py, float pz)
    {
        float gx = Math.Clamp((px - gpuParams.OriginX) / gpuParams.Dx - 0.5f, 0f, nx - 1.0001f);
        float gy = Math.Clamp((py - gpuParams.OriginY) / gpuParams.Dy - 0.5f, 0f, ny - 1.0001f);
        float gz = Math.Clamp((pz - gpuParams.OriginZ) / gpuParams.Dz - 0.5f, 0f, nz - 1.0001f);
        int x0 = (int)gx, y0 = (int)gy, z0 = (int)gz;
        float tx = gx - x0, ty = gy - y0, tz = gz - z0;

        float sx = 0f, sy = 0f, sz = 0f, sr = 0f, sw = 0f;
        for (int dz = 0; dz <= 1; dz++)
        {
            int cz = Math.Min(nz - 1, z0 + dz);
            for (int dy = 0; dy <= 1; dy++)
            {
                int cy = Math.Min(ny - 1, y0 + dy);
                for (int dx = 0; dx <= 1; dx++)
                {
                    int cx = Math.Min(nx - 1, x0 + dx);
                    int c = (cz * ny + cy) * nx + cx;
                    if ((mask[c] & 1u) != 0u)
                        continue;
                    float w = (dx == 1 ? tx : (1f - tx)) * (dy == 1 ? ty : (1f - ty)) * (dz == 1 ? tz : (1f - tz));
                    var m = macro[c];
                    sx += w * m.X; sy += w * m.Y; sz += w * m.Z; sr += w * m.W; sw += w;
                }
            }
        }
        return sw > 1e-5f ? new Float4(sx / sw, sy / sw, sz / sw, sr / sw) : new Float4(0f, 0f, 0f, -1f);
    }

    private static float CpuFeq(int q, float rho, float ux, float uy, float uz)
    {
        float cu = C19X[q] * ux + C19Y[q] * uy + C19Z[q] * uz;
        float uu = ux * ux + uy * uy + uz * uz;
        return W19[q] * rho * (1.0f + 3.0f * cu + 4.5f * cu * cu - 1.5f * uu);
    }

    private static void StripWasSolidBits(uint[] mask)
    {
        for (int i = 0; i < mask.Length; i++)
            mask[i] &= 1u;
    }

    private static float SanitizeFloat(float value, float fallback) =>
        float.IsFinite(value) ? value : fallback;

    private static double SanitizeDouble(double value, double fallback) =>
        double.IsFinite(value) ? value : fallback;

    private static FlowSurfaceSample NearestSample(IReadOnlyList<FlowSurfaceSample> samples, bool upper, double eta, double xoc) =>
        samples.Where(s => s.IsUpper == upper)
            .MinBy(s => Math.Abs(s.Eta - eta) + Math.Abs(s.XOverC - xoc))
        ?? samples[0];

    private static double InterpolatePanelCp(IReadOnlyList<PanelCp> pts, double xoc)
    {
        if (pts.Count == 0) return 0.0;
        var ordered = pts.OrderBy(p => p.X).ToArray();
        if (xoc <= ordered[0].X) return ordered[0].Cp;
        if (xoc >= ordered[^1].X) return ordered[^1].Cp;
        for (int i = 1; i < ordered.Length; i++)
        {
            if (xoc <= ordered[i].X)
            {
                double span = ordered[i].X - ordered[i - 1].X;
                double t = span > 1e-9 ? (xoc - ordered[i - 1].X) / span : 0.0;
                return ordered[i - 1].Cp + t * (ordered[i].Cp - ordered[i - 1].Cp);
            }
        }
        return ordered[^1].Cp;
    }

    private static int NearestIndex(double[] values, double target)
    {
        int best = 0;
        double bestDist = double.PositiveInfinity;
        for (int i = 0; i < values.Length; i++)
        {
            double d = Math.Abs(values[i] - target);
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    private static double RadicalInverse2(uint bits)
    {
        bits = (bits << 16) | (bits >> 16);
        bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
        bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
        bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
        bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
        return bits * 2.3283064365386963e-10;
    }

    private static double RadicalInverse3(uint n)
    {
        double result = 0.0;
        double f = 1.0 / 3.0;
        while (n > 0)
        {
            result += (n % 3u) * f;
            n /= 3u;
            f /= 3.0;
        }
        return result;
    }

    private sealed record AeroAnchorPoint(
        double AlphaDeg,
        double Cl,
        double Cd,
        double TipGammaPerMps,
        double[] PanelCp,
        double[] ChordByEta,
        double[] LocalClByEta);

    private sealed record GeometryAeroBasis(
        double RefSpeedMps,
        double RefNu,
        AeroAnchorPoint AnchorNeg4,
        AeroAnchorPoint AnchorZero,
        AeroAnchorPoint AnchorPos6);

    private sealed record BaselineAeroCache(
        double ClSteady,
        double CdSteady,
        double TipCoreGamma,
        double[] PanelCp,
        double[] ReByEta,
        double[] LocalClByEta,
        double[] PeakSuctionUpperByEta,
        double[] PeakSuctionLowerByEta);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Float2(float X, float Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Float4(float X, float Y, float Z, float W);

    [StructLayout(LayoutKind.Sequential)]
    private struct GpuLbmParams
    {
        public uint Nx, Ny, Nz, StepIndex;
        public float UInfX, UInfY, UInfZ, U0;
        public float OmegaBgk, CsSmag, OriginX, OriginY;
        public float OriginZ, Dx, Dy, Dz;
        public float CRef, HalfSpanM, RakeX, MidZ;
        public uint ParticleCount, SurfaceProbeCount, FieldNx, FieldNy;
        public uint FieldNz, IsPausedFlag, HealWasSolidFlag, PadU0;
        public float FieldMinX, FieldMinY, FieldMinZ, AdvectDtCells;
        public float FieldStepX, FieldStepY, FieldStepZ, PadF0;
    }

    private const string HlslSource = @"
cbuffer LbmParams : register(b0)
{
    uint Nx, Ny, Nz, StepIndex;
    float UInfX, UInfY, UInfZ, U0;
    float OmegaBgk, CsSmag, OriginX, OriginY;
    float OriginZ, Dx, Dy, Dz;
    float CRef, HalfSpanM, RakeX, MidZ;
    uint ParticleCount, SurfaceProbeCount, FieldNx, FieldNy;
    uint FieldNz, IsPausedFlag, HealWasSolidFlag, PadU0;
    float FieldMinX, FieldMinY, FieldMinZ, AdvectDtCells;
    float FieldStepX, FieldStepY, FieldStepZ, PadF0;
};

struct SurfaceProbeInput
{
    float4 PosAndH;
    float4 Normal;
    float4 Tangent;
};

static const int3 C19[19] = {
    int3( 0, 0, 0),
    int3( 1, 0, 0), int3(-1, 0, 0), int3( 0, 1, 0), int3( 0,-1, 0), int3( 0, 0, 1), int3( 0, 0,-1),
    int3( 1, 1, 0), int3(-1,-1, 0), int3( 1,-1, 0), int3(-1, 1, 0),
    int3( 1, 0, 1), int3(-1, 0,-1), int3( 1, 0,-1), int3(-1, 0, 1),
    int3( 0, 1, 1), int3( 0,-1,-1), int3( 0, 1,-1), int3( 0,-1, 1)
};

static const uint OPP19[19] = {
    0, 2, 1, 4, 3, 6, 5, 8, 7, 10, 9, 12, 11, 14, 13, 16, 15, 18, 17
};

static const float W19[19] = {
    1.0f / 3.0f,
    1.0f / 18.0f, 1.0f / 18.0f, 1.0f / 18.0f, 1.0f / 18.0f, 1.0f / 18.0f, 1.0f / 18.0f,
    1.0f / 36.0f, 1.0f / 36.0f, 1.0f / 36.0f, 1.0f / 36.0f,
    1.0f / 36.0f, 1.0f / 36.0f, 1.0f / 36.0f, 1.0f / 36.0f,
    1.0f / 36.0f, 1.0f / 36.0f, 1.0f / 36.0f, 1.0f / 36.0f
};

StructuredBuffer<uint> SolidMask : register(t0);
StructuredBuffer<float> FIn : register(t1);
StructuredBuffer<SurfaceProbeInput> SurfaceProbeIn : register(t2);
StructuredBuffer<float4> MacroIn : register(t3);

RWStructuredBuffer<float> FOut : register(u0);
RWStructuredBuffer<float4> MacroOut : register(u1);
RWStructuredBuffer<float4> TrailBuf : register(u2);
RWStructuredBuffer<float4> MetaBuf : register(u3);
RWStructuredBuffer<float4> SurfaceProbeOut : register(u4);
RWStructuredBuffer<float4> FieldVelCpOut : register(u5);
RWStructuredBuffer<float2> FieldQVortOut : register(u6);

bool Finite1(float v) { return !isnan(v) && !isinf(v); }
bool Finite3(float3 v) { return Finite1(v.x) && Finite1(v.y) && Finite1(v.z); }

float Feq(uint q, float rho, float3 u)
{
    float3 c = float3(C19[q]);
    float cu = dot(c, u);
    float uu = dot(u, u);
    return W19[q] * rho * (1.0f + 3.0f * cu + 4.5f * cu * cu - 1.5f * uu);
}

uint CellIdx(uint x, uint y, uint z) { return (z * Ny + y) * Nx + x; }

float4 SampleFluidTrilinear(float3 pos)
{
    float gx = clamp((pos.x - OriginX) / Dx - 0.5f, 0.0f, float(Nx) - 1.0001f);
    float gy = clamp((pos.y - OriginY) / Dy - 0.5f, 0.0f, float(Ny) - 1.0001f);
    float gz = clamp((pos.z - OriginZ) / Dz - 0.5f, 0.0f, float(Nz) - 1.0001f);

    uint x0 = (uint)gx; uint x1 = min(x0 + 1u, Nx - 1u); float tx = gx - float(x0);
    uint y0 = (uint)gy; uint y1 = min(y0 + 1u, Ny - 1u); float ty = gy - float(y0);
    uint z0 = (uint)gz; uint z1 = min(z0 + 1u, Nz - 1u); float tz = gz - float(z0);

    float4 sumVal = float4(0.0f, 0.0f, 0.0f, 0.0f);
    float sumW = 0.0f;

    [unroll]
    for (uint dz = 0; dz <= 1u; dz++)
    {
        uint cz = dz == 1u ? z1 : z0;
        float wz = dz == 1u ? tz : (1.0f - tz);
        [unroll]
        for (uint dy = 0; dy <= 1u; dy++)
        {
            uint cy = dy == 1u ? y1 : y0;
            float wyz = wz * (dy == 1u ? ty : (1.0f - ty));
            [unroll]
            for (uint dx = 0; dx <= 1u; dx++)
            {
                uint cx = dx == 1u ? x1 : x0;
                uint cIdx = CellIdx(cx, cy, cz);
                if ((SolidMask[cIdx] & 1u) == 0u)
                {
                    float w = wyz * (dx == 1u ? tx : (1.0f - tx));
                    sumVal += w * MacroIn[cIdx];
                    sumW += w;
                }
            }
        }
    }

    if (sumW > 1e-5f)
    {
        float4 res = sumVal / sumW;
        if (Finite3(res.xyz) && Finite1(res.w))
            return res;
    }
    return float4(0.0f, 0.0f, 0.0f, -1.0f);
}

[numthreads(8, 4, 4)]
void InitKernel(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= Nx || id.y >= Ny || id.z >= Nz) return;
    uint cell = CellIdx(id.x, id.y, id.z);
    uint nCells = Nx * Ny * Nz;
    bool isSolid = (SolidMask[cell] & 1u) != 0u;
    float3 u0 = isSolid ? float3(0.0f, 0.0f, 0.0f) : float3(UInfX, UInfY, UInfZ);
    [unroll]
    for (uint q = 0; q < 19u; q++)
    {
        FOut[q * nCells + cell] = Feq(q, 1.0f, u0);
    }
    MacroOut[cell] = float4(u0, 1.0f);
}

[numthreads(8, 4, 4)]
void StepKernel(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= Nx || id.y >= Ny || id.z >= Nz) return;
    uint cell = CellIdx(id.x, id.y, id.z);
    uint nCells = Nx * Ny * Nz;
    float3 uInf = float3(UInfX, UInfY, UInfZ);
    uint maskVal = SolidMask[cell];

    if ((maskVal & 1u) != 0u)
    {
        [unroll]
        for (uint q = 0; q < 19u; q++)
            FOut[q * nCells + cell] = Feq(q, 1.0f, float3(0.0f, 0.0f, 0.0f));
        MacroOut[cell] = float4(0.0f, 0.0f, 0.0f, 1.0f);
        return;
    }

    // WasSolid -> Fluid shock-free uncovering step after live CAD hot-swap.
    if (HealWasSolidFlag != 0u && (maskVal & 3u) == 2u)
    {
        float rhoSum = 0.0f;
        float3 uSum = float3(0.0f, 0.0f, 0.0f);
        uint fluidCount = 0u;

        [unroll]
        for (uint nq = 1u; nq <= 6u; nq++)
        {
            int3 nb = int3(id) + C19[nq];
            if (nb.x >= 0 && nb.x < (int)Nx && nb.y >= 0 && nb.y < (int)Ny && nb.z >= 0 && nb.z < (int)Nz)
            {
                uint nCell = CellIdx((uint)nb.x, (uint)nb.y, (uint)nb.z);
                if ((SolidMask[nCell] & 1u) == 0u)
                {
                    float nr = 0.0f;
                    float3 nm = float3(0.0f, 0.0f, 0.0f);
                    [unroll]
                    for (uint qq = 0; qq < 19u; qq++)
                    {
                        float fnb = FIn[qq * nCells + nCell];
                        nr += fnb;
                        nm += float3(C19[qq]) * fnb;
                    }
                    nr = clamp(Finite1(nr) ? nr : 1.0f, 0.78f, 1.30f);
                    float3 nu = nm / nr;
                    float nuMag = length(nu);
                    if (nuMag > 0.23f) nu *= (0.23f / nuMag);
                    rhoSum += nr;
                    uSum += nu;
                    fluidCount++;
                }
            }
        }

        float rhoAvg = fluidCount > 0u ? (rhoSum / float(fluidCount)) : 1.0f;
        float3 uAvg = fluidCount > 0u ? (uSum / float(fluidCount)) : uInf;
        [unroll]
        for (uint qh = 0; qh < 19u; qh++)
            FOut[qh * nCells + cell] = Feq(qh, rhoAvg, uAvg);
        MacroOut[cell] = float4(uAvg, rhoAvg);
        return;
    }

    // Outer tunnel Dirichlet inflow / slip-free far-field boundaries.
    if (id.x == 0u || id.y == 0u || id.y == Ny - 1u || id.z == 0u || id.z == Nz - 1u)
    {
        [unroll]
        for (uint q = 0; q < 19u; q++)
            FOut[q * nCells + cell] = Feq(q, 1.0f, uInf);
        MacroOut[cell] = float4(uInf, 1.0f);
        return;
    }

    float f[19];
    float rho = 0.0f;
    float3 mom = float3(0.0f, 0.0f, 0.0f);

    [unroll]
    for (uint q = 0; q < 19u; q++)
    {
        int3 src = int3(id) - C19[q];
        uint sx = (uint)clamp(src.x, 0, (int)Nx - 1);
        uint sy = (uint)clamp(src.y, 0, (int)Ny - 1);
        uint sz = (uint)clamp(src.z, 0, (int)Nz - 1);
        uint sCell = CellIdx(sx, sy, sz);
        float fq = ((SolidMask[sCell] & 1u) != 0u)
            ? FIn[OPP19[q] * nCells + cell]
            : FIn[q * nCells + sCell];
        f[q] = fq;
        rho += fq;
        mom += float3(C19[q]) * fq;
    }

    if (!Finite1(rho) || !Finite3(mom))
    {
        rho = 1.0f;
        mom = uInf;
    }

    rho = clamp(rho, 0.78f, 1.30f);
    float3 u = mom / rho;
    float uMag = length(u);
    if (uMag > 0.23f)
        u *= (0.23f / uMag);

    float piXX = 0.0f, piYY = 0.0f, piZZ = 0.0f, piXY = 0.0f, piXZ = 0.0f, piYZ = 0.0f;
    float feqArr[19];
    [unroll]
    for (uint q2 = 0; q2 < 19u; q2++)
    {
        float eq = Feq(q2, rho, u);
        feqArr[q2] = eq;
        float neq = f[q2] - eq;
        float3 c = float3(C19[q2]);
        piXX += c.x * c.x * neq;
        piYY += c.y * c.y * neq;
        piZZ += c.z * c.z * neq;
        piXY += c.x * c.y * neq;
        piXZ += c.x * c.z * neq;
        piYZ += c.y * c.z * neq;
    }

    float piNorm = sqrt(piXX * piXX + piYY * piYY + piZZ * piZZ + 2.0f * (piXY * piXY + piXZ * piXZ + piYZ * piYZ));
    float tau0 = 1.0f / OmegaBgk;
    float tauEff = 0.5f * (tau0 + sqrt(tau0 * tau0 + 18.0f * CsSmag * CsSmag * piNorm / rho));
    float omega = 1.0f / clamp(tauEff, 0.510f, 1.95f);

    float sponge = id.x >= Nx - 6u ? 0.35f * float(id.x - (Nx - 6u)) / 6.0f : 0.0f;

    [unroll]
    for (uint q3 = 0; q3 < 19u; q3++)
    {
        float collided = f[q3] - omega * (f[q3] - feqArr[q3]);
        if (sponge > 0.0f)
            collided = lerp(collided, Feq(q3, 1.0f, uInf), sponge);
        FOut[q3 * nCells + cell] = collided;
    }
    MacroOut[cell] = float4(u, rho);
}

[numthreads(64, 1, 1)]
void AdvectParticlesKernel(uint3 id : SV_DispatchThreadID)
{
    uint p = id.x;
    [branch]
    if (p >= ParticleCount || IsPausedFlag != 0u) return;

    uint baseIdx = p * 8u;
    float4 t1 = TrailBuf[baseIdx + 1u];
    float4 t2 = TrailBuf[baseIdx + 2u];
    float4 t3 = TrailBuf[baseIdx + 3u];
    float4 t4 = TrailBuf[baseIdx + 4u];
    float4 t5 = TrailBuf[baseIdx + 5u];
    float4 t6 = TrailBuf[baseIdx + 6u];
    float4 t7 = TrailBuf[baseIdx + 7u];
    float3 pos0 = t7.xyz;
    float4 meta = MetaBuf[p];

    float ds = AdvectDtCells * min(Dx, Dz);
    float invU0 = 1.0f / max(1e-4f, U0);

    float4 m1 = SampleFluidTrilinear(pos0);
    bool respawn = (m1.w < 0.0f) || !Finite3(pos0);
    float3 pos1 = pos0;
    float speedRatio = 1.0f;
    float vortNorm = meta.x;

    [branch]
    if (!respawn)
    {
        float3 k1 = m1.xyz * invU0;
        float3 midPos = pos0 + 0.5f * ds * k1;
        float4 m2 = SampleFluidTrilinear(midPos);
        if (m2.w < 0.0f)
        {
            respawn = true;
        }
        else
        {
            float3 k2 = m2.xyz * invU0;
            pos1 = pos0 + ds * k2;
            speedRatio = clamp(length(k2), 0.0f, 2.4f);

            float4 mDest = SampleFluidTrilinear(pos1);
            if (mDest.w < 0.0f ||
                pos1.x <= OriginX + 1.2f * Dx || pos1.x >= OriginX + float(Nx - 3u) * Dx ||
                pos1.y <= OriginY + 1.2f * Dy || pos1.y >= OriginY + float(Ny - 2u) * Dy ||
                pos1.z <= OriginZ + 1.2f * Dz || pos1.z >= OriginZ + float(Nz - 2u) * Dz ||
                (speedRatio < 0.035f && meta.y > 5.0f) || meta.y > 180.0f)
            {
                respawn = true;
            }
            else
            {
                float4 mxP = SampleFluidTrilinear(pos1 + float3(Dx, 0, 0));
                float4 mxM = SampleFluidTrilinear(pos1 - float3(Dx, 0, 0));
                float4 myP = SampleFluidTrilinear(pos1 + float3(0, Dy, 0));
                float4 myM = SampleFluidTrilinear(pos1 - float3(0, Dy, 0));
                float4 mzP = SampleFluidTrilinear(pos1 + float3(0, 0, Dz));
                float4 mzM = SampleFluidTrilinear(pos1 - float3(0, 0, Dz));

                float3 duDx = (mxP.w > 0 && mxM.w > 0) ? (mxP.xyz - mxM.xyz) * (invU0 * CRef / (2.0f * Dx)) : float3(0, 0, 0);
                float3 duDy = (myP.w > 0 && myM.w > 0) ? (myP.xyz - myM.xyz) * (invU0 * CRef / (2.0f * Dy)) : float3(0, 0, 0);
                float3 duDz = (mzP.w > 0 && mzM.w > 0) ? (mzP.xyz - mzM.xyz) * (invU0 * CRef / (2.0f * Dz)) : float3(0, 0, 0);
                float3 curlU = float3(duDy.z - duDz.y, duDz.x - duDx.z, duDx.y - duDy.x);
                vortNorm = clamp(length(curlU) * 0.16f, 0.0f, 1.0f);
            }
        }
    }

    uint h = (p * 0x2C9277B5u + StepIndex * 0xAC564B05u + 0x108EF2D9u);
    h = ((h >> ((h >> 28u) + 4u)) ^ h) * 0x108EF2D9u;
    h = (h >> 22u) ^ h;
    float j1 = float(h & 1023u) / 1023.0f - 0.5f;
    float j2 = float((h >> 10u) & 1023u) / 1023.0f - 0.5f;

    float eta = clamp(meta.z + 0.05f * j1, -1.08f, 1.08f);
    float spawnX = clamp(RakeX + 0.10f * CRef * j2, OriginX + 1.8f * Dx, OriginX + float(Nx - 6u) * Dx);
    float spawnY = clamp(eta * HalfSpanM, OriginY + 1.8f * Dy, OriginY + float(Ny - 3u) * Dy);
    float slopeZ = UInfZ / max(1e-4f, abs(UInfX));
    float zOff = ((meta.w >= 0.0f ? 1.0f : -1.0f) * (0.04f + 0.26f * abs(meta.w)) + 0.04f * j1) * CRef - 0.35f * CRef * slopeZ;
    float spawnZ = clamp(MidZ + zOff, OriginZ + 1.8f * Dz, OriginZ + float(Nz - 3u) * Dz);
    float4 spawnPt = float4(spawnX, spawnY, spawnZ, 1.0f);

    TrailBuf[baseIdx + 0u] = respawn ? spawnPt : t1;
    TrailBuf[baseIdx + 1u] = respawn ? spawnPt : t2;
    TrailBuf[baseIdx + 2u] = respawn ? spawnPt : t3;
    TrailBuf[baseIdx + 3u] = respawn ? spawnPt : t4;
    TrailBuf[baseIdx + 4u] = respawn ? spawnPt : t5;
    TrailBuf[baseIdx + 5u] = respawn ? spawnPt : t6;
    TrailBuf[baseIdx + 6u] = respawn ? spawnPt : t7;
    TrailBuf[baseIdx + 7u] = respawn ? spawnPt : float4(pos1, speedRatio);
    MetaBuf[p] = respawn ? float4(0.04f, 0.0f, meta.z, meta.w) : float4(vortNorm, meta.y + 1.0f, meta.z, meta.w);
}

[numthreads(64, 1, 1)]
void HarvestProbesKernel(uint3 id : SV_DispatchThreadID)
{
    uint idx = id.x;
    uint totalField = FieldNx * FieldNy * FieldNz;
    [branch]
    if (idx >= SurfaceProbeCount + totalField) return;

    float invU0 = 1.0f / max(1e-4f, U0);
    float cpDenom = 1.5f * U0 * U0;
    float3 uInf = float3(UInfX, UInfY, UInfZ);

    [branch]
    if (idx < SurfaceProbeCount)
    {
        SurfaceProbeInput pr = SurfaceProbeIn[idx];
        float3 pos = pr.PosAndH.xyz;
        float h = pr.PosAndH.w;
        float3 nrm = pr.Normal.xyz;
        float3 tanV = pr.Tangent.xyz;

        float4 mNear = SampleFluidTrilinear(pos + 1.65f * h * nrm);
        float4 mFar = SampleFluidTrilinear(pos + 2.80f * h * nrm);

        float3 uSample;
        float rhoSample;
        if (mNear.w > 0.0f && mFar.w > 0.0f)
        {
            uSample = 0.55f * mNear.xyz + 0.45f * mFar.xyz;
            rhoSample = 0.65f * mNear.w + 0.35f * mFar.w;
        }
        else if (mFar.w > 0.0f)
        {
            uSample = mFar.xyz;
            rhoSample = mFar.w;
        }
        else if (mNear.w > 0.0f)
        {
            uSample = mNear.xyz;
            rhoSample = mNear.w;
        }
        else
        {
            float4 mBackup = SampleFluidTrilinear(pos + 4.0f * h * nrm);
            uSample = mBackup.w > 0.0f ? mBackup.xyz : uInf;
            rhoSample = mBackup.w > 0.0f ? mBackup.w : 1.0f;
        }

        float cp = clamp((rhoSample - 1.0f) / cpDenom, -4.5f, 1.15f);
        float utRatio = dot(uSample, tanV) * invU0;
        float spdRatio = length(uSample) * invU0;
        SurfaceProbeOut[idx] = float4(cp, utRatio, rhoSample, spdRatio);
        return;
    }

    // Coarse 3D field probe (28 x 20 x 14 = 7,840 probes)
    uint fIdx = idx - SurfaceProbeCount;
    uint ix = fIdx % FieldNx;
    uint rem = fIdx / FieldNx;
    uint iy = rem % FieldNy;
    uint iz = rem / FieldNy;

    float3 fPos = float3(
        FieldMinX + float(ix) * FieldStepX,
        FieldMinY + float(iy) * FieldStepY,
        FieldMinZ + float(iz) * FieldStepZ);

    uint nearX = (uint)clamp((fPos.x - OriginX) / Dx, 0.0f, float(Nx - 1u));
    uint nearY = (uint)clamp((fPos.y - OriginY) / Dy, 0.0f, float(Ny - 1u));
    uint nearZ = (uint)clamp((fPos.z - OriginZ) / Dz, 0.0f, float(Nz - 1u));
    bool nearSolid = (SolidMask[CellIdx(nearX, nearY, nearZ)] & 1u) != 0u;

    float4 outVelCp = float4(0.0f, 0.0f, 0.0f, 0.0f);
    float2 outQVort = float2(0.0f, 0.0f);

    [branch]
    if (!nearSolid)
    {
        float4 mc = SampleFluidTrilinear(fPos);
        [branch]
        if (mc.w > 0.0f)
        {
            float3 uc = mc.xyz * invU0;
            float cpF = clamp((mc.w - 1.0f) / cpDenom, -4.5f, 1.15f);

            float4 mxP = SampleFluidTrilinear(fPos + float3(Dx, 0.0f, 0.0f));
            float4 mxM = SampleFluidTrilinear(fPos - float3(Dx, 0.0f, 0.0f));
            float4 myP = SampleFluidTrilinear(fPos + float3(0.0f, Dy, 0.0f));
            float4 myM = SampleFluidTrilinear(fPos - float3(0.0f, Dy, 0.0f));
            float4 mzP = SampleFluidTrilinear(fPos + float3(0.0f, 0.0f, Dz));
            float4 mzM = SampleFluidTrilinear(fPos - float3(0.0f, 0.0f, Dz));

            float3 duDx = (mxP.w > 0.0f && mxM.w > 0.0f) ? (mxP.xyz - mxM.xyz) * (invU0 * CRef / (2.0f * Dx))
                        : (mxP.w > 0.0f ? (mxP.xyz * invU0 - uc) * (CRef / Dx)
                        : (mxM.w > 0.0f ? (uc - mxM.xyz * invU0) * (CRef / Dx) : float3(0, 0, 0)));

            float3 duDy = (myP.w > 0.0f && myM.w > 0.0f) ? (myP.xyz - myM.xyz) * (invU0 * CRef / (2.0f * Dy))
                        : (myP.w > 0.0f ? (myP.xyz * invU0 - uc) * (CRef / Dy)
                        : (myM.w > 0.0f ? (uc - myM.xyz * invU0) * (CRef / Dy) : float3(0, 0, 0)));

            float3 duDz = (mzP.w > 0.0f && mzM.w > 0.0f) ? (mzP.xyz - mzM.xyz) * (invU0 * CRef / (2.0f * Dz))
                        : (mzP.w > 0.0f ? (mzP.xyz * invU0 - uc) * (CRef / Dz)
                        : (mzM.w > 0.0f ? (uc - mzM.xyz * invU0) * (CRef / Dz) : float3(0, 0, 0)));

            float j11 = duDx.x, j12 = duDy.x, j13 = duDz.x;
            float j21 = duDx.y, j22 = duDy.y, j23 = duDz.y;
            float j31 = duDx.z, j32 = duDy.z, j33 = duDz.z;

            float s12 = 0.5f * (j12 + j21);
            float s13 = 0.5f * (j13 + j31);
            float s23 = 0.5f * (j23 + j32);
            float sNormSq = j11 * j11 + j22 * j22 + j33 * j33 + 2.0f * (s12 * s12 + s13 * s13 + s23 * s23);

            float w12 = 0.5f * (j12 - j21);
            float w13 = 0.5f * (j13 - j31);
            float w23 = 0.5f * (j23 - j32);
            float omegaNormSq = 2.0f * (w12 * w12 + w13 * w13 + w23 * w23);

            float qCrit = 0.5f * (omegaNormSq - sNormSq);
            float3 curlVec = float3(j32 - j23, j13 - j31, j21 - j12);

            float qNorm = clamp(qCrit * 0.06f, -1.0f, 1.0f);
            float vortNorm = clamp(length(curlVec) * 0.16f, 0.0f, 1.0f);

            outVelCp = float4(uc, cpF);
            outQVort = float2(qNorm, vortNorm);
        }
    }

    FieldVelCpOut[fIdx] = outVelCp;
    FieldQVortOut[fIdx] = outQVort;
}
";
}
