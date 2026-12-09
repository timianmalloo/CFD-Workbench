using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// FR-002 (G7): <see cref="AssistantEditPlanner"/> is a pure function from the base bytes and the draft to the committed bytes, and
/// <see cref="AuthoringSession.CommitAssistantEdit"/> commits exactly those bytes as one undo step.
/// </summary>
internal static class AssistantEditPlannerTests
{
    private static readonly StationGrid FastGrid = new(17, 201);

    internal static void Run()
    {
        Check("AiPlanner_ThreeDeltasOnThreeCurves_PureDeterministicAllApplied", ThreeDeltas);
        Check("AiPlanner_OneOpRefused_BytesAreBaseBytes_TypedCode", OneRefused);
        Check("AiPlanner_DeltaAtEtaWithNoPoint_RefusedNeverSnaps", NoPointAtEta);
        Check("AiPlanner_ThicknessPercent_IsTheRatioOverHundred", ThicknessPercent);
        Check("AiPlanner_AddStationAtStatedEta_ThenRemoveStation_Applied", AddThenRemoveStation);
        Check("AiPlanner_SessionCommitsPlannedBytes_OneUndoRestoresBase_StaleBaseRefused", SessionCommit);
    }

    private static byte[] Base(out AuthoringSession session, out string baseId)
    {
        session = new AuthoringSession { StationGrid = FastGrid };
        session.Open(FoilSourceTests.Example, Guid.NewGuid().ToString("D"), true);
        baseId = session.InspectAccepted().Authored.Binding.AcceptedId!;
        return session.Snapshot().Source;
    }

    private static PointView Movable(byte[] bytes, string curve) =>
        Channels.View(bytes, curve, "Accepted", 0).Points.Skip(1).SkipLast(1)
            .First(p => p.Freedom is PointFreedom.Free or PointFreedom.ValueOnly && p.Role is not (PointRole.AnchorHandle or PointRole.RootHandle or PointRole.TipHandle));

    private static GeometryEditOp Delta(string channel, double eta, double delta, string unit) =>
        new(GeometryEditOpKind.ChannelDelta, channel, eta, delta, unit, null, null, null, null);

    private static GeometryEditDraftSpec Draft(string baseId, params GeometryEditOp[] ops) => new("prop-test", baseId, ops, [], false, true, null);

    private static GeometryEditDraftSpec ThreeOps(byte[] bytes, string baseId) => Draft(baseId,
        Delta("leading", Movable(bytes, "leading").Eta, 0.002, "m"),
        Delta("elevation", Movable(bytes, "dihedral").Eta, 2.0, "mm"),
        Delta("twist", Movable(bytes, "twist").Eta, 0.5, "deg"));

    private static void ThreeDeltas()
    {
        byte[] bytes = Base(out var session, out string baseId);
        using var _ = session;
        byte[] copy = bytes.ToArray();
        var draft = ThreeOps(bytes, baseId);
        var first = AssistantEditPlanner.Plan(bytes, draft);
        var second = AssistantEditPlanner.Plan(bytes, draft);
        Equal(true, first.Admitted);
        Equal(3, first.Ops.Count(op => op.Applied));
        Equal(true, first.Bytes.AsSpan().SequenceEqual(second.Bytes));
        Equal(true, bytes.AsSpan().SequenceEqual(copy));
        foreach (var (curve, point) in new[] { ("leading", Movable(bytes, "leading")), ("dihedral", Movable(bytes, "dihedral")), ("twist", Movable(bytes, "twist")) })
        {
            double after = Channels.View(first.Bytes, curve, "Accepted", 0).Points.Single(p => p.Id == point.Id).Ordinate;
            Equal(true, after != point.Ordinate);
        }
    }

    private static void OneRefused()
    {
        byte[] bytes = Base(out var session, out string baseId);
        using var _ = session;
        var draft = Draft(baseId,
            Delta("leading", Movable(bytes, "leading").Eta, 0.002, "m"),
            new GeometryEditOp(GeometryEditOpKind.AssignProfile, null, 0, null, null, "GEN-0012", null, null, null));
        var plan = AssistantEditPlanner.Plan(bytes, draft);
        Equal("AI-OP-UNSUPPORTED", plan.RefusalCode);
        Equal(1, plan.Refused!.Index);
        Equal(true, plan.Bytes.AsSpan().SequenceEqual(bytes));
    }

    private static void NoPointAtEta()
    {
        byte[] bytes = Base(out var session, out string baseId);
        using var _ = session;
        var near = Movable(bytes, "leading");
        var next = Channels.View(bytes, "leading", "Accepted", 0).Points[near.Index + 1];
        var plan = AssistantEditPlanner.Plan(bytes, Draft(baseId, Delta("leading", near.Eta + (next.Eta - near.Eta) * 0.25, 0.002, "m")));
        Equal("AI-NO-POINT-AT-ETA", plan.RefusalCode);
        Equal(true, plan.Bytes.AsSpan().SequenceEqual(bytes));
    }

    private static void ThicknessPercent()
    {
        byte[] bytes = Base(out var session, out string baseId);
        using var _ = session;
        double eta = Movable(bytes, "thickness").Eta;
        var percent = AssistantEditPlanner.Plan(bytes, Draft(baseId, Delta("thickness", eta, 0.5, "%")));
        var ratio = AssistantEditPlanner.Plan(bytes, Draft(baseId, Delta("thickness", eta, 0.005, "ratio")));
        Equal(null, percent.RefusalCode);
        Equal(true, percent.Bytes.AsSpan().SequenceEqual(ratio.Bytes));
    }

    private static void AddThenRemoveStation()
    {
        byte[] bytes = Base(out var session, out string baseId);
        using var _ = session;
        int stations = FoilSource.Parse(bytes).Definition!.Assignments.Length;
        var add = AssistantEditPlanner.Plan(bytes, Draft(baseId, new GeometryEditOp(GeometryEditOpKind.AddStation, null, 0.4, null, null, null, null, null, null)), FastGrid);
        Equal(null, add.RefusalCode);
        var added = FoilSource.Parse(add.Bytes).Definition!.Assignments;
        Equal(stations + 1, added.Length);
        Equal(1, added.Count(station => Math.Abs(station.Eta - 0.4) <= 1e-12));
        var remove = AssistantEditPlanner.Plan(add.Bytes, Draft(baseId, new GeometryEditOp(GeometryEditOpKind.RemoveStation, null, 0.4, null, null, null, null, null, null)), FastGrid);
        Equal(null, remove.RefusalCode);
        var removed = FoilSource.Parse(remove.Bytes).Definition!.Assignments;
        Equal(stations, removed.Length);
        Equal(0, removed.Count(station => Math.Abs(station.Eta - 0.4) <= 1e-6));
        var missing = AssistantEditPlanner.Plan(bytes, Draft(baseId, new GeometryEditOp(GeometryEditOpKind.RemoveStation, null, 0.4, null, null, null, null, null, null)), FastGrid);
        Equal("AI-NO-STATION-AT-ETA", missing.RefusalCode);
    }

    private static void SessionCommit()
    {
        byte[] bytes = Base(out var session, out string baseId);
        using var _ = session;
        var plan = AssistantEditPlanner.Plan(bytes, ThreeOps(bytes, baseId));
        int undoSteps = session.Envelope().Accepted.Length;
        string id = session.CommitAssistantEdit(Guid.NewGuid().ToString("D"), baseId, plan.Bytes);
        Equal(true, session.Snapshot().Source.AsSpan().SequenceEqual(plan.Bytes));
        Equal(undoSteps + 1, session.Envelope().Accepted.Length);
        Equal(id, session.InspectAccepted().Authored.Binding.AcceptedId);
        session.Undo(Guid.NewGuid().ToString("D"));
        Equal(true, session.Snapshot().Source.AsSpan().SequenceEqual(bytes));
        Refuses("AI-BASE-DRIFT", () => session.CommitAssistantEdit(Guid.NewGuid().ToString("D"), id, plan.Bytes));
        Refuses("AI-NO-OP", () => session.CommitAssistantEdit(Guid.NewGuid().ToString("D"), baseId, bytes));
    }
}
