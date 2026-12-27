using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CfdWorkbench.Persistence;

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
    internal const double MinFlowViewportWidth = 260.0;
    internal const double SidePaneKeyboardStepPx = 24.0;

    private double studioSidePaneWidth = DisplayPreferences.DefaultStudioSidePaneWidth;

    /// <summary>The requested Studio side-pane width in [220, 760] DIP.</summary>
    public double StudioSidePaneWidth => studioSidePaneWidth;

    /// <summary>The effective laid-out Studio side-pane width after dynamic viewport minimum-width clamping.</summary>
    public double EffectiveStudioSidePaneWidth => ComputeEffectiveSidePaneWidth(studioSidePaneWidth);

    /// <summary>Reports a Studio side-pane width change to persist in <c>cfdw-display</c>.</summary>
    public Action<double>? OnStudioSidePaneWidthChanged { get; set; }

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

    private void WireSidePaneSplitter()
    {
        FlowSidePaneSplitter.DragDelta += (_, _) =>
        {
            if (IsSidePaneCollapsed || ViewerBodyGrid.ColumnDefinitions.Count < 3) return;
            var col = ViewerBodyGrid.ColumnDefinitions[2];
            double dragged = col.Width.IsAbsolute ? col.Width.Value : col.ActualWidth;
            if (dragged <= 0) return;
            studioSidePaneWidth = DisplayPreferences.ClampStudioSidePaneWidth(dragged);
            ApplyEffectiveSidePaneWidth();
        };
        FlowSidePaneSplitter.DragCompleted += (_, _) =>
        {
            if (IsSidePaneCollapsed || ViewerBodyGrid.ColumnDefinitions.Count < 3) return;
            var col = ViewerBodyGrid.ColumnDefinitions[2];
            double dragged = col.Width.IsAbsolute ? col.Width.Value : col.ActualWidth;
            if (dragged <= 0) return;
            SetStudioSidePaneWidth(dragged);
        };
        FlowSidePaneSplitter.DoubleTapped += (_, e) =>
        {
            ResetStudioSidePaneWidth();
            e.Handled = true;
        };
        FlowSidePaneSplitter.AddHandler(KeyDownEvent, OnSidePaneSplitterKeyDown, RoutingStrategies.Tunnel);
        ViewerBodyGrid.SizeChanged += (_, _) =>
        {
            if (!IsSidePaneCollapsed)
                ApplyEffectiveSidePaneWidth();
        };
    }

    private void OnSidePaneSplitterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Home)
        {
            ResetStudioSidePaneWidth();
            e.Handled = true;
            return;
        }
        if (e.Key is not (Key.Left or Key.Right)) return;
        double current = EffectiveStudioSidePaneWidth;
        double next = e.Key == Key.Left ? current + SidePaneKeyboardStepPx : current - SidePaneKeyboardStepPx;
        SetStudioSidePaneWidth(next);
        e.Handled = true;
    }

    public void SetStudioSidePaneWidth(double width)
    {
        studioSidePaneWidth = DisplayPreferences.ClampStudioSidePaneWidth(width);
        ApplyEffectiveSidePaneWidth();
        OnStudioSidePaneWidthChanged?.Invoke(studioSidePaneWidth);
    }

    public void ResetStudioSidePaneWidth() =>
        SetStudioSidePaneWidth(DisplayPreferences.DefaultStudioSidePaneWidth);

    internal void ApplyRestoredSidePaneWidth(double width)
    {
        studioSidePaneWidth = DisplayPreferences.ClampStudioSidePaneWidth(width);
        ApplyEffectiveSidePaneWidth();
    }

    private double ComputeEffectiveSidePaneWidth(double desired)
    {
        double clamped = DisplayPreferences.ClampStudioSidePaneWidth(desired);
        double bodyWidth = ViewerBodyGrid.Bounds.Width;
        if (bodyWidth <= 0) return clamped;

        double splitterWidth = FlowSidePaneSplitter.Bounds.Width > 0 ? FlowSidePaneSplitter.Bounds.Width : 10.0;
        double maxForViewport = bodyWidth - splitterWidth - MinFlowViewportWidth;
        if (maxForViewport <= 0)
            return DisplayPreferences.MinStudioSidePaneWidth;
        if (maxForViewport < DisplayPreferences.MinStudioSidePaneWidth)
            return Math.Max(120.0, maxForViewport);
        return Math.Clamp(clamped, DisplayPreferences.MinStudioSidePaneWidth, Math.Min(DisplayPreferences.MaxStudioSidePaneWidth, maxForViewport));
    }

    private void ApplyEffectiveSidePaneWidth()
    {
        if (IsSidePaneCollapsed) return;
        double effective = ComputeEffectiveSidePaneWidth(studioSidePaneWidth);
        FlowSidePane.Width = effective;
        if (ViewerBodyGrid.ColumnDefinitions.Count >= 3)
            ViewerBodyGrid.ColumnDefinitions[2].Width = new GridLength(effective, GridUnitType.Pixel);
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

    // ---------------------------------------------------------------- Ruling 356 STU-SPLIT: the side pane collapses so the viewport is never crushed

    /// <summary>Below this viewer width the side pane collapses by itself (StudioViewerCollapseSideThreshold).</summary>
    internal const double StudioViewerCollapseSideThreshold = 640;

    /// <summary>FR-166: an auto-collapsed side pane reopens by itself only at this viewer width, so 641 → 639 → 641 never flips it twice.</summary>
    internal const double StudioViewerReopenSideThreshold = 664;

    /// <summary>The designer hid the pane: it stays hidden through any resize until the designer shows it.</summary>
    private bool sidePaneUserHidden;

    /// <summary>The designer showed the pane while the viewer is narrow: it stays shown until the viewer is wide again.</summary>
    private bool sidePaneUserShown;

    private bool sidePaneAutoHidden;

    /// <summary>True while the side pane is hidden, by the designer or because the viewer is narrow.</summary>
    public bool IsSidePaneCollapsed => !FlowSidePane.IsVisible;

    /// <summary>The compact chip: hides the side pane, or shows it again (overriding the narrow-viewer collapse).</summary>
    internal void ToggleSidePane()
    {
        if (IsSidePaneCollapsed) { sidePaneUserHidden = false; sidePaneUserShown = sidePaneAutoHidden; }
        else { sidePaneUserHidden = true; sidePaneUserShown = false; }
        ApplySidePaneVisibility();
    }

    /// <summary>FR-166: collapses below 640 and reopens at 664 or more; an explicit choice on the chip is never undone by an ordinary resize.</summary>
    internal void OnViewerWidthChanged(double width)
    {
        if (width <= 0) return;
        bool narrow = sidePaneAutoHidden ? width < StudioViewerReopenSideThreshold : width < StudioViewerCollapseSideThreshold;
        // Wide again, the automatic rule agrees with the designer's show, so the latch has nothing left to hold.
        if (!narrow) sidePaneUserShown = false;
        if (narrow == sidePaneAutoHidden)
        {
            if (!IsSidePaneCollapsed) ApplyEffectiveSidePaneWidth();
            return;
        }
        sidePaneAutoHidden = narrow;
        ApplySidePaneVisibility();
    }

    private void ApplySidePaneVisibility()
    {
        bool shown = !sidePaneUserHidden && (!sidePaneAutoHidden || sidePaneUserShown);
        FlowSidePane.IsVisible = shown;
        FlowSidePaneSplitter.IsVisible = shown;
        var cols = ViewerBodyGrid.ColumnDefinitions;
        if (cols.Count >= 3)
        {
            if (shown)
            {
                double effective = ComputeEffectiveSidePaneWidth(studioSidePaneWidth);
                FlowSidePane.Width = effective;
                cols[1].Width = GridLength.Auto;
                cols[2].Width = new GridLength(effective, GridUnitType.Pixel);
            }
            else
            {
                cols[1].Width = new GridLength(0, GridUnitType.Pixel);
                cols[2].Width = new GridLength(0, GridUnitType.Pixel);
            }
        }
        SidePaneToggleChip.IsChecked = shown;
        string label = shown ? StudioCopy.SidePaneHide : StudioCopy.SidePaneShow;
        SidePaneToggleChip.Content = label;
        AutomationProperties.SetName(SidePaneToggleChip, label);
    }
}
