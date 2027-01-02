using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// The guided sidebar (W4, Ruling 311 Q6): the single CAD assistant entry. A presenter over <see cref="AssistantComponent"/>. With a v2
/// receipt the Edit tab keeps the FR-002 proposal path (the consent dialog); with a v3 receipt every call goes through
/// <see cref="GuidedAssistantService"/>: the inline consent step, one request, then the compiled preview (Edit), the grounded answer
/// (Ask) or a typed failure state with Retry. The Guide tab ranks Tier-0 next steps with no request. It holds no assistant state beyond
/// the open preview and the flow in progress.
/// </summary>
public partial class GuidedAssistantSidebar : UserControl
{
    private AssistantComponent? component;
    private bool busy;
    private bool updating;
    private TaskCompletionSource<bool>? consent;
    private Action? retry;
    private GeometryEditDraftSpec? previewDraft;
    private CadEditPreview? preview;
    private string? guideKey;
    private IReadOnlyList<NextActionHint> hints = [];
    private ContextualTooltipCard? openCard;
    private string? tooltipReturnFocus;   // a hint button's name: the hint list may be rebuilt while the card is open
    private Control? flowOrigin;          // where focus returns when a flow ends without a result to focus (WCAG 2.4.3)
    private readonly List<string> trend = [];
    private CancellationTokenSource? cfdCheckCts;   // non-null while FR-038's CFD check runs
    private CfdRunRecord? shownCfdRun;              // the run the CFD check's lines show

    public event Action? ConfigureKeyRequested;

    /// <summary>The proposed wing of the open guided preview (null when none): the plan view draws it over the accepted one.</summary>
    public event Action<byte[]?>? GuidedPreviewChanged;

    /// <summary>What the person states in this project. A changed wing that misses it says so above its button (FR-357).</summary>
    internal Func<CfdWorkbench.Analysis.WingDesign.StatedBrief>? Stated { get; set; }

    /// <summary>FR-038's optimize seed, shown and validated: the host seeds Area 4's optimize draft with it (Ruling 311 Q9).</summary>
    public event Action<ExperimentConfigProposal>? OptimizeSeedAccepted;

    /// <summary>FR-038 re-entry: the user goes back to the Notebook with the wing as applied in CAD.</summary>
    public event Action? ContinueInNotebookRequested;

    private string? goalSummary;

    public GuidedAssistantSidebar()
    {
        InitializeComponent();
        EntryTitleText.Text = AssistantCopy.CadEntryTitle;
        ConfigureKeyButton.Content = AssistantCopy.ConfigureKeyButton;
        OpenSettingsButton.Content = AssistantCopy.OpenSettingsButton;
        SubmitButton.Content = AssistantCopy.CadSubmitLabel;
        PromptBox.Watermark = AssistantCopy.CadPromptWatermark;
        AutomationProperties.SetName(PromptBox, AssistantCopy.CadEntryTitle);
        AutomationProperties.SetName(SubmitButton, AssistantCopy.CadSubmitAutomationName);
        GuidedLockedText.Text = GuidedCopy.GuidedLocked;

        EditTab.Header = GuidedCopy.EditTab;
        GuideTab.Header = GuidedCopy.GuideTab;
        AskTab.Header = GuidedCopy.AskTab;
        TooltipsToggle.Content = GuidedCopy.TooltipsToggle;
        ToolTip.SetTip(TooltipsToggle, GuidedCopy.TooltipsToggleHelp);
        AutomationProperties.SetHelpText(TooltipsToggle, GuidedCopy.TooltipsToggleHelp);
        NextStepsHeadingText.Text = GuidedCopy.NextStepsHeading;
        LiveReadoutsHeadingText.Text = GuidedCopy.LiveReadoutsHeading;
        AskBox.Watermark = GuidedCopy.AskWatermark;
        AutomationProperties.SetName(AskBox, GuidedCopy.AskWatermark);
        AskButton.Content = GuidedCopy.AskButton;
        ConsentHeadingText.Text = GuidedCopy.ConsentHeading;
        InspectPayloadButton.Content = GuidedCopy.InspectPayload;
        GuidedSendButton.Content = GuidedCopy.Send;
        GuidedCancelButton.Content = GuidedCopy.Cancel;
        GuidedRetryButton.Content = GuidedCopy.Retry;
        PreviewHeadingText.Text = GuidedCopy.PreviewHeading;
        HoldPolicyHeadingText.Text = GuidedCopy.HoldPolicyHeading;
        ApplyChangeButton.Content = GuidedCopy.ApplyChange;
        DiscardPreviewButton.Content = GuidedCopy.Discard;
        UndoLastAiEditButton.Content = GuidedCopy.UndoLastAiEdit;
        RefreshOverCurrentButton.Content = GuidedCopy.RefreshOverCurrent;
        BaseDriftText.Text = AssistantCopy.BaseRevisionDriftNotice;
        TooltipDoWithAiButton.Content = GuidedCopy.DoWithAi;
        TooltipAskWhyButton.Content = GuidedCopy.AskWhy;
        TooltipOpenControlButton.Content = GuidedCopy.OpenControl;
        TooltipDismissButton.Content = GuidedCopy.Dismiss;
        TrendHeadingText.Text = GuidedCopy.TrendHeading;
        LoopHeadingText.Text = GuidedCopy.LoopHeading;
        GoalBox.Watermark = GuidedCopy.GoalWatermark;
        AutomationProperties.SetName(GoalBox, GuidedCopy.LoopHeading);
        SetGoalButton.Content = GuidedCopy.SetGoal;
        ProposeCandidateButton.Content = GuidedCopy.ProposeCandidate;
        SeedOptimizeButton.Content = GuidedCopy.SeedOptimize;
        CfdCheckButton.Content = GuidedCopy.CfdCheckButton;
        ToolTip.SetTip(CfdCheckButton, GuidedCopy.CfdCheckHelp);
        AutomationProperties.SetHelpText(CfdCheckButton, GuidedCopy.CfdCheckHelp);
        ToolTip.SetShowOnDisabled(CfdCheckButton, true);   // the help says why the step is off without a foil
        AutomationProperties.SetHelpText(CfdCheckCancelButton, GuidedCopy.CfdCheckRunning);
        CfdCheckCancelButton.Content = RunCopy.CancelButton;
        AutomationProperties.SetName(CfdCheckCancelButton, GuidedCopy.CfdCheckCancelName);
        CfdCheckButton.Click += (_, _) => StartCfdCheck();
        CfdCheckCancelButton.Click += (_, _) => CancelCfdCheck();
        ContinueInNotebookButton.Content = GuidedCopy.ContinueInNotebook;

        SetGoalButton.Click += (_, _) =>
        {
            string brief = (GoalBox.Text ?? "").Trim();
            if (brief.Length > 0) StartLoopStep(() => GuidedAssistantService.Goal(brief), ShowGoal);
        };
        ProposeCandidateButton.Click += (_, _) =>
        {
            if (goalSummary is { } goal) StartLoopStep(() => GuidedAssistantService.Candidate(GuidedCopy.CandidatePrompt(goal)), ShowCandidate);
        };
        SeedOptimizeButton.Click += (_, _) => StartLoopStep(() => GuidedAssistantService.OptimizeSeed(GuidedCopy.OptimizePrompt), validation =>
        {
            if (validation.ExperimentConfig is not { } config)
            {
                ShowState(GuidedCopy.NotUsable, canRetry: true);
                return;
            }
            ShowGuideStatus(GuidedCopy.OptimizeSeeded);
            OptimizeSeedAccepted?.Invoke(config);
        });
        GuidedConsentCard.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            args.Handled = true;
            consent?.TrySetResult(false);
        };
        AutomationProperties.SetName(GuidedConsentCard, GuidedCopy.ConsentHeading);
        AutomationProperties.SetName(GuidedSectionCanvas, GuidedCopy.SectionOverlayName);
        ContextualTooltipCard.LostFocus += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            // A pinned card never covers the control the user tabbed on to (WCAG 2.4.11): it closes when focus leaves it.
            if (TooltipCardPopup.IsOpen && !ContextualTooltipCard.IsKeyboardFocusWithin) CloseTooltip(restoreFocus: false);
        }, DispatcherPriority.Background);
        ContinueInNotebookButton.Click += (_, _) => ContinueInNotebookRequested?.Invoke();

        ConfigureKeyButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        OpenSettingsButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        SubmitButton.Click += (_, _) => Submit();
        PromptBox.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            args.Handled = true;
            Submit();
        };
        AskButton.Click += (_, _) => StartAsk((AskBox.Text ?? "").Trim());
        AskBox.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            args.Handled = true;
            StartAsk((AskBox.Text ?? "").Trim());
        };
        GuidedSendButton.Click += (_, _) => consent?.TrySetResult(true);
        GuidedCancelButton.Click += (_, _) => consent?.TrySetResult(false);
        InspectPayloadButton.Click += (_, _) =>
        {
            PayloadPreviewBox.IsVisible = !PayloadPreviewBox.IsVisible;
            InspectPayloadButton.Content = PayloadPreviewBox.IsVisible ? GuidedCopy.HidePayload : GuidedCopy.InspectPayload;
        };
        GuidedRetryButton.Click += (_, _) => retry?.Invoke();
        ApplyChangeButton.Click += (_, _) =>
        {
            if (component is { } assistant && preview is { } open && !busy) PendingGuided = ApplyAsync(assistant, open);
        };
        DiscardPreviewButton.Click += (_, _) =>
        {
            ClearPreview();
            FocusLater(() => PromptBox);
        };
        UseMaxRepairButton.Click += (_, _) =>
        {
            if (preview?.RepairDraft is { } repair) Replan(repair);
        };
        RefreshOverCurrentButton.Click += (_, _) =>
        {
            if (component is not null && previewDraft is { } draft && component.RecompileOverCurrent(draft) is { } next) ShowPreview(next, draft);
        };
        UndoLastAiEditButton.Click += (_, _) =>
        {
            if (component is null) return;
            ShowFeedback(component.UndoLastGuidedEdit() ? GuidedCopy.Undone : GuidedCopy.UndoNotLast);
            Refresh();
        };
        foreach (var (option, policy) in new[] { (HoldSpanOption, ArHoldPolicy.HoldSpan), (HoldAreaOption, ArHoldPolicy.HoldArea), (HoldRootChordOption, ArHoldPolicy.HoldRootChord) })
            option.IsCheckedChanged += (_, _) =>
            {
                if (!updating && option.IsChecked == true) SwitchHoldPolicy(policy);
            };
        TooltipsToggle.IsCheckedChanged += (_, _) =>
        {
            if (!updating) PendingSettingsSave = SaveTooltipsAsync(TooltipsToggle.IsChecked == true);
        };
        ContextualTooltipCard.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            args.Handled = true;
            CloseTooltip();
        };
        TooltipDismissButton.Click += (_, _) => CloseTooltip();
        TooltipDoWithAiButton.Click += (_, _) =>
        {
            if (openCard?.StarterAiPrompt is not { } starter) return;
            CloseTooltip(restoreFocus: false);
            DoWithAi(starter);
        };
        TooltipAskWhyButton.Click += (_, _) =>
        {
            if (openCard is not { } card) return;
            CloseTooltip(restoreFocus: false);
            GuidedTabs.SelectedItem = AskTab;
            AskBox.Text = card.AskWhyPrompt;
            StartAsk(card.AskWhyPrompt);
        };
        TooltipOpenControlButton.Click += (_, _) =>
        {
            if (openCard is not { } card || hints.FirstOrDefault(h => h.HintId == card.HintId) is not { } hint) return;
            CloseTooltip(restoreFocus: false);
            OpenControl(hint);
        };
        GuidedTabs.SelectionChanged += (_, _) => RefreshGuide(force: false);
        WireExplainButtons();
        Refresh();
    }

    private void WireExplainButtons()
    {
        foreach (var btn in new[] { GuidedExplainWorkflowButton, GuidedExplainSpanButton, GuidedExplainSectionButton })
        {
            btn.Click += (_, _) => { };
            btn.LiveContextProvider = () => LiveReadoutsText.Text;
            btn.OnAskAiDeeper = topic =>
            {
                if (GuidedReady)
                {
                    GuidedTabs.SelectedItem = AskTab;
                    AskBox.Text = $"Explain {topic.Title} for this active wing.";
                    AskBox.Focus();
                }
            };
        }
    }

    private void UpdateGuidedNextActions(string? diagnosis, bool proposalReady = false)
    {
        var actions = new List<AiNextActionItem>();
        if (proposalReady && preview is { Succeeded: true, AcceptAllowed: true } && ApplyChangeButton.IsEnabled)
        {
            actions.Add(new AiNextActionItem(
                "Apply / Preview Edit",
                "Commit the checked CAD geometry preview as one undoable revision",
                () =>
                {
                    if (component is { } assistant && preview is { } open && !busy)
                        PendingGuided = ApplyAsync(assistant, open);
                },
                IsPrimary: true));
        }

        actions.Add(new AiNextActionItem(
            "Sculpt Directly in CAD",
            "Focus the 4-view CAD workspace to edit planform or section control points directly",
            () =>
            {
                this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Cad);
                FocusLater(() => FindControl("PlanCanvas"));
            },
            IsPrimary: actions.Count == 0));

        actions.Add(new AiNextActionItem(
            "Evaluate in Analysis",
            "Switch to Area 3 Analysis to inspect lift, drag, spanwise loading, and Cp envelopes",
            () => this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Analysis)));

        actions.Add(new AiNextActionItem(
            "Switch to CFD Studio",
            "Return to CFD Studio 3D workspace on the active foil revision (Ctrl+\\)",
            () => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio()));

        if (!HasKey)
        {
            actions.Add(new AiNextActionItem(
                "Configure AI Key",
                "Open Assistant settings to configure a provider API key",
                () => ConfigureKeyRequested?.Invoke()));
        }

        GuidedAiNextActionsBar.BindActions(actions, diagnosis);
    }

    /// <summary>The last FR-002 submission (v2 proposals path), so a check can await prompt → consent dialog → apply.</summary>
    internal Task? PendingSubmission { get; private set; }

    /// <summary>The guided flow in progress (prepare → inline consent → send → show, or an apply), so a check can await it.</summary>
    internal Task? PendingGuided { get; private set; }

    /// <summary>The CFD check in progress (null before the first), so a check can wait for it.</summary>
    internal Task? PendingCfdCheck { get; private set; }

    /// <summary>The last save of the tooltips toggle.</summary>
    internal Task? PendingSettingsSave { get; private set; }

    /// <summary>How the consent dialog is shown. A check replaces it to drive the real dialog without a nested modal loop.</summary>
    internal Func<AssistantConsentPreviewDialog, Window, Task> ShowConsent { get; set; } = (dialog, owner) => dialog.ShowDialog(owner);

    public void Bind(AssistantComponent? assistant)
    {
        if (!ReferenceEquals(component, assistant))
        {
            ClearPreview();
            CancelCfdCheck();   // a check never reports into another workbench's sidebar
        }
        component = assistant;
        guideKey = null;
        Refresh();
    }

    private bool HasKey => component?.Hub.HasApiKey == true;
    private bool ProposalsReady => HasKey && component!.Hub.Eligibility.ProposalsEnabled;
    private bool GuidedReady => HasKey && component!.Hub.Eligibility.GuidedEnabled;
    private bool TooltipsOn => component?.Hub.CurrentSettings.ShowContextualTooltips ?? true;

    /// <summary>Reads the key, the eval receipt and today's usage from the hub (GAI-01a), and the open revision for the Guide and
    /// Ask tabs and the open preview's base (GAI-08a).</summary>
    public void Refresh()
    {
        var hub = component?.Hub;
        bool hasKey = HasKey;
        bool evaluated = hub?.Eligibility.ProposalsEnabled == true;
        bool ready = hasKey && evaluated;
        bool guided = GuidedReady;

        ConfigureKeyButton.IsVisible = !hasKey;
        OpenSettingsButton.IsVisible = hasKey && (!evaluated || !guided);   // the locked line points at it
        PromptBox.IsEnabled = ready && !busy;
        SubmitButton.IsEnabled = ready && !busy;
        GuidedLockedText.IsVisible = ready && !guided;
        AskBox.IsEnabled = guided && !busy;
        AskButton.IsEnabled = guided && !busy;
        GoalBox.IsEnabled = guided && !busy;
        SetGoalButton.IsEnabled = guided && !busy;
        ProposeCandidateButton.IsEnabled = guided && !busy && goalSummary is not null;
        SeedOptimizeButton.IsEnabled = guided && !busy;
        CfdCheckButton.IsEnabled = component?.CurrentAcceptedId is not null && cfdCheckCts is null;
        CfdCheckCancelButton.IsVisible = cfdCheckCts is not null;
        // A result of another revision is not this design's: it is withdrawn, and the step says so (CFD lens M3).
        if (shownCfdRun is { } shown && cfdCheckCts is null &&
            !string.Equals(shown.Inputs.AcceptedId, component?.CurrentAcceptedId, StringComparison.Ordinal))
        {
            ShowCfdCheckLines(null);
            SetCfdCheckLine(CfdCheckStatusText, GuidedCopy.CfdCheckStale);
        }
        ContinueInNotebookButton.IsVisible = trend.Count > 0;

        UsageChipBorder.IsVisible = hub is not null;
        if (hub is not null)
            UsageChipText.Text = AssistantCopy.DailyUsageChip(hub.DailyRequestsUsedUtc, hub.CurrentSettings.DailyRequestCap);

        if (!hasKey)
        {
            StatusBadgeText.Text = AssistantCopy.BadgeNoKey;
            StatusDetailText.Text = AssistantCopy.NoKeyNotice;
            StatusDetailText.IsVisible = true;
            if (!GuidedAiNextActionsBar.IsVisible)
                UpdateGuidedNextActions(AssistantCopy.NoKeyNotice);
        }
        else if (!evaluated)
        {
            StatusBadgeText.Text = AssistantCopy.UnevaluatedOnThisModel;
            StatusDetailText.Text = AssistantCopy.UnevaluatedDetail(AssistantEvalSuite.EvalThresholdsVersion);
            StatusDetailText.IsVisible = true;
            if (!GuidedAiNextActionsBar.IsVisible)
                UpdateGuidedNextActions(AssistantCopy.UnevaluatedOnThisModel);
        }
        else if (!guided)
        {
            StatusBadgeText.Text = GuidedCopy.ProposalsOnlyStatus(hub!.CurrentSettings.ModelId);
            StatusDetailText.IsVisible = false;
        }
        else
        {
            StatusBadgeText.Text = GuidedCopy.Ready(hub!.CurrentSettings.ModelId);
            StatusDetailText.IsVisible = false;
        }

        updating = true;
        TooltipsToggle.IsChecked = TooltipsOn;
        updating = false;
        RefreshPreviewState();
        UndoLastAiEditButton.IsVisible = component?.LastGuidedCommitId is { } last && last == component.CurrentAcceptedId;
        RefreshGuide(force: false);
    }

    // The Guide and Ask tabs read the open revision: rebuilt only when the revision, its analysis or the gate changed, so a drag frame
    // (which refreshes the sidebar) parses nothing.
    private void RefreshGuide(bool force)
    {
        if (component is null || !IsVisible)
        {
            if (component is null) SetHints([], null);
            return;
        }
        var freshness = component.AnalysisFreshnessNow;
        string key = $"{component.CurrentAcceptedId}|{freshness}|{GuidedReady}|{busy}";
        if (!force && key == guideKey) return;
        guideKey = key;
        var snapshot = component.GuideSnapshot();
        SetHints(snapshot is null ? [] : GuidedNextActions.Rank(snapshot), snapshot);
    }

    private void SetHints(IReadOnlyList<NextActionHint> ranked, GuideContextSnapshot? snapshot)
    {
        hints = ranked;
        // A rebuild must not drop the focused hint button (WCAG 2.4.3): its name is stable, so focus returns to the new one.
        string? focusedHint = (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control) is { } focused &&
                              NextStepsPanel.IsVisualAncestorOf(focused) ? focused.Name : null;
        NextStepsPanel.Children.Clear();
        if (ranked.Count == 0)
            NextStepsPanel.Children.Add(new TextBlock { Text = GuidedCopy.NoNextSteps, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        bool guided = GuidedReady;
        foreach (var hint in ranked)
        {
            var title = new TextBlock { Name = "HintTitle_" + hint.HintId, Text = $"{hint.PriorityRank}. {hint.Title}", FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            var why = new TextBlock { Text = hint.WhyText, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            why.Bind(TextBlock.ForegroundProperty, why.GetResourceObservable("MutedBrush"));
            var open = HintButton("OpenManually_", hint, GuidedCopy.OpenManually, () => OpenControl(hint));
            var spotlight = HintButton("Spotlight_", hint, GuidedCopy.Spotlight, () => { });
            spotlight.Click += (_, _) => Spotlight(hint, spotlight);
            var doWithAi = HintButton("DoWithAi_", hint, GuidedCopy.DoWithAi, () =>
            {
                if (hint.StarterAiPrompt is { } starter) DoWithAi(starter);
            });
            doWithAi.IsEnabled = guided && !busy && hint.CanDoWithAi && hint.StarterAiPrompt is not null;
            var actions = new WrapPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(open);
            actions.Children.Add(spotlight);
            actions.Children.Add(doWithAi);
            var row = new StackPanel { Spacing = 2 };
            row.Children.Add(title);
            row.Children.Add(why);
            row.Children.Add(actions);
            NextStepsPanel.Children.Add(row);
        }
        LiveReadoutsText.Text = snapshot is null || component is null ? GuidedCopy.NoOpenWing : AssistantComponent.LiveContext(snapshot, component.AnalysisReadouts);
        if (focusedHint is not null) Dispatcher.UIThread.Post(() => HintControl(focusedHint)?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
    }

    private Control? HintControl(string name) =>
        NextStepsPanel.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name);

    private void ShowGuideStatus(string text)
    {
        GuideStatusText.Text = text;
        GuideStatusText.IsVisible = text.Length > 0;
    }

    // Focus moves to the result of a flow, or back to where it started, never onto a control that just hid (WCAG 2.4.3, 4.1.3).
    private void FocusLater(Func<Control?> target) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (target() is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } control) control.Focus(NavigationMethod.Tab);
        }, DispatcherPriority.Loaded);

    // A result that arrives after a wait takes focus only if the user is still in the sidebar: focus they moved elsewhere during
    // the wait stays there, and the shell's live-region announcer reads the result instead (Ruling 318).
    private void FocusResultLater(Control result) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control { IsEffectivelyVisible: true } elsewhere &&
                !this.IsVisualAncestorOf(elsewhere)) return;
            if (result is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }) result.Focus(NavigationMethod.Tab);
        }, DispatcherPriority.Loaded);

    private static Button HintButton(string prefix, NextActionHint hint, string label, Action onClick)
    {
        var button = new Button { Name = prefix + hint.HintId, Content = label, Margin = new Avalonia.Thickness(0, 0, 4, 4) };
        button.Bind(MinHeightProperty, button.GetResourceObservable("CompactTargetSize"));
        AutomationProperties.SetName(button, $"{label}: {hint.Title}");
        ToolTip.SetTip(button, $"{label} — {hint.Title}");
        button.Click += (_, _) => onClick();
        return button;
    }

    public void FocusPrompt()
    {
        if (!PromptBox.IsEnabled) return;
        PromptBox.Focus();
        PromptBox.SelectAll();
    }

    /// <summary>Puts keyboard focus on the sidebar's first usable control: the prompt, else Configure key, else Open Settings (WCAG 2.4.3).</summary>
    public void FocusEntry()
    {
        if (!IsEffectivelyVisible) return;
        if (PromptBox.IsEnabled) FocusPrompt();
        else if (ConfigureKeyButton.IsVisible) ConfigureKeyButton.Focus();
        else if (OpenSettingsButton.IsVisible) OpenSettingsButton.Focus();
    }

    public void ShowFeedback(string message)
    {
        FeedbackText.Text = message;
        FeedbackText.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    // ---- Edit tab ------------------------------------------------------------------------------------------------------------

    private void Submit()
    {
        string prompt = (PromptBox.Text ?? "").Trim();
        if (busy || prompt.Length == 0 || component is null) return;
        if (GuidedReady) StartEdit(prompt);
        else PendingSubmission = SubmitAsync(component, prompt);
    }

    private void DoWithAi(string starter)
    {
        GuidedTabs.SelectedItem = EditTab;
        PromptBox.Text = starter;
        if (GuidedReady) StartEdit(starter);
    }

    private void StartEdit(string prompt)
    {
        if (busy || component is null || prompt.Length == 0) return;
        flowOrigin = PromptBox;
        retry = () => StartEdit(prompt);
        PendingGuided = EditAsync(component, prompt);
    }

    private async Task EditAsync(AssistantComponent assistant, string prompt)
    {
        if (assistant.CurrentAcceptedId is not { } baseId || assistant.AcceptedSourceOf(baseId) is not { } baseBytes)
        {
            ShowState(GuidedCopy.NoOpenWing, canRetry: false);
            return;
        }
        ClearPreview();
        SetBusy(true);
        try
        {
            var guideSnap = assistant.GuideSnapshot();
            string? liveCtx = guideSnap is null ? null : AssistantComponent.LiveContext(guideSnap, assistant.AnalysisReadouts);
            var stationEtas = AssistantEditPlanner.StationEtas(baseBytes);
            var movableEtas = AssistantEditPlanner.MovableChannelEtas(baseBytes);
            if (await PrepareAndConsentAsync(assistant, GuidedAssistantService.CadEdit(
                    prompt,
                    baseId,
                    sharedContextText: liveCtx,
                    existingStationEtas: stationEtas.Count > 0 ? stationEtas : null,
                    movableChannelEtas: movableEtas.Count > 0 ? movableEtas : null)) is not { } consented) return;
            ShowState(GuidedCopy.Waiting, canRetry: false);
            var edit = await assistant.Guided.SendCadEditAsync(consented.Prepared, consented.Sha256, baseBytes, baseId);
            if (edit.Preview is { } compiled && edit.Outcome.Validation?.GeometryEdit is { } draft)
            {
                HideState();
                ShowPreview(compiled, draft);
            }
            else ShowOutcome(edit.Outcome);
        }
        catch (ContractError error)
        {
            ShowState(GuidedCopy.Refusal(error.Message, error.Code), canRetry: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowPreview(CadEditPreview compiled, GeometryEditDraftSpec draft, bool takeFocus = true)
    {
        // The proposed change is announced by focus: Apply when it is admitted, else Discard (the Blocker of the E3 review).
        if (takeFocus) FocusLater(() => ApplyChangeButton.IsEffectivelyEnabled ? ApplyChangeButton : DiscardPreviewButton);
        preview = compiled;
        previewDraft = draft;
        GuidedPreviewCard.IsVisible = true;
        GuidedDiffList.ItemsSource = compiled.DiffRows.Select(GuidedCopy.DiffRow).ToArray();
        var options = compiled.HoldPolicyOptions;
        HoldPolicyPanel.IsVisible = options.Count > 0;
        updating = true;
        foreach (var (radio, policy) in new[] { (HoldSpanOption, ArHoldPolicy.HoldSpan), (HoldAreaOption, ArHoldPolicy.HoldArea), (HoldRootChordOption, ArHoldPolicy.HoldRootChord) })
        {
            var option = options.FirstOrDefault(o => o.Policy == policy);
            radio.IsVisible = option is not null;
            radio.Content = option is null ? "" : option.Admitted ? GuidedCopy.HoldOption(option) : GuidedCopy.HoldRefused(option);
            radio.IsEnabled = option?.Admitted == true;
            radio.IsChecked = compiled.ActiveHoldPolicy == policy;
        }
        updating = false;
        GuidedRefusalText.IsVisible = !compiled.Succeeded;
        GuidedRefusalText.Text = compiled.Succeeded ? "" : GuidedCopy.Refusal(compiled.ErrorMessage, compiled.ErrorCode);
        UseMaxRepairButton.IsVisible = compiled is { Succeeded: false, MaxFeasibleLimitMm: not null, RepairDraft: not null };
        UseMaxRepairButton.Content = compiled.MaxFeasibleLimitMm is { } limit ? GuidedCopy.UseMax(limit) : "";
        var missed = compiled is { Succeeded: true, CandidateSourceBytes: { } changed } && Stated?.Invoke() is { } stated ? Studio.StudioWorkspaceView.MissesOf(stated, changed)?.Missed : null;
        var disclosures = (missed ?? []).Concat(compiled.Disclosures).Concat(compiled.PhysicsPreview?.Disclosures ?? []).Distinct().ToArray();
        GuidedDisclosuresText.Text = string.Join(" ", disclosures);
        GuidedDisclosuresText.IsVisible = disclosures.Length > 0;
        RefreshPreviewState();
        ShowSectionOverlay(compiled);
        GuidedPreviewChanged?.Invoke(compiled.Succeeded ? compiled.CandidateSourceBytes : null);
        UpdateGuidedNextActions(
            compiled.Succeeded ? GuidedCopy.PreviewReady(compiled.DiffRows.Count) : GuidedRefusalText.Text,
            proposalReady: compiled.Succeeded && compiled.AcceptAllowed);
    }

    // H7: the proposed section of the first station the edit changes, over its accepted section, from the candidate bytes.
    private void ShowSectionOverlay(CadEditPreview compiled)
    {
        var sections = compiled is { Succeeded: true, CandidateSourceBytes: { } candidate }
            && component?.AcceptedSourceOf(compiled.BaseAcceptedId) is { } baseBytes
                ? GuidedSectionPreview.FirstChangedSection(baseBytes, candidate)
                : null;
        GuidedSectionCanvas.Profile = sections?.Accepted;
        GuidedSectionCanvas.PreviewProfile = sections?.Proposed;
        GuidedSectionCanvas.IsVisible = sections is not null;
        GuidedSectionCanvas.InvalidateVisual();
    }

    // Apply Change is enabled only for an admitted plan over the open revision (GAI-04b, GAI-08a).
    private void RefreshPreviewState()
    {
        if (preview is not { } open)
        {
            GuidedPreviewCard.IsVisible = false;
            return;
        }
        bool drift = component is not null && !string.Equals(component.CurrentAcceptedId, open.BaseAcceptedId, StringComparison.Ordinal);
        BaseDriftText.IsVisible = drift;
        RefreshOverCurrentButton.IsVisible = drift;
        bool admitted = open is { Succeeded: true, AcceptAllowed: true } && !drift;
        ApplyChangeButton.IsEnabled = admitted && !busy;
        // A disabled Apply always has a visible reason beside it (the drift line, or the refusal line).
        if (!admitted && !drift && string.IsNullOrEmpty(GuidedRefusalText.Text))
            GuidedRefusalText.Text = GuidedCopy.Refusal(open.ErrorMessage, open.ErrorCode);
        GuidedRefusalText.IsVisible = !admitted && !drift;
        AutomationProperties.SetHelpText(ApplyChangeButton,
            admitted ? GuidedCopy.PreviewReady(open.DiffRows.Count) : drift ? AssistantCopy.BaseRevisionDriftNotice : GuidedRefusalText.Text ?? "");
    }

    private void Replan(GeometryEditDraftSpec draft, bool takeFocus = true)
    {
        if (component is null || preview is not { } open || component.AcceptedSourceOf(open.BaseAcceptedId) is not { } baseBytes) return;
        ShowPreview(component.Guided.Preview(baseBytes, open.BaseAcceptedId, draft), draft, takeFocus);
    }

    // Switching the hold policy re-plans locally with no request (GAI-05a).
    private void SwitchHoldPolicy(ArHoldPolicy policy)
    {
        if (previewDraft is not { } draft) return;
        var ops = draft.Operations.Select(op => op.Kind == GeometryEditOpKind.SetDrivingDimension && op.Dimension == DrivingDimension.AspectRatio
            ? op with { HoldPolicy = policy } : op).ToArray();
        Replan(draft with { Operations = ops }, takeFocus: false);   // focus stays in the radio group
    }

    private void ClearPreview()
    {
        bool had = preview is not null;
        preview = null;
        previewDraft = null;
        GuidedPreviewCard.IsVisible = false;
        GuidedDiffList.ItemsSource = null;
        GuidedSectionCanvas.IsVisible = false;
        GuidedSectionCanvas.PreviewProfile = null;
        GuidedSectionCanvas.Profile = null;
        if (had) GuidedPreviewChanged?.Invoke(null);
    }

    private async Task ApplyAsync(AssistantComponent assistant, CadEditPreview open)
    {
        SetBusy(true);
        try
        {
            var outcome = await assistant.ApplyCadPreviewAsync(open);
            if (outcome is CommitOutcome.Committed committed)
            {
                ClearPreview();
                var reanalysis = assistant.Reanalyze();
                if (reanalysis is not null) RecordTrend(reanalysis);
                string fb = committed.Report + GuidedCopy.NextAfterApply(reanalysis?.Hints.FirstOrDefault()?.Title);
                ShowFeedback(fb);
                UpdateGuidedNextActions(fb);
                FocusLater(() => UndoLastAiEditButton.IsVisible ? UndoLastAiEditButton : PromptBox);
            }
            else if (outcome is CommitOutcome.Refused refused)
            {
                GuidedRefusalText.Text = GuidedCopy.Refusal(refused.Copy, refused.Code);
                GuidedRefusalText.IsVisible = true;
                UpdateGuidedNextActions(GuidedRefusalText.Text);
            }
        }
        finally
        {
            SetBusy(false);
            guideKey = null;
            Refresh();
        }
    }

    // FR-038: each applied iteration's re-analysis, newest last, so the trend across iterations reads top-down.
    private void RecordTrend(GuidedReanalysis reanalysis)
    {
        trend.Add(GuidedCopy.TrendRow(trend.Count + 1, reanalysis.Estimates.SpanMeters, reanalysis.Estimates.AreaSquareMeters,
            reanalysis.Estimates.AspectRatio, reanalysis.Physics?.TakeoffSpeedKn));
        TrendList.ItemsSource = trend.ToArray();
        TrendPanel.IsVisible = true;
    }

    // ---- FR-038: the CFD check (W6 round 3) -----------------------------------------------------------------------------------

    private void StartCfdCheck()
    {
        if (component is null || cfdCheckCts is not null) return;
        PendingCfdCheck = CfdCheckAsync(component);
    }

    private void CancelCfdCheck()
    {
        try { cfdCheckCts?.Cancel(); }
        catch (ObjectDisposedException) { }   // the check ended between the click and the cancel
    }

    // Runs on the UI thread: the step's states are idle, running (Cancel shown), refused, done (the run's state and lines) and failed.
    private async Task CfdCheckAsync(AssistantComponent assistant)
    {
        using var cts = new CancellationTokenSource();
        cfdCheckCts = cts;
        ShowCfdCheckLines(null);
        SetCfdCheckLine(CfdCheckRetentionText, null);
        SetCfdCheckLine(CfdCheckStatusText, GuidedCopy.CfdCheckRunning);
        Refresh();
        FocusLater(() => CfdCheckCancelButton);
        try
        {
            // Ruling 333 D6: the trim is stated when it happens, so a check that is then cancelled or fails still says it.
            ShowCfdCheck(await assistant.RunCfdCheckAsync(cts.Token, freed => SetCfdCheckLine(CfdCheckRetentionText, freed)));
        }
        catch (OperationCanceledException)
        {
            SetCfdCheckLine(CfdCheckStatusText, GuidedCopy.CfdCheckCancelled);
        }
        catch (ContractError error)
        {
            SetCfdCheckLine(CfdCheckStatusText, GuidedCopy.CfdCheckFailed(error.Reason ?? error.Code));
        }
        catch (Exception error)
        {
            // The UI boundary of a fire-and-forget step, as the Run area's Run: any other failure (the substrate's process and file
            // errors) is shown, never left behind a "Running" line on a faulted task nobody observes.
            SetCfdCheckLine(CfdCheckStatusText, GuidedCopy.CfdCheckFailed(error.Message));
        }
        finally
        {
            // The outcome is announced by focus only when focus is still on the step: a user who moved on keeps their focus.
            bool focusOnStep = FocusIsOnCfdStep();
            cfdCheckCts = null;
            Refresh();
            if (focusOnStep) FocusLater(() => CfdCheckStatusText);
        }
    }

    private bool FocusIsOnCfdStep() => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() switch
    {
        null => true,
        Control focused => focused.Name?.StartsWith("CfdCheck", StringComparison.Ordinal) == true,
        _ => false
    };

    /// <summary>Shows a CFD check's outcome in the loop: the refusal in the Run area's words, or the run's state, its lens label, its
    /// converged label and its reference lines, each read the way the Run area reads them.</summary>
    internal void ShowCfdCheck(GuidedCfdCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (check.Run is not { } run)
        {
            ShowCfdCheckLines(null);
            SetCfdCheckLine(CfdCheckStatusText, check.Refusal is { } refusal ? RunCopy.Refusal(refusal) : RunCopy.SolverNotReadyBadge);
            return;
        }
        SetCfdCheckLine(CfdCheckStatusText, GuidedCopy.CfdCheckFinished(run.RunKey[..12], CfdRunProjection.StateDisplay(run)));
        ShowCfdCheckLines(run);
    }

    private void ShowCfdCheckLines(CfdRunRecord? run)
    {
        shownCfdRun = run;
        bool intact = run is not null && CfdRunRecords.VerifyRun(run);
        var readout = run is null ? null : RunCopy.CaseReadoutOf(run, intact);
        SetCfdCheckLine(CfdCheckCaseLabelText, readout?.CaseLabel);
        SetCfdCheckLine(CfdCheckConvergedText, run is null ? null : CfdRunProjection.ConvergedLabel(run, intact));
        // The gate's verdict beside the converged label, as the Run area shows it (CFD lens M1: a post-solve gate can fail).
        SetCfdCheckLine(CfdCheckMeshGateText, run is null ? null : RunCopy.MeshGateHeading + ": " + CfdRunProjection.MeshGateDisplay(run));
        SetCfdCheckLine(CfdCheckClText, readout?.ClLine);
        SetCfdCheckLine(CfdCheckCdText, readout?.CdLine);
    }

    private static void SetCfdCheckLine(TextBlock line, string? text)
    {
        line.Text = text ?? "";
        line.IsVisible = text is not null;
    }

    // ---- Ask tab -------------------------------------------------------------------------------------------------------------

    private void StartAsk(string question)
    {
        if (busy || component is null || question.Length == 0) return;
        flowOrigin = AskBox;
        retry = () => StartAsk(question);
        PendingGuided = AskAsync(component, question);
    }

    private async Task AskAsync(AssistantComponent assistant, string question)
    {
        SetBusy(true);
        try
        {
            var snapshot = assistant.GuideSnapshot();
            string context = snapshot is null ? assistant.AnalysisReadouts : AssistantComponent.LiveContext(snapshot, assistant.AnalysisReadouts);
            if (await PrepareAndConsentAsync(assistant, GuidedAssistantService.Ask(question, context)) is not { } consented) return;
            ShowState(GuidedCopy.Waiting, canRetry: false);
            var outcome = await assistant.Guided.SendAsync(consented.Prepared, consented.Sha256);
            ShowOutcome(outcome);
        }
        catch (ContractError error)
        {
            ShowState(GuidedCopy.Refusal(error.Message, error.Code), canRetry: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    // ---- FR-038: goal, candidate, optimize seed ------------------------------------------------------------------------------

    private void StartLoopStep(Func<GuidedRequest> build, Action<AssistantResponseValidation> shown)
    {
        if (busy || component is null) return;
        flowOrigin = GoalBox;
        retry = () => StartLoopStep(build, shown);
        PendingGuided = LoopStepAsync(component, build(), shown);
    }

    private async Task LoopStepAsync(AssistantComponent assistant, GuidedRequest request, Action<AssistantResponseValidation> shown)
    {
        SetBusy(true);
        try
        {
            if (await PrepareAndConsentAsync(assistant, request) is not { } consented) return;
            ShowState(GuidedCopy.Waiting, canRetry: false);
            var outcome = await assistant.Guided.SendAsync(consented.Prepared, consented.Sha256);
            if (outcome is { State: GuidedCallState.Shown, Validation: { } validation })
            {
                HideState();
                shown(validation);
            }
            else ShowOutcome(outcome);
        }
        catch (ContractError error)
        {
            ShowState(GuidedCopy.Refusal(error.Message, error.Code), canRetry: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowGoal(AssistantResponseValidation validation)
    {
        if (validation.RequirementDecomp is not { } brief)
        {
            ShowState(GuidedCopy.NotUsable, canRetry: true);
            return;
        }
        goalSummary = brief.Summary;
        GoalSummaryText.Text = brief.Summary;
        GoalSummaryText.IsVisible = true;
        AutomationProperties.SetName(GoalSummaryText, GuidedCopy.Goal(brief.Summary));
        UpdateGuidedNextActions(brief.Summary);
    }

    private void ShowCandidate(AssistantResponseValidation validation)
    {
        if (validation.CandidateIntent is not { } candidate)
        {
            ShowState(GuidedCopy.NotUsable, canRetry: true);
            return;
        }
        CandidateSummaryText.Text = GuidedCopy.Candidate(candidate);
        CandidateSummaryText.IsVisible = true;
        UpdateGuidedNextActions(CandidateSummaryText.Text);
    }

    // ---- consent and outcomes ------------------------------------------------------------------------------------------------

    /// <summary>The AI-04 step inline: the gate and the byte-exact payload, then the user's Send or Cancel. Nothing leaves before Send.</summary>
    private async Task<(GuidedPrepared Prepared, string Sha256)?> PrepareAndConsentAsync(AssistantComponent assistant, GuidedRequest request)
    {
        ShowState(GuidedCopy.Preparing, canRetry: false);
        var prepared = await assistant.Guided.PrepareAsync(request);
        if (prepared.Blocked is { } blocked || prepared.Call is not { } call)
        {
            ShowOutcome(prepared.Blocked ?? new GuidedCallOutcome(request.Step, GuidedCallState.Blocked, null, null, null, null, null));
            return null;
        }
        HideState();
        var payload = call.Payload;
        PayloadSizeText.Text = GuidedCopy.PayloadSize(payload.PromptUtf8Bytes);
        PayloadHashText.Text = GuidedCopy.PayloadHash(payload.PayloadSha256);
        RedactionCountersText.Text = AssistantCopy.RedactionSummaryLine(payload.Summary);
        PayloadPreviewBox.Text = payload.CanonicalWirePreview;
        PayloadPreviewBox.IsVisible = false;
        InspectPayloadButton.Content = GuidedCopy.InspectPayload;
        GuidedConsentCard.IsVisible = true;
        consent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(() => GuidedSendButton.Focus(), DispatcherPriority.Loaded);
        bool approved;
        try
        {
            approved = await consent.Task;
        }
        finally
        {
            consent = null;
            GuidedConsentCard.IsVisible = false;
        }
        if (approved) return (prepared, payload.PayloadSha256);
        FocusLater(() => flowOrigin);
        await assistant.Hub.RecordDeclinedAsync(call);
        UpdateGuidedNextActions("Request cancelled before sending. Nothing left your computer.");
        return null;
    }

    private void ShowOutcome(GuidedCallOutcome outcome)
    {
        switch (outcome.State)
        {
            case GuidedCallState.Shown when outcome.Validation?.ContextualQa is { } answer:
                HideState();
                AskAnswerText.Text = answer.Text;
                AskAnswerText.IsVisible = true;
                AskCitationsText.Text = GuidedCopy.Citations(answer.Citations);
                AskCitationsText.IsVisible = answer.Citations.Count > 0;
                AskDisclosuresText.Text = string.Join(" ", answer.Disclosures);
                AskDisclosuresText.IsVisible = answer.Disclosures.Count > 0;
                AskWithheldText.IsVisible = false;
                // Avalonia 11.3 raises no UIA LiveRegionChanged for a text shown by IsVisible (measured out of process,
                // UiaOutOfProcess_LiveRegion_AskAnswerText), so the answer is announced by focus, or by the announcer when
                // the user left the sidebar during the wait. Its help text carries the citations and disclosures.
                AutomationProperties.SetHelpText(AskAnswerText, string.Join(" ",
                    new[] { AskCitationsText.IsVisible ? AskCitationsText.Text : null, AskDisclosuresText.Text }.Where(t => !string.IsNullOrEmpty(t))));
                UpdateGuidedNextActions(answer.Text);
                FocusResultLater(AskAnswerText);
                break;
            case GuidedCallState.Withheld when outcome.Step == GuidedStep.Ask:
                HideState();
                AskAnswerText.Text = "";
                AskAnswerText.IsVisible = false;
                AskCitationsText.IsVisible = false;
                AskDisclosuresText.IsVisible = false;
                AskWithheldText.Text = GuidedCopy.AskWithheld;
                AskWithheldText.IsVisible = true;
                UpdateGuidedNextActions(GuidedCopy.AskWithheld);
                FocusResultLater(AskWithheldText);   // announced by focus, as the answer is
                break;
            case GuidedCallState.Timeout or GuidedCallState.RateLimited or GuidedCallState.Failed:
                ShowState(outcome.Message ?? GuidedCopy.GuidedPreviewNotAdmitted, canRetry: true);
                break;
            default:
                ShowState(GuidedCopy.Refusal(outcome.Message ?? outcome.Validation?.Message, outcome.Code), canRetry: false);
                break;
        }
    }

    private void ShowState(string text, bool canRetry)
    {
        GuidedStateText.Text = text;
        GuidedStateCard.IsVisible = true;
        GuidedRetryButton.IsVisible = canRetry;
        GuidedRetryButton.IsEnabled = canRetry;
        if (!string.Equals(text, GuidedCopy.Preparing, StringComparison.Ordinal) &&
            !string.Equals(text, GuidedCopy.Waiting, StringComparison.Ordinal))
        {
            UpdateGuidedNextActions(text);
        }
        // A failure is announced by focus on its Retry; Avalonia's Windows peer is not shown to raise LiveRegionChanged.
        if (canRetry) FocusLater(() => GuidedRetryButton);
    }

    private void HideState()
    {
        GuidedStateCard.IsVisible = false;
        GuidedRetryButton.IsVisible = false;
    }

    private void SetBusy(bool value)
    {
        busy = value;
        Refresh();
    }

    // ---- Guide tab: Open manually, Spotlight, tooltip card ------------------------------------------------------------------

    private void OpenControl(NextActionHint hint)
    {
        component?.RevealControl(hint);
        Dispatcher.UIThread.Post(() => FindControl(hint.TargetControlId)?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
    }

    // Spotlight shows where the step's control is; with Tooltips On (GAI-02a) it pins the step's card to that control, clear of the
    // plan view, and moves focus into the card. Without a key no card opens (GAI-01a); with Tooltips Off none either (GAI-02b).
    private void Spotlight(NextActionHint hint, Control opener)
    {
        // Spotlight points at a CAD control where it is (the foil's Properties rows); only Open manually changes area.
        ShowGuideStatus("");
        if (hint.TargetArea != "Cad")
        {
            ShowGuideStatus(GuidedCopy.SpotlightElsewhere);
            return;
        }
        component?.RevealControl(hint);
        if (!HasKey || !TooltipsOn)
        {
            // No card without a key (GAI-01a) or with Tooltips Off (GAI-02b); the control itself is still pointed at.
            FocusLater(() => FindControl(hint.TargetControlId));
            ShowGuideStatus(GuidedCopy.SpotlightNoCard);
            return;
        }
        var card = GuidedNextActions.Tooltips([hint])[0];
        // The reveal lays the target out first; the card opens once it is there.
        Dispatcher.UIThread.Post(() => OpenTooltip(card, opener), DispatcherPriority.Loaded);
    }

    private void OpenTooltip(ContextualTooltipCard card, Control opener)
    {
        if (!TooltipsOn || FindControl(card.TargetControlId) is not { } anchor)
        {
            ShowGuideStatus(GuidedCopy.SpotlightElsewhere);
            return;
        }
        openCard = card;
        tooltipReturnFocus = opener.Name;
        TooltipCardTitleText.Text = card.Title;
        // Each action names the step it acts on (WCAG 2.4.6, 4.1.2): focus lands on Open control, not on a bare verb.
        foreach (var (button, label) in new[] { (TooltipDoWithAiButton, GuidedCopy.DoWithAi), (TooltipAskWhyButton, GuidedCopy.AskWhy),
                     (TooltipOpenControlButton, GuidedCopy.OpenControl), (TooltipDismissButton, GuidedCopy.Dismiss) })
            AutomationProperties.SetName(button, $"{label}: {card.Title}");
        AutomationProperties.SetHelpText(TooltipOpenControlButton, card.WhyText);
        TooltipCardWhyText.Text = card.WhyText;
        TooltipDoWithAiButton.IsVisible = true;
        TooltipDoWithAiButton.IsEnabled = GuidedReady && card.StarterAiPrompt is not null;
        TooltipAskWhyButton.IsEnabled = GuidedReady;
        TooltipCardPopup.PlacementTarget = anchor;
        PlaceTooltipClearOfPlan(anchor);
        TooltipCardPopup.IsOpen = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (TooltipCardPopup.IsOpen) TooltipOpenControlButton.Focus(NavigationMethod.Tab);
        }, DispatcherPriority.Loaded);
    }

    // The card opens below its control and never reaches into the plan view where the handles are (GAI-02a, DESIGN.md §12): left of
    // the plan it grows leftward from the control's right edge, no wider than the room there; elsewhere it grows rightward.
    private void PlaceTooltipClearOfPlan(Control anchor)
    {
        const double Floor = 160;
        double widest = this.TryFindResource("GuidedTipCardMaxWidth", out var token) && token is double d ? d : 300;
        TooltipCardPopup.Placement = PlacementMode.BottomEdgeAlignedLeft;
        ContextualTooltipCard.MaxWidth = widest;
        if (TopLevel.GetTopLevel(this) is not { } top || FindControl("PlanCanvas") is not { } plan) return;
        if (anchor.TranslatePoint(default, top) is not { } anchorAt || plan.TranslatePoint(default, top) is not { } planAt) return;
        if (anchorAt.X >= planAt.X + plan.Bounds.Width) return;
        TooltipCardPopup.Placement = PlacementMode.BottomEdgeAlignedRight;
        ContextualTooltipCard.MaxWidth = Math.Clamp(anchorAt.X + anchor.Bounds.Width, Floor, widest);
    }

    private void CloseTooltip(bool restoreFocus = true)
    {
        TooltipCardPopup.IsOpen = false;
        openCard = null;
        if (restoreFocus && tooltipReturnFocus is { } name) HintControl(name)?.Focus(NavigationMethod.Tab);
        tooltipReturnFocus = null;
    }

    private Control? FindControl(string name) =>
        TopLevel.GetTopLevel(this) is { } top
            ? top.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
            : null;

    private async Task SaveTooltipsAsync(bool on)
    {
        if (component is null) return;
        var hub = component.Hub;
        await hub.SaveSettingsAsync(hub.CurrentSettings with { ShowContextualTooltips = on });
        if (!on) CloseTooltip(restoreFocus: false);
    }

    // ---- the FR-002 proposals path (a v2 receipt) ----------------------------------------------------------------------------

    private async Task SubmitAsync(AssistantComponent assistant, string prompt)
    {
        busy = true;
        Refresh();
        ShowFeedback(AssistantCopy.CadPreparingPreviewStatus);
        try
        {
            var preparation = await assistant.PrepareCadPreviewAsync(prompt);
            if (!preparation.Allowed)
            {
                string blockedMsg = preparation.Preview.Message ?? AssistantCopy.NoKeyNotice;
                ShowFeedback(blockedMsg);
                UpdateGuidedNextActions(blockedMsg);
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner) return;

            var dialog = new AssistantConsentPreviewDialog(
                assistant.Hub,
                preparation.Preview.Prepared!,
                preparation.ValidationInput!,
                currentAcceptedIdProvider: () => assistant.CurrentAcceptedId,
                planGeometryEdit: assistant.PreviewGeometryEdit,
                onRefreshOverCurrentRevision: async () =>
                {
                    var next = await assistant.PrepareCadPreviewAsync(prompt);
                    if (next.Allowed) return (next.Preview.Prepared!, next.ValidationInput!);
                    ShowFeedback(next.Preview.Message ?? AssistantCopy.NoKeyNotice);
                    return null;
                })
            {
                RequestedThemeVariant = owner.ActualThemeVariant
            };
            await ShowConsent(dialog, owner);

            ShowFeedback("");
            if (dialog.EditPromptRequested)
            {
                busy = false;
                Refresh();
                UpdateGuidedNextActions("Prompt returned for editing.");
                FocusPrompt();
                return;
            }
            if (dialog.Accepted && dialog.ExecutionResult?.Validation?.GeometryEdit is GeometryEditDraftSpec edit)
            {
                string applied = AssistantComponent.ApplyFeedback(await assistant.ApplyGeometryEditAsync(edit));
                ShowFeedback(applied);
                UpdateGuidedNextActions(applied);
            }
            else
            {
                string terminalMsg = dialog.ExecutionResult?.Validation?.DisplayText
                    ?? dialog.ExecutionResult?.ErrorMessage
                    ?? "CAD preview ended without changing the foil.";
                UpdateGuidedNextActions(terminalMsg);
            }
        }
        finally
        {
            busy = false;
            Refresh();
            FocusEntry();
        }
    }
}
