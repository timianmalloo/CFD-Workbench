namespace CfdWorkbench.Desktop.Studio;

/// <summary>The side pane's three charts, one shown at a time (Ruling 350 B).</summary>
public enum SidePaneChart
{
    RunCurves,
    SpeedCurve,
    Pressure,
}

/// <summary>
/// Ruling 350 B: the side pane shows one chart at a time, picked by a segmented selector at its top (Run curves | Speed curve | Pressure at
/// the slice). Each chart keeps its own empty note. Data that arrives selects its chart once per run, and only while the designer has not
/// picked a chart since the run started: arriving data never takes the view away from a chart the designer picked.
/// </summary>
public partial class StudioWorkspaceView
{
    /// <summary>The chart the side pane shows now.</summary>
    public SidePaneChart ShownSidePaneChart { get; private set; } = SidePaneChart.RunCurves;

    /// <summary>True once the designer picked a chart since the current run started (or since the view opened, before any run).</summary>
    private bool sidePaneChosenByDesigner;

    /// <summary>The kinds of data that already selected their chart in this run: each selects it once, so a sweep does not flip the pane per case.</summary>
    private readonly HashSet<SidePaneChart> sidePaneArrived = [];

    private void WireSidePaneSelector()
    {
        SidePaneRunCurvesButton.Click += (_, _) => SelectSidePaneChart(SidePaneChart.RunCurves, byDesigner: true);
        SidePaneSpeedCurveButton.Click += (_, _) => SelectSidePaneChart(SidePaneChart.SpeedCurve, byDesigner: true);
        SidePanePressureButton.Click += (_, _) => SelectSidePaneChart(SidePaneChart.Pressure, byDesigner: true);
        SelectSidePaneChart(ShownSidePaneChart, byDesigner: false);
    }

    /// <summary>A run starts: the designer's earlier pick no longer holds, and each kind of data may select its chart again.</summary>
    private void BeginSidePaneRun()
    {
        sidePaneChosenByDesigner = false;
        sidePaneArrived.Clear();
    }

    /// <summary>Data for <paramref name="chart"/> arrived: it selects its chart the first time in this run, unless the designer picked one.</summary>
    private void ShowSidePaneChartOnArrival(SidePaneChart chart)
    {
        if (!sidePaneArrived.Add(chart) || sidePaneChosenByDesigner) return;
        SelectSidePaneChart(chart, byDesigner: false);
    }

    private void SelectSidePaneChart(SidePaneChart chart, bool byDesigner)
    {
        if (byDesigner) sidePaneChosenByDesigner = true;
        ShownSidePaneChart = chart;
        SidePaneRunCurvesGroup.IsVisible = chart == SidePaneChart.RunCurves;
        SidePaneSpeedCurveGroup.IsVisible = chart == SidePaneChart.SpeedCurve;
        SidePanePressureGroup.IsVisible = chart == SidePaneChart.Pressure;
        // A click on the shown option would uncheck it: the selector always reads back the chart shown.
        SidePaneRunCurvesButton.IsChecked = chart == SidePaneChart.RunCurves;
        SidePaneSpeedCurveButton.IsChecked = chart == SidePaneChart.SpeedCurve;
        SidePanePressureButton.IsChecked = chart == SidePaneChart.Pressure;
    }
}
