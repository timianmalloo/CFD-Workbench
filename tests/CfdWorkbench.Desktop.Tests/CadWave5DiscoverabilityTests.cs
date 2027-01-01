using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Panes;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

public static class CadWave5DiscoverabilityTests
{
    public static void Run()
    {
        DesktopChecks.Check("Wave5Cad_EnabledTipsSurviveRefreshAndLimits", () => WithFoil((controller, host, window) =>
        {
            var area = host.ModelView;
            var fit = area.FindControl<Button>("NavFitButton")!;
            host.RefreshPanes();
            if (!fit.IsEnabled || !Tip(fit).Contains("Ctrl+0", StringComparison.Ordinal))
                throw new InvalidOperationException("Fit lost its shortcut after refresh");
            area.FindControl<Border>("PlanContent")!.Width = 480;
            Settle(window);
            var navbar = area.FindControl<Border>("Navbar")!;
            double clearance = navbar.Bounds.Height + navbar.Margin.Bottom;
            if (!(((Control)area.TracingStrip.Parent!).Margin.Bottom >= clearance) || !(area.RebuildPanel.Margin.Bottom >= clearance))
                throw new InvalidOperationException($"Narrow toolbar needs {clearance} px below the tracing strip and rebuild panel");

            controller.CombVisible = true;
            var plate = area.CombPlate;
            plate.SetWidth(800);
            plate.Refresh();
            var denser = plate.FindControl<Button>("DenserButton")!;
            while (controller.CanStepDensity(true)) controller.StepCombDensity(true);
            string limit = Tip(denser);
            controller.StepCombDensity(false);
            plate.Refresh();
            if (!limit.Contains("Densest", StringComparison.Ordinal) || Tip(denser) == limit)
                throw new InvalidOperationException("Density limit did not restore the action tooltip");
            foreach (string name in new[] { "Smaller", "Larger", "Auto", "Sparser", "Denser", "Summary" })
                Tip(plate.FindControl<Button>(name + "Button")!);
            var cameras = new View3d().Children.OfType<Button>().ToArray();
            if (cameras.Length < 10) throw new InvalidOperationException("Missing cube buttons");
            foreach (var camera in cameras) Tip(camera);
            var point = new PointRef("leading", controller.Planform!.Leading.Points[1].Id);
            foreach (var item in PointContextMenu.BuildItems(host, point).OfType<MenuItem>())
            {
                Tip(item);
                foreach (var child in item.Items.OfType<MenuItem>()) Tip(child);
            }
        }));

        DesktopChecks.Check("Wave5Cad_Handoffs", () => WithFoil((controller, host, window) =>
        {
            void Press(Control root, string name)
            {
                var button = root.FindControl<Button>(name) ?? throw new InvalidOperationException(name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PropertiesViewTests.WaitIdle(controller, window);
            }
            Press(host.ModelView, "NavbarStudioReturnButton");
            if (!host.IsStudioActive) throw new InvalidOperationException("Studio did not open");
            host.SwitchToManualArea(WorkbenchArea.Cad);
            Press(host.ModelView, "NavbarEvaluateButton");
            if (!controller.IsAnalysis) throw new InvalidOperationException("Analysis did not open");
            DesktopChecks.PumpToCompletion(host.OpenCadAtStationAsync(1, true), "edit tip", TimeSpan.FromSeconds(15));
            Settle(window);
            var editor = host.ModelView.FindControl<SectionEditorView>("SectionModeEditor")!;
            Sweep(editor);
            Cards(editor, "section.thickness-x2", "section.station-scope", "section.aft-loading");
            Press(editor, "EvaluateSectionButton");
            if (controller.Section != null || !controller.IsAnalysis || !host.BottomPanelShown ||
                host.AnalysisPanel.PanelTabs.SelectedItem != host.AnalysisPanel.FindControl<TabItem>("SectionTab"))
                throw new InvalidOperationException("Section analysis did not open");

            DesktopChecks.PumpToCompletion(host.OpenCadAtStationAsync(0, true), "edit root", TimeSpan.FromSeconds(15));
            int revision = controller.CurrentRevisionOrdinal;
            Pump(host.ApplySectionStepAsync(new SectionStep.MakeUnique()));
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (controller.Section is { Assessment: null } && deadline.Elapsed < TimeSpan.FromSeconds(10))
                Settle(window);
            if (controller.Section is not { IsDirty: true, CanFinish: true })
                throw new InvalidOperationException("Expected a finishable edit");
            Press(editor, "SectionStudioReturnButton");
            if (!host.IsStudioActive || controller.Section != null || controller.CurrentRevisionOrdinal != revision + 1)
                throw new InvalidOperationException("Studio did not receive the edited section");
        }));

        DesktopChecks.Check("Wave5Cad_VisibleControlsAndOfflineCards", () => WithFoil((controller, host, window) =>
        {
            Sweep(host.ModelView);
            host.ShowPane("layers");
            Settle(window);
            Sweep(host.Layers);
            Cards(host.Layers, "section.cp-envelope");
            var layerHelp = host.Layers.GetVisualDescendants().OfType<ExplainFlyoutButton>().Single();
            var ask = layerHelp.BuildFlyoutCard().GetVisualDescendants().OfType<Button>().Single();
            ask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PropertiesViewTests.WaitIdle(controller, window);
            if (!host.IsStudioActive || !host.StudioView.StreamEntries.Any(entry =>
                entry.Kind == "explain-offline" && entry.CommandOrPrompt.Contains(layerHelp.Topic.Title, StringComparison.Ordinal)))
                throw new InvalidOperationException("Layer help did not run the requested offline explanation");
            host.SwitchToManualArea(WorkbenchArea.Cad);
            var properties = new PropertiesPane();
            var points = new PointsPane();
            var browser = new BrowserPane();
            properties.Bind(controller);
            points.Bind(controller);
            browser.Bind(controller);
            controller.CombVisible = true;
            var comb = new CombPlate { Controller = controller };
            var rebuild = new RebuildPopover();
            var preview = new Window { Width = 900, Height = 800 };
            try
            {
                preview.Show();
                foreach (var pane in new UserControl[] { new StartView(), properties, points, browser, comb, rebuild })
                {
                    preview.Content = pane;
                    Settle(preview);
                    if (pane == properties)
                    {
                        properties.FindControl<ToggleButton>("HowMeasuredButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        PropertiesViewTests.WaitIdle(controller, preview);
                    }
                    Sweep(pane);
                    if (pane == properties) Cards(properties, "cad.aspect-ratio", "cad.span", "cad.projected-area",
                        "cad.taper-ratio", "cad.quarter-chord-sweep", "cad.anhedral-dihedral", "cad.washout-twist",
                        "section.thickness-ratio", "cad.tip-corners");
                    if (pane == points) Cards(points, "cad.anchor-vs-control");
                    if (pane == browser) Cards(browser, "cad.compatible-loft");
                    if (pane == comb) Cards(comb, "cad.curvature-comb");
                    if (pane == rebuild) Cards(rebuild, "cad.rebuild-curve");
                }
            }
            finally { preview.Close(); }
        }));
    }

    private static void WithFoil(Action<WorkbenchController, ShellHost, Window> check)
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1440, Height = 900 };
        try
        {
            window.Show();
            DesktopChecks.PumpToCompletion(controller.OpenExampleAsync(), "example", TimeSpan.FromSeconds(15));
            host.SwitchToManualArea(WorkbenchArea.Cad);
            Settle(window);
            check(controller, host, window);
        }
        finally { window.Close(); }
    }

    private static string Tip(Control control)
    {
        if (ToolTip.GetTip(control) is not string tip || string.IsNullOrWhiteSpace(tip) || !Lab01CopyLint.CheckText(tip).Passed)
            throw new InvalidOperationException($"Missing or unsafe tip on {control.GetType().Name} {control.Name} {AutomationProperties.GetName(control)}");
        if (control is Button && string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)))
            throw new InvalidOperationException($"Missing accessible name for {tip}");
        return tip;
    }

    private static void Sweep(Control root)
    {
        var controls = root.GetVisualDescendants().OfType<Control>()
            .Where(c => c.IsEffectivelyVisible && c is Button or ComboBox or TextBox or ListBox)
            .ToArray();
        if (controls.Length == 0) throw new InvalidOperationException($"Empty surface: {root.GetType().Name}");
        foreach (var control in controls) Tip(control);
    }

    private static void Cards(Control root, params string[] topics)
    {
        foreach (var id in topics)
        {
            var button = root.GetVisualDescendants().OfType<ExplainFlyoutButton>().FirstOrDefault(b => b.TopicId == id)
                ?? throw new InvalidOperationException($"Missing {id} on {root.GetType().Name}");
            if (!button.IsEffectivelyVisible) throw new InvalidOperationException($"Hidden topic {id}");
            var texts = button.BuildFlyoutCard().GetVisualDescendants().OfType<TextBlock>().ToArray();
            foreach (var name in new[] { "ExplainWhatText", "ExplainWhyText", "ExplainHowText" })
                if (!texts.Any(t => t.Name == name && !string.IsNullOrWhiteSpace(t.Text)))
                    throw new InvalidOperationException($"{id} lacks {name}");
        }
    }
}
