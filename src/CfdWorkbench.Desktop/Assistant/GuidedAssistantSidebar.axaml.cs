using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Desktop.Assistant;

/// <summary>
/// The guided sidebar (W4, Ruling 311 Q6): the single CAD assistant entry. A presenter over <see cref="AssistantComponent"/>: it
/// shows the key and eval state (GAI-01a), takes a prompt, opens the consent preview, and applies an accepted geometry edit as one
/// undo step. It holds no assistant state of its own.
/// </summary>
public partial class GuidedAssistantSidebar : UserControl
{
    private AssistantComponent? component;
    private bool busy;

    public event Action? ConfigureKeyRequested;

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

        ConfigureKeyButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        OpenSettingsButton.Click += (_, _) => ConfigureKeyRequested?.Invoke();
        SubmitButton.Click += (_, _) => Submit();
        PromptBox.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            args.Handled = true;
            Submit();
        };
        Refresh();
    }

    /// <summary>The last submission, so a check can await the whole prompt → consent → apply flow it started with a click.</summary>
    internal Task? PendingSubmission { get; private set; }

    /// <summary>How the consent dialog is shown. A check replaces it to drive the real dialog without a nested modal loop.</summary>
    internal Func<AssistantConsentPreviewDialog, Window, Task> ShowConsent { get; set; } = (dialog, owner) => dialog.ShowDialog(owner);

    public void Bind(AssistantComponent? assistant)
    {
        component = assistant;
        Refresh();
    }

    /// <summary>Reads the key, the eval receipt and today's usage from the hub (GAI-01a).</summary>
    public void Refresh()
    {
        var hub = component?.Hub;
        bool hasKey = hub?.HasApiKey == true;
        bool evaluated = hub?.Eligibility.ProposalsEnabled == true;
        bool ready = hasKey && evaluated;

        ConfigureKeyButton.IsVisible = !hasKey;
        OpenSettingsButton.IsVisible = hasKey && !evaluated;
        PromptBox.IsEnabled = ready && !busy;
        SubmitButton.IsEnabled = ready && !busy;

        UsageChipBorder.IsVisible = hub is not null;
        if (hub is not null)
            UsageChipText.Text = AssistantCopy.DailyUsageChip(hub.DailyRequestsUsedUtc, hub.CurrentSettings.DailyRequestCap);

        if (!hasKey)
        {
            StatusBadgeText.Text = AssistantCopy.BadgeNoKey;
            StatusDetailText.Text = AssistantCopy.NoKeyNotice;
            StatusDetailText.IsVisible = true;
        }
        else if (!evaluated)
        {
            StatusBadgeText.Text = AssistantCopy.UnevaluatedOnThisModel;
            StatusDetailText.Text = AssistantCopy.UnevaluatedDetail(AssistantEvalSuite.EvalThresholdsVersion);
            StatusDetailText.IsVisible = true;
        }
        else
        {
            StatusBadgeText.Text = $"Ready · {hub!.CurrentSettings.ModelId}";
            StatusDetailText.IsVisible = false;
        }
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

    private void Submit()
    {
        string prompt = (PromptBox.Text ?? "").Trim();
        if (busy || prompt.Length == 0 || component is null) return;
        PendingSubmission = SubmitAsync(component, prompt);
    }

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
                ShowFeedback(preparation.Preview.Message ?? AssistantCopy.NoKeyNotice);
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
                FocusPrompt();
                return;
            }
            if (dialog.Accepted && dialog.ExecutionResult?.Validation?.GeometryEdit is GeometryEditDraftSpec edit)
                ShowFeedback(AssistantComponent.ApplyFeedback(await assistant.ApplyGeometryEditAsync(edit)));
        }
        finally
        {
            busy = false;
            Refresh();
            FocusEntry();
        }
    }
}
