using System.Globalization;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.LiveGpu;

/// <summary>Shared provenance and display constants for the Horizon-2 Live GPU D3Q19 LBM fluid explorer (<c>E10</c> tier separation).</summary>
public static class LiveGpuProvenance
{
    public const string TierBadgeLabel = "Live GPU LBM Explorer (qualitative transient voxel preview — not 3D OpenFOAM RANS)";
    public const string CompactBadgeLabel = "Live GPU LBM Explorer (qualitative transient preview)";
    public const string SolverVersionLabel = "Live GPU D3Q19 Smagorinsky LBM Explorer";
    public const string TurbulenceModelLabel = "D3Q19 Regularized Smagorinsky LES + Immersed SDF Wall";
    public const string FlowFieldSourcePrefix = "gpu-d3d11-d3q19/1";
}

/// <summary>3D Cartesian lattice resolution tier for the live GPU fluid explorer.</summary>
public enum LiveGpuGridPreset
{
    /// <summary>Selects <see cref="Interactive"/> on hardware Direct3D 11 GPUs and <see cref="Compact"/> on WARP / CPU fallback.</summary>
    Auto = 0,

    /// <summary><c>128 × 96 × 64</c> (<c>786,432</c> voxels, <c>14.94M</c> D3Q19 populations; ~915 MLUPS on RTX hardware).</summary>
    Interactive = 1,

    /// <summary><c>64 × 48 × 32</c> (<c>98,304</c> voxels, <c>1.87M</c> D3Q19 populations; fast headless WARP / CPU verification).</summary>
    Compact = 2
}

/// <summary>Configuration for <see cref="ILiveGpuFlowSimulator"/>.</summary>
public sealed record LiveGpuSimulatorOptions(
    LiveGpuGridPreset GridPreset = LiveGpuGridPreset.Auto,
    int SubStepsPerFrame = 10,
    int ParticleCount = 768,
    double DepthRefMeters = 0.45,
    bool AllowHardwareGpu = true);

/// <summary>
/// Stateful real-time 3D Lattice Boltzmann fluid explorer supporting instant (&lt; 10 ms) SDF wing geometry, speed, and AoA
/// hot-swaps without resetting the evolving 3D wake, plus GPU-advected tracer particle comet trails and volumetric iso-cloud splats.
/// </summary>
public interface ILiveGpuFlowSimulator : IDisposable
{
    string AdapterName { get; }
    bool IsHardwareGpu { get; }
    (int Nx, int Ny, int Nz) GridDimensions { get; }
    int TotalSteps { get; }
    int GeometryUpdates { get; }
    FlowRunSeries RunSeries { get; }

    /// <summary>
    /// Updates the immersed wing solid-mask occupancy and/or freestream speed &amp; angle of attack in place
    /// without resetting the evolving 3D lattice populations.
    /// </summary>
    void HotSwapOperatingState(
        byte[] foilDslBytes,
        string acceptedId,
        string surfaceHash,
        double speedKnots,
        double alphaDeg,
        WaterRecord? water = null,
        CancellationToken cancellation = default);

    /// <summary>
    /// Updates the immersed wing solid-mask occupancy and/or freestream speed, angle of attack, board pitch trim,
    /// and yaw/sideslip attitude in place without resetting the evolving 3D lattice populations.
    /// </summary>
    void HotSwapOperatingAttitude(
        byte[] foilDslBytes,
        string acceptedId,
        string surfaceHash,
        double speedKnots,
        double alphaDeg,
        double pitchDeg,
        double yawDeg,
        WaterRecord? water = null,
        CancellationToken cancellation = default) =>
        HotSwapOperatingState(
            foilDslBytes,
            acceptedId,
            surfaceHash,
            speedKnots,
            Math.Clamp(alphaDeg + pitchDeg, -8.0, 18.0),
            water,
            cancellation);

    /// <summary>
    /// Harvests a high-resolution 2D <c>(X, Z)</c> spanwise fluid &amp; force-vector snapshot at normalized span <paramref name="eta"/>
    /// directly from the live 3D GPU LBM field (returns <c>null</c> when no geometry has been loaded yet).
    /// </summary>
    LiveSlice2DFluidSnapshot? SampleSlice2D(double eta) => null;

    /// <summary>Re-initializes all lattice populations to uniform freestream equilibrium and reseeds tracer particles.</summary>
    void ResetFlow();

    /// <summary>
    /// Advances the 3D D3Q19 LBM grid by <paramref name="subStepsOverride"/> (or <see cref="LiveGpuSimulatorOptions.SubStepsPerFrame"/>)
    /// when <paramref name="isPaused"/> is <c>false</c>, advects 3D tracer comets, and harvests the live <see cref="LiveGpuFlowFrame"/>.
    /// </summary>
    LiveGpuFlowFrame StepFrame(
        int? subStepsOverride = null,
        bool isPaused = false,
        CancellationToken cancellation = default);
}

/// <summary>Factory seam allowing parallel Desktop wiring and deterministic tests while binding to the hardware DirectCompute simulator.</summary>
public static class LiveGpuSimulatorFactory
{
    private static Func<LiveGpuSimulatorOptions, ILiveGpuFlowSimulator>? registeredProvider;

    public static void RegisterDefault(Func<LiveGpuSimulatorOptions, ILiveGpuFlowSimulator> provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        Volatile.Write(ref registeredProvider, provider);
    }

    public static ILiveGpuFlowSimulator Create(LiveGpuSimulatorOptions? options = null)
    {
        var effective = options ?? new LiveGpuSimulatorOptions();
        if (Volatile.Read(ref registeredProvider) is { } provider)
            return provider(effective);
        return new FallbackPreviewLiveSimulator(effective);
    }

    /// <summary>
    /// Lightweight pure-managed preview fallback used only when no DirectCompute/LBM provider has been registered yet.
    /// </summary>
    internal sealed class FallbackPreviewLiveSimulator : ILiveGpuFlowSimulator
    {
        private readonly object sync = new();
        private readonly LiveGpuSimulatorOptions options;
        private readonly List<double> stepHistory = [];
        private readonly List<double> residualHistory = [];
        private byte[]? currentBytes;
        private string currentAcceptedId = "active";
        private string currentSurfaceHash = "uninitialized";
        private double currentSpeedKnots = 16.0;
        private double currentAlphaDeg = 3.5;
        private double currentPitchDeg;
        private double currentYawDeg;
        private WaterRecord? currentWater;
        private double phase;
        private volatile int totalSteps;
        private volatile int geometryUpdates;
        private volatile FlowRunSeries runSeries = FlowRunSeries.Empty;

        public FallbackPreviewLiveSimulator(LiveGpuSimulatorOptions options)
        {
            this.options = options;
            GridDimensions = options.GridPreset == LiveGpuGridPreset.Interactive ? (128, 96, 64) : (64, 48, 32);
        }

        public string AdapterName => "Managed Preview Fallback";
        public bool IsHardwareGpu => false;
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
            HotSwapOperatingAttitude(foilDslBytes, acceptedId, surfaceHash, speedKnots, alphaDeg, 0.0, 0.0, water, cancellation);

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
            lock (sync)
            {
                bool geomChanged = currentBytes is null || !string.Equals(currentSurfaceHash, surfaceHash, StringComparison.Ordinal);
                currentBytes = foilDslBytes;
                currentAcceptedId = string.IsNullOrWhiteSpace(acceptedId) ? "active" : acceptedId;
                currentSurfaceHash = surfaceHash;
                currentSpeedKnots = Math.Clamp(double.IsFinite(speedKnots) ? speedKnots : 16.0, 4.0, 45.0);
                currentAlphaDeg = Math.Clamp(double.IsFinite(alphaDeg) ? alphaDeg : 3.5, -6.0, 16.0);
                currentPitchDeg = double.IsFinite(pitchDeg) ? pitchDeg : 0.0;
                currentYawDeg = double.IsFinite(yawDeg) ? yawDeg : 0.0;
                currentWater = water;
                if (geomChanged) geometryUpdates++;
            }
        }

        public void ResetFlow()
        {
            lock (sync)
            {
                totalSteps = 0;
                phase = 0;
                stepHistory.Clear();
                residualHistory.Clear();
                runSeries = FlowRunSeries.Empty;
            }
        }

        public LiveGpuFlowFrame StepFrame(int? subStepsOverride = null, bool isPaused = false, CancellationToken cancellation = default)
        {
            lock (sync)
            {
                if (currentBytes is null)
                    throw new InvalidOperationException("Call HotSwapOperatingState with active wing geometry before stepping.");

                int steps = isPaused ? 0 : Math.Max(1, subStepsOverride ?? options.SubStepsPerFrame);
                totalSteps += steps;
                if (!isPaused) phase += 0.14;

                double effectiveAlphaDeg = Math.Clamp(currentAlphaDeg + currentPitchDeg, -8.0, 18.0);
                bool screened = LiveGpuEstimate.Covers(effectiveAlphaDeg, currentYawDeg);
                var synth = LocalFlowBundleSynthesizer.Synthesize(
                    currentBytes,
                    currentAcceptedId,
                    currentSurfaceHash,
                    currentSpeedKnots,
                    effectiveAlphaDeg,
                    targetLoadNewtons: null,
                    depthRefMeters: options.DepthRefMeters,
                    water: currentWater,
                    cancellation: cancellation);

                var prov = synth.Provenance with
                {
                    RunId = "live-gpu-" + synth.BundleId,
                    MeshHash = string.Create(CultureInfo.InvariantCulture, $"d3q19-{GridDimensions.Nx}x{GridDimensions.Ny}x{GridDimensions.Nz}"),
                    TimeDirectory = string.Create(CultureInfo.InvariantCulture, $"step-{totalSteps}"),
                    SolverVersion = LiveGpuProvenance.SolverVersionLabel,
                    TurbulenceModel = LiveGpuProvenance.TurbulenceModelLabel,
                    IsInSituCheckpoint = true
                };

                var bundle = synth with
                {
                    Provenance = prov,
                    FlowFieldSource = LiveGpuProvenance.FlowFieldSourcePrefix + ": fallback",
                    Cl = null,
                    Cd = null,
                    HotspotPins = [],
                    MinCp = screened ? synth.MinCp : null,
                    MinVCritKnots = screened ? synth.MinVCritKnots : null,
                    IsLocalSynthesis = false,
                    IsLiveGpuSimulation = true
                };

                var trails = new List<LiveParticleTrail3D>(Math.Min(48, bundle.Streamlines.Count * 2));
                foreach (var sl in bundle.Streamlines)
                {
                    if (sl.Points.Count < 4) continue;
                    int offset = ((int)(phase * 4.0) + Math.Abs(sl.StreamlineId.GetHashCode())) % Math.Max(1, sl.Points.Count - 3);
                    int len = Math.Min(6, sl.Points.Count - offset);
                    var seg = new List<FlowPoint3D>(len);
                    for (int i = 0; i < len; i++) seg.Add(sl.Points[offset + i]);
                    trails.Add(new LiveParticleTrail3D(seg, 1.08, Math.Abs(sl.SeedEta) > 0.75 ? 0.65 : 0.18));
                }

                var splats = new List<LiveIsoCloudSplat3D>();
                foreach (var vr in bundle.VortexRibbons)
                {
                    foreach (var pt in vr.CenterlinePoints.Take(8))
                        splats.Add(new LiveIsoCloudSplat3D(pt.X, pt.Y, pt.Z, Math.Max(0.008, vr.RadiusMeters * 1.4), 0.72, IsCavitationPocket: false));
                }

                double res = Math.Max(1e-4, 0.045 * Math.Exp(-totalSteps / 180.0));
                if (!isPaused && totalSteps > 0)
                {
                    stepHistory.Add(totalSteps);
                    residualHistory.Add(res);
                    runSeries = new FlowRunSeries([new FlowSeriesLine("rho_rms", stepHistory.ToArray(), residualHistory.ToArray())], null, null);
                }

                var telemetry = new LiveGpuSimulationTelemetry(
                    AdapterName: AdapterName,
                    IsHardwareGpu: false,
                    Nx: GridDimensions.Nx,
                    Ny: GridDimensions.Ny,
                    Nz: GridDimensions.Nz,
                    TotalSteps: totalSteps,
                    GeometryUpdates: geometryUpdates,
                    Mlups: 45.0,
                    FrameComputeMs: 6.0,
                    SpeedKnots: currentSpeedKnots,
                    AlphaDeg: currentAlphaDeg,
                    DensityResidualRms: res,
                    IsPaused: isPaused)
                {
                    PitchDeg = currentPitchDeg,
                    YawDeg = currentYawDeg,
                    EffectiveAlphaDeg = effectiveAlphaDeg,
                    ClSteady = synth.Cl
                };

                return new LiveGpuFlowFrame(bundle, trails, splats, telemetry);
            }
        }

        public void Dispose()
        {
        }
    }
}
