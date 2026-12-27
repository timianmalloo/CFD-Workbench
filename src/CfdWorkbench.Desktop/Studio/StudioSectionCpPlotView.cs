using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Analysis;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// The section pressure at the slice for the Studio side pane (US-7): one plot, Cp against x/c drawn suction up, with the solved
/// wall pressure (CFD) and the product's own section method at the same station (local), each side its own labelled line, and the
/// legend under it. Mount it and call <see cref="Show"/> whenever the slice moves; build <see cref="CreateLocalSolver"/> once per flow
/// result and take the local curve at each slice from <see cref="LocalAt"/>.
/// </summary>
public sealed class StudioSectionCpPlotView : StackPanel
{
    private readonly SectionChartView chart = new() { Name = "SectionCpChart", Height = 200 };
    private readonly TextBlock legend = new() { Name = "SectionCpLegend", TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };

    public StudioSectionCpPlotView()
    {
        Name = "StudioSectionCpPlot";
        Orientation = Orientation.Vertical;
        Spacing = 4;
        Children.Add(chart);
        Children.Add(legend);
        IsVisible = false;
    }

    /// <summary>The chart model as shown, or null when nothing is shown.</summary>
    public ChartModel? Model => chart.Model;

    /// <summary>The chart view, for a check of what it drew.</summary>
    public SectionChartView Chart => chart;

    /// <summary>The legend under the plot as shown.</summary>
    public string LegendText => legend.Text ?? "";

    /// <summary>Shows the slice: its CFD or Live GPU preview lines, and the local lines when <paramref name="local"/> is given (otherwise why not).</summary>
    public void Show(FlowSectionSlice slice, PanelResult? local, string? localUnavailable = null, bool isLiveGpuPreview = false)
    {
        ArgumentNullException.ThrowIfNull(slice);
        var model = StudioFlowCharts.SectionCp(slice, local, localUnavailable, isLiveGpuPreview);
        chart.Model = model;
        legend.Text = model.Legend;
        IsVisible = true;
    }

    /// <summary>Hides the plot (no flow result is open).</summary>
    public void Clear()
    {
        chart.Model = null;
        legend.Text = "";
        IsVisible = false;
    }

    /// <summary>The local solver for a flow result, off the UI thread (the lattice runs once, seconds); null with the reason when it cannot be built.</summary>
    public static Task<(StudioFlowCharts.LocalSectionSolver? Solver, string? Unavailable)> CreateLocalSolver(byte[] foilDsl, FlowArtifactProvenance at,
        CancellationToken cancellation = default) =>
        Task.Run<(StudioFlowCharts.LocalSectionSolver?, string?)>(() =>
        {
            try { return (new StudioFlowCharts.LocalSectionSolver(foilDsl, at, cancellation), null); }
            catch (CfdWorkbench.Core.ContractError error) { return (null, error.Reason); }
        }, cancellation);

    /// <summary>The local curve at a slice from a built solver; null with the reason when the section cannot be solved.</summary>
    public static (PanelResult? Local, string? Unavailable) LocalAt(StudioFlowCharts.LocalSectionSolver solver, double eta)
    {
        ArgumentNullException.ThrowIfNull(solver);
        try { return (solver.At(eta).Estimate.Panel, null); }
        catch (CfdWorkbench.Core.ContractError error) { return (null, error.Reason); }
    }
}
