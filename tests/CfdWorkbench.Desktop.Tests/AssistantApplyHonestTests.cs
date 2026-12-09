using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Desktop.Assistant;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// FR-002 (Ruling 310 D2, G7): what the user approves in the AI apply is exactly what the app commits. Registered from the
/// <c>--wave11-ai</c> suite; select them with <c>CFD_TEST_ONLY=AiApply_</c>. The station operations are covered in Core
/// (AssistantEditPlannerTests) on a coarse station grid.
/// </summary>
public static class AssistantApplyHonestTests
{
    public static void Run()
    {
        DesktopChecks.Check("AiApply_ThreeOpsOnThreeCurves_EveryOpApplied", ThreeOpsOnThreeCurves);
        DesktopChecks.Check("AiApply_ThreeOps_CommittedBytesEqualPreviewBytes_OneUndoRestoresBase", CommittedEqualsPreview);
        DesktopChecks.Check("AiApply_OneOpRefused_BytesEqualBase_FeedbackShowsCode", OneOpRefused);
        DesktopChecks.Check("AiApply_DeltaAtEtaWithNoPoint_RefusedNeverSnaps", NoPointAtEta);
        DesktopChecks.Check("AiApply_EachOpKind_AppliedOrRefusedWithTypedCode", EachOpKind);
    }

    private static void ThreeOpsOnThreeCurves()
    {
        using var controller = Open(out string baseId);
        var (ops, before) = ThreeOps(controller);
        var outcome = Pump(controller.AssistantComponent.ApplyGeometryEditAsync(Draft(baseId, ops)));
        Require(outcome is CommitOutcome.Committed, $"a three-op proposal did not commit: {outcome}");
        foreach (var (curve, id, ordinate) in before)
        {
            double after = controller.CurveFor(curve)!.Points.Single(p => p.Id == id).Ordinate;
            Require(after != ordinate, $"the {curve} op was not applied: point {id} stayed at {ordinate}");
        }
    }

    private static void CommittedEqualsPreview()
    {
        using var controller = Open(out string baseId);
        string baseSource = controller.AcceptedSource;
        var (ops, _) = ThreeOps(controller);
        var draft = Draft(baseId, ops);
        var preview = controller.AssistantComponent.PreviewGeometryEdit(draft) ?? throw new Exception("no preview for the open revision");
        Require(preview.Admitted && preview.Ops.Count == 3, $"the preview refused: {preview.Refused}");
        Require(controller.AcceptedSource == baseSource, "the preview committed something");
        var outcome = Pump(controller.AssistantComponent.ApplyGeometryEditAsync(draft));
        Require(outcome is CommitOutcome.Committed, $"did not commit: {outcome}");
        Require(controller.AcceptedSource == Encoding.UTF8.GetString(preview.Bytes), "the committed bytes differ from the preview bytes");
        controller.Undo();
        Require(controller.AcceptedSource == baseSource, "one undo did not restore the base bytes");
    }

    private static void OneOpRefused()
    {
        using var controller = Open(out string baseId);
        string baseSource = controller.AcceptedSource;
        var (ops, _) = ThreeOps(controller);
        ops.Insert(1, new GeometryEditOp(GeometryEditOpKind.LockChange, "leading", null, null, null, null, 1, true, "assistant-proposal prop-lock"));
        var outcome = Pump(controller.AssistantComponent.ApplyGeometryEditAsync(Draft(baseId, ops)));
        Require(outcome is CommitOutcome.Refused { Code: "AI-OP-UNSUPPORTED" }, $"a proposal with a refused op was not refused: {outcome}");
        Require(controller.AcceptedSource == baseSource, "a refused proposal changed the bytes");
        string feedback = AssistantComponent.ApplyFeedback(outcome);
        Require(feedback.Contains("(AI-OP-UNSUPPORTED)", StringComparison.Ordinal) && feedback.Contains("Edit 2 of 4", StringComparison.Ordinal),
            $"the CAD bar line does not name the refused edit and its code: {feedback}");
    }

    private static void NoPointAtEta()
    {
        using var controller = Open(out string baseId);
        string baseSource = controller.AcceptedSource;
        var points = controller.CurveFor("leading")!.Points;
        var near = MovablePoint(controller.CurveFor("leading")!);
        var next = points[near.Index + 1];
        double between = near.Eta + (next.Eta - near.Eta) * 0.25;   // nearest to `near`, which the old apply moved
        var op = new GeometryEditOp(GeometryEditOpKind.ChannelDelta, "leading", between, 0.002, "m", null, null, null, null);
        var outcome = Pump(controller.AssistantComponent.ApplyGeometryEditAsync(Draft(baseId, [op])));
        Require(outcome is CommitOutcome.Refused { Code: "AI-NO-POINT-AT-ETA" }, $"a delta at an eta with no point was not refused: {outcome}");
        Require(controller.AcceptedSource == baseSource, "the nearest point moved");
    }

    private static void EachOpKind()
    {
        using var controller = Open(out string baseId);
        string baseSource = controller.AcceptedSource;
        var stationEtas = controller.Inspection!.Authored.Assignments.Select(a => a.Eta).ToArray();
        double noStation = (stationEtas[0] + stationEtas[1]) / 2;
        var cases = new (GeometryEditOp Op, string Code)[]
        {
            (new(GeometryEditOpKind.RemoveStation, null, noStation, null, null, null, null, null, null), "AI-NO-STATION-AT-ETA"),
            (new(GeometryEditOpKind.AssignProfile, null, stationEtas[0], null, null, "GEN-0012", null, null, null), "AI-OP-UNSUPPORTED"),
            (new(GeometryEditOpKind.LockChange, "trailing", null, null, null, null, 1, true, "assistant-proposal p"), "AI-OP-UNSUPPORTED"),
        };
        foreach (var (op, code) in cases)
        {
            var outcome = Pump(controller.AssistantComponent.ApplyGeometryEditAsync(Draft(baseId, [op])));
            Require(outcome is CommitOutcome.Refused refused && refused.Code == code, $"{op.Kind}: expected {code}, got {outcome}");
            Require(controller.AcceptedSource == baseSource, $"{op.Kind}: a refusal changed the bytes");
        }
        var delta = Pump(controller.AssistantComponent.ApplyGeometryEditAsync(Draft(baseId,
            [new(GeometryEditOpKind.ChannelDelta, "twist", MovablePoint(controller.CurveFor("twist")!).Eta, 0.5, "deg", null, null, null, null)])));
        Require(delta is CommitOutcome.Committed, $"ChannelDelta: {delta}");
    }

    private static WorkbenchController Open(out string baseId)
    {
        var controller = new WorkbenchController();
        Pump(controller.OpenExampleAsync());
        baseId = controller.Inspection!.Authored.Binding.AcceptedId!;
        return controller;
    }

    // Three deltas on three curves, each at the eta of a point that may move.
    private static (List<GeometryEditOp> Ops, List<(string Curve, string Id, double Ordinate)> Before) ThreeOps(WorkbenchController controller)
    {
        var targets = new[] { ("leading", "leading", 0.002, "m"), ("elevation", "dihedral", 2.0, "mm"), ("twist", "twist", 0.5, "deg") };
        var ops = new List<GeometryEditOp>();
        var before = new List<(string, string, double)>();
        foreach (var (channel, curve, delta, unit) in targets)
        {
            var point = MovablePoint(controller.CurveFor(curve)!);
            before.Add((curve, point.Id, point.Ordinate));
            ops.Add(new GeometryEditOp(GeometryEditOpKind.ChannelDelta, channel, point.Eta, delta, unit, null, null, null, null));
        }
        return (ops, before);
    }

    private static GeometryEditDraftSpec Draft(string baseId, List<GeometryEditOp> ops) => new("prop-fr002", baseId, ops, [], false, true, null);

    /// <summary>An interior point whose value may move (a delta's target).</summary>
    internal static PointView MovablePoint(CurveView curve) =>
        curve.Points.Skip(1).SkipLast(1).First(p => p.Freedom is PointFreedom.Free or PointFreedom.ValueOnly && p.Role is not (PointRole.AnchorHandle or PointRole.RootHandle or PointRole.TipHandle));

    private static void Pump(Task task) => DesktopChecks.PumpToCompletion(task, "task", TimeSpan.FromSeconds(30));

    private static T Pump<T>(Task<T> task)
    {
        DesktopChecks.PumpToCompletion(task, "task", TimeSpan.FromSeconds(30));
        return task.GetAwaiter().GetResult();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
