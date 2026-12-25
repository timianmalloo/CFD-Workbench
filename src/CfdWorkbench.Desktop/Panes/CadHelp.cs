using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.VisualTree;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop;

internal static class CadHelp
{
    public static ExplainFlyoutButton Explain(string topic)
    {
        var button = new ExplainFlyoutButton(topic);
        button.AttachedToVisualTree += (_, _) =>
        {
            if (button.FindAncestorOfType<ShellHost>() is not { } host) return;
            button.OnAskAiDeeper = explanation =>
            {
                host.SwitchToStudio();
                _ = host.StudioView.ExecuteCommandAsync($"/explain \"{explanation.Title}\" --offline");
            };
        };
        button.DetachedFromVisualTree += (_, _) => button.OnAskAiDeeper = null;
        return button;
    }

    public static void AddToHeader(DockPanel header, string topic)
    {
        var button = Explain(topic);
        DockPanel.SetDock(button, Enum.Parse<Avalonia.Controls.Dock>("Right"));
        header.Children.Insert(0, button);
    }

    // Scrollbars generate these buttons when a pane overflows, including after a resize.
    public static void AddScrollTips(UserControl pane)
    {
        foreach (var direction in new[] { "Up", "Down", "Left", "Right" })
        foreach (var step in new[] { "Line", "Page" })
        {
            string name = $"PART_{step}{direction}Button";
            string tip = $"Scroll {direction.ToLowerInvariant()} one {step.ToLowerInvariant()}";
            pane.Styles.Add(new Style(selector => selector.OfType<RepeatButton>().Name(name))
            {
                Setters = { new Setter(ToolTip.TipProperty, tip) }
            });
        }
    }

    // Cache before the first disabled state. A reason must never become the next enabled tip.
    public static Dictionary<Button, object?> BaseTips(params Button[] buttons) =>
        buttons.ToDictionary(button => button, button => ToolTip.GetTip(button));
}
