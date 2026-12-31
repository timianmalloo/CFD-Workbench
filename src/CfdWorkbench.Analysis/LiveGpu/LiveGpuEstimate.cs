using System.Globalization;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.LiveGpu;

/// <summary>
/// What the Live GPU tier may write as a number (Ruling 385 D3 and D4, Ruling 387): the steady low-order lift, and the minimum Cp and
/// critical speed as a screen, each with its words in the same string and only where the steady estimate holds. The lattice is a picture;
/// none of its numbers is written. Never store, rank, compare or gate on any of them.
/// </summary>
public static class LiveGpuEstimate
{
    /// <summary>The range of effective angles (angle of attack plus pitch) that the panel anchors span; outside it the estimate extrapolates.</summary>
    public const double MinAlphaDeg = -4.0, MaxAlphaDeg = 6.0;

    public const string ScreenWords = "screen only, not a prediction; may read too safe"; // COPY-1925
    public const string NotShown = "steady estimate not shown: it covers -4 to +6 degrees without yaw"; // COPY-1924
    public const string ScreenNotShown = "minimum Cp, critical speed and pressure recovery screen not shown: the screen covers -4 to +6 degrees without yaw"; // COPY-1926
    public const string YawNotInPressure = "yaw is not in the pressure"; // COPY-1947
    public const string GridLimit = "The picture is computed on a grid that is not to scale along the span."; // COPY-1927
    public const string DensityChange = "density change between frames"; // COPY-1928
    public const string NotRecorded = "not recorded"; // COPY-2292
    public const string ColoursOnly = "colours only, no scale"; // COPY-1929
    public const string RecoveryColours = "pressure recovery screen: " + ColoursOnly; // COPY-2390
    public const string Ribbons = "Tip vortex ribbons, qualitative preview"; // COPY-1939
    public const string ReversalScreen = "screen: steep pressure recovery, flow may separate; not a prediction"; // COPY-1930
    public const string NoReversalScreen = "screen: no steep pressure recovery flagged; not a check for separation"; // COPY-1931
    public const string SuctionPinTitle = "Screen: peak suction"; // COPY-1932
    public const string RecoveryPinTitle = "Screen: steep pressure recovery"; // COPY-1933 and COPY-1934

    public const string LiftVectors = "L' vectors, qualitative preview"; // COPY-1948

    /// <summary>The vector without its drag: zero length, and NaN where a number would stand for a drag that nothing computed.</summary>
    public static FlowSpanForceVector3D LiftOnly(FlowSpanForceVector3D force) =>
        force with { DragFx = 0.0, DragFy = 0.0, DragFz = 0.0, DragPerMeterN = double.NaN, LocalCd = double.NaN };

    public static bool Covers(double effectiveAlphaDeg, double yawDeg) =>
        effectiveAlphaDeg >= MinAlphaDeg - 1e-9 && effectiveAlphaDeg <= MaxAlphaDeg + 1e-9 && Math.Abs(yawDeg) < 1e-9;

    /// <summary>
    /// The tier's one lift number, or the words that say why there is none. It is the wing's, from the vortex lattice on the processor, which every
    /// lattice path shares (docs/proof/live-gpu-cl-paths). It stands beside the grid and the throughput of the flow, so it says that it is not from there.
    /// </summary>
    public static string Headline(LiveGpuSimulationTelemetry telemetry)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        return telemetry.ClSteady is not { } cl ? "steady estimate not recorded" // COPY-1907
            : !Covers(telemetry.EffectiveAlphaDeg, telemetry.YawDeg) ? NotShown
            : string.Create(CultureInfo.InvariantCulture, $"CL {cl:0.00}, steady CPU vortex-lattice estimate, deep water, no stall (not from the GPU flow)"); // COPY-1959
    }

    /// <summary>True when a Live GPU bundle was assembled inside the screen's range: the simulator leaves its minimum Cp out elsewhere.</summary>
    public static bool Screens(FlowArtifactBundle bundle) => bundle is { IsLiveGpuSimulation: true, MinCp: not null };

    public static string Reversal(bool covered, bool found) => !covered ? ScreenNotShown : found ? ReversalScreen : NoReversalScreen;

    public static string CriticalSpeed(bool covered, double? knots, double? depthMeters) =>
        covered ? $"{Speed(knots, depthMeters)}, {ScreenWords}" : ScreenNotShown; // COPY-1935

    public static string MinCp(bool covered, double? minCp) =>
        covered && minCp is { } cp ? string.Create(CultureInfo.InvariantCulture, $"min Cp {cp:0.00}, {ScreenWords}") : ScreenNotShown; // COPY-1936

    /// <summary>The minimum Cp and the critical speed in one string.</summary>
    public static string Screen(bool covered, double? minCp, double? knots, double? depthMeters) =>
        covered && minCp is { } cp ? string.Create(CultureInfo.InvariantCulture, $"min Cp {cp:0.00}, {Speed(knots, depthMeters)}, {ScreenWords}") : ScreenNotShown;

    private static string Speed(double? knots, double? depthMeters)
    {
        string depth = depthMeters is { } m ? string.Create(CultureInfo.InvariantCulture, $"at {m * 100.0:0} cm depth") : "at a depth not recorded";
        return knots is { } kn ? string.Create(CultureInfo.InvariantCulture, $"critical speed {kn:0} kn {depth}") : $"no critical speed found {depth}";
    }
}
