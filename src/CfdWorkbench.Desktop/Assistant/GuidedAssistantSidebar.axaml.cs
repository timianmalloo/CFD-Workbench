using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Desktop.Assistant;

public enum GuidedSidebarState
{
    NoKey,
    GuidedIdle,
    TooltipCoach,
    QaGrounded,
    CadEditPreview,
    BaseDrift,
    RefusedFloor,
    WithheldLab01
}

public enum GuidedSidebarTab
{
    Guide,
    Ask,
    EditWing
}

/// <summary>
/// Collapsible Area 2 CAD Guided AI Assistant sidebar (<c>docs/design/guided-ai-assistant.md §1.2</c>).
/// Implements all 8 hard states, 3 tabs (<c>Guide · Ask · Edit Wing</c>), per-instance <see cref="RadioButton"/>
/// <c>GroupName</c> (<c>UI-RADIO-GROUP-PINGPONG</c>), balanced handler detachment in <see cref="OnDetachedFromVisualTree"/>,
/// and 100% <c>Styles.axaml</c> token discipline.
/// </summary>
public partial class GuidedAssistantSidebar : UserControl
{
    private static int nextInstanceId;
    private readonly string radioGroupName;

    private bool isReadyForProposals;
    private bool tooltipsEnabled;
    private bool handlersWired;
    private bool suppressingRadio;
    private string currentRevisionLabel = "r1";
    private CadEditPreview? activePreview;
    private IReadOnlyList<ContextualTooltipCard> tooltipCards = [];

    public GuidedAssistantSidebar()
    {
        InitializeComponent();
        int id = Interlocked.Increment(ref nextInstanceId);
        radioGroupName = "guided-hold-policy-" + id.ToString(CultureInfo.InvariantCulture);

        // UI-RADIO-GROUP-PINGPONG: assign unique per-instance GroupName.
        HoldSpanRadio.GroupName = radioGroupName;
        HoldAreaRadio.GroupName = radioGroupName;
        HoldRootChordRadio.GroupName = radioGroupName;

        InitializeCopy();
        WireHandlers();
        UpdateStateVisuals();
    }

    public GuidedSidebarState CurrentState { get; private set; } = GuidedSidebarState.NoKey;
    public GuidedSidebarTab ActiveTab { get; private set; } = GuidedSidebarTab.Guide;
    public bool TooltipsEnabled => tooltipsEnabled;
    public CadEditPreview? ActivePreview => activePreview;

    public event Action? ConfigureKeyRequested;
    public event Action? CollapseRequested;
    public event Action<bool>? TooltipsToggled;
    public event Action<string>? AskSubmitted;
    public event Action<string>? EditPromptSubmitted;
    public event Action<string>? StarterEditRequested;
    public event Action<ArHoldPolicy>? HoldPolicyChanged;
    public event Action<CadEditPreview>? ApplyPreviewRequested;
    public event Action<CadEditPreview>? InspectPayloadRequested;
    public event Action? DiscardPreviewRequested;
    public event Action? RefreshDriftRequested;
    public event Action<GeometryEditDraftSpec>? FeasibleRepairRequested;
    public event Action? UndoLastAiEditRequested;
    public event Action? OpenNotebookRequested;
    public event Action<string>? OpenControlRequested;

    private void InitializeCopy()
    {
        SidebarTitleText.Text = GuidedAssistantCopy.SidebarTitle;
        NoKeyCardText.Text = GuidedAssistantCopy.NoKeyCardBody;
        ConfigureKeyButton.Content = AssistantCopy.ConfigureKeyButton;

        TabGuideButton.Content = GuidedAssistantCopy.TabGuide;
        TabAskButton.Content = GuidedAssistantCopy.TabAsk;
        TabEditWingButton.Content = GuidedAssistantCopy.TabEditWing;

        GuideHeadingText.Text = GuidedAssistantCopy.GuideHeading;
        OpenNotebookButton.Content = GuidedAssistantCopy.OpenNotebookDeepLink;

        TooltipsToggleButton.Content = GuidedAssistantCopy.TooltipsOff;
        TooltipDoWithAiButton.Content = GuidedAssistantCopy.TooltipDoWithAi;
        TooltipAskWhyButton.Content = GuidedAssistantCopy.TooltipAskWhy;
        TooltipOpenControlButton.Content = GuidedAssistantCopy.TooltipOpenControl;
        TooltipDismissButton.Content = GuidedAssistantCopy.TooltipDismiss;

        AskPromptBox.Watermark = GuidedAssistantCopy.AskPromptPlaceholder;
        EditPromptBox.Watermark = GuidedAssistantCopy.EditPromptPlaceholder;

        StarterRoundTipButton.Content = GuidedAssistantCopy.StarterRoundTip;
        StarterAr10Button.Content = GuidedAssistantCopy.StarterAr10;
        StarterEarlierTakeoffButton.Content = GuidedAssistantCopy.StarterEarlierTakeoff;
        StarterSweepButton.Content = GuidedAssistantCopy.StarterSweptLeStraightTe;

        TypedOpsHeadingText.Text = GuidedAssistantCopy.TypedOperationsHeading;
        HoldPolicyHeadingText.Text = GuidedAssistantCopy.HoldPolicyHeading;
        HoldSpanRadio.Content = GuidedAssistantCopy.HoldSpan;
        HoldAreaRadio.Content = GuidedAssistantCopy.HoldArea;
        HoldRootChordRadio.Content = GuidedAssistantCopy.HoldRootChord;

        DiffTableHeadingText.Text = GuidedAssistantCopy.DiffTableHeading;
        ApplyChangeButton.Content = GuidedAssistantCopy.ApplyChangeButton;
        InspectPayloadButton.Content = GuidedAssistantCopy.InspectPayloadButton;
        DiscardPreviewButton.Content = GuidedAssistantCopy.DiscardButton;
        UndoLastAiEditButton.Content = GuidedAssistantCopy.UndoLastAiEditButton;
        CapabilityFooterText.Text = GuidedAssistantCopy.CapabilityDisclosureFooter;
    }

    private void WireHandlers()
    {
        if (handlersWired) return;
        handlersWired = true;
        ConfigureKeyButton.Click += OnConfigureKeyClick;
        CollapseSidebarButton.Click += OnCollapseClick;
        TooltipsToggleButton.Click += OnTooltipsToggleClick;
        TabGuideButton.Click += OnTabGuideClick;
        TabAskButton.Click += OnTabAskClick;
        TabEditWingButton.Click += OnTabEditWingClick;
        AskSubmitButton.Click += OnAskSubmitClick;
        EditSubmitButton.Click += OnEditSubmitClick;
        StarterRoundTipButton.Click += OnStarterRoundTipClick;
        StarterAr10Button.Click += OnStarterAr10Click;
        StarterEarlierTakeoffButton.Click += OnStarterEarlierTakeoffClick;
        StarterSweepButton.Click += OnStarterSweepClick;
        HoldSpanRadio.IsCheckedChanged += OnHoldPolicyRadioChanged;
        HoldAreaRadio.IsCheckedChanged += OnHoldPolicyRadioChanged;
        HoldRootChordRadio.IsCheckedChanged += OnHoldPolicyRadioChanged;
        ApplyChangeButton.Click += OnApplyChangeClick;
        InspectPayloadButton.Click += OnInspectPayloadClick;
        DiscardPreviewButton.Click += OnDiscardPreviewClick;
        RefreshDriftButton.Click += OnRefreshDriftClick;
        UseFeasibleBoundButton.Click += OnUseFeasibleBoundClick;
        UndoLastAiEditButton.Click += OnUndoLastAiEditClick;
        OpenNotebookButton.Click += OnOpenNotebookClick;
        TooltipDoWithAiButton.Click += OnTooltipDoWithAiClick;
        TooltipAskWhyButton.Click += OnTooltipAskWhyClick;
        TooltipOpenControlButton.Click += OnTooltipOpenControlClick;
        TooltipDismissButton.Click += OnTooltipDismissClick;
        KeyDown += OnSidebarKeyDown;
    }

    private void UnwireHandlers()
    {
        if (!handlersWired) return;
        handlersWired = false;
        ConfigureKeyButton.Click -= OnConfigureKeyClick;
        CollapseSidebarButton.Click -= OnCollapseClick;
        TooltipsToggleButton.Click -= OnTooltipsToggleClick;
        TabGuideButton.Click -= OnTabGuideClick;
        TabAskButton.Click -= OnTabAskClick;
        TabEditWingButton.Click -= OnTabEditWingClick;
        AskSubmitButton.Click -= OnAskSubmitClick;
        EditSubmitButton.Click -= OnEditSubmitClick;
        StarterRoundTipButton.Click -= OnStarterRoundTipClick;
        StarterAr10Button.Click -= OnStarterAr10Click;
        StarterEarlierTakeoffButton.Click -= OnStarterEarlierTakeoffClick;
        StarterSweepButton.Click -= OnStarterSweepClick;
        HoldSpanRadio.IsCheckedChanged -= OnHoldPolicyRadioChanged;
        HoldAreaRadio.IsCheckedChanged -= OnHoldPolicyRadioChanged;
        HoldRootChordRadio.IsCheckedChanged -= OnHoldPolicyRadioChanged;
        ApplyChangeButton.Click -= OnApplyChangeClick;
        InspectPayloadButton.Click -= OnInspectPayloadClick;
        DiscardPreviewButton.Click -= OnDiscardPreviewClick;
        RefreshDriftButton.Click -= OnRefreshDriftClick;
        UseFeasibleBoundButton.Click -= OnUseFeasibleBoundClick;
        UndoLastAiEditButton.Click -= OnUndoLastAiEditClick;
        OpenNotebookButton.Click -= OnOpenNotebookClick;
        TooltipDoWithAiButton.Click -= OnTooltipDoWithAiClick;
        TooltipAskWhyButton.Click -= OnTooltipAskWhyClick;
        TooltipOpenControlButton.Click -= OnTooltipOpenControlClick;
        TooltipDismissButton.Click -= OnTooltipDismissClick;
        KeyDown -= OnSidebarKeyDown;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        WireHandlers();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnwireHandlers();
        base.OnDetachedFromVisualTree(e);
    }

    public void RefreshStatus(
        AssistantRuntimeHub? hub,
        GuideContextSnapshot? snapshot = null,
        IReadOnlyList<NextActionHint>? hints = null,
        IReadOnlyList<ContextualTooltipCard>? tooltips = null)
    {
        bool hasKey = hub?.HasApiKey == true;
        bool ready = hub?.IsReadyForProposals == true;
        isReadyForProposals = ready;

        if (!hasKey)
        {
            tooltipsEnabled = false;
            SidebarStatusBadge.Text = AssistantCopy.BadgeNoKey;
            CurrentState = GuidedSidebarState.NoKey;
        }
        else if (!ready)
        {
            tooltipsEnabled = false;
            SidebarStatusBadge.Text = AssistantCopy.BadgeEvalNeeded;
            CurrentState = GuidedSidebarState.NoKey;
        }
        else
        {
            SidebarStatusBadge.Text = AssistantCopy.BadgeKeySet;
            if (CurrentState == GuidedSidebarState.NoKey)
                CurrentState = GuidedSidebarState.GuidedIdle;
        }

        if (snapshot is not null)
        {
            currentRevisionLabel = string.IsNullOrWhiteSpace(snapshot.AcceptedId) ? "r1" : snapshot.AcceptedId;
            GuideSubCaptionText.Text = GuidedAssistantCopy.GuideSubCaption(currentRevisionLabel);
        }

        if (hints is not null)
        {
            GuideHintsList.ItemsSource = hints.Select(h => $"{h.PriorityRank}. [{h.TargetArea}] {h.Title} — {h.WhyText}").ToArray();
        }

        if (tooltips is not null)
        {
            tooltipCards = tooltips;
            if (tooltipCards.Count > 0)
            {
                TooltipCoachTitle.Text = tooltipCards[0].Title;
                TooltipCoachWhy.Text = tooltipCards[0].WhyText;
            }
        }

        TooltipsToggleButton.IsEnabled = isReadyForProposals;
        TooltipsToggleButton.Content = tooltipsEnabled ? GuidedAssistantCopy.TooltipsOn : GuidedAssistantCopy.TooltipsOff;
        UpdateStateVisuals();
    }

    public void SelectTab(GuidedSidebarTab tab)
    {
        ActiveTab = tab;
        UpdateStateVisuals();
    }

    public void SetTooltipsEnabled(bool enabled)
    {
        tooltipsEnabled = isReadyForProposals && enabled;
        TooltipsToggleButton.Content = tooltipsEnabled ? GuidedAssistantCopy.TooltipsOn : GuidedAssistantCopy.TooltipsOff;
        if (tooltipsEnabled && isReadyForProposals)
        {
            if (tooltipCards.Count > 0)
            {
                TooltipCoachTitle.Text = tooltipCards[0].Title;
                TooltipCoachWhy.Text = tooltipCards[0].WhyText;
            }
            CurrentState = GuidedSidebarState.TooltipCoach;
        }
        else if (CurrentState == GuidedSidebarState.TooltipCoach)
        {
            CurrentState = isReadyForProposals ? GuidedSidebarState.GuidedIdle : GuidedSidebarState.NoKey;
        }

        UpdateStateVisuals();
        TooltipsToggled?.Invoke(tooltipsEnabled);
    }

    public void DismissTooltipCoach()
    {
        tooltipsEnabled = false;
        TooltipsToggleButton.Content = GuidedAssistantCopy.TooltipsOff;
        if (CurrentState == GuidedSidebarState.TooltipCoach)
            CurrentState = isReadyForProposals ? GuidedSidebarState.GuidedIdle : GuidedSidebarState.NoKey;
        UpdateStateVisuals();
        TooltipsToggled?.Invoke(false);
    }

    public void ShowQaResult(ContextualQaProposal? qa, bool withheld, string? withheldReason)
    {
        ActiveTab = GuidedSidebarTab.Ask;
        if (withheld || qa is null)
        {
            WithheldBannerText.Text = string.IsNullOrWhiteSpace(withheldReason)
                ? GuidedAssistantCopy.WithheldNotice
                : $"{GuidedAssistantCopy.WithheldNotice} ({withheldReason})";
            WithheldBanner.IsVisible = true;
            QaAnswerCard.IsVisible = false;
            CurrentState = GuidedSidebarState.WithheldLab01;
        }
        else
        {
            QaAnswerText.Text = qa.Text;
            QaCitationsText.Text = qa.Citations.Count > 0
                ? "Citations: " + string.Join(", ", qa.Citations)
                : "";
            WithheldBanner.IsVisible = false;
            QaAnswerCard.IsVisible = true;
            CurrentState = GuidedSidebarState.QaGrounded;
        }
        UpdateStateVisuals();
    }

    public void ShowCadEditPreview(CadEditPreview? preview)
    {
        activePreview = preview;
        ActiveTab = GuidedSidebarTab.EditWing;

        if (preview is null)
        {
            PreviewCard.IsVisible = false;
            BaseDriftBanner.IsVisible = false;
            RefusedFloorBanner.IsVisible = false;
            CurrentState = isReadyForProposals ? GuidedSidebarState.GuidedIdle : GuidedSidebarState.NoKey;
            UpdateStateVisuals();
            return;
        }

        if (preview.BaseDriftDetected)
        {
            BaseDriftText.Text = AssistantCopy.BaseRevisionDriftNotice;
            RefreshDriftButton.Content = GuidedAssistantCopy.RefreshOverRevisionButton(currentRevisionLabel);
            BaseDriftBanner.IsVisible = true;
            RefusedFloorBanner.IsVisible = false;
            PreviewCard.IsVisible = true;
            ApplyChangeButton.IsEnabled = false;
            CurrentState = GuidedSidebarState.BaseDrift;
            PopulatePreviewRows(preview);
            UpdateStateVisuals();
            return;
        }

        if (!preview.Succeeded)
        {
            RefusedFloorText.Text = string.IsNullOrWhiteSpace(preview.ErrorCode)
                ? (preview.ErrorMessage ?? "Edit refused by geometry rules.")
                : $"{preview.ErrorMessage ?? "Edit refused by geometry rules."} ({preview.ErrorCode})";
            if (preview.MaxFeasibleLimitMm is { } maxMm && preview.RepairDraft is not null)
            {
                UseFeasibleBoundButton.Content = GuidedAssistantCopy.UseFeasibleBoundButton(maxMm);
                UseFeasibleBoundButton.IsVisible = true;
            }
            else
            {
                UseFeasibleBoundButton.IsVisible = false;
            }
            RefusedFloorBanner.IsVisible = true;
            BaseDriftBanner.IsVisible = false;
            PreviewCard.IsVisible = false;
            ApplyChangeButton.IsEnabled = false;
            CurrentState = GuidedSidebarState.RefusedFloor;
            UpdateStateVisuals();
            return;
        }

        BaseDriftBanner.IsVisible = false;
        RefusedFloorBanner.IsVisible = false;
        PreviewCard.IsVisible = true;
        ApplyChangeButton.IsEnabled = preview.AcceptAllowed;
        PopulatePreviewRows(preview);
        CurrentState = GuidedSidebarState.CadEditPreview;
        UpdateStateVisuals();
    }

    public void ShowAppliedStatus(string newRevision, string priorRevision)
    {
        PostApplyStatusText.Text = GuidedAssistantCopy.AppliedStatusReport(newRevision, priorRevision);
        PostApplyUndoPanel.IsVisible = true;
        PreviewCard.IsVisible = false;
        activePreview = null;
        CurrentState = isReadyForProposals ? GuidedSidebarState.GuidedIdle : GuidedSidebarState.NoKey;
        UpdateStateVisuals();
    }

    public void FocusEditPrompt()
    {
        SelectTab(GuidedSidebarTab.EditWing);
        EditPromptBox.Focus();
    }

    public void ShowEditRefusal(string message, string? errorCode = null)
    {
        ActiveTab = GuidedSidebarTab.EditWing;
        activePreview = null;
        RefusedFloorText.Text = string.IsNullOrWhiteSpace(errorCode) ? message : $"{message} ({errorCode})";
        UseFeasibleBoundButton.IsVisible = false;
        RefusedFloorBanner.IsVisible = true;
        BaseDriftBanner.IsVisible = false;
        PreviewCard.IsVisible = false;
        ApplyChangeButton.IsEnabled = false;
        CurrentState = GuidedSidebarState.RefusedFloor;
        UpdateStateVisuals();
    }

    private void PopulatePreviewRows(CadEditPreview preview)
    {
        TypedOpsList.ItemsSource = preview.Operations.Select(FormatOp).ToArray();
        DiffRowsList.ItemsSource = preview.DiffRows.Select(r =>
        {
            string unit = string.IsNullOrWhiteSpace(r.Unit) ? "" : " " + r.Unit;
            return $"[{r.Badge}] {r.Field}: {r.BeforeValue}{unit} → {r.AfterValue}{unit}";
        }).ToArray();

        if (preview.HoldPolicyOptions.Count > 0 && preview.ActiveHoldPolicy is { } pol)
        {
            HoldPolicyPanel.IsVisible = true;
            suppressingRadio = true;
            try
            {
                HoldSpanRadio.IsChecked = pol == ArHoldPolicy.HoldSpan;
                HoldAreaRadio.IsChecked = pol == ArHoldPolicy.HoldArea;
                HoldRootChordRadio.IsChecked = pol == ArHoldPolicy.HoldRootChord;
            }
            finally
            {
                suppressingRadio = false;
            }
        }
        else
        {
            HoldPolicyPanel.IsVisible = false;
        }

        if (preview.PhysicsPreview is { EvaluatedLocally: true } phys)
        {
            var lines = new List<string>();
            if (phys.TakeoffSpeedKnBefore is { } v0 && phys.TakeoffSpeedKnAfter is { } v1)
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"Takeoff speed (local): {v0:0.0} → {v1:0.0} kn"));
            if (phys.MinusCpMin22KnBefore is { } cp0 && phys.MinusCpMin22KnAfter is { } cp1)
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"22 kn −Cp_min: {cp0:0.00} → {cp1:0.00}"));
            if (phys.CavitationMarginRatio22KnBefore is { } m0 && phys.CavitationMarginRatio22KnAfter is { } m1)
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"22 kn σ/(−Cp_min): {m0:0.00} → {m1:0.00}"));
            if (phys.VCritKnBefore is { } vc0 && phys.VCritKnAfter is { } vc1)
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"V_crit: {vc0:0.0} → {vc1:0.0} kn"));
            PreviewPhysicsText.Text = string.Join("\n", lines);
            PreviewPhysicsText.IsVisible = lines.Count > 0;
        }
        else
        {
            PreviewPhysicsText.Text = "";
            PreviewPhysicsText.IsVisible = false;
        }

        if (preview.Disclosures.Count > 0)
        {
            PreviewDisclosuresText.Text = string.Join("\n", preview.Disclosures);
            PreviewDisclosuresText.IsVisible = true;
        }
        else
        {
            PreviewDisclosuresText.IsVisible = false;
        }
    }

    private static string FormatOp(GeometryEditOp op) => op.Kind switch
    {
        GeometryEditOpKind.SetTipTangent => $"SetTipTangent({op.Rail}, {op.TangentKind})",
        GeometryEditOpKind.SetTipRadius => string.Create(CultureInfo.InvariantCulture, $"SetTipRadius({op.Rail}, {op.RadiusMm:0.0} mm)"),
        GeometryEditOpKind.SetTipCap => string.Create(CultureInfo.InvariantCulture, $"SetTipCap({op.TipMode}, ratio {op.CapRatio:0.00})"),
        GeometryEditOpKind.SetDrivingDimension => string.Create(CultureInfo.InvariantCulture, $"SetDrivingDimension({op.Dimension} = {op.TargetValue:0.00}, {op.HoldPolicy})"),
        GeometryEditOpKind.TuneSectionProfile => $"TuneSectionProfile({op.StationScope}, {op.ProfileId}, holdSpanAndAr={op.HoldSpanAndAr})",
        GeometryEditOpKind.AdjustRailSweep => string.Create(CultureInfo.InvariantCulture, $"AdjustRailSweep({op.Rail}, {op.SweepDeltaDeg:+0.0;-0.0} deg)"),
        _ => op.Kind.ToString()
    };

    private void UpdateStateVisuals()
    {
        bool showNoKey = !isReadyForProposals;
        NoKeyCard.IsVisible = showNoKey;
        TabBarGrid.IsVisible = !showNoKey;
        TooltipCoachCard.IsVisible = !showNoKey && tooltipsEnabled && CurrentState == GuidedSidebarState.TooltipCoach;

        GuideTabPanel.IsVisible = !showNoKey && ActiveTab == GuidedSidebarTab.Guide;
        AskTabPanel.IsVisible = !showNoKey && ActiveTab == GuidedSidebarTab.Ask;
        EditWingTabPanel.IsVisible = !showNoKey && ActiveTab == GuidedSidebarTab.EditWing;
    }

    private void OnConfigureKeyClick(object? sender, RoutedEventArgs e) => ConfigureKeyRequested?.Invoke();
    private void OnCollapseClick(object? sender, RoutedEventArgs e) => CollapseRequested?.Invoke();
    private void OnTooltipsToggleClick(object? sender, RoutedEventArgs e) => SetTooltipsEnabled(!tooltipsEnabled);
    private void OnTabGuideClick(object? sender, RoutedEventArgs e) => SelectTab(GuidedSidebarTab.Guide);
    private void OnTabAskClick(object? sender, RoutedEventArgs e) => SelectTab(GuidedSidebarTab.Ask);
    private void OnTabEditWingClick(object? sender, RoutedEventArgs e) => SelectTab(GuidedSidebarTab.EditWing);
    private void OnAskSubmitClick(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(AskPromptBox.Text))
            AskSubmitted?.Invoke(AskPromptBox.Text.Trim());
    }
    private void OnEditSubmitClick(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(EditPromptBox.Text))
            EditPromptSubmitted?.Invoke(EditPromptBox.Text.Trim());
    }
    private void OnStarterRoundTipClick(object? sender, RoutedEventArgs e) => StarterEditRequested?.Invoke("round-tip");
    private void OnStarterAr10Click(object? sender, RoutedEventArgs e) => StarterEditRequested?.Invoke("ar-10");
    private void OnStarterEarlierTakeoffClick(object? sender, RoutedEventArgs e) => StarterEditRequested?.Invoke("earlier-takeoff");
    private void OnStarterSweepClick(object? sender, RoutedEventArgs e) => StarterEditRequested?.Invoke("swept-le-straight-te");

    private void OnHoldPolicyRadioChanged(object? sender, RoutedEventArgs e)
    {
        if (suppressingRadio) return;
        if (sender == HoldSpanRadio && HoldSpanRadio.IsChecked == true) HoldPolicyChanged?.Invoke(ArHoldPolicy.HoldSpan);
        else if (sender == HoldAreaRadio && HoldAreaRadio.IsChecked == true) HoldPolicyChanged?.Invoke(ArHoldPolicy.HoldArea);
        else if (sender == HoldRootChordRadio && HoldRootChordRadio.IsChecked == true) HoldPolicyChanged?.Invoke(ArHoldPolicy.HoldRootChord);
    }

    private void OnApplyChangeClick(object? sender, RoutedEventArgs e)
    {
        if (activePreview is { Succeeded: true, AcceptAllowed: true })
            ApplyPreviewRequested?.Invoke(activePreview);
    }

    private void OnInspectPayloadClick(object? sender, RoutedEventArgs e)
    {
        if (activePreview is not null)
            InspectPayloadRequested?.Invoke(activePreview);
    }

    private void OnDiscardPreviewClick(object? sender, RoutedEventArgs e)
    {
        ShowCadEditPreview(null);
        DiscardPreviewRequested?.Invoke();
    }

    private void OnRefreshDriftClick(object? sender, RoutedEventArgs e) => RefreshDriftRequested?.Invoke();

    private void OnUseFeasibleBoundClick(object? sender, RoutedEventArgs e)
    {
        if (activePreview?.RepairDraft is { } repair)
            FeasibleRepairRequested?.Invoke(repair);
    }

    private void OnUndoLastAiEditClick(object? sender, RoutedEventArgs e)
    {
        PostApplyUndoPanel.IsVisible = false;
        UndoLastAiEditRequested?.Invoke();
    }

    private void OnOpenNotebookClick(object? sender, RoutedEventArgs e) => OpenNotebookRequested?.Invoke();

    private void OnTooltipDoWithAiClick(object? sender, RoutedEventArgs e)
    {
        string? starter = tooltipCards.Count > 0 ? tooltipCards[0].StarterAiPrompt : null;
        SelectTab(GuidedSidebarTab.EditWing);
        if (!string.IsNullOrWhiteSpace(starter))
            EditPromptBox.Text = starter;
    }

    private void OnTooltipAskWhyClick(object? sender, RoutedEventArgs e)
    {
        string? question = tooltipCards.Count > 0 ? tooltipCards[0].AskWhyPrompt : null;
        SelectTab(GuidedSidebarTab.Ask);
        if (!string.IsNullOrWhiteSpace(question))
            AskPromptBox.Text = question;
    }

    private void OnTooltipOpenControlClick(object? sender, RoutedEventArgs e)
    {
        string target = tooltipCards.Count > 0 ? tooltipCards[0].TargetControlId : "Cad.PropertyGrid";
        OpenControlRequested?.Invoke(target);
    }

    private void OnTooltipDismissClick(object? sender, RoutedEventArgs e) => DismissTooltipCoach();

    private void OnSidebarKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && TooltipCoachCard.IsVisible)
        {
            e.Handled = true;
            DismissTooltipCoach();
        }
    }
}
