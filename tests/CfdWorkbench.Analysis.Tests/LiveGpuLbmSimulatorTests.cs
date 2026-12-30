using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal static class LiveGpuLbmSimulatorTests
{
    internal static void Run(string[] args)
    {
        if (args.Length != 0 && !(args is [var part] && part.StartsWith("--part=1/", StringComparison.Ordinal)))
            return;

        Check("LiveGpu_HardwareAndWarpCreation_ExecutesRealD3Q19StepsWithZeroNaNs", HardwareAndWarpCreation);
        Check("LiveGpu_PositiveLiftSlopeAndCavitationResponse", PositiveLiftSlopeAndCavitationResponse);
        Check("LiveGpu_HotSwapGeometryAndAlpha_PreservesWakeWithoutReset", HotSwapGeometryAndAlphaPreservesWake);
        Check("LiveGpu_AllFivePresetCollectionsAndSlashVisualizeParser", AllFivePresetCollectionsAndSlashVisualizeParser);
        Check("LiveGpu_DeterministicDispose_IdempotentAndRejectsAfterDispose", DeterministicDispose);
        Check("LiveGpu_PitchYawAttitudeAnd2DSliceForceVectors", PitchYawAttitudeAnd2DSliceForceVectors);
        Check("LiveGpu_SteadyLift_SameAtStep1And400_NoLatticeCoefficient", SteadyLiftSameAtEveryStep);
        Check("LiveGpu_ScreenValues_FromThePanelCpAlone_SliceCpIgnoresTheLattice", ScreenValuesFromThePanelAlone);
        Check("LiveGpu_SliceTakesItsCpAndItsAngleFromTheStation", SliceTakesTheStationsCpAndAngle);
        Check("LiveGpu_ScreenAngleIsTheLatticesAtEveryAnchor", ScreenAngleIsTheLattices);
        Check("LiveGpu_YawDoesNotEnterThePressure", YawDoesNotEnterThePressure);
        Check("LiveGpu_ForceArrows_AreTheLatticesLiftAlone_AndOnlyInTheEstimatesRange", ForceArrowsAreTheLatticesLift);
        Check("LiveGpu_MinimumCpHoldsThePanelsPeak_AndNeverReadsSaferThanTheDirectSolve", MinimumCpHoldsThePeak);
        Check("LiveGpu_RecoveryPin_SaysItsPlaceAndNoWallShear", RecoveryPinSaysItsPlace);
    }

    private static void HardwareAndWarpCreation()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: -1.0, sweepTipMm: 18.0);
        string hash = SurfaceHashOf(foil);

        // 1. Default Hardware DirectCompute simulator via registered factory
        using (var hwSim = LiveGpuSimulatorFactory.Create(new LiveGpuSimulatorOptions(
            GridPreset: LiveGpuGridPreset.Auto,
            SubStepsPerFrame: 12,
            ParticleCount: 512,
            AllowHardwareGpu: true)))
        {
            Require(hwSim is LiveGpuLbmSimulator, "Expected ModuleInitializer to register LiveGpuLbmSimulator.");
            Require(!string.IsNullOrWhiteSpace(hwSim.AdapterName), "AdapterName must be non-empty.");
            if (hwSim.IsHardwareGpu)
            {
                Equal((128, 96, 64), hwSim.GridDimensions, "Hardware Auto grid preset");
            }
            else
            {
                Equal((64, 48, 32), hwSim.GridDimensions, "Software/WARP Auto grid preset selects Compact 64x48x32");
            }

            hwSim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 18.0, alphaDeg: 4.0);
            Equal(1, hwSim.GeometryUpdates, "Initial geometry load count");

            _ = hwSim.StepFrame();
            _ = hwSim.StepFrame();
            var measured = hwSim.StepFrame(subStepsOverride: 100);

            Equal(124, hwSim.TotalSteps, "TotalSteps after 12 + 12 + 100 substeps");
            double minExpectedMlups = hwSim.IsHardwareGpu ? 10.0 : 0.1;
            Require(measured.Telemetry.Mlups > minExpectedMlups,
                string.Create(CultureInfo.InvariantCulture, $"Expected Mlups > {minExpectedMlups:0.0}, got {measured.Telemetry.Mlups:0.00} on {hwSim.AdapterName}"));
            AssertFrameAllFinite(measured, "Hardware-D3Q19");

            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"LIVEGPU-HW adapter=\"{hwSim.AdapterName}\" grid={hwSim.GridDimensions.Nx}x{hwSim.GridDimensions.Ny}x{hwSim.GridDimensions.Nz} mlups={measured.Telemetry.Mlups:0.00} frameMs={measured.Telemetry.FrameComputeMs:0.00}"));
        }

        // 2. Deterministic WARP fallback (AllowHardwareGpu: false)
        using (var warpSim = LiveGpuSimulatorFactory.Create(new LiveGpuSimulatorOptions(
            GridPreset: LiveGpuGridPreset.Auto,
            SubStepsPerFrame: 6,
            ParticleCount: 128,
            AllowHardwareGpu: false)))
        {
            Equal(false, warpSim.IsHardwareGpu, "AllowHardwareGpu: false must select WARP / non-hardware tier.");
            Require(!string.IsNullOrWhiteSpace(warpSim.AdapterName), "WARP AdapterName must be non-empty.");
            Equal((64, 48, 32), warpSim.GridDimensions, "WARP Auto grid preset selects Compact 64x48x32");

            warpSim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 16.0, alphaDeg: 3.5);
            var warpFrame = warpSim.StepFrame();
            Equal(6, warpSim.TotalSteps, "WARP TotalSteps");
            AssertFrameAllFinite(warpFrame, "WARP-D3Q19");
        }
    }

    private static void PositiveLiftSlopeAndCavitationResponse()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: 0.0, sweepTipMm: 10.0);
        string hash = SurfaceHashOf(foil);

        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(
            GridPreset: LiveGpuGridPreset.Compact,
            SubStepsPerFrame: 15,
            ParticleCount: 128,
            AllowHardwareGpu: true));

        double[] alphas = [-2.0, 0.0, 3.0, 6.0, 8.0];
        var cls = new double[alphas.Length];
        double minCp0 = 0.0;
        double minCp6 = 0.0;

        for (int i = 0; i < alphas.Length; i++)
        {
            sim.ResetFlow();
            sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 16.0, alphaDeg: alphas[i]);
            _ = sim.StepFrame();
            var f = sim.StepFrame();
            AssertFrameAllFinite(f, $"LiftSlope-alpha-{alphas[i]:0.0}");
            cls[i] = f.Telemetry.ClSteady!.Value;
            if (Math.Abs(alphas[i] - 0.0) < 1e-6) minCp0 = f.Bundle.MinCp!.Value;
            if (Math.Abs(alphas[i] - 6.0) < 1e-6) minCp6 = f.Bundle.MinCp!.Value;
        }

        for (int i = 1; i < alphas.Length; i++)
        {
            Require(cls[i] > cls[i - 1],
                string.Create(CultureInfo.InvariantCulture, $"Expected monotonic dCl/dAlpha > 0 between {alphas[i - 1]:0.0} deg (Cl={cls[i - 1]:0.000}) and {alphas[i]:0.0} deg (Cl={cls[i]:0.000})"));
        }

        Require(cls[3] > cls[1], "Expected Cl(6 deg) > Cl(0 deg).");
        Require(minCp6 < minCp0,
            string.Create(CultureInfo.InvariantCulture, $"Expected MinCp(6 deg)={minCp6:0.000} < MinCp(0 deg)={minCp0:0.000}."));

        // High-speed cavitation response at 28 kn, 6 deg
        sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 28.0, alphaDeg: 6.0);
        var cavFrame = sim.StepFrame();
        AssertFrameAllFinite(cavFrame, "Cavitation-28kn-6deg");
        Require(cavFrame.Bundle.CavitationPockets is { Count: > 0 }, "Expected cavitation pockets at 28 kn, 6 deg.");
        Require(cavFrame.IsoCloudSplats.Any(s => s.IsCavitationPocket), "Expected cavitation iso-cloud splats at 28 kn, 6 deg.");
    }

    private static void HotSwapGeometryAndAlphaPreservesWake()
    {
        byte[] foilA = MakeTestFoil(tipTwistDeg: 0.0, sweepTipMm: 0.0);
        string hashA = SurfaceHashOf(foilA);

        byte[] foilB = MakeTestFoil(tipTwistDeg: -2.5, sweepTipMm: 34.0);
        string hashB = SurfaceHashOf(foilB);
        Require(!string.Equals(hashA, hashB, StringComparison.Ordinal), "Fixture foils must produce distinct surface hashes.");

        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(
            GridPreset: LiveGpuGridPreset.Compact,
            SubStepsPerFrame: 10,
            ParticleCount: 192,
            AllowHardwareGpu: true));

        sim.HotSwapOperatingState(foilA, "r1", hashA, speedKnots: 16.0, alphaDeg: 3.5);
        _ = sim.StepFrame();
        var frame20 = sim.StepFrame();
        Equal(20, sim.TotalSteps, "TotalSteps after 2 frames of 10 substeps");
        Equal(1, sim.GeometryUpdates, "GeometryUpdates before hot-swap");
        AssertFrameAllFinite(frame20, "BeforeGeometryHotSwap");

        // Live CAD geometry hot-swap: re-voxelizes with WasSolid->Fluid healing without resetting TotalSteps!
        sim.HotSwapOperatingState(foilB, "r2", hashB, speedKnots: 16.0, alphaDeg: 3.5);
        Equal(20, sim.TotalSteps, "HotSwapOperatingState must NOT reset TotalSteps");
        Equal(2, sim.GeometryUpdates, "GeometryUpdates incremented on new surfaceHash");

        var frame30 = sim.StepFrame();
        var frame40 = sim.StepFrame();
        Equal(40, sim.TotalSteps, "TotalSteps preserved across geometry hot-swap (20 + 20 = 40)");
        Equal(2, sim.GeometryUpdates, "GeometryUpdates remains 2");
        AssertFrameAllFinite(frame30, "AfterGeometryHotSwap-Step30");
        AssertFrameAllFinite(frame40, "AfterGeometryHotSwap-Step40");

        // Operating-point-only hot-swap (speed & alpha change on same surfaceHash): zero re-voxelization, zero reset
        sim.HotSwapOperatingState(foilB, "r2", hashB, speedKnots: 20.0, alphaDeg: 5.5);
        Equal(2, sim.GeometryUpdates, "Speed/Alpha hot-swap must not increment GeometryUpdates");
        Equal(40, sim.TotalSteps, "Speed/Alpha hot-swap must not reset TotalSteps");
        var frame50 = sim.StepFrame();
        Equal(50, sim.TotalSteps, "TotalSteps advances to 50");
        AssertFrameAllFinite(frame50, "AfterAlphaHotSwap-Step50");

        //Paused frame holds TotalSteps fixed
        var pausedFrame = sim.StepFrame(isPaused: true);
        Equal(50, sim.TotalSteps, "Paused StepFrame must not advance TotalSteps");
        Equal(true, pausedFrame.Telemetry.IsPaused, "Paused telemetry flag");

        // ResetFlow clears TotalSteps and RunSeries
        sim.ResetFlow();
        Equal(0, sim.TotalSteps, "ResetFlow must reset TotalSteps to 0");
        Equal(0, sim.RunSeries.Residuals.Count, "ResetFlow clears RunSeries.Residuals");
        Equal(null, sim.RunSeries.Cl, "ResetFlow clears RunSeries.Cl");
        Equal(null, sim.RunSeries.Cd, "ResetFlow clears RunSeries.Cd");
    }

    private static void AllFivePresetCollectionsAndSlashVisualizeParser()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: -1.2, sweepTipMm: 22.0);
        string hash = SurfaceHashOf(foil);

        using (var sim = LiveGpuSimulatorFactory.Create(new LiveGpuSimulatorOptions(
            GridPreset: LiveGpuGridPreset.Compact,
            SubStepsPerFrame: 12,
            ParticleCount: 256,
            AllowHardwareGpu: true)))
        {
            sim.HotSwapOperatingState(foil, "rev-live", hash, speedKnots: 18.0, alphaDeg: 4.5);
            _ = sim.StepFrame();
            var frame = sim.StepFrame();
            var bundle = frame.Bundle;

            Equal(true, bundle.IsLiveGpuSimulation, "IsLiveGpuSimulation");
            Equal(false, bundle.IsLocalSynthesis, "IsLocalSynthesis must be false");
            Require(bundle.FlowFieldSource is not null && bundle.FlowFieldSource.StartsWith(LiveGpuProvenance.FlowFieldSourcePrefix, StringComparison.Ordinal),
                $"Unexpected FlowFieldSource '{bundle.FlowFieldSource}'");
            Equal(LiveGpuProvenance.SolverVersionLabel, bundle.Provenance.SolverVersion, "SolverVersion");
            Equal(LiveGpuProvenance.TurbulenceModelLabel, bundle.Provenance.TurbulenceModel, "TurbulenceModel");
            Equal(true, bundle.Provenance.IsInSituCheckpoint, "IsInSituCheckpoint");

            Require(frame.ParticleTrails.Count == 256, $"Expected 256 ParticleTrails, got {frame.ParticleTrails.Count}");
            Require(frame.IsoCloudSplats.Count > 0, "Expected non-empty IsoCloudSplats");
            Equal(WingVoxelizer3D.SurfaceProbeCount, bundle.SurfaceSamples.Count, "SurfaceSamples count");
            Require(bundle.HotspotPins.Count > 0, "Expected non-empty HotspotPins");
            Require(bundle.VelocityVectors is { Count: > 0 }, "Expected non-empty VelocityVectors");
            Require(bundle.SpanForceVectors is { Count: > 0 }, "Expected non-empty SpanForceVectors");
            Equal(3, bundle.SectionSlices.Count, "Expected 3 preset SectionSlices");
            Require(bundle.Streamlines.Count >= 24, "Expected >= 24 Streamlines");
            Equal(2, bundle.VortexRibbons.Count, "Expected starboard + port VortexRibbons");
            Require(bundle.CavitationPockets is { Count: > 0 }, "Expected non-empty CavitationPockets envelope");
            Require(sim.RunSeries.Cl is null && sim.RunSeries.Cd is null && sim.RunSeries.Residuals.Count == 1,
                "Expected the rho_rms series alone: the tier has no lift or drag series");
        }

        // Slash parser tests for /visualize and /live
        var pDefault = StudioSlashCommandParser.Parse("/visualize");
        Equal(true, pDefault.IsValid, pDefault.ErrorMessage ?? "");
        var vDefault = (StudioSlashCommand.Visualize)pDefault.Command!;
        Equal("start", vDefault.Action);
        Equal(null, vDefault.SpeedKnots);
        Equal(null, vDefault.AlphaDeg);
        Equal(null, vDefault.Preset);

        var pInline = StudioSlashCommandParser.Parse("/visualize 18kn 4.5deg vortices");
        Equal(true, pInline.IsValid, pInline.ErrorMessage ?? "");
        var vInline = (StudioSlashCommand.Visualize)pInline.Command!;
        Equal("start", vInline.Action);
        Equal(18.0, vInline.SpeedKnots);
        Equal(4.5, vInline.AlphaDeg);
        Equal(FlowVisualizationPreset.WingtipVortices, vInline.Preset);

        var pPause = StudioSlashCommandParser.Parse("/visualize pause");
        Equal(true, pPause.IsValid);
        Equal("pause", ((StudioSlashCommand.Visualize)pPause.Command!).Action);

        var pStop = StudioSlashCommandParser.Parse("/visualize stop");
        Equal(true, pStop.IsValid);
        Equal("stop", ((StudioSlashCommand.Visualize)pStop.Command!).Action);

        var pLive = StudioSlashCommandParser.Parse("/live --speed 22 --alpha 5 --preset cavitation");
        Equal(true, pLive.IsValid, pLive.ErrorMessage ?? "");
        var vLive = (StudioSlashCommand.Visualize)pLive.Command!;
        Equal("start", vLive.Action);
        Equal(22.0, vLive.SpeedKnots);
        Equal(5.0, vLive.AlphaDeg);
        Equal(FlowVisualizationPreset.Cavitation, vLive.Preset);

        // Out-of-range and syntax refusals
        var badLowSpeed = StudioSlashCommandParser.Parse("/visualize 2kn");
        Equal(false, badLowSpeed.IsValid);
        Equal(StudioSlashCommandParser.RangeErrorCode, badLowSpeed.ErrorCode);

        var badHighSpeed = StudioSlashCommandParser.Parse("/live --speed 55");
        Equal(false, badHighSpeed.IsValid);
        Equal(StudioSlashCommandParser.RangeErrorCode, badHighSpeed.ErrorCode);

        var badAlpha = StudioSlashCommandParser.Parse("/visualize 16kn 25deg");
        Equal(false, badAlpha.IsValid);
        Equal(StudioSlashCommandParser.RangeErrorCode, badAlpha.ErrorCode);

        var badPreset = StudioSlashCommandParser.Parse("/live --preset invalid-mode");
        Equal(false, badPreset.IsValid);
        Equal(StudioSlashCommandParser.SyntaxErrorCode, badPreset.ErrorCode);
    }

    private static void DeterministicDispose()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: 0.0, sweepTipMm: 0.0);
        string hash = SurfaceHashOf(foil);

        var sim = LiveGpuSimulatorFactory.Create(new LiveGpuSimulatorOptions(
            GridPreset: LiveGpuGridPreset.Compact,
            SubStepsPerFrame: 4,
            ParticleCount: 64,
            AllowHardwareGpu: false));

        sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 15.0, alphaDeg: 3.0);
        _ = sim.StepFrame();

        // Idempotent double-dispose must not throw
        sim.Dispose();
        sim.Dispose();

        bool threwStep = false;
        try
        {
            _ = sim.StepFrame();
        }
        catch (ObjectDisposedException)
        {
            threwStep = true;
        }
        Equal(true, threwStep, "StepFrame after Dispose must throw ObjectDisposedException");

        bool threwHotSwap = false;
        try
        {
            sim.HotSwapOperatingState(foil, "r1", hash, 15.0, 3.0);
        }
        catch (ObjectDisposedException)
        {
            threwHotSwap = true;
        }
        Equal(true, threwHotSwap, "HotSwapOperatingState after Dispose must throw ObjectDisposedException");
    }

    private static void PitchYawAttitudeAnd2DSliceForceVectors()
    {
        // 1. Slash command parser for /visualize 2d, --pitch, --yaw, and --eta
        var parsed2D = StudioSlashCommandParser.Parse("/visualize 2d --speed 20 --alpha 4 --pitch 2.5 --yaw -10 --eta 0.45 --preset velocity");
        Equal(true, parsed2D.IsValid, parsed2D.ErrorMessage ?? "");
        var cmd2D = (StudioSlashCommand.Visualize)parsed2D.Command!;
        Equal(true, cmd2D.View2DSlice);
        Equal(20.0, cmd2D.SpeedKnots);
        Equal(4.0, cmd2D.AlphaDeg);
        Equal(2.5, cmd2D.PitchDeg);
        Equal(-10.0, cmd2D.YawDeg);
        Equal(0.45, cmd2D.SliceEta);
        Equal(FlowVisualizationPreset.VelocityVectorsAndForces, cmd2D.Preset);

        Equal(false, StudioSlashCommandParser.Parse("/visualize --pitch 25").IsValid);
        Equal(false, StudioSlashCommandParser.Parse("/visualize --yaw 40").IsValid);
        Equal(false, StudioSlashCommandParser.Parse("/visualize --eta 1.4").IsValid);

        // 2. Live 3D D3Q19 GPU simulator pitch + yaw hot-swap and 2D slice force-vector harvesting
        byte[] foil = MakeTestFoil(tipTwistDeg: -1.5, sweepTipMm: 36.0);
        string hash = SurfaceHashOf(foil);

        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(
            GridPreset: LiveGpuGridPreset.Compact,
            SubStepsPerFrame: 12,
            ParticleCount: 160,
            AllowHardwareGpu: true));

        sim.HotSwapOperatingAttitude(foil, "r1", hash, speedKnots: 18.0, alphaDeg: 3.5, pitchDeg: -2.0, yawDeg: 0.0);
        _ = sim.StepFrame();
        var pitchDown = sim.StepFrame();
        AssertFrameAllFinite(pitchDown, "PitchDown");
        Equal(-2.0, pitchDown.Telemetry.PitchDeg);
        Equal(1.5, pitchDown.Telemetry.EffectiveAlphaDeg);

        int stepsBefore = sim.TotalSteps;
        sim.HotSwapOperatingAttitude(foil, "r1", hash, speedKnots: 18.0, alphaDeg: 3.5, pitchDeg: +3.0, yawDeg: 0.0);
        Equal(stepsBefore, sim.TotalSteps, "Pitch hot-swap must preserve evolving 3D wake without resetting TotalSteps.");
        var pitchUp = sim.StepFrame();
        AssertFrameAllFinite(pitchUp, "PitchUp");
        Equal(3.0, pitchUp.Telemetry.PitchDeg);
        Equal(6.5, pitchUp.Telemetry.EffectiveAlphaDeg);
        Require(pitchUp.Telemetry.ClSteady > pitchDown.Telemetry.ClSteady,
            string.Create(CultureInfo.InvariantCulture, $"Expected Cl(+3 deg pitch)={pitchUp.Telemetry.ClSteady:0.000} > Cl(-2 deg pitch)={pitchDown.Telemetry.ClSteady:0.000}"));
        Require(pitchDown.Bundle.MinCp is not null && pitchUp.Bundle is { MinCp: null, MinVCritKnots: null, HotspotPins.Count: 0 } && pitchUp.Bundle.SurfaceSamples.All(s => s.VCritKnots is null),
            "The screen covers 1.5 deg and leaves its numbers out at 6.5 deg.");

        // Hot-swap non-zero Yaw (+12 deg sideslip) -> asymmetric port/starboard 2D slices
        sim.HotSwapOperatingAttitude(foil, "r1", hash, speedKnots: 19.0, alphaDeg: 4.0, pitchDeg: 1.5, yawDeg: 12.0);
        _ = sim.StepFrame();
        var yawFrame = sim.StepFrame();
        AssertFrameAllFinite(yawFrame, "Yaw12Deg");
        Equal(12.0, yawFrame.Telemetry.YawDeg);

        var sliceStarboard = sim.SampleSlice2D(0.55)
            ?? throw new InvalidOperationException("SampleSlice2D(0.55) returned null.");
        var slicePort = sim.SampleSlice2D(-0.55)
            ?? throw new InvalidOperationException("SampleSlice2D(-0.55) returned null.");
        var sliceRoot = sim.SampleSlice2D(0.05)
            ?? throw new InvalidOperationException("SampleSlice2D(0.05) returned null.");

        Equal(true, sliceStarboard.IsLiveGpu);
        Equal(LiveSlice2DSynthesizer.DefaultGridNx * LiveSlice2DSynthesizer.DefaultGridNz, sliceStarboard.GridCells.Count);
        Require(sliceStarboard.Streamlines2D.Count >= 10, "Expected >= 10 2D streamlines on slice.");
        Require(sliceStarboard.CometTrails2D.Count > 0, "Expected live 2D comet trails on slice.");
        Require(sliceStarboard.WallPressureGlyphs.Count >= 20, "Expected >= 20 wall pressure normal glyphs on slice.");
        Require(sliceRoot.ChordMeters > sliceStarboard.ChordMeters, "Root slice chord must exceed outboard slice chord on tapered wing.");
        Require(double.IsNaN(sliceStarboard.Forces.LiftPerMeterN) && double.IsNaN(sliceStarboard.Forces.DragPerMeterN),
            "The estimate has no yaw, so a slice at 12 deg of yaw has no lift and no drag.");
        Require(sliceStarboard.MinCp == slicePort.MinCp, "The steady estimate has no yaw, so port and starboard have one pressure.");
    }

    /// <summary>Ruling 385 D3 (a): the tier's one lift number does not move with the step count, and its bundle carries no coefficient.</summary>
    private static void SteadyLiftSameAtEveryStep()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: -1.0, sweepTipMm: 20.0);
        string hash = SurfaceHashOf(foil);
        var options = new LiveGpuSimulatorOptions(GridPreset: LiveGpuGridPreset.Compact, SubStepsPerFrame: 1, ParticleCount: 64, AllowHardwareGpu: false);
        using var lattice = new LiveGpuLbmSimulator(options);
        using var fallback = new LiveGpuSimulatorFactory.FallbackPreviewLiveSimulator(options);
        foreach (ILiveGpuFlowSimulator sim in new ILiveGpuFlowSimulator[] { lattice, fallback })
        {
            sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 16.0, alphaDeg: 4.0);
            var first = sim.StepFrame(1);
            var last = sim.StepFrame(399);
            Equal(1, first.Telemetry.TotalSteps);
            Equal(400, last.Telemetry.TotalSteps);
            // FR-329, the CFD lens on docs/proof/live-gpu-cl-paths: one number, from the one shared calculation; the fallback has another lattice and shows none.
            if (sim == lattice)
            {
                double cl = first.Telemetry.ClSteady ?? double.NaN;
                Require(double.IsFinite(cl) && last.Telemetry.ClSteady == cl,
                    $"{sim.AdapterName}: the steady CL is one number at step 1 and step 400: {first.Telemetry.ClSteady}, {last.Telemetry.ClSteady}");
                Equal(string.Create(CultureInfo.InvariantCulture, $"CL {cl:0.00}, steady CPU vortex-lattice estimate, deep water, no stall (not from the GPU flow)"), LiveGpuEstimate.Headline(first.Telemetry), "the headline");
            }
            else
                Equal((null, "steady estimate not recorded"), (first.Telemetry.ClSteady, LiveGpuEstimate.Headline(first.Telemetry)), "the fallback shows no CL");
            foreach (var frame in new[] { first, last })
                Require(frame.Bundle.Cl is null && frame.Bundle.Cd is null,
                    $"{sim.AdapterName}, step {frame.Telemetry.TotalSteps}: the bundle carries no Cl and no Cd, got {frame.Bundle.Cl} and {frame.Bundle.Cd}");
            Require(sim.RunSeries.Cl is null && sim.RunSeries.Cd is null, $"{sim.AdapterName}: no lift and no drag series");
        }
        Equal(1, lattice.RunSeries.Residuals.Count, "the lattice's series is its density change alone");
        var chart = CfdWorkbench.Analysis.Studio.StudioFlowCharts.LiveGpuCurve(fallback.RunSeries, "preview").Single();
        Require(chart.Plots.Single().Series.Count == 0 && chart.Unavailable == "not recorded", $"the fallback measures no density: its chart has no curve and reads not recorded, not {chart.Plots.Single().Series.Count} curve(s) and '{chart.Unavailable}'");
    }

    /// <summary>Ruling 409 D1: the wall shear of the recovery pin comes from a formula with no source, so the pin says where and writes no Cf,x.</summary>
    private static void RecoveryPinSaysItsPlace()
    {
        foreach (double cf in new[] { -0.0004, 0.0003 })
        {
            FlowSurfaceSample[] samples = [new(0.25, 0.10, true, 0, 0, 0, -1.2, 0.004, 1, null, null), new(0.62, 0.81, true, 0, 0, 0, -0.1, cf, 1, null, null)];
            string detail = LiveGpuLbmSimulator.BuildHotspotPins(samples, 0.45).Single(p => p.PinId == "gpu-min-cfx").Detail;
            Equal("at η = 0.62, x/c = 0.81, " + LiveGpuEstimate.ScreenWords, detail, "the recovery pin says its place, its screen words and no wall shear");
        }
    }

    /// <summary>Ruling 385 D3 (b): the minimum Cp and the critical speed are the panel's, computed here from its Cp, and a lattice Cp never enters the slice.</summary>
    private static void ScreenValuesFromThePanelAlone()
    {
        const double Depth = 0.45, Knot = 0.5144444444444445;
        byte[] foil = MakeTestFoil(tipTwistDeg: -1.0, sweepTipMm: 20.0);
        string hash = SurfaceHashOf(foil);
        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(GridPreset: LiveGpuGridPreset.Compact, SubStepsPerFrame: 1, ParticleCount: 64, DepthRefMeters: Depth, AllowHardwareGpu: false));
        sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 16.0, alphaDeg: 4.0);
        foreach (int steps in new[] { 1, 399 })
        {
            var bundle = sim.StepFrame(steps).Bundle;
            double panelMin = sim.PanelCpForTesting.Min();
            double head = 101_325.0 + bundle.Provenance.WaterRhoKgPerM3 * 9.80665 * Depth - bundle.Provenance.WaterPvPa;
            double panelCritical = Math.Sqrt(2.0 * head / (bundle.Provenance.WaterRhoKgPerM3 * -panelMin)) / Knot;
            Require(bundle.MinCp is { } cp && Math.Abs(cp - panelMin) < 1e-9 && bundle.MinVCritKnots is { } kn && Math.Abs(kn - panelCritical) < 0.01,
                string.Create(CultureInfo.InvariantCulture, $"step {sim.TotalSteps}: min Cp {bundle.MinCp:0.0000} and critical speed {bundle.MinVCritKnots:0.00} kn are the panel's {panelMin:0.0000} and {panelCritical:0.00} kn"));
        }

        LiveSlice2DFluidSnapshot Slice(Func<double, double, double, (double, double, double, double, double, bool)>? sampler) =>
            LiveSlice2DSynthesizer.Build(foil, eta: 0.38, sim.StepFrame(isPaused: true).Bundle, gpuFieldSampler: sampler) ?? throw new InvalidOperationException("no slice");
        int asked = 0;
        var off = Slice(null);
        var on = Slice((_, _, _) => { asked++; return (0.9, 0.0, 0.1, -2.5, 0.3, true); });
        Require(asked > 0 && on.GridCells.Zip(off.GridCells).Any(p => Math.Abs(p.First.UxRatio - p.Second.UxRatio) > 1e-3), "the lattice sampler is valid and moves the slice's velocity");
        double worst = on.GridCells.Zip(off.GridCells).Max(p => Math.Abs(p.First.Cp - p.Second.Cp));
        Require(worst < 1e-12, string.Create(CultureInfo.InvariantCulture, $"the Cp of the slice is the same with the lattice sampler on and off; it moves by up to {worst:0.000}"));
    }

    /// <summary>FR-321 and FR-322 (Ruling 409 D5 a, k): a slice reads the station at its span; it solves nothing and mixes nothing.</summary>
    private static void SliceTakesTheStationsCpAndAngle()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: -2.0, sweepTipMm: 20.0);
        string hash = SurfaceHashOf(foil);
        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(GridPreset: LiveGpuGridPreset.Compact, SubStepsPerFrame: 1, ParticleCount: 64, AllowHardwareGpu: false));
        var wrong = new List<string>();
        foreach (double alpha in new[] { -2.0, 4.0 })
        {
            sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 16.0, alphaDeg: alpha);
            var bundle = sim.StepFrame(1).Bundle;
            var strips = LatticeStrips(foil, alpha);
            foreach (double eta in new[] { 0.0, 0.28, -0.70, 0.85 })
            {
                var station = CfdWorkbench.Analysis.Studio.FlowArtifactExtractor.SliceAt(bundle, eta, [new(eta, "station")]);
                double at = Math.Abs(station.UpperSamples[0].Eta);
                double angle = LatticeAngle(strips, alpha, at);
                var slice = sim.SampleSlice2D(eta) ?? throw new InvalidOperationException("no slice");
                string line = string.Create(CultureInfo.InvariantCulture,
                    $"alpha {alpha:0.0}, span {eta:0.00}: min Cp {slice.MinCp:0.0000} against {station.MinCp:0.0000}, critical speed {slice.MinVCritKnots:0.000} against {station.MinVCritKnots:0.000} kn, angle {slice.Forces.EffectiveAlphaDeg:0.000} against {angle:0.000}");
                Console.WriteLine("INFO slice against station: " + line);
                if (station.MinCp is not { } cp || Math.Abs(slice.MinCp - cp) > 1e-9 || slice.MinVCritKnots != station.MinVCritKnots || Math.Abs(slice.Forces.EffectiveAlphaDeg - angle) > 0.02)
                    wrong.Add(line);
                // The wall that is drawn, not only the number: every glyph stands on the station's own curve.
                double drawn = slice.WallPressureGlyphs.Max(g => Math.Abs(g.Cp - OnCurve(g.IsUpper ? station.UpperSamples : station.LowerSamples, g.XOverC)));
                if (drawn > 1e-9) wrong.Add(string.Create(CultureInfo.InvariantCulture, $"alpha {alpha:0.0}, span {eta:0.00}: the drawn wall Cp leaves the station's by up to {drawn:0.0000}"));
            }
        }
        Require(wrong.Count == 0, "the slice shows the Cp, the critical speed and the angle of its station: " + string.Join("; ", wrong));

        static double OnCurve(IReadOnlyList<FlowSurfaceSample> samples, double x)
        {
            var (a, b) = (samples.Last(s => s.XOverC <= x || s == samples[0]), samples.First(s => s.XOverC >= x || s == samples[^1]));
            return b.XOverC - a.XOverC > 1e-9 ? a.Cp + (x - a.XOverC) / (b.XOverC - a.XOverC) * (b.Cp - a.Cp) : a.Cp;
        }
    }

    /// <summary>FR-323 (Ruling 409 D5 b): each anchor's panel is solved at the angle that the lattice gives its strip, at -4 degrees too.</summary>
    private static void ScreenAngleIsTheLattices()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: -2.0, sweepTipMm: 20.0);
        string hash = SurfaceHashOf(foil);
        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(GridPreset: LiveGpuGridPreset.Compact, SubStepsPerFrame: 1, ParticleCount: 64, AllowHardwareGpu: false));
        double[] etas = [0.0, 0.38, 0.85];
        var sections = PanelMethod.SampleSections(foil, etas, PanelMethod.DefaultPanelCount, CancellationToken.None);
        var wrong = new List<string>();
        foreach (double alpha in new[] { -4.0, 0.0, 6.0 })
        {
            sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 16.0, alphaDeg: alpha);
            var bundle = sim.StepFrame(1).Bundle;
            var strips = LatticeStrips(foil, alpha);
            for (int i = 0; i < etas.Length; i++)
            {
                double angle = LatticeAngle(strips, alpha, etas[i]);
                var panel = PanelMethod.Solve(sections[i], angle, CancellationToken.None);
                PanelCp[] upper = [.. panel.Upper.OrderBy(p => p.X)], lower = [.. panel.Lower.OrderBy(p => p.X)];
                // The whole chord, the nose too; the one sample a side that carries the panel's peak has its own check.
                double worst = bundle.SurfaceSamples.Where(s => Math.Abs(s.Eta - etas[i]) < 1e-9).GroupBy(s => s.IsUpper)
                    .Max(side => side.OrderBy(s => s.Cp).Skip(1).Max(s => Math.Abs(s.Cp - At(side.Key ? upper : lower, s.XOverC))));
                string line = string.Create(CultureInfo.InvariantCulture, $"alpha {alpha:0.0}, span {etas[i]:0.00}, lattice angle {angle:0.000}: the Cp differs by up to {worst:0.0000}");
                Console.WriteLine("INFO screen against lattice: " + line);
                if (worst > 1e-3) wrong.Add(line);
            }
        }
        Require(wrong.Count == 0, "the screen is solved at the lattice's angle: " + string.Join("; ", wrong));

        static double At(PanelCp[] points, double x)
        {
            int i = Array.FindIndex(points, p => p.X >= x);
            if (i <= 0) return i == 0 ? points[0].Cp : points[^1].Cp;
            return points[i - 1].Cp + (x - points[i - 1].X) / (points[i].X - points[i - 1].X) * (points[i].Cp - points[i - 1].Cp);
        }
    }

    /// <summary>
    /// Ruling 414, 4a: the critical speed never reads more than 0.5 % higher than that of a panel of 200 (Ruling 90) solved at the same point,
    /// on four wings that differ, at every quarter degree of the range, at the root, inboard, outboard and near the tip.
    /// </summary>
    private static void MinimumCpHoldsThePeak()
    {
        double[] etas = [0.0, 0.38, 0.85, 0.96];
        var wings = new[]
        {
            ("the fixture", MakeTestFoil(tipTwistDeg: -2.0, sweepTipMm: 20.0)),
            ("thick, low aspect", MakeTestFoil(-1.0, 10.0, halfSpanMm: 300, chordScale: 1.7, thicknessScale: 1.6)),
            ("thin, high aspect", MakeTestFoil(-1.5, 30.0, halfSpanMm: 650, chordScale: 0.7, thicknessScale: 0.7)),
            ("cambered", MakeTestFoil(-2.0, 20.0, upper: "(0, 0), (0, 0.030), (0.15, 0.085), (0.35, 0.105), (0.55, 0.085), (0.75, 0.050), (0.9, 0.020), (1, 0)",
                lower: "(0, 0), (0, -0.018), (0.15, -0.028), (0.35, -0.022), (0.55, -0.012), (0.75, -0.004), (0.9, -0.001), (1, 0)")),
        };
        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(GridPreset: LiveGpuGridPreset.Compact, SubStepsPerFrame: 1, ParticleCount: 64, AllowHardwareGpu: false));
        var wrong = new List<string>();
        foreach (var (name, foil) in wings)
        {
            string hash = SurfaceHashOf(foil);
            var direct = PanelMethod.SampleSections(foil, etas, PanelMethod.DefaultPanelCount, CancellationToken.None).Select(s => PanelMethod.Prepare(s)).ToArray();
            var finer = PanelMethod.SampleSections(foil, etas, PanelMethod.GoverningPanelCount, CancellationToken.None).Select(s => PanelMethod.Prepare(s)).ToArray();
            double low = double.PositiveInfinity, high = 0, highFiner = 0, quarterFiner = 0, cruise = double.PositiveInfinity;
            for (double alpha = LiveGpuEstimate.MinAlphaDeg; alpha <= LiveGpuEstimate.MaxAlphaDeg; alpha += 0.25)
            {
                sim.HotSwapOperatingState(foil, "r1", hash, speedKnots: 16.0, alphaDeg: alpha);
                var bundle = sim.StepFrame(1).Bundle;
                var strips = LatticeStrips(foil, alpha);
                for (int i = 0; i < etas.Length; i++)
                {
                    double angle = LatticeAngle(strips, alpha, etas[i]);
                    double shown = CfdWorkbench.Analysis.Studio.FlowArtifactExtractor.SliceAt(bundle, etas[i], [new(etas[i], "station")]).MinCp!.Value;
                    // The critical speed goes with 1 / sqrt(-Cp): above 1 the screen reads safer than the direct solve.
                    double cp = direct[i].Solve(angle).CpMin, ratio = Math.Sqrt(cp / shown);
                    double ratioFiner = Math.Sqrt(finer[i].Solve(angle).CpMin / shown);
                    (low, high, quarterFiner) = (Math.Min(low, ratio), Math.Max(high, ratio), Math.Max(quarterFiner, ratioFiner));
                    // The bound of 1.03 was set on whole degrees. Between them one point is known to be over it; it is printed, and the bound waits for a decision.
                    if (alpha == Math.Round(alpha)) highFiner = Math.Max(highFiner, ratioFiner);
                    if (ratioFiner > 1.03)
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO over 1.03 against 400 panels: {name}, {alpha:0.00} deg, span {etas[i]:0.00}: {ratioFiner:0.0000}"));
                    if (alpha is >= -1 and <= 5) cruise = Math.Min(cruise, ratio);
                    // The low side, from docs/proof/live-gpu-screen-anchors: a wing cruises between the anchors, and a reading far too low is no help.
                    if (ratio < 0.96)
                        wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{name}, {alpha:0.00} deg, span {etas[i]:0.00}: the critical speed reads {ratio:0.000} of the direct one, less than 0.96"));
                    if (ratio > 1.005)
                        wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{name}, {alpha:0.00} deg, span {etas[i]:0.00}: min Cp {shown:0.000} against {cp:0.000}, critical speed {ratio:0.000} of the direct one"));
                }
            }
            // The count that Ruling 103 sets for the governing station: the gap that stays is known and may not grow.
            if (highFiner > 1.03)
                wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: against 400 panels the critical speed reads {highFiner:0.000} of the direct one, more than 1.03"));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"INFO screen peak: {name}: critical speed shown over direct, {low:0.000} to {high:0.000} on 200 panels, {cruise:0.000} at the lowest from -1 to +5 degrees, at most {highFiner:0.000} on 400 at whole degrees and {quarterFiner:0.000} at quarter degrees"));
        }
        Require(wrong.Count == 0, $"the critical speed reads no safer than the panel at the same point: {wrong.Count} points: " + string.Join("; ", wrong.OrderBy(w => w.Contains("400 panels", StringComparison.Ordinal) ? 0 : 1).Take(12)));
    }

    /// <summary>Ruling 414, 4b: the steady estimate knows no yaw, so yaw changes no pressure, on either half.</summary>
    private static void YawDoesNotEnterThePressure()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: -2.0, sweepTipMm: 20.0);
        string hash = SurfaceHashOf(foil);
        using var sim = new LiveGpuLbmSimulator(new LiveGpuSimulatorOptions(GridPreset: LiveGpuGridPreset.Compact, SubStepsPerFrame: 1, ParticleCount: 64, AllowHardwareGpu: false));
        IReadOnlyList<FlowSurfaceSample> At(double yaw)
        {
            sim.HotSwapOperatingAttitude(foil, "r1", hash, speedKnots: 16.0, alphaDeg: 4.0, pitchDeg: 0.0, yawDeg: yaw);
            return sim.StepFrame(1).Bundle.SurfaceSamples;
        }
        var none = At(0.0);
        double worst = At(12.0).Zip(none).Max(p => Math.Abs(p.First.Cp - p.Second.Cp));
        Require(worst == 0.0, string.Create(CultureInfo.InvariantCulture, $"12 degrees of yaw move the Cp by up to {worst:0.0000}"));
        double sides = none.Where(s => s.Eta > 0).Max(s => Math.Abs(s.Cp - none.Single(p => p.IsUpper == s.IsUpper && p.XOverC == s.XOverC && p.Eta == -s.Eta).Cp));
        Require(sides == 0.0, "port and starboard have one pressure");
    }

    /// <summary>FR-325 (Ruling 409 D5 d): an arrow has a source and follows the range of its number. The tier shows no drag, so it has no drag arrow.</summary>
    private static void ForceArrowsAreTheLatticesLift()
    {
        byte[] foil = MakeTestFoil(tipTwistDeg: -2.0, sweepTipMm: 20.0);
        string hash = SurfaceHashOf(foil);
        var options = new LiveGpuSimulatorOptions(GridPreset: LiveGpuGridPreset.Compact, SubStepsPerFrame: 1, ParticleCount: 64, AllowHardwareGpu: false);
        using var lattice = new LiveGpuLbmSimulator(options);
        using var fallback = new LiveGpuSimulatorFactory.FallbackPreviewLiveSimulator(options);
        var wrong = new List<string>();
        foreach (ILiveGpuFlowSimulator sim in new ILiveGpuFlowSimulator[] { lattice, fallback })
            foreach (var (alpha, yaw, shown) in new[] { (6.0, 0.0, true), (-4.0, 0.0, true), (8.0, 0.0, false), (4.0, 5.0, false) })
            {
                sim.HotSwapOperatingAttitude(foil, "r1", hash, speedKnots: 16.0, alphaDeg: alpha, pitchDeg: 0.0, yawDeg: yaw);
                var bundle = sim.StepFrame(1).Bundle;
                var arrows = bundle.SpanForceVectors ?? [];
                string at = string.Create(CultureInfo.InvariantCulture, $"{sim.AdapterName}, {alpha:0} deg, yaw {yaw:0}: ");
                if (arrows.Count > 0 != shown) wrong.Add(at + arrows.Count + " arrows");
                if (arrows.Any(f => f.DragFx != 0 || f.DragFz != 0 || !double.IsNaN(f.DragPerMeterN) || !double.IsNaN(f.LocalCd))) wrong.Add(at + "a drag arrow");
                if (sim != lattice) continue;
                var slice = sim.SampleSlice2D(0.38) ?? throw new InvalidOperationException("no slice");
                if (double.IsFinite(slice.Forces.LiftPerMeterN) != shown || double.IsFinite(slice.Forces.DragPerMeterN)) wrong.Add(at + $"the slice has lift {slice.Forces.LiftPerMeterN} and drag {slice.Forces.DragPerMeterN}");
                var strips = LatticeStrips(foil, alpha);
                double q = 0.5 * bundle.Provenance.WaterRhoKgPerM3 * bundle.Provenance.SpeedMps * bundle.Provenance.SpeedMps;
                foreach (var f in arrows)
                {
                    double cl = strips.MinBy(s => Math.Abs(s.Eta - Math.Abs(f.Eta)))!.ClLocal;
                    var row = bundle.SurfaceSamples.Where(s => s.IsUpper && s.Eta == f.Eta).ToArray();
                    double lift = q * (row.Max(s => s.X) - row.Min(s => s.X)) * cl;
                    if (Math.Abs(f.LocalCl - cl) > 1e-6 || Math.Abs(f.LiftPerMeterN - lift) > 0.01)
                        wrong.Add(at + string.Create(CultureInfo.InvariantCulture, $"span {f.Eta:0.00}: Cl {f.LocalCl:0.0000} against the lattice's {cl:0.0000}, {f.LiftPerMeterN:0.0} against {lift:0.0} N/m"));
                }
            }
        Require(wrong.Count == 0, "each arrow is the lattice's lift, in its range, with no drag: " + string.Join("; ", wrong));
    }

    /// <summary>The starboard strips of the same lattice as the screen's, solved here.</summary>
    private static LatticeStrip[] LatticeStrips(byte[] foil, double alphaDeg)
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 12, NChord = 2 }));
        var sections = Placement.Sections(foil, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
        return method.Solve(sections, new OperatingPoint(16.0 * 0.5144444444444445, 101_325.0, 0.45, "root-le", alphaDeg, null), WaterTable.At(18.0, 35.0), CancellationToken.None)
            .Strips.Where(s => s.Y >= 0).ToArray();
    }

    private static double LatticeAngle(LatticeStrip[] strips, double alphaDeg, double eta) =>
        strips.MinBy(s => Math.Abs(s.Eta - eta)) is { } s ? alphaDeg + s.TwistDeg - s.InducedAngleDeg : throw new InvalidOperationException("no strips");

    private static void AssertFrameAllFinite(LiveGpuFlowFrame frame, string label)
    {
        var t = frame.Telemetry;
        Require(
            double.IsFinite(t.Mlups) &&
            double.IsFinite(t.FrameComputeMs) &&
            t.ClSteady is { } cl && double.IsFinite(cl) &&
            double.IsFinite(t.DensityResidualRms) &&
            t.DensityResidualRms > 0.0,
            $"{label}: non-finite telemetry scalar");

        foreach (var s in frame.Bundle.SurfaceSamples)
        {
            Require(
                double.IsFinite(s.X) && double.IsFinite(s.Y) && double.IsFinite(s.Z) &&
                double.IsFinite(s.Eta) && double.IsFinite(s.XOverC) &&
                double.IsFinite(s.Cp) && double.IsFinite(s.CfX) && double.IsFinite(s.TauW) &&
                (s.VCritKnots is null || double.IsFinite(s.VCritKnots.Value)),
                $"{label}: non-finite surface sample");
        }

        if (frame.Bundle.VelocityVectors is { } vecs)
        {
            foreach (var v in vecs)
            {
                Require(
                    double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z) &&
                    double.IsFinite(v.Ux) && double.IsFinite(v.Uy) && double.IsFinite(v.Uz) &&
                    double.IsFinite(v.SpeedRatio),
                    $"{label}: non-finite velocity vector");
            }
        }

        foreach (var tr in frame.ParticleTrails)
        {
            Require(double.IsFinite(tr.SpeedRatio) && double.IsFinite(tr.VorticityNorm) && tr.Points.Count > 0,
                $"{label}: invalid particle trail");
            foreach (var pt in tr.Points)
            {
                Require(double.IsFinite(pt.X) && double.IsFinite(pt.Y) && double.IsFinite(pt.Z),
                    $"{label}: non-finite particle trail point");
            }
        }

        foreach (var sp in frame.IsoCloudSplats)
        {
            Require(
                double.IsFinite(sp.X) && double.IsFinite(sp.Y) && double.IsFinite(sp.Z) &&
                double.IsFinite(sp.RadiusMeters) && sp.RadiusMeters > 0.0 &&
                double.IsFinite(sp.Intensity) && sp.Intensity > 0.0,
                $"{label}: non-finite iso-cloud splat");
        }
    }

    private static string SurfaceHashOf(byte[] foil) =>
        FoilSource.Parse(foil).SurfaceHash ?? throw new InvalidOperationException("Expected non-null SurfaceHash.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static byte[] MakeTestFoil(double tipTwistDeg, double sweepTipMm, double halfSpanMm = 460, double chordScale = 1, double thicknessScale = 1,
        string upper = "(0, 0), (0, 0.025), (0.15, 0.058), (0.35, 0.068), (0.55, 0.052), (0.75, 0.031), (0.9, 0.011), (1, 0)",
        string lower = "(0, 0), (0, -0.023), (0.15, -0.050), (0.35, -0.058), (0.55, -0.044), (0.75, -0.026), (0.9, -0.009), (1, 0)")
    {
        const string knots = "knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1]";
        string Fmt(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        string Tw(double eta) => Fmt(eta * tipTwistDeg);
        string Le(double eta) => Fmt(eta * eta * sweepTipMm);
        string Te(double eta, double baseChordMm) => Fmt(eta * eta * sweepTipMm + baseChordMm * chordScale);
        string Tc(double ratio) => Fmt(ratio * thicknessScale);

        string text = "foildsl \"4.3\"\n"
            + "foil \"Live GPU foil\" {\n"
            + "  units mm\n"
            + $"  half_span {Fmt(halfSpanMm)} mm\n"
            + "  evaluator \"cfdw-cv\" \"2\"\n"
            + "  symmetry mirror_y\n"
            + "  planform {\n"
            + $"    leading cv {{ degree 3 {knots} points [(0, {Le(0)}), (0.1, {Le(0.1)}), (0.3, {Le(0.3)}), (0.5, {Le(0.5)}), (0.7, {Le(0.7)}), (0.9, {Le(0.9)}), (1, {Le(1)})] }}\n"
            + $"    trailing cv {{ degree 3 {knots} points [(0, {Te(0, 120)}), (0.1, {Te(0.1, 115)}), (0.3, {Te(0.3, 105)}), (0.5, {Te(0.5, 95)}), (0.7, {Te(0.7, 85)}), (0.9, {Te(0.9, 75)}), (1, {Te(1, 70)})] }}\n"
            + "  }\n"
            + "  dihedral cv { degree 3 " + knots + " points [(0, 0), (0.1, 0), (0.3, 0), (0.5, 0), (0.7, 0), (0.9, 0), (1, 0)] }\n"
            + "  twist cv { degree 3 " + knots + $" points [(0, {Tw(0)}), (0.1, {Tw(0.1)}), (0.3, {Tw(0.3)}), (0.5, {Tw(0.5)}), (0.7, {Tw(0.7)}), (0.9, {Tw(0.9)}), (1, {Tw(1)})] }}\n"
            + "  thickness cv { degree 3 " + knots + $" points [(0, {Tc(0.112)}), (0.1, {Tc(0.112)}), (0.3, {Tc(0.110)}), (0.5, {Tc(0.106)}), (0.7, {Tc(0.102)}), (0.9, {Tc(0.098)}), (1, {Tc(0.095)})] }}\n"
            + "  profiles {\n"
            + "    profile \"section-gpu\" {\n"
            + "      upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [" + upper + "] }\n"
            + "      lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [" + lower + "] }\n"
            + "    }\n"
            + "  }\n"
            + "  sections { at root profile \"section-gpu\" at tip profile \"section-gpu\" }\n"
            + "}\n";
        return Encoding.UTF8.GetBytes(text);
    }
}
