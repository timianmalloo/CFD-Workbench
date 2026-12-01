using System.Globalization;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// Single source of truth for Option A Integrated Guided AI Assistant UI copy
/// (<c>COPY-946..COPY-967</c> in <c>DESIGN.md</c> and <c>docs/specs/guided-ai-assistant.md</c>).
/// Strictly <c>LAB-01</c> compliant (zero forbidden superlatives) and zero raw colors.
/// </summary>
public static class GuidedAssistantCopy
{
    // COPY-946
    public const string SidebarTitle = "Guided AI Assistant";

    // COPY-947
    public const string NoKeyCardBody =
        "Configure a BYOK API key to enable guided next actions, contextual tooltips, grounded Q&A, and conversational CAD edits. Manual CAD and local analysis work offline without one.";

    // COPY-948
    public const string TabGuide = "Guide";
    public const string TabAsk = "Ask";
    public const string TabEditWing = "Edit Wing";

    // COPY-949
    public const string GuideHeading = "Priority next steps";

    // COPY-950
    public static string GuideSubCaption(string rev) =>
        $"Derived locally from revision {rev} and current analysis state (0 tokens).";

    // COPY-951
    public const string TooltipsOn = "Tooltips: On";
    public const string TooltipsOff = "Tooltips: Off";

    // COPY-952
    public const string TooltipDoWithAi = "Do with AI";
    public const string TooltipAskWhy = "Ask AI why";
    public const string TooltipOpenControl = "Open control";
    public const string TooltipDismiss = "Dismiss";

    // COPY-953
    public const string AskPromptPlaceholder =
        "Ask about this wing, tip radius, takeoff speed, or cavitation margin…";

    // COPY-954
    public const string EditPromptPlaceholder =
        "Describe a wing change (e.g. rounder tips, AR 10, earlier takeoff keeping span & AR, swept LE / straight TE)…";

    // COPY-955
    public const string StarterRoundTip = "Make the tip rounder";
    public const string StarterAr10 = "Make the AR 10";
    public const string StarterEarlierTakeoff = "Earlier takeoff (keep span & AR)";
    public const string StarterSweptLeStraightTe = "Swept LE, straighter TE";

    // COPY-956
    public const string TypedOperationsHeading = "Typed CAD operations (zero raw coordinates)";

    // COPY-957
    public const string HoldPolicyHeading = "Hold dimension constant";
    public const string HoldSpan = "Hold Span";
    public const string HoldArea = "Hold Area";
    public const string HoldRootChord = "Hold Root Chord";

    // COPY-958
    public const string DiffTableHeading = "Property sheet diff (Before → After)";
    public const string BadgeStated = "Stated";
    public const string BadgeDerived = "Derived";
    public const string BadgePreserved = "Preserved";

    // COPY-959
    public const string WithheldNotice =
        "Response withheld — cited an ungrounded numeral outside local solver context or breached LAB-01 claim policy. Local measurements remain intact.";

    // COPY-960
    public const string ApplyChangeButton = "Apply Change (1 Undo)";
    public const string InspectPayloadButton = "Inspect Payload (AI-04)";
    public const string DiscardButton = "Discard";

    // COPY-961
    public const string UndoLastAiEditButton = "Undo Last AI Edit";
    public static string AppliedStatusReport(string rev, string prev) =>
        $"Applied conversational edit as {rev}. Undo restores {prev} in one step.";

    // COPY-962
    public static string CanvasOverlayLegend(string rev) =>
        $"Dashed: accepted {rev} baseline · Solid: proposed preview (uncommitted)";

    // COPY-963
    public const string ProfileLiftTradeoffBanner =
        "Local PanelMethod + VLM/strip preview (attached-flow polar limit, not measured stall; pumping not modelled). Check 22 kn cavitation margin shift before Apply.";

    // COPY-964
    public static string UseFeasibleBoundButton(double maxMm) =>
        string.Create(CultureInfo.InvariantCulture, $"Use {maxMm:0.00} mm feasible bound");

    // COPY-965
    public static string RefreshOverRevisionButton(string rev) =>
        $"Refresh preview over {rev}";

    // COPY-966
    public const string OpenNotebookDeepLink =
        "Starting a blank wing from riding intent? Open AI-Guided Design Notebook.";

    // COPY-967
    public const string CapabilityDisclosureFooter =
        "Proposes typed CAD commands and cited Q&A. Geometry checks and physics run locally in C#. Always previewed before Apply.";

    public static IReadOnlyList<string> AllCopyStrings() =>
    [
        SidebarTitle,
        NoKeyCardBody,
        TabGuide,
        TabAsk,
        TabEditWing,
        GuideHeading,
        GuideSubCaption("r4"),
        TooltipsOn,
        TooltipsOff,
        TooltipDoWithAi,
        TooltipAskWhy,
        TooltipOpenControl,
        TooltipDismiss,
        AskPromptPlaceholder,
        EditPromptPlaceholder,
        StarterRoundTip,
        StarterAr10,
        StarterEarlierTakeoff,
        StarterSweptLeStraightTe,
        TypedOperationsHeading,
        HoldPolicyHeading,
        HoldSpan,
        HoldArea,
        HoldRootChord,
        DiffTableHeading,
        BadgeStated,
        BadgeDerived,
        BadgePreserved,
        WithheldNotice,
        ApplyChangeButton,
        InspectPayloadButton,
        DiscardButton,
        UndoLastAiEditButton,
        AppliedStatusReport("r5", "r4"),
        CanvasOverlayLegend("r4"),
        ProfileLiftTradeoffBanner,
        UseFeasibleBoundButton(46.8),
        RefreshOverRevisionButton("r5"),
        OpenNotebookDeepLink,
        CapabilityDisclosureFooter
    ];
}
