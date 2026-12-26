using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;

namespace CfdWorkbench.Desktop.Common;

/// <summary>
/// Reusable interactive Parameter Walkthrough card mounted across CFD Studio, AI Design Notebook, and Area 4 Optimize
/// whenever a candidate/run is infeasible or the user opens <c>/grill</c> / <c>"Review parameter tradeoffs"</c> (Wave 6 #3).
/// Token-pure (<c>Styles.axaml</c> resources only), zero <c>LiveSetting</c> attributes (polite announcements route through
/// <see cref="OnStatusReported"/> to <c>ShellHost.Report</c>), zero <c>event</c> keywords, and 100 % tooltips + accessible names.
/// </summary>
public sealed class InfeasibleGrillCard : Border
{
    private readonly TextBlock headlineBlock;
    private readonly TextBlock diagnosisBlock;
    private readonly StackPanel questionsStack;
    private readonly TextBlock previewSummaryBlock;
    private readonly Border residualWarningBorder;
    private readonly TextBlock residualWarningBlock;
    private readonly Button applyRerunButton;
    private readonly Button resetSuggestedButton;
    private readonly Button dismissButton;
    private readonly NameScope nameScope = new();

    private readonly Dictionary<string, double> selectedValues = new(StringComparer.Ordinal);
    private readonly List<Control> interactiveControls = [];

    private InfeasibleGrillInput? currentInput;
    private InfeasibleGrillPlan? currentPlan;
    private bool isBusy;

    public InfeasibleGrillCard()
    {
        Name = "InfeasibleGrillCard";
        IsVisible = false;
        NameScope.SetNameScope(this, nameScope);

        this.Bind(PaddingProperty, this.GetResourceObservable("Space3"));
        this.Bind(CornerRadiusProperty, this.GetResourceObservable("RoundedSm"));
        this.Bind(BorderThicknessProperty, this.GetResourceObservable("HairlineThickness"));
        this.Bind(BorderBrushProperty, this.GetResourceObservable("LineBrush"));
        this.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceSoftBrush"));
        AutomationProperties.SetName(this, "Parameter walkthrough for conflicting design targets");

        headlineBlock = new TextBlock
        {
            Name = "GrillHeadlineText",
            Text = "Parameter walkthrough — resolve conflicting design gates",
            TextWrapping = TextWrapping.Wrap,
            Classes = { "pnl-head" }
        };

        diagnosisBlock = new TextBlock
        {
            Name = "GrillDiagnosisText",
            TextWrapping = TextWrapping.Wrap,
            Classes = { "pnl-cell" }
        };

        questionsStack = new StackPanel { Name = "GrillQuestionsStack" };
        questionsStack.Bind(StackPanel.SpacingProperty, questionsStack.GetResourceObservable("StackGap2"));

        previewSummaryBlock = new TextBlock
        {
            Name = "GrillAdjustmentSummaryText",
            TextWrapping = TextWrapping.Wrap,
            Classes = { "pnl-cell" }
        };

        residualWarningBlock = new TextBlock
        {
            Name = "GrillResidualWarningText",
            TextWrapping = TextWrapping.Wrap,
            Classes = { "pnl-cell" }
        };
        residualWarningBlock.Bind(TextBlock.ForegroundProperty, residualWarningBlock.GetResourceObservable("WarningBrush"));

        residualWarningBorder = new Border
        {
            Name = "GrillResidualWarningBand",
            IsVisible = false,
            Child = residualWarningBlock
        };
        residualWarningBorder.Bind(PaddingProperty, residualWarningBorder.GetResourceObservable("Space2"));
        residualWarningBorder.Bind(CornerRadiusProperty, residualWarningBorder.GetResourceObservable("RoundedSm"));
        residualWarningBorder.Bind(BorderThicknessProperty, residualWarningBorder.GetResourceObservable("WarningBandBorder"));
        residualWarningBorder.Bind(BorderBrushProperty, residualWarningBorder.GetResourceObservable("WarningBrush"));
        residualWarningBorder.Bind(BackgroundProperty, residualWarningBorder.GetResourceObservable("SurfaceBrush"));

        applyRerunButton = new Button
        {
            Name = "GrillApplyRerunButton",
            Content = "Apply choices & Re-run Design",
            Classes = { "primary" }
        };
        applyRerunButton.Bind(MinHeightProperty, applyRerunButton.GetResourceObservable("CompactTargetSize"));
        applyRerunButton.Bind(PaddingProperty, applyRerunButton.GetResourceObservable("Space2"));
        AutomationProperties.SetName(applyRerunButton, "Apply parameter walkthrough choices and re-run design");
        ToolTip.SetTip(applyRerunButton, "Apply the selected parameter adjustments and re-run the foil design evaluation");
        applyRerunButton.Click += (_, _) => CommitChoices();

        resetSuggestedButton = new Button
        {
            Name = "GrillUseSuggestedButton",
            Content = "Select all Suggested"
        };
        resetSuggestedButton.Bind(MinHeightProperty, resetSuggestedButton.GetResourceObservable("CompactTargetSize"));
        resetSuggestedButton.Bind(PaddingProperty, resetSuggestedButton.GetResourceObservable("Space2"));
        AutomationProperties.SetName(resetSuggestedButton, "Select all suggested parameter adjustments");
        ToolTip.SetTip(resetSuggestedButton, "Reset every question in this walkthrough to its suggested physics value");
        resetSuggestedButton.Click += (_, _) => SelectAllSuggested();

        dismissButton = new Button
        {
            Name = "GrillDismissButton",
            Content = "Dismiss"
        };
        dismissButton.Bind(MinHeightProperty, dismissButton.GetResourceObservable("CompactTargetSize"));
        dismissButton.Bind(PaddingProperty, dismissButton.GetResourceObservable("Space2"));
        AutomationProperties.SetName(dismissButton, "Dismiss parameter walkthrough");
        ToolTip.SetTip(dismissButton, "Hide this parameter walkthrough card without changing the current brief");
        dismissButton.Click += (_, _) => Dismiss();

        var actionsBar = new WrapPanel
        {
            Name = "GrillActionsWrap",
            Classes = { "toolbar-wrap" }
        };
        actionsBar.Children.Add(applyRerunButton);
        actionsBar.Children.Add(resetSuggestedButton);
        actionsBar.Children.Add(dismissButton);

        var root = new StackPanel();
        root.Bind(StackPanel.SpacingProperty, root.GetResourceObservable("StackGap2"));
        root.Children.Add(headlineBlock);
        root.Children.Add(diagnosisBlock);
        root.Children.Add(questionsStack);
        root.Children.Add(previewSummaryBlock);
        root.Children.Add(residualWarningBorder);
        root.Children.Add(actionsBar);

        Child = root;
        RegisterNamedControls(
            headlineBlock,
            diagnosisBlock,
            questionsStack,
            previewSummaryBlock,
            residualWarningBlock,
            residualWarningBorder,
            applyRerunButton,
            resetSuggestedButton,
            dismissButton,
            actionsBar);
    }

    public Button ApplyRerunButton => applyRerunButton;
    public Button UseSuggestedButton => resetSuggestedButton;
    public Button DismissButton => dismissButton;
    public Border ResidualWarningBand => residualWarningBorder;

    private void RegisterNamedControls(params Control[] controls)
    {
        foreach (var ctrl in controls)
        {
            if (!string.IsNullOrEmpty(ctrl.Name))
                nameScope.Register(ctrl.Name, ctrl);
        }
    }

    /// <summary>Callback invoked when the user presses "Apply choices &amp; Re-run Design".</summary>
    public Action<InfeasibleGrillAdjustment>? OnAdjustmentCommitted { get; set; }

    /// <summary>Callback routing polite screen-reader status announcements to <c>ShellHost.Report</c> (zero new LiveSetting).</summary>
    public Action<StatusReport>? OnStatusReported { get; set; }

    /// <summary>Optional callback invoked when the card is dismissed.</summary>
    public Action? OnDismissed { get; set; }

    public InfeasibleGrillPlan? Plan => currentPlan;

    public InfeasibleGrillAdjustment? CurrentAdjustment =>
        currentInput is null || currentPlan is null
            ? null
            : InfeasibleParameterGriller.CompileAdjustment(currentInput, GatherChoices());

    public bool IsBusy => isBusy;

    public void Clear()
    {
        currentInput = null;
        currentPlan = null;
        selectedValues.Clear();
        interactiveControls.Clear();
        questionsStack.Children.Clear();
        residualWarningBorder.IsVisible = false;
        isBusy = false;
        IsVisible = false;
    }

    public void BindSession(
        InfeasibleGrillInput input,
        InfeasibleGrillPlan? precomputedPlan = null,
        bool focusFirstOption = false,
        string? postRunResidualBanner = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        currentInput = input;
        currentPlan = precomputedPlan ?? InfeasibleParameterGriller.BuildPlan(input);
        selectedValues.Clear();

        foreach (var q in currentPlan.Questions)
        {
            var def = q.Options.FirstOrDefault(o => string.Equals(o.OptionId, q.DefaultOptionId, StringComparison.Ordinal))
                ?? q.Options[0];
            selectedValues[q.QuestionId] = def.NumericValue;
        }

        headlineBlock.Text = currentPlan.Headline;
        diagnosisBlock.Text = currentPlan.DiagnosisSummary;

        RebuildQuestionCards();
        RefreshAdjustmentPreview(postRunResidualBanner);
        IsVisible = true;
        SetBusy(false);

        OnStatusReported?.Invoke(new StatusReport(
            $"Parameter walkthrough ready with {currentPlan.Questions.Count} tradeoff step(s). Review suggested adjustments and apply."));

        if (focusFirstOption)
            FocusFirstControl();
    }

    public void FocusFirstControl()
    {
        var first = interactiveControls.FirstOrDefault(c => c.IsEnabled) ?? applyRerunButton;
        Dispatcher.UIThread.Post(() => first.Focus(NavigationMethod.Tab), DispatcherPriority.Input);
    }

    public void SetBusy(bool busy, string? statusAnnouncement = null)
    {
        isBusy = busy;
        applyRerunButton.IsEnabled = !busy;
        resetSuggestedButton.IsEnabled = !busy;
        dismissButton.IsEnabled = !busy;
        applyRerunButton.Content = busy ? "Re-running design…" : "Apply choices & Re-run Design";
        foreach (var ctrl in interactiveControls)
            ctrl.IsEnabled = !busy;

        if (!string.IsNullOrWhiteSpace(statusAnnouncement))
            OnStatusReported?.Invoke(new StatusReport(statusAnnouncement!));
    }

    public void ShowResidualOutcome(string message)
    {
        SetBusy(false);
        if (string.IsNullOrWhiteSpace(message))
            return;
        residualWarningBlock.Text = message.Trim();
        residualWarningBorder.IsVisible = true;
        OnStatusReported?.Invoke(new StatusReport(message.Trim(), ReportKind.Warning));
    }

    public void SelectAllSuggested()
    {
        if (currentPlan is null || isBusy) return;
        foreach (var q in currentPlan.Questions)
        {
            var suggested = q.Options.FirstOrDefault(o => string.Equals(o.BadgeLabel, "Suggested", StringComparison.Ordinal))
                ?? q.Options[0];
            selectedValues[q.QuestionId] = suggested.NumericValue;
        }
        RebuildQuestionCards();
        RefreshAdjustmentPreview(extraResidualBanner: null);
        OnStatusReported?.Invoke(new StatusReport("Selected suggested values across all parameter walkthrough steps."));
    }

    public void CommitChoices()
    {
        if (currentInput is null || currentPlan is null || isBusy) return;
        var adjustment = InfeasibleParameterGriller.CompileAdjustment(currentInput, GatherChoices());
        OnStatusReported?.Invoke(new StatusReport(adjustment.SummaryLine));
        OnAdjustmentCommitted?.Invoke(adjustment);
    }

    private void Dismiss()
    {
        if (isBusy) return;
        IsVisible = false;
        OnStatusReported?.Invoke(new StatusReport("Parameter walkthrough dismissed. Current brief unchanged."));
        OnDismissed?.Invoke();
    }

    private IReadOnlyList<InfeasibleGrillChoice> GatherChoices()
    {
        if (currentPlan is null) return [];
        var list = new List<InfeasibleGrillChoice>(currentPlan.Questions.Count);
        foreach (var q in currentPlan.Questions)
        {
            if (selectedValues.TryGetValue(q.QuestionId, out double val))
                list.Add(new InfeasibleGrillChoice(q.QuestionId, q.Parameter, val));
        }
        return list;
    }

    private void RebuildQuestionCards()
    {
        interactiveControls.Clear();
        questionsStack.Children.Clear();
        if (currentPlan is null) return;

        for (int qIdx = 0; qIdx < currentPlan.Questions.Count; qIdx++)
        {
            var q = currentPlan.Questions[qIdx];
            double activeVal = selectedValues.TryGetValue(q.QuestionId, out double v) ? v : q.Options[0].NumericValue;

            var card = new Border
            {
                Name = $"GrillQuestionCard_{qIdx}"
            };
            card.Bind(PaddingProperty, card.GetResourceObservable("Space2"));
            card.Bind(CornerRadiusProperty, card.GetResourceObservable("RoundedSm"));
            card.Bind(BorderThicknessProperty, card.GetResourceObservable("HairlineThickness"));
            card.Bind(BorderBrushProperty, card.GetResourceObservable("LineBrush"));
            card.Bind(BackgroundProperty, card.GetResourceObservable("SurfaceBrush"));

            var cardStack = new StackPanel();
            cardStack.Bind(StackPanel.SpacingProperty, cardStack.GetResourceObservable("StackGap1"));

            var titleRow = new TextBlock
            {
                Text = $"{q.Title} · Current: {q.CurrentValueText}",
                TextWrapping = TextWrapping.Wrap,
                Classes = { "pnl-head" }
            };
            var whyRow = new TextBlock
            {
                Text = q.WhyItConflicts,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "pnl-cell" }
            };
            var tradeoffRow = new TextBlock
            {
                Text = q.TradeoffSummary,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "pnl-note" }
            };

            cardStack.Children.Add(titleRow);
            cardStack.Children.Add(whyRow);
            cardStack.Children.Add(tradeoffRow);

            var customBox = new TextBox
            {
                Name = $"GrillCustomInput_{qIdx}",
                Text = activeVal.ToString("0.##", CultureInfo.InvariantCulture),
                MinWidth = 88
            };
            customBox.Bind(MinHeightProperty, customBox.GetResourceObservable("CompactTargetSize"));
            AutomationProperties.SetName(customBox, $"Custom {q.Title} value in {q.UnitLabel}");
            ToolTip.SetTip(customBox, $"Enter a custom value between {q.MinCustomValue.ToString("0.##", CultureInfo.InvariantCulture)} and {q.MaxCustomValue.ToString("0.##", CultureInfo.InvariantCulture)} {q.UnitLabel}");

            var optionsGroup = new StackPanel();
            optionsGroup.Bind(StackPanel.SpacingProperty, optionsGroup.GetResourceObservable("StackGap1"));
            string radioGroupName = $"GrillGroup_{q.QuestionId}";

            for (int oIdx = 0; oIdx < q.Options.Count; oIdx++)
            {
                var opt = q.Options[oIdx];
                string badgePrefix = !string.IsNullOrWhiteSpace(opt.BadgeLabel) ? $"[{opt.BadgeLabel}] " : "";
                bool isMatch = Math.Abs(activeVal - opt.NumericValue) <= 1e-4;
                var radio = new RadioButton
                {
                    Name = $"GrillOption_{qIdx}_{oIdx}",
                    GroupName = radioGroupName,
                    IsChecked = isMatch,
                    Content = new TextBlock
                    {
                        Text = $"{badgePrefix}{opt.Label} — {opt.ExpectedEffect}",
                        TextWrapping = TextWrapping.Wrap
                    }
                };
                AutomationProperties.SetName(radio, $"{badgePrefix}{opt.Label}. {opt.ExpectedEffect}");
                ToolTip.SetTip(radio, $"{opt.FormattedValue}: {opt.ExpectedEffect}");

                string capturedQId = q.QuestionId;
                double capturedVal = opt.NumericValue;
                string capturedTitle = q.Title;
                string capturedFmt = opt.FormattedValue;
                radio.IsCheckedChanged += (_, _) =>
                {
                    if (radio.IsChecked == true && !isBusy)
                    {
                        selectedValues[capturedQId] = capturedVal;
                        customBox.Text = capturedVal.ToString("0.##", CultureInfo.InvariantCulture);
                        RefreshAdjustmentPreview(extraResidualBanner: null);
                        OnStatusReported?.Invoke(new StatusReport($"{capturedTitle}: selected {capturedFmt}."));
                    }
                };
                interactiveControls.Add(radio);
                optionsGroup.Children.Add(radio);
            }

            var customRow = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            customRow.Bind(StackPanel.SpacingProperty, customRow.GetResourceObservable("StackGap2"));
            var customLabel = new TextBlock
            {
                Text = $"Custom ({q.UnitLabel}):",
                VerticalAlignment = VerticalAlignment.Center,
                Classes = { "pnl-note" }
            };
            var applyCustomBtn = new Button
            {
                Name = $"GrillApplyCustomButton_{qIdx}",
                Content = "Set value"
            };
            applyCustomBtn.Bind(MinHeightProperty, applyCustomBtn.GetResourceObservable("CompactTargetSize"));
            applyCustomBtn.Bind(PaddingProperty, applyCustomBtn.GetResourceObservable("Space2"));
            AutomationProperties.SetName(applyCustomBtn, $"Set custom value for {q.Title}");
            ToolTip.SetTip(applyCustomBtn, $"Use the typed custom {q.UnitLabel} value for this step");

            string qIdForCustom = q.QuestionId;
            double minCustom = q.MinCustomValue;
            double maxCustom = q.MaxCustomValue;
            string unitLbl = q.UnitLabel;
            string titleForCustom = q.Title;
            var qOptionsRef = q.Options;
            void CommitCustomText()
            {
                if (isBusy) return;
                string raw = (customBox.Text ?? "").Trim().Replace('−', '-');
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && double.IsFinite(parsed))
                {
                    double clamped = Math.Clamp(parsed, minCustom, maxCustom);
                    selectedValues[qIdForCustom] = clamped;
                    var radios = optionsGroup.Children.OfType<RadioButton>().ToArray();
                    for (int rIdx = 0; rIdx < radios.Length && rIdx < qOptionsRef.Count; rIdx++)
                        radios[rIdx].IsChecked = Math.Abs(qOptionsRef[rIdx].NumericValue - clamped) <= 1e-6;
                    customBox.Text = clamped.ToString("0.##", CultureInfo.InvariantCulture);
                    RefreshAdjustmentPreview(extraResidualBanner: null);
                    OnStatusReported?.Invoke(new StatusReport($"{titleForCustom}: custom value set to {clamped.ToString("0.##", CultureInfo.InvariantCulture)} {unitLbl}."));
                }
            }
            applyCustomBtn.Click += (_, _) => CommitCustomText();
            customBox.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    CommitCustomText();
                    e.Handled = true;
                }
            };

            interactiveControls.Add(customBox);
            interactiveControls.Add(applyCustomBtn);
            customRow.Children.Add(customLabel);
            customRow.Children.Add(customBox);
            customRow.Children.Add(applyCustomBtn);

            cardStack.Children.Add(optionsGroup);
            cardStack.Children.Add(customRow);
            card.Child = cardStack;
            questionsStack.Children.Add(card);
        }
    }

    private void RefreshAdjustmentPreview(string? extraResidualBanner)
    {
        if (currentInput is null || currentPlan is null) return;
        var adj = InfeasibleParameterGriller.CompileAdjustment(currentInput, GatherChoices());
        previewSummaryBlock.Text = adj.SummaryLine;

        var warnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(extraResidualBanner))
            warnings.Add(extraResidualBanner!.Trim());
        warnings.AddRange(adj.RemainingConflictWarnings);

        if (warnings.Count > 0)
        {
            residualWarningBlock.Text = string.Join(" ", warnings);
            residualWarningBorder.IsVisible = true;
        }
        else
        {
            residualWarningBlock.Text = "";
            residualWarningBorder.IsVisible = false;
        }
    }
}
