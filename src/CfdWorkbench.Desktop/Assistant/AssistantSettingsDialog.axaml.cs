using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// DialogChrome-conformant BYOK Assistant Settings modal (docs/design/byok-assistants.md §4.1, C4, Wave 12B R2-10/R2-11,
/// and Wave 4 FR-195 multi-provider + Multi-Model Foil Council setup).
/// Supports Anthropic, OpenAI-compatible, and Google Gemini provider profiles, single-provider active selection,
/// conditional 2–3 seat Council Roster and Coordinator Model selection, and read-only display for newer schema versions.
/// </summary>
public partial class AssistantSettingsDialog : Window
{
    private const double TwoColumnBreakpointDip = 980.0;
    private const double LargeScaleFontThreshold = 22.0;

    private static readonly AssistantProviderKind[] AllProviders =
    [
        AssistantProviderKind.Anthropic,
        AssistantProviderKind.OpenAiCompatible,
        AssistantProviderKind.GoogleGemini,
        AssistantProviderKind.XaiGrok
    ];

    private static readonly Regex FastModelNamePattern = new(
        @"haiku|(?<!ge)mini|nano|flash|lite|small|instant|grok-(?:[a-z0-9._-]*-)?fast",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly AssistantRuntimeHub hub;
    private readonly Dictionary<AssistantProviderKind, ProviderProfile> workingProfiles = new();
    private readonly List<AssistantProviderKind> activeProviderOptions = [];
    private readonly List<AssistantProviderKind> coordinatorOptions = [];
    private AssistantProviderKind editingProvider = AssistantProviderKind.Anthropic;
    private AssistantProviderKind? activeProviderForFeatures = AssistantProviderKind.Anthropic;
    private List<AssistantProviderKind> workingRoster = [];
    private AssistantProviderKind? workingCoordinator;
    private bool futureVersionReadOnly;
    private bool syncing;
    private bool inspectFastModel;
    private bool hubSubscribed;
    private bool initialBoundsApplied;
    private bool? isTwoColumnMode;
    private WorkbenchController? subscribedController;
    private UnitPreferences workingUnitPreferences = UnitPreferences.RiderDefault(Units.Metric);
    private readonly WorkbenchAuditLogStore fallbackAuditStore = new();

    /// <summary>Optional direct preference store for standalone dialog persistence tests without ShellHost.</summary>
    public PreferenceStore? PreferenceStoreOverride { get; set; }

    /// <summary>Last audit report copied via <c>SettingsAuditCopyButton</c> for headless verification.</summary>
    public string LastCopiedAuditReport { get; private set; } = "";

    public UnitPreferences ActiveUnitPreferences =>
        (DataContext as WorkbenchController)?.UnitPreferences ?? workingUnitPreferences;

    public AssistantSettingsDialog()
        : this(new AssistantRuntimeHub())
    {
    }

    public AssistantSettingsDialog(AssistantRuntimeHub hub)
    {
        this.hub = hub ?? throw new ArgumentNullException(nameof(hub));
        InitializeComponent();
        Icon = App.AppIcon;
        Title = AssistantCopy.SettingsDialogTitle;
        TitleText.Text = AssistantCopy.SettingsDialogTitle;
        FutureVersionBannerText.Text = AssistantCopy.FutureVersionReadOnlyNotice;
        CouncilBusyNoticeText.Text = AssistantCopy.CouncilBusyProviderNotice;
        EnableProviderHintText.Text = AssistantCopy.EnableProviderHint;
        ActiveProviderLabelText.Text = AssistantCopy.ActiveProviderLabel;
        CredentialSectionHeadingText.Text = AssistantCopy.CredentialSectionHeading;
        SaveKeyButton.Content = AssistantCopy.SaveKeyButton;
        RemoveKeyButton.Content = AssistantCopy.RemoveKeyButton;
        ProviderSectionHeadingText.Text = AssistantCopy.ProviderSectionHeading;
        EndpointUrlLabelText.Text = AssistantCopy.EndpointUrlShortLabel;
        EndpointHelperText.Text = AssistantCopy.EndpointUrlHelperText;
        ModelIdLabelText.Text = AssistantCopy.ModelIdLabel;
        OptionalFastModelIdLabelText.Text = AssistantCopy.OptionalFastModelIdLabel;
        OptionalFastModelHelperText.Text = AssistantCopy.OptionalFastModelHelperText;
        CapsSectionHeadingText.Text = AssistantCopy.CapsSectionHeading;
        PerRequestCapLabelText.Text = AssistantCopy.PerRequestCapLabel;
        DailyCapLabelText.Text = AssistantCopy.DailyCapLabel;
        TimeoutLabelText.Text = AssistantCopy.TimeoutLabel;
        NoTimeoutCheck.Content = AssistantCopy.NoTimeoutCheckLabel;
        CouncilSectionHeadingText.Text = AssistantCopy.CouncilSectionHeading;
        CouncilRosterHelpText.Text = AssistantCopy.CouncilRosterHelp;
        CoordinatorModelLabelText.Text = AssistantCopy.CoordinatorModelLabel;
        CoordinatorModelHelpText.Text = AssistantCopy.CoordinatorModelHelp;
        EvalSectionHeadingText.Text = AssistantCopy.EvalSectionHeading;
        RunEvalButton.Content = AssistantCopy.RunEvalButton;
        EvalCostText.Text = AssistantCopy.LiveEvaluationCostNote;
        RunFastEvalButton.Content = AssistantCopy.RunFastEvalButton;
        CancelEvalButton.Content = AssistantCopy.CancelConsentButton;
        EvalBusyStatusText.Text = AssistantCopy.RunningEvaluationStatus;
        AuditSectionHeadingText.Text = AssistantCopy.AuditSectionHeading;
        AuditEmptyText.Text = AssistantCopy.AuditEmptyNotice;

        ProviderPicker.ItemsSource = new[]
        {
            AssistantCopy.ProviderAnthropic,
            AssistantCopy.ProviderOpenAiCompatible,
            AssistantCopy.ProviderGoogleGemini,
            AssistantCopy.ProviderXaiGrok
        };

        SaveKeyButton.Click += (_, _) => HandleSaveKey();
        RemoveKeyButton.Click += (_, _) => HandleRemoveKey();
        SaveSettingsButton.Click += async (_, _) => await SaveSettingsNowAsync();
        RunEvalButton.Click += async (_, _) => await RunEvaluationNowAsync();
        RunFastEvalButton.Click += async (_, _) => await RunFastEvaluationNowAsync();
        CancelEvalButton.Click += (_, _) => CancelEvaluation();

        SettingsUnitSystemMetricButton.Click += (_, _) => ApplyUnitPreferences(ActiveUnitPreferences.WithSystem(Units.Metric));
        SettingsUnitSystemImperialButton.Click += (_, _) => ApplyUnitPreferences(ActiveUnitPreferences.WithSystem(Units.Imperial));
        SettingsForceWeightButton.Click += (_, _) => ApplyUnitPreferences(ActiveUnitPreferences.WithForceMode(ForceUnitMode.WeightEquivalent));
        SettingsForceScientificButton.Click += (_, _) => ApplyUnitPreferences(ActiveUnitPreferences.WithForceMode(ForceUnitMode.Scientific));
        SettingsSpeedKnotsButton.Click += (_, _) => ApplyUnitPreferences(ActiveUnitPreferences.WithSpeedMode(SpeedUnitMode.Knots));
        SettingsSpeedSystemButton.Click += (_, _) => ApplyUnitPreferences(ActiveUnitPreferences.WithSpeedMode(SpeedUnitMode.SystemDefault));

        SettingsAuditFilterPicker.ItemsSource = new[] { "All", "Failures & Vetoes" };
        SettingsAuditFilterPicker.SelectedIndex = 0;
        SettingsAuditFilterPicker.SelectionChanged += (_, _) => RefreshAuditLogPreview();
        SettingsAuditRefreshButton.Click += (_, _) => RefreshAuditLogPreview();
        SettingsAuditCopyButton.Click += async (_, _) => await CopyAuditReportAsync();
        InspectPrimaryModelButton.Click += (_, _) =>
        {
            inspectFastModel = false;
            RenderCurrentFormEligibility();
        };
        InspectFastModelButton.Click += (_, _) =>
        {
            inspectFastModel = true;
            RenderCurrentFormEligibility();
        };
        CloseButton.Click += (_, _) => Close();

        SelectAnthropicCardButton.Click += (_, _) => SelectProfileForEditing(AssistantProviderKind.Anthropic);
        SelectOpenAiCardButton.Click += (_, _) => SelectProfileForEditing(AssistantProviderKind.OpenAiCompatible);
        SelectGeminiCardButton.Click += (_, _) => SelectProfileForEditing(AssistantProviderKind.GoogleGemini);
        SelectGrokCardButton.Click += (_, _) => SelectProfileForEditing(AssistantProviderKind.XaiGrok);

        AnthropicEnabledCheck.IsCheckedChanged += (_, _) => OnProfileEnabledToggled(AssistantProviderKind.Anthropic, AnthropicEnabledCheck.IsChecked == true);
        OpenAiEnabledCheck.IsCheckedChanged += (_, _) => OnProfileEnabledToggled(AssistantProviderKind.OpenAiCompatible, OpenAiEnabledCheck.IsChecked == true);
        GeminiEnabledCheck.IsCheckedChanged += (_, _) => OnProfileEnabledToggled(AssistantProviderKind.GoogleGemini, GeminiEnabledCheck.IsChecked == true);
        GrokEnabledCheck.IsCheckedChanged += (_, _) => OnProfileEnabledToggled(AssistantProviderKind.XaiGrok, GrokEnabledCheck.IsChecked == true);

        ActiveProviderPicker.SelectionChanged += (_, _) => OnActiveProviderPickerChanged();
        FrontierPresetPicker.SelectionChanged += (_, _) => OnFrontierPresetSelected();

        CouncilSeatAnthropicCheck.IsCheckedChanged += (_, _) => OnCouncilRosterToggled(AssistantProviderKind.Anthropic, CouncilSeatAnthropicCheck.IsChecked == true);
        CouncilSeatOpenAiCheck.IsCheckedChanged += (_, _) => OnCouncilRosterToggled(AssistantProviderKind.OpenAiCompatible, CouncilSeatOpenAiCheck.IsChecked == true);
        CouncilSeatGeminiCheck.IsCheckedChanged += (_, _) => OnCouncilRosterToggled(AssistantProviderKind.GoogleGemini, CouncilSeatGeminiCheck.IsChecked == true);
        CouncilSeatGrokCheck.IsCheckedChanged += (_, _) => OnCouncilRosterToggled(AssistantProviderKind.XaiGrok, CouncilSeatGrokCheck.IsChecked == true);
        CoordinatorModelPicker.SelectionChanged += (_, _) => OnCoordinatorPickerChanged();

        ProviderPicker.SelectionChanged += (_, _) => OnProviderChanged();
        EndpointUrlBox.TextChanged += (_, _) => OnModelOrEndpointEdited();
        ModelIdBox.TextChanged += (_, _) => OnModelOrEndpointEdited();
        OptionalFastModelIdBox.TextChanged += (_, _) => OnModelOrEndpointEdited();
        PerRequestMaxTokensBox.TextChanged += (_, _) => OnCapsOrTimeoutEdited();
        DailyCapBox.TextChanged += (_, _) => OnCapsOrTimeoutEdited();
        TimeoutSecondsBox.TextChanged += (_, _) => OnCapsOrTimeoutEdited();
        NoTimeoutCheck.IsCheckedChanged += (_, _) =>
        {
            if (syncing) return;
            syncing = true;
            try
            {
                if (NoTimeoutCheck.IsChecked == true)
                {
                    TimeoutSecondsBox.Text = "0";
                    TimeoutSecondsBox.IsEnabled = false;
                }
                else
                {
                    if ((TimeoutSecondsBox.Text ?? "").Trim() is "" or "0")
                        TimeoutSecondsBox.Text = AssistantSettings.DefaultTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
                    TimeoutSecondsBox.IsEnabled = !futureVersionReadOnly && !hub.IsProviderBusyInCouncil(editingProvider);
                }
            }
            finally
            {
                syncing = false;
            }
            OnCapsOrTimeoutEdited();
        };

        SubscribeHub();
        DataContextChanged += (_, _) => OnControllerContextChanged();
        SizeChanged += (_, _) => UpdateResponsiveColumns();
        Opened += (_, _) =>
        {
            SubscribeHub();
            OnControllerContextChanged();
            if (!initialBoundsApplied)
            {
                initialBoundsApplied = true;
                ApplyInitialBounds(Owner as Window);
            }
            UpdateResponsiveColumns();
            _ = RefreshFromStoreAsync();
        };
        Closed += (_, _) =>
        {
            UnsubscribeHub();
            UnsubscribeController();
        };

        BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
        RefreshUnitsUi();
        RefreshAuditLogPreview();
        UpdateResponsiveColumns();
    }

    private void ApplyInitialBounds(Window? owner)
    {
        double minW = MinWidth > 0 ? MinWidth : 560.0;
        double minH = MinHeight > 0 ? MinHeight : 380.0;

        if (owner is { Bounds.Width: > 0, Bounds.Height: > 0 })
        {
            double availW = Math.Max(280.0, owner.Bounds.Width - 48.0);
            double availH = Math.Max(240.0, owner.Bounds.Height - 48.0);
            if (availW < minW) MinWidth = availW;
            if (availH < minH) MinHeight = availH;

            Width = Math.Clamp(Math.Round(owner.Bounds.Width * 0.86), MinWidth, Math.Min(1240.0, availW));
            Height = Math.Clamp(Math.Round(owner.Bounds.Height * 0.88), MinHeight, Math.Min(980.0, availH));

            if (WindowStartupLocation == WindowStartupLocation.CenterOwner)
            {
                double scale = DesktopScaling > 0 ? DesktopScaling : 1.0;
                int dx = (int)Math.Round(((owner.Bounds.Width - Width) * 0.5) * scale);
                int dy = (int)Math.Round(((owner.Bounds.Height - Height) * 0.5) * scale);
                Position = new PixelPoint(
                    Math.Max(0, owner.Position.X + dx),
                    Math.Max(0, owner.Position.Y + dy));
            }
            return;
        }

        if (Screens?.Primary is { WorkingArea: var work } && work.Width > 0 && work.Height > 0)
        {
            double scale = DesktopScaling > 0 ? DesktopScaling : 1.0;
            double screenDipW = work.Width / scale;
            double screenDipH = work.Height / scale;
            double availW = Math.Max(minW, screenDipW - 64.0);
            double availH = Math.Max(minH, screenDipH - 64.0);
            Width = Math.Clamp(Math.Round(screenDipW * 0.72), minW, Math.Min(1200.0, availW));
            Height = Math.Clamp(Math.Round(screenDipH * 0.82), minH, Math.Min(960.0, availH));
        }
    }

    private void UpdateResponsiveColumns()
    {
        double effectiveWidth = ClientSize.Width > 0 ? ClientSize.Width : Width;
        bool wantTwoColumns = effectiveWidth >= TwoColumnBreakpointDip && FontSize < LargeScaleFontThreshold;
        if (isTwoColumnMode == wantTwoColumns)
            return;

        isTwoColumnMode = wantTwoColumns;
        if (wantTwoColumns)
        {
            SettingsColumnsGrid.ColumnDefinitions = new ColumnDefinitions("11*,13*");
            SettingsColumnsGrid.RowDefinitions = new RowDefinitions("Auto");
            Grid.SetRow(ConfigColumnPanel, 0);
            Grid.SetColumn(ConfigColumnPanel, 0);
            Grid.SetRow(EvalAndAuditColumnPanel, 0);
            Grid.SetColumn(EvalAndAuditColumnPanel, 1);
        }
        else
        {
            SettingsColumnsGrid.ColumnDefinitions = new ColumnDefinitions("*");
            SettingsColumnsGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetRow(ConfigColumnPanel, 0);
            Grid.SetColumn(ConfigColumnPanel, 0);
            Grid.SetRow(EvalAndAuditColumnPanel, 1);
            Grid.SetColumn(EvalAndAuditColumnPanel, 0);
        }
    }

    private void SubscribeHub()
    {
        if (hubSubscribed) return;
        hubSubscribed = true;
        hub.EvalProgressChanged += OnHubEvalProgressChanged;
        hub.StateChanged += OnHubStateChanged;
    }

    private void UnsubscribeHub()
    {
        if (!hubSubscribed) return;
        hubSubscribed = false;
        hub.EvalProgressChanged -= OnHubEvalProgressChanged;
        hub.StateChanged -= OnHubStateChanged;
    }

    private void OnControllerContextChanged()
    {
        var next = DataContext as WorkbenchController;
        if (!ReferenceEquals(subscribedController, next))
        {
            UnsubscribeController();
            subscribedController = next;
            if (subscribedController is not null)
            {
                workingUnitPreferences = subscribedController.UnitPreferences;
                subscribedController.UnitsChanged += OnControllerUnitsChanged;
            }
        }
        RefreshUnitsUi();
        RefreshAuditLogPreview();
    }

    private void UnsubscribeController()
    {
        if (subscribedController is not null)
        {
            subscribedController.UnitsChanged -= OnControllerUnitsChanged;
            subscribedController = null;
        }
    }

    private void OnControllerUnitsChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (subscribedController is not null)
                workingUnitPreferences = subscribedController.UnitPreferences;
            RefreshUnitsUi();
            RefreshAuditLogPreview();
        });
    }

    private void ApplyUnitPreferences(UnitPreferences next)
    {
        workingUnitPreferences = next;
        if (DataContext is WorkbenchController ctrl)
        {
            ctrl.UnitPreferences = next;
        }

        if (PreferenceStoreOverride is { } prefStore)
        {
            string unitsVal = next.System == Units.Imperial ? DisplayPreferences.Imperial : DisplayPreferences.Metric;
            string forceVal = next.ForceMode == ForceUnitMode.Scientific ? DisplayPreferences.ForceNewtons : DisplayPreferences.ForceMass;
            string speedVal = next.SpeedMode == SpeedUnitMode.SystemDefault ? DisplayPreferences.SpeedMetersPerSecond : DisplayPreferences.SpeedKnots;
            _ = prefStore.SaveUnitPreferencesAsync(unitsVal, forceVal, speedVal, CancellationToken.None);
        }

        RefreshUnitsUi();
        RefreshAuditLogPreview();
    }

    private void RefreshUnitsUi()
    {
        var prefs = ActiveUnitPreferences;
        bool isImperial = prefs.System == Units.Imperial;
        bool isScientific = prefs.ForceMode == ForceUnitMode.Scientific;
        bool isSystemSpeed = prefs.SpeedMode == SpeedUnitMode.SystemDefault;

        SettingsUnitSystemMetricButton.Classes.Set("primary", !isImperial);
        SettingsUnitSystemImperialButton.Classes.Set("primary", isImperial);
        SettingsForceWeightButton.Classes.Set("primary", !isScientific);
        SettingsForceScientificButton.Classes.Set("primary", isScientific);
        SettingsSpeedKnotsButton.Classes.Set("primary", !isSystemSpeed);
        SettingsSpeedSystemButton.Classes.Set("primary", isSystemSpeed);

        string sysName = isImperial ? "Imperial" : "Metric";
        string forceUnit = Labels.ForceUnit(prefs);
        string speedUnit = Labels.SpeedUnit(prefs);
        SettingsUnitsSummaryText.Text = $"Active display: {sysName} · Forces in {forceUnit} · Speeds in {speedUnit}";
    }

    public void RefreshAuditLogPreview()
    {
        var ctrl = DataContext as WorkbenchController;
        var store = ctrl?.AuditLog ?? fallbackAuditStore;
        string scrubbedPath = WorkbenchAuditLogStore.ScrubSensitiveText(store.ResolvedPath);
        SettingsAuditPathText.Text = $"Audit log path: {scrubbedPath}";

        var merged = new List<WorkbenchAuditEntry>();
        var seenEventIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var diskEntry in store.Query(new WorkbenchAuditQuery(TailCount: 100)))
        {
            if (seenEventIds.Add(diskEntry.EventId))
                merged.Add(diskEntry);
        }

        int projectTurns = 0;
        int projectDecisions = 0;
        int projectAuditCount = 0;
        bool hasProjectSession = false;

        if (ctrl is not null)
        {
            try
            {
                var studioRec = ctrl.ActiveSession.ReadStudioSession();
                if (studioRec is not null)
                {
                    hasProjectSession = true;
                    projectTurns = StudioRecords.Transcript(studioRec).Count();
                    projectDecisions = studioRec.Decisions?.Count ?? 0;
                    var projAudit = studioRec.AuditEntries ?? [];
                    projectAuditCount = projAudit.Count;
                    foreach (var projEntry in projAudit)
                    {
                        if (seenEventIds.Add(projEntry.EventId))
                            merged.Add(WorkbenchAuditLogStore.ScrubEntry(projEntry));
                    }
                }
            }
            catch (ContractError)
            {
                // Empty or closed session: show disk audit log only.
            }
        }

        merged.Sort((a, b) =>
        {
            int cmp = a.TimestampUtc.CompareTo(b.TimestampUtc);
            return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
        });

        SettingsAuditSessionSummaryText.Text = hasProjectSession
            ? string.Create(CultureInfo.InvariantCulture,
                $"Active project session: {projectTurns} turn(s) · {projectDecisions} decision(s) · {projectAuditCount} project audit entry/entries · {merged.Count} combined entry/entries.")
            : string.Create(CultureInfo.InvariantCulture,
                $"No active project session open — showing {merged.Count} local disk audit entry/entries.");

        bool failuresOnly = SettingsAuditFilterPicker.SelectedIndex == 1;
        IReadOnlyList<WorkbenchAuditEntry> filtered = failuresOnly
            ? merged.Where(IsFailureOrVetoEntry).ToArray()
            : merged;

        string sourceLabel = hasProjectSession ? $"{scrubbedPath} + project session" : scrubbedPath;
        SettingsAuditLogPreviewText.Text = WorkbenchAuditLogStore.FormatHumanReport(filtered, sourceLabel);
    }

    private static bool IsFailureOrVetoEntry(WorkbenchAuditEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.ErrorCode))
            return true;
        string outcome = entry.Outcome ?? "";
        return outcome.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
               outcome.Contains("veto", StringComparison.OrdinalIgnoreCase) ||
               outcome.Contains("refus", StringComparison.OrdinalIgnoreCase) ||
               outcome.Contains("error", StringComparison.OrdinalIgnoreCase) ||
               outcome.Contains("block", StringComparison.OrdinalIgnoreCase) ||
               outcome.Contains("cancel", StringComparison.OrdinalIgnoreCase) ||
               outcome.Contains("warn", StringComparison.OrdinalIgnoreCase);
    }

    private async Task CopyAuditReportAsync()
    {
        string report = SettingsAuditLogPreviewText.Text ?? "";
        LastCopiedAuditReport = report;
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null)
                await clipboard.SetTextAsync(report);
            SettingsAuditFeedbackText.Text = "Copied scrubbed audit report.";
            SettingsAuditFeedbackText.IsVisible = true;
        }
        catch (Exception)
        {
            SettingsAuditFeedbackText.Text = "Clipboard unavailable in this environment.";
            SettingsAuditFeedbackText.IsVisible = true;
        }
    }

    private void OnHubEvalProgressChanged(AssistantEvalProgress? progress)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (!hubSubscribed) return;
            if (progress is null)
            {
                var keepEditing = editingProvider;
                var audit = await hub.ReadAuditEntriesAsync(50);
                if (!hubSubscribed) return;
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                if (editingProvider != keepEditing)
                    SelectProfileForEditing(keepEditing);
                RenderAudit(audit);
                if (!string.IsNullOrWhiteSpace(hub.LastEvalSaveError))
                    ShowEvalFeedback(hub.LastEvalSaveError, isError: true);
                else if (!string.IsNullOrWhiteSpace(hub.LastEvalOutcomeNotice))
                    ShowEvalFeedback(hub.LastEvalOutcomeNotice, isError: false);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(progress.ConsoleLine))
                    AppendEvalConsoleLine(progress.ConsoleLine, progress.ElapsedMs);
                RenderCurrentFormEligibility();
            }
        });
    }

    public bool UseLiveWireEval { get; set; } = true;

    private void OnHubStateChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!hubSubscribed) return;
            UpdateCredentialChrome();
            UpdateProfileCardsAndCouncilSection();
            DailyUsageText.Text = AssistantCopy.DailyUsageSummary(
                hub.GetDailyRequestsUsedUtc(editingProvider),
                workingProfiles[editingProvider].DailyRequestCap);
        });
    }

    /// <summary>
    /// Live by default: only a live run asks the model and can enable proposals. False runs the offline validator self-test
    /// (fixtures only, never enables proposals; EVAL-GATE-SCORES-OWN-FIXTURES).
    /// </summary>
    private readonly Queue<string> evalConsoleLines = new();

    private void AppendEvalConsoleLine(string line, long elapsedMs)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;
        string clean = line.Trim();
        string stamped = string.Create(CultureInfo.InvariantCulture, $"[{elapsedMs / 1000.0:0.0}s] {clean}");
        if (evalConsoleLines.Count > 0 && evalConsoleLines.LastOrDefault() == stamped)
            return;
        evalConsoleLines.Enqueue(stamped);
        while (evalConsoleLines.Count > 40)
            evalConsoleLines.Dequeue();
        EvalConsoleLogBox.Text = string.Join("\n", evalConsoleLines);
        EvalConsoleLogBox.CaretIndex = EvalConsoleLogBox.Text.Length;
    }

    public void CancelEvaluation() => hub.CancelActiveEvaluation();

    public async Task RefreshFromStoreAsync()
    {
        if (hub.IsEvaluationRunning || !string.IsNullOrWhiteSpace(hub.LastEvalSaveError))
        {
            var currentAudit = await hub.ReadAuditEntriesAsync(50);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                RenderAudit(currentAudit);
            });
            return;
        }

        var status = await hub.RefreshStatusAsync();
        var audit = await hub.ReadAuditEntriesAsync(50);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            BindSettings(status.Settings, status.Eligibility, status.DailyRequestsUsedUtc);
            RenderAudit(audit);
        });
    }

    public async Task<AssistantSettingsSaveResult> SaveSettingsNowAsync()
    {
        if (futureVersionReadOnly)
        {
            ShowEndpointOrSettingsError(AssistantCopy.FutureVersionReadOnlyNotice);
            return new AssistantSettingsSaveResult(false, "never-write", AssistantSettings.FutureVersionCode, AssistantCopy.FutureVersionReadOnlyNotice);
        }

        if (!TryBuildCandidateSettings(out var candidate, out string? errorCode, out string? error))
        {
            ShowEndpointOrSettingsError(error ?? AssistantCopy.EndpointInvalidError);
            return new AssistantSettingsSaveResult(false, "rejected", errorCode ?? "ASSISTANT-UI-VALIDATION", error);
        }

        var result = await hub.SaveSettingsAsync(candidate!);
        if (result.Succeeded)
        {
            ClearEndpointError();
            SettingsFeedbackText.Text = "Settings saved.";
            SettingsFeedbackText.IsVisible = true;
            BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
        }
        else
        {
            ShowEndpointOrSettingsError(result.Message ?? "Failed to save settings.");
        }
        return result;
    }

    public Task<AssistantEvalRunResult?> RunEvaluationNowAsync(CancellationToken ct = default) =>
        RunEvaluationForTargetAsync(targetModelId: null, ct: ct);

    public Task<AssistantEvalRunResult?> RunFastEvaluationNowAsync(CancellationToken ct = default)
    {
        string fastId = (OptionalFastModelIdBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(fastId))
        {
            ShowEndpointOrSettingsError("Enter an optional fast model identifier before running fast-model evaluation.");
            return Task.FromResult<AssistantEvalRunResult?>(null);
        }
        return RunEvaluationForTargetAsync(targetModelId: fastId, ct: ct);
    }

    private async Task<AssistantEvalRunResult?> RunEvaluationForTargetAsync(string? targetModelId, CancellationToken ct)
    {
        if (futureVersionReadOnly)
            return null;
        if (hub.IsEvaluationRunning)
            return await (hub.ActiveEvaluationTask ?? Task.FromResult<AssistantEvalRunResult?>(null));

        var targetKind = editingProvider;
        string? normalizedFast = NormalizeOptionalModelId(OptionalFastModelIdBox.Text);
        inspectFastModel = !string.IsNullOrWhiteSpace(targetModelId) &&
            string.Equals(targetModelId.Trim(), normalizedFast, StringComparison.Ordinal);
        ClearEvalFeedback();

        try
        {
            if (UseLiveWireEval && !hub.Credentials.HasKey(targetKind))
            {
                ShowEvalFeedback(AssistantCopy.LiveEvaluationNeedsKeyNotice, isError: true);
                return null;
            }

            // Auto-enable the card being evaluated if unchecked, while preserving the user's chosen ActiveProvider (MRC-05).
            FlushDetailPaneToWorkingProfile();
            if (!workingProfiles[targetKind].Enabled)
            {
                workingProfiles[targetKind] = workingProfiles[targetKind] with { Enabled = true };
                if (activeProviderForFeatures is null)
                    activeProviderForFeatures = targetKind;
                UpdateProfileCardsAndCouncilSection();
            }

            if (!TryBuildCandidateSettings(out var candidate, out _, out string? buildErr, forceActiveProvider: null))
            {
                ShowEvalFeedback(buildErr ?? AssistantCopy.EndpointInvalidError, isError: true);
                return null;
            }
            var saveBeforeRun = await hub.SaveSettingsAsync(candidate!, ct);
            if (!saveBeforeRun.Succeeded)
            {
                ShowEvalFeedback(saveBeforeRun.Message ?? "Failed to save settings before evaluation.", isError: true);
                return null;
            }

            string displayModel = string.IsNullOrWhiteSpace(targetModelId)
                ? workingProfiles[targetKind].FrontierModelId
                : targetModelId.Trim();
            RunEvalButton.IsEnabled = false;
            RunFastEvalButton.IsEnabled = false;
            CancelEvalButton.IsVisible = true;
            CancelEvalButton.IsEnabled = true;
            evalConsoleLines.Clear();
            EvalConsoleLogBox.Text = string.Create(CultureInfo.InvariantCulture, $"[0.0s] Starting live evaluation on {displayModel} (Cancel anytime)…");
            EvalBusyBanner.IsVisible = true;
            EvalBusyStatusText.Text = string.IsNullOrWhiteSpace(targetModelId)
                ? AssistantCopy.RunningEvaluationStatus
                : $"Running evaluation on {displayModel}\u2026";

            var res = await hub.StartOrJoinEvaluationAsync(
                liveWire: UseLiveWireEval,
                targetModelId: targetModelId,
                ct: ct,
                targetProvider: targetKind);
            if (!hubSubscribed)
                return res;

            if (res is null)
            {
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                if (editingProvider != targetKind)
                    SelectProfileForEditing(targetKind);
                ShowEvalFeedback(hub.LastEvalOutcomeNotice ?? AssistantCopy.EvaluationCancelledNotice, isError: false);
                return null;
            }

            var audit = await hub.ReadAuditEntriesAsync(50, ct);
            BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
            if (editingProvider != targetKind)
                SelectProfileForEditing(targetKind);
            RenderAudit(audit);
            if (!res.SaveResult.Succeeded)
            {
                ShowEvalFeedback(
                    hub.LastEvalSaveError ?? res.SaveResult.Message ?? "Failed to save evaluation receipt.",
                    isError: true);
            }
            else if (!res.LiveWire)
            {
                ShowEvalFeedback(AssistantCopy.OfflineSelfTestNotice, isError: false);
            }
            return res;
        }
        catch (OperationCanceledException)
        {
            if (hubSubscribed)
            {
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                if (editingProvider != targetKind)
                    SelectProfileForEditing(targetKind);
                ShowEvalFeedback(AssistantCopy.EvaluationCancelledNotice, isError: false);
            }
            return null;
        }
        catch (CfdWorkbench.Core.ContractError ce)
        {
            if (hubSubscribed)
            {
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                if (editingProvider != targetKind)
                    SelectProfileForEditing(targetKind);
                string friendly = ce.Code switch
                {
                    "ASSISTANT-PROVIDER-DISABLED" => "Enable this provider above before running its evaluation.",
                    "ASSISTANT-MODEL-ID-INVALID" => AssistantCopy.InvalidGeminiModelIdNotice,
                    _ => !string.IsNullOrWhiteSpace(ce.Reason) && !Regex.IsMatch(ce.Reason, @"\b[A-Z]{2,}-\d")
                        ? ce.Reason
                        : "Could not run model evaluation with the current provider settings."
                };
                ShowEvalFeedback(friendly, isError: true);
            }
            return null;
        }
        catch (Exception ex)
        {
            if (hubSubscribed)
            {
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                if (editingProvider != targetKind)
                    SelectProfileForEditing(targetKind);
                ShowEvalFeedback(ex.Message, isError: true);
            }
            return null;
        }
        finally
        {
            if (hubSubscribed && !hub.IsEvaluationRunning)
            {
                EvalBusyBanner.IsVisible = false;
                CancelEvalButton.IsVisible = false;
                RunEvalButton.IsEnabled = !futureVersionReadOnly && !hub.IsProviderBusyInCouncil(editingProvider);
                RunFastEvalButton.IsEnabled = !futureVersionReadOnly && !hub.IsProviderBusyInCouncil(editingProvider) &&
                    !string.IsNullOrWhiteSpace(OptionalFastModelIdBox.Text);
            }
        }
    }

    private void HandleSaveKey()
    {
        if (futureVersionReadOnly || hub.IsProviderBusyInCouncil(editingProvider)) return;
        var provider = editingProvider;
        string raw = (ApiKeyBox.Text ?? "").Trim();
        var res = hub.SaveKey(provider, raw);
        ApiKeyBox.Text = "";
        if (res.Succeeded)
        {
            KeyFeedbackText.Text = AssistantCopy.KeySavedNotice;
            KeyFeedbackText.IsVisible = true;
        }
        else
        {
            string reason = res.Message ?? AssistantCopy.KeyEmptyError;
            KeyFeedbackText.Text = string.Equals(res.ErrorCode, "CRED-EMPTY", StringComparison.Ordinal) ||
                string.Equals(res.ErrorCode, "CRED-TOO-LARGE", StringComparison.Ordinal)
                ? reason
                : AssistantCopy.KeyStoreFailure(reason);
            KeyFeedbackText.IsVisible = true;
        }
        UpdateCredentialChrome();
        UpdateProfileCardsAndCouncilSection();
    }

    private void HandleRemoveKey()
    {
        if (futureVersionReadOnly || hub.IsProviderBusyInCouncil(editingProvider)) return;
        var provider = editingProvider;
        var res = hub.RemoveKey(provider);
        ApiKeyBox.Text = "";
        KeyFeedbackText.Text = res.Succeeded
            ? AssistantCopy.KeyRemovedReceipt
            : (res.Message ?? AssistantCopy.CredentialStoreUnsupported);
        KeyFeedbackText.IsVisible = true;
        UpdateCredentialChrome();
        UpdateProfileCardsAndCouncilSection();
    }

    private void SelectProfileForEditing(AssistantProviderKind provider)
    {
        if (syncing) return;
        FlushDetailPaneToWorkingProfile();
        editingProvider = provider;
        syncing = true;
        try
        {
            ProviderPicker.SelectedIndex = ProviderToIndex(provider);
            LoadProfileIntoDetailPane(workingProfiles[provider]);
        }
        finally
        {
            syncing = false;
        }
        UpdateCredentialChrome();
        UpdateProfileCardsAndCouncilSection();
        OnModelOrEndpointEdited();
    }

    private void OnProfileEnabledToggled(AssistantProviderKind provider, bool enabled)
    {
        if (syncing || futureVersionReadOnly) return;
        FlushDetailPaneToWorkingProfile();
        var current = workingProfiles[provider];
        workingProfiles[provider] = current with { Enabled = enabled };

        var enabledKinds = AllProviders.Where(k => workingProfiles[k].Enabled).ToList();
        if (enabledKinds.Count == 0)
        {
            activeProviderForFeatures = null;
            workingRoster.Clear();
            workingCoordinator = null;
        }
        else
        {
            if (activeProviderForFeatures is null || !workingProfiles[activeProviderForFeatures.Value].Enabled)
                activeProviderForFeatures = enabledKinds[0];
            if (!enabled)
            {
                workingRoster.Remove(provider);
                if (workingRoster.Count < 2)
                {
                    workingRoster.Clear();
                    workingCoordinator = null;
                }
                else if (workingCoordinator == provider)
                {
                    workingCoordinator = workingRoster[0];
                }
            }
        }

        if (enabled)
            SelectProfileForEditing(provider);
        else
            UpdateProfileCardsAndCouncilSection();
    }

    private void OnActiveProviderPickerChanged()
    {
        if (syncing || futureVersionReadOnly) return;
        int idx = ActiveProviderPicker.SelectedIndex;
        if (idx >= 0 && idx < activeProviderOptions.Count)
            activeProviderForFeatures = activeProviderOptions[idx];
    }

    private void OnFrontierPresetSelected()
    {
        if (syncing || futureVersionReadOnly) return;
        if (FrontierPresetPicker.SelectedItem is string chosen &&
            !string.Equals(chosen, AssistantCopy.CustomFrontierModelItem, StringComparison.Ordinal))
        {
            ModelIdBox.Text = chosen;
        }
    }

    private void OnCouncilRosterToggled(AssistantProviderKind provider, bool included)
    {
        if (syncing || futureVersionReadOnly) return;
        if (included)
        {
            if (!workingRoster.Contains(provider))
                workingRoster.Add(provider);
        }
        else
        {
            workingRoster.Remove(provider);
        }

        if (workingRoster.Count == 0)
            workingCoordinator = null;
        else if (workingCoordinator is null || !workingRoster.Contains(workingCoordinator.Value))
            workingCoordinator = workingRoster[0];

        UpdateProfileCardsAndCouncilSection();
    }

    private void OnCoordinatorPickerChanged()
    {
        if (syncing || futureVersionReadOnly) return;
        int idx = CoordinatorModelPicker.SelectedIndex;
        if (idx >= 0 && idx < coordinatorOptions.Count)
            workingCoordinator = coordinatorOptions[idx];
        UpdateCouncilBoundLine();
    }

    private void OnProviderChanged()
    {
        if (syncing) return;
        FlushDetailPaneToWorkingProfile();
        var next = SelectedProvider();
        int enabledBefore = AllProviders.Count(k => workingProfiles[k].Enabled);
        editingProvider = next;

        // Switching the ProviderPicker in single-provider mode enables the target profile and updates active provider
        // so legacy single-provider workflows stay seamless.
        if (enabledBefore <= 1)
        {
            workingProfiles[next] = workingProfiles[next] with { Enabled = true };
            activeProviderForFeatures = next;
        }

        syncing = true;
        try
        {
            LoadProfileIntoDetailPane(workingProfiles[next]);
        }
        finally
        {
            syncing = false;
        }

        UpdateCredentialChrome();
        UpdateProfileCardsAndCouncilSection();
        OnModelOrEndpointEdited();
    }

    private void OnCapsOrTimeoutEdited()
    {
        if (syncing) return;
        FlushDetailPaneToWorkingProfile();
        UpdateProfileCardsAndCouncilSection();
    }

    private void OnModelOrEndpointEdited()
    {
        if (syncing) return;
        FlushDetailPaneToWorkingProfile();

        string endpoint = (EndpointUrlBox.Text ?? "").Trim();
        string modelId = (ModelIdBox.Text ?? "").Trim();
        SyncFrontierPresetSelection(editingProvider, modelId);

        var check = ByokLlmTransport.ValidateEndpointUri(endpoint);
        if (!check.IsValid)
        {
            ShowEndpointError(check.Message ?? AssistantCopy.EndpointInvalidError);
        }
        else if (!string.IsNullOrWhiteSpace(modelId) && IsNonFrontierModelId(modelId))
        {
            ShowEndpointError(AssistantCopy.NonFrontierModelRefusal(modelId));
        }
        else if (editingProvider == AssistantProviderKind.GoogleGemini &&
                 !string.IsNullOrWhiteSpace(modelId) &&
                 !FrontierModelId.ValidGeminiSegment(modelId))
        {
            ShowEndpointError(AssistantCopy.InvalidGeminiModelIdNotice);
        }
        else
        {
            ClearEndpointError();
        }

        UpdateProfileCardsAndCouncilSection();
        // Immediately evaluate eligibility for the edited provider/endpoint/model so any model change
        // immediately shows "Unevaluated on this model" before even closing Settings.
        RenderCurrentFormEligibility();
    }

    private void FlushDetailPaneToWorkingProfile()
    {
        if (!workingProfiles.TryGetValue(editingProvider, out var current))
            return;

        int maxTokens = int.TryParse(PerRequestMaxTokensBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mt)
            ? mt : current.PerRequestMaxTokens;
        int dailyCap = int.TryParse(DailyCapBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dc)
            ? dc : current.DailyRequestCap;
        int timeoutSec = NoTimeoutCheck.IsChecked == true
            ? AssistantSettings.NoTimeoutSeconds
            : (int.TryParse(TimeoutSecondsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ts)
                ? ts : current.TimeoutSeconds);

        workingProfiles[editingProvider] = current with
        {
            EndpointUrl = (EndpointUrlBox.Text ?? "").Trim(),
            FrontierModelId = (ModelIdBox.Text ?? "").Trim(),
            OptionalFastModelId = NormalizeOptionalModelId(OptionalFastModelIdBox.Text),
            PerRequestMaxTokens = maxTokens,
            DailyRequestCap = dailyCap,
            TimeoutSeconds = timeoutSec
        };
    }

    private void LoadProfileIntoDetailPane(ProviderProfile profile)
    {
        EndpointUrlBox.Text = profile.EndpointUrl;
        PopulateFrontierPresets(profile.ProviderKind, profile.FrontierModelId);
        ModelIdBox.Text = profile.FrontierModelId;
        OptionalFastModelIdBox.Text = profile.OptionalFastModelId ?? "";
        PerRequestMaxTokensBox.Text = profile.PerRequestMaxTokens.ToString(CultureInfo.InvariantCulture);
        DailyCapBox.Text = profile.DailyRequestCap.ToString(CultureInfo.InvariantCulture);
        TimeoutSecondsBox.Text = profile.TimeoutSeconds.ToString(CultureInfo.InvariantCulture);
        NoTimeoutCheck.IsChecked = profile.TimeoutSeconds == AssistantSettings.NoTimeoutSeconds;
        TimeoutSecondsBox.IsEnabled = !futureVersionReadOnly &&
            !hub.IsProviderBusyInCouncil(profile.ProviderKind) &&
            profile.TimeoutSeconds != AssistantSettings.NoTimeoutSeconds;
        DailyUsageText.Text = AssistantCopy.DailyUsageSummary(
            hub.GetDailyRequestsUsedUtc(profile.ProviderKind),
            profile.DailyRequestCap);
    }

    private void PopulateFrontierPresets(AssistantProviderKind kind, string currentModelId)
    {
        string[] presets = GetCuratedPresets(kind);
        FrontierPresetPicker.ItemsSource = presets;
        SyncFrontierPresetSelection(kind, currentModelId);
    }

    private void SyncFrontierPresetSelection(AssistantProviderKind kind, string modelId)
    {
        bool prevSync = syncing;
        syncing = true;
        try
        {
            string[] presets = GetCuratedPresets(kind);
            int idx = Array.FindIndex(presets, p => string.Equals(p, modelId, StringComparison.Ordinal));
            FrontierPresetPicker.SelectedIndex = idx >= 0 ? idx : presets.Length - 1;
        }
        finally
        {
            syncing = prevSync;
        }
    }

    private static string[] GetCuratedPresets(AssistantProviderKind kind) => kind switch
    {
        AssistantProviderKind.Anthropic => ["claude-opus-5-5", AssistantSettings.DefaultModelId, AssistantCopy.CustomFrontierModelItem],
        AssistantProviderKind.OpenAiCompatible => [FrontierModelId.DefaultFor(AssistantProviderKind.OpenAiCompatible), AssistantCopy.CustomFrontierModelItem],
        AssistantProviderKind.GoogleGemini => [FrontierModelId.DefaultFor(AssistantProviderKind.GoogleGemini), AssistantCopy.CustomFrontierModelItem],
        AssistantProviderKind.XaiGrok => [FrontierModelId.DefaultFor(AssistantProviderKind.XaiGrok), AssistantCopy.CustomFrontierModelItem],
        _ => [AssistantCopy.CustomFrontierModelItem]
    };

    private static bool IsCuratedFrontierId(AssistantProviderKind kind, string modelId) => kind switch
    {
        AssistantProviderKind.Anthropic => modelId is "claude-opus-5-5" or AssistantSettings.DefaultModelId,
        AssistantProviderKind.OpenAiCompatible => modelId == FrontierModelId.DefaultFor(AssistantProviderKind.OpenAiCompatible),
        AssistantProviderKind.GoogleGemini => modelId == FrontierModelId.DefaultFor(AssistantProviderKind.GoogleGemini),
        AssistantProviderKind.XaiGrok => modelId == FrontierModelId.DefaultFor(AssistantProviderKind.XaiGrok),
        _ => false
    };

    private void RenderCurrentFormEligibility()
    {
        var profile = workingProfiles[editingProvider];
        var viewSettings = BuildSettingsViewForProvider(profile);
        var eligibility = AssistantEvalSuite.CheckModelEligibility(viewSettings, hub.CurrentSettings.EvalReceipts);
        RenderEligibility(viewSettings, eligibility);
    }

    private AssistantSettings BuildSettingsViewForProvider(ProviderProfile profile)
    {
        var list = AllProviders.Select(k => k == profile.ProviderKind ? profile : workingProfiles[k]).ToArray();
        return new AssistantSettings(
            Format: AssistantSettings.FormatId,
            Version: AssistantSettings.CurrentVersion,
            Providers: list,
            ActiveProvider: profile.ProviderKind,
            CouncilRoster: workingRoster.ToArray(),
            CoordinatorProvider: workingCoordinator,
            EvalReceipts: hub.CurrentSettings.EvalReceipts,
            ShowContextualTooltips: hub.CurrentSettings.ShowContextualTooltips)
        {
            LoadedSchemaVersion = hub.CurrentSettings.LoadedSchemaVersion
        };
    }

    private void BindSettings(AssistantSettings settings, ModelEligibilityStatus eligibility, int dailyUsed)
    {
        syncing = true;
        try
        {
            futureVersionReadOnly = settings.FutureVersionReadOnly;
            workingProfiles.Clear();
            foreach (var kind in AllProviders)
            {
                var existing = settings.Providers.FirstOrDefault(p => p.ProviderKind == kind);
                workingProfiles[kind] = existing ?? CreateDefaultDisabledProfile(kind);
            }

            activeProviderForFeatures = settings.ActiveProvider;
            if (!workingProfiles.ContainsKey(editingProvider) ||
                (settings.ActiveProvider is { } act && !workingProfiles[editingProvider].Enabled))
            {
                editingProvider = settings.ActiveProvider ?? AssistantProviderKind.Anthropic;
            }
            if (settings.Providers.Count == 1 && settings.ActiveProvider is { } singleAct)
                editingProvider = singleAct;

            workingRoster = settings.CouncilRoster.Distinct().ToList();
            workingCoordinator = settings.CoordinatorProvider;

            ProviderPicker.SelectedIndex = ProviderToIndex(editingProvider);
            LoadProfileIntoDetailPane(workingProfiles[editingProvider]);
            if (editingProvider == settings.ProviderKind)
                DailyUsageText.Text = AssistantCopy.DailyUsageSummary(dailyUsed, workingProfiles[editingProvider].DailyRequestCap);
        }
        finally
        {
            syncing = false;
        }

        UpdateCredentialChrome();
        UpdateProfileCardsAndCouncilSection();
        ClearEndpointError();

        if (editingProvider == settings.ProviderKind)
            RenderEligibility(settings, eligibility);
        else
            RenderCurrentFormEligibility();
    }

    private static ProviderProfile CreateDefaultDisabledProfile(AssistantProviderKind kind) => kind switch
    {
        AssistantProviderKind.Anthropic => new(kind, false, AssistantSettings.DefaultAnthropicEndpoint, FrontierModelId.DefaultFor(kind)),
        AssistantProviderKind.OpenAiCompatible => new(kind, false, AssistantSettings.DefaultOpenAiEndpoint, FrontierModelId.DefaultFor(kind)),
        AssistantProviderKind.GoogleGemini => new(kind, false, AssistantSettings.DefaultGeminiEndpoint, FrontierModelId.DefaultFor(kind)),
        AssistantProviderKind.XaiGrok => new(kind, false, AssistantSettings.DefaultXaiEndpoint, FrontierModelId.DefaultFor(kind)),
        _ => new(AssistantProviderKind.Anthropic, false, AssistantSettings.DefaultAnthropicEndpoint, AssistantSettings.DefaultModelId)
    };

    private void UpdateProfileCardsAndCouncilSection()
    {
        bool prevSync = syncing;
        syncing = true;
        try
        {
            FutureVersionBanner.IsVisible = futureVersionReadOnly;
            bool editingBusy = hub.IsProviderBusyInCouncil(editingProvider);
            CouncilBusyNoticeBanner.IsVisible = editingBusy;

            ApplyReadOnlyAndBusyLocks(editingBusy);

            UpdateSingleProfileCard(AssistantProviderKind.Anthropic, AnthropicProfileCard, AnthropicEnabledCheck, AnthropicProfileStatusText, SelectAnthropicCardButton);
            UpdateSingleProfileCard(AssistantProviderKind.OpenAiCompatible, OpenAiProfileCard, OpenAiEnabledCheck, OpenAiProfileStatusText, SelectOpenAiCardButton);
            UpdateSingleProfileCard(AssistantProviderKind.GoogleGemini, GeminiProfileCard, GeminiEnabledCheck, GeminiProfileStatusText, SelectGeminiCardButton);
            UpdateSingleProfileCard(AssistantProviderKind.XaiGrok, GrokProfileCard, GrokEnabledCheck, GrokProfileStatusText, SelectGrokCardButton);

            var enabledProviders = AllProviders.Where(k => workingProfiles[k].Enabled).ToList();
            EnableProviderHintText.IsVisible = enabledProviders.Count == 0;

            // Active provider picker shown when >= 2 profiles are enabled so single-provider features have an explicit target.
            ActiveProviderRow.IsVisible = enabledProviders.Count >= 2;
            activeProviderOptions.Clear();
            activeProviderOptions.AddRange(enabledProviders);
            ActiveProviderPicker.ItemsSource = enabledProviders.Select(AssistantCopy.ProviderDisplayName).ToArray();
            if (enabledProviders.Count > 0)
            {
                if (activeProviderForFeatures is null || !enabledProviders.Contains(activeProviderForFeatures.Value))
                    activeProviderForFeatures = enabledProviders[0];
                ActiveProviderPicker.SelectedIndex = enabledProviders.IndexOf(activeProviderForFeatures.Value);
            }
            ActiveProviderPicker.IsEnabled = !futureVersionReadOnly;

            // Custom frontier model unevaluated helper (COPY-1812)
            var currentProfile = workingProfiles[editingProvider];
            bool isCustom = !string.IsNullOrWhiteSpace(currentProfile.FrontierModelId) &&
                !IsCuratedFrontierId(editingProvider, currentProfile.FrontierModelId) &&
                !IsNonFrontierModelId(currentProfile.FrontierModelId);
            bool hasV3 = HasPassingV3Receipt(currentProfile);
            CustomModelNoticeText.IsVisible = isCustom && !hasV3;
            if (CustomModelNoticeText.IsVisible)
                CustomModelNoticeText.Text = AssistantCopy.CustomModelUnevaluatedNotice;

            // Conditional Council section: shown ONLY when >= 2 enabled profiles exist (UX-MRC-6).
            CouncilSection.IsVisible = enabledProviders.Count >= 2;
            if (CouncilSection.IsVisible)
            {
                UpdateCouncilSeatCheck(AssistantProviderKind.Anthropic, CouncilSeatAnthropicCheck, CouncilSeatAnthropicNote);
                UpdateCouncilSeatCheck(AssistantProviderKind.OpenAiCompatible, CouncilSeatOpenAiCheck, CouncilSeatOpenAiNote);
                UpdateCouncilSeatCheck(AssistantProviderKind.GoogleGemini, CouncilSeatGeminiCheck, CouncilSeatGeminiNote);
                UpdateCouncilSeatCheck(AssistantProviderKind.XaiGrok, CouncilSeatGrokCheck, CouncilSeatGrokNote);

                coordinatorOptions.Clear();
                coordinatorOptions.AddRange(workingRoster);
                CoordinatorModelPicker.ItemsSource = coordinatorOptions.Select(AssistantCopy.ProviderDisplayName).ToArray();
                CoordinatorModelPicker.IsEnabled = !futureVersionReadOnly && !hub.IsCouncilRunning && coordinatorOptions.Count >= 2;
                if (coordinatorOptions.Count > 0)
                {
                    if (workingCoordinator is null || !coordinatorOptions.Contains(workingCoordinator.Value))
                        workingCoordinator = coordinatorOptions[0];
                    CoordinatorModelPicker.SelectedIndex = coordinatorOptions.IndexOf(workingCoordinator.Value);
                }
                else
                {
                    workingCoordinator = null;
                    CoordinatorModelPicker.SelectedIndex = -1;
                }

                UpdateCouncilBoundLine();
            }
        }
        finally
        {
            syncing = prevSync;
        }
    }

    private void ApplyReadOnlyAndBusyLocks(bool editingBusy)
    {
        bool locked = futureVersionReadOnly || editingBusy;
        EndpointUrlBox.IsEnabled = !locked;
        FrontierPresetPicker.IsEnabled = !locked;
        ModelIdBox.IsEnabled = !locked;
        OptionalFastModelIdBox.IsEnabled = !locked;
        PerRequestMaxTokensBox.IsEnabled = !locked;
        DailyCapBox.IsEnabled = !locked;
        NoTimeoutCheck.IsEnabled = !locked;
        TimeoutSecondsBox.IsEnabled = !locked && NoTimeoutCheck.IsChecked != true;
        ApiKeyBox.IsEnabled = !locked;
        SaveSettingsButton.IsEnabled = !futureVersionReadOnly && !hub.IsCouncilRunning;
        SetAutomationState(SaveSettingsButton, SaveSettingsButton.IsEnabled ? null : "disabled");
    }

    private void UpdateSingleProfileCard(
        AssistantProviderKind kind,
        Border card,
        CheckBox enabledCheck,
        TextBlock statusText,
        Button selectButton)
    {
        var profile = workingProfiles[kind];
        bool hasKey = hub.Credentials.IsSupported && hub.Credentials.HasKey(kind);
        bool hasV3 = HasPassingV3Receipt(profile);
        bool busy = hub.IsProviderBusyInCouncil(kind);
        int used = hub.GetDailyRequestsUsedUtc(kind);

        enabledCheck.IsChecked = profile.Enabled;
        enabledCheck.IsEnabled = !futureVersionReadOnly && !busy;

        string keyPart = hasKey ? "Key saved" : "No key";
        string evalPart = hasV3 ? "eval v3.0" : "Unevaluated";
        string status = !profile.Enabled
            ? $"Not set up \u00B7 {keyPart}"
            : string.Create(CultureInfo.InvariantCulture, $"{keyPart} \u00B7 {profile.FrontierModelId} \u00B7 {evalPart} \u00B7 {used}/{profile.DailyRequestCap} UTC");
        statusText.Text = status;
        ToolTip.SetTip(statusText, $"{AssistantCopy.ProviderDisplayName(kind)}: {profile.FrontierModelId} ({profile.EndpointUrl})");

        bool selected = kind == editingProvider;
        selectButton.Classes.Set("primary", selected);
        selectButton.Content = selected ? "Editing" : "Edit";
        card.Classes.Set("eval-pass", selected);
    }

    private void UpdateCouncilSeatCheck(AssistantProviderKind kind, CheckBox check, TextBlock note)
    {
        var (eligible, reason) = CheckCouncilSeatEligibility(kind);
        bool busy = hub.IsProviderBusyInCouncil(kind);
        bool canToggle = !futureVersionReadOnly && !busy && eligible;

        if (!eligible && workingRoster.Contains(kind))
            workingRoster.Remove(kind);

        check.IsChecked = workingRoster.Contains(kind);
        check.IsEnabled = canToggle;
        note.Text = reason;
        AutomationProperties.SetHelpText(check, reason);
    }

    private (bool Eligible, string Reason) CheckCouncilSeatEligibility(AssistantProviderKind kind)
    {
        var profile = workingProfiles[kind];
        int used = hub.GetDailyRequestsUsedUtc(kind);
        if (!profile.Enabled)
            return (false, "Provider is disabled. Enable it above to add it to the council.");
        if (!hub.Credentials.IsSupported || !hub.Credentials.HasKey(kind))
            return (false, "No key stored \u2014 save an API key for this provider first.");
        var ep = ByokLlmTransport.ValidateEndpointUri(profile.EndpointUrl);
        if (!ep.IsValid)
            return (false, ep.Message ?? AssistantCopy.EndpointInvalidError);
        if (string.IsNullOrWhiteSpace(profile.FrontierModelId) || IsNonFrontierModelId(profile.FrontierModelId))
            return (false, AssistantCopy.NonFrontierModelRefusal(profile.FrontierModelId));
        if (kind == AssistantProviderKind.GoogleGemini && !FrontierModelId.ValidGeminiSegment(profile.FrontierModelId))
            return (false, AssistantCopy.InvalidGeminiModelIdNotice);
        if (!HasPassingV3Receipt(profile))
            return (false, AssistantCopy.UnevaluatedCouncilReason);
        int minNeed = workingCoordinator == kind ? 8 : 6;
        if (used + minNeed > profile.DailyRequestCap)
            return (false, string.Create(CultureInfo.InvariantCulture,
                $"Daily cap headroom too low ({used}/{profile.DailyRequestCap} used today UTC; needs {minNeed})."));
        return (true, string.Create(CultureInfo.InvariantCulture,
            $"Ready \u00B7 {profile.FrontierModelId} \u00B7 {used}/{profile.DailyRequestCap} today (UTC)"));
    }

    private void UpdateCouncilBoundLine()
    {
        if (workingRoster.Count < 2)
        {
            CouncilBoundText.IsVisible = false;
            return;
        }

        int calls = 3 * workingRoster.Count + 1;
        AssistantProviderKind limiting = workingRoster[0];
        int maxPct = 0;
        foreach (var kind in workingRoster)
        {
            int cap = Math.Max(1, workingProfiles[kind].DailyRequestCap);
            int seatCalls = kind == workingCoordinator ? 4 : 3;
            int pct = (int)Math.Ceiling(100.0 * seatCalls / cap);
            if (pct >= maxPct)
            {
                maxPct = pct;
                limiting = kind;
            }
        }

        CouncilBoundText.Text = AssistantCopy.CouncilBoundLine(calls, maxPct, AssistantCopy.ProviderDisplayName(limiting));
        CouncilBoundText.IsVisible = true;
    }

    private bool HasPassingV3Receipt(ProviderProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.FrontierModelId))
            return false;
        var view = BuildSettingsViewForProvider(profile);
        var v3 = hub.CurrentSettings.EvalReceipts
            .Where(r => r.EvalThresholdsVersion == AssistantEvalSuite.EvalThresholdsVersion)
            .ToArray();
        var status = AssistantEvalSuite.CheckModelEligibility(view, v3, profile.FrontierModelId);
        return status.ProposalsEnabled && status.GuidedEnabled && status.MatchingReceipt is not null;
    }

    private void UpdateCredentialChrome()
    {
        bool supported = hub.Credentials.IsSupported;
        bool hasKey = supported && hub.Credentials.HasKey(editingProvider);
        bool locked = futureVersionReadOnly || hub.IsProviderBusyInCouncil(editingProvider);
        KeyStatusText.Text = !supported
            ? AssistantCopy.CredentialStoreUnsupported
            : hasKey
                ? AssistantCopy.KeySavedNotice
                : AssistantCopy.NoKeyNotice;

        SaveKeyButton.IsEnabled = supported && !locked;
        SetAutomationState(SaveKeyButton, SaveKeyButton.IsEnabled ? null : "disabled");

        RemoveKeyButton.IsEnabled = hasKey && !locked;
        SetAutomationState(RemoveKeyButton, RemoveKeyButton.IsEnabled ? null : "disabled");
    }

    private void RenderEligibility(AssistantSettings settings, ModelEligibilityStatus primaryEligibility)
    {
        bool running = hub.IsEvaluationRunning;
        bool locked = futureVersionReadOnly || hub.IsProviderBusyInCouncil(settings.ProviderKind);
        bool hasFast = !string.IsNullOrWhiteSpace(settings.OptionalFastModelId);
        if (!hasFast)
            inspectFastModel = false;

        RunEvalButton.IsEnabled = !running && !locked;
        RunFastEvalButton.IsVisible = hasFast;
        RunFastEvalButton.IsEnabled = hasFast && !running && !locked;
        CancelEvalButton.IsVisible = running;
        CancelEvalButton.IsEnabled = running;
        EvalBusyBanner.IsVisible = running;

        if (running)
        {
            EvalBusyStatusText.Text = hub.LatestEvalProgress is { } prog
                ? AssistantCopy.FormatLiveEvalProgress(prog)
                : string.IsNullOrWhiteSpace(hub.ActiveEvaluationModelId)
                    ? AssistantCopy.RunningEvaluationStatus
                    : $"Running evaluation on {hub.ActiveEvaluationModelId}\u2026";
        }

        EvalTargetSelectorPanel.IsVisible = hasFast;
        FastEvalStatusText.IsVisible = hasFast;
        ModelEligibilityStatus? fastElig = null;
        if (hasFast)
        {
            string fastId = settings.OptionalFastModelId!.Trim();
            fastElig = AssistantEvalSuite.CheckModelEligibility(settings, settings.EvalReceipts, fastId);
            FastEvalStatusText.Text = AssistantCopy.FormatFastModelStatus(fastId, fastElig);
            InspectPrimaryModelButton.Content = AssistantCopy.InspectPrimaryModelTab(settings.ModelId);
            InspectFastModelButton.Content = AssistantCopy.InspectFastModelTab(fastId);
            InspectPrimaryModelButton.Classes.Set("primary", !inspectFastModel);
            InspectFastModelButton.Classes.Set("primary", inspectFastModel);
        }

        string inspectedModelId = inspectFastModel && hasFast
            ? settings.OptionalFastModelId!.Trim()
            : settings.ModelId;
        ModelEligibilityStatus eligibility = inspectFastModel && hasFast && fastElig is not null
            ? fastElig
            : primaryEligibility;

        bool passedFull = eligibility.ProposalsEnabled && eligibility.GuidedEnabled && eligibility.MatchingReceipt is not null;
        bool v2UpgradeOnly = eligibility.ProposalsEnabled && !eligibility.GuidedEnabled &&
                             !eligibility.HasTransportError && eligibility.FailingItemIds.Count == 0 &&
                             eligibility.MatchingReceipt is not null;
        bool hasTransportErr = !passedFull && !v2UpgradeOnly && eligibility.HasTransportError;
        bool failed = !passedFull && !v2UpgradeOnly && (hasTransportErr || eligibility.FailingItemIds.Count > 0);

        EvalStatusBanner.Classes.Set("eval-pass", passedFull);
        EvalStatusBanner.Classes.Set("eval-fail", failed);

        if (passedFull && eligibility.MatchingReceipt is { } receipt)
        {
            EvalStatusBadgeText.Text = eligibility.StatusLabel;
            EvalStatusDetailText.Text = AssistantCopy.EvalPassedStatus(
                receipt.ModelId, receipt.EvaluatedAtUtc, receipt.EvalThresholdsVersion);
        }
        else if (v2UpgradeOnly && eligibility.MatchingReceipt is { } v2Receipt)
        {
            EvalStatusBadgeText.Text = AssistantCopy.EvalUpgradeNeededBadge;
            EvalStatusDetailText.Text = AssistantCopy.EvalUpgradeNeededDetail(
                v2Receipt.ModelId, v2Receipt.EvaluatedAtUtc);
        }
        else if (hasTransportErr)
        {
            var codes = eligibility.TransportErrorCodes ?? [];
            EvalStatusBadgeText.Text = AssistantCopy.EvalTransportBannerHeading(codes, eligibility.StatusLabel);
            string detail = AssistantCopy.EvalTransportErrorDetail(codes);
            if (codes.Contains("ASSISTANT-TIMEOUT", StringComparer.Ordinal))
                detail = $"{detail} {AssistantCopy.EvalTimeoutRetryHint}";
            string caseSummary = AssistantCopy.FormatFailingCasesSummary(eligibility.FailingCases);
            string combined = string.IsNullOrEmpty(caseSummary)
                ? detail
                : $"{detail} {AssistantCopy.EvalCaseFailureHeading}: {caseSummary}";
            EvalStatusDetailText.Text = eligibility.ProposalsEnabled
                ? $"{combined} {AssistantCopy.EvalV3FailedKeepV2ProposalsNote}"
                : combined;
        }
        else if (failed)
        {
            EvalStatusBadgeText.Text = eligibility.StatusLabel;
            string detail = AssistantCopy.EvalFailedStatus(eligibility.FailingItemIds, eligibility.FailingCases);
            EvalStatusDetailText.Text = eligibility.ProposalsEnabled
                ? $"{detail} {AssistantCopy.EvalV3FailedKeepV2ProposalsNote}"
                : detail;
        }
        else
        {
            EvalStatusBadgeText.Text = eligibility.StatusLabel;
            EvalStatusDetailText.Text = AssistantCopy.UnevaluatedDetail(AssistantEvalSuite.EvalThresholdsVersion);
        }

        AssistantEvalProgress? liveForModel = running &&
            hub.LatestEvalProgress is { } lp &&
            string.Equals(lp.ModelId, inspectedModelId, StringComparison.Ordinal)
                ? lp
                : null;

        var rows = new List<EvalRowItem>();
        var suite = AssistantEvalSuite.GetSuiteDefinition();
        var byId = liveForModel is not null
            ? liveForModel.CompletedItems.Where(i => !i.Reserved).ToDictionary(i => i.ItemId, StringComparer.Ordinal)
            : eligibility.MatchingReceipt?.Items.ToDictionary(i => i.ItemId, StringComparer.Ordinal);
        var sourceCases = liveForModel is not null
            ? liveForModel.CompletedCaseResults
            : (eligibility.MatchingReceipt?.CaseResults ?? []);
        var failingCasesByItem = sourceCases
            .Where(c => !c.Passed)
            .GroupBy(c => c.ItemId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        foreach (var def in suite)
        {
            if (def.Reserved)
            {
                rows.Add(new EvalRowItem(def.ItemId, def.Title, "Not active in v1", AssistantCopy.EvalItemReserved, IsReserved: true, HasRun: false));
            }
            else if (byId is not null && byId.TryGetValue(def.ItemId, out var res))
            {
                failingCasesByItem.TryGetValue(def.ItemId, out var itemFails);
                bool itemTransportErr = itemFails is { Length: > 0 } &&
                    itemFails.Any(c => c.OutcomeKind == AssistantEvalCaseOutcomeKind.TransportError);
                string status = itemTransportErr
                    ? AssistantCopy.EvalItemTransportErrorStatus
                    : res.MetThreshold ? "PASS" : "FAIL";
                string score = string.Create(CultureInfo.InvariantCulture,
                    $"{res.PassedCases}/{res.TotalCases} ({res.PassRate * 100:0.#}% vs >= {res.Threshold * 100:0.#}%)");
                string? diag = itemFails is { Length: > 0 }
                    ? AssistantCopy.FormatFailingCasesSummary(itemFails)
                    : null;
                rows.Add(new EvalRowItem(res.ItemId, def.Title, score, status, IsReserved: false, HasRun: true, DiagnosticText: diag));
            }
            else if (liveForModel is not null)
            {
                string threshold = string.Create(CultureInfo.InvariantCulture, $"threshold >= {def.Threshold * 100:0.#}%");
                bool itemActive = string.Equals(liveForModel.ItemId, def.ItemId, StringComparison.Ordinal) ||
                    liveForModel.CompletedCaseResults.Any(c => string.Equals(c.ItemId, def.ItemId, StringComparison.Ordinal));
                string liveStatus = itemActive ? AssistantCopy.EvalItemRunningStatus : AssistantCopy.EvalItemQueuedStatus;
                rows.Add(new EvalRowItem(def.ItemId, def.Title, threshold, liveStatus, IsReserved: false, HasRun: false));
            }
            else if (v2UpgradeOnly)
            {
                string threshold = string.Create(CultureInfo.InvariantCulture, $"threshold >= {def.Threshold * 100:0.#}%");
                rows.Add(new EvalRowItem(def.ItemId, def.Title, threshold, AssistantCopy.EvalItemNeedsV3Status, IsReserved: false, HasRun: false));
            }
            else
            {
                string threshold = string.Create(CultureInfo.InvariantCulture, $"threshold >= {def.Threshold * 100:0.#}%");
                rows.Add(new EvalRowItem(def.ItemId, def.Title, threshold, "Not run", IsReserved: false, HasRun: false));
            }
        }
        EvalItemsList.ItemsSource = rows;
    }

    private void RenderAudit(IReadOnlyList<AssistantAuditEntry> entries)
    {
        CostPerTaskText.Text = AssistantService.CostPerTask(entries, hub.CurrentSettings).Describe();
        AuditEmptyText.IsVisible = entries.Count == 0;
        AuditEntriesList.ItemsSource = entries
            .Reverse()
            .Select(e =>
            {
                string hash12 = e.PayloadSha256.Length >= 12 ? e.PayloadSha256[..12] : e.PayloadSha256;
                string usage = e.UsageInputTokens is { } || e.UsageOutputTokens is { }
                    ? string.Create(CultureInfo.InvariantCulture, $"in={e.UsageInputTokens?.ToString(CultureInfo.InvariantCulture) ?? AssistantCopy.NotRecorded} out={e.UsageOutputTokens?.ToString(CultureInfo.InvariantCulture) ?? AssistantCopy.NotRecorded}")
                    : AssistantCopy.NotRecorded;
                string dur = e.DurationMs is { } ms
                    ? string.Create(CultureInfo.InvariantCulture, $"{ms} ms")
                    : AssistantCopy.NotRecorded;
                string header = string.Create(CultureInfo.InvariantCulture, $"{e.TimestampUtc:yyyy-MM-dd HH:mm:ss}Z \u00B7 {e.Area} \u00B7 {e.ModelId}");
                string metrics = $"sha={hash12} \u00B7 {usage} \u00B7 {dur}";
                string outcome = $"{e.ConsentAction}/{e.Verdict}";
                string summary = $"{header} \u00B7 {metrics} \u00B7 {outcome}";
                return new AuditRowItem(header, metrics, outcome, summary);
            })
            .ToArray();
    }

    private bool TryBuildCandidateSettings(
        out AssistantSettings? settings,
        out string? errorCode,
        out string? error,
        AssistantProviderKind? forceActiveProvider = null)
    {
        settings = null;
        errorCode = null;
        error = null;

        // Validate detail pane numeric inputs first
        if (!int.TryParse(PerRequestMaxTokensBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxTokens) ||
            maxTokens < AssistantSettings.MinPerRequestMaxTokens || maxTokens > AssistantSettings.MaxPerRequestMaxTokens)
        {
            errorCode = "ASSISTANT-CAP-INVALID";
            error = string.Create(CultureInfo.InvariantCulture,
                $"Max output tokens must be between {AssistantSettings.MinPerRequestMaxTokens} and {AssistantSettings.MaxPerRequestMaxTokens}.");
            return false;
        }

        if (!int.TryParse(DailyCapBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dailyCap) ||
            dailyCap < AssistantSettings.MinDailyRequestCap || dailyCap > AssistantSettings.MaxDailyRequestCap)
        {
            errorCode = "ASSISTANT-CAP-INVALID";
            error = "Daily UTC request cap must be between 1 and 500.";
            return false;
        }

        if (NoTimeoutCheck.IsChecked != true &&
            (!int.TryParse(TimeoutSecondsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int timeoutSec) ||
             (timeoutSec != AssistantSettings.NoTimeoutSeconds &&
              (timeoutSec < AssistantSettings.MinTimeoutSeconds || timeoutSec > AssistantSettings.MaxTimeoutSeconds))))
        {
            errorCode = "ASSISTANT-TIMEOUT-INVALID";
            error = string.Create(CultureInfo.InvariantCulture,
                $"Timeout must be 0 (no time limit) or between {AssistantSettings.MinTimeoutSeconds} and {AssistantSettings.MaxTimeoutSeconds} seconds.");
            return false;
        }

        FlushDetailPaneToWorkingProfile();

        // Validate the edited profile and every enabled profile
        var profilesToPersist = new List<ProviderProfile>();
        foreach (var kind in AllProviders)
        {
            var profile = workingProfiles[kind];
            bool mustValidate = kind == editingProvider || profile.Enabled || hub.CurrentSettings.Providers.Any(p => p.ProviderKind == kind);
            if (!mustValidate)
                continue;

            var endpointCheck = ByokLlmTransport.ValidateEndpointUri(profile.EndpointUrl);
            if (!endpointCheck.IsValid)
            {
                errorCode = endpointCheck.ErrorCode ?? "ASSISTANT-ENDPOINT";
                error = endpointCheck.Message ?? AssistantCopy.EndpointInvalidError;
                return false;
            }

            if (string.IsNullOrWhiteSpace(profile.FrontierModelId))
            {
                errorCode = "ASSISTANT-MODEL-REQUIRED";
                error = "Model identifier is required.";
                return false;
            }

            if (ContainsSecretValue(profile.FrontierModelId))
            {
                errorCode = "ASSISTANT-SECRET-FORBIDDEN";
                error = AssistantCopy.FastModelSecretError;
                return false;
            }

            if (IsNonFrontierModelId(profile.FrontierModelId))
            {
                errorCode = FrontierModelId.Refusal;
                error = AssistantCopy.NonFrontierModelRefusal(profile.FrontierModelId);
                return false;
            }

            if (kind == AssistantProviderKind.GoogleGemini && !FrontierModelId.ValidGeminiSegment(profile.FrontierModelId))
            {
                errorCode = "ASSISTANT-MODEL-ID-INVALID";
                error = AssistantCopy.InvalidGeminiModelIdNotice;
                return false;
            }

            if (profile.OptionalFastModelId is { } fastId)
            {
                if (fastId.Length > 256 || fastId.Any(char.IsControl))
                {
                    errorCode = "ASSISTANT-MODEL-ID-INVALID";
                    error = "Optional fast model identifier must be <= 256 characters with no control characters.";
                    return false;
                }
                if (ContainsSecretValue(fastId))
                {
                    errorCode = "ASSISTANT-SECRET-FORBIDDEN";
                    error = AssistantCopy.FastModelSecretError;
                    return false;
                }
            }

            if (profile.Enabled || hub.CurrentSettings.Providers.Any(p => p.ProviderKind == kind))
                profilesToPersist.Add(profile);
        }

        var enabledKinds = profilesToPersist.Where(p => p.Enabled).Select(p => p.ProviderKind).ToHashSet();
        AssistantProviderKind? resolvedActive = forceActiveProvider is { } forced && enabledKinds.Contains(forced)
            ? forced
            : activeProviderForFeatures is { } chosen && enabledKinds.Contains(chosen)
                ? chosen
                : enabledKinds.Count > 0 ? enabledKinds.First() : null;

        var roster = workingRoster.Where(enabledKinds.Contains).Distinct().ToArray();
        if (roster.Length == 1)
        {
            errorCode = "WING-COUNCIL-ROSTER-INVALID";
            error = AssistantCopy.CouncilRosterCountError;
            return false;
        }

        AssistantProviderKind? coordinator = roster.Length >= 2
            ? (workingCoordinator is { } coord && roster.Contains(coord) ? coord : roster[0])
            : null;

        settings = new AssistantSettings(
            Format: AssistantSettings.FormatId,
            Version: AssistantSettings.CurrentVersion,
            Providers: profilesToPersist,
            ActiveProvider: resolvedActive,
            CouncilRoster: roster,
            CoordinatorProvider: coordinator,
            EvalReceipts: hub.CurrentSettings.EvalReceipts,
            ShowContextualTooltips: hub.CurrentSettings.ShowContextualTooltips);
        return true;
    }

    private bool IsNonFrontierModelId(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId)) return true;
        if (FastModelNamePattern.IsMatch(modelId)) return true;
        return workingProfiles.Values.Any(p =>
            !string.IsNullOrWhiteSpace(p.OptionalFastModelId) &&
            string.Equals(p.OptionalFastModelId.Trim(), modelId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string? NormalizeOptionalModelId(string? raw)
    {
        string trimmed = (raw ?? "").Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static bool ContainsSecretValue(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        PromptRedactor.ScrubSecrets(value, RedactionContext.Empty).SecretsRedacted > 0;

    private static int ProviderToIndex(AssistantProviderKind kind) => kind switch
    {
        AssistantProviderKind.Anthropic => 0,
        AssistantProviderKind.OpenAiCompatible => 1,
        AssistantProviderKind.GoogleGemini => 2,
        AssistantProviderKind.XaiGrok => 3,
        _ => 0
    };

    private AssistantProviderKind SelectedProvider() => ProviderPicker.SelectedIndex switch
    {
        1 => AssistantProviderKind.OpenAiCompatible,
        2 => AssistantProviderKind.GoogleGemini,
        3 => AssistantProviderKind.XaiGrok,
        _ => AssistantProviderKind.Anthropic
    };

    private void ShowEndpointError(string message)
    {
        EndpointErrorText.Text = message;
        EndpointErrorText.IsVisible = true;
        SetAutomationState(EndpointUrlBox, "invalid");
    }

    private void ClearEndpointError()
    {
        EndpointErrorText.Text = "";
        EndpointErrorText.IsVisible = false;
        SetAutomationState(EndpointUrlBox, null);
    }

    private void ShowEndpointOrSettingsError(string message)
    {
        ShowEndpointError(message);
        SettingsFeedbackText.Text = message;
        SettingsFeedbackText.IsVisible = true;
    }

    private void ShowEvalFeedback(string message, bool isError)
    {
        SettingsFeedbackText.Text = message;
        SettingsFeedbackText.IsVisible = true;
        EvalFeedbackText.Text = message;
        EvalFeedbackText.IsVisible = true;
        if (this.TryFindResource(isError ? "DangerBrush" : "InkBrush", ActualThemeVariant, out var brush) &&
            brush is Avalonia.Media.IBrush resolved)
        {
            EvalFeedbackText.Foreground = resolved;
        }
    }

    private void ClearEvalFeedback()
    {
        EvalFeedbackText.Text = "";
        EvalFeedbackText.IsVisible = false;
    }

    private static void SetAutomationState(Control control, string? status)
    {
        AutomationProperties.SetItemStatus(control, status ?? "");
        control.Classes.Set("disabled", string.Equals(status, "disabled", StringComparison.Ordinal));
        control.Classes.Set("invalid", string.Equals(status, "invalid", StringComparison.Ordinal));
    }
}
