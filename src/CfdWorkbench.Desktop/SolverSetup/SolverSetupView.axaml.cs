using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.SolverSetup;

/// <summary>
/// Non-blocking Guided Solver Setup Dock document view (Ruling 69, docs/design/guided-solver-setup.md,
/// docs/mockups/solver-setup.html). Binds to <see cref="SolverSetupService"/> and <see cref="SolverSetupProjection"/>;
/// never mutates WSL distros or HKCU registry on view open.
/// </summary>
public partial class SolverSetupView : UserControl
{
    private const string AppVersion = "0.1.0";
    public const double AssistantCollapseWidthBreakpoint = 1100.0;

    private SolverSetupService? service;
    /// <summary>With no service there is no record, and no Linux to ask about.</summary>
    private static readonly ReadRegistration NoLinux = _ => new RegistrationNow(false, null);
    private Assistant.AssistantRuntimeHub? assistantHub;
    private string? lastCardStepId;
    private string? lastTermsStepId;
    private bool updatingTermsExpander;
    private readonly HashSet<string> shownTermsIds = new(StringComparer.Ordinal);
    private string? suggestedStepId;
    private bool? userAssistantOverride;

    public SolverSetupView()
    {
        InitializeComponent();

        HeaderTitleText.Text = SolverSetupCopy.VerbTitle;
        RefreshSurveyButton.Content = SolverSetupCopy.RefreshSurveyButton;
        CopyReportButton.Content = SolverSetupCopy.CopyReportButton;
        CloseSetupButton.Content = SolverSetupCopy.DoneButton;
        SurveyHeadingText.Text = SolverSetupCopy.SurveySectionHeading;
        SurveyEmptyNote.Text = SolverSetupCopy.SurveyNotRunNote;
        RouteBadgeText.Text = SolverSetupCopy.RecommendedBadge;
        OtherOptionsExpander.Header = SolverSetupCopy.OtherOptionsHeading;
        StartSetupButton.Content = SolverSetupCopy.StartSetupButton;
        RouteNotNowButton.Content = SolverSetupCopy.NotNowButton;
        StepNotNowButton.Content = SolverSetupCopy.NotNowButton;
        TermsHeadingText.Text = SolverSetupCopy.TermsHeading;
        TermsExpander.Header = SolverSetupCopy.ShowLicenceHeader;
        WireLicenceExpander(TermsExpander);
        InstallTestedNoteText.Text = SolverSetupCopy.InstallTestedNote;
        InstallTestedButton.Content = SolverSetupCopy.InstallTestedButton;
        UseMineAnywayButton.Content = SolverSetupCopy.UseMineAnywayButton;
        NeedsRestartBodyText.Text = SetupRunCopy.RestartNeeded;
        RestartLaterButton.Content = SolverSetupCopy.RestartLaterButton;
        FailureCopyReportButton.Content = SolverSetupCopy.CopyReportButton;
        BackToAnalysisButton.Content = SolverSetupCopy.BackToAnalysisButton;
        ReadyDoneButton.Content = SolverSetupCopy.DoneButton;
        RemoveInstalledButton.Content = SolverSetupCopy.RemoveInstalledButton;
        FailureRemoveButton.Content = SolverSetupCopy.RemoveInstalledButton;
        RemoveConfirmButton.Content = SolverSetupCopy.RemoveConfirmButton;
        RemoveKeepButton.Content = SolverSetupCopy.RemoveKeepButton;
        WaitTryAgainButton.Content = SolverSetupCopy.WaitTryAgainButton;
        WaitStopButton.Content = SolverSetupCopy.StopRunButton;
        PlanHeadingText.Text = SolverSetupCopy.PlanHeading;
        PlanLeadText.Text = SolverSetupCopy.PlanLead;
        StopRunButton.Content = SolverSetupCopy.StopRunButton;
        AutomationProperties.SetName(StopRunButton, SolverSetupCopy.StopRunButton);
        TechnicalDetailsExpander.Header = SolverSetupCopy.TechnicalDetailsHeading;
        CopyDetailsButton.Content = SolverSetupCopy.CopyDetailsButton;
        AssistantDisclosureText.Text = SolverSetupCopy.AssistantDisclosure;
        AssistantOfflineNoteText.Text = SolverSetupCopy.AssistantOfflineNote;
        AssistantAskButton.Content = SolverSetupCopy.AssistantAskButton;
        AssistantUseSuggestionButton.Content = SolverSetupCopy.AssistantUseSuggestion;

        RefreshSurveyButton.Click += (_, _) => _ = RunSurveyAsync();
        CopyReportButton.Click += (_, _) => CopyReport();
        FailureCopyReportButton.Click += (_, _) => CopyReport();
        CloseSetupButton.Click += (_, _) => CloseRequested?.Invoke();
        RouteNotNowButton.Click += (_, _) => CloseRequested?.Invoke();
        StepNotNowButton.Click += (_, _) => CloseRequested?.Invoke();
        ReadyDoneButton.Click += (_, _) => CloseRequested?.Invoke();
        BackToAnalysisButton.Click += (_, _) => BackToAnalysisRequested?.Invoke();
        StartSetupButton.Click += (_, _) => _ = RunSurveyAsync();
        PrimaryActionButton.Click += (_, _) => OnPrimaryStepAction();
        RunAllButton.Click += (_, _) => OnRunAll();
        StopRunButton.Click += (_, _) => OnStopRun();
        InstallTestedButton.Click += (_, _) => StartNote(InstallTestedBuildAsync);
        UseMineAnywayButton.Click += (_, _) => StartNote(UseMineAnywayAsync);
        RestartLaterButton.Click += (_, _) => ShowReceipt(SolverSetupCopy.RestartLaterStatus);
        RetryStepButton.Click += (_, _) =>
        {
            if (CurrentRun is not { IsCompleted: false }) CurrentRun = RetryStepAsync();
        };
        CopyDetailsButton.Click += (_, _) => CopyTechnicalDetails();
        RemoveInstalledButton.Click += (_, _) => AskRemove();
        FailureRemoveButton.Click += (_, _) => AskRemove();
        RemoveConfirmButton.Click += (_, _) => StartNote(RemoveInstalledAsync);
        RemoveKeepButton.Click += (_, _) => RemoveConfirmPanel.IsVisible = false;
        WaitTryAgainButton.Click += (_, _) => tryWaitAgain?.Invoke();
        WaitStopButton.Click += (_, _) => (runStop ?? lookStop)?.Cancel();
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(NoteRestartIfShown, DispatcherPriority.Loaded);
        AssistantAskButton.Click += async (_, _) => await OnAskAssistantAsync();
        AssistantUseSuggestionButton.Click += (_, _) => OnUseAssistantSuggestion();
        AssistantConfigureKeyButton.Content = Assistant.AssistantCopy.ConfigureKeyButton;
        AssistantConfigureKeyButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        ToggleAssistantButton.Click += (_, _) =>
        {
            userAssistantOverride = !AssistantPane.IsVisible;
            ApplyAssistantPaneVisibility();
        };
        SolverExplainOpenFoamButton.Click += (_, _) => { };
        SolverExplainOpenFoamButton.LiveContextProvider = () =>
            $"{HeaderStatusText.Text} · {HeaderRouteText.Text}";
        SolverExplainOpenFoamButton.OnAskAiDeeper = topic =>
        {
            if (AssistantPromptBox.IsEnabled)
            {
                AssistantPromptBox.Text = $"Explain {topic.Title} for my current setup step.";
                AssistantPromptBox.Focus();
            }
        };
        SizeChanged += (_, e) => ApplyAssistantPaneVisibility(e.NewSize.Width);

        SessionId = "sess-" + Guid.NewGuid().ToString("N")[..8];
        ViewModel = SolverSetupProjection.Build(null, null, [], NoLinux, SessionId, hasApiKey: false);
        Render(ViewModel);
        ApplyAssistantPaneVisibility();
    }

    private void ApplyAssistantPaneVisibility(double? measuredWidth = null)
    {
        double width = measuredWidth ?? Bounds.Width;
        bool show = userAssistantOverride ?? (width <= 0 || width >= AssistantCollapseWidthBreakpoint);
        AssistantPane.IsVisible = show;
        ToggleAssistantButton.IsChecked = show;
    }

    /// <summary>Raised when an action inside Solver setup wants to report a status line to the shell strip.</summary>
    public event Action<StatusReport>? Reported;

    /// <summary>Raised whenever the derived <see cref="SolverStatusSummary"/> changes so the status strip follows.</summary>
    public event Action<SolverStatusSummary>? StatusChanged;

    /// <summary>Raised when the user clicks Done or Not now.</summary>
    public event Action? CloseRequested;

    /// <summary>Raised when the user clicks Back to my analysis in the Ready state.</summary>
    public event Action? BackToAnalysisRequested;

    /// <summary>Raised when the user clicks Configure key inside the AI-11 assistant card.</summary>
    public event Action? ConfigureKeyRequested;

    public void BindAssistant(Assistant.AssistantRuntimeHub hub)
    {
        assistantHub = hub ?? throw new ArgumentNullException(nameof(hub));
        RefreshAssistantStatus();
    }

    public void RefreshAssistantStatus()
    {
        HasApiKey = explicitHasApiKey || (assistantHub?.HasApiKey == true);
        RefreshProjection();
    }

    public void SetApiKeyAvailable(bool available)
    {
        explicitHasApiKey = available;
        bool resolved = explicitHasApiKey || (assistantHub?.HasApiKey == true);
        if (HasApiKey == resolved && assistantHub is null) return;
        HasApiKey = resolved;
        RefreshProjection();
    }

    private bool explicitHasApiKey;
    public SolverSetupViewModel ViewModel { get; private set; }
    public string SessionId { get; private set; }
    public string? SelectedRouteId { get; private set; }
    public string? LastCopiedReport { get; private set; }
    public bool HasApiKey { get; private set; }
    public IReadOnlySet<string> ShownTermsIds => shownTermsIds;

    public void BindService(
        SolverSetupService setupService,
        string? selectedRouteId = null,
        string? sessionId = null,
        bool hasApiKey = false)
    {
        ArgumentNullException.ThrowIfNull(setupService);
        service = setupService;
        if (!string.IsNullOrWhiteSpace(sessionId))
            SessionId = sessionId;
        SelectedRouteId = selectedRouteId;
        explicitHasApiKey = hasApiKey;
        HasApiKey = explicitHasApiKey || (assistantHub?.HasApiKey == true);
        shownTermsIds.Clear();
        lastTermsStepId = null;
        RefreshProjection();
    }

    public void RefreshProjection()
    {
        if (service is null)
        {
            ViewModel = SolverSetupProjection.Build(null, null, [], NoLinux, SessionId, HasApiKey, shownTermsIds);
            Render(ViewModel);
            return;
        }

        ViewModel = service.Project(SelectedRouteId, SessionId, HasApiKey, shownTermsIds);
        if (SelectedRouteId is null && ViewModel.RouteId is not null)
            SelectedRouteId = ViewModel.RouteId;
        Render(ViewModel);
        StatusChanged?.Invoke(ViewModel.StatusSummary);
    }

    public Task RunSurveyAsync(CancellationToken cancellationToken = default) => LookAsync(verifyExisting: true, cancellationToken);

    private CancellationTokenSource? lookStop;
    private Action? tryWaitAgain;

    /// <summary>Looks at the computer; false when the person stopped it or closed setup meanwhile, so nothing may follow from it.</summary>
    private async Task<bool> LookAsync(bool verifyExisting, CancellationToken cancellationToken = default)
    {
        if (service is null) return false;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lookStop = stop;
        RemoveConfirmPanel.IsVisible = false;
        RefreshSurveyButton.IsEnabled = false;
        try
        {
            var result = await service.RunSurveyAsync(stop.Token, WaitSink(), verifyExisting);
            if (SelectedRouteId is null && result.RecommendedRoute is not null)
                SelectedRouteId = result.RecommendedRoute.Id;
            RefreshProjection();
            return !stop.IsCancellationRequested;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            ShowReceipt(SetupRunCopy.StoppedByYou);
            return false;
        }
        catch (SetupNotesException e)
        {
            ShowReceipt(e.Message);
            return false;
        }
        finally
        {
            if (ReferenceEquals(lookStop, stop)) lookStop = null;
            ShowWait(null);
            RefreshSurveyButton.IsEnabled = true;
        }
    }

    private CancellationTokenSource? retryStop;

    /// <summary>
    /// Setup was closed, where nobody can see or stop it any more: the whole plan ends, that is the look under way, the step that runs (it
    /// ends where it can) and every step after it.
    /// </summary>
    internal void EndPlan()
    {
        retryStop?.Cancel();
        lookStop?.Cancel();
        noteStop?.Cancel();
        runStop?.Cancel();
    }

    private CancellationTokenSource? noteStop;

    /// <summary>Writes one of setup's notes. When it cannot be written, says why and what to do, and nothing is started without it.</summary>
    private async Task<bool> NotedAsync(Action write)
    {
        using var stop = new CancellationTokenSource();
        noteStop = stop;
        try
        {
            await Task.Run(write, stop.Token);
            return !stop.IsCancellationRequested;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return false; }
        catch (SetupNotesException e)
        {
            if (!stop.IsCancellationRequested) ShowReceipt(e.Message);
            return false;
        }
        finally { if (ReferenceEquals(noteStop, stop)) noteStop = null; }
    }

    private IProgress<SetupWait?> WaitSink() => new InlineUiProgress<SetupWait?>(wait => Dispatcher.UIThread.Post(() =>
    {
        if (lookStop is not null || runStop is not null) ShowWait(wait);
    }));

    /// <summary>What setup waits for and for how long, on every screen, with Stop and, for a silent download, Try again; null: nothing.</summary>
    private void ShowWait(SetupWait? wait)
    {
        WaitPanel.IsVisible = wait is not null;
        WaitText.Text = wait?.Text ?? "";
        tryWaitAgain = wait?.TryAgain;
        WaitTryAgainButton.IsVisible = tryWaitAgain is not null;
        // What cannot be stopped half-way offers no Stop that would do nothing.
        WaitStopButton.IsVisible = wait?.CanStop != false;
        StopRunButton.IsVisible = runStop is not null && wait?.CanStop != false;
    }

    private void NoteRestartIfShown()
    {
        if (service is null || ViewModel.Screen != SetupScreenKind.NeedsRestart || TopLevel.GetTopLevel(this) is null || !IsEffectivelyVisible) return;
        try { service.NoteRestartShown(SessionId); }
        // Best effort: with no note the screen comes back once more after the restart.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal async Task RecheckAfterResumeAsync()
    {
        IsEnabled = false;
        try { await RunSurveyAsync(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowReceipt(SolverSetupCopy.ResumeSurveyFailed);
        }
        finally { IsEnabled = true; }
    }

    public void SelectRoute(string routeId)
    {
        if (string.IsNullOrWhiteSpace(routeId)) return;
        SelectedRouteId = routeId;
        shownTermsIds.Clear();
        lastTermsStepId = null;
        OtherOptionsExpander.IsExpanded = false;
        RefreshProjection();
    }

    /// <summary>
    /// Validates a model-authored JSON response through <see cref="SetupAssistantValidator"/> (AI-11)
    /// and renders either the verified explanation/suggestion or the withheld/refused fallback.
    /// </summary>
    public AssistantValidationResult ApplyAssistantResponse(
        string rawJson,
        IReadOnlySet<string>? knownKnowledgeIds = null)
    {
        var allowed = BuildAllowedNextSet();
        var excerptLines = ParseExcerptLines(ViewModel.OutputExcerptRedacted);
        var shared = string.Join("\n", new[]
        {
            ViewModel.RouteDisplayName ?? "",
            ViewModel.CurrentCard?.Title ?? "",
            ViewModel.CurrentCard?.PlainWhy ?? "",
            ViewModel.CauseSummary ?? "",
            ViewModel.NextStepText ?? "",
            ViewModel.OutputExcerptRedacted ?? ""
        });
        string fallback = !string.IsNullOrWhiteSpace(ViewModel.CauseSummary)
            ? $"{ViewModel.CauseSummary} {ViewModel.NextStepText}"
            : ViewModel.CurrentCard?.PlainWhy ?? SolverSetupCopy.RouteLead;

        var ctx = new AssistantValidationContext(
            AllowedNextStepIds: allowed,
            ExcerptLines: excerptLines,
            KnownKnowledgeIds: knownKnowledgeIds ?? new HashSet<string>(StringComparer.Ordinal),
            SharedContextText: shared,
            CauseIsUnknown: ViewModel.Screen == SetupScreenKind.FailedUnknown,
            FallbackFixedExplanation: fallback);

        var result = service is not null
            ? service.ValidateAssistantResponse(rawJson, ctx)
            : SetupAssistantValidator.Validate(rawJson, ctx);

        RenderAssistantResult(result);
        return result;
    }

    private void Render(SolverSetupViewModel vm)
    {
        if (ReportReceiptText.Text == SolverSetupCopy.LicenceAcceptanceReady
            && vm.CurrentCard is not { RequiresTermsAcceptance: true, AllRequiredLicencesShown: true })
        {
            ReportReceiptText.Text = "";
            ReportReceiptText.IsVisible = false;
        }
        HeaderStatusText.Text = HeaderLabelFor(vm.StatusSummary.Readiness);
        HeaderRouteText.Text = vm.RouteDisplayName ?? SolverSetupCopy.RouteHeading;
        long cached = service?.Executor?.CachedBytes() ?? 0;
        CacheSizeText.IsVisible = cached > 0;
        CacheSizeText.Text = cached > 0 ? SolverSetupCopy.CacheSize(cached) : "";

        // Resumed banner
        ResumedBanner.IsVisible = !string.IsNullOrWhiteSpace(vm.ResumedBannerText);
        ResumedBannerText.Text = vm.ResumedBannerText ?? "";

        // Left rail
        RailRouteTitle.Text = vm.RouteDisplayName ?? SolverSetupCopy.VerbTitle;
        RailSurveySubtitle.Text = vm.SurveyLines.Count > 0 ? vm.SurveyLines[0].Value : SolverSetupCopy.SurveyNotRunNote;
        RenderStepRail(vm);

        // Survey card
        RenderSurveyLines(vm);

        // Route card + Other options
        RouteCard.IsVisible = vm.RouteId is not null || vm.OtherRoutes.Count > 0;
        RouteNameText.Text = vm.RouteDisplayName ?? "";
        RouteReasonText.Text = vm.RouteReason ?? "";
        OtherOptionsExpander.IsVisible = vm.OtherRoutes.Count > 0;
        RenderOtherRoutes(vm);

        // Hard-state card visibility
        RouteSelectionActionsPanel.IsVisible = vm.Screen == SetupScreenKind.RouteSelection;
        StepReadyPanel.IsVisible = vm.Screen is SetupScreenKind.StepReady or SetupScreenKind.WaitingForOs or SetupScreenKind.Running or SetupScreenKind.ExistingMatching;
        ExistingUnverifiedPanel.IsVisible = vm.Screen == SetupScreenKind.ExistingUnverified;
        FailurePanel.IsVisible = vm.Screen is SetupScreenKind.FailedKnown or SetupScreenKind.FailedUnknown or SetupScreenKind.NoRoute;
        NeedsRestartPanel.IsVisible = vm.Screen == SetupScreenKind.NeedsRestart;
        ReadyPanel.IsVisible = vm.Screen == SetupScreenKind.Ready;

        // Card header & body by screen
        RenderMainCardContent(vm);

        // Assistant panel (R2-08 / C6: enforce IsReadyForProposals when assistantHub is bound; fall back cleanly to HasApiKey when null)
        AssistantHeadingText.Text = vm.Screen is SetupScreenKind.FailedKnown or SetupScreenKind.FailedUnknown
            ? SolverSetupCopy.AssistantExplainHeading
            : SolverSetupCopy.AssistantAskHeading;
        bool effectiveAvailable = assistantHub is not null
            ? assistantHub.IsReadyForProposals
            : vm.AssistantStatus.Available;
        bool hasKeyButUnevaluated = assistantHub is not null && assistantHub.HasApiKey && !assistantHub.Eligibility.ProposalsEnabled;

        if (assistantHub is not null)
        {
            AssistantUsageChipText.Text = Assistant.AssistantCopy.DailyUsageChip(
                assistantHub.DailyRequestsUsedUtc,
                assistantHub.CurrentSettings.DailyRequestCap);
            AssistantUsageChip.IsVisible = true;
        }
        else
        {
            AssistantUsageChip.IsVisible = false;
        }

        AssistantOfflineCard.IsVisible = !effectiveAvailable;
        if (hasKeyButUnevaluated)
        {
            AssistantOfflineNoticeText.Text = Assistant.AssistantCopy.UnevaluatedOnThisModel;
            AssistantOfflineNoteText.Text = Assistant.AssistantCopy.UnevaluatedDetail(
                CfdWorkbench.Core.Assistant.AssistantEvalSuite.EvalThresholdsVersion);
            AssistantConfigureKeyButton.Content = Assistant.AssistantCopy.OpenSettingsButton;
        }
        else
        {
            AssistantOfflineNoticeText.Text = vm.AssistantStatus.Notice;
            AssistantOfflineNoteText.Text = SolverSetupCopy.AssistantOfflineNote;
            AssistantConfigureKeyButton.Content = Assistant.AssistantCopy.ConfigureKeyButton;
        }
        AssistantPromptBox.IsEnabled = effectiveAvailable;
        AssistantAskButton.IsEnabled = effectiveAvailable;
        AssistantPromptBox.Watermark = effectiveAvailable
            ? SolverSetupCopy.AssistantAskPlaceholder
            : SolverSetupCopy.AssistantOffPlaceholder;
        if (!effectiveAvailable && !SolverAiNextActionsBar.IsVisible)
            UpdateSolverNextActions(AssistantOfflineNoticeText.Text);
        NoteRestartIfShown();
    }

    private void UpdateSolverNextActions(string? diagnosis)
    {
        var actions = new List<AiNextActionItem>
        {
            new AiNextActionItem(
                "Run Read-Only Check",
                "Inspect WSL 2 and local solver readiness without changing system files",
                () => _ = RunSurveyAsync(),
                IsPrimary: true),
            new AiNextActionItem(
                "Copy Diagnostic Report",
                "Copy a redacted solver setup diagnostic report to the clipboard",
                CopyReport),
            new AiNextActionItem(
                "Return to Run",
                "Open Area 5 CFD Run Pipeline",
                () =>
                {
                    if (this.FindAncestorOfType<ShellHost>() is { } host)
                        host.OpenRunForSample(null);
                    else
                        CloseRequested?.Invoke();
                })
        };
        SolverAiNextActionsBar.BindActions(actions, diagnosis);
    }

    private void RenderStepRail(SolverSetupViewModel vm)
    {
        StepRailList.Children.Clear();
        foreach (var item in vm.Steps)
        {
            string glyph = item.Status switch
            {
                StepRailStatus.Done => "✓",
                StepRailStatus.Failed => "!",
                StepRailStatus.Waiting => "…",
                StepRailStatus.Skipped => "–",
                _ => item.StepNumber.ToString(CultureInfo.InvariantCulture)
            };

            var badge = new Border
            {
                Classes = { "solver-step-index" },
                Child = new TextBlock
                {
                    Text = glyph,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (item.Status == StepRailStatus.Done) badge.Classes.Add("done");
            else if (item.Status == StepRailStatus.Failed) badge.Classes.Add("failed");
            else if (item.Status == StepRailStatus.Waiting) badge.Classes.Add("waiting");

            var textStack = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = item.Title, TextWrapping = TextWrapping.Wrap, Classes = { "solver-rail-title" } },
                    new TextBlock { Text = item.Meta, TextWrapping = TextWrapping.Wrap, Classes = { "caption" } }
                }
            };

            var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            Grid.SetColumn(badge, 0);
            Grid.SetColumn(textStack, 1);
            rowGrid.Children.Add(badge);
            rowGrid.Children.Add(textStack);

            var rowBorder = new Border { Classes = { "solver-rail-item" }, Child = rowGrid };
            if (item.Status is StepRailStatus.Current or StepRailStatus.Failed or StepRailStatus.Waiting)
                rowBorder.Classes.Add("active");
            StepRailList.Children.Add(rowBorder);
        }
    }

    private void RenderSurveyLines(SolverSetupViewModel vm)
    {
        SurveyRowsPanel.Children.Clear();
        SurveyEmptyNote.IsVisible = vm.SurveyLines.Count == 0;
        foreach (var (label, value) in vm.SurveyLines)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*") };
            var lbl = new TextBlock { Text = label, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
            var val = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(lbl, 0);
            Grid.SetColumn(val, 1);
            grid.Children.Add(lbl);
            grid.Children.Add(val);
            SurveyRowsPanel.Children.Add(grid);
        }
    }

    private void RenderOtherRoutes(SolverSetupViewModel vm)
    {
        OtherRoutesList.Children.Clear();
        foreach (var opt in vm.OtherRoutes)
        {
            var switchBtn = new Button
            {
                Content = SolverSetupCopy.SwitchRouteButton,
                Tag = opt.Id,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            AutomationProperties.SetName(switchBtn, $"{SolverSetupCopy.SwitchRouteButton}: {opt.DisplayName}");
            ToolTip.SetTip(switchBtn, $"Switch solver setup to the {opt.DisplayName} installation route");
            string routeId = opt.Id;
            switchBtn.Click += (_, _) => SelectRoute(routeId);

            var card = new Border
            {
                Classes = { "solver-other-route" },
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = opt.DisplayName, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = opt.Reason, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                        switchBtn
                    }
                }
            };
            OtherRoutesList.Children.Add(card);
        }
    }

    private void RenderMainCardContent(SolverSetupViewModel vm)
    {
        var card = vm.CurrentCard;
        NeedsBadgesPanel.Children.Clear();

        switch (vm.Screen)
        {
            case SetupScreenKind.RouteSelection:
                CardKicker.Text = SolverSetupCopy.VerbTitle;
                CardTitle.Text = SolverSetupCopy.RouteHeading;
                CardLead.Text = SolverSetupCopy.RouteLead;
                CardWhat.IsVisible = false;
                NeedsBadgesPanel.IsVisible = false;
                TechnicalDetailsExpander.IsVisible = false;
                break;

            case SetupScreenKind.ExistingUnverified:
                CardKicker.Text = card is not null
                    ? string.Create(CultureInfo.InvariantCulture, $"Step {card.StepNumber} of {card.TotalSteps}")
                    : SolverSetupCopy.VerbTitle;
                CardTitle.Text = SolverSetupCopy.ExistingUnverifiedHeading;
                CardLead.Text = vm.RouteDisplayName ?? SolverSetupCopy.RouteHeading;
                CardWhat.IsVisible = false;
                NeedsBadgesPanel.IsVisible = false;
                ExistingDisclosureText.Text = vm.ExistingInstallSummary ?? SolverSetupCopy.ExistingUnverifiedHeading;
                BindTechnicalDetails(card);
                break;

            case SetupScreenKind.NeedsRestart:
                CardKicker.Text = card is not null
                    ? string.Create(CultureInfo.InvariantCulture, $"Step {card.StepNumber} of {card.TotalSteps}")
                    : SolverSetupCopy.VerbTitle;
                CardTitle.Text = SolverSetupCopy.NeedsRestartHeading;
                CardLead.Text = card?.PlainWhy ?? SolverSetupCopy.NeedsRestartHeading;
                CardWhat.IsVisible = false;
                NeedsBadgesPanel.IsVisible = false;
                BindTechnicalDetails(card);
                break;

            case SetupScreenKind.FailedKnown:
            case SetupScreenKind.FailedUnknown:
            case SetupScreenKind.NoRoute:
                CardKicker.Text = card is not null
                    ? string.Create(CultureInfo.InvariantCulture, $"Step {card.StepNumber} of {card.TotalSteps}")
                    : SolverSetupCopy.VerbTitle;
                CardTitle.Text = vm.Screen == SetupScreenKind.NoRoute
                    ? SolverSetupCopy.NoRouteHeading
                    : card?.Title ?? SolverSetupCopy.StripNotReady;
                CardLead.Text = card?.PlainWhy ?? "";
                CardWhat.IsVisible = false;
                NeedsBadgesPanel.IsVisible = false;
                CauseSummaryText.Text = vm.CauseSummary ?? "";
                NextStepText.Text = vm.NextStepText ?? "";
                RenderClickPath(vm.ClickPathSteps);
                OutputExcerptExpander.IsVisible = !string.IsNullOrWhiteSpace(vm.OutputExcerptRedacted);
                OutputExcerptText.Text = vm.OutputExcerptRedacted ?? "";
                string retry = vm.ClickPathSteps.Count > 0 ? SolverSetupCopy.CheckAgainButton
                    : wholePlan ? SolverSetupCopy.TryAgainAndGoOnButton : SolverSetupCopy.TryStepAgainButton;
                RetryStepButton.Content = retry;
                AutomationProperties.SetName(RetryStepButton, retry);
                FailureRemoveButton.IsVisible = vm.CauseCode == "apt.broken" && vm.CanUndoSetupInstalled;
                BindTechnicalDetails(card);
                break;

            case SetupScreenKind.Ready:
                CardKicker.Text = SolverSetupCopy.DoneButton;
                CardTitle.Text = SolverSetupCopy.ReadyHeading;
                CardLead.Text = "";
                CardWhat.IsVisible = false;
                NeedsBadgesPanel.IsVisible = false;
                ReadySummaryText.Text = vm.ReadySummary ?? SolverSetupCopy.StripReady;
                RenderReadyFacts(vm);
                RemoveInstalledButton.IsVisible = vm.CanUndoSetupInstalled;
                TechnicalDetailsExpander.IsVisible = false;
                break;

            default:
                if (card is not null)
                {
                    CardKicker.Text = string.Create(CultureInfo.InvariantCulture, $"Step {card.StepNumber} of {card.TotalSteps}");
                    CardTitle.Text = card.Title;
                    CardLead.Text = card.PlainWhy;
                    CardWhat.Text = card.PlainWhat;
                    CardWhat.IsVisible = !string.IsNullOrWhiteSpace(card.PlainWhat);
                    RenderBadges(card);
                    RenderTermsSection(card);
                    PrimaryActionButton.Content = card.PrimaryButtonLabel;
                    AutomationProperties.SetName(PrimaryActionButton, card.PrimaryButtonLabel);
                    PrimaryActionButton.IsEnabled = card.CanStart && runStop is null;
                    string runAll = card.RequiresTermsAcceptance ? SolverSetupCopy.AcceptAndRunAllButton : SolverSetupCopy.RunAllButton;
                    RunAllButton.Content = runAll;
                    AutomationProperties.SetName(RunAllButton, runAll);
                    RunAllButton.IsEnabled = card.CanStart && runStop is null;
                    RenderPlan(vm);
                    BindTechnicalDetails(card);
                }
                else
                {
                    CardKicker.Text = SolverSetupCopy.VerbTitle;
                    CardTitle.Text = SolverSetupCopy.RouteHeading;
                    CardLead.Text = SolverSetupCopy.RouteLead;
                    CardWhat.IsVisible = false;
                    NeedsBadgesPanel.IsVisible = false;
                    TechnicalDetailsExpander.IsVisible = false;
                }
                break;
        }
    }

    /// <summary>
    /// FR-119: every step of the route, before one action runs them: what it does, its time, its download size for this computer's
    /// processor, whether Windows asks for permission or a restart, and its licence; a step already done says so.
    /// </summary>
    private void RenderPlan(SolverSetupViewModel vm)
    {
        PlanList.Children.Clear();
        if (vm.RouteId is null || !RouteCatalogue.TryGetRoute(vm.RouteId, out var route) || route is null)
        {
            PlanPanel.IsVisible = false;
            return;
        }
        var arch = LatestSurvey()?.Arch;
        for (int i = 0; i < route.Steps.Count; i++)
        {
            var step = route.Steps[i];
            bool done = vm.Steps.Any(s => s.StepId == step.Id && s.Status == StepRailStatus.Done);
            var facts = new List<string> { step.TimeEstimate };
            string size = RouteCatalogue.DownloadEstimateFor(route, step, arch);
            if (!string.Equals(size, "none", StringComparison.OrdinalIgnoreCase)) facts.Add(SolverSetupCopy.PlanDownload(size));
            if (step.NeedsAdmin) facts.Add(SolverSetupCopy.NeedsAdminBadge);
            if (step.NeedsRestart) facts.Add(SolverSetupCopy.NeedsRestartBadge);
            if (!string.IsNullOrEmpty(step.TermsId)) facts.Add(SolverSetupCopy.PlanLicence(step.TermsId));
            string title = string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {step.Title}") + (done ? " · " + SolverSetupCopy.PlanDone : "");
            PlanList.Children.Add(new StackPanel
            {
                Tag = step.Id,
                Children =
                {
                    new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = step.PlainWhat, TextWrapping = TextWrapping.Wrap, Classes = { "caption" } },
                    new TextBlock { Text = string.Join(" · ", facts), TextWrapping = TextWrapping.Wrap, Classes = { "caption" } }
                }
            });
        }
        PlanPanel.IsVisible = true;
    }

    /// <summary>The plan's lines as shown, one string per step (a check reads them).</summary>
    public IReadOnlyList<string> PlanLines =>
        PlanList.Children.OfType<StackPanel>()
            .Select(p => string.Join(" | ", p.Children.OfType<TextBlock>().Select(t => t.Text)))
            .ToList();

    private HostSurveyFact? LatestSurvey()
    {
        if (service is null) return null;
        var facts = service.Store.ReadAll();
        for (int i = facts.Count - 1; i >= 0; i--)
            if (facts[i].Kind == SetupFactEnvelope.KindSurvey && facts[i].Survey is { } survey)
                return survey;
        return null;
    }

    /// <summary>
    /// FR-124 (Security lens finding 3): renders each required licence behind an explicit disclosure that starts collapsed so
    /// Accept remains disabled until the person opens and views every required licence's text on screen.
    /// </summary>
    internal void RenderTermsSection(SolverSetupStepCardViewModel card)
    {
        if (!card.RequiresTermsAcceptance)
        {
            TermsPanel.IsVisible = false;
            AdditionalLicencesPanel.Children.Clear();
            lastTermsStepId = null;
            AutomationProperties.SetHelpText(PrimaryActionButton, null);
            AutomationProperties.SetHelpText(RunAllButton, null);
            return;
        }

        var current = AdditionalLicencesPanel.Children.Cast<Expander>().Prepend(TermsExpander).ToArray();
        var focused = current.FirstOrDefault(e => e.IsKeyboardFocusWithin);
        string? focusedId = focused?.Tag as string;
        TermsPanel.IsVisible = true;
        var required = card.RequiredLicences ?? [];
        var primary = required.Count > 0 ? required[0] : null;
        bool stepChanged = !string.Equals(lastTermsStepId, card.StepId, StringComparison.Ordinal);
        updatingTermsExpander = true;
        try
        {
            TermsExpander.IsVisible = !string.IsNullOrWhiteSpace(primary?.LicenceText);
            TermsText.Text = primary?.LicenceText;
            if (stepChanged || !Equals(TermsExpander.Tag, primary?.TermsId) || !TermsExpander.IsVisible)
                TermsExpander.IsExpanded = TermsExpander.IsVisible && primary!.Shown;
            TermsExpander.Tag = primary?.TermsId;
            if (primary is not null)
                TermsExpander.Header = SolverSetupCopy.ShowLicenceHeaderFor(primary.TermsId);

            var additional = required.Skip(1).Where(l => !string.IsNullOrWhiteSpace(l.LicenceText)).ToArray();
            if (stepChanged || !current.Skip(1).Select(e => (string?)e.Tag).SequenceEqual(additional.Select(l => l.TermsId)))
            {
                AdditionalLicencesPanel.Children.Clear();
                foreach (var item in additional)
                {
                    var expander = new Expander
                    {
                        Header = SolverSetupCopy.ShowLicenceHeaderFor(item.TermsId),
                        IsExpanded = item.Shown,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Tag = item.TermsId,
                        Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "caption" } }
                    };
                    ToolTip.SetTip(expander, $"Open and read the full {item.TermsId} licence text before accepting");
                    WireLicenceExpander(expander);
                    AdditionalLicencesPanel.Children.Add(expander);
                }
            }
            for (int i = 0; i < additional.Length; i++)
                if (((Expander)AdditionalLicencesPanel.Children[i]).Content is TextBlock text)
                    text.Text = additional[i].LicenceText;
            AdditionalLicencesPanel.IsVisible = additional.Length > 0;
        }
        finally { updatingTermsExpander = false; }
        lastTermsStepId = card.StepId;

        bool missingAnyText = required.Count == 0 || required.Any(l => string.IsNullOrWhiteSpace(l.LicenceText));
        string reason = missingAnyText ? SolverSetupCopy.LicenceTextUnavailableHint
            : card.AllRequiredLicencesShown ? SolverSetupCopy.LicenceAcceptanceReady : SolverSetupCopy.ReadLicenceBeforeAcceptHint;
        string count = SolverSetupCopy.LicenceCount(required.Count(l => !l.Shown || string.IsNullOrWhiteSpace(l.LicenceText)));
        string help = count + " " + reason;
        TermsRequiredHintText.IsVisible = !card.AllRequiredLicencesShown;
        TermsRequiredHintText.Text = reason;
        AutomationProperties.SetHelpText(PrimaryActionButton, help);
        AutomationProperties.SetHelpText(RunAllButton, help);

        var visible = AdditionalLicencesPanel.Children.Cast<Expander>().Prepend(TermsExpander).Where(e => e.IsVisible).ToArray();
        foreach (var expander in visible)
        {
            AutomationProperties.SetName(expander, $"{expander.Header}. {count}");
            AutomationProperties.SetHelpText(expander, help);
            if (LicenceHeader(expander) is { } header)
                SetLicenceHeaderAccessibility(expander, header);
        }

        var retained = visible.FirstOrDefault(e => Equals(e.Tag, focusedId));
        if (focusedId is not null && retained is not null && !ReferenceEquals(retained, focused))
        {
            Dispatcher.UIThread.Post(() =>
            {
                var top = TopLevel.GetTopLevel(this);
                var focus = top?.FocusManager?.GetFocusedElement();
                if ((focus is null || ReferenceEquals(focus, top) || ReferenceEquals(focus, this) || focused!.IsKeyboardFocusWithin)
                    && Equals(retained.Tag, focusedId) && retained.IsEffectivelyVisible)
                    LicenceHeader(retained)?.Focus();
            }, DispatcherPriority.Loaded);
        }
    }

    private static ToggleButton? LicenceHeader(Expander expander) =>
        expander.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(b => b.Name == "ExpanderHeader");

    private static void SetLicenceHeaderAccessibility(Expander expander, ToggleButton header)
    {
        AutomationProperties.SetName(header, AutomationProperties.GetName(expander));
        AutomationProperties.SetHelpText(header, AutomationProperties.GetHelpText(expander));
    }

    private void WireLicenceExpander(Expander expander)
    {
        expander.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<ToggleButton>("ExpanderHeader") is { } header)
                SetLicenceHeaderAccessibility(expander, header);
        };
        expander.PropertyChanged += (_, e) =>
        {
            if (e.Property == Expander.IsExpandedProperty && !updatingTermsExpander
                && expander.IsExpanded && expander.IsEffectivelyVisible && expander.Tag is string termsId)
                MarkLicenceShown(termsId);
        };
    }

    private void MarkLicenceShown(string termsId)
    {
        if (string.IsNullOrWhiteSpace(termsId)) return;
        if (string.IsNullOrWhiteSpace(RouteCatalogue.TermsTextFor(termsId))) return;
        if (!shownTermsIds.Add(termsId)) return;
        bool wasWaiting = ViewModel.CurrentCard is { RequiresTermsAcceptance: true, AllRequiredLicencesShown: false };
        RefreshProjection();
        if (wasWaiting && ViewModel.CurrentCard is { RequiresTermsAcceptance: true, AllRequiredLicencesShown: true })
            ShowReceipt(SolverSetupCopy.LicenceAcceptanceReady);
    }

    private void RenderBadges(SolverSetupStepCardViewModel card)
    {
        NeedsBadgesPanel.Children.Clear();
        if (!string.IsNullOrWhiteSpace(card.DownloadEstimate) && !string.Equals(card.DownloadEstimate, "none", StringComparison.OrdinalIgnoreCase))
            NeedsBadgesPanel.Children.Add(MakeBadge($"{card.DownloadEstimate} download", warning: false));
        if (!string.IsNullOrWhiteSpace(card.TimeEstimate))
            NeedsBadgesPanel.Children.Add(MakeBadge(card.TimeEstimate, warning: false));
        NeedsBadgesPanel.Children.Add(MakeBadge(
            card.NeedsAdmin ? SolverSetupCopy.NeedsAdminBadge : SolverSetupCopy.NoAdminBadge,
            warning: card.NeedsAdmin));
        NeedsBadgesPanel.Children.Add(MakeBadge(
            card.NeedsRestart ? SolverSetupCopy.NeedsRestartBadge : SolverSetupCopy.NoRestartBadge,
            warning: card.NeedsRestart));
        NeedsBadgesPanel.IsVisible = NeedsBadgesPanel.Children.Count > 0;
    }

    private static Border MakeBadge(string text, bool warning)
    {
        var border = new Border
        {
            Classes = { "solver-chip" },
            Child = new TextBlock { Text = text, Classes = { "caption" } }
        };
        if (warning) border.Classes.Add("warn");
        return border;
    }

    private void BindTechnicalDetails(SolverSetupStepCardViewModel? card)
    {
        if (card is null)
        {
            TechnicalDetailsExpander.IsVisible = false;
            lastCardStepId = null;
            return;
        }

        TechnicalDetailsExpander.IsVisible = true;
        TechnicalCommandText.Text = card.TechnicalCommand;
        TechnicalPinText.Text = card.TechnicalPinSummary;
        if (!string.Equals(lastCardStepId, card.StepId, StringComparison.Ordinal))
        {
            // DR-SETUP-5: collapsed by default on every step until expanded by the user.
            TechnicalDetailsExpander.IsExpanded = false;
            lastCardStepId = card.StepId;
        }
    }

    private void RenderClickPath(IReadOnlyList<string> steps)
    {
        ClickPathList.Children.Clear();
        ClickPathList.IsVisible = steps.Count > 0;
        for (int i = 0; i < steps.Count; i++)
        {
            ClickPathList.Children.Add(new TextBlock
            {
                Text = string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {steps[i]}"),
                TextWrapping = TextWrapping.Wrap
            });
        }
    }

    private void RenderReadyFacts(SolverSetupViewModel vm)
    {
        ReadyFactsPanel.Children.Clear();
        var s = vm.StatusSummary;
        AddFactRow(ReadyFactsPanel, "Solver",
            $"{s.Backend ?? "Solver"} {s.Version ?? ""}" + (string.IsNullOrWhiteSpace(s.BuildId) ? "" : $", build {s.BuildId}"));
        AddFactRow(ReadyFactsPanel, "Install", s.VerifiedInstall ? "Matches the tested build" : "Accepted as unverified install");
        if (string.Equals(s.Backend, "OpenFOAM", StringComparison.OrdinalIgnoreCase))
            AddFactRow(ReadyFactsPanel, SolverSetupCopy.ReadyCaseCodeLabel, SolverSetupCopy.ReadyCaseCodeValue);
    }

    private static void AddFactRow(StackPanel panel, string label, string value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
        var lbl = new TextBlock { Text = label, Classes = { "caption" } };
        var val = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(val, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(val);
        panel.Children.Add(grid);
    }

    /// <summary>The setup action in flight; a check awaits its note and any step it starts.</summary>
    public Task? CurrentRun { get; private set; }

    private void StartNote(Func<Task> action)
    {
        if (CurrentRun is { IsCompleted: false }) return;
        CurrentRun = action();
    }

    /// <summary>Each step's outcome from the last run, as the console prints them (Ruling 340).</summary>
    public IReadOnlyList<SetupStepReport> LastRunSteps { get; private set; } = [];

    /// <summary>The person's last start was "run all remaining steps", so a retry goes on with that plan, and its button says so.</summary>
    private bool wholePlan;

    /// <summary>
    /// The button of a failure: looks at the computer again, then runs the step that failed, if it is still the one to do, and no other;
    /// or, where the person had started the whole plan and the button says so, goes on with that plan. The look itself starts and tests no
    /// solver. With firmware steps on the screen it only looks: the person has to restart first, and Windows is asked for nothing.
    /// </summary>
    private async Task RetryStepAsync()
    {
        string? failed = ViewModel.CurrentCard?.StepId;
        bool onlyLook = ViewModel.ClickPathSteps.Count > 0;
        // One cancellation for the look and for everything that follows from it.
        using var plan = new CancellationTokenSource();
        retryStop = plan;
        try
        {
            if (!await LookAsync(verifyExisting: false, plan.Token) || onlyLook) return;
            if (ViewModel is not { Screen: SetupScreenKind.StepReady, CurrentCard: { CanStart: true } card }) return;
            var run = wholePlan ? StartWholePlan(plan.Token) : card.StepId == failed ? StartCardStep(plan.Token) : null;
            if (run is not null) await run;
        }
        finally { retryStop = null; }
    }

    private void OnPrimaryStepAction()
    {
        if (CurrentRun is { IsCompleted: false }) return;
        if (StartCardStep() is { } run) CurrentRun = run;
    }

    /// <summary>Records the consent for the card's step and starts it; null when nothing was started.</summary>
    private Task? StartCardStep(CancellationToken plan = default)
    {
        if (service is null || ViewModel.RouteId is null || ViewModel.CurrentCard is not { } card)
            return null;
        if (card.RequiresTermsAcceptance && !card.AllRequiredLicencesShown)
        {
            ShowReceipt(SolverSetupCopy.ReadLicenceBeforeAcceptHint);
            return null;
        }

        var consenting = service;
        string routeId = ViewModel.RouteId;
        return StartAfterConsentAsync();

        async Task StartAfterConsentAsync()
        {
            if (!await NotedAsync(() => consenting.RecordConsent(
                    SessionId, routeId, card.StepId, card.TechnicalCommand,
                    card.RequiresTermsAcceptance ? "COPY-782" : null, card.RequiresTermsAcceptance, shownTermsIds))) return;
            if (service.Executor is not { } executor)
            {
                ShowReceipt(SolverSetupCopy.StepConsentRecordedStatus);
                RefreshProjection();
                return;
            }
            if (!SetupExecutor.RoutesRun.Contains(ViewModel.RouteId))
            {
                ShowReceipt(SolverSetupCopy.RouteNotRunHere);
                RefreshProjection();
                return;
            }
            wholePlan = false;
            // One step per click: the card's step runs; a step before it that is done skips by its own check (DR-SETUP-5).
            string stepId = card.StepId;
            await DriveAsync(token => executor.RunAsync(SessionId, step => step.Id == stepId, RunProgressSink(), token), plan: plan);
        }
    }

    /// <summary>
    /// FR-119 (Ruling 346 item 2): runs every step still to do, in order, each after its own check. It stops only where the person
    /// must act or a step cannot go on: a licence not yet accepted (<see cref="RunAllConsent"/>), the Windows administrator prompt
    /// (Windows asks; No stops the run), a restart, or a failure. What one click consents to is <see cref="RunAllConsent"/>'s.
    /// </summary>
    private void OnRunAll()
    {
        if (CurrentRun is { IsCompleted: false }) return;
        if (StartWholePlan() is { } run) CurrentRun = run;
    }

    private Task? StartWholePlan(CancellationToken plan = default)
    {
        if (service is null || ViewModel.RouteId is null || ViewModel.CurrentCard is not { } card)
            return null;
        if (card.RequiresTermsAcceptance && !card.AllRequiredLicencesShown)
        {
            ShowReceipt(SolverSetupCopy.ReadLicenceBeforeAcceptHint);
            return null;
        }
        if (service.Executor is not { } executor || !SetupExecutor.RoutesRun.Contains(ViewModel.RouteId))
        {
            ShowReceipt(SolverSetupCopy.RouteNotRunHere);
            RefreshProjection();
            return null;
        }
        wholePlan = true;
        // The licence on this card is the one the person accepts with this click; any other stops the run before its step.
        var consent = new RunAllConsent(service, SessionId, ViewModel.RouteId, card.RequiresTermsAcceptance ? card.StepId : null, shownTermsIds);
        return DriveAsync(token => executor.RunAsync(SessionId, consent.MayRun, RunProgressSink(), token), result =>
        {
            if (result.Outcome != SetupRunOutcome.Paused || consent.StoppedForLicence is not { } stop) return null;
            var route = RouteCatalogue.GetRoute(ViewModel.RouteId!);
            int number = route.Steps.ToList().FindIndex(s => s.Id == stop.Id) + 1;
            return SolverSetupCopy.StoppedForLicence(number, stop.Title);
        }, plan);
    }

    /// <summary>Names the Linux and its folder and asks; nothing is removed before the person says so.</summary>
    private void AskRemove()
    {
        if (CurrentRun is { IsCompleted: false }) return;
        if (service?.Executor is not { } executor)
        {
            StartNote(RemoveInstalledAsync);
            return;
        }
        RemoveConfirmText.Text = SetupRunCopy.RemoveNotice(executor.Options.DistroName, executor.Options.ImportFolder);
        RemoveConfirmPanel.IsVisible = true;
        RemoveKeepButton.Focus();
    }

    private async Task RemoveInstalledAsync()
    {
        RemoveConfirmPanel.IsVisible = false;
        if (service is null || ViewModel.RouteId is null || CurrentRun is { IsCompleted: false }) return;
        var route = RouteCatalogue.GetRoute(ViewModel.RouteId);
        string? undoId = route.UndoStepIds.FirstOrDefault();
        if (undoId is null) return;
        var consenting = service;
        if (!await NotedAsync(() => consenting.RecordConsent(SessionId, route.Id, undoId, undoId, null, false))) return;
        if (service.Executor is { } executor && SetupExecutor.RoutesRun.Contains(route.Id))
        {
            await DriveAsync(token => executor.RemoveAsync(SessionId, RunProgressSink(), token));
            return;
        }
        ShowReceipt(SolverSetupCopy.StepConsentRecordedStatus);
        RefreshProjection();
    }

    private CancellationTokenSource? runStop;

    /// <summary>The last run's outcome, as the executor returned it (a check reads it).</summary>
    public SetupRunOutcome? LastRunOutcome { get; private set; }

    /// <param name="closingLine">The line to show for the result instead of its last step's message, or null to use that message.</param>
    private async Task DriveAsync(Func<CancellationToken, Task<SetupRunResult>> run, Func<SetupRunResult, string?>? closingLine = null, CancellationToken plan = default)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(plan);
        bool taken = false;
        runStop = stop;
        RemoveConfirmPanel.IsVisible = false;
        PrimaryActionButton.IsEnabled = false;
        RunAllButton.IsEnabled = false;
        RemoveInstalledButton.IsEnabled = false;
        StopRunButton.IsVisible = true;
        StopRunButton.IsEnabled = true;
        RunProgressText.IsVisible = true;
        RunProgressText.Text = "";
        try
        {
            var result = await Task.Run(() => run(stop.Token));
            LastRunSteps = result.Steps;
            LastRunOutcome = result.Outcome;
            RunProgressText.Text = string.Join(Environment.NewLine, result.Steps.Select(StepLine));
            // What did not go through is what the person has to read, also when a later part of a removal did.
            var stopped = result.Steps.FirstOrDefault(s => s.Outcome is StepOutcome.Refused or StepOutcome.Failed);
            taken = SetupExecutor.LeavesLinuxAlone(stopped?.CauseCode);
            ShowReceipt(closingLine?.Invoke(result) ?? (stopped ?? result.Last)?.Message ?? "");
        }
        catch (SetupNotesException e)
        {
            ShowReceipt(e.Message);
        }
        finally
        {
            runStop = null;
            ShowWait(null);
            StopRunButton.IsVisible = false;
            RemoveInstalledButton.IsEnabled = true;
            RefreshProjection();
            if (taken && service?.Executor is { } executor) ShowHowToRemove(executor.Options.DistroName);
        }
    }

    /// <summary>A Linux that setup leaves alone: Technical details shows how the person removes it, on the Ready screen too.</summary>
    private void ShowHowToRemove(string distro)
    {
        TechnicalDetailsExpander.IsVisible = true;
        TechnicalDetailsExpander.IsExpanded = true;
        TechnicalCommandText.Text = SetupCommands.RemoveYourself(distro);
        TechnicalPinText.Text = "";
    }

    private void OnStopRun()
    {
        StopRunButton.IsEnabled = false;
        runStop?.Cancel();
    }

    private InlineUiProgress<SetupProgress> RunProgressSink() => new(p => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (runStop is null) return;
        ShowWait(p.Wait);
        string line = p.Outcome is null
            ? SolverSetupCopy.RunProgress(p.StepNumber, p.TotalSteps, p.Title)
            : StepLine(new SetupStepReport(p.StepId, p.StepNumber, p.Title, p.Outcome.Value, 0, 0, null, p.Message, null));
        if (p is { BytesDone: { } done, BytesTotal: > 0 and var total }) line += " " + SolverSetupCopy.RunBytes(done, total);
        RunProgressText.Text = line;
    }));

    private static string StepLine(SetupStepReport r) =>
        string.Create(CultureInfo.InvariantCulture, $"{r.StepNumber}. {r.Title}: {r.Message}");

    private sealed class InlineUiProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private async Task InstallTestedBuildAsync()
    {
        if (service is null || ViewModel.RouteId is null) return;
        var route = RouteCatalogue.GetRoute(ViewModel.RouteId);
        var downloadStep = route.Steps.FirstOrDefault(s => s.Kind == StepKind.Download) ?? route.Steps[0];
        if (!string.IsNullOrEmpty(downloadStep.TermsId) && !shownTermsIds.Contains(downloadStep.TermsId))
        {
            ShowReceipt(SolverSetupCopy.ReadLicenceBeforeAcceptHint);
            return;
        }
        var consenting = service;
        if (!await NotedAsync(() => consenting.RecordConsent(
                SessionId,
                route.Id,
                downloadStep.Id,
                downloadStep.TechnicalCommand,
                string.IsNullOrEmpty(downloadStep.TermsId) ? null : "COPY-782",
                !string.IsNullOrEmpty(downloadStep.TermsId),
                shownTermsIds)))
            return;
        ShowReceipt(SolverSetupCopy.StepConsentRecordedStatus);
        RefreshProjection();
    }

    private async Task UseMineAnywayAsync()
    {
        if (service is null || ViewModel.RouteId is null) return;
        var facts = service.Store.ReadAll();
        HostSurveyFact? latestSurvey = null;
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i].Kind == SetupFactEnvelope.KindSurvey && facts[i].Survey is not null)
            {
                latestSurvey = facts[i].Survey;
                break;
            }
        }
        var route = RouteCatalogue.GetRoute(ViewModel.RouteId);
        var existing = latestSurvey?.ExistingInstalls.FirstOrDefault(e =>
            e.IsSupportedVersion &&
            string.Equals(e.Backend, route.BackendName, StringComparison.OrdinalIgnoreCase));
        if (existing is null) return;

        var accepting = service;
        if (!await NotedAsync(() => accepting.AcceptUnverifiedInstall(route.Id, existing.InstallIdentitySha256, "COPY-793"))) return;
        ShowReceipt(SolverSetupCopy.UnverifiedAcceptedStatus);
        RefreshProjection();
    }


    private void CopyReport()
    {
        string report = service is not null
            ? service.BuildSupportReport(AppVersion, SelectedRouteId)
            : SetupReportBuilder.BuildReport(AppVersion, null, null, []);
        LastCopiedReport = report;
        _ = TryWriteClipboardAsync(report);
        ShowReceipt(SolverSetupCopy.ReportCopiedStatus);
    }

    private void CopyTechnicalDetails()
    {
        string text = $"{TechnicalCommandText.Text}\n{TechnicalPinText.Text}".Trim();
        _ = TryWriteClipboardAsync(text);
        ShowReceipt(SolverSetupCopy.DetailsCopiedStatus);
    }

    private async Task TryWriteClipboardAsync(string text)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(text);
        }
        catch (Exception)
        {
            // Headless or restricted clipboard environments still keep LastCopiedReport and inline receipt.
        }
    }

    private async Task OnAskAssistantAsync()
    {
        if (assistantHub is not null && !assistantHub.IsReadyForProposals)
        {
            try { await assistantHub.RefreshStatusAsync(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            HasApiKey = assistantHub.HasApiKey;
        }
        if (assistantHub is not null && !assistantHub.IsReadyForProposals)
        {
            string msg = !assistantHub.HasApiKey
                ? SolverSetupCopy.AssistantNoKeyNotice
                : Assistant.AssistantCopy.UnevaluatedOnThisModel;
            ShowReceipt(msg);
            UpdateSolverNextActions(msg);
            return;
        }
        if (!HasApiKey)
        {
            ShowReceipt(SolverSetupCopy.AssistantNoKeyNotice);
            UpdateSolverNextActions(SolverSetupCopy.AssistantNoKeyNotice);
            return;
        }
        if (assistantHub is not null && assistantHub.IsReadyForProposals)
        {
            string prompt = (AssistantPromptBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(prompt)) prompt = "Explain the active solver setup step.";
            var ctx = new AssistantValidationContext(
                AllowedNextStepIds: BuildAllowedNextSet(),
                ExcerptLines: ParseExcerptLines(ViewModel.OutputExcerptRedacted),
                KnownKnowledgeIds: new HashSet<string>(StringComparer.Ordinal),
                SharedContextText: ViewModel.CurrentCard?.PlainWhy ?? SolverSetupCopy.RouteLead,
                CauseIsUnknown: ViewModel.Screen == SetupScreenKind.FailedUnknown,
                FallbackFixedExplanation: ViewModel.CurrentCard?.PlainWhy ?? SolverSetupCopy.RouteLead);
            var valInput = new CfdWorkbench.Core.Assistant.AssistantValidationInput(
                CfdWorkbench.Core.Assistant.AssistantArea.SolverSetup,
                CfdWorkbench.Core.Assistant.AssistantProposalKind.EnvironmentStep,
                SetupContext: ctx);
            var preview = await assistantHub.PreparePreviewAsync(
                new CfdWorkbench.Analysis.Assistant.AssistantPreviewRequest(
                    CfdWorkbench.Core.Assistant.AssistantArea.SolverSetup,
                    CfdWorkbench.Core.Assistant.AssistantProposalKind.EnvironmentStep,
                    "Explain the setup state or propose one allow-listed next step. Never suggest shell commands.",
                    prompt,
                    ValidationContext: valInput));
            if (preview.Allowed && preview.Prepared is not null && TopLevel.GetTopLevel(this) is Window owner)
            {
                var dlg = new Assistant.AssistantConsentPreviewDialog(
                    assistantHub,
                    preview.Prepared,
                    valInput)
                {
                    RequestedThemeVariant = owner.ActualThemeVariant
                };
                await dlg.ShowDialog(owner);
                if (dlg.EditPromptRequested)
                {
                    AssistantPromptBox.Focus();
                    UpdateSolverNextActions("Prompt returned for editing. Setup controls remain available offline.");
                    return;
                }
                if (dlg.ExecutionResult?.Validation is { } v)
                {
                    RenderAssistantResult(new AssistantValidationResult(
                        v.Verdict, v.Reason, v.Message, v.DisplayText, v.SuggestedEnvironmentStepId, v.Citations));
                }
                else
                {
                    UpdateSolverNextActions(dlg.ExecutionResult?.ErrorMessage ?? "Assistant request ended without a response.");
                }
                return;
            }
        }

        // Offline deterministic fallback explanation when no external model transport is wired.
        string explanation = ViewModel.CurrentCard?.PlainWhy ?? SolverSetupCopy.RouteLead;
        RenderAssistantResult(new AssistantValidationResult(
            AssistantVerdict.Shown, "offline-fixed", SolverSetupCopy.AssistantAskHeading, explanation, null, []));
    }

    private void OnUseAssistantSuggestion()
    {
        if (string.IsNullOrWhiteSpace(suggestedStepId)) return;
        ShowReceipt($"Highlighted step: {suggestedStepId}. Review Technical details before starting.");
    }

    private void RenderAssistantResult(AssistantValidationResult result)
    {
        AssistantResultCard.IsVisible = true;
        AssistantResultCard.Classes.Set("withheld", result.Verdict != AssistantVerdict.Shown);
        AssistantVerdictText.Text = result.Verdict == AssistantVerdict.Shown
            ? SolverSetupCopy.AssistantBadge
            : result.Message;
        AssistantBodyText.Text = result.DisplayText;
        AssistantCitationsText.IsVisible = result.Citations.Count > 0;
        AssistantCitationsText.Text = result.Citations.Count > 0
            ? "Citations: " + string.Join(", ", result.Citations)
            : "";
        suggestedStepId = result.SuggestedStepId;
        AssistantUseSuggestionButton.IsVisible = !string.IsNullOrWhiteSpace(suggestedStepId);
        UpdateSolverNextActions(result.Verdict == AssistantVerdict.Shown ? result.DisplayText : result.Message);
    }

    private void ShowReceipt(string message)
    {
        ReportReceiptText.Text = message;
        ReportReceiptText.IsVisible = !string.IsNullOrWhiteSpace(message);
        Reported?.Invoke(new StatusReport(message));
    }

    private HashSet<string> BuildAllowedNextSet()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (service is not null && ViewModel.RouteId is not null && RouteCatalogue.TryGetRoute(ViewModel.RouteId, out var route) && route is not null)
        {
            var facts = service.Store.ReadAll();
            HostSurveyFact? survey = null;
            for (int i = facts.Count - 1; i >= 0; i--)
            {
                if (facts[i].Kind == SetupFactEnvelope.KindSurvey && facts[i].Survey is not null)
                {
                    survey = facts[i].Survey;
                    break;
                }
            }
            foreach (string id in StepSelector.AllowedNext(route, survey, facts, service!.Registration, SessionId))
                set.Add(id);
        }
        else if (ViewModel.CurrentCard is { } card)
        {
            set.Add(card.StepId);
        }
        return set;
    }

    private static Dictionary<int, string> ParseExcerptLines(string? excerpt)
    {
        var map = new Dictionary<int, string>();
        if (string.IsNullOrWhiteSpace(excerpt)) return map;
        string[] lines = excerpt.Split('\n');
        for (int i = 0; i < lines.Length; i++)
            map[i + 1] = lines[i].TrimEnd('\r');
        return map;
    }

    private static string HeaderLabelFor(SolverReadiness readiness) => readiness switch
    {
        SolverReadiness.Ready => SolverSetupCopy.HeaderReady,
        SolverReadiness.SettingUp => SolverSetupCopy.HeaderSettingUp,
        SolverReadiness.NeedsRestart => SolverSetupCopy.HeaderNeedsRestart,
        SolverReadiness.NotReady => SolverSetupCopy.HeaderNotReady,
        SolverReadiness.Blocked => SolverSetupCopy.HeaderBlocked,
        SolverReadiness.ExistingUnverified => SolverSetupCopy.HeaderDecide,
        _ => SolverSetupCopy.HeaderNotSetUp
    };
}
