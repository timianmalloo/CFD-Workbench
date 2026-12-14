using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// DialogChrome-conformant BYOK Assistant Settings modal (docs/design/byok-assistants.md §4.1, C4, Wave 12B R2-10/R2-11).
/// Opened from ActivityRail Settings button, CommandTable <c>view.settings</c> (<c>Modal: true</c>),
/// and every area's "Configure key" action. Password-masked OS credential store Save/Remove takes effect
/// immediately without restart; model/provider/endpoint edits immediately enforce <c>AI-06</c>.
/// </summary>
public partial class AssistantSettingsDialog : Window
{
    private const double TwoColumnBreakpointDip = 980.0;
    private const double LargeScaleFontThreshold = 22.0;

    private readonly AssistantRuntimeHub hub;
    private bool syncing;
    private bool inspectFastModel;
    private bool hubSubscribed;
    private bool initialBoundsApplied;
    private bool? isTwoColumnMode;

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
            AssistantCopy.ProviderOpenAiCompatible
        };

        SaveKeyButton.Click += (_, _) => HandleSaveKey();
        RemoveKeyButton.Click += (_, _) => HandleRemoveKey();
        SaveSettingsButton.Click += async (_, _) => await SaveSettingsNowAsync();
        RunEvalButton.Click += async (_, _) => await RunEvaluationNowAsync();
        RunFastEvalButton.Click += async (_, _) => await RunFastEvaluationNowAsync();
        CancelEvalButton.Click += (_, _) => CancelEvaluation();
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

        ProviderPicker.SelectionChanged += (_, _) => OnProviderChanged();
        EndpointUrlBox.TextChanged += (_, _) => OnModelOrEndpointEdited();
        ModelIdBox.TextChanged += (_, _) => OnModelOrEndpointEdited();
        OptionalFastModelIdBox.TextChanged += (_, _) => OnModelOrEndpointEdited();

        SubscribeHub();
        SizeChanged += (_, _) => UpdateResponsiveColumns();
        Opened += (_, _) =>
        {
            SubscribeHub();
            if (!initialBoundsApplied)
            {
                initialBoundsApplied = true;
                ApplyInitialBounds(Owner as Window);
            }
            UpdateResponsiveColumns();
            _ = RefreshFromStoreAsync();
        };
        Closed += (_, _) => UnsubscribeHub();

        BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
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

    private void OnHubEvalProgressChanged(AssistantEvalProgress? progress)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (!hubSubscribed) return;
            if (progress is null)
            {
                var audit = await hub.ReadAuditEntriesAsync(50);
                if (!hubSubscribed) return;
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                RenderAudit(audit);
                if (!string.IsNullOrWhiteSpace(hub.LastEvalSaveError))
                    ShowEvalFeedback(hub.LastEvalSaveError, isError: true);
                else if (!string.IsNullOrWhiteSpace(hub.LastEvalOutcomeNotice))
                    ShowEvalFeedback(hub.LastEvalOutcomeNotice, isError: false);
            }
            else
            {
                RenderEligibility(hub.CurrentSettings, hub.Eligibility);
            }
        });
    }

    private void OnHubStateChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!hubSubscribed) return;
            UpdateCredentialChrome();
            DailyUsageText.Text = AssistantCopy.DailyUsageSummary(hub.DailyRequestsUsedUtc, hub.CurrentSettings.DailyRequestCap);
        });
    }

    /// <summary>
    /// Live by default: only a live run asks the model and can enable proposals. False runs the offline validator self-test
    /// (fixtures only, never enables proposals; EVAL-GATE-SCORES-OWN-FIXTURES).
    /// </summary>
    public bool UseLiveWireEval { get; set; } = true;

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
        if (!TryBuildCandidateSettings(out var candidate, out string? error))
        {
            ShowEndpointOrSettingsError(error ?? AssistantCopy.EndpointInvalidError);
            return new AssistantSettingsSaveResult(false, "rejected", "ASSISTANT-UI-VALIDATION", error);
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
        if (hub.IsEvaluationRunning)
            return await (hub.ActiveEvaluationTask ?? Task.FromResult<AssistantEvalRunResult?>(null));

        string? normalizedFast = NormalizeOptionalModelId(OptionalFastModelIdBox.Text);
        inspectFastModel = !string.IsNullOrWhiteSpace(targetModelId) &&
            string.Equals(targetModelId.Trim(), normalizedFast, StringComparison.Ordinal);
        ClearEvalFeedback();

        try
        {
            if (TryBuildCandidateSettings(out var candidate, out _))
            {
                var saveBeforeRun = await hub.SaveSettingsAsync(candidate!, ct);
                if (!saveBeforeRun.Succeeded)
                {
                    ShowEvalFeedback(saveBeforeRun.Message ?? "Failed to save settings before evaluation.", isError: true);
                }
            }

            if (UseLiveWireEval && !hub.HasApiKey)
            {
                ShowEvalFeedback(AssistantCopy.LiveEvaluationNeedsKeyNotice, isError: true);
                return null;
            }

            string displayModel = string.IsNullOrWhiteSpace(targetModelId)
                ? hub.CurrentSettings.ModelId
                : targetModelId.Trim();
            RunEvalButton.IsEnabled = false;
            RunFastEvalButton.IsEnabled = false;
            CancelEvalButton.IsVisible = true;
            CancelEvalButton.IsEnabled = true;
            EvalBusyBanner.IsVisible = true;
            EvalBusyStatusText.Text = string.IsNullOrWhiteSpace(targetModelId)
                ? AssistantCopy.RunningEvaluationStatus
                : $"Running evaluation on {displayModel}…";

            var res = await hub.StartOrJoinEvaluationAsync(liveWire: UseLiveWireEval, targetModelId: targetModelId, ct: ct);
            if (!hubSubscribed)
                return res;

            if (res is null)
            {
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
                ShowEvalFeedback(hub.LastEvalOutcomeNotice ?? AssistantCopy.EvaluationCancelledNotice, isError: false);
                return null;
            }

            var audit = await hub.ReadAuditEntriesAsync(50, ct);
            BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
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
                ShowEvalFeedback(AssistantCopy.EvaluationCancelledNotice, isError: false);
            }
            return null;
        }
        catch (Exception ex)
        {
            if (hubSubscribed)
            {
                BindSettings(hub.CurrentSettings, hub.Eligibility, hub.DailyRequestsUsedUtc);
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
                RunEvalButton.IsEnabled = true;
                RunFastEvalButton.IsEnabled = !string.IsNullOrWhiteSpace(OptionalFastModelIdBox.Text);
            }
        }
    }

    private void HandleSaveKey()
    {
        var provider = SelectedProvider();
        string raw = ApiKeyBox.Text ?? "";
        var res = hub.SaveKey(provider, raw);
        ApiKeyBox.Text = "";
        if (res.Succeeded)
        {
            KeyFeedbackText.Text = AssistantCopy.KeySavedNotice;
            KeyFeedbackText.IsVisible = true;
        }
        else
        {
            KeyFeedbackText.Text = res.Message ?? AssistantCopy.KeyEmptyError;
            KeyFeedbackText.IsVisible = true;
        }
        UpdateCredentialChrome();
    }

    private void HandleRemoveKey()
    {
        var provider = SelectedProvider();
        var res = hub.RemoveKey(provider);
        ApiKeyBox.Text = "";
        KeyFeedbackText.Text = res.Succeeded
            ? AssistantCopy.KeyRemovedReceipt
            : (res.Message ?? AssistantCopy.CredentialStoreUnsupported);
        KeyFeedbackText.IsVisible = true;
        UpdateCredentialChrome();
    }

    private void OnProviderChanged()
    {
        if (syncing) return;
        var provider = SelectedProvider();
        string currentEndpoint = (EndpointUrlBox.Text ?? "").Trim();
        if (provider == AssistantProviderKind.Anthropic &&
            string.Equals(currentEndpoint, AssistantSettings.DefaultOpenAiEndpoint, StringComparison.OrdinalIgnoreCase))
        {
            EndpointUrlBox.Text = AssistantSettings.DefaultAnthropicEndpoint;
        }
        else if (provider == AssistantProviderKind.OpenAiCompatible &&
                 string.Equals(currentEndpoint, AssistantSettings.DefaultAnthropicEndpoint, StringComparison.OrdinalIgnoreCase))
        {
            EndpointUrlBox.Text = AssistantSettings.DefaultOpenAiEndpoint;
        }
        UpdateCredentialChrome();
        OnModelOrEndpointEdited();
    }

    private void OnModelOrEndpointEdited()
    {
        if (syncing) return;

        string endpoint = (EndpointUrlBox.Text ?? "").Trim();
        var check = ByokLlmTransport.ValidateEndpointUri(endpoint);
        if (!check.IsValid)
        {
            ShowEndpointError(check.Message ?? AssistantCopy.EndpointInvalidError);
        }
        else
        {
            ClearEndpointError();
        }

        // AI-06: immediately evaluate eligibility for the edited provider/endpoint/model so any model change
        // immediately shows "Unevaluated on this model" before even closing Settings.
        RenderCurrentFormEligibility();
    }

    private void RenderCurrentFormEligibility()
    {
        string endpoint = (EndpointUrlBox.Text ?? "").Trim();
        string? fastModelId = NormalizeOptionalModelId(OptionalFastModelIdBox.Text);
        var candidate = hub.CurrentSettings with
        {
            ProviderKind = SelectedProvider(),
            EndpointUrl = endpoint,
            ModelId = (ModelIdBox.Text ?? "").Trim(),
            OptionalFastModelId = fastModelId
        };
        var eligibility = AssistantEvalSuite.CheckModelEligibility(candidate, hub.CurrentSettings.EvalReceipts);
        RenderEligibility(candidate, eligibility);
    }

    private void BindSettings(AssistantSettings settings, ModelEligibilityStatus eligibility, int dailyUsed)
    {
        syncing = true;
        try
        {
            ProviderPicker.SelectedIndex = settings.ProviderKind == AssistantProviderKind.OpenAiCompatible ? 1 : 0;
            EndpointUrlBox.Text = settings.EndpointUrl;
            ModelIdBox.Text = settings.ModelId;
            OptionalFastModelIdBox.Text = settings.OptionalFastModelId ?? "";
            PerRequestMaxTokensBox.Text = settings.PerRequestMaxTokens.ToString(CultureInfo.InvariantCulture);
            DailyCapBox.Text = settings.DailyRequestCap.ToString(CultureInfo.InvariantCulture);
            TimeoutSecondsBox.Text = settings.TimeoutSeconds.ToString(CultureInfo.InvariantCulture);
            DailyUsageText.Text = AssistantCopy.DailyUsageSummary(dailyUsed, settings.DailyRequestCap);
        }
        finally
        {
            syncing = false;
        }

        UpdateCredentialChrome();
        ClearEndpointError();
        RenderEligibility(settings, eligibility);
    }

    private void UpdateCredentialChrome()
    {
        bool supported = hub.Credentials.IsSupported;
        bool hasKey = supported && hub.Credentials.HasKey(SelectedProvider());
        KeyStatusText.Text = !supported
            ? AssistantCopy.CredentialStoreUnsupported
            : hasKey
                ? AssistantCopy.KeySavedNotice
                : AssistantCopy.NoKeyNotice;

        SaveKeyButton.IsEnabled = supported;
        SetAutomationState(SaveKeyButton, supported ? null : "disabled");

        RemoveKeyButton.IsEnabled = hasKey;
        SetAutomationState(RemoveKeyButton, hasKey ? null : "disabled");
    }

    private void RenderEligibility(AssistantSettings settings, ModelEligibilityStatus primaryEligibility)
    {
        bool running = hub.IsEvaluationRunning;
        bool hasFast = !string.IsNullOrWhiteSpace(settings.OptionalFastModelId);
        if (!hasFast)
            inspectFastModel = false;

        RunEvalButton.IsEnabled = !running;
        RunFastEvalButton.IsVisible = hasFast;
        RunFastEvalButton.IsEnabled = hasFast && !running;
        CancelEvalButton.IsVisible = running;
        CancelEvalButton.IsEnabled = running;
        EvalBusyBanner.IsVisible = running;

        if (running)
        {
            EvalBusyStatusText.Text = hub.LatestEvalProgress is { } prog
                ? AssistantCopy.FormatLiveEvalProgress(prog)
                : string.IsNullOrWhiteSpace(hub.ActiveEvaluationModelId)
                    ? AssistantCopy.RunningEvaluationStatus
                    : $"Running evaluation on {hub.ActiveEvaluationModelId}…";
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
            EvalStatusBadgeText.Text = eligibility.StatusLabel;
            var codes = eligibility.TransportErrorCodes ?? [];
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
        // FR-043 part 1: the measured tokens per request on the selected model, from the same audit rows (never a modelled number).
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
                string header = string.Create(CultureInfo.InvariantCulture, $"{e.TimestampUtc:yyyy-MM-dd HH:mm:ss}Z · {e.Area} · {e.ModelId}");
                string metrics = $"sha={hash12} · {usage} · {dur}";
                string outcome = $"{e.ConsentAction}/{e.Verdict}";
                string summary = $"{header} · {metrics} · {outcome}";
                return new AuditRowItem(header, metrics, outcome, summary);
            })
            .ToArray();
    }

    private bool TryBuildCandidateSettings(out AssistantSettings? settings, out string? error)
    {
        settings = null;
        string endpoint = (EndpointUrlBox.Text ?? "").Trim();
        var endpointCheck = ByokLlmTransport.ValidateEndpointUri(endpoint);
        if (!endpointCheck.IsValid)
        {
            error = endpointCheck.Message ?? AssistantCopy.EndpointInvalidError;
            return false;
        }

        string modelId = (ModelIdBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(modelId))
        {
            error = "Model identifier is required.";
            return false;
        }
        if (ContainsSecretValue(modelId))
        {
            error = AssistantCopy.FastModelSecretError;
            return false;
        }

        string? fastModelId = NormalizeOptionalModelId(OptionalFastModelIdBox.Text);
        if (fastModelId is not null)
        {
            if (fastModelId.Length > 256 || fastModelId.Any(char.IsControl))
            {
                error = "Optional fast model identifier must be <= 256 characters with no control characters.";
                return false;
            }
            if (ContainsSecretValue(fastModelId))
            {
                error = AssistantCopy.FastModelSecretError;
                return false;
            }
        }

        if (!int.TryParse(PerRequestMaxTokensBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxTokens) ||
            maxTokens < AssistantSettings.MinPerRequestMaxTokens || maxTokens > AssistantSettings.MaxPerRequestMaxTokens)
        {
            error = "Max output tokens must be between 128 and 16384.";
            return false;
        }

        if (!int.TryParse(DailyCapBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dailyCap) ||
            dailyCap < AssistantSettings.MinDailyRequestCap || dailyCap > AssistantSettings.MaxDailyRequestCap)
        {
            error = "Daily UTC request cap must be between 1 and 500.";
            return false;
        }

        if (!int.TryParse(TimeoutSecondsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int timeoutSec) ||
            timeoutSec < AssistantSettings.MinTimeoutSeconds || timeoutSec > AssistantSettings.MaxTimeoutSeconds)
        {
            error = "Timeout must be between 5 and 120 seconds.";
            return false;
        }

        settings = hub.CurrentSettings with
        {
            ProviderKind = SelectedProvider(),
            EndpointUrl = endpoint,
            ModelId = modelId,
            OptionalFastModelId = fastModelId,
            PerRequestMaxTokens = maxTokens,
            DailyRequestCap = dailyCap,
            TimeoutSeconds = timeoutSec
        };
        error = null;
        return true;
    }

    private static string? NormalizeOptionalModelId(string? raw)
    {
        string trimmed = (raw ?? "").Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static bool ContainsSecretValue(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        PromptRedactor.ScrubSecrets(value, RedactionContext.Empty).SecretsRedacted > 0;

    private AssistantProviderKind SelectedProvider() =>
        ProviderPicker.SelectedIndex == 1 ? AssistantProviderKind.OpenAiCompatible : AssistantProviderKind.Anthropic;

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
