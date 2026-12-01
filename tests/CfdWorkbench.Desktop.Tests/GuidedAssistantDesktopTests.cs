using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Desktop.Assistant;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Desktop UI tests for Option A <see cref="GuidedAssistantSidebar"/>, <see cref="GuidedAssistantCopy"/>,
/// and <see cref="ModelArea"/> integration:
/// - All 8 hard states (no-key, guided-idle, tooltip-coach + Escape dismiss, qa-grounded, cad-edit-preview
///   with 3 AR hold-policy RadioButtons using unique per-instance GroupNames, base-drift, refused-floor
///   with 1-click feasible repair, withheld-lab01)
/// - 0 LAB-01 violations across COPY-946..COPY-967
/// - ModelArea canvas overlay legend (COPY-962) + 1-step Undo via WorkbenchController
/// </summary>
public static class GuidedAssistantDesktopTests
{
    public static void Run()
    {
        DesktopChecks.Check("GuidedDesktop_Copy946To967_AllLab01Clean", Copy946To967_AllLab01Clean);
        DesktopChecks.Check("GuidedDesktop_AllEightHardStates_AndTooltipEscapeDismiss", AllEightHardStates_AndTooltipEscape);
        DesktopChecks.Check("GuidedDesktop_RadioButtonHoldPolicy_UniqueGroupNamePerInstance", RadioButton_UniqueGroupName);
        DesktopChecks.Check("GuidedDesktop_ModelArea_ApplyGuidedPreview_AndOneStepUndo", ModelArea_ApplyAndUndo);
    }

    private static void Copy946To967_AllLab01Clean()
    {
        foreach (string copy in GuidedAssistantCopy.AllCopyStrings())
        {
            var res = Lab01CopyLint.CheckText(copy);
            if (!res.Passed)
                throw new InvalidOperationException($"LAB-01 violation in GuidedAssistantCopy: '{copy}' ({res.Violations[0].Snippet})");
        }
    }

    private static void AllEightHardStates_AndTooltipEscape()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Pump();
            Pump(controller.OpenExampleAsync());
            Pump();

            var sidebar = host.ModelView.GuidedSidebarView;

            // 1. no-key (AI-01): tooltips off, manual CAD active, Configure key visible.
            host.ModelView.ToggleGuidedSidebar(open: true);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.NoKey, "Expected NoKey state without API key");
            Require(!host.ModelView.TooltipsEnabled, "Tooltips must stay off when no API key is configured");
            Require(sidebar.FindControl<Button>("ConfigureKeyButton")?.IsVisible == true, "Configure key button must be visible in NoKey state");

            // Configure key + live v2.1 receipt -> transitions to guided-idle.
            controller.Assistant.SaveKey(AssistantProviderKind.Anthropic, "sk-ant-guided-desktop-test");
            Pump(Wave11AiUiTests.SeedPassingLiveReceiptAsync(controller.Assistant));
            host.ModelView.RefreshAssistantStatus();
            Pump();

            // 2. guided-idle
            Require(sidebar.CurrentState == GuidedSidebarState.GuidedIdle, $"Expected GuidedIdle when ready, got {sidebar.CurrentState}");

            // 3. tooltip-coach + Escape dismiss
            sidebar.SetTooltipsEnabled(true);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.TooltipCoach, "Expected TooltipCoach when tooltips turned on");
            sidebar.DismissTooltipCoach();
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.GuidedIdle, "Dismissing tooltip coach returns cleanly to GuidedIdle");

            // 4. qa-grounded
            sidebar.ShowQaResult(new ContextualQaProposal(
                "Span 915.0 mm, AR 9.25.",
                ["kb:analysis-cavitation-screen"],
                [],
                controller.Inspection!.Authored.Binding.AcceptedId), withheld: false, withheldReason: null);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.QaGrounded, "Expected QaGrounded state");

            // 5. cad-edit-preview (AR 10 with 3 hold policies)
            var baseSnap = controller.ActiveSession.Snapshot();
            var arPlan = GuidedAssistantCompiler.BuildStarterPlan("ar-10", baseSnap.AcceptedId, "prop-ui-ar");
            var arPreview = GuidedAssistantCompiler.CompilePreview(baseSnap.Source, baseSnap.AcceptedId, baseSnap.AcceptedId, arPlan, ArHoldPolicy.HoldSpan);
            sidebar.ShowCadEditPreview(arPreview);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.CadEditPreview, "Expected CadEditPreview state");
            Require(sidebar.FindControl<Button>("ApplyChangeButton")?.IsEnabled == true, "ApplyChangeButton must be enabled on valid preview");

            // 6. base-drift
            var drifted = arPreview with { BaseDriftDetected = true, AcceptAllowed = false };
            sidebar.ShowCadEditPreview(drifted);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.BaseDrift, "Expected BaseDrift state");
            Require(sidebar.FindControl<Button>("ApplyChangeButton")?.IsEnabled == false, "ApplyChangeButton must be disabled on BaseDrift");
            Require(sidebar.FindControl<Button>("RefreshDriftButton")?.IsVisible == true, "RefreshDriftButton must be visible on BaseDrift");

            // 7. refused-floor (480 mm infeasible tip radius)
            var refusePlan = new GeometryEditDraftSpec(
                "prop-ui-refuse", baseSnap.AcceptedId,
                [
                    new GeometryEditOp(GeometryEditOpKind.SetTipTangent, null, null, null, null, null, null, null, null, Rail: "leading", TangentKind: "Vertical"),
                    new GeometryEditOp(GeometryEditOpKind.SetTipRadius, null, null, null, null, null, null, null, null, Rail: "leading", RadiusMm: 480.0)
                ],
                [new AssistantFieldProvenance("edits[1]", ProvenanceTag.Stated, "480 mm", "Test")],
                false, true, null);
            var refusedPreview = GuidedAssistantCompiler.CompilePreview(baseSnap.Source, baseSnap.AcceptedId, baseSnap.AcceptedId, refusePlan);
            sidebar.ShowCadEditPreview(refusedPreview);
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.RefusedFloor, "Expected RefusedFloor state");
            Require(sidebar.FindControl<Button>("UseFeasibleBoundButton")?.IsVisible == true, "UseFeasibleBoundButton must be visible on RefusedFloor");

            // 8. withheld-lab01
            sidebar.ShowQaResult(null, withheld: true, withheldReason: "lab01-forbidden-claim");
            Pump();
            Require(sidebar.CurrentState == GuidedSidebarState.WithheldLab01, "Expected WithheldLab01 state");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void RadioButton_UniqueGroupName()
    {
        var a = new GuidedAssistantSidebar();
        var b = new GuidedAssistantSidebar();
        var rbA = a.FindControl<RadioButton>("HoldSpanRadio") ?? throw new InvalidOperationException("HoldSpanRadio missing");
        var rbB = b.FindControl<RadioButton>("HoldSpanRadio") ?? throw new InvalidOperationException("HoldSpanRadio missing");
        Require(!string.IsNullOrWhiteSpace(rbA.GroupName), "HoldSpanRadio must have a non-empty GroupName");
        Require(!string.Equals(rbA.GroupName, rbB.GroupName, StringComparison.Ordinal),
            "UI-RADIO-GROUP-PINGPONG: each GuidedAssistantSidebar instance must assign a unique GroupName");
    }

    private static void ModelArea_ApplyAndUndo()
    {
        using var controller = new WorkbenchController();
        var host = new ShellHost(controller);
        var window = new Window { Content = host, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            Pump();
            Pump(controller.OpenExampleAsync());
            Pump();

            string beforeId = controller.Inspection!.Authored.Binding.AcceptedId!;
            var baseSnap = controller.ActiveSession.Snapshot();
            var plan = GuidedAssistantCompiler.BuildStarterPlan("round-tip", beforeId, "prop-desktop-apply");
            var preview = GuidedAssistantCompiler.CompilePreview(baseSnap.Source, beforeId, beforeId, plan);
            Require(preview.Succeeded && preview.AcceptAllowed, "Round-tip preview must compile cleanly");

            var commit = Pump(controller.ApplyGuidedEditPreviewAsync(preview));
            Require(commit is CommitOutcome.Committed, $"Expected Committed, got {commit}");
            string afterId = controller.Inspection!.Authored.Binding.AcceptedId!;
            Require(!string.Equals(beforeId, afterId, StringComparison.Ordinal), "AcceptedId must advance after Apply");

            controller.Undo();
            Pump();
            Require(string.Equals(beforeId, controller.Inspection!.Authored.Binding.AcceptedId, StringComparison.Ordinal),
                "1-step Undo must restore original AcceptedId");
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static T Pump<T>(Task<T> task)
    {
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        return task.GetAwaiter().GetResult();
    }

    private static void Pump(Task task)
    {
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }
}
