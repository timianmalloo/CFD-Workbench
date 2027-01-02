using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Ruling 347 item 9: a mesher change leaves the mesh hash of every already-checked case identical, or names the runs it voids. Each
/// case is built the way <c>cfd-run run</c> built it (<see cref="CfdCaseModels.WingRun"/>, depth 0.5 m, the study's refinement) and its
/// first-cell height and mesh hash are pinned. A hash marked "record" is the one in the run's saved case file (or in a run's on the same
/// mesh: the hash leaves out the angle); the others are the code's hash at main e833e753, before FR-082's thinner cell, because their
/// records were not found on this computer. The code at e833e753 gave every recorded hash too.
/// The node-level half (the same settings give the same mesh) is the mesher's node pins in the Core harness.
/// The pinned hashes are revision 4's (<see cref="RecordedRevision"/>), the revision of every run named here. Revision 5 (FR-201) voids all
/// of them for a sample-by-sample comparison by identity: b821a87d moved the nodes of an adapted tip under revision 4, so a revision-4 hash
/// does not say which mesh it is. The example and the tapered wing have no adapted tip, and their nodes did not move (the same pins).
/// </summary>
internal static class MeshHashInvarianceTests
{
    private const int RecordedRevision = 4;

    internal static void Run()
    {
        Check("MeshHash_CheckedWingCases_FirstCellAndHashUnchanged", CheckedCases);
        Check("MeshHash_FailedWarmRun_Def899b6_MovesToTheThinnerCell_Named", VoidedCase);
        Check("MeshHash_TheAngleOfTheWake_CountsOnTheClosingTipMesherAlone", WakeAngle);
        Check("MeshHash_ThinCellSwitch_IsThe30KnotPointFromTheWaterTable", SwitchFromTable);
        Check("FirstLayerHeight_EnvelopeCorners_SpeedWaterAngle_Pinned", EnvelopeCorners);
        Check("MeshGateFailure_StructuredRoute_AdviceNamesOnlyActionsThatExist", MeshAdvice);
        Check("CfdRunShape_ARunSavedBeforeTheField_IsIntact_AndComputedOnReading", ShapeOfAnOldRun);
        Check("Pipeline_SquaredTip_IsNotSolvedUnlessAPersonAsked", SquaredTip);
        Check("Pipeline_ARunIsOfOneRevision_AnEditMeanwhileChangesNothing", OneRevision);
        Check("Pipeline_AWingletThatLeans_IsNotSolved_AndAPlainOneIsWithItsLine", HeldWinglet);
        Check("Pipeline_AWingWithoutAClass_IsRefusedWithItsCard_AlsoAtAResume", NoClass);
        Check("Pipeline_AWallDistanceThatFailsAfterTheSolve_SaysSo", WallAfterTheSolve);
        Check("Qualification_StandsBesideEveryFigureOfARun", QualificationEverywhere);
        Check("Qualification_OfAnSu2RunWithAClass_BothStandOnceEverywhere", Su2WithAClass);
        Check("Pipeline_AnExperimentMesher_MeetsTheClassTheHoldAndTheRoute", ExperimentMesherAndTheClass);
        Check("Memory_TheMeshInMemoryAndATipMeasure_TakeTurns", MeasuresTakeTurns);
        Check("Pipeline_AClassWithoutAMesher_IsSolvedOnRequest_AndSaysNotProvenEverywhere", NotProvenForTheClass);
    }

    /// <summary>FR-376: the closing-tip mesher turns its wake to the flow, so two angles are two meshes; today's mesher makes one for both. A winglet on it meets its hold as on today's.</summary>
    private static void WakeAngle()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-wake-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (session, three) = CfdRunPipelineTests.ClosingTip(Foil("example.foil"));
            using var _ = session;
            var water = WaterTable.At(15, Salt);
            TypedCaseModel At(double angle, MeshGenerator mesher) => OperatingPoints.Custom(7.0, angle, 0.5) is var op ? CfdCaseModels.WingRun(session, op, water, CfdCaseModels.WingMesh(mesher, op, water)) : throw new InvalidOperationException();
            Equal(3, new[] { -2.0, 0, 3 }.Select(a => At(a, MeshGenerator.ClosingTip).ComputeMeshHash()).Distinct().Count(), "three angles on the closing-tip mesher");
            Equal(1, new[] { -2.0, 0, 3 }.Select(a => At(a, MeshGenerator.Structured).ComputeMeshHash()).Distinct().Count(), "three angles on today's");
            Equal(CfdCaseModels.WingRun(session, three.Op, water).ComputeMeshHash(), At(3, MeshGenerator.Structured).ComputeMeshHash(), "today's mesher named is today's mesher");

            var (winged, model) = CfdRunPipelineTests.ClosingTip(Winglet());
            using var __ = winged;
            var substrate = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnMesh = r => r with { CellLean = Leaning(47.4, 64.2) } };
            var run = new CfdCasePipelineService(winged, substrate) { MesherNamed = true }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            Equal((CellLeanRule.HeldCode, false, false), (run.Events[^1].Code, substrate.SolveStepExecuted, run.MeshChoice!.ProvenForClass), "a winglet that leans is held on this mesher too");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>
    /// FR-200: a run saved before the field (the project was written by main at b80e9ae1) stays intact and saves to the same bytes; its deviation is
    /// computed on reading where its mesh can be named, and is "not recorded" where it cannot.
    /// </summary>
    private static void ShapeOfAnOldRun()
    {
        byte[] saved = File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "cfd-runs", "run-before-deviation.cfdw"));
        using var session = new AuthoringSession();
        session.Reopen(saved);
        Equal(true, NativeProject.Encode(session.Envelope()).AsSpan().SequenceEqual(saved), "the project saves to the same bytes");
        var ledger = session.ReadCfdLedger();
        var old = ledger.Runs.Single();
        Equal(CfdRecordIntegrity.Intact, old.Integrity, "the old run");
        Equal(true, old.Run.ShapeDeviation is null, "it has no deviation of its own");
        var (shape, after) = CfdRunShape.Of(old.Run, session);
        Equal(true, after && shape is { MesherRevision: 5, TipAdapted: false } && WingShapeRule.Worst(shape)!.MaxMeters < 1e-5, "computed after the run");
        Equal(null, CfdRunProjection.ProjectLedger(ledger, session).Single().ShapeLine, "the example is on its drawing");
        Equal(WingShapeCopy.NotRecorded, CfdRunProjection.ProjectLedger(ledger).Single().ShapeLine, "with no revisions at hand");
        // The same run on revision 4 of the mesher, whose plain tips stand; and on a mesh that no default setup gives.
        var model = CfdCaseModels.WingRun(session, old.Run.Op, old.Run.Water);
        Equal(4, CfdRunShape.Of(old.Run with { MeshHash = model.MeshHashAt(4) }, session).Shape?.MesherRevision, "a plain tip of revision 4");
        Equal((null, false), CfdRunShape.Of(old.Run with { MeshHash = new string('a', 64) }, session), "a mesh with no name");
        // A project that does not hold the revision says so, also after another one gave the answer.
        using var other = new AuthoringSession();
        other.Open(File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "mesh-wings", "LowSweepHighCamber.foil")), Guid.NewGuid().ToString("D"), true);
        Equal((null, false), CfdRunShape.Of(old.Run, other), "a revision that is not held");
        // An adapted tip: revision 5's wall stands, and revision 4 names more than one mesh.
        var adapted = CfdCaseModels.WingRun(other, old.Run.Op, old.Run.Water);
        CfdRunRecord At(int revision) => old.Run with { Inputs = adapted.Inputs, Reference = adapted.Reference, MeshHash = adapted.MeshHashAt(revision) };
        Equal((5, true), (CfdRunShape.Of(At(5), other).Shape?.MesherRevision, WingShapeRule.NeedsAsking(CfdRunShape.Of(At(5), other).Shape)), "an adapted tip of revision 5");
        Equal((null, false), CfdRunShape.Of(At(4), other), "an adapted tip of revision 4");
    }

    /// <summary>
    /// FR-200, Ruling 436: a tip that the mesh would square off by more than 3 mm is not solved unless a person asked. Asked, the run goes on, its
    /// record holds the consent and the distance, its convergence is of the meshed shape, and the mesh gate judges it like any other.
    /// </summary>
    private static void SquaredTip()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-squared-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = new AuthoringSession();
            session.Open(File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "mesh-wings", "closing-tip-C.foil")), Guid.NewGuid().ToString("D"), true);
            var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, Salt));
            var offer = SquaredTipConsent.Offer(session.Snapshot().SurfaceHash, CfdCaseRun.TipShape(session));
            CfdRunRecord Go(bool accept, CfdRunStartNote? note = null, MeshMetrics? metrics = null, SquaredTipConsent? consent = null)
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
                return new CfdCasePipelineService(session, new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true, metrics))
                    .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, startNote: note, squaredTip: consent ?? (accept ? offer : null)).GetAwaiter().GetResult().Run;
            }
            var refused = Go(accept: false);
            Equal((CfdRunState.Failed, WingShapeRule.RefusalCode), (refused.CurrentState, refused.Events[^1].Code), "nobody asked");
            Equal(false, Directory.Exists(root), "nothing was staged");
            Equal(true, WingShapeRule.NeedsAsking(refused.ShapeDeviation) && refused.Events[^1].Reason == WingShapeCopy.Refusal(refused.ShapeDeviation!), refused.Events[^1].Reason ?? "no reason");
            Console.WriteLine("SHAPE closing-tip-C " + refused.Events[^1].Reason);

            var solved = Go(accept: true);
            Equal(CfdRunState.Completed, solved.CurrentState, "a person asked");
            Equal((WingShapeRule.AcceptedCode, WingShapeRule.AcceptedReason), (solved.Events[0].Code, solved.Events[0].Reason), "the consent");
            Equal(true, WingShapeRule.Accepted(solved) && !WingShapeRule.Accepted(refused), "read back");
            Equal(true, CfdRunProjection.ConvergedLabel(solved, intact: true)?.StartsWith(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal), "its convergence");
            // The consent holds for the wing and the distance that were shown, and for nothing else.
            foreach (var (what, consent) in new[] { ("another wing", offer! with { SurfaceHash = new string('b', 64) }), ("another distance", offer with { MaxMeters = 4.6e-3 }) })
            {
                var other = Go(accept: true, consent: consent);
                Equal((CfdRunState.Failed, WingShapeRule.RefusalCode, false), (other.CurrentState, other.Events[^1].Code, Directory.Exists(root)), what);
                Equal(true, other.Events[^1].Reason!.StartsWith("Not solved: you agreed to a squared tip ", StringComparison.Ordinal), other.Events[^1].Reason!);
            }
            var stored = session.ReadCfdLedger().Runs.Single(r => r.Run.RunId == solved.RunId);
            Equal(offer, SquaredTipConsent.Of(stored), "a Retry asks for what its run was solved with");
            Equal(null, SquaredTipConsent.Of(stored with { Integrity = CfdRecordIntegrity.PayloadFailedCheck }), "a damaged record gives no consent");
            Equal(null, SquaredTipConsent.Of(session.ReadCfdLedger().Runs.Single(r => r.Run.RunId == refused.RunId)), "nor does a refused run");
            SquaredTipResume(session, model, offer!);
            SquaredTipSweep(session, offer!);
            var both = Go(accept: true, new CfdRunStartNote("SETUP-NOTE", "beyond a limit"));
            Equal(("SETUP-NOTE", WingShapeRule.AcceptedCode), (both.Events[0].Code, both.Events[1].Code), "a setup note keeps the first event");
            Equal(true, WingShapeRule.Accepted(both), "read back beside a setup note");
            var gated = Go(accept: true, metrics: CfdWorkbench.Tests.Shared.CfdRunFakes.GoodMeshMetrics() with { MaxNonOrthogonalityDeg = 71 });
            Equal((CfdRunState.Failed, "MESH-GATE-FAIL"), (gated.CurrentState, gated.Events[^1].Code), "the consent passes no limit of the gate");
            var lines = CfdRunProjection.ProjectLedger(session.ReadCfdLedger(), session).ToDictionary(v => v.RunId, v => v.ShapeLine);
            Equal((null, null, WingShapeCopy.Line(solved.ShapeDeviation)), (lines[gated.RunId], lines[refused.RunId], lines[solved.RunId]), "only a run that was solved says Solved");
            // The record goes through a saved project, and a region with an unknown name does not.
            using var again = new AuthoringSession();
            again.Reopen(NativeProject.Encode(session.Envelope()));
            Equal(true, again.ReadCfdLedger().Runs.All(r => r.Integrity == CfdRecordIntegrity.Intact && r.Run.ShapeDeviation is not null), "saved and read");
            var wrong = solved with { ShapeDeviation = solved.ShapeDeviation! with { Regions = [solved.ShapeDeviation.Regions[0] with { Region = "wingtip" }] } };
            string? Store(CfdShapeDeviation shape) => Assert(() => CfdRunRecords.CheckStore(new CfdRecords([solved with { ShapeDeviation = shape }], [], []), _ => true));
            var good = solved.ShapeDeviation!;
            Equal(null, Store(good), "the measured regions");
            Equal("DOC-SCHEMA", Assert(() => CfdRunRecords.CheckStore(new CfdRecords([wrong], [], []), _ => true)), "an unknown region");
            Equal("DOC-SCHEMA", Store(good with { Regions = [.. good.Regions.Skip(1)] }), "a missing region");
            Equal("DOC-SCHEMA", Store(good with { Regions = [new CfdShapeRegion(WingShapeDeviation.Cap, 0.001, 0.1, 1, 0.3)] }), "a cap row of an open tip");
            Equal("DOC-SCHEMA", Store(good with { CapRatio = 1 }), "a rounded cap without its row");
            Equal("DOC-SCHEMA", Store(good with { CapRatio = 9 }), "a ratio no drawing can have");
            Equal("DOC-SCHEMA", Store(good with { Regions = [good.Regions[0] with { Eta = 1.2 }, .. good.Regions.Skip(1)] }), "a place off the wing");
            // The same run as it would have been saved before the field: Results computes its distance, and a study, which holds no revision, says it is not known.
            var before = CfdRunRecords.Seal(solved with { RunId = Guid.NewGuid().ToString("D"), ShapeDeviation = null });
            session.RecordCfdRun(before);
            var sample = CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(session).Samples.Single(s => s.RunId == before.RunId);
            Equal(true, sample.EvidenceLabel.StartsWith(WingShapeCopy.ConvergedOnMeshedShape, StringComparison.Ordinal), "an old run in Results: " + sample.EvidenceLabel);
            string inStudy = CfdWorkbench.Analysis.Studio.StudioStudyView.ConvergedLabel(before)!;
            Equal(true, inStudy.StartsWith("Converged; the tip was not compared with the design: residuals", StringComparison.Ordinal), "an old run in a study: " + inStudy);
            // An old run on a mesh that no setup of today gives: nothing can be worked out, and Results says so too.
            var lost = CfdRunRecords.Seal(before with { RunId = Guid.NewGuid().ToString("D"), MeshHash = new string('a', 64) });
            session.RecordCfdRun(lost);
            string inResults = CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(session).Samples.Single(s => s.RunId == lost.RunId).EvidenceLabel;
            Equal(true, inResults.StartsWith("Converged; the tip was not compared with the design: residuals", StringComparison.Ordinal), "an old run that cannot be derived: " + inResults);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }

        static string? Assert(Action act) { try { act(); return null; } catch (ContractError e) { return e.Code; } }
    }

    /// <summary>
    /// A run is of the revision its case was made of: the wing is edited (or the edit undone) once the run has started, before it reads the wing, and
    /// the staged wing, its surface, the deviation, the consent and the record are still of the first one.
    /// </summary>
    private static void OneRevision()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-revision-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = new AuthoringSession();
            byte[] squared = File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "mesh-wings", "closing-tip-C.foil"));
            session.Open(squared, Guid.NewGuid().ToString("D"), true);
            byte[] capped = FoilSource.PatchTipCap(session.Snapshot().Source, "rounded", 0.5);
            Go("edited", () => session.CommitAssistantEdit(Guid.NewGuid().ToString("D"), session.Snapshot().AcceptedId, capped));
            Go("undone", () => session.Undo(Guid.NewGuid().ToString("D")));

            void Go(string what, Action edit)
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
                var (wing, shape) = (session.Snapshot(), CfdCaseRun.TipShape(session)!);
                byte[] stl = CfdCasePipelineService.BuildStructuredReferenceWingStl(session).Bytes;
                var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, Salt));
                var substrate = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
                var run = new CfdCasePipelineService(session, substrate, progress: new AtReadiness(edit)).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512,
                    squaredTip: SquaredTipConsent.Offer(wing.SurfaceHash, shape)).GetAwaiter().GetResult().Run;
                Equal(true, session.Snapshot().SurfaceHash != wing.SurfaceHash, what + ": another wing is open now");
                Equal(CfdRunState.Completed, run.CurrentState, $"{what}: {run.Events[^1].Reason}");
                Equal((wing.AcceptedId, wing.SurfaceHash), (run.Inputs.AcceptedId, run.Inputs.SurfaceHash), what + ": the record's wing");
                Equal(true, File.ReadAllBytes(Path.Combine(substrate.LastCaseDirectory!, StructuredCase.FoilPath)).AsSpan().SequenceEqual(wing.Source), what + ": the wing that is meshed");
                Equal(true, File.ReadAllBytes(Path.Combine(substrate.LastCaseDirectory!, CfdCasePipelineService.WingStlPath)).AsSpan().SequenceEqual(stl), what + ": its surface");
                Equal(WingShapeRule.Worst(shape), WingShapeRule.Worst(run.ShapeDeviation), what + ": the deviation");
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private sealed class AtReadiness(Action edit) : IProgress<CfdRunProgress>
    {
        private bool done;
        public void Report(CfdRunProgress value)
        {
            if (done || value.State != CfdRunState.Readiness) return;
            done = true;
            edit();
        }
    }

    /// <summary>A checkpoint of a squared tip goes on only with the same consent, also one whose run was saved before the deviation was recorded.</summary>
    private static void SquaredTipResume(AuthoringSession session, TypedCaseModel model, SquaredTipConsent offer)
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-squared-resume-" + Guid.NewGuid().ToString("N"));
        try
        {
            var stopping = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: true, writeValidOutputsOnSolve: false);
            var stopped = new CfdCasePipelineService(session, stopping).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, squaredTip: offer).GetAwaiter().GetResult().Run;
            string folder = stopping.LastCaseDirectory!;
            CfdWorkbench.Tests.Shared.CfdRunFakes.WriteValidOpenFoamCheckpoint(folder, "500");
            var old = CfdRunRecords.Seal(stopped with { ShapeDeviation = null, Checkpoint = new CfdCheckpointRecord("500", CfdOutputHarvester.ComputeFileBlake3(Path.Combine(folder, "cfdw-manifest.json")), true) });
            string? Resume(SquaredTipConsent? consent)
            {
                try { new CfdCasePipelineService(session, stopping).ResumeFromCheckpointAsync(model, old, folder, squaredTip: consent).GetAwaiter().GetResult(); return null; }
                catch (ContractError e) { return e.Code; }
            }
            string? unasked = Resume(null), otherwise = Resume(offer with { MaxMeters = 4.6e-3 });
            Equal((WingShapeRule.RefusalCode, WingShapeRule.RefusalCode), (unasked, otherwise), "a checkpoint with no consent, and with another");
            Equal("CFD-RESUME-POLYMESH-MISMATCH", Resume(offer), "with the same consent the next question is asked");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>A sweep keeps its consent in its own definition, under its hash; without one its first case is refused, and that is no result.</summary>
    private static void SquaredTipSweep(AuthoringSession session, SquaredTipConsent offer)
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-squared-sweep-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var asked = CfdWorkbench.Analysis.Studio.StudioOrchestrator.AnswerSimReq(CfdWorkbench.Analysis.Studio.StudioOrchestrator.StartSimReqGrill("r1", session.Snapshot().SurfaceHash).Draft,
                "15 kn at 3 degrees, 45 cm deep, salt water at 15 C").Document!;
            var store = new CfdWorkbench.Analysis.Studio.StudioStudyStore(root);
            CfdWorkbench.Analysis.Studio.StudioSweepRun Sweep(SquaredTipConsent? consent)
            {
                var study = CfdWorkbench.Analysis.Studio.StudioSweepQueue.Define(session, asked, [12, 15], false, false, DateTimeOffset.UtcNow, consent);
                return CfdWorkbench.Analysis.Studio.StudioSweepQueue.StartAsync(store, study, session, new OneSubstrate(() => new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(Path.Combine(root, Guid.NewGuid().ToString("N")), false, true) { RunsRoot = root }),
                    async (substrate, build, studyId, index, progress, token) => await CfdCaseRun.ExecuteAsync(session, substrate, build(session), null, progress, token, studyId, index, study.SquaredTip), freeBytes: _ => long.MaxValue).GetAwaiter().GetResult();
            }
            var refused = Sweep(null);
            Equal((CfdWorkbench.Analysis.Studio.StudioSweepEnd.CaseNotRun, WingShapeRule.RefusalCode, 0, false), (refused.End, refused.Code, refused.View!.DoneCount, refused.View.Finished), "a refused case is no result");
            var agreed = Sweep(offer);
            Equal(2, agreed.View!.DoneCount, "both cases are solved: " + agreed.Reason);
            string folder = Path.Combine(store.StudiesFolder, agreed.View.Definition.StudyId), file = Path.Combine(folder, CfdWorkbench.Analysis.Studio.StudioStudyStore.DefinitionFile);
            Equal(offer, store.Read(agreed.View.Definition.StudyId)!.Definition.SquaredTip, "the consent is read back");
            File.WriteAllText(file, File.ReadAllText(file).Replace(offer.SurfaceHash, new string('c', 64), StringComparison.Ordinal));
            string? damaged = null;
            try { store.Read(agreed.View.Definition.StudyId); } catch (ContractError e) { damaged = e.Code; }
            Equal(true, damaged is not null, "a changed consent is a damaged study");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static byte[] Redrawn(string channel, string curve) => System.Text.Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(
        System.Text.Encoding.UTF8.GetString(Foil("example.foil")), channel + @" cv \{[^}]*\}", $"{channel} cv {{ {curve} }}"));

    // The last 6 % of the half span at 45 degrees, as the family's winglet45 (tests/CfdWorkbench.Core.Tests/WingFamily.cs).
    private static byte[] Winglet() => Redrawn("dihedral", "degree 3 knots [0, 0, 0, 0, 0.4, 0.66, 0.8333, 0.9133, 0.94, 0.96, 1, 1, 1, 1] "
        + "points [(0, 0), (0.1, 0), (0.4, 0), (0.7, 0), (0.88, 0), (0.92, 0), (0.94, 0), (0.96, 9), (0.98, 18), (1, 27)] "
        + "ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\", \"cv-6\", \"cv-7\", \"cv-8\", \"cv-9\"]");

    private static byte[] Thin() => Redrawn("thickness", "degree 3 knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1] points [(0, 0.07), (0.1, 0.07), (0.3, 0.07), (0.5, 0.07), (0.7, 0.07), (0.9, 0.07), (1, 0.07)] "
            + "ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\", \"cv-4\", \"cv-5\", \"cv-6\"]");

    private static (CfdRunRecord Run, bool Solved, AuthoringSession Session) Made(byte[] foil, Func<SubstrateProcessResult, SubstrateProcessResult>? mesh = null, MeshMetrics? metrics = null, int exit = 0, double yPlusMax = 0.95, Func<byte[], CancellationToken, CfdFoilClass>? classify = null)
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-class-" + Guid.NewGuid().ToString("N"));
        try
        {
            var session = new AuthoringSession();
            session.Open(foil, Guid.NewGuid().ToString("D"), true);
            var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, Salt));
            var substrate = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true, metrics) { OnMesh = mesh ?? (r => r), MeshExitCode = exit, WallYPlusMax = yPlusMax };
            var run = new CfdCasePipelineService(session, substrate) { Classify = classify ?? FoilClassRule.Of }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            return (run, substrate.SolveStepExecuted, session);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static CfdCellLean Leaning(double? outer, double? corner) => new(new(outer, outer is null ? 0 : 900), new(corner, corner is null ? 0 : 90));

    /// <summary>Ruling 457 D5 and Ruling 458 D1, through the run: the gate passed each of these meshes.</summary>
    private static void HeldWinglet()
    {
        foreach (var (what, lean, held) in new (string, CfdCellLean?, bool)[]
                 {
                     ("both past", Leaning(47.4, 64.2), true), ("the corner alone", Leaning(20, 30.1), true), ("one not read", Leaning(20, null), true), ("none read", null, true), ("at the warnings", Leaning(35, 30), false)
                 })
        {
            var (run, solved, session) = Made(Winglet(), r => r with { CellLean = lean });
            using var _ = session;
            Equal(FoilClassRule.Winglet, run.FoilClass?.Class, what + ": the class");
            Equal((!held, held ? CellLeanRule.HeldCode : null), (solved, run.Events[^1].Code), what);
            Equal(true, run.MeshGate is { Passed: true }, what + ": the gate passed it");
            Equal(held, CfdRunClass.Of(run, null).Card is not null, what + ": the card");
            if (held) Equal("Check one section instead: choose 2D section (root station).", CfdRunProjection.ExplainFailure(run).SuggestedNextStep, what + ": the step");
            else Equal(true, MeshCardCopy.Notes(run).Contains(MeshCardCopy.WingletSolved), what + ": solved with its line");
            Equal(CfdRecordIntegrity.Intact, session.ReadCfdLedger().Runs.Single().Integrity, what + ": stored");
        }
        var (plain, wasSolved, open) = Made(Foil("example.foil"), r => r with { CellLean = Leaning(60.8, 33.9) });
        using (open)
        {
            Equal((FoilClassRule.PlainTip, true, CfdMeshChoice.ByClass, true), (plain.FoilClass?.Class, wasSolved, plain.MeshChoice?.ChosenBy, plain.MeshChoice?.ProvenForClass), "a plain wing that leans is solved as before");
            Equal(true, MeshCardCopy.Notes(plain).Single().EndsWith("A run whose cells leaned by 58 degrees once stalled.", StringComparison.Ordinal), "and says so");
            Equal(true, CfdRunProjection.ConvergedLabel(plain, intact: true)?.EndsWith("once stalled", StringComparison.Ordinal), "beside its result");
        }
    }

    /// <summary>A wing that gives no class is refused before anything is meshed, whatever the failure was: without a class a winglet would pass its hold.</summary>
    private static void NoClass()
    {
        foreach (var failure in new Exception[] { new ContractError(FoilClassRule.RefusalCode, "One of its measures is not a number."), new InvalidOperationException("x"), new OutOfMemoryException() })
        {
            var (run, solved, session) = Made(Winglet(), r => r with { CellLean = Leaning(47.4, 64.2) }, classify: (_, _) => throw failure);
            using var _ = session;
            string what = failure.GetType().Name;
            Equal((false, CfdRunState.Failed, FoilClassRule.RefusalCode, null, null), (solved, run.CurrentState, run.Events[^1].Code, run.FoilClass, run.MeshGate), what);
            Equal(true, CfdRunClass.Of(run, null).Card?.WhatHappened.StartsWith("Stopped before a mesh was made.", StringComparison.Ordinal), what + ": the card");
            Equal(CfdRecordIntegrity.Intact, session.ReadCfdLedger().Runs.Single().Integrity, what + ": stored");
        }
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-class-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = new AuthoringSession();
            session.Open(Foil("example.foil"), Guid.NewGuid().ToString("D"), true);
            var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, Salt));
            var first = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnMesh = r => r with { CellLean = Leaning(47.4, 64.2) } };
            var prior = new CfdCasePipelineService(session, first).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            string? Resumed(Func<byte[], CancellationToken, CfdFoilClass> classify, CancellationToken ct = default)
            {
                var again = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true);
                string? said = null;
                try { new CfdCasePipelineService(session, again) { Classify = classify }.ResumeFromCheckpointAsync(model, prior, first.LastCaseDirectory!, ct: ct).GetAwaiter().GetResult(); }
                catch (ContractError e) { said = e.Code; }
                catch (OperationCanceledException) { said = "cancelled"; }
                Equal(said is null, again.SolveStepExecuted, "the solver ran only when nothing refused it: " + said);
                return said;
            }
            Equal(FoilClassRule.RefusalCode, Resumed((_, _) => throw new InvalidOperationException("x")), "a resume without a class");
            Equal(CellLeanRule.HeldCode, Resumed((_, _) => FoilClassRule.Of(Winglet())), "a resume of a winglet that leans");
            using var stop = new CancellationTokenSource();
            Equal("cancelled", Resumed((_, t) => { stop.Cancel(); throw new OperationCanceledException(t); }, stop.Token), "a cancel is a cancel");
            // The fake case has no mesh files, which the next check after the class and the hold asks for.
            Equal("CFD-RESUME-POLYMESH-MISMATCH", Resumed(FoilClassRule.Of), "a plain wing that leans passes both");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
        // A failure while the mesh is measured ends no run: the lean is then not measured.
        var unread = LocalCfdRunSubstrate.ReadQuality(() => throw new OutOfMemoryException(), []);
        Equal((null, null, true), (unread.Lean, unread.Places, unread.Log.Contains("OutOfMemoryException", StringComparison.Ordinal)), "the mesh could not be measured");
        try { LocalCfdRunSubstrate.ReadQuality(() => throw new OperationCanceledException(), []); throw new InvalidOperationException("a cancel was swallowed"); }
        catch (OperationCanceledException) { }
        var (plain, went, open) = Made(Foil("example.foil"), r => r with { CellLean = null });
        using (open) Equal((true, MeshCardCopy.LeanNotMeasured), (went, MeshCardCopy.Notes(plain).Single()), "a plain wing goes on with the line");
    }

    /// <summary>The event that the pipeline really gives: Completed, with a gate whose y+ failed. The state stays; the card and every label say it.</summary>
    private static void WallAfterTheSolve()
    {
        var (run, solved, session) = Made(Foil("example.foil"), yPlusMax: 6);
        using var _ = session;
        Equal((true, CfdRunState.Completed, false, null), (solved, run.CurrentState, run.MeshGate?.Passed, CfdRunProjection.ConvergedLabel(run, intact: true)), "the run");
        var card = CfdRunClass.Of(run, null).Card;
        Equal(true, card?.WhatHappened.StartsWith("The mesh passed its checks before the solve. After the solve the distance of the first cell from the wall failed its check. The first cell is too tall", StringComparison.Ordinal), card?.WhatHappened ?? "no card");
        Equal(card!.WhatHappened, MeshCards.WallFailure(run), "WallFailure uses the card's own function");
        Equal(MeshCards.FirstCellTooTall, card!.BestNextStep, "the step");
        string evidence = CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(session).Samples.Single(s => s.RunId == run.RunId).EvidenceLabel;
        Equal(true, evidence.Contains(MeshCardCopy.WallFailedAfter.TrimEnd('.'), StringComparison.Ordinal), "no plain Completed in the Results area: " + evidence);
    }

    /// <summary>
    /// One function words what a run's figures are to be read with, and every place that reads those figures shows it. The places are read from the
    /// source: a new one is red here until it is walked below or named with its reason.
    /// </summary>
    private static void QualificationEverywhere()
    {
        string src = Path.Combine(StripFixtureTests.RepoRoot(), "src");
        string[] FilesMatching(params string[] tokens) => [.. Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Contains("obj") && !f.Split(Path.DirectorySeparatorChar).Contains("bin"))
            .Where(f => File.ReadAllText(f) is var t && tokens.Any(tok => t.Contains(tok, StringComparison.Ordinal)))
            .Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
        Equal(string.Join(' ', "CfdRunRecords.cs", "CfdRunStateMachine.cs",   // the record, and where it is worked out
            "CfdSectionReferences.cs",                                          // 2D sections, which have no class
            "ResultsPerformanceChartBuilder.cs", "ResultsService.cs",
            "RunWorkspaceView.axaml.cs",                                        // its ClassNotesText, checked in Wave10UiTests
            "StudioCopy.cs",                                                    // prints the converged label and wall failure, checked in StudioSolveTests
            "StudioRevisionCompare.cs", "StudioStudy.cs"), string.Join(' ', FilesMatching("ClWindowMean", "CdWindowMean")), "the files that read a run's figures");
        Equal(string.Join(' ', "NotebookWorkspaceView.axaml.cs",               // local VLM candidates only
            "StudioRevisionCompare.cs", "StudioStudy.cs", "SweepProjection.cs"),
            string.Join(' ', FilesMatching("new SweepPlotPoint")), "the files that plot sweep points");
        Equal(string.Join(' ', "StudioRevisionCompare.cs", "StudioTableTwin.cs", "StudioWorkspaceView.Table.cs"),
            string.Join(' ', FilesMatching("StudioTableTwin")), "the files that table plotted values");

        var (run, _, session) = Made(Thin(), r => r with { CellLean = Leaning(46.9, 62.8) });
        using var __ = session;
        string[] words = [MeshCardCopy.NotProvenClause, "47 degrees", "63 degrees", "58 degrees once stalled"];
        void Says(string where, string? text) { foreach (string w in words) Equal(true, text?.Contains(w, StringComparison.Ordinal), $"{where} leaves out '{w}': {text}"); }
        var ledger = session.ReadCfdLedger();
        string surface = session.Snapshot().SurfaceHash;
        Says("the one function", MeshCardCopy.Clause(run));
        Says("the converged label (Run area, assistant, /solve, command line)", CfdRunProjection.ConvergedLabel(run, intact: true));
        Says("the list of runs", CfdRunProjection.ProjectLedger(ledger, session).Single().ConvergedLabel);
        var sample = CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(session).Samples.Single(s => s.RunId == run.RunId);
        Says("the Results area", sample.EvidenceLabel);
        Says("its table", string.Join(' ', CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(session).Samples.Single(s => s.RunId == run.RunId).TableTwin.Rows.Select(r => r.ToString())) + sample.Provenance.EvidenceLabel);
        var comparison = CfdWorkbench.Analysis.Studio.StudioRevisionCompare.Of(ledger, "r1", surface, "r2", new string('b', 64), session: session);
        Says("a comparison", comparison.Points.Single().Label);
        var compareTwin = CfdWorkbench.Analysis.Studio.StudioTableTwin.Of("revision-compare", comparison.Chart());
        Says("the comparison's plotted table", compareTwin.Rows.Single(r => r.Series == "r1").Qualification);
        Equal(true, CfdWorkbench.Analysis.Studio.StudioTableTwin.Mismatches(compareTwin, [compareTwin.Rows[0] with { Qualification = "" }, .. compareTwin.Rows.Skip(1)]).Count > 0, "dropping a qualification fails parity");
        var done = new CfdWorkbench.Analysis.Studio.StudioAttemptView(new SweepAttempt("a", 0, 1, null, run.RunId, null, null, [new AttemptStateEvent(0, SweepAttemptState.Completed, DateTimeOffset.UnixEpoch, null, null)]), run, true, null, null, null);
        var swept = new CfdWorkbench.Analysis.Studio.StudioStudyView(null!, [new(new(new SweepCase(0, run.RunKey, null, run.Op.Speed, null, run.Op.Datum, run.Op.PAtm, 3, null), null, run.RunKey), [done])], false, false, false, []);
        Says("the sweep's table", CfdWorkbench.Analysis.Studio.StudioSweepCopy.Table(swept).Single());
        Says("the sweep's curve", CfdWorkbench.Analysis.Studio.StudioSweepCopy.CurveNote(swept, 1));
        var (sweepPts, sweepGaps) = swept.Series(p => p.LiftOverDrag);
        Says("its points", sweepPts.Single().Label);
        var sweepChart = new SweepChartData(SweepCurveMetric.LdWing, SweepXAxis.Speed, "L/D", "note", "Speed (kn)", "L/D", null,
            [new SweepCurveSeries("sweep", "s", 0, "", 0, [new SweepSeriesSegment(sweepPts)], [], [], sweepGaps)], [], null);
        Says("the sweep's plotted table", CfdWorkbench.Analysis.Studio.StudioTableTwin.Text([CfdWorkbench.Analysis.Studio.StudioTableTwin.Of("speed-curve", sweepChart)]));
        var units = UnitPreferences.RiderDefault(Units.Metric);
        foreach (var chart in new[]
                 {
                     CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.BuildForSession(session, CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.TierCfd3d, units),
                     CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.BuildFromUnifiedSamples([sample], CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.TierCfd3d, run.Reference.SRef, run.Water, units)
                 })
        {
            Says("the chart's points", chart.Series[0].PrimarySegments[0].Points[0].Label);
            Says("the chart's own words", chart.Subtitle);
            Says("the chart's plotted table", CfdWorkbench.Analysis.Studio.StudioTableTwin.Text([CfdWorkbench.Analysis.Studio.StudioTableTwin.Of("lift-drag", chart)]));
        }

        // Warnings belong to the points that are shown: a clean angle never inherits another angle's y+ failure.
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-angles-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var multi = new AuthoringSession();
            multi.Open(Foil("example.foil"), Guid.NewGuid().ToString("D"), true);
            foreach (var (alpha, yMax) in new[] { (3.0, 0.95), (6.0, 6.0) })
            {
                var model = CfdCaseModels.WingRun(multi, OperatingPoints.Custom(7.0, alpha, 0.5), WaterTable.At(15, Salt));
                var sub = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(Path.Combine(root, alpha.ToString("0", System.Globalization.CultureInfo.InvariantCulture)), false, true)
                {
                    OnMesh = r => r with { CellLean = Leaning(5, 5) },
                    WallYPlusMax = yMax
                };
                new CfdCasePipelineService(multi, sub).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult();
            }
            var multiSamples = CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(multi).Samples;
            double sRef = multi.ReadCfdLedger().Runs[0].Run.Reference.SRef;
            var water = WaterTable.At(15, Salt);
            string wallClause = MeshCardCopy.WallFailedAfter.TrimEnd('.');
            foreach (var (where, build) in new (string, Func<double, SweepChartData>)[]
                     {
                         ("BuildForSession", a => CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.BuildForSession(multi, CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.TierCfd3d, units, selectedAlphaDeg: a)),
                         ("BuildFromUnifiedSamples", a => CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.BuildFromUnifiedSamples(multiSamples, CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.TierCfd3d, sRef, water, units, selectedAlphaDeg: a))
                     })
            {
                var good = build(3.0);
                Equal(false, good.SourceTierBadge?.Contains(wallClause, StringComparison.Ordinal) == true, $"{where} at 3 deg must not inherit 6 deg's y+ failure: {good.SourceTierBadge}");
                Equal(false, good.Subtitle.Contains(wallClause, StringComparison.Ordinal), $"{where} subtitle at 3 deg must not inherit 6 deg's y+ failure: {good.Subtitle}");
                Equal(false, CfdWorkbench.Analysis.Studio.StudioTableTwin.Text([CfdWorkbench.Analysis.Studio.StudioTableTwin.Of("lift-drag", good)]).Contains(wallClause, StringComparison.Ordinal), $"{where} table at 3 deg must not inherit 6 deg's y+ failure");
                var bad = build(6.0);
                Equal(true, bad.SourceTierBadge?.Contains(wallClause, StringComparison.Ordinal) == true, $"{where} at 6 deg keeps its own y+ failure: {bad.SourceTierBadge}");
                Equal(true, bad.Subtitle.Contains(wallClause, StringComparison.Ordinal), $"{where} subtitle at 6 deg keeps its own y+ failure: {bad.Subtitle}");
                Equal(true, CfdWorkbench.Analysis.Studio.StudioTableTwin.Text([CfdWorkbench.Analysis.Studio.StudioTableTwin.Of("lift-drag", bad)]).Contains(wallClause, StringComparison.Ordinal), $"{where} table at 6 deg keeps its own y+ failure");
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>An SU2 run that has a class, too: what SU2 leaves open and what the mesher does stand beside each other, each once, wherever the run is shown.</summary>
    private static void Su2WithAClass()
    {
        using var session = new AuthoringSession();
        session.Open(Thin(), Guid.NewGuid().ToString("D"), true);
        var old = CfdWorkbench.Tests.Shared.CfdRunFakes.LegacyCompleted(CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.Su2));
        var run = CfdRunRecords.Seal(old with
        {
            Mesher = "structured", FoilClass = FoilClassRule.Of(session.Snapshot().Source), CellLean = Leaning(5, 5),
            MeshChoice = new(WingShapeDeviation.StructuredMesher, CfdMeshChoice.ByDefault, false, 1.4e-6)
        });
        session.RecordCfdRun(run);
        session.RecordFieldEvidence(CfdRunRecords.Seal(new FieldEvidenceRecord(Guid.NewGuid().ToString("D"), run.RunId, "", "surface", "surface_flow.csv", new string('d', 64), run.MeshHash!, ["Cp"], "face",
            [new FieldRangeRecord("Cp", "dimensionless", -1.6, 1.0, "sample-range")], "crameri-8.0", "cfdw-harvester", "1.0.0", false, null, false, false, [])));
        using var reopened = new AuthoringSession();
        reopened.Reopen(session.SaveImage());
        var stored = reopened.ReadCfdLedger().Runs.Single();
        Equal((CfdRecordIntegrity.Intact, run.ContentHash), (stored.Integrity, stored.Run.ContentHash), "stored and read again");

        static int Count(string text, string part) => text.Split(part).Length - 1;
        void Both(string where, string? text)
        {
            Equal(1, Count(text ?? "", CfdRunStateMachine.Su2ResultLimits), $"{where}, what SU2 leaves open: {text}");
            Equal(1, Count(text ?? "", MeshCardCopy.NotProvenClause), $"{where}, the class: {text}");
            foreach (string promise in new[] { "Converged", "passed its checks", "passed the mesh" }) Equal(false, text!.Contains(promise, StringComparison.Ordinal), $"{where} promises '{promise}': {text}");
        }
        var sample = CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(reopened).Samples.Single(s => s.RunId == run.RunId);
        Both("the Results area", sample.EvidenceLabel);
        Both("its strip", sample.Provenance.EvidenceLabel);
        Both("its surface data", sample.SurfaceCpData!.EvidenceLabel);
        foreach (var row in sample.TableTwin.Rows) Both("its table", row.ToString());
        foreach (var lookup in new[] { new CfdRunShapeLookup(null, false, CfdRunShapeState.Pending), new CfdRunShapeLookup(null, false) })
        {
            var late = CfdWorkbench.Analysis.Results.ResultsService.WithShape(sample, stored, lookup);
            Both("a label that arrives late", late.EvidenceLabel);
            Both("its strip", late.Provenance.EvidenceLabel);
            Both("its surface data", late.SurfaceCpData!.EvidenceLabel);
        }
        // The Run area and cfd-run status show the state and, beside it, the sentences of the class.
        var listed = CfdRunProjection.ProjectLedger(new CfdLedger([stored], [], [])).Single();
        Both("the list of runs with its sentences", listed.StateDisplay + " " + string.Join(' ', CfdRunClass.Of(stored.Run, null).Notes));
        Equal((null, null), (listed.ConvergedLabel, listed.MeshGatePassed), "no verdict of an SU2 run");
        // No curve, sweep or comparison takes a figure from it.
        var units = UnitPreferences.RiderDefault(Units.Metric);
        Equal(0, CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.BuildForSession(reopened, CfdWorkbench.Analysis.Results.ResultsPerformanceChartBuilder.TierCfd3d, units).TableRows.Count, "the chart");
        var point = CfdWorkbench.Analysis.Studio.StudioRevisionCompare.Of(reopened.ReadCfdLedger(), "r1", reopened.Snapshot().SurfaceHash, "r2", new string('b', 64)).Points.Single();
        Equal(true, point.A is { Cl: null, Cd: null, Gap.Length: > 0 }, "a comparison: " + point.A);
        // Neither card may speak of passed or failed checks: an SU2 mesh has no verdict.
        var wall = stored.Run with { MeshGate = stored.Run.MeshGate! with { Passed = false, Failures = [new("YPlusMax", -1, 5, "It was not measured.", MeshFailureState.Missing)] } };
        Equal((null, false), (MeshCards.WallFailure(wall), MeshCardCopy.Notes(wall).Contains(MeshCardCopy.WallFailedAfter)), "a wall distance that SU2 does not give");
        var off = new CfdShapeDeviation(WingShapeDeviation.StructuredMesher, StructuredWingMesh.Revision, true, null, [new(WingShapeDeviation.Nose, 4.6e-3, 0.1, 1, 0.01)], WingShapeDeviation.MeasureVersion);
        Equal(true, MeshCards.Of(stored.Run, stored.Run.FoilClass, off)?.WhatHappened.StartsWith("The mesh is not proven. The meshed wing is 4.6 mm", StringComparison.Ordinal), MeshCards.Of(stored.Run, stored.Run.FoilClass, off)?.WhatHappened ?? "no card");
    }

    /// <summary>A mesher under --experiment: the person chose it, its name is one in every field, its refusals come as the structured mesh's do, and a folder has a route only with a mesh.</summary>
    private static void ExperimentMesherAndTheClass()
    {
        (CfdRunRecord Run, string? Route, bool Meshed, bool Solved) Run(byte[] foil, MeshGenerator mesher, bool named, Func<byte[], CancellationToken, CfdFoilClass>? classify = null)
        {
            string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-experiment-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var session = new AuthoringSession();
                session.Open(foil, Guid.NewGuid().ToString("D"), true);
                var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, Salt), mesher == MeshGenerator.Structured ? null : CfdCaseModels.UnstructuredWingMesh(mesher));
                // Only the structured mesh is read while it is in memory, so the others bring no lean.
                var substrate = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true)
                {
                    OnMesh = r => mesher == MeshGenerator.Structured ? r : r with { CellLean = null },
                    OnMeshOutputs = dir =>
                    {
                        string poly = Directory.CreateDirectory(Path.Combine(dir, "constant", "polyMesh")).FullName;
                        foreach (string name in new[] { "points", "faces", "owner", "neighbour", "boundary" }) File.WriteAllText(Path.Combine(poly, name), "1");
                    }
                };
                var run = new CfdCasePipelineService(session, substrate) { Classify = classify ?? FoilClassRule.Of, MesherNamed = named }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
                Equal(CfdRecordIntegrity.Intact, session.ReadCfdLedger().Runs.Single().Integrity, mesher + ": stored");
                string? file = Directory.Exists(root) ? Directory.EnumerateFiles(root, CfdCaseIdentity.FileName, SearchOption.AllDirectories).SingleOrDefault() : null;
                return (run, file is null ? null : CfdCaseIdentity.Parse(File.ReadAllText(file))?.Route, substrate.MeshStepExecuted, substrate.SolveStepExecuted);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
        }
        foreach (var (mesher, id, name) in new[] { (MeshGenerator.Gmsh, "gmsh", "Gmsh"), (MeshGenerator.CfMesh, "cfmesh", "cfMesh"), (MeshGenerator.SnappyHexMesh, "snappy", "snappyHexMesh") })
        {
            var (run, route, _, solved) = Run(Foil("example.foil"), mesher, named: true);
            Equal((id, id, id, CfdMeshChoice.ByPerson, false, true), (run.Mesher, run.MeshChoice?.Mesher, route, run.MeshChoice?.ChosenBy, run.MeshChoice?.ProvenForClass, solved), name);
            Equal(true, MeshCardCopy.Notes(run).SequenceEqual([$"{name} is not proven for this class: plain open tip.", MeshCardCopy.LeanNotMeasured]), name + ": " + string.Join(' ', MeshCardCopy.Notes(run)));
        }
        var held = Run(Winglet(), MeshGenerator.Gmsh, named: true);
        Equal((CellLeanRule.HeldCode, true, false, "gmsh"), (held.Run.Events[^1].Code, held.Meshed, held.Solved, held.Route), "a winglet on Gmsh is meshed, and its lean is not read, so it is held");
        var refused = Run(Foil("example.foil"), MeshGenerator.Gmsh, named: true, (_, _) => throw new InvalidOperationException("x"));
        Equal((FoilClassRule.RefusalCode, false, false, null), (refused.Run.Events[^1].Code, refused.Meshed, refused.Solved, refused.Route), "without a class nothing is meshed, and no folder names a route");
        foreach (var (foil, named, by) in new[] { (Foil("example.foil"), false, CfdMeshChoice.ByClass), (Thin(), false, CfdMeshChoice.ByDefault), (Thin(), true, CfdMeshChoice.ByPerson) })
            Equal((by, "structured", "structured"), Run(foil, MeshGenerator.Structured, named) is var r ? (r.Run.MeshChoice?.ChosenBy, r.Run.MeshChoice?.Mesher, r.Run.Mesher) : default, "who chose: " + by);
    }

    /// <summary>The mesh of a run is read in memory while the window may compare the tips of older runs: one waits for the other, and a cancel does not wait.</summary>
    private static void MeasuresTakeTurns()
    {
        using var inside = new ManualResetEventSlim(false);
        using var leave = new ManualResetEventSlim(false);
        var first = Task.Run(() => WingShapeDeviation.InTurn(() => { inside.Set(); leave.Wait(); return 1; }));
        Equal(true, inside.Wait(TimeSpan.FromSeconds(30)), "the mesh is being read");
        int before = WingShapeDeviation.Measures;
        var tip = Task.Run(() => WingShapeDeviation.Measure(Foil("example.foil"), 1.379e-6));   // a first cell that no other check asks for
        using var stop = new CancellationTokenSource();
        var stopped = Task.Run(() => WingShapeDeviation.InTurn(() => 2, stop.Token));
        stop.Cancel();
        try { stopped.GetAwaiter().GetResult(); throw new InvalidOperationException("a cancelled measure ran"); }
        catch (OperationCanceledException) { }
        Equal((false, before), (tip.Wait(300), WingShapeDeviation.Measures), "the tip waits");
        leave.Set();
        Equal(1, first.GetAwaiter().GetResult(), "the first ends");
        Equal(true, tip.Wait(TimeSpan.FromMinutes(5)) && WingShapeDeviation.Measures > before, "then the tip is measured");
        string source = File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "src", "CfdWorkbench.Analysis", "CfdRun", "ICfdRunSubstrate.cs"));
        Equal(true, source.Contains("WingShapeDeviation.InTurn(() => ReadQuality(", StringComparison.Ordinal), "the mesh step reads its mesh in turn");
    }

    /// <summary>Ruling 457 D2: a class without a mesher is solved when a person starts it, and every surface says so. The code of a mesh step crosses into the record (FR-375).</summary>
    private static void NotProvenForTheClass()
    {
        byte[] thin = Thin();
        var (run, solved, session) = Made(thin, r => r with { CellLean = Leaning(5, 5) });
        using (session)
        {
            Equal((FoilClassRule.ThinSection, true, CfdMeshChoice.ByDefault, false), (run.FoilClass?.Class, solved, run.MeshChoice?.ChosenBy, run.MeshChoice?.ProvenForClass), "it runs as today");
            Equal(true, CfdRunProjection.ConvergedLabel(run, intact: true)?.EndsWith("is not proven for this class: thin section", StringComparison.Ordinal), "the label");
            var sample = CfdWorkbench.Analysis.Results.ResultsService.ProjectWorkspace(session).Samples.Single(s => s.RunId == run.RunId);
            Equal(true, sample.EvidenceLabel.Contains(MeshCardCopy.NotProvenClause, StringComparison.Ordinal), "the Results area: " + sample.EvidenceLabel);
            string surface = session.Snapshot().SurfaceHash;
            var point = CfdWorkbench.Analysis.Studio.StudioRevisionCompare.Of(session.ReadCfdLedger(), "r1", surface, "r2", new string('b', 64), session: session).Points.Single();
            Equal(true, point.Label.Contains("r1 The app's wing mesher is " + MeshCardCopy.NotProvenClause, StringComparison.Ordinal), "its side of a comparison: " + point.Label);
        }
        var (open, _, second) = Made(Foil("example.foil"), r => r with { FailureCode = "CFD-MESH-OPEN", FailureReason = "A face is open." }, exit: 1);
        using (second)
        {
            Equal("CFD-MESH-OPEN", open.Events[^1].Code, "the code of the mesher's refusal");
            Equal("The mesh step failed in the app. A face is open.", CfdRunClass.Of(open, null).Card?.WhatHappened, "its card");
        }
        var place = new CfdMeshPlace(0, 0.47, 0, "foil", "water beyond the tip", "mesh in memory", 0.02, 0.5);
        var (gated, _, third) = Made(Foil("example.foil"), r => r with { MeshPlaces = [new("MaxNonOrthogonalityDeg", 71.2, place)] }, CfdWorkbench.Tests.Shared.CfdRunFakes.GoodMeshMetrics() with { MaxNonOrthogonalityDeg = 71.2 });
        using (third)
        {
            Equal((MeshFailureState.Measured, place), (gated.MeshGate!.Failures.Single().State, gated.MeshGate.Failures.Single().Place), "the place of the failure");
            Equal(place, third.ReadCfdLedger().Runs.Single().Run.MeshGate!.Failures.Single().Place, "stored");
        }
        // A run saved before the class: the project's own revision gives it now, and says so; without the project it is not recorded.
        using var old = new AuthoringSession();
        old.Reopen(File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "fixtures", "cfd-runs", "run-before-deviation.cfdw")));
        var before = old.ReadCfdLedger().Runs.Single().Run;
        Equal(true, CfdRunClass.Of(before, old).ClassLine?.Contains("computed after the run", StringComparison.Ordinal), CfdRunClass.Of(before, old).ClassLine ?? "no line");
        Equal((MeshCardCopy.ClassNotRecorded, 0), (CfdRunClass.Of(before, null).ClassLine, CfdRunClass.Of(before, old).Notes.Count), "without the project");
    }

    private sealed class OneSubstrate(Func<ICfdRunSubstrate> make) : ICfdRunSubstrateFactory
    {
        public CfdSubstrateChoice Create() => new(make(), "stub-distro", null);
        public CfdSubstrateRefusal? Qualify() => null;
    }

    /// <summary>FR-216: the advice offered surface layers, a refinement level and a "Draft version", none of which the structured wing case has.</summary>
    private static void MeshAdvice()
    {
        string root = Path.Combine(Path.GetTempPath(), "cfdw-cfd-advice-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = new AuthoringSession();
            session.Open(Foil("example.foil"), Guid.NewGuid().ToString("D"), true);
            var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(7.0, 3, 0.5), WaterTable.At(15, Salt));
            Equal(MeshGenerator.Structured, model.EffectiveMesh.Mesher, "the wing run's route");
            var substrate = new CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: false, omitMeshMetrics: true);
            var run = new CfdCasePipelineService(session, substrate).ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, ct: CancellationToken.None).GetAwaiter().GetResult().Run;
            string labels = File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Run", "RunCopy.cs"));
            var good = CfdWorkbench.Tests.Shared.CfdRunFakes.GoodMeshMetrics();
            var section = new CfdSectionSummary("root", 0, 0.12, 0.5, 0, new string('0', 64));
            void Advice(string what, MeshMetrics? metrics, bool isSection, bool shape, bool speed, bool offersSection, bool stationary = false)
            {
                var gate = metrics is null ? null : MeshGateEvaluator.EvaluateMeshGate(metrics, new MeshGateOptions(WallTreatmentKind.WallResolved) { FieldIsStationary = stationary || metrics.YPlusP95 is not null });
                var explained = CfdRunProjection.ExplainFailure(run with { MeshGate = gate, Section = isSection ? section : null, FoilClass = null, MeshChoice = null });   // a run saved before its class
                Equal("MESH-GATE-FAIL", explained.FailureCode, what);
                string advice = explained.SuggestedNextStep;
                foreach (string absent in new[] { "mesh settings", "surface layer", "refinement", "non-orthogonality", "Draft" })
                    Equal(false, advice.Contains(absent, StringComparison.OrdinalIgnoreCase), $"{what} names '{absent}', which this route does not offer: {advice}");
                Equal(shape, advice.Contains("Change the", StringComparison.Ordinal), $"{what}, a changed shape: {advice}");
                Equal(speed, advice.Contains("ower the speed", StringComparison.Ordinal), $"{what}, a lower speed: {advice}");
                Equal(offersSection, advice.Contains("choose 2D section (root station)", StringComparison.Ordinal), $"{what}, the 2D section: {advice}");
                // The controls it names are the Run area's own labels.
                foreach (string control in new[] { "Run", "2D section (root station)" })
                    Equal(true, labels.Contains($" = \"{control}\";", StringComparison.Ordinal), $"the Run area has '{control}'");
                Equal(true, advice.Contains("choose Run", StringComparison.Ordinal), $"{what} names Run: {advice}");
            }
            Equal(true, run.MeshGate is null, "a mesh whose metrics were not observed has no gate");
            Advice("metrics not observed", null, isSection: false, shape: false, speed: false, offersSection: true);
            Advice("a section's metrics not observed", null, isSection: true, shape: false, speed: false, offersSection: false);
            Advice("skewed cells", good with { MaxInternalSkewness = 5 }, isSection: false, shape: true, speed: false, offersSection: true);
            Advice("a section's skewed cells", good with { MaxInternalSkewness = 5 }, isSection: true, shape: true, speed: false, offersSection: false);
            Advice("y+ over its limit", good with { YPlusP95 = 1.4, YPlusMax = 1.9 }, isSection: false, shape: false, speed: true, offersSection: true);
            Advice("a section's y+ over its limit", good with { YPlusP95 = 1.4, YPlusMax = 1.9 }, isSection: true, shape: false, speed: true, offersSection: false);
            Advice("y+ missing after a stationary solve", good with { YPlusP95 = null, YPlusMax = null }, isSection: false, shape: false, speed: false, offersSection: true, stationary: true);
            Advice("skewed cells and y+", good with { MaxInternalSkewness = 5, YPlusP95 = 1.4, YPlusMax = 1.9 }, isSection: false, shape: true, speed: false, offersSection: true);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    // FR-160 (Ruling 358 §3): the first cell the wing run sizes at each corner of the envelope, 8 to 25 kn, 18 to 24.5 C, salt and
    // fresh, at -4, 3, 6 and 10 degrees. Read from the model (StructuredWingMesh.ModelledP95, R1-anchored) by hand before the code: at
    // 8 kn every corner is far under 0.95 on 1.40 um; at 25 kn the checked range (|angle| up to 6, X up to R1's point) keeps the
    // switches, and 10 degrees or a point above R1's takes the model's largest height under 0.95.
    private static readonly (double Knots, double Celsius, bool Fresh, double AlphaDeg, double FirstCell)[] Corners =
    [
        .. from a in new[] { -4.0, 3, 6, 10 } from t in new[] { 18.0, 24.5 } from fresh in new[] { false, true } select (8.0, t, fresh, a, 1.4e-6),
        (25, 18, false, -4, 1.25e-6), (25, 18, false, 3, 1.25e-6), (25, 18, false, 6, 1.25e-6), (25, 18, false, 10, 1.15e-6),
        (25, 18, true, -4, 1.25e-6), (25, 18, true, 3, 1.25e-6), (25, 18, true, 6, 1.25e-6), (25, 18, true, 10, 1.15e-6),
        (25, 24.5, false, -4, 1.15e-6), (25, 24.5, false, 3, 1.15e-6), (25, 24.5, false, 6, 1.15e-6), (25, 24.5, false, 10, 1.15e-6),
        (25, 24.5, true, -4, 1.15e-6), (25, 24.5, true, 3, 1.15e-6), (25, 24.5, true, 6, 1.15e-6), (25, 24.5, true, 10, 1.15e-6),
    ];

    private static void EnvelopeCorners()
    {
        var wrong = new List<string>();
        foreach (var c in Corners)
        {
            var water = WaterTable.At(c.Celsius, c.Fresh ? 0 : Salt);
            double speed = c.Knots * DisciplinePresets.KnotsToMps;
            double h = StructuredWingMesh.FirstLayerHeightFor(speed, water.Nu, c.AlphaDeg);
            Console.WriteLine(FormattableString.Invariant($"FIRST-CELL {c.Knots} kn {c.Celsius} C {(c.Fresh ? "fresh" : "salt")} {c.AlphaDeg} deg: X {speed / water.Nu:0.00000e0}, {h * 1e6:0.00} um"));
            if (h != c.FirstCell) wrong.Add(FormattableString.Invariant($"{c.Knots} kn {c.Celsius} C {(c.Fresh ? "fresh" : "salt")} {c.AlphaDeg} deg: {h:R} (pinned {c.FirstCell:R})"));
        }
        // The two-argument rule is the three-degree one, and the angle enters by its size (FR-136).
        Equal(StructuredWingMesh.FirstLayerHeightFor(12.861111, 9.3713e-7, 3.0), StructuredWingMesh.FirstLayerHeightFor(12.861111, 9.3713e-7), "2-arg is 3 degrees");
        Equal(StructuredWingMesh.FirstLayerHeightFor(13.5, 9.0e-7, 8.0), StructuredWingMesh.FirstLayerHeightFor(13.5, 9.0e-7, -8.0), "-8 thins as +8");
        Equal(0, wrong.Count, "an envelope corner's first cell moved: " + string.Join(" | ", wrong));
    }

    /// <summary>
    /// The one recorded case whose mesh changes (CFD lens condition 6): run def899b6, 25 kn at 3 degrees in salt water at 25 C on the thin
    /// cell, which failed its gate on y+ p95 1.005. Its saved case file's hash is pinned here as the old one; its record stays as the thin
    /// cell's measurement at that point (docs/proof/fr082-warm-water).
    /// </summary>
    private static void VoidedCase()
    {
        var model = Model(new("def899b6", "example.foil", 12.861111, 3, 25, null, 0, "", ""));
        Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, model.EffectiveMesh.FirstLayerHeightMeters, "def899b6's point takes the thinner cell");
        Equal(true, model.ComputeMeshHash() != Def899b6MeshHash, "and so a new mesh hash");
        Equal(Def899b6MeshHash, (model with { Mesh = model.EffectiveMesh with { FirstLayerHeightMeters = 1.25e-6 } }).MeshHashAt(RecordedRevision),
            "its recorded hash is the thin cell's at the same settings");
    }

    /// <summary>The mesh hash in def899b6's saved case file.</summary>
    private const string Def899b6MeshHash = "86fab93a3bd98f5fac30b34285b1f5abd515a9206cee1c100b8e17f91e2b1928";

    /// <summary>The thin cell's switch is 30 kn over the 15 C salt viscosity of the product's table, times 1.001 (Ruling 342 item 6).</summary>
    private static void SwitchFromTable()
    {
        double table = 30 * DisciplinePresets.KnotsToMps / WaterTable.At(15, Salt).Nu * 1.001;
        Equal(true, Math.Abs(StructuredWingMesh.ThinLayerMaxUnitReynolds / table - 1) < 1e-12, $"switch {StructuredWingMesh.ThinLayerMaxUnitReynolds:R} against the table's {table:R}");
    }

    private sealed record Case(string Name, string Foil, double Speed, double AlphaDeg, double Celsius, double? Refine, double FirstCell, string MeshHash, string Source);

    private const double Salt = OperatingPoints.SaltSalinityGPerKg;

    // Speeds are the proof scripts' own arguments (docs/proof/fr077-speed-range/run-speeds.sh, docs/proof/fr084-angles/run-cases.sh).
    private static readonly Case[] Cases =
    [
        new("FR-077 example 6 kn (8378bf14)", "example.foil", 3.086667, 3, 15, null, 1.4e-6, "92128c7975ddd15cb6d39d5aed366e27cb3f6344e1c69f5e0c6e68ac58162a50", "record"),
        new("FR-077 example 8 kn (3e03fdde)", "example.foil", 4.115556, 3, 15, null, 1.4e-6, "bfaf60c75588f9e969805ce402b15c7dfa398a9cb568ed87dcd1d079366fbdf8", "code at e833e753"),
        new("FR-077 example 7 m/s (5de4c923)", "example.foil", 7.0, 3, 15, null, 1.4e-6, "9adff2f43e8648575346cc114a13d214592b3aecf4d269f604a0b0ab3d7e805d", "code at e833e753"),
        new("FR-077 example 25 kn (e79d04ea)", "example.foil", 12.861111, 3, 15, null, 1.4e-6, "d5389091174307191f61b57b2c1ba678aa0b567f92c313bc2b49d3cc3598ce69", "record of e272b6f4, the same mesh"),
        new("FR-077 example 30 kn (8c31ebd5)", "example.foil", 15.433333, 3, 15, null, 1.25e-6, "c84caa998df6ee80d9621c463431394c93d5ab0416f866af58251eac77da5bf2", "record"),
        new("FR-077 tapered 25 kn (44bd2d67)", "tapered.foil", 12.861111, 3, 15, null, 1.4e-6, "94116a2a065455e110b567704e9f1469a439ff5d83793781313eb9698ab83f82", "code at e833e753"),
        new("FR-077 tapered 30 kn (5da10f9f)", "tapered.foil", 15.433333, 3, 15, null, 1.25e-6, "c78c6aa60ce9e5711ba7a2221e9e91b3214aa725ec2d49c54c41b21d48d96154", "record"),
        new("FR-084 example 10 kn 8 deg (afe30d36)", "example.foil", 5.14444, 8, 15, null, 1.4e-6, "4d5f8254dc420cc0ebe1d1c5f2f31f732b1e5bf20002275058ed22ba7261ec0c", "record"),
        new("FR-084 example 25 kn 6 deg (e272b6f4)", "example.foil", 12.861111, 6, 15, null, 1.4e-6, "d5389091174307191f61b57b2c1ba678aa0b567f92c313bc2b49d3cc3598ce69", "record"),
        new("Ruling 343 example 30 kn 6 deg", "example.foil", 15.433333, 6, 15, null, 1.25e-6, "c84caa998df6ee80d9621c463431394c93d5ab0416f866af58251eac77da5bf2", "record of 8c31ebd5, the same mesh"),
        new("FR-086 example 7 m/s refine 1", "example.foil", 7.0, 3, 15, 1, 1.4e-6, "50342f1f33ca810e67d1d9ccfdc4712d0a42c95fd9c8b864b6d6827412cf189b", "code at e833e753"),
        new("FR-086 example 7 m/s refine 1.15", "example.foil", 7.0, 3, 15, 1.15, 1.4e-6, "6777b8fb09bb8b7f57cde00d31084f99e0cbcf205fc1fea2da3a0a0c1c691e92", "code at e833e753"),
        new("FR-086 example 7 m/s refine 1.3225", "example.foil", 7.0, 3, 15, 1.3225, 1.4e-6, "29b4de47d4f7f205087d8aa45166c228b2a18cdaa3588513ba2bc3fad908dd18", "code at e833e753"),
        new("example 18 kn 15 C", "example.foil", 18 * DisciplinePresets.KnotsToMps, 3, 15, null, 1.4e-6, "08afc6b21b5cadeb002e146eab277f1840752b002e6c822104bdd9f92d4cdd60", "code at e833e753"),
    ];

    private static byte[] Foil(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "foils", name));

    /// <summary>The case as <c>cfd-run run</c> builds it: the wing run's model, salt water, depth 0.5 m, and the study's refinement.</summary>
    private static TypedCaseModel Model(Case c)
    {
        using var session = new AuthoringSession();
        session.Open(Foil(c.Foil), Guid.NewGuid().ToString("D"), true);
        var model = CfdCaseModels.WingRun(session, OperatingPoints.Custom(c.Speed, c.AlphaDeg, 0.5), WaterTable.At(c.Celsius, Salt));
        return c.Refine is { } r ? model with { Mesh = model.EffectiveMesh with { Study = new StructuredGridStudy(Refinement: r) } } : model;
    }

    private static void CheckedCases()
    {
        Equal(5, StructuredWingMesh.Revision, "a new revision voids the runs named here: say so in this file's summary");
        var wrong = new List<string>();
        foreach (var c in Cases)
        {
            var model = Model(c);
            double h = model.EffectiveMesh.FirstLayerHeightMeters;
            string hash = model.MeshHashAt(RecordedRevision);
            Equal(false, hash == model.ComputeMeshHash(), $"{c.Name}: a run saved at revision {RecordedRevision} still matches a new mesh");
            Console.WriteLine($"MESH-HASH {c.Name}: first cell {h:R}, {hash} ({c.Source})");
            if (h != c.FirstCell || hash != c.MeshHash) wrong.Add($"{c.Name}: first cell {h:R} (pinned {c.FirstCell:R}), hash {hash} (pinned {c.MeshHash})");
        }
        Equal(0, wrong.Count, "a checked case's mesh moved; name the runs it voids and rerun them (Ruling 347 item 9): " + string.Join(" | ", wrong));
    }
}
