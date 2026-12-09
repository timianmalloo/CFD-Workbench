using System.Reflection;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Shell;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// W4 track E (Ruling 310 D3, Ruling 311 Q6): the assistant leaves the controller for one component, and the guided sidebar is the
/// single CAD entry point. Registered from <c>--wave11-ai</c>; select them with <c>CFD_TEST_ONLY=GuidedE_</c>.
/// </summary>
public static class GuidedSidebarDesktopTests
{
    private const string ComponentTypeName = "CfdWorkbench.Desktop.Assistant.AssistantComponent";

    public static void Run()
    {
        DesktopChecks.Check("GuidedE_AssistantComponent_OwnsHubApplyPathAndDisposal_NoPartialController", ComponentOwnsAssistant);
        DesktopChecks.Check("GuidedE_SingleCadEntryPoint_SidebarNotPromptBar_NoKeyCard", SingleCadEntryPoint);
    }

    // E row item 1. Reflection keeps this check compiling on main, where it is red: the controller still owns the apply path.
    private static void ComponentOwnsAssistant()
    {
        var controllerType = typeof(WorkbenchController);
        string[] leftovers = controllerType.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(member => member.Name)
            .Where(name => name.Contains("AssistantGeometryEdit", StringComparison.Ordinal) || name == "OnAssistantStateChanged")
            .Distinct()
            .ToArray();
        Require(leftovers.Length == 0, $"the controller still owns assistant members: {string.Join(", ", leftovers)}");

        var componentProperty = controllerType.GetProperty("AssistantComponent")
            ?? throw new InvalidOperationException("the controller exposes no AssistantComponent");
        Require(componentProperty.PropertyType.FullName == ComponentTypeName,
            $"AssistantComponent is a {componentProperty.PropertyType.FullName}, not {ComponentTypeName}");
        foreach (string method in new[] { "PreviewGeometryEdit", "ApplyGeometryEditAsync", "PrepareCadPreviewAsync", "Dispose" })
            Require(componentProperty.PropertyType.GetMethod(method) is not null, $"AssistantComponent has no {method}");

        var controller = new WorkbenchController();
        object component = componentProperty.GetValue(controller)!;
        object? hub = component.GetType().GetProperty("Hub")?.GetValue(component);
        Require(ReferenceEquals(hub, controller.Assistant), "controller.Assistant is not the component's hub");
        controller.Dispose();
        Require(component.GetType().GetProperty("IsDisposed")?.GetValue(component) is true, "disposing the controller left the component live");

        string root = RepoRootFromSource();
        string[] partials = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("partial class WorkbenchController", StringComparison.Ordinal))
            .ToArray();
        Require(partials.Length == 0, $"WorkbenchController is split into partials: {string.Join(", ", partials)}");
    }

    // E row item 2 (Q6) and the GAI-01a no-key card on the sidebar.
    private static void SingleCadEntryPoint()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Settle(window);
            Pump(controller.OpenExampleAsync());
            Settle(window);

            var model = host.ModelView;
            var promptBars = model.GetLogicalDescendants().OfType<AssistantPromptBar>()
                // Q6 retires the CAD bar; the Analysis (AI-08) and Experiment (AI-09) bars are other areas' entries.
                .Where(bar => !bar.GetLogicalAncestors().Any(a => a.GetType().Name is "AnalysisPanel" or "ExperimentSetupView"))
                .Select(bar => bar.Name ?? "(unnamed)")
                .ToArray();
            Require(promptBars.Length == 0, $"the model area still hosts a CAD prompt bar: {string.Join(", ", promptBars)}");

            var sidebar = model.FindControl<Control>("GuidedSidebar")
                ?? throw new InvalidOperationException("the model area has no GuidedSidebar");
            Require(sidebar.GetType().Name == "GuidedAssistantSidebar", $"GuidedSidebar is a {sidebar.GetType().Name}");
            Require(!sidebar.IsVisible, "the sidebar must start collapsed");

            var navButton = Need<Button>(model, "NavCadAssistantButton");
            Require(navButton.IsEffectivelyVisible && navButton.IsEnabled, "the CAD assistant button is not available in CAD");
            Click(navButton);
            Settle(window);
            Require(sidebar.IsEffectivelyVisible, "clicking the CAD assistant button did not open the sidebar");
            Require(Text(sidebar, "EntryTitleText") == AssistantCopy.CadEntryTitle, "the sidebar title is not COPY-907");

            // GAI-01a: no key -> the no-key card, Configure key offered, the prompt disabled.
            Require(Need<Button>(sidebar, "ConfigureKeyButton").IsEffectivelyVisible, "no key: Configure key is not offered");
            Require(!Need<TextBox>(sidebar, "PromptBox").IsEnabled, "no key: the prompt is enabled");
            Require(Text(sidebar, "StatusDetailText") == AssistantCopy.NoKeyNotice, "no key: the no-key notice is not shown");
        }
        finally
        {
            window.Close();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static string RepoRootFromSource([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));
}
