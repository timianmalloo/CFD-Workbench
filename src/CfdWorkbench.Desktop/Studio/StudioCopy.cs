using System.Globalization;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.CfdRun;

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
    public const string SliceHandlePrefix = "\u2194 Slice \u03B7";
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

    // A verdict's next action is staged, never run (US-8a)
    public const string VerdictActionStage = "Insert"; // COPY-1106
    public const string VerdictActionStageTip = "Puts the command in the command line. Press Enter to run it."; // COPY-1107
    public static string VerdictActionStageName(string command) => $"Put {command} in the command line"; // COPY-1108

    // What /solve confirm runs (DESIGN.md section 14, COPY-STU-SOLVE-*)
    public const string SolveAlreadyRunning = "A simulation is already running. Type /solve stop to cancel it first.";
    public const string SolveRunningElsewhere = "A simulation started in the Run area is still running. Stop it there, or wait for it to end.";
    public const string SolveStopping = "Stopping the simulation…";
    public const string SolveNothingToStop = "No simulation is running.";
    public const string SolveSeeRunArea = "The Run area shows why.";
    public const string SolveFoilChanged = "Another foil was opened while the setup was being confirmed. Nothing was started."; // COPY-1109

    public static string SolvePoint(StudioSolvePlan plan, int index)
    {
        var point = plan.Points[index];
        string at = string.Create(CultureInfo.InvariantCulture, $"{point.SpeedKnots:0.#} knots at {point.Op.AlphaDeg:0.0#}°");
        return plan.Points.Count == 1 ? at : string.Create(CultureInfo.InvariantCulture, $"Point {index + 1} of {plan.Points.Count}, {at}");
    }

    public static string SolveStarted(StudioSolvePlan plan, DateTime startedAt)
    {
        string points = string.Join("; ", Enumerable.Range(0, plan.Points.Count).Select(i => SolvePoint(plan, i)));
        string angle = plan.Points.Any(p => p.AngleFromLoad) ? " The lattice method found the angle that holds the load; the simulation's own lift will differ." : "";
        string finish = SolveTimeEstimate.Finish(startedAt, plan.Points.Count).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return $"Simulation started: {points}. Each point takes {SolveTimeEstimate.Words} on 16 processor cores, so expect it to finish about {finish}. " +
            $"Keep this foil open: if you close it, open another or close the app, the run stops and the point it is solving has no result. Type /solve stop to cancel.{angle} {plan.CheckedOn()}";
    }

    /// <summary>How a point ended. Coefficients are shown only for a converged run, with what the case leaves out.</summary>
    public static string SolveEnded(string label, CfdPipelineOutcome outcome)
    {
        if (!outcome.Run.IsSu2 && outcome.ConvergedLabel is { } converged && outcome.Run.ResidualSummary is { } sums)
            return string.Create(CultureInfo.InvariantCulture, $"{label}: lift coefficient {sums.ClWindowMean:0.0000}, drag coefficient {sums.CdWindowMean:0.00000}. {converged}. {RunCopy.WingCaseLabel}");
        string solved = outcome.Run.ResidualSummary is null ? "" : MeshCardCopy.Clause(outcome.Run);
        string why = MeshCards.WallFailure(outcome.Run) ?? CfdRunProjection.StateDisplay(outcome.Run) + solved + ".";
        return $"{label}: {why} There is no result to use.";
    }

    public static string ShownPoint(double knots, double alphaDeg, string runId, int others, bool experiment) =>
        string.Create(CultureInfo.InvariantCulture, $"Shown: {knots:0.#} knots at {alphaDeg:0.0#}°, run {runId[..Math.Min(8, runId.Length)]}.") // COPY-1118
        + (experiment ? " This point is an experiment above 25 knots." : "") // COPY-1120
        + (others > 0 ? string.Create(CultureInfo.InvariantCulture, $" {others} other point{(others == 1 ? "" : "s")} of this setup {(others == 1 ? "has a result" : "have results")} not shown.") : ""); // COPY-1119

    public static string SolvedPointChip(int index) => string.Create(CultureInfo.InvariantCulture, $"Point {index + 1}"); // COPY-1114
    public static string SolvedPointNoFlow(string label) => $"{label}: no flow to show."; // COPY-1115

    /// <summary>FR-170: a point of a reopened study with no flow on this computer keeps its place, named as a gap.</summary>
    public static string SolvedPointGapChip(int index) => string.Create(CultureInfo.InvariantCulture, $"Point {index + 1} · no flow"); // COPY-1722

    public static string HotspotStation(string station) => $"Station in the foil file: {station}"; // COPY-1116
    public static string HotspotStaged(string command) => $"In the command line: {command}. Press Enter to run it."; // COPY-1117

    public static string SolveCancelled(string label) => $"{label}: cancelled. There is no result.";
    public static string SolveFailed(string label, string reason) => $"{label}: the simulation did not finish. {reason}";
    public static string SolveFlowNotRead(string reason) => $"The flow pictures could not be read: {reason}";
    /// <summary>FR-171: the force result stands while its velocity sample failed; the console prints the same words.</summary>
    public static string SolveSampleFailed(string reason) =>
        $"Forces kept; the velocity sample failed: {reason} The force result above stands. To get the flow pictures, solve this point again."; // COPY-1723
    /// <summary><paramref name="offTheDesign"/>: the meshed shape is over 0.3 mm from the drawn one (FR-200); every point of a plan has the same wing.</summary>
    public static string SolveGate(bool met, bool offTheDesign = false) => met ? offTheDesign ? "Every point converged on the meshed shape, not the design. The mesh passed its checks." /* COPY-2074 */ : "Every point converged on a mesh that passed its checks." : "A point did not converge or its mesh did not pass.";
    public const string SolveGatePending = "The confirmed setup has not been solved yet.";
    public static string FlowGate(bool met) => met ? "Flow read from the converged run." : "No flow from a converged run.";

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
        timeoutSeconds <= 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Elapsed: {Math.Max(0.0, elapsedSeconds):0.0} s \u00B7 streaming live (no time limit) \u00B7 Esc or Cancel to stop")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"Elapsed: {Math.Max(0.0, elapsedSeconds):0.0} s / {timeoutSeconds} s timeout \u00B7 1 request in flight \u00B7 Esc or Cancel to abort");

    public static string FormatBusyLocalDetail(double elapsedSeconds) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Elapsed: {Math.Max(0.0, elapsedSeconds):0.0} s \u00B7 running local deterministic checks");

    public static string FormatTerminalStatusBusy(string phaseText, string? modelId, double elapsedSeconds, int? timeoutSeconds) =>
        modelId is not null && timeoutSeconds is > 0 and int tSec
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Waiting for {SanitizeModelDisplay(modelId)} ({Math.Max(0.0, elapsedSeconds):0.0} s / {tSec} s) \u2014 {phaseText}")
            : modelId is not null
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"Streaming from {SanitizeModelDisplay(modelId)} ({Math.Max(0.0, elapsedSeconds):0.0} s) \u2014 {phaseText}")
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

    // ---------------------------------------------------------------- W2-S S-b (items 16, 30)

    /// <summary>The action on an answered brief question's row that opens it again (UX-STU-3).</summary>
    public const string ReviseAction = "Revise"; // COPY-1345

    public const string ReviseReceipt = "The question is open again: answer it to revise the brief. Results from before read out of date."; // COPY-1346

    public const string ReviseSimReceipt = "The simulation setup question is open again: answer it to revise the setup. Results from before read out of date."; // COPY-1601

    /// <summary>A shown plot's heading in the Table view.</summary>
    public static string PlottedHead(string title, string xTitle, string yTitle) => $"{title}: {xTitle} and {yTitle}"; // COPY-1350

    /// <summary>The qualification column heading in Plotted values when any row carries notes.</summary>
    public const string PlottedNotesColumn = "Notes"; // COPY-2933

    public const string NoPlotShown = "No plot is shown, so there are no plotted values."; // COPY-1351

    /// <summary>The stream line of a revise: the answer being revised.</summary>
    public static string ReviseCommand(string answered) => "Revise: " + answered; // COPY-1352

    /// <summary>What the plotted values leave out (Ruling 350 A c; docs/notes/decision-studio-plotted-values-scope.md).</summary>
    public const string PlottedScope = "The live run curves (residuals, lift and drag by iteration) are not in this table."; // COPY-1357

    /// <summary>The side pane's chart selector (Ruling 350 B): one chart at a time.</summary>
    public const string SidePaneRunCurves = "Run curves"; // COPY-1358

    public const string SidePaneSpeedCurve = "Speed curve"; // COPY-1359

    public const string SidePanePressure = "Pressure at the slice"; // COPY-1360

    /// <summary>The speed curve's empty note: no sweep has drawn one yet.</summary>
    public const string SpeedCurveNone = "No speed curve yet. A sweep draws lift over drag by speed here: /solve sweep."; // COPY-1361

    // ---------------------------------------------------------------- Ruling 356 STU-EVAL: the first-thing inline eval gate

    /// <summary>The top status while a key is set and the model has not passed the guided evaluation.</summary>
    public const string EvalRequiredStatus = "Eval required"; // COPY-1500

    public const string EvalRequiredHeader = "EVALUATION REQUIRED BEFORE PLAIN-ENGLISH DESIGN"; // COPY-1501

    /// <summary>Why the evaluation is needed: the model has no evaluation run yet.</summary>
    public static string EvalRequiredUnevaluated(string model) =>
        $"The assistant model {model} has not been evaluated yet. Run the evaluation once here to unlock plain-English design turns. Slash commands work now."; // COPY-1502

    /// <summary>Why the evaluation is needed: the model passed only the older proposal suite.</summary>
    public static string EvalRequiredOlderSuite(string model) =>
        $"The assistant model {model} passed only the older proposal evaluation. Run the current evaluation here to unlock plain-English design turns. Slash commands work now."; // COPY-1503

    /// <summary>Why the evaluation is needed: the model's last run did not pass.</summary>
    public static string EvalRequiredFailed(string model) =>
        $"The assistant model {model} did not pass its last evaluation run. Run it again here, or change the model in settings. Slash commands work now."; // COPY-1504

    public const string EvalRunNow = "Run evals now"; // COPY-1505

    public const string EvalOpenSettings = "Open settings"; // COPY-1506

    public const string EvalContinueOffline = "Continue offline (slash commands)"; // COPY-1507

    public const string EvalRunningHeader = "RUNNING EVALUATION"; // COPY-1508

    /// <summary>The live case progress of an inline evaluation.</summary>
    public static string EvalCaseProgress(string model, int completed, int total) =>
        $"Evaluating {model}: case {completed} of {total}."; // COPY-1509

    public static string EvalPassedReceipt(string model) =>
        $"Evaluation passed for {model}. Plain-English design turns are unlocked."; // COPY-1510

    public static string EvalNotPassedReceipt(string model) =>
        $"Evaluation finished for {model} without a pass. Slash commands still work; settings list the cases that did not pass."; // COPY-1511

    public const string EvalCancelledReceipt = "Evaluation cancelled. Slash commands still work."; // COPY-1512

    public const string EvalNeedsKey = "Add an assistant key in settings before running the evaluation."; // COPY-1513

    // FR-164: the billable-evaluation disclosure shown before the first live request.
    public const string EvalConsentHeader = "CONFIRM LIVE EVALUATION · BILLED TO YOUR KEY"; // COPY-1700

    public static string EvalConsentDetail(
        string model, int cases, int samplesPerCase, int requests, int timeoutRetries, int rateLimitRetries, int usedToday, int cap) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Model {model}. The live evaluation sends {requests} requests ({cases} cases × {samplesPerCase} samples), billed to your API key. ") +
        string.Create(CultureInfo.InvariantCulture,
            $"A request that times out is retried up to {timeoutRetries} time; a rate-limited request up to {rateLimitRetries} times, so the total can be higher. ") +
        string.Create(CultureInfo.InvariantCulture,
            $"Today (UTC): {usedToday} / {cap} design requests used; the count resets at 00:00 UTC. The daily cap does not stop the evaluation. ") +
        "Nothing is sent until you choose Run live evals."; // COPY-1701

    public const string EvalRunLive = "Run live evals"; // COPY-1702

    public static string EvalConsentReceipt(string model) =>
        $"Review the cost of the live evaluation of {model}, then choose Run live evals. Nothing was sent."; // COPY-1703

    // FR-163: the run-bound outcome of an inline evaluation.
    public static string EvalPreparing(string model) => $"Preparing the evaluation of {model}…"; // COPY-1704

    public static string EvalModelChangedReceipt(string evaluated, string active) =>
        $"The evaluation of {evaluated} finished, but the active model is now {active}. {active} needs its own evaluation."; // COPY-1705

    public static string EvalTransportFailedReceipt(string model) =>
        $"The evaluation of {model} could not reach the model (timeout or connection). No case was judged a failure. Retry, or continue offline."; // COPY-1706

    public const string EvalRetry = "Retry evaluation"; // COPY-1707

    // FR-161: results made before a revised answer are out of date, said where the results are.
    public const string SetupStaleTitle = "Earlier setup · P3–P5 out of date"; // COPY-1719

    public static string SetupStaleNotice(bool simAnswerRevised, bool geometryCurrent) =>
        SetupStaleTitle + ". " +
        (simAnswerRevised ? "A simulation setup answer changed after these results. " : "A brief answer changed after these results. ") +
        (geometryCurrent
            ? "The wing geometry is unchanged, but the shown flow, table and checks answer the earlier setup. "
            : "The wing geometry has also changed since these results. ") +
        "Confirm the setup and run /solve; only a new matching run brings them up to date."; // COPY-1720

    // FR-162: the whole sweep is shown before Yes, not only its first point.
    public static string SweepConsentSummary(IReadOnlyList<double> knots, bool stopOnFail) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Sweep of {knots.Count} points, solved in this order: {string.Join(", ", knots.Select(k => k.ToString("0.#", CultureInfo.InvariantCulture)))} kn. ") +
        (stopOnFail
            ? "The sweep stops at the first point that does not converge. "
            : "A point that does not converge is recorded and the sweep goes on. ") +
        "Every point uses the other answers of this setup. Yes runs all of them; No discards the sweep."; // COPY-1718

    // FR-165: an assistant geometry proposal is reviewed before it changes the wing.
    public const string CadProposalHeader = "ASSISTANT PROPOSAL · GENERATED · NOT APPLIED"; // COPY-1708

    public static string CadProposalSummary(int revision, int changes, string operations) =>
        string.Create(CultureInfo.InvariantCulture,
            $"The assistant proposes {changes} change(s) to revision r{revision}: {operations}. Generated content can be wrong. Check the before and after values, then apply, correct or reject. Nothing has changed yet."); // COPY-1709

    public const string CadProposalNoRows = "No measured before/after rows were returned for this proposal."; // COPY-1710

    public const string CadProposalApply = "Apply proposal"; // COPY-1711
    public const string CadProposalCorrect = "Correct prompt"; // COPY-1712
    public const string CadProposalReject = "Reject"; // COPY-1713

    public const string CadProposalReadyReceipt = "Assistant proposal ready to review. Nothing changed yet."; // COPY-1714
    public const string CadProposalRejectedReceipt = "Rejected the assistant proposal. Nothing changed; your prompt is back in the editor."; // COPY-1715
    public const string CadProposalCorrectReceipt = "Proposal set aside. Edit your prompt and send it again. Nothing changed."; // COPY-1716

    public const string CadProposalStaleBase =
        "The wing changed after this proposal was made, so it was not applied. Send the prompt again to get a proposal for the current revision."; // COPY-1717

    public const string EvalCancel = "Cancel evaluation"; // COPY-1514

    public const string EvalContinueOfflineReceipt =
        "Continuing offline. Slash commands work; plain-English turns stay locked until the evaluation passes."; // COPY-1515

    public const string EvalSlashSummary = "Run the assistant evaluation here to unlock plain-English design turns"; // COPY-1516

    // ---------------------------------------------------------------- Ruling 356 STU-SPLIT / STU-STREAM

    public const string SplitterName = "Resize the prompt and viewer panes. Double-click to reset."; // COPY-1517

    public const string WidePrompt = "Wide prompt"; // COPY-1518

    public const string SidePaneHide = "Hide side pane"; // COPY-1519

    public const string SidePaneShow = "Show side pane"; // COPY-1520

    public const string PromptLayoutInlineLabel = "Inline"; // COPY-1521

    public const string PromptLayoutDockedLabel = "Docked"; // COPY-1522

    public const string PromptLayoutToggleName = "Switch the prompt between inline and docked"; // COPY-1523

    public static string LayoutReceipt(string layout) => $"Prompt layout: {layout}."; // COPY-1524

    public const string LayoutUsage = "Use /layout inline or /layout docked."; // COPY-1525

    public const string LayoutSlashSummary = "Show the prompt inline at the end of the stream, or docked at the bottom"; // COPY-1526

    public const string DockedSplitterName = "Resize the docked prompt. Double-click to fit it to its text."; // COPY-1527

    /// <summary>FR-166: the one keyboard contract both splitters share.</summary>
    public const string SplitterKeysHelp = "Arrow keys resize. Home resets."; // COPY-1721

    // ---------------------------------------------------------------- Rulings 356 & 357 SEAM-WING-01: Studio /wing workflow

    public const string WingSlashSummary =
        "Compile a multi-section wing brief, strategize archetypes, run goal-seek, or promote a candidate"; // COPY-1570

    public const string WingBriefSlashSummary =
        "Compile an operating-envelope brief for multi-section wing design"; // COPY-1571

    public const string WingStrategizeSlashSummary =
        "Synthesize distinct multi-section wing archetypes from the active brief"; // COPY-1572

    public const string WingCouncilSlashSummary =
        "Run a multi-model design council with low-order screening over the active brief";

    public const string WingCouncilStopSlashSummary =
        "Stop an active design council run and keep completed results";

    public const string WingGoalSeekSlashSummary =
        "Run multi-fidelity Tier-2 Pareto screening across strategy archetypes"; // COPY-1573

    public const string WingPromoteSlashSummary =
        "Verify and load a wing candidate into the active design as one undo step"; // COPY-1574

    public const string WingHelpSlashSummary =
        "Show /wing subcommands and workflow steps"; // COPY-1575

    public const string WingHelpText =
        "Wing workflow commands:\n" +
        "  /wing brief [flags or plain brief]  Compile an operating-envelope brief.\n" +
        "  /wing strategize [--candidates 2..4] [--stations 3|4] [--seed <n>]  Synthesize multi-section archetypes.\n" +
        "  /wing council [--seed <n>]  Propose and cross-check designs across 2 to 4 evaluated models using low-order screening (not 3D CFD).\n" +
        "  /wing council stop  Stop an active council run and keep completed results.\n" +
        "  /wing goal-seek [--budget <n>|--max-evals <n>]  Run Tier-2 local Pareto screening.\n" +
        "  /wing promote <slug>  Verify candidate geometry and load it as one undo step."; // COPY-1576

    public const string WingNoBriefYet =
        "Compile a wing brief first with /wing brief before running /wing strategize."; // COPY-1577

    /// <summary>A brief was compiled, and newer words ended it.</summary>
    public static string WingBriefIsOlder(string command) => $"Your words changed since the last brief. Run /wing brief, then {command}."; // COPY-1577
    public const string WingNoStrategyYet =
        "Run /wing brief and /wing strategize before running /wing goal-seek."; // COPY-1578

    public const string WingNoCandidatesYet =
        "Run /wing goal-seek before promoting a candidate with /wing promote <slug>."; // COPY-1579

    public static string WingCandidateNotFound(string slug, IReadOnlyList<string> available) =>
        available.Count > 0
            ? $"Candidate '{slug}' was not found in the active goal-seek results. Available slugs: {string.Join(", ", available)}."
            : $"Candidate '{slug}' was not found in the active goal-seek results."; // COPY-1580

    public const string WingBusyStrategizeHeader = "SYNTHESIZING MULTI-SECTION WING STRATEGY"; // COPY-1581

    public const string WingBusyStrategizePhase =
        "Evaluating local section envelopes and synthesizing wing archetypes\u2026"; // COPY-1582

    public const string WingBusyGoalSeekHeader = "RUNNING MULTI-FIDELITY WING GOAL-SEEK"; // COPY-1583

    public static string WingBusyGoalSeekPhase(int count) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Measuring {count} recipe(s) at the speeds of your brief\u2026"); // COPY-1584

    public static string WingCancelledReceipt(string step) =>
        $"Cancelled /wing {step}. Active wing geometry is unchanged."; // COPY-1585

    public const string WingTier2Disclosure =
        "Disclosure: Tier-2 local lattice, strip, panel, and screening proxy estimates only \u2014 not a 3D CFD solution and never a structural sign-off."; // COPY-1586

    public const string WingStrategyDisclosure =
        "Offline deterministic Tier-1 archetype synthesis over local section envelopes; run /wing goal-seek for Tier-2 screening."; // COPY-1587

    public const string WingPromoteChunkRefused =
        "Promotion refused: candidate source chunks could not be decoded. Active wing is unchanged."; // COPY-1588

    public const string WingPromoteDigestRefused =
        "Promotion refused: candidate source digest mismatch detected. Active wing is unchanged."; // COPY-1589

    public const string WingPromoteGeometryRefused =
        "Promotion refused: candidate source failed geometry checks. Active wing is unchanged."; // COPY-1590

    public const string WingPromoteSurfaceHashRefused =
        "Promotion refused: candidate surface digest mismatch detected. Active wing is unchanged."; // COPY-1591

    public const string WingPromoteNoController =
        "No active workbench session is available for promotion."; // COPY-1592

    /// <summary>COPY-2661: the wing table's state line while the open wing is one that was taken from it.</summary>
    public static string WingTableTaken(string slug) => $"{slug} is your open wing now. Rerun screening before you promote another.";

    public static string WingPromoteAlreadyActive(string slug) =>
        $"Candidate '{slug}' matches the active wing geometry; no new revision was needed."; // COPY-1593

    public static string WingPromoteSucceeded(string slug, int revOrdinal, string shortHash, bool canUndo) =>
        canUndo
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Promoted '{slug}' as revision r{revOrdinal} ({shortHash}). Use /undo or Ctrl+Z to restore the prior wing in one step.")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"Promoted '{slug}' as revision r{revOrdinal} ({shortHash})."); // COPY-1594

    public static string WingBriefRefused(string reason) =>
        $"Could not compile wing brief: {reason}"; // COPY-1595

    /// <summary>A brief by flags stops at an earlier text that was refused, because a default would stand in for its values.</summary>
    public static string WingBriefEarlierRefused(string reason) =>
        $"Your earlier brief was refused and none was accepted since: {reason} Type a new brief, or state load, speeds, span and area as flags."; // COPY-2158
    public const string WingBriefBoundsReason = "Check discipline, load, span, area, and speed bounds.";

    // CN r4, step 0: what became of each stated value of a brief.
    /// <summary>Every value of the brief in the words of the person, beside what was read. The person sees it before anything is screened.</summary>
    public static string WingBriefStated(string words, string outcome) => $"Stated \"{words}\": {outcome}"; // COPY-2134
    public static string WingBriefRead(string reading) => $"read as {reading}."; // COPY-2135
    public const string WingBriefPlanOutside = " That is outside what you state."; // COPY-2464
    public static string WingBriefPlanned(string value) => $" The recipe plans {value}."; // COPY-2136
    public const string WingBriefNotPartOfRecipe = " The recipe does not use it."; // COPY-2137
    public static string WingBriefKeptValues(string values) => $"Kept from your earlier words or answers: {values}."; // COPY-2320
    public static string WingBriefAssumed(string what, string used) => $"No {what} in your words: {used} assumed."; // COPY-2321
    public const string WingBriefKept = " Kept from your earlier words."; // COPY-2138
    public static string WingBriefReplacedBy(string flag) => $" Replaced by your {flag}."; // COPY-2138
    public const string WingBriefUpperLoad = " The recipe counts it in full."; // COPY-2139
    public static string WingBriefNotUsed(string cause, string? example) => $"not used: {cause}." + (example is null ? "" : $" Type for example \"{example}\"."); // COPY-2145
    public static string WingBriefUnknownWord(string? word) => word is null ? "Workbench cannot tell what the words do to the value" : $"Workbench does not know what \"{word}\" does to the value"; // COPY-2146
    public static string WingBriefTurnedAway(string? word) => word is null ? "your words turn it away" : $"your word \"{word}\" turns it away"; // COPY-2157
    public const string WingBriefIsWind = "it is a wind or a current, no speed of the foil"; // COPY-2147
    public const string WingBriefNoQuantity = "the words do not say what it measures"; // COPY-2148
    public const string WingBriefNoUnit = "it has no unit"; // COPY-2149
    public const string WingBriefOtherValue = "your words take it back, or give another value for the same quantity"; // COPY-2467
    public const string WingBriefTwoValues = "there is more than one value for it, and Workbench does not choose"; // COPY-2151
    public const string WingBriefConflict = "the words beside it can be read in more than one way"; // COPY-2152
    public const string WingBriefUpperRadius = "only a least radius is measured"; // COPY-2153
    public const string WingBriefRangeEnd = "only the lower end is measured"; // COPY-2154
    public static string WingBriefOfThing(string thing) => $"it is read as a value of the {thing}"; // COPY-2322
    public static string WingBriefOutlineUsed(IEnumerable<string> words, string replaced) => $"Used, in the outline of the wing Sheared Ellipse Carve: {string.Join("; ", words)}. It is a sheared ellipse: the trailing edge is near straight, and the leading edge sweeps back in a curve. Among three wings it takes the place of the recipe {replaced}."; // COPY-2469
    public static string WingBriefWishes(IEnumerable<string> words) => $"In words, for the council. The recipe does not use them: {string.Join("; ", words)}."; // COPY-2324
    public static string WingBriefGoal(bool met) => met ? " A goal, not a limit." : " A goal, not a limit. The recipe does not meet it."; // COPY-2325
    public const string WingBriefNotation = "its comma, its blank or its fraction can be read in two ways"; // COPY-2327
    public const string WingBriefOutOfRange = "no foil has this value"; // COPY-2328
    public static string WingBriefNoDiscipline(string assumed) => $"Your words name no discipline that Workbench knows: {assumed} assumed."; // COPY-2329
    public static string WingBriefNoStyle(string assumed) => $"Wing foiling without a style: {assumed} assumed."; // COPY-2330
    public const string WingBriefEachWing = " Each recipe wing shows its own."; // COPY-2333
    public static string WingSpeedNotMet(string speed, double needed, double given) => string.Create(CultureInfo.InvariantCulture, $"Your {speed} is not met: it needs a lift coefficient of {needed:0.00}, and this wing gives {given:0.00} at 10 degrees."); // COPY-2334
    public static string WingSteadyFrom(string speed) => $"The lift method trims this wing from {speed}, at 10 degrees. Stall is not modelled; the real lowest speed may be higher."; // COPY-2335
    public static string WingNoDragAt(string speed) => $"No drag at {speed}: the wing passes Reynolds 1,000,000 there, where the checked section data ends."; // COPY-2336
    public static string WingDragNotAssessed(string speed) => $"Drag at {speed} is not assessed: part of the wing is beyond the lift method at this speed."; // COPY-2349
    public static string WingDragOver(string low, string high, string speeds, string missing, bool several = false) => $"Mean drag {low} or {high} over {speeds}. {missing} {(several ? "are" : "is")} not in it. Compare wings over the same speeds only."; // COPY-2345
    public static string WingPressureScreen(string speed, double margin, string station) => string.Create(CultureInfo.InvariantCulture, $"Pressure screen at {speed}: margin {margin:0.00} at {station}, with the wing at 10 degrees, beyond the lift method. A screen, not a prediction."); // COPY-2347
    public static string WingSmallestMargin(string margin, string speed, string station, string angle) => $"Smallest pressure margin {margin}, at {speed}, at {station}, with the section at {angle} degrees. A screen, not a prediction."; // COPY-2450
    public static string WingScreenScope(string depth) => $"Pressure screens on this card: smooth wing, steady straight flight, deep-water pressures at {depth} m; no roughness, gust, turn or tip vortex."; // COPY-2456
    public static string WingSizesConflict(string span, string area, string gives, string asked) => $"Span {span} and area {area} give an aspect ratio of {gives}, not {asked}. Which of the three may give way?"; // COPY-2458
    public static string WingPromoteAlthough(string speeds) => $"Promote, although {speeds} is not met"; // COPY-2451
    public static string WingCorners(string leading, string trailing) => leading == trailing ? $"Tip corners rounded by {leading} mm." : $"Tip corners rounded by {leading} mm at the leading edge and {trailing} mm at the trailing edge."; // COPY-2452
    public static string WingWishNotUsed(string words) => $" \"{words}\" is not used by the recipe yet."; // COPY-2453
    public const string WingOrder = "The order of these wings takes their drag and a pressure screen."; // COPY-2455
    public static string WingPromotedAlthough(string speeds) => $" {speeds} is not met."; // COPY-2454
    public static string WingOutside(string size, string stated) => $"Outside your constraints: {size}, you asked for {stated}. No size of this outline holds every value that you state."; // COPY-2346
    public static string WingGaveWay(string size, string stated, string actual) => $"Gave way: {size} is {actual}, not {stated}. No size of this outline holds every value that you state."; // COPY-2337
    public static string WingPromoteUnmet(string speeds) => $"This wing does not fly at {speeds}, which you state. It is offered for review and is not promoted by this command."; // COPY-2338
    public const string WingPromoteOutside = "It is shown for review and is not promoted."; // COPY-2348
    public const string WingAllUnmet = "Next step: no wing flies at every speed that you state. Read the lines above, then change a speed, the area or the load."; // COPY-2339
    public const string WingTipStaysSharp = "Gave way: the rounded tip. The edges of this outline leave no room for it."; // COPY-2344
    public static string WingBriefQuoted(IEnumerable<string> words) => $"Quoted, not used as a wish, and not sent to any model: {string.Join("; ", words.Select(w => "\"" + First(w) + "\""))}."; // COPY-2340
    private static string First(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 12 } many ? string.Join(' ', many.Take(12)) + " …" : words;
    public static string WingBriefSlip(string typed, string read) => $" Workbench took \"{typed}\" for \"{read}\"."; // COPY-2341
    public const string WingRecipesMeasured = "Each wing is a recipe for your brief, measured. Workbench did not search for a better one."; // COPY-2465
    public const string WingGridUncertainty = "On fifteen recipes the drag moved by up to 3 % when the lattice had twice the strips. That is what was seen, and no ceiling."; // COPY-2466
    public const string WingEarlierOrder = "Ordered by the earlier rule"; // COPY-2478
    public static string WingTipLine(WingTipStrips tips) => string.Create(CultureInfo.InvariantCulture, $"Drag computed, tip strips not judged: {tips.Count} strips, {100 * tips.SpanShare:0.0} % of the span and {100 * tips.AreaShare:0.0} % of the area, are swept past 30 degrees. They hold up to {100 * tips.ProfileDragShare:0.0} % of the profile drag. Their lift and drag are in the totals as computed. A difference smaller than their drag decides nothing."); // COPY-2470
    public const string WingNotOrdered = "Not ranked"; // COPY-2471
    public const string WingTipNotJudged = "its tip strips are not judged"; // COPY-2472
    public static string WingPromoteTip = $"Promote, although {WingTipNotJudged}"; // COPY-2472
    public static string WingPromoteTipTyped = $"The drag of this wing is computed, and {WingTipNotJudged}. The button of its card promotes it; this command does not."; // COPY-2473
    public static string WingFlatEnd(double mm) => string.Create(CultureInfo.InvariantCulture, $" before its corners are rounded, which leave a flat end of {mm:0.0} mm"); // COPY-2640
    public static string WingNoDragBelow(string speed, double spanShare) => string.Create(CultureInfo.InvariantCulture, $"No drag at {speed}: the outer {100 * spanShare:0.#} % of the half span is below Reynolds 50,000 there, where the checked section data begins."); // COPY-2641
    public static string WingSlowTipLift(string speed) => $"At {speed} the lift method counts the tip's lift in full. Below Reynolds 50,000 a real tip may lift less and stall early."; // COPY-2642
    public static string WingNoPlace(string speed) => $"Not ranked: no drag at {speed}, the lowest speed you state."; // COPY-2643
    public static string WingLowestNotAssessed(WingSlowTip tip) => $"The lowest speed is not assessed: {tip.WhyNotAssessed}."; // COPY-2644
    public static string WingBriefGullUsed(IEnumerable<string> words) => string.Create(CultureInfo.InvariantCulture, $"Used, in the arch of the wings with drooped tips: {string.Join("; ", words)}. The leading edge rises to {100 * WingArch.GullCrest:0.#} % of the half span above the root, and the tips stand {100 * WingArch.GullTipDrop:0.#} % below it. These heights are Workbench's own choice and can change. Ventilation is not computed."); // COPY-2461
    public const string WingBriefGullHeight = "used: the gull rises to this share of the half span, measured at the leading edge. Each wing names its height in millimetres."; // COPY-2658
    public static string WingBriefOtherGullHeight => string.Create(CultureInfo.InvariantCulture, $"not used: Workbench draws one gull, which rises to {100 * WingArch.GullCrest:0.#} % of the half span at the leading edge. Another height cannot be set yet."); // COPY-2659
    public static string WingTwoAreas(double projectedCm2, double surfaceCm2) => string.Create(CultureInfo.InvariantCulture, $"The area of {projectedCm2:0} cm² is the projected one, as you state it. The surface along the arch is {surfaceCm2:0} cm²."); // COPY-2475
    public const string StiffnessArch = "Straight-beam estimate: the curve of the arch is not in it; this wing bends more."; // COPY-2476
    public static string StiffnessNotAssessed = string.Create(CultureInfo.InvariantCulture, $"Not assessed: the arch is steeper than {WingArch.BeamMostDeg:0} degrees, where Workbench stops its straight-beam estimate. The limit is its own and no standard."); // COPY-2477
    public static string WingTrailingEdgeAsked(double mm) => string.Create(CultureInfo.InvariantCulture, $"Trailing edge: at least {mm:0.00} mm is asked for; the drawing is sharp."); // COPY-2462
    public static string WingThinTip(double mm) => string.Create(CultureInfo.InvariantCulture, $"Tip end {mm:0.00} mm thick, under 0.8 mm (practitioner assumption, not sourced). Finish by hand. The trailing edge is drawn sharp."); // COPY-2463
    public static string WingBriefRoundedUsed(IEnumerable<string> words) => $"Used, in the corners of the tip: {string.Join("; ", words)}. Each wing names its radii."; // COPY-2645
    public const string WingRollDamping = "The roll damping below is a strip estimate from the plan alone; it is the same for a flat wing."; // COPY-2646
    public const string WingDroopRoll = "Drooped tips act in sideslip: the wing levels itself less, which riders feel as looser roll. Workbench does not size that effect."; // COPY-2647
    public static string WingBriefThreeSections(string root, string middle, string tip) => $"used: each wing has three sections. The first wing has {root} at the root, {middle} at 55 % of the half span and {tip} at the tip. They are not optimized for your goals."; // COPY-2648
    public const string WingBriefNoEppler = "The sections of the recipes are Workbench's own. None is an Eppler section or made from one."; // COPY-2649
    public const string WingYourWords = "Your words chose this shape."; // COPY-2650
    public const string WingWhyNotRanked = "Not ranked: the drag of its very tip cannot be judged."; // COPY-2651
    public static string WingRunBeside(string chosen, string first) => $"Your words chose {chosen}, and it is not the first of the order, so nothing is promoted for you. The button on its card takes it; /wing promote {first} takes the first."; // COPY-2652
    public const string WingBriefQuoteOpen = "A quotation mark is never closed, so the rest of its line is left out. Close it, or take it out."; // COPY-2459
    public const string WingBriefSameValue = "it is the same value in another unit"; // COPY-2342
    public const string WingBriefTolerance = "it is a tolerance; only the value before it is read"; // COPY-2343
    public const string WingBriefSizesWait = " Workbench checks your sizes against each other when this one is clear."; // COPY-2326
    public const string WingBriefReadBack = "What Workbench read:"; // COPY-2323
    public const string WingBriefOtherThing = "Workbench does not measure it"; // COPY-2155
    public const string WingBriefUnitFilled = " You typed no unit. No other unit gives a possible size."; // COPY-2156
    public const string WingBriefSpeedAdded = "added by Workbench"; // COPY-2140
    public static string WingBriefDragNotAssessedRoot(string speed) =>
        $"drag not assessed above {speed} in this water: the root passes Reynolds 1,000,000, where the checked section data ends. A limit of the data, not of the wing"; // COPY-2141
    public const string WingBriefDragNotAssessedTip = "drag not assessed: the Reynolds number of the tip is under the checked range (50,000 to 1,000,000)"; // COPY-2142
    public const string WingBriefPointInside = "inside the checked range"; // COPY-2143
    public const string WingBriefHighLift = "The lowest speed needs a lift coefficient above 0.82. A larger area or a higher first speed lowers it."; // COPY-2144

    /// <summary>The setup reads decimal notation. Keep the precision of the brief even for values normally printed with an exponent.</summary>
    public static string WingTemperature(WaterRecord water) => WaterTemperatureText.Of(new FoilReqQty(water.TemperatureC, "C"));

    /// <summary>The water a wing brief is computed in, and which of its two values the brief states.</summary>
    public static string WingBriefWater(WaterRecord water, bool kindStated, bool temperatureStated)
    {
        static string Source(bool stated) => stated ? "stated" : "default";
        return string.Create(CultureInfo.InvariantCulture,
            $"{(water.SalinityGPerKg > 0 ? "Salt" : "Fresh")} water ({Source(kindStated)}), {WingTemperature(water)} ({Source(temperatureStated)})"); // COPY-1940
    }

    public static string WingWaterOutsideTable(FoilReqQty stated) =>
        $"Water at {WaterTemperatureText.Of(stated)} is outside the ITTC table (0 to 50 °C). State a temperature in that range."; // COPY-1941

    /// <summary>The one question that a brief can leave open (Ruling 426 D2). Nothing is computed before its answer.</summary>
    public static string WingWaterQuestion(string written, double defaultC) =>
        $"Which water temperature? \"{written}\" is not one value that Workbench understands. Type one number with its unit, for example \"22 °C\", or take the default of {defaultC:0.##} °C."; // COPY-1944
    public static string WingWaterDefault(double defaultC) => $"Use {defaultC:0.##} °C"; // COPY-2331
    public const string WingWaterNotUsed = "it is not one value that Workbench understands"; // COPY-2332

    /// <summary>The water of an optimization study, beside the water its Studio screen uses: the screen's command carries no water.</summary>
    public static string TradeoffWater(WaterRecord? study) => (study is null
        ? "The water of this study is not recorded." // COPY-1943
        : string.Create(CultureInfo.InvariantCulture, $"This study is in {(study.SalinityGPerKg > 0 ? "salt" : "fresh")} water at {study.TemperatureC:0.##} °C.")) // COPY-1942
        + " The Studio screen uses the water of the Studio brief.";

    public static string WingExecutionRefused(string step, string reason) =>
        $"Could not complete /wing {step}: {reason}"; // COPY-1596

    public const string WingGoalSeekNoFeasible =
        "No candidate passed all Tier-2 screening guards within this budget; adjust brief targets or increase --budget."; // COPY-1597

    public const string WingPromoteGenericRefused =
        "Promotion refused: candidate could not be applied. Active wing is unchanged."; // COPY-1598

    public static string WingPromoteNextHint(string slug) =>
        $"Next step: run /wing promote {slug} to load this candidate into the active design."; // COPY-1599

    // ---------------------------------------------------------------- Wave 4 Multi-Model Rigor Council (COPY-1780..1823)

    public const string CouncilPickLabel = "Council pick"; // COPY-1780
    public const string CouncilRunnerUpLabel = "Runner-up"; // COPY-1781
    public const string CouncilGeometryCheckedChip = "Geometry checked"; // COPY-1782
    public const string CouncilRuledOutLabel = "Ruled out"; // COPY-1783
    public const string CouncilNotDecidedLabel = "Not decided"; // COPY-1920
    public const string CouncilNotDecidedReason = "The council did not decide on this wing, so it cannot be promoted."; // COPY-1921
    private const string WingOwnShape = "/wing strategize --structured-only and then /wing goal-seek give you your shape, without a model.";
    public static string CouncilLacksShape(string shape) => $"{CouncilDesignReview.ShapeNotHeldLine(shape)} {WingOwnShape}"; // COPY-2656
    public static string CouncilPickHasAnotherShape(string shape) => $"Nothing is promoted for you: your words ask for {shape}, and this council cannot draw it yet. The button on its card takes the council's pick, which has another shape. {WingOwnShape}"; // COPY-2657
    public const string CouncilNoWingPromoted = "No wing was promoted: the council named no pick."; // COPY-1922
    public const string CouncilNothingOffered = "The council offered no wing to promote. Review the measured gaps, or run it again."; // COPY-1923
    public const string CouncilConsentHeader = "DESIGN COUNCIL \u00B7 BILLED TO YOUR KEYS"; // COPY-1784

    public static string CouncilConsentBody(int packetBytes, int providerCount, int maxCalls, int maxRequests, int maxOutputTokens) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Sends one shared design packet of {packetBytes:N0} bytes to {providerCount} providers. Later stages also send the designs, findings and results of earlier stages, so their requests are larger. The app sets no size limit. Up to {maxCalls} model calls; up to {maxRequests} requests if each call is retried once. Each request allows up to {maxOutputTokens:N0} output tokens. Nothing is sent until you choose Send council run."); // COPY-1785

    public const string CouncilConsentSendButton = "Send council run"; // COPY-1786
    public const string CouncilConsentCancelButton = "Not now"; // COPY-1787

    public static string CouncilStageName(int stageNumber) => stageNumber switch
    {
        1 => "Proposing designs",
        2 => "Combining designs",
        3 => "Cross-checking designs",
        4 => "Deciding",
        _ => "Proposing designs"
    };

    public static string CouncilStageProgressLine(int stageNumber, string stageLabel, IReadOnlyList<string> seatStatuses) =>
        seatStatuses.Count > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"Stage {stageNumber} of 4 \u00B7 {stageLabel} \u00B7 {string.Join(" \u00B7 ", seatStatuses)}")
            : string.Create(CultureInfo.InvariantCulture, $"Stage {stageNumber} of 4 \u00B7 {stageLabel}"); // COPY-1788

    public const string CouncilBusyHeader = "RUNNING DESIGN COUNCIL"; // COPY-1789
    public const string CouncilDegradedBadge = "2-model council (1 seat unavailable)"; // COPY-1790

    public static string CouncilFallbackSingleModel(string provider, string model) =>
        $"Only one evaluated model was available, so {provider} {model} designed alone. There is no council result."; // COPY-1791

    public const string CouncilFallbackOffline =
        "No evaluated model was available, so the offline design rules made these candidates. Nothing more was sent."; // COPY-1792

    public const string CouncilSeatUnevaluated =
        "Unevaluated on this model \u2014 run its evaluation to add it to the council"; // COPY-1793

    public const string CouncilAllVetoedNotice =
        "Every candidate has a blocking issue, so there is no council pick. The offline baseline is shown for comparison."; // COPY-1795

    public static string CouncilCancelledNotice(int stageReached) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Council run stopped at stage {Math.Clamp(stageReached, 1, 4)}. Completed results are kept and nothing more was sent. A request that was already sent may still be billed."); // COPY-1796

    public const string CouncilBlockingIssueLabel = "Blocking issue"; // COPY-1797
    public const string CouncilUncitedFindingLabel = "Uncited \u2014 no result row backs this finding"; // COPY-1798
    public const string CouncilCoiDismissalRefused =
        "The coordinator's dismissal of a blocking issue on its own design was not accepted: no recomputed result clears it."; // COPY-1799
    public const string CouncilDebateProvenanceHeading = "Council debate provenance"; // COPY-1800

    public static string CouncilAttributionLine(string designer, string reviewer) =>
        $"Designed by {designer} \u00B7 reviewed by {reviewer}"; // COPY-1801

    public const string CouncilLowOrderCaveat =
        "Low-order screening only \u2014 run /solve to check this wing in 3D"; // COPY-1802

    public static string CouncilDailyCapReached(string provider, int used, int cap, int need) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{provider} has used {used} of {cap} requests today (UTC); a council seat needs up to {need}. The count resets at 00:00 UTC."); // COPY-1803

    public static string CouncilStageRefused(string provider, int stage, string reason) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{provider}'s reply at stage {stage} did not pass the checks: {reason}. Its design was set aside."); // COPY-1813

    public static string CouncilStandInCoordinator(string failedProvider, string standInProvider) =>
        $"{failedProvider} stopped answering, so the coordinator role moved to {standInProvider}."; // COPY-1814

    public static string CouncilPromptOversize(int stage) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Stage {stage} was not sent because its prompt would have been cut short. Completed results are kept."); // COPY-1815

    public const string CouncilStalePacket =
        "The design packet changed after you approved it, so nothing more was sent. Start the council again."; // COPY-1816

    public const string CouncilPromoteTamperRefused =
        "This candidate's stored shape does not match its record, so it was not promoted. Nothing changed."; // COPY-1817

    public const string CouncilLeanRunNote =
        "One design was ahead on every screened result, so the combining stage was skipped."; // COPY-1818

    public const string CouncilShowPacketButton = "Show packet"; // COPY-1819

    public const string CouncilNoKeysNotice =
        "The design council needs keys for two providers. Configure keys, or run /wing strategize to design offline."; // COPY-1820

    public const string CouncilOneKeyNotice =
        "One provider is set up. /wing strategize uses it alone; the council needs a second provider."; // COPY-1821

    public const string CouncilOfflineBaselineLabel = "Offline baseline"; // COPY-1822

    public const string CouncilConsentMismatch =
        "A request did not match what you approved, so it was not sent. Start the council again."; // COPY-1823

    public const string CouncilStaleHeader = "Out of date \u2014 wing changed";
    public const string CouncilPreparingPacket = "Preparing council packet\u2026";
    public const string DesignerTextNeedsCouncil =
        "Your written request needs a design review by two ready models. Nothing was sent and nothing was applied. " +
        "To screen the numbers of this brief without your words, choose structured numbers only."; // COPY-2127

    public const string StructuredOnlyLabel = "Use structured numbers only"; // COPY-2128

    public const string CouncilConsentReadyReceipt =
        "Review the design council terms above, then choose Send council run. Nothing was sent.";
    public const string CouncilConsentDeclinedReceipt =
        "Design council declined. Nothing was sent.";
    public const string CouncilConsentClosedReceipt =
        "Design council closed, because your words changed. Nothing was sent. Run /wing brief, then /wing council."; // COPY-2159
    public const string CouncilNothingToStop = "No design council run is active.";
    public const string CouncilStoppingReceipt = "Stopping the design council run and keeping completed results\u2026";
    public const string CouncilNoBriefYet =
        "Compile a wing brief first with /wing brief before running /wing council.";
    public const string CouncilEngineUnavailable =
        "The design council engine is not available here. Run /wing strategize to design offline.";
    public const string CouncilAutoApproveSessionLabel =
        "Auto-approve council runs for this session";
    public const string CouncilAutoApproveSessionNotice =
        "Session auto-approve active \u2014 starting design council run automatically (Esc or Cancel to stop).";

    public static string CouncilSkipSeatButton(string providerName) =>
        $"Skip {providerName}";

    public static string CouncilSeatSkippedNotice(string providerName) =>
        $"Skipped {providerName}; continuing with the remaining council seats.";

    /// <summary>FR-196: how the Live GPU speed offered as an answer misses the brief.</summary>
    public static string BelowBriefSpeed(double minimumKnots) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $" \u00B7 below your {minimumKnots:0.#} kn minimum"); // COPY-1900

    public static string AboveBriefSpeed(double maximumKnots) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $" \u00B7 above your {maximumKnots:0.#} kn maximum"); // COPY-1901

    // FR-205: a candidate that failed its checks is shown, never opened.
    public const string WingNoCandidateToShow = "No checked candidate to show. A local seed can be put in the command line instead."; // COPY-1902
    public const string WingStageSeedLabel = "Put a local seed in the command line"; // COPY-1903

    public static string WingShownForReview(string slug, string reason) =>
        $"Shown for review only: {slug}. {reason} Your wing is unchanged; the next command shows it again."; // COPY-1904

    public const string OpenSolverSetupLabel = "Open Solver setup"; // COPY-1905
    public const string OpenSolverSetupTip = "Check this computer for a solver, or set one up"; // COPY-1918

    public const string SolveIn3DLabel = "Solve in 3D (OpenFOAM)"; // COPY-1910
    public const string SolveIn3DTip = "Set up a 3D simulation of this wing (/solve). Nothing runs until you confirm it."; // COPY-1911

    public const string NotRecorded = "not recorded"; // COPY-1912

    public const string YPlusPending = "y+ max pending"; // COPY-1913

    public const string LocalSweepLabel = "Run local polar sweep \u2192"; // COPY-1919

    // ---------------------------------------------------------------- FR-359: paid work at a close, and council runs that the project keeps

    public const string StopPaidRequestsTitle = "Paid model requests are running"; // COPY-2935
    public static string StopPaidRequestsBody(string runsAndCost) =>
        $"{runsAndCost} If you stop now, no new request is sent. A request that is already sent may still be billed. What came back until now stays in this project, and you can save it."; // COPY-2936
    public const string StopPaidRequestsButton = "Stop requests"; // COPY-2937
    public const string KeepPaidRequestsRunningButton = "Keep it running"; // COPY-2938
    public const string StoppingPaidRequestsStatus = "Stopping the model requests. What came back is kept\u2026"; // COPY-2939
    public const string UntitledProjectTitle = "Untitled project"; // COPY-2940
    public const string UnsavedProjectTitle = "Unsaved project changes"; // COPY-2941
    public const string UnsavedProjectBody = "Save this project before closing or opening another file?"; // COPY-2942

    /// <summary>COPY-2943.</summary>
    public static string PaidWorkRuns(PaidWork work)
    {
        string model = $"{AssistantCopy.ProviderDisplayName(work.Provider)} ({work.ModelId})";
        return work.Kind switch
        {
            PaidWorkKind.Council => $"The design council is running with {work.Models} {(work.Models == 1 ? "model" : "models")}.",
            PaidWorkKind.Evaluation => $"A live evaluation of {model} is running.",
            _ => $"A request to {model} is running."
        };
    }

    /// <summary>COPY-2944. What has no reported usage yet is a most, and a model without a price is named as such.</summary>
    public static string PaidWorkCost(PaidCost cost)
    {
        if (cost.Sent == 0) return "No request was sent yet.";
        string sent = string.Create(CultureInfo.InvariantCulture, $"Cost so far, for {cost.Sent} {(cost.Sent == 1 ? "request" : "requests")} sent: ");
        string open = cost.Open > 0 ? $", and up to {CouncilModelTable.DollarsUp(cost.Open)} more for those without a final cost" : "";
        string unpriced = cost.Unpriced > 0 ? string.Create(CultureInfo.InvariantCulture, $" The price of {cost.Unpriced} of them is not on file.") : "";
        return $"{sent}{CouncilModelTable.Measured(cost.Measured, cost.MeasuredIsAtMost)} by reported usage{open}, at list prices.{unpriced}";
    }

    public const string CouncilOfOtherProject = "A council ended after its project was closed. Nothing of it was written into this project."; // COPY-2945
    public const string CouncilRunNotKept = "This council run does not fit into the project file, which is at its size limit. It is only in this window. Copy what you need before you close the project, or start a new project for the next run."; // COPY-2946
    public const string CouncilRunNotKeptTitle = "A council run is not in the project"; // COPY-2947
    public const string CouncilRunNotKeptLeave = "Close without it"; // COPY-2948
    public const string CouncilRunNotKeptStay = "Keep it open"; // COPY-2949

    public static string PastRunHeader(DateTimeOffset recorded) =>
        string.Create(CultureInfo.InvariantCulture, $"Past council run, {recorded.ToLocalTime():yyyy-MM-dd HH:mm}"); // COPY-2977
    public const string PastRunNote = "This is what the project file holds of an earlier council. Workbench did not check it again. Nothing here is applied or sent."; // COPY-2978
    public static string PastRunSays(string cost) => "The file says: " + cost; // COPY-2979
    public const string PastRunDraft = "Read the FoilDSL draft"; // COPY-2980
    public const string PastRunSaid = "What the models and the checks said then"; // COPY-2981
    public const string PastRunUnreadable = "This council run cannot be read. The file still holds it as it is."; // COPY-2982
}
