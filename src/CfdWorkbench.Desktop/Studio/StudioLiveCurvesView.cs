using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Desktop.Analysis;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// The live run curves for the Studio side pane (US-6): residuals on a log scale, Cl and Cd by iteration, drawn by the product's
/// chart view from the frames of <see cref="StudioInSituStreamer"/>. The status line above them reads
/// <see cref="StudioFlowCharts.LiveLabel"/> until the run's converged label arrives (the mesh gate and the convergence check have
/// both passed); a run that ends without it says so. Mount it with <see cref="ApplyFrame"/> on each frame and <see cref="Complete"/>
/// when the run ends.
/// </summary>
public sealed class StudioLiveCurvesView : StackPanel
{
    private readonly TextBlock status = new() { Name = "LiveCurvesStatus", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock waiting = new() { Name = "LiveCurvesWaiting", TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
    private readonly SectionChartView[] charts =
    [
        new() { Name = "LiveResidualsChart", Height = 120 },
        new() { Name = "LiveClChart", Height = 96 },
        new() { Name = "LiveCdChart", Height = 96 },
    ];

    public const string LiveGpuInProgressLabel = "Live GPU LBM preview, in progress";
    public const string LiveGpuPausedLabel = "Live GPU LBM preview, paused";

    private bool ended;
    private string? convergedLabel;
    private string? customStatusLabel;

    public StudioLiveCurvesView()
    {
        Name = "StudioLiveCurves";
        Orientation = Orientation.Vertical;
        Spacing = 4;
        Children.Add(status);
        Children.Add(waiting);
        foreach (var chart in charts) Children.Add(chart);
        Refresh();
    }

    /// <summary>The data behind the curves, from the last frame.</summary>
    public FlowRunSeries Series { get; private set; } = FlowRunSeries.Empty;

    /// <summary>The status line as shown.</summary>
    public string StatusText => status.Text ?? "";

    /// <summary>The chart models as shown: residuals, Cl and Cd of a run, or the one density chart of the Live GPU tier.</summary>
    public IReadOnlyList<ChartModel> Models { get; private set; } = [];

    /// <summary>The chart views, for a check of what they drew.</summary>
    public IReadOnlyList<SectionChartView> Charts => charts;

    /// <summary>Shows one monitor frame. The status stays live: only <see cref="Complete"/> can end it.</summary>
    public void ApplyFrame(StudioStreamFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        customStatusLabel = null;
        Series = frame.Telemetry.Series;
        Refresh();
    }

    /// <summary>
    /// Plots the density change between frames of the GPU D3Q19 lattice, and no lift or drag (Ruling 385 D3), under an explicit
    /// preview status label so transient GPU exploration is never confused with 3D OpenFOAM convergence gates.
    /// </summary>
    public void ShowLiveGpuSeries(FlowRunSeries series, string statusLabel)
    {
        ArgumentNullException.ThrowIfNull(series);
        ended = false;
        convergedLabel = null;
        customStatusLabel = string.IsNullOrWhiteSpace(statusLabel) ? LiveGpuInProgressLabel : statusLabel;
        Series = series;
        Refresh();
    }

    /// <summary>The run ended: its converged label (null when the mesh gate or the convergence check did not pass).</summary>
    public void Complete(string? runConvergedLabel)
    {
        ended = true;
        convergedLabel = runConvergedLabel;
        customStatusLabel = null;
        Refresh();
    }

    /// <summary>Clears the curves for a new run.</summary>
    public void Reset()
    {
        ended = false;
        convergedLabel = null;
        customStatusLabel = null;
        Series = FlowRunSeries.Empty;
        Refresh();
    }

    private void Refresh()
    {
        string label = customStatusLabel ?? StudioFlowCharts.LiveStatus(ended, convergedLabel);
        status.Text = label;
        Models = customStatusLabel is null ? StudioFlowCharts.LiveCurves(Series, label) : StudioFlowCharts.LiveGpuCurve(Series, label);
        for (int i = 0; i < charts.Length; i++)
        {
            charts[i].IsVisible = i < Models.Count;
            if (i < Models.Count) charts[i].Model = Models[i];
        }
        string? unavailable = Models.Select(m => m.Unavailable).FirstOrDefault(u => u is not null);
        waiting.Text = unavailable ?? "";
        waiting.IsVisible = unavailable is not null;
    }
}
