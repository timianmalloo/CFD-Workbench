using System.Text;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Area 4 Optimization Loop Core tests (T-OPT-01, T-OPT-04, T-OPT-07 in docs/design/local-optimization.md §5):
/// cfdw-project-2 additive byte-identity when empty, save/reopen round-trip, &lt;= 1,024 B chunking,
/// tamper detection (PayloadFailedCheck), structural refusals (MaxEvaluations &gt; 120, single-point, unfrozen thickness),
/// FoilSource.PatchControlValues exact ordinate patching, and atomic undoable HandoffOptimizationCandidate.
/// </summary>
internal static class OptimizationStoreTests
{
    private static readonly DateTimeOffset FixedUtc = new(2026, 11, 30, 17, 0, 0, TimeSpan.Zero);

    internal static void Run()
    {
        Check("OptimizationStore_EmptyOmitted_ExistingBytesUnchanged", T_Opt01_EmptyByteIdentical);
        Check("OptimizationStore_SaveReopen_RoundTripAndTamperDetection", T_Opt01_RoundTripAndTamper);
        Check("OptimizationStore_SchemaGuards_RefuseSinglePointUnfrozenThicknessAndOverBudget", T_Opt01_SchemaGuards);
        Check("FoilSource_PatchControlValues_UpdatesOrdinatesCleanly", T_Opt04_PatchControlValues);
        Check("OptimizationStore_HandoffCandidate_UndoableAndVerifiesSurfaceHash", T_Opt07_HandoffAndTamper);
        Check("OptimizationStore_LadderRung_NewValueWritten_StoredVlmCheckedStillOpensUnrewritten", T_Fr224_OldRungStillOpens);
        Check("OptimizationStore_BaseWrittenProject_KeepsHashAndBytes_RuleNotRecorded", T_Fr204_BaseWrittenProject);
        Check("OptimizationStore_StiffnessRule_RoundTripRefusalsAndTamper", T_Fr204_StiffnessRule);
    }

    /// <summary>FR-204, OP r2b. default-run-925c6363.cfdw was written by the command line at 925c6363 (optimize run example --out), before
    /// the stiffness rule was stored. Its hash and its bytes stay as that build wrote them, and no rule is filled in.</summary>
    private static void T_Fr204_BaseWrittenProject()
    {
        foreach (string name in new[] { "default-run-925c6363.cfdw", "vlm-checked-rung.cfdw" })
        {
            byte[] old = File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "Fixtures", "optimization", name));
            using var session = new AuthoringSession();
            session.Reopen(old);
            var stored = session.ReadOptimizations().Single();
            Require(stored.Integrity == OptimizationIntegrity.Intact, $"{name}: the hash of the older build holds: {stored.Integrity}");
            Require(session.SaveImage().AsSpan().SequenceEqual(old), $"{name}: the bytes of the older build are kept");
            Require(!Encoding.UTF8.GetString(old).Contains("stiffnessRule", StringComparison.Ordinal) && stored.Experiment.Definition.StiffnessRule is null,
                $"{name}: no rule is stored and none is filled in");
        }
    }

    /// <summary>FR-204, OP r2b. The stored rule survives a save, a rule that has no meaning is refused, and an edited one fails its hash.</summary>
    private static void T_Fr204_StiffnessRule()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var twistOnly = MakeValidExperiment(session);
        var trailing = FoilSource.MasterCurveControls(session.Snapshot().Source).First(c => c.Channel == "trailing" && !c.IsLocked);
        var chordFree = twistOnly with { Definition = twistOnly.Definition with { Variables =
            [new OptimizationVariable($"trailing:{trailing.VertexId}", "trailing", trailing.VertexId, trailing.Value, trailing.Value - 0.01, trailing.Value + 0.01, Frozen: false)] } };
        OptimizationExperiment With(OptimizationExperiment of, OptimizationStiffnessRule rule) => OptimizationRecords.Seal(of with
            { Id = Guid.NewGuid().ToString("D"), SeriesId = Guid.NewGuid().ToString("D"), Definition = of.Definition with { StiffnessRule = rule } });

        const string basis = "one-g-max-point-load/1";
        var floor = new OptimizationStiffnessRule("relative-floor", basis);
        var stated = new OptimizationStiffnessRule("stated-limit", basis, 2.5, "monolithic_spar", "ud-sm-carbon-135");
        void Refused(OptimizationExperiment of, OptimizationStiffnessRule rule) => RequireContractError(() => session.RecordOptimization(With(of, rule)), "DOC-SCHEMA");
        Refused(chordFree, floor with { Rule = "other" });
        Refused(chordFree, floor with { Basis = "one-g-max-point-load/2" });
        Refused(chordFree, floor with { MaxTipDeflectionPercentSemispan = 2.5 });
        Refused(twistOnly, floor);
        Refused(chordFree, stated with { Basis = "other" });
        foreach (double? limit in new double?[] { null, 0.0, -1.0 }) Refused(chordFree, stated with { MaxTipDeflectionPercentSemispan = limit });
        Refused(chordFree, stated with { LaminateId = null });
        Refused(chordFree, stated with { Construction = "" });

        session.RecordOptimization(With(chordFree, floor));
        session.RecordOptimization(With(chordFree, stated));
        session.RecordOptimization(With(twistOnly, stated));
        byte[] image = session.SaveImage();
        using var reopened = new AuthoringSession();
        reopened.Reopen(image);
        var read = reopened.ReadOptimizations();
        Require(read.All(o => o.Integrity == OptimizationIntegrity.Intact) && read.Select(o => o.Experiment.Definition.StiffnessRule).SequenceEqual([floor, stated, stated]),
            $"the rules come back as they were stored: {string.Join("; ", read.Select(o => $"{o.Integrity} {o.Experiment.Definition.StiffnessRule}"))}");

        string text = Encoding.UTF8.GetString(image);
        Require(text.Split("\"maxTipDeflectionPercentSemispan\"").Length == 3, "the relative floor writes no empty parts");
        using var edited = new AuthoringSession();
        edited.Reopen(Encoding.UTF8.GetBytes(text.Replace("\"maxTipDeflectionPercentSemispan\": 2.5", "\"maxTipDeflectionPercentSemispan\": 9.5", StringComparison.Ordinal)));
        Require(edited.ReadOptimizations().Select(o => o.Integrity).SequenceEqual([OptimizationIntegrity.Intact, OptimizationIntegrity.PayloadFailedCheck, OptimizationIntegrity.PayloadFailedCheck]),
            "an edited limit fails the check of its record");
    }

    /// <summary>FR-224. Fixtures/optimization/vlm-checked-rung.cfdw was written by the code at daec8a5d, when a search candidate was
    /// stamped "vlm-checked". The reader still opens it, and saving it again keeps the stored value; the new value is admitted too.</summary>
    private static void T_Fr224_OldRungStillOpens()
    {
        byte[] old = File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "Fixtures", "optimization", "vlm-checked-rung.cfdw"));
        using var session = new AuthoringSession();
        session.Reopen(old);
        var stored = session.ReadOptimizations().Single();
        Require(stored.Integrity == OptimizationIntegrity.Intact, $"the old file opens intact: {stored.Integrity}");
        var cand = stored.Experiment.Candidates.Single();
        Require(cand.LadderRung == "vlm-checked", $"with its stored rung: {cand.LadderRung}");
        string saved = Encoding.UTF8.GetString(session.SaveImage());
        Require(saved.Contains("\"vlm-checked\"", StringComparison.Ordinal) && !saved.Contains("\"vlm-strip-searched\"", StringComparison.Ordinal),
            "the stored rung is not rewritten");
        session.RecordOptimizationCandidates(stored.Experiment.Id, [cand with { LadderRung = "vlm-strip-searched" }]);
        Require(session.ReadOptimizations().Single().Experiment.Candidates.Single().LadderRung == "vlm-strip-searched", "the new rung is admitted");
        RequireContractError(() => session.RecordOptimizationCandidates(stored.Experiment.Id, [cand with { LadderRung = "cfd-checked" }]), "DOC-SCHEMA");
    }

    private static void T_Opt01_EmptyByteIdentical()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        byte[] image = session.SaveImage();
        string text = Encoding.UTF8.GetString(image);
        Require(!text.Contains("\"optimizations\"", StringComparison.Ordinal), "optimizations omitted when empty");
        Require(NativeProject.FormatOf(image) == "cfdw-project-1", "empty project stays cfdw-project-1");
    }

    private static void T_Opt01_RoundTripAndTamper()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var snap = session.Snapshot();
        var exp = MakeValidExperiment(session);
        session.RecordOptimization(exp);

        var eval0 = new OptimizationEvaluation(
            0, [0.0], snap.SurfaceHash, true, null, 1.0, 14.5, 1.2e-4, 1.1, 410.0, 200.0, 1.5,
            [
                new OptimizationPointEvaluation("P1", 3.2, 0.72, 0.015, 0.017, 25.0, 35.0, -1.1, 14.5, 1.2e-4, 410.0, 200.0, 1.0, true, null),
                new OptimizationPointEvaluation("P2", 1.1, 0.28, 0.011, 0.012, 42.0, 21.0, -0.7, 18.2, 0.0, 410.0, 200.0, 1.0, true, null)
            ], 12.5);
        session.RecordOptimizationEvaluation(exp.Id, eval0);

        var chunks = OptimizationRecords.ChunkBytes(snap.Source);
        Require(chunks.All(c => c.Length <= 1024), "all Base64 chunks <= 1,024 chars");
        var cand = new OptimizationCandidate(
            Guid.NewGuid().ToString("D"), 0, OptimizationRecords.LadderRungVlmStripSearched, "converged", 1,
            snap.SurfaceHash, chunks, 1.0, 14.5, 1.2e-4, 0.0, "Eval #0 baseline");
        session.RecordOptimizationCandidates(exp.Id, [cand]);

        byte[] image = session.SaveImage();
        Require(NativeProject.FormatOf(image) == "cfdw-project-2", "format upgrades to cfdw-project-2");
        string[] lines = Encoding.UTF8.GetString(image).Split('\n');
        Require(lines.All(l => Encoding.UTF8.GetByteCount(l.TrimEnd('\r')) <= 4096), "every JSON line <= 4,096 B");

        using var reopened = new AuthoringSession();
        reopened.Reopen(image);
        var stored = reopened.ReadOptimizations();
        Require(stored.Count == 1, "reopened 1 optimization");
        Require(stored[0].Integrity == OptimizationIntegrity.Intact, "integrity intact after round-trip");
        Require(stored[0].Experiment.Evaluations.Count == 1, "evaluation persisted");
        Require(stored[0].Experiment.Candidates.Count == 1, "candidate persisted");

        // Tamper definitionHash -> ReadOptimizations must mark PayloadFailedCheck (Mutant M1).
        string tamperedJson = Encoding.UTF8.GetString(image).Replace(exp.DefinitionHash, new string('a', 64), StringComparison.Ordinal);
        using var tamperedSession = new AuthoringSession();
        tamperedSession.Reopen(Encoding.UTF8.GetBytes(tamperedJson));
        var tampered = tamperedSession.ReadOptimizations();
        Require(tampered.Count == 1 && tampered[0].Integrity == OptimizationIntegrity.PayloadFailedCheck,
            "tampered definitionHash must fail integrity check");
    }

    private static void T_Opt01_SchemaGuards()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var valid = MakeValidExperiment(session);

        // MaxEvaluations > 120 must fail closed.
        var overBudget = OptimizationRecords.Seal(valid with { Definition = valid.Definition with { MaxEvaluations = 121 } });
        RequireContractError(() => session.RecordOptimization(overBudget), "DOC-SCHEMA");

        // Single-point objective must fail closed in store check too.
        var singlePt = OptimizationRecords.Seal(valid with
        {
            Definition = valid.Definition with
            {
                OperatingPoints = [valid.Definition.OperatingPoints[0]],
                Objectives = [valid.Definition.Objectives[0] with { Weight = 1.0 }]
            }
        });
        RequireContractError(() => session.RecordOptimization(singlePt), "DOC-SCHEMA");

        // Unfrozen thickness without structural proxy must fail closed in store check too.
        var thicknessCtrl = FoilSource.MasterCurveControls(session.Snapshot().Source).First(c => c.Channel == "thickness");
        var unfrozenThick = OptimizationRecords.Seal(valid with
        {
            Definition = valid.Definition with
            {
                Variables = [new OptimizationVariable($"thickness:{thicknessCtrl.VertexId}", "thickness", thicknessCtrl.VertexId,
                    thicknessCtrl.Value, thicknessCtrl.Value - 0.01, thicknessCtrl.Value + 0.01, Frozen: false)]
            }
        });
        RequireContractError(() => session.RecordOptimization(unfrozenThick), "DOC-SCHEMA");
    }

    private static void T_Opt04_PatchControlValues()
    {
        byte[] src = FoilSource.NewDefault();
        var controls = FoilSource.MasterCurveControls(src);
        var twistCtrl = controls.First(c => c.Channel == "twist" && !c.IsLocked);
        double target = twistCtrl.Value + 0.75;

        byte[] patched = FoilSource.PatchControlValues(src, [("twist", twistCtrl.VertexId, target)]);
        var after = FoilSource.MasterCurveControls(patched).Single(c => c.Channel == "twist" && c.VertexId == twistCtrl.VertexId);
        Require(Math.Abs(after.Value - target) <= 1e-12, $"patched twist {after.Value} != {target}");

        var parsed = FoilSource.Parse(patched);
        Require(parsed.IsParsed && parsed.SurfaceHash is not null, "patched source parses cleanly");
        Require(Geometry.Assess(parsed).Status == GeometryStatus.Certified, "patched source certifies cleanly");

        // P0-A1 regression guard: units mm foil (example.foil) must scale leading/trailing/dihedral by UnitScale (-3).
        string mmPath = Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil");
        byte[] mmSrc = File.ReadAllBytes(mmPath);
        var mmControls = FoilSource.MasterCurveControls(mmSrc);
        var mmTrailing = mmControls.First(c => c.Channel == "trailing" && !c.IsLocked);
        double mmTarget = mmTrailing.Value + 0.005; // +5 mm in SI metres
        byte[] mmPatched = FoilSource.PatchControlValues(mmSrc, [("trailing", mmTrailing.VertexId, mmTarget)]);
        var mmAfter = FoilSource.MasterCurveControls(mmPatched).Single(c => c.Channel == "trailing" && c.VertexId == mmTrailing.VertexId);
        Require(Math.Abs(mmAfter.Value - mmTarget) <= 1e-12, $"mm foil patched trailing {mmAfter.Value} != {mmTarget}");
        var mmParsed = FoilSource.Parse(mmPatched);
        Require(mmParsed.IsParsed && Geometry.Assess(mmParsed).Status == GeometryStatus.Certified, "mm foil patched source certifies cleanly");
    }

    private static void T_Opt07_HandoffAndTamper()
    {
        using var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
        var snap = session.Snapshot();
        string originalAccepted = snap.AcceptedId;

        var twistCtrl = FoilSource.MasterCurveControls(snap.Source).First(c => c.Channel == "twist" && c.Index == 2);
        byte[] mutatedBytes = FoilSource.PatchControlValues(snap.Source, [("twist", twistCtrl.VertexId, twistCtrl.Value + 0.5)]);
        var mutatedParsed = FoilSource.Parse(mutatedBytes);
        Require(mutatedParsed.SurfaceHash != snap.SurfaceHash, "candidate surface hash differs from baseline");

        var exp = MakeValidExperiment(session);
        session.RecordOptimization(exp);
        var eval0 = new OptimizationEvaluation(0, [twistCtrl.Value + 0.5], mutatedParsed.SurfaceHash!, true, null,
            0.96, 15.0, 1.0e-4, 1.0, 400.0, 190.0, 1.2, [], 5.0);
        session.RecordOptimizationEvaluation(exp.Id, eval0);

        string candId = Guid.NewGuid().ToString("D");
        var cand = new OptimizationCandidate(candId, 0, OptimizationRecords.LadderRungVlmStripSearched, "converged", 1,
            mutatedParsed.SurfaceHash!, OptimizationRecords.ChunkBytes(mutatedBytes), 0.96, 15.0, 1.0e-4, -4.0, "Eval #0");
        session.RecordOptimizationCandidates(exp.Id, [cand]);

        // Mutant M5: corrupted chunk byte with mismatched SurfaceHash fails DOC-INTEGRITY.
        string badCandId = Guid.NewGuid().ToString("D");
        var badCand = cand with { CandidateId = badCandId, FoilDslBase64Chunks = OptimizationRecords.ChunkBytes(snap.Source) };
        session.RecordOptimizationCandidates(exp.Id, [cand, badCand]);
        RequireContractError(() => session.HandoffOptimizationCandidate(exp.Id, badCandId, Guid.NewGuid().ToString("D")), "DOC-INTEGRITY");

        // Valid handoff advances AcceptedId, saves/reopens cleanly, and Undo restores originalAccepted.
        string newAccepted = session.HandoffOptimizationCandidate(exp.Id, candId, Guid.NewGuid().ToString("D"));
        Require(newAccepted != originalAccepted && session.Snapshot().AcceptedId == newAccepted, "handoff advances accepted revision");
        Require(session.Snapshot().SurfaceHash == mutatedParsed.SurfaceHash, "accepted surface matches candidate");

        byte[] saved = session.SaveImage();
        using var reopened = new AuthoringSession();
        reopened.Reopen(saved);
        Require(reopened.Snapshot().AcceptedId == newAccepted, "reopened project keeps accepted candidate revision");

        session.Undo(Guid.NewGuid().ToString("D"));
        Require(session.Snapshot().AcceptedId == originalAccepted, "single Undo restores exact pre-handoff revision");
    }

    private static OptimizationExperiment MakeValidExperiment(AuthoringSession session)
    {
        var snap = session.Snapshot();
        var twistCtrl = FoilSource.MasterCurveControls(snap.Source).First(c => c.Channel == "twist" && c.Index == 2);
        var water = new WaterRecord(15.0, 35.16504, 1026.021, 1.1892e-6, 1705.0, "ITTC 2011", new string('1', 64));
        var method = new RunMethod("cfdw.vlm-strip", "1.1.0", 1);
        string settingsHash = new string('2', 64);

        var def = new OptimizationDefinition(
            Tier: SweepRecords.TierVlmStrip,
            Algorithm: OptimizationRecords.AlgorithmPatternNelderMead,
            DesignRef: new SweepDesignRef(snap.AcceptedId, snap.SurfaceHash),
            GoalStateRef: null,
            Water: water,
            Method: method,
            SettingsHash: settingsHash,
            OperatingPoints:
            [
                new OptimizationOperatingPoint("P1", "Take-off", 6.5, 0.5, "root LE", 101325.0, 882.9),
                new OptimizationOperatingPoint("P2", "Cruise", 10.5, 0.5, "root LE", 101325.0, 882.9)
            ],
            Objectives:
            [
                new OptimizationObjectiveTerm("P1", OptimizationRecords.MetricDragRatio, 0.5, "D1/D1(x0)"),
                new OptimizationObjectiveTerm("P2", OptimizationRecords.MetricDragRatio, 0.5, "D2/D2(x0)")
            ],
            Constraints:
            [
                new OptimizationConstraintRow("cav-area", OptimizationRecords.ConstraintCavitationArea,
                    OptimizationRecords.DefaultCavitationAreaLimit, "dimensionless", OptimizationRecords.CavitationAreaProvenance)
            ],
            Variables:
            [
                new OptimizationVariable($"twist:{twistCtrl.VertexId}", "twist", twistCtrl.VertexId,
                    twistCtrl.Value, twistCtrl.Value - 2.0, twistCtrl.Value + 2.0, Frozen: false)
            ],
            RobustnessRule: "nominal",
            MaxEvaluations: 10,
            WallBudgetSeconds: 30.0,
            Seed: 42);

        var pin = new BackendPin(SweepRecords.LocalBackendId, SweepRecords.LocalSubstrate,
            SweepRecords.TierVlmStrip, method.Id, method.Version, settingsHash);

        return OptimizationRecords.Seal(new OptimizationExperiment(
            Id: Guid.NewGuid().ToString("D"),
            SeriesId: Guid.NewGuid().ToString("D"),
            Version: 1,
            ParentExperimentId: null,
            Name: "Store test opt",
            DefinitionHash: "",
            Definition: def,
            BackendPin: pin,
            Events: [new OptimizationEvent(0, OptimizationEventKind.Queued, FixedUtc)],
            Evaluations: [],
            Candidates: []));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void RequireContractError(Action action, string expectedCode)
    {
        try
        {
            action();
            throw new Exception($"Expected ContractError({expectedCode}) but succeeded.");
        }
        catch (ContractError ex)
        {
            Require(ex.Code == expectedCode, $"Expected {expectedCode} got {ex.Code}");
        }
    }
}
