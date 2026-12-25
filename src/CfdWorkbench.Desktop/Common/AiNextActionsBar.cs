using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace CfdWorkbench.Desktop.Common;

/// <summary>One clickable follow-up action rendered inside an <see cref="AiNextActionsBar"/>.</summary>
public sealed record AiNextActionItem(
    string Label,
    string Tooltip,
    Action OnClick,
    bool IsPrimary = false);

/// <summary>
/// Universal terminal follow-up bar rendered at the end of every AI workflow endpoint across Studio,
/// AI Notebook, Guided Assistant, Run failure explain, and Results Q&amp;A—whether settled, infeasible/all-vetoed,
/// degraded/offline, refused, or cancelled.
/// Header uses <c>"Next actions"</c> (obeying LAB copy discipline), zero <c>LiveSetting</c>, zero <c>event</c> keywords.
/// </summary>
public sealed class AiNextActionsBar : Border
{
    private readonly TextBlock headerBlock;
    private readonly TextBlock diagnosisBlock;
    private readonly WrapPanel actionsWrap;
    private readonly List<Button> actionButtons = [];

    public AiNextActionsBar()
    {
        Name = "AiNextActionsBar";
        IsVisible = false;

        this.Bind(PaddingProperty, this.GetResourceObservable("Space2"));
        this.Bind(CornerRadiusProperty, this.GetResourceObservable("RoundedSm"));
        this.Bind(BorderThicknessProperty, this.GetResourceObservable("HairlineThickness"));
        this.Bind(BorderBrushProperty, this.GetResourceObservable("LineBrush"));
        this.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceSoftBrush"));

        headerBlock = new TextBlock
        {
            Name = "NextActionsHeaderText",
            Text = "Next actions",
            Classes = { "pnl-head" }
        };

        diagnosisBlock = new TextBlock
        {
            Name = "NextActionsDiagnosisText",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "pnl-cell" }
        };

        actionsWrap = new WrapPanel
        {
            Name = "NextActionsButtonWrap",
            Classes = { "toolbar-wrap" }
        };

        var root = new StackPanel();
        root.Bind(StackPanel.SpacingProperty, root.GetResourceObservable("StackGap1"));
        root.Children.Add(diagnosisBlock);
        root.Children.Add(headerBlock);
        root.Children.Add(actionsWrap);

        Child = root;
    }

    public IReadOnlyList<Button> ActionButtons => actionButtons;

    public string? Diagnosis =>
        diagnosisBlock.IsVisible && !string.IsNullOrWhiteSpace(diagnosisBlock.Text)
            ? diagnosisBlock.Text
            : null;

    public void Clear()
    {
        actionButtons.Clear();
        actionsWrap.Children.Clear();
        diagnosisBlock.Text = "";
        diagnosisBlock.IsVisible = false;
        IsVisible = false;
    }

    public void BindActions(IReadOnlyList<AiNextActionItem>? actions, string? diagnosis = null)
    {
        actionButtons.Clear();
        actionsWrap.Children.Clear();

        bool hasDiagnosis = !string.IsNullOrWhiteSpace(diagnosis);
        diagnosisBlock.Text = hasDiagnosis ? diagnosis!.Trim() : "";
        diagnosisBlock.IsVisible = hasDiagnosis;

        if (actions is { Count: > 0 })
        {
            for (int i = 0; i < actions.Count; i++)
            {
                var item = actions[i];
                if (string.IsNullOrWhiteSpace(item.Label))
                    continue;
                var button = new Button
                {
                    Name = $"NextActionButton_{i}",
                    Content = item.Label.Trim()
                };
                button.Bind(MinHeightProperty, button.GetResourceObservable("CompactTargetSize"));
                button.Bind(PaddingProperty, button.GetResourceObservable("Space2"));
                if (item.IsPrimary)
                    button.Classes.Add("primary");
                string tip = string.IsNullOrWhiteSpace(item.Tooltip) ? item.Label.Trim() : item.Tooltip.Trim();
                AutomationProperties.SetName(button, item.Label.Trim());
                ToolTip.SetTip(button, tip);
                var handler = item.OnClick;
                button.Click += (_, _) => handler?.Invoke();
                actionButtons.Add(button);
                actionsWrap.Children.Add(button);
            }
        }

        headerBlock.IsVisible = actionButtons.Count > 0;
        IsVisible = hasDiagnosis || actionButtons.Count > 0;
    }
}
