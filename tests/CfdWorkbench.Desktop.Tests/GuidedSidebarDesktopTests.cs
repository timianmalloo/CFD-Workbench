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
        DesktopChecks.Check("GuidedE_ConsentPreview_MarksOpsTheApplyWillRefuse_AcceptDisabled_BytesKept", ConsentMarksRefusedOps);
        DesktopChecks.Check("GuidedE_SidebarPrompt_ConsentMarksApply_Accept_AppliesOneUndoStep", SidebarPromptAppliesOneUndoStep);
        DesktopChecks.Check("GuidedE_Fr003_OptimizeProposal_SeedsArea4Optimize_NoSweepDraft", OptimizeProposalSeedsArea4);
        DesktopChecks.Check("GuidedE_Fr003_CaseDiff_RendersStructuredChangeList", CaseDiffRendersStructuredList);
        GuidedDesktopStoryTests.Run();
    }

    // E row item 5 (Ruling 311 Q9): an accepted optimize proposal seeds Area 4's optimize draft, not a sweep draft.
    private static void OptimizeProposalSeedsArea4()
    {
        WithShell((controller, host, window) =>
        {
            var sweeps = controller.Sweeps;
            bool hadDraft = sweeps.HasDraft;
            var proposal = new CfdWorkbench.Core.Assistant.ExperimentConfigProposal(
                Mode: "optimize", Speeds: null, SpeedUnit: null, AnglesDeg: null, WaterTemperatureC: null, IsSaltWater: null,
                HRefMeters: null, Tier: null, OperatingPointIds: ["op-takeoff", "op-cruise"],
                Objectives: [new("D_k/D_k(x0)", "op-takeoff", 1), new("L/D", "op-cruise", 0.5)],
                IncludeAcavConstraint: true, UnfreezeThickness: true, HasStructuralProxyRow: true,
                MaxEvaluations: 40, MaxWallMinutes: 10, Seed: 7, Provenance: [], PreviewOnly: true, Queued: false);
            host.ModelView.SweepsView.ExperimentSetup.Bind(sweeps);
            // The bending limit is on by default (proposal step 0) and seeding starts a new draft, so a proposal with the row reads the
            // same whether or not it was consumed. A proposal without the row must turn it off: that is the direction that can fail.
            host.ModelView.SweepsView.ExperimentSetup.ApplyExperimentConfigProposal(proposal with { HasStructuralProxyRow = false });
            Settle(window);
            Require(!sweeps.OptIncludeRootBendingProxy && !sweeps.OptUnfreezeThickness,
                $"a proposal without the structural proxy row left it on (bending {sweeps.OptIncludeRootBendingProxy}, thickness free {sweeps.OptUnfreezeThickness})");
            host.ModelView.SweepsView.ExperimentSetup.ApplyExperimentConfigProposal(proposal);
            Settle(window);
            Require(sweeps.OptMaxEvaluations == 40, $"max evaluations not seeded: {sweeps.OptMaxEvaluations}");
            Require(Math.Abs(sweeps.OptWallBudgetSeconds - 600) < 1e-9, $"wall budget not seeded: {sweeps.OptWallBudgetSeconds} s");
            Require(sweeps.OptSeed == 7, $"seed not seeded: {sweeps.OptSeed}");
            Require(sweeps.OptUnfreezeThickness && sweeps.OptIncludeRootBendingProxy, "thickness and the structural proxy row not seeded");
            Require(!sweeps.OptSinglePointMode, "a two-point proposal left single-point mode on");
            Require(sweeps.ActiveSubTab == CfdWorkbench.Desktop.Sweeps.SweepSubTab.Optimize, $"Area 4 did not open the optimize tab: {sweeps.ActiveSubTab}");
            Require(sweeps.HasDraft == hadDraft, "an optimize proposal created a sweep draft");
        });
    }

    // E row item 5 (Q9): the case diff's changes[] render as a structured list, one row per field.
    private static void CaseDiffRendersStructuredList()
    {
        WithShell((controller, host, window) =>
        {
            controller.EnterRun();
            Settle(window);
            var proposal = new CfdWorkbench.Core.Assistant.CaseDiffProposal("cfd-1", "exp-1", true,
                [new("maxIterations", "3000", 3000, null), new("relaxationU", "0.5", 0.5, null)],
                [], CfdWorkbench.Core.Assistant.ProposalDisposition.Pending, false);
            var run = host.ModelView.RunView;
            run.ApplyCaseDiffProposal(proposal);
            Settle(window);
            var list = run.FindControl<ItemsControl>("CaseDiffChangesList")
                ?? throw new InvalidOperationException("the run view has no CaseDiffChangesList");
            string[] rows = (list.ItemsSource?.Cast<object>() ?? []).Select(row => row.ToString() ?? "").ToArray();
            Require(list.IsEffectivelyVisible && rows.Length == 2, $"the change list shows {rows.Length} rows, not 2");
            Require(rows[0].Contains("maxIterations", StringComparison.Ordinal) && rows[0].Contains("3000", StringComparison.Ordinal) &&
                    rows[1].Contains("relaxationU", StringComparison.Ordinal) && rows[1].Contains("0.5", StringComparison.Ordinal),
                $"the rows do not carry field and value: {string.Join(" | ", rows)}");
        });
    }

    private static void WithShell(Action<WorkbenchController, ShellHost, Window> body)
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
            body(controller, host, window);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What the consent dialog showed when the sidebar opened it (read inside the dialog seam, before it closes).</summary>
    private sealed record ConsentSeen(string[] OpRows, bool OpCardVisible, string Summary, bool AcceptEnabled, bool Sent, string AcceptHelp, bool EditPromptVisible);

    // E row item 7 (W0 follow-up): the consent preview marks the ops the apply will refuse, before the user accepts.
    private static void ConsentMarksRefusedOps()
    {
        ConsentSeen? seen = null;
        SidebarFlow("cad-edit-one-op-refused.json", accept: false, dialog => seen = Read(dialog), (controller, sidebar, server, baseSource) =>
        {
            Require(seen is { Sent: true }, "the consent dialog did not send the request");
            Require(seen!.OpCardVisible && seen.OpRows.Length == 3, $"the consent preview lists {seen.OpRows.Length} ops (card visible: {seen.OpCardVisible}), not 3");
            Require(seen.OpRows[0].Contains(AssistantCopy.ConsentOpWillApply, StringComparison.Ordinal), $"op 1 is not marked 'will apply': {seen.OpRows[0]}");
            Require(seen.OpRows[1].Contains(AssistantCopy.ConsentOpWillBeRefused, StringComparison.Ordinal) &&
                    seen.OpRows[1].Contains("AI-OP-UNSUPPORTED", StringComparison.Ordinal), $"op 2 is not marked refused with its code: {seen.OpRows[1]}");
            Require(seen.OpRows[2].Contains(AssistantCopy.ConsentOpNotChecked, StringComparison.Ordinal), $"op 3 is not marked 'not checked': {seen.OpRows[2]}");
            Require(seen.Summary.Contains("2 of 3", StringComparison.Ordinal), $"the summary does not name edit 2 of 3: '{seen.Summary}'");
            Require(!seen.AcceptEnabled, "Accept is enabled although the apply would refuse the proposal");
            // ux-accessibility review: a disabled Accept carries its reason, and the summary's recovery control is shown.
            Require(seen.AcceptHelp.Contains("2 of 3", StringComparison.Ordinal), $"the disabled Accept has no reason a screen reader can read: '{seen.AcceptHelp}'");
            Require(seen.EditPromptVisible, "the summary offers 'Edit the prompt' but the Edit prompt button is hidden");
            Require(controller.AcceptedSource == baseSource, "a refused proposal changed the bytes");
            Require(server.RequestCount == 1, $"the loopback saw {server.RequestCount} requests, not 1");
        });
    }

    // The sidebar's whole CAD flow on the product path: prompt -> consent (marks) -> Accept -> apply as one undo step.
    private static void SidebarPromptAppliesOneUndoStep()
    {
        ConsentSeen? seen = null;
        SidebarFlow("cad-edit-all-ops-apply.json", accept: true, dialog => seen = Read(dialog), (controller, sidebar, server, baseSource) =>
        {
            Require(seen is { Sent: true, AcceptEnabled: true }, $"the consent dialog did not offer Accept: {seen}");
            Require(seen!.OpRows.Length == 1 && seen.OpRows[0].Contains(AssistantCopy.ConsentOpWillApply, StringComparison.Ordinal),
                $"the one admitted op is not marked 'will apply': {string.Join(" | ", seen.OpRows)}");
            Require(controller.AcceptedSource != baseSource, "Accept did not change the bytes");
            Require(Text(sidebar, "FeedbackText").StartsWith("Applied assistant geometry edit", StringComparison.Ordinal),
                $"the sidebar did not report the apply: '{Text(sidebar, "FeedbackText")}'");
            controller.Undo();
            Require(controller.AcceptedSource == baseSource, "one undo did not restore the base bytes");
        });
    }

    private static ConsentSeen Read(AssistantConsentPreviewDialog dialog) => new(
        (dialog.FindControl<ItemsControl>("OpOutcomeList")?.ItemsSource?.Cast<object>() ?? []).Select(row => row.ToString() ?? "").ToArray(),
        dialog.FindControl<Control>("OpOutcomeCard")?.IsVisible == true,
        dialog.FindControl<TextBlock>("OpOutcomeSummaryText")?.Text ?? "",
        Need<Button>(dialog, "AcceptButton").IsEnabled,
        dialog.ExecutionResult is not null,
        Avalonia.Automation.AutomationProperties.GetHelpText(Need<Button>(dialog, "AcceptButton")) ?? "",
        Need<Button>(dialog, "EditPromptButton").IsVisible);

    /// <summary>
    /// Opens the example, points the assistant at a pinned loopback reply (a committed authored fixture), opens the sidebar, types a
    /// prompt and clicks Preview. The consent dialog is shown for real; the seam sends it, lets <paramref name="inspect"/> read it,
    /// accepts or cancels, and closes it.
    /// </summary>
    private static void SidebarFlow(string fixture, bool accept, Action<AssistantConsentPreviewDialog> inspect,
        Action<WorkbenchController, GuidedAssistantSidebar, CfdWorkbench.Tests.Shared.LoopbackServer, string> verify)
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

            string baseId = controller.Inspection!.Authored.Binding.AcceptedId!;
            string eta = AssistantApplyHonestTests.MovablePoint(controller.CurveFor("trailing")!).Eta.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            using var server = CfdWorkbench.Tests.Shared.LoopbackServer.Pinned(
                CfdWorkbench.Tests.Shared.LoopbackReply.AnthropicText(PinnedReply(fixture, baseId, eta), inputTokens: 110, outputTokens: 90));
            var settings = CfdWorkbench.Core.Assistant.AssistantSettings.CreateDefault() with
            {
                ProviderKind = CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic,
                EndpointUrl = server.BaseUrl,
                ModelId = "claude-loopback-test"
            };
            Pump(controller.Assistant.SaveSettingsAsync(settings));
            Require(controller.Assistant.SaveKey(CfdWorkbench.Core.Assistant.AssistantProviderKind.Anthropic, "sk-ant-track-e-loopback").Succeeded, "saving the key failed");
            // Not a story certificate: a prior v2 receipt keeps this check on the FR-002 proposals path (Ruling 311 Q8); the guided
            // story checks mint a v3 receipt through the settings eval path (H6, GuidedDesktopStoryTests).
            Require(GuidedDesktopStoryTests.SeedPriorV2Receipt(controller.Assistant).ProposalsEnabled, "the prior v2 receipt did not enable proposals");
            Settle(window);

            var model = host.ModelView;
            Click(Need<Button>(model, "NavCadAssistantButton"));
            Settle(window);
            var sidebar = model.GuidedSidebar;
            string baseSource = controller.AcceptedSource;
            sidebar.ShowConsent = async (dialog, owner) =>
            {
                dialog.Show(owner);
                try
                {
                    await dialog.SendAsync();
                    inspect(dialog);
                    if (accept && Need<Button>(dialog, "AcceptButton").IsEnabled) dialog.Accept();
                }
                finally { dialog.Close(); }
            };
            Need<TextBox>(sidebar, "PromptBox").Text = "Narrow the trailing edge at mid-span by 2 mm";
            Click(Need<Button>(sidebar, "SubmitButton"));
            Pump(sidebar.PendingSubmission ?? throw new InvalidOperationException("clicking Preview started no submission"));
            Settle(window);
            verify(controller, sidebar, server, baseSource);
        }
        finally
        {
            window.Close();
        }
    }

    internal static string PinnedReply(string fixture, string baseAcceptedId, string trailingEta)
    {
        string path = Path.Combine(RepoRootFromSource(), "tests", "fixtures", "assistant-replies", "desktop", fixture);
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Require(document.RootElement.GetProperty("origin").GetString() == "authored", $"{fixture} does not record its origin");
        return document.RootElement.GetProperty("reply").GetRawText()
            .Replace("\"{{trailingEta}}\"", trailingEta, StringComparison.Ordinal)
            .Replace("{{baseAcceptedId}}", baseAcceptedId, StringComparison.Ordinal);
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
            // ux-accessibility review (WCAG 4.1.2): the toggle exposes its on/off state to UIA, not only a style class.
            Require(ToggleStateOf(navButton) == Avalonia.Automation.Provider.ToggleState.Off,
                $"the closed sidebar's button reports toggle state {ToggleStateOf(navButton)?.ToString() ?? "none"}, not Off");
            Click(navButton);   // settle-only: the navbar button only toggles the sidebar's visibility on the UI thread (ModelArea.ToggleGuidedSidebar); no command commits
            Settle(window);
            Require(sidebar.IsEffectivelyVisible, "clicking the CAD assistant button did not open the sidebar");
            Require(ToggleStateOf(navButton) == Avalonia.Automation.Provider.ToggleState.On,
                $"the open sidebar's button reports toggle state {ToggleStateOf(navButton)?.ToString() ?? "none"}, not On");
            // WCAG 2.4.3: opening the sidebar moves focus into it.
            var focused = window.FocusManager?.GetFocusedElement() as Avalonia.Visual;
            Require(focused is not null && (ReferenceEquals(focused, sidebar) || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(sidebar, focused)),
                $"opening the sidebar left focus on {focused?.GetType().Name ?? "nothing"}");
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

    private static T Await<T>(Task<T> task)
    {
        PropertiesViewTests.Pump(task);
        return task.GetAwaiter().GetResult();
    }

    private static Avalonia.Automation.Provider.ToggleState? ToggleStateOf(Control control) =>
        Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(control)
            .GetProvider<Avalonia.Automation.Provider.IToggleProvider>()?.ToggleState;

    private static void Click(Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static string RepoRootFromSource([System.Runtime.CompilerServices.CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));
}
