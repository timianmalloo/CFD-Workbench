using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// T-TC-04 (docs/design/tip-corner-fillet.md §5): the session edits of FoilDSL 4.3 tip corners. Set a radius, pick a
/// shape, undo to the 4.1 bytes, drag a corner, refusals that keep the bytes, receipts on reopen and zero-PII telemetry.
/// </summary>
internal static class TipCornerSessionTests
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const string LegacyCopy = "This edge uses the earlier tip tangent. Set its tip tangent to Free first.";

    internal static void Run()
    {
        Check("TipCorner_04_SetRadiusUndoAndRefusalsKeepBytes", T04_SetRadiusUndoAndRefusals);
        Check("TipCorner_04_ShapeSharpRadiusRoundAndLegacyLock", T04_Shapes);
        Check("TipCorner_04_CornerDragKeepsRadiiAndHoldsAtFlat", T04_CornerDrag);
        Check("TipCorner_04_ReceiptsReopenForgedAndTelemetry", T04_ReceiptsAndTelemetry);
        Check("TipCorner_11_TipChordIsTheFlatEdgeCornerChordIsAuthored", T11_TipChordIsFlat);
        Check("TipCorner_285_InteriorDragHoldsAtFlatAndReleaseCommitsHeld", T285_InteriorDragHolds);
        Check("TipCorner_285_RoundTipAndSharpInteriorDragsNeverHold", T285_RoundAndSharp);
        Check("TipCorner_285_TypedInteriorGroupMoveNamesTheMostThatKeepsTheFlat", T285_TypedGroupMove);
        Check("TipCorner_Perf_285_InteriorDragFrameMeasured", T285_Perf);
        Check("TipCorner_288_InteriorDragHoldsAtTheBlendStartLimit", T288_InteriorDragHoldsAtBlend);
        Check("TipCorner_288_TypedInteriorGroupMoveNamesTheMostThatKeepsTheBlend", T288_TypedGroupMove);
        Check("TipCorner_290_HeldDragSticksAtTheLimitAndFreesInside", T290_HeldDragSticks);
        Check("TipCorner_293_HoldIsOnTheCrossingFramesPressToPointerLine", T293_HoldOnTheCrossingLine);
    }

    /// <summary>
    /// Ruling 293 (refining 290): the held point is the last admitted point on the straight line from the press to the
    /// pointer on the frame that first crosses the limit. Two drags of one interior point, flat minimum on LE and TE: drag A
    /// approaches the limit 1 mm a frame on a ray that turns as it goes; drag B jumps past it in one frame in another
    /// direction. Each hold is within 1 µm of its own crossing frame's press-to-pointer line and within 1 µm of the release
    /// path's limit (<see cref="TipCornerMath.TryEffective"/>) along that line, and the two holds are at least 1 mm apart.
    /// So the hold is neither the last free position (it stops short after a jump) nor the limit point nearest the pointer
    /// (off the line when the line meets the limit obliquely); both were rejected by the ruling.
    /// </summary>
    private static void T293_HoldOnTheCrossingLine()
    {
        var cases = new (string Name, string Rail, double Span, double Aft)[]
        {
            ("flat LE", "leading", -0.005, 0.001),
            ("flat TE", "trailing", -0.005, -0.001),
        };
        foreach (var c in cases)
        {
            using var session = NearFlatWing();
            Definition accepted = Accepted(session);
            var point = InteriorPoint(session, c.Rail);
            int index = (c.Rail == "leading" ? Planform.View(Bytes(session), "Accepted", 0).Leading : Planform.View(Bytes(session), "Accepted", 0).Trailing)
                .Points.ToList().FindIndex(p => p.Id == point.Id);
            double halfSpan = point.SpanMeters / point.Eta;

            // The hold of a drag whose frames go to the given pointer offsets (metres from the press): the first held frame,
            // checked against its own press-to-pointer line and the release-path limit along it.
            (double Span, double Aft) Hold(string drag, IEnumerable<(double Span, double Aft)> pointer, out (double Span, double Aft) crossing)
            {
                var draft = session.BeginPointGesture(Id(), c.Rail, point.Id);
                long generation = draft.Generation;
                GestureFrame? first = null;
                crossing = default;
                foreach (var offset in pointer)
                {
                    var frame = session.UpdatePointGesture(draft.Id, generation, point.SpanMeters + offset.Span, point.Ordinate + offset.Aft);
                    generation = frame.Draft.Generation;
                    if (frame.Limit is null) continue;
                    first = frame;
                    crossing = offset;
                    break;
                }
                True(first?.Limit is { Kind: GestureLimitKind.TipMinimum }, $"{c.Name} {drag}: the drag holds at the flat minimum: {first?.Limit}");
                Definition held = FoilSource.Parse(first!.Draft.Bytes).Definition!;
                double[] at = held.Curves[c.Rail].Points[index];
                double dSpan = at[0] * halfSpan - point.SpanMeters, dAft = at[1] - point.Ordinate;
                double line = Math.Sqrt(crossing.Span * crossing.Span + crossing.Aft * crossing.Aft);
                double uSpan = crossing.Span / line, uAft = crossing.Aft / line;
                double offLine = Math.Abs(dSpan * uAft - dAft * uSpan), along = dSpan * uSpan + dAft * uAft;
                Definition Along(double meters)
                {
                    var curve = held.Curves[c.Rail];
                    var points = curve.Points.Select(p => (double[])p.Clone()).ToArray();
                    points[index][0] += uSpan * meters / halfSpan; points[index][1] += uAft * meters;
                    return held with { Curves = new Dictionary<string, Curve>(held.Curves, StringComparer.Ordinal) { [c.Rail] = curve with { Points = points } } };
                }
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"MEASURE hold-293 {c.Name} {drag}: crossing pointer ({crossing.Span * 1e3:F3}, {crossing.Aft * 1e3:F3}) mm, held ({dSpan * 1e3:F4}, {dAft * 1e3:F4}) mm, {along * 1e3:F4} mm along the line, {offLine * 1e6:F4} µm off it"));
                True(offLine <= 1e-6, $"{c.Name} {drag}: the hold is {offLine * 1e6:F3} µm off the crossing frame's press-to-pointer line");
                True(along > 1e-4 && TipCornerMath.TryEffective(held) is not null, $"{c.Name} {drag}: the release admits the hold, {along * 1e3:F4} mm along the line");
                True(TipCornerMath.TryEffective(Along(1e-6)) is null, $"{c.Name} {drag}: the hold is within 1 µm of the release-path limit along the line");
                session.Cancel(draft.Id);
                True(Accepted(session).Curves[c.Rail].Points[index].AsSpan().SequenceEqual(accepted.Curves[c.Rail].Points[index]), $"{c.Name} {drag}: the cancel keeps the bytes");
                return (dSpan, dAft);
            }

            // A: a constant span offset with the ordinate growing 1 mm a frame, so the line turns until the frame that crosses.
            var a = Hold("A gradual", Enumerable.Range(1, 200).Select(k => (c.Span, k * c.Aft)), out var crossA);
            // B: one frame past A's crossing, 30 mm the other way in span, so its line points about 13° away from A's.
            var b = Hold("B jump", [(-6 * c.Span, 3 * crossA.Aft)], out var crossB);
            double turn = Math.Abs(Math.Atan2(crossA.Span * crossB.Aft - crossA.Aft * crossB.Span, crossA.Span * crossB.Span + crossA.Aft * crossB.Aft)) * 180 / Math.PI;
            True(turn > 5, $"{c.Name}: the two crossing frames point in different directions ({turn:F2}°)");
            double apart = Math.Sqrt((a.Span - b.Span) * (a.Span - b.Span) + (a.Aft - b.Aft) * (a.Aft - b.Aft));
            True(apart >= 1e-3, $"{c.Name}: the two holds are {apart * 1e3:F3} mm apart, not at least 1 mm");
        }
    }

    /// <summary>
    /// Ruling 290 (refining 285 and 288; docs/investigations/held-drag-frame-cost.md §4.3): a held drag sticks. The pointer
    /// keeps moving past the limit for 80 frames on a ray that turns as it goes (a constant span offset, the ordinate growing
    /// 1 mm a frame). Every frame after the first hold keeps the first held frame: the limit holds, the point is off the press,
    /// the release path (<see cref="TipCornerMath.TryEffective"/>) admits it and refuses it 1 µm further along its ray, the
    /// bytes are the first held frame's, and no new draft generation is minted. Back inside the limit the point follows the
    /// pointer; a release while held commits the held position. Blend start on LE and TE (Ruling 288), flat minimum on LE and
    /// TE (Ruling 285).
    /// </summary>
    private static void T290_HeldDragSticks()
    {
        var cases = new (string Name, Func<AuthoringSession> Open, Func<AuthoringSession, string, PointView> Grab, string Rail, GestureLimitKind Kind, double Span, double Aft)[]
        {
            ("blend LE", BlendBoundWing, LastInteriorPoint, "leading", GestureLimitKind.BlendStart, -0.003, 0.001),
            ("blend TE", BlendBoundWing, LastInteriorPoint, "trailing", GestureLimitKind.BlendStart, -0.003, -0.001),
            ("flat LE", NearFlatWing, InteriorPoint, "leading", GestureLimitKind.TipMinimum, -0.005, 0.001),
            ("flat TE", NearFlatWing, InteriorPoint, "trailing", GestureLimitKind.TipMinimum, -0.005, -0.001),
        };
        foreach (var c in cases)
        {
            using var session = c.Open();
            Definition accepted = Accepted(session);
            var point = c.Grab(session, c.Rail);
            int index = (c.Rail == "leading" ? Planform.View(Bytes(session), "Accepted", 0).Leading : Planform.View(Bytes(session), "Accepted", 0).Trailing)
                .Points.ToList().FindIndex(p => p.Id == point.Id);
            double halfSpan = point.SpanMeters / point.Eta;
            var draft = session.BeginPointGesture(Id(), c.Rail, point.Id);
            long generation = draft.Generation;
            GestureFrame Drag(double aft)
            {
                var frame = session.UpdatePointGesture(draft.Id, generation, point.SpanMeters + c.Span, point.Ordinate + aft);
                generation = frame.Draft.Generation;
                return frame;
            }
            Definition Moved(Definition definition, double dEta, double dAft)
            {
                var curve = definition.Curves[c.Rail];
                var points = curve.Points.Select(p => (double[])p.Clone()).ToArray();
                points[index][0] += dEta; points[index][1] += dAft;
                return definition with { Curves = new Dictionary<string, Curve>(definition.Curves, StringComparer.Ordinal) { [c.Rail] = curve with { Points = points } } };
            }
            // The held point's offset from the press along its own ray, in metres; the release admits it and refuses it 1 µm on.
            double AtLimit(GestureFrame frame, string where)
            {
                Definition held = FoilSource.Parse(frame.Draft.Bytes).Definition!;
                foreach (string rail in new[] { "leading", "trailing" })
                    for (int i = 0; i < held.Curves[rail].Points.Length; i++)
                        True((rail == c.Rail && i == index) || held.Curves[rail].Points[i].AsSpan().SequenceEqual(accepted.Curves[rail].Points[i]),
                            $"{c.Name} {where}: only the grabbed point moves ({rail} {i})");
                double[] at = held.Curves[c.Rail].Points[index];
                double dSpan = at[0] * halfSpan - point.SpanMeters, dAft = at[1] - point.Ordinate, length = Math.Sqrt(dSpan * dSpan + dAft * dAft);
                True(length > 1e-4, $"{c.Name} {where}: the point is off the press ({length * 1e6:F3} µm)");
                True(TipCornerMath.TryEffective(held) is not null, $"{c.Name} {where}: the release admits the held position");
                bool Refused(double meters) => TipCornerMath.TryEffective(Moved(held, dSpan * meters / length / halfSpan, dAft * meters / length)) is null;
                True(Refused(1e-4), $"{c.Name} {where}: the release refuses 0.1 mm further along the ray");
                double inside = 0, outside = 1e-4;
                for (int step = 0; step < 30; step++)
                {
                    double mid = (inside + outside) / 2;
                    if (Refused(mid)) outside = mid; else inside = mid;
                }
                True(Refused(1e-6), $"{c.Name} {where}: the hold is within 1 µm of the release-path limit (it is {inside * 1e6:F4} µm short)");
                return inside;
            }

            GestureFrame? first = null;
            int k = 1;
            for (; k <= 200 && first is null; k++)
            {
                var frame = Drag(k * c.Aft);
                if (frame.Limit is not null) first = frame;
                else True(k > 1 || !frame.Clamped, $"{c.Name}: the first frame is free");
            }
            True(first?.Limit is { } limit && limit.Kind == c.Kind && k > 2, $"{c.Name}: the drag holds at {c.Kind} after free frames: {first?.Limit} at frame {k - 1}");
            double gap = AtLimit(first!, "first hold");
            byte[] heldBytes = first!.Draft.Bytes;
            for (int frameIndex = 1; frameIndex <= 80; frameIndex++, k++)
            {
                var frame = Drag(k * c.Aft);
                string where = $"held frame {frameIndex}";
                True(frame.Limit is not null && frame.Limit == first.Limit && frame.Clamped, $"{c.Name} {where}: the limit holds: {frame.Limit}");
                True(frame.Draft.Bytes.AsSpan().SequenceEqual(heldBytes),
                    $"{c.Name} {where}: the bytes are the first held frame's (span {(frame.SpanMeters - first.SpanMeters) * 1e6:F3} µm, ordinate {(frame.Ordinate - first.Ordinate) * 1e6:F3} µm off)");
                True(AtLimit(frame, where) == gap, $"{c.Name} {where}: at the same place on the limit");
                True(frame.SpanMeters == first.SpanMeters && frame.Ordinate == first.Ordinate, $"{c.Name} {where}: the reported position is the first held one");
                True(frame.Draft.Generation == first.Draft.Generation, $"{c.Name} {where}: no new draft generation ({frame.Draft.Generation} vs {first.Draft.Generation})");
            }
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"MEASURE hold-290 {c.Name}: held at span {first.SpanMeters:F9} m, ordinate {first.Ordinate:F9} m; release-path limit {gap * 1e6:F3} µm further along the ray; generation {first.Draft.Generation} on all 80 held frames"));

            double insideAft = (first.Ordinate - point.Ordinate) / 2;
            var free = Drag(insideAft);
            True(free.Limit is null && !free.Clamped, $"{c.Name}: back inside the limit the point is free: {free.Limit}");
            True(Math.Abs(free.SpanMeters - (point.SpanMeters + c.Span)) < 1e-6 && Math.Abs(free.Ordinate - (point.Ordinate + insideAft)) < 1e-6,
                $"{c.Name}: the free point follows the pointer");
            True(free.Draft.Generation > first.Draft.Generation, $"{c.Name}: the free frame is a new draft");

            var again = Drag(k * c.Aft);
            True(again.Limit is not null, $"{c.Name}: past the limit again, the drag holds again");
            AtLimit(again, "second hold");
            var still = Drag((k + 10) * c.Aft);
            True(still.Draft.Bytes.AsSpan().SequenceEqual(again.Draft.Bytes), $"{c.Name}: the second hold sticks");
            session.Apply(Id(), session.Validate(still.Draft.Id, still.Draft.Generation));
            True(Bytes(session).AsSpan().SequenceEqual(again.Draft.Bytes), $"{c.Name}: the release while held commits the held bytes");
            var committed = c.Grab(session, c.Rail);
            True(Math.Abs(committed.SpanMeters - again.SpanMeters) < 1e-9 && Math.Abs(committed.Ordinate - again.Ordinate) < 1e-9,
                $"{c.Name}: the committed point is the held position");
        }
    }

    /// <summary>The example wing (a 120 mm rectangle, last interior control point at η 0.9) with LE and TE 40 mm corners:
    /// its blends nearly fill the edge, so an interior drag reaches the blend-start limit long before the 35 mm flat runs out.</summary>
    private static AuthoringSession BlendBoundWing()
    {
        var session = Opened(File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil")));
        True(session.SetTipCornerRadius(Id(), "leading", 0.040).Committed, "LE 40");
        True(session.SetTipCornerRadius(Id(), "trailing", 0.040).Committed, "TE 40");
        return session;
    }

    /// <summary>The edge's last interior control point (cv-5, a free tip handle on the example wing).</summary>
    private static PointView LastInteriorPoint(AuthoringSession session, string rail)
    {
        var view = Planform.View(Bytes(session), "Accepted", 0);
        return (rail == "leading" ? view.Leading : view.Trailing).Points[^2];
    }

    /// <summary>
    /// Ruling 288: an interior drag that would put a blend's start inboard of its edge's last interior control point (the
    /// RTIP2-COPY-05 refusal) stops at that limit while dragging, with the blend hold copy naming the edge; the held frame
    /// still fits, and the release commits it as one undo step. LE drags aft and TE forward, so each edge's blend binds.
    /// </summary>
    private static void T288_InteriorDragHoldsAtBlend()
    {
        foreach (var (rail, aft, edge) in new[] { ("leading", 0.05, "LE"), ("trailing", -0.05, "TE") })
        {
            using var session = BlendBoundWing();
            byte[] before = Bytes(session);
            var point = LastInteriorPoint(session, rail);
            var draft = session.BeginPointGesture(Id(), rail, point.Id);
            var held = session.UpdatePointGesture(draft.Id, draft.Generation, point.SpanMeters, point.Ordinate + aft);
            True(held.Limit is { Kind: GestureLimitKind.BlendStart } limit && limit.Rail == rail && held.Clamped, $"{rail}: the drag holds at the blend start: {held.Limit}");
            Equal($"The {edge} blend reaches its last control point. Reduce a corner radius to move further.", TipChord.HoldText(held.Limit!));
            double moved = (held.Ordinate - point.Ordinate) / aft;
            True(moved > 0 && moved < 1, $"{rail}: the point stops part way: {moved}");
            True(TipCornerState.Of(held.Draft.Bytes)?.FlatTipEdgeMeters is { } flat && flat > 0.005, $"{rail}: the held frame's blends fit");
            session.Apply(Id(), session.Validate(held.Draft.Id, held.Draft.Generation));
            True(Bytes(session).AsSpan().SequenceEqual(held.Draft.Bytes), $"{rail}: the release commits the held frame");
            session.Undo(Id());
            True(Bytes(session).AsSpan().SequenceEqual(before), $"{rail}: the drag is one undo step");
        }
    }

    /// <summary>Ruling 288, typed path: a typed group move past the blend-start limit refuses with the blend reason and names the
    /// most the points can move (the Ruling 96 typed pattern); that amount is admitted.</summary>
    private static void T288_TypedGroupMove()
    {
        using var session = BlendBoundWing();
        byte[] before = Bytes(session);
        string[] ids = [LastInteriorPoint(session, "leading").Id];
        ContractError? error = null;
        try { session.ApplyGroupValue(Id(), new GroupValueCommand("leading", ids, GroupValueMode.MoveBy, GroupValueAxis.Value, 0.05)); }
        catch (ContractError refused) { error = refused; }
        Equal(TipChord.RefusalCode, error?.Code);
        var match = System.Text.RegularExpressions.Regex.Match(error!.Message,
            @"^Moving these points by 50\.00 mm would take the LE blend past its last control point\. The most they can move that way is (\d+\.\d\d) mm\.$");
        True(match.Success, error.Message);
        True(Bytes(session).AsSpan().SequenceEqual(before), "the refusal keeps the bytes");
        double most = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) / 1000;
        True(most > 0 && most < 0.05, "the most is part of the way: " + most);
        session.ApplyGroupValue(Id(), new GroupValueCommand("leading", ids, GroupValueMode.MoveBy, GroupValueAxis.Value, most));
        True(TipCornerState.Of(Bytes(session))?.FlatTipEdgeMeters is not null, "the named amount keeps the blends on their edges");
    }

    /// <summary>
    /// Spec A7: the cost of one interior drag frame, free and held at the flat (Ruling 285) or the blend start (Ruling 288),
    /// against the same frame on a sharp wing (no corner check). MEASURE only; the ceiling catches a search that stopped
    /// being bounded, not a slow machine.
    /// </summary>
    private static void T285_Perf()
    {
        double Median(AuthoringSession session, PointView point, double span, double aft)
        {
            var draft = session.BeginPointGesture(Id(), "leading", point.Id);
            var samples = new double[9];
            long generation = draft.Generation;
            for (int i = -1; i < samples.Length; i++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                generation = session.UpdatePointGesture(draft.Id, generation, point.SpanMeters + span, point.Ordinate + aft + i * 1e-5).Draft.Generation;
                if (i >= 0) samples[i] = watch.Elapsed.TotalMilliseconds;
            }
            session.Cancel(draft.Id);
            Array.Sort(samples);
            return samples[samples.Length / 2];
        }
        using var sharp = Opened(A3Wing());
        using var rounded = NearFlatWing();
        using var blendBound = BlendBoundWing();
        var a3 = InteriorPoint(sharp, "leading");
        double baseline = Median(sharp, a3, -0.02, 0.02), free = Median(rounded, a3, -0.02, 0.02), held = Median(rounded, a3, -0.02, 0.08);
        double blendHeld = Median(blendBound, LastInteriorPoint(blendBound, "leading"), 0, 0.05);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"MEASURE interior-drag frame ms: sharp {baseline:F2}, rounded free {free:F2} (+{free - baseline:F2}), held at flat {held:F2} (+{held - baseline:F2}), held at blend start {blendHeld:F2}"));
        True(held - baseline < 1000 && blendHeld < 1000, "a held frame's search stays bounded");
    }

    private const string FlatHoldCopy = "Flat tip edge is at its minimum, 5 mm. Reduce a corner radius to move the corner further.";

    /// <summary>The spec A3 wing with LE 18 mm and TE 30 mm corners: a 13.34 mm flat tip edge.</summary>
    private static AuthoringSession NearFlatWing()
    {
        var session = Opened(A3Wing());
        True(session.SetTipCornerRadius(Id(), "leading", 0.018).Committed, "LE 18");
        True(session.SetTipCornerRadius(Id(), "trailing", 0.030).Committed, "TE 30");
        return session;
    }

    /// <summary>cv-2, the edge's last interior point (a free tip handle on the A3 wing).</summary>
    private static PointView InteriorPoint(AuthoringSession session, string rail)
    {
        var view = Planform.View(Bytes(session), "Accepted", 0);
        return (rail == "leading" ? view.Leading : view.Trailing).Points[2];
    }

    private static GestureFrame DragInterior(AuthoringSession session, string rail, double spanMeters, double aftMeters)
    {
        var point = InteriorPoint(session, rail);
        var draft = session.BeginPointGesture(Id(), rail, point.Id);
        return session.UpdatePointGesture(draft.Id, draft.Generation, point.SpanMeters + spanMeters, point.Ordinate + aftMeters);
    }

    /// <summary>
    /// Ruling 285: an LE or TE interior point drag that would take the flat tip edge under the minimum stops at it while
    /// dragging, with RTIP2-COPY-11; the release commits the held frame as one undo step. The drag is diagonal, so the hold
    /// is on the gesture parameter (both axes scale together), not on one axis.
    /// </summary>
    private static void T285_InteriorDragHolds()
    {
        const double Span = -0.02;
        foreach (var (rail, aft) in new[] { ("leading", 0.08), ("trailing", -0.06) })
        {
            using var session = NearFlatWing();
            byte[] before = Bytes(session);
            var point = InteriorPoint(session, rail);
            var draft = session.BeginPointGesture(Id(), rail, point.Id);
            var free = session.UpdatePointGesture(draft.Id, draft.Generation, point.SpanMeters + Span / 4, point.Ordinate + aft / 4);
            True(free.Limit is null && !free.Clamped, $"{rail}: a quarter of the drag is free");

            var held = session.UpdatePointGesture(free.Draft.Id, free.Draft.Generation, point.SpanMeters + Span, point.Ordinate + aft);
            True(held.Limit is { Kind: GestureLimitKind.TipMinimum, FlatTipEdge: true } && held.Clamped, $"{rail}: the drag holds at the flat minimum: {held.Limit}");
            Equal(FlatHoldCopy, TipChord.HoldText(held.Limit!));
            double flat = TipCornerState.Of(held.Draft.Bytes)!.FlatTipEdgeMeters!.Value;
            True(flat >= 0.005 - 1e-9 && flat < 0.005 + 2e-5, $"{rail}: held at the minimum flat: {Mm(flat)}");
            double tAft = (held.Ordinate - point.Ordinate) / aft, tSpan = (held.SpanMeters - point.SpanMeters) / Span;
            True(tAft > 0.25 && tAft < 1 && Math.Abs(tSpan - tAft) < 1e-4, $"{rail}: held on the gesture parameter: span {tSpan}, aft {tAft}");

            var further = session.UpdatePointGesture(held.Draft.Id, held.Draft.Generation, point.SpanMeters + 2 * Span, point.Ordinate + 2 * aft);
            True(further.Limit is { FlatTipEdge: true }, $"{rail}: a frame further past stays held");
            session.Apply(Id(), session.Validate(further.Draft.Id, further.Draft.Generation));
            True(Bytes(session).AsSpan().SequenceEqual(further.Draft.Bytes), $"{rail}: the release commits the held frame");
            Equal(new TipCorners(0.018, 0.030, false), Accepted(session).Corners);
            session.Undo(Id());
            True(Bytes(session).AsSpan().SequenceEqual(before), $"{rail}: the drag is one undo step");
        }
    }

    /// <summary>
    /// Ruling 285 boundaries. Round tip re-derives the radii whenever an edge moves (spec A5.4), so the flat stays at the
    /// minimum and an interior drag never holds. A sharp wing's tip chord is its corner chord, which an interior point
    /// never moves: the drag is unchanged.
    /// </summary>
    private static void T285_RoundAndSharp()
    {
        using (var round = Opened(A3Wing()))
        {
            True(round.SetTipCornerShape(Id(), "round").Committed, "Round tip");
            var frame = DragInterior(round, "leading", -0.02, 0.08);
            True(frame.Limit is null && !frame.Clamped, "a Round tip interior drag is free: " + frame.Limit);
            round.Apply(Id(), round.Validate(frame.Draft.Id, frame.Draft.Generation));
            double flat = TipCornerState.Of(Bytes(round))!.FlatTipEdgeMeters!.Value;
            True(flat >= 0.005 - 1e-9 && flat < 0.005 + 2e-5, "Round tip keeps the flat at the minimum: " + Mm(flat));
            True(Accepted(round).Corners.Round, "still Round tip");
        }
        using var sharp = Opened(A3Wing());
        var moved = DragInterior(sharp, "leading", -0.02, 0.08);
        True(moved.Limit is null && !moved.Clamped, "a sharp interior drag is free: " + moved.Limit);
        sharp.Apply(Id(), sharp.Validate(moved.Draft.Id, moved.Draft.Generation));
        True(Math.Abs(WingEstimates.Chord(Accepted(sharp), 1) - 0.060) <= 1e-9, "the sharp tip chord is the corner chord");
    }

    /// <summary>
    /// Ruling 285, typed path: a typed group move is one value, not a gesture, so it cannot stop part way. It refuses with
    /// the flat-edge reason and names the most the points can move (the Ruling 96 typed pattern); that amount is admitted.
    /// </summary>
    private static void T285_TypedGroupMove()
    {
        using var session = NearFlatWing();
        byte[] before = Bytes(session);
        string[] ids = [InteriorPoint(session, "leading").Id];
        ContractError? error = null;
        try { session.ApplyGroupValue(Id(), new GroupValueCommand("leading", ids, GroupValueMode.MoveBy, GroupValueAxis.Value, 0.08)); }
        catch (ContractError refused) { error = refused; }
        Equal(TipChord.RefusalCode, error?.Code);
        var match = System.Text.RegularExpressions.Regex.Match(error!.Message,
            @"^Moving these points by 80\.00 mm would take the flat tip edge below 5 mm\. The most they can move that way is (\d+\.\d\d) mm\.$");
        True(match.Success, error.Message);
        True(Bytes(session).AsSpan().SequenceEqual(before), "the refusal keeps the bytes");
        double most = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) / 1000;
        True(most > 0.02 && most < 0.08, "the most is part of the way: " + most);
        session.ApplyGroupValue(Id(), new GroupValueCommand("leading", ids, GroupValueMode.MoveBy, GroupValueAxis.Value, most));
        double flat = TipCornerState.Of(Bytes(session))!.FlatTipEdgeMeters!.Value;
        True(flat >= 0.005 - 1e-9 && flat < 0.005 + 2e-5, "the named amount keeps the flat at the minimum: " + Mm(flat));
    }

    /// <summary>
    /// Ruling 280: on a rounded wing "Tip chord" is the flat tip edge — typing it sets the flat edge, #tip_chord reads it —
    /// and "Corner chord" sets the authored corner span. Sharp wings read one number for both; Round tip refuses the typed
    /// tip chord because the rule sets it.
    /// </summary>
    private static void T11_TipChordIsFlat()
    {
        const double Tolerance = 1e-7;
        using (var session = Opened(A3Wing()))
        {
            True(session.SetTipCornerRadius(Id(), "leading", 0.008).Committed, "LE radius");
            True(session.SetTipCornerRadius(Id(), "trailing", 0.005).Committed, "TE radius");
            var before = Accepted(session);
            double flat = WingEstimates.Chord(before, 1), corner = TipCornerMath.CornerChordMeters(before);
            True(corner - flat > 1e-3, $"the blends shorten the flat edge: corner {corner}, flat {flat}");

            session.ApplyChord(Id(), new DimensionCommand("tip-chord", "50"));
            var typed = Accepted(session);
            True(Math.Abs(WingEstimates.Chord(typed, 1) - 0.050) <= Tolerance, "typed tip chord is the flat edge: " + WingEstimates.Chord(typed, 1));
            True(TipCornerMath.CornerChordMeters(typed) > 0.050 + 1e-3, "the corner chord sits outside the flat edge");
            Equal(new TipCorners(0.008, 0.005, false), typed.Corners);

            session.ApplyChord(Id(), new DimensionCommand("tip-chord", "#tip_chord + 2 mm"));
            True(Math.Abs(WingEstimates.Chord(Accepted(session), 1) - 0.052) <= Tolerance, "#tip_chord reads the flat edge");

            session.ApplyChord(Id(), new DimensionCommand("corner-chord", "70"));
            True(Math.Abs(TipCornerMath.CornerChordMeters(Accepted(session)) - 0.070) <= 1e-9, "corner chord sets the authored span");

            session.SetTipCornerShape(Id(), "round");
            byte[] round = session.Snapshot().Source;
            Refuses("DSL-LOCK", () => session.ApplyChord(Id(), new DimensionCommand("tip-chord", "50")));
            Equal(Convert.ToBase64String(round), Convert.ToBase64String(session.Snapshot().Source));
        }
        using (var sharp = Opened(A3Wing()))
        {
            sharp.ApplyChord(Id(), new DimensionCommand("tip-chord", "55"));
            var tip = Accepted(sharp);
            True(Math.Abs(WingEstimates.Chord(tip, 1) - 0.055) <= 1e-9 && Math.Abs(TipCornerMath.CornerChordMeters(tip) - 0.055) <= 1e-9,
                "sharp corners: tip chord and corner chord are one number");
        }
    }

    private static string Id() => Guid.NewGuid().ToString("D");
    private static void True(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    /// <summary>The spec A3 wing: root chord 112.4 mm, corners at LE 26 mm and TE 86 mm (corner chord 60 mm).</summary>
    private static byte[] A3Wing(string name = "Test Foil") => RoundedTipTests.BuildFoil("4.1", 457.5,
        "degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.33, 0), (0.67, 12), (1, 26)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]",
        "degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 112.4), (0.33, 112.4), (0.67, 100), (1, 86)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]",
        "tip open", name: name);

    private static Definition Accepted(AuthoringSession session) => FoilSource.Parse(session.Snapshot().Source).Definition!;

    private static string Mm(double meters) => (meters * 1e3).ToString("0.00", CultureInfo.InvariantCulture);

    private static AuthoringSession Opened(byte[] source)
    {
        var session = new AuthoringSession();
        session.Open(source, Id(), acceptIdInsertion: true);
        return session;
    }

    private static void T04_SetRadiusUndoAndRefusals()
    {
        using var session = Opened(A3Wing());
        byte[] start = session.Snapshot().Source;
        var sharp = Accepted(session);
        True(TipCornerMath.MaxRadiusMeters(sharp, "leading") > 0.018 && TipCornerMath.MaxRadiusMeters(sharp, "trailing") > 0.010, "fixture: 18 / 10 mm fit");

        var le = session.SetTipCornerRadius(Id(), "leading", 0.018);
        True(le.Committed, $"LE 18 mm commits: {le.Code} {le.Reason}");
        True(Utf8.GetString(session.Snapshot().Source).StartsWith("foildsl \"4.3\"", StringComparison.Ordinal), "the commit upgrades the header to 4.3");
        Equal(new TipCorners(0.018, 0, false), Accepted(session).Corners);
        Equal((double?)0.018, le.RadiusMeters);
        True(session.SetTipCornerRadius(Id(), "trailing", 0.010).Committed, "TE 10 mm commits");
        Equal(new TipCorners(0.018, 0.010, false), Accepted(session).Corners);
        Equal(sharp.Curves["leading"].Points[^1][1], Accepted(session).Curves["leading"].Points[^1][1]);

        var state = TipCornerState.Of(session.Snapshot().Source)!;
        Equal("radius", state.Shape);
        Equal((double?)0.018, state.LeadingRadiusMeters);
        Equal((double?)0.010, state.TrailingRadiusMeters);
        True(Math.Abs(state.CornerChordMeters - 0.060) < 1e-12, "corner chord 60 mm");
        True(state.LeadingBlendMeters > 0.015 && state.TrailingBlendMeters > 0.008, "both blends use tip edge");
        True(Math.Abs(state.CornerChordMeters - state.LeadingBlendMeters!.Value - state.TrailingBlendMeters!.Value - state.FlatTipEdgeMeters!.Value) < 1e-12, "flat = corner chord − blends");
        Equal(0.005, state.MinimumMeters);
        True(state.LeadingMaxRadiusMeters > 0.018 && state.TrailingMaxRadiusMeters > 0.010, "max radii above the stored radii");

        // Each commit is one undo step; two undos restore the 4.1 bytes, header included.
        session.Undo(Id());
        Equal(new TipCorners(0.018, 0, false), Accepted(session).Corners);
        session.Undo(Id());
        True(session.Snapshot().Source.AsSpan().SequenceEqual(start), "Undo restores the original 4.1 bytes");
        session.Redo(Id()); session.Redo(Id());

        // Too large: the flat tip edge would fall below the minimum (RTIP2-COPY-04). The bytes do not move.
        byte[] before = session.Snapshot().Source;
        var current = Accepted(session);
        True(TipCornerMath.Blend(current, "leading", 0.060) is not null, "fixture: a 60 mm blend still fits the edge");
        double max = TipCornerMath.MaxRadiusMeters(current, "leading");
        var tooBig = session.SetTipCornerRadius(Id(), "leading", 0.060);
        Equal(false, tooBig.Committed);
        Equal(TipCornerMath.BoundsCode, tooBig.Code);
        Equal((double?)max, tooBig.LimitMeters);
        Equal($"A 60.00 mm radius leaves less than 5.00 mm of flat tip edge (the minimum tip chord). Largest that fits: {Mm(max)} mm.", tooBig.Reason);
        True(session.Snapshot().Source.AsSpan().SequenceEqual(before), "a refusal keeps the accepted bytes");

        // The blend would leave the edge (RTIP2-COPY-05).
        True(TipCornerMath.Blend(current, "leading", 0.5) is null, "fixture: a 500 mm blend does not fit the edge");
        var offEdge = session.SetTipCornerRadius(Id(), "leading", 0.5);
        Equal(TipCornerMath.BoundsCode, offEdge.Code);
        Equal($"A 500.00 mm radius needs more of the edge than its last control point allows. Largest that fits: {Mm(max)} mm.", offEdge.Reason);
        True(session.Snapshot().Source.AsSpan().SequenceEqual(before), "a refusal keeps the accepted bytes");

        Equal("DSL-UNIT", session.SetTipCornerRadius(Id(), "leading", -0.001).Code);
        Equal("DSL-UNIT", session.SetTipCornerRadius(Id(), "leading", double.NaN).Code);
        Equal("DSL-TARGET", session.SetTipCornerRadius(Id(), "twist", 0.01).Code);

        // "Use <max> mm" commits exactly the named value.
        var useMax = session.SetTipCornerRadius(Id(), "leading", tooBig.LimitMeters!.Value);
        True(useMax.Committed, $"the largest radius that fits commits: {useMax.Code} {useMax.Reason}");
        Equal(max, Accepted(session).Corners.Leading);

        // 0 on both edges is sharp: no clause.
        True(session.SetTipCornerRadius(Id(), "leading", 0).Committed, "LE 0 commits");
        True(session.SetTipCornerRadius(Id(), "trailing", 0).Committed, "TE 0 commits");
        True(Accepted(session).Corners.IsSharp, "both 0 is sharp");
        Equal(false, Utf8.GetString(session.Snapshot().Source).Contains("corners", StringComparison.Ordinal));
    }

    private static void T04_Shapes()
    {
        using var session = Opened(A3Wing());
        // A fresh wing seeds 12 / 8 mm.
        var seeded = session.SetTipCornerShape(Id(), "radius");
        True(seeded.Committed, $"Rounded corners commits: {seeded.Code} {seeded.Reason}");
        Equal(new TipCorners(0.012, 0.008, false), Accepted(session).Corners);
        True(session.SetTipCornerRadius(Id(), "leading", 0.018).Committed, "LE 18");

        var round = session.SetTipCornerShape(Id(), "round");
        True(round.Committed, $"Round tip commits: {round.Code} {round.Reason}");
        Equal(true, Accepted(session).Corners.Round);
        var state = TipCornerState.Of(session.Snapshot().Source)!;
        Equal("round", state.Shape);
        True(Math.Abs(state.FlatTipEdgeMeters!.Value - state.MinimumMeters) <= 1e-5, "round tip keeps the minimum flat");
        Equal(state.LeadingRadiusMeters, state.TrailingRadiusMeters);

        byte[] roundBytes = Bytes(session);
        var locked = session.SetTipCornerRadius(Id(), "leading", 0.01);
        Equal("DSL-LOCK", locked.Code);
        Equal("Set by Round tip", locked.Reason);
        True(Bytes(session).AsSpan().SequenceEqual(roundBytes), "a refusal keeps the accepted bytes");

        True(session.SetTipCornerShape(Id(), "sharp").Committed, "Sharp commits");
        True(Accepted(session).Corners.IsSharp, "Sharp removes the clause");
        Equal(false, Utf8.GetString(Bytes(session)).Contains("corners", StringComparison.Ordinal));

        // Rounded corners from Sharp seeds the last non-zero radii.
        True(session.SetTipCornerShape(Id(), "radius").Committed, "Rounded corners again");
        Equal(new TipCorners(0.018, 0.008, false), Accepted(session).Corners);
        Equal("DSL-TARGET", session.SetTipCornerShape(Id(), "oval").Code);

        // Round tip on a corner chord below the minimum is the tip-chord refusal.
        byte[] smallTip = RoundedTipTests.BuildFoil("4.1", 457.5,
            "degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.33, 0), (0.67, 25), (1, 50)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]",
            "degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 112.4), (0.33, 112.4), (0.67, 85), (1, 54)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]");
        using var small = Opened(smallTip);
        byte[] smallBefore = Bytes(small);
        Equal(TipChord.RefusalCode, small.SetTipCornerShape(Id(), "round").Code);
        True(Bytes(small).AsSpan().SequenceEqual(smallBefore), "a refusal keeps the accepted bytes");

        // A legacy vertical tip tangent locks that edge's corner (RTIP2-COPY-08).
        using var legacy = Opened(A3Wing());
        True(legacy.SetTipTangent(Id(), "leading", true).Committed, "legacy vertical LE tangent");
        byte[] legacyBefore = Bytes(legacy);
        var lockedLe = legacy.SetTipCornerRadius(Id(), "leading", 0.01);
        Equal("DSL-LOCK", lockedLe.Code);
        Equal(LegacyCopy, lockedLe.Reason);
        var lockedRound = legacy.SetTipCornerShape(Id(), "round");
        Equal("DSL-LOCK", lockedRound.Code);
        True(Bytes(legacy).AsSpan().SequenceEqual(legacyBefore), "refusals keep the accepted bytes");
    }

    private static byte[] Bytes(AuthoringSession session) => session.Snapshot().Source;

    private static GestureFrame DragCorner(AuthoringSession session, string rail, double deltaMeters)
    {
        var view = Planform.View(Bytes(session), "Accepted", 0);
        var point = (rail == "leading" ? view.Leading : view.Trailing).Points[^1];
        var draft = session.BeginPointGesture(Id(), rail, point.Id);
        return session.UpdatePointGesture(draft.Id, draft.Generation, point.SpanMeters, point.Ordinate + deltaMeters);
    }

    private static void T04_CornerDrag()
    {
        using var session = Opened(A3Wing());
        True(session.SetTipCornerRadius(Id(), "leading", 0.018).Committed, "LE 18");
        True(session.SetTipCornerRadius(Id(), "trailing", 0.010).Committed, "TE 10");
        double flat0 = TipCornerState.Of(Bytes(session))!.FlatTipEdgeMeters!.Value;

        // US-RT2: drag the LE corner 4 mm aft. The radii stay, the blend follows and the flat shrinks by about 4 mm.
        var aft = DragCorner(session, "leading", 0.004);
        Equal(null, aft.Limit);
        session.Apply(Id(), session.Validate(aft.Draft.Id, aft.Draft.Generation));
        Equal(new TipCorners(0.018, 0.010, false), Accepted(session).Corners);
        True(Utf8.GetString(Bytes(session)).StartsWith("foildsl \"4.3\"", StringComparison.Ordinal), "the drag keeps the 4.3 header");
        double flat1 = TipCornerState.Of(Bytes(session))!.FlatTipEdgeMeters!.Value;
        True(Math.Abs(flat0 - flat1 - 0.004) < 0.0005, $"flat shrinks by about 4 mm: {Mm(flat0)} → {Mm(flat1)}");

        // A drag that would leave less than the minimum flat holds at it, with RTIP2-COPY-11.
        var held = DragCorner(session, "trailing", -0.050);
        True(held.Limit is { Kind: GestureLimitKind.TipMinimum, FlatTipEdge: true }, "the drag holds at the flat minimum");
        Equal("Flat tip edge is at its minimum, 5 mm. Reduce a corner radius to move the corner further.", TipChord.HoldText(held.Limit!));
        double heldFlat = TipCornerState.Of(held.Draft.Bytes)!.FlatTipEdgeMeters!.Value;
        True(heldFlat >= 0.005 - 1e-9 && heldFlat < 0.005 + 2e-5, "held at the minimum flat: " + Mm(heldFlat));
        session.Apply(Id(), session.Validate(held.Draft.Id, held.Draft.Generation));
        Equal(new TipCorners(0.018, 0.010, false), Accepted(session).Corners);

        // A point edit re-prints the rail (PrintCurve) and keeps the corners and the 4.3 header.
        session.ApplyPointCommand(Id(), new PointCommand.AddPoint("leading", 0.5));
        Equal(new TipCorners(0.018, 0.010, false), Accepted(session).Corners);
        Equal("4.3", Accepted(session).Version);

        // A sharp wing keeps the tip-chord hold copy.
        using var sharp = Opened(A3Wing());
        var sharpHeld = DragCorner(sharp, "trailing", -0.058);
        True(sharpHeld.Limit is { Kind: GestureLimitKind.TipMinimum, FlatTipEdge: false }, "a sharp drag holds at the tip chord minimum");
        Equal("Tip chord is at its minimum, 5 mm.", TipChord.HoldText(sharpHeld.Limit!));
        sharp.Cancel(sharpHeld.Draft.Id);
    }

    private static void T04_ReceiptsAndTelemetry()
    {
        const string secret = "SecretUserWing_C_Users_Alice";
        using var session = Opened(A3Wing(secret));
        string radiusOp = Id(), shapeOp = Id();
        True(session.SetTipCornerRadius(radiusOp, "leading", 0.018).Committed, "LE 18");
        True(session.SetTipCornerShape(shapeOp, "round").Committed, "round");
        // A retried operation id returns the same accepted revision.
        var retried = session.SetTipCornerShape(shapeOp, "round");
        Equal(session.Snapshot().AcceptedId, retried.AcceptedId);
        session.SetTipCornerRadius(Id(), "leading", 0.01);   // refused under Round tip: telemetry records it

        var env = session.Envelope();
        Equal("tip-corner", env.Accepted[^2].Edit!.Rail);
        Equal("leading", env.Accepted[^2].Edit!.Curve);
        Equal("tip-corner-shape", env.Accepted[^1].Edit!.Rail);
        Equal("round", env.Accepted[^1].Edit!.VertexId);
        using (var reopened = new AuthoringSession())
        {
            reopened.Reopen(session.SaveImage());
            Equal(true, Accepted(reopened).Corners.Round);
        }

        void Forged(int index, Func<EditReceipt, EditReceipt> forge)
        {
            var rows = env.Accepted.ToArray();
            rows[index] = rows[index] with { Edit = forge(rows[index].Edit!) };
            byte[] image = NativeProject.Encode(env with { Accepted = rows });
            Refuses("DOC-REFERENCE", () => { using var s = new AuthoringSession(); s.Reopen(image); });
        }
        Forged(env.Accepted.Length - 2, edit => edit with { Rule = "vertical" });
        Forged(env.Accepted.Length - 2, edit => edit with { Curve = "twist" });
        Forged(env.Accepted.Length - 1, edit => edit with { VertexId = "sharp" });
        Forged(env.Accepted.Length - 1, edit => edit with { Curve = "leading" });

        var events = session.ReadLocalEvents();
        True(events.Any(e => e.TipEdit is { Kind: "corner", Rail: "leading", Outcome: "ok" }), "tip.edit corner recorded");
        True(events.Any(e => e.TipEdit is { Kind: "corner-shape", Rail: null, Outcome: "ok" }), "tip.edit corner-shape recorded");
        True(events.Any(e => e.TipEdit is { Kind: "corner", Outcome: "refused", Code: "DSL-LOCK" }), "the refusal is recorded");
        string serialized = JsonSerializer.Serialize(events);
        foreach (string forbidden in new[] { secret, "Alice", "cv-3", radiusOp, shapeOp })
            True(!serialized.Contains(forbidden, StringComparison.OrdinalIgnoreCase), "telemetry must not contain " + forbidden);
    }
}
