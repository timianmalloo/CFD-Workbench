using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;
using static CfdWorkbench.Core.Tests.PointGestureTests;

namespace CfdWorkbench.Core.Tests;

// M1.2c section draft in Core (docs/design/m12c-section-editor.md §3.3, §5.1, §9, §10, §12.4 SDR). Fixtures are
// shared-basis until GCRT merges. The SetType/SetTangent/InsertAnchor checks register when SPT merges (seam S-8).
internal static class SectionDraftTests
{
    internal static void Run()
    {
        Check("SectionDraft_Begin_CursorZeroBytesEqualBase", () =>
        {
            using var session = Opened();
            var accepted = session.Snapshot();
            var view = session.BeginSectionDraft(Id(), 0);
            Equal(0, view.Cursor);
            Equal(0, view.StepCount);
            Equal(0L, view.Generation);
            Same(accepted.Source, view.Bytes);
            Equal(accepted.AcceptedId, view.BaseAcceptedId);
            Equal("section-a", view.Profile);
            Equal(SectionScope.Shared, view.Scope);
            Equal(ThicknessIntent.KeepCurrent, view.Intent);
            Equal(true, view.Last is null);
        });
        Check("SectionDraft_StepThenUndoThenRedo_BytesRestoredExactly", () =>
        {
            using var session = Opened();
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            var stepped = session.ApplySectionStep(id, begun.Generation, Raise(begun, "cv-3", 0.01));
            Equal(false, stepped.Bytes.AsSpan().SequenceEqual(begun.Bytes));
            var undone = session.UndoSectionStep(id);
            Same(begun.Bytes, undone.Bytes);
            Same(begun.Bytes, session.Snapshot().Draft!.Bytes);
            Equal(0, undone.Cursor);
            Equal(1, undone.StepCount);
            var redone = session.RedoSectionStep(id);
            Same(stepped.Bytes, redone.Bytes);
            Same(stepped.Bytes, session.Snapshot().Draft!.Bytes);
            Equal(1, redone.Cursor);
            Equal(true, stepped.Generation > begun.Generation && undone.Generation > stepped.Generation && redone.Generation > undone.Generation);
        });
        Check("SectionDraft_StepAfterUndo_DropsRedoTail", () =>
        {
            using var session = Opened();
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            var first = session.ApplySectionStep(id, begun.Generation, Raise(begun, "cv-3", 0.01));
            var second = session.ApplySectionStep(id, first.Generation, Raise(first, "cv-4", 0.01));
            Equal(2, second.StepCount);
            var undone = session.UndoSectionStep(id);
            Equal(1, undone.Cursor);
            var branch = session.ApplySectionStep(id, undone.Generation, Raise(undone, "cv-2", -0.005));
            Equal(2, branch.Cursor);
            Equal(2, branch.StepCount);
            Equal(false, branch.Bytes.AsSpan().SequenceEqual(second.Bytes));
            var redo = session.RedoSectionStep(id);
            Equal(2, redo.Cursor);
            Same(branch.Bytes, redo.Bytes);
            Same(first.Bytes, session.UndoSectionStep(id).Bytes);
        });
        Check("SectionDraft_CursorEnds_UndoRedoNoChange", () =>
        {
            using var session = Opened();
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            var atStart = session.UndoSectionStep(id);
            Same(begun.Bytes, atStart.Bytes);
            Equal(0, atStart.Cursor);
            Equal(begun.Generation, atStart.Generation);
            Equal(begun.Generation, session.RedoSectionStep(id).Generation);
            var stepped = session.ApplySectionStep(id, begun.Generation, Raise(begun, "cv-3", 0.01));
            var atEnd = session.RedoSectionStep(id);
            Same(stepped.Bytes, atEnd.Bytes);
            Equal(1, atEnd.Cursor);
            Equal(stepped.Generation, atEnd.Generation);
        });
        Check("SectionDraft_SecondDraftWhileOpen_DslDraftOwned", () =>
        {
            using var session = Opened();
            string id = Id();
            session.BeginSectionDraft(id, 0);
            Refuses("DSL-DRAFT-OWNED", () => session.BeginSectionDraft(Id(), 1));
            Refuses("DSL-DRAFT-OWNED", () => session.BeginPointGesture(Id(), "leading", "cv-2"));
            session.Cancel(id);
            Refuses("DSL-DRAFT-REUSED", () => session.BeginSectionDraft(id, 0));
        });
        Check("SectionDraft_RefusedStep_DraftBytesUnchanged", () =>
        {
            using var session = Opened();
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            var stepped = session.ApplySectionStep(id, begun.Generation, Raise(begun, "cv-3", 0.01));
            var (x, y) = Point(stepped, SurfaceSide.Upper, "cv-3");
            Refuses("DSL-LOCK", () => session.ApplySectionStep(id, stepped.Generation, new SectionStep.Move(SurfaceSide.Upper, "cv-0", 0, 0.01)));
            Refuses("DSL-PROFILE-ORDER", () => session.ApplySectionStep(id, stepped.Generation, new SectionStep.Move(SurfaceSide.Upper, "cv-3", 0.99, y)));
            Refuses("DSL-LOCK", () => session.ApplySectionStep(id, stepped.Generation, new SectionStep.Delete(SurfaceSide.Lower, "cv-0")));
            Refuses("DSL-CONFLICT", () => session.ApplySectionStep(id, begun.Generation, new SectionStep.Move(SurfaceSide.Upper, "cv-3", x, y)));
            var draft = session.Snapshot().Draft!;
            Same(stepped.Bytes, draft.Bytes);
            Equal(stepped.Generation, draft.Generation);
            var view = session.UndoSectionStep(id);
            Equal(0, view.Cursor);
            Equal(1, view.StepCount);
        });
        Check("SectionDraft_FinishUncertified_Refused", () =>
        {
            using var session = Opened();
            int rows = session.Envelope().Accepted.Length;
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            var (x, _) = Point(begun, SurfaceSide.Upper, "cv-3");
            var crossed = session.ApplySectionStep(id, begun.Generation, new SectionStep.Move(SurfaceSide.Upper, "cv-3", x, -0.3));
            var assessment = session.AssessSection(id, crossed.Generation, CancellationToken.None);
            Equal(false, assessment.Status == GeometryStatus.Certified);
            Equal("DSL-PROFILE-CROSS", assessment.Code);
            Refuses("DSL-NOT-ASSESSED", () => session.FinishSection(Id(), assessment));
            Equal(rows, session.Envelope().Accepted.Length);
            Equal(id, session.Snapshot().Draft!.Id);
        });
        Check("SectionDraft_FinishBytesEqualBase_NoRow", () =>
        {
            using var session = Opened();
            var before = session.Envelope();
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            session.ApplySectionStep(id, begun.Generation, Raise(begun, "cv-3", 0.01));
            var back = session.UndoSectionStep(id);
            var assessment = session.AssessSection(id, back.Generation, CancellationToken.None);
            Equal(GeometryStatus.Certified, assessment.Status);
            Equal<string?>(null, session.FinishSection(Id(), assessment));
            var after = session.Envelope();
            Equal(before.Accepted.Length, after.Accepted.Length);
            Equal(before.Cursors.Length, after.Cursors.Length);
            Equal(true, session.Snapshot().Draft is null);
            Same(begun.Bytes, session.Snapshot().Source);
        });
        Check("SectionDraft_FinishSixSteps_OneAcceptedRow", () =>
        {
            using var session = Opened();
            var before = session.Envelope();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            foreach (string vertex in new[] { "cv-2", "cv-3", "cv-4", "cv-5", "cv-3", "cv-2" })
                view = session.ApplySectionStep(id, view.Generation, Raise(view, vertex, 0.002));
            Equal(6, view.Cursor);
            var assessment = session.AssessSection(id, view.Generation, CancellationToken.None);
            Equal(GeometryStatus.Certified, assessment.Status);
            string? accepted = session.FinishSection(Id(), assessment);
            var after = session.Envelope();
            Equal(before.Accepted.Length + 1, after.Accepted.Length);
            Equal(before.Cursors.Length + 1, after.Cursors.Length);
            Equal(accepted, after.Accepted[^1].Id);
            Equal("section", after.Accepted[^1].Edit!.Rail);
            Equal("section-a", after.Accepted[^1].Edit!.VertexId);
            Same(view.Bytes, session.Snapshot().Source);
            Equal(true, session.Snapshot().Draft is null);
        });
        Check("SectionDraft_Cancel_UndoDepthAndBytesUnchanged", () =>
        {
            using var session = Opened();
            var before = session.Envelope();
            var snapshot = session.Snapshot();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.01));
            session.ApplySectionStep(id, view.Generation, new SectionStep.MakeUnique());
            session.Cancel(id);
            var after = session.Envelope();
            Equal(before.Accepted.Length, after.Accepted.Length);
            Equal(before.Cursors.Length, after.Cursors.Length);
            Equal(snapshot.AcceptedId, session.Snapshot().AcceptedId);
            Same(snapshot.Source, session.Snapshot().Source);
            Equal(true, session.Snapshot().Draft is null);
            Equal(snapshot.AcceptedId, session.Undo(Id()));
        });
        Check("SectionDraft_MakeUniqueThenCancel_NoCopyLeft", () =>
        {
            using var session = Opened();
            byte[] original = session.Snapshot().Source;
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.MakeUnique());
            Equal("section-a-i1", view.Profile);
            session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.01));
            session.Cancel(id);
            Same(original, session.Snapshot().Source);
            Equal(false, Encoding.UTF8.GetString(session.Snapshot().Source).Contains("section-a-i1", StringComparison.Ordinal));
            Equal(1, FoilSource.Parse(session.Snapshot().Source).Definition!.Profiles.Length);
        });
        Check("SectionDraft_FinishThenUndo_SourceAndAssignmentsRestored", () =>
        {
            using var session = Opened();
            byte[] original = session.Snapshot().Source;
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.MakeUnique());
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.01));
            session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
            Equal("section-a-i1", Assigned(session.Snapshot().Source, 0));
            session.Undo(Id());
            Same(original, session.Snapshot().Source);
            Equal("section-a", Assigned(session.Snapshot().Source, 0));
            Equal("section-a", Assigned(session.Snapshot().Source, 1));
        });
        Check("SectionDraft_SharedFinish_BothAssignmentsReadNewProfile", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.01));
            double raised = Point(view, SurfaceSide.Upper, "cv-3").Y;
            session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
            byte[] source = session.Snapshot().Source;
            Equal("section-a", Assigned(source, 0));
            Equal("section-a", Assigned(source, 1));
            Equal(raised, session.ProfileAt(0).Upper.Single(vertex => vertex.Id == "cv-3").Y);
            Equal(raised, session.ProfileAt(1).Upper.Single(vertex => vertex.Id == "cv-3").Y);
        });
        Check("SectionDraft_MakeUnique_RootGetsCopyTipKeepsSource", () =>
        {
            using var session = Opened();
            string originalBlock = ProfileBlock(Encoding.UTF8.GetString(session.Snapshot().Source), "section-a");
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.MakeUnique());
            Equal(SectionScope.Independent, view.Scope);
            Equal("section-a-i1", view.Profile);
            Equal(0d, view.Last!.MaxChange);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.01));
            session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
            byte[] source = session.Snapshot().Source;
            Equal("section-a-i1", Assigned(source, 0));
            Equal("section-a", Assigned(source, 1));
            Equal(originalBlock, ProfileBlock(Encoding.UTF8.GetString(source), "section-a"));
            Equal("section-a-i1", session.Envelope().Accepted[^1].Edit!.VertexId);
            Equal(false, session.ProfileAt(0).Upper.Single(v => v.Id == "cv-3").Y == session.ProfileAt(1).Upper.Single(v => v.Id == "cv-3").Y);
        });
        Check("SectionDraft_UseSourceThickness_ReportsTargetsAndAffectedEta", () =>
        {
            using var session = Opened();
            byte[] original = session.Snapshot().Source;
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.02));
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.Thickness(ThicknessIntent.UseSource));
            Equal(ThicknessIntent.UseSource, view.Intent);
            var proposal = view.Last!.Thickness ?? throw new InvalidOperationException("Missing thickness proposal.");
            Equal(2, proposal.TargetEta.Count);
            Equal(0d, proposal.TargetEta[0]);
            Equal(1d, proposal.TargetEta[1]);
            Equal(proposal.TargetThickness[0], proposal.TargetThickness[1]);
            foreach (double residual in proposal.Residuals)
                if (!(Math.Abs(residual) <= 1e-9)) throw new InvalidOperationException("Residual " + residual);
            Equal(true, 0 <= proposal.AffectedEtaStart && proposal.AffectedEtaStart < proposal.AffectedEtaEnd && proposal.AffectedEtaEnd <= 1);
            Equal(false, CurveText(original, "thickness") == CurveText(view.Bytes, "thickness"));
            var assessment = session.AssessSection(id, view.Generation, CancellationToken.None);
            Equal(GeometryStatus.Certified, assessment.Status);
            session.FinishSection(Id(), assessment);
            Equal(ThicknessIntent.UseSource, session.Envelope().Accepted[^1].Edit!.Intent);
            string kept = Id();
            var keptView = session.BeginSectionDraft(kept, 0);
            keptView = session.ApplySectionStep(kept, keptView.Generation, new SectionStep.Thickness(ThicknessIntent.KeepCurrent));
            Equal(CurveText(session.Snapshot().Source, "thickness"), CurveText(keptView.Bytes, "thickness"));
        });
        Check("SectionDraft_UseSourceInfeasible_FinishBlocked", () =>
        {
            // assume: Geometry.Assess rejects every non-root_mirror lock, so no admitted base holds a value lock; the lock is
            // written into the open draft as ThicknessIntentTests does. A false reading would be Open admitting that source.
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            ReplaceDraftBytes(session, WithValueLock(view.Bytes, 0.05));
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.Thickness(ThicknessIntent.UseSource));
            var assessment = session.AssessSection(id, view.Generation, CancellationToken.None);
            Equal(false, assessment.Status == GeometryStatus.Certified);
            Equal("DSL-LOCK", assessment.Code);
            int rows = session.Envelope().Accepted.Length;
            Refuses("DSL-NOT-ASSESSED", () => session.FinishSection(Id(), assessment));
            Equal(rows, session.Envelope().Accepted.Length);
        });
        Check("SectionDraft_ImportStep_ReportsResidualAndProvenance", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            // DR-M12D-3 a: Import runs as a shared Replace in place (m12d §3.6); the Example's own section, sampled, fits the
            // current spacing, so the section keeps its name, scope and points, and the report carries the file's hash.
            byte[] dat = ExampleSectionSelig();
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.Import(dat));
            var report = view.Last!.Import ?? throw new InvalidOperationException("Missing import report.");
            Equal("replace", view.Last.Kind);
            Equal("current", report.Basis);
            Equal(true, report.MaxResidual * 0.120 <= 10e-6);
            Equal(true, report.Provenance.Contains(Identity.Sha256(dat), StringComparison.Ordinal));
            Equal(view.Last.UpperPoints, report.VertexCount);
            Equal("section-a", view.Profile);
            Equal(SectionScope.Shared, view.Scope);
            var assessment = session.AssessSection(id, view.Generation, CancellationToken.None);
            Equal(GeometryStatus.Certified, assessment.Status);
            Equal(report, assessment.ImportReport);
        });
        Check("SectionDraft_FairStep_ReportsAchievedDeviation", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.004));
            var (_, expected) = FoilSource.FairProfile(view.Bytes, "section-a", 1e-3, PreserveEnds.Position);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.Fair(null, 1e-3, PreserveEnds.Position));
            Equal("fair", view.Last!.Kind);
            Equal(expected.MaxDeviation, view.Last.MaxChange);
            Equal(true, view.Last.MaxChange <= 1e-3);
            Equal("ProfileFair.MaxDeviation", view.Last.MaxChangeOracle);
            Refuses("DSL-GEOMETRY", () => session.ApplySectionStep(id, view.Generation, new SectionStep.Fair(null, -1, PreserveEnds.Position)));
        });
        Check("SectionTelemetry_FinishEvent_CarriesStepsAndDuration", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            foreach (string vertex in new[] { "cv-2", "cv-3", "cv-4" })
                view = session.ApplySectionStep(id, view.Generation, Raise(view, vertex, 0.002));
            session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
            var finish = session.ReadLocalEvents().Last(item => item.Operation == "section.finish");
            Equal("OK", finish.Outcome);
            Equal<int?>(3, finish.Steps);
            Equal("section", finish.EditKind);
            Equal<bool?>(false, finish.Independent);
            Equal(true, finish.DurationMilliseconds > 0);
            var steps = session.ReadLocalEvents().Where(item => item.Operation == "section.step").ToArray();
            Equal(3, steps.Length);
            Equal(true, steps.All(item => item.StepKind == "move" && item.Outcome == "OK"));
            string cancelled = Id();
            var again = session.BeginSectionDraft(cancelled, 0);
            session.ApplySectionStep(cancelled, again.Generation, new SectionStep.MakeUnique());
            session.Cancel(cancelled);
            var cancel = session.ReadLocalEvents().Last(item => item.Operation == "section.cancel");
            Equal<int?>(1, cancel.Steps);
            Equal<bool?>(true, cancel.Independent);
        });
        Check("SectionTelemetry_Events_NoNamesIdsOrPositions", () =>
        {
            const string secret = "zz-private-name";
            using var session = new AuthoringSession();
            session.Open(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(FoilSourceTests.Example).Replace("section-a", secret)), Id(), true);
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.MakeUnique());
            var (x, _) = Point(view, SurfaceSide.Upper, "cv-3");
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.Move(SurfaceSide.Upper, "cv-3", x, 0.0712345));
            Refuses("DSL-LOCK", () => session.ApplySectionStep(id, view.Generation, new SectionStep.Move(SurfaceSide.Upper, "cv-0", 0, 0.0812345)));
            session.UndoSectionStep(id);
            view = session.RedoSectionStep(id);
            string finished = session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None))!;
            var events = session.ReadLocalEvents()
                .Where(item => item.Operation.StartsWith("section.", StringComparison.Ordinal) || item.EditKind == "section").ToArray();
            Equal(true, events.Length >= 8);
            string json = JsonSerializer.Serialize(events);
            foreach (string leak in new[] { secret, "cv-", id, finished, "0.0712345", "0.0812345" })
                Equal(false, json.Contains(leak, StringComparison.Ordinal));
            Equal(true, events.Where(item => item.Operation == "section.step").All(item => item.StepKind is "make-unique" or "move"));
        });
        RunStationThickness();
    }

    // ---------------- station thickness (m12c §11.4.1; Rulings 390, 394, 395) ----------------

    private static void RunStationThickness()
    {
        Check("SectionThickness_Target_StationHasExactlyThatRatio", () =>
        {
            foreach (int assignment in new[] { 0, 1, 3 })
            {
                using var session = OpenedWith(FourStations());
                string id = Id();
                var view = session.BeginSectionDraft(id, assignment);
                foreach (double target in new[] { 0.135, 0.09, 0.07 })
                {
                    view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(target));
                    Near(target, Ratios(view.Bytes)[assignment], 1e-9);
                }
                view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.13));
                session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
                Near(0.13, Ratios(session.Snapshot().Source)[assignment], 1e-9);
            }
        });
        Check("SectionThickness_Target_KeepsCamberAndPeakPosition", () =>
        {
            using var session = OpenedWith(Cambered(FourStations()));
            string id = Id();
            var view = session.BeginSectionDraft(id, 1);
            double[] xs = Enumerable.Range(0, 401).Select(index => (1 - Math.Cos(Math.PI * index / 400)) / 2).ToArray();
            double eta = Definition(view.Bytes).Assignments[1].Eta;
            var before = Placement.Sections(view.Bytes, [eta], xs, CancellationToken.None)[0];
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.16));
            var after = Placement.Sections(view.Bytes, [eta], xs, CancellationToken.None)[0];
            Equal(true, before.Camber.Aggregate(Math.Max) > 0.004);
            for (int index = 0; index < xs.Length; index++) Near(before.Camber[index], after.Camber[index], 1e-12);
            Equal(Peak(before.Thickness), Peak(after.Thickness));
            Equal(true, after.Thickness.Aggregate(Math.Max) > before.Thickness.Aggregate(Math.Max) + 0.03);
        });
        Check("SectionThickness_Target_ChangesOnlyTheThicknessCurve", () =>
        {
            using var session = OpenedWith(FourStations());
            string id = Id();
            var begun = session.BeginSectionDraft(id, 1);
            var view = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.14));
            string before = Encoding.UTF8.GetString(begun.Bytes), after = Encoding.UTF8.GetString(view.Bytes);
            Equal(false, before == after);
            Equal(before, after.Replace(CurveText(view.Bytes, "thickness"), CurveText(begun.Bytes, "thickness")));
            var (oldCurve, newCurve) = (Definition(begun.Bytes).Curves["thickness"], Definition(view.Bytes).Curves["thickness"]);
            Equal(true, oldCurve.Points.Select(point => point[0]).SequenceEqual(newCurve.Points.Select(point => point[0])));
            Equal(0d, view.Last!.MaxChange);
            Equal("station-thickness", view.Last.Kind);
        });
        Check("SectionThickness_Target_OtherStationsHold", () =>
        {
            byte[] source = FourStations();
            Equal(true, Definition(source).Assignments.Select(item => item.Profile).Distinct().Count() >= 2);
            for (int assignment = 0; assignment < 4; assignment++)
            {
                using var session = OpenedWith(source);
                string id = Id();
                var begun = session.BeginSectionDraft(id, assignment);
                double[] before = Ratios(begun.Bytes);
                var view = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.005, Change: true));
                double[] after = Ratios(view.Bytes);
                for (int other = 0; other < 4; other++) Near(before[other] + (other == assignment ? 0.005 : 0), after[other], 1e-9);
            }
        });
        Check("SectionThickness_Target_StationsThatCannotHold_RefusesAndNamesThem", () =>
        {
            using var session = OpenedWith(CrowdedStations());
            string id = Id();
            var begun = session.BeginSectionDraft(id, 2);
            var error = Refused(session, StationThickness.Held, () => session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.005, Change: true)));
            var names = (IReadOnlyList<string>)error.Data[StationThickness.StationsKey]!;
            Equal(true, names.Count > 0 && !names.Contains("Station 3") && !names.Contains("Tip"));
            Equal(true, error.Reason!.Contains(names.Count == 1 ? names[0] + " could not keep its t/c." : " could not keep their t/c.", StringComparison.Ordinal));
            Equal(true, error.Reason!.Contains(names[0], StringComparison.Ordinal) && error.Reason.StartsWith("Station 3 can't be set to 12.5 %", StringComparison.Ordinal));
            var after = session.UndoSectionStep(id);
            Equal(begun.Generation, after.Generation);
            Equal(0, after.StepCount);
            Same(begun.Bytes, after.Bytes);
        });
        Check("SectionThickness_CurveLeavesRangeBetweenStations_Refuses", () =>
        {
            // The curve overshoots a step by about 1 % beside this station: a target just above 0 % takes it below 0 there.
            using var session = OpenedWith(Stations([0.33, 0.67]));
            string id = Id();
            var begun = session.BeginSectionDraft(id, 2);
            var error = Refused(session, StationThickness.Between, () => session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.0005)));
            Equal("Station 3 can't be set to 0.05 %: between the stations the wing's t/c would go below 0 % or above 100 %. Nothing changed. Try a smaller change.", error.Reason);
            Same(begun.Bytes, session.Snapshot().Draft!.Bytes);
            var view = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.0005, Change: true));
            Near(0.1205, Ratios(view.Bytes)[2], 1e-9);
        });
        Check("SectionThickness_SwingPastTheBound_RefusesAndSaysWhatWouldHappen", () =>
        {
            foreach (var (etas, assignment) in new[] { (new[] { 0.5, 0.55 }, 1), (new[] { 0.2, 0.4, 0.6, 0.8 }, 1) })
            {
                using var session = OpenedWith(Stations(etas));
                string id = Id();
                var begun = session.BeginSectionDraft(id, assignment);
                foreach (double step in new[] { 0.005, -0.005, 0.02 })
                {
                    var error = Refused(session, StationThickness.Swing, () => session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(step, Change: true)));
                    Equal(true, error.Reason!.Contains(" alone: with the other stations held, the thickness between the stations would swing by ", StringComparison.Ordinal) &&
                        error.Reason.Contains(" % of chord, too far from the change you asked for. ", StringComparison.Ordinal) && error.Reason.Contains("Nothing changed.", StringComparison.Ordinal) &&
                        error.Reason.Contains("Choose All stations in Properties", StringComparison.Ordinal));
                }
                Same(begun.Bytes, session.Snapshot().Draft!.Bytes);
                Equal(begun.Generation, session.UndoSectionStep(id).Generation);
            }
        });
        Check("SectionThickness_AcceptedStep_StaysInsideTheBoundOnThePlacedSurface", () =>
        {
            // The oracle is the placement rule on the whole foil, not the fit: the t/c is the largest thickness of the placed section.
            double[] etas = Enumerable.Range(0, 1001).Select(index => index / 1000.0).ToArray();
            double[] xs = Enumerable.Range(0, 201).Select(index => (1 - Math.Cos(Math.PI * index / 200)) / 2).ToArray();
            double[] Placed(byte[] source) => Placement.Sections(source, etas, xs, CancellationToken.None).Select(sample => sample.Thickness.Aggregate(Math.Max)).ToArray();
            int accepted = 0, refused = 0;
            foreach (double[] layout in new double[][] { [0.5], [0.33, 0.67], [0.25, 0.5, 0.75], [0.2, 0.4, 0.6, 0.8], [0.5, 0.55], [0.5, 0.6] })
            {
                byte[] source = Stations(layout);
                double[] before = Placed(source);
                for (int assignment = 0; assignment < layout.Length + 2; assignment++)
                {
                    using var session = OpenedWith(source);
                    string id = Id();
                    var begun = session.BeginSectionDraft(id, assignment);
                    SectionDraftView view;
                    try { view = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.005, Change: true)); }
                    catch (ContractError error) { Equal(StationThickness.Swing, error.Code); refused++; continue; }
                    accepted++;
                    double[] change = Placed(view.Bytes).Zip(before, (after, was) => after - was).ToArray();
                    if (!(change.Min() >= -0.5 * 0.005 - 1e-6) || !(change.Max() <= 1.5 * 0.005 + 1e-6))
                        throw new InvalidOperationException($"[{string.Join(", ", layout)}] station {assignment}: {change.Min() * 100:F3} to {change.Max() * 100:F3} %");
                    // The receipt's figures are the placed surface's. A sampled section reads its t/c up to 1e-4 of it low.
                    Near(change.Min(), view.Last!.StationThickness!.LowestChange, 2e-6);
                    Near(change.Max(), view.Last.StationThickness.HighestChange, 2e-6);
                }
            }
            Console.WriteLine($"MEASURED one press on six made layouts: {accepted} accepted, {refused} refused by the bound");
            Equal((19, 7), (accepted, refused));
        });
        Check("SectionThickness_Bound_IsHalfAgainstAndOneAndAHalfWith", () =>
        {
            // The numbers of Ruling 420, written here: no made layout reaches 1.5 with the step before 0.5 against it.
            foreach (double step in new[] { 0.01, -0.01 })
                foreach (var (against, with, expected) in new[] { (0.49, 1.0, true), (0.51, 1.0, false), (0.0, 1.49, true), (0.0, 1.51, false), (0.49, 1.49, true) })
                {
                    double[] ends = [-against * step, with * step];
                    if (StationThickness.WithinBound(step, ends.Min(), ends.Max()) != expected)
                        throw new InvalidOperationException($"step {step}, {against} against and {with} with: expected {(expected ? "accepted" : "refused")}");
                }
            // One press at Station 3 of six even stations moves the wing 0.72 of the step against it.
            using var session = OpenedWith(Stations([0.2, 0.4, 0.6, 0.8]));
            string id = Id();
            var begun = session.BeginSectionDraft(id, 2);
            Refused(session, StationThickness.Swing, () => session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.005, Change: true)));
        });
        Check("SectionThickness_StepOfZero_MakesNoStepAndNoNewText", () =>
        {
            using var session = OpenedWith(FourStations());
            string id = Id();
            var begun = session.BeginSectionDraft(id, 1);
            foreach (bool all in new[] { false, true })
                foreach (var step in new[] { new SectionStep.StationThickness(0, Change: true, AllStations: all), new SectionStep.StationThickness(Sections.Facts(begun.Bytes, 1).StationThicknessRatio, AllStations: all) })
                {
                    var view = session.ApplySectionStep(id, begun.Generation, step);
                    Equal((begun.StepCount, begun.Generation), (view.StepCount, view.Generation));
                    Same(begun.Bytes, view.Bytes);
                }
        });
        Check("SectionThickness_AllStations_AdmitsWhatOneStationCannotDo", () =>
        {
            using var session = OpenedWith(Stations([0.2, 0.4, 0.6, 0.8]));
            byte[] source = session.Snapshot().Source;
            string id = Id();
            var view = session.BeginSectionDraft(id, 1);
            Refused(session, StationThickness.Swing, () => session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.005, Change: true)));
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.005, Change: true, AllStations: true));
            foreach (double ratio in Ratios(view.Bytes)) Near(0.125, ratio, 1e-12);
            Equal(6, view.Last!.StationThickness!.Stations);
            session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
            session.Undo(Id());
            Same(source, session.Snapshot().Source);
        });
        Check("SectionThickness_AllStations_NoChangeBetweenStationsDiffersFromTheStep", () =>
        {
            // A foil whose curve is not flat, so a typed target moves every other station by the difference and not to the target.
            using var session = OpenedWith(FourStations());
            string id = Id();
            var view = session.BeginSectionDraft(id, 3);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.10));
            double[] etas = Enumerable.Range(0, 1001).Select(index => index / 1000.0).ToArray();
            double[] xs = Enumerable.Range(0, 201).Select(index => (1 - Math.Cos(Math.PI * index / 200)) / 2).ToArray();
            double[] Placed(byte[] bytes) => Placement.Sections(bytes, etas, xs, CancellationToken.None).Select(sample => sample.Thickness.Aggregate(Math.Max)).ToArray();
            var (before, ratios) = (Placed(view.Bytes), Ratios(view.Bytes));
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.13, AllStations: true));
            Near(0.13, Ratios(view.Bytes)[3], 1e-12);
            for (int index = 0; index < ratios.Length; index++) Near(ratios[index] + 0.03, Ratios(view.Bytes)[index], 1e-12);
            // The largest of 201 samples stands a constant share under the t/c, so the step is read with that share.
            double share = before[0] / ratios[0];
            foreach (double change in Placed(view.Bytes).Zip(before, (after, was) => after - was)) Near(0.03 * share, change, 1e-12);
            Near(0.03, view.Last!.StationThickness!.LowestChange, 1e-12);
            Near(0.03, view.Last.StationThickness.HighestChange, 1e-12);
        });
        Check("SectionThickness_AllStations_RefusesByNameWhenOneWouldLeaveTheRange", () =>
        {
            using var session = OpenedWith(FourStations());
            string id = Id();
            var view = session.BeginSectionDraft(id, 3);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.09));
            var draft = session.ApplySectionStep(id, view.Generation, new SectionStep.Thickness(ThicknessIntent.KeepCurrent));
            draft = session.UndoSectionStep(id);
            session.FinishSection(Id(), session.AssessSection(id, draft.Generation, CancellationToken.None));
            view = session.BeginSectionDraft(id = Id(), 0);
            var error = Refused(session, StationThickness.Outside, () => session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.02, AllStations: true)));
            Equal("Root can't be set to 2 % with all stations: Tip would go below 0 % or above 100 %. Nothing changed. Choose This station to change Root alone.", error.Reason);
            Same(view.Bytes, session.Snapshot().Draft!.Bytes);
            Refused(session, StationThickness.Range, () => session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(-0.2, Change: true, AllStations: true)));
        });
        Check("SectionThickness_Refusal_ListsStationsAsASentence", () =>
        {
            foreach (var (names, expected) in new (string[], string)[] { (["Root"], "Root could not keep its"), (["Root", "Tip"], "Root and Tip could not keep their"), (["Root", "Station 2", "Station 3"], "Root, Station 2 and Station 3 could not keep their") })
                Equal($"Tip can't be set to 12 %: {expected} t/c", StationThickness.Refusal(StationThickness.Held, "Tip", "12 %", names, null).Split('.')[0]);
            Equal("Tip can't be set to 2 % with all stations: Root, Station 2 and Station 3 would go below 0 % or above 100 %",
                StationThickness.Refusal(StationThickness.Outside, "Tip", "2 %", ["Root", "Station 2", "Station 3"], null).Split('.')[0]);
        });
        Check("SectionThickness_DependentStations_AreHeldWhenTheyAgree", () =>
        {
            // Root and three stations stand in one span of the curve, so their rows depend on each other; the tip is free of them.
            foreach (double[] layout in new double[][] { [0.05, 0.1, 0.15], [0.05, 0.1, 0.15, 0.2] })
            {
                using var session = OpenedWith(Stations(layout));
                string id = Id();
                int tip = layout.Length + 1;
                var begun = session.BeginSectionDraft(id, tip);
                var view = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.005, Change: true));
                double[] ratios = Ratios(view.Bytes);
                for (int index = 0; index < ratios.Length; index++) Near(index == tip ? 0.125 : 0.12, ratios[index], 1e-9);
            }
        });
        Check("SectionThickness_AtTheClamp_RefusesInCore", () =>
        {
            using var session = Opened();
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            foreach (var step in new[] { new SectionStep.StationThickness(0), new(1), new(-0.02), new(double.NaN), new(-0.12, true), new(-0.2, true), new(0.88, true) })
            {
                var error = Refused(session, StationThickness.Range, () => session.ApplySectionStep(id, begun.Generation, step));
                Equal("t/c must stay above 0 % and below 100 %.", error.Reason);
            }
            var view = session.UndoSectionStep(id);
            Equal(begun.Generation, view.Generation);
            Equal(0, view.StepCount);
            Same(begun.Bytes, view.Bytes);
        });
        Check("SectionThickness_Infeasible_RefusesAndSaysWhy", () =>
        {
            // No admitted base holds these locks (SectionDraft_UseSourceInfeasible_FinishBlocked says why); they are written into the draft.
            foreach (string constraint in new[] { "value thickness at root 0.12", "freeze thickness \"cv-0\" at (0, 0.12)", "bounds thickness \"cv-0\" 0.1 0.13" })
            {
                using var session = Opened();
                string id = Id();
                var begun = session.BeginSectionDraft(id, 0);
                byte[] locked = WithConstraint(begun.Bytes, constraint);
                ReplaceDraftBytes(session, locked);
                var error = Refused(session, StationThickness.Locked, () => session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.14)));
                Equal(true, error.Reason!.StartsWith("Root can't be set to 14 %: a lock or a limit", StringComparison.Ordinal));
                Same(locked, session.Snapshot().Draft!.Bytes);
            }
        });
        Check("SectionThickness_ThickenThenThin_Returns", () =>
        {
            for (int assignment = 0; assignment < 4; assignment++)
            {
                using var session = OpenedWith(FourStations());
                string id = Id();
                var begun = session.BeginSectionDraft(id, assignment);
                double chord = Sections.Facts(begun.Bytes, assignment).StationChordMeters;
                foreach (double step in new[] { 0.005, 0.0005 / chord })
                {
                    var thick = session.ApplySectionStep(id, session.Snapshot().Draft!.Generation, new SectionStep.StationThickness(step, Change: true));
                    var thin = session.ApplySectionStep(id, thick.Generation, new SectionStep.StationThickness(-step, Change: true));
                    double[] before = Ratios(begun.Bytes), after = Ratios(thin.Bytes);
                    for (int index = 0; index < before.Length; index++) Near(before[index], after[index], 1e-9);
                }
            }
        });
        Check("SectionThickness_OneUndo_RestoresTheSource", () =>
        {
            using var session = OpenedWith(FourStations());
            byte[] source = session.Snapshot().Source;
            string id = Id();
            var begun = session.BeginSectionDraft(id, 1);
            var view = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.14));
            Same(source, session.UndoSectionStep(id).Bytes);
            view = session.RedoSectionStep(id);
            session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
            Equal(false, session.Snapshot().Source.AsSpan().SequenceEqual(source));
            session.Undo(Id());
            Same(source, session.Snapshot().Source);
        });
        Check("SectionThickness_FromThisSection_BecomesCurveInOneStep", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.02));
            var fromSection = session.ApplySectionStep(id, view.Generation, new SectionStep.Thickness(ThicknessIntent.UseSource));
            double[] held = Ratios(fromSection.Bytes);
            view = session.ApplySectionStep(id, fromSection.Generation, new SectionStep.StationThickness(0.15));
            Equal(ThicknessIntent.KeepCurrent, view.Intent);
            Equal(true, view.Last!.StationThickness!.IntentChanged);
            Near(0.15, Ratios(view.Bytes)[0], 1e-9);
            Near(held[1], Ratios(view.Bytes)[1], 1e-9);
            var moved = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-4", 0.01));
            Equal(CurveText(view.Bytes, "thickness"), CurveText(moved.Bytes, "thickness"));
            session.UndoSectionStep(id);
            var undone = session.UndoSectionStep(id);
            Equal(ThicknessIntent.UseSource, undone.Intent);
            Same(fromSection.Bytes, undone.Bytes);
        });
        Check("SectionThickness_DetourThroughSource_ReportNamesTheDroppedTarget", () =>
        {
            using var session = Opened();
            string id = Id();
            var begun = session.BeginSectionDraft(id, 0);
            var target = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(0.15));
            var source = session.ApplySectionStep(id, target.Generation, new SectionStep.Thickness(ThicknessIntent.UseSource));
            Equal<double?>(null, source.Last!.DroppedThickness);
            var back = session.ApplySectionStep(id, source.Generation, new SectionStep.Thickness(ThicknessIntent.KeepCurrent));
            Equal(true, back.Last!.DroppedThickness is not null);
            Near(0.15, back.Last.DroppedThickness!.Value, 1e-9);
            Equal(true, Definition(begun.Bytes).Curves["thickness"].Points.Select(point => point[1]).SequenceEqual(Definition(back.Bytes).Curves["thickness"].Points.Select(point => point[1])));
            session.UndoSectionStep(id);
            Same(target.Bytes, session.UndoSectionStep(id).Bytes);
            // No target since the last return to the curve: nothing is dropped.
            var view = session.RedoSectionStep(id);
            view = session.RedoSectionStep(id);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.Thickness(ThicknessIntent.UseSource));
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.Thickness(ThicknessIntent.KeepCurrent));
            Equal<double?>(null, view.Last!.DroppedThickness);
        });
        Check("SectionThickness_Receipt_MaxIsTheMaximumOfTheChannel", () =>
        {
            using var session = OpenedWith(Stations([0.4, 0.7]));
            string id = Id();
            var view = session.BeginSectionDraft(id, 1);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.01, Change: true));
            var change = view.Last!.StationThickness!;
            Equal(WingEstimates.From(view.Bytes, "Accepted", 0).MaxThicknessRatio, change.MaxThicknessRatio);
            Equal(true, change.MaxThicknessRatio >= 0.13 - 1e-9);
            Near(0.12, change.Before, 1e-9);
            Near(0.13, change.After, 1e-9);
            Equal(true, change.ChangedEtaStart < 0.4 && change.ChangedEtaEnd > 0.4 && !change.IntentChanged);
        });
        Check("SectionThickness_OnePress_SucceedsAtEveryStationOfEveryExample", () =>
        {
            // Ruling 394 D2: the measured table. A refusal on an example fails; on the made foils it is information, and it names stations.
            string examples = Path.Combine(PlacementTests.RepoRoot(), "docs", "examples", "foildsl");
            var foils = Directory.GetFiles(examples, "foil-*.foil").Order(StringComparer.Ordinal)
                .Append(Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil"))
                .Select(path => (Name: Path.GetFileName(path), Bytes: File.ReadAllBytes(path), Made: false)).ToList();
            Equal(9, foils.Count);
            foils.Add(("made: 4 stations, near even", Stations([0.33, 0.67]), true));
            foils.Add(("made: 6 stations, even", Stations([0.2, 0.4, 0.6, 0.8]), true));
            foils.Add(("made: 2 stations 0.05 apart", Stations([0.5, 0.55]), true));
            foreach (var (name, bytes, made) in foils)
            {
                using var session = new AuthoringSession();
                try { session.Open(bytes, Id(), true); }
                catch (ContractError error) { Console.WriteLine($"TABLE | {name} | not admitted ({error.Code})"); continue; }
                for (int assignment = 0; assignment < Definition(session.Snapshot().Source).Assignments.Length; assignment++)
                {
                    string Press(double step)
                    {
                        string id = Id();
                        var begun = session.BeginSectionDraft(id, assignment);
                        try
                        {
                            var view = session.ApplySectionStep(id, begun.Generation, new SectionStep.StationThickness(step, Change: true));
                            var status = session.AssessSection(id, view.Generation, CancellationToken.None).Status;
                            Equal(GeometryStatus.Certified, status);
                            double[] ratios = Definition(view.Bytes).Curves["thickness"].Points.Select(point => point[1]).ToArray();
                            return $"succeeds (curve points {ratios.Min() * 100:F2} to {ratios.Max() * 100:F2} %)";
                        }
                        catch (ContractError error) when (made) { return error.Reason ?? error.Code; }
                        finally { session.Cancel(id); }
                    }
                    var item = Definition(session.Snapshot().Source).Assignments[assignment];
                    Console.WriteLine($"TABLE | {name} | {StationNames.Of(assignment, item.Eta)} | {Press(0.005)} | {Press(-0.005)}");
                }
            }
        });
        Check("SectionThickness_RecoveredDraft_KeepsTheTargetAndStoresNoStepKind", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, new SectionStep.StationThickness(0.15));
            session.CaptureRecovery();
            byte[] image = NativeProject.Encode(session.Envelope());
            Equal(false, Encoding.UTF8.GetString(image).Contains("station-thickness", StringComparison.OrdinalIgnoreCase));
            var recovery = NativeProject.Read(image).Recovery!;
            Same(view.Bytes, recovery.Utf8Base64Chunks.SelectMany(Convert.FromBase64String).ToArray());
            Equal(ThicknessIntent.KeepCurrent, recovery.Intent);
        });
    }

    private static int Peak(IReadOnlyList<double> values) => Enumerable.Range(0, values.Count).MaxBy(index => values[index]);

    private static Definition Definition(byte[] source) => FoilSource.Parse(source).Definition!;

    /// <summary>The t/c of every station, read back from the source through the placement rule.</summary>
    private static double[] Ratios(byte[] source) =>
        Definition(source).Assignments.Select(item => Placement.Frame(source, item.Eta).ThicknessRatio).ToArray();

    private static AuthoringSession OpenedWith(byte[] source)
    {
        var session = new AuthoringSession();
        session.Open(source, Id(), true);
        return session;
    }

    /// <summary>The Example with interior stations at the given places, each added by the product's own Add station.</summary>
    internal static byte[] Stations(double[] etas)
    {
        using var session = Opened();
        foreach (double eta in etas) session.AddStation(Id(), eta, ((decimal)eta * 100).ToString(CultureInfo.InvariantCulture) + " %", approximate: true);
        return session.Snapshot().Source;
    }

    /// <summary>Four stations and three sections: root and tip share one, each station between has its own.</summary>
    private static byte[] FourStations() => Stations([0.35, 0.7]);

    /// <summary>Seven stations, five of them in the first span of a cubic curve, which four points shape: one of them cannot move alone.</summary>
    private static byte[] CrowdedStations() => Stations([0.03, 0.06, 0.09, 0.12, 0.6]);

    private static byte[] Cambered(byte[] source)
    {
        using var session = OpenedWith(source);
        string id = Id();
        var view = session.BeginSectionDraft(id, 1);
        view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.02));
        session.FinishSection(Id(), session.AssessSection(id, view.Generation, CancellationToken.None));
        return session.Snapshot().Source;
    }

    private static ContractError Refused(AuthoringSession session, string code, Action action)
    {
        int rows = session.Envelope().Accepted.Length;
        try { action(); }
        catch (ContractError error)
        {
            Equal(code, error.Code);
            Equal(rows, session.Envelope().Accepted.Length);
            return error;
        }
        throw new InvalidOperationException("Not refused: " + code);
    }

    private static byte[] WithConstraint(byte[] source, string constraint)
    {
        string text = Encoding.UTF8.GetString(WithValueLock(source, 0.12));
        return Encoding.UTF8.GetBytes(text.Replace("value thickness at root 0.12", constraint));
    }

    // §12.3 tier 6 (gathered at UXR): value_ms is the best of five warmed calls on the Example, so a collection pause in one
    // call does not decide the row. Never in the fast ring (run-tests.sh does not pass --readiness).
    internal static void RunReadiness()
    {
        Check("Readiness_SectionStepApply_Under5Ms", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.001));
            double best = Best(() => view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.001)));
            Console.WriteLine("READINESS SectionStepApply value_ms=" + best.ToString("G17", CultureInfo.InvariantCulture));
            // §6 Concurrency: "measured, not a gate" — the row tests the 5 ms assume:, and a miss is the trigger to move steps
            // off the UI thread, not a red readiness ring. UXR measured ~56 ms at load 28 (docs/reviews/m12c-native.md).
            if (best >= 5) Console.WriteLine("READINESS-MISS SectionStepApply assume: under 5 ms is false; move steps off-thread");
        });
        Check("Readiness_SectionAssessExample_Under50Ms", () =>
        {
            using var session = Opened();
            string id = Id();
            var view = session.BeginSectionDraft(id, 0);
            view = session.ApplySectionStep(id, view.Generation, Raise(view, "cv-3", 0.001));
            _ = session.AssessSection(id, view.Generation, CancellationToken.None);
            double best = Best(() => _ = session.AssessSection(id, view.Generation, CancellationToken.None));
            Console.WriteLine("READINESS SectionAssessExample value_ms=" + best.ToString("G17", CultureInfo.InvariantCulture));
            Equal(true, best < 50);
        });
    }

    private static double Best(Action call)
    {
        double best = double.PositiveInfinity;
        for (int index = 0; index < 5; index++)
        {
            var once = System.Diagnostics.Stopwatch.StartNew();
            call();
            best = Math.Min(best, once.Elapsed.TotalMilliseconds);
        }
        return best;
    }

    internal static string Id() => Guid.NewGuid().ToString("D");

    internal static AuthoringSession Opened()
    {
        var session = new AuthoringSession();
        session.Open(FoilSourceTests.Example, Id(), true);
        return session;
    }

    internal static void Same(byte[] expected, byte[] actual)
    {
        if (!expected.AsSpan().SequenceEqual(actual)) throw new InvalidOperationException("Bytes differ.");
    }

    internal static (double X, double Y) Point(SectionDraftView view, SurfaceSide side, string vertexId)
    {
        var profile = FoilSource.Parse(view.Bytes).Definition!.Profiles.Single(item => item.Name == view.Profile);
        var curve = side == SurfaceSide.Upper ? profile.Upper : profile.Lower;
        var point = curve.Points[Array.IndexOf(curve.Ids, vertexId)];
        return (point[0], point[1]);
    }

    /// <summary>A Move step that raises one upper vertex in place by <paramref name="dy"/> chord.</summary>
    internal static SectionStep Raise(SectionDraftView view, string vertexId, double dy)
    {
        var (x, y) = Point(view, SurfaceSide.Upper, vertexId);
        return new SectionStep.Move(SurfaceSide.Upper, vertexId, x, y + dy);
    }

    internal static string Assigned(byte[] source, int assignment)
    {
        var definition = FoilSource.Parse(source).Definition!;
        return definition.Profiles[definition.Assignments[assignment].Profile].Name;
    }

    internal static string ProfileBlock(string text, string name)
    {
        int keyword = text.IndexOf("profile \"" + name + "\" {", StringComparison.Ordinal);
        int open = text.IndexOf('{', keyword), depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text[keyword..(i + 1)];
        }
        throw new InvalidOperationException("Unclosed profile block.");
    }

    private static string CurveText(byte[] source, string name)
    {
        string text = Encoding.UTF8.GetString(source);
        int at = text.IndexOf(name + " cv", StringComparison.Ordinal);
        return text[at..(text.IndexOf('}', at) + 1)];
    }

    private static byte[] WithValueLock(byte[] source, double locked)
    {
        string text = Encoding.UTF8.GetString(source);
        int sections = text.LastIndexOf("sections {", StringComparison.Ordinal);
        int close = text.IndexOf('}', sections);
        string block = "\n  locks {\n    root_mirror leading\n    root_mirror trailing\n    root_mirror dihedral\n    root_mirror twist\n    root_mirror thickness\n    value thickness at root " +
            locked.ToString("R", CultureInfo.InvariantCulture) + "\n  }";
        return Encoding.UTF8.GetBytes(text.Insert(close + 1, block));
    }

    // The cursor bytes are the draft's bytes (§3.2); replacing them is ThicknessIntentTests' seam for a lock no base admits.
    private static void ReplaceDraftBytes(AuthoringSession session, byte[] bytes)
    {
        var field = typeof(AuthoringSession).GetField("draft", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("AuthoringSession.draft is missing.");
        var current = (SessionDraft)field.GetValue(session)!;
        field.SetValue(session, current with { Bytes = bytes });
    }

    // The Example's own section sampled as a Selig DAT (upper trailing edge → nose → lower trailing edge), so an import
    // fits the neighbour basis and lands (Ruling 71 refuses an own-spacing import beside another profile).
    internal static byte[] ExampleSectionSelig()
    {
        var profile = FoilSource.Parse(FoilSourceTests.Example).Definition!.Profiles[0];
        const int n = 60;
        var text = new StringBuilder("Example section\n");
        void Sample(Curve curve, double u)
        {
            double[] basis = SplineBasis.Values(curve.Knots, curve.Degree, u);
            double x = curve.Points.Select((point, index) => point[0] * basis[index]).Sum();
            double y = curve.Points.Select((point, index) => point[1] * basis[index]).Sum();
            text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F9} {1:F9}", x, y));
        }
        static double U(int i) => 0.5 * (1.0 - Math.Cos(Math.PI * i / n));
        for (int i = n; i >= 0; i--) Sample(profile.Upper, U(i));
        for (int i = 1; i <= n; i++) Sample(profile.Lower, U(i));
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    internal static byte[] Naca0012Selig()
    {
        const int n = 40;
        var text = new StringBuilder("NACA 0012\n");
        static double X(int i) => 0.5 * (1.0 - Math.Cos(Math.PI * i / n));
        static double Half(double x) => 0.6 * (0.2969 * Math.Sqrt(x) - 0.1260 * x - 0.3516 * x * x + 0.2843 * Math.Pow(x, 3) - 0.1036 * Math.Pow(x, 4));
        for (int i = n; i >= 0; i--) text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F6} {1:F6}", X(i), Half(X(i))));
        for (int i = 1; i <= n; i++) text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F6} {1:F6}", X(i), -Half(X(i))));
        return Encoding.UTF8.GetBytes(text.ToString());
    }
}
