using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Setup;

/// <summary>
/// Code-behind for <see cref="SetupWorkspaceView"/>. Renders all six Area 1 hard states cleanly across
/// Light, Dark, and High Contrast themes with strict event-subscriber lifetime hygiene.
/// </summary>
public partial class SetupWorkspaceView : UserControl
{
    private sealed record PickerOption(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private static readonly PickerOption[] PurposeOptions =
    [
        new("wingfoil-race", "Wingfoil race"),
        new("wingfoil-freeride", "Wingfoil freeride"),
        new("surf", "Surf foil"),
        new("wakefoil", "Wakefoil (uses Surf preset · Flagged)"),
        new("pump", "Pump / dock-start"),
        new("downwind", "Downwind SUP"),
        new("parawing", "Parawing"),
        new("windfoil-race", "Windfoil race (iQFOiL)"),
        new("windfoil-freeride", "Windfoil freeride (open class)"),
        new("kitefoil", "Kitefoil race"),
        new("efoil", "E-foil")
    ];

    private static readonly PickerOption[] ClassRuleOptions =
        ClassRules.Presets.Select(p => new PickerOption(p.Id, p.Name)).ToArray();

    private static readonly PickerOption[] WaterOptions =
    [
        new("salt", "Salt"),
        new("fresh", "Fresh")
    ];

    private SetupController? bound;
    private Assistant.AssistantRuntimeHub? assistantHub;
    private WorkbenchController? workbenchController;
    private Action? onOpenInCad;
    private Units displayUnits = Units.Metric;
    private UnitPreferences unitPreferences = UnitPreferences.RiderDefault(Units.Metric);
    private bool syncing;

    public event Action? ConfigureKeyRequested;

    public SetupWorkspaceView()
    {
        InitializeComponent();

        PurposePicker.ItemsSource = PurposeOptions;
        ClassRulePicker.ItemsSource = ClassRuleOptions;
        WaterKindPicker.ItemsSource = WaterOptions;

        SubTabBriefButton.Click += (_, _) => bound?.SetSubTab("brief");
        SubTabGoalButton.Click += (_, _) => bound?.SetSubTab("goal");
        SubTabChecksButton.Click += (_, _) => bound?.SetSubTab("checks");
        SetupOpenStudioButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio();
        SetupEvaluateAnalysisButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Analysis);
        OpenInCadButton.Click += (_, _) => onOpenInCad?.Invoke();
        SetupUnitsToggleButton.Click += (_, _) => ToggleDisplayUnits();

        WireExplainButtons();

        PurposePicker.SelectionChanged += (_, _) =>
        {
            if (syncing || bound is null) return;
            if (PurposePicker.SelectedItem is PickerOption opt) bound.SelectPurpose(opt.Id);
        };
        ClassRulePicker.SelectionChanged += (_, _) =>
        {
            if (syncing || bound is null) return;
            if (ClassRulePicker.SelectedItem is PickerOption opt) bound.SelectClassRule(opt.Id);
        };
        WaterKindPicker.SelectionChanged += (_, _) =>
        {
            if (syncing || bound is null) return;
            if (WaterKindPicker.SelectedItem is PickerOption opt)
            {
                bound.IsSaltWater = opt.Id == "salt";
                bound.RecomputePreview();
            }
        };

        WireNumeric(MaxSpanBox, v => bound!.MaxSpanMeters = v);
        WireNumeric(WeightSpanBox, v => bound!.WeightSpan = v);
        WireNumeric(MaxChordBox, v => (bound!.MaxChordMm, bound.RootChordIsTarget) = (v, false));
        WireNumeric(WeightChordBox, v => bound!.WeightChord = v);
        WireNumeric(TargetAreaBox, v => bound!.TargetAreaCm2 = v);
        WireNumeric(WeightAreaBox, v => bound!.WeightArea = v);
        WireNumeric(TargetArBox, v => bound!.TargetAspectRatio = v);
        WireNumeric(WeightArBox, v => bound!.WeightAspectRatio = v);
        WireNumeric(TaperBox, v => bound!.Taper = v);
        WireNumeric(ThicknessBox, v => bound!.RootThicknessPercent = v);
        WireNumeric(RiderMassBox, v => bound!.RiderMassKg = v);
        WireNumeric(MastLengthBox, v => bound!.MastLengthCm = v);
        WireNumeric(WaterTempBox, v => bound!.WaterTemperatureC = v);
        WireNumeric(HRefBox, v => bound!.HRefMeters = v);

        FlaggedAckCheckBox.IsCheckedChanged += (_, _) =>
        {
            if (syncing || bound is null) return;
            bound.SetFlaggedAcknowledged(FlaggedAckCheckBox.IsChecked == true);
        };

        SeedButton.Click += (_, _) =>
        {
            var outcome = bound?.SeedDesign();
            if (outcome is not null)
            {
                ResolveWorkbenchController()?.RecordAudit(
                    area: "setup",
                    action: outcome.IsReseed ? "setup.reseed" : "setup.seed",
                    outcome: "ok",
                    summary: $"Seeded {bound?.SelectedPresetName ?? "foil"} as r{outcome.RevisionOrdinal}.",
                    persistInProjectSession: false);
            }
        };
        ResetPresetButton.Click += (_, _) => { if (bound is not null) bound.SelectPurpose(bound.Purpose); };
        LanguageConfigureKeyButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        LanguageSubmitButton.Click += async (_, _) => await HandleLanguageSubmitAsync();

        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    public void Bind(SetupController? controller, Action? openInCad = null, Assistant.AssistantRuntimeHub? hub = null)
    {
        onOpenInCad = openInCad ?? onOpenInCad;
        assistantHub = hub ?? assistantHub;
        if (ReferenceEquals(bound, controller))
        {
            bound?.SyncInputsFromLiveAcceptedIfChanged(notify: false);
            Refresh();
            return;
        }
        if (bound is not null) bound.Changed -= OnControllerChanged;
        bound = controller;
        if (bound is not null)
        {
            bound.Changed += OnControllerChanged;
            bound.SyncInputsFromLiveAcceptedIfChanged(notify: false);
        }
        Refresh();
    }

    public void RefreshAssistantStatus(Assistant.AssistantRuntimeHub? hub)
    {
        assistantHub = hub ?? assistantHub;
        if (assistantHub is not null)
            bound?.SetApiKeyAvailable(assistantHub.HasApiKey);
        Refresh();
    }

    public void SetDisplayUnits(Units units)
    {
        var resolved = ResolveWorkbenchController()?.UnitPreferences ?? unitPreferences.WithSystem(units);
        if (displayUnits == resolved.System && unitPreferences == resolved) return;
        displayUnits = resolved.System;
        unitPreferences = resolved;
        Refresh();
    }

    public void SetUnitPreferences(UnitPreferences prefs)
    {
        if (unitPreferences == prefs && displayUnits == prefs.System) return;
        unitPreferences = prefs;
        displayUnits = prefs.System;
        Refresh();
    }

    private WorkbenchController? ResolveWorkbenchController() =>
        workbenchController ?? this.FindAncestorOfType<ShellHost>()?.Controller;

    private UnitPreferences EffectiveUnitPreferences() =>
        ResolveWorkbenchController()?.UnitPreferences ?? unitPreferences;

    private void ToggleDisplayUnits()
    {
        if (ResolveWorkbenchController() is { } ctrl)
        {
            ctrl.AnalysisUnits = ctrl.AnalysisUnits == Units.Metric ? Units.Imperial : Units.Metric;
            SetUnitPreferences(ctrl.UnitPreferences);
            return;
        }
        SetUnitPreferences(unitPreferences.WithSystem(unitPreferences.System == Units.Metric ? Units.Imperial : Units.Metric));
    }

    private static string FormatUnitsToggleLabel(UnitPreferences prefs)
    {
        string sys = prefs.System == Units.Imperial ? "Imperial" : "Metric";
        return $"{sys} ({Labels.ForceUnit(prefs)}, {Labels.SpeedUnit(prefs)})";
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        var hostCtrl = this.FindAncestorOfType<ShellHost>()?.Controller;
        if (hostCtrl is not null && !ReferenceEquals(workbenchController, hostCtrl))
        {
            if (workbenchController is not null)
                workbenchController.UnitsChanged -= OnWorkbenchUnitsChanged;
            workbenchController = hostCtrl;
            workbenchController.UnitsChanged += OnWorkbenchUnitsChanged;
            SetUnitPreferences(workbenchController.UnitPreferences);
        }
    }

    private void OnWorkbenchUnitsChanged()
    {
        if (workbenchController is null) return;
        var next = workbenchController.UnitPreferences;
        if (Dispatcher.UIThread.CheckAccess()) SetUnitPreferences(next);
        else Dispatcher.UIThread.Post(() => SetUnitPreferences(next));
    }

    private async Task HandleLanguageSubmitAsync()
    {
        if (bound is null || assistantHub is null) return;
        string prompt = (LanguagePromptBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(prompt)) return;

        var valInput = new CfdWorkbench.Core.Assistant.AssistantValidationInput(
            CfdWorkbench.Core.Assistant.AssistantArea.Setup,
            CfdWorkbench.Core.Assistant.AssistantProposalKind.SetupSeed);
        var preview = await assistantHub.PreparePreviewAsync(new CfdWorkbench.Analysis.Assistant.AssistantPreviewRequest(
            CfdWorkbench.Core.Assistant.AssistantArea.Setup,
            CfdWorkbench.Core.Assistant.AssistantProposalKind.SetupSeed,
            "Seed the setup from the user's description, tagging each field Stated, Inferred or Defaulted.",
            prompt,
            ValidationContext: valInput));
        if (!preview.Allowed || preview.Prepared is null)
        {
            string msg = preview.Message ?? Assistant.AssistantCopy.NoKeyNotice;
            LanguageStatusText.Text = msg;
            LanguageStatusText.IsVisible = true;
            BindAiTerminalNextActions(hasKey: assistantHub.HasApiKey, terminalKind: "blocked", diagnosis: msg);
            return;
        }

        if (TopLevel.GetTopLevel(this) is Window owner)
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
                LanguagePromptBox.Focus();
                return;
            }
            if (dlg.Accepted && dlg.ExecutionResult?.Validation?.SetupSeed is { } seed)
            {
                bound.ApplySetupSeedProposal(seed);
                LanguageStatusText.Text = bound.LastReceipt ?? "";
                LanguageStatusText.IsVisible = !string.IsNullOrWhiteSpace(LanguageStatusText.Text);
                BindAiTerminalNextActions(hasKey: true, terminalKind: "completed", diagnosis: bound.LastReceipt);
            }
            else if (dlg.ExecutionResult is { Succeeded: false } failedExec)
            {
                string err = failedExec.ErrorMessage ?? "Assistant brief proposal was refused — continue offline or edit your prompt.";
                LanguageStatusText.Text = err;
                LanguageStatusText.IsVisible = true;
                BindAiTerminalNextActions(hasKey: true, terminalKind: "refused", diagnosis: err);
            }
            else
            {
                BindAiTerminalNextActions(hasKey: true, terminalKind: "refused", diagnosis: "Brief draft was not applied — edit your prompt, seed offline, or switch workspaces.");
            }
        }
    }

    /// <summary>
    /// Binds the universal <see cref="AiNextActionsBar"/> for Setup AI terminal outcomes
    /// (<c>completed</c>, <c>refused</c>, <c>blocked</c>, <c>failed</c>, or <c>no-key</c>).
    /// </summary>
    public void BindAiTerminalNextActions(bool hasKey, string terminalKind, string? diagnosis = null)
    {
        var actions = new List<AiNextActionItem>();
        if (string.Equals(terminalKind, "completed", StringComparison.OrdinalIgnoreCase))
        {
            actions.Add(new AiNextActionItem(
                "Seed starter wing & open CAD",
                "Seed the drafted setup targets into a live revision and open Area 2 CAD",
                SeedAndOpenCad,
                IsPrimary: true));
            actions.Add(new AiNextActionItem(
                "Review Goal state",
                "Inspect operating points and editable constraints for these targets",
                () => bound?.SetSubTab("goal")));
            actions.Add(new AiNextActionItem(
                "Evaluate in Analysis",
                "Switch to Area 3 Analysis to run fast VLM and panel checks",
                () => this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Analysis)));
            actions.Add(new AiNextActionItem(
                "Switch to CFD Studio",
                "Switch to CFD Studio prompt and 3D flow workspace",
                () => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio()));
        }
        else
        {
            actions.Add(new AiNextActionItem(
                "Seed starter wing & open CAD",
                "Seed the current offline setup targets and open Area 2 CAD without an API key",
                SeedAndOpenCad,
                IsPrimary: true));
            actions.Add(new AiNextActionItem(
                "Evaluate in Analysis",
                "Switch to Area 3 Analysis to run fast VLM and panel checks",
                () => this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Analysis)));
            actions.Add(new AiNextActionItem(
                "Switch to CFD Studio",
                "Switch to CFD Studio prompt and 3D flow workspace",
                () => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio()));
            if (!hasKey || string.Equals(terminalKind, "blocked", StringComparison.OrdinalIgnoreCase) || string.Equals(terminalKind, "failed", StringComparison.OrdinalIgnoreCase))
            {
                actions.Add(new AiNextActionItem(
                    "Configure AI Key",
                    "Open Assistant Settings to add or evaluate a BYOK API key",
                    () => ConfigureKeyRequested?.Invoke()));
            }
        }

        string effectiveDiagnosis = !string.IsNullOrWhiteSpace(diagnosis)
            ? diagnosis!
            : !hasKey
                ? "AI key not configured — seed your starter wing offline, evaluate in Analysis, or configure a key."
                : "Review drafted setup targets, seed to CAD, or switch to Analysis or CFD Studio.";

        SetupAiNextActionsBar.BindActions(actions, effectiveDiagnosis);
    }

    private void SeedAndOpenCad()
    {
        if (bound is not null)
        {
            if (bound.RequiredFlagged.Count > 0 && !bound.FlaggedAcknowledged)
                bound.SetFlaggedAcknowledged(true);
            if (bound.CanSeed)
                bound.SeedDesign();
        }
        if (onOpenInCad is not null)
            onOpenInCad.Invoke();
        else
            this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Cad);
    }

    private void WireExplainButtons()
    {
        ExplainFlyoutButton[] buttons =
        [
            ExplainClassRulesBriefButton,
            ExplainSoftTargetsButton,
            ExplainAspectRatioButton,
            ExplainRiderMassButton,
            ExplainWaterPropertiesButton,
            ExplainSubmergenceDepthButton,
            ExplainFroudeDepthButton,
            ExplainSpeedEnvelopeButton,
            ExplainClassRulesDrcButton
        ];

        foreach (var btn in buttons)
        {
            btn.LiveContextProvider = BuildSetupLiveContext;
            btn.OnAskAiDeeper = HandleAskAiDeeper;
        }
    }

    private string? BuildSetupLiveContext()
    {
        if (bound is null) return null;
        string water = bound.IsSaltWater ? "Salt" : "Fresh";
        return string.Create(CultureInfo.InvariantCulture,
            $"Preset {bound.SelectedPresetName} · Span <= {bound.MaxSpanMeters * 1000:0} mm · Area ~ {bound.TargetAreaCm2:0} cm² · AR ~ {bound.TargetAspectRatio:0.0} · Rider {bound.RiderMassKg:0} kg · {water} {bound.WaterTemperatureC:0.#} °C · h_ref {bound.HRefMeters:0.00} m");
    }

    private void HandleAskAiDeeper(EngineeringExplainTopic topic)
    {
        string question = $"Explain {topic.Title} for my {bound?.SelectedPresetName ?? "hydrofoil"} setup and how to adjust targets.";
        if (LanguagePromptBox.IsEnabled)
        {
            LanguagePromptBox.Text = question;
            LanguagePromptBox.Focus();
        }
        else
        {
            this.FindAncestorOfType<ShellHost>()?.SwitchToStudio();
        }
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (bound is not null) bound.Changed -= OnControllerChanged;
        if (workbenchController is not null)
        {
            workbenchController.UnitsChanged -= OnWorkbenchUnitsChanged;
            workbenchController = null;
        }
        bound = null;
    }

    private void OnControllerChanged()
    {
        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else Dispatcher.UIThread.Post(Refresh);
    }

    private void WireNumeric(TextBox box, Action<double> assign)
    {
        box.LostFocus += (_, _) =>
        {
            if (syncing || bound is null) return;
            if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                assign(val);
                bound.RecomputePreview();
            }
            else
            {
                assign(double.NaN);
                bound.RecomputePreview();
            }
        };
    }

    private void Refresh()
    {
        if (bound is null) return;
        syncing = true;
        try
        {
            var activePrefs = EffectiveUnitPreferences();
            unitPreferences = activePrefs;
            displayUnits = activePrefs.System;
            SetupUnitsToggleButton.Content = FormatUnitsToggleLabel(activePrefs);

            // Header chips & sub-tabs
            RecipeStatusChip.Text = bound.StatusStripText;
            VersionChip.Text = $"Brief v{bound.BriefHistory.Count} · Goal v{bound.CurrentGoalVersion}";
            SubTabBriefButton.IsChecked = bound.ActiveSubTab == "brief";
            SubTabGoalButton.IsChecked = bound.ActiveSubTab == "goal";
            SubTabChecksButton.IsChecked = bound.ActiveSubTab == "checks";
            BriefPanel.IsVisible = bound.ActiveSubTab == "brief";
            GoalPanel.IsVisible = bound.ActiveSubTab == "goal";
            ChecksPanel.IsVisible = bound.ActiveSubTab == "checks";

            // AI-02 language entry slot (COPY-79 / COPY-53, AI-01: never disables parameter form)
            LanguageCardTitle.Text = SetupController.Copy79LanguageTitle;
            bool hasKey = assistantHub is not null ? assistantHub.HasApiKey : bound.HasApiKey;
            LanguageNoKeyText.IsVisible = !hasKey;
            LanguageNoKeyText.Text = SetupController.Copy53NoApiKey;
            if (assistantHub is not null)
            {
                LanguageUsageChipText.Text = Assistant.AssistantCopy.DailyUsageChip(
                    assistantHub.DailyRequestsUsedUtc,
                    assistantHub.CurrentSettings.DailyRequestCap);
                LanguageUsageChip.IsVisible = true;
            }
            else
            {
                LanguageUsageChip.IsVisible = false;
            }
            LanguageConfigureKeyButton.IsVisible = !hasKey || (assistantHub is not null && !assistantHub.Eligibility.ProposalsEnabled);
            LanguageConfigureKeyButton.Content = !hasKey
                ? Assistant.AssistantCopy.ConfigureKeyButton
                : Assistant.AssistantCopy.OpenSettingsButton;
            bool readyForBrief = hasKey && (assistantHub is null || assistantHub.Eligibility.ProposalsEnabled);
            LanguagePromptBox.IsEnabled = readyForBrief;
            LanguageSubmitButton.IsEnabled = readyForBrief;
            if (hasKey && assistantHub is not null && !assistantHub.Eligibility.ProposalsEnabled)
            {
                LanguageStatusText.Text = Assistant.AssistantCopy.UnevaluatedOnThisModel;
                LanguageStatusText.IsVisible = true;
                BindAiTerminalNextActions(hasKey: true, terminalKind: "blocked", diagnosis: Assistant.AssistantCopy.UnevaluatedOnThisModel);
            }
            else if (bound.LastProposalProvenance.Count > 0)
            {
                string provText = string.Join(" · ", bound.LastProposalProvenance.Take(3).Select(p => $"[{p.Tag}] {p.FieldName}={p.ValueDisplay}"));
                LanguageStatusText.Text = provText;
                LanguageStatusText.IsVisible = true;
                BindAiTerminalNextActions(hasKey: hasKey, terminalKind: "completed", diagnosis: bound.LastReceipt ?? provText);
            }
            else if (!hasKey)
            {
                LanguageStatusText.IsVisible = false;
                BindAiTerminalNextActions(hasKey: false, terminalKind: "no-key");
            }
            else
            {
                LanguageStatusText.IsVisible = false;
                if (!SetupAiNextActionsBar.IsVisible)
                    BindAiTerminalNextActions(hasKey: true, terminalKind: "ready", diagnosis: "Enter a riding brief above or proceed directly with manual setup.");
            }

            // Pickers
            PurposePicker.SelectedItem = PurposeOptions.FirstOrDefault(o => o.Id == bound.Purpose) ?? PurposeOptions[0];
            ClassRulePicker.SelectedItem = ClassRuleOptions.FirstOrDefault(o => o.Id == bound.ClassRulePresetId) ?? ClassRuleOptions[0];
            WaterKindPicker.SelectedItem = WaterOptions[bound.IsSaltWater ? 0 : 1];

            // Numeric boxes
            SetBox(MaxSpanBox, bound.MaxSpanMeters, "0.###");
            SetBox(WeightSpanBox, bound.WeightSpan, "0.##");
            SetBox(MaxChordBox, bound.MaxChordMm, "0.#");
            SetBox(WeightChordBox, bound.WeightChord, "0.##");
            SetBox(TargetAreaBox, bound.TargetAreaCm2, "0.#");
            SetBox(WeightAreaBox, bound.WeightArea, "0.##");
            SetBox(TargetArBox, bound.TargetAspectRatio, "0.##");
            SetBox(WeightArBox, bound.WeightAspectRatio, "0.##");
            SetBox(TaperBox, bound.Taper, "0.##");
            SetBox(ThicknessBox, bound.RootThicknessPercent, "0.#");
            SetBox(RiderMassBox, bound.RiderMassKg, "0.#");
            SetBox(MastLengthBox, bound.MastLengthCm, "0.#");
            SetBox(WaterTempBox, bound.WaterTemperatureC, "0.#");
            SetBox(HRefBox, bound.HRefMeters, "0.##");

            // Banners
            WakefoilBanner.IsVisible = bound.WakefoilNoticeText is not null;
            WakefoilBannerText.Text = bound.WakefoilNoticeText ?? "";

            SectionFallbackBanner.IsVisible = bound.SectionFallbackText is not null;
            SectionFallbackText.Text = bound.SectionFallbackText ?? "";

            ValidationBanner.IsVisible = bound.ValidationError is not null;
            ValidationBannerText.Text = bound.ValidationError ?? "";

            // Live preview & estimates
            PlanformPreview.Update(bound.PreviewSolve?.Recipe, bound.IsReseed ? bound.PriorEstimates : null);
            if (bound.PreviewEstimates is { } est)
            {
                EstimatesReadout.Text = string.Create(CultureInfo.InvariantCulture,
                    $"≈ Span {est.SpanMeters * 1000:0.#} mm · Area {est.AreaSquareMeters * 1e4:0.#} cm² · AR (projected, b²/S) {est.AspectRatio:0.00} · Root {est.RootChordMeters * 1000:0.#} mm · Tip {est.TipChordMeters * 1000:0.#} mm · MAC {est.MacMeters * 1000:0.#} mm");
            }
            else
            {
                EstimatesReadout.Text = "Unavailable — enter valid soft targets to preview geometry.";
            }

            // Deviation badges
            DeviationsList.Children.Clear();
            if (bound.PreviewSolve is { } solve)
            {
                foreach (var d in solve.Recipe.Deviations)
                {
                    if (Math.Abs(d.RelativeDelta) < 1e-4) continue;
                    string label = Labels.SetupTargetDeviation(
                        d.Target,
                        FormatTarget(d.Target, d.TargetValue),
                        FormatTarget(d.Target, d.SeededValue),
                        d.RelativeDelta);
                    DeviationsList.Children.Add(new TextBlock
                    {
                        Text = label,
                        Classes = { "setup-deviation" }
                    });
                }
            }

            // Conflict / tip clamp / re-seed banners
            ConflictBanner.IsVisible = bound.PreviewSolve?.Recipe.ConflictNotice is not null;
            ConflictBannerText.Text = bound.PreviewSolve?.Recipe.ConflictNotice ?? "";

            TipClampBanner.IsVisible = bound.TipClampNoticeText is not null;
            TipClampBannerText.Text = bound.TipClampNoticeText ?? "";

            ReseedBanner.IsVisible = bound.ReseedNoticeText is not null;
            ReseedBannerText.Text = bound.ReseedNoticeText ?? "";

            // Flagged acknowledgement gate
            FlaggedGateCard.IsVisible = bound.RequiredFlagged.Count > 0;
            FlaggedItemsList.Children.Clear();
            foreach (var item in bound.RequiredFlagged)
            {
                FlaggedItemsList.Children.Add(new TextBlock
                {
                    Text = $"[Flagged] {item.Source}",
                    Classes = { "pnl-cell" }
                });
            }
            FlaggedAckCheckBox.Content = Labels.SetupAcknowledgeFlagged(bound.RequiredFlagged.Count);
            FlaggedAckCheckBox.IsChecked = bound.FlaggedAcknowledged;

            // DRC summary card
            var allFindings = bound.ClassFindings.Concat(bound.SanityFindings).ToArray();
            int warnings = bound.ClassFindings.Count(f => !f.Excluded && f.Severity is DrcSeverity.Error or DrcSeverity.Warning);
            int advisories = bound.SanityFindings.Count(f => !f.Excluded) + bound.ClassFindings.Count(f => !f.Excluded && f.Severity == DrcSeverity.Advisory);
            DrcSummaryHeading.Text = $"Checks & class rules · {warnings} warning(s) · {advisories} advisory";
            DrcSummaryText.Text = allFindings.Length == 0
                ? "0 findings."
                : string.Join("\n", allFindings.Take(4).Select(f => $"[{f.Severity}] {f.RuleId} ({f.RuleVersion}, {f.RuleDate}): {f.Message}{(f.Excluded ? " [Excluded]" : "")}"));

            // Seed action & receipt
            SeedButton.Content = bound.SeedButtonLabel;
            SeedButton.IsEnabled = bound.CanSeed;
            AutomationProperties.SetName(SeedButton, bound.SeedButtonLabel);

            ReceiptText.IsVisible = bound.LastReceipt is not null;
            ReceiptText.Text = bound.LastReceipt ?? "";

            // Populate Goal state & Feasibility sub-tab
            RebuildGoalPanel();

            // Populate Checks & DRC sub-tab
            RebuildChecksPanel(allFindings);
        }
        finally
        {
            syncing = false;
        }
    }

    private void RebuildGoalPanel()
    {
        OperatingPointsList.Children.Clear();
        ConstraintsList.Children.Clear();
        if (bound?.PreviewFeasibility is not { } report || bound.PreviewGoalState is not { } goal)
        {
            GoalSummaryText.Text = "Unavailable — enter valid targets first.";
            return;
        }

        var prefs = EffectiveUnitPreferences();
        double massShown = prefs.System == Units.Imperial ? goal.SystemMassKg * 2.2046226218487757 : goal.SystemMassKg;
        string massUnit = prefs.System == Units.Imperial ? "lb" : "kg";
        double frontLoadShown = Labels.Force(goal.FrontWingLoadN, prefs);
        string forceUnit = Labels.ForceUnit(prefs);
        GoalSummaryText.Text = string.Create(CultureInfo.InvariantCulture,
            $"{report.TierChip} · System mass ≈ {massShown:0.#} {massUnit} · Front-wing load {frontLoadShown:0.#} {forceUnit} · Wing loading ≈ {report.WingLoadingKPa:0.0} kPa");

        foreach (var pt in report.Points)
        {
            double speed = Labels.Speed(pt.Point.SpeedMetersPerSecond, prefs);
            string speedUnit = Labels.SpeedUnit(prefs);
            string depthText = pt.Point.HRefMeters is { } hRef
                ? string.Create(CultureInfo.InvariantCulture, $"{Labels.Depth(hRef, prefs):0.##} {Labels.DepthUnit(prefs)}")
                : "unset";
            string clText = pt.ClRequired is { } cl ? cl.ToString("0.000", CultureInfo.InvariantCulture) : "—";
            string sigText = pt.Derived.Sigma.Value is { } s ? s.ToString("0.00", CultureInfo.InvariantCulture) : "Unavailable";
            string hcText = pt.Derived.DepthOverChord.Value is { } hc ? hc.ToString("0.00", CultureInfo.InvariantCulture) : "Unavailable";
            string cavText = pt.Cells.FirstOrDefault(c => c.ConstraintKind == "cavitation-margin")?.DisplayText ?? Labels.SetupPolarUnavailable;
            string shallowTag = pt.ShallowWaterNotice ? " · h/c < 5 (free surface not modelled)" : "";

            OperatingPointsList.Children.Add(new TextBlock
            {
                Text = string.Create(CultureInfo.InvariantCulture,
                    $"{pt.Point.Label} ({speed:0.##} {speedUnit}, h_ref {depthText}): CL_req {clText} · σ {sigText} · h/c {hcText}{shallowTag} · Cavitation: {cavText}"),
                Classes = { "pnl-cell" }
            });
        }

        foreach (var row in goal.Constraints)
        {
            string editedTag = row.EditedByUser ? $" [{Labels.SetupEditedByUser}]" : "";
            string boundStr = row.Bound is { } b
                ? string.Create(CultureInfo.InvariantCulture, $" {row.Operator} {b:0.##} {row.Unit}")
                : row.BoundMin is { } bMin && row.BoundMax is { } bMax
                    ? string.Create(CultureInfo.InvariantCulture, $" {bMin:0.0e0}–{bMax:0.0e0} {row.Unit}")
                    : "";
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            panel.Children.Add(new TextBlock
            {
                Text = $"{row.Label}{boundStr}{editedTag}",
                VerticalAlignment = VerticalAlignment.Center,
                Classes = { "pnl-cell" }
            });
            if (row.Bound is { } editableBound)
            {
                string constraintId = row.Id;
                var boundBox = new TextBox
                {
                    Text = editableBound.ToString("0.##", CultureInfo.InvariantCulture),
                    Width = 72,
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(boundBox, $"Bound for {row.Label}");
                ToolTip.SetTip(boundBox, $"Edit numeric threshold for {row.Label} without altering wing geometry");
                var applyBtn = new Button
                {
                    Content = "Apply",
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(applyBtn, $"Apply bound for {row.Label}");
                ToolTip.SetTip(applyBtn, $"Append a new Goal state version with the updated {row.Label} bound");
                applyBtn.Click += (_, _) =>
                {
                    if (bound is null) return;
                    if (double.TryParse(boundBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                    {
                        var saved = bound.UpdateConstraintBound(constraintId, parsed);
                        if (saved is not null)
                        {
                            ResolveWorkbenchController()?.RecordAudit(
                                area: "setup",
                                action: "setup.goal_constraint",
                                outcome: "ok",
                                summary: string.Create(CultureInfo.InvariantCulture, $"Updated constraint {constraintId} bound to {parsed:0.##}."),
                                persistInProjectSession: false);
                        }
                    }
                    else
                    {
                        bound.UpdateConstraintBound(constraintId, double.NaN);
                    }
                };
                panel.Children.Add(boundBox);
                panel.Children.Add(applyBtn);
            }
            ConstraintsList.Children.Add(panel);
        }
    }

    private void RebuildChecksPanel(IReadOnlyList<DrcFinding> findings)
    {
        DrcFindingsList.Children.Clear();
        ExclusionErrorText.IsVisible = bound?.ExclusionError is not null;
        ExclusionErrorText.Text = bound?.ExclusionError ?? "";

        foreach (var f in findings)
        {
            var box = new StackPanel();
            string statusTag = f.Excluded ? $" [Excluded: {f.ExclusionReason}]" : "";
            box.Children.Add(new TextBlock
            {
                Text = $"[{f.Severity}] {f.RuleId} · {f.RuleVersion} ({f.RuleDate}){statusTag}\n{f.Message}",
                Classes = { "pnl-cell" }
            });

            if (!f.Excluded && f.Severity is DrcSeverity.Error or DrcSeverity.Warning or DrcSeverity.Advisory)
            {
                var actionRow = new StackPanel { Orientation = Orientation.Horizontal };
                var reasonBox = new TextBox { Watermark = "Exclusion reason…" };
                AutomationProperties.SetName(reasonBox, $"Exclusion reason for {f.RuleId}");
                ToolTip.SetTip(reasonBox, $"Document why check {f.RuleId} is intentionally excluded on this revision");
                var excludeBtn = new Button { Content = Labels.SetupExcludeFinding };
                AutomationProperties.SetName(excludeBtn, $"Exclude finding {f.RuleId}");
                ToolTip.SetTip(excludeBtn, $"Record an attributed DRC exclusion for {f.RuleId} on the active revision");
                excludeBtn.Click += (_, _) => bound?.ExcludeFinding(f, reasonBox.Text ?? "", "");
                actionRow.Children.Add(reasonBox);
                actionRow.Children.Add(excludeBtn);
                box.Children.Add(actionRow);
            }
            DrcFindingsList.Children.Add(box);
        }
    }

    private static void SetBox(TextBox box, double value, string fmt)
    {
        if (box.IsFocused) return;
        box.Text = double.IsFinite(value) ? value.ToString(fmt, CultureInfo.InvariantCulture) : "";
    }

    private static string FormatTarget(string target, double value) => target switch
    {
        "maxSpan" => string.Create(CultureInfo.InvariantCulture, $"{value:0.###} m"),
        "maxChord" => string.Create(CultureInfo.InvariantCulture, $"{value * 1000:0.#} mm"),
        "targetArea" => string.Create(CultureInfo.InvariantCulture, $"{value * 1e4:0.#} cm²"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{value:0.##}")
    };
}
