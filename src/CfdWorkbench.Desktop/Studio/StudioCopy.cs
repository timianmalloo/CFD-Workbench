using System.Globalization;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// Central user-visible copy for the CFD Studio 3D viewport and shell chrome.
/// Every string is kept clean of internal requirement IDs, internal jargon, non-Windows shortcut tokens,
/// and prohibited superlative claims, and includes the mandatory preliminary sizing and inferred
/// bend-twist coupling disclosures (Ruling 329 D1, ADR-0017).
/// </summary>
public static class StudioCopy
{
    // Workspace and lens navigation labels
    public const string WorkspaceStudio = "Studio";
    public const string WorkspaceManualWorkbench = "Manual Workbench";
    public const string ToggleWorkspaceShortcut = "Ctrl+\\";
    public const string LensFoil = "Foil";
    public const string LensPolars = "Polars";
    public const string LensSim = "Sim";
    public const string LensFlow = "Flow";
    public const string LensVerdict = "Verdict";
    public const string CommandPlaceholder = "Describe a change or type / for commands...";
    public const string RunButton = "Run";
    public const string TableToggle = "Table";
    public const string DiffToggle = "Diff";
    public const string SliceToggle = "Slice";
    public const string InlineHandlesToggle = "Inline Handles";
    public const string OpenInParaView = "Open in ParaView";

    // Camera preset labels (keys 1-5) and viewport HUD captions
    public const string CameraPresetIso = "Iso";
    public const string CameraPresetTop = "Top";
    public const string CameraPresetSide = "Side";
    public const string CameraPresetFront = "Front";
    public const string CameraPresetBack = "Back";
    public const string CameraPresetOrbit = "Free Orbit";

    public const string CameraHudIso = "ISO PERSPECTIVE";
    public const string CameraHudTop = "TOP PLANFORM";
    public const string CameraHudSide = "SIDE PROFILE";
    public const string CameraHudFront = "FRONT ELEVATION";
    public const string CameraHudBack = "BACK / WAKE VIEW";
    public const string CameraHudOrbit = "FREE 3D ORBIT";

    public const string CameraResetHint = "Press R to reset view; drag canvas or use Arrow keys to orbit; keys 1 to 5 switch views.";
    public const string ViewportAccessibleName = "Interactive 3D hydrofoil flow viewport";
    public const string ViewportAccessibleHelp = "Drag the 3D slice handle or press [ and ] to move the section plane, 0 for root, 1 to 5 for camera presets, Arrow keys to orbit, R to reset, Space to toggle streamline motion.";

    // Flow and structural layer toggle labels
    public const string LayerSurfaceCp = "Surface Cp";
    public const string LayerStreamlines = "Streamlines";
    public const string LayerTipVortex = "Tip Vortex";
    public const string LayerYPlusWall = "y+ Wall";
    public const string LayerWallShear = "Wall Shear";
    public const string LayerDeflectionGhost2g = "2g Deflection Ghost";
    public const string LayerHotspots = "Causality Pins";
    public const string LayerSlicePlane = "Slice Plane";

    // Spanwise slice preset and handle labels
    public const string SlicePresetRoot = "Root";
    public const string SlicePresetPeak = "Peak";
    public const string SlicePresetTip = "Tip";
    public const string SliceHandlePrefix = "\u21C4 Slice \u03B7";
    public const string SliceScrubberLabel = "Slice \u03B7";

    // Mandatory preliminary sizing and inferred bend-twist coupling disclosures (Ruling 329 D1)
    public const string StiffnessSizingDisclosure =
        "Sizing estimate only: 1D beam deflection and bend-twist coupling are an inferred preliminary sizing estimate, never a structural sign-off.";

    public const string StiffnessInferredCouplingDisclosure =
        "Bend-twist coupling is an inferred preliminary sizing estimate from a 1D beam model without laminate ply drop-offs, core shear, local buckling, joints, or fatigue; never a structural sign-off.";

    public const string DeflectionGhostCaption =
        "Dashed 2g envelope: inferred 1D beam deflection and bend-twist sizing estimate only, never a structural sign-off.";

    // Scalar colorbar captions
    public const string ColorbarCpMin = "Cp (\u22121.4)";
    public const string ColorbarCpMax = "(+1.0 \u00B7 0 = p\u221E)";
    public const string ColorbarYPlusMin = "y+ (0.0)";
    public const string ColorbarYPlusMax = "y+ wall";
    public const string ColorbarShearMin = "Cf,x (\u22120.002)";
    public const string ColorbarShearMax = "(+0.006 \u00B7 tau_w)";

    // Empty, loading, stale, motion, and error state captions
    public const string EmptyViewportTitle = "No wing flow bundle loaded";
    public const string EmptyViewportDetail = "Run a local check or OpenFOAM solve to inspect 3D surface pressure, streamlines, and section slices.";
    public const string LoadingViewportCaption = "Updating 3D flow diagnostics...";
    public const string ErrorViewportCaption = "Unable to draw 3D flow viewport. Select Retry to redraw.";
    public const string StaleFlowCaption = "Flow diagnostics are out of date for the active wing revision.";
    public const string StreamlinesPausedCaption = "Streamlines paused";
    public const string StreamlinesSteadyCaption = "Steady mean flow";

    public static string FormatSliceHandleLabel(double eta)
    {
        double clamped = Math.Clamp(eta, -0.96, 0.96);
        string sign = clamped >= -0.004 ? "+" : "\u2212";
        return string.Create(CultureInfo.InvariantCulture, $"{SliceHandlePrefix} {sign}{Math.Abs(clamped):0.00}");
    }

    public static string FormatDeflectionGhostCaption(double twoGDeflectionPct, double twoGTwistDeg) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Dashed 2g envelope: +{Math.Abs(twoGDeflectionPct):0.00}% tip rise, {twoGTwistDeg:+0.00;-0.00;0.00}\u00B0 twist (inferred preliminary bend-twist sizing estimate only, never a structural sign-off).");

    public static string CameraHudLabel(StudioCameraPreset preset, bool isFreeOrbit) =>
        isFreeOrbit
            ? CameraHudOrbit
            : preset switch
            {
                StudioCameraPreset.Iso => CameraHudIso,
                StudioCameraPreset.Top => CameraHudTop,
                StudioCameraPreset.Side => CameraHudSide,
                StudioCameraPreset.Front => CameraHudFront,
                StudioCameraPreset.Back => CameraHudBack,
                _ => CameraHudOrbit
            };

    public static string CameraPresetLabel(StudioCameraPreset preset) =>
        preset switch
        {
            StudioCameraPreset.Iso => CameraPresetIso,
            StudioCameraPreset.Top => CameraPresetTop,
            StudioCameraPreset.Side => CameraPresetSide,
            StudioCameraPreset.Front => CameraPresetFront,
            StudioCameraPreset.Back => CameraPresetBack,
            _ => CameraPresetOrbit
        };
}
