using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Core;
using static CfdWorkbench.Desktop.Tests.PropertiesViewTests;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// GESTURE-FRAME-BROADCAST-FANOUT (docs/investigations/held-drag-frame-cost.md §6): a gesture frame updates only what it
/// changed. These checks hold the selection identity (F1) and the surface event (F3) to what the shell shows.
/// </summary>
public static class GestureFanoutTests
{
    public static void Run()
    {
        Pane("Fanout_ReselectingTheSamePointsRaisesSelectionChanged", CheckReselect);
        Pane("Fanout_UndoingASelectedPointsDeletionShowsTheSelection", CheckUndoDeletion);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    // A new list of the same points is a new selection (a click on the selected point), so it still raises SelectionChanged.
    private static void CheckReselect(WorkbenchController controller, ShellHost host, Avalonia.Controls.Window window)
    {
        var point = controller.Planform!.Leading.Points[1];
        Select(controller, window, point);
        int raised = 0;
        controller.SelectionChanged += () => raised++;
        controller.Select(new Selection.Points([Ref(point)]));
        Settle(window);
        Require(raised == 1, $"re-selecting the same point raised SelectionChanged {raised} times, expected 1");
    }

    private static void CheckUndoDeletion(WorkbenchController controller, ShellHost host, Avalonia.Controls.Window window)
    {
        var points = controller.Planform!.Leading.Points;
        var deleted = points[points.Count / 2];
        Select(controller, window, deleted);
        var removal = controller.ApplyPointCommandAsync(new PointCommand.RemovePoint("leading", deleted.Id));
        Pump(removal);
        Settle(window);
        Require(removal.Result is CommitOutcome.Committed && controller.Planform!.Leading.Points.Count == points.Count - 1,
            $"fixture: the point was not removed: {removal.Result}, {controller.Planform!.Leading.Points.Count} of {points.Count}");
        // The removal selects a neighbour, which the undo keeps (Undo restores the curve, not the selection).
        if (controller.Selection is not Selection.Points { Items: [{ Curve: "leading" } neighbour] })
            throw new InvalidOperationException($"fixture: the removal selected {controller.Selection}, expected one leading point");
        long panes = host.PaneRefreshes;
        controller.Undo();
        Settle(window);
        // Owner decision (track G, P1): the old code raised SelectionChanged here only because reconcile rebuilt an equal list,
        // so the event is not asserted; what the shell shows is, and the panes refresh through Changed.
        var restored = controller.Planform!.Leading.Points;
        Require(restored.Count == points.Count && restored.Any(point => point.Id == deleted.Id), "undo did not restore the point");
        Require(controller.Selection is Selection.Points { Items: [var kept] } && kept == neighbour,
            $"after the undo the selection is {controller.Selection}, expected {neighbour}");
        Require(host.PaneRefreshes > panes, "the undo refreshed no pane");
        int index = restored.Single(point => point.Id == neighbour.VertexId).Index;
        string strip = Text(StatusStripTests.Strip(host), "SelectionItemText");
        Require(strip == $"LE · pt {index + 1} of {points.Count}", $"the strip shows '{strip}' after the undo");
        Require(Need<Avalonia.Controls.Border>(host.Points, $"PointRow_leading_{neighbour.VertexId}").Classes.Contains("on"),
            "the Points pane does not mark the selected point after the undo");
    }
}
