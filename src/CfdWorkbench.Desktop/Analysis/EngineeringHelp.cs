using Avalonia.Controls;
using Avalonia.VisualTree;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Analysis;

internal static class EngineeringHelp
{
    public static ExplainFlyoutButton Create(string topicId, Func<string?>? context = null)
    {
        var button = new ExplainFlyoutButton(topicId, liveContextProvider: context);
        // Refresh eligibility on every opening so a settings change never requires a new view.
        button.ExplainFlyout.Opening += (_, _) =>
        {
            var host = button.FindAncestorOfType<ShellHost>();
            button.OnAskAiDeeper = host?.Controller.Assistant.IsReadyForProposals == true
                ? topic =>
                {
                    host.SwitchToManualArea(WorkbenchArea.Analysis);
                    host.AnalysisPanel.AskAbout(topic.Title);
                }
                : null;
            button.ExplainFlyout.Content = button.BuildFlyoutCard();
        };
        return button;
    }

    public static void Add(Panel row, string label, string topicId)
    {
        row.Children.Add(new TextBlock
        {
            Text = label, Classes = { "pnl-cell" }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        });
        row.Children.Add(Create(topicId));
    }

    public static void Describe(AssistantPromptBar bar)
    {
        ToolTip.SetTip(bar.FindControl<Button>("ConfigureKeyButton")!, "Set up an API key in assistant settings");
        ToolTip.SetTip(bar.FindControl<Button>("OpenSettingsButton")!, "Review provider and usage settings");
        ToolTip.SetTip(bar.FindControl<TextBox>("PromptBox")!, "Enter a question or describe the proposed inputs");
        ToolTip.SetTip(bar.FindControl<Button>("SubmitButton")!, "Review the prompt and shared context before sending");
    }
}
