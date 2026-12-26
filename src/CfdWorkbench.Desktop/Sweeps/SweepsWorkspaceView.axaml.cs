using Avalonia.VisualTree;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Analysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace CfdWorkbench.Desktop.Sweeps;

public partial class SweepsWorkspaceView : UserControl
{
    private SweepController? controller;
    private bool syncingPicker;

    public SweepsWorkspaceView()
    {
        InitializeComponent();
        SweepsUnitsToggleButton.Click += (_, _) =>
        {
            if (controller is null) return;
            var next = controller.DisplayUnits == Units.Metric ? Units.Imperial : Units.Metric;
            if (controller.Workbench is { } owner) owner.AnalysisUnits = next;
            else controller.SetDisplayUnits(next);
        };
        StudioButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.SwitchToStudio();
        CadButton.Click += (_, _) => this.FindAncestorOfType<ShellHost>()?.SwitchToManualArea(WorkbenchArea.Cad);
        VerifyButton.Click += (_, _) =>
        {
            if (this.FindAncestorOfType<ShellHost>() is not { } host) return;
            if (controller?.SelectedExperiment?.Experiment is { } study &&
                controller.CurrentProjection()?.Cases.ElementAtOrDefault(controller.SelectedCaseIndex) is { AlphaDeg: { } alpha } sample)
                host.Controller.SetAnalysisConditions(OperatingPoints.Custom(sample.SpeedMetersPerSecond, alpha, sample.HRefMeters),
                    study.Definition.Water);
            host.OpenRunForSample();
        };
        SubTabSetupButton.Click += (_, _) => controller?.SetSubTab(SweepSubTab.ExperimentSetup);
        SubTabRunButton.Click += (_, _) => controller?.SetSubTab(SweepSubTab.LocalRun);
        SubTabResultsButton.Click += (_, _) => controller?.SetSubTab(SweepSubTab.Results);
        SubTabOptimizeButton.Click += (_, _) => controller?.SetSubTab(SweepSubTab.Optimize);
        ExperimentPicker.SelectionChanged += (_, _) =>
        {
            if (syncingPicker || controller is null) return;
            if (ExperimentPicker.SelectedItem is ComboBoxItem { Tag: string id })
                controller.SelectExperiment(id);
        };
    }

    public ExperimentSetupView ExperimentSetup => SetupView;
    public LocalRunView LocalRun => RunView;
    public SweepResultsView Results => ResultsView;
    public OptimizeWorkspaceView Optimize => OptimizeView;

    public void Bind(SweepController? next)
    {
        if (next is not null && this.FindAncestorOfType<ShellHost>()?.Controller is { } owner && owner.Sweeps == next)
            next.BindWorkbench(owner);
        if (ReferenceEquals(controller, next)) { Refresh(); return; }
        if (controller is not null) controller.Changed -= OnControllerChanged;
        controller = next;
        if (controller is not null) controller.Changed += OnControllerChanged;
        SetupView.Bind(controller);
        RunView.Bind(controller);
        ResultsView.Bind(controller);
        OptimizeView.Bind(controller);
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (controller is not null) controller.Changed -= OnControllerChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnControllerChanged()
    {
        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else Dispatcher.UIThread.Post(Refresh, DispatcherPriority.Background);
    }

    public void Refresh()
    {
        if (controller is null) return;
        Analysis.ConditionsBand.UpdateUnitsButton(SweepsUnitsToggleButton, controller.UnitPreferences);
        SubTabSetupButton.IsChecked = controller.ActiveSubTab == SweepSubTab.ExperimentSetup;
        SubTabRunButton.IsChecked = controller.ActiveSubTab == SweepSubTab.LocalRun;
        SubTabResultsButton.IsChecked = controller.ActiveSubTab == SweepSubTab.Results;
        SubTabOptimizeButton.IsChecked = controller.ActiveSubTab == SweepSubTab.Optimize;

        SetupView.IsVisible = controller.ActiveSubTab == SweepSubTab.ExperimentSetup;
        RunView.IsVisible = controller.ActiveSubTab == SweepSubTab.LocalRun;
        ResultsView.IsVisible = controller.ActiveSubTab == SweepSubTab.Results;
        OptimizeView.IsVisible = controller.ActiveSubTab == SweepSubTab.Optimize;

        syncingPicker = true;
        try
        {
            var list = controller.Experiments;
            ExperimentPicker.Items.Clear();
            string? selectedId = controller.SelectedExperiment?.Experiment.Id;
            int selIndex = -1;
            for (int i = 0; i < list.Count; i++)
            {
                var exp = list[i].Experiment;
                ExperimentPicker.Items.Add(new ComboBoxItem { Content = $"{exp.Name} (v{exp.Version})", Tag = exp.Id });
                if (exp.Id == selectedId) selIndex = i;
            }
            ExperimentPicker.SelectedIndex = selIndex;
            ExperimentPicker.IsEnabled = list.Count > 0;
        }
        finally { syncingPicker = false; }

        if (controller.ActiveSubTab == SweepSubTab.ExperimentSetup) SetupView.Refresh();
        if (controller.ActiveSubTab == SweepSubTab.LocalRun) RunView.Refresh();
        if (controller.ActiveSubTab == SweepSubTab.Results) ResultsView.Refresh();
        if (controller.ActiveSubTab == SweepSubTab.Optimize) OptimizeView.Refresh();
    }
}
