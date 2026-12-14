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
    // COPY-STU-PROMPT-WATERMARK (DESIGN.md section 14)
    public const string PromptWatermark = "Write a multi-line brief or /command (Shift+Enter newline, Enter run)\u2026";
    // COPY-STU-STATUS-IDLE (DESIGN.md section 14)
    public const string TerminalStatusIdle = "Enter run \u00B7 Shift+Enter newline \u00B7 \\ continue \u00B7 \u2191\u2193 history \u00B7 / commands";
    public const string TerminalStatusEmptyPrompt = "Prompt is empty \u2014 enter a brief or /command, or press \u2191 to recall previous input.";
    // COPY-STU-SESSION-HEADER (DESIGN.md section 14)
    public const string SessionHeaderLead = "Type or paste a multi-line riding brief below, press Shift+Enter for new lines, or run a slash command:";
    // COPY-STU-JUMP-TAIL (DESIGN.md section 14)
    public const string JumpToActivePrompt = "\u2193 Active prompt";
    public const string RunPromptAction = "\u21B5 Run";
    public const string WaitingPromptAction = "Waiting\u2026";
    public const string ConsentHeaderActionRequired = "ACTION REQUIRED \u2014 CONFIRM SEND TO CALL MODEL";
    public const string BusyHeaderWaitingForModel = "WAITING FOR ASSISTANT MODEL";
    public const string BusyHeaderPreparingPreview = "PREPARING ASSISTANT PREVIEW";
    public const string BusyHeaderEvaluatingLocal = "EVALUATING 3D HYDRODYNAMICS";
    public const string BusyCancelAction = "Cancel request";
    public const string CommandPlaceholder = PromptWatermark;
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

    // Empty, loading, stale, motion, and error state captions
    public const string EmptyViewportTitle = "No wing flow bundle loaded";
    public const string EmptyViewportDetail = "Run a local check or OpenFOAM solve to inspect 3D surface pressure, streamlines, and section slices.";
    public const string LoadingViewportCaption = "Updating 3D flow diagnostics...";
    public const string ErrorViewportCaption = "Unable to draw 3D flow viewport. Select Retry to redraw.";
    public const string StaleFlowCaption = "Flow diagnostics are out of date for the active wing revision.";
    public const string StreamlinesPausedCaption = "Streamlines paused";
    public const string StreamlinesSteadyCaption = "Steady mean flow \u2014 not transient motion";
    public const string NoDataLegendLabel = "No data";
    public const string YPlusBandsLegend = "y+ bands: <1 | 1\u20135 | 5\u201330 | 30\u2013300 | >300";

    // COPY-STU-STATUS-DRAFT-1 / COPY-STU-STATUS-DRAFT-N (DESIGN.md section 14)
    public static string FormatTerminalStatusDraft(int lineCount, int charCount)
    {
        int lines = Math.Max(1, lineCount);
        int chars = Math.Max(0, charCount);
        return lines == 1
            ? string.Create(CultureInfo.InvariantCulture, $"1 line \u00B7 {chars} chars \u00B7 Enter run \u00B7 Shift+Enter newline \u00B7 Esc clear")
            : string.Create(CultureInfo.InvariantCulture, $"{lines} lines \u00B7 {chars} chars \u00B7 Enter run \u00B7 Shift+Enter newline \u00B7 Esc clear");
    }

    public static string SanitizeModelDisplay(string? modelId) =>
        string.IsNullOrWhiteSpace(modelId) ? "assistant model" : modelId.Trim().ToLowerInvariant();

    public static string FormatConsentPendingStatus(string? modelId) =>
        $"Paused for approval above \u2014 click Send (or press Enter on Send) to call {SanitizeModelDisplay(modelId)}, or Cancel.";

    public static string FormatConsentRunNudgeStatus(string? modelId) =>
        $"Approval needed above \u2014 review the redacted request and click Send to call {SanitizeModelDisplay(modelId)} (or Cancel).";

    public static string FormatBusyNetworkDetail(double elapsedSeconds, int timeoutSeconds) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Elapsed: {Math.Max(0.0, elapsedSeconds):0.0} s / {timeoutSeconds} s timeout \u00B7 1 request in flight \u00B7 Esc or Cancel to abort");

    public static string FormatBusyLocalDetail(double elapsedSeconds) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Elapsed: {Math.Max(0.0, elapsedSeconds):0.0} s \u00B7 running local deterministic checks");

    public static string FormatTerminalStatusBusy(string phaseText, string? modelId, double elapsedSeconds, int? timeoutSeconds) =>
        modelId is not null && timeoutSeconds is { } tSec
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Waiting for {SanitizeModelDisplay(modelId)} ({Math.Max(0.0, elapsedSeconds):0.0} s / {tSec} s) \u2014 {phaseText}")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{phaseText} ({Math.Max(0.0, elapsedSeconds):0.0} s)");

    public static string FormatColorbarRange(double minValue, double maxValue, string unit)
    {
        if (!double.IsFinite(minValue) || !double.IsFinite(maxValue))
            return string.IsNullOrWhiteSpace(unit) ? NoDataLegendLabel : $"{unit}: {NoDataLegendLabel}";

        string fmt = Math.Max(Math.Abs(minValue), Math.Abs(maxValue)) < 0.05 ? "0.0000" : "0.00";
        string minStr = FormatSigned(minValue, fmt);
        string maxStr = FormatSigned(maxValue, fmt);
        return string.IsNullOrWhiteSpace(unit)
            ? $"{minStr} .. {maxStr}"
            : $"{unit}  {minStr} .. {maxStr}";
    }

    private static string FormatSigned(double value, string format)
    {
        if (Math.Abs(value) < 1e-12)
            return 0.0.ToString(format, CultureInfo.InvariantCulture);
        string prefix = value < 0.0 ? "\u2212" : "+";
        return prefix + Math.Abs(value).ToString(format, CultureInfo.InvariantCulture);
    }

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
