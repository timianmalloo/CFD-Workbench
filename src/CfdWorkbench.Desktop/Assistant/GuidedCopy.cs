using System.Globalization;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// The guided sidebar's copy (W4 track E2): the Guide, Ask and Edit tabs, the inline consent step, the CAD preview card and the
/// contextual tooltip card. Plain words, no internal ids (FR-020, <c>tools/check-copy-ids.py</c>), no performance claims (LAB-01).
/// </summary>
public static class GuidedCopy
{
    public const string EditTab = "Edit";
    public const string GuideTab = "Guide";
    public const string AskTab = "Ask";

    /// <summary>The status badge once guided help is ready: the configured model's name (COPY-1021).</summary>
    public static string Ready(string modelId) => "Ready · " + modelId;

    /// <summary>The status badge when an older eval v2.0 receipt enables legacy proposals while Guided still needs eval v3.0.</summary>
    public static string ProposalsOnlyStatus(string modelId) => $"Proposals ready · eval v3.0 needed ({modelId})";

    public const string GuidedLocked =
        "Guided help needs a current evaluation of this model. Proposals still work. Run the evaluation in Assistant settings.";

    public const string NextStepsHeading = "Priority next steps";
    public const string NoNextSteps = "No next steps for this wing.";
    public const string OpenManually = "Open manually";
    public const string Spotlight = "Spotlight control";
    public const string DoWithAi = "Do with AI";
    public const string AskWhy = "Ask AI why";
    public const string OpenControl = "Open control";
    public const string Dismiss = "Dismiss";
    public const string TooltipsToggle = "Tooltips";
    public const string TooltipsToggleHelp = "Show tip cards on the controls the next steps name.";

    public const string LiveReadoutsHeading = "Live readouts the answer may quote";
    public const string AskWatermark = "Ask about this wing";
    public const string AskButton = "Ask";
    public const string AskWithheld =
        "Answer withheld: it quoted a number or made a claim that your live readouts do not support. Your readouts are unchanged.";

    public const string ConsentHeading = "Review what will be sent";
    public const string InspectPayload = "Inspect redacted payload";
    public const string HidePayload = "Hide payload";
    public const string Send = "Send";
    public const string Cancel = "Cancel";
    public const string Preparing = "Preparing the request…";
    public const string Waiting = "Waiting for the model…";
    public const string Retry = "Retry";

    public const string PreviewHeading = "Proposed change";

    /// <summary>The section overlay's accessible name (COPY-1022): what the lines mean, the thickness scale, where the values are.</summary>
    public const string SectionOverlayName =
        "Section preview: proposed solid, current dashed, thickness shown twice its scale. The values are in the rows above.";
    public const string ApplyChange = "Apply Change";
    public const string Discard = "Discard";
    public const string UndoLastAiEdit = "Undo Last AI Edit";
    public const string RefreshOverCurrent = "Refresh over current revision";
    public const string HoldPolicyHeading = "Hold policy";
    public const string GuidedPreviewNotAdmitted = "This change cannot be applied. Nothing changed.";
    public const string Undone = "The AI edit was undone.";
    public const string UndoNotLast = "Another change came after the AI edit. Use Undo in the toolbar.";
    public const string NoOpenWing = "Open or seed a foil first.";

    public static string PayloadSize(int utf8Bytes) =>
        string.Create(CultureInfo.InvariantCulture, $"{utf8Bytes:N0} / 32,768 B (UTF-8)");

    public static string PayloadHash(string sha256) => "SHA-256 " + sha256;

    public static string DiffRow(BeforeAfterDiffRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string unit = string.IsNullOrEmpty(row.Unit) ? "" : " " + row.Unit;
        return $"{row.Field}: {row.BeforeValue} → {row.AfterValue}{unit} ({row.Badge})";
    }

    public static string HoldOption(HoldPolicyOptionSummary option)
    {
        ArgumentNullException.ThrowIfNull(option);
        string name = option.Policy switch
        {
            ArHoldPolicy.HoldArea => "Hold area",
            ArHoldPolicy.HoldRootChord => "Hold root chord",
            _ => "Hold span"
        };
        return string.Create(CultureInfo.InvariantCulture,
            $"{name}: span {option.SpanMeters * 1e3:0.0} mm, area {option.AreaSquareMeters * 1e4:0.0} cm², root chord {option.RootChordMeters * 1e3:0.0} mm");
    }

    public static string HoldRefused(HoldPolicyOptionSummary option)
    {
        ArgumentNullException.ThrowIfNull(option);
        string name = option.Policy switch
        {
            ArHoldPolicy.HoldArea => "Hold area",
            ArHoldPolicy.HoldRootChord => "Hold root chord",
            _ => "Hold span"
        };
        return $"{name}: not possible for this wing";
    }

    public const string TrendHeading = "Trend across applied edits";

    public static string PreviewReady(int rows) =>
        rows == 1 ? "Proposed change ready: 1 row to review." : $"Proposed change ready: {rows} rows to review.";

    public const string SpotlightElsewhere = "This step's control is in another area. Use Open manually to go there.";
    public const string SpotlightNoCard = "The step's control is focused. Tip cards need a key and Tooltips on.";
    public const string NotUsable = "The reply could not be used. Nothing changed. Retry, or rephrase.";
    public const string OptimizeSeeded = "Optimization seeded in Area 4. Nothing is queued or run.";

    public const string LoopHeading = "Design goal";
    public const string GoalWatermark = "Describe the rider, the discipline and the limits";
    public const string SetGoal = "Set goal";
    public const string ProposeCandidate = "Propose a candidate";
    public const string SeedOptimize = "Seed an optimization";
    public const string ContinueInNotebook = "Continue in Notebook";

    // FR-038's CFD step (W6 round 3, track R2): the 2D-section case of the open revision through the Run area's path; no model request.
    public const string CfdCheckButton = "Run a CFD check";                                                                      // COPY-1050
    public const string CfdCheckHelp =
        "Runs the 2D section case of the root station at the Analysis conditions, with the solver the Run area uses. Sends nothing to the model. Needs an open foil."; // COPY-1051
    public const string CfdCheckRunning =
        "Running the CFD check: the 2D section case of the root station. It can take several minutes. Cancel stops it.";       // COPY-1052
    public const string CfdCheckCancelName = "Cancel the CFD check";                                                            // COPY-1053
    public const string CfdCheckCancelled = "CFD check cancelled.";                                                             // COPY-1054
    public const string CfdCheckStale =
        "This CFD check was of an earlier version of the foil. Run it again to check this version; the Run area keeps the earlier run."; // COPY-1057

    /// <summary>The CFD check's outcome line: the run's key and its state, as the Run area reports a finished run.</summary>
    public static string CfdCheckFinished(string runKey12, string stateDisplay) => $"CFD check {runKey12} finished: {stateDisplay}"; // COPY-1055

    /// <summary>The CFD check stopped before it recorded a run: the reason, in the pipeline's words.</summary>
    public static string CfdCheckFailed(string reason) => "CFD check failed: " + reason;                                        // COPY-1056

    public static string Goal(string summary) => "Goal: " + summary;

    public static string CandidatePrompt(string goalSummary) => "Propose a first candidate wing for this brief: " + goalSummary;

    public const string OptimizePrompt = "Seed an optimization of this wing for takeoff and cruise.";

    public static string Candidate(CfdWorkbench.Core.Notebook.CandidateIntentDelta delta)
    {
        ArgumentNullException.ThrowIfNull(delta);
        return string.Create(CultureInfo.InvariantCulture,
            $"Candidate: span {delta.SpanMeters * 1e3:0.0} mm, area {delta.AreaSquareMeters * 1e4:0.0} cm², taper {delta.Taper:0.00}, " +
            $"quarter-chord sweep {delta.SweepQuarterChordDeg:0.0}°, root thickness {delta.RootThicknessRatio:0.000}");
    }

    public static string TrendRow(int iteration, double spanMeters, double areaSquareMeters, double aspectRatio, double? takeoffKn) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Edit {iteration}: span {spanMeters * 1e3:0.0} mm, area {areaSquareMeters * 1e4:0.0} cm², AR {aspectRatio:0.00}, takeoff {(takeoffKn is { } kn ? kn.ToString("0.0", CultureInfo.InvariantCulture) + " kn" : "not evaluated")}");

    public static string Refusal(string? message, string? code) =>
        string.IsNullOrEmpty(code) ? message ?? GuidedPreviewNotAdmitted : $"{message ?? GuidedPreviewNotAdmitted} ({code})";

    public static string UseMax(double millimetres) => string.Create(CultureInfo.InvariantCulture, $"Use {millimetres:0.0} mm");

    public static string Applied(int edits) =>
        edits == 1 ? "Applied 1 edit as one undo step." : $"Applied {edits} edits as one undo step.";

    public static string NextAfterApply(string? title) => title is null ? "" : $" Next: {title}.";

    public static string Citations(IReadOnlyList<string> citations) => citations.Count == 0 ? "" : "Sources: " + string.Join(", ", citations);
}
