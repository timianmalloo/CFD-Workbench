using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Desktop.CfdRun;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>FR-213: says that no solver is ready, above the setup's first question, with the way to set one up. Hidden when one is.</summary>
public sealed class SolverNotReadyNotice : StackPanel
{
    private readonly TextBlock reason = new() { Classes = { "pnl-note" }, TextWrapping = TextWrapping.Wrap };

    public SolverNotReadyNotice()
    {
        IsVisible = false;
        var open = new Button { Content = StudioCopy.OpenSolverSetupLabel, Classes = { "cli-term-action" }, HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(open, StudioCopy.OpenSolverSetupTip);
        open.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.OpenSolverSetup();
        Children.Add(reason);
        Children.Add(open);
    }

    /// <summary>The sentence shown, or null when a solver is ready.</summary>
    public string? Reason { get; private set; }

    public void Show(CfdSubstrateRefusal? refusal)
    {
        Reason = refusal is { } why ? RunCopy.Refusal(why) : null;
        reason.Text = Reason;
        IsVisible = Reason is not null;
    }
}
